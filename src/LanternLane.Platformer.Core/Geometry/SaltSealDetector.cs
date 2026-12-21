using g3;

namespace LanternLane.Platformer.Core.Geometry;

/// <summary>
/// Detects closed "salt/light seal" loops from arbitrary line segments using geometry3Sharp's
/// Arrangement2d + GraphCells2d. Built for the upcoming co-op team finisher and fuzz-tested now.
/// </summary>
public static class SaltSealDetector
{
    public static List<Polygon2d> FindClosedSeals(
        IReadOnlyList<(Vector2d A, Vector2d B)> segments,
        AxisAlignedBox2d boundsHint,
        double minArea = 1e-6,
        double snapTol = 1e-5)
    {
        var arr = new Arrangement2d(boundsHint)
        {
            VertexSnapTol = snapTol
        };

        for (int i = 0; i < segments.Count; i++)
        {
            var (a, b) = segments[i];
            if (!double.IsFinite(a.x) || !double.IsFinite(a.y) || !double.IsFinite(b.x) || !double.IsFinite(b.y))
                continue;
            if ((b - a).Length <= snapTol)
                continue;
            arr.Insert(a, b, gid: i);
        }

        var cells = new GraphCells2d(arr.Graph);
        cells.FindCells();
        List<Polygon2d> all = cells.CellsToPolygons(p =>
            p.VertexCount >= 3 &&
            PlatformerGeometryChecks.AllFinite(p) &&
            Math.Abs(PlatformerGeometryChecks.SignedArea(p)) >= minArea);

        return all;
    }
}
