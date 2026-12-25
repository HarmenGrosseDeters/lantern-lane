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
                bool up = sim.Rooms[to].FloorLevel > sim.Rooms[from].FloorLevel;
                // a closed secret or trapdoor takes one tap to open and a second one to go
                for (int tap = 0; tap < 2 && sim.Player1.RoomId == from; tap++)
                {
                    TapAt(sim, pilot, ex, up ? 4.0 : 1.0);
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
            // the belfry lamp hangs beside the gift: "use" means the gift there, with the keys too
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
                var sim = new ManorSimulation(seed: 7000 + night * 1000 + i, nightNumber: night) { TapPlay = true };
                if (ManorTests.RunHintBotRound(sim, 420, hands: new PracticeChild(taps: true, reactionSec: 1.5, seed: i))) won++;
            }
            Assert.True(won >= rounds * 8 / 10, $"night {night}: {won}/{rounds}");
        }
    }
}
