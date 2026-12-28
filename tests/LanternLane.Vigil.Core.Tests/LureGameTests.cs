using g3;
using LanternLane.Vigil.Core.Lure;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public class LureGameTests(ITestOutputHelper say)
{
    private static (int Wins, double Time, double Out) Play(LureHabit habit, LurePlace place, int games, double most)
    {
        int wins = 0;
        double time = 0, outs = 0;
        object gate = new();
        Parallel.For(0, games, i =>
        {
            var g = new LureGame((uint)i + 1, place);
            var bot = new LureBot(habit, (uint)i + 1);
            while (!g.Over && g.Clock < most) g.Step(bot.Next(g));
            lock (gate) { wins += g.Won ? 1 : 0; outs += g.TimesOut; if (g.Won) time += g.Clock; }
        });
        return (wins, wins > 0 ? time / wins : 0, outs / games);
    }

    private static void Run(LureGame g, double seconds, LureInput keys = default)
    {
        for (int i = 0; i < seconds * 60; i++) g.Step(keys);
    }

    private static bool Until(LureGame g, Func<LureGame, bool> done, double seconds = 30, Func<LureGame, LureInput>? keys = null)
    {
        for (int i = 0; i < seconds * 60; i++) { g.Step(keys?.Invoke(g) ?? default); if (done(g)) return true; }
        return false;
    }

    [Theory]
    [InlineData(LureHabit.Bell, 80, 97)]
    [InlineData(LureHabit.BellSlow, 45, 80)]
    [InlineData(LureHabit.OnlyStrike, 0, 10)]
    [InlineData(LureHabit.OnlyRope, 0, 10)]
    [InlineData(LureHabit.OnlyDark, 0, 10)]
    public void Cellar_PracticePlayers_WinAsOftenAsPlanned(LureHabit habit, int low, int high)
    {
        var (wins, time, outs) = Play(habit, LurePlace.Cellar, 200, 300);
        say.WriteLine($"{habit}: {wins / 2.0:F1} % in {time:F0} s, lantern out {outs:F1} times");
        Assert.InRange(wins / 2.0, low, high);
    }

    [Theory]
    [InlineData(LureHabit.StepAndStab, 10, 60)]
    [InlineData(LureHabit.LanternAnywhere, 0, 20)]
    public void Cellar_WithoutTheBell_WorksButTakesLonger(LureHabit habit, int low, int high)
    {
        var bell = Play(LureHabit.Bell, LurePlace.Cellar, 200, 300);
        var (wins, time, outs) = Play(habit, LurePlace.Cellar, 200, 300);
        say.WriteLine($"{habit}: {wins / 2.0:F1} % in {time:F0} s, lantern out {outs:F1} times; with the bell {bell.Time:F0} s");
        Assert.InRange(wins / 2.0, low, high);
        Assert.True(wins == 0 || time > bell.Time * 1.35);
    }

    [Theory]
    [InlineData(LureHabit.Screen, 95, 100)]
    [InlineData(LureHabit.LureAway, 60, 100)]
    [InlineData(LureHabit.JustLight, 0, 10)]
    public void DiningRoom_IsSolvedByHidingOrLuring_NotByWaiting(LureHabit habit, int low, int high)
    {
        var (wins, time, outs) = Play(habit, LurePlace.DiningRoom, 200, 120);
        say.WriteLine($"{habit}: {wins / 2.0:F1} % in {time:F0} s, lantern out {outs:F1} times");
        Assert.InRange(wins / 2.0, low, high);
    }

    [Fact]
    public void AScreen_ThrowsAShadow_AndInItHeSeesNothing()
    {
        var g = new LureGame(1, LurePlace.DiningRoom);
        var screen = g.Screens[0];
        var lamp = g.Lamps[0].At;
        Assert.False(g.Clear(new Vector2d(9, LureGame.EyeHeight), lamp));
        Assert.True(g.Clear(new Vector2d(screen.X - 0.5, LureGame.EyeHeight), lamp));
        // over the edge: a light can be seen from a place high enough
        Assert.True(g.Clear(new Vector2d(screen.X + 0.5, 4), lamp));
    }

    [Fact]
    public void ClosedLantern_LetsHimWalkPast()
    {
        var g = new LureGame(1, LurePlace.Cellar);
        g.Step(new LureInput(0, Shutter: true));
        g.Put(9, 11);
        Run(g, 20);
        Assert.Equal(LureGame.MaxFlames, g.Flames);
        Assert.Null(g.Seen);
    }

    [Fact]
    public void LanternUnderTheBell_BringsHim_AndTheBellBringsHimToHisKnees()
    {
        var g = new LureGame(1, LurePlace.Cellar);
        g.Put(LureGame.BellX, 13);
        g.Step(new LureInput(0, Use: true));
        Assert.False(g.Carried);
        Assert.True(Until(g, x => Math.Abs(x.Hunter - LureGame.RopeX) < 0.3, 3, _ => new LureInput(-1)));
        Assert.True(Until(g, x => x.State == KeeperState.Snuff));
        g.Step(new LureInput(0, Use: true));
        Assert.True(Until(g, x => x.State == KeeperState.Kneel, 1));
        Assert.True(g.Flame);
        Assert.True(g.KeeperLit);
        // the iron in front, and the back
        g.Put(g.Keeper + 1.1 * g.KeeperSide, g.Keeper, g.KeeperSide);
        Until(g, x => x.Events.Any(e => e.Kind == LureEventKind.Iron), 1, _ => new LureInput(0, Strike: true));
        Assert.Equal(LureGame.MaxHp, g.Hp);
        g.Put(g.Keeper - 1.1 * g.KeeperSide, g.Keeper, g.KeeperSide);
        Assert.True(Until(g, x => x.Hp < LureGame.MaxHp, 2, _ => new LureInput(0, Strike: true)));
    }

    [Fact]
    public void InTheDark_HeIsSmoke()
    {
        var g = new LureGame(1, LurePlace.Cellar);
        g.Step(new LureInput(0, Shutter: true));
        g.Put(12, 11, -1);
        Assert.True(Until(g, x => x.Events.Any(e => e.Kind == LureEventKind.ThroughSmoke), 1, _ => new LureInput(-0.01, Strike: true)));
        Assert.Equal(LureGame.MaxHp, g.Hp);
    }

    [Fact]
    public void AFreshlySnuffedWick_CannotBeLitAtOnce()
    {
        var g = new LureGame(1, LurePlace.DiningRoom);
        Assert.True(Until(g, x => x.Events.Any(e => e.Kind == LureEventKind.LampOut)));
        g.Put(g.Lamps[1].At.x, g.Keeper);
        Assert.NotEqual(LureUse.LightLamp, g.Use);
        Run(g, 3.2);
        Assert.Equal(LureUse.LightLamp, g.Use);
    }

    [Fact]
    public void SameSeedAndKeys_GiveTheSameGame()
    {
        (double, double, int) Once()
        {
            var g = new LureGame(5, LurePlace.Cellar);
            var bot = new LureBot(LureHabit.Bell, 5);
            for (int i = 0; i < 1500; i++) g.Step(bot.Next(g));
            return (g.Hunter, g.Keeper, g.Hp);
        }
        Assert.Equal(Once(), Once());
    }
}
