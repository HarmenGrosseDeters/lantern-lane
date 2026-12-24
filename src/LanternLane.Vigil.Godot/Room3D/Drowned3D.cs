using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The drowned one from the well: a bent body in a soaked smock, long wet hair before the face, and the well bucket on its rope. The bucket
/// says what comes: drawn far out to one side it goes round, held high over the head it comes down.
/// </summary>
public sealed partial class Drowned3D : Node3D
{
    private static readonly Color Skin = new(0.44f, 0.50f, 0.43f), Hair = new(0.09f, 0.10f, 0.095f), Drop = new(0.30f, 0.42f, 0.46f, 0.7f),
        Wood = new(0.74f, 0.52f, 0.32f), Band = new(0.66f, 0.72f, 0.76f), Hemp = new(0.90f, 0.80f, 0.56f), Eye = new(0.62f, 1.0f, 0.66f);

    private static readonly RobedBones Cut = new(DrownedBody.Rest, DrownedBody.LegL, DrownedBody.LegR, DrownedBody.SkirtUpper, DrownedBody.SkirtLower,
        HunterBody.Strips, DrownedBody.Waist, DrownedBody.Hem, DrownedBody.WaistRound, DrownedBody.HemRound, DrownedBody.Wide, DrownedBody.Deep, 1);

    private static List<ArrayMesh>? shared;
    private readonly MeshBin body = new(), dark = new(), eyes = new();
    private readonly ArrayMesh bodyMesh = new(), darkMesh = new(), eyeMesh = new();
    private readonly ShaderMaterial cloth, soaked;
    private SkinnedFigure figure = null!;
    private Gait gait = null!;
    private double clock, heading, stride;
    private Vector2d pos, vel, drag;
    private Pose pose = Pose.Rest;

    /// <summary>Hand and bucket in (forward, left, up) of the ghost; how far the body bends and turns.</summary>
    private readonly record struct Pose(Vector3d Hand, Vector3d Bucket, double Bend, double Turn = 0, double Low = 0)
    {
        public static readonly Pose Rest = new(new(0.30, -0.34, 0.74), new(-0.10, -0.62, 0.02), 0.26);

        public static Pose Blend(in Pose a, in Pose b, double t) =>
            new(a.Hand + (b.Hand - a.Hand) * t, a.Bucket + (b.Bucket - a.Bucket) * t, a.Bend + (b.Bend - a.Bend) * t, a.Turn + (b.Turn - a.Turn) * t, a.Low + (b.Low - a.Low) * t);
    }

    /// <summary>The ghost turns thin where it would hide this point.</summary>
    public Vector3 SeenThrough
    {
        set
        {
            cloth.SetShaderParameter("seen_through", value);
            soaked.SetShaderParameter("seen_through", value);
        }
    }

    public Drowned3D(Material glow, DuelGhost g) : this(glow)
    {
        (pos, heading) = (g.Position, g.Heading);
        gait = new Gait(pos, heading, 0.14);
    }

    private Drowned3D(Material glow)
    {
        cloth = Stage.Shade("iron");
        cloth.SetShaderParameter("lift", 0.34f);
        cloth.SetShaderParameter("rim", 0.10f);
        cloth.SetShaderParameter("rusting", 0f);
        cloth.SetShaderParameter("moon", 0.8f);
        foreach (var (m, mat) in new[] { (bodyMesh, (Material)cloth), (darkMesh, glow), (eyeMesh, glow) })
            AddChild(new MeshInstance3D { Mesh = m, MaterialOverride = mat });
        // the soaked body: dyed cloth that shines where it is wet
        soaked = Stage.Shade("cloth");
        soaked.SetShaderParameter("wet", 0.30f);
        soaked.SetShaderParameter("neutral", 0.45f);
        soaked.SetShaderParameter("rim", new Color(0.22f, 0.40f, 0.38f));
        shared ??= DrownedBody.Parts.Select(SkinnedFigure.Facets).ToList();
        AddChild(figure = new SkinnedFigure(DrownedBody.Rest, shared.Select(m => (m, (Material)soaked)).ToList()));
        gait = new Gait(Vector2d.Zero, Math.PI / 2, 0.14);
    }

    /// <summary>The same figure as it hauls itself over the rim of the well, looking along +y, standing on the origin.</summary>
    public static Drowned3D Climbing()
    {
        var d = new Drowned3D(Stage.Shade("glow")) { heading = Math.PI / 2, pose = new Pose(new(0.62, -0.30, 0.96), new(0.52, -0.62, 0.42), 0.46) };
        d.Draw(0, reaching: true);
        return d;
    }

