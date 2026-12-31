using g3;

namespace LanternLane.Vigil.Core.Volley;

public enum VolleyHabit { Good, Slow, OnlyStrike, OnlyParry, ParryAndStrike, VaultAndStrike, RunAndStrike, LaunchBlind }

/// <summary>
/// Practice players. They measure whether a fight is fair and whether one trick is enough, never whether it is fun.
/// They see the fight as it was some steps ago, like people do.
/// </summary>
public sealed class VolleyBot
{
    private readonly VolleyHabit habit;
    private readonly Random dice;
    private readonly Queue<Seen> past = new();
    private readonly int late;
    private readonly double slips;
    private readonly List<(double At, bool Vault)> plans = new();
    private readonly Dictionary<int, double> answered = new();
    private bool pressed;

    private readonly record struct Threat(int Id, VolleyKind Kind, double Lands, double X);
    private readonly record struct Seen(double Clock, List<Threat> Threats);

    public VolleyBot(VolleyHabit habit, uint seed)
    {
        this.habit = habit;
        dice = new Random((int)seed * 7919 + (int)habit);
        (late, slips) = habit == VolleyHabit.Slow ? (17, 0.26) : (12, 0.09);
    }

    public VolleyInput Next(VolleyFight f)
    {
        past.Enqueue(new Seen(f.Clock, f.Enemies.Where(e => e.Alive && e.LandsAt >= 0).Select(e => new Threat(e.Id, e.Kind, e.LandsAt, e.At.x)).ToList()));
        while (past.Count > late) past.Dequeue();
        var seen = past.Peek();
        pressed = !pressed;     // a key has to be let go before it counts again

        var alive = f.Enemies.Where(e => e.Alive && e.State != VolleyState.Enter).ToList();
        var near = alive.OrderBy(e => Math.Abs(e.At.x - f.Hunter.x)).FirstOrDefault();
        var aim = near?.Middle ?? f.Chest + new Vector2d(f.Side, 0);
        double walk = near is null ? Math.Sign(VolleyFight.Width / 2 - f.Hunter.x) * 0.5 : Math.Abs(near.At.x - f.Hunter.x) > 1.7 ? Math.Sign(near.At.x - f.Hunter.x) : 0;
        bool inReach = near is not null && Math.Abs(near.At.x - f.Hunter.x) < 1.9 && f.Enemies.Count > 0;

        switch (habit)
        {
            case VolleyHabit.OnlyStrike: return new VolleyInput(walk, aim, pressed && inReach, false, false);
            case VolleyHabit.OnlyParry: return new VolleyInput(0, aim, false, pressed, false);
            case VolleyHabit.ParryAndStrike: return new VolleyInput(walk, aim, pressed && f.Charge > 0 && inReach, pressed && f.Charge == 0, false);
            case VolleyHabit.VaultAndStrike: return new VolleyInput(walk == 0 ? f.Side : walk, aim, pressed && inReach, false, pressed);
            case VolleyHabit.RunAndStrike:
                double run = (int)(f.Clock / 2.2) % 2 == 0 ? 1 : -1;
                return new VolleyInput(run, aim, pressed && inReach, false, false);
        }

        // answer to a blow that was seen: parry, or now and then over it
        foreach (var t in seen.Threats)
        {
            if (answered.TryGetValue(t.Id, out double before) && t.Lands < before + 0.3) continue;
            if (t.Kind != VolleyKind.Bearer && Math.Abs(t.X - f.Hunter.x) > 5) continue;
            answered[t.Id] = t.Lands;
            double off = (dice.NextDouble() + dice.NextDouble() - 1) * (habit == VolleyHabit.Slow ? 0.20 : 0.11);
            if (dice.NextDouble() < slips) continue;    // not noticed
            bool over = t.Kind == VolleyKind.Guard && dice.NextDouble() < 0.25;
            plans.Add((t.Lands + off - (over ? 0.30 : 0.13), over));
        }
        plans.Sort();
        if (plans.Count > 0 && f.Clock >= plans[0].At)
        {
            bool vault = plans[0].Vault;
            plans.RemoveAt(0);
            pressed = false;
            return new VolleyInput(vault ? f.Side : 0, aim, false, !vault, vault);
        }
        bool busy = plans.Count > 0 && plans[0].At - f.Clock < 0.16;
        if (busy) return new VolleyInput(0, aim, false, false, false);

        if (near is null) return new VolleyInput(walk, aim, false, false, false);
        // whoever runs into a leap meets it earlier than it was planned, so it is better to wait for it
        if (plans.Exists(p => p.At - f.Clock < 0.45)) walk = 0;
        if (f.Charge > 0 && habit != VolleyHabit.LaunchBlind && inReach)
        {
            // throw the near one at somebody, if anybody is on that side
            int side = near.At.x >= f.Hunter.x ? 1 : -1;
            var other = alive.Where(e => e != near && (e.At.x - near.At.x) * side > 0.4).OrderBy(e => Math.Abs(e.At.x - near.At.x)).FirstOrDefault();
            double far = other is null ? 3 : Math.Abs(other.At.x - near.At.x);
            double up = Math.Clamp(far * 0.055, 0.12, 0.6);
            var point = f.Chest + new Vector2d(side * Math.Cos(up), Math.Sin(up)) * 3;
            // with nobody behind it is better to wait a little, but not for ever
            bool now = other is not null || f.Charge == VolleyFight.MaxCharge || alive.Count == 1 || dice.NextDouble() < 0.02;
            return new VolleyInput(0, point, pressed && now, false, false);
        }
        return new VolleyInput(walk, aim, pressed && inReach, false, false);
    }
}
