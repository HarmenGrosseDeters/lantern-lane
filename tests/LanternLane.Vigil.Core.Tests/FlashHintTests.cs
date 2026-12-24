using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>Letting out the full lantern: nobody has to find out by themselves, and a tap is a tap.</summary>
public class FlashHintTests
{
    private const string Tap = "{lantern} antippen";

    /// <summary>A hunter with a full lantern, a ghost in its light, that never strikes.</summary>
    private static (DuelSimulation S, DuelGhost G) Full(DuelTeacher? lessons = null, FlashHint? hint = null)
    {
        var s = new DuelSimulation(null, 1, new[] { DuelGhost.Warden(new(9, 7), new(9, 5)) }, lessons);
        if (hint != null) s.Lessons!.Flash = hint;
        var g = s.Ghosts[0];
        for (int n = 0; n < 9 && s.Charge < DuelSimulation.FullCharge; n++)
        {
            g.Position = s.Hunter + new Vector2d(0, 1.7);
            g.SteadyUntil = 99;
            s.StartAttack(g, GhostAttack.Sweep);
            for (int i = 0; i < 160 && s.Charge < DuelSimulation.FullCharge; i++) { g.Cooldown = 99; s.Step(new DuelInput(Vector2d.Zero, g.Position, Glare: i == 33)); }
        }
        Assert.Equal(DuelSimulation.FullCharge, s.Charge);
        return (s, g);
    }

    private static void Wait(DuelSimulation s, DuelGhost g, double seconds, Action? each = null)
    {
        for (double t = 0; t < seconds; t += DuelSimulation.Dt)
        {
            (g.Cooldown, g.Position) = (99, s.Hunter + new Vector2d(0, 3));
            s.Step(new DuelInput(Vector2d.Zero, g.Position));
            each?.Invoke();
        }
    }