    private Vector3d Way(double forward, double left, double up, double turn = 0)
    {
        double c = Math.Cos(heading + turn), s = Math.Sin(heading + turn);
        return new(c * forward - s * left, s * forward + c * left, up);
    }

    private Vector3d At(double forward, double left, double up, double turn = 0) => new Vector3d(pos.x, pos.y, 0) + Way(forward, left, up, turn);

    public void Step(double dt, DuelGhost g)
    {
        clock += dt;
        vel = (g.Position - pos) / Math.Max(dt, 1e-9);
        if (vel.Length > 6) vel = vel.Normalized * 6;
        pos = g.Position;
        heading += Math.IEEERemainder(g.Heading - heading, Math.PI * 2) * (1 - Math.Exp(-14 * dt));
        // soaked cloth hangs behind the body
        drag += (vel * -0.12 - drag) * (1 - Math.Exp(-5 * dt));
        stride += vel.Length * dt * 4.2;
        ReadOnlySpan<Vector2d> home = stackalloc Vector2d[] { new(-0.14, 0), new(0.14, 0) };
        gait.Step(dt, pos, vel, heading, home);
        var (want, rate) = Want(g);
        pose = Pose.Blend(pose, want, 1 - Math.Exp(-rate * dt));
    }

    private (Pose, double Rate) Want(DuelGhost g)
    {
        if (g.Mood == GhostMood.Stunned) return (new(new(0.34, -0.40, 0.50), new(0.20, -0.74, 0.02), 0.62, 0.15, 0.16), 10);
        if (g.Attack is not { } a) return (Pose.Rest with { Bend = 0.26 + 0.05 * Math.Sin(clock * 1.7) }, 5);
        bool drop = a.Shape == AttackShape.BucketDrop;
        switch (g.Mood)
        {
            case GhostMood.Windup:
                double u = Math.Clamp(g.Timer / a.Windup, 0, 1), sway = Math.Sin(clock * 9) * 0.05 * u;
                return drop ? (new(new(0.10, -0.06, 1.62 + 0.16 * u), new(-0.52 + sway, 0.02, 1.90 + 0.42 * u), -0.16), 7)
                    : (new(new(-0.06, -0.62, 1.06 + 0.10 * u), new(-0.70, -1.25 + sway, 0.70 + 0.50 * u), 0.10, -0.85 * u), 7);
            case GhostMood.Attack:
                double t = Math.Clamp(g.Timer / a.Active, 0, 1);
                if (drop) return (new(new(0.72, -0.05, 0.86), new(a.Reach - 0.55, 0, 0.02), 0.62, 0, 0.10), 38);
                double round = (-0.5 + t) * a.Arc * Math.PI / 180, far = a.Reach - 0.35;
                return (new(new(0.56 * Math.Cos(round), 0.56 * Math.Sin(round), 1.0), new(far * Math.Cos(round), far * Math.Sin(round), 0.75), 0.34, round * 0.7), 60);
            default:
                // the bucket is heavy: it drags the arm down where it has landed, and is hauled back slowly
                double back = Math.Clamp(g.Timer / a.Recovery * 1.6 - 0.6, 0, 1);
                var lies = drop ? new Pose(new(0.66, -0.10, 0.62), new(a.Reach - 0.6, 0, 0.02), 0.70, 0, 0.12) : new Pose(new(0.30, 0.48, 0.60), new(0.62, 1.22, 0.02), 0.56, 0.55, 0.10);
                return (Pose.Blend(lies, Pose.Rest, back), 9);
        }
    }

    public void Draw(DuelGhost g) => Draw(g.Flash > 0 ? 1 : 0, false, g.Mood == GhostMood.Windup ? 1.0 + 1.8 * g.Timer / g.Attack!.Windup : 1.1);

