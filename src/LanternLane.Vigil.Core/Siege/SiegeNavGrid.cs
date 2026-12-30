using g3;

namespace LanternLane.Vigil.Core.Siege;

/// <summary>
/// 80x80 navigation and Dijkstra flow-field grid aligned with SiegeTerrain cells.
/// Derives wall blocking directly from exact DMesh3 triangles across all 3 towering walls
/// so cutting a boolean hole or collapsing a lower course immediately opens a walkable breach.
/// </summary>
public sealed class SiegeNavGrid
{
    public const int Cells = SiegeTerrain.Cells;
    public const double KeepEntranceX = 0.0;
    public const double KeepEntranceY = -34.5;

    public readonly bool[,] WallBlocked = new bool[Cells, Cells];
    public readonly double[,] DistanceToKeep = new double[Cells, Cells];
    public readonly Vector2d[,] FlowDir = new Vector2d[Cells, Cells];

    private static readonly (int dx, int dy, double dist)[] Neighbors =
    {
        (1, 0, 1.0), (-1, 0, 1.0), (0, 1, 1.0), (0, -1, 1.0),
        (1, 1, 1.4142), (-1, 1, 1.4142), (1, -1, 1.4142), (-1, -1, 1.4142)
    };

    public static bool WorldToCell(double x, double y, out int cx, out int cy)
    {
        cx = (int)Math.Floor((x + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize);
        cy = (int)Math.Floor((y + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize);
        return cx >= 0 && cy >= 0 && cx < Cells && cy < Cells;
    }

    public static bool IsFlankCliff(double x, double y)
    {
        double ax = Math.Abs(x);
        if (y >= 13.5 && y <= 18.5 && ax >= 22.8) return true;   // Flanks of Wall 1 (Maria)
        if (y >= -5.5 && y <= -0.5 && ax >= 18.8) return true;   // Flanks of Wall 2 (Rose)
        if (y >= -27.5 && y <= -22.5 && ax >= 14.8) return true; // Flanks of Wall 3 (Sina)
        return false;
    }

    /// <summary>
    /// Recomputes which cells are blocked by intact wall masonry within the pedestrian corridor
    /// [ground + 0.35, ground + 2.35] directly from exact DMesh3 triangles.
    /// </summary>
    public void RebuildWallMask(SiegeWall wall, SiegeTerrain terrain)
    {
        Array.Clear(WallBlocked, 0, WallBlocked.Length);
        const double halfPad = SiegeTerrain.CellSize * 0.50;

        for (int cy = 0; cy < Cells; cy++)
        {
            double yc = SiegeTerrain.CellCenterCoord(cy);
            for (int cx = 0; cx < Cells; cx++)
            {
                double xc = SiegeTerrain.CellCenterCoord(cx);
                if (IsFlankCliff(xc, yc))
                    WallBlocked[cx, cy] = true;
            }
        }

        Vector3d a = Vector3d.Zero, b = Vector3d.Zero, c = Vector3d.Zero;
        foreach (var block in wall.Blocks)
        {
            var box = block.Bounds;
            int minX = Math.Max(0, (int)Math.Floor((box.Min.x - halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
            int maxX = Math.Min(Cells - 1, (int)Math.Ceiling((box.Max.x + halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
            int minY = Math.Max(0, (int)Math.Floor((box.Min.y - halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
            int maxY = Math.Min(Cells - 1, (int)Math.Ceiling((box.Max.y + halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));

            var mesh = block.Mesh;
            // Fast 2D scanline parity buffer per slice height so thick solid blocks (> 2*halfPad)
            // never leave hollow unblocked center cells, while boolean cavities open immediately.
            int bw = maxX - minX + 1;
            int bh = maxY - minY + 1;
            var crossCounts = new int[bw * bh];
            var sliceSegs = new List<(Vector2d p0, Vector2d p1)>(64);

            for (int sliceIdx = 0; sliceIdx < 3; sliceIdx++)
            {
                double sliceFrac = sliceIdx == 0 ? 0.50 : sliceIdx == 1 ? 0.22 : 0.78;
                sliceSegs.Clear();
                Array.Clear(crossCounts, 0, crossCounts.Length);

                // Pick representative ground height for the block footprint
                double sampleGround = terrain.SampleHeight(0.5 * (box.Min.x + box.Max.x), 0.5 * (box.Min.y + box.Max.y));
                double zSlice = sampleGround + 0.35 + sliceFrac * 2.00;
                if (zSlice < box.Min.z || zSlice > box.Max.z) continue;

                foreach (int t in mesh.TriangleIndices())
                {
                    mesh.GetTriVertices(t, ref a, ref b, ref c);
                    double triMinZ = Math.Min(a.z, Math.Min(b.z, c.z));
                    double triMaxZ = Math.Max(a.z, Math.Max(b.z, c.z));
                    if (triMaxZ < zSlice || triMinZ > zSlice) continue;
                    if (!TrySliceTriangleAtZ(a, b, c, zSlice, out var p0, out var p1)) continue;
                    sliceSegs.Add((p0, p1));

                    // Mark boundary cells close to the sliced edge
                    int sMinX = Math.Max(minX, (int)Math.Floor((Math.Min(p0.x, p1.x) - halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
                    int sMaxX = Math.Min(maxX, (int)Math.Ceiling((Math.Max(p0.x, p1.x) + halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
                    int sMinY = Math.Max(minY, (int)Math.Floor((Math.Min(p0.y, p1.y) - halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
                    int sMaxY = Math.Min(maxY, (int)Math.Ceiling((Math.Max(p0.y, p1.y) + halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
                    for (int cy = sMinY; cy <= sMaxY; cy++)
                    {
                        double yc = SiegeTerrain.CellCenterCoord(cy);
                        for (int cx = sMinX; cx <= sMaxX; cx++)
                        {
                            if (WallBlocked[cx, cy]) continue;
                            double xc = SiegeTerrain.CellCenterCoord(cx);
                            if (DistPointToSegment2D(xc, yc, p0.x, p0.y, p1.x, p1.y) <= halfPad)
                                WallBlocked[cx, cy] = true;
                        }
                    }

                    // Record +X ray crossings for even-odd point-in-polygon fill
                    if (Math.Abs(p1.y - p0.y) < 1e-9) continue;
                    double yLo = Math.Min(p0.y, p1.y);
                    double yHi = Math.Max(p0.y, p1.y);
                    int rMin = Math.Max(minY, (int)Math.Floor((yLo + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
                    int rMax = Math.Min(maxY, (int)Math.Ceiling((yHi + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
                    for (int cy = rMin; cy <= rMax; cy++)
                    {
                        double yc = SiegeTerrain.CellCenterCoord(cy);
                        if ((p0.y > yc) == (p1.y > yc)) continue;
                        double xHit = p0.x + (yc - p0.y) * (p1.x - p0.x) / (p1.y - p0.y);
                        int rowOffset = (cy - minY) * bw;
                        for (int cx = minX; cx <= maxX; cx++)
                        {
                            double xc = SiegeTerrain.CellCenterCoord(cx);
                            if (xc < xHit)
                                crossCounts[rowOffset + (cx - minX)]++;
                        }
                    }
                }

                // Mark cells strictly inside the closed 2D wall slice
                if (sliceSegs.Count > 0)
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
    }

    private static bool TrySliceTriangleAtZ(in Vector3d a, in Vector3d b, in Vector3d c, double z, out Vector2d p0, out Vector2d p1)
    {
        Vector2d lp0 = default;
        Vector2d lp1 = default;
        int count = 0;

        void TestEdge(in Vector3d u, in Vector3d v)
        {
            double du = u.z - z;
            double dv = v.z - z;
            if ((du < 0 && dv < 0) || (du > 0 && dv > 0)) return;
            double denom = v.z - u.z;
            if (Math.Abs(denom) < 1e-12) return;
            double t = (z - u.z) / denom;
            if (t < 0 || t > 1) return;
            var hit = new Vector2d(u.x + (v.x - u.x) * t, u.y + (v.y - u.y) * t);
            if (count == 0) { lp0 = hit; count = 1; }
            else if (hit.DistanceSquared(lp0) > 1e-10) { lp1 = hit; count = 2; }
        }

        TestEdge(a, b);
        TestEdge(b, c);
        TestEdge(c, a);
        p0 = lp0;
        p1 = count == 1 ? lp0 : lp1;
        return count >= 1;
    }

    private static double DistPointToSegment2D(double px, double py, double ax, double ay, double bx, double by)
    {
        double abx = bx - ax, aby = by - ay;
        double len2 = abx * abx + aby * aby;
        if (len2 < 1e-12) return Math.Sqrt((px - ax) * (px - ax) + (py - ay) * (py - ay));
        double t = Math.Clamp(((px - ax) * abx + (py - ay) * aby) / len2, 0.0, 1.0);
        double dx = px - (ax + t * abx);
        double dy = py - (ay + t * aby);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static bool PointInTri2D(double px, double py, double ax, double ay, double bx, double by, double cx, double cy)
    {
        double d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by);
        double d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy);
        double d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay);
        bool hasNeg = d1 < 0 || d2 < 0 || d3 < 0;
        bool hasPos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(hasNeg && hasPos);
    }

    public void RebuildFlowField(SiegeTerrain terrain, SiegeWater water)
    {
        for (int cy = 0; cy < Cells; cy++)
        {
            for (int cx = 0; cx < Cells; cx++)
            {
                DistanceToKeep[cx, cy] = double.PositiveInfinity;
                FlowDir[cx, cy] = Vector2d.Zero;
            }
        }

        if (!WorldToCell(KeepEntranceX, KeepEntranceY, out int gx, out int gy)) return;
        var pq = new PriorityQueue<(int cx, int cy), double>();
        DistanceToKeep[gx, gy] = 0.0;
        pq.Enqueue((gx, gy), 0.0);

        while (pq.TryDequeue(out var cur, out double curDist))
        {
            if (curDist > DistanceToKeep[cur.cx, cur.cy] + 1e-9) continue;
            double curH = terrain.CellBed(cur.cx, cur.cy);

            for (int i = 0; i < Neighbors.Length; i++)
            {
                var (dx, dy, stepLen) = Neighbors[i];
                int nx = cur.cx + dx, ny = cur.cy + dy;
                if (nx < 0 || ny < 0 || nx >= Cells || ny >= Cells) continue;
                if (WallBlocked[nx, ny]) continue;

                if (dx != 0 && dy != 0 && (WallBlocked[cur.cx + dx, cur.cy] || WallBlocked[cur.cx, cur.cy + dy]))
                    continue;

                double nextH = terrain.CellBed(nx, ny);
                double worldStep = stepLen * SiegeTerrain.CellSize;
                double slope = Math.Abs(nextH - curH) / worldStep;
                if (slope > 1.55) continue;

                double waterDepth = water.Depth[nx, ny];
                double waterPenalty = waterDepth > 0.16 ? waterDepth * 8.5 : 0.0;
                double slopePenalty = slope * 0.70;
                double cand = curDist + worldStep * (1.0 + waterPenalty + slopePenalty);
                if (cand < DistanceToKeep[nx, ny])
                {
                    DistanceToKeep[nx, ny] = cand;
                    pq.Enqueue((nx, ny), cand);
                }
            }
        }

        for (int cy = 0; cy < Cells; cy++)
        {
            for (int cx = 0; cx < Cells; cx++)
            {
                if (double.IsInfinity(DistanceToKeep[cx, cy])) continue;
                double best = DistanceToKeep[cx, cy];
                int bestDx = 0, bestDy = 0;
                for (int i = 0; i < Neighbors.Length; i++)
                {
                    var (dx, dy, _) = Neighbors[i];
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= Cells || ny >= Cells) continue;
                    if (DistanceToKeep[nx, ny] < best)
                    {
                        best = DistanceToKeep[nx, ny];
                        bestDx = dx;
                        bestDy = dy;
                    }
                }
                if (bestDx != 0 || bestDy != 0)
                    FlowDir[cx, cy] = new Vector2d(bestDx, bestDy).Normalized;
            }
        }
    }

    public bool HasBreachAcrossWall(int tier)
    {
        double yWall = tier == 1 ? SiegeTerrain.WallOuterY : tier == 2 ? SiegeTerrain.WallMidY : SiegeTerrain.WallInnerY;
        double span = tier == 1 ? 21.0 : tier == 2 ? 17.0 : 13.0;
        for (double x = -span; x <= span; x += SiegeTerrain.CellSize)
        {
            if (!IsBlockedAt(x, yWall))
                return true;
        }
        return false;
    }

    public bool HasBreachPathFromNorth()
    {
        if (!WorldToCell(0.0, 32.0, out int cx, out int cy)) return false;
        for (int dx = -6; dx <= 6; dx++)
        {
            int sx = cx + dx;
            if (sx >= 0 && sx < Cells && !double.IsInfinity(DistanceToKeep[sx, cy]))
                return true;
        }
        return false;
    }

    public Vector2d SampleFlow(double x, double y)
    {
        if (!WorldToCell(x, y, out int cx, out int cy))
            return (new Vector2d(KeepEntranceX - x, KeepEntranceY - y)).Normalized;
        var dir = FlowDir[cx, cy];
        if (dir.LengthSquared > 1e-6) return dir;
        var toKeep = new Vector2d(KeepEntranceX - x, KeepEntranceY - y);
        return toKeep.LengthSquared > 1e-6 ? toKeep.Normalized : Vector2d.Zero;
    }

    public bool IsBlockedAt(double x, double y)
    {
        if (!WorldToCell(x, y, out int cx, out int cy)) return false;
        return WallBlocked[cx, cy];
    }
}
