using g3;
using LanternLane.Platformer.Core.Geometry;

namespace LanternLane.Platformer.Core.Simulation;

/// <summary>
/// Full-edition expansion for LanternLane.Platformer:
/// - Both co-op heroes (Lighter girl + Tinkerer boy) with solo swap &amp; Buddy AI
/// - Scrolling approach levels (48x14) with sloped ramps (DistLine2Segment2), wall-jump chimney,
///   and instant Boss-Rush skip option
/// - All 7 bosses (6 shared ghosts + The Bell-Tower Collector finale)
/// - Cozy (4 hearts) vs Hero (2 hearts) difficulty &amp; live speedrun timer
/// - Cape glide, Mirror Shield parry, Bezier grapple rope &amp; capes, Salt Shield Wall, Music Box &amp; Trap
/// - Salt/Light Seal (Arrangement2d), MarchingQuads contours, ConvexHull2 shield hulls, PolygonFont2d sigils
/// </summary>
public sealed partial class PlatformerSimulation
{
    private static readonly PolygonFont2d SigilFont = VectorSigil.BuildBossSigilFont();

    public BossSpec CurrentBossSpec { get; private set; } = BossCatalog.Get("dustwick");
    public HeroState Tinkerer { get; private set; } = new() { Role = HeroRole.Tinkerer };
    public bool CoopEnabled { get; private set; }
    public bool BuddyFollow { get; private set; } = true;
    public int ActiveSoloRole { get; private set; } // 0 = Lighter, 1 = Tinkerer
    public bool ScrollingMode { get; private set; }
    public double LevelWidth { get; private set; } = BaseWidth;
    public double ArenaOffsetX { get; private set; }
    public string Difficulty { get; private set; } = "cozy";
    public double SpeedrunSeconds { get; private set; }
    public bool BossEngaged { get; private set; } = true;

    public int ClueLanternsCollected { get; private set; }
    public int SealCount { get; private set; }
    public int ParryCount { get; private set; }
    public int TrapCatchCount { get; private set; }
    public double SealCooldown { get; private set; }

    public List<GrappleHook> GrappleHooks { get; } = new();
    public List<ClueLantern> ClueLanterns { get; } = new();
    public List<SteamValve> SteamValves { get; } = new();
    public List<MovingBookPlatform> MovingBooks { get; } = new();
    public List<SlopeRampDef> SlopeRamps { get; } = new();
    public List<BossDecoy> BossDecoys { get; } = new();
    public SaltShieldWall SaltWall { get; } = new();
    public ArmedTrapState ArmedTrap { get; } = new();
    public MusicDecoyState MusicDecoy { get; } = new();
    public SealEffect ActiveSeal { get; } = new();
    public List<Vector2d> ShieldHull { get; private set; } = new();
    public List<(Vector2d A, Vector2d B)> MetaballContours { get; private set; } = new();
    public Vector2d[] BossSigilVerts { get; private set; } = Array.Empty<Vector2d>();
    public Queue<string> SfxQueue { get; } = new();
    public double ComboTimer { get; private set; }
    public int ComboCount { get; private set; }

    public void SetBuddyFollow(bool enabled) => BuddyFollow = enabled;
    public void SetActiveSoloRole(int roleIndex) => ActiveSoloRole = roleIndex == 1 ? 1 : 0;

    public void SetDifficulty(string diff)
    {
        Difficulty = string.Equals(diff, "hero", StringComparison.OrdinalIgnoreCase) ? "hero" : "cozy";
        int maxH = Difficulty == "hero" ? 2 : 4;
        Hero.MaxHearts = maxH;
        Hero.Hearts = Math.Min(Hero.Hearts, maxH);
        Tinkerer.MaxHearts = maxH;
        Tinkerer.Hearts = Math.Min(Tinkerer.Hearts, maxH);
    }

    public void SkipToBossArena()
    {
        if (!ScrollingMode) return;
        double s = WorldScale;
        double ox = ArenaOffsetX;
        Hero.X = ox + 5.6 * s;
        Hero.Y = 1.4 * s + Hero.HalfH;
        Hero.Vx = 0; Hero.Vy = 0;
        Tinkerer.X = ox + 3.9 * s;
        Tinkerer.Y = 1.4 * s + Tinkerer.HalfH;
        Tinkerer.Vx = 0; Tinkerer.Vy = 0;
        BossEngaged = true;
        EmitSfx("bell");
        LastEvent = $"{CurrentBossSpec.NameEn} — {CurrentBossSpec.ArenaEn}!";
    }

    public void LoadBoss(string bossId, bool enableCoop = true) => LoadBoss(bossId, enableCoop, scrollingApproach: false);

