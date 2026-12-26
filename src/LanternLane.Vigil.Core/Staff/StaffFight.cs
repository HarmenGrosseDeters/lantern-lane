using g3;

namespace LanternLane.Vigil.Core.Staff;

/// <summary>
/// Deterministic 60 Hz rules for the fast-paced Quarterstaff + Parry-Charge -> Friendly-Fire Arena prototype.
/// Controls: WASD (fast movement), LMB (staff strike / charged friendly-fire launch), RMB (staff parry), Space (staff-vault dash).
/// </summary>
public sealed class StaffFight
{
    public const double Dt = 1.0 / 60.0;
    public const double Width = 18.0, Depth = 12.0;

    // Player feel: fast, responsive, zero sluggishness
    public const double HunterRadius = 0.34;
    public const double BaseSpeed = 6.40, ChargeSpeedBonus = 0.45;
    public const int MaxLives = 5, MaxCharge = 3;
    public const double HurtInvulnTime = 1.15;

    // Staff-Vault Dash (Space)
    public const double DashSpeed = 17.5, DashDuration = 0.19, DashCooldown = 0.38;

    // Staff Parry (RMB) — generous, crisp, chainable on success
    public const double ParryActiveTime = 0.36, ParryWhiffCooldown = 0.22, ParryGraceTime = 0.24, ParryRadius = 2.05;

    // Staff Strike & Charged Friendly-Fire Launch (LMB)
    public const double StrikeSwingTime = 0.16, StrikeCooldown = 0.24;
    public const double LightReach = 2.35, LightArcCos = 0.22, LightPushSpeed = 8.2;
    public const double ChargedReach = 2.70, ChargedArcCos = 0.18, ChargedLungeDist = 1.35;
    public const double LaunchSpeed = 18.5, HeavyLaunchSpeed = 16.0, LaunchDuration = 0.62;
    public const double AimAssistMaxAngle = 19.0 * Math.PI / 180.0;

    // Enemies (bold telegraphs, live friendly fire!)
    public const double ChargerSpeed = 4.10, ChargerWindup = 0.85, ChargerRushSpeed = 13.0, ChargerRushLength = 7.8, ChargerLaneHalfWidth = 0.56;
    public const double WardenSpeed = 3.05, WardenWindup = 0.95, WardenSweepReach = 2.95, WardenSweepArcCos = 0.34, WardenSweepDuration = 0.20;
    public const double SlingerSpeed = 3.40, SlingerWindup = 0.90, OrbSpeed = 8.8, ReflectedOrbSpeed = 20.5, OrbRadius = 0.32, OrbBlastRadius = 2.25;

    public const double InputBufferTime = 0.12;

    public IReadOnlyList<(Vector2d At, double Radius)> Pillars { get; }
    public StaffMode StartMode { get; }
    public int Wave { get; private set; }
    public bool Playground => StartMode == StaffMode.Playground;

    // Hunter state
    public Vector2d Hunter { get; private set; } = new(9.0, 4.2);
    public Vector2d HunterVelocity { get; private set; }
    public Vector2d Aim { get; private set; } = new(0, 1);
    public Vector2d AimPoint { get; private set; } = new(9.0, 8.0);
    public int Lives { get; private set; } = MaxLives;
    public int Charge { get; private set; }
    public double Time { get; private set; }
    public int Hold { get; private set; }

    public double DashLeft { get; private set; }
    public double DashRest { get; private set; }
    public Vector2d DashDir { get; private set; } = new(0, 1);
    public bool Dashing => DashLeft > 0;

    public double ParryLeft { get; private set; }
    public double ParryRest { get; private set; }
    public double ParryGrace { get; private set; }
    public bool Parrying => ParryLeft > 0 || ParryGrace > 0;
    public double ParrySpinAngle { get; private set; }

    public double StrikeLeft { get; private set; }
    public double StrikeRest { get; private set; }
    public bool StrikeWasCharged { get; private set; }
    public Vector2d StrikeDir { get; private set; } = new(0, 1);
    public int StrikeComboSide { get; private set; } = 1;

    public double HurtInvuln { get; private set; }
    public double HurtFlash { get; private set; }
    public string LastHurtCause { get; private set; } = "";
    public Vector2d LastHurtFrom { get; private set; }

    public List<StaffEnemy> Enemies { get; } = new();
    public List<StaffOrb> Orbs { get; } = new();
    public List<StaffEvent> Events { get; } = new();

    // Telemetry
    public int ParriesLanded { get; private set; }
    public int LaunchesLanded { get; private set; }
    public int FriendlyFireHits { get; private set; }
    public int FriendlyFireKills { get; private set; }
    public int WallSlams { get; private set; }
    public int MaxDominoChain { get; private set; }
    public int TotalKills { get; private set; }
    public bool Mercy { get; set; }

    public bool Won { get; private set; }
    public bool Lost => Lives <= 0;
    public bool Over => !Playground && (Won || Lost);

    private ulong rng;
    private int nextEnemyId = 1;
    private bool prevStrike, prevParry, prevDash;
    private double bufStrike, bufParry, bufDash;
    private double wavePause, wave3ReinforceDoneTimer;
    private bool wave3Reinforced;

    public StaffFight(uint seed, StaffMode mode = StaffMode.Wave1)
    {
        StartMode = mode;
        rng = seed * 0x9E3779B97F4A7C15UL + 1;

        Pillars = new (Vector2d, double)[]
        {
            (new(4.8, 3.3), 0.62),
            (new(13.2, 3.3), 0.62),
            (new(4.8, 8.7), 0.62),
            (new(13.2, 8.7), 0.62)
        };

        Wave = mode == StaffMode.Playground ? 0 : (int)mode;
        SpawnWave(Wave);
    }

    public double Random()
    {
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        return (rng >> 11) * (1.0 / (1UL << 53));
    }

    private void Tell(StaffEventKind kind, Vector2d at, Vector2d dir = default, int amount = 0, int chain = 0, string label = "") =>
        Events.Add(new StaffEvent(kind, at, dir, amount, chain, label));

