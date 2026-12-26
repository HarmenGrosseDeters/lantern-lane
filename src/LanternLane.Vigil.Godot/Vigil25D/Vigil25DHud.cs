using Godot;
using LanternLane.Vigil.Core.Vigil25D;

namespace LanternLane.Vigil.Godot.Vigil25D;

/// <summary>
/// Clean, atmospheric Gothic HUD for the Vigil 2.5D Vertical Slice:
/// - Top-left: Lantern Flame pips (with pulsing orange Ember Rally slot), Trick Weapon form, and Staff Charges,
/// - Center-top: Atmospheric Zone Banner &amp; crisp Parry / Ember Rally / Domino / Hurt callouts,
/// - Bottom: Clean 1-line controls strip.
/// </summary>
public sealed partial class Vigil25DHud : Control
{
    public Vigil25DSim? Sim { get; set; }
    public bool Quiet { get; set; }

    private ColorRect hurtOverlay = null!;
    private Label flameLabel = null!, weaponLabel = null!, zoneLabel = null!, calloutLabel = null!;
    private double calloutLeft, zoneLeft;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Size = GetViewportRect().Size;
        MouseFilter = MouseFilterEnum.Ignore;

        // Subtle Ori-style dark Gothic corner vignette framing the luminous center
        var vigShader = new Shader
        {
            Code = """
                shader_type canvas_item;
                void fragment() {
                    vec2 d = UV * 2.0 - 1.0;
                    d.x *= 0.85;
                    float r = length(d);
                    float vig = smoothstep(0.55, 1.38, r);
                    float bot = smoothstep(0.80, 1.0, UV.y) * 0.42;
                    COLOR = vec4(0.05, 0.04, 0.09, clamp(vig * 0.48 + bot, 0.0, 0.65));
                }
                """
        };
        var vignette = new ColorRect { Material = new ShaderMaterial { Shader = vigShader }, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(vignette);
        vignette.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        hurtOverlay = new ColorRect { Color = new Color(0.85f, 0.14f, 0.08f, 0.0f), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(hurtOverlay);
        hurtOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // Top-left Gothic dark translucent card
        var topBox = new PanelContainer { Position = new Vector2(18, 16), MouseFilter = MouseFilterEnum.Ignore };
        topBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.06f, 0.11f, 0.80f),
            BorderColor = new Color(0.55f, 0.44f, 0.24f, 0.65f),
            BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 9, ContentMarginBottom = 9
        });
        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 3);
        topBox.AddChild(vbox);

        flameLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        flameLabel.AddThemeFontSizeOverride("font_size", 17);
        flameLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.84f, 0.48f));
        vbox.AddChild(flameLabel);

        weaponLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        weaponLabel.AddThemeFontSizeOverride("font_size", 15);
        weaponLabel.AddThemeColorOverride("font_color", new Color(0.68f, 0.92f, 0.98f));
        vbox.AddChild(weaponLabel);
        AddChild(topBox);

        // Center-top Gothic zone title banner
        zoneLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(zoneLabel);
        zoneLabel.SetAnchorAndOffset(Side.Right, 0.92f, 0);
        zoneLabel.SetAnchorAndOffset(Side.Left, 0.08f, 0);
        zoneLabel.SetAnchorAndOffset(Side.Bottom, 0.0f, 76);
        zoneLabel.SetAnchorAndOffset(Side.Top, 0.0f, 22);
        zoneLabel.AddThemeFontSizeOverride("font_size", 26);
        zoneLabel.AddThemeConstantOverride("outline_size", 7);
        zoneLabel.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.04f, 0.09f, 0.95f));
        zoneLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.68f));

        // Center action / hurt callout below zone banner
        calloutLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(calloutLabel);
        calloutLabel.SetAnchorAndOffset(Side.Right, 0.92f, 0);
        calloutLabel.SetAnchorAndOffset(Side.Left, 0.08f, 0);
        calloutLabel.SetAnchorAndOffset(Side.Bottom, 0.0f, 132);
        calloutLabel.SetAnchorAndOffset(Side.Top, 0.0f, 84);
        calloutLabel.AddThemeFontSizeOverride("font_size", 26);
        calloutLabel.AddThemeConstantOverride("outline_size", 7);
        calloutLabel.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.04f, 0.08f, 0.96f));

        // Bottom 1-line controls strip (Right/Bottom set BEFORE Left/Top!)
        var botBar = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(botBar);
        botBar.SetAnchorAndOffset(Side.Right, 1.0f, 0);
        botBar.SetAnchorAndOffset(Side.Left, 0.0f, 0);
        botBar.SetAnchorAndOffset(Side.Bottom, 1.0f, 0);
        botBar.SetAnchorAndOffset(Side.Top, 1.0f, -32);
        botBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.06f, 0.05f, 0.09f, 0.78f), ContentMarginTop = 4, ContentMarginBottom = 4 });
        var controls = new Label
        {
            Text = "A/D Move  |  W/Space Jump  |  Shift Quickstep  |  LMB Strike / Charged Launch  |  Q Transform Sabre↔Staff  |  RMB Lantern-Flash Parry  |  1-3 Zones  |  R Restart",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        controls.AddThemeFontSizeOverride("font_size", 13);
        controls.AddThemeColorOverride("font_color", new Color(0.88f, 0.86f, 0.78f, 0.92f));
        botBar.AddChild(controls);
    }

    public void ShowZone(string title, double duration = 2.8)
    {
        if (Quiet) return;
        zoneLabel.Text = title;
        zoneLeft = duration;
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
        if (Sim is not { } s) return;
        Visible = !Quiet;

        hurtOverlay.Color = new Color(0.88f, 0.16f, 0.08f, (float)(0.30 * s.HurtFlash));

        string flames = new string('◆', s.Lives);
        if (s.RallyLeft > 0 && s.Lives < Vigil25DSim.MaxLives)
            flames += "◈" + new string('◇', Math.Max(0, Vigil25DSim.MaxLives - s.Lives - 1));
        else
            flames += new string('◇', Math.Max(0, Vigil25DSim.MaxLives - s.Lives));
        string rallyNote = s.RallyLeft > 0 ? $"  [RALLY {s.RallyLeft:0.0}s]" : "";
        flameLabel.Text = $"FLAME  {flames}{rallyNote}   |   {Vigil25DSim.ZoneTitle(s.CurrentZone)}";

        string formTxt = s.Form == TrickForm.SabreLantern ? "SABRE & LANTERN (Q: Staff)" : "CLOCKWORK STAFF (Q: Sabre)";
        string charges = new string('★', s.Charge) + new string('☆', Vigil25DSim.MaxCharge - s.Charge);
        weaponLabel.Text = $"{formTxt}   ·   CHARGE {charges}";

        if (zoneLeft > 0)
        {
            zoneLeft = Math.Max(0, zoneLeft - delta);
            zoneLabel.Modulate = new Color(1, 1, 1, (float)Math.Clamp(zoneLeft / 0.65, 0, 1));
        }
        else zoneLabel.Text = "";

        if (calloutLeft > 0)
        {
            calloutLeft = Math.Max(0, calloutLeft - delta);
            calloutLabel.Modulate = new Color(1, 1, 1, (float)Math.Clamp(calloutLeft / 0.45, 0, 1));
        }
        else calloutLabel.Text = "";
    }
}
