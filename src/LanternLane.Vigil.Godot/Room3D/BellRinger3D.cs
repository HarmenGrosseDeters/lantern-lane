using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The blind Bell-Ringer after docs/vigil/turnarounds/bell-ringer.jpg (drawn in BellRinger3D.Figure.cs): a ragged violet robe, a blind
/// bronze mask under a pointed hood, ropes hung with little bells, wrapped arms and shins, and the bell-hammer. Every attack starts from a
/// pose of its own, so the outline reads before any floor cue:
/// - Rest / Search: upright, hands at the chest, the hammer's head hanging in front
/// - Toll: tall stance, hammer raised high overhead, cloth still
/// - DoubleToll: dropped onto one knee, hammer braced across the bowed head
/// - BellSwing: torso twisted far to the side, hammer drawn wide
/// - Stunned: slumped far forward with the hammer lowered, trembling and open for 2x follow-up hits
/// </summary>
public sealed partial class BellRinger3D : Node3D
{
    private readonly MeshBin clothBin = new(), glowBin = new();
    private readonly ArrayMesh clothMesh = new(), glowMesh = new();
    private readonly Gait gait;

    private double clock, heading, ringPulse;
    private Vector2d pos, vel;
    private Pose pose = Pose.Rest;

    /// <summary>Local pose in (forward, left, up) relative to the ghost's position and heading.</summary>
    private readonly record struct Pose(
        Vector3d BellGrip,
        double BellYaw,
        double BellPitch,
        double TorsoYaw = 0,
        double LeanForward = 0,
        double LeanLeft = 0,
        double Rise = 0,
        double Kneel = 0)
    {
        public static readonly Pose Rest = new(new(0.46, 0.0, 1.04), 0.0, -1.45);

        public static Pose Blend(in Pose a, in Pose b, double t)
        {
            double L(double x, double y) => x + (y - x) * t;
            return new(
                a.BellGrip + (b.BellGrip - a.BellGrip) * t,
                L(a.BellYaw, b.BellYaw),
                L(a.BellPitch, b.BellPitch),
                L(a.TorsoYaw, b.TorsoYaw),
                L(a.LeanForward, b.LeanForward),
                L(a.LeanLeft, b.LeanLeft),
                L(a.Rise, b.Rise),
                L(a.Kneel, b.Kneel));
        }
    }

    public BellRinger3D(Material glow, DuelGhost g)
    {
        // the iron's shader: hammered facets for the bronze (alpha 1), smooth for cloth, skin and rope (alpha 0)
        var cloth = Stage.Shade("iron");
        cloth.SetShaderParameter("lift", 0.20f);
        cloth.SetShaderParameter("rim", 0.55f);
        cloth.SetShaderParameter("rusting", 0.10f);
        cloth.SetShaderParameter("moon", 1.1f);
        AddChild(MakeMesh(clothMesh, cloth));
        AddChild(MakeMesh(glowMesh, glow));
        Dress();
        pos = g.Position;
        heading = g.Heading;
        gait = new Gait(pos, heading, 0.14);
    }

