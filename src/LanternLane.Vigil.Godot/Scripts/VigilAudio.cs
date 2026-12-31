using Godot;
using g3;
using LanternLane.Vigil.Core.Audio;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Polyphonic spatial stereo procedural synthesizer for Lantern Lane — Vigil:
/// <list type="bullet">
///   <item>Mixes up to 24 simultaneous stereo SFX voices via <see cref="VigilAudioMixer"/> so overlapping sounds layer cleanly instead of queuing sequentially,</item>
///   <item>True left/right stereo panning, distance attenuation, and live Master/SFX/Ambience volume controls,</item>
///   <item>Continuous directional eerie ghost whisper cue + warm lantern flame crackle bed.</item>
/// </list>
/// Zero external audio files required; safely no-ops in headless mode.
/// </summary>
public partial class VigilAudio : Node
{
    private const float MixRate = VigilAudioMixer.MixRate;
    private const int MixChunkSize = 1024;

    private readonly VigilAudioMixer mixer = new();
    private readonly float[] mixLeft = new float[MixChunkSize];
    private readonly float[] mixRight = new float[MixChunkSize];

    private AudioStreamPlayer sfxPlayer = null!;
    private AudioStreamGeneratorPlayback? sfxPlayback;
    private AudioStreamPlayer ambPlayer = null!;
    private AudioStreamGeneratorPlayback? ambPlayback;

    private float ambPhase1, ambPhase2, ambPhase3;
    private uint crackleRng = 0xCAFEBABEu;

    public bool Muted { get; set; }
    public float MasterVolume { get; set; } = 0.85f;
    public float SfxVolume { get; set; } = 0.90f;
    public float AmbienceVolume { get; set; } = 0.70f;

    public override void _Ready()
    {
        sfxPlayer = new AudioStreamPlayer
        {
            Stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.08f },
            VolumeDb = -6.0f
        };
        AddChild(sfxPlayer);

        ambPlayer = new AudioStreamPlayer
        {
            Stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.16f },
            VolumeDb = -14.0f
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

    public void ApplySettings(VigilSettings settings)
    {
        MasterVolume = settings.MasterVolume;
        SfxVolume = settings.SfxVolume;
        AmbienceVolume = settings.AmbienceVolume;
    }

    public override void _Process(double delta)
    {
        PumpPolyphonicSfx();
    }

    private void PumpPolyphonicSfx()
    {
        if (sfxPlayback == null) return;
        int avail = sfxPlayback.GetFramesAvailable();
        if (avail <= 0) return;

        float effMaster = Muted ? 0f : MasterVolume;
        while (avail > 0)
        {
            int n = Math.Min(avail, MixChunkSize);
            mixer.MixFrames(mixLeft, mixRight, n, effMaster, SfxVolume);
            for (int i = 0; i < n; i++)
                sfxPlayback.PushFrame(new Vector2(mixLeft[i], mixRight[i]));
            avail -= n;
        }
    }

    /// <summary>
    /// Feeds the continuous stereo ambient bed: warm lantern crackle + directional ghost whisper
    /// panned toward the nearest living ghost.
    /// </summary>
    public void UpdateSpatialAmbience(VigilSimulation sim, bool quietMenuMode = false)
    {
        if (ambPlayback == null) return;
        int avail = ambPlayback.GetFramesAvailable();
        if (avail < 256) return;

        float ambScale = (Muted ? 0f : MasterVolume * AmbienceVolume) * (quietMenuMode ? 0.55f : 1.0f);

        float ghostGain = 0f;
        float ghostPan = 0f;
        if (!quietMenuMode)
        {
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
        }

        float gL = MathF.Sqrt(0.5f * (1f - ghostPan)) * ghostGain * 0.16f;
        float gR = MathF.Sqrt(0.5f * (1f + ghostPan)) * ghostGain * 0.16f;

        int toPush = Math.Min(avail, 1024);
        for (int i = 0; i < toPush; i++)
        {
            ambPhase1 += MathF.Tau * 110.0f / MixRate;
            ambPhase2 += MathF.Tau * 116.54f / MixRate;
            ambPhase3 += MathF.Tau * 293.66f / MixRate;
            crackleRng = crackleRng * 1664525u + 1013904223u;
            float n = ((crackleRng >> 16) / 32768f) - 1f;

            float crackle = (crackleRng & 0x7FFu) == 0u ? n * 0.11f : n * 0.008f;
            float chapelBed = (MathF.Sin(ambPhase1) * 0.030f + MathF.Sin(ambPhase2) * 0.014f) + crackle;
            float whisper = (MathF.Sin(ambPhase3) * 0.35f + n * 0.45f) * (0.65f + 0.35f * MathF.Sin(ambPhase1 * 0.12f));

            ambPlayback.PushFrame(new Vector2((chapelBed + whisper * gL) * ambScale, (chapelBed + whisper * gR) * ambScale));
        }
    }

    public void PlayUiChime(bool positive = true)
    {
        if (Muted) return;
        if (positive)
            mixer.TriggerMetallicRing(880f, 1318.5f, 0.14f, 0.22f, pan: 0f);
        else
            mixer.TriggerMetallicRing(440f, 329.6f, 0.12f, 0.18f, pan: 0f);
    }

    public void PlayPolyphonicPreviewChord()
    {
        if (Muted) return;
        mixer.TriggerMetallicRing(587.33f, 880.0f, 0.32f, 0.24f, pan: -0.45f);
        mixer.TriggerMetallicRing(880.0f, 1318.5f, 0.36f, 0.24f, pan: 0.0f);
        mixer.TriggerMetallicRing(1174.66f, 1760.0f, 0.40f, 0.22f, pan: 0.45f);
    }

