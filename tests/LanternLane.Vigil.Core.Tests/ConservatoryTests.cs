using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>
/// Rules, terrace light rays, doors, mirror pickup, determinism, and 60-fight bot balance for the Conservatory (first-loop.md #3).
/// </summary>
public class ConservatoryTests
{
    private readonly ITestOutputHelper output;
    public ConservatoryTests(ITestOutputHelper output) => this.output = output;

    private static DuelSimulation Fight(uint seed = 1) => Conservatory.Enter(seed);

    private static readonly Vector2d TerraceMid = new(10.0, 18.8);
    private static readonly Vector2d StairMid = new(10.0, 15.1);
    private static readonly Vector2d StairFoot = new(10.0, 12.6);
    private static readonly Vector2d WestOfWall = new(6.4, 18.0);

    [Fact]
    public void Dimensions_Terrace_Stair_AndColumns_MatchSpec()
    {
        var s = Fight();
        var b = s.Level.OuterBoundary.Bounds;
        Assert.Equal(0, b.Min.x, 6);
        Assert.Equal(12, b.Max.x, 6);
        Assert.Equal(0, b.Min.y, 6);
        Assert.Equal(21, b.Max.y, 6);

        var loft = s.Loft!;
        Assert.Equal(0, loft.Height(Conservatory.Arrival), 6);
        Assert.Equal(0, loft.Height(StairFoot), 6);
        Assert.Equal(0, loft.Height(WestOfWall), 6);
        Assert.Equal(Conservatory.TerraceHeight / 2, loft.Height(StairMid), 6);
        Assert.Equal(Conservatory.TerraceHeight, loft.Height(TerraceMid), 6);
        Assert.Equal(8.0, loft.Floor.Bounds.Min.x, 6);
        Assert.Equal(12.0, loft.Floor.Bounds.Max.x, 6);
        Assert.Equal(16.5, loft.Floor.Bounds.Min.y, 6);
        Assert.Equal(21.0, loft.Floor.Bounds.Max.y, 6);
        Assert.True(loft.High + Loft.Parapet > loft.High + Loft.Lantern);

        // Two lurkers, three slender iron cover columns inside the lower floor
        Assert.Equal(3, s.Ghosts.Count);
        Assert.Equal(GhostKind.Lurker, s.Ghosts[0].Kind);
        Assert.All(s.Ghosts.Skip(1), g => Assert.Equal(GhostKind.Moth, g.Kind));
        Assert.InRange(s.Level.Obstacles.Count, 2, 3);
        Assert.All(s.Level.Obstacles, o =>
        {
            Assert.InRange(o.Center.x, 1.0, 11.0);
            Assert.InRange(o.Center.y, 1.0, 13.0);
        });

        // Navigation connects arrival -> mirror -> stair foot -> terrace
        Assert.True(s.Level.FindNavPath(Conservatory.Arrival, Conservatory.MirrorAt).Ok);
        Assert.True(s.Level.FindNavPath(Conservatory.MirrorAt, TerraceMid).Ok);
    }

    [Fact]
    public void Doors_ReturnExactNamesOnly_AndNotInSouthWall()
    {
        Assert.Null(Conservatory.Door(Conservatory.Arrival));
        Assert.Null(Conservatory.Door(Conservatory.MirrorAt));
        Assert.Null(Conservatory.Door(new Vector2d(6.0, 0.35))); // south wall has no exit
        Assert.Null(Conservatory.Door(new Vector2d(11.6, 5.0))); // lower east wall has no exit

        Assert.Equal("conservatory", Conservatory.Door(new Vector2d(0.35, Conservatory.ConservatoryDoorY)));
        Assert.Equal("terrace", Conservatory.Door(new Vector2d(11.65, Conservatory.TerraceDoorY)));
    }

    [Fact]
    public void FoldingMirror_AtSouthEnd_CanBePickedOnce()
    {
        Assert.InRange(Conservatory.MirrorAt.y, 0.8, 2.5);
        Assert.False(Conservatory.CanPickMirror(Conservatory.Arrival, picked: false));
        Assert.True(Conservatory.CanPickMirror(Conservatory.MirrorAt + new Vector2d(0.4, 0.2), picked: false));
        Assert.False(Conservatory.CanPickMirror(Conservatory.MirrorAt, picked: true));
    }

