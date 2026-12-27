using Godot;

namespace LanternLane.Vigil.Godot.Side2D;

/// <summary>One painted figure in pieces, as tools/vigil/puppets/cut_puppets.py cut it.</summary>
public sealed class PuppetArt
{
    public readonly record struct Piece(Rect2 Rect, Vector2 Pivot, Vector2 End, Vector2 At)
    {
        public float Length => End.Length();
        public float Angle => End.Angle();
    }

    public Texture2D Sheet { get; }
    private readonly Dictionary<string, Piece> pieces = new();
    public Piece this[string name] => pieces[name];

    public PuppetArt(string name)
    {
        Sheet = Smooth($"res://Side2D/Art/{name}.png");
        var list = ResourceLoader.Load<Json>($"res://Side2D/Art/{name}.json").Data.AsGodotDictionary();
        foreach (var (key, value) in list)
        {
            var d = value.AsGodotDictionary();
            var r = d["rect"].AsFloat32Array();
            pieces[key.AsString()] = new Piece(new Rect2(r[0], r[1], r[2], r[3]), Point(d["pivot"]), Point(d["end"]), Point(d["at"]));
        }
        static Vector2 Point(Variant v) { var a = v.AsFloat32Array(); return new Vector2(a[0], a[1]); }
    }

    /// <summary>The paintings are larger than they are shown, so they need smaller copies of themselves, or they flicker.</summary>
    public static Texture2D Smooth(string path)
    {
        var image = GD.Load<Texture2D>(path).GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.FixAlphaEdges();
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}

/// <summary>
/// Draws the pieces of a figure that looks to the right. Lengths are pixels of the painting, y runs down, and (0, 0) is the ground
/// between the feet. The node around it scales, turns and mirrors.
/// </summary>
public abstract partial class Puppet : Node2D
{
    protected PuppetArt Art = null!;
    /// <summary>Pixels of the painting for one metre.</summary>
    public abstract float PerMetre { get; }

    protected void Piece(string name, Vector2 at, float turn = 0, float size = 1, Color? tint = null, float squeeze = 1)
    {
        var p = Art[name];
        DrawSetTransform(at, turn, new Vector2(size, size * squeeze));
        DrawTextureRectRegion(Art.Sheet, new Rect2(-p.Pivot, p.Rect.Size), p.Rect, tint ?? Colors.White);
        DrawSetTransform(Vector2.Zero);
    }

    protected static Vector2 Turned(Vector2 v, float a) => v.Rotated(a);

    /// <summary>Two bones from a to b. Returns the turn of both pieces and the place of the joint between them.</summary>
    protected (float First, float Second, Vector2 Joint) Reach(string first, string second, Vector2 a, Vector2 b, int bend)
    {
        var (p, q) = (Art[first], Art[second]);
        float l1 = p.Length, l2 = q.Length;
        var d = b - a;
        float far = Mathf.Clamp(d.Length(), Mathf.Abs(l1 - l2) + 1, l1 + l2 - 0.5f);
        float corner = Mathf.Acos(Mathf.Clamp((l1 * l1 + far * far - l2 * l2) / (2 * l1 * far), -1, 1));
        float up = d.Angle() + bend * corner;
        var joint = a + Vector2.FromAngle(up) * l1;
        var end = a + d.Normalized() * far;
        return (up - p.Angle, (end - joint).Angle() - q.Angle, joint);
    }

    protected void Limb(string first, string second, Vector2 a, Vector2 b, int bend, Color? tint = null)
    {
        var (t1, t2, joint) = Reach(first, second, a, b, bend);
        Piece(first, a, t1, tint: tint);
        Piece(second, joint, t2, tint: tint);
    }

    /// <summary>Goes towards a value, the same at every picture rate.</summary>
    protected static float Ease(float now, float goal, float speed, float dt) => Mathf.Lerp(now, goal, 1 - Mathf.Exp(-speed * dt));
    protected static Vector2 Ease(Vector2 now, Vector2 goal, float speed, float dt) => now.Lerp(goal, 1 - Mathf.Exp(-speed * dt));
}
