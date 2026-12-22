using System.Reflection;
using System.Text.Json;
using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Geometry;

/// <summary>
/// A 2D triangulated polygon mesh built via geometry3Sharp (<see cref="QualityMesh2"/> /
/// <see cref="ConstrainedDelaunayMesh2"/>), carrying rest and deformed vertex buffers,
/// per-vertex normalized distance to boundary (for shader rim-glow and inner depth shading),
/// and optional skeletal Linear Blend Skinning weights.
/// </summary>
public sealed class PolygonMesh2d
{
    public Vector2d[] RestPositions { get; init; } = Array.Empty<Vector2d>();
    public Vector2d[] Positions { get; init; } = Array.Empty<Vector2d>();
    public Index3i[] Triangles { get; init; } = Array.Empty<Index3i>();

    /// <summary>Normalized distance from the polygon boundary: 0 at outer rim, 1 in deep interior.</summary>
    public double[] EdgeDistance { get; init; } = Array.Empty<double>();

    public (int A, int B)[] BoundaryEdges { get; init; } = Array.Empty<(int, int)>();
    public Vector2d[] OuterContour { get; init; } = Array.Empty<Vector2d>();
    public ConstrainedMesh2? SourceMesh { get; init; }

    public int VertexCount => Positions.Length;
    public int TriangleCount => Triangles.Length;

    public static double TriSignedArea(Vector2d a, Vector2d b, Vector2d c) =>
        0.5 * ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));

    public double SignedArea()
    {
        double area = 0.0;
        for (int i = 0; i < Triangles.Length; i++)
        {
            var t = Triangles[i];
            area += TriSignedArea(Positions[t.a], Positions[t.b], Positions[t.c]);
        }
        return area;
    }

    public double RestSignedArea()
    {
        double area = 0.0;
        for (int i = 0; i < Triangles.Length; i++)
        {
            var t = Triangles[i];
            area += TriSignedArea(RestPositions[t.a], RestPositions[t.b], RestPositions[t.c]);
        }
        return area;
    }

    public int CountFlippedTriangles()
    {
        int flipped = 0;
        for (int i = 0; i < Triangles.Length; i++)
        {
            var t = Triangles[i];
            if (TriSignedArea(Positions[t.a], Positions[t.b], Positions[t.c]) <= 0.0)
                flipped++;
        }
        return flipped;
    }

    public AxisAlignedBox2d ComputeBounds()
    {
        var box = AxisAlignedBox2d.Empty;
        for (int i = 0; i < Positions.Length; i++)
            box.Contain(Positions[i]);
        return box;
    }

    public PolygonMesh2d Clone() => new()
    {
        RestPositions = (Vector2d[])RestPositions.Clone(),
        Positions = (Vector2d[])Positions.Clone(),
        Triangles = (Index3i[])Triangles.Clone(),
        EdgeDistance = (double[])EdgeDistance.Clone(),
        BoundaryEdges = (ValueTuple<int, int>[])BoundaryEdges.Clone(),
        OuterContour = (Vector2d[])OuterContour.Clone(),
        SourceMesh = SourceMesh
    };
}

/// <summary>
/// Builds quality 2D polygon meshes using geometry3Sharp's <see cref="QualityMesh2"/> and
/// <see cref="ConstrainedDelaunayMesh2"/>, ensuring positive CCW orientation and per-vertex boundary distance.
/// </summary>
public static class PolygonMeshBuilder
{
    public static PolygonMesh2d BuildQualityMesh(
        GeneralPolygon2d polygon,
        double minAngle = 22.0,
        double? maxArea = null,
        double simplifyTolerance = 0.0)
    {
        var working = polygon;
        if (simplifyTolerance > 0.0)
        {
            var simp = Clipper2Polygons.Simplify(new[] { polygon }, simplifyTolerance);
            if (simp.Ok && simp.Polygons.Count > 0)
                working = simp.Polygons[0];
        }

        var input = new ConstrainedMesh2Input();
        AddRing(input, working.Outer, isHole: false);
        foreach (var hole in working.Holes)
            AddRing(input, hole, isHole: true);

        ConstrainedMesh2? mesh = null;
        if (minAngle > 0.0 || maxArea.HasValue)
        {
            var qm = new QualityMesh2
            {
                MinAngle = minAngle,
                MaxArea = maxArea,
                SteinerLimit = 1200
            };
            var qRes = qm.Compute(input);
            if (qRes.Status == Triangulation2Status.Success && qRes.Mesh != null && qRes.Mesh.Triangles.Count > 0)
                mesh = qRes.Mesh;
        }

        if (mesh == null)
        {
            var cdtRes = new ConstrainedDelaunayMesh2().Compute(input);
            if (cdtRes.Status != Triangulation2Status.Success || cdtRes.Mesh == null || cdtRes.Mesh.Triangles.Count == 0)
                throw new InvalidOperationException($"Triangulation failed: {cdtRes.FailureKind} {cdtRes.FailureDetail}");
            mesh = cdtRes.Mesh;
        }

        return FromConstrainedMesh(mesh, working.Outer);
    }

