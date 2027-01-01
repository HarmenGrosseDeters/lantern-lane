using Godot;
using g3;
using gs;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

public enum SiegeTool { Catapult = 1, Dig = 2, Block = 3, Staff = 4 }

/// <summary>
/// German medieval-tactical HUD supporting both modes:
///   - Citadel: 512x512 m 360-degree 3-ring fortress with 5 districts, Boss bar, XP/relics, upgrade draft, and radar.
///   - Toybox:  clean single-screen "Kleine Festung" HUD focused strictly on 4 deep physical verbs.
/// Includes live tipping-direction arrows on stressed towers (MeshMeasurements.MassProperties preview).
/// </summary>
public sealed partial class SiegeHud : Control
{
    public SiegeTool ActiveTool { get; set; } = SiegeTool.Catapult;
    public bool ShowStats { get; set; } = true;
    public bool ComputingCut { get; set; }
    public bool ShowHelp { get; set; }
    public bool ShowDraft { get; set; }
    public bool ShowConfirmNew { get; set; }
    public bool ShowSightlines { get; set; }
    public int HoverTowerId { get; set; } = -1;
    public bool Quiet { get; set; }
    public Camera3D? Cam { get; set; }

    public uint Seed { get; set; } = 7;
    public SiegePhase Phase { get; set; } = SiegePhase.Build;
    public int WaveNumber { get; set; }
    public int MaxWaves { get; set; } = SiegeWaveDirector.MaxWaves;
    public bool SandboxMode { get; set; }
    public double KeepHp { get; set; } = 100;
    public double KeepMaxHp { get; set; } = 100;
    public double StoneBudget { get; set; } = 80;
    public int AliveEnemies { get; set; }
    public int AliveDefenders { get; set; }
    public int DrownedEnemies { get; set; }
    public int FriendlyFireKills { get; set; }
    public int DefeatedEnemies { get; set; }
    public int BossesDefeated { get; set; }
    public int Recaptures { get; set; }
    public double MoatWater { get; set; }
    public double BreachedVol { get; set; }
    public int CollapsedCount { get; set; }
    public double LastBoolMs { get; set; }
    public int BasinCount { get; set; }
    public SiegeSimulation? Sim { get; set; }
    public IReadOnlyList<SiegeDistrict> Districts { get; set; } = Array.Empty<SiegeDistrict>();
    public IReadOnlyList<TerrainContourLine> TerrainContours { get; set; } = Array.Empty<TerrainContourLine>();
    public double FloodContourLevel { get; set; } = 3.2;
    public int SimSpeed { get; set; } = 1;
    public bool IsPaused { get; set; }
    public bool AutoCamera { get; set; } = true;
    public bool IsSlowMo { get; set; }
    public SiegeWorksHud WorksHud { get; } = new();

    public event Action<SiegeTool>? ToolSelected;
    public event Action? StartWaveClicked;
    public event Action? CounterAttackClicked;
    public event Action? BreachClicked;
    public event Action? MiddleBreachClicked;
    public event Action? SandboxToggled;
    public event Action? NewValleyClicked;
    public event Action? ConfirmNewClicked;
    public event Action? CancelConfirmClicked;
    public event Action? ResetClicked;
    public event Action? ResumeClicked;
    public event Action? QuitClicked;
    public event Action<SiegeUpgradeId>? UpgradeChosen;
    public event Action? OpenDraftClicked;
    public event Action? ContinueEndlessClicked;
    public event Action? ToggleSightlinesClicked;
    public event Action? ToggleModeClicked;
    public event Action<SiegeDoctrine>? DoctrineSelected;
    public event Action? CycleFocusClicked;
    public event Action<CommanderPrepOrder>? PrepOrderClicked;
    public event Action<int>? SpeedSelected;
    public event Action? ToggleAutoCamClicked;

