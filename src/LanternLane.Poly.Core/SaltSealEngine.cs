using g3;

namespace LanternLane.Poly.Core;

/// <summary>
/// Section 5: Salt/Light Seal loop extraction using geometry3Sharp's Arrangement2d + GraphCells2d.
/// Turns player-drawn or cast salt segments into enclosed polygonal seal meshes rendered in WebGL2.
/// </summary>
public static class SaltSealEngine
{
    public static List<PolyMesh2d> BuildSealMeshes(
        IReadOnlyList<(Vector2d A, Vector2d B)> segments,
        AxisAlignedBox2d boundsHint,
        double minArea,
        double snapTol,
        int idSeed = 900)
    {
        var arr = new Arrangement2d(boundsHint) { VertexSnapTol = snapTol };
        for (int i = 0; i < segments.Count; i++)
        {
            var (a, b) = segments[i];
            if (!double.IsFinite(a.x) || !double.IsFinite(a.y) || !double.IsFinite(b.x) || !double.IsFinite(b.y)) continue;
            if ((b - a).Length <= snapTol) continue;
            arr.Insert(a, b, gid: i);
        }

        var cells = new GraphCells2d(arr.Graph);
        cells.FindCells();
        var polys = cells.CellsToPolygons(p =>
            p.VertexCount >= 3 &&
            AllFinite(p) &&
            Math.Abs(p.SignedArea) >= minArea);

        var meshes = new List<PolyMesh2d>(polys.Count);
        for (int i = 0; i < polys.Count; i++)
        {
            var p = polys[i];
            if (p.SignedArea < 0) p.Reverse();
            try
            {
                var mesh = CutAndUvEngine.TriangulateGeneralPolygon(
                    idSeed + i, PolyMaterial.SolidGold, new GeneralPolygon2d(p),
                    worldSpaceUv: true, tileSize: 1.0, destructible: false, hasRimGlow: true,
                    prevMesh: null, cutterEdges: null, prevCutEdges: null);
                meshes.Add(mesh);
            }
            catch
            {
                // Arrangement2d float output can occasionally emit sliver cells on sloppy inputs; skip safely
            }
        }
        return meshes;
    }

    public static List<(Vector2d A, Vector2d B)> MakeHexLoop(Vector2d center, double radius, double jitter = 0.0, int seed = 1)
    {
        var rng = new Random(seed);
        var pts = new Vector2d[6];
        for (int i = 0; i < 6; i++)
        {
            double a = (Math.PI * 2.0 * i) / 6.0;
            double jr = radius + (jitter > 0 ? (rng.NextDouble() * 2.0 - 1.0) * jitter : 0.0);
            pts[i] = new Vector2d(center.x + Math.Cos(a) * jr, center.y + Math.Sin(a) * jr);
        }
        var segs = new List<(Vector2d, Vector2d)>(6);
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
