using g3;
using Godot;
using LanternLane.Vigil.Core.Bend;

namespace LanternLane.Vigil.Godot.Side2D.Bend;

/// <summary>Shows a cloth: the painting on its triangles, darker where it folds, and a thin line where a blade went through.</summary>
public sealed partial class ClothView(Cloth cloth, Texture2D sheet, Vector2 zero) : Node2D
{
    private static readonly Color Ink = new(0.05f, 0.06f, 0.05f), Lining = new(0.40f, 0.44f, 0.30f);
    private int[] corners = [];
    private Vector2[] places = [], onSheet = [];
    private Color[] tones = [];
    private float[] painted = [], share = [];
    private int seen = -1;

    public Cloth Cloth { get; } = cloth;
    public bool Bare { get; set; }

    /// <summary>The same painting on another cloth.</summary>
    public ClothView Of(Cloth piece) => new(piece, sheet, zero);

    private static Vector2 V(Vector2d p) => new((float)p.x, (float)p.y);

    public override void _Draw()
    {
        var t = Cloth.Triangles;
        if (t.Count == 0) return;
        int n = Cloth.At.Count;
        if (seen != Cloth.Changes)
        {
            seen = Cloth.Changes;
            corners = t.SelectMany(k => new[] { k.a, k.b, k.c }).ToArray();
            onSheet = Cloth.Paint.Select(p => (V(p) + zero) / sheet.GetSize()).ToArray();
            painted = t.Select(k => Doubled(onSheet[k.a] * sheet.GetSize(), onSheet[k.b] * sheet.GetSize(), onSheet[k.c] * sheet.GetSize())).ToArray();
            (places, tones, share) = (new Vector2[n], new Color[n], new float[n]);
        }
        for (int i = 0; i < n; i++) (places[i], share[i], tones[i]) = (V(Cloth.At[i]), 0, new Color(0, 0, 0, 0));
        for (int k = 0; k < painted.Length; k++)
        {
            var c = t[k];
            float now = Doubled(places[c.a], places[c.b], places[c.c]);
            for (int j = 0; j < 3; j++) { tones[c[j]].A += now; share[c[j]] += painted[k]; }
        }
        for (int i = 0; i < n; i++)
        {
            float flat = share[i] > 0 ? Mathf.Clamp(tones[i].A / share[i], 0, 1.1f) : 1, k = 0.55f + 0.45f * flat;
            tones[i] = new Color(k, k, k);
        }
        RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), corners, places, tones, onSheet, texture: sheet.GetRid());
        foreach (var e in Cloth.CutEdges)
        {
            var (a, b) = (places[e.a], places[e.b]);
            DrawLine(a, b, Ink, 3.2f, true);
            DrawLine(a, b, Lining, 0.9f, true);
        }
        if (!Bare) return;
        foreach (var k in t) DrawPolyline([places[k.a], places[k.b], places[k.c], places[k.a]], new Color(0.4f, 0.95f, 1, 0.55f), 0.8f, true);
    }

    private static float Doubled(Vector2 a, Vector2 b, Vector2 c) => Mathf.Abs((b - a).Cross(c - a));
}
