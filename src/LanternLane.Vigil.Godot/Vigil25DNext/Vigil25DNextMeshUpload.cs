using Godot;
using LanternLane.Vigil.Core.Vigil25DNext;

namespace LanternLane.Vigil.Godot.Vigil25DNext;

/// <summary>
/// Fast, zero-allocation-friendly converter from pure C# <see cref="NextGenMeshBuffer"/>
/// into Godot 4 <see cref="ArrayMesh"/> for all 6 next-gen 2.5D geometric engine modules.
/// </summary>
public static class Vigil25DNextMeshUpload
{
    public static ArrayMesh ToArrayMesh(NextGenMeshBuffer buf)
    {
        var mesh = new ArrayMesh();
        if (buf.VertexCount == 0 || buf.Indices.Count < 3)
            return mesh;

        int n = buf.VertexCount;
        var verts = new Vector3[n];
        var norms = new Vector3[n];
        var uvs = new Vector2[n];
        var cols = new Color[n];

        for (int i = 0; i < n; i++)
        {
            var p = buf.Positions[i];
            var nm = buf.Normals[i];
            var uv = buf.Uvs[i];
            var c = buf.Colors[i];
            verts[i] = new Vector3((float)p.x, (float)p.y, (float)p.z);
            norms[i] = new Vector3((float)nm.x, (float)nm.y, (float)nm.z);
            uvs[i] = new Vector2((float)uv.x, (float)uv.y);
            cols[i] = new Color(c.x, c.y, c.z, c.w);
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        arrays[(int)Mesh.ArrayType.Index] = buf.Indices.ToArray();

        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
