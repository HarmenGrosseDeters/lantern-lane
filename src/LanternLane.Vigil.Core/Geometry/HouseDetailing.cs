using g3;

namespace LanternLane.Vigil.Core.Geometry;

/// <summary>Who lives there; it decides what stands around the house and how well it is kept.</summary>
public enum HouseTrade { Farmer, Baker, Herbalist, Innkeeper, Widow }

/// <summary>A richly built house. The same plan, trade and seed always give the same house.</summary>
public sealed record HouseDetail(int Seed, HouseTrade Trade = HouseTrade.Farmer);

/// <summary>
/// The detail of a house, all as facets. The rules are not touched: whatever stands out from a wall below 2.2 m keeps within
/// <see cref="Reach"/> of the floor plan.
/// </summary>
public static partial class HouseBuilder
{
    /// <summary>How far anything may stand out from a wall up to <see cref="HeadHeight"/>.</summary>
    public const double Reach = 0.3, HeadHeight = 2.2;

    private const double BaseTop = 0.66, Storey = 2.38, Proud = 0.012;

    private static readonly Vector3f Leaf = new(0.30f, 0.54f, 0.24f), LeafDry = new(0.36f, 0.34f, 0.14f), Bark = new(0.30f, 0.19f, 0.11f),
        LogEnd = new(0.66f, 0.48f, 0.28f), Iron = new(0.13f, 0.13f, 0.15f), DarkPane = new(0.17f, 0.23f, 0.36f), Moss = new(0.50f, 0.50f, 0.30f),
        Bloom = new(0.72f, 0.16f, 0.18f), Oak = new(0.50f, 0.32f, 0.17f), Green = new(0.20f, 0.33f, 0.28f), Red = new(0.46f, 0.17f, 0.13f),
        Blue = new(0.20f, 0.27f, 0.42f), Brass = new(0.80f, 0.62f, 0.25f), Lime = new(0.78f, 0.72f, 0.60f), Brick = new(0.55f, 0.28f, 0.20f);

    /// <summary>One wall seen from outside: u runs along it, z up, out_ away from the house.</summary>
    private readonly record struct Face(Vector2d A, Vector2d Along, Vector2d Out, double Length)
    {
        public Vector3d P(double u, double z, double out_) => At(A + Along * u + Out * out_, z);
        public Vector3d N => new(Out.x, Out.y, 0);
        public Vector3d U => new(Along.x, Along.y, 0);
    }

    private static readonly Vector3d Up = new(0, 0, 1);

    private static void Add(BuiltBlock h, Vector3d a, Vector3d b, Vector3d c, Vector3d outward, HousePart part, float shade = 1, Vector3f? tint = null) =>
        h.Facets.Add(new HouseFacet(a, b, c, outward, part, shade) { Tint = tint });

    private static void Flat(BuiltBlock h, Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d outward, HousePart part, float shade = 1, Vector3f? tint = null)
    {
        Add(h, a, b, c, outward, part, shade, tint);
        Add(h, a, c, d, outward, part, shade, tint);
    }

    /// <summary>A board or stone standing on a wall, from u0 to u1 and z0 to z1, out to <paramref name="depth"/>; its front edges are chamfered.</summary>
    private static void Slab(BuiltBlock h, Face f, double u0, double u1, double z0, double z1, double depth, HousePart part, float shade = 1, Vector3f? tint = null,
        double chamfer = 0.025, double from = 0)
    {
        double c = Math.Min(chamfer, Math.Min(u1 - u0, z1 - z0) / 3);
        var back = new[] { f.P(u0, z0, from), f.P(u1, z0, from), f.P(u1, z1, from), f.P(u0, z1, from) };
        var front = new[] { f.P(u0 + c, z0 + c, depth), f.P(u1 - c, z0 + c, depth), f.P(u1 - c, z1 - c, depth), f.P(u0 + c, z1 - c, depth) };
        Flat(h, front[0], front[1], front[2], front[3], f.N, part, shade, tint);
        var outs = new[] { -Up, f.U, Up, -f.U };
        // the lower chamfer is never seen from above
        for (int i = 1; i < 4; i++) Flat(h, back[i], back[(i + 1) % 4], front[(i + 1) % 4], front[i], outs[i] + f.N * 0.5, part, shade, tint);
    }

    /// <summary>A square rod from p to q, without its ends and its underside, which the camera never sees.</summary>
    private static void Bar(BuiltBlock h, Vector3d p, Vector3d q, double wide, HousePart part, float shade = 1, Vector3f? tint = null,
        Vector3d? upright = null)
    {
        var d = q - p;
        if (d.Length < 1e-6) return;
        d.Normalize();
        var side = Math.Abs(d.z) > 0.99 ? upright ?? new Vector3d(1, 0, 0) : d.Cross(Up).Normalized;
        var up = side.Cross(d).Normalized;
        Vector3d s = side * (wide / 2), u = up * (wide / 2);
        var corners = new[] { -s - u, s - u, s + u, -s + u };
        var outs = new[] { -up, side, up, -side };
        for (int i = 0; i < 4; i++)
            if (outs[i].z > -0.6) Flat(h, p + corners[i], p + corners[(i + 1) % 4], q + corners[(i + 1) % 4], q + corners[i], outs[i], part, shade, tint);
    }

    /// <summary>A round thing standing or lying from p to q with flat ends: a log, a barrel, a pot.</summary>
    private static void Drum(BuiltBlock h, Vector3d p, Vector3d q, double r0, double r1, int sides, HousePart part, float shade, Vector3f side, Vector3f end)
    {
        var d = (q - p).Normalized;
        var s = (Math.Abs(d.z) > 0.9 ? new Vector3d(1, 0, 0) : d.Cross(Up)).Normalized;
        var t = d.Cross(s).Normalized;
        Vector3d Ring(Vector3d c, double r, int i) => c + (s * Math.Cos(i * 2 * Math.PI / sides) + t * Math.Sin(i * 2 * Math.PI / sides)) * r;
        for (int i = 0; i < sides; i++)
        {
            var out_ = Ring(p, 1, i) + Ring(p, 1, i + 1) - p * 2;
            Flat(h, Ring(p, r0, i), Ring(p, r0, i + 1), Ring(q, r1, i + 1), Ring(q, r1, i), out_, part, shade, side);
            Add(h, q, Ring(q, r1, i), Ring(q, r1, i + 1), d, part, shade, end);
        }
    }

