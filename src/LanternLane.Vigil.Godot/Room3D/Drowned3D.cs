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
    private static readonly Color Cloth = new(0.22f, 0.255f, 0.22f), Hem = new(0.13f, 0.155f, 0.13f), Skin = new(0.44f, 0.50f, 0.43f), Hair = new(0.09f, 0.10f, 0.095f),
        Wood = new(0.32f, 0.22f, 0.15f), Band = new(0.30f, 0.31f, 0.33f), Hemp = new(0.52f, 0.46f, 0.34f), Eye = new(0.62f, 1.0f, 0.66f);

    private readonly MeshBin body = new(), dark = new(), eyes = new();
    private readonly ArrayMesh bodyMesh = new(), darkMesh = new(), eyeMesh = new();
    private readonly ShaderMaterial cloth;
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
    public Vector3 SeenThrough { set => cloth.SetShaderParameter("seen_through", value); }

    public Drowned3D(Material glow, DuelGhost g) : this(glow) => (pos, heading) = (g.Position, g.Heading);

    private Drowned3D(Material glow)
    {
        cloth = Stage.Shade("iron");
        cloth.SetShaderParameter("lift", 0.16f);
        cloth.SetShaderParameter("rim", 0.10f);
        cloth.SetShaderParameter("rusting", 0f);
        cloth.SetShaderParameter("moon", 0.8f);
        foreach (var (m, mat) in new[] { (bodyMesh, (Material)cloth), (darkMesh, glow), (eyeMesh, glow) })
            AddChild(new MeshInstance3D { Mesh = m, MaterialOverride = mat });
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
        cloth.SetShaderParameter("lift", (float)(0.16 + 1.6 * flash));
        double bend = pose.Bend, low = pose.Low, wade = Math.Sin(stride) * Math.Min(1, vel.Length), breath = 0.008 * Math.Sin(clock * 2.1);

        // the smock: oval rings from the hem to the neck; the body leans more the higher it gets
        Vector3d Mid(double z)
        {
            double h = Math.Clamp((z - 0.55) / 0.85, 0, 1);
            var hang = drag * Math.Clamp(1 - z / 0.8, 0, 1);
            var p = At(0.34 * bend * h + 0.55 * bend * h * h, 0.05 * wade * (1 - h), z * (1 - 0.10 * bend * h) - low * Math.Min(1, z));
            return new(p.x + hang.x, p.y + hang.y, p.z);
        }
        (double Z, double Wide, double Deep, double Turned)[] rings =
        {
            (0.10, 0.37, 0.33, 0), (0.26, 0.335, 0.29, 0), (0.46, 0.285, 0.24, 0.1), (0.68, 0.235, 0.19, 0.25), (0.84, 0.215, 0.165, 0.45), (1.00, 0.245, 0.18, 0.7),
            (1.16, 0.285, 0.185, 0.9), (1.27, 0.25, 0.16, 1), (1.34, 0.14, 0.12, 1), (1.40, 0.075, 0.08, 1)
        };
        const int n = 24;
        Vector3d On(int k, int i)
        {
            var (z, wide, deep, turned) = rings[k];
            double a = i * 2 * Math.PI / n;
            // folds that deepen towards the hem and move a little with the steps
            double fold = 1 + 0.085 * Math.Clamp(1.15 - z, 0, 1) * Math.Sin(a * 7 + 1.4 * Math.Sin(a * 2) + wade * 0.5) + (z > 0.9 && z < 1.3 ? breath : 0);
            return Mid(z) + Way(Math.Sin(a) * deep * fold, Math.Cos(a) * wide * fold, 0, pose.Turn * turned);
        }
        for (int k = 0; k + 1 < rings.Length; k++)
        {
            // wet up to the knees, slime below
            Color lower = Tone(rings[k].Z), upper = Tone(rings[k + 1].Z);
            for (int i = 0; i < n; i++)
            {
                var (a, b, c, d) = (On(k, i), On(k, i + 1), On(k + 1, i + 1), On(k + 1, i));
                var outward = (a + b) / 2 - Mid(rings[k].Z);
                float crease = 0.80f + 0.20f * MathF.Sin(i * 2 * MathF.PI / n * 7 + 1.4f * MathF.Sin(i * 4 * MathF.PI / n));
                body.Tri(a, b, c, outward, Dim(lower, crease), Dim(lower, crease), Dim(upper, crease));
                body.Tri(a, c, d, outward, Dim(lower, crease), Dim(upper, crease), Dim(upper, crease));
            }
        }
        // the torn hem: strips of uneven length that trail on the stones
        for (int i = 0; i < n; i++)
        {
            double len = 0.07 + 0.05 * Math.Sin(i * 2.7) + 0.03 * Math.Sin(i * 5.1);
            var (a, b) = (On(0, i), On(0, i + 1));
            var tip = (a + b) / 2 + ((a + b) / 2 - Mid(0.10)) * 0.10 + new Vector3d(drag.x * 0.3, drag.y * 0.3, -Math.Max(0.03, len));
            var outward = (a + b) / 2 - Mid(0.10);
            body.Tri(a, b, tip, outward, Hem);
            body.Tri(a, b, tip, -outward, Hem);
        }
        // feet that shuffle out from under it in turn
        foreach (double s in new[] { -1.0, 1.0 })
        {
            double swing = 0.16 * Math.Sin(stride) * s * Math.Min(1, vel.Length);
            Hunter3D.Ring(body, At(0.10 + swing, 0.13 * s, 0.06), At(0.34 + swing, 0.15 * s, 0.035), 0.06, 0.04, Skin, 8);
        }

        // the head hangs forward; the hair falls before it like water
        var neck = Mid(1.38);
        var head = neck + Way(0.07 + 0.10 * bend, 0.015 * Math.Sin(clock * 1.3), 0.13 - 0.06 * bend, pose.Turn);
        Hunter3D.Ring(body, neck, head, 0.065, 0.075, Skin, 9);
        var face = GhostFace.Frame(heading + pose.Turn * 0.8, 0.30 + 0.35 * Math.Max(0, bend), reaching ? 0 : 0.25);
        Ball(head, 0.112, 0.142, Skin, face);
        Ball(head - face(0.018, 0, -0.012), 0.126, 0.150, Hair, face, open: true);
        const int strands = 26;
        for (int i = 0; i < strands; i++)
        {
            double a = Math.PI * 2 * i / strands, f = Math.Cos(a), l = Math.Sin(a);
            // a gap before the face lets one eye look out
            if (f > 0.80 && l is > -0.10 and < 0.55) continue;
            double len = 0.46 + 0.13 * Math.Sin(i * 3.3) + (f < 0 ? 0.12 : 0), width = 0.030 + 0.008 * Math.Sin(i * 1.9);
            var root = head + face(0.085 * f, 0.085 * l, 0.105);
            var brow = head + face(0.142 * f - 0.01, 0.135 * l, 0.0);
            double sway = 0.022 * Math.Sin(clock * 2.3 + i) + 0.03 * wade;
            var end = brow + new Vector3d(0, 0, -len) + Way(0.03 * f + sway, 0.02 * l + sway * 0.6, 0) + new Vector3d(drag.x * 0.5, drag.y * 0.5, 0);
            var half = brow + (end - brow) * 0.5 + face(0.022 * f, 0.022 * l, 0);
            Hunter3D.Ring(body, root, brow, width * 0.8, width, Hair, 5);
            Hunter3D.Ring(body, brow, half, width, width * 0.85, Hair, 5);
            Hunter3D.Ring(body, half, end, width * 0.85, 0.003, Hair, 5);
        }
        GhostFace.Draw(dark, eyes, head + face(0.012, 0, 0), 0.80, face, Eye, 0, 1, blaze);

        // arms: the right one holds the rope, the left one hangs or helps to haul
        var hand = At(pose.Hand.x, pose.Hand.y, pose.Hand.z - low * 0.5);
        bool lifts = pose.Hand.z > 1.3;
        var other = reaching ? At(0.62, 0.30, 0.96) : lifts ? hand + Way(0.02, 0.12, -0.04) : At(0.30 + 0.25 * bend + 0.05 * wade, 0.36, 0.72 - low * 0.5, pose.Turn * 0.6);
        foreach (var (end, s) in new[] { (hand, -1.0), (other, 1.0) })
        {
            var shoulder = Mid(1.24) + Way(0.0, 0.245 * s, 0, pose.Turn);
            var elbow = Hunter3D.Bend(shoulder, end, 0.33, 0.36, shoulder + Way(-0.35, 0.5 * s, -0.5));
            var reach = (end - shoulder).Length > 0.68 ? shoulder + (end - shoulder).Normalized * 0.68 : end;
            Hunter3D.Ring(body, shoulder, elbow, 0.095, 0.078, Dim(Cloth, 0.88f), 10);
            var cuff = elbow + (reach - elbow) * 0.55;
            Hunter3D.Ring(body, elbow, cuff, 0.080, 0.105, Dim(Cloth, 0.78f), 10);
            // a soaked sleeve hangs open below the arm
            Hunter3D.Ring(body, cuff, cuff + new Vector3d(0, 0, -0.20) + Way(-0.02, 0, 0), 0.075, 0.012, Hem, 7);
            Hunter3D.Ring(body, elbow, reach, 0.034, 0.024, Skin, 7);
            var along = (reach - elbow).Normalized;
            var aside = along.Cross(new Vector3d(0, 0, 1)).Normalized;
            for (int f = -1; f <= 2; f++)
                Hunter3D.Ring(body, reach + aside * (0.016 * f), reach + aside * (0.030 * f) + along * 0.085 + new Vector3d(0, 0, -0.035), 0.011, 0.005, Skin, 5);
        }

        // rope and bucket: the rope sags unless the bucket pulls it straight
        var grip = (hand - (Mid(1.24) + Way(0, -0.245, 0, pose.Turn))).Length > 0.68 ? Mid(1.24) + Way(0, -0.245, 0, pose.Turn) + (hand - Mid(1.24) - Way(0, -0.245, 0, pose.Turn)).Normalized * 0.68 : hand;
        var pail = At(pose.Bucket.x, pose.Bucket.y, Math.Max(0.02, pose.Bucket.z));
        var pull = pail + new Vector3d(0, 0, 0.36) - grip;
        // in the air the bucket hangs along the rope, on the stones it stands
        var up = pose.Bucket.z > 0.12 ? -1 * (pull.Normalized) : new Vector3d(0, 0, 1);
        if (up.z < -0.3 && pose.Bucket.z > 0.12) up = pull.Normalized * -1;
        var handle = pail + up * 0.36;
        double sag = pose.Bucket.z > 0.12 ? 0.02 : 0.16;
        var last = grip;
        for (int i = 1; i <= 8; i++)
        {
            double t = i / 8.0;
            var p = grip + (handle - grip) * t + new Vector3d(0, 0, -sag * 4 * t * (1 - t));
            Hunter3D.Ring(body, last, p, 0.013, 0.013, i % 2 == 0 ? Hemp : Dim(Hemp, 0.8f), 5);
            last = new(p.x, p.y, Math.Max(0.02, p.z));
        }
        Bucket(pail, up, handle);
        body.Commit(bodyMesh);
        dark.Commit(darkMesh);
        eyes.Commit(eyeMesh);
    }

    private void Bucket(Vector3d foot, Vector3d up, Vector3d handle)
    {
        var u = up.Cross(Math.Abs(up.z) > 0.8 ? Vector3d.AxisX : Vector3d.AxisZ).Normalized;
        var v = up.Cross(u);
        const int staves = 14;
        Vector3d P(double r, double h, double a) => foot + up * h + (u * Math.Cos(a) + v * Math.Sin(a)) * r;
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
        foreach (int s in new[] { -1, 1 }) Hunter3D.Ring(body, foot + up * 0.24 + u * (0.145 * s), handle, 0.008, 0.008, Band, 5);
    }

    private void Quad(Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d outward, Color col)
    {
        body.Tri(a, b, c, outward, col);
        body.Tri(a, c, d, outward, col);
    }

    /// <summary>An egg for the skull; with <paramref name="open"/> the front below the brow is left out, which makes it a head of hair.</summary>
    private void Ball(Vector3d mid, double wide, double high, Color col, Func<double, double, double, Vector3d> face, bool open = false)
    {
        const int round = 14, tall = 8;
        Vector3d P(int i, int k)
        {
            double a = i * 2 * Math.PI / round, b = Math.PI * k / tall - Math.PI / 2;
            return face(Math.Cos(b) * Math.Cos(a) * wide, Math.Cos(b) * Math.Sin(a) * wide * 0.9, Math.Sin(b) * high);
        }
        for (int k = 0; k < tall; k++)
            for (int i = 0; i < round; i++)
            {
                double a = (i + 0.5) * 2 * Math.PI / round;
                if (open && k < 6 && Math.Cos(a) > 0.45) continue;
                Quad(mid + P(i, k), mid + P(i + 1, k), mid + P(i + 1, k + 1), mid + P(i, k + 1), P(i, k) + P(i + 1, k + 1), col);
            }
    }

    private static Color Dim(Color c, float by) => new(c.R * by, c.G * by, c.B * by, 0);
    private static Color Tone(double z) => Dim(Hem.Lerp(Cloth, (float)Math.Clamp((z - 0.15) / 0.55, 0, 1)), 1);
}
