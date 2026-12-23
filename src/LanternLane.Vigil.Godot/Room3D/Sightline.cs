using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Whether something that stands still is between two points; the triangles are sorted into squares of 2 m once.</summary>
public sealed class Sightline
{
    private readonly Dictionary<(int, int), List<(Vector3 A, Vector3 B, Vector3 C)>> cells = new();

    public Sightline(params MeshBin[] bins)
    {
        foreach (var bin in bins)
            foreach (var (a, b, c) in bin.Triangles())
            {
                // only what stands higher than a knee can hide somebody; in Godot x is east and -z north
                if (Math.Max(a.Y, Math.Max(b.Y, c.Y)) < 0.5f) continue;
                for (int i = Cell(Math.Min(a.X, Math.Min(b.X, c.X))); i <= Cell(Math.Max(a.X, Math.Max(b.X, c.X))); i++)
                    for (int j = Cell(Math.Min(-a.Z, Math.Min(-b.Z, -c.Z))); j <= Cell(Math.Max(-a.Z, Math.Max(-b.Z, -c.Z))); j++)
                    {
                        if (!cells.TryGetValue((i, j), out var list)) cells[(i, j)] = list = new();
                        list.Add((a, b, c));
                    }
            }
    }

    private static int Cell(float v) => (int)Math.Floor(v / 2);

    /// <summary>Both points in game space: x east, y north, z up.</summary>
    public bool Blocked(Vector3d from, Vector3d to)
    {
        Vector3 a = MeshBin.ToGodot(from), b = MeshBin.ToGodot(to), way = b - a;
        var seen = new HashSet<(int, int)>();
        int steps = 1 + (int)(way.Length() / 0.25f);
        for (int k = 0; k <= steps; k++)
        {
            var s = a + way * ((float)k / steps);
            var cell = (Cell(s.X), Cell(-s.Z));
            if (!seen.Add(cell) || !cells.TryGetValue(cell, out var list)) continue;
            foreach (var t in list)
                if (Geometry3D.SegmentIntersectsTriangle(a, b, t.A, t.B, t.C).VariantType != Variant.Type.Nil) return true;
        }
        return false;
    }
}
