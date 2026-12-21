using Godot;
using g3;
using LanternLane.Poly.Core;

namespace LanternLane.Godot;

/// <summary>
/// Flagship Phase 1 Godot 4.8 host for Lantern Lane: Moonlit Courtyard (Rooms 1.1 -> 1.5).
/// Ori-inspired atmospheric lighting, multi-pose animated Hero sprites, anchored wrought-iron
/// ectoplasm curtains (Clipper2), rotatable brass pedestal mirrors with impact flares,
/// bouncy Ecto-Spring soft blobs (Union/Difference), contained Gothic stained-glass windows,
/// arched Exit Gate transitions, Pause Menu ([Esc]), Victory Summary, and optional [F3] Oracles.
/// </summary>
public partial class CourtyardHost : Node2D
{
    private const double FixedDt = CourtyardCampaign.FixedDt;
    private const float Ppu = 45.7f;
    private const float ViewH = 720f;

    private CourtyardCampaign sim = null!;
    private GameCamera2d cam = null!;
    private AudioSynth audio = null!;
    private Action? onBackToLauncher;

    private ColorRect fogRect = null!;
    private Polygon2D lightFanNode = null!;
    private ShaderMaterial lightFanMat = null!;
    private PointLight2D heroLight = null!;
    private PointLight2D sconceLight = null!;
    private PointLight2D gateLight = null!;
    private PointLight2D bossLight = null!;
    private PointLight2D runeLight = null!;

    private double accumulator;
    private double animClock;
    private double roomFade = 0.0; // 1.0 -> 0.0 fade-in on room transition
    private double runClock;
    private bool paused;
    private bool showDebug;
    private bool audioMuted;
    private bool captureLock;
    private int pauseSelection;
    private int victorySelection;

    private readonly Dictionary<Key, bool> prevKeys = new();
    private bool qJump, qDash, qPulse, qRotate, qRotateRev, qSplit, qSeal;
    private bool drawing;
    private bool drawSlashMode;
    private readonly List<Vector2d> drawPts = new();

    private static readonly (float X, float Y, float R, float Ph)[] Fireflies = Enumerable.Range(0, 32)
        .Select(i => (40f + (i * 97f) % 1200f, 70f + (i * 63f) % 520f, 1.7f + (i % 3) * 0.85f, i * 0.59f))
        .ToArray();

    private static readonly string[] PauseItems =
    {
        "Resume",
        "Restart Room",
        "Toggle Audio",
        "Toggle Dev Oracles [F3]",
        "Return to Title"
    };

    public void Init(AudioSynth sharedAudio, Action backToLauncher)
    {
        audio = sharedAudio;
        onBackToLauncher = backToLauncher;
    }

    public override void _Ready()
    {
        TextureRepeat = TextureRepeatEnum.Enabled;
        sim = new CourtyardCampaign(CourtyardRoomId.Gatehouse);

        cam = new GameCamera2d { TargetPos = new Vector2(640, 360) };
        AddChild(cam);
        cam.MakeCurrent();

        // Gentle atmospheric fog drifting behind foreground architecture
        var fogShader = GD.Load<Shader>("res://Shaders/fog_drift.gdshader");
        fogRect = new ColorRect
        {
            Position = Vector2.Zero,
            Size = new Vector2(1280, 720),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = -1,
            Material = new ShaderMaterial { Shader = fogShader }
        };
        AddChild(fogRect);

        // Soft radial additive VisibilityLight2d fan shader
        var lightShader = GD.Load<Shader>("res://Shaders/soft_light_fan.gdshader");
        lightFanMat = new ShaderMaterial { Shader = lightShader };
        lightFanNode = new Polygon2D { ZIndex = 1, Material = lightFanMat };
        AddChild(lightFanNode);

        heroLight = MakeLight(new Color(1.0f, 0.84f, 0.44f), 0.36f, 1.9f);
        sconceLight = MakeLight(new Color(1.0f, 0.72f, 0.26f), 0.44f, 1.4f);
        gateLight = MakeLight(new Color(1.0f, 0.86f, 0.42f), 0.38f, 1.6f);
        bossLight = MakeLight(new Color(0.55f, 0.90f, 1.0f), 0.30f, 2.0f);
        runeLight = MakeLight(new Color(0.58f, 0.92f, 1.0f), 0.36f, 1.25f);
        AddChild(heroLight);
        AddChild(sconceLight);
        AddChild(gateLight);
        AddChild(bossLight);
        AddChild(runeLight);

        SyncLights();
    }

    private static PointLight2D MakeLight(Color col, float energy, float scale) => new()
    {
        Texture = ArtCache.GetRadialLight(),
        Color = col,
        Energy = energy,
        TextureScale = scale,
        BlendMode = Light2D.BlendModeEnum.Add
    };

    /// <summary>Deterministic beauty poses used by --capture-courtyard.</summary>
    public void SetupCapturePose(CourtyardRoomId room)
    {
        captureLock = true;
        paused = false;
        showDebug = false;
        roomFade = 0.0;
        sim.LoadRoom(room);

        switch (room)
        {
            case CourtyardRoomId.Gatehouse:
                sim.HeroX = 11.2;
                sim.HeroY = 4.95;
                break;
            case CourtyardRoomId.CarvedCloister:
                sim.HeroX = 11.1;
                sim.HeroY = CourtyardCampaign.FloorY + 1.05;
                sim.CarveAt(new Vector2d(12.75, 4.1), 1.65);
                break;
            case CourtyardRoomId.MirrorTerrace:
                sim.HeroX = 12.1;
                sim.HeroY = CourtyardCampaign.FloorY + 1.05;
                for (int i = 0; i < 6; i++)
                {
                    sim.RotateNearestMirror(0.09);
                    sim.Step(default);
                    if (sim.RuneHitThisTick) break;
                }
                for (int i = 0; i < 18; i++) sim.Step(default);
                break;
            case CourtyardRoomId.BouncyCellar:
                sim.ToggleSpringBlobs();
                sim.HeroX = 9.4;
                sim.HeroY = 6.2;
                for (int i = 0; i < 8; i++) sim.Step(default);
                break;
            case CourtyardRoomId.DustwickDuel:
                sim.HeroX = 13.6;
                sim.HeroY = CourtyardCampaign.FloorY + 1.05;
                sim.CarveAt(new Vector2d(9.05, 3.5), 1.75);
                for (int i = 0; i < 10; i++)
                {
                    sim.RotateNearestMirror(0.09);
                    sim.Step(default);
                    if (sim.BossStunned) break;
                }
                sim.CastQuickSealAtBoss();
                break;
        }

        for (int i = 0; i < 10; i++) sim.Step(default);
        cam.TargetPos = new Vector2(640, 360);
        cam.Trauma = 0f;
        cam.Offset = Vector2.Zero;
        cam.SnapToTarget();
        SyncLights();
        QueueRedraw();
    }

    private bool Pressed(Key k)
    {
        bool now = Input.IsKeyPressed(k);
        prevKeys.TryGetValue(k, out bool prev);
        prevKeys[k] = now;
        return now && !prev;
    }