    private static void AddDetailedWalls(BuiltBlock h, HouseBlock b, HouseDetail detail)
    {
        var random = new Random(unchecked(detail.Seed * 397 + (int)detail.Trade));
        double Between(double a, double c) => a + (c - a) * random.NextDouble();
        double top = b.WallHeight, visible = top - b.Overhang * b.Slope;
        double plate = Math.Max(1.9, Math.Min(top, visible) - 0.1);
        var rings = b.Holes.Prepend(b.Outline).ToArray();
        // a long wall gets longer stones and fewer leaves, so that the triangles of a house stay bounded
        double coarse = Math.Max(1, rings.Sum(r => r.Select((p, i) => p.Distance(r[(i + 1) % r.Length])).Sum()) / 30);
        var blank = new List<(Face F, double U0, double U1)>();
        var frame = detail.Trade == HouseTrade.Innkeeper ? Red : detail.Trade == HouseTrade.Widow ? new Vector3f(0.20f, 0.17f, 0.15f) : Bark;
        var shutter = detail.Trade switch { HouseTrade.Baker => Red, HouseTrade.Herbalist => Green, HouseTrade.Innkeeper => Green, HouseTrade.Widow => Iron, _ => Blue };

        for (int r = 0; r < rings.Length; r++)
        {
            var ring = rings[r];
            // a finger's breadth outside the plan: the shadow bodies of the rules stand exactly on it, and a wall in the same place flickers in stripes
            for (int i = 0; i < ring.Length; i++)
            {
                Vector2d a0 = ring[i], a1 = ring[(i + 1) % ring.Length];
                var t = (a1 - a0).Normalized;
                var o = new Vector2d(t.y, -t.x) * Proud;
                Quad(h, At(a0 + o - t * Proud, 0), At(a1 + o + t * Proud, 0), At(a1 + o + t * Proud, top), At(a0 + o - t * Proud, top), new Vector3d(o.x, o.y, 0), HousePart.Wall);
            }
            for (int i = 0; i < ring.Length; i++)
            {
                Vector2d a = ring[i], c = ring[(i + 1) % ring.Length];
                var d = c - a;
                double len = d.Length;
                d /= len;
                var f = new Face(a, d, new Vector2d(d.y, -d.x), len);
                bool door = r == 0 && i == b.Door;
                int bays = Math.Max(1, (int)Math.Floor(len / 1.5));
                if (door) bays |= 1;
                double bay = len / bays;

                // the stone base: courses of uneven blocks on dark mortar, left open at the door
                foreach (var (m0, m1) in door ? new[] { (0.0, len / 2 - 0.62), (len / 2 + 0.62, len) } : new[] { (0.0, len) })
                    if (m1 - m0 > 0.05) Flat(h, f.P(m0, 0, 0.02), f.P(m1, 0, 0.02), f.P(m1, BaseTop - 0.01, 0.02), f.P(m0, BaseTop - 0.01, 0.02), f.N, HousePart.Stone, 0.5f);
                for (int course = 0; course < 2; course++)
                {
                    double z0 = course * BaseTop / 2, z1 = z0 + BaseTop / 2 - 0.03;
                    for (double u = course * 0.3; u < len - 0.12;)
                    {
                        double w = Math.Min(Between(0.5, 1.0) * coarse, len - u);
                        bool gap = door && u + w > len / 2 - 0.62 && u < len / 2 + 0.62;
                        if (!gap) Slab(h, f, u + 0.012, u + w - 0.012, z0, z1, Between(0.06, 0.13) - course * 0.015, HousePart.Stone, (float)Between(0.75, 1.2), chamfer: 0.04);
                        u += w;
                    }
                }

                // the timber frame: a sill over the stones, a plate under the eaves, posts between the bays
                void Timber(double u0, double z0, double u1, double z1, double wide, double out_) =>
                    Bar(h, f.P(u0, z0, out_), f.P(u1, z1, out_), wide, HousePart.Timber, (float)Between(0.85, 1.15), frame, f.U);
                Timber(0, BaseTop + 0.04, len, BaseTop + 0.04, 0.13, 0.05);
                Timber(0, plate, len, plate, 0.13, 0.05);
                bool balcony = false;
                // a wall shorter than a post is wide gets its posts in the middle
                double edge = Math.Min(0.07, len / 2);
                for (int k = 0; k <= bays; k++)
                    Timber(Math.Clamp(k * bay, edge, len - edge), BaseTop, Math.Clamp(k * bay + Between(-0.02, 0.02), edge, len - edge), plate, k == 0 || k == bays ? 0.17 : 0.11, 0.05);

                for (int k = 0; k < bays; k++)
                {
                    double u0 = k * bay, u1 = u0 + bay, mid = (u0 + u1) / 2;
                    bool upper = plate >= 3.0 && b.Windows && bay >= 1.1;
                    if (upper)
                    {
                        // the upper floor: a jetty rail with beam ends, and windows of their own, or now and then a balcony
                        Timber(u0, Storey, u1, Storey, 0.14, 0.07);
                        for (double u = u0 + 0.2; u < u1; u += 0.33) Slab(h, f, u, u + 0.09, Storey - 0.17, Storey - 0.07, 0.17, HousePart.Timber, (float)Between(0.8, 1.2), frame);
                        if (door && k == bays / 2 || !balcony && bay >= 1.4 && random.NextDouble() < 0.3)
                        {
                            Balcony(h, f, mid, Math.Min(bay - 0.2, 1.5), frame, shutter, random);
                            balcony = true;
                        }
                        else if ((k + i) % 3 != 2) Window(h, f, mid + Between(-0.1, 0.1), Storey + 0.22, Between(0.6, 0.75), Math.Min(plate - 0.18, Storey + 1.0), shutter, frame, detail, random);
                        else
                        {
                            Timber(u0 + 0.1, Storey + 0.05, mid, plate - 0.05, 0.09, 0.04);
                            Timber(u1 - 0.1, Storey + 0.05, mid, plate - 0.05, 0.09, 0.035);
                        }
                    }
                    double under = upper ? Storey - 0.2 : plate;
                    if (door && k == bays / 2) Doorway(h, f, mid, plate, detail, random);
                    else if (b.Windows && bay >= 1.1 && (k + i) % 4 != 3)
                    {
                        double sill = BaseTop + Between(0.3, 0.45);
                        switch ((k + i * 2 + detail.Seed) % 3)
                        {
                            case 0: Window(h, f, mid, sill, Between(0.56, 0.68), Math.Min(under - 0.14, sill + 0.95), shutter, frame, detail, random); break;
                            case 1: Window(h, f, mid, sill - 0.08, Math.Min(bay - 0.55, 0.98), Math.Min(under - 0.14, sill + 0.75), shutter, frame, detail, random); break;
                            default: Niche(h, f, mid, sill, Math.Min(under - 0.14, sill + 1.0), detail, random); break;
                        }
                        if (random.NextDouble() < 0.55) UnderTheSill(h, f, mid, detail, random);
                    }
                    else
                    {
                        // a field without an opening gets braces, and perhaps something leaning in front of it
                        double z0 = BaseTop + 0.08, z1 = under - 0.06;
                        if (random.Next(2) == 0)
                        {
                            Timber(u0 + 0.1, z0, u1 - 0.1, z1, 0.09, 0.035);
                            Timber(u1 - 0.1, z0, u0 + 0.1, z1, 0.09, 0.03);
                        }
                        else
                        {
                            Timber(u0 + 0.1, z0, mid, z1, 0.09, 0.035);
                            Timber(mid, z0, mid, z1, 0.08, 0.03);
                            // each strut in a plane of its own where they meet
                            Timber(u1 - 0.1, z0, mid, z1, 0.09, 0.04);
                        }
                        Patch(h, f, u0, u1, under, detail, random);
                        if (random.NextDouble() < (detail.Trade == HouseTrade.Widow ? 0.9 : 0.5)) Broken(h, f, u0, u1, under, random);
                        if (len > 0.2) blank.Add((f, u0, u1)); // nothing grows or leans on a sliver of a wall
                    }
                }

                // damp creeping up from the stones, higher in some places than in others
                for (double u = 0.02; u < len - 0.1;)
                {
                    double w = Math.Min(Between(0.25, 0.6) * coarse, len - 0.02 - u), high = BaseTop + Between(0.08, 0.34);
                    if (!door || u + w < len / 2 - 0.7 || u > len / 2 + 0.7)
                        Flat(h, f.P(u, BaseTop, 0.014), f.P(u + w, BaseTop, 0.014), f.P(u + w * 0.8, high, 0.014), f.P(u + w * 0.15, high - 0.06, 0.014), f.N, HousePart.Wall, 0.78f);
                    u += w;
                }

                // corner stones, long and short in turn, where two walls really turn
                var next = (ring[(i + 2) % ring.Length] - c).Normalized;
                if (d.DotPerp(next) > 0.3)
                {
                    var g = new Face(c, next, new Vector2d(next.y, -next.x), 1);
                    int q = 0;
                    for (double z = BaseTop; z < plate - 0.2; z += 0.27, q++)
                    {
                        double mine = q % 2 == 0 ? 0.42 : 0.24;
                        Slab(h, f, len - mine, len + 0.02, z + 0.012, z + 0.258, 0.1, HousePart.Stone, (float)Between(0.95, 1.3), chamfer: 0.035);
                        Slab(h, g, -0.02, 0.66 - mine, z + 0.012, z + 0.258, 0.1, HousePart.Stone, (float)Between(0.95, 1.3), chamfer: 0.035);
                    }
                }
            }
        }
        // a lantern beside one corner, so that every house carries a light of its own
        var last = b.Outline.Length - 1;
        Vector2d from = b.Outline[last], to = b.Outline[0];
        var back = (to - from).Normalized;
        Hung(h, new Face(from, back, new Vector2d(back.y, -back.x), from.Distance(to)), 0.34, Math.Min(1.7, plate - 0.45));
        Belongings(h, blank, plate, coarse, detail, random);
    }

