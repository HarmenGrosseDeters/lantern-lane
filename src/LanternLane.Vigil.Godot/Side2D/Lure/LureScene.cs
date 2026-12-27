using System.Globalization;
using g3;
using Godot;
using LanternLane.Vigil.Core.Lure;

namespace LanternLane.Vigil.Godot.Side2D.Lure;

/// <summary>
/// The dining room and the first step of the Küster's fight (docs/vigil/lure-trial.md). LureGame decides everything, this only shows it.
/// Arguments: --place=1|2 --seed=n --demo[=habit] --shot=file.png --at=step[,step...] --smoke=file.txt
/// </summary>
public sealed partial class LureScene : Node2D
{
    private const float PerMetre = SideStage.PerMetre;
    private static readonly Color Amber = new(1.0f, 0.74f, 0.30f), Smoke = new(0.60f, 0.62f, 0.78f), Steel = new(0.9f, 0.95f, 1.0f), Cold = new(0.55f, 0.72f, 1.0f);

    private sealed class Actor
    {
        public required CanvasGroup Group;
        public required Puppet Puppet;
        public required ShaderMaterial Material;
        public Color Lit = Colors.White;
        public int Facing = 1;
        public float Roll;
    }

    private LureGame game = null!;
    private LureBot? bot;
    private LureHabit? habit;
    private bool demo, paused, seeded;
    private uint seed = 1;
    private LurePlace place = LurePlace.DiningRoom;

    private Node2D root = null!;
    private LureStage? stage;
    private SideSparks sparks = null!;
    private SideSounds sounds = null!;
    private LureHud hud = null!;
    private Actor hunter = null!, keeper = null!, stood = null!;
    private double hunterBefore, keeperBefore, behind, tick, whisper;
    private float left, shake, stepSound, keeperStep, solid = 1, hurt, struck, seenGlow;
    private bool tapStrike, tapStep, tapShutter, tapUse, turning;

    private string? shot;
    private readonly Queue<int> shotsAt = new();
    private int shotCount, frame;

