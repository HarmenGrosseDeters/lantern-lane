using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Boiler;

public sealed partial class BoilerFight
{
    private double ghostNextAttack = 1.15, ghostLunged, ghostSlipFor, ghostSettle, ghostTurn = 1, ghostTurnFor, ghostRounded, pinImmunity;
    private Vector2d ghostSlipWay;
    private int ghostAttacks;

    private void EnterGhost(BoilerGhostState state)
    {
        GhostState = state;
        GhostStateTime = 0;
    }

    private void UpdateShadows()
    {
        GhostShadow = null;
        KusterShadow = null;
        if (Stage < BoilerStage.ShadowPin || !LanternLit || Shading) return;
        if (HasGhost && GhostState != BoilerGhostState.Dead && ShadowSeveredLeft <= 0 && !Shaded(Ghost))
            GhostShadow = CastCircleShadow(LanternPos, Ghost, Math.Max(0.45, GhostReach * 0.92), includeLow: LanternPlaced);
        if (Stage == BoilerStage.Chaos && Kuster is { Alive: true } k && !Shaded(k.Position))
            KusterShadow = CastCircleShadow(LanternPos, k.Position, 0.56, includeLow: LanternPlaced);
    }

    /// <summary>Attempts to pin an enemy's wall-reaching floor shadow when the blade is planted at <paramref name="bladeCenter"/>.</summary>
    private void TryPinShadowAt(Vector2d bladeCenter)
    {
        if (Stage < BoilerStage.ShadowPin || !LanternLit || Shading || pinImmunity > 0) return;

        if (HasGhost && GhostState != BoilerGhostState.Dead && GhostShadow != null && GhostShadow.Contains(bladeCenter))
        {
            var lb = bladeCenter - LanternPos;
            var lg = Ghost - LanternPos;
            if (lb.Length > lg.Length + 0.15 && lg.Dot(lb) > 0)
            {
                double maxD = Math.Max(GhostReach + 0.30, lb.Length - GhostReach - 0.35);
                Pin = new ShadowPinState
                {
                    Target = 0,
                    Distance = Math.Clamp((Ghost - bladeCenter).Length, GhostReach + 0.25, maxD),
                    Strain = 0
                };
                PinsLanded++;
                ghostNextAttack = PinAttackDelay;
                if (GhostState == BoilerGhostState.Lunge) EnterGhost(BoilerGhostState.Reel);
                else if (GhostState is BoilerGhostState.Gather or BoilerGhostState.Inhale or BoilerGhostState.Hurl) EnterGhost(BoilerGhostState.Drift);
                Tell(BoilerEventKind.ShadowPinned, Ghost);
                return;
            }
        }

        if (Stage == BoilerStage.Chaos && Kuster is { Alive: true } k && KusterShadow != null && KusterShadow.Contains(bladeCenter))
        {
            var lb = bladeCenter - LanternPos;
            var lk = k.Position - LanternPos;
            if (lb.Length > lk.Length + 0.15 && lk.Dot(lb) > 0)
            {
                double maxD = Math.Max(0.75, lb.Length - 0.85);
                Pin = new ShadowPinState
                {
                    Target = 1,
                    Distance = Math.Clamp((k.Position - bladeCenter).Length, 0.70, maxD),
                    Strain = 0
                };
                PinsLanded++;
                Tell(BoilerEventKind.ShadowPinned, k.Position);
            }
        }
    }

    internal void ReleasePin(bool dislodgeBlade, Vector2d at)
    {
        if (Pin == null) return;
        Pin = null;
        pinImmunity = dislodgeBlade ? 1.4 : 0.45;
        if (dislodgeBlade && Blade is { } b)
        {
            // Violent break-free knocks the blade slightly off the line so it no longer pins
            var away = b.Center - at;
            var nudge = away.Length > 1e-6 ? away.Normalized * 0.55 : new Vector2d(0.55, 0);
            var shifted = b.Center + nudge;
            if (!Stone(shifted, 0.18))
            {
                var half = (b.P1 - b.P0) * 0.5;
                Blade = new Segment2d(shifted - half, shifted + half);
            }
        }
        Tell(BoilerEventKind.PinBroken, at);
    }