    [Fact]
    public void Lightning_ShowsMomentarily_AndTriggersThunderDeterministically()
    {
        Assert.Equal(0, Conservatory.LightningStrength(0));
        Assert.Equal(0, Conservatory.LightningStrength(double.NaN));
        Assert.False(Conservatory.LightningReveals(0));

        double peak = Enumerable.Range(0, 1200)
            .Select(i => Conservatory.LightningStrength(i * DuelSimulation.Dt))
            .Max();
        Assert.True(peak >= 0.95, $"expected flash peak >= 0.95, got {peak:0.00}");

        int revealedSteps = Enumerable.Range(0, (int)(Conservatory.LightningPeriod / DuelSimulation.Dt))
            .Count(i => Conservatory.LightningReveals(Conservatory.LightningOffset + i * DuelSimulation.Dt));
        Assert.InRange(revealedSteps, 12, 36); // brief ~0.2..0.6 s flash per cycle

        int claps = 0;
        for (int i = 1; i <= 1800; i++)
            if (Conservatory.ThunderTriggered((i - 1) * DuelSimulation.Dt, i * DuelSimulation.Dt))
                claps++;
        Assert.InRange(claps, 3, 5); // ~30 s => 3..4 thunder claps
    }

    /// <summary>Every ray from the lantern to the ground matches the exact 3D heights across stair, terrace, and dividing wall.</summary>
    [Fact]
    public void Light_StopsAtUpperStepAndDividingWall_AsInReal3D()
    {
        var s = Fight();
        var loft = s.Loft!;
        var dice = new Random(19);
        bool Free(Vector2d p, double off) =>
            s.Level.OuterBoundary.Contains(p)
            && s.Level.OuterBoundary.DistanceSquared(p) > off * off
            && s.Level.Obstacles.All(o => !o.Polygon.Contains(p) && o.Polygon.Outer.DistanceSquared(p) > off * off);

        Vector2d Somewhere(int pick) => pick % 3 == 0
            ? new(8.1 + 3.8 * dice.NextDouble(), 13.8 + 7.1 * dice.NextDouble())
            : new(12.0 * dice.NextDouble(), 21.0 * dice.NextDouble());

        int shaded = 0, seen = 0;
        for (int k = 0; k < 90; k++)
        {
            Vector2d hunter = Somewhere(k);
            double a = dice.NextDouble() * Math.PI * 2;
            var eye = hunter + new Vector2d(Math.Cos(a), Math.Sin(a)) * 0.45;
            if (!Free(hunter, 0.36) || !Free(eye, 0.06)) continue;
            var light = LightField.Compute(s.Level, eye, true, loft.Dark(hunter, eye));
            double lamp = loft.Height(hunter) + Loft.Lantern;
            for (int i = 0; i < 120; i++)
            {
                var p = Somewhere(i);
                if (!Free(p, 0.03) || light.NearestBorder(p) is { Distance: < 0.03 }) continue;
                bool open = s.Level.HasLineOfSight(eye, p), lit = open;
                double end = loft.Height(p);
                for (int j = 1; lit && j < 400; j++)
                    lit = loft.Height(eye + (p - eye) * (j / 400.0)) <= lamp + (end - lamp) * (j / 400.0) + 1e-3;
                bool rulesLit = light.Seen!.Contains(p) && (light.Beyond == null || !light.Beyond.Contains(p));
                Assert.True(lit == rulesLit, $"hunter {hunter}, eye {eye}, place {p}: 3D lit={lit}, rules={rulesLit}");
                if (open && !lit) shaded++;
                if (lit) seen++;
            }
        }
        Assert.True(shaded > 80 && seen > 400, $"shaded={shaded}, seen={seen}");
    }

