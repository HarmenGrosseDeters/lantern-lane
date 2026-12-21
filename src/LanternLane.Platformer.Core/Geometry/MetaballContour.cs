using g3;

namespace LanternLane.Platformer.Core.Geometry;

public sealed record MetaballSpec(double X, double Y, double Radius);

/// <summary>
/// Extracts smooth living 2D iso-contours from metaballs using geometry3Sharp's MarchingQuads.
/// Drives Hushmire's shadow-mist clouds, Inkwell's living ink puddles, and ectoplasm oozing blobs.
/// </summary>
public static class MetaballContour
{
    private sealed class MetaballField2d : ImplicitField2d
    {
        private readonly IReadOnlyList<MetaballSpec> balls;
        private readonly AxisAlignedBox2f bounds;

        public MetaballField2d(IReadOnlyList<MetaballSpec> balls, AxisAlignedBox2f bounds)
        {
            this.balls = balls;
            this.bounds = bounds;
        }

        public AxisAlignedBox2f Bounds => bounds;

        public float Value(float fX, float fY)
        {
            float sum = 0.0f;
            for (int i = 0; i < balls.Count; i++)
            {
                float dx = fX - (float)balls[i].X;
                float dy = fY - (float)balls[i].Y;
                float r2 = (float)(balls[i].Radius * balls[i].Radius);
                float d2 = dx * dx + dy * dy + 0.002f;
                sum += r2 / d2;
            }
            return sum;
        }

        public void Gradient(float fX, float fY, ref float fGX, ref float fGY)
        {
            float gx = 0.0f, gy = 0.0f;
            for (int i = 0; i < balls.Count; i++)
            {
                float dx = fX - (float)balls[i].X;
                float dy = fY - (float)balls[i].Y;
                float r2 = (float)(balls[i].Radius * balls[i].Radius);
                float d2 = dx * dx + dy * dy + 0.002f;
                float factor = -2.0f * r2 / (d2 * d2);
                gx += factor * dx;
                gy += factor * dy;
            }
            fGX = gx;
            fGY = gy;
        }
    }

    /// <summary>
    /// Runs MarchingQuads over the metaball cluster and returns world-space contour line segments.
    /// </summary>
    public static List<(Vector2d A, Vector2d B)> ExtractContourSegments(
        IReadOnlyList<MetaballSpec> balls,
        int subdivisions = 20,
        float isoValue = 1.0f)
    {
        var result = new List<(Vector2d, Vector2d)>();
        if (balls.Count == 0) return result;

        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        for (int i = 0; i < balls.Count; i++)
        {
            double pad = balls[i].Radius * 1.65;
            minX = Math.Min(minX, balls[i].X - pad);
            minY = Math.Min(minY, balls[i].Y - pad);
            maxX = Math.Max(maxX, balls[i].X + pad);
            maxY = Math.Max(maxY, balls[i].Y + pad);
        }

        var bounds = new AxisAlignedBox2f((float)minX, (float)minY, (float)maxX, (float)maxY);
        var field = new MetaballField2d(balls, bounds);
        var mq = new MarchingQuads(Math.Clamp(subdivisions, 8, 40), bounds, isoValue);
        for (int i = 0; i < balls.Count; i++)
            mq.AddSeedPoint((float)balls[i].X, (float)balls[i].Y);

        mq.Polygonize(field);
        DPolyLine2f stroke = mq.Stroke;
        for (int i = 0; i < stroke.Edges.Count; i++)
        {
            var e = stroke.Edges[i];
            if (e.v1 < 0 || e.v1 >= stroke.Vertices.Count || e.v2 < 0 || e.v2 >= stroke.Vertices.Count)
                continue;
            var a = stroke.Vertices[e.v1];
            var b = stroke.Vertices[e.v2];
            if (float.IsFinite(a.x) && float.IsFinite(a.y) && float.IsFinite(b.x) && float.IsFinite(b.y))
                result.Add((new Vector2d(a.x, a.y), new Vector2d(b.x, b.y)));
        }
        return result;
    }
}