    /// <summary>In a field without openings the plaster is now and then an older patch, or bricks show where it has fallen.</summary>
    private static void Patch(BuiltBlock h, Face f, double u0, double u1, double top, HouseDetail detail, Random random)
    {
        double Between(double a, double c) => a + (c - a) * random.NextDouble();
        if (u1 - u0 < 0.75 || random.NextDouble() >= (detail.Trade == HouseTrade.Widow ? 0.85 : 0.6)) return;
        double pu = Between(u0 + 0.14, u1 - 0.55), pz = Between(BaseTop + 0.15, Math.Max(BaseTop + 0.16, top - 0.45));
        if (random.Next(2) == 0) Slab(h, f, pu, pu + Between(0.25, 0.4), pz, pz + Between(0.2, 0.3), 0.022, HousePart.Wall, 0.86f, chamfer: 0.001);
        else
            for (int row = 0; row < 3; row++)
                for (int n = 0; n < 2 + row % 2; n++)
                    Slab(h, f, pu + n * 0.13 - row % 2 * 0.05, pu + n * 0.13 + 0.115 - row % 2 * 0.05, pz + row * 0.075, pz + row * 0.075 + 0.06, 0.025, HousePart.Stone, (float)Between(0.8, 1.1), Brick, 0.006);
    }

    /// <summary>Dark runs of rain water below a sill.</summary>
    private static void Streaks(BuiltBlock h, Face f, double u0, double u1, double top, Random random)
    {
        for (int k = 0; k < 3; k++)
        {
            double u = u0 + (u1 - u0) * (k + random.NextDouble()) / 3, w = 0.03 + 0.05 * random.NextDouble();
            // a gable stands out over the wall, so nothing high up may run down to head height
            double low = Math.Max(top > HeadHeight + 0.1 ? HeadHeight + 0.02 : BaseTop + 0.1, top - 0.15 - 0.45 * random.NextDouble());
            if (low < top - 0.05 && u - w > 0 && u + w < f.Length)
                Add(h, f.P(u - w, top, 0.015), f.P(u + w, top, 0.015), f.P(u + (random.NextDouble() - 0.5) * w, low, 0.015), f.N, HousePart.Wall, 0.7f);
        }
    }

    /// <summary>Where the plaster has broken away, the laths behind it show, and cracks run on from the hole.</summary>
    private static void Broken(BuiltBlock h, Face f, double u0, double u1, double top, Random random)
    {
        double Between(double a, double c) => a + (c - a) * random.NextDouble();
        if (u1 - u0 < 0.8 || top - BaseTop < 0.9) return;
        double u = Between(u0 + 0.36, u1 - 0.36), z = Between(BaseTop + 0.4, top - 0.4), rx = Between(0.18, 0.28), rz = Between(0.16, 0.26);
        var rim = Enumerable.Range(0, 9).Select(k =>
        {
            double a = k * 2 * Math.PI / 9, r = Between(0.7, 1.15);
            return (U: u + Math.Cos(a) * rx * r, Z: z + Math.Sin(a) * rz * r);
        }).ToArray();
        for (int k = 0; k < rim.Length; k++)
            Add(h, f.P(u, z, 0.017), f.P(rim[k].U, rim[k].Z, 0.017), f.P(rim[(k + 1) % 9].U, rim[(k + 1) % 9].Z, 0.017), f.N, HousePart.RoofDark, 0.6f);
        for (double l = z - rz * 0.55; l < z + rz * 0.6; l += 0.085)
        {
            double half = rx * 0.75 * Math.Sqrt(Math.Max(0, 1 - (l - z) * (l - z) / (rz * rz)));
            Flat(h, f.P(u - half, l, 0.029), f.P(u + half, l, 0.029), f.P(u + half, l + 0.035, 0.029), f.P(u - half, l + 0.035, 0.029), f.N, HousePart.Door, (float)Between(0.9, 1.3));
        }
        foreach (int k in new[] { random.Next(4), 4 + random.Next(5) })
        {
            var (cu, cz) = rim[k];
            double du = (cu - u) / rx, dz = (cz - z) / rz;
            for (int step = 0; step < 3; step++)
            {
                double nu = Math.Clamp(cu + du * 0.09 + Between(-0.07, 0.07), u0 + 0.05, u1 - 0.05), nz = Math.Clamp(cz + dz * 0.09 + Between(-0.07, 0.07), BaseTop, top);
                Add(h, f.P(cu - 0.012, cz, 0.016), f.P(cu + 0.012, cz, 0.016), f.P(nu, nz, 0.016), f.N, HousePart.RoofDark, 0.8f);
                (cu, cz) = (nu, nz);
            }
        }
    }

