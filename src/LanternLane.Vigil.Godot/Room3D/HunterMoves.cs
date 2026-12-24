using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// How the hunter is held. Hand and Blade are (right, forward, up), the blade as a direction; Hips and Twist turn the hips and the
/// shoulders to the left, Shift moves the body forward over its feet.
/// </summary>
public readonly record struct HunterPose(Vector3d Hand, Vector3d Blade, double Hips = 0, double Twist = 0, double LeanForward = 0, double LeanRight = 0, double Crouch = 0, double Shift = 0)
{
    /// <summary>
    /// What leads from <paramref name="to"/> back to <paramref name="from"/>, in angles about the body, so that the hand and the blade go
    /// round it and not through it. Taken once when a move begins and added, fading, while it runs.
    /// </summary>
    public static double[] Between(in HunterPose from, in HunterPose to)
    {
        double Round(double a, double b)
        {
            double turn = Math.IEEERemainder(b - a, Math.PI * 2);
            // from the left side back to the right it goes past the front
            if (a > 0.5 && b < -0.5 && turn > 0) turn -= Math.PI * 2;
            return -turn;
        }
        var (ya, fa) = Polar(from.Hand);
        var (yb, fb) = Polar(to.Hand);
        var (wa, pa) = Angles(from.Blade);
        var (wb, pb) = Angles(to.Blade);
        return new[] { Round(ya, yb), fa - fb, from.Hand.z - to.Hand.z, Round(wa, wb), pa - pb, from.Hips - to.Hips, from.Twist - to.Twist,
            from.LeanForward - to.LeanForward, from.LeanRight - to.LeanRight, from.Crouch - to.Crouch, from.Shift - to.Shift };
    }

    public HunterPose Plus(double[] d, double much)
    {
        var (y, f) = Polar(Hand);
        var (w, p) = Angles(Blade);
        return new(Cylinder(y + d[0] * much, f + d[1] * much, Hand.z + d[2] * much), Point(w + d[3] * much, p + d[4] * much),
            Hips + d[5] * much, Twist + d[6] * much, LeanForward + d[7] * much, LeanRight + d[8] * much, Crouch + d[9] * much, Shift + d[10] * much);
    }

    private static (double Yaw, double Pitch) Angles(Vector3d blade) => (Math.Atan2(-blade.x, blade.y), Math.Asin(Math.Clamp(blade.Normalized.z, -1, 1)));

    /// <summary>A direction from an angle to the left of straight ahead and a pitch.</summary>
    public static Vector3d Point(double yaw, double pitch) => new(-Math.Sin(yaw) * Math.Cos(pitch), Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(pitch));

    // the hand goes round a point between the middle and the sword shoulder
    private const double Axis = 0.12;
    public static Vector3d Cylinder(double yaw, double far, double up) => new(-Math.Sin(yaw) * far + Axis, Math.Cos(yaw) * far, up);
    private static (double Yaw, double Far) Polar(Vector3d hand) => (Math.Atan2(Axis - hand.x, hand.y), new Vector2d(hand.x - Axis, hand.y).Length);
}

/// <summary>What the rules say the hunter is doing, as much as the picture needs.</summary>
public readonly record struct HunterAct(HunterState State, double Time, int Side, double CutFrom, double CutTo, double DodgeForward, double DodgeRight)
{
    public static HunterAct Of(DuelSimulation s)
    {
        Vector2d f = s.Aim, r = new(f.y, -f.x);
        double Yaw(Vector2d v) => v.Length < 1e-6 ? 0 : Math.Atan2(-v.Dot(r), v.Dot(f));
        var v = s.HunterVelocity.Normalized;
        return new(s.State, s.StateTime, s.SwingSide, Yaw(s.CutFrom), Yaw(s.CutTo), v.Dot(f), v.Dot(r));
    }
}

