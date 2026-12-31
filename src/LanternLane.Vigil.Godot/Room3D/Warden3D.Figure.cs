using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The armour of the verger after docs/vigil/turnarounds/kuester.jpg: a hood over an empty face, dark iron with brass edges, a skirt of iron
/// panels in the shape of a bell, the snuffer pole and the keys of his church.
/// </summary>
public sealed partial class Warden3D
{
    private static readonly Color Brass = new(0.90f, 0.66f, 0.28f), BrassWorn = new(1.15f, 0.88f, 0.42f), Wood = new(0.50f, 0.36f, 0.24f);

    /// <summary>A skin of rings. <paramref name="on"/> gives the point of ring k at the turn a (0 to 1).</summary>
    private static void Skin(MeshBin bin, int rings, int sides, Func<int, double, Vector3d> on, Func<int, Vector3d> middle, Color col)
    {
        for (int k = 0; k < rings - 1; k++)
            for (int i = 0; i < sides; i++)
            {
                double a = i / (double)sides, b = (i + 1) / (double)sides;
                Vector3d p = on(k, a), q = on(k, b), r = on(k + 1, b), s = on(k + 1, a);
                var o = (p + q + r + s) / 4 - (middle(k) + middle(k + 1)) / 2;
                bin.Tri(p, q, r, o, col);
                bin.Tri(p, r, s, o, col);
            }
    }

    private static readonly Color Steel = new(0.57f, 0.59f, 0.66f), SteelDark = new(0.42f, 0.44f, 0.51f), Gold = new(0.80f, 0.62f, 0.28f),
        Leather = new(0.34f, 0.21f, 0.13f), Cowl = new(0.36f, 0.39f, 0.46f);

    // alpha 1: hammered sheet, 0: smooth (see iron.gdshader)
    private static Color Smooth(Color c) => new(c.R, c.G, c.B, 0);

    /// <summary>A round piece from a to b that is wider or narrower along the way, with a shade of its own on every side.</summary>
    private static void Limb(MeshBin bin, Vector3d a, Vector3d b, double[] wide, Color col, int sides = 10)
    {
        var d = (b - a).Normalized;
        var u = d.Cross(Math.Abs(d.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1)).Normalized;
        var v = d.Cross(u);
        Vector3d Mid(int k) => a + (b - a) * (k / (wide.Length - 1.0));
        Skin(bin, wide.Length, sides, (k, t) => Mid(k) + (u * Math.Cos(t * Math.PI * 2) + v * Math.Sin(t * Math.PI * 2)) * wide[k], Mid, col);
    }

    private static void Ball(MeshBin bin, Vector3d c, double r, Color col)
    {
        const int rings = 6;
        Skin(bin, rings, 10, (k, t) =>
        {
            double a = Math.PI * k / (rings - 1.0), turn = t * Math.PI * 2;
            return c + new Vector3d(Math.Sin(a) * Math.Cos(turn), Math.Sin(a) * Math.Sin(turn), -Math.Cos(a)) * r;
        }, _ => c, col);
    }

