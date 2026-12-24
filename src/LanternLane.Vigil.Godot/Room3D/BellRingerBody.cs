using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The blind bell-ringer's body after docs/vigil/turnarounds/bell-ringer.jpg, made as the hunter's is (<see cref="HunterBody"/>): fields
/// of distances, meshed and brought down to large facets, pulled by bones through <see cref="Skinning"/>. Coordinates are (right, forward,
/// up) in metres, standing with arms a little apart.
/// </summary>
public static class BellRingerBody
{
    public const int Pelvis = 0, Belly = 1, Chest = 2, Head = 3, ArmL = 4, ArmR = 7, LegL = 10, LegR = 13, SkirtUpper = 16, SkirtLower = 22, BoneCount = 28;

    /// <summary>Where the six strips of the skirt hang, -1 to 1 around the hips; 0 is the back.</summary>
    public static readonly double[] Strips = { -0.83, -0.50, -0.17, 0.17, 0.50, 0.83 };

    public const double Waist = 1.00, Hem = 0.30, WaistRound = 0.165, HemRound = 0.300, Wide = 1.08, Deep = 0.82, UpperArm = 0.33, Forearm = 0.32;

    public static Vector3d Shoulder(int side) => new(0.195 * side, 0, 1.44);
    public static Vector3d ArmWay(int side) => new Vector3d(0.24 * side, 0, -0.97).Normalized;
    public static Vector3d Elbow(int side) => Shoulder(side) + ArmWay(side) * UpperArm;
    public static Vector3d Wrist(int side) => Elbow(side) + ArmWay(side) * Forearm;
    public static Vector3d Hip(int side) => new(0.095 * side, 0, 0.94);
    public static Vector3d Knee(int side) => new(0.115 * side, 0.045, 0.52);
    public static Vector3d Ankle(int side) => new(0.135 * side, 0, 0.11);

    /// <summary>A point of the skirt at rest: <paramref name="u"/> around, <paramref name="t"/> from the waist (0) to the hem (1).</summary>
    public static Vector3d SkirtRest(double u, double t)
    {
        double a = u * Math.PI, far = WaistRound + (HemRound - WaistRound) * t;
        return new Vector3d(Math.Sin(a) * Wide * far, -Math.Cos(a) * Deep * far, Waist - (Waist - Hem) * t);
    }

    public static readonly (Vector3d Head, Vector3d Tail)[] Rest = MakeRest();

    private static (Vector3d, Vector3d)[] MakeRest()
    {
        var b = new (Vector3d, Vector3d)[BoneCount];
        b[Pelvis] = (new(0, 0, 0.90), new(0, 0, 1.06));
        b[Belly] = (new(0, 0, 1.06), new(0, 0, 1.24));
        b[Chest] = (new(0, 0, 1.24), new(0, 0, 1.50));
        b[Head] = (new(0, 0, 1.52), new(0, 0, 1.92));
        for (int k = 0; k < 2; k++)
        {
            int s = k == 0 ? -1 : 1, arm = k == 0 ? ArmL : ArmR, leg = k == 0 ? LegL : LegR;
            b[arm] = (Shoulder(s), Elbow(s));
            b[arm + 1] = (Elbow(s), Wrist(s));
            b[arm + 2] = (Wrist(s), Wrist(s) + ArmWay(s) * 0.09);
            b[leg] = (Hip(s), Knee(s));
            b[leg + 1] = (Knee(s), Ankle(s));
            b[leg + 2] = (Ankle(s), Ankle(s) + new Vector3d(0, 0.15, -0.05));
        }
        for (int i = 0; i < Strips.Length; i++)
        {
            b[SkirtUpper + i] = (SkirtRest(Strips[i], 0), SkirtRest(Strips[i], 0.5));
            b[SkirtLower + i] = (SkirtRest(Strips[i], 0.5), SkirtRest(Strips[i], 1));
        }
        return b;
    }

    // ---------------------------------------------------------------- fields: distance to the surface, negative inside

    private static double Join(double a, double b, double k) => HunterBody.Join(a, b, k);
    private static double Rod(Vector3d p, Vector3d a, Vector3d b, double ra, double rb, double deep = 1) => HunterBody.Rod(p, a, b, ra, rb, deep);
    private static double Egg(Vector3d p, Vector3d c, double rx, double ry, double rz) => HunterBody.Egg(p, c, rx, ry, rz);

