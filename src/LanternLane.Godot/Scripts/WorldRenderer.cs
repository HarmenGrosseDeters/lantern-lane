using Godot;
using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;

namespace LanternLane.Godot;

/// <summary>
/// Storybook-styled procedural Godot renderer consuming WorldSnapshot.
/// Mirrors the visual craft of LanternLane.Web: room tile/plank patterns, ornate fringed rug,
/// illustrated furniture props, flowing Dustwick ribbon tail, and rotating brass bell-net trap.
/// </summary>
public partial class WorldRenderer : Node2D
{
    private WorldSnapshot? snapshot;
    private bool showNavMeshDebug;
    private float animTime;

    private static readonly Color BgVoid = new("#0D1020");
    private static readonly Color WallExt = new("#1E243A");
    private static readonly Color WallInt = new("#28304D");
    private static readonly Color WallEdge = new("#485480");
    private static readonly Color LightFill = new(1.0f, 0.86f, 0.48f, 0.30f);
    private static readonly Color LightEdge = new(1.0f, 0.91f, 0.65f, 0.62f);
    private static readonly Color SightPatrolFill = new(0.45f, 0.88f, 0.84f, 0.16f);
    private static readonly Color SightPatrolEdge = new(0.55f, 0.92f, 0.88f, 0.58f);
    private static readonly Color SightAlertFill = new(0.98f, 0.48f, 0.34f, 0.23f);
    private static readonly Color SightAlertEdge = new(1.0f, 0.65f, 0.45f, 0.82f);
    private static readonly Color NavEdgeColor = new(0.43f, 0.75f, 1.0f, 0.35f);
    private static readonly Color NavPathColor = new(0.98f, 0.78f, 0.28f, 0.92f);

    public override void _Process(double delta)
    {
        animTime += (float)delta;
        if (snapshot != null)
            QueueRedraw();
    }

