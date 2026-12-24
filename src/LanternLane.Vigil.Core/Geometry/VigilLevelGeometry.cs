using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Geometry;

public enum ObstacleKind
{
    SolidWall,
    SolidPillar,
    BrittlePillar,
    ShortcutGate
}

public sealed class LevelObstacle
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public ObstacleKind Kind { get; init; }
    public GeneralPolygon2d Polygon { get; init; } = null!;
    public bool Active { get; set; } = true;
    public int Integrity { get; set; } = 1;
    public double ExtrudeHeight { get; init; } = 1.6;
    public Vector2d Center { get; init; }
    public PolygonMesh2d TopMesh { get; init; } = null!;
    public IReadOnlyList<Polygon2d> ConvexPieces { get; init; } = Array.Empty<Polygon2d>();
}

public sealed class FracturedShard2d
{
    public int Id { get; init; }
    public string MaterialTag { get; init; } = "stone";
    public Polygon2d LocalPolygon { get; init; } = null!;
    public PolygonMesh2d Mesh { get; init; } = null!;
    public IReadOnlyList<Polygon2d> ConvexPieces { get; init; } = Array.Empty<Polygon2d>();
    public Vector2d Position { get; set; }
    public Vector2d Velocity { get; set; }
    public double Angle { get; set; }
    public double AngularVelocity { get; set; }
    public double Height { get; set; }
    public double VerticalVelocity { get; set; }
    public double LifeRemaining { get; set; }
    public double MaxLife { get; init; }
}

public sealed record MirrorBounceBeam(Vector2d Start, Vector2d End, int MirrorId);

public sealed record LanternLightResult(
    Vector2d Origin,
    Vector2d AimDir,
    double Range,
    double AmbientRadius,
    Polygon2d? FullVisibility,
    IReadOnlyList<Polygon2d> ConePolygons,
    IReadOnlyList<Polygon2d> AmbientPolygons,
    IReadOnlyList<MirrorBounceBeam> ReflectedBeams);

public sealed record MirrorSegmentDef(int Id, Vector2d A, Vector2d B, Vector2d Normal);

/// <summary>
/// Manages the 2D chapel world geometry directly on geometry3Sharp's 2D game features:
/// <list type="bullet">
///   <item><see cref="Visibility2d"/> on the exact <see cref="ConstrainedMesh2"/> + <see cref="Clipper2Polygons.Intersection"/> for the lantern cone,</item>
///   <item><see cref="NavMeshPath2d"/> on the agent-radius-inflated walkable <see cref="ConstrainedMesh2"/>,</item>
///   <item><see cref="ConvexPartition2d.HertelMehlhorn"/> for obstacle and Voronoi shard collision hulls,</item>
///   <item><see cref="PolygonFracture2d.Voronoi"/> for real-time destructible pillars &amp; armor shatters,</item>
///   <item><see cref="SegmentQuadtree2d"/> for fast spatial wall queries.</item>
/// </list>
/// </summary>
public sealed class VigilLevelGeometry
{
    public Polygon2d OuterBoundary { get; }
    public double AgentRadius { get; }
    public List<LevelObstacle> Obstacles { get; }

    public ConstrainedMesh2 VisibilityMesh { get; private set; } = null!;
    public Visibility2d VisibilitySolver { get; private set; } = null!;
    public ConstrainedMesh2 WalkableMesh { get; private set; } = null!;
    public NavMeshPath2d NavPathSolver { get; private set; } = null!;
    public SegmentQuadtree2d WallTree { get; private set; } = null!;
    public IReadOnlyList<(Vector2d A, Vector2d B)> WallSegments { get; private set; } = Array.Empty<(Vector2d, Vector2d)>();
    public int RebuildVersion { get; private set; }

    /// <summary>Smaller parts are crumbs between stones, where nobody stands.</summary>
    private const double SmallestRegion = 1;
    private List<GeneralPolygon2d> sideRegions = new();
    private readonly Dictionary<int, Visibility2d> sideSolvers = new();

    private int nextShardId = 1;

