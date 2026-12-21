using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public class Tier3ReplayabilityTests
{
    private const double FixedDt = 1.0 / 60.0;

    [Fact]
    public void ToggleNotebookClue_CyclesThreeStates_AndFiltersCandidates()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 301, forcedGhostId: "dustwick");
        Assert.Equal(6, sim.BuildSnapshot(includeNavTriangles: false).Notebook.CandidateGhostIds.Count);

        // 1st tap: unknown -> checked (only ghosts WITH UvRunes remain: 4 ghosts)
        sim.ToggleNotebookClue(ClueType.UvRunes);
        Assert.Contains(ClueType.UvRunes, sim.CheckedClues);
        Assert.DoesNotContain(ClueType.UvRunes, sim.RuledOutClues);
        int checkedCount = sim.BuildSnapshot(includeNavTriangles: false).Notebook.CandidateGhostIds.Count;
        Assert.Equal(4, checkedCount);

        // 2nd tap: checked -> ruledOut (only ghosts WITHOUT UvRunes remain: 2 ghosts)
        sim.ToggleNotebookClue(ClueType.UvRunes);
        Assert.DoesNotContain(ClueType.UvRunes, sim.CheckedClues);
        Assert.Contains(ClueType.UvRunes, sim.RuledOutClues);
        IReadOnlyList<string> ruledOutCands = sim.BuildSnapshot(includeNavTriangles: false).Notebook.CandidateGhostIds;
        Assert.Equal(2, ruledOutCands.Count);
        Assert.Contains("clatterkin", ruledOutCands);
        Assert.Contains("frostbell", ruledOutCands);

        // 3rd tap: ruledOut -> unknown (all 6 restored)
        sim.ToggleNotebookClue(ClueType.UvRunes);
        Assert.DoesNotContain(ClueType.UvRunes, sim.CheckedClues);
        Assert.DoesNotContain(ClueType.UvRunes, sim.RuledOutClues);
        Assert.Equal(6, sim.BuildSnapshot(includeNavTriangles: false).Notebook.CandidateGhostIds.Count);
    }

    [Fact]
    public void StraightenPainting_AddsRuledOutClue_AndNarrowsCandidates()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 302, forcedGhostId: "dustwick");
        sim.StraightenPainting();

        WorldSnapshot snap = sim.BuildSnapshot(includeNavTriangles: false);
        Assert.Single(sim.RuledOutClues);
        ClueType excluded = sim.RuledOutClues.First();
        Assert.False(sim.GhostType.HasClue(excluded));
        Assert.True(snap.Notebook.CandidateGhostIds.Count < 6);
        Assert.Contains(sim.GhostType.Id, snap.Notebook.CandidateGhostIds);
        Assert.Empty(sim.DiscoveredClues);
    }

    [Fact]
    public void DetectiveMode_DoesNotAutoCheckClues_AndFillsScareFaster()
    {
        // 1. Auto-discovery check: UV rune on Dustwick (has UvRunes).
        var det = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 303, forcedGhostId: "dustwick");
        det.SetDifficulty(DifficultyMode.Detective);
        det.SetPlayerPoseForScenario(0, new Vector2d(14.0, 10.6), Vector2d.AxisY, true, mode: LampMode.UvLamp);
        det.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Empty(det.DiscoveredClues);
        Assert.Empty(det.CheckedClues);

        // 2. Scare fill rate comparison when directly seen by ghost.
        var cozy = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 304, forcedGhostId: "dustwick");
        cozy.SetDifficulty(DifficultyMode.Cozy);
        cozy.SetMusicBox(true, new Vector2d(18.2, 9.0));
        cozy.SetGhostPoseForScenario(new Vector2d(15.8, 9.0), Vector2d.AxisX);
        cozy.SetPlayerPoseForScenario(0, new Vector2d(17.4, 9.0), -Vector2d.AxisX, flashlightOn: false);

        var detScare = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 304, forcedGhostId: "dustwick");
        detScare.SetDifficulty(DifficultyMode.Detective);
        detScare.SetMusicBox(true, new Vector2d(18.2, 9.0));
        detScare.SetGhostPoseForScenario(new Vector2d(15.8, 9.0), Vector2d.AxisX);
        detScare.SetPlayerPoseForScenario(0, new Vector2d(17.4, 9.0), -Vector2d.AxisX, flashlightOn: false);

        for (int i = 0; i < 30; i++)
        {
            cozy.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
            detScare.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        }

        Assert.True(detScare.ScareMeter > cozy.ScareMeter * 1.3,
            $"Expected Detective scare ({detScare.ScareMeter:F3}) > 1.3x Cozy ({cozy.ScareMeter:F3}).");
    }

    [Fact]
    public void DetectiveMode_GhostMovesFasterThanCozy()
    {
        var cozy = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 305, forcedGhostId: "dustwick");
        cozy.SetDifficulty(DifficultyMode.Cozy);
        cozy.SetMusicBox(true, new Vector2d(17.0, 10.95));
        cozy.SetGhostPoseForScenario(new Vector2d(17.0, 7.2), Vector2d.AxisY);

        var det = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 305, forcedGhostId: "dustwick");
        det.SetDifficulty(DifficultyMode.Detective);
        det.SetMusicBox(true, new Vector2d(17.0, 10.95));
        det.SetGhostPoseForScenario(new Vector2d(17.0, 7.2), Vector2d.AxisY);

        for (int i = 0; i < 60; i++)
        {
            cozy.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
            det.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        }

        double cozyDist = cozy.GhostPosition.Distance(new Vector2d(17.0, 7.2));
        double detDist = det.GhostPosition.Distance(new Vector2d(17.0, 7.2));
        Assert.True(detDist > cozyDist * 1.12,
            $"Expected Detective ghost distance ({detDist:F3}) > 1.12x Cozy ({cozyDist:F3}).");
    }

    [Fact]
    public void ShuffledRuns_VaryGhostStartRoom_AndStayDeterministicBySeed()
    {
        FloorPlan villa = VillaLayout.CreateFullVilla();
        var starts = new HashSet<string>();

        for (int seed = 10; seed < 30; seed++)
        {
            var a = new GameSimulation(villa, seed: seed, shuffleGhost: true);
            var b = new GameSimulation(villa, seed: seed, shuffleGhost: true);
            Assert.Equal(a.GhostPosition, b.GhostPosition);
            Assert.False(villa.SafeZone.Contains(a.GhostPosition), $"Seed {seed} spawned ghost inside SafeZone!");
            starts.Add($"{a.GhostPosition.x:F2},{a.GhostPosition.y:F2}");
        }

        Assert.True(starts.Count >= 3, $"Expected >= 3 distinct ghost start waypoints across 20 seeds, got {starts.Count}.");
    }
}
