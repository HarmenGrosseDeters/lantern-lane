using g3;

namespace LanternLane.Vigil.Core.Siege;

/// <summary>
/// Fast 2D virtual-pipe shallow-water simulation on the 128x128 (512x512 m) grid.
/// Powers dual opposite cliffside reservoirs (NW &amp; SE High Lakes) that pour into the
/// 360-degree circular moat encircling the citadel when breached.
/// </summary>
public sealed class SiegeWater
{
    public const int Cells = SiegeTerrain.Cells;
    private const double PipeArea = 16.0;
    private const double Gravity = 9.81;
    private const double Damping = 0.992;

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

                // 1. NW High Mountain Reservoir (z = 22.5 m)
                if (terrain.InNorthwestReservoir(x, y) && b < SiegeTerrain.ReservoirWaterZ)
                {
                    Depth[cx, cy] = SiegeTerrain.ReservoirWaterZ - b;
                    continue;
                }

                // 2. SE High Mountain Reservoir (z = 20.8 m)
                if (terrain.InEastCistern(x, y) && b < SiegeTerrain.MidCisternWaterZ)
                {
                    Depth[cx, cy] = SiegeTerrain.MidCisternWaterZ - b;
                    continue;
                }

                // 3. Shallow fordable northern stream east of the NW dam
                if (x > -88.0 && x < 138.0 && y > 149.0 && y < 175.0)
                {
                    double distRiver = Math.Abs(y - terrain.RiverCenterY(x));
                    if (distRiver < 5.5)
                    {
                        double targetSurface = 2.02;
                        if (targetSurface > b)
                            Depth[cx, cy] = targetSurface - b;
                    }
                }
            }
        }
    }

    public void Step(double dt, double springMultiplier = 1.0)
    {
        SyncBed();
        double clampedDt = Math.Clamp(dt, 0.0, 0.05);
        if (clampedDt <= 0) return;

        const int substeps = 2;
        double subDt = clampedDt / substeps;
        double accel = PipeArea * Gravity * subDt / SiegeTerrain.CellSize;
        double area = SiegeTerrain.CellArea;
        double springRate = 0.28 * Math.Max(0.1, springMultiplier);

        for (int s = 0; s < substeps; s++)
        {
            // Headwater spring feeding NW high reservoir (x in [-196,-156], y in [156,192])
            for (int cy = 103; cy <= 112; cy++)
            {
                for (int cx = 15; cy < Cells && cx <= 25; cx++)
                {
                    double surf = bed[cx, cy] + Depth[cx, cy];
                    if (surf < SiegeTerrain.ReservoirWaterZ + 0.15 && bed[cx, cy] < SiegeTerrain.ReservoirWaterZ - 0.6)
                        Depth[cx, cy] += Math.Min(springRate * subDt, SiegeTerrain.ReservoirWaterZ + 0.15 - surf);
                }
            }

            // Headwater spring feeding SE high reservoir (x in [156,196], y in [-192,-156])
            for (int cy = 15; cy <= 25; cy++)
            {
                for (int cx = 103; cx <= 112; cx++)
                {
                    double surf = bed[cx, cy] + Depth[cx, cy];
                    if (surf < SiegeTerrain.MidCisternWaterZ + 0.15 && bed[cx, cy] < SiegeTerrain.MidCisternWaterZ - 0.6)
                        Depth[cx, cy] += Math.Min(springRate * subDt, SiegeTerrain.MidCisternWaterZ + 0.15 - surf);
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
                    double avgD = Math.Max(0.22, nextDepth);
                    VelX[cx, cy] = Math.Clamp(qx / (SiegeTerrain.CellSize * avgD), -14.0, 14.0);
                    VelY[cx, cy] = Math.Clamp(qy / (SiegeTerrain.CellSize * avgD), -14.0, 14.0);
                }
            }

            // 3. Gentle perimeter drainage so floods never pile up against outer world edge
            for (int i = 0; i < Cells; i++)
            {
                if (bed[0, i] < 10.0) Depth[0, i] *= 0.85;
                if (bed[Cells - 1, i] < 10.0) Depth[Cells - 1, i] *= 0.85;
                if (bed[i, 0] < 10.0) Depth[i, 0] *= 0.85;
                if (bed[i, Cells - 1] < 10.0) Depth[i, Cells - 1] *= 0.85;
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
        int cx = Math.Clamp((int)Math.Floor((x + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize), 0, Cells - 1);
        int cy = Math.Clamp((int)Math.Floor((y + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize), 0, Cells - 1);
        return Depth[cx, cy];
    }

    public (double Depth, Vector2d Velocity, double SurfaceZ) FlowAt(Vector2d p)
    {
        int cx = Math.Clamp((int)Math.Floor((p.x + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize), 0, Cells - 1);
        int cy = Math.Clamp((int)Math.Floor((p.y + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize), 0, Cells - 1);
        double d = Depth[cx, cy];
        return (d, new Vector2d(VelX[cx, cy], VelY[cx, cy]), bed[cx, cy] + d);
    }
}