    /// <summary>Points and notches, -1 to 1, one to each whole turn of x: the edge of torn cloth.</summary>
    internal static double Torn(double x) => 4 * Math.Abs(x / (Math.PI * 2) - Math.Floor(x / (Math.PI * 2) + 0.5)) - 1;

    private static double Torso(Vector3d p)
    {
        double d = Rod(p, new(0, 0, 0.95), new(0, 0, 1.08), 0.152, 0.140, 0.78);
        d = Join(d, Rod(p, new(0, 0, 1.08), new(0, 0.005, 1.30), 0.140, 0.176, 0.70), 0.05);
        d = Join(d, Rod(p, new(-0.090, 0, 1.40), new(0.090, 0, 1.40), 0.098, 0.098, 0.88), 0.06);
        d = Join(d, Rod(p, new(0, 0, 1.40), new(0, 0, 1.54), 0.105, 0.065), 0.05);
        // the cloth is gathered at the belt and falls in folds above it
        double around = Math.Atan2(p.x, p.y), near = Math.Exp(-Math.Pow((p.z - 1.09) / 0.11, 2));
        return d + 0.010 * near * Math.Sin(9 * around + 14 * p.z) + 0.004 * Math.Sin(5 * around - 9 * p.z);
    }

    private static double Skirt(Vector3d p)
    {
        double x = p.x / Wide, y = p.y / Deep, around = Math.Atan2(x, y), far = Math.Sqrt(x * x + y * y);
        double t = Math.Clamp((Waist - p.z) / (Waist - Hem), 0, 1.3);
        double fold = Math.Sqrt(t) * (0.026 * Math.Sin(9 * around + 1) + 0.010 * Math.Sin(17 * around));
        double sheet = Math.Abs(far - (WaistRound - 0.012 + (HemRound - WaistRound) * t + fold)) - 0.012;
        double hem = Hem + 0.020 + 0.085 * Torn(8 * around + 0.5) + 0.040 * Torn(19 * around + 2) + 0.030 * Math.Sin(3 * around);
        // open in front from the thighs down, where the legs show, and torn open once at either side
        double slit = 0.16 * Math.Max(0, t - 0.22) - Math.Abs(around) * far;
        double tear = Math.Max(0.035 * (t - 0.62) - Math.Abs(Math.Abs(around) - 2.2) * far, -1);
        return Math.Max(Math.Max(sheet, Math.Max(slit, tear)), Math.Max(p.z - (Waist + 0.03), hem - p.z));
    }

    private static double Robe(Vector3d p) => Join(Torso(p), Skirt(p), 0.02);

    /// <summary>The short cape over the shoulders with its torn edge.</summary>
    private static double Mantle(Vector3d p)
    {
        double around = Math.Atan2(p.x, p.y), t = Math.Clamp((1.565 - p.z) / 0.27, 0, 1.4);
        double wx = 0.085 + 0.215 * Math.Sqrt(t), wy = 0.080 + 0.095 * Math.Sqrt(t) + 0.010 * t * Math.Sin(7 * around);
        double far = Math.Sqrt(p.x * p.x / (wx * wx) + p.y * p.y / (wy * wy));
        double sheet = Math.Abs(far - 1) * Math.Min(wx, wy) - 0.012;
        double hem = 1.335 + 0.040 * Torn(9 * around) + 0.018 * Torn(21 * around + 1) - 0.040 * Math.Pow(Math.Cos(around), 2) * (Math.Cos(around) < 0 ? 1 : 0.4)
            + 0.04 * Math.Pow(Math.Sin(around), 2);
        return Math.Max(sheet, Math.Max(hem - p.z, p.z - 1.565));
    }

