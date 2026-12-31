using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;
using Yard = LanternLane.Vigil.Core.Villa.Forecourt;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The first fight of the game: the ghost from the well, and the locked door behind it.</summary>
public class ForecourtYardTests
{
    private const int Fights = 24;

    /// <summary>The hunter walks to the well and stands while the ghost climbs; then the player takes over.</summary>
    private static (ForecourtYard, DuelSimulation) Meet(uint seed, bool teach)
    {
        var yard = new ForecourtYard();
        var s = yard.Enter("arch", seed, beaten: false, teach);
        for (int i = 0; i < 1200 && s.Ghosts[0].Asleep; i++)
        {
            var go = yard.Climbing(s) == null ? (Yard.Well - s.Hunter).Normalized : Vector2d.Zero;
            s.Step(new DuelInput(go, Yard.Well));
            yard.Wake(s);
        }
        Assert.False(s.Ghosts[0].Asleep);
        return (yard, s);
    }

    private static DuelBots.Result[] Play(DuelBots.Bot bot, bool teach = false) =>
        Enumerable.Range(1, Fights).AsParallel().Select(i => DuelBots.Play(bot, (uint)i, 90, null, s => Meet(s, teach).Item2)).ToArray();

    /// <summary>Plays <paramref name="other"/>, and does what the card asks while the fight stands still for it.</summary>
    private static DuelBots.Bot Reading(DuelBots.Bot other) => (s, r, m) =>
    {
        if (s.Lessons is not { Waiting: true } t) return other(s, r, m);
        var at = s.Ghosts[0].Position;
        var side = (s.Hunter - at).Normalized.Perp;
        return new(side, at, Dodge: true);
    };

    /// <summary>
    /// The first enemy has to be beaten at the first try by somebody slow and inexact who learns the game from the screen
    /// (Harmen 2026-12-24: the first enemy is too hard). It must not win by itself either.
    /// </summary>
    [Fact]
    public void ASlowBeginnerWinsTheFirstTry_WhoeverOnlyStandsDoesNot()
    {
        int won = Play(DuelBots.Slow(), teach: true).Count(r => r.Won);
        Assert.True(won >= Fights * 0.9, $"the slow beginner wins {won} of {Fights}");
        Assert.True(Play(DuelBots.Slow(Lesson.Dodge, Lesson.Strike)).Count(r => r.Won) >= Fights * 0.9);
        Assert.DoesNotContain(Play(DuelBots.Idle), r => r.Won);
        // stepping aside is worth it
        Assert.True(Play(DuelBots.Adapting).Average(r => r.Hp) > Play(DuelBots.Mash).Average(r => r.Hp) + 5);
    }

    [Fact]
    public void TheGhostFromTheWellHasNoPlateAndNoPole_AndItsTwoBlowsAreSlow()
    {
        var (_, s) = Meet(5, teach: false);
        var g = s.Ghosts[0];
        Assert.Equal(GhostKind.Drowned, g.Kind);
        Assert.Null(g.Armour);
        var seen = new HashSet<AttackShape>();
        for (uint seed = 1; seed <= 8; seed++)
            DuelBots.Play(DuelBots.Adapting, seed, 60, (f, _) =>
            {
                if (f.Ghosts[0].Attack is { } a) { seen.Add(a.Shape); Assert.True(a.Windup >= 1 && a.Recovery >= 1.3 && a.Damage <= 18); }
                if (f.Ghosts[0].Attack?.Shape == AttackShape.BucketDrop) Assert.True(f.Ghosts[0].Hp < f.Ghosts[0].MaxHp / 2);
            }, x => Meet(x, false).Item2);
        Assert.Equal(new HashSet<AttackShape> { AttackShape.BucketSwing, AttackShape.BucketDrop }, seen);
    }

    /// <summary>A light that is closed or a place in the dark changes nothing: the blade always finds it.</summary>
    [Fact]
    public void TheBladeFindsItWithTheLanternShut()
    {
        var (_, s) = Meet(5, teach: false);
        var g = s.Ghosts[0];
        double before = g.Hp;
        for (int i = 0; i < 400 && g.Hp == before; i++)
        {
            var d = g.Position - s.Hunter;
            s.Step(new DuelInput(d.Length > 1.35 ? d.Normalized : Vector2d.Zero, g.Position, Strike: d.Length < 1.6 && i % 20 == 0, ShutterHeld: true));
        }
        Assert.True(g.Hp < before);
    }

