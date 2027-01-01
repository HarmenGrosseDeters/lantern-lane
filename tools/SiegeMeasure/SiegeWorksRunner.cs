using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace SiegeMeasure;

internal static class SiegeWorksRunner
{
    public sealed record ResultRow(
        string Player,
        uint Seed,
        string Outcome,
        bool Stalled,
        int Parleys,
        int Assaults,
        int TrenchesOpened,
        int TrenchesStopped,
        double KeepHp,
        double Resolve,
        double Morale,
        double Seconds,
        int ArcherKills,
        int DrownKills,
        int CrushKills,
        int FireKills,
        int MeleeKills,
        ulong Hash,
        string Diagnostic,
        int CounterWorks = 0,
        int Crises = 0);

    private const string CsvHeader = "Player,Seed,Outcome,Stalled,Parleys,Assaults,TrenchesOpened,TrenchesStopped,KeepHp,Resolve,Morale,Seconds,ArcherKills,DrownKills,CrushKills,FireKills,MeleeKills,Hash,CounterWorks,Crises";

    private static readonly (string Name, Func<ISiegeWorksPolicy> Factory)[] Profiles =
    {
        ("sw-idle",       () => new IdleSiegeWorksPolicy()),
        ("sw-random",     () => new RandomSiegeWorksPolicy()),
        ("sw-balanced",   () => FocusedSiegeWorksPolicy.CreateBalanced()),
        ("sw-stone",      () => FocusedSiegeWorksPolicy.CreatePureTag("sw-stone",      SiegeDoctrine.BastionTraps,   CastellanTrait.Cautious, SiegeTag.Stone)),
        ("sw-water",      () => FocusedSiegeWorksPolicy.CreatePureTag("sw-water",      SiegeDoctrine.FloodAttrition, CastellanTrait.Engineer, SiegeTag.Water)),
        ("sw-fire",       () => FocusedSiegeWorksPolicy.CreatePureTag("sw-fire",       SiegeDoctrine.SortieCommand,  CastellanTrait.Hothead,  SiegeTag.Fire)),
        ("sw-earthworks", () => FocusedSiegeWorksPolicy.CreatePureTag("sw-earthworks", SiegeDoctrine.Balanced,       CastellanTrait.Engineer, SiegeTag.Earthworks)),
        ("sw-archery",    () => FocusedSiegeWorksPolicy.CreatePureTag("sw-archery",    SiegeDoctrine.Balanced,       CastellanTrait.Cautious, SiegeTag.Archery))
    };

    public static void Run(string[] args)
    {
        string Arg(string name, string fallback)
        {
            int i = Array.IndexOf(args, "--" + name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        string sumFile = Arg("summarize", "");
        string outFile = Arg("out", "");
        bool fastBalance = args.Contains("--fast-balance");
        var filter = Arg("players", string.Join(",", Profiles.Select(p => p.Name))).Split(',').ToHashSet();
        int maxJobs = int.Parse(Arg("jobs", Environment.ProcessorCount.ToString()), CultureInfo.InvariantCulture);

        List<ResultRow> allRows;
        double elapsedSec = 0.0;

        if (sumFile.Length > 0)
        {
            allRows = LoadCsv(sumFile);
        }
        else
        {
            var range = Arg("seeds", "101-130").Split('-').Select(uint.Parse).ToArray();
            var seeds = Enumerable.Range((int)range[0], (int)(range[^1] - range[0] + 1)).Select(s => (uint)s).ToList();
            var jobs = (from p in Profiles
                        where filter.Contains(p.Name)
                        from s in seeds
                        select (p.Name, p.Factory, Seed: s)).ToList();

            var results = new ConcurrentBag<ResultRow>();
            var fileLock = new object();
            if (outFile.Length > 0 && !File.Exists(outFile))
                File.WriteAllLines(outFile, new[] { CsvHeader });

            var clock = Stopwatch.StartNew();
            int completed = 0;
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = maxJobs }, job =>
            {
                var row = RunOne(job.Name, job.Factory(), job.Seed, fastBalance);
                results.Add(row);
                if (outFile.Length > 0)
                {
                    lock (fileLock)
                        File.AppendAllLines(outFile, new[] { ToCsv(row) });
                }
                int done = Interlocked.Increment(ref completed);
                string tag = row.Stalled ? $" STALL[{row.Diagnostic}]" : "";
                Console.Error.WriteLine($"  {row.Player,-13} s{row.Seed}: {row.Outcome,-12} p={row.Parleys} stop={row.TrenchesStopped}/{row.TrenchesOpened} cw={row.CounterWorks} cr={row.Crises} k={row.KeepHp:0} r={row.Resolve:0} m={row.Morale:0} t={row.Seconds:0}s{tag} ({done}/{jobs.Count}, {clock.Elapsed.TotalSeconds:0}s)");
            });
            clock.Stop();
            elapsedSec = clock.Elapsed.TotalSeconds;
            allRows = results.ToList();
        }

        PrintSummary(allRows, filter, elapsedSec, maxJobs, sumFile.Length > 0, fastBalance);
    }

