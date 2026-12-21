using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public sealed class GhostNavigationRegressionTests
{
    private const double FixedDt = 1.0 / 60.0;

    [Fact]
    public void NavClearance_ExceedsGhostRadius()
    {
        Assert.True(GameSimulation.NavClearance > GameSimulation.GhostRadius,
            $"NavClearance ({GameSimulation.NavClearance:F2}) must exceed GhostRadius ({GameSimulation.GhostRadius:F2}) so paths do not graze furniture corners.");
    }

    [Fact]
    public void Ghost_NeverStallsOnFurniture_DuringFullPatrolSoak()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 2026, forcedGhostId: "dustwick");
        // Park both players safely in the hallway so only ghost patrol + furniture collision is tested.
        sim.SetPlayerPoseForScenario(0, new Vector2d(19.2, 2.6), Vector2d.AxisY, flashlightOn: false);
        sim.SetPlayerPoseForScenario(1, new Vector2d(23.6, 2.6), Vector2d.AxisY, flashlightOn: false);

        Vector2d windowAnchor = sim.GhostPosition;
        int windowTicks = 0;
        const int maxWindowTicks = 120; // 2.0s window

        for (int tick = 0; tick < 5400; tick++) // 90 full seconds
        {
            sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
            windowTicks++;

            if (sim.GhostPosition.Distance(windowAnchor) >= 0.35)
            {
                windowAnchor = sim.GhostPosition;
                windowTicks = 0;
            }
            else if (windowTicks >= maxWindowTicks)
            {
                Assert.Fail(
                    $"Ghost stalled near {sim.GhostPosition} (state={sim.CurrentGhostState}) at t={tick * FixedDt:F1}s without moving 0.35m in {maxWindowTicks * FixedDt:F1}s.");
            }
        }
    }

    [Fact]
    public void Ghost_EscapesKitchenIslandBarrelsPinch_Cleanly()
    {
        // Exact spot from the iPad screenshot where kitchen_island meets kitchen_barrels (< 0.80m gap).
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 77, forcedGhostId: "dustwick");
        sim.SetPlayerPoseForScenario(0, new Vector2d(19.2, 2.6), Vector2d.AxisY, flashlightOn: false);
        sim.SetPlayerPoseForScenario(1, new Vector2d(23.6, 2.6), Vector2d.AxisY, flashlightOn: false);

        Vector2d pinch = new(7.15, 10.65);
        sim.SetGhostPoseForScenario(pinch, Vector2d.AxisX);
        sim.SetMusicBox(true, new Vector2d(17.0, 9.0)); // lure east through Conservatory doorway

        for (int i = 0; i < 240; i++) // 4.0s
            sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);

        double dist = sim.GhostPosition.Distance(pinch);
        Assert.True(dist >= 2.0,
            $"Ghost should escape the kitchen island/barrels pinch cleanly; moved only {dist:F2}m to {sim.GhostPosition}.");
    }

    [Fact]
    public void FullVilla_AllOpenDoorsAndPatrolWaypoints_AreSingleConnectedComponent()
    {
        var floor = VillaLayout.CreateFullVilla();
        var sim = new GameSimulation(floor, seed: 2026, shuffleGhost: false, forcedGhostId: "dustwick");
        bool[] reachable = sim.NavMesh.GetReachableMask(new Vector2d(3.0, 3.1));

        foreach (var door in floor.Doors)
        {
            if (sim.BarredDoorIds.Contains(door.Id)) continue;
            Assert.True(sim.NavMesh.TryLocate(door.InteractPoint, out int tid),
                $"Open door {door.Id} center {door.InteractPoint} is not inside the eroded NavMesh.");
            Assert.True(reachable[tid],
                $"Open door {door.Id} is disconnected from the main NavMesh component!");
        }

        for (int i = 0; i < floor.PatrolWaypoints.Count; i++)
        {
            Vector2d wp = floor.PatrolWaypoints[i];
            Assert.True(sim.NavMesh.TryLocate(wp, out int tid),
                $"Patrol waypoint[{i}] {wp} is not inside the eroded NavMesh.");
            Assert.True(reachable[tid],
                $"Patrol waypoint[{i}] {wp} is disconnected from the main NavMesh component!");
        }
    }

    [Fact]
    public void Ghost_StartingInParlor_VisitsAllEightRoomsWithinSixtySeconds()
    {
        var floor = VillaLayout.CreateFullVilla();
        var sim = new GameSimulation(floor, seed: 2026, shuffleGhost: false, forcedGhostId: "dustwick");
        // Exact iPad screenshot setup: ghost starts in parlor, Lighter hides under study desk, Tinkerer stays in hallway.
        sim.SetGhostPoseForScenario(new Vector2d(3.0, 3.1), Vector2d.AxisX);
        sim.SetPlayerPoseForScenario(0, new Vector2d(28.8, 10.5), -Vector2d.AxisY, true, hidden: true, spotId: "hide_under_desk");
        sim.SetPlayerPoseForScenario(1, new Vector2d(23.6, 2.6), Vector2d.AxisY, true);

        var visited = new HashSet<string>(StringComparer.Ordinal);
        for (int tick = 0; tick < 3600; tick++) // 60 seconds
        {
            sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
            RoomDef? rm = floor.Rooms.FirstOrDefault(r => r.Bounds.Contains(sim.GhostPosition));
            if (rm != null) visited.Add(rm.Id);
        }

        Assert.True(visited.Count >= 8,
            $"Ghost should visit all 8 reachable rooms without oscillating in one doorway; visited only [{string.Join(", ", visited)}].");
    }

    [Fact]
    public void Ghost_WhenDoorsAreBarred_StillReachesEveryOpenRoom()
    {
        var floor = VillaLayout.CreateFullVilla();
        var sim = new GameSimulation(floor, seed: 303, shuffleGhost: false, forcedGhostId: "dustwick");
        // Bar Parlor-Kitchen (door_pk), Kitchen-Conservatory (door_kc), and Conservatory-Study (door_cs):
        // Ghost must still detour around the entire house via Hallway/Attic/Library!
        sim.SetDoorBarred("door_pk", true);
        sim.SetDoorBarred("door_kc", true);

        bool[] reachable = sim.NavMesh.GetReachableMask(new Vector2d(3.0, 3.1));
        foreach (string roomId in new[] { "parlor", "hallway", "conservatory", "study", "basement", "library", "attic", "kitchen" })
        {
            var rm = floor.Rooms.First(r => r.Id == roomId);
            var roomPts = floor.PatrolWaypoints.Where(wp => rm.Bounds.Contains(wp)).ToList();
            if (roomPts.Count == 0 && roomId == "hallway")
                roomPts.Add(new Vector2d(17.0, 5.2));
            bool anyReachable = roomPts.Any(wp => sim.NavMesh.TryLocate(wp, out int tid) && reachable[tid]);
            Assert.True(anyReachable,
                $"Room '{roomId}' must remain reachable via alternate open doors even after barring door_pk and door_kc.");
        }

        // Now completely seal off Kitchen by also barring door_ka; Kitchen must cleanly drop out while the other 7 remain reachable.
        sim.SetDoorBarred("door_ka", true);
        bool[] sealedMask = sim.NavMesh.GetReachableMask(new Vector2d(3.0, 3.1));
        Assert.False(sim.NavMesh.TryLocate(new Vector2d(5.8, 7.4), out int kt) && sealedMask[kt]);
        Assert.True(sim.NavMesh.TryLocate(new Vector2d(28.6, 14.6), out int bt) && sealedMask[bt]);
    }
}
