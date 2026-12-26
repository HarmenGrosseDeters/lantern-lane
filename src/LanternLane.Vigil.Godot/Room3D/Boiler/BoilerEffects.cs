using Godot;
using g3;
using LanternLane.Vigil.Core.Boiler;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// 3D optical effects for the boiler cellar trial:
/// - Diegetic dust-beam preview ("watch-face glint") along mirror reflections without HUD arrows,
/// - Vertical glowing slit light curtains (amber on 0/1 bounce, blazing white-hot on 2-bounce!),
/// - Vertical light ring cage walls visibly broken by pillar shadows,
/// - Pitch-violet shutter shadow wedge, wall-reaching floor shadow polygons, and taut vibrating shadow-pin sinew,
/// - Glowing and frozen projectiles, laser-pointer reflection hotspots, relighting sparks, sabre slash arc, and diegetic lantern life-ring.
/// </summary>
public sealed partial class BoilerEffects : Node3D
{
    private readonly MeshBin lightBin = new(), veilBin = new(), glowBin = new();
    private readonly ArrayMesh lightMesh = new(), veilMesh = new(), glowMesh = new();
    private readonly List<(Vector3d At, Vector3d Vel, double Age, double Life, Color Col, double Size)> sparks = new();
    private readonly Random rng = new(7);
    private double burnFlash, clock;
    private IReadOnlyList<SlitPatch> lastSlit = Array.Empty<SlitPatch>();

    public bool ShowDebug { get; set; }

