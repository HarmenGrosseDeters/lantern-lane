using g3;

namespace LanternLane.Vigil.Core.Exact;

/// <summary>The rigid parts of a fighter. The names are those of the drawn figure's bones; left is the fighter's own left.</summary>
public enum Part
{
    Pelvis, Belly, Chest, Neck, Head,
    UpperArmL, ForearmL, HandL, UpperArmR, ForearmR, HandR,
    ThighL, ShinL, FootL, ThighR, ShinR, FootR,
}

/// <summary>What a blow struck, as far as it matters to the rules.</summary>
public enum Region { Head, Torso, Arm, Leg }

/// <summary>
/// The shape of a blade, from the grip: how long it is, how far its point is bent off the straight line (up, when it points
/// ahead) and half its width. What is hit and what is drawn both follow it.
/// </summary>
public sealed record BladeShape(double Long, double Curve, double HalfWidth)
{
    /// <summary>A hunting sabre: slightly curved, one edge.</summary>
    public static readonly BladeShape Sabre = new(Body.BladeLong, 0.09, Body.BladeHalfWidth);
}

/// <summary>
/// A posture as few numbers, in the fighter's own (right, forward, up): where the sword hand is and where the blade points from it,
/// how deep the knees are bent, how far the shoulders lean forward and where the two feet stand before or behind the hips.
/// Of the whole body: how far it has turned head over heels (forwards), how high it is off the ground and how far the legs are
/// drawn up. Twist turns the shoulders against the hips, to the left.
/// </summary>
public readonly record struct Pose(Vector3d Hand, Vector3d Blade, double Crouch = 0, double Lean = 0, double FootL = 0.18, double FootR = -0.12,
    double Turn = 0, double Rise = 0, double Tuck = 0, double Twist = 0)
{
    public static Pose Mix(in Pose a, in Pose b, double t)
    {
        var blade = a.Blade * (1 - t) + b.Blade * t;
        return new(Vector3d.Lerp(a.Hand, b.Hand, t), blade.Length > 1e-6 ? blade.Normalized : b.Blade,
            a.Crouch + (b.Crouch - a.Crouch) * t, a.Lean + (b.Lean - a.Lean) * t,
            a.FootL + (b.FootL - a.FootL) * t, a.FootR + (b.FootR - a.FootR) * t,
            a.Turn + (b.Turn - a.Turn) * t, a.Rise + (b.Rise - a.Rise) * t, a.Tuck + (b.Tuck - a.Tuck) * t, a.Twist + (b.Twist - a.Twist) * t);
    }

    public static Vector3d Towards(double right, double forward, double up) => new Vector3d(right, forward, up).Normalized;

    /// <summary>A direction from yaw (to the left of straight ahead) and pitch.</summary>
    public static Vector3d Way(double yaw, double pitch) => new(-Math.Sin(yaw) * Math.Cos(pitch), Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(pitch));
}

/// <summary>
/// The body of a fighter in one posture: where every part is, in the world. The duel runs along x; a fighter faces +x or -x.
/// The parts are what a blade can hit, and what the display draws, so a blow counts where it is seen.
/// </summary>
public sealed class Body
{
    public const int Parts = 17;
    /// <summary>The blade, from just above the fist to the point.</summary>
    public const double BladeFrom = 0.07, BladeLong = 1.02, BladeHalfWidth = 0.022;
    public const int BladePieces = 8;
    /// <summary>How far from the wrist the middle of the fist is, where the grip passes.</summary>
    public const double GripIn = 0.06;

    /// <summary>Radius of each part at its near and far end, from the drawn hunter.</summary>
    public static readonly (double From, double To)[] Radius =
    {
        (0.150, 0.135), (0.125, 0.130), (0.140, 0.150), (0.062, 0.058), (0.092, 0.085),
        (0.046, 0.043), (0.043, 0.033), (0.036, 0.030), (0.046, 0.043), (0.043, 0.033), (0.036, 0.030),
        (0.074, 0.050), (0.056, 0.040), (0.042, 0.032), (0.074, 0.050), (0.056, 0.040), (0.042, 0.032),
    };

