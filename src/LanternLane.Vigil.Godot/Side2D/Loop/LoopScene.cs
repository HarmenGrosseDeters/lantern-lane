using g3;
using Godot;
using LanternLane.Vigil.Core.Clash;
using LanternLane.Vigil.Core.Loop;
using LanternLane.Vigil.Godot.Side2D.Clash;

namespace LanternLane.Vigil.Godot.Side2D.Loop;

/// <summary>
/// Playable 3-room Soulslite vertical slice (docs/vigil/loop-trial.md):
/// Porch -> Dining Hall (Bearer & Hound) -> Boiler Cellar (Armoured Guard boss + shortcut gate).
/// CLI: --loop --seed=n --room=porch|dining|cellar --shot=file.png --at=frame --smoke=file.txt
/// </summary>
public sealed partial class LoopScene : Node2D
{
    private const float PerMetre = SideStage.PerMetre, Floor = SideStage.Ground + 12;
    private static readonly Color Lamplight = new(1.0f, 0.66f, 0.32f), Night = new(0.50f, 0.50f, 0.64f);

    private Node2D root = null!;
    private LoopStage stage = null!;
    private CanvasGroup hunterGroup = null!, guardGroup = null!;
    private HunterFigure hunterFig = null!;
    private GuardFigure guardFig = null!;
    private ShaderMaterial hunterMat = null!, guardMat = null!;
    private readonly List<(CanvasGroup Group, LoopFoePuppet Puppet, ShaderMaterial Mat, LoopEnemy Foe)> foes = new();
    private SideSparks sparks = null!;
    private SideSounds sounds = null!;
    private CellarSounds cellar = null!;
    private CellarProps props = null!;
    private PointLight2D lamp = null!;
    private Sprite2D lampHalo = null!;
    private LoopHud hud = null!;

    private LoopWorld world = null!;
    private LoopBot? bot;
    private uint seed = 1;
    private LoopRoomId startRoom = LoopRoomId.Porch;
    private WeaponKind startWeapon = WeaponKind.Sabre;
    private bool paused, strike, block, dodge, heal, interact, switchWeapon;
    private float behind, camera = 6, clock, turnHunter = 1, turnGuard = -1, lampPower = 1;
    private Vector2 shake;
    private readonly RandomNumberGenerator dice = new() { Seed = 9 };

    private string? shot;
    private readonly Queue<int> shotsAt = new();
    private int frame, shotCount;

