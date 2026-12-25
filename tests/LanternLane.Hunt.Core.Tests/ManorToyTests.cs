using System;
using System.Collections.Generic;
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
            foreach (var l in sim.Lamps) l.Lit = true; // with "use" a dark lamp beside it goes first
            Step(sim);
            Assert.Equal(id, sim.ToyAt(toy.Room, toy.X));
            Assert.True(sim.BuildPrompts(sim.Player1).Any(p => p.TextDe == "Anstupsen"), $"toy {id} in {sim.Rooms[toy.Room].NameDe} at {toy.X}: " + string.Join(" | ", sim.BuildPrompts(sim.Player1).Select(p => p.TextDe)));
            string before = World(sim);
            Step(sim, new VillaV2PlayerInput(UsePressed: true));
            Assert.Equal(id, sim.ActiveToy);
            Assert.Equal(before, World(sim));
        }
    }

    /// <summary>
    /// Every playful thing of every open room, on every night, tapped from the left and from the right, with the ways
    /// shut and open, alone and as the second child. A twin that walks the same way without the poke must end up in
    /// exactly the same hunt: no door, secret, lamp, lever or trap.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Tap_OnAnyToy_PokesIt_AndDoesNothingElse(int night)
    {
        var wrong = new List<string>();
        for (int id = 0; id < Night(night).ToyCount; id++)
            foreach (double from in new[] { -4.0, 4.0 })
            foreach (bool open in new[] { false, true })
            foreach (bool second in new[] { false, true })
            {
                var sim = Night(night);
                if (sim.Toy(id) is not { } toy || !sim.IsRoomOpenThisNight(toy.Room)) continue;
                var twin = Night(night);
                foreach (var s in new[] { sim, twin })
                {
                    if (open)
                        foreach (var l in s.Links)
                            if (l.Kind != "BelfryGate") (l.IsOpen, l.DoorAnim, l.SlideFraction) = (true, 1.0, 1.0);
                    foreach (var c in new[] { s.Player1, s.Player2 })
                        (c.RoomId, c.PrevRoomId, c.X, c.PrevX) = (toy.Room, toy.Room, Math.Clamp(toy.X + from, 2.0, 26.0), Math.Clamp(toy.X + from, 2.0, 26.0));
                    s.StepFixed(new VillaV2FrameInput(default, default, second), computeRenderVisibility: false);
                }
                var me = second ? sim.Player2 : sim.Player1;
                var tap = new TapPilot();
                tap.Tap(sim, me, toy.X, toy.Y);
                bool answered = false;
                for (int t = 0; t < 360; t++)
                {
                    var move = tap.Step(sim, me, sim.Settings.FixedDt);
                    var still = move with { PokePressed = false };
                    sim.StepFixed(second ? new VillaV2FrameInput(default, move, true) : new VillaV2FrameInput(move, default), computeRenderVisibility: false);
                    twin.StepFixed(second ? new VillaV2FrameInput(default, still, true) : new VillaV2FrameInput(still, default), computeRenderVisibility: false);
                    answered |= sim.ActiveToy == id;
                }
                if (!answered || me.RoomId != toy.Room || sim.ComputeDeterminismHash() != twin.ComputeDeterminismHash())
                    wrong.Add($"toy {id} room {toy.Room} x={toy.X} from {from} open={open} second={second}: answered={answered} room={me.RoomId}");
            }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The playful things hang close to doors and signs: those must still lead out.</summary>
    [Fact]
    public void Toys_DoNotTakeTheTapOfAnyWayOut()
    {
        var sim = Night(5);
        var layout = sim.Layout;
        for (int i = 0; i < sim.ToyCount; i++)
        {
            if (sim.Toy(i) is not { } toy) continue;
            foreach (var l in sim.Links.Where(l => l.ConnectsRoom(toy.Room)))
            {
                var box = DoorPlaces.Opening(layout, l, toy.Room);
                double x = (box.Left + box.Right) / 2, y = Math.Max(0.0, (box.Bottom + box.Top) / 2);
                Assert.False(Math.Abs(x - toy.X) <= 0.9 && Math.Abs(y - toy.Y) <= 1.0, $"toy {i} covers way {l.Id} in room {toy.Room}");
            }
        }
    }

    [Fact]
    public void PokingAgain_SaysTheNextLine_TheLastOneIsTheSurprise()
    {
        var sim = Night(1);
        var toy = ManorSimulation.Toys[0];
        sim.Player1.X = toy.X;
        foreach (var l in sim.Lamps) l.Lit = true;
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
