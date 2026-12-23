using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// 100% sprite-less Godot 4.8 polygon renderer for Lantern Lane — Vigil.
/// Combines:
/// <list type="bullet">
///   <item>Y-sorted 3/4 extruded chapel stonework &amp; brittle fractureable pillars (<c>poly_surface.gdshader</c>),</item>
///   <item>Dedicated per-ghost <see cref="MeshInstance2D"/> nodes running <c>ghost_ethereal.gdshader</c> with <c>UV.x = EdgeDistance</c>,</item>
///   <item>Live <c>Visibility2d</c> additive lantern cone &amp; ambient halo (<c>lantern_visibility.gdshader</c>) + reflected mirror beams,</item>
///   <item>Godot <see cref="PhysicsServer2D"/> Voronoi shard transforms (<see cref="VigilShardPhysics2d"/>),</item>
///   <item>4-layer procedural Hunter rig (2-Bone LBS limbs + Verlet cloak &amp; lantern chain + Bezier smear),</item>
///   <item>Geometric sparks, Shrine embers, Dodge Dash afterimages, diegetic world prompts, and <c>[F3]</c> g3 debug overlay.</item>
/// </list>
/// </summary>
public partial class VigilPolygonRenderer : Node2D
{
    public const float Ppu = 48.0f;
    public const float WorldHeightPx = 34.0f * Ppu;

    public VigilSimulation Sim { get; set; } = null!;
    public VigilShardPhysics2d? ShardPhysics { get; set; }
    public VigilVfxSystem? Vfx { get; set; }
    public bool ShowDebug { get; set; }
    public IReadOnlyList<Vector2d> PreviewSaltStroke { get; set; } = Array.Empty<Vector2d>();

    private Polygon2D coneLightNode = null!;
    private Polygon2D ambientLightNode = null!;
    private ShaderMaterial coneMat = null!;
    private ShaderMaterial ambientMat = null!;
    private Shader ghostShader = null!;
    private readonly List<Polygon2D> extraConeNodes = new();
    private readonly Dictionary<int, GhostVisualNode> ghostVisuals = new();

    private sealed class GhostVisualNode
    {
        public MeshInstance2D Node = null!;
        public ArrayMesh Mesh = null!;
        public ShaderMaterial Material = null!;
    }

    public override void _Ready()
    {
        var surfaceShader = GD.Load<Shader>("res://Shaders/poly_surface.gdshader");
        Material = new ShaderMaterial { Shader = surfaceShader };

        ghostShader = GD.Load<Shader>("res://Shaders/ghost_ethereal.gdshader");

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

    public void ResetGhostVisualPool()
    {
        foreach (var gv in ghostVisuals.Values)
            gv.Node.QueueFree();
        ghostVisuals.Clear();
    }

    public void SyncDynamicNodes()
    {
        SyncLightNodes();
        SyncGhostShaderMeshes();
    }

    private void SyncLightNodes()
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

        int extraNeeded = Math.Max(0, light.ConePolygons.Count - 1);
        while (extraConeNodes.Count < extraNeeded)
        {
            var n = new Polygon2D { ZIndex = 4, Material = coneMat };
            AddChild(n);
            extraConeNodes.Add(n);
        }
        for (int i = 0; i < extraConeNodes.Count; i++)
            extraConeNodes[i].Polygon = i < extraNeeded ? ToPxArray(light.ConePolygons[i + 1]) : Array.Empty<Vector2>();
    }

