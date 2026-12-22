using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// 100% sprite-less Godot 4.8 polygon renderer for Lantern Lane — Vigil.
/// Renders the 3/4 top-down chapel with Y-sorted extruded walls/pillars, Voronoi shards,
/// live Visibility2d lantern cones (via ShaderMaterial Polygon2D), 4-layer procedural Hunter rig,
/// MVC-deformed &amp; soft-blob ghosts, BezierCurve2 weapon smears, traps, and an [F3] geometry3Sharp debug overlay.
/// </summary>
public partial class VigilPolygonRenderer : Node2D
{
    public const float Ppu = 48.0f;
    public const float WorldHeightPx = 34.0f * Ppu;

    public VigilSimulation Sim { get; set; } = null!;
    public bool ShowDebug { get; set; }
    public IReadOnlyList<Vector2d> PreviewSaltStroke { get; set; } = Array.Empty<Vector2d>();

    private Polygon2D coneLightNode = null!;
    private Polygon2D ambientLightNode = null!;
    private ShaderMaterial coneMat = null!;
    private ShaderMaterial ambientMat = null!;
    private readonly List<Polygon2D> extraConeNodes = new();

    public override void _Ready()
    {
        var surfaceShader = GD.Load<Shader>("res://Shaders/poly_surface.gdshader");
        Material = new ShaderMaterial { Shader = surfaceShader };

        var lightShader = GD.Load<Shader>("res://Shaders/lantern_visibility.gdshader");
        coneMat = new ShaderMaterial { Shader = lightShader };
        coneMat.SetShaderParameter("light_color", new Color(1.0f, 0.85f, 0.46f, 0.42f));

        ambientMat = new ShaderMaterial { Shader = lightShader };
        ambientMat.SetShaderParameter("light_color", new Color(1.0f, 0.78f, 0.42f, 0.28f));

        coneLightNode = new Polygon2D { ZIndex = 4, Material = coneMat };
        ambientLightNode = new Polygon2D { ZIndex = 4, Material = ambientMat };
        AddChild(ambientLightNode);
        AddChild(coneLightNode);
    }

    public static Vector2 WorldToPx(Vector2d w) => new((float)(w.x * Ppu), WorldHeightPx - (float)(w.y * Ppu));
    public static Vector2d PxToWorld(Vector2 px) => new(px.X / Ppu, (WorldHeightPx - px.Y) / Ppu);

    public void SyncLightNodes()
    {
        var light = Sim.CurrentLight;
        var originPx = WorldToPx(light.Origin);
        float flashBoost = (float)Math.Clamp(Sim.Player.LanternFlashVisualTimer / 0.35, 0.0, 1.0);

        coneMat.SetShaderParameter("origin_px", originPx);
        coneMat.SetShaderParameter("radius_px", (float)(light.Range * Ppu));
        coneMat.SetShaderParameter("flash_boost", flashBoost);

        ambientMat.SetShaderParameter("origin_px", originPx);
        ambientMat.SetShaderParameter("radius_px", (float)(light.AmbientRadius * Ppu * 1.15));
        ambientMat.SetShaderParameter("flash_boost", flashBoost * 0.6f);

        coneLightNode.Polygon = light.ConePolygons.Count > 0 ? ToPxArray(light.ConePolygons[0]) : Array.Empty<Vector2>();
        ambientLightNode.Polygon = light.AmbientPolygons.Count > 0 ? ToPxArray(light.AmbientPolygons[0]) : Array.Empty<Vector2>();

        // If Clipper2 Intersection split the cone into multiple islands, render them via pooled extra Polygon2D nodes
        int extraNeeded = Math.Max(0, light.ConePolygons.Count - 1);
        while (extraConeNodes.Count < extraNeeded)
        {
            var n = new Polygon2D { ZIndex = 4, Material = coneMat };
            AddChild(n);
            extraConeNodes.Add(n);
        }
        for (int i = 0; i < extraConeNodes.Count; i++)
        {
            extraConeNodes[i].Polygon = i < extraNeeded ? ToPxArray(light.ConePolygons[i + 1]) : Array.Empty<Vector2>();
        }
    }

    public override void _Draw()
    {
        if (Sim == null) return;

        DrawChapelFloor();
        DrawGroundPropsAndTraps();
        DrawYSortedWorld();
        DrawReflectedMirrorBeams();
        DrawProjectiles();
        DrawFreehandSaltPreview();

        if (ShowDebug)
            DrawEngineeringOverlay();
    }

