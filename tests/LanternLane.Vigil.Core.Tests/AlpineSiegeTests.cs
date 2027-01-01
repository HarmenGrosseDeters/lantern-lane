using g3;
using LanternLane.Vigil.Core.AlpineSiege;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class AlpineSiegeTests
{
    [Fact]
    public void AlpineTerrain_has_over_200m_vertical_relief_high_dam_chasm_and_snapshot_contours()
    {
        var terrain = new AlpineTerrain(7);
        double relief = terrain.MaxElevation - terrain.MinElevation;
        Assert.True(relief >= 200.0, $"Expected >= 200 m vertical relief, got {relief:F1}");
        Assert.True(AlpineTerrain.ReservoirWaterZ - AlpineTerrain.Tier3Z >= 55.0);
        Assert.True(AlpineTerrain.BridgeDeckZ - AlpineTerrain.ChasmZ >= 35.0);

        var basins = terrain.AnalyzeBasins();
        Assert.True(basins.Ok);
        Assert.True(basins.TinTriangles > 200);

        var direct = terrain.ComputeContours(interval: 12.0);
        var fromSnap = AlpineTerrain.ComputeContoursFromSnapshot(terrain.SnapshotHeights(), interval: 12.0);
        Assert.NotEmpty(direct);
        Assert.Equal(direct.Count, fromSnap.Count);
        for (int i = 0; i < direct.Count; i++)
        {
            Assert.Equal(direct[i].Level, fromSnap[i].Level);
            Assert.Equal(direct[i].Points.Count, fromSnap[i].Points.Count);
        }
    }

    [Fact]
    public void Enemy_catapult_chips_stone_while_ram_swept_breach_carves_closed_tunnel()
    {
        var terrain = new AlpineTerrain(7);
        var fortress = new AlpineFortress(terrain);
        var gate = fortress.Blocks.First(b => b.IsGate && b.Tier == 1 && b.Side == 0);
        double startVol = gate.Volume;

        var chip = fortress.ApplyChipImpact(new Vector3d(gate.Bounds.Center.x, gate.Bounds.Min.y, gate.Bounds.Min.z + 4.0), 3.2, 11, terrain);
        Assert.True(chip.BreachedVolume > 0.0);
        Assert.True(chip.BreachedVolume < startVol * 0.15, $"Expected shallow spall chip, got {chip.BreachedVolume:F1} of {startVol:F1}");

        var curGate = fortress.Blocks.First(b => b.IsGate && b.Tier == 1 && b.Side == 0);
        var breach = fortress.ApplySweptBreach(
            new Vector3d(curGate.Bounds.Center.x, curGate.Bounds.Min.y - 4.0, curGate.Bounds.Min.z + 3.0),
            new Vector3d(curGate.Bounds.Center.x, curGate.Bounds.Max.y + 4.0, curGate.Bounds.Min.z + 3.0),
            halfWidth: 2.4, halfHeight: 2.8, seed: 22, terrain);
        Assert.True(breach.BreachedVolume > 30.0);
        Assert.All(breach.AddedBlocks, b => Assert.True(b.Mesh.IsClosed()));
    }

    [Fact]
    public void Collapsible_bridge_drops_enemies_into_44m_chasm_and_reroutes_via_goat_trail()
    {
        var sim = new AlpineSimulation(7, AlpineCastellanId.ViaductMarshal);
        sim.StartNextWave();
        var br = sim.Fortress.Bridges[0];
        sim.Enemies.Add(new AlpineEnemy
        {
            Id = 900, Kind = AlpineEnemyKind.Raider, Side = 0,
            Pos = new Vector3d(br.Spec.CenterX, 0.5 * (br.Spec.SouthY + br.Spec.NorthY), br.Spec.DeckZ),
            Hp = 100, MaxHp = 100, Speed = 10
        });

        Assert.True(sim.DropBridge(0));
        Assert.True(sim.Enemies[0].Airborne);

        for (int i = 0; i < 60; i++)
            sim.Step(0.05);

        Assert.True(sim.KillCounts[AlpineKillSource.FallAbyss] >= 1, "Expected 44 m viaduct drop to kill enemy via FallAbyss");

        // Verify navigation reroutes cleanly around dropped bridge (no blocked goal direction)
        Assert.True(sim.Nav.IsBlocked(br.Spec.CenterX, 0.5 * (br.Spec.SouthY + br.Spec.NorthY)));
        var flow = sim.Nav.SampleFlow(-96.0, -230.0);
        Assert.True(flow.Length > 0.5);
    }

    [Fact]
    public void Rockslide_and_millstone_crush_enemies_and_pile_rubble_mounds()
    {
        var sim = new AlpineSimulation(7, AlpineCastellanId.AvalancheWarden);
        sim.StartNextWave();
        var chute = sim.Terrain.RockslideChutes[0];
        var dropZone = chute.Position.xy + chute.FlowDir * 16.0;
        for (int i = 0; i < 6; i++)
        {
            double x = dropZone.x + (i - 2.5) * 3.0;
            double y = dropZone.y + (i % 2) * 3.0;
            sim.Enemies.Add(new AlpineEnemy
            {
                Id = 800 + i, Kind = AlpineEnemyKind.Raider, Side = 0,
                Pos = new Vector3d(x, y, sim.Terrain.SampleHeight(x, y)),
                Hp = 90, MaxHp = 90, Speed = 4
            });
        }

        Assert.True(sim.TriggerRockslide(0));
        Assert.True(sim.LaunchMillstone(0));
        for (int i = 0; i < 210; i++)
            sim.Step(0.05);

        Assert.True(sim.KillCounts[AlpineKillSource.Avalanche] + sim.KillCounts[AlpineKillSource.Millstone] + sim.KillCounts[AlpineKillSource.FallAbyss] >= 1);
        Assert.True(sim.Terrain.TotalRubbleVolume > 0.0, "Expected rockslide boulders to deposit physical rubble mounds");
    }

    [Fact]
    public void Glacial_sluice_pours_finite_water_applies_ice_and_oil_on_waterfall_propagates_fire()
    {
        var sim = new AlpineSimulation(7, AlpineCastellanId.GlacierEngineer);
        double beforeVol = sim.Fluids.ReservoirVolume();
        Assert.True(beforeVol > 1000.0);
        Assert.True(sim.OpenSluice(0));
        for (int i = 0; i < 120; i++)
            sim.Fluids.Step(0.05);

        Assert.True(sim.Fluids.ReservoirVolume() < beforeVol, "Expected sluice discharge to drain real reservoir volume");
        Assert.True(sim.Fluids.SampleWaterDepth(-98.0, 210.0) > 0.0 || sim.Fluids.SampleWaterDepth(-118.0, 140.0) > 0.0);
        Assert.True(sim.Fluids.ApplyIceOnCascades);

        // Verify OilOnWaterfall synergy with CliffAlchemist
        var alch = new AlpineSimulation(7, AlpineCastellanId.CliffAlchemist);
        Assert.True(alch.Build.HasRelic(AlpineRelicId.OilOnWaterfall));
        Assert.True(alch.Fluids.OilOnWaterfallEnabled);
        alch.Fluids.PourPitch(new Vector2d(-98.0, 200.0), depth: 2.0, radius: 22.0, igniteImmediately: true);
        Assert.True(alch.OpenSluice(0));
        for (int i = 0; i < 80; i++)
            alch.Fluids.Step(0.05);
        Assert.True(alch.Fluids.BurningWaterCells > 0, "Expected burning pitch touching torrent to ignite moving water");
    }

    [Fact]
    public void Eyrie_ballista_3D_LOS_and_Viaduct_staff_defender_knockback_work()
    {
        var eyrie = new AlpineSimulation(7, AlpineCastellanId.EyrieArchitect);
        Assert.Equal(6, eyrie.ActiveBallistaCount);
        var clearSegs = new List<(Vector3d From, Vector3d To)>
        {
            (eyrie.Ballistas[0].Anchor.Position, new Vector3d(-104.0, -140.0, AlpineTerrain.BridgeDeckZ + 2.0))
        };
        Assert.False(eyrie.Fortress.BatchLineOfSightBlocked3D(clearSegs)[0]);

        var marshal = new AlpineSimulation(7, AlpineCastellanId.ViaductMarshal);
        marshal.StartNextWave();
        Assert.Equal(4, marshal.Defenders.Count);
        var def = marshal.Defenders[0];
        marshal.Enemies.Add(new AlpineEnemy
        {
            Id = 777, Kind = AlpineEnemyKind.Raider, Side = def.Side,
            Pos = def.Pos + new Vector3d(3.0, 0.0, 0.0),
            Hp = 200, MaxHp = 200, Speed = 2
        });
        for (int i = 0; i < 10; i++)
            marshal.Step(0.05);
        Assert.True(marshal.Enemies.Count == 0 || marshal.Enemies[0].Airborne || marshal.Enemies[0].Hp < 200.0);
    }

    [Fact]
    public void Brotato_shop_respects_castellan_bans_persists_locks_escalates_rerolls_and_is_deterministic()
    {
        var s1 = new AlpineBuildState(AlpineCastellanId.AvalancheWarden, 42);
        var s2 = new AlpineBuildState(AlpineCastellanId.AvalancheWarden, 42);

        // Determinism
        Assert.Equal(s1.Offers.Select(o => o.Item.Id), s2.Offers.Select(o => o.Item.Id));

        // Hard bans: AvalancheWarden bans Sluices (Hydraulic) and Ballistas
        Assert.DoesNotContain(s1.Offers, o => o.Item.PrimaryTag == AlpineTag.Hydraulic || o.Item.BonusBallistas > 0);

        // Lock persistence across reroll and wave transition
        string lockedId = s1.Offers[0].Item.Id;
        Assert.True(s1.ToggleLock(0));
        int r0 = s1.CurrentRerollCost;
        s1.Currency = 200;
        Assert.True(s1.Reroll());
        Assert.True(s1.CurrentRerollCost > r0, "Expected escalating reroll cost");
        Assert.Contains(s1.Offers, o => o.Item.Id == lockedId && o.Locked);

        s1.OnNextWaveBuildPhase(50);
        Assert.Contains(s1.Offers, o => o.Item.Id == lockedId && o.Locked);
        Assert.Equal(r0, s1.CurrentRerollCost);

        // 2/4/6 Tag synergy tier checks
        Assert.True(s1.SynergyTier(AlpineTag.Avalanche) >= 1);
    }

    [Fact]
    public void BossColossus_breaches_intact_gate_and_advances_without_deadlocking()
    {
        var sim = new AlpineSimulation(7, AlpineCastellanId.GlacierEngineer);
        sim.StartNextWave();
        var gate = sim.Fortress.Blocks.First(b => b.IsGate && b.Tier == 1 && b.Side == 0);
        sim.Enemies.Add(new AlpineEnemy
        {
            Id = 9001, Kind = AlpineEnemyKind.BossColossus, Side = 0,
            Pos = new Vector3d(gate.Bounds.Center.x, gate.Bounds.Min.y - 4.0, AlpineTerrain.Tier1Z),
            Hp = 2000, MaxHp = 2000, Speed = 7.6, Mass = 4.5
        });

        for (int i = 0; i < 600; i++)
            sim.Step(0.05);

        var boss = sim.Enemies.FirstOrDefault(e => e.Id == 9001);
        Assert.NotNull(boss);
        bool stillNearIntact = sim.Fortress.IsPointNearIntactGate(boss!.Pos, 9.5, out _);
        Assert.False(stillNearIntact, "Expected BossColossus to breach intact Tier 1 West Gate instead of deadlocking");
        Assert.True(boss.Pos.y > gate.Bounds.Max.y, $"Expected BossColossus to advance past gate Y={gate.Bounds.Max.y:F1}, got Y={boss.Pos.y:F1}");
    }

    [Fact]
    public void Raider_cannot_ghost_through_intact_solid_wall_or_closed_gate()
    {
        var sim = new AlpineSimulation(7, AlpineCastellanId.GlacierEngineer);
        sim.StartNextWave();
        var wall = sim.Fortress.Blocks.First(b => !b.IsGate && b.Tier == 1 && b.Side == -1);
        sim.Enemies.Add(new AlpineEnemy
        {
            Id = 9002, Kind = AlpineEnemyKind.Raider, Side = 0,
            Pos = new Vector3d(0.0, wall.Bounds.Min.y - 2.0, AlpineTerrain.Tier1Z),
            Hp = 200, MaxHp = 200, Speed = 13.0, Mass = 1.0
        });

        for (int i = 0; i < 120; i++)
            sim.Step(0.05);

        var raider = sim.Enemies.FirstOrDefault(e => e.Id == 9002);
        Assert.NotNull(raider);
        Assert.True(raider!.Pos.y < wall.Bounds.Max.y || sim.TotalBreaches > 0,
            $"Expected raider to be blocked by intact wall/gate (maxY={wall.Bounds.Max.y:F1}), got Y={raider.Pos.y:F1} with breaches={sim.TotalBreaches}");
    }

    [Fact]
    public void Viaduct_bridge_protects_enemies_from_chasm_pitch_fire_water_and_ice_below()
    {
        var sim = new AlpineSimulation(7, AlpineCastellanId.CliffAlchemist);
        sim.StartNextWave();
        var br = sim.Fortress.Bridges[0];
        double bx = br.Spec.CenterX, by = 0.5 * (br.Spec.SouthY + br.Spec.NorthY);
        sim.Fluids.PourPitch(new Vector2d(bx, by), depth: 1.5, radius: 15.0, igniteImmediately: true);
        sim.Enemies.Add(new AlpineEnemy
        {
            Id = 9003, Kind = AlpineEnemyKind.Raider, Side = 0,
            Pos = new Vector3d(bx, by, br.Spec.DeckZ),
            Hp = 200, MaxHp = 200, Speed = 0.0
        });

        for (int i = 0; i < 20; i++)
            sim.Step(0.05);

        var e = sim.Enemies.First(x => x.Id == 9003);
        Assert.Equal(200.0, e.Hp, precision: 6);
        Assert.Equal(0.0, e.BurnTimer, precision: 6);
    }

    [Fact]
    public void Closed_glacial_reservoir_preserves_full_depth_without_spontaneous_drain()
    {
        var terrain = new AlpineTerrain(7);
        var fluids = new AlpineFluids(terrain);
        double volBefore = fluids.ReservoirVolume();

        for (int i = 0; i < 40; i++)
            fluids.Step(0.05);

        double volAfter = fluids.ReservoirVolume();
        Assert.True(volAfter >= volBefore * 0.99,
            $"Expected closed reservoir to retain >= 99% volume, got {volAfter:F1}/{volBefore:F1} ({100.0 * volAfter / volBefore:F1}%)");
        Assert.True(fluids.ReservoirFraction >= 0.99, $"Expected ReservoirFraction >= 0.99, got {fluids.ReservoirFraction:F4}");
    }

    [Fact]
    public void Brotato_shop_never_offers_banned_relics_or_duplicate_owned_relics()
    {
        var b = new AlpineBuildState(AlpineCastellanId.AvalancheWarden, 7);
        b.Currency = 5000;
        for (int r = 0; r < 15; r++)
        {
            Assert.DoesNotContain(b.Offers, o => o.Item.Id == "killbox_slits");
            Assert.DoesNotContain(b.Offers, o => o.Item.Relic.HasValue && b.HasRelic(o.Item.Relic.Value));
            Assert.True(b.Reroll());
        }
    }

    [Fact]
    public void Idle_defender_loses_keep_hp_without_bastion_corner_deadlock()
    {
        var sim = new AlpineSimulation(101, AlpineCastellanId.AvalancheWarden);
        Assert.Equal(0, sim.ActiveBallistaCount);
        Assert.Empty(sim.Defenders);
        sim.StartNextWave();
        for (int i = 0; i < 1800 && sim.Phase == AlpinePhase.WaveActive; i++)
            sim.Step(0.05);

        Assert.True(sim.KeepHp < AlpineSimulation.KeepMaxHp,
            $"Expected idle wave 1 to breach gates, navigate past bastions, and damage the Keep, but KeepHp={sim.KeepHp:F1}, alive={sim.AliveEnemies}, breaches={sim.TotalBreaches}");
    }
}
