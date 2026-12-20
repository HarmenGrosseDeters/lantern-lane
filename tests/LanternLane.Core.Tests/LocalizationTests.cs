using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public sealed class LocalizationTests
{
    [Fact]
    public void Catalog_HasDistinctNonEmptyGermanNames_ForEveryClueTrapAndGhost()
    {
        var ghostNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in GhostCatalog.All)
        {
            string deName = GhostCatalog.GhostDisplayName(g, GameLanguage.De);
            string deDesc = GhostCatalog.GhostPersonality(g, GameLanguage.De);
            Assert.False(string.IsNullOrWhiteSpace(deName));
            Assert.False(string.IsNullOrWhiteSpace(deDesc));
            Assert.NotEqual(g.Personality, deDesc);
            Assert.True(ghostNames.Add(deName), $"Duplicate German ghost name: {deName}");
        }

        foreach (var c in GhostCatalog.AllClues)
        {
            string de = GhostCatalog.ClueDisplayName(c, GameLanguage.De);
            Assert.False(string.IsNullOrWhiteSpace(de));
            Assert.NotEqual(GhostCatalog.ClueDisplayName(c, GameLanguage.En), de);
        }

        foreach (var t in GhostCatalog.AllTraps)
        {
            string de = GhostCatalog.TrapDisplayName(t, GameLanguage.De);
            Assert.False(string.IsNullOrWhiteSpace(de));
            Assert.NotEqual(GhostCatalog.TrapDisplayName(t, GameLanguage.En), de);
        }

        Assert.Equal("im Glockennetz", GameText.TrapInPhrase(TrapKind.BellNet, GameLanguage.De));
        Assert.Equal("in der Prismen-Lichtfalle", GameText.TrapInPhrase(TrapKind.PrismLight, GameLanguage.De));
        Assert.Equal("im Klangglas", GameText.TrapInPhrase(TrapKind.ChimeJar, GameLanguage.De));
    }

    [Fact]
    public void SetLanguage_SwitchesSnapshotAndEventsWithoutMutatingSimulationState()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 2026, shuffleGhost: false, forcedGhostId: "dustwick");
        Assert.Equal(GameLanguage.En, sim.Language);

        int navBefore = sim.NavMesh.BuildVersion;
        var enSnap = sim.BuildSnapshot();
        Assert.Equal("Lantern Lane Manor (8 Rooms)", enSnap.FloorName);
        Assert.Equal("Front Hallway", enSnap.Rooms.Single(r => r.Id == "hallway").DisplayName);
        Assert.Equal("Dustwick", enSnap.Ghost.Name);
        Assert.Equal("Bell-Net Trap", enSnap.Trap.Name);

        sim.SetLanguage(GameLanguage.De);
        var deSnap = sim.BuildSnapshot();
        Assert.Equal(navBefore, deSnap.NavMeshVersion);
        Assert.Equal("Villa Laternenweg (8 Räume)", deSnap.FloorName);
        Assert.Equal("Eingangshalle", deSnap.Rooms.Single(r => r.Id == "hallway").DisplayName);
        Assert.Equal("Wintergarten", deSnap.Rooms.Single(r => r.Id == "conservatory").DisplayName);
        Assert.Equal("Kleiderschrank", deSnap.HidingSpots.Single(h => h.Id == "hide_wardrobe").Label);
        Assert.Equal("Staubwicht", deSnap.Ghost.Name);
        Assert.Equal("Glockennetz", deSnap.Trap.Name);
        Assert.Equal("Leuchter", deSnap.Players[0].Name);
        Assert.Equal("Tüftler", deSnap.Players[1].Name);
        Assert.Contains("Erkunde 8 Räume", deSnap.RecentEvents[^1].Message);

        // Dynamic book order rune uses German color names & initials (Rubin, Moos, Bernstein).
        string enOrderSym = GameText.BookOrderSymbol(new[] { "Ruby", "Moss", "Amber" }, GameLanguage.En);
        string deOrderSym = GameText.BookOrderSymbol(new[] { "Ruby", "Moss", "Amber" }, GameLanguage.De);
        Assert.Equal("R·M·A", enOrderSym);
        Assert.Equal("R·M·B", deOrderSym);
        Assert.Contains("Buchreihenfolge:", deSnap.UvRunes.Single(r => r.Id == "rune_cons").HintText);

        // German action events
        sim.SetDoorBarred("door_hp", true);
        Assert.Contains("verriegelt", sim.BuildSnapshot().RecentEvents[^1].Message);

        sim.SelectTrap(TrapKind.PrismLight);
        Assert.Contains("Prismen-Lichtfalle", sim.BuildSnapshot().RecentEvents[^1].Message);

        sim.DropSaltLine(new Vector2d(14.0, 4.0), Vector2d.AxisY);
        Assert.Contains("Salzlinie", sim.BuildSnapshot().RecentEvents[^1].Message);

        sim.SetMusicBox(true, new Vector2d(14.0, 4.0));
        Assert.Contains("Spieluhr", sim.BuildSnapshot().RecentEvents[^1].Message);

        sim.RepairFuseBox();
        Assert.Contains("Sicherung repariert", sim.BuildSnapshot().RecentEvents[^1].Message);

        // Switching back to English restores snapshot names cleanly.
        sim.SetLanguage(GameLanguage.En);
        var backSnap = sim.BuildSnapshot();
        Assert.Equal("Lantern Lane Manor (8 Rooms)", backSnap.FloorName);
        Assert.Equal("Dustwick", backSnap.Ghost.Name);
        Assert.Equal("Lighter", backSnap.Players[0].Name);
    }
}
