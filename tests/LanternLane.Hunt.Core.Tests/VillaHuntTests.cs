using LanternLane.Hunt.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Hunt.Core.Tests;

public class VillaHuntTests
{
    private const int Rounds = 200;
    private const int MaxRoundTicks = 600 * 60; // 10 minutes max per round at 60 Hz

    private readonly ITestOutputHelper output;

    public VillaHuntTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void VillaData_LoadsThree45x14Rooms_18Spots_5Stairs_6Lamps_AndChamber()
    {
        var sim = new VillaSimulation(seed: 1);
        Assert.Equal(45.0, sim.Room.RoomWidth);
        Assert.Equal(3, sim.Room.RoomCount);
        Assert.Equal(135.0, sim.Room.TotalWidth);
        Assert.Equal(14.0, sim.Room.Height);
        Assert.Equal(18, sim.Spots.Length);
        Assert.Equal(5, sim.Room.Stairs.Length);
        Assert.Equal(1, sim.Room.Stairs.Count(s => s.Room == 0));
        Assert.Equal(2, sim.Room.Stairs.Count(s => s.Room == 1));
        Assert.Equal(2, sim.Room.Stairs.Count(s => s.Room == 2));
        Assert.Equal(6, sim.Lamps.Length);
        Assert.Equal(5, sim.FavoriteSpotIds.Length);
        Assert.Equal(5, sim.FavoriteSpotIds.Distinct().Count());
        Assert.Equal(5, sim.Flames);
        Assert.Equal(1, sim.TrapsCarried);
    }

    [Fact]
    public void Determinism_HeadlessAndRenderVisibility_ProduceIdenticalHash()
    {
        var s1 = new VillaSimulation(seed: 42);
        var s2 = new VillaSimulation(seed: 42);
        for (int t = 0; t < 300; t++)
        {
            var inp = new VillaFrameInput(
                new VillaPlayerInput(
                    MoveX: t < 180 ? 1.0 : -0.5,
                    JumpPressed: t is 30 or 120,
                    JumpHeld: t is >= 30 and <= 40,
                    AimX: s1.Player1.X + 8.0,
                    AimY: s1.Player1.Y + 1.2,
                    HasAim: true,
                    BeamHeld: t is >= 60 and <= 120,
                    InstrumentHeld: t is >= 140 and <= 220,
                    UsePressed: t == 90,
                    PartnerTogglePressed: t == 200),
                default,
                Player2Active: false);
            s1.StepFixed(inp, computeRenderVisibility: true);
            s2.StepFixed(inp, computeRenderVisibility: false);
        }
        Assert.Equal(s1.ComputeDeterminismHash(), s2.ComputeDeterminismHash());
        Assert.True(s1.CurrentVisibility.VertexCount >= 3);
    }

    [Fact]
    public void Test1_DoNothingBot_200Rounds_NeverWins()
    {
        int wins = 0;
        double worstSignGap = 0;
        for (int seed = 0; seed < Rounds; seed++)
        {
            var sim = new VillaSimulation(seed: 1000 + seed);
            for (int t = 0; t < 180 * 60 && sim.Outcome == VillaRoundOutcome.InProgress; t++)
                sim.StepFixed(default, computeRenderVisibility: false);

            if (sim.Outcome == VillaRoundOutcome.Won) wins++;
            if (sim.MaxSignGapSec > worstSignGap) worstSignGap = sim.MaxSignGapSec;
        }
        output.WriteLine($"Do-nothing bot ({Rounds} rounds): wins={wins}/{Rounds}, maxSignGap={worstSignGap:F2}s");
        Assert.Equal(0, wins);
        Assert.True(worstSignGap <= 15.0, $"Max sign gap exceeded 15 s: {worstSignGap:F2} s");
    }