    public override void _Input(InputEvent @event)
    {
        if (captureLock) return;

        if (paused)
        {
            if (@event is InputEventMouseButton mbp && mbp.Pressed && mbp.ButtonIndex == MouseButton.Left)
            {
                for (int i = 0; i < PauseItems.Length; i++)
                {
                    if (PauseItemRect(i).HasPoint(mbp.Position))
                    {
                        ExecutePauseItem(i);
                        break;
                    }
                }
            }
            return;
        }

        if (sim.CampaignVictory)
        {
            if (@event is InputEventMouseButton mbv && mbv.Pressed && mbv.ButtonIndex == MouseButton.Left)
            {
                if (VictoryBtnRect(0).HasPoint(mbv.Position)) { sim.RestartCampaign(); runClock = 0; roomFade = 0.85; }
                else if (VictoryBtnRect(1).HasPoint(mbv.Position)) onBackToLauncher?.Invoke();
            }
            return;
        }

        if (@event is InputEventMouseButton mb)
        {
            var wp = PxToWorld(mb.Position);
            if (mb.Pressed)
            {
                drawing = true;
                drawSlashMode = mb.ButtonIndex == MouseButton.Right;
                drawPts.Clear();
                drawPts.Add(wp);
            }
            else if (drawing)
            {
                drawing = false;
                if (!drawSlashMode && drawPts.Count >= 3)
                {
                    sim.DrawSealStroke(drawPts);
                }
                else if (drawSlashMode)
                {
                    if (drawPts.Count == 1) sim.SlashSegment(wp, wp + new Vector2d(0.1, 0.1), 1.45);
                    else sim.SlashSegment(drawPts[0], drawPts[^1], 1.45);
                }
                drawPts.Clear();
            }
        }
        else if (@event is InputEventMouseMotion mm && drawing)
        {
            var wp = PxToWorld(mm.Position);
            if (drawPts.Count == 0 || (wp - drawPts[^1]).Length > 0.25)
                drawPts.Add(wp);
            if (drawSlashMode && drawPts.Count >= 2)
                sim.SlashSegment(drawPts[^2], drawPts[^1], 1.25);
        }
    }

    private void ExecutePauseItem(int idx)
    {
        switch (idx)
        {
            case 0: paused = false; break;
            case 1: paused = false; sim.LoadRoom(sim.Room); roomFade = 0.7; break;
            case 2: audioMuted = !audioMuted; audio.Muted = audioMuted; break;
            case 3: showDebug = !showDebug; break;
            case 4: paused = false; onBackToLauncher?.Invoke(); break;
        }
    }

