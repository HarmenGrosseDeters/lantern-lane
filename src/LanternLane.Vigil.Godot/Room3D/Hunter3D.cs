using Godot;
using g3;
using LanternLane.Vigil.Core.Animation;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>The hunter as a jointed figure of tubes with a cloth cloak. Feet stay planted while walking.</summary>
public sealed partial class Hunter3D : Node3D
{
    private readonly MeshBin bin = new();
    private readonly MeshBin fire = new();
    private readonly ArrayMesh bodyMesh = new(), fireMesh = new();
    private readonly Cloth cloak;
    private Vector2d pos, vel, aim = new(1, 0);
    private double heading, clock, lean;
    private readonly Vector2d[] foot = new Vector2d[2], from = new Vector2d[2], to = new Vector2d[2];
    private readonly double[] step = { 1, 1 };
    private Vector3d neck;
    private readonly List<Cloth.Ball> body = new();

    private static readonly Color Red = new(0.80f, 0.19f, 0.15f), DarkRed = new(0.50f, 0.10f, 0.12f), Leather = new(0.42f, 0.30f, 0.22f),
        Steel = new(0.86f, 0.90f, 0.98f), Brass = new(0.86f, 0.64f, 0.28f), Black = new(0.03f, 0.025f, 0.03f), Iron = new(0.20f, 0.18f, 0.18f);

    /// <summary>Where the light burns. The rules look from the same point.</summary>
    public const double LanternReach = 0.45, LanternHeight = 0.95;
    public Vector3d Lantern { get; private set; }
    public double Weight { get; set; } = 1;

