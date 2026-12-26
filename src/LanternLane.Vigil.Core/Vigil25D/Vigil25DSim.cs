using g3;

namespace LanternLane.Vigil.Core.Vigil25D;

/// <summary>
/// Deterministic 60 Hz 2.5D side-scrolling simulation for the Vigil Vertical Slice:
/// Continuous 3-zone strip: Street Approach (0..26 m) -> Entrance Hall (26..52 m) -> Shattered Conservatory (52..78 m).
/// Combat: fast movement, Jump + Staff-Pogo, Bloodborne Quickstep Dash, Sabre <-> Clockwork Staff Trick-Weapon transform,
/// Lantern-Flash Parry (+Charge &amp; orb reflect), Ember Rally (non-gory Bloodborne health reclaim), and Friendly-Fire Launches.
/// </summary>
public sealed class Vigil25DSim
{
    public const double Dt = 1.0 / 60.0;
    public const double WorldMinX = 0.8, WorldMaxX = 77.2;
    public const double Gravity = 28.0;

    // Hunter feel (fast, aggressive, Ori traversal + Bloodborne combat)
    public const double HunterHalfW = 0.34, HunterHeight = 1.75;
    public const double BaseRunSpeed = 6.8, ChargeSpeedBonus = 0.42;
    public const double JumpSpeed = 13.4, CoyoteTime = 0.12;
    public const double DashSpeed = 18.0, DashDuration = 0.17, DashCooldown = 0.40;

    public const int MaxLives = 5, MaxCharge = 3;
    public const double RallyDuration = 3.5;
    public const double HurtInvulnTime = 1.05;

    // Lantern-Flash Parry (Bloodborne gun-parry without guns!)
    public const double ParryActiveTime = 0.34, ParryWhiffRest = 0.24, ParryRange = 2.6;

    // Trick Weapon: Short Sabre vs Extended Clockwork Fighting Staff
    public const double SabreReach = 2.15, SabreSwing = 0.15, SabreRest = 0.22;
    public const double StaffReach = 2.95, StaffSwing = 0.20, StaffRest = 0.30;
    public const double LaunchSpeed = 18.0, LaunchTime = 0.56;

    public IReadOnlyList<Platform25D> Platforms { get; }
    public List<Enemy25D> Enemies { get; } = new();
    public List<Orb25D> Orbs { get; } = new();
    public List<Event25D> Events { get; } = new();

    // Hunter state
    public Vector2d Hunter { get; private set; } = new(7.5, 0.0);
    public Vector2d Velocity { get; private set; }
    public int Facing { get; private set; } = 1;
    public bool Grounded { get; private set; } = true;
    public double CoyoteLeft { get; private set; }

    public int Lives { get; private set; } = MaxLives;
    public int Charge { get; private set; }
    public double RallyLeft { get; private set; }
    public int RallyHits { get; private set; }
    public TrickForm Form { get; private set; } = TrickForm.SabreLantern;

    public double DashLeft { get; private set; }
    public double DashRest { get; private set; }
    public int DashDir { get; private set; } = 1;
    public bool Dashing => DashLeft > 0;

    public double ParryLeft { get; private set; }
    public double ParryRest { get; private set; }
    public bool Parrying => ParryLeft > 0;

    public double StrikeLeft { get; private set; }
    public double StrikeRest { get; private set; }
    public bool StrikeWasCharged { get; private set; }
    public bool StrikeWasTransform { get; private set; }
    public int ComboStep { get; private set; }

    public double HurtInvuln { get; private set; }
    public double HurtFlash { get; private set; }
    public string LastHurtCause { get; private set; } = "";
    public Vigil25DZone CurrentZone { get; private set; } = Vigil25DZone.StreetApproach;

    public double Time { get; private set; }
    public int Hold { get; private set; }
    public int ParriesLanded { get; private set; }
    public int RallyHeals { get; private set; }
    public int FriendlyFireHits { get; private set; }
    public int TotalKills { get; private set; }
    public bool Mercy { get; set; }

    private ulong rng;
    private int nextId = 1;
    private bool prevJump, prevDash, prevStrike, prevParry, prevTransform;
    private double bufJump, bufDash, bufStrike, bufParry, bufTransform;

