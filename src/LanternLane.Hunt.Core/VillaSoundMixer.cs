using System.Buffers.Binary;

namespace LanternLane.Hunt.Core;

/// <summary>
/// Pure C# 22050 Hz stereo PCM software mixer for VillaSoundEngine.
/// Mixes up to 32 simultaneous one-shot voices + continuous room ambience + continuous Ear Trumpet
/// ghost breathing with exact equal-power stereo panning, exact dB attenuation, 900 Hz 2nd-order
/// Butterworth low-pass muffling, -6 dB room ducking, -12 dB Ear Trumpet ducking, and Master/Ghost/Room sliders.
/// Shared identically by Godot's live AudioStreamGenerator and offline with-sound video rendering.
/// </summary>
public sealed class VillaSoundMixer
{
    public const int SampleRate = 22050;

    private readonly Dictionary<string, float[]> clips = new(StringComparer.OrdinalIgnoreCase);

    // 900 Hz Butterworth low-pass biquad coefficients at 22050 Hz
    private readonly double lpB0, lpB1, lpB2, lpA1, lpA2;

    // Continuous ambience & Ear Trumpet breathing cursors
    private string currentAmbClip = "";
    private double ambPos;
    private double ambFade;
    private string fadingAmbClip = "";
    private double fadingAmbPos, fadingAmbGain;
    private const double AmbienceFadePerSample = 1.0 / (0.9 * SampleRate);
    private const float MakeupGain = 1.78f; // +5 dB: the whole mix was too quiet for a television or laptop
    private const float Knee = 0.72f;       // above this the limiter bends the wave softly
    private double breathPos;
    private double breathGainSmooth;

