using g3;
using gs;

namespace LanternLane.Vigil.Core.Siege;

public enum FlankDir { North = 0, East = 1, South = 2, West = 3 }
public enum SiegeMode { Citadel = 0, Toybox = 1, Commander = 2, SiegeWorks = 3 }

public static class SiegeModeExtensions
{
    public static bool IsGrandLayout(this SiegeMode mode) =>
        mode == SiegeMode.Commander || mode == SiegeMode.SiegeWorks;
}

public readonly record struct TerrainAnalysis(int BasinCount, double TopSpillLevel, int TinTriangles, bool Ok);

/// <summary>Immutable copy of effective terrain heights (Ground + Rubble) safe to read from background threads.</summary>
public sealed class TerrainHeightSnapshot
{
    private readonly double[,] heights;
    private readonly int nodes;
    private readonly double halfExtent;
    private readonly double cellSize;

    internal TerrainHeightSnapshot(double[,] heights, int nodes = SiegeTerrain.Nodes, double halfExtent = SiegeTerrain.HalfExtent, double cellSize = SiegeTerrain.CellSize)
    {
        this.heights = heights;
        this.nodes = nodes;
        this.halfExtent = halfExtent;
        this.cellSize = cellSize;
    }

    public double SampleHeight(double x, double y)
    {
        double fx = Math.Clamp((x + halfExtent) / cellSize, 0.0, nodes - 1.0001);
        double fy = Math.Clamp((y + halfExtent) / cellSize, 0.0, nodes - 1.0001);
        int ix = (int)fx, iy = (int)fy;
        double tx = fx - ix, ty = fy - iy;
        double h00 = heights[ix, iy];
        double h10 = heights[ix + 1, iy];
        double h01 = heights[ix, iy + 1];
        double h11 = heights[ix + 1, iy + 1];
        double hx0 = h00 + (h10 - h00) * tx;
        double hx1 = h01 + (h11 - h01) * tx;
        return hx0 + (hx1 - hx0) * ty;
    }

    internal int Nodes => nodes;
    internal double HalfExtent => halfExtent;
    internal double CellSize => cellSize;

    internal double[] CopyFlatHeights()
    {
        var flat = new double[nodes * nodes];
        for (int iy = 0; iy < nodes; iy++)
            for (int ix = 0; ix < nodes; ix++)
                flat[ix + nodes * iy] = heights[ix, iy];
        return flat;
    }
}

/// <summary>
/// Deterministic concentric alpine fortress valley (Z-up: x east, y north, z up).
///
/// Supports three modes:
///   - Citadel:   512x512 m (129x129 @ 4.0 m) 3-ring interactive fortress (Maria R=112 m, Rose R=66 m, Sina R=32 m)
///   - Toybox:    512x512 m (129x129 @ 4.0 m) tight 1-ring "Kleine Festung" (R=44 m, moat R=51..65 m)
///   - Commander: 960x960 m (193x193 @ 5.0 m) expanded Grand Citadel (Maria R=156 m, Rose R=98 m, Sina R=46 m)
///                surrounded by a 28 m Great Moat (R=168..196 m), 250 m deep countryside foreland, winding streams,
///                4 Foreland Outposts (R=268 m), dual Highland Reservoirs, and distant siege camps (R=392 m).
/// </summary>
public sealed class SiegeTerrain
{
    public const int Nodes = 129;
    public const int Cells = Nodes - 1;
    public const double HalfExtent = 256.0;
    public const double Extent = HalfExtent * 2.0;
    public const double CellSize = Extent / Cells; // 4.0 m
    public const double CellArea = CellSize * CellSize; // 16.0 m^2

    // Concentric Attack-on-Titan ring radii (meters from center 0,0) — classic 512 m Citadel
    public const double InnerRadius = 32.0;  // Wall Sina (Tier 3)
    public const double MidRadius = 66.0;    // Wall Rose (Tier 2)
    public const double OuterRadius = 112.0; // Wall Maria (Tier 1)
    public const double MoatInnerR = 121.0;
    public const double MoatOuterR = 141.0;
    public const double CampRadius = 192.0;

    // Toybox ("Kleine Festung") compact single-screen dimensions
    public const double ToyboxOuterRadius = 44.0;
    public const double ToyboxMoatInnerR = 51.0;
    public const double ToyboxMoatOuterR = 65.0;
    public const double ToyboxCampRadius = 84.0;
    public const double ToyboxKeepZ = 8.50;
    public const double ToyboxNwBedZ = 12.50;
    public const double ToyboxNwWaterZ = 18.00;
    public const double ToyboxSeBedZ = 11.50;
    public const double ToyboxSeWaterZ = 17.00;

    // Commander ("Großbelagerung Auto") expanded 960x960 m Grand Castle & Foreland dimensions
    public const int CommanderNodes = 193;
    public const int CommanderCells = CommanderNodes - 1; // 192
    public const double CommanderHalfExtent = 480.0;
    public const double CommanderExtent = CommanderHalfExtent * 2.0; // 960.0 m
    public const double CommanderCellSize = CommanderExtent / CommanderCells; // 5.0 m
    public const double CommanderCellArea = CommanderCellSize * CommanderCellSize; // 25.0 m^2
    public const double CommanderInnerRadius = 46.0;    // Expanded Wall Sina
    public const double CommanderMidRadius = 98.0;      // Expanded Wall Rose
    public const double CommanderOuterRadius = 156.0;   // Expanded Wall Maria
    public const double CommanderMoatInnerR = 168.0;
    public const double CommanderMoatOuterR = 196.0;    // 28 m Great Moat
    public const double CommanderOutpostRadius = 268.0; // 4 Foreland Outposts
    public const double CommanderCampRadius = 392.0;    // Distant Siege Camps
    public const double CommanderTier1Z = 3.50;
    public const double CommanderTier2Z = 12.50;
    public const double CommanderTier3Z = 23.00;
    public const double CommanderNwBedZ = 18.00;
    public const double CommanderNwWaterZ = 26.50;
    public const double CommanderSeBedZ = 16.80;
    public const double CommanderSeWaterZ = 24.80;

    // 3 towering vertical district elevations (classic Citadel)
    public const double MoatBedZ = 0.25;
    public const double ValleyZ = 3.20;
    public const double Tier1Z = 3.00;   // Outer ring (Maria wards)
    public const double Tier2Z = 11.00;  // Middle ring (Rose terrace)
    public const double Tier3Z = 21.00;  // Inner sanctum (Sina citadel)

    // Backwards-compatible aliases
    public const double PlateauZ = Tier1Z;
    public const double WallOuterY = OuterRadius;
    public const double WallMidY = MidRadius;
    public const double WallInnerY = InnerRadius;
    public const double WallY = WallOuterY;