    private static void PrintSummary(List<ResultRow> rows, HashSet<string> filter, double elapsedSec, int maxJobs, bool fromCsv, bool fastBalance)
    {
        string setLabel = fastBalance ? "works+fast-balance" : fromCsv ? "csv" : "works";
        Console.WriteLine($"set={setLabel} mode=SiegeWorks");
        Console.WriteLine("player          games  wins  l-keep  l-mor  stall  parleys  stop%  keep  resolve  morale   sec | arch  drown  crush  fire  melee | dominant");
        foreach (var (name, _) in Profiles.Where(p => filter.Contains(p.Name)))
        {
            var list = rows.Where(r => r.Player == name).ToList();
            if (list.Count == 0) continue;
            int wins = list.Count(r => r.Outcome == "Victory");
            int lKeep = list.Count(r => r.Outcome == "DefeatKeep");
            int lMor = list.Count(r => r.Outcome == "DefeatMorale");
            int stalls = list.Count(r => r.Stalled);
            double parleys = Median(list.Select(r => (double)r.Parleys));
            double stopPct = list.Sum(r => r.TrenchesOpened) == 0 ? 0.0 : 100.0 * list.Sum(r => r.TrenchesStopped) / list.Sum(r => r.TrenchesOpened);
            double keep = Median(list.Select(r => r.KeepHp));
            double resolve = Median(list.Select(r => r.Resolve));
            double morale = Median(list.Select(r => r.Morale));
            double sec = Median(list.Select(r => r.Seconds));
            double arch = list.Average(r => r.ArcherKills);
            double drown = list.Average(r => r.DrownKills);
            double crush = list.Average(r => r.CrushKills);
            double fire = list.Average(r => r.FireKills);
            double melee = list.Average(r => r.MeleeKills);
            var dom = new (string Label, double Avg)[]
            {
                ("arch", arch), ("drown", drown), ("crush", crush), ("fire", fire), ("melee", melee)
            }.OrderByDescending(x => x.Avg).First();

            Console.WriteLine($"{name,-14}  {list.Count,5}  {wins,4}  {lKeep,6}  {lMor,5}  {stalls,5}  {parleys,7:0.0}  {stopPct,4:0}%  {keep,4:0}  {resolve,7:0}  {morale,6:0}  {sec,4:0} | {arch,4:0}  {drown,5:0}  {crush,5:0}  {fire,4:0}  {melee,5:0} | {dom.Label} ({dom.Avg:0})");
        }
        if (fromCsv)
            Console.WriteLine($"rows={rows.Count} source=csv");
        else
            Console.WriteLine($"elapsed={elapsedSec:0.0}s jobs={maxJobs}");
    }

    private static string ToCsv(ResultRow r) => string.Join(",",
        r.Player,
        r.Seed.ToString(CultureInfo.InvariantCulture),
        r.Outcome,
        r.Stalled ? "1" : "0",
        r.Parleys.ToString(CultureInfo.InvariantCulture),
        r.Assaults.ToString(CultureInfo.InvariantCulture),
        r.TrenchesOpened.ToString(CultureInfo.InvariantCulture),
        r.TrenchesStopped.ToString(CultureInfo.InvariantCulture),
        r.KeepHp.ToString("0.###", CultureInfo.InvariantCulture),
        r.Resolve.ToString("0.###", CultureInfo.InvariantCulture),
        r.Morale.ToString("0.###", CultureInfo.InvariantCulture),
        r.Seconds.ToString("0.##", CultureInfo.InvariantCulture),
        r.ArcherKills.ToString(CultureInfo.InvariantCulture),
        r.DrownKills.ToString(CultureInfo.InvariantCulture),
        r.CrushKills.ToString(CultureInfo.InvariantCulture),
        r.FireKills.ToString(CultureInfo.InvariantCulture),
        r.MeleeKills.ToString(CultureInfo.InvariantCulture),
        r.Hash.ToString("x16", CultureInfo.InvariantCulture),
        r.CounterWorks.ToString(CultureInfo.InvariantCulture),
        r.Crises.ToString(CultureInfo.InvariantCulture));