    public VigilLevelGeometry(Polygon2d outerBoundary, IEnumerable<LevelObstacle> obstacles, double agentRadius = 0.48)
    {
        OuterBoundary = new Polygon2d(outerBoundary);
        if (OuterBoundary.SignedArea < 0.0) OuterBoundary.Reverse();
        AgentRadius = agentRadius;
        Obstacles = obstacles.ToList();
        RebuildAll();
    }

    public static LevelObstacle CreateObstacle(
        int id,
        string name,
        ObstacleKind kind,
        IReadOnlyList<Vector2d> ring,
        double extrudeHeight = 1.6,
        int integrity = 1)
    {
        var poly = new Polygon2d(ring);
        if (poly.SignedArea < 0.0) poly.Reverse();
        var gp = new GeneralPolygon2d(poly);
        var hm = ConvexPartition2d.HertelMehlhorn(gp);
        var pieces = hm.Ok && hm.Pieces.Count > 0 ? hm.Pieces : new[] { poly };
        var topMesh = PolygonMeshBuilder.BuildQualityMesh(gp, minAngle: 20.0, maxArea: null);
        var center = Vector2d.Zero;
        for (int i = 0; i < poly.VertexCount; i++) center += poly[i];
        center /= Math.Max(1, poly.VertexCount);

        return new LevelObstacle
        {
            Id = id,
            Name = name,
            Kind = kind,
            Polygon = gp,
            Active = true,
            Integrity = integrity,
            ExtrudeHeight = extrudeHeight,
            Center = center,
            TopMesh = topMesh,
            ConvexPieces = pieces
        };
    }

    /// <summary>
    /// Rebuilds the Visibility CDT (<see cref="Visibility2d"/>), Walkable NavMesh CDT
    /// (<see cref="NavMeshPath2d"/>), and <see cref="SegmentQuadtree2d"/> whenever an obstacle
    /// shatters or a shortcut gate opens.
    /// </summary>
    public void RebuildAll()
    {
        RebuildVisibilityMesh();
        RebuildWalkableNavMesh();
        RebuildWallTree();
        RebuildVersion++;
    }

    private void RebuildVisibilityMesh()
    {
        var activeHoles = new List<GeneralPolygon2d>();
        for (int i = 0; i < Obstacles.Count; i++)
            if (Obstacles[i].Active)
                activeHoles.Add(Obstacles[i].Polygon);

        var outerGp = new GeneralPolygon2d(OuterBoundary);
        IReadOnlyList<GeneralPolygon2d> freeRegions;
        if (activeHoles.Count > 0)
        {
            var diff = Clipper2Polygons.Difference(new[] { outerGp }, activeHoles);
            freeRegions = diff.Ok && diff.Polygons.Count > 0 ? diff.Polygons : new[] { outerGp };
        }
        else
        {
            freeRegions = new[] { outerGp };
        }

        // Pick largest connected room region (outer chapel floor)
        var mainRegion = PickLargestRegion(freeRegions);
        VisibilityMesh = TriangulateGeneralPolygon(mainRegion);
        VisibilitySolver = new Visibility2d(VisibilityMesh);
        // a gallery behind a wall without a door is a region of its own: whoever carries a lantern there has to be found as well
        sideRegions = freeRegions.Where(r => !ReferenceEquals(r, mainRegion) && Math.Abs(r.Area) > SmallestRegion).ToList();
        sideSolvers.Clear();
    }

    /// <summary>What is seen from a place, in whichever part of the room it lies.</summary>
    public Visibility2dResult SeenFrom(Vector2d eye)
    {
        var seen = VisibilitySolver.Compute(eye);
        if (seen.Status != Visibility2dStatus.EyeOutside) return seen;
        for (int i = 0; i < sideRegions.Count; i++)
        {
            if (!sideRegions[i].Contains(eye)) continue;
            if (!sideSolvers.TryGetValue(i, out var solver)) sideSolvers[i] = solver = new Visibility2d(TriangulateGeneralPolygon(sideRegions[i]));
            return solver.Compute(eye);
        }
        return seen;
    }