    public void PlayEventAt(VigilEventKind kind, Vector2d eventWorldPos, Vector2d listenerWorldPos)
    {
        if (Muted) return;
        var delta = eventWorldPos - listenerWorldPos;
        float dist = (float)delta.Length;
        float atten = Math.Clamp(1.0f - dist / 24.0f, 0.25f, 1.0f);
        float pan = Math.Clamp((float)(delta.x / 7.5), -0.92f, 0.92f);

        switch (kind)
        {
            case VigilEventKind.PerfectParry:
                mixer.TriggerMetallicRing(1174.66f, 1760.0f, 0.30f, 0.38f * atten, pan);
                break;
            case VigilEventKind.PartialDeflect:
                mixer.TriggerMetallicRing(520f, 340f, 0.15f, 0.24f * atten, pan);
                break;
            case VigilEventKind.LightSwing:
                mixer.TriggerSweep(460f, 180f, 0.09f, 0.16f * atten, noiseMix: 0.35f, pan);
                break;
            case VigilEventKind.HeavySwing:
                mixer.TriggerSweep(320f, 110f, 0.17f, 0.24f * atten, noiseMix: 0.45f, pan);
                break;
            case VigilEventKind.RiposteStrike:
                mixer.TriggerMetallicRing(880f, 1320f, 0.26f, 0.34f * atten, pan);
                break;
            case VigilEventKind.HitGhost:
                mixer.TriggerSweep(240f, 110f, 0.12f, 0.26f * atten, noiseMix: 0.20f, pan);
                break;
            case VigilEventKind.HitEtherealResisted:
                mixer.TriggerSweep(720f, 940f, 0.11f, 0.14f * atten, noiseMix: 0.55f, pan);
                break;
            case VigilEventKind.DodgeDash:
                mixer.TriggerSweep(360f, 160f, 0.10f, 0.16f * atten, noiseMix: 0.60f, pan);
                break;
            case VigilEventKind.NearMissDodge:
                mixer.TriggerMetallicRing(659.25f, 987.77f, 0.24f, 0.26f * atten, pan);
                break;
            case VigilEventKind.ArmorShattered:
            case VigilEventKind.PillarShattered:
                mixer.TriggerShatter(0.26f, 0.34f * atten, pan);
                break;
            case VigilEventKind.GhostManifested:
                mixer.TriggerSweep(280f, 560f, 0.22f, 0.22f * atten, noiseMix: 0.15f, pan);
                break;
            case VigilEventKind.GhostStaggered:
                mixer.TriggerMetallicRing(440f, 293.66f, 0.26f, 0.28f * atten, pan);
                break;
            case VigilEventKind.GhostBanished:
                mixer.TriggerMetallicRing(587.33f, 1174.66f, 0.34f, 0.30f * atten, pan);
                break;
            case VigilEventKind.LanternFlash:
                mixer.TriggerSweep(620f, 1280f, 0.22f, 0.26f * atten, noiseMix: 0.20f, pan);
                break;
            case VigilEventKind.SaltSealClosed:
                mixer.TriggerMetallicRing(523.25f, 783.99f, 0.24f, 0.24f * atten, pan);
                break;
            case VigilEventKind.AnchorPlaced:
            case VigilEventKind.AnchorSprung:
                mixer.TriggerMetallicRing(290f, 180f, 0.18f, 0.28f * atten, pan);
                break;
            case VigilEventKind.BellLureRung:
                mixer.TriggerMetallicRing(740f, 1480f, 0.32f, 0.26f * atten, pan);
                break;
            case VigilEventKind.MirrorPlaced:
            case VigilEventKind.MirrorRotated:
            case VigilEventKind.ProjectileReflected:
                mixer.TriggerMetallicRing(1318.5f, 1975.5f, 0.18f, 0.24f * atten, pan);
                break;
            case VigilEventKind.WraithTeleported:
            case VigilEventKind.BossMirrorsSummoned:
                mixer.TriggerSweep(980f, 420f, 0.20f, 0.24f * atten, noiseMix: 0.35f, pan);
                break;
            case VigilEventKind.TeleportBlocked:
                mixer.TriggerMetallicRing(622.25f, 932.33f, 0.20f, 0.24f * atten, pan);
                break;
            case VigilEventKind.ShortcutOpened:
                mixer.TriggerSweep(150f, 82f, 0.30f, 0.30f * atten, noiseMix: 0.25f, pan);
                break;
            case VigilEventKind.PickupCollected:
            case VigilEventKind.ShrineRested:
            case VigilEventKind.GameSaved:
                mixer.TriggerMetallicRing(587.33f, 880.0f, 0.26f, 0.24f * atten, pan);
                break;
            case VigilEventKind.PlayerHurt:
            case VigilEventKind.PlayerDefeated:
                mixer.TriggerSweep(190f, 78f, 0.26f, 0.34f * atten, noiseMix: 0.30f, pan);
                break;
            case VigilEventKind.BossPhase2:
                mixer.TriggerMetallicRing(220f, 329.63f, 0.36f, 0.34f * atten, pan);
                break;
            case VigilEventKind.Victory:
                mixer.TriggerMetallicRing(587.33f, 880.0f, 0.45f, 0.28f * atten, -0.3f);
                mixer.TriggerMetallicRing(880.0f, 1318.5f, 0.50f, 0.28f * atten, 0.3f);
                break;
            case VigilEventKind.Footstep:
                mixer.TriggerSweep(120f, 70f, 0.045f, 0.075f * atten, noiseMix: 0.65f, pan);
                break;
        }
    }
}
