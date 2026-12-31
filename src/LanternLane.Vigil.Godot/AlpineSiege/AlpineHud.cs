using Godot;
using g3;
using gs;
using LanternLane.Vigil.Core.AlpineSiege;

namespace LanternLane.Vigil.Godot.AlpineSiege;

/// <summary>
/// Full Brotato-style Castellan Selection modal, 4-card Reroll/Lock Quartermaster Shop modal
/// (with 6 slots, 2/4/6 tag synergies, relics, and recon), active-wave vertical trap hotbar,
/// kill-source breakdown bar, and background TerrainContours alpine relief minimap.
/// </summary>
public sealed partial class AlpineHud : Control
{
    public AlpineSimulation Sim { get; set; } = null!;
    public IReadOnlyList<TerrainContourLine> TerrainContours { get; set; } = Array.Empty<TerrainContourLine>();
    public bool ShowCastellanPicker { get; set; }
    public bool ShowShopModal { get; set; }
    public int SpeedScale { get; set; } = 1;
    public bool Paused { get; set; }
    public bool Quiet { get; set; }

    public event Action<AlpineCastellanId>? CastellanChosen;
    public event Action<int>? BuyOfferClicked;
    public event Action<int>? LockOfferClicked;
    public event Action? RerollClicked;
    public event Action? StartWaveClicked;
    public event Action? RockslideClicked;
    public event Action? MillstoneClicked;
    public event Action? DropBridgeClicked;
    public event Action? SluiceClicked;
    public event Action? PitchClicked;
    public event Action? BlowDamClicked;
    public event Action? AutoToggleClicked;
    public event Action? SpeedCycleClicked;

    private readonly List<(Rect2 Rect, Action OnClick)> buttons = new();
    private string toastText = "";
    private double toastTimer;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public void Toast(string msg, double duration = 2.6)
    {
        if (Quiet) return;
        toastText = msg;
        toastTimer = duration;
    }

    public override void _Process(double delta)
    {
        if (toastTimer > 0.0)
            toastTimer = Math.Max(0.0, toastTimer - delta);
        QueueRedraw();
    }

    public bool IsShopModalOpen => ShowShopModal || (Sim != null && Sim.Phase == AlpinePhase.Build && !Sim.AutoCommanderEnabled);
    public bool IsModalOpen => ShowCastellanPicker || IsShopModalOpen;

    public bool TryClick(Vector2 pos)
    {
        for (int i = buttons.Count - 1; i >= 0; i--)
        {
            var (rect, onClick) = buttons[i];
            if (rect.HasPoint(pos))
            {
                onClick();
                return true;
            }
        }
        return IsModalOpen;
    }

    public override void _Draw()
    {
        buttons.Clear();
        if (Sim == null) return;
        var font = ThemeDB.FallbackFont;
        var vp = GetViewportRect().Size;

        DrawTopBar(font, vp);
        DrawMinimap(font, vp);
        DrawKillBreakdownBar(font, vp);
        DrawActiveHotbar(font, vp);

        if (toastTimer > 0.0 && !string.IsNullOrEmpty(toastText))
        {
            var r = new Rect2(vp.X * 0.5f - 220f, 64f, 440f, 32f);
            DrawRect(r, new Color(0.06f, 0.08f, 0.12f, 0.85f));
            DrawString(font, new Vector2(r.Position.X + 14f, r.Position.Y + 22f), toastText, HorizontalAlignment.Left, r.Size.X - 24f, 15, new Color(1f, 0.9f, 0.6f));
        }

        if (ShowCastellanPicker)
        {
            buttons.Clear();
            DrawCastellanModal(font, vp);
        }
        else if (IsShopModalOpen)
        {
            buttons.Clear();
            DrawShopModal(font, vp);
        }
        else if (Sim.Phase is AlpinePhase.Victory or AlpinePhase.Defeat)
        {
            DrawEndBanner(font, vp);
        }
    }