    [Fact]
    public void Test2To5_FixedRandomAndInstrumentBots_200RoundsEach_SignPacingAndSpotSpread()
    {
        // 1. Trap always in the same spot (Spot 7, center of Room 1 ground), beam on everywhere.
        int fixedWins = 0;
        double worstGap = 0;
        for (int seed = 0; seed < Rounds; seed++)
        {
            var sim = new VillaSimulation(seed: 2000 + seed);
            RunBlindBeamBot(sim, fixedSpotId: 7);
            if (sim.Outcome == VillaRoundOutcome.Won) fixedWins++;
            if (sim.MaxSignGapSec > worstGap) worstGap = sim.MaxSignGapSec;
        }

        // 2. Trap in a random spot per round, beam on everywhere.
        int randomWins = 0;
        for (int seed = 0; seed < Rounds; seed++)
        {
            var sim = new VillaSimulation(seed: 3000 + seed);
            int randSpot = (seed * 7 + 3) % sim.Spots.Length;
            RunBlindBeamBot(sim, fixedSpotId: randSpot);
            if (sim.Outcome == VillaRoundOutcome.Won) randomWins++;
            if (sim.MaxSignGapSec > worstGap) worstGap = sim.MaxSignGapSec;
        }

        // 3. Smart bot using ONLY VillaSensorView (instruments, ears, lit footprints — ZERO ghost coordinates!).
        int smartWins = 0;
        double smartTimeSum = 0;
        var catchesBySpot = new int[18];
        int totalFrights = 0, totalSnaps = 0;

        for (int seed = 0; seed < Rounds; seed++)
        {
            var sim = new VillaSimulation(seed: 4000 + seed);
            RunInstrumentOnlyBot(sim);
            if (sim.Outcome == VillaRoundOutcome.Won)
            {
                smartWins++;
                smartTimeSum += sim.Time;
                if (sim.LastCatchTrapSpotId >= 0 && sim.LastCatchTrapSpotId < catchesBySpot.Length)
                    catchesBySpot[sim.LastCatchTrapSpotId]++;
            }
            totalFrights += sim.FrightCount;
            totalSnaps += sim.TrapSnapCount;
            if (sim.MaxSignGapSec > worstGap) worstGap = sim.MaxSignGapSec;
        }

        double fixedPct = 100.0 * fixedWins / Rounds;
        double randomPct = 100.0 * randomWins / Rounds;
        double smartPct = 100.0 * smartWins / Rounds;
        double avgCatchSec = smartWins > 0 ? smartTimeSum / smartWins : -1;
        int maxSpotCatches = catchesBySpot.Max();
        double maxSpotSharePct = smartWins > 0 ? 100.0 * maxSpotCatches / smartWins : 0;
        double snapPerFrightPct = totalFrights > 0 ? 100.0 * totalSnaps / totalFrights : 0;

        output.WriteLine($"Fixed-spot + beam everywhere ({Rounds} rounds): {fixedWins}/{Rounds} ({fixedPct:F1}%)");
        output.WriteLine($"Random-spot + beam everywhere ({Rounds} rounds): {randomWins}/{Rounds} ({randomPct:F1}%)");
        output.WriteLine($"Instrument-only smart bot ({Rounds} rounds): {smartWins}/{Rounds} ({smartPct:F1}%), avg catch={avgCatchSec:F1}s, snap/fright={snapPerFrightPct:F1}%");
        output.WriteLine($"Max single trap spot share: {maxSpotCatches}/{smartWins} ({maxSpotSharePct:F1}%), catches=[{string.Join(',', catchesBySpot)}]");
        output.WriteLine($"Worst gap between two ghost signs across all 600 rounds: {worstGap:F2}s");

        Assert.True(fixedPct <= 25.0, $"Fixed-spot blind bot won {fixedPct:F1}% (> 25%)");
        Assert.True(randomPct <= 25.0, $"Random-spot blind bot won {randomPct:F1}% (> 25%)");
        Assert.True(smartPct >= 60.0, $"Instrument-only bot won {smartPct:F1}% (< 60%)");
        Assert.True(smartPct - randomPct >= 35.0, $"Smart ({smartPct:F1}%) - Random ({randomPct:F1}%) = {smartPct - randomPct:F1} pts (< 35 pts)");
        Assert.True(maxSpotSharePct <= 25.0, $"Dominant trap spot had {maxSpotSharePct:F1}% of catches (> 25%)");
        Assert.True(worstGap <= 15.0, $"Sign gap exceeded 15 s: {worstGap:F2} s");
    }

    [Fact]
    public void Test6_PartnerReachesPlayerFromAll18Spots_AndStuck3SecHopsWithPuff()
    {
        var sim = new VillaSimulation(seed: 17);
        // 1. Place partner at each of the 18 spots while player stands at a different spot across rooms/floors;
        //    verify partner reaches within 3.2 units cleanly!
        for (int spotId = 0; spotId < sim.Spots.Length; spotId++)
        {
            sim.Reset(17 + spotId);
            var startSpot = sim.Spots[spotId];
            var playerSpot = sim.Spots[(spotId + 9) % sim.Spots.Length]; // opposite half & floor!
            sim.Player1.X = playerSpot.X;
            sim.Player1.Y = playerSpot.Y;
            sim.Player2.X = startSpot.X;
            sim.Player2.Y = startSpot.Y;

            bool reached = false;
            for (int t = 0; t < 45 * 60; t++)
            {
                sim.StepFixed(default, computeRenderVisibility: false);
                double d = Math.Sqrt(Math.Pow(sim.Player2.X - sim.Player1.X, 2) + Math.Pow(sim.Player2.Y - sim.Player1.Y, 2));
                if (d <= 3.5 && Math.Abs(sim.Player2.Y - sim.Player1.Y) <= 1.5)
                {
                    reached = true;
                    break;
                }
            }
            Assert.True(reached, $"Partner failed to reach player from spot {spotId} ({startSpot.Shape}) to spot {playerSpot.Id} ({playerSpot.Shape}); ended at ({sim.Player2.X:F1},{sim.Player2.Y:F1}) vs P1 ({sim.Player1.X:F1},{sim.Player1.Y:F1})");
        }

        // 2. Explicitly trap partner behind closed chamber gate while player stands outside on ground floor:
        //    verify stuck for 3 seconds triggers puff hop!
        sim.Reset(99);
        sim.Player1.X = 100.0;
        sim.Player1.Y = 0.0;
        sim.Player2.X = 124.0; // trapped inside closed chamber behind gateX=118.2!
        sim.Player2.Y = 10.0;
        int puffsBefore = sim.PartnerPuffCount;
        bool hopped = false;
        double hopTime = -1;
        for (int t = 0; t < 10 * 60; t++)
        {
            sim.StepFixed(default, computeRenderVisibility: false);
            if (sim.PartnerPuffCount > puffsBefore)
            {
                hopped = true;
                hopTime = sim.Time;
                break;
            }
        }
        Assert.True(hopped, "Partner stuck behind closed chamber gate did not puff-hop after 3 s");
        Assert.InRange(hopTime, 2.8, 5.5);
        Assert.True(sim.PartnerPuffTimer > 0.0, "Expected visible puff timer after partner hop");
        output.WriteLine($"Partner reachability passed from all 18 spots; stuck chamber hop triggered at t={hopTime:F2}s with puff.");
    }

