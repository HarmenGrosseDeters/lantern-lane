using g3;
using LanternLane.Platformer.Core.Geometry;
using LanternLane.Platformer.Core.Simulation;

namespace LanternLane.Platformer.Core.Simulation;

/// <summary>
/// Headless fixed-timestep (60 Hz) simulation for the Lantern Lane 2D Platformer vertical slice:
/// - Lighter solo hero (run, jump w/ coyote time, jump buffer, variable height, dash, lantern pulse)
/// - 2-phase Dustwick boss (Phase 1 rings, Phase 2 shatter-slam + flour-trail charge)
/// - 1 Clipper2 carvable ectoplasm barrier + 1 CDT shatterable stained-glass window
/// - Live runtime self-checks (carve area conservation, watertight shatter, broadphase vs brute force)
/// - Exact power-of-two (2^k) scale invariance and canonical FNV-1a 64-bit state hashing
/// </summary>
public sealed partial class PlatformerSimulation
{
    public const double FixedDt = 1.0 / 60.0;
    public const double BaseWidth = 28.0;
    public const double BaseHeight = 14.0;

    public int Seed { get; }
    public double WorldScale { get; }
    public double WorldWidth { get; }
    public double WorldHeight { get; }
    public int Tick { get; private set; }
    public double Time { get; private set; }
    public PlatformerStatus Status { get; private set; } = PlatformerStatus.Playing;

    public HeroState Hero { get; private set; } = new();
    public BossState Boss { get; private set; } = new();
    public List<PlatformDef> Platforms { get; } = new();
    public EctoplasmCarver Barrier { get; private set; } = null!;
    public Rect2d StainedGlassPane { get; private set; }
    public bool WindowShattered { get; private set; }
    public List<GlassShard> Shards { get; } = new();
    public List<Projectile> Projectiles { get; } = new();
    public List<Vector2d> BossTrail { get; } = new();
    public BroadphaseGrid2d Broadphase { get; }
    public string LastEvent { get; private set; } = "";
    public double HitstopTimer { get; private set; }
    public double ScreenShake { get; private set; }

    // Runtime geometry self-check counters
    private double lastCarveAreaDelta;
    private bool carveAreaConserved = true;
    private double shatterAreaDelta;
    private bool shatterWatertight = true;
    private int broadphaseChecks;
    private bool broadphaseMatches = true;
    private string? firstViolation;

    private int nextProjectileId = 1;
    private double pulseHitBarrierCooldown;
    private int bossAttackCounter;
    private double bossChargeWait;

    public PlatformerSimulation(int seed = 14, double worldScale = 1.0)
    {
        if (!(worldScale > 0.0) || !double.IsFinite(worldScale))
            throw new ArgumentOutOfRangeException(nameof(worldScale));

        Seed = seed;
        WorldScale = worldScale;
        WorldWidth = BaseWidth * worldScale;
        WorldHeight = BaseHeight * worldScale;
        Broadphase = new BroadphaseGrid2d(2.0 * worldScale);
        Reset();
    }

