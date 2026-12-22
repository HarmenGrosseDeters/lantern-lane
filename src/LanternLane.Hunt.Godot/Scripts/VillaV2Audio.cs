using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Simple procedural stereo-panned placeholder audio for Villa Hunt v2.
/// Includes distinct cues for ghost door slams, manual door open/close, back doors,
/// trapdoor unlatch, and audible wooden scrape when sliding secret furniture aside.
/// </summary>
public sealed partial class VillaV2Audio : Node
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

        if ((eventMask & VillaV2Simulation.EventGhostCaught) != 0) Trigger(440, 880, 0.45, 0.25, 0.0, false);
        else if ((eventMask & VillaV2Simulation.EventTrapSnap) != 0) Trigger(180, 95, 0.22, 0.30, pan, true);
        else if ((eventMask & VillaV2Simulation.EventFlameLost) != 0) Trigger(240, 110, 0.28, 0.24, 0.0, false);
        else if ((eventMask & VillaV2Simulation.EventGhostFright) != 0) Trigger(340, 640, 0.22, 0.22, pan, false);
        else if ((eventMask & VillaV2Simulation.EventDoorSlam) != 0) Trigger(110, 48, 0.28, 0.34 * loud, pan, true);
        else if ((eventMask & VillaV2Simulation.EventLampBlowout) != 0) Trigger(520, 180, 0.30, 0.26 * loud, pan, true);
        else if ((eventMask & VillaV2Simulation.EventGhostSound) != 0) Trigger(260, 210, 0.24, 0.24 * loud, pan, false);
        else if ((eventMask & VillaV2Simulation.EventSecretSlide) != 0) Trigger(145, 92, 0.38, 0.20, 0.0, true);
        else if ((eventMask & VillaV2Simulation.EventSecretTraverse) != 0) Trigger(290, 420, 0.13, 0.14, 0.0, false);
        else if ((eventMask & VillaV2Simulation.EventTrapdoorOpen) != 0) Trigger(260, 160, 0.18, 0.18, 0.0, true);
        else if ((eventMask & VillaV2Simulation.EventDoorToggle) != 0) Trigger(190, 130, 0.12, 0.14, 0.0, true);
        else if ((eventMask & VillaV2Simulation.EventBackDoor) != 0) Trigger(220, 260, 0.11, 0.12, 0.0, true);
        else if ((eventMask & VillaV2Simulation.EventTugLean) != 0) Trigger(580, 420, 0.14, 0.16, 0.0, false);
        else if ((eventMask & VillaV2Simulation.EventGateBolt) != 0) Trigger(300, 520, 0.16, 0.18, 0.0, false);
        else if ((eventMask & VillaV2Simulation.EventLeverPull) != 0) Trigger(200, 320, 0.14, 0.16, 0.0, false);
        else if ((eventMask & VillaV2Simulation.EventTrapSet) != 0) Trigger(360, 460, 0.12, 0.14, 0.0, false);
        else if ((eventMask & VillaV2Simulation.EventTrapPickup) != 0) Trigger(480, 360, 0.10, 0.12, 0.0, false);
        else if ((eventMask & VillaV2Simulation.EventLampLit) != 0) Trigger(640, 860, 0.15, 0.14, 0.0, false);
        else if ((eventMask & VillaV2Simulation.EventPartnerPuff) != 0) Trigger(420, 280, 0.12, 0.12, 0.0, true);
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
                double angle = (tonePan + 1.0) * Math.PI * 0.25;
                left = (float)(s * Math.Cos(angle));
                right = (float)(s * Math.Sin(angle));
                toneRemaining -= 1.0 / SampleRate;
            }
            playback.PushFrame(new Vector2(left, right));
        }
    }
}
