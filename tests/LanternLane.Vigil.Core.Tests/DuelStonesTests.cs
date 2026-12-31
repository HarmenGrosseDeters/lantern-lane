using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The verger throws the blocks of fallen pillars.</summary>
public class DuelStonesTests
{
    private static readonly Vector2d PillarSW = new(5.4, 4.1);

    /// <summary>He stands over a block and is about to pick it up. The hunter is far enough away for him to do so.</summary>
    private static (DuelSimulation Sim, DuelGhost Warden) Before(Vector2d hunter, Vector2d warden, uint seed = 1)
    {
        var s = new DuelSimulation(seed: seed) { Hunter = hunter };
        var g = s.Ghosts[0];
        g.Position = warden;
        g.Heading = Math.Atan2(hunter.y - warden.y, hunter.x - warden.x);
        g.Cooldown = 0;
        g.FetchUntil = 9;
        s.Stones.Add(new LooseStone { Id = 900, At = warden, From = warden, Fell = 0 });
        return (s, g);
    }

    private static bool Throwing(DuelGhost g) => g is { Mood: GhostMood.Windup, Attack.Shape: AttackShape.Throw };

    private static DuelInput Look(DuelGhost g) => new(Vector2d.Zero, g.Position);

    private static void Until(DuelSimulation s, Func<bool> done, Func<DuelInput> input, double atMost = 4)
    {
        for (int i = 0; i < atMost * 60; i++) { if (done()) return; s.Step(input()); }
        Assert.Fail($"It did not come to that within {atMost} seconds");
    }

    /// <summary>He strikes the pillar at this place from the north.</summary>
    private static void Smash(DuelSimulation s, Vector2d pillar)
    {
        var g = s.Ghosts[0];
        g.Position = pillar + new Vector2d(0, 2.0);
        g.AttackDir = new(0, -1);
        g.Cooldown = 60;
        g.Smashing = true;
        s.StartAttack(g, GhostAttack.Slam);
        g.AttackDir = new(0, -1);
        Until(s, () => g.Mood == GhostMood.Recover, () => new DuelInput(Vector2d.Zero, g.Position));
    }

    private static List<LevelObstacle> Standing(DuelSimulation s) => s.Level.Obstacles.Where(o => o.Active).ToList();