    public Hunter3D(Material stone, Material glow, Vector2d at)
    {
        AddChild(new MeshInstance3D { Mesh = bodyMesh, MaterialOverride = stone, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = fireMesh, MaterialOverride = glow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        pos = at;
        foot[0] = foot[1] = at;
        // a cloak pattern: narrow at the collar, wide and torn at the hem (pattern x across the back, y down)
        var pts = new List<Vector2d> { new(-0.34, 0), new(0.34, 0), new(0.50, -0.40), new(0.66, -0.80) };
        double[] hem = { 0.98, 0.88, 1.06, 0.92, 1.10, 0.93, 1.05, 0.86, 1.00 };
        for (int i = 0; i < hem.Length; i++) pts.Add(new Vector2d(0.68 - 1.36 * i / (hem.Length - 1), -hem[i]));
        pts.Add(new(-0.66, -0.80));
        pts.Add(new(-0.50, -0.40));
        Pose();
        cloak = new Cloth(Poly(pts.ToArray()), 0.0055, Collar, p => p.y > -0.02) { Gravity = 6.0, Drag = 2.2 };
        for (int i = 0; i < 90; i++) Step(1 / 60.0, at, Vector2d.Zero, aim);
    }

    private Vector3d Local(double right, double forward, double up)
    {
        var f = new Vector2d(Math.Cos(heading), Math.Sin(heading));
        var p = pos + f * forward + new Vector2d(f.y, -f.x) * right;
        return new Vector3d(p.x, p.y, up);
    }

    /// <summary>
    /// A point of the body: above the belt it turns with the torso and leans with it, and the whole body sinks when the knees bend.
    /// </summary>
    private Vector3d Body(double right, double forward, double up)
    {
        double high = Math.Clamp((up - 0.5) / 0.4, 0, 1), a = heading + pose.Twist * high, over = Math.Max(0, up - 0.45);
        var f = new Vector2d(Math.Cos(a), Math.Sin(a));
        Vector2d f0 = new(Math.Cos(heading), Math.Sin(heading)), r0 = new(f0.y, -f0.x);
        var p = pos + f * forward + new Vector2d(f.y, -f.x) * right + f0 * ((lean + pose.LeanForward) * over) + r0 * (pose.LeanRight * over) + f0 * pose.Shift;
        double tip = 1 - 0.35 * (pose.LeanForward * pose.LeanForward + pose.LeanRight * pose.LeanRight);
        return new Vector3d(p.x, p.y, up <= 0.45 ? up * (1 - pose.Crouch) : 0.45 * (1 - pose.Crouch) + (up - 0.45) * tip);
    }

    private Vector3d Collar(Vector2d p)
    {
        // the collar lies around the shoulders; below it the cloth starts out hanging straight down the back
        double a = p.x * 4.4;
        double r = 0.215 - p.y * 0.14;
        return Body(Math.Sin(a) * r * 1.25, -Math.Cos(a) * r * 0.85, 1.02 + p.y * 0.9);
    }

    public void Step(double dt, Vector2d position, Vector2d velocity, Vector2d aimDir)
    {
        clock += dt;
        lifted += ((raise ? 1 : 0) - lifted) * (1 - Math.Exp(-(raise ? 40 : 9) * dt));
        pos = position;
        vel = velocity;
        aim = aimDir;
        pose = HunterPose.Blend(pose, goal, 1 - Math.Exp(-rate * dt));
        double want = Math.Atan2(aim.y, aim.x);
        double turn = Math.IEEERemainder(want - heading, Math.PI * 2);
        heading += turn * (1 - Math.Exp(-14 * dt));
        lean += (Math.Min(0.22, vel.Length * 0.045) - lean) * (1 - Math.Exp(-8 * dt));

        var side = new Vector2d(Math.Sin(heading), -Math.Cos(heading));
        for (int i = 0; i < 2; i++)
        {
            var home = pos + side * (i == 0 ? -0.11 : 0.11) + vel * 0.13;
            if (step[i] < 1)
            {
                step[i] = Math.Min(1, step[i] + dt * 6.5);
                to[i] = home;
                foot[i] = from[i] + (to[i] - from[i]) * (step[i] * step[i] * (3 - 2 * step[i]));
            }
            else if (step[1 - i] >= 1 && (foot[i] - home).Length > 0.24 && (foot[i] - home).Length >= (foot[1 - i] - (pos - side * (i == 0 ? -0.11 : 0.11) + vel * 0.13)).Length)
            {
                from[i] = foot[i];
                step[i] = 0;
            }
        }
        Pose();
        if (cloak == null) return;
        var air = new Vector3d(Math.Sin(clock * 1.7) * 0.5 - vel.x * 1.6, Math.Cos(clock * 1.3) * 0.4 - vel.y * 1.6, 0);
        cloak.Step(dt, Collar, body, _ => air);
    }

    private void Pose()
    {
        double bob = vel.Length > 0.3 ? 0.035 * Math.Abs(Math.Sin(step[0] * Math.PI) + Math.Sin(step[1] * Math.PI)) : 0.012 * Math.Sin(clock * 2.2);
        neck = Body(0, 0, 1.12 + bob);
        body.Clear();
        body.Add(new(Body(0, 0.02, 0.92 + bob), 0.235));
        body.Add(new(Body(0, 0.02, 0.68 + bob), 0.225));
        body.Add(new(Body(0, 0.02, 0.44), 0.215));
        Lantern = new Vector3d(pos.x + aim.x * LanternReach, pos.y + aim.y * LanternReach, LanternHeight + 0.30 * lifted);
    }

    public void Draw()
    {
        bin.Clear();
        fire.Clear();
        var hip = Body(0, 0.01, 0.60);
        for (int i = 0; i < 2; i++)
        {
            double s = i == 0 ? -1 : 1;
            double lift = step[i] < 1 ? 0.13 * Math.Sin(step[i] * Math.PI) : 0;
            var h = Body(0.09 * s, 0, 0.58);
            var f = new Vector3d(foot[i].x, foot[i].y, 0.07 + lift);
            var knee = Bend(h, f, 0.29, 0.29, Local(0.09 * s, 1.2, 0.4));
            Tube(h, knee, 0.095, 0.07, DarkRed);
            Tube(knee, f, 0.085, 0.06, Leather);
            var toe = f + (Local(0, 0.16, 0) - Local(0, 0, 0)) + new Vector3d(0, 0, -0.03);
            Tube(f + new Vector3d(0, 0, -0.01), toe, 0.065, 0.045, Leather);
        }
        var chest = Body(0, 0, 0.96);
        // coat skirt, belt, chest
        Tube(hip - new Vector3d(0, 0, 0.24), hip + new Vector3d(0, 0, 0.12), 0.25, 0.165, Red, 9);
        Tube(hip + new Vector3d(0, 0, 0.10), hip + new Vector3d(0, 0, 0.17), 0.178, 0.178, Leather, 9);
        Tube(hip + new Vector3d(0, 0, 0.16), chest, 0.165, 0.205, Red, 9);
        Tube(chest, neck + new Vector3d(0, 0, 0.02), 0.205, 0.10, Red, 9);

        // lantern arm
        double turned = heading + pose.Twist;
        var fwd = new Vector3d(Math.Cos(turned), Math.Sin(turned), 0);
        var right = new Vector3d(fwd.y, -fwd.x, 0);
        var top = Lantern + new Vector3d(0, 0, 0.20);
        var shoulder = chest - right * 0.20 + new Vector3d(0, 0, 0.06);
        var elbow = Bend(shoulder, top, 0.29, 0.29, shoulder - right * 0.6 - new Vector3d(0, 0, 0.6));
        Tube(shoulder, elbow, 0.075, 0.062, Red);
        Tube(elbow, top, 0.062, 0.045, Red);
        DrawLantern();

        // blade arm: hand and edge are given by the pose
        var sh2 = chest + right * 0.20 + new Vector3d(0, 0, 0.06);
        var hand = Hand;
        var el2 = Bend(sh2, hand, 0.33, 0.33, sh2 + right * 0.5 - fwd * 0.7);
        Tube(sh2, el2, 0.075, 0.062, Red);
        Tube(el2, hand, 0.062, 0.045, Leather);
        Blade(hand, Along, right);

        // mantle and hood with a dark opening
        Tube(chest + new Vector3d(0, 0, -0.02), neck + new Vector3d(0, 0, 0.05), 0.285, 0.12, Red, 9);
        Hood(neck + new Vector3d(0, 0, 0.17) + fwd * 0.03, fwd, right);

        cloak.Draw(bin, p => p.y < -0.84 ? DarkRed : new Color(0.68f, 0.14f, 0.13f));
        cloak.Draw(bin, _ => DarkRed, true);
        bin.Commit(bodyMesh);
        fire.Commit(fireMesh);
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

    private void DrawLantern()
    {
        if (Dim) { Tube(Lantern - new Vector3d(0, 0, 0.13), Lantern + new Vector3d(0, 0, 0.12), 0.10, 0.10, Iron, 6); Ring(bin, Lantern + new Vector3d(0, 0, 0.12), Lantern + new Vector3d(0, 0, 0.18), 0.10, 0.015, Iron, 6); return; }
        var c = Lantern;
        var up = new Vector3d(0, 0, 1);
        Ring(fire, c - up * 0.095, c, 0.045, 0.075, new Color(1f, 0.72f, 0.30f), 6);
        Ring(fire, c, c + up * 0.10, 0.075, 0.03, new Color(1f, 0.86f, 0.50f), 6);
        Ring(bin, c - up * 0.13, c - up * 0.09, 0.075, 0.075, Iron, 6);
        Ring(bin, c + up * 0.09, c + up * 0.17, 0.095, 0.015, Iron, 6);
        for (int i = 0; i < 3; i++)
        {
            double a = i * Math.PI * 2 / 3 + 0.4;
            var r = new Vector3d(Math.Cos(a), Math.Sin(a), 0) * 0.085;
            Ring(bin, c + r - up * 0.11, c + r + up * 0.11, 0.008, 0.008, Iron, 4);
        }
    }

    private void Blade(Vector3d hand, Vector3d along, Vector3d right)
    {
        var flat = along.Cross(right).Normalized;
        var edge = along.Cross(flat).Normalized;
        Tube(hand - along * 0.12, hand + along * 0.07, 0.022, 0.022, Leather, 5);
        Tube(hand + along * 0.06 - edge * 0.12, hand + along * 0.06 + edge * 0.12, 0.022, 0.022, Brass, 5);
        Vector3d g = hand + along * 0.08, tip = hand + along * 1.02, m = hand + along * 0.86;
        foreach (double f in new[] { 1.0, -1.0 })
            foreach (double e in new[] { 1.0, -1.0 })
            {
                var o = flat * f + edge * e * 0.5;
                Vector3d r0 = g + flat * 0.013 * f, r1 = m + flat * 0.010 * f, e0 = g + edge * 0.042 * e, e1 = m + edge * 0.032 * e;
                bin.Tri(r0, e0, e1, o, Steel);
                bin.Tri(r0, e1, r1, o, Steel);
                bin.Tri(r1, e1, tip, o, Steel);
            }
    }

    private void Hood(Vector3d c, Vector3d fwd, Vector3d right)
    {
        var up = new Vector3d(0, 0, 1);
        // rings from the collar up to a tip that falls backwards; the front of each ring stays open
        double[] z = { -0.17, -0.07, 0.05, 0.15, 0.22 }, r = { 0.165, 0.185, 0.18, 0.13, 0.05 }, back = { 0.0, 0.0, 0.01, 0.06, 0.13 };
        const int n = 10;
        Vector3d P(int k, int i)
        {
            double a = Math.PI * 2 * i / n;
            double open = k is 1 or 2 && i == 0 ? 0.55 : 1.0;
            return c + up * z[k] + fwd * (Math.Cos(a) * r[k] * open - back[k]) + right * (Math.Sin(a) * r[k] * 0.92);
        }
        for (int k = 0; k < 4; k++)
            for (int i = 0; i < n; i++)
            {
                double a = Math.PI * 2 * (i + 0.5) / n;
                var o = fwd * Math.Cos(a) + right * Math.Sin(a) + up * (k > 1 ? 0.5 : 0);
                bool face = (i == 0 || i == n - 1) && k is 0 or 1 or 2 && (i == 0 || i == n - 1) && k < 3;
                var col = face ? Black : Red;
                bin.Tri(P(k, i), P(k, i + 1), P(k + 1, i + 1), o, col);
                bin.Tri(P(k, i), P(k + 1, i + 1), P(k + 1, i), o, col);
            }
        var tip = c + up * 0.24 - fwd * 0.26;
        for (int i = 0; i < n; i++)
        {
            double a = Math.PI * 2 * (i + 0.5) / n;
            bin.Tri(P(4, i), P(4, i + 1), tip, fwd * Math.Cos(a) + right * Math.Sin(a) + up, Red);
        }
        foreach (double s in new[] { -0.045, 0.045 })
        {
            var e = c + fwd * 0.135 + right * s + up * 0.0;
            Ring(fire, e - up * 0.012, e + up * 0.012, 0.014, 0.014, new Color(1f, 0.85f, 0.55f), 5);
        }
    }

    private void Tube(Vector3d a, Vector3d b, double ra, double rb, Color col, int n = 7) => Ring(bin, a, b, ra, rb, col, n);

    public static void Ring(MeshBin bin, Vector3d a, Vector3d b, double ra, double rb, Color col, int n)
    {
        var d = b - a;
        if (d.Length < 1e-6) return;
        d.Normalize();
        var u = d.Cross(Math.Abs(d.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1)).Normalized;
        var v = d.Cross(u);
        for (int i = 0; i < n; i++)
        {
            double t0 = Math.PI * 2 * i / n, t1 = Math.PI * 2 * (i + 1) / n;
            var d0 = u * Math.Cos(t0) + v * Math.Sin(t0);
            var d1 = u * Math.Cos(t1) + v * Math.Sin(t1);
            var o = d0 + d1;
            bin.Tri(a + d0 * ra, a + d1 * ra, b + d1 * rb, o, col);
            bin.Tri(a + d0 * ra, b + d1 * rb, b + d0 * rb, o, col);
            bin.Tri(a, a + d0 * ra, a + d1 * ra, -d, col);
            bin.Tri(b, b + d0 * rb, b + d1 * rb, d, col);
        }
    }

    /// <summary>Two bones in space: the joint bends towards <paramref name="hint"/>.</summary>
    public static Vector3d Bend(Vector3d root, Vector3d end, double l1, double l2, Vector3d hint)
    {
        var d = end - root;
        double len = Math.Clamp(d.Length, 0.05, (l1 + l2) * 0.999);
        d.Normalize();
        double c = Math.Clamp((l1 * l1 + len * len - l2 * l2) / (2 * l1 * len), -1, 1);
        var h = hint - root;
        h -= d * h.Dot(d);
        if (h.Length < 1e-6) h = new Vector3d(0, 0, -1);
        h.Normalize();
        return root + d * (c * l1) + h * (Math.Sqrt(1 - c * c) * l1);
    }
}
