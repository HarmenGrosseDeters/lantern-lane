using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// One of the verger's helpers: the pale body under a sheet, a shallow plate of dull iron (the same pattern to cut) and an old pole with a
/// snuffer. No helm, tabard or bell, so that nobody takes it for the verger himself.
/// </summary>
public sealed partial class Warden3D
{
    /// <summary>A helper wears its plate this much lower than the verger does.</summary>
    private const double Stoop = 0.38;

    private const double Collar = 0.34;

    private Cloth? skirt;
    private readonly List<Cloth.Ball> body = new();

    private void Sew()
    {
        var pts = new List<Vector2d>();
        var rng = new Random(11);
        const int n = 40;
        for (int i = 0; i < n; i++)
        {
            double a = Math.PI * 2 * i / n, r = 1.50 + (i % 2 == 0 ? 0.10 : -0.18) * (0.5 + rng.NextDouble());
            pts.Add(new Vector2d(Math.Cos(a), Math.Sin(a)) * r);
        }
        skirt = new Cloth(Poly(pts.ToArray()), 0.010, p => Under(p) + new Vector3d(0, 0, -0.5 * Math.Max(0, p.Length - Collar)), p => p.Length < Collar) { Gravity = 6, Drag = 2.6, Floor = 0.10, Rounds = 8 };
    }

    /// <summary>The sheet starts under the shoulders of the plate.</summary>
    private Vector3d Under(Vector2d p)
    {
        double r = p.Length, k = r > 1e-9 ? Math.Min(r, 0.9) / r : 0;
        return At(p.x * k, p.y * k, 1.26 + pose.Rise - r * 0.55);
    }

    private void Flutter(double dt)
    {
        body.Clear();
        body.Add(new(At(0, 0, 0.78 + pose.Rise * 0.5), 0.52));
        body.Add(new(At(-0.05, 0, 0.40), 0.50));
        skirt!.Step(dt, Under, body, p => new Vector3d(Math.Sin(clock * 1.6 + p.z * 4) * 0.7 - vel.x * 0.6, Math.Cos(clock * 1.4 + p.z * 4) * 0.7 - vel.y * 0.6, 0));
    }

    private void DrawHelper(DuelGhost g, float solid)
    {
        skirt!.Draw(veil, p => new Color(1, 1, 1, (float)Math.Clamp((1.72 - p.Length) / 0.6, 0, 1) * solid));
        var look = GhostFace.Frame(heading, 0.25 + pose.LeanForward * 0.4);
        Hood(look, new Color(1, 1, 1, solid));
        double side = g.Expects switch { Habit.DodgeLeft => 1, Habit.DodgeRight => -1, _ => 0 };
        GhostFace.Draw(dark, eyes, skull, 1.12, look, g.Mood == GhostMood.Stunned ? GhostFace.Pained : g.Expects != Habit.None ? GhostFace.Knowing : GhostFace.Calm, side, pose.Mouth, blaze * (g.Expects != Habit.None ? 1.5 : 1));
        var (grip, d, butt, end) = Held(pose.Rise);
        Snuffer(butt, end, d);
        tip = end + d * 0.2;
        var white = new Color(1, 1, 1, solid);
        foreach (double s in new[] { 1.0, -1.0 })
        {
            var shoulder = At(0.05 + pose.LeanForward * 0.2, 0.36 * s, 1.24 + pose.Rise);
            var (hand, bend) = Reach(s, shoulder, grip + d * (s > 0 ? 0.24 : -0.22), look(0.30, -0.16, 0.11), look(0.45, 0.60, -0.10));
            Sleeve(shoulder, Hunter3D.Bend(shoulder, hand, 0.55, 0.55, bend), hand, d, s, white);
        }
    }

    /// <summary>A sheet over a skull: folds that start at the crown and open downwards, and a seam that stands up along the top.</summary>
    private void Hood(Func<double, double, double, Vector3d> look, Color col)
    {
        double[] z = { -0.46, -0.38, -0.28, -0.17, -0.06, 0.05, 0.14, 0.215, 0.27, 0.305, 0.32 };
        double[] r = { 0.345, 0.310, 0.272, 0.250, 0.240, 0.232, 0.208, 0.168, 0.118, 0.062, 0 };
        double[] back = { 0.03, 0.02, 0, 0, 0, 0.005, 0.02, 0.04, 0.065, 0.09, 0.115 };
        double sway = Math.Sin(clock * 1.7) * 0.012;
        Vector3d On(int k, double turn)
        {
            double a = turn * Math.PI * 2, low = Math.Clamp((0.05 - z[k]) / 0.5, 0, 1);
            // no folds across the face
            double side = 0.5 - 0.5 * Math.Cos(a), fold = side * (0.004 + 0.028 * low) * Math.Sin(a * 9 + 0.6 * Math.Sin(a * 2));
            double seam = k is > 4 and < 10 ? 0.012 * Math.Exp(-Math.Pow(Math.IEEERemainder(a - Math.PI, Math.PI * 2) / 0.16, 2)) : 0;
            double x = r[k] + fold + seam;
            return skull + look(Math.Cos(a) * x - back[k] - side * low * sway, Math.Sin(a) * x * 0.92 + low * sway, z[k]);
        }
        Skin(veil, z.Length, 26, On, k => skull + look(-back[k], 0, z[k] - 0.02), col);
    }

