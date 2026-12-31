using g3;
using LanternLane.Vigil.Core.Siege;

namespace SiegeMeasure;

public sealed class Player
{
    public static readonly string[] Names =
    {
        "idle", "random", "patch", "topple", "gunner", "mixed", "mixed-noshoot", "mixed-nopatch", "mixed-notopple", "guard", "full",
        "cmd-idle", "cmd-random", "cmd-balanced", "cmd-bastion", "cmd-flood", "cmd-sortie", "cmd-adaptive"
    };

    private readonly string name;
    private readonly Game g;
    private double nextMove;
    private int lastPreparedWave = -1;
    private readonly List<(Vector2d Pos, double Time)> patched = new();
    private readonly Dictionary<(int, int), double> towerShot = new();
    private readonly Dictionary<(int, int), int> towerNotches = new();

    public Player(string name, Game game)
    {
        if (!Names.Contains(name)) throw new ArgumentException($"unknown player {name}");
        this.name = name;
        g = game;
        if (name == "cmd-idle")
            g.Sim.Commander.Enabled = false;
    }

    public void Act()
    {
        if (name.StartsWith("cmd-", StringComparison.Ordinal))
        {
            ActCommander();
            return;
        }
        if (name != "idle" && g.W.Progression.PendingDrafts > 0)
        {
            var c = g.W.Progression.CurrentChoices;
            if (c.Count > 0) g.W.Progression.ChooseUpgrade(c[g.Rng.Next(c.Count)].Id, g.W);
        }
        g.StartWaveIfClear();
        if (name == "idle" || g.Time < nextMove) return;
        bool moved = name switch
        {
            "random" => Random(),
            "patch" => Patch(double.PositiveInfinity),
            "topple" => Topple(),
            "gunner" => Gunner(),
            "guard" => Guard(),
            "full" => Patch(40) || Topple() || Guard() || Gunner(),
            "mixed" => Patch(40) || Topple() || Gunner(),
            "mixed-noshoot" => Patch(40) || Topple(),
            "mixed-nopatch" => Topple() || Gunner(),
            "mixed-notopple" => Patch(40) || Gunner(),
            _ => false
        };
        if (moved) nextMove = g.Time + g.Set.Think;
    }