    private void DrawChapelFloor()
    {
        // Outer chapel floor slab
        var outerPx = ToPxArray(Sim.Level.OuterBoundary);
        DrawColoredPolygon(outerPx, new Color(0.085f, 0.098f, 0.135f));

        // Subtle room color tinting & gothic flagstone grid lines
        for (int ri = 0; ri < Sim.Rooms.Count; ri++)
        {
            var r = Sim.Rooms[ri];
            var col = ri switch
            {
                0 => new Color(0.11f, 0.125f, 0.165f),
                1 => new Color(0.095f, 0.105f, 0.145f),
                2 => new Color(0.088f, 0.112f, 0.155f),
                _ => new Color(0.115f, 0.095f, 0.135f)
            };
            var rect = new Rect2(
                (float)(r.Bounds.Min.x * Ppu),
                WorldHeightPx - (float)(r.Bounds.Max.y * Ppu),
                (float)(r.Bounds.Width * Ppu),
                (float)(r.Bounds.Height * Ppu));
            DrawRect(rect, col);
        }

        // Subtle stone tile grid
        var gridCol = new Color(0.16f, 0.18f, 0.24f, 0.32f);
        for (int x = 0; x <= 48; x += 2)
            DrawLine(WorldToPx(new Vector2d(x, 0)), WorldToPx(new Vector2d(x, 34)), gridCol, 1.0f);
        for (int y = 0; y <= 34; y += 2)
            DrawLine(WorldToPx(new Vector2d(0, y)), WorldToPx(new Vector2d(48, y)), gridCol, 1.0f);

        // Outer border trim
        DrawPolyline(CloseLoop(outerPx), new Color(0.28f, 0.31f, 0.40f), 3.0f);
    }

