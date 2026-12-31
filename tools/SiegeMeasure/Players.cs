using g3;
using LanternLane.Vigil.Core.Siege;

namespace SiegeMeasure;

public sealed class Player
{
    public static readonly string[] Names =
        { "idle", "random", "patch", "topple", "gunner", "mixed", "mixed-noshoot", "mixed-nopatch", "mixed-notopple", "guard", "full" };

    private readonly string name;
    private readonly Game g;
    private double nextMove;
    private readonly List<(Vector2d Pos, double Time)> patched = new();
    private readonly Dictionary<(int, int), double> towerShot = new();
    private readonly Dictionary<(int, int), int> towerNotches = new();

    public Player(string name, Game game)
    {
        if (!Names.Contains(name)) throw new ArgumentException($"unknown player {name}");
        this.name = name;
        g = game;
    }

    public void Act()
    {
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
        if (g.W.Districts.Any(d => d.Owner != DistrictOwner.Defender) && g.W.StoneBudget >= g.W.Progression.CounterAttackCost && g.Counter()) return true;
        if (g.W.StoneBudget < SiegeWaveDirector.StaffDefenderCost) return false;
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
        if (g.W.StoneBudget >= SiegeWaveDirector.StaffDefenderCost) legal.Add((p, _) => g.Guard(p));
        if (g.W.StoneBudget >= g.W.Progression.CounterAttackCost) legal.Add((_, _) => g.Counter());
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
