using System;
using System.Globalization;
using System.IO;
using System.Text;
using Godot;
using g3;
using LanternLane.Vigil.Core.Vigil25DNext;
using LanternLane.Vigil.Godot.Vigil25DNext;

namespace LanternLane.Vigil.Godot.VigilCompare;

/// <summary>
/// Interactive Side-by-Side A/B Visual Comparison Lab (<c>--vigil25d-compare</c>):
/// runs TWO pure, isolated 3D worlds in synchronized <see cref="SubViewport"/> instances
/// (each with <c>OwnWorld3D = true</c>, real shadow atlases, and identical Hunter + camera):
/// <list type="bullet">
/// <item><b>Mode A ([1]) — Pure 3D Stylized Diorama</b> (Little Nightmares / Inside / Trine 5):
/// 100% real 3D Gothic architecture, deep vaulted cloister arches, oblique receding townhouse wing,
/// wrought-iron railings, PBR normal/roughness wet cobbles, real shadow-casting directional/spot/omni lights,
/// and real 3D depth fog.</item>
/// <item><b>Mode B ([2]) — Pure 2.5D Painterly Relit Parallax</b> (Ori / Hollow Knight / Replaced):
/// bespoke lineless painterly layers with paired multi-scale normal maps, 8-plane atmospheric depth/contrast
/// hierarchy, real Godot PBR shadow-casting lighting, and the geometry3Sharp Parallax stack
/// (<c>CatmullRomCurve2</c>, <c>PolygonEdgeRibbon2d</c>, <c>FeatheredSkirt2d</c>, <c>PolygonGradient2d</c>,
/// <c>DirectionalLightShafts2d</c>, <c>CageWeights2d</c>, <c>ParallaxLayerBlender2d</c>).</item>
/// <item><b>Split View ([3])</b>: renders Mode A (left) and Mode B (right) live side-by-side in lockstep.</item>
/// </list>
/// CLI: <c>--vigil25d-compare [--mode=diorama|parallax|split] [--pos=12.2] [--moon=0] [--shot=file.png] [--at=N] [--smoke=file.txt] [--quiet]</c>
/// </summary>
public sealed partial class VigilCompareScene : Node
{
    private enum ViewMode { Diorama = 0, Parallax = 1, Split = 2 }

    private const double Gravity = -24.0;
    private const double MoveSpeed = 5.8;
    private const double DashSpeed = 12.6;
    private const double JumpVel = 9.0;

    private BishopFrameCurve3d curve = null!;
    private VigilCompareDioramaBuilder.Rig rigA = null!;
    private VigilCompareParallaxBuilder.Rig rigB = null!;

    private SubViewportContainer containerA = null!, containerB = null!;
    private SubViewport vpA = null!, vpB = null!;
    private ColorRect splitDivider = null!;
    private PanelContainer badgeLeft = null!, badgeRight = null!;
    private Label badgeLeftLabel = null!, badgeRightLabel = null!, controlsLabel = null!;

    private ViewMode viewMode = ViewMode.Split;
    private double hunterS = 12.2, hunterY = 0.0, hunterVelS = 0.0, hunterVelY = 0.0;
    private double camS = 12.2, camY = 2.45;
    private float currentYawDeg = 0.0f;
    private bool facingRight = true;
    private double dashLeft, animTime;
    private bool lanternBoost = false;
    private float moonSweepDeg = 0.0f;
    private bool moonSweepAuto = false;

    private string? shotPath, smokePath;
    private int shotAt = 18, frameSteps = 0;
    private bool quiet, shotSaved, quitQueued;

