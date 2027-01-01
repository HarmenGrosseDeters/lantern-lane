using Godot;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Timer-free German HUD renderer for <see cref="SiegeMode.SiegeWorks"/>.
/// Deliberately contains zero clocks, countdowns, decision time limits, or wave numbers.
/// Pacing comes solely from the physical approach trenches and map events.
/// </summary>
public sealed class SiegeWorksHud
{
    public event Action<int>? SpeedSelected;
    public event Action? ToggleCrisisAutoClicked;
    public event Action<int>? CounterWorkFloodClicked;
    public event Action<int>? CounterWorkMineClicked;
    public event Action<int>? CounterWorkSortieClicked;
    public event Action<bool>? CrisisOrderClicked;
    public event Action<HeraldChoice>? HeraldChoiceClicked;
    public event Action<int>? DraftPickClicked;
    public event Action<int>? DraftLockClicked;
    public event Action? DraftRerollClicked;
    public event Action? DraftSkipClicked;
    public event Action<int, BuildSpotPath>? BuildSpotUpgradeClicked;
    public event Action? FinishParleyClicked;
    public event Action? RestartClicked;
    public event Action? ToggleModeClicked;

    private static readonly Color Bg = new(0.06f, 0.07f, 0.10f, 0.88f);
    private static readonly Color BgPanel = new(0.07f, 0.08f, 0.12f, 0.94f);
    private static readonly Color BgCard = new(0.11f, 0.12f, 0.17f, 0.96f);
    private static readonly Color BgDisabled = new(0.08f, 0.08f, 0.10f, 0.72f);
    private static readonly Color Gold = new(0.96f, 0.76f, 0.30f);
    private static readonly Color Pale = new(0.95f, 0.94f, 0.91f);
    private static readonly Color Dim = new(0.76f, 0.79f, 0.84f);
    private static readonly Color Good = new(0.30f, 0.76f, 0.36f);
    private static readonly Color Warn = new(0.94f, 0.66f, 0.18f);
    private static readonly Color Bad = new(0.86f, 0.24f, 0.20f);
    private static readonly Color Sky = new(0.28f, 0.68f, 0.95f);
    private static readonly Color Ember = new(0.96f, 0.44f, 0.18f);

    private int selectedTrenchId = -1;

    public static string QualitativeResolveLabel(CampVisualState camp) => camp.BannerFraction switch
    {
        > 0.80 => "Feindlager: ungebrochen",
        > 0.60 => "Feindlager: verbissen",
        > 0.40 => "Feindlager: müde",
        > 0.20 => "Feindlager: wankend",
        > 0.0 => "Feindlager: am Zerfall",
        _ => "Feindlager: im Abzug"
    };

    private static string TagNameDe(SiegeTag tag) => tag switch
    {
        SiegeTag.Fire => "Feuer",
        SiegeTag.Water => "Wasser",
        SiegeTag.Stone => "Stein",
        SiegeTag.Gravity => "Schwerkraft",
        SiegeTag.Archery => "Bogen",
        SiegeTag.Earthworks => "Schanzwerk",
        _ => tag.ToString()
    };

    private static Color TagColor(SiegeTag tag) => tag switch
    {
        SiegeTag.Fire => new(0.95f, 0.44f, 0.18f),
        SiegeTag.Water => new(0.26f, 0.68f, 0.96f),
        SiegeTag.Stone => new(0.76f, 0.74f, 0.68f),
        SiegeTag.Gravity => new(0.78f, 0.56f, 0.94f),
        SiegeTag.Archery => new(0.46f, 0.84f, 0.44f),
        SiegeTag.Earthworks => new(0.82f, 0.62f, 0.30f),
        _ => Pale
    };

    public void Draw(
        Control c,
        Font font,
        Vector2 size,
        SiegeSimulation sim,
        int speedMultiplier,
        bool isSlowMo,
        List<(Rect2 Rect, Action Click)> buttons)
    {
        var works = sim.Works;
        if (works == null) return;

        DrawTopStrip(c, font, size, sim, works, speedMultiplier, isSlowMo, buttons);
        DrawSynergyStrip(c, font, works);
        DrawLieutenantsStrip(c, font, size, works);

        switch (works.Phase)
        {
            case SiegeWorksPhase.Digging:
                DrawCounterWorkBar(c, font, size, sim, works, buttons);
                break;
            case SiegeWorksPhase.Assault:
                DrawAssaultBanner(c, font, size, sim);
                break;
            case SiegeWorksPhase.Crisis when works.ActiveCrisis != null:
                DrawCrisisModal(c, font, size, works.ActiveCrisis, buttons);
                break;
            case SiegeWorksPhase.Parley:
                DrawParleyModal(c, font, size, sim, works, buttons);
                break;
            case SiegeWorksPhase.Victory:
            case SiegeWorksPhase.Defeat:
                DrawEndOverlay(c, font, size, works, buttons);
                break;
        }
    }

