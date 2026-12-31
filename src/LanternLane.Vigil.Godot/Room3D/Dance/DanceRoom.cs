using Godot;
using g3;
using LanternLane.Vigil.Core.Dance;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The 3D Geometric Sword Dance (docs/vigil/dance-trial.md):
/// entrance hall, intact iron Guard, orbit lock-on ON by default, zero i-frames,
/// single-button directional 3D evades (Space), physical guard/deflect (RMB),
/// shove &amp; dodge-kick combos with WallSlam (F), and tap-combo / hold-heavy (LMB / E).
/// CLI flags: --dance, --seed=N, --practice, --demo[=dancer|slow|duck|hop|guard|shove],
/// --at=N[,M,...], --shot=file.png, --film=folder, --smoke=file.txt, --log, --pause.
/// </summary>
public sealed partial class DanceRoom : Node3D
{
    private DanceFight fight = null!;
    private DuelSimulation visit = null!;
    private ChoirPlace place = null!;
    private DanceDuelist guard = null!;
    private DanceHunter hunter = null!;
    private DanceEffects effects = null!;
    private readonly List<Node> cast = new();
    private DuelSounds sounds = null!;
    private DuelAmbience ambience = null!;
    private DanceMenu menu = null!;
    private DanceSettings settings = null!;
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!, rim = null!, onGuard = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial wall = null!, glow = null!;

    private const double Rest = -0.14, PivotHigh = 1.48, Beside = 0.58, Back = 3.55;
    private double yaw = Math.PI / 2, pitch = Rest, back = Back, aside, shaking, accumulator, clock;
    private bool strike, heavy, evade, shove, locked = true, demo, practiceArg;
    private bool lmbDown, lmbHeavyFired;
    private double lmbHeld;
    private uint seed;
    private Func<uint, DanceBot> player = s => new DanceBot(DanceBotKind.Dancer, s);
    private DanceBot? bot;
    private readonly List<(double In, string Name, Vector3d At, double Loud, double Pitch)> later = new();

    private string? film, shot, smoke;
    private int[] stops = { 120 };
    private int stop, steps, still, drawn;
    private bool showPause, log;