    public void SetSnapshot(WorldSnapshot snap, bool navDebug)
    {
        snapshot = snap;
        showNavMeshDebug = navDebug;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (snapshot == null) return;

        Vector2 vp = GetViewportRect().Size;
        const float hudHeight = 64f;
        const float pad = 18f;
        float availW = MathF.Max(100f, vp.X - pad * 2f);
        float availH = MathF.Max(100f, vp.Y - hudHeight - pad * 2f);
        float scale = MathF.Min(availW / (float)snapshot.Width, availH / (float)snapshot.Height);
        float ox = (vp.X - (float)snapshot.Width * scale) * 0.5f;
        float oy = hudHeight + (vp.Y - hudHeight - (float)snapshot.Height * scale) * 0.5f;
        double worldH = snapshot.Height;

        Vector2 ToScreen(Vector2d p) => new(ox + (float)p.x * scale, oy + (float)(worldH - p.y) * scale);
        Rect2 RectToScreen(RectBox r)
        {
            Vector2 tl = ToScreen(new Vector2d(r.MinX, r.MaxY));
            return new Rect2(tl, new Vector2((float)r.Width * scale, (float)r.Height * scale));
        }

        DrawRect(new Rect2(Vector2.Zero, vp), BgVoid);

        // 1. Rooms with procedural planks / checkerboard / flagstones
        foreach (var room in snapshot.Rooms)
        {
            Rect2 rr = RectToScreen(room.Bounds);
            DrawRoomFloor(room, rr, scale);
            DrawString(ThemeDB.FallbackFont, rr.Position + new Vector2(12f, 20f),
                room.DisplayName.ToUpperInvariant(), fontSize: 11, modulate: new Color(1f, 0.96f, 0.85f, 0.50f));
        }

        // 2. Cold zones (DenseGrid2f)
        foreach (var cc in snapshot.ColdCells)
        {
            Vector2 cp = ToScreen(new Vector2d(cc.X, cc.Y));
            float sz = (float)(cc.HalfSize * 2.1 * scale);
            DrawRect(new Rect2(cp - new Vector2(sz * 0.5f, sz * 0.5f), new Vector2(sz, sz)), new Color(0.40f, 0.91f, 0.98f, (float)(cc.Intensity * 0.24)));
        }

        // 3. Ornate fringed Safe Hallway rug & charging station
        DrawSafeRug(RectToScreen(snapshot.SafeZone));
        if (snapshot.ChargingStation.HasValue)
        {
            Vector2 cs = ToScreen(snapshot.ChargingStation.Value);
            DrawArc(cs, 0.55f * scale, 0, MathF.Tau, 24, new Color("#6EE7B7"), 2f);
            DrawCircle(cs, 0.42f * scale, new Color(0.06f, 0.72f, 0.50f, 0.22f));
        }

        // 4. Soft spilled flour clouds
        foreach (var patch in snapshot.FlourPatches)
        {
            Vector2[] pts = ToScreenPoly(patch, ToScreen);
            if (pts.Length >= 3)
            {
                DrawColoredPolygon(pts, new Color(0.96f, 0.94f, 0.89f, 0.78f));
                DrawPolylineClosed(pts, new Color(1f, 0.99f, 0.95f, 0.48f), 2f);
            }
        }

        // 5. Salt lines
        foreach (var sl in snapshot.SaltLines)
        {
            Vector2 sp = ToScreen(sl.Position);
            Vector2 t = new Vector2(-(float)sl.Normal.y, -(float)sl.Normal.x) * (0.7f * scale);
            DrawLine(sp - t, sp + t, sl.Disturbed ? new Color("#FDE047") : new Color("#F8FAFC"), sl.Disturbed ? 2.5f : 3.5f);
        }

        // 6. Recommended trap chalk circle
        Vector2 trapHint = ToScreen(snapshot.RecommendedTrapSpot);
        DrawDashedArc(trapHint, 0.9f * scale, 16, new Color(0.98f, 0.85f, 0.48f, 0.48f), 2f);

        // 7. Detailed hiding spots
        foreach (var h in snapshot.HidingSpots)
            DrawHidingSpot(h, RectToScreen(h.Bounds));

        // 8. Optional CDT NavMesh debug wireframe & funnel path
        if (showNavMeshDebug)
        {
            foreach (var tri in snapshot.NavTriangles)
            {
                Vector2 a = ToScreen(tri.A), b = ToScreen(tri.B), c = ToScreen(tri.C);
                DrawLine(a, b, NavEdgeColor, 1f);
                DrawLine(b, c, NavEdgeColor, 1f);
                DrawLine(c, a, NavEdgeColor, 1f);
            }
            for (int i = 0; i < snapshot.Ghost.CurrentPath.Count - 1; i++)
            {
                Vector2 a = ToScreen(snapshot.Ghost.CurrentPath[i]);
                Vector2 b = ToScreen(snapshot.Ghost.CurrentPath[i + 1]);
                DrawLine(a, b, NavPathColor, 2.8f);
                DrawCircle(a, 3.8f, new Color("#FEF08A"));
            }
        }

        // 9. Directional glowing flour footprints
        foreach (var fp in snapshot.Footprints)
        {
            float alpha = Math.Clamp(1.0f - (float)(fp.Age / fp.MaxAge), 0.2f, 1.0f);
            Vector2 p = ToScreen(fp.Position);
            Vector2 fwd = new Vector2((float)fp.Forward.x, -(float)fp.Forward.y).Normalized();
            if (fp.Discovered)
                DrawCircle(p, 0.30f * scale, new Color(1f, 0.88f, 0.38f, 0.25f * alpha));
            Color col = fp.Discovered
                ? new Color(1.0f, 0.88f, 0.35f, alpha)
                : new Color(0.55f, 0.52f, 0.48f, alpha * 0.55f);
            DrawCircle(p, 0.11f * scale, col);
            DrawCircle(p + fwd * (0.15f * scale), 0.068f * scale, col);
        }

        // 10. Illustrated furniture & pushable crates
        foreach (var f in snapshot.Furniture)
            DrawFurniture(f, RectToScreen(f.Bounds));
        foreach (var cr in snapshot.Crates)
        {
            Rect2 crRect = RectToScreen(cr.Bounds);
            DrawRect(crRect, new Color("#92623A"));
            DrawRect(crRect, new Color("#F2C179"), filled: false, width: 2f);
            DrawLine(crRect.Position, crRect.End, new Color("#F2C179"), 1.5f);
        }

        // 11. Ghost visibility polygon (with Clipper2 hiding cutouts!)
        bool alert = snapshot.Ghost.State == GhostState.Spotted;
        DrawGeneralPolygons(snapshot.Ghost.VisibilityPolygons,
            alert ? SightAlertFill : SightPatrolFill,
            alert ? SightAlertEdge : SightPatrolEdge, ToScreen);

        // 12. Clipped flashlight / UV cones + mirror reflections!
        foreach (var p in snapshot.Players)
        {
            if (!p.FlashlightOn || p.IsHidden) continue;
            bool isUv = p.LampMode == LampMode.UvLamp;
            bool isLighter = p.Role == PlayerRole.Lighter;
            Color cf = isUv ? new Color(0.75f, 0.52f, 0.98f, 0.28f) : isLighter ? LightFill : new Color(0.70f, 0.96f, 0.88f, 0.24f);
            Color ce = isUv ? new Color(0.85f, 0.70f, 0.99f, 0.60f) : isLighter ? LightEdge : new Color(0.68f, 0.95f, 0.88f, 0.50f);
            DrawGeneralPolygons(p.LightCone, cf, ce, ToScreen);
            DrawGeneralPolygons(p.ReflectedCones, cf with { A = cf.A + 0.08f }, ce, ToScreen);
        }

        // 13. Mirrors & revealed UV runes
        foreach (var m in snapshot.Mirrors)
        {
            Vector2 ma = ToScreen(m.A), mb = ToScreen(m.B);
            DrawLine(ma, mb, new Color("#94A3B8"), 6f);
            DrawLine(ma, mb, new Color("#E0F2FE"), 2.5f);
        }
        foreach (var r in snapshot.UvRunes)
        {
            if (r.Revealed)
                DrawString(ThemeDB.FallbackFont, ToScreen(r.Position), r.Symbol, fontSize: 12, modulate: new Color("#E9D5FF"));
        }

        // 14. Layered walls with floor shadows & bevel caps
        foreach (var w in snapshot.Walls)
        {
            Rect2 wr = RectToScreen(w.Bounds);
            DrawRect(new Rect2(wr.Position + new Vector2(4, 5), wr.Size), new Color(0.02f, 0.03f, 0.06f, 0.45f));
            DrawRect(wr, w.IsExterior ? WallExt : WallInt);
            DrawRect(wr, WallEdge, filled: false, width: 1.5f);
            if (wr.Size.X > 8 && wr.Size.Y > 8)
                DrawRect(wr.Grow(-3f), new Color(0.8f, 0.85f, 0.98f, 0.16f), filled: false, width: 1f);
        }

        // 15. Doors (open thresholds vs bolted barred cross-planks vs secret bookcase wall)
        foreach (var d in snapshot.Doors)
        {
            Rect2 dr = RectToScreen(d.Bounds);
            if (d.IsSecret && snapshot.BarredDoorIds.Contains(d.Id))
            {
                DrawRect(dr, new Color("#4C3224"));
                DrawRect(dr, new Color("#A78BFA"), filled: false, width: 2f);
            }
            else if (snapshot.BarredDoorIds.Contains(d.Id))
            {
                DrawRect(dr, new Color("#8A4224"));
                DrawRect(dr, new Color("#F6BE73"), filled: false, width: 2.2f);
                DrawLine(dr.Position, dr.End, new Color("#F6BE73"), 2.2f);
                DrawLine(new Vector2(dr.Position.X, dr.End.Y), new Vector2(dr.End.X, dr.Position.Y), new Color("#F6BE73"), 2.2f);
                DrawCircle(dr.GetCenter(), 4f, new Color("#FDE68A"));
            }
            else
            {
                DrawRect(dr, new Color(0.96f, 0.84f, 0.60f, 0.22f));
                DrawRect(dr, new Color(0.96f, 0.84f, 0.60f, 0.58f), filled: false, width: 1.5f);
            }
        }

        // 16. Trap with filigree bells
        if (snapshot.Trap.State != TrapState.Carried)
        {
            Vector2 tp = ToScreen(snapshot.Trap.Position);
            float tr = (float)snapshot.Trap.TriggerRadius * scale;
            bool caught = snapshot.Trap.State == TrapState.Triggered;
            Color ring = caught ? new Color("#6EE7B7") : snapshot.Trap.Kind == TrapKind.PrismLight ? new Color("#C084FC") : snapshot.Trap.Kind == TrapKind.ChimeJar ? new Color("#67E8F9") : new Color("#FBBF24");
            DrawDashedArc(tp, tr, 18, ring, 2.5f);
            for (int i = 0; i < 4; i++)
            {
                float a = i * MathF.Tau / 4f + MathF.PI * 0.25f;
                DrawCircle(tp + new Vector2(MathF.Cos(a), MathF.Sin(a)) * tr, 4.5f, ring);
            }
            DrawCircle(tp, 0.28f * scale, ring with { A = 0.28f });
        }

        // 17. Ghost & players
        DrawGhost(snapshot.Ghost, ToScreen, scale);
        foreach (var p in snapshot.Players)
            DrawPlayer(p, ToScreen, scale);

        // 18. HUD bar
        DrawHud(snapshot, vp);
    }

