using g3;

namespace LanternLane.Platformer.Core.Geometry;

public sealed record InvariantCheckResult(bool Ok, double MetricError, string Message);

/// <summary>
/// Runtime &amp; test geometry invariant checks built directly around geometry3Sharp outputs.
/// Any reproducible failure in geometry3Sharp should be filed upstream with a procedural repro.
/// </summary>
public static class PlatformerGeometryChecks
{
    public static double SignedArea(Polygon2d poly)
    {
        int n = poly.VertexCount;
        if (n < 3) return 0.0;
        double sum = 0.0;
        for (int i = 0; i < n; i++)
        {
            Vector2d a = poly[i];
            Vector2d b = poly[(i + 1) % n];
            sum += a.x * b.y - b.x * a.y;
        }
        return 0.5 * sum;
    }

    public static double TotalArea(IEnumerable<GeneralPolygon2d> polygons)
    {
        double area = 0.0;
        foreach (var gp in polygons)
        {
            area += Math.Abs(SignedArea(gp.Outer));
            foreach (var hole in gp.Holes)
                area -= Math.Abs(SignedArea(hole));
        }
        return area;
    }

    public static bool AllFinite(Polygon2d poly)
    {
        for (int i = 0; i < poly.VertexCount; i++)
        {
            Vector2d v = poly[i];
            if (!double.IsFinite(v.x) || !double.IsFinite(v.y))
                return false;
        }
        return true;
    }

    public static bool AllFinite(IEnumerable<GeneralPolygon2d> polygons)
    {
        foreach (var gp in polygons)
        {
            if (!AllFinite(gp.Outer)) return false;
            foreach (var hole in gp.Holes)
            {
                if (!AllFinite(hole)) return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Verifies area(before) == area(after) + area(removed) within a scale-aware tolerance.
    /// </summary>
    public static InvariantCheckResult CheckAreaConserved(
        double areaBefore,
        double areaAfter,
        double areaRemoved,
        double worldScale,
        double relTol = 1e-8)
    {
        if (!double.IsFinite(areaBefore) || !double.IsFinite(areaAfter) || !double.IsFinite(areaRemoved))
            return new InvariantCheckResult(false, double.NaN, "Non-finite area in carve.");

        double delta = Math.Abs(areaBefore - (areaAfter + areaRemoved));
        double scaleRef = Math.Max(1.0 * worldScale * worldScale, areaBefore);
        double tol = scaleRef * relTol;
        if (delta > tol)
            return new InvariantCheckResult(false, delta, $"Carve area drift {delta:E3} > tol {tol:E3} (before={areaBefore:G17}, after={areaAfter:G17}, removed={areaRemoved:G17}).");

        return new InvariantCheckResult(true, delta, "ok");
    }

    /// <summary>
    /// Verifies a CDT shatter is watertight: finite vertices, positive-area CCW triangles,
    /// zero inverted/degenerate faces, and sum(triangle areas) == original pane area.
    /// </summary>
    public static InvariantCheckResult CheckWatertightShatter(
        ConstrainedMesh2 mesh,
        double expectedArea,
        double worldScale,
        double relTol = 1e-8)
    {
        if (mesh.TriangleCount <= 0)
            return new InvariantCheckResult(false, expectedArea, "Shatter produced zero triangles.");

        double minTriTol = expectedArea * 1e-12;
        double sumArea = 0.0;
        var directedEdges = new Dictionary<(int, int), int>();

        for (int t = 0; t < mesh.TriangleCount; t++)
        {
            Index3i tri = mesh.Triangles[t];
            Vector2d a = mesh.Vertices[tri.a];
            Vector2d b = mesh.Vertices[tri.b];
            Vector2d c = mesh.Vertices[tri.c];
            if (!double.IsFinite(a.x) || !double.IsFinite(a.y) ||
                !double.IsFinite(b.x) || !double.IsFinite(b.y) ||
                !double.IsFinite(c.x) || !double.IsFinite(c.y))
            {
                return new InvariantCheckResult(false, double.NaN, $"Triangle {t} has non-finite vertex.");
            }

            double signed = 0.5 * ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
            if (signed <= minTriTol)
                return new InvariantCheckResult(false, signed, $"Triangle {t} is inverted or degenerate (area={signed:E3}).");

            sumArea += signed;
            CountEdge(directedEdges, tri.a, tri.b);
            CountEdge(directedEdges, tri.b, tri.c);
            CountEdge(directedEdges, tri.c, tri.a);
        }

        // In a watertight planar manifold mesh, every interior directed edge (u,v) matches its reverse (v,u) once;
        // boundary directed edges appear exactly once with no duplicate orientation.
        foreach (var kv in directedEdges)
        {
            if (kv.Value != 1)
                return new InvariantCheckResult(false, kv.Value, $"Non-manifold duplicate directed edge ({kv.Key.Item1}->{kv.Key.Item2}) count={kv.Value}.");
        }

        double delta = Math.Abs(sumArea - expectedArea);
        double scaleRef = Math.Max(1.0 * worldScale * worldScale, expectedArea);
        double tol = scaleRef * relTol;
        if (delta > tol)
            return new InvariantCheckResult(false, delta, $"Shatter area mismatch {delta:E3} > tol {tol:E3} (sum={sumArea:G17}, expected={expectedArea:G17}).");

        return new InvariantCheckResult(true, delta, "ok");
    }

    public static InvariantCheckResult CheckBroadphaseMatchesBruteForce(
        IReadOnlyList<int> broadphaseIds,
        IReadOnlyList<int> bruteForceIds)
    {
        if (broadphaseIds.Count != bruteForceIds.Count)
            return new InvariantCheckResult(false, Math.Abs(broadphaseIds.Count - bruteForceIds.Count),
                $"Broadphase count {broadphaseIds.Count} != brute force count {bruteForceIds.Count}.");

        for (int i = 0; i < broadphaseIds.Count; i++)
        {
            if (broadphaseIds[i] != bruteForceIds[i])
                return new InvariantCheckResult(false, 1.0,
                    $"Broadphase mismatch at index {i}: bp={broadphaseIds[i]} != bf={bruteForceIds[i]}.");
        }
        return new InvariantCheckResult(true, 0.0, "ok");
    }

    private static void CountEdge(Dictionary<(int, int), int> map, int a, int b)
    {
        var key = (a, b);
        map.TryGetValue(key, out int prev);
        map[key] = prev + 1;
    }
}
