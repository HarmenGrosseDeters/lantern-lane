using Godot;
using g3;
using LanternLane.Vigil.Core.Armour;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The armour trial (docs/vigil/armour-trial.md): the entrance hall of the villa, one guard in plate, a camera behind the hunter that the mouse turns.
/// <see cref="ArmourFight"/> decides everything, 60 steps a second; this shows it. After `--`: --armour starts it, --seed=N,
/// --demo[=slow|left|right|back|glare|hammer] lets a practice player fight, --film=folder --at=60,200 saves pictures after so many steps,
/// --look=yaw,pitch,distance (degrees) turns the camera for them, --close=degrees looks at the guard, --pause opens the pause on them, --log prints what happens, --smoke=file plays one fight and reports.
/// </summary>
public sealed partial class ArmourRoom : Node3D
{
    private ArmourFight fight = null!;
    /// <summary>An empty visit to the hall: what builds and lights the room asks it where the hunter is.</summary>
    private DuelSimulation visit = null!;
    private ChoirPlace place = null!;
    private PlatedGuard guard = null!;
    private SwiftHunter hunter = null!;
    private SwiftEffects effects = null!;
    private FallenIron iron = null!;
    private readonly List<Node> cast = new();
    private DuelSounds sounds = null!;
    private DuelAmbience ambience = null!;
    private SwiftMenu menu = null!;
    private SwiftSettings settings = null!;
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!, rim = null!, onGuard = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial wall = null!, glow = null!;

    private const double Rest = -0.20, PivotHigh = 1.65, Beside = 0.52, Back = 3.1;
    private double yaw = Math.PI / 2, pitch = Rest, back = Back, aside, shaking, flash, accumulator, clock;
    private bool strike, heavy, dodge, glare, locked, demo;
    private uint seed;
    private Func<uint, ArmourBots> player = ArmourBots.Varied;
    private ArmourBots? bot;
    private readonly HashSet<SwiftHabit> told = new();
    private readonly List<(double In, string Name, Vector3d At, double Loud, double Pitch)> later = new();

    private string? film, smoke;
    private int[] stops = { 120 };
    private int stop, steps, still, drawn;
    private double[]? stand;
    private bool showPause, log;
    private double? around;