    public static PolygonMesh2d BuildFromRing(
        IReadOnlyList<Vector2d> ring,
        double minAngle = 22.0,
        double? maxArea = null)
    {
        var poly = new Polygon2d(ring);
        if (poly.SignedArea < 0.0) poly.Reverse();
        return BuildQualityMesh(new GeneralPolygon2d(poly), minAngle, maxArea);
    }

    public static PolygonMesh2d BuildCapsuleLimb(double length, double rStart, double rEnd, int capSegments = 5)
    {
        var pts = new List<Vector2d>((capSegments + 1) * 2);
        // End cap around (length, 0) from -pi/2 to +pi/2
        for (int i = 0; i <= capSegments; i++)
        {
            double a = -Math.PI * 0.5 + Math.PI * i / capSegments;
            pts.Add(new Vector2d(length + Math.Cos(a) * rEnd, Math.Sin(a) * rEnd));
        }
        // Start cap around (0, 0) from +pi/2 to 3*pi/2
        for (int i = 0; i <= capSegments; i++)
        {
            double a = Math.PI * 0.5 + Math.PI * i / capSegments;
            pts.Add(new Vector2d(Math.Cos(a) * rStart, Math.Sin(a) * rStart));
        }
        return BuildFromRing(pts, minAngle: 20.0, maxArea: Math.Max(0.02, length * Math.Max(rStart, rEnd) * 0.35));
    }

    public static PolygonMesh2d FromConstrainedMesh(ConstrainedMesh2 mesh, Polygon2d? outerHint = null)
    {
        int vc = mesh.Vertices.Count;
        var rest = new Vector2d[vc];
        var pos = new Vector2d[vc];
        for (int i = 0; i < vc; i++)
        {
            rest[i] = mesh.Vertices[i];
            pos[i] = rest[i];
        }

        var tris = new Index3i[mesh.Triangles.Count];
        for (int i = 0; i < tris.Length; i++)
        {
            var t = mesh.Triangles[i];
            if (PolygonMesh2d.TriSignedArea(rest[t.a], rest[t.b], rest[t.c]) < 0.0)
                t = new Index3i(t.a, t.c, t.b);
            tris[i] = t;
        }

        var boundaryEdges = ExtractBoundaryEdges(tris);
        var edgeDist = ComputeEdgeDistances(rest, boundaryEdges);

        Vector2d[] contour;
        if (outerHint != null && outerHint.VertexCount >= 3)
        {
            contour = new Vector2d[outerHint.VertexCount];
            for (int i = 0; i < contour.Length; i++) contour[i] = outerHint[i];
        }
        else
        {
            contour = rest;
        }

        return new PolygonMesh2d
        {
            RestPositions = rest,
            Positions = pos,
            Triangles = tris,
            EdgeDistance = edgeDist,
            BoundaryEdges = boundaryEdges,
            OuterContour = contour,
            SourceMesh = mesh
        };
    }

    private static void AddRing(ConstrainedMesh2Input input, Polygon2d ring, bool isHole)
    {
        if (ring == null || ring.VertexCount < 3) return;
        int n = ring.VertexCount;
        var ids = new int[n];
        for (int i = 0; i < n; i++)
        {
            ids[i] = input.Points.Count;
            input.Points.Add(ring[i]);
        }
        input.Rings.Add(new Mesh2Ring(ids, isHole));
    }

