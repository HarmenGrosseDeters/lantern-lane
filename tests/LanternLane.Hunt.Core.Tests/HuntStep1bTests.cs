using LanternLane.Hunt.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Hunt.Core.Tests;

public class HuntStep1bTests
{
    private readonly ITestOutputHelper output;

    public HuntStep1bTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void PrevStateSnapshots_MatchPreviousTickExactly()
    {
        var sim = new HuntSimulation(seed: 11);
        for (int t = 0; t < 20; t++)
        {
            double expectedLX = sim.Lighter.X, expectedLY = sim.Lighter.Y, expectedLA = sim.Lighter.AimAngleRad;
            double expectedTX = sim.Tinkerer.X, expectedTY = sim.Tinkerer.Y, expectedTA = sim.Tinkerer.AimAngleRad;
            double expectedGX = sim.GhostX, expectedGY = sim.GhostY;
            double expectedHX = sim.HookTipX, expectedHY = sim.HookTipY;
            double expectedPulled0 = sim.Sheets[0].PulledFraction;
            double expectedBreath = sim.Sheets[sim.HiddenSheetId].BreathOffset;

            sim.StepFixed(new HuntFrameInput(
                new PlayerInput(MoveX: 1.0, JumpPressed: t == 3, JumpHeld: t is >= 3 and <= 8, AimX: 10.0, AimY: 3.5, HasAim: true, FocusHeld: t >= 5),
                new PlayerInput(MoveX: 0.6, ActionPressed: t == 6, SmartHook: t == 6),
                Player2Active: true));

            Assert.Equal(expectedLX, sim.PrevLighterX);
            Assert.Equal(expectedLY, sim.PrevLighterY);
            Assert.Equal(expectedLA, sim.PrevLighterAim);
            Assert.Equal(expectedTX, sim.PrevTinkererX);
            Assert.Equal(expectedTY, sim.PrevTinkererY);
            Assert.Equal(expectedTA, sim.PrevTinkererAim);
            Assert.Equal(expectedGX, sim.PrevGhostX);
            Assert.Equal(expectedGY, sim.PrevGhostY);
            Assert.Equal(expectedHX, sim.PrevHookTipX);
            Assert.Equal(expectedHY, sim.PrevHookTipY);
            Assert.Equal(expectedPulled0, sim.PrevSheetPulled[0]);
            Assert.Equal(expectedBreath, sim.PrevSheetBreath[sim.HiddenSheetId]);
        }
    }

    [Fact]
    public void UsePressed_LightsLampForLighterOnly_AndTogglesDoorForBoth()
    {
        var sim = new HuntSimulation(seed: 3);
        var lamp = sim.Lamps[0];
        sim.Lighter.X = lamp.X;
        sim.Lighter.Y = lamp.Y - 1.6;
        sim.Tinkerer.X = lamp.X;
        sim.Tinkerer.Y = lamp.Y - 1.6;

        // Tinkerer pressing E cannot light lamps.
        sim.StepFixed(new HuntFrameInput(default, new PlayerInput(UsePressed: true), Player2Active: true));
        Assert.False(lamp.Lit);

        // Lighter pressing E lights the lamp.
        sim.StepFixed(new HuntFrameInput(new PlayerInput(UsePressed: true), default, Player2Active: true));
        Assert.True(lamp.Lit);
        Assert.True((sim.EventMask & (1 << 2)) != 0);

        // Tinkerer pressing E near door toggles it closed.
        double doorX = sim.Room.Door.X;
        sim.Tinkerer.X = doorX - 1.2;
        sim.Tinkerer.Y = 0.0;
        sim.Lighter.X = 3.0;
        sim.StepFixed(new HuntFrameInput(default, new PlayerInput(UsePressed: true), Player2Active: true));
        Assert.True(sim.DoorClosed);
        Assert.True((sim.EventMask & (1 << 1)) != 0);

        // Lighter pressing E near door toggles it open again.
        sim.Lighter.X = doorX - 1.0;
        sim.Lighter.Y = 0.0;
        sim.StepFixed(new HuntFrameInput(new PlayerInput(UsePressed: true), default, Player2Active: true));
        Assert.False(sim.DoorClosed);
    }

