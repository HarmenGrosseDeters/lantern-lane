using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>One button for strike and cut, the glare that opens the verger, and the lessons of the first fight.</summary>
public class DuelLessonTests
{
    private static (DuelSimulation, DuelGhost) Fight(Vector2d hunter, Vector2d warden, DuelLessons? lessons = null)
    {
        var s = new DuelSimulation(null, 1, lessons: lessons) { Hunter = hunter };
        var g = s.Ghosts[0];
        g.Position = warden;
        g.Heading = Math.Atan2(hunter.y - warden.y, hunter.x - warden.x);
        g.Cooldown = 99;
        return (s, g);
    }

    /// <summary>Holds the button for so many steps and moves the mouse by the way given, and says what came of it.</summary>
    private static (DuelEventKind? Kind, double Time, DuelSimulation S) Press(int held, Vector2d way)
    {
        var (s, _) = Fight(new(9, 2), new(9, 11));
        var at = new Vector2d(8.5, 3.5);
        for (int i = 0; i < 200; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, at + way * Math.Clamp(i / Math.Max(1.0, held - 1), 0, 1), BladeHeld: i < held));
            var e = s.Events.FirstOrDefault(e => e.Kind is DuelEventKind.Swing or DuelEventKind.CutSwing);
            if (e != null) return (e.Kind, s.Time, s);
        }
        return (null, 0, s);
    }

    [Fact]
    public void OneButton_StrikesWhenTapped_AndCutsWhenDragged()
    {
        for (int held = 1; held <= 14; held++)
        {
            var tap = Press(held, Vector2d.Zero);
            Assert.Equal(DuelEventKind.Swing, tap.Kind);
            // the blade falls as soon as the button is up, and never before the wind-up is over
            Assert.InRange(tap.Time, 0.08, Math.Max(DuelSimulation.StrikeWindup, held * DuelSimulation.Dt) + 0.05);
        }
        // also when it is so fast that the blade was not raised yet
        foreach (int held in new[] { 3, 5, 9, 15, 25, 45 })
        {
            var drag = Press(held, new(1.2, 0));
            Assert.Equal(DuelEventKind.CutSwing, drag.Kind);
            // the stroke begins where the button went down, not where the mouse was when it turned into a cut
            Assert.Equal(-0.5, drag.S.CutFrom.x, 2);
            Assert.Equal(0.7, drag.S.CutTo.x, 1);
        }
        Assert.Equal(DuelEventKind.CutSwing, Press(200, Vector2d.Zero).Kind);
    }

    [Fact]
    public void AButtonHeldWhileBusy_BecomesTheCutWhenTheHunterIsFree()
    {
        var (s, _) = Fight(new(9, 2), new(9, 11));
        var kinds = new List<DuelEventKind>();
        for (int i = 0; i < 90; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, new Vector2d(8.5 + Math.Clamp((i - 30) * 0.06, 0, 1.2), 3.5), Dodge: i == 0, BladeHeld: i is > 3 and < 60));
            kinds.AddRange(s.Events.Select(e => e.Kind));
        }
        Assert.Contains(DuelEventKind.CutSwing, kinds);
        Assert.DoesNotContain(DuelEventKind.Swing, kinds);
    }

    private static DuelSimulation Lift(Habit expects, int press)
    {
        var (s, g) = Fight(new(9, 6), new(9, 7.7));
        s.StartAttack(g, GhostAttack.Sweep);
        g.Expects = expects;
        for (int i = 0; i < 70 && g.Mood is GhostMood.Windup or GhostMood.Attack; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, g.Position, Glare: i == press));
            if (s.Events.Any(e => e.Kind is DuelEventKind.Opened or DuelEventKind.Braced or DuelEventKind.GlaredTooEarly)) break;
        }
        return s;
    }

    [Fact]
    public void AGlare_TurnsTheOpenSideToTheHunter_AndAStrikeWounds()
    {
        var s = Lift(Habit.None, 33);
        var g = s.Ghosts[0];
        Assert.Contains(s.Events, e => e.Kind == DuelEventKind.Opened);
        Assert.True(g.Bare(s.Hunter) < 0.5);
        double before = g.Hp;
        for (int i = 0; i < 60; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position, BladeHeld: i % 16 < 4));
        Assert.InRange(before - g.Hp, 7, 21); // blows count once, not double
        for (int i = 0; i < 40; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position));
        Assert.NotEqual(GhostMood.Stunned, g.Mood);
    }

    [Fact]
    public void AnExpectedGlare_AndAnEarlyOne_OpenNothing()
    {
        var braced = Lift(Habit.Glare, 33);
        Assert.Contains(braced.Events, e => e.Kind == DuelEventKind.Braced);
        Assert.NotEqual(GhostMood.Stunned, braced.Ghosts[0].Mood);
        Assert.Equal(0, braced.HitsTaken);
        var early = Lift(Habit.None, 15);
        Assert.Contains(early.Events, e => e.Kind == DuelEventKind.GlaredTooEarly);
        Assert.Equal(1, early.HitsTaken);
    }

    /// <summary>What the golden arc shows is what a strike does.</summary>
    [Fact]
    public void WhereTheFloorShowsAnOpenSide_AStrikeGoesThrough()
    {
        for (int k = 0; k < 24; k++)
        {
            double a = Math.PI * 2 * k / 24;
            var (s, g) = Fight(new(9, 6), new(9, 6));
            g.Heading = 0.3;
            g.Mood = GhostMood.Stunned;
            g.Timer = -9;
            s.Hunter = g.Position + new Vector2d(Math.Cos(a), Math.Sin(a)) * 1.3;
            bool shown = g.OpenDirections().Any(d => Math.Abs(Math.IEEERemainder(d - a, Math.PI * 2)) < 1e-9);
            double before = g.Hp;
            bool clang = false;
            for (int i = 0; i < 20; i++)
            {
                s.Step(new DuelInput(Vector2d.Zero, g.Position, Strike: i == 0));
                clang |= s.Events.Any(e => e.Kind == DuelEventKind.Clang);
            }
            Assert.Equal(shown, g.Hp < before);
            Assert.Equal(!shown, clang);
        }
    }

    /// <summary>Letting go, a strike or a blow in the middle of the ring does not wipe the line; a line begun elsewhere is a new one.</summary>
    [Theory]
    [InlineData(20, 0, true)]
    [InlineData(60 * 7, 0, true)]
    [InlineData(60 * 13, 0, false)]
    [InlineData(20, 1.2, true)]
    [InlineData(20, 2.5, false)]
    public void ASaltLine_CanBeContinued(int pause, double aside, bool closes)
    {
        var center = new Vector2d(9, 6);
        var (s, g) = Fight(center + new Vector2d(1.5, 0), center);
        bool closed = false;
        void Walk(double from, double to)
        {
            for (double a = from; a <= to && !closed; a += 0.03)
            {
                s.Hunter = center + new Vector2d(Math.Cos(a), Math.Sin(a)) * 1.5;
                g.Position = center;
                g.Cooldown = 99;
                s.Step(new DuelInput(Vector2d.Zero, center, SaltHeld: true));
                closed |= s.Events.Any(e => e.Kind == DuelEventKind.SealClosed);
            }
        }
        Walk(0, Math.PI);
        for (int i = 0; i < pause; i++) { g.Position = center; g.Cooldown = 99; s.Step(new DuelInput(Vector2d.Zero, center)); }
        Walk(Math.PI + aside / 1.5, Math.PI * 2 - 0.1);
        Assert.Equal(closes, closed);
        Assert.Equal(closes, g.Seal != null);
    }

    [Fact]
    public void ACutThroughTheDark_SaysSo()
    {
        var (s, g) = Fight(new(9, 6), new(9, 7.4));
        var said = new List<string?>();
        for (int i = 0; i < 60; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, g.Position + new Vector2d(-0.8 + Math.Min(1.6, i * 0.1), 0), BladeHeld: i < 20, ShutterHeld: true));
            said.AddRange(s.Events.Select(e => DuelReasons.For(e, s)));
        }
        Assert.Contains("Ohne Licht triffst du nichts", said);
        Assert.Equal(g.MaxHp, g.Hp);
    }

    [Fact]
    public void AfterTheVictory_NoTipIsLeftOnTheScreen()
    {
        int told = 0;
        for (uint seed = 1; seed <= 30; seed++) // about one fight in five ends with one
        {
            bool before = false;
            var s = EntranceHall.Fight(seed, new DuelLessons(onlyTips: true));
            var (dice, notes) = (new Random((int)seed), new Dictionary<string, double>());
            for (int i = 0; i < 5400 && !s.Won && !s.Lost; i++)
            {
                before = s.Lessons!.Shown(s) != null;
                s.Step(DuelBots.Adapting(s, dice, notes));
            }
            if (!s.Won) continue;
            if (before) told++;
            Assert.Null(s.Lessons!.Shown(s));
        }
        Assert.True(told > 0, "no fight ended with a tip on the screen");
    }

    [Fact]
    public void TheFirstBlow_WaitsForTheGlare_HoweverLong()
    {
        var s = DuelBots.FirstFight(3);
        DuelInput Walk(bool glare = false) => new(new(0, 1), s.Ghosts[0].Position, Glare: glare);
        for (int i = 0; i < 600 && !s.Lessons!.Waiting; i++) s.Step(Walk());
        Assert.True(s.Lessons!.Waiting);
        Assert.Equal("Jetzt! Maus auf ihn", s.Lessons.Shown(s)!.Value.Text);
        double time = s.Time;
        for (int i = 0; i < 3000; i++) s.Step(new DuelInput(new(0, 1), s.Ghosts[0].Position, Dodge: i % 7 == 0, BladeHeld: i % 9 < 4));
        Assert.True(s.Lessons.Waiting);
        Assert.Equal(time, s.Time);
        s.Step(Walk(true));
        for (int i = 0; i < 20 && s.Lessons.Current == Lesson.Glare; i++) s.Step(Walk());
        Assert.Equal(Lesson.Strike, s.Lessons.Current);
        Assert.Equal(0, s.HitsTaken);
    }

    [Fact]
    public void Nobody_DiesDuringTheLessons_AndTheRealFightStartsUnhurt()
    {
        var s = DuelBots.FirstFight(2);
        // does nothing right but the first glare: hit again and again, still there
        for (int i = 0; i < 60 * 90; i++) s.Step(new DuelInput(new(0, 1), s.Ghosts[0].Position, Glare: s.Lessons!.Waiting));
        Assert.False(s.Lost);
        Assert.False(s.Lessons!.Over);
        Assert.True(s.HitsTaken > 5);
        Assert.Single(s.Ghosts);

        double hp = 0;
        DuelBots.Play(DuelBots.Newcomer, 4, 300, (f, _) => { if (f.Lessons!.Over && f.Events.Any(e => e.Kind == DuelEventKind.Learned)) hp = f.Hp; }, DuelBots.FirstFight);
        Assert.Equal(DuelSimulation.FullHp, hp);
    }

    [Fact]
    public void Lessons_CannotBeWonThrough_AndOnlyABlowIntoTheOpenSideCounts()
    {
        var lessons = new DuelLessons();
        var (s, g) = Fight(new(9, 6), new(9, 7.7), lessons);
        while (lessons.Current != Lesson.Strike)
        {
            if (lessons.Current == Lesson.Glare && g.Mood == GhostMood.Hunt) s.StartAttack(g, GhostAttack.Sweep);
            s.Step(new DuelInput(Vector2d.Zero, g.Position, Glare: lessons.Waiting));
            Assert.True(s.Time < 60);
        }
        // the opening passes unused; afterwards the hunter strikes his bare back a hundred times
        for (int i = 0; i < 260; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position));
        Assert.Null(g.ThrownTo);
        double before = g.Hp;
        for (int i = 0; i < 1500; i++)
        {
            g.Mood = GhostMood.Hunt;
            g.Cooldown = 99;
            g.Heading = Math.Atan2(g.Position.y - s.Hunter.y, g.Position.x - s.Hunter.x);
            s.Hunter = g.Position - new Vector2d(Math.Cos(g.Heading), Math.Sin(g.Heading)) * 1.3;
            s.Step(new DuelInput(Vector2d.Zero, g.Position, Strike: i % 15 == 0));
        }
        Assert.True(g.Hp < before);
        Assert.Equal(Lesson.Strike, lessons.Current);
        Assert.True(g.Hp >= g.MaxHp * 0.82 - 1e-9);
    }

    /// <summary>
    /// The player who knows only what the screen shows gets through all lessons and then often wins; without the lessons never.
    /// </summary>
    [Fact]
    public void WhoeverHasNeverPlayed_LearnsTheFightFromTheScreen()
    {
        const int n = 60;
        var with = Enumerable.Range(1, n).AsParallel().Select(i => DuelBots.Play(DuelBots.Newcomer, (uint)i, 240, null, DuelBots.FirstFight)).ToList();
        Assert.All(with, r => Assert.True(r.Sim.Lessons!.Over));
        int wins = with.Count(r => r.Won);
        Assert.InRange(wins, n / 3, n * 9 / 10); // about 7 of 10
        Assert.Equal(0, Enumerable.Range(1, n).AsParallel().Count(i => DuelBots.Play(DuelBots.Newcomer, (uint)i, 240).Won));
    }

    /// <summary>What was cut and struck while learning does not count: the real fight begins with whole iron.</summary>
    [Fact]
    public void AfterTheLessons_TheRealFightStartsWithBothUnhurt()
    {
        var s = DuelBots.FirstFight(3);
        var r = new Random(3);
        var memory = new Dictionary<string, double>();
        double before = 0;
        for (int i = 0; i < 60 * 240 && !s.Lessons!.Over; i++)
        {
            before = s.Ghosts[0].Hp;
            s.Step(DuelBots.Newcomer(s, r, memory));
        }
        Assert.True(s.Lessons!.Over);
        Assert.True(before < s.Ghosts[0].MaxHp);
        Assert.Equal(s.Ghosts[0].MaxHp, s.Ghosts[0].Hp);
        Assert.Equal(DuelGhost.WardenPlate().Area, s.Ghosts[0].Armour!.Area, 9);
        Assert.Equal(DuelSimulation.FullHp, s.Hp);
    }
}
