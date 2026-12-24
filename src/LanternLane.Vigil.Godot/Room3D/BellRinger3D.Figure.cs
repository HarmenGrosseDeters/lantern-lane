using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

public sealed partial class BellRinger3D
{
    // alpha 1: hammered bronze, 0: smooth (see iron.gdshader)
    private static readonly Color Oak = new(0.40f, 0.27f, 0.18f, 0), Hollow = new(0.03f, 0.02f, 0.04f, 0),
        Bronze = new(0.58f, 0.43f, 0.22f, 1), BronzeEdge = new(0.68f, 0.52f, 0.27f, 0), Iron = new(0.25f, 0.25f, 0.29f, 1), Mask = new(0.60f, 0.50f, 0.28f, 0);

    private static List<(ArrayMesh Mesh, float Lift)>? shared;
    private SkinnedFigure body = null!;
    private readonly List<ShaderMaterial> cloths = new();

    /// <summary>The soft body of <see cref="BellRingerBody"/> in dyed cloth.</summary>
    private void Dress()
    {
        var cloth = Stage.Shade("cloth");
        cloths.Add(cloth);
        var meshes = shared ??= BellRingerBody.Parts.Select(p => (SkinnedFigure.Facets(p), 0f)).ToList();
        AddChild(body = new SkinnedFigure(BellRingerBody.Rest, meshes.Select(m => (m.Mesh, (Material)cloth)).ToList()));
    }

    private bool flash;
    private Color Lit(Color c) => flash ? new Color(c.R + 0.35f, c.G + 0.32f, c.B + 0.26f, c.A) : c;

    private void Tube(Vector3d a, Vector3d b, double ra, double rb, Color c, int n = 8) => Hunter3D.Ring(clothBin, a, b, ra, rb, Lit(c), n);

    /// <summary>A little bell hanging from <paramref name="top"/>.</summary>
    private void Chime(Vector3d top, double size, Vector3d sway)
    {
        var down = (new Vector3d(0, 0, -1) + sway).Normalized;
        Tube(top, top + down * (0.25 * size), 0.012, 0.012, Iron, 5);
        Vector3d a = top + down * (0.25 * size), b = a + down * (0.45 * size), c = a + down * size;
        Tube(a, b, 0.22 * size, 0.38 * size, Bronze, 9);
        Tube(b, c, 0.38 * size, 0.55 * size, Bronze, 9);
        Tube(c - down * 0.012, c + down * 0.008, 0.57 * size, 0.57 * size, BronzeEdge, 9);
    }

    public void Draw(DuelGhost g)
    {
        clothBin.Clear();
        glowBin.Clear();
        flash = g.Flash > 0;
        foreach (var c in cloths) c.SetShaderParameter("lift", flash ? 0.80f : 0.08f);

        double tremble = ringPulse > 0.05 ? 0.02 * ringPulse * Math.Sin(clock * 46) : 0;
        double waistZ = Math.Max(0.48, 1.00 + Math.Min(0, pose.Rise) * 0.85 + Math.Max(0, pose.Rise) * 0.35), shoulderZ = Math.Max(0.82, 1.44 + pose.Rise);
        double twist = pose.TorsoYaw;
        var waist = At(pose.LeanForward * 0.26, pose.LeanLeft * 0.26, waistZ);
        var chest = At(pose.LeanForward * 0.50, pose.LeanLeft * 0.50 + tremble, shoulderZ);
        // a point of the resting body (right, forward, up) as the pose carries it
        Vector3d Carried(Vector3d p)
        {
            double h = (p.z - BellRingerBody.Waist) / 0.44;
            return waist + (chest - waist) * h + Turn(p.y, -p.x, 0, twist * Math.Clamp(h, 0, 1));
        }

        for (int b = BellRingerBody.Pelvis; b <= BellRingerBody.Chest; b++)
        {
            var (from, to) = BellRingerBody.Rest[b];
            body.Place(b, Carried(from), Carried(to), heading + twist * 0.5 * (b - BellRingerBody.Pelvis), true);
        }
        Legs(waist);
        SkirtBones(waist, waistZ);

        // little bells; they swing behind the walk
        var lag = new Vector3d(-vel.x, -vel.y, 0) * 0.10 + Turn(0, 0.05 * Math.Sin(clock * 9) * Math.Min(1, vel.Length), 0);
        var hung = BellRingerBody.Bells;
        for (int i = 0; i < hung.Count; i++) Chime(Carried(hung[i]), i < 3 ? 0.115 : 0.15, lag);

        double yaw = twist * 0.65;
        var neck = Carried(new Vector3d(0, 0, 1.52));
        var tall = (new Vector3d(0, 0, 1) + Turn(pose.LeanForward * 0.30, pose.LeanLeft * 0.25, 0, yaw)).Normalized;
        body.Place(BellRingerBody.Head, neck, neck + tall * 0.40, heading + yaw, true);
        Head(g, neck + tall * 0.155, yaw);
        Arms(g, Carried, shoulderZ, twist);

        clothBin.Commit(clothMesh);
        glowBin.Commit(glowMesh);
    }