    private void DrawGroundPropsAndTraps()
    {
        // 1. Salt Chalk Seals (Arrangement2d closed zones!)
        for (int i = 0; i < Sim.SaltSeals.Count; i++)
        {
            var s = Sim.SaltSeals[i];
            float fade = (float)Math.Clamp(s.LifeRemaining / 2.0, 0.25, 1.0);
            DrawShadedMesh(s.Cell.Mesh,
                innerColor: new Color(0.85f, 0.94f, 1.0f, 0.16f * fade),
                rimColor: new Color(0.95f, 0.98f, 1.0f, 0.55f * fade));
            var ring = CloseLoop(ToPxArray(s.Cell.OuterPolygon));
            DrawPolyline(ring, new Color(0.92f, 0.96f, 1.0f, 0.85f * fade), 2.5f);
        }

        // 2. Iron Anchor Traps & Verlet Chains
        for (int i = 0; i < Sim.AnchorTraps.Count; i++)
        {
            var trap = Sim.AnchorTraps[i];
            var p = WorldToPx(trap.Position);
            bool sprung = trap.TetheredGhostId >= 0;
            DrawArc(p, (float)(trap.TriggerRadius * Ppu), 0, MathF.Tau, 24,
                sprung ? new Color(0.98f, 0.72f, 0.28f, 0.45f) : new Color(0.55f, 0.70f, 0.82f, 0.28f), 1.5f);
            DrawColoredPolygon(MakeRegularPx(p, 11f, 6), sprung ? new Color(0.95f, 0.72f, 0.30f) : new Color(0.52f, 0.58f, 0.68f));
            DrawPolyline(CloseLoop(MakeRegularPx(p, 11f, 6)), new Color(0.88f, 0.92f, 0.98f), 1.8f);

            if (sprung)
            {
                var chainMesh = trap.Chain.BuildRibbonMesh(0.11, 0.09, subdivisions: 8);
                bool conduit = Sim.Player.HasRelic(RelicKind.AnchorConduit);
                DrawShadedMesh(chainMesh,
                    innerColor: conduit ? new Color(1.0f, 0.86f, 0.42f, 0.95f) : new Color(0.70f, 0.76f, 0.84f, 0.95f),
                    rimColor: conduit ? new Color(1.0f, 0.96f, 0.75f) : new Color(0.35f, 0.40f, 0.48f));
            }
        }

        // 3. Bell Lures (expanding acoustic pulse rings)
        for (int i = 0; i < Sim.BellLures.Count; i++)
        {
            var bell = Sim.BellLures[i];
            var p = WorldToPx(bell.Position);
            DrawColoredPolygon(MakeRegularPx(p, 10f, 5), new Color(0.96f, 0.82f, 0.36f));
            for (int r = 0; r < 2; r++)
            {
                float phase = (float)((bell.PulsePhase + r * 0.5) % 1.0);
                float rad = phase * (float)(bell.AttractRadius * Ppu * 0.45);
                DrawArc(p, rad, 0, MathF.Tau, 32, new Color(0.98f, 0.85f, 0.42f, (1f - phase) * 0.55f), 2.0f);
            }
        }

        // 4. Mirror Prisms
        for (int i = 0; i < Sim.MirrorPrisms.Count; i++)
        {
            var m = Sim.MirrorPrisms[i];
            var seg = m.ToSegmentDef();
            var a = WorldToPx(seg.A);
            var b = WorldToPx(seg.B);
            DrawLine(a, b, new Color(0.82f, 0.66f, 0.30f), 7.0f);
            DrawLine(a, b, new Color(0.72f, 0.96f, 1.0f), 3.0f);
            var mid = (a + b) * 0.5f;
            var nPx = new Vector2((float)seg.Normal.x, -(float)seg.Normal.y) * 14f;
            DrawLine(mid, mid + nPx, new Color(0.96f, 0.90f, 0.55f, 0.7f), 1.5f);
        }

        // 5. Shrines
        for (int i = 0; i < Sim.Shrines.Count; i++)
        {
            var sh = Sim.Shrines[i];
            var p = WorldToPx(sh.Position);
            float pulse = 0.85f + 0.15f * MathF.Sin((float)Sim.SimTime * 3.5f);
            DrawCircle(p, 38f * pulse, new Color(1.0f, 0.78f, 0.30f, 0.14f));
            DrawColoredPolygon(MakeRegularPx(p, 16f, 8), new Color(0.24f, 0.27f, 0.34f));
            DrawColoredPolygon(MakeRegularPx(p, 9f * pulse, 6), new Color(1.0f, 0.86f, 0.44f));
            DrawPolyline(CloseLoop(MakeRegularPx(p, 16f, 8)), new Color(0.96f, 0.80f, 0.38f, 0.85f), 2.0f);
        }

        // 6. Shortcut Levers
        for (int i = 0; i < Sim.Levers.Count; i++)
        {
            var lv = Sim.Levers[i];
            var p = WorldToPx(lv.Position);
            var col = lv.Pulled ? new Color(0.45f, 0.88f, 0.65f) : new Color(0.96f, 0.62f, 0.28f);
            DrawColoredPolygon(MakeRegularPx(p, 11f, 4), col);
            DrawArc(p, 22f, 0, MathF.Tau, 18, new Color(col.R, col.G, col.B, 0.45f), 1.5f);
        }

        // 7. Sparse World Pickups (Traps & Mechanical Relics)
        for (int i = 0; i < Sim.Pickups.Count; i++)
        {
            var pk = Sim.Pickups[i];
            if (pk.Collected) continue;
            var p = WorldToPx(pk.Position);
            float bob = MathF.Sin((float)Sim.SimTime * 3.2f + pk.Id) * 4f;
            var col = pk.GrantsRelic.HasValue ? new Color(0.96f, 0.80f, 0.34f) : new Color(0.42f, 0.90f, 0.96f);
            DrawCircle(p, 20f, new Color(col.R, col.G, col.B, 0.16f));
            DrawColoredPolygon(MakeRegularPx(p + new Vector2(0, bob), 10f, pk.GrantsRelic.HasValue ? 4 : 6), col);
            DrawPolyline(CloseLoop(MakeRegularPx(p + new Vector2(0, bob), 10f, pk.GrantsRelic.HasValue ? 4 : 6)), Colors.White, 1.5f);
        }
    }

    private void DrawYSortedWorld()
    {
        // Y-sorting in Godot screen space: lower world Y (= larger pixel Y) draws in front for 3/4 depth!
        var items = new List<(double SortKey, Action Draw)>(48);

        for (int i = 0; i < Sim.Level.Obstacles.Count; i++)
        {
            var obs = Sim.Level.Obstacles[i];
            if (!obs.Active) continue;
            double sortY = -obs.Polygon.Outer.Bounds.Min.y;
            items.Add((sortY, () => DrawExtrudedObstacle(obs)));
        }

        for (int i = 0; i < Sim.Shards.Count; i++)
        {
            var sh = Sim.Shards[i];
            items.Add((-sh.Position.y, () => DrawVoronoiShard(sh)));
        }

        for (int i = 0; i < Sim.Ghosts.Count; i++)
        {
            var g = Sim.Ghosts[i];
            if (!g.IsAlive) continue;
            items.Add((-g.Position.y, () => DrawGhost(g)));
        }

        items.Add((-Sim.Player.Position.y, DrawHunter));

        items.Sort((a, b) => a.SortKey.CompareTo(b.SortKey));
        for (int i = 0; i < items.Count; i++)
            items[i].Draw();
    }