    public override void _Ready()
    {
        string? smoke = null;
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a.StartsWith("--weapon=") && a[9..].Equals("halberd", StringComparison.OrdinalIgnoreCase)) startWeapon = WeaponKind.Halberd;
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) foreach (string n in a[5..].Split(',')) shotsAt.Enqueue(int.Parse(n));
            if (a.StartsWith("--smoke=")) smoke = a[8..];
            if (a.StartsWith("--room="))
                startRoom = a[7..].ToLowerInvariant() switch
                {
                    "dining" or "dininghall" => LoopRoomId.DiningHall,
                    "cellar" => LoopRoomId.Cellar,
                    _ => LoopRoomId.Porch
                };
        }
        if (smoke is not null) bot = new LoopBot(seed);
        if (shot is not null && shotsAt.Count == 0) shotsAt.Enqueue(45);

        AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Canvas, GlowEnabled = true,
                GlowIntensity = 0.42f, GlowStrength = 1.0f, GlowHdrThreshold = 0.92f,
                GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive, TonemapMode = global::Godot.Environment.ToneMapper.Linear
            }
        });
        AddChild(stage = new LoopStage());
        AddChild(root = new Node2D());
        root.AddChild(new CanvasModulate { Color = Night });
        root.AddChild(props = new CellarProps(Floor, PerMetre));

        (guardGroup, guardFig, guardMat) = MakeFig(new GuardFigure(), 0.72f);
        (hunterGroup, hunterFig, hunterMat) = MakeFig(new HunterFigure(), 0.34f);

        lampHalo = new Sprite2D
        {
            Texture = new GradientTexture2D
            {
                Width = 256, Height = 256, Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
                Gradient = new Gradient { Offsets = [0, 0.25f, 0.6f, 1], Colors = [new(1, 1, 1, 1), new(1, 1, 1, 0.45f), new(1, 1, 1, 0.1f), new(1, 1, 1, 0)] }
            },
            Scale = Vector2.One * 0.85f, Modulate = Lamplight with { A = 0.45f }, ZIndex = 9,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
        };
        root.AddChild(lampHalo);
        lamp = new PointLight2D { Texture = lampHalo.Texture, Color = Lamplight, Energy = 1.05f, TextureScale = 4.6f };
        root.AddChild(lamp);

        root.AddChild(sparks = new SideSparks());
        AddChild(cellar = new CellarSounds());
        AddChild(sounds = new SideSounds { Bus = CellarSounds.Bus });
        var layer = new CanvasLayer { Layer = 5 };
        AddChild(layer);
        layer.AddChild(hud = new LoopHud());

        Restart();
        if (smoke is not null) SmokeTest(smoke);
    }

    private (CanvasGroup, T, ShaderMaterial) MakeFig<T>(T fig, float steel) where T : ClashFigure
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/figure.gdshader") };
        m.SetShaderParameter("cold", new Color(0.32f, 0.35f, 0.52f));
        m.SetShaderParameter("warm", new Color(0.92f, 0.56f, 0.26f));
        m.SetShaderParameter("steel", steel);
        var g = new CanvasGroup { Material = m, FitMargin = 60, ClearMargin = 60, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
        root.AddChild(g);
        g.AddChild(fig);
        return (g, fig, m);
    }

    private void BuildFoes()
    {
        foreach (var f in foes) f.Group.QueueFree();
        foes.Clear();
        foreach (var foe in world.DiningFoes)
        {
            var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/figure.gdshader") };
            m.SetShaderParameter("cold", new Color(0.40f, 0.52f, 0.78f));
            m.SetShaderParameter("warm", new Color(0.96f, 0.58f, 0.24f));
            m.SetShaderParameter("steel", 0.25f);
            LoopFoePuppet puppet = foe.Kind == LoopEnemyKind.Bearer ? new LoopBearerPuppet() : new LoopHoundPuppet();
            var g = new CanvasGroup { Material = m, FitMargin = 80, ClearMargin = 80, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
            root.AddChild(g);
            g.AddChild(puppet);
            foes.Add((g, puppet, m, foe));
        }
    }

    private void Restart()
    {
        world = new LoopWorld(seed, startRoom, startWeapon);
        hunterFig.SetWeapon(world.Weapon);
        hud.World = world;
        BuildFoes();
        sparks.Clear();
        camera = (float)world.Hunter.X;
        turnHunter = world.Hunter.Side;
        turnGuard = -1;
        lampPower = 1;
        hud.ShowTitle(RoomTitle(world.Room));
        Show(0);
        for (int i = 0; i < 20; i++) { hunterFig.Swing(0); guardFig.Swing(0); }
    }

    private static string RoomTitle(LoopRoomId r) => r switch
    {
        LoopRoomId.Porch => "Der Vorhof",
        LoopRoomId.DiningHall => "Der Speisesaal",
        _ => "Der Heizkeller"
    };

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } b && !paused)
        {
            if (b.ButtonIndex == MouseButton.Left) strike = true;
            if (b.ButtonIndex == MouseButton.Right) block = true;
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        switch (k.PhysicalKeycode)
        {
            case Key.Space when !paused: dodge = true; break;
            case Key.E when !paused: heal = true; interact = true; break;
            case Key.Q or Key.Tab when !paused: switchWeapon = true; break;
            case Key.Escape: hud.Paused = paused = !paused; cellar.Paused = paused; hud.QueueRedraw(); break;
            case Key.X when paused: GetTree().Quit(); break;
            case Key.R: paused = false; hud.Paused = false; seed++; Restart(); break;
            case Key.F11:
                DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                break;
        }
    }

    private LoopKeys ReadKeys()
    {
        if (bot is not null) return bot.Next(world);
        static bool Down(Key k) => Input.IsPhysicalKeyPressed(k);
        var keys = new LoopKeys((Down(Key.D) || Down(Key.Right) ? 1 : 0) - (Down(Key.A) || Down(Key.Left) ? 1 : 0),
            strike || Input.IsMouseButtonPressed(MouseButton.Left), block || Input.IsMouseButtonPressed(MouseButton.Right), dodge, heal, interact, switchWeapon);
        strike = block = dodge = heal = interact = switchWeapon = false;
        return keys;
    }

    public override void _Process(double real)
    {
        if (paused) return;
        if (shot is null) { Pass((float)Math.Min(real, 0.1)); return; }
        while (shotsAt.Count > 0 && ++frame < shotsAt.Peek() - 4) Pass(1 / 60f);
        Pass(1 / 60f);
        TakeShot();
    }

    private void Pass(float dt)
    {
        clock += dt;
        behind = Mathf.Min(behind + dt * 60, 6);
        while (behind >= 1)
        {
            behind--;
            world.Pass(ReadKeys());
            foreach (var e in world.Events) ReactLoop(e);
            foreach (var e in world.BossEvents) ReactBoss(e);
            if (!world.Frozen)
            {
                hunterFig.Swing((float)((world.Hunter.X - world.Hunter.BeforeX) * 60 * world.Hunter.Side));
                if (world.BossFight is { } bf) guardFig.Swing((float)((bf.Guard.X - bf.Guard.BeforeX) * 60 * bf.Guard.Side));
            }
        }
        Show(dt);
        hud.Pass(dt);
    }

    private Vector2 Pos(Vector2d p) => new((float)p.x * PerMetre, Floor - (float)p.y * PerMetre);

    private void ReactLoop(in LoopEvent e)
    {
        var at = Pos(e.At);
        switch (e.What)
        {
            case LoopHappened.RoomChanged:
                hud.ShowTitle(RoomTitle(world.Room));
                camera = (float)world.Hunter.X;
                sparks.Clear();
                if (world.BossFight is { } bf) props.UpdateProps(bf.Props);
                break;
            case LoopHappened.BrazierLit:
                sounds.Play("glass", -6, 0.8f);
                sparks.Burst(stage.BrazierPos, new Vector2(0, -1), 22, 200, new Color(1, 0.72f, 0.30f), 0.9f, -140, false, 0.9f, 3.2f);
                hud.ShowNote("Feuer entzündet", new Color(1.0f, 0.84f, 0.56f));
                break;
            case LoopHappened.BrazierRested:
                sounds.Play("glass", -5, 0.95f);
                lampPower = 2.0f;
                sparks.Wave(stage.BrazierPos, 110, new Color(1.0f, 0.78f, 0.38f, 0.8f), 0.4f);
                hud.ShowNote("Laterne aufgefüllt", new Color(1.0f, 0.86f, 0.62f));
                break;
            case LoopHappened.ShortcutLocked:
                sounds.Play("latch", -6, 0.7f);
                hud.ShowNote("Von der anderen Seite verriegelt.", new Color(0.86f, 0.84f, 0.80f));
                break;
            case LoopHappened.ShortcutUnlocked:
                sounds.Play("door", -2, 0.78f);
                sounds.Play("latch", -4, 0.62f);
                hud.ShowNote("Abkürzung zum Vorhof geöffnet.", new Color(1.0f, 0.86f, 0.58f));
                break;
            case LoopHappened.WeaponSwitched:
                hunterFig.SetWeapon(world.Weapon);
                sounds.Play("latch", -5, 1.15f);
                sounds.Play("steel", -11, world.Weapon == WeaponKind.Halberd ? 0.88f : 1.32f);
                sparks.Wave(at, 44, new Color(1.0f, 0.84f, 0.46f, 0.65f), 0.18f);
                break;
            case LoopHappened.EnemyHit:
            {
                bool halberd = world.Weapon == WeaponKind.Halberd;
                sounds.Play("clank", -5, halberd ? 0.86f : 1.08f);
                sounds.Play("thump", -6, halberd ? 0.88f : 1.0f);
                sparks.Burst(at, new Vector2(world.Hunter.Side, -0.35f), 14, 420, halberd ? new Color(1.0f, 0.82f, 0.44f) : new Color(0.95f, 0.86f, 0.72f), 0.8f);
                shake = new Vector2(5, 3);
                break;
            }
            case LoopHappened.EnemyParried or LoopHappened.HunterParried:
                if (e.What == LoopHappened.HunterParried)
                {
                    sounds.Play("steel", 0, 1.24f);
                    cellar.Play("ring", -8, 1.05f);
                    sparks.Burst(at, new Vector2(world.Hunter.Side, -0.7f), 28, 680, new Color(1, 0.86f, 0.50f), 1.3f);
                    sparks.Wave(at, 72, new Color(1, 0.90f, 0.62f, 0.9f), 0.24f);
                    shake = new Vector2(8, 5);
                }
                break;
            case LoopHappened.EnemyDied:
                sounds.Play("thump", -2, 0.78f);
                sparks.Burst(at, new Vector2(0, -1), 18, 220, new Color(0.88f, 0.74f, 0.52f, 0.8f), 1.2f, 200, false, 0.7f, 4.5f);
                break;
            case LoopHappened.HunterHurt:
                sounds.Play("thump", 0, 0.82f);
                sparks.Burst(at, new Vector2(-world.Hunter.Side, -0.3f), 18, 420, Lamplight, 0.9f);
                lampPower = 0.4f;
                shake = new Vector2(8, 5);
                break;
            case LoopHappened.HunterSwing: sounds.Play("swish", -8, (e.Much >= 2 ? 0.78f : 1.08f) * (world.Weapon == WeaponKind.Halberd ? 0.80f : 1.0f)); break;
            case LoopHappened.HunterDodged: sounds.Play("cloth", -6, 1.15f); break;
            case LoopHappened.HunterHealed:
                sounds.Play("glass", -6, 0.75f);
                lampPower = 2.1f;
                break;
            case LoopHappened.Respawned:
                hunterFig.SetWeapon(world.Weapon);
                camera = (float)world.Hunter.X;
                lampPower = 1.6f;
                hud.ShowTitle("Der Vorhof");
                break;
        }
    }

    private void ReactBoss(in ClashEvent e)
    {
        var at = Pos(e.At);
        float way = world.Hunter.Side;
        bool halberd = world.Weapon == WeaponKind.Halberd;
        switch (e.What)
        {
            case ClashHappened.WeaponSwitched:
                hunterFig.SetWeapon(world.Weapon);
                sounds.Play("latch", -5, 1.15f);
                sounds.Play("steel", -11, halberd ? 0.88f : 1.32f);
                sparks.Wave(at, 44, new Color(1.0f, 0.84f, 0.46f, 0.65f), 0.18f);
                break;
            case ClashHappened.FlameStolen:
                lampPower = Mathf.Min(lampPower, 0.42f);
                sparks.Burst(at, new Vector2(way, -0.4f), 16, 260, new Color(1.0f, 0.62f, 0.18f), 0.7f, -40, false, 0.55f, 3.0f);
                break;
            case ClashHappened.FlameReclaimed:
                lampPower = Mathf.Max(lampPower, 1.65f);
                sounds.Play("glass", -6, 1.22f);
                sounds.Play("bell", -16, 1.65f);
                sparks.Burst(at, (hunterGroup.Position + hunterFig.Glass * hunterFig.Scale - at).Normalized(), 16, 420, new Color(1.0f, 0.76f, 0.30f), 0.45f, -60, false, 0.42f, 3.0f);
                break;
            case ClashHappened.Swing or ClashHappened.Riposte: sounds.Play("swish", -8, 1.15f * (halberd ? 0.80f : 1.0f)); break;
            case ClashHappened.Hit or ClashHappened.HeavyHit:
                sounds.Play(e.What == ClashHappened.HeavyHit ? "plate" : "clank", -3, 0.95f * (halberd ? 0.84f : 1.0f));
                sparks.Burst(at, new Vector2(way, -0.3f), e.What == ClashHappened.HeavyHit ? 24 : 12, 520, halberd ? new Color(1.0f, 0.82f, 0.44f) : new Color(0.75f, 0.88f, 1.0f));
                shake = new Vector2(e.What == ClashHappened.HeavyHit ? 8 : 3, 4);
                break;
            case ClashHappened.Parried or ClashHappened.Deflected:
                sounds.Play("steel", 0, 1.24f);
                cellar.Play("ring", -8, 1.05f);
                sparks.Burst(at, new Vector2(way, -0.7f), 32, 740, new Color(1, 0.86f, 0.50f), 1.3f);
                sparks.Wave(at, 84, new Color(1, 0.90f, 0.62f, 0.9f), 0.25f);
                shake = new Vector2(9, 5);
                break;
            case ClashHappened.Hurt or ClashHappened.Rammed:
                sounds.Play("thump", 0, 0.78f);
                lampPower = 0.38f;
                shake = new Vector2(10, 6);
                break;
            case ClashHappened.PropShattered:
                if (world.BossFight is { } bf) props.UpdateProps(bf.Props);
                cellar.Play("wood", -4);
                break;
            case ClashHappened.Slammed:
                cellar.Play(e.Much < 0 ? "boiler" : "boom", -2);
                shake = new Vector2(12, 7);
                break;
            case ClashHappened.Won:
                sounds.Play("bell", -2, 0.58f);
                break;
        }
    }

    private void Show(float dt)
    {
        var h = world.Hunter;
        float z = world.Room == LoopRoomId.Cellar ? 1.50f : 1.38f;
        float goal = (float)h.X + (world.Room == LoopRoomId.Cellar && world.BossFight is { } bf && !world.BossDefeated ? ((float)bf.Guard.X - (float)h.X) * 0.4f : 0);
        camera = Mathf.Lerp(camera, goal, 1 - Mathf.Exp(-6 * dt));
        float half = SideStage.Screen.X / 2 / z / PerMetre;
        float minX = world.Room == LoopRoomId.DiningHall ? half - 0.35f : world.Room == LoopRoomId.Porch ? half - 0.55f : half - 0.42f;
        float maxX = world.Room == LoopRoomId.DiningHall ? 17.50f - half : world.Room == LoopRoomId.Porch ? 15.0f - half : 16.55f - half;
        float clamped = Mathf.Clamp(camera, minX, Math.Max(minX, maxX));
        shake *= Mathf.Exp(-12 * dt);
        var wobble = new Vector2(dice.RandfRange(-1, 1) * shake.X, dice.RandfRange(-1, 1) * shake.Y);
        root.Scale = Vector2.One * z;
        root.Position = new Vector2(SideStage.Screen.X / 2 - clamped * PerMetre * z, 604 - Floor * z) + wobble;

        stage.UpdateRoom(world, clamped, dt, root.Position, z);
        props.Visible = world.Room == LoopRoomId.Cellar;

        turnHunter = Mathf.MoveToward(turnHunter, h.Side, dt * 28);
        float kh = PerMetre / hunterFig.PerMetre;
        hunterFig.SetWeapon(world.Weapon);
        hunterFig.Show(h, 1);
        hunterFig.Scale = new Vector2(kh * (Mathf.Abs(turnHunter) < 0.62f ? 0.62f * h.Side : turnHunter), kh);
        hunterGroup.Position = new Vector2((float)h.X * PerMetre, Floor - (float)world.FloorHeight(h.X) * PerMetre);

        var glass = hunterGroup.Position + hunterFig.Glass * hunterFig.Scale;
        lampPower = Mathf.Lerp(lampPower, world.Dead ? 0 : (float)world.LanternGlow, 1 - Mathf.Exp(-4 * dt));
        float flicker = 1 + 0.04f * Mathf.Sin(clock * 9) + 0.03f * Mathf.Sin(clock * 23);
        lamp.Position = lampHalo.Position = glass;
        lamp.Energy = 1.0f * lampPower * flicker;
        lampHalo.Modulate = Lamplight with { A = 0.45f * lampPower * flicker };

        hunterMat.SetShaderParameter("lamp_at", root.Position + glass * z);
        hunterMat.SetShaderParameter("fire_at", root.Position + stage.BrazierPos * z);
        hunterMat.SetShaderParameter("lamp_much", lampPower * flicker);
        hunterMat.SetShaderParameter("relief", world.Room == LoopRoomId.Cellar ? 1.0f : 0.45f);
        hunterMat.SetShaderParameter("near", z);

        bool showBoss = world.Room == LoopRoomId.Cellar && world.BossFight is not null;
        guardGroup.Visible = showBoss;
        if (showBoss)
        {
            var g = world.BossFight!.Guard;
            turnGuard = Mathf.MoveToward(turnGuard, g.Side, dt * 28);
            float kg = PerMetre / guardFig.PerMetre;
            guardFig.Show(g, 1);
            guardFig.Scale = new Vector2(kg * (Mathf.Abs(turnGuard) < 0.62f ? 0.62f * g.Side : turnGuard), kg);
            guardGroup.Position = new Vector2((float)g.X * PerMetre, Floor);
            guardMat.SetShaderParameter("lamp_at", root.Position + glass * z);
            guardMat.SetShaderParameter("fire_at", root.Position + new Vector2(1410, 440) * z);
            guardMat.SetShaderParameter("lamp_much", lampPower * flicker);
            guardMat.SetShaderParameter("relief", 1.0f);
            guardMat.SetShaderParameter("near", z);
            if (!stage.Deep.Visible) stage.Deep.Visible = true;
            stage.Deep.Look(clamped, z, wobble, glass, lampPower * flicker, 1, Vector2.Zero, 0);
        }

        sparks.NoDots();
        if (lampPower > 0.05f)
        {
            sparks.Dot(glass, 7, new Color(1, 0.72f, 0.30f, 0.55f * lampPower));
            sparks.Dot(glass, 4, new Color(1, 0.95f, 0.75f, lampPower));
        }

        if (world.RallyPool > 0.1)
        {
            float pulse = 0.75f + 0.25f * Mathf.Sin(clock * 14f);
            float fade = Mathf.Clamp((float)(world.RallyTimer / ClashFight.RallyDuration), 0.2f, 1.0f);
            Vector2? emberAt = null;
            if (showBoss) emberAt = guardGroup.Position + new Vector2(turnGuard * 10, -118);
            else if (world.Room == LoopRoomId.DiningHall)
            {
                var nearest = world.DiningFoes.Where(f => f.Alive).OrderBy(f => Math.Abs(f.X - h.X)).FirstOrDefault();
                if (nearest is not null) emberAt = new Vector2((float)nearest.X * PerMetre, Floor - (float)world.FloorHeight(nearest.X) * PerMetre - 108);
            }
            if (emberAt is { } eAt)
            {
                sparks.Dot(eAt, 13 * pulse * fade + 6, new Color(1.0f, 0.58f, 0.16f, 0.65f * fade));
                sparks.Dot(eAt, 5.2f * pulse, new Color(1.0f, 0.92f, 0.62f, 0.95f * fade));
            }
        }

        foreach (var (g, puppet, m, foe) in foes)
        {
            g.Visible = world.Room == LoopRoomId.DiningHall && (foe.Alive || foe.Time < 0.8);
            if (!g.Visible) continue;
            puppet.Pose(foe, dt);
            float kf = PerMetre / puppet.PerMetre;
            puppet.Scale = new Vector2(kf * foe.Side, kf);
            g.Position = new Vector2((float)foe.X * PerMetre, Floor - (float)world.FloorHeight(foe.X) * PerMetre);
            m.SetShaderParameter("lamp_at", root.Position + glass * z);
            m.SetShaderParameter("fire_at", root.Position + (g.Position + puppet.Bright * puppet.Scale) * z);
            m.SetShaderParameter("relief", 0.5f);
            m.SetShaderParameter("near", z);
            if (puppet is LoopBearerPuppet b && foe.Alive)
            {
                var censer = g.Position + b.CenserPos * puppet.Scale;
                sparks.Dot(censer, 7 + 8 * b.Heat, new Color(1.0f, 0.54f, 0.16f, 0.48f + 0.32f * b.Heat));
                sparks.Dot(censer, 3.5f, new Color(1.0f, 0.92f, 0.62f, 0.85f));
            }
        }
        sparks.Pass(dt);
    }

    private void SmokeTest(string path)
    {
        SetProcess(false);
        bool cleared = false;
        for (uint s = 1; s <= 5 && !cleared; s++)
        {
            seed = s;
            bot = new LoopBot(s);
            Restart();
            for (int i = 0; i < 60 * 180; i++)
            {
                world.Pass(bot.Next(world));
                if (world.ShortcutUsed && world.Room == LoopRoomId.Porch) { cleared = true; break; }
            }
        }
        int deadFoes = world.DiningFoes.Count(f => !f.Alive);
        string line = $"SMOKE_{(cleared ? "OK" : "FAIL")} loop rooms=3 foes={deadFoes} boss={world.BossDefeated} shortcut={world.ShortcutUnlocked}";
        GD.Print(line);
        System.IO.File.WriteAllText(path, line + "\n");
        GetTree().Quit(cleared ? 0 : 1);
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
