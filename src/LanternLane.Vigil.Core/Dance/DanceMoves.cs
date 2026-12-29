using g3;
using LanternLane.Vigil.Core.Exact;

namespace LanternLane.Vigil.Core.Dance;

/// <summary>
/// Postures and attack planes for the 3D Geometric Sword Dance.
/// Guard uses Size = 1.22 (world z = (localZ - 0.36 * Crouch) * 1.22; blade length stays 1.38 m).
///   - HighSweep / HighBackhand: z ~ 1.34-1.38 m (cleared by HunterDuck, top ~ 1.09 m)
///   - LowSweep: z ~ 0.34-0.38 m (cleared by HunterHop, feet ~ 0.69 m)
///   - Thrust: z ~ 1.03 m straight centreline (cleared by curved SlipLeft / SlipRight)
///   - OverheadChop: vertical centreline cleave (cleared by curved SlipLeft / SlipRight or timed Deflect)
/// </summary>
public static class DanceMoves
{
    private static Vector3d V(double right, double forward, double up) => new(right, forward, up);
    private static Vector3d Way(double yaw, double pitch) => Pose.Way(yaw, pitch);

    // ---------------------------------------------------------------- Hunter poses

    public static readonly Pose HunterRest = new(V(0.30, 0.14, 0.86), Pose.Towards(0.10, 0.78, -0.44), Crouch: 0.08, Lean: 0.06);
    public static readonly Pose HunterGuard = new(V(0.12, 0.38, 1.06), Way(0.75, 0.72), Crouch: 0.14, Lean: 0.06, FootL: 0.24, FootR: -0.18, Twist: 0.25);
    public static readonly Pose HunterDeflect = new(V(0.24, 0.46, 1.24), Way(0.35, 1.05), Crouch: 0.10, Lean: 0.12, FootL: 0.28, FootR: -0.20, Twist: 0.45);
    public static readonly Pose HunterSlipLeft = new(V(0.34, -0.06, 0.88), Way(-2.35, 0.05), Crouch: 0.24, Lean: 0.18, FootL: 0.22, FootR: -0.20, Twist: 0.88);
    public static readonly Pose HunterSlipRight = new(V(0.28, -0.08, 0.88), Way(-2.65, 0.08), Crouch: 0.24, Lean: 0.18, FootL: -0.18, FootR: 0.24, Twist: -0.88);
    public static readonly Pose HunterDuck = new(V(0.34, 0.08, 0.80), Way(-2.20, -0.15), Crouch: 1.0, Lean: 0.36, FootL: 0.26, FootR: -0.26, Twist: 0.20);
    public static readonly Pose HunterHop = new(V(0.30, 0.14, 0.96), Way(-1.90, -0.18), Crouch: 0.08, Lean: 0.14, FootL: 0.12, FootR: -0.12, Rise: 0.38, Tuck: 0.96);
    public static readonly Pose HunterReel = new(V(0.40, 0.02, 0.88), Way(-0.95, -0.45), Crouch: 0.22, Lean: -0.16, Twist: 0.28);
    public static readonly Pose HunterStaggered = new(V(0.36, 0.16, 0.78), Way(-0.70, -0.65), Crouch: 0.48, Lean: 0.20, Twist: -0.25);
    public static readonly Pose HunterDown = new(V(0.40, 0.15, 0.62), Way(-0.6, -0.7), Crouch: 1.0, Lean: 0.35);

    // ---------------------------------------------------------------- Hunter blows

    private static readonly DanceBlowData QuickR = new(0.15, 0.10, 0.24, 14, 9, 0.50,
        new Pose(V(0.42, -0.04, 1.08), Way(-2.25, 0.18), 0.10, 0.04, 0.12, -0.18, Twist: -0.62),
        new Pose(V(0.16, 0.46, 1.04), Way(-0.04, 0.06), 0.14, 0.15, 0.32, -0.20, Twist: 0.12),
        new Pose(V(-0.14, 0.36, 1.00), Way(1.70, -0.02), 0.14, 0.14, 0.32, -0.20, Twist: 0.62));