    [Fact]
    public void TheYardTeachesOnlyWalkingDodgingAndStriking_OneShortLineAtATime()
    {
        var lines = new List<string>();
        var yard = new ForecourtYard();
        var r = DuelBots.Play((s, dice, m) =>
        {
            if (s.Lessons!.Shown(s) is { } shown && !lines.Contains(shown.Key)) { lines.Add(shown.Key); Assert.True(shown.Text.Length <= 32, shown.Text); }
            Assert.NotEqual(Lesson.Glare, s.Lessons.Current);
            yard.Wake(s);
            if (s.Ghosts[0].Asleep) return new DuelInput(yard.Climbing(s) == null ? (Yard.Well - s.Hunter).Normalized : Vector2d.Zero, Yard.Well);
            return DuelBots.Slow()(s, dice, m);
        }, 3, 120, null, seed => yard.Enter("arch", seed, beaten: false));
        Assert.True(r.Won);
        Assert.Equal(new[] { "{move}", "{dodge} + Richtung", "{blade}" }, lines);
    }

    [Fact]
    public void TheSameFightTwice_IsTheSame()
    {
        var a = DuelBots.Play(DuelBots.Slow(), 7, 90, null, s => Meet(s, true).Item2);
        var b = DuelBots.Play(DuelBots.Slow(), 7, 90, null, s => Meet(s, true).Item2);
        Assert.Equal((a.Time, a.Hp, a.Hits, a.Sim.Hunter), (b.Time, b.Hp, b.Hits, b.Sim.Hunter));
    }

    [Fact]
    public void WhileLearning_NobodyDies_AndTheLessonsEnd()
    {
        var idle = Play(DuelBots.Idle, teach: true);
        Assert.DoesNotContain(idle, r => r.Lost || r.Won);
        var varied = Play(Reading(DuelBots.Slow()), teach: true);
        Assert.All(varied, r => Assert.True(r.Won && r.Sim.Lessons!.Over));
    }

    [Theory]
    [InlineData(9, 5)]
    [InlineData(9, 11)]
    [InlineData(12.5, 2)]
    [InlineData(5, 14)]
    public void TheGhostClimbsOutBeforeAnybodyReachesTheDoor_AndCannotHurtMeanwhile(double x, double y)
    {
        var yard = new ForecourtYard();
        var s = yard.Enter("arch", 4, beaten: false);
        int woke = 0;
        for (int i = 0; i < 900; i++)
        {
            var to = new Vector2d(x, y) - s.Hunter;
            s.Step(new DuelInput(to.Length > 0.1 ? to.Normalized : Vector2d.Zero, new Vector2d(x, y)));
            if (yard.Wake(s)) woke++;
            if (yard.Climbing(s) != null) Assert.Equal(DuelSimulation.FullHp, s.Hp);
        }
        Assert.Equal(1, woke);
        var g = s.Ghosts[0];
        Assert.False(g.Asleep);
    }

    private static (ForecourtYard, DuelSimulation) AtTheDoor(bool quiet)
    {
        var yard = new ForecourtYard();
        var s = yard.Enter("arch", 2, beaten: false, teach: false);
        if (quiet) s.ImpactGhost(s.Ghosts[0], 1000);
        s.Hunter = new Vector2d(Yard.Width - 1.2, Yard.FrontY - 0.2);
        return (yard, s);
    }

    private static void Draw(ForecourtYard yard, DuelSimulation s, Vector2d from, Vector2d to)
    {
        for (int i = 0; i < 90; i++)
        {
            var aim = i < 6 ? from : i < 14 ? from + (to - from) * ((i - 5) / 8.0) : to;
            s.Step(new DuelInput(Vector2d.Zero, aim, CutHeld: i < 16));
            yard.Wake(s);
        }
    }

