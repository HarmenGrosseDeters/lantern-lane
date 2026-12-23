using System;
using System.Collections.Generic;
using System.Linq;
using g3;

namespace LanternLane.Vigil.Godot.Villa.Furnish;

/// <summary>A colour without an engine type, so the plan can be built and tested without Godot.</summary>
public readonly record struct Tint(float R, float G, float B, float A = 1f)
{
    public Tint Scaled(float k) => new(R * k, G * k, B * k, A);

    public static Tint Mix(Tint a, Tint b, float t) =>
        new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);
}

/// <summary>Which mesh and material a piece of the furnishing goes to (one draw call each).</summary>
public enum FurnishLayer
{
    /// <summary>Flat things on the slabs (at most 2 cm), lit like the floor.</summary>
    Floor,
    /// <summary>Everything that stands: stone, wood, books, cloth. Cut-away stone material.</summary>
    Solid,
    /// <summary>Self-shining colour (lamp glass, window panes in the moon).</summary>
    Glow,
    /// <summary>Additive light patches.</summary>
    Shine,
    /// <summary>Translucent glass.</summary>
    Glass,
    /// <summary>Curtains: the Godot side sways them.</summary>
    Curtain,
    /// <summary>Flames of the fireplace: the Godot side flickers them.</summary>
    Flame,
    /// <summary>The pendulum of the grandfather clock: built around its pivot, the Godot side swings it.</summary>
    Pendulum,
    /// <summary>Loose pages at rest: recorded for the rules check but drawn by the Godot side, which lifts them.</summary>
    Page
}

/// <summary>
/// Where the furnishing puts its pieces. The same plan feeds the Godot meshes and the footprint ledger that tests the rule
/// "everything higher than 2 cm stands within 0.3 m of an obstacle, or outside the fighting floor".
/// Points are in game space: x east, y north, z up.
/// </summary>
public interface IFurnishSink
{
    /// <summary>The origin that <paramref name="layer"/> is built around (pendulum pivot, flame base), for layers that move as a whole.</summary>
    void Pivot(FurnishLayer layer, Vector3d origin) { }

    /// <summary>Everything that follows vanishes together with obstacle <paramref name="obstacleId"/> (a pillar that is cut); -1 ends it.</summary>
    void Bind(int obstacleId) { }

    /// <summary>A convex ring (counter-clockwise) extruded from <paramref name="z0"/> to <paramref name="z1"/>.</summary>
    void Prism(FurnishLayer layer, IReadOnlyList<Vector2d> ring, double z0, double z1, Tint col, string tag, bool bottom = false);

    /// <summary>A square-sectioned bar from <paramref name="a"/> to <paramref name="b"/>.</summary>
    void Beam(FurnishLayer layer, Vector3d a, Vector3d b, double half, Tint col, string tag);

    /// <summary>One flat facet, the side of <paramref name="outward"/> is the front.</summary>
    void Tri(FurnishLayer layer, Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Tint ca, Tint cb, Tint cc, string tag);

    void Box(FurnishLayer layer, double x0, double y0, double x1, double y1, double z0, double z1, Tint col, string tag, bool bottom = false) =>
        Prism(layer, Ring.Rect(x0, y0, x1, y1), z0, z1, col, tag, bottom);

    void Tri(FurnishLayer layer, Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Tint col, string tag) =>
        Tri(layer, a, b, c, outward, col, col, col, tag);

    /// <summary>A flat four-cornered facet (corners in order around it); the side of <paramref name="outward"/> is the front.</summary>
    void Quad(FurnishLayer layer, Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d outward, Tint col, string tag)
    {
        Tri(layer, a, b, c, outward, col, tag);
        Tri(layer, a, c, d, outward, col, tag);
    }
}

public static class Ring
{
    public static Vector2d[] Rect(double x0, double y0, double x1, double y1) =>
        new[] { new Vector2d(Math.Min(x0, x1), Math.Min(y0, y1)), new Vector2d(Math.Max(x0, x1), Math.Min(y0, y1)),
                new Vector2d(Math.Max(x0, x1), Math.Max(y0, y1)), new Vector2d(Math.Min(x0, x1), Math.Max(y0, y1)) };

    public static Vector2d[] Disc(double cx, double cy, double r, int n, double turn = 0)
    {
        var pts = new Vector2d[n];
        for (int i = 0; i < n; i++)
        {
            double a = turn + Math.PI * 2 * i / n;
            pts[i] = new Vector2d(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r);
        }
        return pts;
    }

    /// <summary>The same shape as <paramref name="ring"/>, scaled about <paramref name="c"/>.</summary>
    public static Vector2d[] Scale(IReadOnlyList<Vector2d> ring, Vector2d c, double k)
    {
        var pts = new Vector2d[ring.Count];
        for (int i = 0; i < pts.Length; i++) pts[i] = c + (ring[i] - c) * k;
        return pts;
    }

    /// <summary>A rectangle of size <paramref name="w"/> x <paramref name="d"/> turned by <paramref name="yaw"/> about its centre.</summary>
    public static Vector2d[] Turned(double cx, double cy, double w, double d, double yaw)
    {
        double c = Math.Cos(yaw), s = Math.Sin(yaw);
        Vector2d P(double u, double v) => new(cx + u * c - v * s, cy + u * s + v * c);
        return new[] { P(-w / 2, -d / 2), P(w / 2, -d / 2), P(w / 2, d / 2), P(-w / 2, d / 2) };
    }

    public static double Area(IReadOnlyList<Vector2d> ring)
    {
        double a = 0;
        for (int i = 0; i < ring.Count; i++)
        {
            var p = ring[i];
            var q = ring[(i + 1) % ring.Count];
            a += p.x * q.y - q.x * p.y;
        }
        return a / 2;
    }
}

/// <summary>Things the Godot side needs to animate or light that are not plain geometry.</summary>
public sealed class FurnishFeatures
{
    public sealed record Lamp(int LightId, Vector3d At, double Range, double Energy, string Name);
    public sealed record Page(Vector2d At, double Yaw, double Width, double Length, Tint Col);

    public List<Lamp> Lamps { get; } = new();
    public List<Page> Pages { get; } = new();
    public Vector3d PendulumPivot { get; set; }
    public double PendulumLength { get; set; }
    public Vector3d FirePivot { get; set; }
    public Vector3d FireLight { get; set; }
    public Vector3d MoonSource { get; set; }
    public List<(double X0, double X1, double Y0, double Y1, double Z0, double Z1)> DustVolumes { get; } = new();
}
