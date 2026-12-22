using System;
using System.IO;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Renders the nocturnal forest-sunken villa exterior where the ghost hunters begin their hunt.
/// Combines the stylized storybook gouache/ink backdrop with soft vertex-gradient lighting,
/// animated window apparitions, flickering brass sconce glow, drifting forest mist, golden fireflies,
/// interactive volumetric lantern cone, and hand-inked ghost hunter characters on the mossy brick path.
/// </summary>
public sealed class VillaExteriorRenderer
{
    public const float BaseW = 1920f;
    public const float BaseH = 1080f;
    public const float GroundScreenY = BaseH * 0.905f;
    public const float PxPerUnit = BaseW / (float)VillaExteriorState.WorldWidth;

    private Texture2D? backdropTex;

    public bool BackdropLoaded => backdropTex != null;
    public string BackdropSource { get; private set; } = "";

    public void LoadAssets()
    {
        backdropTex = null;
        BackdropSource = "";

        string[] candidates =
        [
            Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", "Art", "villa_exterior_night.jpg"),
            Path.Combine(AppContext.BaseDirectory, "Art", "villa_exterior_night.jpg"),
            ProjectSettings.GlobalizePath("res://Art/villa_exterior_night.jpg"),
        ];

        foreach (string path in candidates)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
            var img = new Image();
            if (img.Load(path) == Error.Ok)
            {
                backdropTex = ImageTexture.CreateFromImage(img);
                BackdropSource = path;
                return;
            }
        }