    public Vigil25DSim(uint seed = 1)
    {
        rng = seed * 0x9E3779B97F4A7C15UL + 1;

        Platforms = new Platform25D[]
        {
            // Continuous wet stone ground across all 3 zones (with gentle elevation rise into Conservatory!)
            new(0.0, 26.5, 0.0, 3.6, OneWay: false, HasUnderside: false),    // Zone A: Street Approach
            new(26.0, 52.5, 0.0, 3.6, OneWay: false, HasUnderside: false),   // Zone B: Entrance Hall
            new(52.0, 62.5, 0.0, 3.6, OneWay: false, HasUnderside: false),   // Zone C: Conservatory lower floor
            new(62.2, 78.0, 0.8, 4.4, OneWay: false, HasUnderside: false),   // Zone C: Conservatory raised terrace

            // Traversable upper ledges & Gothic balconies (Ori verticality + shortcut perches!)
            new(16.0, 22.8, 2.7, 0.68, OneWay: true, HasUnderside: true),    // Street Approach stone portico balcony
            new(31.0, 37.8, 3.05, 0.65, OneWay: true, HasUnderside: true),   // Entrance Hall oak gallery west
            new(42.8, 49.5, 3.05, 0.65, OneWay: true, HasUnderside: true),   // Entrance Hall oak gallery east
            new(55.5, 61.2, 2.6, 0.65, OneWay: true, HasUnderside: true),    // Conservatory iron catwalk
            new(66.0, 74.5, 3.5, 0.68, OneWay: true, HasUnderside: true),    // Conservatory upper terrace overlook
        };

        SpawnSliceCast();
    }

    private void SpawnSliceCast()
    {
        Enemies.Clear();
        Orbs.Clear();
        // Zone A: Street Approach — Well-Drowned patrolling beside the mossy stone well
        AddEnemy(Enemy25DKind.WellDrowned, Vigil25DZone.StreetApproach, new(14.8, 0.0));
        // Zone B: Entrance Hall — Hall Guard + Censer Server (teaches Lantern-Flash Parry -> Transform Staff Launch!)
        AddEnemy(Enemy25DKind.HallGuard, Vigil25DZone.EntranceHall, new(39.6, 0.0));
        AddEnemy(Enemy25DKind.CenserServer, Vigil25DZone.EntranceHall, new(44.2, 0.0));
        // Zone C: Shattered Conservatory — Shadow Lurker on mossy terrace + hovering Lantern Moth + far Hall Guard
        AddEnemy(Enemy25DKind.ShadowLurker, Vigil25DZone.Conservatory, new(64.8, 0.8));
        AddEnemy(Enemy25DKind.LanternMoth, Vigil25DZone.Conservatory, new(66.6, 3.6));
        AddEnemy(Enemy25DKind.HallGuard, Vigil25DZone.Conservatory, new(72.2, 0.8));
    }

    internal void ClearForTest(Vector2d hunterPos, int charge = 0, TrickForm form = TrickForm.SabreLantern)
    {
        Enemies.Clear();
        Orbs.Clear();
        Hunter = hunterPos;
        Velocity = Vector2d.Zero;
        Facing = 1;
        Grounded = true;
        Lives = MaxLives;
        Charge = charge;
        RallyLeft = 0;
        RallyHits = 0;
        Form = form;
        HurtInvuln = 0;
        ParryLeft = ParryRest = DashLeft = DashRest = StrikeLeft = StrikeRest = 0;
    }

    internal Enemy25D AddEnemy(Enemy25DKind kind, Vigil25DZone zone, Vector2d pos)
    {
        var (hp, hw, h, fly) = kind switch
        {
            Enemy25DKind.WellDrowned => (3, 0.42, 1.75, false),
            Enemy25DKind.HallGuard => (5, 0.50, 2.10, false),
            Enemy25DKind.CenserServer => (3, 0.38, 1.85, false),
            Enemy25DKind.ShadowLurker => (3, 0.42, 1.25, false),
            _ => (2, 0.45, 0.85, true)
        };
        var e = new Enemy25D
        {
            Id = nextId++,
            Kind = kind,
            Zone = zone,
            Position = pos,
            HomeX = pos.x,
            Hp = hp,
            MaxHp = hp,
            HalfWidth = hw,
            Height = h,
            Flying = fly,
            Cooldown = 0.5 + 0.5 * Random()
        };
        Enemies.Add(e);
        return e;
    }

    public double Random()
    {
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        return (rng >> 11) * (1.0 / (1UL << 53));
    }

    public static Vigil25DZone ZoneAt(double x) =>
        x < 26.2 ? Vigil25DZone.StreetApproach : x < 52.2 ? Vigil25DZone.EntranceHall : Vigil25DZone.Conservatory;

    public static string ZoneTitle(Vigil25DZone z) => z switch
    {
        Vigil25DZone.StreetApproach => "STREET APPROACH",
        Vigil25DZone.EntranceHall => "ENTRANCE HALL",
        _ => "SHATTERED CONSERVATORY"
    };

    private void Tell(Event25DKind kind, Vector2d at, int dir = 1, int amount = 0, string label = "") =>
        Events.Add(new Event25D(kind, at, dir, amount, label));

    public void TeleportToZone(Vigil25DZone zone)
    {
        Hunter = zone switch
        {
            Vigil25DZone.StreetApproach => new(7.5, 0.0),
            Vigil25DZone.EntranceHall => new(34.0, 0.0),
            _ => new(60.2, 0.0)
        };
        Velocity = Vector2d.Zero;
        Grounded = true;
        CurrentZone = zone;
        Tell(Event25DKind.ZoneChanged, Hunter, amount: (int)zone, label: ZoneTitle(zone));
    }