    public void AddCharge(int delta) => Charge = Math.Clamp(Charge + delta, 0, MaxCharge);

    internal StaffEnemy AddEnemy(StaffEnemyKind kind, Vector2d pos, bool instant = false)
    {
        var (hp, rad) = kind switch
        {
            StaffEnemyKind.Charger => (3, 0.48),
            StaffEnemyKind.Warden => (6, 0.62),
            _ => (2, 0.44)
        };
        var toH = Hunter - pos;
        var e = new StaffEnemy
        {
            Id = nextEnemyId++,
            Kind = kind,
            Position = pos,
            Heading = toH.Length > 1e-6 ? Math.Atan2(toH.y, toH.x) : 0,
            Hp = hp,
            MaxHp = hp,
            Radius = rad,
            State = instant ? StaffEnemyState.Approach : StaffEnemyState.Spawn,
            StateTime = 0,
            Cooldown = instant ? 0.35 : 0.6 + 0.5 * Random()
        };
        Enemies.Add(e);
        return e;
    }

    internal void ClearForTest(Vector2d hunterPos, int startCharge = 0)
    {
        Enemies.Clear();
        Orbs.Clear();
        Hunter = hunterPos;
        HunterVelocity = Vector2d.Zero;
        Charge = startCharge;
        Lives = MaxLives;
        Won = false;
        HurtInvuln = 0;
        ParryLeft = ParryRest = ParryGrace = 0;
        DashLeft = DashRest = 0;
        StrikeLeft = StrikeRest = 0;
    }

    private void SpawnWave(int wave)
    {
        Enemies.Clear();
        Orbs.Clear();
        wave3Reinforced = false;
        wave3ReinforceDoneTimer = 0;
        switch (wave)
        {
            case 0: // Playground: 1 of each, respawns cleanly
                AddEnemy(StaffEnemyKind.Charger, new(5.0, 9.6));
                AddEnemy(StaffEnemyKind.Slinger, new(13.8, 9.4));
                AddEnemy(StaffEnemyKind.Warden, new(9.0, 10.2));
                Tell(StaffEventKind.WaveStarted, Hunter, amount: 0, label: "Playground — Practice Parry (RMB) & Charged Launch (LMB)!");
                break;
            case 1: // Wave 1: 2 Chargers + 1 Slinger
                AddEnemy(StaffEnemyKind.Charger, new(4.2, 9.8));
                AddEnemy(StaffEnemyKind.Charger, new(13.8, 9.8));
                AddEnemy(StaffEnemyKind.Slinger, new(9.0, 10.4));
                Tell(StaffEventKind.WaveStarted, Hunter, amount: 1, label: "Wave 1/3 — Parry (RMB) to Charge, LMB to Launch into Allies!");
                break;
            case 2: // Wave 2: 1 Bell-Warden + 2 Chargers + 1 Slinger
                AddEnemy(StaffEnemyKind.Warden, new(9.0, 10.2));
                AddEnemy(StaffEnemyKind.Charger, new(3.2, 8.8));
                AddEnemy(StaffEnemyKind.Charger, new(14.8, 8.8));
                AddEnemy(StaffEnemyKind.Slinger, new(13.5, 10.5));
                Tell(StaffEventKind.WaveStarted, Hunter, amount: 2, label: "Wave 2/3 — Bell-Warden! Bait his sweep or smash Chargers into him!");
                break;
            default: // Wave 3: Gauntlet (1 Warden + 2 Chargers + 1 Slinger, then 1 Warden + 1 Charger + 1 Slinger)
                AddEnemy(StaffEnemyKind.Warden, new(6.8, 10.3));
                AddEnemy(StaffEnemyKind.Charger, new(2.6, 8.4));
                AddEnemy(StaffEnemyKind.Charger, new(15.4, 8.4));
                AddEnemy(StaffEnemyKind.Slinger, new(11.8, 10.4));
                Tell(StaffEventKind.WaveStarted, Hunter, amount: 3, label: "Wave 3/3 — Chaos Gauntlet! Chain Dominos!");
                break;
        }
    }

    // ---------------------------------------------------------------- Geometry helpers

    public bool HitsPillarOrWall(Vector2d p, double margin)
    {
        if (p.x < margin || p.x > Width - margin || p.y < margin || p.y > Depth - margin) return true;
        for (int i = 0; i < Pillars.Count; i++)
        {
            double r = Pillars[i].Radius + margin;
            if (p.DistanceSquared(Pillars[i].At) < r * r) return true;
        }
        return false;
    }

    private Vector2d ResolveObstacles(Vector2d p, double margin, out Vector2d normal)
    {
        normal = Vector2d.Zero;
        if (p.x < margin) { p.x = margin; normal += new Vector2d(1, 0); }
        else if (p.x > Width - margin) { p.x = Width - margin; normal += new Vector2d(-1, 0); }
        if (p.y < margin) { p.y = margin; normal += new Vector2d(0, 1); }
        else if (p.y > Depth - margin) { p.y = Depth - margin; normal += new Vector2d(0, -1); }

        for (int i = 0; i < Pillars.Count; i++)
        {
            var d = p - Pillars[i].At;
            double minR = Pillars[i].Radius + margin;
            double distSq = d.LengthSquared;
            if (distSq < minR * minR)
            {
                double dist = Math.Sqrt(distSq);
                var n = dist > 1e-6 ? d / dist : new Vector2d(1, 0);
                p = Pillars[i].At + n * minR;
                normal += n;
            }
        }
        if (normal.LengthSquared > 1e-9) normal.Normalize();
        return p;
    }

    public bool ClearLine(Vector2d a, Vector2d b, double pad = 0.05)
    {
        var d = b - a;
        double len = d.Length;
        if (len < 1e-6) return true;
        var dir = d / len;
        for (int i = 0; i < Pillars.Count; i++)
        {
            var toP = Pillars[i].At - a;
            double proj = Math.Clamp(toP.Dot(dir), 0, len);
            var closest = a + dir * proj;
            double r = Pillars[i].Radius + pad;
            if (closest.DistanceSquared(Pillars[i].At) < r * r) return false;
        }
        return true;
    }

