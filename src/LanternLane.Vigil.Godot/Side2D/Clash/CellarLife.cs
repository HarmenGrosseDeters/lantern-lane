using Godot;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>
/// Dust in the air of the duel's cellar (docs/vigil/cellar-life-trial.md). It is only seen where light falls on it, and it is pushed by whoever moves
/// and by every blow. It only looks; the rules know nothing of it.
/// </summary>
public sealed partial class CellarDust : Node2D
{
    private const int Count = 520;
    private const float Left = -60, Right = 1800, Top = 60, Bottom = SideStage.Ground + 4;

    private struct Mote { public Vector2 At, Push; public float Size, Phase, Turn; }

    private readonly Mote[] motes = new Mote[Count];
    private Texture2D dot = null!;
    private Vector2 lamp, fire, flash;
    private float lampMuch, fireMuch, flashMuch, time;

    public override void _Ready()
    {
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };
        ZIndex = 9;
        dot = new GradientTexture2D
        {
            Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
            Gradient = new Gradient { Offsets = [0, 0.35f, 1], Colors = [new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.55f), new Color(1, 1, 1, 0)] }
        };
        var dice = new Random(11);
        float Any(float a, float b) => a + (float)dice.NextDouble() * (b - a);
        for (int i = 0; i < Count; i++)
            motes[i] = new Mote { At = new Vector2(Any(Left, Right), Any(Top, Bottom)), Size = Any(1.2f, 2.8f), Phase = Any(0, Mathf.Tau), Turn = Any(0.3f, 1.1f) };
    }

    /// <summary>Wind from a blow or a body: everything near is carried along and away.</summary>
    public void Push(Vector2 at, Vector2 way, float much, float wide)
    {
        for (int i = 0; i < Count; i++)
        {
            var from = motes[i].At - at;
            float d = from.Length();
            if (d >= wide) continue;
            float k = 1 - d / wide;
            motes[i].Push += (way + from / Mathf.Max(d, 8)) * much * k * k;
        }
    }

    public void Pass(float dt, Vector2 lampAt, float lampPower, Vector2 fireAt, float burn, Vector2 flashAt, float flashPower)
    {
        time += dt;
        (lamp, lampMuch, fire, fireMuch, flash, flashMuch) = (lampAt, lampPower, fireAt, burn, flashAt, flashPower);
        for (int i = 0; i < Count; i++)
        {
            var m = motes[i];
            var drift = new Vector2(Mathf.Sin(time * m.Turn + m.Phase) * 7 + 4, Mathf.Cos(time * m.Turn * 0.7f + m.Phase * 2) * 5 + 2);
            // warm air rises near the furnace
            float warm = Mathf.Max(0, 1 - m.At.DistanceTo(fire) / 260);
            drift.Y -= 38 * warm;
            m.At += (drift + m.Push) * dt;
            m.Push *= Mathf.Exp(-2.6f * dt);
            if (m.At.X < Left) m.At.X = Right;
            if (m.At.X > Right) m.At.X = Left;
            if (m.At.Y < Top) m.At.Y = Bottom;
            if (m.At.Y > Bottom) m.At.Y = Top;
            motes[i] = m;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var m in motes)
        {
            float l = Near(lamp, 290) * lampMuch, f = Near(fire, 250) * fireMuch, s = Near(flash, 230) * flashMuch;
            // it turns in the air and catches the light now and then
            float turn = 0.6f + 0.4f * Mathf.Sin(time * (1.3f + m.Turn * 2) + m.Phase * 3);
            float a = Mathf.Min(0.85f, (1.1f * l + 0.7f * f + 0.85f * s) * turn);
            if (a < 0.025f) continue;
            var c = new Color(1.0f, 0.76f, 0.46f).Lerp(new Color(1.0f, 0.52f, 0.24f), f / (l + f + s + 0.001f));
            float r = m.Size * (1.15f + 0.5f * l);
            DrawTextureRect(dot, new Rect2(m.At - new Vector2(r, r), new Vector2(r, r) * 2), false, c with { A = a });

            float Near(Vector2 light, float wide)
            {
                float k = Mathf.Max(0, 1 - m.At.DistanceTo(light) / wide);
                return k * k * (3 - 2 * k);
            }
        }
    }
}

