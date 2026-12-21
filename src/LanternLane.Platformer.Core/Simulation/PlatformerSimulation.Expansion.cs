using g3;
using LanternLane.Platformer.Core.Geometry;

namespace LanternLane.Platformer.Core.Simulation;

/// <summary>
/// Full-edition expansion for LanternLane.Platformer:
/// - Both co-op heroes (Lighter girl + Tinkerer boy) with solo swap &amp; Buddy AI
/// - All 6 shared ghost bosses with unique arenas, mechanics &amp; shared traps
/// - Cape glide, Mirror Shield parry, Bezier grapple rope, Salt Shield Wall, Music Box &amp; Tossable Trap
/// - Salt/Light Seal co-op finisher (Arrangement2d + GraphCells2d)
/// - Living shadow-mist / ink contours (MarchingQuads) and boss shield hulls (ConvexHull2)
/// - Optional Clue Lantern collectibles, co-op ghost-lantern revive, and SFX event queue
/// </summary>
public sealed partial class PlatformerSimulation
{
    public BossSpec CurrentBossSpec { get; private set; } = BossCatalog.Get("dustwick");
    public HeroState Tinkerer { get; private set; } = new() { Role = HeroRole.Tinkerer };
    public bool CoopEnabled { get; private set; }
    public bool BuddyFollow { get; private set; } = true;
    public int ActiveSoloRole { get; private set; } // 0 = Lighter, 1 = Tinkerer
    public int ClueLanternsCollected { get; private set; }
    public int SealCount { get; private set; }
    public int ParryCount { get; private set; }
    public int TrapCatchCount { get; private set; }
    public double SealCooldown { get; private set; }

    public List<GrappleHook> GrappleHooks { get; } = new();
    public List<ClueLantern> ClueLanterns { get; } = new();
    public List<SteamValve> SteamValves { get; } = new();
    public List<MovingBookPlatform> MovingBooks { get; } = new();
    public List<BossDecoy> BossDecoys { get; } = new();
    public SaltShieldWall SaltWall { get; } = new();
    public ArmedTrapState ArmedTrap { get; } = new();
    public MusicDecoyState MusicDecoy { get; } = new();
    public SealEffect ActiveSeal { get; } = new();
    public List<Vector2d> ShieldHull { get; private set; } = new();
    public List<(Vector2d A, Vector2d B)> MetaballContours { get; private set; } = new();
    public Queue<string> SfxQueue { get; } = new();
    public double ComboTimer { get; private set; }
    public int ComboCount { get; private set; }

    public void SetBuddyFollow(bool enabled) => BuddyFollow = enabled;
    public void SetActiveSoloRole(int roleIndex) => ActiveSoloRole = roleIndex == 1 ? 1 : 0;

    public void LoadBoss(string bossId, bool enableCoop = true)
    {
        CurrentBossSpec = BossCatalog.Get(bossId);
        CoopEnabled = enableCoop;
        double s = WorldScale;
        Reset();

        Boss.Id = CurrentBossSpec.Id;
        Boss.MaxHp = CurrentBossSpec.BaseHp;
        Boss.Hp = CurrentBossSpec.BaseHp;
        Boss.ShieldActive = CurrentBossSpec.UsesShieldHull || CurrentBossSpec.HasBells || CurrentBossSpec.HasValves;
        Boss.Invisible = false;
        Boss.RevealTimer = 0.0;
        Boss.StaggerTimer = 0.0;
        Boss.LuredToMusic = false;

        ClueLanternsCollected = 0;
        SealCount = 0;
        ParryCount = 0;
        TrapCatchCount = 0;
        SealCooldown = 0.0;
        ComboCount = 0;
        ComboTimer = 0.0;
        SfxQueue.Clear();

        GrappleHooks.Clear();
        ClueLanterns.Clear();
        SteamValves.Clear();
        MovingBooks.Clear();
        BossDecoys.Clear();
        ShieldHull.Clear();
        MetaballContours.Clear();
        SaltWall.Active = false;
        ArmedTrap.Armed = false;
        ArmedTrap.Kind = CurrentBossSpec.TrapKind;
        ArmedTrap.TriggeredTimer = 0.0;
        MusicDecoy.Active = false;
        ActiveSeal.Timer = 0.0;
        ActiveSeal.Verts = Array.Empty<Vector2d>();

        // Configure Tinkerer cleanly behind Lighter
        Tinkerer = new HeroState
        {
            Role = HeroRole.Tinkerer,
            X = 3.9 * s,
            Y = 1.4 * s + 0.625 * s,
            HalfW = 0.375 * s,
            HalfH = 0.625 * s,
            Facing = 1,
            OnGround = true,
            Hearts = 3,
            MaxHearts = 3
        };

        // Remove barrier/window if this boss wing doesn't use them
        if (!CurrentBossSpec.HasCarveBarrier)
            Barrier.Barrier.Clear();
        if (!CurrentBossSpec.HasGlassPane)
            WindowShattered = true;

        // Ceiling chandelier grapple hooks (all wings)
        GrappleHooks.Add(new GrappleHook { Id = 1, X = 10.5 * s, Y = 10.8 * s, IsBell = false });
        GrappleHooks.Add(new GrappleHook { Id = 2, X = 18.8 * s, Y = 10.6 * s, IsBell = false });

        // Boss-specific props
        if (CurrentBossSpec.HasBells)
        {
            GrappleHooks.Clear();
            GrappleHooks.Add(new GrappleHook { Id = 10, X = 10.2 * s, Y = 9.4 * s, IsBell = true, Frozen = true });
            GrappleHooks.Add(new GrappleHook { Id = 11, X = 18.6 * s, Y = 9.4 * s, IsBell = true, Frozen = true });
        }

        if (CurrentBossSpec.HasMovingBooks)
        {
            MovingBooks.Add(new MovingBookPlatform { Id = 20, ColorName = "Ruby", BaseX = 8.2 * s, BaseY = 6.2 * s, AmpY = 1.6 * s, Speed = 1.15, Phase = 0.0 });
            MovingBooks.Add(new MovingBookPlatform { Id = 21, ColorName = "Moss", BaseX = 16.5 * s, BaseY = 8.2 * s, AmpX = 2.0 * s, Speed = 0.95, Phase = 1.4 });
            MovingBooks.Add(new MovingBookPlatform { Id = 22, ColorName = "Amber", BaseX = 22.0 * s, BaseY = 6.0 * s, AmpY = 1.6 * s, Speed = 1.25, Phase = 2.8 });
        }

        if (CurrentBossSpec.HasValves)
        {
            SteamValves.Add(new SteamValve { Id = 30, X = 2.6 * s, Y = 5.2 * s });
            SteamValves.Add(new SteamValve { Id = 31, X = 24.4 * s, Y = 5.2 * s });
        }

        if (CurrentBossSpec.HasStealthDecoys)
        {
            BossDecoys.Add(new BossDecoy { X = 14.0 * s, Y = 5.5 * s, Radius = 0.9 * s, Active = false });
            BossDecoys.Add(new BossDecoy { X = 22.0 * s, Y = 7.5 * s, Radius = 0.9 * s, Active = false });
        }

        // 2 optional bonus Clue Lanterns high up in every wing
        ClueLanterns.Add(new ClueLantern { Id = 1, X = 2.8 * s, Y = 6.2 * s });
        ClueLanterns.Add(new ClueLantern { Id = 2, X = 23.8 * s, Y = 6.8 * s });

        LastEvent = $"{CurrentBossSpec.NameEn} — {CurrentBossSpec.ArenaEn}!";
    }