    private void DrawTopBar(Font font, Vector2 vp)
    {
        DrawRect(new Rect2(0, 0, vp.X, 46), new Color(0.05f, 0.07f, 0.11f, 0.84f));
        string phase = Sim.Phase == AlpinePhase.Build ? "BUILD / SHOP" : Sim.Phase == AlpinePhase.WaveActive ? "ASSAULT" : Sim.Phase.ToString().ToUpperInvariant();
        string info = $"ALPINE CITADEL  ·  {Sim.Build.Castellan.Name}  ·  Wave {Sim.WaveNumber}/{AlpineSimulation.TotalWaves} ({phase})  ·  Keep {Sim.KeepHp:0}%  ·  Stone {Sim.Build.Currency}  ·  Foes {Sim.AliveEnemies}  ·  Reservoir {Sim.Fluids.ReservoirFraction * 100:0}%";
        DrawString(font, new Vector2(16, 29), info, HorizontalAlignment.Left, vp.X - 260, 15, new Color(0.92f, 0.94f, 0.98f));

        var autoRect = new Rect2(vp.X - 236, 8, 114, 30);
        DrawButton(font, autoRect, Sim.AutoCommanderEnabled ? "AUTO: ON [T]" : "AUTO: OFF [T]", Sim.AutoCommanderEnabled ? new Color(0.18f, 0.56f, 0.36f) : new Color(0.24f, 0.28f, 0.36f), () => AutoToggleClicked?.Invoke());

        var spdRect = new Rect2(vp.X - 114, 8, 102, 30);
        string spdTxt = Paused ? "PAUSED" : $"{SpeedScale}x SPD";
        DrawButton(font, spdRect, spdTxt, new Color(0.24f, 0.30f, 0.42f), () => SpeedCycleClicked?.Invoke());
    }

    private void DrawActiveHotbar(Font font, Vector2 vp)
    {
        float y = vp.Y - 60f;
        float w = 136f, gap = 8f;
        float x = 16f;
        var c = Sim.Build.Castellan;

        DrawHotbarButton(font, new Rect2(x, y, w, 46), "[1] Rockslide", c.AllowRockslides, () => RockslideClicked?.Invoke()); x += w + gap;
        DrawHotbarButton(font, new Rect2(x, y, w, 46), "[2] Millstone", c.AllowMillstones, () => MillstoneClicked?.Invoke()); x += w + gap;
        DrawHotbarButton(font, new Rect2(x, y, w, 46), "[3] Drop Bridge", c.AllowBridgeDrops, () => DropBridgeClicked?.Invoke()); x += w + gap;
        DrawHotbarButton(font, new Rect2(x, y, w, 46), "[4] Sluice", c.AllowSluices && !Sim.Fluids.MainDamBreached, () => SluiceClicked?.Invoke()); x += w + gap;
        DrawHotbarButton(font, new Rect2(x, y, w, 46), "[5] Pitch", c.AllowPitch, () => PitchClicked?.Invoke()); x += w + gap;
        DrawHotbarButton(font, new Rect2(x, y, 152, 46), "[B] BLOW DAM", c.AllowSluices && !Sim.Fluids.MainDamBreached, () => BlowDamClicked?.Invoke(), new Color(0.68f, 0.24f, 0.16f));
    }

    private void DrawHotbarButton(Font font, Rect2 r, string label, bool enabled, Action onClick, Color? activeCol = null)
    {
        Color bg = enabled ? (activeCol ?? new Color(0.18f, 0.26f, 0.38f, 0.92f)) : new Color(0.10f, 0.11f, 0.13f, 0.65f);
        DrawRect(r, bg);
        DrawRect(r, enabled ? new Color(0.62f, 0.72f, 0.86f, 0.75f) : new Color(0.28f, 0.30f, 0.34f, 0.5f), filled: false, width: 1.5f);
        DrawString(font, new Vector2(r.Position.X + 8, r.Position.Y + 28), enabled ? label : label + " (X)", HorizontalAlignment.Left, r.Size.X - 12, 13, enabled ? Colors.White : new Color(0.55f, 0.55f, 0.58f));
        if (enabled) buttons.Add((r, onClick));
    }

    private void DrawKillBreakdownBar(Font font, Vector2 vp)
    {
        float x = 16f, y = vp.Y - 100f;
        var panel = new Rect2(x, y, 660f, 32f);
        DrawRect(panel, new Color(0.05f, 0.07f, 0.11f, 0.78f));
        string txt = $"Kills: {Sim.TotalKills}   |   Crush {Sim.KillCounts[AlpineKillSource.Avalanche] + Sim.KillCounts[AlpineKillSource.Millstone]}  ·  Fall {Sim.KillCounts[AlpineKillSource.FallAbyss]}  ·  Water {Sim.KillCounts[AlpineKillSource.Water]}  ·  Fire {Sim.KillCounts[AlpineKillSource.PitchFire]}  ·  Ballista {Sim.KillCounts[AlpineKillSource.Ballista]}  ·  Staff {Sim.KillCounts[AlpineKillSource.StaffMelee] + Sim.KillCounts[AlpineKillSource.FriendlyFire]}";
        DrawString(font, new Vector2(x + 12, y + 21), txt, HorizontalAlignment.Left, panel.Size.X - 20, 13, new Color(0.90f, 0.92f, 0.96f));
    }

