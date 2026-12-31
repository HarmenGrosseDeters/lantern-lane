using Godot;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Minimal diegetic HUD layer: HP, Posture, Lantern Oil gems, Sparse Trap slot,
/// 2 Relic Sockets, data-driven Boss Bar, Shrine Relic-Swap Menu, and [H] Controls card.
/// </summary>
public partial class VigilHud : CanvasLayer
{
    public VigilSimulation Sim { get; set; } = null!;
    public VigilSettings? Settings { get; set; }
    public bool ShowHelp { get; set; }
    public bool ShowDebug { get; set; }
    public float SaveIndicatorAlpha { get; set; }

    private HudCanvas canvas = null!;

    public override void _Ready()
    {
        Layer = 10;
        canvas = new HudCanvas { Hud = this };
        AddChild(canvas);
    }

    public void Refresh() => canvas?.QueueRedraw();

    private partial class HudCanvas : Control
    {
        public VigilHud Hud { get; set; } = null!;

        public override void _Ready()
        {
            SetAnchorsPreset(LayoutPreset.FullRect);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        private string KeyOf(string actionId, string fallback) => Hud.Settings?.FormatKey(actionId) ?? fallback;

        public override void _Draw()
        {
            var sim = Hud.Sim;
            if (sim == null) return;
            var pl = sim.Player;
            var font = ThemeDB.FallbackFont;
            var vp = GetViewportRect().Size;

            // Top-Left: Compact Hunter Status Panel
            DrawRect(new Rect2(18, 16, 296, 108), new Color(0.04f, 0.05f, 0.09f, 0.78f));
            DrawRect(new Rect2(18, 16, 296, 108), new Color(0.42f, 0.46f, 0.58f, 0.65f), filled: false, width: 1.5f);

            // HP Bar
            DrawString(font, new Vector2(28, 36), $"LEBEN  {pl.Hp}/{pl.MaxHp}", HorizontalAlignment.Left, -1, 13, new Color(0.95f, 0.92f, 0.86f));
            DrawRect(new Rect2(28, 42, 272, 12), new Color(0.10f, 0.08f, 0.10f));
            DrawRect(new Rect2(28, 42, 272f * pl.Hp / Math.Max(1, pl.MaxHp), 12), new Color(0.84f, 0.24f, 0.28f));

            // Posture Bar
            DrawRect(new Rect2(28, 57, 272, 6), new Color(0.10f, 0.10f, 0.12f));
            DrawRect(new Rect2(28, 57, 272f * (float)Math.Clamp(pl.Posture / pl.MaxPosture, 0.0, 1.0), 6), new Color(0.98f, 0.80f, 0.30f));

            // Lantern Oil gems
            DrawString(font, new Vector2(28, 82), "LATERNE:", HorizontalAlignment.Left, -1, 12, new Color(0.98f, 0.86f, 0.48f));
            for (int i = 0; i < pl.MaxOilCharges; i++)
            {
                var col = i < pl.OilCharges ? new Color(1.0f, 0.86f, 0.36f) : new Color(0.22f, 0.24f, 0.28f);
                DrawCircle(new Vector2(106 + i * 22, 77), 6.5f, col);
            }

            // Active Trap + Charges
            int charges = pl.TrapCharges.TryGetValue(pl.SelectedTrap, out int c) ? c : 0;
            int maxC = pl.MaxTrapCharges[pl.SelectedTrap];
            DrawString(font, new Vector2(28, 108),
                $"[{KeyOf("UseTrap", "Q")}] {CombatConfig.TrapDisplayName(pl.SelectedTrap)} ({charges}/{maxC}) · [{KeyOf("CycleTrap", "Tab")}]",
                HorizontalAlignment.Left, -1, 12, new Color(0.70f, 0.90f, 0.98f));

            // Top-Right: Room Title, Difficulty Preset & Active Relics (2 sockets)
            DrawRect(new Rect2(vp.X - 336, 16, 318, 92), new Color(0.04f, 0.05f, 0.09f, 0.78f));
            DrawRect(new Rect2(vp.X - 336, 16, 318, 92), new Color(0.42f, 0.46f, 0.58f, 0.65f), filled: false, width: 1.5f);

            DrawString(font, new Vector2(vp.X - 324, 36), sim.CurrentRoom.Title, HorizontalAlignment.Left, -1, 14, new Color(0.98f, 0.88f, 0.58f));
            string diffStr = sim.Difficulty == DifficultyPreset.Generous ? "Parry: Großzügig (240ms) [F2]" : "Parry: Standard (170ms) [F2]";
            DrawString(font, new Vector2(vp.X - 324, 56), diffStr, HorizontalAlignment.Left, -1, 11, new Color(0.75f, 0.80f, 0.90f));

            string relText = pl.EquippedRelics.Count == 0
                ? "Relikte (0/2): Keine ausgerüstet"
                : $"Relikte ({pl.EquippedRelics.Count}/2): " + string.Join(" · ", pl.EquippedRelics.Select(CombatConfig.RelicDisplayName));
            DrawString(font, new Vector2(vp.X - 324, 78), relText, HorizontalAlignment.Left, 296, 11, new Color(0.96f, 0.80f, 0.42f));
            DrawString(font, new Vector2(vp.X - 324, 98), "[Esc] Pause · [H] Hilfe · [R] Neustart", HorizontalAlignment.Left, -1, 11, new Color(0.62f, 0.68f, 0.78f));

            // Top-Center: Status Banner (auto-fits width cleanly without clipping)
            if (sim.BannerTimer > 0.0 && !string.IsNullOrEmpty(sim.StatusBanner))
            {
                float maxW = Math.Max(360f, vp.X - 684f);
                int bSize = 13;
                float textW = font.GetStringSize(sim.StatusBanner, HorizontalAlignment.Left, -1, bSize).X;
                if (textW > maxW - 24f)
                {
                    bSize = 12;
                    textW = font.GetStringSize(sim.StatusBanner, HorizontalAlignment.Left, -1, bSize).X;
                }
                if (textW > maxW - 24f)
                    bSize = 11;

                float w = Math.Clamp(textW + 32f, 360f, maxW);
                float x = (vp.X - w) * 0.5f;
                DrawRect(new Rect2(x, 18, w, 34), new Color(0.05f, 0.06f, 0.11f, 0.86f));
                DrawRect(new Rect2(x, 18, w, 34), new Color(0.96f, 0.82f, 0.40f, 0.72f), filled: false, width: 1.5f);
                DrawString(font, new Vector2(x + 12, 40), sim.StatusBanner, HorizontalAlignment.Center, w - 24f, bSize, new Color(1.0f, 0.94f, 0.74f));
            }

            // Bottom-Center: Data-driven Boss Bar for any living boss in the player's room or aggro radius
            var boss = sim.Ghosts.FirstOrDefault(g => g.IsBoss && g.IsAlive);
            if (boss != null &&
                (sim.CurrentRoom.Bounds.Contains(boss.Position) || (boss.Position - pl.Position).Length <= boss.AggroRange + 1.5))
            {
                float bw = 540f;
                float bx = (vp.X - bw) * 0.5f;
                float by = vp.Y - 68f;
                DrawRect(new Rect2(bx - 10, by - 24, bw + 20, 56), new Color(0.04f, 0.04f, 0.08f, 0.82f));
                string title = boss.BossPhase2
                    ? $"{boss.Name.ToUpperInvariant()}  —  PHASE II"
                    : boss.Name.ToUpperInvariant();
                DrawString(font, new Vector2(bx, by - 6), title, HorizontalAlignment.Left, -1, 14, new Color(0.98f, 0.88f, 0.62f));
                DrawRect(new Rect2(bx, by + 2, bw, 13), new Color(0.12f, 0.08f, 0.12f));
                DrawRect(new Rect2(bx, by + 2, bw * boss.Hp / Math.Max(1, boss.MaxHp), 13),
                    boss.IsManifested ? new Color(0.86f, 0.24f, 0.34f) : new Color(0.45f, 0.70f, 0.88f));
                DrawRect(new Rect2(bx, by + 18, bw, 6), new Color(0.10f, 0.10f, 0.14f));
                DrawRect(new Rect2(bx, by + 18, bw * (float)Math.Clamp(boss.Posture / boss.MaxPosture, 0.0, 1.0), 6),
                    new Color(1.0f, 0.84f, 0.32f));
            }

            // Shrine Relic Swap Overlay
            if (pl.Action == PlayerActionState.ShrineMenu)
            {
                float mw = 480f, mh = 230f;
                float mx = (vp.X - mw) * 0.5f, my = (vp.Y - mh) * 0.5f;
                DrawRect(new Rect2(mx, my, mw, mh), new Color(0.04f, 0.05f, 0.10f, 0.92f));
                DrawRect(new Rect2(mx, my, mw, mh), new Color(0.98f, 0.82f, 0.38f, 0.85f), filled: false, width: 2.0f);
                DrawString(font, new Vector2(mx + 20, my + 32), "SCHREIN · RELIKT-SOCKEL (max. 2 aktiv)", HorizontalAlignment.Left, -1, 15, new Color(1.0f, 0.90f, 0.56f));
                if (pl.CollectedRelics.Count == 0)
                {
                    DrawString(font, new Vector2(mx + 20, my + 74), "Noch keine Relikte gefunden — zerschmettere brüchige Steine!", HorizontalAlignment.Left, -1, 13, new Color(0.78f, 0.82f, 0.90f));
                }
                else
                {
                    for (int i = 0; i < pl.CollectedRelics.Count; i++)
                    {
                        var r = pl.CollectedRelics[i];
                        bool eq = pl.HasRelic(r);
                        float ry = my + 68 + i * 36;
                        string mark = eq ? "[AKTIV]" : "[  -  ]";
                        DrawString(font, new Vector2(mx + 20, ry),
                            $"[{i + 1}] {mark} {CombatConfig.RelicDisplayName(r)}", HorizontalAlignment.Left, -1, 13,
                            eq ? new Color(1.0f, 0.88f, 0.40f) : new Color(0.75f, 0.80f, 0.88f));
                        DrawString(font, new Vector2(mx + 34, ry + 15),
                            CombatConfig.RelicDescription(r), HorizontalAlignment.Left, mw - 50, 11, new Color(0.62f, 0.68f, 0.78f));
                    }
                }
                DrawString(font, new Vector2(mx + 20, my + mh - 18), $"[{KeyOf("Interact", "E")}] oder Bewegung zum Aufstehen", HorizontalAlignment.Left, -1, 12, new Color(0.70f, 0.88f, 0.96f));
            }

            // Optional [H] Controls Help Overlay
            if (Hud.ShowHelp)
            {
                float hw = 450f, hh = 285f;
                float hx = 18f, hy = 136f;
                DrawRect(new Rect2(hx, hy, hw, hh), new Color(0.04f, 0.05f, 0.10f, 0.90f));
                DrawRect(new Rect2(hx, hy, hw, hh), new Color(0.55f, 0.78f, 0.92f, 0.75f), filled: false, width: 1.5f);
                string moveKeys = $"{KeyOf("MoveUp", "W")}/{KeyOf("MoveLeft", "A")}/{KeyOf("MoveDown", "S")}/{KeyOf("MoveRight", "D")}";
                string[] lines =
                {
                    "STEUERUNG — LANTERN LANE: VIGIL",
                    $"{moveKeys} / Stick: Bewegen  ·  Maus: Laterne & Klinge",
                    $"LMB / {KeyOf("LightAttack", "J")} / X: Leichter Hieb (auto-Riposte bei Betäubung!)",
                    $"Shift+LMB / {KeyOf("HeavyAttack", "K")} / Y: Schwerer Hieb (bricht Stein)",
                    $"RMB / {KeyOf("Parry", "L")} / LB: Parieren (Gold-Blitz = Perfekter Parry!)",
                    $"{KeyOf("Dodge", "Leertaste")} / B: Ausweich-Dash (i-Frames + Near-Miss)",
                    $"{KeyOf("LanternFlash", "F")} / RB: Laternen-Blitz (1 Öl, manifestiert Geister)",
                    $"{KeyOf("UseTrap", "Q")}: Falle · Alt+LMB Ziehen: Freihand-Salzkreis",
                    $"{KeyOf("CycleTrap", "Tab")}: Falle wechseln · {KeyOf("Interact", "E")}: Schrein / Hebel / Spiegel",
                    "1-4: Relikte · F2: Parry-Fenster · F3: g3-Debug · Esc: Pause"
                };
                for (int i = 0; i < lines.Length; i++)
                    DrawString(font, new Vector2(hx + 14, hy + 26 + i * 25), lines[i], HorizontalAlignment.Left, -1,
                        i == 0 ? 14 : 12, i == 0 ? new Color(1.0f, 0.90f, 0.56f) : new Color(0.84f, 0.88f, 0.94f));
            }

            if (Hud.SaveIndicatorAlpha > 0.01f)
            {
                DrawString(font, new Vector2(vp.X - 180, vp.Y - 18), "● GESPEICHERT", HorizontalAlignment.Right, 160, 12,
                    new Color(1.0f, 0.88f, 0.44f, Hud.SaveIndicatorAlpha));
            }

            if (Hud.ShowDebug)
            {
                DrawString(font, new Vector2(18, vp.Y - 18),
                    $"g3-DEBUG [F3] · Level={sim.LevelId} · Tick={sim.Tick} · Rebuild={sim.Level.RebuildVersion} · VisTris={sim.Level.VisibilityMesh.Triangles.Count} · NavTris={sim.Level.WalkableMesh.Triangles.Count}",
                    HorizontalAlignment.Left, -1, 12, new Color(0.45f, 1.0f, 0.70f));
            }
        }
    }
}
