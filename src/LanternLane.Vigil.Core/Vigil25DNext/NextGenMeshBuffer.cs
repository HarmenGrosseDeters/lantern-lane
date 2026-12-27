using g3;

namespace LanternLane.Vigil.Core.Vigil25DNext;

/// <summary>
/// Engine-agnostic indexed triangle mesh buffer carrying positions, smooth/faceted 3D normals,
/// continuous UVs, and RGBA vertex attributes (COLOR.r = interior AO / sway weight, COLOR.g = rim/upward bias,
/// COLOR.b = zone/material tag, COLOR.a = feathered skirt / penumbra falloff).
/// Designed for zero-overhead upload to Godot ArrayMesh and future graduation into geometry3Sharp.
/// </summary>
public sealed class NextGenMeshBuffer
{
    public List<Vector3d> Positions { get; } = new();
    public List<Vector3d> Normals { get; } = new();
    public List<Vector2d> Uvs { get; } = new();
    public List<Vector4f> Colors { get; } = new();
    public List<int> Indices { get; } = new();

    public int VertexCount => Positions.Count;
    public int TriangleCount => Indices.Count / 3;

    public int AddVertex(Vector3d pos, Vector3d normal, Vector2d uv, Vector4f color)
    {
        int id = Positions.Count;
        Positions.Add(pos);
        Normals.Add(normal);
        Uvs.Add(uv);
        Colors.Add(color);
        return id;
    }

    public void AddTriangle(int a, int b, int c)
    {
        Indices.Add(a);
        Indices.Add(b);
        Indices.Add(c);
    }

    public void AddQuad(int a, int b, int c, int d)
    {
        Indices.Add(a); Indices.Add(b); Indices.Add(c);
        Indices.Add(a); Indices.Add(c); Indices.Add(d);
    }

    public void Clear()
    {
        Positions.Clear();
        Normals.Clear();
        Uvs.Clear();
        Colors.Clear();
        Indices.Clear();
    }

    public bool AllFinite()
    {
        foreach (var p in Positions)
            if (!double.IsFinite(p.x) || !double.IsFinite(p.y) || !double.IsFinite(p.z)) return false;
        foreach (var n in Normals)
            if (!double.IsFinite(n.x) || !double.IsFinite(n.y) || !double.IsFinite(n.z)) return false;
        foreach (var u in Uvs)
            if (!double.IsFinite(u.x) || !double.IsFinite(u.y)) return false;
        foreach (var c in Colors)
            if (!float.IsFinite(c.x) || !float.IsFinite(c.y) || !float.IsFinite(c.z) || !float.IsFinite(c.w)) return false;
        return true;
    }
}
