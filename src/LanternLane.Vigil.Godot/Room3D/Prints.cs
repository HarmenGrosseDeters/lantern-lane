using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Sheets with a drawing: all of them share one picture ("papers", four by four pages on black) and are one mesh.</summary>
public sealed class Prints
{
    private const int Cells = 4;
    private readonly List<Vector3> verts = new();
    private readonly List<Vector3> normals = new();
    private readonly List<Color> colours = new();
    private readonly List<Vector2> places = new();

    /// <summary>Is the picture there? Otherwise the sheets are plain paper with lines.</summary>
    public static bool There => Surfaces.Painted("papers");

    /// <summary>How wide a page is against its height.</summary>
    public const double Wide = 0.75;

    /// <param name="page">Which of the sixteen pages.</param>
    /// <param name="a">Upper left corner, then upper right, lower right, lower left.</param>
    public void Sheet(int page, Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d outward, Color tone)
    {
        // the page itself stands in the middle of its cell with black around it
        double u = page % Cells, v = page / Cells;
        Vector2 At(double x, double y) => new((float)((u + 0.155 + 0.69 * x) / Cells), (float)((v + 0.045 + 0.91 * y) / Cells));
        Half(a, b, c, At(0, 0), At(1, 0), At(1, 1));
        Half(a, c, d, At(0, 0), At(1, 1), At(0, 1));

        void Half(Vector3d p, Vector3d q, Vector3d r, Vector2 tp, Vector2 tq, Vector2 tr)
        {
            var n = (q - p).Cross(r - p).Normalized;
            if (n.Dot(outward) < 0) { (q, r) = (r, q); (tq, tr) = (tr, tq); n = -n; }
            // Godot's fronts are clockwise
            foreach (var (at, t) in new[] { (p, tp), (r, tr), (q, tq) })
            {
                verts.Add(MeshBin.ToGodot(at));
                normals.Add(MeshBin.ToGodot(n));
                colours.Add(tone);
                places.Add(t);
            }
        }
    }

    private static ImageTexture? picture;
    private static ImageTexture Small()
    {
        var image = GD.Load<Texture2D>("res://Textures/papers.png").GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>The finished mesh; nothing if there are no sheets.</summary>
    public MeshInstance3D? Mesh()
    {
        if (verts.Count == 0) return null;
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)global::Godot.Mesh.ArrayType.Max);
        arrays[(int)global::Godot.Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)global::Godot.Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)global::Godot.Mesh.ArrayType.Color] = colours.ToArray();
        arrays[(int)global::Godot.Mesh.ArrayType.TexUV] = places.ToArray();
        var mesh = new ArrayMesh();
        MeshBin.Put(mesh, arrays);
        var m = Stage.Shade("print");
        // with its smaller copies, or the drawings glitter from afar
        picture ??= Small();
        m.SetShaderParameter("paint", picture);
        return new MeshInstance3D { Mesh = mesh, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }
}
