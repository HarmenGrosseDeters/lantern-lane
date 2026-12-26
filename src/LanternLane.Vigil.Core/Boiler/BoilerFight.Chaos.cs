using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Boiler;

public sealed partial class BoilerFight
{
    private const double MothOrbitSpeed = 5.1, MothDiveSpeed = 14.8, MothWindup = 0.44, MothDiveTime = 0.62, MothStunTime = 2.4;
    private const double KusterWalkSpeed = 3.48, KusterRadius = 0.50, KusterWindup = 0.54, KusterSwingTime = 0.28, KusterRecover = 0.34, KusterStuckTime = 1.85, KusterStunTime = 1.9;

    private void StepChaos()
    {
        pinImmunity = Math.Max(0, pinImmunity - Dt);
        if (Moth != null) StepMoth(Moth);
        if (Kuster != null) StepKuster(Kuster);
        if (Won) Tell(BoilerEventKind.Won, Hunter);
    }

    // ---------------------------------------------------------------- Stage 3: Moth (laser-pointer rule)

    /// <summary>Finds the brightest visible light spot for the moth: reflection hotspot > placed lantern > carried lantern.</summary>
    private (Vector2d Target, bool IsKusterHotspot, bool IsPlacedLantern, bool HasLight) BrightestLightFor(BoilerMoth m)
    {
        // 1. Fresh reflection hotspot (laser-pointer lure!)
        LightHotspot? bestSpot = null;
        foreach (var h in Hotspots)
        {
            if (!ClearLight(m.Position, h.At, includeLowOverride: false)) continue;
            if (bestSpot == null || (h.OnKuster && !bestSpot.OnKuster) || h.Life > bestSpot.Life)
                bestSpot = h;
        }
        if (bestSpot != null) return (bestSpot.At, bestSpot.OnKuster, false, true);

        // 2. Placed lit lantern on the floor
        if (LanternPlaced && LanternLit && !LanternFlying && ClearLight(m.Position, LanternPos, includeLowOverride: false))
            return (LanternPos, false, true, true);

        // 3. Carried lit lantern (when shutter is NOT closed)
        if (!LanternPlaced && LanternLit && !Shading && !Relighting && ClearLight(m.Position, LanternPos, includeLowOverride: false))
            return (LanternPos, false, false, true);

        return (m.LastLight, false, false, false);
    }