    private (Vector3d Hip, Vector3d Knee, Vector3d Ankle) Leg(int i, Vector3d waist)
    {
        int s = i == 0 ? -1 : 1;
        var foot = gait[i];
        var hip = waist + Turn(0, -0.095 * s, -0.06);
        var ankle = new Vector3d(foot.At.x, foot.At.y, BellRingerBody.Ankle(s).z + foot.Lift);
        double thigh = (BellRingerBody.Knee(s) - BellRingerBody.Hip(s)).Length, shin = (BellRingerBody.Ankle(s) - BellRingerBody.Knee(s)).Length;
        return (hip, Hunter3D.Bend(hip, ankle, thigh, shin, hip + Turn(1, -0.1 * s, -0.4)), ankle);
    }

    private void Legs(Vector3d waist)
    {
        for (int i = 0; i < 2; i++)
        {
            int first = i == 0 ? BellRingerBody.LegL : BellRingerBody.LegR;
            var (hip, knee, ankle) = Leg(i, waist);
            var toe = new Vector3d(Math.Cos(gait[i].Heading), Math.Sin(gait[i].Heading), 0);
            body.Place(first, hip, knee, heading, true);
            body.Place(first + 1, knee, ankle, gait[i].Heading, true);
            body.Place(first + 2, ankle, ankle + toe * 0.15 - new Vector3d(0, 0, 0.05), gait[i].Heading);
        }
    }

    /// <summary>The skirt hangs on six strips of two bones; it trails behind the walk and a leg carries the cloth in front of it along.</summary>
    private void SkirtBones(Vector3d waist, double waistZ)
    {
        var legs = new[] { Leg(0, waist), Leg(1, waist) };
        var f = new Vector2d(Math.Cos(heading), Math.Sin(heading));
        var r = new Vector2d(f.y, -f.x);
        double hemZ = BellRingerBody.Hem * waistZ / BellRingerBody.Waist;
        for (int s = 0; s < BellRingerBody.Strips.Length; s++)
        {
            var p = new Vector3d[3];
            for (int k = 0; k < 3; k++)
            {
                double t = k / 2.0, z = waistZ - (waistZ - hemZ) * t, a = BellRingerBody.Strips[s] * Math.PI;
                Vector2d at = waist.xy - vel * (0.07 * t * t), way = r * (Math.Sin(a) * BellRingerBody.Wide) - f * (Math.Cos(a) * BellRingerBody.Deep);
                double far = BellRingerBody.WaistRound + (BellRingerBody.HemRound - BellRingerBody.WaistRound + 0.20 * pose.Kneel) * t, push = 0;
                foreach (var (hip, knee, foot) in legs)
                {
                    Vector3d q = z > knee.z ? knee + (hip - knee) * Math.Clamp((z - knee.z) / Math.Max(0.05, hip.z - knee.z), 0, 1)
                                            : foot + (knee - foot) * Math.Clamp((z - foot.z) / Math.Max(0.05, knee.z - foot.z), 0, 1);
                    var d = q.xy - at;
                    double along = d.Dot(way), beside = Math.Abs(d.DotPerp(way));
                    push = Math.Max(push, (along + 0.09 - far) * Math.Clamp(1.8 - beside / 0.13, 0, 1));
                }
                var o = at + way * (far + Math.Min(push, 0.28) * t);
                p[k] = new Vector3d(o.x, o.y, z);
            }
            body.Place(BellRingerBody.SkirtUpper + s, p[0], p[1], heading, true);
            body.Place(BellRingerBody.SkirtLower + s, p[1], p[2], heading, true);
        }
    }

