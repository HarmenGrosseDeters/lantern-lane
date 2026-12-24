using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The moth that wants the lantern, and the lurker that keeps to the dark on its way.</summary>
public class MothTests(ITestOutputHelper output)
{
    private static DuelSimulation Alone(uint seed = 1) =>
        new(DuelRoom.Choir() with { Pillars = Array.Empty<LanternLane.Vigil.Core.Geometry.LevelObstacle>() }, seed, new[] { DuelGhost.Moth(new(9, 9), new(9, 2.6)) });

    private static DuelInput Still(DuelSimulation s) => new(Vector2d.Zero, s.Ghosts[0].Position);

    private static List<DuelEventKind> Until(DuelSimulation s, Func<bool> done, Func<DuelInput>? input = null, double seconds = 12)
    {
        var told = new List<DuelEventKind>();
        for (int i = 0; i < seconds * 60 && !done(); i++)
        {
            s.Step(input?.Invoke() ?? Still(s));
            told.AddRange(s.Events.Select(e => e.Kind));
        }
        Assert.True(done());
        return told;
    }

    [Fact]
    public void ItDivesIntoTheLantern_WhichBurnsLowAfterwards()
    {
        var s = Alone();
        var g = s.Ghosts[0];
        Until(s, () => g.Mood == GhostMood.Windup);
        Assert.True(g.Position.Distance(s.Hunter) > 1.7);
        int charge = s.Charge;
        Until(s, () => s.HitsTaken == 1, seconds: 2);
        Assert.True(s.Low > DuelSimulation.LowTime - 0.1);
        Assert.Equal(charge - 1, s.Charge);
    }

    [Fact]
    public void WhenTheLightGoesOutBeforeItArrives_ItFalls_AndTwoStrikesEndIt()
    {
        var s = Alone();
        var g = s.Ghosts[0];
        Until(s, () => g.Mood == GhostMood.Windup && g.Timer > 0.6);
        var told = Until(s, () => g.Mood == GhostMood.Stunned, () => Still(s) with { ShutterHeld = true }, 0.1);
        Assert.Contains(DuelEventKind.MothFell, told);
        Assert.False(s.IsSolid(g)); // in the dark nothing touches it
        int swings = 0;
        told = Until(s, () => !g.Alive, () =>
        {
            var to = g.Position - s.Hunter;
            bool near = to.Length < 1.7, strike = near && s.State == HunterState.Free;
            if (strike) swings++;
            return new(near ? Vector2d.Zero : to.Normalized, g.Position, Strike: strike);
        }, DuelSimulation.MothDown + 0.2);
        Assert.InRange(swings, 2, 3);
        Assert.Equal(0, s.HitsTaken);
        // the blink was meant for the moth: nobody is told that the charge was missing for a flash
        Assert.DoesNotContain(DuelEventKind.LanternEmpty, told);
        Assert.Equal(1, s.Charge);
    }

    [Fact]
    public void AlsoInTheMiddleOfTheDive_TheLightGoingOutMakesItFall()
    {
        var s = Alone();
        var g = s.Ghosts[0];
        Until(s, () => g.Mood == GhostMood.Attack);
        var told = Until(s, () => g.Mood == GhostMood.Stunned, () => Still(s) with { ShutterHeld = true }, 0.1);
        Assert.Contains(DuelEventKind.MothFell, told);
        Assert.Equal(0, s.HitsTaken);
    }

    [Fact]
    public void TheGlareDoesNotStopIt()
    {
        var s = Alone();
        var g = s.Ghosts[0];
        Until(s, () => g.Mood == GhostMood.Windup && g.Timer > g.Attack!.Windup - 0.03);
        var told = Until(s, () => s.HitsTaken == 1, () => Still(s) with { Glare = true }, 1);
        Assert.Contains(DuelEventKind.Glare, told);
        Assert.DoesNotContain(DuelEventKind.Glared, told);
    }

    [Fact]
    public void OnTheWingNoBladeTouchesIt_AfterADiveItDoes()
    {
        var s = Alone();
        var g = s.Ghosts[0];
        Until(s, () => g.Position.Distance(s.Hunter) < 3);
        // right beside it, again and again
        for (int i = 0; i < 40 && g.Mood == GhostMood.Hunt; i++)
        {
            s.Hunter = g.Position - new Vector2d(0, 0.9);
            s.Step(new DuelInput(Vector2d.Zero, g.Position, Strike: true));
        }
        Assert.Equal(g.MaxHp, g.Hp);
        Until(s, () => g.Mood == GhostMood.Recover, () => Still(s) with { Dodge = g.Mood == GhostMood.Windup && g.Timer > g.Attack!.Windup - 0.05, Move = new Vector2d(1, 0) });
        s.Hunter = g.Position - new Vector2d(0, 0.9);
        Until(s, () => g.Hp < g.MaxHp, () => new(Vector2d.Zero, g.Position, Strike: true), 0.6);
    }

    [Fact]
    public void ItFindsTheHunterBehindTheWallBetweenTheFloors_AlsoCloseToThatWall()
    {
        foreach (var hunter in new Vector2d[] { new(7.3, 20.0), new(7.3, 17.3), new(8.3, 17.1) })
        {
            var s = new DuelSimulation(Conservatory.Room(hunter), 1, new[] { DuelGhost.Moth(hunter.x < 8 ? new(9, 18.5) : new(6.5, 18.5), hunter) });
            Until(s, () => s.HitsTaken > 0, () => new(Vector2d.Zero, s.Hunter + new Vector2d(0, -1)), 25);
        }
    }

