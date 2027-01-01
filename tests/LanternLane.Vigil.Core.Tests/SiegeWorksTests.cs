using g3;
using LanternLane.Vigil.Core.Siege;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class SiegeWorksTests
{
    [Fact]
    public void SiegeWorks_trenches_carve_terrain_and_trigger_assault_only_on_wall_contact()
    {
        var sim = new SiegeSimulation(101, SiegeMode.SiegeWorks)
        {
            AutoDecideAll = false,
            WorksPolicy = new IdleSiegeWorksPolicy()
        };
        var works = sim.Works!;
        Assert.Equal(SiegeWorksPhase.Digging, works.Phase);
        Assert.NotEmpty(works.Trenches);

        var lead = works.Trenches[0];
        var segMid = Vector2d.Lerp(lead.Segments[0], lead.Segments[1], 0.5);
        double heightBefore = sim.Terrain.SampleHeight(segMid.x, segMid.y);

        // Advance until the first trench segment finishes carving — assault must NOT trigger yet.
        int guard = 0;
        while (works.TrenchSegmentsCarved == 0 && guard++ < 400)
        {
            sim.StepSiegeWorks(0.05);
            Assert.NotEqual(SiegeWorksPhase.Assault, works.Phase);
        }
        Assert.True(works.TrenchSegmentsCarved >= 1, "Expected at least one physical trench segment carved");
        double heightAfter = sim.Terrain.SampleHeight(segMid.x, segMid.y);
        Assert.True(heightAfter < heightBefore - 0.5, $"Expected terrain height to drop along sap segment ({heightBefore:F2} -> {heightAfter:F2})");
        Assert.Equal(SiegeWorksPhase.Digging, works.Phase);

        // Keep digging until trench reaches moat lip (R <= 198 m) and launches Assault.
        guard = 0;
        while (works.Phase == SiegeWorksPhase.Digging && guard++ < 3000)
            sim.StepSiegeWorks(0.05);

        Assert.Equal(SiegeWorksPhase.Assault, works.Phase);
        Assert.Equal(1, works.AssaultsLaunched);
        Assert.True(sim.Waves.AliveEnemyCount > 0);
        Assert.Contains(works.Trenches, t => t.ReachedWall && t.HeadXY.Length <= SiegeWorksState.MoatAssaultRadius + 0.5);
    }

    [Fact]
    public void SiegeWorks_flooded_trench_halts_digging_drains_resolve_and_opens_new_sap()
    {
        var sim = new SiegeSimulation(102, SiegeMode.SiegeWorks)
        {
            AutoDecideAll = false,
            WorksPolicy = new IdleSiegeWorksPolicy()
        };
        var works = sim.Works!;
        double resolveBefore = works.EnemyResolve;
        var trench = works.Trenches[0];

        // Shallow water without a breached dam must NOT falsely count as a counter-work flood.
        sim.Water.AddDepthInRadius(trench.HeadXY, 16.0, 0.70);
        sim.StepSiegeWorks(0.05);
        Assert.False(trench.Flooded, "Shallow water without breached dam must not flood trench");

        // Now breach the dam and flood the active trench head directly.
        sim.BreachDam();
        sim.Water.AddDepthInRadius(trench.HeadXY, 24.0, 1.5);
        sim.StepSiegeWorks(0.05);

        Assert.True(trench.Flooded);
        Assert.True(trench.StoppedByCounterWork);
        Assert.True(works.TrenchesStoppedByCounterWork >= 1);
        Assert.True(works.EnemyResolve < resolveBefore, $"Expected flooded trench to lower EnemyResolve ({resolveBefore:F1} -> {works.EnemyResolve:F1})");
        Assert.True(works.Trenches.Any(t => t.Active), "Stopping all active trenches must open a fresh sap line rather than stalling");
    }

    [Fact]
    public void SiegeWorks_victory_at_zero_resolve_and_defeat_at_zero_morale_or_keep()
    {
        // Camp visual state monotonicity
        var simWin = new SiegeSimulation(103, SiegeMode.SiegeWorks);
        var worksWin = simWin.Works!;
        var fullCamp = worksWin.GetCampVisualState();
        worksWin.AdjustEnemyResolve(-50.0);
        var halfCamp = worksWin.GetCampVisualState();
        Assert.True(halfCamp.BannerFraction < fullCamp.BannerFraction);
        Assert.True(halfCamp.ActiveFires <= fullCamp.ActiveFires);
        Assert.True(halfCamp.DeserterCount >= fullCamp.DeserterCount);

        // Victory when EnemyResolve reaches 0 during Digging
        worksWin.AdjustEnemyResolve(-100.0);
        simWin.StepSiegeWorks(0.05);
        Assert.Equal(SiegeWorksPhase.Victory, worksWin.Phase);
        Assert.Equal(SiegePhase.Victory, simWin.Waves.Phase);

        // Low morale slows archers; zero morale triggers Defeat during Assault
        var simMor = new SiegeSimulation(104, SiegeMode.SiegeWorks);
        var worksMor = simMor.Works!;
        worksMor.LaunchAssaultFromTrenches(simMor, new SiegeStepEvents());
        worksMor.ApplyPassiveModifiers(simMor);
        double normalArchCd = simMor.Waves.ArcherCooldownScale;
        worksMor.AdjustGarrisonMorale(-60.0); // 80 -> 20 (< 30)
        worksMor.ApplyPassiveModifiers(simMor);
        Assert.True(simMor.Waves.ArcherCooldownScale > normalArchCd * 1.25, "Low morale must slow archer reload");

        worksMor.AdjustGarrisonMorale(-100.0);
        worksMor.PostBattleStep(simMor, new SiegeStepEvents());
        Assert.Equal(SiegeWorksPhase.Defeat, worksMor.Phase);
        Assert.Equal(SiegePhase.Defeat, simMor.Waves.Phase);

        // Zero Keep HP triggers Defeat
        var simKeep = new SiegeSimulation(105, SiegeMode.SiegeWorks);
        var worksKeep = simKeep.Works!;
        worksKeep.LaunchAssaultFromTrenches(simKeep, new SiegeStepEvents());
        simKeep.Waves.KeepHp = 0.0;
        worksKeep.PostBattleStep(simKeep, new SiegeStepEvents());
        Assert.Equal(SiegeWorksPhase.Defeat, worksKeep.Phase);
    }

    [Fact]
    public void SiegeWorks_player_wall_impacts_do_not_penalize_morale_or_raise_resolve()
    {
        var sim = new SiegeSimulation(106, SiegeMode.SiegeWorks);
        var works = sim.Works!;
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());

        double resolveStart = works.EnemyResolve;
        double moraleStart = works.GarrisonMorale;

        var playerHit = new WallImpactResult(
            new Vector3d(0, 156, 7),
            new List<int>(),
            new List<WallBlock>(),
            new List<RubblePiece>(),
            BreachedVolume: 450.0,
            CollapsedCount: 2,
            ElapsedMs: 1.0,
            BaseVersion: 0,
            IsPlayerTriggered: true);
        works.ObserveWallImpact(playerHit);

        Assert.Equal(resolveStart, works.EnemyResolve, 6);
        Assert.Equal(moraleStart, works.GarrisonMorale, 6);

        var enemyHit = playerHit with { IsPlayerTriggered = false };
        works.ObserveWallImpact(enemyHit);
        Assert.True(works.EnemyResolve >= resolveStart);
        Assert.True(works.GarrisonMorale < moraleStart, "Enemy-caused wall breach/collapse must reduce garrison morale");
    }

    [Fact]
    public void SiegeWorks_parley_enforces_three_step_order_lock_reroll_and_permanent_build_spots()
    {
        var sim = new SiegeSimulation(107, SiegeMode.SiegeWorks);
        var works = sim.Works!;

        // Trigger a real assault and wipe enemies so Parley opens naturally.
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        foreach (var e in sim.Waves.Enemies)
            e.Alive = false;
        sim.Waves.ForcePhase(SiegePhase.Build);
        works.PostBattleStep(sim, new SiegeStepEvents());

        Assert.Equal(SiegeWorksPhase.Parley, works.Phase);
        Assert.Equal(SiegeWorksParleyStep.Herald, works.Parley.Step);

        // Cannot skip ahead to Draft/Build out of order.
        Assert.False(works.ApplyDraftSkip());
        Assert.False(works.FinishParley(sim));
        Assert.False(works.TryUpgradeBuildSpot(0, BuildSpotPath.PathA, sim));

        // Step 1: Herald -> Draft
        Assert.True(works.ApplyHeraldChoice(HeraldChoice.Refuse, sim));
        Assert.Equal(SiegeWorksParleyStep.Draft, works.Parley.Step);
        Assert.Equal(3, works.Parley.Offers.Count);

        // Lock first offer, reroll with escalating cost, confirm locked card persists.
        string lockedId = works.Parley.Offers[0].Card.Id;
        Assert.True(works.ToggleLockOffer(0));
        int goldBefore = works.Gold;
        int rerollCost = works.Parley.NextRerollCost;
        Assert.True(works.TryRerollDraft());
        Assert.Equal(goldBefore - rerollCost, works.Gold);
        Assert.True(works.Parley.NextRerollCost > rerollCost);
        Assert.Contains(works.Parley.Offers, o => o.Card.Id == lockedId && o.Locked);

        // Step 2: Skip draft grants gold -> Build
        goldBefore = works.Gold;
        Assert.True(works.ApplyDraftSkip());
        Assert.Equal(goldBefore + works.Parley.SkipGoldReward, works.Gold);
        Assert.Equal(SiegeWorksParleyStep.Build, works.Parley.Step);

        // Step 3: Upgrade spot permanently and increment tag count
        var spot = works.BuildSpots[0];
        var tag = spot.TagsA[0];
        int tagsBefore = works.GetTagCount(tag);
        Assert.True(works.TryUpgradeBuildSpot(0, BuildSpotPath.PathA, sim));
        Assert.Equal(BuildSpotPath.PathA, spot.ChosenPath);
        Assert.False(works.TryUpgradeBuildSpot(0, BuildSpotPath.PathB, sim), "BuildSpot path must be permanent");
        Assert.Equal(tagsBefore + 1, works.GetTagCount(tag));

        // Finish Parley -> new Digging cycle
        Assert.True(works.FinishParley(sim));
        Assert.Equal(SiegeWorksPhase.Digging, works.Phase);
        Assert.Equal(1, works.ParleyCount);
    }

    [Fact]
    public void SiegeWorks_auto_decide_runs_end_to_end_deterministically()
    {
        static (SiegeWorksPhase Phase, int Parleys, int Segments, double Resolve, double Morale, double KeepHp, ulong Hash) RunShort(uint seed, ISiegeWorksPolicy policy)
        {
            var sim = new SiegeSimulation(seed, SiegeMode.SiegeWorks)
            {
                AutoDecideAll = true,
                WorksPolicy = policy
            };
            sim.Wall.FractureVisualRubble = false;
            sim.Wall.ComputeDetailedStructuralMetrics = false;
            var works = sim.Works!;

            ulong hash = 14695981039346656037UL;
            void Mix(double v) => hash = (hash ^ (ulong)BitConverter.DoubleToInt64Bits(v)) * 1099511628211UL;

            for (int step = 0; step < 3000; step++)
            {
                double dt = works.Phase == SiegeWorksPhase.Digging ? 0.05 : 1.0 / 30.0;
                sim.StepSiegeWorks(dt);
                if (step % 25 == 0)
                {
                    Mix(works.EnemyResolve);
                    Mix(works.GarrisonMorale);
                    Mix(sim.Waves.KeepHp);
                    Mix(works.TrenchSegmentsCarved);
                    Mix(sim.Waves.AliveEnemyCount);
                }
                Assert.True(double.IsFinite(works.EnemyResolve));
                Assert.True(double.IsFinite(works.GarrisonMorale));
                Assert.True(double.IsFinite(sim.Waves.KeepHp));
                if (works.Phase is SiegeWorksPhase.Victory or SiegeWorksPhase.Defeat)
                    break;
            }
            return (works.Phase, works.ParleyCount, works.TrenchSegmentsCarved, works.EnemyResolve, works.GarrisonMorale, sim.Waves.KeepHp, hash);
        }

        var runA = RunShort(111, FocusedSiegeWorksPolicy.CreateBalanced());
        var runB = RunShort(111, FocusedSiegeWorksPolicy.CreateBalanced());
        Assert.Equal(runA, runB);
        Assert.True(runA.Segments > 0);

        // Idle policy must never win.
        var idleRun = RunShort(111, new IdleSiegeWorksPolicy());
        Assert.NotEqual(SiegeWorksPhase.Victory, idleRun.Phase);
    }

    [Fact]
    public void SiegeWorks_stopped_trenches_do_not_duplicate_heavy_siege_units_on_replacement()
    {
        var sim = new SiegeSimulation(109, SiegeMode.SiegeWorks)
        {
            AutoDecideAll = false,
            WorksPolicy = new IdleSiegeWorksPolicy()
        };
        var works = sim.Works!;

        // Breach dam and flood the initial trench(es) so StepDigging opens a replacement sap.
        sim.BreachDam();
        foreach (var tr in works.Trenches.ToList())
            sim.Water.AddDepthInRadius(tr.HeadXY, 24.0, 1.5);
        sim.StepSiegeWorks(0.05);

        Assert.Contains(works.Trenches, t => t.StoppedByCounterWork);
        Assert.Contains(works.Trenches, t => t.Active);

        // Put heavy units (ram + boss) onto the stopped trench's planned roster, then advance replacement sap to Assault.
        var stopped = works.Trenches.First(t => t.StoppedByCounterWork);
        stopped.PlannedUnits = new[] { EnemyKind.BatteringRam, EnemyKind.BossTitan, EnemyKind.Raider, EnemyKind.Raider };
        var replacement = works.Trenches.First(t => t.Active);
        int expectedUnits = replacement.PlannedUnits.Length;
        int expectedBosses = replacement.PlannedUnits.Count(SiegeWaveDirector.IsBoss);
        int expectedRams = replacement.PlannedUnits.Count(k => k == EnemyKind.BatteringRam);

        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());

        Assert.Equal(expectedUnits, sim.Waves.Enemies.Count);
        Assert.Equal(expectedBosses, sim.Waves.Enemies.Count(e => e.IsBoss));
        Assert.Equal(expectedRams, sim.Waves.Enemies.Count(e => e.Kind == EnemyKind.BatteringRam));
    }

    [Fact]
    public void Fast_balance_approximate_wall_impacts_preserve_breach_topple_and_collapse_semantics()
    {
        var terrain = new SiegeTerrain(121, SiegeMode.Toybox);
        var wall = new SiegeWall(SiegeTerrain.Tier1Z, SiegeMode.Toybox);
        Assert.False(wall.ApproximateWallImpacts);

        // Snapshot mesh vertex/triangle counts so we can verify meshes are never mutated.
        var meshCounts = wall.Blocks.ToDictionary(b => b.Id, b => (Mesh: b.Mesh, Verts: b.Mesh.VertexCount, Tris: b.Mesh.TriangleCount));

        wall.ApproximateWallImpacts = true;

        // 1. Repeated hits breach a Course 0 wall block and collapse the unsupported Course 2 block above it.
        var lower = wall.Blocks.First(b => !b.IsTower && b.Course == 0);
        var upper = wall.Blocks.First(b => !b.IsTower && b.Course > 0 && b.Bounds.Center.xy.Distance(lower.Bounds.Center.xy) < 1.0);
        int lowerId = lower.Id;
        int upperId = upper.Id;
        var lowerHit = lower.Bounds.Center;

        bool breachedAndCollapsed = false;
        double breachedTotal = 0.0;
        var wallTangent = new Vector3d(-lowerHit.y, lowerHit.x, 0.0).Normalized;
        for (int i = 0; i < 8; i++)
        {
            double spread = (i - 3.5) * 2.2;
            var hitPt = lowerHit + wallTangent * spread;
            var res = wall.ApplyImpact(hitPt, radius: 5.5, seed: 10 + i, terrain, isPlayerShot: false);
            breachedTotal += res.BreachedVolume;
            if (!wall.Blocks.Any(b => b.Id == lowerId) && !wall.Blocks.Any(b => b.Id == upperId) && res.CollapsedCount >= 1)
            {
                breachedAndCollapsed = true;
                break;
            }
        }
        Assert.True(breachedAndCollapsed, "Expected Course 0 breach to collapse the unsupported upper course block above it");
        Assert.True(breachedTotal > lower.IntactVolume + upper.IntactVolume * 0.5);
        Assert.Contains(wall.BreachSites, s => s.Pos.xy.Distance(lowerHit.xy) < 12.0);

        // 2. Repeated tower hits update Stability (GetStressedTowers) then topple with IsTopple == true and IsPlayerTriggered preserved.
        var tower = wall.Blocks.First(b => b.IsTower);
        var tMin = tower.Bounds.Min;
        var tMax = tower.Bounds.Max;
        bool sawStressed = false;
        bool sawTopple = false;
        for (int i = 0; i < 12; i++)
        {
            double fx = (i % 2 == 0) ? 0.25 : 0.75;
            double fy = ((i / 2) % 2 == 0) ? 0.25 : 0.75;
            double fz = 0.20 + (i / 4) * 0.30;
            var shotPt = new Vector3d(
                tMin.x + (tMax.x - tMin.x) * fx,
                tMin.y + (tMax.y - tMin.y) * fy,
                tMin.z + (tMax.z - tMin.z) * fz);
            var res = wall.ApplyImpact(shotPt, radius: 5.0, seed: 100 + i, terrain, isPlayerShot: true);
            var topple = res.Rubble.FirstOrDefault(r => r.IsTopple);
            if (topple != null)
            {
                Assert.True(topple.IsCollapse);
                Assert.True(topple.IsPlayerTriggered);
                Assert.True(topple.TowerHeight > 10.0, $"Expected tower height along Z, got {topple.TowerHeight}");
                Assert.True(topple.ToppleDir.Length > 0.5);
                sawTopple = true;
                break;
            }
            if (wall.GetStressedTowers(minStress: 0.05).Count > 0)
                sawStressed = true;
        }
        Assert.True(sawStressed, "Expected tower stability stress to be recorded in GetStressedTowers before toppling");
        Assert.True(sawTopple, "Expected repeated hits to topple the tower");

        // 3. Original WallBlock.Mesh vertex/triangle counts remain untouched.
        foreach (var (_, entry) in meshCounts)
        {
            Assert.Equal(entry.Verts, entry.Mesh.VertexCount);
            Assert.Equal(entry.Tris, entry.Mesh.TriangleCount);
        }
    }

    [Fact]
    public void SiegeWorks_review_fixes_storm_sluice_refuse_dmg_and_null_policy_fallback()
    {
        var sim = new SiegeSimulation(112, SiegeMode.SiegeWorks)
        {
            AutoDecideAll = false,
            WorksPolicy = null
        };
        var works = sim.Works!;

        // 1. Storm Sluice Path B stops a trench inside R<=285m even with NEITHER main dam breached.
        Assert.False(sim.NwDamBreached);
        Assert.False(sim.SeDamBreached);
        var tr = works.Trenches[0];
        bool westHalf = tr.Flank is FlankDir.North or FlankDir.West;
        var sluice = works.BuildSpots.First(s =>
            s.Kind == BuildSpotKind.SluiceWorks && ((s.Flank == FlankDir.West) == westHalf));
        sluice.ChosenPath = BuildSpotPath.PathB;
        tr.HeadXY = SiegeTerrain.FlankUnit(tr.Flank) * 270.0;
        sim.StepSiegeWorks(0.05);
        Assert.True(tr.Flooded);
        Assert.True(tr.StoppedByCounterWork);
        Assert.False(tr.Active);

        // 2. Refuse Herald persists AssaultDamageMultiplier > 1.0 across simulation ticks.
        sim.Waves.ForcePhase(SiegePhase.Build);
        sim.Waves.Enemies.Clear();
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        sim.Waves.Enemies.Clear();
        sim.Waves.ForcePhase(SiegePhase.Build);
        works.PostBattleStep(sim, new SiegeStepEvents());
        Assert.Equal(SiegeWorksPhase.Parley, works.Phase);
        Assert.True(works.ApplyHeraldChoice(HeraldChoice.Refuse, sim));
        Assert.True(works.ApplyDraftSkip());
        Assert.True(works.FinishParley(sim));
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        Assert.Contains(sim.Waves.Enemies, e => e.AssaultDamageMultiplier > 1.10);
        sim.StepSiegeWorks(0.05);
        Assert.Contains(sim.Waves.Enemies, e => e.AssaultDamageMultiplier > 1.10);

        // 3. AutoDecideAll = true with null WorksPolicy never stalls in Parley.
        sim.AutoDecideAll = true;
        sim.Waves.ForcePhase(SiegePhase.Build);
        sim.Waves.Enemies.Clear();
        works.PostBattleStep(sim, new SiegeStepEvents());
        Assert.Equal(SiegeWorksPhase.Parley, works.Phase);
        sim.StepSiegeWorks(0.05);
        Assert.Equal(SiegeWorksPhase.Digging, works.Phase);
    }

    [Fact]
    public void SiegeWorks_sluice_diversion_drains_reservoir_and_policy_is_reusable()
    {
        var policy = FocusedSiegeWorksPolicy.CreateBalanced();
        for (int run = 0; run < 2; run++)
        {
            var sim = new SiegeSimulation((uint)(201 + run), SiegeMode.SiegeWorks)
            {
                AutoDecideAll = false,
                WorksPolicy = policy
            };
            var works = sim.Works!;
            // Grant Water >= 2 by upgrading SluiceWorks Path A + Draft card
            sim.Waves.ForcePhase(SiegePhase.Build);
            sim.Waves.Enemies.Clear();
            works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
            sim.Waves.Enemies.Clear();
            sim.Waves.ForcePhase(SiegePhase.Build);
            works.PostBattleStep(sim, new SiegeStepEvents());
            works.ApplyHeraldChoice(HeraldChoice.Refuse, sim);
            works.Parley.Offers.Clear();
            works.Parley.Offers.Add(new SiegeWorksOffer { Card = SiegeWorksState.Catalog.First(c => c.Id == "mountain_sluice") });
            works.AddGold(100);
            Assert.True(works.ApplyDraftPick(0));
            var nwSluice = works.BuildSpots.First(s => s.Kind == BuildSpotKind.SluiceWorks && s.Flank == FlankDir.West);
            Assert.True(works.TryUpgradeBuildSpot(nwSluice.Index, BuildSpotPath.PathA, sim));
            Assert.True(works.FinishParley(sim));
            Assert.True(works.GetTagCount(SiegeTag.Water) >= 2);

            var tr = works.Trenches[0];
            tr.BossKind = TrenchBossKind.None;
            bool nw = tr.Flank is FlankDir.North or FlankDir.West;
            double before = sim.Water.ReservoirChargeFraction(nw);
            tr.HeadXY = SiegeTerrain.FlankUnit(tr.Flank) * 260.0;
            var ev = new SiegeStepEvents();
            policy.StepDiggingActions(sim, works, new Random(1), ev);
            Assert.True(tr.DivertedThisCycle);
            Assert.True(tr.StoppedByCounterWork);
            Assert.True(ev.TerrainChanged);
            Assert.True(sim.Water.ReservoirChargeFraction(nw) < before - 0.15, "Sluice diversion must drain matching reservoir");
        }

        // ToggleNorthwestDam sets TerrainChanged on both breach and reseal
        var damSim = new SiegeSimulation(205, SiegeMode.SiegeWorks);
        var breachEv = new SiegeStepEvents();
        Assert.True(damSim.ToggleNorthwestDam(breachEv));
        Assert.True(breachEv.TerrainChanged);
        var resealEv = new SiegeStepEvents();
        Assert.True(damSim.ToggleNorthwestDam(resealEv));
        Assert.True(resealEv.TerrainChanged);
    }

    [Fact]
    public void SiegeWorks_storm_sluice_requires_reservoir_and_preserves_opposite_dam()
    {
        var sim = new SiegeSimulation(206, SiegeMode.SiegeWorks);
        var works = sim.Works!;
        var tr = works.Trenches[0];
        bool westHalf = tr.Flank is FlankDir.North or FlankDir.West;
        var sluice = works.BuildSpots.First(s =>
            s.Kind == BuildSpotKind.SluiceWorks && ((s.Flank == FlankDir.West) == westHalf));
        sluice.ChosenPath = BuildSpotPath.PathB;
        tr.HeadXY = SiegeTerrain.FlankUnit(tr.Flank) * 270.0;

        // Open opposite dam and drain matching reservoir empty: Storm Sluice must NOT fire or close opposite dam.
        if (westHalf) sim.BreachMiddleDam();
        else sim.BreachDam();
        Assert.True(sim.Water.TryDrainReservoirFraction(westHalf, 0.0, 1.0));
        sim.StepSiegeWorks(0.05);
        Assert.True(tr.Active);
        Assert.True(westHalf ? sim.SeDamBreached : sim.NwDamBreached);

        // Refill matching reservoir and verify Storm Sluice drains it and still keeps opposite dam intact.
        var resCenter = westHalf ? new Vector2d(-290.0, 280.0) : new Vector2d(290.0, -280.0);
        sim.Water.AddDepthInRadius(resCenter, 65.0, 6.0);
        Assert.True(sim.Water.ReservoirChargeFraction(westHalf) >= 0.35);
        tr.HeadXY = SiegeTerrain.FlankUnit(tr.Flank) * 270.0;
        sim.StepSiegeWorks(0.05);
        Assert.True(tr.Flooded);
        Assert.True(tr.StoppedByCounterWork);
        Assert.True(westHalf ? sim.SeDamBreached : sim.NwDamBreached);
    }

    [Fact]
    public void SiegeWorks_suppresses_legacy_progression_and_caps_exchange_prisoners()
    {
        var sim = new SiegeSimulation(207, SiegeMode.SiegeWorks);
        Assert.True(sim.Waves.Progression.SuppressDrafts);
        Assert.True(sim.Waves.Progression.SuppressXpLevelUps);
        double keepBefore = sim.Waves.KeepHp = 70.0;
        double stoneBefore = sim.Waves.StoneBudget;
        int leveled = sim.Waves.Progression.AddXp(5000, sim.Waves, new SiegeStepEvents());
        Assert.Equal(0, leveled);
        Assert.Equal(0, sim.Waves.Progression.PendingDrafts);
        Assert.Equal(keepBefore, sim.Waves.KeepHp, 6);
        Assert.Equal(stoneBefore, sim.Waves.StoneBudget, 6);

        // ExchangePrisoners respects the 20-defender cap and PayTribute works
        var works = sim.Works!;
        sim.Waves.ForcePhase(SiegePhase.Build);
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        sim.Waves.Enemies.Clear();
        sim.Waves.ForcePhase(SiegePhase.Build);
        works.PostBattleStep(sim, new SiegeStepEvents());
        while (sim.Waves.AliveDefenderCount < 20)
            sim.Waves.SpawnOrRallyDefender(new Vector3d(0, 120, sim.Terrain.SampleHeight(0, 120)), sim.Terrain);
        var exEv = new SiegeStepEvents();
        Assert.True(works.ApplyHeraldChoice(HeraldChoice.ExchangePrisoners, sim, exEv));
        Assert.Equal(20, sim.Waves.AliveDefenderCount);
        Assert.Contains(exEv.Toasts, t => t.Contains("Garnison voll"));
    }

    [Fact]
    public void ApproximateWallImpacts_attenuates_repeat_hits_and_matches_exact_ram_nav_slice()
    {
        var exactSim = new SiegeSimulation(208, SiegeMode.SiegeWorks);
        var approxSim = new SiegeSimulation(208, SiegeMode.SiegeWorks);
        approxSim.Wall.ApproximateWallImpacts = true;

        // Single ram swept hit at North outer wall center: exact and approximate nav masks must match
        double r = exactSim.Terrain.ActiveOuterRadius;
        double zMid = exactSim.Terrain.TierZ(1) + 2.9;
        var sStart = new Vector3d(0.0, r + 5.2, zMid);
        var sEnd = new Vector3d(0.0, r - 5.2, zMid);
        var exactRes = exactSim.Wall.ApplySweptImpact(sStart, sEnd, 3.1, 2.8, 1, exactSim.Terrain, isPlayerShot: false);
        var approxRes = approxSim.Wall.ApplySweptImpact(sStart, sEnd, 3.1, 2.8, 1, approxSim.Terrain, isPlayerShot: false);
        exactSim.RecordImpact(exactRes);
        approxSim.RecordImpact(approxRes);

        int exactBlocked = 0, approxBlocked = 0;
        for (int dx = -4; dx <= 4; dx++)
        {
            if (exactSim.Nav.IsBlockedAt(dx * 4.0, r)) exactBlocked++;
            if (approxSim.Nav.IsBlockedAt(dx * 4.0, r)) approxBlocked++;
        }
        Assert.Equal(exactBlocked, approxBlocked);

        // Repeat hit at the exact same spot yields zero breached volume and zero crush damage
        var enemy = approxSim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(0.0, r, zMid), FlankDir.North);
        double hpBefore = enemy.Hp;
        var repeatRes = approxSim.Wall.ApplySweptImpact(sStart, sEnd, 3.1, 2.8, 2, approxSim.Terrain, isPlayerShot: false);
        Assert.Equal(0.0, repeatRes.BreachedVolume, 6);
        approxSim.RecordImpact(repeatRes);
        Assert.Equal(hpBefore, enemy.Hp, 6);
    }

    [Fact]
    public void PureSingleTag_policy_never_buys_off_tag_cards_despite_trait_bonus()
    {
        var cases = new (FocusedSiegeWorksPolicy Policy, string OffTagCardId)[]
        {
            (FocusedSiegeWorksPolicy.CreatePureTag("sw-earthworks", SiegeDoctrine.Balanced, CastellanTrait.Engineer, SiegeTag.Earthworks), "mountain_sluice"),
            (FocusedSiegeWorksPolicy.CreatePureTag("sw-stone", SiegeDoctrine.Balanced, CastellanTrait.Cautious, SiegeTag.Stone), "yew_longbows"),
            (FocusedSiegeWorksPolicy.CreatePureTag("sw-fire", SiegeDoctrine.Balanced, CastellanTrait.Hothead, SiegeTag.Fire), "deadfall_rig")
        };

        foreach (var (policy, offTagId) in cases)
        {
            var sim = new SiegeSimulation(211, SiegeMode.SiegeWorks) { AutoDecideAll = false, WorksPolicy = policy };
            var works = sim.Works!;
            works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
            sim.Waves.Enemies.Clear();
            sim.Waves.ForcePhase(SiegePhase.Build);
            works.PostBattleStep(sim, new SiegeStepEvents());
            Assert.True(works.ApplyHeraldChoice(HeraldChoice.Refuse, sim));
            works.AddGold(200);
            works.Parley.Offers.Clear();
            works.Parley.Offers.Add(new SiegeWorksOffer { Card = SiegeWorksState.Catalog.First(c => c.Id == offTagId) });

            policy.ResolveDraft(sim, works, new Random(1));
            Assert.DoesNotContain(works.OwnedCards, c => c.Id == offTagId);
            Assert.Equal(SiegeWorksParleyStep.Build, works.Parley.Step);
        }
    }

    [Fact]
    public void SiegeWorks_card_effects_monotonic_pierce_and_desperate_trench_carving()
    {
        var sim = new SiegeSimulation(209, SiegeMode.SiegeWorks);
        var works = sim.Works!;

        // Verify monotonic ArcherShieldPierce at tier 4, flaming_arrows, counter_weight, ashlar_bonds, basalt_buttress
        sim.Waves.ForcePhase(SiegePhase.Build);
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        sim.Waves.Enemies.Clear();
        sim.Waves.ForcePhase(SiegePhase.Build);
        works.PostBattleStep(sim, new SiegeStepEvents());
        works.ApplyHeraldChoice(HeraldChoice.PayTribute, sim);
        works.AddGold(500);
        string[] cardIds = { "yew_longbows", "bodkin_tips", "flaming_arrows", "plummet_bolts", "counter_weight", "ashlar_bonds", "basalt_buttress" };
        foreach (var id in cardIds)
        {
            works.Parley.Step = SiegeWorksParleyStep.Draft;
            works.Parley.Offers.Clear();
            works.Parley.Offers.Add(new SiegeWorksOffer { Card = SiegeWorksState.Catalog.First(c => c.Id == id) });
            Assert.True(works.ApplyDraftPick(0));
        }
        works.ApplyPassiveModifiers(sim);
        Assert.True(works.GetSynergyTier(SiegeTag.Archery) >= 4);
        Assert.True(sim.Waves.ArcherShieldPierce > 0.25);
        Assert.True(sim.Waves.ArcherFlamingArrows);
        Assert.True(works.TrebuchetReloadScale() < 1.0);
        Assert.True(works.TrebuchetDamageBonus() > 1.0);
        Assert.True(works.ReservoirRefillBonus() >= 1.0);
        Assert.True(works.FinishParley(sim));

        // Verify desperate assault after 2 stopped digging cycles carves terrain segments
        for (int cycle = 0; cycle < 2; cycle++)
        {
            sim.BreachDam();
            foreach (var tr in works.Trenches.Where(t => t.Active))
                sim.Water.AddDepthInRadius(tr.HeadXY, 24.0, 1.8);
            sim.StepSiegeWorks(0.05);
        }
        Assert.Equal(SiegeWorksPhase.Assault, works.Phase);
        Assert.True(works.TrenchSegmentsCarved > 0);
        Assert.True(works.TrenchVolumeCarved > 0.0);
    }
}