    private void RebuildWalkableNavMesh()
    {
        var outerGp = new GeneralPolygon2d(OuterBoundary);
        var shrunkOuter = Clipper2Polygons.Offset(new[] { outerGp }, -AgentRadius,
            new Clipper2Options { JoinType = JoinType.Miter, MiterLimit = 2.0 });
        IReadOnlyList<GeneralPolygon2d> baseWalkable = shrunkOuter.Ok && shrunkOuter.Polygons.Count > 0
            ? shrunkOuter.Polygons
            : new[] { outerGp };

        var activeObs = new List<GeneralPolygon2d>();
        for (int i = 0; i < Obstacles.Count; i++)
            if (Obstacles[i].Active)
                activeObs.Add(Obstacles[i].Polygon);

        IReadOnlyList<GeneralPolygon2d> walkablePolys = baseWalkable;
        if (activeObs.Count > 0)
        {
            var inflated = Clipper2Polygons.Offset(activeObs, AgentRadius,
                new Clipper2Options { JoinType = JoinType.Bevel });
            if (inflated.Ok && inflated.Polygons.Count > 0)
            {
                var diff = Clipper2Polygons.Difference(baseWalkable, inflated.Polygons);
                if (diff.Ok && diff.Polygons.Count > 0)
                    walkablePolys = diff.Polygons;
            }
        }

        var mainWalkable = PickLargestRegion(walkablePolys);
        WalkableMesh = TriangulateGeneralPolygon(mainWalkable);
        NavPathSolver = new NavMeshPath2d(WalkableMesh);
    }

    private void RebuildWallTree()
    {
        var segs = new List<(Vector2d A, Vector2d B)>();
        var segs3 = new List<Segment3d>();

        void AddRingEdges(Polygon2d ring)
        {
            int n = ring.VertexCount;
            for (int i = 0; i < n; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % n];
                if ((b - a).LengthSquared < 1e-12) continue;
                segs.Add((a, b));
                segs3.Add(new Segment3d(new Vector3d(a.x, a.y, 0.0), new Vector3d(b.x, b.y, 0.0)));
            }
        }

        AddRingEdges(OuterBoundary);
        for (int i = 0; i < Obstacles.Count; i++)
            if (Obstacles[i].Active)
                AddRingEdges(Obstacles[i].Polygon.Outer);

