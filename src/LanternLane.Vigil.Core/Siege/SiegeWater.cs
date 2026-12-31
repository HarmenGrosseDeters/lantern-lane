using g3;

namespace LanternLane.Vigil.Core.Siege;

/// <summary>
/// Fast 2D virtual-pipe shallow-water simulation on the terrain grid (128x128 @ 4.0 m or 192x192 @ 5.0 m).
/// Powers dual opposite cliffside reservoirs (NW &amp; SE High Lakes) that pour into the
/// 360-degree circular moat encircling the citadel when breached.
/// </summary>
public sealed class SiegeWater
{
    public const int Cells = SiegeTerrain.Cells;
    private const double Gravity = 9.81;
    private const double Damping = 0.992;

    public readonly int GridCells;
    public readonly double[,] Depth;
    public readonly double[,] VelX;
    public readonly double[,] VelY;

    private readonly double[,] bed;
    private readonly bool[,] wallBarrier;
    private readonly double[,] wallCrestZ;
    private readonly double[,] flowL;
    private readonly double[,] flowR;
    private readonly double[,] flowD;
    private readonly double[,] flowU;

    private readonly SiegeTerrain terrain;
    private int terrainVersion = -1;
    private readonly double initialNwVolume;
    private readonly double initialSeVolume;

    public SiegeWater(SiegeTerrain terrain)
    {
        this.terrain = terrain;
        GridCells = terrain.GridCells;
        Depth = new double[GridCells, GridCells];
        VelX = new double[GridCells, GridCells];
        VelY = new double[GridCells, GridCells];
        bed = new double[GridCells, GridCells];
        wallBarrier = new bool[GridCells, GridCells];
        wallCrestZ = new double[GridCells, GridCells];
        flowL = new double[GridCells, GridCells];
        flowR = new double[GridCells, GridCells];
        flowD = new double[GridCells, GridCells];
        flowU = new double[GridCells, GridCells];

        SyncBed();
        SeedInitialWater();
        initialNwVolume = Math.Max(100.0, ReservoirVolume(isNorthwest: true));
        initialSeVolume = Math.Max(100.0, ReservoirVolume(isNorthwest: false));
    }

    public double Bed(int cx, int cy) => bed[cx, cy];
    public bool IsWallBarrier(int cx, int cy) => wallBarrier[cx, cy];

