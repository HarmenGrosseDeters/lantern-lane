using g3;
using gs;

namespace LanternLane.Vigil.Core.AlpineSiege;

public readonly record struct AlpineTerrainAnalysis(int BasinCount, double TopSpillLevel, int TinTriangles, bool Ok);

public sealed record AlpineTrapAnchor(
    int Id,
    string Label,
    int Side, // 0 = West, 1 = East, -1 = Center
    int Tier, // 1, 2, or 3
    Vector3d Position,
    Vector2d FlowDir);

public sealed record AlpineBridgeSpec(
    int Id,
    string Label,
    int Side, // 0 = West, 1 = East
    double CenterX,
    double SouthY,
    double NorthY,
    double HalfWidth,
    double DeckZ);

/// <summary>Immutable copy of effective alpine heights (Ground + Rubble) safe to read from background threads.</summary>
public sealed class AlpineHeightSnapshot
{
    private readonly double[,] heights;

    internal AlpineHeightSnapshot(double[,] heights)
    {
        this.heights = heights;
    }

    public double SampleHeight(double x, double y)
    {
        double fx = Math.Clamp((x + AlpineTerrain.HalfExtent) / AlpineTerrain.CellSize, 0.0, AlpineTerrain.Nodes - 1.0001);
        double fy = Math.Clamp((y + AlpineTerrain.HalfExtent) / AlpineTerrain.CellSize, 0.0, AlpineTerrain.Nodes - 1.0001);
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

    internal double[] CopyFlatHeights()
    {
        var flat = new double[AlpineTerrain.Nodes * AlpineTerrain.Nodes];
        for (int iy = 0; iy < AlpineTerrain.Nodes; iy++)
            for (int ix = 0; ix < AlpineTerrain.Nodes; ix++)
                flat[ix + AlpineTerrain.Nodes * iy] = heights[ix, iy];
        return flat;
    }
}

/// <summary>
/// Deterministic 640x640 m (129x129 nodes @ 5.0 m cell size) stepped mountainside amphitheater
/// climbing over 200 m from the deep chasm floor (-18 m) past twin gorge viaducts (26 m),
/// Terrace 1 (42 m), mid-cliff hairpin switchbacks (42->84 m), Terrace 2 (84 m),
/// upper cliff switchbacks (84->126 m), Terrace 3 High Alpine Keep (126 m),
/// up to the Glacial Reservoir (194 m water / 202 m dam) and alpine peaks (~220 m).
/// </summary>
public sealed class AlpineTerrain
{
    public const int Nodes = 129;
    public const int Cells = Nodes - 1;
    public const double HalfExtent = 320.0;
    public const double Extent = HalfExtent * 2.0;
    public const double CellSize = Extent / Cells; // 5.0 m
    public const double CellArea = CellSize * CellSize; // 25.0 m^2

    public const double ValleyZ = 6.0;
    public const double ChasmZ = -18.0;
    public const double BridgeDeckZ = 26.0;
    public const double Tier1Z = 42.0;
    public const double Tier2Z = 84.0;
    public const double Tier3Z = 126.0;
    public const double ReservoirBedZ = 178.0;
    public const double ReservoirWaterZ = 194.0;
    public const double DamCrestZ = 202.0;
    public const double PeakMaxZ = 224.0;

    public const double BridgeSouthY = -178.0;
    public const double BridgeNorthY = -124.0;
    public const double BridgeHalfWidth = 8.5;
    public const double WestBridgeX = -72.0;
    public const double EastBridgeX = 72.0;

    public const double Tier1WallY = -88.0;
    public const double Tier2WallY = 54.0;
    public const double KeepGateY = 140.0;
    public const double KeepCenterY = 170.0;

    public readonly uint Seed;
    public readonly double[,] BaseGround = new double[Nodes, Nodes];
    public readonly double[,] Ground = new double[Nodes, Nodes];
    public readonly double[,] Rubble = new double[Nodes, Nodes];
    public readonly bool[,] RoadMask = new bool[Nodes, Nodes];

