using System;
using System.Linq;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Renders any single room of the Illustrated Haunted Villa inside an arbitrary viewport Rect2
/// (supporting both full 1920x1080 single-screen and 960x1080 side-by-side 2P split-screen).
/// Layers: painted storybook backdrop -> living room animations (fire, snow, clock, tree) ->
/// warm lamp pools & volumetric lantern beam -> subtle nocturnal atmosphere -> doors/stairs/secrets ->
/// trap coverage arrows & armed trap sprites -> animated storybook heroes & ghost with Rope of Light ->
/// foreground parallax pillars -> German diegetic prompts & speech bubbles.
/// </summary>
public sealed class ManorRoomRenderer
{
    public const float BaseW = 1920f;
    public const float BaseH = 1080f;
    public const float TopBarH = 68f;

    public static Vector2 RoomToScreen(Rect2 vp, double roomW, double wx, double wy, float camPanX = 0f)
    {
        float groundY = vp.Position.Y + vp.Size.Y * 0.895f;
        float pxPerU = vp.Size.X / (float)roomW;
        // In split-screen (narrower width), keep comfortable vertical scale while panning horizontally around the active child
        float scaleX = Math.Max(pxPerU, vp.Size.Y / 15.2f);
        float centerScreenX = vp.Position.X + vp.Size.X * 0.5f;
        return new Vector2(centerScreenX + (float)(wx - camPanX) * scaleX, groundY - (float)wy * scaleX);
    }

    public static Vector2 ScreenToRoom(Rect2 vp, double roomW, Vector2 screen, float camPanX)
    {
        float groundY = vp.Position.Y + vp.Size.Y * 0.895f;
        float scaleX = Math.Max(vp.Size.X / (float)roomW, vp.Size.Y / 15.2f);
        float centerScreenX = vp.Position.X + vp.Size.X * 0.5f;
        return new Vector2(camPanX + (screen.X - centerScreenX) / scaleX, (groundY - screen.Y) / scaleX);
    }

    public static float ComputeCamPanX(Rect2 vp, double roomW, double focusX)
    {
        float scaleX = Math.Max(vp.Size.X / (float)roomW, vp.Size.Y / 15.2f);
        float visibleUnits = vp.Size.X / scaleX;
        if (visibleUnits >= roomW - 0.1f)
            return (float)(roomW * 0.5);
        float half = visibleUnits * 0.5f;
        return (float)Math.Clamp(focusX, half, roomW - half);
    }

