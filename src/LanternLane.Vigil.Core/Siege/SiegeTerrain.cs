using g3;
using gs;

namespace LanternLane.Vigil.Core.Siege;

public readonly record struct TerrainAnalysis(int BasinCount, double TopSpillLevel, int TinTriangles, bool Ok);

/// <summary>
/// Deterministic 65x65 heightfield valley for the Castle Siege sandbox (Z-up: x east, y north, z up).
/// Holds separate Ground (editable earth), Rubble (settled stone / dam blocks), and BaseGround layers.
/// </summary>
public sealed class SiegeTerrain
{
    public const int Nodes = 65;
    public const int Cells = Nodes - 1;
    public const double HalfExtent = 24.0;
    public const double Extent = HalfExtent * 2.0;
    public const double CellSize = Extent / Cells;
    public const double CellArea = CellSize * CellSize;
    public const double PlateauZ = 2.60;
    public const double MoatBedZ = 0.55;
    public const double ReservoirBedZ = 2.15;
    public const double ReservoirWaterZ = 4.65;
    public const double WallY = -2.2;

    public readonly uint Seed;
    public readonly double[,] BaseGround = new double[Nodes, Nodes];
    public readonly double[,] Ground = new double[Nodes, Nodes];
    public readonly double[,] Rubble = new double[Nodes, Nodes];

    public readonly Vector2d DamSaddle;
    public readonly Vector2d MoatPlug;
    public readonly Vector2d CatapultSpot;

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
        riverShift = (rng.NextDouble() - 0.5) * 0.9;
        riverAmp = 0.55 + rng.NextDouble() * 0.55;

        DamSaddle = new Vector2d((rng.NextDouble() - 0.5) * 1.8, 9.1);
        MoatPlug = new Vector2d(DamSaddle.x, 4.35);
        CatapultSpot = new Vector2d(9.5, 11.8);