    public override void _Ready()
    {
        seed = (uint)(Time.GetTicksUsec() % 100000) + 1;
        Gloom.Without(OS.GetCmdlineUserArgs());
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a.StartsWith("--film=")) film = a[7..];
            if (a.StartsWith("--at=")) stops = a[5..].Split(',').Select(int.Parse).ToArray();
            if (a.StartsWith("--look=")) stand = a[7..].Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            if (a.StartsWith("--close=")) around = double.Parse(a[8..], System.Globalization.CultureInfo.InvariantCulture);
            if (a == "--log") log = true;
            if (a == "--pause") showPause = true;
            if (a.StartsWith("--smoke=")) (smoke, demo) = (a[8..], true);
            if (!a.StartsWith("--demo")) continue;
            demo = true;
            player = a.Length <= 7 ? ArmourBots.Varied : a[7..] switch
            {
                "slow" => ArmourBots.Slow, "left" => s => ArmourBots.Always(s, SwiftHabit.Left), "right" => s => ArmourBots.Always(s, SwiftHabit.Right), "back" => s => ArmourBots.Always(s, SwiftHabit.Back),
                "glare" => s => ArmourBots.Always(s, SwiftHabit.Glare), "hammer" => s => ArmourBots.Hammer(s, 1.4), _ => ArmourBots.Varied
            };
        }
        settings = demo || film != null ? new SwiftSettings() : SwiftSettings.Load();

        visit = EntranceHall.Enter("front", 1, beaten: true);
        (Stage.Loft, Stage.Stair, Stage.Swell) = (null, null, null);
        var rock = Stage.Shade("stone");
        rock.SetShaderParameter("rough", 1f);
        glow = Stage.Shade("glow");
        (var slabs, wall) = new HallRoom().Stone();
        (halo, cone, ghostLight) = Stage.Lights(this);
        (halo.OmniRange, halo.OmniAttenuation) = (14, 1.6f);
        halo.LightColor = cone.LightColor = Gloom.Amber;
        foreach (var moon in GetTree().GetNodesInGroup("moon")) ((Light3D)moon).Visible = false;
        // the lantern hangs before the hunter, and the camera sees their back
        AddChild(rim = new OmniLight3D { LightColor = new Color(0.95f, 0.92f, 0.94f), OmniRange = 2.2f, OmniAttenuation = 0.7f, LightVolumetricFogEnergy = 0 });
        // iron an arm's length from the lantern would only be white: the guard has a softer light of his own from the same flame
        AddChild(onGuard = new OmniLight3D { LightColor = Gloom.Amber, OmniRange = 9, OmniAttenuation = 0.55f, LightCullMask = PlatedGuard.Layer, LightVolumetricFogEnergy = 0 });
        halo.LightCullMask = cone.LightCullMask = ~PlatedGuard.Layer;
        AddChild(cam = new Camera3D { Fov = 60, Near = 0.08f, Far = 80, Environment = Gloom.Air() });
        cam.MakeCurrent();
        AddChild(place = new ChoirPlace(visit, rock, slabs, wall, Stage.Shade("shine"), glow, true, villa: true));
        Surfaces.Everywhere("vault", 1f);

        AddChild(sounds = new DuelSounds());
        AddChild(ambience = new DuelAmbience());
        DuelSounds.Echo(choir: true);
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(menu = new SwiftMenu
        {
            Settings = settings, Quiet = demo || film != null, Resume = () => Pause(false), Restart = () => { Pause(false); Again(); }, Changed = () => { settings.Save(); ShowPicture(); }
        });
        layer.AddChild(new FrameTimes());
        ShowPicture();
        Begin();
        if (!demo && film == null) Input.MouseMode = Input.MouseModeEnum.Captured;
        if (showPause) menu.Open(true);
    }

    private void ShowPicture()
    {
        Picture.Apply(this, Picture.Choose(settings.Picture ?? (demo ? PictureLevel.High : null)));
        // light thrown back by stone is worked out once, when it is first wanted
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
        fight = new ArmourFight(seed);
        bot = demo ? player(seed) : null;
        menu.Fight = fight;
        cast.Add(guard = new PlatedGuard(glow, fight));
        cast.Add(hunter = new SwiftHunter());
        cast.Add(effects = new SwiftEffects());
        cast.Add(iron = new FallenIron());
        foreach (var n in cast) AddChild(n);
        guard.Fell += (facets, at, speed) =>
        {
            var bin = new MeshBin();
            BeatenPlate.Put(bin, facets);
            iron.Drop(bin, at, speed);
        };
        iron.Landed += (at, hard) => Sound("plate", new Vector3d(at.X, -at.Z, at.Y), -16 + Math.Min(8, 2.2 * hard), 1.15);
        (yaw, pitch, back) = (Towards(fight.Guard.Position), Rest, Back);
        strike = heavy = dodge = glare = locked = false;
        shaking = flash = aside = 0;
    }

    private void Pause(bool on)
    {
        menu.Open(on);
        if (!demo) Input.MouseMode = on ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        strike = heavy = dodge = glare = false;
    }

    public override void _ExitTree() => Input.MouseMode = Input.MouseModeEnum.Visible;

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && !demo && film == null && menu is { Paused: false }) Pause(true);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F11 }) { DuelMenu.SwitchFullScreen(); return; }
        if (menu.Paused) { menu.Handle(e); return; }
        if (e is InputEventMouseMotion move)
        {
            double fast = 0.00045 * settings.Mouse;
            if (!locked) yaw -= move.Relative.X * fast;
            pitch = Math.Clamp(pitch - move.Relative.Y * fast * (settings.Turned ? -1 : 1), -0.85, 0.60);
            return;
        }
        switch (e)
        {
            case InputEventMouseButton { Pressed: true } m:
                switch (m.ButtonIndex)
                {
                    case MouseButton.Left: strike = true; break;
                    case MouseButton.Right: glare = true; break;
                    case MouseButton.Xbutton1 or MouseButton.Xbutton2: heavy = true; break;
                    case MouseButton.Middle: locked = !locked; break;
                }
                break;
            case InputEventKey { Pressed: true, Echo: false } k:
                switch (k.PhysicalKeycode)
                {
                    case Key.Space: dodge = true; break;
                    case Key.E: heavy = true; break;
                    case Key.Tab: locked = !locked; break;
                    case Key.Escape: Pause(true); break;
                    case Key.R when fight.Over: Again(); break;
                }
                break;
        }
    }

    /// <summary>How far away the guard is, but never so near that the view would swing round him.</summary>
    private double Apart => Math.Max(1.5, fight.Hunter.Position.Distance(fight.Guard.Position));
    /// <summary>The camera looks past the shoulder: the hunter's own direction to what is in the middle of the picture, at the guard's true distance.</summary>
    private double Look => yaw - Math.Asin(Math.Min(0.9, Beside / fight.Hunter.Position.Distance(fight.Guard.Position)));
    /// <summary>How far in front of the shoulder the line of sight is as far from the hunter as the guard.</summary>
    private double Along => Math.Sqrt(Math.Max(0.25, fight.Hunter.Position.DistanceSquared(fight.Guard.Position) - Beside * Beside));
    /// <summary>Where the camera has to look for this place to be in the middle.</summary>
    private double Towards(Vector2d at) => Math.Atan2(at.y - fight.Hunter.Position.y, at.x - fight.Hunter.Position.x) + Math.Asin(Beside / Apart);

    private Vector2d Ahead => new(Math.Cos(yaw), Math.Sin(yaw));

    private SwiftInput Read()
    {
        static double Way(Key plus, Key plus2, Key minus, Key minus2) =>
            (Input.IsPhysicalKeyPressed(plus) || Input.IsPhysicalKeyPressed(plus2) ? 1 : 0) - (Input.IsPhysicalKeyPressed(minus) || Input.IsPhysicalKeyPressed(minus2) ? 1 : 0);
        var move = Ahead * Way(Key.W, Key.Up, Key.S, Key.Down) + new Vector2d(Ahead.y, -Ahead.x) * Way(Key.D, Key.Right, Key.A, Key.Left);
        // the height at which the middle of the picture meets the guard
        double aim = PivotHigh + Math.Tan(pitch) * Along;
        var to = fight.Guard.Position - fight.Hunter.Position;
        var i = new SwiftInput(move, locked ? Math.Atan2(to.y, to.x) : Look, aim, strike, heavy, dodge, glare);
        strike = heavy = dodge = glare = false;
        return i;
    }

    private void StepOnce()
    {
        const double dt = ArmourFight.Dt;
        steps++;
        clock += dt;
        SwiftInput input;
        if (bot != null)
        {
            input = bot.Act(fight);
            // the camera of a practice player follows as a hand would
            yaw += Math.IEEERemainder(input.Look + Math.Asin(Beside / Apart) - yaw, Math.PI * 2) * (1 - Math.Exp(-10 * dt));
            pitch += (Math.Clamp(Math.Atan2(input.AimAt - PivotHigh, Along), -0.6, 0.4) - pitch) * (1 - Math.Exp(-6 * dt));
        }
        else
        {
            if (locked && fight.Won) locked = false;
            if (locked)
            {
                yaw += Math.IEEERemainder(Towards(fight.Guard.Position) - yaw, Math.PI * 2) * (1 - Math.Exp(-12 * dt));
            }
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
        flash *= Math.Exp(-9 * dt);
        // after a hit everything stands still for a moment, also what hangs and flies
        if (fight.Hold > 0) return;
        effects.Step(dt, fight);
        hunter.Step(dt, fight);
        guard.Step(dt, fight);
        iron.Step(dt);
    }

    private void Tell(SwiftEvent e)
    {
        if (log && e.Kind != SwiftEventKind.Step) GD.Print($"event {fight.Time:0.00} {(e.Who == 0 ? "hunter" : "guard")} {e.Kind} {e.Part} {e.Amount:0.0} at {e.At.z:0.00}");
        effects.Tell(fight, e);
        guard.Tell(fight, e);
        shaking = Math.Max(shaking, e.Kind switch
        {
            SwiftEventKind.HunterHurt => 0.055, SwiftEventKind.PlateOff => 0.040, SwiftEventKind.Clash => 0.028, SwiftEventKind.Torn => 0.024, SwiftEventKind.Dent => e.Amount > 1 ? 0.022 : 0.010,
            SwiftEventKind.Wound => 0.016, SwiftEventKind.Dark or SwiftEventKind.GuardDown => 0.045, SwiftEventKind.Stone => 0.022, _ => 0
        });
        if (e.Kind == SwiftEventKind.Glare) flash = 1;
        if (e.Kind == SwiftEventKind.WeaponLost)
        {
            var bin = new MeshBin();
            PlatedGuard.Sword(bin, e.At, e.Along, e.Along.Cross(Vector3d.AxisZ).Normalized, SwiftMoves.LongSword.Long);
            iron.Drop(bin, Transform3D.Identity, new Vector3(0.4f, 0.8f, 0.3f));
        }
        if (e.Kind == SwiftEventKind.Learned && told.Add((SwiftHabit)(int)e.Amount) && !menu.Quiet)
            menu.Say((SwiftHabit)(int)e.Amount switch
            {
                SwiftHabit.Left => "Er hat gemerkt, dass du immer nach links ausweichst", SwiftHabit.Right => "Er hat gemerkt, dass du immer nach rechts ausweichst",
                SwiftHabit.Back => "Er hat gemerkt, dass du immer zurückweichst", SwiftHabit.Through => "Er hat gemerkt, dass du immer an ihm vorbei willst",
                SwiftHabit.Glare => "Er hat gemerkt, dass du ihn immer blendest", _ => "Er deckt jetzt, wo du immer hinschlägst"
            });
        Hear(e);
    }

    // ---------------------------------------------------------------- sounds

    /// <summary>A sound comes from where it is as the camera has it: ahead is up, to the right is right.</summary>
    private void Sound(string name, Vector3d at, double loud, double pitch = 1)
    {
        var d = at.xy - fight.Hunter.Position;
        sounds.Play(name, new Vector2d(d.Dot(new Vector2d(Ahead.y, -Ahead.x)), d.Dot(Ahead)), Vector2d.Zero, loud, pitch);
    }

    private void Hear(SwiftEvent e)
    {
        void Late(double after, string name, double loud, double pitch = 1) => later.Add((after, name, e.At, loud, pitch));
        void Now(string name, double loud, double pitch = 1) => Sound(name, e.At, loud, pitch);
        switch (e.Kind)
        {
            case SwiftEventKind.Step when e.Who == 0: Now("step", -18); break;
            case SwiftEventKind.Step: Now("step", -13, 0.72); Now("clank", -27, 0.7); break;
            case SwiftEventKind.Windup when e.Who == 1: Now("windup", -9, 0.9 + 0.08 * ((int)e.Amount % 4)); Now("clank", -20, 0.8); break;
            case SwiftEventKind.Swing when e.Who == 1: Now("swish", -4, 0.72); Now("cut", -10, 0.8); break;
            case SwiftEventKind.Swing: Now("swish", e.Amount > 0 ? -5 : -9, e.Amount > 0 ? 0.8 : 1.05); break;
            case SwiftEventKind.Dodge: Now("cloth", -5); Now("dodge", -13); break;
            case SwiftEventKind.Dent: Now("clank", e.Amount > 1 ? -2 : -5, e.Amount > 1 ? 0.85 : 1.05); Now("armour", -14, 1.1); break;
            case SwiftEventKind.Torn: Now("steel", -2, 0.9); Now("plate", -7, 1.1); Now("wound", -12, 1.3); break;
            case SwiftEventKind.PlateOff: Now("steel", 0, 0.75); Now("armour", -8, 0.8); Now("thump", -5, 0.9); break;
            case SwiftEventKind.Wound: Now("wound", -6, e.Amount > 1 ? 0.85 : 1.1); Now("cloth", -7, 0.6); Now("glass", -14, 0.7); break;
            case SwiftEventKind.Dark: Now("glass", -3, 0.6); Now("gone", -9, 1.3); break;
            case SwiftEventKind.Clash: Now("steel", -1, 1.1); Now("clang", -9, 0.9); break;
            case SwiftEventKind.Stone: Now("clank", -4, 0.8); Now("rock", -8, 1.2); break;
            case SwiftEventKind.HunterHurt: Now("thump", 0, 0.9); Now("cloth", -5, 0.8); Now("hurt", -7); break;
            case SwiftEventKind.HunterDown: Now("lost", -5); break;
            case SwiftEventKind.GuardDown: Now("gone", -3); Late(0.8, "won", -7); break;
            case SwiftEventKind.Glare: Now("flash", -14, 1.6); break;
            case SwiftEventKind.Dazzled: Now("glass", -3, 1.25); Now("flash", -6, 1.3); Now("startled", -8, 0.8); break;
            case SwiftEventKind.Shielded: Now("clank", -8, 1.3); Now("sealend", -12, 0.8); break;
            case SwiftEventKind.Learned: Now("learned", -4); Late(0.15, "clank", -9, 0.7); break;
            case SwiftEventKind.WeaponLost: Late(0.35, "steel", -4, 0.8); break;
            case SwiftEventKind.Near: Now("swing", -12, 1.4); break;
        }
    }

    // ---------------------------------------------------------------- the picture

    public override void _Process(double delta)
    {
        ambience.Follow(fight.Won, fight.Lost, fight.Over ? 0 : fight.Guard.State is SwiftState.Windup or SwiftState.Strike ? 1 : 0.65, fight.Hp / ArmourFight.FullHp, menu.Paused, delta);
        menu.Locked = locked;
        if (film == null && !menu.Paused)
        {
            accumulator = Math.Min(accumulator + delta, 0.1);
            while (accumulator >= ArmourFight.Dt - 1e-6)
            {
                accumulator -= ArmourFight.Dt;
                StepOnce();
            }
            if (demo && smoke == null && fight.Over && (fight.Hunter.Timer > 4 || fight.Guard.Timer > 4)) Again();
        }
        else if (film != null && still == 0)
        {
            while (steps < stops[stop]) StepOnce();
        }
        visit.Hunter = fight.Hunter.Position;
        place.Refresh();
        place.Animate();
        // the pause holds the picture still
        if (!menu.Paused || drawn == 0 || film != null) Aim(film != null ? 0 : delta);
        hunter.Draw(fight, cam.Position);
        guard.Draw(fight);
        // only when he really stands between the camera and the hunter
        guard.SeenThrough = new Vector3(0, -100, 0);
        effects.Draw(fight, cam.Position);
        place.Seen(cam.Position);
        Light();
        place.Shafts(film != null ? 1 : delta, cam.Position);
        drawn++;
        if (smoke != null && drawn == 6) Smoke();
        if (film == null || ++still < 6) return;
        still = 0;
        GetViewport().GetTexture().GetImage().SavePng($"{film}/{stops[stop]:00000}.png");
        GD.Print($"armour: step {steps}, time {fight.Time:0.0}, hunter {fight.Hp:0} {fight.Hunter.State}, guard {fight.GuardLeft:0.00} {fight.Guard.State} {fight.Guard.Blow}, expects {fight.Habits.Expects}, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} primitives");
        if (++stop == stops.Length) GetTree().Quit();
    }

    /// <summary>Behind the hunter's right shoulder. Stone never comes between: the camera moves in and up instead.</summary>
    private void Aim(double delta)
    {
        double turn = yaw, tilt = pitch, far = Back;
        if (stand is { Length: 3 }) (turn, tilt, far) = (yaw + stand[0] * Math.PI / 180, stand[1] * Math.PI / 180, stand[2]);
        Vector2d ahead = new(Math.Cos(turn), Math.Sin(turn)), right = new(ahead.y, -ahead.x);
        Vector2d at = fight.Hunter.Position;
        // the shoulder first, then backwards from there
        double side = Beside * Free(at, at + right * Beside);
        var pivot = at + right * side;
        double level = far * Math.Cos(tilt);
        Vector2d Behind(double off) => pivot - new Vector2d(Math.Cos(turn + off), Math.Sin(turn + off)) * level;
        // with a wall behind, the camera swings to the side where there is room, no farther than it must
        double wanted = 0, best = double.MinValue;
        for (int i = -8; i <= 8; i++)
        {
            double off = i * Math.PI / 18, worth = Math.Min(far * Free(pivot, Behind(off)), 2.3) - 0.8 * Math.Abs(off) - 0.25 * Math.Abs(off - aside);
            if (worth > best) (best, wanted) = (worth, off);
        }
        aside += (wanted - aside) * (delta == 0 ? 1 : 1 - Math.Exp(-6 * delta));
        double share = Free(pivot, Behind(aside));
        double want = far * share;
        // in at once, out slowly
        back = want < back || delta == 0 ? want : back + (want - back) * (1 - Math.Exp(-5 * delta));
        // with a wall behind, the camera rises and looks over the hunter
        double close = Math.Clamp(1 - back / far, 0, 1), high = Math.Clamp(PivotHigh + 1.05 * close * close - Math.Sin(tilt) * back, 0.30, 3.9);
        var shake = new Vector3((float)(Math.Sin(clock * 91) * shaking), (float)(Math.Cos(clock * 77) * shaking), 0);
        cam.Position = MeshBin.ToGodot(pivot + (Behind(aside) - pivot) * (back / far), high);
        // always at the same point, so that the dot stays on what a blow would meet
        cam.LookAt(MeshBin.ToGodot(at + right * Beside + ahead * Apart, PivotHigh + Math.Tan(tilt) * Apart), Vector3.Up);
        cam.Position += cam.Basis * shake;
        if (around is not { } round) return;
        // for pictures of the guard himself
        double from = fight.Guard.Heading + round * Math.PI / 180;
        cam.Position = MeshBin.ToGodot(fight.Guard.Position + new Vector2d(Math.Cos(from), Math.Sin(from)) * 2.3, 1.5);
        cam.LookAt(MeshBin.ToGodot(fight.Guard.Position, 1.0), Vector3.Up);
    }

    /// <summary>How much of the way from a to b the camera can go.</summary>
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
        double health = fight.Hp / ArmourFight.FullHp, lamp = fight.Lost ? 0.25 * Math.Max(0, 1 - fight.Hunter.Timer) : 0.78 + 0.22 * health + 0.02 * Math.Sin(clock * 13);
        var ahead = fight.Hunter.Facing;
        halo.Position = cone.Position = MeshBin.ToGodot(fight.Lantern);
        // the light goes where one looks
        cone.LookAt(MeshBin.ToGodot(fight.Hunter.Position + ahead * 5, Math.Clamp(PivotHigh + Math.Tan(pitch) * 5, 0.2, 3.0)), Vector3.Up);
        halo.LightEnergy = (float)((strong ? 5.0 : 0.9) * lamp + 5 * flash);
        cone.LightEnergy = (float)((strong ? 6 : 2.2) * lamp + 18 * flash);
        onGuard.Position = halo.Position;
        onGuard.LightEnergy = (float)((strong ? 1.7 : 5.0) * lamp + 4 * flash) * (fight.Room.Stone(fight.Hunter.Position, fight.Guard.Position) == null ? 1 : 0.2f);
        rim.Position = MeshBin.ToGodot(fight.Hunter.Position - Ahead * 0.9 + new Vector2d(Ahead.y, -Ahead.x) * 0.5, 1.9);
        rim.LightEnergy = strong ? 1.1f : 0.5f;
        ghostLight.Position = MeshBin.ToGodot(fight.Guard.Position + (fight.Hunter.Position - fight.Guard.Position).Normalized * 0.4, 1.2);
        int open = fight.Plates.Count(p => (p.Off || p.Torn) && !p.Dark);
        ghostLight.LightEnergy = (float)((0.5 + 0.35 * open) * fight.GuardLeft) * (strong ? 1 : 0.6f);
        // nothing is cut away for a camera that stands in the room itself
        var none = new Vector3(0, -100, 0);
        var nobody = new[] { none, none, none, none };
        wall.SetShaderParameter("figures", nobody);
        Surfaces.Everywhere("figures", nobody);
    }

    /// <summary>One whole fight without a person, to see that an exported program works.</summary>
    private void Smoke()
    {
        while (!fight.Over && fight.Time < 200) StepOnce();
        System.IO.File.WriteAllText(smoke!, $"SMOKE_OK armour won={fight.Won} lost={fight.Lost} time={fight.Time:0} attacks={fight.Attacks}\n");
        GetTree().Quit();
    }
}
