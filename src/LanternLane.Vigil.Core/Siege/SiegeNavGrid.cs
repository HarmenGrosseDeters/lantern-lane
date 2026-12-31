using g3;

namespace LanternLane.Vigil.Core.Siege;

public sealed record FlowFieldInput(
    bool[,] WallBlocked,
    bool[,] RubbleRamp,
    double[,] CellBed,
    double[,] CellRubble,
    double[,] WaterDepth,
    int GridCells = SiegeTerrain.Cells,
    double WorldHalfExtent = SiegeTerrain.HalfExtent,
    double GridCellSize = SiegeTerrain.CellSize);

public sealed record FlowFieldResult(
    double[,] DistanceToKeep,
    Vector2d[,] FlowDir,
    double[,] ApproachDistance,
    Vector2d[,] ApproachFlowDir);

/// <summary>
/// Navigation and Dijkstra flow-field grid (128x128 @ 4.0 m or 192x192 @ 5.0 m) targeting the central High Keep (0,0).
/// Uses 2-slice 2D boundary distance + +X ray-parity even-odd fill across exact DMesh3 wall triangles,
/// supporting arbitrarily rotated concentric ring wall segments and 360-degree flank breach queries.
/// </summary>
public sealed class SiegeNavGrid
{
    public const int Cells = SiegeTerrain.Cells;
    public const double KeepEntranceX = 0.0;
    public const double KeepEntranceY = 0.0;

    public readonly SiegeMode Mode;
    public readonly int GridCells;
    public readonly double WorldHalfExtent;
    public readonly double GridCellSize;
    public readonly bool[,] WallBlocked;
    public readonly bool[,] RubbleRamp;
    public double[,] DistanceToKeep { get; private set; }
    public Vector2d[,] FlowDir { get; private set; }
    public double[,] ApproachDistance { get; private set; }
    public Vector2d[,] ApproachFlowDir { get; private set; }

    private const double WallPenaltyCost = 450.0;
    private const double RampClimbCost = 28.0;

    private static readonly (int dx, int dy, double dist)[] Neighbors =
    {
        (1, 0, 1.0), (-1, 0, 1.0), (0, 1, 1.0), (0, -1, 1.0),
        (1, 1, 1.4142), (-1, 1, 1.4142), (1, -1, 1.4142), (-1, -1, 1.4142)
    };

    public SiegeNavGrid(SiegeTerrain? terrain = null)
    {
        Mode = terrain?.Mode ?? SiegeMode.Citadel;
        GridCells = terrain?.GridCells ?? Cells;
        WorldHalfExtent = terrain?.WorldHalfExtent ?? SiegeTerrain.HalfExtent;
        GridCellSize = terrain?.GridCellSize ?? SiegeTerrain.CellSize;
        WallBlocked = new bool[GridCells, GridCells];
        RubbleRamp = new bool[GridCells, GridCells];
        DistanceToKeep = new double[GridCells, GridCells];
        FlowDir = new Vector2d[GridCells, GridCells];
        ApproachDistance = new double[GridCells, GridCells];
        ApproachFlowDir = new Vector2d[GridCells, GridCells];
    }

