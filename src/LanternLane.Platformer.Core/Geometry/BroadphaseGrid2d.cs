using LanternLane.Platformer.Core.Simulation;

namespace LanternLane.Platformer.Core.Geometry;

/// <summary>
/// Deterministic uniform grid broadphase for axis-aligned bounding boxes, paired with exact brute-force query
/// so runtime checks and tests can continuously verify broadphase == brute force.
/// </summary>
public sealed class BroadphaseGrid2d
{
    private readonly double cellSize;
    private readonly Dictionary<(int, int), List<int>> cells = new();
    private readonly Dictionary<int, Rect2d> items = new();

    public BroadphaseGrid2d(double cellSize)
    {
        if (!(cellSize > 0.0) || !double.IsFinite(cellSize))
            throw new ArgumentOutOfRangeException(nameof(cellSize));
        this.cellSize = cellSize;
    }

    public int Count => items.Count;

    public void Clear()
    {
        cells.Clear();
        items.Clear();
    }

    public void Insert(int id, Rect2d bounds)
    {
        items[id] = bounds;
        int minCx = CellIndex(bounds.MinX);
        int maxCx = CellIndex(bounds.MaxX);
        int minCy = CellIndex(bounds.MinY);
        int maxCy = CellIndex(bounds.MaxY);

        for (int cy = minCy; cy <= maxCy; cy++)
        {
            for (int cx = minCx; cx <= maxCx; cx++)
            {
                var key = (cx, cy);
                if (!cells.TryGetValue(key, out var list))
                {
                    list = new List<int>(4);
                    cells[key] = list;
                }
                list.Add(id);
            }
        }
    }

    /// <summary>
    /// Returns strictly overlapping item IDs sorted ascending (matching QueryBruteForce identically).
    /// </summary>
    public List<int> Query(Rect2d queryBox)
    {
        var seen = new HashSet<int>();
        var result = new List<int>();
        int minCx = CellIndex(queryBox.MinX);
        int maxCx = CellIndex(queryBox.MaxX);
        int minCy = CellIndex(queryBox.MinY);
        int maxCy = CellIndex(queryBox.MaxY);

        for (int cy = minCy; cy <= maxCy; cy++)
        {
            for (int cx = minCx; cx <= maxCx; cx++)
            {
                if (!cells.TryGetValue((cx, cy), out var list))
                    continue;
                for (int i = 0; i < list.Count; i++)
                {
                    int id = list[i];
                    if (seen.Add(id) && items[id].Intersects(queryBox))
                        result.Add(id);
                }
            }
        }

        result.Sort();
        return result;
    }

    public List<int> QueryBruteForce(Rect2d queryBox)
    {
        var result = new List<int>();
        foreach (var kv in items)
        {
            if (kv.Value.Intersects(queryBox))
                result.Add(kv.Key);
        }
        result.Sort();
        return result;
    }

    private int CellIndex(double coord) => (int)Math.Floor(coord / cellSize);
}