    private void ActCommander()
    {
        if (name == "cmd-idle")
        {
            g.Sim.Commander.Enabled = false;
            g.StartWaveIfClear();
            return;
        }

        // Between-wave Commander decisions ONLY (zero mid-wave micromanagement!)
        while (g.W.Progression.PendingDrafts > 0 && g.W.Progression.CurrentChoices.Count > 0)
        {
            var choices = g.W.Progression.CurrentChoices;
            SiegeUpgradeId pick = name == "cmd-random"
                ? choices[g.Rng.Next(choices.Count)].Id
                : PickBestCommanderUpgrade(choices);
            if (!g.W.Progression.ChooseUpgrade(pick, g.W))
                break;
        }

        if (g.W.Phase == SiegePhase.Build && lastPreparedWave != g.W.WaveNumber)
        {
            lastPreparedWave = g.W.WaveNumber;
            var recon = g.W.GetNextWaveRecon();
            var cmd = g.Sim.Commander;

            switch (name)
            {
                case "cmd-random":
                    cmd.Doctrine = (SiegeDoctrine)g.Rng.Next(4);
                    // Uniform random choice across the 5 focus buttons (4 single flanks + 360°) and erratic prep decrees
                    cmd.FocusFlank = g.Rng.Next(5) switch { 0 => FlankDir.North, 1 => FlankDir.East, 2 => FlankDir.South, 3 => FlankDir.West, _ => null };
                    for (int rTry = 0; rTry < 2; rTry++)
                        if (g.Rng.Next(2) == 0)
                            cmd.TryExecutePrepOrder((CommanderPrepOrder)g.Rng.Next(3), g.Sim);
                    break;

                case "cmd-balanced":
                    cmd.Doctrine = SiegeDoctrine.Balanced;
                    cmd.FocusFlank = recon.Flanks.Length == 1 ? recon.Flanks[0] : null;
                    if (g.Sim.Wall.BreachSites.Count >= 2 && g.W.StoneBudget >= 95.0)
                        cmd.TryExecutePrepOrder(CommanderPrepOrder.FortifyBreaches, g.Sim);
                    else if (g.W.AliveDefenderCount < 8 && g.W.StoneBudget >= 115.0)
                        cmd.TryExecutePrepOrder(CommanderPrepOrder.MusterGarrison, g.Sim);
                    break;

                case "cmd-bastion":
                    cmd.Doctrine = SiegeDoctrine.BastionTraps;
                    cmd.FocusFlank = recon.Flanks.Length == 1 ? recon.Flanks[0] : null;
                    if (g.W.StoneBudget >= 90.0)
                        cmd.TryExecutePrepOrder(CommanderPrepOrder.ArmTowerTraps, g.Sim);
                    break;

                case "cmd-flood":
                    cmd.Doctrine = SiegeDoctrine.FloodAttrition;
                    cmd.FocusFlank = recon.Flanks.Length == 1 ? recon.Flanks[0] : null;
                    if (g.Sim.Wall.BreachSites.Count >= 3 && g.W.StoneBudget >= 105.0)
                        cmd.TryExecutePrepOrder(CommanderPrepOrder.FortifyBreaches, g.Sim);
                    break;

                case "cmd-sortie":
                    cmd.Doctrine = SiegeDoctrine.SortieCommand;
                    cmd.FocusFlank = recon.Flanks.Length == 1 ? recon.Flanks[0] : null;
                    if (g.W.StoneBudget >= 135.0 && g.W.AliveDefenderCount < 8)
                        cmd.TryExecutePrepOrder(CommanderPrepOrder.MusterGarrison, g.Sim);
                    break;

                case "cmd-adaptive":
                {
                    bool hasShieldOrPowder = recon.KeyThreats.Contains(EnemyKind.ShieldBearer) || recon.KeyThreats.Contains(EnemyKind.PowderRunner);
                    bool isBreakerOrTitan = recon.Boss is EnemyKind.BossBreaker or EnemyKind.BossTitan;
                    bool isWarlordWave = recon.Boss == EnemyKind.BossWarlord;
                    int lostOutposts = g.W.Districts.Count(d => d.IsOutpost && d.Owner != DistrictOwner.Defender);
                    double avgRes = 0.5 * (g.Sim.Water.ReservoirChargeFraction(true) + g.Sim.Water.ReservoirChargeFraction(false));

                    if (!recon.Boss.HasValue && hasShieldOrPowder && avgRes >= 0.45)
                        cmd.Doctrine = SiegeDoctrine.FloodAttrition;
                    else if (isWarlordWave && lostOutposts >= 2 && g.W.KeepHp >= 85.0 && g.Sim.Wall.BreachSites.Count <= 2)
                        cmd.Doctrine = SiegeDoctrine.SortieCommand;
                    else if (isBreakerOrTitan || g.Sim.Wall.BreachSites.Count >= 3)
                        cmd.Doctrine = SiegeDoctrine.BastionTraps;
                    else
                        cmd.Doctrine = SiegeDoctrine.Balanced;

                    cmd.FocusFlank = recon.Flanks.Length == 1 ? recon.Flanks[0] : null;

                    if (g.Sim.Wall.BreachSites.Count >= 2 && g.W.StoneBudget >= 95.0)
                        cmd.TryExecutePrepOrder(CommanderPrepOrder.FortifyBreaches, g.Sim);
                    else if (cmd.Doctrine == SiegeDoctrine.BastionTraps && g.W.StoneBudget >= 100.0)
                        cmd.TryExecutePrepOrder(CommanderPrepOrder.ArmTowerTraps, g.Sim);
                    else if (g.W.StoneBudget >= 120.0 && g.W.AliveDefenderCount < 8)
                        cmd.TryExecutePrepOrder(CommanderPrepOrder.MusterGarrison, g.Sim);
                    break;
                }
            }
        }

        g.StartWaveIfClear();
    }

