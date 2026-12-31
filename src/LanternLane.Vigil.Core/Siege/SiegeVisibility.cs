using System.Diagnostics;
using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Siege;

public sealed record VisibilityBlockInput(DMesh3 Mesh, AxisAlignedBox3d Bounds, double TierZ, bool IsDamaged);

public sealed record VisibilityInput(int WallVersion, List<VisibilityBlockInput> Blocks, double OuterHalfExtent = 252.0);

public sealed class VisibilityResult
{
    internal List<SiegeVisibility.VisibilityRegion> Regions { get; }
    internal List<Polygon2d> Obstacles { get; }
    public int WallVersion { get; }
    public double ElapsedMs { get; }

    internal VisibilityResult(
        List<SiegeVisibility.VisibilityRegion> regions,
        List<Polygon2d> obstacles,
        int wallVersion,
        double elapsedMs)
    {
        Regions = regions;
        Obstacles = obstacles;
        WallVersion = wallVersion;
        ElapsedMs = elapsedMs;
    }
}

/// <summary>
/// Exact 2D line-of-sight solver powered by geometry3Sharp's Visibility2d + ConstrainedDelaunayMesh2
/// and Clipper2Polygons (Offset + Difference + Simplify).
/// Intact concentric ring walls block sight completely (0.08 m segment gaps sealed by +0.35 m inflation),
/// while real boolean breaches open murder-hole sightlines for both archers (1.35x) and enemy catapults!
/// </summary>
public sealed class SiegeVisibility
{
    internal sealed class VisibilityRegion
    {
        public required ConstrainedMesh2 Mesh;
        public required Visibility2d Solver;
        public required NavMeshPath2d NavPath;
        public required AxisAlignedBox2d Bounds;
    }

    private readonly record struct CachedEyeVisibility(Polygon2d? Polygon, AxisAlignedBox2d Bounds, bool FallbackGrid);

    private List<VisibilityRegion> regions = new();
    private Dictionary<int, CachedEyeVisibility> eyeCache = new();
    private List<Polygon2d> lastObstacles = new();
    private SiegeNavGrid? fallbackNav;

    public int WallVersion { get; private set; } = -1;
    public int RegionCount => regions.Count;
    public bool UsedExactVisibility2d { get; private set; }
    public double LastRebuildMs { get; private set; }
    public IReadOnlyList<Polygon2d> LastObstaclePolygons => lastObstacles;

    public static VisibilityInput CaptureInput(SiegeWall wall, SiegeTerrain terrain)
    {
        var blocks = wall.Blocks;
        int wallVersion = wall.Version;
        var list = new List<VisibilityBlockInput>(blocks.Count);
        foreach (var block in blocks)
        {
            double tierZ = terrain.TierZ(block.Tier);
            if (block.Bounds.Max.z < tierZ + 3.0) continue;
            list.Add(new VisibilityBlockInput(block.Mesh, block.Bounds, tierZ, block.IsDamaged));
        }
        return new VisibilityInput(wallVersion, list, terrain.WorldHalfExtent - 4.0);
    }