/// <summary>
/// The hunter's moves as keys over the time the rules count: wind up from hips and shoulders, the blade follows, swing through, settle.
/// When one move gives way to another, what is left of the old pose fades out over a moment.
/// </summary>
public sealed class HunterMoves
{
    // hand: angle, distance, height; blade: angle, pitch; hips, shoulders, lean forward, lean right, crouch, shift
    private const int Channels = 11;
    private static (double, double[]) Key(double at, params double[] v) => (at, v);

    // at ease: the sword arm hangs almost straight beside the leg, the blade points down and ahead, the hips and shoulders are turned a
    // little against each other and the knees are not locked
    private static readonly double[] Standing = { -1.166, 0.152, 0.575, -0.19, -0.78, -0.14, 0.10, 0.02, -0.025, 0.02, 0 };

    private const double Windup = DuelSimulation.StrikeWindup, Active = DuelSimulation.StrikeActive, Over = Windup + Active;

    // angles count in half arcs of the strike, to the side it goes to; the hips lead the shoulders and the shoulders lead the blade
    // the poses are drawn large: the game camera stands far off
    private static readonly Track Strike = new(
        Key(0, -1.0, .30, .80, -1.20, .20, -.30, -.40, -.05, .08, .08, -.04),
        Key(Windup * 0.6, -1.35, .34, 1.06, -1.90, .70, -.90, -.95, -.30, .24, .20, -.16),
        Key(Windup, -1.10, .44, .96, -1.05, .38, -.50, -1.15, -.18, .20, .22, -.10),
        Key(Windup + Active * 0.5, 0, .50, .84, 0, -.08, .75, .15, .30, 0, .24, .12),
        Key(Over, .90, .45, .72, 1.05, -.20, 1.00, 1.05, .36, -.12, .25, .14),
        Key(Over + 0.06, 1.35, .44, .60, 1.95, -.40, .75, 1.30, .36, -.22, .22, .14),
        Key(Over + DuelSimulation.StrikeRecovery, 1.05, .36, .64, 1.65, -.32, .28, .65, .14, -.10, .10, .06));

    public const double BladeLong = 1.02;

    /// <summary>How long the body takes over a jump within a move.</summary>
    private const double Jumped = 0.09;

    /// <summary>How long the crouch after a drop lasts.</summary>
    public const double LandTime = 0.45;

    private const double CutUp = DuelSimulation.CutWindup, CutDown = CutUp + DuelSimulation.CutActive;

    private static Track Cut(double from, double to) => new(
        Key(0, from * .6 - .3, .18, 1.24, from, 1.00, from * .2, (from - to) * .3, -.15, 0, .05, -.08),
        Key(CutUp * 0.7, from * .6 - .3, .12, 1.48, from, 1.45, (to - from) * .2, (from - to) * .55, -.50, 0, .02, -.20),
        Key(CutUp, from * .7, .44, 1.08, from, .40, (from + to) * .3, from * .5, .10, 0, .14, .05),
        Key(CutDown, to * .7, .54, .58, to, -.46, to * .65, to * .7, .58, 0, .38, .30),
        Key(CutDown + 0.08, to * .85, .50, .42, to * 1.15, -.66, to * .55, to * .8, .68, 0, .48, .28),
        Key(CutDown + 0.22, to * .8, .48, .47, to * 1.1, -.52, to * .35, to * .55, .52, 0, .40, .20),
        Key(CutDown + DuelSimulation.CutRecovery, -.7, .32, .62, -1.6, -.32, 0, 0, .08, 0, .07, .02));