    [Fact]
    public void TheLastTwoPillars_LoseBlocksButHold()
    {
        var s = new DuelSimulation { Hunter = new(9, 6.5) };
        var at = Standing(s).Select(o => o.Center).ToArray();
        foreach (var p in at.Take(2)) { Smash(s, p); Smash(s, p); }
        Assert.Equal(2, Standing(s).Count);
        Assert.Equal(6, s.Stones.Count);
        // the first blow bites a piece out as always
        double whole = Area(s);
        foreach (var p in at.Skip(2)) Smash(s, p);
        double bitten = Area(s);
        Assert.InRange(bitten, 0.4 * whole, 0.95 * whole);
        Assert.Equal(8, s.Stones.Count);
        int falling = s.Pieces.Count;
        // every further one only shakes a block loose, for good
        for (int i = 1; i <= 3; i++)
        {
            foreach (var p in at.Skip(2)) Smash(s, p);
            Assert.Equal(bitten, Area(s), 12);
            Assert.Equal(8 + 2 * i, s.Stones.Count);
        }
        Assert.Equal(2, Standing(s).Count);
        Assert.Equal(falling, s.Pieces.Count);
        foreach (var l in s.Stones) Assert.True((s.Level.ResolveCircleCollision(l.At, DuelSimulation.BlockRadius) - l.At).Length < 1e-9);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void InARoomWithOneOrTwoPillars_TheyFall(int pillars)
    {
        var choir = DuelRoom.Choir();
        var s = new DuelSimulation(choir with { Pillars = choir.Pillars.Take(pillars).ToList() }) { Hunter = new(9, 6.5) };
        foreach (var p in Standing(s).Select(o => o.Center).ToArray()) { Smash(s, p); Smash(s, p); }
        Assert.Empty(Standing(s));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void TheHuntersBlade_DoesNotFellTheLastTwoEither(int down, bool holds)
    {
        var s = new DuelSimulation();
        s.Ghosts[0].Position = new(9, 11.5);
        s.Ghosts[0].Cooldown = 1e9;
        foreach (var o in s.Level.Obstacles.Skip(4 - down)) o.Active = false;
        // so little is left of it that any cut takes all
        var p = s.Level.Obstacles[0];
        s.Level.Obstacles[0] = VigilLevelGeometry.CreateObstacle(p.Id, p.Name, p.Kind, new[] { new Vector2d(5.1, 3.8), new(5.7, 3.8), new(5.7, 4.4), new(5.1, 4.4) }, 2.1);
        s.Level.RebuildAll();
        s.Hunter = new(4.4, 4.1);
        s.Step(new DuelInput(Vector2d.Zero, new(5.4, 3.0), CutHeld: true));
        for (int i = 0; i < 40; i++) s.Step(new DuelInput(Vector2d.Zero, new(5.4, 5.2), CutHeld: i < 5));
        Assert.Equal(holds, s.Level.Obstacles[0].Active);
        if (holds) Assert.Equal(0.36, s.Level.Obstacles[0].Polygon.Area, 9);
    }

    [Fact]
    public void ABite_LeavesOneBlock_AndTheFallTwoMore()
    {
        var s = new DuelSimulation { Hunter = new(14, 10) };
        Smash(s, PillarSW);
        Assert.Single(s.Stones);
        Smash(s, PillarSW);
        Assert.Equal(3, s.Stones.Count);
        Assert.Equal(3, s.Stones.Select(l => l.Id).Distinct().Count());
        // nothing lies inside a stone that still stands, he could not get at it
        foreach (var l in s.Stones) Assert.True((s.Level.ResolveCircleCollision(l.At, DuelSimulation.BlockRadius) - l.At).Length < 1e-9);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(6.5)]
    [InlineData(9)]
    public void WhoeverStandsStill_IsHit_AndEachAnswerWorks(double distance)
    {
        (bool Hit, bool Dropped) Play(string answer, int press)
        {
            var (s, g) = Before(new(9 + distance / 2, 6.5), new(9 - distance / 2, 6.5));
            Until(s, () => Throwing(g), () => Look(g));
            bool dropped = false;
            for (int i = 0; i < 140; i++)
            {
                var line = (s.Hunter - g.Position).Normalized;
                var move = answer switch { "left" => line.Perp * -1, "right" => line.Perp, "towards" => -line, _ => Vector2d.Zero };
                bool now = i == press;
                s.Step(new DuelInput(i >= press && i < press + 20 ? move : Vector2d.Zero, g.Position, Dodge: now && answer != "glare", Glare: now && answer == "glare"));
                dropped |= s.Events.Any(e => e.Kind == DuelEventKind.StoneLanded && e.Amount < 1);
                if (s.HitsTaken > 0) return (true, dropped);
                if (s.Events.Any(e => e.Kind == DuelEventKind.StoneLanded)) break;
            }
            return (false, dropped);
        }
        Assert.True(Play("stand", 999).Hit);
        foreach (string answer in new[] { "left", "right", "towards" })
        {
            int run = 0, best = 0;
            for (int press = 0; press < 110; press++) { run = Play(answer, press).Hit ? 0 : run + 1; best = Math.Max(best, run); }
            Assert.True(best >= 12, $"{answer} at {distance}: only {best / 60.0:0.00} s to press in");
        }
        // the light reaches five metres, from further away it does nothing
        Assert.Equal(distance < DuelSimulation.GlareReach, Enumerable.Range(0, 80).Any(press => Play("glare", press) is { Hit: false, Dropped: true }));
    }

    [Fact]
    public void OnlyTheCircleOnTheFloorCounts_AndItStandsStillBeforeHeThrows()
    {
        int near = 0, clear = 0;
        for (int k = 0; k < 24; k++)
        {
            var (s, g) = Before(new(12, 6.5), new(6, 6.5));
            Until(s, () => g.Mood == GhostMood.Attack, () => Look(g));
            Assert.Single(s.Flying);
            var to = s.Flying[0].To;
            Assert.Contains((to, 0.0), Sight.Matters(s)); // no pillar may hide where it comes down
            double far = DuelSimulation.ThrowRadius + DuelSimulation.HunterRadius * 0.85 + (k % 2 == 0 ? -0.02 : 0.02), a = k * Math.PI / 12;
            s.Hunter = to + new Vector2d(Math.Cos(a), Math.Sin(a)) * far;
            while (s.Flying.Count > 0) s.Step(Look(g));
            Assert.Equal(k % 2 == 0 ? 1 : 0, s.HitsTaken);
            if (k % 2 == 0) near++; else clear++;
        }
        Assert.Equal((12, 12), (near, clear));

        var (t, w) = Before(new(12, 6.5), new(6, 6.5));
        Until(t, () => Throwing(w) && w.Timer >= GhostAttack.Throw.Windup - GhostAttack.Lock, () => Look(w));
        var stands = w.Lands;
        Until(t, () => t.Flying.Count > 0, () => new DuelInput(new Vector2d(0, 1), w.Position));
        Assert.Equal(stands, t.Flying[0].To);
    }

    [Fact]
    public void AStandingPillarInBetween_TakesTheBlock_AndBreaks()
    {
        // the pillar stands on the line between the two
        var (s, g) = Before(PillarSW + new Vector2d(3.2, 0), PillarSW - new Vector2d(3.2, 0));
        g.Fetches = s.Stones[0];
        s.StartAttack(g, GhostAttack.Throw);
        g.Lands = s.Hunter;
        int had = s.Level.Obstacles.Count(o => o.Active);
        double before = Area(s);
        Until(s, () => s.Flying.Count > 0, () => Look(g));
        Assert.NotNull(s.Flying[0].Into);
        Assert.True((s.Flying[0].To - g.Position).Length < 3.2);
        while (s.Flying.Count > 0) s.Step(Look(g));
        Assert.Equal(0, s.HitsTaken);
        Assert.True(Area(s) < before - 0.05 || s.Level.Obstacles.Count(o => o.Active) < had);
        Assert.DoesNotContain(s.Stones, l => l.Id == 900);
    }

    private static double Area(DuelSimulation s) => s.Level.Obstacles.Where(o => o.Active).Sum(o => o.Polygon.Area);

    [Fact]
    public void WhileHeFetches_TheBladeGoesThroughHim_WithTheBlockOverHisHeadHeIsSolid()
    {
        var (s, g) = Before(new(12, 6.5), new(6, 6.5));
        s.Stones[0].At = new(8, 6.5);
        s.Step(Look(g));
        s.Step(Look(g));
        Assert.True(g.Faded);
        Assert.False(s.IsSolid(g));
        Until(s, () => Throwing(g), () => Look(g));
        while (!g.Carries) { Assert.True(g.Faded && !s.IsSolid(g)); s.Step(Look(g)); }
        s.Step(Look(g));
        Assert.False(g.Faded);
        Assert.True(s.IsSolid(g));
        Assert.InRange(g.Timer, DuelSimulation.Heaved, DuelSimulation.Heaved + 0.05);
    }

    [Fact]
    public void BlindedWithTheBlockOverHisHead_HeDropsItOnHimself()
    {
        double Lost(double at, out bool stunned)
        {
            var (s, g) = Before(new(10.5, 6.5), new(6.5, 6.5));
            Until(s, () => Throwing(g) && g.Timer >= at, () => Look(g));
            double hp = g.Hp;
            s.Step(Look(g) with { Glare = true });
            for (int i = 0; i < 40; i++) s.Step(Look(g));
            stunned = g.Mood == GhostMood.Stunned;
            if (stunned) { Assert.Empty(s.Stones); Assert.Empty(s.Flying); Assert.Null(g.Fetches); Assert.False(g.Carries); }
            return hp - g.Hp;
        }
        Assert.Equal(12, Lost(0.62, out bool blinded), 9);
        Assert.True(blinded);
        Assert.Equal(0, Lost(0.02, out blinded), 9); // the hands are still empty, nothing falls on him
        Assert.False(blinded);
    }

    [Fact]
    public void EachBlockIsThrownOnce_AndWithoutStoneHeComesHimself()
    {
        var s = new DuelSimulation(seed: 5) { Hunter = new(12, 6.5) };
        var g = s.Ghosts[0];
        foreach (var o in s.Level.Obstacles) if (o.Kind == ObstacleKind.BrittlePillar) o.Active = false;
        s.Level.RebuildAll();
        for (int i = 0; i < 2; i++) s.Stones.Add(new LooseStone { Id = 900 + i, At = new(6 + i, 6.5), From = new(6, 6.5), Fell = 0 });
        int thrown = 0;
        for (int i = 0; i < 40 * 60; i++)
        {
            // always out of reach, and out of the way of a block in the air
            if (g.Mood == GhostMood.Hunt) s.Hunter = g.Position.x > 9 ? new(4, 6.5) : new(14, 6.5);
            var line = (s.Hunter - g.Position).Normalized;
            s.Step(new DuelInput(s.Flying.Count > 0 ? line.Perp : Vector2d.Zero, g.Position, Dodge: s.Flying.Count > 0 && s.State == HunterState.Free));
            thrown += s.Events.Count(e => e.Kind == DuelEventKind.StoneLifted);
        }
        Assert.Equal(2, thrown);
        Assert.Empty(s.Stones);
        s.Hunter = g.Position + new Vector2d(g.Position.x > 9 ? -5 : 5, 0);
        Until(s, () => g.Mood == GhostMood.Attack && g.Attack!.Shape != AttackShape.Throw, () => Look(g), 8);
    }

    [Fact]
    public void InTheFirstLesson_NothingIsThrown()
    {
        var s = new DuelSimulation(lessons: new DuelLessons()) { Hunter = new(12, 6.5) };
        var g = s.Ghosts[0];
        (g.Position, g.Cooldown) = (new(6, 6.5), 0);
        s.Stones.Add(new LooseStone { Id = 900, At = g.Position, From = g.Position, Fell = 0 });
        for (int i = 0; i < 240; i++)
        {
            s.Step(Look(g));
            Assert.False(Throwing(g));
            Assert.False(g.Faded);
        }
    }

    /// <summary>
    /// The hunter stands still, and between the two lies the shadow of a pillar that a blow has bitten. In these scenes he pushed against
    /// the edge of the shadow for good (17 of 1500 thrown dice).
    /// </summary>
    [Theory]
    [InlineData(388)]
    [InlineData(786)]
    [InlineData(794)]
    [InlineData(1191)]
    [InlineData(1213)]
    public void AShadowAcrossHisWay_DoesNotStopHimForGood(int seed)
    {
        var dice = new Random(seed);
        var s = new DuelSimulation(seed: (uint)seed + 1);
        for (int k = 0; k < s.Level.Obstacles.Count; k++)
        {
            var o = s.Level.Obstacles[k];
            double fate = dice.NextDouble();
            if (fate < 0.3) o.Active = false;
            if (fate is < 0.3 or >= 0.7) continue;
            double a = dice.NextDouble() * 6.28;
            var d = new Vector2d(Math.Cos(a), Math.Sin(a));
            if (StoneBreak.Of(o, o.Center + d * 2, -1 * d).Stays is { } stays)
                s.Level.Obstacles[k] = VigilLevelGeometry.CreateObstacle(o.Id, o.Name, o.Kind, stays.Outer.Vertices.ToArray(), o.ExtrudeHeight, o.Integrity);
        }
        s.Level.RebuildAll();
        Vector2d Place() => s.Level.ResolveCircleCollision(new Vector2d(1.5 + 15 * dice.NextDouble(), 1.5 + 10 * dice.NextDouble()), 0.6);
        s.Hunter = Place();
        var g = s.Ghosts[0];
        g.Position = Place();
        g.NextThrow = 1e9; // on foot
        Until(s, () => s.HitsTaken > 0, () => Look(g), 25);
    }

    [Theory]
    [InlineData(4.1, false)] // in the shadow of the pillar
    [InlineData(8.0, true)]
    public void HeOnlyGoesForBlocksInTheLight(double y, bool goes)
    {
        var (s, g) = Before(new(12, 4.1), new(3.6, 6.5));
        s.Stones[0].At = new(3.4, y);
        s.Step(Look(g));
        Assert.Equal(goes, s.Light.IsLit(s.Stones[0].At));
        s.Step(Look(g));
        Assert.Equal(goes ? s.Stones[0] : null, g.Fetches);
    }

    [Fact]
    public void KeepingAway_WinsNothing_AndTheSameFightRunsTheSameWay()
    {
        DuelBots.Bot away = (s, r, m) =>
        {
            var i = DuelBots.Adapting(s, r, m);
            var g = s.Ghosts[0];
            var d = s.Hunter - g.Position;
            if (!g.Alive || i.Dodge || i.Glare || g.Mood is GhostMood.Recover or GhostMood.Stunned) return i;
            return i with { Move = d.Length > 5.5 ? Vector2d.Zero : d.Normalized, Strike = false, CutHeld = false };
        };
        List<string> Go(uint seed, out bool won, out int thrown)
        {
            var log = new List<string>();
            int n = 0;
            won = DuelBots.Play(away, seed, 60, (s, _) =>
            {
                n += s.Events.Count(e => e.Kind == DuelEventKind.StoneLifted);
                foreach (var e in s.Events) log.Add($"{s.Time:R} {e.Kind} {e.At.x:R} {e.At.y:R} {e.Amount:R}");
            }).Won;
            thrown = n;
            return log;
        }
        var runs = Enumerable.Range(1, 12).AsParallel().AsOrdered().Select(k => { Go((uint)k, out bool won, out int thrown); return (won, thrown); }).ToList();
        Assert.True(runs.Count(r => r.won) <= 2, $"{runs.Count(r => r.won)} of 12 won");
        Assert.True(runs.All(r => r.thrown >= 2), string.Join(" ", runs.Select(r => r.thrown)));
        Assert.Equal(Go(3, out _, out _), Go(3, out _, out _));
    }
}
