using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The boiler cellar after docs/vigil/concepts/gothic/02-boiler-cellar.jpg, around the rules of <see cref="HoleRoom"/>: the boiler and the coal in the
/// north, a shaft with pipes and fog across the floor, niches along the walls. The thin wall and its pieces are drawn by <see cref="CutWallView"/>.
/// </summary>
public sealed partial class ChoirPlace
{
    private readonly HoleRoom? cellar;
    private const double CellarWall = 8.6, CellarSpring = 3.6, ShaftDeep = 3.0, BoilerX = 1.85, CoalX = 7.15;
    // along the west wall: y
    private static readonly Gloom.Lancet[] cellarWindows = { new(6.45, 0.60, 2.75, 3.85), new(2.0, 0.55, 2.85, 3.85), new(11.35, 0.45, 2.85, 3.75) };

    /// <summary>The floor on both sides of the gap.</summary>
    private static List<GeneralPolygon2d> CellarFloor() => new() { Rect(-0.35, -0.35, HoleRoom.Width + 0.35, HoleRoom.GapSouth), Rect(-0.35, HoleRoom.GapNorth, HoleRoom.Width + 0.35, HoleRoom.Depth + 0.35) };

    private void BuildCellar()
    {
        CellarWalls();
        CellarShaft();
        CellarNorth();
        CellarNiches();
        CellarSouth();
        foreach (var (skin, bin) in hall)
            Put(bin, skin switch
            {
                "plain" => stone, "glow" => glow, "outside" => Gloom.Outside(), "rib" => Surfaces.Of("wall-stone-plain", 0, cutaway: true),
                "step" => Surfaces.Of("floor-slabs-plain", 0.8f), "wall-stone" or "wall-stone-plain" => Surfaces.Of(skin, 0.12f), _ => Surfaces.Of(skin)
            });
        CellarAir();
        CellarStains();
        AddChild(cold);
    }

    private static readonly double[] westNiches = { 2.0, 6.45 }, eastNiches = { 2.1, 6.45 };
    private static GeneralPolygon2d Alcove(double middle) => Pointed(middle, 0.95, 0.02, 0.85);

    private void CellarWalls()
    {
        double w = HoleRoom.Width, d = HoleRoom.Depth;
        const double bare = -0.55;
        Vector2d inWest = new(1, 0), inEast = new(-1, 0), south = new(0, -1);
        var west = On(new(0, 0), new(0, d), inWest);
        Skin(new(0, 0), new(0, d), inWest, Rect(-4.5, -0.3, d + 0.2, CellarWall), cellarWindows.Select(Opening).Concat(westNiches.Select(Alcove)).ToList(), Gloom.Stone, thick: 0.95, blocks: 0.16, bareFrom: bare);
        foreach (var l in cellarWindows) Sill(west, l, inWest);
        Skin(new(w, d), new(w, 0), inEast, Rect(-0.2, -0.3, d + 4.5, CellarWall), eastNiches.Select(y => Alcove(d - y)).ToList(), Gloom.Stone, thick: 0.95, blocks: 0.16, bareFrom: bare);
        // north: the boiler's arch, the way out, the coal
        Skin(new(0, d), new(w, d), south, Rect(-0.2, -0.3, w + 0.2, CellarWall), new[] { Pointed(BoilerX, 1.32, 0, 2.5), Pointed(HoleRoom.Door.x, 0.80, 0, 1.45), Pointed(CoalX, 1.32, 0, 1.0) }, Gloom.Stone, thick: 0.6, blocks: 0.16, bareFrom: bare);
        // the shaft goes down between the same walls
        double g0 = HoleRoom.GapSouth, g1 = HoleRoom.GapNorth;
        Skin(new(0, 0), new(0, d), inWest, Rect(g0 - 0.1, -ShaftDeep, g1 + 0.1, -0.3), Array.Empty<GeneralPolygon2d>(), Shade(Gloom.Stone, 0.8), bareFrom: bare);
        Skin(new(w, d), new(w, 0), inEast, Rect(d - g1 - 0.1, -ShaftDeep, d - g0 + 0.1, -0.3), Array.Empty<GeneralPolygon2d>(), Shade(Gloom.Stone, 0.8), bareFrom: bare);
        Skin(new(0, g1), new(w, g1), south, Rect(0, -ShaftDeep, w, -0.28), Array.Empty<GeneralPolygon2d>(), Shade(Gloom.Stone, 0.62), blocks: 0.3, bareFrom: bare);
        Skin(new(w, g0), new(0, g0), new(0, 1), Rect(0, -ShaftDeep, w, -0.28), Array.Empty<GeneralPolygon2d>(), Shade(Gloom.Stone, 0.7), bareFrom: bare);

        foreach (double y in new[] { HoleRoom.WallY, HoleRoom.GapSouth - 0.55, HoleRoom.Depth - 0.35 })
        {
            WallPier(new(0, y), inWest, 0, CellarSpring - 0.32, 0.24);
            WallPier(new(w, y), inEast, 0, CellarSpring - 0.32, 0.24);
        }
        var bin = Of("rib");
        var dark = Shade(Gloom.Carved, 0.84);
        foreach (double y in new[] { HoleRoom.GapSouth - 0.55, HoleRoom.Depth - 0.35 }) Rib(bin, new(0.05, y), new(w - 0.05, y), CellarSpring, 3.2, 0.26, 0.34, dark, 7.4);
        double[] along = { 0.0, HoleRoom.WallY, HoleRoom.GapSouth - 0.55, HoleRoom.Depth - 0.35 };
        foreach (double x in new[] { 0.10, w - 0.10 })
            for (int i = 0; i + 1 < along.Length; i++) Rib(bin, new(x, along[i]), new(x, along[i + 1]), CellarSpring, 2.4, 0.22, 0.30, dark, CellarWall);
    }

