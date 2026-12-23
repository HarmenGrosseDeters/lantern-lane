using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The lantern: charged by good glares, let out as a flash, or closed to sneak.</summary>
public class DuelLanternTests
{
    private static DuelSimulation Fight(Vector2d hunter, params DuelGhost[] ghosts)
    {
        var s = new DuelSimulation(null, 1, ghosts) { Hunter = hunter };
        foreach (var g in ghosts) g.Cooldown = 99;
        return s;
    }

    private static List<DuelEvent> Run(DuelSimulation s, int steps, Func<int, DuelInput> input)
    {
        var all = new List<DuelEvent>();
        for (int i = 0; i < steps; i++) { s.Step(input(i)); all.AddRange(s.Events); }
        return all;
    }

    private static DuelInput Still(DuelSimulation s, bool shut = false, bool glare = false) => new(Vector2d.Zero, s.Ghosts[0].Position, Glare: glare, ShutterHeld: shut);

    private static void Lift(DuelSimulation s)
    {
        var g = s.Ghosts[0];
        g.Position = s.Hunter + new Vector2d(0, 1.7);
        s.StartAttack(g, GhostAttack.Sweep);
        g.Expects = Habit.None;
        Run(s, 70, i => Still(s, glare: i == 33));
        Run(s, 90, _ => { g.Cooldown = 99; return Still(s); });
    }

    private static DuelSimulation Charged(params DuelGhost[] more)
    {
        var s = Fight(new(9, 5), new[] { DuelGhost.Warden(new(9, 6.7), new(9, 5)) }.Concat(more).ToArray());
        while (s.Charge < DuelSimulation.FullCharge)
        {
            int before = s.Charge;
            Lift(s);
            Assert.Equal(before + 1, s.Charge);
        }
        return s;
    }

    private static List<DuelEvent> Blink(DuelSimulation s, int steps = 6) => Run(s, steps + 2, i => Still(s, shut: i < steps));

    [Fact]
    public void GlaresFillTheLantern_AndABlinkLetsTheFlashOut()
    {
        var s = Charged();
        Assert.Equal(0, s.HitsTaken);
        Lift(s);
        Assert.Equal(DuelSimulation.FullCharge, s.Charge); // no more than full
        Assert.Contains(Blink(s), e => e.Kind == DuelEventKind.LanternFlash);
        Assert.Equal(0, s.Charge);
        Assert.True(s.Low > 4.5);
        Assert.Contains(Blink(s), e => e.Kind == DuelEventKind.LanternEmpty);
    }

    [Fact]
    public void TheFlash_BreaksOffAHeavyBlow_ButHoldsNobody()
    {
        var s = Charged();
        var g = s.Ghosts[0];
        g.Position = s.Hunter + new Vector2d(0, 2);
        s.StartAttack(g, GhostAttack.Slam);
        Run(s, 20, _ => Still(s));
        Assert.Equal(GhostMood.Windup, g.Mood);
        Blink(s);
        Assert.Equal(GhostMood.Stunned, g.Mood);
        Assert.True(g.Dazzled);
        // blows from behind count once
        double before = g.Hp;
        s.Hunter = g.Position - g.Facing * 1.3;
        Run(s, 20, i => new DuelInput(Vector2d.Zero, g.Position, Strike: i == 0));
        Assert.InRange(before - g.Hp, 5, 11);
        Run(s, 120, _ => Still(s));
        Assert.Equal(0, s.HitsTaken);
        Assert.NotEqual(GhostMood.Stunned, g.Mood);
    }

    /// <summary>What stands behind a pillar when the flash comes is not dazzled; the same ghost beside the pillar is.</summary>
    [Theory]
    [InlineData(3.6, 4.1, false)]
    [InlineData(4.4, 6.2, true)]
    [InlineData(16.5, 6.5, false)] // in the light, but too far away
    public void TheFlash_ReachesWhatTheLightReaches(double x, double y, bool dazzled)
    {
        var s = Charged(DuelGhost.Lurker(new(9, 12), new(9, 5)));
        var lurker = s.Ghosts[1];
        s.Hunter = new(8, 4.1);
        lurker.Position = new(x, y);
        lurker.Mood = GhostMood.Stunned;
        lurker.Timer = -1;
        for (int i = 0; i < 7; i++) s.Step(new DuelInput(Vector2d.Zero, new(8, 9), ShutterHeld: i < 6));
        Assert.Equal(0, s.Charge);
        Assert.Equal(dazzled, lurker.Dazzled);
    }

