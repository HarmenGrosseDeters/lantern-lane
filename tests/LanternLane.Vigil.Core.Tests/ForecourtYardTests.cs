using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;
using Yard = LanternLane.Vigil.Core.Villa.Forecourt;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The first fight of the game: the ghost from the well, and the locked door behind it.</summary>
public class ForecourtYardTests
{
    private const int Fights = 24;

    /// <summary>The hunter walks to the well and stands while the ghost climbs; then the player takes over.</summary>
    private static (ForecourtYard, DuelSimulation) Meet(uint seed, bool teach)
    {
        var yard = new ForecourtYard();
        var s = yard.Enter("arch", seed, beaten: false, teach);
        for (int i = 0; i < 1200 && s.Ghosts[0].Asleep; i++)
        {
            var go = yard.Climbing(s) == null ? (Yard.Well - s.Hunter).Normalized : Vector2d.Zero;
            s.Step(new DuelInput(go, Yard.Well));
            yard.Wake(s);
        }
        Assert.False(s.Ghosts[0].Asleep);
        return (yard, s);
    }

    private static DuelBots.Result[] Play(DuelBots.Bot bot, bool teach = false) =>
        Enumerable.Range(1, Fights).AsParallel().Select(i => DuelBots.Play(bot, (uint)i, 90, null, s => Meet(s, teach).Item2)).ToArray();

    /// <summary>Plays <paramref name="other"/>, and does what the card asks while the fight stands still for it.</summary>
    private static DuelBots.Bot Reading(DuelBots.Bot other) => (s, r, m) =>
    {
        if (s.Lessons is not { Waiting: true } t) return other(s, r, m);
        var at = s.Ghosts[0].Position;
        var side = (s.Hunter - at).Normalized.Perp;
        return t.Current == Lesson.Glare ? new(Vector2d.Zero, at, Glare: true) : new(side, at, Dodge: true);
    };

    [Fact]
    public void WhoFightsWithHeadWins_WhoStandsOrHammersDoesNot()
    {
        var varied = Play(DuelBots.Adapting);
        Assert.True(varied.Count(r => r.Won) >= Fights * 0.9, $"adapting wins {varied.Count(r => r.Won)}");
        Assert.DoesNotContain(Play(DuelBots.Idle), r => r.Won);
        Assert.DoesNotContain(Play(DuelBots.Mash), r => r.Won);
        Assert.DoesNotContain(Play(DuelBots.GlareAll), r => r.Won);
        Assert.True(Play(DuelBots.Always(Habit.Glare)).Count(r => r.Won) <= Fights / 4);
    }

    [Fact]
    public void WhileLearning_NobodyDies_AndTheLessonsEnd()
    {
        var idle = Play(DuelBots.Idle, teach: true);
        Assert.DoesNotContain(idle, r => r.Lost || r.Won);
        var varied = Play(Reading(DuelBots.Adapting), teach: true);
        Assert.All(varied, r => Assert.True(r.Won && r.Sim.Lessons!.Over));
    }

    [Theory]
    [InlineData(9, 5)]
    [InlineData(9, 11)]
    [InlineData(12.5, 2)]
    [InlineData(5, 14)]
    public void TheGhostClimbsOutBeforeAnybodyReachesTheDoor_AndCannotHurtMeanwhile(double x, double y)
    {
        var yard = new ForecourtYard();
        var s = yard.Enter("arch", 4, beaten: false);
        int woke = 0;
        for (int i = 0; i < 900; i++)
        {
            var to = new Vector2d(x, y) - s.Hunter;
            s.Step(new DuelInput(to.Length > 0.1 ? to.Normalized : Vector2d.Zero, new Vector2d(x, y)));
            if (yard.Wake(s)) woke++;
            if (yard.Climbing(s) != null) Assert.Equal(DuelSimulation.FullHp, s.Hp);
        }
        Assert.Equal(1, woke);
        var g = s.Ghosts[0];
        Assert.False(g.Asleep);
    }

    private static (ForecourtYard, DuelSimulation) AtTheDoor(bool quiet)
    {
        var yard = new ForecourtYard();
        var s = yard.Enter("arch", 2, beaten: false, teach: false);
        if (quiet) s.ImpactGhost(s.Ghosts[0], 1000);
        s.Hunter = new Vector2d(Yard.Width - 1.2, Yard.FrontY - 0.2);
        return (yard, s);
    }

    private static void Draw(ForecourtYard yard, DuelSimulation s, Vector2d from, Vector2d to)
    {
        for (int i = 0; i < 90; i++)
        {
            var aim = i < 6 ? from : i < 14 ? from + (to - from) * ((i - 5) / 8.0) : to;
            s.Step(new DuelInput(Vector2d.Zero, aim, CutHeld: i < 16));
            yard.Wake(s);
        }
    }

    [Fact]
    public void ADrawnCutAcrossTheDoorOpensIt_ATapOnlyNotches()
    {
        var (yard, s) = AtTheDoor(quiet: true);
        for (int i = 0; i < 40; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, new Vector2d(Yard.Width, Yard.FrontY), Strike: i == 1));
            yard.Wake(s);
        }
        Assert.False(yard.DoorBroken);
        Assert.True(yard.Notches > 0);
        Draw(yard, s, new Vector2d(Yard.Width - 0.3, Yard.FrontY - 1.1), new Vector2d(Yard.Width - 0.3, Yard.FrontY + 0.9));
        Assert.True(yard.DoorBroken);
        Assert.NotNull(yard.Stroke);
        Assert.Null(yard.Through(s));
        for (int i = 0; i < 90; i++) s.Step(new DuelInput(Vector2d.AxisX, s.Hunter + Vector2d.AxisX));
        Assert.Equal("front", yard.Through(s));
    }

    [Fact]
    public void AStrokeElsewhereOrWithTheGhostStillThereLeavesTheDoorShut()
    {
        var (yard, s) = AtTheDoor(quiet: true);
        Draw(yard, s, new Vector2d(Yard.Width - 2.4, Yard.FrontY - 1.1), new Vector2d(Yard.Width - 2.4, Yard.FrontY + 0.9));
        Assert.False(yard.DoorBroken);
        (yard, s) = AtTheDoor(quiet: false);
        Draw(yard, s, new Vector2d(Yard.Width - 0.3, Yard.FrontY - 1.1), new Vector2d(Yard.Width - 0.3, Yard.FrontY + 0.9));
        Assert.False(yard.DoorBroken);
    }

    [Fact]
    public void ABeatenYardStaysQuietAndOpen()
    {
        var yard = new ForecourtYard();
        var s = yard.Enter("front", 1, beaten: true);
        Assert.Empty(s.Ghosts);
        Assert.True(yard.DoorBroken);
        for (int i = 0; i < 120; i++) { s.Step(new DuelInput(Vector2d.AxisX, s.Hunter + Vector2d.AxisX)); Assert.False(yard.Wake(s)); }
        Assert.Equal("front", yard.Through(s));
    }
}
