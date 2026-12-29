namespace LanternLane.Vigil.Core.Clash;

public enum ClashHabit { Good, Slow, OnlyStrike, OnlyHeavy, OnlyGuard, ParryOnly, HopAndStrike, DashAndStrike, HopDashInTurn, HammerGuard, ThrustOnly, Idle }

/// <summary>
/// Practice players. They measure whether the fight is fair and whether one trick is enough, never whether it is fun.
/// They see the guard as he was some steps ago, and their fingers are not exact.
/// </summary>
public sealed class ClashBot
{
    private readonly record struct Sight(double Apart, int Side, Act Act, double Time, Blow? Blow, bool Ready);

    private readonly ClashHabit habit;
    private readonly Random dice;
    private readonly Queue<Sight> past = new();
    private readonly int late;
    private readonly double slips, shaky;
    private Blow? answered;
    private double seenTime = 99, clock, holdGuard, press = -1, letGo;
    private Act plan;
    private int strikes, hops;
    private bool pressed;
    private double pause;

    public ClashBot(ClashHabit habit, uint seed)
    {
        this.habit = habit;
        dice = new Random((int)seed * 7919 + (int)habit);
        (late, slips, shaky) = habit == ClashHabit.Slow ? (17, 0.24, 0.075) : (13, 0.08, 0.045);
    }

    private double Bell() => (dice.NextDouble() + dice.NextDouble() + dice.NextDouble() - 1.5) / 0.5;

    public ClashKeys Next(ClashFight f)
    {
        clock += Fighter.Dt;
        var g = f.Guard;
        past.Enqueue(new Sight(Math.Abs(g.X - f.Hunter.X), g.X > f.Hunter.X ? 1 : -1, g.Act, g.Time, g.Blow, f.Ready));
        while (past.Count > late) past.Dequeue();
        var s = past.Peek();
        pressed = !pressed;     // a key has to be let go before it counts again
        int side = s.Side;
        double near = s.Apart > 1.75 ? side : 0;

        switch (habit)
        {
            case ClashHabit.Idle: return default;
            case ClashHabit.OnlyStrike: return new ClashKeys(near, Strike: pressed && s.Apart < 2.2);
            case ClashHabit.OnlyHeavy:
            {
                bool down = s.Apart < 3.0 && f.Hunter is not { Act: Act.Charge, Time: > ClashFight.FullCharge } && (f.Hunter.Act != Act.Strike || f.Hunter.Time < 0.12);
                return new ClashKeys(s.Apart > 2.3 ? side : 0, Strike: down);
            }
            case ClashHabit.OnlyGuard: return new ClashKeys(near, Guard: true, Strike: s.Act is Act.Tired or Act.Broken && s.Apart < 2.2 && pressed);
            case ClashHabit.HammerGuard: return new ClashKeys(near, Guard: (int)(clock * 60) % 12 < 6, Strike: s.Act is Act.Thrown or Act.Tired or Act.Broken && s.Apart < 2.2 && pressed);
            case ClashHabit.HopDashInTurn:
                if (clock > pause) { pause = clock + 0.44; hops++; return new ClashKeys(hops % 2 == 0 ? side : -side, Dodge: true); }
                return new ClashKeys(near, Strike: pressed && s.Apart < 2.3 && clock > pause - 0.15);
            case ClashHabit.ThrustOnly:
                if (f.Hunter.Act == Act.Dash) return new ClashKeys(side, Strike: pressed);
                return new ClashKeys(side, Dodge: pressed && s.Apart < 3.4);
        }

        // his blow, as it was seen: when will it land, and what helps?
        if (s.Act == Act.Strike && s.Blow is { } b && (answered != b || s.Time < seenTime))
        {
            answered = b;
            double lands = b.Clip.Active.From + 0.03 - s.Time - late * Fighter.Dt;
            if (habit is ClashHabit.HopAndStrike) (plan, press) = (Act.Hop, clock + lands - 0.12 + Bell() * shaky);
            else if (habit is ClashHabit.DashAndStrike) (plan, press) = (Act.Dash, clock + lands - 0.12 + Bell() * shaky);
            else if (dice.NextDouble() < slips) (plan, press) = (Act.Stand, -1);
            else
            {
                double r = dice.NextDouble();
                plan = b.Rams ? habit == ClashHabit.ParryOnly ? Act.Guard : r < 0.8 ? Act.Dash : Act.Hop
                    : habit == ClashHabit.ParryOnly || r < 0.60 ? Act.Guard : r < 0.85 ? Act.Dash : Act.Hop;
                press = clock + lands - (plan == Act.Guard ? 0.09 : 0.11) + Bell() * shaky;
            }
            strikes = 0;
        }
        seenTime = s.Act == Act.Strike ? s.Time : 99;
        if (s.Act != Act.Strike) answered = null;

        if (press > 0 && clock >= press)
        {
            press = -1;
            if (plan == Act.Guard) { holdGuard = clock + 0.22; return new ClashKeys(0, Guard: true); }
            if (plan is Act.Dash or Act.Hop) return new ClashKeys(plan == Act.Dash ? side : -side, Dodge: true);
        }
        if (clock < holdGuard) return new ClashKeys(0, Guard: true);
        bool danger = press > 0 && press - clock < 0.35;
        if (f.Hunter.Hp < 50 && f.GulpsLeft > 0 && !danger && (s.Apart > 2.8 || s.Act is Act.Tired or Act.Broken && s.Apart > 1.2) && habit is ClashHabit.Good or ClashHabit.Slow && f.Hunter.Hp < 50 && !danger) return new ClashKeys(Heal: pressed);
        if (danger) return new ClashKeys(0);

        // a chance: he is open, or he stands there
        bool open = s.Ready || s.Act is Act.Thrown or Act.Tired or Act.Hurt or Act.Broken or Act.Pierced || s.Act == Act.Strike && s.Blow is { } w && s.Time > w.Clip.Active.To + 0.05;
        if (letGo > clock) return new ClashKeys(0, Strike: true);
        if (s.Apart < 2.25 && (open || clock > pause))
        {
            if (!pressed || f.Hunter.Act == Act.Strike && f.Hunter.Time < 0.2) return new ClashKeys(near);
            if (!open && ++strikes >= 2) { pause = clock + 0.5 + dice.NextDouble() * 0.8; strikes = 0; }
            if (s.Act == Act.Tired && dice.NextDouble() < 0.3) letGo = clock + 0.5;
            return new ClashKeys(near, Strike: true);
        }
        return new ClashKeys(open || clock > pause ? near : s.Apart < 2.2 ? -side * 0.6 : 0);
    }

    /// <summary>One whole fight.</summary>
    public static (bool Won, double Time, double Hp) Play(ClashHabit habit, uint seed, double most = 240, WeaponKind weapon = WeaponKind.Sabre)
    {
        var f = new ClashFight(seed, weapon: weapon);
        var bot = new ClashBot(habit, seed);
        while (!f.Over && f.Clock < most) f.Pass(bot.Next(f));
        return (f.Won, f.Clock, f.Hunter.Hp);
    }
}
