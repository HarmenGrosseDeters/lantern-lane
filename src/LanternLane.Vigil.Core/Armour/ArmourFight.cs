using g3;
using LanternLane.Vigil.Core.Exact;

namespace LanternLane.Vigil.Core.Armour;

/// <summary>
/// The fast fight of docs/vigil/armour-trial.md: a hunter and a guard in plate, free on the floor of a room. A blow counts where the drawn blade meets the drawn
/// body. The guard's armour is his health: plates dent, tear and come off, and the light under them fades. The rules advance in fixed steps, depend on
/// nothing else and always go the same way for the same seed and keys.
/// </summary>
public sealed partial class ArmourFight
{
    public const double Dt = 1.0 / 60, FullHp = 100, GuardSize = 1.22;
    public const double HunterRadius = 0.32, GuardRadius = 0.42, Closest = 0.92;
    public const double Run = 3.7, DodgeTime = 0.36, DodgeSpeed = 10.5, DodgeRest = 0.12, GlareTime = 0.42, GlareRest = 0.50;
    /// <summary>A press this long before one is free still counts.</summary>
    public const double Remembered = 0.24;
    /// <summary>The light hits his eyes only this long before his blow leaves the wind-up.</summary>
    public const double GlareWindow = 0.48, DazzledFor = 0.85;
    /// <summary>Share of the damage of his blows that reaches the hunter.</summary>
    public const double Harm = 0.90;
    /// <summary>He falls when this much of his light is gone, out of <see cref="AllLight"/>.</summary>
    public const double Falls = 84;

    public readonly SwiftFighter Hunter, Guard;
    public readonly SwiftRoom Room;
    public readonly PlateState[] Plates =
    {
        /* helm */ new(2, 18), /* breast */ new(3, 26), /* belt */ new(2, 18), /* arms */ new(2, 12), new(2, 14), /* legs */ new(2, 13), new(2, 13)
    };
    public readonly SwiftHabits Habits = new();
    public readonly List<SwiftEvent> Events = new();
    /// <summary>Where the hunter has been hit, in the part's own measure.</summary>
    public readonly List<Dent> HunterWounds = new();
    private readonly ExactHits onHunter = new();
    private ExactHits onGuard = null!;
    private uint state;

    public double Hp { get; private set; } = FullHp;
    public double Time { get; private set; }
    /// <summary>Steps in which everything stands still after a hit, so that it is felt.</summary>
    public int Hold { get; private set; }
    public bool Won => Guard.State == SwiftState.Down;
    public bool Lost => Hunter.State == SwiftState.Down;
    public bool Over => Won || Lost;
    public double AllLight => Plates.Sum(p => p.Share);
    public double Gone => Plates.Sum(p => p.Share - p.Light);
    /// <summary>1 at first, 0 when he falls.</summary>
    public double GuardLeft => Won ? 0 : Math.Clamp(1 - Gone / Falls, 0, 1);
    public bool Armed { get; private set; } = true;
    /// <summary>How many blows he has begun.</summary>
    public int Attacks { get; private set; }

    public ArmourFight(uint seed, SwiftRoom? room = null, Vector2d? hunter = null, Vector2d? guard = null)
    {
        state = Math.Max(1, seed * 2654435761u + 1);
        Room = room ?? SwiftRoom.Hall();
        Vector2d h = hunter ?? new(9, 3.0), g = guard ?? new(9, 9.2);
        double towards = Math.Atan2((g - h).y, (g - h).x);
        Hunter = new SwiftFighter(h, towards, 1);
        Guard = new SwiftFighter(g, towards + Math.PI, GuardSize) { Pose = SwiftMoves.GuardRest, From = SwiftMoves.GuardRest };
        (Guard.Body.Shape, Guard.Next.Shape) = (SwiftMoves.LongSword, SwiftMoves.LongSword);
        leftHand[0] = HunterCarries;
        leftHand[1] = new(0, 0.2, 0.8);
        Shapes();
        rest = 1.0;
        for (int i = 0; i < 2; i++) foreach (var f in new[] { Hunter, Guard }) { Stand(f); (f.Body, f.Next) = (f.Next, f.Body); }
    }

