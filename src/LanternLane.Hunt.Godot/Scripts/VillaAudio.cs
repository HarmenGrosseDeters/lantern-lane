using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// 32-voice spatial stereo audio host for Villa Hunt v1 & v2.
/// Replaces the old single-tone generator with VillaSoundEngine + VillaSoundMixer:
/// - Up to 32 simultaneous voices (strictly >= 16, none cuts off another; two events in one tick both play)
/// - Exact distance dB attenuation (0 / -9 / -16 / -22 / -28 dB) & 28-unit full stereo pan
/// - 900 Hz Butterworth low-pass muffling for other floor or closed door (identical sound)
/// - -6 dB room ambience ducking while ghost is audible; -12 dB Ear Trumpet ducking + floor-pitched breathing
/// - Thermometer 1/2/4/8 Hz glass ticks, surface footsteps, rising trap ratchets, and Master/Ghost/Room volumes.
/// </summary>
public sealed partial class VillaAudio : Node
{
    public VillaSoundEngine Engine { get; } = new();
    public VillaSoundMixer Mixer { get; } = new();

    public int LoadedClips { get; private set; }
    public int LoadedManorClips { get; private set; }

    private AudioStreamPlayer? player;
    private AudioStreamGeneratorPlayback? playback;
    private float[] mixBuf = new float[2048 * 2];

    public override void _Ready()
    {
        LoadAllClips();
        if (DisplayServer.GetName() == "headless") return;

        var gen = new AudioStreamGenerator
        {
            MixRate = VillaSoundMixer.SampleRate,
            BufferLength = 0.14f
        };
        player = new AudioStreamPlayer { Stream = gen, VolumeDb = 0.0f };
        AddChild(player);
        player.Play();
        playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
    }

    public void LoadAllClips()
    {
        if (Mixer.LoadedClipCount > 0) return;
        string exeDir = System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        string exeSounds = System.IO.Path.Combine(exeDir, "Sounds");

        LoadedClips = VillaSoundEngine.GetAllReferencedClipFiles().Count(LoadClip);
        LoadedManorClips = VillaSoundEngine.ManorClipFiles.Count(LoadClip);

        bool LoadClip(string name)
        {
            string diskPath = System.IO.Path.Combine(exeSounds, name);
            if (System.IO.File.Exists(diskPath) && Mixer.LoadWavBytes(name, System.IO.File.ReadAllBytes(diskPath)))
                return true;

            string resPath = $"res://Sounds/{name}";
            if (global::Godot.FileAccess.FileExists(resPath))
            {
                byte[] bytes = global::Godot.FileAccess.GetFileAsBytes(resPath);
                if (bytes.Length > 44) return Mixer.LoadWavBytes(name, bytes);
            }
            return false;
        }
    }

    public void ResetAudio(int seed) => Engine.Reset(seed);

    public void StepSimulationAudio(in VillaSoundFrameState state) => Engine.Update(state);

    public void TriggerListeningCue(double listenerX, double listenerY, double sourceX, double sourceY, bool muffled = false) =>
        Engine.TriggerTestGhostCue(listenerX, listenerY, sourceX, sourceY, muffled);

    public void MixFramesOffline(Span<float> stereoInterleaved, int frameCount) =>
        Mixer.MixStereo(Engine, stereoInterleaved, frameCount);

    public override void _Process(double delta)
    {
        if (playback == null) return;
        int avail = playback.GetFramesAvailable();
        if (avail <= 0) return;

        while (avail > 0)
        {
            int chunk = Math.Min(avail, mixBuf.Length / 2);
            Mixer.MixStereo(Engine, mixBuf.AsSpan(0, chunk * 2), chunk);
            for (int i = 0; i < chunk; i++)
                playback.PushFrame(new Vector2(mixBuf[i * 2], mixBuf[i * 2 + 1]));
            avail -= chunk;
        }
    }
}
