using LanternLane.Hunt.Core;
using Xunit;

namespace LanternLane.Hunt.Core.Tests;

public sealed class ManorTapTests
{
    private static void Run(ManorSimulation sim, TapPilot pilot, double seconds = 12.0)
    {
        for (int i = 0; i < seconds * 60; i++)
        {
            var p1 = pilot.Step(sim, sim.Player1, sim.Settings.FixedDt);
            sim.StepFixed(new VillaV2FrameInput(p1, default), computeRenderVisibility: false);
        }
    }

    private static void Put(ManorSimulation sim, int room, double x)
    {
        var c = sim.Player1;
        (c.RoomId, c.PrevRoomId, c.X, c.PrevX, c.Y, c.Vx, c.Vy, c.PortalCooldown, c.Grounded) = (room, room, x, x, 0, 0, 0, 0, true);
    }

    private static void TapAt(ManorSimulation sim, TapPilot pilot, double x, double y)
    {
        pilot.Press(x, y);
        pilot.Release(sim, sim.Player1);
    }

    private static void TapDoor(ManorSimulation sim, TapPilot pilot, ManorLinkState link)
    {
        var box = DoorPlaces.Opening(sim.Layout, link, sim.Player1.RoomId);
        // the food lifts share one shaft: its upper half goes up, its lower half down
        bool up = sim.Rooms[link.OtherRoom(sim.Player1.RoomId)].FloorLevel > sim.Rooms[sim.Player1.RoomId].FloorLevel;
        double y = link.Kind == "Dumbwaiter" ? (up ? box.Top - 0.3 : box.Bottom + 0.3) : (box.Bottom + box.Top) * 0.5;
        TapAt(sim, pilot, (box.Left + box.Right) * 0.5, y);
    }

    /// <summary>Harmen's finding: a tap near a door, but not on it, led into the next room.</summary>
    [Fact]
    public void ATapBesideADoorOrOnTheFloor_NeverLeavesTheRoom_EvenTwice()
    {
        var probe = new ManorSimulation(seed: 19, nightNumber: 6);
        int tried = 0;
        foreach (var link in probe.Links)
            foreach (int from in new[] { link.RoomA, link.RoomB })
            {
                if (!probe.IsRoomOpenThisNight(link.RoomA) || !probe.IsRoomOpenThisNight(link.RoomB)) continue;
                double ex = link.EndpointX(from);
                // on the floor in front of it (not the hatch, which is the floor), and high up beside it
                foreach (var (x, y) in new[] { (ex, -0.9), (ex + 0.3, -1.2), (ex, 13.0), (Math.Clamp(ex, 3.0, 25.0), -0.7) })
                {
                    if (probe.Links.Any(l => l.ConnectsRoom(from) && DoorPlaces.Holds(probe.Layout, l, from, x, y))) continue;
                    var sim = new ManorSimulation(seed: 19, nightNumber: 6);
                    Put(sim, from, ex > 14.0 ? ex - 5.0 : ex + 5.0);
                    var pilot = new TapPilot();
                    for (int i = 0; i < 2; i++)
                    {
                        TapAt(sim, pilot, x, y);
                        Run(sim, pilot, 5.0);
                    }
                    Assert.True(sim.Player1.RoomId == from, $"{link.Kind} {link.Id} seen from {from}: a tap at {x:F1}/{y:F1} left the room");
                    tried++;
                }
            }
        Assert.True(tried >= 90, $"{tried}");
    }

    [Fact]
    public void NoWayOut_ReachesDownIntoTheFloor_ExceptTheHatch()
    {
        var sim = new ManorSimulation(seed: 22, nightNumber: 6);
        foreach (var link in sim.Links)
            foreach (int room in new[] { link.RoomA, link.RoomB })
            {
                if (link.Kind == "Trapdoor" && room == link.RoomA) continue;
                for (double x = 0; x <= sim.Layout.RoomWidth; x += 0.25)
                    Assert.False(DoorPlaces.Holds(sim.Layout, link, room, x, -0.05), $"{link.Kind} {link.Id} in room {room} at x={x}");
            }
    }

