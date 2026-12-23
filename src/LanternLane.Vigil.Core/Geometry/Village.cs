using g3;

namespace LanternLane.Vigil.Core.Geometry;

/// <summary>One house of the village, turned and set down; <see cref="Glow"/> says how brightly its windows burn.</summary>
public sealed record VillageHouse(List<HouseFacet> Facets, List<Vector3d> Smoke, float Tone, float Glow)
{
    /// <summary>The walls of each block seen from above, turned and set down like the house.</summary>
    public List<Vector2d[]> Footprints { get; } = new();
}

/// <summary>
/// A hamlet along a lane, from the plans of <see cref="HousePlans"/>: every house turned a little differently and, by the seed, with
/// its own pitch, height, tone and dark windows, now and then with timbering or a sunken roof. For backdrops; nobody walks there.
/// </summary>
public static class Village
{
    /// <summary>Where a house stands: which plan, the middle of it, its height above the ground and how far it is turned.</summary>
    public readonly record struct Plot(string Plan, double X, double Y, double Z, double Degrees);

    public static List<VillageHouse> Lay(IReadOnlyList<Plot> plots, int seed)
    {
        var random = new Random(seed);
        double Between(double a, double b) => a + (b - a) * random.NextDouble();
        var village = new List<VillageHouse>();
        for (int i = 0; i < plots.Count; i++)
        {
            var plot = plots[i];
            double turn = plot.Degrees * Math.PI / 180, cos = Math.Cos(turn), sin = Math.Sin(turn);
            Vector3d Place(Vector3d p) => new(plot.X + p.x * cos - p.y * sin, plot.Y + p.x * sin + p.y * cos, plot.Z + p.z);
            Vector3d Turn(Vector3d d) => new(d.x * cos - d.y * sin, d.x * sin + d.y * cos, d.z);

            double pitch = Between(0.85, 1.2), height = Between(-0.35, 0.5);
            bool timbered = i % 3 == 1, sunken = i % 4 == 2;
            var house = new VillageHouse(new(), new(), (float)Between(0.82, 1.15), (float)Between(0.65, 1));
            foreach (var plan in HousePlans.All.First(h => h.Name == plot.Plan).Blocks)
            {
                bool tower = plan.Slope > 2;
                var block = HouseBuilder.Build(plan with
                {
                    Slope = plan.Slope * pitch, WallHeight = plan.WallHeight + (tower ? 0 : height), DarkWindows = Between(0.3, 0.75),
                    HalfTimbered = timbered && !tower, Sag = sunken && !tower ? Between(0.35, 0.6) : 0, Seed = seed * 31 + i
                });
                house.Footprints.Add(block.Footprint.Outer.Vertices.Select(p => { var at = Place(new Vector3d(p.x, p.y, 0)); return new Vector2d(at.x, at.y); }).ToArray());
                house.Facets.AddRange(block.Facets.Select(f => f with { A = Place(f.A), B = Place(f.B), C = Place(f.C), Outward = Turn(f.Outward) }));
                if (block.ChimneyTop is { } top && !sunken) house.Smoke.Add(Place(top));
            }
            village.Add(house);
        }
        return village;
    }
}
