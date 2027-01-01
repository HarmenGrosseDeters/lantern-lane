using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using LanternLane.Vigil.Core.Siege;
using SiegeMeasure;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string Arg(string name, string fallback)
{
    int i = Array.IndexOf(args, "--" + name);
    return i >= 0 ? args[i + 1] : fallback;
}

var settings = new Settings();
if (Arg("set", "") is { Length: > 0 } json)
    settings = JsonSerializer.Deserialize<Settings>(json) ?? settings;
if (Arg("mode", "").Equals("alpine", StringComparison.OrdinalIgnoreCase))
{
    AlpineRunner.Run(args);
    return;
}
if (Arg("mode", "").Equals("works", StringComparison.OrdinalIgnoreCase))
{
    SiegeWorksRunner.Run(args);
    return;
}
if (Arg("mode", "") is { Length: > 0 } modeStr)
    settings = settings with { Mode = Enum.Parse<SiegeMode>(modeStr, ignoreCase: true), Name = settings.Name == "base" ? modeStr.ToLowerInvariant() : settings.Name };
if (args.Contains("--free-stone")) settings = settings with { Name = settings.Name + "+free-stone", FreeStone = true };
if (args.Contains("--harmless")) settings = settings with { Name = settings.Name + "+harmless", Harmless = true };
if (args.Contains("--fast-rubble")) settings = settings with { Name = settings.Name + "+fast-rubble", FastRubble = true };
if (args.Contains("--fast-balance")) settings = settings with { Name = settings.Name + "+fast-balance", FastBalance = true };
var defaultPlayers = settings.Mode == SiegeMode.Commander
    ? "cmd-idle,cmd-random,cmd-balanced,cmd-bastion,cmd-flood,cmd-sortie,cmd-adaptive"
    : string.Join(",", Player.Names[..6]);
var players = Arg("players", defaultPlayers).Split(',');
var range = Arg("seeds", "1-10").Split('-').Select(uint.Parse).ToArray();
string outFile = Arg("out", "");
string sumFile = Arg("summarize", "");
var props = typeof(Row).GetProperties();
var fileLock = new object();

List<Row> sorted;
if (sumFile.Length > 0)
{
    var lines = File.ReadAllLines(sumFile);
    var headerCols = lines[0].Split(',');
    var parsed = new List<Row>(lines.Length - 1);
    for (int li = 1; li < lines.Length; li++)
    {
        if (string.IsNullOrWhiteSpace(lines[li])) continue;
        var cols = lines[li].Split(',');
        object boxed = new Row();
        for (int ci = 0; ci < Math.Min(headerCols.Length, cols.Length); ci++)
        {
            var prop = props.FirstOrDefault(p => p.Name == headerCols[ci]);
            if (prop == null) continue;
            object val = prop.PropertyType == typeof(string) ? (object)cols[ci]
                : prop.PropertyType == typeof(uint) ? (object)uint.Parse(cols[ci], CultureInfo.InvariantCulture)
                : prop.PropertyType == typeof(int) ? (object)int.Parse(cols[ci], CultureInfo.InvariantCulture)
                : (object)double.Parse(cols[ci], CultureInfo.InvariantCulture);
            prop.SetValue(boxed, val);
        }
        parsed.Add((Row)boxed);
    }
    sorted = parsed
        .GroupBy(r => (r.Player, r.Seed))
        .Select(g => g.Last())
        .OrderBy(r => Array.IndexOf(Player.Names, r.Player))
        .ThenBy(r => r.Seed)
        .ToList();
}
else
{
    var jobs = (from p in players from s in Enumerable.Range((int)range[0], (int)(range[^1] - range[0] + 1)) select (p, seed: (uint)s)).ToList();
    var rows = new ConcurrentBag<Row>();
    var clock = Stopwatch.StartNew();
    if (outFile.Length > 0 && !File.Exists(outFile))
        File.WriteAllLines(outFile, new[] { string.Join(",", props.Select(p => p.Name)) });

    Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = int.Parse(Arg("jobs", Environment.ProcessorCount.ToString())) }, job =>
    {
        var row = Run(job.p, job.seed, settings);
        rows.Add(row);
        if (outFile.Length > 0)
        {
            string csvLine = string.Join(",", props.Select(p => Convert.ToString(p.GetValue(row), CultureInfo.InvariantCulture)));
            lock (fileLock)
                File.AppendAllLines(outFile, new[] { csvLine });
        }
        string surv = row.Survivors.Length > 0 ? $" surv=[{row.Survivors}]" : "";
        Console.Error.WriteLine($"{row.Set} {row.Player} seed {row.Seed}: {row.Outcome} wave {row.WaveReached} after {row.Seconds:0} s cuts={row.Cuts} ({row.Timing}){surv} ({rows.Count}/{jobs.Count}, {clock.Elapsed.TotalSeconds:0} s)");
    });

    sorted = rows.OrderBy(r => Array.IndexOf(Player.Names, r.Player)).ThenBy(r => r.Seed).ToList();
}

