using Godot;
using LanternLane.Vigil.Core.Stillwacht;

namespace LanternLane.Vigil.Godot.Stillwacht;

/// <summary>
/// Polished German HUD &amp; screen renderer for Stillwacht 2D ("Tusche &amp; Laternenlicht").
/// Includes painted hero portraits, live noise/AP hover previews synced with StillwachtArena,
/// anchored hover tooltips for map nodes / relics / statuses, audio toggle, and ornate brass-ink frames.
/// </summary>
public sealed partial class StillwachtHud : Control
{
    private readonly List<(Rect2 Rect, Action Click)> buttons = [];
    private Font font = null!;
    private Font boldFont = null!;
    private int rewardHeroIdx;
    private int shopHeroIdx;
    private float time;
    private string? localTipTitle;
    private string? localTipBody;

    public StillwachtEngine? Engine { get; set; }
    public StillwachtArt? Art { get; set; }
    public StillwachtArena? Arena { get; set; }
    public Vector2 MousePos { get; set; }
    public bool Paused { get; set; }
    public int AudioLevel { get; set; } = 2; // 2=An, 1=Leise, 0=Aus
    public Action? OnToggleAudio { get; set; }
    public Action? OnRequestRestart { get; set; }
    public Action? OnRequestQuit { get; set; }
    public Action? OnStateMutated { get; set; }

    private static readonly Color InkPanel = new(0.058f, 0.054f, 0.066f, 0.95f);
    private static readonly Color InkCard = new(0.098f, 0.090f, 0.106f, 0.96f);
    private static readonly Color InkHover = new(0.165f, 0.145f, 0.155f, 0.98f);
    private static readonly Color InkDisabled = new(0.068f, 0.066f, 0.074f, 0.68f);
    private static readonly Color Brass = new(0.90f, 0.72f, 0.34f);
    private static readonly Color BrassDim = new(0.46f, 0.38f, 0.24f);
    private static readonly Color Parchment = new(0.95f, 0.91f, 0.83f);
    private static readonly Color Muted = new(0.70f, 0.66f, 0.60f);
    private static readonly Color Sage = new(0.46f, 0.84f, 0.56f);
    private static readonly Color Crimson = new(0.94f, 0.36f, 0.32f);
    private static readonly Color Violet = new(0.80f, 0.60f, 0.96f);
    private static readonly Color Iron = new(0.56f, 0.78f, 0.94f);
    private static readonly Color Flame = new(0.98f, 0.56f, 0.22f);

    public override void _Ready()
    {
        Size = StillwachtStage.Screen;
        MouseFilter = MouseFilterEnum.Ignore;
        font = new SystemFont { FontNames = ["Georgia", "Palatino Linotype", "DejaVu Serif", "Segoe UI", "serif"], FontWeight = 500 };
        boldFont = new SystemFont { FontNames = ["Georgia", "Palatino Linotype", "DejaVu Serif", "Segoe UI", "serif"], FontWeight = 700 };
    }

    public void Pass(float dt)
    {
        time += dt;
        QueueRedraw();
    }

    public bool TryClick(Vector2 pos)
    {
        for (int i = buttons.Count - 1; i >= 0; i--)
        {
            if (buttons[i].Rect.HasPoint(pos))
            {
                buttons[i].Click();
                OnStateMutated?.Invoke();
                QueueRedraw();
                return true;
            }
        }
        return false;
    }

    private void AddButton(Rect2 rect, Action onClick, bool enabled = true)
    {
        if (enabled) buttons.Add((rect, onClick));
    }

    private string AudioLabel => AudioLevel switch { 2 => "Ton: An", 1 => "Ton: Leise", _ => "Ton: Aus" };

    public override void _Draw()
    {
        buttons.Clear();
        localTipTitle = null;
        localTipBody = null;

        var eng = Engine;
        if (eng is null) return;
        var s = eng.State;

        if (Arena is not null && s.Screen != StillwachtScreen.Combat)
            Arena.HoveredWeaponIdx = -1;

        if (s.Screen == StillwachtScreen.Select)
        {
            DrawSelectScreen(eng);
        }
        else if (s.Screen == StillwachtScreen.Combat && s.Combat is not null)
        {
            // Determine hovered weapon FIRST so Top Bar Noise/AP previews & Arena HP previews stay 100% in sync!
            var hoveredPreview = DetectHoveredWeaponPreview(eng, s.Combat);
            DrawCombatTopBar(eng, s.Combat, hoveredPreview);
            DrawCombatDock(eng, s.Combat);
        }
        else
        {
            DrawTopResourceBar(eng);
            switch (s.Screen)
            {
                case StillwachtScreen.Map: DrawMapScreen(eng); break;
                case StillwachtScreen.Reward: DrawRewardModal(eng); break;
                case StillwachtScreen.Talent: DrawTalentModal(eng); break;
                case StillwachtScreen.Mod: DrawModModal(eng); break;
                case StillwachtScreen.Quirk: DrawQuirkModal(eng); break;
                case StillwachtScreen.Shop: DrawShopModal(eng); break;
                case StillwachtScreen.Camp: DrawCampModal(eng); break;
                case StillwachtScreen.Sabotage: DrawSabotageModal(eng); break;
                case StillwachtScreen.Event: DrawEventModal(eng); break;
                case StillwachtScreen.Victory:
                case StillwachtScreen.Defeat: DrawEndOverlay(eng); break;
            }
        }

        if (Paused)
        {
            buttons.Clear();
            DrawPauseOverlay(eng);
        }
        else
        {
            string? tipT = localTipTitle ?? (s.Screen == StillwachtScreen.Combat ? Arena?.TooltipTitle : null);
            string? tipB = localTipBody ?? (s.Screen == StillwachtScreen.Combat ? Arena?.TooltipBody : null);
            if (!string.IsNullOrEmpty(tipT) && !string.IsNullOrEmpty(tipB))
                DrawTooltip(tipT, tipB);
        }
    }

    // =========================================================================
    // 1. POLISHED HERO SELECTION & TITLE SCREEN
    // =========================================================================