    [Fact]
    public void GetReachableTarget_HighlightsReachableEntitiesOnly()
    {
        var sim = new HuntSimulation(seed: 4);
        var lamp = sim.Lamps[0];
        var sheet = sim.Sheets[0];

        // Out of reach returns None.
        sim.Lighter.X = 1.5;
        sim.Lighter.Y = 0.0;
        Assert.Equal(HuntTargetKind.None, sim.GetReachableTarget(lamp.X, lamp.Y).Kind);
        Assert.Equal(HuntTargetKind.None, sim.GetReachableTarget(sim.Room.Door.X, 2.0).Kind);

        // Move Lighter close to lamp 0 -> Lamp highlighted.
        sim.Lighter.X = lamp.X - 0.5;
        sim.Lighter.Y = lamp.Y - 1.5;
        var lampHit = sim.GetReachableTarget(lamp.X, lamp.Y);
        Assert.Equal(HuntTargetKind.Lamp, lampHit.Kind);
        Assert.Equal(lamp.Id, lampHit.Index);

        // Move Lighter close to door -> Door highlighted.
        sim.Lighter.X = sim.Room.Door.X - 1.1;
        sim.Lighter.Y = 0.0;
        Assert.Equal(HuntTargetKind.Door, sim.GetReachableTarget(sim.Room.Door.X + 0.1, 2.0).Kind);

        // Swap to Tinkerer near sheet 0 -> Sheet highlighted.
        sim.StepFixed(new HuntFrameInput(default, default, SwapPressed: true));
        Assert.Equal(1, sim.ActiveChild);
        sim.Tinkerer.X = sheet.CenterX - 3.2;
        sim.Tinkerer.Y = sheet.Y;
        var sheetHit = sim.GetReachableTarget(sheet.CenterX, sheet.CenterY);
        Assert.Equal(HuntTargetKind.Sheet, sheetHit.Kind);
        Assert.Equal(sheet.Id, sheetHit.Index);

        // Out-of-range sheet returns None.
        Assert.Equal(HuntTargetKind.None, sim.GetReachableTarget(sim.Sheets[4].CenterX, sim.Sheets[4].CenterY).Kind);
    }

    [Fact]
    public void SmartHook_PicksNearestReachableTargetInFacingDirection()
    {
        var sim = new HuntSimulation(seed: 1);
        sim.StepFixed(new HuntFrameInput(default, default, Player2Active: true));

        // Position Tinkerer left of sheet 0 facing right -> should pick sheet 0.
        var s0 = sim.Sheets[0];
        sim.Tinkerer.X = s0.CenterX - 3.5;
        sim.Tinkerer.Y = s0.Y;
        sim.Tinkerer.Facing = 1;
        var t0 = sim.FindSmartHookTarget();
        Assert.Equal(HuntTargetKind.Sheet, t0.Kind);
        Assert.Equal(s0.Id, t0.Index);

        // Fire SmartHook and verify it latches onto sheet 0.
        bool latched = false;
        for (int i = 0; i < 30; i++)
        {
            sim.StepFixed(new HuntFrameInput(default, new PlayerInput(ActionPressed: i == 0, SmartHook: true), Player2Active: true));
            if (sim.HookState == HookState.LatchedSheet && sim.HookTargetId == s0.Id) { latched = true; break; }
        }
        Assert.True(latched, "SmartHook failed to latch sheet 0 in facing direction");

        // Facing left away from sheet 0 -> should not pick sheet 0 behind Tinkerer.
        sim.Tinkerer.Facing = -1;
        sim.Tinkerer.X = s0.CenterX - 3.5;
        Assert.Equal(HuntTargetKind.None, sim.FindSmartHookTarget().Kind);

        // Near door facing right -> picks door.
        sim.Tinkerer.X = sim.Room.Door.X - 3.2;
        sim.Tinkerer.Y = 0.0;
        sim.Tinkerer.Facing = 1;
        var td = sim.FindSmartHookTarget();
        Assert.Equal(HuntTargetKind.Door, td.Kind);
    }

