using g3;
using LanternLane.Vigil.Core.Siege;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public sealed class SiegeSandboxTests(ITestOutputHelper output)
{
    [Fact]
    public void Valley_512m_seed_is_deterministic_and_TerrainBasins_succeeds()
    {
        var a = new SiegeTerrain(7);
        var b = new SiegeTerrain(7);
        var c = new SiegeTerrain(42);

        Assert.Equal(512.0, SiegeTerrain.Extent);
        for (int iy = 0; iy < SiegeTerrain.Nodes; iy += 8)
            for (int ix = 0; ix < SiegeTerrain.Nodes; ix += 8)
                Assert.Equal(a.Effective(ix, iy), b.Effective(ix, iy));

        Assert.NotEqual(a.DamSaddle.x, c.DamSaddle.x);

        var analysis = a.AnalyzeBasins();
        output.WriteLine($"TerrainBasins: ok={analysis.Ok}, basins={analysis.BasinCount}, tinTris={analysis.TinTriangles}");
        Assert.True(analysis.Ok, "TerrainGridTin + TerrainBasins must succeed on 129x129 512m valley");
        Assert.True(analysis.BasinCount >= 2, "Must find NW/SE reservoirs and/or circular moat");
    }

    [Fact]
    public void Circular_moat_starts_dry_and_floods_after_dam_breach()
    {
        var sim = new SiegeSimulation(7);
        double moatInitial = sim.Water.MoatVolume();
        output.WriteLine($"Initial: total={sim.Water.TotalVolume():F1} m3, moat={moatInitial:F1} m3");
        Assert.True(moatInitial < 10.0, $"Circular moat should start dry, got {moatInitial:F1} m3");

        for (int i = 0; i < 45; i++) sim.StepWater(1.0 / 30.0);
        Assert.True(sim.Water.MoatVolume() < 20.0, "Sealed NW/SE dams must hold water back before breach");

        sim.BreachDam();
        sim.BreachMiddleDam();
        for (int i = 0; i < 360; i++) sim.StepWater(1.0 / 30.0);

        double moatAfter = sim.Water.MoatVolume();
        output.WriteLine($"Post-breach: moat={moatAfter:F1} m3");
        Assert.True(moatAfter > 200.0, $"Moat must flood massively after dual dam breach, got {moatAfter:F1} m3");

        for (int cy = 0; cy < SiegeWater.Cells; cy++)
            for (int cx = 0; cx < SiegeWater.Cells; cx++)
                Assert.True(double.IsFinite(sim.Water.Depth[cx, cy]) && sim.Water.Depth[cx, cy] >= 0.0);
    }

    [Fact]
    public void Boolean_impact_cuts_360_ring_wall_with_volume_conservation_and_convex_rubble()
    {
        var sim = new SiegeSimulation(7);
        double beforeVol = sim.Wall.Blocks.Sum(b => b.Volume);

        // Hit the East cardinal face of Wall Maria!
        var hit = new Vector3d(SiegeTerrain.OuterRadius, 0.0, SiegeTerrain.Tier1Z + 4.0);
        var result = sim.Wall.ApplyImpact(hit, radius: 5.5, seed: 101, sim.Terrain);
        sim.RecordImpact(result);

        double afterVol = sim.Wall.Blocks.Sum(b => b.Volume);
        double rubbleVol = result.Rubble.Sum(r => r.Volume);
        double diff = Math.Abs(beforeVol - (afterVol + rubbleVol));
        output.WriteLine($"East Wall Maria hit: breached={result.BreachedVolume:F2}, diff={diff:F3} m3, pieces={result.Rubble.Count}, ms={result.ElapsedMs:F1}");

        Assert.True(result.BreachedVolume > 50.0, "Crater must remove solid masonry volume");
        Assert.NotEmpty(result.Rubble);
        Assert.True(diff < 1.5, $"Volume conservation violated: diff={diff:F3} m3");
        Assert.All(sim.Wall.Blocks, b => Assert.True(b.Mesh.IsClosed(), $"Block {b.Id} must remain closed manifold"));
    }

    [Fact]
    public void Punching_lower_cardinal_wall_collapses_unsupported_upper_course()
    {
        var sim = new SiegeSimulation(7);
        var r1 = sim.Wall.ApplyImpact(new Vector3d(0.0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 3.0), 7.5, 201, sim.Terrain);
        var r2 = sim.Wall.ApplyImpact(new Vector3d(0.0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 3.5), 8.2, 202, sim.Terrain);
        int collapsed = r1.CollapsedCount + r2.CollapsedCount;
        output.WriteLine($"Lower punch: collapsed={collapsed}, breached={r1.BreachedVolume + r2.BreachedVolume:F1} m3");
        Assert.True(r1.BreachedVolume + r2.BreachedVolume > 150.0);
        Assert.All(sim.Wall.Blocks, b => Assert.True(b.Mesh.IsClosed()));
    }

    [Fact]
    public void East_flank_breach_opens_360_walkable_path_and_breach_detection()
    {
        var sim = new SiegeSimulation(7);
        Assert.False(sim.Nav.HasBreachOnFlank(1, FlankDir.East), "Intact East Wall Maria must block traversal");

        var r = sim.Wall.ApplyImpact(new Vector3d(SiegeTerrain.OuterRadius, 0.0, SiegeTerrain.Tier1Z + 2.5), 6.5, 301, sim.Terrain);
        sim.RecordImpact(r);
        Assert.True(sim.Nav.HasBreachOnFlank(1, FlankDir.East), "Boolean crater must open East flank breach");
    }

    [Fact]
    public void Tactical_AI_pivots_away_from_flooded_or_heavily_defended_flank_and_exploits_breaches()
    {
        var sim = new SiegeSimulation(7);
        // Crowd 12 Staff Defenders on the North flank
        foreach (var d in sim.Waves.Defenders)
            d.Pos = new Vector3d(0.0, 95.0, SiegeTerrain.Tier1Z);

        // Open a real boolean breach on the unguarded South flank!
        var r = sim.Wall.ApplyImpact(new Vector3d(0.0, -SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 2.5), 6.5, 401, sim.Terrain);
        sim.RecordImpact(r);
        sim.Waves.EvaluateTacticalFlanks(sim.Terrain, sim.Water, sim.Nav);

        output.WriteLine($"Tactical scores: N={sim.Waves.FlankScore[0]:F1}, E={sim.Waves.FlankScore[1]:F1}, S={sim.Waves.FlankScore[2]:F1}, W={sim.Waves.FlankScore[3]:F1}, primary={sim.Waves.PrimaryFlank}");
        Assert.Equal(FlankDir.South, sim.Waves.PrimaryFlank);
    }

    [Fact]
    public void Boss_archetypes_spawn_with_massive_HP_warlord_aura_and_titan_breaches()
    {
        var sim = new SiegeSimulation(7);
        var titan = sim.Waves.SpawnEnemy(EnemyKind.BossTitan, new Vector3d(SiegeTerrain.OuterRadius + 8.0, 0.0, SiegeTerrain.Tier1Z), FlankDir.East);
        var warlord = sim.Waves.SpawnEnemy(EnemyKind.BossWarlord, new Vector3d(0.0, -160.0, SiegeTerrain.ValleyZ), FlankDir.South);
        var escort = sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(5.0, -162.0, SiegeTerrain.ValleyZ), FlankDir.South);
        var breaker = sim.Waves.SpawnEnemy(EnemyKind.BossBreaker, new Vector3d(0.0, 155.0, SiegeTerrain.ValleyZ), FlankDir.North);

        Assert.True(titan.IsBoss && titan.MaxHp >= 2500);
        Assert.True(warlord.IsBoss && breaker.IsBoss);
        Assert.NotNull(sim.Waves.ActiveBoss);

        // Warlord speed aura buffs nearby raiders
        sim.StepBattle(1.0 / 30.0);
        Assert.True(escort.WarlordBuffed, "Raider near BossWarlord must receive command aura buff");

        // Titan punches huge real boolean hole when adjacent to intact ring wall
        titan.ActionTimer = 0.01;
        var ev = sim.StepBattle(1.0 / 30.0);
        Assert.NotEmpty(ev.RamHits);
        Assert.True(ev.RamHits[0].FromBoss && ev.RamHits[0].Radius >= 6.5);
    }

    [Fact]
    public void District_can_be_captured_by_enemies_and_recaptured_by_counterattack()
    {
        var sim = new SiegeSimulation(7);
        var east = sim.Waves.Districts.First(d => d.Id == 2);
        sim.Waves.Defenders.Clear();
        sim.Waves.Archers.Clear();
        for (int i = 0; i < 6; i++)
            sim.Waves.SpawnEnemy(EnemyKind.Raider, east.Center + new Vector3d(i - 2.5, 0, 0), FlankDir.East);

        for (int i = 0; i < 320; i++) sim.StepBattle(1.0 / 30.0);
        Assert.Equal(DistrictOwner.Enemy, east.Owner);

        // Clear raiders and launch Staff Defender counter-attack!
        sim.Waves.Enemies.Clear();
        sim.Waves.StoneBudget = SiegeWaveDirector.CounterAttackCost;
        var (_, ok) = sim.LaunchCounterAttack();
        Assert.True(ok);
        foreach (var d in sim.Waves.Defenders) d.Pos = east.Center;
        for (int i = 0; i < 250; i++) sim.StepBattle(1.0 / 30.0);
        Assert.Equal(DistrictOwner.Defender, east.Owner);
        Assert.True(sim.Waves.DistrictsRecaptured >= 1);
    }

    [Fact]
    public void Staff_defenders_parry_and_launch_raiders_into_friendly_fire()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Enemies.Clear();
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();

        var defPos = new Vector3d(0.0, 92.0, SiegeTerrain.Tier1Z);
        sim.Waves.SpawnOrRallyDefender(defPos, sim.Terrain);
        sim.Waves.SpawnEnemy(EnemyKind.Raider, defPos + new Vector3d(0, 3.0, 0), FlankDir.North);
        for (int i = 0; i < 5; i++)
            sim.Waves.SpawnEnemy(EnemyKind.Raider, defPos + new Vector3d((i - 2) * 2.0, 14.0 + i * 2.0, 0), FlankDir.North);

        for (int i = 0; i < 180; i++) sim.StepBattle(1.0 / 30.0);
        output.WriteLine($"Staff FF: parries={sim.Waves.StaffParriesCount}, launches={sim.Waves.StaffLaunchesCount}, ffHits={sim.Waves.FriendlyFireHitsCount}");
        Assert.True(sim.Waves.StaffLaunchesCount >= 1);
        Assert.True(sim.Waves.FriendlyFireHitsCount >= 1);
    }

    [Fact]
    public void Five_wave_escalation_attacks_all_four_sides_and_spawns_bosses()
    {
        var sim = new SiegeSimulation(7);
        Assert.Equal(5, SiegeWaveDirector.MaxWaves);

        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        Assert.True(sim.Waves.AliveEnemyCount >= 18);

        // Wave 2 spawns Ramm-Koloss Boss
        sim.Waves.Enemies.Clear();
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        Assert.Contains(sim.Waves.Enemies, e => e.Kind == EnemyKind.BossBreaker);

        // Wave 5 attacks all 4 flanks with Titan Boss!
        sim.Waves.Enemies.Clear();
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall); // W3
        sim.Waves.Enemies.Clear();
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall); // W4
        sim.Waves.Enemies.Clear();
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall); // W5
        Assert.Contains(sim.Waves.Enemies, e => e.Kind == EnemyKind.BossTitan);
        Assert.Equal(4, sim.Waves.Enemies.Select(e => e.Flank).Distinct().Count());
    }

    [Fact]
    public void District_specializations_grant_quarry_income_armory_buff_and_waterworks_dam_reseal()
    {
        var sim = new SiegeSimulation(7);
        Assert.True(sim.Waves.HasDistrictPerk(DistrictPerk.Quarry));
        Assert.True(sim.Waves.HasDistrictPerk(DistrictPerk.Waterworks));
        Assert.True(sim.Waves.HasDistrictPerk(DistrictPerk.Armory));
        Assert.True(sim.Waves.HasDistrictPerk(DistrictPerk.Foundry));

        // 1. Quarry generates +12 m3 stone every 15s during active waves
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        double stoneBefore = sim.Waves.StoneBudget;
        for (int i = 0; i < 470; i++) sim.StepBattle(1.0 / 30.0);
        Assert.True(sim.Waves.StoneBudget >= stoneBefore + 12.0, $"Expected Quarry income >= +12 m3, got {sim.Waves.StoneBudget - stoneBefore:F1}");

        // 2. Waterworks lets player re-seal a breached NW dam (and blocks resealing if lost without IronFloodgates)
        Assert.True(sim.ToggleNorthwestDam());
        Assert.True(sim.NwDamBreached);
        Assert.True(sim.ToggleNorthwestDam());
        Assert.False(sim.NwDamBreached);

        var east = sim.Waves.Districts.First(d => d.Perk == DistrictPerk.Waterworks);
        east.Owner = DistrictOwner.Enemy;
        Assert.True(sim.ToggleNorthwestDam());
        Assert.False(sim.ToggleNorthwestDam());
        Assert.True(sim.NwDamBreached);

        // 3. Armory raises defender max charge to 4
        sim.Waves.Archers.Clear();
        var def = sim.Waves.Defenders.First(d => d.Alive);
        def.Charge = 3;
        sim.Waves.Enemies.Clear();
        var r = sim.Waves.SpawnEnemy(EnemyKind.Raider, def.Pos + new Vector3d(2.0, 0.0, 0.0), FlankDir.North);
        foreach (var d in sim.Waves.Defenders) d.AttackCooldown = 99.0;
        def.ParryCooldown = 0.0;
        sim.StepBattle(1.0 / 30.0);
        Assert.Equal(4, def.Charge);
        Assert.True(r.Alive);
    }

    [Fact]
    public void Xp_level_up_and_citadel_council_draft_apply_upgrades_and_bonuses()
    {
        var sim = new SiegeSimulation(7);
        var prog = sim.Waves.Progression;
        double startStone = sim.Waves.StoneBudget;
        Assert.Equal(1, prog.Level);

        int levels = prog.AddXp(250, sim.Waves);
        Assert.Equal(1, levels);
        Assert.Equal(2, prog.Level);
        Assert.Equal(1, prog.PendingDrafts);
        Assert.Equal(3, prog.CurrentChoices.Count);
        Assert.Equal(3, prog.CurrentChoices.Select(c => c.Id).Distinct().Count());
        Assert.Equal(startStone + 15.0, sim.Waves.StoneBudget, 1e-6);

        var pick = prog.CurrentChoices[0].Id;
        Assert.True(prog.ChooseUpgrade(pick, sim.Waves));
        Assert.Equal(1, prog.Rank(pick));
        Assert.Equal(0, prog.PendingDrafts);

        // Second draft explicitly testing MasterMasons instant stone + keep HP bonus
        prog.QueueWaveDraft();
        prog.CurrentChoices.Clear();
        prog.CurrentChoices.Add(new SiegeUpgradeCard(SiegeUpgradeId.MasterMasons, "Meistermaurer", "test", "Festung"));
        sim.Waves.KeepHp = 70.0;
        double beforeMason = sim.Waves.StoneBudget;
        Assert.True(prog.ChooseUpgrade(SiegeUpgradeId.MasterMasons, sim.Waves));
        Assert.Equal(beforeMason + 35.0, sim.Waves.StoneBudget, 1e-6);
        Assert.Equal(85.0, sim.Waves.KeepHp, 1e-6);
    }

    [Fact]
    public void Boss_stagger_window_deals_bonus_damage_and_grants_permanent_relics()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Enemies.Clear();
        var breaker = sim.Waves.SpawnEnemy(EnemyKind.BossBreaker, new Vector3d(0, 150, 4), FlankDir.North);
        var warlord = sim.Waves.SpawnEnemy(EnemyKind.BossWarlord, new Vector3d(0, -150, 4), FlankDir.South);
        var titan = sim.Waves.SpawnEnemy(EnemyKind.BossTitan, new Vector3d(150, 0, 4), FlankDir.East);

        double hpBefore = breaker.Hp;
        sim.Waves.ExposeBoss(breaker, 5.0);
        Assert.True(breaker.ExposedTimer >= 4.9);
        Assert.True(breaker.ExposeCooldown > 5.0);
        sim.Waves.ApplyDamageToEnemy(breaker, 100.0, isFf: false, isDrown: false);
        Assert.Equal(hpBefore - 250.0, breaker.Hp, 1e-6);

        // Kill all 3 bosses and verify all 3 permanent relics unlock!
        sim.Waves.ApplyDamageToEnemy(breaker, 2000.0, false, false);
        sim.Waves.ApplyDamageToEnemy(warlord, 2000.0, false, false);
        sim.Waves.ApplyDamageToEnemy(titan, 4000.0, false, false);

        var rel = sim.Waves.Progression.Relics;
        Assert.True(rel.ColossusCounterweight);
        Assert.True(rel.StolenWarhorn);
        Assert.True(rel.TitanHeart);

        // Warhorn grants 1 free counter-attack!
        double stoneBefore = sim.Waves.StoneBudget;
        var (target, ok) = sim.LaunchCounterAttack();
        Assert.True(ok && target != null);
        Assert.Equal(stoneBefore, sim.Waves.StoneBudget, 1e-6);
    }

    [Fact]
    public void Wall_collapse_crush_damages_enemies_and_awards_stone_and_xp_bounty()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Enemies.Clear();
        var hit = new Vector3d(0.0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 3.0);
        var raider = sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(0.0, SiegeTerrain.OuterRadius + 6.0, SiegeTerrain.Tier1Z), FlankDir.North);
        var boss = sim.Waves.SpawnEnemy(EnemyKind.BossBreaker, new Vector3d(4.0, SiegeTerrain.OuterRadius + 7.0, SiegeTerrain.Tier1Z), FlankDir.North);
        double bossHpBefore = boss.Hp;
        double stoneBefore = sim.Waves.StoneBudget;
        int xpBefore = sim.Waves.Progression.TotalXp;

        var res = sim.Wall.ApplyImpact(hit, 7.5, 505, sim.Terrain);
        Assert.True(res.BreachedVolume > 120.0);
        var ev = new SiegeStepEvents();
        sim.RecordImpact(res, ev);

        Assert.False(raider.Alive);
        Assert.True(boss.Hp <= bossHpBefore - 420.0);
        Assert.True(boss.ExposedTimer > 0.0);
        Assert.True(sim.Waves.TotalCrushKills >= 1);
        Assert.True(sim.Waves.StoneBudget >= stoneBefore + 15.0);
        Assert.True(sim.Waves.Progression.TotalXp >= xpBefore + 45);
        Assert.NotEmpty(ev.CrushImpacts);
    }

    [Fact]
    public void Endless_wave_six_plus_and_basalt_masonry_reduce_crater_volume()
    {
        var sim = new SiegeSimulation(7);

        // Compare identical impact on regular stone vs Basalt block
        var regular = sim.Wall.AddBlock(new Vector3d(200.0, 200.0, sim.Terrain.SampleHeight(200.0, 200.0) + 3.8), sim.Terrain, isBasalt: false);
        var basalt = sim.Wall.AddBlock(new Vector3d(-200.0, 200.0, sim.Terrain.SampleHeight(-200.0, 200.0) + 3.8), sim.Terrain, isBasalt: true);
        Assert.True(basalt.IsBasalt && !regular.IsBasalt);

        var rReg = sim.Wall.ApplyImpact(regular.Bounds.Center, 4.5, 77, sim.Terrain);
        var rBas = sim.Wall.ApplyImpact(basalt.Bounds.Center, 4.5, 77, sim.Terrain);
        output.WriteLine($"Crater vol: regular={rReg.BreachedVolume:F2} m3, basalt={rBas.BreachedVolume:F2} m3");
        Assert.True(rBas.BreachedVolume < rReg.BreachedVolume * 0.50, "Basalt crater (-40% radius) must remove far less volume");

        // Reach Wave 5 victory and transition into Endless Wave 6+
        for (int w = 1; w <= 5; w++)
        {
            sim.Waves.Enemies.Clear();
            sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        }
        Assert.Equal(5, sim.Waves.WaveNumber);
        sim.Waves.Enemies.Clear();
        // Fast-forward wave timer past both reinforcement pulses
        for (int i = 0; i < 650; i++)
        {
            sim.StepBattle(0.05);
            sim.Waves.Enemies.Clear();
            if (sim.Waves.Phase == SiegePhase.Victory) break;
        }
        Assert.Equal(SiegePhase.Victory, sim.Waves.Phase);

        sim.Waves.ContinueEndless(sim.Terrain, sim.Wall);
        Assert.True(sim.Waves.EndlessMode);
        Assert.Equal(SiegePhase.Build, sim.Waves.Phase);
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        Assert.Equal(6, sim.Waves.WaveNumber);
        Assert.Contains(sim.Waves.Enemies, e => e.Kind == EnemyKind.BossTitan);
    }

    [Fact]
    public void Powder_runner_blasts_wall_chains_on_ff_and_extinguishes_in_floodwater()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        // 1. Dry PowderRunner chain-explodes adjacent runner and raider on FF kill!
        var r1 = sim.Waves.SpawnEnemy(EnemyKind.PowderRunner, new Vector3d(0, 155, 4), FlankDir.North);
        var r2 = sim.Waves.SpawnEnemy(EnemyKind.PowderRunner, new Vector3d(6, 155, 4), FlankDir.North);
        var bystander = sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(12, 155, 4), FlankDir.North);
        var ev = new SiegeStepEvents();
        sim.Waves.ApplyDamageToEnemy(r1, 100.0, isFf: false, isDrown: false, ev);
        Assert.True(r1.Detonated && r2.Detonated);
        Assert.False(bystander.Alive);
        Assert.True(ev.PowderExplosions.Count >= 2);
        Assert.True(sim.Waves.PowderChainExplosions >= 2);

        // 2. Dry PowderRunner reaching intact wall emits wall-breach crater request
        sim.Waves.Enemies.Clear();
        var wallRunner = sim.Waves.SpawnEnemy(EnemyKind.PowderRunner, new Vector3d(0, SiegeTerrain.OuterRadius + 6.0, SiegeTerrain.Tier1Z), FlankDir.North);
        var evWall = sim.StepBattle(1.0 / 30.0);
        Assert.True(wallRunner.Detonated);
        Assert.NotEmpty(evWall.RamHits);

        // 3. Water extinguishes PowderRunner fuse so it does NOT detonate!
        sim.Waves.Enemies.Clear();
        var wetRunner = sim.Waves.SpawnEnemy(EnemyKind.PowderRunner, new Vector3d(0, 155, 4), FlankDir.North);
        int cx = (int)((0.0 + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize);
        int cy = (int)((155.0 + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize);
        sim.Water.Depth[cx, cy] = 0.7;
        sim.StepBattle(1.0 / 30.0);
        Assert.True(wetRunner.FuseWet);
        var evWet = new SiegeStepEvents();
        sim.Waves.ApplyDamageToEnemy(wetRunner, 100.0, isFf: false, isDrown: false, evWet);
        Assert.False(wetRunner.Detonated);
        Assert.Empty(evWet.PowderExplosions);
    }

    [Fact]
    public void Shield_bearer_blocks_arrows_resists_low_charge_launch_and_sinks_faster()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Enemies.Clear();
        sim.Waves.Defenders.Clear();
        var slot = sim.Waves.Archers.First();
        slot.Cooldown = 0.0;
        foreach (var a in sim.Waves.Archers.Where(x => x != slot)) a.Active = false;

        var shield = sim.Waves.SpawnEnemy(EnemyKind.ShieldBearer, slot.Pos + new Vector3d(12, 0, -14), slot.Flank);
        double hpStart = shield.Hp;
        sim.StepBattle(1.0 / 30.0);
        double arrowDmg = hpStart - shield.Hp;
        Assert.True(arrowDmg > 0 && arrowDmg <= 6.0, $"ShieldBearer must block 70% of arrow dmg, took {arrowDmg:F2}");

        // Resists launch at Charge 2, launches at Charge 3!
        var def = new SiegeStaffDefender { Id = 999, Pos = shield.Pos + new Vector3d(2, 0, 0), HomePos = shield.Pos, Charge = 2, ParryCooldown = 99.0, AttackCooldown = 0.0 };
        sim.Waves.Defenders.Add(def);
        sim.StepBattle(1.0 / 30.0);
        Assert.False(shield.Launched);

        def.Charge = 3;
        def.AttackCooldown = 0.0;
        sim.StepBattle(1.0 / 30.0);
        Assert.True(shield.Launched);

        // Sinks faster (1.6x drown DPS) than a Raider in the same deep water
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();
        int cx = (int)((0.0 + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize);
        int cy = (int)((131.0 + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize);
        sim.Water.Depth[cx, cy] = 1.6;
        var sWater = sim.Waves.SpawnEnemy(EnemyKind.ShieldBearer, new Vector3d(0, 131, 0), FlankDir.North);
        var rWater = sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(0, 131, 0), FlankDir.North);
        double sHp0 = sWater.Hp, rHp0 = rWater.Hp;
        sim.StepBattle(1.0 / 30.0);
        Assert.True((sHp0 - sWater.Hp) > (rHp0 - rWater.Hp) * 1.45);
    }

    [Fact]
    public void Grappler_scales_over_intact_ring_wall_without_breach()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        Assert.False(sim.Nav.HasBreachOnFlank(1, FlankDir.West));
        var g = sim.Waves.SpawnEnemy(EnemyKind.Grappler, new Vector3d(-SiegeTerrain.OuterRadius - 6.0, 0.0, SiegeTerrain.Tier1Z), FlankDir.West);
        sim.StepBattle(1.0 / 30.0);
        Assert.True(g.Scaling, "Grappler should hook onto intact Wall Maria");

        double maxZ = g.Pos.z;
        for (int i = 0; i < 120; i++)
        {
            sim.StepBattle(1.0 / 30.0);
            if (g.Pos.z > maxZ) maxZ = g.Pos.z;
        }
        Assert.True(maxZ > SiegeTerrain.Tier1Z + 12.0, $"Grappler must climb up over wall crest, maxZ={maxZ:F1}");
        Assert.False(g.Scaling);
        Assert.True(g.Pos.xy.Length < SiegeTerrain.OuterRadius, "Grappler must land inside intact Wall Maria");
        Assert.False(sim.Nav.HasBreachOnFlank(1, FlankDir.West));
    }

    [Fact]
    public void Siege_tower_deploys_raiders_inside_wall_and_war_shaman_heals_allies()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        var tower = sim.Waves.SpawnEnemy(EnemyKind.SiegeTower, new Vector3d(-SiegeTerrain.OuterRadius - 6.0, 0.0, SiegeTerrain.Tier1Z), FlankDir.West);
        tower.SpecialTimer = 0.05;
        sim.StepBattle(0.04);
        sim.StepBattle(0.04);
        Assert.True(tower.BridgeDeployed);
        int droppedInside = sim.Waves.Enemies.Count(e => e.Kind == EnemyKind.Raider && e.Pos.xy.Length < SiegeTerrain.OuterRadius);
        Assert.True(droppedInside >= 3, $"SiegeTower should drop 3 raiders inside Wall Maria, got {droppedInside}");

        // WarShaman heals injured nearby ally & reduces ExposedTimer
        var shaman = sim.Waves.SpawnEnemy(EnemyKind.WarShaman, new Vector3d(0, 155, 4), FlankDir.North);
        var boss = sim.Waves.SpawnEnemy(EnemyKind.BossBreaker, new Vector3d(10, 155, 4), FlankDir.North);
        boss.Hp = 900.0;
        boss.ExposedTimer = 4.0;
        for (int i = 0; i < 30; i++) sim.StepBattle(1.0 / 30.0);
        Assert.True(boss.Hp > 910.0, $"WarShaman should heal nearby Boss, got {boss.Hp:F1}");
        Assert.True(boss.ExposedTimer < 2.2, $"WarShaman should cleanse ExposedTimer faster, got {boss.ExposedTimer:F2}");
        Assert.True(shaman.Alive);
    }

    [Fact]
    public void Intact_walls_report_no_breaches_on_all_three_rings_including_inner_wall()
    {
        var sim = new SiegeSimulation(7);

        for (int tier = 1; tier <= 3; tier++)
        {
            Assert.False(sim.Nav.HasBreachAcrossWall(tier), $"Intact Tier {tier} wall must not report a breach");
            foreach (FlankDir flank in Enum.GetValues<FlankDir>())
                Assert.False(sim.Nav.HasBreachOnFlank(tier, flank), $"Intact Tier {tier} {flank} must not report a breach");
        }

        foreach (FlankDir flank in Enum.GetValues<FlankDir>())
        {
            Assert.False(sim.Nav.HasBreachPathFromFlank(flank), $"Intact citadel must block camp path from {flank}");
            var outside = SiegeTerrain.FlankUnit(flank) * (SiegeTerrain.InnerRadius + 14.0);
            Assert.False(sim.Nav.HasOpenPathToKeep(outside.x, outside.y), $"Outside Wall Sina on {flank} must not have an open path to Keep");
        }
    }

    [Fact]
    public void Enemies_cannot_pass_intact_walls_and_follow_flow_field_through_open_breaches_to_damage_keep()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Defenders.Clear();
        sim.Waves.Archers.Clear();
        sim.Waves.Enemies.Clear();

        // 1. Intact walls stop Raiders completely outside Wall Maria
        for (int i = 0; i < 6; i++)
            sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(135.0, (i - 2.5) * 6.0, SiegeTerrain.ValleyZ), FlankDir.East);
        for (int i = 0; i < 360; i++) sim.StepBattle(1.0 / 30.0);

        Assert.All(sim.Waves.Enemies, e => Assert.True(e.Pos.xy.Length >= SiegeTerrain.OuterRadius - 2.0, $"Raider clipped through intact Wall Maria to r={e.Pos.xy.Length:F1}"));
        Assert.Equal(sim.Waves.KeepMaxHp, sim.Waves.KeepHp);

        // 2. Open East breaches across all 3 rings and verify off-axis Raiders follow the flow field straight to the Keep
        var r1 = sim.Wall.ApplyImpact(new Vector3d(SiegeTerrain.OuterRadius, 0.0, SiegeTerrain.Tier1Z + 3.0), 6.5, 901, sim.Terrain);
        sim.RecordImpact(r1);
        var r2 = sim.Wall.ApplyImpact(new Vector3d(SiegeTerrain.MidRadius, 0.0, SiegeTerrain.Tier2Z + 3.0), 6.5, 902, sim.Terrain);
        sim.RecordImpact(r2);
        var r3 = sim.Wall.ApplyImpact(new Vector3d(SiegeTerrain.InnerRadius, 0.0, SiegeTerrain.Tier3Z + 3.0), 6.5, 903, sim.Terrain);
        sim.RecordImpact(r3);

        Assert.True(sim.Nav.HasBreachOnFlank(1, FlankDir.East));
        Assert.True(sim.Nav.HasBreachOnFlank(2, FlankDir.East));
        Assert.True(sim.Nav.HasBreachOnFlank(3, FlankDir.East));
        Assert.True(sim.Nav.HasBreachPathFromFlank(FlankDir.East));

        sim.Waves.Enemies.Clear();
        for (int i = 0; i < 8; i++)
            sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(135.0, 25.0 + (i - 3.5) * 3.0, SiegeTerrain.ValleyZ), FlankDir.East);
        for (int i = 0; i < 1200; i++)
        {
            sim.StepBattle(0.05);
            if (sim.Waves.KeepHp < sim.Waves.KeepMaxHp - 20.0) break;
        }
        output.WriteLine($"Open breach test: keepHp={sim.Waves.KeepHp:F1}");
        Assert.True(sim.Waves.KeepHp < sim.Waves.KeepMaxHp - 20.0, $"Expected raiders to traverse East breaches and damage Keep, keepHp={sim.Waves.KeepHp:F1}");
    }

    [Fact]
    public async Task Concurrent_and_rapid_wall_impacts_never_duplicate_blocks_or_corrupt_wall_data()
    {
        var sim = new SiegeSimulation(7);

        // 1. Stale snapshot must be rejected by TryCommitImpact
        var stale = sim.Wall.ComputeImpact(new Vector3d(0.0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 3.0), 5.0, 701, sim.Terrain);
        sim.Wall.AddBlock(new Vector3d(200.0, 200.0, SiegeTerrain.ValleyZ + 3.8), sim.Terrain);
        Assert.False(sim.Wall.TryCommitImpact(stale), "TryCommitImpact must reject stale wall snapshot after version bump");

        // 2. Four concurrent ApplyImpact calls on the same wall section must serialize cleanly with unique IDs and closed meshes
        var hits = new[]
        {
            new Vector3d(-4.0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 3.5),
            new Vector3d(0.0,  SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 3.5),
            new Vector3d(4.0,  SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 3.5),
            new Vector3d(0.0,  SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 6.5)
        };
        var tasks = hits.Select((pt, idx) => Task.Run(() => sim.Wall.ApplyImpact(pt, 5.2, 800 + idx, sim.Terrain))).ToArray();
        var results = await Task.WhenAll(tasks);

        var blocks = sim.Wall.Blocks;
        Assert.Equal(blocks.Count, blocks.Select(b => b.Id).Distinct().Count());
        Assert.All(blocks, b => Assert.True(b.Mesh.IsClosed(), $"Block {b.Id} must remain closed manifold after concurrent impacts"));
        Assert.True(results.Sum(r => r.BreachedVolume) > 50.0);
    }

    [Fact]
    public void Idle_player_who_only_starts_waves_loses_the_siege()
    {
        var sim = new SiegeSimulation(7);
        const double dt = 0.05;
        double simTime = 0.0;

        while (simTime < 600.0 && sim.Waves.Phase != SiegePhase.Defeat)
        {
            if (sim.Waves.Phase == SiegePhase.Build)
                sim.Waves.StartNextWave(sim.Terrain, sim.Wall);

            sim.StepWater(dt);
            var ev = sim.StepBattle(dt);

            foreach (var rh in ev.RamHits)
            {
                var res = sim.Wall.ApplyImpact(rh.Target, rh.Radius, (int)(simTime * 30) + 17, sim.Terrain);
                sim.RecordImpact(res, ev);
            }
            foreach (var es in ev.EnemyShots)
            {
                var res = sim.Wall.ApplyImpact(es.Target, es.Radius, (int)(simTime * 30) + 53, sim.Terrain);
                sim.RecordImpact(res, ev);
            }

            simTime += dt;
        }

        output.WriteLine($"Idle siege: time={simTime:F1}s, phase={sim.Waves.Phase}, wave={sim.Waves.WaveNumber}, keepHp={sim.Waves.KeepHp:F1}, stone={sim.Waves.StoneBudget:F1}, aliveDefs={sim.Waves.AliveDefenderCount}, aliveEnemies={sim.Waves.AliveEnemyCount}, breaches=({sim.Nav.HasBreachAcrossWall(1)},{sim.Nav.HasBreachAcrossWall(2)},{sim.Nav.HasBreachAcrossWall(3)})");
        Assert.Equal(SiegePhase.Defeat, sim.Waves.Phase);
        Assert.True(sim.Waves.KeepHp <= 0.0);
        Assert.True(sim.Waves.StoneBudget < 600.0, $"Expected scarce stone < 600 m3, got {sim.Waves.StoneBudget:F1}");
    }

    [Fact]
    public void Staff_defenders_take_melee_damage_cannot_cross_walls_and_do_not_free_respawn()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        // 1. Defender killed by raiders stays dead (no free infinite respawn)
        var defPos = new Vector3d(0.0, 92.0, SiegeTerrain.Tier1Z);
        var def = new SiegeStaffDefender { Id = 1, Pos = defPos, HomePos = defPos, Charge = 0, ParryCooldown = 99.0, AttackCooldown = 99.0 };
        sim.Waves.Defenders.Add(def);
        for (int i = 0; i < 6; i++)
            sim.Waves.SpawnEnemy(EnemyKind.Raider, defPos + new Vector3d((i - 2.5) * 0.8, 2.0, 0.0), FlankDir.North);

        for (int i = 0; i < 90; i++) sim.StepBattle(0.05);
        Assert.False(def.Alive, "Outnumbered defender must die to melee damage");
        for (int i = 0; i < 120; i++) sim.StepBattle(0.05);
        Assert.False(def.Alive, "Dead defender must not respawn for free");

        // 2. Defender inside intact Wall Maria cannot clip outside chasing an enemy
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();
        var insideDef = new SiegeStaffDefender { Id = 2, Pos = new Vector3d(0.0, 102.0, SiegeTerrain.Tier1Z), HomePos = new Vector3d(0.0, 102.0, SiegeTerrain.Tier1Z) };
        sim.Waves.Defenders.Add(insideDef);
        sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(0.0, 120.0, SiegeTerrain.Tier1Z), FlankDir.North);
        for (int i = 0; i < 90; i++) sim.StepBattle(0.05);
        Assert.True(insideDef.Pos.xy.Length <= SiegeTerrain.OuterRadius, $"Defender clipped through intact Wall Maria to r={insideDef.Pos.xy.Length:F1}");
    }

    [Fact]
    public void Tower_notched_at_base_topples_toward_enemy_with_SolidFracture_rubble_and_measured_timing()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Enemies.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Archers.Clear();

        var tower = sim.Wall.Blocks.First(b => b.IsTower && b.Tier == 1);
        var towerCenter = tower.Bounds.Center;
        var outward = towerCenter.xy.Normalized;
        double baseZ = tower.Bounds.Min.z;

        // 0. Check intact tower stability & measure MassProperties cost
        var swStab = System.Diagnostics.Stopwatch.StartNew();
        bool intactStable = SiegeWall.CheckTowerStability(tower.Mesh, out double intactVol, out var intactCom, out _);
        swStab.Stop();
        Assert.True(intactStable, "Intact watchtower must be stable");

        // 1. Cut an enemy-facing notch at the tower base to extract a realistic chunk for SolidFracture benchmarking
        var notchCenter = new Vector3d(
            towerCenter.x + outward.x * 4.4,
            towerCenter.y + outward.y * 4.4,
            baseZ + 2.4);
        var crater = SiegeWall.CreateCraterSolid(notchCenter, radius: 5.4, seed: 4242);

        var swBool = System.Diagnostics.Stopwatch.StartNew();
        var interOp = new ExactMeshBoolean(tower.Mesh, crater, ExactMeshBoolean.Operations.Intersection) { TrackFaceProvenance = true };
        Assert.True(interOp.Compute() && interOp.Status == ExactMeshBoolean.BooleanStatus.Success && interOp.Result.TriangleCount > 0);
        swBool.Stop();
        var chunk = interOp.Result;
        double chunkVol = MeshMeasurements.VolumeArea(chunk, chunk.TriangleIndices(), chunk.GetVertex).x;
        var seeds = SolidFracture.ImpactSeeds(chunk, notchCenter, 6.5, count: 5, randomSeed: 4242);
        Assert.True(seeds.Count >= 2);

        // 1a. Measure flat SolidFracture (Roughness = 0.0)
        var swFlat = System.Diagnostics.Stopwatch.StartNew();
        var fracFlat = new SolidFracture(chunk, seeds) { InteriorGroupID = WallBlock.GroupFreshBreak, MinPieceFraction = 0.02, Roughness = 0.0, RoughnessSize = 0.22, RoughnessSeed = 4242 };
        bool okFlat = fracFlat.Compute();
        swFlat.Stop();
        Assert.True(okFlat && fracFlat.Status == SolidFractureStatus.Success, $"Flat SolidFracture failed: {fracFlat.Status} ({fracFlat.Error})");
        double flatVolSum = fracFlat.Pieces.Sum(p => p.Volume);
        Assert.True(Math.Abs(flatVolSum - chunkVol) < 0.5, $"Flat SolidFracture volume mismatch: {Math.Abs(flatVolSum - chunkVol):F4}");
        Assert.All(fracFlat.Pieces, p => Assert.True(p.Mesh.IsClosed()));
        Assert.NotEmpty(fracFlat.Contacts);

        // 1b. Measure rough SolidFracture (Roughness = 0.025)
        var swRough = System.Diagnostics.Stopwatch.StartNew();
        var fracRough = new SolidFracture(chunk, seeds) { InteriorGroupID = WallBlock.GroupFreshBreak, MinPieceFraction = 0.02, Roughness = 0.025, RoughnessSize = 0.22, RoughnessSeed = 4242 };
        bool okRough = fracRough.Compute();
        swRough.Stop();
        Assert.True(okRough && fracRough.Status == SolidFractureStatus.Success, $"Rough SolidFracture failed: {fracRough.Status} ({fracRough.Error})");
        double roughVolSum = fracRough.Pieces.Sum(p => p.Volume);
        Assert.All(fracRough.Pieces, p => Assert.True(p.Mesh.IsClosed()));

        // Print SolidFracture timings first so they are always visible
        output.WriteLine($"1-Tower Trial: intactVol={intactVol:F1}m3, intactComZ={intactCom.z:F2}, stabMs={swStab.Elapsed.TotalMilliseconds:F2}ms, chunkBoolMs={swBool.Elapsed.TotalMilliseconds:F1}ms, chunkVol={chunkVol:F1}m3");
        output.WriteLine($"SolidFracture flat  (r=0.000): {swFlat.Elapsed.TotalMilliseconds:F1}ms, pieces={fracFlat.Pieces.Count}, contacts={fracFlat.Contacts.Count}, volDiff={Math.Abs(flatVolSum - chunkVol):F4}m3");
        output.WriteLine($"SolidFracture rough (r=0.025): {swRough.Elapsed.TotalMilliseconds:F1}ms, pieces={fracRough.Pieces.Count}, contacts={fracRough.Contacts.Count}, volDiff={Math.Abs(roughVolSum - chunkVol):F4}m3");

        // 2. Hit the enemy-facing outer base of the 11x11m tower (2 Trebuchet shots across the outer corners) -> tower must topple outward toward enemies!
        var tangent = new Vector2d(-outward.y, outward.x);
        var enemyAtBase = sim.Waves.SpawnEnemy(
            EnemyKind.Raider,
            new Vector3d(towerCenter.x + outward.x * 12.0, towerCenter.y + outward.y * 12.0, SiegeTerrain.Tier1Z),
            tower.Flank);

        var notchLeft = new Vector3d(towerCenter.x + outward.x * 2.8 + tangent.x * 3.2, towerCenter.y + outward.y * 2.8 + tangent.y * 3.2, baseZ + 2.2);
        var notchRight = new Vector3d(towerCenter.x + outward.x * 2.8 - tangent.x * 3.2, towerCenter.y + outward.y * 2.8 - tangent.y * 3.2, baseZ + 2.2);

        var swFull = System.Diagnostics.Stopwatch.StartNew();
        var res1 = sim.Wall.ApplyImpact(notchLeft, radius: 6.2, seed: 4242, sim.Terrain);
        var res2 = res1.Rubble.Any(r => r.IsTopple) ? res1 : sim.Wall.ApplyImpact(notchRight, radius: 6.2, seed: 4243, sim.Terrain);
        swFull.Stop();

        var toppleRes = res1.Rubble.Any(r => r.IsTopple) ? res1 : res2;
        var topple = toppleRes.Rubble.FirstOrDefault(r => r.IsTopple);
        if (topple == null)
        {
            var rem = sim.Wall.Blocks.FirstOrDefault(b => b.Id == tower.Id || (b.IsTower && b.IsDamaged));
            if (rem != null)
            {
                bool st = SiegeWall.CheckTowerStability(rem.Mesh, out double rv, out var rcom, out var rdir);
                var baseVerts = rem.Mesh.Vertices().Where(v => v.z <= rem.Mesh.CachedBounds.Min.z + 0.70).ToList();
                double minRad = baseVerts.Min(v => (v.xy - towerCenter.xy).Dot(outward));
                double maxRad = baseVerts.Max(v => (v.xy - towerCenter.xy).Dot(outward));
                double comRad = (rcom.xy - towerCenter.xy).Dot(outward);
                output.WriteLine($"After notch: id={rem.Id}, vol={rv:F1}, stable={st}, comRad={comRad:F2}, baseRad=[{minRad:F2}..{maxRad:F2}], baseVerts={baseVerts.Count}, minZ={rem.Mesh.CachedBounds.Min.z:F2}, dir=({rdir.x:F2},{rdir.y:F2})");
                output.WriteLine($"res1: rem={res1.RemovedBlockIds.Count} add={res1.AddedOrUpdatedBlocks.Count} vol={res1.BreachedVolume:F1} | res2: rem={res2.RemovedBlockIds.Count} add={res2.AddedOrUpdatedBlocks.Count} vol={res2.BreachedVolume:F1}");
            }
        }
        Assert.NotNull(topple);
        double dotOut = new Vector2d(topple.ToppleDir.x, topple.ToppleDir.y).Normalized.Dot(outward);

        var ev = new SiegeStepEvents();
        if (res1 != toppleRes) sim.RecordImpact(res1, ev);
        sim.RecordImpact(toppleRes, ev);

        Assert.NotEmpty(sim.PendingTowerFalls);
        for (int i = 0; i < 40; i++) sim.StepBattle(0.05); // wait for landing (~2.0 s > 1.45 s)

        output.WriteLine($"Full topple hit: totalMs={swFull.Elapsed.TotalMilliseconds:F1}ms, internalMs={toppleRes.ElapsedMs:F1}ms, dotOut={dotOut:F3}, toppleDir=({topple.ToppleDir.x:F2},{topple.ToppleDir.y:F2}), breachSites={sim.Wall.BreachSites.Count}, enemyAlive={enemyAtBase.Alive}");

        Assert.True(dotOut > 0.3, $"Notched tower should topple outward toward enemy (dotOut={dotOut:F3})");
        Assert.NotEmpty(sim.Wall.BreachSites);
        Assert.False(enemyAtBase.Alive, "Toppling tower must crush enemy standing in its enemy-side landing zone");
    }

    [Fact]
    public void Trebuchet_has_5s_reload_between_player_volleys()
    {
        var sim = new SiegeSimulation(7);
        Assert.True(sim.CanFireTrebuchet);
        Assert.Equal(0.0, sim.TrebuchetReloadRemaining);

        Assert.True(sim.TryConsumeTrebuchetReload());
        Assert.False(sim.CanFireTrebuchet);
        Assert.Equal(SiegeSimulation.TrebuchetReloadSeconds, sim.TrebuchetReloadRemaining, 3);
        Assert.False(sim.TryConsumeTrebuchetReload());

        for (int i = 0; i < 90; i++) sim.StepBattle(0.05); // 4.5 s
        Assert.False(sim.CanFireTrebuchet);
        Assert.True(sim.TrebuchetReloadRemaining > 0.4);
        Assert.False(sim.TryConsumeTrebuchetReload());

        for (int i = 0; i < 12; i++) sim.StepBattle(0.05); // +0.6 s = 5.1 s total
        Assert.True(sim.CanFireTrebuchet);
        Assert.Equal(0.0, sim.TrebuchetReloadRemaining);
        Assert.True(sim.TryConsumeTrebuchetReload());
    }

    [Fact]
    public void Guard_costs_50_counter_attack_costs_150_and_warhorn_relic_stays_free()
    {
        var sim = new SiegeSimulation(7);
        Assert.Equal(50.0, SiegeWaveDirector.StaffDefenderCost);
        Assert.Equal(150.0, SiegeWaveDirector.CounterAttackCost);
        Assert.Equal(150.0, sim.Waves.Progression.CounterAttackCost);

        sim.Waves.StoneBudget = 49.0;
        var (_, okGuardLow) = sim.DeployOrRallyStaffDefender(new Vector3d(0, 60, SiegeTerrain.Tier2Z));
        Assert.False(okGuardLow);
        Assert.Equal(49.0, sim.Waves.StoneBudget, 3);

        sim.Waves.StoneBudget = 50.0;
        var (spawned, okGuard) = sim.DeployOrRallyStaffDefender(new Vector3d(0, 60, SiegeTerrain.Tier2Z));
        Assert.True(spawned);
        Assert.True(okGuard);
        Assert.Equal(0.0, sim.Waves.StoneBudget, 3);

        sim.Waves.StoneBudget = 149.0;
        var (_, okCaLow) = sim.LaunchCounterAttack();
        Assert.False(okCaLow);
        Assert.Equal(149.0, sim.Waves.StoneBudget, 3);

        sim.Waves.StoneBudget = 150.0;
        var (_, okCa) = sim.LaunchCounterAttack();
        Assert.True(okCa);
        Assert.Equal(0.0, sim.Waves.StoneBudget, 3);

        sim.Waves.Progression.GrantRelicFor(EnemyKind.BossWarlord, sim.Waves);
        sim.Waves.StoneBudget = 0.0;
        var (_, okFree) = sim.LaunchCounterAttack();
        Assert.True(okFree);
        Assert.Equal(0.0, sim.Waves.StoneBudget, 3);
        Assert.False(sim.Waves.Progression.FreeCounterAttackReady);
    }

    [Fact]
    public void Stalled_enemy_in_front_of_intact_wall_hacks_3m_crater_every_8s()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        var raider = sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(0.0, SiegeTerrain.OuterRadius + 6.0, SiegeTerrain.Tier1Z), FlankDir.North);
        var hits = new List<WallImpactRequest>();

        // First let the raider slide along Wall Maria until it comes to rest (StuckTimer advancing past 0.5 s)
        for (int i = 0; i < 200 && raider.StuckTimer < 0.5; i++)
        {
            var ev = sim.StepBattle(0.05);
            Assert.Empty(ev.RamHits);
        }
        Assert.True(raider.StuckTimer >= 0.5, $"Expected raider to stall against intact Wall Maria, stuck={raider.StuckTimer:F2}");
        Assert.True(raider.Pos.xy.Length >= SiegeTerrain.OuterRadius + 1.0);

        // Next 7.0 s (~7.5 s stationary) -> no hack yet
        for (int i = 0; i < 140; i++)
        {
            var ev = sim.StepBattle(0.05);
            hits.AddRange(ev.RamHits);
        }
        Assert.Empty(hits);

        // Next 1.0 s (~8.5 s stationary) -> first 3 m crater hack!
        for (int i = 0; i < 20; i++)
        {
            var ev = sim.StepBattle(0.05);
            hits.AddRange(ev.RamHits);
        }
        output.WriteLine($"First hack: pos=({raider.Pos.x:F2},{raider.Pos.y:F2}), r={raider.Pos.xy.Length:F2}, count={hits.Count}");
        Assert.Single(hits);
        Assert.Equal(3.0, hits[0].Radius, 3);
        Assert.True(hits[0].Target.xy.Length <= SiegeTerrain.OuterRadius + 14.0);

        // Repeats every 8 s if wall is still intact
        hits.Clear();
        for (int i = 0; i < 170; i++)
        {
            var ev = sim.StepBattle(0.05);
            hits.AddRange(ev.RamHits);
        }
        Assert.Single(hits);
        Assert.Equal(3.0, hits[0].Radius, 3);

        // Confirm applying emitted 3 m hacks breaches Wall Maria and lets the raider walk inside!
        int seed = 300;
        for (int i = 0; i < 1600 && raider.Pos.xy.Length >= SiegeTerrain.OuterRadius - 4.0; i++)
        {
            var ev = sim.StepBattle(0.05);
            foreach (var rh in ev.RamHits)
            {
                Assert.Equal(3.0, rh.Radius, 3);
                var res = sim.Wall.ApplyImpact(rh.Target, rh.Radius, seed++, sim.Terrain);
                sim.RecordImpact(res, ev);
            }
        }
        output.WriteLine($"After hack loop: r={raider.Pos.xy.Length:F2}, breachedVol={sim.TotalBreachedVolume:F1}, breachT1={sim.Nav.HasBreachAcrossWall(1)}, hacksApplied={seed - 300}");
        Assert.True(sim.TotalBreachedVolume > 50.0, $"Expected 3 m wall-hack craters to breach masonry, got {sim.TotalBreachedVolume:F1}");
        Assert.True(raider.Pos.xy.Length < SiegeTerrain.OuterRadius - 4.0, $"Expected stalled raider to tunnel through Wall Maria, still at r={raider.Pos.xy.Length:F2}");
    }

    [Fact]
    public void Raycast_hits_notched_mesh_so_clickable_4_6m_shots_topple_tower()
    {
        var sim = new SiegeSimulation(7);
        var tower = sim.Wall.Blocks.First(b => b.IsTower && b.Tier == 1);
        var center = tower.Bounds.Center;
        var outward = center.xy.Normalized;
        var tangent = new Vector2d(-outward.y, outward.x);
        double baseZ = tower.Bounds.Min.z;

        // Cast a camera ray at the lower outer face of the watchtower
        var camPos = new Vector3d(center.x + outward.x * 40.0, center.y + outward.y * 40.0, baseZ + 1.8);
        var centerDir = (new Vector3d(center.x, center.y, baseZ + 1.8) - camPos).Normalized;
        var leftDir = (new Vector3d(center.x + tangent.x * 2.6, center.y + tangent.y * 2.6, baseZ + 1.8) - camPos).Normalized;
        var rightDir = (new Vector3d(center.x - tangent.x * 2.6, center.y - tangent.y * 2.6, baseZ + 1.8) - camPos).Normalized;

        var hit1 = sim.Wall.Raycast(camPos, centerDir, 120.0);
        Assert.NotNull(hit1);
        Assert.Equal(tower.Id, hit1.Value.BlockId);
        double dist1 = hit1.Value.Point.Distance(camPos);

        var res1 = sim.Wall.ApplyImpact(hit1.Value.Point, SiegeSimulation.DefaultCraterRadius, 910, sim.Terrain);
        sim.RecordImpact(res1);
        bool toppled = res1.Rubble.Any(r => r.IsTopple);
        output.WriteLine($"Shot 1 at dist={dist1:F2}m: breached={res1.BreachedVolume:F1}m3, toppled={toppled}");

        if (!toppled)
        {
            // Re-casting the SAME ray must now travel INSIDE the carved notch (strictly deeper than the old AABB face!)
            var deepenCheck = sim.Wall.Raycast(camPos, centerDir, 120.0);
            Assert.NotNull(deepenCheck);
            double distDeep = deepenCheck.Value.Point.Distance(camPos);
            output.WriteLine($"Mesh raycast deepening: dist1={dist1:F2}m, distDeep={distDeep:F2}m, delta={distDeep - dist1:F2}m");
            Assert.True(distDeep > dist1 + 1.5, $"Expected raycast after notch to penetrate deeper than old AABB face (dist1={dist1:F2}, distDeep={distDeep:F2})");
        }

        // Shots 2 and 3 strictly at clickable raycast points on the tower's lower outer face
        var nextRays = new[] { leftDir, rightDir };
        int shotsFired = 1;
        foreach (var dir in nextRays)
        {
            if (toppled || shotsFired >= 3) break;
            var hit = sim.Wall.Raycast(camPos, dir, 120.0);
            Assert.NotNull(hit);
            shotsFired++;
            var res = sim.Wall.ApplyImpact(hit.Value.Point, SiegeSimulation.DefaultCraterRadius, 910 + shotsFired, sim.Terrain);
            sim.RecordImpact(res);
            toppled = res.Rubble.Any(r => r.IsTopple);
            output.WriteLine($"Shot {shotsFired} at dist={hit.Value.Point.Distance(camPos):F2}m: breached={res.BreachedVolume:F1}m3, toppled={toppled}");
        }

        if (!toppled)
        {
            var rem = sim.Wall.Blocks.FirstOrDefault(b => b.IsTower && b.IsDamaged);
            if (rem != null)
            {
                bool st = SiegeWall.CheckTowerStability(rem.Mesh, out double rv, out var rcom, out var rdir);
                var baseVerts = rem.Mesh.Vertices().Where(v => v.z <= rem.Mesh.CachedBounds.Min.z + 0.70).ToList();
                double minRad = baseVerts.Min(v => (v.xy - center.xy).Dot(outward));
                double maxRad = baseVerts.Max(v => (v.xy - center.xy).Dot(outward));
                double comRad = (rcom.xy - center.xy).Dot(outward);
                output.WriteLine($"Still standing: vol={rv:F1}, stable={st}, comRad={comRad:F2}, baseRad=[{minRad:F2}..{maxRad:F2}], baseVerts={baseVerts.Count}");
            }
        }

        Assert.True(toppled, $"Expected 2-3 clickable radius 4.6 m shots to topple the watchtower (shots={shotsFired})");
    }

    [Fact]
    public void Falling_tower_deals_damage_on_landing_at_tower_height_reach_and_exposes_tip_direction()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        var tower = sim.Wall.Blocks.First(b => b.IsTower && b.Tier == 1);
        var center = tower.Bounds.Center;
        var outward = center.xy.Normalized;
        double towerH = tower.Bounds.Max.z - tower.Bounds.Min.z;
        double baseZ = tower.Bounds.Min.z;

        // Place a heavy BatteringRam right at full tower-height reach outward along the tipping path
        var targetPos = new Vector3d(center.x + outward.x * towerH, center.y + outward.y * towerH, SiegeTerrain.Tier1Z);
        var enemy = sim.Waves.SpawnEnemy(EnemyKind.BatteringRam, targetPos, tower.Flank);

        // First notch must populate Stability with outward TipDirection & TowerHeight
        var camPos = new Vector3d(center.x + outward.x * 40.0, center.y + outward.y * 40.0, baseZ + 1.8);
        var centerDir = (new Vector3d(center.x, center.y, baseZ + 1.8) - camPos).Normalized;
        var hit1 = sim.Wall.Raycast(camPos, centerDir, 120.0);
        Assert.NotNull(hit1);
        var r1 = sim.Wall.ApplyImpact(hit1.Value.Point, SiegeSimulation.DefaultCraterRadius, 920, sim.Terrain);
        sim.RecordImpact(r1);
        bool toppled = r1.Rubble.Any(p => p.IsTopple);

        if (!toppled)
        {
            var damagedTower = sim.Wall.Blocks.First(b => b.IsTower && b.IsDamaged);
            Assert.NotNull(damagedTower.Stability);
            var st = damagedTower.Stability.Value;
            output.WriteLine($"After shot 1: stress={st.StressFraction:F2}, minMargin={st.MinEdgeMargin:F2}, tipDotOut={st.TipDirection.Dot(outward):F2}, h={st.TowerHeight:F1}");
            Assert.True(st.TowerHeight > 15.0);
            Assert.True(st.TipDirection.Length > 0.99);

            // Second & third clickable shots to finish toppling; place fresh enemy before the shot so earlier crater breach doesn't pre-kill it
            var tangent = new Vector2d(-outward.y, outward.x);
            foreach (double side in new[] { 2.6, -2.6 })
            {
                if (toppled) break;
                sim.Waves.Enemies.Clear();
                enemy = sim.Waves.SpawnEnemy(EnemyKind.BatteringRam, targetPos, tower.Flank);
                var dir = (new Vector3d(center.x + tangent.x * side, center.y + tangent.y * side, baseZ + 1.8) - camPos).Normalized;
                var hit = sim.Wall.Raycast(camPos, dir, 120.0);
                Assert.NotNull(hit);
                var r = sim.Wall.ApplyImpact(hit.Value.Point, SiegeSimulation.DefaultCraterRadius, side > 0 ? 921 : 922, sim.Terrain);
                sim.RecordImpact(r);
                toppled = r.Rubble.Any(p => p.IsTopple);
            }
        }

        Assert.True(toppled);
        Assert.Single(sim.PendingTowerFalls);
        var fall = sim.PendingTowerFalls[0];
        Assert.True(fall.TowerHeight > 15.0);
        Assert.True(fall.ToppleDir.xy.Normalized.Dot(outward) > 0.3, $"Expected outward topple dir, got dot={fall.ToppleDir.xy.Normalized.Dot(outward):F2}");
        Assert.True(fall.LandingPoint.xy.Distance(center.xy) > towerH - 3.5);
        // Place the target enemy at the actual full tower-height landing point right after the toppling shot
        // (the tower is still falling so it must not be damaged yet).
        sim.Waves.Enemies.Clear();
        enemy = sim.Waves.SpawnEnemy(EnemyKind.BatteringRam, fall.LandingPoint, tower.Flank);
        double hpBeforeFall = enemy.Hp;
        Assert.True(enemy.Alive, "Falling tower must not deal crush damage until it lands");

        // After stepping 1.75 s (> TowerFallDuration), tower lands and crushes the enemy at tower-height reach!
        var landingImpacts = new List<Vector3d>();
        for (int i = 0; i < 35; i++)
        {
            var ev = sim.StepBattle(0.05);
            landingImpacts.AddRange(ev.CrushImpacts);
        }
        output.WriteLine($"Landing: reach={fall.LandingPoint.xy.Distance(center.xy):F1}m (towerH={towerH:F1}m), enemyDist={enemy.Pos.xy.Distance(fall.LandingPoint.xy):F1}m, hp={enemy.Hp:F0}/{hpBeforeFall:F0}, alive={enemy.Alive}");
        Assert.Empty(sim.PendingTowerFalls);
        Assert.NotEmpty(landingImpacts);
        Assert.True(enemy.Hp < hpBeforeFall - 200.0 || !enemy.Alive, $"Falling tower must crush enemies at tower-height reach on landing (hp={enemy.Hp:F0}/{hpBeforeFall:F0})");
    }

    [Fact]
    public void Citadel_district_warns_immediately_when_enemies_enter_before_it_falls()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        sim.Waves.Enemies.Clear();

        var citadel = sim.Waves.Districts.First(d => d.Id == 5);
        Assert.False(sim.Waves.CitadelUnderThreat);

        // Place one Raider inside Citadel district 5 -> alarm must fire on the VERY first step while control is still high!
        var raider = sim.Waves.SpawnEnemy(EnemyKind.Raider, citadel.Center + new Vector3d(4.0, 0.0, 0.0), FlankDir.North);
        var ev1 = sim.StepBattle(1.0 / 30.0);
        Assert.True(sim.Waves.CitadelUnderThreat);
        Assert.True(ev1.CitadelIntrusionAlarm);
        Assert.Contains(ev1.Toasts, t => t.Contains("ALARM") && t.Contains("Zitadelle"));
        Assert.True(citadel.Control > 0.95, $"Alarm must fire well before Citadel falls, got control={citadel.Control:F2}");
        Assert.Equal(SiegePhase.WaveActive, sim.Waves.Phase);

        // Alarm repeats periodically while occupied (~3.5 s)
        int repeats = 0;
        for (int i = 0; i < 80; i++) // 4.0 s
        {
            raider.Pos = citadel.Center + new Vector3d(4.0, 0.0, 0.0);
            var ev = sim.StepBattle(0.05);
            if (ev.CitadelIntrusionAlarm) repeats++;
        }
        Assert.True(repeats >= 1, $"Expected periodic Citadel alarm repeat while occupied, got {repeats}");

        // Clears immediately when enemies leave / die
        raider.Alive = false;
        sim.StepBattle(1.0 / 30.0);
        Assert.False(sim.Waves.CitadelUnderThreat);
        Assert.Equal(0, sim.Waves.CitadelEnemiesInside);
    }

    [Fact]
    public void Feature1_Notched_tower_exposes_live_tipping_preview_and_player_trap_bonus()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        var tower = sim.Wall.Blocks.First(b => b.IsTower && b.Tier == 1);
        var center = tower.Bounds.Center;
        var outward = center.xy.Normalized;
        double baseZ = tower.Bounds.Min.z;

        // First player-triggered notch leaves tower standing with live tipping preview
        var hitPt = new Vector3d(center.x + outward.x * 3.0, center.y + outward.y * 3.0, baseZ + 1.8);
        var r1 = sim.Wall.ApplyImpact(hitPt, SiegeSimulation.DefaultCraterRadius, 1201, sim.Terrain, isPlayerShot: true);
        sim.RecordImpact(r1);
        Assert.True(r1.IsPlayerTriggered);

        bool toppled = r1.Rubble.Any(p => p.IsTopple);
        if (!toppled)
        {
            var stressed = sim.Wall.GetStressedTowers(0.15);
            Assert.NotEmpty(stressed);
            var (_, info) = stressed.First();
            Assert.True(info.StressFraction >= 0.15 && info.StressFraction < 1.0);
            Assert.True(info.TipDirection.Length > 0.99);
            Assert.True(info.TowerHeight > 15.0);

            var tangent = new Vector2d(-outward.y, outward.x);
            foreach (double side in new[] { 2.5, -2.5 })
            {
                if (toppled) break;
                var p = new Vector3d(center.x + outward.x * 2.2 + tangent.x * side, center.y + outward.y * 2.2 + tangent.y * side, baseZ + 1.8);
                var r = sim.Wall.ApplyImpact(p, SiegeSimulation.DefaultCraterRadius, side > 0 ? 1202 : 1203, sim.Terrain, isPlayerShot: true);
                sim.RecordImpact(r);
                toppled = r.Rubble.Any(x => x.IsTopple);
            }
        }

        Assert.True(toppled);
        Assert.Single(sim.PendingTowerFalls);
        var fall = sim.PendingTowerFalls[0];
        Assert.True(fall.IsPlayerTriggered);

        // Place an enemy at the landing zone and step past fall duration
        double stoneBefore = sim.Waves.StoneBudget;
        sim.Waves.SpawnEnemy(EnemyKind.BatteringRam, fall.LandingPoint, tower.Flank);
        var toasts = new List<string>();
        for (int i = 0; i < 35; i++)
        {
            var ev = sim.StepBattle(0.05);
            toasts.AddRange(ev.Toasts);
        }

        Assert.Empty(sim.PendingTowerFalls);
        Assert.True(sim.Waves.StoneBudget >= stoneBefore + 40.0, $"Expected +40 m3 player trap bonus, got {sim.Waves.StoneBudget - stoneBefore:F1}");
        Assert.Contains(toasts, t => t.Contains("Falle ausgelöst"));
    }

    [Fact]
    public void Feature2_Topple_rubble_forms_ramp_slows_enemies_and_is_dig_salvageable()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        var moundPt = new Vector2d(0.0, 56.0);
        double groundBefore = sim.Terrain.SampleHeight(moundPt.x, moundPt.y);
        double rubbleBefore = sim.Terrain.SampleRubble(moundPt.x, moundPt.y);

        sim.Terrain.AddRubbleMound(moundPt, radius: 9.0, volume: 220.0);

        double rubbleAfter = sim.Terrain.SampleRubble(moundPt.x, moundPt.y);
        double groundAfter = sim.Terrain.SampleHeight(moundPt.x, moundPt.y);
        Assert.True(rubbleAfter > rubbleBefore + 0.5, $"Expected rubble mound depth > 0.5m, got {rubbleAfter:F2}");
        Assert.True(groundAfter > groundBefore + 0.5);

        // Enemies crossing a rubble mound move slower than on clear ground
        var clearSim = new SiegeSimulation(7, SiegeMode.Toybox);
        clearSim.Waves.Archers.Clear();
        clearSim.Waves.Defenders.Clear();
        clearSim.Waves.Enemies.Clear();

        var eRubble = sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(moundPt.x, moundPt.y + 4.0, groundAfter), FlankDir.North);
        var eClear = clearSim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(moundPt.x, moundPt.y + 4.0, groundBefore), FlankDir.North);
        double startYR = eRubble.Pos.y;
        double startYC = eClear.Pos.y;

        for (int i = 0; i < 20; i++)
        {
            sim.StepBattle(0.05);
            clearSim.StepBattle(0.05);
        }

        double distRubble = startYR - eRubble.Pos.y;
        double distClear = startYC - eClear.Pos.y;
        output.WriteLine($"Rubble mound: h={rubbleAfter:F2}m, distRubble={distRubble:F2}m vs distClear={distClear:F2}m");
        Assert.True(distRubble < distClear, $"Expected rubble to slow enemy ({distRubble:F2}m vs {distClear:F2}m)");

        // Toybox rubble is dig-salvageable into StoneBudget
        double stoneBefore = sim.Waves.StoneBudget;
        sim.Waves.RecordRubbleSalvage(12.0);
        sim.RecordRubbleSettled(20.0);
        Assert.True(sim.Waves.TotalRubbleSalvaged >= 12.0);
        Assert.True(sim.Waves.StoneBudget > stoneBefore);
    }

    [Fact]
    public void Feature3_Intact_walls_dam_water_and_breach_triggers_spillway_surge()
    {
        static int ToCell(double w) =>
            Math.Clamp((int)Math.Floor((w + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize), 0, SiegeWater.Cells - 1);

        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        // Pick a lower cardinal wall segment on the north flank
        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        var gatePos = northGate.Bounds.Center;
        var outDir = new Vector2d(0.0, 1.0);

        // Water barrier must exist on intact wall cells
        bool hasBarrier = false;
        for (int i = -2; i <= 2; i++)
        {
            int cx = ToCell(gatePos.x + i * 2.0);
            int cy = ToCell(gatePos.y);
            if (sim.Water.IsWallBarrier(cx, cy)) { hasBarrier = true; break; }
        }
        Assert.True(hasBarrier, "Expected intact wall cells to act as water barriers");

        // Pond water on the outer side of the wall (inside DetectAndTriggerSpillwaySurge 15 m radius)
        for (double ox = -12.0; ox <= 12.0; ox += 4.0)
        {
            for (double oy = 6.0; oy <= 12.0; oy += 2.0)
            {
                int cx = ToCell(gatePos.x + ox * outDir.y);
                int cy = ToCell(gatePos.y + oy);
                sim.Water.Depth[cx, cy] = 3.5;
            }
        }

        // Put a PowderRunner on the dry inside side of the breach
        var innerPos = new Vector3d(gatePos.x, gatePos.y - 8.0, sim.Terrain.SampleHeight(gatePos.x, gatePos.y - 8.0));
        var runner = sim.Waves.SpawnEnemy(EnemyKind.PowderRunner, innerPos, FlankDir.North);
        double hpBefore = runner.Hp;

        var ev = new SiegeStepEvents();
        var impact = sim.Wall.ApplyImpact(new Vector3d(gatePos.x, gatePos.y, northGate.Bounds.Min.z + 2.5), 6.2, 1301, sim.Terrain, isPlayerShot: true);
        sim.RecordImpact(impact, ev);

        output.WriteLine($"Spillway surges={ev.SpillwaySurges.Count}, runnerHp={runner.Hp:F0}/{hpBefore:F0}, wet={runner.FuseWet}");
        Assert.NotEmpty(ev.SpillwaySurges);
        Assert.True(runner.Hp < hpBefore || !runner.Alive || runner.FuseWet);
    }

    [Fact]
    public void Feature4_Visibility2d_blocks_intact_walls_and_opens_breach_sightlines()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        Assert.True(sim.Visibility.UsedExactVisibility2d, "Expected geometry3Sharp Visibility2d to be active");
        output.WriteLine($"Visibility2d initial rebuild: {sim.Visibility.LastRebuildMs:F2} ms");

        var eye = new Vector2d(0.0, 0.0);
        var outsideNorth = new Vector2d(0.0, 72.0);
        Assert.False(sim.Visibility.HasLineOfSight(eye, outsideNorth), "Intact north wall must block Keep sightline");

        // Breach the north gate
        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        var impact = sim.Wall.ApplyImpact(new Vector3d(0.0, SiegeTerrain.ToyboxOuterRadius, northGate.Bounds.Min.z + 2.5), 6.2, 1401, sim.Terrain, isPlayerShot: true);
        sim.RecordImpact(impact);

        output.WriteLine($"Visibility2d post-breach rebuild: {sim.Visibility.LastRebuildMs:F2} ms");
        Assert.True(sim.Visibility.HasLineOfSight(eye, outsideNorth), "Open north breach must unlock Keep sightline");

        // Enemy catapult with open LOS can fire directly at the Keep (IsDirectKeepShot = true)
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        sim.Waves.Enemies.Clear();
        sim.Waves.Catapults.Clear();
        sim.Waves.Catapults.Add(new EnemyCatapult
        {
            Id = 99,
            Flank = FlankDir.North,
            Pos = new Vector3d(0.0, 72.0, sim.Terrain.SampleHeight(0.0, 72.0)),
            Cooldown = 0.05,
            Hp = 200.0,
            Alive = true
        });
        var stepEv = sim.StepBattle(0.1);
        Assert.Contains(stepEv.EnemyShots, s => s.IsDirectKeepShot);

        // Keep archer firing through the breach deals 1.35x damage (6.0 * 1.35 = 8.1 vs base 6.0)
        sim.Waves.Catapults.Clear();
        sim.Waves.Enemies.Clear();
        var target = sim.Waves.SpawnEnemy(EnemyKind.BatteringRam, new Vector3d(0.0, 62.0, sim.Terrain.SampleHeight(0.0, 62.0)), FlankDir.North);
        double ramHp = target.Hp;
        sim.Waves.Archers.Add(new ArcherSlot
        {
            BlockId = -1,
            Tier = 3,
            Flank = FlankDir.North,
            Pos = new Vector3d(0.0, 4.0, sim.Terrain.KeepBaseZ + 12.0),
            Cooldown = 0.01,
            Active = true
        });
        for (int i = 0; i < 4; i++) sim.StepBattle(0.05);
        double dmgDealt = ramHp - target.Hp;
        output.WriteLine($"Breach-fire archer dmg={dmgDealt:F1}");
        Assert.True(Math.Abs(dmgDealt - 8.1) < 0.05, $"Expected 1.35x breach-fire bonus (8.1 dmg), got {dmgDealt:F1}");
    }

    [Fact]
    public void Feature5_AddBlock_fits_contrasting_buttress_plug_and_clears_breach_marker()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        var breachPos = new Vector3d(0.0, SiegeTerrain.ToyboxOuterRadius, northGate.Bounds.Min.z + 2.5);

        var impact = sim.Wall.ApplyImpact(breachPos, 5.5, 1501, sim.Terrain, isPlayerShot: false);
        sim.RecordImpact(impact);
        Assert.Contains(sim.Wall.BreachSites, s => s.Pos.xy.Distance(breachPos.xy) < 6.0);

        var timberPlug = sim.PlaceBlock(breachPos, forceBasalt: false);
        Assert.True(timberPlug.IsRepairPatch);
        Assert.True(timberPlug.Mesh.IsClosed());
        Assert.Contains(timberPlug.Mesh.TriangleIndices(), t => timberPlug.Mesh.GetTriangleGroup(t) == WallBlock.GroupRepairTimber);
        Assert.DoesNotContain(sim.Wall.BreachSites, s => s.Pos.xy.Distance(breachPos.xy) < 6.0);

        // Basalt plug uses contrasting GroupRepairBasalt
        var southGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.South);
        var basaltPlug = sim.PlaceBlock(southGate.Bounds.Center, forceBasalt: true);
        Assert.True(basaltPlug.IsRepairPatch);
        Assert.True(basaltPlug.Mesh.IsClosed());
        Assert.Contains(basaltPlug.Mesh.TriangleIndices(), t => basaltPlug.Mesh.GetTriangleGroup(t) == WallBlock.GroupRepairBasalt);
    }

    [Fact]
    public void Toybox_has_single_ring_heavy_roster_no_drafts_and_resealable_sluices()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);

        Assert.Equal(SiegeMode.Toybox, sim.Mode);
        Assert.All(sim.Wall.Blocks, b => Assert.Equal(1, b.Tier));
        Assert.Single(sim.Waves.Districts);
        Assert.Equal(5, sim.Waves.Districts[0].Id);
        Assert.True(sim.Waves.Progression.SuppressDrafts);
        Assert.False(sim.Waves.Progression.CanResealDams(false));

        // Start wave 1: compact heavy roster (no huge swarm of dots)
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        Assert.InRange(sim.Waves.AliveEnemyCount, 1, 14);
        Assert.Contains(sim.Waves.Enemies, e => SiegeWaveDirector.IsHeavyUnit(e.Kind) || e.Kind == EnemyKind.Sapper);

        // Dams can be breached AND resealed immediately in Toybox mode without district unlock
        sim.ToggleNorthwestDam();
        Assert.True(sim.NwDamBreached);
        Assert.True(sim.ToggleNorthwestDam());
        Assert.False(sim.NwDamBreached);

        sim.ToggleSoutheastDam();
        Assert.True(sim.SeDamBreached);
        Assert.True(sim.ToggleSoutheastDam());
        Assert.False(sim.SeDamBreached);
    }

    [Fact]
    public void Toybox_idle_player_loses_the_siege()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);

        // Run up to 260 simulated seconds at 10 Hz with zero player actions
        for (int i = 0; i < 2600 && sim.Waves.Phase != SiegePhase.Defeat; i++)
        {
            sim.StepWater(0.1);
            var ev = sim.StepBattle(0.1);
            foreach (var req in ev.RamHits)
            {
                var r = sim.Wall.ApplyImpact(req.Target, req.Radius, 2000 + i, sim.Terrain, isPlayerShot: false);
                sim.RecordImpact(r, ev);
            }
            foreach (var shot in ev.EnemyShots)
            {
                if (shot.IsDirectKeepShot)
                {
                    sim.Waves.KeepHp = Math.Max(0.0, sim.Waves.KeepHp - 10.0);
                    if (sim.Waves.KeepHp <= 0.0) break;
                }
                else
                {
                    var r = sim.Wall.ApplyImpact(shot.Target, shot.Radius, 3000 + i, sim.Terrain, isPlayerShot: false);
                    sim.RecordImpact(r, ev);
                }
            }
            if (sim.Waves.Phase == SiegePhase.Build)
                sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        }

        output.WriteLine($"Toybox idle end: phase={sim.Waves.Phase}, wave={sim.Waves.WaveNumber}, keepHp={sim.Waves.KeepHp:F1}");
        Assert.True(sim.Waves.Phase == SiegePhase.Defeat || sim.Waves.KeepHp <= 0.0,
            $"Expected idle Toybox player to lose, ended at phase={sim.Waves.Phase}, wave={sim.Waves.WaveNumber}, keepHp={sim.Waves.KeepHp:F1}");
    }

    [Fact]
    public void Toybox_keep_archers_fire_through_open_breaches_with_Visibility2d()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();
        // Isolate inner Keep archers (BlockId < 0) so outer wall-top archers don't shoot outside the intact ring
        sim.Waves.Archers.RemoveAll(a => a.BlockId >= 0);

        Assert.NotEmpty(sim.Waves.Archers);
        Assert.True(sim.Visibility.UsedExactVisibility2d);

        // Enemy outside intact north wall cannot be hit by Keep archers
        var outsidePos = new Vector3d(0.0, 62.0, sim.Terrain.SampleHeight(0.0, 62.0));
        var ram = sim.Waves.SpawnEnemy(EnemyKind.BatteringRam, outsidePos, FlankDir.North);
        double hpIntact = ram.Hp;
        for (int i = 0; i < 80; i++) sim.StepBattle(0.05);
        Assert.Equal(hpIntact, ram.Hp);

        // Breach north gate -> Keep archers immediately spot and damage the enemy via Visibility2d!
        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        var impact = sim.Wall.ApplyImpact(new Vector3d(0.0, SiegeTerrain.ToyboxOuterRadius, northGate.Bounds.Min.z + 2.5), 6.5, 1601, sim.Terrain, isPlayerShot: true);
        sim.RecordImpact(impact);

        for (int i = 0; i < 80; i++) sim.StepBattle(0.05);
        output.WriteLine($"Toybox archer LOS test: hpIntact={hpIntact:F0}, hpAfterBreach={ram.Hp:F0}");
        Assert.True(ram.Hp < hpIntact, "Expected Toybox Keep archers to fire through open breach via Visibility2d");
    }

    [Fact]
    public void All_tier1_towers_in_both_modes_stand_after_1_hit_and_fall_by_3_at_1_5_3_5_and_6m()
    {
        double[] aimHeights = { 1.5, 3.5, 6.0 };
        var failures = new List<string>();
        double maxAngleDeg = 0.0;
        double maxCitadelAngleDeg = 0.0;
        double maxToyboxAngleDeg = 0.0;
        int totalCases = 0;

        foreach (var mode in new[] { SiegeMode.Citadel, SiegeMode.Toybox })
        {
            var baseSim = new SiegeSimulation(7, mode);
            int towerCount = baseSim.Wall.Blocks.Count(b => b.IsTower && b.Tier == 1);
            Assert.Equal(mode == SiegeMode.Citadel ? 8 : 6, towerCount);

            for (int ti = 0; ti < towerCount; ti++)
            {
                foreach (double hAbove in aimHeights)
                {
                    totalCases++;
                    var sim = new SiegeSimulation(7, mode);
                    var tower = sim.Wall.Blocks.Where(b => b.IsTower && b.Tier == 1).ElementAt(ti);
                    var center = tower.Bounds.Center;
                    var outward = center.xy.Normalized;
                    var tangent = new Vector2d(-outward.y, outward.x);
                    double aimZ = SiegeTerrain.Tier1Z + hAbove;

                    var camPos = new Vector3d(center.x + outward.x * 40.0, center.y + outward.y * 40.0, aimZ);
                    var fallbackOffsets = new[] { 0.0, 2.0, -2.0 };

                    bool toppled = false;
                    int shotsFired = 0;
                    Vector2d prevArrowDir = default;
                    bool hadArrowBeforeLast = false;
                    RubblePiece? topplePiece = null;

                    for (int s = 0; s < 3 && !toppled; s++)
                    {
                        (Vector3d Point, int BlockId)? hit = null;
                        foreach (double off in fallbackOffsets)
                        {
                            var dir = (new Vector3d(center.x + tangent.x * off, center.y + tangent.y * off, aimZ) - camPos).Normalized;
                            hit = sim.Wall.Raycast(camPos, dir, 120.0);
                            if (hit != null) break;
                        }
                        if (hit == null)
                        {
                            failures.Add($"{mode} T{ti} h={hAbove:0.0} shot {s + 1}: Raycast missed");
                            break;
                        }

                        // Snapshot arrow direction stored before this shot
                        var standing = sim.Wall.Blocks.FirstOrDefault(b => b.IsTower && b.IsDamaged && b.Bounds.Center.xy.Distance(center.xy) < 6.0);
                        if (standing?.Stability is { StressFraction: >= 0.22 } pre)
                        {
                            prevArrowDir = pre.TipDirection.Normalized;
                            hadArrowBeforeLast = true;
                        }

                        shotsFired++;
                        var res = sim.Wall.ApplyImpact(hit.Value.Point, SiegeSimulation.DefaultCraterRadius, 3000 + ti * 31 + s * 7 + (int)(hAbove * 10), sim.Terrain, isPlayerShot: true);
                        sim.RecordImpact(res);
                        topplePiece = res.Rubble.FirstOrDefault(p => p.IsTopple);
                        toppled = topplePiece != null;

                        if (s == 0)
                        {
                            if (toppled)
                            {
                                failures.Add($"{mode} T{ti} h={hAbove:0.0}: fell on hit 1 (expected standing)");
                            }
                            else
                            {
                                var stressed = sim.Wall.GetStressedTowers(0.22)
                                    .FirstOrDefault(x => x.Block.Bounds.Center.xy.Distance(center.xy) < 6.0);
                                if (stressed.Block == null)
                                    failures.Add($"{mode} T{ti} h={hAbove:0.0}: no tipping arrow (stress >= 0.22) after hit 1");
                            }
                        }
                    }

                    if (!toppled || topplePiece == null)
                    {
                        failures.Add($"{mode} T{ti} h={hAbove:0.0}: still standing after {shotsFired} shots");
                        continue;
                    }

                    var fallDir = topplePiece.ToppleDir.xy.Normalized;
                    if (hadArrowBeforeLast)
                    {
                        double dot = Math.Clamp(prevArrowDir.Dot(fallDir), -1.0, 1.0);
                        double angleDeg = Math.Acos(dot) * (180.0 / Math.PI);
                        maxAngleDeg = Math.Max(maxAngleDeg, angleDeg);
                        if (mode == SiegeMode.Citadel) maxCitadelAngleDeg = Math.Max(maxCitadelAngleDeg, angleDeg);
                        else maxToyboxAngleDeg = Math.Max(maxToyboxAngleDeg, angleDeg);
                    }

                    var pending = sim.PendingTowerFalls.FirstOrDefault();
                    var landingDir = (pending.LandingPoint.xy - pending.Origin.xy).Normalized;
                    double landDot = fallDir.Dot(landingDir);
                    if (landDot < 0.999)
                        failures.Add($"{mode} T{ti} h={hAbove:0.0}: landingDir mismatch dot={landDot:F4}");
                }
            }
        }

        output.WriteLine($"Tested {totalCases} tower cases (14 towers x 3 heights). maxAngleDeg={maxAngleDeg:F1} (Citadel={maxCitadelAngleDeg:F1}, Toybox={maxToyboxAngleDeg:F1}), failures={failures.Count}");
        foreach (var f in failures.Take(20)) output.WriteLine("  FAIL: " + f);
        Assert.Empty(failures);
    }

    [Fact]
    public void Intact_towers_are_stable_with_near_zero_stress()
    {
        foreach (var mode in new[] { SiegeMode.Citadel, SiegeMode.Toybox })
        {
            var sim = new SiegeSimulation(7, mode);
            var towers = sim.Wall.Blocks.Where(b => b.IsTower && b.Tier == 1).ToList();
            Assert.NotEmpty(towers);
            foreach (var t in towers)
            {
                var info = SiegeWall.EvaluateTowerStability(t.Mesh, t.Id, t.IntactCrossSectionArea);
                Assert.False(info.IsUnstable, $"{mode} intact tower {t.Id} should be stable");
                Assert.True(info.StressFraction <= 0.01, $"{mode} intact tower {t.Id} stress={info.StressFraction:F4} > 0.01");
            }
        }
    }

    [Fact]
    public void Hand_cut_side_notch_makes_tower_fall_toward_notched_side()
    {
        // Build an 8.4 x 8.4 x 18.5 m box (intact cross-section = 70.56 m^2), leaving foot z in [0, 3] completely whole.
        var towerMesh = SiegeWall.CreateOrientedBox(new Vector2d(0, 0), new Vector2d(1, 0), new Vector2d(0, 1), 4.2, 4.2, 0.0, 18.5);
        var deepNotchX = SiegeWall.CreateOrientedBox(new Vector2d(1.6, 0), new Vector2d(1, 0), new Vector2d(0, 1), 3.6, 5.0, 3.0, 8.0);
        var diffX = new ExactMeshBoolean(towerMesh, deepNotchX, ExactMeshBoolean.Operations.Difference);
        Assert.True(diffX.Compute() && diffX.Status == ExactMeshBoolean.BooleanStatus.Success);

        var deepInfo = SiegeWall.EvaluateTowerStability(diffX.Result, 1, 70.56);
        output.WriteLine($"Deep +X notch: unstable={deepInfo.IsUnstable}, stress={deepInfo.StressFraction:F3}, tip=({deepInfo.TipDirection.x:F3},{deepInfo.TipDirection.y:F3}), margin={deepInfo.MarginToEdge:F3}");
        Assert.True(deepInfo.IsUnstable, "Deep notch above intact foot leaving <35% cross-section must topple the tower");
        Assert.True(deepInfo.TipDirection.Dot(new Vector2d(1.0, 0.0)) > 0.8,
            $"Tower notched on +X side must fall toward +X (dot={deepInfo.TipDirection.Dot(new Vector2d(1.0, 0.0)):F3})");

        // Shallower +Y notch leaving ~55% cross-section: standing with arrow >= 0.22 pointing toward +Y.
        var shallowNotchY = SiegeWall.CreateOrientedBox(new Vector2d(0, 2.5), new Vector2d(1, 0), new Vector2d(0, 1), 5.0, 2.2, 3.0, 8.0);
        var diffY = new ExactMeshBoolean(towerMesh, shallowNotchY, ExactMeshBoolean.Operations.Difference);
        Assert.True(diffY.Compute() && diffY.Status == ExactMeshBoolean.BooleanStatus.Success);

        var shallowInfo = SiegeWall.EvaluateTowerStability(diffY.Result, 2, 70.56);
        output.WriteLine($"Shallow +Y notch: unstable={shallowInfo.IsUnstable}, stress={shallowInfo.StressFraction:F3}, tip=({shallowInfo.TipDirection.x:F3},{shallowInfo.TipDirection.y:F3}), margin={shallowInfo.MarginToEdge:F3}");
        Assert.False(shallowInfo.IsUnstable, "Shallow ~45% notch should leave tower standing");
        Assert.True(shallowInfo.StressFraction >= 0.22, $"Expected arrow stress >= 0.22 after shallow notch, got {shallowInfo.StressFraction:F3}");
        Assert.True(shallowInfo.TipDirection.Dot(new Vector2d(0.0, 1.0)) > 0.8,
            $"Tower notched on +Y side must lean toward +Y (dot={shallowInfo.TipDirection.Dot(new Vector2d(0.0, 1.0)):F3})");
    }

    [Fact]
    public void Arrow_direction_before_last_hit_matches_weakest_cut_and_reports_max_angle_to_fall()
    {
        foreach (var mode in new[] { SiegeMode.Citadel, SiegeMode.Toybox })
        {
            var sim = new SiegeSimulation(7, mode);
            var tower = sim.Wall.Blocks.First(b => b.IsTower && b.Tier == 1);
            var center = tower.Bounds.Center;
            var outward = center.xy.Normalized;
            var tangent = new Vector2d(-outward.y, outward.x);
            double aimZ = SiegeTerrain.Tier1Z + 3.5;
            var camPos = new Vector3d(center.x + outward.x * 40.0, center.y + outward.y * 40.0, aimZ);

            var hit1 = sim.Wall.Raycast(camPos, (new Vector3d(center.x, center.y, aimZ) - camPos).Normalized, 120.0);
            Assert.NotNull(hit1);
            var r1 = sim.Wall.ApplyImpact(hit1.Value.Point, SiegeSimulation.DefaultCraterRadius, 4101, sim.Terrain, isPlayerShot: true);
            sim.RecordImpact(r1);
            Assert.DoesNotContain(r1.Rubble, p => p.IsTopple);

            var stressed = sim.Wall.GetStressedTowers(0.22);
            Assert.Single(stressed);
            var (damaged, arrowInfo) = stressed[0];
            Assert.True(arrowInfo.TipDirection.Length > 0.99);

            // Recompute stability directly on the damaged mesh and confirm exact match with the arrow direction.
            var recomputed = SiegeWall.EvaluateTowerStability(damaged.Mesh, damaged.Id, damaged.IntactCrossSectionArea);
            Assert.True(arrowInfo.TipDirection.Dot(recomputed.TipDirection) > 0.999999);

            Vector2d lastArrowDir = arrowInfo.TipDirection.Normalized;
            RubblePiece? topple = null;
            double[] fallbackOffsets = { 0.0, 2.0, -2.0 };
            for (int i = 0; i < 2 && topple == null; i++)
            {
                var curTower = sim.Wall.Blocks.FirstOrDefault(b => b.IsTower && b.IsDamaged);
                if (curTower?.Stability is { StressFraction: >= 0.22 } pre)
                    lastArrowDir = pre.TipDirection.Normalized;

                (Vector3d Point, int BlockId)? hit = null;
                foreach (double off in fallbackOffsets)
                {
                    hit = sim.Wall.Raycast(camPos, (new Vector3d(center.x + tangent.x * off, center.y + tangent.y * off, aimZ) - camPos).Normalized, 120.0);
                    if (hit != null) break;
                }
                Assert.NotNull(hit);
                var r = sim.Wall.ApplyImpact(hit.Value.Point, SiegeSimulation.DefaultCraterRadius, 4102 + i, sim.Terrain, isPlayerShot: true);
                sim.RecordImpact(r);
                topple = r.Rubble.FirstOrDefault(p => p.IsTopple);
            }

            Assert.NotNull(topple);
            var fallDir = topple.ToppleDir.xy.Normalized;
            double angleDeg = Math.Acos(Math.Clamp(lastArrowDir.Dot(fallDir), -1.0, 1.0)) * (180.0 / Math.PI);
            var fall = Assert.Single(sim.PendingTowerFalls);
            var landingDir = (fall.LandingPoint.xy - fall.Origin.xy).Normalized;
            Assert.True(fallDir.Dot(landingDir) > 0.999);
            Assert.True(fall.ToppleDir.xy.Normalized.Dot(fallDir) > 0.999);
            output.WriteLine($"{mode}: pre-last arrow=({lastArrowDir.x:F3},{lastArrowDir.y:F3}), fall=({fallDir.x:F3},{fallDir.y:F3}), angle={angleDeg:F1} deg");
        }
    }

    [Fact]
    public void Repeated_tower_shots_are_deterministic()
    {
        static (List<double> Breached, List<int> Collapsed, TowerStabilityInfo? AfterFirst, Vector3d ToppleDir) RunSequence()
        {
            var sim = new SiegeSimulation(7, SiegeMode.Toybox);
            var tower = sim.Wall.Blocks.First(b => b.IsTower && b.Tier == 1);
            var center = tower.Bounds.Center;
            var outward = center.xy.Normalized;
            var tangent = new Vector2d(-outward.y, outward.x);
            double aimZ = SiegeTerrain.Tier1Z + 3.5;
            var camPos = new Vector3d(center.x + outward.x * 40.0, center.y + outward.y * 40.0, aimZ);

            var breached = new List<double>();
            var collapsed = new List<int>();
            TowerStabilityInfo? afterFirst = null;
            Vector3d toppleDir = default;

            double[] fallbackOffsets = { 0.0, 2.0, -2.0 };
            for (int i = 0; i < 3; i++)
            {
                (Vector3d Point, int BlockId)? hit = null;
                foreach (double off in fallbackOffsets)
                {
                    hit = sim.Wall.Raycast(camPos, (new Vector3d(center.x + tangent.x * off, center.y + tangent.y * off, aimZ) - camPos).Normalized, 120.0);
                    if (hit != null) break;
                }
                if (hit == null) break;
                var res = sim.Wall.ApplyImpact(hit.Value.Point, SiegeSimulation.DefaultCraterRadius, 5200 + i, sim.Terrain, isPlayerShot: true);
                sim.RecordImpact(res);
                breached.Add(res.BreachedVolume);
                collapsed.Add(res.CollapsedCount);
                if (i == 0) afterFirst = sim.Wall.Blocks.FirstOrDefault(b => b.IsTower && b.IsDamaged)?.Stability;
                var t = res.Rubble.FirstOrDefault(p => p.IsTopple);
                if (t != null) { toppleDir = t.ToppleDir; break; }
            }
            return (breached, collapsed, afterFirst, toppleDir);
        }

        var a = RunSequence();
        var b = RunSequence();
        Assert.Equal(a.Breached, b.Breached);
        Assert.Equal(a.Collapsed, b.Collapsed);
        Assert.Equal(a.AfterFirst, b.AfterFirst);
        Assert.Equal(a.ToppleDir, b.ToppleDir);
    }

    [Fact]
    public void Background_sightlines_and_enemy_paths_equal_direct_calculation_cell_by_cell_after_10_hits()
    {
        var direct = new SiegeSimulation(7, SiegeMode.Citadel, useBackgroundNavigation: false);
        var bg = new SiegeSimulation(7, SiegeMode.Citadel, useBackgroundNavigation: true);

        double r = SiegeTerrain.OuterRadius;
        double z = SiegeTerrain.Tier1Z + 4.0;
        double twAng = 0.5 * (Math.PI * 2.0 / 8.0);
        var targets = new[]
        {
            new Vector3d(0.0, r, z),
            new Vector3d(6.0, r, z),
            new Vector3d(r, 0.0, z),
            new Vector3d(0.0, -r, z),
            new Vector3d(-r, 0.0, z),
            new Vector3d(Math.Cos(twAng) * (r + 3.2), Math.Sin(twAng) * (r + 3.2), SiegeTerrain.Tier1Z + 2.5),
            new Vector3d(-6.0, r, z),
            new Vector3d(r, 6.0, z),
            new Vector3d(6.0, -r, z),
            new Vector3d(-r, -6.0, z)
        };

        for (int i = 0; i < targets.Length; i++)
        {
            var rd = direct.Wall.ApplyImpact(targets[i], SiegeSimulation.DefaultCraterRadius, 500 + i, direct.Terrain, isPlayerShot: true);
            direct.RecordImpact(rd);

            var rb = bg.Wall.ApplyImpact(targets[i], SiegeSimulation.DefaultCraterRadius, 500 + i, bg.Terrain, isPlayerShot: true);
            bg.RecordImpact(rb);
            bg.PumpBackgroundWork();
        }
        bg.WaitForBackgroundWork();

        for (int cy = 0; cy < SiegeNavGrid.Cells; cy++)
        {
            for (int cx = 0; cx < SiegeNavGrid.Cells; cx++)
            {
                Assert.Equal(direct.Nav.WallBlocked[cx, cy], bg.Nav.WallBlocked[cx, cy]);
                Assert.Equal(direct.Nav.RubbleRamp[cx, cy], bg.Nav.RubbleRamp[cx, cy]);
                Assert.Equal(direct.Nav.DistanceToKeep[cx, cy], bg.Nav.DistanceToKeep[cx, cy]);
                Assert.Equal(direct.Nav.FlowDir[cx, cy].x, bg.Nav.FlowDir[cx, cy].x);
                Assert.Equal(direct.Nav.FlowDir[cx, cy].y, bg.Nav.FlowDir[cx, cy].y);
                Assert.Equal(direct.Nav.ApproachDistance[cx, cy], bg.Nav.ApproachDistance[cx, cy]);
                Assert.Equal(direct.Nav.ApproachFlowDir[cx, cy].x, bg.Nav.ApproachFlowDir[cx, cy].x);
                Assert.Equal(direct.Nav.ApproachFlowDir[cx, cy].y, bg.Nav.ApproachFlowDir[cx, cy].y);
            }
        }

        Assert.Equal(direct.Visibility.WallVersion, bg.Visibility.WallVersion);
        Assert.Equal(direct.Visibility.RegionCount, bg.Visibility.RegionCount);
        Assert.Equal(direct.Visibility.UsedExactVisibility2d, bg.Visibility.UsedExactVisibility2d);
        Assert.Equal(direct.Visibility.LastObstaclePolygons.Count, bg.Visibility.LastObstaclePolygons.Count);
        for (int p = 0; p < direct.Visibility.LastObstaclePolygons.Count; p++)
        {
            var dp = direct.Visibility.LastObstaclePolygons[p];
            var bp = bg.Visibility.LastObstaclePolygons[p];
            Assert.Equal(dp.VertexCount, bp.VertexCount);
            for (int v = 0; v < dp.VertexCount; v++)
            {
                Assert.Equal(dp[v].x, bp[v].x);
                Assert.Equal(dp[v].y, bp[v].y);
            }
        }

        var eyes = new[]
        {
            new Vector2d(0.0, r - 12.0),
            new Vector2d(r - 12.0, 0.0),
            new Vector2d(0.0, -(r - 12.0)),
            new Vector2d(-(r - 12.0), 0.0)
        };
        var probes = new[]
        {
            new Vector2d(0.0, r + 18.0),
            new Vector2d(32.0, r + 18.0),
            new Vector2d(r + 18.0, 0.0),
            new Vector2d(0.0, -(r + 18.0)),
            new Vector2d(-(r + 18.0), 0.0),
            new Vector2d(-32.0, -(r + 18.0))
        };
        foreach (var eye in eyes)
            foreach (var probe in probes)
                Assert.Equal(direct.Visibility.HasLineOfSight(eye, probe), bg.Visibility.HasLineOfSight(eye, probe));

        output.WriteLine($"10-hit bg vs direct match: cells={SiegeNavGrid.Cells * SiegeNavGrid.Cells}, regions={bg.Visibility.RegionCount}, obstacles={bg.Visibility.LastObstaclePolygons.Count}, visVer={bg.Visibility.WallVersion}");
    }

    [Fact]
    public async Task Two_shots_in_air_at_same_wall_apply_both_craters_with_unique_block_ids()
    {
        var hitA = new Vector3d(-6.0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 4.0);
        var hitB = new Vector3d(6.0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 4.0);

        // Measure single-shot breached volumes on separate reference walls
        var refA = new SiegeSimulation(7);
        double singleVolA = refA.Wall.ApplyImpact(hitA, SiegeSimulation.DefaultCraterRadius, 801, refA.Terrain, isPlayerShot: true).BreachedVolume;
        var refB = new SiegeSimulation(7);
        double singleVolB = refB.Wall.ApplyImpact(hitB, SiegeSimulation.DefaultCraterRadius, 802, refB.Terrain, isPlayerShot: true).BreachedVolume;

        var sim = new SiegeSimulation(7);
        var coord = new SiegeAsyncCoordinator();
        var cut1 = coord.BeginShotCut(sim.Wall, sim.Terrain, hitA, SiegeSimulation.DefaultCraterRadius, 801, isPlayerShot: true);
        var cut2 = coord.BeginShotCut(sim.Wall, sim.Terrain, hitB, SiegeSimulation.DefaultCraterRadius, 802, isPlayerShot: true);

        await Task.WhenAll(cut1.Task, cut2.Task);

        var committed = new List<WallImpactResult>();
        if (coord.CompleteOrQueueLandingCut(cut1, sim.Wall) is { } r1) committed.Add(r1);
        if (coord.CompleteOrQueueLandingCut(cut2, sim.Wall) is { } r2) committed.Add(r2);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (coord.HasPendingRetryOrLandingCuts && sw.Elapsed.TotalSeconds < 15.0)
        {
            committed.AddRange(coord.PumpCuts(sim.Wall, sim.Terrain));
            if (coord.HasPendingRetryOrLandingCuts) await Task.Delay(5);
        }

        Assert.False(coord.HasPendingRetryOrLandingCuts, "Timed out waiting for retried second shot to commit.");
        Assert.Equal(2, committed.Count);
        Assert.Equal(2, sim.Wall.Version);

        double totalBreached = committed.Sum(c => c.BreachedVolume);
        Assert.True(totalBreached > Math.Max(singleVolA, singleVolB) * 1.25,
            $"Expected both craters to carve stone: total={totalBreached:F1}, singleA={singleVolA:F1}, singleB={singleVolB:F1}");

        // Neither crater center should still be solid wall masonry when raycast from outside toward the center.
        var rayFromOutA = new Vector3d(hitA.x, hitA.y + 15.0, hitA.z);
        var rayHitA = sim.Wall.Raycast(rayFromOutA, new Vector3d(0.0, -1.0, 0.0), 17.5);
        Assert.True(rayHitA == null || rayHitA.Value.Point.y < hitA.y - 2.0,
            $"Expected crater A to carve through target point, hit={rayHitA}");

        var rayFromOutB = new Vector3d(hitB.x, hitB.y + 15.0, hitB.z);
        var rayHitB = sim.Wall.Raycast(rayFromOutB, new Vector3d(0.0, -1.0, 0.0), 17.5);
        Assert.True(rayHitB == null || rayHitB.Value.Point.y < hitB.y - 2.0,
            $"Expected crater B to carve through target point, hit={rayHitB}");

        var ids = sim.Wall.Blocks.Select(b => b.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        output.WriteLine($"Two concurrent shots: committed={committed.Count}, totalBreached={totalBreached:F1}, blocks={ids.Count} (all unique)");
    }

    [Fact]
    public async Task Reset_during_running_calculation_commits_nothing()
    {
        // Part A: SiegeAsyncCoordinator drops both precomputed in-flight shot cuts and active retry cuts on Reset().
        var simOld = new SiegeSimulation(7);
        var simNew = new SiegeSimulation(8);
        int newCountBefore = simNew.Wall.Blocks.Count;
        var coord = new SiegeAsyncCoordinator();
        var hit = new Vector3d(0.0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 4.0);

        var cut = coord.BeginShotCut(simOld.Wall, simOld.Terrain, hit, SiegeSimulation.DefaultCraterRadius, 901, isPlayerShot: true);
        coord.EnqueueImmediateCut(new Vector3d(SiegeTerrain.OuterRadius, 0.0, SiegeTerrain.Tier1Z + 4.0), SiegeSimulation.DefaultCraterRadius, 902, isPlayerShot: false);
        var earlyCommitted = coord.PumpCuts(simOld.Wall, simOld.Terrain); // kicks off activeRetry
        Assert.Empty(earlyCommitted);

        coord.Reset();
        await cut.Task;
        await Task.Delay(50);

        var landing = coord.CompleteOrQueueLandingCut(cut, simNew.Wall);
        Assert.Null(landing);
        var pumped = coord.PumpCuts(simNew.Wall, simNew.Terrain);
        Assert.Empty(pumped);
        Assert.False(coord.HasPendingRetryOrLandingCuts);
        Assert.Equal(0, simNew.Wall.Version);
        Assert.Equal(newCountBefore, simNew.Wall.Blocks.Count);

        // Part B: SiegeSimulation.CancelBackgroundWork discards in-flight flow field and visibility rebuilds.
        var simBg = new SiegeSimulation(7, SiegeMode.Citadel, useBackgroundNavigation: true);
        int visVersionBefore = simBg.Visibility.WallVersion;
        var distRefBefore = simBg.Nav.DistanceToKeep;

        _ = simBg.Wall.ApplyImpact(hit, SiegeSimulation.DefaultCraterRadius, 903, simBg.Terrain, isPlayerShot: true);
        simBg.RequestVisibilityRebuild();
        simBg.RequestFlowFieldRebuild();
        simBg.CancelBackgroundWork();
        simBg.WaitForBackgroundWork();

        Assert.Equal(visVersionBefore, simBg.Visibility.WallVersion);
        Assert.True(ReferenceEquals(distRefBefore, simBg.Nav.DistanceToKeep),
            "Canceled background flow field must not overwrite DistanceToKeep reference.");
    }

    [Fact]
    public async Task Practice_hit_leaves_real_wall_version_and_blocks_unchanged()
    {
        var sim = new SiegeSimulation(7);
        int versionBefore = sim.Wall.Version;
        var snapshotBefore = sim.Wall.Blocks
            .Select(b => (b.Id, b.Volume, b.Bounds.Min, b.Bounds.Max, TriCount: b.Mesh.TriangleCount))
            .ToList();

        SiegeWall.RunPracticeHit();
        await SiegeWall.WarmUpAsync();

        Assert.Equal(versionBefore, sim.Wall.Version);
        var snapshotAfter = sim.Wall.Blocks
            .Select(b => (b.Id, b.Volume, b.Bounds.Min, b.Bounds.Max, TriCount: b.Mesh.TriangleCount))
            .ToList();
        Assert.Equal(snapshotBefore, snapshotAfter);
    }

    [Fact]
    public void ConvexHull2_and_DSubmesh3_and_nary_AddBlock_produce_closed_manifold_blocks()
    {
        // ConvexHull2: square + interior points yields exact 4 CCW corners deterministically
        var pts = new List<Vector2d>
        {
            new(-2, -2), new(2, -2), new(2, 2), new(-2, 2),
            new(0, 0), new(0.5, -0.3), new(-1, 1)
        };
        var h1 = SiegeWall.ComputeConvexHull2D(pts);
        var h2 = SiegeWall.ComputeConvexHull2D(pts);
        Assert.Equal(4, h1.Count);
        Assert.Equal(h1, h2);
        var poly = new Polygon2d(h1);
        Assert.False(poly.IsClockwise);
        Assert.InRange(poly.Area, 15.9, 16.1);

        // N-ary ExactMeshBoolean in AddBlock fits buttress cleanly against multiple neighbors
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        var plugPos = new Vector3d(0.0, SiegeTerrain.ToyboxOuterRadius, northGate.Bounds.Min.z + 2.5);
        var impact = sim.Wall.ApplyImpact(plugPos, 5.2, 2101, sim.Terrain, isPlayerShot: false);
        sim.RecordImpact(impact);

        var plug = sim.PlaceBlock(plugPos, forceBasalt: true);
        Assert.True(plug.Mesh.IsClosed());
        Assert.True(plug.Volume > 1.5);
        Assert.Contains(plug.Mesh.TriangleIndices(), t => plug.Mesh.GetTriangleGroup(t) == WallBlock.GroupRepairBasalt);
    }

    [Fact]
    public void MeshSlicer_visibility_footprints_match_breach_and_async_equivalence()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        var eye = new Vector2d(0.0, 0.0);
        var northOut = new Vector2d(0.0, 72.0);
        Assert.False(sim.Visibility.HasLineOfSight(eye, northOut));

        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        var hit = new Vector3d(0.0, SiegeTerrain.ToyboxOuterRadius, northGate.Bounds.Min.z + 2.5);
        sim.RecordImpact(sim.Wall.ApplyImpact(hit, 6.2, 2201, sim.Terrain, isPlayerShot: true));

        Assert.True(sim.Visibility.UsedExactVisibility2d);
        Assert.True(sim.Visibility.HasLineOfSight(eye, northOut));

        // Direct compute matches async compute obstacle count
        var direct = SiegeVisibility.Compute(SiegeVisibility.CaptureInput(sim.Wall, sim.Terrain));
        Assert.Equal(sim.Visibility.LastObstaclePolygons.Count, direct.Obstacles.Count);
    }

    [Fact]
    public void NavMeshPath2d_finds_continuous_path_through_wall_breach_and_is_deterministic()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        var outside = new Vector2d(0.0, 74.0);
        var keep = new Vector2d(0.0, 0.0);

        Assert.Null(sim.Visibility.FindContinuousPath(outside, keep));

        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        var hit = new Vector3d(0.0, SiegeTerrain.ToyboxOuterRadius, northGate.Bounds.Min.z + 2.5);
        sim.RecordImpact(sim.Wall.ApplyImpact(hit, 6.5, 2301, sim.Terrain, isPlayerShot: true));

        var p1 = sim.Visibility.FindContinuousPath(outside, keep);
        var p2 = sim.Visibility.FindContinuousPath(outside, keep);
        Assert.NotNull(p1);
        Assert.NotNull(p2);
        Assert.True(p1!.Count >= 2);
        Assert.Equal(p1.Count, p2!.Count);
        for (int i = 0; i < p1.Count; i++)
            Assert.True(p1[i].Distance(p2[i]) < 1e-9);
        Assert.True(p1[0].Distance(outside) < 5.0);
        Assert.True(p1[^1].Distance(keep) < 5.0);
    }

    [Fact]
    public void OverhangAnalysis_and_MeshWallThickness_collapse_severely_undermined_wall_but_keep_intact_wall_stable()
    {
        // Intact wall block (12 x 4 x 8 m seated on z = 0)
        var intact = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(-6, -2, 0), new Vector3d(6, 2, 8)));
        double intactVol = MeshMeasurements.VolumeArea(intact, intact.TriangleIndices(), intact.GetVertex).x;
        var intactInfo = SiegeWall.EvaluateWallStructure(intact, 1, groundZ: 0.0, intactVol);
        Assert.False(intactInfo.ShouldCollapse);
        Assert.True(intactInfo.MinThickness >= 3.5, $"Expected ~4 m thickness on intact wall, got {intactInfo.MinThickness:F2}");

        // Severely undercut/overhanging L-like masonry slab (wide upper slab over tiny foot)
        var topSlab = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(-6, -2, 4.0), new Vector3d(6, 2, 8.0)));
        var thinFoot = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(-0.8, -0.4, 0.0), new Vector3d(0.8, 0.4, 4.2)));
        var unionOp = new ExactMeshBoolean(topSlab, thinFoot, ExactMeshBoolean.Operations.Union);
        Assert.True(unionOp.Compute());
        var undermined = unionOp.Result;
        Assert.True(undermined.IsClosed());

        var badInfo = SiegeWall.EvaluateWallStructure(undermined, 2, groundZ: 0.0, intactVol);
        output.WriteLine($"Undermined wall: overhang={badInfo.OverhangFraction:F2}, minima={badInfo.UnsupportedMinimaCount}, minThick={badInfo.MinThickness:F2}, thinFrac={badInfo.ThinFraction:F2}, collapse={badInfo.ShouldCollapse}");
        Assert.True(badInfo.OverhangFraction > 0.16);
        Assert.True(badInfo.ShouldCollapse);
    }

    [Fact]
    public void ExactMeshSweptVolume_ram_and_sapper_cuts_open_closed_manifold_breach_tunnel()
    {
        var start = new Vector3d(0.0, 50.0, 5.2);
        var end = new Vector3d(0.0, 38.0, 5.2);
        var tunnel = SiegeWall.CreateSweptTunnelSolid(start, end, halfWidth: 2.2, halfHeight: 2.4);
        Assert.NotNull(tunnel);
        Assert.True(tunnel!.IsClosed());
        Assert.All(tunnel.TriangleIndices(), t => Assert.Equal(WallBlock.GroupFreshBreak, tunnel.GetTriangleGroup(t)));

        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        var res = sim.Wall.ApplySweptImpact(start, end, halfWidth: 2.2, halfHeight: 2.4, seed: 2501, sim.Terrain, isPlayerShot: false);
        Assert.True(res.BreachedVolume > 20.0, $"Expected swept ram tunnel to breach wall, got {res.BreachedVolume:F1}");
        Assert.All(res.AddedOrUpdatedBlocks, b => Assert.True(b.Mesh.IsClosed()));
        Assert.Contains(res.AddedOrUpdatedBlocks, b => b.Mesh.TriangleIndices().Any(t => b.Mesh.GetTriangleGroup(t) == WallBlock.GroupFreshBreak));
    }

    [Fact]
    public void MeshBatchQueries_3D_archer_LOS_blocked_by_intact_wall_and_clear_over_damaged_parapet()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        var segments = new List<(Vector3d From, Vector3d To)>
        {
            // Through intact north wall at ground/mid height -> blocked
            (new Vector3d(0.0, 20.0, SiegeTerrain.Tier1Z + 3.0), new Vector3d(0.0, 62.0, SiegeTerrain.Tier1Z + 3.0)),
            // High arc well over the outer wall -> clear
            (new Vector3d(0.0, 20.0, SiegeTerrain.Tier1Z + 22.0), new Vector3d(0.0, 62.0, SiegeTerrain.Tier1Z + 22.0))
        };
        var blocked = sim.Wall.BatchLineOfSightBlocked3D(segments);
        Assert.True(blocked[0], "Ray through intact wall must be blocked");
        Assert.False(blocked[1], "Ray well above wall crest must be clear");

        // Breach north gate and confirm the mid-height ray clears
        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        sim.RecordImpact(sim.Wall.ApplyImpact(new Vector3d(0.0, SiegeTerrain.ToyboxOuterRadius, northGate.Bounds.Min.z + 3.0), 6.2, 2601, sim.Terrain, isPlayerShot: true));
        var afterBlocked = sim.Wall.BatchLineOfSightBlocked3D(segments);
        Assert.False(afterBlocked[0], "Ray through open north breach must be clear");
    }

    [Fact]
    public void MeshSweepCollision_boulder_hits_notched_rim_and_passes_through_open_gap()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        var r = SiegeTerrain.ToyboxOuterRadius;

        // Sweep directly through intact north wall -> must collide
        var hit = sim.Wall.SweepSphereAgainstWalls(
            new Vector3d(0.0, r + 14.0, SiegeTerrain.Tier1Z + 3.5),
            new Vector3d(0.0, r - 14.0, SiegeTerrain.Tier1Z + 3.5),
            radius: 1.0);
        Assert.NotNull(hit);
        Assert.InRange(hit!.Value.TimeOfImpact, 0.0, 1.0);

        // Blow a wide clean gap, then sweep a smaller sphere through the center of the gap -> no collision
        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        sim.RecordImpact(sim.Wall.ApplyImpact(new Vector3d(0.0, r, northGate.Bounds.Min.z + 3.5), 6.5, 2701, sim.Terrain, isPlayerShot: true));
        var miss = sim.Wall.SweepSphereAgainstWalls(
            new Vector3d(0.0, r + 14.0, northGate.Bounds.Min.z + 3.5),
            new Vector3d(0.0, r - 14.0, northGate.Bounds.Min.z + 3.5),
            radius: 0.7);
        Assert.Null(miss);
    }

    [Fact]
    public void MeshConvexDecomposition_splits_large_concave_collapse_into_multiple_convex_hulls()
    {
        // Build a large concave L-shaped solid (> 18 m^3, >= 24 tris via subdivision/union)
        var armA = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(-5, -1.5, 0), new Vector3d(5, 1.5, 3)));
        var armB = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(-5, 1.5, 0), new Vector3d(-2, 7.5, 3)));
        var op = new ExactMeshBoolean(armA, armB, ExactMeshBoolean.Operations.Union);
        Assert.True(op.Compute());
        var lShape = op.Result;
        lShape.CompactInPlace();

        var decomp = new gs.MeshConvexDecomposition(lShape)
        {
            MaxHulls = 4,
            MaxDepth = 4,
            ConcavityThreshold = 0.08,
            EmitParts = false,
            MaxThreads = 1
        };
        Assert.True(decomp.Compute() || decomp.Pieces.Count >= 2);
        Assert.True(decomp.Pieces.Count >= 2, $"Expected concave L-shape to decompose into >=2 hulls, got {decomp.Pieces.Count}");
        Assert.All(decomp.Pieces, p => Assert.True(p.Hull != null && p.Hull.VertexCount >= 4));
    }

    [Fact]
    public void PolygonRoofGenerator_UVAtlas_MeshAttributeBaker_and_MeshAttributeTransfer_produce_valid_baked_meshes_and_preserve_wall_UVs()
    {
        var houses = SiegeArchitecture.GetHouseArchetypes();
        Assert.Equal(4, houses.Count);
        foreach (var h in houses)
        {
            Assert.True(h.Body.Mesh.TriangleCount >= 12);
            Assert.True(h.Roof.Mesh.TriangleCount >= 6);
            Assert.True(h.Roof.HasUvs, $"{h.Name} roof must have UVs");
            Assert.True(h.Roof.AoRgba8.Length == h.Roof.Width * h.Roof.Height * 4);
            Assert.True(h.Roof.BakeOk, $"{h.Name} roof AO bake should succeed");
        }

        var keepRoof = SiegeArchitecture.GetKeepRoofPackage();
        var towerCap = SiegeArchitecture.GetTowerRoofCapPackage();
        Assert.True(keepRoof.Mesh.TriangleCount >= 8 && keepRoof.HasUvs && keepRoof.BakeOk);
        Assert.True(towerCap.Mesh.TriangleCount >= 8 && towerCap.HasUvs && towerCap.BakeOk);

        // Verify wall blocks carry UVs and preserve them after boolean cut via MeshAttributeTransfer
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        var northGate = sim.Wall.Blocks.First(b => !b.IsTower && b.Course == 0 && b.Flank == FlankDir.North);
        Assert.True(northGate.Mesh.HasVertexUVs);
        var res = sim.Wall.ApplyImpact(new Vector3d(0.0, SiegeTerrain.ToyboxOuterRadius, northGate.Bounds.Min.z + 2.5), 4.5, 2901, sim.Terrain, isPlayerShot: true);
        Assert.NotEmpty(res.AddedOrUpdatedBlocks);
        Assert.All(res.AddedOrUpdatedBlocks, b => Assert.True(b.Mesh.HasVertexUVs, "Cut wall blocks must preserve vertex UVs"));
    }

    [Fact]
    public void TerrainContours_extracts_elevation_lines_from_valley_and_snapshot()
    {
        var terrain = new SiegeTerrain(7, SiegeMode.Toybox);
        var direct = terrain.ComputeContours(interval: 4.0);
        var fromSnap = SiegeTerrain.ComputeContoursFromSnapshot(terrain.SnapshotHeights(), interval: 4.0);
        Assert.NotEmpty(direct);
        Assert.Equal(direct.Count, fromSnap.Count);
        for (int i = 0; i < direct.Count; i++)
        {
            Assert.Equal(direct[i].Level, fromSnap[i].Level);
            Assert.Equal(direct[i].Points.Count, fromSnap[i].Points.Count);
        }
    }

    [Fact]
    public void Clean_split_of_wall_block_gives_each_part_its_intact_volume_share_and_does_not_collapse()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        double ang = 2.0 * (Math.PI * 2.0 / 12.0); // 60 deg non-cardinal 1-course segment (no flanking tower)
        var radial = new Vector2d(Math.Cos(ang), Math.Sin(ang));
        var tangent = new Vector2d(-radial.y, radial.x);
        var segCenterXY = radial * SiegeTerrain.ToyboxOuterRadius;

        var block = sim.Wall.Blocks.First(b => !b.IsTower && b.Bounds.Height > 12.0 && b.Bounds.Center.xy.Distance(segCenterXY) < 2.0);
        double origIntact = block.IntactVolume;

        var cutXY = segCenterXY + tangent * 4.5;
        double zMid = 0.5 * (block.Bounds.Min.z + block.Bounds.Max.z);
        var start = new Vector3d(cutXY.x + radial.x * 8.0, cutXY.y + radial.y * 8.0, zMid);
        var end = new Vector3d(cutXY.x - radial.x * 8.0, cutXY.y - radial.y * 8.0, zMid);
        var res = sim.Wall.ApplySweptImpact(start, end, halfWidth: 1.6, halfHeight: 8.0, seed: 3101, sim.Terrain, isPlayerShot: true);

        Assert.Equal(0, res.CollapsedCount);
        Assert.Equal(2, res.AddedOrUpdatedBlocks.Count);
        Assert.InRange(Math.Abs(res.AddedOrUpdatedBlocks.Sum(b => b.IntactVolume) - origIntact), 0.0, 1.0);
        foreach (var part in res.AddedOrUpdatedBlocks)
        {
            Assert.True(part.Mesh.IsClosed());
            Assert.True(part.IntactVolume < origIntact * 0.90, $"Expected split IntactVolume share < 90% of {origIntact:F1}, got {part.IntactVolume:F1}");
            Assert.True(part.Volume / part.IntactVolume > 0.75, $"Expected split part to keep high volume ratio, got {part.Volume / part.IntactVolume:F2}");
            Assert.NotNull(part.StructuralInfo);
            Assert.False(part.StructuralInfo!.Value.ShouldCollapse);
        }

        // Verify both overhang branches obey the 62% remaining-volume cap
        var topSlab = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(-6, -2, 4.0), new Vector3d(6, 2, 8.0)));
        var thinFoot = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(-0.8, -0.4, 0.0), new Vector3d(0.8, 0.4, 4.2)));
        var unionOp = new ExactMeshBoolean(topSlab, thinFoot, ExactMeshBoolean.Operations.Union);
        Assert.True(unionOp.Compute());
        var undermined = unionOp.Result;
        double underminedVol = MeshMeasurements.VolumeArea(undermined, undermined.TriangleIndices(), undermined.GetVertex).x;
        var stableAt70 = SiegeWall.EvaluateWallStructure(undermined, 99, groundZ: 0.0, intactVolume: underminedVol / 0.70);
        Assert.False(stableAt70.ShouldCollapse);
    }

    [Fact]
    public void Shot_clicked_at_tower_outer_foot_cuts_at_that_height()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Toybox);
        var tower = sim.Wall.Blocks.First(b => b.IsTower && b.Tier == 1);
        var towerCenter = tower.Bounds.Center;
        var outward = towerCenter.xy.Normalized;
        double aimZ = SiegeTerrain.Tier1Z + 2.0;
        double topZ = SiegeTerrain.Tier1Z + 12.0;

        var camOutside = new Vector3d(towerCenter.x + outward.x * 40.0, towerCenter.y + outward.y * 40.0, aimZ);
        var dirIn = (new Vector3d(towerCenter.x, towerCenter.y, aimZ) - camOutside).Normalized;
        var clickHit = sim.Wall.Raycast(camOutside, dirIn, 80.0);
        Assert.NotNull(clickHit);
        Assert.Equal(tower.Id, clickHit!.Value.BlockId);
        Assert.True(Math.Abs(clickHit.Value.Point.z - aimZ) < 0.25);
        Assert.True(clickHit.Value.Point.xy.Length > towerCenter.xy.Length);

        var plan = sim.PlanShot(clickHit.Value.Point, hitsWall: true);
        Assert.True(plan.Target.Distance(clickHit.Value.Point) < 1e-9);

        var camTop = new Vector3d(towerCenter.x + outward.x * 40.0, towerCenter.y + outward.y * 40.0, topZ);
        var dirTop = (new Vector3d(towerCenter.x, towerCenter.y, topZ) - camTop).Normalized;
        var beforeTop = sim.Wall.Raycast(camTop, dirTop, 80.0);
        Assert.NotNull(beforeTop);

        var camInside = new Vector3d(0.0, 0.0, aimZ);
        var dirOut = (new Vector3d(towerCenter.x, towerCenter.y, aimZ) - camInside).Normalized;
        var beforeInside = sim.Wall.Raycast(camInside, dirOut, 80.0);
        Assert.NotNull(beforeInside);

        double beforeFootDist = camOutside.Distance(clickHit.Value.Point);
        double beforeTopDist = camTop.Distance(beforeTop!.Value.Point);
        double beforeInsideDist = camInside.Distance(beforeInside!.Value.Point);

        var res = sim.Wall.ApplyImpact(plan.Target, plan.CraterRadius, plan.Seed, sim.Terrain, isPlayerShot: true);
        Assert.True(res.BreachedVolume > 5.0);
        Assert.True(res.HitPoint.Distance(clickHit.Value.Point) < 1e-9);

        var afterFoot = sim.Wall.Raycast(camOutside, dirIn, 80.0);
        Assert.True(afterFoot == null || camOutside.Distance(afterFoot.Value.Point) >= beforeFootDist + 1.5,
            $"Expected outer foot ray to penetrate >= 1.5 m deeper after impact (before={beforeFootDist:F2}, after={(afterFoot.HasValue ? camOutside.Distance(afterFoot.Value.Point).ToString("F2") : "miss")})");

        var afterTop = sim.Wall.Raycast(camTop, dirTop, 80.0);
        Assert.NotNull(afterTop);
        Assert.True(Math.Abs(camTop.Distance(afterTop!.Value.Point) - beforeTopDist) < 0.25,
            "Expected upper outer tower shaft to remain intact");

        var afterInside = sim.Wall.Raycast(camInside, dirOut, 80.0);
        Assert.NotNull(afterInside);
        Assert.True(Math.Abs(camInside.Distance(afterInside!.Value.Point) - beforeInsideDist) < 0.25,
            "Expected inner tower face at foot height to remain intact");
    }

    [Fact]
    public void PointHashGrid2d_and_LooseQuadtree2d_enemy_queries_match_brute_force()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Citadel);
        sim.Waves.Enemies.Clear();
        var rng = new Random(12345);
        for (int i = 0; i < 60; i++)
        {
            double x = (rng.NextDouble() * 2.0 - 1.0) * 140.0;
            double y = (rng.NextDouble() * 2.0 - 1.0) * 140.0;
            sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(x, y, sim.Terrain.SampleHeight(x, y)), FlankDir.North);
        }
        sim.Waves.RebuildEnemySpatialIndex();

        var center = new Vector2d(12.0, -8.0);
        const double radius = 38.0;

        // Compare LooseQuadtree2d range query to brute force
        var expected = sim.Waves.Enemies
            .Where(e => e.Alive && e.Pos.xy.Distance(center) <= radius)
            .Select(e => e.Id)
            .OrderBy(id => id)
            .ToList();
        var actual = sim.Waves.QueryEnemiesInRadius(center, radius)
            .Select(e => e.Id)
            .OrderBy(id => id)
            .ToList();
        Assert.Equal(expected, actual);

        // Compare PointHashGrid2d nearest query to brute force
        var expectedNearest = sim.Waves.Enemies
            .Where(e => e.Alive && e.Pos.xy.Distance(center) <= radius)
            .OrderBy(e => e.Pos.xy.Distance(center))
            .FirstOrDefault();
        var actualNearest = sim.Waves.QueryNearestEnemyInRadius(center, radius);
        Assert.Equal(expectedNearest?.Id, actualNearest?.Id);
    }

    [Fact]
    public void Commander_valley_is_960m_with_24_towers_9_districts_and_closed_manifold_meshes()
    {
        var sim = new SiegeSimulation(42, SiegeMode.Commander);

        Assert.Equal(193, sim.Terrain.GridNodes);
        Assert.Equal(5.0, sim.Terrain.GridCellSize, 6);
        Assert.Equal(480.0, sim.Terrain.WorldHalfExtent, 6);
        Assert.Equal(192, sim.Water.GridCells);
        Assert.Equal(192, sim.Nav.GridCells);
        Assert.Equal(3, sim.Terrain.ActiveRingCount);
        Assert.Equal(156.0, sim.Terrain.ActiveOuterRadius, 6);
        Assert.Equal(98.0, sim.Terrain.ActiveMidRadius, 6);
        Assert.Equal(46.0, sim.Terrain.ActiveInnerRadius, 6);

        int towers = sim.Wall.Blocks.Count(b => b.IsTower);
        int wallSegments = sim.Wall.Blocks.Count(b => !b.IsTower);
        Assert.Equal(24, towers);
        Assert.Equal(72, wallSegments);

        foreach (var b in sim.Wall.Blocks)
        {
            Assert.True(b.Mesh.IsClosed(), $"Commander block {b.Id} (tower={b.IsTower}, tier={b.Tier}) must be closed");
            Assert.True(b.Mesh.CheckValidity(bAllowNonManifoldVertices: false, eFailMode: FailMode.ReturnOnly), $"Block {b.Id} failed manifold validity");
            Assert.True(b.Volume > 80.0 && double.IsFinite(b.Volume), $"Invalid block {b.Id} volume {b.Volume}");
            Assert.True(b.Mesh.HasVertexUVs, $"Block {b.Id} must carry vertex UVs");
        }

        // All 3 concentric rings must block navigation across every flank on frame 0 (no polygon-corner seam gaps)
        for (int tier = 1; tier <= 3; tier++)
        {
            Assert.False(sim.Nav.HasBreachAcrossWall(tier), $"Intact Commander ring {tier} reported a false breach");
            foreach (FlankDir f in Enum.GetValues<FlankDir>())
                Assert.False(sim.Nav.HasBreachOnFlank(tier, f, sim.Terrain), $"Intact ring {tier} flank {f} reported a false breach");
        }

        // 5 inner castle districts + 4 Foreland Outposts at R = 268 m
        Assert.Equal(9, sim.Waves.Districts.Count);
        var outposts = sim.Waves.Districts.Where(d => d.IsOutpost).ToList();
        Assert.Equal(4, outposts.Count);
        Assert.All(outposts, o => Assert.InRange(o.Center.xy.Length, 260.0, 276.0));
        Assert.Contains(outposts, o => o.Perk == DistrictPerk.TimberMill);
        Assert.Contains(outposts, o => o.Perk == DistrictPerk.RiverWeir);
        Assert.Contains(outposts, o => o.Perk == DistrictPerk.WatchBeacon);
        Assert.Contains(outposts, o => o.Perk == DistrictPerk.ForwardRedoubt);

        // Physical NW sluice check: opening excavates dam saddle and floods moat; resealing restores dam rim height
        Assert.True(sim.Water.ReservoirChargeFraction(isNorthwest: true) > 0.95);
        Assert.True(sim.Water.ReservoirChargeFraction(isNorthwest: false) > 0.95);
        double diagR = 182.0 / Math.Sqrt(2.0);
        Assert.True(sim.Terrain.SampleHeight(diagR, diagR) < 1.0, "Great circular moat ditch should be excavated below 1.0 m off-causeway");
        Assert.True(sim.Terrain.SampleHeight(0.0, 182.0) > 4.2, "Raised north stone causeway should stand above 4.2 m");

        double damRimBefore = sim.Terrain.SampleHeight(sim.Terrain.DamSaddle.x, sim.Terrain.DamSaddle.y);
        double moatVolBefore = sim.Water.MoatVolume();
        double nwResBefore = sim.Water.ReservoirVolume(isNorthwest: true);
        Assert.True(sim.ToggleNorthwestDam());
        Assert.True(sim.NwDamBreached);
        Assert.True(sim.Terrain.SampleHeight(sim.Terrain.DamSaddle.x, sim.Terrain.DamSaddle.y) < damRimBefore - 4.0);
        for (int i = 0; i < 480; i++) sim.StepWater(0.05);
        double moatVolAfter = sim.Water.MoatVolume();
        double nwResAfter = sim.Water.ReservoirVolume(isNorthwest: true);
        Assert.True(nwResBefore - nwResAfter > 5000.0, $"Expected >5000 m3 NW sluice discharge, got {nwResBefore - nwResAfter:F1}");
        Assert.True(moatVolAfter > moatVolBefore + 50.0, $"Opening NW sluice must pour floodwater into moat (moat: {moatVolBefore:F1} -> {moatVolAfter:F1})");
        Assert.True(sim.ToggleNorthwestDam());
        Assert.False(sim.NwDamBreached);
        Assert.True(Math.Abs(sim.Terrain.SampleHeight(sim.Terrain.DamSaddle.x, sim.Terrain.DamSaddle.y) - damRimBefore) < 0.05);

        Assert.True(sim.Visibility.UsedExactVisibility2d);
        Assert.Equal(3, sim.Visibility.LastObstaclePolygons.Count);
        Assert.False(sim.Visibility.HasLineOfSight(new Vector2d(0.0, 0.0), new Vector2d(0.0, 268.0)));
        Assert.True(sim.Visibility.HasLineOfSight(new Vector2d(0.0, 240.0), new Vector2d(0.0, 420.0)));

        var contours = SiegeTerrain.ComputeContoursFromSnapshot(sim.Terrain.SnapshotHeights(), interval: 8.0);
        Assert.NotEmpty(contours);
    }

    [Fact]
    public void Commander_smoke_sequence_reaches_moat_and_passes_thresholds()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Commander);
        sim.Commander.StartWaveWithAutoPrep(sim);
        double bossR = 226.0;
        sim.Waves.SpawnEnemy(EnemyKind.BossTitan, new Vector3d(bossR, 0.0, sim.Terrain.SampleHeight(bossR, 0.0)), FlankDir.East);
        sim.BreachDam();
        sim.BreachMiddleDam();
        for (int i = 0; i < 240; i++) { sim.StepWater(1.0 / 30.0); sim.StepBattle(1.0 / 30.0); }
        Assert.True(sim.Water.MoatVolume() <= 100.0, $"Expected old 240-step smoke sequence to leave moat <= 100 m3, got {sim.Water.MoatVolume():F1}");

        for (int i = 0; i < 480; i++) sim.StepWater(0.05);

        double outerR = sim.Terrain.ActiveOuterRadius;
        double tier1Z = sim.Terrain.TierZ(1);
        var r1 = sim.Wall.ApplyImpact(new Vector3d(0.0, outerR, tier1Z + 3.5), 6.2, 11, sim.Terrain, isPlayerShot: true);
        sim.RecordImpact(r1);
        var r2 = sim.Wall.ApplyImpact(new Vector3d(outerR, 0.0, tier1Z + 3.5), 6.5, 12, sim.Terrain, isPlayerShot: false);
        sim.RecordImpact(r2);

        Assert.True(sim.TotalBreachedVolume > 5.0, $"Expected breached volume > 5, got {sim.TotalBreachedVolume:F2}");
        Assert.True(sim.Water.MoatVolume() > 100.0, $"Expected moat water > 100 m3 after extra steps, got {sim.Water.MoatVolume():F1}");
        Assert.True(sim.Waves.Districts.Count >= 9, $"Expected >= 9 districts, got {sim.Waves.Districts.Count}");
        Assert.True(sim.Waves.ActiveBoss != null || sim.Waves.BossesDefeated > 0, "Expected active or defeated boss");
    }

    [Fact]
    public void Commander_rubble_salvage_is_capped_per_wave_and_resets_on_next_wave()
    {
        var sim = new SiegeSimulation(42, SiegeMode.Commander);
        Assert.Equal(95.0, sim.Waves.StoneBudget, 6);
        Assert.Equal(35.0, sim.Waves.Progression.WaveRubbleSalvageCap, 6);

        // Losing Quarry without MasterMasons disables rubble salvage completely
        var quarry = sim.Waves.Districts.First(d => d.Perk == DistrictPerk.Quarry);
        quarry.Owner = DistrictOwner.Enemy;
        sim.RecordRubbleSettled(100.0);
        Assert.Equal(0.0, sim.Waves.WaveRubbleSalvaged, 6);
        Assert.Equal(95.0, sim.Waves.StoneBudget, 6);
        quarry.Owner = DistrictOwner.Defender;

        // Feed 20 chunks of 100 m^3 (would grant 100 m^3 uncapped); Commander caps salvage at 35 m^3 per wave
        for (int i = 0; i < 20; i++)
            sim.RecordRubbleSettled(100.0);

        Assert.Equal(35.0, sim.Waves.WaveRubbleSalvaged, 6);
        Assert.Equal(130.0, sim.Waves.StoneBudget, 6);

        // Starting the next wave resets the per-wave salvage accumulator
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        Assert.Equal(0.0, sim.Waves.WaveRubbleSalvaged, 6);

        // Grant MasterMasons through the public upgrade draft flow and verify cap rises to 55 m^3 (even if Quarry is lost)
        for (int guard = 0; guard < 40 && !sim.Waves.Progression.Has(SiegeUpgradeId.MasterMasons); guard++)
        {
            sim.Waves.Progression.QueueWaveDraft();
            sim.Waves.Progression.RollChoices();
            var pick = sim.Waves.Progression.CurrentChoices.FirstOrDefault(c => c.Id == SiegeUpgradeId.MasterMasons)
                       ?? sim.Waves.Progression.CurrentChoices[0];
            Assert.True(sim.Waves.Progression.ChooseUpgrade(pick.Id, sim.Waves));
        }
        Assert.True(sim.Waves.Progression.Has(SiegeUpgradeId.MasterMasons));
        Assert.Equal(55.0, sim.Waves.Progression.WaveRubbleSalvageCap, 6);

        quarry.Owner = DistrictOwner.Enemy;
        double stoneBefore = sim.Waves.StoneBudget;
        for (int i = 0; i < 20; i++)
            sim.RecordRubbleSettled(100.0);

        Assert.Equal(55.0, sim.Waves.WaveRubbleSalvaged, 6);
        Assert.Equal(stoneBefore + 55.0, sim.Waves.StoneBudget, 6);
    }

    [Fact]
    public void Commander_trebuchet_scaling_and_shaman_healing_are_bounded()
    {
        var sim = new SiegeSimulation(42, SiegeMode.Commander);

        // Verify sub-cap increments at Level 1 (base 0.82x, +0.18 Foundry, +0.10 WatchBeacon; 14.5 m base splash, +3.0 Foundry, +1.5 WatchBeacon)
        Assert.Equal(0.82, sim.Waves.Progression.TrebuchetDamageMultiplier(hasFoundry: false, hasBeacon: false), 6);
        Assert.Equal(0.92, sim.Waves.Progression.TrebuchetDamageMultiplier(hasFoundry: false, hasBeacon: true), 6);
        Assert.Equal(1.10, sim.Waves.Progression.TrebuchetDamageMultiplier(hasFoundry: true, hasBeacon: true), 6);
        Assert.Equal(14.5, sim.Waves.Progression.TrebuchetSplashRadius(hasFoundry: false, hasBeacon: false), 6);
        Assert.Equal(16.0, sim.Waves.Progression.TrebuchetSplashRadius(hasFoundry: false, hasBeacon: true), 6);
        Assert.Equal(19.0, sim.Waves.Progression.TrebuchetSplashRadius(hasFoundry: true, hasBeacon: true), 6);

        // Max out levels, ShrapnelBoulders rank 3, and ColossusCounterweight relic to pin exact upper caps (1.85x and 24.0 m)
        sim.Waves.Progression.AddXp(50_000, sim.Waves);
        for (int guard = 0; guard < 60 && sim.Waves.Progression.Rank(SiegeUpgradeId.ShrapnelBoulders) < SiegeProgression.MaxUpgradeRank; guard++)
        {
            sim.Waves.Progression.QueueWaveDraft();
            sim.Waves.Progression.RollChoices();
            var shrapnel = sim.Waves.Progression.CurrentChoices.FirstOrDefault(c => c.Id == SiegeUpgradeId.ShrapnelBoulders)
                           ?? sim.Waves.Progression.CurrentChoices[0];
            Assert.True(sim.Waves.Progression.ChooseUpgrade(shrapnel.Id, sim.Waves));
        }
        sim.Waves.Progression.GrantRelicFor(EnemyKind.BossBreaker, sim.Waves);

        Assert.Equal(1.85, sim.Waves.Progression.TrebuchetDamageMultiplier(hasFoundry: true, hasBeacon: true), 6);
        Assert.Equal(24.0, sim.Waves.Progression.TrebuchetSplashRadius(hasFoundry: true, hasBeacon: true), 6);

        // Non-stacking WarShaman aura + passive Citadel Owner recovery + preferredTarget counter-sortie
        sim.Commander.Enabled = false;
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.Enemies.Clear();

        var citadel = sim.Waves.Districts.First(d => d.Id == 5);
        citadel.Control = 0.20;
        citadel.Owner = DistrictOwner.Contested;

        var center = new Vector3d(0.0, 310.0, sim.Terrain.SampleHeight(0.0, 310.0));
        var injured = sim.Waves.SpawnEnemy(EnemyKind.Breaker, center, FlankDir.North);
        injured.Hp = injured.MaxHp - 120.0;
        double hpStart = injured.Hp;

        sim.Waves.SpawnEnemy(EnemyKind.WarShaman, center + new Vector3d(5.0, 0.0, 0.0), FlankDir.North);
        sim.Waves.SpawnEnemy(EnemyKind.WarShaman, center + new Vector3d(-5.0, 0.0, 0.0), FlankDir.North);
        sim.Waves.SpawnEnemy(EnemyKind.WarShaman, center + new Vector3d(0.0, 5.0, 0.0), FlankDir.North);

        for (int i = 0; i < 20; i++)
            sim.StepBattle(0.05); // 1.0 s total

        double healed = injured.Hp - hpStart;
        Assert.InRange(healed, 7.5, 9.5);

        // Step 6 more seconds with empty Citadel to confirm passive recovery flips Owner back to Defender
        for (int i = 0; i < 120; i++)
            sim.StepBattle(0.05);
        Assert.True(citadel.Control >= 0.50);
        Assert.Equal(DistrictOwner.Defender, citadel.Owner);

        // Preferred counter-sortie target overrides default inner-ward ordering
        var northWard = sim.Waves.Districts.First(d => d.Id == 1);
        var eastOutpost = sim.Waves.Districts.First(d => d.IsOutpost && d.Flank == FlankDir.East);
        northWard.Owner = DistrictOwner.Enemy;
        eastOutpost.Owner = DistrictOwner.Enemy;
        sim.Waves.StoneBudget = 200.0;
        var (launchedTarget, okSortie) = sim.LaunchCounterAttack(preferredTarget: eastOutpost);
        Assert.True(okSortie);
        Assert.Same(eastOutpost, launchedTarget);
    }

    [Fact]
    public void Commander_autonomous_engine_executes_traps_sluices_repairs_and_is_bit_deterministic()
    {
        // Part A: Pre-wave tower-trap arming keeps watchtower archers active, then mid-wave trap detonation, sluices, and StepMasons fire
        var sim = new SiegeSimulation(101, SiegeMode.Commander);
        sim.Commander.Doctrine = SiegeDoctrine.FloodAttrition;
        Assert.Equal(28, sim.Waves.Archers.Count(a => a.Active));

        Assert.True(sim.Commander.TryExecutePrepOrder(CommanderPrepOrder.ArmTowerTraps, sim));
        var stressed = sim.Wall.GetStressedTowers(0.32);
        Assert.NotEmpty(stressed);
        Assert.Empty(sim.PendingTowerFalls);
        Assert.Equal(28, sim.Waves.Archers.Count(a => a.Active)); // pre-notched standing watchtowers keep their archers!
        Assert.All(sim.Wall.Blocks, b => Assert.True(b.Mesh.IsClosed()));

        sim.Waves.StoneBudget = 180.0;
        sim.Commander.StartWaveWithAutoPrep(sim);
        Assert.Equal(0, sim.Commander.AutoBlocksPlaced); // walls still intact during pre-wave maintenance

        // Place a heavy BossBreaker right in the pre-notched tower's landing zone and a ShieldBearer phalanx in the NW moat
        var (trapBlock, trapInfo) = stressed[0];
        var tipDir = trapInfo.TipDirection.LengthSquared > 1e-6 ? trapInfo.TipDirection.Normalized : trapBlock.Bounds.Center.xy.Normalized;
        var landingXY = trapBlock.Bounds.Center.xy + tipDir * trapInfo.TowerHeight;
        var bossInTrap = sim.Waves.SpawnEnemy(EnemyKind.BossBreaker, new Vector3d(landingXY.x, landingXY.y, sim.Terrain.SampleHeight(landingXY.x, landingXY.y)), trapBlock.Flank);

        for (int k = 0; k < 4; k++)
            sim.Waves.SpawnEnemy(EnemyKind.ShieldBearer, new Vector3d(k * 3.0 - 4.5, 182.0, sim.Terrain.SampleHeight(0.0, 182.0)), FlankDir.North);

        static double OpenFloodVolume(SiegeSimulation s) =>
            s.Water.TotalVolume() - s.Water.ReservoirVolume(true) - s.Water.ReservoirVolume(false);

        double floodBefore = OpenFloodVolume(sim);
        for (int step = 0; step < 150; step++)
        {
            bossInTrap.Pos = new Vector3d(landingXY.x, landingXY.y, sim.Terrain.SampleHeight(landingXY.x, landingXY.y));
            if (step == 10)
            {
                // Open North breach mid-wave so only StepMasons (never pre-wave maintenance) can repair it
                var northBreachPt = new Vector3d(0.0, sim.Terrain.ActiveOuterRadius, sim.Terrain.TierZ(1) + 3.0);
                sim.RecordImpact(sim.Wall.ApplyImpact(northBreachPt, 7.2, 7701, sim.Terrain, isPlayerShot: false));
                Assert.True(sim.Nav.HasBreachOnFlank(1, FlankDir.North, sim.Terrain));
            }
            sim.StepWater(0.05);
            var ev = sim.StepBattle(0.05);
            foreach (var cs in ev.CommanderShots)
            {
                if (cs.HitsWall)
                    sim.RecordImpact(sim.Wall.ApplyImpact(cs.Target, cs.Radius, 8000 + step, sim.Terrain, isPlayerShot: true), ev);
                else
                    sim.ApplyBoulderSplash(cs.Target, 16.0, 140.0, ev);
            }
        }

        double floodAfter = OpenFloodVolume(sim);
        Assert.True(sim.Commander.TowerTrapShots >= 1, "Autonomous commander must detonate pre-notched tower trap onto heavy enemy");
        Assert.True(sim.Commander.ArtilleryShots >= 2, "Autonomous commander must fire trebuchet volleys");
        Assert.True(sim.Commander.SluiceCycles >= 1 && floodAfter > floodBefore + 2500.0, $"FloodAttrition commander must open NW sluice and release >2500 m3 floodwater (released={floodAfter - floodBefore:F1})");
        Assert.True(sim.Commander.AutoBlocksPlaced >= 1, "Mid-wave StepMasons must place a closed buttress in the open North breach");
        Assert.All(sim.Wall.Blocks, b => Assert.True(b.Mesh.IsClosed()));

        // Part B: Bit-determinism across repeated seeded runs + background flow-field and Visibility2d rebuild equivalence
        static SiegeSimulation RunDeterministicSlice(bool backgroundNav)
        {
            var s = new SiegeSimulation(107, SiegeMode.Commander, useBackgroundNavigation: backgroundNav);
            s.Commander.Doctrine = SiegeDoctrine.Balanced;
            s.Commander.FocusFlank = FlankDir.North;
            s.Commander.StartWaveWithAutoPrep(s);
            Assert.False(s.Visibility.HasLineOfSight(new Vector2d(0.0, 140.0), new Vector2d(0.0, 175.0)));

            for (int step = 0; step < 40; step++)
            {
                s.PumpBackgroundWork();
                s.StepWater(0.05);
                var ev = s.StepBattle(0.05);
                if (step == 35)
                {
                    var cut = s.Wall.ApplyImpact(new Vector3d(0.0, s.Terrain.ActiveOuterRadius, s.Terrain.TierZ(1) + 3.0), 7.2, 9101, s.Terrain, isPlayerShot: false);
                    s.RecordImpact(cut, ev);
                    if (backgroundNav) s.WaitForBackgroundWork();
                }
                foreach (var cs in ev.CommanderShots)
                {
                    if (!cs.HitsWall)
                        s.ApplyBoulderSplash(cs.Target, 15.0, 130.0, ev);
                }
            }
            if (backgroundNav) s.WaitForBackgroundWork();
            return s;
        }

        var runA = RunDeterministicSlice(backgroundNav: false);
        var runB = RunDeterministicSlice(backgroundNav: false);
        Assert.Equal(runA.Waves.KeepHp, runB.Waves.KeepHp);
        Assert.Equal(runA.Waves.StoneBudget, runB.Waves.StoneBudget);
        Assert.Equal(runA.TrebuchetReloadRemaining, runB.TrebuchetReloadRemaining);
        Assert.Equal(runA.Commander.ArtilleryShots, runB.Commander.ArtilleryShots);
        Assert.Equal(runA.Waves.Enemies.Count, runB.Waves.Enemies.Count);
        for (int i = 0; i < runA.Waves.Enemies.Count; i++)
        {
            Assert.Equal(runA.Waves.Enemies[i].Pos, runB.Waves.Enemies[i].Pos);
            Assert.Equal(runA.Waves.Enemies[i].Hp, runB.Waves.Enemies[i].Hp);
        }

        // Verify background flow-field and Visibility2d actually ran and match synchronous evaluation across the new North breach
        var runBg = RunDeterministicSlice(backgroundNav: true);
        Assert.True(runA.Visibility.HasLineOfSight(new Vector2d(0.0, 140.0), new Vector2d(0.0, 175.0)));
        Assert.True(runBg.Visibility.HasLineOfSight(new Vector2d(0.0, 140.0), new Vector2d(0.0, 175.0)));
        Assert.Equal(runA.Visibility.WallVersion, runBg.Visibility.WallVersion);
        Assert.Equal(runA.Nav.SampleApproachDistance(0.0, 175.0), runBg.Nav.SampleApproachDistance(0.0, 175.0), 6);
        Assert.Equal(runA.Nav.SampleFlow(0.0, 175.0), runBg.Nav.SampleFlow(0.0, 175.0));
    }

    [Fact]
    public void ComputeDetailedStructuralMetrics_false_matches_collapse_and_never_stores_zero_metrics()
    {
        // (a) Default EvaluateWallStructure always computes real detailed metrics (no fabricated zeros).
        var intact = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(-6, -2, 0), new Vector3d(6, 2, 8)));
        double intactVol = MeshMeasurements.VolumeArea(intact, intact.TriangleIndices(), intact.GetVertex).x;
        var fullIntact = SiegeWall.EvaluateWallStructure(intact, 1, groundZ: 0.0, intactVol);
        Assert.False(fullIntact.ShouldCollapse);
        Assert.True(fullIntact.MinThickness >= 3.5);

        // (b) On a live chip above 62% remaining volume:
        //     - default ComputeDetailedStructuralMetrics=true stores real MinThickness > 0;
        //     - ComputeDetailedStructuralMetrics=false leaves StructuralInfo == null (never fabricated 0.0).
        var simFull = new SiegeSimulation(7, SiegeMode.Toybox);
        var simFast = new SiegeSimulation(7, SiegeMode.Toybox);
        simFull.Wall.FractureVisualRubble = false;
        simFast.Wall.FractureVisualRubble = false;
        simFull.Wall.ComputeDetailedStructuralMetrics = true;
        simFast.Wall.ComputeDetailedStructuralMetrics = false;

        var blk = simFull.Wall.Blocks.First(b => !b.IsTower && b.Tier == 1);
        var hit1 = blk.Bounds.Center + new Vector3d(-1.5, -blk.Bounds.Depth * 0.5, 0.0);
        var hit2 = blk.Bounds.Center + new Vector3d(1.5, -blk.Bounds.Depth * 0.5, 0.0);

        var r1Full = simFull.Wall.ApplyImpact(hit1, 2.5, seed: 111, simFull.Terrain);
        var r1Fast = simFast.Wall.ApplyImpact(hit1, 2.5, seed: 111, simFast.Terrain);
        var sFull = r1Full.AddedOrUpdatedBlocks.First();
        var sFast = r1Fast.AddedOrUpdatedBlocks.First();
        Assert.True(sFull.Volume >= sFull.IntactVolume * SiegeWall.OverhangCollapseVolumeFraction);
        Assert.NotNull(sFull.StructuralInfo);
        double groundZ = simFull.Terrain.SampleHeight(sFull.Bounds.Center.x, sFull.Bounds.Center.y);
        var expectedInfo = SiegeWall.EvaluateWallStructure(sFull.Mesh, sFull.Id, groundZ, sFull.IntactVolume, sFull.SpatialTree);
        Assert.Equal(expectedInfo.MinThickness, sFull.StructuralInfo!.Value.MinThickness, 12);
        Assert.Equal(expectedInfo.OverhangFraction, sFull.StructuralInfo.Value.OverhangFraction, 12);
        Assert.True(sFull.StructuralInfo.Value.MinThickness > 0.0);
        Assert.Null(sFast.StructuralInfo);

        // (c) Multi-hit collapse decisions and breached volumes remain bit-identical.
        var r2Full = simFull.Wall.ApplyImpact(hit2, 4.6, seed: 222, simFull.Terrain);
        var r2Fast = simFast.Wall.ApplyImpact(hit2, 4.6, seed: 222, simFast.Terrain);
        Assert.Equal(r2Full.CollapsedCount, r2Fast.CollapsedCount);
        Assert.Equal(r2Full.BreachedVolume, r2Fast.BreachedVolume, 12);
        Assert.Equal(simFull.Wall.Blocks.Count, simFast.Wall.Blocks.Count);
        Assert.Equal(simFull.Wall.Blocks.Sum(b => b.Volume), simFast.Wall.Blocks.Sum(b => b.Volume), 12);
    }

    [Fact]
    public void QueryEnemiesInRadius_finds_enemy_spawned_after_empty_query()
    {
        var director = new SiegeWaveDirector(7, SiegeMode.Toybox);
        Assert.Empty(director.QueryEnemiesInRadius(Vector2d.Zero, 100.0));

        var spawned = director.SpawnEnemy(EnemyKind.Raider, new Vector3d(12.0, -8.0, 0.0), FlankDir.South);
        var found = director.QueryEnemiesInRadius(new Vector2d(10.0, -10.0), 25.0);
        Assert.Contains(found, e => e.Id == spawned.Id);
    }

    [Fact]
    public void SyncArchers_detects_wall_reference_or_outpost_owner_change()
    {
        var sim = new SiegeSimulation(7, SiegeMode.Commander);
        var director = sim.Waves;
        director.SyncArchers(sim.Wall);

        // (a) Outpost owner change updates archer Active flag immediately.
        var outpost = director.Districts.First(d => d.IsOutpost);
        var opArcher = director.Archers.First(a => a.BlockId == -100 - outpost.Id);
        Assert.True(opArcher.Active);
        outpost.Owner = DistrictOwner.Enemy;
        director.SyncArchers(sim.Wall);
        Assert.False(opArcher.Active);
        outpost.Owner = DistrictOwner.Defender;
        director.SyncArchers(sim.Wall);
        Assert.True(opArcher.Active);

        // (b) Replacing SiegeWall with a different instance that happens to share Version must still re-sync.
        var otherSim = new SiegeSimulation(8, SiegeMode.Toybox);
        Assert.Equal(sim.Wall.Version, otherSim.Wall.Version);
        var towerArcher = director.Archers.First(a => a.BlockId > 0);
        Assert.True(towerArcher.Active);
        towerArcher.BlockId = 999999; // invalid ID in otherSim.Wall
        director.SyncArchers(otherSim.Wall);
        Assert.False(towerArcher.Active);
    }
}

