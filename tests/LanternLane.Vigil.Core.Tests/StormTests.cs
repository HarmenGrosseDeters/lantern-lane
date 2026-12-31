using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class StormTests
{
    private static double[] Night(bool soft) => Enumerable.Range(0, 60 * 120).Select(i => Storm.Flash(i / 60.0, soft)).ToArray();

    [Fact]
    public void BoltsAreRare_AndEveryThirdOneIsNear()
    {
        var sky = Night(false);
        Assert.All(sky, v => Assert.InRange(v, 0, 1));
        Assert.True(sky.Count(v => v > 0.02) < sky.Length * 0.1);
        Assert.True(Storm.Flash(Storm.First + 0.05) > 0.9);
        Assert.InRange(Storm.Flash(Storm.First + Storm.Period + 0.05), 0.2, Storm.Far + 0.01);
        Assert.InRange(Storm.Flash(Storm.First + Storm.NearEvery * Storm.Period + 0.05), 0.9, 1);
        Assert.Equal(0, Storm.Flash(double.NaN));
        Assert.Equal(0, Storm.Flash(Storm.First - 0.1));
    }

    [Fact]
    public void WeakerFlashesStayWeak_AndSwellWithoutFlicker()
    {
        var sky = Night(true);
        Assert.True(sky.Max() <= Storm.Soft + 1e-9);
        // no jump from one picture to the next
        for (int i = 1; i < sky.Length; i++) Assert.True(Math.Abs(sky[i] - sky[i - 1]) < 0.02);
    }

    [Fact]
    public void EveryBoltIsHeardOnce_NearSoonAndFarLater()
    {
        var heard = new List<(double At, bool Near)>();
        double before = 0;
        for (int i = 1; i <= 60 * 60; i++)
        {
            double now = i / 60.0;
            if (Storm.Thunder(before, now) is { } near) heard.Add((now, near));
            before = now;
        }
        Assert.Equal(8, heard.Count);
        for (int k = 0; k < heard.Count; k++)
        {
            Assert.Equal(k % 3 == 0, heard[k].Near);
            Assert.Equal(Storm.First + k * Storm.Period + (heard[k].Near ? Storm.NearThunder : Storm.FarThunder), heard[k].At, 1);
        }
        Assert.Null(Storm.Thunder(5, 5));
        Assert.Null(Storm.Thunder(double.NaN, 9));
    }

    [Fact]
    public void TheChoiceOfWeakFlashesIsSaved()
    {
        Assert.False(DuelProfile.FromJson(null).SoftFlashes);
        var p = DuelProfile.FromJson(null);
        p.SoftFlashes = true;
        Assert.True(DuelProfile.FromJson(p.ToJson()).SoftFlashes);
    }
}