    [Fact]
    public void ALampLitByThePartner_DoesNotSendTheChildThroughTheStairsBesideIt()
    {
        var probe = new ManorSimulation(seed: 23, nightNumber: 6);
        foreach (var lamp in probe.Lamps)
        {
            if (!probe.IsRoomOpenThisNight(lamp.RoomId) || lamp.RoomId == probe.Layout.BelfryGiftRoomId) continue;
            var sim = new ManorSimulation(seed: 23, nightNumber: 6);
            sim.Lamps[lamp.Id].Lit = false;
            Put(sim, lamp.RoomId, Math.Clamp(lamp.X + (lamp.X > 14 ? -6.0 : 6.0), 2.0, 26.0));
            var pilot = new TapPilot();
            TapAt(sim, pilot, lamp.X, lamp.Y);
            sim.Lamps[lamp.Id].Lit = true;
            Run(sim, pilot, 4.0);
            Assert.True(sim.Player1.RoomId == lamp.RoomId, $"lamp {lamp.Id}: the child went to room {sim.Player1.RoomId}");
        }
    }

    [Fact]
    public void OneTapWalksToTheDoorAndWaits_TheSecondGoesThrough_HoweverLate()
    {
        var sim = new ManorSimulation(seed: 20, nightNumber: 1);
        var door = sim.Links.First(l => l.Kind == "SideDoor" && sim.IsRoomOpenThisNight(l.RoomA) && sim.IsRoomOpenThisNight(l.RoomB));
        sim.Links[door.Id].IsOpen = true; // the worst case: walking into it goes through
        Put(sim, door.RoomA, door.XA > 14 ? door.XA - 6 : door.XA + 6);
        var pilot = new TapPilot();
        TapDoor(sim, pilot, door);
        Run(sim, pilot, 20.0);
        Assert.Equal(door.RoomA, sim.Player1.RoomId);
        Assert.InRange(Math.Abs(sim.Player1.X - door.XA), 0.0, 1.0);
        Assert.Equal((door.RoomA, door.Id, true), pilot.Door);
        TapDoor(sim, pilot, door);
        Run(sim, pilot, 3.0);
        Assert.Equal(door.RoomB, sim.Player1.RoomId);
        Assert.Null(pilot.Door);
    }

