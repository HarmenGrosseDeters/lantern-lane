using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// How the body of <see cref="HunterBody"/> is held, and the hard things it carries, which are drawn anew for every picture.
/// </summary>
public sealed partial class Hunter3D
{
    private static readonly Color Strap = new(0.56f, 0.34f, 0.19f), Sack = new(0.62f, 0.44f, 0.28f), Boot = new(0.42f, 0.27f, 0.18f), Band = new(0.24f, 0.15f, 0.11f),
        Steel = new(0.86f, 0.90f, 0.98f), Brass = new(0.86f, 0.64f, 0.28f), DarkBrass = new(0.52f, 0.37f, 0.17f), Buckle = new(0.72f, 0.72f, 0.70f);

    private static readonly Vector3d Up = new(0, 0, 1);

    private static Color Worn(Color c, int part, int i, double much = 0.16)
    {
        double h = Math.Sin(part * 12.9898 + i * 78.233) * 43758.5453;
        float k = (float)(1 + much * (2 * (h - Math.Floor(h)) - 1));
        return new Color(Math.Min(1, c.R * k), Math.Min(1, c.G * k), Math.Min(1, c.B * k));
    }

    private (Vector3d Hip, Vector3d Knee, Vector3d Foot) Leg(int i)
    {
        double s = i == 0 ? -1 : 1, lift = step[i] < 1 ? 0.13 * Math.Sin(step[i] * Math.PI) : 0;
        var h = Body(0.085 * s, 0, 0.64);
        var f = new Vector3d(foot[i].x, foot[i].y, HunterBody.Height(0.075) + lift);
        return (h, Bend(h, f, HunterBody.Thigh, HunterBody.Shin, Local(0.09 * s, 1.2, 0.4)), f);
    }

    private const double CoatLong = HunterBody.CoatLong, Belt = HunterBody.Belt;

    public void Draw()
    {
        bin.Clear();
        fire.Clear();
        double turned = heading + pose.Twist;
        var fwd = new Vector3d(Math.Cos(turned), Math.Sin(turned), 0);
        var right = new Vector3d(fwd.y, -fwd.x, 0);
        double bob = vel.Length > 0.3 ? 0.035 * Math.Abs(Math.Sin(step[0] * Math.PI) + Math.Sin(step[1] * Math.PI)) : 0.012 * Math.Sin(clock * 2.2);

        Torso(bob);
        for (int i = 0; i < 2; i++) LegBones(i);
        SkirtBones();

        var top = Lantern + Up * 0.225;
        var shoulder = Body(-0.19, 0, 1.10 + bob);
        var elbow = Bend(shoulder, top, HunterBody.ArmHalf, HunterBody.ArmHalf, shoulder - right * 0.6 - Up * 0.6);
        var shoulder2 = Body(0.19, 0, 1.10 + bob);
        var hand = Hand;
        var elbow2 = Bend(shoulder2, hand, HunterBody.ArmHalf, HunterBody.ArmHalf, shoulder2 + right * 0.5 - fwd * 0.7);
        Arm(HunterBody.ArmL, shoulder, elbow, top, turned);
        Arm(HunterBody.ArmR, shoulder2, elbow2, hand, turned);

        BeltAndBags();
        if (SkinnedFigure.Painting == null) Buttons();
        DrawLantern(top);
        Sabre(hand, Along, right);
        bin.Commit(bodyMesh);
        fire.Commit(fireMesh);
    }

    private void Torso(double bob)
    {
        // the higher a bone, the more of the torso's turn it has
        for (int b = HunterBody.Pelvis; b <= HunterBody.Head; b++)
        {
            var (h, t) = HunterBody.Layout[b];
            double high = Math.Clamp(((h.z + t.z) / 2 - 0.5) / 0.4, 0, 1);
            body.Place(b, Body(h.x, h.y, h.z + (h.z > 1 ? bob : 0)), Body(t.x, t.y, t.z + (t.z > 1 ? bob : 0)), heading + pose.Twist * high);
        }
    }

