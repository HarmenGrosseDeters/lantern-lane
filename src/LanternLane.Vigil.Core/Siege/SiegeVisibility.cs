using System.Diagnostics;
using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Siege;

public sealed record VisibilityBlockInput(DMesh3 Mesh, AxisAlignedBox3d Bounds, double TierZ, bool IsDamaged);

public sealed record VisibilityInput(int WallVersion, List<VisibilityBlockInput> Blocks);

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
        public required AxisAlignedBox2d Bounds;
    }

    private List<VisibilityRegion> regions = new();
    private Dictionary<int, Polygon2d> eyeCache = new();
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
        return new VisibilityInput(wallVersion, list);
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

        var outer = new Polygon2d(new[]
        {
            new Vector2d(-252.0, -252.0),
            new Vector2d( 252.0, -252.0),
            new Vector2d( 252.0,  252.0),
            new Vector2d(-252.0,  252.0)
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
        eyeCache = new Dictionary<int, Polygon2d>();
        UsedExactVisibility2d = regions.Count > 0;
        WallVersion = result.WallVersion;
        LastRebuildMs = result.ElapsedMs;
    }

    public void Rebuild(SiegeWall wall, SiegeTerrain terrain, SiegeNavGrid nav) =>
        Apply(Compute(CaptureInput(wall, terrain)), nav);

    public Polygon2d? ComputeVisibilityPolygon(Vector2d eye, int? cacheKey = null)
    {
        if (cacheKey is { } ck && eyeCache.TryGetValue(ck, out var cached))
            return cached;

        if (!TryLocateSafeEye(eye, out var region, out var safeEye) || region == null)
            return null;

        var res = region.Solver.Compute(safeEye);
        if (!res.Ok || res.Polygon == null || res.Polygon.VertexCount < 3)
            return null;

        if (cacheKey is { } storeKey)
            eyeCache[storeKey] = res.Polygon;
        return res.Polygon;
    }

    public bool HasLineOfSight(Vector2d eye, Vector2d target, int? cacheKey = null)
    {
        if (regions.Count == 0)
            return GridLineOfSight(eye, target);

        if (!TryLocateSafeEye(eye, out var eyeRegion, out var safeEye) || eyeRegion == null)
            return GridLineOfSight(eye, target);

        if (!TryLocateRegion(target, out var tgtRegion) || !ReferenceEquals(eyeRegion, tgtRegion))
            return false;

        var poly = ComputeVisibilityPolygon(safeEye, cacheKey);
        return poly != null && poly.Contains(target);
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
        if (terrain.Mode == SiegeMode.Citadel)
        {
            if (rMin < SiegeTerrain.MidRadius && rMax > SiegeTerrain.MidRadius) return true;
            if (rMin < SiegeTerrain.InnerRadius && rMax > SiegeTerrain.InnerRadius) return true;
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
        double zSlice = tierZ + 3.013;
        var pts = new List<Vector2d>();

        if (!isDamaged)
        {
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
                var hull = ConvexHull2D(pts);
                if (hull.Count >= 3) return new Polygon2d(hull);
            }
        }

        // For damaged blocks, slice triangles at zSlice so boolean notches open exact 2D sightlines
        var segs = new List<(Vector2d A, Vector2d B)>();
        Vector3d va = Vector3d.Zero, vb = Vector3d.Zero, vc = Vector3d.Zero;
        foreach (int t in mesh.TriangleIndices())
        {
            mesh.GetTriVertices(t, ref va, ref vb, ref vc);
            double minZ = Math.Min(va.z, Math.Min(vb.z, vc.z));
            double maxZ = Math.Max(va.z, Math.Max(vb.z, vc.z));
            if (maxZ < zSlice || minZ > zSlice) continue;
            if (!TrySliceTri(va, vb, vc, zSlice, out var p0, out var p1)) continue;
            pts.Add(p0);
            pts.Add(p1);
            if (p0.DistanceSquared(p1) > 1e-4)
                segs.Add((p0, p1));
        }

        if (segs.Count >= 3)
        {
            var loop = ChainLargestLoop(segs);
            if (loop != null && loop.VertexCount >= 3 && Math.Abs(loop.Area) >= 0.25)
                return loop;
        }

        if (pts.Count >= 3)
        {
            var hull = ConvexHull2D(pts);
            if (hull.Count >= 3) return new Polygon2d(hull);
        }
        return null;
    }

    private static bool TrySliceTri(in Vector3d a, in Vector3d b, in Vector3d c, double z, out Vector2d p0, out Vector2d p1)
    {
        Vector2d lp0 = default, lp1 = default;
        int count = 0;

        void Test(in Vector3d u, in Vector3d v)
        {
            double du = u.z - z, dv = v.z - z;
            if ((du < 0 && dv < 0) || (du > 0 && dv > 0)) return;
            double denom = v.z - u.z;
            if (Math.Abs(denom) < 1e-12) return;
            double t = (z - u.z) / denom;
            if (t < 0 || t > 1) return;
            var hit = new Vector2d(u.x + (v.x - u.x) * t, u.y + (v.y - u.y) * t);
            if (count == 0) { lp0 = hit; count = 1; }
            else if (hit.DistanceSquared(lp0) > 1e-6) { lp1 = hit; count = 2; }
        }

        Test(a, b); Test(b, c); Test(c, a);
        p0 = lp0; p1 = count == 1 ? lp0 : lp1;
        return count >= 2;
    }

    private static Polygon2d? ChainLargestLoop(List<(Vector2d A, Vector2d B)> segs)
    {
        var used = new bool[segs.Count];
        Polygon2d? best = null;
        double bestArea = 0.0;
        const double tol2 = 0.16;

        for (int start = 0; start < segs.Count; start++)
        {
            if (used[start]) continue;
            used[start] = true;
            var poly = new List<Vector2d> { segs[start].A, segs[start].B };
            bool progressed = true;
            while (progressed)
            {
                progressed = false;
                var tail = poly[^1];
                for (int j = 0; j < segs.Count; j++)
                {
                    if (used[j]) continue;
                    if (segs[j].A.DistanceSquared(tail) <= tol2)
                    {
                        used[j] = true;
                        poly.Add(segs[j].B);
                        progressed = true;
                        break;
                    }
                    if (segs[j].B.DistanceSquared(tail) <= tol2)
                    {
                        used[j] = true;
                        poly.Add(segs[j].A);
                        progressed = true;
                        break;
                    }
                }
                if (poly.Count >= 4 && poly[^1].DistanceSquared(poly[0]) <= tol2)
                {
                    poly.RemoveAt(poly.Count - 1);
                    break;
                }
            }
            if (poly.Count >= 3)
            {
                var p = new Polygon2d(poly);
                double a = Math.Abs(p.Area);
                if (a > bestArea) { bestArea = a; best = p; }
            }
        }
        return best;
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

    private static List<Vector2d> ConvexHull2D(List<Vector2d> pts)
    {
        if (pts.Count <= 1) return pts;
        var sorted = pts.OrderBy(p => p.x).ThenBy(p => p.y).ToList();
        var unique = new List<Vector2d>(sorted.Count);
        foreach (var p in sorted)
            if (unique.Count == 0 || unique[^1].DistanceSquared(p) > 1e-6)
                unique.Add(p);
        if (unique.Count <= 2) return unique;

        static double Cross(in Vector2d o, in Vector2d a, in Vector2d b) =>
            (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

        var lower = new List<Vector2d>();
        foreach (var p in unique)
        {
            while (lower.Count >= 2 && Cross(lower[^2], lower[^1], p) <= 0.0)
                lower.RemoveAt(lower.Count - 1);
            lower.Add(p);
        }
        var upper = new List<Vector2d>();
        for (int i = unique.Count - 1; i >= 0; i--)
        {
            var p = unique[i];
            while (upper.Count >= 2 && Cross(upper[^2], upper[^1], p) <= 0.0)
                upper.RemoveAt(upper.Count - 1);
            upper.Add(p);
        }
        lower.RemoveAt(lower.Count - 1);
        upper.RemoveAt(upper.Count - 1);
        lower.AddRange(upper);
        return lower;
    }
}
