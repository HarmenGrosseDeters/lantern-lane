using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>The armour of the verger: helm, shoulders, arms, hips and legs, the pole with its bell and the keys of his church.</summary>
public sealed partial class Warden3D
{
    private static readonly Color Brass = new(0.90f, 0.66f, 0.28f), BrassWorn = new(1.15f, 0.88f, 0.42f), Wood = new(0.50f, 0.36f, 0.24f), Key = new(0.62f, 0.58f, 0.50f);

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

    private static readonly Color Steel = new(0.66f, 0.70f, 0.79f), SteelDark = new(0.40f, 0.43f, 0.51f), Mail = new(0.20f, 0.21f, 0.25f),
        Cloth_ = new(0.27f, 0.36f, 0.54f), Gold = new(0.82f, 0.62f, 0.24f), Leather = new(0.28f, 0.17f, 0.10f);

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

    /// <summary>A great helm with a ridge, a visor slit with the two lights behind it, and holes to breathe through.</summary>
    private void Helm(Func<double, double, double, Vector3d> look, double blazes, double side, double mouth)
    {
        double[] z = { -0.27, -0.22, -0.08, 0.06, 0.15, 0.20, 0.245 };
        double[] r = { 0.200, 0.175, 0.190, 0.200, 0.170, 0.110, 0.012 };
        Vector3d On(int k, double turn)
        {
            double a = turn * Math.PI * 2, beak = 0.085 * Math.Pow(Math.Max(0, Math.Cos(a)), 6) * (k is 2 or 3 ? 1 : 0.3);
            return skull + look(Math.Cos(a) * (r[k] + beak), Math.Sin(a) * r[k] * 0.92, z[k]);
        }
        Skin(iron, z.Length, 16, On, k => skull + look(0, 0, z[k]), Steel);
        // the ridge from brow to nape, and the rim of the visor
        for (int i = 0; i < 8; i++)
        {
            double a = Math.PI * i / 8, b = Math.PI * (i + 1) / 8;
            Vector3d p = skull + look(0.19 * Math.Cos(a), 0, 0.07 + 0.17 * Math.Sin(a)), q = skull + look(0.19 * Math.Cos(b), 0, 0.07 + 0.17 * Math.Sin(b));
            Hunter3D.Ring(iron, p, q, 0.018, 0.018, Smooth(SteelDark), 5);
        }
        foreach (double h in new[] { -0.005, 0.085 })
            for (int i = -5; i < 5; i++)
                Hunter3D.Ring(iron, skull + look(0.215 * Math.Cos(i * 0.22), 0.20 * Math.Sin(i * 0.22), h), skull + look(0.215 * Math.Cos((i + 1) * 0.22), 0.20 * Math.Sin((i + 1) * 0.22), h), 0.013, 0.013, Smooth(Gold), 4);
        var black = new Color(0.01f, 0.02f, 0.05f);
        for (int i = -5; i < 5; i++)
        {
            double a = i * 0.2, b = (i + 1) * 0.2;
            Vector3d p = skull + look(0.228 * Math.Cos(a), 0.21 * Math.Sin(a), 0.012), q = skull + look(0.228 * Math.Cos(b), 0.21 * Math.Sin(b), 0.012);
            var up = new Vector3d(0, 0, 0.056);
            dark.Tri(p, q, q + up, p - skull, black);
            dark.Tri(p, q + up, p + up, p - skull, black);
        }
        foreach (double e in new[] { 1.0, -1.0 })
        {
            // what it expects of the hunter shows: one eye flares
            double big = side * e > 0 ? 1.8 : 1;
            var at = skull + look(0.236, 0.075 * e, 0.040);
            var light = new Color((float)Math.Min(1, 0.45 * blazes), (float)Math.Min(1, 0.90 * blazes), (float)Math.Min(1, blazes));
            var across = look(0, 0.030 * big, 0);
            var up = new Vector3d(0, 0, 0.017 * big);
            eyes.Tri(at - across, at + up, at + across, at - skull, light);
            eyes.Tri(at - across, at + across, at - up, at - skull, light);
        }
        for (int i = -2; i <= 2; i++)
        {
            double a = i * 0.17;
            Vector3d top = skull + look(0.215 * Math.Cos(a), 0.19 * Math.Sin(a), -0.07), low = top - new Vector3d(0, 0, 0.05 + 0.03 * mouth);
            Hunter3D.Ring(dark, top, low, 0.008, 0.008, mouth > 1.2 ? new Color(0.25f, 0.55f, 0.75f) : black, 4);
        }
        // the collar of iron under it
        Limb(iron, skull + look(0, 0, -0.34), skull + look(0, 0, -0.22), new[] { 0.30, 0.25, 0.215 }, SteelDark, 14);
    }

