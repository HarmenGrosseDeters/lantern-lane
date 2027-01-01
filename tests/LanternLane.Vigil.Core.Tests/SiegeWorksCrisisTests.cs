using g3;
using LanternLane.Vigil.Core.Siege;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class SiegeWorksCrisisTests
{
    private static void GrantCardTags(SiegeWorksState works, SiegeSimulation sim, params SiegeTag[] tags)
    {
        // Reach Parley Build step via real assault defeat or direct card picking helper
        // Use a deterministic test harness that grants cards through public Parley draft flow.
        var byTag = new Dictionary<SiegeTag, string[]>
        {
            [SiegeTag.Fire] = new[] { "pitch_cauldrons", "greek_oil", "sally_torches" },
            [SiegeTag.Water] = new[] { "mountain_sluice", "deep_ditch", "torrent_gate" },
            [SiegeTag.Stone] = new[] { "ashlar_bonds", "basalt_buttress", "heavy_trebuchet" },
            [SiegeTag.Gravity] = new[] { "deadfall_rig", "counter_weight", "plummet_bolts" },
            [SiegeTag.Archery] = new[] { "yew_longbows", "bodkin_tips", "flaming_arrows" },
            [SiegeTag.Earthworks] = new[] { "sapper_mines", "mud_works", "palisade_berm" }
        };

        var usedPerTag = new Dictionary<SiegeTag, int>();
        foreach (var tag in tags)
        {
            usedPerTag.TryGetValue(tag, out int idx);
            usedPerTag[tag] = idx + 1;
            string cardId = byTag[tag][idx % byTag[tag].Length];
            var card = SiegeWorksState.Catalog.First(c => c.Id == cardId);
            works.AddGold(card.Cost + 100);
            works.AdjustEnemyResolve(100.0);
            OpenParley(works, sim);
            Assert.True(works.ApplyHeraldChoice(HeraldChoice.Refuse, sim));
            works.Parley.Offers[0] = new SiegeWorksOffer { Card = card };
            Assert.True(works.ApplyDraftPick(0));
            Assert.True(works.FinishParley(sim));
        }
    }

    private static void OpenParley(SiegeWorksState works, SiegeSimulation sim)
    {
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        foreach (var e in sim.Waves.Enemies)
            e.Alive = false;
        sim.Waves.ForcePhase(SiegePhase.Build);
        works.PostBattleStep(sim, new SiegeStepEvents());
    }

    private static WallImpactResult MakeWallHit(double breachedVol, int collapsed, bool isPlayer) => new(
        new Vector3d(0, SiegeTerrain.CommanderOuterRadius, 7),
        new List<int>(),
        new List<WallBlock>(),
        new List<RubblePiece>(),
        BreachedVolume: breachedVol,
        CollapsedCount: collapsed,
        ElapsedMs: 1.0,
        BaseVersion: 0,
        IsPlayerTriggered: isPlayer);

    [Fact]
    public void Crisis_pauses_without_timer_fires_once_per_assault_and_applies_orders()
    {
        var sim = new SiegeSimulation(201, SiegeMode.SiegeWorks) { AutoDecideAll = false };
        var works = sim.Works!;
        works.CrisisAutoResolve = false;
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());

        // Player-triggered hit never starts a crisis
        works.ObserveWallImpact(MakeWallHit(200.0, 2, isPlayer: true), sim);
        Assert.Equal(SiegeWorksPhase.Assault, works.Phase);
        Assert.Null(works.ActiveCrisis);

        // First enemy wall breach starts WallBreach crisis and pauses simulation completely
        works.ObserveWallImpact(MakeWallHit(60.0, 0, isPlayer: false), sim);
        Assert.Equal(SiegeWorksPhase.Crisis, works.Phase);
        Assert.True(works.CrisisTriggeredThisAssault);
        Assert.NotNull(works.ActiveCrisis);
        Assert.Equal(SiegeCrisisKind.WallBreach, works.ActiveCrisis!.Kind);

        double keepBefore = sim.Waves.KeepHp;
        double moraleBefore = works.GarrisonMorale;
        double waterBefore = sim.Water.TotalVolume();

        // Stepping repeatedly MUST keep simulation paused with zero timer expiration
        for (int i = 0; i < 100; i++)
        {
            var ev = sim.StepSiegeWorks(0.1);
            Assert.Empty(ev.Toasts);
            Assert.Equal(SiegeWorksPhase.Crisis, works.Phase);
        }
        Assert.Equal(waterBefore, sim.Water.TotalVolume(), 6);

        // Apply Order A (Bresche stopfen): heals Keep + stone + morale +5
        sim.Waves.KeepHp = 80.0;
        double stoneBefore = sim.Waves.StoneBudget;
        Assert.True(works.ApplyCrisisOrder(chooseOrderA: true, sim));
        Assert.Equal(SiegeWorksPhase.Assault, works.Phase);
        Assert.Equal(1, works.CrisesResolvedCount);
        Assert.Equal(86.0, sim.Waves.KeepHp, 3);
        Assert.True(sim.Waves.StoneBudget > stoneBefore);
        Assert.Equal(Math.Min(100.0, moraleBefore + 5.0), works.GarrisonMorale, 3);

        // Second critical event in the SAME assault must NOT trigger a second crisis
        works.ObserveWallImpact(MakeWallHit(80.0, 2, isPlayer: false), sim);
        Assert.Equal(SiegeWorksPhase.Assault, works.Phase);
        Assert.Null(works.ActiveCrisis);

        // Verify Order B (Todeszone) on a fresh assault applies fire damage and speeds archers briefly
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        Assert.False(works.CrisisTriggeredThisAssault);
        var breachFocus = new Vector2d(0, SiegeTerrain.CommanderOuterRadius);
        var nearEnemy = sim.Waves.Enemies.First(e => e.Alive);
        nearEnemy.Pos = new Vector3d(breachFocus.x, breachFocus.y, 6.0);
        double hpBefore = nearEnemy.Hp;
        works.ObserveWallImpact(MakeWallHit(60.0, 0, isPlayer: false), sim);
        Assert.Equal(SiegeWorksPhase.Crisis, works.Phase);
        Assert.True(works.ApplyCrisisOrder(chooseOrderA: false, sim));
        Assert.True(nearEnemy.Hp < hpBefore || !nearEnemy.Alive, "Todeszone must damage enemies near the breach");
        Assert.True(sim.Waves.ArcherCooldownScale < 1.0, "Todeszone must grant brief archer focus bonus");
    }

    [Fact]
    public void Crisis_auto_resolve_respects_castellan_trait()
    {
        var cautious = FocusedSiegeWorksPolicy.CreateBalanced(); // Cautious
        var hothead = FocusedSiegeWorksPolicy.CreatePureTag("hot", SiegeDoctrine.SortieCommand, CastellanTrait.Hothead, SiegeTag.Fire);
        var engineer = FocusedSiegeWorksPolicy.CreatePureTag("eng", SiegeDoctrine.FloodAttrition, CastellanTrait.Engineer, SiegeTag.Earthworks);

        var sim = new SiegeSimulation(202, SiegeMode.SiegeWorks) { AutoDecideAll = false };
        var works = sim.Works!;
        var rng = new Random(1);

        var breach = works.CreateCrisis(SiegeCrisisKind.WallBreach, Vector2d.Zero);
        var gate = works.CreateCrisis(SiegeCrisisKind.EnemiesAtGate, Vector2d.Zero);
        var collapse = works.CreateCrisis(SiegeCrisisKind.TowerCollapse, Vector2d.Zero);

        Assert.True(cautious.ChooseCrisisOrder(sim, works, breach, rng));   // Plug breach
        Assert.False(cautious.ChooseCrisisOrder(sim, works, gate, rng));    // Lower portcullis
        Assert.False(hothead.ChooseCrisisOrder(sim, works, breach, rng));   // Kill zone
        Assert.True(hothead.ChooseCrisisOrder(sim, works, gate, rng));      // Gate sortie
        Assert.False(engineer.ChooseCrisisOrder(sim, works, collapse, rng));// Rubble trap

        // Auto-resolve executes immediately inside StepSiegeWorks / ObserveWallImpact without pausing
        works.CrisisAutoResolve = true;
        sim.WorksPolicy = cautious;
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        works.ObserveWallImpact(MakeWallHit(60.0, 0, isPlayer: false), sim);
        Assert.Equal(SiegeWorksPhase.Assault, works.Phase);
        Assert.Equal(1, works.CrisesResolvedCount);
    }

    [Fact]
    public void CounterWorks_flood_mine_discount_and_sortie_boss_destruction()
    {
        var sim = new SiegeSimulation(203, SiegeMode.SiegeWorks) { AutoDecideAll = false };
        var works = sim.Works!;
        works.AddGold(200);

        // 0. Counter-works refuse at enemy camp spawn (R > CounterWorkMaxRange) without spending Gold
        var tr1 = works.Trenches.First(t => t.Active);
        int goldAtCamp = works.Gold;
        Assert.True(tr1.HeadXY.Length > SiegeWorksState.CounterWorkMaxRange);
        Assert.False(works.TryCounterWorkFlood(tr1.Id, sim, new SiegeStepEvents()));
        Assert.False(works.TryCounterWorkMine(tr1.Id, sim, new SiegeStepEvents()));
        Assert.False(works.TryCounterWorkSortie(tr1.Id, sim, new SiegeStepEvents()));
        Assert.Equal(goldAtCamp, works.Gold);

        // 1. Flood stops trench once inside CounterWorkMaxRange and leaves dams cleanly resealed
        tr1.HeadXY = SiegeTerrain.FlankUnit(tr1.Flank) * 265.0;
        double resBeforeFlood = works.EnemyResolve;
        var floodEv = new SiegeStepEvents();
        Assert.True(works.TryCounterWorkFlood(tr1.Id, sim, floodEv));
        Assert.True(floodEv.TerrainChanged);
        Assert.False(tr1.Active);
        Assert.True(tr1.Flooded);
        Assert.True(tr1.StoppedByCounterWork);
        Assert.False(sim.NwDamBreached);
        Assert.False(sim.SeDamBreached);
        Assert.True(works.EnemyResolve < resBeforeFlood);

        // 2. Mine costs full price before Earthworks >= 2, then 50% discount after Earthworks >= 2
        Assert.Equal(SiegeWorksState.CounterWorkMineCost, works.GetCounterWorkMineCost());
        GrantCardTags(works, sim, SiegeTag.Earthworks, SiegeTag.Earthworks);
        Assert.True(works.GetSynergyTier(SiegeTag.Earthworks) >= 2);
        Assert.Equal(SiegeWorksState.CounterWorkMineCost / 2, works.GetCounterWorkMineCost());

        var tr2 = works.Trenches.First(t => t.Active);
        tr2.HeadXY = SiegeTerrain.FlankUnit(tr2.Flank) * 265.0;
        int goldBeforeMine = works.Gold;
        Assert.True(works.TryCounterWorkMine(tr2.Id, sim, new SiegeStepEvents()));
        // Discounted mine cost (14 instead of 28) plus +8 gold bounty from StopTrench
        Assert.Equal(goldBeforeMine - SiegeWorksState.CounterWorkMineCost / 2 + 8, works.Gold);
        Assert.True(tr2.Collapsed);
        Assert.True(tr2.StoppedByCounterWork);

        // 3. Sortie destroys boss siege engine early for -10 Enemy Resolve and Chronicle entry
        var tr3 = works.Trenches.First(t => t.Active);
        tr3.HeadXY = SiegeTerrain.FlankUnit(tr3.Flank) * 265.0;
        tr3.BossKind = TrenchBossKind.GiantTrebuchet;
        tr3.BossDestroyed = false;
        double resBeforeSortie = works.EnemyResolve;
        Assert.True(works.TryCounterWorkSortie(tr3.Id, sim, new SiegeStepEvents()));
        Assert.True(tr3.BossDestroyed);
        Assert.Equal(TrenchBossKind.None, tr3.BossKind);
        Assert.Equal(1, works.BossesDestroyedEarlyCount);
        Assert.Equal(resBeforeSortie - 10.0, works.EnemyResolve, 3);
        Assert.Contains(works.Chronicle.Entries, e => e.Contains("Riesen-Blide"));
    }

    [Fact]
    public void CrossSynergies_steam_avalanche_and_trench_moat_apply_mechanically()
    {
        var sim = new SiegeSimulation(204, SiegeMode.SiegeWorks) { AutoDecideAll = false };
        var works = sim.Works!;

        Assert.Empty(works.ActiveCrossSynergies);
        Assert.Equal(1.0, sim.Waves.EnemyKeepDamageMultiplier, 6);

        // Fire + Water => Dampf (reduces enemy keep damage to 0.82)
        GrantCardTags(works, sim, SiegeTag.Fire, SiegeTag.Fire, SiegeTag.Water, SiegeTag.Water);
        Assert.True(works.HasSteamSynergy);
        Assert.Equal(0.82, sim.Waves.EnemyKeepDamageMultiplier, 3);
        double keepStart = sim.Waves.KeepHp;
        sim.Waves.ApplyDirectKeepDamage(10.0);
        Assert.Equal(keepStart - 8.2, sim.Waves.KeepHp, 3);

        // Stone + Gravity => Gerölllawine (boosts crush damage & trebuchet bonus)
        double trebBefore = works.TrebuchetDamageBonus();
        GrantCardTags(works, sim, SiegeTag.Stone, SiegeTag.Stone, SiegeTag.Gravity, SiegeTag.Gravity);
        Assert.True(works.HasRubbleAvalancheSynergy);
        Assert.True(sim.Waves.CrushDamageMultiplier > 1.8);
        Assert.True(works.TrebuchetDamageBonus() > trebBefore + 0.2);

        // Earthworks + Water => Graben-Burggraben (persistent moat across cycles + extra resolve loss on flood)
        GrantCardTags(works, sim, SiegeTag.Earthworks, SiegeTag.Earthworks);
        Assert.True(works.HasTrenchMoatSynergy);
        Assert.Equal(3, works.ActiveCrossSynergies.Count);

        works.AddGold(100);
        var tr = works.Trenches.First(t => t.Active);
        tr.HeadXY = SiegeTerrain.FlankUnit(tr.Flank) * 265.0;
        double resBefore = works.EnemyResolve;
        Assert.True(works.TryCounterWorkFlood(tr.Id, sim, new SiegeStepEvents()));
        Assert.True(tr.PersistentMoat);
        Assert.True(works.PersistentMoatCount >= 1);
        double resDrop = resBefore - works.EnemyResolve;
        Assert.InRange(resDrop, 5.5, 7.0);

        // Persistent moat site survives OpenNewDiggingCycle
        works.OpenNewDiggingCycle(sim.Terrain, new SiegeStepEvents());
        Assert.True(works.PersistentMoatCount >= 1);

        // Empty matching reservoir must refuse TryCounterWorkFlood without charging Gold
        var emptySim = new SiegeSimulation(208, SiegeMode.SiegeWorks) { AutoDecideAll = false };
        var emptyWorks = emptySim.Works!;
        emptyWorks.AddGold(100);
        var etr = emptyWorks.Trenches[0];
        etr.HeadXY = SiegeTerrain.FlankUnit(etr.Flank) * 265.0;
        bool enw = etr.Flank is FlankDir.North or FlankDir.West;
        while (emptySim.Water.TryDrainReservoirFraction(enw, 0.01, 0.90)) { }
        int goldBefore = emptyWorks.Gold;
        Assert.False(emptyWorks.TryCounterWorkFlood(etr.Id, emptySim, new SiegeStepEvents()));
        Assert.Equal(goldBefore, emptyWorks.Gold);
    }

    [Fact]
    public void DamageBreakdown_adaptive_attacker_and_herald_intel_work_together()
    {
        var sim = new SiegeSimulation(205, SiegeMode.SiegeWorks) { AutoDecideAll = false };
        var works = sim.Works!;

        // Baseline snapshot + delta test via direct assault fire kills
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        var targets = sim.Waves.Enemies.Where(e => e.Alive).Take(5).ToList();
        foreach (var e in targets)
        {
            e.Hp = 1.0;
            sim.Waves.ApplyFireDamageInRadius(e.Pos.xy, 2.0, 20.0);
        }
        foreach (var e in sim.Waves.Enemies)
            e.Alive = false;
        sim.Waves.ForcePhase(SiegePhase.Build);
        works.PostBattleStep(sim, new SiegeStepEvents());

        Assert.Equal(SiegeWorksPhase.Parley, works.Phase);
        Assert.Equal(5, works.LastAssaultBreakdown.Fire);
        Assert.Equal("fire", works.LastAssaultBreakdown.DominantSource);
        Assert.Equal(1.0, works.LastAssaultBreakdown.DominantShare, 3);
        Assert.Equal(5, works.CumulativeBreakdown.Fire);

        // Herald Intelligence must be populated BEFORE Parley finishes and announce Adaptive Attacker
        Assert.NotEmpty(works.HeraldIntel.UpcomingFlanks);
        Assert.NotEmpty(works.HeraldIntel.PlannedUnitSummary);
        Assert.Contains("Feuer", works.HeraldIntel.AdaptiveCounterNote);
        Assert.NotEqual(TrenchBossKind.None, works.HeraldIntel.UpcomingBoss);
        Assert.NotEmpty(works.HeraldIntel.BossWarning);

        // Second assault delta resets cleanly from cumulative baseline
        Assert.True(works.ApplyHeraldChoice(HeraldChoice.Refuse, sim));
        Assert.True(works.ApplyDraftSkip());
        Assert.True(works.FinishParley(sim));
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        foreach (var e in sim.Waves.Enemies)
            e.Alive = false;
        sim.Waves.ForcePhase(SiegePhase.Build);
        works.PostBattleStep(sim, new SiegeStepEvents());

        Assert.Equal(0, works.LastAssaultBreakdown.Fire);
        Assert.Equal(5, works.CumulativeBreakdown.Fire);
    }

    [Fact]
    public void Boss_engineer_general_drains_moat_on_spawn()
    {
        var sim = new SiegeSimulation(206, SiegeMode.SiegeWorks) { AutoDecideAll = false };
        var works = sim.Works!;
        // Seed moat water so draining is measurable
        double moatR = 0.5 * (sim.Terrain.ActiveMoatInnerR + sim.Terrain.ActiveMoatOuterR);
        sim.Water.AddDepthInRadius(new Vector2d(0, moatR), 45.0, 2.0);
        double moatBefore = sim.Water.MoatVolume();
        Assert.True(moatBefore > 100.0);

        works.Trenches[0].BossKind = TrenchBossKind.EngineerGeneral;
        works.Trenches[0].BossDestroyed = false;
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());

        double moatAfter = sim.Water.MoatVolume();
        Assert.True(moatAfter < moatBefore * 0.90, $"Expected EngineerGeneral to drain moat ({moatBefore:F1} -> {moatAfter:F1})");
        Assert.Contains(sim.Waves.Enemies, e => e.Alive && e.Kind == EnemyKind.BossWarlord);
    }

    [Fact]
    public void Lieutenants_level_up_capture_and_rescue_and_chronicle_produces_5_to_8_sentences()
    {
        var sim = new SiegeSimulation(207, SiegeMode.SiegeWorks) { AutoDecideAll = false };
        var works = sim.Works!;
        Assert.Equal(2, works.Lieutenants.Count);
        Assert.Equal("Hauptmann Albrecht", works.Lieutenants[0].Name);
        Assert.Equal("Wehrbaumeisterin Hedwig", works.Lieutenants[1].Name);

        // Two repelled assaults grant 2 * 50 = 100 XP -> Level 2
        OpenParley(works, sim);
        Assert.True(works.ApplyHeraldChoice(HeraldChoice.Refuse, sim));
        Assert.True(works.ApplyDraftSkip());
        Assert.True(works.FinishParley(sim));
        OpenParley(works, sim);
        Assert.Equal(2, works.Lieutenants[0].Level);

        // Capture a lieutenant and rescue via HeraldChoice.ExchangePrisoners
        works.Lieutenants[0].Captured = true;
        Assert.True(works.ApplyHeraldChoice(HeraldChoice.ExchangePrisoners, sim));
        Assert.False(works.Lieutenants[0].Captured);
        Assert.Contains(works.Chronicle.Entries, e => e.Contains("Hauptmann Albrecht"));

        var summary = works.Chronicle.BuildSummarySentences(works);
        Assert.InRange(summary.Count, 5, 8);
        Assert.All(summary, s => Assert.False(string.IsNullOrWhiteSpace(s)));
    }

    [Fact]
    public void SiegeWorks_crisis_and_counterworks_remain_deterministic()
    {
        static (int Crises, int CounterWorks, double Resolve, double Morale, int Parleys) Run(uint seed)
        {
            var sim = new SiegeSimulation(seed, SiegeMode.SiegeWorks)
            {
                AutoDecideAll = true,
                WorksPolicy = FocusedSiegeWorksPolicy.CreateBalanced()
            };
            sim.Wall.FractureVisualRubble = false;
            sim.Wall.ComputeDetailedStructuralMetrics = false;
            var works = sim.Works!;
            works.CrisisAutoResolve = true;
            for (int i = 0; i < 2000; i++)
            {
                sim.StepSiegeWorks(works.Phase == SiegeWorksPhase.Digging ? 0.05 : 1.0 / 30.0);
                if (works.Phase is SiegeWorksPhase.Victory or SiegeWorksPhase.Defeat) break;
            }
            return (works.CrisesResolvedCount, works.CounterWorksUsedCount, works.EnemyResolve, works.GarrisonMorale, works.ParleyCount);
        }

        Assert.Equal(Run(208), Run(208));
    }

    [Fact]
    public void Crisis_defender_cap_lieutenant_bonuses_wall_safe_pushback_and_reseal_events()
    {
        var sim = new SiegeSimulation(212, SiegeMode.SiegeWorks) { AutoDecideAll = false };
        var works = sim.Works!;
        works.CrisisAutoResolve = false;

        // 1. Lieutenant mechanical bonuses scale with Level and suspend while Captured
        double cdLvl1 = sim.Waves.ArcherCooldownScale;
        double trebLvl1 = works.TrebuchetDamageBonus();
        works.Lieutenants[0].AddXp(400); // Archery lieutenant levels up
        works.Lieutenants[1].AddXp(400); // Stone lieutenant levels up
        works.ApplyPassiveModifiers(sim);
        Assert.True(sim.Waves.ArcherCooldownScale < cdLvl1, "Higher Archery lieutenant level must speed archer reload");
        Assert.True(works.TrebuchetDamageBonus() > trebLvl1, "Higher Stone lieutenant level must boost trebuchet damage");

        works.Lieutenants[0].Captured = true;
        works.Lieutenants[1].Captured = true;
        works.ApplyPassiveModifiers(sim);
        Assert.True(sim.Waves.ArcherCooldownScale > cdLvl1, "Captured Archery lieutenant must suspend bonus");
        Assert.True(works.TrebuchetDamageBonus() < trebLvl1, "Captured Stone lieutenant must suspend bonus");

        // Pure-tag policy must prioritize rescuing captured lieutenant in ChooseHerald
        var pureStone = FocusedSiegeWorksPolicy.CreatePureTag("sw-stone", SiegeDoctrine.Balanced, CastellanTrait.Cautious, SiegeTag.Stone);
        Assert.Equal(HeraldChoice.ExchangePrisoners, pureStone.ChooseHerald(sim, works, new Random(1)));
        works.Lieutenants[0].Captured = false;
        works.Lieutenants[1].Captured = false;
        works.ApplyPassiveModifiers(sim);

        // 2. Crisis defender cap: TowerCollapse Order A and LieutenantInDanger Order A respect cap 20
        while (sim.Waves.AliveDefenderCount < 20)
            sim.Waves.SpawnOrRallyDefender(new Vector3d(0.0, 22.0, sim.Terrain.SampleHeight(0.0, 22.0)), sim.Terrain);
        Assert.Equal(20, sim.Waves.AliveDefenderCount);

        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        works.ObserveWallImpact(MakeWallHit(20.0, collapsed: 1, isPlayer: false), sim);
        Assert.Equal(SiegeCrisisKind.TowerCollapse, works.ActiveCrisis!.Kind);
        var tcCrisis = works.ActiveCrisis!;
        Assert.True(works.ApplyCrisisOrder(chooseOrderA: true, sim));
        Assert.Equal(20, sim.Waves.AliveDefenderCount);
        Assert.Contains("Garnison voll", tcCrisis.OutcomeSummary);

        // 3. EnemiesAtGate Order B ray-steps pushback and never teleports enemies across intact outer wall
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        double outerR = sim.Terrain.ActiveOuterRadius;
        Assert.True(sim.Nav.IsBlockedAt(0.0, outerR), "Outer wall at (0, outerR) must start intact/blocked");
        var gateEnemy = sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(0.0, outerR - 10.0, sim.Terrain.SampleHeight(0.0, outerR - 10.0)), FlankDir.North);
        sim.Waves.Enemies.RemoveAll(e => e != gateEnemy);
        works.PostBattleStep(sim, new SiegeStepEvents());
        Assert.Equal(SiegeWorksPhase.Crisis, works.Phase);
        Assert.Equal(SiegeCrisisKind.EnemiesAtGate, works.ActiveCrisis!.Kind);
        Assert.True(works.ApplyCrisisOrder(chooseOrderA: false, sim));
        Assert.True(gateEnemy.Pos.y < outerR, $"Enemy must not teleport across intact outer wall (y={gateEnemy.Pos.y:F1}, outerR={outerR:F1})");

        // 4. LieutenantInDanger Order A respects 20-defender cap
        works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
        var innerEnemy = sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(0.0, sim.Terrain.ActiveInnerRadius, sim.Terrain.SampleHeight(0.0, sim.Terrain.ActiveInnerRadius)), FlankDir.North);
        sim.Waves.Enemies.RemoveAll(e => e != innerEnemy);
        works.PostBattleStep(sim, new SiegeStepEvents());
        Assert.Equal(SiegeWorksPhase.Crisis, works.Phase);
        Assert.Equal(SiegeCrisisKind.LieutenantInDanger, works.ActiveCrisis!.Kind);
        var ltCrisis = works.ActiveCrisis!;
        Assert.True(works.ApplyCrisisOrder(chooseOrderA: true, sim));
        Assert.Equal(20, sim.Waves.AliveDefenderCount);
        Assert.Contains("Garnison voll", ltCrisis.OutcomeSummary);

        // 5. ResealDam sets TerrainChanged on the supplied event bag
        sim.BreachDam();
        var resealEv = new SiegeStepEvents();
        Assert.True(sim.ResealDam(isNorthwest: true, resealEv));
        Assert.True(resealEv.TerrainChanged);
    }
}
