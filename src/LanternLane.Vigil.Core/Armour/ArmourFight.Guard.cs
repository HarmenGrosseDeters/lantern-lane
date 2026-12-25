using g3;
using LanternLane.Vigil.Core.Exact;

namespace LanternLane.Vigil.Core.Armour;

/// <summary>
/// The guard. His blows always look and last the same. What he has learned changes only where he puts them, whether he covers his eyes and which place he holds
/// the sword before.
/// </summary>
public sealed partial class ArmourFight
{
    /// <summary>From here his blows reach, with the long sword and with the fist.</summary>
    public const double Reach = 2.05, FistReach = 1.45;
    private const double Lock = 0.14, InsightTime = 0.80;
    /// <summary>Seconds until he may begin the next blow.</summary>
    private double rest;
    private double lunge;
    private SwiftBlow last, follows;

    private bool Lame => Plates[(int)Plate.LegL].Dark || Plates[(int)Plate.LegR].Dark;
    /// <summary>He keeps the light out of his eyes: the free arm before them, or, when it can no longer be lifted, the head bowed.</summary>
    public bool Shields => Habits.Expects == SwiftHabit.Glare && Guard.State is SwiftState.Ready or SwiftState.Windup;
    /// <summary>The sword before the place that was struck again and again. It is not there while he strikes himself.</summary>
    public bool Covers(Plate place) => Armed && Habits.Expects == SwiftHabit.Place && Habits.Place == place && (Guard.State == SwiftState.Ready || Guard.State == SwiftState.Recovery && Guard.Timer > 0.20);

    private Pose Stance()
    {
        var rested = Habits.Expects == SwiftHabit.Place && Armed ? SwiftMoves.Cover(Habits.Place) : SwiftMoves.GuardRest;
        // he waits with the shoulder turned to the side the hunter always takes
        return Habits.Expects switch
        {
            SwiftHabit.Left => rested with { Twist = -0.65, Lean = rested.Lean + 0.05 }, SwiftHabit.Right => rested with { Twist = 0.65, Lean = rested.Lean + 0.05 },
            SwiftHabit.Back => rested with { Lean = 0.16, Crouch = 0.18, FootL = 0.34, FootR = -0.24 }, _ => rested
        };
    }

    private Vector3d GuardHand(in Pose pose)
    {
        if (Plates[(int)Plate.ArmL].Dark) return new(-0.27, 0.05, 0.66);
        if (Shields) return new(-0.03, 0.30, 1.43);
        if (!Armed) return Guard.State is SwiftState.Strike or SwiftState.Windup ? new(-0.26, 0.16, 1.08) : new(-0.14, 0.34, 1.10);
        return Guard.State is SwiftState.Reel or SwiftState.Down ? new(-0.34, 0.20, 0.74) : pose.Hand - pose.Blade * 0.13;
    }

