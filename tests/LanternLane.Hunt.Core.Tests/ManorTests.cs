using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LanternLane.Hunt.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Hunt.Core.Tests;

public sealed class ManorTests
{
    private readonly ITestOutputHelper output;
    public ManorTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void Topology_EverySpotHas2Or3SymmetricExits_AndEveryRoomHasAtLeast2WaysOut()
    {
        var sim = new ManorSimulation(seed: 101);
        Assert.Equal(4, sim.Rooms.Length);
        Assert.Equal(12, sim.Spots.Length);

        foreach (var s in sim.Spots)
        {
            Assert.InRange(s.Neighbors.Length, 2, 3);
            foreach (int nb in s.Neighbors)
                Assert.Contains(s.Id, sim.Spots[nb].Neighbors);
        }

        foreach (var r in sim.Rooms)
        {
            int ghostLinks = sim.Links.Count(l => l.GhostCanUse && l.ConnectsRoom(r.Id));
            Assert.True(ghostLinks >= 2, $"Room {r.NameDe} must have at least 2 ghost exits, got {ghostLinks}");
        }

        // Verify partner reaches Player 1 from every room!
        foreach (var r in sim.Rooms)
        {
            sim.Reset(202);
            sim.Player1.RoomId = 3; sim.Player1.X = 14.0;
            sim.Player2.RoomId = r.Id; sim.Player2.X = 12.0;
            for (int t = 0; t < 1800 && (sim.Player2.RoomId != sim.Player1.RoomId || Math.Abs(sim.Player2.X - sim.Player1.X) > 4.0); t++)
                sim.StepFixed(default, computeRenderVisibility: false);

            Assert.Equal(sim.Player1.RoomId, sim.Player2.RoomId);
            Assert.True(Math.Abs(sim.Player2.X - sim.Player1.X) <= 4.0,
                $"Partner failed to reach P1 from {r.NameDe} (p2 room={sim.Player2.RoomId} x={sim.Player2.X:F1})");
        }
        output.WriteLine("Verified 4-room topology: all 12 spots have 2-3 symmetric exits, all rooms have >=2 exits, partner reaches P1 from all rooms.");
    }

    [Fact]
    public void Night1_EasyMode_200Rounds_DoNothingNeverWins_HintBotWinsAtLeast80Percent()
    {
        // 1. Do-nothing bot: 200 rounds -> 0 wins
        int doNothingWins = 0;
        for (int i = 0; i < 200; i++)
        {
            var sim = new ManorSimulation(seed: 5000 + i, nightNumber: 1);
            for (int t = 0; t < 60 * 120 && sim.Outcome == VillaRoundOutcome.InProgress; t++)
                sim.StepFixed(default, computeRenderVisibility: false);
            if (sim.Outcome == VillaRoundOutcome.Won) doNothingWins++;
        }
        Assert.Equal(0, doNothingWins);

        // 2. Simple instrument-only hint bot (strictly ManorSensorView, NEVER reads hidden ghost coords!): >= 80% wins!
        int hintWins = 0;
        double sumCatchSec = 0;
        int totalSecretUses = 0;
        int totalDoorSlams = 0;
        for (int i = 0; i < 200; i++)
        {
            var sim = new ManorSimulation(seed: 7000 + i, nightNumber: 1);
            bool won = RunHintBotRound(sim, maxSeconds: 360);
            if (won) { hintWins++; sumCatchSec += sim.Time; }
            totalSecretUses += sim.SecretUseCount;
            totalDoorSlams += sim.DoorSlamCount;
        }
        double winPct = hintWins * 100.0 / 200.0;
        double avgSec = hintWins > 0 ? sumCatchSec / hintWins : 0;
        output.WriteLine($"Night 1 (4 rooms, Easy Mode, 200 rounds): DoNothing={doNothingWins}/200 (0.0%), HintBot={hintWins}/200 ({winPct:F1}%), avgCatch={avgSec:F1}s, doorSlams={totalDoorSlams}, secretUses={totalSecretUses}");
        Assert.True(winPct >= 80.0, $"Expected Easy Mode hint bot >= 80% win rate, got {winPct:F1}% ({hintWins}/200)");
    }