    // Dual opposite elevated reservoirs powering giant 360-degree cascades
    public const double ReservoirBedZ = 15.00;
    public const double ReservoirWaterZ = 22.50;
    public const double MidCisternBedZ = 14.00;
    public const double MidCisternWaterZ = 20.80;

    public readonly uint Seed;
    public readonly SiegeMode Mode;
    public readonly int GridNodes;
    public readonly int GridCells;
    public readonly double WorldHalfExtent;
    public readonly double WorldExtent;
    public readonly double GridCellSize;
    public readonly double GridCellArea;
    public readonly double[,] BaseGround;
    public readonly double[,] Ground;
    public readonly double[,] Rubble;

    public readonly Vector2d DamSaddle;        // NW reservoir breach point (floods N/W moat!)
    public readonly Vector2d MiddleDamSaddle;  // SE reservoir breach point (floods S/E moat!)
    public readonly Vector2d MoatPlug;         // North river-to-moat earthen plug
    public readonly Vector2d CatapultSpot;     // NE flank battery spur
    public readonly Vector2d WestCatapultSpot; // NW flank battery spur

    public double ActiveInnerRadius => Mode.IsGrandLayout() ? CommanderInnerRadius : Mode == SiegeMode.Toybox ? 18.0 : InnerRadius;
    public double ActiveMidRadius => Mode.IsGrandLayout() ? CommanderMidRadius : Mode == SiegeMode.Toybox ? ToyboxOuterRadius : MidRadius;
    public double ActiveOuterRadius => Mode.IsGrandLayout() ? CommanderOuterRadius : Mode == SiegeMode.Toybox ? ToyboxOuterRadius : OuterRadius;
    public double ActiveMoatInnerR => Mode.IsGrandLayout() ? CommanderMoatInnerR : Mode == SiegeMode.Toybox ? ToyboxMoatInnerR : MoatInnerR;
    public double ActiveMoatOuterR => Mode.IsGrandLayout() ? CommanderMoatOuterR : Mode == SiegeMode.Toybox ? ToyboxMoatOuterR : MoatOuterR;
    public double ActiveOutpostRadius => Mode.IsGrandLayout() ? CommanderOutpostRadius : 0.0;
    public double ActiveCampRadius => Mode.IsGrandLayout() ? CommanderCampRadius : Mode == SiegeMode.Toybox ? ToyboxCampRadius : CampRadius;
    public double KeepBaseZ => Mode.IsGrandLayout() ? CommanderTier3Z : Mode == SiegeMode.Toybox ? ToyboxKeepZ : Tier3Z;
    public int ActiveRingCount => Mode == SiegeMode.Toybox ? 1 : 3;
    public double NwReservoirWaterZ => Mode.IsGrandLayout() ? CommanderNwWaterZ : Mode == SiegeMode.Toybox ? ToyboxNwWaterZ : ReservoirWaterZ;
    public double SeReservoirWaterZ => Mode.IsGrandLayout() ? CommanderSeWaterZ : Mode == SiegeMode.Toybox ? ToyboxSeWaterZ : MidCisternWaterZ;

    public double TierZ(int tier) => Mode switch
    {
        SiegeMode.Toybox => Tier1Z,
        SiegeMode.Commander or SiegeMode.SiegeWorks => tier == 1 ? CommanderTier1Z : tier == 2 ? CommanderTier2Z : CommanderTier3Z,
        _ => TierBaseZ(tier)
    };

    public double RingRadius(int tier) => Mode switch
    {
        SiegeMode.Toybox => ToyboxOuterRadius,
        SiegeMode.Commander or SiegeMode.SiegeWorks => tier == 1 ? CommanderOuterRadius : tier == 2 ? CommanderMidRadius : CommanderInnerRadius,
        _ => TierRadius(tier)
    };

    public int Version { get; private set; }
    public double TotalDugVolume { get; private set; }
    public double TotalRaisedVolume { get; private set; }

    private readonly double phaseA;
    private readonly double phaseB;

    public SiegeTerrain(uint seed, SiegeMode mode = SiegeMode.Citadel)
    {
        Seed = seed;
        Mode = mode;
        GridNodes = mode.IsGrandLayout() ? CommanderNodes : Nodes;
        GridCells = GridNodes - 1;
        WorldHalfExtent = mode.IsGrandLayout() ? CommanderHalfExtent : HalfExtent;
        WorldExtent = WorldHalfExtent * 2.0;
        GridCellSize = WorldExtent / GridCells;
        GridCellArea = GridCellSize * GridCellSize;
        BaseGround = new double[GridNodes, GridNodes];
        Ground = new double[GridNodes, GridNodes];
        Rubble = new double[GridNodes, GridNodes];

        var rng = new Random(unchecked((int)(seed * 2654435761u + 1013904223u)));
        phaseA = rng.NextDouble() * Math.PI * 2.0;
        phaseB = rng.NextDouble() * Math.PI * 2.0;

        if (mode == SiegeMode.Toybox)
        {
            DamSaddle = new Vector2d(-66.0 + (rng.NextDouble() - 0.5) * 3.0, 62.0);
            MiddleDamSaddle = new Vector2d(66.0 + (rng.NextDouble() - 0.5) * 3.0, -62.0);
            MoatPlug = new Vector2d(0.0, 68.0);
            CatapultSpot = new Vector2d(24.0, 82.0);
            WestCatapultSpot = new Vector2d(-24.0, 82.0);
        }
        else if (mode.IsGrandLayout())
        {
            DamSaddle = new Vector2d(-232.0 + (rng.NextDouble() - 0.5) * 8.0, 222.0);
            MiddleDamSaddle = new Vector2d(232.0 + (rng.NextDouble() - 0.5) * 8.0, -222.0);
            MoatPlug = new Vector2d(0.0, 206.0);
            CatapultSpot = new Vector2d(82.0, 342.0);
            WestCatapultSpot = new Vector2d(-82.0, 342.0);
        }
        else
        {
            DamSaddle = new Vector2d(-138.0 + (rng.NextDouble() - 0.5) * 6.0, 128.0);
            MiddleDamSaddle = new Vector2d(138.0 + (rng.NextDouble() - 0.5) * 6.0, -128.0);
            MoatPlug = new Vector2d(0.0, 146.0);
            CatapultSpot = new Vector2d(46.0, 168.0);
            WestCatapultSpot = new Vector2d(-46.0, 168.0);
        }

        Generate();
    }

    public static double NodeCoord(int i) => -HalfExtent + i * CellSize;
    public static double CellCenterCoord(int i) => -HalfExtent + (i + 0.5) * CellSize;

    public double NodeCoordAt(int i) => -WorldHalfExtent + i * GridCellSize;
    public double CellCenterCoordAt(int i) => -WorldHalfExtent + (i + 0.5) * GridCellSize;

    public static Vector2d FlankUnit(FlankDir dir) => dir switch
    {
        FlankDir.North => new Vector2d(0.0, 1.0),
        FlankDir.East => new Vector2d(1.0, 0.0),
        FlankDir.South => new Vector2d(0.0, -1.0),
        _ => new Vector2d(-1.0, 0.0)
    };