    public void Step(in Input25D input)
    {
        Events.Clear();

        // Capture rising-edge presses even during hitstop so mid-combo Transform/Parry presses are never dropped!
        if (input.Jump && !prevJump) bufJump = 0.14;
        if (input.Dash && !prevDash) bufDash = 0.14;
        if (input.Strike && !prevStrike) bufStrike = 0.14;
        if (input.Parry && !prevParry) bufParry = 0.14;
        if (input.Transform && !prevTransform) bufTransform = 0.14;
        (prevJump, prevDash, prevStrike, prevParry, prevTransform) = (input.Jump, input.Dash, input.Strike, input.Parry, input.Transform);

        if (Hold > 0) { Hold--; return; }
        if (Lives <= 0) return;

        Time += Dt;
        HurtInvuln = Math.Max(0, HurtInvuln - Dt);
        HurtFlash = Math.Max(0, HurtFlash - Dt * 3.0);
        DashRest = Math.Max(0, DashRest - Dt);
        ParryRest = Math.Max(0, ParryRest - Dt);
        StrikeLeft = Math.Max(0, StrikeLeft - Dt);
        StrikeRest = Math.Max(0, StrikeRest - Dt);
        if (RallyLeft > 0)
        {
            RallyLeft = Math.Max(0, RallyLeft - Dt);
            if (RallyLeft <= 0) RallyHits = 0;
        }

        if (Math.Abs(input.MoveX) > 0.15 && !Dashing && StrikeLeft <= 0)
            Facing = input.MoveX > 0 ? 1 : -1;

        StepHunterActions(input);
        StepHunterPhysics(input);
        StepOrbs();
        StepEnemies();

        bufJump = Math.Max(0, bufJump - Dt);
        bufDash = Math.Max(0, bufDash - Dt);
        bufStrike = Math.Max(0, bufStrike - Dt);
        bufParry = Math.Max(0, bufParry - Dt);
        bufTransform = Math.Max(0, bufTransform - Dt);

        var zNow = ZoneAt(Hunter.x);
        if (zNow != CurrentZone)
        {
            CurrentZone = zNow;
            Tell(Event25DKind.ZoneChanged, Hunter, amount: (int)zNow, label: ZoneTitle(zNow));
        }
    }

    private void StepHunterActions(in Input25D input)
    {
        if (ParryLeft > 0)
        {
            ParryLeft = Math.Max(0, ParryLeft - Dt);
            if (ParryLeft <= 0) ParryRest = ParryWhiffRest;
        }

        // Trick-Weapon Transform (Q): switches Sabre <-> Clockwork Staff (and fires an immediate Transform Attack if mid-combo!)
        if (bufTransform > 0 && !Dashing)
        {
            bufTransform = 0;
            Form = Form == TrickForm.SabreLantern ? TrickForm.ClockworkStaff : TrickForm.SabreLantern;
            Tell(Event25DKind.Transform, Hunter + new Vector2d(Facing * 0.6, 1.0), Facing, (int)Form,
                Form == TrickForm.ClockworkStaff ? "CLOCKWORK STAFF" : "SABRE & LANTERN");
            if (StrikeLeft > 0 || StrikeRest > 0.04)
                ExecuteStrike(isTransformStrike: true, downHeld: input.DownHeld);
        }

        // Lantern-Flash Parry (RMB) — cancels strike lag cleanly!
        if (bufParry > 0 && ParryLeft <= 0 && ParryRest <= 0 && !Dashing)
        {
            bufParry = 0;
            ParryLeft = ParryActiveTime;
            StrikeLeft = 0;
            Tell(Event25DKind.ParryStart, Hunter + new Vector2d(Facing * 0.8, 1.15), Facing);
        }

        // Bloodborne Quickstep Dash (Shift)
        if (bufDash > 0 && DashLeft <= 0 && DashRest <= 0)
        {
            bufDash = 0;
            DashDir = Math.Abs(input.MoveX) > 0.15 ? (input.MoveX > 0 ? 1 : -1) : Facing;
            Facing = DashDir;
            DashLeft = DashDuration;
            DashRest = DashCooldown;
            ParryLeft = 0;
            Velocity = new Vector2d(DashDir * DashSpeed, 0);
            Tell(Event25DKind.Dash, Hunter + new Vector2d(0, 0.9), DashDir);
        }

        // Jump (with Coyote Time!)
        if (bufJump > 0 && (Grounded || CoyoteLeft > 0) && !Dashing)
        {
            bufJump = 0;
            Grounded = false;
            CoyoteLeft = 0;
            Velocity = new Vector2d(Velocity.x, JumpSpeed);
            Tell(Event25DKind.Jump, Hunter, Facing);
        }

        // Strike / Charged Friendly-Fire Launch (LMB)
        if (bufStrike > 0 && StrikeRest <= 0 && !Dashing && ParryLeft <= 0)
        {
            bufStrike = 0;
            ExecuteStrike(isTransformStrike: false, downHeld: input.DownHeld);
        }
    }