    public override void _Ready()
    {
        string? smoke = null;
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--place=")) place = a[8..] == "2" ? LurePlace.Cellar : LurePlace.DiningRoom;
            if (a.StartsWith("--seed=")) (seed, seeded) = (uint.Parse(a[7..]), true);
            if (a.StartsWith("--demo")) demo = true;
            if (a.StartsWith("--demo=")) habit = Enum.Parse<LureHabit>(a[7..], true);
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) foreach (string n in a[5..].Split(',')) shotsAt.Enqueue(int.Parse(n));
            if (a.StartsWith("--smoke=")) smoke = a[8..];
        }
        if (shot is not null && shotsAt.Count == 0) shotsAt.Enqueue(120);
        if (smoke is not null) { SmokeTest(smoke); return; }

        AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Canvas, GlowEnabled = true, GlowIntensity = 0.4f, GlowStrength = 1.0f, GlowBloom = 0.0f, GlowHdrThreshold = 0.9f,
                GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive, TonemapMode = global::Godot.Environment.ToneMapper.Linear
            }
        });
        AddChild(root = new Node2D());
        var above = new CanvasLayer { Layer = 5 };
        AddChild(above);
        above.AddChild(hud = new LureHud());
        AddChild(sounds = new SideSounds());
        Start(place);
    }

    /// <summary>Without a window: a practice player goes through both rooms, and the result is written down.</summary>
    private void SmokeTest(string path)
    {
        SetProcess(false);
        var said = new List<string>();
        bool good = true;
        foreach (var (where, how) in new[] { (LurePlace.DiningRoom, LureHabit.Screen), (LurePlace.Cellar, LureHabit.Bell) })
        {
            var g = new LureGame(seed, where);
            var b = new LureBot(how, seed);
            while (!g.Over && g.Clock < 240) g.Step(b.Next(g));
            good &= g.Over;
            said.Add(string.Create(CultureInfo.InvariantCulture, $"{where} won={g.Won} time={g.Clock:F1}"));
        }
        string line = $"SMOKE_{(good ? "OK" : "FAIL")} lure " + string.Join(", ", said);
        GD.Print(line);
        System.IO.File.WriteAllText(path, line + "\n");
        GetTree().Quit(good ? 0 : 1);
    }

    private void Start(LurePlace where)
    {
        place = where;
        if (!seeded) seed = (uint)Time.GetTicksUsec() % 1000003 + 1;
        game = new LureGame(seed, place);
        bot = demo ? new LureBot(habit ?? (place == LurePlace.DiningRoom ? LureHabit.Screen : LureHabit.Bell), seed) : null;
        if (stage is not null) { root.RemoveChild(stage); stage.QueueFree(); }
        root.AddChild(stage = new LureStage(game));
        stood = MakeActor(new LanternPuppet());
        keeper = MakeActor(new KeeperPuppet());
        hunter = MakeActor(new WatchPuppet());
        stage.AddChild(sparks = new SideSparks());
        hud.Game = game;
        (hunterBefore, keeperBefore) = (game.Hunter, game.Keeper);
        (behind, paused, hud.Paused, turning, shake, hurt, struck) = (0, false, false, false, 0, 0, 0);
        solid = 1;
        left = Aim();
        if (place == LurePlace.DiningRoom) hud.Say("Hier geht eine Lampe nach der anderen aus.", "Die Tür rechts öffnet sich nur, solange ihre Lampe lange genug brennt.", 6.5);
        else hud.Say("Der Küster.", "Vorn ist er aus Eisen. Und die Toten hier gehorchen der Glocke.", 6);
        Show(0, 0);
    }

    private Actor MakeActor(Puppet p)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/figure.gdshader") };
        m.SetShaderParameter("cold", new Color(0.62f, 0.70f, 0.88f));
        var g = new CanvasGroup { Material = m, FitMargin = 24, ClearMargin = 24, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
        stage!.Figures.AddChild(g);
        g.AddChild(p);
        return new Actor { Group = g, Puppet = p, Material = m };
    }

    // ------------------------------------------------------------------ keys

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } b)
        {
            if (hud.Cutting) { hud.Skip(); return; }
            if (b.ButtonIndex == MouseButton.Left) tapStrike = true;
            if (b.ButtonIndex == MouseButton.Right) tapShutter = true;
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (hud.Cutting) { hud.Skip(); return; }
        switch (k.PhysicalKeycode)
        {
            case Key.Space: tapStep = true; break;
            case Key.E: tapUse = true; break;
            case Key.Q: tapShutter = true; break;
            case Key.Escape: hud.Paused = paused = !paused; break;
            case Key.X when paused: GetTree().Quit(); break;
            case Key.R: Start(place); break;
            case Key.Key1: Start(LurePlace.DiningRoom); break;
            case Key.Key2: Start(LurePlace.Cellar); break;
            case Key.F11:
                DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                break;
        }
    }

    private LureInput Keys()
    {
        if (bot is not null) return bot.Next(game);
        double walk = (Pressed(Key.D) || Pressed(Key.Right) ? 1 : 0) - (Pressed(Key.A) || Pressed(Key.Left) ? 1 : 0);
        var keys = new LureInput(walk, tapStrike, tapStep, tapShutter, tapUse);
        tapStrike = tapStep = tapShutter = tapUse = false;
        return keys;
        static bool Pressed(Key k) => Input.IsPhysicalKeyPressed(k);
    }

    // ------------------------------------------------------------------ time

    public override void _Process(double real)
    {
        if (paused) { hud.QueueRedraw(); return; }
        if (shot is null) { Pass((float)Math.Min(real, 0.1)); return; }
        while (shotsAt.Count > 0 && ++frame < shotsAt.Peek() - 2 && !hud.Cutting && !turning) Pass(1 / 60f);
        Pass(1 / 60f);
        TakeShot();
    }

    private void Pass(float dt)
    {
        behind = Math.Min(behind + dt * 60, 6);
        if (hud.Cutting || turning) behind = 0;
        while (behind >= 1)
        {
            behind--;
            (hunterBefore, keeperBefore) = (game.Hunter, game.Keeper);
            game.Step(Keys());
            foreach (var v in game.Events) Tell(v);
            if (turning) { behind = 0; break; }
        }
        Show((float)behind, dt);
        hud.Pass(dt);
    }

    /// <summary>The page turns: the old room becomes its first picture, the new one its last.</summary>
    private async void Turn()
    {
        turning = true;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var picture = ImageTexture.CreateFromImage(GetViewport().GetTexture().GetImage());
        Start(LurePlace.Cellar);
        turning = false;
        hud.Turn(picture);
        sounds.Play("door", -4, 0.8f);
        Show(0, 0);
    }

    private static Vector2 Spot(Vector2d p) => SideStage.At(p.x, p.y);

    // ------------------------------------------------------------------ what happens, seen and heard

    private void Tell(in LureEvent v)
    {
        var at = Spot(v.At);
        switch (v.Kind)
        {
            case LureEventKind.Swing: sounds.Play("swish", -8, 0.9f); break;
            case LureEventKind.Struck:
                sparks.Burst(at, Vector2.Zero, 26, 520, Amber);
                sparks.Wave(at, 110, new Color(1, 0.9f, 0.7f, 0.9f));
                sounds.Play("thump", -1, 0.8f);
                sounds.Play("cloth", -5);
                (shake, struck) = (Math.Max(shake, 8), 1);
                break;
            case LureEventKind.Iron:
                sparks.Burst(at, Vector2.Zero, 14, 560, Steel);
                sounds.Play("clank", -3);
                shake = Math.Max(shake, 3);
                break;
            case LureEventKind.ThroughSmoke:
                sparks.Burst(at, Vector2.Zero, 18, 150, Smoke with { A = 0.5f }, fall: -90, line: false, life: 0.8f, size: 6);
                sounds.Play("cloth", -10, 0.6f);
                hud.Say("Im Dunkeln geht der Schlag durch ihn hindurch.");
                break;
            case LureEventKind.Step: sounds.Play("cloth", -7, 1.2f); sounds.Play("step", -9); break;
            case LureEventKind.ShutterOpen: sounds.Play("latch", -8, 1.2f); break;
            case LureEventKind.ShutterClosed: sounds.Play("latch", -8, 0.9f); break;
            case LureEventKind.PutDown: sounds.Play("latch", -9, 0.7f); break;
            case LureEventKind.PickUp: sounds.Play("latch", -10, 1.0f); break;
            case LureEventKind.LampLit:
            case LureEventKind.FireTaken:
            case LureEventKind.Match:
                sparks.Burst(at, Vector2.Up, 12, 130, Amber, 0.9f, -140, false, 0.5f, 3);
                sounds.Play("cloth", -12, 1.7f);
                break;
            case LureEventKind.LampOut:
                Out(at);
                break;
            case LureEventKind.LanternOut:
                Out(at);
                shake = Math.Max(shake, 6);
                if (place == LurePlace.DiningRoom) hud.Say("Die Laterne ist aus.", "Irgendwo muss noch eine Flamme brennen.", 5);
                break;
            case LureEventKind.ScreenHeld: sounds.Play("latch", -10, 0.6f); break;
            case LureEventKind.ScreenLeft: sounds.Play("step", -8, 0.6f); break;
            case LureEventKind.Rope: stage!.PullRope(); sounds.Play("cloth", -8, 0.8f); break;
            case LureEventKind.Bell:
                stage!.RingBell();
                sparks.Wave(at + new Vector2(0, 40), 420, Cold with { A = 0.5f }, 0.7f);
                sparks.Wave(at + new Vector2(0, 40), 240, Cold with { A = 0.6f }, 0.5f);
                sounds.Play("bell", 0, 0.72f);
                shake = Math.Max(shake, 5);
                break;
            case LureEventKind.Kneels:
                sparks.Burst(new Vector2(at.X, SideStage.Ground), Vector2.Up, 22, 240, Cold with { A = 0.6f }, 1.3f, 300, false, 0.6f, 5);
                sounds.Play("plate", -3, 0.7f);
                shake = Math.Max(shake, 9);
                break;
            case LureEventKind.HearsBell: sounds.Play("plate", -14, 0.9f); break;
            case LureEventKind.Notices: sounds.Play("plate", -11, 0.8f); break;
            case LureEventKind.SnuffStart: sounds.Play("cloth", -9, 0.7f); break;
            case LureEventKind.Aim: sounds.Play("plate", -7, 0.75f); break;
            case LureEventKind.Thrust: sounds.Play("swish", -2, 0.6f); break;
            case LureEventKind.Coil: sounds.Play("plate", -6, 0.6f); break;
            case LureEventKind.Whirl:
                sounds.Play("swish", 0, 0.5f);
                sparks.Wave(at + new Vector2(0, 20), (float)LureGame.WhirlReach * PerMetre, new Color(1, 0.6f, 0.4f, 0.7f), 0.32f);
                break;
            case LureEventKind.Hurt:
                sparks.Burst(at, Vector2.Zero, 20, 460, new Color(1.6f, 0.3f, 0.15f));
                sounds.Play("thump", 0, 0.7f);
                (shake, hurt) = (Math.Max(shake, 12), 1);
                break;
            case LureEventKind.RoundEnd:
                sparks.Burst(at, Vector2.Zero, 34, 320, Steel, 1, 900, true, 0.6f);
                sounds.Play("plate", -1, 0.9f);
                if (v.Amount < LureGame.Rounds) hud.Say(v.Amount == 1 ? "Er weicht ins Dunkel zurück." : "Noch einmal.");
                break;
            case LureEventKind.DoorOpen: sounds.Play("door", -3); hud.Say("Die Tür ist offen."); break;
            case LureEventKind.DoorShut: sounds.Play("door", -5, 1.1f); break;
            case LureEventKind.Left: Turn(); break;
            case LureEventKind.Won: hud.Quiet(); sounds.Play("bell", -4, 0.5f); break;
            case LureEventKind.Lost: hud.Quiet(); sounds.Play("bell", -6, 0.4f); break;
        }
    }

    private void Out(Vector2 at)
    {
        sparks.Burst(at, Vector2.Up, 20, 90, Smoke with { A = 0.55f }, 0.6f, -110, false, 1.2f, 6);
        sounds.Play("cloth", -4, 0.55f);
    }

    // ------------------------------------------------------------------ picture

    private float Aim() => Mathf.Clamp((float)(game.Hunter * 0.72 + game.Keeper * 0.28) * PerMetre - SideStage.Screen.X / 2, -46, (float)LureGame.Width * PerMetre - SideStage.Screen.X + 46);

    private void Show(float part, float dt)
    {
        left = Mathf.Lerp(left, Aim(), 1 - Mathf.Exp(-3.2f * dt));
        shake *= Mathf.Exp(-12 * dt);
        hurt = Mathf.Max(0, hurt - dt * 5);
        struck = Mathf.Max(0, struck - dt * 6);
        var jolt = new Vector2(Mathf.Sin((float)game.Clock * 140), Mathf.Cos((float)game.Clock * 190)) * shake;
        var (size, move) = hud.Room();
        root.Scale = Vector2.One * size;
        root.Position = move + (new Vector2(-left, 0) + jolt) * size;
        var st = stage!;
        sparks.NoDots();

        // the hunter
        var h = (WatchPuppet)hunter.Puppet;
        double hx = hunterBefore + (game.Hunter - hunterBefore) * part, kx = keeperBefore + (game.Keeper - keeperBefore) * part;
        hunter.Facing = game.Side;
        h.Pose(game, (float)game.HunterSpeed, dt);
        hunter.Roll = Mathf.Lerp(hunter.Roll, game.Lost ? -1.3f : 0, 1 - Mathf.Exp(-6 * dt));
        Place(hunter, SideStage.At(hx, 0) + new Vector2(0, 6), dt, new Vector2d(hx, 1.1), 1);
        hunter.Material.SetShaderParameter("flash", hurt);
        hunter.Material.SetShaderParameter("flash_colour", new Color(1.2f, 0.35f, 0.25f));

        // the lantern
        stood.Group.Visible = !game.Carried;
        var glass = game.Carried ? st.GlobalTransform.AffineInverse() * (h.GlobalTransform * h.Glass) : Spot(game.Lantern);
        if (!game.Carried)
        {
            stood.Facing = 1;
            Place(stood, SideStage.At(game.LanternX, 0) + new Vector2(0, 8), dt, game.Lantern + new Vector2d(0, 0.1), 1);
        }
        // the light is where the rule says; only the glass moves with the hand
        float bright = Mathf.Lerp(st.Lantern.Energy, game.Shines ? (place == LurePlace.Cellar ? 1.3f : 1.05f) + 0.04f * Mathf.Sin((float)game.Clock * 8) : 0, dt == 0 ? 1 : 1 - Mathf.Exp(-22 * dt));
        st.Lantern.Position = Spot(game.Lantern);
        st.Lantern.Energy = bright;
        st.Lantern.Enabled = bright > 0.01f;
        st.LanternHalo.Position = glass;
        st.LanternHalo.Modulate = st.LanternHalo.Modulate with { A = 0.62f * bright };
        if (bright > 0.05f) { sparks.Dot(glass, 13, Amber with { A = 0.55f * bright }); sparks.Dot(glass, 7, new Color(1, 0.95f, 0.75f, bright)); }
        else if (game.Flame) sparks.Dot(glass, 2.6f, Amber with { A = 0.55f });     // a slit of light: there is still fire in it

        ShowKeeper(kx, dt);
        st.Pass(dt);
        sparks.Pass(dt);
        ShowHint(hx);

        stepSound += Math.Abs((float)game.HunterSpeed) * dt;
        if (stepSound > 1.25f && game.StepLeft <= 0 && !game.Over) { stepSound = 0; sounds.Play("step", -18); }
        if (game.Held is not null && Math.Abs(game.HunterSpeed) > 0.1 && (whisper -= dt) < 0) { whisper = 0.34; sounds.Play("latch", -19, 0.5f); }
        if (place == LurePlace.DiningRoom && game.DoorDial > 0 && !game.DoorOpen && (tick -= dt) < 0) { tick = 0.5; sounds.Play("latch", -14, 1.6f); }
    }

    private void ShowKeeper(double kx, float dt)
    {
        var k = (KeeperPuppet)keeper.Puppet;
        keeper.Facing = game.KeeperSide;
        k.Pose(game, dt);
        // in the dark he is smoke, in the light he has a body
        solid = Mathf.Lerp(solid, game.KeeperLit ? 1 : 0.30f, dt == 0 ? 1 : 1 - Mathf.Exp(-9 * dt));
        Place(keeper, SideStage.At(kx, 0) + new Vector2(0, 2), dt, new Vector2d(kx, game.State == KeeperState.Kneel ? 0.8 : 1.4), 1.12f);
        keeper.Material.SetShaderParameter("solid", solid);
        keeper.Material.SetShaderParameter("flash", struck);
        float ready = game.State == KeeperState.Aim ? (float)(game.StateTime / LureGame.AimTime) : game.State == KeeperState.Coil ? (float)(game.StateTime / LureGame.CoilTime) : 0;

        var back = stage!.GlobalTransform.AffineInverse() * k.GlobalTransform;
        var eyes = back * k.Eyes;
        seenGlow = Mathf.Lerp(seenGlow, game.Seen is not null && game.State != KeeperState.Kneel ? 1 : 0, 1 - Mathf.Exp(-9 * dt));
        // pale as long as he sees nothing, amber as soon as light falls on his face
        var eye = new Color(0.55f, 0.72f, 1.0f).Lerp(new Color(1.0f, 0.70f, 0.24f), seenGlow);
        var slit = Vector2.FromAngle(0.42f) * new Vector2(game.KeeperSide, 1);
        for (int i = -2; i <= 2; i++) sparks.Dot(eyes + slit * i * 2.4f, 2.3f, eye with { A = 0.95f });
        sparks.Dot(eyes, 11 + 5 * seenGlow, eye with { A = 0.16f + 0.10f * seenGlow });

        if (game.State == KeeperState.Whirl)
        {
            // the pole goes round him: a flat ring, broad in front
            float t = (float)(game.StateTime / LureGame.WhirlTime) * Mathf.Tau;
            var hub = SideStage.At(kx, 1.15);
            float wide = (float)LureGame.WhirlReach * PerMetre;
            for (int i = 6; i >= 0; i--)
            {
                float a = t - i * 0.12f;
                sparks.Blade(1, hub, hub + new Vector2(Mathf.Cos(a) * wide * game.KeeperSide, Mathf.Sin(a) * 34), new Color(1.0f, 0.66f, 0.40f, 0.8f));
            }
        }
        var tip = back * k.Tip;
        if (game.State == KeeperState.Thrust) sparks.Blade(2, back * (k.Tip * new Vector2(0.4f, 1)), tip, new Color(1.0f, 0.72f, 0.45f, 0.85f));
        if (ready > 0) sparks.Dot(tip, 5 + 11 * ready * ready, new Color(1.0f, 0.55f, 0.28f, 0.25f + 0.35f * ready));
        // after every round there is less light in him
        if (game.Round > 1 && dt > 0 && GD.Randf() < 0.10f * game.Round) sparks.Burst(SideStage.At(kx, 0.6 + GD.Randf() * 1.2), Vector2.Up, 1, 60, Cold with { A = 0.5f }, 0.6f, -120, false, 0.9f, 3);

        keeperStep += (float)Math.Abs(game.KeeperSpeedNow) * dt;
        if (keeperStep > 0.85f) { keeperStep = 0; sounds.Play("plate", -20, 0.55f); sounds.Play("step", -13, 0.55f); }
    }

    /// <summary>What E does here, below the hunter.</summary>
    private void ShowHint(double hx)
    {
        hud.Hint = game.Use switch
        {
            LureUse.PutDown => "Laterne abstellen",
            LureUse.PickUp => "Laterne nehmen",
            LureUse.LightLamp => "Lampe anzünden",
            LureUse.TakeFire => "Feuer holen",
            LureUse.HoldScreen => "Wandschirm fassen",
            LureUse.LetGo => "Loslassen",
            LureUse.Ring => "Glocke läuten",
            _ => ""
        };
        hud.HintAt = new Vector2((float)hx * PerMetre - left, SideStage.Ground + 24);
        hud.DialAt = new Vector2((float)LureGame.DoorX * PerMetre - left, 262);
    }

    private void Place(Actor a, Vector2 feet, float dt, Vector2d middle, float size)
    {
        var lit = stage!.On(middle, out var from);
        a.Lit = dt == 0 ? lit : a.Lit.Lerp(lit, 1 - Mathf.Exp(-14 * dt));
        a.Puppet.Modulate = a.Lit with { A = 1 };
        a.Material.SetShaderParameter("warm_from", from.Normalized() * new Vector2(1, 1));
        a.Material.SetShaderParameter("warm_much", Mathf.Clamp((a.Lit.R - a.Lit.B) * 1.1f, 0, 0.75f));
        float k = PerMetre / a.Puppet.PerMetre * size;
        a.Puppet.Scale = new Vector2(k * a.Facing, k);
        a.Group.Position = feet;
        a.Group.Rotation = a.Roll * a.Facing;
    }

    // ------------------------------------------------------------------ pictures for looking at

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
