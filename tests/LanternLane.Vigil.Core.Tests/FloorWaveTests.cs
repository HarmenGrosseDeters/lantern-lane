using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The wave of the bell-ringer's hammer in the floor: where it breaks a slab stays up, and what that means for both of them.</summary>
public class FloorWaveTests(ITestOutputHelper output)
{
    /// <summary>She stands east of a pillar at (8.7, 3.6) and strikes; the hunter is far away in the west.</summary>
    private static DuelSimulation Struck(out DuelGhost bell, Vector2d? at = null)
    {
        var s = DuelSimulation.LowCrypt();
        bell = s.Ghosts[0];
        bell.Position = at ?? new Vector2d(11.4, 3.6);
        bell.Heading = Math.PI;
        bell.Knows = bell.Position;
        s.StartAttack(bell, GhostAttack.Toll);
        return s;
    }

    private static readonly DuelInput Still = new(Vector2d.Zero, new Vector2d(11, 3.6));

    private static void Run(DuelSimulation s, double seconds, DuelInput input, Action? each = null)
    {
        for (int i = 0; i < seconds * 60; i++) { s.Step(input); each?.Invoke(); }
    }

    [Fact]
    public void TheWave_LeavesASlabUp_InFrontOfThePillarsThatStopIt_WhenItGetsThere()
    {
        var s = Struck(out var bell);
        var foot = s.Level.Obstacles.Select(o => o.Polygon).ToList();
        int seen = 0;
        Run(s, 2.2, Still, () =>
        {
            if (s.Raised.Count == seen) return;
            seen = s.Raised.Count;
            var up = s.Raised[^1];
            double far = Math.Sqrt(foot.Min(p => p.Outer.DistanceSquared(up.At)));
            Assert.InRange(far, 0.8, 1.05);
            // it stands on her side of the stone, and the ring has just come there
            Assert.True(s.Level.HasLineOfSight(bell.Position, up.At));
            Assert.InRange(s.SoundRings[0].Radius - up.At.Distance(bell.Position), 0.9, 1.2);
        });
        Assert.InRange(seen, 2, 3);
        Assert.Contains(s.Raised, r => r.At.Distance(new Vector2d(10.2, 3.6)) < 0.15);
    }

    [Fact]
    public void BehindTheTomb_NothingRises()
    {
        // close to the tomb she stands south of it: the pillars north of it hear nothing
        var s = Struck(out _, new Vector2d(11, 5.3));
        Run(s, 2.2, Still);
        Assert.NotEmpty(s.Raised);
        Assert.All(s.Raised, r => Assert.True(r.At.y < 6.2, $"{r.At}"));
    }

    [Fact]
    public void NoMoreThanSix_AndNeverTwoInOnePlace()
    {
        var s = Struck(out var bell);
        foreach (var at in new Vector2d[] { new(11.4, 3.6), new(11.4, 10.4), new(6.3, 3.6), new(6.3, 10.4), new(15.7, 3.6), new(15.7, 10.4), new(11.4, 3.6) })
        {
            bell.Position = at;
            bell.Mood = GhostMood.Search;
            bell.Knows = at;
            s.StartAttack(bell, GhostAttack.Toll);
            Run(s, 2.0, Still, () =>
            {
                bell.Position = at;
                Assert.True(s.Raised.Count <= DuelSimulation.MostRaised);
                foreach (var a in s.Raised) Assert.DoesNotContain(s.Raised, b => b.Id > a.Id && a.At.Distance(b.At) < DuelSimulation.RaisedRadius * 1.5);
            });
        }
        Assert.Equal(DuelSimulation.MostRaised, s.Raised.Count);
    }

    [Fact]
    public void ASecondBlowFromTheSamePlace_RaisesNothingNew()
    {
        var s = Struck(out var bell);
        Run(s, 2.2, Still);
        var before = s.Raised.Select(r => r.Id).ToList();
        (bell.Position, bell.Mood) = (new Vector2d(11.4, 3.6), GhostMood.Search);
        s.StartAttack(bell, GhostAttack.Toll);
        Run(s, 2.0, Still);
        Assert.True(s.Attacks >= 2);
        Assert.Equal(before, s.Raised.Select(r => r.Id));
    }

    [Fact]
    public void WhoeverStandsStillOnASlab_DoesNotTrip()
    {
        var (s, bell, slab) = Lured();
        bell.Position = slab.At;
        Draw(s, bell, slab.At, 1.0, () => Assert.DoesNotContain(s.Events, e => e.Kind == DuelEventKind.Stumbled));
        Assert.Contains(slab, s.Raised);
    }

    /// <summary>A slab at (10.2, 3.6), she south of it, and a noise north of it.</summary>
    private static (DuelSimulation, DuelGhost, RaisedStone) Lured()
    {
        var s = Struck(out var bell);
        Run(s, 2.2, Still);
        var slab = s.Raised.MinBy(r => r.At.Distance(new Vector2d(10.2, 3.6)))!;
        bell.Position = slab.At + new Vector2d(0, -1.5);
        return (s, bell, slab);
    }

