using System.Diagnostics;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VillaTests
{
    private readonly ITestOutputHelper output;

    public VillaTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void FloorPlan_EveryCombatRoomHasAtLeastNineByNineClearArena()
    {
        var layout = VillaLayout.CreateDefault();
        Assert.Equal(60.0, layout.OuterBoundary.Bounds.Width, 3);
        Assert.Equal(40.0, layout.OuterBoundary.Bounds.Height, 3);
        Assert.Equal(6, layout.Rooms.Count);

        foreach (var room in layout.Rooms.Where(r => r.HasCombat))
        {
            var clear = room.FightClearing;
            Assert.True(clear.Width >= 9.0, $"{room.DisplayName} clear width {clear.Width:0.00} < 9 m");
            Assert.True(clear.Height >= 9.0, $"{room.DisplayName} clear height {clear.Height:0.00} < 9 m");
            Assert.True(room.Bounds.Contains(clear.Min) && room.Bounds.Contains(clear.Max),
                $"{room.DisplayName} clear box lies outside room bounds");

            // No active obstacle may intersect any combat room's reserved 9x9+ fighting space
            foreach (var obs in layout.Obstacles)
            {
                var poly = new Polygon2d(obs.Ring);
                Assert.False(poly.Bounds.Intersects(clear),
                    $"Obstacle {obs.Name} overlaps {room.DisplayName}'s clear fighting arena {clear}");
            }
        }
    }

    [Fact]
    public void FloorPlan_BothRoutesReachChapelAndShortcutOpensOnlyFromBehind()
    {
        var sim = new VillaSimulation();
        var chapelTarget = sim.Layout.ShortcutLatchPos;

        // Before unlatching, shortcut gate is solid and cannot be crossed directly from Entrance Hall
        Assert.False(sim.ShortcutOpen);
        var direct = sim.Geometry.MovementLevel.FindNavPath(new Vector2d(30.0, 24.5), chapelTarget);
        Assert.True(direct.Ok);
        // Must detour around either West or East wing (> 25 m instead of 4.5 m direct)
        double detourLen = PathLength(direct.Path);
        Assert.True(detourLen > 24.0, $"Expected shortcut gate to force wing detour, got {detourLen:0.0} m");

        // Trying to open from south side (Entrance Hall) fails
        sim.Hunter = new Vector2d(30.0, 25.8);
        for (int i = 0; i < 10; i++) sim.Step(new DuelInput(Vector2d.Zero, chapelTarget));
        Assert.False(sim.ShortcutOpen);

        // Reaching north (House Chapel) latch side opens the shortcut permanently
        sim.Hunter = sim.Layout.ShortcutLatchPos;
        sim.Step(new DuelInput(Vector2d.Zero, new Vector2d(30.0, 26.0)));
        Assert.True(sim.ShortcutOpen);

        var directAfter = sim.Geometry.MovementLevel.FindNavPath(new Vector2d(30.0, 24.5), chapelTarget);
        Assert.True(directAfter.Ok);
        double shortLen = PathLength(directAfter.Path);
        Assert.True(shortLen < 6.5, $"Opened shortcut should allow direct path (~4.5 m), got {shortLen:0.0} m");
    }

    [Fact]
    public void EntranceHall_CuttingChandelierExtinguishesRoomLight()
    {
        var sim = new VillaSimulation(lightMode: VillaLightMode.TwoLights);
        // Move hunter away from chandelier and close lantern shutter so only chandelier lights center
        sim.Hunter = new Vector2d(26.0, 14.5);
        sim.Step(new DuelInput(Vector2d.Zero, sim.Layout.ChandelierPos, ShutterHeld: true));
        Assert.True(sim.ChandelierIntact);
        Assert.True(sim.Light.IsLitBySecondary(sim.Layout.ChandelierPos, VillaLightKind.Chandelier));

        // Stand beside chandelier anchor and draw a cut across it
        var anchor = sim.Geometry.FindObstacle(sim.Layout.ChandelierAnchorId)!;
        sim.Hunter = anchor.Geometry.Center + new Vector2d(1.1, -0.4);
        var a = anchor.Geometry.Center + new Vector2d(-0.7, -0.7);
        var b = anchor.Geometry.Center + new Vector2d(0.7, 0.7);
        sim.Step(new DuelInput(Vector2d.Zero, a, CutHeld: true));
        for (int i = 0; i < 5; i++) sim.Step(new DuelInput(Vector2d.Zero, b, CutHeld: true));
        for (int i = 0; i < 30; i++) sim.Step(new DuelInput(Vector2d.Zero, b, ShutterHeld: true));

        Assert.False(sim.ChandelierIntact);
        Assert.False(sim.Light.IsLit(sim.Layout.ChandelierPos));
    }

    [Fact]
    public void Conservatory_GlassBlocksMovementButTransmitsLightAndLightningRevealsDark()
    {
        var sim = new VillaSimulation(lightMode: VillaLightMode.TwoLights);
        // GlassScreenEast stands at X 16.0..16.4, Y 3.4..11.4
        var westOfGlass = new Vector2d(14.5, 7.5);
        var eastOfGlass = new Vector2d(17.8, 7.5);

        // Movement collision cannot pass directly through glass
        Assert.False(sim.Geometry.MovementLevel.HasLineOfSight(westOfGlass, eastOfGlass));
        var pushed = sim.Geometry.MovementLevel.ResolveCircleCollision(new Vector2d(16.2, 7.5), VillaSimulation.HunterRadius);
        Assert.True(pushed.x < 15.9 || pushed.x > 16.5, $"Hunter was not pushed out of glass wall: {pushed}");

        // Light passes straight through glass!
        sim.Hunter = eastOfGlass;
        sim.Step(new DuelInput(Vector2d.Zero, westOfGlass));
        Assert.True(sim.Light.IsLitByLantern(westOfGlass), "Lantern light must pass through Conservatory glass wall");

        // Storm lightning illuminates dark corners of the Conservatory when shutter is closed
        sim.Hunter = new Vector2d(10.0, 9.6);
        bool sawDark = false;
        bool sawLightningLit = false;
        var darkCorner = new Vector2d(4.0, 17.5);
        for (int i = 0; i < 60 * 9; i++)
        {
            sim.Step(new DuelInput(Vector2d.Zero, darkCorner, ShutterHeld: true));
            if (sim.LightningActive && sim.Light.IsLit(darkCorner)) sawLightningLit = true;
            if (!sim.LightningActive && !sim.Light.IsLit(darkCorner)) sawDark = true;
        }
        Assert.True(sawDark, "Conservatory corner should be dark between lightning flashes with shutter closed");
        Assert.True(sawLightningLit, "Lightning flash should illuminate Conservatory dark corners");
    }

    [Fact]
    public void Kitchen_TwoLightsCastShadowsInTwoDirections()
    {
        var sim = new VillaSimulation(lightMode: VillaLightMode.TwoLights, hearthAffectsRules: true);
        // Place hunter west of KitchenPillarSW (43.8, 5.2), hearth is east at (56.8, 10.0)
        // A point immediately east of pillar (45.2, 5.2) is in the lantern's shadow, yet lit by the Hearth!
        sim.Hunter = new Vector2d(41.6, 5.2);
        sim.Step(new DuelInput(Vector2d.Zero, new Vector2d(50.0, 5.2)));

        var lanternShadowSpot = new Vector2d(45.6, 5.2);
        Assert.False(sim.Light.IsLitByLantern(lanternShadowSpot), "Pillar should block the hunter's lantern from the west");
        Assert.True(sim.Light.IsLitBySecondary(lanternShadowSpot, VillaLightKind.Hearth), "Kitchen hearth should illuminate the opposite side from the east");
        Assert.True(sim.Light.IsLit(lanternShadowSpot), "Point lit by hearth remains illuminated under 2-light rules");

        // Conversely, a point immediately west of KitchenPillarSW (42.5, 4.4) is in hearth shadow, yet lit by hunter's lantern
        var hearthShadowSpot = new Vector2d(42.5, 4.4);
        Assert.True(sim.Light.IsLitByLantern(hearthShadowSpot), "Lantern should light the west side of the pillar");
        Assert.False(sim.Light.IsLitBySecondary(hearthShadowSpot, VillaLightKind.Hearth), "Pillar should cast a second shadow away from the hearth");
    }

    [Fact]
    public void Gallery_GustsBlowCandlesOutOneAfterAnother()
    {
        var sim = new VillaSimulation(lightMode: VillaLightMode.TwoLights);
        sim.Hunter = new Vector2d(50.0, 26.0);
        // Disable ghosts so we isolate the gallery wind gusts
        foreach (var g in sim.Ghosts) g.Ghost.Mood = GhostMood.Gone;

        Assert.Equal(5, sim.GalleryCandlesRemaining);
        var snuffedOrder = new List<string>();
        for (int i = 0; i < 60 * 24; i++)
        {
            sim.Step(new DuelInput(Vector2d.Zero, new Vector2d(50.0, 32.0)));
            foreach (var ev in sim.Events)
                if (ev.Kind == VillaEventKind.CandleSnuffed)
                    snuffedOrder.Add(ev.Detail);
        }

        Assert.Equal(0, sim.GalleryCandlesRemaining);
        Assert.Equal(new[] { "Candle 1", "Candle 2", "Candle 3", "Candle 4", "Candle 5" }, snuffedOrder);
    }

    [Fact]
    public void IdlePlayer_NeverWins()
    {
        for (uint seed = 1; seed <= 3; seed++)
        {
            var res = VillaBots.RunIdle(seed, maxSeconds: 45.0);
            Assert.False(res.Won, $"Seed {seed}: standing still must never win");
            Assert.True(res.Lost, $"Seed {seed}: standing still should be defeated by Entrance Hall ghosts (hp={res.HunterHp:0})");
        }
    }

    [Theory]
    [InlineData(VillaRoute.WestRouteA)]
    [InlineData(VillaRoute.EastRouteB)]
    public void PracticePlayer_CompletesBothRoutesWithoutGettingStuck(VillaRoute route)
    {
        var res = VillaBots.RunRoute(route, seed: 1, maxSeconds: 260.0);
        output.WriteLine($"{route}: won={res.Won} lost={res.Lost} stuck={res.Stuck} time={res.ElapsedSeconds:F1}s hp={res.HunterHp:0} shortcut={res.ShortcutOpened} chandelierCut={res.ChandelierCut} rooms={string.Join(",", res.VisitedRooms)}");
        Assert.False(res.Stuck, $"{route}: practice player got stuck");
        Assert.True(res.Won, $"{route}: practice player failed to finish (lost={res.Lost}, hp={res.HunterHp:0}, t={res.ElapsedSeconds:F1}s)");
        Assert.True(res.ShortcutOpened, $"{route}: shortcut should be unlatched from House Chapel side");
        Assert.True(res.ChandelierCut, $"{route}: chandelier should be cuttable");
    }

    [Fact]
    public void Benchmark_RuleStepTime_OneLightVsTwoLights_UnderHalfMillisecond()
    {
        // Warm up JIT & geometry solvers
        MeasureSteps(VillaLightMode.OneLight, computeDarkPolygons: false, forceUncachedSecondary: false, ticks: 120);
        MeasureSteps(VillaLightMode.TwoLights, computeDarkPolygons: false, forceUncachedSecondary: false, ticks: 120);

        var oneRule = MeasureSteps(VillaLightMode.OneLight, computeDarkPolygons: false, forceUncachedSecondary: false, ticks: 2400);
        var twoRule = MeasureSteps(VillaLightMode.TwoLights, computeDarkPolygons: false, forceUncachedSecondary: false, ticks: 2400);
        var twoRuleUncached = MeasureSteps(VillaLightMode.TwoLights, computeDarkPolygons: false, forceUncachedSecondary: true, ticks: 1200);
        var oneWithDark = MeasureSteps(VillaLightMode.OneLight, computeDarkPolygons: true, forceUncachedSecondary: false, ticks: 600);
        var twoWithDark = MeasureSteps(VillaLightMode.TwoLights, computeDarkPolygons: true, forceUncachedSecondary: false, ticks: 600);

        output.WriteLine($"[Villa Benchmark 60x40m] 1-light rule step:           mean={oneRule.MeanMs:0.000} ms  p95={oneRule.P95Ms:0.000} ms  max={oneRule.MaxMs:0.000} ms");
        output.WriteLine($"[Villa Benchmark 60x40m] 2-light rule step (cached):  mean={twoRule.MeanMs:0.000} ms  p95={twoRule.P95Ms:0.000} ms  max={twoRule.MaxMs:0.000} ms");
        output.WriteLine($"[Villa Benchmark 60x40m] 2-light rule step (uncached):mean={twoRuleUncached.MeanMs:0.000} ms  p95={twoRuleUncached.P95Ms:0.000} ms  max={twoRuleUncached.MaxMs:0.000} ms");
        output.WriteLine($"[Villa Benchmark 60x40m] 1-light + local dark veil:   mean={oneWithDark.MeanMs:0.000} ms  p95={oneWithDark.P95Ms:0.000} ms  max={oneWithDark.MaxMs:0.000} ms");
        output.WriteLine($"[Villa Benchmark 60x40m] 2-light + local dark veil:   mean={twoWithDark.MeanMs:0.000} ms  p95={twoWithDark.P95Ms:0.000} ms  max={twoWithDark.MaxMs:0.000} ms");

        Assert.True(oneRule.MeanMs < 0.5, $"1-light rule step exceeded 0.5 ms limit: {oneRule.MeanMs:0.000} ms");
        Assert.True(twoRule.MeanMs < 0.5, $"2-light cached rule step exceeded 0.5 ms limit: {twoRule.MeanMs:0.000} ms");
    }

    private static (double MeanMs, double P95Ms, double MaxMs) MeasureSteps(
        VillaLightMode mode,
        bool computeDarkPolygons,
        bool forceUncachedSecondary,
        int ticks)
    {
        var sim = new VillaSimulation(seed: 7, lightMode: mode, hearthAffectsRules: mode == VillaLightMode.TwoLights);
        // Move through Kitchen and Entrance Hall continuously so every tick exercises movement + visibility + combat
        var waypoints = VillaBots.BuildWaypoints(VillaRoute.EastRouteB, sim.Layout);
        int wp = 0, cutPhase = 0;
        Vector2d cs = default, ce = default;

        var samples = new double[ticks];
        var sw = new Stopwatch();
        for (int i = 0; i < ticks; i++)
        {
            if (sim.Won || sim.Lost)
            {
                sim = new VillaSimulation(seed: (uint)(7 + i), lightMode: mode, hearthAffectsRules: mode == VillaLightMode.TwoLights);
                wp = 0;
                cutPhase = 0;
            }
            var inp = VillaBots.StepRouteAgent(sim, waypoints, ref wp, cutChandelier: false, ref cutPhase, ref cs, ref ce);
            sw.Restart();
            sim.Step(inp, computeDarkPolygons: computeDarkPolygons, forceUncachedSecondary: forceUncachedSecondary);
            sw.Stop();
            samples[i] = sw.Elapsed.TotalMilliseconds;
        }

        Array.Sort(samples);
        double mean = samples.Average();
        double p95 = samples[(int)(ticks * 0.95)];
        double max = samples[^1];
        return (mean, p95, max);
    }

    private static double PathLength(IReadOnlyList<Vector2d> pts)
    {
        double len = 0;
        for (int i = 1; i < pts.Count; i++)
            len += (pts[i] - pts[i - 1]).Length;
        return len;
    }
}