    private void DrawTopStrip(
        Control c,
        Font font,
        Vector2 size,
        SiegeSimulation sim,
        SiegeWorksState works,
        int speedMultiplier,
        bool isSlowMo,
        List<(Rect2 Rect, Action Click)> buttons)
    {
        var camp = works.GetCampVisualState();
        string phaseDe = works.Phase switch
        {
            SiegeWorksPhase.Digging => "Schanzarbeiten",
            SiegeWorksPhase.Assault => isSlowMo ? "Sturmangriff (Zeitlupe)" : "Sturmangriff",
            SiegeWorksPhase.Crisis => "Krise — pausiert",
            SiegeWorksPhase.Parley => "Unterhandlung",
            SiegeWorksPhase.Victory => "Sieg",
            SiegeWorksPhase.Defeat => "Niederlage",
            _ => ""
        };
        string resolveSign = QualitativeResolveLabel(camp);
        float x = 14f, y = 10f, h = 30f;

        // Phase + Qualitative Enemy Camp Resolve Sign (NO raw Resolve number!)
        string mainLine = $"Schanzwerk · {phaseDe} · {resolveSign}";
        float mainW = Math.Max(310f, font.GetStringSize(mainLine, HorizontalAlignment.Left, -1, 12).X + 24f);
        c.DrawRect(new Rect2(x, y, mainW, h), Bg);
        c.DrawRect(new Rect2(x, y, 3f, h), Gold);
        c.DrawString(font, new Vector2(x + 12f, y + 20f), mainLine, HorizontalAlignment.Left, -1, 12, Pale);
        x += mainW + 6f;

        // Garrison Morale Banner
        float morFrac = (float)Math.Clamp(works.GarrisonMorale / 100.0, 0.0, 1.0);
        Color morCol = morFrac > 0.55f ? Good : morFrac > 0.30f ? Warn : Bad;
        var morRect = new Rect2(x, y, 114f, h);
        c.DrawRect(morRect, Bg);
        c.DrawRect(new Rect2(x + 2f, y + 3f, Math.Max(0f, (morRect.Size.X - 4f) * morFrac), h - 6f), new Color(morCol, 0.85f));
        DrawCentered(c, font, morRect, $"Moral {works.GarrisonMorale:0}%", 12, Pale);
        x += morRect.Size.X + 6f;

        // Keep HP bar
        float hpFrac = (float)Math.Clamp(sim.Waves.KeepHp / Math.Max(1.0, sim.Waves.KeepMaxHp), 0.0, 1.0);
        Color hpCol = hpFrac > 0.55f ? Good : hpFrac > 0.28f ? Warn : Bad;
        var hpRect = new Rect2(x, y, 118f, h);
        c.DrawRect(hpRect, Bg);
        c.DrawRect(new Rect2(x + 2f, y + 3f, Math.Max(0f, (hpRect.Size.X - 4f) * hpFrac), h - 6f), new Color(hpCol, 0.85f));
        DrawCentered(c, font, hpRect, $"Bergfried {hpFrac * 100f:0}%", 12, Pale);
        x += hpRect.Size.X + 6f;

        // Gold badge
        var goldRect = new Rect2(x, y, 82f, h);
        c.DrawRect(goldRect, Bg);
        c.DrawRect(goldRect, new Color(Gold, 0.5f), false, 1f);
        DrawCentered(c, font, goldRect, $"Gold {works.Gold}", 12, Gold);

        // Right-aligned speed controls + Castellan crisis toggle + Mode switch
        float rx = size.X - 14f;
        rx -= 62f;
        DrawButton(c, font, new Rect2(rx, y, 62f, h), "Modus", active: false, enabled: true, Gold, buttons, () => ToggleModeClicked?.Invoke());
        rx -= 6f;

        foreach (int sp in new[] { 4, 2, 1 })
        {
            rx -= 36f;
            int cap = sp;
            DrawButton(c, font, new Rect2(rx, y, 36f, h), $"{sp}×", active: speedMultiplier == sp, enabled: true, Gold, buttons, () => SpeedSelected?.Invoke(cap));
            rx -= 4f;
        }
        rx -= 4f;

        string autoLabel = works.CrisisAutoResolve ? "✓ Krisen an Kastellan übergeben" : "Krisen an Kastellan übergeben";
        float autoW = Math.Max(198f, font.GetStringSize(autoLabel, HorizontalAlignment.Left, -1, 11).X + 20f);
        rx -= autoW;
        DrawButton(c, font, new Rect2(rx, y, autoW, h), autoLabel, active: works.CrisisAutoResolve, enabled: true, Sky, buttons, () => ToggleCrisisAutoClicked?.Invoke(), fontSize: 11);
    }