    private static readonly DanceBlowData QuickL = new(0.14, 0.10, 0.24, 15, 10, 0.50,
        new Pose(V(-0.14, 0.28, 1.08), Way(2.20, 0.16), 0.10, 0.06, 0.20, -0.16, Twist: 0.60),
        new Pose(V(0.14, 0.47, 1.04), Way(0.04, 0.06), 0.14, 0.15, 0.18, 0.24, Twist: 0.06),
        new Pose(V(0.42, 0.18, 0.98), Way(-1.68, -0.02), 0.12, 0.12, 0.10, 0.28, Twist: -0.56));

    private static readonly DanceBlowData QuickThrust = new(0.17, 0.11, 0.28, 20, 13, 0.85,
        new Pose(V(0.32, -0.12, 1.00), Way(0.0, 0.04), 0.18, -0.02, 0.20, -0.22, Twist: -0.65),
        new Pose(V(0.16, 0.44, 1.06), Way(0.0, 0.05), 0.20, 0.18, 0.38, -0.26, Twist: 0.05),
        new Pose(V(0.10, 0.50, 1.08), Way(0.0, 0.04), 0.22, 0.24, 0.44, -0.28, Twist: 0.22));

    private static readonly DanceBlowData FlowCounter = new(0.11, 0.10, 0.22, 24, 22, 0.95,
        new Pose(V(0.36, -0.06, 1.06), Way(-1.90, 0.24), 0.16, 0.08, 0.22, -0.22, Twist: -0.68),
        new Pose(V(0.16, 0.48, 1.12), Way(0.0, 0.10), 0.16, 0.20, 0.40, -0.26, Twist: 0.12),
        new Pose(V(-0.14, 0.38, 1.16), Way(1.55, 0.16), 0.12, 0.16, 0.38, -0.24, Twist: 0.68));

    private static readonly DanceBlowData Heavy = new(0.34, 0.12, 0.36, 34, 28, 0.90,
        new Pose(V(0.34, -0.08, 1.44), Way(-2.65, 0.72), 0.06, -0.06, 0.10, -0.22, Twist: -0.72),
        new Pose(V(0.16, 0.46, 1.14), Way(0.0, 0.08), 0.16, 0.20, 0.38, -0.26, Twist: 0.12),
        new Pose(V(-0.16, 0.32, 0.78), Way(1.35, -0.35), 0.26, 0.24, 0.42, -0.28, Twist: 0.74), Heavy: true);

    private static readonly DanceBlowData Finisher = new(0.22, 0.14, 0.44, 68, 0, 1.15,
        new Pose(V(0.34, -0.18, 1.04), Way(0.0, 0.02), 0.20, -0.08, 0.22, -0.26, Twist: -0.75),
        new Pose(V(0.14, 0.48, 1.08), Way(0.0, 0.00), 0.24, 0.24, 0.46, -0.34, Twist: 0.10),
        new Pose(V(0.06, 0.54, 1.04), Way(0.0, -0.06), 0.28, 0.30, 0.50, -0.36, Twist: 0.32), Heavy: true);

    // ---------------------------------------------------------------- Hunter shoves & dodge-kicks

    private static readonly DanceBlowData Shove = new(0.12, 0.11, 0.28, 4, 14, 0.72,
        new Pose(V(0.36, -0.04, 0.90), Way(-2.15, -0.25), 0.18, 0.04, 0.18, -0.20, Twist: -0.35),
        new Pose(V(0.40, -0.10, 0.92), Way(-2.30, -0.20), 0.22, 0.28, 0.34, -0.24, Twist: 0.28),
        new Pose(V(0.36, 0.02, 0.90), Way(-2.10, -0.22), 0.16, 0.16, 0.28, -0.20, Twist: 0.14),
        IsShove: true, Knockback: 6.4);

