using g3;
using LanternLane.Vigil.Core.Shutter;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class ShutterTests
{
    private static readonly ShutterInput Idle = default;

    /// <summary>A room without pillars and a ghost that only stands.</summary>
    private static ShutterFight Bare(params Polygon2d[] pillars) =>
        new(1, pillars) { Stands = true, Slips = false, Lunges = false, Wails = false };

    private static List<ShutterEvent> Run(ShutterFight f, ShutterInput input, double seconds)
    {
        var events = new List<ShutterEvent>();
        for (int i = 0; i < (int)Math.Round(seconds / ShutterFight.Dt); i++)
        {
            f.Step(input);
            events.AddRange(f.Events);
        }
        return events;
    }

    private static double CutAt(double aside)
    {
        var f = Bare();
        f.Put(new Vector2d(-3, 0), new Vector2d(2, 0));
        var events = Run(f, new ShutterInput(Vector2d.Zero, new Vector2d(2, aside), true, false, false), 0.4);
        return events.Where(e => e.Kind == ShutterEventKind.Cut).Sum(e => e.Amount);
    }

    [Fact]
    public void TheSlitTakesMoreThroughTheMiddleThanAtTheEdge()
    {
        double middle = CutAt(0), side = CutAt(0.45), edge = CutAt(0.75), past = CutAt(1.4);
        Assert.InRange(middle, 0.35, 0.45);
        Assert.True(middle > side && side > edge && edge > 0, $"{middle} {side} {edge}");
        Assert.Equal(0, past);
    }

    [Fact]
    public void TheBeatenGhostsClockRunsOnSoThatItCanFade()
    {
        var f = Bare();
        var bot = new ShutterBot(ShutterHabit.NoShadow, 1);
        while (!f.Over && f.Time < 120) f.Step(bot.Act(f));
        Assert.True(f.Won);
        Run(f, Idle, 2);
        Assert.InRange(f.StateTime, 1.9, 2.1);
    }

    [Fact]
    public void TheSlitBurnsWhereItWasDrawnThoughTheHunterWalksOn()
    {
        var f = Bare();
        f.Put(new Vector2d(-3, 0), new Vector2d(2, 0));
        var press = new ShutterInput(new Vector2d(0, 1), new Vector2d(2, 0), true, false, false);
        var events = Run(f, press, 0.4);
        Assert.True(f.Hunter.y > 1);
        Assert.Contains(events, e => e.Kind == ShutterEventKind.Cut && e.Amount > 0.3);
    }

    [Fact]
    public void APillarThatShadowsTheRingLeavesAWayOut()
    {
        var f = Bare(ShutterFight.Block(0, 0, 0.5));
        var at = new Vector2d(3, 0);
        // straight behind the pillar its shadow cuts the ring open
        f.Put(new Vector2d(-4, 0), at);
        Assert.Null(f.CageOf(f.RingLight(at), at, at));
        // from the side the whole ring is lit
        f.Put(new Vector2d(3, -3.5), at);
        Assert.NotNull(f.CageOf(f.RingLight(at), at, at));
    }

    [Fact]
    public void AClosedRingHoldsTheGhostUntilItFades()
    {
        var f = new ShutterFight(3, Array.Empty<Polygon2d>()) { Lunges = false, Wails = false };
        f.Put(new Vector2d(-3, 0), new Vector2d(0, 0));
        f.Step(new ShutterInput(Vector2d.Zero, new Vector2d(0, 0), false, true, false));
        Assert.True(f.Held);
        var centre = f.RingAt;
        for (int i = 0; i < 180; i++)
        {
            f.Step(Idle);
            Assert.True((f.Ghost - centre).Length < ShutterFight.RingRadius, $"step {i}");
        }
        Assert.Contains(Run(f, Idle, 1), e => e.Kind == ShutterEventKind.Freed);
        Assert.False(f.Held);
    }

    [Fact]
    public void TheGhostDoesNotEnterTheShadow()
    {
        var f = new ShutterFight(1, Array.Empty<Polygon2d>()) { Wails = false };
        f.Put(new Vector2d(-3, 0), new Vector2d(1, 0), ShutterGhostState.Gather);
        var events = Run(f, new ShutterInput(Vector2d.Zero, new Vector2d(1, 0), false, false, true), 1.4);
        Assert.Contains(events, e => e.Kind == ShutterEventKind.ShadowBroke);
        Assert.DoesNotContain(events, e => e.Kind == ShutterEventKind.Hurt);
        Assert.Equal(ShutterGhostState.Reel, f.State);
    }

    [Fact]
    public void TheCryIsSwallowedOnlyByShadowHeldTowardsIt()
    {
        foreach (var (aim, hurt) in new[] { (new Vector2d(1, 0), false), (new Vector2d(-6, 0), true) })
        {
            var f = new ShutterFight(1, Array.Empty<Polygon2d>()) { Stands = true, Lunges = false };
            f.Put(new Vector2d(-3, 0), new Vector2d(1, 0), ShutterGhostState.Inhale);
            var events = Run(f, new ShutterInput(Vector2d.Zero, aim, false, false, true), 1.3);
            Assert.Equal(hurt, events.Any(e => e.Kind == ShutterEventKind.Hurt));
            Assert.Equal(!hurt, events.Any(e => e.Kind == ShutterEventKind.Blocked));
        }
    }

    [Fact]
    public void OneShapeInTheHandAtATime()
    {
        var f = Bare();
        var events = Run(f, new ShutterInput(Vector2d.Zero, f.Ghost, true, true, true), 0.5);
        Assert.DoesNotContain(events, e => e.Kind is ShutterEventKind.SlitBurns or ShutterEventKind.RingCast);
    }

    [Fact]
    public void TheSameSeedGivesTheSameFight()
    {
        static (double, double, int) Play()
        {
            var f = new ShutterFight(9);
            var bot = new ShutterBot(ShutterHabit.Changes, 9);
            while (!f.Over && f.Time < 120) f.Step(bot.Act(f));
            return (f.Time, f.Share, f.Life);
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void APracticePlayerPassesEveryLesson()
    {
        for (uint seed = 1; seed <= 10; seed++)
        {
            var lessons = new ShutterLessons(seed);
            var bot = new ShutterBot(ShutterHabit.Changes, seed);
            for (int i = 0; i < 60 * 240 && lessons.Stage < ShutterLessons.Fight; i++) lessons.Step(bot.Act(lessons.Room));
            Assert.Equal(ShutterLessons.Fight, lessons.Stage);
        }
    }

    /// <summary>What would stop the idea, as written on issue 145 before the room was built.</summary>
    [Fact]
    public void WinningNeedsAllThreeShapesAndALookAtTheRoom()
    {
        double changes = ShutterBot.Wins(ShutterHabit.Changes), onlyCuts = ShutterBot.Wins(ShutterHabit.OnlyCuts),
            noRing = ShutterBot.Wins(ShutterHabit.NoRing), noShadow = ShutterBot.Wins(ShutterHabit.NoShadow),
            order = ShutterBot.Wins(ShutterHabit.FixedOrder), blind = ShutterBot.Wins(ShutterHabit.BlindToPillars);
        string all = $"changes {changes}, only cuts {onlyCuts}, no ring {noRing}, no shadow {noShadow}, fixed order {order}, blind to pillars {blind}";
        Assert.True(changes >= 0.6, all);
        Assert.True(onlyCuts < changes / 2 && noRing < changes / 2 && noShadow < changes / 2, all);
        Assert.True(order < changes - 0.1 && blind < changes - 0.1, all);
    }
}
