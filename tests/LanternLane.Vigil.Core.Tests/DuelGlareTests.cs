using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The glare of the lifted lantern: the right moment, the right direction, nothing in the way, and what a mistake costs.</summary>
public class DuelGlareTests
{
    /// <summary>The verger strikes from <paramref name="offset"/>; the lantern is lifted <paramref name="before"/> seconds before the blow lands.</summary>
    private static (DuelSimulation S, DuelGhost G, List<DuelEvent> Seen) Glare(Vector2d offset, double before = 0.12, Vector2d? aim = null, GhostAttack? attack = null,
        bool shut = false, Habit expects = Habit.None, int after = 20, Vector2d? hunter = null)
    {
        var s = new DuelSimulation(null, 1, new[] { DuelGhost.Warden(new(9, 7), new(9, 5)) });
        var g = s.Ghosts[0];
        s.Hunter = hunter ?? new(9, 5);
        g.Position = s.Hunter + offset;
        g.Heading = Math.Atan2(-offset.y, -offset.x);
        g.Cooldown = 99;
        var at = s.Hunter + (aim ?? offset);
        var seen = new List<DuelEvent>();
        void Step(bool press) { s.Step(new DuelInput(Vector2d.Zero, at, Glare: press, ShutterHeld: shut)); seen.AddRange(s.Events); }
        Step(false);
        // it has stood in its shadow for long: the border does not push it
        (g.Position, g.InDark) = (s.Hunter + offset, s.Light.IsDark(s.Hunter + offset));
        s.StartAttack(g, attack ?? GhostAttack.Sweep);
        g.Expects = expects;
        int press = (int)Math.Round((g.Attack!.Windup - before) / DuelSimulation.Dt);
        for (int i = 0; i < press; i++) Step(false);
        Step(true);
        for (int i = 0; i < after; i++) Step(false);
        return (s, g, seen);
    }

    private static bool Has(List<DuelEvent> seen, DuelEventKind kind) => seen.Any(e => e.Kind == kind);

    [Theory]
    [InlineData(0.22, true)]
    [InlineData(0.10, true)]
    [InlineData(0.02, true)]
    [InlineData(0.32, false)]
    public void TheRightMoment_BreaksTheBlowOff(double before, bool blinds)
    {
        var (s, g, seen) = Glare(new(0, 1.6), before, after: 30);
        Assert.Equal(blinds, Has(seen, DuelEventKind.Glared));
        Assert.Equal(blinds, Has(seen, DuelEventKind.Opened));
        Assert.Equal(!blinds, Has(seen, DuelEventKind.HunterHurt));
        Assert.Equal(!blinds, Has(seen, DuelEventKind.GlaredTooEarly));
        Assert.Equal(blinds ? 2 : 1, s.Charge);
        Assert.Equal(blinds, g.Blinded && g.Mood == GhostMood.Stunned);
    }