    [Fact]
    public void Test7_ChamberPuzzle_SolvedAloneAndWithTwoPlayers()
    {
        // A. Alone (1P + computer partner): walk to closed gate, press E -> partner hooks lever -> walk in -> bolt -> pick up 2nd trap!
        {
            var sim = new VillaSimulation(seed: 5);
            var ch = sim.Room.Chamber;
            sim.Player1.X = 102.0; sim.Player1.Y = sim.Room.UpperFloorY;
            sim.Player2.X = 100.0; sim.Player2.Y = sim.Room.UpperFloorY;

            // Verify closed gate physically blocks P1 before lever is pulled.
            sim.Player1.X = ch.GateX - 0.6; sim.Player1.Y = ch.FloorY;
            for (int t = 0; t < 20; t++)
                sim.StepFixed(new VillaFrameInput(new VillaPlayerInput(MoveX: 1.0), default), computeRenderVisibility: false);
            Assert.True(sim.Player1.X < ch.GateX, "Closed chamber gate must physically block child");

            // Press E at gate -> computer partner pulls lever!
            sim.StepFixed(new VillaFrameInput(new VillaPlayerInput(UsePressed: true), default), computeRenderVisibility: false);
            Assert.True(sim.PartnerPullingLever);

            bool gateOpened = false;
            for (int t = 0; t < 15 * 60; t++)
            {
                sim.StepFixed(default, computeRenderVisibility: false);
                if (sim.GateOpen) { gateOpened = true; break; }
            }
            Assert.True(gateOpened, "Computer partner did not pull chamber lever to open gate");

            // Walk through open gate to bolt (E) and second trap (E)!
            for (int t = 0; t < 8 * 60 && !sim.ChamberTrapTaken; t++)
            {
                double goalX = !sim.GateBoltedOpen ? ch.BoltX : ch.TrapPickupX;
                bool use = Math.Abs(sim.Player1.X - goalX) < 1.5 && (t % 8 == 0);
                sim.StepFixed(new VillaFrameInput(new VillaPlayerInput(MoveX: Math.Sign(goalX - sim.Player1.X), UsePressed: use), default), computeRenderVisibility: false);
            }
            Assert.True(sim.GateBoltedOpen, "1P failed to bolt chamber gate open");
            Assert.True(sim.ChamberTrapTaken, "1P failed to pick up second trap");
            Assert.Equal(2, sim.TrapsCarried);
        }

        // B. Two players (P2 hooks lever with Enter, P1 walks through gate, bolts it, picks up 2nd trap):
        {
            var sim = new VillaSimulation(seed: 6);
            var ch = sim.Room.Chamber;
            sim.Player1.X = ch.GateX - 1.2; sim.Player1.Y = ch.FloorY;
            sim.Player2.X = ch.LeverX - 1.0; sim.Player2.Y = sim.Room.UpperFloorY;

            // P2 joins and fires hook onto lever.
            bool opened = false;
            for (int t = 0; t < 3 * 60; t++)
            {
                sim.StepFixed(new VillaFrameInput(default, new VillaPlayerInput(HookPressed: t == 1), Player2Active: true), computeRenderVisibility: false);
                if (sim.GateOpen) { opened = true; break; }
            }
            Assert.True(opened, "P2 hook did not open chamber gate via lever");

            // P1 walks through, bolts gate, and collects second trap.
            for (int t = 0; t < 8 * 60 && !sim.ChamberTrapTaken; t++)
            {
                double goalX = !sim.GateBoltedOpen ? ch.BoltX : ch.TrapPickupX;
                bool use = Math.Abs(sim.Player1.X - goalX) < 1.5 && (t % 8 == 0);
                sim.StepFixed(new VillaFrameInput(new VillaPlayerInput(MoveX: Math.Sign(goalX - sim.Player1.X), UsePressed: use), default, Player2Active: true), computeRenderVisibility: false);
            }
            Assert.True(sim.GateBoltedOpen, "2P failed to bolt chamber gate open");
            Assert.True(sim.ChamberTrapTaken, "2P failed to pick up second trap");
            Assert.Equal(2, sim.TrapsCarried);
        }
        output.WriteLine("Chamber puzzle passed both solo (1P + partner) and two-player (P2 hook + P1 bolt/pickup).");
    }