    private void DrawSynergyStrip(Control c, Font font, SiegeWorksState works)
    {
        float x = 14f, y = 46f;
        SiegeTag[] tags = { SiegeTag.Fire, SiegeTag.Water, SiegeTag.Stone, SiegeTag.Gravity, SiegeTag.Archery, SiegeTag.Earthworks };
        foreach (var tag in tags)
        {
            int count = works.GetTagCount(tag);
            int tier = works.GetSynergyTier(tag);
            Color col = TagColor(tag);
            string label = $"{TagNameDe(tag)} {count}/2/4/6";
            float w = Math.Max(104f, font.GetStringSize(label, HorizontalAlignment.Left, -1, 11).X + 14f);
            var r = new Rect2(x, y, w, 22f);
            c.DrawRect(r, tier > 0 ? new Color(col, 0.24f) : Bg);
            c.DrawRect(r, tier > 0 ? new Color(col, 0.90f) : new Color(Dim, 0.28f), false, tier > 0 ? 1.5f : 1f);
            DrawCentered(c, font, r, label, 11, tier > 0 ? Pale : Dim);
            x += w + 5f;
        }

        // Cross-synergy chips
        foreach (var syn in works.ActiveCrossSynergies)
        {
            string chip = $"✦ {syn.Name}";
            float cw = font.GetStringSize(chip, HorizontalAlignment.Left, -1, 11).X + 16f;
            var r = new Rect2(x, y, cw, 22f);
            c.DrawRect(r, new Color(Gold, 0.22f));
            c.DrawRect(r, Gold, false, 1.2f);
            DrawCentered(c, font, r, chip, 11, Gold);
            x += cw + 5f;
        }
    }

    private void DrawLieutenantsStrip(Control c, Font font, Vector2 size, SiegeWorksState works)
    {
        float x = size.X - 14f, y = works.ActiveCrossSynergies.Count > 0 ? 74f : 46f;
        for (int i = works.Lieutenants.Count - 1; i >= 0; i--)
        {
            var lt = works.Lieutenants[i];
            string st = lt.Captured ? "gefangen" : lt.Alive ? $"St. {lt.Level}" : "gefallen";
            string txt = $"{lt.Name} ({st})";
            float w = font.GetStringSize(txt, HorizontalAlignment.Left, -1, 11).X + 18f;
            x -= w;
            var r = new Rect2(x, y, w, 22f);
            c.DrawRect(r, Bg);
            c.DrawRect(r, lt.Captured ? Warn : lt.Alive ? new Color(Sky, 0.6f) : Bad, false, 1f);
            DrawCentered(c, font, r, txt, 11, lt.Captured ? Warn : Pale);
            x -= 6f;
        }
    }

    private void DrawAssaultBanner(Control c, Font font, Vector2 size, SiegeSimulation sim)
    {
        string line = $"Sturmangriff läuft  ·  Feinde: {sim.Waves.AliveEnemyCount}  ·  Wächter: {sim.Waves.AliveDefenderCount}";
        float w = Math.Max(300f, font.GetStringSize(line, HorizontalAlignment.Left, -1, 13).X + 28f);
        var r = new Rect2(14f, size.Y - 46f, w, 30f);
        c.DrawRect(r, BgPanel);
        c.DrawRect(r, Ember, false, 1.5f);
        DrawCentered(c, font, r, line, 13, Pale);
    }