    /// <summary>A pointed hood with nothing in it but a pale light, and the riveted gorget under it.</summary>
    private void Hooded(Func<double, double, double, Vector3d> look, double blazes, double side, double mouth)
    {
        // rings from the chin to the peak, which leans back; each is open towards the front as far as the face
        double[] z = { -0.24, -0.14, -0.02, 0.09, 0.18, 0.25, 0.30, 0.36 };
        double[] r = { 0.215, 0.230, 0.235, 0.225, 0.195, 0.140, 0.075, 0.004 };
        double[] back = { 0.01, 0.01, 0.01, 0.015, 0.03, 0.05, 0.085, 0.14 };
        double[] open = { 0.85, 0.95, 0.95, 0.85, 0.55, 0, 0, 0 };
        const int sides = 16;
        Vector3d On(int k, double turn)
        {
            double a = open[k] + turn * (Math.PI * 2 - 2 * open[k]);
            return skull + look(Math.Cos(a) * r[k] - back[k], Math.Sin(a) * r[k] * 0.95, z[k]);
        }
        Skin(iron, z.Length, sides, On, k => skull + look(-back[k], 0, z[k]), Smooth(Cowl));
        // the edge of the cloth round the face
        for (int k = 0; k < 4; k++)
            foreach (double t in new[] { 0.0, 1.0 }) Hunter3D.Ring(iron, On(k, t), On(k + 1, t), 0.016, 0.016, Smooth(Cowl * 1.25f), 5);
        Hunter3D.Ring(iron, On(4, 0), On(4, 1), 0.016, 0.016, Smooth(Cowl * 1.25f), 5);
        // the hollow inside, dark above and blue at the chin
        var black = new Color(0.008f, 0.012f, 0.025f);
        // the light wells up in it when he winds up and strikes
        var blue = mouth > 1.2 ? new Color(0.28f, 0.70f, 0.85f) : new Color(0.07f, 0.24f, 0.30f);
        for (int i = 0; i < 10; i++)
        {
            double a = -1.2 + 0.24 * i, b = a + 0.24;
            Vector3d p = skull + look(0.13 * Math.Cos(a), 0.19 * Math.Sin(a), -0.17), q = skull + look(0.13 * Math.Cos(b), 0.19 * Math.Sin(b), -0.17);
            Vector3d u = skull + look(0.11 * Math.Cos(a), 0.18 * Math.Sin(a), 0.17), w = skull + look(0.11 * Math.Cos(b), 0.18 * Math.Sin(b), 0.17);
            var out_ = look(1, 0, 0);
            dark.Tri(p, q, w, out_, blue, blue, black);
            dark.Tri(p, w, u, out_, blue, black, black);
        }
        foreach (double e in new[] { 1.0, -1.0 })
        {
            // two faint points; what it expects of the hunter shows: one flares
            double big = side * e > 0 ? 1.9 : 1;
            var at = skull + look(0.150, 0.062 * e, 0.010);
            var light = new Color((float)Math.Min(1, 0.30 * blazes), (float)Math.Min(1, 0.70 * blazes), (float)Math.Min(1, 0.80 * blazes));
            var across = look(0, 0.019 * big, 0);
            var up = new Vector3d(0, 0, 0.012 * big);
            eyes.Tri(at - across, at + up, at + across, at - skull, light);
            eyes.Tri(at - across, at + across, at - up, at - skull, light);
        }
        // the gorget: a chin plate and a collar edged with brass that comes to a point on the breast
        Limb(iron, skull + look(0, 0, -0.34), skull + look(0.02, 0, -0.17), new[] { 0.29, 0.215, 0.185 }, Steel, 14);
        Vector3d Edge(int i)
        {
            double a = i * Math.PI / 8, point = 0.09 * Math.Pow(Math.Max(0, Math.Cos(a)), 4);
            return skull + look(0.30 * Math.Cos(a), 0.30 * Math.Sin(a), -0.35 - point);
        }
        for (int i = 0; i < 16; i++)
        {
            Hunter3D.Ring(iron, Edge(i), Edge(i + 1), 0.026, 0.026, Smooth(Gold), 5);
            iron.Tri(Edge(i), Edge(i + 1), skull + look(0, 0, -0.27), new Vector3d(0, 0, 1), Steel);
        }
    }

    /// <summary>Three lames over a shoulder; gone when the iron under them is cut away.</summary>
    private void Pauldron(double s, double z)
    {
        for (int lame = 0; lame < 3; lame++)
        {
            double r = 0.26 - 0.030 * lame, out_ = 0.52 + 0.08 * lame, low = z + 0.04 - 0.105 * lame;
            Vector3d On(int k, double turn)
            {
                double a = turn * Math.PI * 2, rise = k / 4.0 * Math.PI / 2;
                return At(Math.Cos(a) * Math.Cos(rise) * r + 0.02, s * out_ + Math.Sin(a) * Math.Cos(rise) * r * 0.82, low + Math.Sin(rise) * r * 0.62);
            }
            Skin(iron, 5, 14, On, k => At(0.02, s * out_, low), lame == 1 ? SteelDark : Steel);
            // one brass edge, on the great plate of the shoulder
            for (int i = 0; lame == 0 && i < 14; i++) Hunter3D.Ring(iron, On(0, i / 14.0), On(0, (i + 1) / 14.0), 0.028, 0.028, Smooth(Gold), 4);
        }
        Ball(iron, At(0.02, s * 0.52, z + 0.04 + 0.27 * 0.62), 0.045, Smooth(Gold));
    }

