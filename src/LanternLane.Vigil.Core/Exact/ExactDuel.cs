using g3;

namespace LanternLane.Vigil.Core.Exact;

/// <summary>What one fighter wants in this step. Blow is a press, the others are held. Walk is 1 towards the other, -1 away.</summary>
public readonly record struct Intent(double Walk = 0, bool Duck = false, GuardKind Guard = GuardKind.None, BlowKind Blow = BlowKind.None);

public enum FighterState { Ready, Windup, Strike, Recovery, Reel, Down }

public enum ExactEventKind { Windup, Swing, Hit, Clash, Down }

/// <summary>Why nothing stopped a blow that landed.</summary>
public enum Opening { None, NoGuard, WrongHeight, Late, OwnBlow, Reeling }

public readonly record struct ExactEvent(ExactEventKind Kind, int Who, Vector3d At, Region Region = Region.Torso, double Damage = 0, Part Part = Part.Chest, Opening Open = Opening.None);

public sealed class Fighter
{
    public double X;
    public readonly int Facing;
    public double Hp = ExactDuel.FullHp;
    public FighterState State;
    public BlowKind Blow;
    public GuardKind Guard;
    public double Timer, ReelFor, Duck, ArmHurt, LegHurt;
    /// <summary>The time at which the guard now held was raised, and at which the blow now struck left the wind-up.</summary>
    internal double GuardSince, StruckSince;
    public bool Spent;
    /// <summary>How much longer than usual this one's blows show themselves before they strike.</summary>
    public double Pace = 1;
    public Pose Pose = Moves.Guard;
    internal Pose From = Moves.Guard;
    internal Pose Before = Moves.Guard;
    public Body Body { get; internal set; } = new();
    internal Body Next = new();

    public Fighter(double x, int facing)
    {
        (X, Facing) = (x, facing);
        Body.Set(Pose, X, facing);
    }
}

/// <summary>
/// A slow duel between two with the same moves, along one line. A blow shows itself for more than half a second, cannot be taken
/// back and leaves the striker open. It counts where the drawn blade meets the drawn body, so height and reach decide: a cut at
/// the neck passes over whoever ducks, a step back saves from a cut but not from a thrust, and a blade in the way stops a blow.
/// The rules advance in fixed steps and depend on nothing else.
/// </summary>
public sealed class ExactDuel
{
    public const double Dt = 1.0 / 60.0, FullHp = 160, Forth = 1.1, Back = 0.95, Closest = 0.95, HalfRoom = 3.2;
    /// <summary>How fast the knees bend and the blade goes into a guard.</summary>
    public const double DuckTime = 0.22, GuardTime = 0.16;
    public const double Lunge = 3.0, HurtFor = 6, ReelHit = 0.45, ReelClash = 0.85;

    public readonly Fighter[] Fighters;
    public readonly List<ExactEvent> Events = new();
    private readonly ExactHits hits = new();
    public double Time { get; private set; }
    public int Sweeps => hits.Sweeps;
    public bool Over => Fighters.Any(f => f.State == FighterState.Down);

    public ExactDuel(double apart = 2.6) => Fighters = new[] { new Fighter(-apart / 2, 1), new Fighter(apart / 2, -1) };

    public double Apart => Fighters[1].X - Fighters[0].X;

    public void Step(Intent first, Intent second)
    {
        Events.Clear();
        if (Over) return;
        Time += Dt;
        var intents = new[] { first, second };
        for (int i = 0; i < 2; i++) Decide(i, intents[i]);
        Walk(intents);
        for (int i = 0; i < 2; i++)
        {
            var f = Fighters[i];
            f.Before = f.Pose;
            f.Pose = PoseOf(f);
            f.Next.Set(f.Pose, f.X, f.Facing);
        }
        Strikes();
        foreach (var f in Fighters) (f.Body, f.Next) = (f.Next, f.Body);
    }