    public VillaSoundMixer()
    {
        double w0 = 2.0 * Math.PI * VillaSoundEngine.MuffleCutoffHz / SampleRate;
        double cos = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2.0 * 0.70710678);
        double a0 = 1.0 + alpha;
        lpB0 = ((1.0 - cos) * 0.5) / a0;
        lpB1 = (1.0 - cos) / a0;
        lpB2 = ((1.0 - cos) * 0.5) / a0;
        lpA1 = (-2.0 * cos) / a0;
        lpA2 = (1.0 - alpha) / a0;
    }

    public int LoadedClipCount => clips.Count;

    public bool LoadWavBytes(string name, ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 44) return false;
        // Parse RIFF WAV (16-bit PCM, mono or stereo)
        int offset = 12;
        int channels = 1;
        int bitsPerSample = 16;
        while (offset + 8 <= bytes.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(bytes.Slice(offset, 4));
            int size = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(offset + 4, 4));
            int body = offset + 8;
            if (body + size > bytes.Length) size = bytes.Length - body;

            if (id == "fmt " && size >= 16)
            {
                channels = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(body + 2, 2));
                bitsPerSample = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(body + 14, 2));
            }
            else if (id == "data" && bitsPerSample == 16 && channels >= 1)
            {
                int frameBytes = channels * 2;
                int frames = size / frameBytes;
                var pcm = new float[frames];
                for (int i = 0; i < frames; i++)
                {
                    int p = body + i * frameBytes;
                    if (channels == 1)
                    {
                        pcm[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(p, 2)) / 32768f;
                    }
                    else
                    {
                        float l = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(p, 2)) / 32768f;
                        float r = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(p + 2, 2)) / 32768f;
                        pcm[i] = (l + r) * 0.5f;
                    }
                }
                clips[name] = pcm;
                return true;
            }

            offset = body + size + (size & 1);
        }
        return false;
    }

    public void LoadDirectory(string dirPath)
    {
        if (!System.IO.Directory.Exists(dirPath)) return;
        foreach (string file in System.IO.Directory.GetFiles(dirPath, "*.wav"))
        {
            byte[] data = System.IO.File.ReadAllBytes(file);
            LoadWavBytes(System.IO.Path.GetFileName(file), data);
        }
    }

    public void MixStereo(VillaSoundEngine engine, Span<float> interleavedStereo, int frameCount)
    {
        interleavedStereo.Slice(0, frameCount * 2).Clear();

        double master = Math.Clamp(engine.MasterVolume, 0.0, 1.0);
        if (master <= 1e-4) return;

        double ghostVol = Math.Clamp(engine.GhostVolume, 0.0, 1.0);
        double roomVol = Math.Clamp(engine.RoomVolume, 0.0, 1.0);
        double otherDuckLin = VillaSoundEngine.DbToLinear(engine.OtherDuckDb);
        double roomDuckLin = VillaSoundEngine.DbToLinear(engine.RoomDuckDb);

        // 1. Mix all active one-shot / scheduled voices (up to 32 simultaneously, never cutting each other off!)
        for (int vi = 0; vi < engine.Voices.Count; vi++)
        {
            var v = engine.Voices[vi];
            if (!v.Active || v.DelaySec > 0) continue;
            if (!clips.TryGetValue(v.ClipName, out var buf) || buf.Length == 0)
            {
                v.Active = false;
                continue;
            }

            double busVol = v.Bus switch
            {
                VillaSoundBus.Ghost => ghostVol,
                VillaSoundBus.Room => roomVol * roomDuckLin,
                _ => 1.0
            };
            // Ear Trumpet drops ALL other sounds by -12 dB (except continuous Ear Trumpet breathing & Thermometer).
            double earDuck = (v.Bus == VillaSoundBus.Instrument) ? 1.0 : otherDuckLin;
            double muffleTrimDb = v.Muffled ? -1.5 : 0.0;
            double gain = master * busVol * earDuck * VillaSoundEngine.DbToLinear(v.BaseGainDb + v.DistanceDb + muffleTrimDb);

            double panAngle = (Math.Clamp(v.Pan, -1.0, 1.0) + 1.0) * Math.PI * 0.25;
            double gL = gain * Math.Cos(panAngle);
            double gR = gain * Math.Sin(panAngle);
            double step = Math.Clamp(v.Pitch, 0.4, 2.5);
            bool muffled = v.Muffled;

            for (int f = 0; f < frameCount; f++)
            {
                int i0 = (int)v.SamplePos;
                if (i0 >= buf.Length)
                {
                    v.Active = false;
                    break;
                }
                int i1 = Math.Min(i0 + 1, buf.Length - 1);
                double frac = v.SamplePos - i0;
                double s = buf[i0] + (buf[i1] - buf[i0]) * frac;
                v.SamplePos += step;

                if (muffled)
                {
                    double y = lpB0 * s + lpB1 * v.LpX1 + lpB2 * v.LpX2 - lpA1 * v.LpY1 - lpA2 * v.LpY2;
                    v.LpX2 = v.LpX1; v.LpX1 = s;
                    v.LpY2 = v.LpY1; v.LpY1 = y;
                    s = y;
                }

                interleavedStereo[f * 2] += (float)(s * gL);
                interleavedStereo[f * 2 + 1] += (float)(s * gR);
            }
        }

        // 2. Mix quiet per-room ambience loop (drops -6 dB when ghost audible, -12 dB when Ear Trumpet active!)
        //    Going into another room fades from one loop to the other.
        string wantAmb = engine.ActiveRoomAmbienceClip ?? "";
        if (wantAmb != currentAmbClip)
        {
            (fadingAmbClip, fadingAmbPos, fadingAmbGain) = (currentAmbClip, ambPos, ambFade);
            currentAmbClip = wantAmb;
            ambPos = 0;
            ambFade = 0;
        }
        if (fadingAmbGain > 1e-4 && clips.TryGetValue(fadingAmbClip, out var oldBuf) && oldBuf.Length > 0)
        {
            double g = master * roomVol * roomDuckLin * otherDuckLin * VillaSoundEngine.DbToLinear(engine.RoomAmbienceBaseDb) * 0.7071;
            for (int f = 0; f < frameCount && fadingAmbGain > 0; f++)
            {
                float s = (float)(oldBuf[(int)fadingAmbPos % oldBuf.Length] * g * fadingAmbGain);
                interleavedStereo[f * 2] += s;
                interleavedStereo[f * 2 + 1] += s;
                fadingAmbPos += 1.0;
                fadingAmbGain -= AmbienceFadePerSample;
            }
        }
        if (clips.TryGetValue(currentAmbClip, out var ambBuf) && ambBuf.Length > 0)
        {
            double ambGain = master * roomVol * roomDuckLin * otherDuckLin * VillaSoundEngine.DbToLinear(engine.RoomAmbienceBaseDb);
            if (ambGain > 1e-5)
            {
                for (int f = 0; f < frameCount; f++)
                {
                    int idx = (int)ambPos % ambBuf.Length;
                    float s = (float)(ambBuf[idx] * ambGain * ambFade * 0.7071);
                    ambFade = Math.Min(1.0, ambFade + AmbienceFadePerSample);
                    interleavedStereo[f * 2] += s;
                    interleavedStereo[f * 2 + 1] += s;
                    ambPos += 1.0;
                    if (ambPos >= ambBuf.Length) ambPos -= ambBuf.Length;
                }
            }
        }

        // 3. Mix continuous Ear Trumpet ghost breathing (from ghost's side, pitch = above/below/same floor!)
        double targetBreath = engine.EarTrumpetActive ? 1.0 : 0.0;
        if (clips.TryGetValue("ghost_breath.wav", out var bBuf) && bBuf.Length > 0)
        {
            double baseB = master * ghostVol * VillaSoundEngine.DbToLinear(-6.0 + engine.EarBreathDistanceDb * 0.55);
            double panAngle = (Math.Clamp(engine.EarBreathPan, -1.0, 1.0) + 1.0) * Math.PI * 0.25;
            double bL = baseB * Math.Cos(panAngle);
            double bR = baseB * Math.Sin(panAngle);
            double step = Math.Clamp(engine.EarBreathPitch, 0.5, 2.0);
            for (int f = 0; f < frameCount; f++)
            {
                breathGainSmooth += (targetBreath - breathGainSmooth) * 0.0025;
                if (breathGainSmooth > 1e-4)
                {
                    int i0 = (int)breathPos % bBuf.Length;
                    int i1 = (i0 + 1) % bBuf.Length;
                    double frac = breathPos - Math.Floor(breathPos);
                    double s = (bBuf[i0] + (bBuf[i1] - bBuf[i0]) * frac) * breathGainSmooth;
                    interleavedStereo[f * 2] += (float)(s * bL);
                    interleavedStereo[f * 2 + 1] += (float)(s * bR);
                    breathPos += step;
                    if (breathPos >= bBuf.Length) breathPos -= bBuf.Length;
                }
            }
        }

        // 4. Mix soft procedural music ONLY when ActiveMusicClip is set (Menu, Tug-of-War Catch, or Ending Finale!)
        double musicVol = Math.Clamp(engine.MusicVolume, 0.0, 1.0);
        string wantMusic = engine.ActiveMusicClip ?? "";
        if (!string.IsNullOrEmpty(wantMusic) && wantMusic != currentMusicClip)
        {
            currentMusicClip = wantMusic;
            musicPos = 0.0;
        }
        double targetMusic = (!string.IsNullOrEmpty(wantMusic) && musicVol > 1e-4) ? 1.0 : 0.0;
        if (!string.IsNullOrEmpty(currentMusicClip) && clips.TryGetValue(currentMusicClip, out var mBuf) && mBuf.Length > 0)
        {
            double mBase = master * musicVol * VillaSoundEngine.DbToLinear(-7.0);
            for (int f = 0; f < frameCount; f++)
            {
                musicGainSmooth += (targetMusic - musicGainSmooth) * 0.0012;
                if (musicGainSmooth > 1e-4)
                {
                    int idx = (int)musicPos % mBuf.Length;
                    float s = (float)(mBuf[idx] * mBase * musicGainSmooth * 0.7071);
                    interleavedStereo[f * 2] += s;
                    interleavedStereo[f * 2 + 1] += s;
                    musicPos += 1.0;
                    if (musicPos >= mBuf.Length) musicPos -= mBuf.Length;
                }
            }
        }

        // Soft limiter so overlapping loud events are never sudden or harshly clipped
        for (int i = 0; i < frameCount * 2; i++)
        {
            float v = interleavedStereo[i] * MakeupGain, a = MathF.Abs(v);
            interleavedStereo[i] = a <= Knee ? v : MathF.CopySign(Knee + (1f - Knee) * MathF.Tanh((a - Knee) / (1f - Knee)), v);
        }
    }

    private string currentMusicClip = "";
    private double musicPos;
    private double musicGainSmooth;
}