    /// <summary>What runs through the shaft: pipes from wall to wall and, far down, the fog that the machine leaves.</summary>
    private void CellarShaft()
    {
        double w = HoleRoom.Width, g0 = HoleRoom.GapSouth, g1 = HoleRoom.GapNorth;
        var brass = Of("brass");
        Pipe(brass, 0.12, new(-0.1, g1 - 0.24, -0.62), new(w + 0.1, g1 - 0.24, -0.62));
        Pipe(brass, 0.08, new(-0.1, g1 - 0.18, -0.95), new(3.2, g1 - 0.18, -0.95), new(3.2, g1 - 0.18, -2.9));
        Pipe(brass, 0.08, new(w + 0.1, g1 - 0.18, -1.0), new(6.4, g1 - 0.18, -1.0), new(6.4, g1 - 0.18, -2.9));
        Fill("wall-stone", p => new(p.x, p.y, p.z), Rect(-0.2, g0 - 0.1, w + 0.2, g1 + 0.1), -ShaftDeep, Shade(Gloom.Stone, 0.4));
        // a broken iron rim: once a grating lay here
        var iron = Of("iron");
        foreach (var (y, z) in new[] { (g0 - 0.03, 0.0), (g1 + 0.03, 0.0) })
            foreach (var (x0, x1) in new[] { (0.02, 2.7), (2.74, 5.1), (5.14, w - 0.02) })
                StoneMason.Block(iron, Rect(x0, y - 0.05, x1, y + 0.05), -0.05, 0.085 + z, DarkIron, Carved(0.3, 0.010, 0), mark++);
        for (int i = 0; i < 13; i++)
        {
            double x = 0.4 + i * 0.68 + 0.1 * rng.NextDouble(), left = 0.10 + 0.22 * rng.NextDouble();
            bool far = rng.NextDouble() < 0.5;
            Vector3d a = far ? new(x, g1, 0.02) : new(x, g0, 0.02), b = a + new Vector3d(0.05 * (rng.NextDouble() - 0.5), far ? -left : left, -0.10 * rng.NextDouble());
            Bar(iron, a, b, 0.016, DarkIron);
        }
    }

