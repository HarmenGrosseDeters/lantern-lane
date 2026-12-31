using g3;
using LanternLane.Vigil.Core.Animation;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>How the armoured verger stands: turns are to his left, leans in radians-like amounts per metre of height, sink in metres.</summary>
public readonly record struct KusterPose(double Hips, double Twist, double LeanForward, double LeanLeft, double Sink, double Nod);

/// <summary>
/// The body of the Küster in full armour, under the pole of <see cref="Warden3D"/>: heavy, late, with inertia. Every part of the pose
/// is wanted by the attack and reached through a soft spring, so a move starts late and swings past. Feet stay where they are put.
/// It holds no Godot types; the armour is put on these points when its drawings are there.
/// </summary>
public sealed class KusterMotion
{
    public const double Thigh = 0.59, Shin = 0.57, HipHigh = 1.16, ChestHigh = 1.54, HeadHigh = 1.88, HipHalf = 0.20, ShoulderHalf = 0.40;
    private const double Ankle = 0.10;

    private readonly SecondOrderSpring1d[] springs;
    private Vector2d pos;
    private double level, drop;
    private readonly double[] footGround = new double[2], fromGround = new double[2];
    private double heading;

    public Gait Gait { get; }
    public KusterPose Pose { get; private set; }

    public KusterMotion(DuelGhost g)
    {
        pos = g.Position;
        heading = g.Heading;
        Gait = new Gait(pos, heading, 0.30, 1.15, 1.8);
        // hips first and quickest, then shoulders, the head last: (frequency, damping)
        var dynamics = new (double F, double Z)[] { (2.2, 0.60), (1.7, 0.55), (1.6, 0.60), (1.6, 0.60), (2.4, 0.80), (1.2, 0.50) };
        springs = dynamics.Select(d => new SecondOrderSpring1d(d.F, d.Z, 0)).ToArray();
    }

    /// <summary>The pose the attack asks for, before weight. A sweep winds up against the way it will go.</summary>
    public static KusterPose Wanted(DuelGhost g, double speed)
    {
        var a = g.Attack;
        if (g.Mood == GhostMood.Stunned) return new(0, 0.1, 0.55, 0.15, 0.16, 0.5);
        // he hangs back from it and jerks at the pole
        if (g.Mood == GhostMood.Stuck) return new(0.15, 0.25, -0.22 + 0.20 * Math.Max(0, Math.Sin(g.Timer * 11)), 0, 0.12, 0.3);
        if (a == null) return new(0, 0, Math.Min(0.25, speed * 0.08), 0, 0.03, 0.1);
        // +1 when the pole comes from his right and ends on his left
        double way = 1, mid = a.Offset * Math.PI / 180;
        bool slam = a.Shape is AttackShape.Slam or AttackShape.Throw;
        if (a.Shape == AttackShape.Thrust)
            return g.Mood == GhostMood.Windup ? new(-0.35, -0.70, -0.15, 0, 0.12, 0) : new(0.30, 0.45, 0.50, 0, 0.18, 0.2);
        switch (g.Mood)
        {
            case GhostMood.Windup:
            {
                double u = Math.Clamp(g.Timer / a.Windup, 0, 1);
                return slam ? new(0, 0, -0.30 * u, 0, -0.04 * u, -0.2)
                    : new(mid * 0.3 - 0.45 * way * u, mid * 0.5 - 0.95 * way * u, -0.06 * u, -0.20 * way * u, 0.10 * u, 0.05);
            }
            case GhostMood.Attack:
                return slam ? new(0, 0, 0.55, 0, 0.20, 0.3) : new(mid * 0.3 + 0.55 * way, mid * 0.5 + 0.95 * way, 0.30, 0.20 * way, 0.12, 0.1);
            default:
                return slam ? new(0, 0, 0.45, 0, 0.22, 0.4) : new(mid * 0.3 + 0.45 * way, mid * 0.5 + 0.75 * way, 0.28, 0.15 * way, 0.16, 0.3);
        }
    }