    private void StepMoth(BoilerMoth m)
    {
        if (!m.Alive) return;
        m.Timer += Dt;
        m.Cooldown = Math.Max(0, m.Cooldown - Dt);

        var (lightTarget, isKusterSpot, isPlaced, hasLight) = BrightestLightFor(m);
        if (hasLight) m.LastLight = lightTarget;

        switch (m.State)
        {
            case BoilerMothState.Stunned:
                m.Velocity *= 0.84;
                if (m.Timer >= MothStunTime)
                {
                    m.State = BoilerMothState.Orbit;
                    m.Timer = 0;
                    m.Cooldown = 0.65;
                }
                return;

            case BoilerMothState.Windup:
                if (!hasLight)
                {
                    DropMoth(m);
                    return;
                }
                var to = lightTarget - m.Position;
                if (to.Length > 1e-6)
                {
                    m.DiveDir = to.Normalized;
                    m.Heading = Math.Atan2(m.DiveDir.y, m.DiveDir.x);
                }
                m.Velocity *= 0.82;
                if (m.Timer >= MothWindup)
                {
                    m.State = BoilerMothState.Dive;
                    m.Timer = 0;
                    m.Velocity = m.DiveDir * MothDiveSpeed;
                    Tell(BoilerEventKind.MothDive, m.Position);
                }
                return;

            case BoilerMothState.Dive:
                if (!hasLight)
                {
                    DropMoth(m);
                    return;
                }
                // Tracks the open light firmly so sidestepping with an open lantern does not dodge it!
                var toNow = lightTarget - m.Position;
                if (toNow.Length > 0.1 && toNow.Dot(m.DiveDir) > 0)
                {
                    double diff = Math.IEEERemainder(Math.Atan2(toNow.y, toNow.x) - Math.Atan2(m.DiveDir.y, m.DiveDir.x), Math.PI * 2);
                    double turn = Math.Clamp(diff, -6.8 * Dt, 6.8 * Dt);
                    double c = Math.Cos(turn), s = Math.Sin(turn);
                    m.DiveDir = new Vector2d(m.DiveDir.x * c - m.DiveDir.y * s, m.DiveDir.x * s + m.DiveDir.y * c);
                    m.Velocity = m.DiveDir * MothDiveSpeed;
                    m.Heading = Math.Atan2(m.DiveDir.y, m.DiveDir.x);
                }
                var next = m.Position + m.Velocity * Dt;
                if (TallStone(next, 0.22))
                {
                    DropMoth(m);
                    return;
                }
                m.Position = next;

                // Friendly fire: diving moth hits the Küster -> drains his hood glow & staggers him!
                if (Kuster is { Alive: true } k && m.Position.Distance(k.Position) < KusterRadius + 0.42)
                {
                    k.State = BoilerKusterState.Stunned;
                    k.Timer = 0;
                    k.HoodGlow = 0;
                    k.StuckAt = null;
                    k.Flash = 1.0;
                    FriendlyFireEvents++;
                    Tell(BoilerEventKind.MothHitKuster, k.Position);
                    DropMoth(m, stunOffset: 0.7);
                    return;
                }

                // Diving into placed lantern snuffs it!
                if (isPlaced && LanternPlaced && LanternLit && m.Position.Distance(LanternPos) < 0.48)
                {
                    SnuffLantern(LanternPos);
                    m.State = BoilerMothState.Orbit;
                    m.Timer = 0;
                    m.Cooldown = 1.0;
                    return;
                }

                // Diving into hunter hurts hunter
                if (!LanternPlaced && !Shading && m.Position.Distance(Hunter) < HunterRadius + 0.45)
                {
                    HurtHunter();
                    m.State = BoilerMothState.Orbit;
                    m.Timer = 0;
                    m.Cooldown = 0.85;
                    return;
                }

                if (m.Timer >= MothDiveTime || (isKusterSpot && m.Position.Distance(lightTarget) < 0.35))
                {
                    m.State = BoilerMothState.Orbit;
                    m.Timer = 0;
                    m.Cooldown = 0.65;
                }
                return;
        }

        // Orbit / approach brightest light
        var toward = m.LastLight - m.Position;
        double far = toward.Length;
        Vector2d want;
        if (!hasLight)
        {
            var circle = m.LastLight + new Vector2d(Math.Cos(Time * 2.1), Math.Sin(Time * 2.1)) * 1.4;
            want = (circle - m.Position);
        }
        else if (isKusterSpot)
        {
            want = toward;
        }
        else if (far > 3.6)
        {
            want = toward;
        }
        else
        {
            var n = far > 1e-6 ? toward / far : new Vector2d(1, 0);
            want = n.Perp * 0.9 + n * ((far - 2.6) * 0.8);
        }

        if (want.Length > 1e-6)
        {
            var step = want.Normalized * (hasLight ? MothOrbitSpeed : MothOrbitSpeed * 0.6) * Dt;
            var moved = m.Position + step;
            if (!TallStone(moved, 0.25)) m.Position = moved;
            else if (!TallStone(m.Position + new Vector2d(step.x, 0), 0.25)) m.Position += new Vector2d(step.x, 0);
            else if (!TallStone(m.Position + new Vector2d(0, step.y), 0.25)) m.Position += new Vector2d(0, step.y);
            m.Velocity = step / Dt;
            m.Heading = Math.Atan2(want.y, want.x);
        }

        double diveRange = isKusterSpot ? 6.8 : 5.2;
        if (hasLight && m.Cooldown <= 0 && far < diveRange)
        {
            m.State = BoilerMothState.Windup;
            m.Timer = 0;
            m.DiveDir = far > 1e-6 ? toward / far : new Vector2d(1, 0);
        }
    }

