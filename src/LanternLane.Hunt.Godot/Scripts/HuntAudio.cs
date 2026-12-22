using Godot;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Minimal procedural placeholder audio blips driven strictly by HuntSimulation.EventMask.
/// No external sound assets required.
/// </summary>
public sealed partial class HuntAudio : Node
{
    private const int SampleRate = 22050;
    private AudioStreamPlayer? player;
    private AudioStreamGeneratorPlayback? playback;

    private double toneFreq;
    private double toneEndFreq;
    private double toneRemaining;
    private double toneDuration;
    private double toneGain;
    private double phase;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless") return;
        var gen = new AudioStreamGenerator
        {
            MixRate = SampleRate,
            BufferLength = 0.2f
        };
        player = new AudioStreamPlayer { Stream = gen, VolumeDb = -8.0f };
        AddChild(player);
        player.Play();
        playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
    }

    public void PlayEvents(int eventMask)
    {
        if (eventMask == 0 || playback == null) return;
        if ((eventMask & (1 << 4)) != 0) Trigger(392.0, 784.0, 0.42, 0.24);      // catch
        else if ((eventMask & (1 << 6)) != 0) Trigger(523.25, 392.0, 0.24, 0.18); // tired
        else if ((eventMask & (1 << 3)) != 0) Trigger(310.0, 560.0, 0.22, 0.19);  // reveal
        else if ((eventMask & (1 << 5)) != 0) Trigger(180.0, 140.0, 0.18, 0.18);  // burst warning
        else if ((eventMask & (1 << 2)) != 0) Trigger(659.25, 880.0, 0.16, 0.14); // lamp lit
        else if ((eventMask & (1 << 1)) != 0) Trigger(140.0, 95.0, 0.12, 0.20);   // door
        else if ((eventMask & (1 << 0)) != 0) Trigger(420.0, 290.0, 0.09, 0.10);  // sheet rustle
    }

    private void Trigger(double startHz, double endHz, double durSec, double gain)
    {
        toneFreq = startHz;
        toneEndFreq = endHz;
        toneDuration = durSec;
        toneRemaining = durSec;
        toneGain = gain;
    }

    public override void _Process(double delta)
    {
        if (playback == null) return;
        int avail = playback.GetFramesAvailable();
        for (int i = 0; i < avail; i++)
        {
            float sample = 0f;
            if (toneRemaining > 0)
            {
                double p = 1.0 - (toneRemaining / Math.Max(1e-4, toneDuration));
                double hz = toneFreq + (toneEndFreq - toneFreq) * p;
                double env = Math.Sin(Math.Clamp(p, 0.0, 1.0) * Math.PI);
                phase += (Math.PI * 2.0 * hz) / SampleRate;
                sample = (float)(Math.Sin(phase) * env * toneGain);
                toneRemaining -= 1.0 / SampleRate;
            }
            playback.PushFrame(new Vector2(sample, sample));
        }
    }
}