    public void DrawRoomViewport(
        CanvasItem canvas,
        ManorSimulation sim,
        ManorArtLibrary art,
        int roomId,
        Rect2 vp,
        double interpAlpha,
        bool isSplitPane,
        string paneTitleDe,
        double focusChildX,
        Vector2 shakeOffset)
    {
        var room = sim.Rooms[roomId];
        double t = sim.Time;
        float camPanX = ComputeCamPanX(vp, sim.Layout.RoomWidth, focusChildX);
        float scale = Math.Max(vp.Size.X / (float)sim.Layout.RoomWidth, vp.Size.Y / 15.2f);
        float bgFullW = (float)sim.Layout.RoomWidth * scale;
        float bgLeft = vp.Position.X + vp.Size.X * 0.5f - camPanX * scale + shakeOffset.X;
        float bgTop = vp.Position.Y + shakeOffset.Y;
        var bgRect = new Rect2(bgLeft, bgTop, bgFullW, vp.Size.Y);

        Vector2 ToScr(double wx, double wy) => RoomToScreen(vp, sim.Layout.RoomWidth, wx, wy, camPanX) + shakeOffset;

        // 1. Painted storybook room backdrop
        var bgTex = art.Get(room.ArtKey);
        if (bgTex != null)
            canvas.DrawTextureRect(bgTex, bgRect, false);
        else
            canvas.DrawRect(vp, new Color(0.08f, 0.10f, 0.14f), true);

        // 2. Dynamic room mood: cold blue-midnight veil when dark, warmer & friendlier as lamps are lit!
        int litCount = sim.Lamps.Count(l => l.RoomId == roomId && l.Lit);
        int totalLamps = Math.Max(1, sim.Lamps.Count(l => l.RoomId == roomId));
        float litRatio = litCount / (float)totalLamps;
        float nightAlpha = 0.44f - litRatio * 0.28f; // 44% cold blue darkness -> 16% cozy glow when all lit!
        canvas.DrawRect(vp, new Color(0.03f, 0.06f, 0.14f, nightAlpha), true);

        // 3. Living room details (snow outside window, Christmas tree lights, fire flicker, dust motes)
        DrawLivingRoomDetails(canvas, sim, room, bgRect, t, ToScr, scale);

        // 4. Warm golden pools around lit lamps + sconces
        foreach (var l in sim.Lamps)
        {
            if (l.RoomId != roomId) continue;
            var lp = ToScr(l.X, l.Y);
            if (l.Lit)
            {
                float fl = 0.94f + 0.06f * (float)Math.Sin(t * 9.5 + l.Id);
                DrawSoftRadial(canvas, lp, (float)sim.Settings.LampSafeRadius * scale * 0.95f * fl, new Color(1.0f, 0.78f, 0.34f, 0.24f));
                DrawSoftRadial(canvas, lp, 70f * fl, new Color(1.0f, 0.94f, 0.68f, 0.36f));
            }
            var sconceTex = art.Get("prop_brass_sconce");
            if (sconceTex != null)
            {
                var tint = l.Lit ? new Color(1.0f, 0.98f, 0.88f, 0.95f) : new Color(0.45f, 0.48f, 0.56f, 0.80f);
                canvas.DrawTextureRect(sconceTex, new Rect2(lp.X - 24f, lp.Y - 34f, 48f, 68f), false, tint);
            }
            else
            {
                canvas.DrawCircle(lp, 12f, l.Lit ? new Color(1.0f, 0.88f, 0.46f) : new Color(0.28f, 0.32f, 0.38f));
            }

            // [E] Anzünden prompt when unlit and a child is close
            bool pNear = (sim.Player1.RoomId == roomId && Math.Abs(sim.Player1.X - l.X) <= sim.Settings.InteractRange)
                      || (sim.Player2Active && sim.Player2.RoomId == roomId && Math.Abs(sim.Player2.X - l.X) <= sim.Settings.InteractRange);
            if (!l.Lit && pNear)
                DrawPromptBadge(canvas, lp + new Vector2(0, -48f), "[E] Lampe anzünden", new Color(1.0f, 0.90f, 0.52f));
        }

        // 5. Room links (Side Doors, Stairs, Revolving Bookcase) with clear German badges
        DrawRoomLinks(canvas, sim, roomId, t, ToScr, scale);

        // 6. Collectible Golden Star (1 per room!)
        if (!sim.CollectedStars[roomId])
            DrawGoldenStar(canvas, ToScr(room.StarX, room.StarY + Math.Sin(t * 2.8) * 0.16), t);

        // 7. Trap coverage arrows (dashed golden lines from neighbouring spots in this room -> trap!)
        ManorSpotState? nearestPromptSpot = FindNearestPromptSpot(sim, roomId);
        foreach (var s in sim.Spots)
        {
            if (s.RoomId != roomId) continue;
            if (s.HasTrap) DrawTrapCoverageInRoom(canvas, sim, s, isPreview: false, t, ToScr);
            else if (nearestPromptSpot == s && sim.TrapsCarried > 0) DrawTrapCoverageInRoom(canvas, sim, s, isPreview: true, t, ToScr);
        }

        // 8. Furniture spot indicators, ghost disturbance traces, armed traps (trap_bellnet.png), & [E] prompts
        foreach (var s in sim.Spots)
        {
            if (s.RoomId != roomId) continue;
            var spPos = ToScr(s.X, 0.0);

            // Diegetic haunted furniture shiver & rising cold mist wisps (true hint, never reveals ghost sprite!)
            if (s.TraceTimer > 0.01)
            {
                float trA = (float)Math.Clamp(s.TraceTimer / 2.4, 0.0, 1.0);
                var trCenter = ToScr(s.X, 1.35);
                DrawSoftRadial(canvas, trCenter, 72f, new Color(0.48f, 0.88f, 1.0f, 0.28f * trA));
                for (int w = 0; w < 3; w++)
                {
                    float phase = (float)((t * 0.9 + w * 0.33) % 1.0);
                    float wx = trCenter.X + (float)Math.Sin(t * 4.0 + w * 2.1) * 18f;
                    float wy = trCenter.Y + 28f - phase * 76f;
                    DrawSoftRadial(canvas, new Vector2(wx, wy), 16f + phase * 10f, new Color(0.76f, 0.94f, 1.0f, (1f - phase) * 0.42f * trA));
                }
                float ringR = 24f + (1f - trA) * 34f;
                canvas.DrawArc(trCenter, ringR, 0, (float)(Math.PI * 2.0), 20, new Color(0.64f, 0.92f, 1.0f, 0.48f * trA), 2.2f);
            }

            // Armed trap sprite (trap_bellnet.png) with golden pulse!
            if (s.HasTrap)
                DrawArmedTrap(canvas, art, spPos, t);

            // 1.5 s trap setup progress ring
            if (sim.SettingTrapSpotId == s.Id)
            {
                float frac = (float)Math.Clamp(sim.SettingTrapTimer / Math.Max(0.1, sim.Settings.TrapSetSec), 0.0, 1.0);
                canvas.DrawArc(spPos + new Vector2(0, -34f), 28f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + frac * (float)(Math.PI * 2.0), 28, new Color(1.0f, 0.88f, 0.42f), 4.5f);
            }
            else if (nearestPromptSpot == s)
            {
                string lbl = s.HasTrap ? $"[E] Falle nehmen ({s.NameDe})" : $"[E] Falle stellen ({s.NameDe})";
                DrawPromptBadge(canvas, spPos + new Vector2(0, 26f), lbl, new Color(1.0f, 0.90f, 0.50f));
            }
            else if (!s.HasTrap)
            {
                // Subtle floor nameplate so kids recognize every hiding spot in the painted room!
                canvas.DrawString(ThemeDB.FallbackFont, spPos + new Vector2(-46f, 20f), s.NameDe,
                    HorizontalAlignment.Left, -1, 13, new Color(0.84f, 0.86f, 0.90f, 0.58f));
            }
        }

        // 9. Glowing cyan ghost footprints (visible ONLY in lantern or lamp light!)
        foreach (var fp in sim.Footprints)
        {
            if (fp.RoomId != roomId || !sim.IsPointLitInRoom(roomId, fp.X, fp.Y)) continue;
            float alpha = (float)Math.Clamp(1.0 - fp.Age / fp.MaxAge, 0.0, 1.0);
            var p = ToScr(fp.X, fp.Y + (fp.IsLeft ? 0.08 : -0.05));
            DrawSoftRadial(canvas, p, 16f, new Color(0.55f, 0.90f, 1.0f, 0.34f * alpha));
            canvas.DrawCircle(p, 5.5f, new Color(0.76f, 0.96f, 1.0f, 0.90f * alpha));
            canvas.DrawLine(p, p + new Vector2((float)fp.DirX * 11f, 0f), new Color(0.76f, 0.96f, 1.0f, 0.85f * alpha), 2.5f);
        }

        // 10. Volumetric lantern light cone for Player 1 (when in this room)
        double p1x = LerpSameRoom(sim.Player1.PrevRoomId, sim.Player1.PrevX, sim.Player1.RoomId, sim.Player1.X, interpAlpha);
        double p1y = LerpSameRoom(sim.Player1.PrevRoomId, sim.Player1.PrevY, sim.Player1.RoomId, sim.Player1.Y, interpAlpha);
        double p1a = LerpAngle(sim.Player1.PrevAim, sim.Player1.AimAngleRad, interpAlpha);
        double p2x = LerpSameRoom(sim.Player2.PrevRoomId, sim.Player2.PrevX, sim.Player2.RoomId, sim.Player2.X, interpAlpha);
        double p2y = LerpSameRoom(sim.Player2.PrevRoomId, sim.Player2.PrevY, sim.Player2.RoomId, sim.Player2.Y, interpAlpha);

        if (sim.Player1.RoomId == roomId)
        {
            Vector2 lanternOrigin = ToScr(p1x + Math.Cos(p1a) * 0.45, p1y + 1.15 + Math.Sin(p1a) * 0.25);
            float fl = 0.95f + 0.05f * (float)Math.Sin(t * 11.2);
            DrawSoftRadial(canvas, lanternOrigin, (float)sim.Settings.WideGlowRadius * scale * 0.72f * fl, new Color(1.0f, 0.82f, 0.40f, 0.22f));

            float coneRange = (float)(sim.Player1.BeamHeld ? sim.Settings.BeamRange : 6.4) * scale;
            float halfAng = (float)(sim.Player1.BeamHeld ? sim.Settings.BeamHalfAngleRad : 0.36);
            DrawSoftCone(canvas, lanternOrigin, (float)p1a, coneRange, halfAng, new Color(1.0f, 0.90f, 0.56f, sim.Player1.BeamHeld ? 0.36f : 0.14f));
            DrawSoftCone(canvas, lanternOrigin, (float)p1a, coneRange * 0.78f, halfAng * 0.50f, new Color(1.0f, 0.97f, 0.80f, sim.Player1.BeamHeld ? 0.24f : 0.08f));
        }

        // 11. Ghost (ONLY visible when frightened, hunting, trapped, or caught — NEVER while Calm!)
        bool ghostVis = sim.GhostRoomId == roomId &&
                        (sim.GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting or VillaGhostPhase.TrappedTugOfWar or VillaGhostPhase.Caught || sim.GhostRevealFlashTimer > 0);
        if (ghostVis)
        {
            double gx = Lerp(sim.PrevGhostX, sim.GhostX, interpAlpha);
            double gy = Lerp(sim.PrevGhostY, sim.GhostY, interpAlpha);
            DrawGhost(canvas, art, sim, p1x, p1y, gx, gy, t, ToScr, scale);
        }

        // 12. Animated Storybook Heroes (Player 2 then Player 1)
        if (sim.Player2.RoomId == roomId)
            DrawStorybookHero(canvas, art, sim.Player2, p2x, p2y, isLighter: false, sim.Player2Active, t, ToScr, scale);
        if (sim.Player1.RoomId == roomId)
            DrawStorybookHero(canvas, art, sim.Player1, p1x, p1y, isLighter: true, isHumanP2: false, t, ToScr, scale);

        // 13. Spark burst on trap snap or catch!
        if (sim.SparkBurstTimer > 0.01 && sim.SparkBurstRoomId == roomId)
            DrawSparkBurst(canvas, ToScr(sim.SparkBurstX, sim.SparkBurstY), (float)sim.SparkBurstTimer, t);

        // 14. Instruments (Thermometer beside P1, Partner Ear Trumpet bubble + German speech bubble!)
        if (sim.Player1.RoomId == roomId && sim.Player1.InstrumentHeld)
            DrawThermometer(canvas, sim, ToScr(p1x + (sim.Player1.Facing >= 0 ? 1.25 : -1.25), p1y + 1.55), t);

        if (sim.Player2.RoomId == roomId)
            DrawPartnerBubble(canvas, sim, ToScr(p2x, p2y + 2.65), t);

        // 15. Subtle Foreground Parallax Pillars (far left/right edges, NEVER hiding children or traps!)
        var pillarTex = art.Get("fg_stone_pillar");
        if (pillarTex != null && !isSplitPane)
        {
            float parShift = (float)(focusChildX - sim.Layout.RoomWidth * 0.5) * -4.2f;
            var pTint = new Color(0.58f, 0.62f, 0.72f, 0.55f);
            canvas.DrawTextureRect(pillarTex, new Rect2(vp.Position.X - 38f + parShift, vp.Position.Y, 92f, vp.Size.Y), false, pTint);
            canvas.DrawTextureRect(pillarTex, new Rect2(vp.End.X - 54f + parShift, vp.Position.Y, 92f, vp.Size.Y), false, pTint);
        }

        // 16. Room Fade transition on entry
        double fade = sim.Player1.RoomId == roomId ? sim.Player1.RoomFadeTimer
                    : sim.Player2.RoomId == roomId ? sim.Player2.RoomFadeTimer : 0.0;
        if (fade > 0.001)
        {
            float fa = (float)Math.Clamp(fade / Math.Max(0.05, sim.Settings.RoomFadeSec), 0.0, 1.0);
            canvas.DrawRect(vp, new Color(0.02f, 0.025f, 0.04f, fa), true);
        }

        // 17. Split-screen pane title banner
        if (isSplitPane)
        {
            var tag = new Rect2(vp.Position.X + 14f, vp.Position.Y + 12f, 340f, 34f);
            canvas.DrawRect(tag, new Color(0.05f, 0.06f, 0.10f, 0.84f), true);
            canvas.DrawRect(tag, new Color(0.86f, 0.76f, 0.44f, 0.85f), false, 1.6f);
            canvas.DrawString(ThemeDB.FallbackFont, tag.Position + new Vector2(12f, 23f), $"{paneTitleDe} · {room.NameDe}",
                HorizontalAlignment.Left, -1, 17, new Color(0.98f, 0.94f, 0.78f));
        }
    }

