using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public class Tier1RegressionTests
{
    private const double FixedDt = 1.0 / 60.0;

    [Fact]
    public void NonFlourGhost_LeavesNoFlourFootprints_AndSaltDoesNotRecordClue()
    {
        // Control: Dustwick (FlourTrail) in the exact same kitchen flour spot (4.8, 8.2) leaves prints.
        var control = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 11, forcedGhostId: "dustwick");
        control.SetGhostPoseForScenario(new Vector2d(4.8, 8.2), Vector2d.AxisX);
        control.SetPlayerPoseForScenario(0, new Vector2d(3.2, 8.2), Vector2d.AxisX, flashlightOn: true);
        control.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        control.SetGhostPoseForScenario(new Vector2d(6.0, 8.2), Vector2d.AxisX);
        control.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.NotEmpty(control.BuildSnapshot(includeNavTriangles: false).Footprints);

        // Frostbell lacks ClueType.FlourTrail: no prints even inside flour with light shining on it!
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 11, forcedGhostId: "frostbell");
        sim.SetGhostPoseForScenario(new Vector2d(4.8, 8.2), Vector2d.AxisX);
        sim.SetPlayerPoseForScenario(0, new Vector2d(3.2, 8.2), Vector2d.AxisX, flashlightOn: true);
        sim.DropSaltLine(new Vector2d(4.8, 8.2), Vector2d.AxisX);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        sim.SetGhostPoseForScenario(new Vector2d(6.0, 8.2), Vector2d.AxisX);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);

        WorldSnapshot snap = sim.BuildSnapshot(includeNavTriangles: false);
        Assert.Empty(snap.Footprints);
        Assert.DoesNotContain(ClueType.FlourTrail, sim.DiscoveredClues);
        Assert.Contains(snap.SaltLines, s => s.Disturbed);
    }

    [Fact]
    public void NonUvGhost_DoesNotRevealAtticGlyph_OrRecordUvClueFromHouseRunes()
    {
        // Clatterkin lacks ClueType.UvRunes.
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 12, forcedGhostId: "clatterkin");

        // House puzzle rune_cons still solves, without granting UvRunes clue.
        sim.SetPlayerPoseForScenario(0, new Vector2d(14.0, 10.6), Vector2d.AxisY, true, mode: LampMode.UvLamp);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Contains(sim.BuildSnapshot().UvRunes, r => r.Id == "rune_cons" && r.Revealed);
        Assert.DoesNotContain(ClueType.UvRunes, sim.DiscoveredClues);

        // Attic rune is ghost-specific and must stay hidden for Clatterkin.
        UvRuneDef attic = VillaLayout.CreateFullVilla().UvRunes.First(r => r.Id == "rune_attic");
        sim.SetPlayerPoseForScenario(0, attic.Position - Vector2d.AxisY, Vector2d.AxisY, true, mode: LampMode.UvLamp);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.DoesNotContain(sim.BuildSnapshot().UvRunes, r => r.Id == "rune_attic" && r.Revealed);
        Assert.DoesNotContain(ClueType.UvRunes, sim.DiscoveredClues);
    }

    [Fact]
    public void NonAcousticGhost_ReactsToMusicBox_WithoutDiscoveringEchoClue()
    {
        // Dustwick lacks ClueType.AcousticEcho.
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 13, forcedGhostId: "dustwick");
        sim.SetGhostPoseForScenario(new Vector2d(14.0, 9.0), Vector2d.AxisX);
        sim.SetMusicBox(true, new Vector2d(13.0, 9.0));
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);

        Assert.DoesNotContain(ClueType.AcousticEcho, sim.DiscoveredClues);
    }

    [Fact]
    public void AcousticEchoMessage_DoesNotSpoilGhostName()
    {
        // Clatterkin has ClueType.AcousticEcho.
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 14, forcedGhostId: "clatterkin");
        sim.SetLanguage(GameLanguage.De);
        sim.SetGhostPoseForScenario(new Vector2d(14.0, 9.0), Vector2d.AxisX);
        sim.SetMusicBox(true, new Vector2d(13.0, 9.0));
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);

        Assert.Contains(ClueType.AcousticEcho, sim.DiscoveredClues);
        string lastMsg = sim.BuildSnapshot().RecentEvents[^1].Message;
        Assert.DoesNotContain("Klapperknirps", lastMsg);
        Assert.DoesNotContain("Clatterkin", lastMsg);
    }

    [Fact]
    public void UvLockedDoor_StartsBarred_UntilRevealed()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 15, forcedGhostId: "dustwick");
        Assert.Contains("door_hs", sim.BarredDoorIds);
        Assert.False(sim.BuildSnapshot().Puzzles.UvLockRevealed);
    }

    [Fact]
    public void ArmedTrap_CannotBeSwappedRemotely_AndWrongTrapHidesGhostName()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 16, forcedGhostId: "hushmire");
        sim.SetLanguage(GameLanguage.De);
        sim.SelectTrap(TrapKind.BellNet);
        sim.PlaceTrap(new Vector2d(14.0, 8.2));

        // Attempt remote swap while armed must be ignored!
        sim.SelectTrap(TrapKind.PrismLight);
        Assert.Equal(TrapKind.BellNet, sim.SelectedTrap);
        Assert.Equal(TrapState.Armed, sim.CurrentTrapState);

        // Wrong trap must not catch AND must not announce ghost name!
        sim.SetGhostPoseForScenario(new Vector2d(14.0, 8.2), Vector2d.AxisX);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Equal(RunStatus.Playing, sim.Status);
        string msg = sim.BuildSnapshot().RecentEvents[^1].Message;
        Assert.DoesNotContain("Stillmoor", msg);
        Assert.DoesNotContain("Hushmire", msg);
    }

    [Fact]
    public void Tinkerer_StandingOnArmedTrapNearDoor_PicksUpTrapInsteadOfTogglingDoor()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 17, forcedGhostId: "dustwick");
        DoorDef door = VillaLayout.CreateFullVilla().Doors.First(d => d.Id == "door_hp");
        Vector2d spot = door.InteractPoint;

        sim.PlaceTrap(spot);
        Assert.Equal(TrapState.Armed, sim.CurrentTrapState);
        Assert.DoesNotContain("door_hp", sim.BarredDoorIds);

        sim.SetPlayerPoseForScenario(1, spot + new Vector2d(0.25, 0.0), Vector2d.AxisX, true);
        sim.Step(FixedDt, PlayerInput.Empty, new PlayerInput(Vector2d.Zero, Vector2d.Zero, InteractPressed: true, false));

        Assert.Equal(TrapState.Carried, sim.CurrentTrapState);
        Assert.DoesNotContain("door_hp", sim.BarredDoorIds);
    }

    [Fact]
    public void LightShyGhost_FleesAwayFromTinkererWhenOnlyTinkererShinesLight()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 18, forcedGhostId: "hushmire");
        Vector2d ghostStart = new(14.0, 9.0);
        // Lighter is far left (lights OFF); Tinkerer stands right of ghost shining LEFT onto it.
        sim.SetPlayerPoseForScenario(0, new Vector2d(4.0, 2.0), Vector2d.AxisX, flashlightOn: false);
        sim.SetPlayerPoseForScenario(1, new Vector2d(16.2, 9.0), -Vector2d.AxisX, flashlightOn: true);
        sim.SetGhostPoseForScenario(ghostStart, Vector2d.AxisX);

        for (int i = 0; i < 30; i++)
            sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);

        // Must flee LEFT (away from Tinkerer at x=16.2), not RIGHT (away from Lighter at x=4.0)!
        Assert.True(sim.GhostPosition.x < ghostStart.x - 0.1,
            $"Expected Hushmire to flee left from Tinkerer, got x={sim.GhostPosition.x:F2} (start={ghostStart.x:F2}).");
    }

    [Fact]
    public void EventSequence_KeepsIncrementing_PastTwelveEvents()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 19, forcedGhostId: "dustwick");
        long start = sim.EventSequence;

        for (int i = 0; i < 18; i++)
            sim.SelectTrap((TrapKind)(i % 3));

        Assert.True(sim.EventSequence >= start + 18, $"Expected >= {start + 18}, got {sim.EventSequence}");
        Assert.True(sim.BuildSnapshot(includeNavTriangles: false).RecentEvents.Count <= 12);
    }

    [Fact]
    public void SecretWallBeacon_StaysAtLowEmf_WhenGhostIsFarAway()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 20, forcedGhostId: "dustwick");
        sim.SetGhostPoseForScenario(new Vector2d(23.0, 15.0), Vector2d.AxisX); // far attic
        DoorDef secret = VillaLayout.CreateFullVilla().Doors.First(d => d.Id == "secret_lb");
        sim.SetPlayerPoseForScenario(0, secret.InteractPoint + new Vector2d(0.0, 0.8), Vector2d.AxisY, true);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);

        int emf = sim.BuildSnapshot(includeNavTriangles: false).Players[0].EmfLevel;
        Assert.InRange(emf, 0, 2);
    }
}
