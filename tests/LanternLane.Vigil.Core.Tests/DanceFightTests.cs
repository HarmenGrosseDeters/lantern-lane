using g3;
using LanternLane.Vigil.Core.Armour;
using LanternLane.Vigil.Core.Dance;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public sealed class DanceFightTests(ITestOutputHelper output)
{
    private static bool StepUntilBlow(DanceFight f, DanceBlow blow, Func<int, DanceInput> input, int maxSteps,
        out bool hurt, out bool grazed, out bool deflected, out bool clash, out bool guardBroken)
    {
        hurt = grazed = deflected = clash = guardBroken = false;
        for (int i = 0; i < maxSteps; i++)
        {
            f.Step(input(i));
            foreach (var e in f.Events)
            {
                if (e.Kind == DanceEventKind.HunterHurt) hurt = true;
                if (e.Kind == DanceEventKind.Graze) grazed = true;
                if (e.Kind == DanceEventKind.Deflected) deflected = true;
                if (e.Kind == DanceEventKind.GuardClash) clash = true;
                if (e.Kind == DanceEventKind.GuardBroken) guardBroken = true;
            }
            if (f.Guard.State == DanceState.Recovery && i > 10 && f.Guard.Blow == blow)
                return true;
        }
        return false;
    }

    private static DanceFight SetupClose(double dist = 1.68, double guardX = 9.0, double guardY = 7.6) =>
        new(42, SwiftRoom.Hall(), hunter: new Vector2d(guardX, guardY - dist), guard: new Vector2d(guardX, guardY));

    [Fact]
    public void Duck_physically_clears_HighSweep_and_triggers_Graze()
    {
        var standing = SetupClose(1.65);
        standing.ForceGuardBlow(DanceBlow.HighSweep);
        StepUntilBlow(standing, DanceBlow.HighSweep, _ => new(Vector2d.Zero, Math.PI / 2), 90,
            out bool standHurt, out _, out _, out _, out _);
        Assert.True(standHurt, "Standing still must be hit by HighSweep");

        var ducking = SetupClose(1.65);
        ducking.ForceGuardBlow(DanceBlow.HighSweep);
        int trigger = (int)Math.Round((DanceMoves.Of(DanceBlow.HighSweep).Windup - 0.08) / DanceFight.Dt);
        StepUntilBlow(ducking, DanceBlow.HighSweep,
            i => new(Vector2d.Zero, Math.PI / 2, Evade: i == trigger), 90,
            out bool duckHurt, out bool duckGrazed, out _, out _, out _);
        output.WriteLine($"HighSweep duck: hurt={duckHurt}, grazed={duckGrazed}, grazes={ducking.Grazes}, nearest={ducking.LastNearest:F3} m");
        Assert.False(duckHurt, "Duck must physically clear HighSweep");
        Assert.True(duckGrazed, "Ducking under HighSweep must trigger Graze");
    }

    [Fact]
    public void Hop_physically_clears_LowSweep_and_triggers_Graze()
    {
        var standing = SetupClose(1.65);
        standing.ForceGuardBlow(DanceBlow.LowSweep);
        StepUntilBlow(standing, DanceBlow.LowSweep, _ => new(Vector2d.Zero, Math.PI / 2), 90,
            out bool standHurt, out _, out _, out _, out _);
        Assert.True(standHurt, "Standing still must be hit by LowSweep");

        var ducking = SetupClose(1.65);
        ducking.ForceGuardBlow(DanceBlow.LowSweep);
        int duckTrigger = (int)Math.Round((DanceMoves.Of(DanceBlow.LowSweep).Windup - 0.08) / DanceFight.Dt);
        StepUntilBlow(ducking, DanceBlow.LowSweep,
            i => new(Vector2d.Zero, Math.PI / 2, Evade: i == duckTrigger), 90,
            out bool duckHurt, out _, out _, out _, out _);
        Assert.True(duckHurt, "Ducking must still be hit by LowSweep");

        var hopping = SetupClose(1.65);
        hopping.ForceGuardBlow(DanceBlow.LowSweep);
        int hopTrigger = (int)Math.Round((DanceMoves.Of(DanceBlow.LowSweep).Windup - 0.11) / DanceFight.Dt);
        StepUntilBlow(hopping, DanceBlow.LowSweep,
            i => new(new Vector2d(0, 1), Math.PI / 2, Evade: i == hopTrigger), 90,
            out bool hopHurt, out bool hopGrazed, out _, out _, out _);
        output.WriteLine($"LowSweep hop: hurt={hopHurt}, grazed={hopGrazed}, duckHurt={duckHurt}, nearest={hopping.LastNearest:F3} m");
        Assert.False(hopHurt, "Hop must physically clear LowSweep");
        Assert.True(hopGrazed, "Hopping over LowSweep must trigger Graze");
    }

    [Fact]
    public void SideSlip_physically_clears_Thrust_and_Chop_and_triggers_Graze()
    {
        foreach (var blow in new[] { DanceBlow.Thrust, DanceBlow.OverheadChop })
        {
            var standing = SetupClose(1.85);
            standing.ForceGuardBlow(blow);
            StepUntilBlow(standing, blow, _ => new(Vector2d.Zero, Math.PI / 2), 90,
                out bool standHurt, out _, out _, out _, out _);
            Assert.True(standHurt, $"Standing still must be hit by {blow}");

            var slipping = SetupClose(1.85);
            slipping.ForceGuardBlow(blow);
            int trigger = (int)Math.Round((DanceMoves.Of(blow).Windup - 0.08) / DanceFight.Dt);
            StepUntilBlow(slipping, blow,
                i => new(new Vector2d(1, 0), Math.PI / 2, Evade: i == trigger), 90,
                out bool slipHurt, out bool slipGrazed, out _, out _, out _);
            output.WriteLine($"{blow} slip: hurt={slipHurt}, grazed={slipGrazed}, nearest={slipping.LastNearest:F3} m");
            Assert.False(slipHurt, $"Side-slip must physically clear {blow}");
            Assert.True(slipGrazed, $"Side-slipping past {blow} must trigger Graze");
        }
    }

    [Fact]
    public void Timed_guard_deflects_and_grants_flow_counter_and_guard_posture()
    {
        var f = SetupClose(1.65);
        f.ForceGuardBlow(DanceBlow.HighSweep);
        int raiseAt = (int)Math.Round((DanceMoves.Of(DanceBlow.HighSweep).Windup - 0.06) / DanceFight.Dt);
        StepUntilBlow(f, DanceBlow.HighSweep,
            i => new(Vector2d.Zero, Math.PI / 2, Guard: i >= raiseAt), 90,
            out bool hurt, out _, out bool deflected, out _, out _);
        output.WriteLine($"Timed deflect: hurt={hurt}, deflected={deflected}, guardPosture={f.Guard.Posture}, counterWindow={f.CounterWindow:F2}");
        Assert.False(hurt);
        Assert.True(deflected, "Timed guard raise must deflect HighSweep");
        Assert.True(f.Guard.Posture > 0, "Deflect must build Guard posture");
        Assert.True(f.CounterWindow > 0, "Deflect must open FlowCounter window");
        Assert.Equal(1, f.Tempo);
    }

    [Fact]
    public void Held_guard_blocks_until_posture_breaks()
    {
        var f = SetupClose(1.65);
        bool sawClash = false, sawBreak = false;
        for (int blowIdx = 0; blowIdx < 6 && !sawBreak; blowIdx++)
        {
            f.ForceGuardBlow(DanceBlow.OverheadChop);
            for (int i = 0; i < 65; i++)
            {
                f.Step(new(Vector2d.Zero, Math.PI / 2, Guard: true));
                foreach (var e in f.Events)
                {
                    if (e.Kind == DanceEventKind.GuardClash) sawClash = true;
                    if (e.Kind == DanceEventKind.GuardBroken) sawBreak = true;
                }
                if (sawBreak) break;
            }
        }
        output.WriteLine($"Held guard: sawClash={sawClash}, sawBreak={sawBreak}, hunterHp={f.Hunter.Hp}");
        Assert.True(sawClash, "Holding guard before deflect window must produce GuardClash");
        Assert.True(sawBreak, "Repeatedly holding guard against OverheadChop must break posture");
    }

    [Fact]
    public void Shove_pushes_guard_back_and_triggers_wall_slam_into_wall()
    {
        // Place Guard near the north outer wall (find max Y edge along x = 9.0)
        var room = SwiftRoom.Hall();
        var probe = room.Keep(new Vector2d(9.0, 40.0), DanceFight.GuardRadius);
        double wallY = probe.y;
        var f = new DanceFight(7, room, hunter: new Vector2d(probe.x, wallY - 1.38), guard: new Vector2d(probe.x, wallY - 0.12));
        double beforeDist = f.Guard.Position.Distance(f.Hunter.Position);

        bool sawShove = false, sawSlam = false;
        for (int i = 0; i < 45; i++)
        {
            f.Step(new(new Vector2d(0, 0), Math.PI / 2, Shove: i == 1));
            foreach (var e in f.Events)
            {
                if (e.Kind == DanceEventKind.ShoveHit) sawShove = true;
                if (e.Kind == DanceEventKind.WallSlam) sawSlam = true;
            }
        }
        output.WriteLine($"Wall slam: wallY={wallY:F2}, beforeDist={beforeDist:F2}, sawShove={sawShove}, sawSlam={sawSlam}, guardHp={f.Guard.Hp}, guardPosture={f.Guard.Posture}");
        Assert.True(sawShove, "Neutral Shove at close range must connect");
        Assert.True(sawSlam, "Shoving Guard into the outer wall must trigger WallSlam");
        Assert.True(f.Guard.Posture >= 45, "Shove + WallSlam must deal heavy posture damage (50 raw before decay)");
    }

    [Fact]
    public void Shove_in_open_space_creates_distance()
    {
        var f = SetupClose(1.30);
        double guardStartY = f.Guard.Position.y;
        bool sawShove = false;
        for (int i = 0; i < 45; i++)
        {
            f.Step(new(Vector2d.Zero, Math.PI / 2, Shove: i == 1));
            if (f.Events.Any(e => e.Kind == DanceEventKind.ShoveHit)) sawShove = true;
        }
        double pushed = f.Guard.Position.y - guardStartY;
        output.WriteLine($"Open shove: sawShove={sawShove}, pushed={pushed:F2} m");
        Assert.True(sawShove);
        Assert.True(pushed > 0.65, $"Expected shove to push Guard back > 0.65 m, got {pushed:F2} m");
    }

    [Fact]
    public void Evade_plus_shove_chains_into_dodge_kick_after_clearing_attack()
    {
        var f = SetupClose(1.65);
        f.ForceGuardBlow(DanceBlow.HighSweep);
        int trigger = (int)Math.Round((DanceMoves.Of(DanceBlow.HighSweep).Windup - 0.09) / DanceFight.Dt);
        bool hurt = false, sawKick = false, sawDuckKickBlow = false;
        for (int i = 0; i < 90; i++)
        {
            // Press Evade (Duck), then queue F (Shove) during the evade!
            bool ev = i == trigger;
            bool sh = i == trigger + 3;
            f.Step(new(Vector2d.Zero, Math.PI / 2, Evade: ev, Shove: sh));
            if (f.Hunter.Blow == DanceBlow.DuckKick) sawDuckKickBlow = true;
            foreach (var e in f.Events)
            {
                if (e.Kind == DanceEventKind.HunterHurt) hurt = true;
                if (e.Kind == DanceEventKind.ShoveHit) sawKick = true;
            }
        }
        output.WriteLine($"Duck+Kick: hurt={hurt}, sawDuckKickBlow={sawDuckKickBlow}, sawKick={sawKick}, counterWindow={f.CounterWindow:F2}");
        Assert.False(hurt, "Duck chained with F must still physically clear HighSweep");
        Assert.True(sawDuckKickBlow, "Evade + Shove must chain into DuckKick");
        Assert.True(sawKick, "DuckKick must connect on Guard");
    }

    [Fact]
    public void Determinism_same_seed_and_inputs_match_bit_for_bit()
    {
        var a = DanceBot.Play(1337, DanceBotKind.Dancer, 90);
        var b = DanceBot.Play(1337, DanceBotKind.Dancer, 90);
        Assert.Equal(a.Time, b.Time);
        Assert.Equal(a.Hunter.Hp, b.Hunter.Hp);
        Assert.Equal(a.Guard.Hp, b.Guard.Hp);
        Assert.Equal(a.Hunter.Position.x, b.Hunter.Position.x);
        Assert.Equal(a.Hunter.Position.y, b.Hunter.Position.y);
        Assert.Equal(a.Guard.Position.x, b.Guard.Position.x);
        Assert.Equal(a.Guard.Position.y, b.Guard.Position.y);
        Assert.Equal(a.Grazes, b.Grazes);
        Assert.Equal(a.Deflects, b.Deflects);
        Assert.Equal(a.Shoves, b.Shoves);
    }

    [Fact]
    public void Dance_balance_varied_dancer_wins_and_single_trick_loses()
    {
        var bands = new (DanceBotKind Kind, int Min, int Max)[]
        {
            (DanceBotKind.Dancer, 60, 95),
            (DanceBotKind.Slow, 25, 65),
            (DanceBotKind.MashStrike, 0, 35),
            (DanceBotKind.OnlyDuck, 0, 35),
            (DanceBotKind.OnlyHop, 0, 35),
            (DanceBotKind.OnlyGuard, 0, 35),
            (DanceBotKind.OnlyShove, 0, 35),
        };

        var failures = new List<string>();
        foreach (var (kind, min, max) in bands)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int won = 0, grazes = 0, deflects = 0, shoves = 0, slams = 0, timeouts = 0;
            double totalTime = 0;
            const int n = 40;
            for (uint seed = 1; seed <= n; seed++)
            {
                var f = DanceBot.Play(seed, kind, limit: 75);
                if (f.Won) won++;
                if (!f.Over) timeouts++;
                totalTime += f.Time;
                grazes += f.Grazes;
                deflects += f.Deflects;
                shoves += f.Shoves;
                slams += f.WallSlams;
            }
            int pct = (int)Math.Round(100.0 * won / n);
            output.WriteLine($"{kind,-12}: {pct,3}% won | avgT={totalTime / n:F1}s timeouts={timeouts} | g={grazes / (double)n:F1} d={deflects / (double)n:F1} sh={shoves / (double)n:F1} sl={slams / (double)n:F1} | wall={sw.Elapsed.TotalSeconds:F1}s");
            if (pct < min || pct > max) failures.Add($"{kind}: {pct}% not in [{min}..{max}]");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