    private const double Hips = 0.79, UpperArm = 0.238, Forearm = 0.248, Hand = 0.11, Thigh = 0.342, Shin = 0.366, Ankle = 0.085;

    /// <summary>Head and tail of every part, in the world.</summary>
    public readonly (Vector3d Head, Vector3d Tail)[] Bones = new (Vector3d, Vector3d)[Parts];
    public Vector3d BladeBase { get; private set; }
    public Vector3d BladeTip { get; private set; }
    /// <summary>How the blade is shaped.</summary>
    public BladeShape Shape { get; set; } = BladeShape.Sabre;
    /// <summary>How much larger than the hunter this one is. The blade keeps its own length.</summary>
    public double Size { get; init; } = 1;
    /// <summary>Where the left hand is, in the fighter's own (right, forward, up): at the side, or at what it carries.</summary>
    public Vector3d Left { get; set; } = new(-0.30, 0.12, 0.82);
    /// <summary>How far each foot is from where the posture puts it, while walking.</summary>
    public Vector3d StepL { get; set; }
    public Vector3d StepR { get; set; }
    private Vector3d bend;

    /// <summary>A point of the blade: 0 where it leaves the guard, 1 its point.</summary>
    public Vector3d Blade(double u) => Vector3d.Lerp(BladeBase, BladeTip, u) - bend * (u - u * u);

    /// <summary>Across the blade, to give it width.</summary>
    public Vector3d BladeSide { get; private set; }
    public Vector3d Right { get; private set; }
    private Vector3d shoulders;

    /// <summary>To the right, as this part has it: chest and arms turn with the shoulders.</summary>
    public Vector3d RightOf(Part p) => p is >= Part.Chest and <= Part.HandR ? shoulders : Right;

    /// <summary>The posture at a place of the floor, looking along <paramref name="heading"/> (radians, 0 is east, to the left is more).</summary>
    public void Stand(in Pose pose, Vector2d at, double heading)
    {
        Set(pose, 0, 1);
        double c = Math.Cos(heading), s = Math.Sin(heading);
        Vector3d Way(Vector3d v) => new(v.x * c - v.y * s, v.x * s + v.y * c, v.z);
        Vector3d To(Vector3d p) => Way(p * Size) + new Vector3d(at.x, at.y, 0);
        // the blade is no longer on a larger body: it is carried to the fist as it is
        var grip = BladeBase - Along * BladeFrom;
        Vector3d Carried(Vector3d p) => To(grip) + Way(p - grip);
        (BladeBase, BladeTip) = (Carried(BladeBase), Carried(BladeTip));
        for (int p = 0; p < Parts; p++) Bones[p] = (To(Bones[p].Head), To(Bones[p].Tail));
        (Right, shoulders, BladeSide, bend, Along) = (Way(Right), Way(shoulders), Way(BladeSide), Way(bend), Way(Along));
    }

    /// <summary>The way the blade leaves the fist.</summary>
    public Vector3d Along { get; private set; }