    /// <summary>Subtle magnetic aim-assist for launching enemies / reflecting orbs into other enemies.</summary>
    private Vector2d AssistedAim(Vector2d origin, Vector2d rawDir, int excludeId)
    {
        var dir = rawDir.Length > 1e-6 ? rawDir.Normalized : Aim;
        double minCos = Math.Cos(AimAssistMaxAngle);
        double bestScore = double.NegativeInfinity;
        Vector2d bestDir = dir;
        foreach (var e in Enemies)
        {
            if (!e.Alive || e.Id == excludeId || e.State == StaffEnemyState.Spawn) continue;
            var to = e.Position - origin;
            double dist = to.Length;
            if (dist < 0.4 || dist > 14.0) continue;
            var nd = to / dist;
            double dot = nd.Dot(dir);
            if (dot < minCos) continue;
            if (!ClearLine(origin, e.Position, pad: 0.15)) continue;
            double score = dot * 3.0 - dist * 0.05;
            if (score > bestScore)
            {
                bestScore = score;
                bestDir = nd;
            }
        }
        return bestDir;
    }

    // ---------------------------------------------------------------- Main 60 Hz Step

    public void Step(in StaffInput input)
    {
        Events.Clear();
        if (Hold > 0)
        {
            Hold--;
            return;
        }
        if (Over) return;

        Time += Dt;
        HurtInvuln = Math.Max(0, HurtInvuln - Dt);
        HurtFlash = Math.Max(0, HurtFlash - Dt * 3.2);
        DashRest = Math.Max(0, DashRest - Dt);
        ParryRest = Math.Max(0, ParryRest - Dt);
        ParryGrace = Math.Max(0, ParryGrace - Dt);
        StrikeLeft = Math.Max(0, StrikeLeft - Dt);
        StrikeRest = Math.Max(0, StrikeRest - Dt);

        // Input edge buffers so combat feels crisp and never drops inputs
        if (input.Strike && !prevStrike) bufStrike = InputBufferTime;
        else bufStrike = Math.Max(0, bufStrike - Dt);
        if (input.Parry && !prevParry) bufParry = InputBufferTime;
        else bufParry = Math.Max(0, bufParry - Dt);
        if (input.Dash && !prevDash) bufDash = InputBufferTime;
        else bufDash = Math.Max(0, bufDash - Dt);
        (prevStrike, prevParry, prevDash) = (input.Strike, input.Parry, input.Dash);

        AimPoint = input.Aim;
        var toAim = input.Aim - Hunter;
        if (toAim.Length > 1e-6) Aim = toAim.Normalized;

        // 1. Hunter actions (Parry > Dash > Strike)
        StepHunterActions(input);

        // 2. Hunter movement
        StepHunterMove(input);

        // 3. Orbs
        StepOrbs();

        // 4. Enemies & Flying Domino Physics
        StepEnemies();

        // 5. Cleanup dead & Wave progression
        StepWaves();
    }

    private Vector2d CursorDirFrom(Vector2d origin)
    {
        var d = AimPoint - origin;
        return d.Length > 0.75 ? d.Normalized : Aim;
    }

    private void StepHunterActions(in StaffInput input)
    {
        if (ParryLeft > 0)
        {
            ParryLeft = Math.Max(0, ParryLeft - Dt);
            ParrySpinAngle += Dt * 24.0;
            if (ParryLeft <= 0 && ParryGrace <= 0)
                ParryRest = ParryWhiffCooldown;
        }

        // Parry (RMB) — cancels strike recovery so defense is ALWAYS instantaneous!
        if (bufParry > 0 && ParryLeft <= 0 && ParryRest <= 0 && !Dashing)
        {
            bufParry = 0;
            ParryLeft = ParryActiveTime;
            StrikeLeft = 0;
            Tell(StaffEventKind.ParryStart, Hunter, Aim);
        }

        // Staff-Vault Dash (Space)
        if (bufDash > 0 && DashLeft <= 0 && DashRest <= 0)
        {
            bufDash = 0;
            var walk = input.Walk;
            DashDir = walk.Length > 0.15 ? walk.Normalized : Aim;
            DashLeft = DashDuration;
            DashRest = DashCooldown;
            ParryLeft = 0;
            Tell(StaffEventKind.Dash, Hunter, DashDir);
        }

        // Staff Strike / Charged Launch (LMB)
        if (bufStrike > 0 && StrikeRest <= 0 && !Dashing && ParryLeft <= 0)
        {
            bufStrike = 0;
            ExecuteStrike();
        }
    }

    private void StepHunterMove(in StaffInput input)
    {
        var prev = Hunter;
        if (DashLeft > 0)
        {
            DashLeft = Math.Max(0, DashLeft - Dt);
            Hunter = ResolveObstacles(Hunter + DashDir * DashSpeed * Dt, HunterRadius, out _);
        }
        else
        {
            var walk = input.Walk;
            if (walk.Length > 1) walk = walk.Normalized;
            double speed = BaseSpeed + Charge * ChargeSpeedBonus;
            if (ParryLeft > 0) speed *= 0.72;
            var targetVel = walk * speed;
            double blend = 1.0 - Math.Exp(-26.0 * Dt);
            var vel = HunterVelocity + (targetVel - HunterVelocity) * blend;
            Hunter = ResolveObstacles(Hunter + vel * Dt, HunterRadius, out _);
        }
        HunterVelocity = (Hunter - prev) / Dt;
    }