    public void EmitSfx(string name)
    {
        if (SfxQueue.Count < 16)
            SfxQueue.Enqueue(name);
    }

    /// <summary>
    /// Full 2-hero cooperative simulation step (supports Lighter + Tinkerer, solo Buddy AI, and all 6 bosses).
    /// </summary>
    public void StepCoop(PlatformerInput lighterInput, PlatformerInput tinkererInput)
    {
        if (!CoopEnabled)
        {
            Step(lighterInput);
            return;
        }

        double s = WorldScale;
        Tick++;
        Time += FixedDt;
        if (ScreenShake > 0.0) ScreenShake = Math.Max(0.0, ScreenShake - FixedDt * 4.5);
        if (SealCooldown > 0.0) SealCooldown = Math.Max(0.0, SealCooldown - FixedDt);
        if (ComboTimer > 0.0)
        {
            ComboTimer = Math.Max(0.0, ComboTimer - FixedDt);
            if (ComboTimer <= 0.0) ComboCount = 0;
        }
        if (ActiveSeal.Timer > 0.0) ActiveSeal.Timer = Math.Max(0.0, ActiveSeal.Timer - FixedDt);
        if (SaltWall.Active)
        {
            SaltWall.Timer -= FixedDt;
            if (SaltWall.Timer <= 0.0) SaltWall.Active = false;
        }
        if (MusicDecoy.Active)
        {
            MusicDecoy.Timer -= FixedDt;
            if (MusicDecoy.Timer <= 0.0) MusicDecoy.Active = false;
        }
        if (ArmedTrap.TriggeredTimer > 0.0)
            ArmedTrap.TriggeredTimer = Math.Max(0.0, ArmedTrap.TriggeredTimer - FixedDt);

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

        // Update moving floating book platforms (Inkwell)
        for (int i = 0; i < MovingBooks.Count; i++)
        {
            var mb = MovingBooks[i];
            mb.CurrentX = mb.BaseX + Math.Sin(Time * mb.Speed + mb.Phase) * mb.AmpX;
            mb.CurrentY = mb.BaseY + Math.Sin(Time * mb.Speed * 1.15 + mb.Phase) * mb.AmpY;
        }

        // Optional Buddy AI when playing solo (follows active hero & fires occasional assist shots)
        if (BuddyFollow)
        {
            if (ActiveSoloRole == 0 && IsNeutralInput(tinkererInput))
                tinkererInput = ComputeBuddyInput(Tinkerer, Hero);
            else if (ActiveSoloRole == 1 && IsNeutralInput(lighterInput))
                lighterInput = ComputeBuddyInput(Hero, Tinkerer);
        }

        // Step Lighter (with Cape Glide & Mirror Shield Parry)
        StepHeroExtended(Hero, lighterInput, isLighter: true);
        // Step Tinkerer (with Grapple Rope, Salt Slingshot/Wall, Trap & Music Box)
        StepHeroExtended(Tinkerer, tinkererInput, isLighter: false);

        // Co-op revive when one hero is hovering as a ghost-lantern
        if (Hero.NeedsRevive && !Tinkerer.NeedsRevive && Dist(Hero, Tinkerer) < 1.35 * s)
        {
            Hero.NeedsRevive = false;
            Hero.Hearts = 2;
            Hero.InvulnTimer = 1.6;
            EmitSfx("revive");
            LastEvent = "Tinkerer revived Lighter!";
        }
        else if (Tinkerer.NeedsRevive && !Hero.NeedsRevive && Dist(Hero, Tinkerer) < 1.35 * s)
        {
            Tinkerer.NeedsRevive = false;
            Tinkerer.Hearts = 2;
            Tinkerer.InvulnTimer = 1.6;
            EmitSfx("revive");
            LastEvent = "Lighter revived Tinkerer!";
        }

        // Optional Salt/Light Seal team finisher (Arrangement2d + GraphCells2d!)
        if ((lighterInput.SealPressed || tinkererInput.SealPressed) && SealCooldown <= 0.0 && !Hero.NeedsRevive && !Tinkerer.NeedsRevive)
        {
            TryTriggerSaltLightSeal();
        }

        // Clue lantern pickups
        for (int i = 0; i < ClueLanterns.Count; i++)
        {
            var cl = ClueLanterns[i];
            if (cl.Collected) continue;
            if ((!Hero.NeedsRevive && CirclesOverlap(Hero.X, Hero.Y, 0.9 * s, cl.X, cl.Y, 0.65 * s)) ||
                (!Tinkerer.NeedsRevive && CirclesOverlap(Tinkerer.X, Tinkerer.Y, 0.9 * s, cl.X, cl.Y, 0.65 * s)))
            {
                cl.Collected = true;
                ClueLanternsCollected++;
                if (Boss.ShieldActive && ClueLanternsCollected >= 2)
                {
                    Boss.ShieldActive = false;
                    Boss.StaggerTimer = 2.5;
                }
                EmitSfx("clue");
                LastEvent = $"Clue Lantern {ClueLanternsCollected}/2! Boss weakened!";
            }
        }

        // Steam valves (Emberwisp)
        for (int i = 0; i < SteamValves.Count; i++)
        {
            var v = SteamValves[i];
            if (v.Activated)
            {
                v.ResetTimer -= FixedDt;
                if (v.ResetTimer <= 0.0) v.Activated = false;
            }
        }
        if (CurrentBossSpec.HasValves && SteamValves.Count >= 2 && SteamValves.All(v => v.Activated) && Boss.ShieldActive)
        {
            Boss.ShieldActive = false;
            Boss.StaggerTimer = 3.2;
            ScreenShake = Math.Max(ScreenShake, 0.55);
            EmitSfx("shatter");
            LastEvent = "Steam valves vented! Emberwisp flame shield down!";
        }

        // Grapple hook cooldowns
        for (int i = 0; i < GrappleHooks.Count; i++)
        {
            if (GrappleHooks[i].Cooldown > 0.0)
                GrappleHooks[i].Cooldown = Math.Max(0.0, GrappleHooks[i].Cooldown - FixedDt);
            GrappleHooks[i].SwingPhase += FixedDt * (GrappleHooks[i].IsBell ? 2.2 : 1.3);
        }

        StepBossCoop();
        StepProjectilesCoop();
        StepShards();
        UpdateBossGeometryEffects();
        RebuildBroadphase();
        VerifyBroadphaseRuntime();
    }