    private void DrawMinimap(Font font, Vector2 vp)
    {
        float size = 186f;
        var r = new Rect2(vp.X - size - 16f, vp.Y - size - 16f, size, size);
        DrawRect(r, new Color(0.05f, 0.08f, 0.11f, 0.90f));
        DrawRect(r, new Color(0.52f, 0.62f, 0.76f, 0.85f), filled: false, width: 1.5f);

        Vector2 Map(double wx, double wy)
        {
            float nx = (float)((wx + AlpineTerrain.HalfExtent) / AlpineTerrain.Extent);
            float ny = (float)(1.0 - (wy + AlpineTerrain.HalfExtent) / AlpineTerrain.Extent);
            return new Vector2(r.Position.X + nx * size, r.Position.Y + ny * size);
        }

        // Background TerrainContours alpine relief lines
        foreach (var line in TerrainContours)
        {
            if (line.Points.Count < 2) continue;
            float elev = (float)Math.Clamp((line.Level + 18.0) / 225.0, 0.0, 1.0);
            Color lc = line.Level >= 188.0
                ? new Color(0.45f, 0.86f, 1.0f, 0.65f)
                : new Color(0.32f + elev * 0.45f, 0.36f + elev * 0.40f, 0.42f + elev * 0.38f, 0.42f);
            for (int i = 0; i < line.Points.Count - 1; i++)
                DrawLine(Map(line.Points[i].x, line.Points[i].y), Map(line.Points[i + 1].x, line.Points[i + 1].y), lc, 1.0f);
        }

        // Bridges
        foreach (var br in Sim.Fortress.Bridges)
        {
            var p0 = Map(br.Spec.CenterX, br.Spec.SouthY);
            var p1 = Map(br.Spec.CenterX, br.Spec.NorthY);
            DrawLine(p0, p1, br.IsWalkable ? new Color(0.92f, 0.76f, 0.42f) : new Color(0.75f, 0.18f, 0.18f), 3.0f);
        }

        // Keep marker
        DrawCircle(Map(0.0, AlpineTerrain.KeepCenterY), 4.5f, new Color(0.28f, 0.72f, 1.0f));

        // Enemies
        foreach (var e in Sim.Enemies)
        {
            if (!e.Alive) continue;
            DrawCircle(Map(e.Pos.x, e.Pos.y), e.Kind == AlpineEnemyKind.BossColossus ? 4.2f : 2.1f, new Color(1.0f, 0.28f, 0.22f));
        }

        DrawString(font, new Vector2(r.Position.X + 8, r.Position.Y + 14), "ALPINE RELIEF (-18..224m)", HorizontalAlignment.Left, size - 12, 10, new Color(0.82f, 0.88f, 0.96f));
    }