    /// <summary>
    /// Updates dedicated per-ghost <see cref="MeshInstance2D"/> nodes running <c>ghost_ethereal.gdshader</c>
    /// directly from each ghost's deformed <see cref="PolygonMesh2d"/> (CageDeformer2d / SoftBlobBody2d).
    /// </summary>
    private void SyncGhostShaderMeshes()
    {
        var activeIds = new HashSet<int>();
        for (int i = 0; i < Sim.Ghosts.Count; i++)
        {
            var g = Sim.Ghosts[i];
            if (!g.IsAlive) continue;
            activeIds.Add(g.Id);

            if (!ghostVisuals.TryGetValue(g.Id, out var gv))
            {
                var mat = new ShaderMaterial { Shader = ghostShader };
                var mesh = new ArrayMesh();
                var node = new MeshInstance2D { Mesh = mesh, Material = mat, ZIndex = 2 };
                AddChild(node);
                gv = new GhostVisualNode { Node = node, Mesh = mesh, Material = mat };
                ghostVisuals[g.Id] = gv;
            }

            gv.Node.Visible = true;
            float manifest = g.IsManifested ? 1.0f : (float)Math.Clamp(g.ManifestMeter, 0.0, 1.0);
            gv.Material.SetShaderParameter("manifest_amount", manifest);
            gv.Material.SetShaderParameter("flash_white", (float)Math.Clamp(g.FlashWhiteTimer / 0.14, 0.0, 1.0));
            gv.Material.SetShaderParameter("parry_telegraph", g.IsInParryFlashWindow ? 1.0f : 0.0f);
            gv.Material.SetShaderParameter("stagger_glow", g.State == GhostAiState.Staggered ? 1.0f : 0.0f);
            gv.Material.SetShaderParameter("teleport_blink", (float)Math.Clamp(g.TeleportBlinkVisualTimer / 0.45, 0.0, 1.0));

            (Color baseInner, Color baseRim) = GetGhostColors(g);
            UpdateArrayMesh(gv.Mesh, g.BodyMesh, baseInner, baseRim);
        }

        foreach (var kv in ghostVisuals)
            if (!activeIds.Contains(kv.Key))
                kv.Value.Node.Visible = false;
    }

    private static (Color Inner, Color Rim) GetGhostColors(GhostEntity g) => g.Archetype switch
    {
        GhostArchetype.LanternStalker => (new Color(0.14f, 0.48f, 0.62f), new Color(0.42f, 0.96f, 0.92f)),
        GhostArchetype.ChainWarden => (new Color(0.24f, 0.28f, 0.46f), new Color(0.62f, 0.78f, 0.98f)),
        GhostArchetype.MirrorWraith => (new Color(0.38f, 0.22f, 0.66f), new Color(0.84f, 0.64f, 1.0f)),
        _ => g.BossPhase2
            ? (new Color(0.56f, 0.14f, 0.30f), new Color(1.0f, 0.60f, 0.36f))
            : (new Color(0.28f, 0.18f, 0.44f), new Color(0.76f, 0.84f, 1.0f))
    };

    private static void UpdateArrayMesh(ArrayMesh target, PolygonMesh2d src, Color innerColor, Color rimColor)
    {
        int tc = src.Triangles.Length;
        if (tc == 0) return;

        var verts = new Vector2[tc * 3];
        var uvs = new Vector2[tc * 3];
        var cols = new Color[tc * 3];
        bool hasDist = src.EdgeDistance.Length == src.Positions.Length;

        for (int i = 0; i < tc; i++)
        {
            var t = src.Triangles[i];
            int o = i * 3;
            verts[o] = WorldToPx(src.Positions[t.a]);
            verts[o + 1] = WorldToPx(src.Positions[t.b]);
            verts[o + 2] = WorldToPx(src.Positions[t.c]);

            float da = hasDist ? (float)src.EdgeDistance[t.a] : 0.5f;
            float db = hasDist ? (float)src.EdgeDistance[t.b] : 0.5f;
            float dc = hasDist ? (float)src.EdgeDistance[t.c] : 0.5f;

            uvs[o] = new Vector2(da, 0f);
            uvs[o + 1] = new Vector2(db, 0f);
            uvs[o + 2] = new Vector2(dc, 0f);

            cols[o] = rimColor.Lerp(innerColor, da);
            cols[o + 1] = rimColor.Lerp(innerColor, db);
            cols[o + 2] = rimColor.Lerp(innerColor, dc);
        }

        target.ClearSurfaces();
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        target.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    }

    public override void _Draw()
    {
        if (Sim == null) return;

        DrawChapelFloor();
        DrawGroundPropsAndTraps();
        DrawDashAfterimages();
        DrawYSortedWorld();
        DrawReflectedMirrorBeams();
        DrawProjectiles();
        DrawVfxSparksAndRings();
        DrawWorldInteractPrompt();
        DrawFreehandSaltPreview();

        if (ShowDebug)
            DrawEngineeringOverlay();
    }

