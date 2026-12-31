using Godot;
using LanternLane.Vigil.Core.Lure;

namespace LanternLane.Vigil.Godot.Side2D.Lure;

/// <summary>The flames that are left, what E does here, short words, and the page of a comic between two rooms.</summary>
public sealed partial class LureHud : Control
{
    private static readonly Color Paper = new(0.93f, 0.90f, 0.80f), Ink = new(0.03f, 0.03f, 0.04f), Pale = new(0.96f, 0.93f, 0.82f);
    private Font font = null!;
    private string text = "", small = "";
    private double said = 99, sayFor = 3, time;

    public LureGame? Game { get; set; }
    public bool Paused { get; set; }
    public string Hint { get; set; } = "";
    public Vector2 HintAt { get; set; }
    /// <summary>The clock above the door, in pixels of the screen.</summary>
    public Vector2 DialAt { get; set; }

    // the comic page
    public const double CutTime = 1.75;
    private double cut = 99;
    private Texture2D? last, door, face;
    // the last panel is the new room itself: a hole in the page
    private static readonly Rect2[] Panels = [new(36, 34, 592, 333), new(652, 34, 592, 300), new(36, 391, 560, 295), new(650, 384, 560, 315)];
    public bool Cutting => cut < CutTime;

    public override void _Ready()
    {
        Size = SideStage.Screen;
        MouseFilter = MouseFilterEnum.Ignore;
        font = new SystemFont { FontNames = ["Georgia", "Palatino Linotype", "DejaVu Serif", "serif"], FontWeight = 600 };
    }

    public void Say(string what, string below = "", double seconds = 3.2) => (text, small, sayFor, said) = (what, below, seconds, 0);
    public void Quiet() => said = 99;

    public void Turn(Texture2D from)
    {
        last = from;
        door = PuppetArt.Smooth("res://Side2D/Lure/Rooms/door_open.png");
        face = new PuppetArt("keeper").Sheet;
        cut = 0;
    }

    public void Skip() => cut = Math.Max(cut, 1.30);

    public void Pass(double dt)
    {
        time += dt;
        said += dt;
        cut += dt;
        QueueRedraw();
    }

    private static float Soft(double t) { float k = Mathf.Clamp((float)t, 0, 1); return k * k * (3 - 2 * k); }

    /// <summary>Which part of the page is looked at: first the old room, then all of it, then the new room.</summary>
    private static (float Scale, Vector2 Move) Page(double t)
    {
        static (float, Vector2) Whole(Rect2 r) { float s = 1280 / r.Size.X; return (s, -r.Position * s); }
        var (s1, m1) = Whole(Panels[0]);
        var (s2, m2) = Whole(Panels[3]);
        float a = Soft(t / 0.35), b = Soft((t - 1.28) / 0.45);
        // in steps of equal ratio, or the end of a zoom looks sudden
        float s = Mathf.Exp(Mathf.Lerp(Mathf.Lerp(Mathf.Log(s1), 0, a), Mathf.Log(s2), b));
        var from = m1.Lerp(Vector2.Zero, s1 > 1 ? (s1 - Mathf.Exp(Mathf.Lerp(Mathf.Log(s1), 0, a))) / (s1 - 1) : 1);
        return (s, b > 0 ? m2 * ((s - 1) / (s2 - 1)) : from);
    }

    /// <summary>Where the new room has to be drawn while the page is turned.</summary>
    public (float Scale, Vector2 Move) Room()
    {
        if (!Cutting) return (1, Vector2.Zero);
        var (s, m) = Page(cut);
        var r = Panels[3];
        return (r.Size.X / 1280 * s, r.Position * s + m);
    }

    private void Words(string s, Vector2 at, int size, Color c, HorizontalAlignment how = HorizontalAlignment.Center, float wide = 1280)
    {
        DrawStringOutline(font, at, s, how, wide, size, 7, new Color(0.02f, 0.02f, 0.03f, 0.85f * c.A));
        DrawString(font, at, s, how, wide, size, c);
    }

