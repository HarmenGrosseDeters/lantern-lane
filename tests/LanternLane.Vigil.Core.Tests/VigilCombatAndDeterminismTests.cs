using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.World;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilCombatAndDeterminismTests
{
    [Fact]
    public void Simulation_IsBitForBitDeterministicAcross600Ticks()
    {
        var simA = new VigilSimulation(ChapelLayout.BuildFullChapel());
        var simB = new VigilSimulation(ChapelLayout.BuildFullChapel());

        for (int tick = 0; tick < 600; tick++)
        {
            var inp = new VigilInput(
                Move: tick < 240 ? new Vector2d(0.65, 0.75).Normalized : new Vector2d(0.2, 0.9).Normalized,
                AimDir: new Vector2d(Math.Cos(tick * 0.03), Math.Sin(tick * 0.03)),
                LightAttackPressed: tick == 80 || tick == 310,
                HeavyAttackPressed: tick == 160,
                ParryPressed: tick == 220,
                DodgePressed: tick == 270,
                UseTrapPressed: tick == 120,
                LanternFlashPressed: tick == 360);

            simA.Step(inp);
            simB.Step(inp);
        }

        Assert.Equal(simA.Player.Position.x, simB.Player.Position.x);
        Assert.Equal(simA.Player.Position.y, simB.Player.Position.y);
        Assert.Equal(simA.Player.Hp, simB.Player.Hp);
        Assert.Equal(simA.Player.Posture, simB.Player.Posture);
        Assert.Equal(simA.Player.Rig.BladeTip.x, simB.Player.Rig.BladeTip.x);
        Assert.Equal(simA.Player.Rig.LanternWorldPos.y, simB.Player.Rig.LanternWorldPos.y);
        Assert.Equal(simA.Shards.Count, simB.Shards.Count);
        Assert.Equal(simA.Ghosts.Count, simB.Ghosts.Count);
        for (int i = 0; i < simA.Ghosts.Count; i++)
        {
            Assert.Equal(simA.Ghosts[i].Position.x, simB.Ghosts[i].Position.x);
            Assert.Equal(simA.Ghosts[i].Position.y, simB.Ghosts[i].Position.y);
            Assert.Equal(simA.Ghosts[i].Hp, simB.Ghosts[i].Hp);
        }
    }

    [Fact]
    public void EtherealGhostResistsBlade_ManifestedGhostTakesFullDamage()
    {
        var sim = new VigilSimulation(ChapelLayout.BuildCombatTestArena());
        var ghost = sim.Ghosts[0];
        // Position player facing right, ghost right in melee range, unmanifested
        sim.Player.Position = new Vector2d(14.5, 11.5);
        sim.Player.AimDir = new Vector2d(1, 0);
        ghost.Position = new Vector2d(16.0, 11.5);
        ghost.ManifestMeter = 0.0;
        ghost.ManifestHoldTimer = 0.0;
        ghost.HasArmorShell = false;

        int hpStart = ghost.Hp;
        bool sawEtherealResist = false;
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), LightAttackPressed: true));
        for (int i = 0; i < 14; i++)
        {
            sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
            if (sim.FrameEvents.Any(e => e.Kind == VigilEventKind.HitEtherealResisted))
                sawEtherealResist = true;
        }
        int etherealDamage = hpStart - ghost.Hp;
        Assert.True(sawEtherealResist, "Expected HitEtherealResisted event on ethereal ghost");
        Assert.InRange(etherealDamage, 1, 6);

        // Wait for recovery, re-align at identical 1.5m melee distance, manifest ghost, and strike again -> full damage!
        for (int i = 0; i < 35; i++) sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        sim.Player.Action = PlayerActionState.Free;
        sim.Player.Position = new Vector2d(14.5, 11.5);
        ghost.Position = new Vector2d(16.0, 11.5);
        ghost.State = GhostAiState.Recovery;
        ghost.StateTimer = 0.0;
        ghost.ForceManifest(5.0);
        int hpManifestedBefore = ghost.Hp;
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), LightAttackPressed: true));
        for (int i = 0; i < 16; i++) sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        int manifestedDamage = hpManifestedBefore - ghost.Hp;

        Assert.True(manifestedDamage >= 14, $"Expected full manifested damage (>=14), got {manifestedDamage}");
        Assert.True(manifestedDamage > etherealDamage * 2);
    }

    [Fact]
    public void PerfectParry_ZeroDamage_ManifestsGhost_AndEnablesVoronoiArmorBreakRiposte()
    {
        var sim = new VigilSimulation(ChapelLayout.BuildCombatTestArena());
        var warden = sim.Ghosts[0];
        sim.Player.Position = new Vector2d(15.0, 11.5);
        sim.Player.AimDir = new Vector2d(1, 0);
        sim.Player.OilCharges = 2;
        sim.Player.CollectRelic(RelicKind.ShatterGuardCrest); // Perfect parry shatters armor + bonus posture!

        warden.Position = new Vector2d(16.7, 11.5);
        warden.FacingDir = new Vector2d(-1, 0);
        warden.State = GhostAiState.ActiveStrike;
        warden.StateTimer = 0.02;
        warden.CurrentAttack = warden.PickNextAttack(1.7);
        warden.ManifestMeter = 0.0;
        warden.ManifestHoldTimer = 0.0;
        Assert.True(warden.HasArmorShell);

        int hpBefore = sim.Player.Hp;

        // Trigger Parry right as strike connects -> Perfect Parry!
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), ParryPressed: true));
        bool sawParry = sim.FrameEvents.Any(e => e.Kind == VigilEventKind.PerfectParry);
        bool sawArmorShatter = sim.FrameEvents.Any(e => e.Kind == VigilEventKind.ArmorShattered);
        for (int i = 0; i < 6 && !sawParry; i++)
        {
            sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
            sawParry |= sim.FrameEvents.Any(e => e.Kind == VigilEventKind.PerfectParry);
            sawArmorShatter |= sim.FrameEvents.Any(e => e.Kind == VigilEventKind.ArmorShattered);
        }

        Assert.True(sawParry, "Expected PerfectParry event");
        Assert.True(sawArmorShatter, "Expected ShatterGuardCrest to Voronoi-shatter armor shell");
        Assert.Equal(hpBefore, sim.Player.Hp); // 0 damage on perfect parry!
        Assert.True(warden.IsManifested);
        Assert.False(warden.HasArmorShell);
        Assert.NotEmpty(sim.Shards);
        Assert.Equal(3, sim.Player.OilCharges); // +1 oil restored!
        Assert.Equal(GhostAiState.Staggered, warden.State);

        // Clear hitstop + parry recoil, then Light Attack automatically executes Riposte!
        for (int i = 0; i < 16; i++) sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        int wardenHpBeforeRiposte = warden.Hp;
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), LightAttackPressed: true));
        bool sawRiposte = sim.FrameEvents.Any(e => e.Kind == VigilEventKind.RiposteStrike);
        for (int i = 0; i < 15; i++) sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));

        Assert.True(sawRiposte, "Expected automatic Riposte on staggered ghost");
        Assert.True(wardenHpBeforeRiposte - warden.Hp >= 50, "Expected heavy Riposte damage");
    }

    [Fact]
    public void PartialDeflect_And_GenerousDifficultyPresetExtendParryWindow()
    {
        // At 205ms into a parry: Standard (170ms window + 75ms partial) => PartialDeflect; Generous (240ms) => PerfectParry!
        var simStd = new VigilSimulation(ChapelLayout.BuildCombatTestArena()) { Difficulty = DifficultyPreset.Standard };
        var simGen = new VigilSimulation(ChapelLayout.BuildCombatTestArena()) { Difficulty = DifficultyPreset.Generous };

        simStd.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), ParryPressed: true));
        simGen.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), ParryPressed: true));
        for (int i = 0; i < 12; i++) // 12 * 16.67ms = 200ms elapsed
        {
            simStd.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
            simGen.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        }

        var attackerPos = simStd.Player.Position + new Vector2d(1.5, 0.0);
        Assert.Equal(ParryOutcome.PartialDeflect, simStd.Player.EvaluateParryAgainstIncoming(attackerPos));
        Assert.Equal(ParryOutcome.PerfectParry, simGen.Player.EvaluateParryAgainstIncoming(attackerPos));
    }

    [Fact]
    public void DodgeIFrames_And_NearMissWithSaltStepCharm_DropSaltSeal()
    {
        var sim = new VigilSimulation(ChapelLayout.BuildCombatTestArena());
        sim.Player.CollectRelic(RelicKind.SaltStepCharm);
        sim.Player.Position = new Vector2d(15.2, 11.5);
        sim.Player.AimDir = new Vector2d(1, 0);
        sim.Player.OilCharges = 1;

        var warden = sim.Ghosts[0];
        warden.Position = new Vector2d(16.8, 11.5);
        warden.FacingDir = new Vector2d(-1, 0);
        warden.State = GhostAiState.ActiveStrike;
        warden.StateTimer = 0.02;
        warden.CurrentAttack = warden.PickNextAttack(1.6);

        int hpBefore = sim.Player.Hp;
        sim.Step(new VigilInput(new Vector2d(0, 1), new Vector2d(1, 0), DodgePressed: true));
        bool sawNearMiss = sim.FrameEvents.Any(e => e.Kind == VigilEventKind.NearMissDodge);
        for (int i = 0; i < 6; i++)
        {
            sim.Step(new VigilInput(new Vector2d(0, 1), new Vector2d(1, 0)));
            sawNearMiss |= sim.FrameEvents.Any(e => e.Kind == VigilEventKind.NearMissDodge);
        }

        Assert.Equal(hpBefore, sim.Player.Hp);
        Assert.True(sawNearMiss, "Expected NearMissDodge reward");
        Assert.Equal(2, sim.Player.OilCharges);
        Assert.NotEmpty(sim.SaltSeals);
    }

    [Fact]
    public void HeavyAttack_ShattersBrittlePillar_AndTrapsAndShrineWorkEndToEnd()
    {
        var sim = new VigilSimulation(ChapelLayout.BuildFullChapel());
        var gravestone = sim.Level.Obstacles.Single(o => o.Id == 200);
        sim.Player.Position = gravestone.Center + new Vector2d(-1.7, 0.0);
        sim.Player.AimDir = new Vector2d(1, 0);

        int verBefore = sim.Level.RebuildVersion;
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), HeavyAttackPressed: true));
        bool shattered = false;
        for (int i = 0; i < 52; i++)
        {
            sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
            shattered |= sim.FrameEvents.Any(e => e.Kind == VigilEventKind.PillarShattered);
        }

        Assert.True(shattered, "Expected Heavy Attack to shatter Courtyard brittle gravestone");
        Assert.False(gravestone.Active);
        Assert.Equal(verBefore + 1, sim.Level.RebuildVersion);
        Assert.NotEmpty(sim.Shards);

        // Unlock Anchor Trap + AnchorConduit relic, deploy trap, spring on Stalker
        sim.Player.UnlockTrap(TrapKind.AnchorTrap);
        sim.Player.CollectRelic(RelicKind.AnchorConduit);
        sim.Player.SelectedTrap = TrapKind.AnchorTrap;
        var stalker = sim.Ghosts.First(g => g.Archetype == GhostArchetype.LanternStalker);
        sim.Player.Position = stalker.Position + new Vector2d(-1.6, 0.0);
        sim.Player.AimDir = new Vector2d(1, 0);

        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), UseTrapPressed: true));
        Assert.Single(sim.AnchorTraps);

        bool sprung = sim.FrameEvents.Any(e => e.Kind == VigilEventKind.AnchorSprung);
        for (int i = 0; i < 15 && !sprung; i++)
        {
            sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
            sprung |= sim.FrameEvents.Any(e => e.Kind == VigilEventKind.AnchorSprung);
        }
        Assert.True(sprung, "Expected Iron Anchor Trap to tether Lantern Stalker");
        Assert.Equal(stalker.Id, sim.AnchorTraps[0].TetheredGhostId);
        Assert.True(stalker.IsManifested);

        // Rest at Courtyard Shrine -> refills HP, Oil, and Trap charges completely!
        sim.Player.Hp = 40;
        sim.Player.OilCharges = 0;
        sim.Player.Position = sim.Shrines[0].Position + new Vector2d(-0.8, 0.0);
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), InteractPressed: true));
        Assert.Equal(sim.Player.MaxHp, sim.Player.Hp);
        Assert.Equal(sim.Player.MaxOilCharges, sim.Player.OilCharges);
        Assert.Equal(sim.Player.MaxTrapCharges[TrapKind.AnchorTrap], sim.Player.TrapCharges[TrapKind.AnchorTrap]);
    }

    [Fact]
    public void BellLure_DrawsGhostViaNavMeshPath2d_AndHitstopPreservesBufferedInput()
    {
        var sim = new VigilSimulation(ChapelLayout.BuildCombatTestArena());
        sim.Player.UnlockTrap(TrapKind.BellLure);
        sim.Player.SelectedTrap = TrapKind.BellLure;
        var warden = sim.Ghosts[0];
        sim.Player.Position = new Vector2d(10.0, 12.0);
        sim.Player.AimDir = new Vector2d(1, 0);

        double distBefore = (warden.Position - new Vector2d(11.45, 12.0)).Length;
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), UseTrapPressed: true));
        Assert.Single(sim.BellLures);

        // Move player far away so Warden follows Bell Lure (not player aggro) via NavMeshPath2d!
        sim.Player.Position = new Vector2d(2.0, 2.0);
        for (int i = 0; i < 60; i++) sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));

        double distAfter = (warden.Position - sim.BellLures[0].Position).Length;
        Assert.True(distAfter < distBefore - 1.0, $"Expected Warden to move toward Bell Lure via NavMeshPath2d (before={distBefore:F2}, after={distAfter:F2})");

        // Verify Hitstop preserves a buffered Dodge press instead of dropping it
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), HeavyAttackPressed: true));
        // Shatter arena brittle pillar to trigger Hitstop, or directly test hitstop buffer after parry
        var arena2 = new VigilSimulation(ChapelLayout.BuildCombatTestArena());
        var p301 = arena2.Level.Obstacles.Single(o => o.Id == 301);
        arena2.Player.Position = p301.Center + new Vector2d(-1.7, 0.0);
        arena2.Player.AimDir = new Vector2d(1, 0);
        arena2.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), HeavyAttackPressed: true));
        for (int i = 0; i < 30 && arena2.HitstopTimer <= 0.0; i++)
            arena2.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.True(arena2.HitstopTimer > 0.0, "Expected pillar shatter to engage hitstop");
        arena2.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), DodgePressed: true));
        Assert.Equal(BufferedInputAction.Dodge, arena2.Player.BufferedAction);
    }

    [Fact]
    public void SextonBoss_EntersPhase2WithVoronoiMantleBurst_AndTriggersVictoryOnBanish()
    {
        var sim = new VigilSimulation(ChapelLayout.BuildFullChapel());
        var boss = sim.Ghosts.Single(g => g.Archetype == GhostArchetype.SextonBoss);

        sim.Player.Position = boss.Position + new Vector2d(-1.8, 0.0);
        sim.Player.AimDir = new Vector2d(1, 0);
        boss.ForceManifest(20.0);
        boss.Hp = (int)(boss.MaxHp * 0.56);

        bool sawPhase2 = false;
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), HeavyAttackPressed: true));
        for (int i = 0; i < 54; i++)
        {
            sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
            sawPhase2 |= sim.FrameEvents.Any(e => e.Kind == VigilEventKind.BossPhase2);
        }

        Assert.True(sawPhase2, "Expected Sexton Boss Phase 2 transition below 55% HP");
        Assert.True(boss.BossPhase2);
        Assert.False(boss.HasArmorShell);
        Assert.True(sim.MirrorPrisms.Count >= 3, "Expected Boss Phase 2 to summon 2 ethereal mirrors in addition to permanent mirror");
        Assert.NotEmpty(sim.Shards);

        // Finish off the boss -> Voronoi banishment + Victory!
        boss.Hp = 10;
        boss.State = GhostAiState.Recovery;
        boss.StateTimer = 0.0;
        boss.ForceManifest(10.0);
        sim.Player.Position = boss.Position + new Vector2d(-1.6, 0.0);
        sim.Player.Action = PlayerActionState.Free;
        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), LightAttackPressed: true));
        for (int i = 0; i < 20; i++) sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));

        Assert.False(boss.IsAlive);
        Assert.True(sim.VictoryAchieved);
    }

    [Fact]
    public void MirrorWraith_TeleportsWhenCornered_AndSaltSealBlocksTeleport()
    {
        var sim = new VigilSimulation(ChapelLayout.BuildFullChapel());
        var wraith = sim.Ghosts.First(g => g.Archetype == GhostArchetype.MirrorWraith);
        wraith.State = GhostAiState.Approach;
        wraith.TeleportCooldown = 0.0;

        // 1. Place Wraith inside a closed Salt Seal -> teleport attempt must be BLOCKED!
        var sealSegs = SaltSealGeometry.BuildRuneHexSegments(wraith.Position, 2.2);
        var cells = SaltSealGeometry.ExtractClosedSeals(sealSegs);
        sim.SaltSeals.Add(new SaltSealZone { Id = 777, Cell = cells[0], LifeRemaining = 10.0, MaxLife = 10.0 });
        var pinnedPos = wraith.Position;
        sim.Player.Position = wraith.Position + new Vector2d(-2.2, 0.0);

        bool sawBlocked = false;
        for (int i = 0; i < 6; i++)
        {
            sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
            sawBlocked |= sim.FrameEvents.Any(e => e.Kind == VigilEventKind.TeleportBlocked);
        }
        Assert.True(sawBlocked, "Expected Salt Seal to block MirrorWraith teleport");
        Assert.True((wraith.Position - pinnedPos).Length < 1.5);

        // 2. Clear Salt Seal and cooldown -> cornered Wraith now shadow-steps away leaving mirror shards!
        sim.SaltSeals.Clear();
        wraith.TeleportCooldown = 0.0;
        wraith.State = GhostAiState.Approach;
        sim.Player.Position = wraith.Position + new Vector2d(-2.2, 0.0);
        var beforeBlink = wraith.Position;

        bool sawTeleport = false;
        for (int i = 0; i < 6; i++)
        {
            sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
            sawTeleport |= sim.FrameEvents.Any(e => e.Kind == VigilEventKind.WraithTeleported);
        }
        Assert.True(sawTeleport, "Expected unwarded MirrorWraith to teleport when cornered");
        Assert.True((wraith.Position - beforeBlink).Length > 4.0);
        Assert.NotEmpty(sim.Shards);
    }

    [Fact]
    public void MirrorPrism_RotatesOnInteract_AndSaveGameRoundTripsProgression()
    {
        var sim = new VigilSimulation(ChapelLayout.BuildFullChapel());
        var mirror = sim.MirrorPrisms[0];
        var normalBefore = mirror.Normal;

        sim.Player.Position = mirror.Position + new Vector2d(-1.0, -1.0);
        Assert.NotNull(sim.GetNearbyInteractPrompt());

        sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), InteractPressed: true));
        Assert.Contains(sim.FrameEvents, e => e.Kind == VigilEventKind.MirrorRotated);
        Assert.True((mirror.Normal - normalBefore).Length > 0.35);

        // Progress chapel state (unlock trap, relic, shatter gravestone, open shortcut gate) -> Export -> Apply to fresh sim!
        sim.Player.UnlockTrap(TrapKind.MirrorPrism);
        sim.Player.CollectRelic(RelicKind.EchoLens);
        sim.Level.ShatterObstacle(200, new Vector2d(11.4, 4.2));
        sim.Level.OpenShortcutGate(ChapelLayout.ShortcutGateObstacleId);
        sim.Levers[0].Pulled = true;
        sim.Difficulty = DifficultyPreset.Generous;

        string json = sim.ExportSaveJson();
        var loaded = new VigilSimulation(ChapelLayout.BuildFullChapel());
        Assert.True(loaded.ApplySaveJson(json));

        Assert.Equal(DifficultyPreset.Generous, loaded.Difficulty);
        Assert.Contains(TrapKind.MirrorPrism, loaded.Player.UnlockedTraps);
        Assert.Contains(RelicKind.EchoLens, loaded.Player.EquippedRelics);
        Assert.False(loaded.Level.Obstacles.Single(o => o.Id == 200).Active);
        Assert.False(loaded.Level.Obstacles.Single(o => o.Id == ChapelLayout.ShortcutGateObstacleId).Active);
        Assert.True(loaded.Levers[0].Pulled);

        // Loaded NavMeshPath2d immediately reflects the saved open shortcut!
        var path = loaded.Level.FindNavPath(new Vector2d(7.5, 8.0), new Vector2d(20.5, 8.5));
        Assert.True(path.Ok && path.Length < 15.0);
    }

    [Fact]
    public void VoronoiShards_BounceOffChapelWallsAndStayInsideRoom()
    {
        var sim = new VigilSimulation(ChapelLayout.BuildCombatTestArena());
        var shards = sim.Level.ShatterObstacle(301, new Vector2d(8.0, 8.0), shardCount: 6, seed: 77);
        // Launch shards fast toward the west outer wall (x = 0)
        foreach (var sh in shards)
        {
            sh.Position = new Vector2d(0.6, 8.0);
            sh.Velocity = new Vector2d(-18.0, 1.5);
        }
        sim.Shards.AddRange(shards);

        for (int i = 0; i < 30; i++)
            sim.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));

        Assert.NotEmpty(sim.Shards);
        foreach (var sh in sim.Shards)
        {
            Assert.True(sim.Level.OuterBoundary.Contains(sh.Position),
                $"Shard escaped outer wall boundary: {sh.Position}");
        }
    }
}
