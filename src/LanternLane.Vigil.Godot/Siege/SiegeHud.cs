using Godot;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

public enum SiegeTool { Catapult = 1, Dig = 2, Block = 3, Staff = 4 }

/// <summary>
/// German medieval-tactical HUD, Attack-on-Titan 3-district capture status strip,
/// dual dam &amp; counter-attack toolbar, and Victory/Defeat overlay for Belagerung.
/// </summary>
public sealed partial class SiegeHud : Control
{
    public SiegeTool ActiveTool { get; set; } = SiegeTool.Catapult;
    public bool ShowStats { get; set; } = true;
    public bool ComputingCut { get; set; }
    public bool ShowHelp { get; set; }
    public bool Quiet { get; set; }

    public uint Seed { get; set; } = 7;
    public SiegePhase Phase { get; set; } = SiegePhase.Build;
    public int WaveNumber { get; set; }
    public int MaxWaves { get; set; } = SiegeWaveDirector.MaxWaves;
    public bool SandboxMode { get; set; }
    public double KeepHp { get; set; } = 100;
    public double KeepMaxHp { get; set; } = 100;
    public double StoneBudget { get; set; } = 180;
    public int AliveEnemies { get; set; }
    public int AliveDefenders { get; set; }
    public int DrownedEnemies { get; set; }
    public int FriendlyFireKills { get; set; }
    public int DefeatedEnemies { get; set; }
    public int Recaptures { get; set; }
    public int Hits { get; set; }
    public double MoatWater { get; set; }
    public double BreachedVol { get; set; }
    public int CollapsedCount { get; set; }
    public double LastBoolMs { get; set; }
    public int BasinCount { get; set; }
    public IReadOnlyList<SiegeDistrict> Districts { get; set; } = Array.Empty<SiegeDistrict>();

    public event Action<SiegeTool>? ToolSelected;
    public event Action? StartWaveClicked;
    public event Action? CounterAttackClicked;
    public event Action? BreachClicked;
    public event Action? MiddleBreachClicked;
    public event Action? SandboxToggled;
    public event Action? NewValleyClicked;
    public event Action? ResetClicked;
    public event Action? ResumeClicked;
    public event Action? QuitClicked;

    private Font font = null!;
    private double hintFade = 24.0;
    private string toast = "";
    private double toastTime;

