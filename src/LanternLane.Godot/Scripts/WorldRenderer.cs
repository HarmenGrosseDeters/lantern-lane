using Godot;
using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;

namespace LanternLane.Godot;

/// <summary>
/// Pure rendering view: draws a WorldSnapshot procedurally with zero game logic.
/// Single coordinate transform maps Core world meters (Y-up) into screen pixels (Y-down).
/// </summary>
public partial class WorldRenderer : Node2D
{
    private WorldSnapshot? snapshot;
    private bool showNavMeshDebug;

    // Cozy storybook twilight palette (original — zero external assets).
    private static readonly Color BgVoid = new("#151725");
    private static readonly Color WallFill = new("#23283F");
    private static readonly Color WallEdge = new("#41496E");
    private static readonly Color SafeRug = new("#5E3D4B");
    private static readonly Color SafeRugBorder = new("#C7A06A");
    private static readonly Color LightFill = new(1.0f, 0.85f, 0.48f, 0.30f);
    private static readonly Color LightEdge = new(1.0f, 0.90f, 0.62f, 0.65f);
    private static readonly Color SightPatrolFill = new(0.55f, 0.82f, 0.80f, 0.16f);
    private static readonly Color SightPatrolEdge = new(0.62f, 0.92f, 0.88f, 0.55f);
    private static readonly Color SightAlertFill = new(0.95f, 0.50f, 0.35f, 0.24f);
    private static readonly Color SightAlertEdge = new(1.0f, 0.62f, 0.42f, 0.80f);
    private static readonly Color NavEdgeColor = new(0.45f, 0.72f, 1.0f, 0.35f);
    private static readonly Color NavPathColor = new(0.98f, 0.78f, 0.30f, 0.90f);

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
        const float pad = 20f;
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

        // 1. Rooms
        foreach (var room in snapshot.Rooms)
        {
            Rect2 rr = RectToScreen(room.Bounds);
            DrawRect(rr, RoomColor(room.Theme));
            DrawRoomLabel(room, rr);
        }

        // 2. Hallway safe rug
        Rect2 safe = RectToScreen(snapshot.SafeZone);
        DrawRect(safe, SafeRug);
        DrawRect(safe.Grow(-4f), SafeRugBorder, filled: false, width: 2f);
        DrawString(ThemeDB.FallbackFont, safe.Position + new Vector2(10f, 20f), "SAFE HALLWAY", fontSize: 12, modulate: new Color("#F4E3C1"));

        // 3. Flour patches
        foreach (var patch in snapshot.FlourPatches)
        {
            Vector2[] pts = ToScreenPoly(patch, ToScreen);
            if (pts.Length >= 3)
            {
                DrawColoredPolygon(pts, new Color(0.95f, 0.93f, 0.87f, 0.72f));
                DrawPolylineClosed(pts, new Color(1f, 0.98f, 0.94f, 0.9f), 2f);
            }
        }

        // 4. Recommended trap chalk circle
        Vector2 trapHint = ToScreen(snapshot.RecommendedTrapSpot);
        DrawArc(trapHint, 0.9f * scale, 0, MathF.Tau, 28, new Color(0.96f, 0.82f, 0.44f, 0.40f), 2f);

        // 5. Hiding spots
        foreach (var h in snapshot.HidingSpots)
        {
            Rect2 hr = RectToScreen(h.Bounds);
            DrawRect(hr, new Color("#274C52"));
            DrawRect(hr, new Color("#79D4CB"), filled: false, width: 2.5f);
            DrawString(ThemeDB.FallbackFont, hr.Position + new Vector2(6f, hr.Size.Y * 0.55f), h.Label, fontSize: 11, modulate: new Color("#D4F8F2"));
        }

        // 6. Optional CDT NavMesh debug wireframe
        if (showNavMeshDebug)
        {
            foreach (var tri in snapshot.NavTriangles)
            {
                Vector2 a = ToScreen(tri.A);
                Vector2 b = ToScreen(tri.B);
                Vector2 c = ToScreen(tri.C);
                DrawLine(a, b, NavEdgeColor, 1f);
                DrawLine(b, c, NavEdgeColor, 1f);
                DrawLine(c, a, NavEdgeColor, 1f);
            }
            if (snapshot.Ghost.CurrentPath.Count >= 2)
            {
                for (int i = 0; i < snapshot.Ghost.CurrentPath.Count - 1; i++)
                    DrawLine(ToScreen(snapshot.Ghost.CurrentPath[i]), ToScreen(snapshot.Ghost.CurrentPath[i + 1]), NavPathColor, 2.5f);
            }
        }

