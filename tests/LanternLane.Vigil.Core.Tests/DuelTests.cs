using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class DuelTests
{
    private static readonly Vector2d PillarSW = new(5.4, 4.1);

    private static GeneralPolygon2d Octagon(Vector2d c, double r) => new(new Polygon2d(Enumerable.Range(0, 8)
        .Select(k => c + new Vector2d(Math.Cos(Math.PI / 8 + k * Math.PI / 4), Math.Sin(Math.PI / 8 + k * Math.PI / 4)) * r)));

    private static (DuelSimulation Sim, DuelGhost Warden) Fight(Vector2d hunter, Vector2d warden, double heading = -Math.PI / 2)
    {
        var s = new DuelSimulation { Hunter = hunter };
        var g = s.Ghosts[0];
        g.Position = warden;
        g.Heading = heading;
        g.Cooldown = 60;
        return (s, g);
    }

    private static void Run(DuelSimulation s, double seconds, Func<DuelInput> input, Action? each = null)
    {
        for (int i = 0; i < seconds * 60; i++) { s.Step(input()); each?.Invoke(); }
    }

    private static void Stroke(DuelSimulation s, Vector2d from, Vector2d to)
    {
        s.Step(new DuelInput(Vector2d.Zero, from, CutHeld: true));
        for (int i = 0; i < 6; i++) s.Step(new DuelInput(Vector2d.Zero, to, CutHeld: true));
        for (int i = 0; i < 60; i++) s.Step(new DuelInput(Vector2d.Zero, to));
    }

    // ---------------------------------------------------------------- the blade

    [Theory]
    [InlineData(-2, 0.3, 2, 0.3)]
    [InlineData(-2, -1.1, 2, 1.4)]
    [InlineData(0.2, -2, -0.4, 2)]
    public void Blade_PartsLieExactlyOnBothSidesOfTheStroke(double ax, double ay, double bx, double by)
    {
        var body = Octagon(Vector2d.Zero, 0.85);
        Vector2d a = new(ax, ay), b = new(bx, by);
        var cut = Blade.Cut(body, a, b, 0.1);
        Assert.NotNull(cut.Stays);
        var fall = Assert.Single(cut.Falls);
        Assert.True(cut.Stays!.Area >= fall.Area);

        var n = (b - a).Normalized.Perp;
        double Side(Vector2d p) => (p - a).Dot(n);
        double sign = Math.Sign(Side(VigilLevelGeometry.ComputeCentroid(fall.Outer)));
        Assert.All(fall.Outer.Vertices, p => Assert.True(Side(p) * sign >= Blade.Kerf / 2 - 1e-5));
        Assert.All(cut.Stays.Outer.Vertices, p => Assert.True(Side(p) * sign <= -Blade.Kerf / 2 + 1e-5));
        double lost = body.Area - fall.Area - cut.Stays.Area;
        Assert.InRange(lost, Blade.Kerf * 0.8, Blade.Kerf * 1.9); // only the width of the blade is gone
    }

    [Fact]
    public void Blade_SlitStaysAndASecondStrokeFreesThePiece()
    {
        var body = Octagon(Vector2d.Zero, 0.85);
        var first = Blade.Cut(body, new(-2, 0.1), new(0.1, 0.1), 0.1);
        Assert.True(first.Touched);
        Assert.Empty(first.Falls);
        var second = Blade.Cut(first.Stays!, new(0.05, 2), new(0.05, -0.1), 0.1);
        var piece = Assert.Single(second.Falls);
        Assert.InRange(piece.Area, 0.3, 0.6); // about a quarter
        Assert.False(Blade.Cut(body, new(3, 3), new(4, 3), 0.1).Touched);
    }

    [Fact]
    public void CutPillar_ChangesTheShadowAndTheWay()
    {
        var (s, _) = Fight(PillarSW + new Vector2d(0, -1.6), new(16, 11));
        double full = s.Level.Obstacles[0].Polygon.Area;
        s.Step(new DuelInput(Vector2d.Zero, PillarSW));
        double shade = s.Light.Dark.Where(d => d.Outer.Bounds.Min.y > PillarSW.y - 1).Sum(d => d.Area);
        Stroke(s, PillarSW + new Vector2d(0.05, -0.95), PillarSW + new Vector2d(0.05, 0.89));
        var left = s.Level.Obstacles[0];
        Assert.True(left.Active);
        Assert.InRange(left.Polygon.Area, full * 0.3, full * 0.6);
        Assert.NotEmpty(s.Pieces);
        double less = s.Light.Dark.Where(d => d.Outer.Bounds.Min.y > PillarSW.y - 1).Sum(d => d.Area);
        Assert.True(less < shade * 0.8, $"shadow {shade:0.0} before, {less:0.0} after");
    }

    [Fact]
    public void FallingStone_StunsAndHurtsTheGhostItHits()
    {
        var (s, g) = Fight(PillarSW + new Vector2d(0, -1.5), PillarSW + new Vector2d(1.75, 0.1));
        g.Seal = null;
        g.Hp = g.MaxHp;
        s.Step(new DuelInput(Vector2d.Zero, PillarSW));
        bool hit = false;
        s.Step(new DuelInput(Vector2d.Zero, PillarSW + new Vector2d(0.1, -0.95), CutHeld: true));
        for (int i = 0; i < 60; i++)
        {
            g.Position = hit ? g.Position : PillarSW + new Vector2d(1.75, 0.1);
            s.Step(new DuelInput(Vector2d.Zero, PillarSW + new Vector2d(0.1, 0.95), CutHeld: i < 5));
            hit |= s.Events.Any(e => e.Kind == DuelEventKind.ChunkHit);
        }
        Assert.True(hit);
        Assert.True(g.Hp < g.MaxHp - 13);
        Assert.Equal(GhostMood.Stunned, g.Mood);
    }

    [Fact]
    public void Plate_StopsStrikesUntilItIsCutOff()
    {
        var (s, g) = Fight(new(9, 6), new(9, 7.4));
        double hp = g.Hp;
        Assert.True(g.Bare(s.Hunter) < 0.5);
        s.Step(new DuelInput(Vector2d.Zero, g.Position, Strike: true));
        var seen = new List<DuelEventKind>();
        Run(s, 0.4, () => new DuelInput(Vector2d.Zero, g.Position), () => seen.AddRange(s.Events.Select(e => e.Kind)));
        Assert.Contains(DuelEventKind.Clang, seen);
        Assert.Equal(hp, g.Hp);

        g.Position = new(9, 7.4);
        g.Heading = -Math.PI / 2;
        double plate = g.Armour!.Area;
        s.Hunter = new(9, 6);
        Stroke(s, new(8.0, 7.35), new(10.0, 7.35)); // across the front half
        Assert.True(g.Armour == null || g.Armour.Area < plate * 0.75);
        Assert.Contains(s.Pieces, p => p.Iron);
    }

    [Fact]
    public void Warden_TurnsWholePlateToTheHunter()
    {
        var (s, g) = Fight(new(9, 4), new(9, 7.4));
        g.Armour = Blade.Cut(g.Armour!, new(0.1, -2), new(0.1, 2), 0.05).Stays; // lost its front or back
        s.Step(new DuelInput(Vector2d.Zero, g.Position));
        Run(s, 1.6, () => new DuelInput(Vector2d.Zero, g.Position), () => g.Position = new(9, 7.4));
        Assert.True(g.Bare(s.Hunter) < 0.5, $"bare {g.Bare(s.Hunter)}");
    }

    // ---------------------------------------------------------------- the shadow

    [Fact]
    public void Shadow_IsTheRoomWithoutLightAndStone()
    {
        var s = new DuelSimulation { Hunter = new(9, 6.5) };
        s.Step(new DuelInput(Vector2d.Zero, new(9, 9)));
        double stone = s.Level.Obstacles.Sum(o => o.Polygon.Area);
        double lit = Math.Abs(s.Light.Seen!.SignedArea), dark = s.Light.Dark.Sum(d => d.Area);
        Assert.InRange(lit + dark + stone, s.Level.OuterBoundary.Area - 0.3, s.Level.OuterBoundary.Area + 0.01);
        Assert.Equal(4, s.Light.Dark.Count);
        Assert.Equal(8, s.Light.Borders.Count); // two per pillar, all along rays of the lantern
        Assert.All(s.Light.Borders, b => Assert.True(Math.Abs(b.Direction.DotPerp((b.Center - s.Light.Eye).Normalized)) < 1e-3));
    }

    [Fact]
    public void Warden_CannotLeaveTheShadowOfAPillar()
    {
        var (s, g) = Fight(PillarSW + new Vector2d(0, -2), PillarSW + new Vector2d(0, 2.6));
        g.InDark = true;
        var way = new List<bool>();
        Run(s, 1.5, () => new DuelInput(Vector2d.Zero, PillarSW), () => way.Add(s.Light.IsDark(g.Position)));
        Assert.All(way, Assert.True);
        // the same time with the shutter closed: no border, nothing holds it
        var (f, h) = Fight(PillarSW + new Vector2d(0, -2), PillarSW + new Vector2d(0, 2.6));
        h.InDark = true;
        Run(f, 1.5, () => new DuelInput(Vector2d.Zero, PillarSW, ShutterHeld: true));
        Assert.True((h.Position - (PillarSW + new Vector2d(0, 2.6))).Length > (g.Position - (PillarSW + new Vector2d(0, 2.6))).Length + 0.5);
    }

    [Fact]
    public void SlowBorderPushes_FastBorderSwallows()
    {
        double Sweep(double speed, out bool dark)
        {
            // the hunter goes left, so the shadow comes in from the left and moves right
            var (s, g) = Fight(PillarSW + new Vector2d(1.6, -2.4), PillarSW + new Vector2d(0.4, 2.4));
            g.Mood = GhostMood.Stunned;
            g.Timer = -5;
            double x = g.Position.x;
            for (double t = 0; t < 1.6 / speed; t += DuelSimulation.Dt)
            {
                s.Hunter = PillarSW + new Vector2d(1.6 - speed * t, -2.4);
                s.Step(new DuelInput(Vector2d.Zero, s.Hunter + new Vector2d(0, 5)));
            }
            dark = g.InDark;
            return g.Position.x - x;
        }
        double slow = Sweep(1.2, out bool slowDark);
        double fast = Sweep(24, out bool fastDark);
        Assert.False(slowDark);
        Assert.True(slow > 0.6, $"pushed {slow:0.00} m");
        Assert.True(fastDark);
        Assert.True(fast < 0.6, $"pushed {fast:0.00} m");
    }

    [Fact]
    public void Warden_BetweenBorderAndWallIsCrushed()
    {
        // the hunter walks north, so the shadow of the pillar comes down on the ghost at the south wall
        var (s, g) = Fight(new(8, 4.2), new(3.0, 0.52));
        g.Mood = GhostMood.Stunned;
        g.Timer = -9;
        double hp = g.Hp;
        bool pinned = false;
        for (double y = 4.2; y < 9 && !pinned; y += 2 * DuelSimulation.Dt)
        {
            s.Hunter = new(8, y);
            s.Step(new DuelInput(Vector2d.Zero, PillarSW));
            pinned = s.Events.Any(e => e.Kind == DuelEventKind.Pinned);
        }
        Assert.True(pinned);
        Assert.True(g.Hp <= hp - 10);
        Assert.InRange(g.Timer, -1.95, -1.8);
    }

    [Fact]
    public void Warden_BreaksThePillarThatHoldsIt()
    {
        var (s, g) = Fight(PillarSW + new Vector2d(0, -2.4), PillarSW + new Vector2d(0, 2.2));
        g.InDark = true;
        g.Cooldown = 0;
        double when = 0;
        Run(s, 6, () => new DuelInput(Vector2d.Zero, PillarSW), () => { if (when == 0 && !s.Level.Obstacles[0].Active) when = s.Time; });
        Assert.InRange(when, 2.5, 5.5); // long enough to use, short enough to matter
    }

    // ---------------------------------------------------------------- salt

    private static void Ring(DuelSimulation s, Vector2d c, double r, Action? each = null)
    {
        for (int i = 0; i < 400 && s.Seal == null; i++)
        {
            double a = i * 0.075 / r;
            s.Hunter = c + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
            each?.Invoke();
            s.Step(new DuelInput(Vector2d.Zero, c, SaltHeld: true));
        }
    }

    [Fact]
    public void SaltRing_HoldsTheGhost_AndASmallRingIsStronger()
    {
        SaltSeal Close(double r, out DuelGhost g, out DuelSimulation s)
        {
            (s, g) = Fight(new Vector2d(9, 6.5) + new Vector2d(r, 0), new(9, 6.5));
            var ghost = g;
            Ring(s, new(9, 6.5), r, () => ghost.Position = new(9, 6.5));
            Assert.NotNull(s.Seal);
            Assert.Same(s.Seal, g.Seal);
            return s.Seal!;
        }
        var small = Close(1.3, out var held, out var sim);
        var large = Close(2.4, out _, out _);
        Assert.True(small.Area < large.Area);
        Assert.True(small.Power > large.Power * 1.8);
        Assert.True(small.FullLife > large.FullLife);

        double hp = held.Hp;
        sim.Hunter = new(9, 2);
        int inside = 0, steps = 0;
        Run(sim, small.FullLife - 0.3, () => new DuelInput(Vector2d.Zero, held.Position), () => { steps++; if (small.Ring.Contains(held.Position)) inside++; });
        Assert.Equal(steps, inside);
        Assert.True(held.Hp < hp - 25);
        Run(sim, 0.6, () => new DuelInput(Vector2d.Zero, held.Position));
        Assert.Null(held.Seal);
    }

    [Fact]
    public void SaltLine_ClosesACornerTogetherWithTheWall()
    {
        var (s, g) = Fight(new(0.4, 5.4), new(1.0, 1.9));
        // from the west wall to the south wall, around the ghost in the corner
        var way = new[] { new Vector2d(0.36, 5.0), new(2.6, 4.6), new(4.6, 2.2), new(4.9, 0.36) };
        for (int k = 0; k + 1 < way.Length && s.Seal == null; k++)
        {
            double l = (way[k + 1] - way[k]).Length;
            for (double t = 0; t <= l && s.Seal == null; t += 0.08)
            {
                g.Position = new(1.6, 1.9);
                s.Hunter = way[k] + (way[k + 1] - way[k]) * (t / l);
                s.Step(new DuelInput(Vector2d.Zero, g.Position, SaltHeld: true));
            }
        }
        for (int i = 0; i < 10 && s.Seal == null; i++) { s.Hunter = way[^1] + new Vector2d(0.05 * i, 0); s.Step(new DuelInput(Vector2d.Zero, g.Position, SaltHeld: true)); }
        Assert.NotNull(s.Seal);
        Assert.Same(s.Seal, g.Seal);
        Assert.InRange(s.Seal!.Area, 14, 18);
    }

    [Fact]
    public void OpenLine_IsScatteredAndSlowsTheGhost()
    {
        var (s, g) = Fight(new(7, 6.5), new(9, 9));
        for (int i = 0; i < 40; i++) { g.Position = new(9, 9); s.Hunter = new(7 + i * 0.1, 6.5); s.Step(new DuelInput(Vector2d.Zero, g.Position, SaltHeld: true)); }
        int grains = s.SaltLine.Count;
        g.Position = new(9, 6.5);
        s.Step(new DuelInput(Vector2d.Zero, g.Position));
        Assert.True(s.SaltLine.Count < grains);
        Assert.True(g.Slow > 0);
        Assert.Null(g.Seal);
    }

    // ---------------------------------------------------------------- the ghosts

    [Fact]
    public void Memory_ExpectsOnlyWhatIsRepeated()
    {
        var m = new HabitMemory();
        m.Note(Habit.DodgeLeft);
        Assert.Equal(Habit.None, m.Expect);
        m.Note(Habit.DodgeLeft);
        Assert.Equal(Habit.DodgeLeft, m.Expect);
        m.Note(Habit.Parry);
        m.Note(Habit.DodgeRight);
        Assert.Equal(Habit.None, m.Expect);
    }

    public static IEnumerable<object[]> AllAttacks()
    {
        foreach (var a in new[] { GhostAttack.Sweep, GhostAttack.Slam, GhostAttack.HookLeft, GhostAttack.HookRight, GhostAttack.LateSweep })
            foreach (double d in new[] { 1.1, 1.8, 2.6 })
                yield return new object[] { a.Shape, d };
        foreach (double d in new[] { 1.5, 3.0, 4.8 }) yield return new object[] { AttackShape.Leap, d };
    }

    /// <summary>
    /// No attack without a way out: at least two different kinds of answer work, each with a margin of 0.08 s for the moment to press.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllAttacks))]
    public void EveryAttack_CanBeAnsweredInTwoWays(AttackShape shape, double distance)
    {
        var attack = new[] { GhostAttack.Sweep, GhostAttack.Slam, GhostAttack.HookLeft, GhostAttack.HookRight, GhostAttack.LateSweep, GhostAttack.Leap }.Single(a => a.Shape == shape);
        bool Survives(string answer, int press)
        {
            var (s, g) = Fight(new(9, 6.5), new(9, 6.5 + distance));
            if (shape == AttackShape.Leap)
            {
                g.Mood = GhostMood.Gone;
                g = new DuelGhost { Id = 2, Kind = GhostKind.Lurker, Radius = 0.42, MaxHp = 46, Hp = 46, Position = new(9, 6.5 + distance), Heading = -Math.PI / 2, Goal = new(9, 6.5 + distance) };
                s.Ghosts.Add(g);
            }
            s.StartAttack(g, attack);
            for (int i = 0; i < 110; i++)
            {
                var line = (s.Hunter - g.Position).Normalized;
                var left = new Vector2d(-line.y, line.x);
                var move = answer switch { "left" => left, "right" => -1 * left, "back" => line, _ => Vector2d.Zero };
                bool now = i == press;
                s.Step(new DuelInput(i >= press && i < press + 20 ? move : Vector2d.Zero, g.Position, Dodge: now && answer != "parry", Parry: now && answer == "parry"));
                if (s.HitsTaken > 0) return false;
                if (g.Mood is GhostMood.Recover or GhostMood.Exposed) return true;
            }
            return true;
        }
        Assert.False(Survives("stand", 999));
        var works = new List<string>();
        foreach (string answer in new[] { "left", "right", "back", "parry" })
        {
            int run = 0, best = 0;
            for (int press = 12; press < 80; press++) { run = Survives(answer, press) ? run + 1 : 0; best = Math.Max(best, run); }
            if (best >= 5) works.Add(answer);
        }
        Assert.True(works.Count >= 2, $"{shape} at {distance}: only {string.Join(", ", works)}");
    }

    [Fact]
    public void Ghosts_TakeTurns_AndGiveTimeBetweenAttacks()
    {
        for (uint seed = 1; seed <= 12; seed++)
        {
            double lastBlow = -1;
            DuelBots.Play(DuelBots.Adapting, seed, 60, (s, _) =>
            {
                Assert.True(s.Ghosts.Count(g => g.Alive && g.Busy) <= 1);
                if (!s.Events.Any(e => e.Kind is DuelEventKind.GhostStrike or DuelEventKind.Leap)) return;
                if (lastBlow >= 0) Assert.True(s.Time - lastBlow > 0.9, $"two blows within {s.Time - lastBlow:0.00} s");
                lastBlow = s.Time;
            });
        }
    }

    [Fact]
    public void SameInput_SameFight()
    {
        string Log()
        {
            var sb = new System.Text.StringBuilder();
            DuelBots.Play(DuelBots.Adapting, 5, 40, (s, _) => { sb.Append(s.Hunter.x.ToString("R")).Append(s.Ghosts.Sum(g => g.Position.y + g.Hp).ToString("R")); });
            return sb.ToString();
        }
        Assert.Equal(Log(), Log());
    }

    [Fact]
    public void RepeatingOneTactic_LosesMoreOftenThanAdapting()
    {
        const int n = 24;
        int Wins(DuelBots.Bot b) => Enumerable.Range(1, n).AsParallel().Count(i => DuelBots.Play(b, (uint)i, 90).Won);
        Assert.Equal(0, Wins(DuelBots.Idle));
        Assert.Equal(0, Wins(DuelBots.Mash));
        Assert.Equal(0, Wins(DuelBots.Chop));
        int adapting = Wins(DuelBots.Adapting);
        Assert.True(adapting >= n * 0.65, $"adapting wins {adapting} of {n}");
        foreach (var h in new[] { Habit.DodgeLeft, Habit.DodgeRight, Habit.DodgeBack, Habit.Parry })
        {
            int w = Wins(DuelBots.Always(h));
            Assert.True(w <= adapting * 0.65, $"always {h} wins {w}, adapting {adapting}");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StrokeBegunWhileBusy_StartsWhenTheHunterIsFree(bool keepHolding)
    {
        var (s, _) = Fight(new(9, 2), new(9, 11));
        var aim = new Vector2d(9, 4);
        s.Step(new DuelInput(Vector2d.Zero, aim, Parry: true));
        while (s.StateTime < DuelSimulation.ParryTotal - 0.08) s.Step(new DuelInput(Vector2d.Zero, aim));
        Assert.Equal(HunterState.Parry, s.State);
        bool swung = false;
        for (int i = 0; i < 60; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, aim, CutHeld: i == 0 || keepHolding && i < 20));
            swung |= s.Events.Any(e => e.Kind == DuelEventKind.CutSwing);
        }
        Assert.True(swung);
    }

    [Fact]
    public void Blade_GoesThroughAGhostInTheDark_AndHitsAHeldOneTwiceAsHard()
    {
        double Lost(bool shutter, bool held, bool cut)
        {
            var (s, g) = Fight(new(9, 6), new(9, 7.4));
            g.Armour = null;
            if (held) { g.Mood = GhostMood.Stunned; g.Timer = -5; }
            DuelInput In(bool strike, bool draw) => new(Vector2d.Zero, g.Position, Strike: strike, CutHeld: draw, ShutterHeld: shutter);
            s.Step(In(!cut, cut));
            Run(s, 0.6, () => In(false, false));
            return g.MaxHp - g.Hp;
        }
        foreach (bool cut in new[] { false, true })
        {
            double open = Lost(false, false, cut);
            Assert.True(open > 5);
            Assert.Equal(0, Lost(true, false, cut));
            Assert.Equal(open * DuelSimulation.HeldFactor, Lost(false, true, cut), 6);
            Assert.True(DuelSimulation.HeldFactor > 1.5);
        }
    }

    [Fact]
    public void Lurker_IsExposedWhenItsShadowIsPulledAway()
    {
        (GhostMood Mood, bool Solid) After(bool moveTheLight)
        {
            var (s, g) = Fight(PillarSW + new Vector2d(0, -2), new(16, 11));
            var l = new DuelGhost { Id = 2, Kind = GhostKind.Lurker, Radius = 0.42, MaxHp = 46, Hp = 46, Position = PillarSW + new Vector2d(0, 2.2), InDark = true, Cooldown = 60, Knows = s.Hunter };
            s.Ghosts.Add(l);
            Run(s, 0.2, () => new DuelInput(Vector2d.Zero, PillarSW));
            Assert.False(s.IsSolid(l));
            if (moveTheLight) s.Hunter = l.Position + new Vector2d(3, 0);
            Run(s, 0.1, () => new DuelInput(Vector2d.Zero, PillarSW));
            return (l.Mood, s.IsSolid(l));
        }
        Assert.Equal((GhostMood.Exposed, true), After(true));
        Assert.Equal((GhostMood.Hunt, false), After(false));
    }
}
