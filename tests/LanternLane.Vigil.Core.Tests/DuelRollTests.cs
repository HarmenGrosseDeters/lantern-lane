using LanternLane.Vigil.Core.Exact;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The roll and the jump: nothing protects in them but being somewhere else.</summary>
public class DuelRollTests
{
    /// <summary>Whether the blow hits the second fighter, who presses roll or jump so many steps before the strike begins.</summary>
    private static bool Hit(BlowKind blow, double apart, bool roll, int walk, int before)
    {
        var d = new ExactDuel(apart);
        int at = (int)Math.Round(Moves.Of(blow).Windup * 60) - before;
        for (int i = 0; i < 150; i++)
        {
            d.Step(new Intent(Blow: i == 0 ? blow : BlowKind.None), new Intent(walk, Roll: roll && i == at, Jump: !roll && i == at));
            if (d.Events.Any(e => e.Kind == ExactEventKind.Hit && e.Who == 1)) return true;
        }
        return false;
    }

    [Theory]
    // under the sweep at the neck
    [InlineData(BlowKind.High, true, 1, 9, false)]
    // over the sweep at the legs
    [InlineData(BlowKind.Low, false, 0, 6, false)]
    // the thrust goes along the line one rolls or jumps in
    [InlineData(BlowKind.Thrust, true, 1, 6, true)]
    [InlineData(BlowKind.Thrust, false, 0, 9, true)]
    // jumping does nothing against what comes from above or at the neck
    [InlineData(BlowKind.Chop, false, 0, 9, true)]
    [InlineData(BlowKind.High, false, 0, 9, true)]
    // nor is a roll safe when begun far too early: one is up again when the blade arrives
    [InlineData(BlowKind.Low, true, 1, 30, true)]
    public void A_blow_misses_only_where_the_body_is_not(BlowKind blow, bool roll, int walk, int before, bool hit)
    {
        Assert.Equal(hit, Hit(blow, 1.2, roll, walk, before));
    }

    [Fact]
    public void A_roll_keeps_to_the_floor_and_a_jump_leaves_it()
    {
        var d = new ExactDuel(2.6);
        double Lowest() => Math.Min(d.Fighters[0].Body.BladeTip.z, d.Fighters[0].Body.Bones.Min(b => Math.Min(b.Head.z, b.Tail.z)));
        double Highest() => d.Fighters[0].Body.Bones.Max(b => Math.Max(b.Head.z, b.Tail.z));
        d.Step(new Intent(Roll: true), new());
        double top = double.MaxValue, low = double.MaxValue;
        for (int i = 0; i < 40; i++)
        {
            d.Step(new(), new());
            (top, low) = (Math.Min(top, Highest()), Math.Min(low, Lowest()));
        }
        Assert.InRange(top, 0.4, 1.0);
        Assert.True(low > -0.05, $"through the floor: {low}");
        Assert.Equal(FighterState.Ready, d.Fighters[0].State);
        Assert.InRange(d.Fighters[0].X, -0.2, 0.2);
        d.Step(new Intent(Jump: true), new());
        double up = 0;
        for (int i = 0; i < 45; i++)
        {
            d.Step(new(), new());
            up = Math.Max(up, Lowest());
        }
        Assert.InRange(up, 0.45, 1.0);
        Assert.InRange(Lowest(), -0.02, 0.12);
    }

    [Fact]
    public void A_press_shortly_before_one_is_free_still_counts_and_an_old_one_does_not()
    {
        bool Jumps(int pressedAt)
        {
            var d = new ExactDuel();
            bool jumped = false;
            for (int i = 0; i < 150; i++)
            {
                d.Step(new Intent(Blow: i == 0 ? BlowKind.High : BlowKind.None, Jump: i == pressedAt), new());
                jumped |= d.Events.Any(e => e.Kind == ExactEventKind.Jump);
            }
            return jumped;
        }
        // the blow takes 36 + 13 + 33 steps
        Assert.True(Jumps(75));
        Assert.False(Jumps(50));
    }

    [Fact]
    public void A_blow_that_only_just_misses_makes_the_next_one_quick()
    {
        foreach (var rewarded in new[] { true, false })
        {
            // just beyond the reach of the chop
            double apart = Enumerable.Range(0, 100).Select(i => 1.45 + i * 0.01).First(a => !Hit(BlowKind.Chop, a, false, 0, -200));
            var d = new ExactDuel(apart);
            d.Fighters[1].Rewarded = rewarded;
            int near = 0;
            for (int i = 0; i < 100; i++)
            {
                d.Step(new Intent(Blow: i == 0 ? BlowKind.Chop : BlowKind.None), new());
                near += d.Events.Count(e => e.Kind == ExactEventKind.Near && e.Who == 1);
            }
            Assert.Equal(rewarded ? 1 : 0, near);
            int steps = 0;
            d.Step(new(), new Intent(Blow: BlowKind.High));
            while (d.Fighters[1].State == FighterState.Windup) { d.Step(new(), new()); steps++; }
            Assert.InRange(steps, rewarded ? 16 : 34, rewarded ? 20 : 38);
        }
    }

    [Fact]
    public void A_slimmer_body_is_missed_where_a_fuller_one_is_hit()
    {
        double Reach(double girth)
        {
            var hits = new ExactHits();
            var still = new Body();
            still.Set(Moves.Guard, 0, 1);
            var head = still.Bones[(int)Part.Neck].Head;
            // a level blade from the side whose point ends short of the neck by ever less
            for (double short_ = 0.3; short_ > -0.3; short_ -= 0.002)
            {
                var b = new Body();
                b.Set(new Pose(new g3.Vector3d(0.0, 0.0, head.z), Pose.Way(0, 0)), head.x - Body.BladeLong - 0.25 - short_, 1);
                if (hits.Blow(b, b, still, still, girth) != null) return short_;
            }
            return double.NaN;
        }
        Assert.True(Reach(1.1) - Reach(0.9) > 0.008);
    }

    // rolling all the time is no way to win, nor is it better to answer every blow with a roll than to guard
    [Fact]
    public void Rolling_all_the_time_does_not_win()
    {
        double Wins(Func<uint, DuelMind> player)
        {
            int won = 0;
            for (uint k = 0; k < 200; k++)
            {
                var school = new DuelSchool(k + 1000, DuelSchool.Master);
                var me = player(k + 1);
                for (int i = 0; i < 3600 && !school.Duel.Over; i++) school.Step(me.Act(school.Duel, 0));
                if (school.Duel.Fighters[1].State == FighterState.Down && school.Duel.Fighters[0].State != FighterState.Down) won++;
            }
            return won / 200.0;
        }
        Assert.InRange(Wins(s => new DuelMind(s) { Tumbles = true, Defends = false, Patience = 20 }), 0, 0.3);
        double guarding = Wins(s => new DuelMind(s) { Reaction = 20, Mistakes = 0.1 });
        Assert.True(Wins(s => new DuelMind(s) { RollsBack = 1, Reaction = 28 }) < guarding);
    }
}