    /// <summary>Three lames over a shoulder; gone when the iron under them is cut away.</summary>
    private void Pauldron(double s, double z)
    {
        for (int lame = 0; lame < 3; lame++)
        {
            double r = 0.27 - 0.030 * lame, out_ = 0.52 + 0.09 * lame, low = z + 0.04 - 0.115 * lame;
            Vector3d On(int k, double turn)
            {
                double a = turn * Math.PI * 2, rise = k / 4.0 * Math.PI / 2;
                return At(Math.Cos(a) * Math.Cos(rise) * r + 0.02, s * out_ + Math.Sin(a) * Math.Cos(rise) * r * 0.82, low + Math.Sin(rise) * r * 0.62);
            }
            Skin(iron, 5, 14, On, k => At(0.02, s * out_, low), lame == 1 ? SteelDark : Steel);
            for (int i = 0; i < 14; i++) Hunter3D.Ring(iron, On(0, i / 14.0), On(0, (i + 1) / 14.0), 0.016, 0.016, Smooth(Gold), 4);
        }
        Ball(iron, At(0.02, s * 0.52, z + 0.04 + 0.27 * 0.62), 0.045, Smooth(Gold));
    }

    /// <summary>An arm in plate: the upper piece, a cop on the elbow, the flared fore piece and a gauntlet closed round the pole.</summary>
    private void Arm(Vector3d shoulder, Vector3d elbow, Vector3d hand, Vector3d pole)
    {
        var wrist = hand + (elbow - hand).Normalized * 0.10;
        Limb(iron, shoulder, elbow, new[] { 0.13, 0.15, 0.125, 0.10 }, Steel);
        Ball(iron, elbow, 0.135, SteelDark);
        Limb(iron, elbow, wrist, new[] { 0.10, 0.135, 0.11, 0.095, 0.155 }, Steel);
        Limb(veil, wrist, hand, new[] { 0.06, 0.05 }, new Color(1, 1, 1, 0.9f), 7);
        var across = pole.Cross(wrist - hand);
        across = across.Length < 0.05 ? Turn(0, 1, 0) : across.Normalized;
        Limb(iron, hand - pole * 0.10, hand + pole * 0.10, new[] { 0.075, 0.105, 0.105, 0.075 }, SteelDark, 8);
        for (int f = -1; f <= 2; f++) Ball(iron, hand + pole * (0.045 * f - 0.022) - across * 0.085, 0.035, Steel);
    }

    /// <summary>Thigh, knee, shin and a long pointed shoe, on the feet of <see cref="KusterMotion"/>.</summary>
    private void Leg(int i)
    {
        Vector3d hip = motion.Hip(i), knee = motion.Knee(i), foot = motion.Foot(i);
        double toe = motion.Gait[i].Heading;
        var ahead = new Vector3d(Math.Cos(toe), Math.Sin(toe), 0);
        Limb(iron, hip, knee, new[] { 0.19, 0.19, 0.15, 0.12 }, Steel);
        Ball(iron, knee + ahead * 0.035, 0.145, SteelDark);
        Limb(iron, knee, foot, new[] { 0.12, 0.165, 0.14, 0.10, 0.125 }, Steel);
        var heel = foot - ahead * 0.10 - new Vector3d(0, 0, 0.035);
        Limb(iron, heel, foot + ahead * 0.14 - new Vector3d(0, 0, 0.040), new[] { 0.075, 0.115, 0.10 }, SteelDark, 8);
        Limb(iron, foot + ahead * 0.14 - new Vector3d(0, 0, 0.045), foot + ahead * 0.36 - new Vector3d(0, 0, 0.075), new[] { 0.095, 0.055, 0.012 }, Steel, 8);
    }

