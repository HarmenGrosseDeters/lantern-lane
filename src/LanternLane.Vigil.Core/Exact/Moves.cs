namespace LanternLane.Vigil.Core.Exact;

/// <summary>The four blows: a cut across at the neck, one at the shins, a thrust, and a chop from above.</summary>
public enum BlowKind { None, High, Low, Thrust, Chop }

/// <summary>Where the blade is held to stop a blow.</summary>
public enum GuardKind { None, High, Middle, Low }

/// <summary>One blow: how long it shows itself, how long it strikes and how long the striker is open afterwards.</summary>
public sealed record BlowData(double Windup, double Strike, double Recovery, double Damage, Pose Ready, Pose Middle, Pose End);

/// <summary>The postures of the duel.</summary>
public static class Moves
{
    private static g3.Vector3d V(double right, double forward, double up) => new(right, forward, up);
    private static g3.Vector3d Way(double yaw, double pitch) => Pose.Way(yaw, pitch);

    /// <summary>At ease the sword arm hangs by the body and the blade points low ahead: in the way of no blow that would reach.</summary>
    public static readonly Pose Guard = new(V(0.30, 0.05, 0.80), Pose.Towards(0.15, 0.72, -0.66));

    /// <summary>Rolled up, the blade along the back.</summary>
    public static readonly Pose Curled = new(V(0.30, 0.10, 0.86), Way(Math.PI, 0.3), Crouch: 1, Lean: 0.42, FootL: 0.22, FootR: -0.02, Tuck: 0.35);

    /// <summary>In the air, the blade held back and high.</summary>
    public static readonly Pose Aloft = new(V(0.38, -0.02, 1.20), Way(Math.PI, 0.35), Crouch: 0.35, Lean: 0.08, FootL: 0.20, FootR: -0.06);

    // each wind-up is its own outline from the side: level behind the neck, down behind the legs, drawn back, up behind the head
    public static readonly BlowData High = new(0.60, 0.20, 0.55, 30,
        new Pose(V(0.30, -0.10, 1.38), Way(Math.PI, 0.20)),
        new Pose(V(0.20, 0.45, 1.25), Way(0.0, 0.0), Lean: 0.10, FootL: 0.34),
        new Pose(V(-0.10, 0.36, 1.23), Way(1.8, -0.05), Lean: 0.08, FootL: 0.34));

    public static readonly BlowData Low = new(0.60, 0.20, 0.55, 30,
        new Pose(V(0.36, -0.08, 0.80), Way(Math.PI, -0.50), Crouch: 0.30),
        new Pose(V(0.20, 0.45, 0.78), Way(0.0, -0.66), Crouch: 0.35, Lean: 0.14, FootL: 0.36),
        new Pose(V(-0.12, 0.36, 0.80), Way(1.8, -0.55), Crouch: 0.30, Lean: 0.10, FootL: 0.36));

    public static readonly BlowData Thrust = new(0.55, 0.14, 0.60, 34,
        new Pose(V(0.24, -0.18, 1.05), Way(0.0, 0.02), Lean: -0.06),
        new Pose(V(0.16, 0.34, 1.16), Way(0.0, 0.0), Lean: 0.16, FootL: 0.40),
        new Pose(V(0.10, 0.62, 1.18), Way(0.0, 0.0), Crouch: 0.10, Lean: 0.26, FootL: 0.55));

    public static readonly BlowData Chop = new(0.70, 0.18, 0.65, 34,
        new Pose(V(0.14, 0.00, 1.66), Way(Math.PI, 0.60), Lean: -0.05),
        new Pose(V(0.12, 0.34, 1.56), Way(0.0, 0.70), Lean: 0.10, FootL: 0.34),
        new Pose(V(0.10, 0.46, 1.00), Way(0.0, -0.55), Crouch: 0.12, Lean: 0.20, FootL: 0.38));

    public static BlowData Of(BlowKind kind) => kind switch
    {
        BlowKind.High => High, BlowKind.Low => Low, BlowKind.Thrust => Thrust, BlowKind.Chop => Chop,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static readonly Pose[] Guards =
    {
        Guard,
        // high: the arm out before the shoulder, the blade upright; stops the chop and the cut at the neck
        new(V(-0.20, 0.52, 1.25), Pose.Towards(-0.310, 0.154, 0.938)),
        // middle: upright on the left side; stops the thrust and the cut at the neck
        new(V(-0.17, 0.32, 1.01), Pose.Towards(-0.358, -0.216, 0.908)),
        // low: the point down before the shins; stops the low cut
        new(V(-0.13, 0.31, 0.86), Pose.Towards(-0.489, 0.420, -0.765), Crouch: 0.20),
    };

    public static Pose Of(GuardKind kind) => Guards[(int)kind];

    /// <summary>Whether a guard is at the right height for a blow. Held in time, such a guard always stops it.</summary>
    public static bool Answers(GuardKind guard, BlowKind blow) => guard switch
    {
        GuardKind.High => blow is BlowKind.Chop or BlowKind.High,
        GuardKind.Middle => blow is BlowKind.Thrust or BlowKind.High,
        GuardKind.Low => blow is BlowKind.Low,
        _ => false
    };
}
