using g3;

namespace LanternLane.Vigil.Core.Boiler;

/// <summary>Practice player habits for measuring the 3D boiler cellar trial.</summary>
public enum BoilerHabit
{
    Varied,
    Slow,
    OnlyCuts,
    NoMirror,
    NoShadow,
    PinFocus,
    OnlyPin
}

/// <summary>Deterministic practice player with human-like reaction delay and aim scatter.</summary>
public sealed class BoilerBot
{
    public BoilerHabit Habit { get; }
    public double Reaction { get; init; }
    public double Scatter { get; init; }

    private ulong rng;
    private double clock, pressed, side = 1, sideFor, shadeFor, dropCooldown, bankScanRest;
    private double tossHoldLeft, pinWindow;
    private Vector2d tossAim;
    private bool holdingLantern;

    private readonly Queue<(Vector2d Ghost, BoilerGhostState State, bool Held)> ghostLate = new();
    private readonly Queue<(Vector2d MothPos, BoilerMothState MothState, Vector2d MothLight, Vector2d KusterPos, BoilerKusterState KusterState)> chaosLate = new();

    public BoilerBot(BoilerHabit habit, uint seed)
    {
        Habit = habit;
        Reaction = habit == BoilerHabit.Slow ? 0.50 : 0.30;
        Scatter = habit == BoilerHabit.Slow ? 0.36 : 0.18;
        rng = seed * 0xD1B54A32D192ED03UL + 11;
    }

    private double Random()
    {
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        return (rng >> 11) * (1.0 / (1UL << 53));
    }

    private Vector2d Near(Vector2d at)
    {
        double a = Random() * 2 * Math.PI;
        double r = Scatter * Math.Sqrt(-2 * Math.Log(1 - Random() * 0.999)) * 0.7;
        return at + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
    }

    public BoilerInput Act(BoilerFight f)
    {
        clock += BoilerFight.Dt;
        pressed = Math.Max(0, pressed - BoilerFight.Dt);
        shadeFor = Math.Max(0, shadeFor - BoilerFight.Dt);
        dropCooldown = Math.Max(0, dropCooldown - BoilerFight.Dt);
        bankScanRest = Math.Max(0, bankScanRest - BoilerFight.Dt);
        pinWindow = Math.Max(0, pinWindow - BoilerFight.Dt);

        if ((sideFor -= BoilerFight.Dt) <= 0)
        {
            sideFor = 0.7 + 1.1 * Random();
            side = -side;
        }

        if (f.Stage == BoilerStage.Chaos)
            return ActChaos(f);
        return ActGhost(f);
    }

