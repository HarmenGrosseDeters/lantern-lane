using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>What the hunter wears and carries. Every facet has its own shade, so that leather reads as cut and folded.</summary>
public sealed partial class Hunter3D
{
    private static readonly Color Leather = new(0.56f, 0.38f, 0.25f), CapeBrown = new(0.64f, 0.43f, 0.28f), Lining = new(0.22f, 0.15f, 0.12f), Trousers = new(0.24f, 0.22f, 0.20f),
        Boot = new(0.42f, 0.27f, 0.18f), Strap = new(0.56f, 0.34f, 0.19f), Hat = new(0.50f, 0.34f, 0.23f), Band = new(0.24f, 0.15f, 0.11f), Glove = new(0.30f, 0.20f, 0.15f),
        Skin = new(0.86f, 0.64f, 0.50f), Hair = new(0.16f, 0.11f, 0.09f), Scarf = new(0.72f, 0.13f, 0.11f), Sack = new(0.62f, 0.44f, 0.28f),
        Steel = new(0.86f, 0.90f, 0.98f), Brass = new(0.86f, 0.64f, 0.28f), DarkBrass = new(0.52f, 0.37f, 0.17f), Buckle = new(0.72f, 0.72f, 0.70f);

    private static readonly Vector3d Up = new(0, 0, 1);