    /// <summary>The blind mask of bronze inside the hood.</summary>
    private void Head(DuelGhost g, Vector3d head, double yaw)
    {
        Vector3d At_(double f, double l, double z) => head + Turn(f, l, z, yaw);
        // the mask: a narrow bell of bronze with a chevron over where eyes would be
        double[] mz = { -0.155, -0.08, 0.02, 0.09, 0.135 };
        double[] mw = { 0.060, 0.095, 0.098, 0.082, 0.040 };
        double[] mf = { 0.098, 0.122, 0.128, 0.108, 0.062 };
        for (int k = 0; k + 1 < mz.Length; k++)
            for (int j = 0; j < 6; j++)
            {
                // round across, with a ridge down the middle
                Vector3d On(int row, int col)
                {
                    double u = col / 3.0 - 1;
                    return At_(mf[row] + 0.028 - 0.048 * u * u - 0.010 * Math.Abs(u), mw[row] * u, mz[row]);
                }
                var o = Turn(1, (j - 2.5) * 0.3, 0, yaw);
                clothBin.Tri(On(k, j), On(k, j + 1), On(k + 1, j + 1), o, Lit(Mask));
                clothBin.Tri(On(k, j), On(k + 1, j + 1), On(k + 1, j), o, Lit(Mask));
            }
        foreach (double side in new[] { 1.0, -1.0 })
        {
            Tube(At_(0.159, 0, 0.012), At_(0.113, 0.092 * side, 0.052), 0.009, 0.009, BronzeEdge, 5);
            Tube(At_(0.159, 0, -0.012), At_(0.113, 0.092 * side, 0.028), 0.006, 0.006, Iron, 5);
        }

        // amber on the brow when the bell-ringer expects a repeated habit (rule 5)
        if (g.Expects != Habit.None && g.Mood != GhostMood.Stunned)
        {
            var amber = new Color(1.0f, 0.72f, 0.24f, 0.92f);
            foreach (double side in new[] { 1.0, -1.0 }) Hunter3D.Ring(glowBin, At_(0.165, 0, 0.055), At_(0.125, 0.10 * side, 0.095), 0.016, 0.012, amber, 6);
        }

        if (g.Mood == GhostMood.Stunned)
        {
            var stunCol = new Color(1.0f, 0.82f, 0.42f, 0.85f);
            for (int i = 0; i < 4; i++)
            {
                double a = clock * 4.5 + i * Math.PI * 0.5;
                var m = head + new Vector3d(Math.Cos(a) * 0.36, Math.Sin(a) * 0.36, 0.26);
                Hunter3D.Ring(glowBin, m - new Vector3d(0, 0, 0.04), m + new Vector3d(0, 0, 0.04), 0.04, 0.01, stunCol, 5);
            }
        }
    }

