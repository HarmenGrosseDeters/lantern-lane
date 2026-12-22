using System;
using System.IO;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Renders the nocturnal forest-sunken villa exterior where the ghost hunters begin their hunt.
/// The painting gets a glowing window with a ghost behind it, mist, fireflies, snow and the lantern's light.
/// </summary>
public sealed class VillaExteriorRenderer
{
    public const float BaseW = 1920f;
    public const float BaseH = 1080f;
    public const float GroundScreenY = BaseH * 0.905f;
    public const float PxPerUnit = BaseW / (float)VillaExteriorState.WorldWidth;

    private Texture2D? backdropTex;
    private ManorArtLibrary? art;

    public bool BackdropLoaded => backdropTex != null;
    public string BackdropSource { get; private set; } = "";

    public void LoadAssets(ManorArtLibrary library)
    {
        art = library;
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

    public void Draw(CanvasItem canvas, VillaExteriorState ext, double interpAlpha, bool showHints)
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

        // 8. The same painted children as inside
        DrawChild(canvas, p2x, p2y, ext.Player2.Facing, ext.Player2.Vx, p2x, t, isLighter: false);
        DrawChild(canvas, p1x, p1y, ext.Player1.Facing, ext.Player1.Vx, p1x, t, isLighter: true);

        DrawSnow(canvas, t);
        if (showHints) DrawFrontDoorPrompt(canvas, ext, t);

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
        Vector2 lanternOrigin = ToScreen(p1x, p1y) + new Vector2(ext.Player1.Facing * 40f, -66f);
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

    private static void DrawSoftLightCone(CanvasItem canvas, Vector2 origin, float worldAngleRad, float rangePx, float halfAng, Color nearCol) =>
        ManorUi.DrawCone(canvas, origin, worldAngleRad, rangePx, halfAng, nearCol);

    private static void DrawSoftRadialGlow(CanvasItem canvas, Vector2 center, float radius, Color centerCol) =>
        DrawSoftRadialEllipse(canvas, center, radius, radius, centerCol);

    private static void DrawSoftRadialEllipse(CanvasItem canvas, Vector2 center, float rx, float ry, Color centerCol) =>
        ManorUi.DrawGlow(canvas, center, rx * 1.15f, ry * 1.15f, centerCol);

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

    private void DrawChild(CanvasItem canvas, double wx, double wy, int facing, double vx, double walked, double t, bool isLighter)
    {
        const float h = 128f;
        bool moving = Math.Abs(vx) > 0.35;
        double stride = walked * 2.2 + (isLighter ? 0 : 1.3);
        string pose = !moving ? "idle" : Math.Sin(stride) > 0 ? "run" : "action";
        var tex = art?.Get((isLighter ? "hero_lighter_" : "hero_tinkerer_") + pose);
        if (tex == null) return;
        var foot = ToScreen(wx, wy) + new Vector2(0, 6f);
        ManorUi.DrawGlow(canvas, new Vector2(foot.X, GroundScreenY + 6f), 54f, 13f, new Color(0.01f, 0.01f, 0.03f, 0.95f));
        float bob = moving ? (float)Math.Abs(Math.Cos(stride)) * 6f : 0f;
        float breathe = moving ? 1f : 1f + 0.012f * (float)Math.Sin(t * 2.4 + (isLighter ? 0 : 1.3));
        ManorUi.DrawStanding(canvas, tex, foot + new Vector2(0, -bob), h, isLighter ? 0.53f : 0.46f, facing < 0, isLighter ? Colors.White : new Color(0.84f, 0.87f, 0.98f), 0f, breathe);
    }

    private static void DrawSnow(CanvasItem canvas, double t)
    {
        for (int i = 0; i < 90; i++)
        {
            double fall = (t * (0.05 + (i % 5) * 0.012) + ManorRoomView.Scatter(i)) % 1.0;
            double x = ((ManorRoomView.Scatter(i + 57) + 0.02 * Math.Sin(t * 0.6 + i) + t * 0.006) % 1.0) * (BaseW + 40) - 20;
            canvas.DrawCircle(new Vector2((float)x, (float)(fall * (BaseH + 20)) - 10f), 1.8f + (i % 3) * 1.2f, new Color(0.94f, 0.97f, 1f, 0.45f + (i % 3) * 0.16f));
        }
    }

    private static void DrawFrontDoorPrompt(CanvasItem canvas, VillaExteriorState ext, double t)
    {
        var door = new Vector2(BaseW * 0.599f, BaseH * 0.72f);
        ManorUi.DrawGlow(canvas, door, 90f, 150f, new Color(1f, 0.76f, 0.36f, (ext.NearDoor ? 0.34f : 0.16f) + 0.08f * (float)Math.Sin(t * 3.0)));
        if (ext.EnteringDoor) return;
        var tip = door + new Vector2(0, -128f + (float)Math.Sin(t * 3.2) * 6f);
        if (!ext.NearDoor) { ManorUi.Arrow(canvas, tip, Vector2.Down, 17f, new Color(1f, 0.86f, 0.48f, 0.9f)); return; }
        const string msg = "[E] Hineingehen";
        float w = ManorUi.RichWidth(msg, 24) + 36f;
        ManorUi.Panel(canvas, new Rect2(tip.X - w * 0.5f, tip.Y - 25f, w, 50f), new Color(0.05f, 0.055f, 0.10f, 0.92f), ManorUi.Gold, 14, 2);
        ManorUi.Rich(canvas, tip, msg, 24, ManorUi.Cream, centered: true);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double LerpAngle(double a, double b, double t)
    {
        double diff = Math.Atan2(Math.Sin(b - a), Math.Cos(b - a));
        return a + diff * t;
    }
}
