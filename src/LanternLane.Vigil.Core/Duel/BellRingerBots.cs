using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// Practice players tailored to evaluate the blind Bell-Ringer against every row of the design-sheet table
/// (solo and with the Lurker joining at 40% HP lost):
/// - <see cref="AlwaysDodgeThrough"/>: always dodges every toll/swing (countered by DoubleToll; target <= 40%).
/// - <see cref="OnlyLureAndBackCut"/>: only lures and cuts from behind without switching answers (countered by BellBackSwing / Habit.BackCut; target <= 40%).
/// - <see cref="LureAndMix"/>: mixes lure + back-cut with pillar cover, flank strikes, and BellBackSwing reactions (target 65-90%).
/// - <see cref="BellAdapting"/>: general adapting player mixing pillar sound shadows, dodges, and recovery blows (target 65-90%).
/// - <see cref="LateInexact"/>: human player with late (0.35 s), uneven reactions and imperfect aim/positioning.
/// </summary>
public static class BellRingerBots
{
    private static double Get(Dictionary<string, double> m, string k, double d = 0) => m.TryGetValue(k, out var v) ? v : d;
    private static Vector2d Left(Vector2d v) => new(-v.y, v.x);

    private static DuelGhost? BellTarget(DuelSimulation s) =>
        s.Ghosts.FirstOrDefault(g => g.Alive && g.Kind == GhostKind.BellRinger) ??
        s.Ghosts.FirstOrDefault(g => g.Alive);