    /// <summary>An arm in plate: the upper piece, a cop on the elbow, the flared fore piece and a gauntlet closed round the pole.</summary>
    private void Arm(Vector3d shoulder, Vector3d elbow, Vector3d hand, Vector3d pole)
    {
        var wrist = hand + (elbow - hand).Normalized * 0.10;
        Limb(iron, shoulder, elbow, new[] { 0.13, 0.15, 0.125, 0.10 }, Steel);
        foreach (double k in new[] { 0.45, 0.68 })
            Limb(iron, shoulder + (elbow - shoulder) * k, shoulder + (elbow - shoulder) * (k + 0.20), new[] { 0.150, 0.165 }, SteelDark);
        Ball(iron, elbow, 0.135, SteelDark);
        Limb(iron, elbow, wrist, new[] { 0.10, 0.135, 0.11, 0.095, 0.155 }, Steel);
        var fore = (wrist - elbow).Normalized;
        Hunter3D.Ring(iron, wrist - fore * 0.045, wrist + fore * 0.005, 0.162, 0.168, Smooth(Gold), 10);
        Limb(veil, wrist, hand, new[] { 0.06, 0.05 }, new Color(1, 1, 1, 0.9f), 7);
        var across = pole.Cross(wrist - hand);
        across = across.Length < 0.05 ? Turn(0, 1, 0) : across.Normalized;
        Limb(iron, hand - pole * 0.10, hand + pole * 0.10, new[] { 0.075, 0.105, 0.105, 0.075 }, SteelDark, 8);
        for (int f = -1; f <= 2; f++) Ball(iron, hand + pole * (0.045 * f - 0.022) - across * 0.085, 0.035, Steel);
    }

    /// <summary>Thigh, knee, shin and a heavy round boot, on the feet of <see cref="KusterMotion"/>.</summary>
    private void Leg(int i)
    {
        Vector3d hip = motion.Hip(i), knee = motion.Knee(i), foot = motion.Foot(i);
        double toe = motion.Gait[i].Heading;
        var ahead = new Vector3d(Math.Cos(toe), Math.Sin(toe), 0);
        Limb(iron, hip, knee, new[] { 0.14, 0.13, 0.11, 0.10 }, SteelDark);
        Ball(iron, knee + ahead * 0.02, 0.115, SteelDark);
        Limb(iron, knee, foot, new[] { 0.11, 0.13, 0.12, 0.11, 0.13 }, Steel);
        var heel = foot - ahead * 0.11 - new Vector3d(0, 0, 0.035);
        Limb(iron, heel, foot + ahead * 0.12 - new Vector3d(0, 0, 0.030), new[] { 0.09, 0.140, 0.125 }, SteelDark, 10);
        Limb(iron, foot + ahead * 0.12 - new Vector3d(0, 0, 0.040), foot + ahead * 0.27 - new Vector3d(0, 0, 0.060), new[] { 0.120, 0.100, 0.040 }, Steel, 10);
    }