    private void DrawChapelFloor()
    {
        var outerPx = ToPxArray(Sim.Level.OuterBoundary);
        DrawColoredPolygon(outerPx, new Color(0.070f, 0.082f, 0.118f));

        for (int ri = 0; ri < Sim.Rooms.Count; ri++)
        {
            var r = Sim.Rooms[ri];
            var col = ri switch
            {
                0 => new Color(0.095f, 0.110f, 0.148f),
                1 => new Color(0.082f, 0.092f, 0.130f),
                2 => new Color(0.075f, 0.098f, 0.142f),
                _ => new Color(0.102f, 0.082f, 0.122f)
            };
            var rect = new Rect2(
                (float)(r.Bounds.Min.x * Ppu),
                WorldHeightPx - (float)(r.Bounds.Max.y * Ppu),
                (float)(r.Bounds.Width * Ppu),
                (float)(r.Bounds.Height * Ppu));
            DrawRect(rect, col);
        }

        // Architectural chapel floor inlays (Nave aisle carpet + Sanctuary Boss octagon sigil)
        if (Sim.Rooms.Count >= 4)
        {
            // Ruined Nave central ceremonial runner
            var naveRunner = new Rect2(
                (float)(9.6 * Ppu),
                WorldHeightPx - (float)(26.6 * Ppu),
                (float)(14.4 * Ppu),
                (float)(3.2 * Ppu));
            DrawRect(naveRunner, new Color(0.16f, 0.11f, 0.15f, 0.55f));
            DrawRect(naveRunner, new Color(0.45f, 0.36f, 0.24f, 0.40f), filled: false, width: 2.0f);

            // Bell Sanctuary octagonal ritual floor ring around the Boss
            var bossFloor = WorldToPx(new Vector2d(33.0, 8.0));
            DrawPolyline(CloseLoop(MakeRegularPx(bossFloor, 5.2f * Ppu, 8)), new Color(0.48f, 0.36f, 0.32f, 0.36f), 3.0f);
            DrawPolyline(CloseLoop(MakeRegularPx(bossFloor, 3.4f * Ppu, 8)), new Color(0.76f, 0.54f, 0.30f, 0.25f), 2.0f);
        }

        // Subtle stone flagstone grid
        var gridCol = new Color(0.15f, 0.17f, 0.23f, 0.30f);
        var bounds = Sim.Level.OuterBoundary.Bounds;
        for (int x = (int)bounds.Min.x; x <= (int)bounds.Max.x; x += 2)
            DrawLine(WorldToPx(new Vector2d(x, bounds.Min.y)), WorldToPx(new Vector2d(x, bounds.Max.y)), gridCol, 1.0f);
        for (int y = (int)bounds.Min.y; y <= (int)bounds.Max.y; y += 2)
            DrawLine(WorldToPx(new Vector2d(bounds.Min.x, y)), WorldToPx(new Vector2d(bounds.Max.x, y)), gridCol, 1.0f);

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
                rimColor: new Color(0.95f, 0.98f, 1.0f, 0.58f * fade));
            var ring = CloseLoop(ToPxArray(s.Cell.OuterPolygon));
            DrawPolyline(ring, new Color(0.92f, 0.96f, 1.0f, 0.88f * fade), 2.6f);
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

        // 3. Bell Lures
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

        // 4. Mirror Prisms (permanent, player-placed, and Boss Phase 2 summoned mirrors!)
        for (int i = 0; i < Sim.MirrorPrisms.Count; i++)
        {
            var m = Sim.MirrorPrisms[i];
            var seg = m.ToSegmentDef();
            var a = WorldToPx(seg.A);
            var b = WorldToPx(seg.B);
            DrawLine(a, b, new Color(0.84f, 0.66f, 0.28f), 7.5f);
            DrawLine(a, b, new Color(0.76f, 0.97f, 1.0f), 3.2f);
            var mid = (a + b) * 0.5f;
            var nPx = new Vector2((float)seg.Normal.x, -(float)seg.Normal.y) * 16f;
            DrawLine(mid, mid + nPx, new Color(1.0f, 0.90f, 0.52f, 0.8f), 1.8f);
        }

