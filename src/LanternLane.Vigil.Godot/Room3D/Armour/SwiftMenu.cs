using Godot;
using LanternLane.Vigil.Core.Armour;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>What stays from one start of the armour trial to the next.</summary>
public sealed class SwiftSettings
{
    private const string Place = "user://armour_trial.cfg";
    public bool Bars, Turned;
    public int Mouse = 5;
    public PictureLevel? Picture;

    public static SwiftSettings Load()
    {
        var file = new ConfigFile();
        var s = new SwiftSettings();
        if (file.Load(Place) != Error.Ok) return s;
        s.Bars = file.GetValue("trial", "bars", false).AsBool();
        s.Turned = file.GetValue("trial", "turned", false).AsBool();
        s.Mouse = Math.Clamp(file.GetValue("trial", "mouse", 5).AsInt32(), 1, 10);
        s.Picture = PictureLevels.Read(file.GetValue("trial", "picture", "").AsString());
        return s;
    }

    public void Save()
    {
        var file = new ConfigFile();
        file.SetValue("trial", "bars", Bars);
        file.SetValue("trial", "turned", Turned);
        file.SetValue("trial", "mouse", Mouse);
        file.SetValue("trial", "picture", Picture?.ToString().ToLowerInvariant() ?? "");
        file.Save(Place);
    }
}

/// <summary>Everything written on the picture: a small dot where one looks, short lines, bars if wanted, and the pause.</summary>
public sealed partial class SwiftMenu : Control
{
    public required SwiftSettings Settings;
    public required Action Resume, Restart, Changed;
    public ArmourFight? Fight;
    public bool Paused { get; private set; }
    /// <summary>Nothing but the fight, for pictures.</summary>
    public bool Quiet;
    public bool Locked;
    private readonly List<(string Text, string Value, Action<int> Do)> rows = new();
    private int row;
    private Font font = null!;
    private string line = "";
    private double lineFor, hints = 14;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        font = ThemeDB.FallbackFont;
    }

    public void Say(string text, double seconds = 4) => (line, lineFor) = (text, seconds);
    public void Hint(double seconds) => hints = seconds;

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
        rows.Add(("Lebensbalken", Settings.Bars ? "an" : "aus", _ => Settings.Bars = !Settings.Bars));
        rows.Add(("Mausgeschwindigkeit", Settings.Mouse.ToString(), by => Settings.Mouse = by == 0 ? Settings.Mouse % 10 + 1 : Math.Clamp(Settings.Mouse + by, 1, 10)));
        rows.Add(("Maus hoch und runter", Settings.Turned ? "umgekehrt" : "normal", _ => Settings.Turned = !Settings.Turned));
        rows.Add(("Grafik", Picture.Name(Picture.Level) + (Settings.Picture == null ? ", vom Spiel vorgeschlagen" : ""), _ => Settings.Picture = Picture.Level.Next()));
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

    private const float Top = 170, High = 40;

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
        Color pale = new(0.92f, 0.91f, 0.95f), gold = new(1f, 0.80f, 0.42f);
        var middle = Size / 2;
        if (Settings.Bars) Bars(s);
        if (Quiet && !Paused) return;
        if (!s.Over && !Paused)
        {
            DrawCircle(middle, 3.2f, new Color(0, 0, 0, 0.55f));
            DrawCircle(middle, 2.0f, Locked ? gold : new Color(1, 1, 1, 0.85f));
        }
        if (lineFor > 0 && !Paused) Text(line, new Vector2(middle.X, Size.Y - 128), 21, new Color(gold, (float)Math.Min(1, lineFor * 2)), 0.5f);
        if (hints > 0 && !Paused && !s.Over)
        {
            var c = new Color(pale, (float)Math.Min(1, hints));
            Text("WASD laufen     Maus schauen     Linke Maustaste Hieb     E schwerer Schnitt", new Vector2(middle.X, Size.Y - 72), 18, c, 0.5f);
            Text("Leertaste ausweichen     Rechte Maustaste blenden     Tab Blick festhalten     Esc Pause", new Vector2(middle.X, Size.Y - 44), 18, c, 0.5f);
        }
        if (s.Over && !Paused)
        {
            Text(s.Won ? "Die Rüstung ist leer" : "Dein Licht ist aus", new Vector2(middle.X, 150), 34, pale, 0.5f);
            Text("R: noch einmal     Esc: Pause", new Vector2(middle.X, 188), 19, gold, 0.5f);
        }
        if (!Paused) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0.02f, 0.70f));
        Text("Pause", new Vector2(middle.X, Top - 34), 32, pale, 0.5f);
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
            "WASD oder Pfeile laufen     Maus schauen und zielen: Höhe zählt     Linke Maustaste Hieb     E oder vierte Maustaste schwerer Schnitt",
            "Leertaste ausweichen     Rechte Maustaste blenden, kurz bevor er zuschlägt     Tab oder mittlere Maustaste Blick festhalten     R nach dem Ende neu"
        };
        for (int i = 0; i < 2; i++) Text(keys[i], new Vector2(middle.X, Top + rows.Count * High + 44 + 26 * i), 15, new Color(0.78f, 0.78f, 0.84f), 0.5f);
    }

    private void Bars(ArmourFight s)
    {
        void Bar(float x, float share, Color colour, string name)
        {
            DrawRect(new Rect2(x, 30, 360, 10), new Color(0, 0, 0, 0.6f));
            DrawRect(new Rect2(x + 1, 31, 358 * share, 8), colour);
            Text(name, new Vector2(x, 58), 15, new Color(0.85f, 0.85f, 0.9f), 0);
        }
        Bar(30, (float)(s.Hp / ArmourFight.FullHp), new Color(0.95f, 0.65f, 0.28f), "Du");
        Bar(Size.X - 390, (float)s.GuardLeft, new Color(0.40f, 0.75f, 0.95f), "Der Wächter");
    }

    private void Text(string s, Vector2 at, int size, Color c, float along)
    {
        at.X -= font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X * along;
        DrawString(font, at + new Vector2(1.5f, 1.5f), s, HorizontalAlignment.Left, -1, size, new Color(0, 0, 0, 0.85f * c.A));
        DrawString(font, at, s, HorizontalAlignment.Left, -1, size, c);
    }
}
