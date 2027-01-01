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

    private readonly int gridCount;
    private readonly int gridBytes;
    private readonly double[] depthFlat;
    private readonly double[] velXFlat;
    private readonly double[] velYFlat;
    private readonly double[] bed;
    private readonly bool[] wallBarrier;
    private readonly double[] wallCrestZ;
    private readonly double[] flowL;
    private readonly double[] flowR;
    private readonly double[] flowD;
    private readonly double[] flowU;

    private readonly SiegeTerrain terrain;
    private int terrainVersion = -1;
    private readonly double initialNwVolume;
    private readonly double initialSeVolume;

    public SiegeWater(SiegeTerrain terrain)
    {
        this.terrain = terrain;
        GridCells = terrain.GridCells;
        gridCount = GridCells * GridCells;
        gridBytes = gridCount * sizeof(double);
        Depth = new double[GridCells, GridCells];
        VelX = new double[GridCells, GridCells];
        VelY = new double[GridCells, GridCells];
        depthFlat = new double[gridCount];
        velXFlat = new double[gridCount];
        velYFlat = new double[gridCount];
        bed = new double[gridCount];
        wallBarrier = new bool[gridCount];
        wallCrestZ = new double[gridCount];
        flowL = new double[gridCount];
        flowR = new double[gridCount];
        flowD = new double[gridCount];
        flowU = new double[gridCount];

        SyncBed();
        SeedInitialWater();
        initialNwVolume = Math.Max(100.0, ReservoirVolume(isNorthwest: true));
        initialSeVolume = Math.Max(100.0, ReservoirVolume(isNorthwest: false));
    }

    public double Bed(int cx, int cy) => bed[cx * GridCells + cy];
    public bool IsWallBarrier(int cx, int cy) => wallBarrier[cx * GridCells + cy];

    public void SyncBed()
    {
        if (terrainVersion == terrain.Version) return;
        for (int cx = 0; cx < GridCells; cx++)
        {
            int rowOff = cx * GridCells;
            for (int cy = 0; cy < GridCells; cy++)
                bed[rowOff + cy] = terrain.CellBed(cx, cy);
        }
        terrainVersion = terrain.Version;
    }

    /// <summary>
    /// Syncs closed-ring wall masks so intact walls physically hold back floodwater like dams.
    /// Any water trapped inside a newly placed block is displaced cleanly to open 4-neighbors.
    /// </summary>
    public void SyncWallBarriers(SiegeWall wall, SiegeNavGrid nav)
    {
        SyncBed();
        var prev = (bool[])wallBarrier.Clone();
        var blockList = wall.Blocks;

        for (int cy = 0; cy < GridCells; cy++)
        {
            double y = terrain.CellCenterCoordAt(cy);
            for (int cx = 0; cx < GridCells; cx++)
            {
                int idx = cx * GridCells + cy;
                bool blocked = nav.WallBlocked[cx, cy] && !nav.RubbleRamp[cx, cy];
                wallBarrier[idx] = blocked;
                if (!blocked)
                {
                    wallCrestZ[idx] = 0.0;
                    continue;
                }
                double crest = bed[idx] + 10.5;
                double x = terrain.CellCenterCoordAt(cx);
                for (int i = 0; i < blockList.Count; i++)
                {
                    var bb = blockList[i].Bounds;
                    if (x >= bb.Min.x - 1.0 && x <= bb.Max.x + 1.0 && y >= bb.Min.y - 1.0 && y <= bb.Max.y + 1.0)
                        crest = Math.Max(crest, bb.Max.z);
                }
                wallCrestZ[idx] = crest;
            }
        }

        // Conserve water: displace trapped depth from newly placed barrier cells onto open neighbors
        for (int cy = 0; cy < GridCells; cy++)
        {
            for (int cx = 0; cx < GridCells; cx++)
            {
                int idx = cx * GridCells + cy;
                if (!wallBarrier[idx] || prev[idx] || Depth[cx, cy] <= 0.01) continue;
                int openCount = 0;
                if (cx > 0 && !wallBarrier[idx - GridCells]) openCount++;
                if (cx < GridCells - 1 && !wallBarrier[idx + GridCells]) openCount++;
                if (cy > 0 && !wallBarrier[idx - 1]) openCount++;
                if (cy < GridCells - 1 && !wallBarrier[idx + 1]) openCount++;
                if (openCount > 0)
                {
                    double share = Depth[cx, cy] / openCount;
                    if (cx > 0 && !wallBarrier[idx - GridCells]) Depth[cx - 1, cy] += share;
                    if (cx < GridCells - 1 && !wallBarrier[idx + GridCells]) Depth[cx + 1, cy] += share;
                    if (cy > 0 && !wallBarrier[idx - 1]) Depth[cx, cy - 1] += share;
                    if (cy < GridCells - 1 && !wallBarrier[idx + 1]) Depth[cx, cy + 1] += share;
                    Depth[cx, cy] = 0.0;
                }
                flowL[idx] = flowR[idx] = flowD[idx] = flowU[idx] = 0.0;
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

                int idx = cx * GridCells + cy;
                if (wallBarrier[idx])
                    prevBlocked.Add((cx, cy));

                double d = Depth[cx, cy];
                double surf = bed[idx] + d;
                if (d >= 0.40)
                {
                    if (surf > maxWetH) maxWetH = surf;
                    wetSum += new Vector2d(x, y) * d;
                    wetWt += d;
                }
                else if (!wallBarrier[idx])
                {
                    if (surf < minLowH) minLowH = surf;
                }
            }
        }

        SyncWallBarriers(wall, nav);

        var opened = new List<(int cx, int cy)>();
        foreach (var cell in prevBlocked)
        {
            if (!wallBarrier[cell.cx * GridCells + cell.cy])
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
                if (wallBarrier[cx * GridCells + cy] || Depth[cx, cy] < 0.25) continue;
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
                double b = bed[cx * GridCells + cy];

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
                else if (terrain.Mode.IsGrandLayout())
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

    public void Step(double dt, double springMultiplier = 1.0)
    {
        SyncBed();
        double clampedDt = Math.Clamp(dt, 0.0, 0.05);
        if (clampedDt <= 0) return;

        bool isCmd = terrain.Mode.IsGrandLayout();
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

        int n = GridCells;
        int last = n - 1;
        Buffer.BlockCopy(Depth, 0, depthFlat, 0, gridBytes);
        Buffer.BlockCopy(VelX, 0, velXFlat, 0, gridBytes);
        Buffer.BlockCopy(VelY, 0, velYFlat, 0, gridBytes);

        for (int s = 0; s < substeps; s++)
        {
            // Headwater spring feeding NW high reservoir
            for (int cy = nwY0; cy <= nwY1; cy++)
            {
                for (int cx = nwX0; cx <= nwX1; cx++)
                {
                    int idx = cx * n + cy;
                    double b = bed[idx];
                    double surf = b + depthFlat[idx];
                    if (surf < nwWater + 0.15 && b < nwWater - 0.6)
                        depthFlat[idx] += Math.Min(springRate * subDt, nwWater + 0.15 - surf);
                }
            }

            // Headwater spring feeding SE high reservoir
            for (int cy = seY0; cy <= seY1; cy++)
            {
                for (int cx = seX0; cx <= seX1; cx++)
                {
                    int idx = cx * n + cy;
                    double b = bed[idx];
                    double surf = b + depthFlat[idx];
                    if (surf < seWater + 0.15 && b < seWater - 0.6)
                        depthFlat[idx] += Math.Min(springRate * subDt, seWater + 0.15 - surf);
                }
            }

            // 1. Update virtual pipe fluxes (intact walls act as dams!)
            for (int cx = 0; cx < n; cx++)
            {
                int rowOff = cx * n;
                bool hasL = cx > 0;
                bool hasR = cx < last;
                for (int cy = 0; cy < n; cy++)
                {
                    int idx = rowOff + cy;
                    double d = depthFlat[idx];
                    if (d <= 0.0)
                    {
                        if (flowL[idx] != 0.0) flowL[idx] = 0.0;
                        if (flowR[idx] != 0.0) flowR[idx] = 0.0;
                        if (flowD[idx] != 0.0) flowD[idx] = 0.0;
                        if (flowU[idx] != 0.0) flowU[idx] = 0.0;
                        continue;
                    }

                    double h = bed[idx] + d;
                    bool selfBlocked = wallBarrier[idx] && h <= wallCrestZ[idx];
                    if (selfBlocked)
                    {
                        flowL[idx] = 0.0;
                        flowR[idx] = 0.0;
                        flowD[idx] = 0.0;
                        flowU[idx] = 0.0;
                        continue;
                    }

                    double fL = 0.0;
                    if (hasL)
                    {
                        int nIdx = idx - n;
                        if (!(wallBarrier[nIdx] && h <= wallCrestZ[nIdx]))
                            fL = Math.Max(0.0, flowL[idx] * Damping + accel * (h - (bed[nIdx] + depthFlat[nIdx])));
                    }
                    double fR = 0.0;
                    if (hasR)
                    {
                        int nIdx = idx + n;
                        if (!(wallBarrier[nIdx] && h <= wallCrestZ[nIdx]))
                            fR = Math.Max(0.0, flowR[idx] * Damping + accel * (h - (bed[nIdx] + depthFlat[nIdx])));
                    }
                    double fD = 0.0;
                    if (cy > 0)
                    {
                        int nIdx = idx - 1;
                        if (!(wallBarrier[nIdx] && h <= wallCrestZ[nIdx]))
                            fD = Math.Max(0.0, flowD[idx] * Damping + accel * (h - (bed[nIdx] + depthFlat[nIdx])));
                    }
                    double fU = 0.0;
                    if (cy < last)
                    {
                        int nIdx = idx + 1;
                        if (!(wallBarrier[nIdx] && h <= wallCrestZ[nIdx]))
                            fU = Math.Max(0.0, flowU[idx] * Damping + accel * (h - (bed[nIdx] + depthFlat[nIdx])));
                    }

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

                    flowL[idx] = fL;
                    flowR[idx] = fR;
                    flowD[idx] = fD;
                    flowU[idx] = fU;
                }
            }

            // 2. Apply net inflow - outflow and compute velocity vectors
            double invAreaSubDt = subDt / area;
            for (int cx = 0; cx < n; cx++)
            {
                int rowOff = cx * n;
                bool hasL = cx > 0;
                bool hasR = cx < last;
                for (int cy = 0; cy < n; cy++)
                {
                    int idx = rowOff + cy;
                    double inL = hasL ? flowR[idx - n] : 0.0;
                    double inR = hasR ? flowL[idx + n] : 0.0;
                    double inD = cy > 0 ? flowU[idx - 1] : 0.0;
                    double inU = cy < last ? flowD[idx + 1] : 0.0;
                    double inSum = inL + inR + inD + inU;
                    double curD = depthFlat[idx];

                    if (curD <= 0.0 && inSum <= 0.0)
                    {
                        if (velXFlat[idx] != 0.0) velXFlat[idx] = 0.0;
                        if (velYFlat[idx] != 0.0) velYFlat[idx] = 0.0;
                        continue;
                    }

                    double fL = flowL[idx], fR = flowR[idx], fD = flowD[idx], fU = flowU[idx];
                    double outSum = fL + fR + fD + fU;

                    double nextDepth = curD + (inSum - outSum) * invAreaSubDt;
                    if (!double.IsFinite(nextDepth) || nextDepth < 0.0)
                    {
                        nextDepth = 0.0;
                    }
                    else if (isCmd)
                    {
                        double bZ = bed[idx];
                        if (bZ < 12.0 && bZ + nextDepth > 3.65)
                            nextDepth = Math.Max(Math.Max(0.0, 3.65 - bZ), nextDepth - 0.065 * subDt);
                        if (nextDepth < 5e-5)
                            nextDepth = 0.0;
                    }
                    depthFlat[idx] = nextDepth;

                    double qx = 0.5 * ((inL - fL) + (fR - inR));
                    double qy = 0.5 * ((inD - fD) + (fU - inU));
                    double avgD = Math.Max(0.22, nextDepth);
                    velXFlat[idx] = Math.Clamp(qx / (cellSize * avgD), -14.0, 14.0);
                    velYFlat[idx] = Math.Clamp(qy / (cellSize * avgD), -14.0, 14.0);
                }
            }

            // 3. Gentle perimeter drainage so floods never pile up against outer world edge
            int lastRow = last * n;
            for (int i = 0; i < n; i++)
            {
                if (bed[i] < 10.0) depthFlat[i] *= 0.85;
                if (bed[lastRow + i] < 10.0) depthFlat[lastRow + i] *= 0.85;
                int rowI = i * n;
                if (bed[rowI] < 10.0) depthFlat[rowI] *= 0.85;
                if (bed[rowI + last] < 10.0) depthFlat[rowI + last] *= 0.85;
            }
        }

        Buffer.BlockCopy(depthFlat, 0, Depth, 0, gridBytes);
        Buffer.BlockCopy(velXFlat, 0, VelX, 0, gridBytes);
        Buffer.BlockCopy(velYFlat, 0, VelY, 0, gridBytes);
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
        return (d, new Vector2d(VelX[cx, cy], VelY[cx, cy]), bed[cx * GridCells + cy] + d);
    }

    /// <summary>Adds water depth smoothly inside a world-space circle (used by sluice/trench-flooding counter-works).</summary>
    public void AddDepthInRadius(Vector2d center, double radius, double addedDepth)
    {
        if (addedDepth <= 0.0 || radius <= 0.0) return;
        double r2 = radius * radius;
        double half = terrain.WorldHalfExtent;
        double cell = terrain.GridCellSize;
        int minX = Math.Max(0, (int)Math.Floor((center.x - radius + half) / cell));
        int maxX = Math.Min(GridCells - 1, (int)Math.Ceiling((center.x + radius + half) / cell));
        int minY = Math.Max(0, (int)Math.Floor((center.y - radius + half) / cell));
        int maxY = Math.Min(GridCells - 1, (int)Math.Ceiling((center.y + radius + half) / cell));
        for (int cx = minX; cx <= maxX; cx++)
        {
            double x = -half + (cx + 0.5) * cell;
            for (int cy = minY; cy <= maxY; cy++)
            {
                double y = -half + (cy + 0.5) * cell;
                double d2 = (x - center.x) * (x - center.x) + (y - center.y) * (y - center.y);
                if (d2 >= r2) continue;
                double u = Math.Sqrt(d2) / radius;
                double w = 1.0 - u * u;
                Depth[cx, cy] = Math.Min(8.0, Depth[cx, cy] + addedDepth * w);
            }
        }
    }

    /// <summary>Drains a fraction of water inside the circular moat (used by the Engineer General boss on spawn).</summary>
    public double DrainMoatFraction(double fraction)
    {
        if (!double.IsFinite(fraction) || fraction <= 0.0) return 0.0;
        double f = Math.Clamp(fraction, 0.0, 1.0);
        double removed = 0.0;
        for (int cy = 0; cy < GridCells; cy++)
        {
            for (int cx = 0; cx < GridCells; cx++)
            {
                if (!terrain.InMoat(cx, cy)) continue;
                double delta = Depth[cx, cy] * f;
                Depth[cx, cy] -= delta;
                removed += delta;
            }
        }
        return removed * terrain.GridCellArea;
    }

    /// <summary>
    /// Checks that the given reservoir holds at least <paramref name="minCharge"/> of its initial volume,
    /// then drains <paramref name="drainFraction"/> of its current depth.
    /// </summary>
    public bool TryDrainReservoirFraction(bool isNorthwest, double minCharge, double drainFraction)
    {
        if (!double.IsFinite(minCharge) || !double.IsFinite(drainFraction) || drainFraction <= 0.0)
            return false;
        if (ReservoirChargeFraction(isNorthwest) < minCharge)
            return false;
        double keep = Math.Clamp(1.0 - drainFraction, 0.0, 1.0);
        for (int cy = 0; cy < GridCells; cy++)
        {
            double y = terrain.CellCenterCoordAt(cy);
            for (int cx = 0; cx < GridCells; cx++)
            {
                double x = terrain.CellCenterCoordAt(cx);
                if (isNorthwest ? terrain.InNorthwestReservoir(x, y) : terrain.InEastCistern(x, y))
                    Depth[cx, cy] *= keep;
            }
        }
        return true;
    }
}
