using Godot;
using g3;
using LanternLane.Vigil.Core.Boiler;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Playable 3D boiler cellar light-magic trial (docs/vigil/boiler-3d-trial.md).
/// Start: LanternLaneVigil.exe -- --boiler3d [--stage=0..3|--sandbox] [--seed=N] [--demo[=varied|slow|onlycuts|nomirror|noshadow|pin|chaos]] [--smoke=file] [--shot=file --at=N] [--log]
/// </summary>
public sealed partial class BoilerRoom : Node3D
{
    private BoilerFight fight = null!;
    private BoilerPlace place = null!;
    private BoilerActors3D actors = null!;
    private BoilerEffects effects = null!;
    private Hunter3D hunter = null!;
    private DuelSounds sounds = null!;
    private DuelAmbience ambience = null!;
    private BoilerMenu menu = null!;
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial stone = null!, glow = null!;

    private Eye eye = Eye.Low;
    private Vector2d camFocus = new(7.0, 4.5);
    private double camLift, shaking, flash, accumulator, clock;
    private BoilerStage stage = BoilerStage.LightBilliard;
    private uint seed = 1;
    private BoilerBot? bot;
    private BoilerHabit demoHabit = BoilerHabit.Varied;
    private bool demo, log;
    private string? smoke, shot;
    private int shotAt = 120, steps, drawn;

    // Edge-latched inputs consumed on the next simulation tick
    private bool slitPress, ringPress, bladePress, lanternTap;