    public void Reset()
    {
        double s = WorldScale;
        ArenaOffsetX = 0.0;
        LevelWidth = BaseWidth * s;
        Tick = 0;
        Time = 0.0;
        Status = PlatformerStatus.Playing;
        HitstopTimer = 0.0;
        ScreenShake = 0.0;
        nextProjectileId = 1;
        pulseHitBarrierCooldown = 0.0;
        bossAttackCounter = 0;
        bossChargeWait = 0.0;
        WindowShattered = false;
        Shards.Clear();
        Projectiles.Clear();
        BossTrail.Clear();

        lastCarveAreaDelta = 0.0;
        carveAreaConserved = true;
        shatterAreaDelta = 0.0;
        shatterWatertight = true;
        broadphaseChecks = 0;
        broadphaseMatches = true;
        firstViolation = null;

        Platforms.Clear();
        Platforms.Add(new PlatformDef(1, "ground", new Rect2d(0.0 * s, 0.0 * s, 28.0 * s, 1.4 * s)));
        Platforms.Add(new PlatformDef(2, "wall", new Rect2d(0.0 * s, 0.0 * s, 0.8 * s, 14.0 * s)));
        Platforms.Add(new PlatformDef(3, "wall", new Rect2d(27.2 * s, 0.0 * s, 28.0 * s, 14.0 * s)));
        Platforms.Add(new PlatformDef(4, "ledge", new Rect2d(1.2 * s, 3.8 * s, 4.6 * s, 4.4 * s)));
        Platforms.Add(new PlatformDef(5, "ledge", new Rect2d(10.6 * s, 5.6 * s, 16.6 * s, 6.2 * s)));
        Platforms.Add(new PlatformDef(6, "ledge", new Rect2d(19.2 * s, 3.8 * s, 25.4 * s, 4.4 * s)));

        Barrier = new EctoplasmCarver(new Rect2d(7.7 * s, 1.4 * s, 9.2 * s, 6.8 * s), s);
        StainedGlassPane = new Rect2d(11.6 * s, 7.6 * s, 16.0 * s, 12.2 * s);

        Hero = new HeroState
        {
            X = 5.6 * s,
            Y = 1.4 * s + 0.625 * s,
            Vx = 0.0,
            Vy = 0.0,
            HalfW = 0.375 * s,
            HalfH = 0.625 * s,
            Facing = 1,
            OnGround = true,
            Hearts = 3,
            MaxHearts = 3,
            CheckpointResets = 0
        };

        Boss = new BossState
        {
            X = 20.6 * s,
            Y = 6.2 * s,
            AnchorX = 20.6 * s,
            AnchorY = 6.2 * s,
            Radius = 1.0 * s,
            Hp = 12,
            MaxHp = 12,
            Phase = BossPhase.Phase1_Rings,
            AttackCooldown = 1.6,
            StateTimer = 0.0
        };

        LastEvent = "Blast the ectoplasm barrier & catch Dustwick!";
        RebuildBroadphase();
    }

    public RuntimeCheckStatus GetCheckStatus() => new(
        Barrier.CarveCount,
        lastCarveAreaDelta,
        carveAreaConserved,
        WindowShattered,
        Shards.Count,
        shatterAreaDelta,
        shatterWatertight,
        broadphaseChecks,
        broadphaseMatches,
        firstViolation);

    public void Step(PlatformerInput input)
    {
        Tick++;
        Time += FixedDt;
        if (ScreenShake > 0.0)
            ScreenShake = Math.Max(0.0, ScreenShake - FixedDt * 4.5);

        if (HitstopTimer > 0.0)
        {
            HitstopTimer = Math.Max(0.0, HitstopTimer - FixedDt);
            return;
        }

        if (Status == PlatformerStatus.Victory)
        {
            StepShards();
            return;
        }

        StepHero(input);
        StepBoss();
        StepProjectiles();
        StepShards();
        RebuildBroadphase();
        VerifyBroadphaseRuntime();
    }

    /// <summary>
    /// Explicitly triggers a blast carve on the ectoplasm barrier (used by dashes, pulses &amp; tests).
    /// </summary>
    public CarveResult CarveBarrierAt(Vector2d center, double radius)
    {
        CarveResult res = Barrier.CarveBlast(center, radius);
        lastCarveAreaDelta = Math.Max(lastCarveAreaDelta, res.Check.MetricError);
        if (!res.Check.Ok)
        {
            carveAreaConserved = false;
            RecordViolation(res.Check.Message);
        }
        ScreenShake = Math.Max(ScreenShake, 0.35);
        LastEvent = Barrier.IsCleared ? "Ectoplasm barrier blasted open!" : "Carved ectoplasm barrier!";
        return res;
    }

    /// <summary>
    /// Explicitly shatters the stained-glass window using ConstrainedDelaunayMesh2.
    /// </summary>
    public ShatterResult? ShatterWindowAt(Vector2d impactWorld)
    {
        if (WindowShattered)
            return null;

        ShatterResult res = GlassShatterer.ShatterPane(StainedGlassPane, impactWorld, WorldScale, Seed + Tick);
        WindowShattered = true;
        Shards.AddRange(res.Shards);
        shatterAreaDelta = res.Check.MetricError;
        if (!res.Check.Ok)
        {
            shatterWatertight = false;
            RecordViolation(res.Check.Message);
        }
        ScreenShake = Math.Max(ScreenShake, 0.85);
        HitstopTimer = 0.04;
        LastEvent = "Stained-glass window shattered!";
        return res;
    }

