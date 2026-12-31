using Godot;
using LanternLane.Vigil.Core.Clash;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>Life and stance of both, the gulps of light, and the words.</summary>
public sealed partial class ClashHud : Control
{
    private Font font = null!;
    private float help = 16, title, time, hunterLate = 1, guardLate = 1, over, note = 9;
    private string words = "", said = "";
    private Color noteColour;

    public ClashFight? Fight { get; set; }
    public bool Paused { get; set; }
    /// <summary>How long the picture takes, for F3.</summary>
    public string Times { get; set; } = "";
    public bool Bars { get; set; } = true;

    public override void _Ready()
    {
        Size = SideStage.Screen;
        MouseFilter = MouseFilterEnum.Ignore;
        font = new SystemFont { FontNames = ["Georgia", "Palatino Linotype", "DejaVu Serif", "serif"], FontWeight = 600 };
    }

    public void Begin(string what) => (words, title, hunterLate, guardLate, over, note) = (what, 0, 1, 1, 0, 9);
    public void Note(string what, Color colour) => (said, note, noteColour) = (what, 0, colour);

    public void Pass(float dt)
    {
        time += dt;
        title += dt;
        note += dt;
        help -= dt;
        if (Fight is { } f)
        {
            hunterLate = Late(hunterLate, (float)(f.Hunter.Hp / ClashFight.HunterHp), dt);
            guardLate = Late(guardLate, (float)(f.Guard.Hp / ClashFight.GuardHp), dt);
            if (f.Over) over += dt;
        }
        QueueRedraw();
        static float Late(float now, float goal, float dt) => now > goal ? Mathf.MoveToward(now, goal, dt * 0.28f) : goal;
    }

    private void Words(string s, Vector2 at, int size, Color c, HorizontalAlignment how = HorizontalAlignment.Left, float wide = -1)
    {
        DrawStringOutline(font, at, s, how, wide, size, 7, new Color(0.02f, 0.03f, 0.03f, 0.8f * c.A));
        DrawString(font, at, s, how, wide, size, c);
    }

    private void Bar(Rect2 r, float full, float late, Color colour, Color dark)
    {
        DrawRect(r.Grow(3), new Color(0.02f, 0.02f, 0.03f, 0.82f));
        DrawRect(r, dark);
        DrawRect(new Rect2(r.Position, new Vector2(r.Size.X * late, r.Size.Y)), new Color(0.92f, 0.88f, 0.76f, 0.85f));
        DrawRect(new Rect2(r.Position, new Vector2(r.Size.X * full, r.Size.Y)), colour);
        DrawRect(new Rect2(r.Position, new Vector2(r.Size.X * full, 2)), colour.Lightened(0.35f));
        DrawRect(r.Grow(3), new Color(0.42f, 0.36f, 0.26f, 0.9f), false, 1.2f);
    }

    /// <summary>The stance: it grows from the middle to both sides, and at the ends it breaks.</summary>
    private void Stance(Vector2 middle, float half, float much, bool broken)
    {
        var c = broken ? new Color(1, 0.96f, 0.82f, 0.6f + 0.4f * Mathf.Sin(time * 22)) : new Color(0.86f, 0.72f, 0.40f).Lerp(new Color(1.0f, 0.36f, 0.16f), much * much);
        DrawRect(new Rect2(middle - new Vector2(half + 2, 5), new Vector2(half * 2 + 4, 10)), new Color(0.02f, 0.02f, 0.03f, 0.75f));
        DrawRect(new Rect2(middle - new Vector2(half * much, 3), new Vector2(half * 2 * much, 6)), c);
        DrawLine(middle - new Vector2(0, 6), middle + new Vector2(0, 6), new Color(0.95f, 0.9f, 0.75f, 0.8f), 2);
    }

