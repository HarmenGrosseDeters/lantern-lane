using g3;
using LanternLane.Vigil.Core.Boiler;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public class BoilerFightTests
{
    private readonly ITestOutputHelper output;

    public BoilerFightTests(ITestOutputHelper output) => this.output = output;

    private static readonly BoilerInput Idle = default;

    private static List<BoilerEvent> Run(BoilerFight f, Func<int, BoilerInput> input, double seconds)
    {
        var events = new List<BoilerEvent>();
        int steps = (int)Math.Round(seconds / BoilerFight.Dt);
        for (int i = 0; i < steps; i++)
        {
            f.Step(input(i));
            events.AddRange(f.Events);
        }
        return events;
    }

    private static List<BoilerEvent> Run(BoilerFight f, BoilerInput input, double seconds) => Run(f, _ => input, seconds);

    [Fact]
    public void CarriedLanternShinesOverLowCurbsWhileFloorLanternIsBlockedByThem()
    {
        var f = new BoilerFight(1, BoilerStage.Sandbox);
        var curb = f.LowObstacles[0];
        var mid = BoilerFight.Middle(curb.Polygon);
        var west = mid - new Vector2d(1.6, 0);
        var east = mid + new Vector2d(1.6, 0);
        f.Put(west);

        // Chest height: clear light right over the low curb
        Assert.False(f.LanternPlaced);
        Assert.True(f.ClearLight(f.LanternPos, east));

        // Tap Q to set the lantern on the floor (press 1 tick, then release)
        f.Step(new BoilerInput(Vector2d.Zero, east, false, false, false, false, true));
        f.Step(new BoilerInput(Vector2d.Zero, east, false, false, false, false, false));
        Assert.True(f.LanternPlaced);
        Assert.Equal(BoilerFight.LanternFloorHeight, f.LanternZ, 3);
        // Floor height: the low curb now casts a real shadow blocking east
        Assert.False(f.ClearLight(f.LanternPos, east));
    }

    [Fact]
    public void PlacedLanternMakesHunterCastAMovingBodyShadow()
    {
        var f = new BoilerFight(1, BoilerStage.Sandbox);
        f.Put(new Vector2d(2.0, 3.5));
        // Tap Q to drop lantern at ~(2.5, 3.5)
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(4, 3.5), false, false, false, false, true));
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(4, 3.5), false, false, false, false, false));
        Assert.True(f.LanternPlaced);

        // Walk east past the lantern in the open lane so the hunter stands between lantern and east
        Run(f, new BoilerInput(new Vector2d(1, 0), new Vector2d(10, 3.5), false, false, false), 0.45);
        Assert.NotNull(f.HunterBodyShadow);
        var behindHunter = f.Hunter + (f.Hunter - f.LanternPos).Normalized * 1.0;
        Assert.True(f.Shaded(behindHunter), "Point directly behind hunter from floor lantern must be shaded");
    }

    [Fact]
    public void MustWalkBackToPickUpPlacedLanternAndRelightTakesOneSecondOfSparks()
    {
        var f = new BoilerFight(1, BoilerStage.LightBilliard) { Stands = true, Lunges = false, Wails = false, Throws = false };
        f.Put(new Vector2d(2.0, 4.5), new Vector2d(10.5, 4.5));

        // Drop lantern with Q
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(4, 4.5), false, false, false, false, true));
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(4, 4.5), false, false, false, false, false));
        Assert.True(f.LanternPlaced);

        // Walk away (out of pickup range)
        Run(f, new BoilerInput(new Vector2d(0, -1), new Vector2d(4, 4.5), false, false, false), 0.8);
        Assert.True(f.Hunter.Distance(f.LanternPos) > BoilerFight.PickUpRange);

        // Pressing Q from afar does NOT summon the lantern back
        f.Step(new BoilerInput(Vector2d.Zero, f.LanternPos, false, false, false, false, true));
        f.Step(Idle);
        Assert.True(f.LanternPlaced);

        // Extinguish the placed lantern
        f.SnuffLantern(f.LanternPos);
        Assert.False(f.LanternLit);

        // Walk back to the lantern and pick it up with Q
        var picked = false;
        var sparkCount = 0;
        for (int i = 0; i < 120; i++)
        {
            var toL = f.LanternPos - f.Hunter;
            bool pressQ = toL.Length <= BoilerFight.PickUpRange && !picked;
            f.Step(new BoilerInput(toL.Length > 0.15 ? toL.Normalized : Vector2d.Zero, f.LanternPos, false, false, false, false, pressQ));
            if (f.Events.Any(e => e.Kind == BoilerEventKind.LanternPickedUp)) picked = true;
            sparkCount += f.Events.Count(e => e.Kind == BoilerEventKind.LanternSpark);
            if (picked) break;
        }
        Assert.True(picked);
        Assert.False(f.LanternPlaced);
        Assert.True(f.Relighting);
        Assert.False(f.LanternLit);
        Assert.InRange(f.RelightLeft, 0.95, 1.01);

        // Cannot fire slit during the 1.0 s sparking window
        var during = Run(f, new BoilerInput(Vector2d.Zero, f.Ghost, true, false, false), 0.6);
        sparkCount += during.Count(e => e.Kind == BoilerEventKind.LanternSpark);
        Assert.DoesNotContain(during, e => e.Kind == BoilerEventKind.SlitBurns);
        Assert.True(f.Relighting);

        // Finishes relighting at ~1.0 s total
        var rest = Run(f, Idle, 0.5);
        Assert.False(f.Relighting);
        Assert.True(f.LanternLit);
        Assert.Contains(rest, e => e.Kind == BoilerEventKind.LanternRelit);
        Assert.True(sparkCount >= 3, $"Expected multiple sparks during 1 s relight, got {sparkCount}");
    }

    [Fact]
    public void SeparateKeysControlBladeAndLanternIndependently()
    {
        var f = new BoilerFight(2, BoilerStage.Sandbox);
        f.Put(new Vector2d(3.0, 4.5));

        // E plants blade without dropping lantern
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(5.0, 4.5), false, false, false, Blade: true, Lantern: false));
        f.Step(Idle);
        Assert.NotNull(f.Blade);
        Assert.False(f.LanternPlaced);

        // Q drops lantern without pulling blade
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(3.0, 2.5), false, false, false, Blade: false, Lantern: true));
        f.Step(Idle);
        Assert.NotNull(f.Blade);
        Assert.True(f.LanternPlaced);

        // E pulls blade while lantern stays placed
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(5.0, 4.5), false, false, false, Blade: true, Lantern: false));
        f.Step(Idle);
        Assert.Null(f.Blade);
        Assert.True(f.LanternPlaced);
    }

    [Fact]
    public void ShutterWedgeFreezesProjectilesAndReleasesThemWhenOpened()
    {
        var f = new BoilerFight(1, BoilerStage.LightBilliard) { Stands = true, Lunges = false, Wails = false };
        f.Put(new Vector2d(2.5, 4.5), new Vector2d(7.5, 4.5), BoilerGhostState.Hurl);

        // Wait for ball to be hurled
        Run(f, Idle, 0.85);
        Assert.NotEmpty(f.Balls);
        var ball = f.Balls[0];

        // Hold Space shadow wedge toward the ball -> freezes it in place!
        var freezeEvents = Run(f, new BoilerInput(Vector2d.Zero, ball.At, false, false, true), 0.35);
        Assert.Contains(freezeEvents, e => e.Kind == BoilerEventKind.BallFrozen);
        Assert.True(ball.Frozen);
        var frozenAt = ball.At;

        Run(f, new BoilerInput(Vector2d.Zero, ball.At, false, false, true), 0.4);
        Assert.True(ball.At.Distance(frozenAt) < 1e-6, "Frozen ball must stay still while inside shadow wedge");

        // Release Space -> ball unfreezes and moves again
        var releaseEvents = Run(f, Idle, 0.25);
        Assert.Contains(releaseEvents, e => e.Kind == BoilerEventKind.BallReleased);
        Assert.True(ball.At.Distance(frozenAt) > 0.3);
    }

    [Fact]
    public void CleanCenterCutSplitsTheBoilerGhostIntoTwoMagneticHalves()
    {
        var f = new BoilerFight(1, BoilerStage.LightBilliard) { Stands = true, Slips = false, Lunges = false, Wails = false, Throws = false };
        f.Put(new Vector2d(2.0, 4.5), new Vector2d(6.8, 4.5));

        var events = Run(f, i => new BoilerInput(Vector2d.Zero, f.Ghost, i == 0, false, false), 0.45);
        Assert.Contains(events, e => e.Kind == BoilerEventKind.GhostSplit);
        Assert.NotNull(f.SplitHalf);
        Assert.True(f.SplitHalf!.Body.Area > 0.1);

        // After SplitDuration they pull back together and reunite
        var later = Run(f, Idle, BoilerFight.SplitDuration + 0.4);
        Assert.Contains(later, e => e.Kind == BoilerEventKind.GhostReunited);
        Assert.Null(f.SplitHalf);
    }

    [Fact]
    public void DoubleBounceSlitBecomesWhiteHot()
    {
        var f = new BoilerFight(1, BoilerStage.Sandbox);
        // NW brass plate is 45° diagonal (0.4, 6.9)-(2.1, 8.6): shooting straight north from (1.25, 4.8) reflects straight east along y=7.75!
        // Plant blade at (4.0, 7.75) angled 45° so the eastward beam bounces straight south as a 2-bounce white-hot leg.
        var aimDir = new Vector2d(1, -1).Normalized;
        f.Put(new Vector2d(4.0, 7.75) - aimDir * 0.60);
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(4.0, 7.75), false, false, false, Blade: true));
        f.Step(Idle);
        Assert.NotNull(f.Blade);

        f.Put(new Vector2d(1.25, 4.8));
        var legs = f.Trace(f.LanternPos, new Vector2d(0, 1));
        Assert.True(legs.Count >= 3, $"Expected 2 bounces (3 legs), got {legs.Count}");
        Assert.True(legs[2].Hot);
    }

    [Fact]
    public void GhostShadowReachesTheWallAndPinningSwingsGhostBetweenLanternAndBlade()
    {
        var f = new BoilerFight(3, BoilerStage.ShadowPin) { Stands = true, Slips = false, Lunges = false, Wails = false, Throws = false };
        // Place lantern at (3.0, 4.5), ghost at (6.5, 4.5) -> shadow must stretch east all the way to the wall (x = 14)
        f.Put(new Vector2d(3.0, 4.5), new Vector2d(6.5, 4.5));
        Assert.NotNull(f.GhostShadow);
        Assert.True(f.GhostShadow!.Bounds.Max.x > 13.5, $"Shadow should reach the east wall, max x = {f.GhostShadow.Bounds.Max.x:0.00}");

        // Drop lantern at (3.0, 4.5) so we can walk behind the ghost and plant blade in its shadow!
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(2.5, 4.5), false, false, false, false, true));
        f.Step(Idle);
        Assert.True(f.LanternPlaced);

        // Position hunter at (9.4, 4.5) inside the shadow and plant blade at (10.0, 4.5)
        f.Put(new Vector2d(9.4, 4.5));
        Assert.True(f.GhostShadow!.Contains(new Vector2d(10.0, 4.5)));
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(10.5, 4.5), false, false, false, Blade: true));
        Assert.NotNull(f.Pin);
        Assert.Equal(0, f.Pin!.Target);
        Assert.Contains(f.Events, e => e.Kind == BoilerEventKind.ShadowPinned);

        // Walk back to lantern and pick it up
        f.Put(f.LanternPos);
        f.Step(new BoilerInput(Vector2d.Zero, f.Ghost, false, false, false, false, true));
        f.Step(Idle);
        Assert.False(f.LanternPlaced);
        Assert.NotNull(f.Pin);

        // Now walk NORTH with the lantern (orbiting the blade at (10.0, 4.5))!
        // The ghost must swing NORTH around the blade, staying on the segment between lantern and blade!
        double yBefore = f.Ghost.y;
        var bladeCenter = f.Blade!.Value.Center;
        for (int i = 0; i < 45; i++)
        {
            f.Step(new BoilerInput(new Vector2d(0, 1), bladeCenter, false, false, false));
            if (f.Pin == null) break;
            // Geometric invariant: ghost stays between lantern and blade!
            var lb = bladeCenter - f.LanternPos;
            var lg = f.Ghost - f.LanternPos;
            double along = lg.Dot(lb.Normalized);
            double perp = Math.Abs(lg.DotPerp(lb.Normalized));
            Assert.True(along > 0 && along < lb.Length, $"Ghost must remain strictly between lantern and blade (along={along:0.00}, span={lb.Length:0.00})");
            Assert.True(perp < 0.45, $"Ghost deviated too far off lantern-blade segment (perp={perp:0.00})");
        }
        Assert.True(f.Ghost.y > yBefore + 0.55, $"Orbiting lantern north must swing ghost north around blade (y {yBefore:0.00} -> {f.Ghost.y:0.00})");

        // Keep waiting without cutting -> strain reaches PinMaxStrain and ghost breaks free cleanly!
        var breakEvents = Run(f, Idle, BoilerFight.PinMaxStrain + 0.5);
        Assert.Null(f.Pin);
        Assert.Contains(breakEvents, e => e.Kind == BoilerEventKind.PinBroken);
    }

    [Fact]
    public void Stage3MothChasesReflectedKusterHotspotAndDisruptsKuster()
    {
        var f = new BoilerFight(1, BoilerStage.Chaos);
        // Unobstructed central lane: moth at (6.6, 7.6) dives straight into Küster at (7.4, 4.5)
        f.PutChaos(new Vector2d(3.0, 4.5), new Vector2d(6.6, 7.6), new Vector2d(7.4, 4.5));
        f.Kuster!.Heading = Math.PI; // Facing west toward hunter

        // Direct 0-bounce slit hits Küster's front breastplate -> reflects AND creates a laser-pointer hotspot on him!
        var events = Run(f, i => new BoilerInput(Vector2d.Zero, f.Kuster.Position, i == 0, false, false), 0.4);
        Assert.Contains(events, e => e.Kind == BoilerEventKind.KusterReflected);
        Assert.Contains(f.Hotspots, h => h.OnKuster);
        Assert.Equal(3, f.Kuster.Plates); // Direct shot bounced off front plate without stripping it!

        // Hold shutter closed (Space) so hunter is dark while moth dives straight onto the Küster's glowing hotspot!
        var chaosEvents = Run(f, new BoilerInput(Vector2d.Zero, f.Kuster.Position, false, false, true), 2.2);
        Assert.Contains(chaosEvents, e => e.Kind == BoilerEventKind.MothHitKuster);
    }

    [Fact]
    public void Stage3StrippedKusterPlateDropsAsLiveFloorMirror()
    {
        var f = new BoilerFight(2, BoilerStage.Chaos);
        f.PutChaos(new Vector2d(6.0, 4.5), new Vector2d(12.5, 8.0), new Vector2d(7.5, 4.5));
        f.Kuster!.State = BoilerKusterState.Stunned;
        f.Kuster.Timer = 0;

        // Drop lantern so LMB performs a physical sabre cut on the stunned Küster
        f.Step(new BoilerInput(Vector2d.Zero, new Vector2d(5.5, 4.5), false, false, false, false, true));
        f.Step(Idle);
        Assert.True(f.LanternPlaced);
        Assert.Null(f.Blade);

        int mirrorsBefore = f.Mirrors(includeKusterPlate: false).Count();
        f.Step(new BoilerInput(Vector2d.Zero, f.Kuster.Position, Slit: true, false, false));
        Assert.Contains(f.Events, e => e.Kind == BoilerEventKind.KusterPlateOff);
        Assert.Equal(2, f.Kuster.Plates);
        Assert.Single(f.DroppedPlates);
        Assert.Equal(mirrorsBefore + 1, f.Mirrors(includeKusterPlate: false).Count());
    }

    [Fact]
    public void Stage3SameSeedProducesBitForBitIdenticalFight()
    {
        static (double, int, int, double) Play()
        {
            var f = new BoilerFight(17, BoilerStage.Chaos);
            var bot = new BoilerBot(BoilerHabit.Varied, 17);
            while (!f.Over && f.Time < 90) f.Step(bot.Act(f));
            return (f.Time, f.Life, f.Kuster!.Plates, f.Kuster.InnerLight);
        }
        Assert.Equal(Play(), Play());
    }

    private (double WinPct, double BankPct, double PinPct, double FriendlyPct, double SplitPct) Trial(BoilerStage stage, BoilerHabit habit, int count = 200)
    {
        int wins = 0, banks = 0, pins = 0, friendly = 0, splits = 0;
        Parallel.For(1, count + 1, seed =>
        {
            var f = new BoilerFight((uint)seed, stage);
            var bot = new BoilerBot(habit, (uint)seed);
            while (!f.Over && f.Time < 90) f.Step(bot.Act(f));
            if (f.Won) Interlocked.Increment(ref wins);
            if (f.BankHits > 0) Interlocked.Increment(ref banks);
            if (f.PinsLanded > 0) Interlocked.Increment(ref pins);
            if (f.FriendlyFireEvents > 0) Interlocked.Increment(ref friendly);
            if (f.SplitsTriggered > 0) Interlocked.Increment(ref splits);
        });
        return (wins * 100.0 / count, banks * 100.0 / count, pins * 100.0 / count, friendly * 100.0 / count, splits * 100.0 / count);
    }

    [Fact]
    public void TrialStage1LightBilliardsMeetsBalanceBars()
    {
        var varied = Trial(BoilerStage.LightBilliard, BoilerHabit.Varied, 200);
        var slow = Trial(BoilerStage.LightBilliard, BoilerHabit.Slow, 200);
        var onlyCuts = Trial(BoilerStage.LightBilliard, BoilerHabit.OnlyCuts, 200);
        var noMirror = Trial(BoilerStage.LightBilliard, BoilerHabit.NoMirror, 200);
        var noShadow = Trial(BoilerStage.LightBilliard, BoilerHabit.NoShadow, 200);

        output.WriteLine($"Stage 1 (200 fights): Varied={varied.WinPct:0.0}% (banks {varied.BankPct:0.0}%, splits {varied.SplitPct:0.0}%), Slow={slow.WinPct:0.0}%, OnlyCuts={onlyCuts.WinPct:0.0}%, NoMirror={noMirror.WinPct:0.0}%, NoShadow={noShadow.WinPct:0.0}%");

        Assert.InRange(varied.WinPct, 65.0, 95.0);
        Assert.InRange(slow.WinPct, 38.0, 78.0);
        Assert.True(onlyCuts.WinPct <= 35.0, $"OnlyCuts won {onlyCuts.WinPct:0.0}%");
        Assert.True(noShadow.WinPct <= 38.0, $"NoShadow won {noShadow.WinPct:0.0}%");
        Assert.True(varied.WinPct >= noMirror.WinPct + 15.0, $"Varied ({varied.WinPct:0.0}%) should beat NoMirror ({noMirror.WinPct:0.0}%) by >= 15 pts");
    }

    [Fact]
    public void TrialStage2ShadowPinMeetsBalanceBars()
    {
        var varied = Trial(BoilerStage.ShadowPin, BoilerHabit.Varied, 200);
        var slow = Trial(BoilerStage.ShadowPin, BoilerHabit.Slow, 200);
        var pinFocus = Trial(BoilerStage.ShadowPin, BoilerHabit.PinFocus, 200);
        var onlyPin = Trial(BoilerStage.ShadowPin, BoilerHabit.OnlyPin, 200);

        output.WriteLine($"Stage 2 (200 fights): Varied={varied.WinPct:0.0}% (pins {varied.PinPct:0.0}%), Slow={slow.WinPct:0.0}%, PinFocus={pinFocus.WinPct:0.0}% (pins {pinFocus.PinPct:0.0}%), OnlyPin={onlyPin.WinPct:0.0}% (pins {onlyPin.PinPct:0.0}%)");

        Assert.InRange(varied.WinPct, 65.0, 95.0);
        Assert.InRange(slow.WinPct, 38.0, 78.0);
        Assert.True(pinFocus.PinPct >= 50.0, $"PinFocus only landed pins in {pinFocus.PinPct:0.0}% of fights");
        Assert.True(onlyPin.WinPct <= 35.0, $"OnlyPin won {onlyPin.WinPct:0.0}%");
    }

    [Fact]
    public void TrialStage3ChaosMeetsBalanceBars()
    {
        var varied = Trial(BoilerStage.Chaos, BoilerHabit.Varied, 200);
        var slow = Trial(BoilerStage.Chaos, BoilerHabit.Slow, 200);
        var onlyCuts = Trial(BoilerStage.Chaos, BoilerHabit.OnlyCuts, 200);

        output.WriteLine($"Stage 3 (200 fights): Varied={varied.WinPct:0.0}% (friendly {varied.FriendlyPct:0.0}%, banks {varied.BankPct:0.0}%), Slow={slow.WinPct:0.0}%, OnlyCuts={onlyCuts.WinPct:0.0}%");

        Assert.InRange(varied.WinPct, 60.0, 95.0);
        Assert.InRange(slow.WinPct, 38.0, 80.0);
        Assert.True(varied.FriendlyPct >= 50.0, $"Stage 3 friendly/armour-mirror rate was only {varied.FriendlyPct:0.0}%");
        Assert.True(onlyCuts.WinPct <= 35.0, $"OnlyCuts won {onlyCuts.WinPct:0.0}% in Stage 3");
    }
}
