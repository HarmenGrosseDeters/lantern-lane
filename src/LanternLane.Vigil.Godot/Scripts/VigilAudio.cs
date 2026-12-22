using Godot;
using LanternLane.Vigil.Core.Combat;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Procedural Godot 4.8 AudioStreamGenerator foley synthesizer tailored for Soulslite ghost combat
/// (metallic parry ring, partial deflect clank, Voronoi shatter crackle, lantern flash hum, bell lure toll).
/// Zero external audio files required; safely no-ops in headless mode.
/// </summary>
public partial class VigilAudio : Node
{
    private const float MixRate = 22050f;
    private AudioStreamPlayer player = null!;
    private AudioStreamGeneratorPlayback? playback;
    public bool Muted { get; set; }

    public override void _Ready()
    {
        player = new AudioStreamPlayer
        {
            Stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.25f },
            VolumeDb = -9.0f
        };
        AddChild(player);

        if (DisplayServer.GetName() != "headless")
        {
            player.Play();
            playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
        }
    }

    public void PlayEvent(VigilEventKind kind)
    {
        if (playback == null || Muted) return;
        switch (kind)
        {
            case VigilEventKind.PerfectParry:
                PushMetallicRing(1174.66f, 1760.0f, 0.28f, 0.34f);
                break;
            case VigilEventKind.PartialDeflect:
                PushMetallicRing(520f, 340f, 0.14f, 0.22f);
                break;
            case VigilEventKind.LightSwing:
                PushSweep(460f, 180f, 0.08f, 0.14f, noiseMix: 0.35f);
                break;
            case VigilEventKind.HeavySwing:
                PushSweep(320f, 110f, 0.16f, 0.22f, noiseMix: 0.45f);
                break;
            case VigilEventKind.RiposteStrike:
                PushMetallicRing(880f, 1320f, 0.24f, 0.32f);
                break;
            case VigilEventKind.HitGhost:
                PushSweep(240f, 110f, 0.11f, 0.24f, noiseMix: 0.20f);
                break;
            case VigilEventKind.HitEtherealResisted:
                PushSweep(720f, 940f, 0.10f, 0.12f, noiseMix: 0.55f);
                break;
            case VigilEventKind.DodgeDash:
                PushSweep(360f, 160f, 0.09f, 0.14f, noiseMix: 0.60f);
                break;
            case VigilEventKind.NearMissDodge:
                PushMetallicRing(659.25f, 987.77f, 0.22f, 0.24f);
                break;
            case VigilEventKind.ArmorShattered:
            case VigilEventKind.PillarShattered:
                PushShatter(0.24f, 0.30f);
                break;
            case VigilEventKind.GhostManifested:
                PushSweep(280f, 560f, 0.20f, 0.20f, noiseMix: 0.15f);
                break;
            case VigilEventKind.GhostStaggered:
                PushMetallicRing(440f, 293.66f, 0.24f, 0.26f);
                break;
            case VigilEventKind.GhostBanished:
                PushMetallicRing(587.33f, 1174.66f, 0.32f, 0.28f);
                break;
            case VigilEventKind.LanternFlash:
                PushSweep(620f, 1280f, 0.20f, 0.24f, noiseMix: 0.20f);
                break;
            case VigilEventKind.SaltSealClosed:
                PushMetallicRing(523.25f, 783.99f, 0.22f, 0.22f);
                break;
            case VigilEventKind.AnchorPlaced:
            case VigilEventKind.AnchorSprung:
                PushMetallicRing(290f, 180f, 0.16f, 0.26f);
                break;
            case VigilEventKind.BellLureRung:
                PushMetallicRing(740f, 1480f, 0.30f, 0.24f);
                break;
            case VigilEventKind.MirrorPlaced:
            case VigilEventKind.ProjectileReflected:
                PushMetallicRing(1318.5f, 1975.5f, 0.18f, 0.24f);
                break;
            case VigilEventKind.ShortcutOpened:
                PushSweep(150f, 82f, 0.28f, 0.28f, noiseMix: 0.25f);
                break;
            case VigilEventKind.PickupCollected:
            case VigilEventKind.ShrineRested:
                PushMetallicRing(587.33f, 880.0f, 0.26f, 0.22f);
                break;
            case VigilEventKind.PlayerHurt:
            case VigilEventKind.PlayerDefeated:
                PushSweep(190f, 78f, 0.24f, 0.32f, noiseMix: 0.30f);
                break;
            case VigilEventKind.BossPhase2:
                PushMetallicRing(220f, 329.63f, 0.34f, 0.32f);
                break;
            case VigilEventKind.Victory:
                PushMetallicRing(587.33f, 1174.66f, 0.38f, 0.30f);
                break;
            case VigilEventKind.Footstep:
                PushSweep(120f, 70f, 0.045f, 0.08f, noiseMix: 0.65f);
                break;
        }
    }

    private void PushMetallicRing(float f1, float f2, float duration, float amp)
    {
        if (playback == null) return;
        int frames = Math.Min((int)(duration * MixRate), playback.GetFramesAvailable());
        float p1 = 0f, p2 = 0f;
        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)Math.Max(1, frames - 1);
            float env = MathF.Exp(-t * 4.8f) * MathF.Min(1f, t * 40f) * amp;
            p1 += MathF.Tau * f1 / MixRate;
            p2 += MathF.Tau * f2 / MixRate;
            float s = (MathF.Sin(p1) * 0.62f + MathF.Sin(p2) * 0.30f + MathF.Sin(p1 * 2.71f) * 0.14f) * env;
            playback.PushFrame(new Vector2(s, s));
        }
    }

    private void PushSweep(float fStart, float fEnd, float duration, float amp, float noiseMix)
    {
        if (playback == null) return;
        int frames = Math.Min((int)(duration * MixRate), playback.GetFramesAvailable());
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
            playback.PushFrame(new Vector2(s, s));
        }
    }

    private void PushShatter(float duration, float amp)
    {
        if (playback == null) return;
        int frames = Math.Min((int)(duration * MixRate), playback.GetFramesAvailable());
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
            playback.PushFrame(new Vector2(s, s));
        }
    }
}
