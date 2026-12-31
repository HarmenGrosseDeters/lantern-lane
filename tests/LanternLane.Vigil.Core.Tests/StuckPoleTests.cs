using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The Küster's pole stops at the pillars of the hall and can be cut there.</summary>
public class StuckPoleTests(ITestOutputHelper output)
{
    private static readonly Vector2d Stands = new(9.4, 5), East = new(12, 5);

    /// <summary>He stands two metres before the eastern pillar, the hunter half to the side of it: his swing starts on his right and meets the stone first.</summary>
    private static DuelSimulation Beside(double turn = 45, double from = 0)
    {
        double a = turn * Math.PI / 180;
        var room = EntranceHall.Room() with { Hunter = Stands + new Vector2d(from, 0) + new Vector2d(Math.Cos(a), Math.Sin(a)) * 1.7 };
        var s = EntranceHall.Fight(3, null, room);
        (s.Ghosts[0].Position, s.Ghosts[0].Cooldown) = (Stands + new Vector2d(from, 0), 99);
        return s;
    }

    private static DuelInput Still(DuelSimulation s) => new(Vector2d.Zero, s.Ghosts[0].Position);

    private static List<DuelEvent> Until(DuelSimulation s, Func<bool> done, Func<DuelInput>? input = null, double seconds = 4)
    {
        var told = new List<DuelEvent>();
        for (int i = 0; i < seconds * 60 && !done(); i++)
        {
            s.Step(input?.Invoke() ?? Still(s));
            told.AddRange(s.Events);
        }
        Assert.True(done());
        return told;
    }

    private static DuelSimulation Stuck()
    {
        var s = Beside();
        s.StartAttack(s.Ghosts[0], GhostAttack.Sweep);
        Until(s, () => s.Ghosts[0].Mood == GhostMood.Stuck);
        return s;
    }