    /// <summary>
    /// Enforces the clean geometric shadow-pin rule: the pinned enemy must stay on the segment between
    /// the lantern L and the planted blade B. Walking around B with L swings the enemy around B.
    /// </summary>
    private bool StepPinOn(int target, ref Vector2d pos, double radius, out bool slammed)
    {
        slammed = false;
        if (Pin == null || Pin.Target != target) return false;
        if (Blade is not { } blade || !LanternLit || Shading || !ClearLight(LanternPos, pos))
        {
            ReleasePin(dislodgeBlade: false, pos);
            return false;
        }

        var b = blade.Center;
        var v = LanternPos - b;
        double span = v.Length;
        double minR = Math.Max(0.40, radius * 0.65);
        double maxR = span - Math.Max(0.45, radius * 0.70);
        if (maxR < minR)
        {
            ReleasePin(dislodgeBlade: false, pos);
            return false;
        }

        var dir = v / span;
        // Enemy actively strains along the tether toward the nearest stone pillar to slip into stone shadow and break free
        double pullDir = PullTowardNearestShadow(pos, dir);
        Pin.Distance = Math.Clamp(Pin.Distance + pullDir * 1.05 * Dt, minR, maxR);
        var desired = b + dir * Pin.Distance;

        var delta = desired - pos;
        double distToLine = delta.Length;
        double swingSpeed = distToLine / Dt;
        double stepLen = Math.Min(distToLine, PinSwingSpeed * Dt);
        var candidate = distToLine > 1e-6 ? pos + (delta / distToLine) * stepLen : desired;

        Pin.SlamRest = Math.Max(0, Pin.SlamRest - Dt);
        if (!Stone(candidate, 0.26) && (Cage == null || Cage.Contains(candidate)))
        {
            pos = candidate;
        }
        else
        {
            // Swung into a stone pillar / copper boiler!
            if (swingSpeed > 2.2 && Pin.SlamRest <= 0)
            {
                slammed = true;
                PinSlams++;
                Pin.SlamRest = 0.75;
                Pin.Strain += 0.65;
                Tell(BoilerEventKind.PinSlam, pos);
            }
            // If forced far off the line by stone, the shadow breaks cleanly
            var proj = Math.Clamp((pos - b).Dot(dir), minR, maxR);
            double offLine = (pos - (b + dir * proj)).Length;
            if (offLine > 1.15)
            {
                ReleasePin(dislodgeBlade: false, pos);
                return false;
            }
        }

        // Tension builds steadily, faster while being swung hard — snaps free at PinMaxStrain
        Pin.Strain += Dt * (1.0 + (distToLine > 0.05 ? 0.45 : 0));
        if (Pin.Strain >= PinMaxStrain)
        {
            ReleasePin(dislodgeBlade: true, pos);
            return false;
        }
        return true;
    }

    private double PullTowardNearestShadow(Vector2d pos, Vector2d tetherDir)
    {
        double best = double.PositiveInfinity;
        double sign = 0;
        foreach (var pillar in StonePillars)
        {
            var c = Middle(pillar);
            double d = pos.Distance(c);
            if (d >= best) continue;
            best = d;
            // Move radially toward the pillar so it can step behind stone relative to LanternPos
            double proj = (c - pos).Dot(tetherDir);
            sign = Math.Abs(proj) < 0.15 ? 0 : Math.Sign(proj);
        }
        return sign;
    }