    public override void _Draw()
    {
        var g = Game;
        if (g is null) return;
        if (Cutting) { DrawPage(); return; }

        if (g.Place == LurePlace.Cellar)
            for (int i = 0; i < LureGame.MaxFlames; i++)
            {
                var at = new Vector2(44 + i * 36, 50);
                bool lit = i < g.Flames;
                float wave = lit ? 1.5f * Mathf.Sin((float)time * 9 + i * 1.7f) : 0;
                Flame(at, 1.35f, new Color(0.03f, 0.03f, 0.03f, 0.75f), wave);
                Flame(at, 1.08f, lit ? new Color(1.0f, 0.60f, 0.18f) : new Color(0.25f, 0.25f, 0.29f, 0.8f), wave);
                if (lit) Flame(at + new Vector2(0, 3), 0.55f, new Color(1, 0.92f, 0.62f), wave * 0.6f);
            }
        else Dial(g);

        if (Hint.Length > 0 && !g.Over && !Paused)
        {
            float wide = font.GetStringSize(Hint, HorizontalAlignment.Left, -1, 18).X + 48;
            var at = new Vector2(Mathf.Clamp(HintAt.X - wide / 2, 12, 1268 - wide), HintAt.Y);
            DrawStyle(new Rect2(at, new Vector2(wide, 30)));
            DrawRect(new Rect2(at + new Vector2(6, 5), new Vector2(22, 20)), Pale);
            DrawString(font, at + new Vector2(6, 21), "E", HorizontalAlignment.Center, 22, 16, Ink);
            DrawString(font, at + new Vector2(38, 21), Hint, HorizontalAlignment.Left, -1, 18, Pale);
        }
        if (said < sayFor)
        {
            float a = Mathf.Min(1, (float)Math.Min(said * 4, (sayFor - said) * 2));
            Words(text, new Vector2(0, 58), 27, Pale with { A = a });
            if (small.Length > 0) Words(small, new Vector2(0, 90), 19, new Color(0.88f, 0.86f, 0.78f, a));
        }
        if (g.Lost) { Words("Es ist dunkel.", new Vector2(0, 300), 46, Pale); Words("R: noch einmal", new Vector2(0, 342), 22, Pale); }
        if (g.Won && g.Place == LurePlace.Cellar)
        {
            Words("Er kniet. Aber er hat dazugelernt.", new Vector2(0, 250), 40, Pale);
            Words("Hier endet der Versuch.    R: noch einmal    1: Esszimmer", new Vector2(0, 292), 21, Pale);
        }
        if (Paused)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.6f));
            Words("Pause", new Vector2(0, 230), 46, Pale);
            string[] lines =
            [
                "A/D gehen    E benutzen, abstellen, aufheben    Q oder rechte Maus: Laterne auf und zu",
                "Linke Maus: schlagen    Leertaste: Ausweichschritt, auch an ihm vorbei",
                "",
                "Esc: weiter    R: neu    1: Esszimmer    2: Keller    F11: Vollbild    X: beenden"
            ];
            for (int i = 0; i < lines.Length; i++) Words(lines[i], new Vector2(0, 290 + i * 32), 20, Pale);
        }
    }

    private void DrawStyle(Rect2 r)
    {
        DrawRect(r.Grow(2), new Color(0.55f, 0.48f, 0.34f, 0.9f));
        DrawRect(r, new Color(0.05f, 0.045f, 0.07f, 0.92f));
    }

    /// <summary>A clock of brass: the hand goes round as long as the lamp beside the door burns.</summary>
    private void Dial(LureGame g)
    {
        var at = DialAt;
        float k = (float)(g.DoorDial / LureGame.DoorNeeds);
        DrawCircle(at, 27, Ink);
        DrawCircle(at, 24, new Color(0.46f, 0.36f, 0.19f));
        DrawCircle(at, 18, new Color(0.13f, 0.11f, 0.14f));
        if (k > 0) DrawArc(at, 13.5f, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * k, 40, g.DoorOpen ? new Color(1, 0.86f, 0.5f) : new Color(1, 0.62f, 0.22f), 7);
        for (int i = 0; i < 9; i++) { var d = Vector2.FromAngle(i * Mathf.Tau / 9 - Mathf.Pi / 2); DrawLine(at + d * 19, at + d * 23, Ink, 2); }
        var hand = Vector2.FromAngle(-Mathf.Pi / 2 + Mathf.Tau * k);
        DrawLine(at - hand * 4, at + hand * 16, Pale, 2.5f, true);
        DrawCircle(at, 3, Pale);
    }

    private void Flame(Vector2 at, float size, Color c, float wave)
    {
        var p = new Vector2[14];
        for (int i = 0; i < p.Length; i++)
        {
            float t = i / (float)p.Length * Mathf.Tau, up = Mathf.Max(0, -Mathf.Sin(t));
            p[i] = at + new Vector2(Mathf.Cos(t) * 9 * (1 - 0.55f * up) + wave * up * up, Mathf.Sin(t) * 9 - up * up * up * 12) * size;
        }
        DrawColoredPolygon(p, c);
    }

    // ------------------------------------------------------------------ the page

    private void DrawPage()
    {
        var (s, m) = Page(cut);
        Rect2 On(Rect2 r) => new(r.Position * s + m, r.Size * s);
        // paper everywhere but on the last panel, where the new room shows through
        var hole = On(Panels[3]);
        DrawRect(new Rect2(-20, -20, 1320, hole.Position.Y + 20), Paper);
        DrawRect(new Rect2(-20, hole.End.Y, 1320, Mathf.Max(0, 760 - hole.End.Y)), Paper);
        DrawRect(new Rect2(-20, hole.Position.Y, hole.Position.X + 20, hole.Size.Y), Paper);
        DrawRect(new Rect2(hole.End.X, hole.Position.Y, Mathf.Max(0, 1300 - hole.End.X), hole.Size.Y), Paper);

        var one = On(Panels[0]);
        if (last is not null) DrawTextureRect(last, one, false);
        Frame(one, s);

        // down the stair, with the lantern
        float p2 = Soft((cut - 0.30) / 0.12);
        if (p2 > 0)
        {
            var r = On(Panels[1]);
            DrawRect(r, new Color(0.055f, 0.045f, 0.085f));
            var lamp = r.Position + r.Size * new Vector2(0.60f, 0.52f);
            for (int i = 7; i >= 0; i--) Lens(r, lamp, r.Size.Y * (0.10f + 0.085f * i), new Color(1.0f, 0.62f, 0.26f, 0.075f));
            for (int i = 0; i < 7; i++)
            {
                float y = r.Position.Y + r.Size.Y * (0.40f + i * 0.095f), x = r.Position.X + r.Size.X * (0.10f + i * 0.115f);
                float near = Mathf.Clamp(1 - Mathf.Abs(x - lamp.X) / (r.Size.X * 0.42f), 0, 1);
                DrawRect(new Rect2(r.Position.X, y, x - r.Position.X, r.End.Y - y), new Color(0.10f, 0.075f, 0.13f).Lerp(new Color(0.47f, 0.29f, 0.20f), near * 0.75f));
                DrawLine(new Vector2(r.Position.X, y), new Vector2(x, y), Ink, 2.5f * s);
                DrawLine(new Vector2(x, y), new Vector2(x, Mathf.Min(r.End.Y, y + r.Size.Y * 0.095f)), Ink, 2.5f * s);
            }
            Walker(new Vector2(r.Position.X + r.Size.X * 0.505f, r.Position.Y + r.Size.Y * 0.785f), r.Size.Y / 300, lamp);
            Flame(lamp, 0.8f * s, new Color(1, 0.86f, 0.5f), 0);
            Curtain(r, 1 - p2, s);
        }

        // and he hears it
        float p3 = Soft((cut - 0.55) / 0.12);
        if (p3 > 0 && face is not null)
        {
            var r = On(Panels[2]);
            DrawRect(r, new Color(0.05f, 0.05f, 0.075f));
            Lens(r, r.Position + r.Size * new Vector2(0.52f, 0.5f), r.Size.Y * 0.8f, new Color(0.22f, 0.24f, 0.36f, 0.5f));
            var head = new PuppetArt("keeper")["head"];
            float k = r.Size.Y * 0.98f / head.Rect.Size.Y;
            var at = new Rect2(r.Position + new Vector2(r.Size.X * 0.36f + 10 * (float)(cut - 0.55) * s, r.Size.Y * 0.02f), head.Rect.Size * k);
            DrawTextureRectRegion(face, at, head.Rect, new Color(0.55f, 0.55f, 0.72f));
            var eye = at.Position + at.Size * new Vector2(0.74f, 0.52f);
            DrawCircle(eye, 15 * s, new Color(1, 0.6f, 0.2f, 0.25f));
            DrawCircle(eye, 5.5f * s, new Color(1, 0.80f, 0.42f));
            Curtain(r, 1 - p3, s);
        }

        float p4 = Soft((cut - 0.80) / 0.12);
        if (p4 < 1) DrawRect(hole, Paper with { A = 1 - p4 });
        if (p2 > 0) Frame(On(Panels[1]), s);
        if (p3 > 0) Frame(On(Panels[2]), s);
        if (p4 > 0) Frame(hole, s);
    }

    /// <summary>A panel uncovers itself from the left.</summary>
    private void Curtain(Rect2 r, float much, float s)
    {
        if (much > 0.01f) DrawRect(new Rect2(r.Position + new Vector2(r.Size.X * (1 - much), 0), new Vector2(r.Size.X * much, r.Size.Y)).Grow(1), Paper);
    }

    private void Frame(Rect2 r, float s) => DrawRect(r, Ink, false, 6 * s);

    /// <summary>A round light that stays inside its panel.</summary>
    private void Lens(Rect2 inside, Vector2 at, float radius, Color c)
    {
        var p = new Vector2[40];
        for (int i = 0; i < p.Length; i++) p[i] = (at + Vector2.FromAngle(i * Mathf.Tau / p.Length) * radius).Clamp(inside.Position, inside.End);
        var clean = p.Where((v, i) => v.DistanceSquaredTo(p[(i + 1) % p.Length]) > 0.5f).ToArray();
        if (clean.Length > 2) DrawColoredPolygon(clean, c);
    }

    /// <summary>The night watch from behind the light: hood, cape, staff, all in ink.</summary>
    private void Walker(Vector2 feet, float k, Vector2 lamp)
    {
        Vector2 P(float x, float y) => feet + new Vector2(x, y) * k;
        var dark = new Color(0.03f, 0.035f, 0.035f);
        DrawColoredPolygon([P(-10, 0), P(-12, -36), P(-19, -40), P(-21, -72), P(-24, -84), P(-13, -112), P(-2, -124), P(9, -118), P(14, -104), P(20, -88), P(18, -70), P(20, -42), P(8, -38), P(12, 4), P(4, 4), P(0, -30), P(-3, 0)], dark);
        DrawLine(P(12, -92), lamp + new Vector2(0, -16) * k, dark, 7 * k);
        DrawLine(P(-30, 6), P(-18, -140), dark, 4 * k);
    }
}