        // 7. Directional flour footprints
        foreach (var fp in snapshot.Footprints)
        {
            float alpha = Math.Clamp(1.0f - (float)(fp.Age / fp.MaxAge), 0.15f, 1.0f);
            Vector2 p = ToScreen(fp.Position);
            Vector2 fwd = new Vector2((float)fp.Forward.x, -(float)fp.Forward.y).Normalized();
            Color col = fp.Discovered
                ? new Color(1.0f, 0.88f, 0.35f, alpha)
                : new Color(0.55f, 0.52f, 0.48f, alpha * 0.5f);
            DrawCircle(p, 0.11f * scale, col);
            DrawCircle(p + fwd * (0.14f * scale), 0.065f * scale, col);
        }

        // 8. Ghost visibility polygon (with hiding spots cut out via Clipper2!)
        bool alert = snapshot.Ghost.State == GhostState.Spotted;
        Color sightFill = alert ? SightAlertFill : SightPatrolFill;
        Color sightEdge = alert ? SightAlertEdge : SightPatrolEdge;
        DrawGeneralPolygons(snapshot.Ghost.VisibilityPolygons, sightFill, sightEdge, ToScreen);

        // 9. Clipped flashlight cones
        foreach (var p in snapshot.Players)
        {
            if (p.FlashlightOn && !p.IsHidden)
                DrawGeneralPolygons(p.LightCone, LightFill, LightEdge, ToScreen);
        }

        // 10. Furniture
        foreach (var f in snapshot.Furniture)
        {
            Rect2 fr = RectToScreen(f.Bounds);
            DrawRect(new Rect2(fr.Position + new Vector2(3, 4), fr.Size), new Color(0, 0, 0, 0.25f));
            Color fc = f.BlocksLight ? new Color("#55463E") : new Color("#7A614A");
            Color fe = f.BlocksLight ? new Color("#8A7060") : new Color("#A88C6D");
            DrawRect(fr, fc);
            DrawRect(fr, fe, filled: false, width: 2f);
        }

        // 11. Walls
        foreach (var w in snapshot.Walls)
        {
            Rect2 wr = RectToScreen(w.Bounds);
            DrawRect(wr, WallFill);
            DrawRect(wr, WallEdge, filled: false, width: 1.5f);
        }

        // 12. Doors (open vs barred)
        foreach (var d in snapshot.Doors)
        {
            Rect2 dr = RectToScreen(d.Bounds);
            bool barred = snapshot.BarredDoorIds.Contains(d.Id);
            if (barred)
            {
                DrawRect(dr, new Color("#9E5433"));
                DrawRect(dr, new Color("#F2B86B"), filled: false, width: 2f);
                DrawLine(dr.Position, dr.End, new Color("#F2B86B"), 2f);
                DrawLine(new Vector2(dr.Position.X, dr.End.Y), new Vector2(dr.End.X, dr.Position.Y), new Color("#F2B86B"), 2f);
            }
            else
            {
                DrawRect(dr, new Color(0.95f, 0.85f, 0.65f, 0.16f));
                DrawRect(dr, new Color(0.95f, 0.85f, 0.65f, 0.45f), filled: false, width: 1.5f);
            }
        }

        // 13. Trap
        if (snapshot.Trap.State != TrapState.Carried)
        {
            Vector2 tp = ToScreen(snapshot.Trap.Position);
            float tr = (float)snapshot.Trap.TriggerRadius * scale;
            Color ring = snapshot.Trap.State == TrapState.Triggered ? new Color("#6EE7B7") : new Color("#F6C453");
            DrawArc(tp, tr, 0, MathF.Tau, 32, ring, 2.5f);
            DrawCircle(tp, 0.28f * scale, ring with { A = 0.35f });
            DrawCircle(tp, 0.12f * scale, ring);
        }

        // 14. The Dustwick ghost
        DrawGhost(snapshot.Ghost, ToScreen, scale);

        // 15. Players
        foreach (var p in snapshot.Players)
            DrawPlayer(p, ToScreen, scale);