    private void DrawExtrudedObstacle(LevelObstacle obs)
    {
        float liftPx = (float)(obs.ExtrudeHeight * 14.0);
        var baseRing = ToPxArray(obs.Polygon.Outer);
        var topOffset = new Vector2(0, -liftPx);

        // Ground shadow
        var shadowRing = new Vector2[baseRing.Length];
        for (int i = 0; i < baseRing.Length; i++) shadowRing[i] = baseRing[i] + new Vector2(8f, 8f);
        DrawColoredPolygon(shadowRing, new Color(0.01f, 0.015f, 0.03f, 0.48f));

        // 3/4 Front wall faces for south-facing edges
        var sideCol = obs.Kind switch
        {
            ObstacleKind.BrittlePillar => new Color(0.24f, 0.22f, 0.25f),
            ObstacleKind.ShortcutGate => new Color(0.28f, 0.22f, 0.18f),
            _ => new Color(0.14f, 0.16f, 0.22f)
        };
        int n = baseRing.Length;
        for (int i = 0; i < n; i++)
        {
            var a = baseRing[i];
            var b = baseRing[(i + 1) % n];
            var quad = new[] { a, b, b + topOffset, a + topOffset };
            DrawColoredPolygon(quad, sideCol);
        }

        // Top polygon face shaded with QualityMesh2 edge distance!
        Color innerCol, rimCol;
        switch (obs.Kind)
        {
            case ObstacleKind.BrittlePillar:
                innerCol = new Color(0.32f, 0.30f, 0.34f);
                rimCol = new Color(0.56f, 0.49f, 0.42f);
                break;
            case ObstacleKind.ShortcutGate:
                innerCol = new Color(0.42f, 0.30f, 0.22f);
                rimCol = new Color(0.84f, 0.62f, 0.32f);
                break;
            default:
                innerCol = new Color(0.19f, 0.22f, 0.29f);
                rimCol = new Color(0.30f, 0.35f, 0.45f);
                break;
        }
        DrawShadedMesh(obs.TopMesh, innerCol, rimCol, topOffset);

        // Distinct glowing fracture veins on Brittle Pillars so players immediately recognize smashable stone!
        if (obs.Kind == ObstacleKind.BrittlePillar)
        {
            var c = WorldToPx(obs.Center) + topOffset;
            var crackCol = new Color(0.98f, 0.72f, 0.32f, 0.85f);
            DrawLine(c + new Vector2(-14, -8), c + new Vector2(4, 3), crackCol, 2.0f);
            DrawLine(c + new Vector2(4, 3), c + new Vector2(15, -9), crackCol, 1.8f);
            DrawLine(c + new Vector2(4, 3), c + new Vector2(-2, 16), crackCol, 1.8f);
        }
    }

    private void DrawVoronoiShard(FracturedShard2d sh)
    {
        float alpha = (float)Math.Clamp(sh.LifeRemaining / Math.Min(1.5, sh.MaxLife), 0.0, 1.0);
        float cos = MathF.Cos((float)sh.Angle);
        float sin = MathF.Sin((float)sh.Angle);
        var centerPx = WorldToPx(sh.Position);
        var liftPx = new Vector2(0, -(float)(sh.Height * 24.0));

        // Shadow on ground
        DrawCircle(centerPx, 6f * alpha, new Color(0, 0, 0, 0.30f * alpha));

        var pts = new Vector2[sh.LocalPolygon.VertexCount];
        for (int i = 0; i < pts.Length; i++)
        {
            var lp = sh.LocalPolygon[i];
            float rx = (float)(lp.x * cos - lp.y * sin) * Ppu;
            float ry = -(float)(lp.x * sin + lp.y * cos) * Ppu;
            pts[i] = centerPx + liftPx + new Vector2(rx, ry);
        }

        Color fill = sh.MaterialTag switch
        {
            "bone" => new Color(0.88f, 0.84f, 0.74f, alpha),
            "ectoplasm" => new Color(0.42f, 0.92f, 0.96f, alpha * 0.85f),
            _ => new Color(0.38f, 0.36f, 0.42f, alpha)
        };
        DrawColoredPolygon(pts, fill);
        DrawPolyline(CloseLoop(pts), new Color(1.0f, 0.92f, 0.72f, alpha * 0.75f), 1.4f);
    }

