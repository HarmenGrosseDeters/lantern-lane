using Godot;
using LanternLane.Vigil.Core.Staff;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Clean, immediately legible HUD for the Staff Arena:
/// - Top-left compact bar: 5 Lives, 3 Parry Charges, Wave &amp; Friendly-Fire score,
/// - Center-top punchy floating callouts (PARRY! +CHARGE, DOMINO x2!, Hit by Bell-Warden sweep!),
/// - Red screen-edge hurt flash so taking damage is unmistakable,
/// - Crisp 1-line bottom controls strip + Esc pause menu &amp; Victory/Defeat summary.
/// </summary>
public sealed partial class StaffHud : Control
{
    public StaffFight? Fight { get; set; }
    public bool Quiet { get; set; }
    public bool Paused => panel.Visible;
    public Action? Resume { get; set; }
    public Action? Restart { get; set; }
    public Action<StaffMode>? SelectMode { get; set; }

    private ColorRect hurtOverlay = null!;
    private Label statsLabel = null!, chargeLabel = null!, calloutLabel = null!, bannerLabel = null!, controlsLabel = null!;
    private PanelContainer panel = null!;
    private double calloutLeft;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Size = GetViewportRect().Size;
        MouseFilter = MouseFilterEnum.Ignore;

        // Subtle red screen-edge flash when hurt
        hurtOverlay = new ColorRect { Color = new Color(0.85f, 0.08f, 0.05f, 0.0f), MouseFilter = MouseFilterEnum.Ignore };
        hurtOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(hurtOverlay);

        // Top-left crisp status card
        var topBox = new PanelContainer { Position = new Vector2(18, 16), MouseFilter = MouseFilterEnum.Ignore };
        var topStyle = new StyleBoxFlat { BgColor = new Color(0.05f, 0.06f, 0.09f, 0.78f), CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 10, ContentMarginBottom = 10 };
        topBox.AddThemeStyleboxOverride("panel", topStyle);
        var topV = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        topV.AddThemeConstantOverride("separation", 4);
        topBox.AddChild(topV);

        statsLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        statsLabel.AddThemeFontSizeOverride("font_size", 18);
        statsLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.90f, 0.78f));
        topV.AddChild(statsLabel);

        chargeLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        chargeLabel.AddThemeFontSizeOverride("font_size", 18);
        chargeLabel.AddThemeColorOverride("font_color", new Color(0.48f, 0.94f, 1.0f));
        topV.AddChild(chargeLabel);
        AddChild(topBox);

        // Center-top floating action / hurt callout (cleanly centered below top edge, never overlapping top-left card)
        calloutLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(calloutLabel);
        calloutLabel.SetAnchorAndOffset(Side.Right, 0.95f, 0);
        calloutLabel.SetAnchorAndOffset(Side.Left, 0.05f, 0);
        calloutLabel.SetAnchorAndOffset(Side.Bottom, 0.0f, 142);
        calloutLabel.SetAnchorAndOffset(Side.Top, 0.0f, 92);
        calloutLabel.AddThemeFontSizeOverride("font_size", 30);
        calloutLabel.AddThemeConstantOverride("outline_size", 7);
        calloutLabel.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.03f, 0.06f, 0.96f));

        // Victory / Defeat banner centered on screen
        bannerLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(bannerLabel);
        bannerLabel.SetAnchorAndOffset(Side.Right, 0.90f, 0);
        bannerLabel.SetAnchorAndOffset(Side.Left, 0.10f, 0);
        bannerLabel.SetAnchorAndOffset(Side.Bottom, 0.65f, 0);
        bannerLabel.SetAnchorAndOffset(Side.Top, 0.30f, 0);
        bannerLabel.AddThemeFontSizeOverride("font_size", 30);
        bannerLabel.AddThemeConstantOverride("outline_size", 8);
        bannerLabel.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.03f, 0.06f, 0.96f));

        // Bottom 1-line controls strip anchored cleanly to the bottom edge
        var botBar = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(botBar);
        botBar.SetAnchorAndOffset(Side.Right, 1.0f, 0);
        botBar.SetAnchorAndOffset(Side.Left, 0.0f, 0);
        botBar.SetAnchorAndOffset(Side.Bottom, 1.0f, 0);
        botBar.SetAnchorAndOffset(Side.Top, 1.0f, -34);
        botBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.04f, 0.05f, 0.08f, 0.78f), ContentMarginTop = 5, ContentMarginBottom = 5 });
        controlsLabel = new Label
        {
            Text = "WASD Move   |   Space Staff-Vault Dash   |   RMB Staff Parry (+Charge & Deflect)   |   LMB Strike / Charged Launch   |   0 Playground   1-3 Waves   |   R Restart",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        controlsLabel.AddThemeFontSizeOverride("font_size", 14);
        controlsLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.90f, 0.84f, 0.95f));
        botBar.AddChild(controlsLabel);

        // Esc pause menu centered properly
        panel = new PanelContainer { Visible = false };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.06f, 0.07f, 0.11f, 0.94f), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8, ContentMarginLeft = 20, ContentMarginRight = 20, ContentMarginTop = 18, ContentMarginBottom = 18 });
        var menuBox = new VBoxContainer();
        menuBox.AddThemeConstantOverride("separation", 10);
        panel.AddChild(menuBox);

        var title = new Label { Text = "Staff Arena — Parry & Friendly Fire", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 22);
        menuBox.AddChild(title);

        void Btn(string text, Action act)
        {
            var b = new Button { Text = text };
            b.Pressed += act;
            menuBox.AddChild(b);
        }

        Btn("Resume (Esc)", () => Resume?.Invoke());
        Btn("Restart Current (R)", () => Restart?.Invoke());
        Btn("0 — Playground (Respawning Practice)", () => SelectMode?.Invoke(StaffMode.Playground));
        Btn("1 — Wave 1 (Chargers + Slinger)", () => SelectMode?.Invoke(StaffMode.Wave1));
        Btn("2 — Wave 2 (Bell-Warden + Pack)", () => SelectMode?.Invoke(StaffMode.Wave2));
        Btn("3 — Wave 3 (Chaos Gauntlet)", () => SelectMode?.Invoke(StaffMode.Wave3));
        Btn("Quit", () => GetTree().Quit());

        AddChild(panel);
        panel.SetAnchorAndOffset(Side.Right, 0.66f, 0);
        panel.SetAnchorAndOffset(Side.Left, 0.34f, 0);
        panel.SetAnchorAndOffset(Side.Bottom, 0.78f, 0);
        panel.SetAnchorAndOffset(Side.Top, 0.22f, 0);
    }

    public void Open(bool open) => panel.Visible = open;

    public void Handle(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape })
            Resume?.Invoke();
    }

    public void Callout(string text, Color color, double duration = 1.65)
    {
        if (Quiet || string.IsNullOrWhiteSpace(text)) return;
        calloutLabel.Text = text;
        calloutLabel.AddThemeColorOverride("font_color", color);
        calloutLeft = duration;
    }

    public override void _Process(double delta)
    {
        var vp = GetViewportRect().Size;
        if (Size != vp) Size = vp;
        if (Fight is not { } f) return;
        Visible = !Quiet || panel.Visible;

        hurtOverlay.Color = new Color(0.85f, 0.08f, 0.05f, (float)(0.34 * f.HurtFlash));

        string livesBar = new string('◆', f.Lives) + new string('◇', StaffFight.MaxLives - f.Lives);
        int alive = f.Enemies.Count(e => e.Alive);
        string waveTxt = f.Playground ? "PLAYGROUND" : $"WAVE {f.Wave}/3";
        statsLabel.Text = $"LIFE  {livesBar}     |     {waveTxt}   ·   FOES {alive}   ·   FF KILLS {f.FriendlyFireKills}";

        string chargePips = new string('★', f.Charge) + new string('☆', StaffFight.MaxCharge - f.Charge);
        string chargeHint = f.Charge > 0 ? "   READY — LMB TO LAUNCH!" : "   (RMB Parry to Charge)";
        chargeLabel.Text = $"STAFF CHARGE  {chargePips}{chargeHint}";
        chargeLabel.AddThemeColorOverride("font_color", f.Charge > 0 ? new Color(0.48f, 0.98f, 1.0f) : new Color(0.76f, 0.74f, 0.68f));

        if (calloutLeft > 0)
        {
            calloutLeft = Math.Max(0, calloutLeft - delta);
            calloutLabel.Modulate = new Color(1, 1, 1, (float)Math.Clamp(calloutLeft / 0.45, 0, 1));
        }
        else
        {
            calloutLabel.Text = "";
        }

        if (f.Over)
        {
            bannerLabel.Visible = true;
            if (f.Won)
            {
                bannerLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.48f));
                bannerLabel.Text = $"HALL CLEARED!\nParries: {f.ParriesLanded}   ·   Friendly-Fire Hits: {f.FriendlyFireHits} (Kills: {f.FriendlyFireKills})   ·   Best Domino: x{Math.Max(1, f.MaxDominoChain)}\nPress R to play again  |  0–3 to jump waves";
            }
            else
            {
                bannerLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.45f, 0.36f));
                string cause = string.IsNullOrEmpty(f.LastHurtCause) ? "Defeated" : $"Final hit: {f.LastHurtCause}";
                bannerLabel.Text = $"DEFEATED\n{cause}\nParries: {f.ParriesLanded}   ·   Friendly-Fire Hits: {f.FriendlyFireHits}\nPress R to retry immediately";
            }
        }
        else
        {
            bannerLabel.Visible = false;
        }
    }
}