    private void Decide(int i, Intent want)
    {
        var f = Fighters[i];
        f.Timer += Dt;
        f.ArmHurt = Math.Max(0, f.ArmHurt - Dt);
        f.LegHurt = Math.Max(0, f.LegHurt - Dt);
        var data = f.Blow == BlowKind.None ? null : Moves.Of(f.Blow);
        double slower = f.ArmHurt > 0 ? 1.35 : 1;
        switch (f.State)
        {
            case FighterState.Windup when f.Timer >= data!.Windup * slower * f.Pace - 1e-9:
                Enter(f, FighterState.Strike);
                f.StruckSince = Time;
                Events.Add(new(ExactEventKind.Swing, i, f.Body.BladeTip));
                break;
            case FighterState.Strike when f.Timer - Dt >= data!.Strike - 1e-9:
                Enter(f, FighterState.Recovery);
                break;
            case FighterState.Recovery when f.Timer >= data!.Recovery * slower - 1e-9:
            case FighterState.Reel when f.Timer >= f.ReelFor - 1e-9:
                Enter(f, FighterState.Ready);
                f.Blow = BlowKind.None;
                break;
        }
        if (f.State == FighterState.Ready && want.Blow != BlowKind.None)
        {
            f.Blow = want.Blow;
            f.Spent = false;
            f.Guard = GuardKind.None;
            Enter(f, FighterState.Windup);
            Events.Add(new(ExactEventKind.Windup, i, f.Body.BladeTip));
        }
        var guard = f.State == FighterState.Ready ? want.Guard : GuardKind.None;
        if (f.State == FighterState.Ready && guard != f.Guard) { f.Guard = guard; f.From = Upright(f); f.Timer = 0; f.GuardSince = Time; }
        // whoever is in the middle of a blow cannot duck
        bool duck = want.Duck && f.State is FighterState.Ready;
        f.Duck = Math.Clamp(f.Duck + (duck ? Dt : -Dt) / DuckTime, 0, 1);
    }

    private static void Enter(Fighter f, FighterState state)
    {
        f.State = state;
        f.Timer = 0;
        f.From = Upright(f);
    }

    /// <summary>The posture without the ducking, which <see cref="PoseOf"/> adds again.</summary>
    private static Pose Upright(Fighter f) => f.Pose with { Crouch = Math.Max(0, f.Pose.Crouch - Smooth(f.Duck)) };

    private void Walk(Intent[] want)
    {
        var x = new double[2];
        for (int i = 0; i < 2; i++)
        {
            var f = Fighters[i];
            double way = Math.Clamp(want[i].Walk, -1, 1);
            double speed = way > 0 ? Forth : Back;
            if (f.LegHurt > 0) speed *= 0.45;
            if (f.State != FighterState.Ready) speed *= f.State == FighterState.Recovery ? 0.3 : 0;
            if (f.Duck > 0.5) speed *= 0.35;
            // a thrust goes with a lunge, further than one can step back in time
            if (f.State == FighterState.Strike && f.Blow == BlowKind.Thrust) (way, speed) = (1, f.LegHurt > 0 ? 1.2 : Lunge);
            x[i] = Math.Clamp(f.X + f.Facing * way * speed * Dt, -HalfRoom, HalfRoom);
        }
        if (x[1] - x[0] < Closest)
        {
            double over = Closest - (x[1] - x[0]);
            x[0] = Math.Max(-HalfRoom, x[0] - over / 2);
            x[1] = Math.Min(HalfRoom, Math.Max(x[1] + over / 2, x[0] + Closest));
        }
        for (int i = 0; i < 2; i++) Fighters[i].X = x[i];
    }

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    private static Pose PoseOf(Fighter f)
    {
        double slower = f.ArmHurt > 0 ? 1.35 : 1;
        Pose pose;
        if (f.State is FighterState.Ready)
            pose = Pose.Mix(f.From, Moves.Of(f.Guard), Smooth(Math.Clamp(f.Timer / GuardTime, 0, 1)));
        else if (f.State is FighterState.Reel or FighterState.Down)
            pose = Pose.Mix(f.From, new Pose(new(0.42, 0.05, 0.85), Pose.Way(-0.9, -0.6), Crouch: f.State == FighterState.Down ? 1 : 0.15, Lean: -0.12),
                Smooth(Math.Clamp(f.Timer / 0.2, 0, 1)));
        else
        {
            var data = Moves.Of(f.Blow);
            if (f.State == FighterState.Windup)
                pose = Pose.Mix(f.From, data.Ready, Smooth(Math.Clamp(f.Timer / (data.Windup * slower * f.Pace * 0.7), 0, 1)));
            else if (f.State == FighterState.Strike)
            {
                double u = Math.Clamp(f.Timer / data.Strike, 0, 1);
                pose = u < 0.5 ? Pose.Mix(data.Ready, data.Middle, u * 2) : Pose.Mix(data.Middle, data.End, u * 2 - 1);
            }
            else pose = Pose.Mix(f.From, Moves.Guard, Smooth(Math.Clamp((f.Timer / (data.Recovery * slower) - 0.4) / 0.6, 0, 1)));
        }
        return f.Duck > 0 ? pose with { Crouch = Math.Min(1, pose.Crouch + Smooth(f.Duck)) } : pose;
    }