    /// <summary>
    /// Below the great plate: the belly, the belt with its square buckle, and the skirt, eight panels of riveted iron in the shape of a
    /// bell, open in front, bound by two brass hoops.
    /// </summary>
    private void Skirt(double up)
    {
        // open above, so that a cut in the plate lets the light out
        Limb(iron, At(0, 0, 1.20 + up), At(0, 0, 1.54 + up), new[] { 0.33, 0.33, 0.33, 0.40 }, Steel, 16);
        var mid = At(0, 0, 0);
        var trail = new Vector3d(swing.x, swing.y, 0);
        double top = 1.18 + up, low = Math.Max(0.14, 0.42 + up);
        // t from the belt down to the rim, a round from the front
        // it hangs from the hips and goes where the feet are, so that they stay under it
        Vector3d hips = (motion.Hip(0) + motion.Hip(1)) * 0.5, feet = (motion.Foot(0) + motion.Foot(1)) * 0.5;
        double spread = Math.Max((motion.Foot(0) - feet).xy.Length, (motion.Foot(1) - feet).xy.Length);
        double hem = Math.Clamp(spread + 0.34, 0.62, 0.82);
        Vector3d On(double a, double t)
        {
            var under = new Vector3d(hips.x + (feet.x - hips.x) * t, hips.y + (feet.y - hips.y) * t, 0);
            double wide = 0.35 + (hem - 0.35) * Math.Pow(t, 0.7) + 0.012 * Math.Sin(a * 3 + clock * 2.3) * t;
            var p = under + Turn(Math.Cos(a) * wide, Math.Sin(a) * wide * 1.08, 0) + trail * (1.3 * t * t);
            return new Vector3d(p.x, p.y, top + (low - top) * t);
        }
        double[] rows = { 0, 0.3, 0.56, 0.66, 0.92, 1 };
        const int panels = 8, parts = 3;
        for (int n = 0; n < panels; n++)
            for (int m = 0; m < parts; m++)
            {
                double a = (n + m / (double)parts) * Math.PI * 2 / panels, b = a + Math.PI * 2 / panels / parts;
                for (int k = 0; k + 1 < rows.Length; k++)
                {
                    // the slit in front widens downwards
                    double gap = 0.05 + 0.15 * rows[k], gap1 = 0.05 + 0.15 * rows[k + 1];
                    double From(double x, double g) => Math.Clamp(x, g, Math.PI * 2 - g);
                    Vector3d p = On(From(a, gap), rows[k]), q = On(From(b, gap), rows[k]), r = On(From(b, gap1), rows[k + 1]), v = On(From(a, gap1), rows[k + 1]);
                    bool hoop = k is 2 or 4;
                    var c = hoop ? Smooth(Gold) : n % 2 == 0 ? Steel : SteelDark * 1.12f;
                    var o = (p + r) / 2 - hips;
                    o = new Vector3d(o.x, o.y, 0.3);
                    iron.Tri(p, q, r, o, c);
                    iron.Tri(p, r, v, o, c);
                    iron.Tri(p, q, r, -1 * o, SteelDark * 0.6f);
                    iron.Tri(p, r, v, -1 * o, SteelDark * 0.6f);
                }
            }
        foreach (double a in new[] { 0.07, -0.07 })
            for (int k = 0; k + 1 < rows.Length; k++)
                Hunter3D.Ring(iron, On(a * (0.7 + 2 * rows[k]), rows[k]), On(a * (0.7 + 2 * rows[k + 1]), rows[k + 1]), 0.028, 0.028, Smooth(Gold), 5);
        // seam straps with their rivets, and the rolled rim
        for (int n = 1; n < panels; n++)
        {
            double a = n * Math.PI * 2 / panels;
            for (int k = 0; k + 1 < rows.Length; k++) Hunter3D.Ring(iron, On(a, rows[k]), On(a, rows[k + 1]), 0.016, 0.016, Smooth(SteelDark), 4);
            foreach (double t in new[] { 0.15, 0.43, 0.61, 0.79, 0.96 }) Ball(iron, On(a, t) + Turn(Math.Cos(a), Math.Sin(a), 0) * 0.018, 0.022, Smooth(t is 0.61 or 0.96 ? Gold : Steel));
        }
        for (int i = 0; i < 28; i++)
        {
            double a = 0.20 + i * (Math.PI * 2 - 0.40) / 28, b = 0.20 + (i + 1) * (Math.PI * 2 - 0.40) / 28;
            Hunter3D.Ring(iron, On(a, 1), On(b, 1), 0.030, 0.030, Smooth(Gold), 6);
        }
        Vector3d Round(double a, double r, double z) => mid + Turn(Math.Cos(a) * r, Math.Sin(a) * r * 1.08, 0) + new Vector3d(0, 0, z);
        for (int i = 0; i < 24; i++) Hunter3D.Ring(iron, Round(i * Math.PI / 12, 0.37, 1.18 + up), Round((i + 1) * Math.PI / 12, 0.37, 1.18 + up), 0.055, 0.055, Smooth(Leather), 6);
        Vector3d At_(double left, double z) => At(0.43, left, z + up);
        foreach (var (l0, z0, l1, z1) in new[] { (-0.075, 1.245, 0.075, 1.245), (-0.075, 1.115, 0.075, 1.115), (-0.075, 1.115, -0.075, 1.245), (0.075, 1.115, 0.075, 1.245), (0.0, 1.18, 0.075, 1.18) })
            Hunter3D.Ring(iron, At_(l0, z0), At_(l1, z1), 0.018, 0.018, Smooth(Gold), 5);
    }