    [Fact]
    public void WhoeverStandsStillInTheConservatoryIsNotLeftInPeace()
    {
        int left = Enumerable.Range(1, 40).AsParallel().Count(i => DuelBots.Play(DuelBots.Idle, (uint)i, 120, null, s => Conservatory.Enter(s)) is { Lost: false });
        Assert.InRange(left, 0, 6); // 15 of 40 before lurkers gave up a shadow from which they cannot leap
    }

    [Fact]
    public void ALurkerKeepsToTheDarkOnItsWay()
    {
        var shares = Enumerable.Range(1, 40).AsParallel().Select(i =>
        {
            int lit = 0, all = 0;
            DuelBots.Play(DuelBots.Adapting, (uint)i, 90, (s, _) =>
            {
                foreach (var g in s.Ghosts.Where(g => g is { Kind: GhostKind.Lurker, Alive: true, Mood: GhostMood.Hunt } && g.Velocity.Length > 1 && s.Light.Open))
                {
                    all++;
                    if (s.Light.IsLit(g.Position)) lit++;
                }
            }, s => EntranceHall.Fight(s));
            return (lit, all);
        }).ToArray();
        double share = (double)shares.Sum(x => x.lit) / shares.Sum(x => x.all);
        output.WriteLine($"{share:P0} of its way through the light");
        Assert.InRange(share, 0.1, 0.49); // 56 % when it went straight
    }

    /// <summary>The older arenas were measured without all this, also the one with a loft.</summary>
    [Fact]
    public void InTheOldChoirALurkerWaitsAsItAlwaysDid()
    {
        for (uint seed = 1; seed <= 6; seed++)
        {
            bool lurked = false;
            DuelBots.Play(DuelBots.Adapting, seed, 60, (s, _) =>
            {
                foreach (var g in s.Ghosts.Where(g => g.Kind == GhostKind.Lurker))
                {
                    lurked = true;
                    Assert.Equal(0, g.Waited);
                    Assert.Null(g.Over);
                }
            }, s => new DuelSimulation(DuelRoom.ChoirWithLoft(), s));
            Assert.True(lurked);
        }
    }

    [Fact]
    public void TheHintNamesTheLantern_UntilItHasWorkedOnce()
    {
        var teacher = new ShadeTeacher();
        teacher.Stop();
        var s = Conservatory.Enter(3, lessons: teacher);
        s.ImpactGhost(s.Ghosts[0], 1000);
        Until(s, () => s.Ghosts.Any(g => g is { Alive: true, Asleep: false }), seconds: 0.5);
        Assert.StartsWith("{lantern}", teacher.Shown(s)?.Key);
        var moths = s.Ghosts.Skip(1).ToArray();
        Until(s, () => moths.Any(g => g.Mood == GhostMood.Windup && g.Timer > 0.5));
        Until(s, () => moths.Any(g => g.Mood == GhostMood.Stunned), () => Still(s) with { ShutterHeld = true }, 0.2);
        Assert.Equal("{blade}", teacher.Shown(s)?.Key);
        var down = moths.First(g => g.Mood == GhostMood.Stunned);
        Until(s, () => teacher.Shown(s) == null, () => new((down.Position - s.Hunter).Normalized * ((down.Position - s.Hunter).Length > 1.2 ? 1 : 0), down.Position, Strike: s.State == HunterState.Free), 2);
        Assert.Null(teacher.Shown(s));
    }

    [Fact]
    public void ClosingTheLanternIsTheAnswer_TheSlowPlayerWhoKnowsItIsHitMuchLess()
    {
        (int Won, double Hits) Play(DuelBots.Bot bot)
        {
            var all = Enumerable.Range(1, 60).AsParallel().Select(i => DuelBots.Play(bot, (uint)i, 120, null, s => Conservatory.Enter(s))).ToArray();
            return (all.Count(r => r.Won), all.Average(r => r.Hits));
        }
        var slow = DuelBots.Slow(Lesson.Dodge, Lesson.Strike, Lesson.Cut, Lesson.Glare);
        var (without, with) = (Play(slow), Play(DuelBots.Dimming(slow, 0.5)));
        output.WriteLine($"without {without}, with {with}");
        Assert.InRange(without.Won, 39, 54);
        Assert.InRange(with.Won, 56, 60);
        Assert.True(with.Hits < without.Hits * 0.65);
    }

    [Theory]
    [InlineData(Habit.DodgeBack)]
    [InlineData(Habit.Glare)]
    public void OneHabitAlone_ComesThroughMuchMoreHurtThanClosingTheLantern(Habit habit)
    {
        double Left(DuelBots.Bot bot) => Enumerable.Range(1, 60).AsParallel()
            .Select(i => DuelBots.Play(bot, (uint)i, 120, null, s => Conservatory.Enter(s))).Average(r => Math.Max(0, r.Hp));
        var (one, closes) = (Left(DuelBots.Always(habit)), Left(DuelBots.Dimming(DuelBots.Adapting, 1)));
        output.WriteLine($"{habit} {one:0}, closes the lantern {closes:0}");
        Assert.True(one < closes * 0.75);
    }

    [Fact]
    public void TheSameFightTwiceIsTheSame()
    {
        var a = DuelBots.Play(DuelBots.Dimming(DuelBots.Adapting), 5, 90, null, s => Conservatory.Enter(s));
        var b = DuelBots.Play(DuelBots.Dimming(DuelBots.Adapting), 5, 90, null, s => Conservatory.Enter(s));
        Assert.Equal((a.Time, a.Hp, a.Sim.Hunter.x, a.Sim.Hunter.y), (b.Time, b.Hp, b.Sim.Hunter.x, b.Sim.Hunter.y));
    }
}