    private void GhostSlipCheck()
    {
        if (!Slips || Held || Pin is { Target: 0 } || SplitHalf is { Snagged: true } || GhostState is not (BoilerGhostState.Drift or BoilerGhostState.Inhale)) return;
        if (SlitLegs.Count == 0) return;
        var d = Ghost - SlitFrom;
        double along = d.Dot(SlitWay), beside = d.Dot(SlitWay.Perp);
        if (along <= 0 || along > (SlitLegs[0].To - SlitFrom).Length + GhostReach || Math.Abs(beside) > GhostReach + SlitWidth || !ClearLight(SlitFrom, Ghost)) return;
        var side = SlitWay.Perp * (beside >= 0 ? 1 : -1);
        if (Stone(Ghost + side * 1.3, 0.25) && !Stone(Ghost - side * 1.8, 0.25)) side = -side;
        ghostSlipWay = side;
        ghostSlipFor = SlitCharge;
        Tell(BoilerEventKind.Slip, Ghost);
    }

    private void ApplySlitToGhost()
    {
        var hot = SlitShape.Where(p => p.Hot).Select(p => p.Shape).ToList();
        var strong = SlitShape.Where(p => !p.Hot && !p.Weak).Select(p => p.Shape).ToList();
        var weak = SlitShape.Where(p => !p.Hot && p.Weak).Select(p => p.Shape).ToList();
        if (SlitWets) weak.Add(new GeneralPolygon2d(Puddle));

        var direct = SlitShape.Where(p => p.Turn == 0).Select(p => p.Shape).ToList();
        bool banked = !TouchesBody(WorldGhostBody(), direct) && (SplitHalf == null || !TouchesBody(WorldSplitBody()!, direct));

        double powerBoost = (1.0 + 0.25 * SlitChargePower) * (Pin is { Target: 0 } ? 1.45 : 1.0);
        bool cut = false;
        bool wasHot = false;
        if (hot.Count > 0 && TouchesAnyGhost(hot))
        {
            cut = TakeGhost(hot, HotCutBonus * powerBoost, hot: true);
            wasHot = cut;
        }
        if (!cut && strong.Count > 0 && TouchesAnyGhost(strong))
            cut = TakeGhost(strong, 1.0 * powerBoost, hot: false);
        if (!cut && weak.Count > 0 && GhostState != BoilerGhostState.Dead)
            cut = TakeGhost(weak, WeakShare * powerBoost, hot: false);

        if (cut && banked)
        {
            BankHits++;
            Tell(BoilerEventKind.Banked, Ghost);
        }
        if (wasHot)
        {
            HotHits++;
            Hold = Math.Max(Hold, 4);
            if (GhostState is BoilerGhostState.Drift or BoilerGhostState.Hurl)
            {
                EnterGhost(BoilerGhostState.Reel);
                GhostStateTime = Math.Max(0, ReelTime - 0.65);
            }
        }
        // A clean cut while pinned lets the ghost wrench free on impact with a brief stagger (one juicy combo per pin)
        if (cut && Pin is { Target: 0 })
        {
            ReleasePin(dislodgeBlade: false, Ghost);
            if (GhostState != BoilerGhostState.Dead)
            {
                EnterGhost(BoilerGhostState.Reel);
                GhostStateTime = Math.Max(0, ReelTime - 0.85);
            }
        }
    }

    private bool TouchesAnyGhost(IReadOnlyList<GeneralPolygon2d> light) =>
        TouchesBody(WorldGhostBody(), light) || (SplitHalf != null && TouchesBody(WorldSplitBody()!, light));

    private static bool TouchesBody(Polygon2d worldBody, IReadOnlyList<GeneralPolygon2d> light) =>
        light.Count > 0 && Clipper2Polygons.Intersection(new[] { new GeneralPolygon2d(worldBody) }, light).Polygons.Count > 0;