    public static Vector2d FlankCampCenter(FlankDir dir) => FlankUnit(dir) * CampRadius;
    public Vector2d ActiveFlankCampCenter(FlankDir dir) => FlankUnit(dir) * ActiveCampRadius;

    public Vector2d ForelandOutpostCenter(FlankDir dir)
    {
        var u = FlankUnit(dir);
        var t = new Vector2d(-u.y, u.x);
        return u * ActiveOutpostRadius + t * 24.0;
    }

    public static double TierBaseZ(int tier) => tier == 1 ? Tier1Z : tier == 2 ? Tier2Z : Tier3Z;
    public static double TierRadius(int tier) => tier == 1 ? OuterRadius : tier == 2 ? MidRadius : InnerRadius;

    public static FlankDir ClassifyFlank(double x, double y)
    {
        if (Math.Abs(y) >= Math.Abs(x))
            return y >= 0 ? FlankDir.North : FlankDir.South;
        return x >= 0 ? FlankDir.East : FlankDir.West;
    }

    public double RiverCenterY(double x) => Mode.IsGrandLayout()
        ? 308.0 + 18.0 * Math.Sin(x * 0.013 + phaseA)
        : 160.0 + 9.0 * Math.Sin(x * 0.022 + phaseA);

    public double SouthStreamCenterY(double x) =>
        -304.0 + 16.0 * Math.Cos(x * 0.014 + phaseB);

    /// <summary>Cardinal dirt approach roads running radially from the 4 siege camps toward the gates.</summary>
    public double RoadCenterX(double y) => 6.0 * Math.Sin(y * 0.025 + phaseB * 0.5);

    public double Effective(int ix, int iy) => Ground[ix, iy] + Rubble[ix, iy];

    public double CellBed(int cx, int cy) =>
        0.25 * (Effective(cx, cy) + Effective(cx + 1, cy) + Effective(cx, cy + 1) + Effective(cx + 1, cy + 1));

    public double CellRubble(int cx, int cy) =>
        0.25 * (Rubble[cx, cy] + Rubble[cx + 1, cy] + Rubble[cx, cy + 1] + Rubble[cx + 1, cy + 1]);

    public double SampleRubble(double x, double y)
    {
        double fx = Math.Clamp((x + WorldHalfExtent) / GridCellSize, 0.0, GridNodes - 1.0001);
        double fy = Math.Clamp((y + WorldHalfExtent) / GridCellSize, 0.0, GridNodes - 1.0001);
        int ix = (int)fx, iy = (int)fy;
        double tx = fx - ix, ty = fy - iy;
        double h00 = Rubble[ix, iy];
        double h10 = Rubble[ix + 1, iy];
        double h01 = Rubble[ix, iy + 1];
        double h11 = Rubble[ix + 1, iy + 1];
        double hx0 = h00 + (h10 - h00) * tx;
        double hx1 = h01 + (h11 - h01) * tx;
        return hx0 + (hx1 - hx0) * ty;
    }

    public bool InMoat(int cx, int cy)
    {
        double x = CellCenterCoordAt(cx);
        double y = CellCenterCoordAt(cy);
        double r = Math.Sqrt(x * x + y * y);
        return r >= ActiveMoatInnerR && r <= ActiveMoatOuterR;
    }

    public bool InNorthwestReservoir(double x, double y) => Mode switch
    {
        SiegeMode.Toybox => x >= -94.0 && x <= -60.0 && y >= 58.0 && y <= 92.0,
        SiegeMode.Commander or SiegeMode.SiegeWorks => x >= -346.0 && x <= -234.0 && y >= 224.0 && y <= 336.0,
        _ => x >= -212.0 && x <= -138.0 && y >= 132.0 && y <= 204.0
    };

    public bool InEastCistern(double x, double y) => Mode switch
    {
        SiegeMode.Toybox => x >= 60.0 && x <= 94.0 && y >= -92.0 && y <= -58.0,
        SiegeMode.Commander or SiegeMode.SiegeWorks => x >= 234.0 && x <= 346.0 && y >= -336.0 && y <= -224.0,
        _ => x >= 138.0 && x <= 212.0 && y >= -204.0 && y <= -132.0
    };

    public bool InReservoir(double x, double y) =>
        InNorthwestReservoir(x, y) || InEastCistern(x, y);

