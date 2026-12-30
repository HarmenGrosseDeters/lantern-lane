using g3;

namespace LanternLane.Vigil.Core.Siege;

/// <summary>
/// Fast 2D virtual-pipe shallow-water simulation on the 80x80 cell grid.
/// Supports dual elevated cliffside reservoirs (NW High Reservoir + East Cistern),
/// a lively northern river, and a dry outer moat that floods on dam/plug breach.
/// Guarantees non-negative finite depths via proportional outflow scaling.
/// </summary>
public sealed class SiegeWater
{
    public const int Cells = SiegeTerrain.Cells;
    private const double PipeArea = 0.72;
    private const double Gravity = 9.81;
    private const double Damping = 0.985;

    public readonly double[,] Depth = new double[Cells, Cells];
    public readonly double[,] VelX = new double[Cells, Cells];
    public readonly double[,] VelY = new double[Cells, Cells];

    private readonly double[,] bed = new double[Cells, Cells];
    private readonly double[,] flowL = new double[Cells, Cells];
    private readonly double[,] flowR = new double[Cells, Cells];
    private readonly double[,] flowD = new double[Cells, Cells];
    private readonly double[,] flowU = new double[Cells, Cells];

    private readonly SiegeTerrain terrain;
    private int terrainVersion = -1;

    public SiegeWater(SiegeTerrain terrain)
    {
        this.terrain = terrain;
        SyncBed();
        SeedInitialWater();
    }

    public double Bed(int cx, int cy) => bed[cx, cy];

    public void SyncBed()
    {
        if (terrainVersion == terrain.Version) return;
        for (int cy = 0; cy < Cells; cy++)
            for (int cx = 0; cx < Cells; cx++)
                bed[cx, cy] = terrain.CellBed(cx, cy);
        terrainVersion = terrain.Version;
    }

    private void SeedInitialWater()
    {
        for (int cy = 0; cy < Cells; cy++)
        {
            double y = SiegeTerrain.CellCenterCoord(cy);
            for (int cx = 0; cx < Cells; cx++)
            {
                double x = SiegeTerrain.CellCenterCoord(cx);
                double b = bed[cx, cy];

                // 1. Northwest High Mountain Reservoir (z = 13.80 m)
                if (terrain.InNorthwestReservoir(x, y) && b < SiegeTerrain.ReservoirWaterZ)
                {
                    Depth[cx, cy] = SiegeTerrain.ReservoirWaterZ - b;
                    continue;
                }

                // 2. East Cliffside Sluice Cistern (z = 12.60 m)
                if (terrain.InEastCistern(x, y) && b < SiegeTerrain.MidCisternWaterZ)
                {
                    Depth[cx, cy] = SiegeTerrain.MidCisternWaterZ - b;
                    continue;
                }

                // 3. Shallow fordable river across the northern approach (below MoatPlug!)
                double distRiver = Math.Abs(y - terrain.RiverCenterY(x));
                if (x > -16.5 && y >= 27.0 && y <= 34.0 && distRiver < 2.8)
                {
                    double slope = (x + SiegeTerrain.HalfExtent) / SiegeTerrain.Extent;
                    double targetSurface = 1.58 - 0.28 * slope;
                    if (targetSurface > b)
                        Depth[cx, cy] = targetSurface - b;
                }
            }
        }
    }

