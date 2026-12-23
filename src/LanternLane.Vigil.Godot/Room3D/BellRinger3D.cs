using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Grey-shapes playtest figure for the blind Bell-Ringer:
/// heavy wax-grey draped silhouette, blindfolded hood (clear front vs exposed back), and a large brass-grey handbell
/// held in both hands. Every attack starts from a distinct pose so the outline reads before any floor cue:
/// - Rest / Search: upright, bell held squarely at the chest
/// - Toll: tall stance, bell lifted straight overhead, cloth still
/// - DoubleToll: dropped onto one knee, bell held high overhead
/// - BellSwing: torso twisted far to the side, bell drawn wide to one side
/// - Stunned: slumped far forward with bell lowered, trembling and open for 2x follow-up hits
/// </summary>
public sealed partial class BellRinger3D : Node3D
{
    private readonly MeshBin bodyBin = new(), bellBin = new(), glowBin = new();
    private readonly ArrayMesh bodyMesh = new(), bellMesh = new(), glowMesh = new();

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

    public BellRinger3D(Material stone, Material glow, DuelGhost g)
    {
        AddChild(MakeMesh(bodyMesh, stone));
        AddChild(MakeMesh(bellMesh, stone));
        AddChild(MakeMesh(glowMesh, glow));
        pos = g.Position;
        heading = g.Heading;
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
                    return (new Pose(new(0.28, 0.0, 1.98 + 0.24 * u), 0.0, -0.35 + 0.15 * u, TorsoYaw: 0.0, LeanForward: -0.18, LeanLeft: 0.0, Rise: 0.18 * u, Kneel: 0.0), 12);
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

    public void Draw(DuelGhost g)
    {
        bodyBin.Clear();
        bellBin.Clear();
        glowBin.Clear();

        // Neutral grey-shapes palette (wax-grey robe, pale back seam, dark blindfold, warm grey-brass handbell)
        bool flash = g.Flash > 0;
        Color waxGrey = flash ? new Color(0.95f, 0.92f, 0.86f) : new Color(0.74f, 0.72f, 0.68f);
        Color skirtDark = flash ? new Color(0.84f, 0.81f, 0.76f) : new Color(0.56f, 0.55f, 0.52f);
        Color backStripe = new Color(0.86f, 0.84f, 0.80f);
        Color blindfold = new Color(0.16f, 0.15f, 0.17f);
        Color bellBrass = flash ? new Color(0.98f, 0.90f, 0.68f) : new Color(0.74f, 0.66f, 0.48f);
        Color bellRim = new Color(0.84f, 0.76f, 0.56f);
        Color handleGrey = new Color(0.32f, 0.30f, 0.28f);

        // Subtle cloth vibration while ringing (still during Toll wind-up as described in the design sheet)
        double tremble = ringPulse > 0.05 ? 0.025 * ringPulse * Math.Sin(clock * 46) : 0;
        double waistZ = Math.Max(0.36, 0.86 + pose.Rise * 0.78);
        double shoulderZ = Math.Max(0.72, 1.38 + pose.Rise);

        // 1. Heavy draped grey skirt (wider, lower puddle on the slabs when kneeling in DoubleToll)
        double hemR = 0.49 + 0.24 * pose.Kneel;
        var hemCenter = At(-0.04, tremble, 0.08);
        var midCenter = At(0.02 + pose.LeanForward * 0.14, pose.LeanLeft * 0.14 + tremble * 0.7, waistZ * 0.54);
        var waistCenter = At(0.04 + pose.LeanForward * 0.28, pose.LeanLeft * 0.28, waistZ);
        var chestCenter = At(0.06 + pose.LeanForward * 0.46, pose.LeanLeft * 0.46, shoulderZ);

        Hunter3D.Ring(bodyBin, hemCenter, midCenter, hemR, 0.43 + 0.14 * pose.Kneel, skirtDark, 12);
        Hunter3D.Ring(bodyBin, midCenter, waistCenter, 0.43 + 0.14 * pose.Kneel, 0.34, waxGrey, 12);
        Hunter3D.Ring(bodyBin, waistCenter, chestCenter, 0.34, 0.31, waxGrey, 12);

        // Unmistakable forward-bent knee + trailing folded leg during DoubleToll crouch ("one knee down")
        if (pose.Kneel > 0.15)
        {
            var hip = At(0.14, 0.24, waistZ * 0.85);
            var knee = At(0.72 * pose.Kneel, 0.40 * pose.Kneel, 0.22);
            var foot = At(0.50 * pose.Kneel, 0.38 * pose.Kneel, 0.08);
            Hunter3D.Ring(bodyBin, hip, knee, 0.16, 0.13, waxGrey, 8);
            Hunter3D.Ring(bodyBin, knee, foot, 0.12, 0.10, skirtDark, 8);
        }

        // Exposed pale back panel / shawl seam so the player clearly reads which side is her back
        var backLow = waistCenter + Turn(-0.33, 0, -0.05, pose.TorsoYaw);
        var backHigh = chestCenter + Turn(-0.29, 0, 0.02, pose.TorsoYaw);
        Hunter3D.Ring(bodyBin, backLow, backHigh, 0.13, 0.15, backStripe, 6);

        // 2. Draped hood + blindfolded head (NO glowing eyes — she is blind)
        var headCenter = chestCenter + Turn(0.06 + pose.LeanForward * 0.10, pose.LeanLeft * 0.08, 0.24, pose.TorsoYaw * 0.65);
        Hunter3D.Ring(bodyBin, headCenter + new Vector3d(0, 0, -0.18), headCenter + new Vector3d(0, 0, 0.18), 0.23, 0.19, waxGrey, 10);
        Hunter3D.Ring(bodyBin, headCenter + new Vector3d(0, 0, 0.18), headCenter + new Vector3d(0, 0, 0.26), 0.19, 0.05, waxGrey, 10);

        // Blindfold strip across the front face
        var bandCenter = headCenter + Turn(0.03, 0, 0.02, pose.TorsoYaw * 0.65);
        Hunter3D.Ring(bodyBin, bandCenter + new Vector3d(0, 0, -0.045), bandCenter + new Vector3d(0, 0, 0.055), 0.215, 0.215, blindfold, 10);

        // Subtle amber brow indicator when she expects a repeated habit (rule 5)
        if (g.Expects != Habit.None && g.Mood != GhostMood.Stunned)
        {
            var amber = new Color(1.0f, 0.72f, 0.24f, 0.92f);
            var brow = headCenter + Turn(0.14, 0, 0.06, pose.TorsoYaw * 0.65);
            var browL = brow + Turn(0.03, 0.13, 0, pose.TorsoYaw * 0.65);
            var browR = brow + Turn(0.03, -0.13, 0, pose.TorsoYaw * 0.65);
            Hunter3D.Ring(glowBin, browL, browR, 0.028, 0.028, amber, 6);
        }

        // 3. Large handbell (as large as her head) held in BOTH hands
        var grip = At(pose.BellGrip.x, pose.BellGrip.y, Math.Max(0.32, pose.BellGrip.z));
        var bellAxis = Turn(Math.Cos(pose.BellYaw) * Math.Cos(pose.BellPitch), Math.Sin(pose.BellYaw) * Math.Cos(pose.BellPitch), Math.Sin(pose.BellPitch));
        if (bellAxis.LengthSquared < 1e-6) bellAxis = new Vector3d(0, 0, -1);
        bellAxis.Normalize();

        // Wooden grip handle + crown + bell body + wide flared rim + clapper
        var handleEnd = grip - bellAxis * 0.22;
        var crown = grip + bellAxis * 0.04;
        var waist = grip + bellAxis * 0.22;
        var mouth = grip + bellAxis * 0.44;
        var clapper = grip + bellAxis * 0.46;

        Hunter3D.Ring(bellBin, handleEnd, crown, 0.036, 0.044, handleGrey, 7);
        Hunter3D.Ring(bellBin, crown, waist, 0.095, 0.16, bellBrass, 12);
        Hunter3D.Ring(bellBin, waist, mouth, 0.16, 0.26, bellBrass, 12);
        Hunter3D.Ring(bellBin, mouth - bellAxis * 0.03, mouth + bellAxis * 0.02, 0.265, 0.275, bellRim, 12);
        Hunter3D.Ring(bellBin, clapper - bellAxis * 0.06, clapper + bellAxis * 0.03, 0.055, 0.040, handleGrey, 8);

        // Warm brass rim glow right when the sound ring launches (or during late locked wind-up)
        bool locked = g.Mood == GhostMood.Windup && g.Attack != null && g.Timer > g.Attack.Windup - GhostAttack.Lock;
        if (ringPulse > 0.1 || locked)
        {
            float strength = locked ? 0.85f : (float)ringPulse;
            var brassGlow = new Color(1.0f * strength, 0.78f * strength, 0.36f * strength, 0.90f);
            Hunter3D.Ring(glowBin, mouth - bellAxis * 0.02, mouth + bellAxis * 0.03, 0.285, 0.295, brassGlow, 12);
        }

        // Stun halo when opened from a cut from behind
        if (g.Mood == GhostMood.Stunned)
        {
            var stunCol = new Color(1.0f, 0.82f, 0.42f, 0.85f);
            for (int i = 0; i < 4; i++)
            {
                double a = clock * 4.5 + i * Math.PI * 0.5;
                var m = headCenter + new Vector3d(Math.Cos(a) * 0.38, Math.Sin(a) * 0.38, 0.24);
                Hunter3D.Ring(glowBin, m - new Vector3d(0, 0, 0.04), m + new Vector3d(0, 0, 0.04), 0.04, 0.01, stunCol, 5);
            }
        }

        // 4. Both arms reaching from shoulders to grip the bell handle together
        bool overhead = grip.z > shoulderZ + 0.22;
        foreach (double side in new[] { 1.0, -1.0 })
        {
            var shoulder = chestCenter + Turn(0.02, 0.33 * side, -0.04, pose.TorsoYaw);
            var hand = grip - bellAxis * (side > 0 ? 0.05 : 0.16) + Turn(0, 0.04 * side, 0, pose.TorsoYaw);
            var elbowHint = overhead
                ? shoulder + Turn(0.15, 0.85 * side, 0.45, pose.TorsoYaw)
                : shoulder + Turn(-0.15, 0.65 * side, -0.30, pose.TorsoYaw);
            var elbow = Hunter3D.Bend(shoulder, hand, 0.52, 0.52, elbowHint);
            Hunter3D.Ring(bodyBin, shoulder, elbow, 0.105, 0.082, waxGrey, 7);
            Hunter3D.Ring(bodyBin, elbow, hand, 0.082, 0.055, waxGrey, 7);
            Hunter3D.Ring(bodyBin, hand - bellAxis * 0.04, hand + bellAxis * 0.04, 0.062, 0.062, skirtDark, 6);
        }

        bodyBin.Commit(bodyMesh);
        bellBin.Commit(bellMesh);
        glowBin.Commit(glowMesh);
    }
}