    private void StepHero(PlatformerInput input)
    {
        double s = WorldScale;
        double move = Math.Clamp(input.MoveX, -1.0, 1.0);
        if (move > 0.1) Hero.Facing = 1;
        else if (move < -0.1) Hero.Facing = -1;

        if (Hero.OnGround) Hero.CoyoteTimer = 0.11;
        else Hero.CoyoteTimer = Math.Max(0.0, Hero.CoyoteTimer - FixedDt);

        if (input.JumpPressed) Hero.JumpBufferTimer = 0.11;
        else Hero.JumpBufferTimer = Math.Max(0.0, Hero.JumpBufferTimer - FixedDt);

        if (Hero.DashCooldown > 0.0) Hero.DashCooldown = Math.Max(0.0, Hero.DashCooldown - FixedDt);
        if (Hero.PulseCooldown > 0.0) Hero.PulseCooldown = Math.Max(0.0, Hero.PulseCooldown - FixedDt);
        if (Hero.InvulnTimer > 0.0) Hero.InvulnTimer = Math.Max(0.0, Hero.InvulnTimer - FixedDt);
        if (pulseHitBarrierCooldown > 0.0) pulseHitBarrierCooldown = Math.Max(0.0, pulseHitBarrierCooldown - FixedDt);

        // Dash trigger
        if (input.DashPressed && Hero.DashCooldown <= 0.0 && Hero.DashTimer <= 0.0)
        {
            Hero.DashTimer = 0.16;
            Hero.DashCooldown = 0.45;
            Hero.InvulnTimer = Math.Max(Hero.InvulnTimer, 0.22);
            Hero.DashDir = move > 0.1 ? 1 : move < -0.1 ? -1 : Hero.Facing;
            Hero.Vy = 0.0;
        }

        // Lantern Pulse (fires golden bolt that damages Dustwick, carves ectoplasm, shatters glass)
        if (input.PulsePressed && Hero.PulseCooldown <= 0.0)
        {
            Hero.PulseCooldown = 0.28;
            Projectiles.Add(new Projectile
            {
                Id = nextProjectileId++,
                FromPlayer = true,
                X = Hero.X + Hero.Facing * (0.55 * s),
                Y = Hero.Y + 0.08 * s,
                Vx = Hero.Facing * (16.5 * s),
                Vy = 0.0,
                Radius = 0.25 * s,
                Life = 1.6
            });
        }

        if (Hero.DashTimer > 0.0)
        {
            Hero.DashTimer = Math.Max(0.0, Hero.DashTimer - FixedDt);
            Hero.Vx = Hero.DashDir * (18.0 * s);
            Hero.Vy = 0.0;
        }
        else
        {
            double maxSpeed = 8.4 * s;
            double accel = Hero.OnGround ? 54.0 * s : 34.0 * s;
            double friction = Hero.OnGround ? 44.0 * s : 12.0 * s;
            if (Math.Abs(move) > 0.05)
            {
                double target = move * maxSpeed;
                Hero.Vx = MoveToward(Hero.Vx, target, accel * FixedDt);
            }
            else
            {
                Hero.Vx = MoveToward(Hero.Vx, 0.0, friction * FixedDt);
            }

            // Coyote time + Jump buffer
            if (Hero.JumpBufferTimer > 0.0 && Hero.CoyoteTimer > 0.0)
            {
                Hero.Vy = 13.8 * s;
                Hero.OnGround = false;
                Hero.CoyoteTimer = 0.0;
                Hero.JumpBufferTimer = 0.0;
            }

            // Variable jump height (gentle cut when releasing jump early while rising)
            if (!input.JumpHeld && Hero.Vy > 5.0 * s)
            {
                Hero.Vy *= 0.82;
            }

            double gravity = Hero.Vy < 0.0 ? 34.0 * s : 28.0 * s;
            Hero.Vy = Math.Max(-19.0 * s, Hero.Vy - gravity * FixedDt);
        }

        // Move X and resolve solid platforms + ectoplasm barrier
        Hero.X += Hero.Vx * FixedDt;
        ResolveHeroX();

        // Move Y and resolve solid platforms
        Hero.Y += Hero.Vy * FixedDt;
        ResolveHeroY();

        // Safety clamp inside courtyard bounds
        Hero.X = Math.Clamp(Hero.X, 0.8 * s + Hero.HalfW, 27.2 * s - Hero.HalfW);
        if (Hero.Y < 1.4 * s + Hero.HalfH)
        {
            Hero.Y = 1.4 * s + Hero.HalfH;
            Hero.Vy = 0.0;
            Hero.OnGround = true;
        }
    }