    private void DropMoth(BoilerMoth m, double stunOffset = 0)
    {
        m.State = BoilerMothState.Stunned;
        m.Timer = stunOffset;
        m.Velocity = Vector2d.Zero;
        Tell(BoilerEventKind.MothDropped, m.Position);
    }

    private void HitMoth(BoilerMoth m, int dmg)
    {
        if (!m.Alive) return;
        m.Hp -= dmg;
        if (m.Hp <= 0)
        {
            m.State = BoilerMothState.Dead;
            Tell(BoilerEventKind.MothDead, m.Position);
        }
        else
        {
            DropMoth(m, stunOffset: 0.6);
        }
    }

    // ---------------------------------------------------------------- Stage 3: Armoured Küster

    private void StepKuster(BoilerKuster k)
    {
        if (!k.Alive) return;
        k.Timer += Dt;
        k.Cooldown = Math.Max(0, k.Cooldown - Dt);
        k.Flash = Math.Max(0, k.Flash - Dt * 3.0);
        k.HoodGlow = k.State == BoilerKusterState.Windup ? Math.Clamp(k.Timer / KusterWindup, 0, 1) : Math.Max(0, k.HoodGlow - Dt * 2.0);

        var kPos = k.Position;
        bool pinned = StepPinOn(1, ref kPos, KusterRadius, out bool pinSlam);
        k.Position = kPos;
        if (pinSlam && k.State != BoilerKusterState.Stunned)
        {
            k.State = BoilerKusterState.Stunned;
            k.Timer = 0;
            k.StuckAt = null;
            k.Flash = 1.0;
        }

        switch (k.State)
        {
            case BoilerKusterState.Stunned:
                k.Velocity *= 0.80;
                if (k.Timer >= KusterStunTime)
                {
                    k.State = BoilerKusterState.Patrol;
                    k.Timer = 0;
                    k.Cooldown = 0.65;
                }
                return;

            case BoilerKusterState.PoleStuck:
                k.Velocity = Vector2d.Zero;
                if (k.Timer >= KusterStuckTime)
                {
                    k.StuckAt = null;
                    k.State = BoilerKusterState.Recover;
                    k.Timer = 0;
                }
                return;

            case BoilerKusterState.Windup:
                k.Velocity *= 0.82;
                if (!pinned && k.Timer < KusterWindup * 0.82)
                {
                    var aimPos = LanternPlaced && LanternLit && k.Position.Distance(LanternPos) < k.PoleReach + 1.2 ? LanternPos : Hunter;
                    var d = aimPos - k.Position;
                    if (d.Length > 1e-6)
                    {
                        k.AttackDir = d.Normalized;
                        k.Heading = Math.Atan2(k.AttackDir.y, k.AttackDir.x);
                    }
                }

                if (k.Timer >= KusterWindup)
                {
                    k.State = BoilerKusterState.Swing;
                    k.Timer = 0;
                    k.HasHit = false;
                    k.Swings++;
                    Tell(BoilerEventKind.KusterSwing, k.Position);
                }
                return;

            case BoilerKusterState.Swing:
                StepKusterSwing(k);
                return;

            case BoilerKusterState.Recover:
                k.Velocity *= 0.85;
                if (k.Timer >= KusterRecover)
                {
                    k.State = BoilerKusterState.Patrol;
                    k.Timer = 0;
                    k.Cooldown = 0.25 + 0.30 * Random();
                }
                return;
        }

        // Duty: if the lantern sits lit on the floor, march straight to snuff it!
        bool huntsLantern = LanternPlaced && LanternLit && !LanternFlying;
        k.State = huntsLantern ? BoilerKusterState.HuntLantern : BoilerKusterState.Patrol;
        var goal = huntsLantern ? LanternPos : Hunter;
        var toGoal = goal - k.Position;
        double dist = toGoal.Length;

        if (!pinned && dist > 1e-6)
        {
            var dir = toGoal / dist;
            k.Heading = Math.Atan2(dir.y, dir.x);
            double desiredRange = huntsLantern ? 0.65 : k.PoleReach * 0.82;
            if (dist > desiredRange)
            {
                var step = dir * KusterWalkSpeed * Dt;
                var next = Walked(k.Position, step, KusterRadius);
                if (!InRingLight(next))
                {
                    k.Velocity = (next - k.Position) / Dt;
                    k.Position = next;
                }
            }
            else k.Velocity = Vector2d.Zero;
        }

        if (huntsLantern && dist <= 1.25)
        {
            SnuffLantern(LanternPos);
            FriendlyFireEvents++;
            k.Cooldown = 0.85;
            return;
        }

        if (k.Cooldown <= 0 && dist <= k.PoleReach + 1.85 && ClearLight(k.Position, goal, includeLowOverride: false))
        {
            k.SideSwing = !k.PoleCut && (k.Swings % 2 == 0 || NearTallObstacle(k.Position, k.PoleReach));
            k.AttackDir = dist > 1e-6 ? toGoal / dist : new Vector2d(1, 0);
            k.Heading = Math.Atan2(k.AttackDir.y, k.AttackDir.x);
            k.State = BoilerKusterState.Windup;
            k.Timer = 0;
        }
    }

