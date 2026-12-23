using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// The forecourt of the villa, the first room (part 1 of the briefs): walk with WASD or the arrows from the shut archway past the covered
/// well to the front door. No fight. It starts with one short look up to the belfry, which any key skips. The look follows the concept
/// picture of the street; fog, light and hunter are to come from the game's shared pieces.
/// The camera is the quiet one, low behind the hunter; C changes softly to the fight camera and back.
/// godot res://Villa/Forecourt/ForecourtRoom.tscn -- [--view=concept] [--look-up] [--fight-camera] [--walk] [--shot=file.png] [--check-views]
/// With --walk the hunter goes from the archway past the well to the door by itself, then the room closes (film it with --write-movie).
/// </summary>
public partial class ForecourtRoom : ForecourtSet
{
    /// <summary>Raised once, with the door's name, when the hunter walks into an open door; from then on they take no more input.</summary>
    public event Action<string>? Through;

    /// <summary>The door to arrive by, read and cleared when the room starts; null: the archway.</summary>
    public static string? ArriveAt { get; set; }

    internal Vector2d At => pos;
    /// <summary>Forward for the keys.</summary>
    internal Vector2d Ahead => quiet.Share > 0.5 ? quiet.View.Heading : Vector2d.AxisY;

    private bool gone;
    private string? at;
    private string? arrived;
    private string? shot;
    private bool concept, lookUp, checkViews, fightCamera, walking;
    private QuietCamera quiet = null!;
    private int leg;
    private static readonly Vector2d[] Way = { new(6.5, 5.2), new(10.8, 6.0), new(11.4, 10.0), new(8.0, 11.6), new(4.5, 12.6), new(7.0, 14.3), new(11.5, 14.4), new(15.2, Forecourt.FrontY) };
    private int frame;
    private Hunter3D hunter = null!;
    private OmniLight3D halo = null!, rim = null!;
    private SpotLight3D cone = null!;
    private Camera3D cam = null!;
    private Label says = null!;
    private Vector2d pos, vel, aim;
    /// <summary>Seconds of the look up to the belfry still to come.</summary>
    private double intro;
    private const double Intro = 5;

