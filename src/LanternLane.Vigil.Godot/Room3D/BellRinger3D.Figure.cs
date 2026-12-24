using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

public sealed partial class BellRinger3D
{
    // alpha 1: hammered bronze, 0: smooth (see iron.gdshader)
    private static readonly Color Robe = new(0.31f, 0.27f, 0.36f, 0), RobeDark = new(0.21f, 0.19f, 0.26f, 0), Rope = new(0.66f, 0.52f, 0.31f, 0),
        Skin = new(0.60f, 0.56f, 0.66f, 0), Wrap = new(0.45f, 0.39f, 0.27f, 0), Boot = new(0.25f, 0.16f, 0.12f, 0), Hose = new(0.17f, 0.18f, 0.17f, 0),
        Oak = new(0.46f, 0.32f, 0.21f, 0), Hollow = new(0.03f, 0.02f, 0.04f, 0),
        Bronze = new(0.58f, 0.43f, 0.22f, 1), BronzeEdge = new(0.68f, 0.52f, 0.27f, 0), Iron = new(0.25f, 0.25f, 0.29f, 1);

    private bool flash;
    private Color Lit(Color c) => flash ? new Color(c.R + 0.35f, c.G + 0.32f, c.B + 0.26f, c.A) : c;

    private void Tube(Vector3d a, Vector3d b, double ra, double rb, Color c, int n = 8) => Hunter3D.Ring(clothBin, a, b, ra, rb, Lit(c), n);

    /// <summary>Cloth is seen from both sides.</summary>
    private void Sheet(Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Color col)
    {
        clothBin.Tri(a, b, c, outward, Lit(col));
        clothBin.Tri(a, b, c, -outward, Lit((col * 0.4f) with { A = col.A }));
    }

    private void Cord(double r, params Vector3d[] along)
    {
        for (int i = 0; i + 1 < along.Length; i++) Tube(along[i], along[i + 1], r, r, Rope, 5);
    }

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

        double tremble = ringPulse > 0.05 ? 0.02 * ringPulse * Math.Sin(clock * 46) : 0;
        double waistZ = Math.Max(0.46, 1.06 + pose.Rise * 0.85), shoulderZ = Math.Max(0.84, 1.50 + pose.Rise);
        double twist = pose.TorsoYaw;
        var waist = At(0.02 + pose.LeanForward * 0.26, pose.LeanLeft * 0.26, waistZ);
        var chest = At(0.02 + pose.LeanForward * 0.50, pose.LeanLeft * 0.50 + tremble, shoulderZ);
        var up = (chest - waist).Normalized;
        // a place on the body: h of the way from the waist to the shoulders, a round it (0 in front), r off its middle
        Vector3d Body(double h, double a, double r, double flat = 0.72)
        {
            var mid = waist + (chest - waist) * h;
            return mid + Turn(Math.Cos(a) * r * flat, Math.Sin(a) * r, 0, twist * Math.Clamp(h, 0, 1));
        }

        Legs(waist, waistZ);
        Skirt(waist, waistZ, tremble);

        // the robe's body
        double[] wide = { 0.170, 0.185, 0.230, 0.235, 0.120 };
        double[] height = { -0.04, 0.35, 0.70, 0.94, 1.08 };
        const int sides = 12;
        for (int k = 0; k + 1 < wide.Length; k++)
            for (int i = 0; i < sides; i++)
            {
                double a = i * Math.PI * 2 / sides, b = (i + 1) * Math.PI * 2 / sides;
                Vector3d p = Body(height[k], a, wide[k]), q = Body(height[k], b, wide[k]), r = Body(height[k + 1], b, wide[k + 1]), s = Body(height[k + 1], a, wide[k + 1]);
                var o = Turn(Math.Cos((a + b) / 2), Math.Sin((a + b) / 2), 0.1, twist);
                clothBin.Tri(p, q, r, o, Lit(i % 3 == 0 ? RobeDark : Robe));
                clothBin.Tri(p, r, s, o, Lit(i % 3 == 0 ? RobeDark : Robe));
            }

