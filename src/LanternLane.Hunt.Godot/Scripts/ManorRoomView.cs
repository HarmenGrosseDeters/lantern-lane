using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// One view of one villa room (the whole screen, or one half when the children are in different rooms).
/// Layers from back to front: painting with doors and props; a light map that multiplies the picture (dark room, lamps,
/// fire, lantern beam); glowing things; children and ghost; key hints and speech bubbles.
/// </summary>
public sealed partial class ManorRoomView : Control
{
    public const float RoomPx = 1920f;
    public const float GroundV = 0.895f;
    private const float HeroPx = 156f;
    private const int LightDiv = 4;

    private ManorSimulation sim = null!;
    private ManorArtLibrary art = null!;
    private Node2D world = null!;
    private Layer baseLayer = null!, lightLayer = null!, glowLayer = null!, actorLayer = null!, frontGlowLayer = null!, uiLayer = null!;
    private SubViewport lightViewport = null!;
    private TextureRect lightRect = null!;
    private ColorRect ambientRect = null!;

    private ManorChildState focus = null!;
    private int roomId;
    private double t;          // own clock: keeps running when the round is over
    private double alpha;
    private float panX = 14f;
    private float zoom = 1f;
    private Vector2 zoomCenter;
    private Color ambient = new(0.4f, 0.45f, 0.6f);
    private int ambientRoom = -1;

    private VillaGhostPhase lastPhase = VillaGhostPhase.Calm;
    private double snapAge = 99, catchAge = 99, slipAge = 99;
    private int lastHolds;
    private readonly List<(Vector2 P, double T)> trail = new();

    public bool ShowHints { get; set; } = true;
    /// <summary>0: both children play on this screen. 1 or 2: a network game, and this screen belongs to that child.</summary>
    public int LocalPlayer { get; set; }
    public double CatchAge => catchAge;

    private float Px => RoomPx / (float)sim.Layout.RoomWidth;
    private float GroundY => Size.Y * GroundV;