Console.WriteLine($"set={settings.Name} mode={settings.Mode}");
Console.WriteLine("player          games  wave med [q1..q3]  wins  seconds  stalled  open-until  warn-s  lowest  topples/hit  drown  blocks  stoneEnd/Max  moves");
foreach (var grp in sorted.GroupBy(r => r.Player))
{
    var l = grp.ToList();
    var lost = l.Where(r => r.Outcome == "Defeat").ToList();
    var all = l.SelectMany(r => r.Mix.Split(';', StringSplitOptions.RemoveEmptyEntries)).Select(x => x.Split(':')).GroupBy(x => x[0]).ToDictionary(x => x.Key, x => x.Sum(y => int.Parse(y[1])));
    double total = Math.Max(1.0, all.Values.Sum());
    Console.WriteLine($"{grp.Key,-15} {l.Count,5}  {Q(l, r => r.WaveReached, .5),4:0.0} [{Q(l, r => r.WaveReached, .25):0.0}..{Q(l, r => r.WaveReached, .75):0.0}]  {l.Count(r => r.Outcome == "Victory"),4}  {Q(l, r => r.Seconds, .5),7:0}  {l.Count(r => r.Outcome == "Stalled"),7}  {Q(l, r => r.OpenUntil, .5),10:0.00}  {(lost.Count > 0 ? Q(lost, r => r.WarningSeconds, .5).ToString("0") : "-"),6}  {Q(l, r => r.LowestKeep, .5),6:0}  {l.Sum(r => r.Topples),5}/{l.Sum(r => r.ToppleHits),-5}  {Q(l, r => r.Drowned, .5),5:0}  {Q(l, r => r.Patches, .5),6:0}  {Q(l, r => r.StoneEnd, .5),6:0}/{Q(l, r => r.StoneMax, .5),-5:0}  "
        + string.Join(" ", all.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {100 * x.Value / total:0}%")));
}
if (settings.Mode == SiegeMode.Commander)
{
    Console.WriteLine("\ncommander attribution (median kills per game: treb / archer / melee / drown / crush | sluices | outposts held at end):");
    foreach (var grp in sorted.GroupBy(r => r.Player))
    {
        var l = grp.ToList();
        Console.WriteLine($"  {grp.Key,-15} treb={Q(l, r => r.TrebKills, .5),4:0}  archer={Q(l, r => r.ArcherKills, .5),4:0}  melee={Q(l, r => r.MeleeKills, .5),4:0}  drown={Q(l, r => r.Drowned, .5),4:0}  crush={Q(l, r => r.CrushKills, .5),3:0}  | sluices={Q(l, r => r.SluiceCycles, .5),3:0}  outposts={Q(l, r => r.OutpostsHeld, .5),3:0.0}/4");
    }
}
return;

static double Q(List<Row> l, Func<Row, double> f, double q)
{
    var v = l.Select(f).OrderBy(x => x).ToList();
    double i = q * (v.Count - 1);
    int lo = (int)i;
    return v[lo] + (v[Math.Min(lo + 1, v.Count - 1)] - v[lo]) * (i - lo);
}

static Row Run(string playerName, uint seed, Settings set)
{
    bool trackHistory = playerName != "idle" && !playerName.StartsWith("cmd-", StringComparison.Ordinal);
    var g = new Game(seed, set, unchecked((int)(seed * 7919 + 17)), trackHistory);
    var player = new Player(playerName, g);
    while (!g.Over)
    {
        player.Act();
        g.Step();
    }
    bool won = g.W.Phase == SiegePhase.Victory;
    var waves = g.Waves.Select(w => (w.Start, End: double.IsNaN(w.End) ? g.Time : w.End)).ToList();

    double deadMax = 0, deadOver = 0, waveTime = 0;
    for (int i = 0; i < waves.Count; i++)
    {
        var (start, end) = waves[i];
        double last = start;
        waveTime += end - start;
        foreach (var t in g.Moves.Where(m => m.Mattered && m.Time >= start && m.Time <= end).Select(m => m.Time).Append(end))
        {
            double gap = t - last;
            deadMax = Math.Max(deadMax, gap);
            if (gap > 10) deadOver += gap;
            last = t;
        }
    }

    return new Row
    {
        Set = set.Name,
        Player = playerName,
        Seed = seed,
        Outcome = won ? "Victory" : g.W.Phase == SiegePhase.Defeat ? "Defeat" : g.Stalled ? "Stalled" : "TimeCap",
        WaveReached = won ? 6 : g.W.WaveNumber,
        Seconds = Math.Round(g.Time, 1),
        OpenUntil = Math.Round(g.LastOpen / g.Time, 3),
        WarningSeconds = Math.Round(g.Time - g.LastOpen, 1),
        LowestKeep = Math.Round(g.MinKeep, 1),
        Topples = g.Topples,
        ToppleHits = g.ToppleHits,
        Drowned = g.W.EnemiesDrowned,
        TrebKills = g.W.TrebuchetKills,
        ArcherKills = g.W.ArcherKills,
        MeleeKills = g.W.DefenderMeleeKills,
        CrushKills = g.W.TotalCrushKills,
        SluiceCycles = g.Sim.Commander.SluiceCycles,
        OutpostsHeld = g.W.Districts.Count(d => d.IsOutpost && d.Owner == DistrictOwner.Defender),
        Cuts = g.Cuts,
        Patches = g.Patches,
        StoneEnd = Math.Round(g.W.StoneBudget),
        StoneMax = Math.Round(g.StoneMax),
        StoneSpent = Math.Round(g.StoneSpent),
        StoneBy = string.Join(";", g.StoneBy.OrderBy(x => x.Key).Select(x => $"{x.Key}:{x.Value:0}")),
        DeadMax = Math.Round(deadMax, 1),
        DeadShare = Math.Round(waveTime > 0 ? deadOver / waveTime : 0, 3),
        Mix = string.Join(";", g.Moves.GroupBy(m => m.Act).OrderBy(x => x.Key).Select(x => $"{x.Key}:{x.Count()}")),
        Mattered = g.Moves.Count(m => m.Mattered),
        Hash = g.Hash.ToString("x16"),
        Timing = $"w={g.WaterMs:0}ms b={g.BattleMs:0}ms c={g.CutMs:0}ms",
        Survivors = won ? "" : g.Survivors
    };
}

public sealed record Row
{
    public string Set { get; init; } = "";
    public string Player { get; init; } = "";
    public uint Seed { get; init; }
    public string Outcome { get; init; } = "";
    public double WaveReached { get; init; }
    public double Seconds { get; init; }
    public double OpenUntil { get; init; }
    public double WarningSeconds { get; init; }
    public double LowestKeep { get; init; }
    public int Topples { get; init; }
    public int ToppleHits { get; init; }
    public int Drowned { get; init; }
    public int TrebKills { get; init; }
    public int ArcherKills { get; init; }
    public int MeleeKills { get; init; }
    public int CrushKills { get; init; }
    public int SluiceCycles { get; init; }
    public int OutpostsHeld { get; init; }
    public int Cuts { get; init; }
    public int Patches { get; init; }
    public double StoneEnd { get; init; }
    public double StoneMax { get; init; }
    public double StoneSpent { get; init; }
    public string StoneBy { get; init; } = "";
    public double DeadMax { get; init; }
    public double DeadShare { get; init; }
    public string Mix { get; init; } = "";
    public int Mattered { get; init; }
    public string Hash { get; init; } = "";
    public string Timing { get; init; } = "";
    public string Survivors { get; init; } = "";
}
