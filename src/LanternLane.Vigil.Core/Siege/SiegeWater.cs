using g3;

namespace LanternLane.Vigil.Core.Siege;

/// <summary>
/// Fast 2D virtual-pipe shallow-water simulation on the 64x64 cell grid.
/// Guarantees non-negative finite depths via proportional outflow scaling.
/// </summary>
public sealed class SiegeWater
{
    public const int Cells = SiegeTerrain.Cells;
    private const double PipeArea = 0.62;
    private const double Gravity = 9.81;
    private const double Damping = 0.986;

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

                // Fill the elevated northern reservoir behind the earthen dam
                if (y >= 9.6 && y <= 21.8 && x >= -12.6 && x <= 10.6 && b < SiegeTerrain.ReservoirWaterZ)
                {
                    Depth[cx, cy] = SiegeTerrain.ReservoirWaterZ - b;
                    continue;
                }

                // Prime a shallow lively river flowing across the valley floor (below the moat plug!)
                double distRiver = Math.Abs(y - terrain.RiverCenterY(x));
                if (y >= 4.2 && y <= 7.8 && distRiver < 2.2)
                {
                    double slope = (x + SiegeTerrain.HalfExtent) / SiegeTerrain.Extent;
                    double targetSurface = 1.72 - 0.30 * slope;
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
            // Steady spring feeding the reservoir headwaters (capped so water never floods off infinitely)
            for (int cy = 53; cy <= 58; cy++)
            {
                for (int cx = 22; cx <= 38; cx++)
                {
                    double surf = bed[cx, cy] + Depth[cx, cy];
                    if (surf < SiegeTerrain.ReservoirWaterZ + 0.08 && bed[cx, cy] < SiegeTerrain.ReservoirWaterZ - 0.2)
                        Depth[cx, cy] += Math.Min(0.06 * subDt, SiegeTerrain.ReservoirWaterZ + 0.08 - surf);
                }
            }

            // Gentle western river inflow so the river stays alive
            for (int cy = 36; cy <= 43; cy++)
            {
                double y = SiegeTerrain.CellCenterCoord(cy);
                if (Math.Abs(y - terrain.RiverCenterY(-22.5)) < 2.0)
                {
                    double surf = bed[1, cy] + Depth[1, cy];
                    if (surf < 1.78 && bed[1, cy] < 1.72)
                        Depth[1, cy] += Math.Min(0.35 * subDt, 1.78 - surf);
                }
            }

            // 1. Update virtual pipe fluxes from surface height differences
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
                    double avgD = Math.Max(0.12, nextDepth);
                    VelX[cx, cy] = Math.Clamp(qx / (SiegeTerrain.CellSize * avgD), -8.0, 8.0);
                    VelY[cx, cy] = Math.Clamp(qy / (SiegeTerrain.CellSize * avgD), -8.0, 8.0);
                }
            }

            // 3. Open drainage along southern and eastern valley exits
            for (int i = 0; i < Cells; i++)
            {
                if (bed[i, 0] < 2.6) Depth[i, 0] *= 0.85;
                if (bed[i, 1] < 2.6) Depth[i, 1] *= 0.92;
                if (bed[Cells - 1, i] < 2.6 && i < 42) Depth[Cells - 1, i] *= 0.82;
                if (bed[Cells - 2, i] < 2.6 && i < 42) Depth[Cells - 2, i] *= 0.92;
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
