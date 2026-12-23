using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>
/// End-to-end deterministic Soulslite playtest bot that drives <see cref="VigilSimulation"/>
/// purely through <see cref="VigilInput"/> (movement, lantern aim, parries, dodges, attacks,
/// ripostes, levers, pickups, and exits) without teleporting or mutating state.
/// </summary>
public sealed class VigilPlaytestBotTests
{
    private readonly ITestOutputHelper output;

    public VigilPlaytestBotTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void PlaytestBot_CompletesFullChapel_AndSavesWin()
    {
        var bp = LevelLoader.LoadEmbedded("chapel");
        var sim = new VigilSimulation(bp);

        var result = RunBot(sim, maxTicks: 60 * 240, requireExitReached: true);

        Assert.True(sim.VictoryAchieved, $"Bot failed to complete Chapel in {result.Ticks} ticks. {result.DebugSummary}");
        Assert.True(sim.BossDefeated, "Expected Chapel boss to be banished.");
        Assert.True(result.ReachedExit, $"Expected bot to reach Chapel exit in Sanctuary. {result.DebugSummary}");
        Assert.True(result.EnteredRooms.Count >= 4,
            $"Expected bot to traverse all 4 Chapel areas, visited: {string.Join(", ", result.EnteredRooms)}");
        Assert.Contains("chapel", sim.CompletedLevelIds);
        Assert.True(result.PerfectParries >= 1, $"Expected bot to land at least 1 parry, got {result.PerfectParries}.");
        Assert.True(result.GameSaves >= 1, "Expected win/shortcut progress to emit GameSaved.");

        // Verify saved progress round-trips the win cleanly
        string saveJson = sim.ExportSaveJson();
        var reloaded = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        Assert.True(reloaded.ApplySaveJson(saveJson));
        Assert.True(reloaded.VictoryAchieved);
        Assert.True(reloaded.BossDefeated);
        Assert.Contains("chapel", reloaded.CompletedLevelIds);
    }

    [Fact]
    public void PlaytestBot_CompletesNewDataOnlyCryptTrialRoom_AndReachesExit()
    {
        var bp = LevelLoader.LoadEmbedded("crypt_trial");
        var sim = new VigilSimulation(bp);

        var result = RunBot(sim, maxTicks: 60 * 240, requireExitReached: true);

        Assert.True(sim.VictoryAchieved, $"Bot failed to complete Crypt Trial in {result.Ticks} ticks. {result.DebugSummary}");
        Assert.True(sim.BossDefeated, "Expected Crypt Trial boss (Glockenhüter der Gruft) to be banished.");
        Assert.True(sim.Levers.All(l => l.Pulled), "Expected bot to pull the Mirror Chamber lever to unlock the Crypt Gate.");
        Assert.True(result.ReachedExit, $"Expected bot to reach Crypt Trial exit. {result.DebugSummary}");
        Assert.Contains("crypt_trial", sim.CompletedLevelIds);
        Assert.True(result.EnteredRooms.Count >= 4,
            $"Expected bot to traverse all 4 chambers of crypt_trial, visited: {string.Join(", ", result.EnteredRooms)}");

        // Verify saved progress preserves win on crypt_trial
        string saveJson = sim.ExportSaveJson();
        var reloaded = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        Assert.True(reloaded.ApplySaveJson(saveJson));
        Assert.True(reloaded.VictoryAchieved);
        Assert.True(reloaded.BossDefeated);
        Assert.Contains("crypt_trial", reloaded.CompletedLevelIds);
    }

    [Fact]
    public void HeavyAttackOnlyBot_WinsCryptTrial_AtMost1Of16()
    {
        const int runs = 16;
        const int maxTicks = 60 * 300;
        var wonFlags = new bool[runs];
        var deathsPerRun = new int[runs];

        Parallel.For(0, runs, seed =>
        {
            var sim = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
            var res = RunHeavyOnlyBot(sim, seed, maxTicks);
            wonFlags[seed] = sim.VictoryAchieved;
            deathsPerRun[seed] = res.Deaths;
        });

        int wins = wonFlags.Count(w => w);
        int deathsTotal = deathsPerRun.Sum();
        output.WriteLine($"HeavyAttackOnlyBot on crypt_trial (300s): wins={wins}/{runs}, totalDeaths={deathsTotal}");

        Assert.True(wins <= 1,
            $"Heavy-attack-only bot won {wins}/{runs} runs in crypt_trial (expected <= 1/16; total player deaths={deathsTotal}).");
    }