    private bool NearTallObstacle(Vector2d pos, double reach) =>
        TallObstacles.Any(o => o.DistanceSquared(pos) < reach * reach);

    private void StepKusterSwing(BoilerKuster k)
    {
        double u = Math.Clamp(k.Timer / KusterSwingTime, 0, 1);

        // Charges forward into his bell-pole sweep so mindless open-floor backpedaling gets caught (pillars, rings, moths & pins stop it!)
        if (Pin is not { Target: 1 } && u < 0.72)
        {
            var lungeNext = Walked(k.Position, k.AttackDir * 9.5 * Dt, KusterRadius);
            if (!InRingLight(lungeNext)) k.Position = lungeNext;
        }

        // Side sweep checks tall stone pillars and copper boilers -> sticks in stone!
        if (k.SideSwing && !k.PoleCut)
        {
            double baseAngle = Math.Atan2(k.AttackDir.y, k.AttackDir.x);
            double sweepAngle = baseAngle - 0.95 + 1.90 * u;
            var poleDir = new Vector2d(Math.Cos(sweepAngle), Math.Sin(sweepAngle));
            var stickAt = CheckPoleMeetsObstacle(k.Position, poleDir, k.PoleReach);
            if (stickAt is { } hit)
            {
                k.State = BoilerKusterState.PoleStuck;
                k.Timer = 0;
                k.StuckAt = hit;
                Tell(BoilerEventKind.KusterPoleStuck, hit);
                return;
            }
        }

        if (!k.HasHit && u >= 0.25 && u <= 0.85)
        {
            // Check snuffing placed lantern with swing
            if (LanternPlaced && LanternLit && !LanternFlying && k.Position.Distance(LanternPos) <= k.PoleReach)
            {
                var dir = (LanternPos - k.Position).Normalized;
                if (dir.Dot(k.AttackDir) >= (k.SideSwing ? 0.15 : 0.72))
                {
                    SnuffLantern(LanternPos);
                    k.HasHit = true;
                }
            }

            // Check hitting hunter (stone pillars block his swing!)
            double dH = k.Position.Distance(Hunter);
            if (!k.HasHit && dH <= k.PoleReach + HunterRadius * 0.5 && ClearLight(k.Position, Hunter, includeLowOverride: false))
            {
                var dir = (Hunter - k.Position).Normalized;
                double arcCos = k.SideSwing ? 0.05 : 0.70;
                if (dir.Dot(k.AttackDir) >= arcCos)
                {
                    k.HasHit = true;
                    HurtHunter();
                }
            }
        }

        if (k.Timer >= KusterSwingTime)
        {
            k.State = BoilerKusterState.Recover;
            k.Timer = 0;
        }
    }