    /// <summary>
    /// Blades that cross a blow stop it. A guard of the right height, raised before the blow left its wind-up, stops it too,
    /// where it would have touched: a guard pressed in time always holds. Otherwise the body it reaches is hurt. Both may
    /// strike in the same step.
    /// </summary>
    private void Strikes()
    {
        var landed = new List<(int By, BlowKind Blow, Contact At)>();
        var stopped = new double?[2];
        for (int i = 0; i < 2; i++)
        {
            var f = Fighters[i];
            var other = Fighters[1 - i];
            if (f.State != FighterState.Strike || f.Spent) continue;
            var clash = ExactHits.Clash(f.Body, f.Next, other.Body, other.Next);
            var contact = hits.Blow(f.Body, f.Next, other.Body, other.Next);
            if (clash is { } c && (contact is not { } h || c.Time <= h.Time))
            {
                f.Spent = true;
                stopped[i] = c.Time;
                Events.Add(new(ExactEventKind.Clash, i, c.Point));
            }
            else if (contact is { } hit)
            {
                if (Guarded(other, f) == Opening.None)
                {
                    f.Spent = true;
                    stopped[i] = hit.Time;
                    var at = OnBlade(f.Body, f.Next, hit);
                    Meet(other, at);
                    Events.Add(new(ExactEventKind.Clash, i, at));
                }
                else landed.Add((i, f.Blow, hit));
            }
        }
        for (int i = 0; i < 2; i++)
            if (stopped[i] is { } t)
            {
                HoldAt(Fighters[i], t);
                Reel(Fighters[i], ReelClash);
            }
        foreach (var (by, blow, at) in landed)
        {
            var f = Fighters[by];
            var other = Fighters[1 - by];
            var open = Guarded(other, f);
            f.Spent = true;
            // the blade goes in and stays there: the striker is open as long as after a whole blow
            if (f.State == FighterState.Strike)
            {
                // a strike that misses ends in the step after its time is up
                double left = Math.Max(0, Moves.Of(blow).Strike + Dt - f.Timer);
                HoldAt(f, at.Time);
                Enter(f, FighterState.Recovery);
                f.Timer = -left;
            }
            var region = Body.RegionOf(at.Part);
            double share = region switch { Region.Head => 1.5, Region.Torso => 1, _ => 0.6 };
            double damage = Moves.Of(blow).Damage * share;
            other.Hp -= damage;
            if (region == Region.Arm) other.ArmHurt = HurtFor;
            if (region == Region.Leg) other.LegHurt = HurtFor;
            Events.Add(new(ExactEventKind.Hit, 1 - by, at.Point, region, damage, at.Part, open));
            if (other.Hp <= 0)
            {
                Enter(other, FighterState.Down);
                Events.Add(new(ExactEventKind.Down, 1 - by, at.Point));
            }
            else Reel(other, ReelHit);
        }
    }

    private static Opening Guarded(Fighter defender, Fighter striker) => defender.State switch
    {
        FighterState.Reel or FighterState.Down => Opening.Reeling,
        not FighterState.Ready => Opening.OwnBlow,
        _ when defender.Guard == GuardKind.None => Opening.NoGuard,
        _ when !Moves.Answers(defender.Guard, striker.Blow) => Opening.WrongHeight,
        _ when defender.GuardSince > striker.StruckSince + 1e-9 => Opening.Late,
        _ => Opening.None
    };

    /// <summary>Stops the striker where the blade was at that share of the step, so that it is not seen to pass on.</summary>
    private static void HoldAt(Fighter f, double t)
    {
        f.Pose = Pose.Mix(f.Before, f.Pose, t);
        f.Next.Set(f.Pose, f.X, f.Facing);
    }

    /// <summary>The point of the blade, as it was at the contact, nearest to where the blow would have gone in.</summary>
    private static Vector3d OnBlade(Body from, Body next, Contact hit)
    {
        var at = Vector3d.Lerp(from.BladeBase, next.BladeBase, hit.Time);
        var way = Vector3d.Lerp(from.BladeTip, next.BladeTip, hit.Time) - at;
        return at + way * Math.Clamp((hit.Point - at).Dot(way) / way.LengthSquared, 0, 1);
    }

    /// <summary>Turns the guard's blade onto that point, and holds it there a moment, so that the two are seen to meet.</summary>
    private static void Meet(Fighter f, Vector3d at)
    {
        var fist = f.Next.BladeBase - (f.Next.BladeTip - f.Next.BladeBase).Normalized * Body.BladeFrom;
        var d = at - fist;
        f.Pose = f.Pose with { Blade = new Vector3d(-d.y * f.Facing, d.x * f.Facing, d.z).Normalized };
        f.Next.Set(f.Pose, f.X, f.Facing);
        f.From = Upright(f);
        f.Timer = -0.25;
    }

    private static void Reel(Fighter f, double seconds)
    {
        if (f.State == FighterState.Down) return;
        Enter(f, FighterState.Reel);
        f.ReelFor = seconds;
        f.Guard = GuardKind.None;
        f.Blow = BlowKind.None;
    }
}