    public void LoadBoss(string bossId, bool enableCoop, bool scrollingApproach)
    {
        CurrentBossSpec = BossCatalog.Get(bossId);
        CoopEnabled = enableCoop;
        ScrollingMode = scrollingApproach;
        BossEngaged = !scrollingApproach;
        SpeedrunSeconds = 0.0;

        Reset();

        double s = WorldScale;
        double ox = scrollingApproach ? 20.0 * s : 0.0;
        ArenaOffsetX = ox;
        LevelWidth = scrollingApproach ? 48.0 * s : BaseWidth * s;

        // Rebuild outer floor/walls/ledges for either compact arena (28) or scrolling approach + arena (48)
        Platforms.Clear();
        Platforms.Add(new PlatformDef(1, "ground", new Rect2d(0.0 * s, 0.0 * s, LevelWidth, 1.4 * s)));
        Platforms.Add(new PlatformDef(2, "wall", new Rect2d(0.0 * s, 0.0 * s, 0.8 * s, 14.0 * s)));
        Platforms.Add(new PlatformDef(3, "wall", new Rect2d(LevelWidth - 0.8 * s, 0.0 * s, LevelWidth, 14.0 * s)));

        SlopeRamps.Clear();
        if (scrollingApproach)
        {
            // Approach wing: sloped stone ramp (DistLine2Segment2), elevated stepping ledges & wall-jump chimney!
            SlopeRamps.Add(new SlopeRampDef(100, new Vector2d(4.0 * s, 1.4 * s), new Vector2d(9.5 * s, 3.6 * s)));
            Platforms.Add(new PlatformDef(10, "ledge", new Rect2d(9.5 * s, 3.2 * s, 13.8 * s, 3.65 * s)));
            // Vertical wall-jump chimney tower
            Platforms.Add(new PlatformDef(11, "wall", new Rect2d(15.2 * s, 1.4 * s, 16.0 * s, 7.0 * s)));
            Platforms.Add(new PlatformDef(12, "wall", new Rect2d(18.6 * s, 3.8 * s, 19.4 * s, 9.2 * s)));
            Platforms.Add(new PlatformDef(13, "ledge", new Rect2d(14.8 * s, 7.0 * s, 18.2 * s, 7.5 * s)));
        }

        // Boss arena platforms shifted by ArenaOffsetX
        Platforms.Add(new PlatformDef(4, "ledge", new Rect2d(ox + 1.2 * s, 3.8 * s, ox + 4.6 * s, 4.4 * s)));
        Platforms.Add(new PlatformDef(5, "ledge", new Rect2d(ox + 10.6 * s, 5.6 * s, ox + 16.6 * s, 6.2 * s)));
        Platforms.Add(new PlatformDef(6, "ledge", new Rect2d(ox + 19.2 * s, 3.8 * s, ox + 25.4 * s, 4.4 * s)));
        // One subtle angled courtyard ramp inside every arena so DistLine2Segment2 slopes shine in combat too!
        SlopeRamps.Add(new SlopeRampDef(101, new Vector2d(ox + 16.6 * s, 5.6 * s), new Vector2d(ox + 19.2 * s, 4.4 * s)));

        Barrier = new EctoplasmCarver(new Rect2d(ox + 7.7 * s, 1.4 * s, ox + 9.2 * s, 6.8 * s), s);
        StainedGlassPane = new Rect2d(ox + 11.6 * s, 7.6 * s, ox + 16.0 * s, 12.2 * s);

        int maxH = Difficulty == "hero" ? 2 : 4;
        Hero = new HeroState
        {
            Role = HeroRole.Lighter,
            X = scrollingApproach ? 2.6 * s : ox + 5.6 * s,
            Y = 1.4 * s + 0.625 * s,
            HalfW = 0.375 * s,
            HalfH = 0.625 * s,
            Facing = 1,
            OnGround = true,
            Hearts = maxH,
            MaxHearts = maxH
        };

        Tinkerer = new HeroState
        {
            Role = HeroRole.Tinkerer,
            X = scrollingApproach ? 1.6 * s : ox + 3.9 * s,
            Y = 1.4 * s + 0.625 * s,
            HalfW = 0.375 * s,
            HalfH = 0.625 * s,
            Facing = 1,
            OnGround = true,
            Hearts = maxH,
            MaxHearts = maxH
        };

        Boss.Id = CurrentBossSpec.Id;
        Boss.X = ox + 20.6 * s;
        Boss.Y = 6.2 * s;
        Boss.AnchorX = Boss.X;
        Boss.AnchorY = Boss.Y;
        Boss.MaxHp = CurrentBossSpec.BaseHp;
        Boss.Hp = CurrentBossSpec.BaseHp;
        Boss.ShieldActive = CurrentBossSpec.UsesShieldHull || CurrentBossSpec.HasBells || CurrentBossSpec.HasValves;
        Boss.Invisible = false;
        Boss.RevealTimer = 0.0;
        Boss.StaggerTimer = 0.0;
        Boss.LuredToMusic = false;

        // Extract procedural PolygonFont2d vector sigil for this boss!
        var sigilPolys = SigilFont.GetCharacter(CurrentBossSpec.SigilChar);
        if (sigilPolys != null && sigilPolys.Count > 0)
        {
            var outer = sigilPolys[0].Outer;
            BossSigilVerts = new Vector2d[outer.VertexCount];
            for (int i = 0; i < outer.VertexCount; i++)
                BossSigilVerts[i] = outer[i];
        }
        else
        {
            BossSigilVerts = Array.Empty<Vector2d>();
        }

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

        if (!CurrentBossSpec.HasCarveBarrier)
            Barrier.Barrier.Clear();
        if (!CurrentBossSpec.HasGlassPane)
            WindowShattered = true;

        // Ceiling chandelier grapple hooks (approach + boss arena)
        if (scrollingApproach)
            GrappleHooks.Add(new GrappleHook { Id = 0, X = 12.6 * s, Y = 9.8 * s, IsBell = false });
        GrappleHooks.Add(new GrappleHook { Id = 1, X = ox + 10.5 * s, Y = 10.8 * s, IsBell = false });
        GrappleHooks.Add(new GrappleHook { Id = 2, X = ox + 18.8 * s, Y = 10.6 * s, IsBell = false });

        if (CurrentBossSpec.HasBells)
        {
            GrappleHooks.RemoveAll(h => h.Id >= 1);
            GrappleHooks.Add(new GrappleHook { Id = 10, X = ox + 10.2 * s, Y = 9.4 * s, IsBell = true, Frozen = true });
            GrappleHooks.Add(new GrappleHook { Id = 11, X = ox + 18.6 * s, Y = 9.4 * s, IsBell = true, Frozen = true });
        }

        if (CurrentBossSpec.HasMovingBooks)
        {
            MovingBooks.Add(new MovingBookPlatform { Id = 20, ColorName = "Ruby", BaseX = ox + 8.2 * s, BaseY = 6.2 * s, AmpY = 1.6 * s, Speed = 1.15, Phase = 0.0 });
            MovingBooks.Add(new MovingBookPlatform { Id = 21, ColorName = "Moss", BaseX = ox + 16.5 * s, BaseY = 8.2 * s, AmpX = 2.0 * s, Speed = 0.95, Phase = 1.4 });
            MovingBooks.Add(new MovingBookPlatform { Id = 22, ColorName = "Amber", BaseX = ox + 22.0 * s, BaseY = 6.0 * s, AmpY = 1.6 * s, Speed = 1.25, Phase = 2.8 });
        }

        if (CurrentBossSpec.HasValves)
        {
            SteamValves.Add(new SteamValve { Id = 30, X = ox + 2.6 * s, Y = 5.2 * s });
            SteamValves.Add(new SteamValve { Id = 31, X = ox + 24.4 * s, Y = 5.2 * s });
        }

        if (CurrentBossSpec.HasStealthDecoys)
        {
            BossDecoys.Add(new BossDecoy { X = ox + 14.0 * s, Y = 5.5 * s, Radius = 0.9 * s, Active = false });
            BossDecoys.Add(new BossDecoy { X = ox + 22.0 * s, Y = 7.5 * s, Radius = 0.9 * s, Active = false });
        }

        // 2 optional bonus Clue Lanterns (1 in approach on high chimney ledge, 1 in arena!)
        ClueLanterns.Add(new ClueLantern
        {
            Id = 1,
            X = scrollingApproach ? 16.5 * s : ox + 2.8 * s,
            Y = scrollingApproach ? 8.8 * s : 6.2 * s
        });
        ClueLanterns.Add(new ClueLantern { Id = 2, X = ox + 23.8 * s, Y = 6.8 * s });

        LastEvent = $"{CurrentBossSpec.NameEn} — {CurrentBossSpec.ArenaEn}!";
    }

