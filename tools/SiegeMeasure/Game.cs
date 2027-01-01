using g3;
using LanternLane.Vigil.Core.Siege;

namespace SiegeMeasure;

public enum Act { Shoot, Patch, Topple, Dig, Raise, Guard, Counter, Dam }

public sealed class Move
{
    public double Time;
    public Act Act;
    public int Wave;
    public bool Mattered;
}

public sealed record Seen(int Id, EnemyKind Kind, Vector2d Pos);

/// <summary>One game: the loop of SiegeRoom.StepSim without Godot, plus the bookkeeping for the measures.</summary>
public sealed class Game
{
    public const double Dt = 1.0 / 30.0;
    public const double TimeCap = 20 * 60;
    /// <summary>A wave in which nothing happens for this long never ends (no kill, no damage, no cut).</summary>
    public const double StallAfter = 180;
    private double lastChange;
    private (int, double, int, double) state;
    public bool Stalled => W.Phase == SiegePhase.WaveActive && Time - lastChange > StallAfter;
    public string Survivors => string.Join(" ", W.Enemies.Where(e => e.Alive).GroupBy(e => e.Kind).Select(g => $"{g.Key}:{g.Count()}@r{g.Average(e => e.Pos.xy.Length):0}"));

    public readonly SiegeSimulation Sim;
    public readonly Settings Set;
    public readonly Random Rng;
    public SiegeWaveDirector W => Sim.Waves;
    public double Time;
    public readonly List<Move> Moves = new();
    public readonly List<(double Start, double End)> Waves = new();
    public double LastOpen;
    public double MinKeep = 100;
    public ulong Hash = 14695981039346656037UL;
    public int Cuts, Topples, ToppleHits, Patches;
    public double StoneMax, StoneSpent, Salvaged;
    public readonly Dictionary<string, double> StoneBy = new();

    private readonly List<(ShotPlan Plan, double At, Move? Move)> shots = new();
    private readonly Queue<(WallImpactRequest Req, int Seed, Move? Move)> cuts = new();
    private (WallImpactResult Result, WallImpactRequest Req, int Seed, Move? Move)? inFlight;
    private readonly List<(double At, Vector3d Pos, double Volume, double Radius)> rubble = new();
    private readonly List<(double At, Vector3d Pos)> falling = new();
    private readonly LinkedList<List<Seen>> history = new();
    private readonly bool trackHistory;
    private readonly HashSet<int> known = new();
    private int steps;
    private double nextShotAt;

    public Game(uint valley, Settings set, int playerSeed, bool trackHistory = true)
    {
        Set = set;
        this.trackHistory = trackHistory;
        Sim = new SiegeSimulation(valley, set.Mode);
        if (set.Mode == SiegeMode.Commander || set.FastRubble || set.FastBalance)
            Sim.Wall.FractureVisualRubble = false;
        if (set.FastBalance)
            Sim.Wall.ApproximateWallImpacts = true;
        Sim.Wall.ComputeDetailedStructuralMetrics = false;
        Rng = new Random(playerSeed);
        if (set.StartStone is { } s) W.StoneBudget = s;
    }

    public bool Over => W.Phase is SiegePhase.Victory or SiegePhase.Defeat || Time >= TimeCap || Stalled;

    /// <summary>The enemies as a player saw them <paramref name="age"/> seconds ago.</summary>
    public List<Seen> SeenAgo(double age)
    {
        var node = history.First;
        for (int i = (int)Math.Round(age / Dt); i > 0 && node?.Next != null; i--) node = node.Next;
        return node?.Value ?? new();
    }

    public void StartWaveIfClear()
    {
        if (W.Phase != SiegePhase.Build) return;
        double stoneBefore = W.StoneBudget;
        var ev = new SiegeStepEvents();
        if (Sim.Mode == SiegeMode.Commander)
        {
            Sim.Commander.StartWaveWithAutoPrep(Sim, ev);
            ApplyCommanderEvents(ev, stoneBefore);
        }
        else
        {
            W.StartNextWave(Sim.Terrain, Sim.Wall, ev);
        }
        Waves.Add((Time, double.NaN));
        ScaleNewEnemies();
    }

