using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Collects flat facets and turns them into one Godot mesh. Points are in game space: x east, y north, z up.
/// Godot space is (x, z, -y).
/// </summary>
public sealed class MeshBin
{
    private readonly List<Vector3> verts = new();
    private readonly List<Vector3> normals = new();
    private readonly List<Color> colours = new();
    private readonly List<Vector2> middles = new();

    /// <summary>The middle of the stone whose facets come next, for a shader that moves whole stones. Give it to all of a mesh or to none.</summary>
    public Vector2d? Middle;

    public int TriangleCount => verts.Count / 3;

    public static Vector3 ToGodot(Vector3d p) => new((float)p.x, (float)p.z, (float)-p.y);
    public static Vector3 ToGodot(Vector2d p, double h = 0) => new((float)p.x, (float)h, (float)-p.y);
    public static Vector2d ToGame(Vector3 p) => new(p.X, -p.Z);

    /// <summary>One facet. It is wound so that its front looks the same way as <paramref name="outward"/>.</summary>
    public void Tri(Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Color ca, Color cb, Color cc)
    {
        var n = (b - a).Cross(c - a);
        if (n.Length < 1e-12) return;
        n.Normalize();
        if (n.Dot(outward) < 0)
        {
            (b, c) = (c, b);
            (cb, cc) = (cc, cb);
            n = -n;
        }
        var gn = ToGodot(n);
        // Godot's front faces are clockwise
        verts.Add(ToGodot(a)); verts.Add(ToGodot(c)); verts.Add(ToGodot(b));
        normals.Add(gn); normals.Add(gn); normals.Add(gn);
        colours.Add(ca); colours.Add(cc); colours.Add(cb);
        if (Middle is { } m) for (int i = 0; i < 3; i++) middles.Add(new Vector2((float)m.x, (float)-m.y));
    }

    public void Tri(Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Color col) => Tri(a, b, c, outward, col, col, col);

    /// <summary>One smooth-shaded triangle with per-vertex normals and per-vertex colors, wound to match average vertex normal.</summary>
    public void TriSmooth(Vector3d a, Vector3d b, Vector3d c, Vector3d na, Vector3d nb, Vector3d nc, Color ca, Color cb, Color cc)
    {
        var n = (b - a).Cross(c - a);
        if (n.Length < 1e-12) return;
        var avg = na + nb + nc;
        if (avg.LengthSquared > 1e-12 && n.Dot(avg) < 0)
        {
            (b, c) = (c, b);
            (nb, nc) = (nc, nb);
            (cb, cc) = (cc, cb);
        }
        verts.Add(ToGodot(a)); verts.Add(ToGodot(c)); verts.Add(ToGodot(b));
        normals.Add(ToGodot(na.Normalized)); normals.Add(ToGodot(nc.Normalized)); normals.Add(ToGodot(nb.Normalized));
        colours.Add(ca); colours.Add(cc); colours.Add(cb);
        if (Middle is { } m) for (int i = 0; i < 3; i++) middles.Add(new Vector2((float)m.x, (float)-m.y));
    }

    public void Clear()
    {
        verts.Clear();
        normals.Clear();
        colours.Clear();
        middles.Clear();
    }

    public void Commit(ArrayMesh mesh)
    {
        mesh.ClearSurfaces();
        if (verts.Count == 0) return;
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colours.ToArray();
        if (middles.Count == verts.Count) arrays[(int)Mesh.ArrayType.TexUV] = middles.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    }

    public MeshInstance3D Node(Material material, bool castsShadow = false)
    {
        var mesh = new ArrayMesh();
        Commit(mesh);
        return new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = castsShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        };
    }
}
