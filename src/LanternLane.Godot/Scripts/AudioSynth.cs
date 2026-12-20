using Godot;

namespace LanternLane.Godot;

/// <summary>
/// Tiny procedural sound synthesizer using AudioStreamGenerator (zero external audio files).
/// </summary>
public partial class AudioSynth : Node
{
    private const float MixRate = 22050f;
    private AudioStreamPlayer player = null!;
    private AudioStreamGeneratorPlayback? playback;

    public override void _Ready()
    {
        player = new AudioStreamPlayer();
        var gen = new AudioStreamGenerator
        {
            MixRate = MixRate,
            BufferLength = 0.25f
        };
        player.Stream = gen;
        player.VolumeDb = -10.0f;
        AddChild(player);
        player.Play();
        playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
    }

    public void PlayForEvent(string kind)
    {
        if (playback == null) return;
        switch (kind)
        {
            case "door":
                PushTone(145f, 88f, 0.14f, 0.35f);
                break;
            case "hide":
                PushTone(320f, 220f, 0.09f, 0.2f);
                break;
            case "clue":
                PushTone(523.25f, 659.25f, 0.22f, 0.25f);
                break;
            case "trap":
                PushTone(440f, 554.37f, 0.16f, 0.25f);
                break;
            case "scare":
                PushTone(311f, 175f, 0.28f, 0.32f);
                break;
            case "caught":
                PushTone(523.25f, 783.99f, 0.35f, 0.35f);
                break;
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
            float env = MathF.Sin(t * MathF.PI) * amp;
            phase += MathF.Tau * freq / MixRate;
            float s = MathF.Sin(phase) * env;
            playback.PushFrame(new Vector2(s, s));
        }
    }
}