        // the ragged cape over the shoulders
        for (int i = 0; i < 14; i++)
        {
            double a = i * Math.PI * 2 / 14, b = (i + 1) * Math.PI * 2 / 14, m = (a + b) / 2;
            Vector3d p = Body(1.10, a, 0.13, 0.8), q = Body(1.10, b, 0.13, 0.8);
            Vector3d r = Body(0.82, b, 0.31, 0.74), s = Body(0.82, a, 0.31, 0.74), tip = Body(i % 2 == 0 ? 0.55 : 0.68, m, 0.32, 0.76);
            var o = Turn(Math.Cos(m), Math.Sin(m), 0.6, twist);
            var col = i % 2 == 0 ? (Robe * 1.12f) with { A = 0 } : Robe;
            Sheet(p, q, r, o, col);
            Sheet(p, r, s, o, col);
            Sheet(s, r, tip, o, col);
        }

        // ropes: crossed on the back, a loop on the breast, coils and a knot at the waist
        foreach (double side in new[] { 1.0, -1.0 })
        {
            Cord(0.018, Body(1.04, side * 1.2, 0.20), Body(0.72, Math.PI - side * 0.25, 0.31, 0.76), Body(0.30, Math.PI + side * 0.75, 0.215), Body(0.05, Math.PI + side * 1.3, 0.21));
            Cord(0.018, Body(1.04, side * 1.0, 0.22), Body(0.70, side * 0.55, 0.335, 0.76), Body(0.52, 0, 0.31, 0.78));
        }
        for (int coil = 0; coil < 2; coil++)
        {
            var round = new Vector3d[17];
            for (int i = 0; i <= 16; i++) round[i] = Body(0.04 + coil * 0.14 + 0.03 * Math.Sin(i * 0.8 + coil * 2), i * Math.PI / 8, 0.20);
            Cord(0.022, round);
        }
        var knot = Body(0.08, 0.15, 0.22);
        Tube(knot + new Vector3d(0, 0, -0.04), knot + new Vector3d(0, 0, 0.04), 0.045, 0.045, Rope, 6);
        var tassel = knot + Turn(0.02, 0, -0.30, twist);
        Cord(0.014, knot, knot + Turn(0.05, 0.02, -0.16, twist), tassel);
        Tube(tassel, tassel + new Vector3d(0, 0, -0.09), 0.02, 0.04, Rope, 6);

        // little bells: three on the breast, two on either hip; they swing behind the walk
        var lag = new Vector3d(-vel.x, -vel.y, 0) * 0.10 + Turn(0, 0.05 * Math.Sin(clock * 9) * Math.Min(1, vel.Length), 0);
        Chime(Body(0.56, 0, 0.335, 0.78), 0.12, lag);
        Chime(Body(0.70, 0.55, 0.345, 0.76), 0.11, lag);
        Chime(Body(0.70, -0.55, 0.345, 0.76), 0.11, lag);
        foreach (double side in new[] { 1.0, -1.0 })
        {
            Chime(Body(0.02, side * 0.80, 0.27), 0.15, lag + Turn(0.10, 0.10 * side, 0, twist));
            Chime(Body(0.04, side * 1.30, 0.29), 0.14, lag + Turn(0, 0.16 * side, 0, twist));
        }

        var head = chest + Turn(0.03 + pose.LeanForward * 0.12, pose.LeanLeft * 0.08, 0.22, twist * 0.65);
        Head(g, head, twist * 0.65);
        Arms(g, chest, shoulderZ, head, twist);