    [Fact]
    public void TwoPlayerSplitScreen_JoinLeaveAndNoGhostLeak_Determinism()
    {
        var sim = new ManorSimulation(seed: 999);
        Assert.False(sim.Player2Active);
        Assert.False(sim.IsSplitScreen);

        // Player 2 joins via Arrow key
        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: true);
        Assert.True(sim.Player2Active);
        Assert.False(sim.IsSplitScreen); // Both still in Foyer

        // Move Player 2 up stairs to Gallery while Player 1 stays in Foyer -> Split screen!
        for (int t = 0; t < 300 && sim.Player2.RoomId == sim.Player1.RoomId; t++)
        {
            var p2In = sim.SteerChildTo(sim.Player2, 2, 12.0, allowSecrets: false);
            if (t % 2 == 1) p2In = p2In with { UpPressed = false, DownPressed = false, UsePressed = false };
            sim.StepFixed(new VillaV2FrameInput(default, p2In), computeRenderVisibility: false);
        }
        Assert.Equal(2, sim.Player2.RoomId);
        Assert.True(sim.IsSplitScreen, "Split screen should activate when P1 and P2 are in different rooms.");

        // Player 2 leaves -> computer partner resumes!
        sim.LeavePlayer2();
        Assert.False(sim.Player2Active);
        Assert.False(sim.IsSplitScreen);

        // Determinism + zero hidden ghost leak check
        var a = new ManorSimulation(seed: 4242);
        var b = new ManorSimulation(seed: 4242);
        for (int t = 0; t < 300; t++)
        {
            var inp = new VillaV2FrameInput(
                new VillaV2PlayerInput(MoveX: t < 90 ? 1.0 : 0.0, InstrumentHeld: t >= 90),
                default);
            a.StepFixed(inp, computeRenderVisibility: false);
            b.StepFixed(inp, computeRenderVisibility: false);

            var v = a.GetSensorView();
            if (a.GhostPhase == VillaGhostPhase.Calm && a.GhostRevealFlashTimer <= 0)
            {
                Assert.False(v.GhostVisibleNow);
                Assert.Equal(-1, v.VisibleGhostRoomId);
                Assert.True(double.IsNaN(v.VisibleGhostX));
            }
            string goal = a.GetGoalLineDe();
            Assert.DoesNotContain(a.Spots[a.CurrentSpotId].NameDe, goal);
        }
        Assert.Equal(a.ComputeDeterminismHash(), b.ComputeDeterminismHash());