    private void DrawCounterWorkBar(
        Control c,
        Font font,
        Vector2 size,
        SiegeSimulation sim,
        SiegeWorksState works,
        List<(Rect2 Rect, Action Click)> buttons)
    {
        var active = works.Trenches.Where(t => t.Active).ToList();
        if (active.Count == 0) return;

        if (!active.Any(t => t.Id == selectedTrenchId))
            selectedTrenchId = active[0].Id;
        var target = active.First(t => t.Id == selectedTrenchId);

        float barW = Math.Min(size.X - 240f, 780f);
        float barH = 82f;
        float bx = 14f;
        float by = size.Y - barH - 16f;
        var panel = new Rect2(bx, by, barW, barH);
        c.DrawRect(panel, BgPanel);
        c.DrawRect(panel, new Color(Gold, 0.5f), false, 1.5f);

        // Trench selector chips
        float tx = bx + 12f;
        c.DrawString(font, new Vector2(tx, by + 20f), "Gegenwerke · Zielgraben:", HorizontalAlignment.Left, -1, 12, Gold);
        tx += 174f;
        float maxRight = bx + barW - 10f;
        float avail = Math.Max(120f, maxRight - tx);
        float maxPerChip = Math.Max(78f, (avail - (active.Count - 1) * 5f) / Math.Max(1, active.Count));
        foreach (var tr in active)
        {
            string bossTag = tr.BossKind != TrenchBossKind.None && !tr.BossDestroyed && active.Count <= 2 ? $" ★ {SiegeWorksState.BossLabelDe(tr.BossKind)}" : tr.BossKind != TrenchBossKind.None && !tr.BossDestroyed ? " ★" : "";
            string lbl = $"{SiegeCommander.FlankShort(tr.Flank)} ({tr.CompletedSegments}/{tr.Segments.Count - 1}){bossTag}";
            float tw = Math.Clamp(font.GetStringSize(lbl, HorizontalAlignment.Left, -1, 11).X + 18f, 78f, maxPerChip);
            if (tx + tw > maxRight) break;
            int tid = tr.Id;
            DrawButton(c, font, new Rect2(tx, by + 5f, tw, 22f), lbl, active: tr.Id == target.Id, enabled: true, Ember, buttons, () => selectedTrenchId = tid, fontSize: 11);
            tx += tw + 5f;
        }

        // Three explicit counter-work buttons: Flood, Counter-Mine, Sortie
        float wy = by + 34f;
        float btnW = (barW - 40f) / 3f;
        int floodCost = SiegeWorksState.CounterWorkFloodCost;
        int mineCost = works.GetCounterWorkMineCost();
        int sortieCost = SiegeWorksState.CounterWorkSortieCost;
        bool mineDiscounted = mineCost < SiegeWorksState.CounterWorkMineCost;
        bool inRange = target.HeadXY.Length <= SiegeWorksState.CounterWorkMaxRange;
        bool nw = target.Flank is FlankDir.North or FlankDir.West;
        double charge = sim.Water.ReservoirChargeFraction(nw);
        bool hasReservoir = charge >= 0.30;

        string floodSub = !inRange
            ? $"Noch zu weit ({target.HeadXY.Length:0} m > {SiegeWorksState.CounterWorkMaxRange:0} m)"
            : !hasReservoir
                ? $"Speicher zu niedrig ({charge * 100.0:0}% < 30%)"
                : "Stoppt Graben per Sturzflut";
        DrawActionCard(c, font, new Rect2(bx + 12f, wy, btnW, 38f),
            $"Fluten ({floodCost} G)",
            floodSub,
            inRange && hasReservoir && works.Gold >= floodCost, Sky, buttons, () => CounterWorkFloodClicked?.Invoke(target.Id));

        string mineSub = !inRange
            ? $"Noch zu weit ({target.HeadXY.Length:0} m)"
            : "Bringt Graben zum Einsturz";
        DrawActionCard(c, font, new Rect2(bx + 20f + btnW, wy, btnW, 38f),
            $"Gegenmine ({mineCost} G{(mineDiscounted ? " -50%" : "")})",
            mineSub,
            inRange && works.Gold >= mineCost, new Color(0.82f, 0.62f, 0.30f), buttons, () => CounterWorkMineClicked?.Invoke(target.Id));

        string sortieSub = !inRange
            ? $"Noch zu weit ({target.HeadXY.Length:0} m)"
            : target.BossKind != TrenchBossKind.None && !target.BossDestroyed
                ? $"Zerstört {SiegeWorksState.BossLabelDe(target.BossKind)} (−10 Wille)!"
                : "Brennt Grabenspitze nieder";
        DrawActionCard(c, font, new Rect2(bx + 28f + btnW * 2f, wy, btnW, 38f),
            $"Ausfall ({sortieCost} G)",
            sortieSub,
            inRange && works.Gold >= sortieCost, Ember, buttons, () => CounterWorkSortieClicked?.Invoke(target.Id));
    }

    private void DrawCrisisModal(
        Control c,
        Font font,
        Vector2 size,
        SiegeCrisisState crisis,
        List<(Rect2 Rect, Action Click)> buttons)
    {
        buttons.Clear();
        c.DrawRect(new Rect2(Vector2.Zero, size), new Color(0.02f, 0.02f, 0.04f, 0.56f));
        float mw = Math.Min(760f, size.X - 60f);
        float mh = 328f;
        float mx = (size.X - mw) * 0.5f;
        float my = (size.Y - mh) * 0.5f;
        var panel = new Rect2(mx, my, mw, mh);
        c.DrawRect(panel, BgPanel);
        c.DrawRect(panel, Bad, false, 2.5f);

        DrawCentered(c, font, new Rect2(mx, my + 12f, mw, 30f), $"KRISE: {crisis.Title}", 22, Warn);
        DrawCentered(c, font, new Rect2(mx, my + 42f, mw, 20f), "Simulation pausiert — kein Zeitlimit", 12, Dim);
        c.DrawMultilineString(font, new Vector2(mx + 28f, my + 86f), crisis.Description, HorizontalAlignment.Center, mw - 56f, 14, 3, Pale);

        float cw = (mw - 72f) * 0.5f;
        float ch = 128f;
        float cy = my + 132f;

        DrawOrderCard(c, font, new Rect2(mx + 24f, cy, cw, ch), $"[1]  {crisis.OrderATitle}", crisis.OrderADesc, Sky, buttons, () => CrisisOrderClicked?.Invoke(true));
        DrawOrderCard(c, font, new Rect2(mx + 48f + cw, cy, cw, ch), $"[2]  {crisis.OrderBTitle}", crisis.OrderBDesc, Ember, buttons, () => CrisisOrderClicked?.Invoke(false));

        DrawButton(c, font, new Rect2(mx + mw * 0.5f - 170f, my + mh - 46f, 340f, 30f),
            "An Kastellan übergeben (sofort lösen)", active: false, enabled: true, Sky, buttons, () => ToggleCrisisAutoClicked?.Invoke(), fontSize: 12);
    }

