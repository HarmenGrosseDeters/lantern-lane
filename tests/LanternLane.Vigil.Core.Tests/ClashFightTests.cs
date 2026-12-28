using g3;
using LanternLane.Vigil.Core.Clash;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>What docs/vigil/clash-trial.md promises about the duel.</summary>
public sealed class ClashFightTests
{
    private static double Wins(ClashHabit habit, int fights = 200)
    {
        int won = 0;
        Parallel.For(0, fights, i => { if (ClashBot.Play(habit, (uint)i + 1).Won) Interlocked.Increment(ref won); });
        return 100.0 * won / fights;
    }

    [Theory]
    [InlineData(ClashHabit.Good, 65, 90)]
    [InlineData(ClashHabit.Slow, 20, 50)]
    public void Varied_play_wins_often_enough_and_not_always(ClashHabit habit, double least, double most) => Assert.InRange(Wins(habit), least, most);

    [Theory]
    [InlineData(ClashHabit.OnlyStrike)]
    [InlineData(ClashHabit.OnlyHeavy)]
    [InlineData(ClashHabit.OnlyGuard)]
    [InlineData(ClashHabit.HammerGuard)]
    [InlineData(ClashHabit.HopAndStrike)]
    [InlineData(ClashHabit.HopDashInTurn)]
    [InlineData(ClashHabit.DashAndStrike)]
    [InlineData(ClashHabit.ThrustOnly)]
    public void One_thing_again_and_again_does_not_win(ClashHabit habit) => Assert.InRange(Wins(habit), 0, 40);

    /// <summary>
    /// Two fights are the same up to some step, then the keys differ. The guard must go on doing exactly the same until his eyes can have seen it.
    /// </summary>
    [Fact]
    public void The_guard_never_answers_a_key()
    {
        var others = new[]
        {
            new ClashKeys(Strike: true), new ClashKeys(Guard: true), new ClashKeys(Walk: 1, Dodge: true), new ClashKeys(Walk: -1, Dodge: true), new ClashKeys(Heal: true), new ClashKeys(Walk: -1)
        };
        int compared = 0, later = 0;
        for (uint seed = 1; seed <= 12; seed++)
            for (int at = 40; at < 900; at += 37)
            {
                var other = others[(at + seed) % others.Length];
                var (a, b) = (new ClashFight(seed), new ClashFight(seed));
                var (one, two) = (new ClashBot(ClashHabit.Good, seed), new ClashBot(ClashHabit.Good, seed));
                for (int i = 0; i < at && !a.Over; i++) { a.Pass(one.Next(a)); b.Pass(two.Next(b)); }
                if (a.Over) break;
                for (int i = 0; i < Mind.Late + 30; i++)
                {
                    a.Pass(default);
                    b.Pass(other);
                    // what touches him he feels at once, and what pushes him moves him
                    if (a.Events.Concat(b.Events).Any(Touches) || Apart(a) < ClashFight.Between + 0.02 || Apart(b) < ClashFight.Between + 0.02) break;
                    bool same = a.Guard.Clip == b.Guard.Clip && a.Guard.Side == b.Guard.Side && a.Guard.X == b.Guard.X && a.Guard.Time == b.Guard.Time;
                    if (i < Mind.Late) { Assert.True(same, $"seed {seed}, step {at}: he answered after {i} steps"); compared++; }
                    else if (!same) { later++; break; }
                }
            }
        Assert.True(compared > 1000, $"only {compared} steps were compared");
        Assert.True(later > 10, "he never answered at all, so the test shows nothing");
        static double Apart(ClashFight f) => Math.Abs(f.Hunter.X - f.Guard.X);
        static bool Touches(ClashEvent e) => e.What is not (ClashHappened.Swing or ClashHappened.HeavySwing or ClashHappened.Dodged or ClashHappened.Windup or ClashHappened.Charged or ClashHappened.Healed
            or ClashHappened.Learned or ClashHappened.Landed);
    }

    [Fact]
    public void His_blows_can_be_seen_coming()
    {
        foreach (var blow in GuardMoves.Blows) Assert.True(blow.Clip.Active.From >= (blow == GuardMoves.Back ? 0.32 : 0.42), blow.Clip.Name);
    }

