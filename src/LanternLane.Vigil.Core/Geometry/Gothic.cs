using g3;

namespace LanternLane.Vigil.Core.Geometry;

/// <summary>
/// An upright plane to build on: <see cref="Origin"/> is a point on the floor, <see cref="Along"/> runs level along the wall and
/// <see cref="Out"/> points away from it, towards who looks at it. A profile point (u, v) lies u along the wall and v up.
/// </summary>
public readonly record struct WallFrame(Vector2d Origin, Vector2d Along, Vector2d Out)
{
    /// <summary>The frame of the wall from a to b of a counter-clockwise outline, so that <see cref="Out"/> leaves the house.</summary>
    public static WallFrame Of(Vector2d a, Vector2d b)
    {
        var d = (b - a).Normalized;
        return new WallFrame(a, d, new Vector2d(d.y, -d.x));
    }

    public Vector3d At(double u, double v, double depth)
    {
        var p = Origin + Along * u + Out * depth;
        return new Vector3d(p.x, p.y, v);
    }
}

/// <summary>A town house of dressed stone: rows of pointed windows, ledges between the storeys, buttresses at the corners.</summary>
public sealed record StoneHouseStyle
{
    public double Storey { get; init; } = 3.0;
    /// <summary>Distance from one window to the next, at least.</summary>
    public double Bay { get; init; } = 1.7;
    public double WindowWidth { get; init; } = 0.8;
    public bool Buttresses { get; init; } = true;
    public int Chimneys { get; init; } = 2;
    public bool Pinnacles { get; init; }
    /// <summary>Share of the windows with a light behind them.</summary>
    public double LitWindows { get; init; } = 0.15;
    /// <summary>Single blocks standing out of the wall up to this height, on a plinth; 0 leaves the wall flat.</summary>
    public double Courses { get; init; }
    /// <summary>Share of the blocks that are built; a wall whose picture already shows its joints needs only a few that stand out.</summary>
    public double Protruding { get; init; } = 1;
    /// <summary>Some windows are walled up, some shuttered, some boarded.</summary>
    public bool Varied { get; init; }
}

/// <summary>Pointed windows, arches, buttresses and spires as facets, to set on houses or to stand by themselves.</summary>
public static class Gothic
{
    /// <summary>
    /// The outline of a pointed arch opening, counter-clockwise: the sill from left to right, then up and over the point. Above
    /// <paramref name="spring"/> the two sides are arcs whose centres lie on the spring line; a rise of 0.87 widths is the
    /// equilateral arch.
    /// </summary>
    public static Vector2d[] Arch(double width, double sill, double spring, double rise = 0, int steps = 6)
    {
        if (rise <= 0) rise = width * Math.Sqrt(3) / 2;
        double half = width / 2;
        if (!(width > 0) || !(spring >= sill) || !(rise >= half) || steps < 2) throw new ArgumentException("An arch needs a width, a spring not below the sill and a rise of at least half the width.");
        // the circle through the springing and the point, centred on the spring line: (half + c)^2 = c^2 + rise^2
        double c = (rise * rise - half * half) / (2 * half), r = half + c, top = Math.Atan2(rise, c);
        var res = new List<Vector2d> { new(-half, sill), new(half, sill) };
        for (int i = 0; i < steps; i++)
        {
            double a = top * i / steps;
            res.Add(new Vector2d(-c + r * Math.Cos(a), spring + r * Math.Sin(a)));
        }
        res.Add(new Vector2d(0, spring + rise));
        for (int i = steps - 1; i >= 0; i--)
        {
            double a = top * i / steps;
            res.Add(new Vector2d(c - r * Math.Cos(a), spring + r * Math.Sin(a)));
        }
        if (spring == sill) { res.RemoveAt(res.Count - 1); res.RemoveAt(2); }
        return res.ToArray();
    }