    private void CellarNorth()
    {
        double d = HoleRoom.Depth, back = d + 2.1;
        Vector2d south = new(0, -1);
        // behind the two large arches
        foreach (var (x0, x1) in new[] { (-1.6, 3.6), (5.4, 10.6) })
            Skin(new(0, back), new(9, back), south, Rect(x0, -0.1, x1, 5.4), Array.Empty<GeneralPolygon2d>(), Shade(Gloom.Stone, 0.75), blocks: 0.2, bareFrom: -0.5);
        var ground = Of("step");
        foreach (var (x0, x1) in new[] { (BoilerX - 1.35, BoilerX + 1.35), (HoleRoom.Door.x - 0.85, HoleRoom.Door.x + 0.85), (CoalX - 1.35, CoalX + 1.35) })
            StoneMason.Block(ground, Rect(x0, d + 0.10, x1, back + 0.2), -0.2, 0.05, Shade(Gloom.Slab, 0.75), Carved(0.2, 0.02, 0.006), mark++);
        // the way out: steps that lead up into the fog's light
        for (int i = 0; i < 5; i++) StoneMason.Block(ground, Rect(HoleRoom.Door.x - 0.82, d + 0.55 + 0.30 * i, HoleRoom.Door.x + 0.82, back + 1.2), 0, 0.05 + 0.17 * (i + 1), Vary(Shade(Gloom.Slab, 0.9), 0.06), Carved(0.12, 0.025, 0.006), mark++);
        Pane(On(new(0, back + 0.4), new(9, back + 0.4), south), Rect(HoleRoom.Door.x - 1.2, 0.6, HoleRoom.Door.x + 1.2, 3.4), 0, south, 0.8f);

        Boiler(new(BoilerX, d + 1.12));
        Coal(new(CoalX - 0.2, d + 1.05), 1.15, 0.85, 220);
        Crate(new(CoalX + 0.78, d + 0.55), 0.50, 0.12);
        var brass = Of("brass");
        var place = On(new(0, d), new(9, d), south);
        Cog(place, new(3.42, 2.95), 0.40, 12);
        Cog(place, new(3.95, 3.42), 0.28, 9, 0.08);
        Cog(place, new(5.62, 3.10), 0.34, 11);
        Pipe(brass, 0.08, new(5.62, d - 0.18, 0.05), new(5.62, d - 0.18, 2.5), new(7.15, d - 0.18, 2.5), new(7.15, d - 0.18, 5.8));
        Wheel(new(5.62, d - 0.34, 1.35), new(0, -1, 0), 0.16);
        Pipe(brass, 0.07, new(3.38, d - 0.17, 0.05), new(3.38, d - 0.17, 2.3));
    }

    /// <summary>A copper boiler with riveted bands, a fire door that glows in the colour of the fog, a gauge and pipes up into the vault.</summary>
    private void Boiler(Vector2d at)
    {
        var brass = Of("brass");
        var copper = new Color(0.56f, 0.44f, 0.38f);
        Vector3d P(double z) => new(at.x, at.y, z);
        foreach (var (z0, z1, r0, r1) in new[] { (0.0, 0.16, 1.0, 1.0), (0.16, 0.30, 1.0, 0.86), (0.30, 2.05, 0.84, 0.84), (2.05, 2.35, 0.84, 0.72), (2.35, 2.58, 0.72, 0.46), (2.58, 2.70, 0.46, 0.30), (2.70, 6.4, 0.24, 0.22) })
            Hunter3D.Ring(brass, P(z0), P(z1), r0, r1, Vary(copper, 0.04), 24);
        foreach (double z in new[] { 0.34, 0.98, 1.62, 2.02 })
        {
            Hunter3D.Ring(brass, P(z - 0.035), P(z + 0.035), 0.875, 0.875, Clean, 24);
            for (int i = 0; i < 24; i++)
            {
                double a = Math.PI * (1 + (i + 0.5) / 24);
                var o = new Vector3d(Math.Cos(a), Math.Sin(a), 0);
                Hunter3D.Ring(brass, P(z) + o * 0.87, P(z) + o * 0.897, 0.017, 0.010, Clean, 5);
            }
        }
        // the fire door
        var front = On(new(at.x - 1, at.y - 0.86), new(at.x + 1, at.y - 0.86), new(0, -1));
        Hunter3D.Ring(Of("iron"), front(new(1, 0.68, -0.10)), front(new(1, 0.68, 0.06)), 0.33, 0.31, DarkIron, 16);
        foreach (var t in Triangulate(Disc(new(1, 0.68), 0.25, 16))!.Triangles)
        {
            var m = Triangulate(Disc(new(1, 0.68), 0.25, 16))!;
            Vector3d Q(int i) => front(new(m.Positions[i].x, m.Positions[i].y, 0.066));
            Of("glow").Tri(Q(t.a), Q(t.b), Q(t.c), new(0, -1, 0), new Color(0.62f, 0.86f, 0.26f));
        }
        for (int i = -2; i <= 2; i++) Bar(Of("iron"), front(new(1 + i * 0.095, 0.68 - Math.Sqrt(0.066 - 0.009 * i * i), 0.085)), front(new(1 + i * 0.095, 0.68 + Math.Sqrt(0.066 - 0.009 * i * i), 0.085)), 0.014, DarkIron);
        // the gauge
        Hunter3D.Ring(brass, front(new(1.05, 1.80, -0.06)), front(new(1.05, 1.80, 0.07)), 0.13, 0.12, Clean, 14);
        Hunter3D.Ring(Of("plain"), front(new(1.05, 1.80, 0.071)), front(new(1.05, 1.80, 0.074)), 0.10, 0.10, new Color(0.75f, 0.72f, 0.60f), 14);
        Bar(Of("plain"), front(new(1.05, 1.80, 0.08)), front(new(1.11, 1.85, 0.08)), 0.007, new Color(0.08f, 0.06f, 0.05f));
        foreach (int s in new[] { -1, 1 })
        {
            Pipe(brass, 0.10, new(at.x + s * 0.80, at.y - 0.55, 1.30), new(at.x + s * 1.10, at.y - 0.55, 1.30), new(at.x + s * 1.10, at.y - 0.55, 0.0));
            Pipe(brass, 0.075, new(at.x + s * 0.42, at.y - 0.2, 2.40), new(at.x + s * 0.42, at.y - 0.2, 6.2));
        }
        Wheel(new(at.x - 1.10, at.y - 0.72, 0.85), new(0, -1, 0), 0.14);
        var wall0 = On(new(at.x - 1, at.y - 0.92), new(at.x + 1, at.y - 0.92), new(0, -1));
        Cog(wall0, new(0.36, 1.42), 0.30, 11, 0.02);
        Cog(wall0, new(0.72, 1.18), 0.16, 8, 0.03);
    }