    /// <summary>The bell-hammer in both hands, and the arms that hold it.</summary>
    private void Arms(DuelGhost g, Func<Vector3d, Vector3d> carried, double shoulderZ, double twist)
    {
        const double Long = 0.68;
        var grip = At(pose.BellGrip.x, pose.BellGrip.y, Math.Max(0.42, pose.BellGrip.z));
        // no further from the breast than the arms reach
        var breast = carried(new Vector3d(0, 0.05, 1.30));
        if ((grip - breast).Length > 0.58) grip = breast + (grip - breast).Normalized * 0.58;
        var shaft = Turn(Math.Cos(pose.BellYaw) * Math.Cos(pose.BellPitch), Math.Sin(pose.BellYaw) * Math.Cos(pose.BellPitch), Math.Sin(pose.BellPitch));
        if (shaft.LengthSquared < 1e-6) shaft = new Vector3d(0, 0, -1);
        shaft.Normalize();
        // the head rests on the floor, it does not go into it
        double least = (0.19 - grip.z) / Long;
        if (shaft.z < least)
        {
            var flat = new Vector3d(shaft.x, shaft.y, 0);
            flat = flat.Length < 1e-3 ? Turn(1, 0, 0) : flat.Normalized;
            shaft = flat * Math.Sqrt(Math.Max(0, 1 - least * least)) + new Vector3d(0, 0, least);
        }
        var top = grip + shaft * Long;

        // the mouth looks where the blow goes: along the sweep in a swing, else downwards
        bool swung = g.Attack?.Shape is AttackShape.BellSwing or AttackShape.BellBackSwing && g.Mood is GhostMood.Windup or GhostMood.Attack;
        var want = swung ? new Vector3d(0, 0, 1).Cross(shaft) : new Vector3d(0, 0, -1);
        var mouth = want - shaft * want.Dot(shaft);
        if (mouth.Length < 0.2) { want = Turn(1, 0, 0); mouth = want - shaft * want.Dot(shaft); }
        mouth.Normalize();

        Tube(grip - shaft * 0.36, top, 0.030, 0.036, Oak, 7);
        Tube(grip - shaft * 0.40, grip - shaft * 0.36, 0.044, 0.044, Iron, 7);
        Tube(top - shaft * 0.14, top - shaft * 0.07, 0.050, 0.050, Iron, 8);
        Vector3d closed = top - mouth * 0.17, mid = top + mouth * 0.05, lip = top + mouth * 0.21;
        Tube(closed - mouth * 0.03, closed, 0.05, 0.11, Bronze, 12);
        Tube(closed, mid, 0.12, 0.125, Bronze, 12);
        Tube(mid, lip, 0.125, 0.175, Bronze, 12);
        foreach (var (at, r) in new[] { (closed, 0.128), (mid, 0.133), (lip, 0.180) }) Tube(at - mouth * 0.014, at + mouth * 0.014, r, r, BronzeEdge, 12);
        Tube(lip + mouth * 0.015, lip + mouth * 0.018, 0.14, 0.14, Hollow, 12);
        Tube(lip, lip + mouth * 0.07, 0.03, 0.045, Iron, 8);
        Tube(closed - mouth * 0.09, closed - mouth * 0.03, 0.022, 0.022, BronzeEdge, 7);

        // the rim glows as the ring goes out, or late in the wind-up when the blow can no longer be turned
        bool locked = g.Mood == GhostMood.Windup && g.Attack != null && g.Timer > g.Attack.Windup - GhostAttack.Lock;
        if (ringPulse > 0.1 || locked)
        {
            float strength = locked ? 0.85f : (float)ringPulse;
            var glow = new Color(1.0f * strength, 0.78f * strength, 0.36f * strength, 0.90f);
            Hunter3D.Ring(glowBin, lip - mouth * 0.02, lip + mouth * 0.03, 0.192, 0.20, glow, 12);
        }

        bool overhead = grip.z > shoulderZ + 0.22;
        for (int i = 0; i < 2; i++)
        {
            int k = i == 0 ? -1 : 1, first = i == 0 ? BellRingerBody.ArmL : BellRingerBody.ArmR;
            var shoulder = carried(BellRingerBody.Shoulder(k));
            var hand = grip - shaft * (i == 0 ? 0.02 : 0.22);
            var hint = overhead ? shoulder + Turn(0.15, -0.85 * k, 0.45, twist) : shoulder + Turn(-0.25, -0.75 * k, -0.35, twist);
            var elbow = Hunter3D.Bend(shoulder, hand, BellRingerBody.UpperArm, BellRingerBody.Forearm + 0.05, hint);
            var way = (hand - elbow).Normalized;
            var wrist = hand - way * 0.05;
            body.Place(first, shoulder, elbow, heading + twist, true);
            body.Place(first + 1, elbow, wrist, heading + twist, true);
            body.Place(first + 2, wrist, wrist + way * 0.09, heading + twist);
        }
    }
}