    /// <summary>What hangs round the hips under the iron: mail, four plates, a belt and the two ends of the tabard with their cross.</summary>
    private void Hips(double up, double front)
    {
        // the belly under the great plate: two lames and mail, open above so that a cut lets the light out
        Limb(iron, At(0, 0, 1.22 + up), At(0, 0, 1.52 + up), new[] { 0.31, 0.34, 0.33, 0.39 }, SteelDark, 16);
        var mid = At(0, 0, 0);
        Vector3d Round(double a, double r, double z) => mid + Turn(Math.Cos(a) * r, Math.Sin(a) * r * 1.08, 0) + new Vector3d(0, 0, z);
        double[] z = { 0.98, 1.11, 1.28 }, wide = { 0.36, 0.35, 0.30 };
        Skin(iron, 3, 20, (k, t) => Round(t * Math.PI * 2, wide[k], z[k] + up + (k == 0 ? 0.035 * Math.Abs(Math.Sin(t * Math.PI * 22)) : 0)), k => Round(0, 0, z[k] + up), Mail);
        for (int i = 0; i < 24; i++) Hunter3D.Ring(iron, Round(i * Math.PI / 12, 0.385, 1.16 + up), Round((i + 1) * Math.PI / 12, 0.385, 1.16 + up), 0.045, 0.045, Smooth(Leather), 5);
        Ball(iron, Round(0, 0.44, 1.16 + up), 0.070, Smooth(Gold));
        foreach (double a in new[] { 1.1, -1.1, 2.2, -2.2 })
        {
            var lift = new Vector3d(swing.x, swing.y, 0) * 0.5;
            Vector3d p = Round(a - 0.42, 0.42, 1.16 + up), q = Round(a + 0.42, 0.42, 1.16 + up);
            Vector3d r = Round(a + 0.30, 0.50, 0.99 + up) + lift, t = Round(a - 0.30, 0.50, 0.99 + up) + lift, tip = Round(a, 0.52, 0.91 + up) + lift;
            var o = Round(a, 1, 0) - mid;
            iron.Tri(p, q, r, o, Steel);
            iron.Tri(p, r, t, o, Steel);
            iron.Tri(t, r, tip, o, SteelDark);
            Hunter3D.Ring(iron, t, tip, 0.014, 0.014, Smooth(Gold), 4);
            Hunter3D.Ring(iron, tip, r, 0.014, 0.014, Smooth(Gold), 4);
        }
        foreach (double way in new[] { 1.0, -1.0 })
        {
            var o = Turn(way, 0, 0);
            var trail = new Vector3d(swing.x, swing.y, 0);
            // in front it hangs from the lower edge of the breast as far as that still is, behind from the belt
            Vector3d On(double left, double t) => At(way > 0 ? front - 0.03 - 0.16 * t : -(0.44 + 0.08 * t), left * 0.9 * (1 - 0.12 * t),
                (way > 0 ? WardenPlate.Height(new Vector2d(front, 0)) - 0.02 - (WardenPlate.Height(new Vector2d(front, 0)) - 0.76) * t : 1.30 - 0.52 * t) + up) + trail * (1.6 * t * t)
                + o * (0.015 * Math.Sin(left * 40 + clock * 2) * t);
            var cloth = Smooth(Cloth_);
            const int rows = 6;
            for (int k = 0; k < rows; k++)
            {
                double t0 = k / (double)rows, t1 = (k + 1) / (double)rows;
                foreach (var (l, rr) in new[] { (-0.20, -0.07), (-0.07, 0.07), (0.07, 0.20) })
                {
                    // the cross: the middle strip all the way down, and a bar across
                    var c = way > 0 && (l == -0.07 && k < rows - 1 || k == 1) ? Smooth(Gold) : cloth;
                    double low0 = k == rows - 1 && l != -0.07 ? -0.45 / rows : 0;
                    iron.Tri(On(l, t0), On(rr, t0), On(rr, t1 + low0), o, c);
                    iron.Tri(On(l, t0), On(rr, t1 + low0), On(l, t1 + low0), o, c);
                    iron.Tri(On(l, t0), On(rr, t1 + low0), On(rr, t0), -1 * o, cloth);
                    iron.Tri(On(l, t0), On(l, t1 + low0), On(rr, t1 + low0), -1 * o, cloth);
                }
            }
        }
    }

