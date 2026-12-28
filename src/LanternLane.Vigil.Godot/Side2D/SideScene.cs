using System.Globalization;
using g3;
using Godot;
using LanternLane.Vigil.Core.Volley;

namespace LanternLane.Vigil.Godot.Side2D;

/// <summary>
/// The staff fight from the side (docs/vigil/side-staff-trial.md). VolleyFight decides everything, this only shows it.
/// Arguments: --wave=0..3 --seed=n --demo[=habit] --shot=file.png --at=step[,step...] --smoke=file.txt
/// </summary>
public sealed partial class SideScene : Node2D
{
    private const float PerMetre = SideStage.PerMetre;
    private static readonly Color Amber = new(1.0f, 0.74f, 0.30f), Fire = new(1.0f, 0.45f, 0.10f), Ghost = new(0.72f, 1.0f, 0.55f), Steel = new(0.9f, 0.97f, 1.0f);

    /// <summary>One figure on the stage: its puppet, drawn as one picture, and what it looked like a step ago.</summary>
    private sealed class Actor
    {
        public required CanvasGroup Group;
        public required Puppet Puppet;
        public required ShaderMaterial Material;
        public Vector2d Before, Now;
        public float Roll, Gone, Lane;
        public int Facing = 1;
    }

    private VolleyFight fight = null!;
    private VolleyBot? bot;
    private VolleyHabit habit = VolleyHabit.Good;
    private bool demo;
    private int wave = 1;
    private uint seed = 1;
    private bool seeded;

    private Node2D root = null!;
    private SideStage stage = null!;
    private SideSparks sparks = null!;
    private SideSounds sounds = null!;
    private SideHud hud = null!;
    private Shadows shadows = null!;
    private Actor hunter = null!;
    private readonly Dictionary<int, Actor> foes = new();
    private PointLight2D lantern = null!, staffLight = null!, fireLight = null!;
    private Sprite2D lanternHalo = null!, staffHalo = null!;

    private double behind, tempo = 1, finish = 9, steps;
    private float left, shake, zoom = 1, stepSound;
    private Vector2 focus = SideStage.Screen / 2;
    private bool paused, tapStrike, tapParry, tapVault;

    private string? shot;
    private readonly Queue<int> shotsAt = new();
    private int shotCount, frame;