        // 5. Shrines with Ori-style warm layered sanctuary halo
        for (int i = 0; i < Sim.Shrines.Count; i++)
        {
            var sh = Sim.Shrines[i];
            var p = WorldToPx(sh.Position);
            float pulse = 0.88f + 0.12f * MathF.Sin((float)Sim.SimTime * 3.5f);
            DrawCircle(p, 68f * pulse, new Color(1.0f, 0.74f, 0.28f, 0.08f));
            DrawCircle(p, 38f * pulse, new Color(1.0f, 0.80f, 0.34f, 0.18f));
            DrawPolyline(CloseLoop(MakeRegularPx(p, 30f, 8)), new Color(0.96f, 0.80f, 0.38f, 0.35f), 1.5f);
            DrawColoredPolygon(MakeRegularPx(p, 16f, 8), new Color(0.24f, 0.27f, 0.34f));
            DrawColoredPolygon(MakeRegularPx(p, 9f * pulse, 6), new Color(1.0f, 0.88f, 0.46f));
            DrawPolyline(CloseLoop(MakeRegularPx(p, 16f, 8)), new Color(0.96f, 0.80f, 0.38f, 0.88f), 2.0f);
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

        // 7. Sparse World Pickups
        for (int i = 0; i < Sim.Pickups.Count; i++)
        {
            var pk = Sim.Pickups[i];
            if (pk.Collected) continue;
            var p = WorldToPx(pk.Position);
            float bob = MathF.Sin((float)Sim.SimTime * 3.2f + pk.Id) * 4f;
            var col = pk.GrantsRelic.HasValue ? new Color(0.98f, 0.82f, 0.34f) : new Color(0.42f, 0.92f, 0.98f);
            DrawCircle(p, 24f, new Color(col.R, col.G, col.B, 0.16f));
            DrawColoredPolygon(MakeRegularPx(p + new Vector2(0, bob), 10f, pk.GrantsRelic.HasValue ? 4 : 6), col);
            DrawPolyline(CloseLoop(MakeRegularPx(p + new Vector2(0, bob), 10f, pk.GrantsRelic.HasValue ? 4 : 6)), Colors.White, 1.6f);
        }
    }

    private void DrawDashAfterimages()
    {
        if (Vfx == null) return;
        for (int i = 0; i < Vfx.Afterimages.Count; i++)
        {
            var img = Vfx.Afterimages[i];
            float a = img.Life / MathF.Max(0.01f, img.MaxLife);
            var inner = new Color(img.Tint.R, img.Tint.G, img.Tint.B, img.Tint.A * a);
            var rim = new Color(
                MathF.Min(1f, img.Tint.R + 0.24f),
                MathF.Min(1f, img.Tint.G + 0.24f),
                MathF.Min(1f, img.Tint.B + 0.24f),
                MathF.Min(1f, img.Tint.A * 1.25f) * a);
            for (int mi = 0; mi < img.Meshes.Count; mi++)
                DrawShadedMesh(img.Meshes[mi], inner, rim);
        }
    }

