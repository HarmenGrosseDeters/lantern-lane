namespace LanternLane.Vigil.Core.Clash;

/// <summary>What the eyes of the guard get: how the hunter stood and moved. No key is in it, and it is old when he gets it.</summary>
public readonly record struct Seen(double X, int Side, double Speed, Act Act, double Time, int Step);

/// <summary>What became of his last blow, or of one against him. He feels that himself, at once.</summary>
public enum Outcome { None, Hit, Held, Parried, Slipped, Missed, Struck, Guarded }

/// <summary>What he knows about himself.</summary>
public readonly record struct Own(double X, int Side, Act Act, double Time, bool Free, bool Link, Outcome Outcome, double Hp, bool Angry, double Wall, double Shaken);

public readonly record struct Order(int Side, double Walk = 0, Blow? Blow = null, double Reach = 1, bool Guard = false, bool Hop = false, bool Tired = false);

/// <summary>What the hunter does again and again.</summary>
public enum Custom { Parries, Guards, GoesBack, GoesThrough, Greedy }

/// <summary>
/// The guard's head. It gets only what he sees, a quarter of a second late, and what he feels; so he cannot answer a key. He guards by expectation,
/// remembers what the hunter likes to do, and now and then is wrong.
/// </summary>
public sealed class Mind(uint seed)
{
    /// <summary>Steps between what happens and what he knows: a quarter of a second.</summary>
    public const int Late = 15;

    private readonly Random dice = new((int)seed);
    private readonly double[] customs = new double[5];
    private readonly bool[] known = new bool[5];
    // he looks at the hunter for a while before his first blow
    private double wait = 2.6, rest, guard, drift, wanted = 2.2, breath;
    private int left, vigour = 3, held, patience = 2;
    private Act sawAct;
    private double sawTime;
    private bool resting, angry, covered, extra;
    private int struck;
    private double sinceStruck, judge, sinceDash = 9, sinceHop = 9;
    private Blow? lastBlow;

    public bool JustLearned { get; private set; }
    /// <summary>The habit that crossed the recognition threshold during the last step, if any.</summary>
    public Custom? LearnedHabit { get; private set; }
    /// <summary>The strongest currently known player habit, if any.</summary>
    public Custom? TopHabit
    {
        get
        {
            int best = -1;
            double most = 0.55;
            for (int i = 0; i < customs.Length; i++)
                if (customs[i] > most) (most, best) = (customs[i], i);
            return best < 0 ? null : (Custom)best;
        }
    }
    /// <summary>He has another blow in mind after this one.</summary>
    public bool GoesOn => left > 0;
    public double Of(Custom c) => customs[(int)c];

    private bool Chance(double p) => dice.NextDouble() < p;
    private double Between(double a, double b) => a + dice.NextDouble() * (b - a);

    /// <summary>Whatever he was about to do is over.</summary>
    public void Forget() => (left, guard, rest, resting) = (0, 0, 0.25, true);

    private void Notice(Custom c, double much = 0.24)
    {
        for (int i = 0; i < customs.Length; i++) customs[i] *= 0.90;
        ref double v = ref customs[(int)c];
        v += (1 - v) * much;
        if (v > 0.55 && !known[(int)c]) (known[(int)c], JustLearned, LearnedHabit) = (true, true, c);
        for (int i = 0; i < customs.Length; i++) if (customs[i] < 0.35) known[i] = false;
    }

