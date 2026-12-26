using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Staff;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Playable 3D Quarterstaff + Parry-Charge -> Friendly-Fire Arena prototype.
/// Start: Kampfstab.bat or LanternLaneVigil.exe -- --staff [--wave=0..3|--playground] [--seed=N] [--demo[=parry|slow|noparry]] [--smoke=file] [--shot=file --at=N]
/// </summary>
public sealed partial class StaffRoom : Node3D
{
    private StaffFight fight = null!;
    private StaffPlace place = null!;
    private StaffActors3D actors = null!;
    private StaffEffects effects = null!;
    private Hunter3D hunter = null!;
    private DuelSounds sounds = null!;
    private DuelAmbience ambience = null!;
    private StaffHud hud = null!;
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial stone = null!, glow = null!;

    private Eye eye = Eye.Low;
    private Vector2d camFocus = new(9.0, 6.0);
    private double shaking, flash, accumulator, clock;
    private StaffMode mode = StaffMode.Wave1;
    private uint seed = 1;
    private StaffBot? bot;
    private StaffHabit demoHabit = StaffHabit.ParryDomino;
    private bool demo, log;
    private string? smoke, shot;
    private int shotAt = 120, steps, drawn;

    // Edge-latched inputs consumed cleanly on the next 60 Hz simulation step
    private bool strikePress, parryPress, dashPress;

