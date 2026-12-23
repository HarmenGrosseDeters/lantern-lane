using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Villa;

/// <summary>
/// Runtime obstacle wrapping a <see cref="LevelObstacle"/> with separate movement and light-blocking flags,
/// allowing Conservatory glass partitions to block navigation while letting lantern and lightning light pass through.
/// </summary>
public sealed class VillaObstacleState
{
    public VillaObstacleDef Def { get; }
    public LevelObstacle Geometry { get; }
    public bool Active
    {
        get => Geometry.Active;
        set => Geometry.Active = value;
    }

    public GeneralPolygon2d Polygon
    {
        get => Geometry.Polygon;
        set => ReplacedPolygon = value;
    }

    internal GeneralPolygon2d? ReplacedPolygon { get; set; }

    public VillaObstacleState(VillaObstacleDef def, LevelObstacle geometry)
    {
        Def = def;
        Geometry = geometry;
    }
}

/// <summary>
/// Dual-layer geometry manager for the 60 x 40 m Villa:
/// - Movement layer (<see cref="MovementLevel"/>): includes all active movement-blocking obstacles (walls, furniture, pillars, glass partitions, closed shortcut gate) for collision and <see cref="NavMeshPath2d"/>.
/// - Light layer (<see cref="LightVisibilityMesh"/> / <see cref="LightVisibilitySolver"/>): includes only active light-blocking obstacles, letting light pass cleanly through Conservatory glass partitions.
/// </summary>
public sealed class VillaGeometry
{
    public VillaLayout Layout { get; }
    public VigilLevelGeometry MovementLevel { get; }
    public List<VillaObstacleState> Obstacles { get; }

    public ConstrainedMesh2 LightVisibilityMesh { get; private set; } = null!;
    public Visibility2d LightVisibilitySolver { get; private set; } = null!;
    public int LightRebuildVersion { get; private set; }

    public VillaGeometry(VillaLayout layout, double agentRadius = 0.45)
    {
        Layout = layout;
        var levelObstacles = new List<LevelObstacle>(layout.Obstacles.Count);
        Obstacles = new List<VillaObstacleState>(layout.Obstacles.Count);

        foreach (var def in layout.Obstacles)
        {
            var lo = VigilLevelGeometry.CreateObstacle(
                def.Id,
                def.Name,
                def.GeometryKind,
                def.Ring,
                def.Height,
                integrity: def.Cuttable ? 1 : 99);
            levelObstacles.Add(lo);
            Obstacles.Add(new VillaObstacleState(def, lo));
        }

        MovementLevel = new VigilLevelGeometry(layout.OuterBoundary, levelObstacles, agentRadius);
        RebuildLightVisibility();
    }

    public VillaObstacleState? FindObstacle(int id)
    {
        for (int i = 0; i < Obstacles.Count; i++)
            if (Obstacles[i].Def.Id == id)
                return Obstacles[i];
        return null;
    }

    public bool DisableObstacle(int id)
    {
        var st = FindObstacle(id);
        if (st == null || !st.Active) return false;
        st.Active = false;
        MovementLevel.RebuildAll();
        if (st.Def.BlocksLight)
            RebuildLightVisibility();
        return true;
    }

    public bool ReplaceObstaclePolygon(int id, GeneralPolygon2d newPoly)
    {
        var st = FindObstacle(id);
        if (st == null || !st.Active) return false;
        var replacement = VigilLevelGeometry.CreateObstacle(
            st.Def.Id,
            st.Def.Name,
            st.Def.GeometryKind,
            newPoly.Outer.Vertices.ToArray(),
            st.Def.Height,
            st.Geometry.Integrity);
        int idx = MovementLevel.Obstacles.FindIndex(o => o.Id == id);
        if (idx >= 0) MovementLevel.Obstacles[idx] = replacement;
        int sIdx = Obstacles.FindIndex(o => o.Def.Id == id);
        if (sIdx >= 0) Obstacles[sIdx] = new VillaObstacleState(st.Def, replacement);
        MovementLevel.RebuildAll();
        if (st.Def.BlocksLight)
            RebuildLightVisibility();
        return true;
    }