    private BoilerInput ActGhost(BoilerFight f)
    {
        ghostLate.Enqueue((f.Ghost, f.GhostState, f.Held));
        while (ghostLate.Count > 1 + (int)(Reaction / BoilerFight.Dt)) ghostLate.Dequeue();
        var (seenGhost, seenState, seenHeld) = ghostLate.Peek();

        var ghost = f.Ghost;
        var to = ghost - f.Hunter;
        double far = to.Length;
        var way = far > 1e-6 ? to / far : new Vector2d(1, 0);

        // Complete an in-progress lantern toss aimed past the ghost (keep strafing gently, track ghost)
        if (tossHoldLeft > 0 && !f.LanternPlaced)
        {
            tossHoldLeft -= BoilerFight.Dt;
            tossAim = ghost + way * 2.5;
            bool hold = tossHoldLeft > 0;
            if (!hold) pinWindow = 0.85;
            return new BoilerInput(way.Perp * side * 0.55, tossAim, false, false, false, false, hold);
        }

        bool wantsPin = f.Stage >= BoilerStage.ShadowPin && Habit is BoilerHabit.PinFocus or BoilerHabit.OnlyPin or BoilerHabit.Varied;

        // If lantern was tossed past the ghost and landed: step straight to the nearest point on its wall-reaching shadow and slam E!
        if (wantsPin && f.LanternPlaced && !f.LanternFlying && f.LanternLit && f.Blade == null && f.Pin == null && pinWindow > 0 && f.GhostShadow != null)
        {
            var lg = f.Ghost - f.LanternPos;
            var shadowDir = lg.Length > 0.1 ? lg.Normalized : -way;
            double proj = Math.Clamp((f.Hunter - f.Ghost).Dot(shadowDir), 1.3, 5.5);
            var targetInShadow = f.Ghost + shadowDir * proj;
            foreach (var dir in new[] { (targetInShadow - f.Hunter).Normalized, shadowDir, -way, shadowDir.Perp, -shadowDir.Perp, way })
            {
                if (dir.Length < 0.1) continue;
                var plantSpot = f.Hunter + dir * 0.60;
                var lb = plantSpot - f.LanternPos;
                if (f.GhostShadow.Contains(plantSpot) && lb.Length > lg.Length + 0.20 && lg.Dot(lb) > 0 && !f.Stone(plantSpot, 0.14))
                {
                    pinWindow = 0;
                    return new BoilerInput(Vector2d.Zero, plantSpot, false, false, false, Blade: true, Lantern: false);
                }
            }
            var step = targetInShadow - f.Hunter;
            return new BoilerInput(step.Length > 0.1 ? step.Normalized : Vector2d.Zero, targetInShadow, false, false, false);
        }

        // Strafe while lantern flies across the ghost
        if (f.LanternPlaced && f.LanternFlying)
            return new BoilerInput(way.Perp * side * 0.50, ghost, false, false, false);

        // Walk back to pick up the placed lantern once we've pinned or if lantern was snuffed!
        if (f.LanternPlaced && !f.LanternFlying)
        {
            var toL = f.LanternPos - f.Hunter;
            double dL = toL.Length;
            bool pick = dL <= BoilerFight.PickUpRange - 0.08;
            var dirL = dL > 0.12 ? toL / dL : Vector2d.Zero;
            // Steer cleanly around the ghost if it stands between hunter and floor lantern
            if (dL > 0.8 && f.GhostState != BoilerGhostState.Dead)
            {
                var toG = f.Ghost - f.Hunter;
                double along = toG.Dot(dirL);
                double perp = toG.Dot(dirL.Perp);
                if (along > 0 && along < dL && Math.Abs(perp) < f.GhostReach + 0.65)
                    dirL = (dirL * 0.55 + dirL.Perp * (perp >= 0 ? -1 : 1) * 0.85).Normalized;
            }
            return new BoilerInput(dirL, ghost, false, false, false, false, pick);
        }

        // Standard spacing movement (PinFocus/OnlyPin close in to set up shadow pins; Varied fights cleanly and pins on Reel or clean close openings)
        bool canTryPin = wantsPin && f.Blade == null && f.Pin == null && dropCooldown <= 0 && !(Habit == BoilerHabit.Varied && f.Life <= 1);
        double wantFar = canTryPin && Habit is BoilerHabit.PinFocus or BoilerHabit.OnlyPin ? 2.2 : 3.4;
        var walk = way.Perp * side * 0.85 + way * Math.Clamp((far - wantFar) * 0.75, -1, 1);
        if (f.Hunter.x < 1.5 || f.Hunter.x > BoilerFight.Width - 1.5 || f.Hunter.y < 1.3 || f.Hunter.y > BoilerFight.Depth - 1.3)
            walk = walk * 0.35 + (new Vector2d(BoilerFight.Width / 2, BoilerFight.Depth / 2) - f.Hunter).Normalized;

        bool slit = false, ring = false, shadow = false, blade = false;
        var aim = seenGhost;

        // 1. Defensive shadow shield using delayed human perception (lunge, wail, incoming ball)
        if (Habit is not (BoilerHabit.OnlyCuts or BoilerHabit.NoShadow))
        {
            var comingBall = f.Balls.FirstOrDefault(b => !b.Turned && b.Age > Reaction && b.At.Distance(f.Hunter) < 2.4);
            bool danger = seenState is BoilerGhostState.Gather or BoilerGhostState.Lunge or BoilerGhostState.Inhale || comingBall != null;
            if (danger) shadeFor = Math.Max(shadeFor, 0.24);
            if (shadeFor > 0 && !f.LanternPlaced && f.LanternLit)
            {
                var threat = comingBall?.At ?? (seenState == BoilerGhostState.Lunge ? ghost : seenGhost);
                return new BoilerInput(walk, threat, false, false, true, false, false);
            }
        }

        // 2. While pinned and carrying lantern: orbit the planted blade to swing the ghost around it, then slice!
        if (f.Pin is { Target: 0 } && f.Blade is { } pinnedBlade)
        {
            var fromB = f.Hunter - pinnedBlade.Center;
            var orbit = fromB.Length > 0.1 ? fromB.Normalized.Perp * side : new Vector2d(0, side);
            if (Habit != BoilerHabit.OnlyPin && pressed <= 0 && f.Charging <= 0 && f.Pin.Strain > 0.20 && f.CanCastLight)
            {
                pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest + 0.1;
                return new BoilerInput(orbit, Near(ghost), true, false, false);
            }
            return new BoilerInput(orbit, ghost, false, false, false);
        }

        // 3. Stage 2 Toss-Lantern-Past-Ghost setup: ideal on a Reeling ghost (after breaking a lunge!) or a close clean Drift opening
        bool goodPinState = f.GhostState == BoilerGhostState.Reel
            || (seenState == BoilerGhostState.Drift && (Habit is BoilerHabit.PinFocus or BoilerHabit.OnlyPin || (f.Life >= 3 && far < 2.5)));
        if (canTryPin && !f.LanternPlaced && f.LanternLit && !f.Relighting && goodPinState && !f.Balls.Any(b => !b.Turned))
        {
            double maxPinFar = f.GhostState == BoilerGhostState.Reel ? 3.3 : 2.9;
            if (far > 1.1 && far < maxPinFar && f.ClearLight(f.Hunter, ghost, includeLowOverride: true))
            {
                double desiredThrow = Math.Clamp(far + 1.35, 2.8, BoilerFight.LanternMaxThrow);
                var landSpot = f.Hunter + way * desiredThrow;
                var behindGhost = ghost + way * 1.10;
                if (!f.Stone(behindGhost, 0.28) && !f.Stone(landSpot, 0.25) && f.ClearLight(f.Hunter, landSpot, includeLowOverride: true))
                {
                    double p = Math.Clamp((desiredThrow - 1.3) / (BoilerFight.LanternMaxThrow - 1.3), 0.25, 1.0);
                    tossHoldLeft = 0.15 + 0.24 * p;
                    tossAim = ghost + way * 2.5;
                    dropCooldown = Habit is BoilerHabit.PinFocus or BoilerHabit.OnlyPin ? 4.5 : 12.0;
                    return new BoilerInput(way.Perp * side * 0.40, tossAim, false, false, false, false, true);
                }
            }
            if (Habit is BoilerHabit.PinFocus or BoilerHabit.OnlyPin)
                walk = far > 2.2 ? way : -way * 0.4 + way.Perp * side * 0.7;
        }

        // Pull blade back only when ready to pin again (otherwise keep using the planted blade as a mirror!)
        if (wantsPin && Habit is BoilerHabit.PinFocus or BoilerHabit.OnlyPin && f.Blade is { } b && f.Pin == null && dropCooldown <= 0 && seenState == BoilerGhostState.Drift)
        {
            var toB = b.Center - f.Hunter;
            return new BoilerInput(toB.Length > 0.15 ? toB.Normalized : Vector2d.Zero, b.Center, false, false, false, toB.Length <= BoilerFight.PickUpRange, false);
        }

        if (Habit == BoilerHabit.OnlyPin)
            return new BoilerInput(walk, ghost, false, false, false);

        // 4. Turn back incoming / frozen balls with a slit (after reaction delay)
        if (pressed <= 0 && f.Charging <= 0 && f.CanCastLight && Habit is not (BoilerHabit.OnlyCuts or BoilerHabit.NoShadow))
        {
            var ball = f.Balls.FirstOrDefault(b => !b.Turned && b.Age > Reaction && b.At.Distance(f.Hunter) < 3.4);
            if (ball != null)
            {
                pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest;
                return new BoilerInput(walk, ball.At + ball.Velocity * BoilerFight.SlitCharge, true, false, false);
            }
        }

        // 5. Plant blade as mirror in Varied / NoShadow / Slow if not planted yet
        bool allowMirrorPlant = f.Stage == BoilerStage.LightBilliard || (f.Stage == BoilerStage.ShadowPin && (dropCooldown > 2.5 || f.Life <= 1));
        if (Habit is BoilerHabit.Varied or BoilerHabit.NoShadow or BoilerHabit.Slow && allowMirrorPlant && f.Blade == null && clock > 2.0 && far > 2.6 && far < 5.5)
        {
            var perp = way.Perp * side;
            var plantAim = f.Hunter + (way * 0.4 + perp * 0.9).Normalized;
            if (!f.Stone(f.Hunter + (plantAim - f.Hunter).Normalized * 0.6, 0.18))
                return new BoilerInput(walk, plantAim, false, false, false, true, false);
        }

        // 6. Look for a 1- or 2-bounce bank shot (throttled to every 0.10 s)
        if (Habit is not (BoilerHabit.OnlyCuts or BoilerHabit.NoMirror) && pressed <= 0 && f.Charging <= 0 && f.CanCastLight && bankScanRest <= 0)
        {
            bankScanRest = 0.10;
            var bankAim = FindBankAim(f, seenGhost, f.GhostReach);
            if (bankAim is { } ba)
            {
                pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest + (Habit == BoilerHabit.Slow ? 0.35 : 0.12);
                return new BoilerInput(walk, Near(ba), true, false, false);
            }
        }

        // 7. Cast light ring if ghost is free and clear of pillar gaps
        if (Habit != BoilerHabit.OnlyCuts && !seenHeld && f.RingLeft <= 0 && f.Oil >= BoilerFight.RingOil && far < BoilerFight.RingThrow && f.CanCastLight)
        {
            var ringPoly = f.RingLight(seenGhost);
            if (f.CageOf(ringPoly, seenGhost, seenGhost) != null)
                return new BoilerInput(walk, Near(seenGhost), false, true, false);
        }

        // 8. Direct cut when ghost is caged, reeling, split, or OnlyCuts/NoMirror
        if (pressed <= 0 && f.Charging <= 0 && f.CanCastLight)
        {
            bool open = seenHeld || seenState == BoilerGhostState.Reel || f.SplitHalf != null || Habit is BoilerHabit.OnlyCuts or BoilerHabit.NoMirror;
            if (open && f.ClearLight(f.LanternPos, seenGhost))
            {
                aim = Near(seenGhost);
                slit = true;
                pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest + (Habit == BoilerHabit.Slow ? 0.40 : 0.10);
            }
        }

        return new BoilerInput(walk, aim, slit, ring, shadow, blade, false);
    }

