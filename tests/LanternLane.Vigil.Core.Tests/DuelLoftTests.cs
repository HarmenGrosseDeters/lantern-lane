using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>Stairs and a loft beside the choir: light, blows and walking know about the height.</summary>
public class DuelLoftTests
{
    private static DuelSimulation Fight(uint seed = 1) => new(DuelRoom.ChoirWithLoft(), seed);

    private static readonly Vector2d Top = new(20.1, 9.3), Below = new(20.1, 3.6), InTheChoir = new(16.8, 7.6);

    [Fact]
    public void TheFloor_RisesOverTheStairs()
    {
        var loft = Fight().Loft!;
        Assert.Equal(0, loft.Height(InTheChoir));
        Assert.Equal(0, loft.Height(Below));
        Assert.Equal(loft.High / 2, loft.Height(new(20, 6.3)), 6);
        Assert.Equal(1.5, loft.Height(Top));
        Assert.True(loft.High + Loft.Parapet > loft.High + Loft.Lantern, "a lantern would look over the parapet");
    }

    /// <summary>Every ray from the lantern to the ground is followed through the real heights and compared with what the rules call lit.</summary>
    [Fact]
    public void Light_StopsAtTheUpperStep_AsInARealStair()
    {
        var s = Fight();
        var loft = s.Loft!;
        var dice = new Random(5);
        bool Free(Vector2d p, double off) => s.Level.OuterBoundary.Contains(p) && s.Level.OuterBoundary.DistanceSquared(p) > off * off && s.Level.Obstacles.All(o => !o.Polygon.Contains(p) && o.Polygon.Outer.DistanceSquared(p) > off * off);
        Vector2d Somewhere(bool aside) => aside ? new(18.7 + 2.8 * dice.NextDouble(), 2.5 + 8.4 * dice.NextDouble()) : new(18 * dice.NextDouble(), 13 * dice.NextDouble());
        int shaded = 0, seen = 0;
        for (int k = 0; k < 90; k++)
        {
            Vector2d hunter = Somewhere(k % 3 != 0);
            double a = dice.NextDouble() * 7;
            var eye = hunter + new Vector2d(Math.Cos(a), Math.Sin(a)) * 0.45;
            if (!Free(hunter, 0.35) || !Free(eye, 0.05)) continue;
            var light = LightField.Compute(s.Level, eye, true, loft.Dark(hunter, eye));
            double lamp = loft.Height(hunter) + Loft.Lantern;
            for (int i = 0; i < 120; i++)
            {
                var p = Somewhere(i % 3 != 0);
                if (!Free(p, 0.02) || light.NearestBorder(p) is { Distance: < 0.03 }) continue;
                bool open = s.Level.HasLineOfSight(eye, p), lit = open;
                double end = loft.Height(p);
                for (int j = 1; lit && j < 500; j++) lit = loft.Height(eye + (p - eye) * (j / 500.0)) <= lamp + (end - lamp) * (j / 500.0) + 1e-3;
                Assert.True(lit == light.IsLit(p), $"lantern {eye}, place {p}: lit {lit}, the rules say {light.IsLit(p)}");
                if (open && !lit) shaded++;
                if (lit) seen++;
            }
        }
        Assert.True(shaded > 100 && seen > 500, $"{shaded} places in the shadow of the step, {seen} lit");
    }

    [Fact]
    public void FromBelow_TheLoftIsDark_AndHalfWayUpItIsNot()
    {
        var s = Fight();
        s.Hunter = Below;
        s.Step(new DuelInput(Vector2d.Zero, Top));
        Assert.True(s.Light.IsDark(Top));
        s.Hunter = new(20.1, 6.9);
        s.Step(new DuelInput(Vector2d.Zero, Top));
        Assert.True(s.Light.IsLit(Top));
    }

    [Fact]
    public void TheEdgeOfTheUpperStep_HoldsTheVergerLikeAnyShadow()
    {
        var s = Fight();
        s.Hunter = new(20.1, 10.3);
        s.Step(new DuelInput(Vector2d.Zero, Below));
        Assert.Contains(s.Light.Borders, b => Math.Abs(b.P0.y - b.P1.y) < 1e-6 && b.Center.x > 18.6 && b.Length > 1);
    }

