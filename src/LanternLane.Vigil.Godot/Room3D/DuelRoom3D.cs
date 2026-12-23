using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// One playable fight. <see cref="DuelSimulation"/> decides everything in flat space, 60 steps a second; this shows it. Start:
/// godot res://Room3D/DuelRoom3D.tscn -- [--demo=adapting|salter|parry|newcomer|lantern|sneak] [--show=cut|shadow|salt] [--seed=N] [--from=N] [--shot=file.png --at=N] [--smoke=file.txt] [--log]
/// </summary>
public partial class DuelRoom3D : Node3D
{
    private DuelSimulation sim = null!;
    private ChoirPlace place = null!;
    private Hunter3D hunter = null!;
    private Warden3D warden = null!;
    private Lurker3D? lurker;
    private DuelEffects effects = null!;
    private DuelSounds sounds = null!;
    private DuelHud hud = null!;
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!, rim = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial stone = null!, wall = null!, shine = null!, glow = null!, brightGlow = null!;
    private readonly List<Node> fight = new();

    /// <summary>How far the camera stands off. The telephoto view keeps upright things upright.</summary>
    private const double Distance = 22;

    private Vector2d look, shake;
    private double shaking, accumulator, lamp = 1, flash, spent, stepping;
    private int frame, steps, drawn;
    private uint seed = 1;
    private bool paused, log;

    // presses wait here until the next step of the rules takes them
    private bool blade, dodge, parry;
    /// <summary>The lessons come until somebody has been through them once.</summary>
    private const string LessonsDone = "user://duel_lessons_done";
    private bool teach;

    private DuelBots.Bot? demo;
    private Random demoDice = new(1);
    private Dictionary<string, double> demoNotes = new();
    private string? shot, show, smoke;
    private int from, shotAt = 60;