    private static void Window(BuiltBlock h, Face f, double mid, double z0, double w, double z1, Vector3f shutter, Vector3f frame, HouseDetail detail, Random random)
    {
        double Between(double a, double c) => a + (c - a) * random.NextDouble();
        if (z1 - z0 < 0.35 || w < 0.3) return;
        double u0 = mid - w / 2, u1 = mid + w / 2;
        bool lit = random.NextDouble() < (detail.Trade == HouseTrade.Widow ? 0.25 : 0.8);
        bool closed = random.NextDouble() < (detail.Trade == HouseTrade.Widow ? 0.4 : 0.08);
        // the pane lies deep between frame boards that stand well out
        var pane = lit ? HousePart.Glass : HousePart.RoofDark;
        Flat(h, f.P(u0, z0, 0.018), f.P(u1, z0, 0.018), f.P(u1, z1, 0.018), f.P(u0, z1, 0.018), f.N, pane, lit ? (float)Between(0.85, 1.1) : 1, lit ? null : DarkPane);
        Slab(h, f, u0 - 0.09, u0, z0, z1, 0.15, HousePart.Timber, 1.1f, frame);
        Slab(h, f, u1, u1 + 0.09, z0, z1, 0.15, HousePart.Timber, 1.1f, frame);
        Slab(h, f, u0 - 0.13, u1 + 0.13, z1, z1 + 0.11, 0.18, HousePart.Timber, 0.95f, frame);
        Slab(h, f, u0 - 0.14, u1 + 0.14, z0 - 0.09, z0, 0.21, HousePart.Stone, 1.3f);
        Streaks(h, f, u0 - 0.1, u1 + 0.1, z0 - 0.09, random);
        // bars
        Bar(h, f.P(mid, z0, 0.05), f.P(mid, z1, 0.05), 0.035, HousePart.Timber, 1, frame);
        for (int k = 1; k < 3; k++) Bar(h, f.P(u0, z0 + (z1 - z0) * k / 3, 0.045), f.P(u1, z0 + (z1 - z0) * k / 3, 0.045), 0.03, HousePart.Timber, 1, frame);

        foreach (int side in new[] { -1, 1 })
        {
            // open shutters hang beside the window, each swung out a little differently
            // never past the end of the wall
            double hinge = side < 0 ? u0 - 0.09 : u1 + 0.09, width = Math.Min(w / 2 + 0.02, (side < 0 ? hinge : f.Length - hinge) - 0.02);
            if (width < 0.12) continue;
            double angle = closed ? 0 : Between(0.05, 0.3);
            double reach = closed ? -side : side;
            var from = f.P(closed ? (side < 0 ? u0 : u1) : hinge, 0, (closed ? 0.104 : 0.09) + (side > 0 ? 0.006 : 0));
            var along = f.U * (reach * Math.Cos(angle)) + f.N * Math.Sin(angle);
            var normal = f.N * Math.Cos(angle) - f.U * (reach * Math.Sin(angle));
            // now and then a hinge has given way and the shutter hangs askew
            double sag = !closed && random.NextDouble() < (detail.Trade == HouseTrade.Widow ? 0.6 : 0.2) ? Between(0.1, 0.24) : 0;
            for (int board = 0; board < 3; board++)
            {
                Vector3d a = from + along * (width * board / 3 + 0.006), c = from + along * (width * (board + 1) / 3 - 0.006);
                Vector3d da = Up * -(sag * board / 3), dc = Up * -(sag * (board + 1) / 3);
                Flat(h, a + da + Up * z0, c + dc + Up * z0, c + dc + Up * z1, a + da + Up * z1, normal, HousePart.Door, (float)Between(0.85, 1.15), shutter);
            }
            foreach (double z in new[] { z0 + 0.14, z1 - 0.14 })
                Bar(h, from + normal * 0.015 + Up * z, from + along * width + normal * 0.015 + Up * (z - sag), 0.04, HousePart.Timber, 1, Iron);
        }

        if (!closed && random.NextDouble() < (detail.Trade is HouseTrade.Herbalist or HouseTrade.Baker ? 0.8 : 0.3))
        {
            Slab(h, f, u0 - 0.04, u1 + 0.04, z0 - 0.27, z0 - 0.1, 0.22, HousePart.Door, 1, Oak);
            for (int n = 0; n < 9; n++)
            {
                var at = f.P(Between(u0, u1), z0 - 0.09 + Between(0, 0.09), Between(0.08, 0.21));
                Sprig(h, at, 0.07, f.N, n % 4 == 0 ? Bloom : Leaf, random);
            }
        }
    }

    /// <summary>A small pointed window deep in a surround of single stones, with iron bars.</summary>
    private static void Niche(BuiltBlock h, Face f, double mid, double z0, double z1, HouseDetail detail, Random random)
    {
        if (z1 - z0 < 0.5) return;
        const double half = 0.24;
        double spring = z1 - 0.3;
        bool lit = random.NextDouble() < (detail.Trade == HouseTrade.Widow ? 0.2 : 0.65);
        var pane = lit ? HousePart.Glass : HousePart.RoofDark;
        Vector3f? tint = lit ? null : DarkPane;
        Flat(h, f.P(mid - half, z0, 0.02), f.P(mid + half, z0, 0.02), f.P(mid + half, spring, 0.02), f.P(mid - half, spring, 0.02), f.N, pane, 0.95f, tint);
        Flat(h, f.P(mid - half, spring, 0.02), f.P(mid + half, spring, 0.02), f.P(mid + 0.05, z1, 0.02), f.P(mid - 0.05, z1, 0.02), f.N, pane, 0.95f, tint);
        float Grey() => 0.95f + 0.35f * (float)random.NextDouble();
        for (double z = z0; z < spring - 0.05; z += 0.21)
        {
            Slab(h, f, mid - half - 0.19, mid - half, z, Math.Min(z + 0.2, spring), 0.15, HousePart.Stone, Grey(), chamfer: 0.035);
            Slab(h, f, mid + half, mid + half + 0.19, z, Math.Min(z + 0.2, spring), 0.15, HousePart.Stone, Grey(), chamfer: 0.035);
        }
        foreach (int side in new[] { -1, 1 })
            for (int k = 0; k < 3; k++)
            {
                double a = k / 3.0, c = (k + 1) / 3.0;
                Vector3d At_(double t) => f.P(mid + side * (half + 0.09) * (1 - t * 0.85), spring + (z1 + 0.1 - spring) * Math.Sin(t * Math.PI / 2),
                    0.09 + 0.004 * k + (side > 0 ? 0.002 : 0));
                Bar(h, At_(a), At_(c), 0.15, HousePart.Stone, Grey());
            }
        Slab(h, f, mid - half - 0.22, mid + half + 0.22, z0 - 0.11, z0, 0.2, HousePart.Stone, 1.3f);
        Streaks(h, f, mid - half - 0.18, mid + half + 0.18, z0 - 0.11, random);
        foreach (double du in new[] { -0.09, 0.09 }) Bar(h, f.P(mid + du, z0, 0.07), f.P(mid + du, z1 - 0.12, 0.07), 0.028, HousePart.Timber, 1, Iron);
        Bar(h, f.P(mid - half, spring - 0.12, 0.08), f.P(mid + half, spring - 0.12, 0.08), 0.028, HousePart.Timber, 1, Iron);
    }