    /// <summary>A simple profile pushed through from depth d0 to d1: front, back and sides, a closed solid.</summary>
    public static void Extrude(List<HouseFacet> to, WallFrame f, Vector2d[] profile, double d0, double d1, HousePart part, float shade = 1)
    {
        double area = 0;
        for (int i = 0; i < profile.Length; i++) area += profile[i].x * profile[(i + 1) % profile.Length].y - profile[(i + 1) % profile.Length].x * profile[i].y;
        if (area < 0) { profile = profile.Reverse().ToArray(); }
        var gen = new TriangulatedPolygonGenerator { Polygon = new GeneralPolygon2d(new Polygon2d(profile)), Subdivisions = 1 };
        var mesh = gen.Generate().MakeDMesh();
        var n = new Vector3d(f.Out.x, f.Out.y, 0);
        foreach (int t in mesh.TriangleIndices())
        {
            var tri = mesh.GetTriangle(t);
            Vector3d a = mesh.GetVertex(tri.a), b = mesh.GetVertex(tri.b), c = mesh.GetVertex(tri.c);
            to.Add(new HouseFacet(f.At(a.x, a.y, d1), f.At(b.x, b.y, d1), f.At(c.x, c.y, d1), n, part, shade));
            to.Add(new HouseFacet(f.At(a.x, a.y, d0), f.At(c.x, c.y, d0), f.At(b.x, b.y, d0), -n, part, shade));
        }
        for (int i = 0; i < profile.Length; i++)
        {
            Vector2d p = profile[i], q = profile[(i + 1) % profile.Length], e = (q - p).Normalized;
            var side = new Vector3d(f.Along.x * e.y, f.Along.y * e.y, -e.x);
            Quad(to, f.At(p.x, p.y, d0), f.At(q.x, q.y, d0), f.At(q.x, q.y, d1), f.At(p.x, p.y, d1), side, part, shade);
        }
    }

    /// <summary>A block: u from u0 to u1, height v0 to v1, depth d0 to d1.</summary>
    public static void Block(List<HouseFacet> to, WallFrame f, double u0, double u1, double v0, double v1, double d0, double d1, HousePart part = HousePart.Stone, float shade = 1) =>
        Extrude(to, f, new Vector2d[] { new(u0, v0), new(u1, v0), new(u1, v1), new(u0, v1) }, d0, d1, part, shade);

    /// <summary>
    /// A window on the face of a wall: a pane just proud of it, a moulded stone frame around the pane that stands further out, a
    /// sill, and tracery of one mullion carrying two small pointed arches.
    /// </summary>
    public static void Window(List<HouseFacet> to, WallFrame f, double u, double sill, double width, double height, bool lit, float shade = 1)
    {
        double rise = width * Math.Sqrt(3) / 2, spring = sill + Math.Max(0, height - rise), frame = Math.Max(0.07, width * 0.13);
        var here = f with { Origin = f.Origin + f.Along * u };
        var inner = Arch(width, sill, spring, rise);
        Extrude(to, here, inner, 0, 0.02, lit ? HousePart.Glass : HousePart.DarkGlass);
        var outer = Arch(width + 2 * frame, sill, spring, rise + frame * 1.6);
        // the frame as a band between the two arches, one solid per pair of points so that no hole has to be cut
        for (int i = 1; i < inner.Length; i++)
        {
            int j = (i + 1) % inner.Length;
            if (j == 1) break;
            var piece = new[] { inner[i], outer[i], outer[j], inner[j] };
            if (j == 0) piece = new[] { inner[i], outer[i], outer[0], inner[0] };
            Extrude(to, here, piece, 0, 0.13, HousePart.Stone, i % 2 == 0 ? shade * 1.12f : shade * 0.94f);
        }
        Block(to, here, -width / 2 - frame - 0.06, width / 2 + frame + 0.06, sill - 0.12, sill, 0, 0.19, HousePart.Stone, shade * 1.15f);
        double bar = Math.Max(0.035, width * 0.06);
        Block(to, here, -bar / 2, bar / 2, sill, spring + rise * 0.4, 0.02, 0.08, HousePart.Stone, shade);
        foreach (double side in new[] { -1.0, 1.0 })
        {
            // the two lights: a small arch each, from the jamb to the mullion
            var small = Arch(width / 2, spring - rise * 0.15, spring - rise * 0.15, width * 0.42, 4).Skip(1).Select(p => new Vector2d(p.x + side * width / 4, p.y)).ToArray();
            for (int i = 0; i + 1 < small.Length; i++)
                Extrude(to, here, new[] { small[i], small[i] + new Vector2d(0, bar), small[i + 1] + new Vector2d(0, bar), small[i + 1] }, 0.02, 0.07, HousePart.Stone, shade);
        }
    }

