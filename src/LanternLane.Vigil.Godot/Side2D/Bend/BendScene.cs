using System.Diagnostics;
using System.Globalization;
using g3;
using Godot;
using LanternLane.Vigil.Core.Bend;
using LanternLane.Vigil.Core.Lure;
using LanternLane.Vigil.Godot.Side2D.Lure;

namespace LanternLane.Vigil.Godot.Side2D.Bend;

/// <summary>
/// The stiff hunter of today and the one who bends, side by side, doing the same (docs/vigil/bend-trial.md). The mouse cuts the cape.
/// Arguments: --demo --bare --shot=file.png --at=step[,step...] --smoke=file.txt
/// </summary>
public sealed partial class BendScene : Node2D
{
    private const float PerMetre = SideStage.PerMetre, Zoom = 2.05f, Between = 2.7f, Left = 2.6f, Right = 14.2f, WalkSpeed = 1.2f;
    private const float Paint = PerMetre / (float)Cloth.PerMetre;       // from pixels of the painting to those of the room
    private const int MostPieces = 14;
    private const double Crumb = 40;       // smaller threads are not worth showing
    private static readonly Color Amber = new(1.0f, 0.74f, 0.30f), Lamplight = new(1.0f, 0.64f, 0.30f);

    private sealed class Actor
    {
        public required CanvasGroup Group;
        public required Puppet Puppet;
        public required ShaderMaterial Material;
        public required PointLight2D Light;
        public required Sprite2D Halo;
        public float Bright = 0.6f;
    }

    private Node2D root = null!;
    private Actor stiff = null!, soft = null!;
    private CanvasGroup pieces = null!;
    private readonly List<ClothView> fallen = new();
    private SideSparks sparks = null!;
    private SideSounds sounds = null!;
    private BendHud hud = null!;
    private GradientTexture2D round = null!, wide = null!;

    private float x = 7.4f, speed, turned = 1, camera = 7.4f, stepSound, shake, behind, strikeLeft, clock;
    private int side = 1;
    private bool lifts, slow, paused, demo, struck;
    private Vector2? pressed;
    private double lastCost;

    private string? shot;
    private readonly Queue<int> shotsAt = new();
    private int shotCount, frame;

    private WatchPuppet Old => (WatchPuppet)stiff.Puppet;
    private BendWatch New => (BendWatch)soft.Puppet;

