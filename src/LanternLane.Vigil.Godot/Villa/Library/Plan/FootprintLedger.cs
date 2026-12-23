using System;
using System.Collections.Generic;
using System.Linq;
using g3;

namespace LanternLane.Vigil.Godot.Villa.Furnish;

/// <summary>
/// Records the footprint and height range of every piece the furnishing places, and how many triangles it costs.
/// It is a plain <see cref="IFurnishSink"/>, so a test can run the real plan without an engine.
/// </summary>
public sealed class FootprintLedger : IFurnishSink
{
    public sealed record Item(FurnishLayer Layer, string Tag, Vector2d[] Footprint, double Z0, double Z1, int BoundTo);

    private int bound = -1;

    public List<Item> Items { get; } = new();
    public int Triangles { get; private set; }

    public void Bind(int obstacleId) => bound = obstacleId;

    public void Prism(FurnishLayer layer, IReadOnlyList<Vector2d> ring, double z0, double z1, Tint col, string tag, bool bottom = false)
    {
        Items.Add(new Item(layer, tag, ring.ToArray(), z0, z1, bound));
        if (layer == FurnishLayer.Page) return;
        Triangles += Math.Max(0, ring.Count - 2) * (bottom ? 2 : 1) + 2 * ring.Count;
    }

    public void Beam(FurnishLayer layer, Vector3d a, Vector3d b, double half, Tint col, string tag)
    {
        var d = new Vector2d(b.x - a.x, b.y - a.y);
        Vector2d[] ring;
        if (d.Length < 1e-6)
            ring = Ring.Rect(a.x - half, a.y - half, a.x + half, a.y + half);
        else
        {
            var n = d.Normalized;
            var side = new Vector2d(-n.y, n.x) * half;
            var ext = n * half;
            var p = new Vector2d(a.x, a.y) - ext;
            var q = new Vector2d(b.x, b.y) + ext;
            ring = new[] { p - side, q - side, q + side, p + side };
        }
        Items.Add(new Item(layer, tag, ring, Math.Min(a.z, b.z) - half, Math.Max(a.z, b.z) + half, bound));
        Triangles += 8;
    }

    public void Tri(FurnishLayer layer, Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Tint ca, Tint cb, Tint cc, string tag)
    {
        var ring = new[] { new Vector2d(a.x, a.y), new Vector2d(b.x, b.y), new Vector2d(c.x, c.y) };
        Items.Add(new Item(layer, tag, ring, Math.Min(a.z, Math.Min(b.z, c.z)), Math.Max(a.z, Math.Max(b.z, c.z)), bound));
        if (layer != FurnishLayer.Page) Triangles++;
    }
}

/// <summary>
/// The rule of the furnished library, from docs/vigil/rooms-for-the-flat-camera.md: on the floor the rules let people walk on,
/// anything higher than 2 cm stands within 0.3 m of an obstacle of the rules (or of the outer wall), or outside that floor.
/// Pieces that hang free above head height (2.4 m and up) do not stand and are not tested; pillars and door frames must
/// reach 4.5 m so that the flat camera does not look at a cut-off stump.
/// </summary>
public static class LibraryRules
{
    public const double Reach = 0.3;
    public const double FlatMax = 0.02;
    public const double OverheadMin = 2.4;
    public const double FrameMin = 4.5;
    private const double Eps = 1e-9;

    public sealed record Violation(string Tag, Vector2d At, double Z0, double Z1, double Distance);

    private sealed record Anchor(int Id, bool Cuttable, Vector2d[] Ring);

    /// <summary>Every piece standing within the library, as points that are further than <see cref="Reach"/> from every anchor.</summary>
    public static IReadOnlyList<Violation> Check(FootprintLedger ledger, VillaLayoutView layout)
    {
        var found = new List<Violation>();
        foreach (var item in ledger.Items)
        {
            if (item.Z1 <= FlatMax + Eps || item.Z0 >= OverheadMin - Eps) continue;
            Violation? worst = null;
            foreach (var p in Samples(item.Footprint))
            {
                double d = layout.DistanceToNearestAnchor(p, item.BoundTo);
                if (d > Reach + 1e-7 && (worst == null || d > worst.Distance))
                    worst = new Violation(item.Tag, p, item.Z0, item.Z1, d);
            }
            if (worst != null) found.Add(worst);
        }
        return found;
    }

    /// <summary>Pillars and door frames, by tag prefix, with their top; they must reach <see cref="FrameMin"/> in the cut-away layer.</summary>
    public static IReadOnlyList<(string Tag, double Top, FurnishLayer Layer)> Frames(FootprintLedger ledger, string prefix) =>
        ledger.Items.Where(i => i.Tag.StartsWith(prefix, StringComparison.Ordinal))
            .GroupBy(i => i.Tag)
            .Select(g => (g.Key, g.Max(i => i.Z1), g.First().Layer))
            .ToList();

    private static IEnumerable<Vector2d> Samples(Vector2d[] ring)
    {
        int n = ring.Length;
        for (int i = 0; i < n; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % n];
            yield return a;
            double len = (b - a).Length;
            int steps = (int)Math.Ceiling(len / 0.05);
            for (int k = 1; k < steps; k++) yield return a + (b - a) * (k / (double)steps);
        }
        if (n < 3) yield break;
        double minX = ring.Min(p => p.x), maxX = ring.Max(p => p.x), minY = ring.Min(p => p.y), maxY = ring.Max(p => p.y);
        if (maxX - minX < 0.1 || maxY - minY < 0.1) yield break;
        for (double x = minX + 0.05; x < maxX; x += 0.1)
            for (double y = minY + 0.05; y < maxY; y += 0.1)
            {
                var q = new Vector2d(x, y);
                if (Inside(ring, q)) yield return q;
            }
    }

    internal static bool Inside(Vector2d[] ring, Vector2d p)
    {
        bool inside = false;
        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
        {
            if ((ring[i].y > p.y) != (ring[j].y > p.y) &&
                p.x < (ring[j].x - ring[i].x) * (p.y - ring[i].y) / (ring[j].y - ring[i].y) + ring[i].x)
                inside = !inside;
        }
        return inside;
    }

    internal static double DistanceToRing(Vector2d[] ring, Vector2d p)
    {
        double best = double.PositiveInfinity;
        for (int i = 0; i < ring.Length; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.Length], ab = b - a;
            double t = ab.LengthSquared < 1e-18 ? 0 : Math.Clamp((p - a).Dot(ab) / ab.LengthSquared, 0, 1);
            best = Math.Min(best, (a + ab * t - p).Length);
        }
        return best;
    }
}