    [Fact]
    public void StandAndMashBot_NeverWinsCryptTrial()
    {
        const int runs = 8;
        int wins = 0;

        for (int seed = 0; seed < runs; seed++)
        {
            var sim = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
            RunStandAndMashBot(sim, seed, maxTicks: 60 * 60);
            if (sim.VictoryAchieved) wins++;
        }

        Assert.Equal(0, wins);
    }

    [Fact]
    public void AveragePlayerBot_WinsCryptTrial_AtLeast20Of24()
    {
        const int runs = 24;
        const int maxTicks = 60 * 300; // 300 seconds at 60 Hz
        var wonFlags = new bool[runs];
        var deathsPerRun = new int[runs];

        Parallel.For(0, runs, seed =>
        {
            var sim = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
            var res = RunAveragePlayerBot(sim, seed, maxTicks);
            wonFlags[seed] = sim.VictoryAchieved;
            deathsPerRun[seed] = res.Deaths;
        });

        int wins = wonFlags.Count(w => w);
        var sortedDeaths = deathsPerRun.OrderBy(d => d).ToArray();
        int medianDeaths = sortedDeaths[runs / 2];
        output.WriteLine($"AveragePlayerBot on crypt_trial (300s): wins={wins}/{runs}, medianDeaths={medianDeaths}, totalDeaths={deathsPerRun.Sum()}");

        Assert.True(wins >= 20,
            $"Average player bot (late, inexact reactions) won only {wins}/{runs} runs in crypt_trial within 300s (expected >= 20/24; median deaths={medianDeaths}, total deaths={deathsPerRun.Sum()}).");
    }

    private sealed record BotRunResult(
        int Ticks,
        int PerfectParries,
        int GhostsBanished,
        int GameSaves,
        bool ReachedExit,
        HashSet<string> EnteredRooms,
        string DebugSummary);

    private static BotRunResult RunBot(VigilSimulation sim, int maxTicks, bool requireExitReached = false)
    {
        int parries = 0;
        int banished = 0;
        int saves = 0;
        bool reachedExit = false;
        var visitedRooms = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sim.CurrentRoom.Id };

        int flashCooldown = 0;
        int attackCooldown = 0;
        int parryCooldown = 0;
        int interactCooldown = 0;
        int stuckTicks = 0;
        Vector2d lastAnchorPos = sim.Player.Position;