    [Fact]
    public void Sneaking_IsSlowAndUnheard_AndOpeningBesideTheSearcherOpensIt()
    {
        var s = Fight(new(9, 5), DuelGhost.Warden(new(9, 8.2), new(9, 5)));
        var g = s.Ghosts[0];
        Puzzle(s);
        Run(s, 10, _ => Still(s));
        var from = s.Hunter;
        Run(s, 60, _ => new DuelInput(new(-1, 0), g.Position, ShutterHeld: true));
        Assert.InRange((s.Hunter - from).Length, 2.6, 3.0); // the blink at the beginning does not slow anybody down
        Assert.True((g.Knows - from).Length < 0.6); // still looks where the light went out
        Assert.Equal(GhostMood.Search, g.Mood);
        var e = Run(s, 1, _ => Still(s));
        Assert.Contains(e, x => x.Kind == DuelEventKind.Startled);
        Assert.NotNull(g.ThrownTo);
        // the same trick does not work twice in a row
        Run(s, 100, _ => Still(s));
        Run(s, 60, _ => Still(s, shut: true));
        Assert.DoesNotContain(Run(s, 1, _ => Still(s)), x => x.Kind == DuelEventKind.Startled);
    }

    private static void Puzzle(DuelSimulation s)
    {
        s.Memory.Note(Habit.DodgeLeft);
        s.Memory.Note(Habit.Glare);
    }