    private static void Draw(DuelSimulation s, DuelGhost bell, Vector2d to, double seconds, Action each)
    {
        for (int i = 0; i < seconds * 60; i++)
        {
            (bell.Knows, bell.KnowsAge, bell.Cooldown) = (to, 0, 1);
            s.Step(Still);
            each();
        }
    }

    [Fact]
    public void ANoiseBeyondTheSlab_MakesHerTrip_OnceAndNotAgainAtOnce()
    {
        var (s, bell, slab) = Lured();
        double hp = bell.Hp;
        int fell = 0, settled = 0;
        var beyond = slab.At + new Vector2d(0, 1.3);
        Draw(s, bell, beyond, 2.0, () =>
        {
            fell += s.Events.Count(e => e.Kind == DuelEventKind.Stumbled);
            settled += s.Events.Count(e => e.Kind == DuelEventKind.FloorSettled);
            if (fell == 1 && s.Events.Any(e => e.Kind == DuelEventKind.Stumbled)) Assert.Equal(GhostMood.Stunned, bell.Mood);
        });
        Assert.Equal((1, 1), (fell, settled));
        Assert.Equal(hp - DuelSimulation.StumbleHurt, bell.Hp, 6);
        Assert.DoesNotContain(slab, s.Raised);

        // the next one she feels with the hammer
        var other = s.Raised[0];
        var past = other.Way.Perp * 1.5;
        bell.Position = other.At + past;
        bool over = false;
        Draw(s, bell, other.At - past, 2.0, () =>
        {
            over |= s.RaisedUnder(bell.Position) == other;
            Assert.DoesNotContain(s.Events, e => e.Kind == DuelEventKind.Stumbled);
        });
        Assert.True(over);
        // and forgets it after a while
        bell.Position = new Vector2d(11.0, 1.2);
        Draw(s, bell, bell.Position, DuelSimulation.StumbleRest, () => { });
        bell.Position = other.At + past;
        Draw(s, bell, other.At - past, 2.0, () => fell += s.Events.Count(e => e.Kind == DuelEventKind.Stumbled));
        Assert.Equal(2, fell);
    }

    [Fact]
    public void ForTheHunter_ItIsSlowAndLoud_EvenWithTheLanternClosed()
    {
        double Crossed(bool over, out bool heard)
        {
            var (s, bell, slab) = Lured();
            bell.Position = slab.At + new Vector2d(3.4, 0.6);
            var from = slab.At + (over ? new Vector2d(0, -0.6) : new Vector2d(2.0, -1.4));
            s.Hunter = from;
            heard = false;
            for (int i = 0; i < 60; i++)
            {
                (bell.Knows, bell.KnowsAge, bell.Cooldown) = (new Vector2d(18, 7), 5, 9);
                s.Step(new DuelInput(new Vector2d(0, 1), s.Hunter + new Vector2d(0, 3), ShutterHeld: true));
                heard |= bell.KnowsAge < 0.02;
            }
            return s.Hunter.y - from.y;
        }

        double rough = Crossed(true, out bool heardRough), level = Crossed(false, out bool heardLevel);
        Assert.True(heardRough);
        Assert.False(heardLevel);
        Assert.InRange(rough / level, 0.55, 0.9);
    }

    [Fact]
    public void SixtyFights_SheTripsNowAndThen_AndTheTrickAloneDoesNotWin()
    {
        var wrong = new List<string>();
        foreach (var (name, bot, least, most) in new (string, DuelBots.Bot, int, int)[]
        {
            ("Adapting", BellRingerBots.BellAdapting, 39, 54), ("LureAndMix", BellRingerBots.LureAndMix, 39, 54), ("Late", BellRingerBots.LateInexact, 30, 54), ("OnlyOverSlabs", BellRingerBots.OnlyOverSlabs, 0, 24)
        })
        {
            var all = Enumerable.Range(1, 60).AsParallel().Select(i =>
            {
                int trips = 0, up = 0;
                var r = DuelBots.Play((s, d, m) =>
                {
                    trips += s.Events.Count(e => e.Kind == DuelEventKind.Stumbled);
                    up += s.Events.Count(e => e.Kind == DuelEventKind.FloorRaised);
                    return bot(s, d, m);
                }, (uint)i, 120, null, seed => DuelSimulation.LowCrypt(seed: seed));
                return (r.Won, r.Lost, r.Time, trips, up);
            }).ToArray();
            int won = all.Count(a => a.Won);
            output.WriteLine($"{name}: won {won}/60, open {all.Count(a => !a.Won && !a.Lost)}, {all.Average(a => a.Time):0} s, trips {all.Average(a => a.trips):0.0}, slabs {all.Average(a => a.up):0.0}");
            if (won < least || won > most) wrong.Add($"{name} wins {won}");
            // whoever fights as usual sees it now and then, whoever plays for it often
            if (name == "Late" && all.Average(a => a.trips) is < 0.2 or > 1.5 || name == "OnlyOverSlabs" && all.Average(a => a.trips) < 1) wrong.Add($"{name}: trips {all.Average(a => a.trips):0.0}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