    private static readonly Track Glare = new(
        Key(0, -1.6, .26, .60, -2.6, -.25, -.1, -.3, .02, 0, .04, 0),
        Key(DuelSimulation.GlareTime * 0.6, -2.0, .36, .72, -2.55, -.20, -.25, -.65, -.08, 0, .04, .12),
        Key(DuelSimulation.GlareTime, -2.1, .36, .66, -2.40, -.25, -.20, -.55, .10, 0, .06, .10),
        Key(0.34, -1.4, .26, .60, -1.60, -.10, -.05, -.10, .28, 0, .30, -.09),
        Key(DuelSimulation.GlareTotal, -1.487, .241, .58, -2.0, -.15, 0, 0, .06, 0, .06, -.02));
    private static readonly Track Hurt = new(
        Key(0, -1.3, .40, .80, -1.6, .30, 0, -.3, -.20, .08, .06, -.05),
        Key(0.07, -1.0, .52, .94, -1.2, .70, -.25, -.70, -.62, .18, .12, -.15),
        Key(0.18, -1.1, .48, .82, -1.4, .30, -.20, -.55, -.35, .14, .20, -.12),
        Key(0.40, -1.45, .27, .60, -2.6, -.20, 0, -.05, .10, 0, .10, 0));
    private static readonly Track Down = new(
        Key(0, -1.2, .46, .80, -1.4, .40, 0, -.3, -.45, .10, .10, -.12),
        Key(0.22, -1.0, .45, .70, -1.0, .10, .2, .2, .05, .10, .45, -.05),
        Key(0.55, -.60, .44, .40, -.70, -.05, .4, .4, .55, .20, .62, .04),
        Key(0.95, -.45, .50, .14, -.60, -.02, .5, .5, 1.05, .25, .80, .10));

    private readonly double[] values = new double[Channels];
    private Track? cut;
    private (double From, double To) cutStroke;
    private HunterState state = HunterState.Free;
    private double since, last, fade, clock;
    private int side = 1;
    private (double Forward, double Right) way;
    // since the hunter came down from a ledge
    private double down = 10;
    private HunterPose pose;
    private double[] left = new double[Channels];

    public HunterPose Pose => pose;

    public HunterMoves() => pose = From(Standing);

    private static HunterPose From(double[] v) => new(HunterPose.Cylinder(v[0], v[1], v[2]), HunterPose.Point(v[3], v[4]), v[5], v[6], v[7], v[8], v[9], v[10]);

    private HunterPose Wanted(in HunterAct a, double tired)
    {
        double t = a.Time;
        switch (a.State)
        {
            case HunterState.Strike:
            {
                double half = DuelSimulation.StrikeArc * Math.PI / 360 * a.Side;
                Strike.Sample(t, values);
                values[0] *= half;
                values[3] *= half;
                values[5] *= half;
                values[6] *= half;
                values[8] *= a.Side;
                break;
            }
            case HunterState.DrawCut:
                // the point of the sword waits over the beginning of the stroke, and the body breathes under it
                return new(HunterPose.Cylinder(a.CutFrom * .6, .30, 1.18 + 0.012 * Math.Sin(clock * 5)), HunterPose.Point(a.CutFrom, .55),
                    a.CutFrom * .25 - a.CutTo * .10, a.CutFrom * .5 - a.CutTo * .15, .04, 0, .14, -.04);
            case HunterState.Cut:
                // the keys of a cut depend on its stroke: made once, when it begins
                if (cut == null || cutStroke != (a.CutFrom, a.CutTo)) (cut, cutStroke) = (Cut(a.CutFrom, a.CutTo), (a.CutFrom, a.CutTo));
                cut.Sample(t, values);
                break;
            case HunterState.Dodge:
            {
                // down and into the way, then the weight comes over the feet again
                double u = Math.Clamp(t / DuelSimulation.DodgeTime, 0, 1), deep = Math.Sin(Math.PI * Math.Min(1, 0.15 + 0.85 * u));
                return new(new(0.34, -0.20, 0.55), HunterPose.Point(-2.5, -0.1), -0.2 * deep * a.DodgeRight, 0,
                    0.80 * deep * a.DodgeForward, 0.80 * deep * a.DodgeRight, 0.12 + 0.34 * deep, 0);
            }
            case HunterState.Glare:
                Glare.Sample(t, values);
                break;
            case HunterState.Hurt:
                Hurt.Sample(t, values);
                break;
            case HunterState.Down:
                Down.Sample(t, values);
                break;
            case HunterState.Drop:
            {
                // off the edge: the arms fly out and up, the body tips forward and the knees come up, then the legs reach for the floor
                double up = Math.Sin(Math.PI * Math.Clamp(t / 0.55, 0, 1));
                return new(new(0.46, -0.02, 0.72 + 0.34 * up), HunterPose.Point(-2.3, -0.45 + 0.3 * up), 0, -0.2 * up, 0.10 + 0.22 * up, 0, 0.10 + 0.14 * up, 0);
            }
            default:
            {
                // breathing; a badly hurt hunter is bent over, breathes hard and lets the sword sink to the ground
                double breath = Math.Sin(clock * (2.2 + 2.6 * tired));
                Standing.CopyTo(values, 0);
                values[2] += (0.012 + 0.030 * tired) * breath - 0.10 * tired;
                values[4] -= 0.25 * tired;
                values[7] += 0.45 * tired + 0.09 * tired * breath;
                values[8] += 0.14 * tired;
                values[9] += 0.18 * tired + (0.012 + 0.030 * tired) * breath;
                // the knees take the fall and straighten again
                double give = Math.Clamp(1 - down / LandTime, 0, 1);
                give *= give * (3 - 2 * give);
                values[2] -= 0.22 * give;
                values[7] += 0.55 * give;
                values[9] += 0.55 * give;
                break;
            }
        }
        return From(values);
    }