    private static void DrawLivingRoomDetails(CanvasItem canvas, ManorSimulation sim, ManorRoomDef room, Rect2 bgRect, double t, Func<double, double, Vector2> toScr, float scale)
    {
        // Subtle floating dust motes in every room
        for (int i = 0; i < 14; i++)
        {
            float mx = bgRect.Position.X + (((float)t * (7f + (i % 4) * 3f) + i * 147f) % Math.Max(100f, bgRect.Size.X));
            float my = bgRect.Position.Y + bgRect.Size.Y * (0.22f + ((i * 29) % 55) * 0.01f) + (float)Math.Sin(t * 0.9 + i) * 10f;
            float ma = 0.12f + 0.12f * (float)Math.Sin(t * 1.6 + i * 2.1);
            canvas.DrawCircle(new Vector2(mx, my), 2.2f, new Color(0.95f, 0.92f, 0.78f, ma));
        }

        // Eingangshalle: Christmas tree glowing lights (1 warm light + star when ghost caught!) & gentle snow outside window
        if (room.HasChristmasTree)
        {
            var treeBase = toScr(room.TreeX, 1.0);
            int lightsOn = 1 + (sim.Outcome == VillaRoundOutcome.Won ? 4 : 0);
            for (int k = 0; k < lightsOn; k++)
            {
                float lx = treeBase.X + (float)Math.Sin(k * 2.3) * (24f - k * 3.5f);
                float ly = treeBase.Y - 38f - k * 24f;
                float pulse = 0.75f + 0.25f * (float)Math.Sin(t * 3.2 + k * 1.4);
                DrawSoftRadial(canvas, new Vector2(lx, ly), 22f, new Color(1.0f, 0.84f, 0.34f, 0.36f * pulse));
                canvas.DrawCircle(new Vector2(lx, ly), 3.6f, new Color(1.0f, 0.96f, 0.74f, 0.95f));
            }
            // Gently falling snow behind the giant arched foyer window
            for (int s = 0; s < 16; s++)
            {
                float sx = bgRect.Position.X + bgRect.Size.X * (0.33f + ((s * 17) % 14) * 0.01f) + (float)Math.Sin(t + s) * 8f;
                float sy = bgRect.Position.Y + bgRect.Size.Y * (0.18f + (((float)t * 0.06f + s * 0.07f) % 0.48f));
                canvas.DrawCircle(new Vector2(sx, sy), 2.0f, new Color(0.88f, 0.94f, 1.0f, 0.55f));
            }
        }

        // Küche: Warm flickering fireplace hearth glow
        if (room.Key == "kitchen")
        {
            var fire = toScr(8.6, 1.3);
            float f = 0.88f + 0.12f * (float)Math.Sin(t * 13.0);
            DrawSoftRadial(canvas, fire, 130f * f, new Color(1.0f, 0.54f, 0.16f, 0.26f * f));
        }
    }