    /// <summary>What is left of him inside the iron: a pale body that shows wherever the armour is open.</summary>
    private void Within(double up, float solid)
    {
        double[] z = { 0.90, 1.15, 1.40, 1.62, 1.80 }, r = { 0.22, 0.27, 0.34, 0.30, 0.14 };
        Skin(veil, z.Length, 16, (k, t) => At(Math.Cos(t * Math.PI * 2) * r[k], Math.Sin(t * Math.PI * 2) * r[k] * 1.15, z[k] + up + 0.015 * Math.Sin(clock * 3 + t * 19 + k)),
            k => At(0, 0, z[k] + up), new Color(1, 1, 1, solid));
    }

    /// <summary>A pole of dark wood bound with iron, three brass collars, and the snuffer: a hollow bell of brass that still smokes.</summary>
    private void Pole(Vector3d butt, Vector3d end, Vector3d d)
    {
        double length = (end - butt).Length;
        if (broken)
        {
            Hunter3D.Ring(iron, butt - d * 0.09, butt + d * 0.04, 0.038, 0.062, Smooth(Gold), 10);
            Shaft(butt, end, d, 0.28 * WholeLength < length - 0.1 ? 0.28 * WholeLength : -1);
            Splinters(end, d);
            return;
        }
        Hunter3D.Ring(iron, butt, end - d * 0.12, 0.042, 0.042, Smooth(Leather * 0.8f), 8);
        Hunter3D.Ring(iron, butt - d * 0.09, butt + d * 0.04, 0.038, 0.062, Smooth(Gold), 10);
        foreach (double k in new[] { 0.28, 0.62 }) Hunter3D.Ring(iron, butt + d * (length * k), butt + d * (length * k + 0.07), 0.052, 0.052, Smooth(SteelDark), 8);
        foreach (double k in new[] { 0.36, 0.27, 0.17 }) Hunter3D.Ring(iron, end - d * k, end - d * (k - 0.035), 0.066, 0.066, Smooth(Gold), 10);
        double[] along = { -0.15, -0.10, -0.06, 0.02, 0.12, 0.20, 0.26, 0.285 }, wide = { 0.052, 0.095, 0.100, 0.108, 0.128, 0.165, 0.225, 0.232 };
        var u = d.Cross(Math.Abs(d.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1)).Normalized;
        var v = d.Cross(u);
        Vector3d Round(int k, double t) => end + d * along[k] + (u * Math.Cos(t * Math.PI * 2) + v * Math.Sin(t * Math.PI * 2)) * wide[k];
        Skin(iron, along.Length, 16, Round, k => end + d * along[k], Smooth(Brass * 0.82f));
        foreach (int k in new[] { 1, 7 })
            for (int i = 0; i < 16; i++) Hunter3D.Ring(iron, Round(k, i / 16.0), Round(k, (i + 1) / 16.0), 0.018, 0.018, Smooth(BrassWorn * 0.85f), 5);
        // the soot of a thousand candles deep in its mouth
        for (int i = 0; i < 16; i++) dark.Tri(end + d * 0.12, Round(7, i / 16.0), Round(7, (i + 1) / 16.0), d, new Color(0.03f, 0.02f, 0.02f));
    }

    /// <summary>From the foot to the bell, for a pole that nobody has cut.</summary>
    private const double WholeLength = 2.5;

    private void Shaft(Vector3d a, Vector3d b, Vector3d d, double band)
    {
        Hunter3D.Ring(iron, a, b, 0.042, 0.042, Smooth(Leather * 0.8f), 8);
        if (band > 0) Hunter3D.Ring(iron, a + d * band, a + d * (band + 0.07), 0.052, 0.052, Smooth(SteelDark), 8);
    }