    /// <summary>The pointed hood, open for the mask.</summary>
    private static double Hood(Vector3d p)
    {
        double outer = Join(Egg(p, new(0, -0.012, 1.695), 0.152, 0.165, 0.175), Rod(p, new(0, -0.02, 1.80), new(0, -0.085, 1.915), 0.082, 0.006), 0.06);
        outer = Join(outer, Rod(p, new(0, -0.02, 1.53), new(0, -0.01, 1.66), 0.130, 0.140), 0.04);
        double shell = Math.Max(outer, -(outer + 0.022));
        double face = Egg(p, new(0, 0.17, 1.665), 0.103, 0.14, 0.150);
        double folds = 0.004 * Math.Sin(38 * p.x + 22 * p.z) * (p.y < 0 ? 1 : 0);
        return Math.Max(shell + folds, Math.Max(-face, 1.50 - p.z));
    }

    /// <summary>What is seen inside the hood round the mask.</summary>
    private static double Hollow(Vector3d p) => Egg(p, new(0, 0.005, 1.675), 0.105, 0.095, 0.135);

    private static double Sleeve(Vector3d p, int s)
    {
        Vector3d sh = Shoulder(s), el = Elbow(s), way = ArmWay(s), fore = el + way * 0.085;
        double d = Join(Rod(p, sh - way * 0.015, el, 0.074, 0.060), Rod(p, el, fore, 0.062, 0.060), 0.03);
        // folds in the crook of the elbow
        foreach (double at in new[] { -0.045, 0.000 })
            d = Join(d, Rod(p, el + way * at + new Vector3d(-0.045, 0.040, 0), el + way * at + new Vector3d(0.045, 0.040, 0), 0.020, 0.018), 0.008);
        var q = p - el;
        double edge = 0.060 + 0.030 * Torn(6 * Math.Atan2(q.x, q.y));
        return Math.Max(d, q.Dot(way) - edge);
    }

    private static double Skin(Vector3d p, int s)
    {
        Vector3d el = Elbow(s), way = ArmWay(s), wrist = Wrist(s), fist = wrist + way * 0.055;
        double d = Rod(p, el - way * 0.01, wrist, 0.042, 0.028);
        d = Join(d, Egg(p, fist, 0.030, 0.042, 0.050), 0.02);
        for (int i = -1; i <= 1; i++)
            d = Join(d, Rod(p, fist + new Vector3d(0, 0.022 * i, -0.01), fist + way * 0.075 + new Vector3d(-0.012 * s, 0.028 * i + 0.012, 0), 0.015, 0.009), 0.008);
        return Join(d, Rod(p, fist + new Vector3d(0, 0.03, 0.02), fist + new Vector3d(-0.040 * s, 0.055, -0.035), 0.017, 0.010), 0.01);
    }

    private static double Wraps(Vector3d p, int s)
    {
        Vector3d el = Elbow(s), way = ArmWay(s), wrist = Wrist(s);
        double d = Rod(p, el + way * 0.11, wrist + way * 0.01, 0.052, 0.038);
        // turns of cloth round it, a little askew
        double along = (p - el).Dot(way), turn = Math.Atan2(p.y - el.y, p.x - el.x - way.x / way.z * (p.z - el.z));
        return d + 0.0045 * Torn(along * 150 + turn);
    }

    private static double Leg(Vector3d p, int s) =>
        Join(Rod(p, Hip(s), Knee(s), 0.092, 0.066), Rod(p, Knee(s), Ankle(s) + new Vector3d(0, 0, 0.10), 0.062, 0.045), 0.02);

    private static double Boot(Vector3d p, int s)
    {
        Vector3d knee = Knee(s), ankle = Ankle(s), shin = ankle - knee;
        double d = Rod(p, knee + shin * 0.30, ankle + new Vector3d(0, 0, 0.02), 0.066, 0.052);
        double along = (p - knee).Dot(shin.Normalized), turn = Math.Atan2(p.y - ankle.y, p.x - ankle.x);
        d += 0.0045 * Torn(along * 140 + turn);
        d = Join(d, Rod(p, ankle + new Vector3d(0, -0.020, -0.040), ankle + new Vector3d(0.008 * s, 0.140, -0.062), 0.062, 0.042), 0.025);
        return Math.Max(d, 0.004 - p.z);
    }

    /// <summary>A rope along the points, lying on the cloth.</summary>
    private static double Cord(Vector3d p, double thick, params Vector3d[] along)
    {
        double d = double.MaxValue;
        for (int i = 0; i + 1 < along.Length; i++) d = Math.Min(d, Rod(p, along[i], along[i + 1], thick, thick));
        return d;
    }