    [Fact]
    public void ItCoversItsEyesFirst_ThenItReelsRound()
    {
        var (s, g, _) = Glare(new(0, 1.6), 0.07, after: 0);
        double facing = g.Heading;
        Assert.True(g.Blinded);
        for (int i = 0; i < 10; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position));
        Assert.Equal(facing, g.Heading, 6);
        Assert.True(g.Bare(s.Hunter) < 0.2);
        for (int i = 0; i < 25; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position));
        Assert.True(g.Bare(s.Hunter) >= 0.5);
    }

    [Fact]
    public void AGlareForNothing_LeavesTheHunterInTheDark()
    {
        var s = new DuelSimulation(null, 1, new[] { DuelGhost.Warden(new(9, 9), new(9, 5)) });
        s.Hunter = new(9, 5);
        var dark = new List<double>();
        for (int i = 0; i < 60; i++)
        {
            s.Ghosts[0].Cooldown = 99;
            s.Step(new DuelInput(Vector2d.Zero, new(9, 9), Glare: i == 5));
            if (!s.Light.Open) dark.Add(s.Time);
            Assert.False(s.ShutterClosed);
            Assert.Equal(0, s.ClosedFor); // no way to hide
        }
        Assert.InRange(dark.Count * DuelSimulation.Dt, 0.42, 0.52);
        Assert.True(s.Light.Open);
    }

    [Fact]
    public void PastHim_NothingHappens_AndTheScreenSaysWhy()
    {
        var (s, _, seen) = Glare(new(0, 1.6), aim: new(3, 0.6));
        Assert.False(Has(seen, DuelEventKind.Glared));
        Assert.True(Has(seen, DuelEventKind.HunterHurt));
        var astray = Assert.Single(seen, e => e.Kind == DuelEventKind.GlareAstray);
        Assert.Contains("Maus auf ihn", DuelReasons.For(astray, s));
        Assert.False(Has(seen, DuelEventKind.GlaredTooEarly));
    }

    [Fact]
    public void AClosedLantern_GivesNoGlare()
    {
        var (s, _, seen) = Glare(new(0, 1.6), shut: true, after: 0);
        Assert.True(Has(seen, DuelEventKind.GlareShut));
        Assert.False(Has(seen, DuelEventKind.Glared));
        Assert.Equal(HunterState.Free, s.State);
    }

    [Fact]
    public void WhoExpectsIt_ShieldsItsEyes_NobodyIsHurt_AndNothingOpens()
    {
        var (_, g, seen) = Glare(new(0, 1.6), expects: Habit.Glare);
        Assert.True(Has(seen, DuelEventKind.Braced));
        Assert.False(Has(seen, DuelEventKind.Opened));
        Assert.False(Has(seen, DuelEventKind.HunterHurt));
        Assert.Null(g.ThrownTo);
        Assert.True(g.Blinded);
    }

    [Fact]
    public void AHeavyBlow_IsBrokenOffBeforeItBreaksThePillar()
    {
        // the pillar stands beside the line of sight, but in the way of the blow
        var s0 = new DuelSimulation();
        var stone = s0.Level.Obstacles.First(o => o.Kind == ObstacleKind.BrittlePillar);
        var b = stone.Polygon.Outer.Bounds;
        var hunter = new Vector2d(b.Max.x + 0.25, b.Min.y - 0.9);
        var with = Glare(new(0, 3.1), 0.10, attack: GhostAttack.Slam, hunter: hunter);
        var without = Glare(new(0, 3.1), 2.0 / 60, attack: GhostAttack.Slam, hunter: hunter, aim: new(0, -2));
        Assert.True(Has(without.Seen, DuelEventKind.StoneShattered));
        Assert.True(Has(with.Seen, DuelEventKind.Glared));
        Assert.False(Has(with.Seen, DuelEventKind.StoneShattered));
    }

    /// <summary>What the floor shows is what counts: angle, reach and stone, checked with a plain ray and an angle instead of the polygon.</summary>
    [Fact]
    public void TheConeReachesWhatItLights_AndStoneKeepsItOff()
    {
        var s0 = new DuelSimulation(null, 1, new[] { DuelGhost.Warden(new(9, 9), new(9, 5)) });
        int blinded = 0, shaded = 0, beside = 0;
        foreach (var hunter in new Vector2d[] { new(9, 5), new(7.4, 4.1) })
        foreach (double turn in new[] { 0.0, 0.7, 1.4, 2.1, 2.8, 3.5, 4.2, 4.9, 5.6 })
            foreach (double off in new[] { -50.0, -20, 0, 20, 50 })
                foreach (double far in new[] { 1.4, 2.6, 4.2, 7.0 })
                {
                    double a = turn + off * Math.PI / 180;
                    var offset = new Vector2d(Math.Cos(a), Math.Sin(a)) * far;
                    var aim = new Vector2d(Math.Cos(turn), Math.Sin(turn));
                    var at = hunter + offset;
                    var eye = hunter + aim * DuelSimulation.LanternReach;
                    if ((s0.Level.ResolveCircleCollision(at, 0.6) - at).Length > 1e-6) continue;
                    // leave out what is lit only in part
                    var side = (at - eye).Normalized.Perp * 0.45;
                    bool left = s0.Level.HasLineOfSight(eye, at + side, 0), right = s0.Level.HasLineOfSight(eye, at - side, 0), middle = s0.Level.HasLineOfSight(eye, at, 0);
                    if (left != right || left != middle) continue;
                    double angle = Math.Abs(Math.IEEERemainder(Math.Atan2(at.y - eye.y, at.x - eye.x) - turn, Math.PI * 2)) * 180 / Math.PI;
                    double blur = Math.Asin(Math.Min(1, 0.35 / (at - eye).Length)) * 180 / Math.PI, half = DuelSimulation.GlareAngle / 2;
                    if (Math.Abs(angle - half) < blur + 2 || Math.Abs((at - eye).Length - DuelSimulation.GlareReach) < 0.5) continue;
                    bool inCone = angle < half && (at - eye).Length < DuelSimulation.GlareReach;
                    var (_, _, seen) = Glare(offset, 0.05, aim, after: 6, hunter: hunter);
                    Assert.True((inCone && middle) == Has(seen, DuelEventKind.Glared), $"turn {turn} off {off} far {far}: angle {angle:0} lit {middle}");
                    if (inCone && middle) blinded++; else if (inCone) shaded++; else beside++;
                }
        Assert.True(blinded > 15 && shaded > 0 && beside > 15, $"{blinded} {shaded} {beside}");
    }

    [Fact]
    public void TheFirstLesson_WaitsUntilTheMouseIsOnHim()
    {
        var s = DuelBots.FirstFight(1);
        for (int i = 0; i < 600 && !s.Lessons!.Waiting; i++) s.Step(new DuelInput(new(0, 1), s.Ghosts[0].Position));
        Assert.True(s.Lessons!.Waiting);
        var away = s.Hunter - (s.Ghosts[0].Position - s.Hunter);
        s.Step(new DuelInput(Vector2d.Zero, away, Glare: true));
        s.Step(new DuelInput(Vector2d.Zero, away));
        Assert.True(s.Lessons.Waiting);
        Assert.StartsWith("Erst die Maus auf ihn", s.Lessons.Shown(s)!.Value.Text);
        s.Step(new DuelInput(Vector2d.Zero, s.Ghosts[0].Position, Glare: true));
        Assert.False(s.Lessons.Waiting);
        Assert.Contains(s.Events, e => e.Kind == DuelEventKind.Glared);
    }

    [Fact]
    public void LiftingTheLanternAllTheTime_WinsNothing() =>
        Assert.Equal(0, Enumerable.Range(1, 24).AsParallel().Count(i => DuelBots.Play(DuelBots.GlareAll, (uint)i).Won));
}
