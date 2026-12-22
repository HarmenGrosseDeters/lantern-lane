using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Spatial stereo procedural AudioStreamGenerator synthesizer for Lantern Lane — Vigil:
/// <list type="bullet">
///   <item>True left/right stereo panning &amp; distance attenuation for every combat/trap event,</item>
///   <item>Continuous directional eerie ghost whisper cue (hear which flank a ghost approaches from!),</item>
///   <item>Subtle warm lantern flame crackle bed and crystalline UI theme chimes.</item>
/// </list>
/// Zero external audio files required; safely no-ops in headless mode.
/// </summary>
public partial class VigilAudio : Node
{
    private const float MixRate = 22050f;
    private AudioStreamPlayer sfxPlayer = null!;
    private AudioStreamGeneratorPlayback? sfxPlayback;
    private AudioStreamPlayer ambPlayer = null!;
    private AudioStreamGeneratorPlayback? ambPlayback;

    private float ambPhase1, ambPhase2, ambPhase3;
    private uint crackleRng = 0xCAFEBABEu;
    public bool Muted { get; set; }

    public override void _Ready()
    {
        sfxPlayer = new AudioStreamPlayer
        {
            Stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.25f },
            VolumeDb = -8.5f
        };
        AddChild(sfxPlayer);

        ambPlayer = new AudioStreamPlayer
        {
            Stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.20f },
            VolumeDb = -16.0f
        };
        AddChild(ambPlayer);

        if (DisplayServer.GetName() != "headless")
        {
            sfxPlayer.Play();
            sfxPlayback = sfxPlayer.GetStreamPlayback() as AudioStreamGeneratorPlayback;
            ambPlayer.Play();
            ambPlayback = ambPlayer.GetStreamPlayback() as AudioStreamGeneratorPlayback;
        }
    }

    /// <summary>
    /// Feeds the continuous stereo ambient bed: warm lantern crackle + directional ghost whisper
    /// panned toward the nearest living ghost!
    /// </summary>
    public void UpdateSpatialAmbience(VigilSimulation sim)
    {
        if (ambPlayback == null || Muted) return;
        int avail = ambPlayback.GetFramesAvailable();
        if (avail < 256) return;

        // Find nearest living ghost for directional stereo whisper cue
        float ghostGain = 0f;
        float ghostPan = 0f; // -1 left .. +1 right
        double bestDist = 14.0;
        var listener = sim.Player.Position;

        for (int i = 0; i < sim.Ghosts.Count; i++)
        {
            var g = sim.Ghosts[i];
            if (!g.IsAlive) continue;
            var d = g.Position - listener;
            double dist = d.Length;
            if (dist < bestDist)
            {
                bestDist = dist;
                ghostGain = (float)Math.Clamp(1.0 - dist / 14.0, 0.0, 1.0);
                ghostPan = (float)Math.Clamp(d.x / 6.5, -1.0, 1.0);
            }
        }

        float gL = MathF.Sqrt(0.5f * (1f - ghostPan)) * ghostGain * 0.16f;
        float gR = MathF.Sqrt(0.5f * (1f + ghostPan)) * ghostGain * 0.16f;

        int toPush = Math.Min(avail, 1024);
        for (int i = 0; i < toPush; i++)
        {
            // Haunted minor-second chapel drone + whisper breath
            ambPhase1 += MathF.Tau * 110.0f / MixRate;
            ambPhase2 += MathF.Tau * 116.54f / MixRate;
            ambPhase3 += MathF.Tau * 293.66f / MixRate;
            crackleRng = crackleRng * 1664525u + 1013904223u;
            float n = ((crackleRng >> 16) / 32768f) - 1f;

            // Rare warm lantern flame crackle pop
            float crackle = (crackleRng & 0x7FFu) == 0u ? n * 0.11f : n * 0.008f;
            float chapelBed = (MathF.Sin(ambPhase1) * 0.030f + MathF.Sin(ambPhase2) * 0.014f) + crackle;
            float whisper = (MathF.Sin(ambPhase3) * 0.35f + n * 0.45f) * (0.65f + 0.35f * MathF.Sin(ambPhase1 * 0.12f));

            ambPlayback.PushFrame(new Vector2(chapelBed + whisper * gL, chapelBed + whisper * gR));
        }
    }

    public void PlayUiChime(bool positive = true)
    {
        if (sfxPlayback == null || Muted) return;
        if (positive)
            PushMetallicRing(880f, 1318.5f, 0.12f, 0.16f, pan: 0f);
        else
            PushMetallicRing(440f, 329.6f, 0.10f, 0.14f, pan: 0f);
    }

    public void PlayEventAt(VigilEventKind kind, Vector2d eventWorldPos, Vector2d listenerWorldPos)
    {
        if (sfxPlayback == null || Muted) return;
        var delta = eventWorldPos - listenerWorldPos;
        float dist = (float)delta.Length;
        float atten = Math.Clamp(1.0f - dist / 24.0f, 0.25f, 1.0f);
        float pan = Math.Clamp((float)(delta.x / 7.5), -0.92f, 0.92f);

        switch (kind)
        {
            case VigilEventKind.PerfectParry:
                PushMetallicRing(1174.66f, 1760.0f, 0.28f, 0.36f * atten, pan);
                break;
            case VigilEventKind.PartialDeflect:
                PushMetallicRing(520f, 340f, 0.14f, 0.22f * atten, pan);
                break;
            case VigilEventKind.LightSwing:
                PushSweep(460f, 180f, 0.08f, 0.14f * atten, noiseMix: 0.35f, pan);
                break;
            case VigilEventKind.HeavySwing:
                PushSweep(320f, 110f, 0.16f, 0.22f * atten, noiseMix: 0.45f, pan);
                break;
            case VigilEventKind.RiposteStrike:
                PushMetallicRing(880f, 1320f, 0.24f, 0.32f * atten, pan);
                break;
            case VigilEventKind.HitGhost:
                PushSweep(240f, 110f, 0.11f, 0.24f * atten, noiseMix: 0.20f, pan);
                break;
            case VigilEventKind.HitEtherealResisted:
                PushSweep(720f, 940f, 0.10f, 0.12f * atten, noiseMix: 0.55f, pan);
                break;
            case VigilEventKind.DodgeDash:
                PushSweep(360f, 160f, 0.09f, 0.14f * atten, noiseMix: 0.60f, pan);
                break;
            case VigilEventKind.NearMissDodge:
                PushMetallicRing(659.25f, 987.77f, 0.22f, 0.25f * atten, pan);
                break;
            case VigilEventKind.ArmorShattered:
            case VigilEventKind.PillarShattered:
                PushShatter(0.24f, 0.32f * atten, pan);
                break;
            case VigilEventKind.GhostManifested:
                PushSweep(280f, 560f, 0.20f, 0.20f * atten, noiseMix: 0.15f, pan);
                break;
            case VigilEventKind.GhostStaggered:
                PushMetallicRing(440f, 293.66f, 0.24f, 0.26f * atten, pan);
                break;
            case VigilEventKind.GhostBanished:
                PushMetallicRing(587.33f, 1174.66f, 0.32f, 0.28f * atten, pan);
                break;
            case VigilEventKind.LanternFlash:
                PushSweep(620f, 1280f, 0.20f, 0.24f * atten, noiseMix: 0.20f, pan);
                break;
            case VigilEventKind.SaltSealClosed:
                PushMetallicRing(523.25f, 783.99f, 0.22f, 0.22f * atten, pan);
                break;
            case VigilEventKind.AnchorPlaced:
            case VigilEventKind.AnchorSprung:
                PushMetallicRing(290f, 180f, 0.16f, 0.26f * atten, pan);
                break;
            case VigilEventKind.BellLureRung:
                PushMetallicRing(740f, 1480f, 0.30f, 0.24f * atten, pan);
                break;
            case VigilEventKind.MirrorPlaced:
            case VigilEventKind.MirrorRotated:
            case VigilEventKind.ProjectileReflected:
                PushMetallicRing(1318.5f, 1975.5f, 0.16f, 0.22f * atten, pan);
                break;
            case VigilEventKind.WraithTeleported:
            case VigilEventKind.BossMirrorsSummoned:
                PushSweep(980f, 420f, 0.18f, 0.22f * atten, noiseMix: 0.35f, pan);
                break;
            case VigilEventKind.TeleportBlocked:
                PushMetallicRing(622.25f, 932.33f, 0.18f, 0.22f * atten, pan);
                break;
            case VigilEventKind.ShortcutOpened:
                PushSweep(150f, 82f, 0.28f, 0.28f * atten, noiseMix: 0.25f, pan);
                break;
            case VigilEventKind.PickupCollected:
            case VigilEventKind.ShrineRested:
            case VigilEventKind.GameSaved:
                PushMetallicRing(587.33f, 880.0f, 0.24f, 0.22f * atten, pan);
                break;
            case VigilEventKind.PlayerHurt:
            case VigilEventKind.PlayerDefeated:
                PushSweep(190f, 78f, 0.24f, 0.32f * atten, noiseMix: 0.30f, pan);
                break;
            case VigilEventKind.BossPhase2:
                PushMetallicRing(220f, 329.63f, 0.34f, 0.32f * atten, pan);
                break;
            case VigilEventKind.Victory:
                PushMetallicRing(587.33f, 1174.66f, 0.38f, 0.30f * atten, pan);
                break;
            case VigilEventKind.Footstep:
                PushSweep(120f, 70f, 0.045f, 0.07f * atten, noiseMix: 0.65f, pan);
                break;
        }
    }

    private static (float L, float R) StereoGains(float pan) =>
        (MathF.Sqrt(0.5f * (1f - pan)), MathF.Sqrt(0.5f * (1f + pan)));

    private void PushMetallicRing(float f1, float f2, float duration, float amp, float pan)
    {
        if (sfxPlayback == null) return;
        int frames = Math.Min((int)(duration * MixRate), sfxPlayback.GetFramesAvailable());
        var (gL, gR) = StereoGains(pan);
        float p1 = 0f, p2 = 0f;
        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)Math.Max(1, frames - 1);
            float env = MathF.Exp(-t * 4.8f) * MathF.Min(1f, t * 40f) * amp;
            p1 += MathF.Tau * f1 / MixRate;
            p2 += MathF.Tau * f2 / MixRate;
            float s = (MathF.Sin(p1) * 0.62f + MathF.Sin(p2) * 0.30f + MathF.Sin(p1 * 2.71f) * 0.14f) * env;
            sfxPlayback.PushFrame(new Vector2(s * gL, s * gR));
        }
    }

    private void PushSweep(float fStart, float fEnd, float duration, float amp, float noiseMix, float pan)
    {
        if (sfxPlayback == null) return;
        int frames = Math.Min((int)(duration * MixRate), sfxPlayback.GetFramesAvailable());
        var (gL, gR) = StereoGains(pan);
        float phase = 0f;
        uint rng = 0x1337BEEFu;
        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)Math.Max(1, frames - 1);
            float freq = fStart + (fEnd - fStart) * t;
            float env = MathF.Sin(t * MathF.PI) * amp;
            phase += MathF.Tau * freq / MixRate;
            rng = rng * 1664525u + 1013904223u;
            float noise = ((rng >> 16) / 32768f) - 1f;
            float s = (MathF.Sin(phase) * (1f - noiseMix) + noise * noiseMix) * env;
            sfxPlayback.PushFrame(new Vector2(s * gL, s * gR));
        }
    }

    private void PushShatter(float duration, float amp, float pan)
    {
        if (sfxPlayback == null) return;
        int frames = Math.Min((int)(duration * MixRate), sfxPlayback.GetFramesAvailable());
        var (gL, gR) = StereoGains(pan);
        uint rng = 0x51A77E12u;
        float p = 0f;
        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)Math.Max(1, frames - 1);
            float env = MathF.Exp(-t * 5.2f) * amp;
            rng = rng * 1664525u + 1013904223u;
            float noise = ((rng >> 16) / 32768f) - 1f;
            p += MathF.Tau * (1400f - 850f * t) / MixRate;
            float s = (noise * 0.65f + MathF.Sin(p) * 0.35f) * env;
            sfxPlayback.PushFrame(new Vector2(s * gL, s * gR));
        }
    }
}
