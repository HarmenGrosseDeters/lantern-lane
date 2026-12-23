using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// Practice players tailored to evaluate the blind Bell-Ringer against every row of the design-sheet table
/// (with human-like 0.2 s reaction delay and +/- 0.05 s timing jitter):
/// - <see cref="AlwaysDodgeThrough"/>: always dodges every toll/swing (same-answer bot; countered by DoubleToll).
/// - <see cref="BellAdapting"/>: mixes pillar sound shadows, salt-shield rings, dodges, and recovery attacks (target 65-90%).
/// - <see cref="LureAndBackCut"/>: the sheet's named tactic ("walk quietly, make a noise elsewhere, cut from behind", target >= 70%).
/// </summary>
public static class BellRingerBots
{
    private static double Get(Dictionary<string, double> m, string k, double d = 0) => m.TryGetValue(k, out var v) ? v : d;
    private static Vector2d Left(Vector2d v) => new(-v.y, v.x);

    private static DuelGhost? BellTarget(DuelSimulation s) =>
        s.Ghosts.FirstOrDefault(g => g.Alive && g.Kind == GhostKind.BellRinger) ??
        s.Ghosts.FirstOrDefault(g => g.Alive);

    /// <summary>Always tries to dodge through rings and swings; repeats one answer so Habit.DodgeThrough triggers DoubleToll.</summary>
    public static DuelInput AlwaysDodgeThrough(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = BellTarget(s);
        if (g == null) return DuelBots.Idle(s, r, m);

        // React to approaching sound ring with a dodge straight through it
        var ring = IncomingRing(s, r, m, leadTime: 0.10);
        if (ring != null)
        {
            var toward = (ring.Origin - s.Hunter).Length > 1e-4 ? (ring.Origin - s.Hunter).Normalized : new Vector2d(1, 0);
            return new DuelInput(toward, g.Position, Dodge: true);
        }

        // React to BellSwing windup with a dodge
        if (g.Mood == GhostMood.Windup && g.Attack?.Shape == AttackShape.BellSwing && g.Timer > 0.2)
        {
            double left = g.Attack.Windup - g.Timer;
            if (left <= 0.14 + Jitter(s, r, m, g))
            {
                var away = (s.Hunter - g.Position).Length > 1e-4 ? (s.Hunter - g.Position).Normalized : new Vector2d(-1, 0);
                return new DuelInput(away, g.Position, Dodge: true);
            }
        }

        var d = g.Position - s.Hunter;
        double dist = d.Length;
        if (dist < 1.85 && g.Mood != GhostMood.Windup)
            return new DuelInput(Vector2d.Zero, g.Position, Strike: true);
        return new DuelInput(dist > 1.5 ? NavDir(s, g.Position) : Vector2d.Zero, g.Position);
    }

