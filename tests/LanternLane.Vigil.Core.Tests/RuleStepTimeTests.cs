using System.Diagnostics;
using LanternLane.Vigil.Core.Duel;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>Tests that read the clock run after all others and alone: beside fights on every core the clock measures those too.</summary>
[CollectionDefinition(nameof(OnTheirOwn), DisableParallelization = true)]
public sealed class OnTheirOwn { }

[Collection(nameof(OnTheirOwn))]
public sealed class RuleStepTimeTests(ITestOutputHelper output)
{
    [Fact]
    public void BellRinger_UnderHalfMillisecondRuleStep()
    {
        var crypt = BellRingerTests.LoadCryptRoom();
        // two whole fights first: until then the compiler has not finished with the code, alone that more than doubles the time
        for (int i = 0; i < 2; i++) DuelBots.Play(BellRingerBots.LureAndMix, seed: 13, limit: 90, fight: s => DuelSimulation.LowCrypt(crypt, s, withLurker: true));

        // Benchmark rule step time in Low Crypt (with Lurker active at 40% HP lost)
        var sim = DuelSimulation.LowCrypt(crypt, seed: 21, withLurker: true);
        var rng = new Random(99);
        var mem = new Dictionary<string, double>();
        // Warmup
        for (int i = 0; i < 120; i++) sim.Step(BellRingerBots.BellAdapting(sim, rng, mem));

        const int ticks = 2400;
        var sw = new Stopwatch();
        double totalMs = 0;
        for (int i = 0; i < ticks; i++)
        {
            if (sim.Won || sim.Lost) { sim = DuelSimulation.LowCrypt(crypt, (uint)(22 + i), withLurker: true); mem.Clear(); }
            var inp = BellRingerBots.BellAdapting(sim, rng, mem);
            sw.Restart();
            sim.Step(inp);
            sw.Stop();
            totalMs += sw.Elapsed.TotalMilliseconds;
        }
        double meanMs = totalMs / ticks;
        output.WriteLine($"[Bell-Ringer Crypt Benchmark (with Lurker)] mean rule step = {meanMs:0.000} ms (limit 0.500 ms)");
        Assert.True(meanMs < 0.5, $"Bell-Ringer rule step exceeded 0.5 ms limit: {meanMs:0.000} ms");
    }
}
