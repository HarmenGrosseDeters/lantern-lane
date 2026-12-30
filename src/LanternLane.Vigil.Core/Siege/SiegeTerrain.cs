using g3;
using gs;

namespace LanternLane.Vigil.Core.Siege;

public readonly record struct TerrainAnalysis(int BasinCount, double TopSpillLevel, int TinTriangles, bool Ok);

/// <summary>
/// Deterministic 81x81 (96x96 m, ~25 m vertical relief) 3-tier Attack-on-Titan-style citadel valley
/// (Z-up: x east, y north, z up). Holds separate Ground (editable earth), Rubble (settled stone/dam blocks),
/// and BaseGround layers.
/// </summary>
public sealed class SiegeTerrain
{
    public const int Nodes = 81;
    public const int Cells = Nodes - 1;
    public const double HalfExtent = 48.0;
    public const double Extent = HalfExtent * 2.0;
    public const double CellSize = Extent / Cells;
    public const double CellArea = CellSize * CellSize;

    // 3 towering vertical district elevations
    public const double MoatBedZ = 0.35;
    public const double Tier1Z = 2.60;   // District 1: Tal-Bezirk (Outer Lower Town)
    public const double Tier2Z = 8.40;   // District 2: Terrassenstadt (Middle Terraced Ward)
    public const double Tier3Z = 15.00;  // District 3: Zitadelle (Inner High Citadel)

    // Backwards-compatible aliases
    public const double PlateauZ = Tier1Z;

    // 3 destructible wall Y positions (south = inner, north = outer facing enemy valley)
    public const double WallOuterY = 16.0;   // Wall 3 / Maria (base Tier1Z = 2.60)
    public const double WallMidY = -3.0;     // Wall 2 / Rose  (base Tier2Z = 8.40)
    public const double WallInnerY = -25.0;  // Wall 1 / Sina  (base Tier3Z = 15.00)
    public const double WallY = WallOuterY;

    // Dual elevated reservoirs powering vertical cliffside waterfalls
    public const double ReservoirBedZ = 9.80;
    public const double ReservoirWaterZ = 13.80;
    public const double MidCisternBedZ = 9.20;
    public const double MidCisternWaterZ = 12.60;

    public readonly uint Seed;
    public readonly double[,] BaseGround = new double[Nodes, Nodes];
    public readonly double[,] Ground = new double[Nodes, Nodes];
    public readonly double[,] Rubble = new double[Nodes, Nodes];

    public readonly Vector2d DamSaddle;
    public readonly Vector2d MiddleDamSaddle;
    public readonly Vector2d MoatPlug;
    public readonly Vector2d CatapultSpot;
    public readonly Vector2d WestCatapultSpot;

    public int Version { get; private set; }
    public double TotalDugVolume { get; private set; }
    public double TotalRaisedVolume { get; private set; }

    private readonly double phaseA;
    private readonly double phaseB;
    private readonly double riverShift;
    private readonly double riverAmp;

    public SiegeTerrain(uint seed)
    {
        Seed = seed;
        var rng = new Random(unchecked((int)(seed * 2654435761u + 1013904223u)));
        phaseA = rng.NextDouble() * Math.PI * 2.0;
        phaseB = rng.NextDouble() * Math.PI * 2.0;
        riverShift = (rng.NextDouble() - 0.5) * 1.4;
        riverAmp = 0.8 + rng.NextDouble() * 0.9;

        DamSaddle = new Vector2d(-19.5 + (rng.NextDouble() - 0.5) * 1.6, 24.0);
        MiddleDamSaddle = new Vector2d(20.5 + (rng.NextDouble() - 0.5) * 1.2, 5.2);
        MoatPlug = new Vector2d(-6.0 + (rng.NextDouble() - 0.5) * 2.0, 25.8);
        CatapultSpot = new Vector2d(18.0, 35.0);
        WestCatapultSpot = new Vector2d(-13.5, 37.0);

        Generate();
    }

    public static double NodeCoord(int i) => -HalfExtent + i * CellSize;
    public static double CellCenterCoord(int i) => -HalfExtent + (i + 0.5) * CellSize;

    public double RiverCenterY(double x) => 29.8 + riverShift + riverAmp * Math.Sin(x * 0.11 + phaseA);

    /// <summary>Winding dirt caravan road from the north siege camp down to the outer moat/wall.</summary>
    public double RoadCenterX(double y) => y > 16.0 ? 3.5 * Math.Sin(y * 0.10 + phaseB * 0.5) : 0.0;