    [Theory]
    [InlineData(17.45, 19.15, 8.6, false)] // the wall of the loft between them
    [InlineData(15.3, 17.0, 6.5, true)] // as far apart in the choir
    public void NoBlow_GoesThroughTheWall(double ghost, double hunter, double y, bool hits)
    {
        var s = Fight();
        s.Hunter = new(hunter, y);
        var g = s.Ghosts[0];
        g.Position = new(ghost, y);
        g.Heading = 0;
        double before = s.Hp;
        s.StartAttack(g, GhostAttack.Slam);
        Assert.Equal(hits, s.WouldTouch(g));
        for (int i = 0; i < 90; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position));
        Assert.Equal(hits, s.Hp < before);
    }

    [Theory]
    [InlineData(17.4, 18.95, 8.6, false)]
    [InlineData(15.4, 16.95, 6.5, true)]
    public void NoBlade_GoesThroughTheWall(double ghost, double hunter, double y, bool hits)
    {
        foreach (bool cut in new[] { false, true })
        {
            var s = Fight();
            s.Hunter = new(hunter, y);
            var g = s.Ghosts[0];
            // held in a ring of salt it can be struck without light too, so that only the wall is in the way
            (g.Position, g.Armour, g.Cooldown) = (new(ghost, y), null, 60);
            g.Seal = new SaltSeal { Ring = new Polygon2d(Polygon2d.MakeCircle(1, 12).Vertices.Select(v => v + new Vector2d(ghost, y))), Life = 9, FullLife = 9 };
            for (int i = 0; i < 20; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position)); // the hunter turns round first
            double before = g.Hp;
            for (int i = 0; i < 60; i++)
                s.Step(cut ? new DuelInput(Vector2d.Zero, g.Position + new Vector2d(0, -0.9 + 0.06 * Math.Min(i, 30)), BladeHeld: i < 31) : new DuelInput(Vector2d.Zero, g.Position, Strike: i == 0));
            Assert.True(hits == g.Hp < before, $"cut {cut}: {before} before, {g.Hp} after");
        }
    }

    [Fact]
    public void TheVerger_ComesUp_ToWhoeverStandsThere()
    {
        for (uint seed = 1; seed <= 12; seed++)
        {
            var s = Fight(seed);
            s.Hunter = Top;
            var g = s.Ghosts[0];
            while (s.Time < 25 && s.Loft!.Height(g.Position) < 0.5) s.Step(new DuelInput(Vector2d.Zero, g.Position));
            Assert.True(s.Loft!.Height(g.Position) >= 0.5, $"fight {seed}: after 25 s it is still at {g.Position}");
        }
    }

    [Fact]
    public void TheVerger_GoesRoundTheWall_InsteadOfWaitingBehindIt()
    {
        var s = Fight();
        s.Hunter = new(19.1, 9.2);
        var g = s.Ghosts[0];
        g.Position = new(17.45, 9.2);
        while (s.Time < 20 && s.Loft!.Height(g.Position) < 0.5) s.Step(new DuelInput(Vector2d.Zero, g.Position));
        Assert.True(s.Loft!.Height(g.Position) >= 0.5, $"after 20 s it is still at {g.Position}");
    }

    [Fact]
    public void TheLurker_ComesThroughTheLight_WhereNoShadowIsNear()
    {
        var s = Fight();
        s.Hunter = new(20.1, 8.3);
        s.Ghosts.Clear();
        s.Ghosts.Add(DuelGhost.Lurker(new(16, 10), s.Hunter));
        while (s.Time < 25 && s.Ghosts[0].Mood != GhostMood.Attack) s.Step(new DuelInput(Vector2d.Zero, new(20.1, 6)));
        Assert.True(s.Ghosts[0].Mood == GhostMood.Attack, $"after 25 s it waits at {s.Ghosts[0].Position}");
    }

    /// <summary>Whoever stands on the stairs keeps the light still. The verger must not wait for ever at its edge, or walk to and fro between a block and the stairs.</summary>
    [Fact]
    public void TheVerger_IsNeverStuck_WhileTheHunterStandsOnTheStairs()
    {
        var longest = Enumerable.Range(1, 40).AsParallel().Select(i =>
        {
            double still = 0, most = 0;
            var was = new Vector2d(-9, -9);
            DuelBots.Play(DuelBots.UpThere(DuelBots.Always(Habit.DodgeLeft), -0.45), (uint)i, 90, (s, _) =>
            {
                var g = s.Ghosts[0];
                bool waits = g is { Alive: true, Mood: GhostMood.Hunt } && (g.Position - s.Hunter).Length > 2.6 && (g.Position - was).Length < 0.8;
                if (!waits) was = g.Position;
                still = waits ? still + DuelSimulation.Dt : 0;
                most = Math.Max(most, still);
            }, Fight);
            return (Most: most, Seed: i);
        }).Max();
        Assert.True(longest.Most < 10, $"fight {longest.Seed}: it stood for {longest.Most:0} s");
    }

    /// <summary>Upstairs nobody comes from behind. That must not make it the place where one answer is enough, or where a fight never ends.</summary>
    [Theory]
    [InlineData(Habit.DodgeBack, 0.5)]
    [InlineData(Habit.DodgeLeft, 0.5)]
    [InlineData(Habit.Glare, 0.5)]
    [InlineData(Habit.DodgeBack, 0.18)] // so near the step that no shadow lies on the stairs, and the lurker has to come through the light
    public void StayingUpstairs_WithOneAnswer_WinsLittle(Habit answer, double back)
    {
        var fights = Enumerable.Range(1, 40).AsParallel().Select(i => DuelBots.Play(DuelBots.UpThere(DuelBots.Always(answer), back), (uint)i, fight: Fight)).ToList();
        Assert.True(fights.Count(f => f.Won) <= 16, $"won {fights.Count(f => f.Won)} of 40");
        Assert.True(fights.Count(f => f.Won || f.Lost) >= 38, $"only {fights.Count(f => f.Won || f.Lost)} of 40 came to an end");
    }

    [Fact]
    public void StayingUpstairs_IsNoBetterThanFightingInTheChoir()
    {
        int Won(DuelBots.Bot bot) => Enumerable.Range(1, 60).AsParallel().Count(i => DuelBots.Play(bot, (uint)i, fight: Fight).Won);
        int below = Won(DuelBots.Adapting), above = Won(DuelBots.UpThere(DuelBots.Adapting));
        Assert.True(below >= 36, $"in the choir {below} of 60");
        Assert.True(above < below, $"upstairs {above}, in the choir {below} of 60");
    }

    [Fact]
    public void LurkerOnCooldown_DoesNotAskForDark()
    {
        int darkCalls = 0;
        var room = DuelRoom.Choir();
        var lurker = DuelGhost.Lurker(new(9, 6.2), new(9, 2.6));
        lurker.Cooldown = 2.0;
        lurker.DarkTime = 0;
        lurker.InDark = false;
        var hooks = new DuelHooks(ComputeLight: (eye, open) => LightField.External(
            eye, open, null,
            isLit: _ => true,
            dark: () => { darkCalls++; return Array.Empty<GeneralPolygon2d>(); },
            borders: () => Array.Empty<Segment2d>()));
        var s = new DuelSimulation(room, seed: 1, new[] { lurker }, hooks: hooks);

        darkCalls = 0;
        s.Step(new DuelInput(Vector2d.Zero, lurker.Position));
        Assert.Equal(0, darkCalls);
    }

    [Fact]
    public void GlareFromBelow_DoesNotDazzleOnDarkLoft()
    {
        // Standing low on the stairs (lamp <= High), the loft floor at y = 9.0 is within 2D line of sight
        // and GlareReach (5 m), yet well behind the upper step in Light.Beyond. LitPart must subtract Beyond
        // so glaring from below never blinds a ghost standing in the dark loft.
        var atLoft = new Vector2d(20.1, 9.0);
        var fromBelow = new Vector2d(20.1, 5.2);
        Assert.True((atLoft - fromBelow).Length < DuelSimulation.GlareReach);

        bool TryGlare(Vector2d hunterAt, out bool coneCovers, out bool glared)
        {
            var g = DuelGhost.Warden(atLoft, hunterAt);
            var s = new DuelSimulation(DuelRoom.ChoirWithLoft(), seed: 1, new[] { g }) { Hunter = hunterAt };
            s.Step(new DuelInput(Vector2d.Zero, atLoft));
            coneCovers = s.GlareCone().Any(p => p.Contains(atLoft));
            s.StartAttack(g, GhostAttack.Sweep);
            glared = false;
            for (int i = 0; i < 60; i++)
            {
                bool now = g.Mood == GhostMood.Windup && g.Timer >= g.Attack!.Windup - DuelSimulation.GlareMoment * 0.5;
                s.Step(new DuelInput(Vector2d.Zero, atLoft, Glare: now));
                if (s.Events.Any(e => e.Kind == DuelEventKind.Glared)) glared = true;
            }
            return s.Light.IsLit(atLoft);
        }

        Assert.False(TryGlare(fromBelow, out bool belowCovers, out bool belowGlared));
        Assert.False(belowCovers, "GlareCone from below must not reach the dark loft");
        Assert.False(belowGlared, "Glaring from below must not blind a ghost in the dark loft");

        // Contrast: standing halfway up the stairs where the loft is lit, the same glare reaches and blinds it.
        Assert.True(TryGlare(new Vector2d(20.1, 6.9), out bool stairCovers, out bool stairGlared));
        Assert.True(stairCovers, "GlareCone from the stairs should reach the lit loft");
        Assert.True(stairGlared, "Glaring from the stairs should blind a ghost on the lit loft");
    }
}