    /// <summary>Where the surface of <paramref name="on"/> is, going out from the spine at height z in the direction a (0 in front).</summary>
    internal static Vector3d On(Func<Vector3d, double> on, double a, double z, double proud)
    {
        var way = new Vector3d(Math.Sin(a), Math.Cos(a), 0);
        double far = 0.45;
        while (far > 0.02 && on(way * far + new Vector3d(0, 0, z)) > 0) far -= 0.004;
        return way * (far + proud) + new Vector3d(0, 0, z);
    }

    internal static AxisAlignedBox3d Around(Vector3d[] along, double thick)
    {
        var box = AxisAlignedBox3d.Empty;
        foreach (var v in along) box.Contain(v);
        box.Expand(thick);
        return box;
    }

    private static Func<Vector3d, double> Ropes()
    {
        double Under(Vector3d p) => Math.Min(Torso(p), Mantle(p));
        var lines = new List<(double Thick, Vector3d[] Along)>();
        foreach (int s in new[] { -1, 1 })
        {
            // a loop on the breast from the shoulder down to the belt, and the cross on the back
            var front = new List<Vector3d>();
            var back = new List<Vector3d>();
            for (int i = 0; i <= 10; i++)
            {
                double u = i / 10.0;
                front.Add(On(Under, s * (1.15 - 1.25 * u), 1.50 - 0.27 * u, 0.008));
                back.Add(On(Under, s * (1.9 + 2.0 * u) , 1.49 - 0.42 * u, 0.008));
            }
            lines.Add((0.016, front.ToArray()));
            lines.Add((0.016, back.ToArray()));
        }
        foreach (var (z, phase) in new[] { (1.055, 0.0), (0.975, 2.0) })
        {
            var round = new Vector3d[25];
            for (int i = 0; i <= 24; i++) round[i] = On(Robe, i * Math.PI / 12, z + 0.022 * Math.Sin(i * Math.PI / 6 + phase), 0.012);
            lines.Add((0.019, round));
        }
        var knot = On(Robe, 0.12, 1.015, 0.026);
        lines.Add((0.038, new[] { knot, knot + new Vector3d(0.012, 0.004, -0.006) }));
        var end = On(Robe, 0.20, 0.72, 0.022);
        lines.Add((0.013, new[] { knot, On(Robe, 0.20, 0.86, 0.024), end }));
        lines.Add((0.026, new[] { end, end + new Vector3d(0, 0.006, -0.075) }));
        // a rope whose box is further off than the nearest one found cannot be nearer: the same distances, far sooner
        var boxed = lines.Select(l => (l.Thick, l.Along, Box: Around(l.Along, l.Thick))).ToArray();
        return p =>
        {
            double d = double.MaxValue;
            foreach (var (thick, along, box) in boxed)
                if (d > 0 && box.Distance(p) < d || box.Contains(p)) d = Math.Min(d, Cord(p, thick, along));
            return d;
        };
    }

    private static Vector3d[]? bells;

    /// <summary>Where the little bells hang at rest: three on the breast, then two on either hip.</summary>
    public static IReadOnlyList<Vector3d> Bells
    {
        get
        {
            double Under(Vector3d p) => Math.Min(Robe(p), Mantle(p));
            return bells ??= new[] { (0.0, 1.27), (0.45, 1.34), (-0.45, 1.34), (0.72, 0.975), (-0.72, 0.975), (1.22, 0.965), (-1.22, 0.965) }
                .Select(b => On(Under, b.Item1, b.Item2, 0.03)).ToArray();
        }
    }

    // ---------------------------------------------------------------- meshing

    private static readonly Colorf Violet = new(0.150f, 0.120f, 0.170f), Violet2 = new(0.185f, 0.148f, 0.210f), Black = new(0.02f, 0.015f, 0.03f),
        Rope = new(0.40f, 0.31f, 0.18f), Grey = new(0.50f, 0.47f, 0.57f), Linen = new(0.27f, 0.23f, 0.16f), Hose = new(0.11f, 0.12f, 0.11f),
        Hide = new(0.19f, 0.12f, 0.09f);

