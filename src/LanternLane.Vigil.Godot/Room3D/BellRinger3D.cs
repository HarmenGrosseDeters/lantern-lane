using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Finished procedural figure for the blind Bell-Ringer (only her look changes; combat rules stay untouched):
/// a cast bronze church bell with ornamental bands, a jagged cracked rim, and green verdigris patina as her body;
/// a folded hooded cowl with a gaunt face peering from the shadow; a forged clapper swinging beneath her rim
/// as she moves; and sculpted hooded hands gripping a braided hemp bell rope.
/// Every attack keeps its distinct silhouette telegraph before any floor cue:
/// - Rest / Search: upright bronze bell body, hands on the crimson-sally bell rope, clapper swaying gently below the cracked rim
/// - Toll: tall stance, hands hauled high up the rope, bell lifted & tilted, then yanked sharply down as the clapper rings
/// - DoubleToll: crouched low toward the slabs with bell pitched forward, two brisk rope pulls
/// - BellSwing / BellBackSwing: torso & bronze bell twisted far into the wind-up, then whipped wide through the arc
/// - Stunned: slumped far forward with bell tilted low, slack rope, and trembling clapper
/// </summary>
public sealed partial class BellRinger3D : Node3D
{
    private readonly MeshBin bodyBin = new(), clapperBin = new(), darkBin = new(), glowBin = new();
    private readonly ArrayMesh bodyMesh = new(), clapperMesh = new(), darkMesh = new(), glowMesh = new();
    private readonly MeshInstance3D bellNode;
    private readonly ShaderMaterial bronzeMat;

    private double clock, heading, prevHeading, ringPulse;
    private Vector2d pos, vel, prevVel;
    private Vector2d clapperAngle, clapperAngVel, ropeSwing;
    private Pose pose = Pose.Rest;
    private GhostMood prevMood = GhostMood.Hunt;

    // Current orthonormal bell frame in game coordinates (x=east, y=north, z=up)
    private Vector3d bellOrigin, bellFwd, bellLeft, bellUp;

    /// <summary>Local pose in bell-body coordinates (forward, left, up) and tilts.</summary>
    private readonly record struct Pose(
        Vector3d RopeHand,
        double RopeSlack = 0.0,
        double TorsoYaw = 0,
        double LeanForward = 0,
        double LeanLeft = 0,
        double Rise = 0,
        double Kneel = 0)
    {
        public static readonly Pose Rest = new(new(0.49, -0.02, 0.76));

        public static Pose Blend(in Pose a, in Pose b, double t)
        {
            double L(double x, double y) => x + (y - x) * t;
            return new(
                a.RopeHand + (b.RopeHand - a.RopeHand) * t,
                L(a.RopeSlack, b.RopeSlack),
                L(a.TorsoYaw, b.TorsoYaw),
                L(a.LeanForward, b.LeanForward),
                L(a.LeanLeft, b.LeanLeft),
                L(a.Rise, b.Rise),
                L(a.Kneel, b.Kneel));
        }
    }

    public BellRinger3D(Material stone, Material glow, DuelGhost g)
    {
        bronzeMat = Stage.Shade("bronze");
        bellNode = MakeMesh(BellRingerBell.Build(), bronzeMat);
        AddChild(bellNode);
        AddChild(MakeMesh(clapperMesh, bronzeMat));
        AddChild(MakeMesh(bodyMesh, stone));
        AddChild(MakeMesh(darkMesh, glow));
        AddChild(MakeMesh(glowMesh, glow));

        pos = g.Position;
        heading = prevHeading = g.Heading;
        // Start with a clear pendulum sway so the hanging burnished clapper peeks visibly beneath the cracked rim
        clapperAngle = new Vector2d(0.20, -0.11);
    }

