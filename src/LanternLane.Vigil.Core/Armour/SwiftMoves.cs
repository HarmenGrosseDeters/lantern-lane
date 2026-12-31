using g3;
using LanternLane.Vigil.Core.Exact;

namespace LanternLane.Vigil.Core.Armour;

/// <summary>The postures and times of the fast fight. Hands are in the fighter's own (right, forward, up); yaw turns the blade to the left of straight ahead.</summary>
public static class SwiftMoves
{
    private static Vector3d V(double right, double forward, double up) => new(right, forward, up);
    private static Vector3d Way(double yaw, double pitch) => Pose.Way(yaw, pitch);

    // ---------------------------------------------------------------- the hunter

    public static readonly Pose HunterRest = new(V(0.32, 0.12, 0.84), Pose.Towards(0.12, 0.80, -0.50), Crouch: 0.06, Lean: 0.05);
    public static readonly Pose HunterDodge = new(V(0.36, -0.05, 0.86), Way(-2.6, -0.05), Crouch: 0.62, Lean: 0.22, FootL: 0.26, FootR: -0.24);
    public static readonly Pose HunterGlare = new(V(0.38, -0.06, 0.86), Way(-0.9, -0.5), Crouch: 0.10, Lean: 0.02, FootL: 0.24, FootR: -0.18, Twist: -0.25);
    public static readonly Pose HunterReel = new(V(0.42, 0.02, 0.90), Way(-0.9, -0.5), Crouch: 0.22, Lean: -0.16, Twist: 0.30);
    public static readonly Pose HunterDown = new(V(0.40, 0.15, 0.62), Way(-0.6, -0.7), Crouch: 1, Lean: 0.35);

    /// <summary>How high the hunter can strike, and how low.</summary>
    public const double Highest = 1.85, Lowest = 0.30;

    /// <summary>A quick cut from the right or the left to the height one looks at.</summary>
    public static SwiftData Quick(bool fromRight, double height)
    {
        var (hand, pitch, crouch) = Reach(height);
        return fromRight
            ? new(0.20, 0.12, 0.30, 8, 0.55,
                new Pose(V(0.42, -0.04, hand + 0.06), Way(-2.2, pitch + 0.25), crouch * 0.6, 0.02, 0.10, -0.16, Twist: -0.65),
                new Pose(V(0.18, 0.44, hand), Way(-0.05, pitch), crouch, 0.13, 0.34, -0.20, Twist: 0.10),
                new Pose(V(-0.14, 0.36, hand - 0.03), Way(1.75, pitch * 0.6), crouch, 0.12, 0.34, -0.20, Twist: 0.65))
            : new(0.17, 0.12, 0.32, 8, 0.50,
                new Pose(V(-0.14, 0.28, hand + 0.05), Way(2.2, pitch + 0.20), crouch * 0.6, 0.05, 0.20, -0.16, Twist: 0.60),
                new Pose(V(0.14, 0.45, hand), Way(0.05, pitch), crouch, 0.13, 0.16, 0.24, Twist: 0.05),
                new Pose(V(0.44, 0.18, hand - 0.03), Way(-1.70, pitch * 0.6), crouch, 0.10, 0.10, 0.30, Twist: -0.55));
    }

    /// <summary>The heavy cut: from high on the right down through the height one looks at to the left.</summary>
    public static SwiftData Heavy(double height)
    {
        var (hand, pitch, crouch) = Reach(height);
        return new(0.46, 0.13, 0.46, 18, 0.95,
            new Pose(V(0.34, -0.08, 1.46), Way(-2.75, 0.75), 0.04, -0.06, 0.08, -0.22, Twist: -0.70),
            new Pose(V(0.16, 0.45, hand + 0.04), Way(0.0, pitch + 0.04), crouch, 0.18, 0.40, -0.26, Twist: 0.10),
            new Pose(V(-0.16, 0.32, Math.Max(0.62, hand - 0.26)), Way(1.35, pitch - 0.45), Math.Min(1, crouch + 0.12), 0.24, 0.42, -0.28, Twist: 0.75));
    }

    /// <summary>Hand, slope of the blade and bend of the knees that bring the outer half of the blade to this height.</summary>
    private static (double Hand, double Pitch, double Crouch) Reach(double height)
    {
        height = Math.Clamp(height, Lowest, Highest);
        double crouch = Math.Clamp((0.95 - height) / 0.65, 0, 1) * 0.42, hand = Math.Clamp(height, 0.86, 1.34);
        // the knees lower the hand as well
        double pitch = Math.Asin(Math.Clamp((height - (hand - 0.36 * crouch)) / 0.80, -0.85, 0.85));
        return (hand, pitch, crouch);
    }

    // ---------------------------------------------------------------- the guard, both hands on a long sword