    private static List<ResultRow> LoadCsv(string path)
    {
        var lines = File.ReadAllLines(path);
        var map = new Dictionary<(string Player, uint Seed), ResultRow>();
        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            var c = lines[i].Split(',');
            var row = new ResultRow(
                c[0],
                uint.Parse(c[1], CultureInfo.InvariantCulture),
                c[2],
                c[3] == "1",
                int.Parse(c[4], CultureInfo.InvariantCulture),
                int.Parse(c[5], CultureInfo.InvariantCulture),
                int.Parse(c[6], CultureInfo.InvariantCulture),
                int.Parse(c[7], CultureInfo.InvariantCulture),
                double.Parse(c[8], CultureInfo.InvariantCulture),
                double.Parse(c[9], CultureInfo.InvariantCulture),
                double.Parse(c[10], CultureInfo.InvariantCulture),
                double.Parse(c[11], CultureInfo.InvariantCulture),
                int.Parse(c[12], CultureInfo.InvariantCulture),
                int.Parse(c[13], CultureInfo.InvariantCulture),
                int.Parse(c[14], CultureInfo.InvariantCulture),
                int.Parse(c[15], CultureInfo.InvariantCulture),
                int.Parse(c[16], CultureInfo.InvariantCulture),
                ulong.Parse(c[17], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                string.Empty,
                c.Length > 18 ? int.Parse(c[18], CultureInfo.InvariantCulture) : 0,
                c.Length > 19 ? int.Parse(c[19], CultureInfo.InvariantCulture) : 0);
            map[(row.Player, row.Seed)] = row;
        }
        return map.Values.ToList();
    }

    public static ResultRow RunOne(string playerName, ISiegeWorksPolicy policy, uint seed, bool fastBalance = false)
    {
        const double dt = 1.0 / 30.0;
        const double stallAfter = 180.0;
        const double hardSafetySec = 1800.0; // diagnostic guard only — never counts as Victory!

        var sim = new SiegeSimulation(seed, SiegeMode.SiegeWorks)
        {
            AutoDecideAll = true,
            WorksPolicy = policy
        };
        sim.Wall.FractureVisualRubble = false;
        sim.Wall.ComputeDetailedStructuralMetrics = false;
        sim.Wall.ApproximateWallImpacts = fastBalance;
        var works = sim.Works!;

        var shots = new List<(ShotPlan Plan, double At, bool IsPlayer)>();
        var cuts = new Queue<(WallImpactRequest Req, int Seed, bool IsPlayer)>();
        var rubble = new List<(double At, Vector3d Pos, double Volume, double Radius)>();

        double time = 0.0;
        double lastChange = 0.0;
        var prevState = (works.Phase, sim.Waves.AliveEnemyCount, works.TrenchSegmentsCarved, Math.Round(works.EnemyResolve), Math.Round(works.GarrisonMorale), Math.Round(sim.Waves.KeepHp), works.ParleyCount);
        int steps = 0;
        ulong hash = 14695981039346656037UL;
        void Mix(double v) => hash = (hash ^ (ulong)BitConverter.DoubleToInt64Bits(v)) * 1099511628211UL;

        bool stalled = false;
        while (works.Phase is not (SiegeWorksPhase.Victory or SiegeWorksPhase.Defeat))
        {
            double stepDt = works.Phase == SiegeWorksPhase.Digging ? 0.05 : dt;
            steps++;
            time += stepDt;

            // Process queued boolean wall cuts (1 per tick for faithful deterministic physics).
            if (cuts.Count > 0)
            {
                var (req, cSeed, isPlayer) = cuts.Dequeue();
                var res = req.IsSweptTunnel
                    ? sim.Wall.ComputeSweptImpact(req.SweepStart, req.SweepEnd, req.HalfWidth, req.HalfHeight, cSeed, sim.Terrain, isPlayerShot: false)
                    : sim.Wall.ComputeImpact(req.Target, req.Radius, cSeed, sim.Terrain, isPlayerShot: isPlayer);
                if (sim.Wall.TryCommitImpact(res))
                {
                    sim.RecordImpact(res);
                    foreach (var p in res.Rubble)
                        if (!p.IsTopple && p.Volume > 0.5)
                            rubble.Add((time + 0.6, p.Centroid, p.Volume, Math.Max(3.5, Math.Cbrt(p.Volume))));
                }
            }

            var ev = sim.StepSiegeWorks(stepDt);

            foreach (var es in ev.EnemyShots)
            {
                var plan = sim.PlanShotFrom(es.Origin, es.Target, !es.IsDirectKeepShot, isEnemy: true, es.Radius, es.IsDirectKeepShot);
                shots.Add((plan, time + plan.FlightTime, false));
            }
            foreach (var ab in ev.AutoTrebuchetShots)
            {
                var plan = sim.PlanShotFrom(ab.Origin, ab.Target, hitsWall: false, isEnemy: false, ab.Radius);
                shots.Add((plan, time + plan.FlightTime, true));
            }
            foreach (var cs in ev.CommanderShots)
            {
                var plan = sim.PlanShotFrom(cs.Origin, cs.Target, cs.HitsWall, isEnemy: false, cs.Radius);
                shots.Add((plan, time + plan.FlightTime, true));
            }
            foreach (var rh in ev.RamHits)
                cuts.Enqueue((rh, steps * 17, false));

            var discardEvents = new SiegeStepEvents();
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var (plan, at, isPlayer) = shots[i];
                if (time < at) continue;
                shots.RemoveAt(i);
                if (plan.IsDirectKeepShot)
                    sim.Waves.ApplyDirectKeepDamage(2.8, discardEvents);
                else if (plan.HitsWall)
                    cuts.Enqueue((new WallImpactRequest(plan.Target, plan.CraterRadius), plan.Seed, isPlayer));
                else
                {
                    sim.ImpactTerrain(plan.Target, 9.0, 4.0);
                    if (!plan.IsEnemy)
                    {
                        bool foundry = sim.Waves.HasDistrictPerk(DistrictPerk.Foundry);
                        bool beacon = sim.Waves.HasDistrictPerk(DistrictPerk.WatchBeacon);
                        double dmg = 260.0 * sim.Waves.Progression.TrebuchetDamageMultiplier(foundry, beacon) * works.TrebuchetDamageBonus();
                        double rad = sim.Waves.Progression.TrebuchetSplashRadius(foundry, beacon);
                        sim.ApplyBoulderSplash(plan.Target, rad, dmg);
                    }
                }
            }

            for (int i = rubble.Count - 1; i >= 0; i--)
            {
                var r = rubble[i];
                if (time < r.At) continue;
                sim.Terrain.AddRubbleMound(r.Pos.xy, r.Radius * 1.15, r.Volume * 0.75);
                sim.RecordRubbleSettled(r.Volume);
                rubble.RemoveAt(i);
            }

            var curState = (works.Phase, sim.Waves.AliveEnemyCount, works.TrenchSegmentsCarved, Math.Round(works.EnemyResolve), Math.Round(works.GarrisonMorale), Math.Round(sim.Waves.KeepHp), works.ParleyCount);
            if (curState != prevState)
            {
                prevState = curState;
                lastChange = time;
            }

            if (steps % 15 == 0)
            {
                Mix(works.EnemyResolve);
                Mix(works.GarrisonMorale);
                Mix(sim.Waves.KeepHp);
                Mix(works.TrenchSegmentsCarved);
                Mix(sim.Waves.AliveEnemyCount);
            }

            if (time - lastChange > stallAfter || time >= hardSafetySec)
            {
                stalled = true;
                break;
            }
        }

