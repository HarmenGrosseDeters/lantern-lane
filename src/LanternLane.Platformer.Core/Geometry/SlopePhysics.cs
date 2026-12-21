using g3;

namespace LanternLane.Platformer.Core.Geometry;

public sealed record SlopeRampDef(int Id, Vector2d A, Vector2d B, double HalfThickness = 0.22)
{
    public Segment2d Segment => new(A, B);

    public double MinX => Math.Min(A.x, B.x);
    public double MaxX => Math.Max(A.x, B.x);
}

/// <summary>
/// Sloped-platform collision queries powered by geometry3Sharp's Segment2d and DistLine2Segment2.
/// Keeps heroes moving smoothly up and down angled courtyard ramps without stair-stepping.
/// </summary>
public static class SlopePhysics
{
    /// <summary>
    /// Samples the surface Y height directly beneath <paramref name="worldX"/> if it lies within the ramp span.
    /// </summary>
    public static bool TryGetSurfaceY(SlopeRampDef ramp, double worldX, out double surfaceY, out Vector2d normal)
    {
        double minX = ramp.MinX;
        double maxX = ramp.MaxX;
        if (worldX < minX || worldX > maxX || Math.Abs(ramp.B.x - ramp.A.x) < 1e-9)
        {
            surfaceY = 0.0;
            normal = Vector2d.AxisY;
            return false;
        }

        // Exact vertical probe line vs ramp segment via geometry3Sharp DistLine2Segment2!
        var verticalLine = new Line2d(new Vector2d(worldX, 0.0), Vector2d.AxisY);
        var dist = new DistLine2Segment2(verticalLine, ramp.Segment);
        dist.Get();
        surfaceY = dist.SegmentClosest.y;

        Vector2d dir = (ramp.B - ramp.A).Normalized;
        normal = new Vector2d(-dir.y, dir.x);
        if (normal.y < 0.0) normal = -normal;
        return true;
    }

    public static bool TryResolveFootOnRamp(
        SlopeRampDef ramp,
        double heroX,
        double prevBottomY,
        double nextBottomY,
        double snapTol,
        out double landingY)
    {
        if (!TryGetSurfaceY(ramp, heroX, out double sy, out _))
        {
            landingY = 0.0;
            return false;
        }

        // Snap only when crossing downward through or resting within snapTol of the ramp surface.
        if (prevBottomY >= sy - snapTol && nextBottomY <= sy + snapTol * 0.35)
        {
            landingY = sy;
            return true;
        }

        landingY = 0.0;
        return false;
    }
}