    /// <summary>Hiding is no free opening: it takes two different answers before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(false, Habit.DodgeBack)]
    [InlineData(false, Habit.DodgeBack, Habit.DodgeBack, Habit.DodgeBack)]
    [InlineData(false, Habit.DodgeBack, Habit.None, Habit.DodgeBack)]
    [InlineData(true, Habit.DodgeBack, Habit.DodgeBack, Habit.DodgeLeft)]
    [InlineData(true, Habit.DodgeBack, Habit.None, Habit.Glare)]
    public void OnlySomebodyHardToRead_FrightensTheSearcher(bool frightens, params Habit[] answers)
    {
        var s = Fight(new(9, 5), DuelGhost.Warden(new(9, 7.5), new(9, 5)));
        s.Ghosts[0].Cooldown = 9;
        foreach (var h in answers) s.Memory.Note(h);
        Run(s, 10, _ => Still(s));
        Run(s, 60, _ => Still(s, shut: true));
        var e = Run(s, 1, _ => Still(s));
        Assert.Equal(frightens, e.Any(x => x.Kind == DuelEventKind.Startled));
        Assert.Equal(!frightens, e.Any(x => x.Kind == DuelEventKind.Unmoved));
        Assert.Equal(frightens, s.Ghosts[0].ThrownTo != null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhatHappensInTheDark_IsNoAnswer(bool shut)
    {
        var s = Fight(new(9, 5), DuelGhost.Warden(new(9, 7), new(9, 5)));
        s.Memory.Note(Habit.DodgeBack);
        s.StartAttack(s.Ghosts[0], GhostAttack.Sweep);
        Run(s, 90, i => new DuelInput(new(1, 0), s.Ghosts[0].Position, Dodge: i == 30, ShutterHeld: shut));
        Assert.Equal(!shut, s.Memory.Puzzled);
    }

    /// <summary>Always the same answer is no better with hiding than without, and whoever reads the ghost still gains.</summary>
    [Fact]
    public void Hiding_DoesNotSaveWhoeverAlwaysStepsBack()
    {
        int Won(DuelBots.Bot b, int n) => Enumerable.Range(1, n).AsParallel().Count(i => DuelBots.Play(b, (uint)i).Won);
        foreach (var h in new[] { Habit.DodgeBack, Habit.DodgeLeft, Habit.DodgeRight })
            Assert.InRange(Won(DuelBots.Sneaking(DuelBots.Always(h)), 60), 0, 24);
        Assert.InRange(Won(DuelBots.Sneaking(DuelBots.Adapting), 60), 39, 54);
    }

    [Fact]
    public void AGhostThatIsAlreadyStriking_IsNotStartled()
    {
        var s = Fight(new(9, 5), DuelGhost.Warden(new(9, 7), new(9, 5)));
        Run(s, 20, _ => Still(s, shut: true));
        s.StartAttack(s.Ghosts[0], GhostAttack.LateSweep);
        Run(s, 40, _ => Still(s, shut: true));
        Assert.DoesNotContain(Run(s, 1, _ => Still(s)), x => x.Kind == DuelEventKind.Startled);
        Assert.Equal(GhostMood.Windup, s.Ghosts[0].Mood);
    }

    [Fact]
    public void OpenedBesideTheSearcher_AChargedLanternDazzlesLonger()
    {
        double Time(bool sneak)
        {
            var s = Charged();
            var g = s.Ghosts[0];
            Puzzle(s);
            g.Position = s.Hunter + new Vector2d(0, 2.5);
            var e = Run(s, sneak ? 61 : 7, i => Still(s, shut: i < (sneak ? 60 : 6)));
            return Assert.Single(e, x => x.Kind == DuelEventKind.Dazzled).Amount;
        }
        Assert.True(Time(true) > 1.5 * Time(false));
    }

    /// <summary>Tapping the shutter without end must not keep the lurker caught in the light.</summary>
    [Fact]
    public void BlinkingAllTheTime_DoesNotHoldTheLurker()
    {
        var lurker = DuelGhost.Lurker(new(9, 9), new(9, 5));
        var s = Fight(new(9, 5), lurker);
        Run(s, 90, _ => Still(s));
        int caught = Run(s, 300, i => Still(s, shut: i % 12 < 5)).Count(e => e.Kind == DuelEventKind.Caught);
        Assert.InRange(caught, 0, 1);
    }

    [Fact]
    public void ALowLantern_BringsTheLurkerOutOfTheShadow()
    {
        int Crouches(bool low)
        {
            var s = Charged(DuelGhost.Lurker(new(9, 11), new(9, 5)));
            var g = s.Ghosts[1];
            if (low) Blink(s);
            s.Ghosts[0].Mood = GhostMood.Gone;
            g.Position = new(9, 8.5);
            g.Mood = GhostMood.Hunt;
            g.InDark = false;
            g.Cooldown = 0;
            return Run(s, 30, _ => Still(s)).Count(e => e.Kind == DuelEventKind.Crouch);
        }
        Assert.Equal(0, Crouches(false));
        Assert.Equal(1, Crouches(true));
    }

    /// <summary>Useful, but no way to win by itself.</summary>
    [Fact]
    public void TheFlash_HelpsWhoeverGlares_AndWinsNothingAlone()
    {
        int Won(DuelBots.Bot b, int n) => Enumerable.Range(1, n).AsParallel().Count(i => DuelBots.Play(b, (uint)i).Won);
        // the gain is about five in a hundred (246 and 266 of 400), so it takes many fights to see it
        int without = Won(DuelBots.Glaring, 200), with = Won(DuelBots.Flashing(DuelBots.Glaring), 200);
        Assert.True(with > without + 4, $"{with} against {without}");
        Assert.InRange(with, 0, 170);
        Assert.InRange(Won(DuelBots.Always(Habit.Glare), 40), 0, 4);
        // the bar for one repeated answer: 40 %
        Assert.InRange(Won(DuelBots.Flashing(DuelBots.Always(Habit.Glare)), 60), 0, 24);
        Assert.InRange(Won(DuelBots.Sneaking(DuelBots.Mash), 24), 0, 2);
        // two answers in turn may win more than one alone (at most 40 %), but clearly less than whoever reads him
        int two = Won(DuelBots.Sneaking(DuelBots.Always(Habit.DodgeBack)), 80), reads = Won(DuelBots.Sneaking(DuelBots.Adapting), 80);
        Assert.True(two + 8 < reads, $"{two} against {reads}");
    }
}