    /// <summary>
    /// Adapting player: uses pillar/tomb sound shadows against Toll/DoubleToll, dodges single rings when caught in the open,
    /// steps back from BellSwing, and alternates strikes and flanking cuts in recovery windows.
    /// </summary>
    public static DuelInput BellAdapting(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = BellTarget(s);
        if (g == null) return DuelBots.Idle(s, r, m);

        // 1. Dodge an incoming sound ring when caught outside a pillar/tomb sound shadow or hunter salt shield (+/- 0.05 s human jitter)
        var ring = IncomingRing(s, r, m, leadTime: 0.08, jitterScale: 0.10);
        if (ring != null)
        {
            bool inShadow = ring.SoundField != null && !ring.SoundField.Contains(s.Hunter);
            bool shielded = s.Seal != null && s.Seal.HunterShield && s.Seal.Ring.Contains(s.Hunter);
            if (!inShadow && !shielded)
            {
                var dir = (ring.Origin - s.Hunter).Length > 1e-4 ? (ring.Origin - s.Hunter).Normalized : new Vector2d(1, 0);
                return new DuelInput(dir, g.Position, Dodge: true);
            }
        }

        // 2. During Toll / DoubleToll windup, slip behind the nearest pillar or tomb sound shadow (standard 0.2 s reaction delay)
        if (g.Mood == GhostMood.Windup && g.Attack != null && g.Timer > 0.20)
        {
            if (g.Attack.Shape is AttackShape.Toll or AttackShape.DoubleToll)
            {
                if (!s.InSoundShadow(g.Position, s.Hunter))
                {
                    var cover = NearestSoundShadowSpot(s, g.Position);
                    if (cover != null && (cover.Value - s.Hunter).Length < 3.1)
                        return new DuelInput(NavDir(s, cover.Value), g.Position);
                    if ((s.Hunter - g.Position).Length > 4.4)
                        return new DuelInput((s.Hunter - g.Position).Normalized, g.Position);
                }
                else
                {
                    return new DuelInput(Vector2d.Zero, g.Position);
                }
            }
            else if (g.Attack.Shape == AttackShape.BellSwing)
            {
                double dist = (s.Hunter - g.Position).Length;
                if (dist < 2.2)
                {
                    double left = g.Attack.Windup - g.Timer;
                    var away = (s.Hunter - g.Position).Normalized;
                    if (left <= 0.12 + Jitter(s, r, m, g) && dist < 1.85)
                        return new DuelInput((away + Left(away) * (r.NextDouble() < 0.5 ? 0.5 : -0.5)).Normalized, g.Position, Dodge: true);
                    return new DuelInput(away, g.Position);
                }
            }
        }

        // 3. Finish an in-progress cut cleanly
        if (s.State == HunterState.DrawCut)
        {
            var d2 = g.Position - s.Hunter;
            var side = d2.Length > 1e-4 ? Left(d2.Normalized) * 0.85 : new Vector2d(0, 0.85);
            return new DuelInput(Vector2d.Zero, g.Position + side * (Get(m, "cside", 1) > 0 ? 1 : -1), CutHeld: s.StateTime < 0.11);
        }

        // 4. Attack during recovery/stun openings and circle around flank (general adapting, not stealth back-cut mastery)
        var to = g.Position - s.Hunter;
        double d = to.Length;

        if (g.Mood == GhostMood.Stunned && d < 2.0)
            return new DuelInput(Vector2d.Zero, g.Position, Strike: true);

        if (d < 2.05 && s.State == HunterState.Free && (g.Mood == GhostMood.Recover || g.Mood == GhostMood.Search || g.Cooldown > 0.15))
        {
            double frontDot = d > 1e-4 ? (-to / d).Dot(g.Facing) : 1.0;
            // Use a drawn cut occasionally when flanking, otherwise quick strikes
            if (frontDot < 0.25 && Get(m, "nextCut") < s.Time)
            {
                m["nextCut"] = s.Time + 2.8;
                m["cside"] = -Get(m, "cside", 1);
                var side = Left(to.Normalized) * 0.85;
                return new DuelInput(Vector2d.Zero, g.Position - side * (Get(m, "cside", 1) > 0 ? 1 : -1), CutHeld: true);
            }
            if (d < 1.85)
                return new DuelInput(Vector2d.Zero, g.Position, Strike: true);
        }

        var desired = g.Position + Left(g.Facing) * (Get(m, "flank", 1) > 0 ? 1.8 : -1.8) - g.Facing * 0.35;
        if (s.Time > Get(m, "flipT")) { m["flipT"] = s.Time + 2.6; m["flank"] = -Get(m, "flank", 1); }
        desired = s.Level.ResolveCircleCollision(desired, DuelSimulation.HunterRadius + 0.12);
        return new DuelInput(NavDir(s, desired), g.Position);
    }

