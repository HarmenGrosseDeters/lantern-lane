using g3;
using LanternLane.Core.Geometry;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public class FullMysteryTests
{
    [Fact]
    public void TrailField_PropagatesAndDampsAcrossWalls_ForEmfAndColdZones()
    {
        var field = new TrailField(16.0, 10.0, cellSize: 0.5);
        var wall = GeometryHelpers.CreateRectCCW(8.0, 1.0, 8.6, 9.0);
        field.UpdateWallMask(new[] { wall });

        field.Update(new Vector2d(7.2, 5.0), 0.0, ghostStrength: 1.0);

        float openSample = field.SampleField(new Vector2d(5.2, 5.0));    // 2m left (open)
        float dampedSample = field.SampleField(new Vector2d(9.2, 5.0));  // 2m right (behind wall)
        Assert.True(openSample > dampedSample * 1.5, $"Expected open ({openSample:F3}) > 1.5 * damped ({dampedSample:F3}).");

        // EMF 5 only fires for EMF-5 ghosts
        Assert.Equal(5, field.SampleEmfLevel(new Vector2d(7.2, 5.0), ghostHasEmf5Clue: true));
        Assert.Equal(4, field.SampleEmfLevel(new Vector2d(7.2, 5.0), ghostHasEmf5Clue: false));

        // Freezing breath drops below 0°C only for Freezing ghosts
        Assert.True(field.SampleTemperatureC(new Vector2d(7.2, 5.0), ghostHasFreezingClue: true) < 0.0);
        Assert.True(field.SampleTemperatureC(new Vector2d(7.2, 5.0), ghostHasFreezingClue: false) > 6.0);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void MirrorReflection_LightsAroundCornerAndScalesByPowerOfTwo(int k)
    {
        double s = Math.Pow(2.0, k);
        // L-wall blocks direct line from (2,2) to (8,5); mirror at (8,2) tilted to face (-1, 1) bounces north!
        var blockWall = GeometryHelpers.CreateRectCCW(4.5, 3.0, 5.5, 10.0);
        var mirrorCenter = new Vector2d(8.0 * s, 2.0 * s);
        var tangent = new Vector2d(Math.Cos(Math.PI * 0.25), Math.Sin(Math.PI * 0.25));
        var normal = new Vector2d(-tangent.y, tangent.x);
        var mirror = new MirrorSegment("m1", mirrorCenter - tangent * (1.0 * s), mirrorCenter + tangent * (1.0 * s), normal);

        var occluders = new[] { GeometryHelpers.Scale(blockWall, s) };
        var res = LightConeBuilder.ComputeConeWithReflections(
            new Vector2d(2.0 * s, 2.0 * s), Vector2d.AxisX, 8.0 * s, 28.0 * Math.PI / 180.0,
            occluders, new[] { mirror });

        Assert.NotEmpty(res.Primary);
        Assert.NotEmpty(res.Reflected);
        Assert.True(GeometryHelpers.AllFinite(res.Reflected));
        // Point around the corner directly above the mirror is lit by the REFLECTED beam, not the primary!
        Assert.False(LightConeBuilder.IsPointLit(res.Primary, new Vector2d(8.0 * s, 5.0 * s)));
        Assert.True(LightConeBuilder.IsPointLit(res.Reflected, new Vector2d(8.0 * s, 5.0 * s)));
    }

    [Fact]
    public void NoisePolygon_RunningIsLargerThanSneakingAndWallsDamp()
    {
        var walls = new[] { GeometryHelpers.CreateRectCCW(6.0, 0.0, 6.4, 10.0) };
        var origin = new Vector2d(4.0, 5.0);

        Polygon2d sneak = NoiseField.BuildNoisePolygon(origin, NoiseField.SneakRadius, walls);
        Polygon2d run = NoiseField.BuildNoisePolygon(origin, NoiseField.RunRadius, walls);
        Polygon2d openRun = NoiseField.BuildNoisePolygon(origin, NoiseField.RunRadius, Array.Empty<Polygon2d>());

        Assert.True(Math.Abs(run.SignedArea) > Math.Abs(sneak.SignedArea) * 4.0);
        Assert.True(Math.Abs(run.SignedArea) < Math.Abs(openRun.SignedArea), "Wall must damp running noise polygon area.");
    }

    [Fact]
    public void AllSixGhosts_HaveUniqueThreeClueSignaturesAndNotebookNarrowsToOne()
    {
        Assert.Equal(6, GhostCatalog.All.Count);
        var seen = new HashSet<string>();

        foreach (var ghost in GhostCatalog.All)
        {
            Assert.Equal(3, ghost.Clues.Count);
            string key = string.Join(",", ghost.Clues.OrderBy(c => c));
            Assert.True(seen.Add(key), $"Duplicate clue signature for {ghost.Name}: {key}");

            List<GhostArchetype> matches = GhostCatalog.FilterByClues(new HashSet<ClueType>(ghost.Clues));
            Assert.Single(matches);
            Assert.Equal(ghost.Id, matches[0].Id);
        }
    }

    [Fact]
    public void FullEightRoomVilla_ConnectsAllRooms_CratePushRebuilds_AndBookPuzzleOpensSecretDoor()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 2026, shuffleGhost: true);
        Assert.Equal(8, sim.Floor.Rooms.Count);
        Assert.Equal(Triangulation2Status.Success, sim.NavMesh.Status);
        Assert.True(sim.NavMesh.AreAllTrianglesValid());

        var roomPoints = new[]
        {
            new Vector2d(16.0, 3.0), // Hallway
            new Vector2d(4.8, 5.0),  // Parlor (north of table)
            new Vector2d(4.8, 8.2),  // Kitchen
            new Vector2d(14.0, 8.2), // Conservatory
            new Vector2d(20.8, 8.6), // Study
            new Vector2d(4.8, 14.2), // Attic
            new Vector2d(14.0, 13.6),// Library (south of table)
            new Vector2d(23.2, 15.2) // Basement
        };

        foreach (var pt in roomPoints)
            Assert.True(sim.NavMesh.TryLocate(pt, out _), $"Point {pt} should be on CDT navmesh.");

        // Push crate rebuilds navmesh cleanly
        int vBefore = sim.NavMesh.BuildVersion;
        Assert.True(sim.TryPushCrate("crate_kitchen", new Vector2d(-1, 0)));
        Assert.Equal(vBefore + 1, sim.NavMesh.BuildVersion);
        Assert.True(sim.NavMesh.AreAllTrianglesValid());

        // Solve Library Book Order puzzle in exact shuffled TargetBookOrder
        WorldSnapshot before = sim.BuildSnapshot();
        Assert.False(before.Puzzles.SecretPassageOpen);
        Assert.Contains("secret_lb", before.BarredDoorIds);

        // Wrong order resets gracefully
        Assert.False(sim.TryPressBook(before.Puzzles.TargetBookOrder[1]));
        Assert.Empty(sim.BuildSnapshot().Puzzles.EnteredBookOrder);

        foreach (string color in before.Puzzles.TargetBookOrder)
            Assert.True(sim.TryPressBook(color));

        WorldSnapshot after = sim.BuildSnapshot();
        Assert.True(after.Puzzles.SecretPassageOpen);
        Assert.DoesNotContain("secret_lb", after.BarredDoorIds);
        Assert.True(sim.NavMesh.BuildVersion > vBefore + 1);
    }

    [Fact]
    public void MatchingTrapCatchesGhost_WrongTrapDoesNot()
    {
        // Hushmire requires PrismLight (not BellNet!).
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 77, forcedGhostId: "hushmire");
        sim.SelectTrap(TrapKind.BellNet);
        sim.PlaceTrap(new Vector2d(14.0, 8.2));
        sim.SetGhostPoseForScenario(new Vector2d(14.0, 8.2), Vector2d.AxisX);
        sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Equal(RunStatus.Playing, sim.Status);

        sim.PickupTrap();
        sim.SelectTrap(TrapKind.PrismLight);
        sim.PlaceTrap(new Vector2d(14.0, 8.2));
        sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Equal(RunStatus.Caught, sim.Status);
        Assert.Equal(GhostState.Trapped, sim.CurrentGhostState);
    }

    [Fact]
    public void SaltSlowsGhost_UvRevealsRune_AndPuzzlesUpdateState()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 99, forcedGhostId: "dustwick");

        // UV reveals Conservatory rune
        sim.SetPlayerPoseForScenario(0, new Vector2d(14.0, 10.6), Vector2d.AxisY, true, mode: LampMode.UvLamp);
        sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Contains(sim.BuildSnapshot().UvRunes, r => r.Id == "rune_cons" && r.Revealed);
        Assert.Contains(ClueType.UvRunes, sim.DiscoveredClues);

        // Salt slows ghost and marks disturbed
        sim.DropSaltLine(new Vector2d(5.0, 8.2), Vector2d.AxisX);
        sim.SetGhostPoseForScenario(new Vector2d(5.0, 8.2), Vector2d.AxisX);
        sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Contains(sim.SaltLines, s => s.Disturbed);
        Assert.Equal(GhostState.SlowedBySalt, sim.CurrentGhostState);

        // Fuse & painting puzzles
        sim.RepairFuseBox();
        sim.StraightenPainting();
        WorldSnapshot snap = sim.BuildSnapshot();
        Assert.True(snap.Puzzles.FuseRepaired);
        Assert.True(snap.Puzzles.PaintingStraightened);
        Assert.Equal(0.0, snap.PaintingTiltDeg);
    }

    [Fact]
    public void BatteryDrains_ChargesOnSafePad_AndHouseShuffleIsDeterministicBySeed()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 55, forcedGhostId: "emberwisp");
        sim.SetPlayerPoseForScenario(0, new Vector2d(16.0, 5.0), Vector2d.AxisY, flashlightOn: true);
        for (int i = 0; i < 600; i++)
            sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);
        double drained = sim.BuildSnapshot().Players[0].Battery;
        Assert.True(drained < 0.90, $"Expected battery drain (< 0.90), got {drained:F3}");

        // Move to Charging Station and verify recharge
        sim.SetPlayerPoseForScenario(0, sim.Floor.ChargingStation!.Value, Vector2d.AxisY, flashlightOn: true);
        for (int i = 0; i < 120; i++)
            sim.Step(1.0 / 60.0, PlayerInput.Empty, PlayerInput.Empty);
        Assert.True(sim.BuildSnapshot().Players[0].Battery > drained);

        // Same seed produces identical ghost & book order
        var a = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 1234, shuffleGhost: true);
        var b = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 1234, shuffleGhost: true);
        Assert.Equal(a.GhostType.Id, b.GhostType.Id);
        Assert.Equal(a.BuildSnapshot().Puzzles.TargetBookOrder, b.BuildSnapshot().Puzzles.TargetBookOrder);
    }
}