    /// <summary>The shade of one facet; the same facet always has the same one.</summary>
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
        var f = new Vector3d(foot[i].x, foot[i].y, 0.075 + lift);
        return (h, Bend(h, f, 0.31, 0.31, Local(0.09 * s, 1.2, 0.4)), f);
    }

    public void Draw()
    {
        bin.Clear();
        fire.Clear();
        double turned = heading + pose.Twist;
        var fwd = new Vector3d(Math.Cos(turned), Math.Sin(turned), 0);
        var right = new Vector3d(fwd.y, -fwd.x, 0);
        var chest = Body(0, 0, 1.03);
        var spine = (neck - chest).Normalized;

        Legs();
        // waistcoat and belt; the coat hangs from under the belt
        Loop(1, Leather, 10, right, fwd, (Body(0, 0, 0.60), 0.165, 0.145), (Body(0, 0, Belt), 0.178, 0.158), (Body(0, 0, 0.84), 0.170, 0.145), (chest, 0.205, 0.155), (neck - spine * 0.02, 0.10, 0.09));
        Skirt();
        BeltAndBags();

        var top = Lantern + Up * 0.225;
        var shoulder = chest - right * 0.19 + Up * 0.07;
        var elbow = Bend(shoulder, top, 0.31, 0.31, shoulder - right * 0.6 - Up * 0.6);
        var shoulder2 = chest + right * 0.19 + Up * 0.07;
        var hand = Hand;
        var elbow2 = Bend(shoulder2, hand, 0.33, 0.33, shoulder2 + right * 0.5 - fwd * 0.7);
        Arm(shoulder, elbow, top, 20);
        Arm(shoulder2, elbow2, hand, 30);
        DrawLantern(top);
        Sabre(hand, Along, right);

        Cape(chest, spine, fwd, right, shoulder + (elbow - shoulder) * 0.62, shoulder2 + (elbow2 - shoulder2) * 0.62);
        Head(spine, fwd, right);
        bin.Commit(bodyMesh);
        fire.Commit(fireMesh);
    }

    private const double CoatLong = 0.46, Belt = 0.68;

    /// <summary>
    /// The skirt of the coat: open in front, slit at the back. Its bell hangs behind the movement (<see cref="hem"/>), and a leg that
    /// strides out carries the cloth in front of it along.
    /// </summary>
    private void Skirt()
    {
        const int n = 16, rows = 4;
        var legs = new[] { Leg(0), Leg(1) };
        Vector2d middle = Body(0, 0, Belt).xy;
        var p = new Vector3d[rows + 1, n + 1];
        for (int k = 0; k <= rows; k++)
        {
            double t = k / (double)rows, z = Belt - CoatLong * t;
            double turn = heading + Math.IEEERemainder(hemHeading - heading, Math.PI * 2) * t;
            Vector2d f = new(Math.Cos(turn), Math.Sin(turn)), r = new(f.y, -f.x), at = middle + hem * (t * t);
            for (int i = 0; i <= n; i++)
            {
                double u = (i - n / 2) / (n / 2.0), a = u * Math.PI * (0.95 - 0.07 * t);
                var way = r * (Math.Sin(a) * 1.08) - f * (Math.Cos(a) * 0.94);
                double far = 0.176 + 0.115 * t + (i % 2 == 0 ? 0.012 * t : 0), push = 0;
                foreach (var (hip, knee, foot) in legs)
                {
                    Vector3d q = z > knee.z ? knee + (hip - knee) * Math.Clamp((z - knee.z) / Math.Max(0.05, hip.z - knee.z), 0, 1)
                                            : foot + (knee - foot) * Math.Clamp((z - foot.z) / Math.Max(0.05, knee.z - foot.z), 0, 1);
                    var d = q.xy - at;
                    double along = d.Dot(way), beside = Math.Abs(d.DotPerp(way));
                    push = Math.Max(push, (along + 0.105 - far) * Math.Clamp(1.6 - beside / 0.13, 0, 1));
                }
                push = Math.Min(push, 0.26);
                var o = at + way * (far + push);
                p[k, i] = new Vector3d(o.x, o.y, z * (1 - 0.55 * pose.Crouch) + 0.40 * push * t + (k == rows ? 0.015 * (i % 2) : 0));
            }
        }
        for (int k = 0; k < rows; k++)
            for (int i = 0; i < n; i++)
            {
                // the slit at the back: the two halves part towards the hem
                double gap = k >= 1 ? 0.18 : 0;
                Vector3d a = p[k, i], b = p[k, i + 1], c = p[k + 1, i + 1], d = p[k + 1, i];
                if (i == n / 2 - 1 && gap > 0) { c += (d - c) * gap; if (k > 1) b += (a - b) * gap; }
                if (i == n / 2 && gap > 0) { d += (c - d) * gap; if (k > 1) a += (b - a) * gap; }
                var way = (a + b) / 2 - new Vector3d(middle.x, middle.y, a.z);
                bool other = (i + k) % 2 == 0;
                Fold(a, b, other ? c : d, way, k * 40 + i * 2);
                if (other) Fold(a, c, d, way, k * 40 + i * 2 + 1); else Fold(b, c, d, way, k * 40 + i * 2 + 1);
            }

        void Fold(Vector3d a, Vector3d b, Vector3d c, Vector3d way, int i)
        {
            bin.Tri(a, b, c, way, Worn(Leather, 60, i));
            bin.Tri(a, b, c, -way, Lining);
        }
    }

    private void Legs()
    {
        for (int i = 0; i < 2; i++)
        {
            var (h, knee, f) = Leg(i);
            Tube(h, knee, 0.092, 0.072, Trousers);
            var shin = f - knee;
            // the boot: a wide cuff below the knee, a narrow ankle
            Tube(knee, knee + shin * 0.22, 0.070, 0.066, Trousers);
            Tube(knee + shin * 0.16, knee + shin * 0.40, 0.098, 0.078, Worn(Boot, 40, i), 8);
            Tube(knee + shin * 0.36, f, 0.072, 0.054, Boot, 8);
            var ahead = Local(0, 1, 0) - Local(0, 0, 0);
            Tube(f - ahead * 0.05 - Up * 0.025, f + ahead * 0.10 - Up * 0.030, 0.055, 0.052, Boot, 6);
            Tube(f + ahead * 0.09 - Up * 0.030, f + ahead * 0.18 - Up * 0.045, 0.052, 0.026, Boot, 6);
        }
    }

    private void Arm(Vector3d shoulder, Vector3d elbow, Vector3d hand, int part)
    {
        Tube(shoulder, elbow, 0.082, 0.064, Worn(Leather, part, 1), 8);
        Tube(elbow, elbow + (hand - elbow) * 0.80, 0.066, 0.052, Worn(Leather, part, 2), 8);
        // a turned-up cuff, then the glove
        Tube(elbow + (hand - elbow) * 0.60, elbow + (hand - elbow) * 0.84, 0.062, 0.076, CapeBrown, 8);
        Tube(elbow + (hand - elbow) * 0.80, hand, 0.046, 0.042, Glove, 6);
        Tube(hand - Up * 0.030, hand + Up * 0.030, 0.043, 0.036, Glove, 6);
    }

    private void BeltAndBags()
    {
        Vector3d f = Local(0, 1, 0) - Local(0, 0, 0), r = Local(1, 0, 0) - Local(0, 0, 0);
        Loop(2, Strap, 12, r, f, (Body(0, 0, Belt - 0.032), 0.190, 0.170), (Body(0, 0, Belt + 0.032), 0.192, 0.172));
        Vector3d At(double a, double far, double up) => Body(Math.Sin(a) * far * 1.1, -Math.Cos(a) * far, up);
        // four sacks of salt at the back, tied at the neck
        for (int i = 0; i < 4; i++)
        {
            double a = (i - 1.5) * 0.52;
            Vector3d t = At(a, 0.195, Belt - 0.01), m = At(a, 0.215, Belt - 0.070), b = At(a, 0.205, Belt - 0.135);
            Tube(t + (t - m) * 0.45, t, 0.034, 0.016, Worn(Sack, 50, i), 6);
            Tube(t, m, 0.018, 0.052, Worn(Sack, 51, i), 7);
            Tube(m, b, 0.052, 0.026, Worn(Sack, 52, i), 7);
        }
        // boxes at the sides, the buckle in front
        foreach (double a in new[] { 1.75, 2.35, -2.35 }) Tube(At(a, 0.205, Belt + 0.035), At(a, 0.205, Belt - 0.065), 0.045, 0.045, Worn(Strap, 53, (int)(a * 9)), 4);
        Tube(At(Math.PI, 0.150, Belt), At(Math.PI, 0.180, Belt), 0.040, 0.040, Buckle, 4);
        // the scabbard on the left
        Vector3d top = Body(-0.235, 0.05, Belt - 0.02), end = Body(-0.30, -0.40, 0.30);
        Tube(top, end, 0.026, 0.016, Boot, 6);
        Tube(top - (end - top) * 0.02, top + (end - top) * 0.05, 0.031, 0.029, Buckle, 6);
        Tube(end - (end - top) * 0.09, end + (end - top) * 0.03, 0.021, 0.004, Buckle, 6);
        // the strap across the chest
        for (int side = -1; side <= 1; side += 2)
            Tube(Body(-0.17, 0.03 * side, 1.10), Body(0.15, 0.135 * side, Belt + 0.03), 0.020, 0.020, Strap, 4);
    }

    /// <summary>The short cape over the shoulders with its raised collar. Where an arm is lifted it lies on the arm.</summary>
    private void Cape(Vector3d chest, Vector3d spine, Vector3d fwd, Vector3d right, Vector3d leftArm, Vector3d rightArm)
    {
        const int n = 14;
        var collar = neck - spine * 0.005;
        Vector3d Way(double a) => fwd * Math.Cos(a) + right * Math.Sin(a);
        double A(double i) => Math.PI * 2 * (i + 0.5) / n;
        Vector3d Hem(int i)
        {
            double a = A(i), wide = Math.Abs(Math.Sin(a));
            var p = chest + fwd * (Math.Cos(a) * 0.215) + right * (Math.Sin(a) * 0.305) - spine * (0.115 + (i % 2 == 0 ? 0.018 : 0) - 0.03 * wide);
            var arm = Math.Sin(a) > 0 ? rightArm : leftArm;
            double w = Math.Pow(wide, 3);
            return p + (arm + Way(a) * 0.075 + Up * 0.03 - p) * (w * 0.75);
        }
        Vector3d Mid(double i) => chest + spine * 0.085 + fwd * (Math.Cos(A(i)) * 0.150) + right * (Math.Sin(A(i)) * 0.235);
        Vector3d Neck(int i) => collar + fwd * (Math.Cos(A(i)) * 0.085) + right * (Math.Sin(A(i)) * 0.095);
        for (int i = 0; i < n; i++)
        {
            var o = Way(A(i + 0.5));
            Vector3d h0 = Hem(i), h1 = Hem((i + 1) % n), m = Mid(i + 0.5), m0 = Mid(i - 0.5), n0 = Neck(i), n1 = Neck((i + 1) % n);
            Both(h0, h1, m, o + Up * 0.4, Worn(CapeBrown, 3, i));
            Both(h0, m, m0, o + Up * 0.6, Worn(CapeBrown, 4, i));
            Both(m0, m, n0, o + Up, Worn(CapeBrown, 5, i));
            Both(m, n1, n0, o + Up, Worn(CapeBrown, 6, i));
            // the collar stands up, higher at the back, open in front
            double a = A(i + 0.5);
            if (Math.Cos(a) > 0.80) continue;
            double tall = 0.095 - 0.045 * Math.Max(0, Math.Cos(a));
            Vector3d Rim(int k) => collar + spine * tall + fwd * (Math.Cos(A(k)) * 0.125) + right * (Math.Sin(A(k)) * 0.140);
            Both(n0, n1, Rim(i + 1), o, Worn(Leather, 7, i));
            Both(n0, Rim(i + 1), Rim(i), o, Worn(Leather, 8, i));
        }
        Tube(collar - spine * 0.03 + fwd * 0.02, collar + spine * 0.045 + fwd * 0.02, 0.080, 0.062, Scarf, 7);

        void Both(Vector3d a, Vector3d b, Vector3d c, Vector3d o, Color col)
        {
            bin.Tri(a, b, c, o, col);
            bin.Tri(a, b, c, -o, Lining);
        }
    }

    private void Head(Vector3d spine, Vector3d fwd, Vector3d right)
    {
        var c = neck + spine * 0.125 + fwd * 0.012;
        Loop(9, Skin, 8, right, fwd, (c - spine * 0.085 + fwd * 0.018, 0.045, 0.045), (c - spine * 0.045, 0.074, 0.082), (c + spine * 0.055, 0.080, 0.088));
        // hair at the back and the sides, a nose
        Loop(10, Hair, 8, right, fwd, (c - spine * 0.060 - fwd * 0.022, 0.066, 0.070), (c + spine * 0.055 - fwd * 0.018, 0.086, 0.088));
        Vector3d nose = c + fwd * 0.105 - spine * 0.012, bridge = c + fwd * 0.076 + spine * 0.03;
        foreach (double s in new[] { 1.0, -1.0 })
        {
            bin.Tri(bridge, nose, c + fwd * 0.072 + right * (0.018 * s) - spine * 0.02, fwd + right * s, Skin);
            Tube(c + fwd * 0.076 + right * (0.030 * s) + spine * 0.012, c + fwd * 0.083 + right * (0.030 * s) + spine * 0.012, 0.010, 0.007, Hair, 5);
        }

        // the hat sits a little low over the eyes
        var tip = (spine * 1.0 + fwd * 0.06).Normalized;
        var ahead = (fwd - tip * fwd.Dot(tip)).Normalized;
        var brim = c + spine * 0.052;
        const int n = 14;
        Vector3d Edge(int i, double drop)
        {
            double a = Math.PI * 2 * i / n, side = Math.Sin(a) * Math.Sin(a);
            return brim + ahead * (Math.Cos(a) * 0.225) + right * (Math.Sin(a) * 0.205) + tip * (0.045 * side - 0.018 * (1 - side) - drop);
        }
        Vector3d In(int i) => brim + ahead * (Math.Cos(Math.PI * 2 * i / n) * 0.095) + right * (Math.Sin(Math.PI * 2 * i / n) * 0.088) + tip * 0.012;
        for (int i = 0; i < n; i++)
        {
            Vector3d e0 = Edge(i, 0), e1 = Edge(i + 1, 0), d0 = Edge(i, 0.012), d1 = Edge(i + 1, 0.012), i0 = In(i), i1 = In(i + 1), o = e0 + e1 - brim * 2;
            bin.Tri(i0, e0, e1, tip, Worn(Hat, 11, i));
            bin.Tri(i0, e1, i1, tip, Worn(Hat, 12, i));
            bin.Tri(e0, e1, d1, o, Worn(CapeBrown, 13, i));
            bin.Tri(e0, d1, d0, o, Worn(CapeBrown, 13, i));
            bin.Tri(i0 - tip * 0.012, d0, d1, -tip, Lining);
            bin.Tri(i0 - tip * 0.012, d1, i1 - tip * 0.012, -tip, Lining);
        }
        Loop(14, Band, 10, right, ahead, (brim + tip * 0.008, 0.097, 0.104), (brim + tip * 0.042, 0.095, 0.102));
        // the crown is pinched in front and has a fold along the top
        Loop(15, Hat, 10, right, ahead, (brim + tip * 0.040, 0.092, 0.099), (brim + tip * 0.110 - ahead * 0.004, 0.084, 0.094), (brim + tip * 0.150 - ahead * 0.010, 0.060, 0.078), (brim + tip * 0.128 - ahead * 0.010, 0.012, 0.050));
    }

    /// <summary>Rings of facets one after the other, each oval: half width to the side, half depth to the front.</summary>
    private void Loop(int part, Color col, int n, Vector3d right, Vector3d fwd, params (Vector3d At, double Wide, double Deep)[] rings)
    {
        Vector3d P(int k, double i)
        {
            double a = Math.PI * 2 * (i + (k % 2) * 0.5) / n;
            return rings[k].At + fwd * (Math.Cos(a) * rings[k].Deep) + right * (Math.Sin(a) * rings[k].Wide);
        }
        for (int k = 0; k + 1 < rings.Length; k++)
        {
            // facets that lie flat look along the axis, where rings lie inside each other
            var axis = rings[k + 1].At - rings[k].At;
            double shrink = Math.Max(rings[k].Wide - rings[k + 1].Wide, rings[k].Deep - rings[k + 1].Deep);
            var lie = axis.Length < 1e-9 ? Vector3d.Zero : (axis.z < 0 && shrink > 0 ? -axis.Normalized : axis.Normalized * Math.Sign(shrink)) * Math.Min(3, Math.Abs(shrink) / axis.Length);
            for (int i = 0; i < n; i++)
            {
                double j = k % 2 == 0 ? i : i + 1;
                var o = P(k, i) + P(k, i + 1) - rings[k].At * 2;
                o = o.Normalized + lie;
                bin.Tri(P(k, i), P(k, i + 1), P(k + 1, j), o, Worn(col, part * 7 + k, i));
                bin.Tri(P(k + 1, j - 1), P(k + 1, j), P(k, i), o, Worn(col, part * 7 + k, i + 40));
            }
        }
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