        if (ResourceLoader.Exists("res://Art/villa_exterior_night.jpg"))
        {
            var res = GD.Load<Texture2D>("res://Art/villa_exterior_night.jpg");
            if (res != null)
            {
                backdropTex = res;
                BackdropSource = "res://Art/villa_exterior_night.jpg";
            }
        }
    }

    public static Vector2 ToScreen(double wx, double wy) =>
        new((float)wx * PxPerUnit, GroundScreenY - (float)wy * PxPerUnit);

    public static Vector2 ToWorld(Vector2 screen) =>
        new(screen.X / PxPerUnit, (GroundScreenY - screen.Y) / PxPerUnit);

    public void Draw(CanvasItem canvas, VillaExteriorState ext, double interpAlpha, bool showDebug, double fpsDisplay)
    {
        double t = ext.Time;
        double a = interpAlpha;
        double p1x = Lerp(ext.PrevP1X, ext.Player1.X, a);
        double p1y = Lerp(ext.PrevP1Y, ext.Player1.Y, a);
        double p1a = LerpAngle(ext.PrevP1Aim, ext.Player1.AimAngleRad, a);
        double p2x = Lerp(ext.PrevP2X, ext.Player2.X, a);
        double p2y = Lerp(ext.PrevP2Y, ext.Player2.Y, a);

        // 1. Stylized nocturnal forest villa backdrop
        if (backdropTex != null)
        {
            canvas.DrawTextureRect(backdropTex, new Rect2(0, 0, BaseW, BaseH), false);
        }
        else
        {
            canvas.DrawRect(new Rect2(0, 0, BaseW, BaseH), new Color(0.05f, 0.07f, 0.11f), true);
            canvas.DrawRect(new Rect2(0, GroundScreenY - 8f, BaseW, BaseH - GroundScreenY + 8f), new Color(0.14f, 0.12f, 0.11f), true);
        }

        // 2. Silky radial moonlight halo around the crescent moon (u=0.614, v=0.132)
        var moonPos = new Vector2(BaseW * 0.614f, BaseH * 0.132f);
        float moonPulse = 0.94f + 0.06f * (float)Math.Sin(t * 0.7);
        DrawSoftRadialGlow(canvas, moonPos, 155f * moonPulse, new Color(0.74f, 0.88f, 1.0f, 0.18f));

        // 3. Eerie animated ghostly shimmer & wisp behind the giant arched mullioned window
        DrawWindowGhostGlow(canvas, ext, t);

        // 4. Warm flickering brass door lantern sconce halo + subtle attic window glint
        DrawSconceAndWindowFlicker(canvas, t, ext.NearDoor || ext.EnteringDoor);

        // 5. Soft drifting midnight forest mist ribbons across the clearing
        DrawForestMist(canvas, t);

        // 6. Seamless feathered nocturnal edge vignette & volumetric interactive lantern cone
        DrawNightVignetteAndLantern(canvas, ext, p1x, p1y, p1a, t);

        // 7. Golden fireflies drifting around the gnarled oak trunks & ivy hedges
        DrawFireflies(canvas, t);

        // 8. Stylized hand-inked ghost hunter children on the mossy brick path
        DrawStorybookChild(canvas, p2x, p2y, ext.Player2.Facing, ext.Player2.Vx, t, isLighter: false, aimRad: 0, beamFocused: false, instRaised: ext.Player2.InstrumentHeld, isHumanP2: ext.Player2Active);
        DrawStorybookChild(canvas, p1x, p1y, ext.Player1.Facing, ext.Player1.Vx, t, isLighter: true, aimRad: p1a, beamFocused: ext.Player1.BeamHeld, instRaised: ext.Player1.InstrumentHeld, isHumanP2: false);

        // 9. Instrument readings if Right Mouse is held outside
        if (ext.Player1.InstrumentHeld && !ext.EnteringDoor)
            DrawExteriorInstrumentReadout(canvas, ext, p1x, p1y, p2x, p2y);

        // 10. Arched front door warm threshold highlight + [E / W] Enter Villa badge
        DrawFrontDoorPrompt(canvas, ext, t);

        // 11. Subtle nocturnal top hint bar
        DrawTopHintBar(canvas, ext, showDebug, fpsDisplay);

        // 12. Smooth fade-to-black door entry transition
        if (ext.EnteringDoor || ext.TransitionAlpha > 0.001)
        {
            float alpha = (float)Math.Clamp(ext.TransitionAlpha, 0.0, 1.0);
            canvas.DrawRect(new Rect2(0, 0, BaseW, BaseH), new Color(0.02f, 0.025f, 0.04f, alpha), true);
        }
    }

    private static void DrawWindowGhostGlow(CanvasItem canvas, VillaExteriorState ext, double t)
    {
        float winL = BaseW * 0.391f;
        float winR = BaseW * 0.512f;
        float winT = BaseH * 0.556f;
        float winB = BaseH * 0.782f;
        float winCx = (winL + winR) * 0.5f;
        float winCy = (winT + winB) * 0.5f;

        float breath = 0.58f + 0.42f * (float)Math.Sin(t * 1.45);
        float wispA = (float)Math.Clamp(ext.WindowWispAlpha, 0.0, 1.0);

        // Soft cold interior cyan glow fading smoothly inside the arch
        DrawSoftRadialGlow(canvas, new Vector2(winCx, winCy + 10f), 118f, new Color(0.40f, 0.88f, 0.96f, 0.17f * breath));

        // Subtle drifting apparition silhouette inside the glass panes
        float wx = Math.Clamp(winCx + (float)ext.WindowWispOffsetX * 42f, winL + 26f, winR - 26f);
        float wy = Math.Clamp(winCy + 14f - (float)ext.WindowWispOffsetY * 38f, winT + 42f, winB - 36f);
        if (wispA > 0.06f)
        {
            DrawSoftRadialGlow(canvas, new Vector2(wx, wy), 46f, new Color(0.62f, 0.95f, 1.0f, 0.28f * wispA));
            DrawSoftRadialGlow(canvas, new Vector2(wx, wy - 7f), 22f, new Color(0.84f, 0.98f, 1.0f, 0.34f * wispA));
            if (ext.WindowWispSpookTimer <= 0.0)
            {
                canvas.DrawCircle(new Vector2(wx - 5.5f, wy - 9f), 2.1f, new Color(0.96f, 1.0f, 1.0f, 0.60f * wispA));
                canvas.DrawCircle(new Vector2(wx + 5.5f, wy - 9f), 2.1f, new Color(0.96f, 1.0f, 1.0f, 0.60f * wispA));
            }
        }

        // Re-stroke dark wooden window mullions over the wisp so it sits behind the glass
        var mullion = new Color(0.08f, 0.10f, 0.12f, 0.68f);
        canvas.DrawLine(new Vector2(winCx, winT), new Vector2(winCx, winB), mullion, 4.5f);
        canvas.DrawLine(new Vector2(winL + (winR - winL) * 0.25f, winT + 14f), new Vector2(winL + (winR - winL) * 0.25f, winB), mullion, 2.5f);
        canvas.DrawLine(new Vector2(winL + (winR - winL) * 0.75f, winT + 14f), new Vector2(winL + (winR - winL) * 0.75f, winB), mullion, 2.5f);
        for (int row = 1; row <= 3; row++)
        {
            float ry = winT + (winB - winT) * (row / 4.0f);
            canvas.DrawLine(new Vector2(winL + 4f, ry), new Vector2(winR - 4f, ry), mullion, 3.0f);
        }
    }

    private static void DrawSconceAndWindowFlicker(CanvasItem canvas, double t, bool nearDoor)
    {
        float flicker = 0.90f + 0.06f * (float)Math.Sin(t * 7.3) + 0.04f * (float)Math.Sin(t * 17.9);
        var sconce = new Vector2(BaseW * 0.555f, BaseH * 0.680f);
        float boost = nearDoor ? 1.22f : 1.0f;

        DrawSoftRadialGlow(canvas, sconce, 128f * flicker * boost, new Color(1.0f, 0.74f, 0.30f, 0.22f * boost));
        DrawSoftRadialGlow(canvas, sconce, 44f * flicker, new Color(1.0f, 0.94f, 0.70f, 0.38f));

        // Subtle eerie cold glint in one attic gable window every ~9.5 seconds
        double phase = t % 9.5;
        if (phase < 1.5)
        {
            float a = (float)Math.Sin(phase / 1.5 * Math.PI) * 0.34f;
            DrawSoftRadialGlow(canvas, new Vector2(BaseW * 0.411f, BaseH * 0.322f), 36f, new Color(0.54f, 0.90f, 1.0f, a));
        }
    }

    private static void DrawForestMist(CanvasItem canvas, double t)
    {
        for (int i = 0; i < 6; i++)
        {
            float speed = 13f + (i % 3) * 6f;
            float x = (((float)t * speed + i * 360f) % (BaseW + 560f)) - 280f;
            float y = BaseH * (0.815f + (i % 3) * 0.035f) + (float)Math.Sin(t * 0.55 + i) * 7f;
            float rx = 250f + (i % 3) * 85f;
            float ry = 38f + (i % 2) * 16f;
            float alpha = 0.095f + 0.035f * (float)Math.Sin(t * 0.7 + i * 1.4);
            DrawSoftRadialEllipse(canvas, new Vector2(x, y), rx, ry, new Color(0.70f, 0.82f, 0.90f, alpha));
        }
    }

    private static void DrawNightVignetteAndLantern(CanvasItem canvas, VillaExteriorState ext, double p1x, double p1y, double p1a, double t)
    {
        // Seamless feathered midnight vignette along left, right, and bottom edges
        var dark = new Color(0.015f, 0.022f, 0.045f, 0.42f);
        var clear = new Color(0.015f, 0.022f, 0.045f, 0.0f);
        DrawGradientQuad(canvas, new Vector2(0, 0), new Vector2(190f, 0), new Vector2(190f, BaseH), new Vector2(0, BaseH), dark, clear, clear, dark);
        DrawGradientQuad(canvas, new Vector2(BaseW - 190f, 0), new Vector2(BaseW, 0), new Vector2(BaseW, BaseH), new Vector2(BaseW - 190f, BaseH), clear, dark, dark, clear);
        DrawGradientQuad(canvas, new Vector2(0, BaseH - 76f), new Vector2(BaseW, BaseH - 76f), new Vector2(BaseW, BaseH), new Vector2(0, BaseH), clear, clear, dark, dark);

        // Lighter's handheld brass lantern origin in screen space
        Vector2 lanternOrigin = ToScreen(p1x + Math.Cos(p1a) * 0.42, p1y + 1.08 + Math.Sin(p1a) * 0.20);
        float flicker = 0.95f + 0.05f * (float)Math.Sin(t * 11.2);

        // Silky radial warm lantern glow (zero hard concentric rings!)
        DrawSoftRadialGlow(canvas, lanternOrigin, 260f * flicker, new Color(1.0f, 0.78f, 0.36f, 0.24f));
        DrawSoftRadialGlow(canvas, lanternOrigin, 105f * flicker, new Color(1.0f, 0.90f, 0.56f, 0.28f));

        // Volumetric feathered directional lantern cone (fades smoothly to 0 at far edge!)
        float rangePx = (ext.Player1.BeamHeld ? 13.5f : 6.2f) * PxPerUnit;
        float halfAng = ext.Player1.BeamHeld ? 0.22f : 0.36f;
        float coreAlpha = ext.Player1.BeamHeld ? 0.34f : 0.14f;
        float innerAlpha = ext.Player1.BeamHeld ? 0.26f : 0.10f;

        DrawSoftLightCone(canvas, lanternOrigin, (float)p1a, rangePx, halfAng, new Color(1.0f, 0.88f, 0.54f, coreAlpha));
        DrawSoftLightCone(canvas, lanternOrigin, (float)p1a, rangePx * 0.78f, halfAng * 0.52f, new Color(1.0f, 0.96f, 0.78f, innerAlpha));
    }

    private static void DrawSoftLightCone(CanvasItem canvas, Vector2 origin, float worldAngleRad, float rangePx, float halfAng, Color nearCol)
    {
        const int segs = 16;
        var pts = new Vector2[segs + 2];
        var cols = new Color[segs + 2];
        pts[0] = origin;
        cols[0] = nearCol;
        var farCol = new Color(nearCol.R, nearCol.G, nearCol.B, 0f);
        for (int i = 0; i <= segs; i++)
        {
            float ang = worldAngleRad - halfAng + 2f * halfAng * (i / (float)segs);
            pts[i + 1] = origin + new Vector2((float)Math.Cos(ang) * rangePx, -(float)Math.Sin(ang) * rangePx);
            cols[i + 1] = farCol;
        }
        canvas.DrawPolygon(pts, cols);
    }

    private static void DrawSoftRadialGlow(CanvasItem canvas, Vector2 center, float radius, Color centerCol) =>
        DrawSoftRadialEllipse(canvas, center, radius, radius, centerCol);

    private static void DrawSoftRadialEllipse(CanvasItem canvas, Vector2 center, float rx, float ry, Color centerCol)
    {
        const int segs = 20;
        var edgeCol = new Color(centerCol.R, centerCol.G, centerCol.B, 0f);
        var cols = new[] { centerCol, edgeCol, edgeCol };
        var tri = new Vector2[3];
        tri[0] = center;

        float prevX = center.X + rx;
        float prevY = center.Y;
        for (int i = 1; i <= segs; i++)
        {
            float ang = (float)(i * Math.PI * 2.0 / segs);
            float curX = center.X + (float)Math.Cos(ang) * rx;
            float curY = center.Y + (float)Math.Sin(ang) * ry;
            tri[1] = new Vector2(prevX, prevY);
            tri[2] = new Vector2(curX, curY);
            canvas.DrawPolygon(tri, cols);
            prevX = curX;
            prevY = curY;
        }
    }

    private static void DrawGradientQuad(CanvasItem canvas, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color c0, Color c1, Color c2, Color c3) =>
        canvas.DrawPolygon([p0, p1, p2, p3], [c0, c1, c2, c3]);

    private static void DrawFireflies(CanvasItem canvas, double t)
    {
        for (int i = 0; i < 18; i++)
        {
            float baseX = (i < 9 ? (0.04f + i * 0.036f) : (0.67f + (i - 9) * 0.036f)) * BaseW;
            float baseY = BaseH * (0.44f + ((i * 37) % 45) * 0.01f);
            float fx = baseX + (float)Math.Sin(t * (0.65 + (i % 4) * 0.18) + i * 2.1) * 26f;
            float fy = baseY + (float)Math.Cos(t * (0.82 + (i % 3) * 0.21) + i * 1.7) * 18f;
            float glow = 0.22f + 0.78f * (float)Math.Pow(0.5 + 0.5 * Math.Sin(t * (1.8 + (i % 5) * 0.35) + i * 3.1), 2.0);
            DrawSoftRadialGlow(canvas, new Vector2(fx, fy), 15f, new Color(1.0f, 0.88f, 0.38f, 0.34f * glow));
            canvas.DrawCircle(new Vector2(fx, fy), 2.5f, new Color(1.0f, 0.97f, 0.76f, 0.90f * glow));
        }
    }

    private static void DrawStorybookChild(
        CanvasItem canvas,
        double wx,
        double wy,
        int facing,
        double vx,
        double t,
        bool isLighter,
        double aimRad,
        bool beamFocused,
        bool instRaised,
        bool isHumanP2)
    {
        Vector2 foot = ToScreen(wx, wy);
        float dir = facing >= 0 ? 1f : -1f;
        bool moving = Math.Abs(vx) > 0.35;
        float stride = moving ? (float)Math.Sin(t * 11.5 + (isLighter ? 0.0 : 1.7)) : 0f;
        float bob = moving ? Math.Abs(stride) * 4.5f : (float)Math.Sin(t * 2.3 + (isLighter ? 0.0 : 1.2)) * 1.4f;

        // Soft feathered ground contact shadow on the mossy brick path
        DrawSoftRadialEllipse(canvas, new Vector2(foot.X, GroundScreenY + 4f), 32f, 10f, new Color(0.02f, 0.03f, 0.05f, 0.72f));

        var ink = new Color(0.07f, 0.08f, 0.10f, 0.96f);
        var bootCol = new Color(0.20f, 0.15f, 0.12f);

        // Boots & animated legs
        Vector2 hip = new(foot.X, foot.Y - 34f - bob);
        Vector2 lFoot = new(foot.X - 7f + stride * 12f, foot.Y - 2f);
        Vector2 rFoot = new(foot.X + 7f - stride * 12f, foot.Y - 2f);
        canvas.DrawLine(hip + new Vector2(-4f, 0), lFoot, ink, 7.5f);
        canvas.DrawLine(hip + new Vector2(4f, 0), rFoot, ink, 7.5f);
        canvas.DrawCircle(lFoot + new Vector2(dir * 2.5f, -1f), 5.5f, bootCol);
        canvas.DrawCircle(rFoot + new Vector2(dir * 2.5f, -1f), 5.5f, bootCol);

        // Cloak / Coat body (hand-inked storybook silhouette)
        var coatCol = isLighter ? new Color(0.76f, 0.54f, 0.24f) : new Color(0.32f, 0.42f, 0.52f);
        var scarfCol = isLighter ? new Color(0.78f, 0.26f, 0.22f) : new Color(0.68f, 0.56f, 0.30f);
        Vector2 shoulder = new(foot.X, foot.Y - 70f - bob);

        Vector2[] cloak =
        [
            shoulder + new Vector2(-11f, -2f),
            shoulder + new Vector2(11f, -2f),
            new Vector2(foot.X + 18f - dir * 2f, foot.Y - 26f - bob),
            new Vector2(foot.X - 18f - dir * 2f, foot.Y - 26f - bob),
        ];
        canvas.DrawColoredPolygon(cloak, coatCol);
        canvas.DrawPolyline([cloak[0], cloak[1], cloak[2], cloak[3], cloak[0]], ink, 2.8f);

        // Backpack / satchel for Tinkerer
        if (!isLighter)
        {
            var packRect = new Rect2(shoulder.X - dir * 18f - 6f, shoulder.Y + 4f, 14f, 24f);
            canvas.DrawRect(packRect, new Color(0.42f, 0.28f, 0.18f), true);
            canvas.DrawRect(packRect, ink, false, 2.2f);
        }

        // Scarf tail fluttering gently behind
        float scarfWave = (float)Math.Sin(t * 7.5) * (moving ? 5f : 1.5f);
        Vector2[] scarf =
        [
            shoulder + new Vector2(-dir * 4f, -2f),
            shoulder + new Vector2(-dir * 24f, 5f + scarfWave),
            shoulder + new Vector2(-dir * 20f, 13f + scarfWave),
            shoulder + new Vector2(-dir * 2f, 5f),
        ];
        canvas.DrawColoredPolygon(scarf, scarfCol);
        canvas.DrawPolyline([scarf[0], scarf[1], scarf[2], scarf[3], scarf[0]], ink, 2.0f);

        // Head + warm face + hood/cap
        Vector2 head = new(foot.X + dir * 1.5f, foot.Y - 84f - bob);
        canvas.DrawCircle(head, 14.5f, new Color(0.92f, 0.80f, 0.68f));
        canvas.DrawArc(head, 14.5f, 0, (float)(Math.PI * 2.0), 18, ink, 2.5f);

        if (isLighter)
        {
            Vector2[] hood =
            [
                head + new Vector2(-dir * 16f, 6f),
                head + new Vector2(-dir * 13f, -15f),
                head + new Vector2(dir * 11f, -14f),
                head + new Vector2(dir * 4f, -5f),
                head + new Vector2(-dir * 8f, 6f),
            ];
            canvas.DrawColoredPolygon(hood, new Color(0.64f, 0.44f, 0.20f));
            canvas.DrawPolyline([hood[0], hood[1], hood[2], hood[3], hood[4], hood[0]], ink, 2.4f);
        }
        else
        {
            Vector2[] cap =
            [
                head + new Vector2(-dir * 14f, -3f),
                head + new Vector2(-dir * 10f, -16f),
                head + new Vector2(dir * 12f, -14f),
                head + new Vector2(dir * 19f, -5f),
            ];
            canvas.DrawColoredPolygon(cap, new Color(0.24f, 0.30f, 0.38f));
            canvas.DrawPolyline([cap[0], cap[1], cap[2], cap[3], cap[0]], ink, 2.4f);
        }

        // Eye dot
        canvas.DrawCircle(head + new Vector2(dir * 6.5f, -1f), 2.3f, ink);

        // Handheld brass lantern (Lighter) or brass Ear Trumpet (Tinkerer)
        if (isLighter)
        {
            Vector2 hand = shoulder + new Vector2((float)Math.Cos(aimRad) * 24f, -(float)Math.Sin(aimRad) * 14f + 8f);
            canvas.DrawLine(shoulder + new Vector2(dir * 6f, 6f), hand, ink, 4.5f);
            var lBox = new Rect2(hand.X - 6f, hand.Y + 1f, 12f, 16f);
            canvas.DrawRect(lBox, beamFocused ? new Color(1.0f, 0.96f, 0.72f) : new Color(1.0f, 0.82f, 0.36f), true);
            canvas.DrawRect(lBox, ink, false, 2.2f);
            DrawSoftRadialGlow(canvas, hand + new Vector2(0, 9f), beamFocused ? 28f : 20f, new Color(1.0f, 0.90f, 0.50f, 0.45f));
        }
        else
        {
            Vector2 hand = shoulder + new Vector2(dir * 17f, 8f);
            canvas.DrawLine(shoulder + new Vector2(dir * 5f, 6f), hand, ink, 4.0f);
            float tilt = instRaised ? -14f : 4f;
            Vector2[] horn =
            [
                hand,
                hand + new Vector2(dir * 16f, tilt - 6f),
                hand + new Vector2(dir * 16f, tilt + 6f),
            ];
            canvas.DrawColoredPolygon(horn, new Color(0.84f, 0.70f, 0.32f));
            canvas.DrawPolyline([horn[0], horn[1], horn[2], horn[0]], ink, 1.8f);

            if (isHumanP2)
                canvas.DrawString(ThemeDB.FallbackFont, head + new Vector2(-10f, -24f), "P2", HorizontalAlignment.Left, -1, 15, new Color(0.82f, 0.90f, 0.98f));
        }
    }

    private static void DrawExteriorInstrumentReadout(CanvasItem canvas, VillaExteriorState ext, double p1x, double p1y, double p2x, double p2y)
    {
        int thermo = Math.Abs(p1x - VillaExteriorState.WindowCenterX) < 5.5 ? 2 : 1;
        Vector2 p1Top = ToScreen(p1x, p1y + 1.9);
        var pill = new Rect2(p1Top.X - 42f, p1Top.Y - 28f, 84f, 26f);
        canvas.DrawRect(pill, new Color(0.08f, 0.11f, 0.16f, 0.86f), true);
        canvas.DrawRect(pill, new Color(0.56f, 0.82f, 0.96f, 0.85f), false, 1.8f);
        canvas.DrawString(ThemeDB.FallbackFont, pill.Position + new Vector2(10f, 19f), thermo == 2 ? "CHILL" : "COOL",
            HorizontalAlignment.Left, -1, 15, new Color(0.74f, 0.92f, 1.0f));

        if (ext.Player2.StillTimer >= 1.0)
        {
            Vector2 p2Top = ToScreen(p2x, p2y + 1.9);
            string dir = VillaExteriorState.WindowCenterX >= p2x ? "→" : "←";
            var b = new Rect2(p2Top.X - 54f, p2Top.Y - 28f, 108f, 26f);
            canvas.DrawRect(b, new Color(0.08f, 0.11f, 0.16f, 0.86f), true);
            canvas.DrawRect(b, new Color(0.92f, 0.82f, 0.50f, 0.85f), false, 1.8f);
            canvas.DrawString(ThemeDB.FallbackFont, b.Position + new Vector2(10f, 19f), $"Inside {dir}",
                HorizontalAlignment.Left, -1, 15, new Color(0.98f, 0.90f, 0.62f));
        }
    }

    private static void DrawFrontDoorPrompt(CanvasItem canvas, VillaExteriorState ext, double t)
    {
        float pulse = 0.72f + 0.28f * (float)Math.Sin(t * 4.2);
        float dl = BaseW * 0.579f;
        float dr = BaseW * 0.619f;
        float dt = BaseH * 0.665f;
        float db = BaseH * 0.793f;
        float dcx = (dl + dr) * 0.5f;
        float archR = (dr - dl) * 0.5f;
        float archY = dt + archR * 0.55f;

        if (ext.NearDoor || ext.EnteringDoor)
        {
            // Arched doorway contour matching the brick arch around the carved wooden front door
            const int arcSegs = 10;
            var archPts = new Vector2[arcSegs + 3];
            archPts[0] = new Vector2(dl, db);
            for (int i = 0; i <= arcSegs; i++)
            {
                float ang = (float)(Math.PI + i * Math.PI / arcSegs);
                archPts[i + 1] = new Vector2(dcx + (float)Math.Cos(ang) * archR, archY + (float)Math.Sin(ang) * (archR * 0.55f));
            }
            archPts[arcSegs + 2] = new Vector2(dr, db);

            canvas.DrawColoredPolygon(archPts, new Color(1.0f, 0.86f, 0.46f, ext.EnteringDoor ? 0.28f : 0.14f * pulse));
            var outline = new Vector2[archPts.Length + 1];
            Array.Copy(archPts, outline, archPts.Length);
            outline[^1] = archPts[0];
            canvas.DrawPolyline(outline, new Color(1.0f, 0.90f, 0.56f, 0.88f * pulse), 2.5f);

            if (!ext.EnteringDoor)
            {
                float by = dt - 36f - (float)Math.Sin(t * 3.5) * 4f;
                var badge = new Rect2(dcx - 102f, by - 18f, 204f, 34f);
                canvas.DrawRect(badge, new Color(0.07f, 0.08f, 0.12f, 0.92f), true);
                canvas.DrawRect(badge, new Color(0.96f, 0.84f, 0.48f, 0.94f), false, 2.0f);
                canvas.DrawString(ThemeDB.FallbackFont, badge.Position + new Vector2(16f, 23f), "[E / W] Enter Villa",
                    HorizontalAlignment.Left, -1, 19, new Color(1.0f, 0.95f, 0.76f));
            }
        }
        else
        {
            float by = dt - 18f - (float)Math.Sin(t * 2.6) * 4f;
            canvas.DrawString(ThemeDB.FallbackFont, new Vector2(dcx - 7f, by), "▼",
                HorizontalAlignment.Left, -1, 16, new Color(1.0f, 0.88f, 0.52f, 0.62f * pulse));
        }
    }

    private void DrawTopHintBar(CanvasItem canvas, VillaExteriorState ext, bool showDebug, double fpsDisplay)
    {
        canvas.DrawRect(new Rect2(0, 0, BaseW, 54f), new Color(0.03f, 0.04f, 0.07f, 0.62f), true);
        string msg = ext.EnteringDoor
            ? "Stepping inside the forest villa..."
            : ext.NearDoor
                ? "Press E or W at the arched wooden door to enter the villa."
                : "Walk up the forest path (A/D) to the villa's front door — sweep your lantern with the mouse.";
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(28f, 35f), msg,
            HorizontalAlignment.Left, -1, 21, new Color(0.93f, 0.90f, 0.82f, 0.95f));

        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(BaseW - 260f, 34f), "Esc: Menu   F4: Ears Test",
            HorizontalAlignment.Left, -1, 16, new Color(0.70f, 0.76f, 0.84f, 0.82f));

        if (showDebug)
        {
            canvas.DrawString(ThemeDB.FallbackFont, new Vector2(28f, 76f),
                $"EXTERIOR  fps={fpsDisplay:F0}  p1=({ext.Player1.X:F2},{ext.Player1.Y:F2})  art={(BackdropLoaded ? "OK" : "FALLBACK")}",
                HorizontalAlignment.Left, -1, 16, new Color(0.74f, 0.92f, 0.78f));
        }
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double LerpAngle(double a, double b, double t)
    {
        double diff = Math.Atan2(Math.Sin(b - a), Math.Cos(b - a));
        return a + diff * t;
    }
}