    /// <summary>A stroke across the shaft at this share of the way from his hands to the stone, from beside it.</summary>
    private static void CutAt(DuelSimulation s, double share)
    {
        var shaft = s.Shaft(s.Ghosts[0])!.Value;
        var at = shaft.P0 + (shaft.P1 - shaft.P0) * share;
        var way = (at - s.Hunter).Normalized * 2.4;
        Until(s, () => s.State == HunterState.DrawCut, () => new(Vector2d.Zero, s.Hunter + way, CutHeld: true));
        Until(s, () => s.State == HunterState.Free, () => new(Vector2d.Zero, s.Hunter + way));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASwingEndsAtTheStone_AndWhoeverStandsBehindItIsSafe(bool stone)
    {
        var s = Beside();
        if (!stone)
        {
            s.Level.Obstacles.Single(o => o.Center.Distance(East) < 0.1).Active = false;
            s.Level.RebuildAll();
        }
        var g = s.Ghosts[0];
        s.StartAttack(g, GhostAttack.Sweep);
        Assert.Equal(!stone, s.WouldTouch(g)); // the marked ground says so before the blow
        var told = Until(s, () => g.Mood is GhostMood.Stuck or GhostMood.Recover);
        Assert.Equal(stone ? 0 : 1, s.HitsTaken);
        Assert.Equal(stone ? GhostMood.Stuck : GhostMood.Recover, g.Mood);
        if (!stone) return;
        Assert.Equal(DuelEventKind.PoleStuck, told.Single(e => e.Kind is DuelEventKind.PoleStuck).Kind);
        Assert.InRange(s.Level.Obstacles.Single(o => o.Id == g.StuckStone).Polygon.Outer.DistanceSquared(g.StuckAt), 0, 1e-12);
        double since = s.Time;
        Until(s, () => g.Mood != GhostMood.Stuck);
        Assert.InRange(s.Time - since, DuelSimulation.SticksFor - 0.05, DuelSimulation.SticksFor + 0.05);
        Assert.Equal(DuelSimulation.WholePole, g.Pole);
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(0.8)]
    public void TheShaftIsCutWhereTheStrokeCrossesIt_AndHeReachesSoMuchLessFar(double share)
    {
        var s = Stuck();
        var g = s.Ghosts[0];
        var shaft = s.Shaft(g)!.Value;
        double hp = g.Hp, there = (shaft.P0 + (shaft.P1 - shaft.P0) * share).Distance(g.Position);
        CutAt(s, share);
        Assert.InRange(g.Pole, there - 0.12, there + 0.12);
        var rest = Assert.Single(s.PoleRests);
        Assert.Equal(g.StuckStone, rest.Stone);
        Assert.InRange(rest.Cut.Distance(rest.In) + g.Pole, g.StuckAt.Distance(g.Position) - 0.05, g.StuckAt.Distance(g.Position) + 0.05);
        Assert.InRange(hp - g.Hp, 0, 12); // cutting the pole is not a blow against him
        foreach (var a in new[] { GhostAttack.Sweep, GhostAttack.HookLeft, GhostAttack.Slam })
        {
            s.StartAttack(g, a);
            Assert.True(g.Attack!.Reach < a.Reach - 0.2, $"{a.Shape} still reaches {g.Attack.Reach}");
        }
    }

    [Fact]
    public void WithoutAStuckPoleNothingIsCut()
    {
        var s = Beside();
        Assert.Null(s.Shaft(s.Ghosts[0]));
        var over = new Vector2d(East.x, s.Hunter.y);
        Until(s, () => s.State == HunterState.DrawCut, () => new(Vector2d.Zero, over, CutHeld: true));
        Until(s, () => s.State == HunterState.Free, () => new(Vector2d.Zero, over));
        Assert.Equal(DuelSimulation.WholePole, s.Ghosts[0].Pole);
        Assert.Empty(s.PoleRests);
    }

    /// <summary>A stroke drawn near him is usually drawn over his middle. One across the shaft is meant for the shaft.</summary>
    [Fact]
    public void AStrokeAcrossTheShaftGoesWhereItWasDrawn()
    {
        var s = Stuck();
        var shaft = s.Shaft(s.Ghosts[0])!.Value;
        var at = shaft.P0 + (shaft.P1 - shaft.P0) * 0.2 - s.Hunter;
        var across = (shaft.P1 - shaft.P0).Normalized.Perp * 0.4;
        Assert.Equal((at - across, at + across), s.Pulled(at - across, at + across));
        Until(s, () => s.Ghosts[0].Mood != GhostMood.Stuck);
        Assert.NotEqual((at - across, at + across), s.Pulled(at - across, at + across));
    }

    [Fact]
    public void WithTheShortPoleHeThrusts()
    {
        var s = Stuck();
        var g = s.Ghosts[0];
        CutAt(s, 0.3);
        g.Cooldown = 0;
        Until(s, () => g.Mood == GhostMood.Windup);
        Assert.Equal(AttackShape.Thrust, g.Attack!.Shape);
        Assert.InRange(g.Attack.Reach, g.Pole, g.Pole + 1);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void AfterHeHasBeenCaughtTwice_HeDoesNotSwingBesideStone(int caught, bool minds)
    {
        int swings = 0, thrusts = 0;
        for (int from = 0; from < 24; from++)
        {
            var s = EntranceHall.Fight((uint)from + 1, null, EntranceHall.Room() with { Hunter = Beside().Hunter });
            var g = s.Ghosts[0];
            (g.Position, g.Cooldown, g.Caught) = (Stands, 0, caught);
            // he may take a step first: only a swing that would meet the stone counts
            Until(s, () => g.Mood == GhostMood.Windup, seconds: 6);
            if (g.Attack!.Shape == AttackShape.Thrust) thrusts++;
            else if (s.Meets(g, g.Attack, g.Position, g.AttackDir) != null) swings++;
        }
        output.WriteLine($"caught {caught}: {swings} swings at the stone, {thrusts} thrusts");
        if (minds) Assert.Equal(0, swings);
        else Assert.True(swings > 6);
        if (minds) Assert.True(thrusts > 6);
        else Assert.Equal(0, thrusts);
    }

    [Fact]
    public void RightBesideTheStoneHeHasNoRoomToSwing()
    {
        int thrusts = 0;
        var at = Stands + new Vector2d(0.9, 0);
        var s = EntranceHall.Fight(1, null, EntranceHall.Room() with { Hunter = at + new Vector2d(0, 1.2) });
        var g = s.Ghosts[0];
        for (int i = 0; i < 24; i++)
        {
            (g.Position, g.Cooldown, g.Mood, g.Attack) = (at, 0, GhostMood.Hunt, null);
            Until(s, () => g.Mood == GhostMood.Windup);
            Assert.Null(s.Meets(g, g.Attack!, g.Position, g.AttackDir));
            if (g.Attack!.Shape == AttackShape.Thrust) thrusts++;
        }
        Assert.True(thrusts > 6, $"{thrusts}");
    }

    [Fact]
    public void TheBlowDownThatBitesAPillarSticksLonger_AndTheOneThatFellsItDoesNot()
    {
        // the piers of the hall are so thin that the first blow fells them: here stands a stout one
        var room = EntranceHall.Room();
        var stout = VigilLevelGeometry.CreateObstacle(2, "Pfeiler", ObstacleKind.BrittlePillar, Enumerable.Range(0, 8).Select(k => East + new Vector2d(Math.Cos((k + 0.5) * Math.PI / 4), Math.Sin((k + 0.5) * Math.PI / 4)) * 1.0).ToArray(), 2.1);
        var s = EntranceHall.Fight(3, null, room with { Pillars = new[] { room.Pillars[0], stout }, Hunter = new Vector2d(9.4, 2.5) });
        var g = s.Ghosts[0];
        for (int blow = 0; blow < 2; blow++)
        {
            (g.Position, g.Cooldown, g.Mood) = (Stands, 99, GhostMood.Hunt);
            s.StartAttack(g, GhostAttack.Slam);
            (g.AttackDir, g.Smashing) = (new Vector2d(1, 0), true);
            Until(s, () => g.Mood is GhostMood.Stuck or GhostMood.Recover);
            Until(s, () => g.Mood is GhostMood.Stuck or GhostMood.Hunt);
            Assert.Equal(blow == 0 ? GhostMood.Stuck : GhostMood.Hunt, g.Mood);
            if (blow == 0) Assert.Equal(DuelSimulation.SticksDeep, g.StuckFor);
        }
        Assert.Contains(s.Level.Obstacles, o => !o.Active);
    }

    [Fact]
    public void WhenTheStoneFallsThePoleIsFree()
    {
        var s = Stuck();
        var g = s.Ghosts[0];
        s.Level.Obstacles.Single(o => o.Id == g.StuckStone).Active = false;
        Until(s, () => g.Mood != GhostMood.Stuck, seconds: 0.1);
    }

    [Fact]
    public void TheMarkedGroundEndsBeforeTheStone()
    {
        var s = Beside(turn: 15);
        var g = s.Ghosts[0];
        s.StartAttack(g, GhostAttack.Sweep);
        var met = s.Meets(g, g.Attack!, g.Position, g.AttackDir)!.Value;
        double first = Math.Atan2(g.AttackDir.y, g.AttackDir.x) - g.Attack!.Arc * Math.PI / 360, step = g.Attack.Arc * Math.PI / 180 / Math.Ceiling(g.Attack.Arc / 6);
        bool Marked(double steps) => s.Swing(g, g.Attack!, 1).Any(p => p.Contains(g.Position + new Vector2d(Math.Cos(first + steps * step), Math.Sin(first + steps * step)) * 1.2));
        Assert.True(met.Step > 2);
        Assert.True(Marked(met.Step - 1.5));
        Assert.False(Marked(met.Step + 0.1)); // before the stone, but the pole does not come there any more
    }

    [Fact]
    public void ASecondCutFartherOutTakesNothingOff()
    {
        var s = Stuck();
        var g = s.Ghosts[0];
        CutAt(s, 0.2);
        double left = g.Pole;
        Until(s, () => s.State == HunterState.Free && s.Pause <= 0);
        (g.Mood, g.Timer, g.Position) = (GhostMood.Stuck, 0, Stands);
        CutAt(s, 0.8);
        Assert.Equal(left, g.Pole);
        Assert.Single(s.PoleRests);
    }

    [Fact]
    public void WithTheShortPoleHeComesCloser()
    {
        double Stays(double pole)
        {
            var s = EntranceHall.Fight(3, null, EntranceHall.Room() with { Hunter = new Vector2d(9, 2) });
            var g = s.Ghosts[0];
            (g.Position, g.Pole) = (new Vector2d(9, 5), pole);
            for (int i = 0; i < 180; i++) { g.Cooldown = 99; s.Step(Still(s)); }
            return g.Position.Distance(s.Hunter);
        }
        Assert.InRange(Stays(1.2), 0.9, Stays(DuelSimulation.WholePole) - 0.2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AThrustDoesNotGoThroughStone(bool stone)
    {
        var s = EntranceHall.Fight(3, null, EntranceHall.Room() with { Hunter = East + new Vector2d(1.15, 0) });
        var g = s.Ghosts[0];
        (g.Position, g.Cooldown) = (East - new Vector2d(1.5, 0), 99);
        if (!stone)
        {
            s.Level.Obstacles.Single(o => o.Center.Distance(East) < 0.1).Active = false;
            s.Level.RebuildAll();
        }
        s.StartAttack(g, GhostAttack.Thrust);
        Assert.Equal(!stone, s.WouldTouch(g));
        Until(s, () => g.Mood == GhostMood.Recover);
        Assert.Equal(stone ? 0 : 1, s.HitsTaken);
    }

    /// <summary>He expects this answer, and his next blow is on its way. No stone near.</summary>
    private static DuelSimulation Expecting(Habit habit, double pole)
    {
        var s = EntranceHall.Fight(3, null, EntranceHall.Room() with { Hunter = new Vector2d(9, 4), Pillars = Array.Empty<LevelObstacle>() });
        var g = s.Ghosts[0];
        for (int i = 0; i < 3; i++) s.Memory.Note(habit);
        (g.Position, g.Heading, g.Pole, g.Cooldown) = (new Vector2d(9, 5.6), -Math.PI / 2, pole, 0);
        Until(s, () => g.Mood == GhostMood.Windup);
        Assert.Equal(habit, g.Expects);
        return s;
    }

    /// <summary>The answer is given 0.1 s before the blow.</summary>
    private static int HitsAgainst(DuelSimulation s, Habit does)
    {
        var g = s.Ghosts[0];
        var away = (s.Hunter - g.Position).Normalized;
        Vector2d left = new(-away.y, away.x), way = does switch { Habit.DodgeLeft => left, Habit.DodgeRight => -1 * left, _ => away };
        Until(s, () => g.Timer >= g.Attack!.Windup - 0.1);
        s.Step(new(way, g.Position, Dodge: does != Habit.Glare, Glare: does == Habit.Glare));
        Until(s, () => g.Mood is not (GhostMood.Windup or GhostMood.Attack));
        return s.HitsTaken;
    }

    /// <summary>What he expects no longer saves the hunter, and another answer does.</summary>
    [Theory]
    [InlineData(Habit.Glare, Habit.DodgeLeft)]
    [InlineData(Habit.DodgeBack, Habit.DodgeLeft)]
    [InlineData(Habit.DodgeBack, Habit.Glare)]
    [InlineData(Habit.DodgeLeft, Habit.DodgeRight)]
    [InlineData(Habit.DodgeLeft, Habit.Glare)]
    [InlineData(Habit.DodgeRight, Habit.DodgeLeft)]
    public void WithTheShortPoleHeAnswersARepeatedMove(Habit repeated, Habit other)
    {
        Assert.Equal(1, HitsAgainst(Expecting(repeated, 1.3), repeated));
        Assert.Equal(0, HitsAgainst(Expecting(repeated, 1.3), other));
    }

    [Fact]
    public void OnlyWithTheShortPoleAHandIsFreeForHisEyes()
    {
        Assert.True(DuelSimulation.Shields(Expecting(Habit.Glare, 1.3).Ghosts[0]));
        Assert.False(DuelSimulation.Shields(Expecting(Habit.DodgeBack, 1.3).Ghosts[0]));
        var walks = Expecting(Habit.Glare, 1.3).Ghosts[0];
        walks.Mood = GhostMood.Hunt;
        Assert.False(DuelSimulation.Shields(walks)); // a flash still blinds him between his blows
        var whole = Expecting(Habit.Glare, DuelSimulation.WholePole);
        Assert.False(DuelSimulation.Shields(whole.Ghosts[0]));
        Assert.Equal(0, HitsAgainst(whole, Habit.Glare));
    }

    /// <summary>The steps belong to the short pole: with the whole one he fights as he always did.</summary>
    [Theory]
    [InlineData(Habit.DodgeLeft, AttackShape.HookLeft, 2.65)]
    [InlineData(Habit.DodgeRight, AttackShape.HookRight, 2.65)]
    [InlineData(Habit.DodgeBack, AttackShape.Slam, 3.4)]
    public void WithTheWholePoleHeDoesNotStepAfterADodge(Habit repeated, AttackShape blow, double reach)
    {
        (GhostAttack Blow, double Went) Strikes(double pole)
        {
            var s = Expecting(repeated, pole);
            var (g, a) = (s.Ghosts[0], s.Ghosts[0].Attack!);
            Until(s, () => g.Mood == GhostMood.Attack);
            Until(s, () => g.Mood != GhostMood.Attack);
            return (a, g.Position.Distance(g.BlowFrom));
        }
        var (whole, went) = Strikes(DuelSimulation.WholePole);
        Assert.Equal((blow, reach), (whole.Shape, whole.Reach));
        Assert.InRange(went, 0.1, 0.40);
        Assert.InRange(Strikes(1.3).Went, 0.5, 2.5);
    }

    /// <summary>Goes for the pole and then does one thing only, with good timing: without the trick 0 to 32 %.</summary>
    [Theory]
    [InlineData(Habit.DodgeLeft)]
    [InlineData(Habit.DodgeRight)]
    [InlineData(Habit.DodgeBack)]
    [InlineData(Habit.Glare)]
    public void OneMoveAgainAndAgainDoesNotWin(Habit move)
    {
        double won = Enumerable.Range(1, 60).AsParallel().Count(i => DuelBots.Play(DuelBots.ForThePole(DuelBots.Always(move)), (uint)i, 120, null, s => EntranceHall.Fight(s)).Won) / 60.0;
        output.WriteLine($"{move}: {won:0.00}");
        Assert.InRange(won, 0, 0.5); // 31 to 36 %, the glare 2 %, over 200 fights
    }

    /// <summary>The goals written down in docs/vigil/stuck-pole-trial.md before it was built.</summary>
    [Fact]
    public void SixtyFights_ItHelpsWhoeverPlaysForIt_AndDoesNotWinByItself()
    {
        (double Won, double Cut) Play(DuelBots.Bot bot)
        {
            var all = Enumerable.Range(1, 60).AsParallel().Select(i =>
            {
                bool cut = false;
                var r = DuelBots.Play(bot, (uint)i, 120, (s, _) => cut |= s.PoleRests.Count > 0, s => EntranceHall.Fight(s));
                return (r.Won, cut);
            }).ToArray();
            return (all.Count(r => r.Won) / 60.0, all.Count(r => r.cut) / 60.0);
        }
        var slow = DuelBots.Slow(Lesson.Dodge, Lesson.Strike, Lesson.Cut, Lesson.Glare);
        var (without, with, only) = (Play(slow), Play(DuelBots.ForThePole(slow, 0.4)), Play(DuelBots.ForThePole(null)));
        output.WriteLine($"slow {without}, with the pole {with}, only the pole {only}");
        Assert.InRange(without.Won, 0.05, 0.40); // 23 % over 200 fights
        Assert.InRange(with.Won, without.Won + 0.10, 0.80);
        Assert.True(with.Cut > 0.5);
        Assert.InRange(only.Won, 0, 0.4);
    }

    [Fact]
    public void TheSameFightTwiceIsTheSame()
    {
        var (a, b) = (DuelBots.Play(DuelBots.ForThePole(DuelBots.Adapting), 3, 90, null, s => EntranceHall.Fight(s)), DuelBots.Play(DuelBots.ForThePole(DuelBots.Adapting), 3, 90, null, s => EntranceHall.Fight(s)));
        Assert.Equal((a.Time, a.Hp, a.Sim.Ghosts[0].Pole, a.Sim.Hunter.x), (b.Time, b.Hp, b.Sim.Ghosts[0].Pole, b.Sim.Hunter.x));
    }
}