    private Vector2d? CheckPoleMeetsObstacle(Vector2d from, Vector2d dir, double reach)
    {
        double best = reach;
        Vector2d? hit = null;
        foreach (var obs in TallObstacles)
            for (int i = 0; i < obs.VertexCount; i++)
            {
                double t = Meets(from, dir, obs[i], obs[(i + 1) % obs.VertexCount]);
                if (t > 0.75 && t < best)
                {
                    best = t;
                    hit = from + dir * t;
                }
            }
        return hit;
    }

    private void ApplySlitToChaos()
    {
        // 1. Moth: airborne moth evades plain direct 0-bounce slits; drop it (Space / pillar / Küster crash) or snipe it off a mirror!
        if (Moth is { Alive: true } m)
        {
            var mothPoly = Circle(m.Position, 0.45, 12);
            var hitMothPatches = SlitShape.Where(p => TouchesBody(mothPoly, new[] { p.Shape })).ToList();
            bool puddleHit = SlitWets && Puddle.Contains(m.Position);
            if (hitMothPatches.Count > 0 || puddleHit)
            {
                bool hot = hitMothPatches.Any(p => p.Hot);
                bool banked = hitMothPatches.Any(p => p.Turn > 0) || puddleHit;
                if (m.State == BoilerMothState.Stunned || hot || banked)
                {
                    HitMoth(m, hot || m.State == BoilerMothState.Stunned ? 2 : 1);
                    if (banked)
                    {
                        BankHits++;
                        Tell(BoilerEventKind.Banked, m.Position);
                    }
                }
            }
        }

        // 2. Küster: stuck pole cut, plate strip, or inner light wound
        if (Kuster is { Alive: true } k)
        {
            // Cut across stuck shaft
            if (k.State == BoilerKusterState.PoleStuck && k.StuckAt is { } stuck)
            {
                var shaftMid = (k.Position + stuck) * 0.5;
                var shaftPoly = Circle(shaftMid, 0.42, 10);
                if (TouchesBody(shaftPoly, SlitShape.Select(p => p.Shape).ToList()))
                    SeverKusterPole(k, shaftMid);
            }

            var kPoly = Circle(k.Position, KusterRadius + 0.12, 14);
            var hitPatches = SlitShape.Where(p => !p.FromKuster && TouchesBody(kPoly, new[] { p.Shape })).ToList();
            bool puddleSplash = k.Plates == 0 && SlitWets && Puddle.Contains(k.Position);
            if (hitPatches.Count == 0 && puddleSplash)
                hitPatches.Add(new SlitPatch(new GeneralPolygon2d(Puddle), Weak: true, Turn: 1, Hot: false));

            if (hitPatches.Count > 0)
            {
                bool isHot = hitPatches.Any(p => p.Hot);
                bool isBanked = hitPatches.Any(p => p.Turn > 0);
                bool isStrongBank = hitPatches.Any(p => p.Turn > 0 && !p.Weak);
                bool exposed = k.State is BoilerKusterState.Stunned or BoilerKusterState.PoleStuck || Pin is { Target: 1 };
                // Check if non-self-reflected hit comes truly from behind his breastplate
                var incoming = SlitLegs.LastOrDefault(l => !l.FromKuster && new Segment2d(l.From, l.To).DistanceSquared(k.Position) < 0.85 * 0.85);
                var fwd = new Vector2d(Math.Cos(k.Heading), Math.Sin(k.Heading));
                bool fromBehind = incoming.To != incoming.From && (incoming.To - incoming.From).Normalized.Dot(fwd) > 0.40;

                if (k.Plates > 0)
                {
                    if (isHot || isStrongBank || ((isBanked || fromBehind) && exposed))
                    {
                        StripKusterPlate(k, isHot);
                        if (isHot) HotHits++;
                        if (isBanked) BankHits++;
                    }
                    // Direct 0-bounce front shots reflect off his breastplate and leave a laser-pointer hotspot for the moth!
                }
                else
                {
                    WoundKusterInnerLight(k, isHot ? 0.50 : isBanked || exposed ? 0.36 : 0.28);
                    if (isHot) HotHits++;
                    if (isBanked) BankHits++;
                }

                if (Pin is { Target: 1 })
                    ReleasePin(dislodgeBlade: false, k.Position);
            }
        }
    }