    private void ExecuteStrike()
    {
        bool chargedAttempt = Charge > 0;
        StrikeDir = Aim;
        StrikeComboSide = -StrikeComboSide;
        StrikeLeft = StrikeSwingTime;
        StrikeRest = StrikeCooldown;
        StrikeWasCharged = false;

        // Snappy forward step that stops cleanly in front of the nearest enemy so close strikes never overshoot!
        double lunge = chargedAttempt ? ChargedLungeDist : 0.45;
        foreach (var e in Enemies)
        {
            if (!e.Alive || e.State == StaffEnemyState.Spawn) continue;
            var toE = e.Position - Hunter;
            double along = toE.Dot(StrikeDir);
            double beside = Math.Abs(toE.Dot(StrikeDir.Perp));
            if (along > 0 && beside <= e.Radius + 0.65)
                lunge = Math.Min(lunge, Math.Max(0, along - (HunterRadius + e.Radius + 0.15)));
        }
        if (lunge > 1e-4)
            Hunter = ResolveObstacles(Hunter + StrikeDir * lunge, HunterRadius, out _);

        double reach = chargedAttempt ? ChargedReach : LightReach;
        double arcCos = chargedAttempt ? ChargedArcCos : LightArcCos;
        var hitList = new List<StaffEnemy>();

        foreach (var e in Enemies)
        {
            if (!e.Alive || e.State == StaffEnemyState.Spawn) continue;
            var d = e.Position - Hunter;
            double dist = d.Length;
            if (dist > reach + e.Radius) continue;
            if (dist > 0.35 && (d / dist).Dot(StrikeDir) < arcCos) continue;
            if (!ClearLine(Hunter, e.Position, pad: -0.10)) continue;
            hitList.Add(e);
        }

        // Also bat any incoming orb away if you strike it directly (extra responsive!)
        foreach (var orb in Orbs)
        {
            if (orb.Reflected) continue;
            var d = orb.Position - Hunter;
            if (d.Length <= reach + OrbRadius && (d.Length < 0.35 || d.Normalized.Dot(StrikeDir) >= arcCos))
            {
                ReflectOrb(orb, fromParry: false);
            }
        }

        if (hitList.Count == 0)
        {
            // NEVER waste Parry Charge on a whiff!
            Tell(StaffEventKind.Strike, Hunter + StrikeDir * 1.1, StrikeDir, amount: 0);
            return;
        }

        if (chargedAttempt)
        {
            Charge = Math.Max(0, Charge - 1);
            StrikeWasCharged = true;
            LaunchesLanded++;
            Hold = Math.Max(Hold, 4);
            Tell(StaffEventKind.ChargedLaunch, Hunter + StrikeDir * 1.2, StrikeDir, amount: hitList.Count, label: "LAUNCH!");

            foreach (var e in hitList)
            {
                DamageEnemy(e, 1, fromFriendlyFire: false, "Staff launch");
                if (!e.Alive) continue;
                var launchDir = AssistedAim(e.Position, CursorDirFrom(e.Position), e.Id);
                double spd = e.Kind == StaffEnemyKind.Warden && e.State != StaffEnemyState.Staggered ? HeavyLaunchSpeed : LaunchSpeed;
                LaunchEnemy(e, launchDir, spd, byPlayer: true, chain: 1);
            }
        }
        else
        {
            Hold = Math.Max(Hold, 2);
            Tell(StaffEventKind.Strike, Hunter + StrikeDir * 1.1, StrikeDir, amount: hitList.Count);
            foreach (var e in hitList)
            {
                DamageEnemy(e, 1, fromFriendlyFire: false, "Staff strike");
                if (!e.Alive) continue;
                var pushDir = (e.Position - Hunter).Length > 1e-5 ? (e.Position - Hunter).Normalized : StrikeDir;
                double pushScale = e.Kind == StaffEnemyKind.Warden ? 0.55 : 1.0;
                e.Velocity = pushDir * (LightPushSpeed * pushScale);
                e.Position = ResolveObstacles(e.Position + pushDir * (0.55 * pushScale), e.Radius, out _);
                if (e.Kind != StaffEnemyKind.Warden && e.State is StaffEnemyState.Approach or StaffEnemyState.Windup or StaffEnemyState.Recover)
                {
                    e.State = StaffEnemyState.Staggered;
                    e.StateTime = 0;
                    e.Cooldown = Math.Max(e.Cooldown, 0.35);
                }
            }
        }
    }

    private void LaunchEnemy(StaffEnemy e, Vector2d dir, double speed, bool byPlayer, int chain)
    {
        e.State = StaffEnemyState.Launched;
        e.StateTime = 0;
        e.Velocity = dir.Normalized * speed;
        e.LaunchLeft = LaunchDuration;
        e.DominoChain = chain;
        e.LaunchedByPlayer = byPlayer;
        e.HitEnemies.Clear();
        e.Flash = 1.0;
    }

    private void TriggerParrySuccess(Vector2d at, string label)
    {
        ParriesLanded++;
        AddCharge(1);
        DashRest = 0;
        ParryRest = 0;
        ParryGrace = ParryGraceTime;
        ParryLeft = Math.Max(ParryLeft, 0.08);
        Hold = Math.Max(Hold, 4);
        Tell(StaffEventKind.ParrySuccess, at, Aim, amount: Charge, label: label);
    }

    private void ReflectOrb(StaffOrb orb, bool fromParry)
    {
        var dir = AssistedAim(orb.Position, CursorDirFrom(orb.Position), excludeId: -1);
        orb.Reflected = true;
        orb.Velocity = dir * ReflectedOrbSpeed;
        orb.Age = 0;
        if (fromParry)
        {
            TriggerParrySuccess(orb.Position, "PARRY REFLECT! +CHARGE");
            Tell(StaffEventKind.ParryOrbReflect, orb.Position, dir);
        }
        else
        {
            Hold = Math.Max(Hold, 3);
            Tell(StaffEventKind.ParryOrbReflect, orb.Position, dir, label: "BATTED!");
        }
    }

    // ---------------------------------------------------------------- Orbs