    private void DrawRoomFloor(RoomDef room, Rect2 r, float scale)
    {
        if (room.Theme == "hallway" || room.Theme == "kitchen")
        {
            bool kit = room.Theme == "kitchen";
            Color cA = kit ? new Color("#505D61") : new Color("#484256");
            Color cB = kit ? new Color("#747972") : new Color("#5B5268");
            DrawRect(r, cA);
            float tile = MathF.Max(14f, 0.85f * scale);
            for (float y = r.Position.Y, row = 0; y < r.End.Y; y += tile, row++)
            {
                for (float x = r.Position.X, col = 0; x < r.End.X; x += tile, col++)
                {
                    if (((int)row + (int)col) % 2 == 0)
                        DrawRect(new Rect2(x, y, MathF.Min(tile, r.End.X - x), MathF.Min(tile, r.End.Y - y)), cB);
                }
            }
        }
        else if (room.Theme == "conservatory")
        {
            DrawRect(r, new Color("#2D453B"));
            float step = MathF.Max(18f, 1.1f * scale);
            for (float y = r.Position.Y; y < r.End.Y; y += step)
                for (float x = r.Position.X; x < r.End.X; x += step)
                    DrawRect(new Rect2(x + 2f, y + 2f, MathF.Max(1f, MathF.Min(step - 4f, r.End.X - x)), MathF.Max(1f, MathF.Min(step - 4f, r.End.Y - y))), new Color("#39584A"));
        }
        else if (room.Theme == "library")
        {
            DrawRect(r, new Color("#4D2C32"));
        }
        else if (room.Theme == "basement")
        {
            DrawRect(r, new Color("#2A303D"));
        }
        else if (room.Theme == "attic")
        {
            DrawRect(r, new Color("#574431"));
        }
        else
        {
            bool study = room.Theme == "study";
            DrawRect(r, study ? new Color("#5C4A35") : new Color("#5C3D3E"));
            float plank = MathF.Max(10f, 0.45f * scale);
            for (float y = r.Position.Y; y < r.End.Y; y += plank)
                DrawLine(new Vector2(r.Position.X, y), new Vector2(r.End.X, y), new Color(0.10f, 0.07f, 0.04f, 0.35f), 1f);
        }
    }

