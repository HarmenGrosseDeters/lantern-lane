using g3;

namespace LanternLane.Vigil.Core.Geometry;

public sealed record SaltSealCell(Polygon2d OuterPolygon, PolygonMesh2d Mesh, Vector2d Centroid, double Area);

/// <summary>
/// Extracts enclosed polygonal Salt Chalk ward zones from player-placed or drawn chalk segments
/// using geometry3Sharp's <see cref="Arrangement2d"/> + <see cref="GraphCells2d"/>.
/// </summary>
public static class SaltSealGeometry
{
    public static List<SaltSealCell> ExtractClosedSeals(
        IReadOnlyList<(Vector2d A, Vector2d B)> segments,
        double minArea = 1.2,
        double snapTol = 0.35)
    {
        var result = new List<SaltSealCell>();
        if (segments.Count < 3) return result;

        var bounds = AxisAlignedBox2d.Empty;
        for (int i = 0; i < segments.Count; i++)
        {
            bounds.Contain(segments[i].A);
            bounds.Contain(segments[i].B);
        }
        bounds.Expand(2.0);

        var arr = new Arrangement2d(bounds) { VertexSnapTol = snapTol };
        for (int i = 0; i < segments.Count; i++)
        {
            var (a, b) = segments[i];
            if (!double.IsFinite(a.x) || !double.IsFinite(a.y) || !double.IsFinite(b.x) || !double.IsFinite(b.y))
                continue;
            if ((b - a).Length <= snapTol * 0.5) continue;
            arr.Insert(a, b, gid: i);
        }

        var cells = new GraphCells2d(arr.Graph);
        cells.FindCells();
        // GraphCells2d returns both sides of each loop: bounded interior cells are clockwise (SignedArea < 0),
        // while the infinite exterior boundary loop is counter-clockwise (SignedArea > 0).
        var polys = cells.CellsToPolygons(p =>
            p.VertexCount >= 3 &&
            AllFinite(p) &&
            p.SignedArea <= -minArea);

        for (int i = 0; i < polys.Count; i++)
        {
            var p = polys[i];
            p.Reverse(); // Convert interior CW cell to standard CCW Polygon2d
            try
            {
                var mesh = PolygonMeshBuilder.BuildQualityMesh(new GeneralPolygon2d(p), minAngle: 18.0, maxArea: null);
                var centroid = VigilLevelGeometry.ComputeCentroid(p);
                result.Add(new SaltSealCell(p, mesh, centroid, Math.Abs(p.SignedArea)));
            }
            catch
            {
                // Ignore degenerate sliver loops on sloppy freehand inputs
            }
        }
        return result;
    }

    public static List<(Vector2d A, Vector2d B)> BuildRuneHexSegments(Vector2d center, double radius)
    {
        var segs = new List<(Vector2d, Vector2d)>(6);
        var pts = new Vector2d[6];
        for (int i = 0; i < 6; i++)
        {
            double a = Math.PI * 2.0 * i / 6.0;
            pts[i] = new Vector2d(center.x + Math.Cos(a) * radius, center.y + Math.Sin(a) * radius);
        }
        for (int i = 0; i < 6; i++)
            segs.Add((pts[i], pts[(i + 1) % 6]));
        return segs;
    }

    private static bool AllFinite(Polygon2d p)
    {
        for (int i = 0; i < p.VertexCount; i++)
            if (!double.IsFinite(p[i].x) || !double.IsFinite(p[i].y)) return false;
        return true;
    }
}