    private void SabreHitChaos()
    {
        // Finish stunned moth or slash nearby moth
        if (Moth is { Alive: true } m && Hunter.Distance(m.Position) <= SabreReach + 0.45)
        {
            var dir = (m.Position - Hunter).Normalized;
            if (dir.Dot(Aim) >= SabreArcCos)
                HitMoth(m, m.State == BoilerMothState.Stunned ? 2 : 1);
        }

        if (Kuster is { Alive: true } k)
        {
            // Cut his stuck pole!
            if (k.State == BoilerKusterState.PoleStuck && k.StuckAt is { } stuck)
            {
                var mid = (k.Position + stuck) * 0.5;
                if (Hunter.Distance(mid) <= SabreReach + 0.65)
                {
                    SeverKusterPole(k, mid);
                    return;
                }
            }

            // Physical sabre strike when he is staggered, pinned, or struck from behind
            if (Hunter.Distance(k.Position) <= SabreReach + KusterRadius)
            {
                var toK = (k.Position - Hunter).Normalized;
                if (toK.Dot(Aim) >= SabreArcCos)
                {
                    var fwd = new Vector2d(Math.Cos(k.Heading), Math.Sin(k.Heading));
                    bool exposed = k.State is BoilerKusterState.Stunned or BoilerKusterState.PoleStuck || Pin is { Target: 1 } || toK.Dot(fwd) > 0.25;
                    if (k.Plates > 0 && exposed)
                        StripKusterPlate(k, hot: false);
                    else if (k.Plates == 0)
                        WoundKusterInnerLight(k, 0.42);
                }
            }
        }
    }

    private void SeverKusterPole(BoilerKuster k, Vector2d at)
    {
        k.PoleCut = true;
        k.PoleReach = 1.45;
        k.StuckAt = null;
        k.State = BoilerKusterState.Stunned;
        k.Timer = 0.6;
        Hold = Math.Max(Hold, 4);
        Tell(BoilerEventKind.KusterPoleCut, at);
    }

    private void StripKusterPlate(BoilerKuster k, bool hot)
    {
        k.Plates = Math.Max(0, k.Plates - 1);
        k.Flash = 1.0;
        Hold = Math.Max(Hold, hot ? 5 : 3);
        if (k.State is not BoilerKusterState.Stunned)
        {
            k.State = BoilerKusterState.Stunned;
            k.Timer = 0.85;
            k.StuckAt = null;
        }

        // Drop the stripped armour plate onto the floor as a live flat mirror segment!
        var side = new Vector2d(-Math.Sin(k.Heading), Math.Cos(k.Heading));
        var dropCenter = k.Position + side * (k.Plates % 2 == 0 ? 1.1 : -1.1);
        if (Stone(dropCenter, 0.35)) dropCenter = k.Position - side * (k.Plates % 2 == 0 ? 1.1 : -1.1);
        if (!Stone(dropCenter, 0.25))
        {
            var along = new Vector2d(Math.Cos(k.Heading + 0.55), Math.Sin(k.Heading + 0.55)) * 0.68;
            DroppedPlates.Add(new DroppedPlate(nextPlateId++, new Segment2d(dropCenter - along, dropCenter + along), along.Perp.Normalized));
            FriendlyFireEvents++;
        }
        Tell(BoilerEventKind.KusterPlateOff, k.Position, k.Plates);
    }

    private void WoundKusterInnerLight(BoilerKuster k, double amount)
    {
        k.InnerLight = Math.Max(0, k.InnerLight - amount);
        k.Flash = 1.0;
        Tell(BoilerEventKind.KusterWound, k.Position, k.InnerLight);
        if (k.InnerLight <= 0)
        {
            k.State = BoilerKusterState.Freed;
            ReleasePin(dislodgeBlade: false, k.Position);
            Tell(BoilerEventKind.KusterFreed, k.Position);
        }
    }
}