    public override void _Process(double delta)
    {
        animClock += delta;
        if (roomFade > 0) roomFade = Math.Max(0, roomFade - delta * 2.1);

        if (captureLock)
        {
            SyncLights();
            QueueRedraw();
            return;
        }

        if (Pressed(Key.Escape))
        {
            paused = !paused;
            pauseSelection = 0;
            QueueRedraw();
            return;
        }
        if (Pressed(Key.F3) || Pressed(Key.Tab)) showDebug = !showDebug;

        if (paused)
        {
            if (Pressed(Key.Up) || Pressed(Key.W)) pauseSelection = (pauseSelection + PauseItems.Length - 1) % PauseItems.Length;
            if (Pressed(Key.Down) || Pressed(Key.S)) pauseSelection = (pauseSelection + 1) % PauseItems.Length;
            if (Pressed(Key.Enter) || Pressed(Key.Space)) ExecutePauseItem(pauseSelection);
            QueueRedraw();
            return;
        }

        if (sim.CampaignVictory)
        {
            if (Pressed(Key.Left) || Pressed(Key.A) || Pressed(Key.Right) || Pressed(Key.D)) victorySelection = 1 - victorySelection;
            if (Pressed(Key.Enter) || Pressed(Key.Space))
            {
                if (victorySelection == 0) { sim.RestartCampaign(); runClock = 0; roomFade = 0.85; }
                else onBackToLauncher?.Invoke();
            }
            QueueRedraw();
            return;
        }

        if (Pressed(Key.R)) { sim.LoadRoom(sim.Room); roomFade = 0.65; }
        // Optional direct room jump keys for testing/demo ([1]-[5])
        if (Pressed(Key.Key1)) { sim.LoadRoom(CourtyardRoomId.Gatehouse); roomFade = 0.65; }
        if (Pressed(Key.Key2)) { sim.LoadRoom(CourtyardRoomId.CarvedCloister); roomFade = 0.65; }
        if (Pressed(Key.Key3)) { sim.LoadRoom(CourtyardRoomId.MirrorTerrace); roomFade = 0.65; }
        if (Pressed(Key.Key4)) { sim.LoadRoom(CourtyardRoomId.BouncyCellar); roomFade = 0.65; }
        if (Pressed(Key.Key5)) { sim.LoadRoom(CourtyardRoomId.DustwickDuel); roomFade = 0.65; }

        if (Pressed(Key.Space) || Pressed(Key.W) || Pressed(Key.Up)) qJump = true;
        if (Pressed(Key.Shift)) qDash = true;
        if (Pressed(Key.F)) qPulse = true;
        if (Pressed(Key.V)) qSplit = true;
        if (Pressed(Key.Q) || Pressed(Key.C)) qSeal = true;
        if (Pressed(Key.E))
        {
            if (Input.IsKeyPressed(Key.Shift)) qRotateRev = true;
            else qRotate = true;
        }
        if (Pressed(Key.Z)) qRotateRev = true;

        double mv = (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right) ? 1.0 : 0.0)
                  - (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left) ? 1.0 : 0.0);
        bool jHeld = Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up);

        accumulator = Math.Min(accumulator + delta, 0.1);
        while (accumulator >= FixedDt)
        {
            accumulator -= FixedDt;
            runClock += FixedDt;
            sim.Step(new CourtyardInput(mv, jHeld, qJump, qDash, qPulse, qRotate, qRotateRev, qSplit, qSeal));
            qJump = qDash = qPulse = qRotate = qRotateRev = qSplit = qSeal = false;
            if (sim.JustTransitioned)
            {
                sim.JustTransitioned = false;
                roomFade = 1.0;
                audio.PlayForEvent("clue");
            }
        }

        // Smooth camera with subtle trauma shake
        float heroPxX = ToPx(sim.HeroX, sim.HeroY).X;
        float desiredX = Math.Clamp(640f + (heroPxX - 640f) * 0.08f, 610f, 670f);
        cam.TargetPos = new Vector2(desiredX, 360f);
        cam.Trauma = (float)sim.Shake;
        if (sim.PendingSfx.Count > 0)
        {
            foreach (var sfx in sim.PendingSfx)
                if (!audioMuted) audio.PlayForEvent(sfx.Kind);
            sim.PendingSfx.Clear();
        }

        SyncLights();
        QueueRedraw();
    }

    private void SyncLights()
    {
        heroLight.Position = ToPx(sim.HeroX, sim.HeroY);
        heroLight.Energy = 0.34f + 0.05f * MathF.Sin((float)animClock * 6.0f);

        if (sim.SconcePos.HasValue)
        {
            sconceLight.Visible = true;
            sconceLight.Position = ToPx(sim.SconcePos.Value.x, sim.SconcePos.Value.y);
            sconceLight.Energy = 0.44f + 0.08f * MathF.Sin((float)animClock * 7.8f);
        }
        else sconceLight.Visible = false;

        gateLight.Position = ToPx(sim.ExitGateX, sim.ExitGateY + 1.8);
        gateLight.Color = sim.RoomExitOpen ? new Color(1.0f, 0.86f, 0.40f) : new Color(0.45f, 0.58f, 0.82f);
        gateLight.Energy = sim.RoomExitOpen ? 0.52f + 0.08f * MathF.Sin((float)animClock * 4.5f) : 0.16f;

        if (sim.BossActive)
        {
            bossLight.Visible = true;
            bossLight.Position = ToPx(sim.BossX, sim.BossY);
            bossLight.Color = sim.BossStunned ? new Color(1.0f, 0.86f, 0.34f) : new Color(0.55f, 0.90f, 1.0f);
            bossLight.Energy = sim.BossStunned ? 0.14f : 0.24f;
        }
        else bossLight.Visible = false;

        if (sim.RuneLock != null)
        {
            runeLight.Visible = true;
            runeLight.Position = ToPx(sim.RuneLock.X, sim.RuneLock.Y);
            runeLight.Color = sim.RuneLock.Unlocked ? new Color(1.0f, 0.90f, 0.38f) : new Color(0.44f, 0.90f, 1.0f);
            runeLight.Energy = sim.RuneLock.Unlocked ? 0.55f : (sim.RuneHitThisTick ? 0.62f : 0.25f);
        }
        else runeLight.Visible = false;

        if (fogRect.Material is ShaderMaterial fogMat)
        {
            fogMat.SetShaderParameter("fog_color", sim.Room switch
            {
                CourtyardRoomId.Gatehouse => new Color(0.28f, 0.19f, 0.11f, 0.22f),       // Warm hearth haze
                CourtyardRoomId.CarvedCloister => new Color(0.14f, 0.17f, 0.30f, 0.26f),  // Moonlit library dusk
                CourtyardRoomId.MirrorTerrace => new Color(0.12f, 0.28f, 0.30f, 0.28f),   // Conservatory mist
                CourtyardRoomId.BouncyCellar => new Color(0.30f, 0.20f, 0.12f, 0.26f),    // Boiler cellar steam
                _ => new Color(0.16f, 0.20f, 0.36f, 0.26f)                                // Belfry twilight
            });
        }

        if (sim.HeroLight != null && sim.HeroLight.Ring.Length >= 3)
        {
            var pts = sim.HeroLight.Ring.Select(p => ToPx(Math.Clamp(p.x, 0.8, 27.2), Math.Clamp(p.y, 1.5, 13.8))).ToArray();
            lightFanNode.Polygon = pts;
            lightFanMat.SetShaderParameter("origin_px", ToPx(sim.HeroLight.Origin.x, sim.HeroLight.Origin.y));
            lightFanMat.SetShaderParameter("radius_px", (float)sim.HeroLight.Radius * Ppu);
            lightFanMat.SetShaderParameter("light_color", sim.Room switch
            {
                CourtyardRoomId.BouncyCellar => new Color(0.48f, 0.96f, 0.86f, 0.22f),
                CourtyardRoomId.DustwickDuel => new Color(1.0f, 0.86f, 0.46f, 0.26f),
                _ => new Color(1.0f, 0.86f, 0.48f, 0.24f)
            });
        }
    }

    private static Vector2 ToPx(double wx, double wy) => new((float)wx * Ppu, ViewH - 22f - (float)wy * Ppu);
    private static Vector2d PxToWorld(Vector2 px) => new(px.X / Ppu, (ViewH - 22f - px.Y) / Ppu);

    private static Texture2D? MaterialTex(PolyMaterial mat) => mat switch
    {
        PolyMaterial.Stone => ArtCache.Get("mat_stone.jpg"),
        PolyMaterial.Ectoplasm => ArtCache.Get("mat_ectoplasm.jpg"),
        PolyMaterial.Glass => ArtCache.Get("mat_glass.jpg"),
        PolyMaterial.Wood => ArtCache.Get("mat_wood.jpg"),
        PolyMaterial.Ice => ArtCache.Get("mat_ice.jpg"),
        _ => null
    };

    private static Rect2 PauseItemRect(int i) => new(470, 232 + i * 54, 340, 44);
    private static Rect2 VictoryBtnRect(int i) => new(420 + i * 228, 434, 212, 48);

    public override void _Draw()
    {
        var vp = GetViewportRect().Size;
        var font = ArtCache.GetFont();

        // 1. Cohesive Victorian Villa interior backdrops tinted with a calm readability veil!
        string bgFile = sim.Room switch
        {
            CourtyardRoomId.Gatehouse => "bg_kitchen.jpg",
            CourtyardRoomId.CarvedCloister => "bg_library.jpg",
            CourtyardRoomId.MirrorTerrace => "bg_conservatory.jpg",
            CourtyardRoomId.BouncyCellar => "bg_boiler.jpg",
            _ => "bg_belfry.jpg"
        };
        var (bgTint, veilCol) = sim.Room switch
        {
            CourtyardRoomId.Gatehouse => (new Color(0.76f, 0.72f, 0.70f), new Color(0.08f, 0.06f, 0.09f, 0.34f)),
            CourtyardRoomId.CarvedCloister => (new Color(0.74f, 0.78f, 0.90f), new Color(0.05f, 0.06f, 0.14f, 0.36f)),
            CourtyardRoomId.MirrorTerrace => (new Color(0.70f, 0.84f, 0.88f), new Color(0.04f, 0.08f, 0.12f, 0.32f)),
            CourtyardRoomId.BouncyCellar => (new Color(0.74f, 0.68f, 0.64f), new Color(0.09f, 0.06f, 0.06f, 0.38f)),
            _ => (new Color(0.78f, 0.80f, 0.92f), new Color(0.05f, 0.06f, 0.15f, 0.30f))
        };
        var bg = ArtCache.Get(bgFile);
        if (bg != null) DrawTextureRect(bg, new Rect2(0, 0, vp.X, vp.Y), false, bgTint);
        else DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.06f, 0.07f, 0.14f));
        DrawRect(new Rect2(0, 0, vp.X, vp.Y), veilCol);

        float floorTopY = ToPx(0, CourtyardCampaign.FloorY).Y;
        bool useWoodArchitecture = sim.Room is CourtyardRoomId.Gatehouse or CourtyardRoomId.CarvedCloister;
        bool useBoilerIron = sim.Room == CourtyardRoomId.BouncyCellar;

        // 2. Grounded support columns matched to each Villa room's architecture
        var pillarTex = ArtCache.Get("fg_stone_pillar.png");
        foreach (var p in sim.Platforms)
        {
            if (p.Grounded) continue;
            var tl = ToPx(p.MinX + 0.55, p.MinY + 0.15);
            var tr = ToPx(p.MaxX - 0.55, p.MinY + 0.15);
            foreach (float px in new[] { tl.X, tr.X })
            {
                float h = Math.Max(36f, floorTopY - tl.Y + 6f);
                if (useWoodArchitecture)
                {
                    DrawRect(new Rect2(px - 11f, tl.Y - 2f, 22f, h), new Color(0.24f, 0.16f, 0.11f));
                    DrawRect(new Rect2(px - 8f, tl.Y - 2f, 4f, h), new Color(0.38f, 0.25f, 0.16f, 0.55f));
                    DrawRect(new Rect2(px - 14f, tl.Y - 2f, 28f, 8f), new Color(0.34f, 0.22f, 0.14f));
                    DrawRect(new Rect2(px - 14f, floorTopY - 8f, 28f, 10f), new Color(0.30f, 0.20f, 0.12f));
                    DrawLine(new Vector2(px - 11f, tl.Y + 6f), new Vector2(px + 11f, tl.Y + 6f), new Color(0.76f, 0.58f, 0.28f, 0.65f), 1.6f);
                }
                else if (useBoilerIron)
                {
                    DrawRect(new Rect2(px - 10f, tl.Y - 2f, 20f, h), new Color(0.18f, 0.19f, 0.23f));
                    DrawRect(new Rect2(px - 10f, tl.Y - 2f, 20f, h), new Color(0.56f, 0.40f, 0.24f, 0.55f), false, 1.5f);
                    for (float ry = tl.Y + 18f; ry < floorTopY - 12f; ry += 32f)
                        DrawCircle(new Vector2(px, ry), 2.5f, new Color(0.72f, 0.54f, 0.30f, 0.85f));
                }
                else if (pillarTex != null)
                {
                    DrawTextureRect(pillarTex, new Rect2(px - 17f, tl.Y - 4f, 34f, h), false, new Color(0.72f, 0.78f, 0.86f, 0.94f));
                }
                else
                {
                    DrawRect(new Rect2(px - 10f, tl.Y, 20f, h), new Color(0.16f, 0.19f, 0.26f));
                }
            }
        }

        // 3. Villa room floor & wainscot / masonry trim
        var woodTex = ArtCache.Get("floor_wood.jpg");
        var consTex = ArtCache.Get("floor_conservatory.jpg");
        var stoneTex = ArtCache.Get("mat_stone.jpg");
        var floorTex = useWoodArchitecture ? woodTex : (sim.Room == CourtyardRoomId.MirrorTerrace ? consTex : stoneTex);
        var floorTint = useWoodArchitecture
            ? new Color(0.78f, 0.66f, 0.54f)
            : sim.Room == CourtyardRoomId.MirrorTerrace
                ? new Color(0.68f, 0.80f, 0.78f)
                : new Color(0.66f, 0.72f, 0.80f);
        var trimCol = useWoodArchitecture
            ? new Color(0.62f, 0.44f, 0.24f, 0.68f)
            : useBoilerIron
                ? new Color(0.72f, 0.48f, 0.24f, 0.58f)
                : new Color(0.38f, 0.58f, 0.64f, 0.55f);

        var floorRect = new Rect2(0, floorTopY, vp.X, vp.Y - floorTopY + 4f);
        if (floorTex != null) DrawTextureRect(floorTex, floorRect, true, floorTint);
        else DrawRect(floorRect, new Color(0.18f, 0.16f, 0.20f));
        DrawRect(new Rect2(0, floorTopY - 3f, vp.X, 6f), trimCol);

        // Villa side walls catching sconce beams cleanly
        var wallTex = useWoodArchitecture ? woodTex : stoneTex;
        var wallTint = useWoodArchitecture ? new Color(0.46f, 0.34f, 0.26f) : new Color(0.44f, 0.50f, 0.60f);
        var lWall = new Rect2(0, 0, 36, floorTopY + 4);
        var rWall = new Rect2(vp.X - 36, 0, 36, floorTopY + 4);
        if (wallTex != null)
        {
            DrawTextureRect(wallTex, lWall, true, wallTint);
            DrawTextureRect(wallTex, rWall, true, wallTint);
        }
        else
        {
            DrawRect(lWall, new Color(0.12f, 0.12f, 0.18f));
            DrawRect(rWall, new Color(0.12f, 0.12f, 0.18f));
        }
        DrawRect(new Rect2(34, 0, 4, floorTopY), trimCol);
        DrawRect(new Rect2(vp.X - 38, 0, 4, floorTopY), trimCol);

        // 4. Standalone Gothic stained-glass window in Villa Belfry climax (other rooms showcase their own painted windows!)
        bool drawStandaloneWindow = sim.Room == CourtyardRoomId.DustwickDuel && sim.WindowRect.HasValue;
        if (drawStandaloneWindow)
        {
            var w = sim.WindowRect!.Value;
            var wTopL = ToPx(w.MinX - 0.35, w.MaxY + 0.45);
            var wBotR = ToPx(w.MaxX + 0.35, w.MinY - 0.42);
            var wRect = new Rect2(wTopL, wBotR - wTopL);
            var winTex = ArtCache.Get("prop_gothic_window.png");
            if (winTex != null)
            {
                DrawTextureRect(winTex, wRect, false, sim.WindowShattered
                    ? new Color(0.32f, 0.38f, 0.48f, 0.55f)
                    : new Color(0.92f, 0.96f, 1.0f, 0.95f));
            }
            if (sim.WindowShattered)
            {
                foreach (var gp in sim.GlassParticles)
                {
                    var gc = ToPx(gp.X, gp.Y);
                    var poly = new Vector2[gp.Sides];
                    float rad = (float)gp.Size * Ppu * 0.52f;
                    for (int s = 0; s < gp.Sides; s++)
                    {
                        float a = (float)gp.Angle + s * MathF.Tau / gp.Sides;
                        poly[s] = gc + new Vector2(MathF.Cos(a), MathF.Sin(a)) * rad;
                    }
                    DrawColoredPolygon(poly, new Color(0.76f, 0.92f, 1.0f, (float)gp.Alpha));
                    DrawPolyline(poly.Append(poly[0]).ToArray(), new Color(1f, 1f, 1f, (float)gp.Alpha * 0.65f), 1.2f);
                }
            }
        }

        // 5. Elevated Villa gallery ledges (walnut wood + brass brackets in Kitchen/Library, riveted iron in Boiler, stone in Conservatory/Belfry)
        var ledgeTex = ArtCache.Get("fg_stone_ledge.png");
        foreach (var p in sim.Platforms)
        {
            if (p.Grounded) continue;
            if (useWoodArchitecture)
            {
                var tl = ToPx(p.MinX - 0.14, p.MaxY + 0.04);
                var br = ToPx(p.MaxX + 0.14, p.MinY - 0.14);
                var r = new Rect2(tl, br - tl);
                if (woodTex != null) DrawTextureRect(woodTex, r, true, new Color(0.84f, 0.66f, 0.50f));
                else DrawRect(r, new Color(0.32f, 0.21f, 0.13f));
                DrawRect(new Rect2(r.Position.X, r.Position.Y, r.Size.X, 5f), new Color(0.68f, 0.48f, 0.26f, 0.85f));
                DrawRect(r, new Color(0.18f, 0.11f, 0.07f), false, 2.0f);
                // Subtle brass corner brackets
                DrawRect(new Rect2(r.Position.X + 4, r.Position.Y + 4, 10, 6), new Color(0.82f, 0.64f, 0.30f, 0.88f));
                DrawRect(new Rect2(r.End.X - 14, r.Position.Y + 4, 10, 6), new Color(0.82f, 0.64f, 0.30f, 0.88f));
            }
            else if (useBoilerIron)
            {
                var tl = ToPx(p.MinX - 0.12, p.MaxY + 0.04);
                var br = ToPx(p.MaxX + 0.12, p.MinY - 0.14);
                var r = new Rect2(tl, br - tl);
                if (stoneTex != null) DrawTextureRect(stoneTex, r, true, new Color(0.54f, 0.50f, 0.52f));
                else DrawRect(r, new Color(0.24f, 0.24f, 0.28f));
                DrawRect(new Rect2(r.Position.X, r.Position.Y, r.Size.X, 5f), new Color(0.76f, 0.52f, 0.26f, 0.82f));
                DrawRect(r, new Color(0.16f, 0.12f, 0.10f), false, 2.0f);
                for (float rx = r.Position.X + 16; rx < r.End.X - 12; rx += 36)
                    DrawCircle(new Vector2(rx, r.Position.Y + r.Size.Y * 0.6f), 2.4f, new Color(0.80f, 0.60f, 0.32f));
            }
            else
            {
                var tl = ToPx(p.MinX - 0.30, p.MaxY + 0.16);
                var br = ToPx(p.MaxX + 0.30, p.MinY - 1.15);
                if (ledgeTex != null) DrawTextureRect(ledgeTex, new Rect2(tl, br - tl), false, Colors.White);
                else DrawRect(new Rect2(tl, br - tl), new Color(0.30f, 0.36f, 0.46f));
            }
        }

        // 6. Glowing arched Exit Gate on the right side!
        DrawExitGate(font);

        // 7. Anchored ectoplasm curtains with wrought-iron top & bottom brackets + dripping wisps!
        foreach (var cm in sim.Curtains)
        {
            DrawPolyMesh(cm, new Color(0.72f, 0.98f, 0.95f, 0.84f));
            DrawMeshBorder(cm, new Color(0.30f, 0.92f, 0.86f, 0.62f), 2.5f);
        }
        if (sim.CurtainAnchorBot.HasValue && sim.CurtainAnchorTop.HasValue)
        {
            DrawIronBracket(ToPx(sim.CurtainAnchorBot.Value.x, sim.CurtainAnchorBot.Value.y), isTop: false);
            DrawIronBracket(ToPx(sim.CurtainAnchorTop.Value.x, sim.CurtainAnchorTop.Value.y), isTop: true);
        }
        foreach (var dp in sim.DripParticles)
        {
            var pt = ToPx(dp.X, dp.Y);
            DrawCircle(pt, (float)dp.Radius * Ppu * 1.15f, new Color(0.45f, 0.98f, 0.92f, 0.82f));
        }

        // 8. Mirror Terrace Rune Lock
        if (sim.RuneLock != null) DrawRuneLock(sim.RuneLock);

        // 9. Contact drop shadows beneath Hero (scaled by jump height), blobs & pedestals
        float heroAlt = Math.Max(0f, (float)(sim.HeroY - (CourtyardCampaign.FloorY + 1.05)));
        float sScale = Math.Clamp(1f - heroAlt * 0.14f, 0.35f, 1f);
        DrawEllipseShadow(ToPx(sim.HeroX, CourtyardCampaign.FloorY + 0.04), 24f * sScale, 6.5f * sScale);
        foreach (var b in sim.SpringBlobs)
        {
            var bb = b.Mesh.ComputeBounds();
            DrawEllipseShadow(ToPx(bb.Center.x, CourtyardCampaign.FloorY + 0.04), (float)bb.Width * 24f, 7f);
        }

        // 10. Cute blinking Ecto-Spring soft bounce blobs!
        foreach (var b in sim.SpringBlobs)
        {
            DrawPolyMesh(b.Mesh, new Color(0.42f, 0.98f, 0.90f, 0.84f));
            DrawMeshBorder(b.Mesh, new Color(0.74f, 1.0f, 0.97f, 0.72f), 2.8f);
            var cb = b.Mesh.ComputeBounds();
            var cPx = ToPx(cb.Center.x, cb.Center.y);
            DrawCircle(cPx + new Vector2(-8, -10), 6.5f, new Color(0.95f, 1f, 1f, 0.36f));
            float look = sim.HeroX > cb.Center.x ? 2.2f : -2.2f;
            float blink = MathF.Sin((float)animClock * 1.8f + (cb.Center.x > 8 ? 1.2f : 0f)) > 0.96f ? 0.6f : 3.2f;
            DrawCircle(cPx + new Vector2(-7 + look, -1), blink, new Color(0.05f, 0.14f, 0.18f));
            DrawCircle(cPx + new Vector2(7 + look, -1), blink, new Color(0.05f, 0.14f, 0.18f));
            DrawCircle(cPx + new Vector2(-6 + look, -2.6f), 1.3f, Colors.White);
            DrawCircle(cPx + new Vector2(8 + look, -2.6f), 1.3f, Colors.White);
            // Tiny upward bounce chevron hint above spring pad
            float by = cPx.Y - (float)cb.Height * 24f - 8f + MathF.Sin((float)animClock * 4.5f) * 3.5f;
            DrawPolyline(new[] { new Vector2(cPx.X - 7, by + 5), new Vector2(cPx.X, by), new Vector2(cPx.X + 7, by + 5) },
                new Color(0.55f, 1.0f, 0.92f, 0.68f), 2.0f);
        }

        // 11. Collectible Lantern Shards
        foreach (var sh in sim.Shards)
        {
            if (sh.Collected) continue;
            var sp = ToPx(sh.X, sh.Y + Math.Sin(animClock * 3.0 + sh.Id) * 0.16);
            DrawCircle(sp, 18f, new Color(1.0f, 0.84f, 0.30f, 0.24f));
            var diamond = new[]
            {
                sp + new Vector2(0, -13), sp + new Vector2(9, 0),
                sp + new Vector2(0, 13), sp + new Vector2(-9, 0)
            };
            DrawColoredPolygon(diamond, new Color(1.0f, 0.90f, 0.44f));
            DrawPolyline(diamond.Append(diamond[0]).ToArray(), new Color(1f, 0.98f, 0.84f), 1.6f);
        }

        // 12. Wall-mounted brass sconce emitter
        if (sim.SconcePos.HasValue)
        {
            var sconceTex = ArtCache.Get("prop_brass_sconce.png");
            var sp = ToPx(sim.SconcePos.Value.x, sim.SconcePos.Value.y);
            if (sconceTex != null)
                DrawTextureRect(sconceTex, new Rect2(sp - new Vector2(28, 34), new Vector2(56, 68)), false);
            else
                DrawCircle(sp, 10f, new Color(1f, 0.84f, 0.34f));
        }

        // 13. Antique brass pedestal / chain-hung mirrors with trimmed cyan reflection glint!
        var mirrorTex = ArtCache.Get("prop_antique_mirror.png");
        foreach (var m in sim.Mirrors)
        {
            var seg = m.ToSegment();
            var a = ToPx(seg.A.x, seg.A.y);
            var b = ToPx(seg.B.x, seg.B.y);
            var mid = (a + b) * 0.5f;
            if (m.Hanging)
            {
                DrawBrassChain(mid, new Vector2(mid.X, 0));
                if (mirrorTex != null)
                    DrawTextureRect(mirrorTex, new Rect2(mid - new Vector2(36, 40), new Vector2(72, 76)), false);
            }
            else
            {
                DrawEllipseShadow(new Vector2(mid.X, floorTopY + 2f), 25f, 6.5f);
                if (mirrorTex != null)
                    DrawTextureRect(mirrorTex, new Rect2(mid.X - 38, mid.Y - 40, 76, floorTopY - mid.Y + 46), false);
            }
            // Subtle silver-cyan glint trimmed cleanly inside oval brass frame (middle 52%)
            DrawLine(mid.Lerp(a, 0.52f), mid.Lerp(b, 0.52f), new Color(0.72f, 0.96f, 1.0f, 0.72f), 2.5f);
            DrawLine(mid.Lerp(a, 0.52f), mid.Lerp(b, 0.52f), new Color(1f, 1f, 1f, 0.88f), 1.0f);

            // Contextual diegetic key badge when Hero stands close enough to rotate!
            if (m.Rotatable && Math.Abs(sim.HeroX - m.Center.x) < 4.8 && !captureLock)
            {
                DrawRect(new Rect2(mid.X - 36, mid.Y - 68, 72, 22), new Color(0.05f, 0.08f, 0.16f, 0.84f));
                DrawString(font, new Vector2(mid.X - 28, mid.Y - 52), "[E] Tilt", fontSize: 12, modulate: new Color(1f, 0.92f, 0.54f));
            }
        }

        // 14. Triple-layer golden mirror beam + bright sparkling impact flare hitting walls/runes/shields!
        foreach (var pl in sim.LastBeam.Segments)
        {
            var pts = pl.Vertices.Select(p => ToPx(Math.Clamp(p.x, 0.78, 27.22), Math.Clamp(p.y, CourtyardCampaign.FloorY, CourtyardCampaign.Height - 0.5))).ToArray();
            if (pts.Length >= 2)
            {
                DrawPolyline(pts, new Color(1.0f, 0.72f, 0.16f, 0.28f), 13f);
                DrawPolyline(pts, new Color(1.0f, 0.90f, 0.42f, 0.78f), 4.6f);
                DrawPolyline(pts, new Color(1.0f, 0.99f, 0.88f), 1.8f);
            }
        }
        if (sim.BeamEndPoint.HasValue)
        {
            var ep = ToPx(Math.Clamp(sim.BeamEndPoint.Value.x, 0.78, 27.22), Math.Clamp(sim.BeamEndPoint.Value.y, CourtyardCampaign.FloorY, CourtyardCampaign.Height - 0.5));
            float pulse = 1f + 0.22f * MathF.Sin((float)animClock * 16f);
            DrawCircle(ep, 16f * pulse, new Color(1.0f, 0.86f, 0.36f, 0.30f));
            DrawCircle(ep, 7.5f * pulse, new Color(1.0f, 0.96f, 0.70f, 0.82f));
            DrawLine(ep + new Vector2(-12, 0), ep + new Vector2(12, 0), new Color(1f, 0.98f, 0.86f, 0.85f), 1.8f);
            DrawLine(ep + new Vector2(0, -12), ep + new Vector2(0, 12), new Color(1f, 0.98f, 0.86f, 0.85f), 1.8f);
        }

        // 15. Golden Salt Seal rune rings (Arrangement2d + GraphCells2d!)
        foreach (var sm in sim.SealMeshes)
        {
            var cb = sm.ComputeBounds();
            var cPx = ToPx(cb.Center.x, cb.Center.y);
            float rad = (float)Math.Max(cb.Width, cb.Height) * 0.5f * Ppu;
            DrawArc(cPx, rad, 0, MathF.Tau, 48, new Color(1.0f, 0.78f, 0.22f, 0.32f), 9f);
            DrawArc(cPx, rad, 0, MathF.Tau, 48, new Color(1.0f, 0.95f, 0.58f, 0.94f), 2.5f);
            DrawArc(cPx, rad * 0.83f, (float)animClock, (float)animClock + MathF.Tau * 0.9f, 36, new Color(1.0f, 0.88f, 0.42f, 0.62f), 1.5f);
            for (int k = 0; k < 6; k++)
            {
                float ang = (float)animClock * 0.8f + k * MathF.Tau / 6f;
                DrawCircle(cPx + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * rad, 3.6f, new Color(1f, 0.96f, 0.72f));
            }
        }

        // 16. Boss Dustwick (1.5)
        if (sim.BossActive)
        {
            var bp = ToPx(sim.BossX, sim.BossY);
            if (sim.BossShielded)
                DrawArc(bp, 76f, 0, MathF.Tau, 40, new Color(0.55f, 0.84f, 1.0f, 0.52f), 3.4f);
            if (sim.BossTelegraphTimer > 0)
                DrawArc(bp, 88f + MathF.Sin((float)animClock * 18f) * 8f, 0, MathF.Tau, 36, new Color(1.0f, 0.34f, 0.48f, 0.88f), 4.0f);
            if (sim.BossStunned)
            {
                DrawArc(bp, 72f, 0, MathF.Tau, 32, new Color(1.0f, 0.88f, 0.32f, 0.82f), 2.8f);
                DrawString(font, bp + new Vector2(-42, -88), "STUNNED!", fontSize: 15, modulate: new Color(1f, 0.92f, 0.42f));
            }
            var dustTex = ArtCache.Get("ghost_dustwick.png");
            if (dustTex != null)
            {
                var tint = sim.BossHitFlash > 0 ? new Color(1.16f, 1.12f, 1.02f) : Colors.White;
                bool flip = sim.HeroX < sim.BossX;
                float bw = 132f, bh = 148f;
                DrawSetTransform(bp, 0f, new Vector2(flip ? -1f : 1f, 1f));
                DrawTextureRect(dustTex, new Rect2(-bw * 0.5f, -bh * 0.5f, bw, bh), false, tint);
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }
        }

        // 17. Animated multi-pose Hero sprite with squash & stretch!
        DrawAnimatedHero();

        // 18. Bolts, Dust Puffs & Floating Fireflies
        foreach (var blt in sim.Bolts)
        {
            var pt = ToPx(blt.X, blt.Y);
            var col = blt.Player ? new Color(1f, 0.90f, 0.38f) : new Color(0.68f, 0.42f, 1.0f);
            DrawCircle(pt, 12f, new Color(col.R, col.G, col.B, 0.30f));
            DrawCircle(pt, 6f, col);
        }
        foreach (var d in sim.Dust)
        {
            var pt = ToPx(d.X, d.Y);
            var col = d.Kind switch
            {
                "gold" => new Color(1f, 0.90f, 0.40f),
                "teal" => new Color(0.42f, 0.98f, 0.88f),
                "rose" => new Color(1f, 0.42f, 0.56f),
                _ => new Color(0.78f, 0.84f, 0.92f)
            };
            float r = d.Kind == "dust" ? 4.8f : 3.4f;
            DrawCircle(pt, r, new Color(col.R, col.G, col.B, (float)Math.Clamp(d.Life * 1.8, 0, 0.85)));
        }
        foreach (var f in Fireflies)
        {
            float fx = (f.X + (float)animClock * 11f) % 1280f;
            float fy = f.Y + MathF.Sin((float)animClock * 1.3f + f.Ph) * 14f;
            float a = 0.28f + 0.34f * MathF.Sin((float)animClock * 2.3f + f.Ph);
            DrawCircle(new Vector2(fx, fy), f.R * 2.2f, new Color(1f, 0.92f, 0.52f, a * 0.22f));
            DrawCircle(new Vector2(fx, fy), f.R, new Color(1f, 0.92f, 0.52f, a));
        }

        // 19. Freehand chalk/slash preview stroke
        if (drawing && drawPts.Count >= 2)
        {
            var dPts = drawPts.Select(p => ToPx(p.x, p.y)).ToArray();
            DrawPolyline(dPts, drawSlashMode ? new Color(0.42f, 0.98f, 0.88f) : new Color(1f, 0.90f, 0.38f), 3.4f);
        }

        // 20. Subtle Ori framing vignette
        DrawRect(new Rect2(0, 0, vp.X, 16), new Color(0.02f, 0.03f, 0.07f, 0.55f));
        DrawRect(new Rect2(0, vp.Y - 16, vp.X, 16), new Color(0.02f, 0.03f, 0.07f, 0.55f));

        // 21. Optional Dev Oracle HUD ([F3] / [Tab] — OFF by default)
        if (showDebug)
        {
            DrawRect(new Rect2(16, 56, 360, 44), new Color(0.04f, 0.06f, 0.14f, 0.88f));
            DrawString(font, new Vector2(24, 74), $"DEV · Room {(int)sim.Room + 1}/5 · Cuts {sim.CutsPerformed} · RelErr {sim.LastCutRelErr:E1}", fontSize: 11, modulate: new Color(0.45f, 0.96f, 0.88f));
            DrawString(font, new Vector2(24, 90), $"Flips {sim.TotalFlippedTris} · Blobs {sim.SpringBlobs.Count} · Seals {sim.SealsCast}", fontSize: 11, modulate: new Color(0.86f, 0.92f, 0.98f));
        }

        // 22. Minimal diegetic top bar
        DrawHud(vp, font);

        // 23. Room transition fade
        if (roomFade > 0.01)
            DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.02f, 0.03f, 0.07f, (float)roomFade));

        // 24. Pause Menu ([Esc]) or Victory Celebration Card
        if (paused) DrawPauseMenu(vp, font);
        else if (sim.CampaignVictory) DrawVictoryModal(vp, font);
    }

    private void DrawAnimatedHero()
    {
        if (sim.InvulnTimer > 0 && ((int)(animClock * 18) % 2 == 0)) return;
        string sprite = sim.HeroSlashing || !sim.HeroOnGround
            ? "hero_lighter_action.png"
            : Math.Abs(sim.HeroVx) > 0.55
                ? (((int)(animClock * 8) % 2 == 0) ? "hero_lighter_run.png" : "hero_lighter_idle.png")
                : "hero_lighter_idle.png";

        var tex = ArtCache.Get(sprite) ?? ArtCache.Get("skin_lighter.png");
        if (tex == null) return;

        var hp = ToPx(sim.HeroX, sim.HeroY);
        float bob = sim.HeroOnGround && Math.Abs(sim.HeroVx) < 0.2 ? MathF.Sin((float)animClock * 3.5f) * 2.5f : 0f;
        float sx = (float)sim.SquashX * (sim.HeroFacing < 0 ? -1f : 1f);
        float sy = (float)sim.SquashY;
        const float w = 78f, h = 98f;
        DrawSetTransform(hp + new Vector2(0, bob), 0f, new Vector2(sx, sy));
        DrawTextureRect(tex, new Rect2(-w * 0.5f, -h * 0.5f - 2f, w, h), false);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void DrawExitGate(Font font)
    {
        var gp = ToPx(sim.ExitGateX, sim.ExitGateY);
        float gw = 74f, gh = 92f;
        var rect = new Rect2(gp.X - gw * 0.5f, gp.Y - gh, gw, gh);
        var archCenter = new Vector2(gp.X, rect.Position.Y);

        // Gothic stone arch cap + columns
        var archPts = new Vector2[17];
        for (int i = 0; i <= 16; i++)
        {
            float a = MathF.PI + (MathF.PI * i / 16f);
            archPts[i] = archCenter + new Vector2(MathF.Cos(a) * (gw * 0.5f + 9f), MathF.Sin(a) * 34f);
        }
        DrawColoredPolygon(archPts, new Color(0.24f, 0.30f, 0.40f));
        DrawPolyline(archPts, new Color(0.46f, 0.56f, 0.68f, 0.72f), 2.0f);

        // Inner arched doorway fill
        var innerPts = new Vector2[17];
        for (int i = 0; i <= 16; i++)
        {
            float a = MathF.PI + (MathF.PI * i / 16f);
            innerPts[i] = archCenter + new Vector2(MathF.Cos(a) * (gw * 0.5f - 2f), MathF.Sin(a) * 24f);
        }
        var doorCol = sim.RoomExitOpen ? new Color(0.96f, 0.78f, 0.32f, 0.28f) : new Color(0.08f, 0.12f, 0.20f, 0.90f);
        DrawColoredPolygon(innerPts, doorCol);
        DrawRect(rect, doorCol);
        DrawRect(new Rect2(rect.Position.X - 9, rect.Position.Y, 9, gh), new Color(0.26f, 0.32f, 0.42f));
        DrawRect(new Rect2(rect.End.X, rect.Position.Y, 9, gh), new Color(0.26f, 0.32f, 0.42f));

        if (sim.RoomExitOpen)
        {
            DrawArc(new Vector2(gp.X, gp.Y - gh * 0.56f), 22f, 0, MathF.Tau, 24, new Color(1.0f, 0.90f, 0.44f, 0.78f), 2.2f);
            float pulse = MathF.Sin((float)animClock * 4.5f) * 3f;
            DrawString(font, new Vector2(gp.X - 24, rect.Position.Y - 40 + pulse), "NEXT →", fontSize: 12, modulate: new Color(1f, 0.92f, 0.52f));
        }
        else
        {
            for (int i = -1; i <= 1; i++)
                DrawLine(new Vector2(gp.X + i * 16f, rect.Position.Y - 12), new Vector2(gp.X + i * 16f, gp.Y), new Color(0.45f, 0.54f, 0.68f, 0.85f), 2.8f);
            DrawCircle(new Vector2(gp.X, gp.Y - gh * 0.5f), 10f, new Color(0.16f, 0.24f, 0.38f));
            DrawArc(new Vector2(gp.X, gp.Y - gh * 0.5f), 10f, 0, MathF.Tau, 20, new Color(0.46f, 0.78f, 0.96f, 0.78f), 2.0f);
        }
    }

    private void DrawIronBracket(Vector2 p, bool isTop)
    {
        float y = isTop ? p.Y - 10f : p.Y - 4f;
        DrawRect(new Rect2(p.X - 54f, y, 108f, 14f), new Color(0.16f, 0.18f, 0.24f));
        DrawRect(new Rect2(p.X - 54f, y, 108f, 14f), new Color(0.48f, 0.52f, 0.60f, 0.75f), false, 1.5f);
        foreach (float ox in new[] { -40f, 0f, 40f })
            DrawCircle(new Vector2(p.X + ox, y + 7f), 2.6f, new Color(0.76f, 0.78f, 0.84f));
    }

    private void DrawBrassChain(Vector2 start, Vector2 end)
    {
        float len = start.DistanceTo(end);
        int links = Math.Max(2, (int)(len / 14f));
        for (int i = 0; i < links; i++)
        {
            var p = start.Lerp(end, (i + 0.5f) / links);
            float w = i % 2 == 0 ? 5f : 2.5f;
            DrawArc(p, w, 0, MathF.Tau, 10, new Color(0.68f, 0.52f, 0.24f, 0.92f), 2.2f);
        }
    }

    private void DrawRuneLock(CourtyardRuneLock rl)
    {
        var cp = ToPx(rl.X, rl.Y);
        float rad = (float)rl.Radius * Ppu * 0.72f;
        DrawCircle(cp, rad + 8f, new Color(0.05f, 0.08f, 0.16f, 0.78f));
        DrawArc(cp, rad, 0, MathF.Tau, 32, new Color(0.36f, 0.54f, 0.74f, 0.75f), 4.0f);
        if (rl.Charge > 0.01)
            DrawArc(cp, rad, -MathF.PI * 0.5f, -MathF.PI * 0.5f + MathF.Tau * (float)rl.Charge, 32,
                rl.Unlocked ? new Color(1.0f, 0.90f, 0.42f) : new Color(0.45f, 0.96f, 0.92f), 5.0f);
        var coreCol = rl.Unlocked ? new Color(1.0f, 0.92f, 0.44f) : (sim.RuneHitThisTick ? new Color(0.75f, 1.0f, 0.98f) : new Color(0.38f, 0.70f, 0.88f));
        for (int k = 0; k < 4; k++)
        {
            float a = (float)animClock * (rl.Unlocked ? 1.5f : 0.4f) + k * MathF.PI * 0.5f;
            DrawLine(cp + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 8f, cp + new Vector2(MathF.Cos(a), MathF.Sin(a)) * (rad - 8f), coreCol, 2.2f);
        }
    }

    private void DrawHud(Vector2 vp, Font font)
    {
        DrawRect(new Rect2(0, 0, vp.X, 46), new Color(0.04f, 0.055f, 0.11f, 0.86f));
        DrawString(font, new Vector2(18, 29), sim.RoomTitle, fontSize: 17, modulate: new Color(1f, 0.94f, 0.72f));

        // Hero Hearts
        for (int h = 0; h < 4; h++)
        {
            var col = h < sim.HeroHearts ? new Color(1.0f, 0.44f, 0.56f) : new Color(0.24f, 0.26f, 0.36f);
            DrawCircle(new Vector2(288 + h * 18, 24), 5.5f, col);
        }

        // Lantern Shards
        DrawString(font, new Vector2(374, 29), $"◆ {sim.TotalCollected}", fontSize: 14, modulate: new Color(1f, 0.90f, 0.44f));

        // Boss HP bar in Room 1.5
        if (sim.BossActive)
        {
            DrawRect(new Rect2(436, 17, 160, 12), new Color(0.08f, 0.10f, 0.18f));
            float pct = Math.Clamp(sim.BossHp / (float)sim.BossMaxHp, 0f, 1f);
            DrawRect(new Rect2(436, 17, 160 * pct, 12), sim.BossStunned ? new Color(1f, 0.88f, 0.30f) : new Color(0.42f, 0.88f, 0.94f));
            DrawString(font, new Vector2(604, 29), $"{sim.BossHp}/{sim.BossMaxHp}", fontSize: 12, modulate: Colors.White);
        }
        else
        {
            DrawString(font, new Vector2(434, 29), sim.RoomHint, fontSize: 13, modulate: new Color(0.84f, 0.92f, 0.98f));
        }

        DrawString(font, new Vector2(vp.X - 188, 29), "[F3] Debug  [Esc] Pause", fontSize: 12, modulate: new Color(0.68f, 0.78f, 0.92f));
    }

    private void DrawPauseMenu(Vector2 vp, Font font)
    {
        DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.02f, 0.04f, 0.08f, 0.72f));
        DrawRect(new Rect2(436, 166, 408, 370), new Color(0.07f, 0.10f, 0.18f, 0.96f));
        DrawRect(new Rect2(436, 166, 408, 370), new Color(0.95f, 0.80f, 0.40f, 0.85f), false, 2.5f);
        DrawString(font, new Vector2(582, 206), "PAUSED", fontSize: 28, modulate: new Color(1f, 0.92f, 0.62f));

        for (int i = 0; i < PauseItems.Length; i++)
        {
            var r = PauseItemRect(i);
            bool sel = i == pauseSelection;
            DrawRect(r, sel ? new Color(0.22f, 0.28f, 0.44f) : new Color(0.11f, 0.14f, 0.24f));
            DrawRect(r, sel ? new Color(1f, 0.88f, 0.44f) : new Color(0.32f, 0.38f, 0.52f), false, sel ? 2.5f : 1.0f);
            string label = i switch
            {
                2 => audioMuted ? "Audio: OFF  (Click to Enable)" : "Audio: ON   (Click to Mute)",
                3 => showDebug ? "Dev Oracles [F3]: ON" : "Dev Oracles [F3]: OFF",
                _ => PauseItems[i]
            };
            DrawString(font, r.Position + new Vector2(22, 28), label, fontSize: 16, modulate: sel ? Colors.White : new Color(0.84f, 0.90f, 0.96f));
        }
    }

    private void DrawVictoryModal(Vector2 vp, Font font)
    {
        DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.03f, 0.05f, 0.10f, 0.68f));
        DrawRect(new Rect2(370, 178, 540, 344), new Color(0.08f, 0.11f, 0.20f, 0.96f));
        DrawRect(new Rect2(370, 178, 540, 344), new Color(1f, 0.86f, 0.36f), false, 3.0f);
        DrawString(font, new Vector2(492, 232), "VILLA CLEARED!", fontSize: 32, modulate: new Color(1f, 0.92f, 0.54f));
        DrawString(font, new Vector2(480, 270), "Dustwick sealed inside Lantern Lane Manor!", fontSize: 15, modulate: new Color(0.76f, 0.94f, 0.98f));

        DrawString(font, new Vector2(458, 326), $"Time:  {(int)runClock / 60:00}:{(int)runClock % 60:00}", fontSize: 18, modulate: Colors.White);
        DrawString(font, new Vector2(458, 360), $"Lantern Shards:  {sim.TotalCollected}", fontSize: 18, modulate: new Color(1f, 0.90f, 0.44f));
        DrawString(font, new Vector2(458, 394), $"Salt Seals Cast:  {sim.SealsCast}", fontSize: 18, modulate: new Color(0.56f, 0.96f, 0.88f));

        string[] btns = { "Play Again", "Return to Title" };
        for (int i = 0; i < 2; i++)
        {
            var r = VictoryBtnRect(i);
            bool sel = i == victorySelection;
            DrawRect(r, sel ? new Color(0.24f, 0.32f, 0.48f) : new Color(0.12f, 0.16f, 0.26f));
            DrawRect(r, sel ? new Color(1f, 0.88f, 0.40f) : new Color(0.38f, 0.44f, 0.58f), false, 2.2f);
            DrawString(font, r.Position + new Vector2(46, 30), btns[i], fontSize: 16, modulate: Colors.White);
        }
    }

    private void DrawEllipseShadow(Vector2 center, float rx, float ry)
    {
        var pts = new Vector2[16];
        for (int i = 0; i < 16; i++)
        {
            float a = i * MathF.Tau / 16f;
            pts[i] = center + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry);
        }
        DrawColoredPolygon(pts, new Color(0.02f, 0.03f, 0.07f, 0.46f));
    }

    private void DrawPolyMesh(PolyMesh2d m, Color tint)
    {
        var tex = MaterialTex(m.Material);
        for (int i = 0; i < m.Triangles.Length; i++)
        {
            var t = m.Triangles[i];
            var pts = new[]
            {
                ToPx(m.Positions[t.a].x, m.Positions[t.a].y),
                ToPx(m.Positions[t.b].x, m.Positions[t.b].y),
                ToPx(m.Positions[t.c].x, m.Positions[t.c].y)
            };
            if (tex != null)
            {
                var uvs = new[]
                {
                    new Vector2((float)(m.Positions[t.a].x / m.TileSize), (float)(m.Positions[t.a].y / m.TileSize)),
                    new Vector2((float)(m.Positions[t.b].x / m.TileSize), (float)(m.Positions[t.b].y / m.TileSize)),
                    new Vector2((float)(m.Positions[t.c].x / m.TileSize), (float)(m.Positions[t.c].y / m.TileSize))
                };
                DrawPolygon(pts, new[] { tint, tint, tint }, uvs, tex);
            }
            else DrawColoredPolygon(pts, tint);

            if (showDebug)
            {
                var wc = new Color(0.75f, 0.94f, 1.0f, 0.28f);
                DrawLine(pts[0], pts[1], wc, 1f);
                DrawLine(pts[1], pts[2], wc, 1f);
                DrawLine(pts[2], pts[0], wc, 1f);
            }
        }
    }

    private void DrawMeshBorder(PolyMesh2d m, Color col, float width)
    {
        foreach (var e in m.BoundaryEdges)
        {
            var a = ToPx(m.Positions[e.A].x, m.Positions[e.A].y);
            var b = ToPx(m.Positions[e.B].x, m.Positions[e.B].y);
            if (e.IsCutEdge)
            {
                DrawLine(a, b, new Color(0.32f, 0.96f, 0.88f, 0.38f), 6.2f);
                DrawLine(a, b, new Color(0.90f, 1.0f, 0.98f, 0.92f), 2.0f);
            }
            else DrawLine(a, b, col, width);
        }
    }
}