    private static List<HunterBody.Part>? made;

    /// <summary>The figure as stored in Characters/bellringer/figure.bin, so that the game need not make it.</summary>
    public static IReadOnlyList<HunterBody.Part> Parts => made ??= Stored() ?? Build();

    private static List<HunterBody.Part>? Stored()
    {
        using var stream = typeof(BellRingerBody).Assembly.GetManifestResourceStream("bellringer.figure");
        return stream == null ? null : HunterBody.Read(stream);
    }

    /// <summary>
    /// Make the figure from its shapes. This takes a while; the game reads the stored one. After a change here or in
    /// <see cref="Skinning"/>: run the game once with <c>-- --bake-bellringer=src/LanternLane.Vigil.Godot/Characters/bellringer/figure.bin</c>.
    /// </summary>
    public static List<HunterBody.Part> Build()
    {
        var jobs = new List<Func<HunterBody.Part>>();

        void Add(string name, Colorf colour, Func<Vector3d, double> f, Vector3d low, Vector3d high, int triangles, params int[] bones) => jobs.Add(() =>
        {
            var mesh = HunterBody.Facets(f, low, high, triangles);
            var (bone, weight) = Skinning.Weights(mesh, Rest, bones, name is "sleeve" or "leg" or "skin" ? 8 : 1);
            return new HunterBody.Part(name, null, 0, colour, mesh, bone, weight);
        });

        var robe = new List<int> { Pelvis, Belly, Chest };
        for (int i = 0; i < 12; i++) robe.Add(SkirtUpper + i);
        Add("robe", Violet, Robe, new(-0.42, -0.34, 0.14), new(0.42, 0.34, 1.62), 3600, robe.ToArray());
        Add("mantle", Violet2, Mantle, new(-0.36, -0.24, 1.22), new(0.36, 0.24, 1.60), 1100, Chest, ArmL, ArmR);
        Add("hood", Violet2, Hood, new(-0.20, -0.22, 1.48), new(0.20, 0.20, 1.94), 900, Head);
        Add("hollow", Black, Hollow, new(-0.12, -0.10, 1.53), new(0.12, 0.11, 1.82), 120, Head);
        Add("ropes", Rope, Ropes(), new(-0.34, -0.34, 0.60), new(0.34, 0.34, 1.56), 1700, Pelvis, Belly, Chest);
        foreach (int k in new[] { 0, 1 })
        {
            int s = k == 0 ? -1 : 1, arm = k == 0 ? ArmL : ArmR, leg = k == 0 ? LegL : LegR;
            Vector3d shoulder = Shoulder(s), wrist = Wrist(s), elbow = Elbow(s);
            Vector3d Low(Vector3d a, Vector3d b, double m) => new(Math.Min(a.x, b.x) - m, -0.11, Math.Min(a.z, b.z) - m);
            Vector3d High(Vector3d a, Vector3d b, double m) => new(Math.Max(a.x, b.x) + m, 0.12, Math.Max(a.z, b.z) + m);
            Add("sleeve", Violet, p => Sleeve(p, s), Low(shoulder, elbow, 0.12), High(shoulder, elbow, 0.10), 420, Chest, arm, arm + 1);
            Add("wraps", Linen, p => Wraps(p, s), Low(elbow, wrist, 0.07), High(elbow, wrist, 0.07), 420, arm + 1);
            Add("skin", Grey, p => Skin(p, s), Low(elbow, wrist + ArmWay(s) * 0.14, 0.07), High(elbow, wrist, 0.07), 420, arm + 1, arm + 2);
            Add("leg", Hose, p => Leg(p, s), new(0.12 * s - 0.11, -0.11, 0.15), new(0.12 * s + 0.11, 0.14, 1.05), 320, Pelvis, leg, leg + 1);
            Add("boot", Hide, p => Boot(p, s), new(0.13 * s - 0.11, -0.11, 0.0), new(0.13 * s + 0.11, 0.21, 0.46), 480, leg + 1, leg + 2);
        }
        var parts = new HunterBody.Part[jobs.Count];
        Parallel.For(0, jobs.Count, i => parts[i] = jobs[i]());
        return parts.ToList();
    }
}
