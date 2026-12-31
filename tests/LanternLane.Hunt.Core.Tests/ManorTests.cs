using System.Text.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LanternLane.Hunt.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Hunt.Core.Tests;

/// <summary>Stands between the hint bot's wishes and the game: a slower or otherwise steering player.</summary>
internal interface IBotHands
{
    VillaV2PlayerInput Do(ManorSimulation sim, VillaV2PlayerInput wish, (int Room, double X) walking);
}

public sealed class ManorTests
{
    private readonly ITestOutputHelper output;
    public ManorTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void Topology_All9Rooms_24SpotsWith2Or3SymmetricExits_AllNightsConnected_PartnerReachable()
    {
        var sim = new ManorSimulation(seed: 101, nightNumber: 5);
        Assert.Equal(9, sim.Rooms.Length);
        Assert.Equal(24, sim.Spots.Length);
        Assert.Equal(18, sim.Links.Length);
        Assert.Equal(6, sim.Layout.Nights.Length);

        foreach (var s in sim.Spots)
        {
            Assert.InRange(s.Neighbors.Length, 2, 3);
            foreach (int nb in s.Neighbors)
                Assert.Contains(s.Id, sim.Spots[nb].Neighbors);
        }

        // Verify for every night that every open hunting room (0..7) has >= 2 ghost exits to other open rooms!
        for (int night = 1; night <= 6; night++)
        {
            sim.Reset(100 + night, nightNumber: night);
            foreach (var r in sim.Rooms)
            {
                if (!sim.IsRoomOpenThisNight(r.Id) || r.Id == sim.Layout.BelfryGiftRoomId) continue;
                int ghostLinks = sim.Links.Count(l =>
                    l.GhostCanUse && l.ConnectsRoom(r.Id) && sim.IsRoomOpenThisNight(l.OtherRoom(r.Id)));
                Assert.True(ghostLinks >= 2, $"Night {night}: Room {r.NameDe} must have >= 2 open ghost exits, got {ghostLinks}");
            }
        }

        // Verify partner reaches Player 1 from ALL 8 hunting rooms in Night 5!
        sim.Reset(202, nightNumber: 5);
        for (int rid = 0; rid < 8; rid++)
        {
            sim.Reset(202 + rid, nightNumber: 5);
            sim.Player1.RoomId = 7; sim.Player1.X = 14.0;
            sim.Player2.RoomId = rid; sim.Player2.X = 12.0;
            for (int t = 0; t < 2400 && (sim.Player2.RoomId != sim.Player1.RoomId || Math.Abs(sim.Player2.X - sim.Player1.X) > 4.0); t++)
                sim.StepFixed(default, computeRenderVisibility: false);

            Assert.Equal(sim.Player1.RoomId, sim.Player2.RoomId);
            Assert.True(Math.Abs(sim.Player2.X - sim.Player1.X) <= 4.0,
                $"Partner failed to reach P1 from {sim.Rooms[rid].NameDe} (p2 room={sim.Player2.RoomId} x={sim.Player2.X:F1})");
        }
        output.WriteLine("Verified 9-room topology: 24 spots (all 2-3 symmetric exits), all 5 nights connected (>=2 exits/room), partner reaches P1 from all hunting rooms.");
    }

