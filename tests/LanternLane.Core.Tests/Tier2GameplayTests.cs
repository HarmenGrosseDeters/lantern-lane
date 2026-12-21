using g3;
using LanternLane.Core.Geometry;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public class Tier2GameplayTests
{
    private const double FixedDt = 1.0 / 60.0;

    [Fact]
    public void DirectionalGhostSight_SparesFlankingPlayer_SeesFrontAndCloseProximity()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 42, forcedGhostId: "dustwick");
        Vector2d ghostPos = new(17.0, 8.9);
        // Ghost faces +Y in wide-open Conservatory center (5m clear between planters & benches).
        sim.SetMusicBox(true, new Vector2d(17.0, 10.95));
        sim.SetGhostPoseForScenario(ghostPos, Vector2d.AxisY);

        // Player 0 behind ghost at 2.2m (> 1.8m proximity aura) must NOT be seen.
        sim.SetPlayerPoseForScenario(0, new Vector2d(17.0, 6.7), Vector2d.AxisY, flashlightOn: false);
        // Player 1 in front of ghost at 1.9m MUST be seen.
        sim.SetPlayerPoseForScenario(1, new Vector2d(17.0, 10.8), -Vector2d.AxisY, flashlightOn: false);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);

        WorldSnapshot snap = sim.BuildSnapshot(includeNavTriangles: false);
        Assert.False(snap.Players[0].SeenByGhost, "Player sneaking behind ghost at 2.2m should NOT be seen.");
        Assert.True(snap.Players[1].SeenByGhost, "Player standing in front of ghost at 1.9m SHOULD be seen.");

        // Move Player 0 behind ghost within close proximity aura (1.2m < 1.8m): MUST be noticed.
        sim.SetGhostPoseForScenario(ghostPos, Vector2d.AxisY);
        sim.SetPlayerPoseForScenario(0, new Vector2d(17.0, 7.7), Vector2d.AxisY, flashlightOn: false);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.True(sim.BuildSnapshot(includeNavTriangles: false).Players[0].SeenByGhost,
            "Player within 1.8m behind ghost should trigger proximity awareness.");
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void DirectionalSightPolygon_IsScaleInvariantUnderPowersOfTwo(int k)
    {
        double s = Math.Pow(2.0, k);
        Vector2d origin = new(5.0 * s, 5.0 * s);
        var occluders = new List<Polygon2d>
        {
            GeometryHelpers.CreateRectCCW(8.0 * s, 4.0 * s, 9.0 * s, 6.0 * s)
        };
        var hiding = new List<Polygon2d>
        {
            GeometryHelpers.CreateRectCCW(6.0 * s, 4.5 * s, 7.0 * s, 5.5 * s)
        };

        List<GeneralPolygon2d> baseVis = VisibilityPolygon2d.ComputeDirectionalWithHidingCutouts(
            new Vector2d(5.0, 5.0), Vector2d.AxisX,
            new[] { GeometryHelpers.CreateRectCCW(8.0, 4.0, 9.0, 6.0) },
            new[] { GeometryHelpers.CreateRectCCW(6.0, 4.5, 7.0, 5.5) },
            6.2, 82.5 * Math.PI / 180.0, 1.8);

        List<GeneralPolygon2d> scaledVis = VisibilityPolygon2d.ComputeDirectionalWithHidingCutouts(
            origin, Vector2d.AxisX, occluders, hiding,
            6.2 * s, 82.5 * Math.PI / 180.0, 1.8 * s);

        double baseArea = baseVis.Sum(p => p.Area);
        double scaledArea = scaledVis.Sum(p => p.Area);
        double ratio = scaledArea / (baseArea * s * s);
        Assert.InRange(ratio, 0.99, 1.01);
    }

    [Fact]
    public void Frostbell_FreezesNearbyDoor_AndWarmFlashlightMeltsItFaster()
    {
        FloorPlan villa = VillaLayout.CreateFullVilla();
        DoorDef startDoor = villa.Doors.First(d => d.Id == "door_hc");

        // Control (unlit): Frostbell freezes a nearby open door on its patrol.
        var sim = new GameSimulation(villa, seed: 71, forcedGhostId: "frostbell");
        sim.SetPlayerPoseForScenario(0, new Vector2d(2.0, 2.0), -Vector2d.AxisY, flashlightOn: false);
        sim.SetPlayerPoseForScenario(1, new Vector2d(3.0, 2.0), -Vector2d.AxisY, flashlightOn: false);
        sim.SetGhostPoseForScenario(startDoor.InteractPoint + new Vector2d(0.0, 0.6), Vector2d.AxisX);
        for (int i = 0; i < 720; i++)
        {
            sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
            if (sim.FrozenDoorIds.Count > 0) break;
        }
        Assert.NotEmpty(sim.FrozenDoorIds);
        string frozenId = sim.FrozenDoorIds.First();
        DoorDef frozenDoor = villa.Doors.First(d => d.Id == frozenId);
        Assert.Contains(frozenId, sim.BarredDoorIds);

        // Wait 2.5s with no warm light: must still be frozen (8s base duration).
        for (int i = 0; i < 150; i++)
            sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Contains(frozenId, sim.FrozenDoorIds);

        // Warm flashlight right at the frozen door melts it within 2.5s (4x rate -> <= 2.0s)!
        sim.SetGhostPoseForScenario(new Vector2d(28.2, 14.5), Vector2d.AxisX);
        bool vertDoor = (frozenDoor.Bounds.MaxY - frozenDoor.Bounds.MinY) > (frozenDoor.Bounds.MaxX - frozenDoor.Bounds.MinX);
        Vector2d meltOffset = vertDoor ? new Vector2d(1.0, 0.0) : new Vector2d(0.0, -1.0);
        Vector2d meltAim = vertDoor ? -Vector2d.AxisX : Vector2d.AxisY;
        sim.SetPlayerPoseForScenario(0, frozenDoor.InteractPoint + meltOffset, meltAim, flashlightOn: true, mode: LampMode.Flashlight);
        for (int i = 0; i < 150; i++)
            sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.DoesNotContain(frozenId, sim.FrozenDoorIds);
        Assert.DoesNotContain(frozenId, sim.BarredDoorIds);
    }

    [Fact]
    public void Emberwisp_FlickersFlashlightAtLongerRangeThanDustwick()
    {
        // Place ghost facing +X (away from Lighter at x=11.0) so seen == false and only flickerRange matters!
        // Distance = 4.5m: inside Emberwisp (5.2m), outside Dustwick (3.6m).
        var ember = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 81, forcedGhostId: "emberwisp");
        ember.SetMusicBox(true, new Vector2d(18.0, 9.0));
        ember.SetGhostPoseForScenario(new Vector2d(15.5, 9.0), Vector2d.AxisX);
        ember.SetPlayerPoseForScenario(0, new Vector2d(11.0, 9.0), -Vector2d.AxisX, flashlightOn: true);
        ember.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.False(ember.BuildSnapshot(includeNavTriangles: false).Players[0].SeenByGhost);
        Assert.True(ember.BuildSnapshot(includeNavTriangles: false).Players[0].IsFlickering);

        var dust = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 81, forcedGhostId: "dustwick");
        dust.SetMusicBox(true, new Vector2d(18.0, 9.0));
        dust.SetGhostPoseForScenario(new Vector2d(15.5, 9.0), Vector2d.AxisX);
        dust.SetPlayerPoseForScenario(0, new Vector2d(11.0, 9.0), -Vector2d.AxisX, flashlightOn: true);
        dust.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.False(dust.BuildSnapshot(includeNavTriangles: false).Players[0].SeenByGhost);
        Assert.False(dust.BuildSnapshot(includeNavTriangles: false).Players[0].IsFlickering);
    }

    [Fact]
    public void StraightenPainting_GivesSuppliesAndDiaryExclusion_NotRandomClue()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 91, forcedGhostId: "dustwick");
        sim.SetLanguage(GameLanguage.De);
        sim.SetPlayerPoseForScenario(0, new Vector2d(14.0, 5.0), Vector2d.AxisY, flashlightOn: true);
        for (int i = 0; i < 600; i++)
            sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);

        double batBefore = sim.BuildSnapshot(includeNavTriangles: false).Players[0].Battery;
        int saltBefore = sim.BuildSnapshot(includeNavTriangles: false).SaltCharges;
        int cluesBefore = sim.DiscoveredClues.Count;

        sim.StraightenPainting();
        WorldSnapshot after = sim.BuildSnapshot(includeNavTriangles: false);

        Assert.Equal(saltBefore + 1, after.SaltCharges);
        Assert.True(after.Players[0].Battery > batBefore);
        Assert.Equal(cluesBefore, sim.DiscoveredClues.Count);
        string msg = after.RecentEvents[^1].Message;
        Assert.Contains("KEIN:", msg);
    }

    [Fact]
    public void BuddyFollow_MovesIdleTinkererCloserToLighterAlongNavMesh()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 101, forcedGhostId: "dustwick");
        sim.SetBuddyFollow(true, leaderId: 0);
        sim.SetGhostPoseForScenario(new Vector2d(23.0, 15.0), Vector2d.AxisX); // far attic
        sim.SetPlayerPoseForScenario(0, new Vector2d(14.0, 8.8), Vector2d.AxisY, flashlightOn: true);
        sim.SetPlayerPoseForScenario(1, new Vector2d(17.5, 2.8), Vector2d.AxisY, flashlightOn: true);

        double startDist = sim.BuildSnapshot(includeNavTriangles: false).Players[0].Position
            .Distance(sim.BuildSnapshot(includeNavTriangles: false).Players[1].Position);

        for (int i = 0; i < 180; i++)
            sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);

        WorldSnapshot end = sim.BuildSnapshot(includeNavTriangles: false);
        double endDist = end.Players[0].Position.Distance(end.Players[1].Position);
        Assert.True(endDist < startDist - 1.5, $"Expected buddy to follow closer ({startDist:F2}m -> {endDist:F2}m).");
    }
}