    private void StepOrbs()
    {
        for (int i = Orbs.Count - 1; i >= 0; i--)
        {
            var orb = Orbs[i];
            orb.Age += Dt;
            if (orb.Age > 4.5) { Orbs.RemoveAt(i); continue; }

            var next = orb.Position + orb.Velocity * Dt;

            // Check Parry on incoming enemy orb (generous radius!)
            if (!orb.Reflected && Parrying && next.Distance(Hunter) <= ParryRadius)
            {
                orb.Position = next;
                ReflectOrb(orb, fromParry: true);
                continue;
            }

            // Pillar / wall hit
            if (HitsPillarOrWall(next, OrbRadius * 0.6))
            {
                ExplodeOrb(next, orb.Reflected, directVictimId: -1);
                Orbs.RemoveAt(i);
                continue;
            }

            // Enemy hit (LIVE FRIENDLY FIRE: even un-reflected enemy orbs blow up OTHER enemies!)
            StaffEnemy? hitEnemy = null;
            foreach (var e in Enemies)
            {
                if (!e.Alive || e.State == StaffEnemyState.Spawn) continue;
                if (!orb.Reflected && e.Id == orb.OwnerId && orb.Age < 0.35) continue;
                if (next.Distance(e.Position) <= e.Radius + OrbRadius)
                {
                    hitEnemy = e;
                    break;
                }
            }
            if (hitEnemy != null)
            {
                ExplodeOrb(next, orb.Reflected, directVictimId: hitEnemy.Id);
                Orbs.RemoveAt(i);
                continue;
            }

            // Hunter hit
            if (!orb.Reflected && !Dashing && next.Distance(Hunter) <= HunterRadius + OrbRadius)
            {
                HurtHunter("Censer-Slinger fire-orb", orb.Position);
                Tell(StaffEventKind.OrbExplode, next);
                Orbs.RemoveAt(i);
                continue;
            }

            orb.Position = next;
        }
    }

    private void ExplodeOrb(Vector2d at, bool reflected, int directVictimId)
    {
        int dmg = reflected ? 3 : 2;
        bool anyEnemyHit = false;
        foreach (var e in Enemies)
        {
            if (!e.Alive || e.State == StaffEnemyState.Spawn) continue;
            double dist = e.Position.Distance(at);
            if (e.Id == directVictimId || dist <= OrbBlastRadius + e.Radius)
            {
                anyEnemyHit = true;
                DamageEnemy(e, dmg, fromFriendlyFire: true, reflected ? "Reflected fire-orb" : "Slinger friendly-fire orb");
                if (e.Alive)
                {
                    var away = (e.Position - at).Length > 1e-5 ? (e.Position - at).Normalized : new Vector2d(1, 0);
                    e.Velocity = away * 9.0;
                    e.State = StaffEnemyState.Staggered;
                    e.StateTime = 0;
                    e.Cooldown = Math.Max(e.Cooldown, 0.9);
                }
            }
        }
        if (anyEnemyHit)
        {
            Hold = Math.Max(Hold, 4);
            Tell(StaffEventKind.FriendlyFireHit, at, amount: dmg, label: reflected ? "REFLECT BLAST!" : "FRIENDLY FIRE!");
        }
        Tell(StaffEventKind.OrbExplode, at, amount: reflected ? 2 : 1);
    }

    // ---------------------------------------------------------------- Enemies & Friendly Fire

    private void StepEnemies()
    {
        int activeWindups = Enemies.Count(e => e.Alive && e.State is StaffEnemyState.Windup or StaffEnemyState.Attack);

        foreach (var e in Enemies)
        {
            if (!e.Alive) continue;
            e.StateTime += Dt;
            e.Cooldown = Math.Max(0, e.Cooldown - Dt);
            e.Flash = Math.Max(0, e.Flash - Dt * 3.5);

            if (e.State == StaffEnemyState.Spawn)
            {
                if (e.StateTime >= 0.65)
                {
                    e.State = StaffEnemyState.Approach;
                    e.StateTime = 0;
                }
                continue;
            }

            if (e.State == StaffEnemyState.Launched)
            {
                StepLaunchedEnemy(e);
                continue;
            }

            if (e.State == StaffEnemyState.Staggered)
            {
                e.Position = ResolveObstacles(e.Position + e.Velocity * Dt, e.Radius, out _);
                e.Velocity *= Math.Exp(-7.5 * Dt);
                double stunLen = e.Kind == StaffEnemyKind.Warden ? 1.55 : 0.95;
                if (e.StateTime >= stunLen)
                {
                    e.State = StaffEnemyState.Approach;
                    e.StateTime = 0;
                    e.Cooldown = 0.45;
                }
                continue;
            }

            if (e.State == StaffEnemyState.Recover)
            {
                e.Position = ResolveObstacles(e.Position + e.Velocity * Dt, e.Radius, out _);
                e.Velocity *= Math.Exp(-8.0 * Dt);
                if (e.StateTime >= 0.42)
                {
                    e.State = StaffEnemyState.Approach;
                    e.StateTime = 0;
                }
                continue;
            }

            switch (e.Kind)
            {
                case StaffEnemyKind.Charger: StepCharger(e, ref activeWindups); break;
                case StaffEnemyKind.Warden: StepWarden(e, ref activeWindups); break;
                case StaffEnemyKind.Slinger: StepSlinger(e, ref activeWindups); break;
            }
        }

        // Gentle soft separation between standing enemies so they don't stack invisibly on the same pixel
        for (int i = 0; i < Enemies.Count; i++)
        {
            var a = Enemies[i];
            if (!a.Alive || a.State is StaffEnemyState.Launched or StaffEnemyState.Attack or StaffEnemyState.Spawn) continue;
            for (int j = i + 1; j < Enemies.Count; j++)
            {
                var b = Enemies[j];
                if (!b.Alive || b.State is StaffEnemyState.Launched or StaffEnemyState.Attack or StaffEnemyState.Spawn) continue;
                var d = b.Position - a.Position;
                double minDist = a.Radius + b.Radius + 0.12;
                double distSq = d.LengthSquared;
                if (distSq > 1e-6 && distSq < minDist * minDist)
                {
                    double dist = Math.Sqrt(distSq);
                    var push = (d / dist) * ((minDist - dist) * 0.5);
                    a.Position = ResolveObstacles(a.Position - push, a.Radius, out _);
                    b.Position = ResolveObstacles(b.Position + push, b.Radius, out _);
                }
            }
        }
    }

