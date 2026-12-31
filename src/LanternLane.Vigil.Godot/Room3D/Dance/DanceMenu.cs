using Godot;
using LanternLane.Vigil.Core.Dance;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Persistent settings for the 3D Sword Dance trial.</summary>
public sealed class DanceSettings
{
    private const string Place = "user://dance_trial.cfg";
    public bool Bars = true, Practice, Turned;
    public int Mouse = 5;
    public PictureLevel? Picture;

    public static DanceSettings Load()
    {
        var file = new ConfigFile();
        var s = new DanceSettings();
        if (file.Load(Place) != Error.Ok) return s;
        s.Bars = file.GetValue("dance", "bars", true).AsBool();
        s.Turned = file.GetValue("dance", "turned", false).AsBool();
        s.Mouse = Math.Clamp(file.GetValue("dance", "mouse", 5).AsInt32(), 1, 10);
        s.Picture = PictureLevels.Read(file.GetValue("dance", "picture", "").AsString());
        return s;
    }

    public void Save()
    {
        var file = new ConfigFile();
        file.SetValue("dance", "bars", Bars);
        file.SetValue("dance", "turned", Turned);
        file.SetValue("dance", "mouse", Mouse);
        file.SetValue("dance", "picture", Picture?.ToString().ToLowerInvariant() ?? "");
        file.Save(Place);
    }
}

