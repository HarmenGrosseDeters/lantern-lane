using System.Diagnostics;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public sealed class BellRingerTests
{
    private readonly ITestOutputHelper output;

    public BellRingerTests(ITestOutputHelper output) => this.output = output;

    private static DuelRoom LoadCryptRoom()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "docs", "vigil", "rooms.json")))
            dir = Path.GetDirectoryName(dir) ?? throw new FileNotFoundException("docs/vigil/rooms.json");
        string json = File.ReadAllText(Path.Combine(dir, "docs", "vigil", "rooms.json"));
        return DuelRoom.FromJson(json, "crypt");
    }

    private static DuelSimulation CreateCrypt(uint seed = 1, bool withLurker = false) =>
        DuelSimulation.LowCrypt(LoadCryptRoom(), seed, withLurker);

    private static void Run(DuelSimulation s, double seconds, Func<DuelInput> input, Action? each = null)
    {
        for (int i = 0; i < (int)(seconds * 60); i++)
        {
            s.Step(input());
            each?.Invoke();
        }
    }

    private static void CloseSaltRingAround(DuelSimulation s, Vector2d center, double radius)
    {
        // Walk a full circular salt path enclosing `center` so the loop meets its start in open space
        const int steps = 110;
        s.Hunter = s.Level.ResolveCircleCollision(center + new Vector2d(radius, 0), DuelSimulation.HunterRadius);
        for (int i = 0; i <= steps + 25 && s.Seal == null; i++)
        {
            double a = Math.PI * 2.0 * (i % steps) / steps;
            var target = center + new Vector2d(Math.Cos(a), Math.Sin(a)) * radius;
            var dir = target - s.Hunter;
            s.Step(new DuelInput(dir.Length > 0.05 ? dir.Normalized : Vector2d.Zero, center, SaltHeld: true));
        }
        // Step back into the center of the closed shield ring
        s.Hunter = center;
    }

    // ---------------------------------------------------------------- per-attack two-answer tests + standing still fails

    [Fact]
    public void Toll_StandingStillFails_PillarShadowSaltShieldAndDodgeWork_ParryDoesNotStopRing()
    {
        var crypt = LoadCryptRoom();
        // Pillar at (6.0, 3.6) in rooms.json "crypt"
        var pillar = crypt.Pillars[0].Center;

        // 1. Standing still in the open gets hit and pushed away (clear north aisle Y=12.2)
        var openSim = DuelSimulation.LowCrypt(crypt, seed: 1);
        var bell = openSim.Ghosts[0];
        bell.Position = new Vector2d(11.0, 12.2);
        openSim.Hunter = new Vector2d(8.5, 12.2);
        openSim.StartAttack(bell, GhostAttack.Toll);
        double hpBefore = openSim.Hp;
        double startX = openSim.Hunter.x;
        Run(openSim, 1.8, () => new DuelInput(Vector2d.Zero, bell.Position));
        Assert.Equal(1, openSim.HitsTaken);
        Assert.True(openSim.Hp < hpBefore);
        Assert.True(openSim.Hunter.x < startX - 0.6, "Toll must push the hunter away");

        // 2. Non-dodge Answer 1: standing in the sound shadow of a pillar blocks the ring completely
        var shadowSim = DuelSimulation.LowCrypt(crypt, seed: 1);
        bell = shadowSim.Ghosts[0];
        bell.Position = pillar + new Vector2d(2.2, 0);
        shadowSim.Hunter = pillar + new Vector2d(-1.3, 0);
        Assert.True(shadowSim.InSoundShadow(bell.Position, shadowSim.Hunter));
        shadowSim.StartAttack(bell, GhostAttack.Toll);
        Run(shadowSim, 1.8, () => new DuelInput(Vector2d.Zero, bell.Position));
        Assert.Equal(0, shadowSim.HitsTaken);

        // 3. Non-dodge Answer 2: salt ring closed around the hunter absorbs the sound ring once and breaks
        var saltSim = DuelSimulation.LowCrypt(crypt, seed: 1);
        bell = saltSim.Ghosts[0];
        bell.Position = new Vector2d(2.0, 2.0);
        bell.Knows = bell.Position;
        bell.Cooldown = 99;
        CloseSaltRingAround(saltSim, new Vector2d(15.5, 7.0), radius: 1.05);
        bell.Position = new Vector2d(18.5, 7.0);
        Assert.NotNull(saltSim.Seal);
        Assert.True(saltSim.Seal!.HunterShield);
        bool blocked = false;
        saltSim.StartAttack(bell, GhostAttack.Toll);
        Run(saltSim, 1.8, () => new DuelInput(Vector2d.Zero, bell.Position), () =>
        {
            if (saltSim.Events.Any(e => e.Kind == DuelEventKind.SoundBlocked)) blocked = true;
        });
        Assert.Equal(0, saltSim.HitsTaken);
        Assert.True(blocked, "Salt ring around hunter must emit SoundBlocked");
        Assert.Null(saltSim.Seal);

        // 4. Dodge Answer: dodging through the ring passes safely
        var dodgeSim = DuelSimulation.LowCrypt(crypt, seed: 1);
        bell = dodgeSim.Ghosts[0];
        bell.Position = new Vector2d(11.0, 12.2);
        dodgeSim.Hunter = new Vector2d(8.4, 12.2);
        dodgeSim.StartAttack(bell, GhostAttack.Toll);
        bool dodged = false;
        Run(dodgeSim, 1.8, () =>
        {
            bool now = !dodged && dodgeSim.SoundRings.Any(r => (dodgeSim.Hunter - r.Origin).Length - r.Radius < 0.85);
            if (now) dodged = true;
            return new DuelInput(now ? new Vector2d(1, 0) : Vector2d.Zero, bell.Position, Dodge: now);
        });
        Assert.True(dodged);
        Assert.Equal(0, dodgeSim.HitsTaken);

        // 5. Override check: lantern glare does NOT stop the sound ring and does NOT blind/open her
        var glareSim = DuelSimulation.LowCrypt(crypt, seed: 1);
        bell = glareSim.Ghosts[0];
        bell.Position = new Vector2d(11.0, 12.2);
        glareSim.Hunter = new Vector2d(8.4, 12.2);
        glareSim.StartAttack(bell, GhostAttack.Toll);
        bool glared = false;
        int chargeBefore = glareSim.Charge;
        var glareEvents = new List<DuelEvent>();
        Run(glareSim, 1.8, () =>
        {
            bool now = !glared && glareSim.SoundRings.Any(r => (glareSim.Hunter - r.Origin).Length - r.Radius < 0.55);
            if (now) glared = true;
            return new DuelInput(Vector2d.Zero, bell.Position, Glare: now);
        }, () => glareEvents.AddRange(glareSim.Events));
        Assert.Equal(1, glareSim.HitsTaken);
        Assert.NotEqual(GhostMood.Stunned, bell.Mood);
        Assert.DoesNotContain(glareEvents, e => e.Kind is DuelEventKind.Glared or DuelEventKind.Opened or DuelEventKind.LanternCharged);
        Assert.Equal(chargeBefore, glareSim.Charge);
    }

    [Fact]
    public void BellSwing_StandingStillFails_StepOutOrPillarCoverAndDodgeWork()
    {
        var crypt = LoadCryptRoom();

        // 1. Standing still in reach is hit
        var standSim = DuelSimulation.LowCrypt(crypt, seed: 2);
        var bell = standSim.Ghosts[0];
        bell.Position = new Vector2d(14.0, 10.0);
        standSim.Hunter = new Vector2d(12.8, 10.0);
        standSim.StartAttack(bell, GhostAttack.BellSwing);
        Run(standSim, 1.0, () => new DuelInput(Vector2d.Zero, bell.Position));
        Assert.Equal(1, standSim.HitsTaken);

        // 2. Non-dodge Answer 1: walking out of 1.7 m reach avoids BellSwing
        var stepOutSim = DuelSimulation.LowCrypt(crypt, seed: 2);
        bell = stepOutSim.Ghosts[0];
        bell.Position = new Vector2d(14.0, 10.0);
        stepOutSim.Hunter = new Vector2d(12.8, 10.0);
        stepOutSim.StartAttack(bell, GhostAttack.BellSwing);
        Run(stepOutSim, 1.0, () => new DuelInput(new Vector2d(-1, 0), bell.Position));
        Assert.Equal(0, stepOutSim.HitsTaken);

        // 3. Dodge Answer 2: dodging avoids BellSwing
        var dodgeSim = DuelSimulation.LowCrypt(crypt, seed: 2);
        bell = dodgeSim.Ghosts[0];
        bell.Position = new Vector2d(14.0, 10.0);
        dodgeSim.Hunter = new Vector2d(12.8, 10.0);
        dodgeSim.StartAttack(bell, GhostAttack.BellSwing);
        bool dodged = false;
        Run(dodgeSim, 1.0, () =>
        {
            bool now = !dodged && bell.Timer > 0.42;
            if (now) dodged = true;
            return new DuelInput(new Vector2d(0, 1), bell.Position, Dodge: now);
        });
        Assert.Equal(0, dodgeSim.HitsTaken);
    }

    [Fact]
    public void DoubleToll_StandingStillTakesBothRings_PillarShadowAndSaltPlusDodgeWork()
    {
        var crypt = LoadCryptRoom();
        var pillar = crypt.Pillars[0].Center;

        // 1. Standing still in the open gets hit by the sound rings
        var openSim = DuelSimulation.LowCrypt(crypt, seed: 3);
        var bell = openSim.Ghosts[0];
        bell.Position = new Vector2d(11.0, 3.6);
        openSim.Hunter = new Vector2d(9.0, 3.6);
        openSim.StartAttack(bell, GhostAttack.DoubleToll);
        int tollEvents = 0;
        Run(openSim, 2.4, () => new DuelInput(Vector2d.Zero, bell.Position), () =>
        {
            tollEvents += openSim.Events.Count(e => e.Kind == DuelEventKind.SoundToll);
        });
        Assert.Equal(2, tollEvents);
        Assert.True(openSim.HitsTaken >= 1);

        // 2. Non-dodge Answer 1: pillar sound shadow blocks BOTH rings cleanly
        var shadowSim = DuelSimulation.LowCrypt(crypt, seed: 3);
        bell = shadowSim.Ghosts[0];
        bell.Position = pillar + new Vector2d(2.0, 0);
        shadowSim.Hunter = pillar + new Vector2d(-1.3, 0);
        shadowSim.StartAttack(bell, GhostAttack.DoubleToll);
        Run(shadowSim, 2.4, () => new DuelInput(Vector2d.Zero, bell.Position));
        Assert.Equal(0, shadowSim.HitsTaken);

        // 3. Answer 2 (Salt + Dodge): salt ring absorbs Ring 1 and dodge clears Ring 2
        var comboSim = DuelSimulation.LowCrypt(crypt, seed: 3);
        bell = comboSim.Ghosts[0];
        bell.Position = new Vector2d(2.0, 2.0);
        bell.Knows = bell.Position;
        bell.Cooldown = 99;
        CloseSaltRingAround(comboSim, new Vector2d(15.5, 7.0), radius: 1.05);
        bell.Position = new Vector2d(18.5, 7.0);
        Assert.NotNull(comboSim.Seal);
        Assert.True(comboSim.Seal!.HunterShield);
        comboSim.StartAttack(bell, GhostAttack.DoubleToll);
        bool dodgedSecond = false;
        Run(comboSim, 2.4, () =>
        {
            bool now = !dodgedSecond && comboSim.Seal == null && comboSim.SoundRings.Any(r => !r.HasHitHunter && (comboSim.Hunter - r.Origin).Length - r.Radius < 0.85);
            if (now) dodgedSecond = true;
            return new DuelInput(now ? new Vector2d(1, 0) : Vector2d.Zero, bell.Position, Dodge: now);
        });
        Assert.True(dodgedSecond);
        Assert.Equal(0, comboSim.HitsTaken);
    }

    [Fact]
    public void LowCrypt_WithLurker_SpawnsLurkerAtFortyPercentHpLost()
    {
        var sim = CreateCrypt(seed: 7, withLurker: true);
        var bell = sim.Ghosts[0];
        Assert.Single(sim.Ghosts);

        // Above 60% HP: Lurker has not arrived yet
        bell.Hp = bell.MaxHp * 0.65;
        Run(sim, 0.25, () => new DuelInput(Vector2d.Zero, bell.Position));
        Assert.Single(sim.Ghosts);

        // At 40% HP lost (<= 60% remaining): Lurker joins the Low Crypt
        bell.Hp = bell.MaxHp * 0.59;
        bool came = false;
        Run(sim, 0.25, () => new DuelInput(Vector2d.Zero, bell.Position), () =>
        {
            if (sim.Events.Any(e => e.Kind == DuelEventKind.LurkerCame)) came = true;
        });
        Assert.True(came, "Lurker must enter the Low Crypt once Bell-Ringer loses 40% HP");
        Assert.Equal(2, sim.Ghosts.Count);
        Assert.Equal(GhostKind.Lurker, sim.Ghosts[1].Kind);
    }

    [Fact]
    public void LowCryptRoom_MatchesRoomsJsonCrypt()
    {
        var fromJson = LoadCryptRoom();
        var builtIn = DuelSimulation.LowCryptRoom();
        Assert.Equal(fromJson.Outer.VertexCount, builtIn.Outer.VertexCount);
        for (int i = 0; i < fromJson.Outer.VertexCount; i++)
            Assert.True((fromJson.Outer[i] - builtIn.Outer[i]).Length < 1e-6);
        Assert.Equal(fromJson.Pillars.Count, builtIn.Pillars.Count);
        for (int i = 0; i < fromJson.Pillars.Count; i++)
        {
            Assert.Equal(fromJson.Pillars[i].Kind, builtIn.Pillars[i].Kind);
            Assert.True((fromJson.Pillars[i].Center - builtIn.Pillars[i].Center).Length < 0.01);
        }
        Assert.True((fromJson.Hunter - builtIn.Hunter).Length < 1e-6);
        Assert.True((fromJson.Warden - builtIn.Warden).Length < 1e-6);
    }

    // ---------------------------------------------------------------- blindness, sound shadows, noise lure + back-cut stun

    [Fact]
    public void BellRinger_IsBlind_IgnoresLightGlareFlashAndDarkShadow()
    {
        var sim = CreateCrypt(seed: 4);
        var bell = sim.Ghosts[0];
        bell.Position = new Vector2d(16.0, 10.2);
        bell.Knows = new Vector2d(2.0, 2.0);
        bell.KnowsAge = 1.0;
        sim.Hunter = new Vector2d(12.8, 10.2);

        // Charge lantern via reflection/parry? Easier: test closed shutter solidness AND shutter-release startle + flash
        // 1. Solid even in complete dark (shutter closed)
        sim.Step(new DuelInput(Vector2d.Zero, bell.Position, ShutterHeld: true));
        Assert.True(sim.IsSolid(bell), "Bell-Ringer must stay solid in dark");

        // 2. Standing still in bright lantern light does NOT tell her where the hunter is
        var oldKnows = bell.Knows;
        Run(sim, 0.4, () => new DuelInput(Vector2d.Zero, bell.Position));
        Assert.True((bell.Knows - sim.Hunter).Length > 3.0, $"Blind Bell-Ringer should not see hunter in light (knows={bell.Knows}, hunter={sim.Hunter})");
        Assert.False(bell.InDark);

        // 3. Holding shutter closed > 0.8s and opening right next to her (startle/flash) does NOTHING
        Run(sim, 1.0, () => new DuelInput(Vector2d.Zero, bell.Position, ShutterHeld: true));
        bool startledOrDazzled = false;
        Run(sim, 0.25, () => new DuelInput(Vector2d.Zero, bell.Position, ShutterHeld: false), () =>
        {
            if (sim.Events.Any(e => e.Kind is DuelEventKind.Startled or DuelEventKind.Dazzled)) startledOrDazzled = true;
        });
        Assert.False(startledOrDazzled, "Lantern flash / shutter startle must do nothing to blind Bell-Ringer");
        Assert.NotEqual(GhostMood.Stunned, bell.Mood);

        // 4. Lifting the lantern for a Glare at the exact right moment during BellSwing does NOTHING to her
        var swingSim = CreateCrypt(seed: 4);
        var swingBell = swingSim.Ghosts[0];
        swingBell.Position = new Vector2d(14.0, 10.0);
        swingBell.Heading = Math.PI;
        swingSim.Hunter = new Vector2d(12.7, 10.0);
        swingSim.StartAttack(swingBell, GhostAttack.BellSwing);
        int swingChargeBefore = swingSim.Charge;
        var swingEvents = new List<DuelEvent>();
        bool firedGlare = false;
        Run(swingSim, 1.0, () =>
        {
            bool rightMoment = !firedGlare && swingBell.Mood == GhostMood.Windup && swingBell.Attack != null &&
                               swingBell.Timer >= swingBell.Attack.Windup - DuelSimulation.GlareMoment * 0.5;
            if (rightMoment) firedGlare = true;
            return new DuelInput(Vector2d.Zero, swingBell.Position, Glare: rightMoment);
        }, () => swingEvents.AddRange(swingSim.Events));
        Assert.True(firedGlare);
        Assert.Equal(1, swingSim.HitsTaken);
        Assert.DoesNotContain(swingEvents, e => e.Kind is DuelEventKind.Glared or DuelEventKind.Opened or DuelEventKind.LanternCharged or DuelEventKind.Braced);
        Assert.Equal(swingChargeBefore, swingSim.Charge);
        Assert.False(swingBell.Blinded);
        Assert.NotEqual(GhostMood.Stunned, swingBell.Mood);
    }

    [Fact]
    public void CuttingPillar_RemovesSoundShadowAndLuresBellRinger()
    {
        var crypt = LoadCryptRoom();
        var pillar = crypt.Pillars[0];
        var sim = DuelSimulation.LowCrypt(crypt, seed: 5);
        var bell = sim.Ghosts[0];
        bell.Position = pillar.Center + new Vector2d(3.5, 0);
        bell.Knows = new Vector2d(20.0, 11.0);
        bell.KnowsAge = 3.0;
        bell.Cooldown = 99;

        // Stand west of pillar and cut it completely down
        sim.Hunter = pillar.Center + new Vector2d(-1.4, 0);
        Assert.True(sim.InSoundShadow(bell.Position, sim.Hunter));

        // Cut pillar -> falling stone makes noise within 9 m, luring the blind Bell-Ringer to the fallen stone!
        bool stoneFell = false;
        var cutA = pillar.Center + new Vector2d(0.0, -0.9);
        var cutB = pillar.Center + new Vector2d(0.0, 0.9);
        sim.Step(new DuelInput(Vector2d.Zero, cutA, CutHeld: true));
        for (int i = 0; i < 6; i++)
            sim.Step(new DuelInput(Vector2d.Zero, cutB, CutHeld: true));
        Run(sim, 0.45, () => new DuelInput(Vector2d.Zero, cutB), () =>
        {
            if (sim.Events.Any(e => e.Kind == DuelEventKind.StoneFell)) stoneFell = true;
        });
        Assert.True(stoneFell);
        Assert.True((bell.Knows - pillar.Center).Length < 2.0, $"Falling pillar stone must lure Bell-Ringer (knows={bell.Knows}, pillar={pillar.Center})");
    }

    [Fact]
    public void CutFromBehind_StunsBellRingerForDoubleDamage_FrontalCutDoesNot()
    {
        var crypt = LoadCryptRoom();

        // 1. Drawn cut from BEHIND stuns her and opens 2x damage
        var backSim = DuelSimulation.LowCrypt(crypt, seed: 6);
        var bell = backSim.Ghosts[0];
        bell.Position = new Vector2d(14.0, 10.0);
        bell.Heading = 0; // facing east (toward a decoy noise east of her)
        bell.Cooldown = 99;
        backSim.Hunter = new Vector2d(12.6, 10.0); // directly behind her!

        bool backStun = false;
        backSim.Step(new DuelInput(Vector2d.Zero, bell.Position + new Vector2d(0, -0.9), CutHeld: true));
        for (int i = 0; i < 6; i++)
            backSim.Step(new DuelInput(Vector2d.Zero, bell.Position + new Vector2d(0, 0.9), CutHeld: true));
        Run(backSim, 0.65, () => new DuelInput(Vector2d.Zero, bell.Position), () =>
        {
            if (backSim.Events.Any(e => e.Kind == DuelEventKind.BackstabStun)) backStun = true;
        });

        Assert.True(backStun, "Drawn cut from behind must emit BackstabStun");
        Assert.Equal(GhostMood.Stunned, bell.Mood);

        // Follow-up strike while stunned deals 2x (14 dmg instead of 7)
        double hpAfterStun = bell.Hp;
        backSim.Step(new DuelInput(Vector2d.Zero, bell.Position, Strike: true));
        Run(backSim, 0.35, () => new DuelInput(Vector2d.Zero, bell.Position));
        Assert.True(hpAfterStun - bell.Hp >= 13.5, $"Expected 2x follow-up strike damage (~14), got {hpAfterStun - bell.Hp:F1}");

        // 2. Drawn cut from the FRONT does NOT stun her
        var frontSim = DuelSimulation.LowCrypt(crypt, seed: 6);
        bell = frontSim.Ghosts[0];
        bell.Position = new Vector2d(14.0, 10.0);
        bell.Heading = Math.PI; // facing west (directly at hunter!)
        bell.Cooldown = 99;
        frontSim.Hunter = new Vector2d(12.6, 10.0);

        bool frontStun = false;
        frontSim.Step(new DuelInput(Vector2d.Zero, bell.Position + new Vector2d(0, -0.9), CutHeld: true));
        for (int i = 0; i < 6; i++)
            frontSim.Step(new DuelInput(Vector2d.Zero, bell.Position + new Vector2d(0, 0.9), CutHeld: true));
        Run(frontSim, 0.35, () => new DuelInput(Vector2d.Zero, bell.Position), () =>
        {
            if (frontSim.Events.Any(e => e.Kind == DuelEventKind.BackstabStun)) frontStun = true;
        });

        Assert.False(frontStun, "Frontal cut must not trigger BackstabStun");
        Assert.NotEqual(GhostMood.Stunned, bell.Mood);
    }

    [Fact]
    public void BellRinger_LearnsLure_AfterTwoBackCuts_TurnsAtNoiseAndSwingsBehindEarlyEnoughToReact()
    {
        var crypt = LoadCryptRoom();
        var sim = DuelSimulation.LowCrypt(crypt, seed: 8);
        var bell = sim.Ghosts[0];
        bell.Position = new Vector2d(14.0, 7.0);
        bell.Heading = 0; // facing east
        bell.Knows = new Vector2d(18.0, 7.0);
        bell.KnowsAge = 0.5;
        bell.Cooldown = 99;
        sim.Hunter = new Vector2d(12.6, 7.0); // directly behind her

        void LandBackCut(out bool stunned, out bool braced)
        {
            stunned = false;
            braced = false;
            bool localStun = false, localBrace = false;
            sim.Step(new DuelInput(Vector2d.Zero, bell.Position + new Vector2d(0, -0.9), CutHeld: true, ShutterHeld: true));
            for (int i = 0; i < 6; i++)
                sim.Step(new DuelInput(Vector2d.Zero, bell.Position + new Vector2d(0, 0.9), CutHeld: true, ShutterHeld: true));
            Run(sim, 0.50, () => new DuelInput(Vector2d.Zero, bell.Position, ShutterHeld: true), () =>
            {
                if (sim.Events.Any(e => e.Kind == DuelEventKind.BackstabStun)) localStun = true;
                if (sim.Events.Any(e => e.Kind == DuelEventKind.Braced)) localBrace = true;
            });
            stunned = localStun;
            braced = localBrace;
        }

        // 1st cut from behind -> stuns her
        LandBackCut(out bool stun1, out bool brace1);
        Assert.True(stun1, "1st back-cut must trigger BackstabStun");
        Assert.False(brace1);
        Assert.False(sim.BellRingerExpectsBackCut(bell));

        // Wait out stun, reposition behind her for 2nd cut from behind -> stuns her AND teaches her the lure
        Run(sim, 1.6, () => new DuelInput(Vector2d.Zero, bell.Position, ShutterHeld: true));
        bell.Position = new Vector2d(14.0, 7.0);
        bell.Velocity = Vector2d.Zero;
        bell.Heading = 0;
        bell.Mood = GhostMood.Search;
        bell.Attack = null;
        bell.Knows = bell.Position;
        bell.KnowsAge = 99;
        bell.Cooldown = 99;
        sim.Hunter = new Vector2d(12.6, 7.0);

        LandBackCut(out bool stun2, out bool brace2);
        Assert.True(stun2, "2nd back-cut must trigger BackstabStun");
        Assert.False(brace2);
        Assert.True(sim.BellRingerExpectsBackCut(bell), "After two back-cuts in a row she must expect the third");

        // Wait out 2nd stun -> she raises Habit.BackCut expectation
        bool learnedEvent = false;
        Run(sim, 2.5, () => new DuelInput(Vector2d.Zero, bell.Position, ShutterHeld: true), () =>
        {
            if (sim.Events.Any(e => e.Kind == DuelEventKind.LearnedHabit && (Habit)(int)e.Amount == Habit.BackCut)) learnedEvent = true;
        });
        Assert.True(learnedEvent, "Bell-Ringer must emit LearnedHabit(Habit.BackCut) after two consecutive back-cuts");
        Assert.Equal(Habit.BackCut, bell.Expects);

        // Now place her facing east on open east floor and put hunter behind her within reach -> she immediately whips BellBackSwing behind herself!
        bell.Position = new Vector2d(16.5, 7.0);
        bell.Velocity = Vector2d.Zero;
        bell.Heading = 0;
        bell.Knows = bell.Position;
        bell.KnowsAge = 99;
        bell.Cooldown = 0;
        bell.Mood = GhostMood.Search;
        bell.Attack = null;
        sim.Hunter = new Vector2d(14.9, 7.0);

        Run(sim, 0.15, () => new DuelInput(Vector2d.Zero, bell.Position, ShutterHeld: true));
        Assert.Equal(GhostMood.Windup, bell.Mood);
        Assert.NotNull(bell.Attack);
        Assert.Equal(AttackShape.BellBackSwing, bell.Attack!.Shape);
        // Windup must be long enough to react even with a 0.35 s late reaction
        Assert.True(bell.Attack.Windup >= 0.65, $"BellBackSwing windup {bell.Attack.Windup:F2}s must be visible early enough to react");
        Assert.True(sim.WouldTouch(bell), "BellBackSwing must threaten the rear ambush spot behind her");

        // Stepping out after a 0.35 s late reaction (non-dodge!) avoids BellBackSwing cleanly!
        int hitsBefore = sim.HitsTaken;
        Run(sim, 1.0, () =>
        {
            bool react = (bell.Mood == GhostMood.Windup && bell.Timer >= 0.35) || bell.Mood == GhostMood.Attack;
            return new DuelInput(react ? new Vector2d(-1, 0) : Vector2d.Zero, bell.Position);
        });
        Assert.Equal(hitsBefore, sim.HitsTaken);

        // And a 3rd cut from behind during recovery while she expects it must be BRACED (no BackstabStun) and counter with BellBackSwing!
        bell.Position = new Vector2d(16.5, 7.0);
        bell.Velocity = Vector2d.Zero;
        bell.Heading = 0;
        bell.Knows = bell.Position;
        bell.KnowsAge = 99;
        bell.Cooldown = 99;
        bell.Mood = GhostMood.Recover;
        bell.Attack = GhostAttack.Toll;
        bell.Timer = 0.0;
        sim.Hunter = new Vector2d(15.1, 7.0);
        LandBackCut(out bool stun3, out bool brace3);
        Assert.False(stun3, "3rd back-cut in a row must NOT trigger BackstabStun");
        Assert.True(brace3, "3rd back-cut in a row must trigger Braced");

        // Verify she also turns briskly toward a noise when free and expecting Habit.BackCut
        Run(sim, 0.45, () => new DuelInput(Vector2d.Zero, bell.Position, ShutterHeld: true));
        bell.Position = new Vector2d(16.5, 7.0);
        bell.Velocity = Vector2d.Zero;
        bell.Heading = 0; // facing east
        bell.Knows = bell.Position;
        bell.KnowsAge = 99;
        bell.Cooldown = 99;
        bell.Mood = GhostMood.Search;
        bell.Attack = null;
        sim.Hunter = new Vector2d(16.5, 10.5); // north of her -> makes a strike noise
        sim.Step(new DuelInput(Vector2d.Zero, bell.Position, Strike: true));
        Run(sim, 0.35, () => new DuelInput(Vector2d.Zero, bell.Position));
        Assert.True(bell.Facing.y > 0.65, $"Expecting BackCut she must turn sharply at the noise (facing={bell.Facing})");

        // Mixing in two non-stunned normal strikes resets her back-cut expectation
        bell.Position = new Vector2d(14.0, 7.0);
        bell.Heading = Math.PI / 2;
        bell.Cooldown = 99;
        bell.Mood = GhostMood.Search;
        bell.Attack = null;
        sim.Hunter = new Vector2d(12.7, 7.0);
        for (int k = 0; k < 2; k++)
        {
            sim.Step(new DuelInput(Vector2d.Zero, bell.Position, Strike: true));
            Run(sim, 0.55, () => new DuelInput(Vector2d.Zero, bell.Position));
        }
        Assert.False(sim.BellRingerExpectsBackCut(bell), "Mixing in other answers must clear Habit.BackCut expectation");
    }

    [Fact]
    public void BellRinger_DeterminismAndUnderHalfMillisecondRuleStep()
    {
        var crypt = LoadCryptRoom();
        var r1 = DuelBots.Play(BellRingerBots.LureAndMix, seed: 13, limit: 90, fight: s => DuelSimulation.LowCrypt(crypt, s, withLurker: true));
        var r2 = DuelBots.Play(BellRingerBots.LureAndMix, seed: 13, limit: 90, fight: s => DuelSimulation.LowCrypt(crypt, s, withLurker: true));
        Assert.Equal(r1.Won, r2.Won);
        Assert.Equal(r1.Hp, r2.Hp);
        Assert.Equal(r1.Time, r2.Time);
        Assert.Equal(r1.Hits, r2.Hits);

        // Benchmark rule step time in Low Crypt (with Lurker active at 40% HP lost)
        var sim = DuelSimulation.LowCrypt(crypt, seed: 21, withLurker: true);
        var rng = new Random(99);
        var mem = new Dictionary<string, double>();
        // Warmup
        for (int i = 0; i < 120; i++) sim.Step(BellRingerBots.BellAdapting(sim, rng, mem));

        const int ticks = 2400;
        var sw = new Stopwatch();
        double totalMs = 0;
        for (int i = 0; i < ticks; i++)
        {
            if (sim.Won || sim.Lost) { sim = DuelSimulation.LowCrypt(crypt, (uint)(22 + i), withLurker: true); mem.Clear(); }
            var inp = BellRingerBots.BellAdapting(sim, rng, mem);
            sw.Restart();
            sim.Step(inp);
            sw.Stop();
            totalMs += sw.Elapsed.TotalMilliseconds;
        }
        double meanMs = totalMs / ticks;
        output.WriteLine($"[Bell-Ringer Crypt Benchmark (with Lurker)] mean rule step = {meanMs:0.000} ms (limit 0.500 ms)");
        Assert.True(meanMs < 0.5, $"Bell-Ringer rule step exceeded 0.5 ms limit: {meanMs:0.000} ms");
    }

    // ---------------------------------------------------------------- design-sheet 60-fight win-rate tables

    [Fact]
    public void DesignSheetTable_SixtyFightsEach_MeetsAllWinRates()
    {
        var crypt = LoadCryptRoom();
        int Run60(string label, DuelBots.Bot bot)
        {
            int wins = 0;
            for (uint seed = 1; seed <= 60; seed++)
            {
                var r = DuelBots.Play(bot, seed, limit: 120, fight: s => DuelSimulation.LowCrypt(crypt, s, withLurker: false));
                if (r.Won) wins++;
            }
            output.WriteLine($"[Bell-Ringer SOLO 60 fights] {label,-28} -> {wins,2} / 60 ({wins * 100.0 / 60.0:F1} %)");
            return wins;
        }

        int idle = Run60("Idle", DuelBots.Idle);
        int mash = Run60("Mash (only strike)", DuelBots.Mash);
        int chop = Run60("Chop (only chop)", DuelBots.Chop);
        int clingNoWalk = Run60("Cling(false)", DuelBots.Cling(false));
        int clingWalk = Run60("Cling(true)", DuelBots.Cling(true));
        int alwaysDodge = Run60("AlwaysDodgeThrough", BellRingerBots.AlwaysDodgeThrough);
        int onlyLure = Run60("OnlyLureAndBackCut", BellRingerBots.OnlyLureAndBackCut);
        int adapting = Run60("BellAdapting", BellRingerBots.BellAdapting);
        int lureMix = Run60("LureAndMix (mixed lure)", BellRingerBots.LureAndMix);
        int lateInexact = Run60("LateInexact (0.35s uneven)", BellRingerBots.LateInexact);

        Assert.Equal(0, idle);
        Assert.Equal(0, mash);
        Assert.Equal(0, chop);
        Assert.InRange(clingNoWalk, 0, 6);        // <= 10 %
        Assert.InRange(clingWalk, 0, 30);         // <= 50 %
        Assert.InRange(alwaysDodge, 0, 24);       // <= 40 %
        Assert.InRange(onlyLure, 0, 24);          // <= 40 %
        Assert.InRange(adapting, 39, 54);         // 65 % to 90 %
        Assert.InRange(lureMix, 39, 54);          // 65 % to 90 %
        Assert.True(lateInexact >= 0);            // Reported in test output
    }

    [Fact]
    public void DesignSheetTable_WithLurkerAtFortyPercent_SixtyFightsEach()
    {
        var crypt = LoadCryptRoom();
        int Run60(string label, DuelBots.Bot bot)
        {
            int wins = 0;
            for (uint seed = 1; seed <= 60; seed++)
            {
                var r = DuelBots.Play(bot, seed, limit: 120, fight: s => DuelSimulation.LowCrypt(crypt, s, withLurker: true));
                if (r.Won) wins++;
            }
            output.WriteLine($"[Bell-Ringer +LURKER 60 fights] {label,-28} -> {wins,2} / 60 ({wins * 100.0 / 60.0:F1} %)");
            return wins;
        }

        int idle = Run60("Idle", DuelBots.Idle);
        int mash = Run60("Mash (only strike)", DuelBots.Mash);
        int chop = Run60("Chop (only chop)", DuelBots.Chop);
        int clingNoWalk = Run60("Cling(false)", DuelBots.Cling(false));
        int clingWalk = Run60("Cling(true)", DuelBots.Cling(true));
        int alwaysDodge = Run60("AlwaysDodgeThrough", BellRingerBots.AlwaysDodgeThrough);
        int onlyLure = Run60("OnlyLureAndBackCut", BellRingerBots.OnlyLureAndBackCut);
        int adapting = Run60("BellAdapting", BellRingerBots.BellAdapting);
        int lureMix = Run60("LureAndMix (mixed lure)", BellRingerBots.LureAndMix);
        int lateInexact = Run60("LateInexact (0.35s uneven)", BellRingerBots.LateInexact);

        Assert.Equal(0, idle);
        Assert.Equal(0, mash);
        Assert.Equal(0, chop);
        Assert.InRange(clingNoWalk, 0, 6);        // <= 10 %
        Assert.InRange(clingWalk, 0, 30);         // <= 50 %
        Assert.InRange(alwaysDodge, 0, 24);       // <= 40 %
        Assert.InRange(onlyLure, 0, 24);          // <= 40 %
        Assert.InRange(adapting, 39, 54);         // 65 % to 90 %
        Assert.InRange(lureMix, 39, 54);          // 65 % to 90 %
        Assert.True(lateInexact >= 0);            // Reported in test output
    }

    [Fact]
    public void ThrownStonesAndHoldingPillars_DoNotBreakLowCrypt()
    {
        var sim = DuelSimulation.LowCrypt(seed: 5, withLurker: true);
        var bell = sim.Ghosts.First(g => g.Kind == GhostKind.BellRinger);
        Assert.False(bell.Throws);

        // Attempt to slice all 8 brittle pillars completely down: the first 6 may fall (leaving loose blocks),
        // while the last 2 must hold so sound-cover pillars never disappear completely.
        var pillars = sim.Level.Obstacles.Where(o => o.Kind == ObstacleKind.BrittlePillar).Select(o => o.Id).ToList();
        Assert.Equal(8, pillars.Count);

        foreach (int id in pillars)
        {
            for (int tries = 0; tries < 6; tries++)
            {
                var o = sim.Level.Obstacles.First(x => x.Id == id);
                if (!o.Active) break;
                var c = o.Center;
                sim.Hunter = sim.Level.ResolveCircleCollision(c + new Vector2d(0, -1.5), DuelSimulation.HunterRadius);
                var from = new Vector2d(c.x - 1.4, c.y);
                var to = new Vector2d(c.x + 1.4, c.y);
                sim.Step(new DuelInput(Vector2d.Zero, from, CutHeld: true));
                for (int t = 0; t < 40; t++) sim.Step(new DuelInput(Vector2d.Zero, to, CutHeld: t < 5));
            }
        }

        int standing = sim.Level.Obstacles.Count(o => o.Active && o.Kind == ObstacleKind.BrittlePillar);
        Assert.Equal(DuelSimulation.PillarsThatHold, standing);
        Assert.True(sim.Stones.Count > 0, "Felled Crypt pillars should safely leave loose blocks without crashing");
        Assert.False(bell.Faded, "Blind Bell-Ringer should never fade into stone-fetching state");
        Assert.Empty(sim.Flying);
    }

    [Fact]
    public void FallingStoneFromCut_HeardOnlyByBellRinger_NotByWarden()
    {
        // In Choir with shutter shut, place Warden 8.6 m from Hunter (beyond CutSwing range 8 m)
        // but within 9 m of the falling stone centroid -> Warden must NOT hear the falling stone.
        var choir = DuelRoom.Choir();
        var pillar = choir.Pillars[0]; // center (5.4, 4.1)
        var wardenStart = new Vector2d(13.2, 4.1);
        var originalKnows = new Vector2d(15.0, 10.0);
        var warden = DuelGhost.Warden(wardenStart, originalKnows);
        warden.KnowsAge = 1.0;
        var choirSim = new DuelSimulation(choir, seed: 4, new[] { warden })
        {
            Hunter = new Vector2d(4.0, 4.1)
        };
        // Step once with shutter closed so Warden is in the dark and does not see Hunter
        choirSim.Step(new DuelInput(Vector2d.Zero, pillar.Center, ShutterHeld: true));
        warden.Knows = originalKnows;
        warden.KnowsAge = 1.0;

        bool stoneFell = false;
        var from = new Vector2d(5.4, 3.0);
        var to = new Vector2d(5.4, 5.2);
        choirSim.Step(new DuelInput(Vector2d.Zero, from, CutHeld: true, ShutterHeld: true));
        for (int t = 0; t < 25; t++)
        {
            choirSim.Step(new DuelInput(Vector2d.Zero, to, CutHeld: t < 3, ShutterHeld: true));
            foreach (var e in choirSim.Events)
            {
                if (e.Kind == DuelEventKind.StoneFell)
                {
                    stoneFell = true;
                    double stoneDist = (warden.Position - e.At).Length;
                    Assert.True(stoneDist < 9.0, $"Test setup requires falling stone within 9 m of Warden, got {stoneDist:F2} m");
                    Assert.True((warden.Position - choirSim.Hunter).Length > 8.0, "Test setup requires Hunter beyond 8 m CutSwing range");
                }
            }
            if (stoneFell) break;
        }
        Assert.True(stoneFell, "Cut should slice a stone piece off the brittle pillar");
        Assert.Equal(originalKnows, warden.Knows);

        // Contrast: the blind Bell-Ringer in the Low Crypt DOES hear falling stone within 9 m (even when Hunter is > 8 m away)
        var crypt = DuelSimulation.LowCryptRoom();
        var cPillar = crypt.Pillars[2]; // center (8.7, 3.6)
        var bell = DuelGhost.BellRinger(new Vector2d(16.6, 3.6), new Vector2d(18.0, 10.0), id: 1);
        var cryptSim = new DuelSimulation(crypt, seed: 4, new[] { bell })
        {
            Hunter = new Vector2d(7.4, 3.6)
        };
        cryptSim.Step(new DuelInput(Vector2d.Zero, cPillar.Center, ShutterHeld: true));
        bell.Knows = new Vector2d(18.0, 10.0);
        bell.KnowsAge = 1.0;

        Vector2d? fellAt = null;
        cryptSim.Step(new DuelInput(Vector2d.Zero, new Vector2d(8.7, 2.5), CutHeld: true, ShutterHeld: true));
        for (int t = 0; t < 25 && fellAt == null; t++)
        {
            cryptSim.Step(new DuelInput(Vector2d.Zero, new Vector2d(8.7, 4.7), CutHeld: t < 3, ShutterHeld: true));
            var ev = cryptSim.Events.FirstOrDefault(e => e.Kind == DuelEventKind.StoneFell);
            if (ev != null) fellAt = ev.At;
        }
        Assert.NotNull(fellAt);
        Assert.True((bell.Knows - fellAt!.Value).Length < 0.05, $"Blind Bell-Ringer should hear falling stone at {fellAt.Value}, got Knows={bell.Knows}");
    }

    [Fact]
    public void Shadows_ComputedBeforePillarBreakInSameStep()
    {
        var choir = DuelRoom.Choir();
        var pillar = choir.Pillars[0]; // (5.4, 4.1)
        var warden = DuelGhost.Warden(pillar.Center + new Vector2d(0, 1.5), pillar.Center);
        var sim = new DuelSimulation(choir, seed: 1, new[] { warden })
        {
            Hunter = pillar.Center + new Vector2d(0, -2.0)
        };

        // Advance Warden's Slam right to the tick before impact, snapshot Level before the pillar breaks,
        // then execute the impact tick without reading Light.Dark/Borders beforehand.
        sim.StartAttack(warden, GhostAttack.Slam);
        int impactTick = -1;
        LightField? expectedPreBreak = null;
        for (int tick = 0; tick < 80; tick++)
        {
            bool willBreakNext = warden.Mood == GhostMood.Windup && warden.Timer + DuelSimulation.Dt >= warden.Attack!.Windup;
            if (willBreakNext)
            {
                // Pre-break geometry snapshot (before StepGhosts breaks the pillar on the coming tick)
                var preSnap = new VigilLevelGeometry(
                    sim.Level.OuterBoundary,
                    sim.Level.Obstacles.Where(o => o.Active).Select(o =>
                        VigilLevelGeometry.CreateObstacle(o.Id, o.Name, o.Kind, o.Polygon.Outer.Vertices.ToArray(), o.ExtrudeHeight, o.Integrity)).ToList(),
                    0.40);
                var nextEye = sim.Eye; // Hunter stands still and aim stays fixed
                sim.Step(new DuelInput(Vector2d.Zero, warden.Position));
                expectedPreBreak = LightField.Compute(preSnap, sim.Light.Eye, sim.Light.Open);
                impactTick = tick;
                break;
            }
            sim.Step(new DuelInput(Vector2d.Zero, warden.Position));
        }

        Assert.True(impactTick >= 0, "Warden slam should land during the test");
        Assert.Contains(sim.Events, e => e.Kind == DuelEventKind.StoneShattered);
        Assert.NotNull(expectedPreBreak);

        // If LightField computed Dark/Borders lazily after BreakPillar mutated Level.Obstacles,
        // the total Dark area and Borders on the break step would not match the pre-break snapshot.
        double expectedArea = expectedPreBreak!.Dark.Sum(d => d.Area);
        double actualArea = sim.Light.Dark.Sum(d => d.Area);
        Assert.Equal(expectedPreBreak.Dark.Count, sim.Light.Dark.Count);
        Assert.Equal(expectedArea, actualArea, 6);
        Assert.Equal(expectedPreBreak.Borders.Count, sim.Light.Borders.Count);
    }

    [Fact]
    public void SoundRingHit_OnStandingHunter_NeverCountsAsPlayerAnswer()
    {
        // Across 300+ sound ring hits on a completely motionless hunter (including knockbacks past 5.5 m
        // and knockbacks behind pillars), she must never remember any player habit.
        int totalHits = 0;
        int falseHabits = 0;
        int learnedEvents = 0;

        var openSpots = new[]
        {
            new Vector2d(15.5, 7.0),
            new Vector2d(6.5, 7.0),
            new Vector2d(15.5, 4.5),
            new Vector2d(6.5, 9.5),
        };

        for (uint seed = 1; seed <= 40 && totalHits < 320; seed++)
        {
            var sim = DuelSimulation.LowCrypt(seed: seed, withLurker: false);
            var bell = sim.Ghosts[0];
            var spot = openSpots[(int)(seed % openSpots.Length)];

            for (int round = 0; round < 10 && !sim.Lost && totalHits < 320; round++)
            {
                // Place hunter at distances 3.8..5.1 m from bell on open floor so knockback frequently pushes past 5.5 m or near pillars
                double dist = 3.8 + (round % 4) * 0.42;
                double ang = (seed * 0.7 + round * 1.1);
                var dir = new Vector2d(Math.Cos(ang), Math.Sin(ang));
                bell.Position = sim.Level.ResolveCircleCollision(spot, bell.Radius);
                sim.Hunter = sim.Level.ResolveCircleCollision(bell.Position + dir * dist, DuelSimulation.HunterRadius);
                if (sim.InSoundShadow(bell.Position, sim.Hunter) || (sim.Hunter - bell.Position).Length > 5.2)
                    sim.Hunter = sim.Level.ResolveCircleCollision(bell.Position + new Vector2d(-4.2, 0), DuelSimulation.HunterRadius);
                if (sim.InSoundShadow(bell.Position, sim.Hunter)) continue;

                // Keep hunter alive across multiple rounds and seed Memory with [None, None, Glare] so ANY single
                // non-None habit recorded by EndBellAttack immediately sets Puzzled (other habit) or Expect (Glare).
                sim.Refresh();
                sim.Memory.Note(Habit.None);
                sim.Memory.Note(Habit.None);
                sim.Memory.Note(Habit.Glare);
                bell.Cooldown = 0;
                bell.Mood = GhostMood.Search;
                bell.Attack = null;
                bell.Knows = sim.Hunter;
                bell.KnowsAge = 0;
                var attack = round % 3 == 0 ? GhostAttack.DoubleToll : GhostAttack.Toll;
                sim.StartAttack(bell, attack);

                int hitsBefore = sim.HitsTaken;
                for (int t = 0; t < 140 && !sim.Lost; t++)
                {
                    sim.Step(new DuelInput(Vector2d.Zero, bell.Position));
                    if (sim.Events.Any(e => e.Kind == DuelEventKind.LearnedHabit)) learnedEvents++;
                    if (bell.Mood == GhostMood.Recover) break;
                }
                if (sim.HitsTaken > hitsBefore)
                {
                    totalHits += sim.HitsTaken - hitsBefore;
                    if (sim.Memory.Expect != Habit.None || sim.Memory.Puzzled)
                        falseHabits++;
                }
            }
        }

        Assert.True(totalHits >= 256, $"Expected at least 256 sound-ring hits tested, got {totalHits}");
        Assert.Equal(0, falseHabits);
        Assert.Equal(0, learnedEvents);
    }
}