    /// <summary>A balcony on the upper floor with its door, all above head height.</summary>
    private static void Balcony(BuiltBlock h, Face f, double mid, double wide, Vector3f frame, Vector3f door, Random random)
    {
        double u0 = mid - wide / 2, u1 = mid + wide / 2;
        const double floor = Storey + 0.04, depth = 0.55;
        for (int k = 0; k < 4; k++) Slab(h, f, mid - 0.34 + k * 0.17, mid - 0.34 + k * 0.17 + 0.16, floor, floor + 0.95, 0.05, HousePart.Door, 0.85f + 0.3f * (float)random.NextDouble(), door, 0.01);
        foreach (double u in new[] { mid - 0.42, mid + 0.34 }) Slab(h, f, u, u + 0.08, floor, floor + 1.02, 0.14, HousePart.Timber, 1, frame);
        Slab(h, f, u0, u1, floor - 0.08, floor, depth, HousePart.Door, 0.9f, Oak);
        for (double u = u0 + 0.04; u < u1; u += (wide - 0.08) / 7) Bar(h, f.P(u, floor, depth - 0.04), f.P(u, floor + 0.55, depth - 0.04), 0.045, HousePart.Timber, 1.1f, Oak);
        Bar(h, f.P(u0, floor + 0.58, depth - 0.04), f.P(u1, floor + 0.58, depth - 0.04), 0.08, HousePart.Timber, 1.2f, Oak);
        foreach (double u in new[] { u0 + 0.04, u1 - 0.04 })
        {
            Bar(h, f.P(u, floor + 0.58, 0), f.P(u, floor + 0.58, depth - 0.04), 0.07, HousePart.Timber, 1.1f, Oak);
            // the braces stay close to the wall below head height
            Bar(h, f.P(u, floor - 0.42, 0.06), f.P(u, floor - 0.06, depth - 0.1), 0.08, HousePart.Timber, 1, frame);
        }
        // washing over the rail
        foreach (var (at, colour) in new[] { (mid - 0.28, Lime), (mid + 0.18, Red) })
            Flat(h, f.P(at - 0.14, floor + 0.62, depth), f.P(at + 0.14, floor + 0.62, depth), f.P(at + 0.12, floor + 0.14, depth + 0.02), f.P(at - 0.12, floor + 0.2, depth + 0.02), f.N, HousePart.Door, 1, colour);
    }

    /// <summary>Something low in front of a window: a seat, a small stack of logs or pots.</summary>
    private static void UnderTheSill(BuiltBlock h, Face f, double mid, HouseDetail detail, Random random)
    {
        switch (random.Next(3))
        {
            case 0:
                Slab(h, f, mid - 0.5, mid + 0.5, 0.42, 0.49, 0.28, HousePart.Door, 1.2f, Oak);
                foreach (double u in new[] { mid - 0.44, mid + 0.36 }) Slab(h, f, u, u + 0.08, 0, 0.42, 0.26, HousePart.Door, 0.9f, Oak);
                break;
            case 1:
                for (int row = 0; row < 4; row++)
                    for (double u = mid - 0.36 + row * 0.07; u < mid + 0.38 - row * 0.07; u += 0.14)
                        Drum(h, f.P(u, 0.08 + row * 0.12, 0.08), f.P(u, 0.08 + row * 0.12, 0.25 + 0.03 * random.NextDouble()), 0.065, 0.065, 6, HousePart.Door, 1, Bark, LogEnd);
                break;
            default:
                foreach (double du in new[] { -0.28, 0.05, 0.3 })
                {
                    double high = 0.2 + 0.18 * random.NextDouble();
                    var at = f.P(mid + du, 0, 0.17);
                    Drum(h, at, at + Up * high, 0.07, 0.11, 8, HousePart.Stone, 1.1f, Brick, Brick);
                    for (int n = 0; n < 7; n++) Sprig(h, at + Up * (high + 0.1 * random.NextDouble()) + f.U * (0.14 * random.NextDouble() - 0.07), 0.07, f.N, n == 0 ? Bloom : Leaf, random);
                }
                break;
        }
    }

    private static void Sprig(BuiltBlock h, Vector3d at, double size, Vector3d facing, Vector3f tint, Random random)
    {
        double turn = random.NextDouble() * 6.3;
        var side = facing.Cross(Up).Normalized;
        Vector3d P(double a) => at + (side * Math.Cos(turn + a) + Up * Math.Sin(turn + a)) * size + facing * (random.NextDouble() * 0.02);
        Add(h, P(0), P(2.2), P(4.1), facing, HousePart.Timber, 0.8f + 0.5f * (float)random.NextDouble(), tint);
    }

    private static void Doorway(BuiltBlock h, Face f, double mid, double plate, HouseDetail detail, Random random)
    {
        double u0 = mid - 0.5, u1 = mid + 0.5, high = Math.Min(1.95, plate - 0.08);
        var wood = detail.Trade switch { HouseTrade.Baker => Oak, HouseTrade.Herbalist => Green, HouseTrade.Innkeeper => Red, _ => Bark };
        for (int k = 0; k < 6; k++)
            Slab(h, f, u0 + k / 6.0 + 0.006, u0 + (k + 1) / 6.0 - 0.006, 0.12, high, 0.045, HousePart.Door, 0.85f + 0.3f * (float)random.NextDouble(), wood, 0.012);
        foreach (double z in new[] { 0.45, high - 0.35 })
        {
            Slab(h, f, u0 + 0.02, u1 - 0.28, z, z + 0.06, 0.065, HousePart.Timber, 1, Iron, 0.01);
            for (int n = 0; n < 4; n++) Slab(h, f, u0 + 0.08 + n * 0.17, u0 + 0.12 + n * 0.17, z + 0.012, z + 0.048, 0.08, HousePart.Stone, 1.4f, chamfer: 0.012);
        }
        Drum(h, f.P(u1 - 0.17, 1.02, 0.05), f.P(u1 - 0.17, 1.02, 0.1), 0.045, 0.045, 8, HousePart.Stone, 1, Brass, Brass);
        // a stone arch of separate blocks, and two steps
        for (double z = 0; z < high; z += 0.33)
        {
            Slab(h, f, u0 - 0.18, u0, z + 0.008, Math.Min(z + 0.32, high), 0.16, HousePart.Stone, 0.95f + 0.3f * (float)random.NextDouble(), chamfer: 0.035);
            Slab(h, f, u1, u1 + 0.18, z + 0.008, Math.Min(z + 0.32, high), 0.16, HousePart.Stone, 0.95f + 0.3f * (float)random.NextDouble(), chamfer: 0.035);
        }
        Slab(h, f, u0 - 0.24, u1 + 0.24, high, high + 0.19, 0.18, HousePart.Stone, 1.25f, chamfer: 0.04);
        Slab(h, f, u0 - 0.2, u1 + 0.2, 0, 0.07, 0.28, HousePart.Stone, 1.05f);
        Slab(h, f, u0 - 0.06, u1 + 0.06, 0.07, 0.14, 0.17, HousePart.Stone, 1.2f);

        // a small roof over the door, above head height, on two brackets, where the eaves leave room for it
        if (plate < HeadHeight + 0.3) { Hung(h, f, u1 + 0.45, Math.Min(1.7, plate - 0.45)); return; }
        double z0 = HeadHeight + 0.04, z1 = HeadHeight + 0.38, depth = 0.7;
        var slope = f.N * (z1 - z0) + Up * depth;
        for (int row = 0; row < 4; row++)
            for (int n = 0; n < 7; n++)
            {
                double a = u0 - 0.28 + n * 0.223 + row % 2 * 0.03, t0 = row / 4.0, t1 = (row + 1) / 4.0;
                Vector3d P(double u, double t, double lift) => f.P(u, z1 - (z1 - z0) * t + lift, 0.02 + depth * t);
                var shade = 0.8f + 0.35f * (float)random.NextDouble();
                Flat(h, P(a, t0, 0.01), P(a + 0.21, t0, 0.01), P(a + 0.21, t1, 0.05), P(a, t1, 0.05), slope, HousePart.Roof, shade);
                Flat(h, P(a, t1, 0.05), P(a + 0.21, t1, 0.05), P(a + 0.21, t1, 0), P(a, t1, 0), f.N, HousePart.RoofDark);
            }
        foreach (double u in new[] { u0 - 0.2, u1 + 0.2 })
        {
            Bar(h, f.P(u, z0 - 0.42, 0.05), f.P(u, z0 - 0.01, 0.26), 0.07, HousePart.Timber, 1, Bark);
            Bar(h, f.P(u, z0, 0.02), f.P(u, z0, depth), 0.07, HousePart.Timber, 1, Bark);
        }
        Hung(h, f, u1 + 0.45, 1.85);
    }