    private bool TakeGhost(IEnumerable<GeneralPolygon2d> light, double share, bool hot)
    {
        var lightList = light.ToList();
        double logicalMainBefore = ghostSettle > 0 ? Math.Max(GhostBody.Area, ghostRounded) : GhostBody.Area;
        bool hitMain = CutOneBody(WorldGhostBody(), logicalMainBefore, lightList, share, out var mainParts, out double mainTaken, out double mainKept);
        bool hitSplit = false;
        double splitTaken = 0;
        if (SplitHalf != null)
        {
            hitSplit = CutOneBody(WorldSplitBody()!, SplitHalf.Body.Area, lightList, share, out var splitParts, out splitTaken, out double splitKept);
            if (hitSplit)
            {
                if (splitParts.Count == 0 || splitKept < 0.08 * FullGhostArea)
                {
                    SplitHalf = null;
                }
                else
                {
                    var biggest = splitParts[0];
                    var mid = Middle(biggest.Outer);
                    SplitHalf.Body = new Polygon2d(biggest.Outer.Vertices.Select(v => v - mid));
                    if (!Stone(mid, 0.12)) SplitHalf.Position = mid;
                }
            }
        }

        if (!hitMain && !hitSplit) return false;
        double totalTaken = mainTaken + splitTaken;
        Tell(BoilerEventKind.Cut, Ghost, totalTaken / FullGhostArea, hot ? 2 : 1);

        if (hitMain)
        {
            if (mainParts.Count == 0)
            {
                ghostSettle = 0;
                if (SplitHalf != null)
                {
                    Ghost = SplitHalf.Position;
                    GhostBody = SplitHalf.Body;
                    SplitHalf = null;
                }
                else
                {
                    EnterGhost(BoilerGhostState.Dead);
                    Tell(BoilerEventKind.Won, Ghost);
                    return true;
                }
            }
            else
            {
                var first = mainParts[0];
                var midA = Middle(first.Outer);
                double beforeArea = GhostBody.Area;
                GhostBody = new Polygon2d(first.Outer.Vertices.Select(v => v - midA));
                if (!Stone(midA, 0.12) && (Cage == null || Cage.Contains(midA))) Ghost = midA;

                // Clean cut down the middle -> split into two magnetic halves!
                if (SplitHalf == null && mainParts.Count >= 2 && mainParts[1].Outer.Area >= SplitMinRatio * beforeArea)
                {
                    var second = mainParts[1];
                    var midB = Middle(second.Outer);
                    var sep = midB - Ghost;
                    var sepDir = sep.Length > 1e-4 ? sep.Normalized : SlitWay.Perp;
                    SplitHalf = new SplitGhostHalf
                    {
                        Position = Stone(midB, 0.18) ? Ghost + sepDir * 0.45 : midB,
                        Velocity = sepDir * 2.2,
                        Body = new Polygon2d(second.Outer.Vertices.Select(v => v - midB)),
                        Timer = SplitDuration
                    };
                    ghostSettle = 0;
                    SplitsTriggered++;
                    Hold = Math.Max(Hold, 3);
                    Tell(BoilerEventKind.GhostSplit, Ghost);
                }
                else
                {
                    ghostRounded = mainKept;
                    ghostSettle = 0.65;
                }
            }
        }

        if (TotalGhostArea < LastShare * FullGhostArea)
        {
            SplitHalf = null;
            ghostSettle = 0;
            ReleasePin(dislodgeBlade: false, Ghost);
            EnterGhost(BoilerGhostState.Dead);
            Tell(BoilerEventKind.Won, Ghost);
        }
        return true;
    }

    private static bool CutOneBody(Polygon2d worldBody, double logicalBefore, IReadOnlyList<GeneralPolygon2d> light, double share, out List<GeneralPolygon2d> orderedParts, out double taken, out double keptArea)
    {
        double before = worldBody.Area;
        var diff = Clipper2Polygons.Difference(new[] { new GeneralPolygon2d(worldBody) }, light).Polygons;
        orderedParts = diff.Where(p => p.Outer.Area > 0.02).OrderByDescending(p => p.Outer.Area).ToList();
        double biggest = orderedParts.Count > 0 ? orderedParts[0].Outer.Area : 0;
        double rawRemoved = before - biggest;
        if (rawRemoved < 1e-4 && orderedParts.Count < 2)
        {
            taken = 0;
            keptArea = logicalBefore;
            return false;
        }
        // True geometric area removed (no inflated floor when the ghost slips almost clear of a direct slit)
        double loss = (1 - Kept) * share * rawRemoved;
        keptArea = Math.Max(0, logicalBefore - loss);
        taken = logicalBefore - keptArea;
        return true;
    }