    public void Set(in Pose pose, double x, int facing)
    {
        Right = new Vector3d(0, -facing, 0);
        double cos = Math.Cos(pose.Twist), sin = Math.Sin(pose.Twist);
        shoulders = pose.Twist == 0 ? Right : new Vector3d(facing * sin, -facing * cos, 0);
        double crouch = pose.Crouch, drop = 0.36 * crouch, lean = pose.Lean + 0.22 * crouch;
        Vector3d At(double right, double forward, double up) => new(x + facing * forward, -facing * right, up);
        // the torso bows forward from the hips; lower when ducking
        Vector3d Torso(double right, double up) => At(right, lean * Math.Max(0, up - Hips) / 0.45, up - drop - 0.08 * crouch * Math.Max(0, up - Hips) / 0.6);
        Bones[(int)Part.Pelvis] = (Torso(0, 0.74), Torso(0, 0.937));
        Bones[(int)Part.Belly] = (Torso(0, 0.937), Torso(0, 1.06));
        Bones[(int)Part.Chest] = (Torso(0, 1.06), Torso(0, 1.24));
        Bones[(int)Part.Neck] = (Torso(0, 1.28), Torso(0, 1.355));
        Bones[(int)Part.Head] = (Torso(0, 1.375), Torso(0, 1.45));

        var hand = At(pose.Hand.x, pose.Hand.y, pose.Hand.z - drop);
        Vector3d Shoulder(double side) => Torso(side * cos, 1.23) + new Vector3d(facing * side * sin, 0, 0);
        var shoulderR = Shoulder(0.19);
        var wrist = Arm(Part.UpperArmR, shoulderR, hand, Right * 0.6 - new Vector3d(facing * 0.9, 0, 1));
        var shoulderL = Shoulder(-0.19);
        Arm(Part.UpperArmL, shoulderL, At(Left.x, Left.y, Left.z - drop), -Right - new Vector3d(facing, 0, 0));

        for (int side = 0; side < 2; side++)
        {
            double s = side == 0 ? -1 : 1, foot = side == 0 ? pose.FootL : pose.FootR;
            var hip = At(0.085 * s, 0, Hips - drop);
            var step = side == 0 ? StepL : StepR;
            var ankle = At(0.14 * s + step.x, foot + step.y, Ankle + 0.32 * pose.Tuck + step.z);
            var knee = Bend(hip, ankle, Thigh, Shin, At(0.14 * s, foot + step.y + 1, 0.5));
            int i = side == 0 ? (int)Part.ThighL : (int)Part.ThighR;
            Bones[i] = (hip, knee);
            Bones[i + 1] = (knee, knee + (ankle - knee).Normalized * Shin);
            Bones[i + 2] = (Bones[i + 1].Tail, Bones[i + 1].Tail + new Vector3d(facing * 0.15, 0, -0.04));
        }

        var way = (At(pose.Blade.x, pose.Blade.y, pose.Blade.z) - At(0, 0, 0)).Normalized;
        // the hand turns across the grip as far as a wrist lets it, and the grip runs through the middle of the fist
        var arm = (wrist - Bones[(int)Part.ForearmR].Head).Normalized;
        var across0 = arm - way * (0.7 * arm.Dot(way));
        var knuckles = across0.Length > 0.1 ? across0.Normalized : arm;
        Bones[(int)Part.HandR] = (wrist, wrist + knuckles * Hand * 0.6);
        var grip = wrist + knuckles * GripIn;
        // the curve lies in the plane the fighters are seen in, at right angles to the blade
        double forward = way.x * facing;
        bend = new Vector3d(-way.z * facing, 0, forward) * Shape.Curve;
        Along = way;
        BladeBase = grip + way * BladeFrom;
        BladeTip = grip + way * Shape.Long + bend * 0.5;
        var width = bend.Length > 0.3 * Shape.Curve && Shape.Curve > 0 ? bend : way.Cross(new Vector3d(0, 0, 1));
        if (width.Length < 0.2 * Math.Max(Shape.Curve, 0.02)) width = way.Cross(Right);
        BladeSide = width.Normalized;
        Whole(pose, x, facing);
    }

    private const double Middle = 0.55;
    private double pivot, spin, raise, ahead = 1;