    private SiegeUpgradeId PickBestCommanderUpgrade(IReadOnlyList<SiegeUpgradeCard> choices)
    {
        double Score(SiegeUpgradeId id) => name switch
        {
            "cmd-bastion" => id switch
            {
                SiegeUpgradeId.BasaltMasonry => 10,
                SiegeUpgradeId.MasterMasons => 9,
                SiegeUpgradeId.BossParryCounter => 8,
                SiegeUpgradeId.SinaBallistas => 8,
                SiegeUpgradeId.ShrapnelBoulders => 7,
                SiegeUpgradeId.TwinSalvo => 7,
                _ => 4
            },
            "cmd-flood" => id switch
            {
                SiegeUpgradeId.IronFloodgates => 10,
                SiegeUpgradeId.MoatSpikes => 10,
                SiegeUpgradeId.DeepExcavator => 8,
                SiegeUpgradeId.TwinSalvo => 8,
                SiegeUpgradeId.SinaBallistas => 7,
                _ => 4
            },
            "cmd-sortie" => id switch
            {
                SiegeUpgradeId.VanguardBanner => 10,
                SiegeUpgradeId.PinballMastery => 9,
                SiegeUpgradeId.SinaBallistas => 8,
                SiegeUpgradeId.BossParryCounter => 8,
                _ => 4
            },
            _ => id switch
            {
                SiegeUpgradeId.SinaBallistas => 10,
                SiegeUpgradeId.TwinSalvo => 9.5,
                SiegeUpgradeId.MoatSpikes => 9,
                SiegeUpgradeId.BasaltMasonry => 8.5,
                SiegeUpgradeId.BossParryCounter => 8.5,
                SiegeUpgradeId.IronFloodgates => 8,
                SiegeUpgradeId.MasterMasons => 7.5,
                SiegeUpgradeId.ShrapnelBoulders => 7.5,
                SiegeUpgradeId.VanguardBanner => 7,
                SiegeUpgradeId.PinballMastery => 7,
                _ => 5
            }
        };

        return choices.MaxBy(c => Score(c.Id))!.Id;
    }

    // A tower keeps its place but gets a new block number with every cut.
    private static (int, int) Spot(WallBlock b) => ((int)Math.Round(b.Bounds.Center.x / 8), (int)Math.Round(b.Bounds.Center.y / 8));

    private Vector3d Ground(Vector2d p) => new(p.x, p.y, g.Sim.Terrain.SampleHeight(p.x, p.y));

    /// <summary>Where the seen enemies will be after <paramref name="ahead"/> seconds, from how they moved.</summary>
    private List<(EnemyKind Kind, Vector2d Pos)> Predict(double ahead)
    {
        var now = g.SeenAgo(g.Set.React);
        var earlier = g.SeenAgo(g.Set.React + 0.5).ToDictionary(e => e.Id);
        return now.Select(e =>
        {
            var v = earlier.TryGetValue(e.Id, out var b) ? (e.Pos - b.Pos) / 0.5 : Vector2d.Zero;
            return (e.Kind, e.Pos + v * (ahead + g.Set.React));
        }).ToList();
    }

    private bool OnWall(Vector2d p, IReadOnlyList<WallBlock> blocks) =>
        blocks.Any(b => p.x > b.Bounds.Min.x - 1 && p.x < b.Bounds.Max.x + 1 && p.y > b.Bounds.Min.y - 1 && p.y < b.Bounds.Max.y + 1);

    private bool Gunner()
    {
        if (!g.CanShoot) return false;
        var seen = Predict(1.6);
        var targets = seen.Select(s => s.Pos).Concat(g.W.Catapults.Where(c => c.Alive).Select(c => c.Pos.xy)).ToList();
        // A click on a wall cuts the wall and hurts nobody, so for enemies at a wall a player aims a little beside them.
        targets.AddRange(seen.Where(s => s.Pos.Length > 1).SelectMany(s => new[] { s.Pos * (1 + 9 / s.Pos.Length), s.Pos * (1 - 9 / s.Pos.Length) }));
        if (targets.Count == 0) return false;
        var blocks = g.Sim.Wall.Blocks;
        Vector2d best = default;
        double bestScore = 0;
        foreach (var t in targets)
        {
            double score = 0;
            foreach (var s in seen)
                if (s.Pos.DistanceSquared(t) < 16 * 16) score += SiegeWaveDirector.IsBoss(s.Kind) ? 4 : SiegeWaveDirector.IsHeavyUnit(s.Kind) ? 2 : 1;
            foreach (var c in g.W.Catapults)
                if (c.Alive && c.Pos.xy.DistanceSquared(t) < 16 * 16) score += 2;
            // Anyone already at the keep comes first.
            if (t.Length < 24) score *= 3;
            if (score > bestScore && !OnWall(t, blocks)) { bestScore = score; best = t; }
        }
        if (bestScore <= 0) return false;
        g.Shoot(Ground(best), false, SiegeMeasure.Act.Shoot);
        return true;
    }

    private bool Patch(double enemyWithin)
    {
        if (g.W.StoneBudget < g.BlockCost) return false;
        var seen = g.SeenAgo(g.Set.React);
        Vector3d? best = null;
        double bestDist = enemyWithin;
        foreach (var (pos, _) in g.Sim.Wall.BreachSites)
        {
            double r = pos.xy.Length;
            int tier = r > 88 ? 1 : r > 48 ? 2 : 3;
            var p = pos.xy / r * SiegeTerrain.TierRadius(tier);
            if (g.Sim.Nav.IsBlockedAt(p.x, p.y)) continue;                       // no gap there
            if (patched.Any(x => x.Pos.Distance(p) < 5 && g.Time - x.Time < 10)) continue;
            double dist = seen.Count == 0 ? 1e6 : seen.Min(e => e.Pos.Distance(p));
            if (dist < bestDist) { bestDist = dist; best = new Vector3d(p.x, p.y, SiegeTerrain.TierBaseZ(tier)); }
        }
        if (best is not { } at || !g.Block(at)) return false;
        patched.Add((at.xy, g.Time));
        return true;
    }