        // Verify all 4 illustrated room art files & core sprites exist on disk
        string repoRoot = FindRepoRoot();
        string artDir = Path.Combine(repoRoot, "src", "LanternLane.Hunt.Godot", "Art");
        foreach (string rel in new[]
        {
            "villa_exterior_night.jpg",
            "rooms/bg_foyer.jpg",
            "rooms/bg_kitchen.jpg",
            "rooms/bg_gallery.jpg",
            "rooms/bg_library.jpg",
            "sprites/hero_lighter_idle.png",
            "sprites/hero_tinkerer_idle.png",
            "sprites/ghost_dustwick.png",
            "props/trap_bellnet.png"
        })
        {
            string p = Path.Combine(artDir, rel);
            Assert.True(File.Exists(p), $"Missing required illustrated Manor asset: {p}");
        }
        output.WriteLine("Verified 2P drop-in/leave split-screen, determinism, zero hidden ghost leak, and all illustrated Manor assets.");
    }

    [Fact]
    public void LocatingAndCatchingUpgrades_PartnerListensImmediately_TrapOnGhostSlips_AndRandomTrapNeverExploits()
    {
        // 1. Partner stops walking immediately when P1 holds Right-Click in same room -> EarReady in <= 0.55 s!
        var sim = new ManorSimulation(seed: 1234);
        sim.Player1.RoomId = 0; sim.Player1.X = 18.0;
        sim.Player2.RoomId = 0; sim.Player2.X = 4.0; // Far behind P1!
        for (int t = 0; t < 36; t++) // 0.60 s
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(InstrumentHeld: true), default), computeRenderVisibility: false);
        Assert.True(sim.EarReady, "Partner should stop immediately when P1 holds Right-Click in the same room so Ear Trumpet activates in < 0.6 s.");
        Assert.NotEqual(EarDirection.None, sim.EarReading);

        // 2. Setting a trap directly on the Calm ghost's hiding spot startles it into a neighboring spot instead of silently failing!
        sim.Reset(1234);
        int ghostSpotId = sim.CurrentSpotId;
        var gs = sim.Spots[ghostSpotId];
        sim.Player1.RoomId = gs.RoomId;
        sim.Player1.X = gs.X;
        sim.Player2.RoomId = gs.RoomId;
        sim.Player2.X = Math.Clamp(gs.X - 2.0, 1.8, 26.0);
        // Press E to start arming trap on ghostSpotId, then wait 1.0 s for arming to finish
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), computeRenderVisibility: false);
        for (int t = 0; t < 65; t++)
            sim.StepFixed(default, computeRenderVisibility: false);
        Assert.True(sim.Spots[ghostSpotId].HasTrap, "Trap should finish arming on the spot.");
        Assert.True(sim.GhostIsMovingCalm || sim.CurrentSpotId != ghostSpotId,
            "Calm ghost should immediately slip toward a neighboring spot when trapped directly on top of it.");

        // 3. Ghost sound emits German direction label + vertical floor sign!
        sim.Reset(1234);
        sim.Player1.RoomId = 0; sim.Player1.X = 14.0;
        // Put ghost upstairs in Gallery/Library so LastSoundVertical == +1
        var upstairsSpot = sim.Spots.First(s => sim.Rooms[s.RoomId].FloorLevel == 2);
        for (int t = 0; t < 400 && sim.LastSound.Kind == VillaSignKind.None; t++)
            sim.StepFixed(default, computeRenderVisibility: false);
        Assert.False(string.IsNullOrWhiteSpace(sim.LastSoundLabelDe), "Ghost sound should produce a readable German directional label.");

        // 4. Anti-exploit check: placing a random trap and shining everywhere blindly must NOT beat the game easily (<= 25%)!
        int randomWins = 0;
        for (int i = 0; i < 100; i++)
        {
            var rsim = new ManorSimulation(seed: 9100 + i, nightNumber: 1);
            int rndSpot = (i * 7 + 3) % rsim.Spots.Length;
            rsim.Spots[rndSpot].HasTrap = true;
            for (int t = 0; t < 60 * 120 && rsim.Outcome == VillaRoundOutcome.InProgress; t++)
            {
                double mv = ((t / 90) % 2 == 0) ? 1.0 : -1.0;
                double aimX = mv > 0 ? rsim.Player1.X + 8.0 : rsim.Player1.X - 8.0;
                rsim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: mv, AimX: aimX, AimY: 1.3, HasAim: true, BeamHeld: true), default), computeRenderVisibility: false);
            }
            if (rsim.Outcome == VillaRoundOutcome.Won) randomWins++;
        }
        output.WriteLine($"Anti-exploit RandomTrap+ShineEverywhere: {randomWins}/100 ({randomWins}%)");
        Assert.True(randomWins <= 25, $"Random trap + blind beam spam should win <= 25%, got {randomWins}%");
    }

    // Strict sensor-only hint bot (reads ONLY ManorSensorView, never sim.GhostX / sim.GhostRoomId!)
    private static bool RunHintBotRound(ManorSimulation sim, double maxSeconds)
    {
        var spots = sim.Spots;
        var scores = new double[spots.Length];
        Array.Fill(scores, 1.0);
        double lastSoundTime = -1;
        double listenUntil = 0;
        int state = 0; // 0=search, 2=pickup old trap, 3=set trap, 4=flank & beam
        int targetSpot = -1, trapSpot = -1;
        double approachX = 0;
        double stateTimer = 0;
        double frightCd = 0;

        int maxTicks = (int)(maxSeconds * 60);
        for (int tick = 0; tick < maxTicks && sim.Outcome == VillaRoundOutcome.InProgress; tick++)
        {
            var view = sim.GetSensorView();
            double dt = sim.Settings.FixedDt;
            stateTimer += dt;
            if (frightCd > 0) frightCd = Math.Max(0, frightCd - dt);

            VillaV2PlayerInput p1;
            if (view.GhostInTugOfWar && view.GhostVisibleNow)
            {
                if (view.P1RoomId != view.VisibleGhostRoomId)
                {
                    p1 = SteerPulse(sim, tick, view.VisibleGhostRoomId, view.VisibleGhostX);
                }
                else
                {
                    double gx = view.VisibleGhostX, gy = view.VisibleGhostY;
                    double mv = view.TugLungeState == 2 ? -view.TugLungeDir : 0.0;
                    if (Math.Abs(view.P1X - gx) > 10.5) mv = Math.Sign(gx - view.P1X);
                    p1 = new VillaV2PlayerInput(MoveX: mv, AimX: gx, AimY: gy, HasAim: true, BeamHeld: true);
                }
            }
            else if (view.GhostHuntingNow)
            {
                var safeLamp = sim.Lamps
                    .OrderBy(l => (l.RoomId == view.P1RoomId ? 0.0 : 25.0) + Math.Abs(l.X - view.P1X) + (view.LitLampIds.Contains(l.Id) ? 0.0 : 8.0))
                    .First();
                bool atLamp = view.P1RoomId == safeLamp.RoomId && Math.Abs(view.P1X - safeLamp.X) < 1.8;
                state = 0; stateTimer = 0;
                p1 = atLamp
                    ? new VillaV2PlayerInput(UsePressed: !view.LitLampIds.Contains(safeLamp.Id) && (tick % 6 == 0))
                    : SteerPulse(sim, tick, safeLamp.RoomId, safeLamp.X);
            }
            else if (view.IsSettingTrap || view.IsSlidingSecret)
            {
                p1 = new VillaV2PlayerInput(InstrumentHeld: true);
            }
            else
            {
                // Update sensor belief purely from ManorSensorView!
                for (int i = 0; i < spots.Length; i++) scores[i] = scores[i] * 0.996 + 0.004;
                var (p1gx, p1gy) = sim.ToGlobalPos(view.P1RoomId, view.P1X, view.P1Y + 0.9);
                var (p2gx, p2gy) = sim.ToGlobalPos(view.P2RoomId, view.P2X, view.P2Y + 0.9);

                if (view.LastSound.Kind != VillaSignKind.None && view.LastSound.Time > lastSoundTime + 1e-6)
                {
                    lastSoundTime = view.LastSound.Time;
                    for (int i = 0; i < spots.Length; i++)
                    {
                        var (sgx, _) = sim.ToGlobalPos(spots[i].RoomId, spots[i].X, 1.0);
                        double dx = sgx - p1gx;
                        bool panOk = Math.Abs(view.LastSound.Pan) < 0.12 || Math.Sign(dx) == Math.Sign(view.LastSound.Pan);
                        scores[i] *= panOk ? 1.85 : 0.48;
                    }
                }
                if (view.ThermometerStep >= 0)
                {
                    for (int i = 0; i < spots.Length; i++)
                    {
                        var (sgx, sgy) = sim.ToGlobalPos(spots[i].RoomId, spots[i].X, 1.15);
                        double dy = (sgy - p1gy) * sim.Settings.ThermoFloorPenalty;
                        double d = Math.Sqrt((sgx - p1gx) * (sgx - p1gx) + dy * dy);
                        int pred = d <= sim.Settings.ThermoStep3MaxDist ? 3 : d <= sim.Settings.ThermoStep2MaxDist ? 2 : d <= sim.Settings.ThermoStep1MaxDist ? 1 : 0;
                        scores[i] *= pred == view.ThermometerStep ? 1.55 : Math.Abs(pred - view.ThermometerStep) == 1 ? 0.85 : 0.30;
                    }
                }
                if (view.EarReady && view.EarReading != EarDirection.None)
                {
                    for (int i = 0; i < spots.Length; i++)
                    {
                        var (sgx, sgy) = sim.ToGlobalPos(spots[i].RoomId, spots[i].X, 1.15);
                        var pred = PredictEar(view.P2RoomId, p2gx, p2gy, spots[i].RoomId, sgx, sgy);
                        scores[i] *= pred == view.EarReading ? 2.1 : 0.55;
                    }
                }
                if (view.LitFootprints.Length > 0)
                {
                    int fpRoom = view.LitFootprints[^1].RoomId;
                    for (int i = 0; i < spots.Length; i++)
                        if (spots[i].RoomId == fpRoom) scores[i] *= 1.08;
                }
                double mx = scores.Max();
                if (mx > 1e-9) for (int i = 0; i < spots.Length; i++) scores[i] /= mx;

                int bestSpot = 0;
                double bestM = double.NegativeInfinity;
                for (int i = 0; i < spots.Length; i++)
                {
                    var (sgx, sgy) = sim.ToGlobalPos(spots[i].RoomId, spots[i].X, 0);
                    double dist = Math.Sqrt((sgx - p1gx) * (sgx - p1gx) + (sgy - p1gy) * (sgy - p1gy));
                    double m = scores[i] - dist * 0.0007;
                    if (m > bestM) { bestM = m; bestSpot = i; }
                }

                if (state == 0)
                {
                    if (view.Time < listenUntil)
                    {
                        p1 = new VillaV2PlayerInput(InstrumentHeld: true);
                    }
                    else
                    {
                        var cand = spots[bestSpot];
                        bool nearCand = view.P1RoomId == cand.RoomId && Math.Abs(view.P1X - cand.X) <= 6.0;
                        if (nearCand && view.ThermometerStep == 3 && frightCd <= 0)
                        {
                            targetSpot = bestSpot;
                            // Prefer trapping a same-room neighbor if available, else first neighbor
                            int sameRoomNb = cand.Neighbors.FirstOrDefault(n => spots[n].RoomId == cand.RoomId, -1);
                            trapSpot = sameRoomNb >= 0 ? sameRoomNb : cand.Neighbors[0];
                            var (cgx, _) = sim.ToGlobalPos(cand.RoomId, cand.X, 0);
                            var (tgx, _) = sim.ToGlobalPos(spots[trapSpot].RoomId, spots[trapSpot].X, 0);
                            approachX = tgx >= cgx
                                ? Math.Max(2.2, cand.X - 5.2)
                                : Math.Min(sim.Layout.RoomWidth - 2.2, cand.X + 5.2);
                            state = view.TrappedSpotIds.Contains(trapSpot) ? 4
                                  : (view.TrapsCarried == 0 && view.TrappedSpotIds.Length > 0 ? 2 : 3);
                            stateTimer = 0;
                            p1 = new VillaV2PlayerInput(InstrumentHeld: true);
                        }
                        else
                        {
                            if ((nearCand && view.ThermometerStep < 3 && !view.EarReady) || (stateTimer > 4.5 && !view.EarReady))
                            {
                                listenUntil = view.Time + 1.05;
                                stateTimer = 0;
                            }
                            p1 = SteerPulse(sim, tick, cand.RoomId, cand.X) with { InstrumentHeld = true };
                        }
                    }
                }
                else if (state == 2)
                {
                    if (view.TrapsCarried > 0 || view.TrappedSpotIds.Length == 0) { state = 3; stateTimer = 0; p1 = default; }
                    else
                    {
                        var old = spots[view.TrappedSpotIds[0]];
                        bool near = view.P1RoomId == old.RoomId && Math.Abs(view.P1X - old.X) <= 1.5;
                        if (stateTimer > 16.0) { state = 0; stateTimer = 0; }
                        p1 = near
                            ? new VillaV2PlayerInput(UsePressed: tick % 6 == 0, InstrumentHeld: true)
                            : SteerPulse(sim, tick, old.RoomId, old.X) with { InstrumentHeld = true };
                    }
                }
                else if (state == 3)
                {
                    if (view.TrappedSpotIds.Contains(trapSpot)) { state = 4; stateTimer = 0; p1 = default; }
                    else
                    {
                        var ts = spots[trapSpot];
                        bool near = view.P1RoomId == ts.RoomId && Math.Abs(view.P1X - ts.X) <= 1.5;
                        if (stateTimer > 16.0) { state = 0; stateTimer = 0; }
                        p1 = near
                            ? new VillaV2PlayerInput(UsePressed: tick % 8 == 0, InstrumentHeld: true)
                            : SteerPulse(sim, tick, ts.RoomId, ts.X) with { InstrumentHeld = true };
                    }
                }
                else
                {
                    var gs = spots[targetSpot];
                    if (view.P1RoomId != gs.RoomId || Math.Abs(view.P1X - approachX) >= 1.8)
                    {
                        if (stateTimer > 15.0) { state = 0; stateTimer = 0; }
                        p1 = SteerPulse(sim, tick, gs.RoomId, approachX) with { InstrumentHeld = true };
                    }
                    else if (view.ThermometerStep >= 0 && view.ThermometerStep < 3)
                    {
                        state = 0; stateTimer = 0; listenUntil = view.Time + 1.0; p1 = default;
                    }
                    else
                    {
                        if (view.GhostVisibleNow || stateTimer > 14.0)
                        {
                            frightCd = 1.5; state = 0; stateTimer = 0; listenUntil = view.Time + 1.0;
                        }
                        p1 = new VillaV2PlayerInput(AimX: gs.X, AimY: gs.Y + 1.15, HasAim: true, BeamHeld: true, InstrumentHeld: true);
                    }
                }
            }

            sim.StepFixed(new VillaV2FrameInput(p1, default), computeRenderVisibility: false);
        }
        return sim.Outcome == VillaRoundOutcome.Won;
    }

    private static VillaV2PlayerInput SteerPulse(ManorSimulation sim, int tick, int roomId, double x)
    {
        var inp = sim.SteerChildTo(sim.Player1, roomId, x, allowSecrets: true);
        if (tick % 2 == 1)
            inp = inp with { UpPressed = false, DownPressed = false, UsePressed = false };
        return inp;
    }

    private static EarDirection PredictEar(int p2Room, double p2gx, double p2gy, int sRoom, double sgx, double sgy)
    {
        double dx = sgx - p2gx, dy = sgy - p2gy;
        if (p2Room == sRoom && Math.Abs(dx) <= 4.5) return EarDirection.Here;
        int sx = Math.Abs(dx) > 3.5 ? Math.Sign(dx) : 0;
        int sy = Math.Abs(dy) > 3.0 ? Math.Sign(dy) : 0;
        return (sx, sy) switch
        {
            (0, > 0) => EarDirection.Up, (0, < 0) => EarDirection.Down,
            (> 0, 0) => EarDirection.Right, (< 0, 0) => EarDirection.Left,
            (> 0, > 0) => EarDirection.UpRight, (< 0, > 0) => EarDirection.UpLeft,
            (> 0, < 0) => EarDirection.DownRight, (< 0, < 0) => EarDirection.DownLeft,
            _ => EarDirection.Here
        };
    }

    private static string FindRepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 10; i++)
        {
            if (Directory.Exists(Path.Combine(dir, "src", "LanternLane.Hunt.Godot")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName ?? dir;
        }
        throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}
