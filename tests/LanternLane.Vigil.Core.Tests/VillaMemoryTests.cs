using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class VillaMemoryTests
{
    [Fact]
    public void WhoWaitsInTheHall_FollowsWhatTheHunterHasDone()
    {
        var m = new VillaMemory();
        Assert.Equal(VillaMemory.Waits.Helper, m.InHall);
        m.WonInHall(m.InHall);
        Assert.Equal(VillaMemory.Waits.Nobody, m.InHall);
        m.ConservatoryQuiet = true;
        Assert.Equal(VillaMemory.Waits.Nobody, m.InHall);
        m.LibraryQuiet = true;
        Assert.Equal(VillaMemory.Waits.Kuster, m.InHall);
        Assert.False(m.KusterFled);
        m.WonInHall(m.InHall);
        Assert.True(m.KusterFled);
        Assert.Equal(VillaMemory.Waits.Nobody, m.InHall);
    }

    [Theory]
    [InlineData("front")]
    [InlineData("conservatory")]
    [InlineData("library")]
    public void ComingThroughADoorOfTheHall_WakesNobody_AndTheSameDoorLeadsOutAgain(string door)
    {
        var (at, facing) = EntranceHall.Arrival(door)!.Value;
        // on the first visit nobody comes from the conservatory: the way there leads past the shade
        foreach (bool first in door == "front" ? new[] { true, false } : new[] { false })
        {
            var s = EntranceHall.Enter(door, 1, beaten: false, first: first);
            for (int i = 0; i < 60; i++)
            {
                s.Step(new DuelInput(Vector2d.Zero, at + facing));
                Assert.False(EntranceHall.Wake(s), $"first {first}");
            }
            Assert.Null(EntranceHall.Through(s.Hunter, unbolted: true));
            for (int i = 0; i < 120 && EntranceHall.Through(s.Hunter, unbolted: true) == null; i++) s.Step(new DuelInput(-facing, at + facing));
            Assert.Equal(door, EntranceHall.Through(s.Hunter, unbolted: true));
            // bolted, the library's door is a wall
            Assert.Equal(door == "library" ? null : door, EntranceHall.Through(s.Hunter));
        }
    }

    [Theory]
    [InlineData(0.4)]
    [InlineData(1.5)]
    [InlineData(2.5)]
    public void OnTheFirstVisit_NobodySlipsPastTheHelperIntoTheConservatory(double y)
    {
        var s = EntranceHall.Enter("front", 1, beaten: false, first: true);
        bool woke = false;
        for (int i = 0; i < 900 && EntranceHall.Through(s.Hunter) == null && !woke; i++)
        {
            var to = s.Hunter.x < 15 ? new Vector2d(s.Hunter.x < 2.5 ? 3 : 16, y) : new Vector2d(19, 2.5);
            s.Step(new DuelInput((to - s.Hunter).Normalized, to));
            woke = EntranceHall.Wake(s);
        }
        Assert.True(woke, $"at {s.Hunter}");
        Assert.All(s.Ghosts, g => Assert.False(g.Asleep));
    }

    [Fact]
    public void Conservatory_SleepsUntilTheHunterReachesTheNave_AndThenFightsAsAlways()
    {
        var s = Conservatory.WalkIn(3, beaten: false);
        for (int i = 0; i < 240; i++) { s.Step(new DuelInput(Vector2d.Zero, new Vector2d(6, 6))); Assert.False(Conservatory.Wake(s)); }
        Assert.All(s.Ghosts, g => Assert.True(g.Asleep));
        Assert.All(s.Ghosts, g => Assert.Contains(g.Position, Conservatory.LurkerStarts.Append(Conservatory.MothStart)));
        int woke = 0;
        for (int i = 0; i < 900 && s.HitsTaken == 0; i++)
        {
            s.Step(new DuelInput(s.Hunter.y > 8 ? -Vector2d.AxisY : Vector2d.Zero, new Vector2d(6, 0)));
            if (Conservatory.Wake(s)) { woke++; Assert.InRange(s.Hunter.y, Conservatory.WakesSouthOf - 0.2, Conservatory.WakesSouthOf); }
        }
        Assert.Equal(1, woke);
        Assert.True(s.HitsTaken > 0, "they do not come");
    }

    [Fact]
    public void Conservatory_NobodySlipsPastThemUpTheStair_AndTheTerraceOpensOnceItIsQuiet()
    {
        var s = Conservatory.WalkIn(3, beaten: false);
        bool woke = false;
        // round the end of the wall, as far north as it goes
        foreach (var to in new Vector2d[] { new(6.9, 13.2), new(10, 13.3), new(10, 18.5), new(11.8, Conservatory.TerraceDoorY) })
            for (int i = 0; i < 400 && s.Hunter.Distance(to) > 0.15; i++)
            {
                s.Step(new DuelInput((to - s.Hunter).Normalized, to));
                woke |= Conservatory.Wake(s);
                if (s.Hunter.y > 14 && s.Hunter.x > Conservatory.WallWestX) Assert.True(woke, $"at {s.Hunter}");
            }
        Assert.True(woke);

        var quiet = Conservatory.WalkIn(3, beaten: true);
        quiet.Hunter = s.Hunter = new Vector2d(11.6, Conservatory.TerraceDoorY);
        Assert.Null(Conservatory.Through(s));
        Assert.Equal("terrace", Conservatory.Through(quiet));
        quiet.Hunter = new(0.4, Conservatory.ConservatoryDoorY);
        Assert.Equal("conservatory", Conservatory.Through(quiet));
    }

    [Fact]
    public void Conservatory_OnceQuiet_IsEmpty_AndAfterADefeatTheFightBeginsInTheNave()
    {
        Assert.Empty(Conservatory.WalkIn(1, beaten: true).Ghosts);
        var again = Conservatory.WalkIn(1, beaten: false, again: true);
        Assert.Equal(Conservatory.FightStart, again.Hunter);
        Assert.Equal(new[] { false, true, true }, again.Ghosts.Select(g => g.Asleep));
    }

    [Fact]
    public void APieceOfPlate_GoesAlongIntoTheNextRoom_AndTheBestOneCounts()
    {
        var memory = new VillaMemory();
        Assert.Equal(0, memory.Dress(Conservatory.WalkIn(1, beaten: true)).ArmourShare);
        memory.Wear(0.15);
        memory.Wear(0.08);
        Assert.Equal(0.15, memory.Dress(Conservatory.WalkIn(1, beaten: true)).ArmourShare);
        Assert.Equal(0, new VillaMemory().Armour);
    }

    [Fact]
    public void QuietCamera_AtBothDoors_KeepsItsDistance()
    {
        var view = Conservatory.Quiet();
        foreach (var h in new Vector2d[] { new(0.36, Conservatory.ConservatoryDoorY), new(Conservatory.Width - 0.36, Conservatory.TerraceDoorY) })
            Assert.True(view.Choose(h, view.HeadingAt(h)).Back > 4, $"at {h}");
    }

    [Fact]
    public void QuietCamera_NeverStandsInsideAColumn()
    {
        var view = Conservatory.Quiet();
        foreach (var c in Conservatory.Columns)
            for (double y = c.y + 1; y < 13; y += 0.1)
            {
                var h = new Vector2d(c.x, y);
                double back = view.Choose(h, view.HeadingAt(h)).Back;
                Assert.True((h - new Vector2d(0, back)).Distance(c) > Conservatory.ColumnRadius + 0.2, $"hunter at {h}, camera {back:0.0} m behind");
            }
    }
}