    private bool MoveGhost(Vector2d step)
    {
        var to = Ghost + step;
        if (Stone(to, 0.25) && !(Stone(Ghost, 0.25) && !Stone(to, 0) && Clearance(to) > Clearance(Ghost))) return false;
        if (Cage != null) { if (!Cage.Contains(to)) return false; }
        else if (InRingLight(to)) return false;
        Ghost = to;
        return true;
    }

    private void StepGhost()
    {
        if (GhostState == BoilerGhostState.Dead) return;
        GhostStateTime += Dt;
        pinImmunity = Math.Max(0, pinImmunity - Dt);

        // Settle shape back to blob after a non-splitting cut
        if (SplitHalf == null && ghostSettle > 0 && (ghostSettle -= Dt) <= 0 && ghostRounded > 0.05)
        {
            var round = Blob(1);
            double grow = Math.Sqrt(ghostRounded / round.Area);
            GhostBody = new Polygon2d(round.Vertices.Select(v => v * grow));
        }

        // Heal gently when completely free, unsplit, unpinned, and shadow not severed
        if (!Held && Pin == null && SplitHalf == null && ShadowSeveredLeft <= 0 && GhostState == BoilerGhostState.Drift && ghostSettle <= 0 && GhostShare < 1)
        {
            double grow = Math.Sqrt(Math.Min(1, GhostShare + HealPerSecond * Dt) / Math.Max(1e-4, GhostShare));
            GhostBody = new Polygon2d(GhostBody.Vertices.Select(v => v * grow));
        }

        // Magnetic split half pull-back
        StepSplitHalf();

        // Shadow pin enforcement (swings ghost around blade!)
        var gPos = Ghost;
        bool pinned = StepPinOn(0, ref gPos, Math.Max(0.45, GhostReach * 0.85), out bool pinSlam);
        Ghost = gPos;
        if (pinSlam)
        {
            // Slamming the ghost into a pillar chips a noticeable sliver
            var chip = new GeneralPolygon2d(Circle(Ghost, 0.42, 12));
            TakeGhost(new[] { chip }, 0.75, hot: false);
            if (GhostState == BoilerGhostState.Dead) return;
        }

        if (ghostSlipFor > 0 && !pinned)
        {
            ghostSlipFor -= Dt;
            if (!MoveGhost(ghostSlipWay * 6.8 * Dt) && !MoveGhost((ghostSlipWay + SlitWay).Normalized * 6.8 * Dt) && !MoveGhost((ghostSlipWay - SlitWay).Normalized * 6.8 * Dt))
                ghostSlipFor = 0;
        }

        // Target: if lantern sits unattended on the floor past the 1.15 s grace window, the ghost dives to snuff it!
        bool huntsLantern = LanternPlaced && LanternLit && !LanternFlying && lanternFloorTime > 1.15 && !pinned && !Held && Ghost.Distance(LanternPos) < 6.5;
        var target = huntsLantern ? LanternPos : Hunter;
        var to = target - Ghost;
        double far = to.Length;
        var way = far > 1e-6 ? to / far : new Vector2d(1, 0);

        switch (GhostState)
        {
            case BoilerGhostState.Drift:
                if (ghostSlipFor > 0) break;
                if (!pinned && SplitHalf is not { Snagged: true })
                    StepGhostDrift(way, far, huntsLantern);
                else
                    StepGhostPinnedAttacks(pinned);
                break;

            case BoilerGhostState.Gather:
                if (pinned) { EnterGhost(BoilerGhostState.Drift); break; }
                if (GhostStateTime >= GatherTime)
                {
                    var aimAt = huntsLantern ? LanternPos : Hunter + HunterVelocity * (far / LungeSpeed);
                    GhostLungeWay = (aimAt - Ghost).Length > 1e-6 ? (aimAt - Ghost).Normalized : way;
                    ghostLunged = 0;
                    EnterGhost(BoilerGhostState.Lunge);
                }
                break;

            case BoilerGhostState.Lunge:
                for (int k = 0; k < 4 && GhostState == BoilerGhostState.Lunge; k++)
                {
                    double step = LungeSpeed * Dt / 4;
                    var ahead = Ghost + GhostLungeWay * GhostReach * 0.6;
                    if (Shaded(ahead) || Shaded(Ghost + GhostLungeWay * step))
                    {
                        Tell(BoilerEventKind.ShadowBroke, ahead);
                        EnterGhost(BoilerGhostState.Reel);
                    }
                    else if (!MoveGhost(GhostLungeWay * step))
                    {
                        EnterGhost(BoilerGhostState.Drift);
                    }
                    else
                    {
                        ghostLunged += step;
                        if (LanternPlaced && LanternLit && !LanternFlying && (LanternPos - Ghost).Length < 0.42 + GhostReach * 0.55)
                        {
                            SnuffLantern(LanternPos);
                            EnterGhost(BoilerGhostState.Drift);
                        }
                        else if ((Hunter - Ghost).Length < HunterRadius + GhostReach * 0.68)
                        {
                            HurtHunter();
                            EnterGhost(BoilerGhostState.Drift);
                        }
                        else if (ghostLunged >= LungeLength)
                        {
                            EnterGhost(BoilerGhostState.Drift);
                        }
                    }
                }
                break;

            case BoilerGhostState.Reel:
                if (GhostStateTime >= ReelTime) { EnterGhost(BoilerGhostState.Drift); ghostNextAttack = 0.65; }
                break;

            case BoilerGhostState.Hurl:
                if (GhostStateTime < HurlTime) break;
                var toH = Hunter - Ghost;
                double dH = toH.Length;
                var lead = (Hunter + HunterVelocity * (dH / BallSpeed) * 0.45 - Ghost).Normalized;
                Balls.Add(new BoilerBall { At = Ghost + lead * (GhostReach * 0.5), Velocity = lead * BallSpeed });
                Tell(BoilerEventKind.Thrown, Ghost);
                EnterGhost(BoilerGhostState.Drift);
                break;

            case BoilerGhostState.Inhale:
                if (GhostStateTime < InhaleTime) break;
                Tell(BoilerEventKind.Wail, Ghost);
                var toHunter = Hunter - Ghost;
                double dHunter = toHunter.Length;
                var wWay = dHunter > 1e-6 ? toHunter / dHunter : new Vector2d(1, 0);
                if (dHunter < WailReach && ClearLight(Ghost, Hunter, includeLowOverride: false))
                {
                    bool blocked = (Shading && ShadowWay.Dot(-wWay) >= Math.Cos(ShadowHalfAngle)) || Shaded(Hunter);
                    if (blocked) Tell(BoilerEventKind.Blocked, Hunter);
                    else HurtHunter();
                }
                EnterGhost(BoilerGhostState.Drift);
                break;
        }
    }

