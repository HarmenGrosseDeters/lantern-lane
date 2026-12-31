using LanternLane.Hunt.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Hunt.Core.Tests;

public class VillaSoundTests
{
    private readonly ITestOutputHelper output;

    public VillaSoundTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    private static string LocateSoundsDirectory()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            string candidate = Path.Combine(dir, "src", "LanternLane.Hunt.Godot", "Sounds");
            if (Directory.Exists(candidate)) return candidate;
            var parent = Directory.GetParent(dir);
            if (parent == null) break;
            dir = parent.FullName;
        }
        throw new DirectoryNotFoundException("Could not locate src/LanternLane.Hunt.Godot/Sounds");
    }

    [Fact]
    public void SoundAssets_EveryEventHasSound_EveryFileListedInSoundsMd_WithAllowedCC0Source()
    {
        string soundsDir = LocateSoundsDirectory();
        string manifestPath = Path.Combine(soundsDir, "SOUNDS.md");
        Assert.True(File.Exists(manifestPath), "SOUNDS.md missing from src/LanternLane.Hunt.Godot/Sounds");

        string manifest = File.ReadAllText(manifestPath);

        // 1. Disallow banned sources/licences anywhere in table rows!
        string[] tableRows = manifest.Split('\n')
            .Where(l => l.TrimStart().StartsWith("| `", StringComparison.Ordinal))
            .ToArray();
        Assert.True(tableRows.Length >= 50, $"Expected >= 50 sound entries in SOUNDS.md, found {tableRows.Length}");

        var documentedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] bannedTerms = ["sonniss", "cc-by", "attribution", "noncommercial", "nc-sa", "elevenlabs", "stable audio", "suno"];
        foreach (string row in tableRows)
        {
            string[] cols = row.Split('|').Select(c => c.Trim()).Where(c => c.Length > 0).ToArray();
            Assert.True(cols.Length >= 7, $"Malformed SOUNDS.md row: {row}");
            string file = cols[0].Trim('`');
            string source = cols[2];
            string author = cols[4];
            string licence = cols[5];
            string date = cols[6];

            documentedFiles.Add(file);
            Assert.True(File.Exists(Path.Combine(soundsDir, file)), $"Documented file missing on disk: {file}");
            Assert.False(string.IsNullOrWhiteSpace(source));
            Assert.False(string.IsNullOrWhiteSpace(author));
            Assert.Contains("CC0", licence, StringComparison.OrdinalIgnoreCase);
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", date);

            string lowerRow = row.ToLowerInvariant();
            foreach (string banned in bannedTerms)
                Assert.DoesNotContain(banned, lowerRow);
        }

        // 2. Every WAV file on disk must be documented in SOUNDS.md!
        string[] diskWavs = Directory.GetFiles(soundsDir, "*.wav").Select(Path.GetFileName).OrderBy(n => n).ToArray()!;
        Assert.NotEmpty(diskWavs);
        foreach (string wav in diskWavs)
            Assert.Contains(wav, documentedFiles);

        // 3. Every clip referenced by VillaSoundEngine must exist on disk & load cleanly into VillaSoundMixer!
        var mixer = new VillaSoundMixer();
        mixer.LoadDirectory(soundsDir);
        Assert.Equal(diskWavs.Length, mixer.LoadedClipCount);
        foreach (string clip in VillaSoundEngine.GetAllReferencedClipFiles())
            Assert.Contains(clip, documentedFiles);

        // 4. Every simulation event bit must start at least one sound voice!
        int[] allEventBits =
        [
            VillaV2Simulation.EventGhostSound,
            VillaV2Simulation.EventLampLit,
            VillaV2Simulation.EventLampBlowout,
            VillaV2Simulation.EventDoorSlam,
            VillaV2Simulation.EventTrapSet,
            VillaV2Simulation.EventTrapPickup,
            VillaV2Simulation.EventGhostFright,
            VillaV2Simulation.EventTrapSnap,
            VillaV2Simulation.EventFlameLost,
            VillaV2Simulation.EventGhostCaught,
            VillaV2Simulation.EventPartnerPuff,
            VillaV2Simulation.EventLeverPull,
            VillaV2Simulation.EventGateBolt,
            VillaV2Simulation.EventTugLean,
            VillaV2Simulation.EventDoorToggle,
            VillaV2Simulation.EventBackDoor,
            VillaV2Simulation.EventTrapdoorOpen,
            VillaV2Simulation.EventSecretSlide,
            VillaV2Simulation.EventSecretTraverse,
            VillaV2Simulation.EventHuntOver,
        ];

        foreach (int bit in allEventBits)
        {
            var eng = new VillaSoundEngine();
            eng.Reset(1);
            var st = MakeState(tickEvents: [new VillaAudioEvent(bit, 40.0, 1.0, 0, Aux: 0)]);
            eng.Update(st);
            Assert.True(eng.LastTickStartedCount >= 1, $"Event bit 0x{bit:X} did not start any sound!");
        }

        output.WriteLine($"Verified all {diskWavs.Length} WAVs documented in SOUNDS.md (CC0 only), loaded into mixer, and all {allEventBits.Length} event bits start sounds.");
    }

    [Fact]
    public void GhostVoice_HasManyMoods_AndPlaysEveryTakeBeforeOneComesAgain()
    {
        // Five minutes of each night, a child that listens now and then: what does one hear?
        for (int night = 1; night <= 5; night++)
        {
            var sim = new ManorSimulation(seed: 60 + night, nightNumber: night);
            var eng = new VillaSoundEngine();
            eng.Reset(night);
            var heard = new List<string>();
            for (int t = 0; t < 60 * 300; t++)
            {
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(InstrumentHeld: t % 900 < 200), default), computeRenderVisibility: false);
                eng.Update(sim.BuildSoundFrameState());
                foreach (var v in eng.Voices)
                    if (v.Kind is VillaSoundKind.GhostVoice or VillaSoundKind.GhostCalmSigh) heard.Add(v.ClipName);
                eng.Voices.Clear();
            }
            Assert.True(heard.Count > 25, $"night {night}: only {heard.Count} ghost sounds");
            for (int i = 1; i < heard.Count; i++) Assert.NotEqual(heard[i - 1], heard[i]);
            Assert.True(heard.Distinct().Count() >= 16, $"night {night}: only {heard.Distinct().Count()} different ghost sounds");
            int moods = heard.Select(h => h[..h.LastIndexOf('_')]).Distinct().Count();
            Assert.True(moods >= 6, $"night {night}: only {moods} moods");
            // No take takes over: none is heard more than twice as often as its share.
            foreach (var g in heard.GroupBy(h => h[..h.LastIndexOf('_')]))
            {
                var counts = g.GroupBy(h => h).Select(c => c.Count()).ToArray();
                Assert.True(counts.Max() - (counts.Length == 1 ? 1 : counts.Min()) <= 1, $"night {night}: {g.Key} repeats itself");
            }
            output.WriteLine($"night {night}: {heard.Count} ghost sounds, {heard.Distinct().Count()} different, {moods} moods");
        }
    }

    [Fact]
    public void AttenuationPanMufflingDuckingAndVariants_MatchExactSpec()
    {
        // 1. Exact distance dB curve: 0 @ 3, -9 @ 15, -16 @ 30, -22 @ 45, -28 @ 60+
        Assert.Equal(0.0, VillaSoundEngine.DistanceToDb(0.0), 4);
        Assert.Equal(0.0, VillaSoundEngine.DistanceToDb(3.0), 4);
        Assert.Equal(-9.0, VillaSoundEngine.DistanceToDb(15.0), 4);
        Assert.Equal(-16.0, VillaSoundEngine.DistanceToDb(30.0), 4);
        Assert.Equal(-22.0, VillaSoundEngine.DistanceToDb(45.0), 4);
        Assert.Equal(-28.0, VillaSoundEngine.DistanceToDb(60.0), 4);
        Assert.Equal(-28.0, VillaSoundEngine.DistanceToDb(90.0), 4);

        // Strictly monotonically falling with distance across [3..60]
        double prev = VillaSoundEngine.DistanceToDb(3.0);
        for (int d = 4; d <= 60; d++)
        {
            double cur = VillaSoundEngine.DistanceToDb(d);
            Assert.True(cur < prev, $"Loudness did not fall from d={d - 1} ({prev:F2} dB) to d={d} ({cur:F2} dB)");
            prev = cur;
        }

        // One spot (15 u) must be at least 6 dB louder than two spots (30 u)!
        double oneSpotDiff = VillaSoundEngine.DistanceToDb(15.0) - VillaSoundEngine.DistanceToDb(30.0);
        Assert.True(oneSpotDiff >= 6.0, $"One spot vs two spots diff was {oneSpotDiff:F2} dB (< 6.0 dB)");

        // 2. Stereo pan fully to one side at 28 units
        Assert.Equal(0.0, VillaSoundEngine.ComputePan(50.0, 50.0), 4);
        Assert.Equal(1.0, VillaSoundEngine.ComputePan(50.0, 78.0), 4);
        Assert.Equal(-1.0, VillaSoundEngine.ComputePan(50.0, 22.0), 4);
        Assert.Equal(1.0, VillaSoundEngine.ComputePan(50.0, 110.0), 4);

        // 3. Another floor AND closed door in between both produce identical muffled = true!
        var sim = new VillaV2Simulation(seed: 1);
        Assert.False(sim.Doors[0].IsOpen); // Door 0 at x=45, y=0 starts closed
        bool muffledClosedDoor = sim.IsMuffledBetween(0, 35.0, 0.0, 0, 55.0, 0.0);
        bool muffledOtherFloor = sim.IsMuffledBetween(0, 35.0, 0.0, 0, 35.0, 6.5);
        Assert.True(muffledClosedDoor, "Closed door between listener and source must muffle sound");
        Assert.True(muffledOtherFloor, "Another floor must muffle sound identically");
        sim.Doors[0].IsOpen = true;
        Assert.False(sim.IsMuffledBetween(0, 35.0, 0.0, 0, 55.0, 0.0), "Opening door removes muffling on same floor");

        // 4. Moving ghost sound updates pan and distance live while playing!
        var eng = new VillaSoundEngine();
        eng.Reset(7);
        eng.Update(MakeState(listenerX: 50.0, ghostX: 65.0, ghostY: 1.0,
            tickEvents: [new VillaAudioEvent(VillaV2Simulation.EventGhostSound, 65.0, 1.0)]));
        var ghostVoice = eng.Voices.Single(v => v.Kind == VillaSoundKind.GhostCalmSigh);
        double panStart = ghostVoice.Pan;
        double dbStart = ghostVoice.DistanceDb;
        eng.Update(MakeState(listenerX: 50.0, ghostX: 22.0, ghostY: 1.0));
        Assert.True(panStart > 0.4 && ghostVoice.Pan <= -0.99, $"Moving ghost pan did not update live ({panStart:F2} -> {ghostVoice.Pan:F2})");
        Assert.NotEqual(dbStart, ghostVoice.DistanceDb);

        // 5. Room sound drops by 6 dB while ghost is audible; Ear Trumpet drops others by 12 dB + floor pitch!
        for (int i = 0; i < 40; i++)
            eng.Update(MakeState(listenerX: 50.0, ghostX: 60.0, ghostY: 1.0));
        Assert.True(eng.GhostAudibleNow);
        Assert.InRange(eng.RoomDuckDb, -6.1, -5.7);

        for (int i = 0; i < 40; i++)
            eng.Update(MakeState(listenerX: 50.0, listenerY: 0.0, ghostX: 65.0, ghostY: 7.65, instrumentHeld: true, earReady: true));
        Assert.True(eng.EarTrumpetActive);
        Assert.InRange(eng.OtherDuckDb, -12.1, -11.5);
        Assert.True(eng.EarBreathPitch > 1.2, "Ghost above should raise Ear Trumpet breathing pitch");
        Assert.True(VillaSoundEngine.ComputeEarTrumpetFloorPitch(6.5, 1.15) < 0.85, "Ghost below should lower Ear Trumpet breathing pitch");
        Assert.Equal(1.0, VillaSoundEngine.ComputeEarTrumpetFloorPitch(0.0, 1.15), 3);

        // 6. Thermometer glass tick rates: 1, 2, 4, 8 per second
        Assert.Equal(1.0, VillaSoundEngine.ThermometerTicksPerSecond(0));
        Assert.Equal(2.0, VillaSoundEngine.ThermometerTicksPerSecond(1));
        Assert.Equal(4.0, VillaSoundEngine.ThermometerTicksPerSecond(2));
        Assert.Equal(8.0, VillaSoundEngine.ThermometerTicksPerSecond(3));

        // 7. At least 3 variants for footsteps, creaks, and ghost sighs — NEVER the same twice in a row!
        CheckNoImmediateRepeat(eng, VillaSoundKind.GhostCalmSigh, ["ghost_sigh_1.wav", "ghost_sigh_2.wav", "ghost_sigh_3.wav"]);
        CheckNoImmediateRepeat(eng, VillaSoundKind.TugRopeCreak, ["creak_1.wav", "creak_2.wav", "creak_3.wav"]);
        CheckNoImmediateRepeat(eng, VillaSoundKind.FootstepWood, ["step_wood_1.wav", "step_wood_2.wav", "step_wood_3.wav", "step_wood_4.wav"]);

        output.WriteLine($"Attenuation verified (1 spot vs 2 spots = {oneSpotDiff:F1} dB >= 6 dB), pan=28u, muffling identical, ducking -6/-12 dB, and 3+ non-repeating variants.");
    }

    [Fact]
    public void Polyphony_TwoEventsInOneTickStartTwoSounds_And16PlusVoicesNeverCutOff()
    {
        var eng = new VillaSoundEngine();
        eng.Reset(3);

        // Two distinct events in the exact same tick must BOTH start!
        var twoInOneTick = new[]
        {
            new VillaAudioEvent(VillaV2Simulation.EventGhostSound, 20.0, 1.0),
            new VillaAudioEvent(VillaV2Simulation.EventDoorSlam, 90.0, 1.5)
        };
        eng.Update(MakeState(tickEvents: twoInOneTick));
        Assert.Equal(2, eng.LastTickStartedCount);
        Assert.Equal(2, eng.Voices.Count(v => v.Active));

        // Fire 18 more simultaneous events -> at least 16 (here 20) active at once without cutting off earlier ones!
        var firstIds = eng.Voices.Select(v => v.VoiceId).ToHashSet();
        var burst = Enumerable.Range(0, 18)
            .Select(i => new VillaAudioEvent(VillaV2Simulation.EventTrapPickup, 10.0 + i * 4.0, 0.0))
            .ToArray();
        eng.Update(MakeState(tickEvents: burst));
        Assert.True(eng.Voices.Count >= 20, $"Expected >= 20 simultaneous voices, got {eng.Voices.Count}");
        foreach (int id in firstIds)
            Assert.Contains(eng.Voices, v => v.VoiceId == id && v.Active);

        // Mix stereo buffer via VillaSoundMixer and verify non-silent finite stereo output!
        var mixer = new VillaSoundMixer();
        mixer.LoadDirectory(LocateSoundsDirectory());
        var pcm = new float[2048 * 2];
        mixer.MixStereo(eng, pcm, 2048);
        float maxAbs = 0f;
        for (int i = 0; i < pcm.Length; i++)
        {
            Assert.True(float.IsFinite(pcm[i]));
            maxAbs = Math.Max(maxAbs, Math.Abs(pcm[i]));
        }
        Assert.True(maxAbs > 0.01f, "Expected audible mixed PCM samples from simultaneous voices");
        output.WriteLine($"Polyphony verified: 2 events in 1 tick -> 2 voices; burst -> {eng.Voices.Count} active simultaneous voices; peak PCM={maxAbs:F3}.");
    }

    [Fact]
    public void NoGhostLeak_SoundEngineNeverMutatesSimulationOrLeaksHiddenGhostToPictureOrGoalLine()
    {
        var sNoAudio = new VillaV2Simulation(seed: 42);
        var sWithAudio = new VillaV2Simulation(seed: 42);
        var eng = new VillaSoundEngine();
        eng.Reset(42);

        for (int t = 0; t < 300; t++)
        {
            var inp = new VillaV2FrameInput(
                new VillaV2PlayerInput(MoveX: t < 120 ? 1.0 : 0.0, InstrumentHeld: t >= 120),
                default);
            sNoAudio.StepFixed(inp, computeRenderVisibility: false);
            sWithAudio.StepFixed(inp, computeRenderVisibility: false);
            eng.Update(sWithAudio.BuildSoundFrameState());

            var view = sWithAudio.GetSensorView();
            if (sWithAudio.GhostPhase == VillaGhostPhase.Calm && sWithAudio.GhostRevealFlashTimer <= 0)
            {
                Assert.False(view.GhostVisibleNow);
                Assert.True(double.IsNaN(view.VisibleGhostX));
                Assert.True(double.IsNaN(view.VisibleGhostY));
            }

            string goal = sWithAudio.GetGoalLine();
            Assert.DoesNotContain($"{sWithAudio.GhostX:F1}", goal);
            Assert.DoesNotContain($"Spot {sWithAudio.CurrentSpotId}", goal);
        }

        // Running VillaSoundEngine must produce BIT-FOR-BIT identical simulation state!
        Assert.Equal(sNoAudio.ComputeDeterminismHash(), sWithAudio.ComputeDeterminismHash());
        output.WriteLine("Verified zero leak into VillaV2SensorView/GetGoalLine and bit-identical simulation determinism with audio enabled.");
    }

    private static void CheckNoImmediateRepeat(VillaSoundEngine eng, VillaSoundKind kind, string[] bank)
    {
        Assert.True(bank.Length >= 3);
        string? prev = null;
        var seen = new HashSet<string>();
        for (int i = 0; i < 120; i++)
        {
            string pick = eng.PickVariant(kind, bank);
            Assert.NotEqual(prev, pick);
            seen.Add(pick);
            prev = pick;
        }
        Assert.Equal(bank.Length, seen.Count);
    }

    [Fact]
    public void ManorRooms_HaveTheirOwnSound_NoneTooLoud_AndTheLimiterNeverJumps()
    {
        string dir = LocateSoundsDirectory();
        var mixer = new VillaSoundMixer();
        mixer.LoadDirectory(dir);

        var layout = ManorDataLoader.LoadLayout();
        var heard = layout.Rooms.Select(r => VillaSoundEngine.AmbienceClipFor(r.Ambience)).ToArray();
        Assert.True(heard.Distinct().Count() >= 8, "Rooms must be told apart by ear.");
        foreach (string clip in heard.Concat(VillaSoundEngine.ManorClipFiles))
            Assert.True(File.Exists(Path.Combine(dir, clip)), clip);

        foreach (string clip in heard.Distinct())
        {
            var eng = new VillaSoundEngine();
            eng.Reset(1);
            eng.Update(MakeState(tickEvents: []) with { AmbienceClip = clip });
            var pcm = new float[VillaSoundMixer.SampleRate * 2 * 22];
            mixer.MixStereo(eng, pcm, pcm.Length / 2);
            float peak = 0;
            for (int i = 0; i < pcm.Length; i++) peak = Math.Max(peak, Math.Abs(pcm[i]));
            Assert.InRange(peak, 0.01f, 0.5f); // audible, but never in the foreground
        }

        // Many loud things at once stay below full scale and louder input never comes out quieter.
        float last = 0;
        for (int voices = 1; voices <= 12; voices++)
        {
            var one = new VillaSoundMixer();
            one.LoadWavBytes("door_ghost_slam_1.wav", FlatWav(6000));
            one.LoadWavBytes("door_ghost_slam_2.wav", FlatWav(6000));
            one.LoadWavBytes("door_ghost_slam_3.wav", FlatWav(6000));
            var eng = new VillaSoundEngine();
            eng.Reset(1);
            eng.Update(MakeState(tickEvents: Enumerable.Range(0, voices).Select(_ => new VillaAudioEvent(VillaV2Simulation.EventDoorSlam, 20.0, 1.0)).ToArray()));
            var pcm = new float[200];
            one.MixStereo(eng, pcm, 100);
            Assert.True(pcm[100] >= last && pcm[100] <= 1f, $"{voices} voices: {last} -> {pcm[100]}");
            last = pcm[100];
        }
    }

    private static byte[] FlatWav(short level)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        const int n = 2000;
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVE"u8); w.Write("fmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(VillaSoundMixer.SampleRate); w.Write(VillaSoundMixer.SampleRate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(n * 2);
        for (int i = 0; i < n; i++) w.Write(level);
        w.Flush();
        return ms.ToArray();
    }

    private static VillaSoundFrameState MakeState(
        double listenerX = 50.0,
        double listenerY = 0.0,
        double ghostX = 65.0,
        double ghostY = 1.0,
        bool instrumentHeld = false,
        bool earReady = false,
        IReadOnlyList<VillaAudioEvent>? tickEvents = null)
    {
        return new VillaSoundFrameState(
            Time: 1.0,
            Dt: 1.0 / 60.0,
            ListenerLayer: 0,
            ListenerX: listenerX,
            ListenerY: listenerY,
            ListenerRoomIndex: 1,
            ListenerMoving: false,
            ListenerOnStair: false,
            ListenerStairDir: 0,
            ListenerGrounded: true,
            PartnerLayer: 0,
            PartnerX: listenerX - 2.0,
            PartnerY: listenerY,
            PartnerMoving: false,
            PartnerOnStair: false,
            PartnerStairDir: 0,
            PartnerGrounded: true,
            Player2Active: false,
            InstrumentHeld: instrumentHeld,
            ThermometerStep: 2,
            EarReady: earReady,
            IsSettingTrap: false,
            TrapSetProgress: 0,
            SettingTrapX: 0,
            SettingTrapY: 0,
            GhostPhase: VillaGhostPhase.Calm,
            GhostIsMovingCalm: false,
            GhostX: ghostX,
            GhostY: ghostY,
            TugLungeDir: 1,
            IsMuffledFn: (_, _, ly, _, _, sy) => Math.Abs(sy - ly) >= 3.5,
            TickEvents: tickEvents ?? Array.Empty<VillaAudioEvent>());
    }
}