    private void DrawParleyModal(
        Control c,
        Font font,
        Vector2 size,
        SiegeSimulation sim,
        SiegeWorksState works,
        List<(Rect2 Rect, Action Click)> buttons)
    {
        buttons.Clear();
        c.DrawRect(new Rect2(Vector2.Zero, size), new Color(0.02f, 0.03f, 0.05f, 0.52f));
        float mw = Math.Min(980f, size.X - 48f);
        float mh = Math.Min(590f, size.Y - 96f);
        float mx = (size.X - mw) * 0.5f;
        float my = Math.Max(78f, (size.Y - mh) * 0.5f);
        var panel = new Rect2(mx, my, mw, mh);
        c.DrawRect(panel, BgPanel);
        c.DrawRect(panel, Gold, false, 2.0f);

        string stepTxt = works.Parley.Step switch
        {
            SiegeWorksParleyStep.Herald => "Schritt 1/3: Forderung des Herolds",
            SiegeWorksParleyStep.Draft => "Schritt 2/3: Kartenwahl (Draft)",
            SiegeWorksParleyStep.Build => "Schritt 3/3: Ausbau der 10 Bauplätze",
            _ => "Unterhandlung"
        };
        c.DrawString(font, new Vector2(mx + 24f, my + 30f), $"Unterhandlung — {stepTxt}", HorizontalAlignment.Left, -1, 18, Gold);
        DrawRight(c, font, new Vector2(mx + mw - 24f, my + 30f), $"Gold: {works.Gold}  ·  Ohne Zeitlimit", 13, Pale);
        c.DrawLine(new Vector2(mx + 18f, my + 42f), new Vector2(mx + mw - 18f, my + 42f), new Color(Gold, 0.35f), 1f);

        switch (works.Parley.Step)
        {
            case SiegeWorksParleyStep.Herald:
                DrawParleyHerald(c, font, new Rect2(mx + 20f, my + 52f, mw - 40f, mh - 70f), works, buttons);
                break;
            case SiegeWorksParleyStep.Draft:
                DrawParleyDraft(c, font, new Rect2(mx + 20f, my + 52f, mw - 40f, mh - 70f), works, buttons);
                break;
            case SiegeWorksParleyStep.Build:
                DrawParleyBuild(c, font, new Rect2(mx + 20f, my + 52f, mw - 40f, mh - 70f), works, buttons);
                break;
        }
    }

