using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Playable Conservatory room (docs/vigil/first-loop.md #3): a lurker and two moths in a 12 x 21 m Gothic iron-and-glass conservatory
/// with three thin iron cover columns, storm lightning flashes, flat brass heating pipes, a north-climbing stair to a 1.5 m
/// terrace behind a solid dividing wall, two movable exits ('conservatory' and 'terrace'), and the folding mirror pickup at
/// the south end. All combat runs through <see cref="DuelSimulation"/>.
///
/// godot res://Villa/Conservatory/ConservatoryRoom.tscn -- [--demo=adapting] [--seed=N] [--at=N] [--shot=file.png] [--check-views=15] [--stair-shot] [--lightning]
/// </summary>
public sealed partial class ConservatoryRoom : Node3D
{
    private DuelSimulation sim = null!;
    private ConservatoryPlace place = null!;
    private Hunter3D hunter = null!;
    private readonly FullLantern full = new();
    private double push;
    private readonly List<(DuelGhost Ghost, Lurker3D Show)> lurkers = new();
    private readonly List<(DuelGhost Ghost, Moth3D Show)> moths = new();
    private DuelEffects effects = null!;
    private DuelSounds sounds = null!;
    private DuelAmbience ambience = null!;
    private ConservatoryStormAudio storm = null!;
    private DuelHud hud = null!;
    private DuelMenu menu = null!;
    private DuelGrip grip = new();
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!, rim = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial stone = null!, glow = null!, brightGlow = null!;
    private Label promptLabel = null!;
    private readonly List<Node> fightNodes = new();

    private Eye eye = Eye.Low;
    private DuelProfile profile = new();
    private Vector2d look, shake;
    private double rise, shaking, accumulator, lamp = 1, flash, glare;
    private int steps, drawn;
    private uint seed = 1;
    private bool paused, blade, dodge, parry, mirrorPicked, doorCreakedWest, doorCreakedEast;
    private string? lastDoorReported;

    private DuelBots.Bot? demo;
    private Random demoDice = new(1);
    private Dictionary<string, double> demoNotes = new();
    private string? shot;
    private int shotAt = 160, looks;
    private HunterSeen? seen;
    /// <summary>Steps until the next look.</summary>
    private int until;
    private bool stairShot, forceLightning, startInNave, noFighters;

    public override void _Ready()
    {
        Gloom.Without(OS.GetCmdlineUserArgs());
        int checkViews = 0;
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--check-hunter=")) looks = int.Parse(a[15..]);
            if (a.StartsWith("--at=")) shotAt = int.Parse(a[5..]);
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a == "--stair-shot") stairShot = true;
            if (a == "--lightning") forceLightning = true;
            if (a == "--fight-start") startInNave = true;
            if (a == "--no-fighters") noFighters = true;
            if (a.StartsWith("--view=")) eye = a[7..] == "high" ? Eye.High : Eye.Low;
            if (a.StartsWith("--check-views=")) checkViews = int.Parse(a[14..]);
            else if (a == "--check-views") checkViews = 15;
            if (a.StartsWith("--demo="))
            {
                startInNave = true;
                demo = a[7..] switch
                {
                    "idle" => DuelBots.Idle,
                    "salter" => DuelBots.Salter,
                    "dimming" => DuelBots.Dimming(DuelBots.Adapting, 0.35),
                    "glare" => DuelBots.Always(Habit.Glare),
                    _ => DuelBots.Adapting
                };
            }
        }
        if (shot != null && demo == null)
        {
            startInNave = true;
            demo = DuelBots.Adapting;
        }

        stone = Stage.Shade("stone");
        glow = Stage.Shade("glow");
        brightGlow = Stage.Shade("glow");
        brightGlow.SetShaderParameter("strength", 2.2f);

        (halo, cone, ghostLight) = Stage.Lights(this);
        // Replace generic choir moonlight/environment with shared Gloom atmosphere
        foreach (var node in GetTree().GetNodesInGroup("moon")) ((Node3D)node).Visible = false;
        halo.LightColor = cone.LightColor = Gloom.Amber;
        halo.OmniRange = 13;
        halo.OmniAttenuation = 1.45f;
        AddChild(rim = new OmniLight3D
        {
            LightColor = new Color(0.92f, 0.90f, 0.96f),
            LightEnergy = 1.0f,
            OmniRange = 1.9f,
            OmniAttenuation = 0.7f,
            LightVolumetricFogEnergy = 0
        });

        cam = eye.Camera();
        cam.Far = 220;
        var env = Gloom.Air();
        if (!StrongLight.Runs) env.AmbientLightEnergy = 0.22f;
        cam.Environment = env;
        AddChild(cam);
        cam.MakeCurrent();

        if (checkViews > 0)
        {
            RunCheckViews(checkViews);
            SetProcess(false);
            GetTree().Quit();
            return;
        }

        sounds = new DuelSounds();
        AddChild(sounds);
        AddChild(ambience = new DuelAmbience());
        AddChild(storm = new ConservatoryStormAudio());

        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(hud = new DuelHud
        {
            Quiet = demo != null || shot != null,
            Profile = profile,
            Place = "Wintergarten",
            OnScreen = (p, h) => cam.UnprojectPosition(Stage.At(p, h))
        });
        layer.AddChild(promptLabel = new Label { Position = new Vector2(28, 22) });
        if (shot != null) promptLabel.Visible = false;
        layer.AddChild(menu = new DuelMenu
        {
            Profile = profile,
            Resume = () => Pause(false),
            Restart = () => { Pause(false); seed++; Begin(); },
            Changed = () => Picture.Apply(this, Picture.Choose(profile.Picture)),
            Choose = _ => { Pause(false); seed++; Begin(); }
        });

        Picture.Apply(this, Picture.Choose(profile.Picture));
        Begin();
        if (shot != null)
        {
            if (stairShot)
            {
                sim.Hunter = new Vector2d(9.9, 15.2);
                sim.Ghosts[0].Position = new Vector2d(10.0, 18.0);
                sim.Ghosts[1].Position = new Vector2d(9.6, 12.6);
                sim.Step(new DuelInput(Vector2d.Zero, new Vector2d(10.0, 18.8)));
                RebuildFigures();
                look = Middle(sim);
                rise = 0.8 * Stage.Ground(sim.Hunter);
            }
            else
            {
                // Run enough steps to get an authentic mid-nave composition beside 05-conservatory.jpg
                for (int i = 0; i < shotAt && !sim.Won && !sim.Lost; i++) StepOnce();
                if (sim.Won || sim.Lost)
                {
                    Begin();
                    sim.Hunter = new Vector2d(6.0, 6.2);
                    sim.Ghosts[0].Position = new Vector2d(2.3, 8.2);
                    sim.Ghosts[1].Position = new Vector2d(9.6, 10.4);
                    sim.Step(new DuelInput(Vector2d.Zero, new Vector2d(4.4, 10.6)));
                    RebuildFigures();
                    look = Middle(sim);
                    rise = 0.8 * Stage.Ground(sim.Hunter);
                }
            }
        }
    }

    private void RebuildFigures()
    {
        if (hunter != null) { fightNodes.Remove(hunter); hunter.QueueFree(); }
        foreach (var (_, l) in lurkers) { fightNodes.Remove(l); l.QueueFree(); }
        foreach (var (_, m) in moths) { fightNodes.Remove(m); m.QueueFree(); }
        lurkers.Clear();
        moths.Clear();
        hunter = Track(new Hunter3D(stone, brightGlow, sim.Hunter));
        foreach (var g in sim.Ghosts)
            if (g.Kind == GhostKind.Moth) moths.Add((g, Track(new Moth3D(glow, g)))); else lurkers.Add((g, Track(new Lurker3D(glow, g))));
    }

    private void Pause(bool on)
    {
        paused = on;
        if (on) menu.Open(); else menu.Visible = false;
    }

    private void Begin()
    {
        foreach (var n in fightNodes) n.QueueFree();
        fightNodes.Clear();
        lurkers.Clear();
        moths.Clear();
        mirrorPicked = false;
        doorCreakedWest = doorCreakedEast = false;
        lastDoorReported = null;

        var startPos = startInNave ? Conservatory.FightStart : Conservatory.Arrival;
        sim = Conservatory.Enter(seed, startPos);
        Stage.Loft = sim.Loft;
        demoDice = new Random((int)seed * 77 + 5);
        demoNotes = new();
        DuelSounds.Echo(choir: true);

        place = Track(new ConservatoryPlace(sim));
        if (StrongLight.Runs && Gloom.Bounce) StrongLight.Bounce(place);
        hunter = Track(new Hunter3D(stone, brightGlow, sim.Hunter));
        foreach (var g in sim.Ghosts)
            if (g.Kind == GhostKind.Moth) moths.Add((g, Track(new Moth3D(glow, g)))); else lurkers.Add((g, Track(new Lurker3D(glow, g))));
        effects = Track(new DuelEffects(stone));
        effects.On(Stage.Ground);

        hud.Begin(sim);
        look = Middle(sim);
        rise = 0.8 * Stage.Ground(sim.Hunter);
        grip = new DuelGrip();
        blade = dodge = parry = false;
        GD.Print($"conservatory: built, {place.RoomTriangles} room triangles");
    }

    private T Track<T>(T node) where T : Node
    {
        fightNodes.Add(node);
        AddChild(node);
        return node;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F11 }) { DuelMenu.SwitchFullScreen(); return; }
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F2 })
        {
            eye = eye == Eye.Low ? Eye.High : Eye.Low;
            (cam.Fov, cam.Near) = (eye.Lens, eye.Near);
            hud.Say(eye.Title);
            return;
        }
        if (paused) { menu.Handle(e); return; }
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.E } && Conservatory.CanPickMirror(sim.Hunter, mirrorPicked))
        {
            TakeMirror();
            return;
        }
        if (DuelMenu.Pressed(e) is not { } key) return;
        if (key == "Escape") { Pause(true); return; }
        if (key == "R" && (sim.Won || sim.Lost)) { seed++; Begin(); return; }
        switch (profile.Keys.For(key))
        {
            case DuelAction.Blade: blade = true; break;
            case DuelAction.Glare: parry = true; break;
            case DuelAction.Dodge: dodge = true; break;
        }
    }

    private void TakeMirror()
    {
        mirrorPicked = true;
        storm.PlayMirrorPickup();
        hud.Say("Klappspiegel aufgenommen");
        GD.Print("item: folding-mirror");
    }

    private DuelInput ReadPlayer()
    {
        bool Down(DuelAction a) => profile.Keys.All(a).Any(DuelMenu.Held);
        double Way(DuelAction plus, DuelAction minus) => (Down(plus) ? 1 : 0) - (Down(minus) ? 1 : 0);
        grip.Step(Down(DuelAction.Salt), Down(DuelAction.Lantern), profile.Keys.Hold, sim);
        var mouse = Eye.Mouse(cam.ProjectRayOrigin(GetViewport().GetMousePosition()), cam.ProjectRayNormal(GetViewport().GetMousePosition()), sim);
        var input = new DuelInput(
            new Vector2d(Way(DuelAction.Right, DuelAction.Left), Way(DuelAction.Up, DuelAction.Down)),
            mouse,
            Dodge: dodge,
            Glare: parry,
            SaltHeld: grip.Salt,
            ShutterHeld: grip.Shut, Flash: grip.Flash,
            BladeHeld: blade || Down(DuelAction.Blade));
        blade = dodge = parry = false;
        return input;
    }

    private void StepOnce()
    {
        const double dt = DuelSimulation.Dt;
        steps++;
        double prevTime = sim.Time;
        bool held = sim.Pause > 0;
        sim.Step(demo?.Invoke(sim, demoDice, demoNotes) ?? ReadPlayer());

        if (Conservatory.ThunderTriggered(prevTime, sim.Time))
            storm.PlayThunder();

        // Walk-over pickup fallback if standing right on the folding mirror
        if (!mirrorPicked && sim.Hunter.Distance(Conservatory.MirrorAt) < 0.65 && demo == null)
            TakeMirror();

        foreach (var e in sim.Events)
        {
            effects.Tell(sim, e, default);
            sounds.Tell(e, sim.Hunter);
            hud.Tell(e);
            double kick = e.Kind switch
            {
                DuelEventKind.HunterHurt => 0.16,
                DuelEventKind.Glared => 0.07,
                DuelEventKind.Wound => 0.035,
                DuelEventKind.GhostGone => 0.10,
                _ => 0
            };
            shaking = Math.Max(shaking, kick);
            if (e.Kind == DuelEventKind.LanternFlash) flash = 1;
            if (e.Kind == DuelEventKind.Glared) glare = 1;
        }

        hud.Step(dt);
        effects.Step(dt, sim);
        sounds.Step(dt, sim);
        shaking *= Math.Exp(-9 * dt);
        shake = new Vector2d(Math.Sin(steps * 1.9), Math.Cos(steps * 2.7)) * shaking;
        look += (Middle(sim) - look) * (1 - Math.Exp(-3.0 * dt));
        rise += (0.8 * Stage.Ground(sim.Hunter) - rise) * (1 - Math.Exp(-3.0 * dt));

        double burns = sim.ShutterClosed || sim.Lost ? 0 : sim.Sunk ? 0.04 : sim.Low > 0 ? 0.30 + 0.60 * Math.Max(0, 1 - sim.Low) : 0.90 + 0.13 * sim.Charge;
        lamp += (burns - lamp) * (1 - Math.Exp(-16 * dt));
        push = full.Step(dt, sim, effects, sounds);
        flash *= Math.Exp(-6 * dt);
        glare = sim.Glaring ? 1 : glare * Math.Exp(-7 * dt);

        if (held) return;
        hunter.Act(sim);
        hunter.Step(dt, sim.Hunter, sim.HunterVelocity, sim.Aim);
        bool lightningShow = forceLightning || Conservatory.LightningReveals(sim.Time);
        foreach (var (g, l) in lurkers)
            if (g.Alive) l.Step(dt, g, sim.Light.IsLit(g.Position) || lightningShow);
        foreach (var (g, m) in moths)
            if (g.Alive) m.Step(dt, g, sim.Light.IsLit(g.Position) || lightningShow);
    }

    /// <summary>
    /// Hand-set camera target for the 12 x 21 m Conservatory and its north-climbing terrace stair.
    /// Keeps the hunter inside the frame at all south/north positions, tracks gently across the nave so
    /// columns rarely cross the sightline, and shifts onto the stair centerline (x ~ 9.9) as the hunter
    /// approaches the stair foot so the dividing wall and east column stay clear of the sightline.
    /// </summary>
    public static Vector2d Middle(DuelSimulation sim)
    {
        var g = sim.Ghosts.Where(o => o.Alive).OrderBy(o => (o.Position - sim.Hunter).Length).FirstOrDefault();
        var m = g == null ? sim.Hunter : sim.Hunter * 0.78 + g.Position * 0.22;
        double onEast = Math.Clamp((sim.Hunter.x - 6.8) / 1.5, 0, 1) * Math.Clamp((sim.Hunter.y - 9.8) / 1.8, 0, 1);
        double lastBehind = sim.Ghosts.Where(o => o.Alive && o.Position.x > 7.6 && o.Position.y < sim.Hunter.y)
            .Select(o => o.Position.y).DefaultIfEmpty(sim.Hunter.y).Min();
        double stairY = Math.Clamp(lastBehind + 1.0, sim.Hunter.y - 3.3, sim.Hunter.y + 0.2);
        double baseX = Math.Clamp(m.x, 4.4, 7.6);
        double targetX = baseX + (Math.Clamp(sim.Hunter.x, 9.6, 10.3) - baseX) * onEast;
        double targetY = Math.Clamp(m.y + (stairY - m.y) * onEast, 2.0, Conservatory.Depth - 2.6);
        return new Vector2d(targetX, targetY);
    }

    public override void _Process(double delta)
    {
        hud.Paused = paused;
        double bolt = forceLightning ? 0.92 : Conservatory.LightningStrength(sim.Time);
        ambience.Follow(sim, paused, delta);
        storm.UpdateAmbience(paused, delta, bolt);
        if (paused && drawn > 0) return;

        if (shot == null && looks == 0)
        {
            accumulator = Math.Min(accumulator + delta, 0.1);
            while (accumulator >= DuelSimulation.Dt - 1e-6)
            {
                accumulator -= DuelSimulation.Dt;
                StepOnce();
            }
        }
        else if (drawn == 0)
        {
            hunter.Step(DuelSimulation.Dt, sim.Hunter, sim.HunterVelocity, sim.Aim);
            bool reveal = forceLightning || Conservatory.LightningReveals(sim.Time);
            foreach (var (g, l) in lurkers)
                if (g.Alive) l.Step(0.18, g, sim.Light.IsLit(g.Position) || reveal);
            foreach (var (g, m) in moths)
                if (g.Alive) m.Step(0.18, g, sim.Light.IsLit(g.Position) || reveal);
        }

        // Doors & mirror UI state
        bool nearWest = sim.Hunter.Distance(new Vector2d(0.2, Conservatory.ConservatoryDoorY)) < 1.9;
        bool nearEast = sim.Hunter.Distance(new Vector2d(Conservatory.Width - 0.2, Conservatory.TerraceDoorY)) < 1.9 && sim.Loft!.Floor.Contains(sim.Hunter);
        if (nearWest && !doorCreakedWest) { doorCreakedWest = true; storm.PlayDoorCreak(); }
        if (!nearWest) doorCreakedWest = false;
        if (nearEast && !doorCreakedEast) { doorCreakedEast = true; storm.PlayDoorCreak(); }
        if (!nearEast) doorCreakedEast = false;

        string? activeDoor = Conservatory.Door(sim.Hunter, sim.Loft);
        if (activeDoor != null && activeDoor != lastDoorReported)
        {
            lastDoorReported = activeDoor;
            GD.Print($"door: {activeDoor}");
        }
        else if (activeDoor == null) lastDoorReported = null;

        promptLabel.Text = activeDoor != null
            ? $"door: {activeDoor}"
            : Conservatory.CanPickMirror(sim.Hunter, mirrorPicked)
                ? "Klappspiegel [E]"
                : "";

        place.Animate(delta, nearWest, nearEast, mirrorPicked, bolt);

        hunter.Visible = !noFighters;
        hunter.Draw();
        hunter.Position = new Vector3(0, (float)Stage.Ground(sim.Hunter), 0);
        foreach (var (g, l) in lurkers)
        {
            l.Visible = g.Alive && !noFighters;
            l.Position = new Vector3(0, (float)Stage.Ground(g.Position), 0);
            if (g.Alive) l.Draw(g);
            l.SeenThrough = Stage.At(sim.Hunter, 0.7);
        }
        foreach (var (g, m) in moths)
        {
            m.Visible = g.Alive && !noFighters;
            m.Position = new Vector3(0, (float)Stage.Ground(g.Position), 0);
            if (g.Alive) m.Draw(g);
            m.SeenThrough = Stage.At(sim.Hunter, 0.7);
        }
        effects.Draw(sim);

        double hGround = sim.Loft?.Height(sim.Hunter) ?? 0;
        var lantern = sim.Eye;
        halo.Position = cone.Position = MeshBin.ToGodot(lantern, hunter.Lantern.z + hGround);
        cone.LookAt(MeshBin.ToGodot(lantern + sim.Aim * 5, 0.55 + hGround), Vector3.Up);
        rim.Position = MeshBin.ToGodot(sim.Hunter - sim.Aim * 0.5 + new Vector2d(0, -0.5), 1.7 + Stage.Ground(sim.Hunter));
        halo.LightEnergy = (float)((StrongLight.Runs ? 5.0 : 2.8) * lamp * (1 + 0.45 * push) + 9 * flash);
        cone.LightEnergy = (float)((StrongLight.Runs ? 6.0 : 5.2) * lamp * (1 + 0.30 * push) + 16 * glare);
        var nearestGhost = sim.Ghosts.Where(g => g.Alive).MinBy(g => (g.Position - sim.Hunter).Length);
        if (nearestGhost != null) ghostLight.Position = Stage.At(nearestGhost.Position, 0.8);
        ghostLight.LightEnergy = nearestGhost == null ? 0 : (forceLightning || Conservatory.LightningReveals(sim.Time)) ? 1.6f : nearestGhost.InDark ? 0.35f : 1.1f;

        var none = new Vector3(0, -100, 0);
        var figures = sim.Ghosts.Where(g => g.Alive).Select(g => Stage.At(g.Position, 0.65))
            .Prepend(Stage.At(sim.Hunter, 0.85)).Concat(new[] { none, none, none }).Take(4).ToArray();
        Surfaces.Everywhere("figures", figures);

        eye.Aim(cam, look + shake, rise);

        drawn++;
        if (looks > 0 && until > 0)
        {
            // on with the fight, one step for each picture: what falls does so by the engine's clock. At its end the next one begins
            StepOnce();
            if (sim.Won || sim.Lost) { seed++; Begin(); }
            until--;
        }
        else if (looks > 0 && drawn >= 4)
        {
            seen ??= new HunterSeen(this, looks);
            if (seen.Look(hunter, cam, Stage.At(sim.Hunter, 0), steps, lurkers.Select(l => (Node3D)l.Show).Concat(moths.Select(m => m.Show)), OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--keep="))?[7..])) { GetTree().Quit(); looks = 0; }
            until = HunterSeen.Every;
        }
        if (shot != null && drawn == 10)
        {
            var drawCalls = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
            var primitives = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
            GD.Print($"conservatory shot: {drawCalls} draw calls, {primitives} primitives, {place.RoomTriangles} room triangles, time {sim.Time:0.00}");
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GetTree().Quit();
        }
    }

    // ---- --check-views=N (same metrics & limits as EyeCheck.cs + stair camera checks) ----

    private void RunCheckViews(int fights)
    {
        Stage.Loft = Conservatory.CreateLoft();
        var scenarios = new (string Name, Action<uint, Action<DuelSimulation>> Play)[]
        {
            ("adapting",    (s, w) => DuelBots.Play(DuelBots.Adapting, s, 120, (sim_, _) => w(sim_), n => Conservatory.Enter(n))),
            ("always back", (s, w) => DuelBots.Play(DuelBots.Always(Habit.DodgeBack), s, 120, (sim_, _) => w(sim_), n => Conservatory.Enter(n))),
            ("stair foot",  (s, w) => DuelBots.Play(DuelBots.UpThere(DuelBots.Adapting, -0.75), s, 90, (sim_, _) => w(sim_), n => Conservatory.Enter(n))),
            ("stair mid",   (s, w) => DuelBots.Play(DuelBots.UpThere(DuelBots.Adapting, -0.35), s, 90, (sim_, _) => w(sim_), n => Conservatory.Enter(n))),
            ("terrace top", (s, w) => DuelBots.Play(DuelBots.UpThere(DuelBots.Adapting, 0.45), s, 90, (sim_, _) => w(sim_), n => Conservatory.Enter(n)))
        };

        var checkEye = Eye.Low;
        (cam.Fov, cam.KeepAspect) = (checkEye.Lens, Camera3D.KeepAspectEnum.Height);
        foreach (var (name, play) in scenarios)
        {
            double time = 0, hunterOut = 0, lurkerOut = 0, strikeOut = 0, hunterHid = 0, hunterShaft = 0, longest = 0;
            var error = new List<double>();
            for (uint s = 1; s <= fights; s++)
            {
                Vector2d l = default;
                double run = 0, r = 0;
                bool started = false;
                int count = 0;
                play(s, sim_ =>
                {
                    l = started ? l + (Middle(sim_) - l) * (1 - Math.Exp(-3.0 * DuelSimulation.Dt)) : Middle(sim_);
                    double ground = 0.8 * Stage.Ground(sim_.Hunter);
                    r = started ? r + (ground - r) * (1 - Math.Exp(-3.0 * DuelSimulation.Dt)) : ground;
                    started = true;
                    checkEye.Aim(cam, l, r);
                    var view = (cam.GlobalPosition, cam.GlobalBasis.Inverse(), checkEye.Lens);
                    if (count++ % 4 != 0) return;
                    const double dt = 4 * DuelSimulation.Dt;
                    time += dt;
                    if (!Shown(view, sim_.Hunter)) hunterOut += dt;
                    var (hidStone, hidShaft) = Covered(sim_, cam.GlobalPosition, sim_.Hunter);
                    if (hidStone) hunterHid += dt;
                    if (hidShaft) hunterShaft += dt;
                    run = hidStone ? run + dt : 0;
                    longest = Math.Max(longest, run);
                    foreach (var g in sim_.Ghosts.Where(o => o.Alive))
                    {
                        bool there = Shown(view, g.Position);
                        if (!there) lurkerOut += dt;
                        if (!there && g.Mood == GhostMood.Windup) strikeOut += dt;
                        double far = (g.Position - sim_.Hunter).Length;
                        if (far is < 0.8 or > 3.5) continue;
                        foreach (double h in new[] { 0.3, 1.3 })
                        {
                            var ray = (Stage.At(g.Position, h) - cam.GlobalPosition).Normalized();
                            var aim = Eye.Mouse(cam.GlobalPosition, ray, sim_) - sim_.Hunter;
                            error.Add(Math.Abs(TurnDeg(aim, g.Position - sim_.Hunter)));
                        }
                    }
                });
            }
            error.Sort();
            double med = error.Count > 0 ? error[error.Count / 2] : 0;
            double p95 = error.Count > 0 ? error[(int)(error.Count * 0.95)] : 0;
            GD.Print($"conservatory view low {name,-12} of {time:0} s: outside hunter {hunterOut / time:0.0%}, lurker {lurkerOut / time:0.0%}, winding up {strikeOut / time:0.0%}; behind stone hunter {hunterHid / time:0.0%} (longest {longest:0.0} s), shaft {hunterShaft / time:0.0%}; aim off {med:0.0} deg (95%: {p95:0.0})");
        }
    }

    private static double TurnDeg(Vector2d a, Vector2d b) => Math.Atan2(a.x * b.y - a.y * b.x, a.Dot(b)) * 180 / Math.PI;

    private static bool Shown((Vector3 At, Basis Turn, float Lens) view, Vector2d p)
    {
        foreach (double h in new[] { 0.1, 1.5 })
        {
            var v = view.Turn * (Stage.At(p, h) - view.At);
            double t = Math.Tan(view.Lens * Math.PI / 360), y = v.Y / -v.Z / t, x = v.X / -v.Z / t * 9 / 16;
            if (v.Z > 0 || Math.Abs(x) > 0.98 || Math.Abs(y) > 0.98) return false;
        }
        return true;
    }

    /// <summary>Matches EyeCheck.cs: stone <= 2.24 m (or dividing wall <= 2.95 m) vs cutaway upper iron shaft (2.24..5.2 m).</summary>
    private static (bool Stone, bool Shaft) Covered(DuelSimulation s, Vector3 camera, Vector2d p)
    {
        Vector2d c = MeshBin.ToGame(camera), d = p - c;
        double far = d.Length;
        double targetZ = Stage.Ground(p) + 0.9;
        bool stone = false, shaft = false;
        for (double t = 0.04; t < 1 - 0.2 / far; t += 0.05 / far)
        {
            var pt = c + d * t;
            double rayZ = camera.Y + (targetZ - camera.Y) * t;
            if (rayZ < 2.95 && pt.x is >= Conservatory.WallWestX and <= Conservatory.WallEastX && pt.y is >= Conservatory.StairFootY and <= Conservatory.Depth)
                stone = true;
            if (rayZ < 5.2 && s.Level.Obstacles.Any(o => o.Active && o.Polygon.Outer.Contains(pt)))
            {
                if (rayZ <= ChoirPlace.Foot) stone = true;
                else shaft = true;
            }
        }
        return (stone, shaft);
    }
}