    [Fact]
    public void MouseMashTest_HoldingAndClicking_StillAndCircling_3Minutes_NeverCatches()
    {
        // Control bot verifies our test observes real catches with Step 1b controls.
        double controlCatch = RunStep1bControlBot(seed: 3, twoPlayers: true);
        Assert.True(controlCatch > 0 && controlCatch < 120, $"Control bot failed: {controlCatch}");

        const int ticks3Min = 180 * 60; // 10,800 ticks
        double[] revsPerSec = [0.0, 0.5, 1.5, 3.0];
        int[] clickRates = [0, 2, 4, 7, 11, 15]; // 0 = hold continuously

        int bots = 0;
        foreach (double rps in revsPerSec)
        {
            foreach (int hz in clickRates)
            {
                // Run both as Lighter-active (hold/pulse focus) and Tinkerer-active (hold/click hook) plus E/Q/Space mash.
                for (int mode = 0; mode < 3; mode++)
                {
                    bots++;
                    int seed = bots * 13 + (int)(rps * 10) + hz;
                    var sim = new HuntSimulation(seed: seed);
                    int period = hz > 0 ? Math.Max(1, (int)Math.Round(60.0 / hz)) : 1;

                    // Start mode 1 on Tinkerer so mouse clicks repeatedly fire the hook.
                    if (mode == 1)
                        sim.StepFixed(new HuntFrameInput(default, default, SwapPressed: true));

                    for (int t = 0; t < ticks3Min; t++)
                    {
                        double sec = t / 60.0;
                        double angle = rps > 0.0 ? sec * rps * Math.PI * 2.0 : 0.0;
                        var active = sim.ActiveChild == 0 ? sim.Lighter : sim.Tinkerer;
                        double aimX = active.X + Math.Cos(angle) * 6.0;
                        double aimY = active.Y + 0.9 + Math.Sin(angle) * 6.0;

                        bool btnDown = hz == 0 ? true : (t % period) == 0;
                        bool btnHeld = hz == 0 ? true : (t % period) < Math.Max(1, period / 2);

                        bool useKey = mode == 2 && (t % 9 == 0);
                        bool jumpKey = mode == 2 && (t % 23 == 0);
                        bool swapKey = mode == 2 && (t % 37 == 0);

                        var lIn = new PlayerInput(
                            MoveX: 0.0,
                            JumpPressed: jumpKey,
                            JumpHeld: jumpKey,
                            AimX: aimX,
                            AimY: aimY,
                            HasAim: true,
                            FocusHeld: sim.ActiveChild == 0 && btnHeld,
                            UsePressed: useKey);
                        var tIn = new PlayerInput(
                            MoveX: 0.0,
                            JumpPressed: jumpKey,
                            JumpHeld: jumpKey,
                            AimX: aimX,
                            AimY: aimY,
                            HasAim: true,
                            ActionPressed: sim.ActiveChild == 1 && btnDown,
                            UsePressed: useKey);

                        sim.StepFixed(new HuntFrameInput(lIn, tIn, SwapPressed: swapKey, Player2Active: false));

                        Assert.Equal(0, sim.CatchCount);
                        Assert.NotEqual(GhostPhase.Caught, sim.GhostPhase);
                        Assert.NotEqual(GhostPhase.Complete, sim.GhostPhase);
                    }
                }
            }
        }

        output.WriteLine($"Mouse mash test passed: {bots} bots (still & circling pointer, hold & 2-15 Hz clicks, E/Q/Space mash, 3 min each = {bots * ticks3Min:N0} ticks) never caught ghost; control caught in {controlCatch:F2} s.");
    }

    [Fact]
    public void Step1bControlTest_SoloAndTwoPlayerControls_20Seeds()
    {
        double soloSum = 0, coopSum = 0;
        for (int seed = 0; seed < 20; seed++)
        {
            double s = RunStep1bControlBot(seed, twoPlayers: false);
            double c = RunStep1bControlBot(seed, twoPlayers: true);
            Assert.True(s > 0 && s < 180, $"1P Step 1b bot failed on seed {seed}: {s}s");
            Assert.True(c > 0 && c < 180, $"2P Step 1b bot failed on seed {seed}: {c}s");
            soloSum += s;
            coopSum += c;
        }
        output.WriteLine($"Step 1b controls test passed (20 seeds): 1P (mouse+WASD+E+Q) avg = {soloSum / 20.0:F2} s, 2P (P1 mouse+E, P2 arrows+Enter SmartHook) avg = {coopSum / 20.0:F2} s");
    }