    /// <summary>A sleeve that is wide at the wrist and hangs. The arm in it bends like a rope, not like a pipe.</summary>
    private void Sleeve(Vector3d shoulder, Vector3d elbow, Vector3d hand, Vector3d pole, double s, Color col)
    {
        const int rings = 11, sides = 14;
        var at = new Vector3d[rings];
        for (int k = 0; k < rings; k++)
        {
            double t = k / (rings - 1.0) * 0.97;
            // through the elbow, not only towards it
            var c = elbow * 2 - (shoulder + hand) * 0.5;
            at[k] = shoulder * ((1 - t) * (1 - t)) + c * (2 * t * (1 - t)) + hand * (t * t);
        }
        Vector3d Along(int k) => (at[Math.Min(rings - 1, k + 1)] - at[Math.Max(0, k - 1)]).Normalized;
        Vector3d On(int k, double turn)
        {
            var d = Along(k);
            var side = d.Cross(new Vector3d(0, 0, 1));
            side = side.Length < 0.05 ? Turn(1, 0, 0) : side.Normalized;
            var down = d.Cross(side);
            if (down.z > 0) (down, side) = (-down, -side);
            double t = k / (rings - 1.0), a = turn * Math.PI * 2, c = Math.Cos(a);
            double wide = 0.112 - 0.035 * Math.Sin(t * Math.PI * 0.8) + 0.060 * Math.Pow(t, 5);
            // cloth gathers in the crook of the arm and falls away from the wrist
            double crease = 0.010 * Math.Sin(t * 34 + 2.2 * Math.Sin(a)) * Math.Exp(-Math.Pow((t - 0.5) / 0.22, 2)) + 0.007 * Math.Sin(a * 5 + s) * t;
            double hang = Math.Max(0, c) * (0.020 + 0.120 * Math.Pow(t, 4));
            return at[k] + down * (c * (wide + crease) + hang) + side * (Math.Sin(a) * (wide + crease) * 0.92);
        }
        Skin(veil, rings, sides, On, k => at[k], col);
        // the dark inside of the cuff
        var mouth = at[rings - 1] - Along(rings - 1) * 0.03;
        for (int i = 0; i < sides; i++) dark.Tri(mouth, On(rings - 1, i / (double)sides), On(rings - 1, (i + 1) / (double)sides), Along(rings - 1), new Color(0.01f, 0.03f, 0.08f));
        Hand(hand, Along(rings - 1), pole, s, col);
    }

    /// <summary>Three long fingers and a thumb round the pole.</summary>
    private void Hand(Vector3d hand, Vector3d arm, Vector3d pole, double s, Color col)
    {
        Hunter3D.Ring(veil, hand - arm * 0.07, hand - arm * 0.012, 0.030, 0.042, col, 7);
        var from = arm - pole * arm.Dot(pole);
        from = from.Length < 0.05 ? Turn(0, s, 0) : from.Normalized;
        var over = pole.Cross(from);
        for (int f = 0; f < 4; f++)
        {
            bool thumb = f == 3;
            var root = hand + pole * (thumb ? 0.045 : (f - 1) * 0.036);
            double way = thumb ? -1 : 1, first = 0;
            var last = root - from * 0.045;
            for (int j = 1; j <= (thumb ? 2 : 3); j++)
            {
                first += 1.15;
                var next = root - from * (0.047 * Math.Cos(first)) + over * (way * 0.047 * Math.Sin(first));
                Hunter3D.Ring(veil, last, next, 0.017 - 0.003 * (j - 1), 0.017 - 0.003 * j, col, 5);
                last = next;
            }
        }
    }

    /// <summary>An old pole, not quite straight, with brass at both ends and the snuffer: a cone whose mouth points ahead.</summary>
    private void Snuffer(Vector3d butt, Vector3d end, Vector3d d)
    {
        double length = (end - butt).Length;
        const int parts = 7;
        var u = d.Cross(Math.Abs(d.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1)).Normalized;
        Vector3d On(int i) => butt + d * (length * i / parts) + u * (i is 0 or parts ? 0 : 0.006 * Math.Sin(i * 2.4));
        for (int i = 0; i < parts; i++)
            Hunter3D.Ring(iron, On(i), On(i + 1), 0.031 - 0.0008 * i + 0.002 * (i % 2), 0.031 - 0.0008 * (i + 1) + 0.002 * ((i + 1) % 2), Wood * (float)(0.92 + 0.10 * (i % 3)), 8);
        Hunter3D.Ring(iron, butt - d * 0.03, butt + d * 0.05, 0.022, 0.037, Brass, 10);
        foreach (double k in new[] { 0.30, 0.24, 0.13 }) Hunter3D.Ring(iron, end - d * k, end - d * (k - 0.022), 0.040, 0.040, BrassWorn, 10);
        double[] along = { -0.12, -0.06, 0.02, 0.09, 0.16, 0.225, 0.262 }, wide = { 0.030, 0.038, 0.066, 0.098, 0.124, 0.152, 0.176 };
        for (int i = 0; i + 1 < along.Length; i++) Hunter3D.Ring(iron, end + d * along[i], end + d * along[i + 1], wide[i], wide[i + 1], i % 2 == 0 ? Brass : Brass * 0.93f, 14);
        Hunter3D.Ring(iron, end + d * 0.255, end + d * 0.288, 0.188, 0.188, BrassWorn, 14);
        // soot of a thousand candles
        Hunter3D.Ring(iron, end + d * 0.2885, end + d * 0.2895, 0.165, 0.165, new Color(0.05f, 0.04f, 0.04f), 14);
    }
}