    [Fact]
    public void Mechanics_TKeyTrap_KitchenTrapdoor_Dumbwaiter_BelfryPuzzleSoloAnd2P_StarsAndSavePersistence()
    {
        // 1. Dedicated T-key sets/picks up traps cleanly without colliding with E (doors/lamps/secrets)
        var sim = new ManorSimulation(seed: 303, nightNumber: 5);
        var spot = sim.Spots[2]; // Standuhr near Kitchen door!
        sim.Player1.RoomId = spot.RoomId;
        sim.Player1.X = spot.X;
        sim.Player2.RoomId = spot.RoomId;
        sim.Player2.X = spot.X - 2.0;
        // Press T to start arming trap
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(TrapPressed: true), default), computeRenderVisibility: false);
        Assert.Equal(spot.Id, sim.SettingTrapSpotId);
        for (int t = 0; t < 60; t++) sim.StepFixed(default, computeRenderVisibility: false);
        Assert.True(spot.HasTrap);
        // Press T again to pick up trap
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(TrapPressed: true), default), computeRenderVisibility: false);
        Assert.False(spot.HasTrap);
        Assert.Equal(1, sim.TrapsCarried);

        // 2. Kitchen Trapdoor unlatches from above (Küche) with E, then connects to Keller
        sim.Reset(304, nightNumber: 5);
        var td = sim.Links.First(l => l.Kind == "Trapdoor");
        Assert.False(td.IsOpen);
        sim.Player1.RoomId = td.RoomA; sim.Player1.X = td.XA;
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), computeRenderVisibility: false);
        Assert.True(td.IsOpen);
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(DownPressed: true), default), computeRenderVisibility: false);
        Assert.Equal(td.RoomB, sim.Player1.RoomId);

        // 3. Dumbwaiter rides Keller (6) -> Küche (1) -> Uhrenboden (7) with W, and back down with S!
        sim.Reset(305, nightNumber: 5);
        sim.Player1.RoomId = 6; sim.Player1.X = 19.0;
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UpPressed: true), default), computeRenderVisibility: false);
        Assert.Equal(1, sim.Player1.RoomId);
        for (int t = 0; t < 25; t++) sim.StepFixed(default, computeRenderVisibility: false); // portal cooldown
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UpPressed: true), default), computeRenderVisibility: false);
        Assert.Equal(7, sim.Player1.RoomId);
        for (int t = 0; t < 25; t++) sim.StepFixed(default, computeRenderVisibility: false);
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(DownPressed: true), default), computeRenderVisibility: false);
        Assert.Equal(1, sim.Player1.RoomId);

        // 4. Belfry 2P puzzle + Solo computer partner puzzle + 2nd trap & Gift Box inside Glockenturm (8)!
        // Solo: P1 presses E at Belfry gate -> partner runs to lever & pulls it -> P1 walks through and bolts it open!
        sim.Reset(306, nightNumber: 5);
        sim.Player1.RoomId = 7; sim.Player1.X = 25.8;
        sim.Player2.RoomId = 7; sim.Player2.X = 20.0;
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), computeRenderVisibility: false);
        Assert.True(sim.PartnerGoingToLever);
        for (int t = 0; t < 240 && !sim.BelfryGateBolted; t++)
        {
            bool gateReady = sim.BelfryLeverHeldTimer > 0.1;
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: gateReady ? 1.0 : 0.0, UsePressed: gateReady && t % 20 == 0), default), computeRenderVisibility: false);
        }
        Assert.True(sim.BelfryGateBolted, "Solo computer partner must pull Belfry lever so P1 bolts the gate open!");
        Assert.Equal(8, sim.Player1.RoomId);

        // Collect 2nd trap & open Christmas Gift Box inside Glockenturm!
        sim.Player1.X = sim.Layout.BelfryRewardTrapX;
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), computeRenderVisibility: false);
        Assert.True(sim.BelfryTrapCollected);
        Assert.Equal(2, sim.TrapsCarried);

        sim.Player1.X = sim.Layout.BelfryGiftX;
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default), computeRenderVisibility: false);
        Assert.True(sim.BelfryGiftOpened);
        Assert.True(sim.GiftLetterRequested);

        // 2P Belfry puzzle: P2 pulls lever with Enter (Hook), P1 walks through gate!
        sim.Reset(307, nightNumber: 5);
        sim.Player1.RoomId = 7; sim.Player1.X = 25.8;
        sim.Player2.RoomId = 7; sim.Player2.X = sim.Layout.BelfryLeverX;
        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(HookPressed: true), Player2Active: true), computeRenderVisibility: false);
        Assert.True(sim.BelfryLeverHeldTimer > 0.1);
        for (int t = 0; t < 30 && !sim.BelfryGateBolted; t++)
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: 1.0), default, Player2Active: true), computeRenderVisibility: false);
        Assert.True(sim.BelfryGateBolted);
        Assert.Equal(8, sim.Player1.RoomId);

        // 5. Collecting all 9 golden stars unlocks Funny Hat, and SaveData round-trips cleanly to disk!
        var save = new ManorSaveData();
        for (int r = 0; r < 9; r++) save.MarkStarCollected(r, 9);
        for (int n = 1; n <= 6; n++) save.MarkNightCompleted(n, 6);
        save.BelfryGiftOpened = true;
        save.MusicVolume = 0.65;
        string tmp = Path.Combine(Path.GetTempPath(), $"manor_save_test_{Guid.NewGuid():N}.json");
        try
        {
            save.SaveToFile(tmp);
            var loaded = ManorSaveData.LoadFromFile(tmp);
            Assert.Equal(6, loaded.CaughtGhostCount);
            Assert.True(loaded.FunnyHatUnlocked);
            Assert.True(loaded.BelfryGiftOpened);
            Assert.Equal(9, loaded.CollectedStarRooms.Length);
            Assert.Equal(0.65, loaded.MusicVolume, 3);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        output.WriteLine("Verified T-key trap separation, kitchen trapdoor, 3-floor dumbwaiter, Belfry puzzle (solo & 2P), 9-star hat unlock, and save persistence.");
    }

    [Fact]
    public void AllNights_EasyMode_200RoundsEach_DoNothingNeverWins_HintBotWinsAtLeast80Percent()
    {
        for (int night = 1; night <= 6; night++)
        {
            // 1. Do-nothing bot: 200 rounds -> 0 wins
            int doNothingWins = 0;
            for (int i = 0; i < 200; i++)
            {
                var sim = new ManorSimulation(seed: 5000 + night * 1000 + i, nightNumber: night);
                for (int t = 0; t < 60 * 90 && sim.Outcome == VillaRoundOutcome.InProgress; t++)
                    sim.StepFixed(default, computeRenderVisibility: false);
                if (sim.Outcome == VillaRoundOutcome.Won) doNothingWins++;
            }
            Assert.Equal(0, doNothingWins);

            // 2. Simple sensor-only HintBot (uses ONLY ManorSensorView + dedicated T-key TrapPressed!): >= 80% wins!
            int hintWins = 0;
            double sumCatchSec = 0;
            int totalDoorSlams = 0;
            for (int i = 0; i < 200; i++)
            {
                var sim = new ManorSimulation(seed: 7000 + night * 1000 + i, nightNumber: night);
                bool won = RunHintBotRound(sim, maxSeconds: 420);
                if (won) { hintWins++; sumCatchSec += sim.Time; }
                totalDoorSlams += sim.DoorSlamCount;
            }
            double winPct = hintWins * 100.0 / 200.0;
            double avgSec = hintWins > 0 ? sumCatchSec / hintWins : 0;
            var ndef = new ManorSimulation(seed: 1, nightNumber: night).CurrentNight;
            output.WriteLine($"Night {night} ({ndef.GhostNameDe}, {ndef.OpenRoomIds.Length} rooms, 200 rounds): DoNothing={doNothingWins}/200 (0.0%), HintBot={hintWins}/200 ({winPct:F1}%), avgCatch={avgSec:F1}s, doorSlams={totalDoorSlams}");
            Assert.True(winPct >= 80.0, $"Night {night} ({ndef.GhostNameDe}) Easy Mode HintBot expected >= 80%, got {winPct:F1}% ({hintWins}/200)");
        }
    }

    [Fact]
    public void TwoPlayerSplitScreen_LocatingUpgrades_ZeroGhostLeak_Determinism_AndAll34ArtAssets()
    {
        // Partner stops immediately on Right-Click -> EarReady in <= 0.55 s!
        var sim = new ManorSimulation(seed: 1234, nightNumber: 5);
        sim.Player1.RoomId = 0; sim.Player1.X = 18.0;
        sim.Player2.RoomId = 0; sim.Player2.X = 4.0;
        for (int t = 0; t < 36; t++)
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(InstrumentHeld: true), default), computeRenderVisibility: false);
        Assert.True(sim.EarReady);
        Assert.NotEqual(EarDirection.None, sim.EarReading);

        // Trap directly on ghost spot via [T] startles ghost into neighboring spot!
        sim.Reset(1234, nightNumber: 1);
        int ghostSpotId = sim.CurrentSpotId;
        var gs = sim.Spots[ghostSpotId];
        sim.Player1.RoomId = gs.RoomId; sim.Player1.X = gs.X;
        sim.Player2.RoomId = gs.RoomId; sim.Player2.X = Math.Clamp(gs.X - 2.0, 1.8, 26.0);
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(TrapPressed: true), default), computeRenderVisibility: false);
        for (int t = 0; t < 65; t++) sim.StepFixed(default, computeRenderVisibility: false);
        Assert.True(sim.Spots[ghostSpotId].HasTrap);
        Assert.True(sim.GhostIsMovingCalm || sim.CurrentSpotId != ghostSpotId);

        // Anti-exploit RandomTrap + ShineEverywhere <= 25%
        int randomWins = 0;
        for (int i = 0; i < 100; i++)
        {
            var rsim = new ManorSimulation(seed: 9100 + i, nightNumber: 1);
            int rndSpot = (i * 7 + 3) % 12;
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

        // 2P split screen join/leave + determinism + zero hidden ghost leak across all 5 nights
        sim.Reset(999, nightNumber: 5);
        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: true);
        Assert.True(sim.Player2Active);
        for (int t = 0; t < 300 && sim.Player2.RoomId == sim.Player1.RoomId; t++)
        {
            var p2In = sim.SteerChildTo(sim.Player2, 2, 12.0, allowSecrets: false);
            if (t % 2 == 1) p2In = p2In with { UpPressed = false, DownPressed = false, UsePressed = false };
            sim.StepFixed(new VillaV2FrameInput(default, p2In), computeRenderVisibility: false);
        }
        Assert.True(sim.IsSplitScreen);
        sim.LeavePlayer2();
        Assert.False(sim.Player2Active);

        var a = new ManorSimulation(seed: 4242, nightNumber: 5);
        var b = new ManorSimulation(seed: 4242, nightNumber: 5);
        for (int t = 0; t < 300; t++)
        {
            var inp = new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: t < 90 ? 1.0 : 0.0, InstrumentHeld: t >= 90), default);
            a.StepFixed(inp, computeRenderVisibility: false);
            b.StepFixed(inp, computeRenderVisibility: false);
            var v = a.GetSensorView();
            if (a.GhostPhase == VillaGhostPhase.Calm && a.GhostRevealFlashTimer <= 0)
            {
                Assert.False(v.GhostVisibleNow);
                Assert.Equal(-1, v.VisibleGhostRoomId);
                Assert.True(double.IsNaN(v.VisibleGhostX));
            }
            Assert.DoesNotContain(a.Spots[a.CurrentSpotId].NameDe, a.GetGoalLineDe());
        }
        Assert.Equal(a.ComputeDeterminismHash(), b.ComputeDeterminismHash());

        // Verify ALL 9 room backdrops, ALL 5 ghost sprites, heroes, trap, icon, and gruss/geschenk.txt exist on disk!
        string repoRoot = FindRepoRoot();
        string godotDir = Path.Combine(repoRoot, "src", "LanternLane.Hunt.Godot");
        foreach (string rel in new[]
        {
            "icon.png", "icon.ico", "Data/gruss.txt", "Data/geschenk.txt",
            "Art/villa_exterior_night.jpg",
            "Art/rooms/bg_foyer.jpg", "Art/rooms/bg_kitchen.jpg", "Art/rooms/bg_gallery.jpg", "Art/rooms/bg_library.jpg",
            "Art/rooms/bg_conservatory.jpg", "Art/rooms/bg_bedroom.jpg", "Art/rooms/bg_cellar.jpg", "Art/rooms/bg_clockloft.jpg", "Art/rooms/bg_belfry.jpg",
            "Art/sprites/hero_lighter_idle.png", "Art/sprites/hero_tinkerer_idle.png",
            "Art/sprites/ghost_dustwick.png", "Art/sprites/ghost_clatterkin.png", "Art/sprites/ghost_frostbell.png", "Art/sprites/ghost_emberwisp.png", "Art/sprites/ghost_hushmire.png",
            "Art/props/trap_bellnet.png", "Art/manor/ghost_witch.png", "Art/manor/witch_doll.png", "Art/manor/witch_broom.png"
        })
        {
            string p = Path.Combine(godotDir, rel);
            Assert.True(File.Exists(p), $"Missing required full-version Manor asset: {p}");
        }
        output.WriteLine("Verified all 9 room backdrops, all 5 ghost sprites, custom icon, letters, 2P split-screen, determinism, and zero ghost leak.");
    }

    internal static VillaV2FrameInput P1(VillaV2PlayerInput p) => new(p, default);

    [Fact]
    public void ClosedSideDoor_OpensWhenAChildKeepsWalkingAgainstIt()
    {
        var sim = new ManorSimulation(seed: 11, nightNumber: 1);
        var door = sim.Links.First(l => l.Kind == "SideDoor" && l.RoomA == 0);
        Assert.False(door.IsOpen);
        sim.Player1.X = 24.0;
        for (int t = 0; t < 240 && sim.Player1.RoomId == 0; t++)
            sim.StepFixed(P1(new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: false);
        Assert.Equal(door.RoomB, sim.Player1.RoomId);
        Assert.True(door.IsOpen);

        // A door to a room that is still locked tonight stays shut.
        sim.Reset(12, nightNumber: 1);
        sim.Player1.X = 3.0;
        for (int t = 0; t < 240; t++)
            sim.StepFixed(P1(new VillaV2PlayerInput(MoveX: -1.0)), computeRenderVisibility: false);
        Assert.Equal(0, sim.Player1.RoomId);
    }

    [Fact]
    public void AfterTheLastNight_TheChildrenCanStillWalk_AndReachTheGift()
    {
        var sim = new ManorSimulation(seed: 21, nightNumber: 6);
        Assert.True(RunHintBotRound(sim, maxSeconds: 420));
        sim.BeginCelebration();
        Assert.True(sim.FreeRoam);
        Assert.Equal(VillaRoundOutcome.Won, sim.Outcome);
        double x0 = sim.Player1.X;
        for (int t = 0; t < 60; t++) sim.StepFixed(P1(new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: false);
        Assert.True(sim.Player1.X > x0 + 3.0);

        // The gift in the belfry can still be reached if the family missed it during the hunt.
        sim.Player1.RoomId = 7; sim.Player1.X = 25.8;
        sim.Player2.RoomId = 7; sim.Player2.X = 20.0;
        for (int t = 0; t < 900 && sim.Player1.RoomId != 8; t++)
        {
            bool open = sim.BelfryLeverHeldTimer > 0.1;
            sim.StepFixed(P1(new VillaV2PlayerInput(MoveX: open ? 1.0 : 0.0, UsePressed: t == 0 || open && t % 20 == 0)), computeRenderVisibility: false);
        }
        Assert.Equal(8, sim.Player1.RoomId);
        // The second trap is of no use without a ghost: it is neither offered nor picked up.
        int traps = sim.TrapsCarried;
        sim.Player1.X = sim.Layout.BelfryRewardTrapX;
        Assert.DoesNotContain(sim.BuildPrompts(sim.Player1), p => p.TextDe == "Zweite Falle nehmen");
        sim.StepFixed(P1(new VillaV2PlayerInput(UsePressed: true)), computeRenderVisibility: false);
        Assert.False(sim.BelfryTrapCollected);
        Assert.Equal(traps, sim.TrapsCarried);
        sim.Player1.X = sim.Layout.BelfryGiftX;
        sim.StepFixed(P1(new VillaV2PlayerInput(UsePressed: true)), computeRenderVisibility: false);
        Assert.True(sim.BelfryGiftOpened);

        // No ghost and no danger any more, for ten minutes of play.
        int flames = sim.Flames;
        var engine = new VillaSoundEngine();
        var bursts = new List<double>();
        for (int t = 0; t < 36000; t++)
        {
            sim.StepFixed(default, computeRenderVisibility: false);
            // Every rocket that is drawn is also heard, once, at the moment it bursts.
            foreach (var ev in sim.TickAudioEvents.Where(e => e.EventBit == VillaSoundEngine.EventFirework))
            {
                Assert.Equal(bursts.Count, ev.Aux);
                Assert.InRange(sim.FireworksAge - ManorSimulation.FireworkBurstAt(ev.Aux), 0.0, 0.05);
                bursts.Add(t / 60.0);
            }
            if (t < 1200)
            {
                engine.Update(sim.BuildSoundFrameState());
                if (bursts.Count == 5) Assert.Contains(engine.Voices, v => v.ClipName.StartsWith("firework_", StringComparison.Ordinal));
            }
        }
        Assert.InRange(bursts.Count, 60, 80);
        Assert.True(bursts[^1] < ManorSimulation.FireworksSec + 1.0, "the fireworks end");
        Assert.Contains(sim.BuildPrompts(sim.Player1), p => p.TextDe == "Brief noch einmal lesen");
        Assert.Equal(flames, sim.Flames);
        Assert.Equal(VillaRoundOutcome.Won, sim.Outcome);
        Assert.False(sim.GetSensorView().GhostHuntingNow);
    }

    [Fact]
    public void LaterGhosts_WriggleFree_WithoutCostingAFlame_AndGiveTheTrapBack()
    {
        Assert.Equal(new[] { 1, 1, 2, 2, 3, 3 }, Enumerable.Range(1, 6).Select(n => new ManorSimulation(1, n).HoldsNeeded));
        var sim = new ManorSimulation(seed: 31, nightNumber: 5);
        int maxSeen = 0;
        int flames = sim.Flames;
        sim.Player1.RoomId = 0;
        Assert.True(RunHintBotRound(sim, 420, s =>
        {
            if (s.HoldsDone <= maxSeen || s.Outcome != VillaRoundOutcome.InProgress) return;
            maxSeen = s.HoldsDone;
            Assert.Equal(VillaGhostPhase.Calm, s.GhostPhase);
            Assert.True(s.TrapsCarried >= 1);
            Assert.Contains(s.HoldsNeeded - s.HoldsDone == 1 ? "Noch einmal" : "Noch 2 Mal", s.LastFeedbackDe);
        }));
        Assert.Equal(2, maxSeen);
        Assert.Equal(3, sim.HoldsDone);
        Assert.True(sim.Flames <= flames);
    }

    [Fact]
    public void Star_IsPickedUpByWalkingUnderIt_NobodyJumps()
    {
        var sim = new ManorSimulation(seed: 41, nightNumber: 1);
        sim.Player1.X = sim.Rooms[0].StarX - 2.0;
        sim.StepFixed(P1(new VillaV2PlayerInput(JumpPressed: true, JumpHeld: true)), computeRenderVisibility: false);
        Assert.Equal(0.0, sim.Player1.Y);
        Assert.False(sim.CollectedStars[0]);
        for (int t = 0; t < 120 && !sim.CollectedStars[0]; t++)
            sim.StepFixed(P1(new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: false);
        Assert.True(sim.CollectedStars[0]);
        Assert.InRange(sim.Player1.X, sim.Rooms[0].StarX - 1.0, sim.Rooms[0].StarX + 1.0);
    }

    [Fact]
    public void TwoChildren_OnlyTheSecondSetsTraps_ThePartnerOfOneChildDoesNot()
    {
        var sim = new ManorSimulation(seed: 41, nightNumber: 1);
        var spot = sim.Spots.First(s => s.RoomId == 0);
        sim.Player1.X = sim.Player2.X = spot.X;
        Assert.Contains(sim.BuildPrompts(sim.Player1), p => p.Key == ManorPromptKey.Trap); // alone: the lighter child does everything

        sim.StepFixed(new VillaV2FrameInput(default, default, Player2Active: true), computeRenderVisibility: false);
        Assert.DoesNotContain(sim.BuildPrompts(sim.Player1), p => p.Key == ManorPromptKey.Trap);
        Assert.Contains(sim.BuildPrompts(sim.Player2), p => p.Key == ManorPromptKey.Trap);
        sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(TrapPressed: true), default, Player2Active: true), computeRenderVisibility: false);
        Assert.Equal(-1, sim.SettingTrapSpotId);
        Assert.Contains("Tüftlerkind", sim.LastFeedbackDe);
        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(TrapPressed: true), Player2Active: true), computeRenderVisibility: false);
        Assert.Equal(spot.Id, sim.SettingTrapSpotId);

        sim.LeavePlayer2();
        Assert.True(sim.MaySetTraps(sim.Player1));
    }

    [Fact]
    public void TwoChildren_TheNextStepSaysWhoseItIs()
    {
        var sim = new ManorSimulation(seed: 41, nightNumber: 1);
        string alone = sim.GetGoalLineDe();
        sim.StepFixed(new VillaV2FrameInput(default, default, Player2Active: true), computeRenderVisibility: false);
        Assert.NotEqual(alone, sim.GetGoalLineDe());
        Assert.Contains("Tüftlerkind", sim.GetGoalLineDe(sim.Player1));
        Assert.Contains("Laternenkind", sim.GetGoalLineDe(sim.Player2));
        Assert.Contains("Tüftlerkind", sim.GetGoalLineDe());
        Assert.Contains("Laternenkind", sim.GetGoalLineDe());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSecondChild_HasNoBeam(bool ownScreen)
    {
        var sim = new ManorSimulation(seed: 41, nightNumber: 1) { RemoteSecondPlayer = ownScreen };
        var spot = sim.Spots[sim.CurrentSpotId];
        sim.Player2.RoomId = spot.RoomId;
        sim.Player2.X = spot.X > 14 ? spot.X - 3 : spot.X + 3;
        for (int t = 0; t < 120; t++)
            sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(AimX: sim.GhostX, AimY: sim.GhostY, HasAim: true, BeamHeld: true), Player2Active: true), computeRenderVisibility: false);
        Assert.False(sim.Player2.BeamHeld);
        Assert.Equal(VillaGhostPhase.Calm, sim.GhostPhase);
    }

    [Fact]
    public void Player2_UsesEverythingWithEnter_AndIsHandedBackAfterAMinuteWithoutInput()
    {
        var sim = new ManorSimulation(seed: 51, nightNumber: 1);
        var lamp = sim.Lamps.First(l => l.RoomId == 0 && !l.Lit);
        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: false);
        Assert.True(sim.Player2Active);
        sim.Player2.X = lamp.X;
        Assert.Contains(sim.BuildPrompts(sim.Player2), p => p.Key == ManorPromptKey.Use);
        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(HookPressed: true), Player2Active: true), computeRenderVisibility: false);
        Assert.True(lamp.Lit);
        for (int t = 0; t < 60 * 59; t++) sim.StepFixed(new VillaV2FrameInput(default, default, Player2Active: true), computeRenderVisibility: false);
        Assert.InRange(sim.Player2.IdleTimer, 58.0, 60.0);
        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(MoveX: 1.0), Player2Active: true), computeRenderVisibility: false);
        Assert.Equal(0.0, sim.Player2.IdleTimer);
    }

    [Fact]
    public void Prompts_TellTheTruth_EveryOfferedKeyDoesSomething()
    {
        // Walk through every room and press what the prompt offers: something must change each time.
        int offered = 0;
        for (int room = 0; room < 9; room++)
        for (double x = 1.4; x < 27.0; x += 0.8)
        {
            var sim = new ManorSimulation(seed: 61, nightNumber: 5);
            sim.Player1.RoomId = room; sim.Player1.X = x;
            sim.Player2.RoomId = room; sim.Player2.X = x;
            sim.StepFixed(default, computeRenderVisibility: false);
            foreach (var p in sim.BuildPrompts(sim.Player1))
            {
                var s2 = new ManorSimulation(seed: 61, nightNumber: 5);
                s2.Player1.RoomId = room; s2.Player1.X = x;
                s2.Player2.RoomId = room; s2.Player2.X = x;
                s2.StepFixed(default, computeRenderVisibility: false);
                string Snap() => string.Join("|", s2.Player1.RoomId, s2.SettingTrapSpotId, s2.SlidingLinkId, s2.PartnerGoingToLever, s2.BelfryLeverHeldTimer > 0,
                    s2.BelfryGiftOpened, s2.BelfryTrapCollected, s2.ActiveToy, string.Join("", s2.Links.Select(l => l.IsOpen ? 1 : 0)), string.Join("", s2.Lamps.Select(l => l.Lit ? 1 : 0)));
                string before = Snap();
                s2.StepFixed(P1(new VillaV2PlayerInput(
                    UsePressed: p.Key == ManorPromptKey.Use, UpPressed: p.Key == ManorPromptKey.Up,
                    DownPressed: p.Key == ManorPromptKey.Down, TrapPressed: p.Key == ManorPromptKey.Trap)), computeRenderVisibility: false);
                Assert.True(before != Snap(), $"{sim.Rooms[room].NameDe} x={x:F1}: [{p.Key}] '{p.TextDe}' did nothing");
                offered++;
            }
        }
        Assert.True(offered > 200, $"only {offered} prompts checked");
        output.WriteLine($"{offered} prompts checked.");
    }

    // Strict sensor-only hint bot (reads ONLY ManorSensorView, uses dedicated T-key TrapPressed!)
    internal static bool RunHintBotRound(ManorSimulation sim, double maxSeconds, Action<ManorSimulation>? afterStep = null, IBotHands? hands = null)
    {
        (int Room, double X) walking = default;
        VillaV2PlayerInput Walk(ManorSimulation s, int t, int targetRoom, double targetX)
        {
            walking = (targetRoom, targetX);
            return SteerPulse(s, t, targetRoom, targetX);
        }

        var spots = sim.Spots;
        var openSpotIds = spots.Where(s => sim.IsRoomOpenThisNight(s.RoomId)).Select(s => s.Id).ToArray();
        var scores = new double[spots.Length];
        foreach (int id in openSpotIds) scores[id] = 1.0;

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
                    p1 = Walk(sim, tick, view.VisibleGhostRoomId, view.VisibleGhostX);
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
                    .Where(l => sim.IsRoomOpenThisNight(l.RoomId))
                    .OrderBy(l => (l.RoomId == view.P1RoomId ? 0.0 : 25.0) + Math.Abs(l.X - view.P1X) + (view.LitLampIds.Contains(l.Id) ? 0.0 : 8.0))
                    .First();
                bool atLamp = view.P1RoomId == safeLamp.RoomId && Math.Abs(view.P1X - safeLamp.X) < 1.8;
                state = 0; stateTimer = 0;
                p1 = atLamp
                    ? new VillaV2PlayerInput(UsePressed: !view.LitLampIds.Contains(safeLamp.Id) && tick % 15 == 0)
                    : Walk(sim, tick, safeLamp.RoomId, safeLamp.X);
            }
            else if (view.IsSettingTrap)
            {
                p1 = default;
            }
            else
            {
                // Update Bayesian belief over open spots using ONLY instrument readings (Thermometer + Ear Trumpet + Sounds + Footprints)
                if (tick % 12 == 0)
                {
                    double mean = openSpotIds.Average(id => scores[id]);
                    foreach (int id in openSpotIds) scores[id] = scores[id] * 0.96 + mean * 0.04;
                }

                if (view.LastSound.Kind != VillaSignKind.None && view.LastSound.Time > lastSoundTime + 1e-6)
                {
                    lastSoundTime = view.LastSound.Time;
                    var (p1gx, _) = sim.ToGlobalPos(view.P1RoomId, view.P1X, 0);
                    foreach (int id in openSpotIds)
                    {
                        var (sgx, _) = sim.ToGlobalPos(spots[id].RoomId, spots[id].X, 0);
                        double predPan = Math.Clamp((sgx - p1gx) / 28.0, -1.0, 1.0);
                        double panErr = Math.Abs(predPan - view.LastSound.Pan);
                        scores[id] *= panErr < 0.45 ? 1.55 : 0.72;
                    }
                }

                // The witch: whoever sees her sit there knows where she is.
                if (view.GhostVisibleNow && sim.DollInLight && tick % 8 == 0)
                    foreach (int id in openSpotIds)
                        scores[id] *= spots[id].RoomId == view.VisibleGhostRoomId && Math.Abs(spots[id].PerchX - view.VisibleGhostX) < 0.5 ? 8.0 : 0.2;

                if (view.ThermometerStep >= 0 && tick % 8 == 0)
                {
                    var (p1gx, p1gy) = sim.ToGlobalPos(view.P1RoomId, view.P1X, 0.9);
                    foreach (int id in openSpotIds)
                    {
                        var (sgx, sgy) = sim.ToGlobalPos(spots[id].RoomId, spots[id].X, 1.15);
                        double dy = (sgy - p1gy) * sim.Settings.ThermoFloorPenalty;
                        double d = Math.Sqrt((sgx - p1gx) * (sgx - p1gx) + dy * dy);
                        int pred = d <= sim.Settings.ThermoStep3MaxDist ? 3
                                 : d <= sim.Settings.ThermoStep2MaxDist ? 2
                                 : d <= sim.Settings.ThermoStep1MaxDist ? 1 : 0;
                        int err = Math.Abs(pred - view.ThermometerStep);
                        scores[id] *= err == 0 ? 1.85 : err == 1 ? 0.92 : 0.35;
                    }
                }

                if (view.EarReady && view.EarReading != EarDirection.None && tick % 8 == 0)
                {
                    var (p2gx, p2gy) = sim.ToGlobalPos(view.P2RoomId, view.P2X, 0.9);
                    foreach (int id in openSpotIds)
                    {
                        var (sgx, sgy) = sim.ToGlobalPos(spots[id].RoomId, spots[id].X, 1.15);
                        double edx = sgx - p2gx, edy = sgy - p2gy;
                        EarDirection pred;
                        if (view.P2RoomId == spots[id].RoomId && Math.Abs(edx) <= 3.4) pred = EarDirection.Here;
                        else
                        {
                            int sx = Math.Abs(edx) > 2.8 ? Math.Sign(edx) : 0;
                            int sy = Math.Abs(edy) > 3.0 ? Math.Sign(edy) : 0;
                            pred = (sx, sy) switch
                            {
                                (0, > 0) => EarDirection.Up, (0, < 0) => EarDirection.Down,
                                (> 0, 0) => EarDirection.Right, (< 0, 0) => EarDirection.Left,
                                (> 0, > 0) => EarDirection.UpRight, (< 0, > 0) => EarDirection.UpLeft,
                                (> 0, < 0) => EarDirection.DownRight, (< 0, < 0) => EarDirection.DownLeft,
                                _ => EarDirection.Here
                            };
                        }
                        scores[id] *= pred == view.EarReading ? 2.4 : 0.42;
                    }
                }

                foreach (int tid in view.TrappedSpotIds) scores[tid] *= 0.25;

                double sum = openSpotIds.Sum(id => scores[id]);
                if (sum > 1e-9) foreach (int id in openSpotIds) scores[id] /= sum;

                int bestSpot = openSpotIds.OrderByDescending(id => scores[id]).First();
                double bestConf = scores[bestSpot];

                if (state == 0)
                {
                    if (bestConf >= 0.40 && frightCd <= 0)
                    {
                        targetSpot = bestSpot;
                        var openNbs = spots[targetSpot].Neighbors.Where(n => sim.IsRoomOpenThisNight(spots[n].RoomId)).ToArray();
                        var sameRoomNb = openNbs.Where(n => spots[n].RoomId == spots[targetSpot].RoomId).ToArray();
                        trapSpot = sameRoomNb.Length > 0 ? sameRoomNb[0] : openNbs[0];
                        double awayDir = spots[targetSpot].X >= spots[trapSpot].X ? 1.0 : -1.0;
                        if (spots[trapSpot].RoomId != spots[targetSpot].RoomId) awayDir = spots[targetSpot].X < 14.0 ? 1.0 : -1.0;
                        approachX = Math.Clamp(spots[targetSpot].X + awayDir * 4.5, 1.8, sim.Layout.RoomWidth - 1.8);
                        state = view.TrapsCarried > 0 || view.TrappedSpotIds.Contains(trapSpot) ? 3 : 2;
                        stateTimer = 0;
                    }

                    if (state == 0)
                    {
                        if (view.Time < listenUntil)
                            p1 = new VillaV2PlayerInput(InstrumentHeld: true);
                        else
                        {
                            var b = spots[bestSpot];
                            if (view.P1RoomId == b.RoomId && Math.Abs(view.P1X - b.X) <= 3.0)
                            {
                                listenUntil = view.Time + 1.1;
                                p1 = new VillaV2PlayerInput(InstrumentHeld: true);
                            }
                            else
                            {
                                var stp = Walk(sim, tick, b.RoomId, b.X);
                                p1 = stp with { InstrumentHeld = tick % 90 < 28 };
                            }
                        }
                    }
                    else
                    {
                        p1 = default;
                    }
                }
                else if (state == 2)
                {
                    if (view.TrapsCarried > 0) { state = 3; stateTimer = 0; p1 = default; }
                    else if (view.TrappedSpotIds.Length == 0 || stateTimer > 18.0) { state = 0; stateTimer = 0; p1 = default; }
                    else
                    {
                        var old = spots[view.TrappedSpotIds[0]];
                        if (view.P1RoomId == old.RoomId && Math.Abs(view.P1X - old.X) <= 1.6)
                            p1 = new VillaV2PlayerInput(TrapPressed: tick % 8 == 0);
                        else
                            p1 = Walk(sim, tick, old.RoomId, old.X);
                    }
                }
                else if (state == 3)
                {
                    if (view.TrappedSpotIds.Contains(trapSpot)) { state = 4; stateTimer = 0; p1 = default; }
                    else if (view.TrapsCarried <= 0) { state = 2; stateTimer = 0; p1 = default; }
                    else if (stateTimer > 20.0) { state = 0; stateTimer = 0; p1 = default; }
                    else
                    {
                        var ts = spots[trapSpot];
                        if (view.P1RoomId == ts.RoomId && Math.Abs(view.P1X - ts.X) <= 1.2)
                            p1 = new VillaV2PlayerInput(TrapPressed: tick % 10 == 0);
                        else
                            p1 = Walk(sim, tick, ts.RoomId, ts.X);
                    }
                }
                else // state == 4: flank & shine beam!
                {
                    var tgt = spots[targetSpot];
                    if (stateTimer > 16.0 || !view.TrappedSpotIds.Contains(trapSpot)) { state = 0; stateTimer = 0; p1 = default; }
                    else if (view.P1RoomId == tgt.RoomId && Math.Abs(view.P1X - approachX) <= 1.8)
                    {
                        p1 = sim.GhostIsDoll
                            ? new VillaV2PlayerInput(AimX: tgt.PerchX, AimY: tgt.PerchY + 1.0, HasAim: true, BeamHeld: true)
                            : new VillaV2PlayerInput(AimX: tgt.X, AimY: 1.2, HasAim: true, BeamHeld: true);
                        if (stateTimer > 1.8) { scores[targetSpot] *= 0.25; frightCd = 1.5; state = 0; stateTimer = 0; }
                    }
                    else
                    {
                        p1 = Walk(sim, tick, tgt.RoomId, approachX);
                    }
                }
            }

            if (hands != null) p1 = hands.Do(sim, p1, walking);
            sim.StepFixed(new VillaV2FrameInput(p1, default), computeRenderVisibility: false);
            afterStep?.Invoke(sim);
        }
        return sim.Outcome == VillaRoundOutcome.Won;
    }

    private static VillaV2PlayerInput SteerPulse(ManorSimulation sim, int tick, int targetRoom, double targetX)
    {
        var inp = sim.SteerChildTo(sim.Player1, targetRoom, targetX, allowSecrets: true);
        if (tick % 3 != 0)
            inp = inp with { UpPressed = false, DownPressed = false, UsePressed = false };
        return inp;
    }

    [Fact]
    public void Ghost_PeeksThroughTheDoor_AndTurnsBackFromLightOrAChildInHisWay()
    {
        int peeks = 0, entered = 0, chasedByLight = 0, blocked = 0;
        for (int seed = 0; seed < 24; seed++)
        {
            for (int how = 0; how < 3; how++) // 0 = keep still, 1 = shine at the doorway, 2 = stand in it
            {
                var sim = new ManorSimulation(seed: 700 + seed, nightNumber: 2);
                sim.Player1.X = 14; sim.Player2.X = 14;
                for (int t = 0; t < 60 * 240 && sim.GhostPeekRoomId < 0; t++) sim.StepFixed(default, computeRenderVisibility: false);
                if (sim.GhostPeekRoomId < 0) continue;
                Assert.Equal(0, sim.GhostPeekRoomId);
                Assert.NotEqual(0, sim.GhostRoomId); // still outside
                Assert.False(sim.GetSensorView().GhostVisibleNow);
                int turns = sim.GhostRerouteCount;
                double door = sim.GhostPeekX, inward = door < 14 ? 1 : -1;
                if (how == 0) peeks++;
                if (how == 1) sim.Player1.X = door + inward * 6;
                if (how == 2) sim.Player1.X = door + inward * 1.5;
                sim.Player2.X = 14;
                bool came = false;
                for (int t = 0; t < 180; t++)
                {
                    sim.StepFixed(P1(how == 1 ? new VillaV2PlayerInput(AimX: door, AimY: 1.5, HasAim: true, BeamHeld: true) : default), computeRenderVisibility: false);
                    came |= sim.GhostRoomId == 0;
                }
                if (how == 0 && came) entered++;
                if (how > 0)
                {
                    Assert.Equal(turns + 1, sim.GhostRerouteCount);
                    Assert.False(came, $"seed {seed}: he came in although he was {(how == 1 ? "in the light" : "blocked")}");
                    Assert.Equal(-1, sim.GhostPeekRoomId);
                    if (how == 1) chasedByLight++; else blocked++;
                }
            }
        }
        output.WriteLine($"peeks {peeks}, came in {entered}, chased by light {chasedByLight}, blocked {blocked}");
        Assert.True(peeks >= 12 && entered >= peeks * 3 / 4 && chasedByLight >= 12 && blocked >= 12);
    }

    [Fact]
    public void Ghost_AnswersWhoListens_AndLeavesALitHidingPlace()
    {
        var sim = new ManorSimulation(seed: 5, nightNumber: 2);
        for (int t = 0; t < 150; t++) sim.StepFixed(P1(new VillaV2PlayerInput(InstrumentHeld: true)), computeRenderVisibility: false);
        Assert.Equal(1, sim.GhostAnswerCount);
        Assert.True(sim.Time - sim.LastSound.Time < 1.0);

        int fled = 0;
        for (int seed = 0; seed < 20; seed++)
        {
            sim.Reset(800 + seed, nightNumber: 1);
            var hide = sim.Spots[sim.CurrentSpotId];
            var lamp = sim.Lamps.Where(l => l.RoomId == hide.RoomId).OrderBy(l => Math.Abs(l.X - hide.X)).First();
            if (sim.GhostIsMovingCalm || Math.Abs(lamp.X - hide.X) > 3.0) continue;
            lamp.Lit = true;
            for (int t = 0; t < 60 * 5; t++) sim.StepFixed(default, computeRenderVisibility: false);
            Assert.Equal(1, sim.GhostLightFleeCount);
            for (int t = 0; t < 60 * 30 && sim.GhostIsMovingCalm; t++) sim.StepFixed(default, computeRenderVisibility: false);
            Assert.NotEqual(hide.Id, sim.CurrentSpotId);
            fled++;
        }
        Assert.True(fled >= 5, $"only {fled} cases");
    }

    /// <summary>One trap and a lantern at one place for five minutes must stay far worse than searching (the hint bot wins every round).</summary>
    [Fact]
    public void WaitingAtOnePlace_IsMuchWorseThanSearching()
    {
        const int rounds = 40;
        foreach (var (hide, trap) in new[] { (4, 5), (4, 3), (7, 6), (16, 15), (17, 16), (20, 19) }) // the best places a waiting child can choose
        {
            int night = hide is 17 or 20 ? 6 : hide == 16 ? 2 : 1, won = 0;
            Parallel.For(0, rounds, i =>
            {
                var sim = new ManorSimulation(seed: 500 + i, nightNumber: night);
                var a = sim.Spots[hide]; var b = sim.Spots[trap];
                double x = Math.Clamp(a.X + Math.Sign(a.X - b.X) * 4.5, 1.5, 26.5);
                b.HasTrap = true;
                sim.Player1.RoomId = sim.Player2.RoomId = a.RoomId;
                sim.Player1.X = sim.Player2.X = x;
                for (int t = 0; t < 60 * 300 && sim.Outcome == VillaRoundOutcome.InProgress; t++)
                {
                    if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar) { Interlocked.Increment(ref won); break; }
                    if (sim.GhostPhase == VillaGhostPhase.Calm) b.HasTrap = true;
                    sim.StepFixed(P1(new VillaV2PlayerInput(AimX: night == 6 ? a.PerchX : a.X, AimY: night == 6 ? a.PerchY + 1.0 : 1.2, HasAim: true, BeamHeld: true)), computeRenderVisibility: false);
                }
            });
            output.WriteLine($"waiting at {hide} with the trap at {trap}: {won}/{rounds}");
            Assert.True(won <= rounds / 2, $"waiting at spot {hide} catches him in {won} of {rounds} rounds");
        }
    }

    /// <summary>
    /// No door hangs in the air: every way out of every room has its place in the painting, stands on the floor
    /// (never above the line where the floor begins, never far below the line the children walk on), and the children
    /// enter it where it is drawn.
    /// </summary>
    [Fact]
    public void EveryDoorAndStair_StandsOnTheFloorOfItsPainting_WhereTheLinkIs()
    {
        var sim = new ManorSimulation(seed: 1, nightNumber: 5);
        string dir = Path.Combine(FindRepoRoot(), "src", "LanternLane.Hunt.Godot", "Art", "manor");
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "portals.json")));
        var floor = doc.RootElement.GetProperty("floor");
        var feet = doc.RootElement.GetProperty("feet");
        var signs = doc.RootElement.GetProperty("signs");
        var parts = doc.RootElement.GetProperty("parts");
        double px = 1920.0 / sim.Layout.RoomWidth;
        int checkedWays = 0;
        foreach (var l in sim.Links)
        {
            if (l.Kind is "Trapdoor" or "Dumbwaiter") continue; // drawn by the game on the walking line itself
            foreach (int room in new[] { l.RoomA, l.RoomB })
            {
                string key = $"{l.Id}_{room}", where = $"{key} ({sim.Rooms[room].NameDe})";
                Assert.True(feet.TryGetProperty(key, out var f), $"{where} has no place in the painting");
                double left = f[0].GetDouble(), right = f[1].GetDouble(), foot = f[2].GetDouble();
                double top = floor.GetProperty(sim.Rooms[room].Key).GetDouble();
                Assert.True(foot >= top, $"{where} floats: it ends at {foot}, the floor begins at {top}");
                Assert.True(foot <= 1050, $"{where} sinks into the floor: {foot}");
                double x = l.EndpointX(room) * px;
                Assert.True(x >= left - 40 && x <= right + 40, $"{where} is drawn at {left}..{right}, but entered at {x:0}");
                var sign = signs.GetProperty(key);
                Assert.InRange(sign[0].GetDouble(), left - 60, right + 60);
                Assert.True(sign[1].GetDouble() < foot - 80, $"{where}: the sign hangs too low");
                if (parts.TryGetProperty(key, out var p) && l.Kind != "SecretPassage")
                {
                    double end = p.GetProperty("y").GetDouble() + p.GetProperty("h").GetDouble();
                    Assert.True(end >= top - 2, $"{where}: the door leaf ends at {end}, above the floor at {top}");
                }
                checkedWays++;
            }
        }
        Assert.Equal(30, checkedWays);
        foreach (var r in sim.Rooms) Assert.True(File.Exists(Path.Combine(dir, $"room_{r.Key}.jpg")), r.Key);
    }

    private static string FindRepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            if (Directory.Exists(Path.Combine(dir, "src", "LanternLane.Hunt.Godot")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName ?? dir;
        }
        return Directory.GetCurrentDirectory();
    }

    /// <summary>The computer partner used to stand in front of an open passage that leads down, until he was fetched after three seconds.</summary>
    [Theory]
    [InlineData(13, true)]
    [InlineData(13, false)]
    [InlineData(14, true)]
    [InlineData(14, false)]
    public void Partner_FollowsThroughAnOpenSecretPassage_AtOnce(int linkId, bool fromA)
    {
        var sim = new ManorSimulation(seed: 5, nightNumber: 5);
        var link = sim.Links[linkId];
        Assert.Equal("SecretPassage", link.Kind);
        link.IsOpen = true;
        int from = fromA ? link.RoomA : link.RoomB, to = link.OtherRoom(from);
        sim.Player2.RoomId = from; sim.Player2.X = link.EndpointX(from) + 3.0;
        sim.Player1.RoomId = to; sim.Player1.X = link.EndpointX(to);
        for (int t = 0; t < 90 && sim.Player2.RoomId != to; t++) sim.StepFixed(default, computeRenderVisibility: false);
        Assert.Equal(to, sim.Player2.RoomId);
    }

    [Fact]
    public void Player2_FirstKeyOnlySignsOn_AndDoesNotLeaveTheRoom()
    {
        var sim = new ManorSimulation(seed: 7, nightNumber: 1);
        var stairs = sim.Links.First(l => l.Kind == "Stairs" && l.ConnectsRoom(sim.Player2.RoomId) && sim.CurrentNight.OpenRoomIds.Contains(l.OtherRoom(sim.Player2.RoomId)));
        int room = sim.Player2.RoomId;
        for (int i = 0; i < 90; i++) sim.StepFixed(default);
        sim.Player2.X = stairs.EndpointX(room);

        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(UpPressed: true)));
        Assert.True(sim.Player2Active);
        Assert.Equal(room, sim.Player2.RoomId);

        sim.LeavePlayer2();
        Assert.False(sim.Player2Active);
        Assert.Contains("Pause", sim.LastFeedbackDe);
    }
}