        // 16. HUD bar
        DrawHud(snapshot, vp);
    }

    private void DrawGhost(GhostSnapshot ghost, Func<Vector2d, Vector2> toScreen, float scale)
    {
        Vector2 gp = toScreen(ghost.Position);
        float r = 0.45f * scale;
        Color body = ghost.State switch
        {
            GhostState.Trapped => new Color("#A7F3D0"),
            GhostState.Spotted => new Color("#FDBA74"),
            _ => new Color("#EEF6F5")
        };

        DrawCircle(gp, r * 1.45f, body with { A = ghost.IsLitByFlashlight ? 0.32f : 0.14f });
        DrawCircle(gp, r, body);
        DrawArc(gp, r, 0, MathF.Tau, 24, new Color("#334155"), 2f);

        Vector2 eyeDir = new Vector2((float)ghost.Forward.x, -(float)ghost.Forward.y).Normalized();
        Vector2 side = new(-eyeDir.Y, eyeDir.X);
        DrawCircle(gp + eyeDir * (r * 0.28f) + side * (r * 0.24f), r * 0.16f, new Color("#1E293B"));
        DrawCircle(gp + eyeDir * (r * 0.28f) - side * (r * 0.24f), r * 0.16f, new Color("#1E293B"));
    }

    private void DrawPlayer(PlayerSnapshot p, Func<Vector2d, Vector2> toScreen, float scale)
    {
        Vector2 pos = toScreen(p.Position);
        float r = 0.38f * scale;
        Color fill = p.Role == PlayerRole.Lighter ? new Color("#F59E0B") : new Color("#14B8A6");
        if (p.IsHidden) fill = fill with { A = 0.55f };

        DrawCircle(pos, r, fill);
        DrawArc(pos, r, 0, MathF.Tau, 24, p.SeenByGhost ? new Color("#FB7185") : new Color("#FFF8E7"), p.SeenByGhost ? 3.5f : 2f);

        Vector2 aim = new Vector2((float)p.Aim.x, -(float)p.Aim.y).Normalized();
        DrawLine(pos, pos + aim * (r * 1.35f), new Color("#FFF8E7"), 2.5f);

        string tag = p.Role == PlayerRole.Lighter ? "L" : "T";
        DrawString(ThemeDB.FallbackFont, pos + new Vector2(-4f, 5f), tag, fontSize: 13, modulate: new Color("#151725"));

        if (!string.IsNullOrEmpty(p.NearbyPrompt) && snapshot?.RunStatus == RunStatus.Playing)
        {
            DrawString(ThemeDB.FallbackFont, pos + new Vector2(-48f, -r - 10f), p.NearbyPrompt, fontSize: 11, modulate: new Color("#FEF08A"));
        }
    }

    private void DrawHud(WorldSnapshot snap, Vector2 vp)
    {
        DrawRect(new Rect2(0, 0, vp.X, 60f), new Color("#10121F"));
        DrawLine(new Vector2(0, 60f), new Vector2(vp.X, 60f), new Color("#2D3452"), 2f);

        DrawString(ThemeDB.FallbackFont, new Vector2(20, 26), "LANTERN LANE No. 14", fontSize: 18, modulate: new Color("#FDE68A"));
        DrawString(ThemeDB.FallbackFont, new Vector2(20, 46), $"Clues: {snap.EvidenceCount}   NavMesh v{snap.NavMeshVersion} ({snap.NavMeshTriangleCount} tris)   Resets: {snap.ScareResets}",
            fontSize: 12, modulate: new Color("#CBD5E1"));

        // Scare meter (no game over!)
        float mx = vp.X - 280f;
        DrawString(ThemeDB.FallbackFont, new Vector2(mx, 22), "SCARE METER", fontSize: 12, modulate: new Color("#FDA4AF"));
        var barBg = new Rect2(mx, 30f, 240f, 16f);
        DrawRect(barBg, new Color("#25293E"));
        Color fill = snap.ScareMeter > 0.65 ? new Color("#FB7185") : new Color("#FBBF24");
        DrawRect(new Rect2(barBg.Position, new Vector2(barBg.Size.X * (float)snap.ScareMeter, barBg.Size.Y)), fill);
        DrawRect(barBg, new Color("#64748B"), filled: false, width: 1.5f);

        if (snap.RecentEvents.Count > 0)
        {
            string msg = snap.RecentEvents[^1].Message;
            DrawString(ThemeDB.FallbackFont, new Vector2(520f, 34f), msg, fontSize: 13, modulate: new Color("#E2E8F0"));
        }

        if (snap.RunStatus == RunStatus.Caught)
        {
            var banner = new Rect2(vp.X * 0.5f - 230f, vp.Y * 0.5f - 54f, 460f, 108f);
            DrawRect(banner, new Color(0.08f, 0.14f, 0.18f, 0.94f));
            DrawRect(banner, new Color("#6EE7B7"), filled: false, width: 3f);
            DrawString(ThemeDB.FallbackFont, banner.Position + new Vector2(46f, 46f), "DUSTWICK CAUGHT!", fontSize: 28, modulate: new Color("#A7F3D0"));
            DrawString(ThemeDB.FallbackFont, banner.Position + new Vector2(78f, 78f), "Press Start / R to play again.", fontSize: 15, modulate: new Color("#E2E8F0"));
        }
    }

    private void DrawRoomLabel(RoomDef room, Rect2 r)
    {
        DrawString(ThemeDB.FallbackFont, r.Position + new Vector2(10f, 20f), room.DisplayName.ToUpperInvariant(),
            fontSize: 11, modulate: new Color(1f, 0.96f, 0.88f, 0.45f));
    }

    private static Color RoomColor(string theme) => theme switch
    {
        "hallway" => new Color("#3A3548"),
        "parlor" => new Color("#433540"),
        "kitchen" => new Color("#3C414A"),
        "conservatory" => new Color("#2D423D"),
        "study" => new Color("#3F3A32"),
        _ => new Color("#333647")
    };

    private void DrawGeneralPolygons(
        IReadOnlyList<GeneralPolygon2d> polys,
        Color fill,
        Color edge,
        Func<Vector2d, Vector2> toScreen)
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