    /// <summary>A lantern on a bracket beside a door.</summary>
    private static void Hung(BuiltBlock h, Face f, double u, double z)
    {
        Bar(h, f.P(u, z + 0.34, 0.02), f.P(u, z + 0.34, 0.2), 0.03, HousePart.Timber, 1, Iron);
        Drum(h, f.P(u, z + 0.22, 0.19), f.P(u, z + 0.32, 0.19), 0.1, 0.02, 6, HousePart.Timber, 1, Iron, Iron);
        for (int k = 0; k < 4; k++)
        {
            (double du, double dn) = k switch { 0 => (-0.06, -0.06), 1 => (0.06, -0.06), 2 => (0.06, 0.06), _ => (-0.06, 0.06) };
            (double eu, double en) = k switch { 0 => (0.06, -0.06), 1 => (0.06, 0.06), 2 => (-0.06, 0.06), _ => (-0.06, -0.06) };
            Flat(h, f.P(u + du * 0.8, z, 0.19 + dn * 0.8), f.P(u + eu * 0.8, z, 0.19 + en * 0.8), f.P(u + eu, z + 0.22, 0.19 + en), f.P(u + du, z + 0.22, 0.19 + dn),
                f.U * (du + eu) + f.N * (dn + en), HousePart.Glass, 1.15f);
            Bar(h, f.P(u + du * 0.8, z, 0.19 + dn * 0.8), f.P(u + du, z + 0.22, 0.19 + dn), 0.018, HousePart.Timber, 1, Iron);
        }
    }

    /// <summary>What its people have put along the walls, and what grows there.</summary>
    private static void Belongings(BuiltBlock h, List<(Face F, double U0, double U1)> blank, double plate, double coarse, HouseDetail detail, Random random)
    {
        double Between(double a, double c) => a + (c - a) * random.NextDouble();
        int[] wishes = detail.Trade switch
        {
            HouseTrade.Farmer => new[] { 0, 1, 3, 0, 4 },
            HouseTrade.Baker => new[] { 0, 2, 1, 4 },
            HouseTrade.Herbalist => new[] { 4, 2, 4, 1, 4 },
            HouseTrade.Innkeeper => new[] { 1, 2, 1, 0 },
            _ => new[] { 4, 3, 4 }
        };
        for (int n = 0; n < blank.Count && n < wishes.Length; n++)
        {
            var (f, u0, u1) = blank[(int)((uint)(n + detail.Seed) % blank.Count)];
            double mid = (u0 + u1) / 2;
            switch (wishes[n % wishes.Length])
            {
                case 0: // a wood stack
                    for (int row = 0; row < 6; row++)
                        for (double u = u0 + 0.18 + row % 2 * 0.07; u < u1 - 0.18 - row * 0.03; u += 0.15)
                            Drum(h, f.P(u, 0.09 + row * 0.13, 0.04), f.P(u, 0.09 + row * 0.13, Between(0.23, 0.28)), 0.07, 0.07, 5, HousePart.Door, (float)Between(0.8, 1.15), Bark, LogEnd);
                    break;
                case 1: // barrels
                    foreach (double u in new[] { mid - 0.2, mid + 0.14 }.Take(coarse > 1.3 ? 1 : 2))
                    {
                        double tall = Between(0.62, 0.82);
                        Drum(h, f.P(u, 0, 0.15), f.P(u, tall / 2, 0.15), 0.12, 0.145, 10, HousePart.Door, 1, Oak, Oak);
                        Drum(h, f.P(u, tall / 2, 0.15), f.P(u, tall, 0.15), 0.145, 0.12, 10, HousePart.Door, 1.1f, Oak, Bark);
                        foreach (double z in new[] { 0.14, tall - 0.14 }) Drum(h, f.P(u, z, 0.15), f.P(u, z + 0.035, 0.15), 0.148, 0.148, 10, HousePart.Timber, 1, Iron, Iron);
                    }
                    break;
                case 2: // a bench
                    Slab(h, f, u0 + 0.15, u1 - 0.15, 0.4, 0.47, 0.28, HousePart.Door, 1, Oak);
                    foreach (double u in new[] { u0 + 0.22, u1 - 0.3 }) Slab(h, f, u, u + 0.08, 0, 0.4, 0.24, HousePart.Timber, 1, Bark);
                    break;
                case 3: // a ladder
                    foreach (double u in new[] { mid - 0.17, mid + 0.17 }) Bar(h, f.P(u, 0, 0.26), f.P(u, plate - 0.1, 0.09), 0.05, HousePart.Timber, 1.2f, Oak);
                    for (double z = 0.25; z < plate - 0.2; z += 0.26)
                        Bar(h, f.P(mid - 0.17, z, 0.26 - 0.17 * z / (plate - 0.1)), f.P(mid + 0.17, z, 0.26 - 0.17 * z / (plate - 0.1)), 0.035, HousePart.Timber, 1.2f, Oak);
                    break;
                default: // ivy climbing from the ground
                    for (int stem = 0; stem < 2; stem++)
                    {
                        double u = Between(u0, u1), z = 0;
                        while (z < plate + 0.05)
                        {
                            double nu = Math.Clamp(u + Between(-0.16, 0.16), 0.05, f.Length - 0.05), nz = z + Between(0.12, 0.2);
                            Bar(h, f.P(u, z, 0.144), f.P(nu, nz, 0.144), 0.02, HousePart.Timber, 1, Bark);
                            for (int leaf = 0; leaf < 6; leaf++)
                                Sprig(h, f.P(Math.Clamp(nu + Between(-0.2, 0.2), 0.02, f.Length - 0.02), nz + Between(-0.15, 0.1), Between(0.145, 0.19)), Between(0.055, 0.1), f.N,
                                    detail.Trade == HouseTrade.Widow ? LeafDry : Leaf, random);
                            (u, z) = (nu, nz);
                        }
                    }
                    break;
            }
        }
    }