    private void StepLaunchedEnemy(StaffEnemy e)
    {
        e.LaunchLeft -= Dt;
        e.Tumble += Dt * 16.0;
        var next = e.Position + e.Velocity * Dt;

        // 1. Check collision with OTHER enemies -> EXPLOSIVE DOMINO CRASH!
        foreach (var other in Enemies)
        {
            if (!other.Alive || other.Id == e.Id || other.State == StaffEnemyState.Spawn || e.HitEnemies.Contains(other.Id))
                continue;
            if (next.Distance(other.Position) <= e.Radius + other.Radius + 0.18)
            {
                e.HitEnemies.Add(other.Id);
                int chain = e.DominoChain;
                MaxDominoChain = Math.Max(MaxDominoChain, chain);
                Hold = Math.Max(Hold, 5);

                // Huge payoff: 3 HP to victim, 2 HP to missile -> instant double-kill on light foes, halves a Warden!
                DamageEnemy(other, 3, fromFriendlyFire: true, "Domino crash");
                DamageEnemy(e, 2, fromFriendlyFire: true, "Domino crash");

                bool bonusCharge = chain >= 2;
                if (bonusCharge) AddCharge(1);

                string tag = chain >= 2
                    ? $"DOMINO x{chain}!{(bonusCharge ? " +CHARGE" : "")}"
                    : "FRIENDLY FIRE!";
                Tell(StaffEventKind.DominoCrash, (next + other.Position) * 0.5, e.Velocity.Normalized, amount: 3, chain: chain, label: tag);

                // Domino chain propagation: surviving victim rockets onward into the NEXT ally!
                if (other.Alive)
                {
                    var onward = AssistedAim(other.Position, e.Velocity.Normalized, other.Id);
                    LaunchEnemy(other, onward, 15.5, byPlayer: e.LaunchedByPlayer, chain: chain + 1);
                    other.HitEnemies.Add(e.Id);
                }

                // Missile stops stunned after impact
                if (e.Alive)
                {
                    e.State = StaffEnemyState.Staggered;
                    e.StateTime = 0;
                    e.Velocity = -e.Velocity * 0.18;
                    e.LaunchLeft = 0;
                }
                return;
            }
        }

        // 2. Check Pillar or Wall slam -> WALL-SLAM!
        var resolved = ResolveObstacles(next, e.Radius, out var normal);
        if (normal.LengthSquared > 0.5)
        {
            e.Position = resolved;
            WallSlams++;
            Hold = Math.Max(Hold, 3);
            DamageEnemy(e, 2, fromFriendlyFire: true, "Wall slam");
            Tell(StaffEventKind.WallSlam, resolved, normal, amount: 2, label: "WALL SLAM!");
            if (e.Alive)
            {
                e.State = StaffEnemyState.Staggered;
                e.StateTime = 0;
                e.Velocity = normal * 4.2;
                e.LaunchLeft = 0;
            }
            return;
        }

        e.Position = next;
        e.Velocity *= Math.Exp(-1.6 * Dt);
        if (e.LaunchLeft <= 0 || e.Velocity.Length < 4.5)
        {
            e.State = StaffEnemyState.Staggered;
            e.StateTime = 0;
        }
    }

    private void StepCharger(StaffEnemy e, ref int activeWindups)
    {
        var toH = Hunter - e.Position;
        double dist = toH.Length;
        var dirH = dist > 1e-6 ? toH / dist : new Vector2d(1, 0);

        switch (e.State)
        {
            case StaffEnemyState.Approach:
                e.Heading = Math.Atan2(dirH.y, dirH.x);
                var move = dist > 4.6 ? dirH : dirH.Perp * (e.Id % 2 == 0 ? 1 : -1) * 0.7 + dirH * 0.35;
                e.Position = ResolveObstacles(e.Position + move.Normalized * ChargerSpeed * Dt, e.Radius, out _);
                if (e.Cooldown <= 0 && activeWindups < 2 && dist >= 2.2 && dist <= 8.2 && ClearLine(e.Position, Hunter))
                {
                    e.State = StaffEnemyState.Windup;
                    e.StateTime = 0;
                    e.WindupDuration = ChargerWindup;
                    e.AttackDir = dirH;
                    e.AttackLength = Math.Min(ChargerRushLength, dist + 2.8);
                    e.HasHitHunter = false;
                    e.HitEnemies.Clear();
                    activeWindups++;
                    Tell(StaffEventKind.EnemyWindup, e.Position, dirH, amount: (int)e.Kind);
                }
                break;

            case StaffEnemyState.Windup:
                // Locks direction halfway through windup so player can read the lane and dash or parry cleanly!
                if (e.StateTime < ChargerWindup * 0.45)
                {
                    e.AttackDir = dirH;
                    e.Heading = Math.Atan2(dirH.y, dirH.x);
                }
                if (e.StateTime >= ChargerWindup)
                {
                    e.State = StaffEnemyState.Attack;
                    e.StateTime = 0;
                    e.AttackMoved = 0;
                    Tell(StaffEventKind.EnemyAttack, e.Position, e.AttackDir, amount: (int)e.Kind);
                }
                break;

            case StaffEnemyState.Attack:
                double step = ChargerRushSpeed * Dt;
                var next = e.Position + e.AttackDir * step;
                e.AttackMoved += step;

                // PARRY AIKIDO DEFLECT: sends Charger rocketing along player's mouse aim into allies!
                if (Parrying && next.Distance(Hunter) <= ParryRadius + e.Radius * 0.4)
                {
                    e.Position = next;
                    var deflectDir = AssistedAim(e.Position, CursorDirFrom(e.Position), e.Id);
                    TriggerParrySuccess(e.Position, "AIKIDO DEFLECT! +CHARGE");
                    Tell(StaffEventKind.ParryChargerDeflect, e.Position, deflectDir);
                    LaunchEnemy(e, deflectDir, LaunchSpeed, byPlayer: true, chain: 1);
                    return;
                }

                // LIVE FRIENDLY FIRE: Charger slams into another enemy!
                foreach (var other in Enemies)
                {
                    if (!other.Alive || other.Id == e.Id || other.State == StaffEnemyState.Spawn || e.HitEnemies.Contains(other.Id))
                        continue;
                    if (next.Distance(other.Position) <= e.Radius + other.Radius + 0.10)
                    {
                        e.HitEnemies.Add(other.Id);
                        Hold = Math.Max(Hold, 4);
                        DamageEnemy(other, 2, fromFriendlyFire: true, "Charger friendly-fire ram");
                        DamageEnemy(e, 1, fromFriendlyFire: true, "Charger rammed ally");
                        Tell(StaffEventKind.FriendlyFireHit, (next + other.Position) * 0.5, e.AttackDir, amount: 2, label: "FRIENDLY FIRE!");
                        if (other.Alive)
                        {
                            var onward = AssistedAim(other.Position, e.AttackDir, other.Id);
                            LaunchEnemy(other, onward, 13.5, byPlayer: false, chain: 1);
                            other.HitEnemies.Add(e.Id);
                        }
                        if (e.Alive)
                        {
                            e.State = StaffEnemyState.Staggered;
                            e.StateTime = 0;
                            e.Velocity = -e.AttackDir * 3.5;
                            e.Cooldown = 1.0;
                        }
                        return;
                    }
                }

                // Pillar / wall crash stuns the Charger!
                var resolved = ResolveObstacles(next, e.Radius, out var normal);
                if (normal.LengthSquared > 0.5)
                {
                    e.Position = resolved;
                    DamageEnemy(e, 1, fromFriendlyFire: true, "Charger wall crash");
                    Tell(StaffEventKind.WallSlam, resolved, normal, amount: 1, label: "WALL CRASH!");
                    if (e.Alive)
                    {
                        e.State = StaffEnemyState.Staggered;
                        e.StateTime = 0;
                        e.Velocity = normal * 3.5;
                        e.Cooldown = 1.0;
                    }
                    return;
                }

                e.Position = next;

                // Hit Hunter
                if (!e.HasHitHunter && !Dashing && e.Position.Distance(Hunter) <= HunterRadius + e.Radius)
                {
                    e.HasHitHunter = true;
                    HurtHunter("Iron Charger rush", e.Position);
                    e.State = StaffEnemyState.Recover;
                    e.StateTime = 0;
                    e.Cooldown = 1.1;
                    return;
                }

                if (e.AttackMoved >= e.AttackLength)
                {
                    e.State = StaffEnemyState.Recover;
                    e.StateTime = 0;
                    e.Cooldown = 0.95 + 0.35 * Random();
                }
                break;
        }
    }