    // -------------------------------------------------------------------------
    // Bots (STRICTLY using VillaSensorView only — never inspecting true ghost!)
    // -------------------------------------------------------------------------

    private static void RunBlindBeamBot(VillaSimulation sim, int fixedSpotId)
    {
        var room = sim.Room;
        var trapSpot = sim.Spots[fixedSpotId];
        bool trapPlaced = false;
        int patrolDir = 1;
        double patrolFloorY = 0.0;
        int floorFlipTick = 0;

        for (int t = 0; t < MaxRoundTicks && sim.Outcome == VillaRoundOutcome.InProgress; t++)
        {
            var view = sim.GetSensorView();

            // If a ghost happened to snap into our trap, try shining on it during tug-of-war!
            if (view.GhostInTugOfWar && view.GhostVisibleNow)
            {
                var p1 = HandleTugOfWar(room, view);
                sim.StepFixed(new VillaFrameInput(p1, default), computeRenderVisibility: false);
                continue;
            }

            if (!trapPlaced)
            {
                if (view.TrappedSpotIds.Contains(fixedSpotId))
                {
                    trapPlaced = true;
                }
                else
                {
                    bool near = Math.Abs(view.PlayerX - trapSpot.X) < 1.2 && Math.Abs(view.PlayerY - trapSpot.Y) < 1.2;
                    var nav = NavSteer(room, view.PlayerX, view.PlayerY, trapSpot.X, trapSpot.Y);
                    var p1 = near
                        ? new VillaPlayerInput(MoveX: 0, UsePressed: !view.IsSettingTrap && (t % 12 == 0))
                        : nav;
                    sim.StepFixed(new VillaFrameInput(p1, default), computeRenderVisibility: false);
                    continue;
                }
            }

            // Patrol across all 3 rooms, both floors, shining narrow beam continuously everywhere!
            if (view.PlayerX > room.TotalWidth - 6.0) { patrolDir = -1; floorFlipTick++; }
            else if (view.PlayerX < 6.0) { patrolDir = 1; floorFlipTick++; }
            patrolFloorY = (floorFlipTick % 2 == 0) ? 0.0 : room.UpperFloorY;

            double goalX = patrolDir > 0 ? room.TotalWidth - 4.0 : 4.0;
            var move = NavSteer(room, view.PlayerX, view.PlayerY, goalX, patrolFloorY);
            double aimX = view.PlayerX + patrolDir * 12.0;
            double aimY = view.PlayerY + 1.0;
            var input = move with { AimX = aimX, AimY = aimY, HasAim = true, BeamHeld = true };
            sim.StepFixed(new VillaFrameInput(input, default), computeRenderVisibility: false);
        }
    }