    private void ApplyCommanderEvents(SiegeStepEvents ev, double stoneBefore)
    {
        if (W.StoneBudget < stoneBefore)
            StoneSpent += stoneBefore - W.StoneBudget;
        foreach (var _ in ev.PlacedBlocks)
        {
            Patches++;
            Record(Act.Patch).Mattered = true;
        }
        foreach (var res in ev.CommittedWallImpacts)
        {
            Cuts++;
            if (res.Rubble.Any(p => p.IsTopple)) Topples++;
        }
        foreach (var t in ev.Toasts)
        {
            if (t.StartsWith("Falle ausgelöst!") || t.StartsWith("Turm stürzt")) ToppleHits++;
            else if (t.Contains("Schleuse")) Record(Act.Dam).Mattered = true;
            else if (t.StartsWith("Ausfall") || t.Contains("Gegenangriff")) Record(Act.Counter).Mattered = true;
        }
    }

    public double WaterMs, BattleMs, CutMs;

    public void Step()
    {
        steps++;
        Time += Dt;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Sim.StepWater(Dt);
        WaterMs += sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        PumpCuts();
        CutMs += sw.Elapsed.TotalMilliseconds;

        double stone = W.StoneBudget, keep = W.KeepHp;
        var phase = W.Phase;
        var citadel = W.Districts.First(d => d.Id == 5);
        double control = citadel.Control;
        sw.Restart();
        var ev = Sim.StepBattle(Dt);
        BattleMs += sw.Elapsed.TotalMilliseconds;
        if (Sim.Mode == SiegeMode.Commander)
            ApplyCommanderEvents(ev, stone);
        if (Set.CitadelCapture != 1.0 && W.Phase != SiegePhase.Defeat && citadel.Control < control)
            citadel.Control = control + (citadel.Control - control) * Set.CitadelCapture;
        if (phase == SiegePhase.WaveActive && W.Phase != SiegePhase.WaveActive && Waves.Count > 0)
            Waves[^1] = (Waves[^1].Start, Time);
        foreach (var es in ev.EnemyShots) Fire(es.Origin, es.Target, !es.IsDirectKeepShot, true, es.Radius, null, es.IsDirectKeepShot);
        foreach (var ab in ev.AutoTrebuchetShots) Fire(ab.Origin, ab.Target, false, false, ab.Radius, null);
        foreach (var cs in ev.CommanderShots)
        {
            var m = Record(cs.IsTowerTrap ? Act.Topple : Act.Shoot);
            Fire(cs.Origin, cs.Target, cs.HitsWall, false, cs.Radius, m);
        }
        foreach (var rh in ev.RamHits) cuts.Enqueue((rh, steps * 17, null));
        ScaleNewEnemies();
        if (W.Phase != SiegePhase.Defeat && W.KeepHp < keep)
            W.KeepHp = keep - (keep - W.KeepHp) * Set.KeepDamage;

        if (Set.Batter > 0 && steps % 30 == 0) BatterWalls();

        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var (plan, at, move) = shots[i];
            if (Time < at) continue;
            shots.RemoveAt(i);
            if (plan.IsDirectKeepShot)
            {
                double kBefore = W.KeepHp;
                W.ApplyDirectKeepDamage(Sim.Mode == SiegeMode.Commander ? 2.8 : 4.5, new SiegeStepEvents());
                if (W.Phase != SiegePhase.Defeat && W.KeepHp < kBefore)
                    W.KeepHp = kBefore - (kBefore - W.KeepHp) * Set.KeepDamage;
            }
            else if (plan.HitsWall) cuts.Enqueue((new WallImpactRequest(plan.Target, plan.CraterRadius), plan.Seed, move));
            else Land(plan, move);
        }

        for (int i = falling.Count - 1; i >= 0; i--)
        {
            if (Time < falling[i].At) continue;
            if (W.ApplyTowerToppleCrush(falling[i].Pos, Set.TowerRadius) > 0) ToppleHits++;
            falling.RemoveAt(i);
        }