    /// <summary>The roof faces in single shingles, a few missing and some mossy; gable faces stay as boarded walls.</summary>
    private static void Shingles(BuiltBlock h, DMesh3 mesh, HashSet<int> gables, double eaves, HouseDetail detail)
    {
        double missing = detail.Trade == HouseTrade.Widow ? 0.06 : 0.012, moss = detail.Trade is HouseTrade.Widow or HouseTrade.Herbalist ? 0.3 : 0.07;
        // larger shingles on larger roofs, so that the triangles of a house stay bounded
        double area = 0;
        foreach (int t in mesh.TriangleIndices())
        {
            int g = mesh.GetTriangleGroup(t);
            if (g != PolygonRoofGenerator.BottomCapGroupId && !gables.Contains(g)) area += mesh.GetTriArea(t);
        }
        double coarse = Math.Max(1.1, Math.Sqrt(area / 70));
        double course = 0.3 * coarse, wide = 0.34 * coarse, lip = 0.06;
        var lift = new Vector3d(0, 0, eaves);
        foreach (int t in mesh.TriangleIndices())
        {
            int group = mesh.GetTriangleGroup(t);
            Vector3d a = default, b = default, c = default;
            mesh.GetTriVertices(t, ref a, ref b, ref c);
            var n = mesh.GetTriNormal(t);
            if (group == PolygonRoofGenerator.BottomCapGroupId || gables.Contains(group))
            {
                bool gable = gables.Contains(group);
                Add(h, a + lift, b + lift, c + lift, n, gable ? HousePart.Wall : HousePart.Timber, gable ? 0.92f : 1);
                if (gable) GableTimbers(h, new[] { a + lift, b + lift, c + lift }, n, detail);
                continue;
            }
            var along = new Vector3d(-n.y, n.x, 0).Normalized;
            double low = Math.Min(a.z, Math.Min(b.z, c.z)), high = Math.Max(a.z, Math.Max(b.z, c.z));
            for (int k = (int)Math.Floor(low / course + 1e-9); k * course < high - 1e-9; k++)
            {
                var band = Clip(Clip(new List<Vector3d> { a, b, c }, k * course, 1), (k + 1) * course, -1);
                if (band.Count < 3) continue;
                // one height of the lip for the whole course, so that neighbours meet edge to edge and no gap opens between them
                double stand = lip * (0.7 + 0.6 * Chance(detail.Seed + group + 2, new Vector3d(k, 0, 0)));
                double start = k % 2 * wide / 2, from = band.Min(p => p.Dot(along)), to = band.Max(p => p.Dot(along));
                for (int m = (int)Math.Floor((from - start) / wide); start + m * wide < to - 1e-9; m++)
                {
                    var tile = Cut(Cut(band, along, start + m * wide, 1), along, start + (m + 1) * wide, -1);
                    if (tile.Count < 3) continue;
                    // the same tile is cut into pieces where triangles meet; its place decides its look, so the pieces agree
                    double roll = Chance(detail.Seed + group, new Vector3d(k, m, 0)), tone = Chance(detail.Seed + group + 1, new Vector3d(k, m, 1));
                    if (roll < missing)
                    {
                        for (int i = 1; i + 1 < tile.Count; i++) Add(h, tile[0] + lift, tile[i] + lift, tile[i + 1] + lift, n, HousePart.RoofDark, 0.55f);
                        continue;
                    }
                    Vector3f? tint = roll > 1 - moss * (k < 3 ? 1 : 0.3) ? Moss : null;
                    float shade = (float)(0.85 + 0.27 * tone);
                    var proud = tile.Select(p => p + lift + n * (stand * Math.Clamp(((k + 1) * course - p.z) / course, 0, 1))).ToList();
                    for (int i = 1; i + 1 < proud.Count; i++) Add(h, proud[0], proud[i], proud[i + 1], n, HousePart.Roof, shade, tint);
                    for (int i = 0; i < tile.Count; i++)
                    {
                        int j = (i + 1) % tile.Count;
                        if (Math.Abs(tile[i].z - k * course) < 1e-9 && Math.Abs(tile[j].z - k * course) < 1e-9)
                            Flat(h, tile[i] + lift, tile[j] + lift, proud[j], proud[i], new Vector3d(n.x, n.y, -0.5), HousePart.RoofDark);
                        // beside a missing shingle the raised edge stands free, or one looks in under it
                        foreach (int side in new[] { -1, 1 })
                        {
                            double line = start + (side < 0 ? m : m + 1) * wide;
                            if (Math.Abs(tile[i].Dot(along) - line) < 1e-9 && Math.Abs(tile[j].Dot(along) - line) < 1e-9 && Chance(detail.Seed + group, new Vector3d(k, m + side, 0)) < missing)
                                Flat(h, tile[i] + lift, tile[j] + lift, proud[j], proud[i], along * side, HousePart.RoofDark);
                        }
                    }
                }
            }
        }
    }

    /// <summary>Studs, braces and a small window in the triangle of a gable.</summary>
    private static void GableTimbers(BuiltBlock h, Vector3d[] corners, Vector3d n, HouseDetail detail)
    {
        var sorted = corners.OrderBy(p => p.z).ToArray();
        Vector2d a = new(sorted[0].x, sorted[0].y), b = new(sorted[1].x, sorted[1].y), top = new(sorted[2].x, sorted[2].y);
        var out_ = new Vector2d(n.x, n.y).Normalized;
        // along the wall with the house to the left, as everywhere else
        var along = new Vector2d(-out_.y, out_.x);
        if ((b - a).Dot(along) < 0) (a, b) = (b, a);
        var f = new Face(a, along, out_, a.Distance(b));
        double foot = sorted[0].z, rise = sorted[2].z - foot, peak = (top - a).Dot(along);
        double Roof(double u) => u < peak ? rise * u / peak : rise * (f.Length - u) / (f.Length - peak);
        var random = new Random(detail.Seed + (int)Math.Round(a.x * 10));
        void Timber(double u0, double z0, double u1, double z1) => Bar(h, f.P(u0, foot + z0, 0.05), f.P(u1, foot + z1, 0.05), 0.11, HousePart.Timber, 1, Bark);
        Timber(0, 0, f.Length, 0);
        if (rise > 1.0)
        {
            double collar = rise * 0.62;
            Timber(peak * collar / rise, collar, f.Length - (f.Length - peak) * collar / rise, collar);
            foreach (double side in new[] { -0.62, 0.62 })
                Timber(peak + side, 0, peak + side, Math.Min(collar, Roof(peak + side)));
            for (double u = peak - 1.4; u > 0.4; u -= 0.8) Timber(u, 0, u + 0.45, Roof(u + 0.45));
            for (double u = peak + 1.4; u < f.Length - 0.4; u += 0.8) Timber(u, 0, u - 0.45, Roof(u - 0.45));
            Window(h, f, peak, foot + 0.2, 0.56, foot + Math.Min(1.0, collar - 0.12), Green, Bark, detail with { Trade = HouseTrade.Farmer }, random);
        }
        // beam ends under the gable, where they are above the heads
        for (double u = 0.3; foot - 0.16 > HeadHeight && u < f.Length - 0.2; u += 0.45) Slab(h, f, u, u + 0.1, foot - 0.16, foot - 0.05, 0.14, HousePart.Timber, 1, Bark);
    }