    private void DrawGhost(GhostEntity g)
    {
        var p = WorldToPx(g.Position);
        float manifest = g.IsManifested ? 1.0f : (float)Math.Clamp(g.ManifestMeter, 0.0, 1.0);
        float alpha = 0.36f + manifest * 0.62f;

        // Ground shadow
        DrawCircle(p + new Vector2(0, 12), (float)(g.Radius * Ppu * 0.75), new Color(0.01f, 0.02f, 0.05f, 0.36f * alpha));

        // 1. Trailing Verlet wisp ribbon
        var wispMesh = g.TrailingWisp.BuildRibbonMesh(g.Radius * 0.65, 0.08, subdivisions: 7);
        DrawShadedMesh(wispMesh,
            innerColor: new Color(0.26f, 0.62f, 0.82f, 0.42f * alpha),
            rimColor: new Color(0.58f, 0.92f, 1.0f, 0.16f * alpha));

        // 2. Main MVC CageDeformer2d / SoftBlobBody2d polygon body
        Color baseInner, baseRim;
        switch (g.Archetype)
        {
            case GhostArchetype.LanternStalker:
                baseInner = new Color(0.18f, 0.56f, 0.66f, alpha);
                baseRim = new Color(0.48f, 0.96f, 0.92f, alpha);
                break;
            case GhostArchetype.ChainWarden:
                baseInner = new Color(0.28f, 0.32f, 0.48f, alpha);
                baseRim = new Color(0.65f, 0.76f, 0.96f, alpha);
                break;
            case GhostArchetype.MirrorWraith:
                baseInner = new Color(0.42f, 0.28f, 0.68f, alpha);
                baseRim = new Color(0.84f, 0.66f, 1.0f, alpha);
                break;
            default: // SextonBoss
                baseInner = g.BossPhase2 ? new Color(0.58f, 0.18f, 0.34f, alpha) : new Color(0.30f, 0.22f, 0.46f, alpha);
                baseRim = g.BossPhase2 ? new Color(1.0f, 0.62f, 0.38f, alpha) : new Color(0.74f, 0.82f, 1.0f, alpha);
                break;
        }

        if (g.FlashWhiteTimer > 0.0)
        {
            baseInner = new Color(1.0f, 0.96f, 0.85f, 0.98f);
            baseRim = Colors.White;
        }

        DrawShadedMesh(g.BodyMesh, baseInner, baseRim);

        // 3. Voronoi-shatterable bone/iron armor shell overlay!
        if (g.HasArmorShell && g.ArmorShellMesh != null)
        {
            DrawShadedMesh(g.ArmorShellMesh,
                innerColor: new Color(0.76f, 0.72f, 0.64f, 0.92f),
                rimColor: new Color(0.96f, 0.92f, 0.82f, 0.95f));
        }

        // Glowing eyes facing aim direction
        var eyeDir = new Vector2((float)g.FacingDir.x, -(float)g.FacingDir.y);
        var eyePerp = new Vector2(-eyeDir.Y, eyeDir.X);
        var eyeCol = g.IsInParryFlashWindow ? new Color(1.0f, 0.95f, 0.55f) : (g.IsManifested ? new Color(1.0f, 0.82f, 0.36f) : new Color(0.55f, 0.96f, 1.0f));
        DrawCircle(p + eyeDir * 10f + eyePerp * 6f, 3.2f, eyeCol);
        DrawCircle(p + eyeDir * 10f - eyePerp * 6f, 3.2f, eyeCol);

        // 4. Crisp 3-Phase Soulslite Attack Telegraph & PARRY FLASH!
        if (g.State == GhostAiState.Windup && g.CurrentAttack != null)
        {
            float windT = (float)Math.Clamp(g.StateTimer / Math.Max(0.05, g.CurrentAttack.WindupSec), 0.0, 1.0);
            float rad = (float)(g.Radius * Ppu * (1.75 - windT * 0.6));
            if (g.IsInParryFlashWindow)
            {
                // Unmistakable bright golden-white PARRY NOW starburst!
                DrawArc(p, rad, 0, MathF.Tau, 28, new Color(1.0f, 0.94f, 0.45f, 0.96f), 4.2f);
                DrawLine(p + new Vector2(-22, 0), p + new Vector2(22, 0), Colors.White, 2.5f);
                DrawLine(p + new Vector2(0, -22), p + new Vector2(0, 22), Colors.White, 2.5f);
            }
            else
            {
                DrawArc(p, rad, 0, MathF.Tau, 24, new Color(0.96f, 0.36f, 0.42f, 0.55f + windT * 0.35f), 2.5f);
            }
        }
        else if (g.State == GhostAiState.Staggered)
        {
            // Golden Riposte indicator ring!
            DrawArc(p, (float)(g.Radius * Ppu * 1.35), 0, MathF.Tau, 28, new Color(1.0f, 0.84f, 0.25f, 0.95f), 3.4f);
        }

        // 5. Active ghost BezierCurve2 attack smear polygon
        if (g.ActiveAttackSmear != null)
        {
            var smearPx = ToPxArray(g.ActiveAttackSmear.Polygon);
            DrawColoredPolygon(smearPx, new Color(0.95f, 0.32f, 0.45f, (float)(0.42 * g.ActiveAttackSmear.Alpha)));
            DrawPolyline(CloseLoop(smearPx), new Color(1.0f, 0.72f, 0.78f, (float)(0.85 * g.ActiveAttackSmear.Alpha)), 2.2f);
        }

        // 6. Diegetic overhead HP / Posture / Ethereal indicator (non-boss)
        if (g.Archetype != GhostArchetype.SextonBoss)
        {
            float bw = 46f;
            var barTop = p + new Vector2(-bw * 0.5f, -(float)(g.Radius * Ppu) - 18f);
            DrawRect(new Rect2(barTop, new Vector2(bw, 5f)), new Color(0.06f, 0.07f, 0.10f, 0.85f));
            DrawRect(new Rect2(barTop, new Vector2(bw * g.Hp / Math.Max(1, g.MaxHp), 5f)),
                g.IsManifested ? new Color(0.92f, 0.32f, 0.36f) : new Color(0.45f, 0.75f, 0.90f));
            // Posture bar below HP
            DrawRect(new Rect2(barTop + new Vector2(0, 6f), new Vector2(bw, 3.5f)), new Color(0.06f, 0.07f, 0.10f, 0.85f));
            DrawRect(new Rect2(barTop + new Vector2(0, 6f), new Vector2(bw * (float)Math.Clamp(g.Posture / g.MaxPosture, 0.0, 1.0), 3.5f)),
                new Color(1.0f, 0.84f, 0.32f));
        }
    }

