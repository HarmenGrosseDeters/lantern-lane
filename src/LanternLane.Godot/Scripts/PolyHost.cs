using Godot;
using g3;
using LanternLane.Poly.Core;

namespace LanternLane.Godot;

/// <summary>
/// Ori-inspired flagship Godot 4.8 stage for Game III (Polygonal Arena — LanternLane.Poly.Core).
/// Combines calm atmospheric parallax backdrops + drifting fog shader, grounded mossy stone pillars
/// &amp; ornate ledges, Gothic arched stained-glass frame, brass wall sconce beam emitter, ornate pedestal mirrors,
/// soft additive VisibilityLight2d shader, cute glowing soft blobs with eyes, ornate chalk rune Salt Seal,
/// and a real telegraph -> shield-break -> stunned-punish combat loop!
/// Press [F3] or [Tab] to toggle engineering overlays (wireframe, Floater 2003 MVC cage, raw oracles).
/// </summary>
public partial class PolyHost : Node2D
{
    private const double FixedDt = 1.0 / 60.0;
    private const float Ppu = 45.7f;
    private const float ViewH = 720f;

    private PolyPlatformerSimulation sim = null!;
    private GameCamera2d cam = null!;
    private AudioSynth audio = null!;
    private PointLight2D heroLight = null!;
    private PointLight2D sconceLight = null!;
    private PointLight2D bossLight = null!;
    private Polygon2D lightFanNode = null!;
    private ShaderMaterial lightFanMat = null!;
    private ColorRect fogRect = null!;
    private Action? onBackToLauncher;

    // Gameplay combat-loop state layered cleanly over the deterministic core
    private bool shieldActive = true;
    private double stunTimer;
    private double telegraphTimer;
    private double phaseClock;
    private string statusBanner = "Carve the ectoplasm to free the lantern beam!";
    private double bannerTimer = 3.5;

    public bool LockCamera { get; set; }
    private bool showDebug;
    private double accumulator;
    private readonly Dictionary<Key, bool> prevKeys = new();
    private bool qJump, qDash, qPulse, qCut, qShatter;

    private bool drawing;
    private bool drawSlashMode;
    private readonly List<Vector2d> drawPts = new();

    private static readonly (float X, float Y, float R, float Ph)[] Fireflies = Enumerable.Range(0, 28)
        .Select(i => (45f + (i * 97f) % 1190f, 80f + (i * 61f) % 520f, 1.8f + (i % 3) * 0.9f, i * 0.63f))
        .ToArray();

    public void Init(AudioSynth sharedAudio, Action backToLauncher)
    {
        audio = sharedAudio;
        onBackToLauncher = backToLauncher;
    }

    public override void _Ready()
    {
        TextureRepeat = TextureRepeatEnum.Enabled;
        sim = new PolyPlatformerSimulation(1.0, PolyAct.Dustwick);

        cam = new GameCamera2d { TargetPos = new Vector2(640, 360) };
        AddChild(cam);
        cam.MakeCurrent();

        // Atmospheric drifting fog plane behind foreground geometry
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

        // Soft radial additive VisibilityLight2d polygon node (zero hard flat grey polygon edge!)
        var lightShader = GD.Load<Shader>("res://Shaders/soft_light_fan.gdshader");
        lightFanMat = new ShaderMaterial { Shader = lightShader };
        lightFanNode = new Polygon2D
        {
            ZIndex = 1,
            Material = lightFanMat
        };
        AddChild(lightFanNode);

        heroLight = MakeLight(new Color(1.0f, 0.85f, 0.45f), 0.34f, 1.8f);
        sconceLight = MakeLight(new Color(1.0f, 0.72f, 0.28f), 0.46f, 1.35f);
        bossLight = MakeLight(new Color(0.55f, 0.88f, 0.98f), 0.26f, 1.9f);
        AddChild(heroLight); AddChild(sconceLight); AddChild(bossLight);
    }