        for (int i = rubble.Count - 1; i >= 0; i--)
        {
            var r = rubble[i];
            if (Time < r.At) continue;
            Sim.Terrain.AddRubbleMound(r.Pos.xy, r.Radius * 1.15, r.Volume * 0.75);
            double before = W.StoneBudget;
            Sim.RecordRubbleSettled(r.Volume);
            AddStone("rubble", W.StoneBudget - before);
            rubble.RemoveAt(i);
        }

        Account(ev, stone);
        if (W.Phase != SiegePhase.Defeat)
        {
            if (Set.Harmless)
            {
                W.KeepHp = W.KeepMaxHp;
                var c = W.Districts.First(d => d.Id == 5);
                c.Control = 1.0;
                c.Owner = DistrictOwner.Defender;
            }
        }
        if (Set.FreeStone) W.StoneBudget = 1e6;
        StoneMax = Math.Max(StoneMax, W.StoneBudget);
        if (Danger() < 0.25) LastOpen = Time;
        MinKeep = Math.Min(MinKeep, W.KeepHp);
        var now = (W.AliveEnemyCount, Math.Round(W.KeepHp), Cuts, Math.Round(W.Districts.First(d => d.Id == 5).Control, 1));
        if (now != state) { state = now; lastChange = Time; }

        if (trackHistory)
        {
            history.AddFirst(W.Enemies.Where(e => e.Alive && !e.Launched).Select(e => new Seen(e.Id, e.Kind, e.Pos.xy)).ToList());
            if (history.Count > 120) history.RemoveLast();
        }