    private void ResolveHeroX()
    {
        double s = WorldScale;
        Rect2d hb = Hero.Bounds;
        List<int> hits = Broadphase.Query(hb);
        for (int i = 0; i < hits.Count; i++)
        {
            int id = hits[i];
            if (id <= 0 || id > Platforms.Count) continue;
            Rect2d pb = Platforms[id - 1].Bounds;
            if (!hb.Intersects(pb)) continue;

            if (Hero.Vx > 0.0)
                Hero.X = pb.MinX - Hero.HalfW;
            else if (Hero.Vx < 0.0)
                Hero.X = pb.MaxX + Hero.HalfW;
            Hero.Vx = 0.0;
            hb = Hero.Bounds;
        }

        // Ectoplasm barrier collision: dashing straight into it carves a blast tunnel!
        if (!Barrier.IsCleared && Barrier.Overlaps(hb))
        {
            if (Hero.DashTimer > 0.0 && pulseHitBarrierCooldown <= 0.0)
            {
                CarveBarrierAt(new Vector2d(Hero.X + Hero.DashDir * (0.45 * s), Hero.Y), 1.45 * s);
                pulseHitBarrierCooldown = 0.14;
            }
            else if (Barrier.Overlaps(hb))
            {
                if (Hero.Vx > 0.0)
                    Hero.X = Math.Min(Hero.X, Barrier.InitialBounds.MinX - Hero.HalfW);
                else if (Hero.Vx < 0.0)
                    Hero.X = Math.Max(Hero.X, Barrier.InitialBounds.MaxX + Hero.HalfW);
                Hero.Vx = 0.0;
            }
        }
    }

    private void ResolveHeroY()
    {
        bool grounded = false;
        Rect2d hb = Hero.Bounds;
        List<int> hits = Broadphase.Query(hb);
        for (int i = 0; i < hits.Count; i++)
        {
            int id = hits[i];
            if (id <= 0 || id > Platforms.Count) continue;
            Rect2d pb = Platforms[id - 1].Bounds;
            if (!hb.Intersects(pb)) continue;

            if (Hero.Vy <= 0.0)
            {
                Hero.Y = pb.MaxY + Hero.HalfH;
                Hero.Vy = 0.0;
                grounded = true;
            }
            else
            {
                Hero.Y = pb.MinY - Hero.HalfH;
                Hero.Vy = 0.0;
            }
            hb = Hero.Bounds;
        }
        Hero.OnGround = grounded;
    }