    public override void _Ready()
    {
        string? smoke = null;
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--wave=")) wave = Math.Clamp(int.Parse(a[7..]), 0, 3);
            if (a.StartsWith("--seed=")) (seed, seeded) = (uint.Parse(a[7..]), true);
            if (a.StartsWith("--demo")) demo = true;
            if (a.StartsWith("--demo=")) habit = Enum.Parse<VolleyHabit>(a[7..], true);
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) foreach (string n in a[5..].Split(',')) shotsAt.Enqueue(int.Parse(n));
            if (a.StartsWith("--smoke=")) smoke = a[8..];
        }
        if (shot is not null && shotsAt.Count == 0) shotsAt.Enqueue(120);
        if (smoke is not null) { Smoke(smoke); return; }

        AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Canvas, GlowEnabled = true, GlowIntensity = 0.35f, GlowStrength = 1.0f, GlowBloom = 0.0f, GlowHdrThreshold = 0.92f,
                GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive, TonemapMode = global::Godot.Environment.ToneMapper.Linear
            }
        });
        root = new Node2D();
        AddChild(root);
        root.AddChild(stage = new SideStage());
        stage.World.AddChild(shadows = new Shadows());
        hunter = MakeActor(new HunterPuppet());
        hunter.Group.ZIndex = 5;
        stage.World.AddChild(sparks = new SideSparks());
        lantern = stage.Light(stage.World, Vector2.Zero, new Color(1, 0.60f, 0.24f), 1.0f, 3.0f);
        staffLight = stage.Light(stage.World, Vector2.Zero, new Color(1, 0.75f, 0.35f), 0, 2.6f);
        fireLight = stage.Light(stage.World, Vector2.Zero, new Color(1, 0.5f, 0.16f), 0, 3.0f);
        lanternHalo = stage.Halo(stage.World, Vector2.Zero, 62, new Color(1, 0.55f, 0.18f, 0.55f));
        staffHalo = stage.Halo(stage.World, Vector2.Zero, 40, new Color(1, 0.75f, 0.35f, 0));
        lanternHalo.ZIndex = staffHalo.ZIndex = 8;

        var above = new CanvasLayer { Layer = 5 };
        AddChild(above);
        above.AddChild(hud = new SideHud());
        AddChild(sounds = new SideSounds());
        if (shot is null) Input.MouseMode = Input.MouseModeEnum.Confined;
        Start(wave);
    }

    private void Start(int from)
    {
        wave = from;
        if (!seeded) seed = (uint)Time.GetTicksUsec() % 1000003 + 1;
        fight = new VolleyFight(seed, wave);
        bot = demo ? new VolleyBot(habit, seed) : null;
        foreach (var a in foes.Values) a.Group.QueueFree();
        foes.Clear();
        sparks.Clear();
        hud.Fight = fight;
        hud.Forget();
        hunter.Before = hunter.Now = fight.Hunter;
        (tempo, finish, behind, paused, hud.Paused) = (1, 9, 0, false, false);
        zoom = 1;
        Follow(1000);
        hud.Begin(wave, fight.Enemies.Select(e => e.Kind));
    }

    /// <summary>Without a window: a practice player fights until the end, and the result is written down.</summary>
    private void Smoke(string path)
    {
        SetProcess(false);
        var f = new VolleyFight(seed, Math.Max(1, wave));
        var b = new VolleyBot(habit, seed);
        while (!f.Over && f.Clock < 240) f.Step(b.Next(f));
        string said = string.Create(CultureInfo.InvariantCulture, $"SMOKE_OK side wave={f.Wave} won={f.Won} lost={f.Lost} time={f.Clock:F1} parries={f.Parries} launches={f.Launches} kills={f.Kills} byFriends={f.KillsByFriends}");
        GD.Print(said);
        System.IO.File.WriteAllText(path, said + "\n");
        GetTree().Quit(f.Over ? 0 : 1);
    }

    private Actor MakeActor(Puppet p)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/figure.gdshader") };
        var g = new CanvasGroup { Material = m, FitMargin = 24, ClearMargin = 24, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
        stage.World.AddChild(g);
        g.AddChild(p);
        p.Modulate = new Color(0.95f, 0.97f, 0.97f);
        return new Actor { Group = g, Puppet = p, Material = m };
    }

    // ------------------------------------------------------------------ keys

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } b)
        {
            if (hud.Showing) { hud.Skip(); return; }
            if (b.ButtonIndex == MouseButton.Left) tapStrike = true;
            if (b.ButtonIndex == MouseButton.Right) tapParry = true;
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        switch (k.PhysicalKeycode)
        {
            case Key.Space: tapVault = true; break;
            case Key.Escape: hud.Paused = paused = !paused; Input.MouseMode = paused ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Confined; break;
            case Key.Q when paused: GetTree().Quit(); break;
            case Key.R: Start(wave); break;
            case Key.Key0: Start(0); break;
            case Key.Key1: Start(1); break;
            case Key.Key2: Start(2); break;
            case Key.Key3: Start(3); break;
            case Key.F11:
                DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                break;
        }
    }

    private VolleyInput Keys()
    {
        if (bot is not null) return bot.Next(fight);
        double walk = (Pressed(Key.D) || Pressed(Key.Right) ? 1 : 0) - (Pressed(Key.A) || Pressed(Key.Left) ? 1 : 0);
        var at = (stage.World.GetGlobalTransform().AffineInverse() * GetGlobalMousePosition() - SideStage.At(0, 0)) / PerMetre;
        var keys = new VolleyInput(walk, new Vector2d(at.X, -at.Y),
            tapStrike || Input.IsMouseButtonPressed(MouseButton.Left), tapParry || Input.IsMouseButtonPressed(MouseButton.Right), tapVault || Pressed(Key.Space));
        tapStrike = tapParry = tapVault = false;
        return keys;
        static bool Pressed(Key k) => Input.IsPhysicalKeyPressed(k);
    }

    // ------------------------------------------------------------------ time

    public override void _Process(double real)
    {
        if (paused) { hud.QueueRedraw(); return; }
        if (shot is null) { Pass((float)Math.Min(real, 0.1)); return; }
        // for a picture only the last frames before it are drawn, the others just happen
        while (shotsAt.Count > 0 && ++frame < shotsAt.Peek() - 2) Pass(1 / 60f);
        Pass(1 / 60f);
        TakeShot();
    }

    private void Pass(float dt)
    {

        finish += dt;
        tempo = finish < 0.9 ? 0.22 : 1;
        behind = Math.Min(behind + dt * 60 * tempo, 6);
        if (hud.Showing) behind = 0;
        while (behind >= 1)
        {
            behind--;
            OneStep();
        }
        Show((float)behind, dt * (float)tempo, dt);
        hud.Pass(dt);
    }

    private void OneStep()
    {
        steps++;
        hunter.Before = fight.Hunter;
        foreach (var e in fight.Enemies) if (foes.TryGetValue(e.Id, out var a)) a.Before = e.At;
        fight.Step(Keys());
        hunter.Now = fight.Hunter;
        foreach (var e in fight.Enemies)
        {
            if (!foes.TryGetValue(e.Id, out var a))
            {
                a = foes[e.Id] = MakeActor(e.Kind switch { VolleyKind.Hound => new HoundPuppet(), VolleyKind.Guard => new GuardPuppet(), _ => new BearerPuppet() });
                a.Before = e.At;
                // each a little nearer or farther, so that two at one place can be told apart
                a.Lane = (e.Id * 5 % 7 - 3) * 2.6f;
                a.Group.ZIndex = a.Lane > 0 ? 6 : 4;
            }
            a.Now = e.At;
        }
        foreach (var v in fight.Events) Tell(v);
        foreach (int id in foes.Keys.Where(id => fight.Enemies.All(e => e.Id != id)).ToList())
        {
            foes[id].Group.QueueFree();
            foes.Remove(id);
        }
        if (fight.Hold == 0)
        {
            if (fight.SwingLeft > 0)
            {
                double one = VolleyFight.Dt / VolleyFight.SwingTime;
                for (int i = 3; i >= 0; i--)
                {
                    var s = fight.Staff(fight.SwingProgress - one * i / 4);
                    sparks.Blade(-1, Spot(s.P0), Spot(s.P1), fight.SwingLit ? Amber with { A = 0.95f } : new Color(0.9f, 0.85f, 0.65f, 0.55f));
                }
            }
            foreach (var e in fight.Enemies)
            {
                if (e.Kind == VolleyKind.Guard && e.State == VolleyState.Attack)
                {
                    for (int i = 3; i >= 0; i--)
                    {
                        var p = VolleyFight.Pole(e, (e.Time - VolleyFight.Dt * i / 4) / VolleyFight.SweepTime);
                        sparks.Blade(e.Id, Spot(p.P0), Spot(p.P1), new Color(1.0f, 0.40f, 0.20f, 0.8f));
                    }
                }
                if (e.State == VolleyState.Flying) sparks.Burst(Spot(e.Middle), new Vector2((float)-e.Speed.x, (float)e.Speed.y), 2, 160, Amber with { A = 0.6f }, 0.4f, 0, true, 0.25f, 3);
            }
            foreach (var f in fight.Fires) sparks.Burst(Spot(f.At), new Vector2((float)-f.Speed.x, (float)f.Speed.y), 3, 130, f.Returned ? Amber : Fire, 0.6f, -160, false, 0.32f, 5);
        }
    }

    private static Vector2 Spot(Vector2d p) => SideStage.At(p.x, p.y);

    // ------------------------------------------------------------------ what happens, seen and heard

    private void Tell(in VolleyEvent v)
    {
        var at = Spot(v.At);
        var way = new Vector2((float)v.Way.x, (float)-v.Way.y);
        switch (v.Kind)
        {
            case VolleyEventKind.Swing: sounds.Play("swish", v.Amount > 0 ? -3 : -8, v.Amount > 0 ? 0.8f : 1.05f); break;
            case VolleyEventKind.Struck:
                sparks.Burst(at, way, v.Amount > 1 ? 16 : 9, 520, v.Who == VolleyKind.Guard ? Steel : Ghost);
                sounds.Play(v.Who == VolleyKind.Guard ? "clank" : "thump", -7, 1.15f);
                shake = Math.Max(shake, 3);
                break;
            case VolleyEventKind.Launched:
                sparks.Burst(at, way, 30, 900, Amber, 0.45f);
                sparks.Wave(at, 150, Amber);
                hud.Ink(OnScreen(at), 0.16);
                sounds.Play("thump", -1, 0.8f);
                sounds.Play("bell", -14, 1.5f);
                shake = Math.Max(shake, 10);
                break;
            case VolleyEventKind.ParryStart: sounds.Play("swish", -12, 1.4f); break;
            case VolleyEventKind.Parried:
                sparks.Burst(at, Vector2.Zero, 26, 620, Amber);
                sparks.Wave(at, 110, Amber with { A = 0.9f });
                sounds.Play("steel", -3);
                sounds.Play("glass", -8, 0.9f + 0.15f * v.Amount);
                shake = Math.Max(shake, 6);
                break;
            case VolleyEventKind.FireReturned: sounds.Play("cloth", -5, 1.3f); break;
            case VolleyEventKind.Windup:
                sounds.Play(v.Who switch { VolleyKind.Guard => "plate", VolleyKind.Hound => "cloth", _ => "latch" }, v.Who == VolleyKind.Guard ? -11 : -7, v.Who == VolleyKind.Hound ? 0.6f : 0.9f);
                break;
            case VolleyEventKind.Blow: sounds.Play("swish", -5, v.Who == VolleyKind.Guard ? 0.65f : 0.9f); break;
            case VolleyEventKind.Throw:
                sounds.Play("cloth", -5, 0.8f);
                sparks.Burst(at, Vector2.Zero, 10, 200, Fire, line: false);
                break;
            case VolleyEventKind.Collided:
                sparks.Burst(at, way, 24, 700, Ghost, 1.2f);
                sparks.Wave(at, 90 + 30 * v.Amount, Colors.White with { A = 0.8f });
                hud.Ink(OnScreen(at), 0.10);
                sounds.Play("thump", 0, 0.9f + 0.12f * v.Amount);
                sounds.Play(v.Who == VolleyKind.Guard ? "plate" : "cloth", -6);
                shake = Math.Max(shake, 9 + 2 * v.Amount);
                break;
            case VolleyEventKind.Wall:
                sparks.Burst(at, way, 18, 500, Steel, 1.0f);
                sounds.Play("rock", -6);
                shake = Math.Max(shake, 9);
                break;
            case VolleyEventKind.Landed:
                sparks.Burst(at, Vector2.Up, 8, 150, new Color(0.5f, 0.55f, 0.45f, 0.4f), 1.4f, 200, false, 0.5f, 6);
                sounds.Play("thump", -10, 0.8f);
                break;
            case VolleyEventKind.Burst:
                sparks.Burst(at, Vector2.Zero, 34, 520, Fire, line: false, size: 6);
                sparks.Burst(at, Vector2.Zero, 14, 760, Amber);
                sparks.Wave(at, (float)VolleyFight.BurstRadius * PerMetre, Fire);
                sounds.Play("thump", -4, 0.65f);
                shake = Math.Max(shake, 6);
                break;
            case VolleyEventKind.Evaded: sounds.Play("cloth", -10, 1.2f); break;
            case VolleyEventKind.Died:
                sparks.Burst(at, Vector2.Zero, 40, 260, Ghost, fall: -240, line: false, life: 0.9f, size: 3.5f);
                sounds.Play("glass", -9, 0.55f);
                if (!fight.Practice && fight.Wave == 3 && fight.Enemies.All(e => !e.Alive))
                {
                    finish = 0;
                    focus = OnScreen(at);
                    hud.Ink(focus, 0.7);
                    sounds.Play("bell", -4, 0.6f);
                }
                break;
            case VolleyEventKind.Hurt:
                sparks.Burst(at, Vector2.Zero, 22, 480, new Color(1.6f, 0.25f, 0.15f));
                sounds.Play("thump", 0, 0.7f);
                sounds.Play("glass", -7, 0.7f);
                shake = Math.Max(shake, 13);
                break;
            case VolleyEventKind.Vault: sounds.Play("step", -4, 0.8f); sounds.Play("cloth", -8); break;
            case VolleyEventKind.VaultLanded:
                sounds.Play("step", -3, 0.7f);
                sparks.Burst(at, Vector2.Up, 6, 120, new Color(0.5f, 0.55f, 0.45f, 0.4f), 1.4f, 200, false, 0.4f, 5);
                break;
            case VolleyEventKind.WaveStart: hud.Begin(v.Amount, fight.Enemies.Where(e => e.Alive).Select(e => e.Kind)); break;
            case VolleyEventKind.Won: sounds.Play("bell", -6, 1); break;
            case VolleyEventKind.Lost: sounds.Play("bell", -6, 0.5f); break;
        }
    }

    private Vector2 OnScreen(Vector2 at) => at - new Vector2(left, 0);

    // ------------------------------------------------------------------ picture

    private void Follow(float dt)
    {
        double sum = 0, n = 0;
        foreach (var e in fight.Enemies)
            if (e.Alive && e.State != VolleyState.Enter && Math.Abs(e.At.x - fight.Hunter.x) < 9) { sum += e.At.x; n++; }
        double middle = n > 0 ? fight.Hunter.x * 0.68 + sum / n * 0.32 : fight.Hunter.x;
        float most = (float)VolleyFight.Width * PerMetre - SideStage.Screen.X;
        float goal = Mathf.Clamp((float)middle * PerMetre - SideStage.Screen.X / 2, -40, most + 40);
        left = Mathf.Lerp(left, goal, 1 - Mathf.Exp(-3.6f * dt));
    }

    private void Show(float part, float dt, float real)
    {
        if (fight.Hold == 0) Follow(real);
        shake *= Mathf.Exp(-13 * real);
        var jolt = new Vector2(Mathf.Sin((float)steps * 2.3f), Mathf.Cos((float)steps * 3.1f)) * shake;
        stage.Look(left, jolt, real);
        zoom = Mathf.Lerp(zoom, finish < 0.9 ? 1.45f : 1, 1 - Mathf.Exp(-(finish < 0.9 ? 14 : 5) * real));
        root.Scale = Vector2.One * zoom;
        // as near to the blow as the edges of the picture allow
        root.Position = focus * (1 - zoom);

        float moving = fight.Hold > 0 ? 0 : dt;     // figures hold still with the blow
        shadows.Clear();
        sparks.NoDots();

        // the hunter
        var h = (HunterPuppet)hunter.Puppet;
        var at = Between(hunter, part);
        hunter.Facing = fight.SwingLeft > 0 ? fight.SwingSide : fight.Side;
        h.Pose(fight, new Vector2((float)fight.HunterSpeed.x, (float)fight.HunterSpeed.y), moving);
        hunter.Roll = Mathf.Lerp(hunter.Roll, fight.Lost ? -1.45f : 0, 1 - Mathf.Exp(-7 * dt));
        Place(hunter, at + new Vector2(0, 2), hunter.Roll * hunter.Facing, new Vector2(0, -20));
        hunter.Material.SetShaderParameter("flash", fight.Safe > VolleyFight.HurtSafe - 0.12 ? 1.0f : 0.0f);
        hunter.Material.SetShaderParameter("flash_colour", new Color(1.2f, 0.35f, 0.25f));
        hunter.Material.SetShaderParameter("glow", 0.06f * fight.Charge);
        hunter.Material.SetShaderParameter("warm_much", 0.6f);
        hunter.Material.SetShaderParameter("warm_from", new Vector2(hunter.Facing * 0.4f, 1));
        hunter.Group.SelfModulate = fight.Safe > 0 && !fight.Lost && (int)(fight.Safe * 14) % 2 == 0 ? new Color(1, 1, 1, 0.65f) : Colors.White;
        shadows.Add(at.X, 46, (float)fight.Hunter.y);
        var glass = h.GlobalTransform * h.LanternAt;
        var lamp = stage.World.GlobalTransform.AffineInverse() * glass + new Vector2(-6 * hunter.Facing, 14);
        lantern.Position = lanternHalo.Position = lamp;
        lantern.Energy = (0.12f + 0.24f * fight.Lives / VolleyFight.MaxLives) * (1 + 0.05f * Mathf.Sin((float)steps * 0.31f));
        lanternHalo.Modulate = lanternHalo.Modulate with { A = 0.15f + 0.4f * fight.Lives / VolleyFight.MaxLives };
        var tip = stage.World.GlobalTransform.AffineInverse() * (h.GlobalTransform * h.Tip);
        staffLight.Position = staffHalo.Position = tip;
        if (fight.ParryLeft > 0 && moving > 0)
        {
            // the staff turns in front of the hunter, and both ends draw a circle: as long as it is there, blows are stopped
            var butt = stage.World.GlobalTransform.AffineInverse() * (h.GlobalTransform * h.Butt);
            var hub = (tip + butt) / 2;
            sparks.Blade(-2, hub, tip, Amber with { A = 0.7f });
            sparks.Blade(-3, hub, butt, Amber with { A = 0.7f });
        }
        float bright = fight.Charge / (float)VolleyFight.MaxCharge;
        staffLight.Energy = bright * 0.7f;
        staffHalo.Modulate = staffHalo.Modulate with { A = 0.12f + bright * 0.85f };
        staffHalo.Scale = Vector2.One * (0.25f + 0.35f * bright);
        if (fight.Charge > 0 && moving > 0 && (int)steps % 3 == 0) sparks.Burst(tip, Vector2.Up, fight.Charge, 70, Amber, 0.9f, -120, false, 0.4f, 2.5f);

        foreach (var e in fight.Enemies)
            if (foes.TryGetValue(e.Id, out var a)) ShowFoe(e, a, part, moving, dt);
        ShowFires(part);
        ShowPath();
        ShowRain(real);
        sparks.Pass(moving);
        shadows.QueueRedraw();

        stepSound += Math.Abs((float)fight.HunterSpeed.x) * dt;
        if (stepSound > 1.35f && !fight.Vaulting && !fight.Over) { stepSound = 0; sounds.Play("step", -17); }
    }

    private void ShowFoe(VolleyEnemy e, Actor a, float part, float moving, float dt)
    {
        var p = (FoePuppet)a.Puppet;
        if (e.Alive) a.Facing = e.Facing;
        p.Pose(e, moving);
        var at = Between(a, part) + new Vector2(0, a.Lane);
        bool thrown = e.State == VolleyState.Flying || !e.Alive && e.Airborne;
        float goal = e.State == VolleyState.Down || !e.Alive ? -Mathf.Pi / 2 * (e.Kind == VolleyKind.Hound ? 0.12f : 0.94f) : 0;
        if (thrown) a.Roll = (float)e.Spin * 0.8f * a.Facing;
        else a.Roll = Mathf.LerpAngle(a.Roll, goal, 1 - Mathf.Exp(-14 * moving));
        // it turns around its middle, and lying down it comes to rest on the ground
        float half = (float)(e.Kind == VolleyKind.Hound ? 0.68 : e.Tall / 2);
        float flat = Mathf.Abs(Mathf.Sin(a.Roll)) * (e.Kind == VolleyKind.Hound ? 0.1f : half - 0.32f);
        Place(a, at + new Vector2(0, thrown ? 0 : flat * PerMetre), a.Roll * a.Facing, new Vector2(0, -half * p.PerMetre));
        if (!e.Alive) a.Gone = Mathf.Min(1, (float)e.Time / 1.1f);

        // the last part of the preparation glows, so one can see when to answer
        double ready = e.State == VolleyState.Windup ? e.Time / VolleyFight.WindupOf(e.Kind) : e.State == VolleyState.Attack ? 1 : 0;
        a.Material.SetShaderParameter("flash", (float)e.Flash * 0.85f);
        a.Material.SetShaderParameter("glow", (float)(ready * ready) * 0.55f);
        a.Material.SetShaderParameter("gone", a.Gone);
        var from = lantern.Position - at + new Vector2(0, half * PerMetre);
        a.Material.SetShaderParameter("warm_from", from.Normalized());
        a.Material.SetShaderParameter("warm_much", Mathf.Clamp(1.2f - from.Length() / 420, 0, 1));
        shadows.Add(at.X, e.Kind == VolleyKind.Hound ? 88 : 52, (float)e.At.y, 1 - a.Gone);

        if (!e.Alive) return;
        var spot = stage.World.GlobalTransform.AffineInverse() * (p.GlobalTransform * p.Bright);
        if (e.Kind == VolleyKind.Hound) { sparks.Dot(spot, 2.5f + 3.5f * (float)ready, new Color(1.0f, 1.6f, 0.6f)); sparks.Dot(spot, 7 + 13 * (float)ready, new Color(0.5f, 0.9f, 0.3f, 0.18f)); }
        if (e.Kind == VolleyKind.Bearer) { float heat = ((BearerPuppet)p).Heat; sparks.Dot(spot, 8 + 7 * heat, Fire with { A = 0.35f + 0.4f * heat }); sparks.Dot(spot, 20 + 22 * heat, Fire with { A = 0.10f + 0.10f * heat }); }
        if (e.Kind == VolleyKind.Guard && ready > 0) { sparks.Dot(spot, 5 + 9 * (float)(ready * ready), new Color(1.6f, 0.6f, 0.3f, 0.7f)); sparks.Dot(spot, 24 * (float)ready, new Color(1.2f, 0.4f, 0.2f, 0.25f)); }

        // how much is left, only once he has been hurt
        if (e.Hp < e.MaxHp && e.State != VolleyState.Enter)
        {
            var bar = at + new Vector2(-e.MaxHp * 3.5f, -(float)(e.State == VolleyState.Down ? 0.9 : e.Tall + (e.Kind == VolleyKind.Hound ? 0.35 : 0.22)) * PerMetre);
            for (int i = 0; i < e.MaxHp; i++) shadows.Mark(bar + new Vector2(i * 7, 0), i < e.Hp);
        }
    }

    private void Place(Actor a, Vector2 feet, float turn, Vector2 middle)
    {
        float size = PerMetre / a.Puppet.PerMetre;
        var scale = new Vector2(size * a.Facing, size);
        var pivot = middle * scale;
        a.Puppet.Transform = Transform2D.Identity;
        a.Puppet.Scale = scale;
        a.Puppet.Rotation = 0;
        // the group turns around the middle of the body
        a.Group.Position = feet + pivot;
        a.Group.Rotation = turn;
        a.Puppet.Position = -pivot;
    }

    private static Vector2 Between(Actor a, float part) => Spot(a.Before + (a.Now - a.Before) * part);

    private void ShowFires(float part)
    {
        fireLight.Energy = 0;
        foreach (var f in fight.Fires)
        {
            var at = Spot(f.At + f.Speed * VolleyFight.Dt * part);
            sparks.Dot(at, 11, f.Returned ? Amber : Fire);
            sparks.Dot(at, 6, new Color(1.0f, 0.93f, 0.62f));
            sparks.Dot(at, 26, Fire with { A = 0.22f });
            fireLight.Position = at;
            fireLight.Energy = 1.1f;
        }
    }

    /// <summary>With a lit staff and somebody in reach: small lights where he would fly.</summary>
    private void ShowPath()
    {
        if (fight.Charge == 0 || fight.Over) return;
        VolleyEnemy? near = null;
        foreach (var e in fight.Enemies)
        {
            double d = (e.At.x - fight.Hunter.x) * fight.Side;
            if (e.Alive && e.State != VolleyState.Enter && d is > -0.2 and < 2.4 && (near is null || d < (near.At.x - fight.Hunter.x) * fight.Side)) near = e;
        }
        if (near is null) return;
        var at = near.Middle;
        var v = fight.LaunchWay(near) * VolleyFight.LaunchSpeed * (near.Kind == VolleyKind.Guard ? 0.78 : 1);
        for (int i = 1; i <= 40; i++)
        {
            at += v * VolleyFight.Dt;
            v.y -= VolleyFight.Gravity * VolleyFight.Dt;
            if (at.y < 0.2) break;
            if (i % 4 == 0) sparks.Dot(Spot(at), 3.2f - i * 0.04f, Amber with { A = 0.75f - i * 0.013f });
        }
    }

    private readonly Random drops = new(8);

    private void ShowRain(float real)
    {
        float chance = real * 90;
        while (chance > 0 && drops.NextDouble() < chance)
        {
            chance--;
            sparks.Burst(new Vector2(left + (float)drops.NextDouble() * 1400, -10), new Vector2(-0.16f, 1), 1, 1500, new Color(0.62f, 0.75f, 0.62f, 0.22f), 0.01f, 700, true, 0.5f, 1.3f);
        }
    }

    // ------------------------------------------------------------------ pictures for looking at

    private async void TakeShot()
    {
        if (shot is null || shotsAt.Count == 0 || frame < shotsAt.Peek()) return;
        shotsAt.Dequeue();
        bool last = shotsAt.Count == 0;
        SetProcess(false);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string path = last && shotCount == 0 ? shot : shot.Replace(".png", $"-{shotCount:00}.png");
        shotCount++;
        GetViewport().GetTexture().GetImage().SavePng(path);
        SetProcess(true);
        if (last) GetTree().Quit();
    }

    /// <summary>Soft shadows on the stones, and the small marks above whoever has been hurt.</summary>
    private sealed partial class Shadows : Node2D
    {
        private readonly List<(float X, float Wide, float Up, float Much)> spots = new();
        private readonly List<(Vector2 At, bool Lit)> marks = new();

        public void Clear() { spots.Clear(); marks.Clear(); }
        public void Add(float x, float wide, float up, float much = 1) => spots.Add((x, wide, up, much));
        public void Mark(Vector2 at, bool lit) => marks.Add((at, lit));

        public override void _Draw()
        {
            foreach (var (x, wide, up, much) in spots)
                for (int i = 0; i < 4; i++)
                {
                    float w = wide * (1 - i * 0.2f) * (1 + up * 0.15f);
                    DrawSetTransform(new Vector2(x, SideStage.Ground + 4), 0, new Vector2(1, 0.17f));
                    DrawCircle(Vector2.Zero, w, new Color(0.01f, 0.02f, 0.02f, 0.17f * much / (1 + up * 0.8f)));
                }
            DrawSetTransform(Vector2.Zero);
            foreach (var (at, lit) in marks)
            {
                DrawRect(new Rect2(at - new Vector2(1, 1), new Vector2(7, 6)), new Color(0, 0, 0, 0.7f));
                DrawRect(new Rect2(at, new Vector2(5, 4)), lit ? new Color(0.72f, 0.95f, 0.52f) : new Color(0.22f, 0.25f, 0.22f));
            }
        }
    }
}