        Generate();
    }

    public static double NodeCoord(int i) => -HalfExtent + i * CellSize;
    public static double CellCenterCoord(int i) => -HalfExtent + (i + 0.5) * CellSize;

    public double RiverCenterY(double x) => 5.85 + riverShift + riverAmp * Math.Sin(x * 0.19 + phaseA);

    /// <summary>Winding dirt caravan road approaching from the north ridge toward the moat/gate.</summary>
    public double RoadCenterX(double y) => 2.2 * Math.Sin(y * 0.18 + phaseB * 0.5) - 1.2;

    public double Effective(int ix, int iy) => Ground[ix, iy] + Rubble[ix, iy];

    public double CellBed(int cx, int cy) =>
        0.25 * (Effective(cx, cy) + Effective(cx + 1, cy) + Effective(cx, cy + 1) + Effective(cx + 1, cy + 1));

    public bool InMoat(int cx, int cy)
    {
        double x = CellCenterCoord(cx);
        double y = CellCenterCoord(cy);
        return x >= -12.6 && x <= 12.6 && y >= 0.65 && y <= 3.75;
    }

    public bool InReservoir(double x, double y) =>
        y >= 10.2 && y <= 21.8 && x >= -12.8 && x <= 10.0;

    private static double Smooth(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private double Noise(double x, double y) =>
        0.55 * Math.Sin(x * 0.21 + phaseA) * Math.Cos(y * 0.19 + phaseB)
        + 0.30 * Math.Sin(x * 0.47 - y * 0.31 + phaseB)
        + 0.15 * Math.Cos(x * 0.85 + y * 0.72 + phaseA);

    private void Generate()
    {
        for (int iy = 0; iy < Nodes; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = 0; ix < Nodes; ix++)
            {
                double x = NodeCoord(ix);
                double h = 2.45 + 0.35 * Noise(x, y);

                // Flanking valley ridges (east/west walls of the diorama)
                double ridgeX = Smooth(11.5, HalfExtent, Math.Abs(x));
                h += ridgeX * (4.6 + 0.9 * Noise(x * 0.7, y * 0.7));

                // Northern backstop framing the reservoir
                double backN = Smooth(19.5, HalfExtent, y);
                h += backN * 4.0;

                // Elevated northern reservoir basin behind the dam
                double rx = 1.0 - Smooth(9.5, 13.5, Math.Abs(x + 1.4));
                double ry = Smooth(9.4, 11.4, y) * (1.0 - Smooth(20.6, 23.0, y));
                double resMask = rx * ry;
                if (resMask > 0)
                {
                    double bed = ReservoirBedZ + 0.20 * Noise(x * 1.4, y * 1.4);
                    h = h * (1.0 - resMask) + bed * resMask;
                }

                // Earthen dam ridge holding back the reservoir at y ~ 9.1
                double damAcross = 1.0 - Smooth(9.5, 14.2, Math.Abs(x + 1.0));
                double damBand = Math.Exp(-Math.Pow((y - DamSaddle.y) / 1.45, 2));
                if (damAcross * damBand > 0.01)
                {
                    double crest = 5.65 - 0.50 * Math.Exp(-Math.Pow((x - DamSaddle.x) / 2.2, 2));
                    double target = Math.Max(h, h + (crest - h) * damBand * damAcross);
                    h = target;
                }

                // Winding river channel across the valley floor (north of the moat)
                double ryCenter = RiverCenterY(x);
                double distRiver = Math.Abs(y - ryCenter);
                double riverMask = 1.0 - Smooth(0.95, 2.55, distRiver);
                if (riverMask > 0 && y < 7.8)
                {
                    double slope = (x + HalfExtent) / Extent;
                    double riverBed = 1.38 - 0.34 * slope;
                    h = h * (1.0 - riverMask) + riverBed * riverMask;
                }

                // Castle knoll plateau south of the moat
                double px = 1.0 - Smooth(13.8, 17.5, Math.Abs(x));
                double py = Smooth(-16.0, -11.5, y) * (1.0 - Smooth(-1.0, 0.35, y));
                double plateauMask = px * py;
                h = h * (1.0 - plateauMask) + PlateauZ * plateauMask;

                // Pre-dug dry moat in front of the wall (separated from river by earthen plug)
                double mx = 1.0 - Smooth(11.6, 13.4, Math.Abs(x));
                double my = Smooth(0.05, 0.95, y) * (1.0 - Smooth(3.25, 4.15, y));
                double moatMask = mx * my;
                h = h * (1.0 - moatMask) + MoatBedZ * moatMask;

                // Keep a clean earthen plug between moat and river with a shallow notch at DamSaddle.x
                // so a dam breach spills into the moat while the initial shallow river stays out.
                if (y >= 3.7 && y <= 5.2 && Math.Abs(x) < 12.2)
                {
                    double notch = Math.Exp(-Math.Pow((x - MoatPlug.x) / 2.6, 2));
                    double plugMin = 2.85 - 0.58 * notch;
                    double band = Math.Exp(-Math.Pow((y - MoatPlug.y) / 0.65, 2));
                    h = Math.Max(h, h * (1.0 - band) + Math.Max(h, plugMin) * band);
                }

                // Gentle southern drainage outlet so flood waves drain smoothly off the map
                if (y < -15.5)
                {
                    double outMask = Smooth(-15.5, -23.0, y);
                    h = h * (1.0 - outMask) + Math.Min(h, 1.15) * outMask;
                }

                // Raised dry catapult spur overlooking valley, reservoir, dam, and castle wall
                double catDist = Math.Sqrt(Math.Pow((x - CatapultSpot.x) / 3.8, 2) + Math.Pow((y - CatapultSpot.y) / 3.0, 2));
                double catMask = 1.0 - Smooth(0.55, 1.25, catDist);
                if (catMask > 0)
                    h = h * (1.0 - catMask) + 4.75 * catMask;

                BaseGround[ix, iy] = Ground[ix, iy] = Math.Clamp(h, -0.4, 9.5);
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
                double after = Math.Max(-0.5, before - depth * w);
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
                double after = Math.Min(9.5, before + height * w);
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
                Rubble[ix, iy] += w * scale;
            }
        }
        Version++;
    }

    /// <summary>Runs geometry3Sharp's TerrainGridTin and TerrainBasins on the current effective terrain.</summary>
    public TerrainAnalysis AnalyzeBasins(double epsilon = 0.20)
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