    private void DrawParleyHerald(Control c, Font font, Rect2 area, SiegeWorksState works, List<(Rect2 Rect, Action Click)> buttons)
    {
        float leftW = area.Size.X * 0.48f;
        float rightX = area.Position.X + leftW + 18f;
        float rightW = area.Size.X - leftW - 18f;

        // Left: Herald Intelligence preview
        var intelRect = new Rect2(area.Position.X, area.Position.Y, leftW, 250f);
        c.DrawRect(intelRect, BgCard);
        c.DrawRect(intelRect, new Color(Sky, 0.5f), false, 1f);
        c.DrawString(font, new Vector2(intelRect.Position.X + 14f, intelRect.Position.Y + 24f), "Aufklärung des Herolds (nächster Vortrieb)", HorizontalAlignment.Left, -1, 14, Sky);
        string flanks = works.HeraldIntel.UpcomingFlanks.Count > 0
            ? string.Join(", ", works.HeraldIntel.UpcomingFlanks.Select(SiegeCommander.FlankShort))
            : "Unbekannt";
        float iy = intelRect.Position.Y + 48f;
        c.DrawString(font, new Vector2(intelRect.Position.X + 14f, iy), $"Flanken: {flanks}", HorizontalAlignment.Left, -1, 13, Pale);
        iy += 24f;
        c.DrawMultilineString(font, new Vector2(intelRect.Position.X + 14f, iy), $"Verbände: {works.HeraldIntel.PlannedUnitSummary}", HorizontalAlignment.Left, leftW - 28f, 12, 3, Dim);
        iy += 58f;
        if (!string.IsNullOrEmpty(works.HeraldIntel.BossWarning))
        {
            c.DrawMultilineString(font, new Vector2(intelRect.Position.X + 14f, iy), works.HeraldIntel.BossWarning, HorizontalAlignment.Left, leftW - 28f, 12, 3, Warn);
            iy += 56f;
        }
        if (!string.IsNullOrEmpty(works.HeraldIntel.AdaptiveCounterNote))
        {
            c.DrawMultilineString(font, new Vector2(intelRect.Position.X + 14f, iy), works.HeraldIntel.AdaptiveCounterNote, HorizontalAlignment.Left, leftW - 28f, 12, 3, Ember);
        }

        // Right: Last Assault Damage Breakdown
        var dmgRect = new Rect2(rightX, area.Position.Y, rightW, 250f);
        c.DrawRect(dmgRect, BgCard);
        c.DrawRect(dmgRect, new Color(Gold, 0.45f), false, 1f);
        c.DrawString(font, new Vector2(dmgRect.Position.X + 14f, dmgRect.Position.Y + 24f), "Schadensbilanz des letzten Sturms", HorizontalAlignment.Left, -1, 14, Gold);
        DrawBreakdownBars(c, font, new Rect2(dmgRect.Position.X + 14f, dmgRect.Position.Y + 48f, rightW - 28f, 188f), works.LastAssaultBreakdown);

        // Bottom: 3 Herald choices
        float cy = area.Position.Y + 272f;
        float ch = Math.Max(140f, area.Size.Y - 280f);
        float bw = (area.Size.X - 32f) / 3f;
        bool canTribute = works.Gold >= works.Parley.TributeCost;
        bool hasCaptured = works.Lieutenants.Any(l => l.Alive && l.Captured);

        DrawOrderCard(c, font, new Rect2(area.Position.X, cy, bw, ch),
            $"Tribut zahlen ({works.Parley.TributeCost} G)",
            "Die nächsten Gräben graben deutlich langsamer, aber der Feindwille steigt.",
            canTribute ? Gold : Dim, buttons, canTribute ? () => HeraldChoiceClicked?.Invoke(HeraldChoice.PayTribute) : null, enabled: canTribute);

        DrawOrderCard(c, font, new Rect2(area.Position.X + bw + 16f, cy, bw, ch),
            "Ablehnen",
            "Moral +10 und höherer Willensverlust bei Abwehr — nächster Sturm fällt härter aus.",
            Ember, buttons, () => HeraldChoiceClicked?.Invoke(HeraldChoice.Refuse));

        string exchDesc = hasCaptured
            ? "Befreit deinen gefangenen Offizier, sammelt +2 Wächter und senkt den Feindwillen (−5)."
            : "Sammelt +2 Wächter und senkt den Feindwillen (−5).";
        DrawOrderCard(c, font, new Rect2(area.Position.X + (bw + 16f) * 2f, cy, bw, ch),
            "Gefangene tauschen",
            exchDesc,
            Sky, buttons, () => HeraldChoiceClicked?.Invoke(HeraldChoice.ExchangePrisoners));
    }

    private void DrawParleyDraft(Control c, Font font, Rect2 area, SiegeWorksState works, List<(Rect2 Rect, Action Click)> buttons)
    {
        float cw = (area.Size.X - 32f) / 3f;
        float ch = Math.Min(300f, area.Size.Y - 96f);
        for (int i = 0; i < works.Parley.Offers.Count; i++)
        {
            var offer = works.Parley.Offers[i];
            float x = area.Position.X + i * (cw + 16f);
            float y = area.Position.Y + 12f;
            var r = new Rect2(x, y, cw, ch);
            Color col = TagColor(offer.Card.PrimaryTag);
            c.DrawRect(r, BgCard);
            c.DrawRect(r, offer.Locked ? Gold : col, false, offer.Locked ? 2.2f : 1.5f);

            c.DrawString(font, new Vector2(x + 14f, y + 28f), offer.Card.Name, HorizontalAlignment.Left, -1, 16, Pale);
            string tagsTxt = offer.Card.SecondaryTag.HasValue
                ? $"{TagNameDe(offer.Card.PrimaryTag)} · {TagNameDe(offer.Card.SecondaryTag.Value)}"
                : TagNameDe(offer.Card.PrimaryTag);
            c.DrawString(font, new Vector2(x + 14f, y + 50f), tagsTxt, HorizontalAlignment.Left, -1, 12, col);
            c.DrawMultilineString(font, new Vector2(x + 14f, y + 80f), offer.Card.Description, HorizontalAlignment.Left, cw - 28f, 13, 4, Dim);

            int idx = i;
            bool canBuy = !offer.Purchased && works.Gold >= offer.Card.Cost;
            DrawButton(c, font, new Rect2(x + 14f, y + ch - 84f, cw - 28f, 34f),
                $"Wählen ({offer.Card.Cost} G)", active: false, enabled: canBuy, Good, buttons, () => DraftPickClicked?.Invoke(idx));
            DrawButton(c, font, new Rect2(x + 14f, y + ch - 44f, cw - 28f, 28f),
                offer.Locked ? "Gesperrt (Lösen)" : "Sperren", active: offer.Locked, enabled: !offer.Purchased, Gold, buttons, () => DraftLockClicked?.Invoke(idx));
        }

        float by = area.Position.Y + ch + 30f;
        int rrCost = works.Parley.NextRerollCost;
        DrawButton(c, font, new Rect2(area.Position.X, by, 260f, 40f),
            $"Neu würfeln ({rrCost} G)", active: false, enabled: works.Gold >= rrCost, Sky, buttons, () => DraftRerollClicked?.Invoke());
        DrawButton(c, font, new Rect2(area.Position.X + area.Size.X - 280f, by, 280f, 40f),
            $"Überspringen (+{works.Parley.SkipGoldReward} G)", active: false, enabled: true, Gold, buttons, () => DraftSkipClicked?.Invoke());
    }

