using Godot;
using LanternLane.Vigil.Core.Volley;

namespace LanternLane.Vigil.Godot.Side2D;

/// <summary>Flames for the lives, lights for the staff, and the comic pictures: who comes in, and lines of ink around a great blow.</summary>
public sealed partial class SideHud : Control
{
    private sealed record Portrait(Texture2D Picture, Rect2 Part, Color Back);

    private readonly Dictionary<VolleyKind, Portrait> faces = new();
    private readonly List<VolleyKind> shown = new();
    private readonly HashSet<VolleyKind> met = new();
    private double panels = 9, ink = 9, inkLong = 0.12, title = 9, time, help = 14;
    private Vector2 inkAt;
    private string text = "";
    private Font font = null!;

    public VolleyFight? Fight { get; set; }
    public bool Paused { get; set; }
    private const double PanelTime = 1.5;
    /// <summary>The fight waits while the comic pictures are in front of it. A key ends that.</summary>
    public bool Showing => shown.Count > 0 && panels < PanelTime - 0.25;
    public void Skip() => panels = Math.Max(panels, PanelTime - 0.25);

    public override void _Ready()
    {
        Size = SideStage.Screen;
        MouseFilter = MouseFilterEnum.Ignore;
        font = new SystemFont { FontNames = ["Georgia", "Palatino Linotype", "DejaVu Serif", "serif"], FontWeight = 600 };
        faces[VolleyKind.Hound] = new Portrait(Load("enemy_shadowlurker"), new Rect2(0, 5, 150, 135), new Color(0.58f, 0.70f, 0.40f));
        faces[VolleyKind.Guard] = new Portrait(Load("enemy_hallguard"), new Rect2(178, 0, 150, 135), new Color(0.72f, 0.60f, 0.34f));
        faces[VolleyKind.Bearer] = new Portrait(Load("enemy_censerserver"), new Rect2(98, 0, 150, 135), new Color(0.74f, 0.42f, 0.26f));
        static Texture2D Load(string n) => PuppetArt.Smooth($"res://Side2D/Layers/{n}.png");
    }

    public void Begin(int wave, IEnumerable<VolleyKind> kinds)
    {
        text = wave == 0 ? "Übung" : $"Welle {wave} von 3";
        title = 0;
        shown.Clear();
        foreach (var k in kinds.Distinct())
            if (met.Add(k)) shown.Add(k);
        if (shown.Count > 0) panels = 0;
    }

    public void Forget() { met.Clear(); ink = 9; }
    public void Say(string what) { text = what; title = 0; }
    public void Ink(Vector2 at, double seconds) { (inkAt, inkLong) = (at, seconds); ink = 0; }

    public void Pass(double dt)
    {
        time += dt;
        help -= dt;
        panels += dt;
        ink += dt;
        title += dt;
        QueueRedraw();
    }

    private void Words(string s, Vector2 at, int size, Color c, HorizontalAlignment how = HorizontalAlignment.Left, float wide = -1)
    {
        DrawStringOutline(font, at, s, how, wide, size, 7, new Color(0.02f, 0.03f, 0.03f, 0.8f * c.A));
        DrawString(font, at, s, how, wide, size, c);
    }

