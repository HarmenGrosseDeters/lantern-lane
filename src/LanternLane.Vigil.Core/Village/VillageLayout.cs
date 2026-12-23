using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Village;

public enum VillagePlace { Well, Yard, Churchyard }

/// <summary>One plan standing in the lane: where, how turned (degrees, counter-clockwise), and what the builder made of it.</summary>
public sealed class VillageHouse
{
    public string Name { get; init; } = "";
    public string Plan { get; init; } = "";
    public Vector2d At { get; init; }
    public double Turn { get; init; }
    public HouseBlock[] Blocks { get; init; } = Array.Empty<HouseBlock>();
    public BuiltBlock[] Built { get; init; } = Array.Empty<BuiltBlock>();
    /// <summary>The footprint of every block in the lane (turned and moved), counter-clockwise. These are the obstacles of the rules.</summary>
    public Vector2d[][] Footprints { get; init; } = Array.Empty<Vector2d[]>();
    /// <summary>The middle of every door, a metre in front of it, in the lane.</summary>
    public Vector2d[] Doors { get; init; } = Array.Empty<Vector2d>();
}

/// <summary>A plan the roof builder did not accept whole. It was built with the simpler roof it chose; the plan is kept for the library.</summary>
public sealed record VillageRefusal(string House, int Block, HouseRoof Used, string Reason, Vector2d[] Outline, double WallHeight, double Slope, int[] Gables);

public sealed record VillagePlaceDef(VillagePlace Id, string Name, AxisAlignedBox2d Bounds, Vector2d Enter, Vector2d Focus);

/// <summary>
/// The village lane of Vigil: about 70 x 25 m, a well, the yard of a U-shaped manor and a churchyard with the chapel door at its end.
/// x runs east, y north, the camera looks from the south. Houses stand to the north, east and west only; to the south there is a kerb of
/// at most 0.5 m. Every footprint is an obstacle of the rules, so the shadow of a house is exact. The outer boundary of the rules runs
/// inside the houses wherever a house stands, so a house is the wall and no sliver of floor is left behind it.
/// </summary>
public sealed class VillageLayout
{
    public const double KerbHeight = 0.45;
    public const double LaneWidth = 4.6;
    public const double AgentRadius = 0.48;

    public Polygon2d Outer { get; private set; } = null!;
    public IReadOnlyList<VillageHouse> Houses { get; private set; } = Array.Empty<VillageHouse>();
    public IReadOnlyList<VillageRefusal> Refusals { get; private set; } = Array.Empty<VillageRefusal>();
    public IReadOnlyList<LevelObstacle> Obstacles { get; private set; } = Array.Empty<LevelObstacle>();
    public IReadOnlyList<VillagePlaceDef> Places { get; private set; } = Array.Empty<VillagePlaceDef>();
    public IReadOnlyList<(string Name, Vector2d Place, double Height)> Props { get; private set; } = Array.Empty<(string, Vector2d, double)>();
    /// <summary>Where the lane narrows: the two stretches of 4 to 5 m between the places (west end, east end, south edge at the ends, north edge at the ends).</summary>
    public IReadOnlyList<(Vector2d SouthA, Vector2d SouthB, Vector2d NorthA, Vector2d NorthB)> Narrows { get; private set; } = Array.Empty<(Vector2d, Vector2d, Vector2d, Vector2d)>();
    /// <summary>Stretches of the outer boundary that are a kerb (at most 0.5 m high), the rest of it is wall.</summary>
    public IReadOnlyList<(Vector2d A, Vector2d B)> Kerbs { get; private set; } = Array.Empty<(Vector2d, Vector2d)>();
    public Vector2d Start { get; private set; }
    public Vector2d ChapelDoor { get; private set; }
    public VigilLevelGeometry Level { get; private set; } = null!;

    private static Vector2d[] Ring(params double[] c) => Enumerable.Range(0, c.Length / 2).Select(i => new Vector2d(c[2 * i], c[2 * i + 1])).ToArray();

    private static Vector2d[] Box(double w, double d) => Ring(-w / 2, -d / 2, w / 2, -d / 2, w / 2, d / 2, -w / 2, d / 2);

    /// <summary>The plans of the village: the first six of the library, two of its own, and the manor made wider.</summary>
    public static IReadOnlyList<(string Name, HouseBlock[] Blocks)> Plans { get; } = MakePlans();

    private static IReadOnlyList<(string, HouseBlock[])> MakePlans()
    {
        HouseBlock[] Lib(string n) => HousePlans.All.First(h => h.Name == n).Blocks;
        var manor = Lib("manor")[0];
        var wide = manor with { Outline = manor.Outline.Select(p => new Vector2d(p.x * 1.56, p.y * 1.25)).ToArray() };
        return new (string, HouseBlock[])[]
        {
            ("cottage", Lib("cottage")),
            ("farmhouse", Lib("farmhouse")),
            ("chapel", Lib("chapel")),
            ("manor", new[] { wide }),
            ("rowhouse", new[] { new HouseBlock(Box(8.4, 11)) { Gables = new[] { 0, 2 }, Door = 0, Chimney = true, WallHeight = 4.4, Slope = 0.85 } }),
            ("shop", new[] { new HouseBlock(Box(9.2, 6.4)) { Gables = new[] { 1, 3 }, Door = 0, WallHeight = 3.4, Slope = 1.0 } })
        };
    }