    private Font font = null!;
    private double hintFade = 24.0;
    private double pulseClock;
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
            if (rect.HasPoint(pos)) { click(); return true; }
        return false;
    }

    public override void _Process(double delta)
    {
        Size = GetViewportRect().Size;
        pulseClock += delta;
        if (!ShowHelp && !ShowDraft) hintFade -= delta;
        toastTime = Math.Max(0.0, toastTime - delta);
        QueueRedraw();
    }

    public override void _Draw()
    {
        buttons.Clear();
        if (Sim?.Mode == SiegeMode.SiegeWorks && Sim.Works != null)
        {
            WorksHud.Draw(this, font, Size, Sim, SimSpeed, IsSlowMo, buttons);
            if (Sim.Works.Phase is SiegeWorksPhase.Digging or SiegeWorksPhase.Assault)
                DrawMinimap(Sim);
            if (toastTime > 0.0 && !string.IsNullOrEmpty(toast))
            {
                float alpha = (float)Math.Clamp(toastTime, 0.0, 1.0);
                float tw = font.GetStringSize(toast, HorizontalAlignment.Left, -1, 14).X + 28f;
                float tx = (Size.X - tw) * 0.5f;
                float ty = 78f;
                DrawRect(new Rect2(tx, ty, tw, 28f), new Color(0.05f, 0.06f, 0.09f, 0.88f * alpha));
                DrawRect(new Rect2(tx, ty, tw, 28f), new Color(0.95f, 0.74f, 0.30f, 0.75f * alpha), false, 1.2f);
                Text(toast, new Vector2(Size.X * 0.5f, ty + 19f), 14, new Color(0.96f, 0.94f, 0.90f, alpha), 0.5f);
            }
            if (ShowConfirmNew)
            {
                buttons.Clear();
                DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.02f, 0.03f, 0.06f, 0.72f));
                float cx = Size.X * 0.5f, cy = Size.Y * 0.5f - 60f;
                var panel = new Rect2(cx - 220f, cy - 28f, 440f, 152f);
                DrawRect(panel, new Color(0.08f, 0.09f, 0.13f, 0.96f));
                DrawRect(panel, new Color(0.95f, 0.74f, 0.30f, 0.80f), false, 2.0f);
                Text("Neues Schanzwerk starten?", new Vector2(cx, cy + 12f), 22, new Color(0.95f, 0.74f, 0.30f), 0.5f);
                Text("Der aktuelle Fortschritt dieser Belagerung geht verloren.", new Vector2(cx, cy + 44f), 13, new Color(0.76f, 0.79f, 0.84f), 0.5f);
                DrawModalButtonRow(new List<(string, Action)>
                {
                    ("Ja, neu starten", () => ConfirmNewClicked?.Invoke()),
                    ("Abbrechen", () => CancelConfirmClicked?.Invoke())
                }, cx, cy + 72f);
            }
            if (ShowHelp)
            {
                buttons.Clear();
                DrawRect(new Rect2(Vector2.Zero, Size), new Color(0f, 0f, 0.02f, 0.78f));
                float whcx = Size.X * 0.5f, whcy = 104f;
                Color paleCol = new(0.95f, 0.94f, 0.92f);
                Color dimCol = new(0.76f, 0.79f, 0.84f);
                Color goldCol = new(0.95f, 0.74f, 0.30f);
                Text("Belagerung Schanzwerk — ohne Zeitlimit", new Vector2(whcx, whcy), 26, goldCol, 0.5f);
                string[] helpLines =
                {
                    "Feindliche Annäherungsgräben graben sich physisch auf den Ringgraben zu — es gibt keine Uhr und keinen Countdown.",
                    "Während der Schanzarbeiten: Gegenwerke nutzen (Fluten, Gegenmine, Ausfall), um Gräben und Boss-Maschinen zu stoppen.",
                    "Bei einer Krise pausiert das Gefecht: Befehl [1] oder [2] wählen — oder oben an den Kastellan übergeben.",
                    "Nach jedem abgewehrten Sturm erscheint der Herold zur Unterhandlung: Tribut/Ablehnen/Tausch, Kartenwahl, Bauplätze.",
                    "Sieg: Feindwille fällt auf Null (sichtbar an Bannern, Lagern & Deserteuren). Niederlage: Bergfried oder Moral fällt.",
                    "[1] / [2] / [4]: Spieltempo   ·   WASD / Q / E / Rechtsklick: Kamera   ·   [V]: Sichtlinien   ·   [M]: Modus   ·   [N]: Neu"
                };
                for (int i = 0; i < helpLines.Length; i++)
                    Text(helpLines[i], new Vector2(whcx, whcy + 56f + i * 36f), 14, i == helpLines.Length - 1 ? paleCol : dimCol, 0.5f);
                DrawModalButtonRow(new List<(string, Action)>
                {
                    ("Weiter (Esc)", () => ResumeClicked?.Invoke())
                }, whcx, whcy + 56f + helpLines.Length * 36f + 24f);
            }
            return;
        }

        bool isToybox = Sim?.Mode == SiegeMode.Toybox;
        bool isCommander = Sim?.Mode == SiegeMode.Commander;
        Color bg = new(0.05f, 0.06f, 0.09f, 0.84f);
        Color accent = new(0.95f, 0.74f, 0.30f);
        Color pale = new(0.95f, 0.94f, 0.92f);
        Color dim = new(0.76f, 0.79f, 0.84f);
        Color hpGood = new(0.28f, 0.74f, 0.34f);
        Color hpWarn = new(0.92f, 0.66f, 0.18f);
        Color hpLow = new(0.86f, 0.20f, 0.18f);
        Color allyBlue = new(0.20f, 0.60f, 0.95f);
        Color outpostTeal = new(0.22f, 0.74f, 0.68f);
        Color contestedAmber = new(0.95f, 0.68f, 0.18f);
        Color xpGold = new(0.98f, 0.82f, 0.24f);
        var prog = Sim?.Waves.Progression;
        bool isEndless = Sim?.Waves.EndlessMode == true;

        if (ShowStats)
        {
            string waveTag = isEndless ? $"Welle {WaveNumber}" : $"Welle {WaveNumber}/{MaxWaves}";
            string nextTag = isEndless ? $"Welle {WaveNumber + 1}" : $"Welle {Math.Min(MaxWaves, WaveNumber + 1)}/{MaxWaves}";
            string phaseTxt = SandboxMode
                ? "Freies Spiel"
                : Phase == SiegePhase.Build
                    ? (isCommander ? $"{nextTag} · Vorbereitung" : $"{nextTag} · Bauen")
                    : Phase == SiegePhase.WaveActive
                        ? (isCommander ? $"{waveTag} · Auto-Gefecht{(IsPaused ? " (PAUSE)" : SimSpeed > 1 ? $" ({SimSpeed}×)" : "")}" : $"{waveTag} · Angriff")
                        : Phase == SiegePhase.Victory
                            ? "Sieg!"
                            : "Gefallen";
            string stoneTxt = SandboxMode
                ? "∞"
                : isCommander && Sim != null
                    ? $"{StoneBudget:0} m³ (Res. {SiegeCommander.StoneReserve(Sim.Commander.Doctrine):0})"
                    : $"{StoneBudget:0} m³";
            string modePrefix = isCommander ? "Großbelagerung Auto  ·  " : isToybox ? "Kleine Festung  ·  " : "";
            string enemyLabel = isToybox ? "Bedrohungen" : "Feinde";
            string guardPart = isCommander ? $"  ·  Wächter: {AliveDefenders}" : "";
            string line = $"{modePrefix}{phaseTxt}  ·  Stein: {stoneTxt}{guardPart}  ·  {enemyLabel}: {AliveEnemies}";
            float w = font.GetStringSize(line, HorizontalAlignment.Left, -1, 13).X + 28;
            DrawRect(new Rect2(14, 10, w, 26), bg);
            DrawRect(new Rect2(14, 10, 3, 26), accent);
            Text(line, new Vector2(26, 28), 13, pale, 0);

            // Keep HP bar right next to Row 1 stats
            float hpFrac = (float)Math.Clamp(KeepHp / Math.Max(1.0, KeepMaxHp), 0.0, 1.0);
            var barRect = new Rect2(14 + w + 8, 10, 136, 26);
            DrawRect(barRect, bg);
            DrawRect(new Rect2(barRect.Position.X + 2, 12, Math.Max(0, (barRect.Size.X - 4) * hpFrac), 22), hpFrac > 0.55f ? hpGood : hpFrac > 0.28f ? hpWarn : hpLow);
            Text($"Burgfried {KeepHp:0}%", new Vector2(barRect.Position.X + barRect.Size.X * 0.5f, 28), 12, pale, 0.5f);

            if (!isToybox)
            {
                // Row 1: 5 Inner Citadel Districts (I-V) + Reservoir charge gauges in Commander mode
                float dx = 14f, dy = 42f;
                foreach (var d in Districts)
                {
                    if (d.IsOutpost) continue;
                    string shortName = d.Id switch { 1 => "I Nord·Stein", 2 => "II Ost·Pumpe", 3 => "III Süd·Dojo", 4 => "IV West·Guss", _ => "V Zitadelle" };
                    Color ownerCol = d.Owner switch { DistrictOwner.Defender => allyBlue, DistrictOwner.Enemy => hpLow, _ => contestedAmber };
                    float dw = 104f;
                    DrawRect(new Rect2(dx, dy, dw, 14), new Color(0.05f, 0.06f, 0.09f, 0.48f));
                    float ctrlFrac = (float)Math.Clamp((d.Control + 1.0) * 0.5, 0.0, 1.0);
                    DrawRect(new Rect2(dx, dy + 11, dw * ctrlFrac, 3), new Color(ownerCol, 0.90f));
                    Text(d.Owner == DistrictOwner.Contested ? $"{shortName}!" : shortName, new Vector2(dx + dw * 0.5f, dy + 10), 10, new Color(ownerCol == allyBlue ? pale : ownerCol, 0.95f), 0.5f);
                    dx += dw + 8f;
                }

                if (isCommander && Sim != null)
                {
                    // Row 2: 4 Foreland Outposts (VI-IX) + NW/SO Highland Reservoir head indicators
                    float ox = 14f, oy = 60f;
                    foreach (var d in Districts)
                    {
                        if (!d.IsOutpost) continue;
                        string shortName = d.Id switch
                        {
                            6 => "VI Nord·Sägewerk",
                            7 => "VII Ost·Wehrbrücke",
                            8 => "VIII Süd·Wachturm",
                            _ => "IX West·Vorwerk"
                        };
                        Color ownerCol = d.Owner switch { DistrictOwner.Defender => outpostTeal, DistrictOwner.Enemy => hpLow, _ => contestedAmber };
                        float dw = 114f;
                        DrawRect(new Rect2(ox, oy, dw, 14), new Color(0.05f, 0.06f, 0.09f, 0.52f));
                        float ctrlFrac = (float)Math.Clamp((d.Control + 1.0) * 0.5, 0.0, 1.0);
                        DrawRect(new Rect2(ox, oy + 11, dw * ctrlFrac, 3), new Color(ownerCol, 0.92f));
                        Text(d.Owner == DistrictOwner.Contested ? $"{shortName}!" : shortName, new Vector2(ox + dw * 0.5f, oy + 10), 10, new Color(ownerCol == outpostTeal ? pale : ownerCol, 0.95f), 0.5f);
                        ox += dw + 8f;
                    }

                    double nwCharge = Sim.Water.ReservoirChargeFraction(true);
                    double seCharge = Sim.Water.ReservoirChargeFraction(false);
                    foreach (var (rLabel, frac, open) in new[] { ("NW-Stau", nwCharge, Sim.NwDamBreached), ("SO-Stau", seCharge, Sim.SeDamBreached) })
                    {
                        float rw = 82f;
                        DrawRect(new Rect2(ox, oy, rw, 14), new Color(0.05f, 0.07f, 0.11f, 0.58f));
                        Color wCol = open ? new Color(0.28f, 0.84f, 1.0f) : new Color(0.20f, 0.54f, 0.82f);
                        DrawRect(new Rect2(ox, oy + 11, rw * (float)frac, 3), wCol);
                        Text($"{rLabel} {frac * 100.0:0}%{(open ? "↑" : "")}", new Vector2(ox + rw * 0.5f, oy + 10), 10, open ? wCol : dim, 0.5f);
                        ox += rw + 6f;
                    }
                }

                // Level & XP Progress Bar + Boss Relic Badges
                if (prog != null)
                {
                    float lx = 14f, ly = isCommander ? 80f : 61f, lw = 210f;
                    DrawRect(new Rect2(lx, ly, lw, 18), bg);
                    float xpFrac = (float)Math.Clamp((double)prog.Xp / Math.Max(1, prog.XpToNextLevel), 0.0, 1.0);
                    DrawRect(new Rect2(lx + 2, ly + 2, (lw - 4) * xpFrac, 14), new Color(xpGold, 0.78f));
                    DrawRect(new Rect2(lx, ly, 3, 18), xpGold);
                    Text($"Stufe {prog.Level}  ·  XP {prog.Xp}/{prog.XpToNextLevel}", new Vector2(lx + lw * 0.5f, ly + 13), 10, pale, 0.5f);

                    float rx = 14f, ry = isCommander ? 102f : 83f;
                    if (prog.Relics.ColossusCounterweight)
                    {
                        DrawRect(new Rect2(rx, ry, 92, 18), new Color(0.28f, 0.16f, 0.08f, 0.90f));
                        DrawRect(new Rect2(rx, ry, 3, 18), accent);
                        Text("Gegengewicht", new Vector2(rx + 48, ry + 13), 10, accent, 0.5f);
                        rx += 97f;
                    }
                    if (prog.Relics.StolenWarhorn)
                    {
                        DrawRect(new Rect2(rx, ry, 78, 18), new Color(0.28f, 0.16f, 0.08f, 0.90f));
                        DrawRect(new Rect2(rx, ry, 3, 18), accent);
                        Text("Kriegshorn", new Vector2(rx + 40, ry + 13), 10, accent, 0.5f);
                        rx += 83f;
                    }
                    if (prog.Relics.TitanHeart)
                    {
                        DrawRect(new Rect2(rx, ry, 82, 18), new Color(0.08f, 0.22f, 0.28f, 0.90f));
                        DrawRect(new Rect2(rx, ry, 3, 18), new Color(0.32f, 0.92f, 1.0f));
                        Text("Titanenherz", new Vector2(rx + 42, ry + 13), 10, new Color(0.55f, 0.96f, 1.0f), 0.5f);
                    }
                }
            }

            // Giant Crimson/Gold Boss HP Bar whenever a Boss is active
            var boss = Sim?.Waves.ActiveBoss;
            if (boss != null)
            {
                bool exposed = boss.ExposedTimer > 0.0;
                float flash = exposed ? 0.65f + 0.35f * (float)Math.Abs(Math.Sin(pulseClock * 9.0)) : 1.0f;
                float bw = 430f, bossH = 24f;
                float bx = Size.X * 0.5f - bw * 0.5f, by = isToybox ? 44f : isCommander ? 82f : 64f;
                DrawRect(new Rect2(bx, by, bw, bossH), new Color(0.08f, 0.02f, 0.02f, 0.90f));
                float bFrac = (float)Math.Clamp(boss.Hp / Math.Max(1.0, boss.MaxHp), 0.0, 1.0);
                Color barCol = exposed ? new Color(0.84f, 0.60f, 0.08f, flash) : new Color(0.86f, 0.16f, 0.14f, 0.95f);
                DrawRect(new Rect2(bx + 2, by + 2, (bw - 4) * bFrac, bossH - 4), barCol);
                DrawRect(new Rect2(bx, by, bw, 2), exposed ? xpGold : new Color(1.0f, 0.62f, 0.20f, 0.90f));
                string tag = exposed ? " [VERWUNDBAR ×2.5!]" : "";
                Text($"BOSS: {SiegeWaveDirector.BossName(boss.Kind)}  ({boss.Hp:0}/{boss.MaxHp:0}){tag}", new Vector2(Size.X * 0.5f, by + 17), 12, pale, 0.5f);
            }

            if (Sim != null && Cam != null && !ShowHelp && !ShowDraft && !ShowConfirmNew && Phase != SiegePhase.Victory && Phase != SiegePhase.Defeat)
            {
                DrawTowerTipArrows(Sim, hasMinimap: !isToybox);
                if (!isToybox)
                    DrawDangerMarkers(Sim);
            }

            if (Sim?.Waves.CitadelUnderThreat == true && Phase != SiegePhase.Victory && Phase != SiegePhase.Defeat && !ShowHelp && !ShowDraft && !ShowConfirmNew)
            {
                float flash = 0.62f + 0.38f * (float)Math.Abs(Math.Sin(pulseClock * 9.5));
                Color alarmRed = new(0.98f, 0.14f, 0.12f, flash);
                DrawRect(new Rect2(0, 0, Size.X, Size.Y), new Color(0.98f, 0.14f, 0.12f, flash * 0.45f), false, 6.0f);
                float aw = 470f, ah = 38f;
                float ax = Size.X * 0.5f - aw * 0.5f, ay = boss != null ? (isCommander ? 112f : 94f) : (isCommander ? 82f : 64f);
                DrawRect(new Rect2(ax, ay, aw, ah), new Color(0.28f, 0.02f, 0.02f, 0.94f));
                DrawRect(new Rect2(ax, ay, aw, ah), alarmRed, false, 2.2f);
                float cFrac = (float)Math.Clamp((Sim.Waves.CitadelControl + 0.45) / 1.45, 0.0, 1.0);
                DrawRect(new Rect2(ax + 6, ay + ah - 8, (aw - 12) * cFrac, 5), new Color(1.0f, 0.78f, 0.24f, 0.92f));
                Text($"ALARM! FEINDE IN DER ZITADELLE! ({Sim.Waves.CitadelEnemiesInside})", new Vector2(Size.X * 0.5f, ay + 21f), 16, new Color(1.0f, 0.92f, 0.88f), 0.5f);
            }

            if (Sim != null && !isToybox)
                DrawMinimap(Sim);
        }

        if (toastTime > 0 && !ShowHelp && !ShowDraft && !ShowConfirmNew && !Quiet && Phase != SiegePhase.Victory && Phase != SiegePhase.Defeat)
        {
            float a = (float)Math.Min(1.0, toastTime * 1.7);
            float tw = font.GetStringSize(toast, HorizontalAlignment.Left, -1, 18).X + 32;
            float ty = isToybox ? 78f : isCommander ? 118f : 100f;
            DrawRect(new Rect2(Size.X * 0.5f - tw * 0.5f, ty, tw, 30), new Color(0.06f, 0.07f, 0.10f, 0.78f * a));
            Text(toast, new Vector2(Size.X * 0.5f, ty + 21), 18, new Color(accent, a), 0.5f);
        }

        if (Quiet) return;

        // Top-right action buttons: Start Wave + Pulsing Upgrade Draft button
        float trY = 10f;
        if (Phase == SiegePhase.Build && !SandboxMode && !ShowHelp && !ShowDraft && !ShowConfirmNew)
        {
            string waveLabel = isEndless ? $"[Leertaste] Welle {WaveNumber + 1} starten" : $"[Leertaste] Welle {Math.Min(MaxWaves, WaveNumber + 1)} starten";
            float bw = font.GetStringSize(waveLabel, HorizontalAlignment.Left, -1, 14).X + 28;
            var wr = new Rect2(Size.X - bw - 16, trY, bw, 34);
            DrawRect(wr, new Color(0.46f, 0.24f, 0.08f, 0.94f));
            DrawRect(new Rect2(wr.Position, new Vector2(wr.Size.X, 3)), accent);
            Text(waveLabel, new Vector2(wr.Position.X + wr.Size.X * 0.5f, wr.Position.Y + 22), 14, new Color(1.0f, 0.92f, 0.68f), 0.5f);
            buttons.Add((wr, () => StartWaveClicked?.Invoke()));
            trY += 40f;
        }
        if (!isToybox && prog != null && prog.PendingDrafts > 0 && !ShowHelp && !ShowDraft && !ShowConfirmNew)
        {
            float pulse = 0.72f + 0.28f * (float)Math.Abs(Math.Sin(pulseClock * 5.0));
            string upLabel = $"[U] Aufstieg! Upgrade ({prog.PendingDrafts})";
            float uw = font.GetStringSize(upLabel, HorizontalAlignment.Left, -1, 14).X + 28;
            var ur = new Rect2(Size.X - uw - 16, trY, uw, 34);
            DrawRect(ur, new Color(0.32f, 0.26f, 0.06f, 0.96f));
            DrawRect(ur, new Color(xpGold, pulse), false, 2.0f);
            Text(upLabel, new Vector2(ur.Position.X + ur.Size.X * 0.5f, ur.Position.Y + 22), 14, xpGold, 0.5f);
            buttons.Add((ur, () => OpenDraftClicked?.Invoke()));
        }

        if (isCommander && Sim != null)
        {
            DrawCommanderHud(Sim, bg, accent, pale, dim, xpGold);
        }
        else
        {
            // Bottom toolbar: 4 physical verbs in Toybox, full toolkit in Citadel
            bool canReseal = isToybox || prog?.CanResealDams(Sim?.Waves.HasDistrictPerk(DistrictPerk.Waterworks) == true) == true;
            bool freeHorn = !isToybox && prog?.Relics.StolenWarhorn == true && prog.FreeCounterAttackReady;
            string nwLabel = Sim?.NwDamBreached == true && canReseal ? "[B] NW-Schleuse" : "[B] NW-Damm";
            string seLabel = Sim?.SeDamBreached == true && canReseal ? "[G] SO-Schleuse" : "[G] SO-Damm";
            string caLabel = freeHorn ? "[5] Gegenangriff (FREI!)" : $"[5] Gegenangriff ({prog?.CounterAttackCost ?? 150:0})";

            bool reloading = Sim != null && !Sim.CanFireTrebuchet;
            float reloadLeft = reloading ? (float)Sim!.TrebuchetReloadRemaining : 0f;
            float reloadFrac = reloading ? (float)Math.Clamp(1.0 - Sim!.TrebuchetReloadRemaining / SiegeSimulation.TrebuchetReloadSeconds, 0.0, 1.0) : 1f;
            string trebLabel = reloading ? $"[1] Tribock ({reloadLeft:0.0}s)" : "[1] Tribock";

            (string Label, bool Active, Action Click)[] items = isToybox
                ? new (string, bool, Action)[]
                {
                    (reloading ? $"[1] Kerben ({reloadLeft:0.0}s)" : "[1] Kerben & Kippen", ActiveTool == SiegeTool.Catapult, () => ToolSelected?.Invoke(SiegeTool.Catapult)),
                    ("[2] Flut & Graben", ActiveTool == SiegeTool.Dig, () => ToolSelected?.Invoke(SiegeTool.Dig)),
                    ("[3] Strebepfeiler (18/28)", ActiveTool == SiegeTool.Block, () => ToolSelected?.Invoke(SiegeTool.Block)),
                    ("[V] Sichtlinie", ShowSightlines, () => ToggleSightlinesClicked?.Invoke()),
                    (nwLabel, false, () => BreachClicked?.Invoke()),
                    (seLabel, false, () => MiddleBreachClicked?.Invoke()),
                    ("[M] Auto-Burg", false, () => ToggleModeClicked?.Invoke()),
                    ("[N] Neu", false, () => NewValleyClicked?.Invoke())
                }
                : new (string, bool, Action)[]
                {
                    (trebLabel, ActiveTool == SiegeTool.Catapult, () => ToolSelected?.Invoke(SiegeTool.Catapult)),
                    ("[2] Graben", ActiveTool == SiegeTool.Dig, () => ToolSelected?.Invoke(SiegeTool.Dig)),
                    ($"[3] Mauer ({prog?.BlockStoneCost ?? 20:0})", ActiveTool == SiegeTool.Block, () => ToolSelected?.Invoke(SiegeTool.Block)),
                    ($"[4] Wächter ({SiegeWaveDirector.StaffDefenderCost:0})", ActiveTool == SiegeTool.Staff, () => ToolSelected?.Invoke(SiegeTool.Staff)),
                    (caLabel, freeHorn, () => CounterAttackClicked?.Invoke()),
                    ("[V] Sicht", ShowSightlines, () => ToggleSightlinesClicked?.Invoke()),
                    (nwLabel, false, () => BreachClicked?.Invoke()),
                    (seLabel, false, () => MiddleBreachClicked?.Invoke()),
                    ("[M] Klein", false, () => ToggleModeClicked?.Invoke()),
                    ("[F] Frei", SandboxMode, () => SandboxToggled?.Invoke()),
                    ("[N] Neu", false, () => NewValleyClicked?.Invoke())
                };

            float pad = 6, bh = 34, totalW = -pad;
            float[] widths = new float[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                widths[i] = font.GetStringSize(items[i].Label, HorizontalAlignment.Left, -1, 12).X + 16;
                totalW += widths[i] + pad;
            }
            float x = (Size.X - totalW) * 0.5f, y = Size.Y - 60;
            if (reloading)
            {
                float rw = 190f, rh = 18f;
                float rx = Size.X * 0.5f - rw * 0.5f, ry = y - 26f;
                DrawRect(new Rect2(rx, ry, rw, rh), new Color(0.06f, 0.07f, 0.10f, 0.86f));
                DrawRect(new Rect2(rx + 2, ry + 2, (rw - 4) * reloadFrac, rh - 4), new Color(accent, 0.88f));
                DrawRect(new Rect2(rx, ry, rw, rh), new Color(accent, 0.45f), false, 1.0f);
                Text($"Tribock lädt: {reloadLeft:0.0} s", new Vector2(Size.X * 0.5f, ry + 13f), 11, pale, 0.5f);
            }
            for (int i = 0; i < items.Length; i++)
            {
                var rect = new Rect2(x, y, widths[i], bh);
                DrawRect(rect, items[i].Active ? new Color(0.24f, 0.19f, 0.10f, 0.94f) : bg);
                if (items[i].Active) DrawRect(new Rect2(rect.Position, new Vector2(rect.Size.X, 3)), accent);
                if (i == 0 && reloading)
                    DrawRect(new Rect2(rect.Position.X, rect.Position.Y + rect.Size.Y - 4, rect.Size.X * reloadFrac, 4), new Color(accent, 0.90f));
                Color lblCol = (i == 0 && reloading) ? dim : (items[i].Active ? accent : pale);
                Text(items[i].Label, new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + 22), 12, lblCol, 0.5f);
                buttons.Add((rect, items[i].Click));
                x += widths[i] + pad;
            }
        }

        if (hintFade > 0 && !ShowHelp && !ShowDraft && !ShowConfirmNew && Phase != SiegePhase.Victory && Phase != SiegePhase.Defeat)
        {
            float a = (float)Math.Min(1.0, hintFade * 0.65);
            string hint = isCommander
                ? "[1–4] Doktrin  ·  [Tab] Sektor-Fokus  ·  [Q/E/T] Erlasse vor der Welle  ·  [Leertaste] Start/Pause  ·  [C] Auto-Kamera  ·  Esc Hilfe"
                : isToybox
                    ? "Shift+[3] Basalt-Pfeiler (28 m³)  ·  [V] Sichtlinien  ·  [B/G] Schleusen auf/zu  ·  Rechtsklick/Q,E drehen  ·  [M] Großbelagerung Auto  ·  Esc Hilfe"
                    : "WASD Kamera  ·  F1–F5 Übersicht/Flanken  ·  V Sichtlinien  ·  M Kleine Festung  ·  U Upgrades  ·  Rechtsklick/Q,E drehen  ·  Esc Hilfe";
            Text(hint, new Vector2(Size.X * 0.5f, Size.Y - 10), 12, new Color(dim, a), 0.5f);
        }

        // Confirmation dialog for [N] Neu
        if (ShowConfirmNew)
        {
            buttons.Clear();
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.02f, 0.03f, 0.06f, 0.72f));
            float cx = Size.X * 0.5f, cy = Size.Y * 0.5f - 60f;
            var panel = new Rect2(cx - 220f, cy - 28f, 440f, 152f);
            DrawRect(panel, new Color(0.08f, 0.09f, 0.13f, 0.96f));
            DrawRect(panel, new Color(accent, 0.80f), false, 2.0f);
            Text("Neues Tal starten?", new Vector2(cx, cy + 12f), 24, accent, 0.5f);
            Text("Der aktuelle Fortschritt dieser Belagerung geht verloren.", new Vector2(cx, cy + 44f), 13, dim, 0.5f);
            DrawModalButtonRow(new List<(string, Action)>
            {
                ("Ja, neues Tal", () => ConfirmNewClicked?.Invoke()),
                ("Abbrechen", () => CancelConfirmClicked?.Invoke())
            }, cx, cy + 72f);
            return;
        }

        // 3-Card Citadel Council Upgrade Draft Modal
        if (!isToybox && ShowDraft && prog != null && prog.CurrentChoices.Count > 0)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.02f, 0.03f, 0.06f, 0.76f));
            float cx = Size.X * 0.5f;
            float topY = Size.Y * 0.5f - 150f;
            Text("Rat der Zitadelle — Wähle ein Upgrade", new Vector2(cx, topY), 28, xpGold, 0.5f);
            Text($"Stufe {prog.Level}  ·  Ausstehende Wahlen: {prog.PendingDrafts}  ·  Taste [1] / [2] / [3] oder Klick", new Vector2(cx, topY + 28), 14, dim, 0.5f);

            float cardW = 260f, cardH = 190f, gap = 22f;
            float rowW = prog.CurrentChoices.Count * cardW + (prog.CurrentChoices.Count - 1) * gap;
            float startX = cx - rowW * 0.5f;
            float cardY = topY + 52f;
            for (int i = 0; i < prog.CurrentChoices.Count; i++)
            {
                var card = prog.CurrentChoices[i];
                int curRank = prog.Rank(card.Id);
                var rect = new Rect2(startX + i * (cardW + gap), cardY, cardW, cardH);
                DrawRect(rect, new Color(0.09f, 0.11f, 0.16f, 0.96f));
                DrawRect(rect, new Color(accent, 0.78f), false, 2.0f);
                DrawRect(new Rect2(rect.Position, new Vector2(cardW, 5)), accent);

                Text($"[{i + 1}]  {card.Category.ToUpperInvariant()}", new Vector2(rect.Position.X + cardW * 0.5f, rect.Position.Y + 28), 12, accent, 0.5f);
                Text(card.Title, new Vector2(rect.Position.X + cardW * 0.5f, rect.Position.Y + 62), 20, pale, 0.5f);
                TextWrapped(card.Subtitle, new Vector2(rect.Position.X + 18, rect.Position.Y + 100), cardW - 36, 14, dim);
                Text($"Rang {curRank}/{SiegeProgression.MaxUpgradeRank}  →  {Math.Min(SiegeProgression.MaxUpgradeRank, curRank + 1)}/{SiegeProgression.MaxUpgradeRank}",
                    new Vector2(rect.Position.X + cardW * 0.5f, rect.Position.Y + cardH - 22), 12, xpGold, 0.5f);

                var id = card.Id;
                buttons.Add((rect, () => UpgradeChosen?.Invoke(id)));
            }
            return;
        }

        if ((Phase == SiegePhase.Victory || Phase == SiegePhase.Defeat) && !ShowHelp)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0.02f, 0.74f));
            float cx = Size.X * 0.5f, cy = 152;
            bool won = Phase == SiegePhase.Victory;
            string winTitle = isCommander ? "Sieg! Die Großzitadelle & das Vorland stehen!" : isToybox ? "Sieg! Die kleine Festung steht!" : "Sieg! Die 360°-Zitadelle steht!";
            Text(won ? winTitle : "Niederlage — Die Festung ist gefallen", new Vector2(cx, cy), 32, won ? accent : hpLow, 0.5f);
            string[] stats = isCommander
                ? new[]
                {
                    $"Wellen: {WaveNumber}{(isEndless ? " (Endlos)" : $"/{MaxWaves}")}  ·  Bosse besiegt: {BossesDefeated}  ·  Doktrin: {SiegeCommander.DoctrineTitle(Sim?.Commander.Doctrine ?? SiegeDoctrine.Balanced)}",
                    $"Angreifer besiegt: {DefeatedEnemies}  (Tribock: {Sim?.Waves.TrebuchetKills ?? 0} · Schützen: {Sim?.Waves.ArcherKills ?? 0} · Wächter: {Sim?.Waves.DefenderMeleeKills ?? 0} · Flut: {DrownedEnemies} · Einsturz: {Sim?.Waves.TotalCrushKills ?? 0})",
                    $"Mauerbruch: {BreachedVol:0} m³  ·  Auto-Pfeiler: {Sim?.Commander.AutoBlocksPlaced ?? 0}  ·  Schleusen-Zyklen: {Sim?.Commander.SluiceCycles ?? 0}  ·  Burgfried: {KeepHp:0}%"
                }
                : new[]
                {
                    $"Wellen: {WaveNumber}{(isEndless ? " (Endlos)" : $"/{MaxWaves}")}  ·  Bosse besiegt: {BossesDefeated}",
                    $"Angreifer besiegt: {DefeatedEnemies}  (ertrunken: {DrownedEnemies} · Einsturz: {Sim?.Waves.TotalCrushKills ?? 0})",
                    $"Mauerbruch gesamt: {BreachedVol:0} m³  ·  Eingestürzte Blöcke: {CollapsedCount}  ·  Schrott geborgen: {Sim?.Waves.TotalRubbleSalvaged ?? 0:0} m³  ·  Burgfried: {KeepHp:0}%"
                };
            for (int i = 0; i < stats.Length; i++)
                Text(stats[i], new Vector2(cx, cy + 56 + i * 28), 15, pale, 0.5f);

            var vBtns = new List<(string Label, Action Click)>();
            if (won && !isToybox) vBtns.Add(("Endlosmodus (Welle 6+)", () => ContinueEndlessClicked?.Invoke()));
            vBtns.Add(("Nochmal", () => ResetClicked?.Invoke()));
            vBtns.Add(("Neues Tal", () => NewValleyClicked?.Invoke()));
            vBtns.Add((isCommander ? "512m Zitadelle" : isToybox ? "Großbelagerung Auto" : "Kleine Festung", () => ToggleModeClicked?.Invoke()));
            DrawModalButtonRow(vBtns, cx, cy + 165);
            return;
        }

        if (!ShowHelp) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0.02f, 0.76f));
        float hcx = Size.X * 0.5f, hcy = 92;
        Text(isCommander ? "Großbelagerung Auto — 960×960m Kommandanten-Modus" : isToybox ? "Kleine Festung — 4 physische Werkzeuge" : "Belagerung — 512×512m 360°-Zitadelle", new Vector2(hcx, hcy), 28, pale, 0.5f);
        string[] lines = isCommander
            ? new[]
            {
                "Kein Echtzeit-Stress: Im Gefecht steuert dein Festungskommandant Triböcke, Schleusen, Maurer & Garnison zu 100% automatisch!",
                "[1]–[4]: Zitadellen-Doktrin jederzeit wählen (Ausgewogen · Bollwerk & Fallen · Flut & Zermürbung · Ausfall & Sturm)",
                "[Tab]: Sektor-Fokus umschalten (Rundum 360° oder gezielt Nord / Ost / Süd / West priorisieren)",
                "Vor der Welle (Vorbereitung): Späher-Bericht lesen & optional 1-Klick-Erlasse auslösen:",
                "   [Q] Tore & Breschen stützen   ·   [E] Wächter-Aufgebot (+2)   ·   [T] Turmfallen vorspannen",
                "4 Vorland-Außenposten (VI–IX bei R=268 m): Sägewerk (+6 m³ Stein/15 s & -18% Maurer-Abklingzeit), Wehrbrücke (+35% Stau-Zufluss),",
                "   Süd-Wachturm (+15% Schützen-Reichweite & +Tribock-Reichweite/Wucht), West-Vorwerk (hält Feind-Katapulte fern)",
                "[Leertaste]: Nächste Welle starten (mit Auto-Vorbereitung) oder im Gefecht Pause umschalten",
                "[P] / 1× / 2× / 4×: Spieltempo steuern   ·   [C]: Regie-Kamera ein/aus   ·   WASD / Rechtsklick: frei umsehen",
                $"[U]: Rat der Zitadelle (3-Karten-Upgrade-Wahl) · [M]: Modus wechseln · F6: Grafik · TerrainBasins: {BasinCount}"
            }
            : isToybox
                ? new[]
                {
                    "[1] Kerben & Kippen (5 s Ladezeit): Turmfuß anschießen — Live-Kipppfeil zeigt die Fallrichtung!",
                    "[2] Flut & Graben: Gräben ausheben oder Trümmer räumen (+35% Stein-Gewinn) · Shift: Damm aufschütten",
                    "[3] Strebepfeiler: Passgenaue Holz-Stütze (18 m³) oder Shift+Klick Basalt-Pfeiler (28 m³) in die Bresche",
                    "[V] Sichtlinien: Zeigt exakte Visibility2d-Sichtkegel — Schützen erhalten ×1.35 Breschen-Feuer!",
                    "Vorsicht: Eine offene Bresche öffnet feindlichen Katapulten direkte Sicht auf deinen Burgfried!",
                    "[B] / [G]: NW- & SO-Schleuse beliebig öffnen und wieder schließen — Mauern stauen echtes Wasser",
                    "Durchbruch-Flut: Fällt eine Mauer vor aufgestautem Wasser, fegt eine Druckwelle Feinde weg!",
                    "Trümmer bleiben liegen: Außen bremsen sie Angreifer, dick an Mauern werden sie zur Kletter-Rampe.",
                    $"[M] Wechsel zur 960×960m Großbelagerung Auto · F6: Grafik · TerrainBasins: {BasinCount}"
                }
                : new[]
                {
                    "1 / Linksklick: 4-Ecken-Tribock (5 s Ladezeit · Kerbe Turmfüße für Kipppfeil & Einsturz-Falle!)",
                    "2 / Ziehen: Graben oder Trümmer räumen · Shift + Ziehen: Damm aufschütten",
                    "3 / Linksklick: Passgenauer Strebepfeiler in die Bresche (20 m³ · Basalt: 14 m³ & -40% Krater)",
                    "4 / Linksklick: Stabwächter rufen (50 m³, sterblich ohne Gratis-Respawn)",
                    "5: Gegenangriff! (150 m³ · mit Kriegshorn-Relikt 1× pro Welle FREI!)",
                    "B / G: NW- & SO-Damm sprengen (Mauern stauen Wasser → Durchbruch-Flut bei Bresche!)",
                    "V: Exakte Visibility2d-Sichtlinien anzeigen (×1.35 Breschen-Feuer, Gefahr für Burgfried!)",
                    "U: Rat der Zitadelle (3-Karten-Upgrade-Wahl) · M: Wechsel zur Kleinen Festung (1 Ring)",
                    "Trümmer bleiben liegen: verlangsamen Angreifer, dämmen Wasser oder bilden Rampen an Mauern.",
                    $"F1: Gesamtübersicht · F2–F5: Flanken · F6: Grafik hoch/mittel/niedrig · Becken laut TerrainBasins: {BasinCount}"
                };
        for (int i = 0; i < lines.Length; i++)
            Text(lines[i], new Vector2(hcx, hcy + 40 + i * 23), 14, pale, 0.5f);

        DrawModalButtonRow(new List<(string, Action)>
        {
            ("Weiter", () => ResumeClicked?.Invoke()),
            ("Neustart", () => ResetClicked?.Invoke()),
            ("Beenden", () => QuitClicked?.Invoke())
        }, hcx, hcy + 40 + lines.Length * 23 + 26);
    }

    private void DrawCommanderHud(SiegeSimulation sim, Color bg, Color accent, Color pale, Color dim, Color xpGold)
    {
        var cmd = sim.Commander;
        float mapReserve = 196f;
        float centerSpan = Math.Max(600f, Size.X - mapReserve);
        float centerCx = Size.X < 1380f ? centerSpan * 0.5f : Size.X * 0.5f;

        if (!ShowHelp && !ShowDraft && !ShowConfirmNew && Phase != SiegePhase.Victory && Phase != SiegePhase.Defeat)
        {
            if (Phase == SiegePhase.Build && !SandboxMode)
            {
                var recon = sim.Waves.GetNextWaveRecon();
                string flanksTxt = string.Join(", ", recon.Flanks.Select(SiegeCommander.FlankShort));
                string catTxt = recon.Catapults > 0 ? $" · {recon.Catapults} Katapult{(recon.Catapults == 1 ? "" : "e")}" : "";
                string threatsTxt = recon.KeyThreats.Length > 0
                    ? string.Join(", ", recon.KeyThreats.Select(EnemyKindLabel))
                    : "Plünderer";
                if (recon.Boss is { } bossKind)
                    threatsTxt = $"BOSS {SiegeWaveDirector.BossName(bossKind)} · " + threatsTxt;

                float cardW = 520f, cardH = 74f;
                float cx = centerCx - cardW * 0.5f, cy = Size.Y - 178f;
                DrawRect(new Rect2(cx, cy, cardW, cardH), new Color(0.05f, 0.07f, 0.11f, 0.90f));
                DrawRect(new Rect2(cx, cy, 4f, cardH), accent);
                DrawRect(new Rect2(cx, cy, cardW, cardH), new Color(accent, 0.40f), false, 1.2f);
                Text($"SPÄHER-BERICHT WELLE {recon.WaveNumber}:  {flanksTxt}  ({recon.TotalEnemies} Feinde{catTxt})", new Vector2(cx + 14f, cy + 20f), 12, accent, 0f);
                Text($"Hauptbedrohung: {threatsTxt}", new Vector2(cx + 14f, cy + 41f), 12, pale, 0f);
                Text($"Aktive Doktrin: {SiegeCommander.DoctrineTitle(cmd.Doctrine)} — {SiegeCommander.DoctrineSubtitle(cmd.Doctrine)}", new Vector2(cx + 14f, cy + 61f), 11, dim, 0f);
            }
            else if (Phase == SiegePhase.WaveActive && cmd.AutoLog.Count > 0)
            {
                int take = Math.Min(4, cmd.AutoLog.Count);
                float logW = 365f, logH = 22f + take * 16f;
                float lx = 14f, ly = Size.Y - 106f - logH;
                DrawRect(new Rect2(lx, ly, logW, logH), new Color(0.04f, 0.06f, 0.09f, 0.78f));
                DrawRect(new Rect2(lx, ly, 3f, logH), new Color(0.28f, 0.74f, 0.96f, 0.85f));
                Text("KOMMANDANTEN-FUNK", new Vector2(lx + 10f, ly + 15f), 10, new Color(0.45f, 0.84f, 1.0f), 0f);
                int start = cmd.AutoLog.Count - take;
                for (int i = 0; i < take; i++)
                {
                    var entry = cmd.AutoLog[start + i];
                    float fade = i == take - 1 ? 0.98f : 0.74f;
                    Text($"• {entry.Text}", new Vector2(lx + 10f, ly + 31f + i * 16f), 11, new Color(pale, fade), 0f);
                }
            }
        }

        // Row A: 4 Citadel Doctrines + Sector Focus
        var rowA = new (string Label, bool Active, Action Click)[]
        {
            ("[1] Ausgewogen", cmd.Doctrine == SiegeDoctrine.Balanced, () => DoctrineSelected?.Invoke(SiegeDoctrine.Balanced)),
            ("[2] Bollwerk & Fallen", cmd.Doctrine == SiegeDoctrine.BastionTraps, () => DoctrineSelected?.Invoke(SiegeDoctrine.BastionTraps)),
            ("[3] Flut & Zermürbung", cmd.Doctrine == SiegeDoctrine.FloodAttrition, () => DoctrineSelected?.Invoke(SiegeDoctrine.FloodAttrition)),
            ("[4] Ausfall & Sturm", cmd.Doctrine == SiegeDoctrine.SortieCommand, () => DoctrineSelected?.Invoke(SiegeDoctrine.SortieCommand)),
            ($"[Tab] {SiegeCommander.FocusLabel(cmd.FocusFlank)}", cmd.FocusFlank.HasValue, () => CycleFocusClicked?.Invoke())
        };
        DrawToolbarRow(rowA, centerCx, Size.Y - 94f, bg, accent, pale, xpGold);

        // Row B: Pre-Wave Decrees in Build phase, or Watch/Speed controls in WaveActive phase
        var rowB = new List<(string Label, bool Active, Action Click)>();
        if (Phase == SiegePhase.Build)
        {
            double cFort = SiegeCommander.PrepOrderCost(CommanderPrepOrder.FortifyBreaches, sim);
            double cMuster = SiegeCommander.PrepOrderCost(CommanderPrepOrder.MusterGarrison, sim);
            double cTraps = SiegeCommander.PrepOrderCost(CommanderPrepOrder.ArmTowerTraps, sim);
            rowB.Add(($"[Q] Tore & Breschen ({cFort:0})", false, () => PrepOrderClicked?.Invoke(CommanderPrepOrder.FortifyBreaches)));
            rowB.Add(($"[E] Wächter +2 ({cMuster:0})", false, () => PrepOrderClicked?.Invoke(CommanderPrepOrder.MusterGarrison)));
            rowB.Add(($"[T] Turmfallen ({cTraps:0})", false, () => PrepOrderClicked?.Invoke(CommanderPrepOrder.ArmTowerTraps)));
        }
        else
        {
            rowB.Add(("[P] Pause", IsPaused, () => SpeedSelected?.Invoke(0)));
            rowB.Add(("1×", !IsPaused && SimSpeed == 1, () => SpeedSelected?.Invoke(1)));
            rowB.Add(("2×", !IsPaused && SimSpeed == 2, () => SpeedSelected?.Invoke(2)));
            rowB.Add(("4×", !IsPaused && SimSpeed == 4, () => SpeedSelected?.Invoke(4)));
        }
        rowB.Add(("[C] Auto-Kamera", AutoCamera, () => ToggleAutoCamClicked?.Invoke()));
        rowB.Add(("[V] Sicht", ShowSightlines, () => ToggleSightlinesClicked?.Invoke()));
        rowB.Add(("[M] Zitadelle", false, () => ToggleModeClicked?.Invoke()));
        rowB.Add(("[N] Neu", false, () => NewValleyClicked?.Invoke()));

        DrawToolbarRow(rowB.ToArray(), centerCx, Size.Y - 54f, bg, accent, pale, xpGold);
    }

    private void DrawToolbarRow((string Label, bool Active, Action Click)[] items, float centerCx, float y, Color bg, Color accent, Color pale, Color xpGold)
    {
        float pad = 6f, bh = 34f, totalW = -pad;
        float[] widths = new float[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            widths[i] = font.GetStringSize(items[i].Label, HorizontalAlignment.Left, -1, 12).X + 16f;
            totalW += widths[i] + pad;
        }
        float x = Math.Max(12f, centerCx - totalW * 0.5f);
        for (int i = 0; i < items.Length; i++)
        {
            var rect = new Rect2(x, y, widths[i], bh);
            DrawRect(rect, items[i].Active ? new Color(0.24f, 0.19f, 0.10f, 0.94f) : bg);
            if (items[i].Active) DrawRect(new Rect2(rect.Position, new Vector2(rect.Size.X, 3f)), xpGold);
            Text(items[i].Label, new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + 22f), 12, items[i].Active ? accent : pale, 0.5f);
            buttons.Add((rect, items[i].Click));
            x += widths[i] + pad;
        }
    }

    private static string EnemyKindLabel(EnemyKind kind) => kind switch
    {
        EnemyKind.Sapper => "Sappeure",
        EnemyKind.PowderRunner => "Pulverläufer",
        EnemyKind.ShieldBearer => "Schildträger",
        EnemyKind.Grappler => "Kletterer",
        EnemyKind.WarShaman => "Kriegsschamanen",
        EnemyKind.BatteringRam => "Rammböcke",
        EnemyKind.Breaker => "Mauerbrecher",
        EnemyKind.SiegeTower => "Belagerungstürme",
        _ => "Plünderer"
    };

    private Rect2 GetMinimapZone(SiegeSimulation sim)
    {
        float pad = sim.Mode.IsGrandLayout() ? 196f : 170f;
        return new Rect2(Size.X - pad, Size.Y - (pad + 4f), pad, pad + 4f);
    }

    private void DrawTowerTipArrows(SiegeSimulation sim, bool hasMinimap)
    {
        if (Cam == null || Size.X < 200f || Size.Y < 200f) return;
        float pulse = 0.72f + 0.28f * (float)Math.Abs(Math.Sin(pulseClock * 6.5));
        Color pale = new(0.98f, 0.96f, 0.92f);
        var minimapZone = GetMinimapZone(sim);

        var stressed = sim.Wall.GetStressedTowers(0.22);
        foreach (var (block, info) in stressed)
        {
            double reach = info.TowerHeight > 1.0 ? info.TowerHeight : 18.0;
            var originXY = info.CenterOfMass.xy.LengthSquared > 1e-6 ? info.CenterOfMass.xy : block.Bounds.Center.xy;
            var baseWorld = new Vector3d(originXY.x, originXY.y, block.Bounds.Max.z + 2.0);
            var endXY = originXY + info.TipDirection * reach;
            var tipWorld = new Vector3d(
                endXY.x,
                endXY.y,
                sim.Terrain.SampleHeight(endXY.x, endXY.y) + 1.0);
            var g0 = SiegeMeshBuilder.ToGodot(baseWorld);
            var g1 = SiegeMeshBuilder.ToGodot(tipWorld);
            if (Cam.IsPositionBehind(g0) || Cam.IsPositionBehind(g1)) continue;

            var s0 = Cam.UnprojectPosition(g0);
            var s1 = Cam.UnprojectPosition(g1);
            var dir2 = s1 - s0;
            if (dir2.LengthSquared() < 9f) continue;
            var nd = dir2.Normalized();
            var perp = new Vector2(-nd.Y, nd.X);

            bool critical = info.MarginToEdge < 1.8 || info.StressFraction >= 0.65;
            Color col = critical ? new Color(1.0f, 0.22f, 0.14f, pulse) : new Color(0.98f, 0.68f, 0.16f, pulse);

            // Bold directional tipping arrow spanning full landing reach
            Vector2 end = s1;
            DrawLine(s0, end, new Color(0f, 0f, 0f, 0.55f), 6.0f);
            DrawLine(s0, end, col, 4.0f);
            Vector2[] head = { end + nd * 6f, end - nd * 10f + perp * 7f, end - nd * 10f - perp * 7f };
            DrawColoredPolygon(head, col);

            string compass = CompassLabel(info.TipDirection);
            string label = critical ? $"1 Treffer → {compass}!" : $"Kippt → {compass}!";
            float tw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 11).X + 14f;
            float px = Math.Clamp(s0.X - tw * 0.5f, 8f, Size.X - tw - 8f);
            float py = Math.Clamp(s0.Y - 30f, 44f, Size.Y - 104f);
            var pill = new Rect2(px, py, tw, 20f);
            if (hasMinimap && pill.Intersects(minimapZone))
            {
                py = minimapZone.Position.Y - 26f;
                pill = new Rect2(px, py, tw, 20f);
            }
            DrawRect(pill, new Color(0.08f, 0.03f, 0.02f, 0.90f));
            DrawRect(pill, col, false, 1.8f);
            Text(label, new Vector2(px + tw * 0.5f, py + 14f), 11, pale, 0.5f);
        }

        // Pulsing danger arrow & landing marker for actively falling towers
        foreach (var fall in sim.PendingTowerFalls)
        {
            var col = new Color(1.0f, 0.28f, 0.16f, pulse);
            DrawProjectedArrow(fall.Origin, fall.LandingPoint, col, $"STURZ! ({fall.RemainingSeconds:0.0}s)");
        }

        // Subtle hint when hovering an intact tower with the Catapult tool (interactive modes only)
        if (!sim.Mode.IsGrandLayout() && ActiveTool == SiegeTool.Catapult && HoverTowerId >= 0)
        {
            var hovered = sim.Wall.Blocks.FirstOrDefault(b => b.Id == HoverTowerId && b.IsTower);
            if (hovered != null && hovered.Stability is not { StressFraction: >= 0.22 })
            {
                var gp = SiegeMeshBuilder.ToGodot(new Vector3d(hovered.Bounds.Center.x, hovered.Bounds.Center.y, hovered.Bounds.Max.z + 4.0));
                if (!Cam.IsPositionBehind(gp))
                {
                    var sp = Cam.UnprojectPosition(gp);
                    string hint = "Turmfuß schwächen";
                    float tw = font.GetStringSize(hint, HorizontalAlignment.Left, -1, 11).X + 12f;
                    var pill = new Rect2(Math.Clamp(sp.X - tw * 0.5f, 8f, Size.X - tw - 8f), Math.Clamp(sp.Y - 26f, 44f, Size.Y - 84f), tw, 19f);
                    DrawRect(pill, new Color(0.05f, 0.06f, 0.09f, 0.80f));
                    DrawRect(pill, new Color(0.95f, 0.74f, 0.30f, 0.75f), false, 1.2f);
                    Text(hint, new Vector2(pill.Position.X + tw * 0.5f, pill.Position.Y + 13f), 11, new Color(0.98f, 0.88f, 0.58f), 0.5f);
                }
            }
        }
    }

    private static string CompassLabel(Vector2d d)
    {
        if (Math.Abs(d.y) >= Math.Abs(d.x))
            return d.y >= 0 ? "N" : "S";
        return d.x >= 0 ? "O" : "W";
    }

    private void DrawDangerMarkers(SiegeSimulation sim)
    {
        if (Cam == null || Size.X < 200f || Size.Y < 200f) return;
        float pulse = 0.72f + 0.28f * (float)Math.Abs(Math.Sin(pulseClock * 5.5));
        Vector2 vc = Size * 0.5f;
        float minX = 46f, maxX = Size.X - 46f, minY = 108f, maxY = Size.Y - (sim.Mode.IsGrandLayout() ? 106f : 84f);
        Color pale = new(0.96f, 0.95f, 0.92f);
        var minimapZone = GetMinimapZone(sim);

        foreach (FlankDir flank in Enum.GetValues<FlankDir>())
        {
            int count = 0;
            bool hasBoss = false;
            double wx = 0, wy = 0, wz = 0, wSum = 0;
            foreach (var e in sim.Waves.Enemies)
            {
                if (!e.Alive || e.Flank != flank) continue;
                count++;
                double wt = e.IsBoss ? 4.0 : e.Kind == EnemyKind.SiegeTower ? 2.5 : 1.0;
                wx += e.Pos.x * wt;
                wy += e.Pos.y * wt;
                wz += e.Pos.z * wt;
                wSum += wt;
                if (e.IsBoss) hasBoss = true;
            }
            if (count == 0 || wSum <= 0.0) continue;

            string flankName = flank switch { FlankDir.North => "Nord", FlankDir.East => "Ost", FlankDir.South => "Süd", _ => "West" };
            var worldPos = SiegeMeshBuilder.ToGodot(new Vector3d(wx / wSum, wy / wSum, wz / wSum + 16.0));
            bool behind = Cam.IsPositionBehind(worldPos);
            Vector2 sp = Cam.UnprojectPosition(worldPos);
            Color col = hasBoss ? new Color(1.0f, 0.24f, 0.14f, pulse) : new Color(0.98f, 0.56f, 0.14f, pulse);
            Color bgPill = new(0.08f, 0.03f, 0.02f, 0.88f);

            bool onScreen = !behind && sp.X >= minX && sp.X <= maxX && sp.Y >= minY && sp.Y <= maxY;
            if (onScreen)
            {
                string label = hasBoss ? $"! BOSS {flankName} ({count})" : $"! {flankName} ({count})";
                float tw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 11).X + 16f;
                float py = sp.Y - 26f;
                float px = Math.Clamp(sp.X - tw * 0.5f, 8f, Size.X - tw - 8f);
                var pill = new Rect2(px, py, tw, 20f);
                if (pill.Intersects(minimapZone))
                {
                    py = minimapZone.Position.Y - 26f;
                    pill = new Rect2(px, py, tw, 20f);
                }
                float tipX = Math.Clamp(sp.X, px + 8f, px + tw - 8f);
                DrawRect(pill, bgPill);
                DrawRect(pill, col, false, 1.8f);
                Text(label, new Vector2(px + tw * 0.5f, py + 14f), 11, pale, 0.5f);

                Vector2[] tri = { new(tipX - 6f, py + 20f), new(tipX + 6f, py + 20f), new(tipX, py + 29f) };
                DrawColoredPolygon(tri, col);
            }
            else
            {
                Vector2 dir = sp - vc;
                if (behind) dir = -dir;
                if (dir.LengthSquared() < 1e-4f) dir = Vector2.Down;
                dir = dir.Normalized();

                float tx = dir.X > 1e-4f ? (maxX - vc.X) / dir.X : dir.X < -1e-4f ? (minX - vc.X) / dir.X : float.PositiveInfinity;
                float ty = dir.Y > 1e-4f ? (maxY - vc.Y) / dir.Y : dir.Y < -1e-4f ? (minY - vc.Y) / dir.Y : float.PositiveInfinity;
                float tHit = Math.Min(tx, ty);
                Vector2 tip = vc + dir * Math.Max(0f, tHit);
                Vector2 perp = new(-dir.Y, dir.X);

                Vector2[] arrow = { tip, tip - dir * 18f + perp * 11f, tip - dir * 18f - perp * 11f };
                DrawColoredPolygon(arrow, col);
                DrawPolyline(new[] { arrow[0], arrow[1], arrow[2], arrow[0] }, new Color(0, 0, 0, 0.7f), 1.5f);

                string label = hasBoss ? $"BOSS {flankName} ({count})" : $"{flankName} ({count})";
                float tw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 11).X + 12f;
                Vector2 lc = tip - dir * 38f;
                float loX = minX + tw * 0.5f, hiX = maxX - tw * 0.5f;
                float loY = minY + 12f, hiY = maxY - 12f;
                lc.X = loX <= hiX ? Math.Clamp(lc.X, loX, hiX) : vc.X;
                lc.Y = loY <= hiY ? Math.Clamp(lc.Y, loY, hiY) : vc.Y;
                var pill = new Rect2(lc.X - tw * 0.5f, lc.Y - 10f, tw, 20f);
                if (pill.Intersects(minimapZone))
                {
                    lc.Y = minimapZone.Position.Y - 16f;
                    pill = new Rect2(lc.X - tw * 0.5f, lc.Y - 10f, tw, 20f);
                }
                DrawRect(pill, bgPill);
                DrawRect(pill, col, false, 1.5f);
                Text(label, new Vector2(lc.X, lc.Y + 4f), 11, pale, 0.5f);
            }
        }
    }

    private void DrawModalButtonRow(List<(string Label, Action Click)> list, float cx, float y)
    {
        float gap = 14f, bh = 38f;
        var ws = list.Select(b => font.GetStringSize(b.Label, HorizontalAlignment.Left, -1, 14).X + 34f).ToArray();
        float total = ws.Sum() + gap * (list.Count - 1);
        float bx = cx - total * 0.5f;
        Color accent = new(0.95f, 0.74f, 0.30f);
        Color pale = new(0.95f, 0.94f, 0.92f);
        for (int i = 0; i < list.Count; i++)
        {
            var r = new Rect2(bx, y, ws[i], bh);
            DrawRect(r, new Color(0.16f, 0.14f, 0.10f, 0.96f));
            DrawRect(new Rect2(r.Position, new Vector2(r.Size.X, 3)), accent);
            Text(list[i].Label, new Vector2(r.Position.X + r.Size.X * 0.5f, r.Position.Y + 24), 14, pale, 0.5f);
            buttons.Add((r, list[i].Click));
            bx += ws[i] + gap;
        }
    }

    private void TextWrapped(string s, Vector2 at, float maxW, int size, Color c)
    {
        var words = s.Split(' ');
        string line = "";
        float y = at.Y;
        foreach (var word in words)
        {
            string test = line.Length == 0 ? word : $"{line} {word}";
            if (font.GetStringSize(test, HorizontalAlignment.Left, -1, size).X > maxW && line.Length > 0)
            {
                Text(line, new Vector2(at.X + maxW * 0.5f, y), size, c, 0.5f);
                line = word;
                y += size + 5;
            }
            else line = test;
        }
        if (line.Length > 0)
            Text(line, new Vector2(at.X + maxW * 0.5f, y), size, c, 0.5f);
    }

    private void DrawMinimap(SiegeSimulation sim)
    {
        bool isCmd = sim.Mode.IsGrandLayout();
        float mapSize = isCmd ? 172f : 148f;
        float mx = Size.X - mapSize - 14f;
        float my = Size.Y - mapSize - 18f;
        var rect = new Rect2(mx, my, mapSize, mapSize);
        DrawRect(rect, new Color(0.05f, 0.07f, 0.10f, 0.88f));
        DrawRect(rect, new Color(0.85f, 0.70f, 0.34f, 0.45f), false, 1.5f);

        double halfExt = sim.Terrain.WorldHalfExtent;
        double fullExt = sim.Terrain.WorldExtent;
        Vector2 MapPt(double x, double y)
        {
            float nx = (float)((x + halfExt) / fullExt);
            float ny = (float)(1.0 - (y + halfExt) / fullExt);
            return new Vector2(mx + nx * mapSize, my + ny * mapSize);
        }

        // Optional faint cyan Visibility2d sightline fan outline on minimap
        if (ShowSightlines)
        {
            var visPoly = sim.Visibility.ComputeVisibilityPolygon(new Vector2d(10.0, 10.0), cacheKey: 99990);
            if (visPoly != null && visPoly.VertexCount >= 3)
            {
                var pts = new Vector2[visPoly.VertexCount];
                for (int i = 0; i < visPoly.VertexCount; i++)
                    pts[i] = MapPt(visPoly[i].x, visPoly[i].y);
                DrawColoredPolygon(pts, new Color(0.24f, 0.90f, 1.0f, 0.14f));
            }
        }

        // Dark dull slate-navy water so bright sky-cyan defenders pop immediately
        int cells = sim.Water.GridCells;
        int stride = isCmd ? 6 : 4;
        float cellPx = mapSize * stride / cells;
        Color dullWater = new(0.09f, 0.17f, 0.25f, 0.78f);
        Color rubbleCol = new(0.66f, 0.60f, 0.48f, 0.78f);
        Color rampCol = new(0.96f, 0.68f, 0.18f, 0.92f);
        for (int cy = 0; cy < cells; cy += stride)
        {
            for (int cx = 0; cx < cells; cx += stride)
            {
                var p = MapPt(sim.Terrain.CellCenterCoordAt(cx), sim.Terrain.CellCenterCoordAt(cy));
                if (sim.Water.Depth[cx, cy] >= 0.25)
                    DrawRect(new Rect2(p.X - cellPx * 0.5f, p.Y - cellPx * 0.5f, cellPx, cellPx), dullWater);
                if (sim.Terrain.CellRubble(cx, cy) >= 0.7)
                    DrawRect(new Rect2(p.X - cellPx * 0.4f, p.Y - cellPx * 0.4f, cellPx * 0.8f, cellPx * 0.8f), rubbleCol);
                if (sim.Nav.RubbleRamp[cx, cy])
                    DrawRect(new Rect2(p.X - 2.2f, p.Y - 2.2f, 4.4f, 4.4f), rampCol);
            }
        }

        // Topographic elevation contours from geometry3Sharp TerrainContours (flood level highlighted)
        if (TerrainContours.Count > 0)
        {
            Color topoCol = new(0.70f, 0.74f, 0.62f, 0.24f);
            Color floodCol = new(0.28f, 0.68f, 0.86f, 0.42f);
            foreach (var line in TerrainContours)
            {
                if (line.Points.Count < 2) continue;
                bool isFlood = Math.Abs(line.Level - FloodContourLevel) <= 1.25;
                Color col = isFlood ? floodCol : topoCol;
                float width = isFlood ? 1.2f : 1.0f;
                int count = line.Points.Count;
                var pts = new Vector2[line.Closed ? count + 1 : count];
                for (int i = 0; i < count; i++)
                    pts[i] = MapPt(line.Points[i].x, line.Points[i].y);
                if (line.Closed) pts[count] = pts[0];
                DrawPolyline(pts, col, width);
            }
        }

        // Concentric ring guides (+ Foreland Outpost perimeter and Sector Focus arc in Commander mode)
        var center = MapPt(0, 0);
        float pxPerM = mapSize / (float)fullExt;
        if (isCmd)
        {
            DrawArc(center, (float)sim.Terrain.ActiveOutpostRadius * pxPerM, 0, Mathf.Tau, 36, new Color(0.26f, 0.76f, 0.70f, 0.30f), 1.2f);
            if (sim.Commander.FocusFlank is { } ff)
            {
                float cAng = ff switch
                {
                    FlankDir.North => -Mathf.Pi * 0.5f,
                    FlankDir.East => 0f,
                    FlankDir.South => Mathf.Pi * 0.5f,
                    _ => Mathf.Pi
                };
                DrawArc(center, (float)sim.Terrain.ActiveOuterRadius * pxPerM + 5f, cAng - 0.55f, cAng + 0.55f, 14, new Color(0.98f, 0.82f, 0.24f, 0.85f), 2.5f);
            }
        }
        DrawArc(center, (float)sim.Terrain.ActiveOuterRadius * pxPerM, 0, Mathf.Tau, 32, new Color(0.75f, 0.72f, 0.65f, 0.55f), 2.0f);
        DrawArc(center, (float)sim.Terrain.ActiveMidRadius * pxPerM, 0, Mathf.Tau, 28, new Color(0.75f, 0.72f, 0.65f, 0.45f), 1.5f);
        DrawArc(center, (float)sim.Terrain.ActiveInnerRadius * pxPerM, 0, Mathf.Tau, 20, new Color(0.85f, 0.82f, 0.75f, 0.60f), 1.5f);

        // Damaged wall fragments & repair patches & breach sites
        Color dmgRed = new(1.0f, 0.18f, 0.14f, 0.95f);
        Color patchBrown = new(0.72f, 0.50f, 0.26f, 0.95f);
        foreach (var b in sim.Wall.Blocks)
        {
            if (b.IsRepairPatch)
                DrawCircle(MapPt(b.Bounds.Center.x, b.Bounds.Center.y), 2.6f, patchBrown);
            else if (b.IsDamaged)
                DrawCircle(MapPt(b.Bounds.Center.x, b.Bounds.Center.y), 3.2f, dmgRed);
        }
        float breachPulse = 3.8f + 1.1f * (float)Math.Abs(Math.Sin(pulseClock * 5.0));
        foreach (var (pos, _) in sim.Wall.BreachSites)
        {
            var bp = MapPt(pos.x, pos.y);
            DrawArc(bp, breachPulse, 0, Mathf.Tau, 12, dmgRed, 1.4f);
            DrawLine(bp + new Vector2(-2.5f, -2.5f), bp + new Vector2(2.5f, 2.5f), dmgRed, 1.4f);
            DrawLine(bp + new Vector2(-2.5f, 2.5f), bp + new Vector2(2.5f, -2.5f), dmgRed, 1.4f);
        }

        // Districts & Foreland Outposts
        foreach (var d in sim.Waves.Districts)
        {
            var dp = MapPt(d.Center.x, d.Center.y);
            if (d.IsOutpost)
            {
                Color col = d.Owner switch { DistrictOwner.Defender => new Color(0.24f, 0.82f, 0.74f), DistrictOwner.Enemy => new Color(0.95f, 0.22f, 0.18f), _ => new Color(0.98f, 0.74f, 0.20f) };
                Vector2[] dia = { dp + new Vector2(0, -4.2f), dp + new Vector2(4.2f, 0), dp + new Vector2(0, 4.2f), dp + new Vector2(-4.2f, 0) };
                DrawColoredPolygon(dia, col);
            }
            else
            {
                Color col = d.Owner switch { DistrictOwner.Defender => new Color(0.25f, 0.65f, 1.0f), DistrictOwner.Enemy => new Color(0.95f, 0.22f, 0.18f), _ => new Color(0.98f, 0.74f, 0.20f) };
                DrawCircle(dp, 3.5f, col);
            }
        }

        // Defenders & color-coded enemy archetypes
        foreach (var sd in sim.Waves.Defenders)
        {
            if (!sd.Alive) continue;
            var dp = MapPt(sd.Pos.x, sd.Pos.y);
            DrawCircle(dp, 2.4f, new Color(0.32f, 0.90f, 1.0f));
            DrawCircle(dp, 1.0f, new Color(1.0f, 1.0f, 1.0f));
        }
        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive) continue;
            var p = MapPt(e.Pos.x, e.Pos.y);
            if (e.IsBoss)
            {
                float r = 4.5f + 1.5f * (float)Math.Abs(Math.Sin(pulseClock * 5.0));
                DrawCircle(p, r, new Color(1.0f, 0.20f, 0.15f));
                DrawCircle(p, r * 0.45f, new Color(1.0f, 0.90f, 0.30f));
            }
            else if (e.Kind == EnemyKind.SiegeTower)
                DrawRect(new Rect2(p.X - 3.0f, p.Y - 3.0f, 6.0f, 6.0f), new Color(0.96f, 0.76f, 0.26f));
            else if (e.Kind == EnemyKind.WarShaman)
            {
                DrawArc(p, 5.5f, 0, Mathf.Tau, 16, new Color(0.18f, 0.96f, 0.48f, 0.45f), 1.0f);
                DrawCircle(p, 2.8f, new Color(0.18f, 0.96f, 0.48f));
            }
            else if (e.Kind == EnemyKind.ShieldBearer)
                DrawRect(new Rect2(p.X - 2.1f, p.Y - 2.1f, 4.2f, 4.2f), new Color(0.84f, 0.86f, 0.90f));
            else if (e.Kind == EnemyKind.PowderRunner)
                DrawCircle(p, 2.2f, e.FuseWet ? new Color(0.45f, 0.60f, 0.78f) : new Color(1.0f, 0.68f, 0.12f));
            else if (e.Kind == EnemyKind.Grappler)
                DrawCircle(p, 2.2f, new Color(0.80f, 0.32f, 0.98f));
            else
                DrawCircle(p, 1.7f, new Color(0.95f, 0.30f, 0.22f));
        }

        if (sim.Works != null)
        {
            foreach (var tr in sim.Works.Trenches)
            {
                Color lineCol = tr.Flooded ? new Color(0.28f, 0.72f, 0.98f, 0.9f)
                    : tr.Collapsed ? new Color(0.55f, 0.44f, 0.34f, 0.85f)
                    : tr.Active ? new Color(0.96f, 0.68f, 0.22f, 0.95f)
                    : new Color(0.65f, 0.52f, 0.36f, 0.7f);
                for (int s = 0; s < tr.Segments.Count - 1; s++)
                {
                    var p0 = MapPt(tr.Segments[s].x, tr.Segments[s].y);
                    var p1 = MapPt(tr.Segments[s + 1].x, tr.Segments[s + 1].y);
                    bool carved = s < tr.CompletedSegments;
                    DrawLine(p0, p1, carved ? lineCol : new Color(lineCol, 0.26f), carved ? 2.4f : 1.1f);
                }
                var hp = MapPt(tr.HeadXY.x, tr.HeadXY.y);
                DrawCircle(hp, tr.BossKind != TrenchBossKind.None && !tr.BossDestroyed ? 4.2f : 2.8f,
                    tr.BossKind != TrenchBossKind.None && !tr.BossDestroyed ? new Color(1.0f, 0.22f, 0.16f) : lineCol);
            }
            foreach (var spot in sim.Works.BuildSpots)
            {
                var sp = MapPt(spot.PosXY.x, spot.PosXY.y);
                Color scol = spot.ChosenPath == BuildSpotPath.PathA ? new Color(0.28f, 0.72f, 0.96f)
                    : spot.ChosenPath == BuildSpotPath.PathB ? new Color(0.96f, 0.64f, 0.20f)
                    : new Color(0.76f, 0.76f, 0.72f, 0.65f);
                DrawRect(new Rect2(sp.X - 2.3f, sp.Y - 2.3f, 4.6f, 4.6f), scol);
            }
        }

        Color accent = new(0.95f, 0.74f, 0.30f);
        Color dim = new(0.76f, 0.79f, 0.84f);
        Text("N", new Vector2(mx + mapSize * 0.5f, my + 11), 10, accent, 0.5f);
        Text("S", new Vector2(mx + mapSize * 0.5f, my + mapSize - 3), 10, dim, 0.5f);
        Text("W", new Vector2(mx + 8, my + mapSize * 0.5f + 3), 10, dim, 0.5f);
        Text("O", new Vector2(mx + mapSize - 8, my + mapSize * 0.5f + 3), 10, dim, 0.5f);
    }

    private void DrawProjectedArrow(Vector3d startCore, Vector3d endCore, Color col, string label)
    {
        if (Cam == null) return;
        var aWorld = SiegeMeshBuilder.ToGodot(startCore);
        var bWorld = SiegeMeshBuilder.ToGodot(endCore);
        if (Cam.IsPositionBehind(aWorld) && Cam.IsPositionBehind(bWorld)) return;
        var p0 = Cam.UnprojectPosition(aWorld);
        var p1 = Cam.UnprojectPosition(bWorld);
        if (p0.DistanceTo(p1) < 6f) return;

        DrawLine(p0, p1, new Color(0, 0, 0, 0.55f), 5.0f);
        DrawLine(p0, p1, col, 2.8f);
        var dir = (p1 - p0).Normalized();
        var perp = new Vector2(-dir.Y, dir.X);
        DrawColoredPolygon(new[] { p1, p1 - dir * 12f + perp * 6f, p1 - dir * 12f - perp * 6f }, col);
        DrawArc(p1, 9f, 0, Mathf.Tau, 16, col, 2.0f);
        Text(label, p1 + new Vector2(0, -14f), 11, col, 0.5f);
    }

    private void Text(string s, Vector2 at, int size, Color c, float along)
    {
        at.X -= font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X * along;
        DrawString(font, at + new Vector2(1.4f, 1.4f), s, HorizontalAlignment.Left, -1, size, new Color(0, 0, 0, 0.85f * c.A));
        DrawString(font, at, s, HorizontalAlignment.Left, -1, size, c);
    }
}