    private BoilerInput ActChaos(BoilerFight f)
    {
        var moth = f.Moth;
        var kuster = f.Kuster;
        bool mothAlive = moth is { Alive: true };
        bool kusterAlive = kuster is { Alive: true };

        chaosLate.Enqueue((
            moth?.Position ?? Vector2d.Zero,
            moth?.State ?? BoilerMothState.Dead,
            moth?.LastLight ?? f.Hunter,
            kuster?.Position ?? Vector2d.Zero,
            kuster?.State ?? BoilerKusterState.Freed));
        while (chaosLate.Count > 1 + (int)(Reaction / BoilerFight.Dt)) chaosLate.Dequeue();
        var (seenMothPos, seenMothState, seenMothLight, seenKusterPos, seenKusterState) = chaosLate.Peek();

        // Walk back to pick up extinguished or unneeded floor lantern
        if (f.LanternPlaced && !f.LanternFlying)
        {
            bool kusterExposed = kusterAlive && kuster!.State is BoilerKusterState.PoleStuck or BoilerKusterState.Stunned;
            bool needLantern = !f.LanternLit || (!kusterExposed && f.Hunter.Distance(f.LanternPos) > 1.0);
            if (needLantern)
            {
                var toL = f.LanternPos - f.Hunter;
                bool pick = toL.Length <= BoilerFight.PickUpRange - 0.1;
                return new BoilerInput(toL.Length > 0.1 ? toL.Normalized : Vector2d.Zero, f.LanternPos, false, false, false, false, pick);
            }
        }

        if (holdingLantern)
        {
            holdingLantern = false;
            return new BoilerInput(Vector2d.Zero, kuster?.Position ?? f.Hunter + new Vector2d(1, 0), false, false, false, false, false);
        }

        var primary = kusterAlive ? seenKusterPos : mothAlive ? seenMothPos : new Vector2d(7, 4.5);
        var toPrimary = primary - f.Hunter;
        double distPrimary = toPrimary.Length;
        var wayPrimary = distPrimary > 1e-6 ? toPrimary / distPrimary : new Vector2d(1, 0);

        var walk = wayPrimary.Perp * side * 0.9 + wayPrimary * Math.Clamp((distPrimary - 3.6) * 0.85, -1, 1);
        if (Habit != BoilerHabit.OnlyCuts && kusterAlive && seenKusterState is BoilerKusterState.Windup or BoilerKusterState.Swing && distPrimary < kuster!.PoleReach + 2.1)
            walk = wayPrimary.Perp * side * 0.95 - wayPrimary * 0.45;
        if (f.Hunter.x < 1.5 || f.Hunter.x > BoilerFight.Width - 1.5 || f.Hunter.y < 1.3 || f.Hunter.y > BoilerFight.Depth - 1.3)
            walk = walk * 0.35 + (new Vector2d(BoilerFight.Width / 2, BoilerFight.Depth / 2) - f.Hunter).Normalized;

        // 1. Close shutter to drop a diving moth when it targets the hunter (delayed by human reaction!)
        if (Habit is not (BoilerHabit.OnlyCuts or BoilerHabit.NoShadow) && mothAlive && seenMothState is BoilerMothState.Windup or BoilerMothState.Dive && !f.LanternPlaced && f.LanternLit)
        {
            if (seenMothLight.Distance(f.Hunter) < 1.4)
                return new BoilerInput(walk, seenMothPos, false, false, true, false, false);
        }

        // 1b. Cast Light Ring to halt Küster's bell-charge when he winds up nearby!
        if (Habit is BoilerHabit.Varied or BoilerHabit.Slow && kusterAlive && seenKusterState == BoilerKusterState.Windup && f.RingLeft <= 0 && f.Oil >= BoilerFight.RingOil && distPrimary < BoilerFight.RingThrow && f.CanCastLight)
            return new BoilerInput(walk, Near(seenKusterPos), false, true, false);

        // 2. If lantern is placed and blade in hand, rush in for physical sabre cut on stunned/stuck enemies
        if (f.LanternPlaced && f.Blade == null)
        {
            if (mothAlive && seenMothState == BoilerMothState.Stunned)
            {
                var toM = moth!.Position - f.Hunter;
                return new BoilerInput(toM.Length > 0.2 ? toM.Normalized : Vector2d.Zero, moth.Position, toM.Length <= BoilerFight.SabreReach, false, false);
            }
            if (kusterAlive && seenKusterState is BoilerKusterState.PoleStuck or BoilerKusterState.Stunned)
            {
                var target = kuster!.State == BoilerKusterState.PoleStuck && kuster.StuckAt is { } st ? (kuster.Position + st) * 0.5 : kuster.Position;
                var toK = target - f.Hunter;
                return new BoilerInput(toK.Length > 0.2 ? toK.Normalized : Vector2d.Zero, target, toK.Length <= BoilerFight.SabreReach + 0.3, false, false);
            }
        }

        // 3. Plant blade as mirror so we can bounce slits into Küster's armour
        if (Habit is BoilerHabit.Varied or BoilerHabit.Slow && f.Blade == null && kusterAlive && kuster!.Plates > 0 && clock > 1.4 && distPrimary > 2.6)
        {
            var perp = wayPrimary.Perp * side;
            var plantAim = f.Hunter + (wayPrimary * 0.35 + perp * 0.92).Normalized;
            if (!f.Stone(f.Hunter + (plantAim - f.Hunter).Normalized * 0.6, 0.18))
                return new BoilerInput(walk, plantAim, false, false, false, true, false);
        }

        if (pressed <= 0 && f.Charging <= 0 && f.CanCastLight)
        {
            // 4. Finish downed moth
            if (Habit != BoilerHabit.OnlyCuts && mothAlive && seenMothState == BoilerMothState.Stunned && f.ClearLight(f.LanternPos, moth!.Position))
            {
                pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest;
                return new BoilerInput(walk, Near(moth.Position), true, false, false);
            }

            // 5. Laser-pointer shot off Küster's breastplate while moth is alive!
            if (Habit is not (BoilerHabit.NoMirror or BoilerHabit.OnlyCuts) && mothAlive && kusterAlive && kuster!.Plates > 0 && !f.Hotspots.Any(h => h.OnKuster) && f.ClearLight(f.LanternPos, seenKusterPos))
            {
                pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest + 0.15;
                return new BoilerInput(walk, Near(seenKusterPos), true, false, false);
            }

            // 6. Cut Küster's stuck pole
            if (Habit != BoilerHabit.OnlyCuts && kusterAlive && seenKusterState == BoilerKusterState.PoleStuck && kuster!.StuckAt is { } stuck)
            {
                var mid = (kuster.Position + stuck) * 0.5;
                if (f.ClearLight(f.LanternPos, mid))
                {
                    pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest;
                    return new BoilerInput(walk, Near(mid), true, false, false);
                }
            }

            // 7. Banked / 2-bounce shot onto Küster or airborne moth (throttled to every 0.10 s)
            if (Habit is not (BoilerHabit.OnlyCuts or BoilerHabit.NoMirror) && bankScanRest <= 0)
            {
                bankScanRest = 0.10;
                if (kusterAlive)
                {
                    bool needStrong = kuster!.Plates > 0 && seenKusterState is not (BoilerKusterState.Stunned or BoilerKusterState.PoleStuck);
                    var bank = FindBankAim(f, seenKusterPos, 0.65, requireStrong: needStrong);
                    if (bank is { } ba)
                    {
                        pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest + (Habit == BoilerHabit.Slow ? 0.35 : 0.10);
                        return new BoilerInput(walk, Near(ba), true, false, false);
                    }
                }
                else if (mothAlive)
                {
                    var bank = FindBankAim(f, seenMothPos, 0.55);
                    if (bank is { } ba)
                    {
                        pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest + (Habit == BoilerHabit.Slow ? 0.35 : 0.10);
                        return new BoilerInput(walk, Near(ba), true, false, false);
                    }
                }
            }

            // 8. Direct shot onto unplated Küster (or naive OnlyCuts straight into Küster's chest / airborne moth!)
            if (kusterAlive && (kuster!.Plates == 0 || Habit == BoilerHabit.OnlyCuts) && f.ClearLight(f.LanternPos, seenKusterPos))
            {
                pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest + (Habit == BoilerHabit.Slow ? 0.38 : 0.10);
                return new BoilerInput(walk, Near(seenKusterPos), true, false, false);
            }
            if (Habit == BoilerHabit.OnlyCuts && mothAlive && f.ClearLight(f.LanternPos, seenMothPos))
            {
                pressed = BoilerFight.SlitCharge + BoilerFight.SlitRest + 0.15;
                return new BoilerInput(walk, Near(seenMothPos), true, false, false);
            }
        }

        return new BoilerInput(walk, primary, false, false, false);
    }

