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
    [InlineData(BlowKind.High, "duck middle back")]
    [InlineData(BlowKind.Low, "low back")]
    [InlineData(BlowKind.Thrust, "middle duck")]
    [InlineData(BlowKind.Chop, "high back")]
    public void Each_blow_is_met_by_its_answers_and_no_others(BlowKind blow, string works)
    {
        var good = works.Split(' ');
        foreach (var apart in new[] { 1.2, 1.35, 1.5 })
            foreach (var answer in new[] { "nothing", "duck", "back", "high", "middle", "low" })
            {
                var got = Play(apart, blow, Answer(answer));
                bool saved = got is "missed" or "stopped";
                Assert.True(saved == good.Contains(answer), $"{blow} at {apart} m answered by {answer}: {got}");
            }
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

    [Fact]
    public void A_blade_passing_a_thin_part_within_one_step_is_not_lost()
    {
        var hits = new ExactHits();
        var still = new Body();
        still.Set(Moves.Guard, 0, 1);
        var (head, tail) = still.Bones[(int)Part.ForearmL];
        var at = (head + tail) * 0.5;
        // a blade along x, moved across the forearm from 30 cm before it to 30 cm behind it
        Body Blade(double y)
        {
            var b = new Body();
            b.Set(new Pose(new Vector3d(-(y - 0.04), 0.0, at.z), Pose.Way(0, 0)), at.x - 0.5, 1);
            return b;
        }
        var from = Blade(at.y - 0.3);
        var to = Blade(at.y + 0.3);
        Assert.True(Math.Abs(from.BladeBase.y - to.BladeBase.y) > 0.2);
        Assert.NotNull(hits.Blow(from, to, still, still));
        Assert.Null(hits.Blow(from, from, still, still));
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
        Assert.InRange(Wins(s => new DuelMind(s) { Reaction = 20, Mistakes = 0.1 }), 0.65, 0.9);
    }
}