    private void GuardActs()
    {
        var f = Guard;
        f.Timer += Dt;
        rest -= Dt;
        var to = Hunter.Position - f.Position;
        double apart = to.Length, reach = Armed ? Reach : FistReach;
        var want = Vector2d.Zero;
        switch (f.State)
        {
            case SwiftState.Down: f.Velocity *= 0.9; return;
            case SwiftState.Reel:
                if (f.Timer >= f.ReelFor - 1e-9) Enter(f, SwiftState.Ready);
                break;
            case SwiftState.Insight:
                f.Heading = Turned(f.Heading, AngleOf(to), 4 * Dt);
                if (f.Timer >= InsightTime - 1e-9) Enter(f, SwiftState.Ready);
                break;
            case SwiftState.Ready:
                if (Habits.Forgets()) Tell(SwiftEventKind.Forgot, 1, f.Body.Bones[(int)Part.Head].Head);
                if (Habits.New is { Habit: SwiftHabit.Place } && !Armed) Habits.Drop();
                if (Habits.New != null && !Lost)
                {
                    Habits.Take();
                    Enter(f, SwiftState.Insight);
                    Tell(SwiftEventKind.Learned, 1, f.Body.Bones[(int)Part.Head].Head, amount: (int)Habits.Expects);
                    break;
                }
                var goal = Room.Towards(f.Position, Hunter.Position, GuardRadius + 0.1);
                var way = goal - f.Position;
                f.Heading = Turned(f.Heading, AngleOf(goal == Hunter.Position ? to : way), 3.4 * Dt);
                if (Lost) break;
                bool clear = goal == Hunter.Position && Math.Abs(Math.IEEERemainder(AngleOf(to) - f.Heading, Math.PI * 2)) < 0.45;
                if (rest <= 0 && clear && (apart < reach + 0.15 || apart < reach + 1.25 && Next() < 0.035)) { Begin(Choose(apart, reach)); break; }
                double pace = (apart > 4.5 ? 2.7 : 1.9) * (Lame ? 0.55 : 1);
                if (goal != Hunter.Position || apart > reach - 0.10) want = way.Normalized * pace;
                else if (apart < 1.15) want = to.Normalized * (-0.8 * pace);
                break;
            case SwiftState.Windup:
                if (f.Timer < f.Data!.Windup - Lock) f.Heading = Turned(f.Heading, AngleOf(Aim() - f.Position), 3.6 * Dt);
                if (f.Timer >= f.Data.Windup - Lock) want = f.Facing * (Hunter.Position.Distance(f.Position) > 1.12 || lunge < 0 ? lunge / (Lock + f.Data.Strike) : 0);
                if (f.Timer < f.Data.Windup - 1e-9) break;
                (f.State, f.Timer, f.From) = (SwiftState.Strike, 0, f.Pose);
                f.Nearest = double.MaxValue;
                Tell(SwiftEventKind.Swing, 1, f.Body.BladeTip, amount: (int)f.Blow);
                break;
            case SwiftState.Strike:
                want = f.Facing * (Hunter.Position.Distance(f.Position) > 1.12 || lunge < 0 ? lunge / (Lock + f.Data!.Strike) : 0);
                if (f.Timer < f.Data!.Strike + Dt - 1e-9) break;
                Habits.Answered(answer);
                (f.State, f.Timer, f.From) = (SwiftState.Recovery, 0, f.Pose);
                break;
            case SwiftState.Recovery:
                // the two cuts across sometimes come one after the other; the second shows itself as long as ever
                if (follows != SwiftBlow.None && f.Timer > 0.12 && !Lost) { Begin(follows); break; }
                if (f.Timer < f.Data!.Recovery - 1e-9) break;
                Enter(f, SwiftState.Ready);
                rest = 0.35 + 0.65 * Next();
                break;
        }
        // the lunge is sudden, walking is not
        f.Velocity = f.State is SwiftState.Strike || f.State == SwiftState.Windup && want != Vector2d.Zero ? want : f.Velocity + (want - f.Velocity) * (1 - Math.Exp(-9 * Dt));
    }

    private SwiftBlow Choose(double apart, double reach)
    {
        if (apart > reach + 0.2) return SwiftBlow.Thrust;
        bool both = !Plates[(int)Plate.ArmL].Dark;
        SwiftBlow blow;
        do blow = (SwiftBlow)((int)SwiftBlow.Sweep + (int)(Next() * 4)); while (blow == last || blow == SwiftBlow.Chop && !both);
        return blow;
    }

    private void Begin(SwiftBlow blow)
    {
        bool second = follows != SwiftBlow.None;
        Enter(Guard, SwiftState.Windup);
        (Guard.Blow, Guard.Data, Guard.Spent) = (blow, SwiftMoves.Of(blow), false);
        last = blow;
        follows = !second && blow is SwiftBlow.Sweep or SwiftBlow.Backhand && !second && Next() < 0.35 ? blow == SwiftBlow.Sweep ? SwiftBlow.Backhand : SwiftBlow.Sweep : SwiftBlow.None;
        // he runs after whoever always steps back, and gives way to whoever always slips past him
        lunge = Guard.Data.Lunge * (Lame ? 0.6 : 1) + Habits.Expects switch { SwiftHabit.Back => Lame ? 0.7 : 1.5, SwiftHabit.Through => -1.2, _ => 0 };
        answer = SwiftHabit.None;
        Attacks++;
        Tell(SwiftEventKind.Windup, 1, Guard.Body.BladeTip, amount: (int)blow);
    }

    /// <summary>Where the blow is put: at the hunter, or where they always go.</summary>
    private Vector2d Aim()
    {
        double left = Guard.Data!.Windup - Guard.Timer;
        if (left > 0.42 || Habits.Expects is not (SwiftHabit.Left or SwiftHabit.Right)) return Hunter.Position;
        var g = (Guard.Position - Hunter.Position).Normalized;
        return Hunter.Position + new Vector2d(-g.y, g.x) * (Habits.Expects == SwiftHabit.Left ? 1.35 : -1.70);
    }
}