    public override void _Ready()
    {
        seed = (uint)(Time.GetTicksUsec() % 100000) + 1;
        Gloom.Without(OS.GetCmdlineUserArgs());
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a == "--playground") mode = StaffMode.Playground;
            if (a.StartsWith("--wave=")) mode = (StaffMode)Math.Clamp(int.Parse(a[7..]), 0, 3);
            if (a == "--log") log = true;
            if (a.StartsWith("--smoke=")) (smoke, demo) = (a[8..], true);
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) shotAt = int.Parse(a[5..]);
            if (a == "--view=high") eye = Eye.High;
            if (!a.StartsWith("--demo")) continue;
            demo = true;
            demoHabit = a.Length <= 7 ? StaffHabit.ParryDomino : a[7..] switch
            {
                "slow" => StaffHabit.Slow,
                "noparry" => StaffHabit.NoParry,
                _ => StaffHabit.ParryDomino
            };
        }

        (Stage.Loft, Stage.Stair, Stage.Swell) = (null, null, null);
        stone = Stage.Shade("stone");
        glow = Stage.Shade("glow");

        (halo, cone, ghostLight) = Stage.Lights(this);
        halo.LightColor = new Color(1.0f, 0.84f, 0.56f);
        cone.LightColor = new Color(1.0f, 0.88f, 0.65f);
        halo.OmniRange = 16.0f;
        halo.OmniAttenuation = 1.0f;
        cone.SpotRange = 18.0f;
        cone.SpotAngle = 52.0f;

        AddChild(cam = new Camera3D { Fov = 46, Near = 0.1f, Far = 90, Environment = Gloom.Air() });
        cam.MakeCurrent();

        AddChild(sounds = new DuelSounds());
        AddChild(ambience = new DuelAmbience());
        DuelSounds.Echo(choir: true);

        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(hud = new StaffHud
        {
            Quiet = smoke != null,
            Resume = () => hud.Open(false),
            Restart = () => { hud.Open(false); Begin(mode, ++seed); },
            SelectMode = m => { hud.Open(false); Begin(m, ++seed); }
        });
        layer.AddChild(new FrameTimes());

        Begin(mode, seed);
        Picture.Apply(this, Picture.Choose(demo ? PictureLevel.High : null));
    }

    private void Begin(StaffMode nextMode, uint nextSeed)
    {
        mode = nextMode;
        seed = nextSeed;
        place?.QueueFree();
        actors?.QueueFree();
        effects?.QueueFree();
        hunter?.QueueFree();

        fight = new StaffFight(seed, mode);
        bot = demo ? new StaffBot(demoHabit, seed) : null;
        hud.Fight = fight;

        AddChild(place = new StaffPlace(fight));
        AddChild(actors = new StaffActors3D());
        AddChild(effects = new StaffEffects());
        AddChild(hunter = new Hunter3D(stone, glow, fight.Hunter) { ShowLantern = false, ShowBlade = false });

        camFocus = new Vector2d(StaffFight.Width * 0.5, StaffFight.Depth * 0.5);
        strikePress = parryPress = dashPress = false;
        shaking = flash = 0;

        hud.Callout(mode switch
        {
            StaffMode.Playground => "Playground: RMB Parry to Charge — LMB to Launch Enemies into Each Other!",
            StaffMode.Wave1 => "Wave 1/3 — RMB Parry to Charge · LMB Launch into Allies!",
            StaffMode.Wave2 => "Wave 2/3 — Bell-Warden! Bait his sweep or smash Chargers into him!",
            _ => "Wave 3/3 — Chaos Gauntlet! Chain Friendly-Fire Dominos!"
        }, new Color(1.0f, 0.90f, 0.55f), 3.4);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F11 }) { DuelMenu.SwitchFullScreen(); return; }
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F2 })
        {
            eye = ReferenceEquals(eye, Eye.Low) ? Eye.High : Eye.Low;
            return;
        }
        if (hud.Paused) { hud.Handle(e); return; }

        switch (e)
        {
            case InputEventMouseButton { Pressed: true } m:
                if (m.ButtonIndex == MouseButton.Left) strikePress = true;
                else if (m.ButtonIndex == MouseButton.Right) parryPress = true;
                break;
            case InputEventKey { Pressed: true, Echo: false } k:
                switch (k.PhysicalKeycode)
                {
                    case Key.Space: dashPress = true; break;
                    case Key.R: Begin(mode, ++seed); break;
                    case Key.Key0: Begin(StaffMode.Playground, ++seed); break;
                    case Key.Key1: Begin(StaffMode.Wave1, ++seed); break;
                    case Key.Key2: Begin(StaffMode.Wave2, ++seed); break;
                    case Key.Key3: Begin(StaffMode.Wave3, ++seed); break;
                    case Key.Escape: hud.Open(true); break;
                }
                break;
        }
    }

    private Vector2d MouseWorld() => Stage.MouseAt(cam, GetViewport().GetMousePosition(), 0.90);

    private StaffInput ReadHumanInput()
    {
        double x = (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right) ? 1 : 0)
                 - (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left) ? 1 : 0);
        double y = (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up) ? 1 : 0)
                 - (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down) ? 1 : 0);
        var input = new StaffInput(new Vector2d(x, y), MouseWorld(), strikePress, parryPress, dashPress);
        strikePress = parryPress = dashPress = false;
        return input;
    }

    private void StepOnce()
    {
        steps++;
        clock += StaffFight.Dt;
        var input = bot != null ? bot.Act(fight) : ReadHumanInput();
        fight.Step(input);

        foreach (var ev in fight.Events) HandleEvent(ev);
        shaking *= Math.Exp(-12 * StaffFight.Dt);
        flash *= Math.Exp(-10 * StaffFight.Dt);

        effects.Step(StaffFight.Dt, fight);
        actors.Step(StaffFight.Dt);
        hunter.Step(StaffFight.Dt, fight.Hunter, fight.HunterVelocity, fight.Aim);
    }

    private void HandleEvent(StaffEvent e)
    {
        if (log) GD.Print($"staff {fight.Time:0.00} {e.Kind} at ({e.At.x:0.0},{e.At.y:0.0}) amt={e.Amount} chain={e.Chain} {e.Label}");
        effects.Tell(fight, e);

        void Play(string name, double loud, double pitch = 1) =>
            sounds.Play(name, e.At, fight.Hunter, loud, pitch);

        switch (e.Kind)
        {
            case StaffEventKind.Dash:
                Play("dodge", -5, 1.18);
                break;
            case StaffEventKind.Strike:
                Play("swish", -6, 1.12);
                if (e.Amount > 0) Play("strike", -4, 1.05);
                break;
            case StaffEventKind.ChargedLaunch:
                flash = 1.1;
                shaking = Math.Max(shaking, 0.055);
                Play("steel", -2, 1.15);
                Play("flash", -4, 1.20);
                hud.Callout(e.Label, new Color(0.55f, 0.96f, 1.0f), 1.1);
                break;
            case StaffEventKind.ParryStart:
                Play("swish", -7, 1.32);
                break;
            case StaffEventKind.ParrySuccess:
                flash = 1.3;
                shaking = Math.Max(shaking, 0.052);
                Play("clang", -1, 1.20);
                Play("charge" + Math.Clamp(e.Amount, 1, 3), -2, 1.05);
                hud.Callout(e.Label, new Color(1.0f, 0.90f, 0.42f), 1.45);
                break;
            case StaffEventKind.ParryOrbReflect:
                Play("glass", -3, 1.40);
                break;
            case StaffEventKind.ParryChargerDeflect:
                Play("armour", -3, 1.25);
                break;
            case StaffEventKind.EnemyWindup:
                if (e.Amount == (int)StaffEnemyKind.Warden) Play("bell", -4, 0.85);
                else if (e.Amount == (int)StaffEnemyKind.Charger) Play("crouch", -4, 1.10);
                else Play("windup", -5, 1.18);
                break;
            case StaffEventKind.EnemyAttack:
                if (e.Amount == (int)StaffEnemyKind.Warden) Play("swing", -3, 0.72);
                else if (e.Amount == (int)StaffEnemyKind.Charger) Play("leap", -3, 0.95);
                else Play("flash", -7, 1.35);
                break;
            case StaffEventKind.DominoCrash:
                flash = 1.35;
                shaking = Math.Max(shaking, 0.072);
                Play("armour", -1, 0.95 + 0.12 * e.Chain);
                Play("stone", -2, 1.10);
                hud.Callout(e.Label, e.Chain >= 2 ? new Color(0.45f, 1.0f, 1.0f) : new Color(1.0f, 0.82f, 0.36f), 1.75);
                break;
            case StaffEventKind.FriendlyFireHit:
                shaking = Math.Max(shaking, 0.052);
                Play("armour", -3, 1.08);
                hud.Callout(e.Label, new Color(1.0f, 0.78f, 0.34f), 1.5);
                break;
            case StaffEventKind.WallSlam:
                shaking = Math.Max(shaking, 0.048);
                Play("rock", -2, 0.95);
                hud.Callout(e.Label, new Color(0.95f, 0.78f, 0.50f), 1.25);
                break;
            case StaffEventKind.OrbExplode:
                shaking = Math.Max(shaking, 0.040);
                Play("flash", -4, 0.95);
                break;
            case StaffEventKind.EnemyKilled:
                Play("gone", -5, 1.15);
                break;
            case StaffEventKind.HunterHurt:
                shaking = Math.Max(shaking, 0.078);
                Play("hurt", -1, 0.95);
                hud.Callout($"{e.Label}  (RMB Parry / Space Dash)", new Color(1.0f, 0.35f, 0.28f), 2.1);
                break;
            case StaffEventKind.WaveCleared:
                Play("seal", -3, 1.1);
                hud.Callout(e.Label, new Color(0.62f, 1.0f, 0.72f), 2.0);
                break;
            case StaffEventKind.WaveStarted:
                if (!string.IsNullOrEmpty(e.Label))
                    hud.Callout(e.Label, new Color(1.0f, 0.90f, 0.55f), 2.4);
                break;
            case StaffEventKind.Won:
                Play("won", -2, 1.0);
                break;
            case StaffEventKind.Lost:
                Play("lost", -2, 1.0);
                break;
        }
    }

    public override void _Process(double delta)
    {
        double danger = fight.Over || fight.Playground ? 0 : 0.75;
        ambience.Follow(fight.Won, fight.Lost, danger, fight.Lives / (double)StaffFight.MaxLives, hud.Paused, delta);

        if (shot != null)
        {
            while (steps < shotAt && !fight.Over) StepOnce();
        }
        else if (!hud.Paused)
        {
            accumulator = Math.Min(accumulator + delta, 0.1);
            while (accumulator >= StaffFight.Dt - 1e-6)
            {
                accumulator -= StaffFight.Dt;
                StepOnce();
            }
            if (demo && smoke == null && fight.Over && clock > 3.5) Begin(mode, ++seed);
        }

        UpdateCamera(delta);
        UpdateCutawayFigures();
        UpdateLights();
        place.UpdateLights(clock);
        hunter.Draw();
        actors.Draw(fight, cam.Position);
        effects.Draw(fight, cam.Position);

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
        var figs = new[] { MeshBin.ToGodot(fight.Hunter, 0.95), away, away, away };
        int slot = 1;
        foreach (var e in fight.Enemies)
        {
            if (!e.Alive || slot >= 4) continue;
            figs[slot++] = MeshBin.ToGodot(e.Position, 1.1);
        }
        Surfaces.Everywhere("figures", figs);
    }

    private void UpdateCamera(double delta)
    {
        var mid = new Vector2d(StaffFight.Width * 0.5, StaffFight.Depth * 0.5);
        var target = mid * 0.65 + fight.Hunter * 0.35;
        camFocus += (target - camFocus) * (delta <= 0 ? 1 : 1 - Math.Exp(-8 * delta));

        if (ReferenceEquals(eye, Eye.High))
        {
            Stage.Look(cam, camFocus, 18.0, 68, 0);
        }
        else
        {
            Stage.Look(cam, camFocus, 16.5, 48, 0);
            cam.RotationDegrees = new Vector3(-46, 0, 0);
        }

        if (shaking > 1e-4)
            cam.Position += cam.Basis * new Vector3((float)(Math.Sin(clock * 92) * shaking), (float)(Math.Cos(clock * 78) * shaking), 0);
    }

    private void UpdateLights()
    {
        bool strong = StrongLight.Runs;
        halo.Position = cone.Position = MeshBin.ToGodot(fight.Hunter, 1.45);
        var aimPos = fight.Hunter + fight.Aim * 5.0;
        cone.LookAt(MeshBin.ToGodot(aimPos, 0.8), Vector3.Up);

        double chargeGlow = 1.0 + 0.28 * fight.Charge;
        halo.LightColor = fight.Charge > 0 ? new Color(0.88f, 0.95f, 1.0f) : new Color(1.0f, 0.84f, 0.56f);
        halo.LightEnergy = (float)((strong ? 4.4 : 2.1) * chargeGlow + 4.5 * flash);
        cone.LightEnergy = (float)((strong ? 4.8 : 2.2) * chargeGlow + 6.0 * flash);

        var warden = fight.Enemies.FirstOrDefault(e => e.Alive && e.Kind == StaffEnemyKind.Warden);
        if (warden != null)
        {
            ghostLight.Position = MeshBin.ToGodot(warden.Position, 1.45);
            ghostLight.LightEnergy = strong ? 2.2f : 1.4f;
        }
        else
        {
            ghostLight.LightEnergy = 0;
        }
    }

    private void RunSmoke()
    {
        while (!fight.Over && fight.Time < 90) StepOnce();
        System.IO.File.WriteAllText(smoke!, $"SMOKE_OK staff wave={fight.Wave} won={fight.Won} lost={fight.Lost} time={fight.Time:0.0} parries={fight.ParriesLanded} launches={fight.LaunchesLanded} ff={fight.FriendlyFireHits} ffKills={fight.FriendlyFireKills} maxDomino={fight.MaxDominoChain}\n");
        GetTree().Quit();
    }
}
