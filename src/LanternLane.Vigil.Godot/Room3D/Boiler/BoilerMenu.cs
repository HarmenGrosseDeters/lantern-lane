using Godot;
using LanternLane.Vigil.Core.Boiler;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Minimal overlay and pause menu for the 3D boiler cellar trial. No health bars — state lives in the 3D scene.</summary>
public sealed partial class BoilerMenu : Control
{
    public required Action Resume, Restart, Changed;
    public required Action<BoilerStage> SelectStage;
    public required Func<bool> GetDebug;
    public required Action<bool> SetDebug;
    public BoilerFight? Fight;
    public PictureLevel? SavedPicture;
    public bool Paused { get; private set; }
    public bool Quiet;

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

    public void Say(string text, double seconds = 3.6) => (line, lineFor) = (text, seconds);
    public void ResetHints() => hints = 16;

    public static string StageName(BoilerStage s) => s switch
    {
        BoilerStage.Sandbox => "0: Sandbox (empty cellar)",
        BoilerStage.LightBilliard => "1: Light Billiards & Placed Lantern",
        BoilerStage.ShadowPin => "2: Shadow Pinning",
        _ => "3: Chaos (Moth & Küster)"
    };

    public void Open(bool on)
    {
        Paused = on;
        row = 0;
        if (on) Rows();
    }

    private void Rows()
    {
        rows.Clear();
        var current = Fight?.Stage ?? BoilerStage.LightBilliard;
        rows.Add(("Resume", "", _ => Resume()));
        rows.Add(("Restart stage", "", _ => Restart()));
        rows.Add(("Stage", StageName(current), by =>
        {
            int next = ((int)current + (by == 0 ? 1 : by) + 4) % 4;
            SelectStage((BoilerStage)next);
        }));
        rows.Add(("Rule overlay (H)", GetDebug() ? "on" : "off", _ => SetDebug(!GetDebug())));
        rows.Add(("Graphics", Picture.Level.ToString(), _ =>
        {
            SavedPicture = Picture.Level.Next();
            Changed();
        }));
        rows.Add(("Fullscreen (F11)", DuelMenu.FullScreen ? "on" : "off", _ => DuelMenu.SwitchFullScreen()));
        rows.Add(("Quit", "", _ => GetTree().Quit()));
    }

    private void Do(int by)
    {
        rows[row].Do(by);
        if (Paused) Rows();
    }

    public void Handle(InputEvent e)
    {
        if (e is InputEventMouseMotion && RowAt(GetLocalMousePosition()) is { } over) row = over;
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && RowAt(GetLocalMousePosition()) is { } hit)
        {
            row = hit;
            Do(0);
            return;
        }
        if (e is not InputEventKey { Pressed: true } k) return;
        switch (k.PhysicalKeycode)
        {
            case Key.Up or Key.W: row = (row + rows.Count - 1) % rows.Count; break;
            case Key.Down or Key.S: row = (row + 1) % rows.Count; break;
            case Key.Left when row is >= 2 and <= 5: Do(-1); break;
            case Key.Right when row is >= 2 and <= 5: Do(1); break;
            case Key.Enter or Key.KpEnter when !k.Echo: Do(0); break;
            case Key.Escape when !k.Echo: Resume(); break;
        }
    }

    private const float Top = 165, High = 42;

    private int? RowAt(Vector2 p)
    {
        int i = (int)Math.Floor((p.Y - Top) / High);
        return i >= 0 && i < rows.Count && Math.Abs(p.X - Size.X / 2) < 380 ? i : null;
    }

    public override void _Process(double delta)
    {
        Size = GetViewportRect().Size;
        if (!Paused) { lineFor -= delta; hints -= delta; }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Fight is not { } f) return;
        Color pale = new(0.92f, 0.91f, 0.95f), gold = new(1f, 0.80f, 0.42f);
        var mid = Size / 2;
        if (Quiet && !Paused) return;

        // Subtle stage header in top-left corner
        if (!Paused)
            Text(StageName(f.Stage), new Vector2(24, 34), 17, new Color(pale, 0.65f), 0);

        // Relighting or lantern-out diegetic prompt
        if (!Paused && !f.Over)
        {
            if (f.Relighting)
                Text($"Striking sparks... {f.RelightLeft:0.0}s", new Vector2(mid.X, Size.Y - 120), 22, gold, 0.5f);
            else if (f.LanternPlaced && !f.LanternLit)
                Text("Lantern snuffed — walk to it and press Q", new Vector2(mid.X, Size.Y - 120), 21, new Color(1.0f, 0.55f, 0.35f), 0.5f);
            else if (lineFor > 0)
                Text(line, new Vector2(mid.X, Size.Y - 120), 20, new Color(gold, (float)Math.Min(1, lineFor * 2)), 0.5f);
        }

        if (hints > 0 && !Paused && !f.Over)
        {
            var c = new Color(pale, (float)Math.Min(0.85, hints * 0.5));
            Text("WASD move   LMB slit / sabre   RMB light ring   Space shutter shield & pressure", new Vector2(mid.X, Size.Y - 64), 17, c, 0.5f);
            Text("E plant/pull blade (mirror or pin shadow)   Q drop/throw/pick up lantern   0-3 stages   F2 camera   Esc menu", new Vector2(mid.X, Size.Y - 38), 17, c, 0.5f);
        }

        if (f.Over && !Paused)
        {
            string endTitle = f.Won
                ? (f.Stage == BoilerStage.Chaos ? "The cellar falls quiet" : "The ghost has burned away")
                : "Your lantern died";
            Text(endTitle, new Vector2(mid.X, 150), 34, pale, 0.5f);
            Text("R: retry     0-3: switch stage     Esc: pause", new Vector2(mid.X, 192), 19, gold, 0.5f);
        }

        if (!Paused) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.01f, 0.01f, 0.03f, 0.72f));
        Text("Boiler Cellar — Light Magic Trial", new Vector2(mid.X, Top - 36), 30, pale, 0.5f);
        for (int i = 0; i < rows.Count; i++)
        {
            float y = Top + i * High;
            if (i == row) DrawRect(new Rect2(mid.X - 380, y + 1, 760, High - 2), new Color(gold, 0.16f));
            bool two = rows[i].Value != "";
            Text(rows[i].Text, new Vector2(two ? mid.X - 360 : mid.X, y + 28), 20, i == row ? gold : pale, two ? 0 : 0.5f);
            if (two) Text(rows[i].Value, new Vector2(mid.X + 360, y + 28), 20, gold, 1);
        }
        Text("E = Blade (mirror / pin shadow)   |   Q = Lantern (tap drop, hold throw, walk back to pick up)", new Vector2(mid.X, Size.Y - 56), 16, new Color(pale, 0.75f), 0.5f);
    }

    private void Text(string s, Vector2 at, int size, Color c, float align)
    {
        float w = font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;
        DrawString(font, new Vector2(at.X - w * align, at.Y), s, HorizontalAlignment.Left, -1, size, c);
    }
}