    private readonly List<(Rect2 Rect, Action Click)> buttons = new();

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Pass;
        font = ThemeDB.FallbackFont;
    }

    public void Toast(string text, double seconds = 2.6) => (toast, toastTime) = (text, seconds);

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
        Color bg = new(0.06f, 0.07f, 0.10f, 0.84f);
        Color accent = new(0.95f, 0.74f, 0.30f);
        Color pale = new(0.95f, 0.94f, 0.92f);
        Color dim = new(0.76f, 0.79f, 0.84f);
        Color hpGood = new(0.28f, 0.74f, 0.34f);
        Color hpWarn = new(0.92f, 0.66f, 0.18f);
        Color hpLow = new(0.86f, 0.24f, 0.18f);
        Color allyBlue = new(0.20f, 0.60f, 0.95f);
        Color contestedAmber = new(0.95f, 0.68f, 0.18f);

        if (ShowStats)
        {
            string phaseTxt = SandboxMode
                ? "Freies Spiel"
                : Phase == SiegePhase.Build
                    ? $"Welle {Math.Min(MaxWaves, WaveNumber + 1)}/{MaxWaves} · Bauen"
                    : Phase == SiegePhase.WaveActive
                        ? $"Welle {WaveNumber}/{MaxWaves} · Angriff"
                        : Phase == SiegePhase.Victory
                            ? "Sieg!"
                            : "Gefallen";
            string stoneTxt = SandboxMode ? "∞" : $"{StoneBudget:0} m³";
            string line = $"{phaseTxt}  ·  Tal #{Seed}  ·  Stein: {stoneTxt}  ·  Graben: {MoatWater:0} m³  ·  Feinde: {AliveEnemies} (ertr. {DrownedEnemies} · FF {FriendlyFireKills})  ·  Wächter: {AliveDefenders}  ·  Bruch: {BreachedVol:0.0} m³  ·  {LastBoolMs:0} ms";
            float w = font.GetStringSize(line, HorizontalAlignment.Left, -1, 13).X + 28;
            DrawRect(new Rect2(14, 12, w, 28), bg);
            DrawRect(new Rect2(14, 12, 3, 28), accent);
            Text(line, new Vector2(26, 31), 13, pale, 0);

            // Attack-on-Titan 3-District capture status strip directly below top bar
            float dx = 14f;
            float dy = 45f;
            foreach (var d in Districts)
            {
                string shortName = d.Id switch { 1 => "I Tal-Bezirk", 2 => "II Terrassenstadt", _ => "III Zitadelle" };
                Color ownerCol = d.Owner switch
                {
                    DistrictOwner.Defender => allyBlue,
                    DistrictOwner.Enemy => hpLow,
                    _ => contestedAmber
                };
                float dw = 152f;
                DrawRect(new Rect2(dx, dy, dw, 22), bg);
                // Control fill mapped from [-1, +1] -> [0, 1]
                float ctrlFrac = (float)Math.Clamp((d.Control + 1.0) * 0.5, 0.0, 1.0);
                DrawRect(new Rect2(dx + 2, dy + 2, (dw - 4) * ctrlFrac, 18), new Color(ownerCol, 0.55f));
                DrawRect(new Rect2(dx, dy, 3, 22), ownerCol);
                string tag = d.Owner == DistrictOwner.Contested ? $"{shortName} !" : shortName;
                Text(tag, new Vector2(dx + dw * 0.5f, dy + 16), 11, pale, 0.5f);
                dx += dw + 6f;
            }

            // Keep HP bar right next to the 3 districts
            float hpFrac = (float)Math.Clamp(KeepHp / Math.Max(1.0, KeepMaxHp), 0.0, 1.0);
            var barRect = new Rect2(dx + 4, dy, 152, 22);
            DrawRect(barRect, bg);
            Color hpCol = hpFrac > 0.55f ? hpGood : hpFrac > 0.28f ? hpWarn : hpLow;
            DrawRect(new Rect2(barRect.Position.X + 2, dy + 2, Math.Max(0, (barRect.Size.X - 4) * hpFrac), 18), hpCol);
            Text($"Burgfried {KeepHp:0}%", new Vector2(barRect.Position.X + barRect.Size.X * 0.5f, dy + 16), 11, pale, 0.5f);

            if (ComputingCut)
            {
                string busy = "Berechne Bruch…";
                float bw = font.GetStringSize(busy, HorizontalAlignment.Left, -1, 12).X + 18;
                DrawRect(new Rect2(barRect.End.X + 8, dy, bw, 22), new Color(0.58f, 0.28f, 0.08f, 0.90f));
                Text(busy, new Vector2(barRect.End.X + 17, dy + 16), 12, new Color(1.0f, 0.92f, 0.70f), 0);
            }
        }

        if (toastTime > 0 && !ShowHelp && !Quiet && Phase != SiegePhase.Victory && Phase != SiegePhase.Defeat)
        {
            float a = (float)Math.Min(1.0, toastTime * 1.7);
            float tw = font.GetStringSize(toast, HorizontalAlignment.Left, -1, 19).X + 34;
            DrawRect(new Rect2(Size.X * 0.5f - tw * 0.5f, 76, tw, 32), new Color(0.06f, 0.07f, 0.10f, 0.76f * a));
            Text(toast, new Vector2(Size.X * 0.5f, 99), 19, new Color(accent, a), 0.5f);
        }

        if (Quiet) return;

        // Prominent right-side Start Wave button during Build phase
        if (Phase == SiegePhase.Build && !SandboxMode && !ShowHelp)
        {
            string waveLabel = $"[Leertaste] Welle {Math.Min(MaxWaves, WaveNumber + 1)} starten";
            float bw = font.GetStringSize(waveLabel, HorizontalAlignment.Left, -1, 14).X + 30;
            var wr = new Rect2(Size.X - bw - 16, 12, bw, 36);
            DrawRect(wr, new Color(0.46f, 0.24f, 0.08f, 0.94f));
            DrawRect(new Rect2(wr.Position, new Vector2(wr.Size.X, 3)), accent);
            Text(waveLabel, new Vector2(wr.Position.X + wr.Size.X * 0.5f, wr.Position.Y + 23), 14, new Color(1.0f, 0.92f, 0.68f), 0.5f);
            buttons.Add((wr, () => StartWaveClicked?.Invoke()));
        }

        // Bottom toolbar
        (string Label, bool Active, Action Click)[] items =
        {
            ("[1] Katapult", ActiveTool == SiegeTool.Catapult, () => ToolSelected?.Invoke(SiegeTool.Catapult)),
            ("[2] Graben", ActiveTool == SiegeTool.Dig, () => ToolSelected?.Invoke(SiegeTool.Dig)),
            ("[3] Mauer", ActiveTool == SiegeTool.Block, () => ToolSelected?.Invoke(SiegeTool.Block)),
            ("[4] Stabwächter", ActiveTool == SiegeTool.Staff, () => ToolSelected?.Invoke(SiegeTool.Staff)),
            ("[5] Gegenangriff!", false, () => CounterAttackClicked?.Invoke()),
            ("[B] Nord-Damm", false, () => BreachClicked?.Invoke()),
            ("[G] Ost-Schleuse", false, () => MiddleBreachClicked?.Invoke()),
            ("[F] Frei", SandboxMode, () => SandboxToggled?.Invoke()),
            ("[N] Neues Tal", false, () => NewValleyClicked?.Invoke())
        };

        float pad = 6, bh = 34, totalW = -pad;
        float[] widths = new float[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            widths[i] = font.GetStringSize(items[i].Label, HorizontalAlignment.Left, -1, 13).X + 18;
            totalW += widths[i] + pad;
        }
        float x = (Size.X - totalW) * 0.5f;
        float y = Size.Y - 62;
        for (int i = 0; i < items.Length; i++)
        {
            var rect = new Rect2(x, y, widths[i], bh);
            DrawRect(rect, items[i].Active ? new Color(0.24f, 0.19f, 0.10f, 0.94f) : bg);
            if (items[i].Active) DrawRect(new Rect2(rect.Position, new Vector2(rect.Size.X, 3)), accent);
            Text(items[i].Label, new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + 22), 13, items[i].Active ? accent : pale, 0.5f);
            buttons.Add((rect, items[i].Click));
            x += widths[i] + pad;
        }

        if (hintFade > 0 && !ShowHelp && Phase != SiegePhase.Victory && Phase != SiegePhase.Defeat)
        {
            float a = (float)Math.Min(1.0, hintFade * 0.65);
            Text("WASD Kamera  ·  F1–F4 Bezirke  ·  Rechtsklick / Q,E drehen  ·  Mausrad Zoom  ·  Shift+Graben = Damm  ·  H Leiste  ·  Esc Hilfe",
                new Vector2(Size.X * 0.5f, Size.Y - 12), 12, new Color(dim, a), 0.5f);
        }

        // Victory / Defeat overlay
        if ((Phase == SiegePhase.Victory || Phase == SiegePhase.Defeat) && !ShowHelp)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0.02f, 0.74f));
            float cx = Size.X * 0.5f, cy = 175;
            bool won = Phase == SiegePhase.Victory;
            Text(won ? "Sieg! Die Zitadelle steht!" : "Niederlage — Die Zitadelle ist gefallen", new Vector2(cx, cy), 32, won ? accent : hpLow, 0.5f);
            string[] stats =
            {
                $"Wellen überstanden: {WaveNumber}/{MaxWaves}  ·  Rückeroberungen: {Recaptures}",
                $"Angreifer besiegt: {DefeatedEnemies}  (ertrunken: {DrownedEnemies} · Friendly Fire: {FriendlyFireKills})",
                $"Mauerbruch gesamt: {BreachedVol:0.0} m³  ·  Eingestürzte Blöcke: {CollapsedCount}",
                $"Burgfried übrig: {KeepHp:0}%"
            };
            for (int i = 0; i < stats.Length; i++)
                Text(stats[i], new Vector2(cx, cy + 56 + i * 28), 16, pale, 0.5f);

            var r1 = new Rect2(cx - 145, cy + 190, 135, 40);
            var r2 = new Rect2(cx + 10, cy + 190, 135, 40);
            DrawRect(r1, new Color(0.24f, 0.19f, 0.10f, 0.94f));
            DrawRect(new Rect2(r1.Position, new Vector2(r1.Size.X, 3)), accent);
            Text("Nochmal", new Vector2(r1.Position.X + r1.Size.X * 0.5f, r1.Position.Y + 26), 16, accent, 0.5f);
            buttons.Add((r1, () => ResetClicked?.Invoke()));
            DrawRect(r2, bg);
            DrawRect(new Rect2(r2.Position, new Vector2(r2.Size.X, 3)), accent);
            Text("Neues Tal", new Vector2(r2.Position.X + r2.Size.X * 0.5f, r2.Position.Y + 26), 16, pale, 0.5f);
            buttons.Add((r2, () => NewValleyClicked?.Invoke()));
            return;
        }

        if (!ShowHelp) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0.02f, 0.76f));
        float hcx = Size.X * 0.5f, hcy = 120;
        Text("Belagerung — 3-Bezirks-Zitadelle", new Vector2(hcx, hcy), 28, pale, 0.5f);
        string[] lines =
        {
            "1 / Linksklick: Doppel-Tribock abfeuern (Mauer, Koloss-Brecher, Katapulte oder Armee)",
            "2 / Ziehen: Graben oder Damm durchgraben · Shift + Ziehen: Erde aufschütten",
            "3 / Linksklick: Steinblock setzen (Bresche schließen / stauen — kostet 12 m³ Stein)",
            "4 / Linksklick: Stabwächter rufen (pariert & wirft Gegner in Kettenstöße oder Klippen hinab)",
            $"5: Gegenangriff! (ruft 4 Wächter & stürmt gefallenen Bezirk — {SiegeWaveDirector.CounterAttackCost:0} m³ Stein)",
            "B: Nord-Damm sprengen (11 m Wasserfall) · G: Ost-Schleuse öffnen (flutet Tal-Bezirk!)",
            "F1–F4: Kamera-Sprünge (Übersicht / I Tal-Bezirk / II Terrassenstadt / III Zitadelle)",
            "Leertaste: Nächste Welle starten · F: Freies Spiel · N: Neues Tal · R: Reset",
            $"Becken laut geometry3Sharp TerrainBasins: {BasinCount}"
        };
        for (int i = 0; i < lines.Length; i++)
            Text(lines[i], new Vector2(hcx, hcy + 44 + i * 24), 14, pale, 0.5f);

        (string Label, Action Click)[] menuBtns =
        {
            ("Weiter", () => ResumeClicked?.Invoke()),
            ("Zurücksetzen", () => ResetClicked?.Invoke()),
            ("Beenden", () => QuitClicked?.Invoke())
        };
        float mx = hcx - 190;
        for (int i = 0; i < menuBtns.Length; i++)
        {
            var r = new Rect2(mx + i * 130, hcy + 275, 120, 38);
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