    public override void _Ready()
    {
        ParseArgs();

        curve = new BishopFrameCurve3d(
            new[]
            {
                new Vector3d(0.0, 0.0, 0.0),
                new Vector3d(8.5, 0.0, -0.35),
                new Vector3d(17.5, 0.0, -1.55),
                new Vector3d(26.5, 0.0, -3.90)
            },
            samplesPerSegment: 24,
            lockWorldUp: true);

        bool isForwardPlus = RenderingServer.GetCurrentRenderingMethod() != "gl_compatibility";

        // Build dual isolated SubViewports with full 2048px positional shadow atlases!
        var uiRoot = new Control { Name = "CompareLayout", MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(uiRoot);
        uiRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        (containerA, vpA) = CreateViewport("SubViewportA_Diorama");
        (containerB, vpB) = CreateViewport("SubViewportB_Parallax");
        uiRoot.AddChild(containerA);
        uiRoot.AddChild(containerB);

        rigA = new VigilCompareDioramaBuilder(curve).Build(vpA, isForwardPlus);
        rigB = new VigilCompareParallaxBuilder(curve).Build(vpB, isForwardPlus);

        BuildOverlayHud(uiRoot);
        ApplyViewModeLayout();

        camS = hunterS;
        camY = hunterY + 2.45;
        UpdateBothWorlds(1.0 / 60.0);

        if (!string.IsNullOrEmpty(smokePath))
            RunSmokeAndQuit();
    }

    private static (SubViewportContainer Container, SubViewport Viewport) CreateViewport(string name)
    {
        var container = new SubViewportContainer
        {
            Name = name + "_Container",
            Stretch = true,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var vp = new SubViewport
        {
            Name = name,
            OwnWorld3D = true,
            HandleInputLocally = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            PositionalShadowAtlasSize = 2048,
            PositionalShadowAtlasQuad0 = Viewport.PositionalShadowAtlasQuadrantSubdiv.Subdiv4,
            PositionalShadowAtlasQuad1 = Viewport.PositionalShadowAtlasQuadrantSubdiv.Subdiv4,
            Msaa3D = Viewport.Msaa.Msaa2X
        };
        container.AddChild(vp);
        return (container, vp);
    }

    private void BuildOverlayHud(Control root)
    {
        // Subtle Ori-style dark Gothic radial vignette across viewport
        var vigShader = new Shader
        {
            Code = """
                shader_type canvas_item;
                void fragment() {
                    vec2 d = UV * 2.0 - 1.0;
                    d.x *= 0.85;
                    float vig = smoothstep(0.62, 1.42, length(d));
                    float bot = smoothstep(0.86, 1.0, UV.y) * 0.34;
                    COLOR = vec4(0.03, 0.03, 0.06, clamp(vig * 0.38 + bot, 0.0, 0.54));
                }
                """
        };
        var vig = new ColorRect { Material = new ShaderMaterial { Shader = vigShader }, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(vig);
        vig.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        // Hairline antique-gold split divider (visible only in Split Mode)
        splitDivider = new ColorRect { Color = new Color(0.76f, 0.64f, 0.36f, 0.85f), MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(splitDivider);

        (badgeLeft, badgeLeftLabel) = CreateBadge(new Color(1.0f, 0.84f, 0.48f));
        (badgeRight, badgeRightLabel) = CreateBadge(new Color(0.76f, 0.92f, 0.72f));
        root.AddChild(badgeLeft);
        root.AddChild(badgeRight);

        // Bottom compact 1-line controls strip (Right/Bottom set BEFORE Left/Top!)
        var botBar = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(botBar);
        botBar.SetAnchorAndOffset(Side.Right, 1.0f, 0);
        botBar.SetAnchorAndOffset(Side.Left, 0.0f, 0);
        botBar.SetAnchorAndOffset(Side.Bottom, 1.0f, 0);
        botBar.SetAnchorAndOffset(Side.Top, 1.0f, -30);
        botBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.04f, 0.04f, 0.07f, 0.82f), ContentMarginTop = 4, ContentMarginBottom = 4 });
        controlsLabel = new Label
        {
            Text = "[1] Mode A: Pure 3D Diorama   |   [2] Mode B: Pure 2.5D Relit Parallax   |   [3] Live Split-Screen   |   [Tab] Instant A/B Flip   |   A/D Move  W/Space Jump  Shift Dash   |   [F] Lantern Boost  [L] Sweep Moonlight",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        controlsLabel.AddThemeFontSizeOverride("font_size", 12);
        controlsLabel.AddThemeColorOverride("font_color", new Color(0.88f, 0.87f, 0.80f, 0.94f));
        botBar.AddChild(controlsLabel);

        if (quiet)
        {
            badgeLeft.Visible = false;
            badgeRight.Visible = false;
            botBar.Visible = false;
        }
    }

    private static (PanelContainer Panel, Label Label) CreateBadge(Color textColor)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.05f, 0.09f, 0.82f),
            BorderColor = new Color(0.64f, 0.54f, 0.30f, 0.72f),
            BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 7, ContentMarginBottom = 7
        });
        var label = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", 14);
        label.AddThemeColorOverride("font_color", textColor);
        panel.AddChild(label);
        return (panel, label);
    }

    private void ApplyViewModeLayout()
    {
        Vector2 vpSize = GetViewport().GetVisibleRect().Size;
        if (vpSize.X < 64 || vpSize.Y < 64)
            vpSize = new Vector2(1280, 720);

        float halfW = MathF.Floor(vpSize.X * 0.5f);

        switch (viewMode)
        {
            case ViewMode.Diorama:
                containerA.Visible = true;
                containerA.Position = Vector2.Zero;
                containerA.Size = vpSize;
                vpA.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

                containerB.Visible = false;
                vpB.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;

                splitDivider.Visible = false;
                badgeLeft.Visible = !quiet;
                badgeLeft.Position = new Vector2(16, 14);
                badgeLeftLabel.Text = "MODE A  —  PURE 3D STYLIZED DIORAMA  (Real 3D Arches, Oblique Walls, PBR Wet Normals & Shadow Maps)";
                badgeRight.Visible = false;
                break;

            case ViewMode.Parallax:
                containerA.Visible = false;
                vpA.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;

                containerB.Visible = true;
                containerB.Position = Vector2.Zero;
                containerB.Size = vpSize;
                vpB.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

                splitDivider.Visible = false;
                badgeLeft.Visible = false;
                badgeRight.Visible = !quiet;
                badgeRight.Position = new Vector2(16, 14);
                badgeRightLabel.Text = "MODE B  —  PURE 2.5D PAINTERLY RELIT PARALLAX  (Lineless Art + Paired Normal Maps + g3Sharp Organic Terrain)";
                break;

            case ViewMode.Split:
                containerA.Visible = true;
                containerA.Position = Vector2.Zero;
                containerA.Size = new Vector2(halfW, vpSize.Y);
                vpA.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

                containerB.Visible = true;
                containerB.Position = new Vector2(halfW, 0);
                containerB.Size = new Vector2(vpSize.X - halfW, vpSize.Y);
                vpB.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

                splitDivider.Visible = true;
                splitDivider.Position = new Vector2(halfW - 1.5f, 0);
                splitDivider.Size = new Vector2(3.0f, vpSize.Y);

                badgeLeft.Visible = !quiet;
                badgeLeft.Position = new Vector2(14, 14);
                badgeLeftLabel.Text = "A: PURE 3D STYLIZED DIORAMA  (Little Nightmares / Trine)";

                badgeRight.Visible = !quiet;
                badgeRight.Position = new Vector2(halfW + 14, 14);
                badgeRightLabel.Text = "B: PURE 2.5D PAINTERLY RELIT  (Ori / Replaced + g3Sharp)";
                break;
        }
    }

    private void ParseArgs()
    {
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--mode="))
            {
                string m = a[7..].ToLowerInvariant();
                viewMode = m switch
                {
                    "diorama" or "a" or "3d" => ViewMode.Diorama,
                    "parallax" or "b" or "25d" or "ori" => ViewMode.Parallax,
                    _ => ViewMode.Split
                };
            }
            else if (a.StartsWith("--pos=") && double.TryParse(a[6..], NumberStyles.Float, CultureInfo.InvariantCulture, out double pos))
                hunterS = Math.Clamp(pos, 3.0, 23.0);
            else if (a.StartsWith("--moon=") && float.TryParse(a[7..], NumberStyles.Float, CultureInfo.InvariantCulture, out float mDeg))
                moonSweepDeg = Math.Clamp(mDeg, -45.0f, 45.0f);
            else if (a.StartsWith("--shot="))
                shotPath = a[7..];
            else if (a.StartsWith("--at=") && int.TryParse(a[5..], out int at))
                shotAt = Math.Max(4, at);
            else if (a.StartsWith("--smoke="))
                smokePath = a[8..];
            else if (a == "--quiet")
                quiet = true;
        }
    }

    public override void _Input(InputEvent ev)
    {
        if (ev is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.Key1:
                    viewMode = ViewMode.Diorama;
                    ApplyViewModeLayout();
                    break;
                case Key.Key2:
                    viewMode = ViewMode.Parallax;
                    ApplyViewModeLayout();
                    break;
                case Key.Key3:
                    viewMode = ViewMode.Split;
                    ApplyViewModeLayout();
                    break;
                case Key.Tab:
                    viewMode = viewMode == ViewMode.Diorama ? ViewMode.Parallax : ViewMode.Diorama;
                    ApplyViewModeLayout();
                    break;
                case Key.F:
                    lanternBoost = !lanternBoost;
                    break;
                case Key.L:
                    moonSweepAuto = !moonSweepAuto;
                    break;
                case Key.Shift:
                    if (dashLeft <= 0.05)
                    {
                        dashLeft = 0.24;
                        hunterVelS = (facingRight ? 1.0 : -1.0) * DashSpeed;
                    }
                    break;
                case Key.Space:
                case Key.W:
                    if (hunterY <= 0.04)
                        hunterVelY = JumpVel;
                    break;
            }
        }
    }

    public override void _Process(double delta)
    {
        if (splitDivider == null) return;
        double dt = Math.Min(delta, 1.0 / 30.0);
        animTime += dt;
        frameSteps++;

        ApplyViewModeLayout();
        StepHunter(dt);
        UpdateBothWorlds(dt);

        if (!string.IsNullOrEmpty(shotPath) && !shotSaved && frameSteps >= shotAt)
            CaptureScreenshotAndQuit();
    }

    private void StepHunter(double dt)
    {
        double moveInput = 0.0;
        if (string.IsNullOrEmpty(shotPath))
        {
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) moveInput -= 1.0;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) moveInput += 1.0;
        }

        if (dashLeft > 0.0)
            dashLeft = Math.Max(0.0, dashLeft - dt);
        else
            hunterVelS = moveInput * MoveSpeed;

        if (Math.Abs(moveInput) > 0.1) facingRight = moveInput > 0.0;

        hunterS = Math.Clamp(hunterS + hunterVelS * dt, 3.2, 23.0);
        hunterVelY += Gravity * dt;
        hunterY += hunterVelY * dt;
        if (hunterY < 0.0)
        {
            hunterY = 0.0;
            hunterVelY = 0.0;
        }
    }

    private void UpdateBothWorlds(double dt)
    {
        if (moonSweepAuto)
            moonSweepDeg = MathF.Sin((float)animTime * 0.75f) * 32.0f;

        CurveFrame3d hf = curve.SampleAtArcLength(hunterS);
        Vector3 wPos = ToGodot(hf.LocalToWorld(hunterY, 0.0));
        Transform3D hXf = new(FrameBasis(hf), wPos);
        float bob = Math.Abs(hunterVelS) > 0.4 ? (float)Math.Sin(animTime * 11.5) * 0.055f : (float)Math.Sin(animTime * 2.2) * 0.022f;
        Vector3 bodyPos = new(0, bob, 0);
        Vector3 bodyScale = new(facingRight ? 1.0f : -1.0f, 1.0f, 1.0f);

        float flicker = 1.0f + 0.09f * (float)Math.Sin(animTime * 8.1) + 0.05f * (float)Math.Sin(animTime * 19.3);
        float boostMult = lanternBoost ? 1.75f : 1.0f;

        // Shared synchronized camera transform!
        double lerpT = 1.0 - Math.Exp(-dt * 7.0);
        camS += (hunterS - camS) * lerpT;
        camY += (hunterY + 2.45 - camY) * lerpT;
        float targetYaw = Mathf.Clamp((float)hunterVelS * 0.85f, -6.5f, 6.5f);
        currentYawDeg = Mathf.Lerp(currentYawDeg, targetYaw, (float)(1.0 - Math.Exp(-dt * 5.0)));

        // Slightly wider FOV in split-screen so each half still shows rich architecture on left & right!
        float fov = viewMode == ViewMode.Split ? 42.0f : 36.0f;
        float camDist = viewMode == ViewMode.Split ? 14.8f : 13.8f;

        CurveFrame3d cf = curve.SampleAtArcLength(camS);
        Vector3 camPos = ToGodot(cf.LocalToWorld(camY + 0.35, camDist));
        Vector3 lookTarget = ToGodot(cf.LocalToWorld(camY - 0.15, -1.6));
        Vector3 camUp = ToGodot(cf.Up);

        // Update Mode A (Pure 3D Diorama)
        rigA.HunterRoot.GlobalTransform = hXf;
        rigA.HunterBody.Position = bodyPos;
        rigA.HunterBody.Scale = bodyScale;
        rigA.HunterLantern.LightEnergy = 4.9f * flicker * boostMult;
        rigA.Camera.Fov = fov;
        rigA.Camera.GlobalPosition = camPos;
        rigA.Camera.LookAt(lookTarget, camUp);
        if (Math.Abs(currentYawDeg) > 0.01f)
            rigA.Camera.RotateObjectLocal(Vector3.Up, Mathf.DegToRad(currentYawDeg));
        rigA.MoonLight.LookAtFromPosition(new Vector3(-14.0f + moonSweepDeg * 0.45f, 21.0f, -18.0f), new Vector3(12.0f, 0.0f, 0.0f), Vector3.Up);
        StepAtmosphere(rigA.DustMotes, rigA.RainDrops);

        // Update Mode B (Pure 2.5D Painterly Relit Parallax)
        rigB.HunterRoot.GlobalTransform = hXf;
        rigB.HunterBody.Position = bodyPos;
        rigB.HunterBody.Scale = bodyScale;
        rigB.HunterLantern.LightEnergy = 4.9f * flicker * boostMult;
        rigB.Camera.Fov = fov;
        rigB.Camera.GlobalPosition = camPos;
        rigB.Camera.LookAt(lookTarget, camUp);
        if (Math.Abs(currentYawDeg) > 0.01f)
            rigB.Camera.RotateObjectLocal(Vector3.Up, Mathf.DegToRad(currentYawDeg));
        rigB.MoonLight.LookAtFromPosition(new Vector3(-14.0f + moonSweepDeg * 0.45f, 27.0f, 9.0f), new Vector3(12.0f, 0.0f, -2.0f), Vector3.Up);
        StepAtmosphere(rigB.DustMotes, rigB.RainDrops);

        foreach (var gf in rigB.G3Ferns)
        {
            gf.Cage.BuildDeformedMesh(
                gf.Buf,
                time: animTime,
                windStrength: 0.13,
                hunterLocalX: hunterS - gf.LocalS,
                hunterLocalY: hunterY + 0.95 - gf.BaseY,
                hunterVelX: hunterVelS,
                z: 0.0);
            gf.Mesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(gf.Buf);
        }
    }

    private void StepAtmosphere(
        System.Collections.Generic.List<(MeshInstance3D Mesh, Vector3 BasePos, double Phase)> motes,
        System.Collections.Generic.List<(MeshInstance3D Mesh, double S, double BaseY, double ZOff, double Phase)> rain)
    {
        for (int i = 0; i < motes.Count; i++)
        {
            var m = motes[i];
            m.Mesh.Position = m.BasePos + new Vector3(
                (float)Math.Sin(animTime * 0.7 + m.Phase) * 0.25f,
                (float)Math.Cos(animTime * 0.55 + m.Phase * 1.3) * 0.18f,
                0.0f);
        }
        for (int i = 0; i < rain.Count; i++)
        {
            var r = rain[i];
            double y = (r.BaseY - (animTime * 8.8 + r.Phase) % 8.5 + 8.5) % 8.5;
            CurveFrame3d f = curve.SampleAtArcLength(r.S);
            Basis b = FrameBasis(f) * Basis.FromEuler(new Vector3(0, 0, Mathf.DegToRad(-12.0f)));
            r.Mesh.GlobalTransform = new Transform3D(b, ToGodot(f.LocalToWorld(y, r.ZOff)));
        }
    }

    private void RunSmokeAndQuit()
    {
        var sb = new StringBuilder();
        sb.AppendLine(FormattableString.Invariant($"curve_len={curve.TotalLength:F2}"));
        foreach (ViewMode m in new[] { ViewMode.Diorama, ViewMode.Parallax, ViewMode.Split })
        {
            viewMode = m;
            ApplyViewModeLayout();
            for (int i = 0; i < 6; i++)
            {
                StepHunter(1.0 / 60.0);
                UpdateBothWorlds(1.0 / 60.0);
            }
            sb.AppendLine($"mode_{m}=ok");
        }
        sb.AppendLine($"modeB_g3_ferns={rigB.G3Ferns.Count}");
        sb.AppendLine("smoke=PASS");

        string? dir = Path.GetDirectoryName(smokePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(smokePath!, sb.ToString());
        GetTree().Quit(0);
    }

    private void CaptureScreenshotAndQuit()
    {
        shotSaved = true;
        Image img = GetViewport().GetTexture().GetImage();
        string? dir = Path.GetDirectoryName(shotPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        img.SavePng(shotPath!);
        if (!quitQueued)
        {
            quitQueued = true;
            GetTree().Quit(0);
        }
    }

    private static Vector3 ToGodot(Vector3d v) => new((float)v.x, (float)v.y, (float)v.z);
    private static Basis FrameBasis(CurveFrame3d f) => new(ToGodot(f.Tangent), ToGodot(f.Up), ToGodot(f.Side));
}