    /// <summary>Synchronizes obstacle wrappers and rebuilds the light visibility mesh after DuelSimulation mutates MovementLevel directly.</summary>
    public void SyncFromMovementLevel()
    {
        bool lightDirty = false;
        for (int i = 0; i < Obstacles.Count; i++)
        {
            var st = Obstacles[i];
            var lo = MovementLevel.Obstacles.FirstOrDefault(o => o.Id == st.Def.Id);
            if (lo == null) continue;
            if (!ReferenceEquals(lo, st.Geometry))
            {
                Obstacles[i] = new VillaObstacleState(st.Def, lo);
                if (st.Def.BlocksLight) lightDirty = true;
            }
            else if (st.Def.BlocksLight && !lo.Active)
            {
                lightDirty = true;
            }
        }
        if (lightDirty)
            RebuildLightVisibility();
    }

    public void RebuildLightVisibility()
    {
        var holes = new List<GeneralPolygon2d>();
        for (int i = 0; i < Obstacles.Count; i++)
        {
            var o = Obstacles[i];
            if (o.Active && o.Def.BlocksLight)
                holes.Add(o.Geometry.Polygon);
        }

        var outerGp = new GeneralPolygon2d(Layout.OuterBoundary);
        IReadOnlyList<GeneralPolygon2d> free;
        if (holes.Count > 0)
        {
            var diff = Clipper2Polygons.Difference(new[] { outerGp }, holes);
            free = diff.Ok && diff.Polygons.Count > 0 ? diff.Polygons : new[] { outerGp };
        }
        else
        {
            free = new[] { outerGp };
        }

        GeneralPolygon2d main = free[0];
        double bestArea = Math.Abs(main.Area);
        for (int i = 1; i < free.Count; i++)
        {
            double a = Math.Abs(free[i].Area);
            if (a > bestArea) { bestArea = a; main = free[i]; }
        }

        LightVisibilityMesh = TriangulateGeneralPolygon(main);
        LightVisibilitySolver = new Visibility2d(LightVisibilityMesh);
        LightRebuildVersion++;
    }

    public Vector2d EnsureInsideLightMesh(Vector2d pt)
    {
        if (LightVisibilityMesh.TryLocate(pt, out _)) return pt;
        double bestSq = double.PositiveInfinity;
        Vector2d best = pt;
        for (int t = 0; t < LightVisibilityMesh.Triangles.Count; t++)
        {
            var tr = LightVisibilityMesh.Triangles[t];
            var c = (LightVisibilityMesh.Vertices[tr.a] + LightVisibilityMesh.Vertices[tr.b] + LightVisibilityMesh.Vertices[tr.c]) / 3.0;
            double dSq = (c - pt).LengthSquared;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                best = c;
            }
        }
        return best;
    }

    public bool HasLightLineOfSight(Vector2d a, Vector2d b)
    {
        var vis = LightVisibilitySolver.Compute(EnsureInsideLightMesh(a));
        return vis.Ok && vis.Polygon != null && vis.Polygon.Contains(b);
    }

    private static ConstrainedMesh2 TriangulateGeneralPolygon(GeneralPolygon2d gp)
    {
        var input = new ConstrainedMesh2Input();
        void Add(Polygon2d ring, bool hole)
        {
            if (ring == null || ring.VertexCount < 3) return;
            var ids = new int[ring.VertexCount];
            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = input.Points.Count;
                input.Points.Add(ring[i]);
            }
            input.Rings.Add(new Mesh2Ring(ids, hole));
        }
        Add(gp.Outer, false);
        foreach (var h in gp.Holes) Add(h, true);
        var res = new ConstrainedDelaunayMesh2().Compute(input);
        if (res.Status != Triangulation2Status.Success || res.Mesh == null)
            throw new InvalidOperationException($"Villa light CDT failed: {res.FailureKind} {res.FailureDetail}");
        return res.Mesh;
    }
}
