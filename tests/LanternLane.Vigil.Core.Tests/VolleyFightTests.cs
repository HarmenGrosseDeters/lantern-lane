using g3;
using LanternLane.Vigil.Core.Volley;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public class VolleyFightTests(ITestOutputHelper say)
{
    private static readonly VolleyInput Still = new(0, new Vector2d(20, 1.2), false, false, false);

    private static VolleyFight Empty(double x, int charge = 0)
    {
        var f = new VolleyFight(3, 0);
        f.Clear(x, charge);
        return f;
    }

    private static bool Run(VolleyFight f, int steps, Func<VolleyFight, VolleyInput> keys, Func<VolleyFight, bool> until)
    {
        for (int i = 0; i < steps; i++)
        {
            f.Step(keys(f));
            if (until(f)) return true;
        }
        return false;
    }

    private static (int Wins, int Kills, int ByFriends, double Time) Play(VolleyHabit habit, int fights)
    {
        int wins = 0, kills = 0, friends = 0;
        double time = 0;
        Parallel.For(0, fights, () => (0, 0, 0, 0.0), (i, _, sum) =>
        {
            var f = new VolleyFight((uint)i + 1);
            var bot = new VolleyBot(habit, (uint)i + 1);
            for (int s = 0; s < 60 * 240 && !f.Over; s++) f.Step(bot.Next(f));
            return (sum.Item1 + (f.Won ? 1 : 0), sum.Item2 + f.Kills, sum.Item3 + f.KillsByFriends, sum.Item4 + f.Clock);
        }, sum =>
        {
            Interlocked.Add(ref wins, sum.Item1);
            Interlocked.Add(ref kills, sum.Item2);
            Interlocked.Add(ref friends, sum.Item3);
            lock (typeof(VolleyFightTests)) time += sum.Item4;
        });
        return (wins, kills, friends, time / fights);
    }

    [Theory]
    [InlineData(VolleyHabit.Good, 65, 90)]
    [InlineData(VolleyHabit.Slow, 25, 60)]
    [InlineData(VolleyHabit.OnlyStrike, 0, 40)]
    [InlineData(VolleyHabit.OnlyParry, 0, 40)]
    [InlineData(VolleyHabit.ParryAndStrike, 0, 40)]
    [InlineData(VolleyHabit.VaultAndStrike, 0, 40)]
    [InlineData(VolleyHabit.RunAndStrike, 0, 40)]
    [InlineData(VolleyHabit.LaunchBlind, 0, 95)]
    public void PracticePlayers_WinAsOftenAsPlanned(VolleyHabit habit, int low, int high)
    {
        var (wins, kills, friends, time) = Play(habit, 200);
        say.WriteLine($"{habit}: {wins / 2.0} % won, {100.0 * friends / Math.Max(1, kills):F0} % by friends, {time:F0} s");
        Assert.InRange(wins / 2.0, low, high);
        if (habit == VolleyHabit.Good) Assert.True(friends * 3 >= kills, "too few enemies fall because of other enemies");
    }

    [Fact]
    public void SameSeedAndKeys_GiveTheSameFight()
    {
        VolleyFight One()
        {
            var f = new VolleyFight(11);
            var bot = new VolleyBot(VolleyHabit.Good, 11);
            for (int i = 0; i < 1500; i++) f.Step(bot.Next(f));
            return f;
        }
        var (a, b) = (One(), One());
        Assert.Equal(a.Hunter, b.Hunter);
        Assert.Equal(a.Lives, b.Lives);
        Assert.Equal(a.Enemies.Select(e => e.At), b.Enemies.Select(e => e.At));
    }

    [Fact]
    public void LitBlow_ThrowsOneIntoTheOther_WhoIsBusy()
    {
        var f = Empty(6, 1);
        var near = f.Add(VolleyKind.Bearer, 7.5, VolleyState.Stagger);
        var far = f.Add(VolleyKind.Bearer, 10.5, VolleyState.Stagger);
        far.Time = -5;   // stays open
        near.Time = -5;
        Assert.True(Run(f, 90, x => Still with { Strike = true }, x => far.Hp < far.MaxHp));
        Assert.Equal(0, f.Charge);
    }

    [Fact]
    public void WhoeverIsFreeAndSeesItComing_GetsOutOfTheWay()
    {
        var f = Empty(3, 1);
        var near = f.Add(VolleyKind.Bearer, 4.5, VolleyState.Stagger);
        near.Time = -5;
        var far = f.Add(VolleyKind.Hound, 11.5, VolleyState.Move);
        far.Rest = 9;
        Assert.True(Run(f, 90, x => Still with { Strike = true, Aim = new Vector2d(20, 6) }, x => far.State == VolleyState.Evade));
        Assert.Equal(far.MaxHp, far.Hp);
    }

    [Fact]
    public void ALitBlowThatMisses_KeepsItsLight()
    {
        var f = Empty(6, 2);
        f.Add(VolleyKind.Guard, 14, VolleyState.Stagger).Time = -9;
        Run(f, 40, x => Still with { Strike = true }, _ => false);
        Assert.Equal(2, f.Charge);
    }

    [Fact]
    public void TheSweep_HitsWhoStands_AndPassesUnderWhoVaults()
    {
        VolleyFight With(bool vault)
        {
            var f = Empty(6);
            f.Add(VolleyKind.Guard, 7.9, VolleyState.Move).Rest = 0;
            var g = f.Enemies[0];
            Run(f, 200, x => Still with { Vault = vault && g.State == VolleyState.Windup && g.Time > VolleyFight.WindupOf(g.Kind) - 0.12 }, x => g.State == VolleyState.Recover && x.Hold == 0 || x.Events.Exists(e => e.Kind == VolleyEventKind.Hurt));
            say.WriteLine($"vault {vault}: feet at {f.Hunter.y:F2} m, guard {g.State} {g.Time:F2}");
            return f;
        }
        Assert.Contains(With(false).Events, e => e.Kind == VolleyEventKind.Hurt);
        Assert.DoesNotContain(With(true).Events, e => e.Kind == VolleyEventKind.Hurt);
    }

    [Fact]
    public void AParry_LightsTheStaff_AndTurnsTheHoundAway()
    {
        var f = Empty(9);
        var h = f.Add(VolleyKind.Hound, 6, VolleyState.Move);
        h.Rest = 0;
        Assert.True(Run(f, 400, x => Still with { Parry = h.State == VolleyState.Attack && Math.Abs(h.At.x - x.Hunter.x) < 1.8 }, x => x.Charge == 1));
        Assert.Equal(VolleyState.Flying, h.State);
        Assert.True(h.Speed.x > 0, "it flies where the player points");
    }

    [Fact]
    public void FireThatIsParried_BurstsAmongTheEnemies()
    {
        var f = Empty(4);
        var b = f.Add(VolleyKind.Bearer, 10, VolleyState.Move);
        b.Rest = 0;
        Assert.True(Run(f, 400, x => Still with { Parry = x.Fires.Exists(o => !o.Returned && o.At.x - x.Hunter.x < 1.2) }, x => b.Hp < b.MaxHp || !b.Alive));
        Assert.Equal(1, f.Parries);
    }

    [Fact]
    public void BlowsNeverLandAllAtOnce()
    {
        int close = 0, all = 0;
        for (uint seed = 1; seed <= 40; seed++)
        {
            var f = new VolleyFight(seed, 3);
            // nobody answers, so that every planned blow arrives; more lives than usual do not matter for the rhythm
            for (int i = 0; i < 60 * 20 && !f.Over; i++) f.Step(Still with { Walk = Math.Sin(i * 0.02) });
            f.Landings.Sort();
            for (int i = 1; i < f.Landings.Count; i++)
            {
                all++;
                if (f.Landings[i] - f.Landings[i - 1] < 0.25) close++;
            }
        }
        say.WriteLine($"{close} of {all} blows closer than a quarter second to the one before");
        Assert.True(all > 100);
        Assert.True(close * 20 <= all);
    }

    [Fact]
    public void NobodyLeavesThePlace()
    {
        for (uint seed = 1; seed <= 30; seed++)
        {
            var f = new VolleyFight(seed);
            var bot = new VolleyBot(VolleyHabit.Good, seed);
            for (int i = 0; i < 60 * 90 && !f.Over; i++)
            {
                f.Step(bot.Next(f));
                Assert.InRange(f.Hunter.x, 0, VolleyFight.Width);
                foreach (var e in f.Enemies.Where(e => e.State != VolleyState.Enter))
                {
                    Assert.InRange(e.At.x, 0, VolleyFight.Width);
                    Assert.True(e.At.y >= 0 && double.IsFinite(e.At.y));
                }
            }
        }
    }
}
