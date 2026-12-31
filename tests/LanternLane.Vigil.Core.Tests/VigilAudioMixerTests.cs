using LanternLane.Vigil.Core.Audio;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilAudioMixerTests
{
    [Fact]
    public void SimultaneousSounds_OverlapInSameTimeWindow_InsteadOfQueuingSequentially()
    {
        var mixer = new VigilAudioMixer();
        // Trigger a hard-left metallic ring and a hard-right shatter at the exact same instant
        mixer.TriggerMetallicRing(880f, 1320f, durationSec: 0.20f, amp: 0.45f, pan: -1.0f);
        mixer.TriggerShatter(durationSec: 0.20f, amp: 0.45f, pan: 1.0f);

        Assert.Equal(2, mixer.ActiveVoiceCount);

        const int block = 1024;
        var left = new float[block];
        var right = new float[block];
        mixer.MixFrames(left, right, block, masterGain: 1.0f, sfxGain: 1.0f);

        // Both channels must carry strong simultaneous energy in the VERY FIRST 46ms window!
        float peakL = left.Max(MathF.Abs);
        float peakR = right.Max(MathF.Abs);
        Assert.True(peakL > 0.15f, $"Expected left-panned metallic ring in first block, peakL={peakL:F4}");
        Assert.True(peakR > 0.15f, $"Expected right-panned shatter overlapping in first block, peakR={peakR:F4}");

        // After 0.22s total (~4850 samples), BOTH voices should have finished together (NOT 0.40s sequential!)
        var drainL = new float[4096];
        var drainR = new float[4096];
        mixer.MixFrames(drainL, drainR, 4096, masterGain: 1.0f, sfxGain: 1.0f);
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void ManyOverlappingLoudVoices_AreSoftLimitedAndRespectVolumeGain()
    {
        var mixer = new VigilAudioMixer();
        for (int i = 0; i < 16; i++)
            mixer.TriggerMetallicRing(440f + i * 50f, 880f + i * 50f, 0.15f, amp: 0.8f, pan: 0f);

        var left = new float[512];
        var right = new float[512];
        mixer.MixFrames(left, right, 512, masterGain: 1.0f, sfxGain: 1.0f);
        Assert.All(left, s => Assert.InRange(s, -1.0f, 1.0f));
        Assert.All(right, s => Assert.InRange(s, -1.0f, 1.0f));

        // Zero master volume yields pure silence
        mixer.MixFrames(left, right, 512, masterGain: 0.0f, sfxGain: 1.0f);
        Assert.All(left, s => Assert.Equal(0.0f, s));
    }

    [Fact]
    public void ExceedingMaxVoices_EnforcesHardVoiceLimit()
    {
        var mixer = new VigilAudioMixer();
        for (int i = 0; i < VigilAudioMixer.MaxVoices + 20; i++)
            mixer.TriggerMetallicRing(300f + i * 20f, 600f + i * 20f, 0.30f, amp: 0.25f, pan: 0f);

        Assert.Equal(VigilAudioMixer.MaxVoices, mixer.ActiveVoiceCount);
    }
}