    private static void Flash(DuelSimulation s, DuelGhost g)
    {
        Wait(s, g, 0.3); // the fight stands still right after a glare
        for (int i = 0; i < 12; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position, ShutterHeld: i < 6));
        Assert.Equal(0, s.Charge);
    }

    [Fact]
    public void TheFirstTimeItIsFull_TheKeyStandsThere_GoesAway_AndComesAgain()
    {
        var (s, g) = Full(new DuelLessons(onlyTips: true));
        Wait(s, g, 0.2);
        Assert.Equal(Tap, s.Lessons!.Says(s)?.Key);
        Wait(s, g, FlashHint.Stands + 0.5);
        Assert.NotEqual(Tap, s.Lessons.Says(s)?.Key);
        Wait(s, g, FlashHint.Rests + 0.2);
        Assert.Equal(Tap, s.Lessons.Says(s)?.Key);
        Flash(s, g);
        Assert.NotEqual(Tap, s.Lessons.Says(s)?.Key);
    }

    [Fact]
    public void WhoeverKnowsTheFlash_IsRemindedOnlyAfterAGoodWhile_AlsoInTheNextRoom()
    {
        var hint = new FlashHint();
        var (s, g) = Full(new DuelLessons(onlyTips: true), hint);
        Flash(s, g);
        Assert.True(hint.Known);
        (s, g) = Full(new DuelLessons(onlyTips: true), hint);
        double first = 0;
        Wait(s, g, FlashHint.Forgotten + 2, () => { if (first == 0 && s.Lessons!.Says(s)?.Key == Tap) first = s.Time; });
        Assert.InRange(first, FlashHint.Forgotten, FlashHint.Forgotten + 20);
        Wait(s, g, 0.1);
        Assert.Equal(Tap, s.Lessons!.Says(s)?.Key);
    }

    [Fact]
    public void WithNobodyToBlind_NothingIsSaid()
    {
        var (s, g) = Full(new DuelLessons(onlyTips: true));
        g.Asleep = true;
        var fresh = new FlashHint();
        s.Lessons!.Flash = fresh;
        for (int i = 0; i < 60; i++) s.Step(new DuelInput(Vector2d.Zero, g.Position));
        Assert.Null(fresh.Shown);
    }

    /// <summary>The teachers of the villa's rooms never spoke of the lantern: in the hall one stood with three flames and no idea.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheVillasOwnTeachers_SayItToo_OnceTheirLessonIsOver(int which)
    {
        VillaTeacher teacher = which == 0 ? new GuardTeacher() : new ShadeTeacher();
        teacher.Stop();
        var (s, g) = Full(teacher);
        Wait(s, g, 0.2);
        Assert.Equal(Tap, teacher.Says(s)?.Key);
    }

    [Fact]
    public void OneHintGoesThroughTheWholeVilla()
    {
        var memory = new VillaMemory();
        var first = memory.Dress(EntranceHall.Enter("front", 1, false, new GuardTeacher(), first: true));
        var second = memory.Dress(Library.Enter("terrace", 1, false, lessons: new DuelLessons(onlyTips: true)));
        Assert.Same(memory.Flash, first.Lessons!.Flash);
        Assert.Same(memory.Flash, second.Lessons!.Flash);
    }

    // ---------------------------------------------------------------- the key

    [Theory]
    [InlineData(1, false, true)]
    [InlineData(14, false, true)]
    [InlineData(20, false, true)] // a calm press of a third of a second used to close the lantern
    [InlineData(23, false, true)]
    [InlineData(30, false, false)]
    [InlineData(20, true, true)]
    [InlineData(30, true, false)]
    public void APressUpToFourTenths_IsATap_WithNobodyInTheLightToo(int held, bool hold, bool flash)
    {
        var (s, g) = Full();
        Wait(s, g, 0.3); // the fight stands still right after a glare
        (g.Position, g.Cooldown) = (new Vector2d(1.5, 12), 999);
        var grip = new DuelGrip();
        int flashes = 0;
        for (int i = 0; i < 90; i++)
        {
            g.Asleep = true;
            grip.Step(false, i < held, hold, s);
            s.Step(new DuelInput(Vector2d.Zero, new Vector2d(9, 1), ShutterHeld: grip.Shut, Flash: grip.Flash));
            flashes += s.Events.Count(e => e.Kind == DuelEventKind.LanternFlash);
        }
        Assert.Equal(flash ? 1 : 0, flashes);
        Assert.Equal(flash ? 0 : DuelSimulation.FullCharge, s.Charge);
        Assert.Equal(!flash && !hold, s.ShutterClosed);
    }

    /// <summary>The lantern becomes full in the glare, and right then the fight stands still for a moment: a quick tap in it was lost.</summary>
    [Fact]
    public void ATapWhileTheFightStandsStill_IsNotLost()
    {
        var (s, g) = Full();
        Assert.True(s.Pause > 0.05, "the glare has just landed");
        var grip = new DuelGrip();
        int flashes = 0;
        for (int i = 0; i < 40; i++)
        {
            grip.Step(false, i is 1 or 2, false, s);
            s.Step(new DuelInput(Vector2d.Zero, g.Position, ShutterHeld: grip.Shut, Flash: grip.Flash));
            flashes += s.Events.Count(e => e.Kind == DuelEventKind.LanternFlash);
        }
        Assert.Equal(1, flashes);
    }

    [Fact]
    public void WithoutAFullLantern_ATapOnlyClosesIt()
    {
        var s = new DuelSimulation(null, 1, new[] { DuelGhost.Warden(new(9, 7), new(9, 5)) });
        for (int i = 0; i < 5; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, new Vector2d(9, 1), Flash: true));
            Assert.DoesNotContain(s.Events, e => e.Kind is DuelEventKind.LanternFlash or DuelEventKind.LanternEmpty);
        }
        var grip = new DuelGrip();
        for (int i = 0; i < 30; i++)
        {
            grip.Step(false, i < 6, false, s);
            Assert.False(grip.Flash);
            s.Step(new DuelInput(Vector2d.Zero, new Vector2d(9, 1), ShutterHeld: grip.Shut, Flash: true));
            Assert.DoesNotContain(s.Events, e => e.Kind == DuelEventKind.LanternFlash);
        }
        Assert.True(s.ShutterClosed);
    }
}
