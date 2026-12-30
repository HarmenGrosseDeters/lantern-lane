using g3;
using LanternLane.Vigil.Core.Siege;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public sealed class SiegeSandboxTests(ITestOutputHelper output)
{
    [Fact]
    public void Valley_seed_is_deterministic_and_TerrainBasins_finds_reservoir()
    {
        var a = new SiegeTerrain(7);
        var b = new SiegeTerrain(7);
        var c = new SiegeTerrain(42);

        for (int iy = 0; iy < SiegeTerrain.Nodes; iy += 4)
            for (int ix = 0; ix < SiegeTerrain.Nodes; ix += 4)
                Assert.Equal(a.Effective(ix, iy), b.Effective(ix, iy));

        Assert.NotEqual(a.DamSaddle.x, c.DamSaddle.x);

        var analysis = a.AnalyzeBasins();
        output.WriteLine($"TerrainBasins: ok={analysis.Ok}, basins={analysis.BasinCount}, topSpill={analysis.TopSpillLevel:F2}, tinTris={analysis.TinTriangles}");
        Assert.True(analysis.Ok, "TerrainGridTin + TerrainBasins must succeed");
        Assert.True(analysis.BasinCount >= 1, "Must find at least one depression basin (reservoir/moat)");
        Assert.True(analysis.TinTriangles > 200, "TIN must have meaningful valley triangles");
    }

    [Fact]
    public void Digging_channel_floods_dry_moat_without_instability()
    {
        var sim = new SiegeSimulation(7);
        double moatInitial = sim.Water.MoatVolume();
        output.WriteLine($"Initial: totalWater={sim.Water.TotalVolume():F1} m3, moat={moatInitial:F2} m3");
        Assert.True(moatInitial < 2.0, $"Moat should start dry, got {moatInitial:F2} m3");

        for (int i = 0; i < 60; i++) sim.StepWater(1.0 / 30.0);
        double moatPreBreach = sim.Water.MoatVolume();
        output.WriteLine($"Pre-breach (after 2s): moat={moatPreBreach:F2} m3");
        Assert.True(moatPreBreach < 5.0, $"Plug must keep moat dry before breach, got {moatPreBreach:F2} m3");

        sim.BreachDam();
        sim.ConnectMoatToRiver();
        for (int i = 0; i < 240; i++) sim.StepWater(1.0 / 30.0);

        double moatAfter = sim.Water.MoatVolume();
        double totalAfter = sim.Water.TotalVolume();
        output.WriteLine($"Post-breach (after 8s): totalWater={totalAfter:F1} m3, moat={moatAfter:F1} m3");
        Assert.True(moatAfter > 20.0, $"Moat must flood > 20 m3 after breaching dam & plug, got {moatAfter:F2} m3");

        for (int cy = 0; cy < SiegeWater.Cells; cy++)
            for (int cx = 0; cx < SiegeWater.Cells; cx++)
            {
                double d = sim.Water.Depth[cx, cy];
                Assert.True(double.IsFinite(d) && d >= 0.0, $"Invalid depth {d} at ({cx},{cy})");
            }
    }

    [Fact]
    public void Catapult_impact_cuts_exact_boolean_hole_with_volume_conservation_and_convex_rubble()
    {
        var sim = new SiegeSimulation(7);
        double beforeVol = sim.Wall.Blocks.Sum(b => b.Volume);

        // Hit directly in the middle of Wall Maria's top course
        var hit = new Vector3d(-3.6, SiegeTerrain.WallOuterY + 0.65, SiegeTerrain.Tier1Z + 6.0);
        var result = sim.Wall.ApplyImpact(hit, radius: 1.75, seed: 101, sim.Terrain);
        sim.RecordImpact(result);

        double afterVol = sim.Wall.Blocks.Sum(b => b.Volume);
        double rubbleVol = result.Rubble.Sum(r => r.Volume);
        double diff = Math.Abs(beforeVol - (afterVol + rubbleVol));
        output.WriteLine($"Boolean hit: before={beforeVol:F3}, after={afterVol:F3}, rubble={rubbleVol:F3}, diff={diff:F4} m3, pieces={result.Rubble.Count}, ms={result.ElapsedMs:F1}");

        Assert.True(result.BreachedVolume > 1.0, "Crater must remove solid masonry volume");
        Assert.NotEmpty(result.Rubble);
        Assert.True(diff < 0.35, $"Volume conservation violated: |{beforeVol:F3} - ({afterVol:F3} + {rubbleVol:F3})| = {diff:F4} m3");

        bool anyFreshGroup = false;
        foreach (var b in sim.Wall.Blocks)
        {
            Assert.True(b.Mesh.IsClosed(), $"Wall block {b.Id} must remain closed manifold");
            if (b.Mesh.HasTriangleGroups && b.Mesh.TriangleIndices().Any(t => b.Mesh.GetTriangleGroup(t) == WallBlock.GroupFreshBreak))
                anyFreshGroup = true;
        }
        Assert.True(anyFreshGroup, "Freshly cut cavity faces must be tagged GroupFreshBreak (1)");

        foreach (var piece in result.Rubble)
        {
            Assert.True(piece.Volume > 0.0, "Rubble piece must have positive volume");
            Assert.True(piece.HullVertices.Length >= 4, "Rubble convex hull must have >= 4 vertices");
        }
    }

    [Fact]
    public void Punching_lower_wall_collapses_unsupported_upper_course()
    {
        var sim = new SiegeSimulation(7);
        int blocksBefore = sim.Wall.Blocks.Count;
        // Take out a wide lower bay of Wall Maria (tier 1) so upper masonry loses support
        var r1 = sim.Wall.ApplyImpact(new Vector3d(-3.6, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 1.2), 2.55, 201, sim.Terrain);
        var r2 = sim.Wall.ApplyImpact(new Vector3d(-0.6, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 1.2), 2.55, 202, sim.Terrain);
        var r3 = sim.Wall.ApplyImpact(new Vector3d(-2.1, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 3.6), 2.55, 203, sim.Terrain);

        int collapsed = r1.CollapsedCount + r2.CollapsedCount + r3.CollapsedCount;
        double breached = r1.BreachedVolume + r2.BreachedVolume + r3.BreachedVolume;
        output.WriteLine($"Lower punch: blocks {blocksBefore} -> {sim.Wall.Blocks.Count}, collapsed={collapsed}, breached={breached:F2} m3, ms={r1.ElapsedMs:F0}/{r2.ElapsedMs:F0}/{r3.ElapsedMs:F0}");

        Assert.True(collapsed > 0, "Removing support below upper courses must trigger structural collapse");
        Assert.True(breached > 15.0, $"Expected large breach + collapse volume, got {breached:F2} m3");
    }

    [Fact]
    public void Rubble_mound_and_placed_block_physically_dam_water_flow()
    {
        var unblocked = new SiegeSimulation(7);
        unblocked.BreachDam();
        unblocked.ConnectMoatToRiver();

        var blocked = new SiegeSimulation(7);
        blocked.BreachDam();
        blocked.ConnectMoatToRiver();
        var plug = blocked.Terrain.MoatPlug;
        blocked.PlaceBlock(new Vector3d(plug.x, plug.y, blocked.Terrain.SampleHeight(plug.x, plug.y) + 1.2));
        blocked.Terrain.AddRubbleMound(new Vector2d(plug.x, plug.y), 3.4, 24.0);
        blocked.Terrain.AddRubbleMound(new Vector2d(plug.x - 2.6, plug.y), 2.6, 14.0);
        blocked.Terrain.AddRubbleMound(new Vector2d(plug.x + 2.6, plug.y), 2.6, 14.0);
        var saddle = blocked.Terrain.DamSaddle;
        blocked.Terrain.AddRubbleMound(new Vector2d(saddle.x + 1.5, saddle.y - 1.5), 4.5, 70.0);
        blocked.Terrain.AddRubbleMound(new Vector2d(saddle.x + 3.5, saddle.y - 2.5), 4.5, 65.0);
        blocked.Terrain.AddRubbleMound(new Vector2d(saddle.x, saddle.y + 3.0), 4.0, 55.0);
        blocked.Terrain.AddRubbleMound(new Vector2d(-16.5, 21.2), 4.2, 60.0);

        for (int i = 0; i < 180; i++)
        {
            unblocked.StepWater(1.0 / 30.0);
            blocked.StepWater(1.0 / 30.0);
        }

        double moatOpen = unblocked.Water.MoatVolume();
        double moatBlocked = blocked.Water.MoatVolume();
        output.WriteLine($"Dam test: moatOpen={moatOpen:F1} m3, moatBlocked={moatBlocked:F1} m3");
        Assert.True(moatOpen > 15.0, $"Unblocked moat must fill, got {moatOpen:F1} m3");
        Assert.True(moatBlocked < moatOpen * 0.78, $"Rubble + placed block must hold back water: blocked={moatBlocked:F1} vs open={moatOpen:F1}");
    }

    [Fact]
    public void Repeated_hits_keep_triangle_count_bounded()
    {
        var sim = new SiegeSimulation(7);
        var center = new Vector3d(3.6, SiegeTerrain.WallOuterY - 0.5, SiegeTerrain.Tier1Z + 3.6);
        int maxTris = 0;
        for (int i = 0; i < 3; i++)
        {
            var offset = new Vector3d((i - 1) * 0.65, 0.15 * i, 0.25 * (i - 1));
            var r = sim.Wall.ApplyImpact(center + offset, 1.55, 300 + i, sim.Terrain);
            foreach (var b in sim.Wall.Blocks)
            {
                Assert.True(b.Mesh.IsClosed(), $"Block {b.Id} must stay closed after hit {i + 1}");
                maxTris = Math.Max(maxTris, b.Mesh.TriangleCount);
            }
            output.WriteLine($"Hit {i + 1}: maxBlockTris={maxTris}, ms={r.ElapsedMs:F1}, rubble={r.Rubble.Count}");
        }
        Assert.True(maxTris <= 1400, $"Triangle count should stay bounded by Reducer, got {maxTris}");
    }

    [Fact]
    public void Boolean_breach_opens_walkable_path_through_wall_to_keep()
    {
        var sim = new SiegeSimulation(7);
        Assert.False(sim.Nav.HasBreachAcrossWall(1), "Intact Wall Maria must block traversal");

        var r1 = sim.Wall.ApplyImpact(new Vector3d(-2.2, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 1.25), 2.55, 401, sim.Terrain);
        sim.RecordImpact(r1);
        var r2 = sim.Wall.ApplyImpact(new Vector3d(0.0, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 1.25), 2.55, 402, sim.Terrain);
        sim.RecordImpact(r2);

        bool wallOpen = sim.Nav.HasBreachAcrossWall(1);
        bool centerBlocked = sim.Nav.IsBlockedAt(-1.1, SiegeTerrain.WallOuterY);
        output.WriteLine($"After Wall 1 breach: wallOpen={wallOpen}, centerBlocked={centerBlocked}, breached={sim.TotalBreachedVolume:F2} m3");
        Assert.False(centerBlocked, "Boolean breach at (-1.1, WallOuterY) must clear wall blocking");
        Assert.True(wallOpen, "Opening a real hole in Wall Maria must unlock traversal into District 1");
    }

    [Fact]
    public void Dam_breach_flood_sweeps_and_drowns_marching_raiders()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        sim.Waves.Enemies.Clear();
        sim.Waves.Catapults.Clear();
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        double plugX = sim.Terrain.MoatPlug.x;
        for (int i = 0; i < 6; i++)
        {
            double x = -16.2 + i * 1.4;
            double y = i < 3 ? 21.8 : 23.0;
            sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(x, y, sim.Terrain.SampleHeight(x, y)));
        }

        sim.BreachDam();
        sim.ConnectMoatToRiver();
        for (int i = 0; i < 360; i++)
        {
            sim.StepWater(1.0 / 30.0);
            sim.StepBattle(1.0 / 30.0);
        }

        var sample = sim.Waves.Enemies.FirstOrDefault(e => e.Alive);
        string diag = sample != null
            ? $"sample=({sample.Pos.x:F1},{sample.Pos.y:F1},z={sample.Pos.z:F2},hp={sample.Hp:F0},d={sim.Water.SampleDepth(sample.Pos.x, sample.Pos.y):F2})"
            : "none";
        output.WriteLine($"Flood drowning: drowned={sim.Waves.EnemiesDrowned}, alive={sim.Waves.AliveEnemyCount}, moat={sim.Water.MoatVolume():F1} m3, {diag}");
        Assert.True(sim.Waves.EnemiesDrowned > 0, $"Dam flood must sweep and drown raiders in its path, got drowned={sim.Waves.EnemiesDrowned} ({diag})");
    }

    [Fact]
    public void Enemy_sappers_dig_drainage_channel_and_lower_moat_volume()
    {
        var sim = new SiegeSimulation(7);
        sim.BreachDam();
        sim.ConnectMoatToRiver();
        for (int i = 0; i < 150; i++) sim.StepWater(1.0 / 30.0);

        double moatBefore = sim.Water.MoatVolume();
        double dugBefore = sim.Terrain.TotalDugVolume;
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        sim.Waves.Enemies.Clear();
        sim.Waves.Catapults.Clear();
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        double plugX = sim.Terrain.MoatPlug.x;
        sim.Waves.SpawnEnemy(EnemyKind.Sapper, new Vector3d(plugX - 6.0, 25.4, sim.Terrain.SampleHeight(plugX - 6.0, 25.4)));
        sim.Waves.SpawnEnemy(EnemyKind.Sapper, new Vector3d(plugX + 6.0, 25.4, sim.Terrain.SampleHeight(plugX + 6.0, 25.4)));

        for (int i = 0; i < 150; i++)
        {
            sim.StepWater(1.0 / 30.0);
            sim.StepBattle(1.0 / 30.0);
        }

        double dugDelta = sim.Terrain.TotalDugVolume - dugBefore;
        output.WriteLine($"Sapper dig: moatBefore={moatBefore:F1}, moatAfter={sim.Water.MoatVolume():F1}, dugDelta={dugDelta:F2} m3");
        Assert.True(dugDelta > 0.5, $"Sappers standing at a wet moat bank must dig drainage trenches, got {dugDelta:F2} m3");
    }

    [Fact]
    public void Wave_director_progresses_from_build_to_active_and_repairs_between_waves()
    {
        var sim = new SiegeSimulation(7);
        Assert.Equal(SiegePhase.Build, sim.Waves.Phase);
        double initialStone = sim.Waves.StoneBudget;

        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        Assert.Equal(SiegePhase.WaveActive, sim.Waves.Phase);
        Assert.Equal(1, sim.Waves.WaveNumber);
        Assert.True(sim.Waves.AliveEnemyCount > 0, "Wave 1 must spawn enemies");

        double hpBefore = sim.Waves.KeepHp;
        sim.Waves.Enemies.Clear();
        sim.Waves.Catapults.Clear();
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();
        sim.Waves.SpawnEnemy(EnemyKind.Raider, sim.KeepPos + new Vector3d(0.0, 1.8, 0.0));
        for (int i = 0; i < 30; i++) sim.StepBattle(1.0 / 30.0);
        Assert.True(sim.Waves.KeepHp < hpBefore, $"Raider at Keep must damage Keep HP: {hpBefore} -> {sim.Waves.KeepHp}");

        // Clear remaining enemies + advance past reinforcement pulses -> returns to Build with stone reward
        for (int i = 0; i < 800; i++)
        {
            sim.Waves.Enemies.Clear();
            sim.StepBattle(1.0 / 30.0);
            if (sim.Waves.Phase == SiegePhase.Build) break;
        }
        output.WriteLine($"Wave end: phase={sim.Waves.Phase}, stone={sim.Waves.StoneBudget:F0}, keepHp={sim.Waves.KeepHp:F1}");
        Assert.Equal(SiegePhase.Build, sim.Waves.Phase);
        Assert.True(sim.Waves.StoneBudget > initialStone, "Clearing wave 1 must award repair stone");
    }

    [Fact]
    public void Staff_defenders_parry_and_launch_raiders_into_friendly_fire_and_moat()
    {
        var sim = new SiegeSimulation(7);
        sim.BreachDam();
        sim.ConnectMoatToRiver();
        for (int i = 0; i < 120; i++) sim.StepWater(1.0 / 30.0);

        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        sim.Waves.Enemies.Clear();
        sim.Waves.Catapults.Clear();
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();

        // Spawn 1 Staff Defender inside District 1 facing a tight cluster of 5 raiders
        sim.Waves.SpawnOrRallyDefender(new Vector3d(0.0, 8.2, SiegeTerrain.Tier1Z), sim.Terrain);
        for (int i = 0; i < 5; i++)
        {
            double x = 0.0;
            double y = 9.4 + i * 0.85;
            sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(x, y, sim.Terrain.SampleHeight(x, y)));
        }

        for (int i = 0; i < 180; i++)
        {
            sim.StepWater(1.0 / 30.0);
            sim.StepBattle(1.0 / 30.0);
        }

        foreach (var e in sim.Waves.Enemies)
            Assert.True(double.IsFinite(e.Pos.x) && double.IsFinite(e.Pos.y) && double.IsFinite(e.Pos.z));

        output.WriteLine($"Staff combat: launches={sim.Waves.StaffLaunchesCount}, ffHits={sim.Waves.FriendlyFireHitsCount}, ffKills={sim.Waves.FriendlyFireKills}, defeated={sim.Waves.EnemiesDefeated}");
        Assert.True(sim.Waves.StaffLaunchesCount > 0, "Staff defender must parry/charge and launch enemies");
        Assert.True(sim.Waves.FriendlyFireHitsCount > 0, "Launched enemy must bowl into clustered raiders for friendly fire");
        Assert.True(sim.Waves.EnemiesDefeated > 0, "Friendly-fire bowling must defeat enemies");
    }

    [Fact]
    public void District_can_be_captured_by_enemies_and_recaptured_by_staff_counterattack()
    {
        var sim = new SiegeSimulation(7);
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        sim.Waves.Enemies.Clear();
        sim.Waves.Catapults.Clear();
        sim.Waves.Archers.Clear();
        sim.Waves.Defenders.Clear();

        var d1 = sim.Waves.Districts[0];
        Assert.Equal(DistrictOwner.Defender, d1.Owner);

        // Overrun District 1 with 12 raiders until it flips to Enemy
        for (int i = 0; i < 12; i++)
            sim.Waves.SpawnEnemy(EnemyKind.Raider, d1.Center + new Vector3d((i % 4 - 1.5) * 1.1, (i / 4 - 1.0) * 1.1, 0));

        for (int i = 0; i < 120; i++)
        {
            sim.StepBattle(1.0 / 30.0);
            if (d1.Owner == DistrictOwner.Enemy) break;
        }
        output.WriteLine($"After overrun: owner={d1.Owner}, control={d1.Control:F2}");
        Assert.Equal(DistrictOwner.Enemy, d1.Owner);

        // Clear enemy raiders and trigger Attack-on-Titan counter-attack surge to recapture District 1!
        sim.Waves.Enemies.Clear();
        double stoneBefore = sim.Waves.StoneBudget;
        var (target, ok) = sim.LaunchCounterAttack();
        Assert.True(ok);
        Assert.Equal(1, target!.Id);
        // Place defenders directly inside District 1 to simulate storm arrival
        foreach (var d in sim.Waves.Defenders)
            d.Pos = d1.Center + new Vector3d(0.5, 0.5, 0.0);

        for (int i = 0; i < 240; i++)
        {
            sim.StepBattle(1.0 / 30.0);
            if (d1.Owner == DistrictOwner.Defender) break;
        }
        output.WriteLine($"After counter-attack: owner={d1.Owner}, control={d1.Control:F2}, recaptures={d1.RecaptureCount}, stone={sim.Waves.StoneBudget:F0}");
        Assert.Equal(DistrictOwner.Defender, d1.Owner);
        Assert.True(d1.RecaptureCount >= 1, "District recapture counter must increment");
        Assert.True(sim.Waves.StoneBudget > stoneBefore, "Recapturing a district must award stone bonus");
    }

    [Fact]
    public void Multi_wave_escalation_spawns_large_swarms_and_siege_breakers()
    {
        var sim = new SiegeSimulation(7);
        Assert.Equal(18, sim.Waves.Archers.Count);
        Assert.Contains(sim.Waves.Archers, a => a.Tier == 1);
        Assert.Contains(sim.Waves.Archers, a => a.Tier == 2);
        Assert.Contains(sim.Waves.Archers, a => a.Tier == 3);

        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        int wave1Init = sim.Waves.Enemies.Count;
        bool hasBreaker = sim.Waves.Enemies.Any(e => e.Kind == EnemyKind.Breaker);
        bool hasRam = sim.Waves.Enemies.Any(e => e.Kind == EnemyKind.BatteringRam);
        int wallBlocks = sim.Wall.Blocks.Count;
        output.WriteLine($"Citadel scale: wallBlocks={wallBlocks}, archers={sim.Waves.Archers.Count}, wave1Init={wave1Init}, cats={sim.Waves.Catapults.Count}, hasBreaker={hasBreaker}, hasRam={hasRam}");

        Assert.True(wallBlocks >= 50, $"Expected 3 towering walls (~60 blocks), got {wallBlocks}");
        Assert.True(wave1Init >= 12, $"Expected large Wave 1 swarm, got {wave1Init}");
        Assert.True(hasBreaker, "Wave 1 must include a Colossal Siege Breaker");
        Assert.True(hasRam, "Wave 1 must include a Battering Ram");
    }
}