    public static bool WorldToCell(double x, double y, out int cx, out int cy)
    {
        cx = (int)Math.Floor((x + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize);
        cy = (int)Math.Floor((y + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize);
        return cx >= 0 && cy >= 0 && cx < Cells && cy < Cells;
    }

    public static bool WorldToCell(double x, double y, int gridCells, double halfExtent, double cellSize, out int cx, out int cy)
    {
        cx = (int)Math.Floor((x + halfExtent) / cellSize);
        cy = (int)Math.Floor((y + halfExtent) / cellSize);
        return cx >= 0 && cy >= 0 && cx < gridCells && cy < gridCells;
    }

    public bool WorldToCellAt(double x, double y, out int cx, out int cy) =>
        WorldToCell(x, y, GridCells, WorldHalfExtent, GridCellSize, out cx, out cy);

    public void RebuildWallMask(SiegeWall wall, SiegeTerrain terrain)
    {
        Array.Clear(WallBlocked, 0, WallBlocked.Length);
        Array.Clear(RubbleRamp, 0, RubbleRamp.Length);
        double halfPad = GridCellSize * 0.28;

        Vector3d a = Vector3d.Zero, b = Vector3d.Zero, c = Vector3d.Zero;
        foreach (var block in wall.Blocks)
        {
            var box = block.Bounds;
            int minX = Math.Max(0, (int)Math.Floor((box.Min.x - halfPad + WorldHalfExtent) / GridCellSize));
            int maxX = Math.Min(GridCells - 1, (int)Math.Ceiling((box.Max.x + halfPad + WorldHalfExtent) / GridCellSize));
            int minY = Math.Max(0, (int)Math.Floor((box.Min.y - halfPad + WorldHalfExtent) / GridCellSize));
            int maxY = Math.Min(GridCells - 1, (int)Math.Ceiling((box.Max.y + halfPad + WorldHalfExtent) / GridCellSize));

            var mesh = block.Mesh;
            int bw = maxX - minX + 1;
            int bh = maxY - minY + 1;
            var crossCounts = new int[bw * bh];
            double sampleGround = terrain.TierZ(block.Tier);

            for (int sliceIdx = 0; sliceIdx < 2; sliceIdx++)
            {
                double zSlice = sampleGround + (sliceIdx == 0 ? 1.8 : 4.2);
                if (zSlice < box.Min.z || zSlice > box.Max.z) continue;

                Array.Clear(crossCounts, 0, crossCounts.Length);
                bool anySeg = false;

                foreach (int t in mesh.TriangleIndices())
                {
                    mesh.GetTriVertices(t, ref a, ref b, ref c);
                    double triMinZ = Math.Min(a.z, Math.Min(b.z, c.z));
                    double triMaxZ = Math.Max(a.z, Math.Max(b.z, c.z));
                    if (triMaxZ < zSlice || triMinZ > zSlice) continue;
                    if (!TrySliceTriangleAtZ(a, b, c, zSlice, out var p0, out var p1)) continue;
                    anySeg = true;

                    int sMinX = Math.Max(minX, (int)Math.Floor((Math.Min(p0.x, p1.x) - halfPad + WorldHalfExtent) / GridCellSize));
                    int sMaxX = Math.Min(maxX, (int)Math.Ceiling((Math.Max(p0.x, p1.x) + halfPad + WorldHalfExtent) / GridCellSize));
                    int sMinY = Math.Max(minY, (int)Math.Floor((Math.Min(p0.y, p1.y) - halfPad + WorldHalfExtent) / GridCellSize));
                    int sMaxY = Math.Min(maxY, (int)Math.Ceiling((Math.Max(p0.y, p1.y) + halfPad + WorldHalfExtent) / GridCellSize));
                    double halfPadSq = halfPad * halfPad;
                    for (int cy = sMinY; cy <= sMaxY; cy++)
                    {
                        double yc = terrain.CellCenterCoordAt(cy);
                        for (int cx = sMinX; cx <= sMaxX; cx++)
                        {
                            if (WallBlocked[cx, cy]) continue;
                            var cellPt = new Vector2d(terrain.CellCenterCoordAt(cx), yc);
                            if (Segment2d.FastDistanceSquared(ref p0, ref p1, ref cellPt) <= halfPadSq)
                                WallBlocked[cx, cy] = true;
                        }
                    }

                    if (Math.Abs(p1.y - p0.y) < 1e-9) continue;
                    double yLo = Math.Min(p0.y, p1.y), yHi = Math.Max(p0.y, p1.y);
                    int rMin = Math.Max(minY, (int)Math.Floor((yLo + WorldHalfExtent) / GridCellSize));
                    int rMax = Math.Min(maxY, (int)Math.Ceiling((yHi + WorldHalfExtent) / GridCellSize));
                    for (int cy = rMin; cy <= rMax; cy++)
                    {
                        double yc = terrain.CellCenterCoordAt(cy);
                        if ((p0.y > yc) == (p1.y > yc)) continue;
                        double xHit = p0.x + (yc - p0.y) * (p1.x - p0.x) / (p1.y - p0.y);
                        int rowOffset = (cy - minY) * bw;
                        for (int cx = minX; cx <= maxX; cx++)
                        {
                            if (terrain.CellCenterCoordAt(cx) < xHit)
                                crossCounts[rowOffset + (cx - minX)]++;
                        }
                    }
                }

                if (anySeg)
                {
                    for (int cy = minY; cy <= maxY; cy++)
                    {
                        int rowOffset = (cy - minY) * bw;
                        for (int cx = minX; cx <= maxX; cx++)
                        {
                            if ((crossCounts[rowOffset + (cx - minX)] & 1) == 1)
                                WallBlocked[cx, cy] = true;
                        }
                    }
                }
            }
        }
        // Thick rubble mounds piled against a wall turn into climbable rubble ramps
        for (int cy = 0; cy < GridCells; cy++)
        {
            for (int cx = 0; cx < GridCells; cx++)
            {
                if (!WallBlocked[cx, cy]) continue;
                bool hasRamp = false;
                for (int dy = -1; dy <= 1 && !hasRamp; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = cx + dx, ny = cy + dy;
                        if (nx < 0 || ny < 0 || nx >= GridCells || ny >= GridCells) continue;
                        if (terrain.CellRubble(nx, ny) >= 1.9)
                        {
                            hasRamp = true;
                            break;
                        }
                    }
                }
                if (hasRamp) RubbleRamp[cx, cy] = true;
            }
        }
    }

    private static bool TrySliceTriangleAtZ(in Vector3d a, in Vector3d b, in Vector3d c, double z, out Vector2d p0, out Vector2d p1)
    {
        Vector2d lp0 = default, lp1 = default;
        int count = 0;

        void TestEdge(in Vector3d u, in Vector3d v)
        {
            double du = u.z - z, dv = v.z - z;
            if ((du < 0 && dv < 0) || (du > 0 && dv > 0)) return;
            double denom = v.z - u.z;
            if (Math.Abs(denom) < 1e-12) return;
            double t = (z - u.z) / denom;
            if (t < 0 || t > 1) return;
            var hit = new Vector2d(u.x + (v.x - u.x) * t, u.y + (v.y - u.y) * t);
            if (count == 0) { lp0 = hit; count = 1; }
            else if (hit.DistanceSquared(lp0) > 1e-10) { lp1 = hit; count = 2; }
        }

        TestEdge(a, b); TestEdge(b, c); TestEdge(c, a);
        p0 = lp0; p1 = count == 1 ? lp0 : lp1;
        return count >= 1;
    }

    public FlowFieldInput CaptureFlowFieldInput(SiegeTerrain terrain, SiegeWater water)
    {
        var wallCopy = new bool[GridCells, GridCells];
        var rampCopy = new bool[GridCells, GridCells];
        Array.Copy(WallBlocked, wallCopy, WallBlocked.Length);
        Array.Copy(RubbleRamp, rampCopy, RubbleRamp.Length);

        var cellBed = new double[GridCells, GridCells];
        var cellRubble = new double[GridCells, GridCells];
        var waterDepth = new double[GridCells, GridCells];
        for (int cy = 0; cy < GridCells; cy++)
        {
            for (int cx = 0; cx < GridCells; cx++)
            {
                cellBed[cx, cy] = terrain.CellBed(cx, cy);
                cellRubble[cx, cy] = terrain.CellRubble(cx, cy);
                waterDepth[cx, cy] = water.Depth[cx, cy];
            }
        }
        return new FlowFieldInput(wallCopy, rampCopy, cellBed, cellRubble, waterDepth, GridCells, WorldHalfExtent, GridCellSize);
    }

    public static FlowFieldResult ComputeFlowField(FlowFieldInput input)
    {
        int cells = input.GridCells;
        double halfExtent = input.WorldHalfExtent;
        double cellSize = input.GridCellSize;
        var wallBlocked = input.WallBlocked;
        var rubbleRamp = input.RubbleRamp;
        var cellBed = input.CellBed;
        var cellRubble = input.CellRubble;
        var waterDepthArr = input.WaterDepth;

        var distToKeep = new double[cells, cells];
        var flowDir = new Vector2d[cells, cells];
        var approachDist = new double[cells, cells];
        var approachFlow = new Vector2d[cells, cells];

        for (int cy = 0; cy < cells; cy++)
            for (int cx = 0; cx < cells; cx++)
            {
                distToKeep[cx, cy] = double.PositiveInfinity;
                flowDir[cx, cy] = Vector2d.Zero;
                approachDist[cx, cy] = double.PositiveInfinity;
                approachFlow[cx, cy] = Vector2d.Zero;
            }

        if (!WorldToCell(KeepEntranceX, KeepEntranceY, cells, halfExtent, cellSize, out int gx, out int gy))
            return new FlowFieldResult(distToKeep, flowDir, approachDist, approachFlow);

        // Pass 1: Strictly unblocked Dijkstra (exact breach & rubble-ramp reachability)
        var pq = new PriorityQueue<(int cx, int cy), double>();
        distToKeep[gx, gy] = 0.0;
        pq.Enqueue((gx, gy), 0.0);

        while (pq.TryDequeue(out var cur, out double curDist))
        {
            if (curDist > distToKeep[cur.cx, cur.cy] + 1e-9) continue;
            double curH = cellBed[cur.cx, cur.cy];

            for (int i = 0; i < Neighbors.Length; i++)
            {
                var (dx, dy, stepLen) = Neighbors[i];
                int nx = cur.cx + dx, ny = cur.cy + dy;
                if (nx < 0 || ny < 0 || nx >= cells || ny >= cells) continue;
                bool blocked = wallBlocked[nx, ny] && !rubbleRamp[nx, ny];
                if (blocked) continue;
                if (dx != 0 && dy != 0 && ((wallBlocked[cur.cx + dx, cur.cy] && !rubbleRamp[cur.cx + dx, cur.cy]) || (wallBlocked[cur.cx, cur.cy + dy] && !rubbleRamp[cur.cx, cur.cy + dy])))
                    continue;

                double nextH = cellBed[nx, ny];
                double worldStep = stepLen * cellSize;
                double slope = Math.Abs(nextH - curH) / worldStep;
                if (slope > 1.75) continue;

                double waterDepth = waterDepthArr[nx, ny];
                double waterPenalty = waterDepth > 0.35 ? waterDepth * 6.0 : 0.0;
                double rubH = cellRubble[nx, ny];
                double rubblePenalty = rubH > 0.45 ? rubH * 4.5 : 0.0;
                double rampCost = rubbleRamp[nx, ny] ? RampClimbCost : 0.0;
                double cand = curDist + worldStep * (1.0 + waterPenalty + slope * 0.65) + rubblePenalty + rampCost;
                if (cand < distToKeep[nx, ny])
                {
                    distToKeep[nx, ny] = cand;
                    pq.Enqueue((nx, ny), cand);
                }
            }
        }

        for (int cy = 0; cy < cells; cy++)
        {
            for (int cx = 0; cx < cells; cx++)
            {
                if (double.IsInfinity(distToKeep[cx, cy])) continue;
                double best = distToKeep[cx, cy];
                int bestDx = 0, bestDy = 0;
                for (int i = 0; i < Neighbors.Length; i++)
                {
                    var (dx, dy, _) = Neighbors[i];
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= cells || ny >= cells) continue;
                    if (distToKeep[nx, ny] < best)
                    {
                        best = distToKeep[nx, ny];
                        bestDx = dx; bestDy = dy;
                    }
                }
                if (bestDx != 0 || bestDy != 0)
                    flowDir[cx, cy] = new Vector2d(bestDx, bestDy).Normalized;
            }
        }

        // Pass 2: Wall-penalty Dijkstra so units route around intact walls toward breaches/ramps,
        // or straight up to the nearest dry wall face when no breach exists yet.
        var pq2 = new PriorityQueue<(int cx, int cy), double>();
        approachDist[gx, gy] = 0.0;
        pq2.Enqueue((gx, gy), 0.0);

        while (pq2.TryDequeue(out var cur, out double curDist))
        {
            if (curDist > approachDist[cur.cx, cur.cy] + 1e-9) continue;
            double curH = cellBed[cur.cx, cur.cy];

            for (int i = 0; i < Neighbors.Length; i++)
            {
                var (dx, dy, stepLen) = Neighbors[i];
                int nx = cur.cx + dx, ny = cur.cy + dy;
                if (nx < 0 || ny < 0 || nx >= cells || ny >= cells) continue;

                bool blocked = wallBlocked[nx, ny] && !rubbleRamp[nx, ny];
                if (!blocked && dx != 0 && dy != 0 && ((wallBlocked[cur.cx + dx, cur.cy] && !rubbleRamp[cur.cx + dx, cur.cy]) || (wallBlocked[cur.cx, cur.cy + dy] && !rubbleRamp[cur.cx, cur.cy + dy])))
                    continue;

                double nextH = cellBed[nx, ny];
                double worldStep = stepLen * cellSize;
                double slope = Math.Abs(nextH - curH) / worldStep;
                if (slope > 1.75) continue;

                double waterDepth = waterDepthArr[nx, ny];
                double waterPenalty = waterDepth > 0.35 ? waterDepth * 6.0 : 0.0;
                double rubH = cellRubble[nx, ny];
                double rubblePenalty = rubH > 0.45 ? rubH * 4.5 : 0.0;
                double rampCost = rubbleRamp[nx, ny] ? RampClimbCost : 0.0;
                double wallPenalty = blocked ? WallPenaltyCost : 0.0;
                double cand = curDist + worldStep * (1.0 + waterPenalty + slope * 0.65) + rubblePenalty + rampCost + wallPenalty;
                if (cand < approachDist[nx, ny])
                {
                    approachDist[nx, ny] = cand;
                    pq2.Enqueue((nx, ny), cand);
                }
            }
        }

        for (int cy = 0; cy < cells; cy++)
        {
            for (int cx = 0; cx < cells; cx++)
            {
                double curDist = approachDist[cx, cy];
                if (double.IsInfinity(curDist)) continue;

                double bestOpen = curDist - 1e-9;
                int openDx = 0, openDy = 0;
                double bestAny = curDist;
                int anyDx = 0, anyDy = 0;

                for (int i = 0; i < Neighbors.Length; i++)
                {
                    var (dx, dy, _) = Neighbors[i];
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= cells || ny >= cells) continue;
                    double nd = approachDist[nx, ny];
                    if (nd < bestAny)
                    {
                        bestAny = nd;
                        anyDx = dx; anyDy = dy;
                    }
                    bool blocked = wallBlocked[nx, ny] && !rubbleRamp[nx, ny];
                    if (!blocked && dx != 0 && dy != 0 && ((wallBlocked[cx + dx, cy] && !rubbleRamp[cx + dx, cy]) || (wallBlocked[cx, cy + dy] && !rubbleRamp[cx, cy + dy])))
                        continue;
                    if (!blocked && nd < bestOpen)
                    {
                        bestOpen = nd;
                        openDx = dx; openDy = dy;
                    }
                }

                if (openDx != 0 || openDy != 0)
                    approachFlow[cx, cy] = new Vector2d(openDx, openDy).Normalized;
                else if (anyDx != 0 || anyDy != 0)
                    approachFlow[cx, cy] = new Vector2d(anyDx, anyDy).Normalized;
            }
        }

