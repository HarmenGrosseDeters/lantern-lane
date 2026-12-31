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
    public HouseTrade Trade { get; init; }
    public int DetailSeed { get; init; }
    public bool RustRoof { get; init; }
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
    /// <summary>The mouths of the alleys that leave the floor between two houses and go down the slope, each from the corner of the east house to the corner of the west house.</summary>
    public IReadOnlyList<(Vector2d A, Vector2d B)> Alleys { get; private set; } = Array.Empty<(Vector2d, Vector2d)>();
    public Vector2d Start { get; private set; }
    public Vector2d ChapelDoor { get; private set; }
    public VigilLevelGeometry Level { get; private set; } = null!;

    private static Vector2d[] Ring(params double[] c) => Enumerable.Range(0, c.Length / 2).Select(i => new Vector2d(c[2 * i], c[2 * i + 1])).ToArray();

    private static Vector2d[] Box(double w, double d) => Ring(-w / 2, -d / 2, w / 2, -d / 2, w / 2, d / 2, -w / 2, d / 2);

    /// <summary>Eaves of the houses near the fighting floor, and the highest ridge: the flat camera sees nothing above about 5.2 m.</summary>
    public const double Eaves = 2.5, MaxRidge = 4.75;
    /// <summary>The height of a house in the rules. The view builds houses lower, but the rules keep this, so their shadows stay the same.</summary>
    public const double RuleHeight = 6.4;

    /// <summary>The plans of the village: the first six of the library, one of its own, and the manor made wider, all as the library has them.</summary>
    public static IReadOnlyList<(string Name, HouseBlock[] Blocks)> Plans { get; } = MakePlans();

    private static IReadOnlyList<(string, HouseBlock[])> MakePlans()
    {
        HouseBlock[] Lib(string n) => HousePlans.All.First(h => h.Name == n).Blocks;
        // the wide U-shaped manor is built as two L-wings with a 2.9 m archway opening in the middle so you can look through to the slope
        var manorWest = new HouseBlock(Ring(-10.92, -5.0, -4.99, -5.0, -4.99, 0.625, -1.45, 0.625, -1.45, 5.625, -10.92, 5.625))
            { Gables = new[] { 0 }, Door = 2, Chimney = true, WallHeight = 4.0, Slope = 0.85 };
        var manorEast = new HouseBlock(Ring(1.45, 0.625, 4.99, 0.625, 4.99, -5.0, 10.92, -5.0, 10.92, 5.625, 1.45, 5.625))
            { Gables = new[] { 2 }, Door = 0, Chimney = false, WallHeight = 4.0, Slope = 0.85 };
        return new (string, HouseBlock[])[]
        {
            ("cottage", Lib("cottage")),
            ("farmhouse", Lib("farmhouse")),
            ("chapel", Lib("chapel")),
            ("manor", new[] { manorWest, manorEast }),
            ("rowhouse", new[] { new HouseBlock(Box(8.4, 11)) { Gables = new[] { 0, 2 }, Door = 0, Chimney = true, WallHeight = 4.4, Slope = 0.85 } }),
            ("shop", new[] { new HouseBlock(Box(9.2, 6.4)) { Gables = new[] { 1, 3 }, Door = 0, WallHeight = 3.4, Slope = 1.0 } })
        };
    }

    /// <summary>The highest point of the roof faces of a block (a chimney may stand above it).</summary>
    public static double Ridge(BuiltBlock b)
    {
        double top = 0;
        foreach (var f in b.Facets)
            if (f.Part is HousePart.Roof or HousePart.RoofDark) top = Math.Max(top, Math.Max(f.A.z, Math.Max(f.B.z, f.C.z)));
        return top;
    }

    /// <summary>
    /// The same plan built low for the flat camera: eaves at <see cref="Eaves"/> and the slope eased until the ridge is no higher than
    /// <see cref="MaxRidge"/>. The outline is not touched, so the footprint and the obstacle of the rules stay as they are. A chapel tower
    /// (a block with walls above 6 m) keeps its height: it is the one thing that may run out of the picture.
    /// </summary>
    public static (HouseBlock Block, BuiltBlock Built) Low(HouseBlock b, double eaves = Eaves, double ridge = MaxRidge)
    {
        if (b.WallHeight > 6) return (b, HouseBuilder.Build(b));
        // find the eased slope on the plain block first, then build the detailed house once
        var plain = b with { WallHeight = eaves, Detail = null };
        var built = HouseBuilder.Build(plain);
        for (int i = 0; i < 12 && Ridge(built) > ridge; i++)
        {
            double rise = Ridge(built) - eaves;
            plain = plain with { Slope = plain.Slope * (ridge - eaves) / rise * 0.98 };
            built = HouseBuilder.Build(plain);
        }
        var final = plain with { Detail = b.Detail };
        return b.Detail == null ? (final, built) : (final, HouseBuilder.Build(final));
    }

    /// <summary>A house of the village: the plan, position, turn (degrees), trade, detail seed and roof palette choice.</summary>
    private sealed record Spec(string Name, string Plan, double X, double Y, double Turn, HouseTrade Trade, int Seed, bool RustRoof = false);

    private static readonly Spec[] Specs =
    {
        // the well: houses to the north, an alley between them that goes down the slope, and to the west only a low wall above the slope
        new("farm", "farmhouse", 8.0, 18.6, 2, HouseTrade.Farmer, 101, RustRoof: true),
        new("lowcot", "cottage", 19.7, 17.0, -6, HouseTrade.Herbalist, 202),
        // the first narrow place: a tall house to the north of the lane
        new("tall1", "rowhouse", 24.6, 17.8, -3, HouseTrade.Baker, 303),
        // the yard of the manor (two L-wings framing a central archway)
        new("manor", "manor", 38.8, 15.0, 1.5, HouseTrade.Innkeeper, 404),
        // the second narrow place and the chapel
        new("tall2", "rowhouse", 53.1, 14.6, 3, HouseTrade.Widow, 506, RustRoof: true),
        new("chapel", "chapel", 64.3, 20.2, 88, HouseTrade.Widow, 606)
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
            var plan = Plans.First(p => p.Name == s.Plan).Blocks;
            var at = new Vector2d(s.X, s.Y);
            var low = plan.Select((b, idx) => Low(b with { Detail = new HouseDetail(s.Seed + idx, s.Trade) })).ToArray();
            var blocks = low.Select(l => l.Block).ToArray();
            var built = low.Select(l => l.Built).ToArray();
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
            houses.Add(new VillageHouse { Name = s.Name, Plan = s.Plan, At = at, Turn = s.Turn, Trade = s.Trade, DetailSeed = s.Seed, RustRoof = s.RustRoof, Blocks = blocks, Built = built, Footprints = feet, Doors = doors.ToArray() });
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
        // the alley between the farm and the cottage east of it, and the archway through the middle of the manor:
        // at each mouth the boundary closes from corner to corner and runs inside the flanking houses so the passage lies outside the floor
        var farm = House("farm").Footprints[0];
        var cot = House("lowcot").Footprints[0];
        Vector2d farmCorner = farm.OrderBy(q => q.y - q.x).First(), cotCorner = cot.OrderBy(q => q.y + q.x).First();
        var manorW = House("manor").Footprints[0];
        var manorE = House("manor").Footprints[1];
        // the south-inner archway corners of the two manor wings (local (-1.45, 0.625) and (1.45, 0.625))
        Vector2d archW = manorW[3], archE = manorE[0];
        Alleys = new[] { (cotCorner, farmCorner), (archE, archW) };
        var p = new List<Vector2d>
        {
            new(0, 0),
            new(x1a, 0), s1a, s1b, new(x1b, 0),
            new(x2a, 0), s2a, s2b, new(x2b, 0),
            new(69.6, 0),
            new(69.6, 18.4),
            new(archE.x + 0.9, 18.4), archE, archW, new(archW.x - 0.9, 18.4),
            new(cotCorner.x + 0.9, 18.4), cotCorner, farmCorner, new(farmCorner.x - 0.4, 18.4),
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
                obs.Add(VigilLevelGeometry.CreateObstacle(id++, $"House {h.Name}.{i}", ObstacleKind.SolidWall, h.Footprints[i], RuleHeight, 99));
        var props = new List<(string, Vector2d, double)>();
        void Prop(string name, Vector2d[] ring, double height)
        {
            obs.Add(VigilLevelGeometry.CreateObstacle(id++, name, ObstacleKind.SolidPillar, ring, height, 99));
            props.Add((name, ring.Aggregate(Vector2d.Zero, (a, b) => a + b) / ring.Length, height));
        }
        // the well: centre stone well, broken-wheel cart E, abandoned market stall NW, bench by the farm front door
        Prop("Well", Disc(new Vector2d(9.2, 7.6), 1.25, 14), 1.1);
        Prop("Cart", TurnedBox(new Vector2d(14.0, 9.8), 2.5, 1.3, -24), 0.95);
        Prop("MarketStall", TurnedBox(new Vector2d(2.35, 12.6), 2.4, 1.25, -14), 1.8);
        Prop("DoorBench", TurnedBox(new Vector2d(5.7, 14.85), 1.6, 0.72, 2), 0.65);
        // the yard of the manor: trough beside the archway (leaving the sightline open), loaded hay cart, stacked log pile
        Prop("Trough", TurnedBox(new Vector2d(35.3, 13.4), 2.1, 0.85, 1.5), 0.8);
        Prop("Haycart", TurnedBox(new Vector2d(33.6, 4.6), 2.6, 1.4, -14), 1.0);
        Prop("Logpile", TurnedBox(new Vector2d(44.6, 6.2), 2.0, 1.25, 25), 1.0);
        // the churchyard: leaning crosses, weathered tomb with sunken lid, open grave with earth mound and spade
        Prop("Stone A", TurnedBox(new Vector2d(60.2, 10.6), 0.9, 0.45, 12), 1.0);
        Prop("Stone B", TurnedBox(new Vector2d(68.4, 10.8), 0.9, 0.45, -9), 1.0);
        Prop("Stone C", TurnedBox(new Vector2d(67.8, 2.6), 1.0, 0.5, 4), 1.2);
        Prop("Tomb", TurnedBox(new Vector2d(60.6, 7.4), 2.0, 1.0, -20), 0.9);
        Prop("OpenGrave", TurnedBox(new Vector2d(67.1, 7.4), 1.1, 2.2, 6), 0.65);
        Obstacles = obs;
        Props = props;
    }
}
