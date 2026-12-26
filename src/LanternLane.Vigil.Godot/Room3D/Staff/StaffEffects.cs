using Godot;
using g3;
using LanternLane.Vigil.Core.Staff;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// High-readability 3D VFX for the Staff Arena:
/// - Unmistakable floor telegraphs on every enemy attack (red-amber fill -> blazing white-gold PARRY flash!),
/// - Bright spinning golden Parry barrier ring &amp; shockwaves,
/// - Snappy quarterstaff sweep &amp; cyan-gold Charged Launch comet cone,
/// - Speed wind-streaks when dashing or sprinting with Charges,
/// - Blazing comet trails on Launched enemies &amp; fiery/reflected orbs,
/// - Expanding Domino / Friendly-Fire shockwave rings and directional red hurt indicator.
/// </summary>
public sealed partial class StaffEffects : Node3D
{
    private readonly MeshBin lightBin = new(), glowBin = new();
    private readonly ArrayMesh lightMesh = new(), glowMesh = new();
    private readonly List<(Vector3d At, Vector3d Vel, double Age, double Life, Color Col, double Size)> sparks = new();
    private readonly List<(Vector2d At, double MaxR, double Age, double Life, Color Col)> rings = new();
    private readonly List<(Vector2d From, Vector2d To, double Age, double Life, Color Col)> trails = new();
    private readonly Random rng = new(11);
    private Vector2d lastHunter;
    private double clock, hurtDirTimer;
    private Vector2d hurtFrom;

