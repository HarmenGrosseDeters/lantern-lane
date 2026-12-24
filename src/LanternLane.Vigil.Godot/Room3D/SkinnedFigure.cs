using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// A skeleton with the meshes it bends. Bones have no parents. Each rests at its head with its y axis along itself, so that it can be
/// stretched along its length and the hand ends up where the pose wants it. Points are given as (right, forward, up); Godot sees (right, up, -forward).
/// </summary>
public sealed partial class SkinnedFigure : Skeleton3D
{
    private static List<(ArrayMesh Mesh, Material Skin)>? shared;

    /// <summary>The drawing of the hunter, if it is there.</summary>
    public static (HunterPaint.View Front, HunterPaint.View Side, HunterPaint.View Back)? Painting =>
        HunterPaint.Views(HunterBody.Parts.Max(p => p.Mesh.CachedBounds.Max.z));

    private readonly (Vector3d Head, Vector3d Tail)[] rest;

    public SkinnedFigure() : this(HunterBody.Rest, shared ??= HunterBody.Parts.Select(p => (Facets(p, p.Name == "head" ? 0 : Soft), (Material)Skin(p))).ToList()) { }

    /// <summary>How far the hunter's facets are bent towards a smooth surface: all flat, the coat looks like crumpled paper.</summary>
    private const double Soft = 0.65;