    /// <summary>
    /// Named tactic from the design sheet: "walk quietly, make a noise elsewhere, cut from behind."
    /// Sneaks with the shutter closed so the blind bell-ringer cannot track footsteps, lures her toward a noise
    /// (cutting a nearby pillar or striking once on one side, then slipping quietly behind her), lands a drawn cut
    /// from behind to trigger BackstabStun, and finishes with 2x double-damage blows while she is stunned.
    /// </summary>
    public static DuelInput LureAndBackCut(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = BellTarget(s);
        if (g == null) return DuelBots.Idle(s, r, m);

        // 1. Always respect an active sound ring (use pillar shadow first, else dodge through)
        var ring = IncomingRing(s, r, m, leadTime: 0.11);
        if (ring != null)
        {
            bool inShadow = ring.SoundField != null && !ring.SoundField.Contains(s.Hunter);
            if (!inShadow)
            {
                var dir = (ring.Origin - s.Hunter).Length > 1e-4 ? (ring.Origin - s.Hunter).Normalized : new Vector2d(1, 0);
                return new DuelInput(dir, g.Position, Dodge: true, ShutterHeld: true);
            }
            return new DuelInput(Vector2d.Zero, g.Position, ShutterHeld: true);
        }

        // 2. React to BellSwing or Toll windup
        if (g.Mood == GhostMood.Windup && g.Attack != null && g.Timer > 0.20)
        {
            if (g.Attack.Shape == AttackShape.BellSwing && (s.Hunter - g.Position).Length < 2.2)
            {
                var away = (s.Hunter - g.Position).Normalized;
                if (g.Attack.Windup - g.Timer <= 0.15)
                    return new DuelInput(away, g.Position, Dodge: true, ShutterHeld: true);
                return new DuelInput(away, g.Position, ShutterHeld: true);
            }
            if (g.Attack.Shape is AttackShape.Toll or AttackShape.DoubleToll && !s.InSoundShadow(g.Position, s.Hunter))
            {
                var cover = NearestSoundShadowSpot(s, g.Position);
                if (cover != null && (cover.Value - s.Hunter).Length < 3.4)
                    return new DuelInput(NavDir(s, cover.Value), g.Position, ShutterHeld: false);
            }
        }

        // 3. Complete drawn back-cut stroke
        if (s.State == HunterState.DrawCut)
        {
            var d2 = g.Position - s.Hunter;
            var side = d2.Length > 1e-4 ? Left(d2.Normalized) * 0.90 : new Vector2d(0, 0.90);
            return new DuelInput(Vector2d.Zero, g.Position + side, CutHeld: s.StateTime < 0.10, ShutterHeld: true);
        }

        var to = g.Position - s.Hunter;
        double dist = to.Length;
        double frontDot = dist > 1e-4 ? (-to / dist).Dot(g.Facing) : 1.0;

        // 4. While she is stunned from a back-cut, unload 2x double-damage strikes/cuts immediately!
        if (g.Mood == GhostMood.Stunned)
        {
            if (dist < 1.85)
                return new DuelInput(Vector2d.Zero, g.Position, Strike: true, ShutterHeld: true);
            return new DuelInput(NavDir(s, g.Position), g.Position, ShutterHeld: false);
        }

        // 5. If already behind her (outside front arc) and in cut reach, execute drawn cut from behind -> BackstabStun!
        if (frontDot < 0.0 && dist <= 2.15 && s.State == HunterState.Free)
        {
            var side = Left(to.Normalized) * -0.90;
            return new DuelInput(Vector2d.Zero, g.Position + side, CutHeld: true, ShutterHeld: true);
        }

        // 6. If she is facing us closely and NOT distracted by a lure (> 1.4 m away from us), lure her!
        bool distracted = (g.Knows - s.Hunter).Length > 1.8 && g.KnowsAge < 2.2;
        if (!distracted && dist < 5.2 && dist > 2.4 && frontDot > 0.2 && Get(m, "lureCd") < s.Time)
        {
            // Make a single strike noise at our current side, then immediately close shutter and sneak around behind!
            m["lureCd"] = s.Time + 2.8;
            m["flankSign"] = r.NextDouble() < 0.5 ? 1.0 : -1.0;
            return new DuelInput(Vector2d.Zero, g.Position, Strike: true, ShutterHeld: false);
        }

        // 7. Sneak quietly (ShutterHeld = true, unheard!) behind her back!
        double flankSign = Get(m, "flankSign", 1.0);
        var behindSpot = g.Position - g.Facing * 1.45;
        if (frontDot > 0.15)
        {
            // Arc around her flank outside her 1.7 m swing reach before closing in behind her
            var sideDir = Left(g.Facing) * flankSign;
            behindSpot = g.Position + sideDir * 2.2 - g.Facing * 0.8;
        }
        behindSpot = s.Level.ResolveCircleCollision(behindSpot, DuelSimulation.HunterRadius + 0.15);
        // Move fast while far (> 6 m), sneak silently (ShutterHeld = true) within hearing range!
        bool sneak = dist < 6.0;
        return new DuelInput(NavDir(s, behindSpot), g.Position, ShutterHeld: sneak);
    }