    private void StepHeroExtended(HeroState h, PlatformerInput input, bool isLighter)
    {
        double s = WorldScale;
        if (h.InvulnTimer > 0.0) h.InvulnTimer = Math.Max(0.0, h.InvulnTimer - FixedDt);
        if (h.DashCooldown > 0.0) h.DashCooldown = Math.Max(0.0, h.DashCooldown - FixedDt);
        if (h.PulseCooldown > 0.0) h.PulseCooldown = Math.Max(0.0, h.PulseCooldown - FixedDt);
        if (pulseHitBarrierCooldown > 0.0) pulseHitBarrierCooldown = Math.Max(0.0, pulseHitBarrierCooldown - FixedDt);

        if (h.NeedsRevive)
        {
            // Hover gently as a friendly glowing ghost-lantern waiting for partner touch
            h.Y += Math.Sin(Time * 3.0) * 0.4 * s * FixedDt;
            return;
        }

        double move = Math.Clamp(input.MoveX, -1.0, 1.0);
        if (move > 0.1) h.Facing = 1;
        else if (move < -0.1) h.Facing = -1;

        if (h.OnGround) h.CoyoteTimer = 0.11;
        else h.CoyoteTimer = Math.Max(0.0, h.CoyoteTimer - FixedDt);

        if (input.JumpPressed) h.JumpBufferTimer = 0.11;
        else h.JumpBufferTimer = Math.Max(0.0, h.JumpBufferTimer - FixedDt);

        // Lighter: Mirror Shield Parry
        h.Parrying = isLighter && input.ParryHeld;

        // Tinkerer: Grapple Rope to nearest hook / bell
        if (!isLighter && input.GrapplePressed && !h.Grappling)
        {
            GrappleHook? best = null;
            double bestDist = 9.5 * s;
            for (int i = 0; i < GrappleHooks.Count; i++)
            {
                var gh = GrappleHooks[i];
                double d = Math.Sqrt((gh.X - h.X) * (gh.X - h.X) + (gh.Y - h.Y) * (gh.Y - h.Y));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = gh;
                }
            }
            if (best != null)
            {
                h.Grappling = true;
                h.GrappleTargetX = best.X;
                h.GrappleTargetY = best.Y;
                h.GrappleTimer = 0.42;
                EmitSfx("grapple");
                if (best.IsBell && !best.Frozen && best.Cooldown <= 0.0)
                {
                    best.Cooldown = 2.8;
                    Boss.ShieldActive = false;
                    Boss.StaggerTimer = 3.2;
                    DamageBossCoop(2, "bell");
                    LastEvent = "Brass bell rang! Frostbell stunned!";
                }
                else if (best.IsBell && best.Frozen)
                {
                    LastEvent = "Bell is frozen! Melt it with Lighter's beam!";
                }
            }
        }

        // Tinkerer: Toss Trap (uses matching trap for the arena!)
        if (!isLighter && input.TrapPressed)
        {
            ArmedTrap.Armed = true;
            ArmedTrap.Kind = CurrentBossSpec.TrapKind;
            ArmedTrap.X = Math.Clamp(h.X + h.Facing * 1.1 * s, 1.8 * s, 26.2 * s);
            ArmedTrap.Y = 1.4 * s + 0.35 * s;
            ArmedTrap.Radius = 1.5 * s;
            EmitSfx("trap");
            LastEvent = $"{CurrentBossSpec.TrapEn} armed!";
        }

        // Tinkerer: Music Box decoy (lures bosses onto armed trap!)
        if (!isLighter && input.MusicPressed)
        {
            MusicDecoy.Active = true;
            MusicDecoy.X = h.X + h.Facing * 0.8 * s;
            MusicDecoy.Y = h.Y - 0.1 * s;
            MusicDecoy.Timer = 6.5;
            EmitSfx("musicbox");
            LastEvent = "Music Box playing — luring the boss!";
        }