    private static (int A, int B)[] ExtractBoundaryEdges(Index3i[] tris)
    {
        var counts = new Dictionary<(int, int), (int Count, int A, int B)>();
        void CountEdge(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            if (counts.TryGetValue(key, out var cur))
                counts[key] = (cur.Count + 1, cur.A, cur.B);
            else
                counts[key] = (1, a, b);
        }

        for (int i = 0; i < tris.Length; i++)
        {
            var t = tris[i];
            CountEdge(t.a, t.b);
            CountEdge(t.b, t.c);
            CountEdge(t.c, t.a);
        }

        var edges = new List<(int A, int B)>();
        foreach (var kv in counts)
            if (kv.Value.Count == 1)
                edges.Add((kv.Value.A, kv.Value.B));
        return edges.ToArray();
    }

    private static double[] ComputeEdgeDistances(Vector2d[] verts, (int A, int B)[] boundaryEdges)
    {
        var dists = new double[verts.Length];
        if (boundaryEdges.Length == 0) return dists;

        var isBoundaryVert = new bool[verts.Length];
        for (int i = 0; i < boundaryEdges.Length; i++)
        {
            isBoundaryVert[boundaryEdges[i].A] = true;
            isBoundaryVert[boundaryEdges[i].B] = true;
        }

        double maxD = 0.0;
        for (int vi = 0; vi < verts.Length; vi++)
        {
            if (isBoundaryVert[vi])
            {
                dists[vi] = 0.0;
                continue;
            }
            double bestSq = double.PositiveInfinity;
            var p = verts[vi];
            for (int ei = 0; ei < boundaryEdges.Length; ei++)
            {
                var seg = new Segment2d(verts[boundaryEdges[ei].A], verts[boundaryEdges[ei].B]);
                double dSq = seg.DistanceSquared(p);
                if (dSq < bestSq) bestSq = dSq;
            }
            double d = Math.Sqrt(bestSq);
            dists[vi] = d;
            if (d > maxD) maxD = d;
        }

        if (maxD > 1e-9)
        {
            double inv = 1.0 / maxD;
            for (int i = 0; i < dists.Length; i++)
                dists[i] = Math.Clamp(dists[i] * inv, 0.0, 1.0);
        }
        return dists;
    }
}

public sealed class PolygonShapeEntry
{
    public double MinAngle { get; set; } = 22.0;
    public double? MaxArea { get; set; }
    public double[][] Points { get; set; } = Array.Empty<double[]>();
}

public sealed class PolygonShapeFile
{
    public Dictionary<string, PolygonShapeEntry> Shapes { get; set; } = new();
}

/// <summary>
/// Loads data-driven polygon contours from embedded JSON and builds cached quality-triangulated meshes.
/// </summary>
public sealed class PolygonShapeCatalog
{
    private static readonly Lazy<PolygonShapeCatalog> Shared = new(() => LoadEmbedded());
    public static PolygonShapeCatalog Default => Shared.Value;

    private readonly Dictionary<string, PolygonMesh2d> meshes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GeneralPolygon2d> polygons = new(StringComparer.OrdinalIgnoreCase);

    public PolygonMesh2d GetMeshClone(string name) => meshes[name].Clone();
    public GeneralPolygon2d GetPolygon(string name) => polygons[name];
    public IReadOnlyCollection<string> Names => meshes.Keys;

    private static PolygonShapeCatalog LoadEmbedded()
    {
        var asm = Assembly.GetExecutingAssembly();
        const string resName = "LanternLane.Vigil.Core.Data.polygon_shapes.json";
        using var stream = asm.GetManifestResourceStream(resName)
            ?? throw new InvalidOperationException($"Missing embedded resource {resName}");
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var file = JsonSerializer.Deserialize<PolygonShapeFile>(stream, opts)
            ?? throw new InvalidOperationException("Failed to deserialize polygon_shapes.json");

        var catalog = new PolygonShapeCatalog();
        foreach (var kv in file.Shapes)
        {
            var pts = new Vector2d[kv.Value.Points.Length];
            for (int i = 0; i < pts.Length; i++)
                pts[i] = new Vector2d(kv.Value.Points[i][0], kv.Value.Points[i][1]);
            var ring = new Polygon2d(pts);
            if (ring.SignedArea < 0.0) ring.Reverse();
            var gp = new GeneralPolygon2d(ring);
            catalog.polygons[kv.Key] = gp;
            catalog.meshes[kv.Key] = PolygonMeshBuilder.BuildQualityMesh(gp, kv.Value.MinAngle, kv.Value.MaxArea);
        }
        return catalog;
    }
}