    private static MeshInstance3D MakeMesh(ArrayMesh m, Material mat) =>
        new() { Mesh = m, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    private Vector3d Turn(double forward, double left, double up, double extraYaw = 0)
    {
        double a = heading + extraYaw;
        return new(Math.Cos(a) * forward - Math.Sin(a) * left, Math.Sin(a) * forward + Math.Cos(a) * left, up);
    }

    private Vector3d BellPoint(double forward, double left, double up) =>
        bellOrigin + bellFwd * forward + bellLeft * left + bellUp * up;

    public void Step(double dt, DuelGhost g)
    {
        clock += dt;
        prevVel = vel;
        vel = (g.Position - pos) / Math.Max(dt, 1e-9);
        if (vel.Length > 12) vel = vel.Normalized * 12;
        pos = g.Position;

        double dHead = (g.Heading - prevHeading) % (Math.PI * 2);
        if (dHead > Math.PI) dHead -= Math.PI * 2;
        if (dHead < -Math.PI) dHead += Math.PI * 2;
        double angVel = Math.Clamp(dHead / Math.Max(dt, 1e-4), -10, 10);
        prevHeading = heading = g.Heading;

        var (want, rate) = Want(g);
        pose = Pose.Blend(pose, want, 1 - Math.Exp(-rate * dt));

        bool ringing = g.Mood == GhostMood.Attack && g.Attack?.Shape is AttackShape.Toll or AttackShape.DoubleToll;
        ringPulse += ((ringing ? 1.0 : 0.0) - ringPulse) * (1 - Math.Exp(-12 * dt));

        // Damped 2D pendulum physics for the hanging bronze clapper
        var acc = (vel - prevVel) / Math.Max(dt, 1e-4);
        if (acc.Length > 24) acc = acc.Normalized * 24;
        var fwd = new Vector2d(Math.Cos(heading), Math.Sin(heading));
        var left = new Vector2d(-fwd.y, fwd.x);

        double moveDrive = Math.Min(1.0, vel.Length / 2.0);
        var drive = -acc * 0.16 - vel * 0.65 + left * (angVel * 0.28 + moveDrive * Math.Sin(clock * 6.4) * 2.8);
        // Gentle living sway even while listening at rest so the hanging clapper always reads as swinging weight
        drive += fwd * (Math.Sin(clock * 2.1) * 1.9) + left * (Math.Cos(clock * 1.7) * 1.6);

        if (g.Mood == GhostMood.Attack && prevMood != GhostMood.Attack && g.Attack != null)
        {
            if (g.Attack.Shape is AttackShape.Toll or AttackShape.DoubleToll)
                clapperAngVel += fwd * 4.6 + left * 1.8;
            else if (g.Attack.Shape is AttackShape.BellSwing or AttackShape.BellBackSwing)
                clapperAngVel += left * 5.2;
        }
        else if (ringing)
        {
            drive += fwd * (Math.Sin(clock * 18.0) * 9.5) + left * (Math.Cos(clock * 15.0) * 7.0);
        }
        prevMood = g.Mood;

        clapperAngVel += (drive - clapperAngle * 13.5 - clapperAngVel * 2.2) * dt;
        clapperAngle += clapperAngVel * dt;
        if (clapperAngle.Length > 0.38)
        {
            clapperAngle = clapperAngle.Normalized * 0.38;
            clapperAngVel *= -0.45;
        }

        var wantRope = -vel * 0.16 + left * (Math.Sin(clock * 2.3) * 0.12 + angVel * 0.08);
        ropeSwing += (wantRope - ropeSwing) * (1 - Math.Exp(-6.5 * dt));
    }

    private (Pose, double Rate) Want(DuelGhost g)
    {
        if (g.Mood == GhostMood.Stunned)
        {
            double shake = 0.06 * Math.Sin(clock * 22);
            return (new Pose(new(0.49, -0.10, 0.50), RopeSlack: 0.9, TorsoYaw: 0.20, LeanForward: 0.62, LeanLeft: 0.14 + shake, Rise: -0.22, Kneel: 0.20), 11);
        }

        if (g.Attack == null)
        {
            double listenTilt = g.Mood == GhostMood.Search ? 0.14 * Math.Sin(clock * 1.9) : 0;
            double walkLean = Math.Min(0.20, vel.Length * 0.06);
            double handBob = 0.025 * Math.Sin(clock * 2.6);
            return (Pose.Rest with { RopeHand = new(0.49, -0.02, 0.76 + handBob), LeanForward = walkLean, LeanLeft = listenTilt }, 8);
        }

        var a = g.Attack;
        switch (g.Mood)
        {
            case GhostMood.Windup:
            {
                double u = Math.Clamp(g.Timer / Math.Max(a.Windup, 0.01), 0, 1);
                if (a.Shape == AttackShape.Toll)
                    return (new Pose(new(0.44, -0.05, 0.94 + 0.26 * u), RopeSlack: 0.0, TorsoYaw: 0.0, LeanForward: -0.22 * u, LeanLeft: 0.0, Rise: 0.22 * u, Kneel: 0.0), 12);
                if (a.Shape == AttackShape.DoubleToll)
                    return (new Pose(new(0.47, 0.06, 0.90 + 0.14 * u), RopeSlack: 0.0, TorsoYaw: 0.22 * u, LeanForward: 0.36 * u, LeanLeft: 0.14 * u, Rise: -0.34 * u, Kneel: 1.0 * u), 12);
                if (a.Shape == AttackShape.BellBackSwing)
                    return (new Pose(new(0.35, -0.32 - 0.08 * u, 0.86 + 0.12 * u), RopeSlack: 0.0, TorsoYaw: -1.30 * u, LeanForward: -0.14 * u, LeanLeft: -0.34 * u, Rise: 0.05 * u, Kneel: 0.0), 14);
                return (new Pose(new(0.39, -0.34 - 0.08 * u, 0.80), RopeSlack: 0.0, TorsoYaw: -0.90 * u, LeanForward: 0.10, LeanLeft: -0.30 * u, Rise: -0.04, Kneel: 0.0), 12);
            }

            case GhostMood.Attack:
            {
                double t = Math.Clamp(g.Timer / Math.Max(a.Active, 0.01), 0, 1);
                if (a.Shape == AttackShape.Toll)
                {
                    double pull = Math.Clamp(t * 4.5, 0, 1);
                    return (new Pose(new(0.51, -0.02, 1.12 - 0.56 * pull), RopeSlack: 0.0, TorsoYaw: 0.0, LeanForward: 0.26 * pull, Rise: -0.06 * pull), 45);
                }
                if (a.Shape == AttackShape.DoubleToll)
                {
                    bool secondPhase = g.Timer >= DuelSimulation.DoubleTollGap;
                    double sub = secondPhase
                        ? Math.Clamp((g.Timer - DuelSimulation.DoubleTollGap) * 5.0, 0, 1)
                        : Math.Clamp(g.Timer / DuelSimulation.DoubleTollGap, 0, 1);
                    double handZ = secondPhase ? 1.04 - 0.48 * sub : (sub < 0.45 ? 0.56 : 0.56 + (sub - 0.45) / 0.55 * 0.48);
                    return (new Pose(new(0.50, 0.0, handZ), RopeSlack: 0.0, LeanForward: 0.24, Rise: -0.26, Kneel: 0.85), 40);
                }
                if (a.Shape == AttackShape.BellBackSwing)
                {
                    double backSweep = -2.3 + 3.0 * Math.Clamp(t * 1.35, 0.15, 1.0);
                    return (new Pose(new(0.49, 0.30 * Math.Sin(backSweep), 0.76), RopeSlack: 0.1, TorsoYaw: backSweep * 0.48, LeanForward: 0.18, LeanLeft: 0.26 * Math.Sin(backSweep), Rise: -0.04), 60);
                }
                double sweep = -1.35 + 2.70 * Math.Clamp(t * 1.35, 0.15, 1.0);
                return (new Pose(new(0.51, 0.32 * Math.Sin(sweep), 0.74), RopeSlack: 0.1, TorsoYaw: sweep * 0.55, LeanForward: 0.24, LeanLeft: 0.24 * Math.Sin(sweep), Rise: -0.05), 60);
            }

            default: // Recover
            {
                if (a.Shape == AttackShape.DoubleToll)
                    return (new Pose(new(0.49, -0.02, 0.64), RopeSlack: 0.3, LeanForward: 0.24, Rise: -0.18, Kneel: 0.45), 6);
                if (a.Shape is AttackShape.BellSwing or AttackShape.BellBackSwing)
                    return (new Pose(new(0.47, 0.20, 0.70), RopeSlack: 0.2, TorsoYaw: 0.42, LeanForward: 0.20, Rise: -0.06), 7);
                return (new Pose(new(0.49, -0.02, 0.66), RopeSlack: 0.25, LeanForward: 0.20, Rise: -0.06), 7);
            }
        }
    }

    private void UpdateBellTransform()
    {
        double tremble = ringPulse > 0.05 ? 0.024 * ringPulse * Math.Sin(clock * 48) : 0;
        double baseZ = Math.Max(0.14, 0.35 + pose.Rise * 0.62 - pose.Kneel * 0.15);
        bellOrigin = new Vector3d(pos.x, pos.y, 0) + Turn(0, tremble, baseZ);

        double yaw = heading + pose.TorsoYaw;
        var f0 = new Vector3d(Math.Cos(yaw), Math.Sin(yaw), 0);
        var l0 = new Vector3d(-Math.Sin(yaw), Math.Cos(yaw), 0);
        var u0 = new Vector3d(0, 0, 1);

        double pitch = pose.LeanForward * 0.50;
        double cp = Math.Cos(pitch), sp = Math.Sin(pitch);
        var f1 = f0 * cp - u0 * sp;
        var u1 = u0 * cp + f0 * sp;

        double roll = pose.LeanLeft * 0.42;
        double cr = Math.Cos(roll), sr = Math.Sin(roll);
        var l2 = l0 * cr - u1 * sr;
        var u2 = u1 * cr + l0 * sr;

        bellFwd = f1.Normalized;
        bellLeft = l2.Normalized;
        bellUp = u2.Normalized;

        // Place the static cached cast bronze bell mesh into the exact orthonormal frame (zero per-frame mesh rebuild!)
        bellNode.Transform = new Transform3D(
            new Basis(MeshBin.ToGodot(bellFwd), MeshBin.ToGodot(bellUp), MeshBin.ToGodot(-bellLeft)),
            MeshBin.ToGodot(bellOrigin));
    }

    public void Draw(DuelGhost g)
    {
        bodyBin.Clear();
        clapperBin.Clear();
        darkBin.Clear();
        glowBin.Clear();

        UpdateBellTransform();

        float flashAmt = g.Flash > 0 ? 0.72f : 0.0f;
        bronzeMat.SetShaderParameter("flash", flashAmt);
        var clothTint = g.Flash > 0 ? new Color(1.45f, 1.38f, 1.25f) : Colors.White;

        // 1. Draped crypt-linen shoulder mantle, folded hood cowl, and gaunt blind face in the hood shadow
        DrawMantle(clothTint);
        var headCenter = DrawHoodAndFace(clothTint);

        // 2. Heavy forged iron-and-bronze clapper swinging beneath the cracked rim
        DrawClapper();

        // 3. Braided hemp bell rope with crimson-ochre wool sally, wide creased sleeves, and pale hands on the rope
        DrawRopeAndArms(clothTint);

        // 4. Gameplay telegraphs (identical rules, rendered crisply on her finished silhouette)
        // Subtle amber brow gleam under the hood when she expects a repeated habit
        if (g.Expects != Habit.None && g.Mood != GhostMood.Stunned)
        {
            var amber = new Color(1.0f, 0.72f, 0.24f, 0.92f);
            var brow = headCenter + bellFwd * 0.21 + bellUp * 0.05;
            Hunter3D.Ring(glowBin, brow + bellLeft * 0.12, brow - bellLeft * 0.12, 0.022, 0.022, amber, 6);
        }

        // Warm bronze resonance shimmer along the cracked rim right when a sound ring launches or locks
        bool locked = g.Mood == GhostMood.Windup && g.Attack != null && g.Timer > g.Attack.Windup - GhostAttack.Lock;
        if (ringPulse > 0.10 || locked)
        {
            float strength = locked ? 0.85f : (float)ringPulse;
            var brassGlow = new Color(1.0f * strength, 0.76f * strength, 0.34f * strength, 0.88f);
            const int segs = 28;
            for (int i = 0; i < segs; i++)
            {
                double a0 = i * Math.PI * 2 / segs, a1 = (i + 1) * Math.PI * 2 / segs;
                var p0 = BellPoint(Math.Cos(a0) * (BellRingerBell.LipRadius + 0.02), Math.Sin(a0) * (BellRingerBell.LipRadius + 0.02), 0.01);
                var p1 = BellPoint(Math.Cos(a1) * (BellRingerBell.LipRadius + 0.02), Math.Sin(a1) * (BellRingerBell.LipRadius + 0.02), 0.01);
                Hunter3D.Ring(glowBin, p0, p1, 0.022, 0.022, brassGlow, 5);
            }
        }

        // Stun halo sparks above her hood when opened by a back cut
        if (g.Mood == GhostMood.Stunned)
        {
            var stunCol = new Color(1.0f, 0.82f, 0.42f, 0.85f);
            for (int i = 0; i < 4; i++)
            {
                double a = clock * 4.5 + i * Math.PI * 0.5;
                var m = headCenter + new Vector3d(Math.Cos(a) * 0.38, Math.Sin(a) * 0.38, 0.30);
                Hunter3D.Ring(glowBin, m - new Vector3d(0, 0, 0.04), m + new Vector3d(0, 0, 0.04), 0.04, 0.01, stunCol, 5);
            }
        }

        bodyBin.Commit(bodyMesh);
        clapperBin.Commit(clapperMesh);
        darkBin.Commit(darkMesh);
        glowBin.Commit(glowMesh);
    }
}