    private void StepWarden(StaffEnemy e, ref int activeWindups)
    {
        var toH = Hunter - e.Position;
        double dist = toH.Length;
        var dirH = dist > 1e-6 ? toH / dist : new Vector2d(1, 0);

        switch (e.State)
        {
            case StaffEnemyState.Approach:
                e.Heading = Math.Atan2(dirH.y, dirH.x);
                if (dist > 1.8)
                    e.Position = ResolveObstacles(e.Position + dirH * WardenSpeed * Dt, e.Radius, out _);
                if (e.Cooldown <= 0 && activeWindups < 2 && dist <= WardenSweepReach + 0.35)
                {
                    e.State = StaffEnemyState.Windup;
                    e.StateTime = 0;
                    e.WindupDuration = WardenWindup;
                    e.AttackDir = dirH;
                    e.HasHitHunter = false;
                    e.HitEnemies.Clear();
                    activeWindups++;
                    Tell(StaffEventKind.EnemyWindup, e.Position, dirH, amount: (int)e.Kind);
                }
                break;

            case StaffEnemyState.Windup:
                // Locks aim cleanly before the white-gold parry flash!
                if (e.StateTime < WardenWindup * 0.42)
                {
                    e.AttackDir = dirH;
                    e.Heading = Math.Atan2(dirH.y, dirH.x);
                }
                if (e.StateTime >= WardenWindup)
                {
                    e.State = StaffEnemyState.Attack;
                    e.StateTime = 0;
                    Tell(StaffEventKind.EnemyAttack, e.Position, e.AttackDir, amount: (int)e.Kind);
                }
                break;

            case StaffEnemyState.Attack:
                if (e.StateTime >= 0.03 && e.StateTime <= 0.14)
                {
                    // 1. Check Hunter parry or hit inside the bold red wedge!
                    var dH = Hunter - e.Position;
                    bool inSweep = dH.Length <= WardenSweepReach + HunterRadius * 0.4
                                   && (dH.Length < 0.4 || dH.Normalized.Dot(e.AttackDir) >= WardenSweepArcCos)
                                   && ClearLine(e.Position, Hunter, pad: -0.05);
                    if (inSweep && Parrying)
                    {
                        TriggerParrySuccess(e.Position + e.AttackDir * 1.1, "PARRY! +CHARGE");
                        e.State = StaffEnemyState.Staggered;
                        e.StateTime = 0;
                        e.Velocity = -e.AttackDir * 4.5;
                        e.Cooldown = 1.2;
                        return;
                    }
                    if (!e.HasHitHunter && inSweep && !Dashing)
                    {
                        e.HasHitHunter = true;
                        HurtHunter("Bell-Warden sweep", e.Position);
                    }

                    // 2. LIVE FRIENDLY FIRE: Warden's giant bell-maul bats OTHER enemies flying!
                    foreach (var other in Enemies)
                    {
                        if (!other.Alive || other.Id == e.Id || other.State == StaffEnemyState.Spawn || e.HitEnemies.Contains(other.Id))
                            continue;
                        var dO = other.Position - e.Position;
                        if (dO.Length <= WardenSweepReach + other.Radius && (dO.Length < 0.4 || dO.Normalized.Dot(e.AttackDir) >= WardenSweepArcCos))
                        {
                            e.HitEnemies.Add(other.Id);
                            Hold = Math.Max(Hold, 4);
                            DamageEnemy(other, 3, fromFriendlyFire: true, "Warden friendly-fire sweep");
                            Tell(StaffEventKind.FriendlyFireHit, other.Position, e.AttackDir, amount: 3, label: "WARDEN SMASHED ALLY!");
                            if (other.Alive)
                            {
                                var batDir = dO.Length > 1e-5 ? dO.Normalized : e.AttackDir;
                                LaunchEnemy(other, AssistedAim(other.Position, batDir, other.Id), 15.0, byPlayer: false, chain: 1);
                            }
                        }
                    }
                }

                if (e.StateTime >= WardenSweepDuration)
                {
                    e.State = StaffEnemyState.Recover;
                    e.StateTime = 0;
                    e.Cooldown = 0.85 + 0.35 * Random();
                }
                break;
        }
    }

