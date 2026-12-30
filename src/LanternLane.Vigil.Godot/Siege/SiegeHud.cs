using Godot;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

public enum SiegeTool { Catapult = 1, Dig = 2, Block = 3 }

/// <summary>
/// Clean German HUD and help overlay for the Castle Siege sandbox (Belagerung).
/// </summary>
public sealed partial class SiegeHud : Control
{
    public SiegeTool ActiveTool { get; set; } = SiegeTool.Catapult;
    public bool ShowStats { get; set; } = true;
    public bool ComputingCut { get; set; }
    public bool ShowHelp { get; set; }
    public bool Quiet { get; set; }

    public uint Seed { get; set; } = 7;
    public int Hits { get; set; }
    public double MoatWater { get; set; }
    public double BreachedVol { get; set; }
    public int CollapsedCount { get; set; }
    public double LastBoolMs { get; set; }
    public int BasinCount { get; set; }

    public event Action<SiegeTool>? ToolSelected;
    public event Action? BreachClicked;
    public event Action? NewValleyClicked;
    public event Action? ResetClicked;
    public event Action? ResumeClicked;
    public event Action? QuitClicked;

    private Font font = null!;
    private double hintFade = 22.0;
    private string toast = "";
    private double toastTime;

    private readonly List<(Rect2 Rect, Action Click)> buttons = new();

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Pass;
        font = ThemeDB.FallbackFont;
    }

    public void Toast(string text, double seconds = 2.4) => (toast, toastTime) = (text, seconds);

    public bool TryClick(Vector2 pos)
    {
        foreach (var (rect, click) in buttons)
        {
            if (rect.HasPoint(pos))
            {
                click();
                return true;
            }
        }
        return false;
    }

    public override void _Process(double delta)
    {
        Size = GetViewportRect().Size;
        if (!ShowHelp) hintFade -= delta;
        toastTime = Math.Max(0.0, toastTime - delta);
        QueueRedraw();
    }

    public override void _Draw()
    {
        buttons.Clear();
        Color bg = new(0.07f, 0.08f, 0.10f, 0.78f);
        Color accent = new(0.95f, 0.76f, 0.34f);
        Color pale = new(0.94f, 0.94f, 0.96f);
        Color dim = new(0.75f, 0.78f, 0.82f);

        if (ShowStats)
        {
            string line = $"Tal #{Seed}  ·  Treffer: {Hits}  ·  Graben: {MoatWater:0} m³  ·  Bruch: {BreachedVol:0.0} m³  ·  Eingestürzt: {CollapsedCount}  ·  Boolean: {LastBoolMs:0} ms";
            float w = font.GetStringSize(line, HorizontalAlignment.Left, -1, 15).X + 28;
            DrawRect(new Rect2(18, 16, w, 30), bg);
            DrawRect(new Rect2(18, 16, 3, 30), accent);
            Text(line, new Vector2(32, 36), 15, pale, 0);

            if (ComputingCut)
            {
                string busy = "Berechne Bruch...";
                float bw = font.GetStringSize(busy, HorizontalAlignment.Left, -1, 14).X + 24;
                DrawRect(new Rect2(18, 52, bw, 24), new Color(0.55f, 0.28f, 0.08f, 0.88f));
                Text(busy, new Vector2(30, 69), 14, new Color(1.0f, 0.92f, 0.70f), 0);
            }
        }

        if (toastTime > 0 && !ShowHelp && !Quiet)
        {
            float a = (float)Math.Min(1.0, toastTime * 1.8);
            Text(toast, new Vector2(Size.X * 0.5f, 84), 22, new Color(accent, a), 0.5f);
        }

        if (Quiet) return;

        // Bottom toolbar: 3 tool buttons + 3 action buttons
        (string Label, bool Active, Action Click)[] items =
        {
            ("[1] Katapult", ActiveTool == SiegeTool.Catapult, () => ToolSelected?.Invoke(SiegeTool.Catapult)),
            ("[2] Graben / Damm", ActiveTool == SiegeTool.Dig, () => ToolSelected?.Invoke(SiegeTool.Dig)),
            ("[3] Steinblock", ActiveTool == SiegeTool.Block, () => ToolSelected?.Invoke(SiegeTool.Block)),
            ("[B] Damm sprengen", false, () => BreachClicked?.Invoke()),
            ("[N] Neues Tal", false, () => NewValleyClicked?.Invoke()),
            ("[R] Neu", false, () => ResetClicked?.Invoke())
        };

        float pad = 10, bh = 36, totalW = -pad;
        float[] widths = new float[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            widths[i] = font.GetStringSize(items[i].Label, HorizontalAlignment.Left, -1, 14).X + 26;
            totalW += widths[i] + pad;
        }
        float x = (Size.X - totalW) * 0.5f;
        float y = Size.Y - 68;
        for (int i = 0; i < items.Length; i++)
        {
            var rect = new Rect2(x, y, widths[i], bh);
            DrawRect(rect, items[i].Active ? new Color(0.24f, 0.20f, 0.12f, 0.92f) : bg);
            if (items[i].Active) DrawRect(new Rect2(rect.Position, new Vector2(rect.Size.X, 3)), accent);
            Text(items[i].Label, new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + 23), 14, items[i].Active ? accent : pale, 0.5f);
            buttons.Add((rect, items[i].Click));
            x += widths[i] + pad;
        }

        if (hintFade > 0 && !ShowHelp)
        {
            float a = (float)Math.Min(1.0, hintFade * 0.7);
            Text("WASD Kamera  ·  Rechtsklick / Q,E drehen  ·  Mausrad Zoom  ·  Shift+Graben = Damm  ·  Leertaste feuern  ·  H Balken  ·  Esc Hilfe",
                new Vector2(Size.X * 0.5f, Size.Y - 14), 14, new Color(dim, a), 0.5f);
        }

        if (!ShowHelp) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0.02f, 0.72f));
        float cx = Size.X * 0.5f, cy = 140;
        Text("Belagerung — Sandkasten", new Vector2(cx, cy), 30, pale, 0.5f);
        string[] lines =
        {
            "1 / Linksklick: Katapult genau dorthin feuern (Mauer bricht exakt, Erde wird gesprengt)",
            "2 / Ziehen: Graben oder Damm durchgraben · Shift + Ziehen: Erde aufschütten",
            "3 / Linksklick: Steinblock setzen (Lücke schließen oder Fluss/Graben stauen)",
            "B: Oberen Damm sprengen (Flutwelle ins Tal) · N: Neues Zufallstal · R: Zurücksetzen",
            "WASD: Kamera bewegen · Rechtsklick ziehen oder Q/E: drehen · Mausrad: Zoom",
            $"Becken laut geometry3Sharp TerrainBasins: {BasinCount}"
        };
        for (int i = 0; i < lines.Length; i++)
            Text(lines[i], new Vector2(cx, cy + 50 + i * 28), 16, pale, 0.5f);

        (string Label, Action Click)[] menuBtns =
        {
            ("Weiter", () => ResumeClicked?.Invoke()),
            ("Zurücksetzen", () => ResetClicked?.Invoke()),
            ("Beenden", () => QuitClicked?.Invoke())
        };
        float mx = cx - 190;
        for (int i = 0; i < menuBtns.Length; i++)
        {
            var r = new Rect2(mx + i * 130, cy + 250, 120, 38);
            DrawRect(r, new Color(0.18f, 0.20f, 0.24f, 0.92f));
            DrawRect(new Rect2(r.Position, new Vector2(r.Size.X, 3)), accent);
            Text(menuBtns[i].Label, new Vector2(r.Position.X + r.Size.X * 0.5f, r.Position.Y + 24), 15, pale, 0.5f);
            buttons.Add((r, menuBtns[i].Click));
        }
    }

    private void Text(string s, Vector2 at, int size, Color c, float along)
    {
        at.X -= font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X * along;
        DrawString(font, at + new Vector2(1.4f, 1.4f), s, HorizontalAlignment.Left, -1, size, new Color(0, 0, 0, 0.85f * c.A));
        DrawString(font, at, s, HorizontalAlignment.Left, -1, size, c);
    }
}