        // Dash (both heroes; Tinkerer also raises a brief Salt Shield Wall!)
        if (input.DashPressed && h.DashCooldown <= 0.0 && h.DashTimer <= 0.0)
        {
            h.DashTimer = 0.16;
            h.DashCooldown = 0.45;
            h.InvulnTimer = Math.Max(h.InvulnTimer, 0.22);
            h.DashDir = move > 0.1 ? 1 : move < -0.1 ? -1 : h.Facing;
            h.Vy = 0.0;
            EmitSfx("dash");
            if (!isLighter)
            {
                SaltWall.Active = true;
                SaltWall.X = h.X + h.DashDir * 1.3 * s;
                SaltWall.Y = h.Y;
                SaltWall.Timer = 3.2;
            }
        }

        // Shoot: Lighter = warm golden/UV lantern pulse; Tinkerer = crisp salt slingshot burst
        if (input.PulsePressed && h.PulseCooldown <= 0.0)
        {
            h.PulseCooldown = isLighter ? 0.26 : 0.32;
            EmitSfx(isLighter ? "pulse" : "salt");
            Projectiles.Add(new Projectile
            {
                Id = nextProjectileId++,
                FromPlayer = true,
                IsSalt = !isLighter,
                X = h.X + h.Facing * (0.55 * s),
                Y = h.Y + 0.08 * s,
                Vx = h.Facing * ((isLighter ? 17.5 : 15.8) * s),
                Vy = isLighter ? 0.0 : 1.0 * s,
                Radius = (isLighter ? 0.26 : 0.24) * s,
                Life = 1.65
            });
            // Lighter beam melts frozen bells or reveals Hushmire
            if (isLighter)
            {
                for (int i = 0; i < GrappleHooks.Count; i++)
                {
                    if (GrappleHooks[i].IsBell && GrappleHooks[i].Frozen &&
                        Math.Abs(GrappleHooks[i].X - h.X) < 7.5 * s && Math.Sign(GrappleHooks[i].X - h.X) == h.Facing)
                    {
                        GrappleHooks[i].Frozen = false;
                        EmitSfx("melt");
                        LastEvent = "Ice melted! Tinkerer can grapple the bell!";
                    }
                }
                if (Boss.Invisible && Math.Sign(Boss.X - h.X) == h.Facing)
                {
                    Boss.Invisible = false;
                    Boss.RevealTimer = 4.2;
                    Boss.StaggerTimer = Math.Max(Boss.StaggerTimer, 1.4);
                    for (int d = 0; d < BossDecoys.Count; d++) BossDecoys[d].Active = false;
                    EmitSfx("reveal");
                    LastEvent = "UV Mirror-Lock! Hushmire revealed!";
                }
            }
        }

        // Grapple motion (Bezier curve drawn by renderer!)
        if (h.Grappling)
        {
            h.GrappleTimer -= FixedDt;
            double dx = h.GrappleTargetX - h.X;
            double dy = (h.GrappleTargetY - 0.8 * s) - h.Y;
            h.Vx = dx * 8.5;
            h.Vy = dy * 8.5;
            if (h.GrappleTimer <= 0.0 || (dx * dx + dy * dy) < (0.9 * s) * (0.9 * s))
                h.Grappling = false;
        }
        else if (h.DashTimer > 0.0)
        {
            h.DashTimer = Math.Max(0.0, h.DashTimer - FixedDt);
            h.Vx = h.DashDir * (18.2 * s);
            h.Vy = 0.0;
        }
        else
        {
            double maxSpeed = (isLighter ? 8.6 : 8.1) * s;
            bool icy = CurrentBossSpec.SlipperyFloor && h.OnGround;
            double accel = h.OnGround ? (icy ? 24.0 : 54.0) * s : 34.0 * s;
            double friction = h.OnGround ? (icy ? 9.0 : 44.0) * s : 12.0 * s;
            h.Vx = Math.Abs(move) > 0.05
                ? MoveToward(h.Vx, move * maxSpeed, accel * FixedDt)
                : MoveToward(h.Vx, 0.0, friction * FixedDt);

            if (h.JumpBufferTimer > 0.0 && h.CoyoteTimer > 0.0)
            {
                h.Vy = (isLighter ? 14.3 : 13.6) * s;
                h.OnGround = false;
                h.CoyoteTimer = 0.0;
                h.JumpBufferTimer = 0.0;
                EmitSfx("jump");
            }

            // Variable jump height
            if (!input.JumpHeld && h.Vy > 5.0 * s)
                h.Vy *= 0.82;

            // Lighter exclusive: Cape Glide!
            h.CapeGliding = isLighter && !h.OnGround && input.JumpHeld && h.Vy < 0.0;
            double gravity = h.CapeGliding ? 9.5 * s : (h.Vy < 0.0 ? 34.0 * s : 28.0 * s);
            double termVy = h.CapeGliding ? -2.9 * s : -19.0 * s;
            h.Vy = Math.Max(termVy, h.Vy - gravity * FixedDt);
        }

        h.X += h.Vx * FixedDt;
        ResolveActorX(h);
        h.Y += h.Vy * FixedDt;
        ResolveActorY(h);

        // Steam valve activation on touch/jump
        for (int i = 0; i < SteamValves.Count; i++)
        {
            var v = SteamValves[i];
            if (!v.Activated && CirclesOverlap(h.X, h.Y, h.HalfW + 0.3 * s, v.X, v.Y, 0.7 * s))
            {
                v.Activated = true;
                v.ResetTimer = 11.0;
                EmitSfx("bell");
                LastEvent = $"Valve {i + 1}/2 turned!";
            }
        }

