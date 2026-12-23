using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>What the hand does: keys that need no holding, strokes that find the ghost, and time for quick blows after a cut.</summary>
public class DuelHandTests
{
    private static (DuelSimulation S, DuelGhost G) Fight(double distance = 1.5, Func<uint, DuelSimulation>? enter = null)
    {
        var s = enter?.Invoke(1) ?? new DuelSimulation(null, 1, new[] { DuelGhost.Warden(new(9, 7), new(9, 5)) });
        var g = s.Ghosts[0];
        s.Hunter = g.Position - new Vector2d(0, distance);
        g.Cooldown = 99;
        return (s, g);
    }

    private static List<DuelEvent> Drag(DuelSimulation s, Vector2d from, Vector2d to, int steps, int after = 12)
    {
        var all = new List<DuelEvent>();
        for (int i = 0; i < steps + after; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, from + (to - from) * Math.Clamp(i / (steps - 1.0), 0, 1), BladeHeld: i < steps));
            all.AddRange(s.Events);
        }
        return all;
    }

    // ---------------------------------------------------------------- keys

    [Fact]
    public void OnePressStartsTheSalt_TheNextEndsIt_AndSoDoesAnEmptyPouch()
    {
        var (s, _) = Fight(6);
        var grip = new DuelGrip();
        void Go(int steps, bool key) { for (int i = 0; i < steps; i++) { grip.Step(key, false, false, s); s.Step(new DuelInput(new Vector2d(1, 0), new Vector2d(9, 9), SaltHeld: grip.Salt)); } }
        Go(3, true);
        Go(30, false);
        Assert.True(s.Strewing);
        Assert.True(s.SaltLine.Count > 3);
        Go(3, true);
        Go(3, false);
        Assert.False(s.Strewing);
        Go(3, true);
        for (int i = 0; i < 600 && grip.Salt; i++) { grip.Step(false, false, false, s); double a = i * 0.03; s.Step(new DuelInput(new Vector2d(Math.Cos(a), Math.Sin(a)), new Vector2d(9, 9), SaltHeld: grip.Salt)); }
        Assert.False(grip.Salt);
    }

    [Fact]
    public void OnePressClosesTheLantern_TheNextOpensIt()
    {
        var (s, _) = Fight(6);
        var grip = new DuelGrip();
        var closed = new List<bool>();
        foreach (var (steps, key) in new[] { (4, true), (60, false), (4, true), (30, false), (40, true), (10, false) })
        {
            for (int i = 0; i < steps; i++) { grip.Step(false, key, false, s); s.Step(new DuelInput(Vector2d.Zero, new Vector2d(9, 9), ShutterHeld: grip.Shut)); }
            closed.Add(s.ShutterClosed);
        }
        Assert.Equal(new[] { true, true, false, false, true, true }, closed);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(40, false)] // kept down it closes, so that a charged lantern can be used for sneaking as well
    public void AChargedLantern_FlashesAtOneTap(int held, bool flash)
    {
        var (s, g) = Fight(1.7);
        var grip = new DuelGrip();
        while (s.Charge < DuelSimulation.FullCharge)
        {
            g.Position = s.Hunter + new Vector2d(0, 1.7);
            g.SteadyUntil = 99;
            s.StartAttack(g, GhostAttack.Sweep);
            for (int i = 0; i < 160; i++) { g.Cooldown = 99; s.Step(new DuelInput(Vector2d.Zero, g.Position, Parry: i == 33)); }
        }
        var seen = new List<DuelEventKind>();
        for (int i = 0; i < 60; i++) { grip.Step(false, i < held, false, s); s.Step(new DuelInput(Vector2d.Zero, g.Position, ShutterHeld: grip.Shut)); seen.AddRange(s.Events.Select(e => e.Kind)); }
        Assert.Equal(flash, seen.Contains(DuelEventKind.LanternFlash));
        Assert.Equal(!flash, s.ShutterClosed);
        if (flash) return;
        // and opening it then lets the flash out as well
        for (int i = 0; i < 3; i++) { grip.Step(false, true, false, s); s.Step(new DuelInput(Vector2d.Zero, g.Position, ShutterHeld: grip.Shut)); seen.AddRange(s.Events.Select(e => e.Kind)); }
        Assert.Contains(DuelEventKind.LanternFlash, seen);
    }

    [Fact]
    public void WhoeverPrefersIt_HoldsBothKeys()
    {
        var (s, _) = Fight(6);
        var grip = new DuelGrip();
        foreach (bool down in new[] { true, true, false, true, false })
        {
            grip.Step(down, down, true, s);
            Assert.Equal((down, down), (grip.Salt, grip.Shut));
        }
    }

    // ---------------------------------------------------------------- strokes

    /// <summary>Begun on the ghost, ended on it, too short, slanted, beside it, or very fast: all are meant for it and take plate off.</summary>
    [Theory]
    [InlineData(-1.2, 0, 1.2, 0, 14)]
    [InlineData(0, 0, 1.0, 0, 14)]
    [InlineData(-1.0, 0, 0.1, 0.1, 14)]
    [InlineData(-0.3, 0, 0.3, 0.1, 14)]
    [InlineData(-0.8, -0.9, 0.7, -0.6, 14)]
    [InlineData(-0.9, 0.9, 0.6, 0.6, 14)]
    [InlineData(-0.6, -0.5, 0.5, 0.6, 4)]
    [InlineData(0.1, -1.0, 0.0, 0.5, 14)]
    public void AStrokeNearTheGhost_IsDrawnAcrossIt(double ax, double ay, double bx, double by, int steps)
    {
        var (s, g) = Fight();
        var e = Drag(s, g.Position + new Vector2d(ax, ay), g.Position + new Vector2d(bx, by), steps, 30);
        Assert.Contains(e, x => x.Kind == DuelEventKind.ArmourFell);
        Assert.Contains(e, x => x.Kind == DuelEventKind.Staggered);
        Assert.True(g.Bare(s.Hunter) >= 0.5);
        // it keeps the direction in which it was drawn
        Assert.True((s.CutTo - s.CutFrom).Normalized.Dot((new Vector2d(bx, by) - new Vector2d(ax, ay)).Normalized) > 0.999);
    }

    [Fact]
    public void AStrokeForStoneOrFarFromEveryGhost_StaysAsItWasDrawn()
    {
        var (s, g) = Fight();
        Vector2d a = new(-2.2, -0.5), b = new(-1.6, -1.5);
        Assert.Equal((a, b), s.Pulled(a, b));
        // the ghost stands right beside the pillar, but the stroke goes through the stone
        s.Hunter = new(5.4, 2.6);
        g.Position = new(6.6, 4.1);
        (a, b) = (new Vector2d(0.3, 0.5), new Vector2d(0.3, 2.4));
        Assert.Equal((a, b), s.Pulled(a, b));
    }

    [Theory, InlineData(0), InlineData(1)]
    public void ATapWhileWalkingOrTurning_StaysATap(int way)
    {
        for (int held = 1; held < 10; held++)
        {
            var (s, g) = Fight(5);
            var seen = new List<DuelEventKind>();
            var from = s.Hunter;
            for (int i = 0; i < 30; i++)
            {
                // the mouse lies still: on the screen, which follows the hunter, or over the floor
                var aim = way == 0 ? g.Position : s.Hunter + new Vector2d(0, 2);
                s.Step(new DuelInput(new Vector2d(1, 0), aim, BladeHeld: i >= 10 && i < 10 + held));
                seen.AddRange(s.Events.Select(e => e.Kind));
            }
            Assert.Contains(DuelEventKind.Swing, seen);
            Assert.DoesNotContain(DuelEventKind.CutSwing, seen);
        }
    }

    [Fact]
    public void AfterTheCut_ThereIsTimeForTwoQuickBlows_ButHeDoesNotReelAgainAtOnce()
    {
        var (s, g) = Fight(1.4);
        g.SteadyUntil = 0;
        var e = Drag(s, g.Position + new Vector2d(-1, 0), g.Position + new Vector2d(1, 0), 12, 16);
        Assert.Contains(e, x => x.Kind == DuelEventKind.Staggered);
        int blows = 0;
        for (int i = 0; i < 100 && g.ThrownTo != null; i++)
        {
            // a player who sees it a quarter of a second later and taps three times a second
            s.Step(new DuelInput(Vector2d.Zero, g.Position, BladeHeld: i > 15 && i % 20 < 5));
            blows += s.Events.Count(x => x.Kind == DuelEventKind.Wound);
        }
        Assert.InRange(blows, 2, 4);
        List<DuelEvent> Again()
        {
            (g.Armour, g.Mood, g.Cooldown) = (DuelGhost.ClosedPlate(), GhostMood.Hunt, 99);
            s.Hunter = g.Position - new Vector2d(0, 1.4);
            var seen = Drag(s, g.Position + new Vector2d(-1, 0), g.Position + new Vector2d(1, 0), 12, 40);
            Assert.Contains(seen, x => x.Kind == DuelEventKind.ArmourFell);
            return seen;
        }
        Assert.DoesNotContain(Again(), x => x.Kind == DuelEventKind.Staggered);
        g.SteadyUntil = 0;
        Assert.Contains(Again(), x => x.Kind == DuelEventKind.Staggered);
    }

    [Fact]
    public void AStrokeThroughAGhostInTheDark_SaysWhy()
    {
        var (s, g) = Fight();
        var seen = new List<string?>();
        for (int i = 0; i < 40; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, g.Position + new Vector2d(-1 + Math.Min(2, i * 0.15), -0.7), BladeHeld: i < 20, ShutterHeld: true));
            seen.AddRange(s.Events.Select(e => DuelReasons.For(e, s)));
        }
        Assert.Contains("Ohne Licht triffst du nichts", seen);
        Assert.NotNull(g.Armour);
    }

    // ---------------------------------------------------------------- the armour room

    private static readonly int cutRoom = Enumerable.Range(0, DuelRooms.All.Count).Single(i => DuelRooms.All[i].Teaches == Lesson.Cut);

    private static (DuelSimulation S, DuelGhost G) ArmourRoom()
    {
        var s = DuelRooms.All[cutRoom].Enter(1);
        // through the first pillar beside the hunter
        var o = s.Level.Obstacles[2];
        s.Hunter = new Vector2d(o.Center.x, 3.4);
        Drag(s, new(o.Center.x - 0.2, 4.1), new(o.Center.x - 0.2, 6.2), 20, 30);
        var g = s.Ghosts[0];
        s.Hunter = new Vector2d(5.2, 7.5);
        g.Position = new Vector2d(5.2, 9);
        g.Cooldown = 99;
        s.Step(new DuelInput(Vector2d.Zero, g.Position));
        return (s, g);
    }

    [Fact]
    public void OnlyACutAndThenQuickBlows_OpenTheDoor()
    {
        var (s, g) = ArmourRoom();
        void Wait(int steps, Func<int, bool>? blade = null)
        {
            for (int i = 0; i < steps; i++) { g.Cooldown = 99; s.Step(new DuelInput(Vector2d.Zero, g.Position, BladeHeld: blade?.Invoke(i) ?? false)); }
        }
        // blows alone
        Wait(200, i => i % 20 < 5);
        Assert.False(s.DoorOpen);
        // cuts alone; each time the plate closes again
        for (int k = 0; k < 4; k++)
        {
            s.Hunter = g.Position - new Vector2d(0, 1.5);
            Assert.Contains(Drag(s, g.Position + new Vector2d(-1, 0), g.Position + new Vector2d(1, 0), 12), e => e.Kind == DuelEventKind.Staggered);
            Wait(240);
            Assert.Equal(DuelGhost.ClosedPlate().Area, g.Armour!.Area, 6);
        }
        Assert.False(s.DoorOpen);
        // both, in this order
        s.Hunter = g.Position - new Vector2d(0, 1.4);
        Drag(s, g.Position + new Vector2d(-1, 0), g.Position + new Vector2d(1, 0), 12);
        Wait(80, i => i % 20 < 5);
        Assert.True(s.DoorOpen);
    }

    [Fact]
    public void WhileTheCutIsLearnt_TheBladeWaits()
    {
        var s = DuelRooms.All[cutRoom].Enter(1);
        for (int i = 0; i < 600; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, s.Hunter + new Vector2d(0, 2), BladeHeld: true));
            Assert.DoesNotContain(s.Events, e => e.Kind == DuelEventKind.CutSwing);
        }
        Assert.Equal(HunterState.DrawCut, s.State);
    }

    [Theory]
    [InlineData(0.0, 1.4, 0.0, 2.5, 3.4, "Zu spät gedrückt")] // begins inside the pillar
    [InlineData(0.0, 0.3, 0.0, 1.6, 3.4, "Zu früh losgelassen")]
    [InlineData(-0.3, 0.3, 0.3, 0.6, 1.6, "Zu weit weg")]
    [InlineData(-0.6, 0.3, 0.6, 0.4, 3.4, "Daneben")]
    public void EachMistakeGetsItsOwnHint(double ax, double ay, double bx, double by, double from, string says)
    {
        var s = DuelRooms.All[cutRoom].Enter(1);
        s.Hunter = new Vector2d(s.Level.Obstacles[2].Center.x, from);
        Drag(s, s.Hunter + new Vector2d(ax, ay), s.Hunter + new Vector2d(bx, by), 20);
        Assert.StartsWith(says, s.Lessons!.Shown(s)!.Value.Text);
    }

    [Fact]
    public void WhoeverOnlyTaps_IsToldToHold()
    {
        var s = DuelRooms.All[cutRoom].Enter(1);
        for (int i = 0; i < 60; i++) s.Step(new DuelInput(Vector2d.Zero, s.Hunter + new Vector2d(0, 2), BladeHeld: i % 25 < 4));
        Assert.StartsWith("Nicht tippen", s.Lessons!.Shown(s)!.Value.Text);
    }

    [Fact]
    public void TheExampleIsShownUntilTheFirstRealCut()
    {
        var s = DuelRooms.All[cutRoom].Enter(1);
        var stone = s.Lessons!.Example(s)!.Value;
        var pillar = s.Level.Obstacles.MinBy(o => (o.Center - s.Hunter).Length)!;
        // drawn like the example it works
        s.Hunter = new Vector2d(stone.From.x, 3.3);
        stone = s.Lessons.Example(s)!.Value;
        Assert.Contains(Drag(s, stone.From, stone.To, 20, 30), e => e.Kind == DuelEventKind.StoneFell);
        var (t, g) = ArmourRoom();
        var iron = t.Lessons!.Example(t)!.Value;
        Assert.Contains(Drag(t, iron.From, iron.To, 20), e => e.Kind == DuelEventKind.ArmourFell);
        Assert.Null(t.Lessons.Example(t));
    }

    // ---------------------------------------------------------------- hands

    [Fact]
    public void ALateAndCrookedHand_GetsThroughEveryRoom()
    {
        for (int k = 0; k < DuelRooms.All.Count; k++)
        {
            int room = k, through = Enumerable.Range(1, 20).AsParallel().Count(i => DuelPupil.Play(room, (uint)i, clumsy: true).Won);
            Assert.True(through >= 18, $"{DuelRooms.All[k].Name}: {through} of 20");
        }
    }

    /// <summary>The first room only teaches walking into the light; nobody can miss that.</summary>
    [Fact]
    public void PressingEverythingByTurns_IsNotEnough()
    {
        for (int k = 1; k < DuelRooms.All.Count; k++)
        {
            int room = k, through = Enumerable.Range(1, 20).AsParallel().Count(i => DuelFumbler.Play(room, (uint)i).Won);
            Assert.True(through <= 7, $"{DuelRooms.All[k].Name}: {through} of 20");
        }
    }
}
