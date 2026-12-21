using Godot;
using g3;
using LanternLane.Poly.Core;

namespace LanternLane.Godot;

/// <summary>
/// Godot 4.8 host for Game III (Polygonal Arena — LanternLane.Poly.Core).
/// Draws every polygon mesh directly with Godot hardware-accelerated DrawPolygon,
/// adds real Godot PointLight2D + additive VisibilityLight2d shafts, Floater (2003) MVC cage overlay,
/// biome-matched architecture trims, chained multi-mirror bank-shot beams,
/// and freehand mouse Draw-to-Seal (Arrangement2d) / right-drag Draw-to-Slash!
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
    private PointLight2D bossLight = null!;
    private Action? onBackToLauncher;

    public bool LockCamera { get; set; }
    private bool showWire;
    private double accumulator;
    private readonly Dictionary<Key, bool> prevKeys = new();
    private bool qJump, qDash, qPulse, qCut, qShatter;

    // Freehand drawing (left-drag = Salt Seal, right-drag = Slash carve)
    private bool drawing;
    private bool drawSlashMode;
    private readonly List<Vector2d> drawPts = new();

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

        heroLight = new PointLight2D
        {
            Texture = ArtCache.GetRadialLight(),
            Color = new Color(1.0f, 0.88f, 0.56f),
            Energy = 0.40f,
            TextureScale = 2.0f,
            BlendMode = Light2D.BlendModeEnum.Add
        };
        bossLight = new PointLight2D
        {
            Texture = ArtCache.GetRadialLight(),
            Color = new Color(0.55f, 0.90f, 0.96f),
            Energy = 0.28f,
            TextureScale = 2.0f,
            BlendMode = Light2D.BlendModeEnum.Add
        };
        AddChild(heroLight); AddChild(bossLight);
    }

    public void SetupCapturePose(PolyAct act)
    {
        LockCamera = true;
        sim.LoadAct(act);
        sim.DemoClearAllBlockers();
        showWire = act == PolyAct.Dustwick;
        if (act == PolyAct.Dustwick)
        {
            sim.ToggleBlobMergeSplit();
            sim.CastSaltSealAtBoss();
        }
        else if (act == PolyAct.Frostbell)
        {
            var pts = new List<Vector2d>();
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI * 2.0 * i / 10.0;
                double r = 2.2 + (i % 2 == 0 ? 0.2 : -0.15);
                pts.Add(new Vector2d(sim.BossX + Math.Cos(a) * r, sim.BossY + Math.Sin(a) * r));
            }
            sim.DrawSealFromStroke(pts);
        }
        for (int i = 0; i < 28; i++) sim.Step(default);
        cam.TargetPos = new Vector2(640, 360);
        cam.Trauma = 0f;
        cam.Offset = Vector2.Zero;
        cam.SnapToTarget();
        heroLight.Position = ToPx(sim.HeroX, sim.HeroY);
        bossLight.Position = ToPx(sim.BossX, sim.BossY);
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
                    sim.DrawSealFromStroke(drawPts);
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
        if (Pressed(Key.Escape)) { onBackToLauncher?.Invoke(); return; }
        if (Pressed(Key.Key1)) sim.LoadAct(PolyAct.Dustwick);
        if (Pressed(Key.Key2)) sim.LoadAct(PolyAct.Hushmire);
        if (Pressed(Key.Key3)) sim.LoadAct(PolyAct.Frostbell);
        if (Pressed(Key.R)) sim.Reset();
        if (Pressed(Key.Tab)) showWire = !showWire;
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

        accumulator = Math.Min(0.1, accumulator + Math.Min(delta, 0.05));
        while (accumulator >= FixedDt)
        {
            sim.Step(new PolyInput(mv, jumpHeld, qJump, qDash, qPulse, qCut, qShatter));
            qJump = qDash = qPulse = qCut = qShatter = false;
            accumulator -= FixedDt;
        }

        foreach (var ev in sim.PendingSfx) audio?.PlayForEvent(ev.Kind);
        sim.PendingSfx.Clear();
        if (!LockCamera && sim.ShakeIntensity > 0.05) cam.AddTrauma((float)Math.Min(0.4, sim.ShakeIntensity * 0.5));
        heroLight.Position = ToPx(sim.HeroX, sim.HeroY);
        bossLight.Position = ToPx(sim.BossX, sim.BossY);
        QueueRedraw();
    }

    private Vector2 ToPx(double wx, double wy) => new((float)wx * Ppu, ViewH - 36f - (float)wy * Ppu);
    private Vector2d PxToWorld(Vector2 px) => new(px.X / Ppu, (ViewH - 36f - px.Y) / Ppu);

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

        // 1. Act-matched painted backdrop!
        string bgFile = sim.CurrentAct switch
        {
            PolyAct.Hushmire => "bg_conservatory.jpg",
            PolyAct.Frostbell => "bg_belfry.jpg",
            _ => "bg_rooftops.jpg"
        };
        var bg = ArtCache.Get(bgFile);
        if (bg != null) DrawTextureRect(bg, new Rect2(0, 0, vp.X, vp.Y), false, new Color(0.76f, 0.80f, 0.92f));
        else DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.05f, 0.07f, 0.14f));
        DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.04f, 0.05f, 0.12f, 0.36f));

        // 2. Volumetric VisibilityLight2d golden/violet/icy lantern fan clamped strictly inside stone walls!
        if (sim.HeroLight != null && sim.HeroLight.Ring.Length >= 3)
        {
            var lPts = sim.HeroLight.Ring.Select(p => ToPx(Math.Clamp(p.x, 0.8, 27.2), Math.Clamp(p.y, 1.5, 13.8))).ToArray();
            var lCol = sim.CurrentAct == PolyAct.Hushmire
                ? new Color(0.78f, 0.68f, 1.0f, 0.14f)
                : sim.CurrentAct == PolyAct.Frostbell
                    ? new Color(0.62f, 0.92f, 1.0f, 0.14f)
                    : new Color(1.0f, 0.88f, 0.45f, 0.14f);
            DrawColoredPolygon(lPts, lCol);
        }

        // 3. Every polygon mesh drawn via hardware-accelerated DrawPolygon!
        void DrawMesh(PolyMesh2d m, bool invertU = false)
        {
            var tex = MaterialTex(m.Material);
            var tint = m.Material == PolyMaterial.Mist ? new Color(0.11f, 0.07f, 0.25f, 0.56f)
                     : m.Material == PolyMaterial.SolidGold ? new Color(1.0f, 0.86f, 0.28f, 0.24f)
                     : m.Material == PolyMaterial.Glass ? new Color(1, 1, 1, 0.86f)
                     : m.Material == PolyMaterial.Ectoplasm ? new Color(1, 1, 1, 0.92f)
                     : Colors.White;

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
                else
                {
                    DrawColoredPolygon(pts, tint);
                }

                if (showWire)
                {
                    var wc = new Color(0.72f, 0.92f, 1.0f, 0.34f);
                    DrawLine(pts[0], pts[1], wc, 1f);
                    DrawLine(pts[1], pts[2], wc, 1f);
                    DrawLine(pts[2], pts[0], wc, 1f);
                }
            }
        }

        foreach (var m in sim.Terrain) DrawMesh(m);
        foreach (var m in sim.EctoplasmWall) DrawMesh(m);
        if (!sim.GlassShattered) DrawMesh(sim.GlassIntact);
        foreach (var m in sim.GlassShards) DrawMesh(m);
        foreach (var b in sim.Blobs) DrawMesh(b.Mesh);
        foreach (var mm in sim.MistMeshes) DrawMesh(mm);
        foreach (var sm in sim.SealMeshes) DrawMesh(sm);
        DrawMesh(sim.LanternRing.Mesh);
        DrawMesh(sim.BossMesh, invertU: sim.HeroX < sim.BossX);
        DrawMesh(sim.HeroMesh, invertU: sim.HeroFacing < 0);

        // 4. Crisp boundary edges, glowing teal cut rims, & golden magic edges!
        void DrawEdges(PolyMesh2d m, bool forceGold = false)
        {
            foreach (var e in m.BoundaryEdges)
            {
                var a = ToPx(m.Positions[e.A].x, m.Positions[e.A].y);
                var b = ToPx(m.Positions[e.B].x, m.Positions[e.B].y);
                if (forceGold)
                {
                    DrawLine(a, b, new Color(1.0f, 0.78f, 0.18f, 0.44f), 6.5f);
                    DrawLine(a, b, new Color(1.0f, 0.96f, 0.65f), 2.2f);
                }
                else if (e.IsCutEdge)
                {
                    DrawLine(a, b, new Color(0.36f, 0.92f, 0.84f, 0.46f), 4.5f);
                    DrawLine(a, b, new Color(1.0f, 0.96f, 0.56f), 2.0f);
                }
                else DrawLine(a, b, new Color(0.04f, 0.05f, 0.12f, 0.92f), 2.0f);
            }
        }
        foreach (var m in sim.Terrain) DrawEdges(m);
        foreach (var m in sim.EctoplasmWall) DrawEdges(m);
        if (!sim.GlassShattered) DrawEdges(sim.GlassIntact);
        foreach (var m in sim.GlassShards) DrawEdges(m);
        foreach (var b in sim.Blobs) DrawEdges(b.Mesh);
        foreach (var sm in sim.SealMeshes) DrawEdges(sm, forceGold: true);
        DrawEdges(sim.LanternRing.Mesh, forceGold: true);

        // 5. Multi-mirror brass stands + chained golden laser bank shot!
        foreach (var m in sim.ArenaMirrors)
        {
            var a = ToPx(m.A.x, m.A.y); var b = ToPx(m.B.x, m.B.y);
            var mid = (a + b) * 0.5f;
            if ((m.A.y + m.B.y) * 0.5 < 6.0)
                DrawLine(mid, new Vector2(mid.X, ToPx(0, 1.5).Y), new Color(0.55f, 0.30f, 0.12f), 5f);
            else
                DrawLine(mid, new Vector2(mid.X, 0), new Color(0.62f, 0.38f, 0.14f), 2.5f);
            DrawLine(a, b, new Color(0.40f, 0.92f, 1.0f), 4.5f);
            DrawLine(a, b, Colors.White, 1.5f);
        }

        var originPx = ToPx(sim.BeamOrigin.x, sim.BeamOrigin.y);
        DrawCircle(originPx, 10f, new Color(1f, 0.85f, 0.30f, 0.45f));
        DrawCircle(originPx, 5f, new Color(1f, 0.98f, 0.82f));
        foreach (var pl in sim.LastBeam.Segments)
        {
            var pts = pl.Vertices.Select(p => ToPx(p.x, p.y)).ToArray();
            if (pts.Length >= 2)
            {
                DrawPolyline(pts, new Color(1.0f, 0.78f, 0.18f, 0.42f), 11f);
                DrawPolyline(pts, new Color(1.0f, 0.94f, 0.42f, 0.85f), 4.5f);
                DrawPolyline(pts, new Color(1.0f, 0.99f, 0.84f), 2.0f);
            }
        }

        // 6. Floater (2003) 8-point MVC Cage overlay (Tab)
        if (showWire && sim.BossCage.DeformedCage.Length >= 3)
        {
            var cPts = sim.BossCage.DeformedCage.Select(p => ToPx(p.x, p.y)).ToArray();
            DrawPolyline(cPts.Append(cPts[0]).ToArray(), new Color(0.96f, 0.44f, 0.72f, 0.92f), 2.2f);
            foreach (var p in cPts)
            {
                DrawCircle(p, 5f, new Color(0.96f, 0.44f, 0.72f));
                DrawCircle(p, 2.2f, Colors.White);
            }
        }

        // 7. Sparks & freehand drawing trail
        foreach (var sp in sim.Sparks)
        {
            var c = sp.Kind switch { "gold" => new Color(1f, 0.9f, 0.35f), "teal" => new Color(0.38f, 0.95f, 0.84f), "ice" => new Color(0.75f, 0.92f, 1f), _ => new Color(1f, 0.5f, 0.65f) };
            DrawCircle(ToPx(sp.X, sp.Y), 3.8f, new Color(c.R, c.G, c.B, (float)Math.Clamp(sp.Life * 1.8, 0, 1)));
        }
        if (drawing && drawPts.Count >= 2)
        {
            var dPts = drawPts.Select(p => ToPx(p.x, p.y)).ToArray();
            DrawPolyline(dPts, drawSlashMode ? new Color(0.36f, 0.96f, 0.86f) : new Color(1.0f, 0.90f, 0.36f), 3.5f);
        }

        // 8. Top HUD bar + live geometry oracles
        DrawRect(new Rect2(0, 0, vp.X, 44), new Color(0.055f, 0.075f, 0.145f, 0.92f));
        var rep = sim.BuildOracleReport();
        DrawString(font, new Vector2(16, 27), $"III · Poly Arena · {sim.BossName} P{sim.BossPhase} ({sim.BossHp}/{sim.MaxBossHp})", fontSize: 15, modulate: new Color(0.45f, 0.96f, 0.88f));
        string info = $"MVC {rep.MvcCanaryErr:E1}  ·  Cuts {rep.CutsPerformed} ({rep.LastCutRelErr:E1})  ·  Shards {rep.GlassShards}  ·  Beam ×{rep.BeamBounces}  ·  Flips {rep.TotalFlippedTriangles}  ·  [1–3] Act [Tab] Cage [V] Blob [E] Seal [Esc] Hub";
        DrawString(font, new Vector2(345, 27), info, fontSize: 12, modulate: new Color(0.86f, 0.92f, 0.98f));
    }
}