    private static double Smooth(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private double Noise(double x, double y) =>
        0.55 * Math.Sin(x * 0.028 + phaseA) * Math.Cos(y * 0.026 + phaseB)
        + 0.30 * Math.Sin(x * 0.064 - y * 0.052 + phaseB)
        + 0.15 * Math.Cos(x * 0.12 + y * 0.10 + phaseA);

    private void Generate()
    {
        if (Mode == SiegeMode.Toybox)
        {
            GenerateToybox();
            return;
        }
        if (Mode.IsGrandLayout())
        {
            GenerateCommander();
            return;
        }
        for (int iy = 0; iy < GridNodes; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = 0; ix < GridNodes; ix++)
            {
                double x = NodeCoord(ix);
                double r = Math.Sqrt(x * x + y * y);
                double ax = Math.Abs(x), ay = Math.Abs(y);

                // Broad rolling valley floor at ~3.2 m surrounded by giant alpine peaks near +/-256 m
                double h = ValleyZ + 1.15 * Noise(x, y);

                // Outer alpine bowl rising around the entire 512x512 rim (with passes at N/E/S/W siege camps)
                double rim = Smooth(202.0, 254.0, Math.Max(ax, ay));
                double cardPass = Math.Exp(-Math.Pow(Math.Min(ax, ay) / 38.0, 2));
                h += rim * (28.0 + 14.0 * Noise(x * 0.8, y * 0.8)) * (1.0 - 0.55 * cardPass);

                // Outer ring plateau (District I wards, R <= 118 m, z = 3.0 m)
                double t1Mask = 1.0 - Smooth(OuterRadius + 3.0, OuterRadius + 9.0, r);
                h = h * (1.0 - t1Mask) + Tier1Z * t1Mask;

                // Circular dry outer moat encircling the entire citadel (R = 121..141 m, bed 0.25 m)
                double moatIn = Smooth(MoatInnerR - 4.0, MoatInnerR + 2.5, r);
                double moatOut = 1.0 - Smooth(MoatOuterR - 2.5, MoatOuterR + 4.5, r);
                double moatMask = moatIn * moatOut;
                if (moatMask > 0)
                    h = h * (1.0 - moatMask) + MoatBedZ * moatMask;

                // Middle Ring terrace (Wall Rose plateau, R <= 71 m, z = 11.0 m)
                double t2Mask = 1.0 - Smooth(MidRadius + 2.0, MidRadius + 14.0, r);
                h = h * (1.0 - t2Mask) + Tier2Z * t2Mask;

                // Inner Sanctum plateau (Wall Sina crown, R <= 36 m, z = 21.0 m)
                double t3Mask = 1.0 - Smooth(InnerRadius + 1.5, InnerRadius + 12.0, r);
                h = h * (1.0 - t3Mask) + Tier3Z * t3Mask;

                // 4 wide cardinal switchback ramps (N/E/S/W) climbing smoothly across Tier 1 -> Tier 2 -> Tier 3
                double nearAxis = Math.Min(ax, ay);
                if (nearAxis < 14.0)
                {
                    double rampWidth = 1.0 - Smooth(7.5, 13.5, nearAxis);
                    if (r >= MidRadius - 2.0 && r <= MidRadius + 24.0)
                    {
                        double u = Math.Clamp((r - (MidRadius - 1.0)) / 24.0, 0.0, 1.0);
                        double rampZ = Tier2Z + (Tier1Z - Tier2Z) * u;
                        h = h * (1.0 - rampWidth) + rampZ * rampWidth;
                    }
                    if (r >= InnerRadius - 2.0 && r <= InnerRadius + 20.0)
                    {
                        double u = Math.Clamp((r - (InnerRadius - 1.0)) / 19.0, 0.0, 1.0);
                        double rampZ = Tier3Z + (Tier2Z - Tier3Z) * u;
                        h = h * (1.0 - rampWidth) + rampZ * rampWidth;
                    }
                }

                // 4 shallow land bridges crossing the circular moat on N/E/S/W axes so armies can march dry until flooded
                if (r >= MoatInnerR - 5.0 && r <= MoatOuterR + 5.0 && nearAxis < 13.0)
                {
                    double bridgeW = 1.0 - Smooth(8.0, 13.0, nearAxis);
                    double bridgeZ = Tier1Z + 0.15;
                    h = Math.Max(h, h * (1.0 - bridgeW) + bridgeZ * bridgeW);
                }

                // NW High Mountain Reservoir (bed 15.0 m, water 22.5 m -> giant cascade into N/W moat!)
                double nwBoxX = Smooth(-220.0, -206.0, x) * (1.0 - Smooth(-142.0, -128.0, x));
                double nwBoxY = Smooth(126.0, 138.0, y) * (1.0 - Smooth(198.0, 212.0, y));
                double nwMask = nwBoxX * nwBoxY;
                // Raise enclosing highland plateau around NW lake so water stays bottled until [B]
                double nwRimX = Smooth(-234.0, -214.0, x) * (1.0 - Smooth(-128.0, -110.0, x));
                double nwRimY = Smooth(114.0, 130.0, y) * (1.0 - Smooth(206.0, 224.0, y));
                double nwRim = nwRimX * nwRimY;
                if (nwRim > 0)
                    h = Math.Max(h, h * (1.0 - nwRim) + 25.4 * nwRim);
                if (nwMask > 0)
                {
                    double bed = ReservoirBedZ + 0.45 * Noise(x * 2.0, y * 2.0);
                    h = h * (1.0 - nwMask) + bed * nwMask;
                }

                // SE High Mountain Reservoir (bed 14.0 m, water 20.8 m -> floods S/E moat when [G] is triggered!)
                double seBoxX = Smooth(128.0, 142.0, x) * (1.0 - Smooth(206.0, 220.0, x));
                double seBoxY = Smooth(-212.0, -198.0, y) * (1.0 - Smooth(-138.0, -126.0, y));
                double seMask = seBoxX * seBoxY;
                double seRimX = Smooth(110.0, 128.0, x) * (1.0 - Smooth(214.0, 234.0, x));
                double seRimY = Smooth(-224.0, -206.0, y) * (1.0 - Smooth(-130.0, -114.0, y));
                double seRim = seRimX * seRimY;
                if (seRim > 0)
                    h = Math.Max(h, h * (1.0 - seRim) + 23.8 * seRim);
                if (seMask > 0)
                {
                    double bed = MidCisternBedZ + 0.45 * Noise(x * 2.0, y * 2.0);
                    h = h * (1.0 - seMask) + bed * seMask;
                }

                // Flat dry siege battery spurs outside all 4 cardinal camps
                void RaiseSpur(Vector2d spot, double rad, double targetZ)
                {
                    double d = Math.Sqrt((x - spot.x) * (x - spot.x) + (y - spot.y) * (y - spot.y)) / rad;
                    double m = 1.0 - Smooth(0.45, 1.15, d);
                    if (m > 0) h = h * (1.0 - m) + Math.Max(h, targetZ) * m;
                }
                RaiseSpur(CatapultSpot, 14.0, 6.2);
                RaiseSpur(WestCatapultSpot, 14.0, 6.2);
                RaiseSpur(new Vector2d(168.0, 42.0), 14.0, 6.0);
                RaiseSpur(new Vector2d(-168.0, -42.0), 14.0, 6.0);
                RaiseSpur(new Vector2d(42.0, -168.0), 14.0, 6.0);

                // Winding shallow northern moat-edge stream far east of NW dam
                if (x > -90.0 && x < 140.0 && y > 148.0 && y < 176.0)
                {
                    double dR = Math.Abs(y - RiverCenterY(x));
                    double rMask = 1.0 - Smooth(4.0, 9.5, dR);
                    if (rMask > 0)
                        h = h * (1.0 - rMask) + 1.65 * rMask;
                }

                BaseGround[ix, iy] = Ground[ix, iy] = Math.Clamp(h, -1.0, 46.0);
                Rubble[ix, iy] = 0.0;
            }
        }
        Version++;
    }