    /// <summary><paramref name="tired"/> from 0, fresh, to 1, hardly able to stand.</summary>
    public HunterPose Step(double dt, in HunterAct act, double tired = 0)
    {
        clock += dt;
        down = state == HunterState.Drop && act.State != HunterState.Drop ? 0 : down + dt;
        var want = Wanted(act, tired);
        // a new move, or the same one begun again
        if (act.State != state || act.State == HunterState.Strike && (act.Side != side || act.Time < last - 1e-9))
        {
            left = HunterPose.Between(pose, want);
            state = act.State;
            since = 0;
            fade = state switch
            {
                HunterState.Strike => Math.Max(0, Math.Min(0.09, Windup - act.Time + dt)),
                HunterState.Cut => 0.10,
                HunterState.Hurt => 0.07,
                // a landing is sudden
                HunterState.Free when down == 0 => 0.07,
                HunterState.Free => 0.28,
                _ => 0.14
            };
        }
        // the same move, but the pose it asks for is suddenly another: a blow that lands takes the rules straight to its follow-through,
        // and a dodge learns its way only with its first step. The body gets there in a few pictures, not in one
        else if (act.State is HunterState.Strike or HunterState.Cut && act.Time - last > 2.5 * dt
                 || act.State == HunterState.Dodge && Math.Abs(act.DodgeForward - way.Forward) + Math.Abs(act.DodgeRight - way.Right) > 0.5)
            (left, since, fade) = (HunterPose.Between(pose, want), 0, Math.Max(Jumped, fade - since));
        way = (act.DodgeForward, act.DodgeRight);
        side = act.Side;
        last = act.Time;
        since += dt;
        double u = fade <= 0 ? 1 : Math.Clamp(since / fade, 0, 1);
        pose = want.Plus(left, 1 - u * u * (3 - 2 * u));
        return pose;
    }

    /// <summary>
    /// While a blow lands, the angle to the left of the aim at which the rules have the blade, else null. The strike sweeps its arc as
    /// <see cref="DuelSimulation.Swept"/> does, the cut runs along the drawn stroke.
    /// </summary>
    public static Vector2d? Aimed(DuelSimulation s)
    {
        if (s.State == HunterState.Strike && s.StateTime >= Windup - 1e-9 && s.StateTime <= Over + 1e-9)
        {
            double u = Math.Clamp((s.StateTime - Windup) / Active, 0.15, 1), half = DuelSimulation.StrikeArc * Math.PI / 360 * s.SwingSide;
            double a = Math.Atan2(s.Aim.y, s.Aim.x) - half + 2 * half * u;
            return new Vector2d(Math.Cos(a), Math.Sin(a));
        }
        if (s.State == HunterState.Cut && s.StateTime >= CutUp - 1e-9 && s.StateTime <= CutDown + 1e-9)
        {
            double u = Math.Clamp((s.StateTime - CutUp) / DuelSimulation.CutActive, 0, 1);
            var p = s.CutFrom + (s.CutTo - s.CutFrom) * u;
            return p.Length < 1e-6 ? null : p.Normalized;
        }
        return null;
    }