    private void DrawSafeRug(Rect2 safe)
    {
        for (float ty = safe.Position.Y + 6; ty < safe.End.Y - 6; ty += 9)
        {
            DrawRect(new Rect2(safe.Position.X - 6, ty, 6, 3), new Color("#E7D5B2"));
            DrawRect(new Rect2(safe.End.X, ty, 6, 3), new Color("#E7D5B2"));
        }
        DrawRect(safe, new Color("#662F42"));
        DrawRect(safe.Grow(-5f), new Color("#D4AF6E"), filled: false, width: 2.5f);
        DrawRect(safe.Grow(-12f), new Color(0.83f, 0.69f, 0.43f, 0.45f), filled: false, width: 1.5f);
        DrawString(ThemeDB.FallbackFont, safe.Position + new Vector2(18f, 26f), "SAFE HALLWAY", fontSize: 12, modulate: new Color("#FCE8BA"));
    }

    private void DrawHidingSpot(HidingSpotDef h, Rect2 hr)
    {
        DrawRect(hr, new Color("#1F474D"));
        if (h.Id == "hide_wardrobe")
        {
            DrawCircle(new Vector2(hr.End.X - 10f, hr.Position.Y + hr.Size.Y * 0.42f), 3f, new Color("#E8BE6C"));
            DrawCircle(new Vector2(hr.End.X - 10f, hr.Position.Y + hr.Size.Y * 0.58f), 3f, new Color("#E8BE6C"));
        }
        float pulse = 0.65f + 0.35f * MathF.Sin(animTime * 2.6f);
        DrawRect(hr, new Color(0.43f, 0.90f, 0.84f, 0.65f + 0.35f * pulse), filled: false, width: 2.5f);
        DrawString(ThemeDB.FallbackFont, hr.Position + new Vector2(6f, hr.Size.Y * 0.55f), h.Label, fontSize: 11, modulate: new Color("#D4FAF4"));
    }