    private void StepSplitHalf()
    {
        if (SplitHalf == null) return;
        SplitHalf.Timer -= Dt;
        var toMain = Ghost - SplitHalf.Position;
        double dist = toMain.Length;

        // Check if stone or light ring lies between the two halves!
        bool blocked = !ClearLight(SplitHalf.Position, Ghost, includeLowOverride: true) || (RingLeft > 0 && Ring.Any(r => r.Contains((SplitHalf.Position + Ghost) * 0.5)));
        if (blocked && !SplitHalf.Snagged)
        {
            SplitHalf.Snagged = true;
            Tell(BoilerEventKind.GhostSnagged, SplitHalf.Position);
        }
        else if (!blocked)
        {
            SplitHalf.Snagged = false;
        }

        // Initial outward velocity decays while magnetic pull draws halves back together
        SplitHalf.Velocity *= Math.Exp(-4.5 * Dt);
        var pull = dist > 0.05 ? (toMain / dist) * SplitPullSpeed : Vector2d.Zero;
        var step = (SplitHalf.Velocity + pull) * Dt;
        var next = SplitHalf.Position + step;
        if (!Stone(next, 0.22) && !InRingLight(next))
            SplitHalf.Position = next;

        // Reunite when close or timer expires
        if (dist < GhostReach * 0.75 || SplitHalf.Timer <= 0)
        {
            bool wasSnagged = SplitHalf.Snagged;
            double mainArea = ghostSettle > 0 ? Math.Max(GhostBody.Area, ghostRounded) : GhostBody.Area;
            double mergedArea = mainArea + SplitHalf.Body.Area;
            ghostSettle = 0;
            var round = Blob(1);
            double grow = Math.Sqrt(Math.Max(0.1, mergedArea) / round.Area);
            GhostBody = new Polygon2d(round.Vertices.Select(v => v * grow));
            SplitHalf = null;
            Tell(BoilerEventKind.GhostReunited, Ghost);
            if (wasSnagged && GhostState != BoilerGhostState.Dead)
                EnterGhost(BoilerGhostState.Reel);
        }
    }