    private static void RunInstrumentOnlyBot(VillaSimulation sim)
    {
        // This bot ONLY reads sim.Room (static layout), sim.Settings, and sim.GetSensorView()!
        // It has ZERO access to GhostX, GhostY, CurrentSpotId, or FavoriteSpotIds.
        var room = sim.Room;
        var spots = room.Spots;
        var lamps = room.Lamps;

        var scores = new double[spots.Length];
        Array.Fill(scores, 1.0);

        double lastSoundTime = -1.0;
        double listenUntil = 0.0;
        int targetGhostSpot = -1;
        int chosenTrapSpot = -1;
        int chosenPartnerBlockSpot = -1;
        double approachX = 0;
        int state = 0; // 0=search/locate, 1=parkPartner (optional), 2=pickupOldTrap, 3=setTrap, 4=approachAndFright
        double frightAttemptCooldown = 0;
        double stateTimer = 0;

        for (int t = 0; t < MaxRoundTicks && sim.Outcome == VillaRoundOutcome.InProgress; t++)
        {
            var view = sim.GetSensorView();
            double dt = sim.Settings.FixedDt;
            stateTimer += dt;
            if (frightAttemptCooldown > 0) frightAttemptCooldown -= dt;

            // 1. Always finish tug-of-war decisively once trap snaps!
            if (view.GhostInTugOfWar && view.GhostVisibleNow)
            {
                var p1 = HandleTugOfWar(room, view);
                sim.StepFixed(new VillaFrameInput(p1, default), computeRenderVisibility: false);
                continue;
            }

            // 2. Survive 10 s hunt by running into nearest lamp (lighting it with E if needed)!
            if (view.GhostHuntingNow)
            {
                var safeLamp = PickNearestLamp(lamps, view.LitLampIds, view.PlayerX, view.PlayerY);
                double lampFloorY = safeLamp.Floor == 0 ? 0.0 : room.UpperFloorY;
                bool lit = view.LitLampIds.Contains(safeLamp.Id);
                bool atLamp = Math.Abs(view.PlayerX - safeLamp.X) < 1.8 && Math.Abs(view.PlayerY - lampFloorY) < 1.5;
                var nav = atLamp
                    ? new VillaPlayerInput(MoveX: 0, UsePressed: !lit && (t % 8 == 0))
                    : NavSteer(room, view.PlayerX, view.PlayerY, safeLamp.X, lampFloorY);
                sim.StepFixed(new VillaFrameInput(nav, default), computeRenderVisibility: false);
                state = 0;
                stateTimer = 0;
                continue;
            }

            // Soft decay toward uniform so stale clues fade naturally when the ghost moves.
            for (int i = 0; i < spots.Length; i++)
                scores[i] = scores[i] * 0.996 + 0.004;

            // Update belief ONLY from legitimate sensor readings!
            if (view.LastSound.Kind != VillaSignKind.None && view.LastSound.Time > lastSoundTime + 1e-6)
            {
                lastSoundTime = view.LastSound.Time;
                double expectedDist = (1.0 - view.LastSound.Loudness) * 70.0;
                for (int i = 0; i < spots.Length; i++)
                {
                    double sx = spots[i].X, sy = spots[i].Y + 1.0;
                    double dx = sx - view.PlayerX;
                    bool panOk = Math.Abs(view.LastSound.Pan) < 0.12 || Math.Sign(dx) == Math.Sign(view.LastSound.Pan);
                    double d = Math.Sqrt(dx * dx + (sy - view.PlayerY) * (sy - view.PlayerY));
                    double distMatch = Math.Abs(d - expectedDist) < 28.0 ? 1.8 : 0.7;
                    scores[i] *= (panOk ? 1.9 : 0.45) * distMatch;
                }
            }

            if (view.ThermometerStep >= 0)
            {
                for (int i = 0; i < spots.Length; i++)
                {
                    int pred = PredictThermoStep(sim.Settings, view.PlayerX, view.PlayerY, spots[i].X, spots[i].Y + 1.15);
                    if (pred == view.ThermometerStep) scores[i] *= 1.45;
                    else if (Math.Abs(pred - view.ThermometerStep) == 1) scores[i] *= 0.85;
                    else scores[i] *= 0.35;
                }
            }

            if (view.EarReady && view.EarReading != EarDirection.None)
            {
                for (int i = 0; i < spots.Length; i++)
                {
                    var predDir = PredictEarDirection(view.PartnerX, view.PartnerY, spots[i].X, spots[i].Y + 1.15);
                    if (predDir == view.EarReading) scores[i] *= 1.9;
                    else if (IsAdjacentDirection(predDir, view.EarReading)) scores[i] *= 1.05;
                    else scores[i] *= 0.35;
                }
            }

            foreach (var fp in view.LitFootprints)
            {
                if (fp.Age < 6.0)
                {
                    for (int i = 0; i < spots.Length; i++)
                    {
                        if (Math.Abs(spots[i].Y - (fp.Y > 4.0 ? room.UpperFloorY : 0.0)) < 1.5 &&
                            Math.Sign(spots[i].X - fp.X) == Math.Sign(fp.DirX) &&
                            Math.Abs(spots[i].X - fp.X) < 18.0)
                            scores[i] *= 1.08;
                    }
                }
            }

            // Normalize scores so numbers never overflow/underflow.
            double maxScore = scores.Max();
            if (maxScore > 1e-9)
                for (int i = 0; i < spots.Length; i++) scores[i] /= maxScore;

            // Light a lamp opportunistically if passing right underneath an unlit one!
            bool opportunisticallyLight = false;
            if (state == 0 && !view.IsSettingTrap)
            {
                foreach (var l in lamps)
                {
                    if (!view.LitLampIds.Contains(l.Id) &&
                        Math.Abs(view.PlayerX - l.X) < 1.5 &&
                        Math.Abs(view.PlayerY - (l.Floor == 0 ? 0.0 : room.UpperFloorY)) < 1.2)
                    {
                        opportunisticallyLight = (t % 10 == 0);
                        break;
                    }
                }
            }

            // Pick best candidate spot (break near-ties by closest spot to player rather than always lowest index!).
            int bestSpot = 0;
            double bestMetric = double.NegativeInfinity;
            for (int i = 0; i < spots.Length; i++)
            {
                double distP = Math.Sqrt(Math.Pow(view.PlayerX - spots[i].X, 2) + Math.Pow(view.PlayerY - spots[i].Y, 2));
                double metric = scores[i] - distP * 0.0008;
                if (metric > bestMetric) { bestMetric = metric; bestSpot = i; }
            }

            // State 0: Locate using Thermometer (RMB) + Partner Ear Trumpet!
            if (state == 0)
            {
                // Make sure partner comes along during search!
                if (view.PartnerWaiting && (t % 15 == 0))
                {
                    sim.StepFixed(new VillaFrameInput(new VillaPlayerInput(PartnerTogglePressed: true), default), computeRenderVisibility: false);
                    continue;
                }

                // Periodically pause 1.15 s holding RMB so partner's Ear Trumpet locks in direction!
                if (view.Time < listenUntil)
                {
                    sim.StepFixed(new VillaFrameInput(new VillaPlayerInput(MoveX: 0, InstrumentHeld: true), default), computeRenderVisibility: false);
                    continue;
                }

                var cand = spots[bestSpot];
                double dCand = Math.Sqrt(Math.Pow(view.PlayerX - cand.X, 2) + Math.Pow(view.PlayerY - cand.Y, 2));

                // Confirmed right on the ghost's spot? (Thermometer Step 3 + close to candidate on same floor!)
                bool earConfirms = !view.EarReady || view.EarReading == EarDirection.Here ||
                                   PredictEarDirection(view.PartnerX, view.PartnerY, cand.X, cand.Y + 1.15) == view.EarReading;
                if (dCand <= 6.5 && Math.Abs(view.PlayerY - cand.Y) < 1.2 && view.ThermometerStep == 3 && earConfirms && frightAttemptCooldown <= 0)
                {
                    targetGhostSpot = bestSpot;
                    ChooseTrapPlan(spots, targetGhostSpot, view.PlayerX, out chosenTrapSpot, out chosenPartnerBlockSpot, out approachX);

                    // If we have a trap placed elsewhere that isn't our chosenTrapSpot, go pick it up first!
                    if (view.TrappedSpotIds.Contains(chosenTrapSpot))
                        state = 4;
                    else if (view.TrapsCarried == 0 && view.TrappedSpotIds.Length > 0)
                        state = 2;
                    else
                        state = 3;
                    stateTimer = 0;
                    continue;
                }

                // If we arrived at cand and ThermoStep < 3, pause 1.1 s to get Ear Trumpet direction (e.g. Up/Down)!
                if ((dCand <= 3.5 && view.ThermometerStep < 3 && !view.EarReady) || (stateTimer > 5.0 && !view.EarReady))
                {
                    listenUntil = view.Time + 1.15;
                    stateTimer = 0;
                }
                var nav = NavSteer(room, view.PlayerX, view.PlayerY, cand.X, cand.Y);
                sim.StepFixed(new VillaFrameInput(nav with { InstrumentHeld = true, UsePressed = opportunisticallyLight }, default), computeRenderVisibility: false);
                continue;
            }

            // State 2: Pick up old trap from wrong spot so we can move it to chosenTrapSpot!
            if (state == 2)
            {
                if (view.TrapsCarried > 0 || view.TrappedSpotIds.Length == 0)
                {
                    state = 3;
                    stateTimer = 0;
                    continue;
                }
                var oldSpot = spots[view.TrappedSpotIds[0]];
                bool near = Math.Abs(view.PlayerX - oldSpot.X) < 1.6 && Math.Abs(view.PlayerY - oldSpot.Y) < 1.2;
                var inp = near
                    ? new VillaPlayerInput(MoveX: 0, UsePressed: (t % 8 == 0), InstrumentHeld: true)
                    : NavSteer(room, view.PlayerX, view.PlayerY, oldSpot.X, oldSpot.Y) with { InstrumentHeld = true };
                sim.StepFixed(new VillaFrameInput(inp, default), computeRenderVisibility: false);
                if (stateTimer > 18.0) { state = 0; stateTimer = 0; }
                continue;
            }

            // State 3: Walk to chosenTrapSpot and set the trap (2 s)!
            if (state == 3)
            {
                if (view.TrappedSpotIds.Contains(chosenTrapSpot))
                {
                    state = 4;
                    stateTimer = 0;
                    continue;
                }
                var ts = spots[chosenTrapSpot];
                bool near = Math.Abs(view.PlayerX - ts.X) < 1.4 && Math.Abs(view.PlayerY - ts.Y) < 1.2;
                var inp = near
                    ? new VillaPlayerInput(MoveX: 0, UsePressed: !view.IsSettingTrap && (t % 10 == 0), InstrumentHeld: true)
                    : NavSteer(room, view.PlayerX, view.PlayerY, ts.X, ts.Y) with { InstrumentHeld = true };
                sim.StepFixed(new VillaFrameInput(inp, default), computeRenderVisibility: false);
                if (stateTimer > 18.0) { state = 0; stateTimer = 0; }
                continue;
            }

            // State 4: Approach targetGhostSpot from the OPPOSITE side of chosenTrapSpot, confirm Thermo Step 3, then shine narrow beam!
            if (state == 4)
            {
                var gs = spots[targetGhostSpot];
                bool atApproach = Math.Abs(view.PlayerX - approachX) < 2.2 && Math.Abs(view.PlayerY - gs.Y) < 1.2;
                if (!atApproach)
                {
                    var nav = NavSteer(room, view.PlayerX, view.PlayerY, approachX, gs.Y);
                    sim.StepFixed(new VillaFrameInput(nav with { InstrumentHeld = true }, default), computeRenderVisibility: false);
                    if (stateTimer > 14.0) { state = 0; stateTimer = 0; }
                    continue;
                }

                // Confirm with Thermometer before risking a flame!
                if (view.ThermometerStep >= 0 && view.ThermometerStep < 3)
                {
                    // Ghost already moved away before we got there! Re-locate without wasting a flame!
                    state = 0;
                    stateTimer = 0;
                    listenUntil = view.Time + 1.1;
                    continue;
                }

                // Shine narrow beam straight at targetGhostSpot to frighten the ghost into our trap!
                var shine = new VillaPlayerInput(
                    MoveX: 0.0,
                    AimX: gs.X,
                    AimY: gs.Y + 1.15,
                    HasAim: true,
                    BeamHeld: true,
                    InstrumentHeld: true);
                sim.StepFixed(new VillaFrameInput(shine, default), computeRenderVisibility: false);

                if (view.GhostVisibleNow || stateTimer > 16.0)
                {
                    frightAttemptCooldown = 1.5;
                    state = 0;
                    stateTimer = 0;
                    listenUntil = view.Time + 1.1;
                }
            }
        }
    }

