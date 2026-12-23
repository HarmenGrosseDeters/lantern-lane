namespace LanternLane.Vigil.Core.Audio;

public enum SynthVoiceKind
{
    MetallicRing,
    Sweep,
    Shatter
}

/// <summary>
/// Pure polyphonic stereo synthesizer mixer for Vigil SFX.
/// Mixes up to <see cref="MaxVoices"/> simultaneous procedural sounds sample-by-sample
/// so overlapping combat, parry, shatter, and UI cues layer cleanly instead of playing
/// sequentially in a single FIFO queue.
/// </summary>
public sealed class VigilAudioMixer
{
    public const float MixRate = 22050f;
    public const int MaxVoices = 24;

    private sealed class SynthVoice
    {
        public SynthVoiceKind Kind;
        public int SampleIndex;
        public int TotalSamples;
        public float F1;
        public float F2;
        public float Amp;
        public float NoiseMix;
        public float GainL;
        public float GainR;
        public float Phase1;
        public float Phase2;
        public uint Rng;
    }

    private readonly List<SynthVoice> voices = new(MaxVoices);
    private readonly object sync = new();
    private uint voiceSeed = 0x1337BEEFu;

    public int ActiveVoiceCount
    {
        get { lock (sync) return voices.Count; }
    }

    public void Clear()
    {
        lock (sync) voices.Clear();
    }

    public void TriggerMetallicRing(float f1, float f2, float durationSec, float amp, float pan)
    {
        AddVoice(new SynthVoice
        {
            Kind = SynthVoiceKind.MetallicRing,
            TotalSamples = Math.Max(1, (int)(durationSec * MixRate)),
            F1 = f1,
            F2 = f2,
            Amp = amp,
            GainL = LeftGain(pan),
            GainR = RightGain(pan)
        });
    }

    public void TriggerSweep(float fStart, float fEnd, float durationSec, float amp, float noiseMix, float pan)
    {
        AddVoice(new SynthVoice
        {
            Kind = SynthVoiceKind.Sweep,
            TotalSamples = Math.Max(1, (int)(durationSec * MixRate)),
            F1 = fStart,
            F2 = fEnd,
            Amp = amp,
            NoiseMix = Math.Clamp(noiseMix, 0f, 1f),
            GainL = LeftGain(pan),
            GainR = RightGain(pan),
            Rng = NextSeed()
        });
    }

    public void TriggerShatter(float durationSec, float amp, float pan)
    {
        AddVoice(new SynthVoice
        {
            Kind = SynthVoiceKind.Shatter,
            TotalSamples = Math.Max(1, (int)(durationSec * MixRate)),
            Amp = amp,
            GainL = LeftGain(pan),
            GainR = RightGain(pan),
            Rng = NextSeed() ^ 0x51A77E12u
        });
    }

    /// <summary>
    /// Renders <paramref name="frameCount"/> stereo frames, summing all active voices concurrently
    /// and applying <paramref name="masterGain"/> * <paramref name="sfxGain"/> with soft tanh limiting.
    /// </summary>
    public void MixFrames(Span<float> outLeft, Span<float> outRight, int frameCount, float masterGain, float sfxGain)
    {
        int n = Math.Min(frameCount, Math.Min(outLeft.Length, outRight.Length));
        outLeft[..n].Clear();
        outRight[..n].Clear();

        float totalGain = Math.Clamp(masterGain, 0f, 1f) * Math.Clamp(sfxGain, 0f, 1f);

        lock (sync)
        {
            for (int vi = voices.Count - 1; vi >= 0; vi--)
            {
                var v = voices[vi];
                int remaining = v.TotalSamples - v.SampleIndex;
                int count = Math.Min(n, remaining);
                float denom = Math.Max(1, v.TotalSamples - 1);

                for (int i = 0; i < count; i++)
                {
                    float t = v.SampleIndex / denom;
                    float sample = RenderSample(v, t);
                    outLeft[i] += sample * v.GainL;
                    outRight[i] += sample * v.GainR;
                    v.SampleIndex++;
                }

                if (v.SampleIndex >= v.TotalSamples)
                    voices.RemoveAt(vi);
            }
        }

        if (totalGain <= 0.0001f)
        {
            outLeft[..n].Clear();
            outRight[..n].Clear();
            return;
        }

        for (int i = 0; i < n; i++)
        {
            outLeft[i] = MathF.Tanh(outLeft[i] * totalGain);
            outRight[i] = MathF.Tanh(outRight[i] * totalGain);
        }
    }

    private static float RenderSample(SynthVoice v, float t)
    {
        switch (v.Kind)
        {
            case SynthVoiceKind.MetallicRing:
            {
                float env = MathF.Exp(-t * 4.8f) * MathF.Min(1f, t * 40f) * v.Amp;
                v.Phase1 += MathF.Tau * v.F1 / MixRate;
                v.Phase2 += MathF.Tau * v.F2 / MixRate;
                return (MathF.Sin(v.Phase1) * 0.62f + MathF.Sin(v.Phase2) * 0.30f + MathF.Sin(v.Phase1 * 2.71f) * 0.14f) * env;
            }
            case SynthVoiceKind.Sweep:
            {
                float freq = v.F1 + (v.F2 - v.F1) * t;
                float env = MathF.Sin(t * MathF.PI) * v.Amp;
                v.Phase1 += MathF.Tau * freq / MixRate;
                v.Rng = v.Rng * 1664525u + 1013904223u;
                float noise = ((v.Rng >> 16) / 32768f) - 1f;
                return (MathF.Sin(v.Phase1) * (1f - v.NoiseMix) + noise * v.NoiseMix) * env;
            }
            default: // Shatter
            {
                float env = MathF.Exp(-t * 5.2f) * v.Amp;
                v.Rng = v.Rng * 1664525u + 1013904223u;
                float noise = ((v.Rng >> 16) / 32768f) - 1f;
                v.Phase1 += MathF.Tau * (1400f - 850f * t) / MixRate;
                return (noise * 0.65f + MathF.Sin(v.Phase1) * 0.35f) * env;
            }
        }
    }

    private void AddVoice(SynthVoice voice)
    {
        lock (sync)
        {
            if (voices.Count >= MaxVoices)
            {
                // Steal the oldest voice that is farthest along in its envelope
                int stealIdx = 0;
                float bestProgress = -1f;
                for (int i = 0; i < voices.Count; i++)
                {
                    float prog = voices[i].SampleIndex / (float)Math.Max(1, voices[i].TotalSamples);
                    if (prog > bestProgress)
                    {
                        bestProgress = prog;
                        stealIdx = i;
                    }
                }
                voices.RemoveAt(stealIdx);
            }
            voices.Add(voice);
        }
    }

    private uint NextSeed()
    {
        voiceSeed = voiceSeed * 1664525u + 1013904223u;
        return voiceSeed;
    }

    private static float LeftGain(float pan)
    {
        float p = Math.Clamp(pan, -1f, 1f);
        return MathF.Sqrt(0.5f * (1f - p));
    }

    private static float RightGain(float pan)
    {
        float p = Math.Clamp(pan, -1f, 1f);
        return MathF.Sqrt(0.5f * (1f + p));
    }
}