    /// <summary>The part of a flat polygon on one side of the plane where p·axis equals <paramref name="at"/>.</summary>
    private static List<Vector3d> Cut(List<Vector3d> poly, Vector3d axis, double at, int sign)
    {
        var res = new List<Vector3d>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector3d p = poly[i], q = poly[(i + 1) % poly.Count];
            double dp = sign * (p.Dot(axis) - at), dq = sign * (q.Dot(axis) - at);
            if (dp >= -1e-12) res.Add(p);
            if (dp * dq < -1e-20) res.Add(p + (q - p) * (dp / (dp - dq)));
        }
        return res;
    }

    /// <summary>Gutters under the eaves, dormers on the long sides, pots on the chimney and a sign for those who sell.</summary>
    private static void RoofExtras(BuiltBlock h, HouseBlock b, Vector2d[] eaveRing, double eaves, double over, HouseDetail detail)
    {
        var random = new Random(unchecked(detail.Seed * 31 + 5));
        int n = eaveRing.Length;
        for (int i = 0; i < n; i++)
        {
            if (b.Gables.Contains(i)) continue;
            Vector2d p = eaveRing[i], q = eaveRing[(i + 1) % n];
            var d = (q - p).Normalized;
            var o = new Vector2d(d.y, -d.x);
            Bar(h, At(p + o * 0.08, eaves - 0.09), At(q + o * 0.08, eaves - 0.09), 0.1, HousePart.Timber, 1, Iron);
        }
        // one downpipe, down a corner of the wall
        var corner = b.Outline[0];
        var diagonal = new Vector2d(-1, -1).Normalized;
        Bar(h, At(corner + diagonal * 0.2, 0.05), At(corner + diagonal * 0.2, eaves - 0.3), 0.07, HousePart.Timber, 1, Iron);
        Bar(h, At(corner + diagonal * 0.2, eaves - 0.3), At(eaveRing[0] + diagonal * 0.1, eaves - 0.1), 0.07, HousePart.Timber, 1, Iron);

        var edges = Enumerable.Range(0, n).Where(i => !b.Gables.Contains(i))
            .OrderByDescending(i => eaveRing[i].DistanceSquared(eaveRing[(i + 1) % n])).Take(2);
        foreach (int i in edges)
        {
            double len = eaveRing[i].Distance(eaveRing[(i + 1) % n]);
            foreach (double share in len > 7 ? new[] { 0.3, 0.68 } : new[] { 0.4 })
                Dormer(h, eaveRing, i, len * share, b.Slope, eaves, random);
        }

        if (h.ChimneyTop is { } top)
            foreach (double side in new[] { -0.13, 0.13 })
                Drum(h, top + new Vector3d(side, 0, -0.05), top + new Vector3d(side, 0, 0.26 + 0.1 * random.NextDouble()), 0.09, 0.07, 8, HousePart.Stone, 1, Brick, Iron);

        if (b.Door >= 0 && eaves >= 2.62 && detail.Trade is HouseTrade.Baker or HouseTrade.Innkeeper)
        {
            Vector2d p = b.Outline[b.Door], q = b.Outline[(b.Door + 1) % b.Outline.Length];
            var d = (q - p).Normalized;
            var f = new Face(p, d, new Vector2d(d.y, -d.x), p.Distance(q));
            double u = f.Length / 2 - 1.15;
            Bar(h, f.P(u, 2.62, 0), f.P(u, 2.62, 0.72), 0.05, HousePart.Timber, 1, Iron);
            foreach (double o in new[] { 0.2, 0.62 }) Bar(h, f.P(u, 2.62, o), f.P(u, 2.55, o), 0.015, HousePart.Timber, 1, Iron);
            var board = new Face(f.A + f.Along * (u - 0.025) + f.Out * 0.16, f.Out, f.Along, 0.5);
            var back = new Face(f.A + f.Along * (u - 0.025) + f.Out * 0.66, -f.Out, -f.Along, 0.5);
            var colour = detail.Trade == HouseTrade.Baker ? Oak : Green;
            foreach (var side in new[] { board, back })
            {
                Slab(h, side, 0, 0.5, HeadHeight + 0.02, 2.55, 0.025, HousePart.Door, 1, colour);
                Drum(h, side.P(0.25, 2.38, 0.025), side.P(0.25, 2.38, 0.04), 0.11, 0.11, 10, HousePart.Stone, 1, Brass, Brass);
            }
        }
    }

    /// <summary>A little gabled window standing out of a roof face, where the face over edge i is wide enough for it.</summary>
    private static void Dormer(BuiltBlock h, Vector2d[] ring, int i, double u, double slope, double eaves, Random random)
    {
        Vector2d p = ring[i], q = ring[(i + 1) % ring.Length];
        var along = (q - p).Normalized;
        var inward = new Vector2d(-along.y, along.x);
        const double front = 0.62, half = 0.42, wall = 0.55, gable = 0.36;
        double zFront = slope * front, zPlate = zFront + wall, zRidge = zPlate + gable;
        double back = zRidge / slope;
        Vector2d P2(double du, double depth) => p + along * (u + du) + inward * depth;
        // every corner must lie on this roof face: no other eave is nearer than this one
        foreach (var (du, depth) in new[] { (-half - 0.1, front), (half + 0.1, front), (-half, zPlate / slope), (half, zPlate / slope), (0.0, back + 0.1) })
        {
            var at = P2(du, depth);
            for (int j = 0; j < ring.Length; j++)
            {
                if (j == i) continue;
                Vector2d a = ring[j], c = ring[(j + 1) % ring.Length];
                var t = c - a;
                double s = Math.Clamp((at - a).Dot(t) / t.LengthSquared, 0, 1);
                if (at.Distance(a + t * s) < depth + 0.02) return;
            }
        }
        Vector3d V(double du, double depth, double z) => At(P2(du, depth), eaves + z);
        var out_ = new Vector3d(-inward.x, -inward.y, 0);
        var right = new Vector3d(along.x, along.y, 0);
        Flat(h, V(-half, front, zFront), V(half, front, zFront), V(half, front, zPlate), V(-half, front, zPlate), out_, HousePart.Wall);
        Add(h, V(-half, front, zPlate), V(half, front, zPlate), V(0, front, zRidge), out_, HousePart.Wall);
        foreach (int side in new[] { -1, 1 })
        {
            Add(h, V(side * half, front, zFront), V(side * half, front, zPlate), V(side * half, zPlate / slope, zPlate), right * side, HousePart.Wall, 0.85f);
            // its little roof, in two rows of shingles, running back into the big one
            double edge = side * (half + 0.12), edgeZ = zPlate - 0.1;
            for (int row = 0; row < 3; row++)
            {
                double t0 = row / 3.0, t1 = (row + 1) / 3.0;
                double u0 = edge * (1 - t0), u1 = edge * (1 - t1), z0 = edgeZ + (zRidge + 0.03 - edgeZ) * t0, z1 = edgeZ + (zRidge + 0.03 - edgeZ) * t1;
                Flat(h, V(u0, front - 0.12, z0 + 0.04), V(u1, front - 0.12, z1 + 0.02), V(u1, z1 / slope + 0.05, z1 + 0.02), V(u0, z0 / slope + 0.05, z0 + 0.04),
                    right * side + new Vector3d(0, 0, 1), HousePart.Roof, 0.85f + 0.3f * (float)random.NextDouble());
            }
            Bar(h, V(edge, front - 0.13, edgeZ), V(0, front - 0.13, zRidge + 0.03), 0.08, HousePart.Timber, 1, Bark);
        }
        Flat(h, V(-0.22, front - 0.015, zFront + 0.12), V(0.22, front - 0.015, zFront + 0.12), V(0.22, front - 0.015, zPlate), V(-0.22, front - 0.015, zPlate), out_,
            HousePart.Glass, 1);
        foreach (double du in new[] { -0.24, 0.0, 0.24 }) Bar(h, V(du, front - 0.04, zFront + 0.1), V(du, front - 0.04, zPlate + 0.02), du == 0 ? 0.03 : 0.07, HousePart.Timber, 1, Bark);
        foreach (double z in new[] { zFront + 0.1, zPlate + 0.02 }) Bar(h, V(-0.28, front - 0.05, z), V(0.28, front - 0.05, z), 0.07, HousePart.Timber, 1, Bark);
    }
}