    private void DrawYSortedWorld()
    {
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
            items.Add((-g.Position.y, () => DrawGhostOverlays(g)));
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

        var shadowRing = new Vector2[baseRing.Length];
        for (int i = 0; i < baseRing.Length; i++) shadowRing[i] = baseRing[i] + new Vector2(9f, 9f);
        DrawColoredPolygon(shadowRing, new Color(0.01f, 0.015f, 0.03f, 0.52f));

        var sideCol = obs.Kind switch
        {
            ObstacleKind.BrittlePillar => new Color(0.24f, 0.21f, 0.24f),
            ObstacleKind.ShortcutGate => new Color(0.28f, 0.21f, 0.17f),
            _ => new Color(0.13f, 0.15f, 0.21f)
        };
        int n = baseRing.Length;
        for (int i = 0; i < n; i++)
        {
            var a = baseRing[i];
            var b = baseRing[(i + 1) % n];
            DrawColoredPolygon(new[] { a, b, b + topOffset, a + topOffset }, sideCol);
        }

        Color innerCol, rimCol;
        switch (obs.Kind)
        {
            case ObstacleKind.BrittlePillar:
                innerCol = new Color(0.32f, 0.29f, 0.33f);
                rimCol = new Color(0.58f, 0.50f, 0.42f);
                break;
            case ObstacleKind.ShortcutGate:
                innerCol = new Color(0.42f, 0.29f, 0.21f);
                rimCol = new Color(0.86f, 0.64f, 0.32f);
                break;
            default:
                innerCol = new Color(0.18f, 0.21f, 0.28f);
                rimCol = new Color(0.30f, 0.35f, 0.46f);
                break;
        }
        DrawShadedMesh(obs.TopMesh, innerCol, rimCol, topOffset);

        if (obs.Kind == ObstacleKind.BrittlePillar)
        {
            var c = WorldToPx(obs.Center) + topOffset;
            var crackCol = new Color(1.0f, 0.74f, 0.32f, 0.90f);
            DrawLine(c + new Vector2(-14, -8), c + new Vector2(4, 3), crackCol, 2.2f);
            DrawLine(c + new Vector2(4, 3), c + new Vector2(15, -9), crackCol, 1.9f);
            DrawLine(c + new Vector2(4, 3), c + new Vector2(-2, 16), crackCol, 1.9f);
        }
    }

