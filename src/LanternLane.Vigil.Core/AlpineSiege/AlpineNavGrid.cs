using g3;

namespace LanternLane.Vigil.Core.AlpineSiege;

/// <summary>
/// 128x128 Dijkstra flow-field navigation across the 200 m alpine amphitheater.
/// Forces enemies onto viaducts (or steep outer goat trails when a viaduct is dropped),
/// winding hairpin switchbacks, and rubble-choked approaches.
/// </summary>
public sealed class AlpineNavGrid
{
    public const int Cells = AlpineTerrain.Cells; // 128x128
    private static readonly int[] Dx = { -1, 1, 0, 0, -1, 1, -1, 1 };
    private static readonly int[] Dy = { 0, 0, -1, 1, -1, -1, 1, 1 };
    private static readonly double[] StepLen = { 1, 1, 1, 1, 1.41421356, 1.41421356, 1.41421356, 1.41421356 };

    private readonly double[,] dist = new double[Cells, Cells];
    private readonly Vector2d[,] flow = new Vector2d[Cells, Cells];
    private readonly bool[,] blocked = new bool[Cells, Cells];

    public static int WorldToCell(double coord) =>
        Math.Clamp((int)Math.Floor((coord + AlpineTerrain.HalfExtent) / AlpineTerrain.CellSize), 0, Cells - 1);

    public static double CellCenter(int i) => -AlpineTerrain.HalfExtent + (i + 0.5) * AlpineTerrain.CellSize;

    private readonly double[] cellZ = new double[Cells * Cells];
    private readonly double[] cellRubble = new double[Cells * Cells];
    private readonly double[] cellWater = new double[Cells * Cells];
    private readonly double[] cellFire = new double[Cells * Cells];
    private readonly double[] bastionCost = new double[Cells * Cells];
    private readonly double[] distFlat = new double[Cells * Cells];
    private readonly bool[] isRoad = new bool[Cells * Cells];
    private readonly bool[] blockedFlat = new bool[Cells * Cells];

