using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// How the body of <see cref="HunterBody"/> is held, and the hard things it carries, which are drawn anew for every picture.
/// </summary>
public sealed partial class Hunter3D
{
    private static readonly Color Boot = new(0.42f, 0.27f, 0.18f), Band = new(0.24f, 0.15f, 0.11f),
        Steel = new(0.60f, 0.68f, 0.82f), Edge = new(0.80f, 0.86f, 0.96f), Spine = new(0.24f, 0.27f, 0.35f), Brass = new(0.86f, 0.64f, 0.28f), DarkBrass = new(0.52f, 0.37f, 0.17f), Buckle = new(0.72f, 0.72f, 0.70f);

    private static readonly Vector3d Up = new(0, 0, 1);

    private static Color Worn(Color c, int part, int i, double much = 0.16)
    {
        double h = Math.Sin(part * 12.9898 + i * 78.233) * 43758.5453;
        float k = (float)(1 + much * (2 * (h - Math.Floor(h)) - 1));
        return new Color(Math.Min(1, c.R * k), Math.Min(1, c.G * k), Math.Min(1, c.B * k));
    }

    private (Vector3d Hip, Vector3d Knee, Vector3d Foot) Leg(int i)
    {
        var h = Rig.Hip(i);
        var f = motion.Foot(i);
        return (h, Bend(h, f, HunterBody.Thigh, HunterBody.Shin, Local(i == 0 ? -0.09 : 0.09, 1.2, 0.4)), f);
    }

    private const double CoatLong = HunterBody.CoatLong, Belt = HunterBody.Belt;

    public void Draw()
    {
        bin.Clear();
        fire.Clear();
        double turned = heading + pose.Twist;
        var fwd = new Vector3d(Math.Cos(turned), Math.Sin(turned), 0);
        var right = new Vector3d(fwd.y, -fwd.x, 0);
        double bob = motion.Bob;

        Torso(bob);
        for (int i = 0; i < 2; i++) LegBones(i);
        SkirtBones();

        var top = Lantern + Carried + Up * 0.225;
        var shoulder = Body(-0.19, 0, 1.10 + bob);
        var elbow = Bend(shoulder, top, ArmPose, ArmPose, shoulder - right * 0.3 - fwd * 0.2 - Up * 0.9);
        var shoulder2 = Body(0.19, 0, 1.10 + bob);
        var hand = Hand;
        var elbow2 = Bend(shoulder2, hand, ArmPose, ArmPose, shoulder2 + right * 0.5 - fwd * 0.7);
        Arm(HunterBody.ArmL, shoulder, elbow, top, turned);
        Arm(HunterBody.ArmR, shoulder2, elbow2, hand, turned);

        Scabbard();
        if (SkinnedFigure.Painting == null) Buttons();
        Buckles();
        DrawLantern(top);
        Sabre(hand, motion.Blade, right);
        bin.Commit(bodyMesh);
        fire.Commit(fireMesh);
    }

    private void Torso(double bob)
    {
        var ahead = new Vector3d(Math.Cos(heading), Math.Sin(heading), 0);
        // the higher a bone, the more of the torso's turn it has
        for (int b = HunterBody.Pelvis; b <= HunterBody.Head; b++)
        {
            var (h, t) = HunterBody.Layout[b];
            double high = Math.Clamp(((h.z + t.z) / 2 - 0.5) / 0.4, 0, 1);
            double turn = heading + pose.Hips + (pose.Twist - pose.Hips) * high + (b == HunterBody.Head ? motion.Look : 0)
                - (b >= HunterBody.Neck ? motion.Stride : 0);
            Vector3d low = Body(h.x, h.y, h.z + (h.z > 1 ? bob : 0)), high_ = Body(t.x, t.y, t.z + (t.z > 1 ? bob : 0));
            if (b == HunterBody.Head)
            {
                high_ += ahead * (high_.z - low.z) * Math.Sin(motion.Nod);
                body.Place(HunterBody.Hat, low + Up * (0.4 * hatAt.z), high_ + hatAt, turn);
            }
            body.Place(b, low, high_, turn);
        }
    }