    [Fact]
    public void ADoubleTapGoesStraightThrough_AndATapElsewhereForgetsTheDoor()
    {
        var sim = new ManorSimulation(seed: 21, nightNumber: 1);
        var door = sim.Links.First(l => l.Kind == "SideDoor" && sim.IsRoomOpenThisNight(l.RoomA) && sim.IsRoomOpenThisNight(l.RoomB));
        double from = door.XA > 14 ? door.XA - 6 : door.XA + 6;
        Put(sim, door.RoomA, from);
        var pilot = new TapPilot();
        TapDoor(sim, pilot, door);
        TapAt(sim, pilot, 14.0, -0.8);
        Assert.Null(pilot.Door);
        TapDoor(sim, pilot, door);
        Assert.True(pilot.Door!.Value.Waiting);
        Run(sim, pilot, 5.0);
        TapAt(sim, pilot, 14.0, -0.8);
        TapDoor(sim, pilot, door);
        Run(sim, pilot, 8.0);
        Assert.Equal(door.RoomA, sim.Player1.RoomId);

        Put(sim, door.RoomA, from);
        pilot.Reset();
        TapDoor(sim, pilot, door);
        TapDoor(sim, pilot, door);
        Run(sim, pilot, 4.0);
        Assert.Equal(door.RoomB, sim.Player1.RoomId);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public void EveryDoorAndStair_IsWalkedThrough_ByTappingIt(int night)
    {
        var probe = new ManorSimulation(seed: 40 + night, nightNumber: night);
        int tried = 0;
        foreach (var link in probe.Links)
            foreach (int from in new[] { link.RoomA, link.RoomB })
            {
                if (!probe.IsRoomOpenThisNight(link.RoomA) || !probe.IsRoomOpenThisNight(link.RoomB) || link.Kind == "BelfryGate") continue;
                var sim = new ManorSimulation(seed: 40 + night, nightNumber: night);
                var real = sim.Links[link.Id];
                if (!real.IsUnlocked) continue;
                if (link.Kind == "Trapdoor" && !real.IsOpen && from != real.RoomA) continue; // opens from above only
                int to = real.OtherRoom(from);
                double ex = real.EndpointX(from);
                Put(sim, from, ex > 14.0 ? ex - 6.0 : ex + 6.0);
                var pilot = new TapPilot();
                // two taps; a closed secret or trapdoor: walk there, a tap opens it, a tap goes
                for (int tap = 0; tap < 3 && sim.Player1.RoomId == from; tap++)
                {
                    TapDoor(sim, pilot, real);
                    Run(sim, pilot, 6.0);
                }
                Assert.True(sim.Player1.RoomId == to, $"night {night}: {link.Kind} {from} -> {to} at x={ex}: child in room {sim.Player1.RoomId} at {sim.Player1.X:F1}");
                tried++;
            }
        Assert.True(tried >= 4);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    public void EveryLamp_IsLit_ByTappingIt(int night)
    {
        var probe = new ManorSimulation(seed: 70 + night, nightNumber: night);
        foreach (var lamp in probe.Lamps)
        {
            // the belfry lamp hangs beside the gift: a tap means the gift (the ghost never enters the belfry)
            if (!probe.IsRoomOpenThisNight(lamp.RoomId) || lamp.RoomId == probe.Layout.BelfryGiftRoomId) continue;
            foreach (double side in new[] { -5.0, 5.0 })
            {
                var sim = new ManorSimulation(seed: 70 + night, nightNumber: night);
                sim.Lamps[lamp.Id].Lit = false;
                Put(sim, lamp.RoomId, Math.Clamp(lamp.X + side, 2.0, 26.0));
                var pilot = new TapPilot();
                TapAt(sim, pilot, lamp.X, lamp.Y);
                Run(sim, pilot, 4.0);
                Assert.True(sim.Lamps[lamp.Id].Lit, $"lamp {lamp.Id} in room {lamp.RoomId} at x={lamp.X}, coming from {side}");
            }
        }
    }

    [Fact]
    public void TrapSymbol_SetsTheTrap_AndTappingTheTrap_PicksItUp()
    {
        var sim = new ManorSimulation(seed: 11, nightNumber: 1);
        var spot = sim.Spots.First(s => sim.IsRoomOpenThisNight(s.RoomId));
        Put(sim, spot.RoomId, Math.Clamp(spot.X + 4.0, 2.0, 26.0));
        var pilot = new TapPilot();
        pilot.TrapSymbol(sim, sim.Player1);
        Run(sim, pilot, 4.0);
        var placed = Assert.Single(sim.Spots, s => s.HasTrap);
        Assert.Equal(spot.RoomId, placed.RoomId);

        Put(sim, spot.RoomId, Math.Clamp(placed.X - 5.0, 2.0, 26.0));
        TapAt(sim, pilot, placed.X, 0.5);
        Run(sim, pilot, 4.0);
        Assert.DoesNotContain(sim.Spots, s => s.HasTrap);
    }

    [Fact]
    public void Star_Floor_HousePlan_AndEar()
    {
        var sim = new ManorSimulation(seed: 12, nightNumber: 1);
        var pilot = new TapPilot();
        int room = sim.Player1.RoomId;
        var here = sim.Rooms[room];
        TapAt(sim, pilot, here.StarX, here.StarY);
        Run(sim, pilot, 8.0);
        Assert.True(sim.CollectedStars[room]);

        TapAt(sim, pilot, 9.0, 0.3);
        Run(sim, pilot, 8.0);
        Assert.InRange(sim.Player1.X, 8.4, 9.6);
        Assert.Null(pilot.Goal);

        foreach (var target in sim.Rooms.Where(r => sim.IsRoomOpenThisNight(r.Id) && r.Id != sim.Layout.BelfryGiftRoomId))
        {
            pilot.GoTo(sim, target.Id, 10.0);
            Run(sim, pilot, 25.0);
            Assert.True(sim.Player1.RoomId == target.Id, $"plan: room {target.Id}, child in {sim.Player1.RoomId}");
        }

        pilot.EarSymbol();
        Run(sim, pilot, 1.0);
        Assert.True(sim.Player1.InstrumentHeld);
        TapAt(sim, pilot, 12.0, 0.3);
        Run(sim, pilot, 0.2);
        Assert.False(sim.Player1.InstrumentHeld);
    }

    [Fact]
    public void HoldingTheFinger_Shines_AndTheFigureStands()
    {
        var sim = new ManorSimulation(seed: 13, nightNumber: 1);
        var pilot = new TapPilot();
        TapAt(sim, pilot, 22.0, 0.3);
        Run(sim, pilot, 0.3);
        double x = sim.Player1.X;
        pilot.Press(3.0, 2.0);
        Run(sim, pilot, 1.0);
        Assert.True(sim.Player1.BeamHeld);
        Assert.Equal(0.0, sim.Player1.Vx);
        Assert.True(Math.Abs(sim.Player1.X - x) < 2.0, $"from {x:F1} to {sim.Player1.X:F1}");
        Assert.True(Math.Cos(sim.Player1.AimAngleRad) < 0); // at the finger, to the left
        pilot.Release(sim, sim.Player1);
        Run(sim, pilot, 1.0);
        Assert.False(sim.Player1.BeamHeld);
        Assert.Null(pilot.Goal); // the end of a long press is not a tap
    }

    /// <summary>The hint bot with the slow hand of a tapping child: every night stays winnable, and the gentler rope matters.</summary>
    [Fact]
    public void TappingChild_CatchesTheGhost_InEveryNight()
    {
        for (int night = 1; night <= 6; night++)
        {
            const int rounds = 30;
            int won = 0;
            for (int i = 0; i < rounds; i++)
            {
                var sim = new ManorSimulation(seed: 7000 + night * 1000 + i, nightNumber: night) { GentleRope = true };
                if (ManorTests.RunHintBotRound(sim, 420, hands: new PracticeChild(taps: true, reactionSec: 1.5, seed: i))) won++;
            }
            Assert.True(won >= rounds * 8 / 10, $"night {night}: {won}/{rounds}");
        }
    }

    [Fact]
    public void APlacedTrap_DoesNotTakeTheTapMeantForTheDoorBesideIt()
    {
        var sim = new ManorSimulation(seed: 15, nightNumber: 5);
        var spot = sim.Spots[22]; // beside the dumbwaiter of the clock loft
        var lift = sim.Links[17];
        spot.HasTrap = true;
        Put(sim, spot.RoomId, 9.0);
        var pilot = new TapPilot();
        TapDoor(sim, pilot, lift);
        TapDoor(sim, pilot, lift);
        Run(sim, pilot, 6.0);
        Assert.NotEqual(spot.RoomId, sim.Player1.RoomId);
        Assert.True(spot.HasTrap);
    }

    [Fact]
    public void TheHousePlanRoute_OpensASideDoorOnce_EvenOnADelayedPicture()
    {
        var sim = new ManorSimulation(seed: 16, nightNumber: 1);
        var door = sim.Links.First(l => l.Kind == "SideDoor" && sim.IsRoomOpenThisNight(l.RoomA) && sim.IsRoomOpenThisNight(l.RoomB));
        Put(sim, door.RoomA, door.XA > 14 ? door.XA - 5 : door.XA + 5);
        var pilot = new TapPilot();
        pilot.GoTo(sim, door.RoomB, 14.0);
        for (int i = 0; i < 600 && sim.Player1.RoomId == door.RoomA; i++)
        {
            var p1 = pilot.Step(sim, sim.Player1, sim.Settings.FixedDt);
            Assert.False(p1.UsePressed); // "use" toggles a door, and the other PC would send it several times
            sim.StepFixed(new VillaV2FrameInput(p1, default), computeRenderVisibility: false);
        }
        Assert.Equal(door.RoomB, sim.Player1.RoomId);
    }

    [Fact]
    public void Texts_NameKeysOrTheFinger_AsThisScreenPlays()
    {
        var sim = new ManorSimulation(seed: 17, nightNumber: 1);
        Assert.Contains("[Rechtsklick]", sim.GetGoalLineDe());
        sim.TapWords = true;
        Assert.DoesNotContain("[", sim.GetGoalLineDe());
        var guest = new ManorSimulation(seed: 18, nightNumber: 1);
        var m = new MemoryStream();
        Put(sim, sim.Player1.RoomId, 1.5);
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(TrapPressed: true), default), computeRenderVisibility: false);
        sim.SyncState(new NetSync(new BinaryWriter(m)));
        m.Position = 0;
        guest.SyncState(new NetSync(new BinaryReader(m)));
        Assert.Contains("[T]", guest.LastFeedbackDe); // sent with both wordings
        Assert.DoesNotContain('\u001f', guest.LastFeedbackDe);
    }
}