    private static MeshInstance3D MakeMesh(ArrayMesh m, Material mat) =>
        new() { Mesh = m, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    private Vector3d Turn(double forward, double left, double up, double extraYaw = 0)
    {
        double a = heading + extraYaw;
        return new(Math.Cos(a) * forward - Math.Sin(a) * left, Math.Sin(a) * forward + Math.Cos(a) * left, up);
    }

    private Vector3d At(double forward, double left, double up, double extraYaw = 0) =>
        new Vector3d(pos.x, pos.y, 0) + Turn(forward, left, up, extraYaw);

    public void Step(double dt, DuelGhost g)
    {
        clock += dt;
        vel = (g.Position - pos) / Math.Max(dt, 1e-9);
        if (vel.Length > 12) vel = vel.Normalized * 12;
        pos = g.Position;
        heading = g.Heading;

        var (want, rate) = Want(g);
        pose = Pose.Blend(pose, want, 1 - Math.Exp(-rate * dt));

        bool ringing = g.Mood == GhostMood.Attack && g.Attack?.Shape is AttackShape.Toll or AttackShape.DoubleToll;
        ringPulse += ((ringing ? 1.0 : 0.0) - ringPulse) * (1 - Math.Exp(-12 * dt));
        // on one knee the front foot goes forward and the other one back
        ReadOnlySpan<Vector2d> home = stackalloc Vector2d[] { new(-0.15, -0.34 * pose.Kneel), new(0.15, 0.42 * pose.Kneel) };
        gait.Step(dt, pos, vel, heading, home);
    }

    private (Pose, double Rate) Want(DuelGhost g)
    {
        if (g.Mood == GhostMood.Stunned)
        {
            double shake = 0.06 * Math.Sin(clock * 22);
            return (new Pose(new(0.42, -0.34, 0.52), -0.6, -1.25, TorsoYaw: 0.22, LeanForward: 0.68, LeanLeft: 0.14 + shake, Rise: -0.26, Kneel: 0.15), 11);
        }

        if (g.Attack == null)
        {
            double listenTilt = g.Mood == GhostMood.Search ? 0.16 * Math.Sin(clock * 1.9) : 0;
            double walkLean = Math.Min(0.22, vel.Length * 0.07);
            return (Pose.Rest with { LeanForward = walkLean, LeanLeft = listenTilt, BellYaw = listenTilt * 0.5 }, 8);
        }

        var a = g.Attack;
        switch (g.Mood)
        {
            case GhostMood.Windup:
            {
                double u = Math.Clamp(g.Timer / Math.Max(a.Windup, 0.01), 0, 1);
                if (a.Shape == AttackShape.Toll)
                {
                    // Stands tall and narrow, lifts the big handbell high overhead and tilted forward so the bell cone silhouette reads cleanly
                    return (new Pose(new(0.22, 0.0, 1.78 + 0.22 * u), 0.0, 1.05 + 0.30 * u, TorsoYaw: 0.0, LeanForward: -0.18, LeanLeft: 0.0, Rise: 0.18 * u, Kneel: 0.0), 12);
                }
                if (a.Shape == AttackShape.DoubleToll)
                {
                    // Drops very low onto one knee (wide hem, forward knee clearly visible outside silhouette) with bell braced high behind/across her bowed head
                    return (new Pose(new(-0.14, 0.22, 1.48 + 0.12 * u), 1.35, -0.18, TorsoYaw: 0.28 * u, LeanForward: 0.42 * u, LeanLeft: 0.14 * u, Rise: -0.54 * u, Kneel: 1.0 * u), 12);
                }
                if (a.Shape == AttackShape.BellBackSwing)
                {
                    // Coils and glances back over her shoulder, drawing the bell high across her right hip to whip behind herself
                    return (new Pose(new(-0.34, -0.78 - 0.12 * u, 1.38 + 0.16 * u), -2.35 - 0.30 * u, 0.10, TorsoYaw: -1.45 * u, LeanForward: -0.18 * u, LeanLeft: -0.34 * u, Rise: 0.04 * u, Kneel: 0.0), 14);
                }
                // BellSwing: torso twisted far to her right, bell pulled wide to the side
                return (new Pose(new(-0.08, -0.84 - 0.12 * u, 0.98), -1.35 - 0.25 * u, -0.25, TorsoYaw: -0.95 * u, LeanForward: 0.12, LeanLeft: -0.32 * u, Rise: -0.05, Kneel: 0.0), 12);
            }

            case GhostMood.Attack:
            {
                double t = Math.Clamp(g.Timer / Math.Max(a.Active, 0.01), 0, 1);
                if (a.Shape == AttackShape.Toll)
                {
                    double slam = Math.Clamp(t * 4.0, 0, 1);
                    return (new Pose(new(0.54, 0.0, 2.10 - 1.16 * slam), 0.0, -1.50, TorsoYaw: 0.0, LeanForward: 0.28 * slam, Rise: -0.06 * slam), 45);
                }
                if (a.Shape == AttackShape.DoubleToll)
                {
                    // First strike down, quick rise before DoubleTollGap, second strike down
                    bool secondPhase = g.Timer >= DuelSimulation.DoubleTollGap;
                    double sub = secondPhase
                        ? Math.Clamp((g.Timer - DuelSimulation.DoubleTollGap) * 5.0, 0, 1)
                        : Math.Clamp(g.Timer / DuelSimulation.DoubleTollGap, 0, 1);
                    double bellZ = secondPhase ? 1.65 - 0.85 * sub : (sub < 0.45 ? 0.88 : 0.88 + (sub - 0.45) / 0.55 * 0.82);
                    return (new Pose(new(0.46, 0.0, bellZ), 0.0, secondPhase ? -1.45 : (sub < 0.45 ? -1.45 : 0.85), LeanForward: 0.26, Rise: -0.34, Kneel: 0.85), 40);
                }
                if (a.Shape == AttackShape.BellBackSwing)
                {
                    // Whips bell in a wide reverse sweep behind herself
                    double backSweep = -2.6 + 3.4 * Math.Clamp(t * 1.35, 0.15, 1.0);
                    return (new Pose(new(0.76 * Math.Cos(backSweep), 0.76 * Math.Sin(backSweep), 1.02), backSweep, -0.10, TorsoYaw: backSweep * 0.45, LeanForward: 0.20, LeanLeft: 0.28 * Math.Sin(backSweep), Rise: -0.05), 60);
                }
                // BellSwing: whips bell swiftly across front 150 deg arc
                double sweep = -1.45 + 2.90 * Math.Clamp(t * 1.35, 0.15, 1.0);
                return (new Pose(new(0.72 * Math.Cos(sweep), 0.72 * Math.Sin(sweep), 0.96), sweep, -0.15, TorsoYaw: sweep * 0.55, LeanForward: 0.28, LeanLeft: 0.24 * Math.Sin(sweep), Rise: -0.06), 60);
            }

            default: // Recover
            {
                if (a.Shape == AttackShape.DoubleToll)
                    return (new Pose(new(0.44, 0.0, 0.82), 0.0, -1.35, LeanForward: 0.30, Rise: -0.22, Kneel: 0.45), 6);
                if (a.Shape is AttackShape.BellSwing or AttackShape.BellBackSwing)
                    return (new Pose(new(0.32, 0.55, 0.84), 1.15, -0.85, TorsoYaw: 0.50, LeanForward: 0.25, Rise: -0.08), 7);
                return (new Pose(new(0.48, 0.0, 0.88), 0.0, -1.40, LeanForward: 0.24, Rise: -0.08), 7);
            }
        }
    }
}
