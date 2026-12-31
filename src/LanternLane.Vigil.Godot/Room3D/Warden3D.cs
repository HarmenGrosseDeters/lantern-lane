using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The verger who puts out the lights: a ghost in full armour with a long pole and a smoking bell. The iron of his chest and shoulders
/// is the plate of the rules. Every point of the plate lies
/// straight above its point in the rules, so a cut appears exactly where the blade went through.
/// </summary>
public sealed partial class Warden3D : Node3D
{
    private readonly MeshBin veil = new(), dark = new(), eyes = new(), iron = new();
    private readonly ArrayMesh veilMesh = new(), darkMesh = new(), eyeMesh = new(), ironMesh = new(), plateMesh = new();
    private readonly MeshInstance3D plate, tools;
    private readonly Material beatenIron;
    private readonly ShaderMaterial spirit;

    /// <summary>The ghost turns thin where it would hide this point.</summary>
    public Vector3 SeenThrough
    {
        set
        {
            spirit.SetShaderParameter("seen_through", value);
            ((ShaderMaterial)beatenIron).SetShaderParameter("seen_through", value);
        }
    }

    private readonly KusterMotion motion;
    private readonly bool helper;
    private int plateVersion = -1;
    /// <summary>What it wore at first: some helpers of the verger have a closed bell.</summary>
    private GeneralPolygon2d? uncut;
    private bool covers;
    private double cover, load, breath = 1;
    private double clock, heading, seen = 1, blaze = 1;
    private Vector2d pos, vel;
    private Vector3d skull, tip;
    private Pose pose = Pose.Rest;

    /// <summary>Grip is (forward, left, up); the pole points from there at Yaw (left of the heading) and Pitch and reaches Ahead metres past the grip.</summary>
    private readonly record struct Pose(Vector3d Grip, double Yaw, double Pitch, double Ahead, double LeanForward = 0, double LeanLeft = 0, double Rise = 0, double Mouth = 1)
    {
        public static readonly Pose Rest = new(new(0.42, -0.72, 1.05), -0.2, 1.45, 1.35);

        public static Pose Blend(in Pose a, in Pose b, double t)
        {
            double L(double x, double y) => x + (y - x) * t;
            return new(a.Grip + (b.Grip - a.Grip) * t, L(a.Yaw, b.Yaw), L(a.Pitch, b.Pitch), L(a.Ahead, b.Ahead), L(a.LeanForward, b.LeanForward),
                L(a.LeanLeft, b.LeanLeft), L(a.Rise, b.Rise), L(a.Mouth, b.Mouth));
        }
    }

    /// <summary>The mouth of the snuffer, for sparks and sounds.</summary>
    public Vector3d Tip => tip;

    /// <summary>The middle of a block that it holds over its head.</summary>
    public Vector3d Overhead => At(0.02 + pose.LeanForward * 0.5, 0, (helper ? 2.32 : 2.80) + pose.Rise);

    public Warden3D(Material stone, Material glow, DuelGhost g)
    {
        spirit = Stage.Shade("spirit");
        AddChild(Mesh(veilMesh, spirit));
        AddChild(Mesh(darkMesh, glow));
        AddChild(Mesh(eyeMesh, glow));
        AddChild(tools = Mesh(ironMesh, beatenIron = Stage.Shade("iron")));
        AddChild(plate = Mesh(plateMesh, beatenIron));
        helper = g.Helper;
        var metal = (ShaderMaterial)beatenIron;
        metal.SetShaderParameter("lift", helper ? 0.06f : 0.22f);
        metal.SetShaderParameter("rim", helper ? 0.35f : 0.55f);
        if (!helper)
        {
            metal.SetShaderParameter("rusting", 0.12f);
            metal.SetShaderParameter("moon", 1.2f);
        }
        Beat(g);
        PutOn(wait: true);
        pos = g.Position;
        heading = g.Heading;
        motion = new KusterMotion(g);
        Place();
        if (helper) Sew();
        for (int i = 0; i < 160; i++) Step(1 / 60.0, g, g.Position + g.Facing * 4);
    }

    private bool broken;

    /// <summary>What of cut poles sticks in stone, and whether that stone still stands.</summary>
    public IReadOnlyList<(PoleRest Pole, bool Holds)> Rests { get; set; } = Array.Empty<(PoleRest, bool)>();