    private static void ChooseTrapPlan(VillaSpotData[] spots, int ghostSpotId, double playerX, out int trapSpotId, out int partnerBlockSpotId, out double approachX)
    {
        var g = spots[ghostSpotId];
        var horizNeighbors = g.Neighbors.Where(n => spots[n].Floor == g.Floor).ToArray();
        var vertNeighbors = g.Neighbors.Where(n => spots[n].Floor != g.Floor).ToArray();

        if (horizNeighbors.Length >= 2)
        {
            int leftId = horizNeighbors.OrderBy(n => spots[n].X).First();
            int rightId = horizNeighbors.OrderBy(n => spots[n].X).Last();
            bool trapRight = (playerX <= g.X);
            trapSpotId = trapRight ? rightId : leftId;
            approachX = trapRight ? g.X - 6.5 : g.X + 6.5;
        }
        else if (horizNeighbors.Length == 1)
        {
            trapSpotId = horizNeighbors[0];
            bool trapIsRight = spots[trapSpotId].X > g.X;
            approachX = trapIsRight ? Math.Max(2.0, g.X - 4.8) : Math.Min(133.0, g.X + 4.8);
        }
        else
        {
            trapSpotId = g.Neighbors[0];
            approachX = Math.Clamp(g.X - 5.5, 2.0, 133.0);
        }

        partnerBlockSpotId = vertNeighbors.Length > 0 ? vertNeighbors[0] : -1;
    }

