using System.Globalization;
using System.Text.RegularExpressions;
using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Geometry;

/// <summary>
/// Zero-dependency SVG polygon/path contour loader supporting &lt;polygon points="..."&gt;
/// and &lt;path d="M/L/H/V/Z/m/l/h/v/z ..."&gt; commands, automatically simplified via
/// <see cref="Clipper2Polygons.Simplify"/> and triangulated via <see cref="QualityMesh2"/>.
/// Allows editing character or prop silhouettes in Inkscape without sprite sheets!
/// </summary>
public static partial class SvgPolygonLoader
{
    [GeneratedRegex(@"points\s*=\s*""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex PointsAttrRegex();

    [GeneratedRegex(@"d\s*=\s*""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex PathAttrRegex();

    [GeneratedRegex(@"[MLHVZmlhvz]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")]
    private static partial Regex TokenRegex();

    public static List<Polygon2d> ParseSvgMarkup(string svgXml, double scale = 1.0, bool flipY = true)
    {
        var result = new List<Polygon2d>();
        if (string.IsNullOrWhiteSpace(svgXml)) return result;

        foreach (Match m in PointsAttrRegex().Matches(svgXml))
        {
            var ring = ParsePointsList(m.Groups[1].Value, scale, flipY);
            if (ring != null) result.Add(ring);
        }

        foreach (Match m in PathAttrRegex().Matches(svgXml))
        {
            result.AddRange(ParsePathData(m.Groups[1].Value, scale, flipY));
        }

        return result;
    }

    public static Polygon2d? ParsePointsList(string pointsAttr, double scale = 1.0, bool flipY = true)
    {
        var nums = new List<double>();
        foreach (Match t in TokenRegex().Matches(pointsAttr))
        {
            if (double.TryParse(t.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                nums.Add(v);
        }
        if (nums.Count < 6) return null;

        var pts = new List<Vector2d>(nums.Count / 2);
        for (int i = 0; i + 1 < nums.Count; i += 2)
        {
            double x = nums[i] * scale;
            double y = (flipY ? -nums[i + 1] : nums[i + 1]) * scale;
            pts.Add(new Vector2d(x, y));
        }
        return BuildCleanRing(pts);
    }

    public static List<Polygon2d> ParsePathData(string dAttr, double scale = 1.0, bool flipY = true)
    {
        var rings = new List<Polygon2d>();
        var tokens = TokenRegex().Matches(dAttr).Select(m => m.Value).ToList();
        var curPts = new List<Vector2d>();
        var cur = Vector2d.Zero;
        var subStart = Vector2d.Zero;
        char cmd = '\0';
        int i = 0;

        bool NextDouble(out double val)
        {
            val = 0.0;
            if (i >= tokens.Count) return false;
            if (double.TryParse(tokens[i], NumberStyles.Float, CultureInfo.InvariantCulture, out val))
            {
                i++;
                return true;
            }
            return false;
        }

        void FlushRing()
        {
            var r = BuildCleanRing(curPts);
            if (r != null) rings.Add(r);
            curPts.Clear();
        }

        while (i < tokens.Count)
        {
            string tok = tokens[i];
            if (tok.Length == 1 && char.IsLetter(tok[0]))
            {
                cmd = tok[0];
                i++;
                if (cmd is 'Z' or 'z')
                {
                    cur = subStart;
                    FlushRing();
                    continue;
                }
            }

            switch (cmd)
            {
                case 'M':
                case 'm':
                    if (curPts.Count >= 3) FlushRing();
                    if (!NextDouble(out double mx) || !NextDouble(out double my)) { i++; break; }
                    cur = cmd == 'M' ? new Vector2d(mx, my) : cur + new Vector2d(mx, my);
                    subStart = cur;
                    curPts.Add(ScalePt(cur, scale, flipY));
                    cmd = cmd == 'M' ? 'L' : 'l'; // subsequent coordinate pairs are implicit L/l per SVG spec
                    break;

                case 'L':
                case 'l':
                    if (!NextDouble(out double lx) || !NextDouble(out double ly)) { i++; break; }
                    cur = cmd == 'L' ? new Vector2d(lx, ly) : cur + new Vector2d(lx, ly);
                    curPts.Add(ScalePt(cur, scale, flipY));
                    break;

                case 'H':
                case 'h':
                    if (!NextDouble(out double hx)) { i++; break; }
                    cur = cmd == 'H' ? new Vector2d(hx, cur.y) : new Vector2d(cur.x + hx, cur.y);
                    curPts.Add(ScalePt(cur, scale, flipY));
                    break;

                case 'V':
                case 'v':
                    if (!NextDouble(out double vy)) { i++; break; }
                    cur = cmd == 'V' ? new Vector2d(cur.x, vy) : new Vector2d(cur.x, cur.y + vy);
                    curPts.Add(ScalePt(cur, scale, flipY));
                    break;

                default:
                    i++;
                    break;
            }
        }

        if (curPts.Count >= 3) FlushRing();
        return rings;
    }

    public static PolygonMesh2d BuildMeshFromSvg(
        string svgXml,
        double scale = 1.0,
        double simplifyTolerance = 0.01,
        double minAngle = 22.0,
        double? maxArea = null,
        bool centerAtOrigin = true)
    {
        var rings = ParseSvgMarkup(svgXml, scale, flipY: true);
        if (rings.Count == 0)
            throw new InvalidOperationException("No valid polygon/path rings found in SVG markup.");

        var outer = rings[0];
        if (centerAtOrigin)
        {
            var c = VigilLevelGeometry.ComputeCentroid(outer);
            var centered = new Vector2d[outer.VertexCount];
            for (int i = 0; i < centered.Length; i++) centered[i] = outer[i] - c;
            outer = new Polygon2d(centered);
            if (outer.SignedArea < 0.0) outer.Reverse();
        }

        var gp = new GeneralPolygon2d(outer);
        return PolygonMeshBuilder.BuildQualityMesh(gp, minAngle, maxArea, simplifyTolerance);
    }

    private static Vector2d ScalePt(Vector2d p, double scale, bool flipY) =>
        new(p.x * scale, (flipY ? -p.y : p.y) * scale);

    private static Polygon2d? BuildCleanRing(List<Vector2d> pts)
    {
        if (pts.Count < 3) return null;
        var dedup = new List<Vector2d>(pts.Count);
        for (int i = 0; i < pts.Count; i++)
        {
            if (dedup.Count == 0 || (pts[i] - dedup[^1]).LengthSquared > 1e-10)
                dedup.Add(pts[i]);
        }
        if (dedup.Count >= 2 && (dedup[0] - dedup[^1]).LengthSquared <= 1e-10)
            dedup.RemoveAt(dedup.Count - 1);
        if (dedup.Count < 3) return null;

        var ring = new Polygon2d(dedup);
        if (Math.Abs(ring.SignedArea) < 1e-9) return null;
        if (ring.SignedArea < 0.0) ring.Reverse();
        return ring;
    }
}