    /// <summary>
    /// The direction of the blade from <paramref name="hand"/> so that its point lies on the line from the hunter at
    /// <paramref name="at"/> towards <paramref name="aimed"/>, as far out as that reaches.
    /// </summary>
    public static Vector3d Towards(Vector3d hand, Vector2d at, Vector2d aimed, double height)
    {
        var way = aimed.Normalized;
        var from = hand.xy - at;
        // how far out on the line the point must be for the blade's length to span it
        double along = from.Dot(way), aside = from.LengthSquared - along * along, drop = height - hand.z;
        double far = along + Math.Sqrt(Math.Max(0, BladeLong * BladeLong - drop * drop - aside));
        var point = at + way * far;
        return new Vector3d(point.x - hand.x, point.y - hand.y, drop).Normalized;
    }
}

/// <summary>Where the parts of the posed hunter are in the game: x east, y north, z up.</summary>
public readonly record struct HunterRig(Vector2d At, double Heading, HunterPose Pose, double Lean, double Sink, double Bob, double Aside = 0, double Swing = 0, double Relax = 0)
{
    /// <summary>A blade carried at ease is drawn shorter than in a blow, or a hanging arm could not point it down.</summary>
    public double BladeLength => HunterMoves.BladeLong - 0.17 * Relax;

    private static Vector2d Forward(double a) => new(Math.Cos(a), Math.Sin(a));
    private static Vector2d Side(double a) => new(Math.Sin(a), -Math.Cos(a));

    /// <summary>A point beside the hunter as (right, forward, up), turned with their feet, not their body.</summary>
    public Vector3d Local(double right, double forward, double up)
    {
        var p = At + Forward(Heading) * forward + Side(Heading) * right;
        return new Vector3d(p.x, p.y, up);
    }

    /// <summary>
    /// A point of the body. The hips turn it from the belt on and the shoulders further up, above the belt it leans, and the whole
    /// body sinks when the knees bend.
    /// </summary>
    public Vector3d Body(double right, double forward, double up)
    {
        double high = Math.Clamp((up - 0.5) / 0.4, 0, 1), hips = Pose.Hips * Math.Clamp(up / 0.6, 0, 1);
        double a = Heading + hips + (Pose.Twist - hips) * high, over = Math.Max(0, up - 0.45);
        Vector2d f0 = Forward(Heading), r0 = Side(Heading);
        var p = At + Forward(a) * forward + Side(a) * right + f0 * ((Lean + Pose.LeanForward) * over) + r0 * (Pose.LeanRight * over) + f0 * Pose.Shift
            + r0 * (Aside * Math.Clamp(up / 0.5, 0, 1));
        double tip = 1 - 0.35 * (Pose.LeanForward * Pose.LeanForward + Pose.LeanRight * Pose.LeanRight);
        double z = HunterBody.Height(up <= 0.45 ? up * (1 - Pose.Crouch) : 0.45 * (1 - Pose.Crouch) + (up - 0.45) * tip);
        return new Vector3d(p.x, p.y, z - Sink * Math.Clamp(z / 0.45, 0, 1));
    }

    // the sword hand swings with its arm while the other holds the lantern still
    // at ease the arm hangs from the shoulder and turns with the chest; the hips turned into a run would drag the hand away from it
    public Vector3d Hand
    {
        get
        {
            var held = Body(Pose.Hand.x, Pose.Hand.y + 0.28 * Math.Sin(Math.Clamp(Swing, -0.45, 0.45)), Pose.Hand.z + (Pose.Hand.z > 0.9 ? Bob : 0) + 0.28 * (1 - Math.Cos(Math.Clamp(Swing, -0.45, 0.45))));
            if (Relax <= 0) return held;
            var shoulder = Body(0.19, 0, 1.10);
            double chest = Heading + Pose.Twist, out_ = Pose.Hand.x - 0.19, on = Pose.Hand.y + 0.28 * Math.Sin(Math.Clamp(Swing, -0.45, 0.45));
            var at = shoulder.xy + Side(chest) * out_ + Forward(chest) * on;
            return Vector3d.Lerp(held, new Vector3d(at.x, at.y, held.z), Relax);
        }
    }

    /// <summary>The direction of the blade; <paramref name="aimed"/> from <see cref="HunterMoves.Aimed"/> pins it to the rules' blow.</summary>
    public Vector3d Blade(Vector2d? aimed)
    {
        var hand = Hand;
        if (aimed is { } way)
        {
            double height = Math.Clamp(hand.z + HunterMoves.BladeLong * 0.6 * Pose.Blade.z, 0.3, hand.z + 0.35);
            return HunterMoves.Towards(hand, At, way, height);
        }
        var d = (Local(Pose.Blade.x, Pose.Blade.y, Pose.Blade.z) - Local(0, 0, 0)).Normalized;
        // carried low, the point stays off the floor when the knees give
        double lowest = (0.13 - hand.z) / BladeLength;
        if (d.z < lowest && lowest < 0) d = new Vector3d(d.x, d.y, 0).Normalized * Math.Sqrt(1 - lowest * lowest) + new Vector3d(0, 0, lowest);
        return Math.Abs(d.z) > 0.985 ? (d + new Vector3d(0.12, 0.05, 0)).Normalized : d;
    }

    /// <summary>The hip joint of leg 0, left, or 1.</summary>
    public Vector3d Hip(int i) => Body(i == 0 ? -0.085 : 0.085, 0, 0.64);

    /// <summary>How far the body has to come down so that the leg reaches a foot set down at <paramref name="foot"/>.</summary>
    public double Need(int i, Vector3d foot)
    {
        double reach = (HunterBody.Thigh + HunterBody.Shin) * 0.99;
        var hip = Hip(i);
        double aside = Math.Min((hip.xy - foot.xy).Length, reach * 0.8);
        return hip.z + Sink - foot.z - Math.Sqrt(reach * reach - aside * aside);
    }

    public static double Ankle => HunterBody.Height(0.075);

    /// <summary>The bones of <see cref="HunterBody"/> by the names recordings move.</summary>
    public static (Vector3d Head, Vector3d Tail)[] Bones => bones ??= new[]
    {
        HunterBody.Pelvis, HunterBody.Belly, HunterBody.Chest, HunterBody.Neck, HunterBody.Head,
        HunterBody.ArmL, HunterBody.ArmL + 1, HunterBody.ArmL + 2, HunterBody.LegL, HunterBody.LegL + 1, HunterBody.LegL + 2,
        HunterBody.ArmR, HunterBody.ArmR + 1, HunterBody.ArmR + 2, HunterBody.LegR, HunterBody.LegR + 1, HunterBody.LegR + 2,
    }.Select(i => HunterBody.Rest[i]).ToArray();

    private static (Vector3d Head, Vector3d Tail)[]? bones;

    /// <summary>Where each foot belongs, as (right, forward): a blow steps out with the sword's foot.</summary>
    public static void Stance(HunterState state, Span<Vector2d> home)
    {
        var (left, right) = state switch
        {
            HunterState.Strike => (new Vector2d(-0.16, -0.17), new Vector2d(0.14, 0.24)),
            HunterState.Cut => (new Vector2d(-0.17, -0.22), new Vector2d(0.14, 0.32)),
            HunterState.DrawCut => (new Vector2d(-0.16, 0.14), new Vector2d(0.18, -0.14)),
            HunterState.Drop => (new Vector2d(-0.14, 0.14), new Vector2d(0.15, -0.08)),
            HunterState.Glare => (new Vector2d(-0.14, 0.18), new Vector2d(0.17, -0.18)),
            HunterState.Free => (new Vector2d(-0.14, 0.09), new Vector2d(0.12, -0.04)),
            HunterState.Hurt or HunterState.Down => (new Vector2d(-0.20, 0.08), new Vector2d(0.18, -0.24)),
            _ => (new Vector2d(-0.13, 0), new Vector2d(0.13, 0))
        };
        home[0] = left;
        home[1] = right;
    }
}