    /// <summary>Turns and lifts a finished posture as a whole: a roll keeps touching the ground, a jump leaves it.</summary>
    private void Whole(in Pose pose, double x, int facing)
    {
        (pivot, spin, raise, ahead) = (x, pose.Turn, 0, facing);
        if (spin == 0 && pose.Rise == 0) return;
        if (spin != 0)
        {
            double lowest = double.MaxValue;
            for (int p = 0; p < Parts; p++)
            {
                lowest = Math.Min(lowest, Moved(Bones[p].Head).z - Radius[p].From);
                lowest = Math.Min(lowest, Moved(Bones[p].Tail).z - Radius[p].To);
            }
            raise = -lowest;
        }
        raise += pose.Rise;
        for (int p = 0; p < Parts; p++) Bones[p] = (Moved(Bones[p].Head), Moved(Bones[p].Tail));
        (BladeBase, BladeTip) = (Moved(BladeBase), Moved(BladeTip));
        // a blade tumbling along scrapes over the floor, not through it; it neither strikes nor stops anything just then
        if (spin != 0) (BladeBase, BladeTip) = (OnFloor(BladeBase), OnFloor(BladeTip));
        BladeSide = Turned(BladeSide).Normalized;
        bend = Turned(bend);
    }

    private Vector3d Turned(Vector3d way) => Moved(way + new Vector3d(pivot, 0, Middle)) - new Vector3d(pivot, 0, Middle + raise);

    private static Vector3d OnFloor(Vector3d p) => new(p.x, p.y, Math.Max(p.z, 0.02));

    /// <summary>Where the turn and the lift of the whole body take a point.</summary>
    private Vector3d Moved(Vector3d p)
    {
        double c = Math.Cos(spin), s = Math.Sin(spin), along = (p.x - pivot) * ahead, up = p.z - Middle;
        return new(pivot + ahead * (along * c + up * s), p.y, Middle + up * c - along * s + raise);
    }

    private Vector3d Arm(Part upper, Vector3d shoulder, Vector3d target, Vector3d hint)
    {
        var to = target - shoulder;
        double reach = (UpperArm + Forearm) * 0.995;
        if (to.Length > reach) target = shoulder + to.Normalized * reach;
        var elbow = Bend(shoulder, target, UpperArm, Forearm, shoulder + hint);
        var wrist = elbow + (target - elbow).Normalized * Forearm;
        Bones[(int)upper] = (shoulder, elbow);
        Bones[(int)upper + 1] = (elbow, wrist);
        Bones[(int)upper + 2] = (wrist, wrist + (wrist - elbow).Normalized * Hand * 0.6);
        return wrist;
    }

    /// <summary>Two bones in space: the joint bends towards <paramref name="hint"/>.</summary>
    private static Vector3d Bend(Vector3d root, Vector3d end, double l1, double l2, Vector3d hint)
    {
        var d = end - root;
        double len = Math.Clamp(d.Length, Math.Abs(l1 - l2) + 0.01, (l1 + l2) * 0.999);
        d.Normalize();
        double c = Math.Clamp((l1 * l1 + len * len - l2 * l2) / (2 * l1 * len), -1, 1);
        var h = hint - root;
        h -= d * h.Dot(d);
        if (h.Length < 1e-6) h = d.Cross(new Vector3d(0, 1, 0));
        h.Normalize();
        return root + d * (c * l1) + h * (Math.Sqrt(1 - c * c) * l1);
    }

    /// <summary>The points of the blade's strip, two for each of its cross sections.</summary>
    public void BladePoints(Vector3d[] into)
    {
        for (int i = 0; i <= BladePieces; i++)
        {
            var p = Blade((double)i / BladePieces);
            // the point of the blade is pointed
            double half = i == BladePieces ? Shape.HalfWidth * 0.25 : Shape.HalfWidth;
            into[2 * i] = p - BladeSide * half;
            into[2 * i + 1] = p + BladeSide * half;
        }
    }

    public static Region RegionOf(Part p) => p switch
    {
        Part.Head or Part.Neck => Region.Head,
        Part.Pelvis or Part.Belly or Part.Chest => Region.Torso,
        >= Part.ThighL => Region.Leg,
        _ => Region.Arm
    };
}