    private void GenerateCommander()
    {
        for (int iy = 0; iy < GridNodes; iy++)
        {
            double y = NodeCoordAt(iy);
            for (int ix = 0; ix < GridNodes; ix++)
            {
                double x = NodeCoordAt(ix);
                double r = Math.Sqrt(x * x + y * y);
                double ax = Math.Abs(x), ay = Math.Abs(y);

                // Expansive rolling countryside foreland (~3.2..6.8 m gentle meadows, low ridges, and river benches)
                double gentleHills = 1.55 * Noise(x * 0.55, y * 0.55) + 0.85 * Math.Sin(x * 0.014 + phaseB) * Math.Cos(y * 0.015 - phaseA);
                double forelandWave = Smooth(205.0, 255.0, r) * (1.0 - Smooth(395.0, 445.0, r));
                double h = ValleyZ + 0.75 * Noise(x * 0.7, y * 0.7) + forelandWave * (1.2 + gentleHills);

                // Grand outer alpine mountain bowl rising near +/-480 m with broad passes at the 4 distant siege camps
                double rim = Smooth(396.0, 476.0, Math.Max(ax, ay));
                double cardPass = Math.Exp(-Math.Pow(Math.Min(ax, ay) / 56.0, 2));
                h += rim * (34.0 + 16.0 * Noise(x * 0.55, y * 0.55)) * (1.0 - 0.58 * cardPass);

                // Keep cardinal country highways gently graded across the foreland so massive columns march cleanly
                double nearAxis = Math.Min(ax, ay);
                if (r > CommanderMoatOuterR + 4.0 && r < 430.0 && nearAxis < 22.0)
                {
                    double roadFlatten = 1.0 - Smooth(11.0, 22.0, nearAxis);
                    double roadTarget = ValleyZ + 0.45 + 0.35 * Math.Sin(r * 0.02);
                    h = h * (1.0 - roadFlatten * 0.75) + roadTarget * (roadFlatten * 0.75);
                }

                // Expanded Outer Ring plateau (Wall Maria city wards, R <= 162 m, z = 3.50 m)
                double t1Mask = 1.0 - Smooth(CommanderOuterRadius + 3.0, CommanderOuterRadius + 10.0, r);
                h = h * (1.0 - t1Mask) + CommanderTier1Z * t1Mask;

                // 28 m Great Circular Moat encircling the Grand Castle (R = 168..196 m, bed 0.20 m)
                double moatIn = Smooth(CommanderMoatInnerR - 4.5, CommanderMoatInnerR + 3.0, r);
                double moatOut = 1.0 - Smooth(CommanderMoatOuterR - 3.0, CommanderMoatOuterR + 5.0, r);
                double moatMask = moatIn * moatOut;
                if (moatMask > 0)
                    h = h * (1.0 - moatMask) + 0.20 * moatMask;

                // Expanded Middle Ring terrace (Wall Rose upper town, R <= 104 m, z = 12.50 m)
                double t2Mask = 1.0 - Smooth(CommanderMidRadius + 2.5, CommanderMidRadius + 16.0, r);
                h = h * (1.0 - t2Mask) + CommanderTier2Z * t2Mask;

                // Expanded Inner Sanctum plateau (Wall Sina High Citadel bailey, R <= 52 m, z = 23.00 m)
                double t3Mask = 1.0 - Smooth(CommanderInnerRadius + 2.0, CommanderInnerRadius + 19.0, r);
                h = h * (1.0 - t3Mask) + CommanderTier3Z * t3Mask;

                // 4 grand cardinal switchback avenues climbing smoothly across Tier 1 -> Tier 2 -> Tier 3
                if (nearAxis < 18.0)
                {
                    double rampWidth = 1.0 - Smooth(9.5, 17.5, nearAxis);
                    if (r >= CommanderMidRadius - 2.0 && r <= CommanderMidRadius + 28.0)
                    {
                        double u = Math.Clamp((r - (CommanderMidRadius - 1.0)) / 28.0, 0.0, 1.0);
                        double rampZ = CommanderTier2Z + (CommanderTier1Z - CommanderTier2Z) * u;
                        h = h * (1.0 - rampWidth) + rampZ * rampWidth;
                    }
                    if (r >= CommanderInnerRadius - 2.0 && r <= CommanderInnerRadius + 24.0)
                    {
                        double u = Math.Clamp((r - (CommanderInnerRadius - 1.0)) / 23.0, 0.0, 1.0);
                        double rampZ = CommanderTier3Z + (CommanderTier2Z - CommanderTier3Z) * u;
                        h = h * (1.0 - rampWidth) + rampZ * rampWidth;
                    }
                }

                // 4 arched stone causeways crossing the 28 m Great Moat on N/E/S/W axes (dry until sluices unleash floods!)
                if (r >= CommanderMoatInnerR - 6.0 && r <= CommanderMoatOuterR + 6.0 && nearAxis < 16.0)
                {
                    double bridgeW = 1.0 - Smooth(9.5, 15.5, nearAxis);
                    double bridgeZ = CommanderTier1Z + 1.05;
                    h = Math.Max(h, h * (1.0 - bridgeW) + bridgeZ * bridgeW);
                }

                // 4 Foreland Outpost knolls beside the 4 cardinal country highways (R = 268 m)
                foreach (FlankDir f in Enum.GetValues<FlankDir>())
                {
                    var op = ForelandOutpostCenter(f);
                    double dOp = Math.Sqrt((x - op.x) * (x - op.x) + (y - op.y) * (y - op.y)) / 26.0;
                    double opMask = 1.0 - Smooth(0.60, 1.15, dOp);
                    if (opMask > 0)
                        h = h * (1.0 - opMask) + 4.65 * opMask;
                }

                // Colossal NW Highland Reservoir (x in [-354..-226], y in [218..342], bed 18.0 m, water 26.5 m)
                double nwBoxX = Smooth(-354.0, -336.0, x) * (1.0 - Smooth(-240.0, -224.0, x));
                double nwBoxY = Smooth(218.0, 234.0, y) * (1.0 - Smooth(328.0, 344.0, y));
                double nwMask = nwBoxX * nwBoxY;
                double nwRimX = Smooth(-374.0, -348.0, x) * (1.0 - Smooth(-224.0, -202.0, x));
                double nwRimY = Smooth(200.0, 222.0, y) * (1.0 - Smooth(338.0, 362.0, y));
                double nwRim = nwRimX * nwRimY;
                if (nwRim > 0)
                    h = Math.Max(h, h * (1.0 - nwRim) + 29.8 * nwRim);
                if (nwMask > 0)
                {
                    double bed = CommanderNwBedZ + 0.50 * Noise(x * 1.6, y * 1.6);
                    h = h * (1.0 - nwMask) + bed * nwMask;
                }

                // Colossal SE Highland Reservoir (x in [226..354], y in [-342..-218], bed 16.8 m, water 24.8 m)
                double seBoxX = Smooth(224.0, 240.0, x) * (1.0 - Smooth(336.0, 354.0, x));
                double seBoxY = Smooth(-344.0, -328.0, y) * (1.0 - Smooth(-234.0, -218.0, y));
                double seMask = seBoxX * seBoxY;
                double seRimX = Smooth(202.0, 224.0, x) * (1.0 - Smooth(348.0, 374.0, x));
                double seRimY = Smooth(-362.0, -338.0, y) * (1.0 - Smooth(-222.0, -200.0, y));
                double seRim = seRimX * seRimY;
                if (seRim > 0)
                    h = Math.Max(h, h * (1.0 - seRim) + 28.0 * seRim);
                if (seMask > 0)
                {
                    double bed = CommanderSeBedZ + 0.50 * Noise(x * 1.6, y * 1.6);
                    h = h * (1.0 - seMask) + bed * seMask;
                }

                // Natural spillway gorge valleys sloping from NW/SE dam saddles toward the Great Moat
                void CarveGorge(Vector2d g0, Vector2d g1, double z0, double z1)
                {
                    var ab = g1 - g0;
                    double t = Math.Clamp((new Vector2d(x, y) - g0).Dot(ab) / Math.Max(1.0, ab.LengthSquared), 0.0, 1.0);
                    if (t <= 0.08) return; // keep upper dam rim sealed!
                    var c = g0 + ab * t;
                    double dist = Math.Sqrt((x - c.x) * (x - c.x) + (y - c.y) * (y - c.y));
                    double gm = (1.0 - Smooth(10.0, 24.0, dist)) * Smooth(0.08, 0.24, t);
                    if (gm > 0)
                    {
                        double gz = z0 * (1.0 - t) + z1 * t;
                        h = Math.Min(h, h * (1.0 - gm) + gz * gm);
                    }
                }
                CarveGorge(new Vector2d(-232.0, 222.0), new Vector2d(-132.0, 132.0), 12.0, 1.2);
                CarveGorge(new Vector2d(232.0, -222.0), new Vector2d(132.0, -132.0), 11.5, 1.2);

                // Flat dry siege battery spurs across all 4 outer foreland sectors
                void RaiseSpur(Vector2d spot, double rad, double targetZ)
                {
                    double d = Math.Sqrt((x - spot.x) * (x - spot.x) + (y - spot.y) * (y - spot.y)) / rad;
                    double m = 1.0 - Smooth(0.45, 1.15, d);
                    if (m > 0) h = h * (1.0 - m) + Math.Max(h, targetZ) * m;
                }
                RaiseSpur(CatapultSpot, 18.0, 6.6);
                RaiseSpur(WestCatapultSpot, 18.0, 6.6);
                RaiseSpur(new Vector2d(342.0, 82.0), 18.0, 6.4);
                RaiseSpur(new Vector2d(342.0, -82.0), 18.0, 6.4);
                RaiseSpur(new Vector2d(82.0, -342.0), 18.0, 6.4);
                RaiseSpur(new Vector2d(-82.0, -342.0), 18.0, 6.4);
                RaiseSpur(new Vector2d(-342.0, 82.0), 18.0, 6.4);
                RaiseSpur(new Vector2d(-342.0, -82.0), 18.0, 6.4);

                // Winding shallow northern & southern countryside streams with stone-ford road crossings
                if (x > -170.0 && x < 330.0 && y > 276.0 && y < 342.0)
                {
                    double dR = Math.Abs(y - RiverCenterY(x));
                    double rMask = 1.0 - Smooth(5.5, 13.0, dR);
                    double ford = ax < 16.0 ? 2.55 : 1.85;
                    if (rMask > 0)
                        h = h * (1.0 - rMask) + ford * rMask;
                }
                if (x > -330.0 && x < 170.0 && y > -342.0 && y < -276.0)
                {
                    double dR = Math.Abs(y - SouthStreamCenterY(x));
                    double rMask = 1.0 - Smooth(5.5, 13.0, dR);
                    double ford = ax < 16.0 ? 2.55 : 1.85;
                    if (rMask > 0)
                        h = h * (1.0 - rMask) + ford * rMask;
                }

                BaseGround[ix, iy] = Ground[ix, iy] = Math.Clamp(h, -1.0, 56.0);
                Rubble[ix, iy] = 0.0;
            }
        }
        Version++;
    }