    private static MeshInstance3D Mesh(ArrayMesh m, Material mat) => new() { Mesh = m, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    private Vector3d Turn(double forward, double left, double up) =>
        new(Math.Cos(heading) * forward - Math.Sin(heading) * left, Math.Sin(heading) * forward + Math.Cos(heading) * left, up);

    private Vector3d At(double forward, double left, double up) => new Vector3d(pos.x, pos.y, 0) + Turn(forward, left, up);

    private void Place()
    {
        double sway = Math.Sin(clock * 1.3);
        skull = helper ? At(0.10 + pose.LeanForward * 0.45, pose.LeanLeft * 0.45 + 0.02 * sway, 1.66 + pose.Rise + 0.03 * Math.Sin(clock * 2.1))
            : At(0.12 + pose.LeanForward * 0.45 + 0.08 * motion.Pose.Nod, pose.LeanLeft * 0.45 + 0.012 * sway, 2.07 + Up + 0.015 * Math.Sin(clock * 2.1));
    }

    // how far the whole of the iron is above or below where it stands at rest
    private double Up => helper ? pose.Rise : pose.Rise - Math.Max(0, motion.Hip(0).z + motion.Hip(1).z < 2 * KusterMotion.HipHigh ? KusterMotion.HipHigh - (motion.Hip(0).z + motion.Hip(1).z) / 2 : 0);

    public void Step(double dt, DuelGhost g, Vector2d hunter)
    {
        clock += dt;
        vel = (g.Position - pos) / Math.Max(dt, 1e-9);
        if (vel.Length > 12) vel = vel.Normalized * 12;
        pos = g.Position;
        heading = g.Heading;
        var (want, rate) = Want(g);
        // no hand's width longer than what the hunter has left him
        broken = g.Pole < DuelSimulation.WholePole;
        if (broken) want = want with { Ahead = Math.Min(want.Ahead, g.Pole - 0.35) };
        pose = Pose.Blend(pose, want, 1 - Math.Exp(-rate * dt));
        seen += ((g.InDark ? 0.42 : 1) - seen) * (1 - Math.Exp(-6 * dt));
        cover += ((covers ? 1 : 0) - cover) * (1 - Math.Exp(-34 * dt));
        bool lifts = g is { Mood: GhostMood.Windup, Attack.Shape: AttackShape.Throw } && g.Timer > 0.1;
        load += ((lifts ? 1 : 0) - load) * (1 - Math.Exp((lifts ? -12 : -22) * dt));
        breath += ((g.Faded ? 0.30 : 1) - breath) * (1 - Math.Exp(-10 * dt));
        blaze += ((g.Mood == GhostMood.Windup && g.Timer > g.Attack!.Windup - GhostAttack.Lock ? 2.6 : 1) - blaze) * (1 - Math.Exp(-30 * dt));
        spirit.SetShaderParameter("glow", (float)(seen * (g.Flash > 0 ? 2.4 : g.Seal != null ? 1.5 : 1.0)));
        var hangs = new Vector3d(-vel.x, -vel.y, 0) * 0.10 + new Vector3d(Math.Sin(clock * 2.3), Math.Cos(clock * 1.9), 0) * 0.05;
        swing += (hangs - swing) * (1 - Math.Exp(-7 * dt));
        if (!helper) motion.Step(dt, g);
        Place();
        if (helper) Flutter(dt);
    }

    /// <summary>
    /// The outline tells the attack: pole drawn back level = sweep; held high first = the late sweep; straight up behind the head =
    /// the blow down; stretched across to the front or trailing far behind = the hooks to its left and right.
    /// </summary>
    private (Pose, double Rate) Want(DuelGhost g)
    {
        bool blinded = g.Blinded && (g.Mood is GhostMood.Stunned or GhostMood.Recover);
        // with the short pole one hand is enough: the other is before his eyes when he waits for the glare
        covers = blinded || DuelSimulation.Shields(g);
        if (blinded && g.Mood == GhostMood.Recover) return (new(new(0.30, -0.60, 0.80), -0.5, 0.5, 1.35, -0.15, -0.15, 0, 1.2), 14);
        if (blinded)
        {
            // leans back from the light, the pole drops, the free arm goes before the eyes
            double sway = 0.10 * Math.Sin(clock * 9);
            return (new(new(0.20, -0.70, 0.60), -1.0, -0.45, 1.3, -0.35, 0.25 + sway, -0.10, 2.2), 16);
        }
        if (g.Mood == GhostMood.Stunned)
        {
            double shake = 0.05 * Math.Sin(clock * 21);
            return (new(new(0.35, -0.55, 0.62), -0.7, -0.38, 1.3, 0.75, 0.20 + shake, -0.20, 1.9), 9);
        }
        if (g.Mood == GhostMood.Stuck)
        {
            var to = g.StuckAt - g.Position;
            double at = Math.IEEERemainder(Math.Atan2(to.y, to.x) - g.Heading, Math.PI * 2), pull = 0.05 * Math.Max(0, Math.Sin(g.Timer * 11));
            return (new(new(0.45 * Math.Cos(at), 0.45 * Math.Sin(at), 0.95 + pull), at, 0.05, to.Length - 0.45, -0.30, 0, -0.06, 1.8), 60);
        }
        if (g.Attack == null) return (Pose.Rest with { LeanForward = Math.Min(0.35, vel.Length * 0.09), Mouth = g.RunsForGap ? 2.0 : 1 }, 7);
        var a = g.Attack;
        double mid = a.Offset * Math.PI / 180, half = a.Arc * Math.PI / 360, from = mid - half;
        double turned = Math.IEEERemainder(Math.Atan2(g.AttackDir.y, g.AttackDir.x) - g.Heading, Math.PI * 2);
        switch (g.Mood)
        {
            case GhostMood.Windup:
                double u = g.Timer / a.Windup;
                // level at the hip, the end pointing at the hunter: drawn back the whole time
                if (a.Shape == AttackShape.Thrust)
                    return (new(new(-0.15 - 0.30 * u, -0.45, 0.95), turned, 0.06, 1.75, -0.15, -0.10, -0.08, 1.4), 9);
                if (a.Shape == AttackShape.Throw)
                    return g.Timer < 0.32 ? (new(new(-0.30, -0.62, 0.80), -0.4, 1.40, 1.35, 0.95, 0, -0.30, 1.4), 12) : (new(new(-0.30, -0.62, 0.95), -0.4, 1.45, 1.35, -0.40, 0, 0.20, 2.0), 11);
                if (a.Shape == AttackShape.Slam)
                    return (new(new(0.05, -0.30, 1.55), 0, 1.75 + 0.18 * u, 1.75, -0.35, 0, 0.26, 1.6), 9);
                if (a.Shape == AttackShape.LateSweep && u < 0.62)
                    return (new(new(0.0, -0.55, 1.65), -0.9, 1.10, 1.7, -0.15, -0.35, 0.18, 0.7), 9);
                double back = a.Shape == AttackShape.HookLeft ? 0.35 : a.Shape == AttackShape.HookRight ? 0.45 : 0.55;
                return (new(new(-0.05 + 0.25 * Math.Cos(from), 0.62 * Math.Sin(from) - 0.1, 1.0), from - back * u, 0.10, a.Shape == AttackShape.HookLeft ? 1.2 : 1.75,
                    0.10, a.Shape == AttackShape.HookLeft ? 0.55 : a.Shape == AttackShape.HookRight ? -0.60 : -0.30, -0.04, 1.3), a.Shape == AttackShape.LateSweep ? 16 : 9);
            case GhostMood.Attack:
                if (a.Shape == AttackShape.Throw) return (new(new(-0.20, -0.62, 0.85), -0.4, 1.30, 1.35, 0.95, 0, -0.10, 2.4), 40);
                double t = g.Timer / a.Active;
                if (a.Shape == AttackShape.Slam)
                {
                    double down = Math.Clamp(t * 1.6, 0, 1);
                    return (new(new(0.55, -0.12, 1.55 - 1.05 * down), turned, 1.9 * (1 - down) - 0.12 * down, a.Reach - 0.55, 0.85 * down, 0, -0.12, 2.2), 90);
                }
                if (a.Shape == AttackShape.Thrust)
                    return (new(new(0.75 * Math.Cos(turned), 0.75 * Math.Sin(turned) - 0.05, 0.95), turned, -0.04, a.Reach - 0.75, 0.70, 0, -0.12, 2.2), 90);
                double yaw = from + 2 * half * Math.Clamp(t * 1.2, 0.2, 1);
                return (new(new(0.45 * Math.Cos(yaw), 0.45 * Math.Sin(yaw), 0.90), yaw, -0.16, a.Reach - 0.45, 0.35, 0.5 * Math.Sin(yaw), -0.05, 2.0), 90);
            default:
                if (a.Shape == AttackShape.Throw) return (new(new(0.10, -0.68, 0.90), -0.3, 1.25, 1.35, 0.45, 0, -0.08, 1), 7);
                if (a.Shape == AttackShape.Thrust)
                    return (new(new(0.45, -0.30, 0.80), turned, -0.25, 1.6, 0.40, 0, -0.10, 0.8), 6);
                double end = a.Shape == AttackShape.Slam ? turned : mid + half;
                return (new(new(0.45 * Math.Cos(end), 0.45 * Math.Sin(end), 0.74), end + 0.15, -0.34, 1.6, 0.55, 0.25 * Math.Sin(end), -0.14, 0.6), 7);
        }
    }

    public void Draw(DuelGhost g)
    {
        if (beaten == null && g.ArmourVersion != plateVersion) Beat(g);
        PutOn(wait: false);
        plate.Visible = g.Armour != null;
        // on its way to a block all of it is only a breath, iron too
        plate.MaterialOverride = breath < 0.8 ? spirit : beatenIron;
        tools.MaterialOverride = breath < 0.8 ? spirit : beatenIron;
        spirit.SetShaderParameter("breath", (float)breath);
        plate.Position = MeshBin.ToGodot(new Vector3d(pos.x, pos.y, helper ? pose.Rise - Stoop : Up));
        plate.Rotation = new Vector3(0, (float)heading, 0);

        veil.Clear();
        dark.Clear();
        eyes.Clear();
        iron.Clear();
        float solid = (float)Math.Clamp(0.35 + 0.65 * seen, 0, 1);
        if (helper) DrawHelper(g, solid);
        else DrawVerger(g, solid);
        veil.Commit(veilMesh);
        dark.Commit(darkMesh);
        eyes.Commit(eyeMesh);
        iron.Commit(ironMesh);
    }

    /// <summary>The pole where the pose holds it, its foot and its head kept above the floor.</summary>
    private (Vector3d Grip, Vector3d Dir, Vector3d Butt, Vector3d End) Held(double up)
    {
        var grip = At(pose.Grip.x, pose.Grip.y, pose.Grip.z + up);
        var d = Turn(Math.Cos(pose.Yaw) * Math.Cos(pose.Pitch), Math.Sin(pose.Yaw) * Math.Cos(pose.Pitch), Math.Sin(pose.Pitch));
        var end = grip + d * pose.Ahead;
        if (end.z < 0.12) end = new Vector3d(end.x, end.y, 0.12);
        d = (end - grip).Normalized;
        var butt = grip - d * 0.75;
        if (butt.z < 0.08) butt = grip - d * Math.Max(0.1, (grip.z - 0.08) / Math.Max(1e-3, Math.Abs(d.z)));
        return (grip, d, butt, end);
    }

    /// <summary>Where a hand goes and which way its elbow bends: the free arm covers the eyes, both reach under a block.</summary>
    private (Vector3d Hand, Vector3d Bend) Reach(double s, Vector3d shoulder, Vector3d hand, Vector3d eyesAt, Vector3d elbowOut)
    {
        var bend = shoulder + Turn(-0.2, 0.8 * s, -0.35);
        if (s > 0 && cover > 0.01)
        {
            hand += (skull + eyesAt - hand) * cover;
            bend += (skull + elbowOut - bend) * cover;
        }
        if (load > 0.01)
        {
            hand += (Overhead + Turn(0, 0.30 * s, -0.10) - hand) * load;
            bend += (shoulder + Turn(0.1, 0.7 * s, 0.4) - bend) * load;
        }
        return (hand, bend);
    }

    private void DrawVerger(DuelGhost g, float solid)
    {
        double up = Up;
        Within(up, solid);
        Skirt(up);
        for (int i = 0; i < 2; i++) Leg(i);
        var frame = GhostFace.Frame(heading, 0.15 + pose.LeanForward * 0.4);
        // the hood is drawn a little larger than a head: it has to hold its own between the shoulders
        Func<double, double, double, Vector3d> look = (f, l, u) => frame(f * 1.1, l * 1.1, u * 1.0);
        double side = g.Expects switch { Habit.DodgeLeft => 1, Habit.DodgeRight => -1, _ => 0 };
        Hooded(look, blaze * (g.Mood == GhostMood.Stunned ? 0.5 : g.Expects != Habit.None ? 1.4 : 1), side, pose.Mouth);
        foreach (double s in new[] { 1.0, -1.0 })
            if (g.Armour?.Contains(new Vector2d(0.02, 0.55 * s)) == true) Pauldron(s, WardenPlate.Height(new Vector2d(0.02, 0.55 * s)) + up);

        // pole and arms
        var (grip, d, butt, end) = Held(0.12 + up);
        Pole(butt, end, d);
        if (g.Armour?.Contains(new Vector2d(0.42, 0.60)) == true) Keys(up);
        foreach (var r in Rests) Rest(r);
        tip = end + d * (broken ? 0 : 0.2);
        foreach (double s in new[] { 1.0, -1.0 })
        {
            var shoulder = At(0.04 + pose.LeanForward * 0.25, 0.58 * s, 1.50 + up);
            var (hand, bend) = Reach(s, shoulder, grip + d * (s > 0 ? 0.24 : -0.22), look(0.30, -0.16, 0.05), look(0.45, 0.60, -0.10));
            var elbow = Hunter3D.Bend(shoulder, hand, 0.55, 0.55, bend);
            Arm(shoulder, elbow, hand, d);
        }
        Smoke(solid);
    }

    /// <summary>Height of the plate above a point at distance r from the middle: collar, shoulder, flank, rim.</summary>
    public static double PlateHeight(double r)
    {
        double[] at = { 0, 0.20, 0.34, 0.52, 0.64, 0.74, 0.90 };
        double[] h = WardenPlate.Plain
            // the helper's is rounder and hangs lower
            ? new[] { 1.84, 1.82, 1.78, 1.70, 1.60, 1.48, 1.30 } : new[] { 1.86, 1.84, 1.80, 1.73, 1.63, 1.52, 1.36 };
        for (int i = 1; i < at.Length; i++)
            if (r <= at[i]) return h[i - 1] + (h[i] - h[i - 1]) * (r - at[i - 1]) / (at[i] - at[i - 1]);
        return h[^1];
    }

    private Task<MeshBin>? beaten;

    /// <summary>The bell takes 10 to 25 ms to build, longer than a picture may take, so after a cut it is made aside and put on one or two pictures later.</summary>
    private void Beat(DuelGhost g)
    {
        plateVersion = g.ArmourVersion;
        // a lesson or a later room may put a bigger one on him
        if (g.Armour != null && (uncut == null || g.Armour.Area > uncut.Area + 1e-6)) uncut = g.Armour;
        var (armour, whole, plain) = (g.Armour, uncut, helper);
        beaten = Task.Run(() =>
        {
            var bin = new MeshBin();
            if (armour != null) WardenPlate.Build(bin, armour, whole!, plain);
            return bin;
        });
    }

    private void PutOn(bool wait)
    {
        if (beaten == null || !wait && !beaten.IsCompleted) return;
        beaten.Result.Commit(plateMesh);
        beaten = null;
    }

    /// <summary>Sheet iron over a flat pattern. Edges that are not edges of <paramref name="whole"/> are fresh cuts and shine.</summary>
    public static void Shell(MeshBin bin, GeneralPolygon2d gp, Func<Vector2d, Vector3d> lift, GeneralPolygon2d? whole)
    {
        var m = Triangulate(gp, 26, 0.0045);
        if (m == null) return;
        var thick = new Vector3d(0, 0, -0.05);
        Color Iron(Vector2d p)
        {
            double r = p.Length, band = r is > 0.60 and < 0.66 or > 0.36 and < 0.40 ? 1.7 : 1.0;
            double k = band * (1 + 0.22 * StoneMason.Noise(p.x * 9, p.y * 9, 4));
            return new Color((float)(0.40 * k), (float)(0.42 * k), (float)(0.47 * k));
        }
        foreach (var t in m.Triangles)
        {
            Vector2d a = m.Positions[t.a], b = m.Positions[t.b], c = m.Positions[t.c], mid = (a + b + c) / 3;
            Vector3d la = lift(a), lb = lift(b), lc = lift(c);
            var o = new Vector3d(mid.x, mid.y, 0.6);
            bin.Tri(la, lb, lc, o, Iron(mid));
            bin.Tri(la + thick, lb + thick, lc + thick, -1 * o, new Color(0.12f, 0.12f, 0.14f));
        }
        foreach (var (i, j) in m.BoundaryEdges)
        {
            Vector2d a = m.Positions[i], b = m.Positions[j], mid = (a + b) / 2;
            bool fresh = whole != null && Math.Sqrt(whole.Outer.DistanceSquared(mid)) > 0.015;
            Vector3d la = lift(a), lb = lift(b);
            var col = fresh ? new Color(1.6f, 1.0f, 0.55f) : new Color(0.62f, 0.60f, 0.58f);
            var n = new Vector3d(b.y - a.y, a.x - b.x, 0);
            foreach (var o in new[] { n, -1 * n })
            {
                bin.Tri(la, lb, lb + thick, o, col);
                bin.Tri(la, lb + thick, la + thick, o, col);
            }
        }
    }
}