    /// <summary>He strikes at a hunter who stands still; the button goes down so many seconds before the blade is there.</summary>
    [Theory]
    [InlineData(0.08, ClashHappened.Parried)]
    [InlineData(0.35, ClashHappened.Held)]
    [InlineData(-1, ClashHappened.Hurt)]
    public void A_guard_throws_back_only_in_its_first_moment(double early, ClashHappened expected)
    {
        int seen = 0;
        for (uint seed = 1; seed <= 30; seed++)
        {
            var f = new ClashFight(seed);
            // first without any key, to learn when the first blow lands
            while (!f.Events.Any(e => e.What is ClashHappened.Hurt or ClashHappened.Rammed) && f.Clock < 20) f.Pass(default);
            if (!f.Events.Any(e => e.What == ClashHappened.Hurt)) continue;
            double lands = f.Clock;
            f = new ClashFight(seed);
            var what = new List<ClashHappened>();
            while (f.Clock < lands + 0.12 && what.Count == 0)
            {
                f.Pass(new ClashKeys(Guard: early > 0 && f.Clock > lands - early));
                what.AddRange(f.Events.Select(e => e.What).Where(w => w is ClashHappened.Parried or ClashHappened.Held or ClashHappened.Hurt));
            }
            Assert.Equal(expected, Assert.Single(what));
            seen++;
        }
        Assert.True(seen >= 10, $"only {seen} blows");
    }

    [Fact]
    public void The_same_seed_and_keys_make_the_same_fight() => Assert.Equal(ClashBot.Play(ClashHabit.Good, 7), ClashBot.Play(ClashHabit.Good, 7));

    [Fact]
    public void Feet_that_carry_do_not_slide_and_no_movement_jumps()
    {
        for (uint seed = 1; seed <= 6; seed++)
        {
            var f = new ClashFight(seed);
            var bot = new ClashBot(ClashHabit.Good, seed);
            while (!f.Over && f.Clock < 60)
            {
                var keys = bot.Next(f);
                f.Pass(keys);
                if (f.Frozen) continue;
                foreach (var who in new[] { f.Hunter, f.Guard })
                {
                    if (who.Now.Of(Part.Own) <= 0 && who.Before.Of(Part.Own) <= 0)
                        foreach (var (was, now) in new[] { (who.FeetBefore.Near, who.Feet.Near), (who.FeetBefore.Far, who.Feet.Far) })
                            if (!was.Steps && !now.Steps) Assert.Equal(was.X, now.X, 9);
                    // seen from the figure itself, so that turning round does not count
                    var (a, b) = (Body.Of(who.Before, who.Build), Body.Of(who.Now, who.Build));
                    Assert.True(a.Hand.Distance(b.Hand) < 0.45, $"seed {seed} at {f.Clock:F2}: the hand jumps {a.Hand.Distance(b.Hand):F2} m in {who.Clip.Name}");
                    Assert.True(a.Hip.Distance(b.Hip) < 0.20, $"seed {seed} at {f.Clock:F2}: the hips jump {a.Hip.Distance(b.Hip):F2} m in {who.Clip.Name}");
                    Assert.True(b.Tip.y > -0.12, $"seed {seed} at {f.Clock:F2}: the blade is {-b.Tip.y:F2} m in the ground in {who.Clip.Name}");
                }
            }
        }
    }

    [Fact]
    public void A_blade_that_passes_between_two_steps_still_hits()
    {
        var body = Body.Of(HunterMoves.Stand.At(0), Build.Hunter).At(0, 1);
        Assert.True(body.From(new Vector2d(-2, 1.2), new Vector2d(2, 1.2)) < 0);
        Assert.True(body.From(new Vector2d(0.6, 1.2), new Vector2d(2, 1.2)) > 0);
        Assert.Equal(0, Body.Apart(new(0, 0), new(1, 1), new(0, 1), new(1, 0)));
        Assert.Equal(1, Body.Apart(new(0, 0), new(1, 0), new(0, 1), new(1, 1)), 12);
    }
}
