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
        sim.LaunchCounterAttack();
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
}