    /// <summary>
    /// A wall with one pointed opening through it, centred at u = 0 and reaching the floor: the gate that spans a lane. The opening
    /// gets a moulded arch on the front.
    /// </summary>
    public static void ArchWall(List<HouseFacet> to, WallFrame f, double width, double height, double thick, double opening, double spring, float shade = 1)
    {
        double rise = opening * Math.Sqrt(3) / 2, half = width / 2, o = opening / 2;
        if (!(opening < width) || !(spring + rise < height)) throw new ArgumentException("The opening does not fit into the wall.");
        var arch = Arch(opening, 0, spring, rise, 8);
        // the outline of the wall with the opening as a notch from below: down the left jamb's outer side, over the arch
        var profile = new List<Vector2d> { new(o, 0), new(half, 0), new(half, height), new(-half, height), new(-half, 0), new(-o, 0) };
        for (int i = arch.Length - 1; i >= 2; i--) profile.Add(arch[i]);
        Extrude(to, f, profile.ToArray(), -thick / 2, thick / 2, HousePart.Stone, shade);
        var outer = Arch(opening + 0.5, 0, spring, rise + 0.4, 8);
        for (int i = 1; i < arch.Length; i++)
        {
            int j = (i + 1) % arch.Length;
            Extrude(to, f, new[] { arch[i], outer[i], outer[j], arch[j] }, thick / 2, thick / 2 + 0.14, HousePart.Stone, i % 2 == 0 ? shade * 1.14f : shade * 0.92f);
            if (j == 0) break;
        }
        Block(to, f, -half - 0.08, half + 0.08, height, height + 0.18, -thick / 2 - 0.08, thick / 2 + 0.16, HousePart.Stone, shade * 1.1f);
    }

    /// <summary>A stepped buttress against a wall at u, ending in a sloped cap below <paramref name="height"/>.</summary>
    public static void Buttress(List<HouseFacet> to, WallFrame f, double u, double height, double width = 0.45, double depth = 0.6, float shade = 1)
    {
        // the profile is seen from the side: a frame turned by a quarter, its "along" leaving the wall
        var side = new WallFrame(f.Origin + f.Along * u, f.Out, f.Along);
        double h1 = height * 0.45, h2 = height * 0.82;
        var profile = new Vector2d[]
        {
            new(0, 0), new(depth, 0), new(depth, h1), new(depth * 0.66, h1 + 0.3), new(depth * 0.66, h2), new(depth * 0.3, h2 + 0.3),
            new(depth * 0.3, height - 0.35), new(0, height)
        };
        Extrude(to, side, profile, -width / 2, width / 2, HousePart.Stone, shade);
    }

    /// <summary>A pointed cone of <paramref name="sides"/> faces on a level base, closed underneath.</summary>
    public static void Cone(List<HouseFacet> to, Vector2d at, double z, double radius, double height, int sides, HousePart part, float shade = 1, double turn = Math.PI / 4)
    {
        if (sides < 3 || !(radius > 0) || !(height > 0)) throw new ArgumentException("A spire needs three sides, a radius and a height.");
        var tip = new Vector3d(at.x, at.y, z + height);
        var mid = new Vector3d(at.x, at.y, z);
        for (int i = 0; i < sides; i++)
        {
            double a0 = turn + 2 * Math.PI * i / sides, a1 = turn + 2 * Math.PI * (i + 1) / sides, am = (a0 + a1) / 2;
            var p = new Vector3d(at.x + radius * Math.Cos(a0), at.y + radius * Math.Sin(a0), z);
            var q = new Vector3d(at.x + radius * Math.Cos(a1), at.y + radius * Math.Sin(a1), z);
            to.Add(new HouseFacet(p, q, tip, new Vector3d(Math.Cos(am) * height, Math.Sin(am) * height, radius), part, shade * (i % 2 == 0 ? 1f : 0.86f)));
            to.Add(new HouseFacet(mid, q, p, new Vector3d(0, 0, -1), part, shade));
        }
    }

    /// <summary>A small square shaft with a spire and a knob: what crowns a buttress or a corner.</summary>
    public static void Pinnacle(List<HouseFacet> to, Vector2d at, double z, double size, double height, float shade = 1)
    {
        var f = new WallFrame(at, new Vector2d(1, 0), new Vector2d(0, -1));
        double shaft = height * 0.4;
        Block(to, f, -size / 2, size / 2, z, z + shaft, -size / 2, size / 2, HousePart.Stone, shade);
        Block(to, f, -size * 0.72, size * 0.72, z + shaft, z + shaft + size * 0.25, -size * 0.72, size * 0.72, HousePart.Stone, shade * 1.15f);
        Cone(to, at, z + shaft + size * 0.25, size * 0.7, height - shaft - size * 0.25, 4, HousePart.Stone, shade);
        Block(to, f, -size * 0.16, size * 0.16, z + height - size * 0.5, z + height - size * 0.2, -size * 0.16, size * 0.16, HousePart.Stone, shade * 1.2f);
    }