    private void LegBones(int i)
    {
        int first = i == 0 ? HunterBody.LegL : HunterBody.LegR;
        var (hip, knee, f) = Leg(i);
        Vector3d ahead;
        // a planted foot keeps the direction it was put down in
        double toe = motion.Gait[i].Heading;
        ahead = new Vector3d(Math.Cos(toe), Math.Sin(toe), 0);
        body.Place(first, hip, knee, heading + pose.Hips * 0.5, true);
        body.Place(first + 1, knee, f, toe, true);
        body.Place(first + 2, f, f + ahead * 0.15 - Up * 0.04, toe);
    }

    /// <summary>
    /// The skirt of the coat hangs on six strips of two bones. Its bell hangs behind the movement (<see cref="hem"/>), and a leg that
    /// strides out carries the strip in front of it along.
    /// </summary>
    private void SkirtBones()
    {
        var legs = new[] { Leg(0), Leg(1) };
        Vector2d middle = Body(0, 0, Belt).xy;
        for (int s = 0; s < HunterBody.Strips.Length; s++)
        {
            var p = new Vector3d[3];
            for (int k = 0; k < 3; k++)
            {
                double t = k / 2.0, z = HunterBody.Height(Belt - CoatLong * t);
                double turn = heading + Math.IEEERemainder(hemHeading - heading, Math.PI * 2) * t;
                Vector2d f = new(Math.Cos(turn), Math.Sin(turn)), r = new(f.y, -f.x), at = middle + hem[s % hem.Length] * (t * t);
                double a = HunterBody.Strips[s] * Math.PI * (0.95 - 0.07 * t);
                var way = r * (Math.Sin(a) * HunterBody.SkirtWide) - f * (Math.Cos(a) * HunterBody.SkirtDeep);
                double far = HunterBody.SkirtWaist + (HunterBody.SkirtFlare + flare) * t, push = 0;
                foreach (var (hip, knee, foot) in legs)
                {
                    Vector3d q = z > knee.z ? knee + (hip - knee) * Math.Clamp((z - knee.z) / Math.Max(0.05, hip.z - knee.z), 0, 1)
                                            : foot + (knee - foot) * Math.Clamp((z - foot.z) / Math.Max(0.05, knee.z - foot.z), 0, 1);
                    var d = q.xy - at;
                    double along = d.Dot(way), beside = Math.Abs(d.DotPerp(way));
                    push = Math.Max(push, (along + 0.100 - far) * Math.Clamp(1.8 - beside / 0.13, 0, 1));
                }
                push = Math.Min(push, 0.26);
                var o = at + way * (far + push);
                p[k] = new Vector3d(o.x, o.y, z * (1 - 0.55 * pose.Crouch) + 0.40 * push * t);
            }
            body.Place(HunterBody.CoatUpper + s, p[0], p[1], heading);
            body.Place(HunterBody.CoatLower + s, p[1], p[2], heading);
        }
    }

    // a little longer than the arm as made, so that the hand reaches where the poses want it; the bones stretch to it
    private const double ArmPose = 0.31;

    private void Arm(int first, Vector3d shoulder, Vector3d elbow, Vector3d end, double turned)
    {
        var way = (end - elbow).Normalized;
        // the fist closes round what it holds, however far that is from the elbow
        var wrist = end - way * (HunterBody.ArmHalf - 0.22);
        body.Place(first, shoulder, elbow, turned, true);
        body.Place(first + 1, elbow, wrist, turned, true);
        body.Place(first + 2, wrist, wrist + way * 0.09, turned);
    }

    /// <summary>Two rows of brass buttons on the breast.</summary>
    private void Buttons()
    {
        foreach (double s in new[] { -0.062, 0.062 })
            for (int i = 0; i < 3; i++)
            {
                double z = 0.76 + 0.085 * i;
                Tube(Body(s, 0.125 + 0.004 * i, z), Body(s, 0.152 + 0.004 * i, z), 0.014, 0.009, Brass, 6);
            }
    }

