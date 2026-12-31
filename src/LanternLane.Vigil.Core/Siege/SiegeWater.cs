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
    private readonly bool[,] wallBarrier = new bool[Cells, Cells];
    private readonly double[,] wallCrestZ = new double[Cells, Cells];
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
    public bool IsWallBarrier(int cx, int cy) => wallBarrier[cx, cy];

    public void SyncBed()
    {
        if (terrainVersion == terrain.Version) return;
        for (int cy = 0; cy < Cells; cy++)
            for (int cx = 0; cx < Cells; cx++)
                bed[cx, cy] = terrain.CellBed(cx, cy);
        terrainVersion = terrain.Version;
    }

    /// <summary>
    /// Syncs closed-ring wall masks so intact walls physically hold back floodwater like dams.
    /// Any water trapped inside a newly placed block is displaced cleanly to open 4-neighbors.
    /// </summary>
    public void SyncWallBarriers(SiegeWall wall, SiegeNavGrid nav)
    {
        SyncBed();
        var prev = (bool[,])wallBarrier.Clone();
        var blockList = wall.Blocks;

        for (int cy = 0; cy < Cells; cy++)
        {
            double y = SiegeTerrain.CellCenterCoord(cy);
            for (int cx = 0; cx < Cells; cx++)
            {
                bool blocked = nav.WallBlocked[cx, cy] && !nav.RubbleRamp[cx, cy];
                wallBarrier[cx, cy] = blocked;
                if (!blocked)
                {
                    wallCrestZ[cx, cy] = 0.0;
                    continue;
                }
                double crest = bed[cx, cy] + 10.5;
                double x = SiegeTerrain.CellCenterCoord(cx);
                for (int i = 0; i < blockList.Count; i++)
                {
                    var bb = blockList[i].Bounds;
                    if (x >= bb.Min.x - 1.0 && x <= bb.Max.x + 1.0 && y >= bb.Min.y - 1.0 && y <= bb.Max.y + 1.0)
                        crest = Math.Max(crest, bb.Max.z);
                }
                wallCrestZ[cx, cy] = crest;
            }
        }

        // Conserve water: displace trapped depth from newly placed barrier cells onto open neighbors
        for (int cy = 0; cy < Cells; cy++)
        {
            for (int cx = 0; cx < Cells; cx++)
            {
                if (!wallBarrier[cx, cy] || prev[cx, cy] || Depth[cx, cy] <= 0.01) continue;
                int openCount = 0;
                if (cx > 0 && !wallBarrier[cx - 1, cy]) openCount++;
                if (cx < Cells - 1 && !wallBarrier[cx + 1, cy]) openCount++;
                if (cy > 0 && !wallBarrier[cx, cy - 1]) openCount++;
                if (cy < Cells - 1 && !wallBarrier[cx, cy + 1]) openCount++;
                if (openCount > 0)
                {
                    double share = Depth[cx, cy] / openCount;
                    if (cx > 0 && !wallBarrier[cx - 1, cy]) Depth[cx - 1, cy] += share;
                    if (cx < Cells - 1 && !wallBarrier[cx + 1, cy]) Depth[cx + 1, cy] += share;
                    if (cy > 0 && !wallBarrier[cx, cy - 1]) Depth[cx, cy - 1] += share;
                    if (cy < Cells - 1 && !wallBarrier[cx, cy + 1]) Depth[cx, cy + 1] += share;
                    Depth[cx, cy] = 0.0;
                }
                flowL[cx, cy] = flowR[cx, cy] = flowD[cx, cy] = flowU[cx, cy] = 0.0;
            }
        }
    }

    /// <summary>
    /// Detects when a breach opens a wall holding back pooled water and fires a pressurized spillway surge.
    /// </summary>
    public (bool Triggered, Vector2d SurgeDir, double HeadDiff) DetectAndTriggerSpillwaySurge(
        Vector2d breachPos, SiegeWall wall, SiegeNavGrid nav, double searchRadius = 15.0)
    {
        SyncBed();
        int minX = Math.Max(0, (int)Math.Floor((breachPos.x - searchRadius + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
        int maxX = Math.Min(Cells - 1, (int)Math.Ceiling((breachPos.x + searchRadius + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
        int minY = Math.Max(0, (int)Math.Floor((breachPos.y - searchRadius + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
        int maxY = Math.Min(Cells - 1, (int)Math.Ceiling((breachPos.y + searchRadius + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));

        double r2 = searchRadius * searchRadius;
        double maxWetH = double.NegativeInfinity;
        double minLowH = double.PositiveInfinity;
        Vector2d wetSum = Vector2d.Zero;
        double wetWt = 0.0;
        var prevBlocked = new List<(int cx, int cy)>();

        for (int cy = minY; cy <= maxY; cy++)
        {
            double y = SiegeTerrain.CellCenterCoord(cy);
            for (int cx = minX; cx <= maxX; cx++)
            {
                double x = SiegeTerrain.CellCenterCoord(cx);
                double d2 = (x - breachPos.x) * (x - breachPos.x) + (y - breachPos.y) * (y - breachPos.y);
                if (d2 > r2) continue;

                if (wallBarrier[cx, cy])
                    prevBlocked.Add((cx, cy));

                double d = Depth[cx, cy];
                double surf = bed[cx, cy] + d;
                if (d >= 0.40)
                {
                    if (surf > maxWetH) maxWetH = surf;
                    wetSum += new Vector2d(x, y) * d;
                    wetWt += d;
                }
                else if (!wallBarrier[cx, cy])
                {
                    if (surf < minLowH) minLowH = surf;
                }
            }
        }

        SyncWallBarriers(wall, nav);

        var opened = new List<(int cx, int cy)>();
        foreach (var cell in prevBlocked)
        {
            if (!wallBarrier[cell.cx, cell.cy])
                opened.Add(cell);
        }

        if (wetWt <= 1e-4 || double.IsInfinity(minLowH) || opened.Count == 0)
            return (false, Vector2d.Zero, 0.0);

        double headDiff = maxWetH - minLowH;
        if (headDiff < 0.45)
            return (false, Vector2d.Zero, headDiff);

        var wetCenter = wetSum / wetWt;
        var dir = breachPos - wetCenter;
        if (dir.LengthSquared < 1e-4)
            dir = breachPos.LengthSquared > 1e-4 ? breachPos : new Vector2d(1.0, 0.0);
        dir.Normalize();

        double speed = Math.Clamp(6.5 + headDiff * 4.5, 6.5, 14.0);
        foreach (var (cx, cy) in opened)
        {
            Depth[cx, cy] = Math.Max(Depth[cx, cy], Math.Min(0.85, 0.45 + headDiff * 0.15));
            VelX[cx, cy] = dir.x * speed;
            VelY[cx, cy] = dir.y * speed;
        }
        for (int cy = minY; cy <= maxY; cy++)
        {
            for (int cx = minX; cx <= maxX; cx++)
            {
                if (wallBarrier[cx, cy] || Depth[cx, cy] < 0.25) continue;
                VelX[cx, cy] = Math.Clamp(VelX[cx, cy] + dir.x * speed * 0.55, -14.0, 14.0);
                VelY[cx, cy] = Math.Clamp(VelY[cx, cy] + dir.y * speed * 0.55, -14.0, 14.0);
            }
        }
        return (true, dir, headDiff);
    }

    private void SeedInitialWater()
    {
        double nwWater = terrain.NwReservoirWaterZ;
        double seWater = terrain.SeReservoirWaterZ;

        for (int cy = 0; cy < Cells; cy++)
        {
            double y = SiegeTerrain.CellCenterCoord(cy);
            for (int cx = 0; cx < Cells; cx++)
            {
                double x = SiegeTerrain.CellCenterCoord(cx);
                double b = bed[cx, cy];

                // 1. NW High Mountain Reservoir
                if (terrain.InNorthwestReservoir(x, y) && b < nwWater)
                {
                    Depth[cx, cy] = nwWater - b;
                    continue;
                }

                // 2. SE High Mountain Reservoir
                if (terrain.InEastCistern(x, y) && b < seWater)
                {
                    Depth[cx, cy] = seWater - b;
                    continue;
                }

                // 3. Shallow fordable northern stream east of the NW dam (Citadel mode)
                if (terrain.Mode == SiegeMode.Citadel && x > -88.0 && x < 138.0 && y > 149.0 && y < 175.0)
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

    private bool IsPipeBlocked(int ax, int ay, int bx, int by, double hA) =>
        (wallBarrier[bx, by] && hA <= wallCrestZ[bx, by])
        || (wallBarrier[ax, ay] && hA <= wallCrestZ[ax, ay]);

    public void Step(double dt, double springMultiplier = 1.0)
    {
        SyncBed();
        double clampedDt = Math.Clamp(dt, 0.0, 0.05);
        if (clampedDt <= 0) return;

        const int substeps = 2;
        double subDt = clampedDt / substeps;
        double accel = PipeArea * Gravity * subDt / SiegeTerrain.CellSize;
        double area = SiegeTerrain.CellArea;
        double springRate = (terrain.Mode == SiegeMode.Toybox ? 0.42 : 0.28) * Math.Max(0.1, springMultiplier);
        double nwWater = terrain.NwReservoirWaterZ;
        double seWater = terrain.SeReservoirWaterZ;

        int nwX0 = terrain.Mode == SiegeMode.Toybox ? 42 : 15;
        int nwX1 = terrain.Mode == SiegeMode.Toybox ? 47 : 25;
        int nwY0 = terrain.Mode == SiegeMode.Toybox ? 80 : 103;
        int nwY1 = terrain.Mode == SiegeMode.Toybox ? 85 : 112;

        int seX0 = terrain.Mode == SiegeMode.Toybox ? 81 : 103;
        int seX1 = terrain.Mode == SiegeMode.Toybox ? 86 : 112;
        int seY0 = terrain.Mode == SiegeMode.Toybox ? 42 : 15;
        int seY1 = terrain.Mode == SiegeMode.Toybox ? 47 : 25;

        for (int s = 0; s < substeps; s++)
        {
            // Headwater spring feeding NW high reservoir
            for (int cy = nwY0; cy <= nwY1; cy++)
            {
                for (int cx = nwX0; cx <= nwX1; cx++)
                {
                    double surf = bed[cx, cy] + Depth[cx, cy];
                    if (surf < nwWater + 0.15 && bed[cx, cy] < nwWater - 0.6)
                        Depth[cx, cy] += Math.Min(springRate * subDt, nwWater + 0.15 - surf);
                }
            }

            // Headwater spring feeding SE high reservoir
            for (int cy = seY0; cy <= seY1; cy++)
            {
                for (int cx = seX0; cx <= seX1; cx++)
                {
                    double surf = bed[cx, cy] + Depth[cx, cy];
                    if (surf < seWater + 0.15 && bed[cx, cy] < seWater - 0.6)
                        Depth[cx, cy] += Math.Min(springRate * subDt, seWater + 0.15 - surf);
                }
            }

            // 1. Update virtual pipe fluxes (intact walls act as dams!)
            for (int cy = 0; cy < Cells; cy++)
            {
                for (int cx = 0; cx < Cells; cx++)
                {
                    double d = Depth[cx, cy];
                    double h = bed[cx, cy] + d;

                    double fL = cx > 0 && !IsPipeBlocked(cx, cy, cx - 1, cy, h)
                        ? Math.Max(0.0, flowL[cx, cy] * Damping + accel * (h - (bed[cx - 1, cy] + Depth[cx - 1, cy]))) : 0.0;
                    double fR = cx < Cells - 1 && !IsPipeBlocked(cx, cy, cx + 1, cy, h)
                        ? Math.Max(0.0, flowR[cx, cy] * Damping + accel * (h - (bed[cx + 1, cy] + Depth[cx + 1, cy]))) : 0.0;
                    double fD = cy > 0 && !IsPipeBlocked(cx, cy, cx, cy - 1, h)
                        ? Math.Max(0.0, flowD[cx, cy] * Damping + accel * (h - (bed[cx, cy - 1] + Depth[cx, cy - 1]))) : 0.0;
                    double fU = cy < Cells - 1 && !IsPipeBlocked(cx, cy, cx, cy + 1, h)
                        ? Math.Max(0.0, flowU[cx, cy] * Damping + accel * (h - (bed[cx, cy + 1] + Depth[cx, cy + 1]))) : 0.0;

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