    public double Effective(int ix, int iy) => Ground[ix, iy] + Rubble[ix, iy];

    public double CellBed(int cx, int cy) =>
        0.25 * (Effective(cx, cy) + Effective(cx + 1, cy) + Effective(cx, cy + 1) + Effective(cx + 1, cy + 1));

    public bool InMoat(int cx, int cy)
    {
        double x = CellCenterCoord(cx);
        double y = CellCenterCoord(cy);
        return x >= -17.5 && x <= 21.0 && y >= 18.8 && y <= 24.4;
    }

    public bool InNorthwestReservoir(double x, double y) =>
        x >= -42.5 && x <= -21.2 && y >= 18.5 && y <= 40.5;

    public bool InEastCistern(double x, double y) =>
        x >= 21.8 && x <= 40.5 && y >= -5.5 && y <= 12.5;

    public bool InReservoir(double x, double y) =>
        InNorthwestReservoir(x, y) || InEastCistern(x, y);

    private static double Smooth(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private double Noise(double x, double y) =>
        0.55 * Math.Sin(x * 0.13 + phaseA) * Math.Cos(y * 0.12 + phaseB)
        + 0.30 * Math.Sin(x * 0.28 - y * 0.21 + phaseB)
        + 0.15 * Math.Cos(x * 0.52 + y * 0.44 + phaseA);

    private void Generate()
    {
        for (int iy = 0; iy < Nodes; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = 0; ix < Nodes; ix++)
            {
                double x = NodeCoord(ix);
                double ax = Math.Abs(x);

                // Base northern valley floor around 2.8 m
                double h = 2.85 + 0.55 * Noise(x, y);

                // Narrowing fortress gorge width per tier so all 3 walls lock into sheer mountain cliffs!
                double corridorHalf = y < -19.5 ? 16.2 : y < 2.0 ? 20.4 : 24.5;
                double cliffMask = Smooth(corridorHalf - 0.5, corridorHalf + 9.5, ax);
                if (y < 24.0)
                    h = Math.Max(h, 2.8 + cliffMask * (19.5 + 1.8 * Noise(x * 0.6, y * 0.6)));
                else
                {
                    // Gentle valley ridges framing the northern siege camp
                    double campRidge = Smooth(26.5, HalfExtent, ax);
                    h += campRidge * (13.5 + 1.5 * Noise(x * 0.6, y * 0.6));
                }

                // Southern alpine backstop behind the Inner Citadel Keep
                double backS = Smooth(-38.5, -HalfExtent, y);
                h += backS * 9.5;

                // District 3: Inner High Citadel Plateau (z = 15.0 m)
                double d3x = 1.0 - Smooth(15.2, 20.5, ax);
                double d3y = Smooth(-43.0, -37.0, y) * (1.0 - Smooth(-24.2, -21.0, y));
                double d3Mask = d3x * d3y;
                if (d3Mask > 0)
                    h = h * (1.0 - d3Mask) + Tier3Z * d3Mask;

                // Upper stone switchback ramp connecting District 2 (8.4 m) <-> District 3 (15.0 m)
                if (y >= -24.5 && y <= -17.5 && ax <= 8.5)
                {
                    double rx = 1.0 - Smooth(4.8, 7.6, ax);
                    double ry = Smooth(-24.5, -23.0, y) * (1.0 - Smooth(-18.5, -17.2, y));
                    double tRamp = Math.Clamp((y - (-18.5)) / ((-23.5) - (-18.5)), 0.0, 1.0);
                    double rampZ = Tier2Z + (Tier3Z - Tier2Z) * tRamp;
                    h = h * (1.0 - rx * ry) + rampZ * (rx * ry);
                }

                // District 2: Middle Terraced Ward (z = 8.4 m)
                double d2x = 1.0 - Smooth(19.0, 23.8, ax);
                double d2y = Smooth(-19.8, -16.8, y) * (1.0 - Smooth(-2.6, 0.2, y));
                double d2Mask = d2x * d2y;
                if (d2Mask > 0)
                    h = h * (1.0 - d2Mask) + Tier2Z * d2Mask;

                // Middle ramp connecting District 1 (2.6 m) <-> District 2 (8.4 m)
                if (y >= -3.0 && y <= 4.6 && ax <= 9.6)
                {
                    double rx = 1.0 - Smooth(5.6, 8.6, ax);
                    double ry = Smooth(-3.0, -1.6, y) * (1.0 - Smooth(3.2, 4.5, y));
                    double tRamp = Math.Clamp((y - 3.5) / (-2.0 - 3.5), 0.0, 1.0);
                    double rampZ = Tier1Z + (Tier2Z - Tier1Z) * tRamp;
                    h = h * (1.0 - rx * ry) + rampZ * (rx * ry);
                }

                // District 1: Outer Lower Town (z = 2.6 m)
                double d1x = 1.0 - Smooth(22.6, 27.2, ax);
                double d1y = Smooth(2.2, 5.2, y) * (1.0 - Smooth(17.2, 19.6, y));
                double d1Mask = d1x * d1y;
                if (d1Mask > 0)
                    h = h * (1.0 - d1Mask) + Tier1Z * d1Mask;

                // Outer Dry Moat (z = 0.35 m) directly north of Wall Maria (y = 16.0), east of NW dam wall
                double mx = Smooth(-19.0, -17.0, x) * (1.0 - Smooth(21.0, 24.5, x));
                double my = Smooth(18.0, 20.0, y) * (1.0 - Smooth(23.6, 25.2, y));
                double moatMask = mx * my;
                if (moatMask > 0)
                    h = h * (1.0 - moatMask) + MoatBedZ * moatMask;

                // Winding valley river across the northern approach
                double ryCenter = RiverCenterY(x);
                double distRiver = Math.Abs(y - ryCenter);
                double riverMask = 1.0 - Smooth(1.8, 4.2, distRiver);
                if (riverMask > 0 && x > -17.0)
                {
                    double slope = (x + HalfExtent) / Extent;
                    double riverBed = 1.25 - 0.35 * slope;
                    h = h * (1.0 - riverMask) + riverBed * riverMask;
                }

                // Earthen plug between river and outer moat (with shallow notch at MoatPlug.x)
                if (y >= 24.4 && y <= 27.4 && ax < 24.0)
                {
                    double notch = Math.Exp(-Math.Pow((x - MoatPlug.x) / 3.8, 2));
                    double plugMin = 3.60 - 0.45 * notch;
                    double band = Math.Exp(-Math.Pow((y - MoatPlug.y) / 0.95, 2));
                    h = Math.Max(h, h * (1.0 - band) + Math.Max(h, plugMin) * band);
                }

                // Northwest High Mountain Reservoir (bed 9.8 m, water 13.8 m -> 11.2 m waterfall!)
                double nwX = Smooth(-45.0, -40.5, x) * (1.0 - Smooth(-22.5, -18.5, x));
                double nwY = Smooth(16.5, 20.5, y) * (1.0 - Smooth(37.5, 42.0, y));
                double nwMask = nwX * nwY;
                if (nwMask > 0)
                {
                    double bed = ReservoirBedZ + 0.25 * Noise(x * 1.1, y * 1.1);
                    h = h * (1.0 - nwMask) + bed * nwMask;
                }

                // Northwest Dam ridge holding back the high reservoir at DamSaddle (sealed until [B]!)
                double nwDamDist = Math.Sqrt(Math.Pow((x - DamSaddle.x) / 4.2, 2) + Math.Pow((y - DamSaddle.y) / 8.0, 2));
                if (x >= -24.5 && x <= -14.5 && y >= 15.5 && y <= 43.0)
                {
                    double damBand = Math.Exp(-Math.Pow((x - (-19.8)) / 2.2, 2));
                    double ySpan = Smooth(15.5, 19.0, y) * (1.0 - Smooth(39.5, 43.0, y));
                    double crest = 15.8 - 0.70 * Math.Exp(-Math.Pow((y - DamSaddle.y) / 3.0, 2));
                    h = Math.Max(h, h * (1.0 - damBand * ySpan) + Math.Max(h, crest) * (damBand * ySpan));
                }
                else if (nwDamDist < 1.2)
                {
                    double w = 1.0 - Smooth(0.4, 1.2, nwDamDist);
                    h = Math.Max(h, 15.2 * w);
                }

                // East Cliffside Sluice Cistern (bed 9.2 m, water 12.6 m -> waterfall straight into District 1!)
                double ecX = Smooth(21.2, 24.5, x) * (1.0 - Smooth(38.0, 42.5, x));
                double ecY = Smooth(-6.8, -3.8, y) * (1.0 - Smooth(10.5, 13.8, y));
                double ecMask = ecX * ecY;
                if (ecMask > 0)
                {
                    double bed = MidCisternBedZ + 0.22 * Noise(x * 1.2, y * 1.2);
                    h = h * (1.0 - ecMask) + bed * ecMask;
                }
                // East cistern dam ridge facing District 1
                if (x >= 18.0 && x <= 24.0 && y >= -6.5 && y <= 13.5)
                {
                    double damBand = Math.Exp(-Math.Pow((x - 21.3) / 1.9, 2));
                    double ySpan = Smooth(-6.0, -3.2, y) * (1.0 - Smooth(10.0, 12.8, y));
                    double crest = 14.1 - 0.65 * Math.Exp(-Math.Pow((y - MiddleDamSaddle.y) / 3.0, 2));
                    h = Math.Max(h, h * (1.0 - damBand * ySpan) + Math.Max(h, crest) * (damBand * ySpan));
                }

                // Raised dry northern siege spurs for enemy catapult batteries
                void RaiseSpur(Vector2d spot, double rx, double ry, double targetZ)
                {
                    double d = Math.Sqrt(Math.Pow((x - spot.x) / rx, 2) + Math.Pow((y - spot.y) / ry, 2));
                    double m = 1.0 - Smooth(0.45, 1.2, d);
                    if (m > 0) h = h * (1.0 - m) + Math.Max(h, targetZ) * m;
                }
                RaiseSpur(CatapultSpot, 6.2, 4.8, 6.2);
                RaiseSpur(WestCatapultSpot, 5.8, 4.5, 6.8);

                BaseGround[ix, iy] = Ground[ix, iy] = Math.Clamp(h, -1.0, 28.0);
                Rubble[ix, iy] = 0.0;
            }
        }
        Version++;
    }

