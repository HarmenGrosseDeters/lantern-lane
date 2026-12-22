using LanternLane.Hunt.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Hunt.Core.Tests;

public class VillaV2HuntTests
{
    private const int Rounds = 200;
    private const int MaxRoundTicks = 600 * 60; // 10 minutes max per round at 60 Hz

    private readonly ITestOutputHelper output;

    public VillaV2HuntTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void VillaV2Data_LoadsThreeRooms_18SpotsMax3Exits_AndAllV2Architecture()
    {
        var sim = new VillaV2Simulation(seed: 1);
        Assert.Equal(45.0, sim.Room.RoomWidth);
        Assert.Equal(3, sim.Room.RoomCount);
        Assert.Equal(135.0, sim.Room.TotalWidth);
        Assert.Equal(14.0, sim.Room.Height);
        Assert.Equal(18, sim.Spots.Length);
        Assert.Equal(4, sim.Room.DiagonalStairs.Length);
        Assert.Equal(4, sim.Doors.Length);
        Assert.All(sim.Doors, d => Assert.False(d.IsOpen));
        Assert.Equal(2, sim.Room.BackRooms.Length);
        Assert.Equal(2, sim.SecretPassages.Length);
        Assert.All(sim.SecretPassages, sp => Assert.False(sp.Opened));
        Assert.False(sim.TrapdoorOpen);
        Assert.Equal(6, sim.Lamps.Length);
        Assert.Equal(5, sim.Flames);
        Assert.Equal(1, sim.TrapsCarried);

        // Hard rule: No ghost spot has more than three ways out for the ghost.
        int maxDegree = 0;
        foreach (var spot in sim.Room.Spots)
        {
            Assert.True(spot.Neighbors.Length >= 1, $"Spot {spot.Id} has no exits");
            Assert.True(spot.Neighbors.Length <= 3, $"Spot {spot.Id} ({spot.Shape}) has {spot.Neighbors.Length} ways out (> 3)");
            if (spot.Neighbors.Length > maxDegree) maxDegree = spot.Neighbors.Length;
            // Verify symmetric graph
            foreach (int n in spot.Neighbors)
                Assert.Contains(spot.Id, sim.Room.Spots[n].Neighbors);
        }
        output.WriteLine($"Villa v2 loaded: 18 spots (max exits={maxDegree} <= 3), 4 diagonal stairs, 4 room doors, 2 back rooms, 1 trapdoor, 2 secret passages.");
    }

    [Fact]
    public void Determinism_HeadlessAndRenderVisibility_ProduceIdenticalHash()
    {
        var s1 = new VillaV2Simulation(seed: 42);
        var s2 = new VillaV2Simulation(seed: 42);
        for (int t = 0; t < 360; t++)
        {
            var inp = new VillaV2FrameInput(
                new VillaV2PlayerInput(
                    MoveX: t < 120 ? 1.0 : t < 240 ? -0.5 : 1.0,
                    UpHeld: t is >= 60 and <= 150,
                    UpPressed: t == 60,
                    DownHeld: t is >= 250 and <= 310,
                    AimX: s1.Player1.X + 8.0,
                    AimY: s1.Player1.Y + 1.2,
                    HasAim: true,
                    BeamHeld: t is >= 80 and <= 160,
                    InstrumentHeld: t is >= 170 and <= 240,
                    UsePressed: t is 30 or 190,
                    PartnerTogglePressed: t == 220),
                default,
                Player2Active: false);
            s1.StepFixed(inp, computeRenderVisibility: true);
            s2.StepFixed(inp, computeRenderVisibility: false);
        }
        Assert.Equal(s1.ComputeDeterminismHash(), s2.ComputeDeterminismHash());
        Assert.True(s1.CurrentVisibility.VertexCount >= 3);
    }