    [Fact]
    public void ADrawnCutAcrossTheDoorOpensIt_ATapOnlyNotches()
    {
        var (yard, s) = AtTheDoor(quiet: true);
        for (int i = 0; i < 40; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, new Vector2d(Yard.Width, Yard.FrontY), Strike: i == 1));
            yard.Wake(s);
        }
        Assert.False(yard.DoorBroken);
        Assert.True(yard.Notches > 0);
        Draw(yard, s, new Vector2d(Yard.Width - 0.3, Yard.FrontY - 1.1), new Vector2d(Yard.Width - 0.3, Yard.FrontY + 0.9));
        Assert.True(yard.DoorBroken);
        Assert.NotNull(yard.Stroke);
        Assert.Null(yard.Through(s));
        for (int i = 0; i < 90; i++) s.Step(new DuelInput(Vector2d.AxisX, s.Hunter + Vector2d.AxisX));
        Assert.Equal("front", yard.Through(s));
    }

    [Fact]
    public void AStrokeElsewhereOrWithTheGhostStillThereLeavesTheDoorShut()
    {
        var (yard, s) = AtTheDoor(quiet: true);
        Draw(yard, s, new Vector2d(Yard.Width - 2.4, Yard.FrontY - 1.1), new Vector2d(Yard.Width - 2.4, Yard.FrontY + 0.9));
        Assert.False(yard.DoorBroken);
        (yard, s) = AtTheDoor(quiet: false);
        Draw(yard, s, new Vector2d(Yard.Width - 0.3, Yard.FrontY - 1.1), new Vector2d(Yard.Width - 0.3, Yard.FrontY + 0.9));
        Assert.False(yard.DoorBroken);
    }

    /// <summary>
    /// Where the game aims when the mouse rests on a point of the upright door: the ray of the quiet camera, held a little below the
    /// horizon, cut with the level plane at chest height (DuelRoom3D.Level and Stage.MouseAt).
    /// </summary>
    private static Vector2d Mouse(Vector2d hunter, Vector3d on)
    {
        var (eye, _) = ForecourtYard.Quiet("arch").Follow(hunter, 0);
        var way = (on - eye).Normalized;
        if (way.z > -0.12) way = new Vector3d(way.x, way.y, -0.12).Normalized;
        double along = way.z < -0.02 ? (eye.z - 0.9) / -way.z : 100;
        return new Vector2d(eye.x + way.x * along, eye.y + way.y * along);
    }

    private static bool Opens(Vector2d hunter, Vector3d from, Vector3d to)
    {
        var yard = new ForecourtYard();
        var s = yard.Enter("arch", 2, beaten: false, teach: false);
        yard.Rest(s);
        s.Hunter = hunter;
        // the short stop after the last blow at the ghost is over
        for (int i = 0; i < 30; i++) s.Step(new DuelInput(Vector2d.Zero, Mouse(hunter, from)));
        for (int i = 0; i < 90; i++)
        {
            var on = i < 6 ? from : i < 14 ? from + (to - from) * ((i - 5) / 8.0) : to;
            s.Step(new DuelInput(Vector2d.Zero, Mouse(s.Hunter, on), CutHeld: i < 16));
            yard.Wake(s);
        }
        return yard.DoorBroken;
    }

    [Theory]
    [InlineData(13.2, 15.0)]
    [InlineData(13.9, 14.8)]
    [InlineData(14.3, 15.0)]
    [InlineData(14.8, 15.0)]
    [InlineData(15.1, 14.8)]
    [InlineData(14.3, 14.2)]
    public void AStrokeDrawnWithTheMouseAcrossTheUprightDoorOpensIt(double x, double y)
    {
        var h = new Vector2d(x, y);
        Vector3d Door(double side, double up) => new(Yard.Width, Yard.FrontY + side, up);
        foreach (var (from, to) in new[] { (Door(-0.95, 1.1), Door(0.95, 1.1)), (Door(-0.95, 0.15), Door(0.95, 2.1)), (Door(-0.95, 2.1), Door(0.95, 0.15)), (Door(0.95, 1.6), Door(-0.95, 0.6)) })
            Assert.True(Opens(h, from, to), $"from {h}: {from} to {to}");
    }

    [Fact]
    public void AShortStrokeOrOneBesideTheDoorDoesNotOpenIt()
    {
        var h = new Vector2d(14.0, 15.0);
        Vector3d Door(double side, double up) => new(Yard.Width, Yard.FrontY + side, up);
        Assert.False(Opens(h, Door(-0.15, 1.1), Door(0.15, 1.1)));
        Assert.False(Opens(h, Door(-3.0, 1.1), Door(-1.5, 1.1)));
    }

    [Fact]
    public void ABeatenYardStaysQuietAndOpen()
    {
        var yard = new ForecourtYard();
        var s = yard.Enter("front", 1, beaten: true);
        Assert.Empty(s.Ghosts);
        Assert.True(yard.DoorBroken);
        for (int i = 0; i < 120; i++) { s.Step(new DuelInput(Vector2d.AxisX, s.Hunter + Vector2d.AxisX)); Assert.False(yard.Wake(s)); }
        Assert.Equal("front", yard.Through(s));
    }
}