    private void StepHunterPhysics(in Input25D input)
    {
        double prevY = Hunter.y;
        if (DashLeft > 0)
        {
            DashLeft = Math.Max(0, DashLeft - Dt);
            Hunter = new Vector2d(Math.Clamp(Hunter.x + DashDir * DashSpeed * Dt, WorldMinX, WorldMaxX), Hunter.y);
            if (DashLeft <= 0) Velocity = new Vector2d(DashDir * BaseRunSpeed * 0.55, 0);
        }
        else
        {
            double maxSpd = BaseRunSpeed + Charge * ChargeSpeedBonus;
            if (ParryLeft > 0) maxSpd *= 0.65;
            double targetVx = Math.Clamp(input.MoveX, -1, 1) * maxSpd;
            double accel = Grounded ? 28.0 : 18.0;
            double vx = Velocity.x + (targetVx - Velocity.x) * (1.0 - Math.Exp(-accel * Dt));
            double vy = Velocity.y - Gravity * Dt;
            Velocity = new Vector2d(vx, Math.Max(vy, -22.0));
            Hunter = new Vector2d(Math.Clamp(Hunter.x + Velocity.x * Dt, WorldMinX, WorldMaxX), Hunter.y + Velocity.y * Dt);
        }

        // Platform landing & solid step handling
        bool landed = false;
        double bestTop = double.NegativeInfinity;
        foreach (var p in Platforms)
        {
            if (Hunter.x + HunterHalfW < p.X0 || Hunter.x - HunterHalfW > p.X1) continue;
            if (p.OneWay && input.DownHeld) continue;
            if (Velocity.y <= 0 && prevY >= p.TopY - 0.28 && Hunter.y <= p.TopY + 0.04)
            {
                if (p.TopY > bestTop) { bestTop = p.TopY; landed = true; }
            }
            else if (!p.OneWay && Hunter.y < p.TopY - 0.15 && prevY < p.TopY - 0.15)
            {
                // Low step-up or solid wall curb (e.g. Conservatory 0.8 m terrace step)
                if (p.TopY - prevY <= 0.85 && Hunter.y <= p.TopY)
                {
                    bestTop = Math.Max(bestTop, p.TopY);
                    landed = true;
                }
            }
        }

        if (landed)
        {
            Hunter = new Vector2d(Hunter.x, bestTop);
            Velocity = new Vector2d(Velocity.x, 0);
            Grounded = true;
            CoyoteLeft = CoyoteTime;
        }
        else
        {
            Grounded = false;
            CoyoteLeft = Math.Max(0, CoyoteLeft - Dt);
            if (Hunter.y < 0.0)
            {
                Hunter = new Vector2d(Hunter.x, 0.0);
                Velocity = new Vector2d(Velocity.x, 0);
                Grounded = true;
                CoyoteLeft = CoyoteTime;
            }
        }
    }