    [Fact]
    public void DividingWall_BlocksLightAndBladeBetweenLowerFloorAndTerrace()
    {
        var s = Fight();
        s.Hunter = new Vector2d(8.6, 18.5); // on terrace just east of dividing wall
        var g = s.Ghosts[0];
        g.Position = new Vector2d(7.1, 18.5); // lower floor just west of dividing wall
        s.Step(new DuelInput(Vector2d.Zero, g.Position));

        Assert.True(s.Light.IsDark(g.Position), "lantern on terrace must not shine over dividing wall");
        g.Seal = new SaltSeal { Ring = new Polygon2d(Polygon2d.MakeCircle(0.8, 12).Vertices.Select(v => v + g.Position)), Life = 9, FullLife = 9 };
        double before = g.Hp;
        for (int i = 0; i < 30; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position, Strike: i == 5));
        Assert.Equal(before, g.Hp);
    }

    [Fact]
    public void Determinism_And_Reuse_ProduceIdenticalRuns()
    {
        var a = DuelBots.Play(DuelBots.Adapting, seed: 7, limit: 90, fight: Fight);
        var b = DuelBots.Play(DuelBots.Adapting, seed: 7, limit: 90, fight: Fight);
        Assert.Equal(a.Won, b.Won);
        Assert.Equal(a.Lost, b.Lost);
        Assert.Equal(a.Time, b.Time);
        Assert.Equal(a.Hp, b.Hp);
        Assert.Equal(a.Hits, b.Hits);
        Assert.Equal(a.Sim.Hunter.x, b.Sim.Hunter.x);
        Assert.Equal(a.Sim.Hunter.y, b.Sim.Hunter.y);
    }

    [Fact]
    public void Conservatory_SixtyFights_TheSlowPlayerWinsMostly()
    {
        const int n = 60;
        var bots = new (string Name, DuelBots.Bot Bot, int MinWins, int MaxWins)[]
        {
            ("Adapting",           DuelBots.Adapting,                  54, 60), // it is the third fight of the game
            ("Slow",               DuelBots.Slow(Lesson.Dodge, Lesson.Strike, Lesson.Cut, Lesson.Glare), 42, 57), // 70%..95%
            ("Idle",               DuelBots.Idle,                       0,  0), // 0%
            ("Cling(true)",        DuelBots.Cling(true),                0, 24), // <=40%
            ("GlareAll",           DuelBots.GlareAll,                   0, 24), // <=40%
            // The moths are lighter than a second lurker: a player who reacts to every dive in time comes through with one habit,
            // but hurt; MothTests asks for that.
            ("Always(DodgeBack)",  DuelBots.Always(Habit.DodgeBack),    0, 60), // info check
            ("Always(Glare)",      DuelBots.Always(Habit.Glare),        0, 60), // info check
            ("UpThere(Adapting)",  DuelBots.UpThere(DuelBots.Adapting), 0, 60), // info check
        };

        var failures = new List<string>();
        foreach (var (name, bot, minW, maxW) in bots)
        {
            var results = Enumerable.Range(1, n).AsParallel()
                .Select(i => DuelBots.Play(bot, (uint)i, limit: 120, fight: Fight))
                .ToList();
            int won = results.Count(r => r.Won);
            int lost = results.Count(r => r.Lost);
            int timedOut = n - won - lost;
            double avgTime = results.Average(r => r.Time);
            double avgHp = results.Where(r => r.Won).Select(r => r.Hp).DefaultIfEmpty(0).Average();
            output.WriteLine($"{name,-20} won={won,2}/{n} ({100.0 * won / n,5:0.0}%)  lost={lost,2}  timeout={timedOut,2}  avgTime={avgTime,5:0.0}s  avgWinHp={avgHp,4:0.0}");
            if (won < minW || won > maxW)
                failures.Add($"{name}: won {won}/{n} ({100.0 * won / n:0.0}%), expected [{minW}..{maxW}]");
        }
        // stepping always to the same side, and always in time, is enough in this early room, but it costs more
        double Left(DuelBots.Bot bot) => Enumerable.Range(1, 24).AsParallel().Average(i => DuelBots.Play(bot, (uint)i, limit: 120, fight: Fight).Hp);
        double varied = Left(DuelBots.Adapting), same = Left(DuelBots.Always(Habit.DodgeLeft));
        if (varied < same + 5) failures.Add($"varied play keeps {varied:0} health, one repeated dodge {same:0}");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>They come one after the other: the second sits in the shadow until the first is gone.</summary>
    [Fact]
    public void TheMothsWaitUntilTheLurkerIsGone()
    {
        var s = Conservatory.WalkIn(4, beaten: false);
        Assert.Equal(new[] { GhostKind.Lurker, GhostKind.Moth, GhostKind.Moth }, s.Ghosts.Select(g => g.Kind));
        for (int i = 0; i < 900 && !Conservatory.Wake(s); i++) s.Step(new DuelInput(new Vector2d(0, -1), s.Hunter + new Vector2d(0, -1)));
        Assert.False(s.Ghosts[0].Asleep);
        Assert.All(s.Ghosts.Skip(1), g => Assert.True(g.Asleep));
        for (int i = 0; i < 120; i++) { Conservatory.Wake(s); s.Step(new DuelInput(Vector2d.Zero, s.Ghosts[0].Position)); }
        Assert.All(s.Ghosts.Skip(1), g => Assert.True(g.Asleep));
        s.ImpactGhost(s.Ghosts[0], 1000);
        for (int i = 0; i < 30; i++) s.Step(new DuelInput(Vector2d.Zero, s.Ghosts[1].Position));
        Assert.False(s.Ghosts[0].Alive);
        Assert.All(s.Ghosts.Skip(1), g => Assert.False(g.Asleep));
        Assert.False(s.Won);
    }
}
