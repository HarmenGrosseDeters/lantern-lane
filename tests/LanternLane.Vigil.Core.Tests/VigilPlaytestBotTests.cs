using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>
/// End-to-end deterministic Soulslite playtest bot that drives <see cref="VigilSimulation"/>
/// purely through <see cref="VigilInput"/> (movement, lantern aim, parries, dodges, attacks,
/// ripostes, levers, pickups, and exits) without teleporting or mutating state.
/// </summary>
public sealed class VigilPlaytestBotTests
{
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
        int wins = 0;
        int deathsTotal = 0;

        for (int seed = 0; seed < runs; seed++)
        {
            var sim = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
            var res = RunHeavyOnlyBot(sim, seed, maxTicks: 60 * 90);
            if (sim.VictoryAchieved) wins++;
            deathsTotal += res.Deaths;
        }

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
}
