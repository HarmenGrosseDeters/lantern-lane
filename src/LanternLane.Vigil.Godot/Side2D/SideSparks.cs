using Godot;

namespace LanternLane.Vigil.Godot.Side2D;

/// <summary>Everything that shines for a moment: sparks, rings, trails of weapons, dust. Drawn on top of each other, adding light.</summary>
public sealed partial class SideSparks : Node2D
{
    private struct Spark { public Vector2 At, Speed; public float Life, Age, Size, Fall; public Color Colour; public bool Line; }
    private struct Ring { public Vector2 At; public float Age, Life, To; public Color Colour; }
    private struct Trail { public Vector2 A, B; public float Age; public Color Colour; public int Owner; }

    private readonly List<Spark> sparks = new();
    private readonly List<Ring> rings = new();
    private readonly List<Trail> trails = new();
    private readonly List<(Vector2 At, float Size, Color Colour)> dots = new();
    private readonly Random dice = new(4);
    private Node2D plain = null!;   // fire covers what is behind it; added to the pale fog it would turn white
    private const float TrailLife = 0.13f;

    public override void _Ready()
    {
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };
        ZIndex = 10;
        AddChild(plain = new Node2D { Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded } });
        plain.Draw += DrawPlain;
    }

    private void DrawPlain()
    {
        foreach (var s in sparks)
        {
            if (s.Line) continue;
            float k = 1 - s.Age / s.Life;
            plain.DrawCircle(s.At, s.Size * (1.6f - 0.6f * k), s.Colour with { A = s.Colour.A * k * 0.75f });
        }
        foreach (var (at, size, colour) in dots) plain.DrawCircle(at, size, colour);
    }

    private float Any(float a, float b) => a + (float)dice.NextDouble() * (b - a);

    public void Burst(Vector2 at, Vector2 way, int count, float speed, Color colour, float spread = 0.7f, float fall = 900, bool line = true, float life = 0.38f, float size = 2.4f)
    {
        float a = way == Vector2.Zero ? 0 : way.Angle(), wide = way == Vector2.Zero ? Mathf.Pi : spread;
        for (int i = 0; i < count; i++)
            sparks.Add(new Spark
            {
                At = at + new Vector2(Any(-8, 8), Any(-8, 8)), Speed = Vector2.FromAngle(a + Any(-wide, wide)) * speed * Any(0.25f, 1), Life = life * Any(0.6f, 1.3f),
                Size = size * Any(0.6f, 1.3f), Fall = fall, Colour = colour, Line = line
            });
    }

    public void Wave(Vector2 at, float to, Color colour, float life = 0.28f) => rings.Add(new Ring { At = at, To = to, Colour = colour, Life = life });

    /// <summary>One line of a weapon that moves. Lines of the same owner become one surface.</summary>
    public void Blade(int owner, Vector2 a, Vector2 b, Color colour) => trails.Add(new Trail { Owner = owner, A = a, B = b, Colour = colour });

    /// <summary>Points for this picture only.</summary>
    public void Dot(Vector2 at, float size, Color colour) => dots.Add((at, size, colour));
    public void NoDots() => dots.Clear();

    /// <summary>What is hot or bright enough to light other things now. Dust and splinters are not.</summary>
    public IEnumerable<(Vector2 At, float Size, Color Colour)> Shining()
    {
        foreach (var s in sparks)
            if (Mathf.Max(s.Colour.R, s.Colour.B) > 0.95f && s.Colour.A > 0.7f) yield return (s.At, s.Size, s.Colour with { A = s.Colour.A * (1 - s.Age / s.Life) });
        foreach (var d in dots) yield return d;
    }

    public void Clear() { sparks.Clear(); rings.Clear(); trails.Clear(); }

    public void Pass(float dt)
    {
        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var s = sparks[i];
            s.Age += dt;
            if (s.Age >= s.Life) { sparks[i] = sparks[^1]; sparks.RemoveAt(sparks.Count - 1); continue; }
            s.Speed.Y += s.Fall * dt;
            s.Speed *= Mathf.Exp(-2.2f * dt);
            s.At += s.Speed * dt;
            if (s.At.Y > SideStage.Ground + 4 && s.Speed.Y > 0) s.Speed.Y *= -0.35f;
            sparks[i] = s;
        }
        for (int i = rings.Count - 1; i >= 0; i--)
        {
            var r = rings[i];
            if ((r.Age += dt) >= r.Life) rings.RemoveAt(i);
            else rings[i] = r;
        }
        for (int i = trails.Count - 1; i >= 0; i--)
        {
            var t = trails[i];
            if ((t.Age += dt) >= TrailLife) trails.RemoveAt(i);
            else trails[i] = t;
        }
        QueueRedraw();
        plain.QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 1; i < trails.Count; i++)
        {
            var q = trails[i];
            int j = i - 1;
            while (j >= 0 && trails[j].Owner != q.Owner) j--;
            if (j < 0) continue;
            var p = trails[j];
            if (q.Age + 0.05f < p.Age) continue;    // another blow
            float a = 1 - p.Age / TrailLife, b = 1 - q.Age / TrailLife;
            Color At(Color c, float k) => c with { A = c.A * k * k };
            // near the hand it is nearly nothing, at the tip it is bright
            var inner = p.A.Lerp(p.B, 0.45f);
            var innerQ = q.A.Lerp(q.B, 0.45f);
            // a triangle each, because a weapon that turns quickly makes surfaces that cross themselves
            DrawPrimitive([inner, p.B, q.B], [At(p.Colour, 0), At(p.Colour, a), At(q.Colour, b)], []);
            DrawPrimitive([inner, q.B, innerQ], [At(p.Colour, 0), At(q.Colour, b), At(q.Colour, 0)], []);
        }
        foreach (var s in sparks)
        {
            float k = 1 - s.Age / s.Life;
            var c = s.Colour with { A = s.Colour.A * k };
            if (s.Line) DrawLine(s.At, s.At - s.Speed * 0.022f, c, s.Size * (0.4f + 0.6f * k), true);
        }
        foreach (var r in rings)
        {
            float k = r.Age / r.Life;
            DrawArc(r.At, r.To * Mathf.Sqrt(k), 0, Mathf.Tau, 40, r.Colour with { A = r.Colour.A * (1 - k) }, 1 + 9 * (1 - k), true);
        }
    }
}
