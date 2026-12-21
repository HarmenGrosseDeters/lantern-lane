using g3;
using g3.Clipper2;

namespace LanternLane.Core.Geometry;

/// <summary>
/// Walkable navigation mesh built with geometry3Sharp's ConstrainedDelaunayMesh2.
/// Obstacles (walls, barred doors, blocking furniture) are subtracted via Clipper2Polygons
/// to produce clean non-overlapping floor rings, then triangulated with CDT.
/// </summary>
public sealed class NavMesh2d
{
    public ConstrainedMesh2 Mesh { get; }
    public Triangulation2Status Status { get; }
    public IReadOnlyList<GeneralPolygon2d> WalkableRegion { get; }
    public int BuildVersion { get; }

    private readonly Vector2d[] centroids;

    private NavMesh2d(
        ConstrainedMesh2 mesh,
        Triangulation2Status status,
        IReadOnlyList<GeneralPolygon2d> walkableRegion,
        int buildVersion)
    {
        Mesh = mesh;
        Status = status;
        WalkableRegion = walkableRegion;
        BuildVersion = buildVersion;

        int triCount = mesh.TriangleCount;
        centroids = new Vector2d[triCount];
        for (int t = 0; t < triCount; t++)
        {
            Index3i tri = mesh.Triangles[t];
            Vector2d a = mesh.Vertices[tri.a];
            Vector2d b = mesh.Vertices[tri.b];
            Vector2d c = mesh.Vertices[tri.c];
            centroids[t] = new Vector2d((a.x + b.x + c.x) / 3.0, (a.y + b.y + c.y) / 3.0);
        }
    }

    public int TriangleCount => Mesh.TriangleCount;

    /// <summary>
    /// Builds a CDT navmesh for <paramref name="outerFloor"/> minus <paramref name="obstacles"/>.
    /// Optional <paramref name="clearance"/> erodes the walkable space via Clipper2Polygons.Offset.
    /// </summary>
    public static NavMesh2d Build(
        Polygon2d outerFloor,
        IReadOnlyList<Polygon2d> obstacles,
        double clearance = 0.0,
        int buildVersion = 1,
        Clipper2Options? clipperOptions = null)
    {
        Clipper2Options opts = clipperOptions ?? GeometryHelpers.DefaultOptions();
        var subject = new[] { GeometryHelpers.ToGeneral(outerFloor) };

        List<GeneralPolygon2d> walkable;
        if (obstacles.Count > 0)
        {
            var clip = new List<GeneralPolygon2d>(obstacles.Count);
            for (int i = 0; i < obstacles.Count; i++)
            {
                if (obstacles[i].VertexCount >= 3)
                    clip.Add(GeometryHelpers.ToGeneral(obstacles[i]));
            }

            Clipper2Result diff = clip.Count > 0
                ? GeometryHelpers.Subtract(subject, clip, opts)
                : Clipper2Polygons.Union(subject, null, opts);

            if (!diff.Ok || diff.Polygons.Count == 0)
                throw new InvalidOperationException($"Failed to compute walkable floor boolean: {diff.Status} {diff.Error}");
            walkable = diff.Polygons;
        }
        else
        {
            walkable = new List<GeneralPolygon2d>(subject);
        }

        if (clearance > 0.0)
        {
            Clipper2Result eroded = Clipper2Polygons.Offset(walkable, -clearance, new Clipper2Options
            {
                FillRule = opts.FillRule,
                PrecisionBits = opts.PrecisionBits,
                JoinType = JoinType.Miter
            });
            if (eroded.Ok && eroded.Polygons.Count > 0)
                walkable = eroded.Polygons;
        }

        var input = new ConstrainedMesh2Input();
        foreach (var gp in walkable)
        {
            int[] outerIds = AddRingPoints(input, GeometryHelpers.EnsureCCW(gp.Outer));
            if (outerIds.Length >= 3)
                input.Rings.Add(new Mesh2Ring(outerIds, hole: false));

            foreach (var hole in gp.Holes)
            {
                int[] holeIds = AddRingPoints(input, GeometryHelpers.EnsureCW(hole));
                if (holeIds.Length >= 3)
                    input.Rings.Add(new Mesh2Ring(holeIds, hole: true));
            }
        }

        var cdt = new ConstrainedDelaunayMesh2 { ResolveCrossings = true };
        ConstrainedTriangulation2Result result = cdt.Compute(input);
        if (result.Status == Triangulation2Status.Failed || result.Mesh == null)
        {
            throw new InvalidOperationException(
                $"ConstrainedDelaunayMesh2 failed: {result.FailureKind} {result.FailureDetail}");
        }

        return new NavMesh2d(result.Mesh, result.Status, walkable, buildVersion);
    }

