using g3;

namespace LanternLane.Vigil.Core.SoftLight;

/// <summary>
/// Soft shadows of things that stand in a room, seen from above: x runs along the room, y away from the viewer. A lamp is a small disc, so the edges of the
/// shadows get wider with the distance. The geometry comes from SoftVisibility2d of geometry3Sharp.
/// </summary>
public sealed class PlanShadows
{
    public readonly record struct Corner(Vector2d At, double Light);

    private readonly SoftVisibility2d sight;
    private readonly List<Corner> corners = new();
    private readonly IReadOnlyList<AxisAlignedBox2d> things;
    private readonly AxisAlignedBox2d room;

    /// <param name="things">What stands there. The boxes must not touch each other or the walls.</param>
    public PlanShadows(AxisAlignedBox2d room, IReadOnlyList<AxisAlignedBox2d> things)
    {
        (this.room, this.things) = (room, things);
        var input = new ConstrainedMesh2Input();
        Ring(room, false);
        foreach (var t in things) Ring(t, true);
        var made = new ConstrainedDelaunayMesh2().Compute(input);
        sight = new SoftVisibility2d(made.Mesh ?? throw new ArgumentException("The things in the room touch each other or the walls."));

        void Ring(AxisAlignedBox2d b, bool hole)
        {
            int n = input.Points.Count;
            input.Points.AddRange([b.Min, new Vector2d(b.Max.x, b.Min.y), b.Max, new Vector2d(b.Min.x, b.Max.y)]);
            input.Rings.Add(new Mesh2Ring([n, n + 1, n + 2, n + 3], hole));
        }
    }

    /// <summary>What the lamp reaches, as triangles: three corners each, 1 is full light. Where triangles lie on each other their light adds up to at most 1.</summary>
    /// <returns>Empty when the lamp is inside of something.</returns>
    public IReadOnlyList<Corner> From(Vector2d lamp, double size)
    {
        corners.Clear();
        if (!room.Contains(lamp) || things.Any(t => t.Contains(lamp))) return corners;
        var seen = sight.Compute(lamp, size);
        if (!seen.Ok || seen.HardPolygon is not { } core) return corners;
        for (int i = 0; i < core.VertexCount; i++)
        {
            corners.Add(new(lamp, 1));
            corners.Add(new(core[i], 1));
            corners.Add(new(core[(i + 1) % core.VertexCount], 1));
        }
        // A soft edge is a fan around the corner of a thing. All light values meet in that corner, and SoftVisibility2d gives it a half, so a graphics card
        // would draw a step along the fan's bright side. Narrow slices, each with its own value at the corner, take that step away
        foreach (var w in seen.Penumbras)
            for (int i = 1; i + 1 < w.ClippedVertices.Length; i++)
            {
                var (a, b) = (w.ClippedVertices[i], w.ClippedVertices[i + 1]);
                double from = w.Intensities[i], to = w.Intensities[i + 1];
                int slices = Math.Max(1, (int)Math.Ceiling(Math.Abs(to - from) * 8));
                for (int k = 0; k < slices; k++)
                {
                    double p = (double)k / slices, q = (k + 1.0) / slices, l = from + (to - from) * p, m = from + (to - from) * q;
                    corners.Add(new(w.ClippedVertices[0], (l + m) / 2));
                    corners.Add(new(Vector2d.Lerp(a, b, p), l));
                    corners.Add(new(Vector2d.Lerp(a, b, q), m));
                }
            }
        return corners;
    }

    /// <summary>How much light a place gets, 0 to 1. The picture does the same on the graphics card.</summary>
    public static double At(IReadOnlyList<Corner> light, Vector2d p)
    {
        double sum = 0;
        for (int i = 0; i + 2 < light.Count; i += 3)
        {
            var (a, b, c) = (light[i], light[i + 1], light[i + 2]);
            double all = (b.At - a.At).DotPerp(c.At - a.At);
            if (Math.Abs(all) < 1e-12) continue;
            double u = (b.At - p).DotPerp(c.At - p) / all, v = (c.At - p).DotPerp(a.At - p) / all, w = 1 - u - v;
            if (u < 0 || v < 0 || w < 0) continue;
            sum += u * a.Light + v * b.Light + w * c.Light;
        }
        return Math.Min(1, sum);
    }
}