    private void DrawFurniture(FurnitureDef f, Rect2 fr)
    {
        DrawRect(new Rect2(fr.Position + new Vector2(4, 5), fr.Size), new Color(0, 0, 0, 0.38f));
        Vector2 c = fr.GetCenter();

        if (f.Id == "parlor_table")
        {
            DrawRect(fr, new Color("#6E3F2E"));
            DrawRect(fr, new Color("#3C1F16"), filled: false, width: 2f);
            DrawCircle(c - new Vector2(fr.Size.X * 0.12f, 0), MathF.Min(fr.Size.X, fr.Size.Y) * 0.24f, new Color("#F8F0E0"));
            DrawCircle(c + new Vector2(fr.Size.X * 0.24f, -4f), 6f, new Color("#D4A24D"));
            DrawCircle(c + new Vector2(fr.Size.X * 0.24f, -4f), 3.5f, new Color("#FFE08A"));
        }
        else if (f.Id == "kitchen_island")
        {
            DrawRect(fr, new Color("#D8D4C8"));
            DrawRect(fr, new Color("#5C6066"), filled: false, width: 2f);
            DrawRect(new Rect2(fr.Position + fr.Size * new Vector2(0.12f, 0.22f), fr.Size * new Vector2(0.34f, 0.56f)), new Color("#A67549"));
            DrawCircle(new Vector2(fr.Position.X + fr.Size.X * 0.72f, c.Y), MathF.Min(fr.Size.X, fr.Size.Y) * 0.24f, new Color("#5D8099"));
            DrawCircle(new Vector2(fr.Position.X + fr.Size.X * 0.72f, c.Y), MathF.Min(fr.Size.X, fr.Size.Y) * 0.17f, new Color("#FAF6EE"));
        }
        else if (f.Id == "study_desk")
        {
            DrawRect(fr, new Color("#6C482F"));
            DrawRect(fr, new Color("#362113"), filled: false, width: 2f);
            DrawRect(new Rect2(c - fr.Size * new Vector2(0.24f, 0.32f), fr.Size * new Vector2(0.48f, 0.64f)), new Color("#224C3E"));
            DrawRect(new Rect2(c - fr.Size * new Vector2(0.14f, 0.22f), fr.Size * new Vector2(0.28f, 0.44f)), new Color("#F4EBD3"));
            DrawCircle(fr.Position + fr.Size * new Vector2(0.14f, 0.34f), 7f, new Color("#34D399"));
        }
        else if (f.Id == "study_bookshelf")
        {
            DrawRect(fr, new Color("#4C3224"));
            Color[] spines = { new("#9E3F47"), new("#3B6E75"), new("#C9973E"), new("#5B4E7D"), new("#4C7A52"), new("#B56A41") };
            float bw = (fr.Size.X - 8f) / spines.Length;
            for (int i = 0; i < spines.Length; i++)
                DrawRect(new Rect2(fr.Position.X + 4f + i * bw, fr.Position.Y + 6f, bw - 1f, fr.Size.Y - 12f), spines[i]);
            DrawRect(fr, new Color("#27170E"), filled: false, width: 2f);
        }
        else if (f.Kind == "pillar" && f.Id.StartsWith("cons_"))
        {
            DrawRect(fr, new Color("#6C736D"));
            DrawRect(fr, new Color("#363C38"), filled: false, width: 2f);
            DrawFernCluster(c, MathF.Min(fr.Size.X, fr.Size.Y) * 0.50f);
        }
        else if (f.Id == "hall_fern")
        {
            DrawCircle(c, MathF.Min(fr.Size.X, fr.Size.Y) * 0.38f, new Color("#8A5337"));
            DrawFernCluster(c, MathF.Min(fr.Size.X, fr.Size.Y) * 0.50f);
        }
        else
        {
            DrawRect(fr, f.BlocksLight ? new Color("#554238") : new Color("#725842"));
            DrawRect(fr, new Color("#2B1F19"), filled: false, width: 2f);
            DrawRect(fr.Grow(-4f), new Color(1f, 0.88f, 0.75f, 0.18f), filled: false, width: 1f);
        }
    }