    public override void _Draw()
    {
        var f = Fight;
        if (f is null) return;
        if (ink < inkLong) DrawInk();
        if (panels < PanelTime) DrawPanels();

        for (int i = 0; i < VolleyFight.MaxLives; i++)
        {
            var at = new Vector2(40 + i * 32, 48);
            bool lit = i < f.Lives;
            float wave = lit ? 1.5f * Mathf.Sin((float)time * 9 + i * 1.7f) : 0;
            Flame(at, 1.25f, new Color(0.03f, 0.03f, 0.03f, 0.75f), wave);
            Flame(at, 1, lit ? new Color(1.0f, 0.60f, 0.18f) : new Color(0.25f, 0.27f, 0.27f, 0.8f), wave);
            if (lit) Flame(at + new Vector2(0, 3), 0.5f, new Color(1, 0.92f, 0.62f), wave * 0.6f);
        }
        for (int i = 0; i < VolleyFight.MaxCharge; i++)
        {
            var at = new Vector2(42 + i * 30, 84);
            bool lit = i < f.Charge;
            DrawCircle(at, 11, new Color(0.03f, 0.03f, 0.03f, 0.75f));
            DrawCircle(at, 8, lit ? new Color(1.0f, 0.80f, 0.36f) : new Color(0.25f, 0.27f, 0.27f, 0.8f));
            if (lit) DrawCircle(at, 4, new Color(1, 0.97f, 0.85f));
        }

        if (title < 2.4)
        {
            float a = Mathf.Min(1, (float)Math.Min(title * 6, (2.4 - title) * 2));
            Words(text, new Vector2(0, 122), 34, new Color(0.96f, 0.93f, 0.82f, a), HorizontalAlignment.Center, Size.X);
        }
        if (help > 0 && !f.Over)
        {
            float a = Mathf.Min(1, (float)help);
            Words("A/D laufen    Linke Maus schlagen    Rechte Maus parieren    Leertaste Stabsprung", new Vector2(0, 700), 19, new Color(0.93f, 0.91f, 0.82f, a), HorizontalAlignment.Center, Size.X);
        }
        if (f.Over && !Paused)
        {
            Words(f.Won ? "Der Kreuzgang ist still." : "Die Laterne ist aus.", new Vector2(0, 300), 44, new Color(1, 0.94f, 0.78f), HorizontalAlignment.Center, Size.X);
            Words("R: noch einmal    1 bis 3: Welle    0: Übung", new Vector2(0, 345), 21, new Color(0.92f, 0.90f, 0.82f), HorizontalAlignment.Center, Size.X);
        }
        if (Paused)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.55f));
            Words("Pause", new Vector2(0, 290), 46, new Color(1, 0.94f, 0.78f), HorizontalAlignment.Center, Size.X);
            string[] lines =
            [
                "A/D laufen, Leertaste Stabsprung (auch über Gegner)",
                "Linke Maus: schlagen. Rechte Maus: parieren, das lädt den Stab.",
                "Mit Ladung fliegt der Getroffene dorthin, wohin die Maus zeigt, und reißt andere mit.",
                "Esc: weiter    R: neu    1 bis 3: Welle    0: Übung    F11: Vollbild    Q: beenden"
            ];
            for (int i = 0; i < lines.Length; i++) Words(lines[i], new Vector2(0, 340 + i * 32), 20, new Color(0.92f, 0.90f, 0.82f), HorizontalAlignment.Center, Size.X);
        }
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

    /// <summary>Slanted pictures with a border of ink, which slide in from above and below in turn.</summary>
    private void DrawPanels()
    {
        const float wide = 270, tall = 243, slant = 34, gap = 22;
        float all = shown.Count * wide + (shown.Count - 1) * gap, left = (Size.X - all) / 2;
        for (int i = 0; i < shown.Count; i++)
        {
            float t = (float)panels - i * 0.10f;
            float come = 1 - Mathf.Pow(1 - Mathf.Clamp(t / 0.22f, 0, 1), 3), leave = Mathf.Clamp((t - (float)PanelTime + 0.42f) / 0.2f, 0, 1);
            float y = 150 + (i % 2 == 0 ? -1 : 1) * ((1 - come) * 620 + leave * leave * 720), x = left + i * (wide + gap);
            var face = faces[shown[i]];
            Vector2[] Frame(float more) =>
            [
                new(x + slant - more * 1.2f, y - more), new(x + wide + slant * 0 + more * 1.2f, y - more),
                new(x + wide - slant + more * 1.2f, y + tall + more), new(x - more * 1.2f, y + tall + more)
            ];
            DrawColoredPolygon(Frame(11), new Color(0.93f, 0.90f, 0.80f));
            DrawColoredPolygon(Frame(6), new Color(0.03f, 0.03f, 0.04f));
            var inside = Frame(0);
            DrawPolygon(inside, new[] { face.Back, face.Back.Lightened(0.25f), face.Back.Darkened(0.55f), face.Back.Darkened(0.7f) }, System.Array.Empty<Vector2>());
            // the painting moves a little inside its frame
            var full = face.Picture.GetSize();
            float slide = t * 7;
            var uv = inside.Select(p => new Vector2((face.Part.Position.X + slide + (p.X - x) / wide * face.Part.Size.X) / full.X, (face.Part.Position.Y + (p.Y - y) / tall * face.Part.Size.Y) / full.Y)).ToArray();
            DrawPolygon(inside, new[] { Colors.White, Colors.White, Colors.White, Colors.White }, uv, face.Picture);
        }
    }

    /// <summary>Wedges of ink that point at the blow, as in a comic. They are there as long as the blow holds still.</summary>
    private void DrawInk()
    {
        float a = 1 - (float)(ink / inkLong);
        var dice = new Random((int)(ink * 30) + 3);
        for (int i = 0; i < 46; i++)
        {
            float t = i / 46f * Mathf.Tau + (float)dice.NextDouble() * 0.1f, w = 0.012f + 0.028f * (float)dice.NextDouble();
            float near = 250 + 190 * (float)dice.NextDouble();
            DrawColoredPolygon([inkAt + Vector2.FromAngle(t) * near, inkAt + Vector2.FromAngle(t - w) * 1500, inkAt + Vector2.FromAngle(t + w) * 1500], new Color(0.02f, 0.03f, 0.03f, 0.75f * a));
        }
    }
}