        string outcome = stalled
            ? "Stalled"
            : works.Phase == SiegeWorksPhase.Victory
                ? "Victory"
                : sim.Waves.KeepHp <= 0.0
                    ? "DefeatKeep"
                    : "DefeatMorale";

        string surv = stalled
            ? string.Join(";", sim.Waves.Enemies.Where(e => e.Alive).Take(3).Select(e => $"{e.Kind}@({e.Pos.x:0},{e.Pos.y:0})hp={e.Hp:0}/stk={e.StuckTimer:0}/sc={e.Scaling}/br={e.BridgeDeployed}/la={e.Launched}"))
            : string.Empty;
        string diag = stalled
            ? $"phase={works.Phase} t={time:0}s parley={works.ParleyCount} alive={sim.Waves.AliveEnemyCount} keep={sim.Waves.KeepHp:0} res={works.EnemyResolve:0} mor={works.GarrisonMorale:0} trenches={works.Trenches.Count(t => t.Active)}/{works.Trenches.Count} surv=[{surv}]"
            : string.Empty;

        return new ResultRow(
            playerName,
            seed,
            outcome,
            stalled,
            works.ParleyCount,
            works.AssaultsLaunched,
            works.TotalTrenchesOpened,
            works.TrenchesStoppedByCounterWork,
            sim.Waves.KeepHp,
            works.EnemyResolve,
            works.GarrisonMorale,
            time,
            sim.Waves.ArcherKills,
            sim.Waves.EnemiesDrowned,
            sim.Waves.TotalCrushKills,
            sim.Waves.FireKills,
            sim.Waves.DefenderMeleeKills,
            hash,
            diag,
            works.CounterWorksUsedCount,
            works.CrisesResolvedCount);
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(x => x).ToList();
        if (sorted.Count == 0) return 0.0;
        int mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : 0.5 * (sorted[mid - 1] + sorted[mid]);
    }
}