    private void Draw(double flash, bool reaching, double blaze = 1.1)
    {
        body.Clear();
        dark.Clear();
        eyes.Clear();
        cloth.SetShaderParameter("lift", (float)(0.34 + 1.6 * flash));
        soaked.SetShaderParameter("lift", (float)(0.07 + 0.8 * flash));
        double bend = pose.Bend, low = pose.Low, wade = Math.Sin(stride) * Math.Min(1, vel.Length), breath = 0.008 * Math.Sin(clock * 2.1);

        // the spine: it leans more the higher it gets; the legs walk and the torn skirt goes with them
        Vector3d Mid(double z)
        {
            double h = Math.Clamp((z - 0.55) / 0.85, 0, 1);
            return At(0.34 * bend * h + 0.55 * bend * h * h, 0.05 * wade * (1 - h), z * (1 - 0.10 * bend * h) - low * Math.Min(1, z));
        }
        // a point of the resting body (right, forward, up) as the pose carries it
        Vector3d Carried(Vector3d p)
        {
            double turned = Math.Clamp((p.z - 0.85) / 0.45, 0, 1);
            return Mid(p.z) + Way(p.y, -p.x, p.z > 0.9 && p.z < 1.3 ? breath : 0, pose.Turn * turned);
        }
        for (int b = DrownedBody.Pelvis; b <= DrownedBody.Chest; b++)
        {
            var (from, to) = DrownedBody.Rest[b];
            figure.Place(b, Carried(from), Carried(to), heading + pose.Turn * (0.3 + 0.35 * b), true);
        }
        var waist = Mid(DrownedBody.Waist);
        Cut.Legs(figure, gait, waist, heading);
        Cut.Skirt(figure, gait, waist, heading, drag * -6, 0.01);

        // the head hangs forward; the hair falls before it like water
        var neck = Mid(1.38);
        var head = neck + Way(0.07 + 0.10 * bend, 0.015 * Math.Sin(clock * 1.3), 0.13 - 0.06 * bend, pose.Turn);
        var skull = (head - neck).Normalized;
        figure.Place(DrownedBody.Head, neck, neck + skull * 0.30, heading + pose.Turn * 0.8, false);
        var face = GhostFace.Frame(heading + pose.Turn * 0.8, 0.30 + 0.35 * Math.Max(0, bend), reaching ? 0 : 0.25);
        head = neck + skull * 0.17;
        const int strands = 14;
        for (int i = 0; i < strands; i++)
        {
            // over the brow and before the face only; the rest of the hair is part of the body
            double a = Math.PI * 0.95 * (i / (strands - 1.0) - 0.5), f = Math.Cos(a), l = Math.Sin(a);
            // a gap before the face lets one eye look out
            if (l is > 0.05 and < 0.40) continue;
            double len = 0.34 + 0.12 * Math.Sin(i * 3.3), width = 0.020 + 0.006 * Math.Sin(i * 1.9);
            var root = head + face(0.085 * f, 0.085 * l, 0.105);
            var brow = head + face(0.142 * f - 0.01, 0.135 * l, 0.0);
            double sway = 0.022 * Math.Sin(clock * 2.3 + i) + 0.03 * wade;
            var end = brow + new Vector3d(0, 0, -len) + Way(0.03 * f + sway, 0.02 * l + sway * 0.6, 0) + new Vector3d(drag.x * 0.5, drag.y * 0.5, 0);
            var half = brow + (end - brow) * 0.5 + face(0.022 * f, 0.022 * l, 0);
            Hunter3D.Ring(body, root, brow, width * 0.8, width, Hair, 5);
            Hunter3D.Ring(body, brow, half, width, width * 0.85, Hair, 5);
            Hunter3D.Ring(body, half, end, width * 0.85, 0.003, Hair, 5);
        }
        GhostFace.Draw(dark, eyes, head + face(-0.004, 0, -0.095), 0.80, face, Eye, 0, 1, blaze);

        // arms: the right one holds the rope, the left one hangs or helps to haul
        var hand = At(pose.Hand.x, pose.Hand.y, pose.Hand.z - low * 0.5);
        bool lifts = pose.Hand.z > 1.3;
        var other = reaching ? At(0.62, 0.30, 0.96) : lifts ? hand + Way(0.02, 0.12, -0.04) : At(0.30 + 0.25 * bend + 0.05 * wade, 0.36, 0.72 - low * 0.5, pose.Turn * 0.6);
        var held = hand;
        foreach (var (end, s) in new[] { (hand, -1.0), (other, 1.0) })
        {
            int first = s < 0 ? DrownedBody.ArmR : DrownedBody.ArmL;
            // s is the side as Way has it, plus to the ghost's left, which is minus x of the body
            var shoulder = Carried(DrownedBody.Shoulder(-(int)s));
            // the arm reaches no further than it is long
            const double reaches = DrownedBody.UpperArm + DrownedBody.Forearm + 0.04;
            var at = (end - shoulder).Length > reaches ? shoulder + (end - shoulder).Normalized * reaches : end;
            // the ghost's left is +1 in Way, so the hint goes out to that side
            var elbow = Hunter3D.Bend(shoulder, at, DrownedBody.UpperArm, DrownedBody.Forearm + 0.05, shoulder + Way(-0.35, 0.5 * s, -0.5, pose.Turn));
            var along = (at - elbow).Normalized;
            var wrist = at - along * 0.05;
            figure.Place(first, shoulder, elbow, heading + pose.Turn, true);
            figure.Place(first + 1, elbow, wrist, heading + pose.Turn, true);
            figure.Place(first + 2, wrist, wrist + along * 0.09, heading + pose.Turn);
            if (s < 0) held = at;
        }

        // rope and bucket: the rope sags unless the bucket pulls it straight
        var grip = held;
        var pail = At(pose.Bucket.x, pose.Bucket.y, Math.Max(0.02, pose.Bucket.z));
        var pull = pail + new Vector3d(0, 0, 0.45) - grip;
        // in the air the bucket hangs along the rope, on the stones it stands
        var up = pose.Bucket.z > 0.12 ? -1 * (pull.Normalized) : new Vector3d(0, 0, 1);
        if (up.z < -0.3 && pose.Bucket.z > 0.12) up = pull.Normalized * -1;
        var handle = pail + up * 0.45;
        double sag = pose.Bucket.z > 0.12 ? 0.02 : 0.16;
        var last = grip;
        for (int i = 1; i <= 8; i++)
        {
            double t = i / 8.0;
            var p = grip + (handle - grip) * t + new Vector3d(0, 0, -sag * 4 * t * (1 - t));
            Hunter3D.Ring(body, last, p, 0.022, 0.022, i % 2 == 0 ? Hemp : Dim(Hemp, 0.8f), 5);
            last = new(p.x, p.y, Math.Max(0.02, p.z));
        }
        Bucket(pail, up, handle);
        // water runs off the hem, the hands and the bucket
        var from_ = new[] { grip, other, pail + up * 0.05, Carried(new Vector3d(0.20, 0.10, 0.45)), Carried(new Vector3d(-0.22, -0.08, 0.45)), head + face(0.12, -0.04, -0.20), pail + up * 0.22 };
        for (int i = 0; i < from_.Length; i++)
        {
            double fallen = (clock * (1.3 + 0.17 * i) + 0.37 * i) % 1;
            var p = from_[i] - new Vector3d(0, 0, 4.9 * fallen * fallen * 0.45);
            if (p.z > 0.02) Hunter3D.Ring(dark, p, p + new Vector3d(0, 0, 0.02 + 0.05 * fallen), 0.011, 0.002, Drop, 4);
            else Hunter3D.Ring(dark, new(p.x, p.y, 0.012), new(p.x, p.y, 0.016), 0.030, 0.045, Drop, 8);
        }
        body.Commit(bodyMesh);
        dark.Commit(darkMesh);
        eyes.Commit(eyeMesh);
    }

