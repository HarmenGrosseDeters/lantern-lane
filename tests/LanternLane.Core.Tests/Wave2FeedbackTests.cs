using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public class Wave2FeedbackTests
{
    [Fact]
    public void Crate_PushAndPullBack_UpdatesPositionAndNeverBlocksPlayers()
    {
        var floor = VillaLayout.CreateFullVilla();
        var sim = new GameSimulation(floor, seed: 52, shuffleGhost: false, forcedGhostId: "dustwick");
        var crate = floor.Crates.First();
        Vector2d home = crate.InitialCenter;

        // Move both players well out of the way.
        sim.SetPlayerPoseForScenario(0, new Vector2d(17.0, 2.5), Vector2d.AxisY, true);
        sim.SetPlayerPoseForScenario(1, new Vector2d(18.0, 2.5), Vector2d.AxisY, true);

        bool pushed = sim.TryPushCrate(crate.Id, Vector2d.AxisX);
        Assert.True(pushed);
        Vector2d afterPush = sim.Crates.First(c => c.Id == crate.Id).Center;
        Assert.True(afterPush.x > home.x + 0.5);

        bool pulled = sim.TryPullCrate(crate.Id, -Vector2d.AxisX);
        Assert.True(pulled);
        Vector2d afterPull = sim.Crates.First(c => c.Id == crate.Id).Center;
        Assert.True(afterPull.Distance(home) < 0.05);

        // Moving crate onto an active player must be rejected.
        sim.SetPlayerPoseForScenario(0, new Vector2d(home.x + 0.85, home.y), -Vector2d.AxisX, true);
        Assert.False(sim.TryPushCrate(crate.Id, Vector2d.AxisX));
    }

    [Fact]
    public void Ghost_IgnoresMusicBoxInsideSafeZone()
    {
        var floor = VillaLayout.CreateFullVilla();
        var sim = new GameSimulation(floor, seed: 53, shuffleGhost: false, forcedGhostId: "clatterkin");
        Vector2d safePos = floor.SafeZone.Center;

        sim.SetGhostPoseForScenario(new Vector2d(17.0, 8.9), -Vector2d.AxisY);
        sim.SetMusicBox(true, safePos);
        for (int i = 0; i < 120; i++)
            sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);

        Assert.False(sim.GhostLuredByMusic);
        Assert.False(floor.SafeZone.Contains(sim.GhostPosition));
    }

    [Fact]
    public void AcousticEcho_UpdatesLastEchoTime_WhenMusicBoxHeardOutsideSafeZone()
    {
        var floor = VillaLayout.CreateFullVilla();
        var sim = new GameSimulation(floor, seed: 54, shuffleGhost: false, forcedGhostId: "clatterkin");
        Assert.True(sim.LastEchoTime < 0);

        sim.SetGhostPoseForScenario(new Vector2d(17.0, 8.9), -Vector2d.AxisY);
        sim.SetMusicBox(true, new Vector2d(17.0, 10.6));
        sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);

        Assert.True(sim.LastEchoTime >= 0);
        Assert.True(sim.GhostLuredByMusic);
    }
}