    public void EmitSfx(string name)
    {
        if (SfxQueue.Count < 16)
            SfxQueue.Enqueue(name);
    }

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
        if (Status == PlatformerStatus.Playing)
            SpeedrunSeconds += FixedDt;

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

        // Engage boss as soon as either hero enters the boss arena gate!
        if (!BossEngaged && (Hero.X >= ArenaOffsetX + 0.5 * s || Tinkerer.X >= ArenaOffsetX + 0.5 * s))
        {
            BossEngaged = true;
            EmitSfx("bell");
            LastEvent = $"{CurrentBossSpec.NameEn} awakens!";
        }

        for (int i = 0; i < MovingBooks.Count; i++)
        {
            var mb = MovingBooks[i];
            mb.CurrentX = mb.BaseX + Math.Sin(Time * mb.Speed + mb.Phase) * mb.AmpX;
            mb.CurrentY = mb.BaseY + Math.Sin(Time * mb.Speed * 1.15 + mb.Phase) * mb.AmpY;
        }

        if (BuddyFollow)
        {
            if (ActiveSoloRole == 0 && IsNeutralInput(tinkererInput))
                tinkererInput = ComputeBuddyInput(Tinkerer, Hero);
            else if (ActiveSoloRole == 1 && IsNeutralInput(lighterInput))
                lighterInput = ComputeBuddyInput(Hero, Tinkerer);
        }

        StepHeroExtended(Hero, lighterInput, isLighter: true);
        StepHeroExtended(Tinkerer, tinkererInput, isLighter: false);

        if (Hero.NeedsRevive && !Tinkerer.NeedsRevive && Dist(Hero, Tinkerer) < 1.35 * s)
        {
            Hero.NeedsRevive = false; Hero.Hearts = Math.Min(2, Hero.MaxHearts); Hero.InvulnTimer = 1.6;
            EmitSfx("revive"); LastEvent = "Tinkerer revived Lighter!";
        }
        else if (Tinkerer.NeedsRevive && !Hero.NeedsRevive && Dist(Hero, Tinkerer) < 1.35 * s)
        {
            Tinkerer.NeedsRevive = false; Tinkerer.Hearts = Math.Min(2, Tinkerer.MaxHearts); Tinkerer.InvulnTimer = 1.6;
            EmitSfx("revive"); LastEvent = "Lighter revived Tinkerer!";
        }