    [Fact]
    public void Mechanics_DiagonalStairs_TwoJumpSpots_Doors_BackRooms_Trapdoor_AndSecrets()
    {
        // 1. Diagonal stairs: walking past without W stays on ground; holding W climbs without jumping; S descends.
        {
            var sim = new VillaV2Simulation(seed: 10);
            var st = sim.Room.DiagonalStairs[0];
            sim.Player1.X = st.BottomX - 2.0; sim.Player1.Y = 0.0;
            for (int t = 0; t < 45; t++)
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: 1.0), default), false);
            Assert.True(sim.Player1.X > st.BottomX + 1.0, "Walking past stair bottom should continue horizontally");
            Assert.True(Math.Abs(sim.Player1.Y) < 0.1, "Walking past stair without W must stay on ground floor");

            sim.Player1.X = st.BottomX; sim.Player1.Y = 0.0;
            for (int t = 0; t < 120 && (sim.Player1.Y < sim.Room.UpperFloorY - 0.05 || sim.Player1.OnStairId >= 0); t++)
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UpHeld: true, UpPressed: t == 0), default), false);
            Assert.True(Math.Abs(sim.Player1.Y - sim.Room.UpperFloorY) < 0.15, $"W did not climb diagonal stair to upper floor (Y={sim.Player1.Y:F2})");
            Assert.Equal(-1, sim.Player1.OnStairId);

            for (int t = 0; t < 120 && (sim.Player1.Y > 0.05 || sim.Player1.OnStairId >= 0); t++)
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(DownHeld: true, DownPressed: t == 0), default), false);
            Assert.True(Math.Abs(sim.Player1.Y) < 0.15, $"S did not descend diagonal stair to ground floor (Y={sim.Player1.Y:F2})");
        }

        // 2. Two jump spots: falling through broken floorboard gap costs 0 flames; trunk lets child light high lamp!
        {
            var sim = new VillaV2Simulation(seed: 11);
            int flamesBefore = sim.Flames;
            sim.Player1.X = sim.Room.BrokenGap.X + sim.Room.BrokenGap.Width * 0.5;
            sim.Player1.Y = sim.Room.UpperFloorY;
            for (int t = 0; t < 90; t++)
                sim.StepFixed(default, false);
            Assert.True(Math.Abs(sim.Player1.Y) < 0.15, "Child should fall cleanly through broken-floorboard gap to ground floor");
            Assert.Equal(flamesBefore, sim.Flames);

            // High Lamp 1 above trunk: unreachable from ground, reachable after jumping onto trunk!
            var highLamp = sim.Lamps[1];
            Assert.False(highLamp.Lit);
            sim.Player1.X = highLamp.X; sim.Player1.Y = 0.0;
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), false);
            Assert.False(highLamp.Lit, "High lamp should require climbing the trunk");

            // Jump onto trunk and light lamp
            sim.Player1.X = sim.Room.ClimbTrunk.X - 0.8; sim.Player1.Y = 0.0;
            for (int t = 0; t < 40; t++)
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: t < 18 ? 1.0 : 0.0, JumpPressed: t == 2, JumpHeld: t is >= 2 and <= 14), default), false);
            Assert.True(sim.Player1.Y >= sim.Room.ClimbTrunk.H - 0.1, $"Child did not climb onto trunk (Y={sim.Player1.Y:F2})");
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), false);
            Assert.True(highLamp.Lit, "Child on trunk should reach and light high lamp");
        }

        // 3. Doors: closed blocks child AND light; E opens; ghost passing closed door audibly slams it!
        {
            var sim = new VillaV2Simulation(seed: 12);
            var d0 = sim.Doors[0];
            Assert.False(d0.IsOpen);
            sim.Player1.X = d0.X - 2.0; sim.Player1.Y = 0.0;
            // Beam aimed across closed door must be blocked!
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: d0.X + 4.0, AimY: 1.0, HasAim: true, BeamHeld: true), default), true);
            Assert.False(sim.IsPointInNarrowBeam(d0.X + 3.0, 1.0, 0.1), "Closed room door must block lantern beam");

            // Walking into closed door is blocked
            for (int t = 0; t < 35; t++)
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: 1.0), default), false);
            Assert.True(sim.Player1.X < d0.X, "Closed room door must physically block child");

            // Open with E -> beam passes and child walks through!
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), false);
            Assert.True(d0.IsOpen);
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: d0.X + 4.0, AimY: 1.0, HasAim: true, BeamHeld: true), default), true);
            Assert.True(sim.IsPointInNarrowBeam(d0.X + 3.0, 1.0, 0.1), "Open room door must allow lantern beam through");

            // Close door again and verify ghost eventually slams a closed door during roaming
            d0.IsOpen = false;
            int slams = 0;
            for (int seed = 100; seed < 120 && slams == 0; seed++)
            {
                var gs = new VillaV2Simulation(seed: seed);
                for (int t = 0; t < 90 * 60 && gs.DoorSlamCount == 0; t++)
                    gs.StepFixed(default, false);
                slams += gs.DoorSlamCount;
            }
            Assert.True(slams > 0, "Ghost passing closed doors must audibly slam them");
        }

        // 4. Two looping back rooms (W enters/exits both ends!)
        {
            foreach (var br in new VillaV2Simulation(seed: 13).Room.BackRooms)
            {
                var sim = new VillaV2Simulation(seed: 13 + br.Id);
                sim.Player1.Layer = 0; sim.Player1.X = br.LeftMainX; sim.Player1.Y = br.MainFloorY;
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UpPressed: true, UpHeld: true), default), false);
                Assert.Equal(br.Id, sim.Player1.Layer);
                // Walk across back room to right door and press W
                for (int t = 0; t < 240 && sim.Player1.Layer == br.Id; t++)
                {
                    bool atRight = Math.Abs(sim.Player1.X - br.RightBackX) < 1.0;
                    sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(
                        MoveX: atRight ? 0.0 : 1.0,
                        UpPressed: atRight && (t % 4 == 0),
                        UpHeld: atRight && (t % 4 == 0)), default), false);
                }
                Assert.Equal(0, sim.Player1.Layer);
                Assert.True(Math.Abs(sim.Player1.X - br.RightMainX) < 1.0, $"Back room {br.Name} loop exited at wrong X={sim.Player1.X:F1}");
            }
        }

        // 5. Trapdoor: E unlatches from above, stays open, S drops through!
        {
            var sim = new VillaV2Simulation(seed: 14);
            var td = sim.Room.Trapdoor;
            sim.Player1.X = td.X; sim.Player1.Y = td.TopY;
            Assert.False(sim.TrapdoorOpen);
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), false);
            Assert.True(sim.TrapdoorOpen);
            Assert.True((sim.EventMask & VillaV2Simulation.EventTrapdoorOpen) != 0);

            for (int t = 0; t < 60 && sim.Player1.Y > 0.2; t++)
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(DownHeld: t < 10, DownPressed: t == 0), default), false);
            Assert.True(Math.Abs(sim.Player1.Y) < 0.15, $"S did not drop through open trapdoor (Y={sim.Player1.Y:F2})");
            Assert.True(sim.TrapdoorOpen, "Trapdoor must stay open after unlatching");
        }

        // 6. Secret passages: E slides aside in 1.5 s (audible), stays open, W traverses both ways!
        {
            var sim = new VillaV2Simulation(seed: 15);
            var sp = sim.SecretPassages[0];
            sim.Player1.X = sp.EntryX; sim.Player1.Y = sp.EntryY;
            bool heardSlide = false;
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), false);
            if ((sim.EventMask & VillaV2Simulation.EventSecretSlide) != 0) heardSlide = true;
            Assert.False(sp.Opened); // takes 1.5 s!
            for (int t = 0; t < 100 && !sp.Opened; t++)
            {
                sim.StepFixed(default, false);
                if ((sim.EventMask & VillaV2Simulation.EventSecretSlide) != 0) heardSlide = true;
            }
            Assert.True(sp.Opened, "Secret wardrobe should finish sliding open after 1.5 s");
            Assert.True(heardSlide, "Sliding secret furniture must emit audible slide event");

            // Traverse both ways with W!
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UpPressed: true, UpHeld: true), default), false);
            Assert.True(Math.Abs(sim.Player1.X - sp.ExitX) < 0.5, $"W did not traverse secret passage to exit X={sp.ExitX}");
            for (int t = 0; t < 25; t++) sim.StepFixed(default, false); // cooldown
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UpPressed: true, UpHeld: true), default), false);
            Assert.True(Math.Abs(sim.Player1.X - sp.EntryX) < 0.5, "W did not traverse secret passage back to entry");
        }

        output.WriteLine("All Villa v2 mechanics verified: diagonal stairs, 2 jump spots, light-blocking slamming doors, 2 looping back rooms, trapdoor, and 1.5 s secret passages.");
    }

    [Fact]
    public void Reachability_AnyPointToAnyGhostSpot_Within15Seconds_WhenShortcutsOpen()
    {
        var template = new VillaV2Simulation(seed: 1);
        var starts = new List<(string Label, int Layer, double X, double Y)>
        {
            ("Left-Ground", 0, 2.5, 0.0),
            ("Right-Ground", 0, 132.5, 0.0),
            ("Left-Upper", 0, 2.5, template.Room.UpperFloorY),
            ("Right-Upper", 0, 132.5, template.Room.UpperFloorY),
            ("Mid-Upper-L", 0, 62.0, template.Room.UpperFloorY),
            ("Mid-Upper-R", 0, 82.0, template.Room.UpperFloorY),
            ("BackRoom-B1", 1, 11.0, 0.0),
            ("BackRoom-B2", 2, 11.0, 0.0),
        };
        foreach (var sp in template.Spots)
            starts.Add(($"Spot-{sp.Id}", 0, sp.X, sp.Y));

        double worstTime = 0.0;
        string worstPair = "";

        foreach (var st in starts)
        {
            foreach (var dst in template.Spots)
            {
                var sim = new VillaV2Simulation(seed: 7);
                sim.OpenAllShortcutsForTest();
                sim.Player1.Layer = st.Layer;
                sim.Player1.X = st.X;
                sim.Player1.Y = st.Y;
                sim.Player1.OnStairId = -1;
                sim.Player1.Grounded = true;

                double reachedAt = -1.0;
                for (int t = 0; t <= 16 * 60; t++)
                {
                    if (sim.Player1.Layer == 0 &&
                        Math.Abs(sim.Player1.X - dst.X) <= 1.6 &&
                        Math.Abs(sim.Player1.Y - dst.Y) <= 1.2)
                    {
                        reachedAt = sim.Time;
                        break;
                    }
                    var inp = sim.SteerChildTo(sim.Player1, 0, dst.X, dst.Y, allowSecretShortcuts: true, sim.Settings.FixedDt, out _, out _, out _);
                    // Pulse edge inputs cleanly so consecutive frames never drop edges
                    if (t % 2 == 1) inp = inp with { UpPressed = false, DownPressed = false, UsePressed = false };
                    sim.StepFixed(new VillaV2FrameInput(inp, default), computeRenderVisibility: false);
                }

                Assert.True(reachedAt >= 0 && reachedAt <= 15.0,
                    $"Failed 15 s reachability from {st.Label} ({st.Layer}:{st.X:F1},{st.Y:F1}) to Spot {dst.Id} ({dst.X:F1},{dst.Y:F1}): time={(reachedAt < 0 ? ">16s" : $"{reachedAt:F2}s")}, ended at L{sim.Player1.Layer} ({sim.Player1.X:F1},{sim.Player1.Y:F1})");

                if (reachedAt > worstTime)
                {
                    worstTime = reachedAt;
                    worstPair = $"{st.Label} -> Spot {dst.Id}";
                }
            }
        }

        output.WriteLine($"All {starts.Count * template.Spots.Length} routes reached within 15.0 s! Worst case: {worstPair} in {worstTime:F2} s.");
    }

    [Fact]
    public void PartnerReachability_FromAll18SpotsAndBackRooms_PlusStuckHopAnd2PBackRoomHop()
    {
        var sim = new VillaV2Simulation(seed: 17);

        // 1. From all 18 ghost spots AND both back rooms (20 starts total!) to varied Player 1 locations (including back rooms).
        var starts = new List<(string Label, int Layer, double X, double Y)>();
        foreach (var sp in sim.Spots)
            starts.Add(($"Spot-{sp.Id}", 0, sp.X, sp.Y));
        starts.Add(("BackRoom-B1", 1, 11.0, 0.0));
        starts.Add(("BackRoom-B2", 2, 11.0, 0.0));

        for (int i = 0; i < starts.Count; i++)
        {
            sim.Reset(17 + i);
            var start = starts[i];
            // Pick opposite target (including back rooms for last two cases!)
            int p1Layer = i == 18 ? 2 : i == 19 ? 1 : 0;
            double p1X = p1Layer == 0 ? sim.Spots[(i + 9) % sim.Spots.Length].X : 11.0;
            double p1Y = p1Layer == 0 ? sim.Spots[(i + 9) % sim.Spots.Length].Y : 0.0;

            sim.Player1.Layer = p1Layer; sim.Player1.X = p1X; sim.Player1.Y = p1Y;
            sim.Player2.Layer = start.Layer; sim.Player2.X = start.X; sim.Player2.Y = start.Y;

            bool reached = false;
            for (int t = 0; t < 45 * 60; t++)
            {
                sim.StepFixed(default, computeRenderVisibility: false);
                if (sim.Player2.Layer == sim.Player1.Layer &&
                    Math.Sqrt(Math.Pow(sim.Player2.X - sim.Player1.X, 2) + Math.Pow(sim.Player2.Y - sim.Player1.Y, 2)) <= 3.5 &&
                    Math.Abs(sim.Player2.Y - sim.Player1.Y) <= 1.5)
                {
                    reached = true;
                    break;
                }
            }
            Assert.True(reached, $"Partner failed to reach P1 from {start.Label} to L{p1Layer}({p1X:F1},{p1Y:F1}); ended at L{sim.Player2.Layer}({sim.Player2.X:F1},{sim.Player2.Y:F1})");
        }

        // 2. Stuck behind closed chamber gate for 3 s triggers puff hop!
        sim.Reset(99);
        sim.Player1.Layer = 0; sim.Player1.X = 100.0; sim.Player1.Y = 0.0;
        sim.Player2.Layer = 0; sim.Player2.X = 124.0; sim.Player2.Y = 10.0;
        int puffsBefore = sim.PartnerPuffCount;
        double hopTime = -1;
        for (int t = 0; t < 10 * 60; t++)
        {
            sim.StepFixed(default, false);
            if (sim.PartnerPuffCount > puffsBefore) { hopTime = sim.Time; break; }
        }
        Assert.InRange(hopTime, 2.8, 5.5);

        // 3. Two players: P1 enters Back Room B1 while P2 stays far in Main Villa -> P2 hops into B1 with a puff!
        sim.Reset(101);
        sim.Player1.Layer = 0; sim.Player1.X = sim.Room.BackRooms[0].LeftMainX; sim.Player1.Y = 0.0;
        sim.Player2.Layer = 0; sim.Player2.X = 10.0; sim.Player2.Y = 0.0;
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UpPressed: true, UpHeld: true), default, Player2Active: true), false);
        Assert.Equal(1, sim.Player1.Layer);
        bool p2HoppedToBackRoom = false;
        for (int t = 0; t < 3 * 60; t++)
        {
            sim.StepFixed(new VillaV2FrameInput(default, default, Player2Active: true), false);
            if (sim.Player2.Layer == 1) { p2HoppedToBackRoom = true; break; }
        }
        Assert.True(p2HoppedToBackRoom, "In 2P mode, partner should hop into back room when separated across layers");

        output.WriteLine($"Partner reached P1 from all 18 spots + both back rooms; stuck hop at {hopTime:F2}s; 2P back-room hop verified.");
    }

    [Fact]
    public void ChamberPuzzle_SolvedAloneAndWithTwoPlayers()
    {
        // A. Alone (1P + computer partner)
        {
            var sim = new VillaV2Simulation(seed: 5);
            var ch = sim.Room.Chamber;
            sim.Player1.X = ch.GateX - 0.6; sim.Player1.Y = ch.FloorY;
            sim.Player2.X = 100.0; sim.Player2.Y = sim.Room.UpperFloorY;

            for (int t = 0; t < 20; t++)
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: 1.0), default), false);
            Assert.True(sim.Player1.X < ch.GateX, "Closed chamber gate must block child");

            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), false);
            Assert.True(sim.PartnerPullingLever);

            bool gateOpened = false;
            for (int t = 0; t < 15 * 60; t++)
            {
                sim.StepFixed(default, false);
                if (sim.GateOpen) { gateOpened = true; break; }
            }
            Assert.True(gateOpened, "Computer partner did not open chamber gate via lever");

            for (int t = 0; t < 8 * 60 && !sim.ChamberTrapTaken; t++)
            {
                double goalX = !sim.GateBoltedOpen ? ch.BoltX : ch.TrapPickupX;
                bool use = Math.Abs(sim.Player1.X - goalX) < 1.5 && (t % 8 == 0);
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: Math.Sign(goalX - sim.Player1.X), UsePressed: use), default), false);
            }
            Assert.True(sim.GateBoltedOpen);
            Assert.True(sim.ChamberTrapTaken);
            Assert.Equal(2, sim.TrapsCarried);
        }

        // B. Two players
        {
            var sim = new VillaV2Simulation(seed: 6);
            var ch = sim.Room.Chamber;
            sim.Player1.X = ch.GateX - 1.2; sim.Player1.Y = ch.FloorY;
            sim.Player2.X = ch.LeverX - 1.0; sim.Player2.Y = sim.Room.UpperFloorY;

            bool opened = false;
            for (int t = 0; t < 3 * 60; t++)
            {
                sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(HookPressed: t == 1), Player2Active: true), false);
                if (sim.GateOpen) { opened = true; break; }
            }
            Assert.True(opened);

            for (int t = 0; t < 8 * 60 && !sim.ChamberTrapTaken; t++)
            {
                double goalX = !sim.GateBoltedOpen ? ch.BoltX : ch.TrapPickupX;
                bool use = Math.Abs(sim.Player1.X - goalX) < 1.5 && (t % 8 == 0);
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: Math.Sign(goalX - sim.Player1.X), UsePressed: use), default, Player2Active: true), false);
            }
            Assert.True(sim.GateBoltedOpen);
            Assert.True(sim.ChamberTrapTaken);
            Assert.Equal(2, sim.TrapsCarried);
        }
        output.WriteLine("Villa v2 chamber puzzle passed both solo and 2P.");
    }

    [Fact]
    public void Test1_DoNothingBot_200Rounds_NeverWins()
    {
        int wins = 0;
        double worstSignGap = 0;
        for (int seed = 0; seed < Rounds; seed++)
        {
            var sim = new VillaV2Simulation(seed: 1000 + seed);
            for (int t = 0; t < 180 * 60 && sim.Outcome == VillaRoundOutcome.InProgress; t++)
                sim.StepFixed(default, computeRenderVisibility: false);

            if (sim.Outcome == VillaRoundOutcome.Won) wins++;
            if (sim.MaxSignGapSec > worstSignGap) worstSignGap = sim.MaxSignGapSec;
        }
        output.WriteLine($"v2 Do-nothing bot ({Rounds} rounds): wins={wins}/{Rounds}, maxSignGap={worstSignGap:F2}s");
        Assert.Equal(0, wins);
        Assert.True(worstSignGap <= 15.0, $"Max sign gap exceeded 15 s: {worstSignGap:F2} s");
    }

    [Fact]
    public void Test2To6_FixedRandomAndInstrumentBots_200RoundsEach_AndShortcutAdvantage()
    {
        double worstGap = 0;

        // 1. Fixed trap (Spot 7) + beam everywhere
        int fixedWins = 0;
        for (int seed = 0; seed < Rounds; seed++)
        {
            var sim = new VillaV2Simulation(seed: 2000 + seed);
            RunBlindBeamBot(sim, fixedSpotId: 7);
            if (sim.Outcome == VillaRoundOutcome.Won) fixedWins++;
            if (sim.MaxSignGapSec > worstGap) worstGap = sim.MaxSignGapSec;
        }

        // 2. Random trap + beam everywhere
        int randomWins = 0;
        for (int seed = 0; seed < Rounds; seed++)
        {
            var sim = new VillaV2Simulation(seed: 3000 + seed);
            int randSpot = (seed * 7 + 3) % sim.Spots.Length;
            RunBlindBeamBot(sim, fixedSpotId: randSpot);
            if (sim.Outcome == VillaRoundOutcome.Won) randomWins++;
            if (sim.MaxSignGapSec > worstGap) worstGap = sim.MaxSignGapSec;
        }

        // 3. Instrument-only smart bot WITH secret passages and trapdoor (STRICTLY VillaV2SensorView!)
        var withShortcuts = RunSmartSuite(allowSecretShortcuts: true, ref worstGap);

        // 4. Exact same instrument-only smart bot WITHOUT secret passages and trapdoor (same 200 seeds!)
        var noShortcuts = RunSmartSuite(allowSecretShortcuts: false, ref worstGap);

        double fixedPct = 100.0 * fixedWins / Rounds;
        double randomPct = 100.0 * randomWins / Rounds;
        double timeRatio = withShortcuts.AvgCatchSec > 0 ? noShortcuts.AvgCatchSec / withShortcuts.AvgCatchSec : 1.0;

        output.WriteLine($"v2 Fixed-spot + beam everywhere ({Rounds} rounds): {fixedWins}/{Rounds} ({fixedPct:F1}%)");
        output.WriteLine($"v2 Random-spot + beam everywhere ({Rounds} rounds): {randomWins}/{Rounds} ({randomPct:F1}%)");
        output.WriteLine($"v2 Instrument-only WITH shortcuts ({Rounds} rounds): {withShortcuts.Wins}/{Rounds} ({withShortcuts.WinPct:F1}%), avg catch={withShortcuts.AvgCatchSec:F1}s, snap/fright={withShortcuts.SnapPerFrightPct:F1}%, secretUses={withShortcuts.SecretUses}, trapdoorDrops={withShortcuts.TrapdoorDrops}, doorSlams={withShortcuts.DoorSlams}");
        output.WriteLine($"v2 Instrument-only WITHOUT shortcuts ({Rounds} rounds): {noShortcuts.Wins}/{Rounds} ({noShortcuts.WinPct:F1}%), avg catch={noShortcuts.AvgCatchSec:F1}s, snap/fright={noShortcuts.SnapPerFrightPct:F1}%, timeRatio={timeRatio:F2}x");
        output.WriteLine($"v2 Max single trap spot share (with shortcuts): {withShortcuts.MaxSpotCatches}/{withShortcuts.Wins} ({withShortcuts.MaxSpotSharePct:F1}%), catches=[{string.Join(',', withShortcuts.CatchesBySpot)}]");
        output.WriteLine($"v2 Worst sign gap across all 800 rounds: {worstGap:F2}s");

        Assert.True(fixedPct <= 25.0, $"Fixed-spot blind bot won {fixedPct:F1}% (> 25%)");
        Assert.True(randomPct <= 25.0, $"Random-spot blind bot won {randomPct:F1}% (> 25%)");
        Assert.True(withShortcuts.WinPct >= 60.0, $"Instrument-only bot (with shortcuts) won {withShortcuts.WinPct:F1}% (< 60%)");
        Assert.True(withShortcuts.WinPct - randomPct >= 35.0, $"Smart ({withShortcuts.WinPct:F1}%) - Random ({randomPct:F1}%) = {withShortcuts.WinPct - randomPct:F1} pts (< 35 pts)");
        Assert.True(withShortcuts.MaxSpotSharePct <= 25.0, $"Dominant trap spot had {withShortcuts.MaxSpotSharePct:F1}% of catches (> 25%)");
        Assert.True(worstGap <= 15.0, $"Sign gap exceeded 15 s: {worstGap:F2} s");

        // Hard v2 rule: without secret passages and trapdoor, the same bot must win less often OR take at least 15% longer!
        bool shortcutsHelp = (noShortcuts.WinPct < withShortcuts.WinPct) || (noShortcuts.AvgCatchSec >= withShortcuts.AvgCatchSec * 1.15);
        Assert.True(shortcutsHelp,
            $"Secret passages & trapdoor appear decorative: WITH={withShortcuts.WinPct:F1}% ({withShortcuts.AvgCatchSec:F1}s) vs WITHOUT={noShortcuts.WinPct:F1}% ({noShortcuts.AvgCatchSec:F1}s, ratio={timeRatio:F2}x)");
    }

    private readonly record struct SuiteStats(
        int Wins,
        double WinPct,
        double AvgCatchSec,
        double SnapPerFrightPct,
        int MaxSpotCatches,
        double MaxSpotSharePct,
        int[] CatchesBySpot,
        int SecretUses,
        int TrapdoorDrops,
        int DoorSlams);

    private static SuiteStats RunSmartSuite(bool allowSecretShortcuts, ref double worstGap)
    {
        int wins = 0;
        double timeSum = 0;
        var catchesBySpot = new int[18];
        int totalFrights = 0, totalSnaps = 0, secretUses = 0, trapdoorDrops = 0, doorSlams = 0;

        for (int seed = 0; seed < Rounds; seed++)
        {
            var sim = new VillaV2Simulation(seed: 4000 + seed);
            RunInstrumentOnlyBot(sim, allowSecretShortcuts);
            if (sim.Outcome == VillaRoundOutcome.Won)
            {
                wins++;
                timeSum += sim.Time;
                if (sim.LastCatchTrapSpotId >= 0 && sim.LastCatchTrapSpotId < catchesBySpot.Length)
                    catchesBySpot[sim.LastCatchTrapSpotId]++;
            }
            totalFrights += sim.FrightCount;
            totalSnaps += sim.TrapSnapCount;
            secretUses += sim.SecretTraverseCount;
            trapdoorDrops += sim.TrapdoorDropCount;
            doorSlams += sim.DoorSlamCount;
            if (sim.MaxSignGapSec > worstGap) worstGap = sim.MaxSignGapSec;
        }

        double winPct = 100.0 * wins / Rounds;
        double avgSec = wins > 0 ? timeSum / wins : -1;
        int maxSpot = catchesBySpot.Max();
        double maxShare = wins > 0 ? 100.0 * maxSpot / wins : 0;
        double snapPct = totalFrights > 0 ? 100.0 * totalSnaps / totalFrights : 0;
        return new SuiteStats(wins, winPct, avgSec, snapPct, maxSpot, maxShare, catchesBySpot, secretUses, trapdoorDrops, doorSlams);
    }

    // -------------------------------------------------------------------------
    // Bots (STRICTLY using VillaV2SensorView + public geometry — ZERO ghost data!)
    // -------------------------------------------------------------------------

    private static void RunBlindBeamBot(VillaV2Simulation sim, int fixedSpotId)
    {
        var room = sim.Room;
        var trapSpot = sim.Spots[fixedSpotId];
        bool trapPlaced = false;
        int patrolDir = 1;
        int floorFlipTick = 0;

        for (int t = 0; t < MaxRoundTicks && sim.Outcome == VillaRoundOutcome.InProgress; t++)
        {
            var view = sim.GetSensorView();

            if (view.GhostInTugOfWar && view.GhostVisibleNow)
            {
                var p1 = HandleTugOfWar(sim, view, allowSecretShortcuts: false, t);
                sim.StepFixed(new VillaV2FrameInput(p1, default), false);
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
                    bool near = view.PlayerLayer == 0 && Math.Abs(view.PlayerX - trapSpot.X) < 1.3 && Math.Abs(view.PlayerY - trapSpot.Y) < 1.2;
                    var nav = SteerPulse(sim, 0, trapSpot.X, trapSpot.Y, allowSecretShortcuts: false, t);
                    var p1 = near
                        ? new VillaV2PlayerInput(MoveX: 0, UsePressed: !view.IsSettingTrap && (t % 12 == 0))
                        : nav;
                    sim.StepFixed(new VillaV2FrameInput(p1, default), false);
                    continue;
                }
            }

            if (view.PlayerX > room.TotalWidth - 6.0) { patrolDir = -1; floorFlipTick++; }
            else if (view.PlayerX < 6.0) { patrolDir = 1; floorFlipTick++; }
            double patrolFloorY = (floorFlipTick % 2 == 0) ? 0.0 : room.UpperFloorY;
            double goalX = patrolDir > 0 ? room.TotalWidth - 4.0 : 4.0;

            var move = SteerPulse(sim, 0, goalX, patrolFloorY, allowSecretShortcuts: false, t);
            double aimX = view.PlayerX + patrolDir * 12.0;
            double aimY = view.PlayerY + 1.0;
            sim.StepFixed(new VillaV2FrameInput(move with { AimX = aimX, AimY = aimY, HasAim = true, BeamHeld = true }, default), false);
        }
    }

    private static void RunInstrumentOnlyBot(VillaV2Simulation sim, bool allowSecretShortcuts)
    {
        var room = sim.Room;
        var spots = room.Spots;
        var lamps = room.Lamps;

        var scores = new double[spots.Length];
        Array.Fill(scores, 1.0);

        double lastSoundTime = -1.0;
        double listenUntil = 0.0;
        int targetGhostSpot = -1;
        int chosenTrapSpot = -1;
        double approachX = 0;
        int state = 0; // 0=search, 2=pickupOldTrap, 3=setTrap, 4=flankAndFright
        double frightAttemptCooldown = 0;
        double stateTimer = 0;

        for (int t = 0; t < MaxRoundTicks && sim.Outcome == VillaRoundOutcome.InProgress; t++)
        {
            var view = sim.GetSensorView();
            double dt = sim.Settings.FixedDt;
            stateTimer += dt;
            if (frightAttemptCooldown > 0) frightAttemptCooldown -= dt;

            // 1. Tug-of-war!
            if (view.GhostInTugOfWar && view.GhostVisibleNow)
            {
                var p1 = HandleTugOfWar(sim, view, allowSecretShortcuts, t);
                sim.StepFixed(new VillaV2FrameInput(p1, default), false);
                continue;
            }

            // 2. Survive hunt by stepping to nearest lamp (or into a back room).
            if (view.GhostHuntingNow)
            {
                var safeLamp = PickNearestLamp(lamps, view.LitLampIds, view.PlayerX, view.PlayerY);
                double lampFloorY = safeLamp.Floor == 0 ? 0.0 : room.UpperFloorY;
                bool lit = view.LitLampIds.Contains(safeLamp.Id);
                bool atLamp = view.PlayerLayer == 0 && Math.Abs(view.PlayerX - safeLamp.X) < 1.8 && Math.Abs(view.PlayerY - lampFloorY) < 1.5;
                var nav = atLamp
                    ? new VillaV2PlayerInput(MoveX: 0, UsePressed: !lit && (t % 8 == 0))
                    : SteerPulse(sim, 0, safeLamp.X, lampFloorY, allowSecretShortcuts, t);
                sim.StepFixed(new VillaV2FrameInput(nav, default), false);
                state = 0;
                stateTimer = 0;
                continue;
            }

            // If currently sliding a secret wardrobe/bookcase open, hold still for the 1.5 s slide!
            if (view.IsSlidingSecret)
            {
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(InstrumentHeld: true), default), false);
                continue;
            }

            // Soft decay toward uniform
            for (int i = 0; i < spots.Length; i++)
                scores[i] = scores[i] * 0.996 + 0.004;

            var effP1 = sim.GetEffectiveMainPos(sim.Player1);
            var effP2 = sim.GetEffectiveMainPos(sim.Player2);

            // Update belief ONLY from legitimate sensor readings!
            if (view.LastSound.Kind != VillaSignKind.None && view.LastSound.Time > lastSoundTime + 1e-6)
            {
                lastSoundTime = view.LastSound.Time;
                double expectedDist = (1.0 - view.LastSound.Loudness) * 70.0;
                for (int i = 0; i < spots.Length; i++)
                {
                    double sx = spots[i].X, sy = spots[i].Y + 1.0;
                    double dx = sx - effP1.X;
                    bool panOk = Math.Abs(view.LastSound.Pan) < 0.12 || Math.Sign(dx) == Math.Sign(view.LastSound.Pan);
                    double d = Math.Sqrt(dx * dx + (sy - effP1.Y) * (sy - effP1.Y));
                    double distMatch = Math.Abs(d - expectedDist) < 28.0 ? 1.8 : 0.7;
                    scores[i] *= (panOk ? 1.9 : 0.45) * distMatch;
                }
            }

            if (view.ThermometerStep >= 0)
            {
                for (int i = 0; i < spots.Length; i++)
                {
                    int pred = PredictThermoStep(sim.Settings, effP1.X, effP1.Y, spots[i].X, spots[i].Y + 1.15);
                    if (pred == view.ThermometerStep) scores[i] *= 1.45;
                    else if (Math.Abs(pred - view.ThermometerStep) == 1) scores[i] *= 0.85;
                    else scores[i] *= 0.35;
                }
            }

            if (view.EarReady && view.EarReading != EarDirection.None)
            {
                for (int i = 0; i < spots.Length; i++)
                {
                    var predDir = PredictEarDirection(effP2.X, effP2.Y, spots[i].X, spots[i].Y + 1.15);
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

            double maxScore = scores.Max();
            if (maxScore > 1e-9)
                for (int i = 0; i < spots.Length; i++) scores[i] /= maxScore;

            // Opportunistically open secret passages / trapdoor when walking right past them (ONLY when allowSecretShortcuts == true!).
            if (allowSecretShortcuts && view.PlayerLayer == 0 && !view.IsSettingTrap)
            {
                if (!view.TrapdoorOpen && Math.Abs(view.PlayerY - room.Trapdoor.TopY) < 0.7 && Math.Abs(view.PlayerX - room.Trapdoor.X) <= 1.8)
                {
                    sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: t % 4 == 0, InstrumentHeld: true), default), false);
                    continue;
                }
                for (int p = 0; p < room.SecretPassages.Length; p++)
                {
                    if (view.SecretPassageOpened[p]) continue;
                    var sp = room.SecretPassages[p];
                    bool nearSp = (Math.Abs(view.PlayerY - sp.EntryY) < 0.8 && Math.Abs(view.PlayerX - sp.EntryX) <= 2.0) ||
                                  (Math.Abs(view.PlayerY - sp.ExitY) < 0.8 && Math.Abs(view.PlayerX - sp.ExitX) <= 2.0);
                    if (nearSp)
                    {
                        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: t % 4 == 0, InstrumentHeld: true), default), false);
                        goto NextTick;
                    }
                }
            }

            // Pick best candidate spot (break near-ties by closest spot)
            int bestSpot = 0;
            double bestMetric = double.NegativeInfinity;
            for (int i = 0; i < spots.Length; i++)
            {
                double distP = Math.Sqrt(Math.Pow(effP1.X - spots[i].X, 2) + Math.Pow(effP1.Y - spots[i].Y, 2));
                double metric = scores[i] - distP * 0.0008;
                if (metric > bestMetric) { bestMetric = metric; bestSpot = i; }
            }

            // State 0: Search & locate
            if (state == 0)
            {
                if (view.PartnerWaiting && (t % 15 == 0))
                {
                    sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(PartnerTogglePressed: true), default), false);
                    continue;
                }

                if (view.Time < listenUntil)
                {
                    sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: 0, InstrumentHeld: true), default), false);
                    continue;
                }

                var cand = spots[bestSpot];
                double dCand = Math.Sqrt(Math.Pow(effP1.X - cand.X, 2) + Math.Pow(effP1.Y - cand.Y, 2));
                bool earConfirms = !view.EarReady || view.EarReading == EarDirection.Here ||
                                   PredictEarDirection(effP2.X, effP2.Y, cand.X, cand.Y + 1.15) == view.EarReading;

                if (view.PlayerLayer == 0 && dCand <= 6.5 && Math.Abs(view.PlayerY - cand.Y) < 1.2 && view.ThermometerStep == 3 && earConfirms && frightAttemptCooldown <= 0)
                {
                    targetGhostSpot = bestSpot;
                    ChooseTrapPlan(spots, targetGhostSpot, view.PlayerX, out chosenTrapSpot, out approachX);

                    if (view.TrappedSpotIds.Contains(chosenTrapSpot))
                        state = 4;
                    else if (view.TrapsCarried == 0 && view.TrappedSpotIds.Length > 0)
                        state = 2;
                    else
                        state = 3;
                    stateTimer = 0;
                    continue;
                }

                if ((dCand <= 3.5 && view.ThermometerStep < 3 && !view.EarReady) || (stateTimer > 5.0 && !view.EarReady))
                {
                    listenUntil = view.Time + 1.15;
                    stateTimer = 0;
                }

                var nav = SteerPulse(sim, 0, cand.X, cand.Y, allowSecretShortcuts, t);
                sim.StepFixed(new VillaV2FrameInput(nav with { InstrumentHeld = true }, default), false);
                continue;
            }

            // State 2: Pick up old trap
            if (state == 2)
            {
                if (view.TrapsCarried > 0 || view.TrappedSpotIds.Length == 0)
                {
                    state = 3; stateTimer = 0;
                    continue;
                }
                var oldSpot = spots[view.TrappedSpotIds[0]];
                bool near = view.PlayerLayer == 0 && Math.Abs(view.PlayerX - oldSpot.X) < 1.6 && Math.Abs(view.PlayerY - oldSpot.Y) < 1.2;
                var inp = near
                    ? new VillaV2PlayerInput(MoveX: 0, UsePressed: (t % 8 == 0), InstrumentHeld: true)
                    : SteerPulse(sim, 0, oldSpot.X, oldSpot.Y, allowSecretShortcuts, t) with { InstrumentHeld = true };
                sim.StepFixed(new VillaV2FrameInput(inp, default), false);
                if (stateTimer > 18.0) { state = 0; stateTimer = 0; }
                continue;
            }

            // State 3: Walk to chosenTrapSpot and set trap (2 s)
            if (state == 3)
            {
                if (view.TrappedSpotIds.Contains(chosenTrapSpot))
                {
                    state = 4; stateTimer = 0;
                    continue;
                }
                var ts = spots[chosenTrapSpot];
                bool near = view.PlayerLayer == 0 && Math.Abs(view.PlayerX - ts.X) < 1.4 && Math.Abs(view.PlayerY - ts.Y) < 1.2;
                var inp = near
                    ? new VillaV2PlayerInput(MoveX: 0, UsePressed: !view.IsSettingTrap && (t % 10 == 0), InstrumentHeld: true)
                    : SteerPulse(sim, 0, ts.X, ts.Y, allowSecretShortcuts, t) with { InstrumentHeld = true };
                sim.StepFixed(new VillaV2FrameInput(inp, default), false);
                if (stateTimer > 18.0) { state = 0; stateTimer = 0; }
                continue;
            }

            // State 4: Approach targetGhostSpot from the opposite side of chosenTrapSpot, open any closed door blocking the beam, confirm Thermo 3, and shine!
            if (state == 4)
            {
                var gs = spots[targetGhostSpot];
                bool atApproach = view.PlayerLayer == 0 && Math.Abs(view.PlayerX - approachX) < 2.2 && Math.Abs(view.PlayerY - gs.Y) < 1.2;
                if (!atApproach)
                {
                    var nav = SteerPulse(sim, 0, approachX, gs.Y, allowSecretShortcuts, t);
                    sim.StepFixed(new VillaV2FrameInput(nav with { InstrumentHeld = true }, default), false);
                    if (stateTimer > 16.0) { state = 0; stateTimer = 0; }
                    continue;
                }

                // If a closed room door stands directly between us and gs, step up and open it first!
                int blockingDoor = FindClosedDoorBetween(room, view.DoorOpenStates, view.PlayerY, view.PlayerX, gs.X);
                if (blockingDoor >= 0)
                {
                    var bd = room.RoomDoors[blockingDoor];
                    bool nearDoor = Math.Abs(view.PlayerX - bd.X) <= 2.0;
                    var inp = nearDoor
                        ? new VillaV2PlayerInput(UsePressed: t % 4 == 0, InstrumentHeld: true)
                        : SteerPulse(sim, 0, bd.X, bd.Y, allowSecretShortcuts, t) with { InstrumentHeld = true };
                    sim.StepFixed(new VillaV2FrameInput(inp, default), false);
                    continue;
                }

                if (view.ThermometerStep >= 0 && view.ThermometerStep < 3)
                {
                    state = 0; stateTimer = 0;
                    listenUntil = view.Time + 1.1;
                    continue;
                }

                var shine = new VillaV2PlayerInput(
                    MoveX: 0.0,
                    AimX: gs.X,
                    AimY: gs.Y + 1.15,
                    HasAim: true,
                    BeamHeld: true,
                    InstrumentHeld: true);
                sim.StepFixed(new VillaV2FrameInput(shine, default), false);

                if (view.GhostVisibleNow || stateTimer > 16.0)
                {
                    frightAttemptCooldown = 1.5;
                    state = 0; stateTimer = 0;
                    listenUntil = view.Time + 1.1;
                }
            }

            NextTick:;
        }
    }

    private static int FindClosedDoorBetween(VillaV2RoomData room, bool[] doorOpen, double y, double x1, double x2)
    {
        double lo = Math.Min(x1, x2), hi = Math.Max(x1, x2);
        for (int i = 0; i < room.RoomDoors.Length; i++)
        {
            if (doorOpen[i]) continue;
            var d = room.RoomDoors[i];
            if (Math.Abs(d.Y - y) < 1.2 && d.X > lo && d.X < hi) return i;
        }
        return -1;
    }

    private static VillaV2PlayerInput SteerPulse(VillaV2Simulation sim, int targetLayer, double tx, double ty, bool allowSecretShortcuts, int tick)
    {
        var inp = sim.SteerChildTo(sim.Player1, targetLayer, tx, ty, allowSecretShortcuts, sim.Settings.FixedDt, out _, out _, out _);
        if (tick % 2 == 1)
            inp = inp with { UpPressed = false, DownPressed = false, UsePressed = false };
        return inp;
    }

    private static void ChooseTrapPlan(VillaSpotData[] spots, int ghostSpotId, double playerX, out int trapSpotId, out double approachX)
    {
        var g = spots[ghostSpotId];
        var horizNeighbors = g.Neighbors.Where(n => spots[n].Floor == g.Floor).ToArray();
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
    }

    private static VillaV2PlayerInput HandleTugOfWar(VillaV2Simulation sim, VillaV2SensorView view, bool allowSecretShortcuts, int tick)
    {
        double gx = view.VisibleGhostX;
        double gy = view.VisibleGhostY;
        double targetFloorY = gy > 4.0 ? sim.Room.UpperFloorY : 0.0;
        double dist = Math.Sqrt(Math.Pow(view.PlayerX - gx, 2) + Math.Pow(view.PlayerY - gy, 2));

        // Open any closed door blocking the beam during tug-of-war!
        int bd = view.PlayerLayer == 0 ? FindClosedDoorBetween(sim.Room, view.DoorOpenStates, view.PlayerY, view.PlayerX, gx) : -1;
        if (bd >= 0)
        {
            var d = sim.Room.RoomDoors[bd];
            if (Math.Abs(view.PlayerX - d.X) <= 2.0)
                return new VillaV2PlayerInput(UsePressed: tick % 4 == 0, AimX: gx, AimY: gy, HasAim: true, BeamHeld: true);
            var navD = SteerPulse(sim, 0, d.X, d.Y, allowSecretShortcuts, tick);
            return navD with { AimX = gx, AimY = gy, HasAim = true, BeamHeld = true };
        }

        if (view.PlayerLayer != 0 || Math.Abs(view.PlayerY - targetFloorY) > 1.5 || dist > 11.0)
        {
            double standX = Math.Clamp(gx + (view.PlayerX <= gx ? -6.5 : 6.5), 2.0, sim.Room.TotalWidth - 2.0);
            var nav = SteerPulse(sim, 0, standX, targetFloorY, allowSecretShortcuts, tick);
            return nav with { AimX = gx, AimY = gy, HasAim = true, BeamHeld = true };
        }

        double mv = view.TugLungeState == 2 ? -view.TugLungeDir : 0.0;
        if (Math.Abs(view.PlayerX - gx) > 10.5) mv = Math.Sign(gx - view.PlayerX);
        return new VillaV2PlayerInput(MoveX: mv, AimX: gx, AimY: gy, HasAim: true, BeamHeld: true);
    }

    private static VillaLampData PickNearestLamp(VillaLampData[] lamps, int[] litIds, double px, double py)
    {
        VillaLampData best = lamps[0];
        double bestScore = double.MaxValue;
        foreach (var l in lamps)
        {
            // Skip High Lamp 1 (on trunk) as panic shelter if another lamp is near
            double ly = l.Floor == 0 ? 0.0 : 6.5;
            double d = Math.Abs(l.X - px) + Math.Abs(ly - py) * 2.5 + (l.Id == 1 ? 15.0 : 0.0);
            if (!litIds.Contains(l.Id)) d += 8.0;
            if (d < bestScore) { bestScore = d; best = l; }
        }
        return best;
    }

    private static int PredictThermoStep(VillaV2Settings s, double px, double py, double sx, double sy)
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