    /// <summary>Another figure: its bones at rest and its meshes with what they wear.</summary>
    public SkinnedFigure((Vector3d Head, Vector3d Tail)[] rest, IReadOnlyList<(ArrayMesh Mesh, Material Skin)> parts)
    {
        this.rest = rest;
        for (int i = 0; i < rest.Length; i++)
        {
            AddBone($"bone{i}");
            SetBoneRest(i, RestOf(i));
        }
        foreach (var (mesh, skin) in parts)
            AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = skin,
                Skeleton = new NodePath(".."),
                CustomAabb = new Aabb(new Vector3(-100, -5, -100), new Vector3(200, 10, 200)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
    }

    private Transform3D RestOf(int bone)
    {
        var (head, tail) = rest[bone];
        var along = (MeshBin.ToGodot(tail) - MeshBin.ToGodot(head)).Normalized();
        return new Transform3D(new Basis(new Quaternion(Vector3.Up, along)), MeshBin.ToGodot(head));
    }

    /// <summary>
    /// Put bone <paramref name="bone"/> from head to tail, after turning the resting body to <paramref name="heading"/> (game angle).
    /// The bone turns the shortest way from there. With <paramref name="stretch"/> it also becomes as long as head to tail.
    /// </summary>
    public void Place(int bone, Vector3d head, Vector3d tail, double heading, bool stretch = false)
    {
        var (h0, t0) = rest[bone];
        var turned = new Basis(Vector3.Up, (float)(heading - Math.PI / 2));
        var from = (turned * MeshBin.ToGodot(t0 - h0)).Normalized();
        var to = (MeshBin.ToGodot(tail) - MeshBin.ToGodot(head)).Normalized();
        var turn = new Basis(new Quaternion(from, to)) * turned * RestOf(bone).Basis;
        SetBonePosePosition(bone, MeshBin.ToGodot(head));
        SetBonePoseRotation(bone, turn.GetRotationQuaternion());
        SetBonePoseScale(bone, new Vector3(1, stretch ? (float)((tail - head).Length / (t0 - h0).Length) : 1, 1));
    }

    /// <summary>
    /// A closed hand, turned about its own bone so that what it holds (which runs forward in the resting figure) lies
    /// along <paramref name="grip"/>, as nearly as the bone's direction allows.
    /// </summary>
    public void PlaceHand(int bone, Vector3d head, Vector3d tail, double heading, Vector3d grip)
    {
        var (h0, t0) = rest[bone];
        var turned = new Basis(Vector3.Up, (float)(heading - Math.PI / 2));
        var from = (turned * MeshBin.ToGodot(t0 - h0)).Normalized();
        var to = (MeshBin.ToGodot(tail) - MeshBin.ToGodot(head)).Normalized();
        var aim = new Basis(new Quaternion(from, to));
        var held = (aim * (turned * MeshBin.ToGodot(Vector3d.AxisY))).Slide(to);
        var wanted = MeshBin.ToGodot(grip).Slide(to);
        if (held.LengthSquared() > 1e-4f && wanted.LengthSquared() > 1e-4f) aim = new Basis(to, held.SignedAngleTo(wanted, to)) * aim;
        SetBonePosePosition(bone, MeshBin.ToGodot(head));
        SetBonePoseRotation(bone, (aim * turned * RestOf(bone).Basis).GetRotationQuaternion());
        SetBonePoseScale(bone, Vector3.One);
    }

    // flat facets; soft, from 0 to 1, turns their normals towards the smooth surface under them
    public static ArrayMesh Facets(HunterBody.Part part) => Facets(part, 0.0);

    private static ArrayMesh Facets(HunterBody.Part part, double soft)
    {
        var smooth = new Dictionary<int, Vector3d>();
        if (soft > 0)
            foreach (int t in part.Mesh.TriangleIndices())
            {
                var tri = part.Mesh.GetTriangle(t);
                var area = part.Mesh.GetTriNormal(t) * part.Mesh.GetTriArea(t);
                foreach (int v in new[] { tri.a, tri.b, tri.c }) smooth[v] = smooth.GetValueOrDefault(v) + area;
            }
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var colours = new List<Color>();
        var rest = new List<float>();
        var restNormal = new List<float>();
        var bones = new List<int>();
        var weights = new List<float>();
        foreach (int t in part.Mesh.TriangleIndices())
        {
            var tri = part.Mesh.GetTriangle(t);
            var n = part.Mesh.GetTriNormal(t);
            // every facet its own shade, as on the sheet
            double h = Math.Sin(t * 12.9898 + part.Mesh.TriangleCount * 78.233) * 43758.5453;
            float k = (float)(1 + 0.10 * (1 - soft) * (2 * (h - Math.Floor(h)) - 1));
            var c = new Color(part.Colour.r * k, part.Colour.g * k, part.Colour.b * k);
            // Godot's front faces are clockwise
            foreach (int v in new[] { tri.a, tri.c, tri.b })
            {
                var p = part.Mesh.GetVertex(v);
                verts.Add(MeshBin.ToGodot(p));
                normals.Add(MeshBin.ToGodot(soft > 0 ? (n * (1 - soft) + smooth[v].Normalized * soft).Normalized : n));
                colours.Add(c);
                rest.Add((float)p.x); rest.Add((float)p.y); rest.Add((float)p.z);
                restNormal.Add((float)n.x); restNormal.Add((float)n.y); restNormal.Add((float)n.z);
                for (int i = 0; i < Skinning.PerPoint; i++)
                {
                    bones.Add(part.Bone[v * Skinning.PerPoint + i]);
                    weights.Add(part.Weight[v * Skinning.PerPoint + i]);
                }
            }
        }
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)global::Godot.Mesh.ArrayType.Max);
        arrays[(int)global::Godot.Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)global::Godot.Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)global::Godot.Mesh.ArrayType.Color] = colours.ToArray();
        arrays[(int)global::Godot.Mesh.ArrayType.Custom0] = rest.ToArray();
        arrays[(int)global::Godot.Mesh.ArrayType.Custom1] = restNormal.ToArray();
        arrays[(int)global::Godot.Mesh.ArrayType.Bones] = bones.ToArray();
        arrays[(int)global::Godot.Mesh.ArrayType.Weights] = weights.ToArray();
        var mesh = new ArrayMesh();
        var format = (global::Godot.Mesh.ArrayFormat)(((long)global::Godot.Mesh.ArrayCustomFormat.RgbFloat << (int)global::Godot.Mesh.ArrayFormat.FormatCustom0Shift)
            | ((long)global::Godot.Mesh.ArrayCustomFormat.RgbFloat << (int)global::Godot.Mesh.ArrayFormat.FormatCustom1Shift));
        MeshBin.Put(mesh, arrays, format);
        return mesh;
    }

    private static ShaderMaterial Skin(HunterBody.Part part)
    {
        var m = Stage.Shade("hunter");
        // hair has no skin of its own, but the drawings paint it like the rest
        if (part.Name != "scarf" && Painting is var (front, flank, back))
        {
            m.SetShaderParameter("drawn", true);
            m.SetShaderParameter("front", front.Picture);
            m.SetShaderParameter("front_scale", front.Scale);
            m.SetShaderParameter("front_offset", front.Offset);
            m.SetShaderParameter("flank", flank.Picture);
            m.SetShaderParameter("flank_scale", flank.Scale);
            m.SetShaderParameter("flank_offset", flank.Offset);
            m.SetShaderParameter("back", back.Picture);
            m.SetShaderParameter("back_scale", back.Scale);
            m.SetShaderParameter("back_offset", back.Offset);
        }
        if (part.Picture == null) return m;
        var t = Surfaces.Pictures(part.Picture);
        bool face = part.Picture == "hunter-face";
        m.SetShaderParameter(face ? "face" : "paint", t.Paint);
        m.SetShaderParameter("relief", t.Relief);
        m.SetShaderParameter("mean", t.Mean);
        m.SetShaderParameter("metres", (float)Surfaces.Metres(part.Picture));
        m.SetShaderParameter("tint", part.Tint);
        // light and dark leather against one another: the eye finds cape and hat, the lower coat and the legs stand back
        m.SetShaderParameter("tone", part.Name switch
        {
            "cape" or "hat" => new Vector3(1.25f, 1.15f, 1.02f),
            "boot" => new Vector3(0.92f, 0.82f, 0.74f),
            "bags" => new Vector3(1.20f, 1.08f, 0.94f),
            "leg" => new Vector3(0.55f, 0.55f, 0.62f),
            "glove" => new Vector3(0.72f, 0.66f, 0.62f),
            _ => Vector3.One
        });
        m.SetShaderParameter("cut", part.Name switch { "coat" => 1, "cape" => 2, "boot" => 3, "glove" => 4, _ => 0 });
        m.SetShaderParameter("kind", face ? 2 : 1);
        return m;
    }
}