        for (int tick = 0; tick < maxTicks; tick++)
        {
            if (sim.VictoryAchieved)
            {
                if (!requireExitReached || sim.Exits.Count == 0) break;
                if (sim.Exits.Any(ex => sim.IsExitUnlocked(ex) && (sim.Player.Position - ex.Position).Length <= ex.Radius + 0.35))
                {
                    reachedExit = true;
                    break;
                }
            }
            if (flashCooldown > 0) flashCooldown--;
            if (attackCooldown > 0) attackCooldown--;
            if (parryCooldown > 0) parryCooldown--;
            if (interactCooldown > 0) interactCooldown--;

            var p = sim.Player;
            var pos = p.Position;
            visitedRooms.Add(sim.CurrentRoom.Id);

            // Track stuck recovery
            if ((pos - lastAnchorPos).Length > 0.35)
            {
                lastAnchorPos = pos;
                stuckTicks = 0;
            }
            else if (p.Action == PlayerActionState.Free)
            {
                stuckTicks++;
            }

            // If resting in ShrineMenu, stand up immediately
            if (p.Action == PlayerActionState.ShrineMenu)
            {
                sim.Step(new VigilInput(new Vector2d(1, 0), p.AimDir, InteractPressed: true));
                continue;
            }

            // 1. Check immediate combat threats: incoming enemy projectiles or nearby aggroed/reachable living ghosts
            bool parryPressed = false;
            bool dodgePressed = false;
            bool lightPressed = false;
            bool heavyPressed = false;
            bool flashPressed = false;
            bool interactPressed = false;
            Vector2d move = Vector2d.Zero;
            Vector2d aim = p.AimDir;

            // Check incoming projectile -> Perfect Parry reflect!
            var incomingProj = sim.Projectiles
                .Where(pr => !pr.ReflectedByPlayer)
                .OrderBy(pr => (pr.Position - pos).LengthSquared)
                .FirstOrDefault();
            if (incomingProj != null)
            {
                var toProj = incomingProj.Position - pos;
                double dProj = toProj.Length;
                if (dProj < 2.2 && incomingProj.Velocity.Dot(-toProj) > 0.0)
                {
                    aim = toProj.Normalized;
                    if (parryCooldown <= 0 && p.Action == PlayerActionState.Free)
                    {
                        parryPressed = true;
                        parryCooldown = 14;
                    }
                }
            }

            // Check if any nearby enemy is about to strike -> time Perfect Parry!
            GhostEntity? strikingThreat = null;
            double bestThreatDist = double.PositiveInfinity;
            foreach (var g in sim.Ghosts)
            {
                if (!g.IsAlive) continue;
                double d = (g.Position - pos).Length;
                double threatRange = (g.CurrentAttack?.Range ?? 2.8) + 1.4;
                if (d <= threatRange && g.CurrentAttack != null && !g.CurrentAttack.FiresProjectile)
                {
                    bool inTiming = (g.State == GhostAiState.Windup && g.CurrentAttack.WindupSec - g.StateTimer <= 0.12)
                                    || (g.State == GhostAiState.ActiveStrike && !g.HitPlayerThisAttack);
                    if (inTiming && d < bestThreatDist)
                    {
                        bestThreatDist = d;
                        strikingThreat = g;
                    }
                }
            }

            if (strikingThreat != null)
            {
                var toThreat = strikingThreat.Position - pos;
                if (toThreat.LengthSquared > 1e-6) aim = toThreat.Normalized;
                if (!parryPressed && parryCooldown <= 0 &&
                    (p.Action == PlayerActionState.Free || p.Action == PlayerActionState.LightAttack || p.Action == PlayerActionState.HeavyAttack))
                {
                    parryPressed = true;
                    parryCooldown = 16;
                }
                else if (!parryPressed && p.Action == PlayerActionState.Free)
                {
                    // Sidestep dodge if parry is on cooldown
                    dodgePressed = true;
                    move = new Vector2d(-aim.y, aim.x);
                }
            }

            // Find nearest active combat target (living ghost that is reachable and nearby)
            GhostEntity? combatTarget = FindNearestReachableGhost(sim, pos, maxDist: 9.0, includeBoss: true);

            if (combatTarget != null)
            {
                var toTarget = combatTarget.Position - pos;
                double dist = toTarget.Length;
                if (toTarget.LengthSquared > 1e-6) aim = toTarget.Normalized;
                bool hasLos = sim.Level.HasLineOfSight(pos, combatTarget.Position);

                if (combatTarget.State == GhostAiState.Staggered && dist <= 2.55)
                {
                    // Automatic Riposte!
                    if (dist > 1.8) move = ComputeNavStep(sim, pos, combatTarget.Position);
                    if (attackCooldown <= 0 && !parryPressed)
                    {
                        lightPressed = true;
                        attackCooldown = 18;
                    }
                }
                else if (!combatTarget.IsManifested && hasLos && dist <= 8.5 && p.OilCharges > 0 && flashCooldown <= 0 && !parryPressed)
                {
                    flashPressed = true;
                    flashCooldown = 45;
                }
                else if (!combatTarget.IsManifested && hasLos && dist <= 7.5)
                {
                    // Keep lantern trained steadily on target at safe spacing while manifesting
                    if (dist > 4.2) move = ComputeNavStep(sim, pos, combatTarget.Position);
                    else if (dist < 2.6) move = -aim;
                }
                else if (combatTarget.IsManifested && dist <= 2.35 && hasLos)
                {
                    if (!parryPressed && !dodgePressed && attackCooldown <= 0 && p.Action == PlayerActionState.Free)
                    {
                        if (combatTarget.HasArmorShell)
                        {
                            heavyPressed = true;
                            attackCooldown = 28;
                        }
                        else
                        {
                            lightPressed = true;
                            attackCooldown = 16;
                        }
                    }
                }
                else
                {
                    move = ComputeNavStep(sim, pos, combatTarget.Position);
                }
            }
            else
            {
                // 2. Out of immediate combat: pick next exploration objective!
                var (goalPos, shouldInteract, goalLabel) = PickNextObjective(sim, pos);
                var toGoal = goalPos - pos;
                double goalDist = toGoal.Length;

                if (shouldInteract && goalDist <= 1.85 && interactCooldown <= 0)
                {
                    interactPressed = true;
                    interactCooldown = 25;
                }
                else
                {
                    move = ComputeNavStep(sim, pos, goalPos);
                    if (move.LengthSquared > 1e-6) aim = move.Normalized;
                }
            }

            // Anti-stuck nudge if wedged on an obstacle corner
            if (stuckTicks > 35 && move.LengthSquared > 1e-6)
            {
                double sign = ((tick / 35) % 2 == 0) ? 1.0 : -1.0;
                move = (move + new Vector2d(-move.y, move.x) * (0.75 * sign)).Normalized;
                if (stuckTicks > 70)
                {
                    dodgePressed = true;
                    stuckTicks = 0;
                }
            }

            // Equip ShatterGuardCrest & EchoLens automatically once collected
            int swapRelic = -1;
            if (p.CollectedRelics.Contains(RelicKind.ShatterGuardCrest) && !p.HasRelic(RelicKind.ShatterGuardCrest) && p.EquippedRelics.Count < PlayerState.MaxRelicSockets)
                swapRelic = p.CollectedRelics.IndexOf(RelicKind.ShatterGuardCrest);
            else if (p.CollectedRelics.Contains(RelicKind.EchoLens) && !p.HasRelic(RelicKind.EchoLens) && p.EquippedRelics.Count < PlayerState.MaxRelicSockets)
                swapRelic = p.CollectedRelics.IndexOf(RelicKind.EchoLens);

            sim.Step(new VigilInput(
                Move: move,
                AimDir: aim,
                LightAttackPressed: lightPressed,
                HeavyAttackPressed: heavyPressed,
                ParryPressed: parryPressed,
                DodgePressed: dodgePressed,
                LanternFlashPressed: flashPressed,
                InteractPressed: interactPressed,
                SwapRelicIndex: swapRelic));

            foreach (var ev in sim.FrameEvents)
            {
                if (ev.Kind == VigilEventKind.PerfectParry) parries++;
                else if (ev.Kind == VigilEventKind.GhostBanished) banished++;
                else if (ev.Kind == VigilEventKind.GameSaved) saves++;
            }
        }