    private void StepBoss()
    {
        double s = WorldScale;
        if (Boss.HitFlashTimer > 0.0)
            Boss.HitFlashTimer = Math.Max(0.0, Boss.HitFlashTimer - FixedDt);

        Boss.StateTimer += FixedDt;
        Boss.AttackCooldown -= FixedDt;

        // Flour-trail ribbon behind Dustwick
        if (Tick % 4 == 0)
        {
            BossTrail.Add(new Vector2d(Boss.X, Boss.Y));
            if (BossTrail.Count > 18) BossTrail.RemoveAt(0);
        }

        if (Boss.Phase == BossPhase.Phase1_Rings)
        {
            // Smooth figure-8 float across the right courtyard
            double targetX = 19.6 * s + Math.Sin(Boss.StateTimer * 0.95) * (4.4 * s);
            double targetY = 5.6 * s + Math.Sin(Boss.StateTimer * 1.9) * (2.6 * s);
            Boss.Vx = (targetX - Boss.X) * 4.5;
            Boss.Vy = (targetY - Boss.Y) * 4.5;
            Boss.X += Boss.Vx * FixedDt;
            Boss.Y += Boss.Vy * FixedDt;

            if (Boss.AttackCooldown <= 0.0)
            {
                FireBossRing(count: 3, speed: 6.2 * s);
                Boss.AttackCooldown = 2.0;
            }
        }
        else if (Boss.Phase == BossPhase.Phase2_ShatterCharge)
        {
            if (Boss.ChargeTelegraph)
            {
                bossChargeWait -= FixedDt;
                Boss.Vy = (Boss.ChargeTargetY - Boss.Y) * 6.0;
                Boss.Y += Boss.Vy * FixedDt;
                if (bossChargeWait <= 0.0)
                {
                    Boss.ChargeTelegraph = false;
                    Boss.Charging = true;
                    Boss.Vx = Boss.ChargeDir * (14.5 * s);
                    Boss.Vy = 0.0;
                    LastEvent = "Dustwick charges!";
                }
            }
            else if (Boss.Charging)
            {
                Boss.X += Boss.Vx * FixedDt;
                if (Boss.X <= 2.4 * s || Boss.X >= 25.4 * s)
                {
                    Boss.X = Math.Clamp(Boss.X, 2.4 * s, 25.4 * s);
                    Boss.Charging = false;
                    Boss.Vx = 0.0;
                    Boss.AttackCooldown = 1.35;
                    ScreenShake = Math.Max(ScreenShake, 0.35);
                    FireBossRing(count: 4, speed: 7.4 * s);
                }
            }
            else
            {
                double targetX = (Hero.X < 14.0 * s ? 21.5 : 15.5) * s + Math.Sin(Boss.StateTimer * 1.5) * (2.5 * s);
                double targetY = 6.2 * s + Math.Sin(Boss.StateTimer * 2.6) * (2.8 * s);
                Boss.Vx = (targetX - Boss.X) * 4.5;
                Boss.Vy = (targetY - Boss.Y) * 4.5;
                Boss.X += Boss.Vx * FixedDt;
                Boss.Y += Boss.Vy * FixedDt;

                if (Boss.AttackCooldown <= 0.0)
                {
                    bossAttackCounter++;
                    if (bossAttackCounter % 2 == 1)
                    {
                        Boss.ChargeTelegraph = true;
                        bossChargeWait = 0.55;
                        Boss.ChargeDir = Hero.X < Boss.X ? -1 : 1;
                        Boss.ChargeTargetY = Math.Clamp(Hero.Y, 2.6 * s, 7.6 * s);
                    }
                    else
                    {
                        FireBossRing(count: 4, speed: 7.6 * s);
                        Boss.AttackCooldown = 1.5;
                    }
                }
            }
        }

        // Boss contact damage against hero
        if (Hero.InvulnTimer <= 0.0 && CirclesOverlap(Hero.X, Hero.Y, Hero.HalfW, Boss.X, Boss.Y, Boss.Radius * 0.85))
        {
            DamageHero(Boss.X < Hero.X ? 1 : -1);
        }
    }

    private void FireBossRing(int count, double speed)
    {
        double dx = Hero.X - Boss.X;
        double dy = Hero.Y - Boss.Y;
        double baseAng = Math.Atan2(dy, dx);
        double spread = count == 3 ? 0.36 : 0.30;
        double half = (count - 1) * 0.5;
        for (int i = 0; i < count; i++)
        {
            double ang = baseAng + (i - half) * spread;
            Projectiles.Add(new Projectile
            {
                Id = nextProjectileId++,
                FromPlayer = false,
                X = Boss.X,
                Y = Boss.Y,
                Vx = Math.Cos(ang) * speed,
                Vy = Math.Sin(ang) * speed,
                Radius = 0.28 * WorldScale,
                Life = 4.2
            });
        }
    }

    private void StepProjectiles()
    {
        double s = WorldScale;
        for (int i = Projectiles.Count - 1; i >= 0; i--)
        {
            Projectile p = Projectiles[i];
            p.Life -= FixedDt;
            p.X += p.Vx * FixedDt;
            p.Y += p.Vy * FixedDt;

            if (p.Life <= 0.0 || p.X < 0.8 * s || p.X > 27.2 * s || p.Y < 1.4 * s || p.Y > 13.8 * s)
            {
                Projectiles.RemoveAt(i);
                continue;
            }

            if (p.FromPlayer)
            {
                // Player pulse carves the ectoplasm barrier!
                if (!Barrier.IsCleared && Barrier.Overlaps(p.Bounds))
                {
                    CarveBarrierAt(new Vector2d(p.X, p.Y), 1.35 * s);
                    Projectiles.RemoveAt(i);
                    continue;
                }

                // Player pulse shatters the stained-glass window!
                if (!WindowShattered && p.Bounds.Intersects(StainedGlassPane))
                {
                    ShatterWindowAt(new Vector2d(p.X, p.Y));
                    Projectiles.RemoveAt(i);
                    continue;
                }

                // Hit Dustwick!
                if (CirclesOverlap(p.X, p.Y, p.Radius, Boss.X, Boss.Y, Boss.Radius))
                {
                    DamageBoss(1);
                    if (Status != PlatformerStatus.Playing)
                        return;
                    if (i < Projectiles.Count && ReferenceEquals(Projectiles[i], p))
                        Projectiles.RemoveAt(i);
                    continue;
                }
            }
            else
            {
                // Enemy orb hits hero (unless invulnerable/dashing)
                if (Hero.InvulnTimer <= 0.0 && CirclesOverlap(p.X, p.Y, p.Radius, Hero.X, Hero.Y, Hero.HalfW))
                {
                    int before = Projectiles.Count;
                    DamageHero(p.Vx >= 0.0 ? 1 : -1);
                    if (Projectiles.Count != before) return; // back at the checkpoint: the enemy shots are gone, the others fly on in the next step
                    Projectiles.RemoveAt(i);
                }
            }
        }
    }

