using g3;

namespace LanternLane.Vigil.Core.Dance;

public enum DanceBotKind { Dancer, Slow, Idle, MashStrike, OnlyDuck, OnlyHop, OnlyGuard, OnlyShove }

/// <summary>
/// Practice bots for verifying 3D Sword Dance geometry, fairness, and --demo / --smoke runs.
/// Sees the Guard's blow plane with human-like reaction delay.
/// </summary>
public sealed class DanceBot
{
    private readonly record struct Sight(DanceState State, DanceBlow Blow, double Timer, double Apart, Vector2d To, bool CanFinish);

    private readonly DanceBotKind kind;
    private readonly Queue<Sight> past = new();
    private readonly int reaction;
    private readonly double mistakes;
    private uint rng;
    private DanceBlow seenBlow;
    private double seenTimer = 99;
    private double evadeDelay = -1, guardHold;
    private Vector2d plannedMove;
    private bool plannedGuard, plannedKick, struckLast;
    private int slipDir = 1;

    public DanceBot(DanceBotKind kind, uint seed)
    {
        this.kind = kind;
        rng = Math.Max(1, seed * 7919u + (uint)kind * 131u + 17u);
        (reaction, mistakes) = kind == DanceBotKind.Slow ? (17, 0.25) : (10, 0.06);
    }

    private double Next()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return rng / 4294967296.0;
    }

    public DanceInput Act(DanceFight f)
    {
        var g = f.Guard;
        var toVec = g.Position - f.Hunter.Position;
        double apart = toVec.Length;
        var to = apart > 1e-6 ? toVec / apart : new Vector2d(0, 1);
        var right = new Vector2d(to.y, -to.x);
        double look = Math.Atan2(to.y, to.x);

        past.Enqueue(new(g.State, g.Blow, g.Timer, apart, to, f.CanFinish));
        while (past.Count > reaction) past.Dequeue();
        var s = past.Peek();

        switch (kind)
        {
            case DanceBotKind.Idle:
                return new(Vector2d.Zero, look);
            case DanceBotKind.MashStrike:
                struckLast = !struckLast;
                return new(apart > 1.55 ? to : Vector2d.Zero, look, Strike: struckLast && apart < 2.2);
            case DanceBotKind.OnlyShove:
                struckLast = !struckLast;
                return new(apart > 1.35 ? to : Vector2d.Zero, look, Shove: struckLast && apart < 2.0);
            case DanceBotKind.OnlyGuard:
                return new(apart > 1.65 ? to : Vector2d.Zero, look, Guard: true, Strike: s.State == DanceState.Staggered && s.Apart < 2.2);
            case DanceBotKind.OnlyDuck:
            case DanceBotKind.OnlyHop:
            {
                bool trigger = s.State == DanceState.Windup && (s.Blow != seenBlow || s.Timer < seenTimer);
                seenBlow = s.State == DanceState.Windup ? s.Blow : DanceBlow.None;
                seenTimer = s.Timer;
                if (trigger) evadeDelay = Math.Max(0.05, DanceMoves.Of(s.Blow).Windup - s.Timer - reaction * DanceFight.Dt - 0.14);
                bool evade = false;
                if (evadeDelay >= 0 && (evadeDelay -= DanceFight.Dt) <= 0) { evade = true; evadeDelay = -1; }
                var dir = kind == DanceBotKind.OnlyHop ? to : -to;
                struckLast = !struckLast;
                bool poke = !evade && s.State is DanceState.Ready or DanceState.Recovery or DanceState.Staggered && s.Apart < 2.1 && struckLast;
                return new(evade ? dir : apart > 1.65 ? to : Vector2d.Zero, look, Strike: poke, Evade: evade);
            }
        }

        // Dancer & Slow: read the geometric plane of each incoming blow
        if (s.State == DanceState.Windup && s.Blow != DanceBlow.None && (s.Blow != seenBlow || s.Timer < seenTimer))
        {
            var data = DanceMoves.Of(s.Blow);
            double untilHit = data.Windup * (f.PhaseTwo ? 0.90 : 1.0) - s.Timer - reaction * DanceFight.Dt;
            plannedGuard = false;
            plannedKick = false;
            if (Next() < mistakes)
            {
                // Wrong plane!
                plannedMove = -to;
                evadeDelay = Math.Max(0.01, untilHit - 0.10);
            }
            else if (s.Blow == DanceBlow.HighSweep || s.Blow == DanceBlow.HighBackhand)
            {
                if (Next() < 0.25) { plannedGuard = true; evadeDelay = Math.Max(0.01, untilHit - 0.08); }
                else { plannedMove = -to; plannedKick = kind == DanceBotKind.Dancer && Next() < 0.40; evadeDelay = Math.Max(0.01, untilHit - 0.10); }
            }
            else if (s.Blow == DanceBlow.LowSweep)
            {
                if (Next() < 0.20) { plannedGuard = true; evadeDelay = Math.Max(0.01, untilHit - 0.08); }
                else { plannedMove = to; plannedKick = kind == DanceBotKind.Dancer && Next() < 0.40; evadeDelay = Math.Max(0.01, untilHit - 0.12); }
            }
            else if (s.Blow == DanceBlow.Thrust || s.Blow == DanceBlow.OverheadChop)
            {
                if (Next() < 0.30) { plannedGuard = true; evadeDelay = Math.Max(0.01, untilHit - 0.08); }
                else { slipDir = -slipDir; plannedMove = right * slipDir; plannedKick = kind == DanceBotKind.Dancer && Next() < 0.45; evadeDelay = Math.Max(0.01, untilHit - 0.10); }
            }
        }
        seenBlow = s.State == DanceState.Windup ? s.Blow : DanceBlow.None;
        seenTimer = s.Timer;

        if (guardHold > 0)
        {
            guardHold -= DanceFight.Dt;
            return new(Vector2d.Zero, look, Guard: true);
        }
        if (evadeDelay >= 0 && (evadeDelay -= DanceFight.Dt) <= 0)
        {
            evadeDelay = -1;
            if (plannedGuard) { guardHold = 0.20; return new(Vector2d.Zero, look, Guard: true); }
            return new(plannedMove, look, Evade: true);
        }
        if (plannedKick && f.Hunter.State == DanceState.Evade)
        {
            plannedKick = false;
            return new(plannedMove, look, Shove: true);
        }

        // Punish openings aggressively with FlowCounter / Finisher
        if (f.CanFinish) return new(to, look, Strike: true);
        if (f.CounterWindow > 0 && apart < 2.25) return new(to, look, Strike: true);

        bool open = s.State is DanceState.Recovery or DanceState.Staggered or DanceState.Reel
            || s.State == DanceState.Ready && evadeDelay < 0 && apart < 2.0;
        struckLast = !struckLast;
        if (open && evadeDelay < 0 && apart < 2.05 && struckLast && f.Hunter.State != DanceState.Windup)
            return new(to * 0.5, look, Strike: true);

        return new(apart > 1.65 ? to : apart < 1.25 ? -to * 0.4 : right * (0.35 * slipDir), look);
    }

    public static DanceFight Play(uint seed, DanceBotKind kind, double limit = 90)
    {
        var f = new DanceFight(seed);
        var bot = new DanceBot(kind, seed);
        while (!f.Over && f.Time < limit) f.Step(bot.Act(f));
        return f;
    }
}
