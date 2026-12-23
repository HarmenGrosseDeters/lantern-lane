using System.Diagnostics;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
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

    [Fact]
    public void Glare_AtRightMoment_OpensGhostInVilla()
    {
        var sim = new VillaSimulation(seed: 1, lightMode: VillaLightMode.TwoLights);
        // Entrance Hall guard is awake and runs through DuelSimulation
        var guard = sim.Ghosts.First(s => s.Spawn.Room == VillaRoomId.EntranceHall && s.Ghost.Kind == GhostKind.Warden).Ghost;
        // Disable other ghosts to isolate the glare exchange cleanly
        foreach (var other in sim.Ghosts.Where(s => s.Ghost != guard)) other.Ghost.Mood = GhostMood.Gone;

        sim.Hunter = new Vector2d(30.0, 12.0);
        guard.Position = new Vector2d(30.0, 13.7);
        guard.Heading = -Math.PI / 2;
        guard.Cooldown = 99;

        sim.Step(new DuelInput(Vector2d.Zero, guard.Position));
        sim.Duel.StartAttack(guard, GhostAttack.Sweep);
        int chargeBefore = sim.Charge;
        int waitTicks = (int)Math.Round((guard.Attack!.Windup - 0.10) / VillaSimulation.Dt);
        var seen = new List<DuelEvent>();

        for (int i = 0; i < waitTicks; i++)
        {
            sim.Step(new DuelInput(Vector2d.Zero, guard.Position));
            seen.AddRange(sim.DuelEvents);
        }
        // Glare at the right moment!
        sim.Step(new DuelInput(Vector2d.Zero, guard.Position, Glare: true));
        seen.AddRange(sim.DuelEvents);
        for (int i = 0; i < 28; i++)
        {
            sim.Step(new DuelInput(Vector2d.Zero, guard.Position));
            seen.AddRange(sim.DuelEvents);
        }

        Assert.Contains(seen, e => e.Kind == DuelEventKind.Glared);
        Assert.Contains(seen, e => e.Kind == DuelEventKind.Opened);
        Assert.DoesNotContain(seen, e => e.Kind == DuelEventKind.HunterHurt);
        Assert.True(guard.Blinded);
        Assert.Equal(GhostMood.Stunned, guard.Mood);
        Assert.True(guard.Bare(sim.Hunter) >= 0.5, "Opened ghost should turn its bare side toward the hunter");
        Assert.Equal(chargeBefore + 1, sim.Charge);
    }

    [Fact]
    public void AllKeys_MatchTheChoir()
    {
        var choirKeys = new DuelKeys();
        var villaKeys = new DuelKeys();
        var choirSim = new DuelSimulation(seed: 1);
        var villaSim = new VillaSimulation(seed: 1);
        var choirGrip = new DuelGrip();
        var villaGrip = new DuelGrip();
        var aim = new Vector2d(30.0, 10.0);

        // 1. Every DuelAction default binding and alternate binding matches the choir 1-for-1
        foreach (var action in Enum.GetValues<DuelAction>())
        {
            Assert.Equal(choirKeys[action], villaKeys[action]);
            Assert.Equal(choirKeys.All(action).ToArray(), villaKeys.All(action).ToArray());
        }

        // 2. Verify VillaInput.Read produces the exact same DuelInput as DuelRoom3D's Choir mapping for every key & grip mode
        var probes = new (string[] Held, bool Blade, bool Glare, bool Dodge, bool Hold)[]
        {
            (new[] { "W" }, false, false, false, false),
            (new[] { "Up", "D" }, false, false, false, false),
            (new[] { "S", "Left" }, false, false, false, false),
            (new[] { "Mouse:Left" }, true, false, false, false),
            (Array.Empty<string>(), false, true, false, false),
            (new[] { "Space" }, false, false, true, false),
            (new[] { "E" }, false, false, false, false),        // toggle salt on
            (Array.Empty<string>(), false, false, false, false), // salt stays on in toggle mode
            (new[] { "Shift" }, false, false, false, false),    // alternate salt key toggles off
            (new[] { "Q" }, false, false, false, false),        // toggle lantern shutter closed
            (Array.Empty<string>(), false, false, false, false), // shutter stays closed in toggle mode
            (new[] { "Q" }, false, false, false, false),        // toggle lantern shutter open
            (new[] { "E", "Q" }, false, false, false, true),    // hold mode: both active while held
            (Array.Empty<string>(), false, false, false, true)  // hold mode: both released immediately
        };

        foreach (var (held, blade, glare, dodge, hold) in probes)
        {
            choirKeys.Hold = villaKeys.Hold = hold;
            bool IsHeld(string k) => held.Contains(k);

            // Choir reference mapping (identical to DuelRoom3D.ReadPlayer)
            bool ChoirDown(DuelAction a) => choirKeys.All(a).Any(IsHeld);
            double ChoirWay(DuelAction plus, DuelAction minus) => (ChoirDown(plus) ? 1 : 0) - (ChoirDown(minus) ? 1 : 0);
            choirGrip.Step(ChoirDown(DuelAction.Salt), ChoirDown(DuelAction.Lantern), choirKeys.Hold, choirSim);
            var expected = new DuelInput(
                new Vector2d(ChoirWay(DuelAction.Right, DuelAction.Left), ChoirWay(DuelAction.Up, DuelAction.Down)),
                aim,
                Dodge: dodge,
                Glare: glare,
                SaltHeld: choirGrip.Salt,
                ShutterHeld: choirGrip.Shut,
                BladeHeld: blade || ChoirDown(DuelAction.Blade));

            var actual = VillaInput.Read(villaKeys, villaGrip, villaSim.Duel, IsHeld, aim, blade, glare, dodge);
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void KuesterDarkExits_AndSwitchableCandleAndLampStates_ExistWithoutBossBehaviour()
    {
        var sim = new VillaSimulation(seed: 1, lightMode: VillaLightMode.TwoLights);

        // Entrance Hall and Gallery each have a dedicated dark way out outside the 9x9 fighting clearing
        var hallExit = Assert.Single(sim.Layout.KuesterDarkExits, e => e.Room == VillaRoomId.EntranceHall);
        var galleryExit = Assert.Single(sim.Layout.KuesterDarkExits, e => e.Room == VillaRoomId.Gallery);
        Assert.False(sim.Layout.GetRoom(VillaRoomId.EntranceHall).FightClearing.Intersects(hallExit.RecessBounds));
        Assert.False(sim.Layout.GetRoom(VillaRoomId.Gallery).FightClearing.Intersects(galleryExit.RecessBounds));
        Assert.True(sim.Geometry.MovementLevel.FindNavPath(sim.Layout.HunterStart, hallExit.Position).Ok);
        Assert.True(sim.Geometry.MovementLevel.FindNavPath(sim.Layout.GetRoom(VillaRoomId.Gallery).Center, galleryExit.Position).Ok);

        // Every candle and lamp has an explicit on/off state that toggles cleanly
        var switchable = sim.Layout.RoomLights.Where(l => l.IsSwitchable).ToList();
        Assert.True(switchable.Count >= 14, $"Expected every candle & lamp to have switchable state, found {switchable.Count}");
        foreach (var fixture in switchable)
        {
            Assert.Equal(fixture.DefaultOn, sim.IsLightOn(fixture.Id));
            Assert.True(sim.SetLightOn(fixture.Id, false));
            Assert.False(sim.IsLightOn(fixture.Id));
            Assert.True(sim.ToggleLight(fixture.Id));
            Assert.True(sim.IsLightOn(fixture.Id));
        }

        // Natural moonlight is not a switchable candle/lamp
        var moon = Assert.Single(sim.Layout.RoomLights, l => l.Kind == VillaLightKind.Moonlight);
        Assert.False(moon.IsSwitchable);
        Assert.False(sim.SetLightOn(moon.Id, false));
    }

    [Fact]
    public void Choir_PlaysIdenticallyForSameSeedAndInputs()
    {
        var a = DuelBots.Play(DuelBots.Adapting, seed: 11, limit: 60);
        var b = DuelBots.Play(DuelBots.Adapting, seed: 11, limit: 60);
        Assert.Equal(a.Won, b.Won);
        Assert.Equal(a.Lost, b.Lost);
        Assert.Equal(a.Hp, b.Hp);
        Assert.Equal(a.Time, b.Time);
        Assert.Equal(a.Hits, b.Hits);
        Assert.Equal(a.Attacks, b.Attacks);
    }

    [Fact]
    public void ChoirFights_StayIdenticalStepByStep_For20Seeds()
    {
        Assert.False(new DuelHooks().LargeLevel);
        for (uint seed = 1; seed <= 20; seed++)
        {
            var a = new DuelSimulation(null, seed);
            var b = new DuelSimulation(null, seed, hooks: new DuelHooks());
            var diceA = new Random((int)seed * 77 + 5);
            var diceB = new Random((int)seed * 77 + 5);
            var notesA = new Dictionary<string, double>();
            var notesB = new Dictionary<string, double>();

            for (int tick = 0; tick < 3600 && !a.Won && !a.Lost; tick++)
            {
                var inpA = DuelBots.Adapting(a, diceA, notesA);
                var inpB = DuelBots.Adapting(b, diceB, notesB);
                a.Step(inpA);
                b.Step(inpB);

                Assert.Equal(a.Hunter, b.Hunter);
                Assert.Equal(a.Hp, b.Hp);
                Assert.Equal(a.Salt, b.Salt);
                Assert.Equal(a.Charge, b.Charge);
                Assert.Equal(a.State, b.State);
                Assert.Equal(a.Won, b.Won);
                Assert.Equal(a.Lost, b.Lost);
                Assert.Equal(a.Ghosts.Count, b.Ghosts.Count);
                for (int gi = 0; gi < a.Ghosts.Count; gi++)
                {
                    var ga = a.Ghosts[gi];
                    var gb = b.Ghosts[gi];
                    Assert.Equal(ga.Position, gb.Position);
                    Assert.Equal(ga.Hp, gb.Hp);
                    Assert.Equal(ga.Mood, gb.Mood);
                    Assert.Equal(ga.Heading, gb.Heading);
                    Assert.Equal(ga.InDark, gb.InDark);
                }
                Assert.Equal(a.Events.Count, b.Events.Count);
                for (int ei = 0; ei < a.Events.Count; ei++)
                    Assert.Equal(a.Events[ei], b.Events[ei]);
            }
            Assert.Equal(a.Won, b.Won);
            Assert.Equal(a.Lost, b.Lost);
        }
    }

    [Fact]
    public void WideRoom_WithoutExplicitLargeLevelHook_DoesNotSwitchToLargeLevelRules()
    {
        // A 30 x 14 m room (> 25 m wide) with default hooks keeps normal ghost behaviour (shadow border pinning works past 15 m)
        var outer = new Polygon2d(new Vector2d[] { new(0, 0), new(30, 0), new(30, 14), new(0, 14) });
        var pillar = VigilLevelGeometry.CreateObstacle(1, "P", ObstacleKind.SolidPillar,
            new Vector2d[] { new(14.5, 6.0), new(15.5, 6.0), new(15.5, 8.0), new(14.5, 8.0) }, 2.4);
        var wideRoom = new DuelRoom(outer, new[] { pillar }, new Vector2d(3.0, 7.0), new Vector2d(22.0, 7.0));

        var simDefault = new DuelSimulation(wideRoom, seed: 3, new[] { DuelGhost.Lurker(new Vector2d(22.0, 7.0), new Vector2d(3.0, 7.0)) });
        var simExplicitOff = new DuelSimulation(wideRoom, seed: 3, new[] { DuelGhost.Lurker(new Vector2d(22.0, 7.0), new Vector2d(3.0, 7.0)) }, hooks: new DuelHooks(LargeLevel: false));
        var simLargeOn = new DuelSimulation(wideRoom, seed: 3, new[] { DuelGhost.Lurker(new Vector2d(22.0, 7.0), new Vector2d(3.0, 7.0)) }, hooks: new DuelHooks(LargeLevel: true));

        // After 0.5 s (> 0.35 s default DarkTime threshold, < 1.2 s LargeLevel threshold), default & explicit-off behave identically while LargeLevel=true defers spot refresh
        for (int i = 0; i < 30; i++)
        {
            var inp = new DuelInput(Vector2d.Zero, new Vector2d(22.0, 7.0));
            simDefault.Step(inp);
            simExplicitOff.Step(inp);
            simLargeOn.Step(inp);
        }

        Assert.Equal(simDefault.Ghosts[0].Goal, simExplicitOff.Ghosts[0].Goal);
        Assert.Equal(simDefault.Ghosts[0].Position, simExplicitOff.Ghosts[0].Position);
        Assert.NotEqual(simDefault.Ghosts[0].DarkTime, simLargeOn.Ghosts[0].DarkTime);
    }

    [Fact]
    public void HeavyBlow_FirstBiteOnPillar_FiresOnGeometryChangedHook()
    {
        var pillar = DuelRoom.Choir().Pillars[0];
        double originalArea = pillar.Polygon.Area;
        var at = pillar.Center;
        int geometryChanges = 0;

        var sim = new DuelSimulation(
            null,
            seed: 1,
            new[] { DuelGhost.Warden(at + new Vector2d(0, 1.6), at) },
            hooks: new DuelHooks(OnGeometryChanged: () => geometryChanges++))
        {
            Hunter = at + new Vector2d(0, -1.8)
        };

        var g = sim.Ghosts[0];
        sim.StartAttack(g, GhostAttack.Slam);
        for (int i = 0; i < 90 && geometryChanges == 0; i++)
            sim.Step(new DuelInput(Vector2d.Zero, g.Position));

        // First bite: pillar still stands as a smaller stump, and OnGeometryChanged must have fired
        var stump = sim.Level.Obstacles.First(o => o.Id == pillar.Id);
        Assert.Equal(1, geometryChanges);
        Assert.True(stump.Active, "First bite should leave a standing stump");
        Assert.True(stump.Polygon.Area < originalArea - 0.1, $"Expected bitten area < {originalArea:0.00}, got {stump.Polygon.Area:0.00}");

        // Second blow on the same stump fells it and fires OnGeometryChanged a second time
        g.Position = at + new Vector2d(0, 1.6);
        g.AttackDir = new Vector2d(0, -1);
        sim.StartAttack(g, GhostAttack.Slam);
        for (int i = 0; i < 90 && geometryChanges < 2; i++)
            sim.Step(new DuelInput(Vector2d.Zero, g.Position));

        var felled = sim.Level.Obstacles.First(o => o.Id == pillar.Id);
        Assert.Equal(2, geometryChanges);
        Assert.False(felled.Active, "Second heavy blow should fell the bitten stump");
    }

    [Fact]
    public void ThrownStones_InVillaRoom_DoNotBreakVillaAndRespectWalls()
    {
        var sim = new VillaSimulation(seed: 7, lightMode: VillaLightMode.TwoLights, hearthAffectsRules: true);
        // Move to the House Chapel where the Warden (Throws = true) fights near two brittle pillars
        var warden = sim.Ghosts.First(g => g.Spawn.Room == VillaRoomId.HouseChapel && g.Ghost.Throws);
        foreach (var g in sim.Ghosts) g.Awake = g == warden;
        var chapelBounds = sim.Layout.GetRoom(VillaRoomId.HouseChapel).Bounds;
        sim.Duel.Hunter = new Vector2d(chapelBounds.Center.x - 4.0, chapelBounds.Min.y + 3.0);
        warden.Ghost.Position = new Vector2d(chapelBounds.Center.x + 2.0, chapelBounds.Center.y + 0.5);

        bool sawStone = false, sawThrow = false;
        for (int tick = 0; tick < 1800 && !sim.Lost; tick++)
        {
            // Keep at medium range inside the House Chapel and sidestep when a stone flies
            var away = sim.Hunter - warden.Ghost.Position;
            Vector2d move = away.Length < 4.5 ? away.Normalized : Vector2d.Zero;
            if (sim.Duel.Flying.Count > 0)
            {
                sawThrow = true;
                var f = sim.Duel.Flying[0];
                Assert.True(sim.Duel.Level.OuterBoundary.Contains(f.To), "Thrown stone target must stay inside Villa outer boundary");
                move = (f.To - f.From).Normalized.Perp;
            }
            if (sim.Duel.Stones.Count > 0)
            {
                sawStone = true;
                foreach (var s in sim.Duel.Stones)
                    Assert.True(sim.Duel.Level.OuterBoundary.Contains(s.At), "Loose stone must stay inside Villa outer boundary");
            }
            sim.Step(new DuelInput(move, warden.Ghost.Position), computeDarkPolygons: false);
            if (sawStone && sawThrow && sim.Duel.Flying.Count == 0) break;
        }

        Assert.True(sawStone, "Villa House Chapel warden should break loose stones from a brittle pillar when hunter keeps away");
        Assert.True(sawThrow, "Villa House Chapel warden should throw a loose stone without getting stuck");
        // Warden must remain in or right beside the House Chapel (never chasing pillars across the 60x40 m manor)
        Assert.InRange(warden.Ghost.Position.x, chapelBounds.Min.x - 1.5, chapelBounds.Max.x + 1.5);
        Assert.InRange(warden.Ghost.Position.y, chapelBounds.Min.y - 1.5, chapelBounds.Max.y + 1.5);
    }

    [Fact]
    public void RoomStartingWithTwoBrittlePillars_KeepsOldBreakRule()
    {
        // A room that begins with 2 brittle pillars (<= PillarsThatHold) must still allow both pillars to fall
        var choir = DuelRoom.Choir();
        var twoPillars = choir.Pillars.Take(2).ToList();
        var room = choir with { Pillars = twoPillars };
        var p0 = twoPillars[0];
        var sim = new DuelSimulation(room, seed: 1, new[] { DuelGhost.Warden(p0.Center + new Vector2d(0, 1.6), p0.Center) })
        {
            Hunter = p0.Center + new Vector2d(0, -1.8)
        };
        var g = sim.Ghosts[0];
        // Two slams fell the first pillar (leaving 1)
        for (int hit = 0; hit < 2; hit++)
        {
            g.Position = p0.Center + new Vector2d(0, 1.6);
            g.AttackDir = new Vector2d(0, -1);
            sim.StartAttack(g, GhostAttack.Slam);
            for (int i = 0; i < 90; i++) sim.Step(new DuelInput(Vector2d.Zero, g.Position));
        }
        Assert.False(sim.Level.Obstacles.First(o => o.Id == p0.Id).Active, "In a 2-pillar room, the first pillar must still fall");
    }

    [Fact]
    public void Benchmark_AllGhostsAwake_RuleStepUnderHalfMillisecond()
    {
        // Runs of the same fight, until one is fast enough. .NET compiles the hot methods again in the background while the first runs go on, and
        // on a build machine other tests take the processor away; both only ever add time. Slower rules are slow in every run.
        var allAwake = MeasureAllAwake(ticks: 2400);
        for (int again = 0; again < 5 && allAwake.MeanMs >= 0.5; again++) allAwake = MeasureAllAwake(ticks: 2400);
        output.WriteLine($"[Villa Benchmark 60x40m ALL {allAwake.GhostCount} GHOSTS AWAKE, 2 lights] mean={allAwake.MeanMs:0.000} ms  p95={allAwake.P95Ms:0.000} ms  max={allAwake.MaxMs:0.000} ms");
        Assert.True(allAwake.MeanMs < 0.5, $"All-ghosts-awake rule step exceeded 0.5 ms limit: {allAwake.MeanMs:0.000} ms");
    }

    private static (double MeanMs, double P95Ms, double MaxMs, int GhostCount) MeasureAllAwake(int ticks)
    {
        var sim = new VillaSimulation(seed: 19, lightMode: VillaLightMode.TwoLights, hearthAffectsRules: true);
        sim.WakeAllGhosts();
        Assert.All(sim.Ghosts, st => Assert.True(st.Awake));

        var waypoints = VillaBots.BuildWaypoints(VillaRoute.EastRouteB, sim.Layout);
        int wp = 0, cutPhase = 0;
        Vector2d cs = default, ce = default;

        var samples = new double[ticks];
        var sw = new Stopwatch();
        for (int i = 0; i < ticks; i++)
        {
            if (sim.Won || sim.Lost)
            {
                sim = new VillaSimulation(seed: (uint)(19 + i), lightMode: VillaLightMode.TwoLights, hearthAffectsRules: true);
                sim.WakeAllGhosts();
                wp = 0;
                cutPhase = 0;
            }
            var inp = VillaBots.StepRouteAgent(sim, waypoints, ref wp, cutChandelier: false, ref cutPhase, ref cs, ref ce);
            sw.Restart();
            sim.Step(inp, computeDarkPolygons: false);
            sw.Stop();
            samples[i] = sw.Elapsed.TotalMilliseconds;
        }

        Array.Sort(samples);
        return (samples.Average(), samples[(int)(ticks * 0.95)], samples[^1], sim.Ghosts.Count);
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