    public static VisibilityResult Compute(VisibilityInput input)
    {
        var clock = Stopwatch.StartNew();
        var nextRegions = new List<VisibilityRegion>();
        var nextObstacles = new List<Polygon2d>();

        var rawObstacles = new List<GeneralPolygon2d>();
        foreach (var block in input.Blocks)
        {
            var poly = ExtractFootprint(block.Mesh, block.TierZ, block.IsDamaged);
            if (poly == null || poly.VertexCount < 3 || Math.Abs(poly.Area) < 0.25) continue;
            if (poly.IsClockwise) poly.Reverse();
            rawObstacles.Add(new GeneralPolygon2d(poly));
        }

        IReadOnlyList<GeneralPolygon2d> obstacles = rawObstacles;
        if (rawObstacles.Count > 0)
        {
            // Seal 0.08 m construction seams between adjacent intact wall blocks while keeping 3-6 m breaches wide open
            var off = Clipper2Polygons.Offset(rawObstacles, 0.35);
            if (off.Ok && off.Polygons.Count > 0)
                obstacles = off.Polygons;
        }

        foreach (var op in obstacles)
            if (op.Outer != null && op.Outer.VertexCount >= 3)
                nextObstacles.Add(new Polygon2d(op.Outer));

        double ext = Math.Max(120.0, input.OuterHalfExtent);
        var outer = new Polygon2d(new[]
        {
            new Vector2d(-ext, -ext),
            new Vector2d( ext, -ext),
            new Vector2d( ext,  ext),
            new Vector2d(-ext,  ext)
        });
        var outerGp = new GeneralPolygon2d(outer);

        IReadOnlyList<GeneralPolygon2d> free;
        if (obstacles.Count > 0)
        {
            var diff = Clipper2Polygons.Difference(new[] { outerGp }, obstacles);
            free = diff.Ok && diff.Polygons.Count > 0 ? diff.Polygons : new[] { outerGp };
        }
        else
        {
            free = new[] { outerGp };
        }

        var simp = Clipper2Polygons.Simplify(free, 0.15);
        if (simp.Ok && simp.Polygons.Count > 0)
            free = simp.Polygons;

        foreach (var gp in free)
        {
            if (gp.Outer == null || gp.Outer.VertexCount < 3 || Math.Abs(gp.Area) < 4.0) continue;
            var cleaned = CleanGeneralPolygon(gp, minEdgeLen: 0.18);
            if (cleaned == null) continue;
            var mesh = TryTriangulate(cleaned);
            if (mesh == null) continue;
            nextRegions.Add(new VisibilityRegion
            {
                Mesh = mesh,
                Solver = new Visibility2d(mesh),
                NavPath = new NavMeshPath2d(mesh),
                Bounds = cleaned.Outer.Bounds
            });
        }

        clock.Stop();
        return new VisibilityResult(nextRegions, nextObstacles, input.WallVersion, clock.Elapsed.TotalMilliseconds);
    }

    public void Apply(VisibilityResult result, SiegeNavGrid? nav = null)
    {
        if (nav != null) fallbackNav = nav;
        regions = result.Regions;
        lastObstacles = result.Obstacles;
        eyeCache = new Dictionary<int, CachedEyeVisibility>();
        UsedExactVisibility2d = regions.Count > 0;
        WallVersion = result.WallVersion;
        LastRebuildMs = result.ElapsedMs;
    }

    public void Rebuild(SiegeWall wall, SiegeTerrain terrain, SiegeNavGrid nav) =>
        Apply(Compute(CaptureInput(wall, terrain)), nav);

    public Polygon2d? ComputeVisibilityPolygon(Vector2d eye, int? cacheKey = null)
    {
        if (cacheKey is { } ck && eyeCache.TryGetValue(ck, out var cached))
            return cached.Polygon;

        if (!TryLocateSafeEye(eye, out var region, out var safeEye) || region == null)
        {
            if (cacheKey is { } missKey)
                eyeCache[missKey] = new CachedEyeVisibility(null, AxisAlignedBox2d.Empty, FallbackGrid: true);
            return null;
        }

        var res = region.Solver.Compute(safeEye);
        if (!res.Ok || res.Polygon == null || res.Polygon.VertexCount < 3)
        {
            if (cacheKey is { } failKey)
                eyeCache[failKey] = new CachedEyeVisibility(null, AxisAlignedBox2d.Empty, FallbackGrid: false);
            return null;
        }

        if (cacheKey is { } storeKey)
            eyeCache[storeKey] = new CachedEyeVisibility(res.Polygon, res.Polygon.Bounds, FallbackGrid: false);
        return res.Polygon;
    }

    /// <summary>
    /// Computes an exact continuous funnel-pulled shortest path across the shared ConstrainedMesh2
    /// free-space triangulation when both points lie in the same connected walkable region.
    /// </summary>
    public IReadOnlyList<Vector2d>? FindContinuousPath(Vector2d from, Vector2d to)
    {
        if (regions.Count == 0) return null;
        if (!TryLocateSafeEye(from, out var fromRegion, out var safeFrom) || fromRegion == null)
            return null;
        if (!TryLocateSafeEye(to, out var toRegion, out var safeTo) || !ReferenceEquals(fromRegion, toRegion))
            return null;

        var res = fromRegion.NavPath.Find(safeFrom, safeTo);
        return res.Ok && res.Path.Count >= 2 ? res.Path : null;
    }