    public readonly AlpineBridgeSpec[] Bridges;
    public readonly AlpineTrapAnchor[] RockslideChutes;
    public readonly AlpineTrapAnchor[] MillstoneChutes;
    public readonly AlpineTrapAnchor[] PitchCauldrons;
    public readonly AlpineTrapAnchor[] LedgeSweepers;
    public readonly AlpineTrapAnchor[] BallistaMounts;
    public readonly AlpineTrapAnchor[] SluiceGates;
    public readonly Vector2d MainDamBreachCenter = new(0.0, 228.0);
    public readonly Vector3d[] EnemySpawnPoints;
    public readonly Vector3d KeepPos = new(0.0, KeepCenterY, Tier3Z);
    public readonly IReadOnlyList<Vector3d[]> RoadPolylines;

    public int Version { get; private set; }
    public double TotalRubbleVolume { get; private set; }

    public double MinElevation { get; private set; }
    public double MaxElevation { get; private set; }

    public AlpineTerrain(uint seed = 7)
    {
        Seed = seed;

        Bridges = new[]
        {
            new AlpineBridgeSpec(0, "West Viaduct", 0, WestBridgeX, BridgeSouthY, BridgeNorthY, BridgeHalfWidth, BridgeDeckZ),
            new AlpineBridgeSpec(1, "East Viaduct", 1, EastBridgeX, BridgeSouthY, BridgeNorthY, BridgeHalfWidth, BridgeDeckZ)
        };

        var roads = BuildRoadPolylines();
        RoadPolylines = roads;

        EnemySpawnPoints = new[]
        {
            new Vector3d(-96.0, -250.0, ValleyZ),
            new Vector3d(-24.0, -258.0, ValleyZ),
            new Vector3d( 24.0, -258.0, ValleyZ),
            new Vector3d( 96.0, -250.0, ValleyZ)
        };

        GenerateAmphitheater(roads);

        RockslideChutes = new[]
        {
            new AlpineTrapAnchor(0, "West Switchback Chute", 0, 1, new Vector3d(-118.0, -18.0, 88.0), new Vector2d(0.45, -0.89).Normalized),
            new AlpineTrapAnchor(1, "East Switchback Chute", 1, 1, new Vector3d( 118.0, -18.0, 88.0), new Vector2d(-0.45, -0.89).Normalized),
            new AlpineTrapAnchor(2, "West Upper Chute",      0, 2, new Vector3d(-66.0,  112.0, 134.0), new Vector2d(0.32, -0.95).Normalized),
            new AlpineTrapAnchor(3, "East Upper Chute",      1, 2, new Vector3d( 66.0,  112.0, 134.0), new Vector2d(-0.32, -0.95).Normalized)
        };

        MillstoneChutes = new[]
        {
            new AlpineTrapAnchor(0, "West Hairpin Roll", 0, 2, new Vector3d(-44.0, 24.0, Tier2Z + 2.2), new Vector2d(-0.62, -0.78).Normalized),
            new AlpineTrapAnchor(1, "East Hairpin Roll", 1, 2, new Vector3d( 44.0, 24.0, Tier2Z + 2.2), new Vector2d( 0.62, -0.78).Normalized),
            new AlpineTrapAnchor(2, "West Upper Roll",   0, 3, new Vector3d(-12.0, 134.0, Tier3Z + 2.2), new Vector2d(-0.82, -0.57).Normalized),
            new AlpineTrapAnchor(3, "East Upper Roll",   1, 3, new Vector3d( 12.0, 134.0, Tier3Z + 2.2), new Vector2d( 0.82, -0.57).Normalized)
        };

        PitchCauldrons = new[]
        {
            new AlpineTrapAnchor(0, "West Switchback Pitch", 0, 2, new Vector3d(-72.0, 10.0, Tier2Z), new Vector2d(-0.35, -0.94).Normalized),
            new AlpineTrapAnchor(1, "East Switchback Pitch", 1, 2, new Vector3d( 72.0, 10.0, Tier2Z), new Vector2d( 0.35, -0.94).Normalized),
            new AlpineTrapAnchor(2, "West Approach Pitch",   0, 1, new Vector3d(-72.0, -68.0, Tier1Z), new Vector2d(0.0, -1.0)),
            new AlpineTrapAnchor(3, "East Approach Pitch",   1, 1, new Vector3d( 72.0, -68.0, Tier1Z), new Vector2d(0.0, -1.0)),
            new AlpineTrapAnchor(4, "Central Tier-2 Pitch", -1, 2, new Vector3d(  0.0,  52.0, Tier2Z), new Vector2d(0.0, -1.0)),
            new AlpineTrapAnchor(5, "Upper Keep Switchback Pitch", -1, 3, new Vector3d(0.0, 118.0, Tier3Z - 6.0), new Vector2d(0.0, -1.0))
        };

        LedgeSweepers = new[]
        {
            new AlpineTrapAnchor(0, "West Hairpin Sweeper", 0, 1, new Vector3d(-112.0, -36.0, SampleHeight(-112.0, -36.0)), new Vector2d(-0.85, -0.52).Normalized),
            new AlpineTrapAnchor(1, "East Hairpin Sweeper", 1, 1, new Vector3d( 112.0, -36.0, SampleHeight( 112.0, -36.0)), new Vector2d( 0.85, -0.52).Normalized),
            new AlpineTrapAnchor(2, "West Upper Sweeper",   0, 2, new Vector3d(-52.0,  104.0, SampleHeight(-52.0,  104.0)), new Vector2d(-0.92, -0.39).Normalized),
            new AlpineTrapAnchor(3, "East Upper Sweeper",   1, 2, new Vector3d( 52.0,  104.0, SampleHeight( 52.0,  104.0)), new Vector2d( 0.92, -0.39).Normalized)
        };

        BallistaMounts = new[]
        {
            new AlpineTrapAnchor(0, "T1 West Bastion", 0, 1, new Vector3d(-104.0, Tier1WallY, Tier1Z + 14.5), new Vector2d(0.25, -0.97).Normalized),
            new AlpineTrapAnchor(1, "T1 East Bastion", 1, 1, new Vector3d( 104.0, Tier1WallY, Tier1Z + 14.5), new Vector2d(-0.25, -0.97).Normalized),
            new AlpineTrapAnchor(2, "T2 West Bastion", 0, 2, new Vector3d(-66.0,  Tier2WallY, Tier2Z + 15.5), new Vector2d(0.20, -0.98).Normalized),
            new AlpineTrapAnchor(3, "T2 East Bastion", 1, 2, new Vector3d( 66.0,  Tier2WallY, Tier2Z + 15.5), new Vector2d(-0.20, -0.98).Normalized),
            new AlpineTrapAnchor(4, "Keep West Eyrie", 0, 3, new Vector3d(-32.0,  KeepGateY,  Tier3Z + 18.0), new Vector2d(0.18, -0.98).Normalized),
            new AlpineTrapAnchor(5, "Keep East Eyrie", 1, 3, new Vector3d( 32.0,  KeepGateY,  Tier3Z + 18.0), new Vector2d(-0.18, -0.98).Normalized)
        };

        SluiceGates = new[]
        {
            new AlpineTrapAnchor(0, "West Glacial Sluice", 0, 3, new Vector3d(-98.0, 224.0, ReservoirWaterZ), new Vector2d(-0.22, -0.98).Normalized),
            new AlpineTrapAnchor(1, "East Glacial Sluice", 1, 3, new Vector3d( 98.0, 224.0, ReservoirWaterZ), new Vector2d( 0.22, -0.98).Normalized)
        };
    }