    /// <summary>The buckle of the belt and two of the strap across the breast, big enough to show from the camera.</summary>
    private void Buckles()
    {
        foreach (var (s, ahead, z, size) in new[] { (0.0, 0.118, Belt, 0.034), (-0.045, 0.128, 0.90, 0.019), (0.050, 0.122, 0.775, 0.019) })
            Tube(Body(s, ahead, z), Body(s, ahead + 0.022, z), size, size * 0.8, Brass, 4);
    }

    /// <summary>The empty scabbard on the left; belt and bags are part of the body.</summary>
    private void Scabbard()
    {
        Vector3d top = Body(-0.215, 0.03, Belt - 0.02), end = Body(-0.29, -0.36, 0.30);
        Tube(top, end, 0.024, 0.015, Boot, 6);
        Tube(top - (end - top) * 0.02, top + (end - top) * 0.05, 0.029, 0.027, Buckle, 6);
        Tube(end - (end - top) * 0.09, end + (end - top) * 0.03, 0.020, 0.004, Buckle, 6);
    }

    private Vector3d Hand => Rig.Hand;

    /// <summary>A brass lantern with two shutters that swing shut in front of the flame.</summary>
    private void DrawLantern(Vector3d hand)
    {
        // the flame stays where the rules look from; the lantern swings a little about it
        var c = Lantern + Carried + new Vector3d(swing.x, swing.y, 0) * 0.225;
        var f = new Vector3d(aim.x, aim.y, 0).Normalized;
        var r = new Vector3d(f.y, -f.x, 0);
        if (shut < 0.9) Panes(c);
        else Ring(bin, c - Up * 0.085, c + Up * 0.08, 0.055, 0.055, new Color(0.10f, 0.07f, 0.05f), 6);
        // foot and roof in steps, the chimney, the bow
        Ring(bin, c - Up * 0.150, c - Up * 0.120, 0.098, 0.098, Brass, 8);
        Ring(bin, c - Up * 0.120, c - Up * 0.085, 0.092, 0.066, DarkBrass, 8);
        Ring(bin, c + Up * 0.080, c + Up * 0.095, 0.090, 0.098, DarkBrass, 8);
        Ring(bin, c + Up * 0.095, c + Up * 0.130, 0.098, 0.048, Brass, 8);
        Ring(bin, c + Up * 0.130, c + Up * 0.165, 0.040, 0.040, DarkBrass, 8);
        Ring(bin, c + Up * 0.165, c + Up * 0.185, 0.052, 0.014, Brass, 8);
        var last = c - r * 0.080 + Up * 0.105;
        for (int i = 1; i <= 5; i++)
        {
            double a = Math.PI * i / 5;
            var next = c - r * (0.080 * Math.Cos(a)) + Up * (0.105 + (hand.z - c.z - 0.105) * Math.Sin(a));
            Ring(bin, last, next, 0.007, 0.007, Brass, 4);
            last = next;
        }
        for (int i = 0; i < 4; i++)
        {
            double a = Math.PI / 4 + i * Math.PI / 2;
            var q = (f * Math.Cos(a) + r * Math.Sin(a)) * 0.078;
            Ring(bin, c + q - Up * 0.09, c + q + Up * 0.09, 0.007, 0.007, Brass, 4);
        }
        foreach (double s in new[] { 1.0, -1.0 })
        {
            // the hinge is at the front corner; open, the plate stands out to the side and throws the light forward
            var hinge = c + f * 0.066 + r * (0.066 * s);
            double turn = (1 - shut) * 2.3;
            var way = r * (-s * Math.Cos(turn)) + f * Math.Sin(turn) * 0.8 + r * (s * 0.15 * (1 - shut));
            var o = way.Cross(Up).Normalized;
            Vector3d a = hinge - Up * 0.078, b = hinge + Up * 0.078, d = way.Normalized * 0.068;
            foreach (double k in new[] { 1.0, -1.0 })
            {
                var off = o * (0.004 * k);
                var col = k * s > 0 ? new Color(0.98f, 0.80f, 0.42f) : DarkBrass;
                bin.Tri(a + off, a + d + off, b + d + off, o * k, col);
                bin.Tri(a + off, b + d + off, b + off, o * k, col);
            }
        }
    }