    private static int[] AddRingPoints(ConstrainedMesh2Input input, Polygon2d ring)
    {
        int n = ring.VertexCount;
        var ids = new int[n];
        for (int i = 0; i < n; i++)
        {
            ids[i] = input.Points.Count;
            input.Points.Add(ring[i]);
        }
        return ids;
    }

    public bool TryLocate(Vector2d point, out int triangleId)
    {
        if (TriangleCount == 0)
        {
            triangleId = -1;
            return false;
        }
        return Mesh.TryLocate(point, out triangleId);
    }

    public Vector2d GetTriangleCentroid(int triangleId) => centroids[triangleId];

    /// <summary>
    /// Computes the nearest walkable triangle centroid to <paramref name="point"/> if point is slightly off-mesh.
    /// </summary>
    public int LocateOrNearestTriangle(Vector2d point)
    {
        if (TryLocate(point, out int tid))
            return tid;

        int best = -1;
        double bestDistSq = double.PositiveInfinity;
        for (int t = 0; t < centroids.Length; t++)
        {
            double d = centroids[t].DistanceSquared(point);
            if (d < bestDistSq)
            {
                bestDistSq = d;
                best = t;
            }
        }
        return best;
    }

    /// <summary>
    /// Returns a per-triangle reachability mask computed by BFS over the CDT dual graph
    /// starting from the triangle containing (or nearest to) <paramref name="start"/>.
    /// </summary>
    public bool[] GetReachableMask(Vector2d start)
    {
        var reachable = new bool[TriangleCount];
        if (TriangleCount == 0)
            return reachable;

        int startTri = LocateOrNearestTriangle(start);
        if (startTri < 0)
            return reachable;

        var queue = new Queue<int>();
        queue.Enqueue(startTri);
        reachable[startTri] = true;
        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            Index3i nb = Mesh.Neighbours[cur];
            if (nb.a >= 0 && !reachable[nb.a]) { reachable[nb.a] = true; queue.Enqueue(nb.a); }
            if (nb.b >= 0 && !reachable[nb.b]) { reachable[nb.b] = true; queue.Enqueue(nb.b); }
            if (nb.c >= 0 && !reachable[nb.c]) { reachable[nb.c] = true; queue.Enqueue(nb.c); }
        }
        return reachable;
    }

    /// <summary>
    /// Finds a shortest path between <paramref name="start"/> and <paramref name="goal"/> across the CDT
    /// triangle dual graph using DijkstraGraphDistance, smoothed with the simple funnel algorithm.
    /// Returns null when no path connects the triangles (e.g. a room is completely barred off).
    /// </summary>
    public List<Vector2d>? FindPath(Vector2d start, Vector2d goal, bool requireExactLocate = true)
    {
        if (TriangleCount == 0)
            return null;

        int startTri, goalTri;
        if (requireExactLocate)
        {
            if (!TryLocate(start, out startTri) || !TryLocate(goal, out goalTri))
                return null;
        }
        else
        {
            startTri = LocateOrNearestTriangle(start);
            goalTri = LocateOrNearestTriangle(goal);
            if (startTri < 0 || goalTri < 0)
                return null;
        }

        if (startTri == goalTri)
            return new List<Vector2d> { start, goal };

        var dijkstra = new DijkstraGraphDistance(
            TriangleCount,
            bSparse: false,
            nodeId => true,
            (a, b) => (float)centroids[a].Distance(centroids[b]),
            GetNeighbors);

        dijkstra.AddSeed(startTri, 0f);
        dijkstra.ComputeToNode(goalTri);

        if (dijkstra.GetDistance(goalTri) >= DijkstraGraphDistance.InvalidValue)
            return null;

        var triPath = new List<int>();
        if (!dijkstra.GetPathToSeed(goalTri, triPath) || triPath.Count == 0)
            return null;

        // GetPathToSeed walks goal -> start; reverse to start -> goal.
        triPath.Reverse();
        return SmoothPathFunnel(start, goal, triPath);
    }

    private IEnumerable<int> GetNeighbors(int t)
    {
        Index3i nb = Mesh.Neighbours[t];
        int a = nb.a, b = nb.b, c = nb.c;
        if (a >= 0) yield return a;
        if (b >= 0) yield return b;
        if (c >= 0) yield return c;
    }

    /// <summary>
    /// Simple Stupid Funnel algorithm (Mononen / Recast) in Y-up CCW coordinates.
    /// TriArea2(a, b, c) &gt; 0 means c is to the LEFT of directed segment a -&gt; b.
    /// </summary>
    private List<Vector2d> SmoothPathFunnel(Vector2d start, Vector2d goal, List<int> triPath)
    {
        if (triPath.Count <= 1)
            return new List<Vector2d> { start, goal };

        var lefts = new List<Vector2d>(triPath.Count + 1);
        var rights = new List<Vector2d>(triPath.Count + 1);

        // Build oriented portals crossing from triPath[i] into triPath[i + 1].
        for (int i = 0; i < triPath.Count - 1; i++)
        {
            int cur = triPath[i];
            int next = triPath[i + 1];
            Index3i tri = Mesh.Triangles[cur];
            Index3i nb = Mesh.Neighbours[cur];
            int edgeIdx = nb.a == next ? 0 : nb.b == next ? 1 : 2;
            // Looking outward across the edge opposite tri[edgeIdx]: tri[(edgeIdx+1)%3] is RIGHT, tri[(edgeIdx+2)%3] is LEFT.
            Vector2d right = Mesh.Vertices[tri[(edgeIdx + 1) % 3]];
            Vector2d left = Mesh.Vertices[tri[(edgeIdx + 2) % 3]];
            lefts.Add(left);
            rights.Add(right);
        }

        lefts.Add(goal);
        rights.Add(goal);

        var path = new List<Vector2d> { start };
        Vector2d portalApex = start;
        Vector2d portalLeft = start;
        Vector2d portalRight = start;
        int apexIndex = -1;
        int leftIndex = -1;
        int rightIndex = -1;

        for (int i = 0; i < lefts.Count; i++)
        {
            Vector2d left = lefts[i];
            Vector2d right = rights[i];

            // Tighten right side (right moves leftward into the funnel).
            if (TriArea2(portalApex, portalRight, right) >= 0.0)
            {
                if (portalApex.DistanceSquared(portalRight) <= 1e-24 || TriArea2(portalApex, portalLeft, right) < 0.0)
                {
                    portalRight = right;
                    rightIndex = i;
                }
                else
                {
                    // Right crossed over left: commit left as the new apex.
                    path.Add(portalLeft);
                    portalApex = portalLeft;
                    apexIndex = leftIndex;
                    portalLeft = portalApex;
                    portalRight = portalApex;
                    leftIndex = apexIndex;
                    rightIndex = apexIndex;
                    i = apexIndex;
                    continue;
                }
            }

            // Tighten left side (left moves rightward into the funnel).
            if (TriArea2(portalApex, portalLeft, left) <= 0.0)
            {
                if (portalApex.DistanceSquared(portalLeft) <= 1e-24 || TriArea2(portalApex, portalRight, left) > 0.0)
                {
                    portalLeft = left;
                    leftIndex = i;
                }
                else
                {
                    // Left crossed over right: commit right as the new apex.
                    path.Add(portalRight);
                    portalApex = portalRight;
                    apexIndex = rightIndex;
                    portalLeft = portalApex;
                    portalRight = portalApex;
                    leftIndex = apexIndex;
                    rightIndex = apexIndex;
                    i = apexIndex;
                    continue;
                }
            }
        }

        if (path[^1].DistanceSquared(goal) > 1e-18)
            path.Add(goal);

        return path;
    }

    private static double TriArea2(Vector2d a, Vector2d b, Vector2d c)
    {
        return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
    }

    /// <summary>
    /// Diagnostic helper verifying that every triangle is CCW, finite, and has positive area.
    /// </summary>
    public bool AreAllTrianglesValid()
    {
        for (int t = 0; t < Mesh.TriangleCount; t++)
        {
            Index3i tri = Mesh.Triangles[t];
            Vector2d a = Mesh.Vertices[tri.a];
            Vector2d b = Mesh.Vertices[tri.b];
            Vector2d c = Mesh.Vertices[tri.c];
            if (!double.IsFinite(a.x) || !double.IsFinite(a.y) ||
                !double.IsFinite(b.x) || !double.IsFinite(b.y) ||
                !double.IsFinite(c.x) || !double.IsFinite(c.y))
                return false;
            if (TriArea2(a, b, c) <= 0.0)
                return false;
        }
        return true;
    }
}