    /// <summary>Spinning flank kick out of SlipLeft / SlipRight — pushes sideways/away for pillar angles.</summary>
    private static readonly DanceBlowData SlipKick = new(0.09, 0.12, 0.22, 12, 26, 0.85,
        new Pose(V(0.36, -0.10, 0.90), Way(-2.40, 0.05), 0.22, 0.14, 0.20, -0.20, Twist: -0.78),
        new Pose(V(0.38, -0.16, 0.92), Way(-2.55, 0.10), 0.20, -0.08, 0.10, 0.28, Twist: 0.75),
        new Pose(V(0.34, -0.02, 0.90), Way(-2.20, 0.02), 0.16, 0.08, 0.18, -0.14, Twist: 0.30),
        IsShove: true, Knockback: 8.6);

    /// <summary>Low rising boot-shove out of Duck — keeps head low under high sweeps while blasting Guard straight back.</summary>
    private static readonly DanceBlowData DuckKick = new(0.08, 0.12, 0.24, 10, 24, 0.92,
        new Pose(V(0.36, -0.06, 0.78), Way(-2.25, -0.20), 0.86, 0.32, 0.24, -0.26, Twist: 0.18),
        new Pose(V(0.40, -0.14, 0.82), Way(-2.35, -0.15), 0.62, -0.10, 0.10, 0.22, Twist: 0.30),
        new Pose(V(0.34, 0.04, 0.86), Way(-2.15, -0.18), 0.26, 0.12, 0.22, -0.22, Twist: 0.12),
        IsShove: true, Knockback: 9.2);

    /// <summary>Airborne drop-kick out of Hop — stays lifted above low sweeps and lunges into Guard.</summary>
    private static readonly DanceBlowData HopKick = new(0.07, 0.13, 0.26, 14, 28, 1.15,
        new Pose(V(0.34, -0.08, 0.96), Way(-2.10, -0.16), 0.10, 0.12, 0.14, -0.14, Rise: 0.34, Tuck: 0.88),
        new Pose(V(0.38, -0.18, 0.98), Way(-2.30, -0.10), 0.10, -0.16, 0.08, 0.26, Rise: 0.30, Tuck: 0.76),
        new Pose(V(0.32, 0.08, 0.88), Way(-2.05, -0.18), 0.26, 0.18, 0.28, -0.22, Rise: 0.06, Tuck: 0.18),
        IsShove: true, Knockback: 8.8);

    // ---------------------------------------------------------------- Guard poses

    public static readonly Pose GuardRest = new(V(0.16, 0.30, 0.94), Pose.Towards(-0.22, 0.65, 0.72), Crouch: 0.05, Lean: 0.04, Twist: -0.08);
    public static readonly Pose GuardStaggered = new(V(0.30, 0.20, 0.68), Way(-0.75, -0.62), Crouch: 0.68, Lean: 0.24, FootL: -0.22, FootR: 0.26, Twist: -0.28);
    public static readonly Pose GuardReel = new(V(0.34, 0.20, 0.76), Way(-0.80, -0.50), Crouch: 0.30, Lean: 0.18, FootL: -0.10, FootR: 0.20, Twist: -0.32);
    public static readonly Pose GuardDown = new(V(0.30, 0.25, 0.50), Way(-0.4, -0.5), Crouch: 1.0, Lean: 0.45);

    // ---------------------------------------------------------------- Guard 5 geometric attack planes

    /// <summary>Horizontal high sweep at world z ~ 1.37 m (passes cleanly over HunterDuck ~ 1.09 m).</summary>
    private static readonly DanceBlowData HighSweep = new(0.46, 0.15, 0.40, 18, 28, 0.55,
        new Pose(V(0.44, -0.02, 1.15), Way(-2.45, 0.04), 0.06, 0.02, 0.06, -0.24, Twist: -0.85),
        new Pose(V(0.14, 0.46, 1.15), Way(0.0, 0.00), 0.06, 0.10, 0.32, -0.22, Twist: 0.05),
        new Pose(V(-0.18, 0.32, 1.15), Way(1.98, 0.02), 0.06, 0.10, 0.34, -0.22, Twist: 0.80));