    private void ExecuteStrike(bool isTransformStrike, bool downHeld)
    {
        bool staffForm = Form == TrickForm.ClockworkStaff;
        bool chargedAttempt = staffForm && Charge > 0;
        StrikeLeft = staffForm ? StaffSwing : SabreSwing;
        StrikeRest = staffForm ? StaffRest : SabreRest;
        StrikeWasCharged = false;
        StrikeWasTransform = isTransformStrike;
        ComboStep = (ComboStep + 1) % 2;

        double reach = staffForm ? StaffReach : SabreReach;
        bool pogo = staffForm && !Grounded && downHeld;

        // Crisp forward combat step on ground (clamped before nearest foe so we never overshoot!)
        if (Grounded)
        {
            double stepDist = isTransformStrike ? 0.85 : staffForm ? 0.55 : 0.38;
            foreach (var e in Enemies)
            {
                if (!e.Alive) continue;
                double dx = (e.Position.x - Hunter.x) * Facing;
                if (dx > 0 && Math.Abs(e.Position.y - Hunter.y) < 1.5)
                    stepDist = Math.Min(stepDist, Math.Max(0, dx - (HunterHalfW + e.HalfWidth + 0.15)));
            }
            Hunter = new Vector2d(Math.Clamp(Hunter.x + Facing * stepDist, WorldMinX, WorldMaxX), Hunter.y);
        }

        var hitList = new List<Enemy25D>();
        foreach (var e in Enemies)
        {
            if (!e.Alive) continue;
            double dx = e.Position.x - Hunter.x;
            double dy = (e.Position.y + e.Height * 0.5) - (Hunter.y + HunterHeight * 0.5);
            if (pogo)
            {
                if (Math.Abs(dx) <= 1.35 + e.HalfWidth && dy <= 0.4 && dy >= -2.4)
                    hitList.Add(e);
            }
            else
            {
                if (dx * Facing >= -0.45 && dx * Facing <= reach + e.HalfWidth && Math.Abs(dy) <= 1.55)
                    hitList.Add(e);
            }
        }

        // Strike can also bat enemy fire-orbs directly!
        foreach (var orb in Orbs)
        {
            if (orb.Reflected) continue;
            double dx = (orb.Position.x - Hunter.x) * Facing;
            if (dx >= -0.4 && dx <= reach + 0.5 && Math.Abs(orb.Position.y - (Hunter.y + 1.0)) <= 1.35)
                ReflectOrb(orb, fromParry: false);
        }

        if (hitList.Count == 0)
        {
            // Never waste Staff Charge on a whiff!
            Tell(Event25DKind.Strike, Hunter + new Vector2d(Facing * 1.2, 1.0), Facing, 0);
            return;
        }

        // Staff-Pogo bounce!
        if (pogo)
            Velocity = new Vector2d(Velocity.x, JumpSpeed * 0.92);

        // Ember Rally reclaim! (Aggressive strikes pull scattered golden embers back into the lantern!)
        AdvanceEmberRally(isTransformStrike || chargedAttempt ? 2 : 1);

        if (chargedAttempt)
        {
            Charge = Math.Max(0, Charge - 1);
            StrikeWasCharged = true;
            Hold = Math.Max(Hold, 4);
            Tell(Event25DKind.ChargedLaunch, Hunter + new Vector2d(Facing * 1.4, 1.0), Facing, hitList.Count, "STAFF LAUNCH!");
            foreach (var e in hitList)
            {
                DamageEnemy(e, isTransformStrike ? 2 : 1, fromFF: false);
                if (!e.Alive) continue;
                LaunchEnemy(e, Facing, LaunchSpeed, chain: 1);
            }
        }
        else
        {
            int dmg = isTransformStrike ? 2 : 1;
            Hold = Math.Max(Hold, isTransformStrike ? 3 : 2);
            Tell(Event25DKind.Strike, Hunter + new Vector2d(Facing * 1.2, 1.0), Facing, hitList.Count, isTransformStrike ? "TRANSFORM SLASH!" : "");
            foreach (var e in hitList)
            {
                DamageEnemy(e, dmg, fromFF: false);
                if (!e.Alive) continue;
                double push = (staffForm ? 7.5 : 4.2) * (e.Kind == Enemy25DKind.HallGuard ? 0.55 : 1.0);
                e.Velocity = new Vector2d(Facing * push, e.Flying ? 1.5 : 0);
                if (e.Kind != Enemy25DKind.HallGuard && e.State is Enemy25DState.Patrol or Enemy25DState.Windup or Enemy25DState.Recover)
                {
                    e.State = Enemy25DState.Staggered;
                    e.StateTime = 0;
                }
            }
        }
    }

    private void AdvanceEmberRally(int credit)
    {
        if (RallyLeft <= 0 || Lives >= MaxLives) return;
        RallyHits += credit;
        if (RallyHits >= 2)
        {
            Lives = Math.Min(MaxLives, Lives + 1);
            RallyLeft = 0;
            RallyHits = 0;
            RallyHeals++;
            Tell(Event25DKind.EmberRallyHealed, Hunter + new Vector2d(0, 1.2), Facing, Lives, "EMBER RALLY! +1 FLAME");
        }
    }

    private void TriggerParrySuccess(Vector2d at, string label)
    {
        ParriesLanded++;
        Charge = Math.Min(MaxCharge, Charge + 1);
        DashRest = 0;
        ParryRest = 0;
        Hold = Math.Max(Hold, 4);
        AdvanceEmberRally(2); // Lantern-Flash Parry instantly reclaims Ember Rally!
        Tell(Event25DKind.ParrySuccess, at, Facing, Charge, label);
    }

    private void ReflectOrb(Orb25D orb, bool fromParry)
    {
        orb.Reflected = true;
        orb.Velocity = new Vector2d(Facing * 19.0, 0);
        orb.Age = 0;
        if (fromParry)
            TriggerParrySuccess(orb.Position, "FLASH PARRY! +CHARGE");
        else
            Hold = Math.Max(Hold, 3);
        Tell(Event25DKind.OrbReflect, orb.Position, Facing, fromParry ? 2 : 1);
    }

    private void LaunchEnemy(Enemy25D e, int dir, double speed, int chain)
    {
        e.State = Enemy25DState.Launched;
        e.StateTime = 0;
        e.Velocity = new Vector2d(dir * speed, e.Flying ? 0 : 2.2);
        e.LaunchLeft = LaunchTime;
        e.DominoChain = chain;
        e.HitEnemies.Clear();
        e.Flash = 1.0;
    }