    public override void _Ready()
    {
        seed = (uint)(Time.GetTicksUsec() % 100000) + 1;
        Gloom.Without(OS.GetCmdlineUserArgs());
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a == "--practice") practiceArg = true;
            if (a.StartsWith("--film=")) film = a[7..];
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) stops = a[5..].Split(',').Select(int.Parse).ToArray();
            if (a == "--log") log = true;
            if (a == "--pause") showPause = true;
            if (a.StartsWith("--smoke=")) (smoke, demo) = (a[8..], true);
            if (!a.StartsWith("--demo")) continue;
            demo = true;
            player = a.Length <= 7 ? s => new DanceBot(DanceBotKind.Dancer, s) : a[7..] switch
            {
                "slow" => s => new DanceBot(DanceBotKind.Slow, s),
                "duck" => s => new DanceBot(DanceBotKind.OnlyDuck, s),
                "hop" => s => new DanceBot(DanceBotKind.OnlyHop, s),
                "guard" => s => new DanceBot(DanceBotKind.OnlyGuard, s),
                "shove" => s => new DanceBot(DanceBotKind.OnlyShove, s),
                _ => s => new DanceBot(DanceBotKind.Dancer, s)
            };
        }
        bool captureMode = film != null || shot != null;
        settings = demo || captureMode ? new DanceSettings { Practice = practiceArg } : DanceSettings.Load();
        if (practiceArg) settings.Practice = true;

        visit = EntranceHall.Enter("front", 1, beaten: true);
        (Stage.Loft, Stage.Stair, Stage.Swell) = (null, null, null);
        var rock = Stage.Shade("stone");
        rock.SetShaderParameter("rough", 1f);
        glow = Stage.Shade("glow");
        (var slabs, wall) = new HallRoom().Stone();
        (halo, cone, ghostLight) = Stage.Lights(this);
        (halo.OmniRange, halo.OmniAttenuation) = (15, 1.55f);
        halo.LightColor = cone.LightColor = Gloom.Amber;
        foreach (var moon in GetTree().GetNodesInGroup("moon")) ((Light3D)moon).Visible = false;
        AddChild(rim = new OmniLight3D { LightColor = new Color(0.96f, 0.93f, 0.95f), OmniRange = 2.6f, OmniAttenuation = 0.65f, LightVolumetricFogEnergy = 0 });
        AddChild(onGuard = new OmniLight3D { LightColor = Gloom.Amber, OmniRange = 10, OmniAttenuation = 0.50f, LightCullMask = DanceDuelist.Layer, LightVolumetricFogEnergy = 0 });
        halo.LightCullMask = cone.LightCullMask = ~DanceDuelist.Layer;
        AddChild(cam = new Camera3D { Fov = 62, Near = 0.08f, Far = 80, Environment = Gloom.Air() });
        cam.MakeCurrent();
        AddChild(place = new ChoirPlace(visit, rock, slabs, wall, Stage.Shade("shine"), glow, true, villa: true));
        Surfaces.Everywhere("vault", 1f);

        AddChild(sounds = new DuelSounds());
        AddChild(ambience = new DuelAmbience());
        DuelSounds.Echo(choir: true);
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(menu = new DanceMenu
        {
            Settings = settings,
            Quiet = captureMode,
            Resume = () => Pause(false),
            Restart = () => { Pause(false); Again(); },
            Changed = () => { settings.Save(); ShowPicture(); }
        });
        layer.AddChild(new FrameTimes());
        ShowPicture();
        Begin();
        if (!demo && !captureMode) Input.MouseMode = Input.MouseModeEnum.Captured;
        if (showPause) menu.Open(true);
    }

    private void ShowPicture()
    {
        Picture.Apply(this, Picture.Choose(settings.Picture ?? (demo || film != null || shot != null ? PictureLevel.High : null)));
        if (Picture.Bounce && !place.GetChildren().OfType<VoxelGI>().Any()) StrongLight.Bounce(place);
    }

    private void Again()
    {
        seed++;
        Begin();
    }

    private void Begin()
    {
        foreach (var n in cast) n.QueueFree();
        cast.Clear();
        later.Clear();
        fight = new DanceFight(seed) { Practice = settings.Practice };
        bot = demo ? player(seed) : null;
        menu.Fight = fight;
        cast.Add(guard = new DanceDuelist(glow));
        cast.Add(hunter = new DanceHunter());
        cast.Add(effects = new DanceEffects());
        foreach (var n in cast) AddChild(n);
        (yaw, pitch, back) = (Towards(fight.Guard.Position), Rest, Back);
        strike = heavy = evade = shove = lmbDown = lmbHeavyFired = false;
        lmbHeld = shaking = aside = 0;
        locked = true;
    }

    private void Pause(bool on)
    {
        menu.Open(on);
        if (!demo && film == null && shot == null) Input.MouseMode = on ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        strike = heavy = evade = shove = lmbDown = lmbHeavyFired = false;
    }

    public override void _ExitTree() => Input.MouseMode = Input.MouseModeEnum.Visible;

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && !demo && film == null && shot == null && menu is { Paused: false }) Pause(true);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F11 }) { DuelMenu.SwitchFullScreen(); return; }
        if (menu.Paused) { menu.Handle(e); return; }
        if (e is InputEventMouseMotion move)
        {
            double fast = 0.00045 * settings.Mouse;
            if (!locked) yaw -= move.Relative.X * fast;
            pitch = Math.Clamp(pitch - move.Relative.Y * fast * (settings.Turned ? -1 : 1), -0.75, 0.55);
            return;
        }
        switch (e)
        {
            case InputEventMouseButton m:
                if (m.ButtonIndex == MouseButton.Left)
                {
                    if (m.Pressed) { lmbDown = true; lmbHeld = 0; lmbHeavyFired = false; }
                    else
                    {
                        if (lmbDown && !lmbHeavyFired) strike = true;
                        lmbDown = false;
                        lmbHeavyFired = false;
                    }
                }
                else if (m.Pressed)
                {
                    switch (m.ButtonIndex)
                    {
                        case MouseButton.Xbutton1 or MouseButton.Xbutton2: heavy = true; break;
                        case MouseButton.Middle: locked = !locked; break;
                    }
                }
                break;
            case InputEventKey { Pressed: true, Echo: false } k:
                switch (k.PhysicalKeycode)
                {
                    case Key.Space: evade = true; break;
                    case Key.F: shove = true; break;
                    case Key.E: heavy = true; break;
                    case Key.Tab: locked = !locked; break;
                    case Key.H: settings.Bars = !settings.Bars; settings.Save(); break;
                    case Key.Escape: Pause(true); break;
                    case Key.R: Again(); break;
                }
                break;
        }
    }

    private double Apart => Math.Max(1.4, fight.Hunter.Position.Distance(fight.Guard.Position));
    private double Look => yaw - Math.Asin(Math.Min(0.9, Beside / Math.Max(1.0, fight.Hunter.Position.Distance(fight.Guard.Position))));
    private double Towards(Vector2d at) => Math.Atan2(at.y - fight.Hunter.Position.y, at.x - fight.Hunter.Position.x) + Math.Asin(Beside / Apart);
    private Vector2d Ahead => new(Math.Cos(yaw), Math.Sin(yaw));

    private DanceInput Read()
    {
        static double Way(Key plus, Key plus2, Key minus, Key minus2) =>
            (Input.IsPhysicalKeyPressed(plus) || Input.IsPhysicalKeyPressed(plus2) ? 1 : 0) - (Input.IsPhysicalKeyPressed(minus) || Input.IsPhysicalKeyPressed(minus2) ? 1 : 0);

        Vector2d toGuard = fight.Guard.Position - fight.Hunter.Position;
        Vector2d forward = locked && toGuard.Length > 1e-6 ? toGuard.Normalized : Ahead;
        Vector2d right = new(forward.y, -forward.x);
        var move = forward * Way(Key.W, Key.Up, Key.S, Key.Down) + right * Way(Key.D, Key.Right, Key.A, Key.Left);
        bool guardHeld = Input.IsMouseButtonPressed(MouseButton.Right);
        var i = new DanceInput(move, locked ? Math.Atan2(forward.y, forward.x) : Look, strike, heavy, guardHeld, evade, shove);
        strike = heavy = evade = shove = false;
        return i;
    }

    private void StepOnce()
    {
        const double dt = DanceFight.Dt;
        steps++;
        clock += dt;
        if (lmbDown && !lmbHeavyFired)
        {
            lmbHeld += dt;
            if (lmbHeld >= 0.20) { heavy = true; lmbHeavyFired = true; }
        }
        DanceInput input;
        if (bot != null)
        {
            input = bot.Act(fight);
            yaw += Math.IEEERemainder(input.Look + Math.Asin(Beside / Apart) - yaw, Math.PI * 2) * (1 - Math.Exp(-10 * dt));
        }
        else
        {
            if (locked && !fight.Won)
                yaw += Math.IEEERemainder(Towards(fight.Guard.Position) - yaw, Math.PI * 2) * (1 - Math.Exp(-13 * dt));
            input = Read();
        }
        fight.Step(input);
        foreach (var e in fight.Events) Tell(e);
        for (int i = later.Count - 1; i >= 0; i--)
        {
            later[i] = later[i] with { In = later[i].In - dt };
            if (later[i].In > 0) continue;
            var l = later[i];
            later.RemoveAt(i);
            Sound(l.Name, l.At, l.Loud, l.Pitch);
        }
        shaking *= Math.Exp(-10 * dt);
        if (fight.Hold > 0) return;
        effects.Step(dt, fight);
        hunter.Step(dt, fight);
        guard.Step(dt, fight);
    }

    private void Tell(DanceEvent e)
    {
        if (log && e.Kind != DanceEventKind.Step)
            GD.Print($"dance {fight.Time:0.00} {(e.Who == 0 ? "hunter" : "guard")} {e.Kind} {e.Part} {e.Amount:0.0} tempo={fight.Tempo}");
        effects.Tell(fight, e);
        guard.Tell(e);
        shaking = Math.Max(shaking, e.Kind switch
        {
            DanceEventKind.HunterHurt => 0.052,
            DanceEventKind.WallSlam => 0.060,
            DanceEventKind.FinisherHit => 0.055,
            DanceEventKind.PostureBreak => 0.048,
            DanceEventKind.Deflected => 0.032,
            DanceEventKind.HeavyHit => 0.028,
            DanceEventKind.ShoveHit => 0.024,
            DanceEventKind.GuardBroken => 0.042,
            DanceEventKind.GuardClash => 0.022,
            DanceEventKind.PhaseTwo => 0.045,
            _ => 0
        });
        if (!menu.Quiet)
        {
            switch (e.Kind)
            {
                case DanceEventKind.Graze: menu.Say("Streifschritt!", 1.1); break;
                case DanceEventKind.Deflected: menu.Say("Pariert!", 1.1); break;
                case DanceEventKind.WallSlam: menu.Say("An die Wand!", 1.4); break;
                case DanceEventKind.PostureBreak: menu.Say("Stand gebrochen!", 1.5); break;
                case DanceEventKind.PhaseTwo: menu.Say("Zweiter Takt", 1.8); break;
                case DanceEventKind.GuardBroken: menu.Say("Deckung gebrochen!", 1.3); break;
            }
        }
        Hear(e);
    }

    private void Sound(string name, Vector3d at, double loud, double pitch = 1)
    {
        var d = at.xy - fight.Hunter.Position;
        sounds.Play(name, new Vector2d(d.Dot(new Vector2d(Ahead.y, -Ahead.x)), d.Dot(Ahead)), Vector2d.Zero, loud, pitch);
    }

    private void Hear(DanceEvent e)
    {
        void Late(double after, string name, double loud, double pitch = 1) => later.Add((after, name, e.At, loud, pitch));
        void Now(string name, double loud, double pitch = 1) => Sound(name, e.At, loud, pitch);
        switch (e.Kind)
        {
            case DanceEventKind.Step when e.Who == 0: Now("step", -18); break;
            case DanceEventKind.Step: Now("step", -13, 0.72); Now("clank", -27, 0.72); break;
            case DanceEventKind.Windup when e.Who == 1: Now("windup", -9, 0.92 + 0.07 * ((int)e.Amount % 5)); break;
            case DanceEventKind.Swing when e.Who == 1: Now("swish", -4, 0.74); Now("cut", -10, 0.85); break;
            case DanceEventKind.Swing: Now("swish", e.Amount == 3 ? -6 : e.Amount > 0 ? -5 : -9, e.Amount == 3 ? 0.70 : e.Amount > 0 ? 0.82 : 1.08); break;
            case DanceEventKind.Evade: Now("cloth", -5, 1.05); Now("dodge", -12, 1.10); break;
            case DanceEventKind.Hit: Now("steel", -3, 1.08); Now("clank", -8, 1.05); break;
            case DanceEventKind.HeavyHit: Now("steel", -1, 0.86); Now("armour", -10, 0.95); break;
            case DanceEventKind.FinisherHit: Now("steel", 0, 0.75); Now("thump", -2, 0.8); Now("gone", -6, 1.1); break;
            case DanceEventKind.ShoveHit: Now("thump", -2, 0.85); Now("clank", -9, 0.78); break;
            case DanceEventKind.WallSlam: Now("thump", 0, 0.65); Now("rock", -2, 0.85); Now("armour", -6, 0.72); break;
            case DanceEventKind.GuardClash: Now("steel", -2, 0.98); Now("clang", -9, 0.92); break;
            case DanceEventKind.Deflected: Now("steel", 0, 1.25); Now("clang", -4, 1.18); break;
            case DanceEventKind.Graze: Now("swing", -9, 1.45); Now("glass", -14, 1.25); break;
            case DanceEventKind.PostureBreak: Now("clang", -2, 0.72); Now("glass", -5, 0.90); break;
            case DanceEventKind.GuardBroken: Now("thump", -1, 0.80); Now("clank", -5, 0.68); break;
            case DanceEventKind.PhaseTwo: Now("clang", -3, 0.65); Late(0.18, "windup", -8, 1.15); break;
            case DanceEventKind.Stone: Now("clank", -4, 0.8); Now("rock", -8, 1.2); break;
            case DanceEventKind.HunterHurt: Now("thump", 0, 0.9); Now("cloth", -5, 0.8); Now("hurt", -7); break;
            case DanceEventKind.HunterDown: Now("lost", -5); break;
            case DanceEventKind.GuardDown: Now("gone", -3); Late(0.75, "won", -7); break;
        }
    }

    public override void _Process(double delta)
    {
        ambience.Follow(fight.Won, fight.Lost, fight.Over ? 0 : fight.Guard.State is DanceState.Windup or DanceState.Strike ? 1 : 0.72, fight.Hunter.Hp / DanceFight.HunterMaxHp, menu.Paused, delta);
        menu.Locked = locked;
        bool capturing = film != null || shot != null;
        if (!capturing && !menu.Paused)
        {
            accumulator = Math.Min(accumulator + delta, 0.1);
            while (accumulator >= DanceFight.Dt - 1e-6)
            {
                accumulator -= DanceFight.Dt;
                StepOnce();
            }
            if (demo && smoke == null && fight.Over && (fight.Hunter.Timer > 3.5 || fight.Guard.Timer > 3.5)) Again();
        }
        else if (capturing && still == 0)
        {
            while (steps < stops[stop]) StepOnce();
        }
        visit.Hunter = fight.Hunter.Position;
        place.Refresh();
        place.Animate();
        if (!menu.Paused || drawn == 0 || capturing) Aim(capturing ? 0 : delta);
        hunter.Draw(fight, cam.Position);
        guard.Draw(fight);
        effects.Draw(fight, cam.Position);
        place.Seen(cam.Position);
        Light();
        place.Shafts(capturing ? 1 : delta, cam.Position);
        drawn++;
        if (smoke != null && drawn == 6) Smoke();
        if (!capturing || ++still < 6) return;
        still = 0;
        string path = film != null
            ? $"{film}/{stops[stop]:00000}.png"
            : stops.Length == 1
                ? shot!
                : $"{System.IO.Path.GetDirectoryName(shot!) ?? "."}/{System.IO.Path.GetFileNameWithoutExtension(shot!)}_{stops[stop]:0000}.png";
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"dance: step {steps}, time {fight.Time:0.0}, hunter {fight.Hunter.Hp:0} {fight.Hunter.State} ({fight.Hunter.Blow}), guard {fight.Guard.Hp:0}/{DanceFight.GuardMaxHp} post={fight.Guard.Posture:0} {fight.Guard.State} {fight.Guard.Blow}, tempo={fight.Tempo}, grazes={fight.Grazes}, deflects={fight.Deflects}, shoves={fight.Shoves}, slams={fight.WallSlams}");
        if (++stop == stops.Length) GetTree().Quit();
    }

    private void Aim(double delta)
    {
        double turn = yaw, tilt = pitch, far = Back;
        Vector2d ahead = new(Math.Cos(turn), Math.Sin(turn)), right = new(ahead.y, -ahead.x);
        Vector2d at = fight.Hunter.Position;
        double side = Beside * Free(at, at + right * Beside);
        var pivot = at + right * side;
        double level = far * Math.Cos(tilt);
        Vector2d Behind(double off) => pivot - new Vector2d(Math.Cos(turn + off), Math.Sin(turn + off)) * level;
        double wanted = 0, best = double.MinValue;
        for (int i = -8; i <= 8; i++)
        {
            double off = i * Math.PI / 18, worth = Math.Min(far * Free(pivot, Behind(off)), 2.3) - 0.8 * Math.Abs(off) - 0.25 * Math.Abs(off - aside);
            if (worth > best) (best, wanted) = (worth, off);
        }
        aside += (wanted - aside) * (delta == 0 ? 1 : 1 - Math.Exp(-6 * delta));
        double share = Free(pivot, Behind(aside));
        double want = far * share;
        back = want < back || delta == 0 ? want : back + (want - back) * (1 - Math.Exp(-5 * delta));
        double close = Math.Clamp(1 - back / far, 0, 1), high = Math.Clamp(PivotHigh + 1.05 * close * close - Math.Sin(tilt) * back, 0.35, 3.9);
        var shake = new Vector3((float)(Math.Sin(clock * 91) * shaking), (float)(Math.Cos(clock * 77) * shaking), 0);
        cam.Position = MeshBin.ToGodot(pivot + (Behind(aside) - pivot) * (back / far), high);
        cam.LookAt(MeshBin.ToGodot(at + right * Beside + ahead * Apart, PivotHigh + Math.Tan(tilt) * Apart), Vector3.Up);
        cam.Position += cam.Basis * shake;
    }

    private double Free(Vector2d a, Vector2d b)
    {
        const double body = 0.26;
        double free = Math.Max(0, (fight.Room.Stone(a, b, body) ?? 1.02) - 0.02);
        for (double t = 0.04; t <= free; t += 0.04)
        {
            var p = a + (b - a) * t;
            if (!fight.Room.Outer.Contains(p) || Math.Sqrt(fight.Room.Outer.DistanceSquared(p)) < body) return t - 0.04;
        }
        return Math.Min(1, free);
    }

    private void Light()
    {
        bool strong = StrongLight.Runs;
        double health = fight.Hunter.Hp / DanceFight.HunterMaxHp;
        double tempoGlow = 1.0 + 0.16 * fight.Tempo + (fight.CounterWindow > 0 ? 0.35 : 0);
        double lamp = fight.Lost ? 0.25 * Math.Max(0, 1 - fight.Hunter.Timer) : (0.80 + 0.20 * health + 0.02 * Math.Sin(clock * 13)) * tempoGlow;
        var ahead = fight.Hunter.Facing;
        halo.Position = cone.Position = MeshBin.ToGodot(fight.Lantern);
        cone.LookAt(MeshBin.ToGodot(fight.Hunter.Position + ahead * 5, Math.Clamp(PivotHigh + Math.Tan(pitch) * 5, 0.2, 3.0)), Vector3.Up);
        halo.LightEnergy = (float)((strong ? 5.2 : 1.0) * lamp);
        cone.LightEnergy = (float)((strong ? 6.5 : 2.4) * lamp);
        onGuard.Position = halo.Position;
        onGuard.LightEnergy = (float)((strong ? 1.9 : 5.4) * lamp) * (fight.Room.Stone(fight.Hunter.Position, fight.Guard.Position) == null ? 1 : 0.25f);
        rim.Position = MeshBin.ToGodot(fight.Hunter.Position - Ahead * 0.9 + new Vector2d(Ahead.y, -Ahead.x) * 0.5, 1.9);
        rim.LightEnergy = strong ? 1.2f : 0.55f;
        ghostLight.Position = MeshBin.ToGodot(fight.Guard.Position + (fight.Hunter.Position - fight.Guard.Position).Normalized * 0.45, 1.25);
        ghostLight.LightColor = fight.PhaseTwo ? new Color(1.0f, 0.72f, 0.30f) : new Color(0.45f, 0.78f, 1.0f);
        ghostLight.LightEnergy = (float)((fight.PhaseTwo ? 0.95 : 0.55) * (fight.Won ? 0 : 1) * (strong ? 1 : 0.65f));
        var none = new Vector3(0, -100, 0);
        var nobody = new[] { none, none, none, none };
        wall.SetShaderParameter("figures", nobody);
        Surfaces.Everywhere("figures", nobody);
    }

    private void Smoke()
    {
        int won = 0, grazes = 0, deflects = 0, shoves = 0, slams = 0;
        for (int i = 0; i < 2; i++)
        {
            var sim = DanceBot.Play((uint)(10 + i), DanceBotKind.Dancer, 160);
            if (sim.Won) won++;
            grazes += sim.Grazes;
            deflects += sim.Deflects;
            shoves += sim.Shoves;
            slams += sim.WallSlams;
        }
        System.IO.File.WriteAllText(smoke!, $"SMOKE_OK dance fights=2 won={won} grazes={grazes} deflects={deflects} shoves={shoves} slams={slams}\n");
        GetTree().Quit();
    }
}