    private static DuelGhost? LurkerTarget(DuelSimulation s) =>
        s.Ghosts.FirstOrDefault(g => g.Alive && g.Kind == GhostKind.Lurker);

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
        if (g.Mood == GhostMood.Windup && g.Attack?.Shape is AttackShape.BellSwing or AttackShape.BellBackSwing && g.Timer > 0.2)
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
    /// steps back from BellSwing/BellBackSwing, handles the Lurker when it joins, and alternates strikes and flanking cuts in recovery windows.
    /// </summary>
    public static DuelInput BellAdapting(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = BellTarget(s);
        if (g == null) return DuelBots.Idle(s, r, m);
        if (g.Kind == GhostKind.Lurker)
            return FightLurkerSolo(s, g, r, m, reactionDelay: 0.20, jitterScale: 0.08);

        // 0. If a Lurker is mid-leap or winding up a leap, dodge or glare it cleanly (0.20 s human reaction)
        if (ReactToLurker(s, r, m, reactionDelay: 0.20, jitterScale: 0.08, allowGlare: true) is { } lurkerDefense)
            return lurkerDefense;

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

        // 2. During Toll / DoubleToll / BellSwing / BellBackSwing windup (standard 0.20 s reaction delay)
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
            else if (g.Attack.Shape is AttackShape.BellSwing or AttackShape.BellBackSwing)
            {
                double dist = (s.Hunter - g.Position).Length;
                double reach = g.Attack.Reach + 0.45;
                if (dist < reach && s.WouldTouch(g))
                {
                    double left = g.Attack.Windup - g.Timer;
                    var away = (s.Hunter - g.Position).Length > 1e-4 ? (s.Hunter - g.Position).Normalized : new Vector2d(1, 0);
                    if (left <= 0.13 + Jitter(s, r, m, g) && dist < g.Attack.Reach + 0.15)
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

        // 3b. If the Lurker has joined and is exposed/solid right next to us, finish it off so it doesn't ambush from behind
        var lurker = LurkerTarget(s);
        if (lurker != null && s.IsSolid(lurker))
        {
            double lDist = (lurker.Position - s.Hunter).Length;
            if (lDist < 1.95 && s.State == HunterState.Free)
                return new DuelInput(Vector2d.Zero, lurker.Position, Strike: true);
            if (lurker.Mood == GhostMood.Exposed && lDist < 4.2 && (g.Position - s.Hunter).Length > 2.6)
                return new DuelInput(NavDir(s, lurker.Position), lurker.Position);
        }

        // 4. Attack during recovery/stun openings and circle around flank
        var to = g.Position - s.Hunter;
        double d = to.Length;

        if (g.Mood == GhostMood.Stunned && d < 2.0)
            return new DuelInput(Vector2d.Zero, g.Position, Strike: true);

        if (d < 2.05 && s.State == HunterState.Free && (g.Mood == GhostMood.Recover || g.Mood == GhostMood.Search || g.Cooldown > 0.15))
        {
            double frontDot = d > 1e-4 ? (-to / d).Dot(g.Facing) : 1.0;
            // Use a drawn cut occasionally when flanking (avoid back-cut if she expects it), otherwise quick strikes
            if (frontDot < 0.25 && !s.BellRingerExpectsBackCut(g) && Get(m, "nextCut") < s.Time)
            {
                m["nextCut"] = s.Time + 2.8;
                m["cside"] = -Get(m, "cside", 1);
                var side = Left(to.Normalized) * 0.85;
                return new DuelInput(Vector2d.Zero, g.Position - side * (Get(m, "cside", 1) > 0 ? 1 : -1), CutHeld: true);
            }
            if (d < 1.85)
                return new DuelInput(Vector2d.Zero, g.Position, Strike: true);
        }

        double rearOffset = s.BellRingerExpectsBackCut(g) ? 0.35 : -0.35;
        var desired = g.Position + Left(g.Facing) * (Get(m, "flank", 1) > 0 ? 1.8 : -1.8) + g.Facing * rearOffset;
        if (s.Time > Get(m, "flipT")) { m["flipT"] = s.Time + 2.6; m["flank"] = -Get(m, "flank", 1); }
        desired = s.Level.ResolveCircleCollision(desired, DuelSimulation.HunterRadius + 0.12);
        return new DuelInput(NavDir(s, desired), g.Position);
    }

    /// <summary>
    /// One-trick player that ONLY lures and cuts from behind (never switches answers when she learns the lure,
    /// keeps sneaking behind her and trying to draw a 3rd cut from behind; target <= 40% wins).
    /// </summary>
    public static DuelInput OnlyLureAndBackCut(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = BellTarget(s);
        if (g == null) return DuelBots.Idle(s, r, m);

        // 1. Respect an active sound ring (use pillar shadow first, else dodge through)
        var ring = IncomingRing(s, r, m, leadTime: 0.10);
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

        // 2. React to BellSwing or Toll windup (ignores her learned BellBackSwing counter because it only tunnels on back-cuts)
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

        // 4. While she is stunned from a back-cut, unload 2x double-damage strikes immediately
        if (g.Mood == GhostMood.Stunned)
        {
            if (dist < 1.85)
                return new DuelInput(Vector2d.Zero, g.Position, Strike: true, ShutterHeld: true);
            return new DuelInput(NavDir(s, g.Position), g.Position, ShutterHeld: false);
        }

        // 5. If behind her and in cut reach, execute drawn cut from behind (even when she expects it!)
        if (frontDot < 0.0 && dist <= 2.15 && s.State == HunterState.Free)
        {
            var side = Left(to.Normalized) * -0.90;
            return new DuelInput(Vector2d.Zero, g.Position + side, CutHeld: true, ShutterHeld: true);
        }

        // 6. If she is facing us closely and NOT distracted by a lure, lure her with a strike noise
        bool distracted = (g.Knows - s.Hunter).Length > 1.8 && g.KnowsAge < 2.2;
        if (!distracted && dist < 5.2 && dist > 2.4 && frontDot > 0.2 && Get(m, "lureCd") < s.Time)
        {
            m["lureCd"] = s.Time + 2.8;
            m["flankSign"] = r.NextDouble() < 0.5 ? 1.0 : -1.0;
            return new DuelInput(Vector2d.Zero, g.Position, Strike: true, ShutterHeld: false);
        }

        // 7. Sneak quietly (ShutterHeld = true) behind her back
        double flankSign = Get(m, "flankSign", 1.0);
        var behindSpot = g.Position - g.Facing * 1.45;
        if (frontDot > 0.15)
        {
            var sideDir = Left(g.Facing) * flankSign;
            behindSpot = g.Position + sideDir * 2.2 - g.Facing * 0.8;
        }
        behindSpot = s.Level.ResolveCircleCollision(behindSpot, DuelSimulation.HunterRadius + 0.15);
        bool sneak = dist < 6.0;
        return new DuelInput(NavDir(s, behindSpot), g.Position, ShutterHeld: sneak);
    }

    /// <summary>
    /// Player that mixes the lure + back-cut tactic with other answers (pillar sound shadows, stepping/dodging BellBackSwing,
    /// flank strikes when she expects Habit.BackCut, and handling the Lurker when it arrives; target 65-90% wins).
    /// </summary>
    public static DuelInput LureAndMix(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = BellTarget(s);
        if (g == null) return DuelBots.Idle(s, r, m);

        // If the Bell-Ringer is dead and only the Lurker remains, finish the Lurker in the light
        if (g.Kind == GhostKind.Lurker)
            return FightLurkerSolo(s, g, r, m, reactionDelay: 0.20, jitterScale: 0.08);

        // 0. Defend against a leaping Lurker if it has joined
        if (ReactToLurker(s, r, m, reactionDelay: 0.20, jitterScale: 0.08, allowGlare: true) is { } lurkerDef)
            return lurkerDef;

        bool expectsBackCut = s.BellRingerExpectsBackCut(g) || g.Expects == Habit.BackCut;
        var lurker = LurkerTarget(s);
        // Keep lantern open when the Lurker is active (so shadows shrink and it gets exposed) or when mixing non-stealth answers
        bool keepLanternOpen = lurker != null || expectsBackCut;

        // 1. Respect an active sound ring (pillar shadow or dodge through, standard human timing jitter)
        var ring = IncomingRing(s, r, m, leadTime: 0.08, jitterScale: 0.12);
        if (ring != null)
        {
            bool inShadow = ring.SoundField != null && !ring.SoundField.Contains(s.Hunter);
            bool shielded = s.Seal != null && s.Seal.HunterShield && s.Seal.Ring.Contains(s.Hunter);
            if (!inShadow && !shielded)
            {
                var dir = (ring.Origin - s.Hunter).Length > 1e-4 ? (ring.Origin - s.Hunter).Normalized : new Vector2d(1, 0);
                return new DuelInput(dir, g.Position, Dodge: true, ShutterHeld: !keepLanternOpen);
            }
            return new DuelInput(Vector2d.Zero, g.Position, ShutterHeld: !keepLanternOpen);
        }

        // 2. React to windups (including early reaction to BellBackSwing!)
        if (g.Mood == GhostMood.Windup && g.Attack != null && g.Timer > 0.20)
        {
            if (g.Attack.Shape is AttackShape.BellSwing or AttackShape.BellBackSwing)
            {
                double distToBell = (s.Hunter - g.Position).Length;
                if (distToBell < g.Attack.Reach + 0.45 && s.WouldTouch(g))
                {
                    var away = distToBell > 1e-4 ? (s.Hunter - g.Position).Normalized : new Vector2d(1, 0);
                    double left = g.Attack.Windup - g.Timer;
                    if (left <= 0.13 + Jitter(s, r, m, g) && distToBell < g.Attack.Reach + 0.15)
                        return new DuelInput(away, g.Position, Dodge: true, ShutterHeld: !keepLanternOpen);
                    return new DuelInput(away, g.Position, ShutterHeld: !keepLanternOpen);
                }
            }
            if (g.Attack.Shape is AttackShape.Toll or AttackShape.DoubleToll && !s.InSoundShadow(g.Position, s.Hunter))
            {
                var cover = NearestSoundShadowSpot(s, g.Position);
                if (cover != null && (cover.Value - s.Hunter).Length < 3.1)
                    return new DuelInput(NavDir(s, cover.Value), g.Position, ShutterHeld: false);
            }
        }

        // 3. Complete drawn cut stroke (cancel/abort if she started BellBackSwing right next to us)
        if (s.State == HunterState.DrawCut)
        {
            var d2 = g.Position - s.Hunter;
            var side = d2.Length > 1e-4 ? Left(d2.Normalized) * 0.90 : new Vector2d(0, 0.90);
            return new DuelInput(Vector2d.Zero, g.Position + side, CutHeld: s.StateTime < 0.10, ShutterHeld: !keepLanternOpen);
        }

        // 3b. Punish an exposed/close Lurker when safe
        if (lurker != null && s.IsSolid(lurker))
        {
            double lDist = (lurker.Position - s.Hunter).Length;
            if (lDist < 1.95 && s.State == HunterState.Free)
                return new DuelInput(Vector2d.Zero, lurker.Position, Strike: true);
            if (lurker.Mood == GhostMood.Exposed && lDist < 4.5 && (g.Position - s.Hunter).Length > 2.5)
                return new DuelInput(NavDir(s, lurker.Position), lurker.Position);
        }

        var to = g.Position - s.Hunter;
        double dist = to.Length;
        double frontDot = dist > 1e-4 ? (-to / dist).Dot(g.Facing) : 1.0;

        // 4. While she is stunned from a back-cut, unload 2x double-damage strikes
        if (g.Mood == GhostMood.Stunned)
        {
            if (dist < 1.85)
                return new DuelInput(Vector2d.Zero, g.Position, Strike: true, ShutterHeld: !keepLanternOpen);
            return new DuelInput(NavDir(s, g.Position), g.Position, ShutterHeld: false);
        }

        // 5. When she expects the 3rd cut from behind, MIX IN other answers (flank strikes in recovery / after dodging BellBackSwing)
        if (expectsBackCut)
        {
            if (dist < 1.90 && s.State == HunterState.Free && (g.Mood == GhostMood.Recover || g.Mood == GhostMood.Search || g.Cooldown > 0.12))
                return new DuelInput(Vector2d.Zero, g.Position, Strike: true, ShutterHeld: false);

            var flankSpot = g.Position + Left(g.Facing) * (Get(m, "flankSign", 1.0) > 0 ? 1.75 : -1.75);
            if (s.Time > Get(m, "flipT")) { m["flipT"] = s.Time + 2.2; m["flankSign"] = -Get(m, "flankSign", 1.0); }
            flankSpot = s.Level.ResolveCircleCollision(flankSpot, DuelSimulation.HunterRadius + 0.12);
            return new DuelInput(NavDir(s, flankSpot), g.Position, ShutterHeld: false);
        }

        // 6. When she does NOT expect a back-cut: execute lure + cut from behind!
        if (frontDot < 0.0 && dist <= 2.15 && s.State == HunterState.Free)
        {
            var side = Left(to.Normalized) * -0.90;
            return new DuelInput(Vector2d.Zero, g.Position + side, CutHeld: true, ShutterHeld: !keepLanternOpen);
        }

        bool distracted = (g.Knows - s.Hunter).Length > 1.8 && g.KnowsAge < 2.2;
        if (!distracted && dist < 5.2 && dist > 2.4 && frontDot > 0.2 && Get(m, "lureCd") < s.Time)
        {
            m["lureCd"] = s.Time + 2.8;
            m["flankSign"] = r.NextDouble() < 0.5 ? 1.0 : -1.0;
            return new DuelInput(Vector2d.Zero, g.Position, Strike: true, ShutterHeld: false);
        }

        double flankSign = Get(m, "flankSign", 1.0);
        var behindSpot = g.Position - g.Facing * 1.45;
        if (frontDot > 0.15)
        {
            var sideDir = Left(g.Facing) * flankSign;
            behindSpot = g.Position + sideDir * 2.2 - g.Facing * 0.8;
        }
        behindSpot = s.Level.ResolveCircleCollision(behindSpot, DuelSimulation.HunterRadius + 0.15);
        bool sneak = !keepLanternOpen && dist < 6.0;
        return new DuelInput(NavDir(s, behindSpot), g.Position, ShutterHeld: sneak);
    }

    /// <summary>Alias kept for CLI demo compatibility.</summary>
    public static DuelInput LureAndBackCut(DuelSimulation s, Random r, Dictionary<string, double> m) => LureAndMix(s, r, m);

    /// <summary>
    /// Knows one trick only: stands so that a raised slab lies between them, is loud, and strikes when she has tripped. Rings and blows it
    /// answers with a dodge.
    /// </summary>
    public static DuelInput OnlyOverSlabs(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = BellTarget(s);
        if (g == null) return DuelBots.Idle(s, r, m);
        var away = (s.Hunter - g.Position).Length > 1e-4 ? (s.Hunter - g.Position).Normalized : new Vector2d(-1, 0);
        double dist = (s.Hunter - g.Position).Length;
        if (IncomingRing(s, r, m, leadTime: 0.10) is { } ring && ring.SoundField?.Contains(s.Hunter) != false) return new DuelInput(-away, g.Position, Dodge: true);
        if (g.Mood == GhostMood.Windup && g.Attack?.Shape is AttackShape.BellSwing or AttackShape.BellBackSwing && dist < 2.4 && g.Timer > 0.2)
            return new DuelInput(away, g.Position, Dodge: g.Attack!.Windup - g.Timer <= 0.14 + Jitter(s, r, m, g));
        if (g.Mood == GhostMood.Stunned) return dist < 1.85 ? new DuelInput(Vector2d.Zero, g.Position, Strike: true) : new DuelInput(NavDir(s, g.Position), g.Position);
        if (s.Raised.OrderBy(q => q.At.Distance(s.Hunter)).FirstOrDefault() is not { } slab)
            return new DuelInput(dist > 4.2 ? NavDir(s, g.Position) : dist < 3.2 ? away : Vector2d.Zero, g.Position);
        var way = (slab.At - g.Position).Length > 0.3 ? (slab.At - g.Position).Normalized : away;
        var behind = s.Level.ResolveCircleCollision(slab.At + way * 1.7, DuelSimulation.HunterRadius + 0.1);
        bool there = behind.Distance(s.Hunter) < 0.5;
        return new DuelInput(there ? Vector2d.Zero : NavDir(s, behind), g.Position, Strike: there && s.State == HunterState.Free && s.Time % 1.2 < DuelSimulation.Dt * 1.5);
    }

    /// <summary>
    /// Human-like player with late, inexact reactions (0.35 s base reaction delay + uneven timing scatter and
    /// slightly crooked movement/aim). Mixes pillar cover, dodges, flank strikes, and occasional back-cuts.
    /// </summary>
    public static DuelInput LateInexact(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = BellTarget(s);
        if (g == null) return DuelBots.Idle(s, r, m);

        // Uneven per-attack reaction delay centered around 0.35 s (asymmetric human scatter: ~0.29 s to ~0.49 s)
        double reactDelay = UnevenReaction(s, r, m, g, baseDelay: 0.35);

        if (g.Kind == GhostKind.Lurker)
            return FightLurkerSolo(s, g, r, m, reactionDelay: 0.35, jitterScale: 0.18);

        // 0. Late, uneven defense against a leaping Lurker
        if (ReactToLurker(s, r, m, reactionDelay: 0.35, jitterScale: 0.18, allowGlare: false) is { } lurkerDef)
            return lurkerDef;

        // 1. Late, uneven dodge on an approaching sound ring (asymmetric uneven timing scatter around ring arrival)
        var ring = IncomingRing(s, r, m, leadTime: 0.05, jitterScale: 0.26);
        if (ring != null)
        {
            bool inShadow = ring.SoundField != null && !ring.SoundField.Contains(s.Hunter);
            bool shielded = s.Seal != null && s.Seal.HunterShield && s.Seal.Ring.Contains(s.Hunter);
            if (!inShadow && !shielded)
            {
                var dir = (ring.Origin - s.Hunter).Length > 1e-4 ? (ring.Origin - s.Hunter).Normalized : new Vector2d(1, 0);
                dir = Crooked(dir, r, m, s, spreadRad: 0.30);
                return new DuelInput(dir, g.Position, Dodge: true);
            }
        }

        // 2. Late reaction to windups (0.35 s + uneven jitter)
        if (g.Mood == GhostMood.Windup && g.Attack != null && g.Timer > reactDelay)
        {
            if (g.Attack.Shape is AttackShape.Toll or AttackShape.DoubleToll)
            {
                if (!s.InSoundShadow(g.Position, s.Hunter))
                {
                    var cover = NearestSoundShadowSpot(s, g.Position);
                    if (cover != null && (cover.Value - s.Hunter).Length < 2.9)
                        return new DuelInput(Crooked(NavDir(s, cover.Value), r, m, s, 0.24), g.Position);
                    if ((s.Hunter - g.Position).Length > 4.2)
                        return new DuelInput((s.Hunter - g.Position).Normalized, g.Position);
                }
                else
                {
                    return new DuelInput(Vector2d.Zero, g.Position);
                }
            }
            else if (g.Attack.Shape is AttackShape.BellSwing or AttackShape.BellBackSwing)
            {
                double dist = (s.Hunter - g.Position).Length;
                if (dist < g.Attack.Reach + 0.4 && s.WouldTouch(g))
                {
                    double left = g.Attack.Windup - g.Timer;
                    var away = dist > 1e-4 ? (s.Hunter - g.Position).Normalized : new Vector2d(1, 0);
                    away = Crooked(away, r, m, s, spreadRad: 0.32);
                    if (left <= 0.11 + UnevenJitter(s, r, m, g) && dist < g.Attack.Reach + 0.15)
                        return new DuelInput(away, g.Position, Dodge: true);
                    return new DuelInput(away, g.Position);
                }
            }
        }

        // 3. Finish an in-progress cut stroke (slightly slow/crooked)
        if (s.State == HunterState.DrawCut)
        {
            var d2 = g.Position - s.Hunter;
            var side = d2.Length > 1e-4 ? Left(d2.Normalized) * 0.85 : new Vector2d(0, 0.85);
            return new DuelInput(Vector2d.Zero, g.Position + side, CutHeld: s.StateTime < 0.12);
        }

        // 3b. Strike a close exposed Lurker (with imperfect hesitation)
        var lurker = LurkerTarget(s);
        if (lurker != null && s.IsSolid(lurker))
        {
            double lDist = (lurker.Position - s.Hunter).Length;
            if (lDist < 1.85 && s.State == HunterState.Free)
                return new DuelInput(Vector2d.Zero, lurker.Position, Strike: true);
            if (lurker.Mood == GhostMood.Exposed && lDist < 3.6 && (g.Position - s.Hunter).Length > 2.8)
                return new DuelInput(Crooked(NavDir(s, lurker.Position), r, m, s, 0.24), lurker.Position);
        }

        // 4. Offense: strikes in openings and occasional back-cut when she does not expect it
        var to = g.Position - s.Hunter;
        double d = to.Length;
        if (g.Mood == GhostMood.Stunned && d < 1.95)
            return new DuelInput(Vector2d.Zero, g.Position, Strike: true);

        if (d < 2.0 && s.State == HunterState.Free && (g.Mood == GhostMood.Recover || g.Mood == GhostMood.Search || g.Cooldown > 0.18))
        {
            double frontDot = d > 1e-4 ? (-to / d).Dot(g.Facing) : 1.0;
            if (frontDot < 0.0 && !s.BellRingerExpectsBackCut(g) && Get(m, "lateCutCd") < s.Time)
            {
                m["lateCutCd"] = s.Time + 3.6;
                var side = Left(to.Normalized) * 0.85;
                return new DuelInput(Vector2d.Zero, g.Position - side, CutHeld: true);
            }
            if (d < 1.82)
                return new DuelInput(Vector2d.Zero, g.Position, Strike: true);
        }

        var desired = g.Position + Left(g.Facing) * (Get(m, "flank", 1) > 0 ? 1.85 : -1.85) - g.Facing * 0.25;
        if (s.Time > Get(m, "flipT")) { m["flipT"] = s.Time + 2.8; m["flank"] = -Get(m, "flank", 1); }
        desired = s.Level.ResolveCircleCollision(desired, DuelSimulation.HunterRadius + 0.12);
        return new DuelInput(Crooked(NavDir(s, desired), r, m, s, 0.24), g.Position);
    }

    // ---------------------------------------------------------------- shared Lurker + timing helpers

    private static DuelInput? ReactToLurker(DuelSimulation s, Random r, Dictionary<string, double> m, double reactionDelay, double jitterScale, bool allowGlare)
    {
        var l = LurkerTarget(s);
        if (l == null || l.Attack == null) return null;
        double dist = (l.Position - s.Hunter).Length;

        if (l.Mood == GhostMood.Windup && l.Timer > reactionDelay && dist < 5.4)
        {
            double left = l.Attack.Windup - l.Timer;
            double jit = (GetOrRoll(r, m, "ljit_" + s.Attacks, jitterScale));
            if (allowGlare && !s.ShutterClosed && !s.Sunk && dist < DuelSimulation.GlareReach - 0.3 && s.Light.IsLit(l.Position) && left <= 0.10 + jit * 0.5)
                return new DuelInput(Vector2d.Zero, l.Position, Glare: true);
            if (left <= 0.16 + jit)
            {
                var side = Left(l.AttackDir.Length > 1e-4 ? l.AttackDir : (s.Hunter - l.Position).Normalized);
                return new DuelInput(side, l.Position, Dodge: true);
            }
        }
        else if (l.Mood == GhostMood.Attack && !l.HasHit && dist < 2.8)
        {
            var side = Left(l.AttackDir.Length > 1e-4 ? l.AttackDir : (s.Hunter - l.Position).Normalized);
            return new DuelInput(side, l.Position, Dodge: true);
        }
        return null;
    }

    private static DuelInput FightLurkerSolo(DuelSimulation s, DuelGhost l, Random r, Dictionary<string, double> m, double reactionDelay, double jitterScale)
    {
        if (ReactToLurker(s, r, m, reactionDelay, jitterScale, allowGlare: reactionDelay < 0.3) is { } def)
            return def;
        double dist = (l.Position - s.Hunter).Length;
        if (s.IsSolid(l) && dist < 1.85 && s.State == HunterState.Free)
            return new DuelInput(Vector2d.Zero, l.Position, Strike: true);
        return new DuelInput(NavDir(s, l.Position), l.Position);
    }

    private static double GetOrRoll(Random r, Dictionary<string, double> m, string key, double scale)
    {
        if (!m.TryGetValue(key, out double v))
        {
            v = (r.NextDouble() - 0.5) * scale;
            m[key] = v;
        }
        return v;
    }

    private static double UnevenReaction(DuelSimulation s, Random r, Dictionary<string, double> m, DuelGhost g, double baseDelay)
    {
        string key = "ur_" + g.Id + "_" + s.Attacks;
        if (!m.TryGetValue(key, out double delay))
        {
            // Uneven scatter: mostly around 0.35 s, sometimes a touch faster (0.29 s), occasionally noticeably late (up to 0.49 s)
            double u = r.NextDouble();
            delay = baseDelay + (u < 0.25 ? -0.06 * r.NextDouble() : u < 0.75 ? (r.NextDouble() - 0.4) * 0.08 : 0.05 + 0.09 * r.NextDouble());
            m[key] = delay;
        }
        return delay;
    }

    private static double UnevenJitter(DuelSimulation s, Random r, Dictionary<string, double> m, DuelGhost g)
    {
        string key = "uj_" + g.Id + "_" + s.Attacks;
        if (!m.TryGetValue(key, out double jit))
        {
            jit = (r.NextDouble() - 0.55) * 0.16;
            m[key] = jit;
        }
        return jit;
    }

    private static Vector2d Crooked(Vector2d dir, Random r, Dictionary<string, double> m, DuelSimulation s, double spreadRad)
    {
        if (dir.LengthSquared < 1e-8) return dir;
        int bucket = (int)(s.Time * 2.5);
        string key = "crk_" + bucket;
        if (!m.TryGetValue(key, out double ang))
        {
            ang = (r.NextDouble() - 0.5) * 2.0 * spreadRad;
            m[key] = ang;
        }
        double c = Math.Cos(ang), sn = Math.Sin(ang);
        return new Vector2d(dir.x * c - dir.y * sn, dir.x * sn + dir.y * c);
    }

    private static SoundRing? IncomingRing(DuelSimulation s, Random r, Dictionary<string, double> m, double leadTime, double jitterScale = 0.10, double minRingAge = 0.0)
    {
        for (int idx = 0; idx < s.SoundRings.Count; idx++)
        {
            var ring = s.SoundRings[idx];
            if (ring.HasHitHunter || ring.Age < minRingAge) continue;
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