    private void DrawFernCluster(Vector2 c, float radius)
    {
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.Tau / 8f + MathF.Sin(animTime * 0.8f) * 0.04f;
            Vector2 dir = new(MathF.Cos(a), MathF.Sin(a));
            Vector2 side = new(-dir.Y, dir.X);
            Color leaf = i % 2 == 0 ? new Color("#2F7D57") : new Color("#44A071");
            DrawColoredPolygon(new[] { c, c + dir * (radius * 0.55f) + side * (radius * 0.22f), c + dir * radius, c + dir * (radius * 0.55f) - side * (radius * 0.22f) }, leaf);
        }
        DrawCircle(c, radius * 0.16f, new Color("#86EFAC"));
    }

    private void DrawGhost(GhostSnapshot ghost, Func<Vector2d, Vector2> toScreen, float scale)
    {
        Vector2 gp = toScreen(ghost.Position) + new Vector2(0, MathF.Sin(animTime * 3.8f) * 3f);
        float r = 0.44f * scale;
        Color body = ghost.State switch
        {
            GhostState.Trapped => new Color("#A7F3D0"),
            GhostState.Spotted => new Color("#FDE0C2"),
            _ => new Color("#F2F8F7")
        };

        Vector2 eyeDir = new Vector2((float)ghost.Forward.x, -(float)ghost.Forward.y).Normalized();
        Vector2 side = new(-eyeDir.Y, eyeDir.X);
        float wave = MathF.Sin(animTime * 6.5f) * r * 0.26f;

        DrawCircle(gp, r * 1.55f, body with { A = ghost.IsLitByFlashlight ? 0.35f : 0.16f });
        DrawColoredPolygon(new[]
        {
            gp + side * (r * 0.72f),
            gp - eyeDir * (r * 1.65f) + side * wave,
            gp - side * (r * 0.72f)
        }, body with { A = 0.85f });
        DrawCircle(gp, r, body);
        DrawArc(gp, r, 0, MathF.Tau, 24, new Color("#3B5663"), 2f);

        DrawCircle(gp + eyeDir * (r * 0.30f) + side * (r * 0.26f), r * 0.16f, new Color("#16202E"));
        DrawCircle(gp + eyeDir * (r * 0.30f) - side * (r * 0.26f), r * 0.16f, new Color("#16202E"));
        Color iris = ghost.State == GhostState.Spotted ? new Color("#FB923C") : new Color("#99F6E4");
        DrawCircle(gp + eyeDir * (r * 0.34f) + side * (r * 0.26f), r * 0.07f, iris);
        DrawCircle(gp + eyeDir * (r * 0.34f) - side * (r * 0.26f), r * 0.07f, iris);
    }

    private void DrawPlayer(PlayerSnapshot p, Func<Vector2d, Vector2> toScreen, float scale)
    {
        Vector2 pos = toScreen(p.Position);
        float r = 0.39f * scale;
        bool isLighter = p.Role == PlayerRole.Lighter;
        Color coat = isLighter ? new Color("#D97706") : new Color("#0F766E");
        Color hood = isLighter ? new Color("#FCD34D") : new Color("#5EEAD4");
        if (p.IsHidden) { coat = coat with { A = 0.58f }; hood = hood with { A = 0.58f }; }

        DrawCircle(pos + new Vector2(3, 4), r, new Color(0, 0, 0, 0.35f));
        DrawCircle(pos, r, coat);
        DrawArc(pos, r, 0, MathF.Tau, 24, p.SeenByGhost ? new Color("#FB7185") : new Color("#FFF8E7"), p.SeenByGhost ? 3.5f : 2f);
        DrawCircle(pos, r * 0.55f, hood);

        Vector2 aim = new Vector2((float)p.Aim.x, -(float)p.Aim.y).Normalized();
        Vector2 side = new(-aim.Y, aim.X);
        Vector2 lamp = pos + aim * (r * 1.05f) + side * (r * 0.32f);
        DrawCircle(lamp, r * 0.24f, p.FlashlightOn && !p.IsHidden ? new Color("#FFF3B0") : new Color("#5C5346"));
        DrawArc(lamp, r * 0.24f, 0, MathF.Tau, 12, new Color("#B45309"), 1.6f);

        DrawString(ThemeDB.FallbackFont, pos + new Vector2(-4f, 5f), isLighter ? "L" : "T", fontSize: 13, modulate: new Color("#14182A"));

        if (!string.IsNullOrEmpty(p.NearbyPrompt) && snapshot?.RunStatus == RunStatus.Playing)
            DrawString(ThemeDB.FallbackFont, pos + new Vector2(-50f, -r - 12f), p.NearbyPrompt, fontSize: 11, modulate: new Color("#FEF08A"));
    }

    private void DrawHud(WorldSnapshot snap, Vector2 vp)
    {
        DrawRect(new Rect2(0, 0, vp.X, 62f), new Color("#101322"));
        DrawLine(new Vector2(0, 62f), new Vector2(vp.X, 62f), new Color("#2B3252"), 2f);

        DrawString(ThemeDB.FallbackFont, new Vector2(20, 26), "LANTERN LANE No. 14", fontSize: 18, modulate: new Color("#FCD87D"));
        DrawString(ThemeDB.FallbackFont, new Vector2(20, 46), $"Clues: {snap.EvidenceCount}   NavMesh v{snap.NavMeshVersion} ({snap.NavMeshTriangleCount} tris)   Resets: {snap.ScareResets}",
            fontSize: 12, modulate: new Color("#B8C2DB"));

        float mx = vp.X - 280f;
        DrawString(ThemeDB.FallbackFont, new Vector2(mx, 22), "SCARE METER", fontSize: 11, modulate: new Color("#FDA4AF"));
        var barBg = new Rect2(mx, 30f, 240f, 14f);
        DrawRect(barBg, new Color("#1F243B"));
        Color fill = snap.ScareMeter > 0.65 ? new Color("#FB7185") : new Color("#FBBF24");
        DrawRect(new Rect2(barBg.Position, new Vector2(barBg.Size.X * (float)snap.ScareMeter, barBg.Size.Y)), fill);
        DrawRect(barBg, new Color("#48527A"), filled: false, width: 1.5f);

        if (snap.RecentEvents.Count > 0)
            DrawString(ThemeDB.FallbackFont, new Vector2(520f, 34f), snap.RecentEvents[^1].Message, fontSize: 13, modulate: new Color("#E8E2D2"));

        if (snap.RunStatus == RunStatus.Caught)
        {
            var banner = new Rect2(vp.X * 0.5f - 230f, vp.Y * 0.5f - 60f, 460f, 120f);
            DrawRect(banner, new Color(0.06f, 0.10f, 0.14f, 0.94f));
            DrawRect(banner, new Color("#6EE7B7"), filled: false, width: 3f);
            DrawString(ThemeDB.FallbackFont, banner.Position + new Vector2(82f, 48f), "DUSTWICK CAUGHT!", fontSize: 28, modulate: new Color("#A7F3D0"));
            DrawString(ThemeDB.FallbackFont, banner.Position + new Vector2(98f, 84f), "Press Start / R to hunt again.", fontSize: 15, modulate: new Color("#DBEAFE"));
        }
    }

    private void DrawDashedArc(Vector2 center, float radius, int segments, Color color, float width)
    {
        for (int i = 0; i < segments; i += 2)
        {
            float a0 = i * MathF.Tau / segments + animTime * 0.3f;
            float a1 = (i + 1) * MathF.Tau / segments + animTime * 0.3f;
            DrawArc(center, radius, a0, a1, 4, color, width);
        }
    }

    private void DrawGeneralPolygons(IReadOnlyList<GeneralPolygon2d> polys, Color fill, Color edge, Func<Vector2d, Vector2> toScreen)
    {
        foreach (var gp in polys)
        {
            Vector2[] outer = ToScreenPoly(gp.Outer, toScreen);
            if (outer.Length < 3) continue;
            DrawColoredPolygon(outer, fill);
            DrawPolylineClosed(outer, edge, 1.5f);
            foreach (var hole in gp.Holes)
            {
                Vector2[] hPts = ToScreenPoly(hole, toScreen);
                if (hPts.Length >= 3)
                    DrawPolylineClosed(hPts, edge, 1.5f);
            }
        }
    }

    private static Vector2[] ToScreenPoly(Polygon2d poly, Func<Vector2d, Vector2> toScreen)
    {
        var pts = new Vector2[poly.VertexCount];
        for (int i = 0; i < poly.VertexCount; i++)
            pts[i] = toScreen(poly[i]);
        return pts;
    }

    private void DrawPolylineClosed(Vector2[] pts, Color color, float width)
    {
        for (int i = 0; i < pts.Length; i++)
            DrawLine(pts[i], pts[(i + 1) % pts.Length], color, width);
    }
}