    private static Vector2d? FindBankAim(BoilerFight f, Vector2d target, double targetRadius, bool requireStrong = false)
    {
        var spots = new List<Vector2d>();
        foreach (var (seg, _) in f.Mirrors(includeKusterPlate: false))
        {
            for (int i = 1; i <= 4; i++)
                spots.Add(seg.P0 + (seg.P1 - seg.P0) * (i / 5.0));
        }
        foreach (var (at, r) in f.Coppers)
        {
            var toH = (f.LanternPos - at).Normalized;
            for (int k = -1; k <= 1; k++)
            {
                double a = Math.Atan2(toH.y, toH.x) + k * 0.45;
                spots.Add(at + new Vector2d(Math.Cos(a), Math.Sin(a)) * (r + 0.02));
            }
        }

        Vector2d? bestOneBounce = null;
        foreach (var spot in spots)
        {
            var d = spot - f.LanternPos;
            if (d.Length < 0.35) continue;
            var legs = f.Trace(f.LanternPos, d.Normalized);
            for (int i = 1; i < legs.Count; i++)
            {
                if (requireStrong && legs[i].Weak && !legs[i].Hot) continue;
                var seg = new Segment2d(legs[i].From, legs[i].To);
                if (seg.DistanceSquared(target) <= targetRadius * targetRadius)
                {
                    if (legs[i].Hot) return spot;
                    bestOneBounce ??= spot;
                }
            }
        }
        return bestOneBounce;
    }
}
