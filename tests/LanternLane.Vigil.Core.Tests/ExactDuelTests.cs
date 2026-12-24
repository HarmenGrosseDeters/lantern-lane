using g3;
using LanternLane.Vigil.Core.Exact;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The duel where a blow counts where the blade meets the body.</summary>
public class ExactDuelTests
{
    private static string Play(double apart, BlowKind blow, Intent answer, int delay = 12)
    {
        var d = new ExactDuel(apart);
        for (int i = 0; i < 110; i++)
        {
            d.Step(new Intent(Blow: i == 0 ? blow : BlowKind.None), i >= delay ? answer : new Intent());
            foreach (var e in d.Events)
                if (e.Kind == ExactEventKind.Hit) return e.Region.ToString();
                else if (e.Kind == ExactEventKind.Clash) return "stopped";
        }
        return "missed";
    }

    private static Intent Answer(string name) => name switch
    {
        "nothing" => new(),
        "duck" => new(Duck: true),
        "back" => new(Walk: -1),
        "high" => new(Guard: GuardKind.High),
        "middle" => new(Guard: GuardKind.Middle),
        _ => new(Guard: GuardKind.Low)
    };

    // every blow has answers that work and answers that do not, from close to the far end of its reach
    [Theory]
    [InlineData(BlowKind.High, "duck middle high back")]
    [InlineData(BlowKind.Low, "low back")]
    [InlineData(BlowKind.Thrust, "middle duck")]
    [InlineData(BlowKind.Chop, "high back")]
    public void Each_blow_is_met_by_its_answers_and_no_others(BlowKind blow, string works)
    {
        var good = works.Split(' ');
        foreach (var apart in new[] { 1.15, 1.35, 1.5, 1.7, 1.85, 2.05 })
            foreach (var answer in new[] { "nothing", "duck", "back", "high", "middle", "low" })
            {
                var got = Play(apart, blow, Answer(answer));
                bool saved = got is "missed" or "stopped";
                if (good.Contains(answer)) Assert.True(saved, $"{blow} at {apart} m answered by {answer}: {got}");
                // beyond close range a blow may fall short by itself
                else if (apart <= 1.5) Assert.False(saved, $"{blow} at {apart} m answered by {answer}: {got}");
            }
    }

    // pressed in time and at the right height, a guard holds: at any distance, whether one walks or ducks with it,
    // and however late before the blow leaves its wind-up
    [Theory]
    [InlineData(BlowKind.High, GuardKind.High)]
    [InlineData(BlowKind.High, GuardKind.Middle)]
    [InlineData(BlowKind.Low, GuardKind.Low)]
    [InlineData(BlowKind.Thrust, GuardKind.Middle)]
    [InlineData(BlowKind.Chop, GuardKind.High)]
    public void A_guard_in_time_and_at_the_right_height_always_holds(BlowKind blow, GuardKind guard)
    {
        Assert.True(Moves.Answers(guard, blow));
        int strike = (int)Math.Round(Moves.Of(blow).Windup * 60), stopped = 0;
        for (double apart = 0.95; apart <= 2.4; apart += 0.05)
            foreach (var (walk, duck) in new[] { (0, false), (1, false), (-1, false), (0, true) })
                foreach (var press in new[] { 0, strike - 6, strike - 1 })
                {
                    var (kind, _) = First(apart, blow, i => new Intent(walk, duck, i >= press ? guard : GuardKind.None));
                    Assert.False(kind == ExactEventKind.Hit, $"{blow} at {apart:F2} m, walk {walk}, duck {duck}, guard from step {press}");
                    if (kind == ExactEventKind.Clash) stopped++;
                }
        Assert.True(stopped > 100, $"only {stopped} stopped");
    }

    // where it does not hold, the hit says why
    [Fact]
    public void A_hit_says_what_was_missing()
    {
        Opening? Why(BlowKind blow, Func<int, Intent> me, double apart = 1.35) => First(apart, blow, me).Open;
        Assert.Equal(Opening.NoGuard, Why(BlowKind.Chop, _ => new()));
        Assert.Equal(Opening.WrongHeight, Why(BlowKind.Chop, _ => new(Guard: GuardKind.Low)));
        Assert.Equal(Opening.Late, Why(BlowKind.Chop, i => new(Guard: i >= 45 ? GuardKind.High : GuardKind.None)));
        Assert.Equal(Opening.OwnBlow, Why(BlowKind.Chop, i => new(Guard: GuardKind.High, Blow: i == 0 ? BlowKind.Chop : BlowKind.None)) );
    }