    public BoilerEffects()
    {
        AddChild(new MeshInstance3D { Mesh = veilMesh, MaterialOverride = Stage.Shade("veil"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = lightMesh, MaterialOverride = Stage.Shade("shine"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var g = Stage.Shade("glow");
        g.SetShaderParameter("strength", 1.9f);
        AddChild(new MeshInstance3D { Mesh = glowMesh, MaterialOverride = g, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private void Burst(Vector2d at, double z, int count, Color col, double speed, double life)
    {
        for (int i = 0; i < count; i++)
        {
            double a = rng.NextDouble() * Math.PI * 2;
            double v = speed * (0.35 + 0.65 * rng.NextDouble());
            sparks.Add((new(at.x, at.y, z), new(Math.Cos(a) * v, Math.Sin(a) * v, speed * (0.2 + 0.6 * rng.NextDouble())), 0, life * (0.5 + 0.5 * rng.NextDouble()), col, 0.018 + 0.022 * rng.NextDouble()));
        }
    }

    public void Tell(BoilerFight f, BoilerEvent e)
    {
        switch (e.Kind)
        {
            case BoilerEventKind.SlitBurns:
                burnFlash = 0.24;
                lastSlit = f.SlitShape;
                Burst(e.At, f.LanternZ, 16, new Color(1.0f, 0.82f, 0.42f), 3.2, 0.32);
                break;
            case BoilerEventKind.SlitHot:
                Burst(e.At, 1.0, 34, new Color(1.2f, 1.15f, 1.0f), 5.5, 0.45);
                break;
            case BoilerEventKind.GhostSplit:
                Burst(e.At, 1.0, 36, new Color(0.55f, 0.90f, 1.2f), 4.6, 0.55);
                break;
            case BoilerEventKind.ShadowPinned:
                Burst(e.At, 0.35, 28, new Color(0.62f, 0.38f, 1.2f), 3.8, 0.48);
                break;
            case BoilerEventKind.PinSlam:
                Burst(e.At, 0.9, 26, new Color(1.0f, 0.72f, 0.35f), 4.8, 0.40);
                break;
            case BoilerEventKind.PinBroken:
                Burst(e.At, 0.6, 22, new Color(0.75f, 0.45f, 1.1f), 4.2, 0.38);
                break;
            case BoilerEventKind.LanternSpark:
                Burst(e.At, 0.95, 16, new Color(1.0f, 0.78f, 0.32f), 2.8, 0.30);
                break;
            case BoilerEventKind.LanternRelit:
                Burst(e.At, 1.05, 32, new Color(1.1f, 0.88f, 0.45f), 4.2, 0.45);
                break;
            case BoilerEventKind.LanternSnuffed:
                Burst(e.At, 0.35, 24, new Color(0.42f, 0.46f, 0.60f), 2.4, 0.55);
                break;
            case BoilerEventKind.PressureBurst:
                Burst(e.At, 1.1, 44, new Color(1.2f, 0.72f, 0.28f), 6.2, 0.45);
                break;
            case BoilerEventKind.MothHitKuster:
                Burst(e.At, 1.4, 42, new Color(0.45f, 0.92f, 1.2f), 5.4, 0.55);
                break;
            case BoilerEventKind.KusterReflected:
                Burst(e.At, 1.2, 20, new Color(1.1f, 0.96f, 0.65f), 4.5, 0.35);
                break;
            case BoilerEventKind.KusterPlateOff:
                Burst(e.At, 1.2, 38, new Color(1.0f, 0.68f, 0.28f), 5.6, 0.50);
                break;
            case BoilerEventKind.KusterPoleCut:
                Burst(e.At, 1.0, 34, new Color(0.95f, 0.92f, 0.75f), 5.2, 0.42);
                break;
            case BoilerEventKind.Hurt:
                Burst(e.At, 0.9, 26, new Color(1.0f, 0.18f, 0.12f), 4.0, 0.45);
                break;
        }
    }

    public void Step(double dt, BoilerFight f)
    {
        clock += dt;
        burnFlash = Math.Max(0, burnFlash - dt);
        if (f.Shading && f.Pressure > 0.35 && rng.NextDouble() < f.Pressure * 0.45)
            Burst(f.LanternPos, f.LanternZ, 1, new Color(1.1f, 0.76f, 0.28f), 1.8, 0.28);

        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var s = sparks[i];
            s.Age += dt;
            if (s.Age >= s.Life) { sparks.RemoveAt(i); continue; }
            s.Vel = new Vector3d(s.Vel.x * Math.Exp(-2.2 * dt), s.Vel.y * Math.Exp(-2.2 * dt), s.Vel.z - 6.5 * dt);
            s.At += s.Vel * dt;
            if (s.At.z < 0.06) (s.At.z, s.Vel.z) = (0.06, -0.35 * s.Vel.z);
            sparks[i] = s;
        }
    }

    public void Draw(BoilerFight f, Vector2d aimWorld, Vector3 camPos)
    {
        lightBin.Clear();
        veilBin.Clear();
        glowBin.Clear();

        var eye3 = new Vector3d(camPos.X, -camPos.Z, camPos.Y);

        // 1. Diegetic dust-beam preview ("watch-face glint"): warm aim thread + bright bounce beam & mirror glint ring!
        if (f.CanCastLight)
        {
            var preview = f.AimPreview(aimWorld);
            bool hasBounce = preview.Count > 1;
            for (int i = 0; i < preview.Count; i++)
            {
                var leg = preview[i];
                float a = i == 0 ? (hasBounce ? 0.26f : 0.14f) : leg.Hot ? 0.62f : leg.Weak ? 0.26f : 0.42f;
                Color c = leg.Hot ? new Color(1.25f, 1.20f, 0.96f, a) : new Color(1.0f, 0.82f, 0.42f, a);
                DrawRibbon(lightBin, leg.From, leg.To, 0.10, leg.Hot ? 1.55 : 1.15, c);
                if (i + 1 < preview.Count)
                {
                    // Glint bead right on the mirror surface where the beam reflects
                    var gp = new Vector3d(leg.To.x, leg.To.y, 1.05);
                    var gc = preview[i + 1].Hot ? new Color(1.5f, 1.45f, 1.15f) : new Color(1.25f, 0.95f, 0.45f);
                    Hunter3D.Ring(glowBin, gp - new Vector3d(0, 0, 0.10), gp + new Vector3d(0, 0, 0.10), 0.10, 0.04, gc, 6);
                }
            }
        }

        // 2. Charging slit line & burning 3D vertical light curtains!
        if (f.Charging > 0)
        {
            float chargeU = (float)(1 - f.Charging / BoilerFight.SlitCharge);
            foreach (var leg in f.SlitLegs)
            {
                Color c = leg.Hot ? new Color(1.3f, 1.25f, 1.05f, 0.30f + 0.60f * chargeU) : new Color(1.0f, 0.84f, 0.44f, 0.25f + 0.50f * chargeU);
                DrawRibbon(lightBin, leg.From, leg.To, 0.09, 1.75, c);
            }
        }
        if (burnFlash > 0)
        {
            float a = (float)(burnFlash / 0.24);
            foreach (var patch in lastSlit)
            {
                Color floorCol = patch.Hot ? new Color(1.6f, 1.55f, 1.35f, 0.95f * a) : new Color(1.2f, 0.88f, 0.42f, (patch.Weak ? 0.45f : 0.82f) * a);
                FillFloorPoly(lightBin, patch.Shape, 0.088, floorCol);
                ExtrudeCurtain(lightBin, patch.Shape.Outer, 0.088, patch.Hot ? 2.25 : 1.75, floorCol * new Color(1, 1, 1, 0.55f));
            }
        }

        // 3. Vertical 3D Light Ring cage (visibly broken wherever pillars cast gaps!)
        if (f.RingLeft > 0)
        {
            float fade = (float)Math.Min(1.0, f.RingLeft / 0.9);
            Color rc = f.Held ? new Color(1.25f, 0.95f, 0.42f, 0.76f * fade) : new Color(1.0f, 0.74f, 0.35f, 0.56f * fade);
            foreach (var piece in f.Ring)
            {
                FillFloorPoly(lightBin, piece, 0.082, rc);
                ExtrudeCurtain(lightBin, piece.Outer, 0.082, f.Held ? 1.75 : 1.30, new Color(rc.R, rc.G, rc.B, rc.A * 0.50f));
            }
        }

        // 4. Pitch-violet shutter shadow wedge (Space)
        if (f.Shading)
        {
            var wedge = new GeneralPolygon2d(f.ShadowWedge());
            FillFloorPoly(veilBin, wedge, 0.076, new Color(0.06f, 0.04f, 0.14f, 0.72f));
            ExtrudeCurtain(veilBin, wedge.Outer, 0.076, 1.45, new Color(0.05f, 0.03f, 0.12f, 0.34f));
        }

        // 5. Wall-reaching enemy floor shadows & hunter floor body shadow (outlined subtly in violet so pinnable shadows read clearly!)
        if (f.HunterBodyShadow != null)
            FillFloorPoly(veilBin, new GeneralPolygon2d(f.HunterBodyShadow), 0.068, new Color(0.05f, 0.03f, 0.12f, 0.62f));
        if (f.GhostShadow != null)
        {
            FillFloorPoly(veilBin, new GeneralPolygon2d(f.GhostShadow), 0.072, new Color(0.08f, 0.04f, 0.22f, 0.74f));
            ExtrudeCurtain(lightBin, f.GhostShadow, 0.074, 0.22, new Color(0.42f, 0.26f, 0.85f, 0.32f));
        }
        if (f.KusterShadow != null)
        {
            FillFloorPoly(veilBin, new GeneralPolygon2d(f.KusterShadow), 0.072, new Color(0.08f, 0.04f, 0.22f, 0.74f));
            ExtrudeCurtain(lightBin, f.KusterShadow, 0.074, 0.22, new Color(0.42f, 0.26f, 0.85f, 0.32f));
        }

        // 6. Taut vibrating shadow-pin sinew between planted blade and pinned enemy!
        if (f.Pin is { } pin && f.Blade is { } pinBlade)
        {
            var enemyPos = pin.Target == 0 ? f.Ghost : f.Kuster?.Position ?? f.Ghost;
            double tension = Math.Clamp(pin.Strain / BoilerFight.PinMaxStrain, 0, 1);
            var a = new Vector3d(pinBlade.Center.x, pinBlade.Center.y, 0.28);
            var b = new Vector3d(enemyPos.x, enemyPos.y, 0.38);
            var perp = (enemyPos - pinBlade.Center).Length > 1e-4 ? (enemyPos - pinBlade.Center).Normalized.Perp : new Vector2d(0, 1);
            double vib = (0.03 + 0.09 * tension) * Math.Sin(clock * (22 + 35 * tension));
            var mid = (a + b) * 0.5 + new Vector3d(perp.x * vib, perp.y * vib, 0.05);
            Color sinewCol = new Color(0.55f, 0.30f, 1.05f).Lerp(new Color(1.5f, 0.85f, 0.32f), (float)tension);
            Hunter3D.Ring(glowBin, a, mid, 0.038, 0.028, sinewCol, 6);
            Hunter3D.Ring(glowBin, mid, b, 0.028, 0.038, sinewCol, 6);
            // Also draw a faint lantern-to-blade sight guideline showing the swing axis
            DrawRibbon(lightBin, f.LanternPos, pinBlade.Center, 0.09, 0.28, new Color(0.62f, 0.45f, 1.0f, 0.30f));
        }

        // 7. Glowing & Frozen Projectiles
        foreach (var ball in f.Balls)
        {
            double jitter = ball.Frozen ? 0.035 * Math.Sin(clock * 48 + ball.At.x * 7) : 0;
            var bc = new Vector3d(ball.At.x + jitter, ball.At.y - jitter, 0.95);
            Color col = ball.Frozen ? new Color(0.42f, 0.62f, 1.4f) : ball.Turned ? new Color(1.5f, 1.3f, 0.65f) : new Color(1.25f, 0.65f, 0.22f);
            Hunter3D.Ring(glowBin, bc - new Vector3d(0, 0, 0.16), bc + new Vector3d(0, 0, 0.16), 0.16, 0.12, col, 8);
        }

        // 8. Laser-pointer reflection hotspots (explains visually why the moth dives onto copper/Küster!)
        foreach (var h in f.Hotspots)
        {
            float alpha = (float)Math.Clamp(h.Life / 1.5, 0, 1);
            double z = h.OnKuster ? 1.35 : 1.05;
            var hc = new Vector3d(h.At.x, h.At.y, z);
            double r = 0.16 + 0.06 * Math.Sin(clock * 16);
            Hunter3D.Ring(glowBin, hc - new Vector3d(0, 0, r), hc + new Vector3d(0, 0, r), r * 0.7, 0.02, new Color(1.4f * alpha, 1.25f * alpha, 0.72f * alpha), 8);
        }

        // 9. Physical sabre slash smear when lantern is placed/out
        if (f.SabreSwingLeft > 0)
        {
            float alpha = (float)(f.SabreSwingLeft / 0.22);
            double baseA = Math.Atan2(f.SabreSwingDir.y, f.SabreSwingDir.x);
            for (int i = 0; i < 8; i++)
            {
                double a0 = baseA - 0.95 + 1.90 * i / 8.0, a1 = baseA - 0.95 + 1.90 * (i + 1) / 8.0;
                Vector3d p0 = new(f.Hunter.x + Math.Cos(a0) * 0.65, f.Hunter.y + Math.Sin(a0) * 0.65, 0.95);
                Vector3d p1 = new(f.Hunter.x + Math.Cos(a0) * BoilerFight.SabreReach, f.Hunter.y + Math.Sin(a0) * BoilerFight.SabreReach, 0.95);
                Vector3d q1 = new(f.Hunter.x + Math.Cos(a1) * BoilerFight.SabreReach, f.Hunter.y + Math.Sin(a1) * BoilerFight.SabreReach, 0.95);
                Vector3d q0 = new(f.Hunter.x + Math.Cos(a1) * 0.65, f.Hunter.y + Math.Sin(a1) * 0.65, 0.95);
                Color c = new(0.95f, 0.92f, 0.80f, 0.55f * alpha);
                lightBin.Tri(p0, p1, q1, Vector3d.AxisZ, new Color(c, 0), c, c);
                lightBin.Tri(p0, q1, q0, Vector3d.AxisZ, new Color(c, 0), c, new Color(c, 0));
            }
        }

        // 10. Diegetic life-ring around the lantern (3 amber arcs for 3 lives + pressure glow — zero HUD bars!)
        DrawLanternDiegeticRing(f, eye3);

        // 11. Sparks (relight flint sparks, pressure leaks, reflections, impacts)
        foreach (var s in sparks)
        {
            float left = (float)(1 - s.Age / s.Life);
            Color c = new(s.Col.R, s.Col.G, s.Col.B, left);
            var tail = s.At - s.Vel * 0.025;
            var across = (tail - s.At).Cross(eye3 - s.At);
            across = across.Length > 1e-6 ? across.Normalized * s.Size : new Vector3d(s.Size, 0, 0);
            lightBin.Tri(s.At + across, s.At - across, tail, eye3 - s.At, c, c, new Color(c, 0));
        }

        // 12. Optional exact rule debug overlay (H key)
        if (ShowDebug)
            ExtrudeCurtain(lightBin, f.Seen, 0.09, 0.24, new Color(0.4f, 1.0f, 0.6f, 0.45f));

        lightBin.Commit(lightMesh);
        veilBin.Commit(veilMesh);
        glowBin.Commit(glowMesh);
    }

    private void DrawLanternDiegeticRing(BoilerFight f, Vector3d eye3)
    {
        var c = new Vector3d(f.LanternPos.x, f.LanternPos.y, f.LanternZ + 0.05);
        var toEye = (eye3 - c).Normalized;
        var side = toEye.Cross(Vector3d.AxisZ);
        if (side.Length < 1e-5) side = new Vector3d(1, 0, 0);
        side.Normalize();
        var up = side.Cross(toEye);
        double r = 0.22;
        for (int life = 0; life < BoilerFight.Lives; life++)
        {
            bool alive = life < f.Life;
            double a0 = Math.PI * 2 * life / BoilerFight.Lives + 0.14;
            double a1 = Math.PI * 2 * (life + 1) / BoilerFight.Lives - 0.14;
            Color col = alive
                ? (f.Relighting ? new Color(1.0f, 0.52f, 0.18f) : f.Pressure > 0.45 ? new Color(1.4f, 1.15f, 0.55f) : new Color(1.0f, 0.78f, 0.34f))
                : new Color(0.14f, 0.12f, 0.15f);
            for (int k = 0; k < 6; k++)
            {
                double t0 = a0 + (a1 - a0) * k / 6.0, t1 = a0 + (a1 - a0) * (k + 1) / 6.0;
                Vector3d On(double a, double rad) => c + (up * Math.Cos(a) + side * Math.Sin(a)) * rad;
                double w = alive ? 0.015 : 0.006;
                glowBin.Tri(On(t0, r - w), On(t1, r - w), On(t1, r + w), toEye, col);
                glowBin.Tri(On(t0, r - w), On(t1, r + w), On(t0, r + w), toEye, col);
            }
        }
    }

    private static void DrawRibbon(MeshBin bin, Vector2d a, Vector2d b, double z0, double z1, Color c)
    {
        var d = b - a;
        if (d.Length < 1e-4) return;
        var n = new Vector3d(d.y, -d.x, 0).Normalized;
        Vector3d p0 = new(a.x, a.y, z0), p1 = new(b.x, b.y, z0), q1 = new(b.x, b.y, z1), q0 = new(a.x, a.y, z1);
        bin.Tri(p0, p1, q1, n, c, c, new Color(c, 0));
        bin.Tri(p0, q1, q0, n, c, new Color(c, 0), new Color(c, 0));
        bin.Tri(p0, q1, p1, -n, c, new Color(c, 0), c);
        bin.Tri(p0, q0, q1, -n, c, new Color(c, 0), new Color(c, 0));
    }

    private static void ExtrudeCurtain(MeshBin bin, Polygon2d poly, double z0, double z1, Color c)
    {
        for (int i = 0; i < poly.VertexCount; i++)
            DrawRibbon(bin, poly[i], poly[(i + 1) % poly.VertexCount], z0, z1, c);
    }

    private static void FillFloorPoly(MeshBin bin, GeneralPolygon2d gp, double z, Color c)
    {
        var tri = Triangulate(gp);
        if (tri == null) return;
        foreach (var t in tri.Triangles)
        {
            Vector2d a = tri.Positions[t.a], b = tri.Positions[t.b], d = tri.Positions[t.c];
            bin.Tri(new(a.x, a.y, z), new(b.x, b.y, z), new(d.x, d.y, z), Vector3d.AxisZ, c);
        }
    }
}
