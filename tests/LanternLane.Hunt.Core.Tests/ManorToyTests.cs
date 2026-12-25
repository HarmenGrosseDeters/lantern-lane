using System.Linq;
using LanternLane.Hunt.Core;
using Xunit;

namespace LanternLane.Hunt.Core.Tests;

public sealed class ManorToyTests
{
    private static ManorSimulation Night(int night)
    {
        var sim = new ManorSimulation(seed: 77, nightNumber: night);
        return sim;
    }

    private static string World(ManorSimulation s) => string.Join("|", s.Player1.RoomId, s.SettingTrapSpotId, s.SlidingLinkId, s.TrapsCarried,
        string.Join("", s.Links.Select(l => l.IsOpen ? 1 : 0)), string.Join("", s.Lamps.Select(l => l.Lit ? 1 : 0)), s.GhostRoomId, s.GhostPhase);

    private static void Step(ManorSimulation sim, VillaV2PlayerInput p1 = default) =>
        sim.StepFixed(new VillaV2FrameInput(p1, default), computeRenderVisibility: false);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void EveryToy_AnswersUse_AndChangesNothingElse(int night)
    {
        for (int id = 0; id < Night(night).ToyCount; id++)
        {
            var sim = Night(night);
            var toy = sim.Toy(id)!;
            sim.Player1.RoomId = toy.Room;
            sim.Player1.X = toy.X;
            Step(sim);
            Assert.Equal(id, sim.ToyAt(toy.Room, toy.X));
            Assert.True(sim.BuildPrompts(sim.Player1).Any(p => p.TextDe == "Anstupsen"), $"toy {id} in {sim.Rooms[toy.Room].NameDe} at {toy.X}: " + string.Join(" | ", sim.BuildPrompts(sim.Player1).Select(p => p.TextDe)));
            string before = World(sim);
            Step(sim, new VillaV2PlayerInput(UsePressed: true));
            Assert.Equal(id, sim.ActiveToy);
            Assert.Equal(before, World(sim));
        }
    }

    [Fact]
    public void Tap_WalksToTheToy_AndPokesIt_WithoutLeavingTheRoomOrSettingATrap()
    {
        var sim = Night(1);
        var tap = new TapPilot();
        for (int id = 0; id < ManorSimulation.Toys.Length; id++)
        {
            var toy = ManorSimulation.Toys[id];
            if (!sim.IsRoomOpenThisNight(toy.Room)) continue;
            sim = Night(1);
            sim.Player1.RoomId = toy.Room;
            sim.Player1.X = toy.X > 14 ? toy.X - 3 : toy.X + 3;
            tap.Reset();
            tap.Tap(sim, sim.Player1, toy.X, toy.Y);
            for (int t = 0; t < 240 && sim.ActiveToy < 0; t++) Step(sim, tap.Step(sim, sim.Player1, sim.Settings.FixedDt));
            Assert.True(sim.ActiveToy == id, $"toy {id} in {sim.Rooms[toy.Room].NameDe} did not answer a tap");
            Assert.Equal(toy.Room, sim.Player1.RoomId);
            Assert.Equal(-1, sim.SettingTrapSpotId);
        }
    }

    [Fact]
    public void PokingAgain_SaysTheNextLine_TheLastOneIsTheSurprise()
    {
        var sim = Night(1);
        var toy = ManorSimulation.Toys[0];
        sim.Player1.X = toy.X;
        for (int line = 0; line <= toy.Lines.Length; line++)
        {
            Step(sim, new VillaV2PlayerInput(UsePressed: true));
            Assert.Equal(line % toy.Lines.Length, sim.ToyLine);
            for (int t = 0; t < 60; t++) Step(sim);
        }
        for (int t = 0; t < 60 * 4; t++) Step(sim);
        Assert.Equal(-1, sim.ActiveToy);
    }

    [Fact]
    public void Glimpse_ShowsTheNextNightsGhost_NeverTheWitch()
    {
        for (int night = 1; night <= 6; night++)
        {
            var sim = Night(night);
            double shown = 0;
            for (int t = 0; t < 60 * 40; t++)
            {
                Step(sim);
                if (sim.TeaserAge >= 0) shown += sim.Settings.FixedDt;
            }
            if (night < 5)
            {
                Assert.Equal(sim.Layout.Nights[night].GhostKey, sim.TeaserGhostKey);
                Assert.InRange(shown, 1.0, 2 * ManorSimulation.TeaserSec + 0.1);
            }
            else Assert.Equal(0.0, shown);
        }
    }

    [Fact]
    public void Doll_SitsThereOnlyBeforeHerOwnNight()
    {
        for (int night = 1; night <= 6; night++)
            Assert.Equal(night < 6, Night(night).OrdinaryDoll != null);
    }
}
