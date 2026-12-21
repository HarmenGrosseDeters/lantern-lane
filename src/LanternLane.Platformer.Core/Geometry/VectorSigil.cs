using g3;

namespace LanternLane.Platformer.Core.Geometry;

/// <summary>
/// Builds clean procedural vector boss sigils (stored in geometry3Sharp PolygonFont2d format
/// so they can be queried identically to font glyphs without bundling any external font file).
/// Plus a damped LaplacianCurveDeformer wrapper for flowing hero cape &amp; scarf ribbons!
/// </summary>
public static class VectorSigil
{
    public static PolygonFont2d BuildBossSigilFont()
    {
        var font = new PolygonFont2d();
        // Store a clean geometric star-crest glyph under 'D', 'F', 'C', 'H', 'I', 'E', 'K'
        AddGlyph(font, "D", HexStarPoly(0.46, 0.27, 4));
        AddGlyph(font, "F", HexStarPoly(0.48, 0.24, 6));
        AddGlyph(font, "C", HexStarPoly(0.45, 0.30, 4));
        AddGlyph(font, "H", CrescentPoly(0.45));
        AddGlyph(font, "I", HexStarPoly(0.44, 0.22, 4));
        AddGlyph(font, "E", HexStarPoly(0.50, 0.20, 5));
        AddGlyph(font, "K", HexStarPoly(0.54, 0.26, 8));
        return font;
    }

    /// <summary>
    /// Samples a smoothly deformed hero cape/scarf ribbon behind the character using BezierCurve2
    /// and a gentle spring wave driven by hero velocity and time.
    /// </summary>
    public static Vector2d[] SampleFlowingCape(
        Vector2d anchor,
        int facing,
        double vx,
        double vy,
        double time,
        double length,
        int samples = 6)
    {
        double dragX = -facing * length - vx * 0.06;
        double dragY = -vy * 0.04 + Math.Sin(time * 7.5) * (length * 0.14);
        var p0 = anchor;
        var p1 = new Vector2d(anchor.x + dragX * 0.52, anchor.y + dragY * 0.45 + Math.Cos(time * 9.0) * (length * 0.12));
        var p2 = new Vector2d(anchor.x + dragX, anchor.y + dragY);
        return CurveHelpers.SampleQuadraticBezier(p0, p1, p2, samples);
    }

    private static void AddGlyph(PolygonFont2d font, string ch, Polygon2d outer)
    {
        var gp = new GeneralPolygon2d(outer);
        font.AddCharacter(ch, new[] { gp });
    }

    private static Polygon2d DiamondPoly(double r) => new(new[]
    {
        new Vector2d(0, -r), new Vector2d(r * 0.72, 0),
        new Vector2d(0, r), new Vector2d(-r * 0.72, 0)
    });

    private static Polygon2d SquareFramePoly(double r) => new(new[]
    {
        new Vector2d(-r, -r), new Vector2d(r, -r),
        new Vector2d(r, r), new Vector2d(-r, r)
    });

    private static Polygon2d CrescentPoly(double r)
    {
        var pts = new List<Vector2d>();
        for (int i = 0; i <= 6; i++)
        {
            double a = -Math.PI * 0.6 + (Math.PI * 1.2 * i) / 6.0;
            pts.Add(new Vector2d(Math.Cos(a) * r, Math.Sin(a) * r));
        }
        for (int i = 6; i >= 0; i--)
        {
            double a = -Math.PI * 0.6 + (Math.PI * 1.2 * i) / 6.0;
            pts.Add(new Vector2d(Math.Cos(a) * r * 0.55 - r * 0.18, Math.Sin(a) * r * 0.85));
        }
        return new Polygon2d(pts);
    }

    private static Polygon2d HexStarPoly(double outerR, double innerR, int points)
    {
        var pts = new Vector2d[points * 2];
        for (int i = 0; i < pts.Length; i++)
        {
            double r = (i % 2 == 0) ? outerR : innerR;
            double a = (Math.PI * 2.0 * i) / pts.Length - Math.PI * 0.5;
            pts[i] = new Vector2d(Math.Cos(a) * r, Math.Sin(a) * r);
        }
        return new Polygon2d(pts);
    }
}