    /// <summary>A heap of coal.</summary>
    private void Coal(Vector2d at, double wide, double high, int count)
    {
        var bin = Of("wall-stone-plain");
        for (int i = 0; i < count; i++)
        {
            double r = Math.Sqrt(rng.NextDouble()), a = rng.NextDouble() * 2 * Math.PI, s = 0.05 + 0.08 * rng.NextDouble();
            var p = at + new Vector2d(Math.Cos(a) * wide, Math.Sin(a) * wide * 0.7) * r;
            double z = 0.05 + high * (1 - r) * (0.75 + 0.25 * rng.NextDouble());
            StoneMason.Block(bin, Disc(p, s, 5, rng.NextDouble() * 6), z - s * 1.5, z + s * 0.6, Vary(new Color(0.17f, 0.165f, 0.185f), 0.25), new StoneMason.Cut { Bevel = s * 0.35, Relief = 0, MaxArea = 1, Tilt = 0.9 }, mark++);
        }
    }

    private void Crate(Vector2d at, double size, double turn, double foot = 0.05)
    {
        var wood = Of("wood-dark-plain");
        double c = Math.Cos(turn), s = Math.Sin(turn);
        Vector3d Set(Vector3d p) => new(at.x + c * p.x - s * p.y, at.y + s * p.x + c * p.y, foot + p.z);
        double h = size / 2;
        void Box(double x0, double y0, double x1, double y1, double z0, double z1, double shade) => StoneMason.Block(wood, Rect(x0, y0, x1, y1), z0, z1, Vary(new Color(0.55f, 0.51f, 0.46f), 0.08) * (float)shade, new StoneMason.Cut { Bevel = 0.008, Relief = 0.002, MaxArea = 0.2, AllSides = true, Place = Set }, mark++);
        for (int i = 0; i < 4; i++) Box(-h + 0.02, -h + 0.02 + i * (size - 0.04) / 4 + 0.004, h - 0.02, -h + 0.02 + (i + 1) * (size - 0.04) / 4 - 0.004, size - 0.04, size - 0.012, 1);
        for (int i = 0; i < 4; i++) Box(-h + 0.02, -h + 0.02, h - 0.02, h - 0.02, 0.01 + i * (size - 0.05) / 4, 0.002 + (i + 1) * (size - 0.05) / 4, 0.8);
        foreach (int a in new[] { -1, 1 })
            foreach (int b in new[] { -1, 1 }) Box(a * h - 0.035, b * h - 0.035, a * h + 0.035, b * h + 0.035, 0, size, 1.1);
        foreach (int b in new[] { -1, 1 })
        {
            Box(-h, b * h - 0.025, h, b * h + 0.025, 0.0, 0.07, 1.1);
            Box(-h, b * h - 0.025, h, b * h + 0.025, size - 0.07, size, 1.1);
            Box(b * h - 0.025, -h, b * h + 0.025, h, size - 0.07, size, 1.1);
        }
    }