        clothBin.Commit(clothMesh);
        glowBin.Commit(glowMesh);
    }

    private void Legs(Vector3d waist, double waistZ)
    {
        for (int i = 0; i < 2; i++)
        {
            var foot = gait[i];
            double side = i == 0 ? 1 : -1;
            var hip = waist + Turn(0, 0.11 * side, -0.08);
            var ankle = new Vector3d(foot.At.x, foot.At.y, 0.11 + foot.Lift);
            var knee = Hunter3D.Bend(hip, ankle, 0.47, 0.47, hip + Turn(1, 0.1 * side, -0.4));
            Tube(hip, knee, 0.095, 0.075, Hose);
            Tube(knee, ankle, 0.075, 0.055, Hose);
            for (int w = 0; w < 4; w++)
            {
                var a = knee + (ankle - knee) * (0.22 + 0.19 * w);
                Tube(a, a + (ankle - knee) * 0.14, 0.080 - 0.006 * w, 0.074 - 0.006 * w, Wrap);
            }
            var toe = new Vector3d(Math.Cos(foot.Heading), Math.Sin(foot.Heading), 0);
            var sole = new Vector3d(foot.At.x, foot.At.y, 0.055 + foot.Lift);
            Tube(sole - toe * 0.07, sole + toe * 0.07, 0.062, 0.062, Boot);
            Tube(sole + toe * 0.07, sole + toe * 0.17 - new Vector3d(0, 0, 0.012), 0.062, 0.038, Boot);
            Tube(sole, ankle + new Vector3d(0, 0, 0.07), 0.066, 0.064, Boot);
        }
    }

    /// <summary>Two tiers of torn cloth; the lower one is open in front, where the legs show.</summary>
    private void Skirt(Vector3d waist, double waistZ, double tremble)
    {
        const int sides = 14;
        var trail = new Vector3d(-vel.x, -vel.y, 0) * 0.06;
        for (int tier = 0; tier < 2; tier++)
        {
            double top = tier == 0 ? 0.02 : -0.30 * waistZ, hem = waistZ * (tier == 0 ? 0.48 : 0.20);
            double rTop = tier == 0 ? 0.175 : 0.215, rHem = (tier == 0 ? 0.285 : 0.315) + 0.22 * pose.Kneel;
            for (int i = 0; i < sides; i++)
            {
                double a = (i + 0.5 * tier) * Math.PI * 2 / sides, b = a + Math.PI * 2 / sides, m = (a + b) / 2;
                if (tier == 1 && Math.Cos(m) > 0.86) continue;
                double ragged = ((i * 7 + tier * 3) % 5) * 0.035;
                Vector3d Round(double angle, double r, double z) => new Vector3d(waist.x, waist.y, 0) + trail * Math.Clamp((waistZ - z) / waistZ, 0, 1)
                    + Turn(Math.Cos(angle) * r * 0.86, Math.Sin(angle) * r, Math.Max(0.025, z) + tremble * Math.Sin(angle * 3));
                Vector3d p = Round(a, rTop, waistZ + top), q = Round(b, rTop, waistZ + top);
                Vector3d r2 = Round(b, rHem, hem + ragged * 0.5), s = Round(a, rHem, hem + ragged), tip = Round(m, rHem * 1.05, hem - 0.09 + ragged);
                var o = Turn(Math.Cos(m), Math.Sin(m), 0.25);
                var col = (i + tier) % 3 == 0 ? RobeDark : Robe;
                Sheet(p, q, r2, o, col);
                Sheet(p, r2, s, o, col);
                Sheet(s, r2, tip, o, col);
            }
        }
    }

    /// <summary>A pointed hood round a blind mask of bronze.</summary>
    private void Head(DuelGhost g, Vector3d head, double yaw)
    {
        Vector3d At_(double f, double l, double z) => head + Turn(f, l, z, yaw);
        // rings from the chin to the peak, each open towards the front as far as the face
        double[] z = { -0.20, -0.09, 0.03, 0.14, 0.22, 0.29 };
        double[] r = { 0.150, 0.170, 0.175, 0.155, 0.095, 0.004 };
        double[] back = { 0.01, 0.01, 0.015, 0.02, 0.045, 0.11 };
        double[] open = { 0.90, 0.95, 0.90, 0.60, 0, 0 };
        const int sides = 14;
        Vector3d On(int k, double turn)
        {
            double a = open[k] + turn * (Math.PI * 2 - 2 * open[k]);
            return At_(Math.Cos(a) * r[k] - back[k], Math.Sin(a) * r[k], z[k]);
        }
        for (int k = 0; k + 1 < z.Length; k++)
            for (int i = 0; i < sides; i++)
            {
                double a = i / (double)sides, b = (i + 1.0) / sides;
                Vector3d p = On(k, a), q = On(k, b), s = On(k + 1, a), t = On(k + 1, b);
                var o = (p + q + s + t) / 4 - At_(-back[k], 0, (z[k] + z[k + 1]) / 2 - 0.03);
                Sheet(p, q, t, o, Robe);
                Sheet(p, t, s, o, Robe);
            }
        Tube(At_(-0.02, 0, -0.17), At_(-0.02, 0, 0.12), 0.09, 0.09, Hollow);

        // the mask: a narrow bell of bronze with a chevron over where eyes would be
        double[] mz = { -0.155, -0.08, 0.02, 0.09, 0.135 };
        double[] mw = { 0.060, 0.095, 0.098, 0.082, 0.040 };
        double[] mf = { 0.125, 0.150, 0.155, 0.135, 0.085 };
        for (int k = 0; k + 1 < mz.Length; k++)
            foreach (double side in new[] { 1.0, -1.0 })
            {
                Vector3d a = At_(mf[k] + 0.028, 0, mz[k]), b = At_(mf[k] - 0.02, mw[k] * side, mz[k]);
                Vector3d c = At_(mf[k + 1] - 0.02, mw[k + 1] * side, mz[k + 1]), d = At_(mf[k + 1] + 0.028, 0, mz[k + 1]);
                var o = Turn(1, 0.6 * side, 0, yaw);
                clothBin.Tri(a, b, c, o, Lit(Bronze));
                clothBin.Tri(a, c, d, o, Lit(Bronze));
            }
        foreach (double side in new[] { 1.0, -1.0 })
        {
            Tube(At_(0.186, 0, 0.012), At_(0.140, 0.092 * side, 0.052), 0.009, 0.009, BronzeEdge, 5);
            Tube(At_(0.186, 0, -0.012), At_(0.140, 0.092 * side, 0.028), 0.006, 0.006, Iron, 5);
        }

        // amber on the brow when the bell-ringer expects a repeated habit (rule 5)
        if (g.Expects != Habit.None && g.Mood != GhostMood.Stunned)
        {
            var amber = new Color(1.0f, 0.72f, 0.24f, 0.92f);
            foreach (double side in new[] { 1.0, -1.0 }) Hunter3D.Ring(glowBin, At_(0.19, 0, 0.055), At_(0.15, 0.10 * side, 0.095), 0.016, 0.012, amber, 6);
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
    private void Arms(DuelGhost g, Vector3d chest, double shoulderZ, Vector3d head, double twist)
    {
        const double Long = 0.68;
        var grip = At(pose.BellGrip.x, pose.BellGrip.y, Math.Max(0.42, pose.BellGrip.z));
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
        foreach (double side in new[] { 1.0, -1.0 })
        {
            var shoulder = chest + Turn(0, 0.215 * side, -0.04, twist);
            var hand = grip - shaft * (side > 0 ? 0.02 : 0.22);
            var hint = overhead ? shoulder + Turn(0.15, 0.85 * side, 0.45, twist) : shoulder + Turn(-0.25, 0.75 * side, -0.35, twist);
            var elbow = Hunter3D.Bend(shoulder, hand, 0.44, 0.44, hint);
            var along = hand - elbow;
            // sleeve to past the elbow with a torn edge, bare skin, then the wraps
            Tube(shoulder, elbow, 0.085, 0.078, Robe);
            Tube(elbow, elbow + along * 0.16, 0.080, 0.062, RobeDark);
            Tube(elbow + along * 0.10, elbow + along * 0.36, 0.045, 0.040, Skin);
            for (int w = 0; w < 4; w++) Tube(elbow + along * (0.34 + 0.13 * w), elbow + along * (0.45 + 0.13 * w), 0.056 - 0.004 * w, 0.052 - 0.004 * w, Wrap);
            var d = along.Normalized;
            Tube(hand - d * 0.06, hand + d * 0.05, 0.040, 0.046, Skin, 7);
        }
    }
}
