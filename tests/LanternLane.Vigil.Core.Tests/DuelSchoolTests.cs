using LanternLane.Vigil.Core.Exact;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The way into the exact duel: one blow at a time, then a slower fight.</summary>
public class DuelSchoolTests
{
    private static DuelMind Slow(uint seed) => new(seed) { Reaction = 36, Mistakes = 0.3 };

    private static void Run(DuelSchool school, Func<ExactDuel, Intent> me, int seconds, Action? each = null)
    {
        for (int i = 0; i < seconds * 60 && !school.Duel.Over; i++)
        {
            school.Step(me(school.Duel));
            each?.Invoke();
        }
    }

    [Fact]
    public void A_lesson_brings_only_its_blow_and_nobody_falls()
    {
        var school = new DuelSchool(1);
        var blows = new HashSet<BlowKind>();
        int hits = 0;
        Run(school, _ => new Intent(), 90, () =>
        {
            hits += school.Duel.Events.Count(e => e.Kind == ExactEventKind.Hit);
            var other = school.Duel.Fighters[1];
            if (other.Blow != BlowKind.None) blows.Add(other.Blow);
        });
        Assert.Equal(0, school.Stage);
        Assert.Equal(new[] { BlowKind.Chop }, blows);
        Assert.True(hits > 4, $"{hits} hits");
        Assert.False(school.Duel.Over);
    }

    // stepping back is no answer to learn: the blows that fall short do not count, ducked or not
    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void Walking_away_does_not_pass_a_lesson(int stage, bool duck)
    {
        var school = new DuelSchool(1, stage);
        int blows = 0;
        // close in while it rests, step away as soon as a blow shows
        Run(school, d => new Intent(
                Walk: d.Fighters[1].State is FighterState.Windup or FighterState.Strike ? -1 : d.Apart > 1.5 ? 1 : 0,
                Duck: duck && d.Fighters[1].State == FighterState.Strike), 12,
            () => blows += school.Duel.Events.Count(e => e.Kind == ExactEventKind.Swing && e.Who == 1));
        // (the wall behind is not reached in this time; with the back to it one cannot walk away any more)
        Assert.True(blows >= 3, $"{blows} blows");
        Assert.Equal((stage, 0), (school.Stage, school.Met));
    }

    [Fact]
    public void Three_blows_met_bring_the_next_one_up_to_the_first_fight()
    {
        for (uint k = 0; k < 20; k++)
        {
            var school = new DuelSchool(k);
            var me = Slow(k + 1);
            var seen = new List<int> { 0 };
            Run(school, d => school.Teaching ? me.Act(d, 0) : new Intent(), 240, () => { if (seen[^1] != school.Stage) seen.Add(school.Stage); });
            Assert.Equal(new[] { 0, 1, 2, 3, DuelSchool.FirstFight }, seen.ToArray());
        }
    }

    // the measure of the villa: the slow practice player at its first try
    [Fact]
    public void The_first_fight_can_be_won_at_the_first_try_and_the_shadow_as_it_is_is_hard()
    {
        double Wins(int stage)
        {
            int won = 0;
            for (uint k = 0; k < 200; k++)
            {
                var school = new DuelSchool(k + 1000, stage);
                var me = Slow(k + 1);
                Run(school, d => me.Act(d, 0), 60);
                if (school.Duel.Fighters[1].State == FighterState.Down && school.Duel.Fighters[0].State != FighterState.Down) won++;
            }
            return won / 200.0;
        }
        Assert.InRange(Wins(DuelSchool.FirstFight), 0.7, 0.95);
        Assert.InRange(Wins(DuelSchool.Master), 0.2, 0.5);
    }

    // the shadow sees through a blow that keeps coming, in the first fight already
    [Theory]
    [InlineData(BlowKind.High)]
    [InlineData(BlowKind.Low)]
    [InlineData(BlowKind.Thrust)]
    [InlineData(BlowKind.Chop)]
    public void One_blow_repeated_does_not_win_either_fight(BlowKind blow)
    {
        foreach (int stage in new[] { DuelSchool.FirstFight, DuelSchool.Master })
        {
            int won = 0;
            for (uint k = 0; k < 200; k++)
            {
                var school = new DuelSchool(k + 1000, stage);
                var me = new DuelMind(k + 1) { Only = blow, Defends = false, Patience = 10 };
                Run(school, d => me.Act(d, 0), 60);
                if (school.Duel.Fighters[1].State == FighterState.Down && school.Duel.Fighters[0].State != FighterState.Down) won++;
            }
            Assert.InRange(won / 200.0, 0, 0.35);
        }
    }
}