    private void StepOrbs()
    {
        for (int i = Orbs.Count - 1; i >= 0; i--)
        {
            var o = Orbs[i];
            o.Age += Dt;
            if (o.Age > 4.0) { Orbs.RemoveAt(i); continue; }
            o.Position += o.Velocity * Dt;

            if (!o.Reflected && Parrying && Math.Abs(o.Position.x - Hunter.x) <= ParryRange && Math.Abs(o.Position.y - (Hunter.y + 1.0)) <= 1.5)
            {
                ReflectOrb(o, fromParry: true);
                continue;
            }

            if (o.Position.x < WorldMinX || o.Position.x > WorldMaxX)
            {
                Orbs.RemoveAt(i);
                continue;
            }

            // Friendly fire: enemy orbs & reflected orbs hit enemies!
            bool hit = false;
            foreach (var e in Enemies)
            {
                if (!e.Alive) continue;
                if (!o.Reflected && e.Id == o.OwnerId && o.Age < 0.35) continue;
                if (Math.Abs(o.Position.x - e.Position.x) <= e.HalfWidth + 0.38 && Math.Abs(o.Position.y - (e.Position.y + e.Height * 0.5)) <= e.Height * 0.55 + 0.35)
                {
                    int dmg = o.Reflected ? 3 : 2;
                    DamageEnemy(e, dmg, fromFF: true);
                    if (e.Alive) { e.State = Enemy25DState.Staggered; e.StateTime = 0; }
                    Hold = Math.Max(Hold, 4);
                    Tell(Event25DKind.FriendlyFire, o.Position, Math.Sign(o.Velocity.x), dmg, o.Reflected ? "REFLECT BLAST!" : "FRIENDLY FIRE!");
                    hit = true;
                    break;
                }
            }
            if (hit) { Orbs.RemoveAt(i); continue; }

            if (!o.Reflected && !Dashing && Math.Abs(o.Position.x - Hunter.x) <= HunterHalfW + 0.35 && Math.Abs(o.Position.y - (Hunter.y + 0.95)) <= 0.95)
            {
                HurtHunter("Censer fire-orb");
                Orbs.RemoveAt(i);
            }
        }
    }

    private void StepEnemies()
    {
        foreach (var e in Enemies)
        {
            if (!e.Alive) continue;
            e.StateTime += Dt;
            e.Cooldown = Math.Max(0, e.Cooldown - Dt);
            e.Flash = Math.Max(0, e.Flash - Dt * 3.5);

            if (e.State == Enemy25DState.Launched)
            {
                StepLaunched(e);
                continue;
            }

            if (e.State == Enemy25DState.Staggered)
            {
                MoveEnemyGround(e, e.Velocity.x * Dt);
                e.Velocity = new Vector2d(e.Velocity.x * Math.Exp(-7.5 * Dt), 0);
                if (e.StateTime >= (e.Kind == Enemy25DKind.HallGuard ? 1.5 : 0.95))
                {
                    e.State = Enemy25DState.Patrol;
                    e.StateTime = 0;
                    e.Cooldown = 0.55;
                }
                continue;
            }

            if (e.State == Enemy25DState.Recover)
            {
                MoveEnemyGround(e, e.Velocity.x * Dt);
                e.Velocity *= Math.Exp(-8.0 * Dt);
                if (e.StateTime >= 0.45)
                {
                    e.State = Enemy25DState.Patrol;
                    e.StateTime = 0;
                }
                continue;
            }

            double dx = Hunter.x - e.Position.x;
            double absDx = Math.Abs(dx);
            double dy = Hunter.y - e.Position.y;
            if (absDx > 15.0) continue; // Only wake enemies within active screen neighborhood!

            switch (e.State)
            {
                case Enemy25DState.Idle:
                case Enemy25DState.Patrol:
                    e.Facing = dx >= 0 ? 1 : -1;
                    if (e.Flying)
                    {
                        double wantY = Hunter.y + 1.8 + 0.45 * Math.Sin(Time * 3.2 + e.Id);
                        var dir = new Vector2d(dx, wantY - e.Position.y);
                        if (dir.Length > 0.2) e.Position += dir.Normalized * 4.2 * Dt;
                        if (e.Cooldown <= 0 && absDx < 5.8)
                        {
                            StartWindup(e, 0.72);
                        }
                    }
                    else
                    {
                        double spd = e.Kind switch { Enemy25DKind.WellDrowned => 2.4, Enemy25DKind.ShadowLurker => 4.4, Enemy25DKind.CenserServer => 2.8, _ => 3.1 };
                        double wantRange = e.Kind == Enemy25DKind.CenserServer ? 6.5 : e.Kind == Enemy25DKind.ShadowLurker ? 4.5 : 2.1;
                        if (absDx > wantRange) MoveEnemyGround(e, e.Facing * spd * Dt);
                        else if (e.Kind == Enemy25DKind.CenserServer && absDx < 3.6) MoveEnemyGround(e, -e.Facing * spd * 0.8 * Dt);

                        double trig = e.Kind == Enemy25DKind.CenserServer ? 9.5 : e.Kind == Enemy25DKind.ShadowLurker ? 5.6 : 2.8;
                        if (e.Cooldown <= 0 && absDx <= trig && Math.Abs(dy) <= 2.4)
                        {
                            double w = e.Kind switch { Enemy25DKind.WellDrowned => 0.88, Enemy25DKind.HallGuard => 0.90, Enemy25DKind.CenserServer => 0.85, _ => 0.72 };
                            StartWindup(e, w);
                        }
                    }
                    break;

                case Enemy25DState.Windup:
                    if (e.StateTime < e.WindupDuration * 0.45) e.Facing = dx >= 0 ? 1 : -1;
                    if (e.StateTime >= e.WindupDuration)
                    {
                        e.State = Enemy25DState.Attack;
                        e.StateTime = 0;
                        e.HasHitHunter = false;
                        e.HitEnemies.Clear();
                        Tell(Event25DKind.EnemyAttack, e.Position + new Vector2d(0, 1.0), e.Facing, (int)e.Kind);
                        if (e.Kind == Enemy25DKind.CenserServer)
                        {
                            Orbs.Add(new Orb25D
                            {
                                OwnerId = e.Id,
                                Position = e.Position + new Vector2d(e.Facing * 0.7, 1.35),
                                Velocity = new Vector2d(e.Facing * 8.6, 0)
                            });
                            e.State = Enemy25DState.Recover;
                            e.Cooldown = 1.65;
                        }
                    }
                    break;

                case Enemy25DState.Attack:
                    StepEnemyAttack(e);
                    break;
            }
        }
    }