    private void CellarNiches()
    {
        double w = HoleRoom.Width, d = HoleRoom.Depth;
        var west = On(new(0, 0), new(0, d), new(1, 0));
        var eastward = On(new(w, d), new(w, 0), new(-1, 0));
        foreach (double y in westNiches) Fill("wall-stone", west, Alcove(y), -0.94, Shade(Gloom.Stone, 0.7));
        foreach (double y in eastNiches) Fill("wall-stone", eastward, Alcove(d - y), -0.94, Shade(Gloom.Stone, 0.7));
        Coal(new(-0.55, 6.45), 0.75, 0.55, 90);
        Crate(new(-0.42, 1.65), 0.52, 0.1);
        Crate(new(-0.48, 2.36), 0.44, -0.2);
        Crate(new(-0.45, 1.70), 0.34, 0.5, 0.58);
        // a coffin of an earlier time, long before the boiler
        Coffin(eastward, d - 6.45, new(-1, 0));
        Crate(new(w + 0.45, 2.45), 0.50, 0.15);
        Coal(new(w + 0.50, 1.65), 0.50, 0.35, 60);
        var brass = Of("brass");
        Pipe(brass, 0.09, new(w - 0.20, 3.3, 0.05), new(w - 0.20, 3.3, 2.45), new(w - 0.20, 7.7, 2.45), new(w - 0.20, 7.7, 5.8));
        Pipe(brass, 0.07, new(w - 0.18, 5.1, 2.45), new(w - 0.18, 5.1, 0.05));
        Wheel(new(w - 0.36, 5.1, 1.35), new(-1, 0, 0), 0.17);
        Cog(eastward, new(d - 11.1, 2.35), 0.52, 15);
        Cog(eastward, new(d - 11.75, 1.80), 0.30, 10, 0.08);
        Pipe(brass, 0.09, new(0.20, 10.5, 0.05), new(0.20, 10.5, 2.0), new(0.20, 12.0, 2.0), new(0.20, 12.0, 0.05));
        Pipe(brass, 0.08, new(0.19, 5.0, 0.05), new(0.19, 5.0, 2.30), new(0.19, 7.75, 2.30), new(0.19, 7.75, 0.05));
        // the dead burn here too, not only in the boiler
        Candles(new(-0.10, 1.05, 0.05), 3, 1.2f, 3.0f);
        Candles(new(w + 0.30, 7.20, 0.05), 3, 1.2f, 2.8f);
        foreach (double x in new[] { 1.5, 7.5 }) Candles(new(x, -0.23, 0.20), 3, 1.0f, 4.2f);
        // chips along the walls
        for (int i = 0; i < 260; i++)
        {
            bool side = rng.NextDouble() < 0.5;
            double y = d * rng.NextDouble(), s = 0.02 + 0.09 * Math.Pow(rng.NextDouble(), 3), x = 0.05 + 0.28 * rng.NextDouble() * rng.NextDouble();
            if (HoleRoom.Over(new(4, y)) || Math.Abs(y - HoleRoom.WallY) < 0.2) continue;
            StoneMason.Block(Of("wall-stone-plain"), Disc(new(side ? x : w - x, y), s, 5, rng.NextDouble() * 6), 0, 0.06 + s * (0.6 + 0.8 * rng.NextDouble()), Vary(i % 4 == 0 ? new Color(0.2f, 0.2f, 0.22f) : Gloom.Carved, 0.2), new StoneMason.Cut { Bevel = s * 0.3, Relief = 0, MaxArea = 1, Tilt = 0.6 }, mark++);
        }
    }