    public override void _Ready()
    {
        (arrived, ArriveAt) = (ArriveAt, null);
        (pos, aim) = Forecourt.Entry(arrived);
        Gloom.Without(OS.GetCmdlineUserArgs());
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a == "--view=concept") concept = true;
            if (a == "--look-up") lookUp = true;
            if (a == "--check-views") checkViews = true;
            if (a == "--fight-camera") fightCamera = true;
            if (a == "--walk") walking = true;
            // for pictures of one place: --arrive=front --at=15,7.1
            if (a.StartsWith("--arrive=")) (arrived, (pos, aim)) = (a[9..], Forecourt.Entry(a[9..]));
            if (a.StartsWith("--at=") && a[5..].Split(',') is [var x, var y]) pos = Forecourt.Resolve(new Vector2d(double.Parse(x, System.Globalization.CultureInfo.InvariantCulture), double.Parse(y, System.Globalization.CultureInfo.InvariantCulture)));
        }
        Build();
        if (checkViews)
        {
            CheckViews();
            SetProcess(false);
            GetTree().Quit();
            return;
        }
        Picture.Apply(this, walking ? Picture.Choose(null) : LanternLane.Vigil.Core.Duel.PictureLevel.High);
        Commit();
        Figures();
        cam.Environment = Light();
    }

    private QuietView View() => new() { Focus = p => Forecourt.Focus(p, arrived), Blocked = Forecourt.Sight.Blocked };

    private void Figures()
    {
        if (concept) pos = new Vector2d(6.4, 3.2);
        if (concept) aim = new Vector2d(0.95, 0.5).Normalized;
        hunter = new Hunter3D(Stage.Shade("stone"), new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true }, pos);
        AddChild(hunter);
        // the hunter's lantern, as in the fight rooms
        (halo, cone, var ghostLight) = Stage.Lights(this);
        ghostLight.Visible = false;
        foreach (var node in GetTree().GetNodesInGroup("moon")) ((Node3D)node).Visible = false;
        halo.OmniRange = 8;
        // paler than in the fight rooms: the orange light turns the coat orange
        halo.LightColor = new Color(1f, 0.78f, 0.56f);
        AddChild(rim = new OmniLight3D { LightColor = new Color(0.95f, 0.92f, 0.94f), LightEnergy = 1.1f, OmniRange = 1.9f, OmniAttenuation = 0.7f, LightVolumetricFogEnergy = 0 });

        cam = concept ? new Camera3D { Fov = 50, Position = MeshBin.ToGodot(new Vector3d(6.6, -3.1, 2.75)), RotationDegrees = new Vector3(1.5f, -9, 0) } : Eye.Low.Camera();
        AddChild(cam);
        cam.Far = 400;
        cam.Current = true;
        quiet = new QuietCamera(View(), Eye.Low) { On = !fightCamera };
        if (!concept)
        {
            // settle at once, so that the first picture is the right one
            quiet.Aim(cam, pos, Middle(pos), fightCamera ? 10 : 0);
        }
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(says = new Label { Position = new Vector2(24, 20) });
        intro = lookUp || shot == null && !concept && !walking && arrived == null ? Intro : 0;
        if (lookUp) intro = Intro / 2;
        Show(0);
    }

    private void Show(double delta)
    {
        hunter.Step(delta > 0 ? delta : 1.0 / 60, pos, vel, aim);
        hunter.Draw();
        var lantern = new Vector2d(hunter.Lantern.x, hunter.Lantern.y);
        halo.Position = cone.Position = MeshBin.ToGodot(lantern, hunter.Lantern.z);
        cone.LookAt(MeshBin.ToGodot(lantern + aim * 5, 0.55), Vector3.Up);
        halo.LightEnergy = 0.9f;
        cone.LightEnergy = 3.5f;
        rim.Position = MeshBin.ToGodot(pos - aim * 0.5 + new Vector2d(0, -0.5), 1.7);
        // what stands between the camera and the hunter becomes a fine grid one sees through
        var none = new Vector3(0, -100, 0);
        var figures = new[] { MeshBin.ToGodot(pos, 1.0), none, none, none };
        Cutaway(figures);
        if (concept) return;
        quiet.Aim(cam, pos, Middle(pos), delta);
        if (intro <= 0) return;
        // up the house to the bell and back: the camera stands still and tips up
        double t = 1 - intro / Intro, up = Math.Sin(Math.Clamp(t, 0, 1) * Math.PI);
        up = Math.Min(1, up * 1.4);
        up = up * up * (3 - 2 * up);
        var toBell = MeshBin.ToGodot(new Vector3d(13.6, 25.9, 14)) - cam.Position;
        float pitch = Mathf.RadToDeg(Mathf.Atan2(toBell.Y, new Vector2(toBell.X, toBell.Z).Length())), yaw = Mathf.RadToDeg(Mathf.Atan2(-toBell.X, -toBell.Z));
        var now = cam.RotationDegrees;
        cam.RotationDegrees = new Vector3(Mathf.Lerp(now.X, pitch - 4, (float)up), Mathf.RadToDeg(Mathf.LerpAngle(Mathf.DegToRad(now.Y), Mathf.DegToRad(yaw), (float)up)), 0);
    }

    /// <summary>The camera follows the hunter but keeps the room in the picture: it shows about 14 m and never turns.</summary>
    private static Vector2d Middle(Vector2d hunter) => new(Math.Clamp(hunter.x, 6.0, Forecourt.Width - 6.0), Math.Clamp(hunter.y + 0.6, 2.5, Forecourt.Depth - 3));

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.C }) quiet.On = !quiet.On;
        if (intro > 0 && e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true }) intro = 0;
    }

    /// <summary>
    /// How often stone stands between the game's camera and the hunter, over every place to stand on a grid of 0.5 m (the chest, 1.1 m up).
    /// </summary>
    private void CheckViews()
    {
        var sight = new Sightline(stone, loose, roof, metal, rails, dark, wood, brass);
        var eyeCam = Eye.Low.Camera();
        AddChild(eyeCam);
        int places = 0, hidden = 0, behind = 0;
        var where = new List<string>();
        for (double x = 0.25; x < Forecourt.Width; x += 0.5)
            for (double y = 0.25; y < Forecourt.Depth; y += 0.5)
            {
                var p = new Vector2d(x, y);
                if (Forecourt.Resolve(p).Distance(p) > 1e-9) continue;
                places++;
                Eye.Low.Aim(eyeCam, Middle(p));
                Vector3 from = eyeCam.Position, to = MeshBin.ToGodot(p, 1.1), dir = to - from;
                bool hit = sight.Blocked(new Vector3d(from.X, -from.Z, from.Y), new Vector3d(p.x, p.y, 1.1));
                var near = View();
                var (eye, _) = near.Follow(p, 0);
                if (sight.Blocked(eye, new Vector3d(p.x, p.y, 1.1))) behind++;
                if (!hit) continue;
                hidden++;
                where.Add($"({x:0.00},{y:0.00})");
            }
        GD.Print($"check-views: hunter behind stone at {hidden} of {places} places ({100.0 * hidden / places:0.0} %) {string.Join(" ", where.Take(40))}; with the quiet camera at {behind}");
    }

    public override void _Process(double delta)
    {
        frame++;
        if (shot != null)
        {
            if (frame < 12) return;
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GD.Print($"forecourt shot: {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)} primitives");
            GetTree().Quit();
            return;
        }
        var wish = Vector2d.Zero;
        if (intro > 0) intro -= delta;
        else if (!gone)
        {
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) wish.x -= 1;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) wish.x += 1;
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) wish.y += 1;
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) wish.y -= 1;
        }
        // with the quiet camera forward is where it looks, with the fight camera north
        if (quiet.Share > 0.5) wish = quiet.View.Wish(wish);
        if (walking)
        {
            if (leg < Way.Length && pos.Distance(Way[leg]) < 0.35) leg++;
            wish = leg < Way.Length ? Way[leg] - pos : Vector2d.Zero;
            if (leg >= Way.Length || Forecourt.Door(pos) != null) GetTree().Quit();
        }
        // filmed at a stroll
        var next = Forecourt.Walk(pos, wish, walking ? delta * 0.6 : delta);
        vel = delta > 0 ? (next - pos) / delta : Vector2d.Zero;
        if (wish.Length > 0) aim = wish.Normalized;
        pos = next;
        var here = Forecourt.Door(pos);
        bool entered = here != at;
        at = here;
        if (here is { } door && entered && !gone)
        {
            GD.Print($"door: {door}");
            if (Through != null)
            {
                gone = true;
                Through(door);
            }
        }
        says.Text = Through == null && Forecourt.Door(pos) is { } d ? $"door: {d}" : "";
        Show(delta);
    }
}