    private void DrawHunter()
    {
        var pl = Sim.Player;
        var rig = pl.Rig;
        var p = WorldToPx(pl.Position);

        // Ground shadow
        DrawCircle(p + new Vector2(0, 8), 18f, new Color(0.01f, 0.015f, 0.03f, 0.48f));

        // 4-Layer sprite-less procedural parts (Verlet Cloak, 2-Bone IK limbs, QualityMesh2 Torso/Hood/Blade)
        var parts = rig.RenderParts;
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            (Color inner, Color rim) = part.PartId switch
            {
                "cloak_center" or "cloak_left" or "cloak_right" =>
                    (new Color(0.16f, 0.21f, 0.32f), new Color(0.32f, 0.40f, 0.56f)),
                "torso" =>
                    (new Color(0.24f, 0.26f, 0.34f), new Color(0.55f, 0.50f, 0.42f)),
                "hood" =>
                    (new Color(0.18f, 0.23f, 0.34f), new Color(0.86f, 0.76f, 0.54f)),
                "silver_blade" =>
                    (new Color(0.85f, 0.90f, 0.98f), new Color(1.0f, 1.0f, 1.0f)),
                "lantern_chain" =>
                    (new Color(0.76f, 0.62f, 0.30f), new Color(0.98f, 0.86f, 0.48f)),
                _ =>
                    (new Color(0.22f, 0.24f, 0.30f), new Color(0.42f, 0.46f, 0.56f))
            };
            if (pl.Action == PlayerActionState.Dodge)
            {
                inner = inner.Lerp(new Color(0.60f, 0.92f, 1.0f), 0.35f);
                rim = new Color(0.78f, 0.98f, 1.0f);
            }
            else if (pl.Action == PlayerActionState.Hurt)
            {
                inner = new Color(0.92f, 0.26f, 0.30f);
            }
            DrawShadedMesh(part.Mesh, inner, rim);
        }

        // Glowing brass Hunter Lantern at the end of the Verlet lantern chain!
        var lanternPx = WorldToPx(rig.LanternWorldPos);
        DrawCircle(lanternPx, 13f, new Color(1.0f, 0.82f, 0.36f, 0.26f));
        DrawColoredPolygon(MakeRegularPx(lanternPx, 5.5f, 6), new Color(1.0f, 0.92f, 0.55f));

        // Active Parry Guard Arc
        if (pl.ParryArcVisualTimer > 0.0 || pl.PerfectParryFlashTimer > 0.0)
        {
            float aimAng = MathF.Atan2(-(float)pl.AimDir.y, (float)pl.AimDir.x);
            bool perfectFlash = pl.PerfectParryFlashTimer > 0.0;
            var arcCol = perfectFlash
                ? new Color(1.0f, 0.95f, 0.52f, 0.96f)
                : new Color(0.86f, 0.92f, 1.0f, 0.80f);
            DrawArc(p, perfectFlash ? 36f : 30f, aimAng - 1.15f, aimAng + 1.15f, 20, arcCol, perfectFlash ? 5.0f : 3.2f);
        }