    public Order Next(in Seen seen, in Own own)
    {
        const double dt = Fighter.Dt;
        (JustLearned, LearnedHabit) = (false, null);
        // where the hunter will be by now, as everybody would guess it
        double at = seen.X + seen.Speed * 0.14, apart = Math.Abs(at - own.X);
        int side = at > own.X ? 1 : -1;
        bool fresh = seen.Act != sawAct || seen.Time < sawTime;
        (sawAct, sawTime) = (seen.Act, seen.Time);
        if (own.Angry && !angry) (angry, vigour, wait) = (true, 5, 0.2);

        switch (own.Outcome)
        {
            case Outcome.Parried: Notice(Custom.Parries); break;
            case Outcome.Held: Notice(Custom.Guards); break;
            // how the hunter got away he only sees a little later
            case Outcome.Slipped or Outcome.Missed: judge = 0.28; break;
            case Outcome.Guarded:
                held++;
                guard = Math.Max(guard, 0.35);
                break;
            case Outcome.Struck:
                (left, guard) = (own.Act == Act.Strike ? left : 0, 0);
                struck = sinceStruck < 1 ? struck + 1 : 1;
                sinceStruck = 0;
                break;
        }
        sinceDash = seen.Act == Act.Dash ? 0 : sinceDash + dt;
        sinceHop = seen.Act == Act.Hop ? 0 : sinceHop + dt;
        if (judge > 0 && (judge -= dt) <= 0)
        {
            if (sinceDash < 0.6) Notice(Custom.GoesThrough);
            else if (sinceHop < 0.6 || apart > 2.4) Notice(Custom.GoesBack);
        }
        wait -= dt;
        guard -= dt;
        rest -= dt;
        breath -= dt;
        drift -= dt;
        sinceStruck += dt;

        if (fresh && seen.Act == Act.Strike && own.Act is Act.Strike && own.Time > 0.6) Notice(Custom.Greedy, 0.18);

        // in a string: is there another one, and which?
        if (own.Link && left > 0)
        {
            bool behind = side != own.Side;
            if (behind ? apart < 2.4 && Chance(0.5 + 0.4 * Of(Custom.GoesThrough)) : apart < 2.75)
            {
                left--;
                return Go(behind ? GuardMoves.Round : Follow(apart), side, apart);
            }
            left = 0;
        }
        // who always gets away in the same manner meets one blow more than the string had
        else if (own.Link && !extra)
        {
            extra = true;
            if (side != own.Side && apart < 2.4)
            {
                // round with the blade, or out of the way before the hunter can use his back
                if (Chance(0.75 * Of(Custom.GoesThrough))) return Go(GuardMoves.Round, side, apart);
                if (own.Wall > 1.6 && Chance(1.7 * Of(Custom.GoesThrough))) { lastBlow = null; (resting, rest) = (true, Between(0.05, 0.25)); return new Order(side, Hop: true); }
            }
            if (side == own.Side && apart is > 1.6 and < 3.4 && Chance(0.9 * Of(Custom.GoesBack))) return Go(GuardMoves.Thrust, side, apart);
        }
        if (!own.Free) return new Order(side);
        // what was thrown back goes on, if he still wants to
        if (own.Act == Act.Turned && left > 0)
        {
            left--;
            if (apart < 2.6) return Go(side != own.Side ? GuardMoves.Round : Follow(apart), side, apart);
            left = 0;
        }
        if (lastBlow is not null)
        {
            // the string is over
            lastBlow = null;
            left = 0;
            vigour--;
            resting = true;
            if (vigour <= 0) (breath, rest, vigour) = (Between(1.0, 1.5), 0, angry ? 5 : 3 + dice.Next(2));
            else rest = Between(0.20, 0.60) * (angry ? 0.65 : 1);
            if (Chance(0.35 * Of(Custom.Greedy) + 0.12)) (guard, patience, held) = (Between(0.45, 0.9), 1, 0);
            else if (Chance(0.25)) return new Order(side, Hop: own.Wall > 2);
        }

        // two blows have reached him: he does not stand there for the third
        if (struck >= 2 && sinceStruck < 0.6 && breath <= 0)
        {
            struck = 0;
            if (own.Wall > 2 && Chance(0.4)) return new Order(side, Hop: true);
            if (Chance(0.5)) return Go(GuardMoves.Cut, side, apart);
            (guard, patience, held) = (Between(0.5, 0.9), 1 + dice.Next(2), 0);
        }

        // what he sees the hunter begin: a guess each time, never a certainty
        if (fresh && breath <= 0)
        {
            if (seen.Act == Act.Heal && apart < 4.6 && Chance(0.75)) return Go(apart > 2.6 ? GuardMoves.Leap : GuardMoves.Thrust, side, apart);
            if (seen.Act == Act.Charge && apart < 2.8)
            {
                if (own.Wall > 1.5 && Chance(0.45)) return new Order(side, Hop: true);
                if (Chance(0.3)) return Go(GuardMoves.Thrust, side, apart);
            }
            if (seen.Act == Act.Strike && apart < 2.4 && guard <= 0 && Chance(0.34 + 0.40 * Of(Custom.Greedy))) (guard, patience, held) = (Between(0.5, 0.9), 1 + dice.Next(3), 0);
            if (seen.Act == Act.Dash && apart < 2.2 && seen.Time < 0.1 && Chance(0.25 + 0.5 * Of(Custom.GoesThrough))) return Go(GuardMoves.Round, side, apart);
        }

        if (guard > 0)
        {
            // he has held enough: now it is his turn
            if (held >= patience) { (guard, held) = (0, 0); return Go(Chance(0.7) ? GuardMoves.Cut : GuardMoves.Ram, side, apart); }
            return new Order(side, apart > 2.4 ? side * 0.5 : 0, Guard: true);
        }
        if (breath > 0) return new Order(side, apart < 1.5 ? -side : 0, Tired: true);
        if (resting)
        {
            if (rest > 0) return new Order(side, apart < 2.1 && own.Wall > 1 ? -side * 0.8 : 0, Guard: covered);
            resting = false;
            wait = Between(0.10, 0.55) * (angry ? 0.7 : 1);
        }

        // on his feet, looking for the right distance
        // near the hunter his sword is mostly before him, because the first strike is too fast to be answered
        if (drift <= 0) (drift, wanted, covered) = (Between(0.4, 1.0), Between(1.7, 2.9), Chance(0.66 + 0.3 * Of(Custom.Greedy)));
        if (held >= patience) { (held, patience) = (0, 1 + dice.Next(3)); return Go(Chance(0.75) ? GuardMoves.Cut : GuardMoves.Ram, side, apart); }
        if (wait <= 0)
        {
            if (Choose(apart) is { } blow)
            {
                left = blow.Link < 90 ? (Chance(0.62) ? 1 : 0) + (Chance(angry ? 0.55 : 0.30) ? 1 : 0) : 0;
                return Go(blow, side, apart);
            }
            wait = Between(0.12, 0.4);
        }
        double wrong = apart - (wait < 0.25 ? 1.9 : wanted);
        return new Order(side, Math.Abs(wrong) < 0.18 ? 0 : wrong > 0 ? side : own.Wall < 0.8 ? 0 : -side * 0.8, Guard: covered && apart < 2.7);
    }