    /// <summary>Return horizontal high backhand at world z ~ 1.34 m (passes cleanly over HunterDuck).</summary>
    private static readonly DanceBlowData HighBackhand = new(0.42, 0.15, 0.40, 17, 26, 0.50,
        new Pose(V(-0.18, 0.24, 1.13), Way(2.45, 0.04), 0.06, 0.02, 0.22, -0.10, Twist: 0.85),
        new Pose(V(0.12, 0.46, 1.13), Way(0.0, 0.00), 0.06, 0.10, 0.12, 0.30, Twist: 0.0),
        new Pose(V(0.44, 0.18, 1.13), Way(-1.98, 0.02), 0.06, 0.10, 0.08, 0.34, Twist: -0.75));

    /// <summary>Low kneeling shin sweep at world z ~ 0.34-0.38 m (passes cleanly under HunterHop feet > 0.65 m).</summary>
    private static readonly DanceBlowData LowSweep = new(0.50, 0.16, 0.42, 17, 26, 0.60,
        new Pose(V(0.44, 0.02, 0.56), Way(-2.35, -0.02), 0.70, 0.16, 0.16, -0.28, Twist: -0.82),
        new Pose(V(0.14, 0.48, 0.55), Way(0.0, -0.03), 0.72, 0.24, 0.38, -0.30, Twist: 0.06),
        new Pose(V(-0.18, 0.34, 0.56), Way(1.95, -0.02), 0.70, 0.20, 0.40, -0.28, Twist: 0.78));

    /// <summary>Fast centreline lunge thrust at world z ~ 1.03 m (cleared by curved SlipLeft / SlipRight).</summary>
    private static readonly DanceBlowData Thrust = new(0.48, 0.15, 0.44, 22, 32, 1.95,
        new Pose(V(0.32, -0.18, 0.90), Way(0.0, 0.02), 0.16, -0.02, 0.24, -0.26, Twist: -0.70),
        new Pose(V(0.16, 0.34, 0.90), Way(0.0, 0.01), 0.16, 0.16, 0.44, -0.32, Twist: -0.08),
        new Pose(V(0.08, 0.52, 0.90), Way(0.0, 0.00), 0.18, 0.26, 0.52, -0.36, Twist: 0.32));

    /// <summary>Heavy vertical overhead chop down the centreline (cleared by curved SlipLeft / SlipRight or timed Deflect).</summary>
    private static readonly DanceBlowData OverheadChop = new(0.56, 0.14, 0.50, 27, 50, 0.80,
        new Pose(V(0.08, 0.08, 1.45), Way(Math.PI - 0.10, 0.95), 0.00, -0.10, 0.08, -0.20, Twist: -0.16),
        new Pose(V(0.08, 0.44, 1.24), Way(0.0, 0.42), 0.10, 0.14, 0.36, -0.24, Twist: 0.04),
        new Pose(V(0.06, 0.48, 0.65), Way(0.0, -0.35), 0.28, 0.26, 0.44, -0.28, Twist: 0.10), Heavy: true);

    public static bool IsShove(DanceBlow blow) => blow is DanceBlow.Shove or DanceBlow.SlipKick or DanceBlow.DuckKick or DanceBlow.HopKick;

    public static DanceBlowData Of(DanceBlow blow) => blow switch
    {
        DanceBlow.QuickR => QuickR,
        DanceBlow.QuickL => QuickL,
        DanceBlow.QuickThrust => QuickThrust,
        DanceBlow.FlowCounter => FlowCounter,
        DanceBlow.Heavy => Heavy,
        DanceBlow.Finisher => Finisher,
        DanceBlow.Shove => Shove,
        DanceBlow.SlipKick => SlipKick,
        DanceBlow.DuckKick => DuckKick,
        DanceBlow.HopKick => HopKick,
        DanceBlow.Thrust => Thrust,
        DanceBlow.HighSweep => HighSweep,
        DanceBlow.HighBackhand => HighBackhand,
        DanceBlow.LowSweep => LowSweep,
        DanceBlow.OverheadChop => OverheadChop,
        _ => throw new ArgumentOutOfRangeException(nameof(blow))
    };

    public static readonly BladeShape LongSword = new(1.38, 0, 0.030);
}