    private void DamageBoss(int amount)
    {
        if (Status != PlatformerStatus.Playing) return;
        Boss.Hp = Math.Max(0, Boss.Hp - amount);
        Boss.HitFlashTimer = 0.14;
        HitstopTimer = 0.025;
        ScreenShake = Math.Max(ScreenShake, 0.25);

        if (Boss.Hp == 0)
        {
            Boss.Phase = BossPhase.Defeated;
            Status = PlatformerStatus.Victory;
            Projectiles.Clear();
            LastEvent = "Dustwick defeated — lantern victory!";
            return;
        }

        if (Boss.Phase == BossPhase.Phase1_Rings && Boss.Hp <= Boss.MaxHp / 2)
        {
            Boss.Phase = BossPhase.Phase2_ShatterCharge;
            Boss.AttackCooldown = 0.8;
            Boss.ChargeTelegraph = true;
            bossChargeWait = 0.7;
            Boss.ChargeDir = -1;
            Boss.ChargeTargetY = 4.2 * WorldScale;
            // Dramatic Phase 2 glass-shatter slam if window is still intact!
            if (!WindowShattered)
                ShatterWindowAt(new Vector2d(StainedGlassPane.CenterX, StainedGlassPane.CenterY));
            LastEvent = "Phase 2! Dustwick shatters the glass!";
        }
    }

    private void DamageHero(int knockDir)
    {
        double s = WorldScale;
        Hero.Hearts--;
        Hero.InvulnTimer = 1.15;
        Hero.Vx = knockDir * (7.0 * s);
        Hero.Vy = 7.5 * s;
        ScreenShake = Math.Max(ScreenShake, 0.45);

        if (Hero.Hearts <= 0)
        {
            // Zero Game Over: instant courtyard checkpoint reset (keeps carved barrier & shattered glass!).
            Hero.Hearts = Hero.MaxHearts;
            Hero.CheckpointResets++;
            Hero.X = 5.6 * s;
            Hero.Y = 1.4 * s + Hero.HalfH;
            Hero.Vx = 0.0;
            Hero.Vy = 0.0;
            Hero.InvulnTimer = 1.5;
            Projectiles.RemoveAll(pr => !pr.FromPlayer);
            LastEvent = "Back at the courtyard lantern — try again!";
        }
    }

    private void StepShards()
    {
        double s = WorldScale;
        double floorY = 1.4 * s;
        for (int i = 0; i < Shards.Count; i++)
        {
            GlassShard sh = Shards[i];
            if (sh.Sleeping) continue;
            sh.Velocity = new Vector2d(sh.Velocity.x * 0.992, sh.Velocity.y - 22.0 * s * FixedDt);
            sh.Position = new Vector2d(sh.Position.x + sh.Velocity.x * FixedDt, sh.Position.y + sh.Velocity.y * FixedDt);
            sh.Angle += sh.AngularVelocity * FixedDt;

            double maxShardX = LevelWidth - 1.0 * s;
            if (sh.Position.x < 1.0 * s)
            {
                sh.Position = new Vector2d(1.0 * s, sh.Position.y);
                sh.Velocity = new Vector2d(Math.Abs(sh.Velocity.x) * 0.45, sh.Velocity.y);
            }
            else if (sh.Position.x > maxShardX)
            {
                sh.Position = new Vector2d(maxShardX, sh.Position.y);
                sh.Velocity = new Vector2d(-Math.Abs(sh.Velocity.x) * 0.45, sh.Velocity.y);
            }

            if (sh.Position.y < floorY + 0.125 * s)
            {
                sh.Position = new Vector2d(sh.Position.x, floorY + 0.125 * s);
                sh.Velocity = new Vector2d(sh.Velocity.x * 0.65, -sh.Velocity.y * 0.35);
                sh.AngularVelocity *= 0.65;
                if (Math.Abs(sh.Velocity.y) < 0.5 * s && Math.Abs(sh.Velocity.x) < 0.4 * s)
                    sh.Sleeping = true;
            }
        }
    }