        return new FlowFieldResult(distToKeep, flowDir, approachDist, approachFlow);
    }

    public void ApplyFlowField(FlowFieldResult result)
    {
        DistanceToKeep = result.DistanceToKeep;
        FlowDir = result.FlowDir;
        ApproachDistance = result.ApproachDistance;
        ApproachFlowDir = result.ApproachFlowDir;
    }

    public void RebuildFlowField(SiegeTerrain terrain, SiegeWater water) =>
        ApplyFlowField(ComputeFlowField(CaptureFlowFieldInput(terrain, water)));

    public bool HasBreachOnFlank(int tier, FlankDir flank, SiegeTerrain? terrain = null)
    {
        var activeMode = terrain?.Mode ?? Mode;
        bool toybox = activeMode == SiegeMode.Toybox;
        if (toybox && tier > 1) return true;

        bool commander = activeMode == SiegeMode.Commander;
        int sides = toybox ? 12 : commander ? (tier == 1 ? 24 : tier == 2 ? 16 : 12) : (tier == 1 ? 16 : tier == 2 ? 12 : 8);
        double angleStep = Math.PI * 2.0 / sides;
        double baseAngle = flank switch
        {
            FlankDir.East => 0.0,
            FlankDir.North => Math.PI * 0.5,
            FlankDir.West => Math.PI,
            _ => -Math.PI * 0.5
        };
        double step = commander ? Math.PI / 60.0 : Math.PI / 45.0;
        double tierR = terrain != null
            ? terrain.RingRadius(tier)
            : toybox
                ? SiegeTerrain.ToyboxOuterRadius
                : commander
                    ? (tier == 1 ? SiegeTerrain.CommanderOuterRadius : tier == 2 ? SiegeTerrain.CommanderMidRadius : SiegeTerrain.CommanderInnerRadius)
                    : SiegeTerrain.TierRadius(tier);
        for (double theta = baseAngle - Math.PI * 0.25 + 0.05; theta <= baseAngle + Math.PI * 0.25 - 0.05; theta += step)
        {
            double rel = ((theta % angleStep) + angleStep) % angleStep;
            if (rel > angleStep * 0.5) rel -= angleStep;
            double polyR = tierR / Math.Cos(rel);
            double ux = Math.Cos(theta);
            double uy = Math.Sin(theta);
            if (commander)
            {
                if (!IsBlockedAt(ux * (polyR - 3.1), uy * (polyR - 3.1))
                    && !IsBlockedAt(ux * (polyR - 1.0), uy * (polyR - 1.0))
                    && !IsBlockedAt(ux * (polyR + 1.0), uy * (polyR + 1.0))
                    && !IsBlockedAt(ux * (polyR + 3.1), uy * (polyR + 3.1)))
                    return true;
            }
            else if (!IsBlockedAt(ux * polyR, uy * polyR))
            {
                return true;
            }
        }
        return false;
    }

    public bool HasBreachAcrossWall(int tier, SiegeTerrain? terrain = null)
    {
        if ((terrain?.Mode ?? Mode) == SiegeMode.Toybox && tier > 1) return true;
        foreach (FlankDir f in Enum.GetValues<FlankDir>())
            if (HasBreachOnFlank(tier, f, terrain)) return true;
        return false;
    }

    public bool HasOpenPathToKeep(double x, double y) =>
        WorldToCellAt(x, y, out int cx, out int cy) && !double.IsInfinity(DistanceToKeep[cx, cy]);

    public double SampleApproachDistance(double x, double y) =>
        WorldToCellAt(x, y, out int cx, out int cy) ? ApproachDistance[cx, cy] : double.PositiveInfinity;

    public bool HasBreachPathFromFlank(FlankDir flank, SiegeTerrain? terrain = null)
    {
        var activeMode = terrain?.Mode ?? Mode;
        var camp = terrain != null
            ? terrain.ActiveFlankCampCenter(flank)
            : SiegeTerrain.FlankUnit(flank) * (activeMode == SiegeMode.Commander ? SiegeTerrain.CommanderCampRadius : activeMode == SiegeMode.Toybox ? SiegeTerrain.ToyboxCampRadius : SiegeTerrain.CampRadius);
        if (!WorldToCellAt(camp.x, camp.y, out int cx, out int cy)) return false;
        return !double.IsInfinity(DistanceToKeep[cx, cy]);
    }

    public Vector2d SampleFlow(double x, double y)
    {
        if (WorldToCellAt(x, y, out int cx, out int cy))
        {
            if (!double.IsInfinity(DistanceToKeep[cx, cy]))
            {
                var dir = FlowDir[cx, cy];
                if (dir.LengthSquared > 1e-6) return dir;
            }
            var appDir = ApproachFlowDir[cx, cy];
            if (appDir.LengthSquared > 1e-6) return appDir;
        }
        var toKeep = new Vector2d(KeepEntranceX - x, KeepEntranceY - y);
        return toKeep.LengthSquared > 1e-6 ? toKeep.Normalized : Vector2d.Zero;
    }

    public bool IsBlockedAt(double x, double y)
    {
        if (!WorldToCellAt(x, y, out int cx, out int cy)) return false;
        return WallBlocked[cx, cy] && !RubbleRamp[cx, cy];
    }
}