    private void StartWindup(Enemy25D e, double duration)
    {
        e.State = Enemy25DState.Windup;
        e.StateTime = 0;
        e.WindupDuration = duration;
        Tell(Event25DKind.EnemyWindup, e.Position + new Vector2d(0, 1.0), e.Facing, (int)e.Kind);
    }

    private void StepEnemyAttack(Enemy25D e)
    {
        bool lungeKind = e.Kind is Enemy25DKind.ShadowLurker or Enemy25DKind.LanternMoth;
        if (lungeKind)
        {
            double spd = e.Kind == Enemy25DKind.LanternMoth ? 12.0 : 12.5;
            if (e.Flying)
            {
                var toH = new Vector2d(e.Facing * spd, Math.Clamp((Hunter.y + 0.9 - e.Position.y) * 3.5, -5.0, 5.0));
                e.Position = new Vector2d(Math.Clamp(e.Position.x + toH.x * Dt, WorldMinX, WorldMaxX), Math.Max(0.4, e.Position.y + toH.y * Dt));
            }
            else
            {
                MoveEnemyGround(e, e.Facing * spd * Dt);
            }
        }

        double reach = e.Kind == Enemy25DKind.HallGuard ? 2.75 : e.Kind == Enemy25DKind.WellDrowned ? 2.25 : 1.05;
        double dxH = (Hunter.x - e.Position.x) * e.Facing;
        bool inHit = (lungeKind ? Math.Abs(Hunter.x - e.Position.x) <= HunterHalfW + e.HalfWidth + 0.25 : dxH >= -0.3 && dxH <= reach)
                     && Math.Abs((Hunter.y + 0.9) - (e.Position.y + e.Height * 0.5)) <= 1.35;

        if (!e.HasHitHunter && inHit && Parrying)
        {
            TriggerParrySuccess(e.Position + new Vector2d(0, 1.1), "FLASH PARRY! +CHARGE");
            if (lungeKind) LaunchEnemy(e, Facing, LaunchSpeed, chain: 1);
            else { e.State = Enemy25DState.Staggered; e.StateTime = 0; e.Velocity = new Vector2d(-e.Facing * 4.5, 0); }
            return;
        }
        if (!e.HasHitHunter && inHit && !Dashing)
        {
            e.HasHitHunter = true;
            HurtHunter(e.Kind switch
            {
                Enemy25DKind.WellDrowned => "Well-Drowned bucket smash",
                Enemy25DKind.HallGuard => "Hall Guard halberd cleave",
                Enemy25DKind.ShadowLurker => "Shadow Lurker pounce",
                _ => "Lantern Moth swoop"
            });
        }

        // LIVE FRIENDLY FIRE: Hall Guard cleaves and Lurker pounces also hit OTHER enemies!
        if (e.Kind is Enemy25DKind.HallGuard or Enemy25DKind.ShadowLurker)
        {
            foreach (var other in Enemies)
            {
                if (!other.Alive || other.Id == e.Id || e.HitEnemies.Contains(other.Id)) continue;
                double dxO = (other.Position.x - e.Position.x) * e.Facing;
                if (dxO >= -0.2 && dxO <= reach + other.HalfWidth && Math.Abs(other.Position.y - e.Position.y) <= 1.4)
                {
                    e.HitEnemies.Add(other.Id);
                    DamageEnemy(other, 2, fromFF: true);
                    Tell(Event25DKind.FriendlyFire, other.Position + new Vector2d(0, 1.0), e.Facing, 2, "FRIENDLY FIRE!");
                    if (other.Alive) LaunchEnemy(other, e.Facing, 13.5, chain: 1);
                }
            }
        }

        double dur = lungeKind ? 0.36 : 0.22;
        if (e.StateTime >= dur)
        {
            e.State = Enemy25DState.Recover;
            e.StateTime = 0;
            e.Cooldown = 1.1 + 0.4 * Random();
        }
    }