    private void DrawSelectScreen(StillwachtEngine eng)
    {
        var s = eng.State;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.025f, 0.025f, 0.035f, 0.72f));

        // Ornate Title Crest Header
        DrawOrnatePanel(new Rect2(28f, 14f, 1224f, 92f), InkPanel, Brass, 2.0f, rivets: true);
        Text(boldFont, new Vector2(52f, 50f), "STILLWACHT", 32, Brass);
        Text(font, new Vector2(288f, 48f), "Zufallsfreies 2D Schleich-Taktik-RPG  ·  Tusche & Laternenlicht", 15, Parchment);
        Text(font, new Vector2(52f, 78f), "Kern-Kette: Öl + Wucht -> Ausgerutscht (Rückstoß & Markiert) -> Präzise -> Meuchelschlag!  2 Helden in 1 Reaktion = +1 AP.  Z = freies Undo.", 12, Sage);

        // Quick Trio Presets & Audio Toggle
        DrawUiButton(new Rect2(746f, 24f, 114f, 30f), "Ketten-Trio", () => eng.SetPresetParty("bellringer", "ashwitch", "nightblade"), 11);
        DrawUiButton(new Rect2(866f, 24f, 102f, 30f), "Schatten", () => eng.SetPresetParty("bellringer", "reaper", "scout"), 11);
        DrawUiButton(new Rect2(974f, 24f, 116f, 30f), "Öl + Pistole", () => eng.SetPresetParty("bellringer", "ashwitch", "gunner"), 11);
        DrawUiButton(new Rect2(1098f, 24f, 84f, 30f), AudioLabel, () => OnToggleAudio?.Invoke(), 11);
        DrawUiButton(new Rect2(1188f, 24f, 48f, 30f), "Esc", () => Paused = true, 11);

        // 6 Hero cards with bespoke hand-painted portraits (3x2 grid)
        for (int i = 0; i < StillwachtCatalog.Heroes.Count; i++)
        {
            var h = StillwachtCatalog.Heroes[i];
            int col = i % 3;
            int row = i / 3;
            Rect2 r = new(28f + col * 412f, 118f + row * 232f, 398f, 220f);
            int slotIdx = s.PickedIds.IndexOf(h.Id);
            bool picked = slotIdx >= 0;
            bool hov = r.HasPoint(MousePos);
            Color accent = StillwachtArena.ParseHex(h.AccentHex, Brass);

            DrawOrnatePanel(r, picked ? new Color(0.14f, 0.115f, 0.095f, 0.96f) : hov ? InkHover : InkCard, picked ? Brass : hov ? accent : BrassDim, picked ? 2.4f : 1.3f);
            DrawRect(new Rect2(r.Position.X + 1f, r.Position.Y + 1f, 5f, r.Size.Y - 2f), accent);

            // Painted Hero Portrait medallion on left of card
            Rect2 portBox = new(r.Position.X + 14f, r.Position.Y + 16f, 92f, 134f);
            DrawRect(portBox, new Color(0.045f, 0.042f, 0.052f, 0.92f));
            DrawRect(portBox, picked ? Brass : accent with { A = 0.65f }, false, 1.2f);
            var hTex = Art?.TryGetHero(h.Id);
            if (hTex is not null) DrawSpriteFitted(hTex, portBox.Grow(-4f));

            float tx = r.Position.X + 116f;
            float tw = r.Size.X - 126f;
            Text(boldFont, new Vector2(tx, r.Position.Y + 28f), h.Name, 17, Parchment);
            Text(font, new Vector2(tx, r.Position.Y + 46f), $"{h.Role} · {h.MaxHp} HP · {h.Armor} Rüst.", 11, accent);

            if (picked)
            {
                Rect2 badge = new(r.End.X - 82f, r.Position.Y + 10f, 72f, 22f);
                DrawRect(badge, new Color(0.30f, 0.22f, 0.09f, 0.96f));
                DrawRect(badge, Brass, false, 1.5f);
                TextCentered(boldFont, badge, StillwachtCatalog.PositionNames[slotIdx].ToUpperInvariant(), 10, Brass);
            }

            DrawWrapped(font, new Vector2(tx, r.Position.Y + 68f), $"+ {h.Upside}", tw, 11, Sage, 3);
            DrawWrapped(font, new Vector2(tx, r.Position.Y + 118f), $"- {h.Downside}", tw, 11, Crimson, 2);

            string weapons = string.Join("  |  ", h.StartWeapons.Select(wid => StillwachtCatalog.Weapon(wid).Name));
            DrawRect(new Rect2(r.Position.X + 14f, r.End.Y - 40f, r.Size.X - 28f, 28f), new Color(0.045f, 0.042f, 0.055f, 0.92f));
            DrawRect(new Rect2(r.Position.X + 14f, r.End.Y - 40f, r.Size.X - 28f, 28f), BrassDim with { A = 0.55f }, false, 1f);
            Text(font, new Vector2(r.Position.X + 22f, r.End.Y - 21f), $"Startwaffen: {weapons}", 11, Parchment);

            AddButton(r, () => eng.TogglePickHero(h.Id));
        }

        // Bottom Party Lineup & Start Button
        DrawOrnatePanel(new Rect2(28f, 594f, 1224f, 110f), InkPanel, BrassDim, 1.5f);
        for (int i = 0; i < 3; i++)
        {
            Rect2 slot = new(44f + i * 282f, 610f, 270f, 78f);
            bool filled = i < s.PickedIds.Count;
            DrawOrnatePanel(slot, filled ? InkCard : InkDisabled, filled ? Brass : BrassDim);
            if (filled)
            {
                var hDef = StillwachtCatalog.Hero(s.PickedIds[i]);
                var hTex = Art?.TryGetHero(hDef.Id);
                if (hTex is not null) DrawSpriteFitted(hTex, new Rect2(slot.Position.X + 6f, slot.Position.Y + 6f, 44f, 66f));
                Text(boldFont, slot.Position + new Vector2(56f, 24f), $"{StillwachtCatalog.PositionNames[i]}: {hDef.Name}", 13, Parchment);
                Text(font, slot.Position + new Vector2(56f, 44f), $"Passiv: {StillwachtCatalog.PositionPassives[i].Name}", 11, Sage);
                Text(font, slot.Position + new Vector2(56f, 62f), $"{hDef.MaxHp} HP · {hDef.Armor} Rüst.", 10, Muted);
            }
            else
            {
                Text(boldFont, slot.Position + new Vector2(14f, 34f), $"{StillwachtCatalog.PositionNames[i]}: (Wähle Held)", 13, Muted);
                Text(font, slot.Position + new Vector2(14f, 54f), $"Passiv: {StillwachtCatalog.PositionPassives[i].Name}", 11, Sage);
            }
        }

        bool canStart = s.PickedIds.Count == 3;
        DrawUiButton(new Rect2(906f, 614f, 330f, 70f), canStart ? "In die Gassen starten ->" : $"Noch {3 - s.PickedIds.Count} Held(en) wählen", () => eng.StartRun(), 18, canStart, highlight: canStart);
    }

    // =========================================================================
    // 2. TOP RESOURCE BAR & ACT MAP (9-ROW HORIZONTAL DAG + TOOLTIPS)
    // =========================================================================

    private void DrawTopResourceBar(StillwachtEngine eng)
    {
        var s = eng.State;
        DrawRect(new Rect2(0f, 0f, Size.X, 54f), InkPanel);
        DrawLine(new Vector2(0f, 54f), new Vector2(Size.X, 54f), Brass, 1.5f);

        Text(boldFont, new Vector2(18f, 34f), $"STILLWACHT · Akt {s.Act}/2", 18, Brass);
        Text(boldFont, new Vector2(236f, 33f), $"Gold: {s.Gold} G", 14, Brass);
        Text(font, new Vector2(348f, 33f), $"Stufe {s.Level} ({s.Xp}/{s.Level * 22} XP)", 13, Parchment);
        Color unCol = s.Unrest >= 4 ? Crimson : s.Unrest >= 2 ? Flame : Sage;
        Text(boldFont, new Vector2(524f, 33f), $"Unruhe: {s.Unrest}/6" + (s.Unrest >= 4 ? " (SCHWARZMARKT!)" : ""), 13, unCol);
        Text(font, new Vector2(752f, 33f), $"Stille Siege: {s.QuietClears}", 13, Sage);
        if (s.NextAmbush) Text(boldFont, new Vector2(876f, 33f), "HINTERHALT!", 12, Brass);

        DrawUiButton(new Rect2(990f, 11f, 84f, 32f), AudioLabel, () => OnToggleAudio?.Invoke(), 11);
        DrawUiButton(new Rect2(1080f, 11f, 88f, 32f), "Hilfe (Esc)", () => Paused = true, 11);
        DrawUiButton(new Rect2(1174f, 11f, 90f, 32f), "Neuer Run", () => OnRequestRestart?.Invoke(), 11);
    }

    private void DrawMapScreen(StillwachtEngine eng)
    {
        var s = eng.State;
        var map = s.Map;
        if (map is null) return;

        DrawRect(new Rect2(0f, 54f, Size.X, Size.Y - 54f), new Color(0.025f, 0.025f, 0.036f, 0.78f));

        string banner = s.MapEvents.Count > 0 ? s.MapEvents[^1] : $"Akt {s.Act}: 8 Stationen bis zum Boss — auf Station 6 kannst du den Boss gezielt sabotieren!";
        DrawOrnatePanel(new Rect2(20f, 64f, 1240f, 38f), InkPanel, s.Unrest >= 4 ? Crimson : BrassDim);
        Text(font, new Vector2(34f, 88f), banner, 13, s.Unrest >= 4 ? new Color(1.0f, 0.74f, 0.68f) : Parchment);

        // 9-row horizontal DAG
        var reachable = eng.GetReachableIds().ToHashSet(StringComparer.Ordinal);
        var posById = new Dictionary<string, Vector2>(StringComparer.Ordinal);
        float startX = 84f;
        float stepX = 138.5f;
        float topY = 144f;
        float areaH = 382f;

        for (int r = 0; r < map.Rows.Count; r++)
        {
            var row = map.Rows[r];
            float x = startX + r * stepX;
            TextCentered(boldFont, new Rect2(x - 45f, 112f, 90f, 20f), r == 8 ? "BOSS" : r == 5 ? "SABOTAGE" : $"Station {r + 1}", 10, r is 5 or 8 ? Brass : Muted);
            for (int c = 0; c < row.Count; c++)
            {
                float frac = row.Count == 1 ? 0.5f : c / (float)(row.Count - 1);
                float y = topY + 34f + frac * (areaH - 68f);
                posById[row[c].Id] = new Vector2(x, y);
            }
        }

        // Draw edges
        foreach (var row in map.Rows)
        {
            foreach (var n in row)
            {
                Vector2 a = posById[n.Id];
                foreach (string tid in n.Next)
                {
                    if (!posById.TryGetValue(tid, out Vector2 b)) continue;
                    bool activeEdge = n.Id == map.CurrentNodeId && reachable.Contains(tid);
                    Color ec = activeEdge ? Brass : n.Visited ? new Color(0.56f, 0.50f, 0.42f, 0.66f) : new Color(0.32f, 0.30f, 0.34f, 0.55f);
                    DrawLine(a, b, ec, activeEdge ? 3.2f : 1.7f);
                }
            }
        }

        // Draw nodes with pulsing beacons and hover tooltips
        float pulse = 0.65f + 0.35f * Mathf.Sin(time * 4.8f);
        foreach (var row in map.Rows)
        {
            foreach (var n in row)
            {
                Vector2 p = posById[n.Id];
                bool isReach = reachable.Contains(n.Id);
                bool isCur = n.Id == map.CurrentNodeId;
                Rect2 nr = new(p.X - 56f, p.Y - 27f, 112f, 54f);
                bool hov = nr.HasPoint(MousePos);

                (string title, string sub, Color accent, string tipDesc) = DescribeMapNode(eng, n);
                if (hov)
                {
                    localTipTitle = $"Station {n.Row + 1}: {title}" + (isReach ? " (Erreichbar — Klick!)" : isCur ? " (Aktuelle Position)" : "");
                    localTipBody = tipDesc;
                }

                if (isReach)
                    DrawRect(nr.Grow(3.5f), Brass with { A = 0.22f * pulse });

                Color bg = isCur ? new Color(0.24f, 0.19f, 0.10f, 0.96f)
                    : isReach ? (hov ? InkHover : new Color(0.14f, 0.12f, 0.11f, 0.96f))
                    : n.Visited ? new Color(0.08f, 0.08f, 0.09f, 0.66f)
                    : InkPanel;
                Color border = isReach ? (hov ? Colors.White : Brass with { A = 0.78f + 0.22f * pulse })
                    : isCur ? Sage
                    : n.Visited ? new Color(0.32f, 0.30f, 0.28f, 0.55f)
                    : accent with { A = 0.68f };

                DrawOrnatePanel(nr, bg, border, isReach ? 2.4f : 1.3f);
                TextCentered(boldFont, new Rect2(nr.Position.X + 4f, nr.Position.Y + 6f, nr.Size.X - 8f, 18f), title, 11, n.Visited && !isCur ? Muted : accent);
                TextCentered(font, new Rect2(nr.Position.X + 4f, nr.Position.Y + 28f, nr.Size.X - 8f, 18f), sub, 9, isReach ? Parchment : Muted);

                if (isReach)
                {
                    string nodeId = n.Id;
                    AddButton(nr, () =>
                    {
                        Arena?.ResetCombatVisuals();
                        eng.EnterNode(nodeId);
                    });
                }
            }
        }

        // Bottom party + relics/talents strip with painted hero mini-portraits & tooltips
        DrawOrnatePanel(new Rect2(20f, 550f, 1240f, 156f), InkPanel, BrassDim, 1.5f);
        for (int i = 0; i < s.Party.Count; i++)
        {
            var h = s.Party[i];
            Rect2 pr = new(34f + i * 268f, 564f, 256f, 128f);
            DrawOrnatePanel(pr, InkCard, StillwachtArena.ParseHex(h.Def.AccentHex, BrassDim));

            var hTex = Art?.TryGetHero(h.Id);
            if (hTex is not null) DrawSpriteFitted(hTex, new Rect2(pr.Position.X + 6f, pr.Position.Y + 8f, 52f, 76f));

            Text(boldFont, pr.Position + new Vector2(64f, 22f), $"{StillwachtCatalog.PositionNames[i]}: {h.Name}", 12, Parchment);
            Text(font, pr.Position + new Vector2(64f, 40f), $"HP {h.Hp}/{h.MaxHp} · Rüst {h.Armor}", 11, Sage);
            var qDef = StillwachtCatalog.FindQuirk(h.QuirkId);
            Text(font, pr.Position + new Vector2(64f, 57f), qDef is not null ? $"Macke: {qDef.Name}" : "Keine Macke", 10, qDef is not null ? Violet : Muted);
            string wLine = string.Join(", ", h.Weapons.Select(w => w.Def.Name + (w.Mods.Count > 0 ? $" [+{w.Mods.Count}]" : "")));
            DrawWrapped(font, pr.Position + new Vector2(10f, 92f), wLine, pr.Size.X - 18f, 10, Muted, 2);

            if (pr.HasPoint(MousePos))
            {
                localTipTitle = $"{StillwachtCatalog.PositionNames[i]}: {h.Name}";
                localTipBody = $"Passiv: {StillwachtCatalog.PositionPassives[i].Desc}\nVorteil: {h.Def.Upside}" +
                    (qDef is not null ? $"\nMacke ({qDef.Name}): + {qDef.Upside} | - {qDef.Downside}" : "");
            }
        }

        // Relics, Talents & Sabotages summary box with hover tooltip
        Rect2 inv = new(844f, 564f, 402f, 128f);
        DrawOrnatePanel(inv, InkCard, BrassDim);
        string sabTxt = s.ActSabotages.Count > 0
            ? string.Join(", ", s.ActSabotages.Select(id => StillwachtCatalog.Sabotages[id].Badge))
            : "Keine (Reihe 6 bietet Boss-Sabotage)";
        Text(boldFont, inv.Position + new Vector2(10f, 20f), $"Sabotage: {sabTxt}", 11, s.ActSabotages.Count > 0 ? Sage : Muted);
        string relTxt = s.Relics.Count > 0 ? string.Join(", ", s.Relics.Select(r => r.Name)) : "Noch keine Relikte";
        DrawWrapped(font, inv.Position + new Vector2(10f, 42f), $"Relikte ({s.Relics.Count}): {relTxt}", inv.Size.X - 20f, 10, Brass, 2);
        string talTxt = s.Talents.Count > 0 ? string.Join(", ", s.Talents.Select(t => t.Name)) : "Noch keine Talente";
        DrawWrapped(font, inv.Position + new Vector2(10f, 84f), $"Talente ({s.Talents.Count}): {talTxt}", inv.Size.X - 20f, 10, Iron, 2);

        if (inv.HasPoint(MousePos) && (s.Relics.Count > 0 || s.Talents.Count > 0))
        {
            localTipTitle = "Aktive Relikte & Talente";
            var lines = s.Relics.Select(r => $"[Relikt] {r.Name}: {r.Desc}")
                .Concat(s.Talents.Select(t => $"[Talent] {t.Name}: {t.Desc}"));
            localTipBody = string.Join("\n", lines.Take(6));
        }
    }

    private static string ShortVenueLabel(string venueId) => venueId switch
    {
        "alley" => "Laternengasse",
        "canal_bridge" => "Nebelbrücke",
        "market_square" => "Nachtmarkt",
        "sewer_vault" => "Gewölbe",
        "watchhouse" => "Wachhaus-Vorhof",
        "foundry" => "Gießerei",
        "cloister" => "Kreuzgang",
        "rooftops" => "Sturm-Dächer",
        "clockworks" => "Uhrenstube",
        "belfry" => "Glockenturm",
        _ => "Gassenwache"
    };

    private static (string Title, string Sub, Color Accent, string Tip) DescribeMapNode(StillwachtEngine eng, MapNode n)
    {
        var venue = eng.GetEffectiveVenue(n);
        string vTag = $"Schauplatz: {venue.Name} ({venue.Subtitle})";
        string vShort = ShortVenueLabel(venue.Id);

        if (n.Status == MapNodeStatus.Patrol)
            return ("PATROUILLE!", vShort, Crimson, $"{vTag}\nDurch einen früheren Alarm rückt hier eine verstärkte 3er-Patrouille (+4 Start-Block) an — erzwingt Kampf!");
        return n.Kind switch
        {
            MapNodeKind.Boss => ("AKT-BOSS", vShort, Brass, $"{vTag}\nDer Akt-Boss! Sabotagen aus Station 6 schwächen diesen Kampf deutlich."),
            MapNodeKind.Elite => ("ELITE-WACHE", vShort, Flame, $"{vTag}\nSchweres Gefecht mit Wachsam-Gegenschlag (4 Schaden), aber +30 Gold & +26 XP."),
            MapNodeKind.Sabotage => ("SABOTAGE", n.SabotageId is not null ? StillwachtCatalog.Sabotages[n.SabotageId].ShortLabel : "Boss schwächen", Sage,
                n.SabotageId is not null ? $"Boss-Sabotage: {StillwachtCatalog.Sabotages[n.SabotageId].BossEffect}" : "Schwächt den Akt-Boss."),
            MapNodeKind.Warehouse => ("LAGER", "Gratis Beute!", Brass, "Ungesichertes Lager (durch Alarm entblößt): +32 Gold, +10 XP & Wahl aus Relikt/Waffe/Vorrat ohne Kampf!"),
            MapNodeKind.BlackMarket => ("SCHWARZMARKT", "Macken & Waffen", Violet, "Ab Unruhe 4 geöffnet: Schmuggelwaffen, Alarm-Relikte, Verband (14 G) & Helden-Macken prägen (10 G)!"),
            MapNodeKind.Shop => ("HÄNDLER", "Kaufen / Umbau", Brass, "Waffen & Relikte kaufen, Waffen verkaufen (50%), Waffe umbauen (20 G) oder Wache bestechen (-2 Unruhe)."),
            MapNodeKind.Camp => ("UNTERSCHLUPF", "Rast / Umbau", Sage, "Wähle 1 Aktion: +45% HP heilen, kostenlosen Waffen-Umbau schmieden oder Unruhe auf 0 senken."),
            MapNodeKind.Event => ("EREIGNIS", "Gassen-Begegnung", Iron, "Ein einzigartiges Gassen-Ereignis (inkl. Flüster-Kurpfuscher, Werkstatt, Nacht-Apotheke u.a.)."),
            _ => ("GEFECHT", vShort, Parchment, $"{vTag}\nReguläres Gefecht (+20 Gold, +18 XP; Stiller Sieg <= 3 Lärm gibt +12 Gold & Hinterhalt!).")
        };
    }

    // =========================================================================
    // 3. COMBAT TOP BAR (LIVE NOISE/AP HOVER PREVIEW) & TACTICAL WEAPON DOCK
    // =========================================================================

    private WeaponPreview? DetectHoveredWeaponPreview(StillwachtEngine eng, CombatState c)
    {
        int selHi = Math.Clamp(c.SelectedHero, 0, eng.State.Party.Count - 1);
        var hero = eng.State.Party[selHi];
        EnemyUnit? target = c.SelectedEnemy >= 0 && c.SelectedEnemy < c.Enemies.Count ? c.Enemies[c.SelectedEnemy] : null;
        bool propTargeted = c.SelectedProp && !c.Prop.Triggered;

        float dockLeft = 128f;
        float cardY = 524f;
        float cardH = 178f;
        int wCount = hero.Weapons.Count;
        float totalW = 804f;
        float gap = 10f;
        float cardW = Math.Min(262f, (totalW - gap * (Math.Max(1, wCount) - 1)) / Math.Max(1, wCount));

        int hoveredIdx = -1;
        WeaponPreview? hoveredPv = null;
        for (int wi = 0; wi < wCount; wi++)
        {
            Rect2 cr = new(dockLeft + wi * (cardW + gap), cardY, cardW, cardH);
            if (!cr.HasPoint(MousePos)) continue;
            var wSlot = hero.Weapons[wi];
            var w = wSlot.Def;
            bool targetingProp = propTargeted && w.Target != WeaponTarget.Self;
            bool disabled = wSlot.Used || w.Ap > c.Ap || hero.Hp <= 0 || (!targetingProp && w.Target == WeaponTarget.Enemy && (target is null || target.Hp <= 0 || eng.IsEnemyCovered(target)));
            if (!disabled)
            {
                hoveredIdx = wi;
                hoveredPv = eng.PreviewWeaponCard(hero, wSlot, target);
            }
            break;
        }

        if (Arena is not null) Arena.HoveredWeaponIdx = hoveredIdx;
        return hoveredPv;
    }

    private void DrawCombatTopBar(StillwachtEngine eng, CombatState c, WeaponPreview? hoverPv)
    {
        var s = eng.State;
        DrawRect(new Rect2(0f, 0f, Size.X, 62f), InkPanel);
        DrawLine(new Vector2(0f, 62f), new Vector2(Size.X, 62f), Brass, 1.5f);

        Text(boldFont, new Vector2(16f, 24f), $"Akt {s.Act} · Runde {c.Turn}" + (c.IsBoss ? " (BOSS)" : "") + $" · {s.Gold} G · Unr. {s.Unrest}/6", 13, Brass);
        Text(font, new Vector2(16f, 45f), c.Venue.Name, 11, Parchment);

        // Segmented Noise Bar (0..12) with LIVE Hover Preview!
        float nx = 310f;
        float ny = 10f;
        int fl = eng.NoiseFloor(c.Turn, c.IsBoss);
        int predNoise = c.Noise;
        if (hoverPv is not null && hoverPv.Noise != 0)
        {
            predNoise = hoverPv.Noise < 0
                ? (c.Noise >= 8 ? c.Noise : Math.Max(fl, c.Noise + hoverPv.Noise))
                : Math.Min(12, c.Noise + hoverPv.Noise);
        }

        string noiseHeader = predNoise != c.Noise
            ? $"LÄRM {c.Noise} -> {predNoise}/12  (Uhr-Boden {fl})"
            : $"LÄRM {c.Noise}/12  (Peak {c.PeakNoise} · Uhr-Boden {fl})";
        Color nhCol = predNoise >= 8 ? Crimson : predNoise >= 4 ? Flame : Sage;
        Text(boldFont, new Vector2(nx, ny + 12f), noiseHeader, 11, nhCol);

        float pulse = 0.55f + 0.45f * Mathf.Sin(time * 9.5f);
        for (int seg = 0; seg < 12; seg++)
        {
            Rect2 sr = new(nx + seg * 25f, ny + 19f, 22f, 18f);
            bool filled = seg < c.Noise;
            bool floored = seg < fl;
            bool addedPreview = predNoise > c.Noise && seg >= c.Noise && seg < predNoise;
            bool removedPreview = predNoise < c.Noise && seg >= predNoise && seg < c.Noise;
            Color sc = seg >= 7 ? Crimson : seg >= 3 ? Flame : Sage;

            if (addedPreview) DrawRect(sr, sc with { A = pulse });
            else if (removedPreview) DrawRect(sr, Sage with { A = pulse });
            else DrawRect(sr, filled ? sc : floored ? new Color(0.28f, 0.24f, 0.16f) : new Color(0.11f, 0.10f, 0.12f));

            DrawRect(sr, seg is 3 or 7 or 11 ? Parchment : BrassDim, false, seg is 3 or 7 or 11 ? 1.6f : 1f);
        }
        Text(font, new Vector2(nx + 76f, ny + 48f), "4:Hund", 9, Flame);
        Text(font, new Vector2(nx + 174f, ny + 48f), "8:ALARM", 9, Crimson);
        Text(font, new Vector2(nx + 266f, ny + 48f), "12:JAGD", 9, Crimson);

        // Team AP Gems with LIVE "+1 AP KETTE!" hover gem!
        float apX = 636f;
        bool chainPreview = hoverPv?.GrantsChainAp == true;
        Text(boldFont, new Vector2(apX, 24f), chainPreview ? $"AP: {c.Ap} (KETTE +1!)" : $"TEAM-AP: {c.Ap}/{c.MaxAp}", 12, chainPreview ? Sage : Brass);
        int gemCount = Math.Max(c.MaxAp, c.Ap);
        for (int i = 0; i < gemCount; i++)
        {
            Vector2 center = new(apX + 12f + i * 22f, 43f);
            bool spentPreview = hoverPv is not null && !chainPreview && i == c.Ap - 1;
            Color gc = i < c.Ap ? (spentPreview ? Brass with { A = 0.45f * pulse } : Brass) : new Color(0.18f, 0.17f, 0.18f);
            DrawCircle(center, 8f, gc);
            DrawArc(center, 8f, 0f, Mathf.Tau, 16, chainPreview && i == c.Ap - 1 ? Sage : Parchment with { A = 0.6f }, 1.2f);
        }

        // Action Controls: Undo (Z), Swap (S), End Turn (Space), Audio, Esc
        bool canUndo = s.UndoStack.Count > 0;
        DrawUiButton(new Rect2(780f, 13f, 102f, 36f), $"Undo (Z) [{s.UndoStack.Count}]", () => eng.UndoAction(), 11, canUndo);

        int maxSw = eng.MaxSwapsPerCombat();
        bool canSwap = c.SwapsUsed < maxSw;
        bool swapping = Arena?.SwapPickIdx >= 0;
        DrawUiButton(new Rect2(888f, 13f, 96f, 36f), swapping ? "Ziel..." : $"Tausch ({maxSw - c.SwapsUsed}x)", () =>
        {
            if (Arena is null) return;
            Arena.SwapPickIdx = Arena.SwapPickIdx >= 0 ? -1 : c.SelectedHero;
        }, 11, canSwap, highlight: swapping);

        DrawUiButton(new Rect2(990f, 13f, 136f, 36f), "Zug beenden (Space)", () =>
        {
            if (Arena is not null) Arena.SwapPickIdx = -1;
            eng.EndPlayerTurn();
        }, 11, highlight: true);

        DrawUiButton(new Rect2(1132f, 13f, 76f, 36f), AudioLabel, () => OnToggleAudio?.Invoke(), 10);
        DrawUiButton(new Rect2(1214f, 13f, 52f, 36f), "Esc", () => Paused = true, 11);
    }

    private void DrawCombatDock(StillwachtEngine eng, CombatState c)
    {
        var s = eng.State;
        DrawRect(new Rect2(0f, 488f, Size.X, 232f), InkPanel);
        DrawLine(new Vector2(0f, 488f), new Vector2(Size.X, 488f), Brass, 2.0f);

        int selHi = Math.Clamp(c.SelectedHero, 0, s.Party.Count - 1);
        var hero = s.Party[selHi];
        EnemyUnit? target = c.SelectedEnemy >= 0 && c.SelectedEnemy < c.Enemies.Count ? c.Enemies[c.SelectedEnemy] : null;
        bool propTargeted = c.SelectedProp && !c.Prop.Triggered;

        // Left Painted Hero Portrait Box (x = 16 .. 118)
        Rect2 port = new(16f, 498f, 100f, 204f);
        Color hAccent = StillwachtArena.ParseHex(hero.Def.AccentHex, Brass);
        DrawOrnatePanel(port, InkCard, hAccent, 1.8f);
        var hTex = Art?.TryGetHero(hero.Id);
        if (hTex is not null) DrawSpriteFitted(hTex, new Rect2(port.Position.X + 4f, port.Position.Y + 6f, 92f, 148f));
        TextCentered(boldFont, new Rect2(port.Position.X + 2f, port.End.Y - 46f, port.Size.X - 4f, 18f), hero.Name, 11, Parchment);
        TextCentered(font, new Rect2(port.Position.X + 2f, port.End.Y - 26f, port.Size.X - 4f, 16f), StillwachtCatalog.PositionNames[selHi].ToUpperInvariant(), 10, hAccent);

        // Quick Hero Switcher Tabs + Target Indicator (y = 496 .. 519)
        float tabX = 128f;
        for (int hi = 0; hi < s.Party.Count; hi++)
        {
            int idx = hi;
            var ph = s.Party[hi];
            DrawUiButton(new Rect2(tabX, 496f, 128f, 22f), $"{StillwachtCatalog.PositionNames[hi][0]}: {ph.Name}", () =>
            {
                if (ph.Hp > 0) c.SelectedHero = idx;
            }, 10, ph.Hp > 0, highlight: hi == selHi);
            tabX += 134f;
        }

        string targetInfo = propTargeted
            ? $"ZIEL: Requisit ({c.Prop.Name})"
            : target is not null && target.Hp > 0 ? $"ZIEL: {target.Name} ({target.Hp} HP · Rüst {target.Armor})" : "Kein Ziel";
        Text(boldFont, new Vector2(544f, 512f), targetInfo, 12, propTargeted ? Brass : Parchment);

        // Weapon Cards (x = 128 .. 932)
        float cardY = 524f;
        float cardH = 178f;
        int wCount = hero.Weapons.Count;
        float totalW = 804f;
        float gap = 10f;
        float cardW = Math.Min(262f, (totalW - gap * (Math.Max(1, wCount) - 1)) / Math.Max(1, wCount));

        for (int wi = 0; wi < wCount; wi++)
        {
            var wSlot = hero.Weapons[wi];
            var w = wSlot.Def;
            var pv = eng.PreviewWeaponCard(hero, wSlot, target);
            bool targetingProp = propTargeted && w.Target != WeaponTarget.Self;
            bool disabled = wSlot.Used || w.Ap > c.Ap || hero.Hp <= 0 || (!targetingProp && w.Target == WeaponTarget.Enemy && (target is null || target.Hp <= 0 || eng.IsEnemyCovered(target)));

            Rect2 cr = new(128f + wi * (cardW + gap), cardY, cardW, cardH);
            bool hov = !disabled && cr.HasPoint(MousePos);
            bool comboGlow = !disabled && (pv.Reactions.Count > 0 || pv.PropHint is not null);

            DrawOrnatePanel(cr, disabled ? InkDisabled : hov ? InkHover : InkCard, comboGlow ? Brass : hov ? Parchment : BrassDim, comboGlow || hov ? 2.2f : 1.2f);
            Text(boldFont, cr.Position + new Vector2(10f, 20f), $"[{wi + 1}] {w.Name}", 13, disabled ? Muted : Parchment);

            string nTxt = pv.Noise < 0 ? $"{pv.Noise} Lärm" : pv.Noise == 0 ? "0 Lärm" : $"+{pv.Noise} Lärm";
            Color nCol = pv.Noise <= 0 ? Sage : pv.Noise == 1 ? Muted : pv.Noise == 2 ? Brass : Crimson;
            Rect2 np = new(cr.End.X - 64f, cr.Position.Y + 6f, 56f, 19f);
            DrawRect(np, new Color(nCol.R * 0.22f, nCol.G * 0.22f, nCol.B * 0.22f, 0.94f));
            DrawRect(np, nCol, false, 1f);
            TextCentered(boldFont, np, nTxt, 10, nCol);

            string tagLine = string.Join(" · ", StillwachtEngine.WeaponTags(wSlot).Select(t => t.ToUpperInvariant()));
            if (wSlot.Mods.Count > 0) tagLine += " [+" + string.Join(", ", wSlot.Mods.Select(mid => StillwachtCatalog.Mod(mid).Name)) + "]";
            Text(font, cr.Position + new Vector2(10f, 38f), tagLine, 9, Iron);

            float py = cr.Position.Y + 56f;
            if (pv.PropHint is not null)
            {
                DrawWrapped(boldFont, new Vector2(cr.Position.X + 10f, py), pv.PropHint, cr.Size.X - 20f, 11, Sage, 2);
                py += 28f;
            }
            if (pv.Reactions.Count > 0)
            {
                string rTxt = string.Join(" + ", pv.Reactions) + (pv.GrantsChainAp ? " (+1 AP!)" : "");
                DrawWrapped(boldFont, new Vector2(cr.Position.X + 10f, py), rTxt, cr.Size.X - 20f, 11, Brass, 2);
                py += 26f;
            }
            if (pv.UsesHeavyCharge)
            {
                Text(boldFont, new Vector2(cr.Position.X + 10f, py), "Schildwall-Ladung (+5, 0 Lärm)", 10, Iron);
                py += 15f;
            }
            if (pv.BlockedByImmunity.Count > 0)
            {
                Text(boldFont, new Vector2(cr.Position.X + 10f, py), $"Boss immun: {pv.BlockedByImmunity[0]}", 10, Crimson);
                py += 15f;
            }

            DrawWrapped(font, new Vector2(cr.Position.X + 10f, Math.Max(py, cr.Position.Y + 84f)), w.Desc, cr.Size.X - 20f, 10, Muted, 3);

            string foot = wSlot.Used ? "Bereits eingesetzt"
                : targetingProp ? "Klick: Requisit auslösen!"
                : w.Target == WeaponTarget.Self ? "Selbst / Gruppe"
                : pv.Dmg > 0 ? $"Exakt {pv.Dmg} Rohschaden{(w.Target == WeaponTarget.All ? " (ALLE)" : w.Pierce ? " (Durchdringt)" : "")}"
                : "Effekt";
            DrawRect(new Rect2(cr.Position.X + 8f, cr.End.Y - 26f, cr.Size.X - 16f, 20f), new Color(0.045f, 0.042f, 0.055f, 0.92f));
            Text(boldFont, new Vector2(cr.Position.X + 14f, cr.End.Y - 12f), foot, 10, disabled ? Muted : Brass);

            int capturedWi = wi;
            AddButton(cr, () =>
            {
                if (Arena is not null) Arena.SwapPickIdx = -1;
                eng.UseWeapon(selHi, capturedWi);
            }, !disabled);
        }

        // Right Panel: Alley Prop Quick-Target Button + Combat Chronicle (x = 944 .. 1264)
        Rect2 logBox = new(944f, 498f, 320f, 204f);
        DrawOrnatePanel(logBox, InkCard, BrassDim);
        if (!c.Prop.Triggered)
        {
            DrawUiButton(new Rect2(logBox.Position.X + 8f, logBox.Position.Y + 8f, logBox.Size.X - 16f, 26f),
                c.SelectedProp ? $"Requisit abwählen ({c.Prop.Name}) [P]" : $"Requisit anvisieren: {c.Prop.Name} [P]",
                () => c.SelectedProp = !c.SelectedProp, 10, highlight: c.SelectedProp);
        }
        else
        {
            Text(boldFont, logBox.Position + new Vector2(10f, 24f), $"Requisit: {c.Prop.Name} (ausgelöst)", 11, Muted);
        }
        DrawWrapped(font, logBox.Position + new Vector2(10f, 42f), c.Prop.Desc, logBox.Size.X - 20f, 9, Muted, 2);
        DrawLine(logBox.Position + new Vector2(8f, 70f), new Vector2(logBox.End.X - 8f, logBox.Position.Y + 70f), BrassDim with { A = 0.55f }, 1f);

        Text(boldFont, logBox.Position + new Vector2(10f, 84f), "KAMPF-CHRONIK", 10, Brass);
        int showCount = Math.Min(6, c.Log.Count);
        float ly = logBox.Position.Y + 100f;
        for (int i = c.Log.Count - showCount; i < c.Log.Count; i++)
        {
            string line = c.Log[i];
            if (line.Length > 50) line = line[..49] + "...";
            Text(font, new Vector2(logBox.Position.X + 10f, ly), line, 10, i == c.Log.Count - 1 ? Parchment : Muted);
            ly += 17f;
        }
    }

    // =========================================================================
    // 4. ORNATE MODAL SCREENS
    // =========================================================================

    private void DrawModalBackdrop(out Rect2 box, float w = 960f, float h = 560f)
    {
        DrawRect(new Rect2(0f, 54f, Size.X, Size.Y - 54f), new Color(0.02f, 0.02f, 0.03f, 0.84f));
        box = new Rect2((Size.X - w) * 0.5f, 82f, w, h);
        DrawOrnatePanel(box, InkPanel, Brass, 2.2f, rivets: true);
    }

    private void DrawRewardModal(StillwachtEngine eng)
    {
        var rw = eng.State.Reward;
        if (rw is null) return;
        DrawModalBackdrop(out var box, 980f, 540f);

        string title = rw.IsWarehouse ? "UNGESICHERTES LAGER GEPLÜNDERT!" : rw.QuietWin ? "STILLER SIEG! (+12 Gold & Hinterhalt!)" : rw.AlarmWin ? "ALARM-SIEG (Karte baut um!)" : "GEFECHT GEWONNEN";
        Text(boldFont, box.Position + new Vector2(24f, 38f), title, 22, rw.QuietWin ? Sage : rw.AlarmWin ? Crimson : Brass);
        Text(font, box.Position + new Vector2(24f, 64f), $"Beute: +{rw.RoomGold} Gold  ·  +{rw.RoomXp} XP  ·  Spitzen-Lärm: {rw.PeakNoise}/12", 13, Parchment);

        Text(font, box.Position + new Vector2(24f, 96f), "Waffen-Empfänger:", 12, Muted);
        for (int hi = 0; hi < eng.State.Party.Count; hi++)
        {
            int idx = hi;
            var h = eng.State.Party[hi];
            DrawUiButton(new Rect2(box.Position.X + 150f + hi * 210f, box.Position.Y + 78f, 198f, 28f),
                $"{h.Name} ({h.Weapons.Count}/4)", () => rewardHeroIdx = idx, 11, highlight: rewardHeroIdx == hi);
        }

        for (int i = 0; i < rw.Choices.Count; i++)
        {
            var ch = rw.Choices[i];
            Rect2 cr = new(box.Position.X + 24f + i * 314f, box.Position.Y + 128f, 300f, 310f);
            bool hov = cr.HasPoint(MousePos);
            DrawOrnatePanel(cr, hov ? InkHover : InkCard, hov ? Brass : BrassDim, hov ? 2.2f : 1.2f);
            if (ch.Kind == "weapon" && ch.Weapon is not null)
            {
                Text(boldFont, cr.Position + new Vector2(14f, 28f), "WAFFE", 11, Iron);
                Text(boldFont, cr.Position + new Vector2(14f, 54f), ch.Weapon.Name, 17, Parchment);
                Text(font, cr.Position + new Vector2(14f, 78f), $"Lärm: {ch.Weapon.Noise}  ·  Schaden: {ch.Weapon.Dmg}", 12, Brass);
                DrawWrapped(font, cr.Position + new Vector2(14f, 108f), ch.Weapon.Desc, cr.Size.X - 28f, 12, Muted, 6);
            }
            else if (ch.Kind == "relic" && ch.Relic is not null)
            {
                Text(boldFont, cr.Position + new Vector2(14f, 28f), "RELIKT", 11, Brass);
                Text(boldFont, cr.Position + new Vector2(14f, 54f), ch.Relic.Name, 17, Parchment);
                DrawWrapped(font, cr.Position + new Vector2(14f, 92f), ch.Relic.Desc, cr.Size.X - 28f, 12, Sage, 6);
            }
            else
            {
                Text(boldFont, cr.Position + new Vector2(14f, 28f), "VORRAT", 11, Sage);
                Text(boldFont, cr.Position + new Vector2(14f, 54f), $"+{ch.Gold} Gold & +{ch.Heal} HP", 17, Parchment);
                DrawWrapped(font, cr.Position + new Vector2(14f, 92f), "Sichere Goldreserve und sofortige Feldversorgung für alle 3 Helden.", cr.Size.X - 28f, 12, Muted, 4);
            }
            int idx = i;
            AddButton(cr, () => eng.PickReward(idx, rewardHeroIdx));
        }

        if (!string.IsNullOrEmpty(rw.Toast)) Text(boldFont, box.Position + new Vector2(24f, box.Size.Y - 62f), rw.Toast, 13, Crimson);
        DrawUiButton(new Rect2(box.End.X - 180f, box.End.Y - 54f, 156f, 36f), "Überspringen ->", () => eng.SkipReward(), 12);
    }

    private void DrawTalentModal(StillwachtEngine eng)
    {
        if (eng.State.PendingTalents.Count == 0) return;
        var opts = eng.State.PendingTalents[0];
        DrawModalBackdrop(out var box, 960f, 440f);
        Text(boldFont, box.Position + new Vector2(24f, 38f), $"STUFENAUFSTIEG (Stufe {eng.State.Level}) — Wähle 1 Talent", 22, Brass);

        for (int i = 0; i < opts.Count; i++)
        {
            var t = opts[i];
            Rect2 cr = new(box.Position.X + 24f + i * 308f, box.Position.Y + 86f, 294f, 310f);
            bool hov = cr.HasPoint(MousePos);
            DrawOrnatePanel(cr, hov ? InkHover : InkCard, hov ? Brass : Iron, hov ? 2.2f : 1.3f);
            Text(boldFont, cr.Position + new Vector2(16f, 34f), t.Name, 17, Parchment);
            DrawWrapped(font, cr.Position + new Vector2(16f, 70f), t.Desc, cr.Size.X - 32f, 13, Sage, 7);
            int idx = i;
            AddButton(cr, () => eng.PickTalent(idx));
        }
    }

    private void DrawModModal(StillwachtEngine eng)
    {
        var mp = eng.State.ModPicker;
        if (mp is null) return;
        DrawModalBackdrop(out var box, 980f, 520f);
        Text(boldFont, box.Position + new Vector2(24f, 36f), "WAFFEN-UMBAU (1 aus 3 — max. 2 Umbauten/Waffe)", 20, Brass);
        DrawUiButton(new Rect2(box.End.X - 140f, box.Position.Y + 16f, 116f, 32f), "Abbrechen", () => eng.CancelModPicker(), 12);

        float tx = box.Position.X + 24f;
        float ty = box.Position.Y + 64f;
        for (int hi = 0; hi < eng.State.Party.Count; hi++)
        {
            var h = eng.State.Party[hi];
            for (int wi = 0; wi < h.Weapons.Count; wi++)
            {
                var w = h.Weapons[wi];
                bool full = w.Mods.Count >= 2;
                bool active = hi == mp.HeroIdx && wi == mp.WeaponIdx;
                string lbl = $"{h.Name[..Math.Min(6, h.Name.Length)]}: {w.Def.Name} ({w.Mods.Count}/2)";
                float tw = Math.Max(148f, font.GetStringSize(lbl, HorizontalAlignment.Left, -1, 10).X + 18f);
                if (tx + tw > box.End.X - 24f) { tx = box.Position.X + 24f; ty += 34f; }
                int chi = hi, cwi = wi;
                DrawUiButton(new Rect2(tx, ty, tw, 28f), lbl, () => eng.SelectModWeapon(chi, cwi), 10, !full, highlight: active);
                tx += tw + 6f;
            }
        }

        for (int i = 0; i < mp.Options.Count; i++)
        {
            var m = mp.Options[i];
            Rect2 cr = new(box.Position.X + 24f + i * 314f, ty + 52f, 300f, 270f);
            bool hov = cr.HasPoint(MousePos);
            DrawOrnatePanel(cr, hov ? InkHover : InkCard, hov ? Brass : Iron, hov ? 2.2f : 1.2f);
            Text(boldFont, cr.Position + new Vector2(16f, 32f), m.Name, 17, Parchment);
            DrawWrapped(font, cr.Position + new Vector2(16f, 68f), m.Desc, cr.Size.X - 32f, 13, Sage, 5);
            int idx = i;
            AddButton(cr, () => eng.ApplyWeaponMod(idx));
        }
    }

    private void DrawQuirkModal(StillwachtEngine eng)
    {
        var qp = eng.State.QuirkPicker;
        if (qp is null) return;
        DrawModalBackdrop(out var box, 980f, 500f);
        Text(boldFont, box.Position + new Vector2(24f, 36f), "HELDEN-MACKE PRÄGEN (doppelschneidiger Regelbrecher)", 20, Violet);
        DrawUiButton(new Rect2(box.End.X - 140f, box.Position.Y + 16f, 116f, 32f), "Abbrechen", () => eng.CancelQuirkPicker(), 12);

        for (int hi = 0; hi < eng.State.Party.Count; hi++)
        {
            var h = eng.State.Party[hi];
            int idx = hi;
            DrawUiButton(new Rect2(box.Position.X + 24f + hi * 236f, box.Position.Y + 64f, 224f, 32f),
                $"{StillwachtCatalog.PositionNames[hi]}: {h.Name}" + (h.QuirkId is not null ? " (hat Macke)" : ""),
                () => eng.SelectQuirkHero(idx), 11, h.QuirkId is null, highlight: hi == qp.HeroIdx);
        }

        for (int i = 0; i < qp.Options.Count; i++)
        {
            var q = qp.Options[i];
            Rect2 cr = new(box.Position.X + 24f + i * 314f, box.Position.Y + 120f, 300f, 330f);
            bool hov = cr.HasPoint(MousePos);
            DrawOrnatePanel(cr, hov ? InkHover : InkCard, hov ? Brass : Violet, hov ? 2.2f : 1.3f);
            Text(boldFont, cr.Position + new Vector2(16f, 34f), q.Name, 18, Violet);
            DrawWrapped(font, cr.Position + new Vector2(16f, 76f), $"+ {q.Upside}", cr.Size.X - 32f, 13, Sage, 5);
            DrawWrapped(font, cr.Position + new Vector2(16f, 178f), $"- {q.Downside}", cr.Size.X - 32f, 13, Crimson, 4);
            int idx = i;
            AddButton(cr, () => eng.ApplyHeroQuirk(idx));
        }
    }

    private void DrawShopModal(StillwachtEngine eng)
    {
        var sh = eng.State.Shop;
        if (sh is null) return;
        DrawModalBackdrop(out var box, 1080f, 590f);
        Text(boldFont, box.Position + new Vector2(24f, 36f), sh.IsBlackMarket ? "SCHWARZMARKT (Schmuggelware & Macken)" : "HÄNDLER DER STILLEN GASSE", 21, sh.IsBlackMarket ? Violet : Brass);
        Text(boldFont, new Vector2(box.End.X - 180f, box.Position.Y + 36f), $"Gold: {eng.State.Gold} G", 17, Brass);

        for (int hi = 0; hi < eng.State.Party.Count; hi++)
        {
            int idx = hi;
            var h = eng.State.Party[hi];
            DrawUiButton(new Rect2(box.Position.X + 24f + hi * 204f, box.Position.Y + 56f, 194f, 28f),
                $"{h.Name} ({h.Weapons.Count}/4 Waf.)", () => shopHeroIdx = idx, 11, highlight: shopHeroIdx == hi);
        }

        for (int i = 0; i < sh.Offers.Count; i++)
        {
            var off = sh.Offers[i];
            Rect2 cr = new(box.Position.X + 24f + i * 260f, box.Position.Y + 100f, 248f, 248f);
            bool canBuy = !off.Bought && eng.State.Gold >= off.Cost;
            bool hov = canBuy && cr.HasPoint(MousePos);
            DrawOrnatePanel(cr, off.Bought ? InkDisabled : hov ? InkHover : InkCard, hov ? Brass : BrassDim);
            string kind = off.Kind == "weapon" ? "WAFFE" : "RELIKT";
            string name = off.Kind == "weapon" ? off.Weapon!.Name : off.Relic!.Name;
            string desc = off.Kind == "weapon" ? off.Weapon!.Desc : off.Relic!.Desc;
            Text(boldFont, cr.Position + new Vector2(12f, 22f), kind, 10, off.Kind == "weapon" ? Iron : Brass);
            Text(boldFont, cr.Position + new Vector2(12f, 44f), name, 15, off.Bought ? Muted : Parchment);
            DrawWrapped(font, cr.Position + new Vector2(12f, 70f), desc, cr.Size.X - 24f, 11, Muted, 6);
            Text(boldFont, cr.Position + new Vector2(12f, cr.Size.Y - 18f), off.Bought ? "VERKAUFT" : $"Kaufen ({off.Cost} G)", 13, canBuy ? Brass : Muted);
            int idx = i;
            AddButton(cr, () => eng.BuyOffer(idx, shopHeroIdx), canBuy);
        }

        float sy = box.Position.Y + 370f;
        float sx = box.Position.X + 24f;
        if (sh.IsBlackMarket)
        {
            DrawUiButton(new Rect2(sx, sy, 232f, 38f), "Verband (14 G -> +35% HP)", () => eng.BuyBlackMarketHeal(), 11, !sh.HealUsed && eng.State.Gold >= 14);
            sx += 242f;
            DrawUiButton(new Rect2(sx, sy, 200f, 38f), "Macke prägen (10 G)", () => eng.OpenQuirkPicker(StillwachtScreen.Shop), 11, !sh.QuirkUsed && eng.State.Gold >= 10 && eng.State.Party.Any(p => p.QuirkId is null));
            sx += 210f;
        }
        DrawUiButton(new Rect2(sx, sy, 186f, 38f), "Waffe umbauen (20 G)", () => eng.OpenModPicker(StillwachtScreen.Shop), 11, !sh.ModUsed && eng.State.Gold >= 20);
        sx += 196f;
        DrawUiButton(new Rect2(sx, sy, 210f, 38f), "Bestechen (16 G -> -2 Unr.)", () => eng.BuyShopBribe(), 11, !sh.BribeUsed && eng.State.Gold >= 16 && eng.State.Unrest > 0);

        var selH = eng.State.Party[Math.Clamp(shopHeroIdx, 0, eng.State.Party.Count - 1)];
        Text(font, new Vector2(box.Position.X + 24f, sy + 64f), $"Waffen von {selH.Name} verkaufen (50% Gold):", 12, Muted);
        for (int wi = 0; wi < selH.Weapons.Count; wi++)
        {
            var w = selH.Weapons[wi];
            int refund = (int)Math.Round(w.Def.Cost * 0.5, MidpointRounding.AwayFromZero);
            int cwi = wi;
            DrawUiButton(new Rect2(box.Position.X + 24f + wi * 224f, sy + 76f, 214f, 32f),
                $"{w.Def.Name} (+{refund} G)", () => eng.SellWeapon(shopHeroIdx, cwi), 10, selH.Weapons.Count > 1);
        }

        if (!string.IsNullOrEmpty(sh.Toast)) Text(boldFont, new Vector2(box.Position.X + 24f, box.End.Y - 32f), sh.Toast, 13, Sage);
        DrawUiButton(new Rect2(box.End.X - 180f, box.End.Y - 52f, 156f, 38f), "Zur Karte ->", () => eng.ReturnToMapFromModal(), 13, highlight: true);
    }

    private void DrawCampModal(StillwachtEngine eng)
    {
        var camp = eng.State.Camp;
        if (camp is null) return;
        DrawModalBackdrop(out var box, 940f, 440f);
        Text(boldFont, box.Position + new Vector2(24f, 38f), "UNTERSCHLUPF (Stille Rast)", 22, Sage);

        if (!camp.Done)
        {
            (string key, string title, string desc, Color col)[] acts =
            [
                ("rest", "Ausruhen & Verbinden", "Alle 3 Helden regenerieren +45% ihrer Max-HP.", Sage),
                ("mod", "Waffe kostenlos umbauen", "Baue ein neues Tag oder einen Effekt an eine beliebige Waffe (1 aus 3).", Iron),
                ("hide", "Untertauchen", "Senkt Stadt-Unruhe sofort auf 0 & nächster Kampf startet bei 0 Lärm!", Brass)
            ];
            for (int i = 0; i < acts.Length; i++)
            {
                var a = acts[i];
                Rect2 cr = new(box.Position.X + 24f + i * 300f, box.Position.Y + 86f, 286f, 260f);
                bool hov = cr.HasPoint(MousePos);
                DrawOrnatePanel(cr, hov ? InkHover : InkCard, hov ? Brass : a.col);
                Text(boldFont, cr.Position + new Vector2(16f, 34f), a.title, 16, Parchment);
                DrawWrapped(font, cr.Position + new Vector2(16f, 70f), a.desc, cr.Size.X - 32f, 13, Muted, 5);
                string k = a.key;
                AddButton(cr, () => eng.CampAction(k));
            }
        }
        else
        {
            DrawWrapped(boldFont, box.Position + new Vector2(28f, 110f), camp.Message, box.Size.X - 56f, 16, Sage, 4);
            DrawUiButton(new Rect2(box.End.X - 190f, box.End.Y - 64f, 166f, 42f), "Zur Karte ->", () => eng.ReturnToMapFromModal(), 14, highlight: true);
        }
    }

    private void DrawSabotageModal(StillwachtEngine eng)
    {
        var sab = eng.State.Sabotage;
        if (sab is null) return;
        DrawModalBackdrop(out var box, 940f, 500f);
        Text(boldFont, box.Position + new Vector2(24f, 38f), sab.Def.Title, 21, Sage);
        DrawWrapped(font, box.Position + new Vector2(24f, 68f), sab.Def.Text, box.Size.X - 48f, 13, Parchment, 3);
        DrawOrnatePanel(new Rect2(box.Position.X + 24f, box.Position.Y + 124f, box.Size.X - 48f, 48f), InkCard, Brass);
        Text(boldFont, box.Position + new Vector2(36f, 153f), $"Boss-Wirkung: {sab.Def.BossEffect}", 12, Brass);

        if (sab.Result is null)
        {
            for (int i = 0; i < sab.Def.Choices.Length; i++)
            {
                var ch = sab.Def.Choices[i];
                bool can = ch.CanPick is null || ch.CanPick(eng);
                int idx = i;
                DrawUiButton(new Rect2(box.Position.X + 24f, box.Position.Y + 196f + i * 68f, box.Size.X - 48f, 54f), ch.Label, () => eng.PickSabotageChoice(idx), 13, can);
            }
        }
        else
        {
            DrawWrapped(boldFont, box.Position + new Vector2(28f, 214f), sab.Result, box.Size.X - 56f, 15, Sage, 4);
            DrawUiButton(new Rect2(box.End.X - 190f, box.End.Y - 64f, 166f, 42f), "Zur Karte ->", () => eng.ReturnToMapFromModal(), 14, highlight: true);
        }
    }

    private void DrawEventModal(StillwachtEngine eng)
    {
        var m = eng.State.Mystery;
        if (m is null) return;
        DrawModalBackdrop(out var box, 920f, 480f);
        Text(boldFont, box.Position + new Vector2(24f, 38f), m.Event.Title, 22, Brass);
        DrawWrapped(font, box.Position + new Vector2(24f, 70f), m.Event.Text, box.Size.X - 48f, 14, Parchment, 3);

        if (m.Result is null)
        {
            for (int i = 0; i < m.Event.Choices.Length; i++)
            {
                int idx = i;
                DrawUiButton(new Rect2(box.Position.X + 24f, box.Position.Y + 160f + i * 68f, box.Size.X - 48f, 54f),
                    m.Event.Choices[i].Label, () => eng.PickEventChoice(idx), 13);
            }
        }
        else
        {
            DrawWrapped(boldFont, box.Position + new Vector2(28f, 180f), m.Result, box.Size.X - 56f, 15, Sage, 5);
            DrawUiButton(new Rect2(box.End.X - 190f, box.End.Y - 64f, 166f, 42f), "Zur Karte ->", () => eng.ReturnToMapFromModal(), 14, highlight: true);
        }
    }

    private void DrawEndOverlay(StillwachtEngine eng)
    {
        var s = eng.State;
        bool won = s.Screen == StillwachtScreen.Victory;
        DrawModalBackdrop(out var box, 760f, 420f);
        TextCentered(boldFont, new Rect2(box.Position.X, box.Position.Y + 34f, box.Size.X, 42f), won ? "DER GLOCKENTURM IST STILL!" : "DIE LATERNE ERLISCHT...", 28, won ? Brass : Crimson);
        TextCentered(font, new Rect2(box.Position.X + 30f, box.Position.Y + 100f, box.Size.X - 60f, 32f),
            $"Akt {s.Act}  ·  Stationen: {s.NodesCleared}  ·  Stille Siege: {s.QuietClears}  ·  Alarme: {s.AlarmClears}", 15, Parchment);
        TextCentered(font, new Rect2(box.Position.X + 30f, box.Position.Y + 144f, box.Size.X - 60f, 32f),
            $"Stufe {s.Level}  ·  Relikte: {s.Relics.Count}  ·  Talente: {s.Talents.Count}  ·  Macken: {s.Party.Count(h => h.QuirkId is not null)}", 14, Muted);

        DrawUiButton(new Rect2(box.Position.X + 160f, box.End.Y - 90f, 200f, 46f), "Gleiche Party neu", () => eng.StartRun(), 14, highlight: true);
        DrawUiButton(new Rect2(box.Position.X + 400f, box.End.Y - 90f, 200f, 46f), "Neue Heldenwahl", () => eng.InitSelect(), 14);
    }

    private void DrawPauseOverlay(StillwachtEngine eng)
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.02f, 0.02f, 0.03f, 0.84f));
        Rect2 box = new(210f, 96f, 860f, 528f);
        DrawOrnatePanel(box, InkPanel, Brass, 2.2f, rivets: true);
        TextCentered(boldFont, new Rect2(box.Position.X, box.Position.Y + 24f, box.Size.X, 36f), "STILLWACHT — PAUSE & STEUERUNG", 24, Brass);

        string[] lines =
        [
            "Linksklick auf Held / Gegner / Requisit: Auswählen & Anvisieren (Rechtsklick: abbrechen)",
            "Maus über Waffenkarte: Zeigt EXAKTE Schadens-, Lärm-, Rückstoß- & Kill-Vorschau live im Bild!",
            "Tasten 1–4: Waffe einsetzen  ·  Q/E/Tab: Held wechseln  ·  A/D: Ziel wechseln  ·  P: Requisit",
            "Z: Freies Rückgängig (Undo) bis Rundenende — 100% zufallsfrei!",
            "S: Plätze tauschen (1x/Kampf, 2x mit Macke 'Brennende Spur')  ·  Leertaste: Zug beenden",
            "Kombo-Ketten: Öl + Wucht -> Ausgerutscht (Rückstoß & Markiert) -> Präzise -> Meuchelschlag!",
            "2 verschiedene Helden in einer Reaktion -> +1 AP zurück (1x/Runde). Ausgerutschte fangen Armbrustbolzen!",
            "F11: Vollbild  ·  Esc: Pause"
        ];
        for (int i = 0; i < lines.Length; i++)
            Text(font, box.Position + new Vector2(36f, 88f + i * 36f), lines[i], 13, i is 1 or 5 or 6 ? Sage : Parchment);

        DrawUiButton(new Rect2(box.Position.X + 40f, box.End.Y - 72f, 178f, 44f), "Weiter (Esc)", () => Paused = false, 14, highlight: true);
        DrawUiButton(new Rect2(box.Position.X + 234f, box.End.Y - 72f, 162f, 44f), AudioLabel, () => OnToggleAudio?.Invoke(), 14);
        DrawUiButton(new Rect2(box.Position.X + 412f, box.End.Y - 72f, 198f, 44f), "Neuer Run", () => { Paused = false; OnRequestRestart?.Invoke(); }, 14);
        DrawUiButton(new Rect2(box.Position.X + 626f, box.End.Y - 72f, 194f, 44f), "Beenden", () => OnRequestQuit?.Invoke(), 14);
    }

    // =========================================================================
    // 5. ANCHORED CURSOR TOOLTIP & ORNATE INK/BRASS PRIMITIVES
    // =========================================================================

    private void DrawTooltip(string title, string body)
    {
        float maxW = 360f;
        var wrappedLines = WrapLines(font, body, maxW - 24f, 11, 8);
        float boxH = 34f + wrappedLines.Count * 16f + 10f;
        float x = MousePos.X + 18f;
        float y = MousePos.Y + 18f;
        if (x + maxW > Size.X - 12f) x = MousePos.X - maxW - 14f;
        if (y + boxH > Size.Y - 12f) y = MousePos.Y - boxH - 14f;
        x = Math.Clamp(x, 10f, Size.X - maxW - 10f);
        y = Math.Clamp(y, 10f, Size.Y - boxH - 10f);

        Rect2 tr = new(x, y, maxW, boxH);
        DrawOrnatePanel(tr, new Color(0.045f, 0.042f, 0.052f, 0.97f), Brass, 1.8f);
        Text(boldFont, new Vector2(x + 12f, y + 20f), title, 12, Brass);
        DrawLine(new Vector2(x + 10f, y + 27f), new Vector2(x + maxW - 10f, y + 27f), BrassDim with { A = 0.65f }, 1f);
        for (int i = 0; i < wrappedLines.Count; i++)
            Text(font, new Vector2(x + 12f, y + 43f + i * 16f), wrappedLines[i], 11, Parchment);
    }

    private void DrawOrnatePanel(Rect2 rect, Color fill, Color border, float borderWidth = 1.4f, bool rivets = false)
    {
        // Soft ink drop shadow
        DrawRect(new Rect2(rect.Position + new Vector2(3f, 3f), rect.Size), new Color(0f, 0f, 0f, 0.42f));
        DrawRect(rect, fill);
        // Subtle warm parchment top highlight
        DrawRect(new Rect2(rect.Position.X + 2f, rect.Position.Y + 2f, rect.Size.X - 4f, 2f), new Color(1.0f, 0.88f, 0.62f, 0.08f));
        DrawRect(rect, border, false, borderWidth);
        if (rect.Size.X > 90f && rect.Size.Y > 44f)
            DrawRect(rect.Grow(-3f), border with { A = border.A * 0.28f }, false, 1f);
        if (rivets)
        {
            foreach (var c in new[]
            {
                rect.Position + new Vector2(7f, 7f),
                new Vector2(rect.End.X - 7f, rect.Position.Y + 7f),
                new Vector2(rect.Position.X + 7f, rect.End.Y - 7f),
                rect.End - new Vector2(7f, 7f)
            })
            {
                DrawCircle(c, 2.6f, Brass);
            }
        }
    }

    private void DrawSpriteFitted(Texture2D tex, Rect2 box)
    {
        float s = Math.Min(box.Size.X / tex.GetWidth(), box.Size.Y / tex.GetHeight());
        float dw = tex.GetWidth() * s;
        float dh = tex.GetHeight() * s;
        DrawTextureRect(tex, new Rect2(box.Position.X + (box.Size.X - dw) * 0.5f, box.End.Y - dh, dw, dh), false);
    }

    private void DrawUiButton(Rect2 rect, string label, Action onClick, int fontSize = 13, bool enabled = true, bool highlight = false)
    {
        bool hov = enabled && rect.HasPoint(MousePos);
        Color bg = !enabled ? InkDisabled : highlight ? new Color(0.28f, 0.21f, 0.09f, 0.96f) : hov ? InkHover : InkCard;
        Color border = !enabled ? new Color(0.26f, 0.25f, 0.26f, 0.5f) : highlight || hov ? Brass : BrassDim;
        DrawOrnatePanel(rect, bg, border, highlight || hov ? 2.0f : 1.2f);
        TextCentered(boldFont, rect, label, fontSize, !enabled ? Muted : highlight ? Brass : Parchment);
        AddButton(rect, onClick, enabled);
    }

    private void Text(Font f, Vector2 at, string text, int size, Color col)
        => DrawString(f, at, text, HorizontalAlignment.Left, -1f, size, col);

    private void TextCentered(Font f, Rect2 rect, string text, int size, Color col)
    {
        float y = rect.Position.Y + (rect.Size.Y + size * 0.72f) * 0.5f;
        DrawString(f, new Vector2(rect.Position.X + 4f, y), text, HorizontalAlignment.Center, rect.Size.X - 8f, size, col);
    }

    private void DrawWrapped(Font f, Vector2 at, string text, float maxWidth, int size, Color col, int maxLines)
    {
        var lines = WrapLines(f, text, maxWidth, size, maxLines);
        float lh = size * 1.32f;
        for (int i = 0; i < lines.Count; i++)
            DrawString(f, at + new Vector2(0f, i * lh), lines[i], HorizontalAlignment.Left, maxWidth, size, col);
    }

    private static List<string> WrapLines(Font f, string text, float maxWidth, int size, int maxLines)
    {
        var result = new List<string>();
        foreach (string para in text.Split('\n'))
        {
            string[] words = para.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string line = "";
            foreach (string w in words)
            {
                string test = line.Length == 0 ? w : $"{line} {w}";
                if (f.GetStringSize(test, HorizontalAlignment.Left, -1, size).X > maxWidth && line.Length > 0)
                {
                    result.Add(line);
                    if (result.Count >= maxLines) return result;
                    line = w;
                }
                else
                {
                    line = test;
                }
            }
            if (line.Length > 0 && result.Count < maxLines) result.Add(line);
            if (result.Count >= maxLines) return result;
        }
        return result;
    }
}
