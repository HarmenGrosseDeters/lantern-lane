using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Where the body wants to be. Hand and Blade are (right, forward, up), the blade as a direction; Twist turns the torso to the left,
/// Shift moves the body forward over its feet.
/// </summary>
public readonly record struct HunterPose(Vector3d Hand, Vector3d Blade, double Twist = 0, double LeanForward = 0, double LeanRight = 0, double Crouch = 0, double Shift = 0)
{
    public static readonly HunterPose Rest = new(new(0.36, 0.02, 0.58), new(0.20, -0.95, -0.26));

    public static HunterPose Blend(in HunterPose a, in HunterPose b, double t)
    {
        double L(double x, double y) => x + (y - x) * t;
        // the blade swings round in a circle instead of passing through the body
        double yaw = Math.Atan2(-a.Blade.x, a.Blade.y), to = Math.Atan2(-b.Blade.x, b.Blade.y);
        double pitch = Math.Asin(Math.Clamp(a.Blade.Normalized.z, -1, 1)), pitchTo = Math.Asin(Math.Clamp(b.Blade.Normalized.z, -1, 1));
        double turn = Math.IEEERemainder(to - yaw, Math.PI * 2);
        // from the left side back to the right it goes past the front
        yaw += turn * t;
        return new(new(L(a.Hand.x, b.Hand.x), L(a.Hand.y, b.Hand.y), L(a.Hand.z, b.Hand.z)), Point(yaw, L(pitch, pitchTo)),
            L(a.Twist, b.Twist), L(a.LeanForward, b.LeanForward), L(a.LeanRight, b.LeanRight), L(a.Crouch, b.Crouch), L(a.Shift, b.Shift));
    }

    /// <summary>A direction from an angle to the left of straight ahead and a pitch.</summary>
    public static Vector3d Point(double yaw, double pitch) => new(-Math.Sin(yaw) * Math.Cos(pitch), Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(pitch));
}

public sealed partial class Hunter3D
{
    private HunterPose pose = HunterPose.Rest, goal = HunterPose.Rest;
    private double rate = 9;
    private bool acting, raise;
    private double lifted;

    /// <summary>The shutter of the lantern is closed.</summary>
    public bool Dim { get; set; }

    /// <summary>
    /// The pose for what the rules say happens now. Each move has a wind-up, a contact that follows the real swing, and a recovery in
    /// which the body comes back late.
    /// </summary>
    public void Act(DuelSimulation s)
    {
        double t = s.StateTime;
        Dim = s.ShutterClosed;
        raise = s.Glaring;
        acting = s.State != HunterState.Free;
        Vector2d f = s.Aim, r = new(f.y, -f.x);
        switch (s.State)
        {
            case HunterState.Strike:
            {
                double half = DuelSimulation.StrikeArc * Math.PI / 360 * s.SwingSide;
                if (t < DuelSimulation.StrikeWindup)
                {
                    double yaw = -half * 1.55;
                    Set(new(At(yaw, 0.34, 0.92), HunterPose.Point(yaw * 1.15, 0.45), -half * 0.75, -0.10, 0.12 * s.SwingSide, 0.10, -0.06), 34);
                }
                else if (t < DuelSimulation.StrikeWindup + DuelSimulation.StrikeActive)
                {
                    double u = Math.Clamp((t - DuelSimulation.StrikeWindup) / DuelSimulation.StrikeActive, 0.15, 1), yaw = -half + 2 * half * u;
                    Set(new(At(yaw * 0.7, 0.50, 0.84), HunterPose.Point(yaw, -0.10), yaw * 0.75, 0.30, 0, 0.16, 0.14), 400);
                }
                else Set(new(At(half * 1.0, 0.42, 0.72), HunterPose.Point(half * 1.75, -0.25), half * 0.8, 0.22, -0.08 * s.SwingSide, 0.12, 0.10), 12);
                break;
            }
            case HunterState.DrawCut:
            {
                // the point of the sword waits over the beginning of the stroke
                double yaw = Yaw(s.CutFrom), to = Yaw(s.CutTo);
                Set(new(At(yaw * 0.6, 0.30, 1.18), HunterPose.Point(yaw, 0.55), yaw * 0.5 - to * 0.15, 0.04, 0, 0.14, -0.04), 20);
                break;
            }
            case HunterState.Cut:
            {
                double yaw = Yaw(s.CutFrom), to = Yaw(s.CutTo);
                if (t < DuelSimulation.CutWindup)
                    Set(new(At(yaw * 0.6 - 0.3, 0.16, 1.34), HunterPose.Point(yaw, 1.25), (yaw - to) * 0.35, -0.24, 0, 0.04, -0.12), 26);
                else if (t < DuelSimulation.CutWindup + DuelSimulation.CutActive)
                {
                    double u = Math.Clamp((t - DuelSimulation.CutWindup) / DuelSimulation.CutActive, 0, 1);
                    var p = s.CutFrom + (s.CutTo - s.CutFrom) * u;
                    double y = Yaw(p);
                    Set(new(At(y * 0.7, 0.52, 1.0 - 0.35 * u), HunterPose.Point(y, 0.35 - 0.75 * u), y * 0.6, 0.42, 0, 0.26, 0.26), 400);
                }
                else Set(new(At(to * 0.8, 0.50, 0.52), HunterPose.Point(to * 1.1, -0.42), to * 0.6, 0.40, 0, 0.30, 0.22), 14);
                break;
            }
            case HunterState.Dodge:
            {
                var v = s.HunterVelocity.Normalized;
                Set(new(new(0.34, -0.20, 0.55), HunterPose.Point(-2.5, -0.1), 0, 0.75 * v.Dot(f), 0.75 * v.Dot(r), 0.42, 0), 30);
                break;
            }
            case HunterState.Glare:
                // the sword goes back, the lantern arm comes up and forward; afterwards the hunter ducks in the dark
                if (t <= DuelSimulation.GlareTime) Set(new(new(0.40, -0.22, 0.66), HunterPose.Point(-2.4, -0.25), -0.55, 0.10, 0, 0.06, 0.10), 45);
                else Set(new(new(0.36, 0.05, 0.60), HunterPose.Point(-1.6, -0.1), -0.1, 0.25, 0, 0.26, -0.08), 12);
                break;
            case HunterState.Hurt:
                Set(new(new(0.52, -0.05, 0.86), HunterPose.Point(-1.5, 0.5), -0.6, -0.55, 0.15, 0.12, -0.12), 30);
                break;
            case HunterState.Down:
                Set(new(new(0.42, 0.30, 0.16), HunterPose.Point(-0.6, -0.02), 0.5, 1.05, 0.25, 0.78, 0.10), 5);
                break;
            default:
                Set(HunterPose.Rest, 9);
                break;
        }

        void Set(HunterPose p, double speed) { goal = p; rate = speed; }
        double Yaw(Vector2d v) => v.Length < 1e-6 ? 0 : Math.Atan2(-v.Dot(r), v.Dot(f));
        static Vector3d At(double yaw, double far, double up) => new(-Math.Sin(yaw) * far + 0.12, Math.Cos(yaw) * far, up);
    }
}
