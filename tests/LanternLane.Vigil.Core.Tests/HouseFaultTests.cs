using g3;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class HouseFaultTests
{
    public static IEnumerable<object[]> Houses() =>
        from h in HousePlans.All
        from trade in Enum.GetValues<HouseTrade>()
        select new object[] { h.Name, trade };

    private static IEnumerable<HouseBlock> Rich(string name, HouseTrade trade) =>
        HousePlans.All.First(h => h.Name == name).Blocks.Select(b => b with { Detail = new HouseDetail(3, trade) });

    private static DMesh3 Mesh(IReadOnlyList<HouseFacet> facets)
    {
        var mesh = new DMesh3();
        foreach (var f in facets) mesh.AppendTriangle(mesh.AppendVertex(f.A), mesh.AppendVertex(f.B), mesh.AppendVertex(f.C));
        return mesh;
    }

    private static Vector3d Normal(HouseFacet f)
    {
        var n = (f.B - f.A).Cross(f.C - f.A);
        if (n.Length < 1e-9) return Vector3d.Zero;
        n.Normalize();
        return n.Dot(f.Outward) < 0 ? -n : n;
    }

    /// <summary>A roof has no gaps and shows its shingles, not what lies under them: looked at from straight above,
    /// so that the sag of the roof, which only moves points up and down, does not matter.</summary>
    [Theory]
    [MemberData(nameof(Houses))]
    public void OneDoesNotLookThroughARoof(string name, HouseTrade trade)
    {
        foreach (var block in Rich(name, trade))
        {
            var house = HouseBuilder.Build(block);
            var facets = house.Facets;
            var roof = house.RoofSolid!;
            var normals = facets.Select(Normal).ToArray();
            var looking = new Vector3d(0, 0, 1);
            var tree = new DMeshAABBTree3(Mesh(facets), true) { TriangleFilterF = t => normals[t].z > 0 };
            // the roof solid stands on the ground; the flat underside of the roof says how high it was lifted
            double eaves = facets.Where(f => f.Part == HousePart.Timber && Normal(f).z < -0.999)
                .GroupBy(f => Math.Round(f.A.z, 6)).OrderByDescending(g => g.Sum(f => (f.B - f.A).Cross(f.C - f.A).Length)).First().Key;
            var faces = roof.TriangleIndices()
                .Where(t => roof.GetTriangleGroup(t) != PolygonRoofGenerator.BottomCapGroupId && roof.GetTriNormal(t).z > 0.1 && roof.GetTriNormal(t).z < 0.99)
                .ToArray();
            double total = faces.Sum(roof.GetTriArea);
            var random = new Random(2);
            int through = 0, seen = 0, dark = 0;
            foreach (int t in faces)
                for (int i = 0; i < (int)Math.Ceiling(2000 * roof.GetTriArea(t) / total); i++)
                {
                    Vector3d a = default, b = default, c = default;
                    roof.GetTriVertices(t, ref a, ref b, ref c);
                    double u = random.NextDouble(), v = random.NextDouble();
                    if (u + v > 1) (u, v) = (1 - u, 1 - v);
                    var ray = new Ray3d(a + (b - a) * u + (c - a) * v + new Vector3d(0, 0, eaves) + looking, -looking);
                    // the gable faces are walls, not shingles
                    int hit = tree.FindNearestHitTriangle(ray);
                    if (hit < 0) { through++; continue; }
                    if (facets[hit].Part == HousePart.Wall) continue;
                    seen++;
                    // the dark of a missing shingle, not of a board or a beam that hides the shingles
                    if (facets[hit].Part == HousePart.RoofDark && normals[hit].Dot(roof.GetTriNormal(t)) > 0.99) dark++;
                    // the roof sags by less than a quarter of a metre; anything deeper was seen through a gap
                    var meet = new IntrRay3Triangle3(ray, new Triangle3d(facets[hit].A, facets[hit].B, facets[hit].C));
                    if (meet.Find() && meet.RayParameter > 1.25) through++;
                }
            Assert.True(through == 0, $"{through} of {seen} points of the roof are open");
            Assert.True(dark < 0.1 * seen, $"{dark} of {seen} points of the roof are dark");
        }
    }

    /// <summary>Two parts that look different must not lie in one plane where the camera can see them, or they flicker.</summary>
    [Theory]
    [MemberData(nameof(Houses))]
    public void NoPartsFlickerInOnePlane(string name, HouseTrade trade)
    {
        const double near = 0.0002, cell = 0.5;
        foreach (var block in Rich(name, trade))
        {
            var facets = HouseBuilder.Build(block).Facets;
            var normals = facets.Select(Normal).ToArray();
            var tree = new DMeshAABBTree3(Mesh(facets), true);
            var cells = new Dictionary<(int, int, int), List<int>>();
            for (int i = 0; i < facets.Count; i++)
            {
                if (normals[i] == Vector3d.Zero) continue;
                var box = new AxisAlignedBox3d(facets[i].A, facets[i].B);
                box.Contain(facets[i].C);
                for (int x = (int)Math.Floor((box.Min.x - near) / cell); x <= Math.Floor((box.Max.x + near) / cell); x++)
                    for (int y = (int)Math.Floor((box.Min.y - near) / cell); y <= Math.Floor((box.Max.y + near) / cell); y++)
                        for (int z = (int)Math.Floor((box.Min.z - near) / cell); z <= Math.Floor((box.Max.z + near) / cell); z++)
                        {
                            if (!cells.TryGetValue((x, y, z), out var list)) cells[(x, y, z)] = list = new();
                            list.Add(i);
                        }
            }
            var seen = new HashSet<(int, int)>();
            var found = new List<string>();
            foreach (var list in cells.Values)
                for (int p = 0; p < list.Count; p++)
                    for (int q = p + 1; q < list.Count; q++)
                    {
                        int i = list[p], j = list[q];
                        HouseFacet f = facets[i], g = facets[j];
                        Vector3d n = normals[i];
                        if (n.Dot(normals[j]) < 0.99999 || n.z < -0.5) continue;
                        if (new[] { g.A, g.B, g.C }.Any(v => Math.Abs((v - f.A).Dot(n)) > near)) continue;
                        if (f.Part == g.Part && f.Tint.Equals(g.Tint) && Math.Abs(f.Shade - g.Shade) < 0.03) continue;
                        if (!seen.Add((i, j))) continue;
                        var (area, middle) = Overlap(f, g, n);
                        if (area < 2e-4) continue;
                        // seen from the camera's side, or straight on
                        var from = middle + n * (near * 2 + 1e-4);
                        bool open = new[] { n, new Vector3d(0, -0.8, 0.6), new Vector3d(0.5, -0.7, 0.5), new Vector3d(-0.5, -0.7, 0.5) }
                            .Any(d => d.Dot(n) > 0.05 && tree.FindNearestHitTriangle(new Ray3d(from, d.Normalized)) < 0);
                        if (open) found.Add($"{f.Part}/{g.Part} at {middle}");
                    }
            Assert.True(found.Count == 0, $"{found.Count}: {string.Join("; ", found.Take(5))}");
        }
    }

    /// <summary>How much two facets of one plane cover each other, and the middle of that piece.</summary>
    private static (double Area, Vector3d Middle) Overlap(HouseFacet f, HouseFacet g, Vector3d n)
    {
        var u = n.Cross(Math.Abs(n.z) < 0.9 ? new Vector3d(0, 0, 1) : new Vector3d(1, 0, 0)).Normalized;
        var v = n.Cross(u);
        Vector2d Flat(Vector3d p) => new(p.Dot(u), p.Dot(v));
        var piece = new List<Vector2d> { Flat(f.A), Flat(f.B), Flat(f.C) };
        var clip = new[] { Flat(g.A), Flat(g.B), Flat(g.C) };
        if ((clip[1] - clip[0]).DotPerp(clip[2] - clip[0]) < 0) Array.Reverse(clip);
        for (int e = 0; e < 3 && piece.Count > 0; e++)
        {
            Vector2d s = clip[e], t = clip[(e + 1) % 3];
            var rest = new List<Vector2d>();
            for (int k = 0; k < piece.Count; k++)
            {
                Vector2d a = piece[k], c = piece[(k + 1) % piece.Count];
                double x = (t - s).DotPerp(a - s), y = (t - s).DotPerp(c - s);
                if (x >= 0) rest.Add(a);
                if (x * y < 0) rest.Add(a + (c - a) * (x / (x - y)));
            }
            piece = rest;
        }
        if (piece.Count < 3) return (0, Vector3d.Zero);
        double area = 0;
        var mid = Vector2d.Zero;
        for (int k = 0; k < piece.Count; k++)
        {
            area += piece[k].DotPerp(piece[(k + 1) % piece.Count]);
            mid += piece[k] / piece.Count;
        }
        var origin = Flat(f.A);
        return (Math.Abs(area) / 2, f.A + u * (mid.x - origin.x) + v * (mid.y - origin.y));
    }

    private static Vector2d[] Ring(params double[] c) => Enumerable.Range(0, c.Length / 2).Select(i => new Vector2d(c[2 * i], c[2 * i + 1])).ToArray();

    private static readonly Vector2d[] Square = Ring(-4, -3, 4, -3, 4, 3, -4, 3);

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.12)]
    [InlineData(0.18)]
    public void AShortWallIsBuiltNotThrownOn(double step)
    {
        // a jog of one short wall in the south front
        var outline = Ring(-4, -3, 0, -3, 0, -3 + step, 4, -3 + step, 4, 3, -4, 3);
        foreach (var trade in Enum.GetValues<HouseTrade>())
            for (int seed = 0; seed < 6; seed++)
            {
                var house = HouseBuilder.Build(new HouseBlock(outline) { Detail = new HouseDetail(seed, trade), Door = 0 });
                Assert.All(house.Facets, f => Assert.True(f.A.IsFinite && f.B.IsFinite && f.C.IsFinite));
            }
    }

    public static IEnumerable<object[]> WrongPlans()
    {
        var square = new HouseBlock(Square);
        var plans = new (string, HouseBlock)[]
        {
            ("repeated corner", new(Ring(-4, -3, 4, -3, 4, -3, 4, 3, -4, 3))),
            ("closed ring", new(Ring(-4, -3, 4, -3, 4, 3, -4, 3, -4, -3))),
            ("corner at infinity", new(Ring(-4, -3, double.PositiveInfinity, -3, 4, 3, -4, 3))),
            ("corner not a number", new(Ring(-4, -3, double.NaN, -3, 4, 3, -4, 3))),
            ("crossing walls", new(Ring(0, 0, 6, 0, 6, 6, 3, -3, 0, 6))),
            ("hole outside", square with { Holes = new[] { Ring(10, 0, 10, 1, 11, 1, 11, 0) } }),
            ("hole across a wall", square with { Holes = new[] { Ring(3, -1, 3, 1, 5, 1, 5, -1) } }),
            ("wall height 0", square with { WallHeight = 0 }),
            ("wall height negative", square with { WallHeight = -3 }),
            ("wall height not a number", square with { WallHeight = double.NaN }),
            ("slope not a number", square with { Slope = double.NaN }),
            ("overhang not a number", square with { Overhang = double.NaN }),
            ("door past the last wall", square with { Door = 9 })
        };
        return plans.Select(p => new object[] { p.Item1, p.Item2 });
    }

    [Theory]
    [MemberData(nameof(WrongPlans))]
    public void AWrongPlanIsRefused(string what, HouseBlock block)
    {
        Assert.NotEqual("", what);
        Assert.Throws<ArgumentException>(() => HouseBuilder.Build(block));
        Assert.Throws<ArgumentException>(() => HouseBuilder.Build(block with { Detail = new HouseDetail(3, HouseTrade.Baker) }));
    }
}