    private void StepLaunched(Enemy25D e)
    {
        e.LaunchLeft -= Dt;
        e.Tumble += Dt * 16.0;
        double nextX = e.Position.x + e.Velocity.x * Dt;
        double nextY = e.Flying ? e.Position.y : Math.Max(GroundHeightAt(nextX), e.Position.y + e.Velocity.y * Dt);
        if (!e.Flying) e.Velocity = new Vector2d(e.Velocity.x, e.Velocity.y - Gravity * 0.45 * Dt);

        // Domino crash into another enemy!
        foreach (var other in Enemies)
        {
            if (!other.Alive || other.Id == e.Id || e.HitEnemies.Contains(other.Id)) continue;
            if (Math.Abs(nextX - other.Position.x) <= e.HalfWidth + other.HalfWidth + 0.25 && Math.Abs(nextY - other.Position.y) <= 1.6)
            {
                e.HitEnemies.Add(other.Id);
                int chain = e.DominoChain;
                Hold = Math.Max(Hold, 5);
                DamageEnemy(other, 3, fromFF: true);
                DamageEnemy(e, 2, fromFF: true);
                if (chain >= 2) Charge = Math.Min(MaxCharge, Charge + 1);
                Tell(Event25DKind.DominoCrash, (e.Position + other.Position) * 0.5 + new Vector2d(0, 1.0), Math.Sign(e.Velocity.x), 3,
                    chain >= 2 ? $"DOMINO x{chain}! +CHARGE" : "FRIENDLY FIRE!");
                if (other.Alive)
                {
                    LaunchEnemy(other, Math.Sign(e.Velocity.x) == 0 ? 1 : Math.Sign(e.Velocity.x), 15.0, chain + 1);
                    other.HitEnemies.Add(e.Id);
                }
                if (e.Alive)
                {
                    e.State = Enemy25DState.Staggered;
                    e.StateTime = 0;
                    e.Velocity = new Vector2d(-e.Velocity.x * 0.15, 0);
                }
                return;
            }
        }

        // Wall slam at world/zone piers
        if (nextX <= WorldMinX + 0.2 || nextX >= WorldMaxX - 0.2)
        {
            e.Position = new Vector2d(Math.Clamp(nextX, WorldMinX + 0.2, WorldMaxX - 0.2), nextY);
            DamageEnemy(e, 2, fromFF: true);
            Hold = Math.Max(Hold, 3);
            Tell(Event25DKind.WallSlam, e.Position + new Vector2d(0, 1.0), -Math.Sign(e.Velocity.x), 2, "WALL SLAM!");
            if (e.Alive) { e.State = Enemy25DState.Staggered; e.StateTime = 0; e.Velocity = Vector2d.Zero; }
            return;
        }

        e.Position = new Vector2d(nextX, nextY);
        e.Velocity = new Vector2d(e.Velocity.x * Math.Exp(-1.8 * Dt), e.Velocity.y);
        if (e.LaunchLeft <= 0 || Math.Abs(e.Velocity.x) < 4.0)
        {
            e.State = Enemy25DState.Staggered;
            e.StateTime = 0;
        }
    }

    private double GroundHeightAt(double x) => x >= 62.2 ? 0.8 : 0.0;

    private void MoveEnemyGround(Enemy25D e, double dx)
    {
        double nx = Math.Clamp(e.Position.x + dx, WorldMinX + 0.3, WorldMaxX - 0.3);
        e.Position = new Vector2d(nx, GroundHeightAt(nx));
    }

    private void DamageEnemy(Enemy25D e, int dmg, bool fromFF)
    {
        if (!e.Alive) return;
        e.Hp = Math.Max(0, e.Hp - dmg);
        e.Flash = 1.0;
        if (fromFF) FriendlyFireHits++;
        Tell(Event25DKind.EnemyHit, e.Position + new Vector2d(0, 1.0), e.Facing, dmg);
        if (e.Hp <= 0)
        {
            e.State = Enemy25DState.Dead;
            TotalKills++;
            Tell(Event25DKind.EnemyKilled, e.Position + new Vector2d(0, 1.0), e.Facing, (int)e.Kind);
        }
    }

    private void HurtHunter(string cause)
    {
        if (HurtInvuln > 0) return;
        HurtInvuln = HurtInvulnTime;
        HurtFlash = 1.0;
        LastHurtCause = cause;
        Hold = Math.Max(Hold, 4);
        if (!Mercy)
        {
            Lives = Math.Max(0, Lives - 1);
            RallyLeft = RallyDuration;
            RallyHits = 0;
        }
        Tell(Event25DKind.HunterHurt, Hunter + new Vector2d(0, 1.0), -Facing, Lives, $"Hit by {cause}!");
    }
}
