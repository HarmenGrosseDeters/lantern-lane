using g3;
using Godot;
using LanternLane.Vigil.Core.Bend;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>
/// The guard as a figure with depth. Every part of his painting is filled out into a round body with the painting on both sides, the bodies are
/// set on the bones of the flat figure and drawn by a camera that looks from the side: one picture of his colours and one of the way each spot faces.
/// The second picture lets the lights of the room fall on him as on something round (figure.gdshader). Places here are pixels of the painting,
/// y runs down as in the flat figure and z comes towards the viewer.
/// </summary>
public sealed partial class GuardSolid : Node2D
{
    /// <summary>What the camera sees, around the ground below the middle of the figure.</summary>
    private static readonly Rect2 Seen = new(-400, -540, 800, 600);
    private const float Fine = 1.6f;

    private const string Colours = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, alpha_to_coverage;
        uniform sampler2D sheet : source_color, filter_linear_mipmap;
        uniform vec3 tint : source_color = vec3(1.0);
        void fragment() {
            vec4 c = texture(sheet, UV);
            ALBEDO = c.rgb * tint;
            ALPHA = c.a;
            ALPHA_SCISSOR_THRESHOLD = 0.5;
            ALPHA_ANTIALIASING_EDGE = 0.4;
            ALPHA_TEXTURE_COORDINATE = UV * vec2(textureSize(sheet, 0));
        }
        """;

    // the picture is stored the way a screen wants colours, so the numbers go in bent the other way
    private const string Ways = """
        shader_type spatial;
        render_mode unshaded, cull_disabled;
        uniform sampler2D sheet : source_color, filter_linear_mipmap;
        varying vec3 way;
        void vertex() { way = NORMAL; }
        void fragment() {
            vec3 n = normalize(way) * 0.5 + 0.5;
            ALBEDO = mix(pow((n + 0.055) / 1.055, vec3(2.4)), n / 12.92, step(n, vec3(0.04045)));
            ALPHA = texture(sheet, UV).a;
            ALPHA_SCISSOR_THRESHOLD = 0.5;
        }
        """;

    /// <summary>One rigid piece of a part: its corners as painted, how far each stands out of the painting, and its triangles.</summary>
    private sealed class Piece
    {
        public required Vector2[] Flat;
        public required float[] Out;
        public required int[] Corners;
        public required int Front;
        public required Vector2[] Sheet;
        public required ArrayMesh Mesh;
        public required MeshInstance3D Colour, Way;
        public Vector3[] At = [], Normals = [];
    }

    private Texture2D sheet = null!;
    private Vector2 size;
    private SubViewport colour = null!, way = null!;

    public Texture2D Normals => way.GetTexture();
    /// <summary>Where the picture lies, in the lengths of the figure.</summary>
    public Rect2 Picture => Seen;

    private readonly List<Piece> pieces = new();

    public void Begin(Texture2D painting)
    {
        sheet = painting;
        size = painting.GetSize();
        colour = View();
        colour.OwnWorld3D = true;
        AddChild(colour);
        way = View();
        AddChild(way);
        way.World3D = colour.FindWorld3D();
        colour.AddChild(Eye(1));
        way.AddChild(Eye(2));
        AddChild(new Sprite2D
        {
            Texture = colour.GetTexture(), Centered = false, Position = Seen.Position, Scale = Vector2.One / Fine,
            TextureFilter = TextureFilterEnum.Linear
        });

        static SubViewport View() => new()
        {
            Size = (Vector2I)(Seen.Size * Fine), TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always
        };
        static Camera3D Eye(uint layer) => new()
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Size = Seen.Size.Y, CullMask = layer, Current = true,
            Position = new Vector3(Seen.GetCenter().X, -Seen.GetCenter().Y, 1000), Near = 1, Far = 2000
        };
    }

    /// <summary>Stops drawing while the flat figure is shown.</summary>
    public void Run(bool yes)
    {
        Visible = yes;
        colour.RenderTargetUpdateMode = way.RenderTargetUpdateMode = yes ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
    }

    private Piece Add(Vector2[] flat, float[] outward, int[] corners, int front, Vector2[] onSheet, Color tint)
    {
        var mesh = new ArrayMesh();
        MeshInstance3D Shown(string code, uint layer)
        {
            var m = new ShaderMaterial { Shader = new Shader { Code = code } };
            m.SetShaderParameter("sheet", sheet);
            if (code == Colours) m.SetShaderParameter("tint", tint);
            var i = new MeshInstance3D { Mesh = mesh, MaterialOverride = m, Layers = layer, CustomAabb = new Aabb(new Vector3(-600, -100, -200), new Vector3(1200, 800, 400)) };
            colour.AddChild(i);
            return i;
        }
        var piece = new Piece
        {
            Flat = flat, Out = outward, Corners = corners, Front = front, Sheet = onSheet, Mesh = mesh, Colour = Shown(Colours, 1), Way = Shown(Ways, 2),
            At = new Vector3[flat.Length], Normals = new Vector3[flat.Length]
        };
        pieces.Add(piece);
        return piece;
    }

    /// <summary>
    /// A painted outline filled out. It is as thick as it is round: flat at its edge, and after <paramref name="round"/> pixels inwards as deep as that.
    /// Of its triangles only those are kept whose middle the choice wants, so one painting can be cut into the pieces that turn at its joints.
    /// </summary>
    /// <returns>A number for Set.</returns>
    public int Part(Vector2d[] outline, Vector2 zero, float round, float thick, Color tint, Func<Vector2, bool>? keep = null)
    {
        var mesh = FlatMesh.Cover(outline, 26);
        var triangles = mesh.Triangles.Where(t => keep is null || keep(V((mesh.Points[t.a] + mesh.Points[t.b] + mesh.Points[t.c]) / 3))).ToArray();
        int n = mesh.Points.Length;
        var flat = new Vector2[2 * n];
        var outward = new float[2 * n];
        var onSheet = new Vector2[2 * n];
        for (int i = 0; i < n; i++)
        {
            var p = mesh.Points[i];
            double d = double.MaxValue;
            for (int e = 0; e < outline.Length; e++) d = Math.Min(d, new Segment2d(outline[e], outline[(e + 1) % outline.Length]).DistanceSquared(p));
            float inside = Math.Min((float)Math.Sqrt(d), round), deep = thick * Mathf.Sqrt(Math.Max(0, inside * (2 * round - inside)));
            (flat[i], outward[i], onSheet[i]) = (V(p), deep, (V(p) + zero) / size);
            (flat[n + i], outward[n + i], onSheet[n + i]) = (V(p), -deep, onSheet[i]);
        }
        var corners = triangles.SelectMany(t => new[] { t.a, t.b, t.c }).ToArray();
        Add(flat, outward, corners.Concat(corners.Select(c => c + n)).ToArray(), corners.Length, onSheet, tint);
        return pieces.Count - 1;

        static Vector2 V(Vector2d p) => new((float)p.x, (float)p.y);
    }

    /// <summary>Puts a piece in its place. The function gets a painted spot and how far it stands out.</summary>
    public void Set(int number, Func<Vector2, float, Vector3> place)
    {
        var p = pieces[number];
        for (int i = 0; i < p.At.Length; i++)
        {
            var q = place(p.Flat[i], p.Out[i]);
            p.At[i] = new Vector3(q.X, -q.Y, q.Z);
        }
        Shape(p);
    }

    /// <summary>A cloth, which is new in every picture. It has one side and hangs in a soft curve.</summary>
    public int Hanging(Cloth cloth, Vector2 zero, Color tint)
    {
        var flat = cloth.Paint.Select(p => new Vector2((float)p.x, (float)p.y)).ToArray();
        var corners = cloth.Triangles.SelectMany(t => new[] { t.a, t.b, t.c }).ToArray();
        Add(flat, new float[flat.Length], corners, corners.Length, flat.Select(p => (p + zero) / size).ToArray(), tint);
        return pieces.Count - 1;
    }

    public void Hang(int number, Cloth cloth, float z, float bow)
    {
        var p = pieces[number];
        for (int i = 0; i < p.At.Length; i++)
        {
            var q = cloth.At[i];
            float across = p.Flat[i].X / 28;
            // folds that run down
            float fold = 4 * Mathf.Sin(p.Flat[i].X * 0.34f) * Mathf.Clamp(p.Flat[i].Y / 50, 0, 1);
            p.At[i] = new Vector3((float)q.x, -(float)q.y, z - bow * across * across + fold);
        }
        Shape(p);
    }

    private static void Shape(Piece p)
    {
        Array.Clear(p.Normals);
        for (int k = 0; k < p.Corners.Length; k += 3)
        {
            int a = p.Corners[k], b = p.Corners[k + 1], c = p.Corners[k + 2];
            var n = (p.At[b] - p.At[a]).Cross(p.At[c] - p.At[a]);
            // the front faces the viewer and the back faces away, whichever way round its corners run
            if ((n.Z < 0) == (k < p.Front)) n = -n;
            p.Normals[a] += n;
            p.Normals[b] += n;
            p.Normals[c] += n;
        }
        for (int i = 0; i < p.Normals.Length; i++) p.Normals[i] = p.Normals[i].LengthSquared() > 1e-9f ? p.Normals[i].Normalized() : Vector3.Back;
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = p.At;
        arrays[(int)Mesh.ArrayType.Normal] = p.Normals;
        arrays[(int)Mesh.ArrayType.TexUV] = p.Sheet;
        arrays[(int)Mesh.ArrayType.Index] = p.Corners;
        p.Mesh.ClearSurfaces();
        p.Mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    }
}