    /// <summary>
    /// The charge is read off the lantern itself: three panes above one another, one more lit for each, so that the light stands higher;
    /// with all three the whole lantern burns white. Height and brightness tell it, not colour alone.
    /// </summary>
    private void Panes(Vector3d c)
    {
        bool full = charge >= DuelSimulation.FullCharge;
        const double low = -0.085, high = 0.080, each = (high - low) / DuelSimulation.FullCharge;
        for (int i = 0; i < DuelSimulation.FullCharge; i++)
        {
            var from = c + Up * (low + i * each);
            var colour = full ? new Color(1.25f, 1.20f, 1.05f)
                : i < charge ? new Color(0.75f, 0.45f, 0.13f)
                : new Color(0.035f, 0.016f, 0.006f);
            double wide = i == 1 ? 0.070 : 0.060;
            if (i > 0 || charge > 0) Ring(fire, from + Up * 0.006, from + Up * (each - 0.006), wide, wide, colour, 6);
            if (i > 0) Ring(bin, from - Up * 0.006, from + Up * 0.006, 0.074, 0.074, DarkBrass, 6);
        }
        // with no charge a small flame still burns in the open bottom, or the lantern that lights the room would look put out
        if (charge == 0)
        {
            var wick = c + Up * (low + 0.012);
            Ring(fire, wick, wick + Up * 0.014, 0.016, 0.030, new Color(0.75f, 0.40f, 0.10f), 6);
            Ring(fire, wick + Up * 0.014, wick + Up * 0.048, 0.030, 0.002, new Color(0.85f, 0.55f, 0.18f), 6);
        }
    }

    /// <summary>A slim sabre: a slightly bent blade, a brass bow around the fingers. The point is as far out as the rules strike.</summary>
    private void Sabre(Vector3d hand, Vector3d along, Vector3d right)
    {
        var flat = along.Cross(right).Normalized;
        var edge = along.Cross(flat).Normalized;
        Tube(hand - along * 0.10, hand + along * 0.06, 0.020, 0.022, Band, 6);
        Tube(hand - along * 0.13, hand - along * 0.095, 0.016, 0.028, Brass, 6);
        Tube(hand + along * 0.055, hand + along * 0.072, 0.046, 0.046, Brass, 8);
        var last = hand + along * 0.065 + edge * 0.045;
        foreach (var (u, w) in new[] { (0.035, 0.082), (-0.03, 0.088), (-0.085, 0.060), (-0.115, 0.012) })
        {
            var next = hand + along * u + edge * w;
            Tube(last, next, 0.009, 0.009, Brass, 5);
            last = next;
        }
        Tube(hand + along * 0.065 - edge * 0.03, hand + along * 0.080 - edge * 0.085, 0.012, 0.014, Brass, 5);
        const int parts = 5;
        const double from = 0.07, to = HunterMoves.BladeLong;
        Vector3d Mid(int i) { double u = i / (double)parts; return hand + along * (from + (to - from) * u) - edge * (0.032 * 4 * u * (1 - u) * 0.6); }
        double Wide(int i) => i == parts ? 0 : 0.030 - 0.011 * i / parts;
        for (int i = 0; i < parts; i++)
            foreach (double f in new[] { 1.0, -1.0 })
                foreach (double e in new[] { 1.0, -1.0 })
                {
                    var o = flat * f + edge * e * 0.4;
                    Vector3d r0 = Mid(i) + flat * (0.009 * f), r1 = Mid(i + 1) + flat * (i + 1 == parts ? 0 : 0.008 * f), e0 = Mid(i) + edge * (Wide(i) * e), e1 = Mid(i + 1) + edge * (Wide(i + 1) * e);
                    // a bright edge and a dark back: the blade keeps its shape also where the lantern lights it fully
                    var shade = e < 0 ? Edge : f > 0 ? Steel : Spine;
                    bin.Tri(r0, e0, e1, o, shade);
                    bin.Tri(r0, e1, r1, o, shade);
                }
    }

    private void Tube(Vector3d a, Vector3d b, double ra, double rb, Color col, int n = 7) => Ring(bin, a, b, ra, rb, col, n);
}
