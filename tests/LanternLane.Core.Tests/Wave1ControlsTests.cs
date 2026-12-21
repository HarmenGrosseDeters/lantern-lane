using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public class Wave1ControlsTests
{
    [Fact]
    public void TrapPressed_BesideBarrableDoor_PlacesAndPicksUpWithoutTogglingDoor()
    {
        var floor = VillaLayout.CreateFullVilla();
        var sim = new GameSimulation(floor, seed: 42, shuffleGhost: false, forcedGhostId: "dustwick");
        var door = floor.Doors.First(d => d.Id == "door_hp");
        Assert.False(sim.BuildSnapshot(false).BarredDoorIds.Contains(door.Id));

        // Position Tinkerer right beside the barrable Hall-Parlor door (outside SafeZone).
        var pos = new Vector2d(door.InteractPoint.x - 0.5, door.InteractPoint.y);
        sim.SetPlayerPoseForScenario(1, pos, -Vector2d.AxisX, flashlightOn: true);

        var trapPress = new PlayerInput(Vector2d.Zero, Vector2d.Zero, false, false, TrapPressed: true);
        sim.Step(1.0 / 60.0, PlayerInput.Empty, trapPress);

        var snap1 = sim.BuildSnapshot(false);
        Assert.Equal(TrapState.Armed, snap1.Trap.State);
        Assert.False(snap1.BarredDoorIds.Contains(door.Id));

        // Pick it back up with the same dedicated button without barring the door.
        sim.Step(1.0 / 60.0, PlayerInput.Empty, trapPress);
        var snap2 = sim.BuildSnapshot(false);
        Assert.Equal(TrapState.Carried, snap2.Trap.State);
        Assert.False(snap2.BarredDoorIds.Contains(door.Id));
    }

    [Fact]
    public void TrapPressed_InSafeZoneOrFarFromArmedTrap_IsRejected()
    {
        var floor = VillaLayout.CreateFullVilla();
        var sim = new GameSimulation(floor, seed: 43, shuffleGhost: false, forcedGhostId: "dustwick");
        var safeCenter = floor.SafeZone.Center;
        sim.SetPlayerPoseForScenario(1, safeCenter, Vector2d.AxisY, flashlightOn: true);

        var trapPress = new PlayerInput(Vector2d.Zero, Vector2d.Zero, false, false, TrapPressed: true);
        sim.Step(1.0 / 60.0, PlayerInput.Empty, trapPress);
        Assert.Equal(TrapState.Carried, sim.BuildSnapshot(false).Trap.State);

        // Arm a trap in the Study, then try picking it up remotely from the SafeZone.
        sim.PlaceTrap(new Vector2d(27.0, 9.0));
        sim.Step(1.0 / 60.0, PlayerInput.Empty, trapPress);
        Assert.Equal(TrapState.Armed, sim.BuildSnapshot(false).Trap.State);
    }
}