    private static VillaPlayerInput HandleTugOfWar(VillaRoomData room, VillaSensorView view)
    {
        double gx = view.VisibleGhostX;
        double gy = view.VisibleGhostY;
        double targetFloorY = gy > 4.0 ? room.UpperFloorY : 0.0;
        double dist = Math.Sqrt(Math.Pow(view.PlayerX - gx, 2) + Math.Pow(view.PlayerY - gy, 2));

        // Sprint within comfortable beam range (<= 11 u) on the same floor first!
        if (Math.Abs(view.PlayerY - targetFloorY) > 1.5 || dist > 11.0)
        {
            double standX = Math.Clamp(gx + (view.PlayerX <= gx ? -6.5 : 6.5), 2.0, room.TotalWidth - 2.0);
            var nav = NavSteer(room, view.PlayerX, view.PlayerY, standX, targetFloorY);
            return nav with { AimX = gx, AimY = gy, HasAim = true, BeamHeld = true };
        }

        // Keep beam locked directly on the visible ghost and walk AGAINST its lunge!
        double mv = view.TugLungeState == 2 ? -view.TugLungeDir : 0.0;
        // Keep within [4..11] horizontal units of ghost so beam never goes out of range.
        if (Math.Abs(view.PlayerX - gx) > 10.5) mv = Math.Sign(gx - view.PlayerX);
        return new VillaPlayerInput(
            MoveX: mv,
            AimX: gx,
            AimY: gy,
            HasAim: true,
            BeamHeld: true);
    }

    private static VillaLampData PickNearestLamp(VillaLampData[] lamps, int[] litIds, double px, double py)
    {
        VillaLampData best = lamps[0];
        double bestScore = double.MaxValue;
        foreach (var l in lamps)
        {
            double ly = l.Floor == 0 ? 0.0 : 6.5;
            double d = Math.Abs(l.X - px) + Math.Abs(ly - py) * 2.5;
            if (!litIds.Contains(l.Id)) d += 8.0; // prefer already-lit lamp
            if (d < bestScore) { bestScore = d; best = l; }
        }
        return best;
    }