    public static double NodeCoord(int i) => -HalfExtent + i * CellSize;

    public double Effective(int ix, int iy) => Ground[ix, iy] + Rubble[ix, iy];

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

    public Vector2d SampleGradient(double x, double y)
    {
        const double eps = CellSize * 0.5;
        double gx = (SampleHeight(x + eps, y) - SampleHeight(x - eps, y)) / (2.0 * eps);
        double gy = (SampleHeight(x, y + eps) - SampleHeight(x, y - eps)) / (2.0 * eps);
        return new Vector2d(gx, gy);
    }

    public bool IsOnRoad(double x, double y)
    {
        int ix = Math.Clamp((int)Math.Round((x + HalfExtent) / CellSize), 0, Nodes - 1);
        int iy = Math.Clamp((int)Math.Round((y + HalfExtent) / CellSize), 0, Nodes - 1);
        return RoadMask[ix, iy];
    }

    public bool IsInChasm(double x, double y) =>
        y > BridgeSouthY && y < BridgeNorthY && Math.Abs(x) < 162.0;

    public AlpineHeightSnapshot SnapshotHeights()
    {
        var copy = new double[Nodes, Nodes];
        for (int iy = 0; iy < Nodes; iy++)
            for (int ix = 0; ix < Nodes; ix++)
                copy[ix, iy] = Ground[ix, iy] + Rubble[ix, iy];
        return new AlpineHeightSnapshot(copy);
    }