    private void RebuildBroadphase()
    {
        Broadphase.Clear();
        for (int i = 0; i < Platforms.Count; i++)
            Broadphase.Insert(Platforms[i].Id, Platforms[i].Bounds);
        // Also insert projectiles with offset IDs (1000+) so broadphase covers dynamic actors too
        for (int i = 0; i < Projectiles.Count; i++)
            Broadphase.Insert(1000 + Projectiles[i].Id, Projectiles[i].Bounds);
    }

    private void VerifyBroadphaseRuntime()
    {
        broadphaseChecks++;
        Rect2d q = Hero.Bounds;
        List<int> bp = Broadphase.Query(q);
        List<int> bf = Broadphase.QueryBruteForce(q);
        InvariantCheckResult chk = PlatformerGeometryChecks.CheckBroadphaseMatchesBruteForce(bp, bf);
        if (!chk.Ok)
        {
            broadphaseMatches = false;
            RecordViolation(chk.Message);
        }
    }

    private void RecordViolation(string msg)
    {
        firstViolation ??= msg;
    }

    private static double MoveToward(double current, double target, double maxDelta)
    {
        if (Math.Abs(target - current) <= maxDelta) return target;
        return current + Math.Sign(target - current) * maxDelta;
    }

    private static bool CirclesOverlap(double ax, double ay, double ar, double bx, double by, double br)
    {
        double dx = ax - bx;
        double dy = ay - by;
        double r = ar + br;
        return dx * dx + dy * dy <= r * r;
    }

    /// <summary>
    /// Computes a canonical cross-platform FNV-1a 64-bit hash over normalized (scale-divided) IEEE-754 doubles.
    /// Running the same ReplayLog on x64, ARM64, or WASM or at any power-of-two scale 2^k yields the exact same hash.
    /// </summary>
    public ulong ComputeCanonicalStateHash()
    {
        double inv = 1.0 / WorldScale;
        ulong h = 14695981039346656037UL;
        void MixInt(long v)
        {
            for (int b = 0; b < 8; b++)
            {
                h ^= (byte)((v >> (b * 8)) & 0xFF);
                h *= 1099511628211UL;
            }
        }
        void MixDouble(double v)
        {
            if (v == 0.0) v = 0.0; // canonicalize -0.0 to +0.0
            MixInt(BitConverter.DoubleToInt64Bits(v));
        }

        MixInt(Tick);
        MixInt((int)Status);
        MixDouble(Hero.X * inv);
        MixDouble(Hero.Y * inv);
        MixDouble(Hero.Vx * inv);
        MixDouble(Hero.Vy * inv);
        MixInt(Hero.Facing);
        MixInt(Hero.OnGround ? 1 : 0);
        MixInt(Hero.Hearts);
        MixInt(Hero.CheckpointResets);
        MixDouble(Boss.X * inv);
        MixDouble(Boss.Y * inv);
        MixInt(Boss.Hp);
        MixInt((int)Boss.Phase);
        MixInt(Barrier.CarveCount);
        MixInt(Barrier.Barrier.Count);
        for (int i = 0; i < Barrier.Barrier.Count; i++)
        {
            var outer = Barrier.Barrier[i].Outer;
            MixInt(outer.VertexCount);
            for (int k = 0; k < outer.VertexCount; k++)
            {
                MixDouble(outer[k].x * inv);
                MixDouble(outer[k].y * inv);
            }
        }
        MixInt(WindowShattered ? 1 : 0);
        MixInt(Shards.Count);
        for (int i = 0; i < Shards.Count; i++)
        {
            MixDouble(Shards[i].Position.x * inv);
            MixDouble(Shards[i].Position.y * inv);
            MixDouble(Shards[i].Angle);
        }
        MixInt(Projectiles.Count);
        for (int i = 0; i < Projectiles.Count; i++)
        {
            MixInt(Projectiles[i].Id);
            MixDouble(Projectiles[i].X * inv);
            MixDouble(Projectiles[i].Y * inv);
        }
        return h;
    }
}
