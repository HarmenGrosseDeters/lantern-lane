using Godot;
using g3;
using LanternLane.Vigil.Core.Village;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Village;

/// <summary>
/// The village lane of Vigil, seen with the shared flat camera (<see cref="Eye.Low"/>). Step one: the lane, the three places and the
/// hunter with the lantern, to walk about in. The fights follow.
///   --shot=FILE --place=well|yard|churchyard   one picture from the real camera, then exit
///   --tour=DIR                                  one picture per place into DIR, then exit
///   --view=high                                 the top view
///   --perf                                      draw calls, triangles, frame time
/// </summary>
public sealed partial class VillageRoom3D : Node3D
{
    private VillageLayout lane = null!;
    private VillageWorld world = null!;
    private Hunter3D hunter = null!;
    private Eye eye = Eye.Low;
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!, rim = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial stone = null!, houseMat = null!, glowMat = null!;
    private Label hud = null!;

    private Vector2d pos, vel, aim = new(1, 0), look;
    private string? shotFile, tourDir, shotPlace;
    private int frame, tourIndex;
    private bool perf, lanternMid, withProps = true;
    private double frameTimeAccum;
    private int frameTimeCount;

    public override void _Ready()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--shot=")) shotFile = a[7..];
            else if (a.StartsWith("--place=")) shotPlace = a[8..];
            else if (a.StartsWith("--tour=")) tourDir = a[7..];
            else if (a == "--view=high") eye = Eye.High;
            else if (a == "--perf") perf = true;
            else if (a == "--lantern=mid") lanternMid = true;
            else if (a == "--props=0") withProps = false;
        }

        // clean unmottled stone shader for the hunter (identical to DuelRoom3D so the coat stays vivid Choir red)
        var hunterMat = Stage.Shade("stone");
        var brightGlow = Stage.Shade("glow");
        brightGlow.SetShaderParameter("strength", 2.2f);

        stone = Stage.Shade("stone");
        stone.SetShaderParameter("rough", 0.75f);
        houseMat = Stage.Shade("stone");
        houseMat.SetShaderParameter("gloss", 0.2f);
        houseMat.SetShaderParameter("rough", 0.35f);
        glowMat = Stage.Shade("glow");

        lane = VillageLayout.Create();
        foreach (var r in lane.Refusals) GD.Print($"village: refused plan {r.House} block {r.Block}: roof {r.Used}: {r.Reason}");

        (halo, cone, ghostLight) = Stage.Lights(this);
        halo.OmniRange = 14.5f;
        // match the Choir's rim light so the hunter's red cloak reads cleanly from behind
        rim = new OmniLight3D { LightColor = new Color(0.80f, 0.86f, 1f), LightEnergy = 0.9f, OmniRange = 1.9f, OmniAttenuation = 0.7f, ShadowEnabled = false };
        AddChild(rim);
        ghostLight.Visible = false;
        // the moon of the surroundings: cool, from the south west, with shadows, on visual layer 2 only. It shows the edges of roofs,
        // walls and terraces; the fighting floor (layer 1) never sees it, so the lantern alone decides what is dark there
        var moon = new DirectionalLight3D
        {
            Name = "MoonOfTheSurroundings",
            LightColor = new Color(0.55f, 0.68f, 1f),
            LightEnergy = 0.95f,
            LightCullMask = VillageSlope.Surroundings,
            ShadowCasterMask = VillageSlope.Surroundings,
            ShadowEnabled = true,
            ShadowBias = 0.06f,
            DirectionalShadowMaxDistance = 55,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal
        };
        AddChild(moon);
        moon.LookAtFromPosition(Vector3.Zero, MeshBin.ToGodot(new Vector3d(0.72, 0.42, -0.55)), Vector3.Up);
        // the lantern's shadows come from the casters of the rules alone
        halo.ShadowCasterMask = 1;
        cone.ShadowCasterMask = 1;

        cam = eye.Camera();
        AddChild(cam);
        cam.MakeCurrent();
        Picture.Apply(this, Picture.Choose(LanternLane.Vigil.Core.Duel.PictureLevel.High));

        world = new VillageWorld(lane, stone, houseMat, glowMat, withProps);
        AddChild(world);

        var layer = new CanvasLayer();
        AddChild(layer);
        hud = new Label { Position = new Vector2(20, 14), Modulate = new Color(0.96f, 0.90f, 0.78f) };
        hud.AddThemeFontSizeOverride("font_size", 20);
        layer.AddChild(hud);

        pos = lane.Start;
        if (tourDir != null) Stand(lane.Places[0]);
        else if (shotPlace != null) Stand(PlaceByName(shotPlace));
        // the hunter is made where it stands, so its cloak does not trail from the start point
        hunter = new Hunter3D(hunterMat, brightGlow, pos);
        AddChild(hunter);
        look = pos;
        Aim();
    }

    private VillagePlaceDef PlaceByName(string n) => lane.Places.FirstOrDefault(p => p.Id.ToString().StartsWith(n, StringComparison.OrdinalIgnoreCase)) ?? lane.Places[0];

    /// <summary>The hunter stands a few steps off the middle of a place (or right in the middle with --lantern=mid), looking east along the lane.</summary>
    private void Stand(VillagePlaceDef pl)
    {
        pos = lanternMid ? pl.Focus + new Vector2d(-0.6, -1.7) : pl.Focus + new Vector2d(-2.2, -1.6);
        pos = lane.Level.ResolveCircleCollision(pos, 0.48);
        vel = Vector2d.Zero;
        aim = lanternMid ? new Vector2d(0.25, 0.96).Normalized : new Vector2d(1, 0.25).Normalized;
        look = pl.Focus;
    }

    private void Aim()
    {
        eye.Aim(cam, look);
        world.Follow(look);
        var lPos = MeshBin.ToGodot(pos + aim * Hunter3D.LanternReach, Hunter3D.LanternHeight);
        halo.Position = lPos;
        halo.LightEnergy = lanternMid ? 2.6f : 1.9f;
        cone.Position = lPos;
        cone.LookAt(MeshBin.ToGodot(pos + aim * 4.0, 0.35), Vector3.Up);
        cone.LightEnergy = lanternMid ? 8.2f : 6.8f;
        rim.Position = MeshBin.ToGodot(pos - aim * 0.5 + new Vector2d(0, -0.5), 1.7);
        hunter.Step(1.0 / 60.0, pos, vel, aim);
        hunter.Draw();
    }

    public override void _Process(double delta)
    {
        frame++;
        if (frame > 2) { frameTimeAccum += delta; frameTimeCount++; }
        world.Step(delta, pos);
        if (tourDir != null)
        {
            if (frame % 10 == 0 && frame >= 10)
            {
                int i = tourIndex++;
                if (i > 0 || frame >= 20)
                {
                    if (i < lane.Places.Count)
                    {
                        Directory.CreateDirectory(tourDir);
                        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(tourDir, $"{i + 1}_{lane.Places[i].Id}.png".ToLowerInvariant()));
                        GD.Print($"village tour: {lane.Places[i].Id}: {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draw calls, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} primitives, world {world.Triangles} triangles");
                        if (i + 1 < lane.Places.Count) Stand(lane.Places[i + 1]);
                        else GetTree().Quit();
                    }
                }
            }
            Aim();
            return;
        }
        if (shotFile != null)
        {
            Aim();
            if (frame >= 8)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shotFile))!);
                double avgMs = frameTimeCount > 0 ? frameTimeAccum / frameTimeCount * 1000.0 : delta * 1000.0;
                GD.Print($"village shot: {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draw calls, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} primitives, world {world.Triangles} triangles, frame {avgMs:0.0} ms");
                GetViewport().GetTexture().GetImage().SavePng(shotFile);
                GetTree().Quit();
            }
            return;
        }

        // walking about: the keys of the game, no fight yet
        var d = Vector2d.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) d += new Vector2d(0, 1);
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) d += new Vector2d(0, -1);
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) d += new Vector2d(-1, 0);
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) d += new Vector2d(1, 0);
        if (d.LengthSquared > 0)
        {
            d = d.Normalized;
            aim = d;
        }
        vel = d * 5.0;
        pos = lane.Level.ResolveCircleCollision(pos + vel * delta, 0.48);
        look += (pos + new Vector2d(aim.x * 1.5, 0) - look) * (1 - Math.Exp(-3.0 * delta));
        Aim();
        hud.Text = $"Das Dorf: {NearestPlace()}   |   WASD gehen   |   F3 Messung   |   Esc Ende";
        if (perf) hud.Text += $"\n{Engine.GetFramesPerSecond()} FPS, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} Aufrufe";
    }

    private string NearestPlace() => lane.Places.OrderBy(p => (p.Focus - pos).LengthSquared).First().Name;

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape }) GetTree().Quit();
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F3 }) perf = !perf;
    }
}