    public void AddRubbleMound(Vector2d center, double radius, double volume)
    {
        if (volume <= 0.0 || radius <= 0.1) return;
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
                double add = Math.Min(w * scale, 2.8);
                Rubble[ix, iy] = Math.Min(5.0, Rubble[ix, iy] + add);
            }
        }
        TotalRubbleVolume += volume;
        Version++;
    }

    /// <summary>Carves a permanent breach notch through the high alpine dam crest at y = 228 m.</summary>
    public bool CarveMainDamBreach()
    {
        bool changed = false;
        for (int iy = 0; iy < Nodes; iy++)
        {
            double y = NodeCoord(iy);
            if (y < 208.0 || y > 248.0) continue;
            for (int ix = 0; ix < Nodes; ix++)
            {
                double x = NodeCoord(ix);
                if (Math.Abs(x) > 52.0) continue;
                double u = Math.Abs(x) / 52.0;
                double depth = (1.0 - u * u) * 26.0;
                double target = DamCrestZ - depth;
                if (Ground[ix, iy] > target)
                {
                    Ground[ix, iy] = target;
                    changed = true;
                }
            }
        }
        if (changed) Version++;
        return changed;
    }

    private static List<Vector3d[]> BuildRoadPolylines()
    {
        var list = new List<Vector3d[]>();

        // South valley staging -> viaduct south abutments
        list.Add(new[]
        {
            new Vector3d(-96.0, -252.0, ValleyZ),
            new Vector3d(-72.0, -225.0, ValleyZ + 1.5),
            new Vector3d(-72.0, BridgeSouthY, BridgeDeckZ)
        });
        list.Add(new[]
        {
            new Vector3d( 96.0, -252.0, ValleyZ),
            new Vector3d( 72.0, -225.0, ValleyZ + 1.5),
            new Vector3d( 72.0, BridgeSouthY, BridgeDeckZ)
        });
        list.Add(new[]
        {
            new Vector3d(-24.0, -258.0, ValleyZ),
            new Vector3d(-72.0, -225.0, ValleyZ + 1.5)
        });
        list.Add(new[]
        {
            new Vector3d( 24.0, -258.0, ValleyZ),
            new Vector3d( 72.0, -225.0, ValleyZ + 1.5)
        });

        // Viaduct north abutments -> Tier 1 gatehouses
        list.Add(new[]
        {
            new Vector3d(-72.0, BridgeNorthY, BridgeDeckZ),
            new Vector3d(-72.0, -98.0, Tier1Z),
            new Vector3d(-72.0, -58.0, Tier1Z)
        });
        list.Add(new[]
        {
            new Vector3d( 72.0, BridgeNorthY, BridgeDeckZ),
            new Vector3d( 72.0, -98.0, Tier1Z),
            new Vector3d( 72.0, -58.0, Tier1Z)
        });

        // Outer cliff Goat Trails (fallback when a viaduct is dropped!)
        list.Add(new[]
        {
            new Vector3d(-96.0, -238.0, ValleyZ),
            new Vector3d(-158.0, -206.0, 12.0),
            new Vector3d(-176.0, -172.0, 20.0),
            new Vector3d(-176.0, -130.0, 30.0),
            new Vector3d(-158.0, -100.0, 38.0),
            new Vector3d(-112.0, -96.0, Tier1Z),
            new Vector3d(-72.0, -96.0, Tier1Z)
        });
        list.Add(new[]
        {
            new Vector3d( 96.0, -238.0, ValleyZ),
            new Vector3d( 158.0, -206.0, 12.0),
            new Vector3d( 176.0, -172.0, 20.0),
            new Vector3d( 176.0, -130.0, 30.0),
            new Vector3d( 158.0, -100.0, 38.0),
            new Vector3d( 112.0, -96.0, Tier1Z),
            new Vector3d( 72.0, -96.0, Tier1Z)
        });

        // Mid-cliff hairpin switchbacks (Tier 1 -> Tier 2: 42 m climb!)
        list.Add(new[]
        {
            new Vector3d(-72.0, -58.0, Tier1Z),
            new Vector3d(-112.0, -36.0, 56.0),
            new Vector3d(-34.0, -10.0, 69.0),
            new Vector3d(-72.0, 10.0, 80.0),
            new Vector3d(-44.0, 24.0, Tier2Z)
        });
        list.Add(new[]
        {
            new Vector3d( 72.0, -58.0, Tier1Z),
            new Vector3d( 112.0, -36.0, 56.0),
            new Vector3d( 34.0, -10.0, 69.0),
            new Vector3d( 72.0, 10.0, 80.0),
            new Vector3d( 44.0, 24.0, Tier2Z)
        });

        // Upper switchbacks (Tier 2 -> Tier 3 Keep: 42 m climb!)
        list.Add(new[]
        {
            new Vector3d(-18.0, 78.0, Tier2Z),
            new Vector3d(-52.0, 104.0, 103.0),
            new Vector3d(-18.0, 126.0, 120.0),
            new Vector3d(0.0, 136.0, Tier3Z)
        });
        list.Add(new[]
        {
            new Vector3d( 18.0, 78.0, Tier2Z),
            new Vector3d( 52.0, 104.0, 103.0),
            new Vector3d( 18.0, 126.0, 120.0),
            new Vector3d(0.0, 136.0, Tier3Z)
        });

        return list;
    }

    private void GenerateAmphitheater(IReadOnlyList<Vector3d[]> roads)
    {
        double minZ = double.PositiveInfinity;
        double maxZ = double.NegativeInfinity;
        double seedPhase = (Seed % 97) * 0.13;

        for (int iy = 0; iy < Nodes; iy++)
        {
            double y = NodeCoord(iy);
            for (int ix = 0; ix < Nodes; ix++)
            {
                double x = NodeCoord(ix);
                double ax = Math.Abs(x);

                double noise =
                    2.6 * Math.Sin(x * 0.029 + seedPhase) * Math.Cos(y * 0.031 - seedPhase * 0.7) +
                    1.3 * Math.Sin((x + y) * 0.067 + seedPhase * 1.4);

                // Base stepped amphitheater escarpment profile climbing North (+Y)
                double z;
                if (y < -180.0)
                {
                    z = ValleyZ + noise * 0.45 + Math.Max(0.0, (-260.0 - y) * 0.14);
                }
                else if (y < -124.0)
                {
                    // Deep gorge chasm (44 m below viaduct deck!)
                    double t = (y - (-151.0)) / 27.0;
                    double bank = Math.Clamp(t * t * t * t, 0.0, 1.0);
                    double floor = ChasmZ + noise * 0.35;
                    z = Lerp(floor, y < -151.0 ? ValleyZ : Tier1Z, bank * 0.35);
                    if (Math.Abs(y + 151.0) > 20.0)
                        z = Lerp(z, y < -151.0 ? ValleyZ : Tier1Z, SmoothStep(20.0, 27.0, Math.Abs(y + 151.0)));
                }
                else if (y < -58.0)
                {
                    z = Tier1Z + noise * 0.25;
                }
                else if (y < 22.0)
                {
                    double u = SmoothStep(-58.0, 22.0, y);
                    z = Lerp(Tier1Z, Tier2Z, u) + noise * 0.55;
                }
                else if (y < 82.0)
                {
                    z = Tier2Z + noise * 0.22;
                }
                else if (y < 135.0)
                {
                    double u = SmoothStep(82.0, 135.0, y);
                    z = Lerp(Tier2Z, Tier3Z, u) + noise * 0.50;
                }
                else if (y < 200.0)
                {
                    z = Tier3Z + noise * 0.20;
                }
                else
                {
                    double u = SmoothStep(200.0, 226.0, y);
                    z = Lerp(Tier3Z, DamCrestZ + 6.0, u) + noise * 0.90;
                }

                // Amphitheater flanking mountain walls wrapping the sides (West & East)
                double wingStart = y < -120.0 ? 185.0 : y < 30.0 ? 148.0 : y < 135.0 ? 120.0 : 96.0;
                if (ax > wingStart)
                {
                    double w = SmoothStep(wingStart, HalfExtent, ax);
                    double ridge = (48.0 + 38.0 * SmoothStep(-180.0, 220.0, y)) * w * w;
                    z = Math.Min(PeakMaxZ, z + ridge + Math.Abs(noise) * 3.5 * w);
                }

                // Flatten fortified terraces cleanly
                if (y >= -120.0 && y <= -58.0 && ax <= 126.0)
                    z = Lerp(z, Tier1Z, SmoothStep(126.0, 108.0, ax));
                if (y >= 24.0 && y <= 82.0 && ax <= 92.0)
                    z = Lerp(z, Tier2Z, SmoothStep(92.0, 74.0, ax));
                if (y >= 136.0 && y <= 196.0 && ax <= 62.0)
                    z = Lerp(z, Tier3Z, SmoothStep(62.0, 44.0, ax));

                // Carve twin dramatic Mountain Spillway Gorges from the Glacial Dam straight to the Chasm
                double spillX = SpillwayCenterAbsX(y);
                if (y >= -162.0 && y <= 232.0)
                {
                    double dSpill = Math.Abs(ax - spillX);
                    if (dSpill < 20.0)
                    {
                        double w = 1.0 - SmoothStep(6.0, 20.0, dSpill);
                        double spillFloor = SpillwayFloorZ(y);
                        z = Lerp(z, Math.Min(z, spillFloor), w);
                    }
                }

                // Carve the High Alpine Cirque Reservoir (y = 228..308, z bed = 178 m, water = 194 m)
                if (y >= 218.0 && y <= 316.0)
                {
                    double dx = ax / 122.0;
                    double dy = (y - 268.0) / 38.0;
                    double r2 = dx * dx + dy * dy;
                    if (r2 < 1.0)
                    {
                        double bowl = 1.0 - SmoothStep(0.42, 1.0, Math.Sqrt(r2));
                        z = Lerp(z, ReservoirBedZ, bowl);
                    }
                    // Curved alpine dam crest holding the water cleanly at y = 225 m until sluices open
                    double damDist = Math.Abs(y - (226.0 - 0.0005 * ax * ax));
                    if (ax < 126.0 && damDist < 10.0)
                    {
                        double w = 1.0 - SmoothStep(3.5, 10.0, damDist);
                        z = Lerp(z, DamCrestZ, w);
                    }
                    // Towering glacial peak backdrop north of the lake
                    if (y > 294.0)
                    {
                        double p = SmoothStep(294.0, 320.0, y);
                        double peak = 210.0 + 14.0 * Math.Cos(x * 0.022 + seedPhase);
                        z = Math.Max(z, Lerp(z, Math.Min(PeakMaxZ, peak), p));
                    }
                }

                // Blend carved roads & switchbacks with smooth traversable grades
                double bestRoadDist = double.PositiveInfinity;
                double bestRoadZ = z;
                foreach (var poly in roads)
                {
                    for (int s = 0; s < poly.Length - 1; s++)
                    {
                        var a = poly[s];
                        var b = poly[s + 1];
                        var ab = b.xy - a.xy;
                        double len2 = ab.LengthSquared;
                        if (len2 < 1e-6) continue;
                        double t = Math.Clamp((new Vector2d(x, y) - a.xy).Dot(ab) / len2, 0.0, 1.0);
                        var cp = a.xy + ab * t;
                        double d = cp.Distance(new Vector2d(x, y));
                        if (d < bestRoadDist)
                        {
                            bestRoadDist = d;
                            bestRoadZ = a.z + (b.z - a.z) * t;
                        }
                    }
                }

                if (bestRoadDist < 15.0)
                {
                    double w = 1.0 - SmoothStep(7.2, 15.0, bestRoadDist);
                    z = Lerp(z, bestRoadZ, w);
                    if (bestRoadDist < 8.5)
                        RoadMask[ix, iy] = true;
                }

                // Keep canyon floor strictly depressed under both viaduct bridge decks!
                if (y > BridgeSouthY + 4.0 && y < BridgeNorthY - 4.0 && ax < 156.0)
                {
                    z = Math.Min(z, ChasmZ + 2.5);
                }

                // Keep river channel along the bottom of the chasm slightly sloped toward center drain
                if (y > -162.0 && y < -140.0 && ax < 168.0)
                {
                    double chW = 1.0 - SmoothStep(4.0, 11.0, Math.Abs(y + 151.0));
                    z = Lerp(z, ChasmZ - 0.8 + (ax / 170.0) * 1.5, chW);
                }

                Ground[ix, iy] = z;
                BaseGround[ix, iy] = z;
                if (z < minZ) minZ = z;
                if (z > maxZ) maxZ = z;
            }
        }

        MinElevation = minZ;
        MaxElevation = maxZ;
    }

    public static double SpillwayCenterAbsX(double y)
    {
        if (y >= 135.0) return Lerp(126.0, 98.0, SmoothStep(135.0, 224.0, y));
        if (y >= -58.0) return Lerp(128.0, 126.0, SmoothStep(-58.0, 135.0, y));
        return Lerp(132.0, 128.0, SmoothStep(-162.0, -58.0, y));
    }

    private static double SpillwayFloorZ(double y)
    {
        if (y >= 224.0) return ReservoirWaterZ - 4.0;
        if (y >= 135.0) return Lerp(122.0, 186.0, SmoothStep(135.0, 224.0, y));
        if (y >= 22.0)  return Lerp(74.0, 122.0, SmoothStep(22.0, 135.0, y));
        if (y >= -58.0) return Lerp(36.0, 74.0, SmoothStep(-58.0, 22.0, y));
        return Lerp(ChasmZ, 36.0, SmoothStep(-155.0, -58.0, y));
    }

    private static DMesh3? BuildTinFromHeights(double[] heights, double epsilon)
    {
        var grid = new HeightGrid(heights, Nodes, Nodes, -HalfExtent, -HalfExtent, CellSize);
        var tin = new TerrainGridTin { Grid = grid, Epsilon = epsilon };
        tin.Compute();
        return tin.Result != null && tin.Result.TriangleCount > 0 ? tin.Result : null;
    }

    public DMesh3? BuildTin(double epsilon = 1.1)
    {
        var heights = new double[Nodes * Nodes];
        for (int iy = 0; iy < Nodes; iy++)
            for (int ix = 0; ix < Nodes; ix++)
                heights[ix + Nodes * iy] = Effective(ix, iy);
        return BuildTinFromHeights(heights, epsilon);
    }

    public AlpineTerrainAnalysis AnalyzeBasins(double epsilon = 1.2)
    {
        var tin = BuildTin(epsilon);
        if (tin == null)
            return new AlpineTerrainAnalysis(0, double.NaN, 0, false);

        var basins = new TerrainBasins { Terrain = tin, UpAxis = TerrainUpAxis.Z };
        basins.Compute();
        if (basins.Status != TerrainBasinsStatus.Ok)
            return new AlpineTerrainAnalysis(0, double.NaN, tin.TriangleCount, false);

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
        return new AlpineTerrainAnalysis(count, double.IsFinite(topSpill) ? topSpill : ReservoirWaterZ, tin.TriangleCount, true);
    }

    public static IReadOnlyList<TerrainContourLine> ComputeContoursFromSnapshot(
        AlpineHeightSnapshot snapshot,
        double interval = 12.0,
        double tinEpsilon = 1.4)
    {
        var tin = BuildTinFromHeights(snapshot.CopyFlatHeights(), tinEpsilon);
        if (tin == null) return Array.Empty<TerrainContourLine>();

        var contours = new TerrainContours(tin)
        {
            Interval = interval,
            UpAxis = TerrainUpAxis.Z
        };
        return contours.Compute() && contours.Status == TerrainContoursStatus.Ok
            ? contours.Lines
            : Array.Empty<TerrainContourLine>();
    }

    public IReadOnlyList<TerrainContourLine> ComputeContours(double interval = 12.0, double tinEpsilon = 1.4) =>
        ComputeContoursFromSnapshot(SnapshotHeights(), interval, tinEpsilon);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double SmoothStep(double e0, double e1, double x)
    {
        double t = Math.Clamp((x - e0) / (e1 - e0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
}