    private bool Topple()
    {
        if (!g.CanShoot) return false;
        double fall = g.Set.LandingSeconds > 0 ? g.Set.LandingSeconds : 0;
        var seen = Predict(1.6 + fall);
        WallBlock? best = null;
        int bestCount = 2;
        foreach (var b in g.Sim.Wall.Blocks)
        {
            if (!b.IsTower) continue;
            var c = b.Bounds.Center.xy;
            var land = c + c.Normalized * g.Set.TowerReach;
            int count = seen.Count(s => s.Pos.DistanceSquared(land) < g.Set.TowerRadius * g.Set.TowerRadius);
            if (towerShot.TryGetValue(Spot(b), out var t) && g.Time - t < 2.0) continue;
            if (count > bestCount) { bestCount = count; best = b; }
        }
        if (best == null) return false;
        var centre = best.Bounds.Center.xy;
        var outward = centre.Normalized;
        double radius = SiegeSimulation.DefaultCraterRadius;
        Vector2d aim = centre + outward * (best.Bounds.Width * 0.35);
        if (g.Set.NotchRadius > 0)
        {
            // Two notches at the outer corners, as in the test Tower_notched_at_base_topples_toward_enemy.
            int n = towerNotches[Spot(best)] = towerNotches.GetValueOrDefault(Spot(best)) + 1;
            aim = centre + outward * 2.8 + new Vector2d(-outward.y, outward.x) * (n % 2 == 1 ? 3.2 : -3.2);
            radius = g.Set.NotchRadius;
        }
        towerShot[Spot(best)] = g.Time;
        g.Shoot(new Vector3d(aim.x, aim.y, best.Bounds.Min.z + (g.Set.NotchRadius > 0 ? 2.2 : 3.0)), true, SiegeMeasure.Act.Topple, radius);
        return true;
    }

    /// <summary>Calls the free-standing guards: a counter-attack when a ward is lost, else a guard where the enemy nearest the keep is.</summary>
    private bool Guard()
    {
        if (g.W.Phase != SiegePhase.WaveActive) return false;
        if (g.W.Districts.Any(d => d.Owner != DistrictOwner.Defender) && g.W.StoneBudget >= g.CounterPrice && g.Counter()) return true;
        if (g.W.StoneBudget < g.Set.GuardCost) return false;
        var seen = g.SeenAgo(g.Set.React);
        if (seen.Count == 0) return false;
        return g.Guard(Ground(seen.MinBy(e => e.Pos.LengthSquared)!.Pos));
    }

    private bool Random()
    {
        var seen = g.SeenAgo(g.Set.React);
        var blocks = g.Sim.Wall.Blocks;
        var legal = new List<Func<Vector3d, bool, bool>>();
        if (g.CanShoot) legal.Add((p, wall) => { g.Shoot(p, wall, SiegeMeasure.Act.Shoot); return true; });
        legal.Add((p, _) => g.Earth(p, false));
        legal.Add((p, _) => g.Earth(p, true));
        if (g.W.StoneBudget >= g.BlockCost) legal.Add((p, _) => g.Block(p));
        if (g.W.StoneBudget >= g.Set.GuardCost) legal.Add((p, _) => g.Guard(p));
        if (g.W.StoneBudget >= g.CounterPrice) legal.Add((_, _) => g.Counter());
        if (!g.Sim.NwDamBreached) legal.Add((_, _) => g.Dam(true));
        if (!g.Sim.SeDamBreached) legal.Add((_, _) => g.Dam(false));

        Vector3d target;
        bool onWall = false;
        if (seen.Count > 0 && (blocks.Count == 0 || g.Rng.Next(2) == 0))
            target = Ground(seen[g.Rng.Next(seen.Count)].Pos);
        else
        {
            var b = blocks[g.Rng.Next(blocks.Count)];
            target = new Vector3d(b.Bounds.Center.x, b.Bounds.Center.y, b.Bounds.Min.z + 4.0);
            onWall = true;
        }
        legal[g.Rng.Next(legal.Count)](target, onWall);
        return true;
    }
}