    public override void _Ready()
    {
        seed = (uint)(Time.GetTicksUsec() % 100000) + 1;
        Gloom.Without(OS.GetCmdlineUserArgs());
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a == "--sandbox") stage = BoilerStage.Sandbox;
            if (a.StartsWith("--stage=")) stage = (BoilerStage)Math.Clamp(int.Parse(a[8..]), 0, 3);
            if (a == "--log") log = true;
            if (a.StartsWith("--smoke=")) (smoke, demo) = (a[8..], true);
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) shotAt = int.Parse(a[5..]);
            if (a == "--view=high") eye = Eye.High;
            if (!a.StartsWith("--demo")) continue;
            demo = true;
            demoHabit = a.Length <= 7 ? BoilerHabit.Varied : a[7..] switch
            {
                "slow" => BoilerHabit.Slow,
                "onlycuts" => BoilerHabit.OnlyCuts,
                "nomirror" => BoilerHabit.NoMirror,
                "noshadow" => BoilerHabit.NoShadow,
                "pin" => BoilerHabit.PinFocus,
                "onlypin" => BoilerHabit.OnlyPin,
                _ => BoilerHabit.Varied
            };
        }

        (Stage.Loft, Stage.Stair, Stage.Swell) = (null, null, null);
        stone = Stage.Shade("stone");
        glow = Stage.Shade("glow");

        (halo, cone, ghostLight) = Stage.Lights(this);
        halo.LightColor = cone.LightColor = Gloom.Amber;
        halo.OmniRange = 13.0f;
        halo.OmniAttenuation = 1.25f;
        cone.SpotRange = 16.0f;
        cone.SpotAngle = 44.0f;

        AddChild(cam = new Camera3D { Fov = 46, Near = 0.1f, Far = 80, Environment = Gloom.Air() });
        cam.MakeCurrent();

        AddChild(sounds = new DuelSounds());
        AddChild(ambience = new DuelAmbience());
        DuelSounds.Echo(choir: false);

        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(menu = new BoilerMenu
        {
            Quiet = demo || shot != null,
            Resume = () => menu.Open(false),
            Restart = () => { menu.Open(false); Begin(stage, ++seed); },
            SelectStage = s => { menu.Open(false); Begin(s, ++seed); },
            GetDebug = () => effects?.ShowDebug ?? false,
            SetDebug = on => { if (effects != null) effects.ShowDebug = on; },
            Changed = ApplyPicture
        });
        layer.AddChild(new FrameTimes());

        Begin(stage, seed);
        ApplyPicture();
    }

    private void ApplyPicture() =>
        Picture.Apply(this, Picture.Choose(menu.SavedPicture ?? (demo ? PictureLevel.High : null)));

    private void Begin(BoilerStage nextStage, uint nextSeed)
    {
        stage = nextStage;
        seed = nextSeed;
        place?.QueueFree();
        actors?.QueueFree();
        effects?.QueueFree();
        hunter?.QueueFree();

        fight = new BoilerFight(seed, stage);
        bot = demo ? new BoilerBot(demoHabit, seed) : null;
        menu.Fight = fight;
        menu.ResetHints();

        AddChild(place = new BoilerPlace(fight));
        AddChild(actors = new BoilerActors3D());
        AddChild(effects = new BoilerEffects());
        AddChild(hunter = new Hunter3D(stone, glow, fight.Hunter));

        camFocus = new Vector2d(BoilerFight.Width / 2, BoilerFight.Depth / 2);
        slitPress = ringPress = bladePress = lanternTap = false;
        shaking = flash = 0;

        menu.Say(stage switch
        {
            BoilerStage.Sandbox => "Sandbox: aim at copper or brass, press E to plant blade, Q to set/throw lantern",
            BoilerStage.LightBilliard => "Stage 1: bounce slits off brass, copper & blade — 2 bounces burn white-hot and split!",
            BoilerStage.ShadowPin => "Stage 2: toss lantern (Q) past the ghost, slam blade (E) into its shadow, then orbit!",
            _ => "Stage 3: bounce a slit off the Küster's chest to lure the moth — stripped plates become floor mirrors!"
        }, 5.0);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F11 }) { DuelMenu.SwitchFullScreen(); return; }
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F2 })
        {
            eye = ReferenceEquals(eye, Eye.Low) ? Eye.High : Eye.Low;
            return;
        }
        if (menu.Paused) { menu.Handle(e); return; }

        switch (e)
        {
            case InputEventMouseButton { Pressed: true } m:
                if (m.ButtonIndex == MouseButton.Left) slitPress = true;
                else if (m.ButtonIndex == MouseButton.Right) ringPress = true;
                break;
            case InputEventKey { Pressed: true, Echo: false } k:
                switch (k.PhysicalKeycode)
                {
                    case Key.E: bladePress = true; break;
                    case Key.Q: lanternTap = true; break;
                    case Key.H: effects.ShowDebug = !effects.ShowDebug; break;
                    case Key.R: Begin(stage, ++seed); break;
                    case Key.Key0: Begin(BoilerStage.Sandbox, ++seed); break;
                    case Key.Key1: Begin(BoilerStage.LightBilliard, ++seed); break;
                    case Key.Key2: Begin(BoilerStage.ShadowPin, ++seed); break;
                    case Key.Key3: Begin(BoilerStage.Chaos, ++seed); break;
                    case Key.Escape: menu.Open(true); break;
                }
                break;
        }
    }

    private Vector2d MouseWorld()
    {
        var mouse = GetViewport().GetMousePosition();
        return Stage.MouseAt(cam, mouse, 0.85);
    }

    private BoilerInput ReadHumanInput()
    {
        double x = (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right) ? 1 : 0)
                 - (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left) ? 1 : 0);
        double y = (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up) ? 1 : 0)
                 - (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down) ? 1 : 0);
        var input = new BoilerInput(
            new Vector2d(x, y),
            MouseWorld(),
            slitPress,
            ringPress,
            Input.IsPhysicalKeyPressed(Key.Space),
            bladePress,
            Input.IsPhysicalKeyPressed(Key.Q) || lanternTap);
        slitPress = ringPress = bladePress = lanternTap = false;
        return input;
    }

    private void StepOnce()
    {
        steps++;
        clock += BoilerFight.Dt;
        var beforeGhost = fight.HasGhost ? fight.WorldGhostBody() : null;
        var input = bot != null ? bot.Act(fight) : ReadHumanInput();
        fight.Step(input);

        foreach (var ev in fight.Events) HandleEvent(ev, beforeGhost);
        shaking *= Math.Exp(-10 * BoilerFight.Dt);
        flash *= Math.Exp(-9 * BoilerFight.Dt);

        effects.Step(BoilerFight.Dt, fight);
        actors.Step(BoilerFight.Dt);
        hunter.ShowLantern = !fight.LanternPlaced;
        hunter.ShowBlade = fight.Blade == null;
        hunter.Dim = fight.LanternPlaced || !fight.LanternLit || fight.Shading || fight.Relighting;
        hunter.Step(BoilerFight.Dt, fight.Hunter, fight.HunterVelocity, fight.Aim);
    }

    private void HandleEvent(BoilerEvent e, Polygon2d? beforeGhost)
    {
        if (log) GD.Print($"boiler {fight.Time:0.00} {e.Kind} at ({e.At.x:0.0},{e.At.y:0.0}) amt={e.Amount:0.00}");
        effects.Tell(fight, e);

        void Play(string name, double loud, double pitch = 1) =>
            sounds.Play(name, e.At, fight.Hunter, loud, pitch);

        switch (e.Kind)
        {
            case BoilerEventKind.SlitBurns:
                flash = Math.Max(flash, 0.7);
                if (fight.SlitWets) place.FlashPuddle();
                Play("cut", -6, 1.15);
                break;
            case BoilerEventKind.SlitHot:
                flash = 1.4;
                shaking = Math.Max(shaking, 0.045);
                Play("glass", -2, 1.35);
                Play("flash", -6, 1.25);
                break;
            case BoilerEventKind.Cut:
                shaking = Math.Max(shaking, e.Extra >= 2 ? 0.042 : 0.022);
                if (beforeGhost != null) actors.SpawnCutScraps(beforeGhost, fight.WorldGhostBody(), fight.Ghost);
                Play("wound", -5, e.Extra >= 2 ? 1.2 : 1.0);
                break;
            case BoilerEventKind.GhostSplit:
                shaking = Math.Max(shaking, 0.048);
                Play("glass", -2, 0.85);
                menu.Say("Clean split — trap the halves across a pillar or ring!");
                break;
            case BoilerEventKind.GhostSnagged:
                Play("pinned", -6, 1.15);
                break;
            case BoilerEventKind.RingCast:
                Play("seal", -6, 1.1);
                break;
            case BoilerEventKind.Caught:
                Play("pinned", -4, 1.0);
                break;
            case BoilerEventKind.ShadowBroke:
            case BoilerEventKind.Blocked:
                Play("clang", -7, 0.9);
                break;
            case BoilerEventKind.BallFrozen:
                Play("glass", -10, 1.5);
                break;
            case BoilerEventKind.TurnedBack:
                Play("steel", -4, 1.25);
                break;
            case BoilerEventKind.BladePlanted:
                Play("steel", -5, 0.95);
                break;
            case BoilerEventKind.BladeTaken:
                Play("swish", -8, 1.1);
                break;
            case BoilerEventKind.LanternDropped:
            case BoilerEventKind.LanternClink:
                Play("clank", -6, 1.15);
                break;
            case BoilerEventKind.LanternThrown:
                Play("swish", -7, 0.95);
                break;
            case BoilerEventKind.LanternSnuffed:
                shaking = Math.Max(shaking, 0.040);
                Play("sealend", -3, 0.75);
                menu.Say("Lantern snuffed — walk to it and press Q to strike sparks!");
                break;
            case BoilerEventKind.LanternSpark:
                Play("steel", -10, 1.45);
                break;
            case BoilerEventKind.LanternRelit:
                flash = 0.9;
                Play("flash", -7, 1.2);
                break;
            case BoilerEventKind.PressureBurst:
                flash = 1.1;
                shaking = Math.Max(shaking, 0.036);
                Play("flash", -4, 0.95);
                menu.Say("Lantern overheated and burst!");
                break;
            case BoilerEventKind.ShadowPinned:
                shaking = Math.Max(shaking, 0.030);
                Play("pinned", -3, 1.05);
                menu.Say("Shadow pinned — walk around the blade with the lantern to swing it!");
                break;
            case BoilerEventKind.PinSlam:
                shaking = Math.Max(shaking, 0.045);
                Play("stone", -4, 1.1);
                break;
            case BoilerEventKind.PinBroken:
                Play("cloth", -6, 0.9);
                break;
            case BoilerEventKind.SabreCut:
                Play("swish", -6, 1.05);
                break;
            case BoilerEventKind.MothDive:
                Play("leap", -6, 1.2);
                break;
            case BoilerEventKind.MothDropped:
                Play("thump", -6, 1.1);
                break;
            case BoilerEventKind.MothHitKuster:
                shaking = Math.Max(shaking, 0.052);
                flash = 1.0;
                Play("flash", -3, 1.1);
                Play("armour", -4, 1.1);
                menu.Say("The moth crashed into the Küster's hood!");
                break;
            case BoilerEventKind.KusterReflected:
                Play("clang", -4, 1.35);
                menu.Say("Reflected off his breastplate — the moth sees the glint!");
                break;
            case BoilerEventKind.KusterPlateOff:
                shaking = Math.Max(shaking, 0.050);
                Play("armour", -2, 0.9);
                Play("steel", -3, 0.85);
                menu.Say("Plate stripped — bounce your next slit off it!");
                break;
            case BoilerEventKind.KusterPoleStuck:
                shaking = Math.Max(shaking, 0.030);
                Play("stone", -5, 1.0);
                menu.Say("His pole is stuck — cut across the shaft!");
                break;
            case BoilerEventKind.KusterPoleCut:
                shaking = Math.Max(shaking, 0.045);
                Play("steel", -2, 1.1);
                break;
            case BoilerEventKind.KusterSwing:
                Play("swish", -5, 0.72);
                break;
            case BoilerEventKind.KusterWound:
                Play("wound", -5, 0.9);
                break;
            case BoilerEventKind.KusterFreed:
                Play("gone", -3, 1.0);
                break;
            case BoilerEventKind.Hurt:
                shaking = Math.Max(shaking, 0.058);
                Play("hurt", -2, 0.95);
                break;
            case BoilerEventKind.Won:
                Play("won", -4, 1.0);
                break;
            case BoilerEventKind.Lost:
                Play("lost", -4, 1.0);
                break;
        }
    }

    public override void _Process(double delta)
    {
        double danger = fight.Over || stage == BoilerStage.Sandbox ? 0 : 0.7;
        ambience.Follow(fight.Won, fight.Lost, danger, fight.Life / (double)BoilerFight.Lives, menu.Paused, delta);

        if (shot != null)
        {
            while (steps < shotAt && !fight.Over) StepOnce();
        }
        else if (!menu.Paused)
        {
            accumulator = Math.Min(accumulator + delta, 0.1);
            while (accumulator >= BoilerFight.Dt - 1e-6)
            {
                accumulator -= BoilerFight.Dt;
                StepOnce();
            }
            if (demo && smoke == null && fight.Over && clock > 4.0) Begin(stage, ++seed);
        }

        UpdateCamera(delta);
        UpdateCutawayFigures();
        UpdateLights();
        place.UpdateProps(delta, clock);
        hunter.Draw();
        actors.Draw(fight);
        var aimForPreview = bot != null || shot != null
            ? (fight.Stage == BoilerStage.Sandbox ? new Vector2d(1.25, 7.75) : fight.Hunter + fight.Aim * 4.5)
            : MouseWorld();
        effects.Draw(fight, aimForPreview, cam.Position);

        drawn++;
        if (smoke != null && drawn == 4) RunSmoke();
        if (shot != null && drawn >= 6)
        {
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GetTree().Quit();
        }
    }

    private void UpdateCutawayFigures()
    {
        var away = new Vector3(0, -100, 0);
        var figs = new[] { MeshBin.ToGodot(fight.Hunter, 0.9), away, away, away };
        int slot = 1;
        if (fight.HasGhost && fight.GhostState != BoilerGhostState.Dead)
            figs[slot++] = MeshBin.ToGodot(fight.Ghost, 1.0);
        if (fight.SplitHalf is { } half && slot < 4)
            figs[slot++] = MeshBin.ToGodot(half.Position, 0.95);
        if (fight.Stage == BoilerStage.Chaos)
        {
            if (fight.Kuster is { Alive: true } k && slot < 4)
                figs[slot++] = MeshBin.ToGodot(k.Position, 1.15);
            if (fight.Moth is { Alive: true } m && slot < 4)
                figs[slot++] = MeshBin.ToGodot(m.Position, 1.15);
        }
        if (fight.LanternPlaced && slot < 4)
            figs[slot++] = MeshBin.ToGodot(fight.LanternPos, 0.45);
        Surfaces.Everywhere("figures", figs);
    }

    private void UpdateCamera(double delta)
    {
        // Gentle +9 degree camera lift when planning a ring, setting the lantern down, or swinging a shadow pin!
        bool liftWanted = fight.LanternPlaced || fight.RingLeft > 0 || fight.Pin != null;
        camLift += ((liftWanted ? 1.0 : 0.0) - camLift) * (delta <= 0 ? 1 : 1 - Math.Exp(-6 * delta));

        var roomMid = new Vector2d(BoilerFight.Width / 2, BoilerFight.Depth / 2);
        var target = roomMid * 0.72 + fight.Hunter * 0.28;
        camFocus += (target - camFocus) * (delta <= 0 ? 1 : 1 - Math.Exp(-7 * delta));

        if (ReferenceEquals(eye, Eye.High))
        {
            Stage.Look(cam, camFocus, 14.2, 68, 0);
        }
        else
        {
            double tilt = 42.0 + 10.0 * camLift;
            double pitch = 39.0 + 10.0 * camLift;
            double dist = 13.8 + 1.0 * camLift;
            Stage.Look(cam, camFocus, dist, tilt, 0);
            cam.RotationDegrees = new Vector3((float)-pitch, 0, 0);
        }

        if (shaking > 1e-4)
            cam.Position += cam.Basis * new Vector3((float)(Math.Sin(clock * 89) * shaking), (float)(Math.Cos(clock * 73) * shaking), 0);
    }

    private void UpdateLights()
    {
        bool strong = StrongLight.Runs;
        var lPos = MeshBin.ToGodot(fight.LanternPos, fight.LanternZ);
        halo.Position = cone.Position = lPos;
        var aimPos = fight.LanternPos + fight.Aim * 4.5;
        cone.LookAt(MeshBin.ToGodot(aimPos, Math.Max(0.25, fight.LanternZ * 0.75)), Vector3.Up);

        double basePower = !fight.LanternLit
            ? (fight.Relighting ? 0.35 + 0.45 * Math.Abs(Math.Sin(clock * 32)) : 0.04)
            : fight.Shading ? 0.55
            : 1.0 + 0.03 * Math.Sin(clock * 12) + 0.25 * fight.Pressure;

        halo.LightEnergy = (float)((strong ? 4.2 : 1.35) * basePower + 4.5 * flash);
        cone.LightEnergy = (float)((strong ? 5.2 : 2.1) * (fight.LanternPlaced ? 0.25 : basePower) + 12.0 * flash);

        if (fight.HasGhost && fight.GhostState != BoilerGhostState.Dead)
        {
            ghostLight.Position = MeshBin.ToGodot(fight.Ghost, 1.15);
            ghostLight.LightEnergy = (float)((strong ? 1.4 : 0.9) * Math.Max(0.25, fight.GhostShare));
        }
        else if (fight.Stage == BoilerStage.Chaos && fight.Kuster is { Alive: true } k)
        {
            ghostLight.Position = MeshBin.ToGodot(k.Position, 1.35);
            ghostLight.LightEnergy = (float)((strong ? 1.3 : 0.85) * Math.Max(0.2, k.InnerLight) * (0.5 + 0.5 * k.HoodGlow));
        }
        else
        {
            ghostLight.LightEnergy = 0;
        }
    }

    private void RunSmoke()
    {
        while (!fight.Over && fight.Time < 120) StepOnce();
        System.IO.File.WriteAllText(smoke!, $"SMOKE_OK boiler3d stage={stage} won={fight.Won} lost={fight.Lost} time={fight.Time:0.0} banks={fight.BankHits} pins={fight.PinsLanded} friendly={fight.FriendlyFireEvents}\n");
        GetTree().Quit();
    }
}
