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

    /// <summary>For shapes drawn above the floor: how high it lies. They follow it, cut finer where it is not level.</summary>
    public Func<Vector2d, double>? Ground;

    public int TriangleCount => verts.Count / 3;

    /// <summary>The triangles collected so far, in Godot space.</summary>
    public IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Triangles()
    {
        for (int i = 0; i + 2 < verts.Count; i += 3) yield return (verts[i], verts[i + 1], verts[i + 2]);
    }

    public static Vector3 ToGodot(Vector3d p) => new((float)p.x, (float)p.z, (float)-p.y);
    public static Vector3 ToGodot(Vector2d p, double h = 0) => new((float)p.x, (float)h, (float)-p.y);
    public static Vector2d ToGame(Vector3 p) => new(p.X, -p.Z);

    /// <summary>One facet. It is wound so that its front looks the same way as <paramref name="outward"/>.</summary>
    public void Tri(Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Color ca, Color cb, Color cc)
    {
        if (Ground != null)
        {
            Lay(a, b, c, outward, ca, cb, cc, 0);
            return;
        }
        Facet(a, b, c, outward, ca, cb, cc);
    }

    private void Lay(Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Color ca, Color cb, Color cc, int depth)
    {
        Vector3d On(Vector3d p) => new(p.x, p.y, p.z + Ground!(new Vector2d(p.x, p.y)));
        double ab = (a - b).LengthSquared, bc = (b - c).LengthSquared, ca2 = (c - a).LengthSquared, longest = Math.Max(ab, Math.Max(bc, ca2));
        if (depth < 12 && longest > 0.12 * 0.12)
        {
            Vector3d x = On(a), y = On(b), z = On(c), m = On((a + b + c) / 3), p = On((a + b) / 2), q = On((b + c) / 2), r = On((c + a) / 2);
            double off = Math.Max(Math.Abs(m.z - (x.z + y.z + z.z) / 3), Math.Max(Math.Abs(p.z - (x.z + y.z) / 2), Math.Max(Math.Abs(q.z - (y.z + z.z) / 2), Math.Abs(r.z - (z.z + x.z) / 2))));
            if (off > 0.01)
            {
                // halve the longest side, which its neighbour does as well
                if (longest == ab) { var h = (a + b) / 2; var ch = ca.Lerp(cb, 0.5f); Lay(a, h, c, outward, ca, ch, cc, depth + 1); Lay(h, b, c, outward, ch, cb, cc, depth + 1); }
                else if (longest == bc) { var h = (b + c) / 2; var ch = cb.Lerp(cc, 0.5f); Lay(a, b, h, outward, ca, cb, ch, depth + 1); Lay(a, h, c, outward, ca, ch, cc, depth + 1); }
                else { var h = (c + a) / 2; var ch = cc.Lerp(ca, 0.5f); Lay(a, b, h, outward, ca, cb, ch, depth + 1); Lay(h, b, c, outward, ch, cb, cc, depth + 1); }
                return;
            }
        }
        Facet(On(a), On(b), On(c), outward, ca, cb, cc);
    }

    private void Facet(Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Color ca, Color cb, Color cc)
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

    public void Clear()
    {
        verts.Clear();
        normals.Clear();
        colours.Clear();
        middles.Clear();
    }

    private static readonly global::Godot.Collections.Array<global::Godot.Collections.Array> noShapes = [];
    private static readonly global::Godot.Collections.Dictionary noDistances = [];

    /// <summary>Hands a list of triangles to the engine. The engine gets only the addresses of its lists, so all three, the two empty
    /// ones included, have to stay alive until it is back: a clean-up of memory in between emptied them, and the mesh was missing or
    /// the game crashed.</summary>
    public static void Put(ArrayMesh mesh, global::Godot.Collections.Array arrays, Mesh.ArrayFormat format = 0)
    {
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, noShapes, noDistances, format);
        System.GC.KeepAlive(arrays);
        System.GC.KeepAlive(mesh);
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
        Put(mesh, arrays);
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
