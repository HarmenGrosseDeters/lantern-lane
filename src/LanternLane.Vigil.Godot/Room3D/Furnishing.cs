using Godot;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Furniture made from outside models (res://Furnishings/*.furn, credits in Furnishings/CREDITS.md, made by tools/vigil/furnishings).
/// Each piece stands on the origin (the chandelier hangs from it), its front towards the camera, sizes in metres. Its parts wear the
/// painted skins of <see cref="Surfaces"/>, tinted with the colours of the source model.
/// </summary>
public static class Furnishing
{
    /// <summary>How far the source's colour gives way to the colour of the skin, so that pieces from many hands belong to one house.</summary>
    private const float ToSkin = 0.25f;

    private static readonly Dictionary<string, (ArrayMesh Mesh, Material Skin)[]> made = new();

    public static Node3D Make(string name, bool castsShadow = false)
    {
        var parts = Parts(name);
        var root = new Node3D { Name = name };
        foreach (var (mesh, skin) in parts)
            root.AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = skin,
                CastShadow = castsShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
            });
        return root;
    }

    /// <summary>
    /// Many pieces as one mesh for each skin, so that a room pays one draw call for a material however many pieces wear it.
    /// </summary>
    public sealed class Batch
    {
        private readonly Dictionary<(Material, bool), (List<Vector3> Verts, List<Vector3> Normals, List<Color> Colours)> joined = new();

        /// <summary>Puts a piece down: <paramref name="at"/> in Godot space. A shadow only for large pieces at a wall.</summary>
        public void Add(string name, Transform3D at, bool castsShadow = false)
        {
            // a squeezed piece turns its normals the other way than its points; SurfaceTool.AppendFrom would not
            var turn = at.Basis.Inverse().Transposed();
            foreach (var (mesh, skin) in Parts(name))
            {
                if (!joined.TryGetValue((skin, castsShadow), out var to)) joined[(skin, castsShadow)] = to = (new(), new(), new());
                var arrays = mesh.SurfaceGetArrays(0);
                foreach (var v in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array()) to.Verts.Add(at * v);
                foreach (var n in arrays[(int)Mesh.ArrayType.Normal].AsVector3Array()) to.Normals.Add((turn * n).Normalized());
                to.Colours.AddRange(arrays[(int)Mesh.ArrayType.Color].AsColorArray());
            }
        }

        /// <summary>Hands the joined meshes to <paramref name="parent"/> and says how many triangles they have.</summary>
        public int Commit(Node3D parent)
        {
            int triangles = 0;
            foreach (var ((skin, shadow), (verts, normals, colours)) in joined)
            {
                var arrays = new global::Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
                arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
                arrays[(int)Mesh.ArrayType.Color] = colours.ToArray();
                var mesh = new ArrayMesh();
                MeshBin.Put(mesh, arrays);
                parent.AddChild(new MeshInstance3D
                {
                    Mesh = mesh,
                    MaterialOverride = skin,
                    CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
                });
                triangles += verts.Count / 3;
            }
            joined.Clear();
            return triangles;
        }
    }

    private static (ArrayMesh Mesh, Material Skin)[] Parts(string name) => made.TryGetValue(name, out var parts) ? parts : made[name] = Load($"res://Furnishings/{name}.furn");

    private static (ArrayMesh, Material)[] Load(string path)
    {
        var data = global::Godot.FileAccess.GetFileAsBytes(path);
        using var reader = new BinaryReader(new MemoryStream(data));
        if (data.Length < 9 || new string(reader.ReadChars(5)) != "FURN1") throw new InvalidDataException($"{path} is missing or not a furniture file");
        var parts = new (ArrayMesh, Material)[reader.ReadInt32()];
        for (int i = 0; i < parts.Length; i++)
        {
            string skin = reader.ReadString();
            if (path.EndsWith("armchair.furn") && skin == "plaster") skin = "chair-leather";
            var mean = Surfaces.Pictures(skin).Mean;
            int count = reader.ReadInt32() * 3;
            var verts = new Vector3[count];
            var normals = new Vector3[count];
            var colours = new Color[count];
            for (int c = 0; c < count; c += 3)
                // the file winds its triangles counter-clockwise, Godot's fronts are clockwise
                foreach (int k in (int[])[c, c + 2, c + 1])
                {
                    verts[k] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    normals[k] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    colours[k] = Tint(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), mean);
                }
            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.Color] = colours;
            var mesh = new ArrayMesh();
            MeshBin.Put(mesh, arrays);
            parts[i] = (mesh, Surfaces.Of(skin));
        }
        return parts;
    }

    /// <summary>The mesh colour that makes the skin, whose average is <paramref name="mean"/>, come out near the source's colour (see stone.gdshaderinc).</summary>
    private static Color Tint(byte r, byte g, byte b, Vector3 mean)
    {
        static float Channel(byte source, float skin) =>
            Mathf.Pow(Mathf.Clamp(Mathf.Lerp(Mathf.Pow(source / 255f, 2.2f), skin, ToSkin) * 0.325f / Mathf.Max(skin, 0.01f), 0, 1), 1 / 2.2f);
        return new Color(Channel(r, mean.X), Channel(g, mean.Y), Channel(b, mean.Z));
    }
}