    /// <summary>A tower for the skyline: square shaft, tall lancets on each side, four pinnacles and a high spire.</summary>
    public static void Tower(List<HouseFacet> to, Vector2d at, double width, double shaft, double spire, float shade = 1)
    {
        double h = width / 2;
        var ring = new Vector2d[] { at + new Vector2d(-h, -h), at + new Vector2d(h, -h), at + new Vector2d(h, h), at + new Vector2d(-h, h) };
        for (int i = 0; i < 4; i++)
        {
            var f = WallFrame.Of(ring[i], ring[(i + 1) % 4]);
            Block(to, f, 0, width, 0, shaft, -0.2, 0, HousePart.Stone, shade);
            foreach (double u in new[] { width * 0.3, width * 0.7 })
                Window(to, f, u, shaft * 0.62, width * 0.2, shaft * 0.28, false, shade);
            Block(to, f, -0.2, width + 0.2, shaft * 0.56, shaft * 0.56 + 0.3, -0.2, 0.25, HousePart.Stone, shade * 1.15f);
            Block(to, f, -0.2, width + 0.2, shaft - 0.3, shaft, -0.2, 0.25, HousePart.Stone, shade * 1.15f);
            Buttress(to, f, 0.3, shaft * 0.9, width * 0.14, width * 0.16, shade);
            Buttress(to, f, width - 0.3, shaft * 0.9, width * 0.14, width * 0.16, shade);
            Pinnacle(to, ring[i], shaft, width * 0.16, spire * 0.45, shade);
        }
        Cone(to, at, shaft, width * 0.62, spire, 8, HousePart.RoofDark, shade, Math.PI / 8);
    }

    /// <summary>
    /// Courses of single blocks on the face of a wall, from the floor to <paramref name="height"/>: every block stands out by one to
    /// three centimetres behind a small bevel, the joints between them stay back, and here and there a corner is broken off. No
    /// block reaches into one of the <paramref name="openings"/> (u0, v0, u1, v1).
    /// </summary>
    public static void Ashlar(List<HouseFacet> to, WallFrame f, double length, double height, IReadOnlyList<(double U0, double V0, double U1, double V1)> openings, Random random, double course = 0.3, double block = 0.6, double share = 1)
    {
        const double joint = 0.018, bevel = 0.022;
        var n = new Vector3d(f.Out.x, f.Out.y, 0);
        var along = new Vector3d(f.Along.x, f.Along.y, 0);
        for (int row = 0; row * course < height - 0.05; row++)
        {
            double v0 = row * course + joint / 2, v1 = Math.Min(height, (row + 1) * course) - joint / 2;
            for (double start = -random.NextDouble() * block; start < length;)
            {
                double wide = block * (0.6 + 0.8 * random.NextDouble());
                var spans = new List<(double A, double B)> { (Math.Max(0, start) + joint / 2, Math.Min(length, start + wide) - joint / 2) };
                start += wide;
                foreach (var o in openings)
                    if (o.V0 < v1 && o.V1 > v0)
                        spans = spans.SelectMany(x => new[] { (x.A, Math.Min(x.B, o.U0)), (Math.Max(x.A, o.U1), x.B) }).ToList();
                foreach (var (a, b) in spans)
                {
                    if (b - a < 0.09 || v1 - v0 < 0.09) continue;
                    // the corners keep their stones
                    if (share < 1 && a > 0.05 && b < length - 0.05 && random.NextDouble() >= share) continue;
                    double proud = 0.01 + 0.02 * random.NextDouble();
                    float shade = (float)(0.82 + 0.34 * random.NextDouble());
                    var back = new List<Vector2d> { new(a, v0), new(b, v0), new(b, v1), new(a, v1) };
                    if (random.NextDouble() < 0.16)
                    {
                        // a broken corner: cut off
                        int c = random.Next(4);
                        double cut = Math.Min(b - a, v1 - v0) * (0.25 + 0.3 * random.NextDouble());
                        Vector2d here = back[c], prev = back[(c + 3) % 4], next = back[(c + 1) % 4];
                        back[c] = here + (prev - here).Normalized * cut;
                        back.Insert(c + 1, here + (next - here).Normalized * cut);
                    }
                    var mid = back.Aggregate(Vector2d.Zero, (sum, p) => sum + p) / back.Count;
                    var front = back.Select(p => p + new Vector2d(Math.Sign(mid.x - p.x) * Math.Min(bevel, Math.Abs(mid.x - p.x)), Math.Sign(mid.y - p.y) * Math.Min(bevel, Math.Abs(mid.y - p.y)))).ToList();
                    for (int i = 1; i + 1 < front.Count; i++)
                        to.Add(new HouseFacet(f.At(front[0].x, front[0].y, proud), f.At(front[i].x, front[i].y, proud), f.At(front[i + 1].x, front[i + 1].y, proud), n, HousePart.Stone, shade));
                    for (int i = 0; i < back.Count; i++)
                    {
                        int j = (i + 1) % back.Count;
                        var e = (back[j] - back[i]).Normalized;
                        var side = along * e.y + new Vector3d(0, 0, -e.x) + n;
                        Quad(to, f.At(back[i].x, back[i].y, 0), f.At(back[j].x, back[j].y, 0), f.At(front[j].x, front[j].y, proud), f.At(front[i].x, front[i].y, proud), side, HousePart.Stone, shade);
                    }
                }
            }
        }
    }