    public override void _Draw()
    {
        if (Fight is not { } f) return;
        if (Bars)
        {
            var hpRect = new Rect2(38, 34, 300, 13);
            Bar(hpRect, (float)(f.Hunter.Hp / ClashFight.HunterHp), hunterLate, new Color(0.62f, 0.17f, 0.13f), new Color(0.13f, 0.07f, 0.07f));
            if (f.RallyPool > 0.1)
            {
                float x0 = hpRect.Position.X + hpRect.Size.X * (float)(f.Hunter.Hp / ClashFight.HunterHp);
                float rw = hpRect.Size.X * (float)Math.Min(f.RallyPool / ClashFight.HunterHp, 1 - f.Hunter.Hp / ClashFight.HunterHp);
                float pulse = 0.65f + 0.35f * Mathf.Sin(time * 12f);
                DrawRect(new Rect2(x0, hpRect.Position.Y, rw, hpRect.Size.Y), new Color(1.0f, 0.68f, 0.22f, 0.85f * pulse));
            }
            Stance(new Vector2(188, 64), 150, (float)f.Hunter.Shaken / 100, f.Hunter.Act == Act.Broken);
            Words("Der Wächter", new Vector2(340, 640), 21, new Color(0.93f, 0.90f, 0.80f));
            Bar(new Rect2(340, 652, 600, 12), (float)(f.Guard.Hp / f.MaxGuardHp), guardLate, new Color(0.50f, 0.19f, 0.16f), new Color(0.12f, 0.07f, 0.08f));
            Stance(new Vector2(640, 680), 300, (float)f.Guard.Shaken / 100, f.Guard.Act == Act.Broken);
        }
        for (int i = 0; i < ClashFight.Gulps; i++) Flame(new Vector2(52 + i * 32, 98), i < f.GulpsLeft, i);
        Words(f.Weapon == WeaponKind.Halberd ? "Hellebarde  [Q]" : "Säbel  [Q]", new Vector2(126, 106), 16, new Color(0.90f, 0.82f, 0.66f, 0.88f));

        if (Times != "") Words(Times, new Vector2(0, 26), 17, new Color(0.80f, 0.92f, 0.86f), HorizontalAlignment.Right, Size.X - 24);
        if (title < 2.2f && !Paused)
        {
            float a = Mathf.Min(1, Mathf.Min(title * 6, (2.2f - title) * 2));
            Words(words, new Vector2(0, 240), 34, new Color(0.96f, 0.93f, 0.82f, a), HorizontalAlignment.Center, Size.X);
        }
        if (note < 1.3f)
            Words(said, new Vector2(0, 272), 26, noteColour with { A = Mathf.Min(1, (1.3f - note) * 3) }, HorizontalAlignment.Center, Size.X);
        if (help > 0 && !f.Over && !Paused)
        {
            float a = Mathf.Min(1, help);
            var c = new Color(0.93f, 0.91f, 0.82f, a);
            Words("A/D gehen    Linke Maus schlagen, gehalten: schwerer Hieb    Rechte Maus decken, im letzten Moment: parieren", new Vector2(0, 138), 18, c, HorizontalAlignment.Center, Size.X);
            Words("Leertaste ausweichen (nach vorn: hindurch / ablenken)    Q/Tab Waffe    E Licht atmen    0 Übung    Esc Pause", new Vector2(0, 164), 18, c, HorizontalAlignment.Center, Size.X);
            Words("L Streulicht an/aus    T alter Keller    V stiller Keller    G flache Bilder    K flacher Wächter    F3 Zeiten", new Vector2(0, 190), 18, c, HorizontalAlignment.Center, Size.X);
        }
        if (over > 1.6f && !Paused)
        {
            float a = Mathf.Min(1, (over - 1.6f) * 1.5f);
            Words(f.Won ? "Der Wächter ist abgelöst." : "Die Laterne ist aus.", new Vector2(0, 270), 46, new Color(1, 0.94f, 0.78f, a), HorizontalAlignment.Center, Size.X);
            Words("R: noch einmal    0: Übung", new Vector2(0, 314), 21, new Color(0.92f, 0.90f, 0.82f, a), HorizontalAlignment.Center, Size.X);
        }
        if (!Paused) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.62f));
        Words("Pause", new Vector2(0, 200), 46, new Color(1, 0.94f, 0.78f), HorizontalAlignment.Center, Size.X);
        string[] lines =
        [
            "Linke Maus: drei Schläge nacheinander, der dritte ist ein langer Stich.",
            "Halten und loslassen: ein schwerer Hieb, der die Deckung durchbricht.",
            "Rechte Maus: Deckung. Trifft sein Schlag gleich nach dem Drücken, ist er pariert; danach schlagen: Gegenschlag.",
            "Q / Tab: zwischen Säbel und Uhrwerk-Hellebarde wechseln (mehr Reichweite, schwerer, engeres Parieren).",
            "Geraubte Flamme: Nach einem Treffer leuchtet deine Glut am Gegner. Triff ihn bald, um Leben zurückzuholen.",
            "Senkt er die Schulter und leuchtet das Visier: nach vorn hindurch ausweichen lenkt den Stoß ab.",
            "",
            "Esc: weiter    R: neu    0: Übung, niemand stirbt    H: Balken an und aus    F11: Vollbild    X: beenden",
            "T: alter oder neuer Keller    V: stiller oder lebendiger Keller    L: Streulicht an und aus    K: Wächter    F3: Zeiten"
        ];
        for (int i = 0; i < lines.Length; i++) Words(lines[i], new Vector2(0, 258 + i * 35), 19, new Color(0.92f, 0.90f, 0.82f), HorizontalAlignment.Center, Size.X);
    }

    private void Flame(Vector2 at, bool lit, int i)
    {
        void One(float size, Color c)
        {
            var p = new Vector2[16];
            for (int k = 0; k < p.Length; k++)
            {
                float t = k / (float)p.Length * Mathf.Tau, up = Mathf.Max(0, -Mathf.Sin(t));
                p[k] = at + new Vector2(Mathf.Cos(t) * 8 * (1 - 0.6f * up) + (lit ? 1.6f * Mathf.Sin(time * 9 + i * 2) * up * up : 0), Mathf.Sin(t) * 8 - up * up * up * 11) * size;
            }
            DrawColoredPolygon(p, c);
        }
        One(1.28f, new Color(0.03f, 0.03f, 0.03f, 0.75f));
        One(1, lit ? new Color(1.0f, 0.60f, 0.18f) : new Color(0.25f, 0.26f, 0.29f, 0.8f));
        if (lit) One(0.5f, new Color(1, 0.92f, 0.62f));
    }
}