    private static double RunStep1bControlBot(int seed, bool twoPlayers)
    {
        var sim = new HuntSimulation(seed: seed);
        double catchTime = -1;
        const int maxTicks = 180 * 60;

        for (int t = 0; t < maxTicks; t++)
        {
            if (sim.GhostPhase is GhostPhase.Caught or GhostPhase.Complete)
            {
                sim.StepFixed(new HuntFrameInput(default, default, Player2Active: twoPlayers));
                if (sim.GhostPhase == GhostPhase.Complete) return catchTime > 0 ? catchTime : sim.Time;
                continue;
            }

            var lTarget = sim.Lamps.FirstOrDefault(l => !l.Lit);
            bool needDoorClose = !sim.DoorClosed;
            double gx = sim.GhostX, gy = sim.GhostY;
            var hs = sim.Sheets[sim.HiddenSheetId];
            PlayerInput lIn = default, tIn = default;
            bool swap = false;

            if (twoPlayers)
            {
                // P1 Lighter uses E for lamps + mouse LMB focus for beam.
                if (lTarget != null)
                {
                    lIn = SteerTo(sim.Lighter, lTarget.X, lTarget.Y - 2.0, aimX: lTarget.X, aimY: lTarget.Y, hasAim: true, focus: false, action: false, use: (t % 10 == 0), smartHook: false);
                }
                else
                {
                    lIn = SteerTo(sim.Lighter, Math.Clamp(gx - 3.6, 1.5, 25.5), hs.Y, aimX: gx, aimY: gy, hasAim: true, focus: true, action: false, use: false, smartHook: false);
                }

                // P2 Tinkerer uses ONLY arrow keys (no mouse aim!) + Enter (SmartHook=true)!
                if (needDoorClose)
                {
                    double standX = sim.Room.Door.X - 2.4;
                    bool atDoor = Math.Abs(sim.Tinkerer.X - standX) < 1.1;
                    bool faceDoor = sim.Tinkerer.Facing > 0 && sim.Tinkerer.X < sim.Room.Door.X - 0.5;
                    tIn = SteerTo(sim.Tinkerer, standX, 0.0, 0, 0, hasAim: false, focus: false, action: atDoor && faceDoor && sim.HookState == HookState.Idle && (t % 18 == 0), use: false, smartHook: true);
                    if (atDoor && !faceDoor) tIn = tIn with { MoveX = 1.0 };
                }
                else if (sim.GhostPhase == GhostPhase.Tired)
                {
                    double standX = Math.Clamp(gx - 2.8, 1.5, 25.5);
                    bool faceGhost = (gx >= sim.Tinkerer.X && sim.Tinkerer.Facing > 0) || (gx < sim.Tinkerer.X && sim.Tinkerer.Facing < 0);
                    tIn = SteerTo(sim.Tinkerer, standX, hs.Y, 0, 0, hasAim: false, focus: false, action: faceGhost && sim.HookState == HookState.Idle && (t % 10 == 0), use: false, smartHook: true);
                    if (Math.Abs(sim.Tinkerer.X - standX) < 0.8 && !faceGhost) tIn = tIn with { MoveX = gx >= sim.Tinkerer.X ? 1.0 : -1.0 };
                }
                else if (sim.GhostPhase == GhostPhase.Hidden)
                {
                    double standX = Math.Clamp(hs.CenterX - 2.6, 1.5, 25.5);
                    bool inRange = sim.Tinkerer.Y >= hs.Y - 0.4 && Math.Abs(sim.Tinkerer.Y - hs.Y) < 1.5 && Math.Abs(sim.Tinkerer.X - hs.CenterX) < 5.2;
                    bool faceSheet = (hs.CenterX >= sim.Tinkerer.X && sim.Tinkerer.Facing > 0) || (hs.CenterX < sim.Tinkerer.X && sim.Tinkerer.Facing < 0);
                    tIn = SteerTo(sim.Tinkerer, standX, hs.Y, 0, 0, hasAim: false, focus: false, action: inRange && faceSheet && sim.HookState == HookState.Idle && (t % 16 == 0), use: false, smartHook: true);
                    if (inRange && !faceSheet) tIn = tIn with { MoveX = hs.CenterX >= sim.Tinkerer.X ? 1.0 : -1.0 };
                }
                else
                {
                    tIn = SteerTo(sim.Tinkerer, Math.Clamp(gx - 3.0, 1.5, 25.5), hs.Y, 0, 0, hasAim: false, focus: false, action: false, use: false, smartHook: true);
                }
            }
            else
            {
                // 1P uses E for lamps & door, mouse aim + LMB (FocusHeld / ActionPressed), Q to swap.
                int wantActive = 0;
                if (lTarget != null)
                {
                    wantActive = 0;
                    if (sim.ActiveChild == 0)
                        lIn = SteerTo(sim.Lighter, lTarget.X, lTarget.Y - 2.0, aimX: lTarget.X, aimY: lTarget.Y, hasAim: true, focus: false, action: false, use: (t % 10 == 0), smartHook: false);
                }
                else if (needDoorClose)
                {
                    wantActive = 0;
                    if (sim.ActiveChild == 0)
                        lIn = SteerTo(sim.Lighter, sim.Room.Door.X - 1.5, 0.0, aimX: sim.Room.Door.X + 0.2, aimY: 2.0, hasAim: true, focus: false, action: false, use: Math.Abs(sim.Lighter.X - (sim.Room.Door.X - 1.5)) < 1.2 && (t % 15 == 0), smartHook: false);
                }
                else if (sim.GhostPhase == GhostPhase.Hidden)
                {
                    double distL = Math.Abs(sim.Lighter.X - (hs.CenterX - 3.2)) + Math.Abs(sim.Lighter.Y - hs.Y);
                    if (!sim.Lighter.HoldingLock && distL > 1.2)
                    {
                        wantActive = 0;
                        lIn = SteerTo(sim.Lighter, Math.Clamp(hs.CenterX - 3.2, 1.5, 25.5), hs.Y, aimX: hs.CenterX, aimY: hs.CenterY, hasAim: true, focus: true, action: false, use: false, smartHook: false);
                    }
                    else if (sim.ActiveChild == 0 && !sim.Lighter.HoldingLock)
                    {
                        lIn = new PlayerInput(AimX: hs.CenterX, AimY: hs.CenterY, HasAim: true, FocusHeld: true);
                        wantActive = 1;
                    }
                    else
                    {
                        wantActive = 1;
                        tIn = SteerTo(sim.Tinkerer, Math.Clamp(hs.CenterX - 2.8, 1.5, 25.5), hs.Y, aimX: hs.CenterX, aimY: hs.CenterY, hasAim: true, focus: false, action: sim.HookState == HookState.Idle && (t % 18 == 0), use: false, smartHook: false);
                    }
                }
                else if (sim.GhostPhase == GhostPhase.Tired)
                {
                    wantActive = 1;
                    if (sim.ActiveChild == 1)
                        tIn = SteerTo(sim.Tinkerer, Math.Clamp(gx - 3.2, 1.5, 25.5), hs.Y, aimX: gx, aimY: gy, hasAim: true, focus: false, action: sim.HookState == HookState.Idle && (t % 10 == 0), use: false, smartHook: false);
                }
                else
                {
                    wantActive = 0;
                    if (sim.ActiveChild == 0)
                        lIn = SteerTo(sim.Lighter, Math.Clamp(gx - 3.6, 1.5, 25.5), hs.Y, aimX: gx, aimY: gy, hasAim: true, focus: true, action: false, use: false, smartHook: false);
                }

                if (sim.ActiveChild != wantActive) swap = true;
            }

            sim.StepFixed(new HuntFrameInput(lIn, tIn, SwapPressed: swap, Player2Active: twoPlayers));
            if (catchTime < 0 && sim.CatchCount >= 1) catchTime = sim.Time;
        }

        throw new InvalidOperationException($"Step 1b bot timeout (twoPlayers={twoPlayers}, seed={seed}): phase={sim.GhostPhase}, hidden={sim.HiddenSheetId}, door={sim.DoorClosed}, lamps=[{string.Join(',', sim.Lamps.Select(l => l.Lit ? 1 : 0))}], L=({sim.Lighter.X:F1},{sim.Lighter.Y:F1}), T=({sim.Tinkerer.X:F1},{sim.Tinkerer.Y:F1}), G=({sim.GhostX:F1},{sim.GhostY:F1})");
    }