    private Order Go(Blow blow, int side, double apart)
    {
        extra = blow == GuardMoves.Round || blow == GuardMoves.Thrust;
        (lastBlow, guard, resting) = (blow, 0, false);
        return new Order(side, 0, blow, apart);
    }

    private Blow Pick(params (Blow Blow, double Much)[] all)
    {
        double sum = all.Sum(a => Math.Max(0, a.Much)), d = dice.NextDouble() * sum;
        foreach (var (blow, much) in all)
            if ((d -= Math.Max(0, much)) <= 0) return blow;
        return all[0].Blow;
    }

    /// <summary>The first blow of a string, by distance and by what the hunter likes to do.</summary>
    private Blow? Choose(double apart)
    {
        double p = Of(Custom.Parries), g = Of(Custom.Guards), b = Of(Custom.GoesBack), t = Of(Custom.GoesThrough);
        if (apart > 5.2) return null;
        if (apart > 3.0)
            return Chance(0.45) ? null : Pick((GuardMoves.Leap, 1.6 + 1.5 * b), (GuardMoves.Ram, 0.9 + 2 * g + p), (GuardMoves.Thrust, apart < 3.5 ? 1.2 + b : 0));
        if (apart > 1.9)
            return Pick((GuardMoves.Cut, 2.6 - p), (GuardMoves.Thrust, 1.6 + 2.5 * b - t), (GuardMoves.Cleave, 0.8 + g), (GuardMoves.Late, 0.5 + 2 * p + t), (GuardMoves.Ram, 0.7 + 2.5 * g + 1.6 * p + b));
        return Pick((GuardMoves.Cut, 3 - p), (GuardMoves.Cleave, 1 + g), (GuardMoves.Late, 0.5 + 2.4 * p + t), (GuardMoves.Ram, 0.4 + 2.0 * g + 1.6 * p), (GuardMoves.Thrust, 0.5 + 1.5 * b));
    }

    /// <summary>What follows after the first blow. The same beginning does not always end the same way.</summary>
    private Blow Follow(double apart)
    {
        double p = Of(Custom.Parries), g = Of(Custom.Guards), b = Of(Custom.GoesBack);
        if (lastBlow == GuardMoves.Back) return Pick((GuardMoves.Cut, 1), (GuardMoves.Cleave, 1.1), (GuardMoves.Late, 0.4 + 1.6 * p), (GuardMoves.Thrust, 0.5 + 2.4 * b), (GuardMoves.Ram, 1.8 * g));
        return Pick((GuardMoves.Back, 2.4), (GuardMoves.Late, 0.3 + 1.7 * p), (GuardMoves.Thrust, apart > 1.7 ? 0.5 + 2.4 * b : 0.2), (GuardMoves.Ram, 0.2 + 1.6 * g));
    }
}
