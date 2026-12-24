using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The hunter: hat, coat and shutter lantern after docs/vigil/concepts/moonlight/sheet-hunter-gear.jpg. One skinned body on bones, with
/// hard things as loose facets.
/// Feet stay planted while walking. How it looks is in Hunter3D.Figure.cs, how it moves in Hunter3D.Moves.cs.
/// </summary>
public sealed partial class Hunter3D : Node3D
{
    private readonly MeshBin bin = new();
    private readonly MeshBin fire = new();
    private readonly ArrayMesh bodyMesh = new(), fireMesh = new();
    private Vector2d pos, vel, aim = new(1, 0);
    private double hemHeading, flare, clock, shut;
    private readonly Vector2d[] hem = new Vector2d[6], hemPull = new Vector2d[6];
    private Vector2d swing, swingSpeed;
    private Vector3d held, heldSpeed, belt, beltSpeed;
    private readonly SkinnedFigure body = new();

    /// <summary>Where the light burns. The rules look from the same point.</summary>
    public const double LanternReach = 0.45, LanternHeight = 0.95;
    public Vector3d Lantern { get; private set; }
    public double Weight { get; set; } = 1;

    /// <summary>Walk as before the recordings, to compare.</summary>
    public static bool OldWalk;

    public Hunter3D(Material stone, Material glow, Vector2d at)
    {
        AddChild(new MeshInstance3D { Mesh = bodyMesh, MaterialOverride = stone, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = fireMesh, MaterialOverride = glow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(body);
        pos = at;
        motion = new HunterMotion(at, OldWalk ? null : Motions.Strides);
        for (int i = 0; i < 90; i++) Step(1 / 60.0, at, Vector2d.Zero, aim);
    }

    private HunterRig Rig => motion.Rig;
    private double heading => Rig.Heading;

    private Vector3d Local(double right, double forward, double up) => Rig.Local(right, forward, up);
    private Vector3d Body(double right, double forward, double up) => Rig.Body(right, forward, up);

    public void Step(double dt, Vector2d position, Vector2d velocity, Vector2d aimDir)
    {
        clock += dt;
        lifted += ((raise ? 1 : 0) - lifted) * (1 - Math.Exp(-(raise ? 40 : 9) * dt));
        pos = position;
        vel = velocity;
        aim = aimDir;
        motion.Step(dt, position, velocity, aimDir);
        Pose();
        shut += ((Dim ? 1 : 0) - shut) * (1 - Math.Exp(-22 * dt));
        // every step shakes the coat: the hem is thrown against the way the belt is jerked, and lifts when the body drops
        var middle = Body(0, 0, Belt) + Up * motion.Bob;
        var speed = dt > 0 && belt != Vector3d.Zero ? (middle - belt) / dt : Vector3d.Zero;
        var jerk = beltSpeed == Vector3d.Zero ? Vector3d.Zero : speed - beltSpeed;
        belt = middle;
        beltSpeed = speed;
        if (jerk.Length > 0.6) jerk *= 0.6 / jerk.Length;
        Hat(dt, jerk);
        flare = Math.Min(0.14, flare + Math.Abs(jerk.z) * 0.12);
        // the hem comes after the hips, like a pendulum, every strip in its own time, and turns later than they do
        for (int i = 0; i < hem.Length; i++)
        {
            hemPull[i] -= jerk.xy * (2.6 - 0.55 * (i % 3));
            double stiff = 75 + 14 * (i % 3);
            hemPull[i] += (vel * -0.13 - hem[i]) * (stiff * dt) - hemPull[i] * (3.6 * dt);
            hem[i] += hemPull[i] * dt;
            if (hem[i].Length > 0.34) hem[i] *= 0.34 / hem[i].Length;
        }
        double swirl = Math.IEEERemainder(heading + pose.Twist * 0.7 - hemHeading, Math.PI * 2) * (1 - Math.Exp(-5 * dt));
        hemHeading += swirl;
        // the faster the coat is turned, the further it stands out
        double spin = dt > 0 ? Math.Min(0.14, Math.Abs(swirl) / dt * 0.02) : 0;
        flare += (spin - flare) * (1 - Math.Exp(-(spin > flare ? 25 : 5) * dt));
        Trail(dt);
    }

    /// <summary>The lantern on its bow swings after the hunter.</summary>
    private void Trail(double dt)
    {
        var top = Lantern + Carried;
        var speed = dt > 0 && held != Vector3d.Zero ? (top - held) / dt : Vector3d.Zero;
        var push = (speed - heldSpeed).xy;
        held = top;
        heldSpeed = speed;
        if (push.Length > 1.2) push *= 1.2 / push.Length;
        swingSpeed += -swing * (60 * dt) - swingSpeed * (3.5 * dt) - push / 0.23;
        swing += swingSpeed * dt;
        if (swing.Length > 0.30) { swing *= 0.30 / swing.Length; swingSpeed *= 0.5; }
    }

    /// <summary>
    /// The lantern arm swings a little with the stride. Only what is drawn moves: the light and the rules stay at <see cref="Lantern"/>.
    /// </summary>
    private Vector3d Carried
    {
        get
        {
            double swung = 0.22 * Math.Sin(motion.LanternArm);
            return new Vector3d(Math.Cos(heading) * swung, Math.Sin(heading) * swung, 0.8 * motion.Bob);
        }
    }

    // the hat follows the head late: its tip lags as a damped pendulum does
    private Vector3d hatAt, hatSpeed;

    private void Hat(double dt, Vector3d jerk)
    {
        if (dt <= 0) return;
        hatSpeed += (hatAt * -130 - hatSpeed * 9) * dt - jerk * 0.55;
        hatAt += hatSpeed * dt;
        if (hatAt.Length > 0.07) hatAt *= 0.07 / hatAt.Length;
    }

    private void Pose() => Lantern = new Vector3d(pos.x + aim.x * LanternReach, pos.y + aim.y * LanternReach, LanternHeight + 0.30 * lifted);

    public static void Ring(MeshBin bin, Vector3d a, Vector3d b, double ra, double rb, Color col, int n)
    {
        var d = b - a;
        if (d.Length < 1e-6) return;
        d.Normalize();
        var u = d.Cross(Math.Abs(d.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1)).Normalized;
        var v = d.Cross(u);
        for (int i = 0; i < n; i++)
        {
            double t0 = Math.PI * 2 * i / n, t1 = Math.PI * 2 * (i + 1) / n;
            var d0 = u * Math.Cos(t0) + v * Math.Sin(t0);
            var d1 = u * Math.Cos(t1) + v * Math.Sin(t1);
            var o = d0 + d1;
            bin.Tri(a + d0 * ra, a + d1 * ra, b + d1 * rb, o, col);
            bin.Tri(a + d0 * ra, b + d1 * rb, b + d0 * rb, o, col);
            bin.Tri(a, a + d0 * ra, a + d1 * ra, -d, col);
            bin.Tri(b, b + d0 * rb, b + d1 * rb, d, col);
        }
    }

    /// <summary>Two bones in space: the joint bends towards <paramref name="hint"/>.</summary>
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