    private void LegBones(int i)
    {
        int first = i == 0 ? HunterBody.LegL : HunterBody.LegR;
        var (hip, knee, f) = Leg(i);
        var ahead = Local(0, 1, 0) - Local(0, 0, 0);
        body.Place(first, hip, knee, heading);
        body.Place(first + 1, knee, f, heading);
        body.Place(first + 2, f, f + ahead * 0.15 - Up * 0.04, heading);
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
                Vector2d f = new(Math.Cos(turn), Math.Sin(turn)), r = new(f.y, -f.x), at = middle + hem * (t * t);
                double a = HunterBody.Strips[s] * Math.PI * (0.95 - 0.07 * t);
                var way = r * (Math.Sin(a) * 1.08) - f * (Math.Cos(a) * 0.94);
                double far = 0.176 + 0.115 * t, push = 0;
                foreach (var (hip, knee, foot) in legs)
                {
                    Vector3d q = z > knee.z ? knee + (hip - knee) * Math.Clamp((z - knee.z) / Math.Max(0.05, hip.z - knee.z), 0, 1)
                                            : foot + (knee - foot) * Math.Clamp((z - foot.z) / Math.Max(0.05, knee.z - foot.z), 0, 1);
                    var d = q.xy - at;
                    double along = d.Dot(way), beside = Math.Abs(d.DotPerp(way));
                    push = Math.Max(push, (along + 0.115 - far) * Math.Clamp(1.8 - beside / 0.13, 0, 1));
                }
                push = Math.Min(push, 0.26);
                var o = at + way * (far + push);
                p[k] = new Vector3d(o.x, o.y, z * (1 - 0.55 * pose.Crouch) + 0.40 * push * t);
            }
            body.Place(HunterBody.CoatUpper + s, p[0], p[1], heading);
            body.Place(HunterBody.CoatLower + s, p[1], p[2], heading);
        }
    }

    private void Arm(int first, Vector3d shoulder, Vector3d elbow, Vector3d end, double turned)
    {
        var way = (end - elbow).Normalized;
        var wrist = elbow + way * 0.24;
        body.Place(first, shoulder, elbow, turned);
        body.Place(first + 1, elbow, wrist, turned);
        body.Place(first + 2, wrist, elbow + way * 0.33, turned);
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

    private void BeltAndBags()
    {
        // beside the leather of the coat the plain colours would glare
        float shade = 0.55f;
        Color sack = Sack * shade, strap = Strap * shade;
        Vector3d f = Local(0, 1, 0) - Local(0, 0, 0), r = Local(1, 0, 0) - Local(0, 0, 0);
        for (int i = 0; i < 12; i++)
        {
            double a0 = Math.PI * 2 * i / 12, a1 = Math.PI * 2 * (i + 1) / 12;
            Vector3d P(double a, double up) => Body(Math.Sin(a) * 0.188, Math.Cos(a) * 0.162, up);
            var o = P((a0 + a1) / 2, Belt) - Body(0, 0, Belt);
            bin.Tri(P(a0, Belt - 0.030), P(a1, Belt - 0.030), P(a1, Belt + 0.030), o, Worn(strap, 2, i));
            bin.Tri(P(a0, Belt - 0.030), P(a1, Belt + 0.030), P(a0, Belt + 0.030), o, Worn(strap, 2, i));
        }
        Vector3d At(double a, double far, double up) => Body(Math.Sin(a) * far * 1.1, -Math.Cos(a) * far, up);
        // four sacks of salt at the back, tied at the neck
        for (int i = 0; i < 4; i++)
        {
            double a = (i - 1.5) * 0.52;
            Vector3d t = At(a, 0.195, Belt - 0.01), m = At(a, 0.215, Belt - 0.070), b = At(a, 0.205, Belt - 0.135);
            Tube(t + (t - m) * 0.45, t, 0.034, 0.016, Worn(sack, 50, i), 6);
            Tube(t, m, 0.018, 0.052, Worn(sack, 51, i), 7);
            Tube(m, b, 0.052, 0.026, Worn(sack, 52, i), 7);
        }
        // boxes at the sides, the buckle in front
        foreach (double a in new[] { 1.75, 2.35, -2.35 }) Tube(At(a, 0.205, Belt + 0.035), At(a, 0.205, Belt - 0.065), 0.045, 0.045, Worn(strap, 53, (int)(a * 9)), 4);
        Tube(At(Math.PI, 0.150, Belt), At(Math.PI, 0.180, Belt), 0.040, 0.040, Buckle, 4);
        // the scabbard on the left
        Vector3d top = Body(-0.235, 0.05, Belt - 0.02), end = Body(-0.30, -0.40, 0.30);
        Tube(top, end, 0.026, 0.016, Boot, 6);
        Tube(top - (end - top) * 0.02, top + (end - top) * 0.05, 0.031, 0.029, Buckle, 6);
        Tube(end - (end - top) * 0.09, end + (end - top) * 0.03, 0.021, 0.004, Buckle, 6);
        // the strap across the chest
        for (int side = -1; side <= 1 && SkinnedFigure.Painting == null; side += 2)
            Tube(Body(-0.17, 0.03 * side, 1.10), Body(0.15, 0.135 * side, Belt + 0.03), 0.020, 0.020, strap, 4);
    }

    private Vector3d Hand => Body(pose.Hand.x, pose.Hand.y + (acting ? 0 : 0.03 * Math.Sin(clock * 2.2)), pose.Hand.z);
    private Vector3d Along
    {
        get
        {
            var o = Local(0, 0, 0);
            var d = (Local(pose.Blade.x, pose.Blade.y, pose.Blade.z) - o).Normalized;
            return Math.Abs(d.z) > 0.985 ? (d + new Vector3d(0.12, 0.05, 0)).Normalized : d;
        }
    }

    /// <summary>A brass lantern with two shutters that swing shut in front of the flame.</summary>
    private void DrawLantern(Vector3d hand)
    {
        var c = Lantern;
        var f = new Vector3d(aim.x, aim.y, 0).Normalized;
        var r = new Vector3d(f.y, -f.x, 0);
        if (shut < 0.9)
        {
            Ring(fire, c - Up * 0.085, c, 0.040, 0.066, new Color(1f, 0.72f, 0.30f), 6);
            Ring(fire, c, c + Up * 0.080, 0.066, 0.034, new Color(1f, 0.86f, 0.50f), 6);
        }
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
        const double from = 0.07, to = 1.02;
        Vector3d Mid(int i) { double u = i / (double)parts; return hand + along * (from + (to - from) * u) - edge * (0.032 * 4 * u * (1 - u) * 0.6); }
        double Wide(int i) => i == parts ? 0 : 0.030 - 0.011 * i / parts;
        for (int i = 0; i < parts; i++)
            foreach (double f in new[] { 1.0, -1.0 })
                foreach (double e in new[] { 1.0, -1.0 })
                {
                    var o = flat * f + edge * e * 0.4;
                    Vector3d r0 = Mid(i) + flat * (0.009 * f), r1 = Mid(i + 1) + flat * (i + 1 == parts ? 0 : 0.008 * f), e0 = Mid(i) + edge * (Wide(i) * e), e1 = Mid(i + 1) + edge * (Wide(i + 1) * e);
                    bin.Tri(r0, e0, e1, o, Steel);
                    bin.Tri(r0, e1, r1, o, Steel);
                }
    }

    private void Tube(Vector3d a, Vector3d b, double ra, double rb, Color col, int n = 7) => Ring(bin, a, b, ra, rb, col, n);
}