    private void DrawVoronoiShard(FracturedShard2d sh)
    {
        float alpha = (float)Math.Clamp(sh.LifeRemaining / Math.Min(1.5, sh.MaxLife), 0.0, 1.0);

        Vector2 centerPx;
        float angleRad;
        if (ShardPhysics != null && ShardPhysics.TryGetVisualTransform(sh.Id, out var physPos, out var physRot))
        {
            centerPx = physPos;
            angleRad = -physRot;
        }
        else
        {
            centerPx = WorldToPx(sh.Position);
            angleRad = (float)sh.Angle;
        }

        float cos = MathF.Cos(angleRad);
        float sin = MathF.Sin(angleRad);
        var liftPx = new Vector2(0, -(float)(sh.Height * 24.0));

        DrawCircle(centerPx, 6f * alpha, new Color(0, 0, 0, 0.32f * alpha));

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
            "bone" => new Color(0.90f, 0.85f, 0.74f, alpha),
            "ectoplasm" => new Color(0.45f, 0.94f, 0.98f, alpha * 0.88f),
            _ => new Color(0.40f, 0.37f, 0.43f, alpha)
        };
        DrawColoredPolygon(pts, fill);
        DrawPolyline(CloseLoop(pts), new Color(1.0f, 0.92f, 0.74f, alpha * 0.78f), 1.4f);
    }

    /// <summary>
    /// Draws ghost ground shadow, Verlet trailing wisp, Voronoi bone armor shell, glowing eyes,
    /// crisp 3-phase telegraph &amp; PARRY FLASH ring, active attack smear, and overhead HP/Posture bars.
    /// The ghost's main body mesh itself is rendered by its dedicated <see cref="MeshInstance2D"/>
    /// with <c>ghost_ethereal.gdshader</c> (synced in <see cref="SyncGhostShaderMeshes"/>)!
    /// </summary>
    private void DrawGhostOverlays(GhostEntity g)
    {
        var p = WorldToPx(g.Position);
        float manifest = g.IsManifested ? 1.0f : (float)Math.Clamp(g.ManifestMeter, 0.0, 1.0);
        float alpha = 0.36f + manifest * 0.62f;

        DrawCircle(p + new Vector2(0, 12), (float)(g.Radius * Ppu * 0.75), new Color(0.01f, 0.02f, 0.05f, 0.38f * alpha));

        // Trailing Verlet wisp ribbon
        var wispMesh = g.TrailingWisp.BuildRibbonMesh(g.Radius * 0.65, 0.08, subdivisions: 7);
        DrawShadedMesh(wispMesh,
            innerColor: new Color(0.26f, 0.62f, 0.82f, 0.42f * alpha),
            rimColor: new Color(0.58f, 0.92f, 1.0f, 0.16f * alpha));

        // Voronoi-shatterable bone/iron armor shell overlay
        if (g.HasArmorShell && g.ArmorShellMesh != null)
        {
            DrawShadedMesh(g.ArmorShellMesh,
                innerColor: new Color(0.76f, 0.72f, 0.64f, 0.94f),
                rimColor: new Color(0.98f, 0.94f, 0.84f, 0.98f));
        }

        // Eyes & crisp telegraph rings
        var eyeDir = new Vector2((float)g.FacingDir.x, -(float)g.FacingDir.y);
        var eyePerp = new Vector2(-eyeDir.Y, eyeDir.X);
        var eyeCol = g.IsInParryFlashWindow ? new Color(1.0f, 0.96f, 0.55f) : (g.IsManifested ? new Color(1.0f, 0.84f, 0.36f) : new Color(0.55f, 0.96f, 1.0f));
        DrawCircle(p + eyeDir * 10f + eyePerp * 6f, 3.4f, eyeCol);
        DrawCircle(p + eyeDir * 10f - eyePerp * 6f, 3.4f, eyeCol);

        if (g.State == GhostAiState.Windup && g.CurrentAttack != null)
        {
            float windT = (float)Math.Clamp(g.StateTimer / Math.Max(0.05, g.CurrentAttack.WindupSec), 0.0, 1.0);
            float rad = (float)(g.Radius * Ppu * (1.75 - windT * 0.6));
            if (g.IsInParryFlashWindow)
            {
                DrawArc(p, rad, 0, MathF.Tau, 28, new Color(1.0f, 0.95f, 0.45f, 0.98f), 4.4f);
                DrawLine(p + new Vector2(-24, 0), p + new Vector2(24, 0), Colors.White, 2.8f);
                DrawLine(p + new Vector2(0, -24), p + new Vector2(0, 24), Colors.White, 2.8f);
            }
            else
            {
                DrawArc(p, rad, 0, MathF.Tau, 24, new Color(0.96f, 0.34f, 0.42f, 0.58f + windT * 0.35f), 2.6f);
            }
        }
        else if (g.State == GhostAiState.Staggered)
        {
            DrawArc(p, (float)(g.Radius * Ppu * 1.38), 0, MathF.Tau, 28, new Color(1.0f, 0.86f, 0.25f, 0.96f), 3.6f);
        }

        if (g.ActiveAttackSmear != null)
        {
            var smearPx = ToPxArray(g.ActiveAttackSmear.Polygon);
            DrawColoredPolygon(smearPx, new Color(0.96f, 0.30f, 0.44f, (float)(0.44 * g.ActiveAttackSmear.Alpha)));
            DrawPolyline(CloseLoop(smearPx), new Color(1.0f, 0.74f, 0.80f, (float)(0.88 * g.ActiveAttackSmear.Alpha)), 2.4f);
        }

        if (g.Archetype != GhostArchetype.SextonBoss)
        {
            float bw = 48f;
            var barTop = p + new Vector2(-bw * 0.5f, -(float)(g.Radius * Ppu) - 20f);
            DrawRect(new Rect2(barTop, new Vector2(bw, 5f)), new Color(0.05f, 0.06f, 0.10f, 0.88f));
            DrawRect(new Rect2(barTop, new Vector2(bw * g.Hp / Math.Max(1, g.MaxHp), 5f)),
                g.IsManifested ? new Color(0.92f, 0.30f, 0.36f) : new Color(0.45f, 0.76f, 0.92f));
            DrawRect(new Rect2(barTop + new Vector2(0, 6f), new Vector2(bw, 3.5f)), new Color(0.05f, 0.06f, 0.10f, 0.88f));
            DrawRect(new Rect2(barTop + new Vector2(0, 6f), new Vector2(bw * (float)Math.Clamp(g.Posture / g.MaxPosture, 0.0, 1.0), 3.5f)),
                new Color(1.0f, 0.84f, 0.32f));
        }
    }

    private void DrawHunter()
    {
        var pl = Sim.Player;
        var rig = pl.Rig;
        var p = WorldToPx(pl.Position);

        DrawCircle(p + new Vector2(0, 8), 18f, new Color(0.01f, 0.015f, 0.03f, 0.50f));

        var parts = rig.RenderParts;
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            (Color inner, Color rim) = part.PartId switch
            {
                "cloak_center" or "cloak_left" or "cloak_right" =>
                    (new Color(0.15f, 0.20f, 0.31f), new Color(0.34f, 0.44f, 0.62f)),
                "torso" =>
                    (new Color(0.24f, 0.26f, 0.35f), new Color(0.60f, 0.54f, 0.44f)),
                "hood" =>
                    (new Color(0.18f, 0.23f, 0.35f), new Color(0.90f, 0.80f, 0.56f)),
                "silver_blade" =>
                    (new Color(0.86f, 0.92f, 1.0f), new Color(1.0f, 1.0f, 1.0f)),
                "lantern_chain" =>
                    (new Color(0.76f, 0.62f, 0.30f), new Color(0.98f, 0.86f, 0.48f)),
                _ =>
                    (new Color(0.22f, 0.25f, 0.32f), new Color(0.45f, 0.50f, 0.60f))
            };
            if (pl.Action == PlayerActionState.Dodge)
            {
                inner = inner.Lerp(new Color(0.56f, 0.94f, 1.0f), 0.38f);
                rim = new Color(0.80f, 0.98f, 1.0f);
            }
            else if (pl.Action == PlayerActionState.Hurt)
            {
                inner = new Color(0.94f, 0.24f, 0.30f);
            }
            DrawShadedMesh(part.Mesh, inner, rim);
        }

        // Glowing Hunter Lantern at tip of Verlet chain
        var lanternPx = WorldToPx(rig.LanternWorldPos);
        DrawCircle(lanternPx, 15f, new Color(1.0f, 0.82f, 0.36f, 0.28f));
        DrawColoredPolygon(MakeRegularPx(lanternPx, 5.5f, 6), new Color(1.0f, 0.93f, 0.56f));

        // Active Parry Guard Arc
        if (pl.ParryArcVisualTimer > 0.0 || pl.PerfectParryFlashTimer > 0.0)
        {
            float aimAng = MathF.Atan2(-(float)pl.AimDir.y, (float)pl.AimDir.x);
            bool perfectFlash = pl.PerfectParryFlashTimer > 0.0;
            var arcCol = perfectFlash
                ? new Color(1.0f, 0.96f, 0.52f, 0.98f)
                : new Color(0.86f, 0.94f, 1.0f, 0.82f);
            DrawArc(p, perfectFlash ? 38f : 31f, aimAng - 1.18f, aimAng + 1.18f, 22, arcCol, perfectFlash ? 5.2f : 3.2f);
        }

        // Exact BezierCurve2 Weapon Smear Polygon
        if (pl.ActiveSmear != null)
        {
            var smearPx = ToPxArray(pl.ActiveSmear.Polygon);
            bool heavyOrRiposte = pl.Action == PlayerActionState.HeavyAttack || pl.Action == PlayerActionState.Riposte;
            var fill = heavyOrRiposte
                ? new Color(1.0f, 0.84f, 0.36f, (float)(0.48 * pl.ActiveSmear.Alpha))
                : new Color(0.82f, 0.92f, 1.0f, (float)(0.40 * pl.ActiveSmear.Alpha));
            var edge = heavyOrRiposte
                ? new Color(1.0f, 0.96f, 0.72f, (float)(0.96 * pl.ActiveSmear.Alpha))
                : new Color(0.96f, 0.98f, 1.0f, (float)(0.92 * pl.ActiveSmear.Alpha));
            DrawColoredPolygon(smearPx, fill);
            DrawPolyline(CloseLoop(smearPx), edge, 2.5f);
        }
    }

    private void DrawReflectedMirrorBeams()
    {
        var beams = Sim.CurrentLight.ReflectedBeams;
        for (int i = 0; i < beams.Count; i++)
        {
            var a = WorldToPx(beams[i].Start);
            var b = WorldToPx(beams[i].End);
            DrawLine(a, b, new Color(1.0f, 0.84f, 0.36f, 0.30f), 28.0f);
            DrawLine(a, b, new Color(1.0f, 0.96f, 0.70f, 0.88f), 5.5f);
        }
    }

    private void DrawProjectiles()
    {
        for (int i = 0; i < Sim.Projectiles.Count; i++)
        {
            var pr = Sim.Projectiles[i];
            var p = WorldToPx(pr.Position);
            var col = pr.ReflectedByPlayer ? new Color(1.0f, 0.88f, 0.40f) : new Color(0.80f, 0.45f, 1.0f);
            DrawCircle(p, 14f, new Color(col.R, col.G, col.B, 0.32f));
            DrawColoredPolygon(MakeRegularPx(p, 7.5f, 4), col);
            DrawPolyline(CloseLoop(MakeRegularPx(p, 7.5f, 4)), Colors.White, 1.6f);
        }
    }

    private void DrawVfxSparksAndRings()
    {
        if (Vfx == null) return;
        for (int i = 0; i < Vfx.Rings.Count; i++)
        {
            var r = Vfx.Rings[i];
            float t = 1f - (r.Life / MathF.Max(0.01f, r.MaxLife));
            float rad = r.StartRadius + (r.EndRadius - r.StartRadius) * (1f - MathF.Pow(1f - t, 2f));
            var col = new Color(r.Color.R, r.Color.G, r.Color.B, (1f - t) * 0.90f);
            DrawArc(r.CenterPx, rad, 0, MathF.Tau, 32, col, r.Width * (1f - t * 0.5f));
        }

        for (int i = 0; i < Vfx.Sparks.Count; i++)
        {
            var s = Vfx.Sparks[i];
            float a = s.Life / MathF.Max(0.01f, s.MaxLife);
            var col = new Color(s.Color.R, s.Color.G, s.Color.B, s.Color.A * a);
            var pts = MakeRotatedRegularPx(s.PosPx, s.Size * (0.4f + 0.6f * a), s.Sides, s.Angle);
            DrawColoredPolygon(pts, col);
        }
    }

    private void DrawWorldInteractPrompt()
    {
        var prompt = Sim.GetNearbyInteractPrompt();
        if (!prompt.HasValue) return;
        var (worldPos, label, isRiposte) = prompt.Value;
        var p = WorldToPx(worldPos);
        var font = ThemeDB.FallbackFont;
        float w = label.Length * 7.8f + 22f;
        var rect = new Rect2(p.X - w * 0.5f, p.Y - 22f, w, 24f);
        DrawRect(rect, new Color(0.04f, 0.05f, 0.09f, 0.88f));
        DrawRect(rect, isRiposte ? new Color(1.0f, 0.86f, 0.28f) : new Color(0.68f, 0.88f, 0.98f), filled: false, width: 1.6f);
        DrawString(font, new Vector2(rect.Position.X + 8f, rect.Position.Y + 16f), label,
            HorizontalAlignment.Center, w - 16f, 12,
            isRiposte ? new Color(1.0f, 0.94f, 0.52f) : new Color(0.92f, 0.96f, 1.0f));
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

        var hmCol = new Color(1.0f, 0.55f, 0.18f, 0.72f);
        for (int oi = 0; oi < Sim.Level.Obstacles.Count; oi++)
        {
            var obs = Sim.Level.Obstacles[oi];
            if (!obs.Active) continue;
            for (int ci = 0; ci < obs.ConvexPieces.Count; ci++)
                DrawPolyline(CloseLoop(ToPxArray(obs.ConvexPieces[ci])), hmCol, 1.6f);
        }

        if (Sim.CurrentLight.FullVisibility != null)
            DrawPolyline(CloseLoop(ToPxArray(Sim.CurrentLight.FullVisibility)), new Color(1.0f, 0.90f, 0.35f, 0.45f), 1.4f);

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
        // CanvasItem.DrawPrimitive takes at most 4 points and draws nothing for a whole mesh
        var indices = new int[pts.Length];
        for (int i = 0; i < indices.Length; i++) indices[i] = i;
        RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), indices, pts, cols);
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

    private static Vector2[] MakeRegularPx(Vector2 center, float radius, int sides) =>
        MakeRotatedRegularPx(center, radius, sides, -MathF.PI * 0.5f);

    private static Vector2[] MakeRotatedRegularPx(Vector2 center, float radius, int sides, float angleOffset)
    {
        var pts = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = MathF.Tau * i / sides + angleOffset;
            pts[i] = center + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
        }
        return pts;
    }
}