    /// <summary>A house of the village: the plan, the middle of it in the lane, and the turn in degrees.</summary>
    private sealed record Spec(string Name, string Plan, double X, double Y, double Turn);

    private static readonly Spec[] Specs =
    {
        // the well: houses to the north and to the west
        new("farm", "farmhouse", 8.0, 18.6, 2),
        new("lowcot", "cottage", 16.9, 17.0, -6),
        new("westcot", "cottage", 2.2, 14.4, 90),
        // the first narrow place: a tall house to the north of the lane
        new("tall1", "rowhouse", 24.6, 17.8, -3),
        // the yard of the manor
        new("manor", "manor", 38.8, 15.0, 1.5),
        // the second narrow place and the chapel
        new("tall2", "rowhouse", 53.1, 14.6, 3),
        new("chapel", "chapel", 64.3, 20.2, 88)
    };

    public static VillageLayout Create()
    {
        var v = new VillageLayout();
        v.Build();
        return v;
    }

    private static Vector2d Turn(Vector2d p, double deg, Vector2d at)
    {
        double a = deg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return new Vector2d(p.x * c - p.y * s + at.x, p.x * s + p.y * c + at.y);
    }

    private void Build()
    {
        var houses = new List<VillageHouse>();
        var refusals = new List<VillageRefusal>();
        foreach (var s in Specs)
        {
            var blocks = Plans.First(p => p.Name == s.Plan).Blocks;
            var at = new Vector2d(s.X, s.Y);
            var built = blocks.Select(b => HouseBuilder.Build(b)).ToArray();
            for (int i = 0; i < blocks.Length; i++)
                if (built[i].Roof != HouseRoof.Full || built[i].Refusal != "")
                    refusals.Add(new VillageRefusal(s.Name + "/" + s.Plan, i, built[i].Roof, built[i].Refusal, blocks[i].Outline, blocks[i].WallHeight, blocks[i].Slope, blocks[i].Gables));
            var feet = blocks.Select(b => b.Outline.Select(p => Turn(p, s.Turn, at)).ToArray()).ToArray();
            var doors = new List<Vector2d>();
            for (int i = 0; i < blocks.Length; i++)
            {
                var b = blocks[i];
                if (b.Door < 0) continue;
                Vector2d a = b.Outline[b.Door], c = b.Outline[(b.Door + 1) % b.Outline.Length];
                var d = (c - a).Normalized;
                doors.Add(Turn((a + c) / 2 + new Vector2d(d.y, -d.x) * 1.0, s.Turn, at));
            }
            houses.Add(new VillageHouse { Name = s.Name, Plan = s.Plan, At = at, Turn = s.Turn, Blocks = blocks, Built = built, Footprints = feet, Doors = doors.ToArray() });
        }
        Houses = houses;
        Refusals = refusals;

        BuildOuter();
        BuildObstacles();
        var obstacles = Obstacles.ToList();
        Level = new VigilLevelGeometry(Outer, obstacles, AgentRadius);
        Start = new Vector2d(2.6, 4.0);
        var chapel = houses.First(h => h.Name == "chapel");
        ChapelDoor = chapel.Doors.First();
        Places = new[]
        {
            new VillagePlaceDef(VillagePlace.Well, "Am Brunnen", new AxisAlignedBox2d(0, 0, 19, 15), new Vector2d(2.6, 4.0), new Vector2d(9.0, 8.0)),
            new VillagePlaceDef(VillagePlace.Yard, "Der Hof", new AxisAlignedBox2d(29, 0, 50, 15), new Vector2d(31.0, 7.0), new Vector2d(39.0, 8.0)),
            new VillagePlaceDef(VillagePlace.Churchyard, "Der Kirchhof", new AxisAlignedBox2d(58.3, 0, 69.6, 13), new Vector2d(59.5, 6.0), new Vector2d(64.0, 7.0))
        };
    }

    private VillageHouse House(string n) => Houses.First(h => h.Name == n);

    /// <summary>The line a house shows to the lane on its south, as two points (the first block, the edge of the door).</summary>
    private static (Vector2d A, Vector2d B) SouthFace(VillageHouse h)
    {
        var ring = h.Footprints[0];
        int n = ring.Length, best = 0;
        double low = double.MaxValue;
        for (int i = 0; i < n; i++)
        {
            double y = (ring[i].y + ring[(i + 1) % n].y) / 2;
            if (y < low) { low = y; best = i; }
        }
        return (ring[best], ring[(best + 1) % n]);
    }

    private static double YAt(Vector2d a, Vector2d b, double x) => a.y + (b.y - a.y) * (x - a.x) / (b.x - a.x);