    private void DrawParleyBuild(Control c, Font font, Rect2 area, SiegeWorksState works, List<(Rect2 Rect, Action Click)> buttons)
    {
        float colW = (area.Size.X - 18f) * 0.5f;
        float rowH = Math.Clamp((area.Size.Y - 96f) / 5f - 8f, 52f, 74f);
        for (int i = 0; i < works.BuildSpots.Count; i++)
        {
            var spot = works.BuildSpots[i];
            int col = i / 5;
            int row = i % 5;
            float x = area.Position.X + col * (colW + 18f);
            float y = area.Position.Y + row * (rowH + 8f);
            var r = new Rect2(x, y, colW, rowH);
            c.DrawRect(r, BgCard);
            c.DrawRect(r, spot.IsUpgraded ? Good : new Color(Dim, 0.3f), false, 1f);

            string status = spot.IsUpgraded ? $"Ausgebaut: {spot.PathName(spot.ChosenPath)}" : "Unbebaut";
            c.DrawString(font, new Vector2(x + 12f, y + 20f), $"{spot.Name}  ·  {status}", HorizontalAlignment.Left, -1, 12, spot.IsUpgraded ? Good : Pale);

            if (!spot.IsUpgraded)
            {
                float bw = (colW - 30f) * 0.5f;
                int si = spot.Index;
                DrawButton(c, font, new Rect2(x + 10f, y + 32f, bw, 32f),
                    $"{spot.NameA} ({spot.CostA} G)", active: false, enabled: works.Gold >= spot.CostA, Sky, buttons, () => BuildSpotUpgradeClicked?.Invoke(si, BuildSpotPath.PathA));
                DrawButton(c, font, new Rect2(x + 20f + bw, y + 32f, bw, 32f),
                    $"{spot.NameB} ({spot.CostB} G)", active: false, enabled: works.Gold >= spot.CostB, Ember, buttons, () => BuildSpotUpgradeClicked?.Invoke(si, BuildSpotPath.PathB));
            }
        }

        float finY = area.Position.Y + 5 * (rowH + 8f) + 14f;
        DrawButton(c, font, new Rect2(area.Position.X + area.Size.X - 280f, finY, 280f, 44f),
            "Unterhandlung beenden", active: true, enabled: true, Gold, buttons, () => FinishParleyClicked?.Invoke());
    }

    private void DrawEndOverlay(Control c, Font font, Vector2 size, SiegeWorksState works, List<(Rect2 Rect, Action Click)> buttons)
    {
        buttons.Clear();
        c.DrawRect(new Rect2(Vector2.Zero, size), new Color(0.02f, 0.02f, 0.04f, 0.68f));
        float mw = Math.Min(820f, size.X - 50f);
        float mh = Math.Min(540f, size.Y - 80f);
        float mx = (size.X - mw) * 0.5f;
        float my = (size.Y - mh) * 0.5f;
        var panel = new Rect2(mx, my, mw, mh);
        bool win = works.Phase == SiegeWorksPhase.Victory;
        c.DrawRect(panel, BgPanel);
        c.DrawRect(panel, win ? Good : Bad, false, 2.5f);

        DrawCentered(c, font, new Rect2(mx, my + 12f, mw, 36f),
            win ? "SIEG — Der Belagerer zieht ab!" : "NIEDERLAGE — Die Festung fiel",
            22, win ? Good : Bad);

        c.DrawString(font, new Vector2(mx + 26f, my + 70f), "Chronik der Belagerung", HorizontalAlignment.Left, -1, 15, Gold);
        float cy = my + 94f;
        foreach (var sentence in works.Chronicle.BuildSummarySentences(works))
        {
            c.DrawMultilineString(font, new Vector2(mx + 26f, cy), $"• {sentence}", HorizontalAlignment.Left, mw * 0.56f, 12, 3, Pale);
            cy += 42f;
        }

        // Cumulative breakdown on right side
        float rx = mx + mw * 0.62f;
        float rw = mw * 0.34f;
        c.DrawString(font, new Vector2(rx, my + 70f), "Gesamt-Schadensbilanz", HorizontalAlignment.Left, -1, 15, Gold);
        DrawBreakdownBars(c, font, new Rect2(rx, my + 90f, rw, 220f), works.CumulativeBreakdown);

        DrawButton(c, font, new Rect2(mx + mw * 0.5f - 120f, my + mh - 60f, 240f, 42f),
            "Neue Belagerung", active: true, enabled: true, Gold, buttons, () => RestartClicked?.Invoke());
    }

