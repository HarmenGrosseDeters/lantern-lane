using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>Unattended modes: smoke test for the Windows build, pictures of every screen, two-minute recording.</summary>
public sealed partial class ManorGameRoot
{
    // -------------------------------------------------------------------------
    // Headless Smoke Test, 9-Room Capture Suite & 2-Minute With-Sound Recording
    // -------------------------------------------------------------------------

    private void RunSmokeTest()
    {
        for (int i = 0; i < 400 && !exterior.EnteredVilla; i++)
        {
            exterior.StepFixed(new VillaV2FrameInput(
                new VillaV2PlayerInput(MoveX: exterior.NearDoor ? 0.0 : 1.0, UsePressed: exterior.NearDoor && !exterior.EnteringDoor),
                default));
            UpdateMusicTrack();
            audio.StepSimulationAudio(exterior.BuildSoundFrameState());
        }

        // Verify all 5 nights construct cleanly and 2P split-screen activates
        bool nightsOk = true;
        for (int n = 1; n <= 5; n++)
        {
            sim.Reset(currentSeed + n, nightNumber: n);
            if (sim.CurrentNight.NightNumber != n) nightsOk = false;
        }
        sim.Reset(currentSeed, nightNumber: 5);

        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: false);
        for (int i = 0; i < 240 && !sim.IsSplitScreen; i++)
        {
            var p2In = sim.SteerChildTo(sim.Player2, 2, 12.0, allowSecrets: false);
            if (i % 2 == 1) p2In = p2In with { UpPressed = false, DownPressed = false, UsePressed = false };
            sim.StepFixed(new VillaV2FrameInput(default, p2In), computeRenderVisibility: false);
            audio.StepSimulationAudio(sim.BuildSoundFrameState());
        }
        bool splitOk = sim.IsSplitScreen;
        sim.LeavePlayer2();

        // Verify save round-trip
        var testSave = new ManorSaveData();
        testSave.MarkNightCompleted(1, 5);
        testSave.MarkStarCollected(0, 9);
        var rt = ManorSaveData.FromJson(testSave.ToJson());
        bool saveOk = rt.HighestUnlockedNight == 2 && rt.IsNightCompleted(1) && rt.CollectedStarRooms.Contains(0);

        double stepSum = 0;
        for (int i = 0; i < 30; i++)
        {
            sim.StepFixed(new VillaV2FrameInput(
                new VillaV2PlayerInput(MoveX: 1.0, AimX: 18.0, AimY: 2.0, HasAim: true, BeamHeld: true, InstrumentHeld: true),
                default));
            audio.StepSimulationAudio(sim.BuildSoundFrameState());
            stepSum += sim.LastStepMs;
        }

