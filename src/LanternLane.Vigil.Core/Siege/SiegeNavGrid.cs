using g3;

namespace LanternLane.Vigil.Core.Siege;

/// <summary>
/// 64x64 navigation and flow-field grid aligned with SiegeTerrain cells.
/// Derives wall blocking directly from exact DMesh3 triangles intersecting the pedestrian height band
/// so cutting a boolean hole or collapsing a lower course immediately opens a walkable breach.
/// </summary>
public sealed class SiegeNavGrid
{
    public const int Cells = SiegeTerrain.Cells;
    public const double KeepEntranceX = 0.0;
    public const double KeepEntranceY = -9.2;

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

    public static bool IsFlankCliff(double x, double y) =>
        Math.Abs(x) >= 13.4 && y >= -3.6 && y <= -0.8;

    /// <summary>
    /// Recomputes which cells are blocked by intact wall masonry within the pedestrian corridor
    /// [ground + 0.30, ground + 1.80] directly from the exact DMesh3 triangles.
    /// </summary>
    public void RebuildWallMask(SiegeWall wall, SiegeTerrain terrain)
    {
        Array.Clear(WallBlocked, 0, WallBlocked.Length);
        const double halfPad = SiegeTerrain.CellSize * 0.42;

        // Mark natural steep rock flanks outside the twin towers so siege forces assault the wall/breach.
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
            foreach (int t in mesh.TriangleIndices())
            {
                mesh.GetTriVertices(t, ref a, ref b, ref c);
                double triMinZ = Math.Min(a.z, Math.Min(b.z, c.z));
                double triMaxZ = Math.Max(a.z, Math.Max(b.z, c.z));
                double triMinX = Math.Min(a.x, Math.Min(b.x, c.x));
                double triMaxX = Math.Max(a.x, Math.Max(b.x, c.x));
                double triMinY = Math.Min(a.y, Math.Min(b.y, c.y));
                double triMaxY = Math.Max(a.y, Math.Max(b.y, c.y));

                int tMinX = Math.Max(minX, (int)Math.Floor((triMinX - halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
                int tMaxX = Math.Min(maxX, (int)Math.Ceiling((triMaxX + halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
                int tMinY = Math.Max(minY, (int)Math.Floor((triMinY - halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));
                int tMaxY = Math.Min(maxY, (int)Math.Ceiling((triMaxY + halfPad + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize));

                for (int cy = tMinY; cy <= tMaxY; cy++)
                {
                    double yc = SiegeTerrain.CellCenterCoord(cy);
                    for (int cx = tMinX; cx <= tMaxX; cx++)
                    {
                        if (WallBlocked[cx, cy]) continue;
                        double xc = SiegeTerrain.CellCenterCoord(cx);
                        double g = terrain.CellBed(cx, cy);
                        double zLo = g + 0.30;
                        double zHi = g + 1.80;
                        if (triMaxZ < zLo || triMinZ > zHi) continue;

                        if (TriangleHitsSlabCell(a, b, c, xc, yc, halfPad, zLo, zHi))
                            WallBlocked[cx, cy] = true;
                    }
                }
            }
        }
    }

    private static bool TriangleHitsSlabCell(
        in Vector3d a, in Vector3d b, in Vector3d c,
        double cx, double cy, double pad, double zLo, double zHi)
    {
        // Fast check: exact horizontal slice at pedestrian waist height (plus two secondary heights)
        for (int s = 0; s < 3; s++)
        {
            double z = s == 0 ? 0.5 * (zLo + zHi) : s == 1 ? zLo + 0.12 : zHi - 0.12;
            if (TrySliceTriangleAtZ(a, b, c, z, out var p0, out var p1))
            {
                if (DistPointToSegment2D(cx, cy, p0.x, p0.y, p1.x, p1.y) <= pad)
                    return true;
            }
        }

        // Also catch shallow horizontal caps inside the corridor slab
        double midZ = 0.5 * (zLo + zHi);
        if (Math.Abs(a.z - b.z) < 0.15 && Math.Abs(a.z - c.z) < 0.15 && a.z >= zLo && a.z <= zHi)
        {
            if (PointInTri2D(cx, cy, a.x, a.y, b.x, b.y, c.x, c.y)
                || DistPointToSegment2D(cx, cy, a.x, a.y, b.x, b.y) <= pad
                || DistPointToSegment2D(cx, cy, b.x, b.y, c.x, c.y) <= pad
                || DistPointToSegment2D(cx, cy, c.x, c.y, a.x, a.y) <= pad)
                return true;
        }
        else if (a.z >= zLo && a.z <= zHi && Math.Abs(a.z - midZ) <= 0.75)
        {
            if (Math.Abs(a.x - cx) <= pad && Math.Abs(a.y - cy) <= pad) return true;
        }

        return false;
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

    /// <summary>
    /// Computes Dijkstra travel distance to the Keep entrance and a smooth flow vector field.
    /// Deep water carries high cost so raiders prefer dry ground or bridges, but will wade if forced.
    /// </summary>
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

                // Prevent squeezing diagonally between two blocked wall cells
                if (dx != 0 && dy != 0 && (WallBlocked[cur.cx + dx, cur.cy] || WallBlocked[cur.cx, cur.cy + dy]))
                    continue;

                double nextH = terrain.CellBed(nx, ny);
                double worldStep = stepLen * SiegeTerrain.CellSize;
                double slope = Math.Abs(nextH - curH) / worldStep;
                if (slope > 1.35) continue;

                double waterDepth = water.Depth[nx, ny];
                double waterPenalty = waterDepth > 0.14 ? waterDepth * 9.0 : 0.0;
                double slopePenalty = slope * 0.85;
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

    public bool HasBreachPathFromNorth()
    {
        if (!WorldToCell(0.0, 11.5, out int cx, out int cy)) return false;
        // Sample a small band along the northern approach ridge
        for (int dx = -4; dx <= 4; dx++)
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
        // Fallback: gently steer toward Keep entrance if isolated/trapped near an intact wall
        var toKeep = new Vector2d(KeepEntranceX - x, KeepEntranceY - y);
        return toKeep.LengthSquared > 1e-6 ? toKeep.Normalized : Vector2d.Zero;
    }

    public bool IsBlockedAt(double x, double y)
    {
        if (!WorldToCell(x, y, out int cx, out int cy)) return false;
        return WallBlocked[cx, cy];
    }
}