    /// <summary>What is left of him inside the iron: a pale body that shows wherever the armour is open.</summary>
    private void Within(double up, float solid)
    {
        double[] z = { 0.90, 1.15, 1.40, 1.62, 1.80 }, r = { 0.22, 0.27, 0.34, 0.30, 0.14 };
        Skin(veil, z.Length, 16, (k, t) => At(Math.Cos(t * Math.PI * 2) * r[k], Math.Sin(t * Math.PI * 2) * r[k] * 1.15, z[k] + up + 0.015 * Math.Sin(clock * 3 + t * 19 + k)),
            k => At(0, 0, z[k] + up), new Color(1, 1, 1, solid));
    }

    /// <summary>A heavy pole shod with iron, and at its end a brass bell that smokes: with it he puts out the lamps.</summary>
    private void Pole(Vector3d butt, Vector3d end, Vector3d d)
    {
        double length = (end - butt).Length;
        const int parts = 7;
        Vector3d On(int i) => butt + d * (length * i / parts);
        for (int i = 0; i < parts; i++)
            Hunter3D.Ring(iron, On(i), On(i + 1), 0.048, 0.048, Smooth(Leather * (float)(0.9 + 0.2 * (i % 2))), 8);
        Hunter3D.Ring(iron, butt - d * 0.10, butt + d * 0.05, 0.010, 0.070, Smooth(SteelDark), 8);
        foreach (double k in new[] { 0.42, 0.30, 0.19 }) Hunter3D.Ring(iron, end - d * k, end - d * (k - 0.035), 0.068, 0.068, Smooth(Gold), 10);
        double[] along = { -0.19, -0.15, -0.09, 0.02, 0.13, 0.20, 0.25, 0.285 }, wide = { 0.055, 0.125, 0.165, 0.175, 0.195, 0.235, 0.275, 0.270 };
        var u = d.Cross(Math.Abs(d.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1)).Normalized;
        var v = d.Cross(u);
        Vector3d Round(int k, double t) => end + d * along[k] + (u * Math.Cos(t * Math.PI * 2) + v * Math.Sin(t * Math.PI * 2)) * wide[k];
        Skin(iron, along.Length, 16, Round, k => end + d * along[k], Smooth(Brass));
        foreach (int k in new[] { 2, 4, 6 })
            for (int i = 0; i < 16; i++) Hunter3D.Ring(iron, Round(k, i / 16.0), Round(k, (i + 1) / 16.0), 0.020, 0.020, Smooth(BrassWorn), 4);
        // the soot of a thousand candles in its mouth, and the clapper
        for (int i = 0; i < 16; i++) dark.Tri(end + d * 0.20, Round(7, i / 16.0), Round(7, (i + 1) / 16.0), d, new Color(0.03f, 0.02f, 0.02f));
        Ball(iron, end + d * 0.30, 0.055, Smooth(SteelDark));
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

    /// <summary>The keys hang from the edge of the bell on the left; without that edge they are gone.</summary>
    private void Keys(double z)
    {
        var hook = At(0.42, 0.60, z);
        var down = (new Vector3d(0, 0, -1) + swing).Normalized;
        var across = Turn(-0.8, 0.6, 0);
        across = (across - down * across.Dot(down)).Normalized;
        var c = hook + down * 0.075;
        const int n = 12;
        Vector3d On(int i) => c + (down * Math.Cos(i * Math.PI * 2 / n) + across * Math.Sin(i * Math.PI * 2 / n)) * 0.070;
        for (int i = 0; i < n; i++) Hunter3D.Ring(iron, On(i), On(i + 1), 0.007, 0.007, Key, 5);
        for (int k = -1; k <= 1; k++)
        {
            var d = (down + across * (0.34 * k)).Normalized;
            var flat = (across - d * across.Dot(d)).Normalized;
            Vector3d top = c + d * 0.068, tail = top + d * (0.17 + 0.02 * k);
            Hunter3D.Ring(iron, top, top + d * 0.045, 0.020, 0.024, k == 0 ? BrassWorn : Key, 6);
            Hunter3D.Ring(iron, top + d * 0.045, tail, 0.008, 0.008, k == 0 ? BrassWorn : Key, 5);
            Hunter3D.Ring(iron, tail - d * 0.012 + flat * 0.004, tail - d * 0.012 + flat * 0.045, 0.013, 0.013, k == 0 ? BrassWorn : Key, 4);
        }
    }
}