    public static readonly Pose GuardRest = new(V(0.16, 0.30, 0.92), Pose.Towards(-0.25, 0.62, 0.74), Crouch: 0.05, Lean: 0.03, Twist: -0.10);
    /// <summary>The sword upright before the face: he has understood something.</summary>
    public static readonly Pose GuardInsight = new(V(0.04, 0.36, 1.12), Way(0, 1.52), Crouch: 0, Lean: -0.05);
    public static readonly Pose GuardReel = new(V(0.36, 0.20, 0.74), Way(-0.8, -0.55), Crouch: 0.35, Lean: 0.20, FootL: -0.10, FootR: 0.20, Twist: -0.35);
    public static readonly Pose GuardDown = new(V(0.30, 0.25, 0.50), Way(-0.4, -0.5), Crouch: 1, Lean: 0.45);

    // each wind-up is its own outline: level behind the right shoulder, level behind the left one, upright over the head, drawn back at the hip
    private static readonly SwiftData Sweep = new(0.66, 0.16, 0.62, 22, 0.55,
        new Pose(V(0.42, -0.02, 1.12), Way(-2.45, 0.12), 0.10, 0.00, 0.06, -0.24, Twist: -0.85),
        new Pose(V(0.12, 0.46, 0.96), Way(0.0, -0.10), 0.12, 0.14, 0.34, -0.22, Twist: 0.05),
        new Pose(V(-0.16, 0.32, 0.92), Way(1.95, -0.08), 0.14, 0.14, 0.36, -0.22, Twist: 0.80));

    private static readonly SwiftData Backhand = new(0.58, 0.16, 0.66, 20, 0.50,
        new Pose(V(-0.16, 0.22, 1.10), Way(2.45, 0.15), 0.10, 0.02, 0.22, -0.10, Twist: 0.85),
        new Pose(V(0.12, 0.46, 0.92), Way(0.0, -0.12), 0.14, 0.14, 0.12, 0.30, Twist: 0.0),
        new Pose(V(0.44, 0.16, 0.90), Way(-1.95, -0.08), 0.14, 0.12, 0.08, 0.34, Twist: -0.75));

    private static readonly SwiftData Chop = new(0.82, 0.15, 0.80, 32, 0.70,
        new Pose(V(0.08, 0.06, 1.62), Way(Math.PI - 0.15, 0.95), 0.00, -0.10, 0.06, -0.20, Twist: -0.20),
        new Pose(V(0.08, 0.40, 1.44), Way(0.0, 0.55), 0.08, 0.12, 0.34, -0.22),
        new Pose(V(0.06, 0.46, 0.84), Way(0.0, -0.42), 0.30, 0.26, 0.42, -0.26, Twist: 0.10));

    private static readonly SwiftData Thrust = new(0.72, 0.17, 0.74, 26, 1.75,
        new Pose(V(0.34, -0.16, 0.92), Way(0.0, 0.04), 0.22, -0.02, 0.24, -0.26, Twist: -0.70),
        new Pose(V(0.20, 0.30, 1.00), Way(0.0, -0.02), 0.20, 0.16, 0.42, -0.30, Twist: -0.10),
        new Pose(V(0.10, 0.48, 1.00), Way(0.0, -0.04), 0.24, 0.28, 0.52, -0.36, Twist: 0.35));

    public static SwiftData Of(SwiftBlow blow) => blow switch
    {
        SwiftBlow.Sweep => Sweep, SwiftBlow.Backhand => Backhand, SwiftBlow.Chop => Chop, SwiftBlow.Thrust => Thrust,
        _ => throw new ArgumentOutOfRangeException(nameof(blow))
    };

    /// <summary>Where he holds the sword to cover the place that is struck again and again.</summary>
    public static Pose Cover(Plate plate) => plate switch
    {
        Plate.Helm => new(V(0.22, 0.34, 1.30), Way(1.35, 0.35), 0.02, -0.02, Twist: 0.10),
        Plate.Breast => new(V(0.20, 0.38, 1.02), Way(0.95, 0.65), 0.05, 0.00, Twist: 0.10),
        Plate.Belt => new(V(0.22, 0.38, 0.84), Way(1.25, 0.25), 0.10, 0.04, Twist: 0.10),
        Plate.ArmL => new(V(-0.08, 0.38, 0.94), Way(0.9, 1.05), 0.05, 0.02, Twist: 0.40),
        Plate.ArmR => new(V(0.30, 0.34, 0.90), Way(-0.5, 1.15), 0.05, 0.02, Twist: -0.45),
        _ => new(V(plate == Plate.LegL ? -0.04 : 0.26, 0.38, 0.84), Way(plate == Plate.LegL ? 0.5 : -0.1, -0.95), 0.20, 0.08)
    };

    /// <summary>The long sword, and the gauntlet that is left without it.</summary>
    public static readonly BladeShape LongSword = new(1.38, 0, 0.030), Gauntlet = new(0.30, 0, 0.045);
}