    /// <summary>
    /// <paramref name="ground"/> gives the height of the floor or stair under a point; flat where it is left out. In a flight he runs
    /// as he walks, turned the way the rules turn him.
    /// </summary>
    public void Step(double dt, DuelGhost g, Func<Vector2d, double>? ground = null)
    {
        var velocity = (g.Position - pos) / Math.Max(dt, 1e-9);
        if (velocity.Length > 12) velocity = velocity.Normalized * 12;
        pos = g.Position;
        heading = g.Heading;
        var w = Wanted(g, velocity.Length);
        var to = new[] { w.Hips, w.Twist, w.LeanForward, w.LeanLeft, w.Sink, w.Nod };
        var v = new double[to.Length];
        for (int i = 0; i < to.Length; i++) v[i] = springs[i].Update(dt, to[i]);
        Pose = new(v[0], v[1], v[2], v[3], v[4], v[5]);
        Span<Vector2d> home = stackalloc Vector2d[2];
        bool winding = g.Mood is GhostMood.Windup or GhostMood.Attack;
        home[0] = winding ? new(-0.34, 0.26) : new(-0.30, 0);
        home[1] = winding ? new(0.34, -0.30) : new(0.30, 0);
        Gait.Step(dt, pos, velocity, heading, home, high: 0.07);
        double under = ground?.Invoke(pos) ?? 0;
        for (int i = 0; i < 2; i++)
        {
            var f = Gait[i];
            double there = ground?.Invoke(f.At) ?? 0;
            // a foot on its way rises from the step it left to the step it is over, clear of the edge between them
            if (f.Planted) footGround[i] = fromGround[i] = there;
            else
            {
                // up early and down late, so that the foot goes over the edge of a step and not through it
                double s = there > fromGround[i] ? Math.Min(1, f.Swing * 2.5) : Math.Max(0, f.Swing * 2.5 - 1.5);
                footGround[i] = Math.Max(there, fromGround[i] + (there - fromGround[i]) * s);
            }
        }
        // the hips go up a stair smoothly, not step by step
        level += (under - level) * (1 - Math.Exp(-9 * dt));
        // down as fast as a leg needs it, up again gently, and never a jerk
        double want = Need();
        drop += Math.Clamp((want - drop) * (1 - Math.Exp(-(want > drop ? 20 : 8) * dt)), -0.6 * dt, 1.8 * dt);
    }

    /// <summary>A point beside him as (right, forward, up) at rest, moved as the body is held.</summary>
    public Vector3d Body(double right, double forward, double up)
    {
        double high = Math.Clamp((up - HipHigh) / (ChestHigh - HipHigh), 0, 1), turn = Pose.Hips + (Pose.Twist - Pose.Hips) * high;
        double a = heading + turn, over = Math.Max(0, up - HipHigh);
        Vector2d f0 = new(Math.Cos(heading), Math.Sin(heading)), r0 = new(f0.y, -f0.x);
        var p = pos + new Vector2d(Math.Cos(a), Math.Sin(a)) * forward + new Vector2d(Math.Sin(a), -Math.Cos(a)) * right
            + f0 * (Pose.LeanForward * over) - r0 * (Pose.LeanLeft * over);
        return new Vector3d(p.x, p.y, level + up - Pose.Sink - drop * Math.Clamp(up / HipHigh, 0, 1));
    }

    // the further the feet are apart, the lower the hips come, so that the legs reach
    private double Need()
    {
        double reach = (Thigh + Shin) * 0.995, need = 0;
        for (int i = 0; i < 2; i++)
        {
            double aside = Math.Min((Gait[i].At - pos).Length + HipHalf * 0.5, reach * 0.8);
            need = Math.Max(need, HipHigh - Pose.Sink - Ankle + level - footGround[i] - Math.Sqrt(reach * reach - aside * aside));
        }
        return need;
    }

    public Vector3d Hip(int i) => Body(i == 0 ? -HipHalf : HipHalf, 0, HipHigh);
    public Vector3d Shoulder(int i) => Body(i == 0 ? -ShoulderHalf : ShoulderHalf, 0, ChestHigh);
    public Vector3d Head => Body(0, 0.08 + 0.15 * Pose.Nod, HeadHigh);

    public Vector3d Foot(int i)
    {
        var f = Gait[i];
        return new Vector3d(f.At.x, f.At.y, footGround[i] + Ankle + f.Lift);
    }

    public Vector3d Knee(int i) => TwoBones(Hip(i), Foot(i), Hip(i) + new Vector3d(Math.Cos(heading), Math.Sin(heading), 0));

    // the same two bones as the hunter's, here without Godot
    private static Vector3d TwoBones(Vector3d root, Vector3d end, Vector3d hint)
    {
        var d = end - root;
        double len = Math.Clamp(d.Length, 0.05, (Thigh + Shin) * 0.999);
        d.Normalize();
        double c = Math.Clamp((Thigh * Thigh + len * len - Shin * Shin) / (2 * Thigh * len), -1, 1);
        var h = hint - root;
        h -= d * h.Dot(d);
        h.Normalize();
        return root + d * (c * Thigh) + h * (Math.Sqrt(1 - c * c) * Thigh);
    }
}
