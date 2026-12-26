using g3;

namespace LanternLane.Vigil.Core.Staff;

public enum StaffHabit
{
    ParryDomino,
    Slow,
    NoParry
}

/// <summary>
/// Practice bot for the Staff Arena prototype (--demo, --smoke, and sanity checks).
/// </summary>
public sealed class StaffBot
{
    private readonly StaffHabit habit;
    private readonly Random rng;
    private double think;
    private StaffInput last;

    public StaffBot(StaffHabit habit = StaffHabit.ParryDomino, uint seed = 1)
    {
        this.habit = habit;
        rng = new Random((int)(seed * 2654435761U + 17));
    }

    public StaffInput Act(StaffFight f)
    {
        double interval = habit == StaffHabit.Slow ? 0.14 : 0.04;
        if ((think -= StaffFight.Dt) > 0)
            return last with { Strike = false, Parry = false, Dash = false };
        think = interval;

        var alive = f.Enemies.Where(e => e.Alive && e.State != StaffEnemyState.Spawn).ToList();
        if (alive.Count == 0)
            return last = new StaffInput(Vector2d.Zero, f.Hunter + f.Aim * 3, false, false, false);

        var nearest = alive.MinBy(e => e.Position.DistanceSquared(f.Hunter))!;
        var aim = nearest.Position;
        var walk = Vector2d.Zero;
        bool strike = false, parry = false, dash = false;

        // 1. Check imminent incoming orb -> parry it back into the nearest enemy!
        if (habit != StaffHabit.NoParry)
        {
            var incomingOrb = f.Orbs.FirstOrDefault(o => !o.Reflected && o.Position.Distance(f.Hunter) < 2.6 && (f.Hunter - o.Position).Dot(o.Velocity) > 0);
            if (incomingOrb != null)
            {
                var target = alive.OrderBy(e => e.Position.DistanceSquared(incomingOrb.Position)).First();
                aim = target.Position;
                parry = true;
                return last = new StaffInput(Vector2d.Zero, aim, false, parry, false);
            }

            // 2. Check imminent Charger rush or Warden sweep -> parry!
            foreach (var e in alive)
            {
                if (e.Kind == StaffEnemyKind.Charger && e.State == StaffEnemyState.Attack && e.Position.Distance(f.Hunter) < 2.6 && (f.Hunter - e.Position).Dot(e.AttackDir) > 0)
                {
                    var other = alive.FirstOrDefault(o => o.Id != e.Id);
                    aim = other != null ? other.Position : e.Position + e.AttackDir.Perp * 4;
                    parry = true;
                    return last = new StaffInput(Vector2d.Zero, aim, false, parry, false);
                }
                if (e.Kind == StaffEnemyKind.Warden && (e.InParryFlashWindow || e.State == StaffEnemyState.Attack) && e.Position.Distance(f.Hunter) <= StaffFight.WardenSweepReach + 0.5)
                {
                    aim = e.Position;
                    parry = true;
                    return last = new StaffInput(Vector2d.Zero, aim, false, parry, false);
                }
            }
        }
        else
        {
            // NoParry bot dashes out of danger instead
            var dangerOrb = f.Orbs.FirstOrDefault(o => !o.Reflected && o.Position.Distance(f.Hunter) < 2.2);
            var dangerEnemy = alive.FirstOrDefault(e => e.State == StaffEnemyState.Attack && e.Position.Distance(f.Hunter) < 3.2);
            if ((dangerOrb != null || dangerEnemy != null) && f.DashRest <= 0)
            {
                var from = dangerOrb?.Position ?? dangerEnemy!.Position;
                var side = (f.Hunter - from).Normalized.Perp;
                return last = new StaffInput(side, nearest.Position, false, false, true);
            }
        }

        // 3. When holding Charge, line up behind an enemy and LAUNCH them straight into another enemy (or a pillar)!
        if (f.Charge > 0)
        {
            var victim = alive.OrderBy(e => e.Position.DistanceSquared(f.Hunter)).First();
            var second = alive.Where(o => o.Id != victim.Id).OrderBy(o => o.Position.DistanceSquared(victim.Position)).FirstOrDefault();
            Vector2d targetPoint = second?.Position ?? NearestPillarOrWall(f, victim.Position);
            var launchDir = (targetPoint - victim.Position).Length > 1e-4 ? (targetPoint - victim.Position).Normalized : (victim.Position - f.Hunter).Normalized;
            var standSpot = victim.Position - launchDir * 1.45;

            if (f.Hunter.Distance(victim.Position) <= StaffFight.ChargedReach + 0.4)
            {
                aim = victim.Position + launchDir * 3.0;
                strike = true;
                return last = new StaffInput(launchDir, aim, strike, false, false);
            }
            var toStand = standSpot - f.Hunter;
            walk = toStand.Length > 0.2 ? toStand.Normalized : launchDir;
            if (toStand.Length > 3.0 && f.DashRest <= 0 && rng.NextDouble() < 0.35)
                dash = true;
            return last = new StaffInput(walk, victim.Position, false, false, dash);
        }

        // 4. Uncharged: stay agile near enemies to bait parries and land snappy staff strikes
        var toNear = nearest.Position - f.Hunter;
        double dNear = toNear.Length;
        var dirNear = dNear > 1e-6 ? toNear / dNear : new Vector2d(1, 0);
        if (dNear <= StaffFight.LightReach + nearest.Radius * 0.6 && nearest.State is StaffEnemyState.Staggered or StaffEnemyState.Recover or StaffEnemyState.Approach)
        {
            strike = true;
            walk = dirNear * 0.4;
        }
        else
        {
            walk = dNear > 2.2 ? dirNear : dirNear.Perp * (rng.NextDouble() < 0.5 ? 1 : -1);
            if (dNear > 4.8 && f.DashRest <= 0 && rng.NextDouble() < 0.25) dash = true;
        }
        return last = new StaffInput(walk, aim, strike, false, dash);
    }

    private static Vector2d NearestPillarOrWall(StaffFight f, Vector2d from)
    {
        var best = f.Pillars[0].At;
        double bestD = from.DistanceSquared(best);
        for (int i = 1; i < f.Pillars.Count; i++)
        {
            double d = from.DistanceSquared(f.Pillars[i].At);
            if (d < bestD) { bestD = d; best = f.Pillars[i].At; }
        }
        return best;
    }
}