    // the two blades are seen to meet where the guard caught the blow
    [Fact]
    public void A_stopped_blow_shows_the_guard_on_the_blade()
    {
        foreach (var (blow, guard) in new[] { (BlowKind.High, GuardKind.High), (BlowKind.Thrust, GuardKind.Middle) })
            foreach (var apart in new[] { 1.15, 1.7, 2.15 })
            {
                var d = new ExactDuel(apart);
                for (int i = 0; i < 110; i++)
                {
                    d.Step(new Intent(Blow: i == 0 ? blow : BlowKind.None), new Intent(Guard: guard));
                    if (d.Events.All(e => e.Kind != ExactEventKind.Clash)) continue;
                    var at = d.Events.First(e => e.Kind == ExactEventKind.Clash).At;
                    double Off(Body b) => Math.Sqrt(new Segment3d(b.BladeBase, b.BladeTip).DistanceSquared(at));
                    Assert.True(Off(d.Fighters[0].Body) < 0.08, $"{blow} at {apart}: striker {Off(d.Fighters[0].Body):F2}");
                    Assert.True(Off(d.Fighters[1].Body) < 0.20, $"{blow} at {apart}: guard {Off(d.Fighters[1].Body):F2}");
                    break;
                }
            }
    }

    /// <summary>The first thing that comes of the second fighter's answer to one blow of the first.</summary>
    private static (ExactEventKind? Kind, Opening? Open) First(double apart, BlowKind blow, Func<int, Intent> answer)
    {
        var d = new ExactDuel(apart);
        for (int i = 0; i < 110; i++)
        {
            // for the answer "own blow", the one hit starts its blow first, so that it is in it when the other's arrives
            d.Step(new Intent(Blow: i == 0 ? blow : BlowKind.None), answer(i));
            foreach (var e in d.Events)
                if (e.Who == (e.Kind == ExactEventKind.Hit ? 1 : 0) && e.Kind is ExactEventKind.Hit or ExactEventKind.Clash)
                    return (e.Kind, e.Open);
        }
        return (null, null);
    }

    [Fact]
    public void Height_and_reach_decide_where_it_hits()
    {
        Assert.Equal("Leg", Play(1.35, BlowKind.Low, new()));
        Assert.Equal("Head", Play(1.35, BlowKind.Chop, new()));
        Assert.Equal("Torso", Play(1.35, BlowKind.High, new()));
        foreach (var blow in new[] { BlowKind.High, BlowKind.Low, BlowKind.Chop })
            Assert.Equal("missed", Play(2.4, blow, new()));
    }

    private static (Body Still, Func<double, Body> Blade) Forearm()
    {
        var still = new Body();
        still.Set(Moves.Guard, 0, 1);
        var (head, tail) = still.Bones[(int)Part.ForearmL];
        double at = (head + tail).x * 0.5, up = (head + tail).z * 0.5;
        // a blade turned flat, from a hand beside the body, so that its outer end passes the forearm
        Body Blade(double yaw)
        {
            var b = new Body();
            b.Set(new Pose(new Vector3d(0.2, 0.3, up), Pose.Way(yaw, 0)), at - 0.95, 1);
            return b;
        }
        return (still, Blade);
    }

    [Fact]
    public void A_blade_passing_a_thin_part_within_one_step_is_not_lost()
    {
        var hits = new ExactHits();
        var (still, blade) = Forearm();
        Assert.Null(hits.Blow(blade(0.6), blade(0.6), still, still));
        Assert.Null(hits.Blow(blade(1.5), blade(1.5), still, still));
        Assert.Equal(Part.ForearmL, hits.Blow(blade(0.6), blade(1.5), still, still)?.Part);
    }