        string msg = $"SMOKE_OK manor rooms={sim.Rooms.Length} spots={sim.Spots.Length} links={sim.Links.Length} nights={sim.Layout.Nights.Length} nightsOk={(nightsOk ? 1 : 0)} loadedClips={audio.LoadedClips} manorClips={audio.LoadedManorClips} maxVoices={VillaSoundEngine.MaxVoices} loadedArt={art.LoadedCount} exteriorArtLoaded={(exteriorRenderer.BackdropLoaded ? 1 : 0)} exteriorEntered={(exterior.EnteredVilla ? 1 : 0)} splitScreen={(splitOk ? 1 : 0)} saveOk={(saveOk ? 1 : 0)} avgStepMs={stepSum / 30.0:F3}";
        Console.WriteLine(msg);
        if (!string.IsNullOrEmpty(smokeOutputPath))
            File.WriteAllText(smokeOutputPath, msg + System.Environment.NewLine);
        exitPending = true;
        GetTree().Quit(0);
    }

    // -------------------------------------------------------------------------
    // Pictures of every screen (--capture-manor=<dir>)
    // -------------------------------------------------------------------------

    private List<(string File, Action Setup)>? shots;
    private int shotWait;

    private void StepCaptureMode()
    {
        if (shots == null)
        {
            Directory.CreateDirectory(captureDir!);
            shots = BuildShots();
        }
        // The light map is one frame behind and the camera needs a moment to settle, so every picture gets some frames.
        const int settle = 5;
        if (shotWait == 0)
        {
            if (capturePhase == shots.Count)
            {
                File.WriteAllLines(Path.Combine(captureDir!, "capture_log.txt"), captureLog);
                Console.WriteLine("CAPTURE_MANOR_OK");
                exitPending = true;
                GetTree().Quit(0);
                return;
            }
            shots[capturePhase].Setup();
        }
        uiTime += 0.1;
        RedrawAll(0.1);
        if (shotWait++ < settle) return;
        shotWait = 0;
        string file = shots[capturePhase++].File;
        GetViewport().GetTexture().GetImage().SaveJpg(Path.Combine(captureDir!, file), 0.94f);
        captureLog.Add($"saved {file} roomP1={sim.Player1.RoomId} split={sim.IsSplitScreen} art={art.LoadedCount}+{art.ExtraCount}");
    }

    private List<(string, Action)> BuildShots()
    {
        var list = new List<(string, Action)>
        {
            ("00_title.jpg", () => { }),
            ("01_letter.jpg", () => { showTitle = false; showGreetingLetter = true; }),
            ("02_outside.jpg", () =>
            {
                showGreetingLetter = false;
                for (int i = 0; i < 130; i++) exterior.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: 1.0, AimX: 14, AimY: 3, HasAim: true), default));
            }),
            ("03_night_card.jpg", () => { NewNight(1); nightCardAge = 1.5; }),
            ("04_help.jpg", () => { nightCardAge = 99; showHelp = true; }),
            ("05_first_minute_dark.jpg", () => { showHelp = false; Step(30, new VillaV2PlayerInput(AimX: 14, AimY: 1.6, HasAim: true)); }),
        };
        // Every room twice: dark on arrival, then with lamps, beam and a second look at the props.
        var spots = new (int Room, double P1, double P2, double Aim)[] { (0, 16, 12, 24), (1, 14, 11.5, 22), (2, 12.4, 15, 4), (3, 14, 17, 6), (4, 12, 9.4, 21), (5, 16, 19.5, 8), (6, 12.6, 15.4, 5), (7, 11.4, 8.6, 20), (8, 12.6, 9.2, 19) };
        foreach (var q in spots)
        {
            list.Add(($"1{q.Room}_room_dark.jpg", () => { NewNight(5); Put(q.Room, q.P1, q.P2); Step(40, new VillaV2PlayerInput(AimX: q.Aim, AimY: 1.6, HasAim: true)); }));
            list.Add(($"1{q.Room}_room_lit.jpg", () =>
            {
                foreach (var l in sim.Lamps) if (l.RoomId == q.Room) l.Lit = true;
                foreach (var l in sim.Links) if (l.Kind is not "BelfryGate") { l.IsOpen = true; l.DoorAnim = 1; l.SlideFraction = 1; }
                Step(12, new VillaV2PlayerInput(AimX: q.Aim, AimY: 2.4, HasAim: true, BeamHeld: true));
            }));
        }
        list.AddRange(
        [
            ("20_instruments.jpg", () => { NewNight(1); var g = sim.Spots[sim.CurrentSpotId]; Put(g.RoomId, g.X > 14 ? g.X - 3 : g.X + 3, g.X > 14 ? g.X - 6 : g.X + 6); Step(45, new VillaV2PlayerInput(AimX: g.X, AimY: 1.5, HasAim: true, InstrumentHeld: true)); }),
            ("21_trap_set.jpg", () => { SetTrapNextToGhost(); Step(4, new VillaV2PlayerInput(AimX: sim.GhostX, AimY: 1.5, HasAim: true)); }),
            ("22_fleeing.jpg", () => { for (int i = 0; i < 200 && sim.GhostPhase == VillaGhostPhase.Calm; i++) Step(1, Beam()); Step(9, Beam()); }),
            ("23_tug.jpg", () => { for (int i = 0; i < 900 && !(sim.TugEngaged && sim.TugProgressSec > 2.4 && sim.TugLungeState == 2); i++) Step(1, Tug()); }),
            ("24_caught.jpg", () => { for (int i = 0; i < 1800 && sim.Outcome == VillaRoundOutcome.InProgress; i++) Step(1, Tug()); outcomeAge = 0.5; }),
            ("25_victory.jpg", () => { CheckSaveProgressTriggers(); outcomeAge = 9; }),
            ("26_missed_ghost_angry.jpg", () => { NewNight(1); var g = sim.Spots[sim.CurrentSpotId]; Put(g.RoomId, g.X + (g.X > 14 ? -4 : 4), g.X + (g.X > 14 ? -7 : 7)); for (int i = 0; i < 2400 && sim.GhostPhase != VillaGhostPhase.Hunting; i++) Step(1, new VillaV2PlayerInput(MoveX: sim.Player1.RoomId == sim.GhostRoomId ? 0 : 0, AimX: sim.GhostX, AimY: 1.3, HasAim: true, BeamHeld: true)); Step(20, default); }),
            ("27_loss.jpg", () => { for (int i = 0; i < 60 * 900 && sim.Outcome == VillaRoundOutcome.InProgress; i++) Step(1, new VillaV2PlayerInput(AimX: sim.GhostX, AimY: 1.3, HasAim: true, BeamHeld: i % 90 < 45)); outcomeAge = 9; }),
            ("28_ghost_peeks.jpg", () => { NewNight(2); Put(0, 12.5, 15); for (int i = 0; i < 60 * 600 && sim.GhostPeekRoomId != 0; i++) Step(1, default); Step(24, default); }),
            ("30_two_players_split.jpg", () => { NewNight(5); Step2(1, 1.0); Put(0, 13, 9); sim.Player2.RoomId = 4; sim.Player2.X = 14; Step2(6, -1.0, new VillaV2PlayerInput(AimX: 21, AimY: 2.2, HasAim: true, BeamHeld: true)); }),
            ("31_two_players_together.jpg", () => { Put(0, 17, 13); Step2(8, -1.0, new VillaV2PlayerInput(MoveX: -1, AimX: 4, AimY: 1.6, HasAim: true)); }),
            ("29_two_players_tug.jpg", () =>
            {
                NewNight(1); SetTrapNextToGhost();
                sim.Player2.RoomId = sim.GhostRoomId == 0 ? 1 : 0; sim.Player2.X = 9;
                for (int i = 0; i < 900 && !(sim.TugEngaged && sim.TugProgressSec > 1.6); i++)
                    sim.StepFixed(new VillaV2FrameInput(sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar ? Tug() : Beam(), default, Player2Active: true), computeRenderVisibility: false);
            }),
            ("32_map.jpg", () => { sim.LeavePlayer2(); for (int r = 0; r < 7; r++) sim.VisitedRooms[r] = true; foreach (var l in sim.Links) if (l.Kind is "SecretPassage" or "Trapdoor") l.IsOpen = true; showMap = true; }),
            ("33_album_empty.jpg", () => { showMap = false; saveData = new ManorSaveData(); saveData.MarkNightCompleted(1, 5); showAlbum = true; }),
            ("34_pause.jpg", () => { showAlbum = false; SetPaused(true); }),
            ("35_quit_question.jpg", () => { pauseMainBox.Visible = false; quitConfirmBox.Visible = true; }),
            ("40_gift_letter.jpg", () => { SetPaused(false); NewNight(5); Put(8, 15.4, 12); sim.GiftLetterRequested = true; }),
            ("44_gift_opened.jpg", () =>
            {
                Put(8, sim.Layout.BelfryGiftX - 1.0, 12);
                Step(1, new VillaV2PlayerInput(UsePressed: true));
                sim.GiftLetterRequested = false;
                Step(60 * 6 + 46, new VillaV2PlayerInput(AimX: 26, AimY: 5, HasAim: true));
            }),
            ("41_finale_page.jpg", () => { sim.GiftLetterRequested = false; for (int n = 1; n <= 5; n++) saveData.MarkNightCompleted(n, 5); for (int r = 0; r < 9; r++) saveData.MarkStarCollected(r, 9); sim.ApplySaveData(saveData); CatchForPicture(); outcomeAge = 9; }),
            ("42_party.jpg", () => { victoryOverlayDismissed = true; sim.BeginCelebration(); Step(60, new VillaV2PlayerInput(AimX: 10, AimY: 3, HasAim: true)); }),
            ("43_album_full.jpg", () => { showAlbum = true; }),
        ]);
        return list;

        void NewNight(int n)
        {
            StartNight(n, keepHints: false, goToExterior: false);
            nightCardAge = 99;
            sim.Player1.RoomFadeTimer = 0;
        }
        void Put(int room, double x1, double x2)
        {
            foreach (var (h, x) in new[] { (sim.Player1, x1), (sim.Player2, x2) })
            {
                h.RoomId = h.PrevRoomId = room; h.X = h.PrevX = Math.Clamp(x, 1.5, 26.5); h.Y = h.PrevY = 0; h.Vx = 0; h.RoomFadeTimer = 0;
            }
            sim.VisitedRooms[room] = true;
        }
        void Step(int n, VillaV2PlayerInput p1) { for (int i = 0; i < n; i++) sim.StepFixed(new VillaV2FrameInput(p1, default), computeRenderVisibility: false); }
        void Step2(int n, double p2, VillaV2PlayerInput p1 = default) { for (int i = 0; i < n; i++) sim.StepFixed(new VillaV2FrameInput(p1, new VillaV2PlayerInput(MoveX: p2), Player2Active: true), computeRenderVisibility: false); }
        void SetTrapNextToGhost()
        {
            var g = sim.Spots[sim.CurrentSpotId];
            var trap = sim.Spots[g.Neighbors.First(n => sim.Spots[n].RoomId == g.RoomId)];
            trap.HasTrap = true;
            double away = g.X >= trap.X ? 1 : -1;
            Put(g.RoomId, g.X + away * 4.4, g.X + away * 6.4);
        }
        VillaV2PlayerInput Beam() => new(AimX: sim.Spots[sim.CurrentSpotId].X, AimY: 1.3, HasAim: true, BeamHeld: true);
        VillaV2PlayerInput Tug()
        {
            if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar && sim.Player1.RoomId != sim.GhostRoomId) sim.Player1.RoomId = sim.GhostRoomId;
            return new VillaV2PlayerInput(MoveX: sim.TugLungeState == 2 ? -sim.TugLungeDir : 0, AimX: sim.GhostX, AimY: sim.GhostY, HasAim: true, BeamHeld: true);
        }
        void CatchForPicture()
        {
            for (int round = 0; round < 12 && sim.Outcome == VillaRoundOutcome.InProgress; round++)
            {
                foreach (var s in sim.Spots) s.HasTrap = false;
                SetTrapNextToGhost();
                for (int i = 0; i < 1500 && sim.Outcome == VillaRoundOutcome.InProgress; i++)
                    Step(1, sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar ? Tug() : Beam());
            }
        }
    }

    // -------------------------------------------------------------------------
    // Offline recording with sound (--record-manor=<dir> [--record-seconds=120] [--record-two-players])
    // Pictures @ 20 fps (3 sim ticks per video frame) + exact 44100 Hz stereo WAV!
    // -------------------------------------------------------------------------

    private int recordSeconds = 120;
    private bool recordFinale;
    private bool recordTwoPlayers;
    private double recordFinaleSec, recordLetterSec;

    private void StepRecordMode()
    {
        const int videoFps = 20;
        const int ticksPerFrame = 3; // 60 Hz sim / 20 fps video
        const int samplesPerTick = VillaSoundMixer.SampleRate / 60; // 735 stereo samples/tick

        if (recordFrame == 0)
        {
            Directory.CreateDirectory(recordDir!);
            Directory.CreateDirectory(Path.Combine(recordDir!, "frames"));
            recordTotalFrames = recordSeconds * videoFps;

            string wavPath = Path.Combine(recordDir!, "audio.wav");
            recordWavStream = new FileStream(wavPath, FileMode.Create, System.IO.FileAccess.Write);
            recordWavWriter = new BinaryWriter(recordWavStream);
            WriteWavHeader(recordWavWriter, 0);

            inExterior = true;
            showGreetingLetter = true;
            showMap = false;
            showAlbum = false;
            exterior.Reset(4012);
            sim.Reset(4012, nightNumber: currentNightNumber);
            audio.ResetAudio(4012);
            audio.Engine.MasterVolume = 0.95;
            audio.Engine.GhostVolume = 1.0;
            audio.Engine.RoomVolume = 0.80;
            audio.Engine.MusicVolume = 0.70;
            UpdateMusicTrack();
            showTitle = false;
            recordFrame = 1;
            return;
        }

        // Save the frame rendered on the previous Godot tick
        int saveIdx = recordFrame - 1;
        if (saveIdx >= 1 && saveIdx <= recordTotalFrames)
        {
            using var tex = GetViewport().GetTexture();
            using var img = tex.GetImage();
            img.Resize(1280, 720, Image.Interpolation.Bilinear);
            img.SaveJpg(Path.Combine(recordDir!, "frames", $"f_{saveIdx:D5}.jpg"), 0.86f);
        }

        if (saveIdx >= recordTotalFrames)
        {
            // Finalize WAV header & exit cleanly
            if (recordWavWriter != null && recordWavStream != null)
            {
                recordWavStream.Seek(0, SeekOrigin.Begin);
                WriteWavHeader(recordWavWriter, (int)(recordAudioSamplesWritten * 4));
                recordWavWriter.Dispose();
                recordWavStream.Dispose();
            }
            Console.WriteLine($"RECORD_MANOR_OK frames={recordTotalFrames} fps={videoFps} samples={recordAudioSamplesWritten}");
            exitPending = true;
            GetTree().Quit(0);
            return;
        }

        double sec = (recordFrame - 1) / (double)videoFps;
        for (int t = 0; t < ticksPerFrame; t++)
        {
            double tSec = sec + t / 60.0;
            StepRecordScriptTick(tSec);
            audio.MixFramesOffline(recordMixBuf.AsSpan(0, samplesPerTick * 2), samplesPerTick);
            WritePcm16(recordWavWriter!, recordMixBuf, samplesPerTick);
            recordAudioSamplesWritten += samplesPerTick;
        }
        if (!inExterior) sim.RecomputeVisibility();
        recordFrame++;
    }

    private void StepRecordScriptTick(double tSec)
    {
        // Act 1 (0..12 s): Snowy forest villa exterior + greeting letter -> walk to door & enter!
        if (inExterior)
        {
            if (tSec >= 4.0) showGreetingLetter = false;
            VillaV2FrameInput extIn = default;
            if (!showGreetingLetter)
                extIn = new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: exterior.NearDoor ? 0.0 : 1.0, UsePressed: exterior.NearDoor && !exterior.EnteringDoor), default);
            exterior.StepFixed(extIn);
            UpdateMusicTrack();
            audio.StepSimulationAudio(exterior.BuildSoundFrameState());
            if (exterior.EnteredVilla)
            {
                inExterior = false;
                sim.Player1.RoomFadeTimer = 0.35;
                sim.RecomputeVisibility();
            }
            return;
        }

        if (sim.Outcome == VillaRoundOutcome.Won)
        {
            // The end page stays a few seconds, then the next night begins; the last fifteen seconds show the party.
            outcomeAge += 1.0 / 60.0;
            if (outcomeAge > 7.5 && !recordFinale)
            {
                if (currentNightNumber < sim.Layout.Nights.Length && tSec < recordSeconds - 15.0) StartNight(currentNightNumber + 1, keepHints: false, goToExterior: false);
                else
                {
                    recordFinale = true;
                    for (int n = 1; n <= 5; n++) saveData.MarkNightCompleted(n, 5);
                    sim.ApplySaveData(saveData);
                    currentNightNumber = sim.Layout.Nights.Length;
                    victoryOverlayDismissed = true;
                    sim.BeginCelebration();
                }
            }
            sim.StepFixed(recordFinale ? WalkToGift() : default, computeRenderVisibility: false);
            CheckSaveProgressTriggers();
            UpdateMusicTrack();
            audio.StepSimulationAudio(sim.BuildSoundFrameState());
            return;
        }

        // Act 2 (12..34 s): Explore rooms, listen with Thermometer & Ear Trumpet, glance at Tab map (24..28 s)
        nightCardAge += 1.0 / 60.0;
        showMap = tSec >= 24.0 && tSec < 28.0;

        VillaV2FrameInput input = default;
        var gs = sim.Spots[sim.CurrentSpotId];

        if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar)
        {
            // Act 4: Catch the ghost with the glowing Rope of Light!
            if (sim.Player1.RoomId != sim.GhostRoomId)
            {
                var p1 = sim.SteerChildTo(sim.Player1, sim.GhostRoomId, sim.GhostX, allowSecrets: true);
                input = new VillaV2FrameInput(p1, default);
            }
            else
            {
                double move = sim.TugLungeState >= 1 ? -sim.TugLungeDir : 0.0;
                input = new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: move, AimX: sim.GhostX, AimY: sim.GhostY, HasAim: true, BeamHeld: true), default);
            }
        }
        else if (tSec < 36.0)
        {
            // Patrol Eingangshalle -> Küche -> Galerie while listening with Right-Click!
            int targetRoom = tSec < 18.0 ? 0 : tSec < 29.0 ? 1 : 2;
            double targetX = tSec < 18.0 ? 16.0 : tSec < 29.0 ? 13.0 : 14.0;
            bool listen = (tSec >= 15.0 && tSec < 18.0) || (tSec >= 20.5 && tSec < 23.5) || (tSec >= 31.5 && tSec < 35.0);
            if (listen)
                input = new VillaV2FrameInput(new VillaV2PlayerInput(InstrumentHeld: true, AimX: sim.Player1.X + 6.0, AimY: 2.2, HasAim: true), default);
            else
                input = new VillaV2FrameInput(sim.SteerChildTo(sim.Player1, targetRoom, targetX, allowSecrets: true), default);
        }
        else
        {
            // Act 3 (36..95 s): Real hunt — locate ghost room, place trap with [T] at neighbor spot, flank & scare!
            int trapSpotId = gs.Neighbors.FirstOrDefault(n => sim.Spots[n].RoomId == gs.RoomId);
            if (trapSpotId == 0 && !gs.Neighbors.Contains(0)) trapSpotId = gs.Neighbors[0];
            var trapSpot = sim.Spots[trapSpotId];

            if (!trapSpot.HasTrap && sim.TrapsCarried > 0)
            {
                if (sim.Player1.RoomId != trapSpot.RoomId || Math.Abs(sim.Player1.X - trapSpot.X) > 1.3)
                {
                    var p1 = sim.SteerChildTo(sim.Player1, trapSpot.RoomId, trapSpot.X, allowSecrets: true);
                    input = new VillaV2FrameInput(p1, default);
                }
                else
                {
                    // Place trap using dedicated [T] key!
                    input = new VillaV2FrameInput(new VillaV2PlayerInput(TrapPressed: sim.SettingTrapSpotId < 0), default);
                }
            }
            else if (trapSpot.HasTrap)
            {
                // Move to the OPPOSITE side of the ghost spot so it flees straight into the trap!
                double awayDir = gs.X >= trapSpot.X ? 1.0 : -1.0;
                double flankX = Math.Clamp(gs.X + awayDir * 4.5, 2.0, 26.0);
                if (sim.Player1.RoomId != gs.RoomId || Math.Abs(sim.Player1.X - flankX) > 1.6)
                {
                    var p1 = sim.SteerChildTo(sim.Player1, gs.RoomId, flankX, allowSecrets: true);
                    input = new VillaV2FrameInput(p1, default);
                }
                else
                {
                    input = new VillaV2FrameInput(new VillaV2PlayerInput(AimX: gs.X, AimY: 1.4, HasAim: true, BeamHeld: true), default);
                }
            }
            else
            {
                // Pick up old trap with [T]
                var old = sim.Spots.FirstOrDefault(s => s.HasTrap);
                if (old != null)
                {
                    if (sim.Player1.RoomId != old.RoomId || Math.Abs(sim.Player1.X - old.X) > 1.3)
                        input = new VillaV2FrameInput(sim.SteerChildTo(sim.Player1, old.RoomId, old.X, allowSecrets: true), default);
                    else
                        input = new VillaV2FrameInput(new VillaV2PlayerInput(TrapPressed: true), default);
                }
            }
        }

        if (recordTwoPlayers) input = input with { Player2 = SecondPlayer(), Player2Active = true };
        sim.StepFixed(input, computeRenderVisibility: false);
        CheckSaveProgressTriggers();
        UpdateMusicTrack();
        audio.StepSimulationAudio(sim.BuildSoundFrameState());
    }

    /// <summary>Second player of the recording: searches the room next door, and comes to help once the ghost is caught.</summary>
    private VillaV2PlayerInput SecondPlayer()
    {
        if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar)
            return sim.SteerChildTo(sim.Player2, sim.GhostRoomId, Math.Clamp(sim.GhostX - 4.0, 2.0, 26.0), allowSecrets: true);
        int leg = (int)(sim.Time / 9.0);
        var open = sim.Rooms.Where(r => sim.IsRoomOpenThisNight(r.Id) && r.Id != sim.Layout.BelfryGiftRoomId).ToArray();
        double x = 6.0 + leg * 7 % 16;
        int room = open[leg * 2 % open.Length].Id;
        if (sim.Player2.RoomId == room && Math.Abs(sim.Player2.X - x) < 1.2) return new VillaV2PlayerInput(InstrumentHeld: true);
        return sim.SteerChildTo(sim.Player2, room, x, allowSecrets: true);
    }

    /// <summary>After ten seconds of party: up to the clock loft, through the gate (one pulls the lever) and to the gift.</summary>
    private VillaV2FrameInput WalkToGift()
    {
        recordFinaleSec += 1.0 / 60.0;
        if (sim.GiftLetterRequested)
        {
            recordLetterSec += 1.0 / 60.0;
            if (recordLetterSec > 6.0) sim.GiftLetterRequested = false;
            return default;
        }
        if (recordFinaleSec < 10.0) return new VillaV2FrameInput(default, default, recordTwoPlayers);
        int loft = sim.Layout.BelfryLeverRoomId, tower = sim.Layout.BelfryGiftRoomId;
        var gate = sim.Links[sim.Layout.BelfryGateLinkId];
        bool press = (int)(recordFinaleSec * 60.0) % 30 == 0;

        VillaV2PlayerInput p1;
        if (sim.Player1.RoomId == tower)
        {
            double x = !sim.BelfryTrapCollected ? sim.Layout.BelfryRewardTrapX : sim.Layout.BelfryGiftX;
            p1 = Math.Abs(sim.Player1.X - x) > 0.8 ? new VillaV2PlayerInput(MoveX: Math.Sign(x - sim.Player1.X))
                : new VillaV2PlayerInput(UsePressed: press && !sim.BelfryGiftOpened);
        }
        else if (sim.Player1.RoomId == loft && Math.Abs(sim.Player1.X - gate.EndpointX(loft)) < 1.0) p1 = new VillaV2PlayerInput(UsePressed: press);
        else p1 = sim.SteerChildTo(sim.Player1, loft, gate.EndpointX(loft), allowSecrets: true);

        VillaV2PlayerInput p2 = default;
        if (recordTwoPlayers)
            p2 = sim.Player2.RoomId == loft && Math.Abs(sim.Player2.X - sim.Layout.BelfryLeverX) < 1.0 ? new VillaV2PlayerInput(HookPressed: press && !sim.BelfryGateBolted)
                : sim.SteerChildTo(sim.Player2, loft, sim.Layout.BelfryLeverX, allowSecrets: true);
        return new VillaV2FrameInput(p1, p2, recordTwoPlayers);
    }

    private void WritePcm16(BinaryWriter bw, float[] interleaved, int frames)
    {
        int bi = 0;
        for (int i = 0; i < frames * 2; i++)
        {
            short s = (short)Math.Clamp((int)Math.Round(interleaved[i] * 32767f), -32768, 32767);
            recordPcmBuf[bi++] = (byte)(s & 0xFF);
            recordPcmBuf[bi++] = (byte)((s >> 8) & 0xFF);
        }
        bw.Write(recordPcmBuf, 0, bi);
    }

    private static void WriteWavHeader(BinaryWriter bw, int dataBytes)
    {
        const int sr = VillaSoundMixer.SampleRate;
        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)2); // Stereo
        bw.Write(sr);
        bw.Write(sr * 4);
        bw.Write((short)4);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);
    }
}
