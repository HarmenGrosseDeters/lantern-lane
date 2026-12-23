using Godot;
using g3;
using LanternLane.Vigil.Core.Animation;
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
    private double heading, hemHeading, clock, lean, shut;
    private Vector2d hem, hemPull;
    private readonly Vector2d[] foot = new Vector2d[2], from = new Vector2d[2], to = new Vector2d[2];
    private readonly double[] step = { 1, 1 };
    private Vector3d neck;
    private readonly SkinnedFigure body = new();

    /// <summary>Where the light burns. The rules look from the same point.</summary>
    public const double LanternReach = 0.45, LanternHeight = 0.95;
    public Vector3d Lantern { get; private set; }
    public double Weight { get; set; } = 1;

    public Hunter3D(Material stone, Material glow, Vector2d at)
    {
        AddChild(new MeshInstance3D { Mesh = bodyMesh, MaterialOverride = stone, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = fireMesh, MaterialOverride = glow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(body);
        pos = at;
        foot[0] = foot[1] = at;
        Pose();
        for (int i = 0; i < 90; i++) Step(1 / 60.0, at, Vector2d.Zero, aim);
    }

    private Vector3d Local(double right, double forward, double up)
    {
        var f = new Vector2d(Math.Cos(heading), Math.Sin(heading));
        var p = pos + f * forward + new Vector2d(f.y, -f.x) * right;
        return new Vector3d(p.x, p.y, up);
    }

    /// <summary>
    /// A point of the body: above the belt it turns with the torso and leans with it, and the whole body sinks when the knees bend.
    /// </summary>
    private Vector3d Body(double right, double forward, double up)
    {
        double high = Math.Clamp((up - 0.5) / 0.4, 0, 1), a = heading + pose.Twist * high, over = Math.Max(0, up - 0.45);
        var f = new Vector2d(Math.Cos(a), Math.Sin(a));
        Vector2d f0 = new(Math.Cos(heading), Math.Sin(heading)), r0 = new(f0.y, -f0.x);
        var p = pos + f * forward + new Vector2d(f.y, -f.x) * right + f0 * ((lean + pose.LeanForward) * over) + r0 * (pose.LeanRight * over) + f0 * pose.Shift;
        double tip = 1 - 0.35 * (pose.LeanForward * pose.LeanForward + pose.LeanRight * pose.LeanRight);
        return new Vector3d(p.x, p.y, HunterBody.Height(up <= 0.45 ? up * (1 - pose.Crouch) : 0.45 * (1 - pose.Crouch) + (up - 0.45) * tip));
    }

    public void Step(double dt, Vector2d position, Vector2d velocity, Vector2d aimDir)
    {
        clock += dt;
        lifted += ((raise ? 1 : 0) - lifted) * (1 - Math.Exp(-(raise ? 40 : 9) * dt));
        pos = position;
        vel = velocity;
        aim = aimDir;
        pose = HunterPose.Blend(pose, goal, 1 - Math.Exp(-rate * dt));
        double want = Math.Atan2(aim.y, aim.x);
        double turn = Math.IEEERemainder(want - heading, Math.PI * 2);
        heading += turn * (1 - Math.Exp(-14 * dt));
        lean += (Math.Min(0.22, vel.Length * 0.045) - lean) * (1 - Math.Exp(-8 * dt));

        var side = new Vector2d(Math.Sin(heading), -Math.Cos(heading));
        for (int i = 0; i < 2; i++)
        {
            var home = pos + side * (i == 0 ? -0.13 : 0.13) + vel * 0.13;
            if (step[i] < 1)
            {
                step[i] = Math.Min(1, step[i] + dt * 6.5);
                to[i] = home;
                foot[i] = from[i] + (to[i] - from[i]) * (step[i] * step[i] * (3 - 2 * step[i]));
            }
            else if (step[1 - i] >= 1 && (foot[i] - home).Length > 0.24 && (foot[i] - home).Length >= (foot[1 - i] - (pos - side * (i == 0 ? -0.13 : 0.13) + vel * 0.13)).Length)
            {
                from[i] = foot[i];
                step[i] = 0;
            }
        }
        Pose();
        shut += ((Dim ? 1 : 0) - shut) * (1 - Math.Exp(-22 * dt));
        // the hem comes after the hips, like a pendulum, and turns later than they do
        hemPull += (vel * -0.055 - hem) * (90 * dt) - hemPull * (11 * dt);
        hem += hemPull * dt;
        if (hem.Length > 0.24) hem *= 0.24 / hem.Length;
        hemHeading += Math.IEEERemainder(heading - hemHeading, Math.PI * 2) * (1 - Math.Exp(-8 * dt));
    }

    private void Pose()
    {
        double bob = vel.Length > 0.3 ? 0.035 * Math.Abs(Math.Sin(step[0] * Math.PI) + Math.Sin(step[1] * Math.PI)) : 0.012 * Math.Sin(clock * 2.2);
        neck = Body(0, 0, 1.22 + bob);
        Lantern = new Vector3d(pos.x + aim.x * LanternReach, pos.y + aim.y * LanternReach, LanternHeight + 0.30 * lifted);
    }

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