/// <summary>The joints of the two arms: shoulder, elbow, wrist and the closed fist. It holds no Godot types, so the tests can limit them.</summary>
public readonly record struct HunterArm(Vector3d Shoulder, Vector3d Elbow, Vector3d Wrist, Vector3d Fist)
{
    /// <summary>The length of upper arm and forearm as the arm is posed.</summary>
    public const double Part = 0.31;
    private const double Grip = HunterBody.ArmHalf - 0.22;

    /// <summary>Where the lantern hangs: beside the left hip, clear of the coat, and at <paramref name="eye"/> when it is raised.</summary>
    public static Vector3d Lantern(in HunterRig rig, Vector3d eye, double raised)
    {
        var side = rig.Body(-0.44, 0.13, 0.90); // it turns with the chest, not with the hips turned into a run
        return Vector3d.Lerp(new Vector3d(side.x, side.y, 0.62), eye, raised);
    }

    /// <summary>The arm that holds the lantern by its bow at <paramref name="top"/>.</summary>
    public static HunterArm Left(in HunterRig rig, double bob, Vector3d top)
    {
        Vector3d right = rig.Local(1, 0, 0) - rig.Local(0, 0, 0), ahead = rig.Local(0, 1, 0) - rig.Local(0, 0, 0);
        var shoulder = rig.Body(-0.19, 0, 1.10 + bob);
        var elbow = Limb.Bend(shoulder, top, Part, Part, shoulder - right * 0.15 - ahead * 0.5 - Vector3d.AxisZ * 0.6);
        return new(shoulder, elbow, top - (top - elbow).Normalized * Grip, top);
    }

    /// <summary>
    /// The sword arm. At ease the elbow points back and stays by the body, and the wrist gives way towards the grip, so that the fist
    /// lies round a blade that points down and ahead.
    /// </summary>
    public static HunterArm Right(in HunterRig rig, double bob, Vector3d fist, Vector3d blade)
    {
        Vector3d right = rig.Local(1, 0, 0) - rig.Local(0, 0, 0), ahead = rig.Local(0, 1, 0) - rig.Local(0, 0, 0);
        var shoulder = rig.Body(0.19, 0, 1.10 + bob);
        var hint = Vector3d.Lerp(right * 0.5 - ahead * 0.7, right * 0.12 - ahead * 0.8 - Vector3d.AxisZ * 0.3, rig.Relax);
        var elbow = Limb.Bend(shoulder, fist, Part, Part, shoulder + hint);
        var way = (fist - elbow).Normalized;
        var across = way - blade * way.Dot(blade);
        if (across.Length > 1e-6)
        {
            across.Normalize();
            double angle = Math.Acos(Math.Clamp(way.Dot(across), -1, 1));
            if (angle > 1e-6)
            {
                double u = Math.Min(angle, 0.45) * rig.Relax / angle;
                way = (way * (1 - u) + across * u).Normalized;
            }
        }
        return new(shoulder, elbow, fist - way * Grip, fist);
    }
}

/// <summary>Where the middle joint of a limb of two lengths lies, bent towards a hint.</summary>
public static class Limb
{
    public static Vector3d Bend(Vector3d root, Vector3d end, double l1, double l2, Vector3d hint)
    {
        var d = end - root;
        double len = Math.Clamp(d.Length, 0.05, (l1 + l2) * 0.999);
        d.Normalize();
        double c = Math.Clamp((l1 * l1 + len * len - l2 * l2) / (2 * l1 * len), -1, 1);
        var h = hint - root;
        h -= d * h.Dot(d);
        if (h.Length < 1e-6) h = new Vector3d(0, 0, -1);
        h.Normalize();
        return root + d * (c * l1) + h * (Math.Sqrt(1 - c * c) * l1);
    }
}
