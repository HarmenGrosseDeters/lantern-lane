using System.Collections.Concurrent;
using LanternLane.Vigil.Core.AlpineSiege;

namespace SiegeMeasure;

internal static class AlpineRunner
{
    private static readonly (string Name, AlpineCastellanId? Castellan)[] Profiles =
    {
        ("alpine-idle",      null),
        ("alpine-avalanche", AlpineCastellanId.AvalancheWarden),
        ("alpine-glacier",   AlpineCastellanId.GlacierEngineer),
        ("alpine-alchemist", AlpineCastellanId.CliffAlchemist),
        ("alpine-marshal",   AlpineCastellanId.ViaductMarshal),
        ("alpine-eyrie",     AlpineCastellanId.EyrieArchitect)
    };

    public static void Run(string[] args)
    {
        string Arg(string name, string fallback)
        {
            int i = Array.IndexOf(args, "--" + name);
            return i >= 0 ? args[i + 1] : fallback;
        }

        var range = Arg("seeds", "101-110").Split('-').Select(uint.Parse).ToArray();
        var seeds = Enumerable.Range((int)range[0], (int)(range[^1] - range[0] + 1)).Select(s => (uint)s).ToList();
        var playerFilter = Arg("players", string.Join(",", Profiles.Select(p => p.Name))).Split(',').ToHashSet();

        Console.WriteLine("set=alpine mode=Alpine");
        Console.WriteLine("player            games  wins  tmo  wave  keep   kills | crush  fall  water  fire  ballista  melee   ff  | dominant");

        var jobs = (from p in Profiles
                    where playerFilter.Contains(p.Name)
                    from s in seeds
                    select (p.Name, p.Castellan, Seed: s)).ToList();

        var allResults = new ConcurrentBag<(string Name, bool Won, bool TimedOut, int Wave, double Keep, int Kills, int Crush, int Fall, int Water, int Fire, int Bal, int Melee, int Ff)>();
        int maxJobs = int.Parse(Arg("jobs", Environment.ProcessorCount.ToString()));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = maxJobs }, job =>
        {
            var sim = new AlpineSimulation(job.Seed, job.Castellan ?? AlpineCastellanId.GlacierEngineer, autoCommanderEnabled: job.Castellan.HasValue)
            {
                FractureVisualRubble = false
            };
            sim.Fortress.FractureVisualRubble = false;
            sim.Fortress.TransferVisualAttributes = false;
            if (!job.Castellan.HasValue)
            {
                sim.AutoCommanderEnabled = false;
                sim.StartNextWave();
            }

            const double dt = 0.05;
            int maxSteps = 20 * 360; // 6 min cap
            for (int s = 0; s < maxSteps; s++)
            {
                if (sim.Phase is AlpinePhase.Victory or AlpinePhase.Defeat) break;
                if (sim.Phase == AlpinePhase.Build && !job.Castellan.HasValue)
                    sim.StartNextWave();
                sim.Step(dt);
            }

            bool won = sim.Phase == AlpinePhase.Victory;
            bool tmo = sim.Phase is not (AlpinePhase.Victory or AlpinePhase.Defeat);
            if (tmo && job.Seed == seeds[0])
            {
                var sample = sim.Enemies.Where(e => e.Alive).Take(3)
                    .Select(e => $"{e.Kind}@({e.Pos.x:F1},{e.Pos.y:F1},{e.Pos.z:F1}) air={e.Airborne} side={e.Side} hp={e.Hp:F0} flow=({sim.Nav.SampleFlow(e.Pos.x, e.Pos.y).x:F2},{sim.Nav.SampleFlow(e.Pos.x, e.Pos.y).y:F2})");
                Console.Error.WriteLine($"  TMO {job.Name} s{job.Seed} w{sim.WaveNumber} rem={sim.EnemiesRemainingToSpawn} alive={sim.AliveEnemies}: {string.Join(" | ", sample)}");
            }
            allResults.Add((
                job.Name,
                won,
                tmo,
                won ? AlpineSimulation.TotalWaves + 1 : sim.WaveNumber,
                sim.KeepHp,
                sim.TotalKills,
                sim.KillCounts[AlpineKillSource.Avalanche] + sim.KillCounts[AlpineKillSource.Millstone],
                sim.KillCounts[AlpineKillSource.FallAbyss],
                sim.KillCounts[AlpineKillSource.Water],
                sim.KillCounts[AlpineKillSource.PitchFire],
                sim.KillCounts[AlpineKillSource.Ballista],
                sim.KillCounts[AlpineKillSource.StaffMelee],
                sim.KillCounts[AlpineKillSource.FriendlyFire]));
        });

        clock.Stop();

        foreach (var (name, _) in Profiles.Where(p => playerFilter.Contains(p.Name)))
        {
            var list = allResults.Where(r => r.Name == name).ToList();
            if (list.Count == 0) continue;
            int wins = list.Count(r => r.Won);
            int tmos = list.Count(r => r.TimedOut);
            double crush = list.Average(r => r.Crush);
            double fall = list.Average(r => r.Fall);
            double water = list.Average(r => r.Water);
            double fire = list.Average(r => r.Fire);
            double bal = list.Average(r => r.Bal);
            double melee = list.Average(r => r.Melee);
            double ff = list.Average(r => r.Ff);
            var dom = new (string Label, double Avg)[]
            {
                ("crush", crush), ("fall", fall), ("water", water),
                ("fire", fire), ("ballista", bal), ("melee+ff", melee + ff)
            }.OrderByDescending(x => x.Avg).First();

            Console.WriteLine($"{name,-17} {list.Count,5}  {wins,4}  {tmos,3}  {list.Average(r => r.Wave),4:0.0}  {list.Average(r => r.Keep),4:0}  {list.Average(r => r.Kills),6:0.0} | {crush,5:0.0}  {fall,4:0.0}  {water,5:0.0}  {fire,4:0.0}  {bal,8:0.0}  {melee,5:0.0}  {ff,4:0.0} | {dom.Label} ({dom.Avg:0.0})");
        }
        Console.WriteLine($"elapsed={clock.Elapsed.TotalSeconds:0.0}s jobs={maxJobs}");
    }
}