    public StaffEffects()
    {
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
            sparks.Add((new(at.x, at.y, z), new(Math.Cos(a) * v, Math.Sin(a) * v, speed * (0.25 + 0.55 * rng.NextDouble())), 0, life * (0.55 + 0.45 * rng.NextDouble()), col, 0.024 + 0.026 * rng.NextDouble()));
        }
    }

    private void RingWave(Vector2d at, double maxR, double life, Color col) =>
        rings.Add((at, maxR, 0, life, col));

    public void Tell(StaffFight f, StaffEvent e)
    {
        switch (e.Kind)
        {
            case StaffEventKind.Dash:
                RingWave(e.At, 1.35, 0.22, new Color(0.70f, 0.95f, 1.25f));
                Burst(e.At, 0.5, 14, new Color(0.85f, 0.96f, 1.2f), 4.5, 0.26);
                break;
            case StaffEventKind.ParryStart:
                RingWave(e.At, StaffFight.ParryRadius, 0.24, new Color(1.1f, 0.92f, 0.42f));
                break;
            case StaffEventKind.ParrySuccess:
                RingWave(e.At, 3.4, 0.36, new Color(1.5f, 1.35f, 0.55f));
                Burst(e.At, 1.1, 38, new Color(1.5f, 1.25f, 0.45f), 7.5, 0.42);
                break;
            case StaffEventKind.ParryOrbReflect:
            case StaffEventKind.ParryChargerDeflect:
                RingWave(e.At, 2.8, 0.30, new Color(0.55f, 1.25f, 1.5f));
                Burst(e.At, 1.0, 28, new Color(0.55f, 1.25f, 1.5f), 6.8, 0.38);
                break;
            case StaffEventKind.ChargedLaunch:
                RingWave(e.At, 3.0, 0.32, new Color(0.45f, 1.15f, 1.5f));
                Burst(e.At, 1.0, 36, new Color(0.65f, 1.25f, 1.5f), 7.2, 0.42);
                break;
            case StaffEventKind.Strike:
                if (e.Amount > 0) Burst(e.At, 1.0, 14, new Color(1.2f, 0.95f, 0.55f), 4.5, 0.28);
                break;
            case StaffEventKind.DominoCrash:
                RingWave(e.At, 4.2, 0.44, new Color(0.55f, 1.35f, 1.6f));
                RingWave(e.At, 2.8, 0.30, new Color(1.5f, 1.15f, 0.42f));
                Burst(e.At, 1.05, 52, new Color(1.3f, 1.15f, 0.55f), 8.5, 0.52);
                break;
            case StaffEventKind.FriendlyFireHit:
                RingWave(e.At, 3.4, 0.36, new Color(1.45f, 0.85f, 0.28f));
                Burst(e.At, 1.0, 32, new Color(1.4f, 0.78f, 0.25f), 6.8, 0.44);
                break;
            case StaffEventKind.WallSlam:
                RingWave(e.At, 2.4, 0.32, new Color(1.25f, 0.82f, 0.42f));
                Burst(e.At, 1.0, 30, new Color(0.85f, 0.80f, 0.75f), 6.0, 0.45);
                break;
            case StaffEventKind.OrbExplode:
                RingWave(e.At, StaffFight.OrbBlastRadius, 0.34, e.Amount >= 2 ? new Color(0.55f, 1.25f, 1.6f) : new Color(1.4f, 0.58f, 0.16f));
                Burst(e.At, 0.95, 34, e.Amount >= 2 ? new Color(0.65f, 1.3f, 1.6f) : new Color(1.5f, 0.65f, 0.18f), 7.0, 0.42);
                break;
            case StaffEventKind.EnemyKilled:
                RingWave(e.At, 2.2, 0.35, new Color(1.3f, 1.15f, 0.75f));
                Burst(e.At, 1.0, 38, new Color(1.3f, 0.95f, 0.45f), 6.2, 0.52);
                break;
            case StaffEventKind.HunterHurt:
                hurtDirTimer = 0.65;
                hurtFrom = f.LastHurtFrom;
                RingWave(e.At, 2.2, 0.32, new Color(1.5f, 0.20f, 0.14f));
                Burst(e.At, 1.0, 28, new Color(1.5f, 0.22f, 0.14f), 5.5, 0.42);
                break;
        }
    }

    public void Step(double dt, StaffFight f)
    {
        clock += dt;
        hurtDirTimer = Math.Max(0, hurtDirTimer - dt);

        // Speed wind-streaks while dashing or moving fast with Parry Charges!
        if (lastHunter.LengthSquared > 1e-6 && (f.Dashing || (f.Charge > 0 && f.HunterVelocity.Length > 4.5)))
        {
            if (f.Hunter.Distance(lastHunter) > 0.05)
            {
                Color tc = f.Dashing ? new Color(0.65f, 1.15f, 1.45f, 0.75f) : new Color(1.25f, 0.95f, 0.45f, 0.42f);
                trails.Add((lastHunter, f.Hunter, 0, f.Dashing ? 0.24 : 0.16, tc));
            }
        }
        lastHunter = f.Hunter;

        // Kinetic comet trails behind every Launched flying enemy!
        foreach (var e in f.Enemies)
        {
            if (!e.Alive || e.State != StaffEnemyState.Launched) continue;
            var back = e.Position - e.Velocity * (dt * 1.4);
            trails.Add((back, e.Position, 0, 0.24, new Color(0.50f, 1.25f, 1.55f, 0.85f)));
            if (rng.NextDouble() < 0.75)
                Burst(e.Position, 0.85, 1, new Color(0.65f, 1.30f, 1.55f), 2.8, 0.24);
        }

        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var s = sparks[i];
            s.Age += dt;
            if (s.Age >= s.Life) { sparks.RemoveAt(i); continue; }
            s.Vel = new Vector3d(s.Vel.x * Math.Exp(-2.8 * dt), s.Vel.y * Math.Exp(-2.8 * dt), s.Vel.z - 8.0 * dt);
            s.At += s.Vel * dt;
            if (s.At.z < 0.06) (s.At.z, s.Vel.z) = (0.06, -0.35 * s.Vel.z);
            sparks[i] = s;
        }
        for (int i = rings.Count - 1; i >= 0; i--)
        {
            var r = rings[i];
            r.Age += dt;
            if (r.Age >= r.Life) rings.RemoveAt(i);
            else rings[i] = r;
        }
        for (int i = trails.Count - 1; i >= 0; i--)
        {
            var t = trails[i];
            t.Age += dt;
            if (t.Age >= t.Life) trails.RemoveAt(i);
            else trails[i] = t;
        }
    }

    public void Draw(StaffFight f, Vector3 camPos)
    {
        lightBin.Clear();
        glowBin.Clear();
        var eye3 = new Vector3d(camPos.X, -camPos.Z, camPos.Y);

        // 1. BOLD UNMISTAKABLE GROUND TELEGRAPHS (Zero mystery deaths!)
        foreach (var e in f.Enemies)
        {
            if (!e.Alive) continue;
            if (e.State == StaffEnemyState.Spawn)
                DrawSpawnBeacon(e);
            else if (e.Kind == StaffEnemyKind.Charger && e.State is StaffEnemyState.Windup or StaffEnemyState.Attack)
                DrawChargerLane(e);
            else if (e.Kind == StaffEnemyKind.Warden && e.State is StaffEnemyState.Windup or StaffEnemyState.Attack)
                DrawWardenWedge(e);
            else if (e.Kind == StaffEnemyKind.Slinger && e.State == StaffEnemyState.Windup)
                DrawSlingerSightline(e);
            else if (e.State == StaffEnemyState.Launched)
                DrawRingFloor(glowBin, e.Position, e.Radius + 0.25, 0.14, 0.12, new Color(0.55f, 1.3f, 1.6f));
        }

        // 2. Subtle cursor launch-guide line when holding Charge (shows EXACTLY where a Charged Launch will fly!)
        if (f.Charge > 0 && !f.Over)
        {
            var to = f.AimPoint;
            var seg = to - f.Hunter;
            double len = Math.Min(seg.Length, 7.5);
            if (len > 0.6)
                DrawFloorBeam(lightBin, f.Hunter + f.Aim * 0.7, f.Hunter + f.Aim * len, 0.08, 0.055, new Color(0.55f, 1.20f, 1.50f, 0.28f));
        }

        // 3. Active Staff Parry Ring (bright golden barrier around the hunter!)
        if (f.ParryLeft > 0)
        {
            float fade = (float)Math.Clamp(f.ParryLeft / StaffFight.ParryActiveTime, 0.35, 1.0);
            DrawRingFloor(glowBin, f.Hunter, StaffFight.ParryRadius, 0.14, 0.08, new Color(1.45f * fade, 1.22f * fade, 0.45f * fade));
            DrawRingFloor(lightBin, f.Hunter, StaffFight.ParryRadius - 0.12, 0.35, 0.06, new Color(1.25f, 1.05f, 0.42f, 0.30f * fade));
        }

        // 4. Staff Strike & Charged Launch Sweeping Arc Smear
        if (f.StrikeLeft > 0)
        {
            float alpha = (float)(f.StrikeLeft / StaffFight.StrikeSwingTime);
            double reach = f.StrikeWasCharged ? StaffFight.ChargedReach : StaffFight.LightReach;
            double baseA = Math.Atan2(f.StrikeDir.y, f.StrikeDir.x);
            Color c = f.StrikeWasCharged
                ? new Color(0.55f, 1.35f, 1.65f, 0.85f * alpha)
                : new Color(1.20f, 0.96f, 0.56f, 0.62f * alpha);
            DrawArcSmear(lightBin, f.Hunter, baseA, 1.28, 0.65, reach, 0.96, c);
        }

        // 5. Blazing Fire-Orbs & Electric Cyan Reflected Orbs
        foreach (var orb in f.Orbs)
        {
            var oc = new Vector3d(orb.Position.x, orb.Position.y, 1.05);
            Color core = orb.Reflected ? new Color(0.65f, 1.45f, 1.85f) : new Color(1.65f, 0.72f, 0.18f);
            Color rim = orb.Reflected ? new Color(0.45f, 1.15f, 1.55f, 0.65f) : new Color(1.35f, 0.42f, 0.12f, 0.55f);
            Hunter3D.Ring(glowBin, oc - new Vector3d(0, 0, 0.28), oc + new Vector3d(0, 0, 0.28), 0.30, 0.16, core, 10);
            var tail = orb.Position - orb.Velocity.Normalized * 1.1;
            DrawFloorBeam(lightBin, tail, orb.Position, 0.26, 0.95, rim);
            DrawRingFloor(lightBin, orb.Position, 0.45, 0.10, 0.05, rim);
        }

        // 6. Expanding shockwave rings (Parry, Domino, Friendly Fire, Wall Slam)
        foreach (var r in rings)
        {
            double u = r.Age / r.Life;
            double rad = 0.35 + (r.MaxR - 0.35) * (1 - (1 - u) * (1 - u));
            float a = (float)(1 - u);
            DrawRingFloor(glowBin, r.At, rad, 0.14 + 0.12 * a, 0.08, new Color(r.Col.R * a, r.Col.G * a, r.Col.B * a));
        }

        // 7. Speed & Launched-Enemy kinetic trails
        foreach (var t in trails)
        {
            float a = (float)(1 - t.Age / t.Life);
            DrawFloorBeam(lightBin, t.From, t.To, 0.18, 0.85, new Color(t.Col.R, t.Col.G, t.Col.B, t.Col.A * a));
        }

        // 8. Directional red hurt chevron (shows IMMEDIATELY which direction hit you!)
        if (hurtDirTimer > 0)
        {
            float a = (float)(hurtDirTimer / 0.65);
            var toSrc = hurtFrom - f.Hunter;
            double ang = toSrc.Length > 1e-4 ? Math.Atan2(toSrc.y, toSrc.x) : 0;
            DrawArcSmear(lightBin, f.Hunter, ang, 0.70, 0.70, 1.55, 0.10, new Color(1.5f, 0.16f, 0.12f, 0.82f * a));
        }

        // 9. Sparks
        foreach (var s in sparks)
        {
            float left = (float)(1 - s.Age / s.Life);
            Color c = new(s.Col.R, s.Col.G, s.Col.B, left);
            var tail = s.At - s.Vel * 0.025;
            var across = (tail - s.At).Cross(eye3 - s.At);
            across = across.Length > 1e-6 ? across.Normalized * s.Size : new Vector3d(s.Size, 0, 0);
            lightBin.Tri(s.At + across, s.At - across, tail, eye3 - s.At, c, c, new Color(c, 0));
        }

        lightBin.Commit(lightMesh);
        glowBin.Commit(glowMesh);
    }

    private void DrawSpawnBeacon(StaffEnemy e)
    {
        double u = Math.Clamp(e.StateTime / 0.65, 0, 1);
        double rad = 1.4 - 0.75 * u;
        DrawRingFloor(glowBin, e.Position, rad, 0.12, 0.06, new Color(1.25f, 0.88f, 0.35f));
    }

    private void DrawChargerLane(StaffEnemy e)
    {
        double remain = e.State == StaffEnemyState.Attack ? Math.Max(0.8, e.AttackLength - e.AttackMoved) : e.AttackLength;
        double hw = StaffFight.ChargerLaneHalfWidth;
        bool parryFlash = e.InParryFlashWindow || e.State == StaffEnemyState.Attack;

        Color borderCol = parryFlash ? new Color(1.65f, 1.48f, 0.65f) : new Color(1.35f, 0.28f, 0.16f);
        Color fillCol = parryFlash ? new Color(1.55f, 1.25f, 0.45f, 0.50f) : new Color(1.25f, 0.22f, 0.14f, 0.32f);

        var start = e.Position;
        var end = e.Position + e.AttackDir * remain;
        var perp = e.AttackDir.Perp * hw;

        // Outer lane boundary
        DrawFloorQuad(lightBin, start - perp, start + perp, end + perp, end - perp, 0.045, fillCol * new Color(1, 1, 1, 0.55f));
        // Filling charge bar sweeping forward inside the lane!
        double fillFrac = e.State == StaffEnemyState.Attack ? 1.0 : e.WindupProgress;
        var fillEnd = start + e.AttackDir * (remain * fillFrac);
        DrawFloorQuad(lightBin, start - perp * 0.88, start + perp * 0.88, fillEnd + perp * 0.88, fillEnd - perp * 0.88, 0.052, fillCol);

        // Crisp glowing rails on both sides + tip arrow
        DrawFloorBeam(glowBin, start - perp, end - perp, 0.055, 0.06, borderCol);
        DrawFloorBeam(glowBin, start + perp, end + perp, 0.055, 0.06, borderCol);
        DrawFloorBeam(glowBin, end - perp, end + perp, 0.065, 0.06, borderCol);
    }

    private void DrawWardenWedge(StaffEnemy e)
    {
        double halfAng = Math.Acos(StaffFight.WardenSweepArcCos);
        double baseA = Math.Atan2(e.AttackDir.y, e.AttackDir.x);
        double reach = StaffFight.WardenSweepReach;
        bool parryFlash = e.InParryFlashWindow || e.State == StaffEnemyState.Attack;

        Color baseCol = parryFlash ? new Color(1.60f, 1.38f, 0.55f, 0.42f) : new Color(1.25f, 0.24f, 0.14f, 0.26f);
        Color fillCol = parryFlash ? new Color(1.70f, 1.50f, 0.72f, 0.65f) : new Color(1.40f, 0.35f, 0.16f, 0.44f);
        Color rimCol = parryFlash ? new Color(1.75f, 1.60f, 0.82f) : new Color(1.45f, 0.36f, 0.18f);

        // Outer full-reach wedge footprint
        DrawArcSmear(lightBin, e.Position, baseA, halfAng, 0.40, reach, 0.046, baseCol);
        // Inner filling sweep wave expanding radially from 0 -> 100%!
        double prog = e.State == StaffEnemyState.Attack ? 1.0 : e.WindupProgress;
        DrawArcSmear(lightBin, e.Position, baseA, halfAng, 0.40, 0.40 + (reach - 0.40) * prog, 0.054, fillCol);

        // Bright glowing outer arc rim
        const int segs = 14;
        for (int i = 0; i < segs; i++)
        {
            double a0 = baseA - halfAng + 2 * halfAng * i / segs;
            double a1 = baseA - halfAng + 2 * halfAng * (i + 1) / segs;
            DrawFloorBeam(glowBin, e.Position + new Vector2d(Math.Cos(a0), Math.Sin(a0)) * reach,
                e.Position + new Vector2d(Math.Cos(a1), Math.Sin(a1)) * reach, 0.06, 0.06, rimCol);
        }
    }

    private void DrawSlingerSightline(StaffEnemy e)
    {
        bool flash = e.InParryFlashWindow;
        Color c = flash ? new Color(1.7f, 1.55f, 0.85f) : new Color(1.45f, 0.62f, 0.16f);
        var from = e.Position + e.AttackDir * 0.45;
        var to = e.Position + e.AttackDir * 11.5;
        DrawFloorBeam(glowBin, from, to, flash ? 0.08 : 0.045, 0.95, c);
    }

    private static void DrawFloorQuad(MeshBin bin, Vector2d a, Vector2d b, Vector2d c, Vector2d d, double z, Color col)
    {
        bin.Tri(new(a.x, a.y, z), new(b.x, b.y, z), new(c.x, c.y, z), Vector3d.AxisZ, col);
        bin.Tri(new(a.x, a.y, z), new(c.x, c.y, z), new(d.x, d.y, z), Vector3d.AxisZ, col);
    }

    private static void DrawFloorBeam(MeshBin bin, Vector2d a, Vector2d b, double halfWidth, double z, Color col)
    {
        var d = b - a;
        if (d.Length < 1e-4) return;
        var p = d.Normalized.Perp * halfWidth;
        DrawFloorQuad(bin, a - p, a + p, b + p, b - p, z, col);
    }

    private static void DrawRingFloor(MeshBin bin, Vector2d center, double radius, double width, double z, Color col)
    {
        const int segs = 24;
        double r0 = Math.Max(0.05, radius - width * 0.5), r1 = radius + width * 0.5;
        for (int i = 0; i < segs; i++)
        {
            double a0 = i * Math.PI * 2 / segs, a1 = (i + 1) * Math.PI * 2 / segs;
            Vector2d u0 = new(Math.Cos(a0), Math.Sin(a0)), u1 = new(Math.Cos(a1), Math.Sin(a1));
            DrawFloorQuad(bin, center + u0 * r0, center + u0 * r1, center + u1 * r1, center + u1 * r0, z, col);
        }
    }

    private static void DrawArcSmear(MeshBin bin, Vector2d center, double baseAngle, double halfArc, double r0, double r1, double z, Color col)
    {
        const int segs = 12;
        for (int i = 0; i < segs; i++)
        {
            double a0 = baseAngle - halfArc + 2 * halfArc * i / segs;
            double a1 = baseAngle - halfArc + 2 * halfArc * (i + 1) / segs;
            Vector2d u0 = new(Math.Cos(a0), Math.Sin(a0)), u1 = new(Math.Cos(a1), Math.Sin(a1));
            DrawFloorQuad(bin, center + u0 * r0, center + u0 * r1, center + u1 * r1, center + u1 * r0, z, col);
        }
    }
}
