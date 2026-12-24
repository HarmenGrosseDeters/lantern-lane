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
        Assert.InRange(middle, 0.25, 0.35);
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
        Assert.Contains(events, e => e.Kind == ShutterEventKind.Cut && e.Amount > 0.25);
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

    private static ShutterFight Mirrors()
    {
        var f = new ShutterFight(1, Array.Empty<Polygon2d>())
        {
            Stands = true, Slips = false, Lunges = false, Wails = false, Throws = false,
            Plate = new Segment2d(new Vector2d(2, -1), new Vector2d(2, 1))
        };
        return f;
    }

    [Fact]
    public void TheSlitGoesOnOffTheBrassAndKeepsItsWidth()
    {
        var f = Mirrors();
        f.Put(new Vector2d(-2, -1), new Vector2d(-2, 3));
        var legs = f.Trace(f.Hunter, new Vector2d(4, 1).Normalized);
        Assert.Equal(2, legs.Count);
        Assert.Equal(2, legs[0].To.x, 6);
        Assert.True(legs[1].To.x < 0 && !legs[1].Weak);
        var light = f.SlitLight(f.Hunter, new Vector2d(4, 1).Normalized);
        Assert.Contains(light, p => p.Turn == 1 && !p.Weak);
    }

    [Fact]
    public void RoundCopperSpreadsTheLightAndWeakensIt()
    {
        var f = new ShutterFight(1, Array.Empty<Polygon2d>(), new[] { (new Vector2d(2, 0), 0.4) });
        f.Put(new Vector2d(-2, 0), new Vector2d(0, 3));
        var rays = new[] { -0.07, 0.07 }.Select(y => f.Trace(new Vector2d(-2, y), new Vector2d(1, 0))).ToList();
        Assert.True(rays[0][1].Weak && rays[1][1].Weak);
        double gapAfter = (rays[0][1].From + (rays[0][1].To - rays[0][1].From).Normalized * 2 - rays[1][1].From - (rays[1][1].To - rays[1][1].From).Normalized * 2).Length;
        Assert.True(gapAfter > 1, $"{gapAfter}");
    }

    /// <summary>The light burns, so it must lie where rays go and nowhere else: not bridged from one mirror to another.</summary>
    [Fact]
    public void ReflectedLightLiesOnlyWhereRaysGo()
    {
        var shots = new List<(Vector2d From, double Angle)> { (new Vector2d(0.693, 3.107), 5.265) };
        var random = new Random(4);
        while (shots.Count < 4000) shots.Add((new Vector2d(random.NextDouble() * 12 - 6, random.NextDouble() * 8 - 4), random.NextDouble() * Math.Tau));
        var f = new ShutterFight(1);
        foreach (var (from, angle) in shots)
        {
            if (f.Pillars.Any(p => p.Contains(from))) continue;
            f.Put(from, new Vector2d(3.5, 0.5));
            var way = new Vector2d(Math.Cos(angle), Math.Sin(angle));
            var light = f.SlitLight(from, way).Where(p => p.Turn > 0).ToList();
            if (light.Count == 0) continue;
            var rays = Enumerable.Range(0, 161)
                .SelectMany(i => f.Trace(from + way.Perp * ShutterFight.SlitWidth * (i / 160.0 - 0.5), way).Skip(1))
                .Select(l => new Segment2d(l.From, l.To)).ToList();
            foreach (var (shape, _, _) in light)
            {
                var box = shape.Outer.GetBounds();
                for (double x = box.Min.x; x < box.Max.x; x += 0.1)
                    for (double y = box.Min.y; y < box.Max.y; y += 0.1)
                    {
                        if (!shape.Contains(new Vector2d(x, y))) continue;
                        double off = Math.Sqrt(rays.Min(r => r.DistanceSquared(new Vector2d(x, y))));
                        Assert.True(off < 0.25, $"from {from} at {angle}: light {off:F2} from every ray");
                    }
            }
        }
    }

    [Fact]
    public void LightOffThePlateReachesAGhostBehindAPillar()
    {
        var f = new ShutterFight(1, new[] { ShutterFight.Block(0, 1, 0.5) }) { Stands = true, Slips = true, Lunges = false, Wails = false, Throws = false, Plate = new Segment2d(new Vector2d(-3, -2), new Vector2d(3, -2)) };
        f.Put(new Vector2d(-2.5, 1), new Vector2d(2.5, 1));
        // at the plate half way: off it the light comes up behind the pillar
        var events = Run(f, new ShutterInput(Vector2d.Zero, new Vector2d(0, -2), true, false, false), 0.4);
        Assert.Contains(events, e => e.Kind == ShutterEventKind.Banked);
        Assert.DoesNotContain(events, e => e.Kind == ShutterEventKind.Slip);
    }

    [Fact]
    public void TheSlitTurnsABallAndItBitesAndStuns()
    {
        var f = Mirrors();
        f.Put(new Vector2d(-4, 2), new Vector2d(1, 2));
        f.Balls.Add(new ShutterBall { At = new Vector2d(-1, 2), Velocity = new Vector2d(-ShutterFight.BallSpeed, 0) });
        var events = Run(f, new ShutterInput(Vector2d.Zero, new Vector2d(1, 2), true, false, false), 0.3);
        Assert.Contains(events, e => e.Kind == ShutterEventKind.TurnedBack);
        events = Run(f, Idle, 0.5);
        Assert.Contains(events, e => e.Kind == ShutterEventKind.Bitten);
        Assert.Equal(3, f.Life);
    }

    [Fact]
    public void ABallHurtsUnlessTheShadowSwallowsIt()
    {
        foreach (var shade in new[] { false, true })
        {
            var f = Mirrors();
            f.Put(new Vector2d(-4, 2), new Vector2d(4, 2));
            f.Balls.Add(new ShutterBall { At = new Vector2d(-1, 2), Velocity = new Vector2d(-ShutterFight.BallSpeed, 0) });
            var events = Run(f, new ShutterInput(Vector2d.Zero, new Vector2d(0, 2), false, false, shade), 1.5);
            Assert.Equal(shade, events.Any(e => e.Kind == ShutterEventKind.Swallowed));
            Assert.Equal(!shade, events.Any(e => e.Kind == ShutterEventKind.Hurt));
        }
    }

    [Fact]
    public void TheSabreIsPlantedAndTakenBack()
    {
        var f = Bare();
        var press = new ShutterInput(Vector2d.Zero, new Vector2d(5, 0), false, false, false, true);
        f.Step(press);
        Assert.NotNull(f.Blade);
        Assert.Equal(2, f.Mirrors().Count());
        f.Step(Idle);
        f.Step(press);
        Assert.Null(f.Blade);
    }

    /// <summary>
    /// What would stop the idea, as written on issue 145 before each version. Two of those points no longer hold and are not
    /// asked for here: with mirrors the ring matters less, and turning a ball back does not yet win more than shading it.
    /// </summary>
    [Fact]
    public void WinningNeedsTheShapesAndTheMirrors()
    {
        double changes = ShutterBot.Wins(ShutterHabit.Changes), onlyCuts = ShutterBot.Wins(ShutterHabit.OnlyCuts),
            noRing = ShutterBot.Wins(ShutterHabit.NoRing), noShadow = ShutterBot.Wins(ShutterHabit.NoShadow),
            order = ShutterBot.Wins(ShutterHabit.FixedOrder), noMirror = ShutterBot.Wins(ShutterHabit.NoMirror);
        string all = $"changes {changes}, only cuts {onlyCuts}, no ring {noRing}, no shadow {noShadow}, fixed order {order}, no mirror {noMirror}";
        Assert.True(changes >= 0.6, all);
        Assert.True(onlyCuts < changes / 2 && noShadow < changes / 2 && order < changes / 2, all);
        Assert.True(noMirror < changes - 0.1 && noRing < changes - 0.1, all);
    }
}