    private static void DrawRoomLinks(CanvasItem canvas, ManorSimulation sim, int roomId, double t, Func<double, double, Vector2> toScr, float scale)
    {
        foreach (var l in sim.Links)
        {
            if (!l.ConnectsRoom(roomId)) continue;
            double lx = l.EndpointX(roomId);
            var p = toScr(lx, 0.0);
            bool pNear = (sim.Player1.RoomId == roomId && Math.Abs(sim.Player1.X - lx) <= sim.Settings.InteractRange)
                      || (sim.Player2Active && sim.Player2.RoomId == roomId && Math.Abs(sim.Player2.X - lx) <= sim.Settings.InteractRange);
            string label = l.EndpointLabelDe(roomId);

            if (l.Kind == "SideDoor")
            {
                float jiggle = l.SlamTimer > 0 ? (float)Math.Sin(t * 72.0) * 6f : 0f;
                var dRect = new Rect2(p.X - 24f + jiggle, p.Y - 165f, 48f, 165f);
                if (!l.IsOpen)
                {
                    var fill = l.SlamTimer > 0 ? new Color(0.82f, 0.34f, 0.28f, 0.88f) : new Color(0.36f, 0.24f, 0.16f, 0.88f);
                    canvas.DrawRect(dRect, fill, true);
                    canvas.DrawRect(dRect, new Color(0.84f, 0.72f, 0.44f, 0.90f), false, 2.5f);
                    canvas.DrawCircle(new Vector2(dRect.Position.X + 34f, dRect.Position.Y + 92f), 4.5f, new Color(0.98f, 0.86f, 0.44f));
                }
                else
                {
                    canvas.DrawRect(dRect, new Color(0.96f, 0.86f, 0.48f, 0.16f), true);
                    canvas.DrawRect(dRect, new Color(0.96f, 0.86f, 0.48f, 0.65f), false, 2f);
                }
                if (pNear)
                    DrawPromptBadge(canvas, new Vector2(p.X, p.Y - 188f), l.IsOpen ? $"[W / laufen] {label} · [E] zu" : $"[E] Öffnen · [W] {label}", new Color(1.0f, 0.90f, 0.56f));
                else
                    canvas.DrawString(ThemeDB.FallbackFont, new Vector2(p.X - 42f, p.Y - 174f), label, HorizontalAlignment.Left, -1, 13, new Color(0.90f, 0.86f, 0.72f, 0.75f));
            }
            else if (l.Kind == "Stairs")
            {
                bool up = sim.Rooms[l.OtherRoom(roomId)].FloorLevel > sim.Rooms[roomId].FloorLevel;
                float bob = (float)Math.Sin(t * 3.0) * 4f;
                var col = pNear ? new Color(1.0f, 0.92f, 0.54f) : new Color(0.84f, 0.82f, 0.72f, 0.70f);
                canvas.DrawString(ThemeDB.FallbackFont, new Vector2(p.X - 10f, p.Y - 145f + bob), up ? "▲" : "▼", HorizontalAlignment.Left, -1, 22, col);
                if (pNear)
                    DrawPromptBadge(canvas, new Vector2(p.X, p.Y - 182f), (up ? "[W] " : "[S] ") + label, new Color(1.0f, 0.92f, 0.56f));
                else
                    canvas.DrawString(ThemeDB.FallbackFont, new Vector2(p.X - 56f, p.Y - 166f), label, HorizontalAlignment.Left, -1, 13, new Color(0.86f, 0.86f, 0.82f, 0.72f));
            }
            else if (l.Kind == "SecretPassage")
            {
                // Scratches on floor hinting at the revolving bookcase / hidden panel!
                for (int k = 0; k < 4; k++)
                    canvas.DrawLine(new Vector2(p.X - 36f + k * 20f, p.Y + 4f), new Vector2(p.X - 20f + k * 20f, p.Y + 8f), new Color(0.84f, 0.78f, 0.56f, 0.75f), 2f);

                if (l.IsOpen)
                {
                    var frame = new Rect2(p.X - 40f, p.Y - 158f, 80f, 158f);
                    var inner = new Rect2(p.X - 30f, p.Y - 148f, 60f, 148f);
                    canvas.DrawRect(frame, new Color(0.24f, 0.16f, 0.10f, 0.88f), true);
                    canvas.DrawRect(inner, new Color(0.05f, 0.08f, 0.10f, 0.90f), true);
                    DrawSoftRadial(canvas, p + new Vector2(0, -76f), 46f, new Color(0.44f, 0.86f, 0.66f, 0.24f));
                    canvas.DrawRect(frame, new Color(0.74f, 0.62f, 0.36f, 0.85f), false, 2.0f);
                    if (pNear)
                        DrawPromptBadge(canvas, new Vector2(p.X, p.Y - 180f), $"[W] {label}", new Color(0.70f, 0.96f, 0.78f));
                    else
                        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(p.X - 42f, p.Y - 166f), "Geheimgang", HorizontalAlignment.Left, -1, 13, new Color(0.76f, 0.94f, 0.80f, 0.82f));
                }
                else if (sim.SlidingLinkId == l.Id)
                {
                    canvas.DrawArc(p + new Vector2(0, -78f), 28f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + (float)l.SlideFraction * (float)(Math.PI * 2.0), 28, new Color(0.98f, 0.86f, 0.42f), 4.5f);
                }
                else if (pNear)
                {
                    DrawPromptBadge(canvas, new Vector2(p.X, p.Y - 165f), "[E] Geheimregal schieben (1,5 s)", new Color(1.0f, 0.90f, 0.52f));
                }
            }
        }
    }

    private static void DrawTrapCoverageInRoom(CanvasItem canvas, ManorSimulation sim, ManorSpotState trapSpot, bool isPreview, double t, Func<double, double, Vector2> toScr)
    {
        float pulse = 0.78f + 0.22f * (float)Math.Sin(t * 3.6);
        float alpha = isPreview ? 0.52f * pulse : 0.80f * pulse;
        var col = isPreview ? new Color(0.98f, 0.90f, 0.54f, alpha) : new Color(1.0f, 0.84f, 0.32f, alpha);
        var dst = toScr(trapSpot.X, 1.35);

        foreach (int nid in trapSpot.Neighbors)
        {
            var nb = sim.Spots[nid];
            if (nb.RoomId != trapSpot.RoomId) continue; // Same-room visual arrow
            var src = toScr(nb.X, 1.35);
            Vector2 d = dst - src;
            float len = d.Length();
            if (len < 50f) continue;
            Vector2 dir = d / len;
            Vector2 p0 = src + dir * 42f;
            Vector2 p1 = dst - dir * 42f;
            DrawDashedLine(canvas, p0, p1, col, isPreview ? 2.2f : 3.0f, 15f, 9f);
            Vector2 perp = new(-dir.Y, dir.X);
            float h = isPreview ? 12f : 15f;
            canvas.DrawLine(p1, p1 - dir * h + perp * (h * 0.52f), col, 2.8f);
            canvas.DrawLine(p1, p1 - dir * h - perp * (h * 0.52f), col, 2.8f);
        }
    }

    private static void DrawArmedTrap(CanvasItem canvas, ManorArtLibrary art, Vector2 pos, double t)
    {
        float pulse = 0.80f + 0.20f * (float)Math.Sin(t * 4.5);
        DrawSoftRadial(canvas, pos + new Vector2(0, -18f), 54f * pulse, new Color(1.0f, 0.84f, 0.34f, 0.30f * pulse));
        var tex = art.Get("trap_bellnet");
        if (tex != null)
            canvas.DrawTextureRect(tex, new Rect2(pos.X - 38f, pos.Y - 56f, 76f, 64f), false);
        else
            canvas.DrawCircle(pos + new Vector2(0, -14f), 18f, new Color(1.0f, 0.86f, 0.38f));
        canvas.DrawString(ThemeDB.FallbackFont, pos + new Vector2(-22f, 16f), "FALLE", HorizontalAlignment.Left, -1, 13, new Color(1.0f, 0.92f, 0.52f));
    }

    private static void DrawGhost(CanvasItem canvas, ManorArtLibrary art, ManorSimulation sim, double p1x, double p1y, double gx, double gy, double t, Func<double, double, Vector2> toScr, float scale)
    {
        var gp = toScr(gx, gy);
        bool hunting = sim.GhostPhase == VillaGhostPhase.Hunting;
        var halo = hunting ? new Color(1.0f, 0.34f, 0.30f, 0.34f) : new Color(0.45f, 0.86f, 1.0f, 0.34f);
        DrawSoftRadial(canvas, gp, 98f, halo);

        // Glowing Rope of Light during Tug-of-War (Block C #11!)
        if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar && sim.Player1.RoomId == sim.GhostRoomId && sim.TugEngaged)
        {
            var hand = toScr(p1x, p1y + 1.15);
            for (int k = 0; k < 12; k++)
            {
                float f0 = k / 12f, f1 = (k + 1) / 12f;
                var a = hand.Lerp(gp, f0) + new Vector2(0, (float)Math.Sin(t * 18.0 + k * 0.9) * (sim.TugLungeState == 2 ? 12f : 5f));
                var b = hand.Lerp(gp, f1) + new Vector2(0, (float)Math.Sin(t * 18.0 + (k + 1) * 0.9) * (sim.TugLungeState == 2 ? 12f : 5f));
                canvas.DrawLine(a, b, new Color(1.0f, 0.92f, 0.52f, 0.85f), 5.0f);
                canvas.DrawLine(a, b, new Color(1.0f, 0.99f, 0.88f, 0.95f), 2.0f);
            }
        }

        // Painted ghost sprite (ghost_dustwick.png) with cheeky wobble
        var gTex = art.Get("ghost_" + sim.CurrentNight.GhostKey) ?? art.Get("ghost_dustwick");
        float wobbleX = sim.TugLungeState == 2 ? (float)Math.Sin(t * 36.0) * 6f : 0f;
        float bobY = (float)Math.Sin(t * 4.2) * 8f;
        if (gTex != null)
        {
            var tint = hunting ? new Color(1.0f, 0.58f, 0.54f, 0.96f) : new Color(0.84f, 0.96f, 1.0f, 0.94f);
            canvas.DrawTextureRect(gTex, new Rect2(gp.X - 58f + wobbleX, gp.Y - 72f + bobY, 116f, 136f), false, tint);
        }
        else
        {
            canvas.DrawCircle(gp, 44f, new Color(0.76f, 0.92f, 1.0f, 0.92f));
        }

        // Tug-of-war catch bar + counter-lunge callout!
        if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar)
        {
            float frac = (float)Math.Clamp(sim.TugProgressSec / Math.Max(0.1, sim.Settings.TugDurationSec), 0.0, 1.0);
            var barBg = new Rect2(gp.X - 72f, gp.Y - 94f, 144f, 14f);
            canvas.DrawRect(barBg, new Color(0.06f, 0.08f, 0.12f, 0.92f), true);
            canvas.DrawRect(new Rect2(barBg.Position.X + 2f, barBg.Position.Y + 2f, (barBg.Size.X - 4f) * frac, barBg.Size.Y - 4f), new Color(0.98f, 0.86f, 0.36f), true);
            canvas.DrawRect(barBg, new Color(1.0f, 0.94f, 0.66f), false, 1.8f);

            string cue = !sim.GhostInBeam
                ? "LINKSKLICK AUF DEN GEIST!"
                : sim.TugLungeState >= 1
                    ? (sim.TugLungeDir > 0 ? "← A HALTEN + LINKSKLICK!" : "D HALTEN → + LINKSKLICK!")
                    : $"FESTHALTEN! ({Math.Max(0, sim.Settings.TugDurationSec - sim.TugProgressSec):F1} s)";
            var col = !sim.GhostInBeam ? new Color(1.0f, 0.48f, 0.38f)
                    : sim.TugLungeState >= 1 ? new Color(1.0f, 0.82f, 0.34f)
                    : new Color(0.96f, 0.94f, 0.68f);
            DrawPromptBadge(canvas, new Vector2(gp.X, gp.Y - 120f), cue, col);
        }
    }

    private static void DrawStorybookHero(CanvasItem canvas, ManorArtLibrary art, ManorChildState c, double wx, double wy, bool isLighter, bool isHumanP2, double t, Func<double, double, Vector2> toScr, float scale)
    {
        var foot = toScr(wx, wy);
        bool moving = Math.Abs(c.Vx) > 0.35;
        bool acting = c.BeamHeld || c.InstrumentHeld;
        string prefix = isLighter ? "hero_lighter_" : "hero_tinkerer_";
        string pose = acting ? "action" : (moving ? "run" : "idle");
        var tex = art.Get(prefix + pose) ?? art.Get(prefix + "idle");

        // Soft ground contact shadow
        DrawSoftRadial(canvas, new Vector2(foot.X, foot.Y + 4f), 34f, new Color(0.02f, 0.03f, 0.06f, 0.68f));

        // Footstep dust puffs when running!
        if (moving && c.Grounded)
        {
            float dust = (float)Math.Abs(Math.Sin(c.StepPhase));
            if (dust > 0.72f)
                DrawSoftRadial(canvas, foot + new Vector2(-c.Facing * 18f, -4f), 14f, new Color(0.84f, 0.80f, 0.72f, 0.32f));
        }

        float bob = c.CheerTimer > 0 ? Math.Abs((float)Math.Sin(t * 11.0)) * 16f
                  : moving ? Math.Abs((float)Math.Sin(c.StepPhase)) * 6.5f
                  : (float)Math.Sin(t * 2.2 + (isLighter ? 0 : 1.5)) * 2.0f;
        float frightTilt = c.FrightPoseTimer > 0 ? (float)Math.Sin(t * 42.0) * 5f : 0f;

        float hPx = 152f;
        float wPx = tex != null ? hPx * (tex.GetWidth() / Math.Max(1f, (float)tex.GetHeight())) : 96f;

        if (tex != null)
        {
            bool flipH = c.Facing < 0;
            var dst = new Rect2(foot.X - wPx * 0.5f + frightTilt, foot.Y - hPx - bob, wPx, hPx);
            // Godot DrawTextureRect supports negative width for clean horizontal flip!
            if (flipH)
                dst = new Rect2(foot.X + wPx * 0.5f + frightTilt, foot.Y - hPx - bob, -wPx, hPx);
            canvas.DrawTextureRect(tex, dst, false);
        }
        else
        {
            canvas.DrawRect(new Rect2(foot.X - 24f, foot.Y - 120f - bob, 48f, 120f), isLighter ? new Color(0.86f, 0.66f, 0.30f) : new Color(0.36f, 0.56f, 0.64f), true);
        }

        // Player tag
        string badge = isLighter ? "S1" : (isHumanP2 ? "S2" : "Partner");
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(foot.X - 16f, foot.Y - hPx - bob - 10f), badge,
            HorizontalAlignment.Left, -1, 14, isLighter ? new Color(1.0f, 0.90f, 0.55f) : new Color(0.76f, 0.90f, 1.0f));
    }

    private static void DrawThermometer(CanvasItem canvas, ManorSimulation sim, Vector2 p, double t)
    {
        var bg = new Rect2(p.X - 16f, p.Y - 54f, 32f, 66f);
        canvas.DrawRect(bg, new Color(0.07f, 0.09f, 0.14f, 0.94f), true);
        var borderCol = sim.ThermometerStep >= 3 ? new Color(0.46f, 0.94f, 1.0f) : new Color(0.70f, 0.80f, 0.92f);
        canvas.DrawRect(bg, borderCol, false, sim.ThermometerStep >= 3 ? 2.6f : 2.0f);

        // Trembling needle / cold bars (Block C #14!)
        float tremble = (float)Math.Sin(t * 28.0) * (sim.ThermometerStep >= 2 ? 1.6f : 0.5f);
        for (int k = 0; k < 4; k++)
        {
            bool active = k <= sim.ThermometerStep;
            var col = k == 3 ? new Color(0.42f, 0.92f, 1.0f) : k == 2 ? new Color(0.54f, 0.78f, 0.98f) : new Color(0.56f, 0.62f, 0.72f);
            canvas.DrawRect(new Rect2(bg.Position.X + 5f + tremble * 0.4f, bg.End.Y - 14f - k * 13f, 22f, 10f), active ? col : new Color(0.16f, 0.18f, 0.22f), true);
        }

        // Clear German temperature label below thermometer (no color-only information!)
        string word = sim.ThermometerStep switch
        {
            >= 3 => "EISKALT!",
            2 => "KALT",
            1 => "KÜHL",
            _ => "WARM"
        };
        var wordCol = sim.ThermometerStep >= 3 ? new Color(0.54f, 0.96f, 1.0f)
                    : sim.ThermometerStep == 2 ? new Color(0.72f, 0.88f, 1.0f)
                    : new Color(0.84f, 0.86f, 0.90f);
        DrawPromptBadge(canvas, new Vector2(p.X, bg.End.Y + 17f), word, wordCol);

        // Visible cold breath cloud when Thermometer >= 2 (cold room!)
        if (sim.ThermometerStep >= 2)
        {
            float puff = (float)((t * 0.85) % 1.0);
            DrawSoftRadial(canvas, p + new Vector2(36f + puff * 26f, 6f - puff * 16f), 14f + puff * 10f, new Color(0.84f, 0.95f, 1.0f, (1f - puff) * 0.46f));
        }
    }

    private static void DrawPartnerBubble(CanvasItem canvas, ManorSimulation sim, Vector2 p, double t)
    {
        // Full 8-way direction picture for Left / Right / Above / Below (never drops horizontal info on other floors!)
        if (sim.EarReady && sim.EarReading != EarDirection.None && (sim.Player1.InstrumentHeld || sim.PartnerWaiting))
        {
            string arrow = sim.EarReading switch
            {
                EarDirection.Left => "← LINKS",
                EarDirection.Right => "RECHTS →",
                EarDirection.Up => "↑ OBEN",
                EarDirection.UpLeft => "↖ OBEN LINKS",
                EarDirection.UpRight => "↗ OBEN RECHTS",
                EarDirection.Down => "↓ UNTEN",
                EarDirection.DownLeft => "↙ UNTEN LINKS",
                EarDirection.DownRight => "↘ UNTEN RECHTS",
                EarDirection.Here => "● DIREKT HIER!",
                _ => "..."
            };
            var aCol = sim.EarReading == EarDirection.Here ? new Color(0.48f, 0.96f, 1.0f) : new Color(0.74f, 0.94f, 1.0f);
            DrawPromptBadge(canvas, p + new Vector2(0, -10f), arrow, aCol);
        }
        else if (sim.Player1.InstrumentHeld && !sim.EarReady)
        {
            DrawPromptBadge(canvas, p + new Vector2(0, -10f), "♪ Horcht...", new Color(0.72f, 0.82f, 0.94f));
        }

        if (sim.PartnerSpeechTimer > 0.05 && !string.IsNullOrEmpty(sim.PartnerSpeechDe))
            DrawPromptBadge(canvas, p + new Vector2(0, -48f), sim.PartnerSpeechDe, new Color(1.0f, 0.94f, 0.74f));
    }

    private static void DrawGoldenStar(CanvasItem canvas, Vector2 pos, double t)
    {
        float pulse = 0.85f + 0.15f * (float)Math.Sin(t * 4.0);
        DrawSoftRadial(canvas, pos, 30f * pulse, new Color(1.0f, 0.88f, 0.34f, 0.36f));
        const int spikes = 5;
        var pts = new Vector2[spikes * 2];
        for (int i = 0; i < spikes * 2; i++)
        {
            float r = (i % 2 == 0) ? 14f : 6.2f;
            float ang = (float)(i * Math.PI / spikes - Math.PI * 0.5);
            pts[i] = pos + new Vector2((float)Math.Cos(ang) * r, (float)Math.Sin(ang) * r);
        }
        canvas.DrawColoredPolygon(pts, new Color(1.0f, 0.90f, 0.34f));
    }

    private static void DrawSparkBurst(CanvasItem canvas, Vector2 center, float remTimer, double t)
    {
        float frac = Math.Clamp(remTimer / 0.75f, 0f, 1f);
        float expand = (1f - frac) * 95f;
        for (int i = 0; i < 12; i++)
        {
            float ang = (float)(i * Math.PI * 2.0 / 12.0 + t * 1.4);
            var sp = center + new Vector2((float)Math.Cos(ang) * expand, (float)Math.Sin(ang) * expand);
            canvas.DrawCircle(sp, 5f * frac + 2f, new Color(1.0f, 0.92f, 0.45f, frac));
        }
    }

    private static ManorSpotState? FindNearestPromptSpot(ManorSimulation sim, int roomId)
    {
        if (sim.SettingTrapSpotId >= 0 || sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar) return null;
        ManorSpotState? best = null;
        double bestD = sim.Settings.InteractRange;
        foreach (var s in sim.Spots)
        {
            if (s.RoomId != roomId) continue;
            if (!s.HasTrap && sim.TrapsCarried <= 0) continue;
            if (sim.Player1.RoomId == roomId)
            {
                double d = Math.Abs(sim.Player1.X - s.X);
                if (d <= bestD) { bestD = d; best = s; }
            }
            if (sim.Player2Active && sim.Player2.RoomId == roomId)
            {
                double d = Math.Abs(sim.Player2.X - s.X);
                if (d <= bestD) { bestD = d; best = s; }
            }
        }
        return best;
    }

    public static void DrawPromptBadge(CanvasItem canvas, Vector2 center, string text, Color borderCol)
    {
        float w = Math.Clamp(text.Length * 9.0f + 26f, 96f, 440f);
        var r = new Rect2(center.X - w * 0.5f, center.Y - 15f, w, 30f);
        canvas.DrawRect(r, new Color(0.06f, 0.075f, 0.12f, 0.90f), true);
        canvas.DrawRect(r, borderCol, false, 1.8f);
        canvas.DrawString(ThemeDB.FallbackFont, r.Position + new Vector2(12f, 21f), text, HorizontalAlignment.Left, -1, 15, new Color(0.98f, 0.96f, 0.88f));
    }

    private static void DrawSoftCone(CanvasItem canvas, Vector2 origin, float worldAngleRad, float rangePx, float halfAng, Color nearCol)
    {
        const int segs = 16;
        var pts = new Vector2[segs + 2];
        var cols = new Color[segs + 2];
        pts[0] = origin; cols[0] = nearCol;
        var farCol = new Color(nearCol.R, nearCol.G, nearCol.B, 0f);
        for (int i = 0; i <= segs; i++)
        {
            float ang = worldAngleRad - halfAng + 2f * halfAng * (i / (float)segs);
            pts[i + 1] = origin + new Vector2((float)Math.Cos(ang) * rangePx, -(float)Math.Sin(ang) * rangePx);
            cols[i + 1] = farCol;
        }
        canvas.DrawPolygon(pts, cols);
    }

    public static void DrawSoftRadial(CanvasItem canvas, Vector2 center, float radius, Color centerCol)
    {
        const int segs = 18;
        var edgeCol = new Color(centerCol.R, centerCol.G, centerCol.B, 0f);
        var cols = new[] { centerCol, edgeCol, edgeCol };
        var tri = new Vector2[3];
        tri[0] = center;
        float px = center.X + radius, py = center.Y;
        for (int i = 1; i <= segs; i++)
        {
            float ang = (float)(i * Math.PI * 2.0 / segs);
            float cx = center.X + (float)Math.Cos(ang) * radius;
            float cy = center.Y + (float)Math.Sin(ang) * radius;
            tri[1] = new Vector2(px, py);
            tri[2] = new Vector2(cx, cy);
            canvas.DrawPolygon(tri, cols);
            px = cx; py = cy;
        }
    }

    private static void DrawDashedLine(CanvasItem canvas, Vector2 a, Vector2 b, Color col, float width, float dash, float gap)
    {
        Vector2 d = b - a;
        float total = d.Length();
        if (total < 1f) return;
        Vector2 dir = d / total;
        float pos = 0f;
        while (pos < total)
        {
            canvas.DrawLine(a + dir * pos, a + dir * Math.Min(total, pos + dash), col, width);
            pos += dash + gap;
        }
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
    private static double LerpSameRoom(int prevR, double prevV, int curR, double curV, double t) => prevR == curR ? prevV + (curV - prevV) * t : curV;
    private static double LerpAngle(double a, double b, double t) => a + Math.Atan2(Math.Sin(b - a), Math.Cos(b - a)) * t;
}