    private static PointLight2D MakeLight(Color col, float energy, float scale) => new()
    {
        Texture = ArtCache.GetRadialLight(),
        Color = col,
        Energy = energy,
        TextureScale = scale,
        BlendMode = Light2D.BlendModeEnum.Add
    };

    public void SetupCapturePose(PolyAct act)
    {
        LockCamera = true;
        showDebug = false; // Beauty shot mode!
        sim.LoadAct(act);
        shieldActive = act != PolyAct.Dustwick;
        stunTimer = act == PolyAct.Dustwick ? 3.5 : 0.0;
        telegraphTimer = act == PolyAct.Hushmire ? 0.6 : 0.0;

        sim.DemoClearAllBlockers();
        if (act == PolyAct.Dustwick)
        {
            sim.CastSaltSealAtBoss();
            statusBanner = "SHIELD BREAK — Dustwick stunned! Sketch a Salt Seal!";
        }
        else if (act == PolyAct.Hushmire)
        {
            statusBanner = "Double-mirror beam active — break Hushmire's mist shield!";
        }
        else
        {
            var pts = new List<Vector2d>();
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI * 2.0 * i / 10.0;
                double r = 2.25 + (i % 2 == 0 ? 0.18 : -0.14);
                pts.Add(new Vector2d(sim.BossX + Math.Cos(a) * r, sim.BossY + Math.Sin(a) * r));
            }
            sim.DrawSealFromStroke(pts);
            statusBanner = "Freehand Salt Seal cast! -4 HP Critical!";
        }
        for (int i = 0; i < 22; i++) sim.Step(default);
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
                    int cells = sim.DrawSealFromStroke(drawPts);
                    if (cells > 0) statusBanner = stunTimer > 0 ? "CRITICAL SEAL! -4 HP!" : $"Salt Seal closed ({cells} cell)!";
                    bannerTimer = 2.4;
                }
                else if (drawSlashMode && drawPts.Count == 1)
                    sim.DrawSlash(wp, wp + new Vector2d(0.05, 0.05), 1.05);
                drawPts.Clear();
            }
        }
        else if (@event is InputEventMouseMotion mm && drawing)
        {
            var wp = PxToWorld(mm.Position);
            if (drawPts.Count == 0 || (wp - drawPts[^1]).Length > 0.25)
            {
                drawPts.Add(wp);
                if (drawSlashMode && drawPts.Count >= 2)
                    sim.DrawSlash(drawPts[^2], wp, 1.05);
            }
        }
    }

    public override void _Process(double delta)
    {
        double dt = Math.Min(delta, 0.05);
        phaseClock += dt;
        if (bannerTimer > 0) bannerTimer -= dt;

        if (Pressed(Key.Escape)) { onBackToLauncher?.Invoke(); return; }
        if (Pressed(Key.Key1)) { sim.LoadAct(PolyAct.Dustwick); ResetLoopState("Act I · Carve ectoplasm to free the sconce beam!"); }
        if (Pressed(Key.Key2)) { sim.LoadAct(PolyAct.Hushmire); ResetLoopState("Act II · Carve both pillars for the Z-mirror bank shot!"); }
        if (Pressed(Key.Key3)) { sim.LoadAct(PolyAct.Frostbell); ResetLoopState("Act III · Break the prism shield & draw a Salt Seal!"); }
        if (Pressed(Key.R)) { sim.Reset(); ResetLoopState("Arena reset — carve the wall & free the beam!"); }
        if (Pressed(Key.Tab) || Pressed(Key.F3)) showDebug = !showDebug;
        if (Pressed(Key.V)) sim.ToggleBlobMergeSplit();
        if (Pressed(Key.E)) sim.CastSaltSealAtBoss();
        if (Pressed(Key.C)) sim.DemoClearAllBlockers();

        qJump |= Pressed(Key.Space) || Pressed(Key.W);
        qDash |= Pressed(Key.Shift);
        qPulse |= Pressed(Key.F);
        qCut |= Pressed(Key.X);
        qShatter |= Pressed(Key.G);

        double mv = (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right) ? 1.0 : 0.0)
                  - (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left) ? 1.0 : 0.0);
        bool jumpHeld = Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.W);

        accumulator = Math.Min(0.1, accumulator + dt);
        while (accumulator >= FixedDt)
        {
            sim.Step(new PolyInput(mv, jumpHeld, qJump, qDash, qPulse, qCut, qShatter));
            qJump = qDash = qPulse = qCut = qShatter = false;
            accumulator -= FixedDt;
        }

        // Combat loop: reflected lantern beam breaks spectral shield & stuns boss for Seal punish!
        if (shieldActive && sim.LastBeam.HitBoss)
        {
            shieldActive = false;
            stunTimer = 4.2;
            statusBanner = $"SHIELD BREAK! {sim.BossName} stunned — circle to Seal!";
            bannerTimer = 3.2;
            audio?.PlayForEvent("shatter");
            if (!LockCamera) cam.AddTrauma(0.5f);
        }
        else if (stunTimer > 0)
        {
            stunTimer -= dt;
            if (stunTimer <= 0) { shieldActive = true; telegraphTimer = 1.1; }
        }
        else if (!sim.Victory && Math.Sin(phaseClock * 1.1) > 0.85)
        {
            telegraphTimer = Math.Max(telegraphTimer, 0.55);
        }
        else telegraphTimer = Math.Max(0, telegraphTimer - dt);

        foreach (var ev in sim.PendingSfx) audio?.PlayForEvent(ev.Kind);
        sim.PendingSfx.Clear();
        if (!LockCamera && sim.ShakeIntensity > 0.05) cam.AddTrauma((float)Math.Min(0.4, sim.ShakeIntensity * 0.45));
        SyncLights();
        QueueRedraw();
    }

    private void ResetLoopState(string msg)
    {
        shieldActive = true;
        stunTimer = 0;
        telegraphTimer = 0;
        statusBanner = msg;
        bannerTimer = 3.2;
    }

    private void SyncLights()
    {
        heroLight.Position = ToPx(sim.HeroX, sim.HeroY);
        sconceLight.Position = ToPx(sim.BeamOrigin.x, sim.BeamOrigin.y);
        sconceLight.Energy = 0.42f + 0.08f * MathF.Sin((float)phaseClock * 7.5f);
        bossLight.Position = ToPx(sim.BossX, sim.BossY);
        bossLight.Color = stunTimer > 0 ? new Color(1.0f, 0.84f, 0.30f) : new Color(0.52f, 0.88f, 1.0f);

        if (sim.HeroLight != null && sim.HeroLight.Ring.Length >= 3)
        {
            var pts = sim.HeroLight.Ring.Select(p => ToPx(Math.Clamp(p.x, 0.8, 27.2), Math.Clamp(p.y, 1.5, 13.8))).ToArray();
            lightFanNode.Polygon = pts;
            lightFanMat.SetShaderParameter("origin_px", ToPx(sim.HeroLight.Origin.x, sim.HeroLight.Origin.y));
            lightFanMat.SetShaderParameter("radius_px", (float)sim.HeroLight.Radius * Ppu);
            lightFanMat.SetShaderParameter("light_color", sim.CurrentAct == PolyAct.Hushmire
                ? new Color(0.68f, 0.62f, 1.0f, 0.24f)
                : sim.CurrentAct == PolyAct.Frostbell
                    ? new Color(0.56f, 0.90f, 1.0f, 0.24f)
                    : new Color(1.0f, 0.84f, 0.44f, 0.28f));
        }
    }

    private Vector2 ToPx(double wx, double wy) => new((float)wx * Ppu, ViewH - 22f - (float)wy * Ppu);
    private Vector2d PxToWorld(Vector2 px) => new(px.X / Ppu, (ViewH - 22f - px.Y) / Ppu);

    private Texture2D? MaterialTex(PolyMaterial mat) => mat switch
    {
        PolyMaterial.Stone => ArtCache.Get("mat_stone.jpg"),
        PolyMaterial.Ectoplasm => ArtCache.Get("mat_ectoplasm.jpg"),
        PolyMaterial.Glass => ArtCache.Get("mat_glass.jpg"),
        PolyMaterial.Wood => ArtCache.Get("mat_wood.jpg"),
        PolyMaterial.Ice => ArtCache.Get("mat_ice.jpg"),
        PolyMaterial.SkinLighter => ArtCache.Get("skin_lighter.png"),
        PolyMaterial.SkinDustwick => ArtCache.Get("ghost_dustwick.png"),
        PolyMaterial.SkinHushmire => ArtCache.Get("ghost_hushmire.png"),
        PolyMaterial.SkinFrostbell => ArtCache.Get("ghost_frostbell.png"),
        _ => null
    };

    public override void _Draw()
    {
        var vp = GetViewportRect().Size;
        var font = ArtCache.GetFont();

        // 1. Calm Ori-inspired far atmospheric backdrop!
        string bgFile = sim.CurrentAct switch
        {
            PolyAct.Hushmire => "bg_conservatory.jpg",
            PolyAct.Frostbell => "bg_belfry.jpg",
            _ => "bg_courtyard_ori.jpg"
        };
        var bg = ArtCache.Get(bgFile);
        if (bg != null) DrawTextureRect(bg, new Rect2(0, 0, vp.X, vp.Y), false, new Color(0.76f, 0.82f, 0.94f));
        else DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.05f, 0.08f, 0.16f));

        // Soft vertical atmospheric indigo mist fading background down toward floor
        var mistCol = sim.CurrentAct == PolyAct.Hushmire
            ? new Color(0.08f, 0.14f, 0.22f, 0.42f)
            : new Color(0.04f, 0.07f, 0.14f, 0.26f);
        DrawRect(new Rect2(0, 0, vp.X, vp.Y), mistCol);

        // 2. Grounded carved stone support pillars anchored to floor UNDER every platform ledge!
        var pillarTex = ArtCache.Get("fg_stone_pillar.png");
        float floorTopY = ToPx(0, 1.5).Y;
        for (int i = 3; i < sim.Terrain.Count; i++)
        {
            var b = sim.Terrain[i].ComputeBounds();
            var topL = ToPx(b.Min.x + 0.55, b.Min.y + 0.15);
            var topR = ToPx(b.Max.x - 0.55, b.Min.y + 0.15);
            foreach (float px in new[] { topL.X, topR.X })
            {
                float h = Math.Max(40f, floorTopY - topL.Y + 6f);
                if (pillarTex != null)
                    DrawTextureRect(pillarTex, new Rect2(px - 17f, topL.Y - 4f, 34f, h), false, new Color(0.68f, 0.74f, 0.84f, 0.92f));
                else
                    DrawRect(new Rect2(px - 10f, topL.Y, 20f, h), new Color(0.16f, 0.19f, 0.26f));
            }
        }

        // 3. Stone ground & side walls (world-space polygons)
        for (int i = 0; i < Math.Min(3, sim.Terrain.Count); i++)
            DrawPolyMesh(sim.Terrain[i], false, new Color(0.76f, 0.82f, 0.90f));
        // Overhanging mossy stone cap strip across the courtyard floor!
        DrawRect(new Rect2(0, floorTopY - 3, vp.X, 6), new Color(0.38f, 0.54f, 0.62f, 0.55f));

        // 4. Ornate Gothic arched window frame holding the stained-glass pane!
        var winTex = ArtCache.Get("prop_gothic_window.png");
        var gb = sim.GlassIntact.ComputeBounds();
        var gTopL = ToPx(gb.Min.x - 0.35, gb.Max.y + 1.45);
        var gBotR = ToPx(gb.Max.x + 0.35, gb.Min.y - 0.15);
        var archRect = new Rect2(gTopL, gBotR - gTopL);
        if (winTex != null)
        {
            if (!sim.GlassShattered)
                DrawTextureRect(winTex, archRect, false, new Color(0.92f, 0.96f, 1.0f, 0.96f));
            else
                // Dim hollow arch frame left behind when shattered!
                DrawTextureRect(winTex, archRect, false, new Color(0.28f, 0.34f, 0.44f, 0.52f));
        }
        // Subtle softly tumbling stained-glass shards (no loud neon yellow debug outlines!)
        if (sim.GlassShattered)
        {
            foreach (var sh in sim.GlassShards)
                DrawPolyMesh(sh, false, new Color(0.72f, 0.88f, 1.0f, 0.72f));
        }

        // 5. Ornate hand-painted mossy stone ledges over platform collision rects!
        var ledgeTex = ArtCache.Get("fg_stone_ledge.png");
        for (int i = 3; i < sim.Terrain.Count; i++)
        {
            var b = sim.Terrain[i].ComputeBounds();
            var tl = ToPx(b.Min.x - 0.3, b.Max.y + 0.35);
            var br = ToPx(b.Max.x + 0.3, b.Min.y - 1.15);
            if (ledgeTex != null)
                DrawTextureRect(ledgeTex, new Rect2(tl, br - tl), false, Colors.White);
            else
                DrawPolyMesh(sim.Terrain[i]);
        }

        // 6. Hushmire's carved mist blanket polygon
        foreach (var mm in sim.MistMeshes)
            DrawPolyMesh(mm, false, new Color(0.10f, 0.08f, 0.24f, 0.46f));

        // 7. Destructible Ectoplasm barrier with glowing misty cyan rim!
        foreach (var m in sim.EctoplasmWall)
        {
            DrawPolyMesh(m, false, new Color(0.76f, 0.98f, 0.96f, 0.82f));
            DrawMeshBorder(m, new Color(0.32f, 0.92f, 0.86f, 0.55f), 2.5f, isCutGlow: true);
        }

        // 8. Soft contact drop shadows beneath Hero, blobs, & pedestals
        DrawCircleShadow(ToPx(sim.HeroX, 1.52), 26f, 7f);
        foreach (var b in sim.Blobs)
        {
            var cb = b.Mesh.ComputeBounds();
            DrawCircleShadow(ToPx(cb.Center.x, 1.52), (float)cb.Width * 24f, 7f);
        }

        // 9. Cute translucent Ori-style soft blobs (soft glow + specular + expressive eyes — NO black seam!)
        foreach (var b in sim.Blobs)
        {
            DrawPolyMesh(b.Mesh, false, new Color(0.42f, 0.98f, 0.92f, 0.82f));
            DrawMeshBorder(b.Mesh, new Color(0.68f, 1.0f, 0.96f, 0.65f), 3.0f, isCutGlow: false);
            var cb = b.Mesh.ComputeBounds();
            var cPx = ToPx(cb.Center.x, cb.Center.y);
            DrawCircle(cPx + new Vector2(-8, -10), 6f, new Color(0.95f, 1f, 1f, 0.35f)); // specular highlight
            float look = sim.HeroX > cb.Center.x ? 2f : -2f;
            float blink = MathF.Sin((float)phaseClock * 1.9f + cb.Center.x > 6 ? 1f : 0f) > 0.96f ? 0.5f : 3.2f;
            DrawCircle(cPx + new Vector2(-7 + look, -2), blink, new Color(0.05f, 0.14f, 0.18f));
            DrawCircle(cPx + new Vector2(7 + look, -2), blink, new Color(0.05f, 0.14f, 0.18f));
            DrawCircle(cPx + new Vector2(-6 + look, -3.5f), 1.3f, Colors.White);
            DrawCircle(cPx + new Vector2(8 + look, -3.5f), 1.3f, Colors.White);
        }

        // 10. Wall-mounted ornate brass lantern sconce emitter!
        var sconceTex = ArtCache.Get("prop_brass_sconce.png");
        var boPx = ToPx(sim.BeamOrigin.x, sim.BeamOrigin.y);
        if (sconceTex != null)
            DrawTextureRect(sconceTex, new Rect2(boPx - new Vector2(28, 34), new Vector2(56, 68)), false);
        else
            DrawCircle(boPx, 9f, new Color(1f, 0.86f, 0.36f));

        // 11. Ornate antique brass pedestal mirrors!
        var mirrorTex = ArtCache.Get("prop_antique_mirror.png");
        foreach (var m in sim.ArenaMirrors)
        {
            var a = ToPx(m.A.x, m.A.y); var b = ToPx(m.B.x, m.B.y);
            var mid = (a + b) * 0.5f;
            double midWy = (m.A.y + m.B.y) * 0.5;
            if (midWy < 6.0)
            {
                float fy = ToPx(0, 1.5).Y;
                DrawCircleShadow(new Vector2(mid.X, fy), 24f, 6f);
                if (mirrorTex != null)
                    DrawTextureRect(mirrorTex, new Rect2(mid.X - 38, mid.Y - 40, 76, fy - mid.Y + 46), false);
            }
            else
            {
                DrawLine(mid, new Vector2(mid.X, 0), new Color(0.45f, 0.32f, 0.14f, 0.85f), 3.0f);
                if (mirrorTex != null)
                    DrawTextureRect(mirrorTex, new Rect2(mid - new Vector2(36, 40), new Vector2(72, 76)), false);
            }
            // Subtle silver-cyan glint nestled cleanly inside the antique brass oval frame
            var gA = mid.Lerp(a, 0.52f);
            var gB = mid.Lerp(b, 0.52f);
            DrawLine(gA, gB, new Color(0.72f, 0.96f, 1.0f, 0.72f), 2.5f);
            DrawLine(gA, gB, new Color(1f, 1f, 1f, 0.85f), 1.0f);
        }

        // 12. Golden chandelier mirror beam (soft outer glow + luminous cream core!)
        foreach (var pl in sim.LastBeam.Segments)
        {
            var pts = pl.Vertices.Select(p => ToPx(p.x, p.y)).ToArray();
            if (pts.Length >= 2)
            {
                DrawPolyline(pts, new Color(1.0f, 0.72f, 0.16f, 0.30f), 14f);
                DrawPolyline(pts, new Color(1.0f, 0.90f, 0.42f, 0.78f), 5.0f);
                DrawPolyline(pts, new Color(1.0f, 0.99f, 0.86f), 2.0f);
            }
        }

        // 13. Delicate glowing rune Salt-Seal rings (keeps boss 100% crisp inside!)
        foreach (var sm in sim.SealMeshes)
        {
            var cb = sm.ComputeBounds();
            var cPx = ToPx(cb.Center.x, cb.Center.y);
            float rad = (float)Math.Max(cb.Width, cb.Height) * 0.5f * Ppu;
            DrawArc(cPx, rad, 0, MathF.Tau, 48, new Color(1.0f, 0.78f, 0.22f, 0.32f), 9f);
            DrawArc(cPx, rad, 0, MathF.Tau, 48, new Color(1.0f, 0.94f, 0.56f, 0.95f), 2.6f);
            DrawArc(cPx, rad * 0.84f, (float)phaseClock, (float)phaseClock + MathF.Tau * 0.9f, 36, new Color(1.0f, 0.88f, 0.42f, 0.65f), 1.6f);
            for (int k = 0; k < 6; k++)
            {
                float ang = (float)phaseClock * 0.8f + k * MathF.Tau / 6f;
                var gp = cPx + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * rad;
                DrawCircle(gp, 3.8f, new Color(1f, 0.96f, 0.72f));
            }
        }

        // 14. Boss mesh + telegraph ring / spectral shield / stunned halo!
        var bp = ToPx(sim.BossX, sim.BossY);
        if (shieldActive)
            DrawArc(bp, 76f, 0, MathF.Tau, 40, new Color(0.55f, 0.82f, 1.0f, 0.48f), 3.0f);
        if (telegraphTimer > 0)
            DrawArc(bp, 86f + MathF.Sin((float)phaseClock * 18f) * 8f, 0, MathF.Tau, 36, new Color(1.0f, 0.32f, 0.48f, 0.85f), 4.0f);
        if (stunTimer > 0)
        {
            DrawArc(bp, 72f, 0, MathF.Tau, 32, new Color(1.0f, 0.88f, 0.32f, 0.78f), 2.5f);
            DrawString(font, bp + new Vector2(-42, -84), "STUNNED!", fontSize: 15, modulate: new Color(1f, 0.92f, 0.42f));
        }

        DrawPolyMesh(sim.BossMesh, invertU: sim.HeroX < sim.BossX, new Color(1, 1, 1, 1));
        DrawPolyMesh(sim.HeroMesh, invertU: sim.HeroFacing < 0, new Color(1, 1, 1, 1));

        // 15. Soft floating fireflies & sparks
        var ffCol = sim.CurrentAct == PolyAct.Frostbell ? new Color(0.65f, 0.94f, 1f) : new Color(1f, 0.90f, 0.48f);
        foreach (var f in Fireflies)
        {
            float fx = (f.X + (float)phaseClock * 12f) % 1280f;
            float fy = f.Y + MathF.Sin((float)phaseClock * 1.4f + f.Ph) * 14f;
            float a = 0.28f + 0.35f * MathF.Sin((float)phaseClock * 2.4f + f.Ph);
            DrawCircle(new Vector2(fx, fy), f.R * 2.2f, new Color(ffCol.R, ffCol.G, ffCol.B, a * 0.25f));
            DrawCircle(new Vector2(fx, fy), f.R, new Color(ffCol.R, ffCol.G, ffCol.B, a));
        }
        foreach (var sp in sim.Sparks)
        {
            var c = sp.Kind switch { "gold" => new Color(1f, 0.9f, 0.35f), "teal" => new Color(0.38f, 0.95f, 0.84f), _ => new Color(0.75f, 0.92f, 1f) };
            DrawCircle(ToPx(sp.X, sp.Y), 3.6f, new Color(c.R, c.G, c.B, (float)Math.Clamp(sp.Life * 1.8, 0, 1)));
        }

        // 16. Freehand chalk/blade preview
        if (drawing && drawPts.Count >= 2)
        {
            var dPts = drawPts.Select(p => ToPx(p.x, p.y)).ToArray();
            DrawPolyline(dPts, drawSlashMode ? new Color(0.38f, 0.98f, 0.88f) : new Color(1.0f, 0.90f, 0.38f), 3.5f);
        }

        // 17. Soft Ori-style framing corners (subtle atmospheric vignette)
        DrawRect(new Rect2(0, 0, 1280, 18), new Color(0.02f, 0.03f, 0.07f, 0.65f));
        DrawRect(new Rect2(0, 702, 1280, 18), new Color(0.02f, 0.03f, 0.07f, 0.55f));

        // 18. Optional Engineering Debug Overlay ([F3] / [Tab] — OFF by default!)
        if (showDebug)
        {
            if (sim.BossCage.DeformedCage.Length >= 3)
            {
                var cPts = sim.BossCage.DeformedCage.Select(p => ToPx(p.x, p.y)).ToArray();
                DrawPolyline(cPts.Append(cPts[0]).ToArray(), new Color(0.96f, 0.44f, 0.72f, 0.92f), 2.2f);
                foreach (var p in cPts) DrawCircle(p, 4.5f, new Color(0.96f, 0.44f, 0.72f));
            }
            var rep = sim.BuildOracleReport();
            DrawRect(new Rect2(14, 54, 310, 44), new Color(0.04f, 0.06f, 0.14f, 0.86f));
            DrawString(font, new Vector2(22, 72), $"MVC {rep.MvcCanaryErr:E1} · Cuts {rep.CutsPerformed} · Shards {rep.GlassShards}", fontSize: 11, modulate: new Color(0.45f, 0.96f, 0.88f));
            DrawString(font, new Vector2(22, 88), $"Beam ×{rep.BeamBounces} · Mist {rep.MistCoveragePct}% · Flips {rep.TotalFlippedTriangles}", fontSize: 11, modulate: new Color(0.86f, 0.92f, 0.98f));
        }

        // 19. Minimalist diegetic top HUD!
        DrawRect(new Rect2(0, 0, vp.X, 46), new Color(0.04f, 0.055f, 0.11f, 0.84f));
        DrawString(font, new Vector2(18, 29), $"{sim.BossName}", fontSize: 18, modulate: new Color(1f, 0.94f, 0.74f));
        DrawRect(new Rect2(138, 17, 170, 12), new Color(0.08f, 0.10f, 0.18f));
        float pct = Math.Clamp(sim.BossHp / (float)Math.Max(1, sim.MaxBossHp), 0f, 1f);
        DrawRect(new Rect2(138, 17, 170 * pct, 12), stunTimer > 0 ? new Color(1f, 0.88f, 0.30f) : new Color(0.42f, 0.88f, 0.92f));
        DrawString(font, new Vector2(322, 29), $"{sim.BossHp}/{sim.MaxBossHp}", fontSize: 13, modulate: new Color(0.92f, 0.95f, 0.99f));

        if (bannerTimer > 0)
            DrawString(font, new Vector2(440, 29), statusBanner, fontSize: 13, modulate: new Color(1f, 0.92f, 0.56f));

        DrawString(font, new Vector2(vp.X - 246, 29), "[1–3] Act  [F3] Debug  [Esc] Hub", fontSize: 12, modulate: new Color(0.68f, 0.78f, 0.92f));
    }

    private void DrawCircleShadow(Vector2 center, float rx, float ry)
    {
        var pts = new Vector2[16];
        for (int i = 0; i < 16; i++)
        {
            float a = i * MathF.Tau / 16f;
            pts[i] = center + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry);
        }
        DrawColoredPolygon(pts, new Color(0.02f, 0.03f, 0.07f, 0.46f));
    }

    private void DrawPolyMesh(PolyMesh2d m, bool invertU = false, Color? tintOverride = null)
    {
        var tex = MaterialTex(m.Material);
        var tint = tintOverride ?? Colors.White;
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
                var uvs = new Vector2[3];
                int[] vids = { t.a, t.b, t.c };
                for (int c = 0; c < 3; c++)
                {
                    var p = m.Positions[vids[c]];
                    double u = m.WorldSpaceUv ? p.x / m.TileSize : (invertU ? 1.0 - m.RestUvs[vids[c]].x : m.RestUvs[vids[c]].x);
                    double v = m.WorldSpaceUv ? p.y / m.TileSize : m.RestUvs[vids[c]].y;
                    uvs[c] = new Vector2((float)u, (float)v);
                }
                DrawPolygon(pts, new[] { tint, tint, tint }, uvs, tex);
            }
            else DrawColoredPolygon(pts, tint);

            if (showDebug)
            {
                var wc = new Color(0.72f, 0.92f, 1.0f, 0.25f);
                DrawLine(pts[0], pts[1], wc, 1f);
                DrawLine(pts[1], pts[2], wc, 1f);
                DrawLine(pts[2], pts[0], wc, 1f);
            }
        }
    }

    private void DrawMeshBorder(PolyMesh2d m, Color col, float width, bool isCutGlow)
    {
        foreach (var e in m.BoundaryEdges)
        {
            var a = ToPx(m.Positions[e.A].x, m.Positions[e.A].y);
            var b = ToPx(m.Positions[e.B].x, m.Positions[e.B].y);
            if (isCutGlow && e.IsCutEdge)
            {
                DrawLine(a, b, new Color(0.32f, 0.95f, 0.88f, 0.36f), 6.0f);
                DrawLine(a, b, new Color(0.88f, 1.0f, 0.98f, 0.90f), 2.0f);
            }
            else DrawLine(a, b, col, width);
        }
    }
}