    public bool HasLineOfSight(Vector2d eye, Vector2d target, int? cacheKey = null)
    {
        if (regions.Count == 0)
            return GridLineOfSight(eye, target);

        if (cacheKey is { } ck)
        {
            if (!eyeCache.TryGetValue(ck, out var entry))
            {
                ComputeVisibilityPolygon(eye, ck);
                entry = eyeCache[ck];
            }
            if (entry.FallbackGrid)
                return GridLineOfSight(eye, target);
            return entry.Polygon != null && entry.Bounds.Contains(target) && entry.Polygon.Contains(target);
        }

        if (!TryLocateSafeEye(eye, out var eyeRegion, out var safeEye) || eyeRegion == null)
            return GridLineOfSight(eye, target);

        if (!TryLocateRegion(target, out var tgtRegion) || !ReferenceEquals(eyeRegion, tgtRegion))
            return false;

        var poly = ComputeVisibilityPolygon(safeEye);
        return poly != null && poly.Bounds.Contains(target) && poly.Contains(target);
    }

    public bool IsThroughBreachSightline(Vector2d eye, Vector2d target, SiegeTerrain terrain, int? cacheKey = null)
    {
        if (!HasLineOfSight(eye, target, cacheKey)) return false;
        double r0 = eye.Length;
        double r1 = target.Length;
        double rMin = Math.Min(r0, r1);
        double rMax = Math.Max(r0, r1);

        if (rMin < terrain.ActiveOuterRadius && rMax > terrain.ActiveOuterRadius)
            return true;
        if (terrain.ActiveRingCount >= 3)
        {
            double midR = terrain.RingRadius(2);
            double inR = terrain.RingRadius(3);
            if (rMin < midR && rMax > midR) return true;
            if (rMin < inR && rMax > inR) return true;
        }
        return false;
    }

    private bool TryLocateRegion(Vector2d pt, out VisibilityRegion? found)
    {
        foreach (var r in regions)
        {
            if (!r.Bounds.Contains(pt)) continue;
            if (r.Mesh.TryLocate(pt, out _))
            {
                found = r;
                return true;
            }
        }
        found = null;
        return false;
    }

    private bool TryLocateSafeEye(Vector2d eye, out VisibilityRegion? region, out Vector2d safeEye)
    {
        if (TryLocateRegion(eye, out region))
        {
            safeEye = eye;
            return true;
        }

        double[] radii = { 1.2, 2.6, 4.2 };
        for (int ri = 0; ri < radii.Length; ri++)
        {
            double rad = radii[ri];
            for (int k = 0; k < 8; k++)
            {
                double ang = k * (Math.PI * 0.25);
                var probe = new Vector2d(eye.x + Math.Cos(ang) * rad, eye.y + Math.Sin(ang) * rad);
                if (TryLocateRegion(probe, out region))
                {
                    safeEye = probe;
                    return true;
                }
            }
        }

        region = null;
        safeEye = eye;
        return false;
    }

    private bool GridLineOfSight(Vector2d a, Vector2d b)
    {
        if (fallbackNav == null) return true;
        double dist = a.Distance(b);
        int steps = Math.Max(2, (int)Math.Ceiling(dist / 2.0));
        for (int i = 1; i < steps; i++)
        {
            double t = i / (double)steps;
            var p = Vector2d.Lerp(a, b, t);
            if (fallbackNav.IsBlockedAt(p.x, p.y))
                return false;
        }
        return true;
    }