    public double SampleHeight(double x, double y)
    {
        double fx = Math.Clamp((x + HalfExtent) / CellSize, 0.0, Nodes - 1.0001);
        double fy = Math.Clamp((y + HalfExtent) / CellSize, 0.0, Nodes - 1.0001);
        int ix = (int)fx, iy = (int)fy;
        double tx = fx - ix, ty = fy - iy;
        double h00 = Effective(ix, iy);
        double h10 = Effective(ix + 1, iy);
        double h01 = Effective(ix, iy + 1);
        double h11 = Effective(ix + 1, iy + 1);
        double hx0 = h00 + (h10 - h00) * tx;
        double hx1 = h01 + (h11 - h01) * tx;
        return hx0 + (hx1 - hx0) * ty;
    }

    public double Dig(Vector2d center, double radius, double depth)
    {
        double r2 = radius * radius;
        double volume = 0.0;
        int minX = Math.Max(0, (int)Math.Floor((center.x - radius + HalfExtent) / CellSize));
        int maxX = Math.Min(Nodes - 1, (int)Math.Ceiling((center.x + radius + HalfExtent) / CellSize));
        int minY = Math.Max(0, (int)Math.Floor((center.y - radius + HalfExtent) / CellSize));
        int maxY = Math.Min(Nodes - 1, (int)Math.Ceiling((center.y + radius + HalfExtent) / CellSize));

        for (int iy = minY; iy <= maxY; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = minX; ix <= maxX; ix++)
            {
                double x = NodeCoord(ix);
                double d2 = (x - center.x) * (x - center.x) + (y - center.y) * (y - center.y);
                if (d2 >= r2) continue;
                double u = Math.Sqrt(d2) / radius;
                double w = 1.0 - u * u * (3.0 - 2.0 * u);
                double before = Ground[ix, iy];
                double after = Math.Max(-1.0, before - depth * w);
                double delta = before - after;
                if (delta > 0)
                {
                    Ground[ix, iy] = after;
                    volume += delta * CellArea;
                }
            }
        }
        if (volume > 0)
        {
            TotalDugVolume += volume;
            Version++;
        }
        return volume;
    }

    public double Raise(Vector2d center, double radius, double height)
    {
        double r2 = radius * radius;
        double volume = 0.0;
        int minX = Math.Max(0, (int)Math.Floor((center.x - radius + HalfExtent) / CellSize));
        int maxX = Math.Min(Nodes - 1, (int)Math.Ceiling((center.x + radius + HalfExtent) / CellSize));
        int minY = Math.Max(0, (int)Math.Floor((center.y - radius + HalfExtent) / CellSize));
        int maxY = Math.Min(Nodes - 1, (int)Math.Ceiling((center.y + radius + HalfExtent) / CellSize));

        for (int iy = minY; iy <= maxY; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = minX; ix <= maxX; ix++)
            {
                double x = NodeCoord(ix);
                double d2 = (x - center.x) * (x - center.x) + (y - center.y) * (y - center.y);
                if (d2 >= r2) continue;
                double u = Math.Sqrt(d2) / radius;
                double w = 1.0 - u * u * (3.0 - 2.0 * u);
                double before = Ground[ix, iy];
                double after = Math.Min(28.0, before + height * w);
                double delta = after - before;
                if (delta > 0)
                {
                    Ground[ix, iy] = after;
                    volume += delta * CellArea;
                }
            }
        }
        if (volume > 0)
        {
            TotalRaisedVolume += volume;
            Version++;
        }
        return volume;
    }

    /// <summary>
    /// Raises the Rubble layer by distributing <paramref name="volume"/> (m^3) across a smooth mound,
    /// so fallen wall masonry and placed stone blocks physically block and redirect water flow.
    /// </summary>
    public void AddRubbleMound(Vector2d center, double radius, double volume)
    {
        if (volume <= 0 || radius <= 0.1) return;
        double r2 = radius * radius;
        int minX = Math.Max(0, (int)Math.Floor((center.x - radius + HalfExtent) / CellSize));
        int maxX = Math.Min(Nodes - 1, (int)Math.Ceiling((center.x + radius + HalfExtent) / CellSize));
        int minY = Math.Max(0, (int)Math.Floor((center.y - radius + HalfExtent) / CellSize));
        int maxY = Math.Min(Nodes - 1, (int)Math.Ceiling((center.y + radius + HalfExtent) / CellSize));

        double weightSum = 0.0;
        for (int iy = minY; iy <= maxY; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = minX; ix <= maxX; ix++)
            {
                double x = NodeCoord(ix);
                double d2 = (x - center.x) * (x - center.x) + (y - center.y) * (y - center.y);
                if (d2 >= r2) continue;
                double u = Math.Sqrt(d2) / radius;
                weightSum += 1.0 - u * u * (3.0 - 2.0 * u);
            }
        }
        if (weightSum <= 1e-6) return;
        double scale = volume / (weightSum * CellArea);
        for (int iy = minY; iy <= maxY; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = minX; ix <= maxX; ix++)
            {
                double x = NodeCoord(ix);
                double d2 = (x - center.x) * (x - center.x) + (y - center.y) * (y - center.y);
                if (d2 >= r2) continue;
                double u = Math.Sqrt(d2) / radius;
                double w = 1.0 - u * u * (3.0 - 2.0 * u);
                double add = Math.Min(w * scale, 2.0);
                Rubble[ix, iy] = Math.Min(3.2, Rubble[ix, iy] + add);
            }
        }
        Version++;
    }

    /// <summary>Runs geometry3Sharp's TerrainGridTin and TerrainBasins on the current effective terrain.</summary>
    public TerrainAnalysis AnalyzeBasins(double epsilon = 0.38)
    {
        var heights = new double[Nodes * Nodes];
        for (int iy = 0; iy < Nodes; iy++)
            for (int ix = 0; ix < Nodes; ix++)
                heights[ix + Nodes * iy] = Effective(ix, iy);

        var grid = new HeightGrid(heights, Nodes, Nodes, -HalfExtent, -HalfExtent, CellSize);
        var tin = new TerrainGridTin { Grid = grid, Epsilon = epsilon };
        tin.Compute();
        if (tin.Result == null || tin.Result.TriangleCount == 0)
            return new TerrainAnalysis(0, double.NaN, 0, false);

        var basins = new TerrainBasins { Terrain = tin.Result, UpAxis = TerrainUpAxis.Z };
        basins.Compute();
        if (basins.Status != TerrainBasinsStatus.Ok)
            return new TerrainAnalysis(0, double.NaN, tin.Result.TriangleCount, false);

        int count = 0;
        double topSpill = double.NegativeInfinity;
        foreach (var node in basins.Nodes)
        {
            if (node.IsOutside) continue;
            if (node.IsLeaf)
            {
                count++;
                if (double.IsFinite(node.SpillLevel) && node.SpillLevel > topSpill)
                    topSpill = node.SpillLevel;
            }
        }
        return new TerrainAnalysis(count, double.IsFinite(topSpill) ? topSpill : ReservoirWaterZ, tin.Result.TriangleCount, true);
    }
}