        WallSegments = segs;
        WallTree = new SegmentQuadtree2d(segs3, parallelBuild: false);
    }

    /// <summary>
    /// Computes exact shadow-cast lantern visibility using geometry3Sharp <see cref="Visibility2d"/>
    /// intersected via <see cref="Clipper2Polygons.Intersection"/> with the hunter's directional cone
    /// and ambient halo, plus any <see cref="MirrorSegmentDef"/> reflected beams.
    /// </summary>
    public LanternLightResult ComputeLanternLight(
        Vector2d eye,
        Vector2d aimDir,
        double range,
        double halfAngleRad,
        double ambientRadius,
        IReadOnlyList<MirrorSegmentDef> mirrors)
    {
        var dir = aimDir.LengthSquared > 1e-12 ? aimDir.Normalized : new Vector2d(1, 0);
        var queryEye = EnsureInsideVisibilityMesh(eye);

        var visRes = VisibilitySolver.Compute(queryEye);
        Polygon2d? fullVis = visRes.Ok ? visRes.Polygon : null;

        var conePolys = new List<Polygon2d>();
        var ambientPolys = new List<Polygon2d>();

        if (fullVis != null && fullVis.VertexCount >= 3)
        {
            var visGp = new[] { new GeneralPolygon2d(fullVis) };

            var wedge = BuildSectorPolygon(queryEye, dir, range, halfAngleRad, arcSteps: 16);
            var coneClip = Clipper2Polygons.Intersection(visGp, new[] { new GeneralPolygon2d(wedge) });
            if (coneClip.Ok)
                foreach (var gp in coneClip.Polygons)
                    if (gp.Outer.VertexCount >= 3) conePolys.Add(gp.Outer);

            var halo = BuildDiscPolygon(queryEye, ambientRadius, sides: 20);
            var haloClip = Clipper2Polygons.Intersection(visGp, new[] { new GeneralPolygon2d(halo) });
            if (haloClip.Ok)
                foreach (var gp in haloClip.Polygons)
                    if (gp.Outer.VertexCount >= 3) ambientPolys.Add(gp.Outer);
        }

        var reflected = TraceMirrorBeams(queryEye, dir, range, halfAngleRad, mirrors);
        return new LanternLightResult(queryEye, dir, range, ambientRadius, fullVis, conePolys, ambientPolys, reflected);
    }

    private List<MirrorBounceBeam> TraceMirrorBeams(
        Vector2d eye,
        Vector2d aimDir,
        double range,
        double halfAngleRad,
        IReadOnlyList<MirrorSegmentDef> mirrors)
    {
        var beams = new List<MirrorBounceBeam>();
        if (mirrors.Count == 0) return beams;

        double cosHalf = Math.Cos(halfAngleRad);
        for (int i = 0; i < mirrors.Count; i++)
        {
            var m = mirrors[i];
            var mid = 0.5 * (m.A + m.B);
            var toMirror = mid - eye;
            double dist = toMirror.Length;
            if (dist < 0.25 || dist > range) continue;
            var rayDir = toMirror / dist;
            if (rayDir.Dot(aimDir) < cosHalf) continue;

            // Check unobstructed line-of-sight from lantern eye to mirror midpoint
            if (!HasLineOfSight(eye, mid, margin: 0.08)) continue;

            // Reflect incoming ray across mirror normal (bounce up to 2 mirrors!)
            var curOrigin = mid;
            var curDir = Reflect(rayDir, m.Normal);
            int lastId = m.Id;
            double remaining = range * 1.15;

            for (int bounce = 0; bounce < 2 && remaining > 0.5; bounce++)
            {
                double wallDist = RaycastWalls(curOrigin + curDir * 0.04, curDir, remaining);
                int hitMirrorIdx = -1;
                double bestMirrorT = wallDist;
                Vector2d hitPt = curOrigin + curDir * wallDist;

                var line = new Line2d(curOrigin + curDir * 0.04, curDir);
                for (int j = 0; j < mirrors.Count; j++)
                {
                    if (mirrors[j].Id == lastId) continue;
                    var seg = new Segment2d(mirrors[j].A, mirrors[j].B);
                    var intr = new IntrLine2Segment2(line, seg);
                    intr.Find();
                    if (intr.Quantity > 0 && intr.Parameter > 0.05 && intr.Parameter < bestMirrorT)
                    {
                        bestMirrorT = intr.Parameter;
                        hitPt = line.Origin + curDir * bestMirrorT;
                        hitMirrorIdx = j;
                    }
                }

                beams.Add(new MirrorBounceBeam(curOrigin, hitPt, lastId));
                if (hitMirrorIdx < 0) break;

                remaining -= bestMirrorT;
                curOrigin = hitPt;
                curDir = Reflect(curDir, mirrors[hitMirrorIdx].Normal);
                lastId = mirrors[hitMirrorIdx].Id;
            }
        }
        return beams;
    }

    public bool IsPointIlluminated(Vector2d p, LanternLightResult light, out bool inFocusedCone)
    {
        inFocusedCone = false;
        for (int i = 0; i < light.ConePolygons.Count; i++)
        {
            if (light.ConePolygons[i].Contains(p))
            {
                inFocusedCone = true;
                return true;
            }
        }
        for (int i = 0; i < light.ReflectedBeams.Count; i++)
        {
            var b = light.ReflectedBeams[i];
            var seg = new Segment2d(b.Start, b.End);
            if (seg.DistanceSquared(p) <= 1.25 * 1.25)
            {
                inFocusedCone = true;
                return true;
            }
        }
        for (int i = 0; i < light.AmbientPolygons.Count; i++)
        {
            if (light.AmbientPolygons[i].Contains(p))
                return true;
        }
        return false;
    }

    /// <summary>Finds a shortest funnel-pulled path via geometry3Sharp <see cref="NavMeshPath2d"/>.</summary>
    public NavPathResult FindNavPath(Vector2d from, Vector2d to)
    {
        var start = ClampToWalkable(from);
        var goal = ClampToWalkable(to);
        return NavPathSolver.Find(start, goal);
    }

    public bool HasLineOfSight(Vector2d a, Vector2d b, double margin = 0.02)
    {
        var delta = b - a;
        double len = delta.Length;
        if (len <= margin * 2.0) return true;
        var dir = delta / len;
        double hit = RaycastWalls(a + dir * margin, dir, len - margin * 2.0);
        return hit >= len - margin * 2.0 - 1e-4;
    }

    public double RaycastWalls(Vector2d origin, Vector2d dir, double maxDist)
    {
        var end = origin + dir * maxDist;
        var queryBox = new AxisAlignedBox2d(origin, origin);
        queryBox.Contain(end);
        var candidates = new List<int>();
        WallTree.QueryRectangle(queryBox, candidates);

        double bestT = maxDist;
        var raySeg = new Segment2d(origin, end);
        for (int i = 0; i < candidates.Count; i++)
        {
            WallTree.GetEndpoints(candidates[i], out Vector3d a3, out Vector3d b3);
            var wallSeg = new Segment2d(new Vector2d(a3.x, a3.y), new Vector2d(b3.x, b3.y));
            var intr = new IntrSegment2Segment2(raySeg, wallSeg);
            intr.Find();
            if (intr.Quantity > 0)
            {
                var hitPt = intr.Point0;
                double t = (hitPt - origin).Dot(dir);
                if (t >= 0.0 && t < bestT) bestT = t;
            }
        }
        return bestT;
    }

    /// <summary>
    /// Shatters a destructible obstacle via <see cref="PolygonFracture2d.Voronoi"/>, decomposes each shard
    /// with <see cref="ConvexPartition2d.HertelMehlhorn"/>, disables the obstacle, and rebuilds
    /// <see cref="Visibility2d"/> and <see cref="NavMeshPath2d"/> immediately.
    /// </summary>
    public List<FracturedShard2d> ShatterObstacle(int obstacleId, Vector2d impactPoint, int shardCount = 9, int seed = 42)
    {
        var obs = Obstacles.FirstOrDefault(o => o.Id == obstacleId && o.Active);
        if (obs == null) return new List<FracturedShard2d>();

        var shards = FracturePolygon(obs.Polygon, impactPoint, shardCount, seed, materialTag: "stone", speedScale: 5.5);
        obs.Active = false;
        obs.Integrity = 0;
        RebuildAll();
        return shards;
    }

    /// <summary>
    /// Fractures any <see cref="GeneralPolygon2d"/> (pillar, ghost armor shell, or banished wraith silhouette)
    /// into watertight Voronoi shards using <see cref="PolygonFracture2d.Voronoi"/> +
    /// <see cref="ConvexPartition2d.HertelMehlhorn"/>.
    /// </summary>
    public List<FracturedShard2d> FracturePolygon(
        GeneralPolygon2d poly,
        Vector2d impactPoint,
        int shardCount,
        int seed,
        string materialTag,
        double speedScale = 6.0,
        double lifeSec = 4.5)
    {
        var bounds = poly.Outer.Bounds;
        var sites = GenerateImpactSites(bounds, impactPoint, Math.Max(3, shardCount), seed);
        var frac = PolygonFracture2d.Voronoi(poly, sites);
        var result = new List<FracturedShard2d>();
        if (!frac.Ok) return result;

        var rng = new Random(seed ^ 0x5A17);
        for (int i = 0; i < frac.Shards.Count; i++)
        {
            var gp = frac.Shards[i].Polygon;
            if (gp.Outer.VertexCount < 3 || Math.Abs(gp.Outer.SignedArea) < 1e-4) continue;

            var centroid = ComputeCentroid(gp.Outer);
            var localPts = new Vector2d[gp.Outer.VertexCount];
            for (int k = 0; k < localPts.Length; k++)
                localPts[k] = gp.Outer[k] - centroid;
            var localRing = new Polygon2d(localPts);
            if (localRing.SignedArea < 0.0) localRing.Reverse();

            var localGp = new GeneralPolygon2d(localRing);
            var hm = ConvexPartition2d.HertelMehlhorn(localGp);
            var convexPieces = hm.Ok && hm.Pieces.Count > 0 ? hm.Pieces : new[] { localRing };
            var mesh = PolygonMeshBuilder.BuildQualityMesh(localGp, minAngle: 18.0, maxArea: null);

            var pushDir = centroid - impactPoint;
            if (pushDir.LengthSquared < 1e-8)
                pushDir = new Vector2d(Math.Cos(i * 1.7), Math.Sin(i * 1.7));
            else
                pushDir.Normalize();

            double speed = speedScale * (0.55 + rng.NextDouble() * 0.85);
            result.Add(new FracturedShard2d
            {
                Id = nextShardId++,
                MaterialTag = materialTag,
                LocalPolygon = localRing,
                Mesh = mesh,
                ConvexPieces = convexPieces,
                Position = centroid,
                Velocity = pushDir * speed,
                Angle = 0.0,
                AngularVelocity = (rng.NextDouble() * 2.0 - 1.0) * 7.5,
                Height = 0.35 + rng.NextDouble() * 0.55,
                VerticalVelocity = 2.4 + rng.NextDouble() * 2.8,
                LifeRemaining = lifeSec,
                MaxLife = lifeSec
            });
        }
        return result;
    }

    public bool OpenShortcutGate(int obstacleId)
    {
        var gate = Obstacles.FirstOrDefault(o => o.Id == obstacleId && o.Kind == ObstacleKind.ShortcutGate && o.Active);
        if (gate == null) return false;
        gate.Active = false;
        RebuildAll();
        return true;
    }

    /// <summary>
    /// Resolves sliding circle-vs-level collision against the outer room boundary and all active
    /// Hertel-Mehlhorn convex obstacle pieces.
    /// </summary>
    public Vector2d ResolveCircleCollision(Vector2d pos, double radius)
    {
        var p = pos;
        for (int iter = 0; iter < 3; iter++)
        {
            // Keep strictly inside outer boundary polygon
            p = ConstrainInsideOuterBoundary(p, radius);

            // Push out of every active obstacle's Hertel-Mehlhorn convex pieces
            for (int oi = 0; oi < Obstacles.Count; oi++)
            {
                var obs = Obstacles[oi];
                if (!obs.Active) continue;
                var bb = obs.Polygon.Outer.Bounds;
                if (p.x < bb.Min.x - radius || p.x > bb.Max.x + radius ||
                    p.y < bb.Min.y - radius || p.y > bb.Max.y + radius)
                    continue;

                for (int ci = 0; ci < obs.ConvexPieces.Count; ci++)
                    p = PushCircleOutOfConvexPolygon(p, radius, obs.ConvexPieces[ci]);
            }
        }
        return p;
    }

    private Vector2d ConstrainInsideOuterBoundary(Vector2d p, double radius)
    {
        // Fast inward push from outer boundary edges
        bool inside = OuterBoundary.Contains(p);
        double bestDistSq = double.PositiveInfinity;
        Vector2d bestClosest = p;
        Vector2d bestInwardNormal = Vector2d.Zero;

        int n = OuterBoundary.VertexCount;
        for (int i = 0; i < n; i++)
        {
            var a = OuterBoundary[i];
            var b = OuterBoundary[(i + 1) % n];
            var edge = b - a;
            double len = edge.Length;
            if (len < 1e-12) continue;
            // OuterBoundary is CCW -> inward normal is left perpendicular (-edge.y, edge.x)
            var inward = new Vector2d(-edge.y / len, edge.x / len);
            var closest = ClosestPointOnSegment(a, b, p);
            var diff = p - closest;
            double dSq = diff.LengthSquared;

            if (inside)
            {
                double signed = (p - a).Dot(inward);
                if (signed < radius && dSq < radius * radius)
                {
                    p += inward * (radius - signed);
                }
            }
            else if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestClosest = closest;
                bestInwardNormal = inward;
            }
        }

        if (!inside && bestDistSq < double.PositiveInfinity)
            p = bestClosest + bestInwardNormal * radius;

        return p;
    }

    private static Vector2d PushCircleOutOfConvexPolygon(Vector2d p, double radius, Polygon2d convex)
    {
        int n = convex.VertexCount;
        if (n < 3) return p;

        if (convex.Contains(p))
        {
            // Push along minimum penetration edge normal (outward = right perp of CCW edge)
            double minPen = double.PositiveInfinity;
            Vector2d push = Vector2d.Zero;
            for (int i = 0; i < n; i++)
            {
                var a = convex[i];
                var b = convex[(i + 1) % n];
                var edge = b - a;
                double len = edge.Length;
                if (len < 1e-12) continue;
                var outward = new Vector2d(edge.y / len, -edge.x / len);
                double distToEdge = -(p - a).Dot(outward);
                if (distToEdge < minPen)
                {
                    minPen = distToEdge;
                    push = outward * (distToEdge + radius);
                }
            }
            return p + push;
        }

        double bestDistSq = radius * radius;
        Vector2d closestPt = p;
        bool hit = false;
        for (int i = 0; i < n; i++)
        {
            var c = ClosestPointOnSegment(convex[i], convex[(i + 1) % n], p);
            double dSq = (p - c).LengthSquared;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                closestPt = c;
                hit = true;
            }
        }
        if (!hit) return p;

        var delta = p - closestPt;
        double d = delta.Length;
        if (d < 1e-9) return p;
        return closestPt + delta * (radius / d);
    }

    private Vector2d EnsureInsideVisibilityMesh(Vector2d eye)
    {
        if (VisibilityMesh.TryLocate(eye, out _))
        {
            // Nudge slightly if sitting exactly on a wall segment
            double minWallSq = double.PositiveInfinity;
            Vector2d closest = eye;
            for (int i = 0; i < WallSegments.Count; i++)
            {
                var c = ClosestPointOnSegment(WallSegments[i].A, WallSegments[i].B, eye);
                double dSq = (eye - c).LengthSquared;
                if (dSq < minWallSq) { minWallSq = dSq; closest = c; }
            }
            if (minWallSq < 1e-6)
            {
                var nudge = eye - closest;
                if (nudge.LengthSquared > 1e-12)
                    eye = closest + nudge.Normalized * 0.02;
            }
            return eye;
        }
        return ClampToMeshCentroid(VisibilityMesh, eye);
    }

    private Vector2d ClampToWalkable(Vector2d pt)
    {
        if (WalkableMesh.TryLocate(pt, out _)) return pt;
        return ClampToMeshCentroid(WalkableMesh, pt);
    }

    private static Vector2d ClampToMeshCentroid(ConstrainedMesh2 mesh, Vector2d pt)
    {
        double bestSq = double.PositiveInfinity;
        Vector2d best = pt;
        for (int t = 0; t < mesh.Triangles.Count; t++)
        {
            var tr = mesh.Triangles[t];
            var c = (mesh.Vertices[tr.a] + mesh.Vertices[tr.b] + mesh.Vertices[tr.c]) / 3.0;
            double dSq = (c - pt).LengthSquared;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                best = c;
            }
        }
        return best;
    }

    private static GeneralPolygon2d PickLargestRegion(IReadOnlyList<GeneralPolygon2d> polys)
    {
        GeneralPolygon2d best = polys[0];
        double bestArea = Math.Abs(best.Area);
        for (int i = 1; i < polys.Count; i++)
        {
            double a = Math.Abs(polys[i].Area);
            if (a > bestArea) { bestArea = a; best = polys[i]; }
        }
        return best;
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
            throw new InvalidOperationException($"Level CDT failed: {res.FailureKind} {res.FailureDetail}");
        return res.Mesh;
    }

    internal static List<Vector2d> GenerateImpactSites(AxisAlignedBox2d bounds, Vector2d impact, int count, int seed)
    {
        var rng = new Random(seed);
        var sites = new List<Vector2d>(count);
        double rad = Math.Max(bounds.Width, bounds.Height) * 0.55;
        // Cluster first third near impact for realistic fracture lines radiating from strike
        int inner = Math.Max(2, count / 3);
        for (int i = 0; i < inner; i++)
        {
            double a = (Math.PI * 2.0 * i / inner) + rng.NextDouble() * 0.5;
            double r = rad * (0.12 + rng.NextDouble() * 0.28);
            sites.Add(new Vector2d(
                Math.Clamp(impact.x + Math.Cos(a) * r, bounds.Min.x + 0.02, bounds.Max.x - 0.02),
                Math.Clamp(impact.y + Math.Sin(a) * r, bounds.Min.y + 0.02, bounds.Max.y - 0.02)));
        }
        for (int i = inner; i < count; i++)
        {
            sites.Add(new Vector2d(
                bounds.Min.x + (0.08 + rng.NextDouble() * 0.84) * bounds.Width,
                bounds.Min.y + (0.08 + rng.NextDouble() * 0.84) * bounds.Height));
        }
        return sites;
    }

    public static Polygon2d BuildSectorPolygon(Vector2d origin, Vector2d dir, double radius, double halfAngleRad, int arcSteps = 16)
    {
        double baseAng = Math.Atan2(dir.y, dir.x);
        var pts = new Vector2d[arcSteps + 2];
        pts[0] = origin;
        for (int i = 0; i <= arcSteps; i++)
        {
            double t = (double)i / arcSteps;
            double a = baseAng - halfAngleRad + t * (2.0 * halfAngleRad);
            pts[i + 1] = new Vector2d(origin.x + Math.Cos(a) * radius, origin.y + Math.Sin(a) * radius);
        }
        var poly = new Polygon2d(pts);
        if (poly.SignedArea < 0.0) poly.Reverse();
        return poly;
    }

    public static Polygon2d BuildDiscPolygon(Vector2d center, double radius, int sides = 20)
    {
        var pts = new Vector2d[sides];
        for (int i = 0; i < sides; i++)
        {
            double a = Math.PI * 2.0 * i / sides;
            pts[i] = new Vector2d(center.x + Math.Cos(a) * radius, center.y + Math.Sin(a) * radius);
        }
        return new Polygon2d(pts);
    }

    private static Vector2d Reflect(Vector2d incoming, Vector2d normal)
    {
        var n = normal.Dot(incoming) <= 0.0 ? normal : -normal;
        n.Normalize();
        var r = incoming - 2.0 * incoming.Dot(n) * n;
        return r.LengthSquared > 1e-12 ? r.Normalized : incoming;
    }

    private static Vector2d ClosestPointOnSegment(Vector2d a, Vector2d b, Vector2d p)
    {
        var ab = b - a;
        double lenSq = ab.LengthSquared;
        if (lenSq < 1e-14) return a;
        double t = Math.Clamp((p - a).Dot(ab) / lenSq, 0.0, 1.0);
        return a + ab * t;
    }

    public static Vector2d ComputeCentroid(Polygon2d poly)
    {
        double a = 0.0, cx = 0.0, cy = 0.0;
        int n = poly.VertexCount;
        for (int i = 0; i < n; i++)
        {
            var p0 = poly[i];
            var p1 = poly[(i + 1) % n];
            double cross = p0.x * p1.y - p1.x * p0.y;
            a += cross;
            cx += (p0.x + p1.x) * cross;
            cy += (p0.y + p1.y) * cross;
        }
        if (Math.Abs(a) < 1e-12)
        {
            var avg = Vector2d.Zero;
            for (int i = 0; i < n; i++) avg += poly[i];
            return avg / Math.Max(1, n);
        }
        return new Vector2d(cx / (3.0 * a), cy / (3.0 * a));
    }
}