    /// <summary>The slanting face of the cut and the light wood under the dark bark.</summary>
    private void Splinters(Vector3d end, Vector3d d)
    {
        var u = d.Cross(Math.Abs(d.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1)).Normalized;
        var v = d.Cross(u);
        Vector3d Edge(int i) => end + (u * Math.Cos(i * Math.PI / 4) + v * Math.Sin(i * Math.PI / 4)) * 0.043 + d * (0.05 + 0.055 * Math.Cos(i * Math.PI / 4));
        var wood = Smooth(new Color(0.78f, 0.60f, 0.36f));
        for (int i = 0; i < 8; i++)
        {
            Vector3d a = Edge(i), b = Edge(i + 1);
            iron.Tri(end + d * 0.05, a, b, d, wood);
            var outward = (a + b) * 0.5 - end;
            Vector3d a0 = a - d * d.Dot(a - end), b0 = b - d * d.Dot(b - end);
            iron.Tri(a0, a, b, outward, wood);
            iron.Tri(a0, b, b0, outward, wood);
        }
    }

    /// <summary>The cut end with the bell in it: it hangs in the pillar, and lies on the floor once that has fallen.</summary>
    private void Rest((PoleRest Pole, bool Holds) r)
    {
        double high = r.Holds ? 1.0 : 0.10;
        Vector3d a = new(r.Pole.Cut.x, r.Pole.Cut.y, r.Holds ? high - 0.14 : high), b = new(r.Pole.In.x, r.Pole.In.y, high);
        var d = (b - a).Normalized;
        double length = (b - a).Length;
        Shaft(a, b, d, -1);
        Splinters(a, -1 * d);
        if (length > 0.45) foreach (double k in new[] { 0.36, 0.27, 0.17 }) Hunter3D.Ring(iron, b - d * k, b - d * (k - 0.035), 0.066, 0.066, Smooth(Gold), 10);
    }

    /// <summary>Puffs that rise from the bell.</summary>
    private void Smoke(float solid)
    {
        for (int i = 0; i < 7; i++)
        {
            double t = (clock * 0.55 + i / 7.0) % 1;
            var at = tip + new Vector3d(0.10 * Math.Sin(clock * 2 + i * 2.4) * t - vel.x * 0.25 * t, 0.10 * Math.Cos(clock * 1.7 + i) * t - vel.y * 0.25 * t, 0.05 + 0.85 * t);
            Ball(veil, at, 0.05 + 0.10 * t, new Color(0.75f, 0.75f, 0.75f, (float)(0.30 * (1 - t)) * solid));
        }
    }

    private Vector3d swing;

    /// <summary>An iron ring with three church keys at the left hip; without the edge of the plate there they are gone.</summary>
    private void Keys(double up)
    {
        var hook = At(0.20, 0.45, 1.14 + up);
        var down = (new Vector3d(0, 0, -1) + swing).Normalized;
        var across = Turn(1, 0, 0);
        across = (across - down * across.Dot(down)).Normalized;
        var c = hook + down * 0.085;
        const int n = 12;
        Vector3d On(int i) => c + (down * Math.Cos(i * Math.PI * 2 / n) + across * Math.Sin(i * Math.PI * 2 / n)) * 0.085;
        for (int i = 0; i < n; i++) Hunter3D.Ring(iron, On(i), On(i + 1), 0.012, 0.012, Smooth(SteelDark), 5);
        for (int k = -1; k <= 1; k++)
        {
            var d = (down + across * (0.34 * k)).Normalized;
            var flat = (across - d * across.Dot(d)).Normalized;
            Vector3d top = c + d * 0.083, tail = top + d * (0.24 + 0.02 * k);
            Hunter3D.Ring(iron, top, top + d * 0.045, 0.028, 0.032, k == 0 ? BrassWorn : Gold, 6);
            Hunter3D.Ring(iron, top + d * 0.045, tail, 0.014, 0.014, k == 0 ? BrassWorn : Gold, 5);
            Hunter3D.Ring(iron, tail - d * 0.012 + flat * 0.004, tail - d * 0.012 + flat * 0.045, 0.018, 0.018, k == 0 ? BrassWorn : Gold, 4);
        }
    }
}