    private double Next()
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state / 4294967296.0;
    }

    /// <summary>What can be hit now: armour where it still is, the slimmer ghost where it is off, and nothing where no light is left in the gap.</summary>
    private void Shapes()
    {
        var parts = Enum.GetValues<Part>();
        onGuard = new ExactHits(parts.Select(p => PlateShapes.Mesh(p, this[PlateShapes.On(p)].Off)).ToArray()) { Air = parts.Where(p => this[PlateShapes.On(p)] is { Off: true, Dark: true }).ToHashSet() };
    }

    public PlateState this[Plate p] => Plates[(int)p];

    public void Step(SwiftInput input)
    {
        Events.Clear();
        Press(input);
        if (Hold > 0) { Hold--; return; }
        Time += Dt;
        HunterActs(input);
        GuardActs();
        Walk();
        Stand(Hunter);
        Stand(Guard);
        if (!Over) { Lands(Hunter, Guard, 0); Lands(Guard, Hunter, 1); }
        foreach (var f in new[] { Hunter, Guard }) (f.Body, f.Next) = (f.Next, f.Body);
    }

    private void Tell(SwiftEventKind kind, int who, Vector3d at, Part part = Part.Chest, double amount = 0, Vector3d along = default, Vector3d swept = default) =>
        Events.Add(new(kind, who, at, part, amount, along, swept));

    // ---------------------------------------------------------------- the hunter

    private enum Wish { None, Strike, Heavy, Dodge, Glare }
    private Wish wish;
    private double wished, dodgeRest, glareRest;
    private bool glared;
    private double strikesAt;
    /// <summary>The hunter's answer to the guard's blow under way.</summary>
    private SwiftHabit answer;

    private void Press(SwiftInput i)
    {
        wished -= Dt;
        var w = i.Dodge ? Wish.Dodge : i.Heavy ? Wish.Heavy : i.Strike ? Wish.Strike : i.Glare ? Wish.Glare : Wish.None;
        if (w != Wish.None) (wish, wished) = (w, Remembered);
        else if (wished <= 0) wish = Wish.None;
    }

    private static void Enter(SwiftFighter f, SwiftState s)
    {
        (f.State, f.Timer, f.From) = (s, 0, f.Pose);
        if (s is not (SwiftState.Windup or SwiftState.Strike or SwiftState.Recovery)) (f.Blow, f.Data) = (SwiftBlow.None, null);
    }

    private static double Turned(double from, double to, double most) => from + Math.Clamp(Math.IEEERemainder(to - from, Math.PI * 2), -most, most);
    private static double AngleOf(Vector2d v) => Math.Atan2(v.y, v.x);

    private void HunterActs(SwiftInput i)
    {
        var f = Hunter;
        f.Timer += Dt;
        dodgeRest -= Dt;
        glareRest -= Dt;
        if (f.State == SwiftState.Down) { f.Velocity *= 0.9; return; }
        switch (f.State)
        {
            case SwiftState.Windup when f.Timer >= f.Data!.Windup - 1e-9:
                (f.State, f.Timer, f.From) = (SwiftState.Strike, 0, f.Pose);
                Tell(SwiftEventKind.Swing, 0, f.Body.BladeTip, amount: f.Blow == SwiftBlow.Heavy ? 1 : 0);
                break;
            case SwiftState.Strike when f.Timer >= f.Data!.Strike + Dt - 1e-9: (f.State, f.Timer, f.From) = (SwiftState.Recovery, 0, f.Pose); break;
            case SwiftState.Recovery when f.Timer >= f.Data!.Recovery - 1e-9: Enter(f, SwiftState.Ready); break;
            case SwiftState.Dodge when f.Timer >= DodgeTime - 1e-9: Enter(f, SwiftState.Ready); dodgeRest = DodgeRest; break;
            case SwiftState.Glare when f.Timer >= GlareTime - 1e-9: Enter(f, SwiftState.Ready); glareRest = GlareRest; break;
            case SwiftState.Reel when f.Timer >= f.ReelFor - 1e-9: Enter(f, SwiftState.Ready); break;
        }
        // a blow can still be broken off at its very beginning, and its end runs into the next move
        bool free = f.State == SwiftState.Ready, ends = f.State == SwiftState.Recovery && f.Timer > (f.Blow == SwiftBlow.Heavy ? 0.28 : 0.13);
        bool leaves = free || f.State == SwiftState.Recovery && f.Timer > (f.Blow == SwiftBlow.Heavy ? 0.16 : 0.05) || f.State == SwiftState.Windup && f.Timer < 0.12;
        var move = i.Move.Length > 1 ? i.Move.Normalized : i.Move;
        if (wish == Wish.Dodge && leaves && dodgeRest <= 0)
        {
            f.Way = move.Length > 0.1 ? move.Normalized : -f.Facing;
            Enter(f, SwiftState.Dodge);
            wish = Wish.None;
            answer = Side(f.Way);
            Tell(SwiftEventKind.Dodge, 0, f.Body.Bones[0].Head);
        }
        else if (wish is Wish.Strike or Wish.Heavy && (free || ends))
        {
            bool second = f.State == SwiftState.Recovery && f.Blow == SwiftBlow.Right;
            var blow = wish == Wish.Heavy ? SwiftBlow.Heavy : second ? SwiftBlow.Left : SwiftBlow.Right;
            Enter(f, SwiftState.Windup);
            (f.Blow, f.Spent, wish) = (blow, false, Wish.None);
            f.Data = blow == SwiftBlow.Heavy ? SwiftMoves.Heavy(i.AimAt) : SwiftMoves.Quick(blow == SwiftBlow.Right, i.AimAt);
            Tell(SwiftEventKind.Windup, 0, f.Body.BladeTip, amount: blow == SwiftBlow.Heavy ? 1 : 0);
        }
        else if (wish == Wish.Glare && (free || ends) && glareRest <= 0)
        {
            Enter(f, SwiftState.Glare);
            (wish, glared) = (Wish.None, false);
            if (Guard.State == SwiftState.Windup) answer = SwiftHabit.Glare;
            Tell(SwiftEventKind.Glare, 0, Lantern);
        }
        // whoever looks roughly at him strikes at him
        var to = Guard.Position - f.Position;
        double at = AngleOf(to);
        strikesAt = to.Length < 3.0 && Math.Abs(Math.IEEERemainder(at - i.Look, Math.PI * 2)) < 0.75 ? at : i.Look;
        f.Heading = f.State switch
        {
            SwiftState.Windup => Turned(f.Heading, strikesAt, 14 * Dt),
            SwiftState.Strike or SwiftState.Reel => f.Heading,
            _ => Turned(f.Heading, i.Look, 16 * Dt)
        };
        if (f.State == SwiftState.Glare && !glared && f.Timer is > 0.08 and < 0.26) Dazzle(i);
        var want = move * Run * (move.Dot(f.Facing) < -0.3 ? 0.8 : 1) * f.State switch
        {
            SwiftState.Ready => 1, SwiftState.Windup => 0.35, SwiftState.Strike => 0, SwiftState.Recovery => 0.45, SwiftState.Glare => 0.45, _ => 0
        };
        if (f.State == SwiftState.Dodge) f.Velocity = f.Way * (DodgeSpeed * (1 - 0.75 * f.Timer / DodgeTime));
        else if (f.State == SwiftState.Reel) f.Velocity *= Math.Exp(-7 * Dt);
        else
        {
            if (f.Data is { } d && f.State is SwiftState.Windup or SwiftState.Strike && f.Position.Distance(Guard.Position) > 1.10) want += f.Facing * (f.Data!.Lunge / (f.Data.Windup + f.Data.Strike));
            f.Velocity += (want - f.Velocity) * (1 - Math.Exp(-18 * Dt));
        }
    }

    /// <summary>Which way a dodge goes, seen from a hunter who faces him.</summary>
    private SwiftHabit Side(Vector2d way)
    {
        var to = (Guard.Position - Hunter.Position).Normalized;
        double left = way.Dot(new Vector2d(-to.y, to.x)), ahead = way.Dot(to);
        return Math.Abs(left) >= Math.Abs(ahead) ? left > 0 ? SwiftHabit.Left : SwiftHabit.Right : ahead > 0 ? SwiftHabit.Through : SwiftHabit.Back;
    }

    /// <summary>The light of the lantern on his eyes: it must point at them, nothing may stand between, and he must be about to strike.</summary>
    private void Dazzle(SwiftInput i)
    {
        var to = Guard.Position - Hunter.Position;
        var eyes = Guard.Body.Bones[(int)Part.Head].Head;
        if (Math.Abs(Math.IEEERemainder(AngleOf(to) - i.Look, Math.PI * 2)) > 0.24 || i.AimAt < 0.85 || to.Length > 7 || Guard.Facing.Dot(to) > -0.2 * to.Length) return;
        if (Room.Stone(Hunter.Position, Guard.Position) != null) return;
        if (Guard.State != SwiftState.Windup || Guard.Data!.Windup - Guard.Timer > GlareWindow) return;
        glared = true;
        if (Shields) { Tell(SwiftEventKind.Shielded, 1, eyes, Part.Head); return; }
        Reel(Guard, DazzledFor);
        rest = Math.Max(rest, 0.5);
        Habits.Answered(SwiftHabit.Glare);
        Tell(SwiftEventKind.Dazzled, 1, eyes, Part.Head);
    }

    // ---------------------------------------------------------------- where both are

    private readonly Vector3d[] leftHand = new Vector3d[2];
    private static readonly Vector3d HunterCarries = new(-0.37, 0.22, 0.97);

    /// <summary>The flame of the hunter's lantern, which hangs from the left hand.</summary>
    public Vector3d Lantern => Hunter.Body.Bones[(int)Part.HandL].Tail + new Vector3d(Hunter.Facing.x * 0.03, Hunter.Facing.y * 0.03, -0.21);

    private void Walk()
    {
        foreach (var f in new[] { Hunter, Guard }) f.Position += f.Velocity * Dt;
        var d = Guard.Position - Hunter.Position;
        double near = Closest - d.Length;
        if (near > 0)
        {
            var way = d.Length > 1e-6 ? d.Normalized : new Vector2d(1, 0);
            Hunter.Position -= way * (near * 0.75);
            Guard.Position += way * (near * 0.25);
        }
        Hunter.Position = Room.Keep(Hunter.Position, HunterRadius);
        Guard.Position = Room.Keep(Guard.Position, GuardRadius);
        // a hunter who is held by a wall holds him
        d = Guard.Position - Hunter.Position;
        if (d.Length < Closest) Guard.Position = Room.Keep(Hunter.Position + (d.Length > 1e-6 ? d.Normalized : new Vector2d(1, 0)) * Closest, GuardRadius);
    }

    private static double Smooth(double t) => t * t * (3 - 2 * t);
    private static double Share(double t, double over) => Smooth(Math.Clamp(t / over, 0, 1));

    private Pose PoseOf(SwiftFighter f)
    {
        bool hunter = f == Hunter;
        var rested = hunter ? SwiftMoves.HunterRest : Stance();
        switch (f.State)
        {
            case SwiftState.Windup: return Pose.Mix(f.From, f.Data!.Ready, Share(f.Timer, f.Data.Windup * (hunter ? 0.85 : 0.65)));
            case SwiftState.Strike:
                double u = Math.Clamp(f.Timer / f.Data!.Strike, 0, 1);
                return u < 0.5 ? Pose.Mix(f.Data.Ready, f.Data.Middle, u * 2) : Pose.Mix(f.Data.Middle, f.Data.End, u * 2 - 1);
            case SwiftState.Recovery: return Pose.Mix(f.From, rested, Smooth(Math.Clamp((f.Timer / f.Data!.Recovery - 0.35) / 0.65, 0, 1)));
            case SwiftState.Dodge:
                double k = Share(f.Timer, 0.09) * (1 - Smooth(Math.Clamp((f.Timer - 0.24) / 0.12, 0, 1)));
                return Pose.Mix(f.Timer < 0.2 ? f.From : rested, SwiftMoves.HunterDodge, k);
            case SwiftState.Glare: return Pose.Mix(f.From, SwiftMoves.HunterGlare, Share(f.Timer, 0.08));
            case SwiftState.Insight: return Pose.Mix(f.From, SwiftMoves.GuardInsight, Share(f.Timer, 0.25));
            case SwiftState.Reel: return Pose.Mix(f.From, hunter ? SwiftMoves.HunterReel : SwiftMoves.GuardReel, Share(f.Timer, 0.12));
            case SwiftState.Down: return Pose.Mix(f.From, hunter ? SwiftMoves.HunterDown : SwiftMoves.GuardDown, Share(f.Timer, 0.5));
            default: return Pose.Mix(f.From, rested, Share(f.Timer, hunter ? 0.14 : 0.22));
        }
    }

    /// <summary>Posture, steps and place of a fighter for the end of this step.</summary>
    private void Stand(SwiftFighter f)
    {
        bool hunter = f == Hunter;
        f.Pose = PoseOf(f);
        var pose = f.Pose;
        // the feet go the way the body goes: on the ground they stay behind, in the air they catch up
        double speed = f.Velocity.Length, size = f.Next.Size, far = (hunter ? 0.33 : 0.25) * Math.Clamp(speed / (hunter ? 3.0 : 1.4), 0.3, 1);
        bool steps = f.State is SwiftState.Ready or SwiftState.Recovery or SwiftState.Glare or SwiftState.Insight;
        f.Gait += ((steps && speed > 0.25 ? 1 : 0) - f.Gait) * (1 - Math.Exp(-14 * Dt));
        double before = f.Phase;
        f.Phase += speed * Dt / (4 * far * size);
        if (f.Gait > 0.5 && Math.Floor(before * 2) != Math.Floor(f.Phase * 2)) Tell(SwiftEventKind.Step, hunter ? 0 : 1, new Vector3d(f.Position.x, f.Position.y, 0));
        f.Phase -= Math.Floor(f.Phase);
        var way = speed > 0.05 ? f.Velocity / speed : Vector2d.Zero;
        double ahead = way.Dot(f.Facing), right = way.Dot(new Vector2d(f.Facing.y, -f.Facing.x));
        double dip = 0;
        for (int side = 0; side < 2; side++)
        {
            double p = f.Phase + side * 0.5;
            p -= Math.Floor(p);
            bool lame = !hunter && Plates[(int)(side == 0 ? Plate.LegL : Plate.LegR)].Dark;
            double along, up = 0;
            if (p < 0.5) along = 1 - 4 * p;
            else
            {
                double q = (p - 0.5) * 2;
                along = -1 + 2 * Smooth(q);
                up = (lame ? 0.03 : 0.15) * Math.Sin(Math.PI * q);
            }
            if (lame && p < 0.5) dip = 0.30 * Math.Sin(Math.PI * p * 2);
            var step = new Vector3d(right * along * far, ahead * along * far, up) * f.Gait;
            if (side == 0) f.Next.StepL = step; else f.Next.StepR = step;
        }
        double crouch = Math.Min(1, pose.Crouch + f.Gait * ((hunter ? 0.13 : 0.07) + dip));
        pose = pose with { Crouch = crouch, Lean = pose.Lean + 0.09 * f.Gait * ahead * Math.Min(1, speed / 3), FootL = pose.FootL * (1 - f.Gait), FootR = pose.FootR * (1 - f.Gait) };
        int who = hunter ? 0 : 1;
        var hand = hunter ? HunterHand(f) : GuardHand(pose);
        leftHand[who] += (hand - leftHand[who]) * (1 - Math.Exp(-(f.State is SwiftState.Strike or SwiftState.Glare ? 40 : 16) * Dt));
        f.Next.Left = leftHand[who];
        f.Next.Stand(pose, f.Position, f.Heading);
    }

    private static Vector3d HunterHand(SwiftFighter f) => f.State switch
    {
        SwiftState.Glare => new(-0.20, 0.42, 1.20), SwiftState.Dodge => new(-0.34, 0.05, 0.96), SwiftState.Reel => new(-0.44, 0.02, 0.92), SwiftState.Down => new(-0.36, 0.25, 0.62),
        SwiftState.Windup or SwiftState.Strike => new(-0.40, 0.06, 0.98), _ => HunterCarries
    };

    // ---------------------------------------------------------------- blades

    private void Lands(SwiftFighter by, SwiftFighter on, int who)
    {
        if (by.State != SwiftState.Strike || by.Spent) return;
        if ((who == 0 ? onGuard : onHunter).Blow(by.Body, by.Next, on.Body, on.Next) is { } hit)
        {
            by.Spent = true;
            Vector3d a = Vector3d.Lerp(by.Body.BladeBase, by.Next.BladeBase, hit.Time), b = Vector3d.Lerp(by.Body.BladeTip, by.Next.BladeTip, hit.Time);
            double u = Math.Clamp((hit.Point - a).Dot(b - a) / Math.Max(1e-9, (b - a).LengthSquared), 0, 1);
            Vector3d along = (b - a).Normalized, swept = by.Next.Blade(u) - by.Body.Blade(u);
            swept = swept.Length > 1e-6 ? swept.Normalized : new Vector3d(by.Facing.x, by.Facing.y, 0);
            var dent = Mark(on.Next, hit, along);
            if (who == 0) OnGuard(hit, dent, along, swept); else OnHunter(hit, dent, along, swept);
            return;
        }
        if (who == 1)
        {
            by.Nearest = Math.Min(by.Nearest, ExactHits.Clearance(by.Body, by.Next, on.Body, on.Next, 1));
            if (by.Timer >= by.Data!.Strike - 1e-9 && by.Nearest < 0.14) Tell(SwiftEventKind.Near, 0, on.Body.Bones[(int)Part.Chest].Head);
        }
        // stone stops a blade
        if (Room.Stone(by.Next.BladeBase.xy, by.Next.BladeTip.xy) is { } far)
        {
            by.Spent = true;
            if (who == 1) Habits.Answered(answer);
            (by.State, by.Timer, by.From) = (SwiftState.Recovery, who == 0 ? 0 : -0.55, by.Pose);
            Tell(SwiftEventKind.Stone, who, Vector3d.Lerp(by.Next.BladeBase, by.Next.BladeTip, far));
        }
    }

    /// <summary>Where on the surface of the part the blade landed, and how it lay there.</summary>
    private static Dent Mark(Body body, Contact hit, Vector3d along)
    {
        var (head, x, y, z, _) = ExactHits.Frame(body, (int)hit.Part);
        var d = (hit.Point - head) / body.Size;
        double turn = Math.Atan2(d.Dot(y), d.Dot(x));
        var at = PlateShapes.Surface(hit.Part, d.Dot(z), turn);
        var out_ = new Vector3d(at.x, at.y, 0).Normalized;
        var lies = new Vector3d(along.Dot(x), along.Dot(y), along.Dot(z));
        lies -= out_ * lies.Dot(out_);
        return new Dent(hit.Part, at, lies.Length > 1e-3 ? lies.Normalized : new Vector3d(-out_.y, out_.x, 0), 0);
    }

    private void OnHunter(Contact hit, Dent mark, Vector3d along, Vector3d swept)
    {
        double share = Body.RegionOf(hit.Part) switch { Region.Head => 1.3, Region.Torso => 1, Region.Arm => 0.75, _ => 0.8 };
        double damage = Harm * Guard.Data!.Damage * share * (Armed ? Plates[(int)Plate.ArmL].Dark ? 0.8 : 1 : 0.6);
        Hp = Math.Max(0, Hp - damage);
        HunterWounds.Add(mark with { Deep = damage });
        Hold = 4;
        Tell(SwiftEventKind.HunterHurt, 0, hit.Point, hit.Part, damage, along, swept);
        Hunter.Velocity = (Guard.Facing * 0.7 + swept.xy * 0.3) * 4.5;
        if (Hp > 0) { Reel(Hunter, 0.34); return; }
        Enter(Hunter, SwiftState.Down);
        Tell(SwiftEventKind.HunterDown, 0, hit.Point);
    }

    private void Reel(SwiftFighter f, double seconds)
    {
        // whoever is thrown out of the first of two cuts does not go on with the second
        if (f == Guard) follows = SwiftBlow.None;
        Enter(f, SwiftState.Reel);
        f.ReelFor = seconds;
    }

    private void OnGuard(Contact hit, Dent mark, Vector3d along, Vector3d swept)
    {
        bool heavy = Hunter.Blow == SwiftBlow.Heavy;
        var plate = PlateShapes.On(hit.Part);
        var p = Plates[(int)plate];
        Habits.Struck(plate);
        if (Covers(plate))
        {
            Bounce();
            Reel(Hunter, 0.45);
            rest = Math.Min(rest, 0);
            Hold = 4;
            Tell(SwiftEventKind.Clash, 1, hit.Point, hit.Part, 0, along, swept);
            return;
        }
        if (Guard.State == SwiftState.Ready) rest -= 0.2;
        Hold = heavy ? 5 : 2;
        if (p.Off)
        {
            Tell(SwiftEventKind.Wound, 1, hit.Point, hit.Part, heavy ? 2 : 1, along, swept);
            Drain(plate, Hunter.Data!.Damage, hit);
            return;
        }
        bool torn = p.Torn;
        p.Wear += heavy ? 2 : 1;
        p.Dents.Add(mark with { Deep = heavy ? 1.5 : 1 });
        if (torn && (heavy || p.Wear >= p.Tears + 3))
        {
            p.Off = true;
            Shapes();
            Hold = 7;
            Tell(SwiftEventKind.PlateOff, 1, hit.Point, hit.Part, (int)plate, along, swept);
            // a blow he has begun he finishes: whoever only hammers is hit
            if (Guard.State is not (SwiftState.Windup or SwiftState.Strike)) Stagger(0.70);
            Drain(plate, 5, hit);
            return;
        }
        Bounce();
        Tell(torn || !p.Torn ? SwiftEventKind.Dent : SwiftEventKind.Torn, 1, hit.Point, hit.Part, heavy ? 2 : 1, along, swept);
        if (torn) Drain(plate, 2.8, hit);

        // iron throws the blade back
        void Bounce() => (Hunter.State, Hunter.Timer, Hunter.From) = (SwiftState.Recovery, 0, Hunter.Pose);
    }

    private void Drain(Plate where, double much, Contact hit)
    {
        var p = Plates[(int)where];
        if (p.Dark) return;
        p.Light = Math.Max(0, p.Light - much);
        if (Gone >= Falls)
        {
            Enter(Guard, SwiftState.Down);
            Tell(SwiftEventKind.GuardDown, 1, hit.Point, hit.Part);
            return;
        }
        if (!p.Dark) return;
        if (!p.Off)
        {
            // iron with nothing left in it falls by itself
            p.Off = true;
            Tell(SwiftEventKind.PlateOff, 1, hit.Point, hit.Part, (int)where, new Vector3d(Guard.Facing.x, Guard.Facing.y, 0), new Vector3d(0, 0, -1));
        }
        Shapes();
        Tell(SwiftEventKind.Dark, 1, hit.Point, hit.Part, (int)where);
        Stagger(0.85);
        if (where != Plate.ArmR || !Armed) return;
        Armed = false;
        Tell(SwiftEventKind.WeaponLost, 1, Guard.Body.BladeBase, along: Guard.Body.Along);
        (Guard.Body.Shape, Guard.Next.Shape) = (SwiftMoves.Gauntlet, SwiftMoves.Gauntlet);
    }

    private void Stagger(double seconds)
    {
        if (Guard.State == SwiftState.Reel && Guard.ReelFor - Guard.Timer > seconds) return;
        Reel(Guard, seconds);
        rest = Math.Max(rest, 0.35);
    }
}