    /// <summary>
    /// A house of dressed stone on a floor plan: the roof from <see cref="HouseBuilder"/>, and on every outer wall that is at least a
    /// bay wide rows of pointed windows, a ledge at each storey and buttresses at the corners.
    /// </summary>
    public static BuiltBlock StoneHouse(HouseBlock block, StoneHouseStyle? style = null)
    {
        var s = style ?? new StoneHouseStyle();
        var plain = block with { Windows = false, Door = -1, HalfTimbered = false, Detail = null, Chimney = false };
        var house = HouseBuilder.Build(plain);
        // the plain house's timber frame, plaster and attic windows have no place on stone
        house.Facets.RemoveAll(x => x.Part is HousePart.Timber or HousePart.Glass or HousePart.DarkGlass);
        for (int i = 0; i < house.Facets.Count; i++)
            if (house.Facets[i].Part == HousePart.Wall) house.Facets[i] = house.Facets[i] with { Part = HousePart.Stone };

        var random = new Random(block.Seed);
        var ring = block.Outline;
        double top = block.WallHeight;
        for (int i = 0; i < ring.Length; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.Length];
            var f = WallFrame.Of(a, b);
            double len = a.Distance(b);
            for (double z = s.Storey; z < top - 0.5; z += s.Storey)
                Block(house.Facets, f, 0, len, z - 0.09, z + 0.09, 0, 0.12, HousePart.Stone, 1.14f);
            Block(house.Facets, f, -0.1, len + 0.1, top - 0.22, top, 0, 0.2, HousePart.Stone, 1.2f);
            // corbels carry the eaves ledge
            for (double u = 0.2; u < len - 0.1; u += 0.55)
                Block(house.Facets, f, u - 0.06, u + 0.06, top - 0.42, top - 0.22, 0, 0.14, HousePart.Stone, 1.05f);
            int bays = (int)Math.Floor(len / s.Bay);
            var openings = new List<(double, double, double, double)>();
            for (int k = 0; k < bays; k++)
            {
                double u = len * (k + 0.5) / bays;
                for (double z = 0; z + 2.2 < top; z += s.Storey)
                {
                    double sill = z + 0.85, high = Math.Min(s.Storey - 1.35, top - z - 1.3), half = s.WindowWidth / 2;
                    bool isLit = random.NextDouble() < s.LitWindows;
                    Window(house.Facets, f, u, sill, s.WindowWidth, high, isLit);
                    openings.Add((u - half - 0.16, sill - 0.13, u + half + 0.16, sill + Math.Max(high, s.WindowWidth) + 0.14));
                    if (s.Varied && !isLit) Close(house.Facets, f, u, sill, s.WindowWidth, high, random);
                }
            }
            if (s.Courses > 0)
            {
                Block(house.Facets, f, -0.08, len + 0.08, 0, 0.42, 0, 0.09, HousePart.Stone, 0.95f);
                Block(house.Facets, f, -0.1, len + 0.1, 0.42, 0.5, 0, 0.12, HousePart.Stone, 1.15f);
                openings.Add((-1, -1, len + 1, 0.5));
                for (double z = s.Storey; z < s.Courses; z += s.Storey) openings.Add((-1, z - 0.1, len + 1, z + 0.1));
                Ashlar(house.Facets, f, len, Math.Min(s.Courses, top - 0.45), openings, random, share: s.Protruding);
            }
            var before = (a - ring[(i + ring.Length - 1) % ring.Length]).Normalized;
            if (s.Buttresses && len > 1.5 && before.Dot(f.Along) < 0.85)
            {
                Buttress(house.Facets, f, 0.28, top - 0.3, 0.4, 0.5);
                Buttress(house.Facets, f, len - 0.28, top - 0.3, 0.4, 0.5);
                if (s.Pinnacles) Pinnacle(house.Facets, a + f.Along * 0.28, top, 0.3, 1.9);
            }
        }