    private static SoundRing? IncomingRing(DuelSimulation s, Random r, Dictionary<string, double> m, double leadTime, double jitterScale = 0.10)
    {
        for (int idx = 0; idx < s.SoundRings.Count; idx++)
        {
            var ring = s.SoundRings[idx];
            if (ring.HasHitHunter) continue;
            double dist = (s.Hunter - ring.Origin).Length;
            if (dist > ring.MaxRadius + 0.4) continue;
            double speed = (ring.MaxRadius - ring.MinRadius) / ring.Duration;
            double halfBand = ring.Width * 0.5 + DuelSimulation.HunterRadius * 0.55;
            double timeToEdge = (dist - ring.Radius - halfBand) / speed;
            // Roll one human timing error per ring emission instead of every tick
            string key = "rjit_" + s.Attacks + "_" + idx;
            if (!m.TryGetValue(key, out double jitter))
            {
                jitter = (r.NextDouble() - 0.5) * jitterScale;
                m[key] = jitter;
            }
            if (timeToEdge >= -0.02 && timeToEdge <= leadTime + jitter)
                return ring;
        }
        return null;
    }

    private static double Jitter(DuelSimulation s, Random r, Dictionary<string, double> m, DuelGhost g)
    {
        string key = "bjit" + g.Id;
        if (Get(m, "batk" + g.Id) != s.Attacks + 1)
        {
            m["batk" + g.Id] = s.Attacks + 1;
            m[key] = (r.NextDouble() - 0.5) * 0.08;
        }
        return m[key];
    }

    private static Vector2d? NearestSoundShadowSpot(DuelSimulation s, Vector2d ringOrigin)
    {
        Vector2d? best = null;
        double bestDistSq = double.PositiveInfinity;

        foreach (var o in s.Level.Obstacles)
        {
            if (!o.Active) continue;
            var dir = o.Center - ringOrigin;
            if (dir.Length < 0.4) continue;
            var behind = o.Center + dir.Normalized * 1.15;
            behind = s.Level.ResolveCircleCollision(behind, DuelSimulation.HunterRadius + 0.08);
            if (s.Level.HasLineOfSight(ringOrigin, behind, 0.05)) continue;
            double dSq = (behind - s.Hunter).LengthSquared;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = behind;
            }
        }
        return best;
    }

    private static Vector2d NavDir(DuelSimulation s, Vector2d goal)
    {
        if (s.Level.HasLineOfSight(s.Hunter, goal, 0.05))
        {
            var d = goal - s.Hunter;
            return d.Length > 1e-4 ? d.Normalized : Vector2d.Zero;
        }
        var nav = s.Level.FindNavPath(s.Hunter, goal);
        if (nav.Ok && nav.Path.Count >= 2)
        {
            for (int i = 1; i < nav.Path.Count; i++)
            {
                var step = nav.Path[i] - s.Hunter;
                if (step.Length > 0.20) return step.Normalized;
            }
        }
        var fb = goal - s.Hunter;
        return fb.Length > 1e-4 ? fb.Normalized : Vector2d.Zero;
    }
}