        // Exact BezierCurve2 Weapon Smear Polygon (100% identical to active combat hitbox!)
        if (pl.ActiveSmear != null)
        {
            var smearPx = ToPxArray(pl.ActiveSmear.Polygon);
            bool heavyOrRiposte = pl.Action == PlayerActionState.HeavyAttack || pl.Action == PlayerActionState.Riposte;
            var fill = heavyOrRiposte
                ? new Color(1.0f, 0.84f, 0.36f, (float)(0.45 * pl.ActiveSmear.Alpha))
                : new Color(0.82f, 0.92f, 1.0f, (float)(0.38 * pl.ActiveSmear.Alpha));
            var edge = heavyOrRiposte
                ? new Color(1.0f, 0.96f, 0.72f, (float)(0.95 * pl.ActiveSmear.Alpha))
                : new Color(0.95f, 0.98f, 1.0f, (float)(0.90 * pl.ActiveSmear.Alpha));
            DrawColoredPolygon(smearPx, fill);
            DrawPolyline(CloseLoop(smearPx), edge, 2.4f);
        }
    }

    private void DrawReflectedMirrorBeams()
    {
        var beams = Sim.CurrentLight.ReflectedBeams;
        for (int i = 0; i < beams.Count; i++)
        {
            var a = WorldToPx(beams[i].Start);
            var b = WorldToPx(beams[i].End);
            DrawLine(a, b, new Color(1.0f, 0.84f, 0.36f, 0.28f), 26.0f);
            DrawLine(a, b, new Color(1.0f, 0.95f, 0.68f, 0.85f), 5.5f);
        }
    }

    private void DrawProjectiles()
    {
        for (int i = 0; i < Sim.Projectiles.Count; i++)
        {
            var pr = Sim.Projectiles[i];
            var p = WorldToPx(pr.Position);
            var col = pr.ReflectedByPlayer ? new Color(1.0f, 0.88f, 0.40f) : new Color(0.78f, 0.45f, 1.0f);
            DrawCircle(p, 13f, new Color(col.R, col.G, col.B, 0.30f));
            DrawColoredPolygon(MakeRegularPx(p, 7.5f, 4), col);
            DrawPolyline(CloseLoop(MakeRegularPx(p, 7.5f, 4)), Colors.White, 1.5f);
        }
    }

    private void DrawFreehandSaltPreview()
    {
        if (PreviewSaltStroke.Count < 2) return;
        var pts = new Vector2[PreviewSaltStroke.Count];
        for (int i = 0; i < pts.Length; i++) pts[i] = WorldToPx(PreviewSaltStroke[i]);
        DrawPolyline(pts, new Color(0.92f, 0.98f, 1.0f, 0.9f), 3.0f);
    }

    private void DrawEngineeringOverlay()
    {
        // 1. Walkable NavMesh CDT (NavMeshPath2d domain)
        var nav = Sim.Level.WalkableMesh;
        var navCol = new Color(0.20f, 0.85f, 0.55f, 0.24f);
        for (int t = 0; t < nav.Triangles.Count; t++)
        {
            var tr = nav.Triangles[t];
            var a = WorldToPx(nav.Vertices[tr.a]);
            var b = WorldToPx(nav.Vertices[tr.b]);
            var c = WorldToPx(nav.Vertices[tr.c]);
            DrawLine(a, b, navCol, 1.0f);
            DrawLine(b, c, navCol, 1.0f);
            DrawLine(c, a, navCol, 1.0f);
        }

        // 2. Hertel-Mehlhorn ConvexPartition2d pieces on obstacles
        var hmCol = new Color(1.0f, 0.55f, 0.18f, 0.72f);
        for (int oi = 0; oi < Sim.Level.Obstacles.Count; oi++)
        {
            var obs = Sim.Level.Obstacles[oi];
            if (!obs.Active) continue;
            for (int ci = 0; ci < obs.ConvexPieces.Count; ci++)
                DrawPolyline(CloseLoop(ToPxArray(obs.ConvexPieces[ci])), hmCol, 1.6f);
        }

        // 3. Full Visibility2d polygon outline
        if (Sim.CurrentLight.FullVisibility != null)
            DrawPolyline(CloseLoop(ToPxArray(Sim.CurrentLight.FullVisibility)), new Color(1.0f, 0.90f, 0.35f, 0.45f), 1.4f);

        // 4. Ghost NavMeshPath2d funnel paths & Floater MVC Cages
        for (int i = 0; i < Sim.Ghosts.Count; i++)
        {
            var g = Sim.Ghosts[i];
            if (!g.IsAlive) continue;

            if (g.NavPath.Count > 0)
            {
                var pathPts = new Vector2[g.NavPath.Count + 1];
                pathPts[0] = WorldToPx(g.Position);
                for (int k = 0; k < g.NavPath.Count; k++)
                    pathPts[k + 1] = WorldToPx(g.NavPath[k]);
                DrawPolyline(pathPts, new Color(0.30f, 0.95f, 1.0f, 0.90f), 2.2f);
            }

            if (g.CageDeformer != null)
            {
                var cage = new Vector2[g.CageDeformer.DeformedCage.Length + 1];
                for (int k = 0; k < g.CageDeformer.DeformedCage.Length; k++)
                    cage[k] = WorldToPx(g.CageDeformer.DeformedCage[k]);
                cage[^1] = cage[0];
                DrawPolyline(cage, new Color(0.95f, 0.35f, 0.95f, 0.85f), 1.6f);
            }
        }

        // 5. Hunter 2-Bone IK Skeleton overlay
        var rig = Sim.Player.Rig;
        var boneCol = new Color(0.35f, 1.0f, 0.55f, 0.95f);
        DrawBone(rig.Pelvis, rig.Torso, boneCol);
        DrawBone(rig.Torso, rig.Head, boneCol);
        DrawBone(rig.WeaponShoulder, rig.WeaponElbow, boneCol);
        DrawBone(rig.WeaponElbow, rig.WeaponHand, boneCol);
        DrawBone(rig.WeaponHand, rig.BladeTip, new Color(1.0f, 0.95f, 0.45f));
        DrawBone(rig.LanternShoulder, rig.LanternElbow, boneCol);
        DrawBone(rig.LanternElbow, rig.LanternHand, boneCol);
        DrawBone(rig.LeftHip, rig.LeftKnee, boneCol);
        DrawBone(rig.LeftKnee, rig.LeftFoot, boneCol);
        DrawBone(rig.RightHip, rig.RightKnee, boneCol);
        DrawBone(rig.RightKnee, rig.RightFoot, boneCol);
    }

    private void DrawBone(Vector2d a, Vector2d b, Color col)
    {
        var pa = WorldToPx(a);
        var pb = WorldToPx(b);
        DrawLine(pa, pb, col, 2.0f);
        DrawCircle(pa, 3.0f, Colors.White);
        DrawCircle(pb, 3.0f, col);
    }

    private void DrawShadedMesh(PolygonMesh2d mesh, Color innerColor, Color rimColor, Vector2 offsetPx = default)
    {
        int tc = mesh.Triangles.Length;
        if (tc == 0) return;

        var pts = new Vector2[tc * 3];
        var cols = new Color[tc * 3];
        bool hasDist = mesh.EdgeDistance.Length == mesh.Positions.Length;

        for (int i = 0; i < tc; i++)
        {
            var t = mesh.Triangles[i];
            int o = i * 3;
            pts[o] = WorldToPx(mesh.Positions[t.a]) + offsetPx;
            pts[o + 1] = WorldToPx(mesh.Positions[t.b]) + offsetPx;
            pts[o + 2] = WorldToPx(mesh.Positions[t.c]) + offsetPx;

            float da = hasDist ? (float)mesh.EdgeDistance[t.a] : 0.5f;
            float db = hasDist ? (float)mesh.EdgeDistance[t.b] : 0.5f;
            float dc = hasDist ? (float)mesh.EdgeDistance[t.c] : 0.5f;

            cols[o] = rimColor.Lerp(innerColor, da);
            cols[o + 1] = rimColor.Lerp(innerColor, db);
            cols[o + 2] = rimColor.Lerp(innerColor, dc);
        }
        DrawPrimitive(pts, cols, Array.Empty<Vector2>());
    }

    private static Vector2[] ToPxArray(Polygon2d poly)
    {
        var pts = new Vector2[poly.VertexCount];
        for (int i = 0; i < pts.Length; i++) pts[i] = WorldToPx(poly[i]);
        return pts;
    }

    private static Vector2[] CloseLoop(Vector2[] pts)
    {
        if (pts.Length == 0) return pts;
        var loop = new Vector2[pts.Length + 1];
        Array.Copy(pts, loop, pts.Length);
        loop[^1] = pts[0];
        return loop;
    }

    private static Vector2[] MakeRegularPx(Vector2 center, float radius, int sides)
    {
        var pts = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = MathF.Tau * i / sides - MathF.PI * 0.5f;
            pts[i] = center + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
        }
        return pts;
    }
}
