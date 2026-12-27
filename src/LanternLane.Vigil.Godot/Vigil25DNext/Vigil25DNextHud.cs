using Godot;

namespace LanternLane.Vigil.Godot.Vigil25DNext;

/// <summary>
/// Clean, atmospheric Lab HUD for the Vigil 2.5D Next-Gen Engine Prototype:
/// displays current curved-spline segment, active depth lane, cinema camera lens/yaw,
/// interactive engine feature toggle states (F1..F4), and contextual action callouts.
/// </summary>
public sealed partial class Vigil25DNextHud : Control
{
    public bool Quiet { get; set; }

    private Label headerLabel = null!, telemetryLabel = null!, bannerLabel = null!, calloutLabel = null!;
    private double bannerLeft, calloutLeft;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        // Subtle Ori-style dark Gothic radial vignette
        var vigShader = new Shader
        {
            Code = """
                shader_type canvas_item;
                void fragment() {
                    vec2 d = UV * 2.0 - 1.0;
                    d.x *= 0.85;
                    float vig = smoothstep(0.58, 1.40, length(d));
                    float bot = smoothstep(0.84, 1.0, UV.y) * 0.36;
                    COLOR = vec4(0.05, 0.04, 0.09, clamp(vig * 0.44 + bot, 0.0, 0.62));
                }
                """
        };
        var vignette = new ColorRect { Material = new ShaderMaterial { Shader = vigShader }, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(vignette);
        vignette.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // Top-left Gothic engine telemetry badge
        var topBox = new PanelContainer { Position = new Vector2(18, 16), MouseFilter = MouseFilterEnum.Ignore };
        topBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.07f, 0.06f, 0.11f, 0.82f),
            BorderColor = new Color(0.62f, 0.50f, 0.26f, 0.72f),
            BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 9, ContentMarginBottom = 9
        });
        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 3);
        topBox.AddChild(vbox);

        headerLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        headerLabel.AddThemeFontSizeOverride("font_size", 16);
        headerLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.48f));
        vbox.AddChild(headerLabel);

        telemetryLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        telemetryLabel.AddThemeFontSizeOverride("font_size", 13);
        telemetryLabel.AddThemeColorOverride("font_color", new Color(0.74f, 0.90f, 0.82f));
        vbox.AddChild(telemetryLabel);
        AddChild(topBox);

        // Center-top segment banner (Right/Bottom set BEFORE Left/Top!)
        bannerLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(bannerLabel);
        bannerLabel.SetAnchorAndOffset(Side.Right, 0.92f, 0);
        bannerLabel.SetAnchorAndOffset(Side.Left, 0.08f, 0);
        bannerLabel.SetAnchorAndOffset(Side.Bottom, 0.0f, 72);
        bannerLabel.SetAnchorAndOffset(Side.Top, 0.0f, 20);
        bannerLabel.AddThemeFontSizeOverride("font_size", 24);
        bannerLabel.AddThemeConstantOverride("outline_size", 7);
        bannerLabel.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.04f, 0.09f, 0.95f));
        bannerLabel.AddThemeColorOverride("font_color", new Color(0.86f, 0.92f, 0.68f));

        // Center action callout
        calloutLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(calloutLabel);
        calloutLabel.SetAnchorAndOffset(Side.Right, 0.92f, 0);
        calloutLabel.SetAnchorAndOffset(Side.Left, 0.08f, 0);
        calloutLabel.SetAnchorAndOffset(Side.Bottom, 0.0f, 122);
        calloutLabel.SetAnchorAndOffset(Side.Top, 0.0f, 76);
        calloutLabel.AddThemeFontSizeOverride("font_size", 22);
        calloutLabel.AddThemeConstantOverride("outline_size", 6);
        calloutLabel.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.04f, 0.08f, 0.96f));

        // Bottom 1-line controls strip (Right/Bottom set BEFORE Left/Top!)
        var botBar = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(botBar);
        botBar.SetAnchorAndOffset(Side.Right, 1.0f, 0);
        botBar.SetAnchorAndOffset(Side.Left, 0.0f, 0);
        botBar.SetAnchorAndOffset(Side.Bottom, 1.0f, 0);
        botBar.SetAnchorAndOffset(Side.Top, 1.0f, -32);
        botBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.06f, 0.05f, 0.09f, 0.80f), ContentMarginTop = 4, ContentMarginBottom = 4 });
        var controls = new Label
        {
            Text = "A/D Move  |  W/Space Jump  |  Shift Dash  |  LMB Slash/Shatter/Tear  |  E Switch Lane  |  Q Weapon  |  1-3 Zones  |  F1 Yaw/FOV  F2 Cutaway  F3 Lightning  F4 DoF  F5 Escher  |  R Reset",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        controls.AddThemeFontSizeOverride("font_size", 12);
        controls.AddThemeColorOverride("font_color", new Color(0.88f, 0.87f, 0.80f, 0.94f));
        botBar.AddChild(controls);
    }

    public void SetTelemetry(string segment, string lane, string weapon, float fovDeg, float yawDeg, bool cinemaOn, bool cutawayOn, bool dofOn, bool escherOn = false)
    {
        if (headerLabel == null) return;
        headerLabel.Text = $"VIGIL 2.5D LAB   |   {segment}   ·   {lane}   ·   {weapon}";
        telemetryLabel.Text = $"Lens {fovDeg:F0}° · Micro-Yaw {yawDeg:+0.0;-0.0;0.0}°   |   [F1] Cinema:{(cinemaOn ? "ON" : "FLAT")}  [F2] Cutaway:{(cutawayOn ? "ON" : "CLOSED")}  [F3] Storm  [F4] DoF:{(dofOn ? "ON" : "OFF")}  [F5] Escher:{(escherOn ? "ETCH" : "ORI")}";
    }

    public void ShowBanner(string title, double duration = 3.0)
    {
        if (Quiet || bannerLabel == null) return;
        bannerLabel.Text = title;
        bannerLeft = duration;
    }

    public void Callout(string text, Color color, double duration = 1.9)
    {
        if (Quiet || calloutLabel == null || string.IsNullOrWhiteSpace(text)) return;
        calloutLabel.Text = text;
        calloutLabel.AddThemeColorOverride("font_color", color);
        calloutLeft = duration;
    }

    public override void _Process(double delta)
    {
        var vp = GetViewportRect().Size;
        if (Size != vp) Size = vp;
        Visible = !Quiet;

        if (bannerLeft > 0)
        {
            bannerLeft = Math.Max(0, bannerLeft - delta);
            bannerLabel.Modulate = new Color(1, 1, 1, (float)Math.Clamp(bannerLeft / 0.65, 0, 1));
        }
        else bannerLabel.Text = "";

        if (calloutLeft > 0)
        {
            calloutLeft = Math.Max(0, calloutLeft - delta);
            calloutLabel.Modulate = new Color(1, 1, 1, (float)Math.Clamp(calloutLeft / 0.45, 0, 1));
        }
        else calloutLabel.Text = "";
    }
}