    public override void _Ready()
    {
        // the zip starts here; its second starter asks for the two rooms of the first version
        if (OS.GetCmdlineUserArgs().Contains("--rooms"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Scenes/Main.tscn");
            return;
        }
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) shotAt = int.Parse(a[5..]);
            if (a.StartsWith("--from=")) from = int.Parse(a[7..]);
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a == "--log") log = true;
            if (a.StartsWith("--smoke=")) (smoke, demo) = (a[8..], DuelBots.Adapting);
            if (a.StartsWith("--show=")) (show, demo) = (a[7..], DuelShow.Bot(a[7..]));
            if (a.StartsWith("--demo="))
                demo = a[7..] switch { "salter" => DuelBots.Salter, "parry" => DuelBots.Always(Habit.Parry), "idle" => DuelBots.Idle, "newcomer" => DuelBots.Newcomer, "lantern" => DuelBots.Flashing(DuelBots.Parrying), "sneak" => DuelBots.Sneaking(DuelBots.Adapting), _ => DuelBots.Adapting };
        }
        stone = Stage.Shade("stone");
        wall = Stage.Shade("stone");
        wall.SetShaderParameter("cutaway", true);
        shine = Stage.Shade("shine");
        glow = Stage.Shade("glow");
        brightGlow = Stage.Shade("glow");
        brightGlow.SetShaderParameter("strength", 2.2f);
        (halo, cone, ghostLight) = Stage.Lights(this);
        halo.OmniRange = 14;
        // the lantern hangs in front of the hunter; this keeps their back readable
        AddChild(rim = new OmniLight3D { LightColor = new Color(0.80f, 0.86f, 1f), LightEnergy = 0.9f, OmniRange = 1.9f, OmniAttenuation = 0.7f });
        cam = new Camera3D { Fov = 19, Near = 4, Far = 80 };
        AddChild(cam);
        cam.MakeCurrent();
        sounds = new DuelSounds();
        AddChild(sounds);
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(hud = new DuelHud { Quiet = demo != null && demo != DuelBots.Newcomer, OnScreen = (p, h) => cam.UnprojectPosition(MeshBin.ToGodot(p, h)) });
        teach = LessonsAreDue() || demo == DuelBots.Newcomer;
        Begin();
        for (int i = 0; i < from; i++) { StepOnce(); StepOnce(); }
        if (shot != null) for (int i = 0; i < shotAt; i++) StepOnce();
    }

    private bool LessonsAreDue() => demo == null && !global::Godot.FileAccess.FileExists(LessonsDone);

    private void Begin()
    {
        foreach (var n in fight) n.QueueFree();
        fight.Clear();
        lurker = null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        sim = new DuelSimulation(null, seed, lessons: demo == null || demo == DuelBots.Newcomer ? new DuelLessons(onlyTips: !teach) : null);
        if (show != null) DuelShow.Place(show, sim);
        demoDice = new Random((int)seed * 77 + 5);
        demoNotes = new();
        hud.Begin(sim);
        place = Add(new ChoirPlace(sim, stone, wall, shine, glow));
        hunter = Add(new Hunter3D(stone, brightGlow, sim.Hunter));
        warden = Add(new Warden3D(stone, glow, sim.Ghosts[0]));
        effects = Add(new DuelEffects(stone));
        look = Middle();
        blade = dodge = parry = false;
        GD.Print($"duel: built in {clock.ElapsedMilliseconds} ms, {place.Triangles} triangles");
    }

    private T Add<T>(T node) where T : Node
    {
        fight.Add(node);
        AddChild(node);
        return node;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb && !paused)
        {
            if (mb.ButtonIndex == MouseButton.Left) blade = true;
            if (mb.ButtonIndex == MouseButton.Right) parry = true;
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        switch (k.PhysicalKeycode)
        {
            case Key.Space when !paused: dodge = true; break;
            case Key.E when !paused: parry = true; break;
            case Key.Escape: paused = !paused; break;
            case Key.R when paused || sim.Won || sim.Lost: paused = false; seed++; teach = LessonsAreDue(); Begin(); break;
            case Key.L when paused: paused = false; seed++; teach = true; Begin(); break;
            case Key.Delete when paused: GetTree().Quit(); break;
            case Key.F11:
                DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                break;
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && demo == null) paused = true;
    }

    private DuelInput ReadPlayer()
    {
        static double Down(Key a, Key b) => Input.IsPhysicalKeyPressed(a) || Input.IsPhysicalKeyPressed(b) ? 1 : 0;
        var move = new Vector2d(Down(Key.D, Key.Right) - Down(Key.A, Key.Left), Down(Key.W, Key.Up) - Down(Key.S, Key.Down));
        var i = new DuelInput(move, Stage.MouseAt(cam, GetViewport().GetMousePosition()), Dodge: dodge, Parry: parry,
            SaltHeld: Input.IsPhysicalKeyPressed(Key.Shift), ShutterHeld: Input.IsPhysicalKeyPressed(Key.Q), BladeHeld: blade || Input.IsMouseButtonPressed(MouseButton.Left));
        blade = dodge = parry = false;
        return i;
    }

    private void StepOnce()
    {
        const double dt = DuelSimulation.Dt;
        steps++;
        bool held = sim.Pause > 0;
        sim.Step(demo?.Invoke(sim, demoDice, demoNotes) ?? ReadPlayer());
        foreach (var e in sim.Events)
        {
            effects.Tell(sim, e, warden.Tip);
            if (steps > from * 2) sounds.Tell(e, sim.Hunter);
            hud.Tell(e);
            if (e.Kind == DuelEventKind.Learned && sim.Lessons!.Over && demo == null)
            {
                using var f = global::Godot.FileAccess.Open(LessonsDone, global::Godot.FileAccess.ModeFlags.Write);
                f?.StoreString("1");
            }
            double kick = e.Kind switch
            {
                DuelEventKind.HunterHurt => 0.16, DuelEventKind.StoneShattered or DuelEventKind.ChunkHit => 0.14, DuelEventKind.StoneCut or DuelEventKind.ArmourCut or DuelEventKind.Pinned => 0.08,
                DuelEventKind.Parried => 0.07, DuelEventKind.Wound or DuelEventKind.Clang => 0.035, DuelEventKind.GhostGone => 0.10, _ => 0
            };
            shaking = Math.Max(shaking, kick);
            if (e.Kind == DuelEventKind.LanternFlash) flash = 1;
            if (e.Kind == DuelEventKind.LurkerCame) lurker = Add(new Lurker3D(glow, sim.Ghosts[^1]));
            if (log && e.Kind != DuelEventKind.Step) GD.Print($"event {sim.Time:0.00} {e.Kind} {e.Amount:0.0} at {e.At.x:0.0} {e.At.y:0.0}, hunter {sim.Hunter.x:0.0} {sim.Hunter.y:0.0}, stroke {sim.CutFrom} {sim.CutTo}");
        }
        hud.Step(dt);
        effects.Step(dt, sim);
        shaking *= Math.Exp(-9 * dt);
        shake = new Vector2d(Math.Sin(steps * 1.9), Math.Cos(steps * 2.7)) * shaking;
        look += (Middle() - look) * (1 - Math.Exp(-3.0 * dt));
        // each charge makes the lantern brighter; after the flash it burns low and recovers in the last second
        double burns = sim.ShutterClosed || sim.Lost ? 0 : sim.Low > 0 ? 0.30 + 0.60 * Math.Max(0, 1 - sim.Low) : 0.90 + 0.13 * sim.Charge;
        lamp += (burns - lamp) * (1 - Math.Exp(-16 * dt));
        flash *= Math.Exp(-6 * dt);
        // when something lands, the figures stand still for a moment
        if (held || sim.Lessons is { Waiting: true }) return;
        hunter.Act(sim);
        hunter.Step(dt, sim.Hunter, sim.HunterVelocity, sim.Aim);
        var w = sim.Ghosts[0];
        if (w.Alive) warden.Step(dt, w, sim.Hunter);
        if (lurker != null && sim.Ghosts[1].Alive) lurker.Step(dt, sim.Ghosts[1], sim.Light.IsLit(sim.Ghosts[1].Position));
    }

    /// <summary>The camera looks between the hunter and the nearest ghost, and stays with the room.</summary>
    private Vector2d Middle()
    {
        var g = sim.Ghosts.Where(g => g.Alive).OrderBy(g => (g.Position - sim.Hunter).Length).FirstOrDefault();
        var m = g == null ? sim.Hunter : sim.Hunter * 0.62 + g.Position * 0.38;
        return new Vector2d(Math.Clamp(m.x, 4.8, 13.2), Math.Clamp(m.y, 3.6, 9.2));
    }

    public override void _Process(double delta)
    {
        frame++;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        hud.Paused = paused;
        if (paused) return;
        if (shot == null)
        {
            accumulator = Math.Min(accumulator + delta, 0.1);
            while (accumulator >= DuelSimulation.Dt - 1e-6)
            {
                accumulator -= DuelSimulation.Dt;
                StepOnce();
            }
            stepping += clock.Elapsed.TotalMilliseconds;
        }
        place.Refresh();
        place.Animate();
        hunter.Draw();
        var w = sim.Ghosts[0];
        warden.Visible = w.Alive;
        if (w.Alive) warden.Draw(w);
        if (lurker != null)
        {
            lurker.Visible = sim.Ghosts[1].Alive;
            if (lurker.Visible) lurker.Draw(sim.Ghosts[1]);
        }
        warden.SeenThrough = MeshBin.ToGodot(sim.Hunter, 0.7);
        if (lurker != null) lurker.SeenThrough = MeshBin.ToGodot(sim.Hunter, 0.7);
        effects.Draw(sim);

        var eye = sim.Eye;
        halo.Position = cone.Position = MeshBin.ToGodot(eye, Hunter3D.LanternHeight);
        cone.LookAt(MeshBin.ToGodot(eye + sim.Aim * 5, 0.55), Vector3.Up);
        rim.Position = MeshBin.ToGodot(sim.Hunter - sim.Aim * 0.5 + new Vector2d(0, -0.5), 1.7);
        halo.LightEnergy = (float)(1.9 * lamp + 9 * flash);
        cone.LightEnergy = (float)(6 * lamp);
        ghostLight.Position = MeshBin.ToGodot(w.Position, 0.9);
        ghostLight.LightEnergy = w.Alive ? w.InDark ? 0.6f : 1.4f : 0;
        var none = new Vector3(0, -100, 0);
        wall.SetShaderParameter("figures", new[]
        {
            MeshBin.ToGodot(sim.Hunter, 0.8), w.Alive ? MeshBin.ToGodot(w.Position, 1.1) : none,
            sim.Ghosts.Count > 1 && sim.Ghosts[1].Alive ? MeshBin.ToGodot(sim.Ghosts[1].Position, 0.6) : none, none
        });
        Stage.Look(cam, look + shake, Distance);

        spent += clock.Elapsed.TotalMilliseconds;
        drawn++;
        if (log && drawn % 120 == 0) GD.Print($"duel: {stepping / steps:0.0} ms per step, {(spent - stepping) / drawn:0.0} ms per drawing, {Engine.GetFramesPerSecond()} frames a second");
        if (smoke != null && drawn == 6)
        {
            // one whole fight without a person, to see that an exported program works: rules, meshes, sounds and text
            while (!sim.Won && !sim.Lost && sim.Time < 120) StepOnce();
            System.IO.File.WriteAllText(smoke, $"SMOKE_OK duel won={sim.Won} lost={sim.Lost} time={sim.Time:0} attacks={sim.Attacks} triangles={place.Triangles} pieces={sim.Pieces.Count}\n");
            GetTree().Quit();
        }
        if (shot != null && drawn == 6)
        {
            GD.Print($"duel: {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draw calls, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} primitives, time {sim.Time:0.00}, {sim.State}, {string.Join(", ", sim.Ghosts.Select(g => $"{g.Kind} {g.Mood} {g.Attack?.Shape}"))}");
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GetTree().Quit();
        }
    }
}