    public void SyncBed()
    {
        if (terrainVersion == terrain.Version) return;
        for (int cy = 0; cy < GridCells; cy++)
            for (int cx = 0; cx < GridCells; cx++)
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

        for (int cy = 0; cy < GridCells; cy++)
        {
            double y = terrain.CellCenterCoordAt(cy);
            for (int cx = 0; cx < GridCells; cx++)
            {
                bool blocked = nav.WallBlocked[cx, cy] && !nav.RubbleRamp[cx, cy];
                wallBarrier[cx, cy] = blocked;
                if (!blocked)
                {
                    wallCrestZ[cx, cy] = 0.0;
                    continue;
                }
                double crest = bed[cx, cy] + 10.5;
                double x = terrain.CellCenterCoordAt(cx);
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
        for (int cy = 0; cy < GridCells; cy++)
        {
            for (int cx = 0; cx < GridCells; cx++)
            {
                if (!wallBarrier[cx, cy] || prev[cx, cy] || Depth[cx, cy] <= 0.01) continue;
                int openCount = 0;
                if (cx > 0 && !wallBarrier[cx - 1, cy]) openCount++;
                if (cx < GridCells - 1 && !wallBarrier[cx + 1, cy]) openCount++;
                if (cy > 0 && !wallBarrier[cx, cy - 1]) openCount++;
                if (cy < GridCells - 1 && !wallBarrier[cx, cy + 1]) openCount++;
                if (openCount > 0)
                {
                    double share = Depth[cx, cy] / openCount;
                    if (cx > 0 && !wallBarrier[cx - 1, cy]) Depth[cx - 1, cy] += share;
                    if (cx < GridCells - 1 && !wallBarrier[cx + 1, cy]) Depth[cx + 1, cy] += share;
                    if (cy > 0 && !wallBarrier[cx, cy - 1]) Depth[cx, cy - 1] += share;
                    if (cy < GridCells - 1 && !wallBarrier[cx, cy + 1]) Depth[cx, cy + 1] += share;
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
        int minX = Math.Max(0, (int)Math.Floor((breachPos.x - searchRadius + terrain.WorldHalfExtent) / terrain.GridCellSize));
        int maxX = Math.Min(GridCells - 1, (int)Math.Ceiling((breachPos.x + searchRadius + terrain.WorldHalfExtent) / terrain.GridCellSize));
        int minY = Math.Max(0, (int)Math.Floor((breachPos.y - searchRadius + terrain.WorldHalfExtent) / terrain.GridCellSize));
        int maxY = Math.Min(GridCells - 1, (int)Math.Ceiling((breachPos.y + searchRadius + terrain.WorldHalfExtent) / terrain.GridCellSize));

        double r2 = searchRadius * searchRadius;
        double maxWetH = double.NegativeInfinity;
        double minLowH = double.PositiveInfinity;
        Vector2d wetSum = Vector2d.Zero;
        double wetWt = 0.0;
        var prevBlocked = new List<(int cx, int cy)>();

        for (int cy = minY; cy <= maxY; cy++)
        {
            double y = terrain.CellCenterCoordAt(cy);
            for (int cx = minX; cx <= maxX; cx++)
            {
                double x = terrain.CellCenterCoordAt(cx);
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

        for (int cy = 0; cy < GridCells; cy++)
        {
            double y = terrain.CellCenterCoordAt(cy);
            for (int cx = 0; cx < GridCells; cx++)
            {
                double x = terrain.CellCenterCoordAt(cx);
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
                else if (terrain.Mode == SiegeMode.Commander)
                {
                    // Winding shallow countryside streams across northern and southern foreland (fordable across road crossings)
                    if (x > -165.0 && x < 325.0 && y > 278.0 && y < 340.0)
                    {
                        double distRiver = Math.Abs(y - terrain.RiverCenterY(x));
                        if (distRiver < 7.5 && 2.74 > b)
                            Depth[cx, cy] = Math.Min(0.32, 2.74 - b);
                    }
                    else if (x > -325.0 && x < 165.0 && y > -340.0 && y < -278.0)
                    {
                        double distRiver = Math.Abs(y - terrain.SouthStreamCenterY(x));
                        if (distRiver < 7.5 && 2.74 > b)
                            Depth[cx, cy] = Math.Min(0.32, 2.74 - b);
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

        bool isCmd = terrain.Mode == SiegeMode.Commander;
        int substeps = (isCmd && clampedDt <= 0.036) ? 1 : 2;
        double subDt = clampedDt / substeps;
        double cellSize = terrain.GridCellSize;
        double area = terrain.GridCellArea;
        double accel = area * Gravity * subDt / cellSize;
        double springRate = (terrain.Mode == SiegeMode.Toybox ? 0.42 : isCmd ? 0.095 : 0.28) * Math.Max(0.1, springMultiplier);
        double nwWater = terrain.NwReservoirWaterZ;
        double seWater = terrain.SeReservoirWaterZ;

        int nwX0 = terrain.Mode == SiegeMode.Toybox ? 42 : isCmd ? 33 : 15;
        int nwX1 = terrain.Mode == SiegeMode.Toybox ? 47 : isCmd ? 45 : 25;
        int nwY0 = terrain.Mode == SiegeMode.Toybox ? 80 : isCmd ? 146 : 103;
        int nwY1 = terrain.Mode == SiegeMode.Toybox ? 85 : isCmd ? 158 : 112;

        int seX0 = terrain.Mode == SiegeMode.Toybox ? 81 : isCmd ? 147 : 103;
        int seX1 = terrain.Mode == SiegeMode.Toybox ? 86 : isCmd ? 159 : 112;
        int seY0 = terrain.Mode == SiegeMode.Toybox ? 42 : isCmd ? 34 : 15;
        int seY1 = terrain.Mode == SiegeMode.Toybox ? 47 : isCmd ? 46 : 25;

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
            int n = GridCells;
            int last = n - 1;
            for (int cx = 0; cx < n; cx++)
            {
                for (int cy = 0; cy < n; cy++)
                {
                    double d = Depth[cx, cy];
                    if (d <= 0.0)
                    {
                        flowL[cx, cy] = 0.0;
                        flowR[cx, cy] = 0.0;
                        flowD[cx, cy] = 0.0;
                        flowU[cx, cy] = 0.0;
                        continue;
                    }

                    double h = bed[cx, cy] + d;

                    double fL = cx > 0 && !IsPipeBlocked(cx, cy, cx - 1, cy, h)
                        ? Math.Max(0.0, flowL[cx, cy] * Damping + accel * (h - (bed[cx - 1, cy] + Depth[cx - 1, cy]))) : 0.0;
                    double fR = cx < last && !IsPipeBlocked(cx, cy, cx + 1, cy, h)
                        ? Math.Max(0.0, flowR[cx, cy] * Damping + accel * (h - (bed[cx + 1, cy] + Depth[cx + 1, cy]))) : 0.0;
                    double fD = cy > 0 && !IsPipeBlocked(cx, cy, cx, cy - 1, h)
                        ? Math.Max(0.0, flowD[cx, cy] * Damping + accel * (h - (bed[cx, cy - 1] + Depth[cx, cy - 1]))) : 0.0;
                    double fU = cy < last && !IsPipeBlocked(cx, cy, cx, cy + 1, h)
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
            double invAreaSubDt = subDt / area;
            for (int cx = 0; cx < n; cx++)
            {
                for (int cy = 0; cy < n; cy++)
                {
                    double inL = cx > 0 ? flowR[cx - 1, cy] : 0.0;
                    double inR = cx < last ? flowL[cx + 1, cy] : 0.0;
                    double inD = cy > 0 ? flowU[cx, cy - 1] : 0.0;
                    double inU = cy < last ? flowD[cx, cy + 1] : 0.0;
                    double inSum = inL + inR + inD + inU;
                    double curD = Depth[cx, cy];

                    if (curD <= 0.0 && inSum <= 0.0)
                    {
                        VelX[cx, cy] = 0.0;
                        VelY[cx, cy] = 0.0;
                        continue;
                    }

                    double fL = flowL[cx, cy], fR = flowR[cx, cy], fD = flowD[cx, cy], fU = flowU[cx, cy];
                    double outSum = fL + fR + fD + fU;

                    double nextDepth = curD + (inSum - outSum) * invAreaSubDt;
                    if (!double.IsFinite(nextDepth) || nextDepth < 0.0)
                    {
                        nextDepth = 0.0;
                    }
                    else if (isCmd)
                    {
                        double bZ = bed[cx, cy];
                        if (bZ < 12.0 && bZ + nextDepth > 3.65)
                            nextDepth = Math.Max(Math.Max(0.0, 3.65 - bZ), nextDepth - 0.065 * subDt);
                        if (nextDepth < 5e-5)
                            nextDepth = 0.0;
                    }
                    Depth[cx, cy] = nextDepth;

                    double qx = 0.5 * ((inL - fL) + (fR - inR));
                    double qy = 0.5 * ((inD - fD) + (fU - inU));
                    double avgD = Math.Max(0.22, nextDepth);
                    VelX[cx, cy] = Math.Clamp(qx / (cellSize * avgD), -14.0, 14.0);
                    VelY[cx, cy] = Math.Clamp(qy / (cellSize * avgD), -14.0, 14.0);
                }
            }

            // 3. Gentle perimeter drainage so floods never pile up against outer world edge
            for (int i = 0; i < GridCells; i++)
            {
                if (bed[0, i] < 10.0) Depth[0, i] *= 0.85;
                if (bed[GridCells - 1, i] < 10.0) Depth[GridCells - 1, i] *= 0.85;
                if (bed[i, 0] < 10.0) Depth[i, 0] *= 0.85;
                if (bed[i, GridCells - 1] < 10.0) Depth[i, GridCells - 1] *= 0.85;
            }
        }
    }

    public double TotalVolume()
    {
        double sum = 0.0;
        for (int cy = 0; cy < GridCells; cy++)
            for (int cx = 0; cx < GridCells; cx++)
                sum += Depth[cx, cy];
        return sum * terrain.GridCellArea;
    }

    public double MoatVolume()
    {
        double sum = 0.0;
        for (int cy = 0; cy < GridCells; cy++)
            for (int cx = 0; cx < GridCells; cx++)
                if (terrain.InMoat(cx, cy))
                    sum += Depth[cx, cy];
        return sum * terrain.GridCellArea;
    }

    public double ReservoirVolume(bool isNorthwest)
    {
        double sum = 0.0;
        for (int cy = 0; cy < GridCells; cy++)
        {
            double y = terrain.CellCenterCoordAt(cy);
            for (int cx = 0; cx < GridCells; cx++)
            {
                double x = terrain.CellCenterCoordAt(cx);
                if (isNorthwest ? terrain.InNorthwestReservoir(x, y) : terrain.InEastCistern(x, y))
                    sum += Depth[cx, cy];
            }
        }
        return sum * terrain.GridCellArea;
    }

    public double ReservoirChargeFraction(bool isNorthwest)
    {
        double denom = isNorthwest ? initialNwVolume : initialSeVolume;
        return Math.Clamp(ReservoirVolume(isNorthwest) / Math.Max(1.0, denom), 0.0, 1.0);
    }

    public double SampleDepth(double x, double y)
    {
        int cx = Math.Clamp((int)Math.Floor((x + terrain.WorldHalfExtent) / terrain.GridCellSize), 0, GridCells - 1);
        int cy = Math.Clamp((int)Math.Floor((y + terrain.WorldHalfExtent) / terrain.GridCellSize), 0, GridCells - 1);
        return Depth[cx, cy];
    }

    public (double Depth, Vector2d Velocity, double SurfaceZ) FlowAt(Vector2d p)
    {
        int cx = Math.Clamp((int)Math.Floor((p.x + terrain.WorldHalfExtent) / terrain.GridCellSize), 0, GridCells - 1);
        int cy = Math.Clamp((int)Math.Floor((p.y + terrain.WorldHalfExtent) / terrain.GridCellSize), 0, GridCells - 1);
        double d = Depth[cx, cy];
        return (d, new Vector2d(VelX[cx, cy], VelY[cx, cy]), bed[cx, cy] + d);
    }
}