    public void Step(double dt)
    {
        SyncBed();
        double clampedDt = Math.Clamp(dt, 0.0, 0.05);
        if (clampedDt <= 0) return;

        const int substeps = 2;
        double subDt = clampedDt / substeps;
        double accel = PipeArea * Gravity * subDt / SiegeTerrain.CellSize;
        double area = SiegeTerrain.CellArea;

        for (int s = 0; s < substeps; s++)
        {
            // Headwater spring feeding NW high reservoir
            for (int cy = 62; cy <= 68; cy++)
            {
                for (int cx = 8; cx <= 16; cx++)
                {
                    double surf = bed[cx, cy] + Depth[cx, cy];
                    if (surf < SiegeTerrain.ReservoirWaterZ + 0.08 && bed[cx, cy] < SiegeTerrain.ReservoirWaterZ - 0.3)
                        Depth[cx, cy] += Math.Min(0.10 * subDt, SiegeTerrain.ReservoirWaterZ + 0.08 - surf);
                }
            }

            // Headwater spring feeding East cliff cistern
            for (int cy = 38; cy <= 44; cy++)
            {
                for (int cx = 64; cx <= 70; cx++)
                {
                    double surf = bed[cx, cy] + Depth[cx, cy];
                    if (surf < SiegeTerrain.MidCisternWaterZ + 0.08 && bed[cx, cy] < SiegeTerrain.MidCisternWaterZ - 0.3)
                        Depth[cx, cy] += Math.Min(0.08 * subDt, SiegeTerrain.MidCisternWaterZ + 0.08 - surf);
                }
            }

            // 1. Update virtual pipe fluxes
            for (int cy = 0; cy < Cells; cy++)
            {
                for (int cx = 0; cx < Cells; cx++)
                {
                    double d = Depth[cx, cy];
                    double h = bed[cx, cy] + d;

                    double fL = cx > 0 ? Math.Max(0.0, flowL[cx, cy] * Damping + accel * (h - (bed[cx - 1, cy] + Depth[cx - 1, cy]))) : 0.0;
                    double fR = cx < Cells - 1 ? Math.Max(0.0, flowR[cx, cy] * Damping + accel * (h - (bed[cx + 1, cy] + Depth[cx + 1, cy]))) : 0.0;
                    double fD = cy > 0 ? Math.Max(0.0, flowD[cx, cy] * Damping + accel * (h - (bed[cx, cy - 1] + Depth[cx, cy - 1]))) : 0.0;
                    double fU = cy < Cells - 1 ? Math.Max(0.0, flowU[cx, cy] * Damping + accel * (h - (bed[cx, cy + 1] + Depth[cx, cy + 1]))) : 0.0;

                    double sumOut = fL + fR + fD + fU;
                    if (sumOut > 1e-12)
                    {
                        double k = Math.Min(1.0, (d * area) / (sumOut * subDt));
                        fL *= k; fR *= k; fD *= k; fU *= k;
                    }
                    else
                    {
                        fL = fR = fD = fU = 0.0;
                    }

                    flowL[cx, cy] = fL;
                    flowR[cx, cy] = fR;
                    flowD[cx, cy] = fD;
                    flowU[cx, cy] = fU;
                }
            }

            // 2. Apply net inflow - outflow and compute velocity vectors
            for (int cy = 0; cy < Cells; cy++)
            {
                for (int cx = 0; cx < Cells; cx++)
                {
                    double inL = cx > 0 ? flowR[cx - 1, cy] : 0.0;
                    double inR = cx < Cells - 1 ? flowL[cx + 1, cy] : 0.0;
                    double inD = cy > 0 ? flowU[cx, cy - 1] : 0.0;
                    double inU = cy < Cells - 1 ? flowD[cx, cy + 1] : 0.0;

                    double outSum = flowL[cx, cy] + flowR[cx, cy] + flowD[cx, cy] + flowU[cx, cy];
                    double inSum = inL + inR + inD + inU;

                    double nextDepth = Depth[cx, cy] + (inSum - outSum) * subDt / area;
                    if (!double.IsFinite(nextDepth) || nextDepth < 0.0) nextDepth = 0.0;
                    Depth[cx, cy] = nextDepth;

                    double qx = 0.5 * ((inL - flowL[cx, cy]) + (flowR[cx, cy] - inR));
                    double qy = 0.5 * ((inD - flowD[cx, cy]) + (flowU[cx, cy] - inU));
                    double avgD = Math.Max(0.14, nextDepth);
                    VelX[cx, cy] = Math.Clamp(qx / (SiegeTerrain.CellSize * avgD), -10.0, 10.0);
                    VelY[cx, cy] = Math.Clamp(qy / (SiegeTerrain.CellSize * avgD), -10.0, 10.0);
                }
            }

            // 3. Open drainage along eastern and northern valley exits
            for (int i = 0; i < Cells; i++)
            {
                if (bed[Cells - 1, i] < 4.5) Depth[Cells - 1, i] *= 0.84;
                if (bed[Cells - 2, i] < 4.5) Depth[Cells - 2, i] *= 0.92;
                if (bed[i, Cells - 1] < 4.5) Depth[i, Cells - 1] *= 0.85;
            }
        }
    }

    public double TotalVolume()
    {
        double sum = 0.0;
        for (int cy = 0; cy < Cells; cy++)
            for (int cx = 0; cx < Cells; cx++)
                sum += Depth[cx, cy];
        return sum * SiegeTerrain.CellArea;
    }

    public double MoatVolume()
    {
        double sum = 0.0;
        for (int cy = 0; cy < Cells; cy++)
            for (int cx = 0; cx < Cells; cx++)
                if (terrain.InMoat(cx, cy))
                    sum += Depth[cx, cy];
        return sum * SiegeTerrain.CellArea;
    }

    public double SampleDepth(double x, double y)
    {
        double fx = Math.Clamp((x + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize - 0.5, 0.0, Cells - 1.0001);
        double fy = Math.Clamp((y + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize - 0.5, 0.0, Cells - 1.0001);
        int cx = (int)fx, cy = (int)fy;
        double tx = fx - cx, ty = fy - cy;
        double d00 = Depth[cx, cy], d10 = Depth[cx + 1, cy], d01 = Depth[cx, cy + 1], d11 = Depth[cx + 1, cy + 1];
        return (d00 + (d10 - d00) * tx) * (1.0 - ty) + (d01 + (d11 - d01) * tx) * ty;
    }

    public (double SurfaceZ, double Depth, Vector2d Velocity) FlowAt(Vector2d pos)
    {
        double fx = Math.Clamp((pos.x + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize - 0.5, 0.0, Cells - 1.0001);
        double fy = Math.Clamp((pos.y + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize - 0.5, 0.0, Cells - 1.0001);
        int cx = (int)fx, cy = (int)fy;
        double d = SampleDepth(pos.x, pos.y);
        double b = terrain.SampleHeight(pos.x, pos.y);
        return (b + d, d, new Vector2d(VelX[cx, cy], VelY[cx, cy]));
    }
}