    private void DrawCastellanModal(Font font, Vector2 vp)
    {
        DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.03f, 0.04f, 0.07f, 0.78f));
        float mw = Math.Min(1120f, vp.X - 60f);
        float mh = 420f;
        var mr = new Rect2((vp.X - mw) * 0.5f, (vp.Y - mh) * 0.5f, mw, mh);
        DrawRect(mr, new Color(0.08f, 0.11f, 0.17f, 0.96f));
        DrawRect(mr, new Color(0.72f, 0.62f, 0.36f), filled: false, width: 2f);
        DrawString(font, new Vector2(mr.Position.X + 24, mr.Position.Y + 38), "CHOOSE YOUR CASTELLAN  (Hard Bans Force Distinct Vertical Strategies)", HorizontalAlignment.Left, mw - 48, 20, new Color(1f, 0.92f, 0.70f));

        float cw = (mw - 72f) / 5f;
        for (int i = 0; i < AlpineBuildState.Castellans.Length; i++)
        {
            var c = AlpineBuildState.Castellans[i];
            var cr = new Rect2(mr.Position.X + 20 + i * (cw + 8), mr.Position.Y + 62, cw, 330);
            DrawRect(cr, new Color(0.13f, 0.17f, 0.25f));
            DrawRect(cr, new Color(0.48f, 0.58f, 0.74f), filled: false, width: 1.5f);
            DrawString(font, new Vector2(cr.Position.X + 12, cr.Position.Y + 30), c.Name, HorizontalAlignment.Left, cw - 20, 16, new Color(1f, 0.94f, 0.74f));
            DrawMultilineString(font, new Vector2(cr.Position.X + 12, cr.Position.Y + 74), "UPSIDE:\n" + c.Upside, HorizontalAlignment.Left, cw - 22, 13, 6, new Color(0.62f, 0.94f, 0.68f));
            DrawMultilineString(font, new Vector2(cr.Position.X + 12, cr.Position.Y + 188), "TRADE-OFF:\n" + c.TradeOff, HorizontalAlignment.Left, cw - 22, 13, 5, new Color(0.98f, 0.58f, 0.52f));
            var btn = new Rect2(cr.Position.X + 14, cr.Position.Y + 276, cw - 28, 38);
            var id = c.Id;
            DrawButton(font, btn, "SELECT", new Color(0.22f, 0.48f, 0.72f), () => CastellanChosen?.Invoke(id));
        }
    }

    private void DrawShopModal(Font font, Vector2 vp)
    {
        DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.03f, 0.04f, 0.07f, 0.62f));
        float mw = Math.Min(980f, vp.X - 80f);
        float mh = 450f;
        var mr = new Rect2((vp.X - mw) * 0.5f, (vp.Y - mh) * 0.5f - 10f, mw, mh);
        DrawRect(mr, new Color(0.08f, 0.11f, 0.17f, 0.96f));
        DrawRect(mr, new Color(0.72f, 0.62f, 0.36f), filled: false, width: 2f);

        var recon = Sim.GetNextWaveRecon();
        DrawString(font, new Vector2(mr.Position.X + 24, mr.Position.Y + 34), $"QUARTERMASTER SHOP  ·  {Sim.Build.Castellan.Name}  ·  Stone: {Sim.Build.Currency}  ·  Slots: {Sim.Build.EquippedItems.Count}/{AlpineBuildState.MaxSlots}", HorizontalAlignment.Left, mw - 48, 18, new Color(1f, 0.92f, 0.68f));
        DrawString(font, new Vector2(mr.Position.X + 24, mr.Position.Y + 60), $"Next Wave ({recon.Wave}/{AlpineSimulation.TotalWaves}): {recon.Summary} ({recon.TotalEnemies} foes)", HorizontalAlignment.Left, mw - 48, 13, new Color(0.76f, 0.84f, 0.96f));

        // 4 Shop Cards with BUY + LOCK
        float cw = (mw - 76f) / 4f;
        for (int i = 0; i < Sim.Build.Offers.Count; i++)
        {
            var offer = Sim.Build.Offers[i];
            var cr = new Rect2(mr.Position.X + 22 + i * (cw + 10), mr.Position.Y + 80, cw, 224);
            Color bg = offer.Purchased ? new Color(0.10f, 0.12f, 0.16f, 0.7f) : offer.Locked ? new Color(0.18f, 0.22f, 0.32f) : new Color(0.13f, 0.17f, 0.25f);
            DrawRect(cr, bg);
            DrawRect(cr, offer.Locked ? new Color(1f, 0.82f, 0.32f) : new Color(0.46f, 0.56f, 0.72f), filled: false, width: offer.Locked ? 2.5f : 1.2f);

            string tagLine = offer.Item.SecondaryTag.HasValue ? $"[{offer.Item.PrimaryTag} / {offer.Item.SecondaryTag}]" : $"[{offer.Item.PrimaryTag}]";
            DrawString(font, new Vector2(cr.Position.X + 12, cr.Position.Y + 26), offer.Item.Name, HorizontalAlignment.Left, cw - 20, 15, new Color(1f, 0.94f, 0.78f));
            DrawString(font, new Vector2(cr.Position.X + 12, cr.Position.Y + 46), tagLine, HorizontalAlignment.Left, cw - 20, 12, new Color(0.56f, 0.82f, 1.0f));
            DrawMultilineString(font, new Vector2(cr.Position.X + 12, cr.Position.Y + 76), offer.Item.Description, HorizontalAlignment.Left, cw - 22, 13, 4, new Color(0.88f, 0.90f, 0.94f));

            int idx = i;
            if (!offer.Purchased)
            {
                bool canBuy = Sim.Build.Currency >= offer.Item.Cost && Sim.Build.EquippedItems.Count < AlpineBuildState.MaxSlots;
                DrawButton(font, new Rect2(cr.Position.X + 12, cr.Position.Y + 144, cw - 24, 34), $"BUY ({offer.Item.Cost})", canBuy ? new Color(0.20f, 0.56f, 0.36f) : new Color(0.22f, 0.22f, 0.26f), () => BuyOfferClicked?.Invoke(idx));
                DrawButton(font, new Rect2(cr.Position.X + 12, cr.Position.Y + 184, cw - 24, 28), offer.Locked ? "UNLOCK" : "LOCK", offer.Locked ? new Color(0.66f, 0.50f, 0.16f) : new Color(0.24f, 0.28f, 0.38f), () => LockOfferClicked?.Invoke(idx));
            }
            else
            {
                DrawString(font, new Vector2(cr.Position.X + 12, cr.Position.Y + 168), "PURCHASED", HorizontalAlignment.Left, cw - 24, 14, new Color(0.55f, 0.88f, 0.62f));
            }
        }

        // Tag Synergy Strip (2 / 4 / 6)
        string syn = string.Join("   |   ", Enum.GetValues<AlpineTag>().Select(t => $"{t}: {Sim.Build.TagCounts[t]} (T{Sim.Build.SynergyTier(t)})"));
        DrawString(font, new Vector2(mr.Position.X + 24, mr.Position.Y + 332), "SYNERGIES (2/4/6):  " + syn, HorizontalAlignment.Left, mw - 48, 13, new Color(0.76f, 0.90f, 1.0f));
        string rel = Sim.Build.Relics.Count > 0 ? "RELICS: " + string.Join(", ", Sim.Build.Relics) : "RELICS: none";
        DrawString(font, new Vector2(mr.Position.X + 24, mr.Position.Y + 356), rel, HorizontalAlignment.Left, mw - 48, 12, new Color(0.98f, 0.82f, 0.50f));

        // Action Buttons: Reroll & Start Wave
        DrawButton(font, new Rect2(mr.Position.X + 24, mr.Position.Y + 382, 220, 44), $"REROLL ({Sim.Build.CurrentRerollCost} Stone)", new Color(0.46f, 0.36f, 0.18f), () => RerollClicked?.Invoke());
        DrawButton(font, new Rect2(mr.Position.X + mw - 244, mr.Position.Y + 382, 220, 44), $"START WAVE {Sim.WaveNumber + 1}", new Color(0.18f, 0.52f, 0.82f), () => StartWaveClicked?.Invoke());
    }

    private void DrawEndBanner(Font font, Vector2 vp)
    {
        var r = new Rect2(vp.X * 0.5f - 240, vp.Y * 0.5f - 70, 480, 140);
        DrawRect(r, new Color(0.06f, 0.08f, 0.12f, 0.94f));
        DrawRect(r, Sim.Phase == AlpinePhase.Victory ? new Color(0.32f, 0.88f, 0.48f) : new Color(0.92f, 0.30f, 0.24f), filled: false, width: 2.5f);
        DrawString(font, new Vector2(r.Position.X + 24, r.Position.Y + 52), Sim.Phase == AlpinePhase.Victory ? "VICTORY — CITADEL HELD!" : "DEFEAT — KEEP FALLEN", HorizontalAlignment.Left, r.Size.X - 48, 22, Colors.White);
        DrawString(font, new Vector2(r.Position.X + 24, r.Position.Y + 96), $"Total Kills: {Sim.TotalKills}  ·  Castellan: {Sim.Build.Castellan.Name}", HorizontalAlignment.Left, r.Size.X - 48, 15, new Color(0.88f, 0.90f, 0.94f));
    }

    private void DrawButton(Font font, Rect2 r, string label, Color bg, Action onClick)
    {
        DrawRect(r, bg);
        DrawRect(r, new Color(0.86f, 0.90f, 0.96f, 0.65f), filled: false, width: 1.2f);
        DrawString(font, new Vector2(r.Position.X + 10, r.Position.Y + r.Size.Y * 0.5f + 5), label, HorizontalAlignment.Center, r.Size.X - 20, 13, Colors.White);
        buttons.Add((r, onClick));
    }
}