    private static VillaPlayerInput NavSteer(VillaRoomData room, double px, double py, double tx, double ty)
    {
        double navX = tx;
        bool jump = false;
        bool jumpHeld = false;
        bool dropDown = false;
        bool grounded = Math.Abs(py - 0.0) < 0.15 || Math.Abs(py - room.UpperFloorY) < 0.15 ||
                        Math.Abs(py - 1.65) < 0.15 || Math.Abs(py - 3.30) < 0.15 || Math.Abs(py - 4.95) < 0.15;

        int curFloor = py > 5.2 ? 1 : 0;
        int dstFloor = ty > 5.2 ? 1 : 0;

        if (dstFloor > curFloor)
        {
            var stair = PickNearestStair(room.Stairs, px, tx);
            if (py < 4.5)
            {
                navX = stair.X;
                if (Math.Abs(px - stair.X) < 1.6) { jump = grounded; jumpHeld = true; }
            }
            else
            {
                navX = tx >= stair.X ? stair.X + 2.6 : stair.X - 2.6;
                jump = grounded;
                jumpHeld = true;
            }
        }
        else if (dstFloor < curFloor)
        {
            var stair = PickNearestStair(room.Stairs, px, tx);
            navX = stair.X;
            if (Math.Abs(px - stair.X) < 1.35) dropDown = true;
        }
        else if (curFloor == 1)
        {
            double dir = Math.Sign(tx - px);
            foreach (var st in room.Stairs)
            {
                double ahead = (st.X - px) * dir;
                if (ahead > 0.6 && ahead < 2.6) { jump = grounded; jumpHeld = true; break; }
            }
            if (!grounded) jumpHeld = true;
        }
        else if (curFloor == 0 && py > 0.3 && ty < 0.5)
        {
            dropDown = true;
        }

        double dx = navX - px;
        double mv = Math.Abs(dx) < 0.25 ? 0.0 : Math.Sign(dx);
        return new VillaPlayerInput(MoveX: mv, JumpPressed: jump, JumpHeld: jumpHeld, DropDown: dropDown);
    }

    private static VillaStairData PickNearestStair(VillaStairData[] stairs, double fromX, double toX)
    {
        VillaStairData best = stairs[0];
        double bestCost = double.MaxValue;
        foreach (var s in stairs)
        {
            double cost = Math.Abs(s.X - fromX) + 0.35 * Math.Abs(s.X - toX);
            if (cost < bestCost) { bestCost = cost; best = s; }
        }
        return best;
    }

    private static int PredictThermoStep(VillaSettings s, double px, double py, double sx, double sy)
    {
        double dx = sx - px;
        double dy = (sy - (py + 0.9)) * s.ThermoFloorPenalty;
        double d = Math.Sqrt(dx * dx + dy * dy);
        return d <= s.ThermoStep3MaxDist ? 3 : d <= s.ThermoStep2MaxDist ? 2 : d <= s.ThermoStep1MaxDist ? 1 : 0;
    }

    private static EarDirection PredictEarDirection(double px, double py, double sx, double sy)
    {
        double dx = sx - px;
        double dy = sy - (py + 0.9);
        if (Math.Sqrt(dx * dx + dy * dy) <= 4.5) return EarDirection.Here;
        int ex = Math.Abs(dx) > 4.2 ? Math.Sign(dx) : 0;
        int ey = Math.Abs(dy) > 2.6 ? Math.Sign(dy) : 0;
        return (ex, ey) switch
        {
            (0, > 0) => EarDirection.Up,
            (0, < 0) => EarDirection.Down,
            (> 0, 0) => EarDirection.Right,
            (< 0, 0) => EarDirection.Left,
            (> 0, > 0) => EarDirection.UpRight,
            (< 0, > 0) => EarDirection.UpLeft,
            (> 0, < 0) => EarDirection.DownRight,
            (< 0, < 0) => EarDirection.DownLeft,
            _ => EarDirection.Here
        };
    }

    private static bool IsAdjacentDirection(EarDirection a, EarDirection b)
    {
        if (a == b || a == EarDirection.Here || b == EarDirection.Here) return true;
        int ax = a is EarDirection.Right or EarDirection.UpRight or EarDirection.DownRight ? 1 : (a is EarDirection.Left or EarDirection.UpLeft or EarDirection.DownLeft ? -1 : 0);
        int ay = a is EarDirection.Up or EarDirection.UpLeft or EarDirection.UpRight ? 1 : (a is EarDirection.Down or EarDirection.DownLeft or EarDirection.DownRight ? -1 : 0);
        int bx = b is EarDirection.Right or EarDirection.UpRight or EarDirection.DownRight ? 1 : (b is EarDirection.Left or EarDirection.UpLeft or EarDirection.DownLeft ? -1 : 0);
        int by = b is EarDirection.Up or EarDirection.UpLeft or EarDirection.UpRight ? 1 : (b is EarDirection.Down or EarDirection.DownLeft or EarDirection.DownRight ? -1 : 0);
        return Math.Abs(ax - bx) <= 1 && Math.Abs(ay - by) <= 1;
    }
}