/// <summary>
/// Minimal German HUD & pause menu for Schwerttanz (--dance):
/// Hunter HP + Posture + 3 golden Tempo diamonds (Takt), FlowCounter glow,
/// bottom-centre Guard HP + Posture ("Jetzt zuschlagen!" when Staggered),
/// crisp event callouts, fading control hint, and Pause menu with Practice mode.
/// </summary>
public sealed partial class DanceMenu : Control
{
    public required DanceSettings Settings;
    public required Action Resume, Restart, Changed;
    public DanceFight? Fight;
    public bool Paused { get; private set; }
    public bool Quiet;
    public bool Locked;
    private readonly List<(string Text, string Value, Action<int> Do)> rows = new();
    private int row;
    private Font font = null!;
    private string line = "";
    private double lineFor, hints = 16;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        font = ThemeDB.FallbackFont;
    }

    public void Say(string text, double seconds = 1.8) => (line, lineFor) = (text, seconds);

    public void Open(bool on)
    {
        Paused = on;
        row = 0;
        if (on) Rows();
    }

    private void Rows()
    {
        rows.Clear();
        rows.Add(("Weiter", "", _ => Resume()));
        rows.Add(("Neu beginnen", "", _ => Restart()));
        rows.Add(("Übung ohne Verlieren", Settings.Practice ? "an" : "aus", _ => { Settings.Practice = !Settings.Practice; Restart(); }));
        rows.Add(("Balken", Settings.Bars ? "an" : "aus", _ => Settings.Bars = !Settings.Bars));
        rows.Add(("Mausgeschwindigkeit", Settings.Mouse.ToString(), by => Settings.Mouse = by == 0 ? Settings.Mouse % 10 + 1 : Math.Clamp(Settings.Mouse + by, 1, 10)));
        rows.Add(("Grafik", Picture.Name(Picture.Level) + (Settings.Picture == null ? ", Vorschlag" : ""), _ => Settings.Picture = Picture.Level.Next()));
        rows.Add(("Vollbild", DuelMenu.FullScreen ? "an" : "aus", _ => DuelMenu.SwitchFullScreen()));
        rows.Add(("Spiel beenden", "", _ => GetTree().Quit()));
    }

    private void Do(int by)
    {
        rows[row].Do(by);
        if (row is < 2 or 7) return;
        Changed();
        Rows();
    }

    public void Handle(InputEvent e)
    {
        if (e is InputEventMouseMotion && RowAt(GetLocalMousePosition()) is { } over) row = over;
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && RowAt(GetLocalMousePosition()) is { } hit) { row = hit; Do(0); return; }
        if (e is not InputEventKey { Pressed: true } k) return;
        switch (k.PhysicalKeycode)
        {
            case Key.Up or Key.W: row = (row + rows.Count - 1) % rows.Count; break;
            case Key.Down or Key.S: row = (row + 1) % rows.Count; break;
            case Key.Left when row is > 1 and < 7: Do(-1); break;
            case Key.Right when row is > 1 and < 7: Do(1); break;
            case Key.Enter or Key.KpEnter when !k.Echo: Do(0); break;
            case Key.Escape when !k.Echo: Resume(); break;
        }
    }

    private const float Top = 160, High = 40;

    private int? RowAt(Vector2 p)
    {
        int i = (int)Math.Floor((p.Y - Top) / High);
        return i >= 0 && i < rows.Count && Math.Abs(p.X - Size.X / 2) < 360 ? i : null;
    }

    public override void _Process(double delta)
    {
        Size = GetViewportRect().Size;
        if (!Paused) { lineFor -= delta; hints -= delta; }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Fight is not { } s) return;
        Color pale = new(0.94f, 0.92f, 0.96f), gold = new(1f, 0.82f, 0.40f), steel = new(0.46f, 0.78f, 0.96f);
        var middle = Size / 2;

        if (Settings.Bars) DrawBars(s, pale, gold, steel);

        if (lineFor > 0 && !Paused)
            Text(line, new Vector2(middle.X, Size.Y * 0.24f), 26, new Color(gold, (float)Math.Min(1, lineFor * 2.2)), 0.5f);

        if (s.CounterWindow > 0 && !Paused && !s.Over)
            Text("Gegenschlag!", new Vector2(middle.X, Size.Y * 0.30f), 20, new Color(1.0f, 0.92f, 0.55f, (float)Math.Min(1, s.CounterWindow * 3)), 0.5f);

        if (s.Guard.State == DanceState.Staggered && !Paused && !s.Over)
            Text("Jetzt zuschlagen!", new Vector2(middle.X, Size.Y - 88), 22, gold, 0.5f);

        if (!Quiet && !Paused && !s.Over)
        {
            DrawCircle(middle, 3.0f, new Color(0, 0, 0, 0.50f));
            DrawCircle(middle, 1.8f, Locked ? gold : new Color(1, 1, 1, 0.85f));
        }

        if (!Quiet && hints > 0 && !Paused && !s.Over)
        {
            var c = new Color(pale, (float)Math.Min(1, hints));
            Text("WASD umkreisen   Leertaste + Richtung ausweichen   F Tritt/Stoß (im Ausweichen = Tritt-Kombo)", new Vector2(middle.X, Size.Y - 122), 16, c, 0.5f);
            Text("Linksklick Hieb / halten schwer   Rechtsklick Parieren   Tab Fokus   H Balken   Esc Pause", new Vector2(middle.X, Size.Y - 100), 16, c, 0.5f);
        }

        if (s.Over && !Paused)
        {
            Text(s.Won ? "Der Wächter fällt" : "Dein Licht erlischt", new Vector2(middle.X, 150), 34, pale, 0.5f);
            Text("R: noch einmal     Esc: Pause", new Vector2(middle.X, 190), 19, gold, 0.5f);
        }

        if (!Paused) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0.02f, 0.72f));
        Text("Pause — Schwerttanz", new Vector2(middle.X, Top - 34), 30, pale, 0.5f);
        for (int i = 0; i < rows.Count; i++)
        {
            float y = Top + i * High;
            if (i == row) DrawRect(new Rect2(middle.X - 360, y + 1, 720, High - 2), new Color(gold, 0.16f));
            bool two = rows[i].Value != "";
            Text(rows[i].Text, new Vector2(two ? middle.X - 340 : middle.X, y + 27), 20, i == row ? gold : pale, two ? 0 : 0.5f);
            if (two) Text(rows[i].Value, new Vector2(middle.X + 340, y + 27), 20, gold, 1);
        }
        string[] keys =
        {
            "WASD / Pfeile umkreisen     Leertaste + A/D seitlich, S/neutral ducken, W springen     F Tritt / Schubsen (an Wand = Aufprall!)",
            "Im Ausweichen F = Ausweich-Tritt -> Linksklick = Gegenschlag     Rechtsklick Parieren (rechtzeitig = Takt +1)     Tab Fokus"
        };
        for (int i = 0; i < 2; i++) Text(keys[i], new Vector2(middle.X, Top + rows.Count * High + 40 + 24 * i), 15, new Color(0.80f, 0.80f, 0.86f), 0.5f);
    }

    private void DrawBars(DanceFight s, Color pale, Color gold, Color steel)
    {
        // Top-left: Hunter HP + Posture + 3 golden Tempo diamonds (Takt)
        float hx = 28, hy = 26, hw = 270;
        DrawRect(new Rect2(hx, hy, hw, 10), new Color(0, 0, 0, 0.65f));
        DrawRect(new Rect2(hx + 1, hy + 1, (hw - 2) * (float)(s.Hunter.Hp / DanceFight.HunterMaxHp), 8), new Color(0.95f, 0.62f, 0.24f));
        DrawRect(new Rect2(hx, hy + 14, hw * 0.72f, 6), new Color(0, 0, 0, 0.60f));
        DrawRect(new Rect2(hx + 1, hy + 15, (hw * 0.72f - 2) * (float)(s.Hunter.Posture / DanceFight.MaxPosture), 4), new Color(0.92f, 0.86f, 0.72f));

        // 3 Takt diamonds
        for (int i = 0; i < 3; i++)
        {
            var c = new Vector2(hx + hw * 0.78f + i * 20, hy + 17);
            bool lit = i < s.Tempo;
            Vector2[] pts = { c + new Vector2(0, -6.5f), c + new Vector2(6.5f, 0), c + new Vector2(0, 6.5f), c + new Vector2(-6.5f, 0) };
            DrawColoredPolygon(pts, lit ? gold : new Color(0.20f, 0.18f, 0.16f, 0.7f));
        }
        Text(s.Practice ? "Du  (Übung)" : "Du   ·   Takt", new Vector2(hx, hy + 40), 14, new Color(pale, 0.88f), 0);

        // Bottom-centre: Der Wächter HP + Posture (sits cleanly under both fighters' boots)
        float gw = Math.Min(520, Size.X * 0.48f), gx = (Size.X - gw) * 0.5f, gy = Size.Y - 46;
        DrawRect(new Rect2(gx, gy, gw, 11), new Color(0, 0, 0, 0.68f));
        var hpCol = s.PhaseTwo ? new Color(0.98f, 0.54f, 0.22f) : steel;
        DrawRect(new Rect2(gx + 1, gy + 1, (gw - 2) * (float)(s.Guard.Hp / DanceFight.GuardMaxHp), 9), hpCol);
        float pw = gw * 0.84f, px = (Size.X - pw) * 0.5f;
        DrawRect(new Rect2(px, gy + 15, pw, 6), new Color(0, 0, 0, 0.65f));
        var postCol = s.Guard.State == DanceState.Staggered ? gold : new Color(0.98f, 0.86f, 0.54f);
        DrawRect(new Rect2(px + 1, gy + 16, (pw - 2) * (float)(s.Guard.Posture / DanceFight.MaxPosture), 4), postCol);
        Text(s.PhaseTwo ? "Der Wächter  ·  Zweiter Takt" : "Der Wächter", new Vector2(Size.X * 0.5f, gy - 8), 16, new Color(pale, 0.92f), 0.5f);
    }

    private void Text(string s, Vector2 at, int size, Color c, float along)
    {
        at.X -= font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X * along;
        DrawString(font, at + new Vector2(1.5f, 1.5f), s, HorizontalAlignment.Left, -1, size, new Color(0, 0, 0, 0.85f * c.A));
        DrawString(font, at, s, HorizontalAlignment.Left, -1, size, c);
    }
}