    public void Setup(ManorSimulation simulation, ManorArtLibrary library, Vector2 pos, Vector2 size)
    {
        sim = simulation;
        art = library;
        focus = sim.Player1;
        Position = pos;
        Size = size;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;

        lightViewport = new SubViewport
        {
            Size = new Vector2I((int)size.X / LightDiv, (int)size.Y / LightDiv),
            Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
        };
        AddChild(lightViewport);
        ambientRect = new ColorRect { Size = lightViewport.Size };
        lightViewport.AddChild(ambientRect);
        lightLayer = MakeLayer(lightViewport, DrawLight, CanvasItemMaterial.BlendModeEnum.Add);
        lightLayer.Scale = new Vector2(1f / LightDiv, 1f / LightDiv);

        world = new Node2D();
        AddChild(world);
        baseLayer = MakeLayer(world, DrawBase);
        lightRect = new TextureRect
        {
            Texture = lightViewport.GetTexture(),
            Size = size,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Linear,
            MouseFilter = MouseFilterEnum.Ignore,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Mul }
        };
        world.AddChild(lightRect);
        glowLayer = MakeLayer(world, DrawGlows, CanvasItemMaterial.BlendModeEnum.Add);
        actorLayer = MakeLayer(world, DrawActors);
        frontGlowLayer = MakeLayer(world, DrawFrontGlows, CanvasItemMaterial.BlendModeEnum.Add);
        uiLayer = MakeLayer(world, DrawHints);
    }

    private static Layer MakeLayer(Node parent, Action<CanvasItem> draw, CanvasItemMaterial.BlendModeEnum? blend = null)
    {
        var l = new Layer { OnDraw = draw };
        if (blend != null) l.Material = new CanvasItemMaterial { BlendMode = blend.Value };
        parent.AddChild(l);
        return l;
    }

    private sealed partial class Layer : Node2D
    {
        public Action<CanvasItem>? OnDraw;
        public override void _Draw() => OnDraw?.Invoke(this);
    }

    // -------------------------------------------------------------------------
    // Per-frame state
    // -------------------------------------------------------------------------

    /// <summary>A new night began: forget effects of the last one.</summary>
    public void ResetEffects()
    {
        snapAge = catchAge = slipAge = 99;
        lastPhase = VillaGhostPhase.Calm;
        lastHolds = 0;
        trail.Clear();
        ambientRoom = -1;
        zoom = 1f;
    }

    private float ghostPull;

    public void Frame(ManorChildState child, double dt, double interpolation)
    {
        focus = child;
        roomId = child.RoomId;
        alpha = interpolation;
        t += dt;
        snapAge += dt; catchAge += dt; slipAge += dt;

        if (sim.GhostPhase != lastPhase)
        {
            if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar) snapAge = 0;
            if (sim.GhostPhase == VillaGhostPhase.Caught) catchAge = 0;
            lastPhase = sim.GhostPhase;
        }
        if (sim.HoldsDone > lastHolds && sim.Outcome == VillaRoundOutcome.InProgress) slipAge = 0;
        lastHolds = sim.HoldsDone;

        float visible = Size.X / Px, room = (float)sim.Layout.RoomWidth;
        // Move closer while the ghost is held on the light rope.
        bool tug = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar && sim.GhostRoomId == roomId && sim.Player1.RoomId == roomId;
        bool caughtHere = catchAge < 1.8 && sim.GhostRoomId == roomId && !sim.FreeRoam;
        bool half = visible < room - 0.1f;
        // Half a screen has no room to move closer. It slides so that the ghost and the child are both in the picture.
        ghostPull += ((half && (tug || caughtHere) ? 1f : 0f) - ghostPull) * (float)Math.Min(1.0, dt * 4.0);
        float childX = (float)ChildX(child), reach = visible * 0.5f - 1.2f;
        float both = Math.Clamp((childX + (float)sim.GhostX) * 0.5f, childX - reach, childX + reach);
        panX = half ? Math.Clamp(childX + (both - childX) * ghostPull, visible * 0.5f, room - visible * 0.5f) : room * 0.5f;
        float wanted = !half && (tug || caughtHere) ? 1.14f : 1f;
        zoom += (wanted - zoom) * (float)Math.Min(1.0, dt * 3.5);
        if (tug || caughtHere)
        {
            var target = (P(sim.GhostX, sim.GhostY) + P(ChildX(sim.Player1), 1.2)) * 0.5f;
            zoomCenter = zoom < 1.02f ? target : zoomCenter.Lerp(target, (float)Math.Min(1.0, dt * 3.0));
        }
        float shake = (float)(sim.ScreenShakeTimer / 0.38);
        float z = Math.Max(zoom, 1f + shake * 0.02f);
        var off = shake > 0.01f ? new Vector2((float)Math.Sin(t * 75.0), (float)Math.Cos(t * 61.0) * 0.7f) * shake * 8f : Vector2.Zero;
        world.Scale = new Vector2(z, z);
        world.Position = zoomCenter * (1f - z) + off;

        if (GhostShown() && sim.GhostRoomId == roomId && sim.GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting)
        {
            if (trail.Count == 0 || t - trail[^1].T > 0.045) trail.Add((P(sim.GhostX, sim.GhostY), t));
        }
        trail.RemoveAll(q => t - q.T > 0.40);

        UpdateAmbient(dt);

        bool vis = Visible;
        lightViewport.RenderTargetUpdateMode = vis ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (!vis) return;
        baseLayer.QueueRedraw(); lightLayer.QueueRedraw(); glowLayer.QueueRedraw();
        actorLayer.QueueRedraw(); frontGlowLayer.QueueRedraw(); uiLayer.QueueRedraw();
    }

    private void UpdateAmbient(double dt)
    {
        var lamps = sim.Lamps.Where(l => l.RoomId == roomId).ToArray();
        float lit = lamps.Length == 0 ? 0f : lamps.Count(l => l.Lit) / (float)lamps.Length;
        var dark = new Color(0.43f, 0.47f, 0.62f);
        var warm = new Color(0.68f, 0.65f, 0.66f);
        var want = sim.FreeRoam ? new Color(0.80f, 0.76f, 0.74f) : dark.Lerp(warm, lit);
        if (sim.GhostPhase == VillaGhostPhase.Hunting) want = want.Lerp(new Color(0.46f, 0.24f, 0.34f), 0.5f);
        ambient = ambientRoom == roomId ? ambient.Lerp(want, (float)Math.Min(1.0, dt * 4.0)) : want;
        ambientRoom = roomId;
        ambientRect.Color = ambient;
    }

    // -------------------------------------------------------------------------
    // Coordinates
    // -------------------------------------------------------------------------

    /// <summary>Keeps a sign of the given width inside the visible part, also while the camera is close.</summary>
    private float KeepIn(float x, float width)
    {
        float left = -world.Position.X / world.Scale.X + width * 0.5f + 10f;
        float right = (Size.X - world.Position.X) / world.Scale.X - width * 0.5f - 10f;
        return Math.Clamp(x, left, Math.Max(left, right));
    }

    private Vector2 P(double wx, double wy) => new(Size.X * 0.5f + (float)(wx - panX) * Px, GroundY - (float)wy * Px);

    /// <summary>Room units to a position inside this view, with the camera's zoom.</summary>
    public Vector2 RoomToScreen(double wx, double wy) => P(wx, wy) * world.Scale + world.Position;

    /// <summary>Screen position (inside this view) to room units, with zoom and shake taken out.</summary>
    public Vector2 ScreenToRoom(Vector2 local)
    {
        var p = (local - world.Position) / world.Scale;
        return new Vector2(panX + (p.X - Size.X * 0.5f) / Px, (GroundY - p.Y) / Px);
    }

    private double ChildX(ManorChildState c) => c.PrevRoomId == c.RoomId ? c.PrevX + (c.X - c.PrevX) * alpha : c.X;
    private double ChildY(ManorChildState c) => c.PrevRoomId == c.RoomId ? c.PrevY + (c.Y - c.PrevY) * alpha : c.Y;
    private float Aim(ManorChildState c) => (float)(c.PrevAim + Math.Atan2(Math.Sin(c.AimAngleRad - c.PrevAim), Math.Cos(c.AimAngleRad - c.PrevAim)) * alpha);

    private bool Here(ManorChildState c) => c.RoomId == roomId;

    /// <summary>Distance of the nearest child in this room.</summary>
    private double Near(double x)
    {
        double d = Here(sim.Player1) ? Math.Abs(sim.Player1.X - x) : 99;
        return Here(sim.Player2) && sim.Player2Active ? Math.Min(d, Math.Abs(sim.Player2.X - x)) : d;
    }

    private bool GhostShown() => sim.GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting or VillaGhostPhase.TrappedTugOfWar
                                 || (sim.GhostRevealFlashTimer > 0 && sim.GhostPhase == VillaGhostPhase.Calm && !sim.DollInLight);

    // -------------------------------------------------------------------------
    // Layer 1: painting, doors, props
    // -------------------------------------------------------------------------

    // Rooms whose painting shows a bridge or an abyss where the children walk get a wooden walkway.
    private static readonly HashSet<string> WalkwayRooms = ["conservatory", "cellar", "clockloft", "belfry"];

    private Rect2 RoomRect() => new(P(0, 0).X, 0f, RoomPx, Size.Y);

    private void DrawBase(CanvasItem c)
    {
        var room = sim.Rooms[roomId];
        var bg = art.Get("room_" + room.Key) ?? art.Get(room.ArtKey);
        var rr = RoomRect();
        if (bg != null) c.DrawTextureRect(bg, rr, false);
        else c.DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.2f, 0.2f, 0.26f), true);

        // Living picture: curtains and leaves move a little, disturbed furniture shivers.
        if (bg != null)
        {
            if (room.Key == "gallery")
            {
                Wobble(c, bg, 8.6, 6.0, 1.5, 3.4, 2.6f, 0.9, 0.5f);
                Wobble(c, bg, 12.0, 6.0, 1.3, 3.4, 2.6f, 0.8, 0.5f);
                Wobble(c, bg, 16.8, 6.0, 1.3, 3.4, 2.4f, 0.85, 0.5f);
            }
            else if (room.Key == "conservatory")
            {
                Wobble(c, bg, 2.6, 4.0, 2.6, 3.4, 3.5f, 0.7, 0.4f);
                Wobble(c, bg, 24.8, 1.6, 2.8, 2.4, 3.5f, 0.8, 0.4f);
            }
            foreach (var s in sim.Spots)
                if (s.RoomId == roomId && s.TraceTimer > 0.01)
                    Wobble(c, bg, s.X, 1.7, 1.7, 2.1, 7f * (float)Math.Clamp(s.TraceTimer / 1.6, 0.0, 1.0), 9.0, 1.7f);
        }

        DrawWindowWeather(c, room);
        if (room.HasChristmasTree) DrawTree(c);
        if (WalkwayRooms.Contains(room.Key)) DrawWalkway(c, room.Key == "clockloft");

        foreach (var l in sim.Links)
            if (l.ConnectsRoom(roomId)) DrawLink(c, l);

        DrawLever(c);
        foreach (var l in sim.Lamps)
        {
            if (l.RoomId != roomId) continue;
            if (art.Get("lampstand") is not { } tex) continue;
            // The lantern stands on the floor on an iron post; its flame is at the height of the lamp.
            var lp = P(l.X, l.Y);
            float bottom = GroundY - 8f, top = lp.Y - 46f, w = 84f;
            ManorUi.DrawGlow(c, new Vector2(lp.X, bottom - 2f), 58f, 12f, new Color(0.01f, 0.01f, 0.03f, 0.85f));
            c.DrawTextureRect(tex, new Rect2(lp.X - w * 0.5f, top, w, bottom - top), false, l.Lit ? Colors.White : new Color(0.62f, 0.66f, 0.78f));
        }
        DrawRewards(c);
        DrawHidingPlaces(c);
        DrawDollOrBroom(c);
        DrawCritter(c, eyesOnly: false);
    }

    /// <summary>Redraws a piece of the painting on a grid whose inner points sway; the rim stays put, so no seam shows.</summary>
    private void Wobble(CanvasItem c, Texture2D bg, double cx, double cy, double halfW, double halfH, float amp, double speed, float vertical)
    {
        const int n = 7;
        var rr = RoomRect();
        var pts = new Vector2[(n + 1) * (n + 1)];
        var uvs = new Vector2[pts.Length];
        for (int j = 0; j <= n; j++)
        for (int i = 0; i <= n; i++)
        {
            double fx = i / (double)n * 2 - 1, fy = j / (double)n * 2 - 1;
            var p = P(cx + fx * halfW, cy + fy * halfH);
            float k = (float)((1 - fx * fx) * (1 - fy * fy));
            int id = j * (n + 1) + i;
            uvs[id] = new Vector2((p.X - rr.Position.X) / rr.Size.X, (p.Y - rr.Position.Y) / rr.Size.Y);
            pts[id] = p + new Vector2((float)Math.Sin(t * speed * 2.0 + fy * 2.2 + cx), (float)Math.Cos(t * speed * 2.7 + fx * 2.0) * 0.4f * vertical) * amp * k;
        }
        var quad = new Vector2[4];
        var quv = new Vector2[4];
        Color[] white = [Colors.White];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            int a = j * (n + 1) + i;
            int[] ids = [a, a + 1, a + n + 2, a + n + 1];
            for (int q = 0; q < 4; q++) { quad[q] = pts[ids[q]]; quv[q] = uvs[ids[q]]; }
            c.DrawPolygon(quad, white, quv, bg);
        }
    }

    private void DrawWalkway(CanvasItem c, bool snow)
    {
        var tex = art.Get("walkway");
        if (tex == null) return;
        float y = GroundY - 10f, h = 72f;
        float left = P(0, 0).X;
        for (float x = left; x < left + RoomPx; x += 512f)
            c.DrawTextureRectRegion(tex, new Rect2(x, y, Math.Min(512f, left + RoomPx - x), h), new Rect2(0, 0, Math.Min(512f, left + RoomPx - x), 72f));
        c.DrawRect(new Rect2(left, y + h, RoomPx, 14f), new Color(0, 0, 0, 0.35f), true);
        if (!snow) return;
        for (int i = 0; i < 24; i++)
            ManorUi.DrawGlow(c, new Vector2(left + 40f + i * 82f + (i * 37) % 31, y + 3f), 34f + (i * 13) % 26, 7f, new Color(0.93f, 0.97f, 1f, 0.9f));
    }

    private void DrawLink(CanvasItem c, ManorLinkState l)
    {
        int other = l.OtherRoom(roomId);
        bool open = sim.IsRoomOpenThisNight(other);
        double lx = l.EndpointX(roomId);
        var foot = P(lx, 0) + new Vector2(0, 4f);
        var part = art.PortalOf(l.Id, roomId);
        var origin = RoomRect().Position;

        // The openings themselves belong to the painting; only what moves is drawn here.
        void Leaf(float shut, Color tint)
        {
            if (part == null || shut <= 0.01f) return;
            var r = new Rect2(part.Rect.Position + origin, part.Rect.Size);
            if (part.Hinge == "up")
            {
                float h = r.Size.Y * shut;
                c.DrawTextureRectRegion(part.Tex, new Rect2(r.Position, new Vector2(r.Size.X, h)), new Rect2(0, part.Rect.Size.Y - h, r.Size.X, h), tint);
                return;
            }
            float hinge = part.Hinge == "r" ? r.Size.X : 0f;
            c.DrawSetTransform(new Vector2(r.Position.X + hinge, r.Position.Y), 0f, new Vector2(shut, 1f));
            c.DrawTextureRect(part.Tex, new Rect2(-hinge, 0, r.Size.X, r.Size.Y), false, tint);
            c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
        // Planks nailed across a way that stays closed tonight.
        void Boards()
        {
            if (art.Get("boards") is { } tex) c.DrawTextureRect(tex, new Rect2(foot.X - 104f, foot.Y - 218f, 208f, 166f), false);
            ManorUi.Lock(c, foot + new Vector2(0, -134f), 17f);
        }

        switch (l.Kind)
        {
            case "SideDoor":
            case "BackDoor":
            {
                float jig = l.SlamTimer > 0 ? (float)Math.Sin(t * 70.0) * 0.05f : 0f;
                float anim = !open ? 0f : (float)(l.DoorAnim * l.DoorAnim * (3 - 2 * l.DoorAnim));
                float shade = 1f - 0.45f * anim;
                if (part == null) { if (!open) Boards(); break; }
                Leaf(Math.Max(0.13f, 1f - 0.87f * anim + jig), open ? new Color(shade, shade, shade) : new Color(0.74f, 0.75f, 0.82f));
                if (!open) ManorUi.Lock(c, part.Rect.GetCenter() + origin + new Vector2(0, part.Rect.Size.Y * 0.12f), 19f);
                break;
            }
            case "Stairs":
                if (!open) Boards();
                break;
            case "BelfryGate":
                if (part == null) { if (!open) Boards(); break; }
                Leaf(1f - (float)(l.DoorAnim * 0.86), Colors.White);
                if (!open) ManorUi.Lock(c, part.Rect.GetCenter() + origin, 19f);
                break;
            case "Trapdoor":
            {
                if (!open) break;
                if (roomId == l.RoomA)
                {
                    var tex = art.Get(l.IsOpen ? "trapdoor_open" : "trapdoor");
                    if (tex != null) c.DrawTextureRect(tex, new Rect2(foot.X - 82f, foot.Y - 14f, 164f, 43f), false);
                }
                else if (l.IsOpen)
                {
                    // Rope ladder that comes down from the kitchen.
                    var rope = new Color(0.62f, 0.48f, 0.30f);
                    float sway = (float)Math.Sin(t * 1.1) * 5f;
                    for (int k = 0; k < 16; k++)
                    {
                        float y0 = foot.Y - 60f - k * 60f, s0 = sway * (1f - k / 16f), s1 = sway * (1f - (k + 1) / 16f);
                        c.DrawLine(new Vector2(foot.X - 22f + s0, y0), new Vector2(foot.X - 22f + s1, y0 - 60f), rope, 5f);
                        c.DrawLine(new Vector2(foot.X + 22f + s0, y0), new Vector2(foot.X + 22f + s1, y0 - 60f), rope, 5f);
                        c.DrawLine(new Vector2(foot.X - 26f + s0, y0 - 20f), new Vector2(foot.X + 26f + s0, y0 - 20f), new Color(0.44f, 0.30f, 0.18f), 8f);
                    }
                }
                break;
            }
            case "Dumbwaiter":
            {
                // Two lifts share the kitchen shaft: draw it once.
                if (sim.Links.First(k => k.Kind == "Dumbwaiter" && k.ConnectsRoom(roomId) && Math.Abs(k.EndpointX(roomId) - lx) < 0.1) != l) break;
                var shaft = art.Get("dumbwaiter");
                var car = art.Get("dumbwaiter_car");
                var r = new Rect2(foot.X - 76f, foot.Y - 279f, 152f, 279f);
                if (shaft != null) c.DrawTextureRect(shaft, r, false);
                float go = (float)Math.Clamp(sim.DumbwaiterRopeSwing / 1.6, 0.0, 1.0);
                float cy = r.Position.Y + 194f - 54f - (float)Math.Sin(go * Math.PI) * 74f;
                c.DrawLine(new Vector2(foot.X, r.Position.Y + 40f), new Vector2(foot.X + (float)Math.Sin(t * 14) * go * 3f, cy), new Color(0.74f, 0.62f, 0.42f), 4f);
                if (car != null) c.DrawTextureRect(car, new Rect2(foot.X - 43f, cy, 86f, 53f), false);
                break;
            }
            case "SecretPassage":
            {
                if (!open) break;
                if (l.IsOpen || sim.SlidingLinkId == l.Id)
                {
                    float k = l.IsOpen ? 1f : (float)l.SlideFraction;
                    if (part == null) break;
                    Leaf(k, new Color(1f, 1f, 1f, Math.Min(1f, k * 2f)));
                    var mid = part.Rect.GetCenter() + origin;
                    for (int i = 0; i < 3; i++)
                        ManorUi.DrawGlow(c, mid + new Vector2((float)Math.Sin(t * 0.8 + i * 2.1) * part.Rect.Size.X * 0.16f * k, (i - 1) * part.Rect.Size.Y * 0.2f), 34f * k, 34f, new Color(0.34f, 0.62f, 0.60f, 0.34f));
                }
                break;
            }
        }
    }

    private void DrawLever(CanvasItem c)
    {
        if (roomId != sim.Layout.BelfryLeverRoomId || !sim.IsRoomOpenThisNight(sim.Layout.BelfryGiftRoomId)) return;
        var p = P(sim.Layout.BelfryLeverX, 0);
        bool pulled = sim.BelfryLeverHeldTimer > 0.01 || sim.BelfryGateBolted;
        float a = pulled ? 0.62f : -0.62f;
        var tip = p + new Vector2((float)Math.Sin(a), -(float)Math.Cos(a)) * 96f + new Vector2(0, -16f);
        c.DrawLine(p + new Vector2(0, -16f), tip, new Color(0.10f, 0.08f, 0.07f), 13f);
        c.DrawLine(p + new Vector2(0, -16f), tip, new Color(0.72f, 0.56f, 0.28f), 8f);
        c.DrawCircle(tip, 14f, new Color(0.10f, 0.08f, 0.07f));
        c.DrawCircle(tip, 11f, pulled ? new Color(0.36f, 0.78f, 0.46f) : new Color(0.86f, 0.28f, 0.20f));
        ManorUi.Panel(c, new Rect2(p.X - 34f, p.Y - 30f, 68f, 32f), new Color(0.34f, 0.27f, 0.21f), new Color(0.09f, 0.07f, 0.06f), 8, 4);
    }

    private void DrawRewards(CanvasItem c)
    {
        if (roomId != sim.Layout.BelfryGiftRoomId) return;
        if (sim.BelfryTrapWaiting && art.Get("trap_bellnet") is { } trap)
        {
            var p = P(sim.Layout.BelfryRewardTrapX, 0.95 + Math.Sin(t * 2.0) * 0.08);
            c.DrawTextureRect(trap, new Rect2(p.X - 44f, p.Y - 44f, 88f, 88f), false);
        }
        if (art.Get("gift") is { } gift)
        {
            var foot = P(sim.Layout.BelfryGiftX, 0) + new Vector2(0, 6f);
            if (!sim.BelfryGiftOpened)
                ManorUi.DrawStanding(c, gift, foot, 112f, 0.5f, false, Colors.White, 0f, 1f + 0.03f * (float)Math.Sin(t * 5.0));
            else
            {
                // Opened: the box without its lid, and the lid with the bow leans against its side.
                const float s = 112f / 200f, lid = 93f;
                c.DrawTextureRectRegion(gift, new Rect2(foot.X - 100f * s, foot.Y - (200f - lid) * s, 200f * s, (200f - lid) * s), new Rect2(0, lid, 200f, 200f - lid));
                c.DrawRect(new Rect2(foot.X - 73f * s, foot.Y - (200f - lid) * s - 2f, 146f * s, 9f), new Color(1f, 0.86f, 0.50f));
                c.DrawSetTransform(foot + new Vector2(76f, -44f), 1.12f, Vector2.One);
                c.DrawTextureRectRegion(gift, new Rect2(-100f * s, -lid * s * 0.5f, 200f * s, lid * s), new Rect2(0, 0, 200f, lid));
                c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }
        }
    }

    private void DrawHidingPlaces(CanvasItem c)
    {
        bool hunt = sim.Outcome == VillaRoundOutcome.InProgress;
        foreach (var s in sim.Spots)
        {
            if (s.RoomId != roomId || !hunt) continue;
            var p = P(s.X, 0) + new Vector2(0, 5f);
            double d = Near(s.X);
            if (!s.HasTrap && sim.SettingTrapSpotId != s.Id)
            {
                // A faint ring on the floor marks every place where a ghost can hide and a trap can stand.
                float a = d < 2.8 ? 0.75f : 0.34f;
                c.DrawSetTransform(p, 0f, new Vector2(1f, 0.26f));
                for (int k = 0; k < 10; k++)
                    c.DrawArc(Vector2.Zero, 52f, k * 0.6283f + (float)t * 0.15f, k * 0.6283f + 0.36f + (float)t * 0.15f, 5, new Color(0.96f, 0.88f, 0.62f, a), 5f);
                c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }
            if (art.Get("trap_bellnet") is not { } trap) continue;
            float grow = s.HasTrap ? 1f : sim.SettingTrapSpotId == s.Id ? (float)Math.Clamp(sim.SettingTrapTimer / Math.Max(0.1, sim.Settings.TrapSetSec), 0.0, 1.0) : 0f;
            if (grow <= 0f) continue;
            // The net lies flat on the floor until something runs into it.
            c.DrawSetTransform(p + new Vector2(0, -6f), 0f, new Vector2(grow, grow * 0.34f));
            c.DrawTextureRect(trap, new Rect2(-78f, -78f, 156f, 156f), false);
            c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }

        foreach (var fp in sim.Footprints)
        {
            if (fp.RoomId != roomId || !sim.IsPointLitInRoom(roomId, fp.X, fp.Y)) continue;
            float a = (float)Math.Clamp(1.4 * (1.0 - fp.Age / fp.MaxAge), 0.0, 1.0);
            var p = P(fp.X, 0) + new Vector2(0, fp.IsLeft ? 4f : 16f);
            float dir = fp.DirX >= 0 ? 1f : -1f;
            var col = new Color(0.78f, 0.97f, 1f, a);
            // Small bare feet: heel, sole and five toes.
            float side = fp.IsLeft ? 1f : -1f; // the big toe is on the inner side
            c.DrawSetTransform(p, 0f, new Vector2(dir * 1.05f, 0.62f * side));
            c.DrawColoredPolygon(FootSole, col);
            for (int k = 0; k < 5; k++) c.DrawCircle(new Vector2(22f - k * k * 0.55f, 10f - k * 5.6f), 4.4f - k * 0.45f, col);
            c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }

    private static readonly Vector2[] FootSole =
    {
        new(-26, -4), new(-22, -9), new(-15, -9), new(-6, -6), new(3, -11), new(10, -12), new(14, -7), new(15, 2), new(14, 10),
        new(8, 13), new(0, 11), new(-8, 7), new(-16, 8), new(-23, 6), new(-26, 1)
    };

    /// <summary>An even but irregular number from 0 to 1 for flake or confetti i.</summary>
    internal static double Scatter(int i)
    {
        double v = Math.Sin(i * 12.9898 + 4.1) * 43758.5453;
        return v - Math.Floor(v);
    }

    private void DrawWindowWeather(CanvasItem c, ManorRoomDef room)
    {
        void Snow(double x0, double x1, double y0, double y1, int n, float r)
        {
            for (int i = 0; i < n; i++)
            {
                double fall = (t * (0.28 + (i % 4) * 0.05) + Scatter(i)) % 1.0;
                double x = x0 + (x1 - x0) * ((Scatter(i + 57) + 0.03 * Math.Sin(t * 0.8 + i)) % 1.0);
                c.DrawCircle(P(x, y1 + (y0 - y1) * fall), r + i % 3 * 0.6f, new Color(0.94f, 0.97f, 1f, 0.75f));
            }
        }
        switch (room.Key)
        {
            case "foyer": Snow(9.3, 13.0, 3.5, 9.0, 34, 1.8f); break;
            case "gallery": Snow(9.3, 11.1, 4.2, 7.6, 14, 1.5f); Snow(17.6, 19.3, 4.2, 7.6, 14, 1.5f); break;
            case "bedroom": Snow(8.2, 10.6, 4.6, 8.4, 18, 1.6f); break;
            case "clockloft": Snow(0.2, 27.8, 0.4, 14.0, 60, 2.2f); break;
            case "belfry": Snow(17.4, 26.2, 0.6, 14.0, 26, 1.8f); break;
            case "conservatory":
                for (int i = 0; i < 40; i++)
                {
                    double x = 1.0 + 26.0 * ((i * 0.6180) % 1.0), f = (t * (0.9 + (i % 5) * 0.08) + i * 0.377) % 1.0;
                    var a = P(x - f * 0.5, 14.0 - f * 8.0);
                    c.DrawLine(a, a + new Vector2(-4f, 20f), new Color(0.80f, 0.94f, 1f, 0.34f), 1.6f);
                }
                break;
        }
    }

    private static readonly Vector2[] TreeLights =
        [new(8.3f, 4.9f), new(7.9f, 4.2f), new(8.7f, 3.9f), new(7.7f, 3.3f), new(8.4f, 3.2f), new(9.0f, 2.9f), new(7.4f, 2.5f), new(8.1f, 2.3f), new(8.8f, 2.1f), new(9.3f, 2.2f), new(7.7f, 1.8f), new(8.5f, 1.6f)];
    private static readonly Color[] BulbColors = [new(1f, 0.82f, 0.34f), new(1f, 0.40f, 0.30f), new(0.48f, 0.84f, 1f), new(0.56f, 0.96f, 0.56f), new(1f, 0.66f, 0.90f)];

    private int TreeLightCount => Math.Clamp(sim.CaughtGhostCount * 2, 0, TreeLights.Length);

    private void DrawTree(CanvasItem c)
    {
        for (int i = 0; i < TreeLights.Length; i++)
        {
            var p = P(TreeLights[i].X, TreeLights[i].Y);
            bool on = i < TreeLightCount;
            c.DrawCircle(p, 6.5f, new Color(0.08f, 0.07f, 0.06f));
            c.DrawCircle(p, 5f, on ? BulbColors[i % 5] : new Color(0.34f, 0.32f, 0.36f));
        }
        if (sim.CaughtGhostCount >= sim.Layout.Nights.Length) ManorUi.Star(c, P(8.3, 5.75), 21f, new Color(1f, 0.86f, 0.36f));
        if (sim.FreeRoam && art.Get("gift") is { } gift)
            foreach (var (x, h, tint) in new[] { (6.7, 66f, new Color(0.55f, 0.9f, 1f)), (9.6, 84f, Colors.White), (10.6, 58f, new Color(0.7f, 1f, 0.6f)) })
                ManorUi.DrawStanding(c, gift, P(x, 0.35), h, 0.5f, false, tint);
    }

    // -------------------------------------------------------------------------
    // Layer 2: light map (drawn at a quarter of the size, then multiplied)
    // -------------------------------------------------------------------------

    private readonly record struct PaintedLight(float X, float Y, float R, Color C, bool Flicker);

    private static readonly Color Candle = new(0.62f, 0.44f, 0.22f), Fire = new(0.95f, 0.58f, 0.26f), Moon = new(0.30f, 0.40f, 0.56f);

    // Lights that the paintings show, in room units.
    private static readonly Dictionary<string, PaintedLight[]> Painted = new()
    {
        ["foyer"] = [new(11f, 6.4f, 6f, Moon, false), new(11f, 1.2f, 5f, Moon, false)],
        ["kitchen"] = [new(9.2f, 3.2f, 8f, Fire, true), new(20.2f, 5f, 3.6f, Candle, true), new(22.6f, 5f, 3.6f, Candle, true), new(3.2f, 6.6f, 3f, Moon, false), new(24.8f, 6.6f, 3f, Moon, false)],
        ["gallery"] = [new(4.1f, 5.9f, 3.6f, Candle, true), new(13.9f, 5.9f, 3.6f, Candle, true), new(23.9f, 5.9f, 3.6f, Candle, true), new(10.3f, 5f, 4.5f, Moon, false), new(18.6f, 5f, 4.5f, Moon, false)],
        ["library"] = [new(3.4f, 9.2f, 5f, Candle, true), new(24.4f, 9.2f, 5f, Candle, true), new(6.1f, 5.9f, 2.6f, Candle, true), new(9.7f, 5.7f, 2.6f, Candle, true), new(11.6f, 2.2f, 2.6f, Candle, true), new(16.3f, 5.5f, 2.6f, Candle, true), new(21.7f, 5.9f, 2.6f, Candle, true), new(14f, 6.5f, 6f, Moon, false)],
        ["conservatory"] = [new(9f, 11f, 9f, Moon, false), new(16f, 6f, 9f, Moon, false)],
        ["bedroom"] = [new(16.6f, 7.2f, 4.5f, Candle, true), new(9.4f, 5.6f, 5f, Moon, false)],
        ["cellar"] = [new(6.7f, 3.4f, 6.5f, Fire, true), new(21.8f, 3.2f, 6.5f, Fire, true), new(15.8f, 5f, 4f, Candle, true), new(11.8f, 0f, 2.6f, Candle, true), new(18.3f, 0f, 2.6f, Candle, true)],
        ["clockloft"] = [new(14f, 6.7f, 8.5f, new Color(0.40f, 0.50f, 0.62f), false), new(7.1f, 7.9f, 3.4f, Candle, true), new(20.7f, 7.9f, 3.4f, Candle, true)],
        ["belfry"] = [new(21.7f, 8.7f, 8f, new Color(0.42f, 0.44f, 0.62f), false), new(5.4f, 5.2f, 4.5f, Candle, true), new(14.5f, 5.2f, 4.5f, Candle, true)]
    };

    private float Flick(int seed) => 0.92f + 0.05f * (float)Math.Sin(t * 8.3 + seed * 1.7) + 0.04f * (float)Math.Sin(t * 19.1 + seed * 2.9);

    private static Color Times(Color c, float k) => new(c.R, c.G, c.B, c.A * k);

    private void DrawLight(CanvasItem c)
    {
        if (Painted.TryGetValue(sim.Rooms[roomId].Key, out var lights))
            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                ManorUi.DrawGlow(c, P(l.X, l.Y), l.R * Px, Times(l.C, l.Flicker ? Flick(i) : 1f));
            }

        foreach (var l in sim.Lamps)
        {
            if (l.RoomId != roomId || !l.Lit) continue;
            var p = P(l.X, l.Y - 0.6);
            ManorUi.DrawGlow(c, p, (float)sim.Settings.LampSafeRadius * Px * 1.5f, Times(new Color(0.80f, 0.60f, 0.34f), Flick(l.Id)));
        }

        foreach (var h in new[] { sim.Player1, sim.Player2 })
        {
            if (!Here(h)) continue;
            bool lighter = h == sim.Player1;
            var o = LanternPos(h);
            // At their own PC the second player needs light to see by; only the lighter child's lantern can be focused.
            if (lighter || sim.RemoteSecondPlayer && sim.Player2Active)
            {
                ManorUi.DrawGlow(c, o, (float)sim.Settings.WideGlowRadius * Px * 1.05f, Times(new Color(0.78f, 0.62f, 0.38f), Flick(50)));
                float range = (float)(h.BeamHeld ? sim.Settings.BeamRange * 1.12 : 7.0) * Px;
                float half = h.BeamHeld ? (float)sim.Settings.BeamHalfAngleRad : 0.36f;
                ManorUi.DrawCone(c, o, Aim(h), range, half, h.BeamHeld ? new Color(1f, 0.90f, 0.66f, 1f) : new Color(0.62f, 0.52f, 0.34f, 1f));
                if (h.BeamHeld) ManorUi.DrawCone(c, o, Aim(h), range, half, new Color(1f, 0.90f, 0.66f, 0.7f));
            }
            else ManorUi.DrawGlow(c, P(ChildX(h), 1.2), 2.6f * Px, new Color(0.34f, 0.34f, 0.36f));
        }

        if (GhostShown() && sim.GhostRoomId == roomId)
            ManorUi.DrawGlow(c, P(sim.GhostX, sim.GhostY), 4.2f * Px, sim.GhostPhase == VillaGhostPhase.Hunting ? new Color(0.70f, 0.20f, 0.20f) : new Color(0.30f, 0.56f, 0.72f));
        if (sim.HasTrapIn(roomId))
            foreach (var s in sim.Spots)
                if (s.RoomId == roomId && s.HasTrap) ManorUi.DrawGlow(c, P(s.X, 0.2), 2.4f * Px, new Color(0.60f, 0.46f, 0.18f));
        if (roomId == 0)
            for (int i = 0; i < TreeLightCount; i += 2)
                ManorUi.DrawGlow(c, P(TreeLights[i].X, TreeLights[i].Y), 2.2f * Px, Times(BulbColors[i % 5], 0.30f));
        if (roomId == sim.Layout.BelfryGiftRoomId)
            ManorUi.DrawGlow(c, P(sim.Layout.BelfryGiftX, 0.8), 3f * Px, new Color(0.70f, 0.56f, 0.28f));
    }

    // -------------------------------------------------------------------------
    // Layer 3: glowing air
    // -------------------------------------------------------------------------

    private void DrawGlows(CanvasItem c)
    {
        var room = sim.Rooms[roomId];
        if (Painted.TryGetValue(room.Key, out var lights))
            for (int i = 0; i < lights.Length; i++)
                if (lights[i].Flicker)
                    ManorUi.DrawGlow(c, P(lights[i].X, lights[i].Y), lights[i].R * Px * 0.42f, Times(lights[i].C, 0.26f * Flick(i)));

        foreach (var l in sim.Lamps)
        {
            if (l.RoomId != roomId || !l.Lit) continue;
            var p = P(l.X, l.Y) + new Vector2(0, -2f);
            ManorUi.DrawGlow(c, p, 130f, Times(new Color(1f, 0.68f, 0.28f), 0.30f * Flick(l.Id)));
            ManorUi.DrawGlow(c, p + new Vector2(0, 6f), 22f, new Color(1f, 0.86f, 0.54f, 0.50f));
        }

        if (Here(sim.Player1))
        {
            var o = LanternPos(sim.Player1);
            bool beam = sim.Player1.BeamHeld;
            float range = (float)(beam ? sim.Settings.BeamRange * 1.1 : 6.4) * Px;
            ManorUi.DrawCone(c, o, Aim(sim.Player1), range, beam ? (float)sim.Settings.BeamHalfAngleRad : 0.36f, new Color(1f, 0.82f, 0.50f, beam ? 0.30f : 0.10f));

            // Dust that dances in the light.
            float a = Aim(sim.Player1);
            for (int i = 0; i < 26; i++)
            {
                double f = (i * 0.6180 + t * 0.012 * (1 + i % 3)) % 1.0, side = Math.Sin(i * 2.4 + t * 0.23) * 0.24;
                float r = range * (0.12f + 0.75f * (float)f), ang = a + (float)side;
                float tw = 0.5f + 0.5f * (float)Math.Sin(t * 1.7 + i * 2.1);
                ManorUi.DrawGlow(c, o + new Vector2((float)Math.Cos(ang), -(float)Math.Sin(ang)) * r, 5f, new Color(1f, 0.92f, 0.70f, (beam ? 0.75f : 0.34f) * tw));
            }
        }

        // Sparks over the fires, steam over boilers and soup.
        if (room.Key == "kitchen") { Embers(c, 9.2, 2.9, 1.1); Steam(c, 8.0, 2.4, 0.5f); }
        if (room.Key == "cellar") { Embers(c, 6.7, 2.9, 0.8); Embers(c, 21.8, 2.7, 0.8); Steam(c, 8.4, 9.4, 1.2f); Steam(c, 24.2, 9.6, 1.2f); }
        if (room.Key == "belfry")
            for (int i = 0; i < 16; i++)
            {
                double x = 2 + 24 * ((i * 0.6180) % 1.0) + Math.Sin(t * 0.5 + i) * 0.8, y = 1.4 + (i * 0.377 % 1.0) * 4 + Math.Cos(t * 0.7 + i * 2) * 0.4;
                ManorUi.DrawGlow(c, P(x, y), 9f, new Color(1f, 0.86f, 0.40f, 0.35f + 0.35f * (float)Math.Sin(t * 1.9 + i * 1.3)));
            }
        if (room.HasChristmasTree)
            for (int i = 0; i < TreeLightCount; i++)
                ManorUi.DrawGlow(c, P(TreeLights[i].X, TreeLights[i].Y), 26f, Times(BulbColors[i % 5], 0.55f + 0.25f * (float)Math.Sin(t * 2.6 + i * 1.4)));

        // Armed traps shimmer; dots run from the hiding places that lead into them.
        if (sim.Outcome == VillaRoundOutcome.InProgress)
            foreach (var s in sim.Spots)
            {
                if (s.RoomId != roomId) continue;
                if (s.HasTrap) ManorUi.DrawGlow(c, P(s.X, 0.1), 96f, 34f, new Color(1f, 0.76f, 0.28f, 0.34f + 0.12f * (float)Math.Sin(t * 4.0)));
                bool preview = !s.HasTrap && sim.TrapsCarried > 0 && Near(s.X) < sim.Settings.InteractRange * 0.8 && sim.GhostPhase == VillaGhostPhase.Calm;
                if (s.HasTrap || preview) DrawFleePaths(c, s, preview ? 0.55f : 1f);
            }

        // Cold breath at furniture that the ghost has just touched.
        foreach (var s in sim.Spots)
        {
            if (s.RoomId != roomId || s.TraceTimer <= 0.01 || (sim.DollInLight && s.Id == sim.CurrentSpotId)) continue;
            float a = (float)Math.Clamp(s.TraceTimer / 1.6, 0.0, 1.0);
            for (int k = 0; k < 7; k++)
            {
                double f = (t * 0.42 + k / 7.0) % 1.0;
                ManorUi.DrawGlow(c, P(s.X + Math.Sin(t * 1.6 + k * 2.1) * 0.8, 0.5 + f * 2.8), 30f + 30f * (float)f, new Color(0.46f, 0.78f, 0.96f, 0.34f * a * (float)Math.Sin(f * Math.PI)));
            }
        }

        if (!sim.CollectedStars[roomId]) DrawStarGlow(c, room);
        if (roomId == sim.Layout.BelfryGiftRoomId)
        {
            if (sim.BelfryTrapWaiting) ManorUi.DrawGlow(c, P(sim.Layout.BelfryRewardTrapX, 0.95), 90f, new Color(1f, 0.74f, 0.28f, 0.40f));
            if (sim.BelfryGiftOpened) DrawGiftSparkle(c);
            DrawFireworks(c);
            if (!sim.BelfryGiftOpened) ManorUi.DrawGlow(c, P(sim.Layout.BelfryGiftX, 0.8), 130f, new Color(1f, 0.74f, 0.30f, 0.32f + 0.10f * (float)Math.Sin(t * 3.0)));
        }
        DrawBroomSparks(c);
        DrawCritter(c, eyesOnly: true);
    }

    private void Embers(CanvasItem c, double x, double y, double w)
    {
        for (int i = 0; i < 12; i++)
        {
            double f = (t * (0.32 + (i % 4) * 0.07) + i * 0.618) % 1.0;
            ManorUi.DrawGlow(c, P(x + Math.Sin(i * 2.3 + t * 1.3) * w * (0.4 + f), y + f * 2.6), 6f, new Color(1f, 0.56f, 0.18f, (float)(1 - f) * 0.9f));
        }
    }

    private void DrawGiftSparkle(CanvasItem c)
    {
        ManorUi.DrawGlow(c, P(sim.Layout.BelfryGiftX, 0.95), 110f, new Color(1f, 0.80f, 0.40f, 0.42f + 0.08f * (float)Math.Sin(t * 2.6)));
        for (int i = 0; i < 9; i++)
        {
            double f = (t * 0.32 + Scatter(i)) % 1.0;
            ManorUi.DrawGlow(c, P(sim.Layout.BelfryGiftX + (Scatter(i + 20) - 0.5) * (0.7 + f) + 0.12 * Math.Sin(t * 2 + i), 0.9 + f * 1.9), 7f, new Color(1f, 0.88f, 0.52f, 0.9f * (float)Math.Sin(f * Math.PI)));
        }
    }

    private static readonly Color[] RocketColors = [new(1f, 0.78f, 0.36f), new(0.52f, 0.86f, 1f), new(1f, 0.46f, 0.44f), new(0.60f, 1f, 0.62f), new(0.90f, 0.64f, 1f)];

    /// <summary>Rockets over the town, only inside the great arch, so that they stay behind its stones.</summary>
    private void DrawFireworks(CanvasItem c)
    {
        double age = sim.FireworksAge;
        if (age < 0) return;
        const float life = 2.1f;
        for (int k = Math.Max(0, (int)(age / 1.25) - 3); ManorSimulation.FireworkBurstAt(k) - 0.9 < age; k++)
        {
            float a = (float)(age - ManorSimulation.FireworkBurstAt(k));
            if (a > life) continue;
            var col = RocketColors[(k * 3 + (int)(Scatter(k) * 2)) % RocketColors.Length];
            // Most bursts stand between the moon and the roofs, where their colours show best.
            var at = PaintPx(1330f + 340f * (float)Scatter(k + 300), k % 4 == 3 ? 190f + 90f * (float)Scatter(k + 500) : 470f + 120f * (float)Scatter(k + 500));
            if (a < 0)
            {
                // The rocket climbs from behind the roofs.
                float up = 1f + a / 0.9f;
                var from = at + new Vector2(30f * ((float)Scatter(k + 70) - 0.5f), PaintPx(0, 800f).Y - at.Y);
                for (int j = 0; j < 6; j++) ManorUi.DrawGlow(c, from.Lerp(at, Math.Max(0, 1f - (1f - up) * (1f - up) - j * 0.02f)), 15f - 2f * j, col with { A = 0.7f - j * 0.11f });
                continue;
            }
            float size = 130f + 70f * (float)Scatter(k + 900), open = 1f - (float)Math.Exp(-a * 3.4), fade = (float)Math.Pow(1.0 - a / life, 1.4);
            if (a < 0.25f) ManorUi.DrawGlow(c, at, size * 1.5f, col with { A = 0.6f * (1f - a / 0.25f) });
            for (int i = 0; i < 54; i++)
            {
                // Two rings of sparks and a loose heart, each spark with a thin trail towards the middle.
                int ring = i < 26 ? 0 : i < 44 ? 1 : 2, n = ring == 0 ? 26 : ring == 1 ? 18 : 10;
                double ang = (i + 0.35 * Scatter(i + k * 7)) * Math.Tau / n + k + ring * 0.4;
                float far = (ring == 0 ? 0.92f : ring == 1 ? 0.62f : 0.30f) + 0.10f * (float)Scatter(i * 3 + k);
                var fall = new Vector2(0, 38f * a * a);
                var way = new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang)) * size * far;
                Vector2 q = at + way * open + fall, tail = at + way * open * (0.62f + 0.25f * Math.Min(1f, a)) + fall * 0.7f;
                if (!InArch(q) || !InArch(tail)) continue;
                float tw = a > 1.0f ? 0.5f + 0.5f * (float)Math.Sin(t * 26.0 + i * 1.9) : 1f;
                var spark = ring == 2 ? Colors.White.Lerp(col, 0.35f) : ring == 1 ? col.Lerp(RocketColors[(k + 2) % RocketColors.Length], 0.5f) : col;
                c.DrawLine(tail, q, spark with { A = 0.5f * fade }, 2f, true);
                ManorUi.DrawGlow(c, q, 9f, spark with { A = Math.Min(1f, 1.15f * fade) * tw });
            }
        }
    }

    /// <summary>A point of the 1920 pixel wide painting on this view.</summary>
    private Vector2 PaintPx(float x, float y) => new(P(x / Px, 0).X, y);

    private bool InArch(Vector2 q)
    {
        float x = q.X - P(0, 0).X, y = q.Y, corner = Math.Max(0f, 285f - y);
        return x > 1215f + corner * 0.50f && x < 1785f - corner * 0.36f && y < 760f;
    }

    private void Steam(CanvasItem c, double x, double y, float s)
    {
        for (int i = 0; i < 6; i++)
        {
            double f = (t * 0.22 + i / 6.0) % 1.0;
            ManorUi.DrawGlow(c, P(x + Math.Sin(t * 0.9 + i * 1.7) * 0.25 * s + f * 0.5 * s, y + f * 2.0 * s), (22f + 52f * (float)f) * s, new Color(0.70f, 0.66f, 0.62f, 0.13f * (float)Math.Sin(f * Math.PI)));
        }
    }

    private void DrawFleePaths(CanvasItem c, ManorSpotState trap, float strength)
    {
        foreach (int n in trap.Neighbors)
        {
            var nb = sim.Spots[n];
            Vector2 a, b = P(trap.X, 0.25);
            if (nb.RoomId == roomId) a = P(nb.X, 0.9);
            else
            {
                // The ghost comes through the door that leads to that room.
                var link = sim.Links.FirstOrDefault(l => l.GhostCanUse && l.ConnectsRoom(roomId) && l.ConnectsRoom(nb.RoomId) && sim.IsRoomOpenThisNight(nb.RoomId));
                if (link == null) continue;
                a = P(link.EndpointX(roomId), 0.9);
            }
            float len = a.DistanceTo(b);
            if (len < 90f) continue;
            var mid = (a + b) * 0.5f + new Vector2(0, -Math.Min(110f, len * 0.28f));
            int dots = Math.Max(5, (int)(len / 42f));
            for (int k = 0; k < dots; k++)
            {
                float f = (float)((k + t * 1.1) % dots / dots);
                var q = a.Lerp(mid, f).Lerp(mid.Lerp(b, f), f);
                ManorUi.DrawGlow(c, q, 10f, new Color(1f, 0.80f, 0.36f, 0.80f * strength * (float)Math.Sin(f * Math.PI)));
            }
        }
    }

    private void DrawStarGlow(CanvasItem c, ManorRoomDef room)
    {
        var p = P(room.StarX, room.StarY + Math.Sin(t * 1.8) * 0.12);
        ManorUi.DrawGlow(c, p, 70f, new Color(1f, 0.80f, 0.32f, 0.42f + 0.12f * (float)Math.Sin(t * 3.1)));
    }

    // -------------------------------------------------------------------------
    // Layer 4: children, ghost, star
    // -------------------------------------------------------------------------

    private static readonly Dictionary<string, (float Anchor, float HeadX, float LampX, float LampY)> Poses = new()
    {
        ["hero_lighter_idle"] = (0.52f, 0.47f, 0.90f, 0.46f),
        ["hero_lighter_run"] = (0.56f, 0.65f, 0.95f, 0.50f),
        ["hero_lighter_action"] = (0.54f, 0.68f, 0.97f, 0.45f),
        ["hero_tinkerer_idle"] = (0.45f, 0.34f, 0.80f, 0.36f),
        ["hero_tinkerer_run"] = (0.50f, 0.62f, 0.92f, 0.40f),
        ["hero_tinkerer_action"] = (0.42f, 0.32f, 0.84f, 0.32f)
    };

    private static string PoseOf(ManorChildState h, bool lighter)
    {
        string pose = Math.Abs(h.Vx) <= 0.5 && h.Grounded ? "idle" : !h.Grounded || Math.Sin(h.StepPhase) > 0 ? "run" : "action";
        return (lighter ? "hero_lighter_" : "hero_tinkerer_") + pose;
    }

    private Vector2 LanternPos(ManorChildState h)
    {
        bool lighter = h == sim.Player1;
        string key = PoseOf(h, lighter);
        var pose = Poses[key];
        var tex = art.Get(key);
        float w = tex == null ? 100f : HeroPx * tex.GetWidth() / tex.GetHeight();
        float dir = h.Facing >= 0 ? 1f : -1f;
        return P(ChildX(h), ChildY(h)) + new Vector2(dir * (pose.LampX - pose.Anchor) * w, -(1f - pose.LampY) * HeroPx - Bob(h));
    }

    private float Bob(ManorChildState h) =>
        h.CheerTimer > 0 && h.Grounded ? Math.Abs((float)Math.Sin(t * 8.0 + (h == sim.Player1 ? 0 : 1))) * 20f
        : Math.Abs(h.Vx) > 0.5 && h.Grounded ? Math.Abs((float)Math.Cos(h.StepPhase)) * 7f : 0f;

    private void DrawActors(CanvasItem c)
    {
        var room = sim.Rooms[roomId];
        if (!sim.CollectedStars[roomId])
            ManorUi.Star(c, P(room.StarX, room.StarY + Math.Sin(t * 1.8) * 0.12), 25f, new Color(1f, 0.86f, 0.34f), (float)Math.Sin(t * 1.3) * 0.2f);
        if (sim.FreeRoam && roomId == 0) DrawParty(c);

        DrawOrdinaryDoll(c);
        DrawTeaser(c);
        DrawPeek(c);
        DrawRope(c);
        DrawGhost(c);
        if (Here(sim.Player2)) DrawHero(c, sim.Player2, false);
        if (Here(sim.Player1)) DrawHero(c, sim.Player1, true);
    }

    private void DrawHero(CanvasItem c, ManorChildState h, bool lighter)
    {
        string key = PoseOf(h, lighter);
        var tex = art.Get(key) ?? art.Get(lighter ? "hero_lighter_idle" : "hero_tinkerer_idle");
        if (tex == null) return;
        var pose = Poses[key];
        var ground = P(ChildX(h), 0);
        var foot = P(ChildX(h), ChildY(h)) + new Vector2(0, 7f);
        float air = Math.Clamp((float)ChildY(h) / 2.5f, 0f, 1f);
        ManorUi.DrawGlow(c, ground + new Vector2(0, 8f), 62f * (1f - air * 0.4f), 15f, new Color(0.01f, 0.01f, 0.03f, 0.95f - air * 0.5f));

        bool moving = Math.Abs(h.Vx) > 0.5;
        float breathe = moving || !h.Grounded ? 1f : 1f + 0.012f * (float)Math.Sin(t * 2.4 + (lighter ? 0 : 1.3));
        float tilt = h.FrightPoseTimer > 0 ? (float)Math.Sin(t * 40.0) * 0.07f : h.Grounded ? 0f : -0.05f * h.Facing;
        // Children in the dark stay readable: only a light blue tint.
        var tint = h == sim.Player1 || sim.IsPointLitInRoom(roomId, h.X, h.Y + 1.0) || sim.FreeRoam ? Colors.White : new Color(0.74f, 0.78f, 0.92f);
        bool flip = h.Facing < 0;
        float bob = Bob(h);
        ManorUi.DrawStanding(c, tex, foot + new Vector2(0, -bob), HeroPx, pose.Anchor, flip, tint, tilt, breathe);

        if (sim.FunnyHatUnlocked)
        {
            float w = HeroPx * tex.GetWidth() / tex.GetHeight();
            float d = flip ? -1f : 1f;
            var head = foot + new Vector2(d * (pose.HeadX - pose.Anchor) * w, -bob - HeroPx * breathe + 15f);
            float wag = (float)Math.Sin(t * 4.5 + (lighter ? 0 : 1.7)) * 4f;
            var red = lighter ? new Color(0.80f, 0.15f, 0.17f) : new Color(0.16f, 0.46f, 0.28f);
            Vector2[] cone = [head + new Vector2(-24f, 0), head + new Vector2(-12f * d - 8f, -26f), head + new Vector2(-d * 26f + wag, -34f), head + new Vector2(24f, 0)];
            c.DrawColoredPolygon(cone, red);
            c.DrawPolyline(cone, new Color(0.14f, 0.05f, 0.05f), 2.5f, true);
            ManorUi.Panel(c, new Rect2(head.X - 28f, head.Y - 6f, 56f, 13f), new Color(0.98f, 0.96f, 0.92f), new Color(0.34f, 0.30f, 0.30f), 6, 2);
            c.DrawCircle(cone[2], 8f, new Color(0.34f, 0.30f, 0.30f));
            c.DrawCircle(cone[2], 6.5f, new Color(0.98f, 0.96f, 0.92f));
        }

        if (moving && h.Grounded && Math.Abs(Math.Sin(h.StepPhase)) > 0.8)
            ManorUi.DrawGlow(c, foot + new Vector2(-h.Facing * 34f, -6f), 22f, 12f, new Color(0.80f, 0.76f, 0.70f, 0.30f));
    }

    private void DrawGhost(CanvasItem c)
    {
        if (sim.GhostRoomId != roomId) return;
        var tex = art.Get("ghost_" + sim.CurrentNight.GhostKey) ?? art.Get("ghost_dustwick");
        if (tex == null) return;
        const float gh = 172f;
        float gw = gh * tex.GetWidth() / tex.GetHeight();
        void Sprite(Vector2 p, float s, float rot, Color tint, float sx = 1f)
        {
            c.DrawSetTransform(p, rot, new Vector2(s * sx, s));
            c.DrawTextureRect(tex, new Rect2(-gw * 0.5f, -gh * 0.54f, gw, gh), false, tint);
            c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }

        // Caught: the ghost spirals into the lantern.
        if (catchAge < 1.7 && !sim.FreeRoam)
        {
            var from = P(sim.GhostX, sim.GhostY);
            var to = Here(sim.Player1) ? LanternPos(sim.Player1) : from + new Vector2(0, -200f);
            float f = (float)Math.Clamp((catchAge - 0.35) / 1.2, 0.0, 1.0);
            f = f * f * (3f - 2f * f);
            var swirl = new Vector2((float)Math.Cos(catchAge * 9.0), (float)Math.Sin(catchAge * 9.0)) * 90f * (float)Math.Sin(f * Math.PI);
            Sprite(from.Lerp(to, f) + swirl, Math.Max(0.02f, 1f - f), f * 9f, Colors.White);
            return;
        }
        if (!GhostShown()) return;

        var gp = P(sim.PrevGhostX + (sim.GhostX - sim.PrevGhostX) * alpha, sim.PrevGhostY + (sim.GhostY - sim.PrevGhostY) * alpha);
        bool hunting = sim.GhostPhase == VillaGhostPhase.Hunting, trapped = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar;
        for (int i = 0; i < trail.Count; i++)
        {
            float k = 1f - (float)((t - trail[i].T) / 0.40);
            Sprite(trail[i].P, 0.92f, 0f, new Color(0.6f, 0.9f, 1f, 0.28f * k));
        }
        float a = sim.GhostPhase == VillaGhostPhase.Calm ? (float)Math.Clamp(sim.GhostRevealFlashTimer * 1.5, 0.0, 0.9) : 0.96f;
        float pull = sim.TugLungeState == 2 ? sim.TugLungeDir * 0.24f : sim.TugLungeState == 1 ? (float)Math.Sin(t * 24.0) * 0.07f : (float)Math.Sin(t * 3.4) * 0.06f;
        var bob = new Vector2(trapped && sim.TugLungeState == 1 ? (float)Math.Sin(t * 30.0) * 4f : 0f, (float)Math.Sin(t * 4.2) * 8f);
        float pop = snapAge < 0.35 ? 1f + 0.35f * (float)Math.Sin(snapAge / 0.35 * Math.PI) : 1f;
        Sprite(gp + bob, pop, pull, hunting ? new Color(1f, 0.66f, 0.62f, a) : new Color(1f, 1f, 1f, a), sim.TugLungeState == 2 ? 1.12f : 1f);

        if (trapped && art.Get("trap_bellnet") is { } net)
        {
            // The bell net flies up from the floor and closes around the ghost.
            float close = (float)Math.Clamp(snapAge / 0.22, 0.0, 1.0);
            float r = 190f - 84f * close + 5f * (float)Math.Sin(t * 9.0);
            c.DrawSetTransform(gp + bob * 0.6f, (float)t * 0.35f + (float)Math.Sin(t * 26.0) * (sim.TugLungeState > 0 ? 0.05f : 0.015f), new Vector2(1f, 0.35f + 0.65f * close));
            c.DrawTextureRect(net, new Rect2(-r, -r, r * 2f, r * 2f), false, new Color(1f, 0.94f, 0.82f, 0.62f));
            c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }

    private const float DollHeight = 196f;

    /// <summary>In the light she is a doll that sits on the furniture; afterwards only her broom floats there and points the way.</summary>
    private void DrawDollOrBroom(CanvasItem c)
    {
        if (!sim.GhostIsDoll) return;
        if (sim.DollInLight && sim.GhostRoomId == roomId && art.Get("witch_doll") is { } doll)
        {
            var s = sim.Spots[sim.CurrentSpotId];
            var p = P(s.PerchX, s.PerchY);
            float w = DollHeight * doll.GetWidth() / doll.GetHeight();
            ManorUi.DrawGlow(c, p + new Vector2(0, 4f), w * 0.52f, 15f, new Color(0, 0, 0, 0.55f));
            c.DrawTextureRect(doll, new Rect2(p.X - w * 0.5f, p.Y - DollHeight * 0.93f, w, DollHeight), false);
        }
        if (BroomHere() is { } b) DrawBroom(c, b.At, b.Dir, Colors.White);
    }

    private void DrawBroom(CanvasItem c, Vector2 at, Vector2 dir, Color tint)
    {
        if (art.Get("witch_broom") is not { } broom) return;
        const float len = 190f;
        float h = len * broom.GetHeight() / broom.GetWidth();
        c.DrawSetTransform(at, dir.Angle() + 0.05f * (float)Math.Sin(t * 2.3), new Vector2(1f, dir.X < 0 ? -1f : 1f));
        c.DrawTextureRect(broom, new Rect2(-len * 0.5f, -h * 0.5f, len, h), false, tint with { A = tint.A * (float)Math.Clamp(sim.BroomAge * 4.0, 0, 1) });
        c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private (Vector2 At, Vector2 Dir)? BroomHere()
    {
        if (!sim.GhostIsDoll || sim.BroomSpotId < 0 || sim.Outcome != VillaRoundOutcome.InProgress) return null;
        var s = sim.Spots[sim.BroomSpotId];
        if (s.RoomId != roomId) return null;
        var dir = new Vector2(sim.BroomDirX, -sim.BroomDirY);
        return (P(s.PerchX, s.PerchY + 1.1) + dir * (10f * (float)Math.Sin(t * 3.1)) + new Vector2(0, 5f * (float)Math.Sin(t * 1.9)), dir);
    }

    /// <summary>Sparks run from the tip of the broomstick, so that it is found in a dark room, too.</summary>
    private void DrawBroomSparks(CanvasItem c)
    {
        if (BroomHere() is not { } b) return;
        float fade = (float)Math.Clamp(1.25 - sim.BroomAge / 40.0, 0.35, 1.0);
        DrawBroom(c, b.At, b.Dir, new Color(1f, 0.90f, 1f, 0.50f)); // it shimmers in the dark
        ManorUi.DrawGlow(c, b.At, 120f, new Color(0.62f, 0.36f, 0.92f, 0.34f * fade));
        for (int i = 0; i < 12; i++)
        {
            float f = (float)((t * 0.55 + i / 12.0) % 1.0);
            var q = b.At + b.Dir * (92f + 150f * f) + b.Dir.Orthogonal() * (14f * f * (float)Math.Sin(i * 2.4 + t * 2.0));
            ManorUi.DrawGlow(c, q, 13f - 5f * f, (i % 3 == 0 ? new Color(1f, 0.86f, 0.48f) : new Color(0.84f, 0.56f, 1f)) with { A = 0.95f * fade * (float)Math.Sin(f * Math.PI) });
        }
    }

    /// <summary>A pale, small ghost leans out of the doorway while he looks who is there.</summary>
    private void DrawPeek(CanvasItem c)
    {
        if (sim.GhostPeekRoomId != roomId || art.Get("ghost_" + sim.CurrentNight.GhostKey) is not { } tex) return;
        float inward = sim.GhostPeekX < sim.Layout.RoomWidth * 0.5 ? 1f : -1f;
        var p = P(sim.GhostPeekX, 1.9) + new Vector2(inward * (6f + 10f * (float)Math.Sin(t * 2.6)), (float)Math.Sin(t * 3.7) * 5f);
        const float h = 118f;
        float w = h * tex.GetWidth() / tex.GetHeight();
        ManorUi.DrawGlow(c, p, 92f, new Color(0.42f, 0.74f, 0.92f, 0.30f));
        c.DrawSetTransform(p, inward * (0.16f + 0.06f * (float)Math.Sin(t * 2.6)), Vector2.One);
        c.DrawTextureRect(tex, new Rect2(-w * 0.5f, -h * 0.5f, w, h), false, new Color(0.86f, 0.96f, 1f, 0.62f + 0.10f * (float)Math.Sin(t * 5.1)));
        c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private Vector2[]? RopePoints()
    {
        if (sim.GhostPhase != VillaGhostPhase.TrappedTugOfWar || sim.GhostRoomId != roomId || !Here(sim.Player1) || !sim.TugEngaged || !sim.GhostInBeam) return null;
        var a = LanternPos(sim.Player1);
        var b = P(sim.GhostX, sim.GhostY);
        float amp = sim.TugLungeState == 2 ? 16f : sim.TugLungeState == 1 ? 10f : 6f;
        var n = (b - a).Normalized().Orthogonal();
        var pts = new Vector2[26];
        for (int i = 0; i < pts.Length; i++)
        {
            float f = i / (pts.Length - 1f);
            pts[i] = a.Lerp(b, f) + n * (float)Math.Sin(f * 15.0 - t * 16.0) * amp * (float)Math.Sin(f * Math.PI);
        }
        return pts;
    }

    private void DrawRope(CanvasItem c)
    {
        if (RopePoints() is not { } pts) return;
        c.DrawPolyline(pts, new Color(1f, 0.70f, 0.22f, 0.85f), 9f, true);
        c.DrawPolyline(pts, new Color(1f, 0.98f, 0.84f), 4f, true);
    }

    private void DrawParty(CanvasItem c)
    {
        string[] keys = ["dustwick", "clatterkin", "frostbell", "emberwisp", "hushmire", "witch"];
        for (int i = 0; i < keys.Length; i++)
        {
            if (art.Get("ghost_" + keys[i]) is not { } tex) continue;
            double ph = t * 0.55 + i * Math.PI * 2 / keys.Length;
            var p = P(13.6 + Math.Cos(ph) * 8.6, 5.4 + Math.Sin(ph) * 1.6 + Math.Sin(t * 3 + i) * 0.2);
            float s = 0.86f + 0.18f * (float)-Math.Sin(ph);
            float w = 150f * tex.GetWidth() / tex.GetHeight();
            c.DrawSetTransform(p, (float)Math.Sin(t * 2.4 + i) * 0.16f, new Vector2(s, s));
            c.DrawTextureRect(tex, new Rect2(-w * 0.5f, -80f, w, 150f), false);
            c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
        for (int i = 0; i < 70; i++)
        {
            double f = (t * (0.10 + i % 5 * 0.02) + Scatter(i)) % 1.0;
            var p = P(28.0 * Scatter(i + 57) + Math.Sin(t + i) * 0.4, 14.0 * (1 - f));
            c.DrawSetTransform(p, (float)(t * 2 + i), new Vector2(1f, (float)Math.Abs(Math.Sin(t * 3 + i)) * 0.8f + 0.2f));
            c.DrawRect(new Rect2(-6f, -4f, 12f, 8f), BulbColors[i % 5], true);
            c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }

    private void DrawCritter(CanvasItem c, bool eyesOnly)
    {
        if (sim.ActiveCritterKind <= 0 || sim.CritterRoomId != roomId) return;
        float d = sim.CritterDir >= 0 ? 1f : -1f;
        var fur = new Color(0.10f, 0.10f, 0.15f);
        var p = P(sim.CritterX, 0) + new Vector2(0, 4f);
        if (sim.ActiveCritterKind == 1)
        {
            float s = (float)Math.Sin(t * 9.0);
            if (eyesOnly) { ManorUi.DrawGlow(c, p + new Vector2(d * 41f, -45f), 15f, new Color(1f, 0.80f, 0.24f, 0.9f)); return; }
            for (int k = 0; k < 4; k++) c.DrawLine(p + new Vector2((-22f + k * 15f) * d, -24f), p + new Vector2((-22f + k * 15f + (k % 2 == 0 ? s : -s) * 8f) * d, 0), fur, 6f);
            c.DrawSetTransform(p + new Vector2(0, -30f), 0f, new Vector2(1f, 0.46f)); c.DrawCircle(Vector2.Zero, 34f, fur); c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            c.DrawPolyline([p + new Vector2(-30f * d, -34f), p + new Vector2(-48f * d, -50f), p + new Vector2(-50f * d, -72f + s * 5f), p + new Vector2(-40f * d, -82f + s * 7f)], fur, 7f, true);
            var h = p + new Vector2(36f * d, -45f);
            c.DrawCircle(h, 15f, fur);
            c.DrawColoredPolygon([h + new Vector2(-13f, -7f), h + new Vector2(-10f, -25f), h + new Vector2(-1f, -13f)], fur);
            c.DrawColoredPolygon([h + new Vector2(13f, -7f), h + new Vector2(10f, -25f), h + new Vector2(1f, -13f)], fur);
            c.DrawCircle(h + new Vector2(d * 3f - 5f, -1f), 3f, new Color(1f, 0.84f, 0.30f));
            c.DrawCircle(h + new Vector2(d * 3f + 5f, -1f), 3f, new Color(1f, 0.84f, 0.30f));
        }
        else if (sim.ActiveCritterKind == 2)
        {
            if (eyesOnly) return;
            var grey = new Color(0.52f, 0.48f, 0.50f);
            float hop = Math.Abs((float)Math.Sin(t * 16.0)) * 4f;
            p += new Vector2(0, -hop);
            c.DrawPolyline([p + new Vector2(-14f * d, -6f), p + new Vector2(-28f * d, -8f), p + new Vector2(-40f * d, -3f + hop)], new Color(0.80f, 0.60f, 0.62f), 2.5f, true);
            c.DrawSetTransform(p + new Vector2(0, -9f), 0f, new Vector2(1f, 0.6f)); c.DrawCircle(Vector2.Zero, 15f, grey); c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            c.DrawCircle(p + new Vector2(13f * d, -11f), 8f, grey);
            c.DrawCircle(p + new Vector2(9f * d, -19f), 5f, new Color(0.80f, 0.64f, 0.66f));
            c.DrawCircle(p + new Vector2(16f * d, -12f), 1.8f, Colors.Black);
        }
        else
        {
            float flap = (float)Math.Sin(t * 10.0);
            var o = P(sim.CritterX, 8.6 + Math.Sin(t * 1.6) * 0.4);
            if (eyesOnly) { ManorUi.DrawGlow(c, o + new Vector2(0, -8f), 24f, new Color(1f, 0.76f, 0.24f, 0.5f)); return; }
            var brown = new Color(0.46f, 0.34f, 0.24f);
            c.DrawColoredPolygon([o, o + new Vector2(-54f, -26f * flap - 8f), o + new Vector2(-34f, 14f)], new Color(0.34f, 0.25f, 0.18f));
            c.DrawColoredPolygon([o, o + new Vector2(54f, -26f * flap - 8f), o + new Vector2(34f, 14f)], new Color(0.34f, 0.25f, 0.18f));
            c.DrawSetTransform(o, 0f, new Vector2(0.75f, 1f)); c.DrawCircle(Vector2.Zero, 24f, brown); c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            foreach (float e in new[] { -7f, 7f })
            {
                c.DrawCircle(o + new Vector2(e, -9f), 7f, new Color(0.98f, 0.90f, 0.66f));
                c.DrawCircle(o + new Vector2(e, -9f), 3.2f, Colors.Black);
            }
            c.DrawColoredPolygon([o + new Vector2(-3f, -4f), o + new Vector2(3f, -4f), o + new Vector2(0, 4f)], new Color(0.94f, 0.66f, 0.24f));
        }
    }

    // -------------------------------------------------------------------------
    // Layer 5: glow in front of the children
    // -------------------------------------------------------------------------

    private void DrawFrontGlows(CanvasItem c)
    {
        if (Here(sim.Player1))
        {
            var o = LanternPos(sim.Player1);
            float boost = catchAge is > 1.4 and < 2.6 ? 2.4f : sim.Player1.BeamHeld ? 1.35f : 1f;
            ManorUi.DrawGlow(c, o, 62f * boost, Times(new Color(1f, 0.74f, 0.34f), 0.60f * Flick(50)));
            ManorUi.DrawGlow(c, o, 22f * boost, new Color(1f, 0.94f, 0.72f, 0.75f));
        }
        if (GhostShown() && sim.GhostRoomId == roomId)
        {
            var gp = P(sim.GhostX, sim.GhostY);
            ManorUi.DrawGlow(c, gp, 150f, sim.GhostPhase == VillaGhostPhase.Hunting ? new Color(0.90f, 0.20f, 0.18f, 0.40f) : new Color(0.32f, 0.68f, 0.90f, 0.34f));
        }
        if (RopePoints() is { } pts)
            foreach (var q in pts) ManorUi.DrawGlow(c, q, 24f, new Color(1f, 0.66f, 0.24f, 0.34f));

        void Burst(Vector2 at, double age, double life, Color col, int n, float reach)
        {
            if (age < 0 || age >= life) return;
            float f = (float)(age / life);
            ManorUi.DrawGlow(c, at, 60f + reach * 0.8f * f, Times(col, 0.7f * (1f - f)));
            for (int i = 0; i < n; i++)
            {
                float ang = i * 6.2832f / n + (i % 3) * 0.2f;
                float r = reach * (1f - (1f - f) * (1f - f)) * (0.6f + 0.4f * ((i * 7) % 5) / 4f);
                ManorUi.DrawGlow(c, at + new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang)) * r + new Vector2(0, 60f * f * f), 13f * (1f - f) + 3f, Times(new Color(1f, 0.92f, 0.60f), 1f - f));
            }
        }
        if (sim.GhostRoomId == roomId)
        {
            var gp = P(sim.GhostX, sim.GhostY);
            Burst(gp, snapAge, 0.8, new Color(1f, 0.80f, 0.34f), 20, 230f);
            Burst(gp, slipAge, 0.7, new Color(0.50f, 0.86f, 1f), 16, 200f);
            if (Here(sim.Player1)) Burst(LanternPos(sim.Player1), catchAge - 1.5, 1.0, new Color(1f, 0.86f, 0.44f), 26, 280f);
        }
        if (sim.SparkBurstTimer > 0.01 && sim.SparkBurstRoomId == roomId && snapAge > 1.0 && slipAge > 1.0 && catchAge > 3.0)
            Burst(P(sim.SparkBurstX, sim.SparkBurstY), 0.75 - sim.SparkBurstTimer, 0.75, new Color(1f, 0.84f, 0.40f), 14, 130f);
    }

    // -------------------------------------------------------------------------
    // Layer 6: signs, key hints, bubbles
    // -------------------------------------------------------------------------

    private readonly List<Rect2> bubbles = new();

    private void DrawHints(CanvasItem c)
    {
        bubbles.Clear();
        double fade = focus.RoomFadeTimer / Math.Max(0.05, sim.Settings.RoomFadeSec);
        if (ShowHints)
        {
            DrawSigns(c);
            if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar) DrawTug(c);
            bool both = Here(sim.Player1) && Here(sim.Player2) && sim.Player2Active;
            if (LocalPlayer != 0)
            {
                // Each PC shows only the keys of its own player, and both use the same ones.
                var me = LocalPlayer == 2 ? sim.Player2 : sim.Player1;
                if (Here(me)) DrawPrompts(c, me, false, 0);
            }
            else
            {
                if (Here(sim.Player1)) DrawPrompts(c, sim.Player1, false, 0);
                if (Here(sim.Player2) && sim.Player2Active) DrawPrompts(c, sim.Player2, true, both ? 1 : 0);
            }
            if (both)
            {
                HeadTag(c, sim.Player1, "1", new Color(0.94f, 0.66f, 0.24f));
                HeadTag(c, sim.Player2, "2", new Color(0.34f, 0.66f, 0.62f));
            }
            DrawInstruments(c);
            DrawSpeech(c);
            DrawToy(c);
        }
        if (fade > 0.001)
        {
            float a = (float)Math.Clamp(fade, 0.0, 1.0);
            c.DrawRect(new Rect2(-20f, -20f, Size.X + 40f, Size.Y + 40f), new Color(0.015f, 0.018f, 0.035f, a * a * (3f - 2f * a)), true);
        }
    }

    private void HeadTag(CanvasItem c, ManorChildState h, string n, Color col)
    {
        var p = P(ChildX(h), ChildY(h)) + new Vector2(0, -HeroPx - (sim.FunnyHatUnlocked ? 58f : 26f));
        c.DrawCircle(p, 15f, new Color(0.06f, 0.06f, 0.10f, 0.9f));
        c.DrawCircle(p, 12.5f, col);
        ManorUi.Text(c, p + new Vector2(0, 7f), n, 19, new Color(0.08f, 0.06f, 0.05f), centered: true);
    }

    /// <summary>Wooden signs over doors and stairs: where does it go? They fade in when a child comes near.</summary>
    private void DrawSigns(CanvasItem c)
    {
        if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar) return;
        foreach (var l in sim.Links)
        {
            if (!l.ConnectsRoom(roomId)) continue;
            int other = l.OtherRoom(roomId);
            bool open = sim.IsRoomOpenThisNight(other);
            if (l.Kind == "SecretPassage" && !l.IsOpen) continue;
            if (l.Kind == "Trapdoor" && (!open || !l.IsOpen)) continue;
            if (l.Kind == "Dumbwaiter") continue; // the key hints name both directions
            double x = l.EndpointX(roomId);
            const float a = 1f; // always there: children look for the way at a glance
            bool up = sim.Rooms[other].FloorLevel > sim.Rooms[roomId].FloorLevel;
            var top = art.SignOf(l.Id, roomId) is { } at ? RoomRect().Position + at
                : P(x, 0) + new Vector2(0, l.Kind == "Trapdoor" && roomId == l.RoomA ? -150f : -262f);

            if (top.X < -30f || top.X > Size.X + 30f) continue; // half of a split screen shows only its own part of the room

            if (l.Kind == "Stairs" && open)
            {
                float b = (float)Math.Sin(t * 3.0) * 4f;
                var q = new Vector2(top.X, top.Y + 50f + b);
                ManorUi.Arrow(c, q + new Vector2(0, 2f), up ? Vector2.Up : Vector2.Down, 17f, new Color(0.05f, 0.04f, 0.04f, 0.65f));
                ManorUi.Arrow(c, q, up ? Vector2.Up : Vector2.Down, 13f, new Color(1f, 0.86f, 0.48f, 0.45f + 0.55f * a));
            }
            string text = open ? sim.Rooms[other].NameDe : "Heute zu";
            const int size = 36;
            float w = ManorUi.Width(ManorUi.Title, text, size) + 66f;
            float cx = KeepIn(top.X, w);
            var r = new Rect2(cx - w * 0.5f, top.Y - 25f, w, 50f);
            foreach (float s in new[] { -1f, 1f })
            {
                // Two short chains hold the board.
                float hx = cx + s * (w * 0.5f - 34f);
                c.DrawLine(new Vector2(hx, r.Position.Y - 20f), new Vector2(hx, r.Position.Y + 6f), new Color(0.07f, 0.06f, 0.07f, a), 5f);
                c.DrawLine(new Vector2(hx, r.Position.Y - 20f), new Vector2(hx, r.Position.Y + 6f), new Color(0.46f, 0.42f, 0.40f, a), 2f);
            }
            ManorUi.Board(c, r, "sign", open ? new Color(1f, 1f, 1f, a) : new Color(0.62f, 0.64f, 0.76f, a));
            ManorUi.Text(c, new Vector2(cx, top.Y + size * 0.34f), text, size, new Color(1f, 0.96f, 0.82f, a), centered: true, font: ManorUi.Title, outline: true);
        }
    }

    private static string KeyName(ManorPromptKey k, bool p2) => k switch
    {
        ManorPromptKey.Use => p2 ? "Enter" : "E",
        ManorPromptKey.Up => p2 ? "↑" : "W",
        ManorPromptKey.Down => p2 ? "↓" : "S",
        ManorPromptKey.Trap => p2 ? "N" : "T",
        _ => "?"
    };

    private void DrawPrompts(CanvasItem c, ManorChildState h, bool p2, int row)
    {
        if (sim.Outcome != VillaRoundOutcome.InProgress && !sim.FreeRoam) return;
        var list = sim.BuildPrompts(h);
        if (list.Count == 0) return;
        const int size = 22;
        var parts = list.Select(p => sim.TapWords && !p2 ? p.TextDe : $"[{KeyName(p.Key, p2)}] {p.TextDe}").ToArray();
        float w = parts.Sum(s => ManorUi.RichWidth(s, size)) + (parts.Length - 1) * 26f + 72f;
        float x = KeepIn(P(ChildX(h), 0).X, w);
        // Below the floor line, so that the hints never cover a child. The second player's row sits under the first.
        float y = GroundY + (sim.Player2Active && !sim.IsSplitScreen && LocalPlayer == 0 ? 36f : 47f) + row * 49f;
        ManorUi.Board(c, new Rect2(x - w * 0.5f, y - 26f, w, 52f), "sign_dark", p2 ? new Color(0.74f, 1.12f, 1.10f) : Colors.White);
        float cx = x - w * 0.5f + 36f;
        foreach (string s in parts)
        {
            ManorUi.Rich(c, new Vector2(cx, y), s, size, ManorUi.Cream);
            cx += ManorUi.RichWidth(s, size) + 26f;
        }
    }

    private void DrawTug(CanvasItem c)
    {
        if (sim.GhostRoomId != roomId) return;
        var gp = P(sim.GhostX, sim.GhostY);
        float f = (float)Math.Clamp(sim.TugProgressSec / Math.Max(0.1, sim.TugDurationSec), 0.0, 1.0);
        var m = gp + new Vector2(0, -8f);
        c.DrawArc(m, 122f, 0, 6.2832f, 64, new Color(0.05f, 0.05f, 0.10f, 0.70f), 15f, true);
        if (f > 0.005f) c.DrawArc(m, 122f, -1.5708f, -1.5708f + 6.2832f * f, 64, new Color(1f, 0.80f, 0.32f), 10f, true);

        string cue; Color col;
        if (LocalPlayer == 2) { if (Here(sim.Player2)) Bubble(c, m + new Vector2(0, -168f), sim.GhostInBeam ? "Der andere hält ihn fest!" : "Der andere muss ihn anleuchten!", 26, new Color(0.70f, 0.94f, 0.66f), null); return; }
        if (!Here(sim.Player1)) return;
        if (!sim.GhostInBeam) (cue, col) = (sim.TapWords ? "Finger auf den Geist halten" : "[Linksklick] halten und auf den Geist zielen", new Color(1f, 0.56f, 0.40f));
        else if (sim.TugLungeState >= 1 && !sim.TapWords) (cue, col) = (sim.TugLungeDir > 0 ? sim.ForGhost("Er zieht nach rechts! Halte [A]") : sim.ForGhost("Er zieht nach links! Halte [D]"), new Color(1f, 0.84f, 0.36f));
        else (cue, col) = ("Festhalten!", new Color(0.70f, 0.94f, 0.66f));
        Bubble(c, m + new Vector2(0, -168f), cue, 26, col, null);
        if (sim.HoldsNeeded > 1)
            for (int i = 0; i < sim.HoldsNeeded; i++)
            {
                var q = m + new Vector2((i - (sim.HoldsNeeded - 1) * 0.5f) * 34f, 150f);
                ManorUi.Star(c, q, 14f, i < sim.HoldsDone ? new Color(1f, 0.84f, 0.34f) : new Color(0.24f, 0.25f, 0.34f));
            }
    }

    private void DrawInstruments(CanvasItem c)
    {
        if (sim.FreeRoam || sim.Outcome != VillaRoundOutcome.InProgress) return;
        // on the other screen the number stays with whoever measures
        if (LocalPlayer == 2 && Here(sim.Player1) && sim.Player1.InstrumentHeld)
            Bubble(c, P(ChildX(sim.Player1), ChildY(sim.Player1)) + new Vector2(0, -HeroPx - 52f), "misst …", 22, new Color(0.80f, 0.84f, 0.92f), null);
        if (LocalPlayer != 2 && Here(sim.Player1) && sim.Player1.InstrumentHeld)
        {
            int step = Math.Clamp(sim.ThermometerStep, 0, 3);
            string word = step switch { 3 => "Eiskalt!", 2 => "Kalt", 1 => "Kühl", _ => "Warm" };
            Color[] cols = [new(1f, 0.62f, 0.34f), new(0.74f, 0.84f, 0.88f), new(0.52f, 0.80f, 1f), new(0.42f, 0.94f, 1f)];
            var at = P(ChildX(sim.Player1), ChildY(sim.Player1)) + new Vector2(0, -HeroPx - 52f);
            Bubble(c, at, word, 25, cols[step], (cc, p) =>
            {
                // A thermometer whose column sinks as it gets colder.
                float jit = step >= 2 ? (float)Math.Sin(t * 30.0) * 1.5f : 0f;
                p.X += jit;
                ManorUi.Panel(cc, new Rect2(p.X - 7f, p.Y - 21f, 14f, 36f), new Color(0.96f, 0.96f, 0.98f), new Color(0.12f, 0.12f, 0.18f), 7, 2);
                float h = 26f - step * 7f;
                cc.DrawRect(new Rect2(p.X - 3f, p.Y + 12f - h, 6f, h), cols[step], true);
                cc.DrawCircle(p + new Vector2(0, 15f), 10f, new Color(0.12f, 0.12f, 0.18f));
                cc.DrawCircle(p + new Vector2(0, 15f), 7.6f, cols[step]);
            });
            if (step >= 2)
            {
                float puff = (float)(t * 0.7 % 1.0);
                var mouth = P(ChildX(sim.Player1), ChildY(sim.Player1)) + new Vector2(sim.Player1.Facing * (34f + puff * 40f), -HeroPx * 0.80f - puff * 14f);
                ManorUi.DrawGlow(c, mouth, 16f + puff * 20f, new Color(0.86f, 0.95f, 1f, (1f - puff) * 0.55f));
            }
        }

        // Two play: the tinkerer listens with a key of their own, and only their screen says from where.
        bool hears = sim.Player2Active ? sim.Player2.InstrumentHeld : sim.Player1.InstrumentHeld || sim.PartnerWaiting && sim.EarReady;
        if (!Here(sim.Player2) || !hears) return;
        var head = P(ChildX(sim.Player2), ChildY(sim.Player2)) + new Vector2(0, -HeroPx - 52f);
        if (!sim.EarReady || sim.EarReading == EarDirection.None || sim.Player2Active && LocalPlayer == 1)
        {
            Bubble(c, head, "horcht" + new string('.', 1 + (int)(t * 3) % 3), 22, new Color(0.80f, 0.84f, 0.92f), null);
            return;
        }
        (string text, Vector2 dir) = sim.EarReading switch
        {
            EarDirection.Left => ("links", Vector2.Left),
            EarDirection.Right => ("rechts", Vector2.Right),
            EarDirection.Up => ("oben", Vector2.Up),
            EarDirection.Down => ("unten", Vector2.Down),
            EarDirection.UpLeft => ("oben links", new Vector2(-1, -1).Normalized()),
            EarDirection.UpRight => ("oben rechts", new Vector2(1, -1).Normalized()),
            EarDirection.DownLeft => ("unten links", new Vector2(-1, 1).Normalized()),
            EarDirection.DownRight => ("unten rechts", new Vector2(1, 1).Normalized()),
            _ => ("Genau hier!", Vector2.Zero)
        };
        var ec = new Color(1f, 0.86f, 0.50f);
        Bubble(c, head, text, 25, ec, (cc, p) =>
        {
            float push = 3f * (float)Math.Sin(t * 6.0);
            if (dir == Vector2.Zero)
                for (int k = 0; k < 3; k++) cc.DrawArc(p, 5f + k * 6f, 0, 6.2832f, 20, new Color(ec.R, ec.G, ec.B, 1f - k * 0.25f), 3f, true);
            else ManorUi.Arrow(cc, p + dir * push, dir, 16f, ec);
        });
    }

    private void DrawSpeech(CanvasItem c)
    {
        if (!Here(sim.Player2) || sim.Player2Active || sim.PartnerSpeechTimer <= 0.05 || string.IsNullOrEmpty(sim.PartnerSpeechDe)) return;
        if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar || sim.Player1.InstrumentHeld) return;
        var head = P(ChildX(sim.Player2), ChildY(sim.Player2)) + new Vector2(0, -HeroPx - 52f);
        Bubble(c, head, sim.PartnerSpeechDe, 22, new Color(0.62f, 0.86f, 0.80f), null, paper: true);
    }

    /// <summary>Rounded bubble with an optional icon on the left; moves up until it covers no other bubble.</summary>
    private void Bubble(CanvasItem c, Vector2 mid, string text, int size, Color border, Action<CanvasItem, Vector2>? icon, bool paper = false)
    {
        var lines = ManorUi.WrapEven(text, size, 430f);
        float iw = icon == null ? 0f : 40f;
        float w = lines.Max(l => ManorUi.RichWidth(l, size)) + 32f + iw, lh = size * 1.36f, h = Math.Max(icon == null ? 0 : 56f, lines.Count * lh + 16f);
        float x = KeepIn(mid.X, w);
        var r = new Rect2(x - w * 0.5f, mid.Y - h + 26f, w, h);
        for (int i = 0; i < 6; i++)
            foreach (var b in bubbles)
                if (b.Grow(5f).Intersects(r)) r.Position = new Vector2(r.Position.X, b.Position.Y - h - 8f);
        bubbles.Add(r);

        var fill = paper ? new Color(0.98f, 0.95f, 0.86f, 0.97f) : new Color(0.13f, 0.075f, 0.075f, 0.93f);
        float tx = Math.Clamp(mid.X, r.Position.X + 24f, r.End.X - 24f);
        if (r.End.Y > mid.Y + 10f && r.End.Y < mid.Y + 40f)
            c.DrawColoredPolygon([new(tx - 11f, r.End.Y - 2f), new(tx + 11f, r.End.Y - 2f), new(mid.X, r.End.Y + 15f)], border);
        ManorUi.Panel(c, r, fill, border, 16, 3);
        icon?.Invoke(c, new Vector2(r.Position.X + 32f, r.GetCenter().Y));
        for (int i = 0; i < lines.Count; i++)
            ManorUi.Rich(c, new Vector2(r.Position.X + 16f + iw, r.Position.Y + 8f + (i + 0.5f) * lh), lines[i], size, paper ? new Color(0.16f, 0.12f, 0.10f) : ManorUi.Cream, dark: paper);
    }
}
