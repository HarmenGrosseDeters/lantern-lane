using Godot;
using LanternLane.Vigil.Core.Clash;
using LanternLane.Vigil.Core.Loop;

namespace LanternLane.Vigil.Godot.Side2D.Loop;

/// <summary>German minimal HUD matching ClashHud aesthetic for the 3-room Soulslite loop.</summary>
public sealed partial class LoopHud : Control
{
    private Font font = null!;
    private float time, titleAge, noteAge = 9;
    private string title = "", note = "";
    private Color noteColor = Colors.White;

    public LoopWorld? World { get; set; }
    public bool Paused { get; set; }

    public override void _Ready()
    {
        Size = SideStage.Screen;
        MouseFilter = MouseFilterEnum.Ignore;
        font = new SystemFont { FontNames = ["Georgia", "Palatino Linotype", "DejaVu Serif", "serif"], FontWeight = 600 };
    }

    public void ShowTitle(string text) => (title, titleAge) = (text, 0);
    public void ShowNote(string text, Color c) => (note, noteAge, noteColor) = (text, 0, c);

    public void Pass(float dt)
    {
        time += dt;
        titleAge += dt;
        noteAge += dt;
        QueueRedraw();
    }

    private void Words(string s, Vector2 at, int size, Color c, HorizontalAlignment how = HorizontalAlignment.Left, float wide = -1)
    {
        DrawStringOutline(font, at, s, how, wide, size, 7, new Color(0.02f, 0.03f, 0.03f, 0.82f * c.A));
        DrawString(font, at, s, how, wide, size, c);
    }

    private void Bar(Rect2 r, float full, Color colour, Color dark)
    {
        DrawRect(r.Grow(3), new Color(0.02f, 0.02f, 0.03f, 0.82f));
        DrawRect(r, dark);
        DrawRect(new Rect2(r.Position, new Vector2(r.Size.X * Mathf.Clamp(full, 0, 1), r.Size.Y)), colour);
        DrawRect(new Rect2(r.Position, new Vector2(r.Size.X * Mathf.Clamp(full, 0, 1), 2)), colour.Lightened(0.32f));
        DrawRect(r.Grow(3), new Color(0.42f, 0.36f, 0.26f, 0.9f), false, 1.2f);
    }

    public override void _Draw()
    {
        if (World is not { } w) return;
        var hpRect = new Rect2(38, 34, 300, 13);
        Bar(hpRect, (float)(w.Hunter.Hp / ClashFight.HunterHp), new Color(0.62f, 0.17f, 0.13f), new Color(0.13f, 0.07f, 0.07f));
        if (w.RallyPool > 0.1)
        {
            float x0 = hpRect.Position.X + hpRect.Size.X * (float)(w.Hunter.Hp / ClashFight.HunterHp);
            float rw = hpRect.Size.X * (float)Math.Min(w.RallyPool / ClashFight.HunterHp, 1 - w.Hunter.Hp / ClashFight.HunterHp);
            float pulse = 0.65f + 0.35f * Mathf.Sin(time * 12f);
            DrawRect(new Rect2(x0, hpRect.Position.Y, rw, hpRect.Size.Y), new Color(1.0f, 0.68f, 0.22f, 0.85f * pulse));
        }
        for (int i = 0; i < ClashFight.Gulps; i++)
        {
            var at = new Vector2(52 + i * 32, 74);
            bool lit = i < w.GulpsLeft;
            DrawCircle(at, 10, new Color(0.03f, 0.03f, 0.03f, 0.72f));
            DrawCircle(at, 7, lit ? new Color(1.0f, 0.62f, 0.20f) : new Color(0.24f, 0.25f, 0.28f));
            if (lit) DrawCircle(at + new Vector2(0, -1), 3.4f, new Color(1, 0.92f, 0.62f));
        }
        Words(w.Weapon == WeaponKind.Halberd ? "Hellebarde  [Q]" : "Säbel  [Q]", new Vector2(126, 80), 16, new Color(0.90f, 0.82f, 0.66f, 0.88f));

        if (w.Room == LoopRoomId.Cellar && w.BossFight is { } bf && !w.BossDefeated)
        {
            Words("Der Wächter", new Vector2(340, 640), 21, new Color(0.93f, 0.90f, 0.80f));
            Bar(new Rect2(340, 652, 600, 12), (float)(bf.Guard.Hp / bf.MaxGuardHp), new Color(0.50f, 0.19f, 0.16f), new Color(0.12f, 0.07f, 0.08f));
        }

        if (titleAge < 2.6f && !Paused)
        {
            float a = Mathf.Min(1, Mathf.Min(titleAge * 4, (2.6f - titleAge) * 1.4f));
            Words(title, new Vector2(0, 210), 34, new Color(0.96f, 0.93f, 0.82f, a), HorizontalAlignment.Center, Size.X);
        }
        if (noteAge < 2.0f && !Paused)
        {
            float a = Mathf.Min(1, (2.0f - noteAge) * 2.5f);
            Words(note, new Vector2(0, 268), 22, noteColor with { A = a }, HorizontalAlignment.Center, Size.X);
        }
        if (w.NearBrazier && !Paused)
            Words("E: Am Feuer rasten", new Vector2(0, 560), 19, new Color(1.0f, 0.86f, 0.62f), HorizontalAlignment.Center, Size.X);
        else if (w.NearShortcutGate && w.ShortcutUnlocked && !Paused)
            Words(w.Room == LoopRoomId.Porch ? "A / E: Abkürzung in den Keller" : "D / E: Abkürzung zum Vorhof", new Vector2(0, 560), 19, new Color(1.0f, 0.86f, 0.62f), HorizontalAlignment.Center, Size.X);

        if (w.Dead && !Paused)
            Words("Die Laterne ist erloschen.", new Vector2(0, 290), 42, new Color(1, 0.88f, 0.72f), HorizontalAlignment.Center, Size.X);

        if (!Paused) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.62f));
        Words("Pause", new Vector2(0, 220), 46, new Color(1, 0.94f, 0.78f), HorizontalAlignment.Center, Size.X);
        string[] lines =
        [
            "A / D: gehen    Linke Maus: schlagen (gehalten: schwer)    Rechte Maus: decken / parieren",
            "Leertaste: ausweichen    Q / Tab: Waffe wechseln    E: Licht atmen / Feuer / Tor",
            "Geraubte Flamme: Nach einem Treffer leuchtet deine Glut am Gegner. Triff ihn, um Leben zurückzuholen.",
            "Im Keller wartet der Wächter. Fällt er, öffnet sich das eiserne Tor zurück zum Vorhof.",
            "",
            "Esc: weiter    R: neu beginnen    F11: Vollbild    X: beenden"
        ];
        for (int i = 0; i < lines.Length; i++) Words(lines[i], new Vector2(0, 290 + i * 36), 19, new Color(0.92f, 0.90f, 0.82f), HorizontalAlignment.Center, Size.X);
    }
}
