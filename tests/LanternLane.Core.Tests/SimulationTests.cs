using g3;
using LanternLane.Core.Geometry;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public class SimulationTests
{
    [Fact]
    public void FlourField_EmitsDirectionalFootprintsOnlyInsidePatch()
    {
        var patch = GeometryHelpers.CreateRectCCW(2, 2, 8, 6);
        var field = new FlourField(new[] { patch }) { StrideDistance = 0.5 };
        var noCones = Array.Empty<IReadOnlyList<GeneralPolygon2d>>();

        // Walk inside flour eastward (+X).
        for (int i = 0; i <= 20; i++)
            field.UpdateGhost(new Vector2d(2.5 + i * 0.2, 4.0), Vector2d.AxisX, 1.0 / 60.0, noCones);

        int countInside = field.Footprints.Count;
        Assert.True(countInside >= 6);
        Assert.All(field.Footprints, fp =>
        {
            Assert.True(fp.Forward.x > 0.99);
            Assert.True(Math.Abs(fp.Forward.y) < 0.01);
        });
        // Alternating left/right footsteps.
        Assert.Contains(field.Footprints, f => f.IsLeft);
        Assert.Contains(field.Footprints, f => !f.IsLeft);

        // Walk outside flour -> no new footprints added.
        for (int i = 0; i <= 20; i++)
            field.UpdateGhost(new Vector2d(10.0 + i * 0.2, 4.0), Vector2d.AxisX, 1.0 / 60.0, noCones);
        Assert.Equal(countInside, field.Footprints.Count);
    }

    [Fact]
    public void HidingPlayer_IsNotSeenAndScareMeterStaysZero()
    {
        var sim = new GameSimulation();
        HidingSpotDef wardrobe = sim.Floor.HidingSpots[0];

        sim.SetGhostPoseForScenario(new Vector2d(4.0, 3.3), new Vector2d(-1, 0));
        sim.SetPlayerPoseForScenario(0, wardrobe.Bounds.Center, Vector2d.AxisX, true, hidden: true, spotId: wardrobe.Id);

        for (int i = 0; i < 120; i++)
            sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);

        WorldSnapshot snap = sim.BuildSnapshot();
        Assert.False(snap.Players[0].SeenByGhost);
        Assert.Equal(0.0, snap.ScareMeter);
        Assert.Equal(0, snap.ScareResets);
    }

    [Fact]
    public void FullScareMeter_ResetsBothPlayersToHallwayAndKeepsEvidence()
    {
        var sim = new GameSimulation();

        // Let the Dustwick patrol across the Kitchen flour patch while players stay safely in the Hallway.
        sim.SetGhostPoseForScenario(new Vector2d(3.0, 9.3), Vector2d.AxisX);
        for (int i = 0; i < 90; i++)
            sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);

        Assert.True(sim.BuildSnapshot().Footprints.Count > 0, "Expected ghost to stamp flour footprints while patrolling.");

        // Now sweep the Lighter's flashlight over the Kitchen flour trail to discover the footprints.
        Vector2d firstPrint = sim.BuildSnapshot().Footprints[0].Position;
        var playerPos = new Vector2d(1.6, 9.3);
        sim.SetPlayerPoseForScenario(0, playerPos, firstPrint - playerPos, flashlightOn: true);
        sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);

        int evidenceBefore = sim.BuildSnapshot().EvidenceCount;
        Assert.True(evidenceBefore > 0, "Expected at least one discovered flour footprint.");

        // Keep player 0 in direct view of ghost until ScareMeter hits 1.0.
        for (int i = 0; i < 240 && sim.ScareResets == 0; i++)
        {
            sim.SetGhostPoseForScenario(new Vector2d(4.2, 9.3), Vector2d.AxisX);
            sim.SetPlayerPoseForScenario(0, new Vector2d(5.2, 9.3), -Vector2d.AxisX, flashlightOn: true);
            sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);
        }

        WorldSnapshot after = sim.BuildSnapshot();
        Assert.Equal(RunStatus.Playing, after.RunStatus); // No game over!
        Assert.True(after.ScareResets >= 1);
        Assert.True(sim.Floor.SafeZone.Contains(after.Players[0].Position));
        Assert.True(sim.Floor.SafeZone.Contains(after.Players[1].Position));
        Assert.True(after.EvidenceCount >= evidenceBefore, "Discovered clues must be kept after scare reset.");
    }

    [Fact]
    public void ArmedTrap_CatchesGhostAndEndsRunAsCaught()
    {
        var sim = new GameSimulation();
        Vector2d trapSpot = new(6.0, 9.3);
        sim.PlaceTrap(trapSpot);
        sim.SetGhostPoseForScenario(new Vector2d(5.2, 9.3), Vector2d.AxisX);

        sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);
        WorldSnapshot snap = sim.BuildSnapshot();

        Assert.Equal(RunStatus.Caught, snap.RunStatus);
        Assert.Equal(GhostState.Trapped, snap.Ghost.State);
        Assert.Equal(TrapState.Triggered, snap.Trap.State);
    }

    [Fact]
    public void Simulation_IsDeterministicAcrossRepeatedRuns()
    {
        WorldSnapshot RunOnce()
        {
            var sim = new GameSimulation(seed: 4242);
            for (int i = 0; i < 180; i++)
            {
                var p0 = new PlayerInput(new Vector2d(-0.6, 0.8), new Vector2d(-0.5, 0.9), i == 100, false);
                var p1 = new PlayerInput(new Vector2d(0.4, 0.5), new Vector2d(0.2, 1.0), i == 120, false);
                sim.Step(1.0 / 60.0, p0, p1);
            }
            return sim.BuildSnapshot();
        }

        WorldSnapshot a = RunOnce();
        WorldSnapshot b = RunOnce();

        Assert.Equal(a.Ghost.Position, b.Ghost.Position);
        Assert.Equal(a.Players[0].Position, b.Players[0].Position);
        Assert.Equal(a.Players[1].Position, b.Players[1].Position);
        Assert.Equal(a.Footprints.Count, b.Footprints.Count);
        Assert.Equal(a.NavMeshVersion, b.NavMeshVersion);
        Assert.Equal(a.NavMeshTriangleCount, b.NavMeshTriangleCount);
        Assert.Equal(a.ScareMeter, b.ScareMeter);
    }
}