    private static void DrawBreakdownBars(Control c, Font font, Rect2 area, AssaultDamageBreakdown b)
    {
        var rows = new (string Label, int Val, Color Col)[]
        {
            ("Bogen", b.Archer, new Color(0.46f, 0.84f, 0.44f)),
            ("Flut & Graben", b.Water, Sky),
            ("Einsturz & Fels", b.Crush, new Color(0.76f, 0.74f, 0.68f)),
            ("Pech & Feuer", b.Fire, Ember),
            ("Nahkampf", b.Melee, Gold),
            ("Eigenbeschuss", b.FriendlyFire, Bad)
        };
        int max = Math.Max(1, rows.Max(r => r.Val));
        int total = Math.Max(1, b.TotalKills);
        float y = area.Position.Y;
        float rh = 28f;
        foreach (var (lbl, val, col) in rows)
        {
            float pct = b.TotalKills == 0 ? 0f : 100f * val / total;
            c.DrawString(font, new Vector2(area.Position.X, y + 14f), lbl, HorizontalAlignment.Left, -1, 11, Dim);
            float bx = area.Position.X + 102f;
            float bw = Math.Max(60f, area.Size.X - 178f);
            c.DrawRect(new Rect2(bx, y + 4f, bw, 14f), new Color(0.04f, 0.05f, 0.07f, 0.9f));
            c.DrawRect(new Rect2(bx, y + 4f, bw * val / max, 14f), col);
            DrawRight(c, font, new Vector2(area.Position.X + area.Size.X, y + 14f), $"{val} ({pct:0}%)", 11, Pale);
            y += rh;
        }
    }

    private static void DrawCentered(Control c, Font font, Rect2 rect, string text, int size, Color col)
    {
        Vector2 ts = font.GetStringSize(text, HorizontalAlignment.Left, -1, size);
        float tx = rect.Position.X + (rect.Size.X - ts.X) * 0.5f;
        float ty = rect.Position.Y + (rect.Size.Y + size * 0.72f) * 0.5f;
        c.DrawString(font, new Vector2(tx, ty), text, HorizontalAlignment.Left, -1, size, col);
    }

    private static void DrawRight(Control c, Font font, Vector2 rightBaseline, string text, int size, Color col)
    {
        float w = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        c.DrawString(font, new Vector2(rightBaseline.X - w, rightBaseline.Y), text, HorizontalAlignment.Left, -1, size, col);
    }

    private static void DrawButton(
        Control c,
        Font font,
        Rect2 rect,
        string label,
        bool active,
        bool enabled,
        Color accent,
        List<(Rect2 Rect, Action Click)> buttons,
        Action onClick,
        int fontSize = 12)
    {
        c.DrawRect(rect, !enabled ? BgDisabled : active ? new Color(accent, 0.30f) : Bg);
        c.DrawRect(rect, !enabled ? new Color(Dim, 0.25f) : active ? accent : new Color(accent, 0.55f), false, active ? 1.8f : 1f);
        DrawCentered(c, font, rect, label, fontSize, !enabled ? Dim : Pale);
        if (enabled)
            buttons.Add((rect, onClick));
    }

    private static void DrawActionCard(
        Control c,
        Font font,
        Rect2 rect,
        string title,
        string sub,
        bool enabled,
        Color accent,
        List<(Rect2 Rect, Action Click)> buttons,
        Action onClick)
    {
        c.DrawRect(rect, enabled ? new Color(accent, 0.16f) : BgDisabled);
        c.DrawRect(rect, enabled ? new Color(accent, 0.85f) : new Color(Dim, 0.25f), false, 1.3f);
        c.DrawString(font, new Vector2(rect.Position.X + 10f, rect.Position.Y + 16f), title, HorizontalAlignment.Left, -1, 12, enabled ? Pale : Dim);
        c.DrawString(font, new Vector2(rect.Position.X + 10f, rect.Position.Y + 31f), sub, HorizontalAlignment.Left, -1, 10, enabled ? Dim : new Color(Dim, 0.55f));
        if (enabled)
            buttons.Add((rect, onClick));
    }

    private static void DrawOrderCard(
        Control c,
        Font font,
        Rect2 rect,
        string title,
        string desc,
        Color accent,
        List<(Rect2 Rect, Action Click)> buttons,
        Action? onClick,
        bool enabled = true)
    {
        c.DrawRect(rect, enabled ? new Color(accent, 0.14f) : BgDisabled);
        c.DrawRect(rect, enabled ? accent : new Color(Dim, 0.3f), false, enabled ? 1.8f : 1f);
        c.DrawString(font, new Vector2(rect.Position.X + 16f, rect.Position.Y + 30f), title, HorizontalAlignment.Left, -1, 15, enabled ? Pale : Dim);
        c.DrawMultilineString(font, new Vector2(rect.Position.X + 16f, rect.Position.Y + 56f), desc, HorizontalAlignment.Left, rect.Size.X - 32f, 12, 5, enabled ? Dim : new Color(Dim, 0.6f));
        if (enabled && onClick != null)
            buttons.Add((rect, onClick));
    }
}