    public override void _Ready()
    {
        string? smoke = null;
        bool bare = false;
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a == "--demo") demo = true;
            if (a == "--bare") bare = true;
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) foreach (string n in a[5..].Split(',')) shotsAt.Enqueue(int.Parse(n));
            if (a.StartsWith("--smoke=")) smoke = a[8..];
        }
        if (shot is not null && shotsAt.Count == 0) shotsAt.Enqueue(120);

        AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Canvas, GlowEnabled = true, GlowIntensity = 0.4f, GlowStrength = 1.0f, GlowBloom = 0.0f, GlowHdrThreshold = 0.9f,
                GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive, TonemapMode = global::Godot.Environment.ToneMapper.Linear
            }
        });
        AddChild(root = new Node2D { Scale = Vector2.One * Zoom });
        Room();
        stiff = MakeActor(new WatchPuppet());
        soft = MakeActor(new BendWatch());
        root.AddChild(pieces = Group(out _));
        root.AddChild(sparks = new SideSparks());
        New.Bare = bare;
        AddChild(sounds = new SideSounds());
        var above = new CanvasLayer { Layer = 5 };
        AddChild(above);
        above.AddChild(hud = new BendHud());
        Show(0);
        for (int i = 0; i < 40; i++) Pass(1 / 60f);
        if (smoke is not null) SmokeTest(smoke);
    }

    // ------------------------------------------------------------------ the room

    private void Room()
    {
        round = Gradient([0, 0.18f, 0.5f, 1], [1, 0.55f, 0.14f, 0]);
        wide = Gradient([0, 0.10f, 0.30f, 0.62f, 1], [1, 0.78f, 0.42f, 0.15f, 0]);
        root.AddChild(new CanvasModulate { Color = new Color(0.40f, 0.42f, 0.54f) });
        Picture("dining_wall", new Vector2(-70, 0));
        foreach (float wx in new[] { 5.55f, 9.68f, 13.15f }) Light(new Vector2(wx * PerMetre, 250), new Color(0.52f, 0.72f, 0.40f), 3.4f, 0.75f);
        Picture("dining_table", new Vector2(8.95f * PerMetre - 320, 592 - 190));
        Picture("door_shut", new Vector2((float)LureGame.DoorX * PerMetre - 90, 574 - 284));
    }

    private static GradientTexture2D Gradient(float[] at, float[] much) => new()
    {
        Width = 512, Height = 512, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
        Gradient = new Gradient { Offsets = at, Colors = much.Select(m => new Color(1, 1, 1, m)).ToArray() }
    };

    private void Picture(string name, Vector2 at) => root.AddChild(new Sprite2D
    {
        Texture = PuppetArt.Smooth($"res://Side2D/Lure/Rooms/{name}.png"), Centered = false, Position = at, TextureFilter = TextureFilterEnum.LinearWithMipmaps
    });

    private PointLight2D Light(Vector2 at, Color colour, float metres, float energy)
    {
        var l = new PointLight2D { Position = at, Texture = wide, Color = colour, Energy = energy, TextureScale = metres * 2 * PerMetre / 512 };
        root.AddChild(l);
        return l;
    }

    private static CanvasGroup Group(out ShaderMaterial m)
    {
        m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/figure.gdshader") };
        m.SetShaderParameter("cold", new Color(0.62f, 0.70f, 0.88f));
        return new CanvasGroup { Material = m, FitMargin = 60, ClearMargin = 60, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
    }

    private Actor MakeActor(Puppet p)
    {
        var g = Group(out var m);
        var light = Light(Vector2.Zero, Lamplight, 5.2f, 1);
        var halo = new Sprite2D
        {
            Texture = round, Scale = Vector2.One * 95 / 256, ZIndex = 9,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
        };
        root.AddChild(g);
        g.AddChild(p);
        root.AddChild(halo);
        return new Actor { Group = g, Puppet = p, Material = m, Light = light, Halo = halo };
    }

    // ------------------------------------------------------------------ keys

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b && !paused)
        {
            if (b.Pressed) pressed = b.Position;
            else if (pressed is { } from)
            {
                pressed = null;
                // a short press is a blow, a line is a cut
                if (from.DistanceTo(b.Position) < 26) Strike(); else CutAlong(from, b.Position);
            }
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        switch (k.PhysicalKeycode)
        {
            case Key.Escape: hud.Paused = paused = !paused; pressed = null; break;
            case Key.X when paused: GetTree().Quit(); break;
            case Key.R: Mend(); break;
            case Key.M: New.Bare = !New.Bare; break;
            case Key.T: slow = !slow; break;
            case Key.F11:
                DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                break;
        }
    }

    private void Strike()
    {
        if (strikeLeft > 0 || New.Striking) return;
        strikeLeft = (float)LureGame.StrikeTime;
        New.Strike();
        struck = false;
        sounds.Play("swish", -8, 0.9f);
    }

    private void Mend()
    {
        New.Mend();
        foreach (var f in fallen) f.QueueFree();
        fallen.Clear();
        sounds.Play("cloth", -8, 1.2f);
    }

    // ------------------------------------------------------------------ the cut

    /// <summary>A line on the screen parts every cloth of the new hunter exactly there. What hangs on nothing any more falls.</summary>
    private int CutAlong(Vector2 from, Vector2 to)
    {
        int parted = 0;
        var toRoom = root.GetGlobalTransform().AffineInverse();
        foreach (var view in New.Cloths.ToList())
        {
            var place = view.GetGlobalTransform();
            var back = place.AffineInverse();
            parted += view.Cloth.Cut(D(back * from), D(back * to));
            // a fallen piece lives in the room, measured like the painting
            var outside = toRoom * place;
            foreach (var piece in view.Cloth.TakeLoose(p => D(outside * new Vector2((float)p.x, (float)p.y) / Paint)))
            {
                if (piece.PaintedArea() < Crumb) continue;
                piece.Push(new Vector2d(speed * side * Cloth.PerMetre, -50));
                Lay(view.Of(piece));
            }
        }
        foreach (var view in fallen.ToList())
        {
            var back = view.GetGlobalTransform().AffineInverse();
            parted += view.Cloth.Cut(D(back * from), D(back * to));
            var parts = view.Cloth.TakeLoose(p => p);
            fallen.Remove(view);
            view.QueueFree();
            foreach (var p in parts.Where(p => p.PaintedArea() >= Crumb)) Lay(view.Of(p));
        }
        while (fallen.Count > MostPieces) { fallen[0].QueueFree(); fallen.RemoveAt(0); }
        hud.Flash(from, to);
        sounds.Play("swish", -5, 1.3f);
        if (parted > 0)
        {
            sounds.Play("cloth", 0, 1.1f);
            hud.Done(parted);
        }
        return parted;
    }

    private void Lay(ClothView v)
    {
        v.Scale = Vector2.One * Paint;
        pieces.AddChild(v);
        fallen.Add(v);
    }

    private static Vector2d D(Vector2 v) => new(v.X, v.Y);

    // ------------------------------------------------------------------ time

    public override void _Process(double real)
    {
        if (paused) { hud.QueueRedraw(); return; }
        if (shot is null)
        {
            // while a line is drawn, time runs slowly, so that one can hit moving cloth
            bool drawing = pressed is { } p && p.DistanceTo(GetViewport().GetMousePosition()) >= 26;
            hud.Line = drawing ? (pressed!.Value, GetViewport().GetMousePosition()) : null;
            Pass((float)Math.Min(real, 0.1) * (drawing ? 0.25f : slow ? 0.3f : 1));
            return;
        }
        while (shotsAt.Count > 0 && ++frame < shotsAt.Peek() - 1) Pass(1 / 60f);
        Pass(1 / 60f);
        TakeShot();
    }

    private void Pass(float dt)
    {
        var watch = Stopwatch.StartNew();
        clock += dt;
        float want = Wish();
        speed = Mathf.MoveToward(speed, want == 0 ? 0 : WalkSpeed, dt * (want == 0 ? 6 : 4.5f));
        if (want != 0) side = Math.Sign(want);
        float before = x;
        x = Mathf.Clamp(x + side * speed * dt, Left, Right);
        float real = dt > 0 ? Mathf.Abs(x - before) / dt : 0;
        turned = Mathf.MoveToward(turned, side, dt * 15);
        strikeLeft = Mathf.Max(0, strikeLeft - dt);

        Old.Pose(new WatchActs(side, strikeLeft, true, lifts), real * side, dt);
        // the feet and the cloth go in steps of a sixtieth, the bones in every picture
        New.Pose(real, lifts, dt);
        behind = Mathf.Min(behind + dt * 60, 5);
        while (behind >= 1)
        {
            behind--;
            New.MoveCloth(real);
            foreach (var f in fallen) f.Cloth.Pass(p => p, default, (SideStage.Ground + 11) / Paint);
        }
        foreach (var f in fallen) f.QueueRedraw();
        lastCost = lastCost * 0.95 + watch.Elapsed.TotalMilliseconds * 0.05;
        Show(dt);
        hud.Pass(dt);
    }

    private float Wish()
    {
        if (!demo)
        {
            lifts = Input.IsMouseButtonPressed(MouseButton.Right) || Input.IsPhysicalKeyPressed(Key.Q);
            return (Pressed(Key.D) || Pressed(Key.Right) ? 1 : 0) - (Pressed(Key.A) || Pressed(Key.Left) ? 1 : 0);
        }
        // the same little tour every time: walk, lift the lantern, strike, be cut, walk back
        int step = (int)Mathf.Round(clock * 60) - 40;
        lifts = step is > 130 and < 220;
        if (step == 240) Strike();
        if (step == 335) CutBeside(new Vector2(-230, -205), new Vector2(60, -150));
        if (step == 420) CutBeside(new Vector2(-210, -330), new Vector2(0, -230));
        return step is > 0 and < 110 or > 300 and < 400 ? 1 : step is > 440 and < 540 ? -1 : 0;
        static bool Pressed(Key k) => Input.IsPhysicalKeyPressed(k);
    }

    /// <summary>A cut given in the measures of the figure, for pictures and the check without a player.</summary>
    private int CutBeside(Vector2 from, Vector2 to)
    {
        var place = New.GetGlobalTransform();
        return CutAlong(place * from, place * to);
    }

    // ------------------------------------------------------------------ picture

    private void Show(float dt)
    {
        camera = Mathf.Lerp(camera, x, 1 - Mathf.Exp(-3 * dt));
        shake *= Mathf.Exp(-12 * dt);
        root.Position = new Vector2(SideStage.Screen.X / 2 - camera * PerMetre * Zoom, 614 - SideStage.Ground * Zoom) + new Vector2(Mathf.Sin(clock * 140), Mathf.Cos(clock * 190)) * shake;
        sparks.NoDots();
        Place(stiff, x - Between / 2, side, Old.Glass, dt);
        Place(soft, x + Between / 2, Mathf.Abs(turned) < 0.3f ? 0.3f * side : turned, New.Glass, dt);
        pieces.Modulate = Lit(new Vector2(x * PerMetre, SideStage.Ground - 40));

        if (New.Falling)
        {
            var place = root.GetGlobalTransform().AffineInverse() * New.GetGlobalTransform();
            // the staff goes far between two pictures; the lines between make a round surface
            for (int i = 1; i <= 8; i++) sparks.Blade(1, place * New.OnStaff(200, i / 8f), place * New.OnStaff(405, i / 8f), new Color(1, 0.85f, 0.6f, 0.45f));
        }
        if (New.Striking && !struck && New.OnStaff(410).Y > -150)
        {
            struck = true;
            shake = 3;
            sounds.Play("thump", -9, 0.9f);
        }
        stepSound += speed * dt;
        if (stepSound > 0.62f) { stepSound = 0; sounds.Play("step", -18); }
        sparks.Pass(dt);
        var spot = root.Position + new Vector2((x - Between / 2) * PerMetre, SideStage.Ground + 11) * Zoom;
        hud.At(spot, spot + new Vector2(Between * PerMetre * Zoom, 0));
        hud.Slow = slow;
        hud.Bare = New.Bare ? $"{New.CornerCount} Eckpunkte, {lastCost.ToString("F1", CultureInfo.GetCultureInfo("de-DE"))} ms je Bild" : "";
    }

    /// <summary>The night, and both lanterns.</summary>
    private Color Lit(Vector2 at)
    {
        var sum = new Color(0.72f, 0.74f, 0.92f);
        foreach (var a in new[] { stiff, soft })
        {
            float k = a.Bright * Mathf.Pow(Mathf.Clamp(1 - a.Light.Position.DistanceTo(at) / (5 * PerMetre), 0, 1), 1.6f) * 0.55f;
            sum += new Color(Lamplight.R * k, Lamplight.G * k, Lamplight.B * k, 0);
        }
        return new Color(Mathf.Min(sum.R, 1.12f), Mathf.Min(sum.G, 1.08f), Mathf.Min(sum.B, 1.02f));
    }

    private void Place(Actor a, float at, float turn, Vector2 glass, float dt)
    {
        float k = PerMetre / a.Puppet.PerMetre;
        a.Puppet.Scale = new Vector2(k * turn, k);
        a.Group.Position = SideStage.At(at, 0) + new Vector2(0, a == soft ? 9 : 5);
        a.Bright = Mathf.Lerp(a.Bright, (lifts ? 1.15f : 0.6f) + 0.03f * Mathf.Sin(clock * 8 + at), 1 - Mathf.Exp(-7 * dt));
        var spot = a.Group.Position + glass * a.Puppet.Scale;
        (a.Light.Position, a.Light.Energy) = (spot, a.Bright * 0.8f);
        (a.Halo.Position, a.Halo.Modulate) = (spot, new Color(1, 0.58f, 0.2f, 0.55f * a.Bright));
        sparks.Dot(spot, 11, Amber with { A = 0.5f * a.Bright });
        sparks.Dot(spot, 6, new Color(1, 0.95f, 0.75f, Mathf.Min(1, a.Bright)));
        a.Puppet.Modulate = Lit(a.Group.Position + new Vector2(0, -120)) with { A = 1 };
        a.Material.SetShaderParameter("warm_from", new Vector2(turn, -0.4f).Normalized());
        a.Material.SetShaderParameter("warm_much", 0.35f + 0.3f * a.Bright);
    }

    // ------------------------------------------------------------------ checks

    /// <summary>Without a window: the tour of the demo, and what it cost.</summary>
    private void SmokeTest(string path)
    {
        SetProcess(false);
        demo = true;
        clock = 40 / 60f;
        double most = 0, sum = 0;
        int cuts = 0;
        for (int i = 0; i < 600; i++)
        {
            var watch = Stopwatch.StartNew();
            int had = fallen.Count;
            Pass(1 / 60f);
            cuts += fallen.Count - had;
            double ms = watch.Elapsed.TotalMilliseconds;
            sum += ms;
            if (i > 60) most = Math.Max(most, ms);
        }
        bool good = cuts >= 2 && fallen.All(f => f.Cloth.At.All(p => double.IsFinite(p.x) && double.IsFinite(p.y)));
        string line = string.Create(CultureInfo.InvariantCulture, $"SMOKE_{(good ? "OK" : "FAIL")} bend pieces={cuts} corners={New.CornerCount} mean={sum / 600:F2}ms most={most:F2}ms");
        GD.Print(line);
        System.IO.File.WriteAllText(path, line + "\n");
        GetTree().Quit(good ? 0 : 1);
    }

    private async void TakeShot()
    {
        if (shot is null || shotsAt.Count == 0 || frame < shotsAt.Peek()) return;
        shotsAt.Dequeue();
        bool end = shotsAt.Count == 0;
        SetProcess(false);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string path = end && shotCount == 0 ? shot : shot.Replace(".png", $"-{shotCount:00}.png");
        shotCount++;
        GetViewport().GetTexture().GetImage().SavePng(path);
        SetProcess(true);
        if (end) GetTree().Quit();
    }
}
