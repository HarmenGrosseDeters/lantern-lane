using Godot;

namespace LanternLane.Godot;

/// <summary>
/// Procedural cozy-spooky D-minor celesta music box and foley synthesizer using Godot's AudioStreamGenerator.
/// Zero external audio files required; supports all three Lantern Lane games.
/// </summary>
public partial class AudioSynth : Node
{
    private const float MixRate = 22050f;
    private static readonly float[] MelodyMidi = { 62, 65, 69, 72, 70, 69, 65, 64, 62, 67, 69, 74, 72, 69, 65, 64 };
    private AudioStreamPlayer player = null!;
    private AudioStreamGeneratorPlayback? playback;
    private double musicAccum;
    private int musicStep;
    public bool MusicEnabled { get; set; } = true;
    public bool Muted { get; set; }

    public override void _Ready()
    {
        player = new AudioStreamPlayer();
        var gen = new AudioStreamGenerator
        {
            MixRate = MixRate,
            BufferLength = 0.30f
        };
        player.Stream = gen;
        player.VolumeDb = -10.0f;
        AddChild(player);
        if (DisplayServer.GetName() != "headless")
        {
            player.Play();
            playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
        }
    }

    public override void _Process(double delta)
    {
        if (playback == null || Muted || !MusicEnabled) return;
        musicAccum += delta;
        if (musicAccum >= 0.42)
        {
            musicAccum = 0.0;
            float midi = MelodyMidi[musicStep % MelodyMidi.Length];
            float hz = 440f * MathF.Pow(2f, (midi - 69f) / 12f);
            PushTone(hz, hz * 0.997f, 0.24f, 0.045f);
            musicStep++;
        }
    }

    public void PlayForEvent(string kind)
    {
        if (playback == null || Muted) return;
        switch (kind)
        {
            case "door": PushTone(145f, 88f, 0.14f, 0.30f); break;
            case "hide": PushTone(320f, 220f, 0.09f, 0.18f); break;
            case "clue": PushTone(523.25f, 659.25f, 0.22f, 0.24f); break;
            case "trap": PushTone(440f, 554.37f, 0.16f, 0.22f); break;
            case "scare": PushTone(311f, 175f, 0.28f, 0.30f); break;
            case "caught":
            case "victory": PushTone(587.33f, 880.0f, 0.35f, 0.30f); break;
            case "carve": PushTone(280f, 120f, 0.16f, 0.22f); break;
            case "shatter": PushTone(1650f, 620f, 0.19f, 0.22f); break;
            case "seal_hit": PushTone(587.33f, 1174.66f, 0.28f, 0.26f); break;
            case "beam_hit": PushTone(660f, 990f, 0.12f, 0.16f); break;
            case "blob_merge": PushTone(220f, 340f, 0.18f, 0.20f); break;
            case "blob_split": PushTone(400f, 260f, 0.14f, 0.20f); break;
            case "jump": PushTone(340f, 500f, 0.10f, 0.16f); break;
            case "dash": PushTone(480f, 180f, 0.12f, 0.20f); break;
            case "pulse": PushTone(680f, 440f, 0.10f, 0.16f); break;
            case "hurt": PushTone(180f, 100f, 0.22f, 0.28f); break;
            case "phase2": PushTone(220f, 146.8f, 0.35f, 0.30f); break;
        }
    }

    private void PushTone(float fStart, float fEnd, float duration, float amp)
    {
        if (playback == null) return;
        int frames = Math.Min((int)(duration * MixRate), playback.GetFramesAvailable());
        float phase = 0f;
        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)Math.Max(1, frames - 1);
            float freq = fStart + (fEnd - fStart) * t;
            float env = MathF.Sin(t * MathF.PI) * amp * (1f - t * 0.35f);
            phase += MathF.Tau * freq / MixRate;
            float s = (MathF.Sin(phase) + 0.25f * MathF.Sin(phase * 2f)) * env;
            playback.PushFrame(new Vector2(s, s));
        }
    }
}