    private void Bucket(Vector3d foot, Vector3d up, Vector3d handle)
    {
        var u = up.Cross(Math.Abs(up.z) > 0.8 ? Vector3d.AxisX : Vector3d.AxisZ).Normalized;
        var v = up.Cross(u);
        const int staves = 14;
        Vector3d P(double r, double h, double a) => foot + (up * h + (u * Math.Cos(a) + v * Math.Sin(a)) * r) * 1.25;
        for (int i = 0; i < staves; i++)
        {
            double a = i * 2 * Math.PI / staves, b = a + 2 * Math.PI / staves;
            var outward = u * Math.Cos((a + b) / 2) + v * Math.Sin((a + b) / 2);
            var wood = Dim(Wood, i % 3 == 0 ? 0.78f : i % 3 == 1 ? 1f : 0.9f);
            Quad(P(0.115, 0, a), P(0.115, 0, b), P(0.150, 0.24, b), P(0.150, 0.24, a), outward, wood);
            Quad(P(0.130, 0.24, a), P(0.130, 0.24, b), P(0.105, 0.04, b), P(0.105, 0.04, a), outward * -1, Dim(Wood, 0.35f));
            Quad(P(0.150, 0.24, a), P(0.150, 0.24, b), P(0.130, 0.24, b), P(0.130, 0.24, a), up, wood);
            foreach (double h in new[] { 0.045, 0.185 })
                Quad(P(0.126 + 0.146 * (h - 0.045), h, a), P(0.126 + 0.146 * (h - 0.045), h, b), P(0.131 + 0.146 * (h - 0.045), h + 0.028, b), P(0.131 + 0.146 * (h - 0.045), h + 0.028, a), outward, Band);
            body.Tri(foot, P(0.115, 0, a), P(0.115, 0, b), up * -1, Dim(Wood, 0.6f));
        }
        foreach (int s in new[] { -1, 1 }) Hunter3D.Ring(body, foot + up * 0.30 + u * (0.18 * s), handle, 0.008, 0.008, Band, 5);
    }

    private void Quad(Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d outward, Color col)
    {
        body.Tri(a, b, c, outward, col);
        body.Tri(a, c, d, outward, col);
    }

    private static Color Dim(Color c, float by) => new(c.R * by, c.G * by, c.B * by, 0);
}
