using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Simple procedural stereo-panned placeholder audio for Villa Hunt.
/// Ghost sounds, lamp blowouts, and door slams clearly pan left/right and scale with proximity.
/// </summary>
public sealed partial class VillaAudio : Node
{
    private const int SampleRate = 22050;
    private AudioStreamPlayer? player;
    private AudioStreamGeneratorPlayback? playback;

    private double toneFreq, toneEndFreq, toneDuration, toneRemaining, toneGain, tonePan, phase;
    private bool useNoise;
    private uint noiseRng = 0x12345678u;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless") return;
        var gen = new AudioStreamGenerator { MixRate = SampleRate, BufferLength = 0.2f };
        player = new AudioStreamPlayer { Stream = gen, VolumeDb = -6.0f };
        AddChild(player);
        player.Play();
        playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
    }

    public void PlayEvents(int eventMask, VillaSoundCue lastSound)
    {
        if (eventMask == 0 || playback == null) return;
        double pan = Math.Clamp(lastSound.Pan, -1.0, 1.0);
        double loud = Math.Clamp(lastSound.Loudness, 0.15, 1.0);

        if ((eventMask & VillaSimulation.EventGhostCaught) != 0) Trigger(440, 880, 0.45, 0.25, 0.0, false);
        else if ((eventMask & VillaSimulation.EventTrapSnap) != 0) Trigger(180, 95, 0.22, 0.30, pan, true);
        else if ((eventMask & VillaSimulation.EventFlameLost) != 0) Trigger(240, 110, 0.28, 0.24, 0.0, false);
        else if ((eventMask & VillaSimulation.EventGhostFright) != 0) Trigger(340, 640, 0.22, 0.22, pan, false);
        else if ((eventMask & VillaSimulation.EventDoorSlam) != 0) Trigger(115, 55, 0.26, 0.32 * loud, pan, true);
        else if ((eventMask & VillaSimulation.EventLampBlowout) != 0) Trigger(520, 180, 0.30, 0.26 * loud, pan, true);
        else if ((eventMask & VillaSimulation.EventGhostSound) != 0) Trigger(260, 210, 0.24, 0.24 * loud, pan, false);
        else if ((eventMask & VillaSimulation.EventTugLean) != 0) Trigger(580, 420, 0.14, 0.16, 0.0, false);
        else if ((eventMask & VillaSimulation.EventGateBolt) != 0) Trigger(300, 520, 0.16, 0.18, 0.0, false);
        else if ((eventMask & VillaSimulation.EventLeverPull) != 0) Trigger(200, 320, 0.14, 0.16, 0.0, false);
        else if ((eventMask & VillaSimulation.EventTrapSet) != 0) Trigger(360, 460, 0.12, 0.14, 0.0, false);
        else if ((eventMask & VillaSimulation.EventTrapPickup) != 0) Trigger(480, 360, 0.10, 0.12, 0.0, false);
        else if ((eventMask & VillaSimulation.EventLampLit) != 0) Trigger(640, 860, 0.15, 0.14, 0.0, false);
        else if ((eventMask & VillaSimulation.EventPartnerPuff) != 0) Trigger(420, 280, 0.12, 0.12, 0.0, true);
    }

    private void Trigger(double startHz, double endHz, double durSec, double gain, double pan, bool noise)
    {
        toneFreq = startHz;
        toneEndFreq = endHz;
        toneDuration = durSec;
        toneRemaining = durSec;
        toneGain = gain;
        tonePan = Math.Clamp(pan, -1.0, 1.0);
        useNoise = noise;
    }

    public override void _Process(double delta)
    {
        if (playback == null) return;
        int avail = playback.GetFramesAvailable();
        for (int i = 0; i < avail; i++)
        {
            float left = 0f, right = 0f;
            if (toneRemaining > 0)
            {
                double p = 1.0 - (toneRemaining / Math.Max(1e-4, toneDuration));
                double hz = toneFreq + (toneEndFreq - toneFreq) * p;
                double env = Math.Sin(Math.Clamp(p, 0.0, 1.0) * Math.PI);
                phase += (Math.PI * 2.0 * hz) / SampleRate;
                double sig = Math.Sin(phase);
                if (useNoise)
                {
                    noiseRng = noiseRng * 1664525u + 1013904223u;
                    double n = ((noiseRng >> 9) / (double)(1 << 23)) * 2.0 - 1.0;
                    sig = sig * 0.55 + n * 0.45;
                }
                double s = sig * env * toneGain;
                // Equal-power stereo panning (-1 = left, +1 = right).
                double angle = (tonePan + 1.0) * Math.PI * 0.25;
                left = (float)(s * Math.Cos(angle));
                right = (float)(s * Math.Sin(angle));
                toneRemaining -= 1.0 / SampleRate;
            }
            playback.PushFrame(new Vector2(left, right));
        }
    }
}