        Mix(W.KeepHp); Mix(W.StoneBudget); Mix(W.AliveEnemyCount); Mix(Sim.TotalBreachedVolume);
        foreach (var e in W.Enemies)
            if (e.Alive) { Mix(e.Pos.x); Mix(e.Pos.y); Mix(e.Hp); }
    }

    private readonly Dictionary<int, (Vector2d Pos, double Since)> still = new();

    private void BatterWalls()
    {
        foreach (var e in W.Enemies)
        {
            if (!e.Alive || e.Launched || e.Scaling) continue;
            double r = e.Pos.xy.Length;
            if (!still.TryGetValue(e.Id, out var s) || s.Pos.Distance(e.Pos.xy) > 2) { still[e.Id] = (e.Pos.xy, Time); continue; }
            if (r < 16 || Time - s.Since < 8) continue;
            int tier = r > Sim.Terrain.ActiveMidRadius ? 1 : r > Sim.Terrain.ActiveInnerRadius ? 2 : 3;
            double ringR = Sim.Terrain.RingRadius(tier);
            var p = e.Pos.xy / r * ringR;
            if (r < ringR + 14) cuts.Enqueue((new WallImpactRequest(new Vector3d(p.x, p.y, Sim.Terrain.TierZ(tier) + 3.5), Set.Batter), steps * 17 + e.Id, null));
            still[e.Id] = (e.Pos.xy, Time);
        }
    }

    public double Danger()
    {
        if (W.Phase == SiegePhase.Defeat) return 1.0;
        double keep = 1.0 - W.KeepHp / W.KeepMaxHp;
        double citadel = (1.0 - W.Districts.First(d => d.Id == 5).Control) / 1.45;
        return Math.Clamp(Math.Max(keep, citadel), 0.0, 1.0);
    }

    private void Mix(double v) => Hash = (Hash ^ (ulong)BitConverter.DoubleToInt64Bits(v)) * 1099511628211UL;

    private void AddStone(string source, double amount)
    {
        if (amount <= 0) return;
        StoneBy[source] = StoneBy.GetValueOrDefault(source) + amount;
    }

    private void Account(SiegeStepEvents ev, double before)
    {
        double gain = W.StoneBudget - before;
        if (gain <= 0 || Set.FreeStone) return;
        foreach (var t in ev.Toasts)
        {
            if (t.StartsWith("Steinbruch")) AddStone("quarry", 12);
            else if (t.StartsWith("Stufe")) AddStone("level up", 15);
            else if (t.Contains("abgewehrt")) AddStone("wave cleared", 45);
            else if (t.Contains("zurückerobert")) AddStone("ward retaken", 30);
        }
        AddStone("all in battle", gain);
        if (Set.Income != 1.0) W.StoneBudget = before + gain * Set.Income;
    }

    private void ScaleNewEnemies()
    {
        for (int i = W.Enemies.Count - 1; i >= 0; i--)
        {
            var e = W.Enemies[i];
            if (!known.Add(e.Id)) continue;
            if (!e.IsBoss && Set.EnemyCount < 1.0 && (e.Id * 0.6180339887) % 1.0 >= Set.EnemyCount)
                W.Enemies.RemoveAt(i);
            else { e.MaxHp *= Set.EnemyHp; e.Hp *= Set.EnemyHp; }
        }
    }

    // ---- what a player can do, at the game's prices ----

    public bool CanShoot => Time >= nextShotAt;

    public void Shoot(Vector3d target, bool hitsWall, Act act, double radius = SiegeSimulation.DefaultCraterRadius)
    {
        var move = Record(act);
        nextShotAt = Time + Set.Reload;
        if (Set.AimError > 0 && act == Act.Shoot)
        {
            double a = Rng.NextDouble() * Math.PI * 2, d = Set.AimError * Math.Sqrt(-2 * Math.Log(1 - Rng.NextDouble()));
            target += new Vector3d(Math.Cos(a) * d, Math.Sin(a) * d, 0);
        }
        var origin = Sim.NextTrebuchetOrigin(target);
        Fire(origin, target, hitsWall, false, radius, move);
        if (W.Progression.Has(SiegeUpgradeId.TwinSalvo))
            Fire(origin, target + new Vector3d((Rng.NextDouble() - 0.5) * 8.0, (Rng.NextDouble() - 0.5) * 8.0, 0), hitsWall, false, radius, move);
    }

    public double BlockCost => Set.BlockCost ?? W.Progression.BlockStoneCost;

    public bool Block(Vector3d at)
    {
        double cost = BlockCost;
        if (!Sim.TrySpendStone(cost)) return false;
        StoneSpent += cost;
        Patches++;
        Sim.PlaceBlock(at + new Vector3d(0, 0, 3.6));
        Record(Act.Patch).Mattered = true;
        return true;
    }

    public bool Guard(Vector3d at)
    {
        double before = W.StoneBudget;
        bool full = W.AliveDefenderCount >= SiegeWaveDirector.MaxStaffDefenders;
        if (!full && before < Set.GuardCost) return false;
        var (spawned, ok) = Sim.DeployOrRallyStaffDefender(at);
        if (!ok) return false;
        if (spawned) W.StoneBudget -= Set.GuardCost - SiegeWaveDirector.StaffDefenderCost;
        StoneSpent += Math.Max(0, before - W.StoneBudget);
        Record(Act.Guard).Mattered = true;
        return true;
    }

    public double CounterPrice => Set.CounterCost ?? W.Progression.CounterAttackCost;

    public bool Counter()
    {
        double before = W.StoneBudget;
        bool free = W.Progression.Relics.StolenWarhorn && W.Progression.FreeCounterAttackReady;
        if (!free && before < CounterPrice) return false;
        var (_, ok) = Sim.LaunchCounterAttack(new SiegeStepEvents());
        if (!ok) return false;
        if (!free && Set.CounterCost is { } price) W.StoneBudget = before - price;
        StoneSpent += Math.Max(0, before - W.StoneBudget);
        Record(Act.Counter).Mattered = true;
        return true;
    }

    public bool Earth(Vector3d at, bool raise)
    {
        if (!Sim.TrySpendEarth(2.0)) return false;
        double r = W.Progression.DigBrushRadius, d = W.Progression.DigBrushDepth;
        if (raise) Sim.Terrain.Raise(at.xy, r, d); else Sim.Terrain.Dig(at.xy, r, d);
        Sim.RebuildNavigation();
        Record(raise ? Act.Raise : Act.Dig);
        return true;
    }

    public bool Dam(bool northwest)
    {
        var ev = new SiegeStepEvents();
        if (!(northwest ? Sim.ToggleNorthwestDam(ev) : Sim.ToggleSoutheastDam(ev))) return false;
        Record(Act.Dam);
        return true;
    }

    private Move Record(Act act)
    {
        var m = new Move { Time = Time, Act = act, Wave = W.Phase == SiegePhase.WaveActive ? Waves.Count : 0 };
        Moves.Add(m);
        return m;
    }

    private void Fire(Vector3d origin, Vector3d target, bool hitsWall, bool enemy, double radius, Move? move, bool isDirectKeepShot = false)
    {
        var plan = Sim.PlanShotFrom(origin, target, hitsWall && !isDirectKeepShot, enemy, radius, isDirectKeepShot);
        shots.Add((plan, Time + plan.FlightTime, move));
    }

    private void Land(ShotPlan plan, Move? move)
    {
        Sim.ImpactTerrain(plan.Target, 9.0, 4.0);
        if (plan.IsEnemy) return;
        bool foundry = W.HasDistrictPerk(DistrictPerk.Foundry);
        bool beacon = W.HasDistrictPerk(DistrictPerk.WatchBeacon);
        double before = EnemyHealth();
        Sim.ApplyBoulderSplash(plan.Target, W.Progression.TrebuchetSplashRadius(foundry, beacon) * Set.SplashRadius, 260.0 * Set.SplashDamage * W.Progression.TrebuchetDamageMultiplier(foundry, beacon));
        if (move != null && EnemyHealth() < before) move.Mattered = true;
    }

    private double EnemyHealth() => W.Enemies.Sum(e => e.Alive ? e.Hp : 0) + W.Catapults.Sum(c => c.Alive ? c.Hp : 0);

    private void PumpCuts()
    {
        if (inFlight is { } f)
        {
            inFlight = null;
            if (Sim.Wall.TryCommitImpact(f.Result)) Commit(f.Result, f.Move);
            else cuts.Enqueue((f.Req, f.Seed, f.Move));
        }
        if (cuts.Count > 0)
        {
            var c = cuts.Dequeue();
            bool isPlayer = Sim.Mode == SiegeMode.Commander && c.Move != null;
            var res = c.Req.IsSweptTunnel
                ? Sim.Wall.ComputeSweptImpact(c.Req.SweepStart, c.Req.SweepEnd, c.Req.HalfWidth, c.Req.HalfHeight, c.Seed, Sim.Terrain, isPlayerShot: false)
                : Sim.Wall.ComputeImpact(c.Req.Target, c.Req.Radius, c.Seed, Sim.Terrain, isPlayerShot: isPlayer);
            inFlight = (res, c.Req, c.Seed, c.Move);
        }
    }

    private void Commit(WallImpactResult res, Move? move)
    {
        Cuts++;
        if (move != null && (res.RemovedBlockIds.Count > 0 || res.BreachedVolume > 0)) move.Mattered = true;
        var ev = new SiegeStepEvents();
        double stone = W.StoneBudget;
        bool toppled = res.Rubble.Any(p => p.IsTopple);
        if (Set.LandingSeconds > 0 && toppled)
        {
            // The same as SiegeSimulation.RecordImpact, but the tower hurts where and when it lands.
            if (res.CollapsedCount > 0 || res.BreachedVolume > 120.0) W.ApplyCollapseCrush(res.HitPoint, 20.0, ev);
            foreach (var p in res.Rubble.Where(p => p.IsTopple))
                falling.Add((Time + Set.LandingSeconds, p.Centroid + p.ToppleDir * Set.TowerReach));
            Sim.RebuildNavigation();
        }
        else Sim.RecordImpact(res, ev);
        if (toppled)
        {
            Topples++;
            if (Set.LandingSeconds <= 0 && ev.Toasts.Any(t => t.StartsWith("Turm stürzt"))) ToppleHits++;
        }
        Account(ev, stone);
        ScaleNewEnemies();
        foreach (var p in res.Rubble)
        {
            var pos = p.Centroid + (p.IsTopple ? p.ToppleDir * 9.5 : Vector3d.Zero);
            double radius = Math.Clamp(Math.Cbrt(p.Volume) * 0.95, 0.45, p.IsTopple ? 3.2 : 1.35);
            rubble.Add((Time + 2.0, pos, p.Volume, radius));
        }
    }
}