    private static Polygon2d? ExtractFootprint(DMesh3 mesh, double tierZ, bool isDamaged)
    {
        if (!isDamaged)
        {
            var pts = new List<Vector2d>();
            double minCut = tierZ + 1.5;
            double maxCut = tierZ + 5.0;
            foreach (int vid in mesh.VertexIndices())
            {
                var v = mesh.GetVertex(vid);
                if (v.z >= minCut - 12.0 && v.z <= maxCut + 18.0)
                    pts.Add(new Vector2d(v.x, v.y));
            }
            if (pts.Count >= 3)
            {
                var hull = SiegeWall.ComputeConvexHull2D(pts);
                if (hull.Count >= 3) return new Polygon2d(hull);
            }
        }

        // For damaged blocks, slice with geometry3Sharp's exact MeshSlicer at sightline height only
        // so boolean notches/breaches at eye level remain wide open instead of being occluded by intact stone above or below.
        double zSlice = tierZ + 3.013;
        var slicer = new MeshSlicer
        {
            Mesh = mesh,
            SliceDirection = Vector3d.AxisZ,
            SliceHeights = new[] { zSlice },
            Parallel = false
        };
        var slicerStatus = slicer.Compute();
        if ((slicerStatus == MeshSlicerStatus.Success || slicerStatus == MeshSlicerStatus.OpenOrNonManifoldSlice) && slicer.Layers.Count > 0)
        {
            var layer = slicer.Layers[0];
            Polygon2d? best = null;
            double bestArea = 0.0;
            foreach (var gp in layer.Polygons)
            {
                if (gp.Outer == null || gp.Outer.VertexCount < 3) continue;
                double a = Math.Abs(gp.Outer.Area);
                if (a >= 0.25 && a > bestArea)
                {
                    bestArea = a;
                    best = new Polygon2d(gp.Outer);
                }
            }
            if (best != null) return best;

            // Fallback to convex hull of open chains only if the plane actually intersected the mesh
            var chainPts = new List<Vector2d>();
            foreach (var chain in layer.OpenChains)
                for (int i = 0; i < chain.VertexCount; i++)
                    chainPts.Add(chain[i]);
            if (chainPts.Count >= 3)
            {
                var hull = SiegeWall.ComputeConvexHull2D(chainPts);
                if (hull.Count >= 3) return new Polygon2d(hull);
            }
        }
        return null;
    }

    private static GeneralPolygon2d? CleanGeneralPolygon(GeneralPolygon2d gp, double minEdgeLen)
    {
        var outer = CleanRing(gp.Outer, minEdgeLen, wantClockwise: false);
        if (outer == null || Math.Abs(outer.Area) < 4.0) return null;
        var res = new GeneralPolygon2d(outer);
        foreach (var h in gp.Holes)
        {
            var hole = CleanRing(h, minEdgeLen, wantClockwise: true);
            if (hole != null && Math.Abs(hole.Area) >= 0.4)
                res.AddHole(hole, bCheckContainment: false);
        }
        return res;
    }

    private static Polygon2d? CleanRing(Polygon2d? ring, double minEdgeLen, bool wantClockwise)
    {
        if (ring == null || ring.VertexCount < 3) return null;
        double min2 = minEdgeLen * minEdgeLen;
        var pts = new List<Vector2d>(ring.VertexCount);
        for (int i = 0; i < ring.VertexCount; i++)
        {
            var v = ring[i];
            if (pts.Count == 0 || pts[^1].DistanceSquared(v) >= min2)
                pts.Add(v);
        }
        while (pts.Count >= 3 && pts[^1].DistanceSquared(pts[0]) < min2)
            pts.RemoveAt(pts.Count - 1);
        if (pts.Count < 3) return null;

        var clean = new Polygon2d(pts);
        if (clean.IsClockwise != wantClockwise)
            clean.Reverse();
        return clean;
    }

    private static ConstrainedMesh2? TryTriangulate(GeneralPolygon2d gp)
    {
        var input = new ConstrainedMesh2Input();
        void Add(Polygon2d ring, bool hole)
        {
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

        try
        {
            var res = new ConstrainedDelaunayMesh2().Compute(input);
            return res.Status == Triangulation2Status.Success ? res.Mesh : null;
        }
        catch
        {
            return null;
        }
    }
}
