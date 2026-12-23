using Godot;
using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Godot.Study;

public enum StudyLayer { Lit, Plain, Add }

/// <summary>Triangles of one drawn object, in draw order, split wherever the material changes.</summary>
public sealed partial class StudyObject : Node2D
{
    private sealed class Batch
    {
        public StudyLayer Layer;
        public readonly List<Vector2> Verts = new();
        public readonly List<Vector2> Uvs = new();
        public readonly List<Color> Cols = new();
    }

    private readonly List<Batch> batches = new();
    private readonly Material[] materials;
    public float Lift { get; init; } = 22f;

    public StudyObject(Material[] materials) => this.materials = materials;
    public StudyObject() => materials = Array.Empty<Material>();

    public Vector2 Px(Vector2d p, double h) => VigilPolygonRenderer.WorldToPx(p) - new Vector2(0, (float)h * Lift);

    public void Begin()
    {
        batches.Clear();
        foreach (var c in GetChildren()) { RemoveChild(c); c.QueueFree(); }
    }

    public void Tri(StudyLayer layer, Vector2 a, Vector2 b, Vector2 c, Vector2 uv, Color ca, Color cb, Color cc)
    {
        if (batches.Count == 0 || batches[^1].Layer != layer) batches.Add(new Batch { Layer = layer });
        var t = batches[^1];
        t.Verts.Add(a); t.Verts.Add(b); t.Verts.Add(c);
        for (int i = 0; i < 3; i++) t.Uvs.Add(uv);
        t.Cols.Add(ca); t.Cols.Add(cb); t.Cols.Add(cc);
    }

    public void End()
    {
        foreach (var b in batches)
        {
            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = b.Verts.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = b.Uvs.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = b.Cols.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            AddChild(new MeshInstance2D { Mesh = mesh, Material = materials[(int)b.Layer] });
        }
    }

    /// <summary>One facet in space (x east, y north, z up); its own normal decides how the lantern lights it.</summary>
    public void Facet(Vector3d a, Vector3d b, Vector3d c, Color col)
    {
        var n = (b - a).Cross(c - a);
        if (n.Length < 1e-12) return;
        n.Normalize();
        if (n.z < 0) n = -n;
        FacetN(a, b, c, n, col);
    }

    public void FacetN(Vector3d a, Vector3d b, Vector3d c, Vector3d n, Color col)
    {
        var uv = new Vector2((float)n.x, -(float)n.y);
        Tri(StudyLayer.Lit, Px(a.xy, a.z), Px(b.xy, b.z), Px(c.xy, c.z), uv,
            Height(col, a.z), Height(col, b.z), Height(col, c.z));
    }

    public static Color Height(Color c, double h) => new(c.R, c.G, c.B, (float)Math.Clamp(h / 4.0, 0, 1));

    /// <summary>Fills a polygon at height h with one layer; glass panes carry their centre.</summary>
    public void Fill(StudyLayer layer, GeneralPolygon2d gp, double h, Color col, Vector2? uv = null)
    {
        var mesh = StudyGeometry.Triangulate(gp);
        if (mesh == null) return;
        var c = layer == StudyLayer.Lit ? Height(col, h) : col;
        foreach (var t in mesh.Triangles)
            Tri(layer, Px(mesh.Positions[t.a], h), Px(mesh.Positions[t.b], h), Px(mesh.Positions[t.c], h),
                uv ?? Vector2.Zero, c, c, c);
    }

    public void Fan(StudyLayer layer, Vector2 centre, float rx, float ry, Color inner, Color outer, int n = 28)
    {
        for (int i = 0; i < n; i++)
        {
            float a = MathF.Tau * i / n, b = MathF.Tau * (i + 1) / n;
            Tri(layer, centre, centre + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry),
                centre + new Vector2(MathF.Cos(b) * rx, MathF.Sin(b) * ry), Vector2.Zero, inner, outer, outer);
        }
    }
}

/// <summary>What the study asks geometry3Sharp for: mitred insets, clipping, Voronoi cells, triangulation.</summary>
public static class StudyGeometry
{
    private static readonly Clipper2Options Miter = new() { JoinType = JoinType.Miter, MiterLimit = 4 };

    public static GeneralPolygon2d Poly(params Vector2d[] pts)
    {
        var p = new Polygon2d(pts);
        if (p.SignedArea < 0) p.Reverse();
        return new GeneralPolygon2d(p);
    }

    public static GeneralPolygon2d Rect(double x0, double y0, double x1, double y1) =>
        Poly(new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1));

    public static GeneralPolygon2d Disc(Vector2d c, double r, int n, double turn = 0)
    {
        var pts = new Vector2d[n];
        for (int i = 0; i < n; i++)
        {
            double a = Math.PI * 2 * i / n + turn;
            pts[i] = c + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
        }
        return Poly(pts);
    }

    public static List<GeneralPolygon2d> Offset(GeneralPolygon2d gp, double d) => Offset(new[] { gp }, d);
    public static List<GeneralPolygon2d> Offset(IEnumerable<GeneralPolygon2d> gps, double d) => Clipper2Polygons.Offset(gps, d, Miter).Polygons;
    public static List<GeneralPolygon2d> Clip(GeneralPolygon2d a, IEnumerable<GeneralPolygon2d> by) => Clipper2Polygons.Intersection(new[] { a }, by).Polygons;
    public static List<GeneralPolygon2d> Minus(IEnumerable<GeneralPolygon2d> a, IEnumerable<GeneralPolygon2d> b) => Clipper2Polygons.Difference(a, b).Polygons;

    public static List<GeneralPolygon2d> Cells(GeneralPolygon2d gp, IReadOnlyList<Vector2d> sites)
    {
        var f = PolygonFracture2d.Voronoi(gp, sites);
        return f.Ok ? f.Shards.Select(s => s.Polygon).ToList() : new List<GeneralPolygon2d> { gp };
    }

    public static PolygonMesh2d? Triangulate(GeneralPolygon2d gp, double minAngle = 0, double? maxArea = null)
    {
        if (gp.Outer.VertexCount < 3 || Math.Abs(gp.Area) < 1e-5) return null;
        return PolygonMeshBuilder.BuildQualityMesh(gp, minAngle, maxArea);
    }

    /// <summary>
    /// The ring between a polygon and its mitred inset, triangulated with both rings as constraints, plus the inset.
    /// geometry3Sharp has no straight skeleton, so a bevel wider than the shape simply has no inset (null).
    /// </summary>
    public static (PolygonMesh2d Ring, List<GeneralPolygon2d> Inner)? Bevel(GeneralPolygon2d gp, double width)
    {
        var inner = Offset(gp, -width);
        if (inner.Count == 0) return null;
        var ring = Minus(new[] { gp }, inner);
        if (ring.Count != 1) return null;
        var m = Triangulate(ring[0]);
        return m == null ? null : (m, inner);
    }

    public static Vector2d Centre(GeneralPolygon2d gp) => VigilLevelGeometry.ComputeCentroid(gp.Outer);
}