    private void BuildOuter()
    {
        // the two narrow stretches are cut by the south face of the tall houses: the lane is LaneWidth wide, below it there is only a kerb
        var f1 = SouthFace(House("tall1"));
        var f2 = SouthFace(House("tall2"));
        var narrows = new List<(Vector2d, Vector2d, Vector2d, Vector2d)>();
        const double x1a = 20.4, x1b = 28.8, x2a = 49.0, x2b = 57.4;
        double lift1 = LaneWidth / Math.Cos(Math.Atan2(f1.B.y - f1.A.y, f1.B.x - f1.A.x));
        double lift2 = LaneWidth / Math.Cos(Math.Atan2(f2.B.y - f2.A.y, f2.B.x - f2.A.x));
        Vector2d S(Vector2d a, Vector2d b, double x, double lift) => new(x, YAt(a, b, x) - lift);
        Vector2d N(Vector2d a, Vector2d b, double x) => new(x, YAt(a, b, x));
        Vector2d s1a = S(f1.A, f1.B, x1a, lift1), s1b = S(f1.A, f1.B, x1b, lift1), s2a = S(f2.A, f2.B, x2a, lift2), s2b = S(f2.A, f2.B, x2b, lift2);
        narrows.Add((s1a, s1b, N(f1.A, f1.B, x1a), N(f1.A, f1.B, x1b)));
        narrows.Add((s2a, s2b, N(f2.A, f2.B, x2a), N(f2.A, f2.B, x2b)));
        Narrows = narrows;

        // counter-clockwise from the south west. The north and east edges run inside houses where a house stands (a test checks it),
        // everywhere else they are a high wall. Only the south has notches: the kerb at the two narrow stretches.
        var p = new List<Vector2d>
        {
            new(0, 0),
            new(x1a, 0), s1a, s1b, new(x1b, 0),
            new(x2a, 0), s2a, s2b, new(x2b, 0),
            new(69.6, 0),
            new(69.6, 18.4),
            new(0, 18.4)
        };
        var clean = new List<Vector2d>();
        foreach (var q in p) if (clean.Count == 0 || (q - clean[^1]).LengthSquared > 1e-9) clean.Add(q);
        Outer = new Polygon2d(clean);
        if (Outer.SignedArea < 0) Outer.Reverse();
        Kerbs = new (Vector2d, Vector2d)[]
        {
            (new Vector2d(0, 0), new Vector2d(x1a, 0)),
            (new Vector2d(x1a, 0), s1a), (s1a, s1b), (s1b, new Vector2d(x1b, 0)),
            (new Vector2d(x1b, 0), new Vector2d(x2a, 0)),
            (new Vector2d(x2a, 0), s2a), (s2a, s2b), (s2b, new Vector2d(x2b, 0)),
            (new Vector2d(x2b, 0), new Vector2d(69.6, 0))
        };
    }

    private static GeneralPolygon2d Gp(IEnumerable<Vector2d> r) => new(new Polygon2d(r));

    private static Vector2d[] Disc(Vector2d c, double r, int n)
        => Enumerable.Range(0, n).Select(i => c + new Vector2d(Math.Cos(2 * Math.PI * i / n), Math.Sin(2 * Math.PI * i / n)) * r).ToArray();

    private static Vector2d[] TurnedBox(Vector2d c, double w, double d, double deg)
        => Box(w, d).Select(p => Turn(p, deg, c)).ToArray();

    private void BuildObstacles()
    {
        var obs = new List<LevelObstacle>();
        int id = 1;
        foreach (var h in Houses)
            for (int i = 0; i < h.Footprints.Length; i++)
                obs.Add(VigilLevelGeometry.CreateObstacle(id++, $"House {h.Name}.{i}", ObstacleKind.SolidWall, h.Footprints[i], 6.4, 99));
        var props = new List<(string, Vector2d, double)>();
        void Prop(string name, Vector2d[] ring, double height)
        {
            obs.Add(VigilLevelGeometry.CreateObstacle(id++, name, ObstacleKind.SolidPillar, ring, height, 99));
            props.Add((name, ring.Aggregate(Vector2d.Zero, (a, b) => a + b) / ring.Length, height));
        }
        // the well
        Prop("Well", Disc(new Vector2d(9.2, 7.6), 1.25, 14), 1.1);
        Prop("Cart", TurnedBox(new Vector2d(14.8, 3.6), 2.6, 1.3, 18), 0.95);
        // the yard of the manor
        Prop("Trough", TurnedBox(new Vector2d(38.7, 12.6), 2.4, 0.9, 0), 0.8);
        Prop("Haycart", TurnedBox(new Vector2d(33.6, 4.6), 2.6, 1.4, -14), 1.0);
        Prop("Crates", TurnedBox(new Vector2d(44.6, 6.2), 1.5, 1.5, 25), 1.0);
        // the churchyard: stones
        Prop("Stone A", TurnedBox(new Vector2d(60.2, 10.6), 0.9, 0.45, 12), 1.0);
        Prop("Stone B", TurnedBox(new Vector2d(68.4, 10.8), 0.9, 0.45, -9), 1.0);
        Prop("Stone C", TurnedBox(new Vector2d(67.8, 2.6), 1.0, 0.5, 4), 1.2);
        Prop("Tomb", TurnedBox(new Vector2d(60.6, 7.4), 2.0, 1.0, -20), 0.9);
        Obstacles = obs;
        Props = props;
    }
}