    /// <summary>The side of the camera: a low kerb and wet paving in front of it.</summary>
    private void CellarSouth()
    {
        for (int i = 0; i < 6; i++)
            StoneMason.Block(Of("wall-stone-plain"), Rect(i * 1.5 + 0.006, -0.42, i * 1.5 + 1.494, -0.04), -0.3, 0.20, Vary(Gloom.Stone, 0.08), Carved(0.1, 0.04, 0.012), mark++);
        for (int row = 0; row < 5; row++)
        {
            double y1 = -0.44 - row * 1.12;
            for (double x = -0.2 + row % 2 * 0.8 - 0.8; x < HoleRoom.Width + 0.2; x += 1.55)
                StoneMason.Block(Of("step"), Rect(x + 0.008, y1 - 1.11, x + 1.542, y1), -0.3, 0.06 + 0.02 * rng.NextDouble(), Vary(Shade(Gloom.Slab, 0.9), 0.10), Carved(0.2, 0.025, 0.008), mark++);
        }
    }

    private void CellarAir()
    {
        double w = HoleRoom.Width, d = HoleRoom.Depth, gap = (HoleRoom.GapSouth + HoleRoom.GapNorth) / 2;
        AddChild(Gloom.Shafts(0, cellarWindows, new(0.72, -0.12, -0.60), 6.0, 0.8f));
        // fog stands in the shaft and before the boiler
        AddChild(Gloom.Roll(new(2.2, gap, -1.1), 2.6, 1.0, 1.6f));
        AddChild(Gloom.Roll(new(6.8, gap, -1.1), 2.6, 1.0, 1.6f));
        AddChild(Gloom.Roll(new(BoilerX, d + 0.2, 0.1), 2.6, 1.2, 1.1f));
        AddChild(Gloom.Roll(new(HoleRoom.Door.x, d + 0.9, 0.3), 2.0, 1.6, 1.2f));
        AddChild(Gloom.Dusk(new(5, -6, 7)));
        foreach (double x in new[] { 1.6, 4.5, 7.4 }) AddChild(Gloom.Seep(new(x, gap, -1.9), 1.5f, 2.6f));
        AddChild(Gloom.Seep(new(BoilerX, d - 0.25, 0.75), 1.8f, 2.8f));
        AddChild(Gloom.Seep(new(HoleRoom.Door.x, d + 0.5, 1.5), 2.0f, 3.4f));
        AddChild(Gloom.Seep(new(CoalX, d + 0.3, 2.0), 0.9f, 2.8f));
        AddChild(Gloom.Seep(new(0.7, 6.45, 3.0), 1.7f, 4.0f));
        AddChild(Gloom.Seep(new(0.7, 2.0, 3.0), 1.7f, 4.0f));
        AddChild(Gloom.Seep(new(w - 0.8, 6.4, 1.8), 0.7f, 3.0f));
        AddChild(Gloom.Seep(new(w - 0.8, 2.2, 1.8), 0.7f, 3.0f));
        AddChild(Picture.Dust(new CpuParticles3D
        {
            Amount = 120, Lifetime = 9, Preprocess = 9, Position = MeshBin.ToGodot(new Vector3d(4.5, 6.3, 2.0)), EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(4.3f, 1.9f, 6),
            Gravity = new Vector3(0.012f, -0.008f, 0), InitialVelocityMin = 0.02f, InitialVelocityMax = 0.10f, Direction = new Vector3(1, 0.3f, 0.2f), Spread = 90,
            Mesh = new QuadMesh { Size = new Vector2(0.011f, 0.011f) },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(Gloom.FogBright, 0.35f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));
    }

    private void CellarStains()
    {
        Vector3d up = new(0, 0, 1), south = new(0, -1, 0), inWest = new(1, 0, 0), inEast = new(-1, 0, 0);
        double w = HoleRoom.Width, d = HoleRoom.Depth;
        foreach (var l in cellarWindows) Stains.Lay(this, "lime-streaks", new(0, l.Middle, l.Foot - 0.6), inWest, up, 1.3, 1.3, 0.35);
        Stains.Lay(this, "moss-corner", new(0, 3.5, 0.65), inWest, up, 1.5, 1.4, 0.8);
        Stains.Lay(this, "moss-corner", new(w, 8.0, 0.65), inEast, up, 1.5, 1.4, 0.8);
        Stains.Lay(this, "soot-torch", new(BoilerX, d, 4.6), south, up, 2.4, 2.2, 0.7);
        Stains.Lay(this, "cracks-stone", new(w, 4.9, 3.4), inEast, up, 2.0, 2.0, 0.7);
    }
}