    private static PlayerInput SteerTo(ChildState c, double tx, double ty, double aimX, double aimY, bool hasAim, bool focus, bool action, bool use, bool smartHook)
    {
        double navX = tx;
        bool jump = false;
        bool jumpHeld = false;
        if (ty > 5.0 && c.Y < 6.1)
        {
            if (c.Y < 1.8)
            {
                navX = 16.3;
                if (Math.Abs(c.X - 16.3) < 2.2) { jump = c.Grounded; jumpHeld = true; }
            }
            else if (c.Y < 3.9)
            {
                navX = 16.3;
                if (Math.Abs(c.X - 16.3) < 2.2) { jump = c.Grounded; jumpHeld = true; }
            }
            else
            {
                navX = tx < 16.0 ? 12.6 : 19.8;
                jump = c.Grounded; jumpHeld = true;
            }
        }
        else if (ty < 2.0 && c.Y > 2.2)
        {
            navX = c.Y > 5.5 ? (c.X < 16.0 ? 15.6 : 16.9) : (c.X < 16.3 ? 13.6 : 19.0);
        }

        double dx = navX - c.X;
        double mv = Math.Abs(dx) < 0.35 ? 0.0 : Math.Sign(dx);
        return new PlayerInput(
            MoveX: mv,
            JumpPressed: jump,
            JumpHeld: jumpHeld,
            AimX: aimX,
            AimY: aimY,
            HasAim: hasAim,
            FocusHeld: focus,
            ActionPressed: action,
            UsePressed: use,
            SmartHook: smartHook);
    }
}