    private void StepGhostPinnedAttacks(bool pinned)
    {
        if (!pinned || Pin == null) return;
        if ((ghostNextAttack -= Dt) > 0) return;
        if (!ClearLight(Ghost, Hunter, includeLowOverride: false)) return;
        double dH = Ghost.Distance(Hunter);
        // First counter-attack while pinned is a dodgeable ball; only wails if held near max strain
        if (Throws && Pin.Strain < 2.2) EnterGhost(BoilerGhostState.Hurl);
        else if (Wails && dH < WailReach) EnterGhost(BoilerGhostState.Inhale);
        else if (Throws) EnterGhost(BoilerGhostState.Hurl);
        ghostAttacks++;
        ghostNextAttack = 1.45;
    }

    private void StepGhostDrift(Vector2d way, double far, bool huntsLantern)
    {
        if (!Stands && ghostSettle <= 0)
        {
            if ((ghostTurnFor -= Dt) <= 0)
            {
                ghostTurnFor = 1.0 + 2.0 * Random();
                ghostTurn = Random() < 0.5 ? -1 : 1;
            }
            double speed = (huntsLantern ? 2.4 : 1.65) + 1.0 * (1 - GhostShare);
            var go = huntsLantern
                ? way
                : way.Perp * ghostTurn + way * Math.Clamp((far - (GhostWary ? 4.8 : 3.3)) * 0.8, -1, 1);
            if (go.Length > 1) go = go.Normalized;
            if (Shaded(Ghost + go * 0.35)) go = way.Perp * (way.Perp.Dot(ShadowWay) >= 0 ? 1 : -1) * 0.8;
            if (!MoveGhost(go * speed * Dt))
            {
                ghostTurn = -ghostTurn;
                if (!MoveGhost(go.Perp * speed * Dt)) MoveGhost(-go.Perp * speed * Dt);
            }

            // Reached unattended floor lantern directly while drifting
            if (huntsLantern && Ghost.Distance(LanternPos) < 0.55 + GhostReach * 0.5 && !Shaded(LanternPos))
            {
                SnuffLantern(LanternPos);
                return;
            }
        }

        if ((ghostNextAttack -= Dt) > 0) return;
        bool sight = ClearLight(Ghost, huntsLantern ? LanternPos : Hunter, includeLowOverride: false);
        if (!sight || Shaded(Ghost)) return;

        bool cry = Wails && (Held || !Lunges || (GhostWary ? ghostAttacks % 3 != 2 : ghostAttacks % 3 == 1));
        bool hurl = Throws && !Held && !huntsLantern && far > 2.2 && (GhostWary ? ghostAttacks % 3 == 2 : Lunges ? ghostAttacks % 3 == 2 : !Wails);
        if (cry && Ghost.Distance(Hunter) < WailReach) EnterGhost(BoilerGhostState.Inhale);
        else if (hurl) EnterGhost(BoilerGhostState.Hurl);
        else if (Lunges && !Held && (!GhostWary || huntsLantern) && far < LungeLength) EnterGhost(BoilerGhostState.Gather);
        else return;

        ghostAttacks++;
        ghostNextAttack = 0.72 + 0.48 * Random();
    }
}
