using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public class Wave3VarietyTests
{
    [Fact]
    public void SeededShuffle_VariesMirrorsAndBatteries_Deterministically()
    {
        var floor = VillaLayout.CreateFullVilla();
        var a1 = new GameSimulation(floor, seed: 1001, shuffleGhost: true);
        var a2 = new GameSimulation(floor, seed: 1001, shuffleGhost: true);
        var b = new GameSimulation(floor, seed: 2029, shuffleGhost: true);

        var sA1 = a1.BuildSnapshot(false);
        var sA2 = a2.BuildSnapshot(false);
        var sB = b.BuildSnapshot(false);

        // Same seed produces identical mirrors & batteries.
        Assert.Equal(
            sA1.Mirrors.Select(m => m.AngleRad),
            sA2.Mirrors.Select(m => m.AngleRad));
        Assert.Equal(
            sA1.Batteries.Select(bt => bt.Id),
            sA2.Batteries.Select(bt => bt.Id));

        // Different seeds vary mirror angles or battery layout.
        bool diffMirrors = !sA1.Mirrors.Select(m => m.AngleRad).SequenceEqual(sB.Mirrors.Select(m => m.AngleRad));
        bool diffBatteries = !sA1.Batteries.Select(bt => bt.Id).SequenceEqual(sB.Batteries.Select(bt => bt.Id));
        Assert.True(diffMirrors || diffBatteries);

        // Non-shuffled mode always uses exact floor defaults.
        var fixedSim = new GameSimulation(floor, seed: 1001, shuffleGhost: false, forcedGhostId: "dustwick");
        var sFixed = fixedSim.BuildSnapshot(false);
        Assert.Equal(
            floor.Mirrors.Select(m => m.InitialAngleRad),
            sFixed.Mirrors.Select(m => m.AngleRad));
        Assert.Equal(
            floor.Batteries.Select(bt => bt.Id),
            sFixed.Batteries.Select(bt => bt.Id));
    }

    [Fact]
    public void MirrorLock_ReflectedBeamStunsHushmire()
    {
        var floor = VillaLayout.CreateFullVilla();
        var sim = new GameSimulation(floor, seed: 77, shuffleGhost: false, forcedGhostId: "hushmire");

        // Aim Lighter straight into the Conservatory mirror to bounce light onto Hushmire.
        var mirror = sim.BuildSnapshot(false).Mirrors.First(m => m.Id == "mirror_cons");
        Vector2d inDir = new Vector2d(0.0, 1.0);
        // Set mirror normal pointing South-East (-0.0, -1.0 tilted slightly) so light aimed North reflects toward (+X, -Y) or North.
        // Place mirror facing straight South (angle = PI -> normal = (0, -1)) so beam going North hits front and bounces back South.
        double targetAngle = Math.PI;
        sim.RotateMirror(mirror.Id, targetAngle - mirror.AngleRad);

        // Lighter stands south of the mirror aiming North; Hushmire floats in the reflected cone between them.
        sim.SetPlayerPoseForScenario(0, new Vector2d(mirror.Center.x, mirror.Center.y - 2.6), Vector2d.AxisY, flashlightOn: true);
        sim.SetGhostPoseForScenario(new Vector2d(mirror.Center.x, mirror.Center.y - 1.1), -Vector2d.AxisY);

        // Sanity: verify reflected cone actually hits Hushmire.
        var snap = sim.BuildSnapshot(false);
        bool hitReflected = LanternLane.Core.Geometry.LightConeBuilder.IsPointLit(
            snap.Players[0].ReflectedCones, snap.Ghost.Position);
        Assert.True(hitReflected);

        sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);
        Assert.True(sim.IsMirrorLocked);
    }
}
