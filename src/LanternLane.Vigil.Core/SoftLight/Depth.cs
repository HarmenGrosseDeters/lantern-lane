using g3;

namespace LanternLane.Vigil.Core.SoftLight;

/// <summary>
/// How a painted room gets depth. Every place of the painting has a share: 1 is the plane of the figures, less is further back. A share says both how
/// much a place moves when the camera does, and how far it really is behind the figures. From the middle of the room the painting looks as it was painted.
/// </summary>
public static class Depth
{
    /// <summary>How far the eye is from the plane of the figures, in metres. Small numbers make the room deep.</summary>
    public const double Eye = 6.0;

    /// <summary>The share of a place on a painted floor: it follows from how high it lies between the front edge and the horizon.</summary>
    /// <param name="much">1: as in a true room, 0: flat.</param>
    public static double OnFloor(double y, double front, double horizon, double much) =>
        1 - (1 - Math.Clamp((y - horizon) / (front - horizon), 0.2, 1)) * much;

    /// <summary>Metres behind the figures.</summary>
    public static double Behind(double share) => Eye * (1 / share - 1);

    /// <summary>Where a painted place really is in the length of the room.</summary>
    public static double Along(double painted, double middle, double share) => middle + (painted - middle) / share;

    /// <summary>The height of a line through some points at x.</summary>
    public static double Line(IReadOnlyList<Vector2d> line, double x)
    {
        if (x <= line[0].x) return line[0].y;
        for (int i = 1; i < line.Count; i++)
            if (x <= line[i].x) return line[i - 1].y + (line[i].y - line[i - 1].y) * (x - line[i - 1].x) / Math.Max(1e-9, line[i].x - line[i - 1].x);
        return line[^1].y;
    }
}
