using g3;
using gs;

namespace LanternLane.Vigil.Core.Siege;

public enum FlankDir { North = 0, East = 1, South = 2, West = 3 }
public enum SiegeMode { Citadel = 0, Toybox = 1 }

public readonly record struct TerrainAnalysis(int BasinCount, double TopSpillLevel, int TinTriangles, bool Ok);

/// <summary>Immutable copy of effective terrain heights (Ground + Rubble) safe to read from background threads.</summary>
public sealed class TerrainHeightSnapshot
{
    private readonly double[,] heights;

    internal TerrainHeightSnapshot(double[,] heights)
    {
        this.heights = heights;
    }

    public double SampleHeight(double x, double y)
    {
        double fx = Math.Clamp((x + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize, 0.0, SiegeTerrain.Nodes - 1.0001);
        double fy = Math.Clamp((y + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize, 0.0, SiegeTerrain.Nodes - 1.0001);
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
}

/// <summary>
/// Deterministic 512x512 m (HalfExtent = 256 m, 129x129 heightfield @ 4.0 m cell size)
/// concentric Attack-on-Titan alpine fortress valley (Z-up: x east, y north, z up).
///
/// Supports two modes:
///   - Citadel: 3-ring fortress (Maria R=112 m, Rose R=66 m, Sina R=32 m) + dual reservoirs
///   - Toybox:  tight 1-ring "Kleine Festung" (R=44 m, moat R=51..65 m, close perched NW/SE lakes)
/// </summary>
public sealed class SiegeTerrain
{
    public const int Nodes = 129;
    public const int Cells = Nodes - 1;
    public const double HalfExtent = 256.0;
    public const double Extent = HalfExtent * 2.0;
    public const double CellSize = Extent / Cells; // 4.0 m
    public const double CellArea = CellSize * CellSize; // 16.0 m^2

    // Concentric Attack-on-Titan ring radii (meters from center 0,0)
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

    // 3 towering vertical district elevations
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
    public readonly double[,] BaseGround = new double[Nodes, Nodes];
    public readonly double[,] Ground = new double[Nodes, Nodes];
    public readonly double[,] Rubble = new double[Nodes, Nodes];

    public readonly Vector2d DamSaddle;        // NW reservoir breach point (floods N/W moat!)
    public readonly Vector2d MiddleDamSaddle;  // SE reservoir breach point (floods S/E moat!)
    public readonly Vector2d MoatPlug;         // North river-to-moat earthen plug
    public readonly Vector2d CatapultSpot;     // NE flank battery spur
    public readonly Vector2d WestCatapultSpot; // NW flank battery spur

    public double ActiveOuterRadius => Mode == SiegeMode.Toybox ? ToyboxOuterRadius : OuterRadius;
    public double ActiveMoatInnerR => Mode == SiegeMode.Toybox ? ToyboxMoatInnerR : MoatInnerR;
    public double ActiveMoatOuterR => Mode == SiegeMode.Toybox ? ToyboxMoatOuterR : MoatOuterR;
    public double ActiveCampRadius => Mode == SiegeMode.Toybox ? ToyboxCampRadius : CampRadius;
    public double KeepBaseZ => Mode == SiegeMode.Toybox ? ToyboxKeepZ : Tier3Z;
    public int ActiveRingCount => Mode == SiegeMode.Toybox ? 1 : 3;
    public double NwReservoirWaterZ => Mode == SiegeMode.Toybox ? ToyboxNwWaterZ : ReservoirWaterZ;
    public double SeReservoirWaterZ => Mode == SiegeMode.Toybox ? ToyboxSeWaterZ : MidCisternWaterZ;

    public double TierZ(int tier) => Mode == SiegeMode.Toybox ? Tier1Z : TierBaseZ(tier);
    public double RingRadius(int tier) => Mode == SiegeMode.Toybox ? ToyboxOuterRadius : TierRadius(tier);

    public int Version { get; private set; }
    public double TotalDugVolume { get; private set; }
    public double TotalRaisedVolume { get; private set; }

    private readonly double phaseA;
    private readonly double phaseB;

    public SiegeTerrain(uint seed, SiegeMode mode = SiegeMode.Citadel)
    {
        Seed = seed;
        Mode = mode;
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

    public static Vector2d FlankUnit(FlankDir dir) => dir switch
    {
        FlankDir.North => new Vector2d(0.0, 1.0),
        FlankDir.East => new Vector2d(1.0, 0.0),
        FlankDir.South => new Vector2d(0.0, -1.0),
        _ => new Vector2d(-1.0, 0.0)
    };

    public static Vector2d FlankCampCenter(FlankDir dir) => FlankUnit(dir) * CampRadius;
    public Vector2d ActiveFlankCampCenter(FlankDir dir) => FlankUnit(dir) * ActiveCampRadius;

    public static double TierBaseZ(int tier) => tier == 1 ? Tier1Z : tier == 2 ? Tier2Z : Tier3Z;
    public static double TierRadius(int tier) => tier == 1 ? OuterRadius : tier == 2 ? MidRadius : InnerRadius;

    public static FlankDir ClassifyFlank(double x, double y)
    {
        if (Math.Abs(y) >= Math.Abs(x))
            return y >= 0 ? FlankDir.North : FlankDir.South;
        return x >= 0 ? FlankDir.East : FlankDir.West;
    }

    public double RiverCenterY(double x) => 160.0 + 9.0 * Math.Sin(x * 0.022 + phaseA);

    /// <summary>Cardinal dirt approach roads running radially from the 4 siege camps toward the gates.</summary>
    public double RoadCenterX(double y) => 6.0 * Math.Sin(y * 0.025 + phaseB * 0.5);

    public double Effective(int ix, int iy) => Ground[ix, iy] + Rubble[ix, iy];

    public double CellBed(int cx, int cy) =>
        0.25 * (Effective(cx, cy) + Effective(cx + 1, cy) + Effective(cx, cy + 1) + Effective(cx + 1, cy + 1));

    public double CellRubble(int cx, int cy) =>
        0.25 * (Rubble[cx, cy] + Rubble[cx + 1, cy] + Rubble[cx, cy + 1] + Rubble[cx + 1, cy + 1]);

    public double SampleRubble(double x, double y)
    {
        double fx = Math.Clamp((x + HalfExtent) / CellSize, 0.0, Nodes - 1.0001);
        double fy = Math.Clamp((y + HalfExtent) / CellSize, 0.0, Nodes - 1.0001);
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
        double x = CellCenterCoord(cx);
        double y = CellCenterCoord(cy);
        double r = Math.Sqrt(x * x + y * y);
        return r >= ActiveMoatInnerR && r <= ActiveMoatOuterR;
    }

    public bool InNorthwestReservoir(double x, double y) => Mode == SiegeMode.Toybox
        ? x >= -94.0 && x <= -60.0 && y >= 58.0 && y <= 92.0
        : x >= -212.0 && x <= -138.0 && y >= 132.0 && y <= 204.0;

    public bool InEastCistern(double x, double y) => Mode == SiegeMode.Toybox
        ? x >= 60.0 && x <= 94.0 && y >= -92.0 && y <= -58.0
        : x >= 138.0 && x <= 212.0 && y >= -204.0 && y <= -132.0;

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
        for (int iy = 0; iy < Nodes; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = 0; ix < Nodes; ix++)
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

    private void GenerateToybox()
    {
        for (int iy = 0; iy < Nodes; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = 0; ix < Nodes; ix++)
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

    public TerrainHeightSnapshot SnapshotHeights()
    {
        var copy = new double[Nodes, Nodes];
        for (int iy = 0; iy < Nodes; iy++)
            for (int ix = 0; ix < Nodes; ix++)
                copy[ix, iy] = Ground[ix, iy] + Rubble[ix, iy];
        return new TerrainHeightSnapshot(copy);
    }

    public double Dig(Vector2d center, double radius, double depth) =>
        Dig(center, radius, depth, out _);

    public double Dig(Vector2d center, double radius, double depth, out double clearedRubbleVolume)
    {
        double r2 = radius * radius;
        double volume = 0.0;
        clearedRubbleVolume = 0.0;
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
                double remDepth = depth * w;

                // Clear settled masonry rubble first so players can salvage stone piles and re-open drains
                if (Rubble[ix, iy] > 0.0)
                {
                    double rubCut = Math.Min(Rubble[ix, iy], remDepth);
                    if (rubCut > 0.0)
                    {
                        Rubble[ix, iy] -= rubCut;
                        clearedRubbleVolume += rubCut * CellArea;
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
                        volume += delta * CellArea;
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
                double after = Math.Min(46.0, before + height * w);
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
    /// Raises the Rubble layer by distributing <paramref name="volume"/> (m^3) across a mound,
    /// capped to prevent tall vertical heightfield spikes while still physically damming water.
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
                double add = Math.Min(w * scale, 2.2);
                Rubble[ix, iy] = Math.Min(4.0, Rubble[ix, iy] + add);
            }
        }
        Version++;
    }

    /// <summary>
    /// Restores the breached NW or SE dam rim back to BaseGround so Waterworks / IronFloodgates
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
        else
        {
            a = isNorthwest ? new Vector2d(-144.0, 138.0) : new Vector2d(144.0, -138.0);
            b = isNorthwest ? new Vector2d(-92.0, 92.0) : new Vector2d(92.0, -92.0);
            width = 28.0;
        }
        var seg = new Segment2d(a, b);
        double widthSq = width * width;
        bool changed = false;

        for (int iy = 0; iy < Nodes; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = 0; ix < Nodes; ix++)
            {
                double x = NodeCoord(ix);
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

    /// <summary>Builds a simplified Z-up TIN DMesh3 from Ground+Rubble (or BaseGround) via HeightGrid + TerrainGridTin.</summary>
    public DMesh3? BuildTin(bool useBaseGround = false, double epsilon = 0.75)
    {
        var heights = new double[Nodes * Nodes];
        for (int iy = 0; iy < Nodes; iy++)
            for (int ix = 0; ix < Nodes; ix++)
                heights[ix + Nodes * iy] = useBaseGround ? BaseGround[ix, iy] : Effective(ix, iy);

        var grid = new HeightGrid(heights, Nodes, Nodes, -HalfExtent, -HalfExtent, CellSize);
        var tin = new TerrainGridTin { Grid = grid, Epsilon = epsilon };
        tin.Compute();
        return tin.Result != null && tin.Result.TriangleCount > 0 ? tin.Result : null;
    }

    /// <summary>Runs geometry3Sharp's TerrainGridTin and TerrainBasins on the current effective terrain.</summary>
    public TerrainAnalysis AnalyzeBasins(double epsilon = 0.75)
    {
        var tin = BuildTin(useBaseGround: false, epsilon: epsilon);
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
        return new TerrainAnalysis(count, double.IsFinite(topSpill) ? topSpill : ReservoirWaterZ, tin.TriangleCount, true);
    }

    /// <summary>Extracts topographic iso-elevation contour lines via geometry3Sharp's TerrainContours.</summary>
    public IReadOnlyList<TerrainContourLine> ComputeContours(double interval = 4.0, IReadOnlyList<double>? explicitLevels = null, double tinEpsilon = 0.85)
    {
        var tin = BuildTin(useBaseGround: false, epsilon: tinEpsilon);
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

    /// <summary>Computes exact earthworks cut/fill/net volume between BaseGround and current effective terrain.</summary>
    public (double CutVolume, double FillVolume, double NetVolume, bool Ok) ComputeEarthworksVolume(double tinEpsilon = 0.85)
    {
        var before = BuildTin(useBaseGround: true, epsilon: tinEpsilon);
        var after = BuildTin(useBaseGround: false, epsilon: tinEpsilon);
        if (before == null || after == null)
            return (0.0, 0.0, 0.0, false);

        var diff = new TerrainVolumeDifference(before, after) { UpAxis = TerrainUpAxis.Z };
        bool ok = diff.Compute();
        return (diff.CutVolume, diff.FillVolume, diff.NetVolume, ok);
    }

    /// <summary>Computes elevation statistics over a 2D polygon region via TerrainPolygonStatistics.</summary>
    public PolygonHeightStatistics? ComputeRegionStatistics(Polygon2d region, double tinEpsilon = 0.85)
    {
        var tin = BuildTin(useBaseGround: false, epsilon: tinEpsilon);
        if (tin == null || region.VertexCount < 3) return null;

        var outer = new Polygon2d(region);
        if (outer.IsClockwise) outer.Reverse();
        var stats = new TerrainPolygonStatistics(tin, new[] { new GeneralPolygon2d(outer) })
        {
            UpAxis = TerrainUpAxis.Z
        };
        return stats.Compute() && stats.Results.Count > 0 ? stats.Results[0] : null;
    }

    /// <summary>
    /// Grades an engineered cut or fill slope along a toe polyline using TerrainSlopeDesign,
    /// rasterizing the resulting composite TIN back onto Ground[,].
    /// </summary>
    public bool GradeSlope(IReadOnlyList<Vector3d> toeLine, double slopeRatio, bool isCut, SlopeToe.Sides side = SlopeToe.Sides.Outside)
    {
        if (toeLine.Count < 2 || slopeRatio <= 0.0 || !double.IsFinite(slopeRatio))
            return false;

        var tin = BuildTin(useBaseGround: false, epsilon: 0.85);
        if (tin == null) return false;

        var toe = SlopeToe.Constant(new List<Vector3d>(toeLine), closed: false, side, SlopeSpec.Ratio(slopeRatio));
        var design = new TerrainSlopeDesign
        {
            Toes = new List<SlopeToe> { toe },
            Terrain = tin,
            BuildComposite = true,
            CompositeKind = TerrainSlopeDesign.CompositeKinds.Full,
            Direction = isCut ? TerrainSlopeDesign.Directions.Cut : TerrainSlopeDesign.Directions.Fill,
            Tolerance = 0.4,
            MaxFanDirections = 64
        };

        bool ok = design.Compute();
        if (!ok || design.Composite == null || design.Composite.TriangleCount == 0)
            return false;

        var modBox = design.SlopeSurface != null && design.SlopeSurface.TriangleCount > 0
            ? design.SlopeSurface.CachedBounds
            : design.Composite.CachedBounds;
        var tree = new DMeshAABBTree3(design.Composite, autoBuild: true);

        int minX = Math.Max(0, (int)Math.Floor((modBox.Min.x - CellSize + HalfExtent) / CellSize));
        int maxX = Math.Min(Nodes - 1, (int)Math.Ceiling((modBox.Max.x + CellSize + HalfExtent) / CellSize));
        int minY = Math.Max(0, (int)Math.Floor((modBox.Min.y - CellSize + HalfExtent) / CellSize));
        int maxY = Math.Min(Nodes - 1, (int)Math.Ceiling((modBox.Max.y + CellSize + HalfExtent) / CellSize));

        bool changed = false;
        for (int iy = minY; iy <= maxY; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = minX; ix <= maxX; ix++)
            {
                double x = NodeCoord(ix);
                var ray = new Ray3d(new Vector3d(x, y, 500.0), new Vector3d(0.0, 0.0, -1.0));
                int tid = tree.FindNearestHitTriangle(ray);
                if (tid == DMesh3.InvalidID) continue;
                var hit = MeshQueries.TriangleIntersection(design.Composite, tid, ray);
                if (hit == null) continue;
                double newZ = 500.0 - hit.RayParameter;
                if (!double.IsFinite(newZ)) continue;
                if (Math.Abs(newZ - Ground[ix, iy]) > 1e-3)
                {
                    if (newZ < Ground[ix, iy]) TotalDugVolume += (Ground[ix, iy] - newZ) * CellArea;
                    else TotalRaisedVolume += (newZ - Ground[ix, iy]) * CellArea;
                    Ground[ix, iy] = newZ;
                    changed = true;
                }
            }
        }
        if (changed) Version++;
        return true;
    }
}