    [Fact]
    public void A_blade_that_starts_deep_inside_a_part_counts()
    {
        var hits = new ExactHits();
        var (still, blade) = Forearm();
        var (head, tail) = still.Bones[(int)Part.ForearmL];
        var middle = (head + tail) * 0.5;
        // turn the blade until it lies through the middle of the forearm
        var yaw = Enumerable.Range(60, 90).Select(i => i / 100.0).MinBy(a => Math.Sqrt(new Segment3d(blade(a).BladeBase, blade(a).BladeTip).DistanceSquared(middle)));
        var through = blade(yaw);
        Assert.True(Math.Sqrt(new Segment3d(through.BladeBase, through.BladeTip).DistanceSquared(middle)) < 0.02);
        var contact = hits.Blow(through, through, still, still);
        Assert.Equal((Part.ForearmL, 0.0), (contact?.Part, contact?.Time));
    }

    // the thrust's lunge and its blade reach their end in the last step of the blow, which must still count
    [Fact]
    public void A_blow_counts_up_to_its_last_step()
    {
        Assert.Equal("Torso", Play(2.2, BlowKind.Thrust, new()));
    }

    [Fact]
    public void Standing_up_into_a_guard_does_not_duck_twice()
    {
        var d = new ExactDuel();
        for (int i = 0; i < 30; i++) d.Step(new Intent(Duck: true), new());
        for (int i = 0; i < 4; i++) d.Step(new Intent(Guard: GuardKind.High), new());
        Assert.True(d.Fighters[0].Pose.Crouch < 0.9, $"crouch {d.Fighters[0].Pose.Crouch}");
    }

    [Fact]
    public void The_same_fight_played_again_is_the_same()
    {
        List<string> Fight()
        {
            var log = new List<string>();
            var d = new ExactDuel();
            var a = new DuelMind(3);
            var b = new DuelMind(4);
            for (int i = 0; i < 1500 && !d.Over; i++)
            {
                d.Step(a.Act(d, 0), b.Act(d, 1));
                log.AddRange(d.Events.Select(e => $"{i} {e.Kind} {e.Who} {e.Part} {BitConverter.DoubleToInt64Bits(e.At.x)} {e.Damage}"));
            }
            return log;
        }
        var first = Fight();
        Assert.Contains(first, l => l.Contains("Hit"));
        Assert.Equal(first, Fight());
    }

    private static double Wins(Func<uint, DuelMind> player, int fights = 60)
    {
        int won = 0;
        for (uint k = 0; k < fights; k++)
        {
            var d = new ExactDuel();
            var me = player(k + 1);
            var shadow = DuelMind.Shadow(k + 1000);
            for (int i = 0; i < 60 * 60 && !d.Over; i++) d.Step(me.Act(d, 0), shadow.Act(d, 1));
            if (d.Fighters[0].State != FighterState.Down && d.Fighters[1].State == FighterState.Down) won++;
        }
        return (double)won / fights;
    }

    [Theory]
    [InlineData(BlowKind.High)]
    [InlineData(BlowKind.Low)]
    [InlineData(BlowKind.Thrust)]
    [InlineData(BlowKind.Chop)]
    public void One_blow_repeated_does_not_win(BlowKind blow) =>
        Assert.InRange(Wins(s => new DuelMind(s) { Only = blow, Defends = false, Patience = 10 }), 0, 0.4);

    [Theory]
    [InlineData(GuardKind.High)]
    [InlineData(GuardKind.Middle)]
    [InlineData(GuardKind.Low)]
    public void One_guard_held_does_not_win(GuardKind guard) =>
        Assert.InRange(Wins(s => new DuelMind(s) { OnlyGuard = guard }), 0, 0.4);

    [Fact]
    public void Waiting_does_not_win_and_reading_the_blows_does()
    {
        Assert.Equal(0, Wins(s => new DuelMind(s) { Attacks = false, Mistakes = 0 }));
        // late and not always right, as people are
        // as the game counts: the player a little slimmer than drawn, the shadow a little fuller
        int won = 0;
        for (uint k = 0; k < 200; k++)
        {
            var school = new DuelSchool(k + 1000, DuelSchool.Master);
            var me = new DuelMind(k + 1) { Reaction = 20, Mistakes = 0.1 };
            for (int i = 0; i < 60 * 60 && !school.Duel.Over; i++) school.Step(me.Act(school.Duel, 0));
            if (school.Duel.Fighters[0].State != FighterState.Down && school.Duel.Fighters[1].State == FighterState.Down) won++;
        }
        Assert.InRange(won / 200.0, 0.65, 0.9);
    }
}