        string aliveSummary = string.Join(", ", sim.Ghosts.Where(g => g.IsAlive).Select(g => $"{g.Name}(hp={g.Hp},pos={g.Position.x:F1},{g.Position.y:F1})"));
        string debug = $"Level={sim.LevelId}, PlayerPos=({sim.Player.Position.x:F1},{sim.Player.Position.y:F1}), HP={sim.Player.Hp}, Room={sim.CurrentRoom.Id}, LeversPulled={sim.Levers.Count(l => l.Pulled)}/{sim.Levers.Count}, Alive=[{aliveSummary}], Parries={parries}";
        return new BotRunResult((int)sim.Tick, parries, banished, saves, reachedExit, visitedRooms, debug);
    }

    private static (Vector2d Goal, bool Interact, string Label) PickNextObjective(VigilSimulation sim, Vector2d pos)
    {
        // Priority 1: Unlocked completing Exit when boss is defeated (or if no boss alive)
        var unlockedExit = sim.Exits.FirstOrDefault(ex => ex.CompletesGame && sim.IsExitUnlocked(ex) && IsWalkableReachable(sim, pos, ex.Position));
        if (unlockedExit != null)
            return (unlockedExit.Position, false, unlockedExit.Name);

        // Priority 2: Key helpful relics (ShatterGuardCrest, EchoLens) if reachable & close
        var usefulPickup = sim.Pickups
            .Where(pk => !pk.Collected && (pk.GrantsRelic == RelicKind.ShatterGuardCrest || pk.GrantsRelic == RelicKind.EchoLens))
            .Where(pk => IsWalkableReachable(sim, pos, pk.Position))
            .OrderBy(pk => (pk.Position - pos).LengthSquared)
            .FirstOrDefault();
        if (usefulPickup != null && (usefulPickup.Position - pos).Length < 14.0)
            return (usefulPickup.Position, false, usefulPickup.Label);

        // Priority 3: Any reachable unpulled Lever!
        var lever = sim.Levers
            .Where(lv => !lv.Pulled && IsWalkableReachable(sim, pos, lv.Position))
            .OrderBy(lv => (lv.Position - pos).LengthSquared)
            .FirstOrDefault();
        if (lever != null)
            return (lever.Position, true, $"Lever #{lever.Id}");

        // Priority 4: Any reachable living non-boss ghost
        var nonBoss = FindNearestReachableGhost(sim, pos, maxDist: double.PositiveInfinity, includeBoss: false);
        if (nonBoss != null)
            return (nonBoss.Position, false, nonBoss.Name);

        // Priority 5: Any reachable living boss ghost
        var boss = FindNearestReachableGhost(sim, pos, maxDist: double.PositiveInfinity, includeBoss: true);
        if (boss != null)
            return (boss.Position, false, boss.Name);

        // Fallback: any exit
        if (sim.Exits.Count > 0)
            return (sim.Exits[0].Position, false, sim.Exits[0].Name);

        return (pos, false, "Idle");
    }

    private static GhostEntity? FindNearestReachableGhost(VigilSimulation sim, Vector2d pos, double maxDist, bool includeBoss)
    {
        GhostEntity? best = null;
        double bestDistSq = maxDist * maxDist;
        foreach (var g in sim.Ghosts)
        {
            if (!g.IsAlive) continue;
            if (!includeBoss && g.IsBoss) continue;
            double dSq = (g.Position - pos).LengthSquared;
            if (dSq > bestDistSq) continue;
            if (!IsWalkableReachable(sim, pos, g.Position)) continue;
            bestDistSq = dSq;
            best = g;
        }
        return best;
    }

    private static bool IsWalkableReachable(VigilSimulation sim, Vector2d from, Vector2d to)
    {
        if (!sim.Level.WalkableMesh.TryLocate(to, out _)) return false;
        var path = sim.Level.FindNavPath(from, to);
        return path.Ok;
    }

    private static Vector2d ComputeNavStep(VigilSimulation sim, Vector2d from, Vector2d to)
    {
        var path = sim.Level.FindNavPath(from, to);
        if (path.Ok && path.Path.Count >= 2)
        {
            for (int i = 1; i < path.Path.Count; i++)
            {
                var delta = path.Path[i] - from;
                if (delta.Length > 0.35)
                    return delta.Normalized;
            }
        }
        var direct = to - from;
        return direct.LengthSquared > 1e-6 ? direct.Normalized : Vector2d.Zero;
    }

    private sealed record SimpleBotResult(int Ticks, int Deaths);

    /// <summary>
    /// Aggressive bot that navigates to objectives and enemies, aims its lantern, and ONLY attacks
    /// with HeavyAttack (no parry, no dodge, no light attack, no traps).
    /// </summary>
    private static SimpleBotResult RunHeavyOnlyBot(VigilSimulation sim, int seed, int maxTicks)
    {
        var rng = new Random(10007 + seed * 97);
        int deaths = 0;
        int interactCd = 0;
        int flashCd = 0;
        int stuckTicks = 0;
        Vector2d lastAnchor = sim.Player.Position;
        // Vary engagement distance and nonstop heavy cadence across 16 seeds
        double engageDist = 2.35 + (seed % 4) * 0.10;
        int heavyPeriod = 1 + (seed % 4) * 2;
        bool useFlash = (seed % 2) == 0;

        for (int tick = 0; tick < maxTicks && !sim.VictoryAchieved; tick++)
        {
            if (interactCd > 0) interactCd--;
            if (flashCd > 0) flashCd--;

            var p = sim.Player;
            var pos = p.Position;
            if ((pos - lastAnchor).Length > 0.35) { lastAnchor = pos; stuckTicks = 0; }
            else if (p.Action == PlayerActionState.Free) stuckTicks++;

            if (p.Action == PlayerActionState.ShrineMenu)
            {
                sim.Step(new VigilInput(new Vector2d(1, 0), p.AimDir, InteractPressed: true));
                continue;
            }

            Vector2d move = Vector2d.Zero;
            Vector2d aim = p.AimDir;
            bool heavy = false;
            bool flash = false;
            bool interact = false;

            var target = FindNearestReachableGhost(sim, pos, maxDist: 10.0, includeBoss: true);
            if (target != null)
            {
                var toTarget = target.Position - pos;
                double dist = toTarget.Length;
                if (toTarget.LengthSquared > 1e-6) aim = toTarget.Normalized;
                bool los = sim.Level.HasLineOfSight(pos, target.Position);

                if (useFlash && !target.IsManifested && los && dist <= 8.5 && p.OilCharges > 0 && flashCd <= 0)
                {
                    flash = true;
                    flashCd = 45;
                }

                if (dist <= engageDist && los)
                {
                    if ((tick + seed) % heavyPeriod == 0)
                        heavy = true;
                }
                else
                {
                    move = ComputeNavStep(sim, pos, target.Position);
                }
            }
            else
            {
                var (goalPos, shouldInteract, _) = PickNextObjective(sim, pos);
                if (shouldInteract && (goalPos - pos).Length <= 1.85 && interactCd <= 0)
                {
                    interact = true;
                    interactCd = 25;
                }
                else
                {
                    move = ComputeNavStep(sim, pos, goalPos);
                    if (move.LengthSquared > 1e-6) aim = move.Normalized;
                }
            }

            if (stuckTicks > 35 && move.LengthSquared > 1e-6)
            {
                double jitter = (rng.NextDouble() - 0.5) * 1.4;
                move = (move + new Vector2d(-move.y, move.x) * jitter).Normalized;
            }

            sim.Step(new VigilInput(
                Move: move,
                AimDir: aim,
                HeavyAttackPressed: heavy,
                LanternFlashPressed: flash,
                InteractPressed: interact));

            foreach (var ev in sim.FrameEvents)
                if (ev.Kind == VigilEventKind.PlayerDefeated) deaths++;
        }

        return new SimpleBotResult((int)sim.Tick, deaths);
    }

    /// <summary>
    /// Bot that stands in place and continuously mashes light and heavy attacks without moving,
    /// parrying, or dodging.
    /// </summary>
    private static void RunStandAndMashBot(VigilSimulation sim, int seed, int maxTicks)
    {
        for (int tick = 0; tick < maxTicks && !sim.VictoryAchieved; tick++)
        {
            double ang = (tick * 0.07) + seed * 0.8;
            var aim = new Vector2d(Math.Cos(ang), Math.Sin(ang));
            bool light = (tick % 6) == 0;
            bool heavy = (tick % 6) == 3;
            sim.Step(new VigilInput(
                Move: Vector2d.Zero,
                AimDir: aim,
                LightAttackPressed: light,
                HeavyAttackPressed: heavy));
        }
    }

    private sealed class PlannedDefense
    {
        public double TriggerAtTimer;
        public bool MissedWarning;
        public bool UseDodge;
        public bool Executed;
        public double LastSeenTimer;
    }

    /// <summary>
    /// Models an average human player: notices windups/flashes with reaction latency and timing
    /// jitter (producing a mix of perfect parries, partial deflects, and late misses), misses a
    /// fraction of warnings altogether, often commits to swings instead of frame-cancelling into
    /// parry, reacts slowly to staggers, and aims with slight inaccuracy.
    /// </summary>
    private static SimpleBotResult RunAveragePlayerBot(VigilSimulation sim, int seed, int maxTicks)
    {
        var rng = new Random(31337 + seed * 1009);
        int deaths = 0;
        int flashCooldown = 0;
        int attackCooldown = 0;
        int parryCooldown = 0;
        int interactCooldown = 0;
        int staggerReactTicks = 0;
        int stuckTicks = 0;
        Vector2d lastAnchor = sim.Player.Position;

        var defensePlans = new Dictionary<int, PlannedDefense>();
        var seenProjectiles = new Dictionary<int, (bool Missed, double TriggerDist, bool Acted)>();

        for (int tick = 0; tick < maxTicks && !sim.VictoryAchieved; tick++)
        {
            if (flashCooldown > 0) flashCooldown--;
            if (attackCooldown > 0) attackCooldown--;
            if (parryCooldown > 0) parryCooldown--;
            if (interactCooldown > 0) interactCooldown--;

            var p = sim.Player;
            var pos = p.Position;

            if ((pos - lastAnchor).Length > 0.35)
            {
                lastAnchor = pos;
                stuckTicks = 0;
            }
            else if (p.Action == PlayerActionState.Free)
            {
                stuckTicks++;
            }

            if (p.Action == PlayerActionState.ShrineMenu)
            {
                sim.Step(new VigilInput(new Vector2d(1, 0), p.AimDir, InteractPressed: true));
                continue;
            }

            bool parryPressed = false;
            bool dodgePressed = false;
            bool lightPressed = false;
            bool heavyPressed = false;
            bool flashPressed = false;
            bool interactPressed = false;
            Vector2d move = Vector2d.Zero;
            Vector2d aim = p.AimDir;

            // 1. Incoming projectiles with missed warnings and noisy reaction distance
            var incomingProj = sim.Projectiles
                .Where(pr => !pr.ReflectedByPlayer)
                .OrderBy(pr => (pr.Position - pos).LengthSquared)
                .FirstOrDefault();
            if (incomingProj != null)
            {
                if (!seenProjectiles.TryGetValue(incomingProj.Id, out var projPlan))
                {
                    bool missProj = rng.NextDouble() < 0.28;
                    double trigDist = Math.Clamp(1.9 + NextGaussian(rng) * 0.65, 0.5, 3.3);
                    projPlan = (missProj, trigDist, false);
                    seenProjectiles[incomingProj.Id] = projPlan;
                }

                var toProj = incomingProj.Position - pos;
                double dProj = toProj.Length;
                if (!projPlan.Missed && !projPlan.Acted && dProj <= projPlan.TriggerDist && incomingProj.Velocity.Dot(-toProj) > 0.0)
                {
                    aim = JitterDir(toProj.Normalized, rng, 0.12);
                    if (parryCooldown <= 0 && p.Action == PlayerActionState.Free)
                    {
                        if (rng.NextDouble() < 0.30)
                        {
                            dodgePressed = true;
                            move = new Vector2d(-aim.y, aim.x);
                        }
                        else
                        {
                            parryPressed = true;
                            parryCooldown = 20 + rng.Next(0, 10);
                        }
                        seenProjectiles[incomingProj.Id] = (projPlan.Missed, projPlan.TriggerDist, true);
                    }
                }
            }

            // 2. Plan and execute late, inexact reactions to enemy windups
            bool holdingForNoticedWindup = false;
            foreach (var g in sim.Ghosts)
            {
                if (!g.IsAlive || g.CurrentAttack == null || g.CurrentAttack.FiresProjectile)
                {
                    defensePlans.Remove(g.Id);
                    continue;
                }

                bool inAttack = g.State == GhostAiState.Windup || g.State == GhostAiState.ActiveStrike;
                if (!inAttack)
                {
                    defensePlans.Remove(g.Id);
                    continue;
                }

                double dist = (g.Position - pos).Length;
                double threatRange = g.CurrentAttack.Range + 1.5;

                if (!defensePlans.TryGetValue(g.Id, out var plan)
                    || (g.State == GhostAiState.Windup && g.StateTimer < plan.LastSeenTimer - 0.05))
                {
                    // New attack telegraph observed: model late, inexact human reaction + missed warnings.
                    // Perfect parry window is 170ms before impact; average player aims ~85ms before
                    // impact with +/-65ms spread (yielding perfect parries, partial deflects, and late misses).
                    double windup = g.CurrentAttack.WindupSec;
                    double targetPress = Math.Max(0.10, windup - 0.085) + NextGaussian(rng) * 0.065;
                    bool useDodge = rng.NextDouble() < 0.18;
                    if (useDodge)
                        targetPress = Math.Max(0.10, windup - 0.11) + NextGaussian(rng) * 0.055;
                    plan = new PlannedDefense
                    {
                        TriggerAtTimer = Math.Max(0.10, targetPress),
                        MissedWarning = rng.NextDouble() < 0.14,
                        UseDodge = useDodge,
                        Executed = false,
                        LastSeenTimer = g.StateTimer
                    };
                    defensePlans[g.Id] = plan;
                }
                else
                {
                    plan.LastSeenTimer = g.StateTimer;
                }

                if (plan.MissedWarning || plan.Executed || dist > threatRange)
                    continue;

                double elapsedAttack = g.State == GhostAiState.Windup
                    ? g.StateTimer
                    : g.CurrentAttack.WindupSec + g.StateTimer;

                // After ~150ms of windup, a player who noticed the telegraph holds off starting a new swing
                if (g.State == GhostAiState.Windup && elapsedAttack >= 0.15)
                    holdingForNoticedWindup = true;

                if (elapsedAttack >= plan.TriggerAtTimer)
                {
                    plan.Executed = true;
                    var toThreat = g.Position - pos;
                    if (toThreat.LengthSquared > 1e-6)
                        aim = JitterDir(toThreat.Normalized, rng, 0.10);

                    // Humans often stay committed to a swing instead of cancelling frame-perfectly
                    bool canDefend = p.Action == PlayerActionState.Free
                        || ((p.Action == PlayerActionState.LightAttack || p.Action == PlayerActionState.HeavyAttack)
                            && rng.NextDouble() < 0.65);

                    if (canDefend && !parryPressed && !dodgePressed)
                    {
                        if (plan.UseDodge && p.Action == PlayerActionState.Free)
                        {
                            dodgePressed = true;
                            double side = rng.NextDouble() < 0.5 ? 1.0 : -1.0;
                            move = (new Vector2d(-aim.y * side, aim.x * side) - aim * 0.6).Normalized;
                        }
                        else if (parryCooldown <= 0)
                        {
                            parryPressed = true;
                            parryCooldown = 16 + rng.Next(0, 7);
                        }
                    }
                }
            }

            // 3. Combat & exploration decisions with human hesitation
            GhostEntity? combatTarget = FindNearestReachableGhost(sim, pos, maxDist: 9.0, includeBoss: true);

            if (combatTarget != null)
            {
                var toTarget = combatTarget.Position - pos;
                double dist = toTarget.Length;
                if (!parryPressed && !dodgePressed && toTarget.LengthSquared > 1e-6)
                    aim = JitterDir(toTarget.Normalized, rng, 0.10);
                bool hasLos = sim.Level.HasLineOfSight(pos, combatTarget.Position);

                if (combatTarget.State == GhostAiState.Staggered)
                {
                    staggerReactTicks++;
                    if (staggerReactTicks >= 8 && dist <= 2.6)
                    {
                        if (dist > 1.85 && !dodgePressed) move = ComputeNavStep(sim, pos, combatTarget.Position);
                        if (attackCooldown <= 0 && !parryPressed && !dodgePressed)
                        {
                            lightPressed = true;
                            attackCooldown = 19 + rng.Next(0, 9);
                        }
                    }
                    else if (dist > 2.0 && !dodgePressed)
                    {
                        move = ComputeNavStep(sim, pos, combatTarget.Position);
                    }
                }
                else
                {
                    staggerReactTicks = 0;

                    if (!combatTarget.IsManifested && hasLos && dist <= 8.2 && p.OilCharges > 0 && flashCooldown <= 0 && !parryPressed && !dodgePressed && !holdingForNoticedWindup)
                    {
                        flashPressed = true;
                        flashCooldown = 55 + rng.Next(0, 25);
                    }
                    else if (!combatTarget.IsManifested && hasLos && dist <= 7.5)
                    {
                        if (!dodgePressed)
                        {
                            if (dist > 4.3) move = ComputeNavStep(sim, pos, combatTarget.Position);
                            else if (dist < 2.5) move = -aim;
                        }
                    }
                    else if (combatTarget.IsManifested && dist <= 2.4 && hasLos)
                    {
                        if (!parryPressed && !dodgePressed && !holdingForNoticedWindup && attackCooldown <= 0 && p.Action == PlayerActionState.Free)
                        {
                            if (combatTarget.HasArmorShell)
                            {
                                heavyPressed = true;
                                attackCooldown = 28 + rng.Next(0, 12);
                            }
                            else
                            {
                                if (rng.NextDouble() < 0.18)
                                {
                                    heavyPressed = true;
                                    attackCooldown = 28 + rng.Next(0, 12);
                                }
                                else
                                {
                                    lightPressed = true;
                                    attackCooldown = 18 + rng.Next(0, 10);
                                }
                            }
                        }
                    }
                    else if (!dodgePressed && !parryPressed)
                    {
                        move = ComputeNavStep(sim, pos, combatTarget.Position);
                    }
                }
            }
            else
            {
                staggerReactTicks = 0;
                var (goalPos, shouldInteract, _) = PickNextObjective(sim, pos);
                double goalDist = (goalPos - pos).Length;

                if (shouldInteract && goalDist <= 1.85 && interactCooldown <= 0)
                {
                    interactPressed = true;
                    interactCooldown = 30;
                }
                else if (!dodgePressed)
                {
                    move = ComputeNavStep(sim, pos, goalPos);
                    if (move.LengthSquared > 1e-6) aim = move.Normalized;
                }
            }

            if (stuckTicks > 35 && move.LengthSquared > 1e-6 && !dodgePressed)
            {
                double sign = ((tick / 35) % 2 == 0) ? 1.0 : -1.0;
                move = (move + new Vector2d(-move.y, move.x) * (0.75 * sign)).Normalized;
                if (stuckTicks > 70)
                {
                    dodgePressed = true;
                    stuckTicks = 0;
                }
            }

            int swapRelic = -1;
            if (p.CollectedRelics.Contains(RelicKind.ShatterGuardCrest) && !p.HasRelic(RelicKind.ShatterGuardCrest) && p.EquippedRelics.Count < PlayerState.MaxRelicSockets)
                swapRelic = p.CollectedRelics.IndexOf(RelicKind.ShatterGuardCrest);
            else if (p.CollectedRelics.Contains(RelicKind.EchoLens) && !p.HasRelic(RelicKind.EchoLens) && p.EquippedRelics.Count < PlayerState.MaxRelicSockets)
                swapRelic = p.CollectedRelics.IndexOf(RelicKind.EchoLens);

            sim.Step(new VigilInput(
                Move: move,
                AimDir: aim,
                LightAttackPressed: lightPressed,
                HeavyAttackPressed: heavyPressed,
                ParryPressed: parryPressed,
                DodgePressed: dodgePressed,
                LanternFlashPressed: flashPressed,
                InteractPressed: interactPressed,
                SwapRelicIndex: swapRelic));

            foreach (var ev in sim.FrameEvents)
                if (ev.Kind == VigilEventKind.PlayerDefeated) deaths++;
        }

        return new SimpleBotResult((int)sim.Tick, deaths);
    }

    private static double NextGaussian(Random rng)
    {
        double u1 = Math.Max(1e-12, 1.0 - rng.NextDouble());
        double u2 = 1.0 - rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    private static Vector2d JitterDir(Vector2d dir, Random rng, double maxAngleRad)
    {
        double angle = (rng.NextDouble() * 2.0 - 1.0) * maxAngleRad;
        double c = Math.Cos(angle);
        double s = Math.Sin(angle);
        return new Vector2d(dir.x * c - dir.y * s, dir.x * s + dir.y * c);
    }
}