    private void StepSlinger(StaffEnemy e, ref int activeWindups)
    {
        var toH = Hunter - e.Position;
        double dist = toH.Length;
        var dirH = dist > 1e-6 ? toH / dist : new Vector2d(1, 0);

        switch (e.State)
        {
            case StaffEnemyState.Approach:
                e.Heading = Math.Atan2(dirH.y, dirH.x);
                Vector2d want = dist < 5.0 ? -dirH : dist > 9.0 ? dirH : dirH.Perp * (e.Id % 2 == 0 ? 1 : -1);
                e.Position = ResolveObstacles(e.Position + want.Normalized * SlingerSpeed * Dt, e.Radius, out _);
                if (e.Cooldown <= 0 && activeWindups < 2 && dist <= 12.5 && ClearLine(e.Position, Hunter))
                {
                    e.State = StaffEnemyState.Windup;
                    e.StateTime = 0;
                    e.WindupDuration = SlingerWindup;
                    e.AttackDir = dirH;
                    activeWindups++;
                    Tell(StaffEventKind.EnemyWindup, e.Position, dirH, amount: (int)e.Kind);
                }
                break;

            case StaffEnemyState.Windup:
                if (e.StateTime < SlingerWindup * 0.55)
                {
                    e.AttackDir = dirH;
                    e.Heading = Math.Atan2(dirH.y, dirH.x);
                }
                if (e.StateTime >= SlingerWindup)
                {
                    Orbs.Add(new StaffOrb
                    {
                        OwnerId = e.Id,
                        Position = e.Position + e.AttackDir * (e.Radius + 0.35),
                        Velocity = e.AttackDir * OrbSpeed
                    });
                    Tell(StaffEventKind.EnemyAttack, e.Position, e.AttackDir, amount: (int)e.Kind);
                    e.State = StaffEnemyState.Recover;
                    e.StateTime = 0;
                    e.Cooldown = 1.45 + 0.45 * Random();
                }
                break;
        }
    }

    private void DamageEnemy(StaffEnemy e, int dmg, bool fromFriendlyFire, string source)
    {
        if (!e.Alive) return;
        e.Hp = Math.Max(0, e.Hp - dmg);
        e.Flash = 1.0;
        if (fromFriendlyFire) FriendlyFireHits++;
        Tell(StaffEventKind.EnemyHit, e.Position, amount: dmg, label: source);

        if (e.Hp <= 0)
        {
            e.State = StaffEnemyState.Dead;
            e.StateTime = 0;
            TotalKills++;
            if (fromFriendlyFire) FriendlyFireKills++;
            Tell(StaffEventKind.EnemyKilled, e.Position, amount: (int)e.Kind, label: fromFriendlyFire ? "FF KILL!" : "");
        }
    }

    private void HurtHunter(string cause, Vector2d from)
    {
        if (HurtInvuln > 0) return;
        HurtInvuln = HurtInvulnTime;
        HurtFlash = 1.0;
        LastHurtCause = cause;
        LastHurtFrom = from;
        Hold = Math.Max(Hold, 4);
        if (!Mercy && !Playground) Lives = Math.Max(0, Lives - 1);
        Tell(StaffEventKind.HunterHurt, Hunter, (Hunter - from).Normalized, amount: Lives, label: $"Hit by {cause}!");
        if (Lives <= 0) Tell(StaffEventKind.Lost, Hunter, label: $"Defeated by {cause}");
    }

    // ---------------------------------------------------------------- Wave progression

    private void StepWaves()
    {
        int alive = Enemies.Count(e => e.Alive);

        if (Playground)
        {
            if (alive <= 1)
            {
                wavePause += Dt;
                if (wavePause >= 1.5)
                {
                    wavePause = 0;
                    SpawnWave(0);
                }
            }
            return;
        }

        // Wave 3 mid-wave reinforcement
        if (Wave == 3 && !wave3Reinforced)
        {
            wave3ReinforceDoneTimer += Dt;
            if (alive <= 2 || wave3ReinforceDoneTimer >= 12.0)
            {
                wave3Reinforced = true;
                AddEnemy(StaffEnemyKind.Warden, PickSafeSpawn(new(9.0, 10.4)));
                AddEnemy(StaffEnemyKind.Charger, PickSafeSpawn(new(2.5, 6.0)));
                AddEnemy(StaffEnemyKind.Slinger, PickSafeSpawn(new(15.5, 6.0)));
                Tell(StaffEventKind.WaveStarted, Hunter, amount: 3, label: "Reinforcements!");
                return;
            }
        }

        if (alive > 0) return;

        if (Wave >= 3)
        {
            Won = true;
            Tell(StaffEventKind.Won, Hunter, label: "Hall Cleared!");
            return;
        }

        if (wavePause <= 0)
        {
            Tell(StaffEventKind.WaveCleared, Hunter, amount: Wave, label: $"Wave {Wave} cleared! +1 Life");
            Lives = Math.Min(MaxLives, Lives + 1);
        }
        wavePause += Dt;
        if (wavePause >= 1.55)
        {
            wavePause = 0;
            Wave++;
            SpawnWave(Wave);
        }
    }

    private Vector2d PickSafeSpawn(Vector2d preferred)
    {
        if (preferred.Distance(Hunter) > 4.2 && !HitsPillarOrWall(preferred, 0.7)) return preferred;
        var alt = new Vector2d(Width - preferred.x, Depth - preferred.y);
        return !HitsPillarOrWall(alt, 0.7) ? alt : new Vector2d(9.0, 10.5);
    }
}