        if ((lighterInput.SealPressed || tinkererInput.SealPressed) && SealCooldown <= 0.0 && !Hero.NeedsRevive && !Tinkerer.NeedsRevive)
            TryTriggerSaltLightSeal();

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
            Boss.ShieldActive = false; Boss.StaggerTimer = 3.2;
            ScreenShake = Math.Max(ScreenShake, 0.55); EmitSfx("shatter");
            LastEvent = "Steam valves vented! Shield down!";
        }

        for (int i = 0; i < GrappleHooks.Count; i++)
        {
            if (GrappleHooks[i].Cooldown > 0.0) GrappleHooks[i].Cooldown = Math.Max(0.0, GrappleHooks[i].Cooldown - FixedDt);
            GrappleHooks[i].SwingPhase += FixedDt * (GrappleHooks[i].IsBell ? 2.2 : 1.3);
        }

        if (BossEngaged)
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
        if (h.WallJumpLockTimer > 0.0) h.WallJumpLockTimer = Math.Max(0.0, h.WallJumpLockTimer - FixedDt);
        if (pulseHitBarrierCooldown > 0.0) pulseHitBarrierCooldown = Math.Max(0.0, pulseHitBarrierCooldown - FixedDt);

        if (h.NeedsRevive)
        {
            h.Y += Math.Sin(Time * 3.0) * 0.4 * s * FixedDt;
            return;
        }

        double move = Math.Clamp(input.MoveX, -1.0, 1.0);
        if (h.WallJumpLockTimer <= 0.0)
        {
            if (move > 0.1) h.Facing = 1;
            else if (move < -0.1) h.Facing = -1;
        }

        if (h.OnGround) h.CoyoteTimer = 0.11;
        else h.CoyoteTimer = Math.Max(0.0, h.CoyoteTimer - FixedDt);

        if (input.JumpPressed) h.JumpBufferTimer = 0.11;
        else h.JumpBufferTimer = Math.Max(0.0, h.JumpBufferTimer - FixedDt);

        h.Parrying = isLighter && input.ParryHeld;

        if (!isLighter && input.GrapplePressed && !h.Grappling)
        {
            GrappleHook? best = null;
            double bestDist = 10.5 * s;
            for (int i = 0; i < GrappleHooks.Count; i++)
            {
                var gh = GrappleHooks[i];
                double d = Math.Sqrt((gh.X - h.X) * (gh.X - h.X) + (gh.Y - h.Y) * (gh.Y - h.Y));
                if (d < bestDist) { bestDist = d; best = gh; }
            }
            if (best != null)
            {
                h.Grappling = true; h.GrappleTargetX = best.X; h.GrappleTargetY = best.Y; h.GrappleTimer = 0.42;
                EmitSfx("grapple");
                if (best.IsBell && !best.Frozen && best.Cooldown <= 0.0)
                {
                    best.Cooldown = 2.8; Boss.ShieldActive = false; Boss.StaggerTimer = 3.2;
                    DamageBossCoop(2, "bell"); LastEvent = "Brass bell rang! Boss stunned!";
                }
                else if (best.IsBell && best.Frozen)
                    LastEvent = "Bell is frozen! Melt it with Lighter's beam!";
            }
        }

        if (!isLighter && input.TrapPressed)
        {
            ArmedTrap.Armed = true; ArmedTrap.Kind = CurrentBossSpec.TrapKind;
            ArmedTrap.X = Math.Clamp(h.X + h.Facing * 1.1 * s, ArenaOffsetX + 1.8 * s, LevelWidth - 1.8 * s);
            ArmedTrap.Y = 1.4 * s + 0.35 * s; ArmedTrap.Radius = 1.5 * s;
            EmitSfx("trap"); LastEvent = $"{CurrentBossSpec.TrapEn} armed!";
        }

        if (!isLighter && input.MusicPressed)
        {
            MusicDecoy.Active = true; MusicDecoy.X = h.X + h.Facing * 0.8 * s; MusicDecoy.Y = h.Y - 0.1 * s; MusicDecoy.Timer = 6.5;
            EmitSfx("musicbox"); LastEvent = "Music Box playing — luring the boss!";
        }

        if (input.DashPressed && h.DashCooldown <= 0.0 && h.DashTimer <= 0.0)
        {
            h.DashTimer = 0.16; h.DashCooldown = 0.45; h.InvulnTimer = Math.Max(h.InvulnTimer, 0.22);
            h.DashDir = move > 0.1 ? 1 : move < -0.1 ? -1 : h.Facing; h.Vy = 0.0;
            EmitSfx("dash");
            if (!isLighter)
            {
                SaltWall.Active = true; SaltWall.X = h.X + h.DashDir * 1.3 * s; SaltWall.Y = h.Y; SaltWall.Timer = 3.2;
            }
        }

        if (input.PulsePressed && h.PulseCooldown <= 0.0)
        {
            h.PulseCooldown = isLighter ? 0.26 : 0.32;
            EmitSfx(isLighter ? "pulse" : "salt");
            Projectiles.Add(new Projectile
            {
                Id = nextProjectileId++, FromPlayer = true, IsSalt = !isLighter,
                X = h.X + h.Facing * (0.55 * s), Y = h.Y + 0.08 * s,
                Vx = h.Facing * ((isLighter ? 17.5 : 15.8) * s), Vy = isLighter ? 0.0 : 1.0 * s,
                Radius = (isLighter ? 0.26 : 0.24) * s, Life = 1.65
            });
            if (isLighter)
            {
                for (int i = 0; i < GrappleHooks.Count; i++)
                {
                    if (GrappleHooks[i].IsBell && GrappleHooks[i].Frozen &&
                        Math.Abs(GrappleHooks[i].X - h.X) < 8.5 * s && Math.Sign(GrappleHooks[i].X - h.X) == h.Facing)
                    {
                        GrappleHooks[i].Frozen = false; EmitSfx("melt");
                        LastEvent = "Ice melted! Tinkerer can grapple the bell!";
                    }
                }
                if (Boss.Invisible && Math.Sign(Boss.X - h.X) == h.Facing)
                {
                    Boss.Invisible = false; Boss.RevealTimer = 4.2; Boss.StaggerTimer = Math.Max(Boss.StaggerTimer, 1.4);
                    for (int d = 0; d < BossDecoys.Count; d++) BossDecoys[d].Active = false;
                    EmitSfx("reveal"); LastEvent = "UV Mirror-Lock! Boss revealed!";
                }
            }
        }

        if (h.Grappling)
        {
            h.GrappleTimer -= FixedDt;
            double dx = h.GrappleTargetX - h.X;
            double dy = (h.GrappleTargetY - 0.8 * s) - h.Y;
            h.Vx = dx * 8.5; h.Vy = dy * 8.5;
            if (h.GrappleTimer <= 0.0 || (dx * dx + dy * dy) < (0.9 * s) * (0.9 * s))
                h.Grappling = false;
        }
        else if (h.DashTimer > 0.0)
        {
            h.DashTimer = Math.Max(0.0, h.DashTimer - FixedDt);
            h.Vx = h.DashDir * (18.2 * s); h.Vy = 0.0;
        }
        else
        {
            double maxSpeed = (isLighter ? 8.6 : 8.1) * s;
            bool icy = CurrentBossSpec.SlipperyFloor && h.OnGround;
            double accel = h.WallJumpLockTimer > 0.0 ? 18.0 * s : (h.OnGround ? (icy ? 24.0 : 54.0) * s : 34.0 * s);
            double friction = h.OnGround ? (icy ? 9.0 : 44.0) * s : 12.0 * s;
            h.Vx = Math.Abs(move) > 0.05
                ? MoveToward(h.Vx, move * maxSpeed, accel * FixedDt)
                : MoveToward(h.Vx, 0.0, friction * FixedDt);

            // Ground / Coyote Jump OR Wall-Jump!
            if (h.JumpBufferTimer > 0.0)
            {
                if (h.CoyoteTimer > 0.0)
                {
                    h.Vy = (isLighter ? 14.3 : 13.6) * s;
                    h.OnGround = false; h.CoyoteTimer = 0.0; h.JumpBufferTimer = 0.0;
                    EmitSfx("jump");
                }
                else if (h.WallSlideDir != 0)
                {
                    h.Vx = -h.WallSlideDir * 9.8 * s;
                    h.Vy = 13.6 * s;
                    h.Facing = -h.WallSlideDir;
                    h.WallSlideDir = 0;
                    h.WallJumpLockTimer = 0.14;
                    h.JumpBufferTimer = 0.0;
                    EmitSfx("jump");
                }
            }

            if (!input.JumpHeld && h.Vy > 5.0 * s) h.Vy *= 0.82;

            h.CapeGliding = isLighter && !h.OnGround && input.JumpHeld && h.Vy < 0.0 && h.WallSlideDir == 0;
            double gravity = h.CapeGliding ? 9.5 * s : (h.Vy < 0.0 ? 34.0 * s : 28.0 * s);
            double termVy = h.WallSlideDir != 0 ? -2.4 * s : (h.CapeGliding ? -2.9 * s : -19.0 * s);
            h.Vy = Math.Max(termVy, h.Vy - gravity * FixedDt);
        }

        double prevBottom = h.Y - h.HalfH;
        h.X += h.Vx * FixedDt;
        h.WallSlideDir = 0;
        ResolveActorX(h, move);
        h.Y += h.Vy * FixedDt;
        ResolveActorY(h, prevBottom);

        for (int i = 0; i < SteamValves.Count; i++)
        {
            var v = SteamValves[i];
            if (!v.Activated && CirclesOverlap(h.X, h.Y, h.HalfW + 0.3 * s, v.X, v.Y, 0.7 * s))
            {
                v.Activated = true; v.ResetTimer = 11.0; EmitSfx("bell");
                LastEvent = $"Valve {i + 1}/2 turned!";
            }
        }

        h.X = Math.Clamp(h.X, 0.8 * s + h.HalfW, LevelWidth - 0.8 * s - h.HalfW);
        if (h.Y < 1.4 * s + h.HalfH)
        {
            h.Y = 1.4 * s + h.HalfH; h.Vy = 0.0; h.OnGround = true;
        }
    }

    private void ResolveActorX(HeroState h, double moveInput)
    {
        double s = WorldScale;
        Rect2d hb = h.Bounds;
        for (int i = 0; i < Platforms.Count; i++)
        {
            Rect2d pb = Platforms[i].Bounds;
            if (!hb.Intersects(pb)) continue;
            if (h.Vx > 0.0)
            {
                h.X = pb.MinX - h.HalfW;
                if (!h.OnGround && Platforms[i].Kind == "wall" && moveInput > 0.05) h.WallSlideDir = 1;
            }
            else if (h.Vx < 0.0)
            {
                h.X = pb.MaxX + h.HalfW;
                if (!h.OnGround && Platforms[i].Kind == "wall" && moveInput < -0.05) h.WallSlideDir = -1;
            }
            h.Vx = 0.0;
            hb = h.Bounds;
        }

        // Also detect wall-slide when gently pressing toward a wall while airborne
        if (!h.OnGround && h.WallSlideDir == 0 && Math.Abs(moveInput) > 0.1)
        {
            var probe = new Rect2d(hb.MinX + Math.Sign(moveInput) * 0.06 * s, hb.MinY + 0.1 * s, hb.MaxX + Math.Sign(moveInput) * 0.06 * s, hb.MaxY - 0.1 * s);
            for (int i = 0; i < Platforms.Count; i++)
            {
                if (Platforms[i].Kind == "wall" && probe.Intersects(Platforms[i].Bounds))
                {
                    h.WallSlideDir = Math.Sign(moveInput);
                    break;
                }
            }
        }

        if (!Barrier.IsCleared && Barrier.Overlaps(hb))
        {
            if (h.DashTimer > 0.0 && pulseHitBarrierCooldown <= 0.0)
            {
                CarveBarrierAt(new Vector2d(h.X + h.DashDir * (0.45 * s), h.Y), 1.45 * s);
                pulseHitBarrierCooldown = 0.14; EmitSfx("carve");
            }
            else if (Barrier.Overlaps(hb))
            {
                if (h.Vx > 0.0) h.X = Math.Min(h.X, Barrier.InitialBounds.MinX - h.HalfW);
                else if (h.Vx < 0.0) h.X = Math.Max(h.X, Barrier.InitialBounds.MaxX + h.HalfW);
                h.Vx = 0.0;
            }
        }
    }

    private void ResolveActorY(HeroState h, double prevBottom)
    {
        bool grounded = false;
        double s = WorldScale;
        Rect2d hb = h.Bounds;
        for (int i = 0; i < Platforms.Count; i++)
        {
            Rect2d pb = Platforms[i].Bounds;
            if (!hb.Intersects(pb)) continue;
            if (h.Vy <= 0.0) { h.Y = pb.MaxY + h.HalfH; h.Vy = 0.0; grounded = true; }
            else { h.Y = pb.MinY - h.HalfH; h.Vy = 0.0; }
            hb = h.Bounds;
        }
        for (int i = 0; i < MovingBooks.Count; i++)
        {
            Rect2d mb = MovingBooks[i].Bounds;
            if (!hb.Intersects(mb)) continue;
            if (h.Vy <= 0.0) { h.Y = mb.MaxY + h.HalfH; h.Vy = 0.0; grounded = true; }
        }
        // Sloped stone/wood ramps via geometry3Sharp DistLine2Segment2!
        if (h.Vy <= 0.0)
        {
            double nextBottom = h.Y - h.HalfH;
            for (int i = 0; i < SlopeRamps.Count; i++)
            {
                if (SlopePhysics.TryResolveFootOnRamp(SlopeRamps[i], h.X, prevBottom, nextBottom, 0.45 * s, out double landY))
                {
                    h.Y = landY + h.HalfH; h.Vy = 0.0; grounded = true;
                }
            }
        }
        h.OnGround = grounded;
    }

    private void TryTriggerSaltLightSeal()
    {
        double s = WorldScale;
        double midX = (Hero.X + Tinkerer.X) * 0.5;
        double apexY = Math.Max(Math.Max(Hero.Y, Tinkerer.Y) + 5.2 * s, Boss.Y + 2.8 * s);
        var segs = new (Vector2d, Vector2d)[]
        {
            (new Vector2d(Hero.X, Hero.Y), new Vector2d(Tinkerer.X, Tinkerer.Y)),
            (new Vector2d(Tinkerer.X, Tinkerer.Y), new Vector2d(midX, Math.Min(13.2 * s, apexY))),
            (new Vector2d(midX, Math.Min(13.2 * s, apexY)), new Vector2d(Hero.X, Hero.Y))
        };

        List<Polygon2d> cells = SaltSealDetector.FindClosedSeals(
            segs, new AxisAlignedBox2d(0, 0, LevelWidth, WorldHeight), minArea: 1.0 * s * s, snapTol: 1e-4 * s);

        if (cells.Count > 0)
        {
            var sealPoly = cells[0];
            SealCooldown = 5.5; SealCount++;
            ActiveSeal.Verts = Enumerable.Range(0, sealPoly.VertexCount).Select(i => sealPoly[i]).ToArray();
            ActiveSeal.Timer = 1.0;

            if (sealPoly.Contains(new Vector2d(Boss.X, Boss.Y)))
            {
                Boss.ShieldActive = false; Boss.Invisible = false; Boss.StaggerTimer = 2.6;
                DamageBossCoop(3, "seal"); LastEvent = "SALT-LIGHT SEAL! Massive 3× banish hit!";
            }
            else
            {
                EmitSfx("seal"); LastEvent = "Seal closed — trap the boss inside!";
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

        if (ArmedTrap.Armed && CirclesOverlap(Boss.X, Boss.Y, Boss.Radius, ArmedTrap.X, ArmedTrap.Y, ArmedTrap.Radius))
        {
            ArmedTrap.Armed = false; ArmedTrap.TriggeredTimer = 1.1; TrapCatchCount++;
            Boss.ShieldActive = false; Boss.Invisible = false; Boss.StaggerTimer = 2.4;
            DamageBossCoop(3, "trap");
            LastEvent = $"{CurrentBossSpec.TrapEn} caught {CurrentBossSpec.NameEn}! (-3 HP)";
            if (Status != PlatformerStatus.Playing) return;
        }

        if (Boss.StaggerTimer > 0.0)
        {
            Boss.StaggerTimer = Math.Max(0.0, Boss.StaggerTimer - FixedDt);
            Boss.Vy = (2.6 * s - Boss.Y) * 2.5; Boss.Y += Boss.Vy * FixedDt;
            return;
        }

        if (MusicDecoy.Active)
        {
            Boss.LuredToMusic = true;
            double dx = MusicDecoy.X - Boss.X, dy = MusicDecoy.Y - Boss.Y;
            double d = Math.Max(0.001 * s, Math.Sqrt(dx * dx + dy * dy));
            Boss.X += (dx / d) * 4.2 * s * FixedDt; Boss.Y += (dy / d) * 4.2 * s * FixedDt;
        }
        else
        {
            Boss.LuredToMusic = false;
            StepBossPattern();
        }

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
        double ox = ArenaOffsetX;
        double diffMult = Difficulty == "hero" ? 1.25 : 0.82;
        double speedMult = (Boss.Phase == BossPhase.Phase2_ShatterCharge ? 1.4 : 1.0) * diffMult;

        if (Boss.ChargeTelegraph)
        {
            bossChargeWait -= FixedDt;
            Boss.Vy = (Boss.ChargeTargetY - Boss.Y) * 6.0; Boss.Y += Boss.Vy * FixedDt;
            if (bossChargeWait <= 0.0)
            {
                Boss.ChargeTelegraph = false; Boss.Charging = true;
                Boss.Vx = Boss.ChargeDir * (14.5 * diffMult * s); Boss.Vy = 0.0;
                EmitSfx("dash"); LastEvent = $"{CurrentBossSpec.NameEn} charges!";
            }
            return;
        }

        if (Boss.Charging)
        {
            Boss.X += Boss.Vx * FixedDt;
            if (SaltWall.Active && Boss.Bounds.Intersects(SaltWall.Bounds))
            {
                SaltWall.Active = false; Boss.Charging = false; Boss.Vx = 0.0;
                Boss.StaggerTimer = 2.6; Boss.ShieldActive = false;
                ScreenShake = Math.Max(ScreenShake, 0.55); EmitSfx("parry");
                LastEvent = "Salt Shield stopped the charge! Stunned!";
                return;
            }
            if (Boss.X <= ox + 2.4 * s || Boss.X >= ox + 25.4 * s)
            {
                Boss.X = Math.Clamp(Boss.X, ox + 2.4 * s, ox + 25.4 * s);
                Boss.Charging = false; Boss.Vx = 0.0; Boss.AttackCooldown = 1.3 / diffMult;
                FireBossAttack();
            }
            return;
        }

        double targetX = ox + 19.0 * s + Math.Sin(Boss.StateTimer * 0.95 * speedMult) * (5.2 * s);
        double targetY = 5.8 * s + Math.Sin(Boss.StateTimer * 1.85 * speedMult) * (2.6 * s);
        Boss.X += (targetX - Boss.X) * 4.2 * FixedDt; Boss.Y += (targetY - Boss.Y) * 4.2 * FixedDt;

        if (Boss.AttackCooldown <= 0.0)
        {
            bossAttackCounter++;
            if (CurrentBossSpec.HasStealthDecoys && Boss.RevealTimer <= 0.0 && bossAttackCounter % 2 == 0)
            {
                Boss.Invisible = true;
                for (int d = 0; d < BossDecoys.Count; d++)
                {
                    BossDecoys[d].Active = true;
                    BossDecoys[d].X = ox + (7.5 + d * 12.0 + Math.Sin(Time + d) * 2.5) * s;
                    BossDecoys[d].Y = (4.8 + (d % 2) * 3.0) * s;
                }
                Boss.AttackCooldown = 2.4 / diffMult;
                LastEvent = $"{CurrentBossSpec.NameEn} vanished — sweep Lighter's beam!";
            }
            else if (Boss.Phase == BossPhase.Phase2_ShatterCharge && bossAttackCounter % 2 == 1)
            {
                Boss.ChargeTelegraph = true; bossChargeWait = 0.55;
                Boss.ChargeDir = Hero.X < Boss.X ? -1 : 1;
                Boss.ChargeTargetY = Math.Clamp(Hero.Y, 2.6 * s, 7.6 * s);
            }
            else
            {
                FireBossAttack();
                Boss.AttackCooldown = (Boss.Phase == BossPhase.Phase2_ShatterCharge ? 1.45 : 2.0) / diffMult;
            }
        }
    }

    private void FireBossAttack()
    {
        double s = WorldScale;
        double ox = ArenaOffsetX;
        double orbScale = Difficulty == "hero" ? 1.2 : 0.78;
        var target = ActiveSoloRole == 1 && !Tinkerer.NeedsRevive ? Tinkerer : Hero;
        int count = Boss.Phase == BossPhase.Phase2_ShatterCharge ? 4 : 3;

        if (CurrentBossSpec.Id == "frostbell")
        {
            for (int i = 0; i < count; i++)
            {
                Projectiles.Add(new Projectile
                {
                    Id = nextProjectileId++, FromPlayer = false, IsIcicle = true,
                    X = ox + (4.0 + i * 5.8 + (bossAttackCounter % 2) * 2.0) * s,
                    Y = 12.8 * s, Vx = 0.0, Vy = -8.2 * orbScale * s, Radius = 0.28 * s, Life = 2.8
                });
            }
        }
        else if (CurrentBossSpec.Id == "clatterkin")
        {
            double dir = target.X >= Boss.X ? 1.0 : -1.0;
            for (int i = 0; i < 2; i++)
            {
                Projectiles.Add(new Projectile
                {
                    Id = nextProjectileId++, FromPlayer = false, IsDebris = true,
                    X = Boss.X, Y = Boss.Y + 0.3 * s,
                    Vx = dir * (6.8 + i * 2.8) * orbScale * s, Vy = (4.8 + i * 1.4) * s,
                    Radius = 0.34 * s, Life = 3.2
                });
            }
        }
        else if (CurrentBossSpec.Id is "emberwisp" or "collector")
        {
            for (int i = 0; i < count + 1; i++)
            {
                double ang = (2.0 * Math.PI * i) / (count + 1) + Boss.StateTimer * 0.4;
                Projectiles.Add(new Projectile
                {
                    Id = nextProjectileId++, FromPlayer = false, IsEmber = CurrentBossSpec.Id == "emberwisp",
                    X = Boss.X, Y = Boss.Y,
                    Vx = Math.Cos(ang) * 6.5 * orbScale * s, Vy = Math.Sin(ang) * 6.5 * orbScale * s,
                    Radius = 0.28 * s, Life = 3.8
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
                    Vx = Math.Cos(ang) * 6.8 * orbScale * s, Vy = Math.Sin(ang) * 6.8 * orbScale * s,
                    Radius = 0.28 * s, Life = 4.2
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
            p.X += p.Vx * FixedDt; p.Y += p.Vy * FixedDt;

            if (p.Life <= 0.0 || p.X < 0.8 * s || p.X > LevelWidth - 0.8 * s || p.Y < 1.4 * s || p.Y > 13.8 * s)
            {
                Projectiles.RemoveAt(i); continue;
            }

            if (p.FromPlayer || p.Reflected)
            {
                if (!Barrier.IsCleared && Barrier.Overlaps(p.Bounds))
                {
                    CarveBarrierAt(new Vector2d(p.X, p.Y), 1.35 * s); EmitSfx("carve");
                    Projectiles.RemoveAt(i); continue;
                }
                if (!WindowShattered && p.Bounds.Intersects(StainedGlassPane))
                {
                    ShatterWindowAt(new Vector2d(p.X, p.Y)); EmitSfx("shatter");
                    Projectiles.RemoveAt(i); continue;
                }
                if (CirclesOverlap(p.X, p.Y, p.Radius, Boss.X, Boss.Y, Boss.Radius))
                {
                    DamageBossCoop(p.Reflected ? 2 : 1, p.Reflected ? "parry" : "hit");
                    if (Status != PlatformerStatus.Playing) return;
                    if (i < Projectiles.Count && ReferenceEquals(Projectiles[i], p)) Projectiles.RemoveAt(i);
                    continue;
                }
            }
            else
            {
                if (SaltWall.Active && p.Bounds.Intersects(SaltWall.Bounds))
                {
                    Projectiles.RemoveAt(i); EmitSfx("salt"); continue;
                }
                if (!Hero.NeedsRevive && Hero.Parrying && CirclesOverlap(p.X, p.Y, p.Radius, Hero.X, Hero.Y, Hero.HalfW + 0.7 * s))
                {
                    double dx = Boss.X - p.X, dy = Boss.Y - p.Y;
                    double d = Math.Max(0.01 * s, Math.Sqrt(dx * dx + dy * dy));
                    p.Reflected = true; p.FromPlayer = true;
                    p.Vx = (dx / d) * 19.0 * s; p.Vy = (dy / d) * 19.0 * s; p.Life = 2.0;
                    ParryCount++; HitstopTimer = 0.035; ScreenShake = Math.Max(ScreenShake, 0.30);
                    EmitSfx("parry"); LastEvent = "MIRROR PARRY! Reflected straight back!";
                    continue;
                }
                if (!Hero.NeedsRevive && Hero.InvulnTimer <= 0.0 && CirclesOverlap(p.X, p.Y, p.Radius, Hero.X, Hero.Y, Hero.HalfW))
                {
                    int before = Projectiles.Count;
                    DamageHeroCoop(Hero, p.Vx >= 0 ? 1 : -1);
                    if (Projectiles.Count != before) return; // back at the checkpoint: the enemy shots are gone, the others fly on in the next step
                    Projectiles.RemoveAt(i);
                    continue;
                }
                if (!Tinkerer.NeedsRevive && Tinkerer.InvulnTimer <= 0.0 && CirclesOverlap(p.X, p.Y, p.Radius, Tinkerer.X, Tinkerer.Y, Tinkerer.HalfW))
                {
                    int before = Projectiles.Count;
                    DamageHeroCoop(Tinkerer, p.Vx >= 0 ? 1 : -1);
                    if (Projectiles.Count != before) return; // back at the checkpoint: the enemy shots are gone, the others fly on in the next step
                    Projectiles.RemoveAt(i);
                }
            }
        }
    }

    private void DamageBossCoop(int amount, string source)
    {
        if (Status != PlatformerStatus.Playing) return;
        if (Boss.ShieldActive && source == "hit")
        {
            Boss.HitFlashTimer = 0.10; EmitSfx("shield");
            LastEvent = CurrentBossSpec.HasBells
                ? "Shield up! Melt & ring the brass bells!"
                : CurrentBossSpec.HasValves
                    ? "Shield up! Turn both valves!"
                    : "Shield up! Parry, trap or Salt-Light Seal!";
            return;
        }

        Boss.Hp = Math.Max(0, Boss.Hp - amount);
        Boss.HitFlashTimer = 0.16; ComboCount++; ComboTimer = 3.2;
        HitstopTimer = 0.03; ScreenShake = Math.Max(ScreenShake, amount >= 2 ? 0.55 : 0.25);
        EmitSfx(source is "seal" or "trap" or "bell" ? "big_hit" : "hit");

        if (Boss.Hp == 0)
        {
            Boss.Phase = BossPhase.Defeated; Status = PlatformerStatus.Victory;
            Projectiles.Clear(); EmitSfx("victory"); LastEvent = $"{CurrentBossSpec.NameEn} defeated!";
            return;
        }

        if (Boss.Phase == BossPhase.Phase1_Rings && Boss.Hp <= Boss.MaxHp / 2)
        {
            Boss.Phase = BossPhase.Phase2_ShatterCharge; Boss.AttackCooldown = 0.75;
            Boss.ChargeTelegraph = true; bossChargeWait = 0.65; Boss.ChargeDir = -1; Boss.ChargeTargetY = 4.2 * WorldScale;
            if (!WindowShattered && CurrentBossSpec.HasGlassPane)
            {
                ShatterWindowAt(new Vector2d(StainedGlassPane.CenterX, StainedGlassPane.CenterY)); EmitSfx("shatter");
            }
            LastEvent = $"Phase 2! {CurrentBossSpec.NameEn} unleashes fury!";
        }
    }

    private void DamageHeroCoop(HeroState h, int knockDir)
    {
        double s = WorldScale;
        h.Hearts--; h.InvulnTimer = 1.25; h.Vx = knockDir * (6.8 * s); h.Vy = 7.2 * s;
        ScreenShake = Math.Max(ScreenShake, 0.40); EmitSfx("hurt");

        if (h.Hearts <= 0)
        {
            HeroState other = ReferenceEquals(h, Hero) ? Tinkerer : Hero;
            if (!other.NeedsRevive)
            {
                h.NeedsRevive = true; h.Hearts = 0;
                LastEvent = h.Role == HeroRole.Lighter
                    ? "Lighter down! Touch her lantern to revive!"
                    : "Tinkerer down! Touch his lantern to revive!";
            }
            else
            {
                double ox = ArenaOffsetX;
                Hero.NeedsRevive = false; Hero.Hearts = Hero.MaxHearts; Hero.CheckpointResets++;
                Hero.X = ox + 5.6 * s; Hero.Y = 1.4 * s + Hero.HalfH; Hero.Vx = 0; Hero.Vy = 0; Hero.InvulnTimer = 1.5;
                Tinkerer.NeedsRevive = false; Tinkerer.Hearts = Tinkerer.MaxHearts; Tinkerer.CheckpointResets++;
                Tinkerer.X = ox + 3.9 * s; Tinkerer.Y = 1.4 * s + Tinkerer.HalfH; Tinkerer.Vx = 0; Tinkerer.Vy = 0; Tinkerer.InvulnTimer = 1.5;
                Projectiles.RemoveAll(pr => !pr.FromPlayer);
                LastEvent = "Back at the lantern checkpoint — try again!";
            }
        }
    }

    private void UpdateBossGeometryEffects()
    {
        double s = WorldScale;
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
        else if (ShieldHull.Count > 0) ShieldHull.Clear();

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
        else if (!CurrentBossSpec.UsesMetaballs && MetaballContours.Count > 0) MetaballContours.Clear();
    }

    private PlatformerInput ComputeBuddyInput(HeroState buddy, HeroState leader)
    {
        if (buddy.NeedsRevive) return default;
        double s = WorldScale;
        double wantX = leader.X - leader.Facing * 2.2 * s;
        double dx = wantX - buddy.X;
        double moveX = Math.Abs(dx) > 0.7 * s ? Math.Sign(dx) : 0.0;
        bool jump = (leader.Y > buddy.Y + 1.8 * s || Math.Abs(dx) > 3.5 * s) && buddy.OnGround;
        bool fire = BossEngaged && (Tick % 90 == 45) && Math.Sign(Boss.X - buddy.X) == buddy.Facing && !Boss.Invisible;
        return new PlatformerInput(moveX, jump, jump, false, fire);
    }

    private static bool IsNeutralInput(PlatformerInput inp) =>
        Math.Abs(inp.MoveX) < 0.05 && !inp.JumpHeld && !inp.JumpPressed && !inp.DashPressed &&
        !inp.PulsePressed && !inp.ParryHeld && !inp.GrapplePressed && !inp.TrapPressed &&
        !inp.MusicPressed && !inp.SealPressed;

    private static double Dist(HeroState a, HeroState b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