        // a window in each gable, on the gable face, which stands out by the overhang
        if (house.GablesBuilt == block.Gables.Length)
            foreach (int i in block.Gables)
            {
                Vector2d a = ring[i], b = ring[(i + 1) % ring.Length];
                var f = WallFrame.Of(a, b);
                double len = a.Distance(b), rise = block.Slope * len / 2;
                if (rise < 2) continue;
                f = f with { Origin = f.Origin + f.Out * block.Overhang };
                Window(house.Facets, f, len / 2, top + rise * 0.14, Math.Min(0.75, len * 0.17), Math.Min(1.7, rise * 0.4), random.NextDouble() < s.LitWindows);
            }

        // chimneys stand on the roof, near the middle of the plan
        var box = new AxisAlignedBox2d(ring[0], 0);
        foreach (var p in ring) box.Contain(p);
        for (int k = 0; k < s.Chimneys; k++)
        {
            var at = new Vector2d(box.Min.x + box.Width * (k + 0.7) / (s.Chimneys + 0.4), box.Center.y + box.Height * 0.18);
            if (!house.Footprint.Contains(at)) continue;
            double to = house.Top + 0.6 + 0.5 * random.NextDouble();
            var f = new WallFrame(at, new Vector2d(1, 0), new Vector2d(0, -1));
            Block(house.Facets, f, -0.3, 0.3, top, to, -0.22, 0.22, HousePart.Stone, 0.92f);
            Block(house.Facets, f, -0.38, 0.38, to, to + 0.14, -0.3, 0.3, HousePart.Stone, 1.15f);
            foreach (double u in new[] { -0.14, 0.14 })
                Block(house.Facets, f, u - 0.07, u + 0.07, to + 0.14, to + 0.5, -0.07, 0.07, HousePart.RoofDark);
            house.ChimneyTop ??= new Vector3d(at.x, at.y, to + 0.5);
        }
        return house;
    }

    /// <summary>What became of some windows: walled up, one or two shutters before them, or boards nailed across.</summary>
    private static void Close(List<HouseFacet> to, WallFrame f, double u, double sill, double width, double height, Random random)
    {
        double half = width / 2, straight = Math.Max(0.3, height - width * 0.6);
        switch (random.Next(7))
        {
            case 0:
                for (double v = sill; v < sill + straight - 0.05; v += 0.2)
                    Block(to, f, u - half + 0.02, u + half - 0.02, v + 0.015, Math.Min(v + 0.2, sill + straight), 0, 0.095 + 0.02 * random.NextDouble(), HousePart.Stone, (float)(0.75 + 0.3 * random.NextDouble()));
                break;
            case 1:
                for (int side = random.Next(2) == 0 ? -1 : 1, k = 0; k < 1 + random.Next(2); k++, side = -side)
                {
                    double a = side < 0 ? u - half : u + 0.02;
                    Block(to, f, a, a + half - 0.02, sill, sill + straight, 0.13, 0.17, HousePart.Door);
                    foreach (double v in new[] { sill + 0.12, sill + straight - 0.2 }) Block(to, f, a, a + half - 0.02, v, v + 0.07, 0.17, 0.19, HousePart.Timber);
                }
                break;
            case 2:
                for (int k = 0; k < 3; k++)
                {
                    double v = sill + 0.12 + k * straight / 3, tilt = 0.16 * (random.NextDouble() - 0.5);
                    Extrude(to, f, new Vector2d[] { new(u - half - 0.08, v - tilt), new(u + half + 0.08, v + tilt), new(u + half + 0.08, v + tilt + 0.11), new(u - half - 0.08, v - tilt + 0.11) }, 0.13, 0.16, HousePart.Door);
                }
                break;
        }
    }

    private static void Quad(List<HouseFacet> to, Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d outward, HousePart part, float shade)
    {
        to.Add(new HouseFacet(a, b, c, outward, part, shade));
        to.Add(new HouseFacet(a, c, d, outward, part, shade));
    }
}