/// <summary>Iron chains from the vault, near the eye. They hang as real chains do: a blow that shakes the room sets them swinging.</summary>
public sealed partial class CellarChains : Node2D
{
    private const float Link = 25, Gravity = 1500, Step = 1 / 120f;

    private sealed class Chain
    {
        public required Vector2[] At, Before;
        public float Phase;
    }

    private readonly List<Chain> chains = new();
    private float time, owed;

    /// <summary>Still: they hang and do not move, as before.</summary>
    public bool Still { get; set; }

    public override void _Ready()
    {
        ZIndex = 20;
        foreach (var (x, links, phase) in new[] { (700f, 8, 0f), (1340f, 5, 2.1f), (1980f, 9, 4.0f) })
        {
            var at = Enumerable.Range(0, links + 1).Select(i => new Vector2(x, -40 + i * Link)).ToArray();
            chains.Add(new Chain { At = at, Before = (Vector2[])at.Clone(), Phase = phase });
        }
    }

    /// <summary>A shock through the vault, sideways: <paramref name="much"/> in pixels a second at the free end.</summary>
    public void Push(float much)
    {
        if (Still) return;
        for (int c = 0; c < chains.Count; c++)
        {
            var chain = chains[c];
            float way = much * (c % 2 == 0 ? 1 : -0.7f);
            for (int i = 1; i < chain.At.Length; i++) chain.Before[i].X -= way * Step * i / (chain.At.Length - 1);
        }
    }

    public void Pass(float dt)
    {
        owed = Mathf.Min(owed + dt, 0.1f);
        for (; owed >= Step; owed -= Step)
        {
            time += Step;
            foreach (var c in chains)
            {
                if (Still)
                {
                    for (int i = 1; i < c.At.Length; i++) c.At[i] = c.Before[i] = new Vector2(c.At[0].X, c.At[0].Y + i * Link);
                    continue;
                }
                var draught = new Vector2(26 * Mathf.Sin(time * 0.9f + c.Phase) + 14 * Mathf.Sin(time * 2.3f + c.Phase * 2), 0);
                for (int i = 1; i < c.At.Length; i++)
                {
                    var now = c.At[i];
                    c.At[i] += (now - c.Before[i]) * 0.996f + (new Vector2(0, Gravity) + draught) * Step * Step;
                    c.Before[i] = now;
                }
                for (int k = 0; k < 12; k++)
                    for (int i = 1; i < c.At.Length; i++)
                    {
                        var way = c.At[i] - c.At[i - 1];
                        var off = way - way.Normalized() * Link;
                        if (i == 1) c.At[i] -= off;
                        else { c.At[i - 1] += off / 2; c.At[i] -= off / 2; }
                    }
            }
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        var dark = new Color(0.055f, 0.045f, 0.07f);
        var edge = new Color(0.36f, 0.25f, 0.22f, 0.8f);
        var ring = new Vector2[13];
        foreach (var c in chains)
            for (int i = 1; i < c.At.Length; i++)
            {
                var middle = (c.At[i - 1] + c.At[i]) / 2;
                var along = (c.At[i] - c.At[i - 1]).Normalized();
                var side = along.Orthogonal();
                // every other link is turned, and shows its narrow side
                if (i % 2 == 0)
                {
                    DrawLine(middle - along * 16, middle + along * 16, dark, 7, true);
                    DrawLine(middle - along * 13 - side * 2, middle + along * 13 - side * 2, edge, 1.2f, true);
                    continue;
                }
                for (int k = 0; k < ring.Length; k++)
                {
                    float t = k / 12f * Mathf.Tau;
                    ring[k] = middle + along * Mathf.Sin(t) * 16 + side * Mathf.Cos(t) * 8;
                }
                DrawPolyline(ring, dark, 5.5f, true);
                DrawPolyline(ring[2..11].Select(p => p - side * 1.2f - along).ToArray(), edge, 1.2f, true);
            }
    }
}