        h.X = Math.Clamp(h.X, 0.8 * s + h.HalfW, 27.2 * s - h.HalfW);
        if (h.Y < 1.4 * s + h.HalfH)
        {
            h.Y = 1.4 * s + h.HalfH;
            h.Vy = 0.0;
            h.OnGround = true;
        }
    }

    private void ResolveActorX(HeroState h)
    {
        double s = WorldScale;
        Rect2d hb = h.Bounds;
        for (int i = 0; i < Platforms.Count; i++)
        {
            Rect2d pb = Platforms[i].Bounds;
            if (!hb.Intersects(pb)) continue;
            if (h.Vx > 0.0) h.X = pb.MinX - h.HalfW;
            else if (h.Vx < 0.0) h.X = pb.MaxX + h.HalfW;
            h.Vx = 0.0;
            hb = h.Bounds;
        }

        if (!Barrier.IsCleared && Barrier.Overlaps(hb))
        {
            if (h.DashTimer > 0.0 && pulseHitBarrierCooldown <= 0.0)
            {
                CarveBarrierAt(new Vector2d(h.X + h.DashDir * (0.45 * s), h.Y), 1.45 * s);
                pulseHitBarrierCooldown = 0.14;
                EmitSfx("carve");
            }
            else if (Barrier.Overlaps(hb))
            {
                if (h.Vx > 0.0) h.X = Math.Min(h.X, Barrier.InitialBounds.MinX - h.HalfW);
                else if (h.Vx < 0.0) h.X = Math.Max(h.X, Barrier.InitialBounds.MaxX + h.HalfW);
                h.Vx = 0.0;
            }
        }
    }

    private void ResolveActorY(HeroState h)
    {
        bool grounded = false;
        Rect2d hb = h.Bounds;
        for (int i = 0; i < Platforms.Count; i++)
        {
            Rect2d pb = Platforms[i].Bounds;
            if (!hb.Intersects(pb)) continue;
            if (h.Vy <= 0.0) { h.Y = pb.MaxY + h.HalfH; h.Vy = 0.0; grounded = true; }
            else { h.Y = pb.MinY - h.HalfH; h.Vy = 0.0; }
            hb = h.Bounds;
        }
        // Moving book platforms (Inkwell)
        for (int i = 0; i < MovingBooks.Count; i++)
        {
            Rect2d mb = MovingBooks[i].Bounds;
            if (!hb.Intersects(mb)) continue;
            if (h.Vy <= 0.0) { h.Y = mb.MaxY + h.HalfH; h.Vy = 0.0; grounded = true; }
        }
        h.OnGround = grounded;
    }

    private void TryTriggerSaltLightSeal()
    {
        double s = WorldScale;
        // Build a triangle around the boss using both heroes + apex overhead!
        double midX = (Hero.X + Tinkerer.X) * 0.5;
        double apexY = Math.Max(Math.Max(Hero.Y, Tinkerer.Y) + 5.2 * s, Boss.Y + 2.8 * s);
        var a = new Vector2d(Hero.X, Hero.Y);
        var b = new Vector2d(Tinkerer.X, Tinkerer.Y);
        var c = new Vector2d(midX, Math.Min(13.2 * s, apexY));
        var segs = new (Vector2d, Vector2d)[] { (a, b), (b, c), (c, a) };

        List<Polygon2d> cells = SaltSealDetector.FindClosedSeals(
            segs, new AxisAlignedBox2d(0, 0, WorldWidth, WorldHeight), minArea: 1.0 * s * s, snapTol: 1e-4 * s);

        if (cells.Count > 0)
        {
            var sealPoly = cells[0];
            SealCooldown = 5.5;
            SealCount++;
            ActiveSeal.Verts = Enumerable.Range(0, sealPoly.VertexCount).Select(i => sealPoly[i]).ToArray();
            ActiveSeal.Timer = 1.0;

            bool bossInside = sealPoly.Contains(new Vector2d(Boss.X, Boss.Y));
            if (bossInside)
            {
                Boss.ShieldActive = false;
                Boss.Invisible = false;
                Boss.StaggerTimer = 2.6;
                DamageBossCoop(3, "seal");
                LastEvent = "SALT-LIGHT SEAL! Massive 3× banish hit!";
            }
            else
            {
                EmitSfx("seal");
                LastEvent = "Seal closed — trap the boss inside!";
            }
        }
    }

    private void StepBossCoop()
    {
        double s = WorldScale;
        if (Boss.HitFlashTimer > 0.0) Boss.HitFlashTimer = Math.Max(0.0, Boss.HitFlashTimer - FixedDt);
        if (Boss.RevealTimer > 0.0) Boss.RevealTimer = Math.Max(0.0, Boss.RevealTimer - FixedDt);
        Boss.StateTimer += FixedDt;
        Boss.AttackCooldown -= FixedDt;

        if (Tick % 4 == 0)
        {
            BossTrail.Add(new Vector2d(Boss.X, Boss.Y));
            if (BossTrail.Count > 20) BossTrail.RemoveAt(0);
        }

        // Check armed trap catch!
        if (ArmedTrap.Armed && CirclesOverlap(Boss.X, Boss.Y, Boss.Radius, ArmedTrap.X, ArmedTrap.Y, ArmedTrap.Radius))
        {
            ArmedTrap.Armed = false;
            ArmedTrap.TriggeredTimer = 1.1;
            TrapCatchCount++;
            Boss.ShieldActive = false;
            Boss.Invisible = false;
            Boss.StaggerTimer = 2.4;
            DamageBossCoop(3, "trap");
            LastEvent = $"{CurrentBossSpec.TrapEn} caught {CurrentBossSpec.NameEn}! (-3 HP)";
            if (Status != PlatformerStatus.Playing) return;
        }

        if (Boss.StaggerTimer > 0.0)
        {
            Boss.StaggerTimer = Math.Max(0.0, Boss.StaggerTimer - FixedDt);
            Boss.Vy = (2.6 * s - Boss.Y) * 2.5;
            Boss.Y += Boss.Vy * FixedDt;
            return;
        }

        // Music Box lure pulls boss straight toward decoy (and across armed traps!)
        if (MusicDecoy.Active)
        {
            Boss.LuredToMusic = true;
            double dx = MusicDecoy.X - Boss.X;
            double dy = MusicDecoy.Y - Boss.Y;
            double d = Math.Max(0.001 * s, Math.Sqrt(dx * dx + dy * dy));
            Boss.X += (dx / d) * 4.2 * s * FixedDt;
            Boss.Y += (dy / d) * 4.2 * s * FixedDt;
        }
        else
        {
            Boss.LuredToMusic = false;
            StepBossPattern();
        }

        // Boss contact vs both heroes
        HeroState[] actors = { Hero, Tinkerer };
        for (int i = 0; i < actors.Length; i++)
        {
            var h = actors[i];
            if (!h.NeedsRevive && h.InvulnTimer <= 0.0 && CirclesOverlap(h.X, h.Y, h.HalfW, Boss.X, Boss.Y, Boss.Radius * 0.85))
                DamageHeroCoop(h, Boss.X < h.X ? 1 : -1);
        }
    }

    private void StepBossPattern()
    {
        double s = WorldScale;
        double speedMult = Boss.Phase == BossPhase.Phase2_ShatterCharge ? 1.4 : 1.0;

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
                EmitSfx("dash");
                LastEvent = $"{CurrentBossSpec.NameEn} charges!";
            }
            return;
        }

        if (Boss.Charging)
        {
            Boss.X += Boss.Vx * FixedDt;
            // Salt Shield Wall blocks boss charges and staggers!
            if (SaltWall.Active && Boss.Bounds.Intersects(SaltWall.Bounds))
            {
                SaltWall.Active = false;
                Boss.Charging = false;
                Boss.Vx = 0.0;
                Boss.StaggerTimer = 2.6;
                Boss.ShieldActive = false;
                ScreenShake = Math.Max(ScreenShake, 0.55);
                EmitSfx("parry");
                LastEvent = "Salt Shield stopped the charge! Stunned!";
                return;
            }
            if (Boss.X <= 2.4 * s || Boss.X >= 25.4 * s)
            {
                Boss.X = Math.Clamp(Boss.X, 2.4 * s, 25.4 * s);
                Boss.Charging = false;
                Boss.Vx = 0.0;
                Boss.AttackCooldown = 1.3;
                FireBossAttack();
            }
            return;
        }

        double targetX = 19.0 * s + Math.Sin(Boss.StateTimer * 0.95 * speedMult) * (5.2 * s);
        double targetY = 5.8 * s + Math.Sin(Boss.StateTimer * 1.85 * speedMult) * (2.6 * s);
        Boss.X += (targetX - Boss.X) * 4.2 * FixedDt;
        Boss.Y += (targetY - Boss.Y) * 4.2 * FixedDt;

        if (Boss.AttackCooldown <= 0.0)
        {
            bossAttackCounter++;
            if (CurrentBossSpec.HasStealthDecoys && Boss.RevealTimer <= 0.0 && bossAttackCounter % 2 == 0)
            {
                Boss.Invisible = true;
                for (int d = 0; d < BossDecoys.Count; d++)
                {
                    BossDecoys[d].Active = true;
                    BossDecoys[d].X = (7.5 + d * 12.0 + Math.Sin(Time + d) * 2.5) * s;
                    BossDecoys[d].Y = (4.8 + (d % 2) * 3.0) * s;
                }
                Boss.AttackCooldown = 2.4;
                LastEvent = "Hushmire vanished — sweep Lighter's beam!";
            }
            else if (Boss.Phase == BossPhase.Phase2_ShatterCharge && bossAttackCounter % 2 == 1)
            {
                Boss.ChargeTelegraph = true;
                bossChargeWait = 0.55;
                Boss.ChargeDir = Hero.X < Boss.X ? -1 : 1;
                Boss.ChargeTargetY = Math.Clamp(Hero.Y, 2.6 * s, 7.6 * s);
            }
            else
            {
                FireBossAttack();
                Boss.AttackCooldown = Boss.Phase == BossPhase.Phase2_ShatterCharge ? 1.45 : 2.0;
            }
        }
    }

    private void FireBossAttack()
    {
        double s = WorldScale;
        var target = ActiveSoloRole == 1 && !Tinkerer.NeedsRevive ? Tinkerer : Hero;
        int count = Boss.Phase == BossPhase.Phase2_ShatterCharge ? 4 : 3;

        if (CurrentBossSpec.Id == "frostbell")
        {
            // Falling icicles + cyan chime burst
            for (int i = 0; i < count; i++)
            {
                Projectiles.Add(new Projectile
                {
                    Id = nextProjectileId++, FromPlayer = false, IsIcicle = true,
                    X = (4.0 + i * 5.8 + (bossAttackCounter % 2) * 2.0) * s,
                    Y = 12.8 * s, Vx = 0.0, Vy = -8.2 * s, Radius = 0.28 * s, Life = 2.4
                });
            }
        }
        else if (CurrentBossSpec.Id == "clatterkin")
        {
            // Tossed poltergeist debris arcs toward player
            double dir = target.X >= Boss.X ? 1.0 : -1.0;
            for (int i = 0; i < 2; i++)
            {
                Projectiles.Add(new Projectile
                {
                    Id = nextProjectileId++, FromPlayer = false, IsDebris = true,
                    X = Boss.X, Y = Boss.Y + 0.3 * s,
                    Vx = dir * (6.8 + i * 2.8) * s, Vy = (4.8 + i * 1.4) * s,
                    Radius = 0.34 * s, Life = 3.2
                });
            }
        }
        else if (CurrentBossSpec.Id == "emberwisp")
        {
            // Rising ember rain + radial fire orbs
            for (int i = 0; i < count + 1; i++)
            {
                double ang = (2.0 * Math.PI * i) / (count + 1) + Boss.StateTimer * 0.4;
                Projectiles.Add(new Projectile
                {
                    Id = nextProjectileId++, FromPlayer = false, IsEmber = true,
                    X = Boss.X, Y = Boss.Y,
                    Vx = Math.Cos(ang) * 6.5 * s, Vy = Math.Sin(ang) * 6.5 * s,
                    Radius = 0.28 * s, Life = 3.6
                });
            }
        }
        else
        {
            double baseAng = Math.Atan2(target.Y - Boss.Y, target.X - Boss.X);
            double spread = 0.33;
            double half = (count - 1) * 0.5;
            for (int i = 0; i < count; i++)
            {
                double ang = baseAng + (i - half) * spread;
                Projectiles.Add(new Projectile
                {
                    Id = nextProjectileId++, FromPlayer = false,
                    X = Boss.X, Y = Boss.Y,
                    Vx = Math.Cos(ang) * 6.8 * s, Vy = Math.Sin(ang) * 6.8 * s,
                    Radius = 0.28 * s, Life = 4.0
                });
            }
        }
    }

    private void StepProjectilesCoop()
    {
        double s = WorldScale;
        for (int i = Projectiles.Count - 1; i >= 0; i--)
        {
            Projectile p = Projectiles[i];
            p.Life -= FixedDt;
            if (p.IsDebris) p.Vy -= 14.0 * s * FixedDt;
            p.X += p.Vx * FixedDt;
            p.Y += p.Vy * FixedDt;

            if (p.Life <= 0.0 || p.X < 0.8 * s || p.X > 27.2 * s || p.Y < 1.4 * s || p.Y > 13.8 * s)
            {
                Projectiles.RemoveAt(i);
                continue;
            }

            if (p.FromPlayer || p.Reflected)
            {
                if (!Barrier.IsCleared && Barrier.Overlaps(p.Bounds))
                {
                    CarveBarrierAt(new Vector2d(p.X, p.Y), 1.35 * s);
                    EmitSfx("carve");
                    Projectiles.RemoveAt(i);
                    continue;
                }
                if (!WindowShattered && p.Bounds.Intersects(StainedGlassPane))
                {
                    ShatterWindowAt(new Vector2d(p.X, p.Y));
                    EmitSfx("shatter");
                    Projectiles.RemoveAt(i);
                    continue;
                }
                if (CirclesOverlap(p.X, p.Y, p.Radius, Boss.X, Boss.Y, Boss.Radius))
                {
                    int dmg = p.Reflected ? 2 : 1;
                    DamageBossCoop(dmg, p.Reflected ? "parry" : "hit");
                    if (Status != PlatformerStatus.Playing) return;
                    if (i < Projectiles.Count && ReferenceEquals(Projectiles[i], p))
                        Projectiles.RemoveAt(i);
                    continue;
                }
            }
            else
            {
                // Salt Wall destroys enemy orbs
                if (SaltWall.Active && p.Bounds.Intersects(SaltWall.Bounds))
                {
                    Projectiles.RemoveAt(i);
                    EmitSfx("salt");
                    continue;
                }
                // Lighter Mirror Shield PARRY reflects orbs straight back!
                if (!Hero.NeedsRevive && Hero.Parrying && CirclesOverlap(p.X, p.Y, p.Radius, Hero.X, Hero.Y, Hero.HalfW + 0.7 * s))
                {
                    double dx = Boss.X - p.X, dy = Boss.Y - p.Y;
                    double d = Math.Max(0.01 * s, Math.Sqrt(dx * dx + dy * dy));
                    p.Reflected = true;
                    p.FromPlayer = true;
                    p.Vx = (dx / d) * 19.0 * s;
                    p.Vy = (dy / d) * 19.0 * s;
                    p.Life = 2.0;
                    ParryCount++;
                    HitstopTimer = 0.035;
                    ScreenShake = Math.Max(ScreenShake, 0.30);
                    EmitSfx("parry");
                    LastEvent = "MIRROR PARRY! Reflected straight back!";
                    continue;
                }
                // Hit either hero
                if (!Hero.NeedsRevive && Hero.InvulnTimer <= 0.0 && CirclesOverlap(p.X, p.Y, p.Radius, Hero.X, Hero.Y, Hero.HalfW))
                {
                    DamageHeroCoop(Hero, p.Vx >= 0 ? 1 : -1);
                    if (i < Projectiles.Count && ReferenceEquals(Projectiles[i], p)) Projectiles.RemoveAt(i);
                    continue;
                }
                if (!Tinkerer.NeedsRevive && Tinkerer.InvulnTimer <= 0.0 && CirclesOverlap(p.X, p.Y, p.Radius, Tinkerer.X, Tinkerer.Y, Tinkerer.HalfW))
                {
                    DamageHeroCoop(Tinkerer, p.Vx >= 0 ? 1 : -1);
                    if (i < Projectiles.Count && ReferenceEquals(Projectiles[i], p)) Projectiles.RemoveAt(i);
                }
            }
        }
    }

    private void DamageBossCoop(int amount, string source)
    {
        if (Status != PlatformerStatus.Playing) return;
        // Shield halves normal shots (parry/seal/trap/bell break shields!)
        if (Boss.ShieldActive && source == "hit")
        {
            Boss.HitFlashTimer = 0.10;
            EmitSfx("shield");
            LastEvent = CurrentBossSpec.HasBells
                ? "Shield up! Melt & ring the brass bells!"
                : CurrentBossSpec.HasValves
                    ? "Flame shield up! Turn both valves!"
                    : "Shield up! Parry, trap or Salt-Light Seal!";
            return;
        }

        Boss.Hp = Math.Max(0, Boss.Hp - amount);
        Boss.HitFlashTimer = 0.16;
        ComboCount++;
        ComboTimer = 3.2;
        HitstopTimer = 0.03;
        ScreenShake = Math.Max(ScreenShake, amount >= 2 ? 0.55 : 0.25);
        EmitSfx(source is "seal" or "trap" or "bell" ? "big_hit" : "hit");

        if (Boss.Hp == 0)
        {
            Boss.Phase = BossPhase.Defeated;
            Status = PlatformerStatus.Victory;
            Projectiles.Clear();
            EmitSfx("victory");
            LastEvent = $"{CurrentBossSpec.NameEn} defeated!";
            return;
        }

        if (Boss.Phase == BossPhase.Phase1_Rings && Boss.Hp <= Boss.MaxHp / 2)
        {
            Boss.Phase = BossPhase.Phase2_ShatterCharge;
            Boss.AttackCooldown = 0.75;
            Boss.ChargeTelegraph = true;
            bossChargeWait = 0.65;
            Boss.ChargeDir = -1;
            Boss.ChargeTargetY = 4.2 * WorldScale;
            if (!WindowShattered && CurrentBossSpec.HasGlassPane)
            {
                ShatterWindowAt(new Vector2d(StainedGlassPane.CenterX, StainedGlassPane.CenterY));
                EmitSfx("shatter");
            }
            LastEvent = $"Phase 2! {CurrentBossSpec.NameEn} unleashes fury!";
        }
    }

    private void DamageHeroCoop(HeroState h, int knockDir)
    {
        double s = WorldScale;
        h.Hearts--;
        h.InvulnTimer = 1.25;
        h.Vx = knockDir * (6.8 * s);
        h.Vy = 7.2 * s;
        ScreenShake = Math.Max(ScreenShake, 0.40);
        EmitSfx("hurt");

        if (h.Hearts <= 0)
        {
            HeroState other = ReferenceEquals(h, Hero) ? Tinkerer : Hero;
            if (!other.NeedsRevive)
            {
                h.NeedsRevive = true;
                h.Hearts = 0;
                LastEvent = h.Role == HeroRole.Lighter
                    ? "Lighter down! Touch her lantern to revive!"
                    : "Tinkerer down! Touch his lantern to revive!";
            }
            else
            {
                // Both down -> zero-game-over courtyard checkpoint reset!
                Hero.NeedsRevive = false; Hero.Hearts = Hero.MaxHearts; Hero.CheckpointResets++;
                Hero.X = 5.6 * s; Hero.Y = 1.4 * s + Hero.HalfH; Hero.Vx = 0; Hero.Vy = 0; Hero.InvulnTimer = 1.5;
                Tinkerer.NeedsRevive = false; Tinkerer.Hearts = Tinkerer.MaxHearts; Tinkerer.CheckpointResets++;
                Tinkerer.X = 3.9 * s; Tinkerer.Y = 1.4 * s + Tinkerer.HalfH; Tinkerer.Vx = 0; Tinkerer.Vy = 0; Tinkerer.InvulnTimer = 1.5;
                Projectiles.RemoveAll(pr => !pr.FromPlayer);
                LastEvent = "Back at the courtyard lantern — try again!";
            }
        }
    }

    private void UpdateBossGeometryEffects()
    {
        double s = WorldScale;
        // ConvexHull2 around orbiting shield nodes
        if (Boss.ShieldActive && CurrentBossSpec.UsesShieldHull)
        {
            var pts = new List<Vector2d>(8);
            for (int i = 0; i < 6; i++)
            {
                double ang = Time * 1.6 + (Math.PI * 2.0 * i) / 6.0;
                double rad = Boss.Radius * (1.42 + 0.16 * Math.Sin(Time * 4.0 + i));
                pts.Add(new Vector2d(Boss.X + Math.Cos(ang) * rad, Boss.Y + Math.Sin(ang) * rad));
            }
            ShieldHull = CurveHelpers.ComputeConvexHull(pts).ToList();
        }
        else if (ShieldHull.Count > 0)
        {
            ShieldHull.Clear();
        }

        // MarchingQuads living contour around Hushmire mist / Inkwell ink / Emberwisp core (updated every 3 ticks for smooth speed)
        if (CurrentBossSpec.UsesMetaballs && Tick % 3 == 0)
        {
            var balls = new List<MetaballSpec>(3)
            {
                new(Boss.X, Boss.Y, Boss.Radius * 0.92),
                new(Boss.X + Math.Cos(Time * 2.4) * 1.05 * s, Boss.Y + Math.Sin(Time * 1.9) * 0.75 * s, Boss.Radius * 0.58),
                new(Boss.X + Math.Sin(Time * 2.1) * 0.95 * s, Boss.Y - Math.Cos(Time * 2.6) * 0.7 * s, Boss.Radius * 0.52)
            };
            MetaballContours = MetaballContour.ExtractContourSegments(balls, subdivisions: 16, isoValue: 1.05f);
        }
        else if (!CurrentBossSpec.UsesMetaballs && MetaballContours.Count > 0)
        {
            MetaballContours.Clear();
        }
    }

    private PlatformerInput ComputeBuddyInput(HeroState buddy, HeroState leader)
    {
        if (buddy.NeedsRevive) return default;
        double s = WorldScale;
        double wantX = leader.X - leader.Facing * 2.2 * s;
        double dx = wantX - buddy.X;
        double moveX = Math.Abs(dx) > 0.7 * s ? Math.Sign(dx) : 0.0;
        bool jump = leader.Y > buddy.Y + 1.8 * s && buddy.OnGround;
        bool fire = (Tick % 90 == 45) && Math.Sign(Boss.X - buddy.X) == buddy.Facing && !Boss.Invisible;
        return new PlatformerInput(moveX, jump, jump, false, fire);
    }

    private static bool IsNeutralInput(PlatformerInput inp) =>
        Math.Abs(inp.MoveX) < 0.05 && !inp.JumpHeld && !inp.JumpPressed && !inp.DashPressed &&
        !inp.PulsePressed && !inp.ParryHeld && !inp.GrapplePressed && !inp.TrapPressed &&
        !inp.MusicPressed && !inp.SealPressed;

    private static double Dist(HeroState a, HeroState b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