    public void Rebuild(AlpineTerrain terrain, AlpineFortress fortress, AlpineFluids fluids)
    {
        Buffer.BlockCopy(fluids.WaterDepth, 0, cellWater, 0, Cells * Cells * sizeof(double));
        Buffer.BlockCopy(fluids.FireTimer, 0, cellFire, 0, Cells * Cells * sizeof(double));
        Array.Clear(bastionCost, 0, bastionCost.Length);

        for (int ix = 0; ix < Cells; ix++)
        {
            double x = CellCenter(ix);
            int rowOff = ix * Cells;
            for (int iy = 0; iy < Cells; iy++)
            {
                double y = CellCenter(iy);
                int idx = rowOff + iy;
                distFlat[idx] = double.PositiveInfinity;
                flow[ix, iy] = Vector2d.Zero;
                bool onBridge = fortress.IsOnWalkableBridge(x, y, out double deckZ);
                bool chasmGap = terrain.IsInChasm(x, y) && !onBridge;
                blockedFlat[idx] = chasmGap;
                blocked[ix, iy] = chasmGap;
                cellZ[idx] = onBridge ? deckZ : terrain.SampleHeight(x, y);
                isRoad[idx] = onBridge || terrain.IsOnRoad(x, y);
                cellRubble[idx] = terrain.Rubble[ix, iy];
            }
        }

        // Strictly block solid non-gate curtain walls so columns funnel to gates/breaches instead of ghosting through masonry.
        // Gates stay passable in Dijkstra (mild +12.0 cost) so enemies converge on them to breach them.
        foreach (var wb in fortress.Blocks)
        {
            var box = wb.Bounds;
            double pad = wb.IsGate ? 0.0 : 0.5;
            int minIx = Math.Max(0, (int)Math.Floor((box.Min.x - pad + AlpineTerrain.HalfExtent) / AlpineTerrain.CellSize));
            int maxIx = Math.Min(Cells - 1, (int)Math.Ceiling((box.Max.x + pad + AlpineTerrain.HalfExtent) / AlpineTerrain.CellSize));
            int minIy = Math.Max(0, (int)Math.Floor((box.Min.y - pad + AlpineTerrain.HalfExtent) / AlpineTerrain.CellSize));
            int maxIy = Math.Min(Cells - 1, (int)Math.Ceiling((box.Max.y + pad + AlpineTerrain.HalfExtent) / AlpineTerrain.CellSize));
            for (int ix = minIx; ix <= maxIx; ix++)
            {
                double wx = CellCenter(ix);
                if (wx < box.Min.x - pad || wx > box.Max.x + pad) continue;
                int rowOff = ix * Cells;
                for (int iy = minIy; iy <= maxIy; iy++)
                {
                    double wy = CellCenter(iy);
                    if (wy < box.Min.y - pad || wy > box.Max.y + pad) continue;
                    int idx = rowOff + iy;
                    if (wb.IsGate)
                        bastionCost[idx] = Math.Max(bastionCost[idx], 12.0);
                    else
                    {
                        blockedFlat[idx] = true;
                        blocked[ix, iy] = true;
                    }
                }
            }
        }

        // Seed Dijkstra goal at the High Alpine Keep plateau
        var pq = new PriorityQueue<int, double>(Cells * 4);
        int gx = WorldToCell(terrain.KeepPos.x);
        int gy = WorldToCell(terrain.KeepPos.y);
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                int ix = Math.Clamp(gx + dx, 0, Cells - 1);
                int iy = Math.Clamp(gy + dy, 0, Cells - 1);
                int idx = ix * Cells + iy;
                distFlat[idx] = 0.0;
                pq.Enqueue(idx, 0.0);
            }
        }

        while (pq.TryDequeue(out int cIdx, out double cd))
        {
            if (cd > distFlat[cIdx] + 1e-12) continue;
            int cx = cIdx / Cells;
            int cy = cIdx - cx * Cells;
            double cz = cellZ[cIdx];

            for (int d = 0; d < 8; d++)
            {
                int nx = cx + Dx[d], ny = cy + Dy[d];
                if (nx < 0 || ny < 0 || nx >= Cells || ny >= Cells) continue;
                int nIdx = nx * Cells + ny;
                if (blockedFlat[nIdx]) continue;

                double nz = cellZ[nIdx];
                double horiz = StepLen[d] * AlpineTerrain.CellSize;
                double slope = Math.Abs(nz - cz) / horiz;
                double cost = StepLen[d];

                if (isRoad[nIdx])
                    cost *= 0.45;
                else if (slope > 0.95)
                    cost *= 16.0; // Sheer cliffs heavily penalized so columns wind up switchbacks
                else if (slope > 0.55)
                    cost *= 4.8;

                // Rubble mounds from rockslides physically choke and reroute approaches
                double rub = cellRubble[nIdx];
                if (rub > 0.25) cost += rub * 3.8;

                // Deep moving water & burning pitch slightly deter pathing
                double wd = cellWater[nIdx];
                if (wd > 0.35) cost += wd * 1.8;
                if (cellFire[nIdx] > 0.5) cost += 6.0;

                cost += bastionCost[nIdx];

                // Prefer marching toward gates cleanly rather than flat cliff wings
                double nwx = CellCenter(nx), nwy = CellCenter(ny);
                if (Math.Abs(nwx) > 195.0 && nwy > -100.0) cost += 8.0;

                double nd = cd + cost;
                if (nd < distFlat[nIdx])
                {
                    distFlat[nIdx] = nd;
                    pq.Enqueue(nIdx, nd);
                }
            }
        }

        Buffer.BlockCopy(distFlat, 0, dist, 0, Cells * Cells * sizeof(double));

        for (int iy = 1; iy < Cells - 1; iy++)
        {
            for (int ix = 1; ix < Cells - 1; ix++)
            {
                double bestD = distFlat[ix * Cells + iy];
                Vector2d bestDir = new(0.0, 1.0);
                for (int d = 0; d < 8; d++)
                {
                    int nx = ix + Dx[d], ny = iy + Dy[d];
                    double nd = distFlat[nx * Cells + ny];
                    if (nd < bestD)
                    {
                        bestD = nd;
                        bestDir = new Vector2d(Dx[d], Dy[d]).Normalized;
                    }
                }
                flow[ix, iy] = bestDir;
            }
        }
    }

    public Vector2d SampleFlow(double x, double y)
    {
        int ix = WorldToCell(x), iy = WorldToCell(y);
        var f = flow[ix, iy];
        if (f.LengthSquared < 1e-6)
        {
            var toKeep = new Vector2d(0.0 - x, AlpineTerrain.KeepCenterY - y);
            return toKeep.LengthSquared > 1e-4 ? toKeep.Normalized : new Vector2d(0.0, 1.0);
        }
        return f;
    }

    public bool IsBlocked(double x, double y) => blocked[WorldToCell(x), WorldToCell(y)];
}