    private void GenerateToybox()
    {
        for (int iy = 0; iy < GridNodes; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = 0; ix < GridNodes; ix++)
            {
                double x = NodeCoord(ix);
                double r = Math.Sqrt(x * x + y * y);
                double ax = Math.Abs(x), ay = Math.Abs(y);

                // Tight alpine valley bowl framing the 1-ring fortress on one screen
                double h = ValleyZ + 0.55 * Noise(x * 1.4, y * 1.4);
                double rim = Smooth(96.0, 168.0, r);
                double cardPass = Math.Exp(-Math.Pow(Math.Min(ax, ay) / 22.0, 2));
                h += rim * (26.0 + 10.0 * Noise(x * 0.9, y * 0.9)) * (1.0 - 0.50 * cardPass);

                // Courtyard inside single ring wall (R <= 48 m, z = 3.0 m)
                double yardMask = 1.0 - Smooth(ToyboxOuterRadius + 2.0, ToyboxOuterRadius + 6.0, r);
                h = h * (1.0 - yardMask) + Tier1Z * yardMask;

                // Tight circular moat (R = 51..65 m, bed 0.25 m)
                double moatIn = Smooth(ToyboxMoatInnerR - 3.0, ToyboxMoatInnerR + 2.0, r);
                double moatOut = 1.0 - Smooth(ToyboxMoatOuterR - 2.0, ToyboxMoatOuterR + 3.5, r);
                double moatMask = moatIn * moatOut;
                if (moatMask > 0)
                    h = h * (1.0 - moatMask) + MoatBedZ * moatMask;

                // Central Keep mound (R <= 20 m, z = 8.5 m) with 4 cardinal ramps
                double keepMask = 1.0 - Smooth(13.0, 22.0, r);
                h = h * (1.0 - keepMask) + ToyboxKeepZ * keepMask;

                double nearAxis = Math.Min(ax, ay);
                if (nearAxis < 10.0)
                {
                    double rampW = 1.0 - Smooth(5.5, 9.5, nearAxis);
                    if (r >= 13.0 && r <= 27.0)
                    {
                        double u = Math.Clamp((r - 13.0) / 14.0, 0.0, 1.0);
                        double rampZ = ToyboxKeepZ + (Tier1Z - ToyboxKeepZ) * u;
                        h = h * (1.0 - rampW) + rampZ * rampW;
                    }
                    // Shallow land bridges across moat so threats march dry until flooded
                    if (r >= ToyboxMoatInnerR - 4.0 && r <= ToyboxMoatOuterR + 4.0)
                    {
                        double bridgeZ = Tier1Z + 0.15;
                        h = Math.Max(h, h * (1.0 - rampW) + bridgeZ * rampW);
                    }
                }

                // Close perched NW Reservoir (bed 12.5 m, water 18.0 m, rim 20.2 m)
                double nwBoxX = Smooth(-100.0, -91.0, x) * (1.0 - Smooth(-62.0, -54.0, x));
                double nwBoxY = Smooth(52.0, 60.0, y) * (1.0 - Smooth(89.0, 98.0, y));
                double nwMask = nwBoxX * nwBoxY;
                double nwRimX = Smooth(-108.0, -97.0, x) * (1.0 - Smooth(-54.0, -45.0, x));
                double nwRimY = Smooth(45.0, 54.0, y) * (1.0 - Smooth(95.0, 106.0, y));
                double nwRim = nwRimX * nwRimY;
                if (nwRim > 0)
                    h = Math.Max(h, h * (1.0 - nwRim) + 20.2 * nwRim);
                if (nwMask > 0)
                {
                    double bed = ToyboxNwBedZ + 0.35 * Noise(x * 2.5, y * 2.5);
                    h = h * (1.0 - nwMask) + bed * nwMask;
                }

                // Close perched SE Reservoir (bed 11.5 m, water 17.0 m, rim 19.2 m)
                double seBoxX = Smooth(54.0, 62.0, x) * (1.0 - Smooth(91.0, 100.0, x));
                double seBoxY = Smooth(-98.0, -89.0, y) * (1.0 - Smooth(-60.0, -52.0, y));
                double seMask = seBoxX * seBoxY;
                double seRimX = Smooth(45.0, 54.0, x) * (1.0 - Smooth(97.0, 108.0, x));
                double seRimY = Smooth(-106.0, -95.0, y) * (1.0 - Smooth(-54.0, -45.0, y));
                double seRim = seRimX * seRimY;
                if (seRim > 0)
                    h = Math.Max(h, h * (1.0 - seRim) + 19.2 * seRim);
                if (seMask > 0)
                {
                    double bed = ToyboxSeBedZ + 0.35 * Noise(x * 2.5, y * 2.5);
                    h = h * (1.0 - seMask) + bed * seMask;
                }

                BaseGround[ix, iy] = Ground[ix, iy] = Math.Clamp(h, -1.0, 44.0);
                Rubble[ix, iy] = 0.0;
            }
        }
        Version++;
    }

    public double SampleHeight(double x, double y)
    {
        double fx = Math.Clamp((x + WorldHalfExtent) / GridCellSize, 0.0, GridNodes - 1.0001);
        double fy = Math.Clamp((y + WorldHalfExtent) / GridCellSize, 0.0, GridNodes - 1.0001);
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

    public TerrainHeightSnapshot SnapshotHeights()
    {
        var copy = new double[GridNodes, GridNodes];
        for (int iy = 0; iy < GridNodes; iy++)
            for (int ix = 0; ix < GridNodes; ix++)
                copy[ix, iy] = Ground[ix, iy] + Rubble[ix, iy];
        return new TerrainHeightSnapshot(copy, GridNodes, WorldHalfExtent, GridCellSize);
    }

    public double Dig(Vector2d center, double radius, double depth) =>
        Dig(center, radius, depth, out _);

    public double Dig(Vector2d center, double radius, double depth, out double clearedRubbleVolume)
    {
        double r2 = radius * radius;
        double volume = 0.0;
        clearedRubbleVolume = 0.0;
        int minX = Math.Max(0, (int)Math.Floor((center.x - radius + WorldHalfExtent) / GridCellSize));
        int maxX = Math.Min(GridNodes - 1, (int)Math.Ceiling((center.x + radius + WorldHalfExtent) / GridCellSize));
        int minY = Math.Max(0, (int)Math.Floor((center.y - radius + WorldHalfExtent) / GridCellSize));
        int maxY = Math.Min(GridNodes - 1, (int)Math.Ceiling((center.y + radius + WorldHalfExtent) / GridCellSize));

        for (int iy = minY; iy <= maxY; iy++)
        {
            double y = NodeCoordAt(iy);
            for (int ix = minX; ix <= maxX; ix++)
            {
                double x = NodeCoordAt(ix);
                double d2 = (x - center.x) * (x - center.x) + (y - center.y) * (y - center.y);
                if (d2 >= r2) continue;
                double u = Math.Sqrt(d2) / radius;
                double w = 1.0 - u * u * (3.0 - 2.0 * u);
                double remDepth = depth * w;

                // Clear settled masonry rubble first so players/pioneers can salvage stone piles and re-open drains
                if (Rubble[ix, iy] > 0.0)
                {
                    double rubCut = Math.Min(Rubble[ix, iy], remDepth);
                    if (rubCut > 0.0)
                    {
                        Rubble[ix, iy] -= rubCut;
                        clearedRubbleVolume += rubCut * GridCellArea;
                        remDepth -= rubCut;
                    }
                }

                if (remDepth > 0.0)
                {
                    double before = Ground[ix, iy];
                    double after = Math.Max(-1.0, before - remDepth);
                    double delta = before - after;
                    if (delta > 0)
                    {
                        Ground[ix, iy] = after;
                        volume += delta * GridCellArea;
                    }
                }
            }
        }
        if (volume > 0 || clearedRubbleVolume > 0)
        {
            TotalDugVolume += volume;
            Version++;
        }
        return volume;
    }

    /// <summary>Carves a physical approach trench segment between two points into the terrain heightfield.</summary>
    public double CarveTrenchSegment(Vector2d from, Vector2d to, double width = 6.5, double depth = 2.2)
    {
        double dist = from.Distance(to);
        if (dist < 1e-6)
            return Dig(from, width, depth);
        int samples = Math.Max(2, (int)Math.Ceiling(dist / 3.5) + 1);
        double total = 0.0;
        for (int i = 0; i < samples; i++)
        {
            double t = samples == 1 ? 0.0 : i / (double)(samples - 1);
            var pt = Vector2d.Lerp(from, to, t);
            total += Dig(pt, width, depth);
        }
        return total;
    }

    public double Raise(Vector2d center, double radius, double height)
    {
        double r2 = radius * radius;
        double volume = 0.0;
        double maxH = Mode.IsGrandLayout() ? 56.0 : 46.0;
        int minX = Math.Max(0, (int)Math.Floor((center.x - radius + WorldHalfExtent) / GridCellSize));
        int maxX = Math.Min(GridNodes - 1, (int)Math.Ceiling((center.x + radius + WorldHalfExtent) / GridCellSize));
        int minY = Math.Max(0, (int)Math.Floor((center.y - radius + WorldHalfExtent) / GridCellSize));
        int maxY = Math.Min(GridNodes - 1, (int)Math.Ceiling((center.y + radius + WorldHalfExtent) / GridCellSize));

        for (int iy = minY; iy <= maxY; iy++)
        {
            double y = NodeCoordAt(iy);
            for (int ix = minX; ix <= maxX; ix++)
            {
                double x = NodeCoordAt(ix);
                double d2 = (x - center.x) * (x - center.x) + (y - center.y) * (y - center.y);
                if (d2 >= r2) continue;
                double u = Math.Sqrt(d2) / radius;
                double w = 1.0 - u * u * (3.0 - 2.0 * u);
                double before = Ground[ix, iy];
                double after = Math.Min(maxH, before + height * w);
                double delta = after - before;
                if (delta > 0)
                {
                    Ground[ix, iy] = after;
                    volume += delta * GridCellArea;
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
    /// Raises the Rubble layer by distributing <paramref name="volume"/> (m^3) across a mound,
    /// capped to prevent tall vertical heightfield spikes while still physically damming water.
    /// </summary>
    public void AddRubbleMound(Vector2d center, double radius, double volume)
    {
        if (volume <= 0 || radius <= 0.1) return;
        double r2 = radius * radius;
        int minX = Math.Max(0, (int)Math.Floor((center.x - radius + WorldHalfExtent) / GridCellSize));
        int maxX = Math.Min(GridNodes - 1, (int)Math.Ceiling((center.x + radius + WorldHalfExtent) / GridCellSize));
        int minY = Math.Max(0, (int)Math.Floor((center.y - radius + WorldHalfExtent) / GridCellSize));
        int maxY = Math.Min(GridNodes - 1, (int)Math.Ceiling((center.y + radius + WorldHalfExtent) / GridCellSize));

        double weightSum = 0.0;
        for (int iy = minY; iy <= maxY; iy++)
        {
            double y = NodeCoordAt(iy);
            for (int ix = minX; ix <= maxX; ix++)
            {
                double x = NodeCoordAt(ix);
                double d2 = (x - center.x) * (x - center.x) + (y - center.y) * (y - center.y);
                if (d2 >= r2) continue;
                double u = Math.Sqrt(d2) / radius;
                weightSum += 1.0 - u * u * (3.0 - 2.0 * u);
            }
        }
        if (weightSum <= 1e-6) return;
        double scale = volume / (weightSum * GridCellArea);
        for (int iy = minY; iy <= maxY; iy++)
        {
            double y = NodeCoordAt(iy);
            for (int ix = minX; ix <= maxX; ix++)
            {
                double x = NodeCoordAt(ix);
                double d2 = (x - center.x) * (x - center.x) + (y - center.y) * (y - center.y);
                if (d2 >= r2) continue;
                double u = Math.Sqrt(d2) / radius;
                double w = 1.0 - u * u * (3.0 - 2.0 * u);
                double add = Math.Min(w * scale, 2.2);
                Rubble[ix, iy] = Math.Min(4.0, Rubble[ix, iy] + add);
            }
        }
        Version++;
    }

    /// <summary>
    /// Restores the breached NW or SE dam rim back to BaseGround so Waterworks / IronFloodgates / Commander sluices
    /// (or Toybox sluices) can reseal and refill the elevated reservoir for another flood wave.
    /// </summary>
    public bool RestoreDamRim(bool isNorthwest)
    {
        Vector2d a, b;
        double width;
        if (Mode == SiegeMode.Toybox)
        {
            a = isNorthwest ? new Vector2d(-68.0, 66.0) : new Vector2d(68.0, -66.0);
            b = isNorthwest ? new Vector2d(-48.0, 48.0) : new Vector2d(48.0, -48.0);
            width = 18.0;
        }
        else if (Mode.IsGrandLayout())
        {
            a = isNorthwest ? new Vector2d(-242.0, 232.0) : new Vector2d(242.0, -232.0);
            b = isNorthwest ? new Vector2d(-134.0, 134.0) : new Vector2d(134.0, -134.0);
            width = 36.0;
        }
        else
        {
            a = isNorthwest ? new Vector2d(-144.0, 138.0) : new Vector2d(144.0, -138.0);
            b = isNorthwest ? new Vector2d(-92.0, 92.0) : new Vector2d(92.0, -92.0);
            width = 28.0;
        }
        var seg = new Segment2d(a, b);
        double widthSq = width * width;
        bool changed = false;

        for (int iy = 0; iy < GridNodes; iy++)
        {
            double y = NodeCoordAt(iy);
            for (int ix = 0; ix < GridNodes; ix++)
            {
                double x = NodeCoordAt(ix);
                var p = new Vector2d(x, y);
                if (seg.DistanceSquared(p) > widthSq) continue;
                if (Ground[ix, iy] < BaseGround[ix, iy] - 0.01)
                {
                    Ground[ix, iy] = BaseGround[ix, iy];
                    changed = true;
                }
            }
        }
        if (changed) Version++;
        return changed;
    }

    private static DMesh3? BuildTinFromHeights(double[] heights, int nodes, double halfExtent, double cellSize, double epsilon)
    {
        var grid = new HeightGrid(heights, nodes, nodes, -halfExtent, -halfExtent, cellSize);
        var tin = new TerrainGridTin { Grid = grid, Epsilon = epsilon };
        tin.Compute();
        return tin.Result != null && tin.Result.TriangleCount > 0 ? tin.Result : null;
    }

    /// <summary>Builds a simplified Z-up TIN DMesh3 from Ground+Rubble via HeightGrid + TerrainGridTin.</summary>
    public DMesh3? BuildTin(double epsilon = 0.75)
    {
        var heights = new double[GridNodes * GridNodes];
        for (int iy = 0; iy < GridNodes; iy++)
            for (int ix = 0; ix < GridNodes; ix++)
                heights[ix + GridNodes * iy] = Effective(ix, iy);
        return BuildTinFromHeights(heights, GridNodes, WorldHalfExtent, GridCellSize, epsilon);
    }

    /// <summary>Runs geometry3Sharp's TerrainGridTin and TerrainBasins on the current effective terrain.</summary>
    public TerrainAnalysis AnalyzeBasins(double epsilon = 0.75)
    {
        var tin = BuildTin(epsilon: epsilon);
        if (tin == null)
            return new TerrainAnalysis(0, double.NaN, 0, false);

        var basins = new TerrainBasins { Terrain = tin, UpAxis = TerrainUpAxis.Z };
        basins.Compute();
        if (basins.Status != TerrainBasinsStatus.Ok)
            return new TerrainAnalysis(0, double.NaN, tin.TriangleCount, false);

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
        return new TerrainAnalysis(count, double.IsFinite(topSpill) ? topSpill : NwReservoirWaterZ, tin.TriangleCount, true);
    }

    /// <summary>Extracts topographic iso-elevation contour lines from an immutable height snapshot via TerrainContours.</summary>
    public static IReadOnlyList<TerrainContourLine> ComputeContoursFromSnapshot(
        TerrainHeightSnapshot snapshot,
        double interval = 4.0,
        IReadOnlyList<double>? explicitLevels = null,
        double tinEpsilon = 0.85)
    {
        var tin = BuildTinFromHeights(snapshot.CopyFlatHeights(), snapshot.Nodes, snapshot.HalfExtent, snapshot.CellSize, tinEpsilon);
        if (tin == null) return Array.Empty<TerrainContourLine>();

        var contours = new TerrainContours(tin)
        {
            Interval = interval,
            Levels = explicitLevels,
            UpAxis = TerrainUpAxis.Z
        };
        return contours.Compute() && contours.Status == TerrainContoursStatus.Ok
            ? contours.Lines
            : Array.Empty<TerrainContourLine>();
    }

    /// <summary>Extracts topographic iso-elevation contour lines via geometry3Sharp's TerrainContours.</summary>
    public IReadOnlyList<TerrainContourLine> ComputeContours(double interval = 4.0, IReadOnlyList<double>? explicitLevels = null, double tinEpsilon = 0.85) =>
        ComputeContoursFromSnapshot(SnapshotHeights(), interval, explicitLevels, tinEpsilon);
}
