using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The body of the drowned water carrier, made as the bell-ringer's is (<see cref="BellRingerBody"/>): fields of distances, meshed and
/// brought down to large facets, pulled by bones. A soaked smock torn at hem and elbows, bare arms and legs, a skull under flat wet hair.
/// The loose strands before the face, the bucket and its rope are drawn anew for every picture (<see cref="Drowned3D"/>). Coordinates are
/// (right, forward, up) in metres, standing with arms a little apart.
/// </summary>
public static class DrownedBody
{
    public const int Pelvis = 0, Belly = 1, Chest = 2, Head = 3, ArmL = 4, ArmR = 7, LegL = 10, LegR = 13, SkirtUpper = 16, SkirtLower = 22, BoneCount = 28;

    public const double Waist = 0.98, Hem = 0.36, WaistRound = 0.160, HemRound = 0.300, Wide = 1.08, Deep = 0.85, UpperArm = 0.33, Forearm = 0.33;

    public static Vector3d Shoulder(int side) => new(0.200 * side, 0, 1.32);
    public static Vector3d ArmWay(int side) => new Vector3d(0.24 * side, 0, -0.97).Normalized;
    public static Vector3d Elbow(int side) => Shoulder(side) + ArmWay(side) * UpperArm;
    public static Vector3d Wrist(int side) => Elbow(side) + ArmWay(side) * Forearm;
    public static Vector3d Hip(int side) => new(0.095 * side, 0, 0.90);
    public static Vector3d Knee(int side) => new(0.115 * side, 0.045, 0.50);
    public static Vector3d Ankle(int side) => new(0.135 * side, 0, 0.085);

    public static Vector3d SkirtRest(double u, double t)
    {
        double a = u * Math.PI, far = WaistRound + (HemRound - WaistRound) * t;
        return new Vector3d(Math.Sin(a) * Wide * far, -Math.Cos(a) * Deep * far, Waist - (Waist - Hem) * t);
    }

    public static readonly (Vector3d Head, Vector3d Tail)[] Rest = MakeRest();

    private static (Vector3d, Vector3d)[] MakeRest()
    {
        var b = new (Vector3d, Vector3d)[BoneCount];
        b[Pelvis] = (new(0, 0, 0.86), new(0, 0, 1.00));
        b[Belly] = (new(0, 0, 1.00), new(0, 0, 1.16));
        b[Chest] = (new(0, 0, 1.16), new(0, 0, 1.38));
        b[Head] = (new(0, 0, 1.40), new(0, 0.02, 1.70));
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
        for (int i = 0; i < HunterBody.Strips.Length; i++)
        {
            b[SkirtUpper + i] = (SkirtRest(HunterBody.Strips[i], 0), SkirtRest(HunterBody.Strips[i], 0.5));
            b[SkirtLower + i] = (SkirtRest(HunterBody.Strips[i], 0.5), SkirtRest(HunterBody.Strips[i], 1));
        }
        return b;
    }

    // ---------------------------------------------------------------- fields: distance to the surface, negative inside

    private static double Join(double a, double b, double k) => HunterBody.Join(a, b, k);
    private static double Rod(Vector3d p, Vector3d a, Vector3d b, double ra, double rb, double deep = 1) => HunterBody.Rod(p, a, b, ra, rb, deep);
    private static double Egg(Vector3d p, Vector3d c, double rx, double ry, double rz) => HunterBody.Egg(p, c, rx, ry, rz);

    private static double Smock(Vector3d p)
    {
        // a heavy back, the shoulders round
        double d = Rod(p, new(0, 0, 0.92), new(0, 0, 1.06), 0.150, 0.142, 0.80);
        d = Join(d, Rod(p, new(0, 0, 1.06), new(0, -0.02, 1.24), 0.142, 0.178, 0.76), 0.05);
        d = Join(d, Rod(p, new(-0.100, -0.025, 1.29), new(0.100, -0.025, 1.29), 0.105, 0.105, 0.95), 0.07);
        d = Join(d, Rod(p, new(0, -0.02, 1.30), new(0, 0, 1.42), 0.095, 0.060), 0.05);
        double around = Math.Atan2(p.x, p.y);
        // wet cloth lies in long narrow folds
        d += 0.006 * Math.Sin(11 * around + 7 * p.z) * Math.Clamp((1.30 - p.z) / 0.2, 0, 1);

        double x = p.x / Wide, y = p.y / Deep, a = Math.Atan2(x, y), far = Math.Sqrt(x * x + y * y);
        double t = Math.Clamp((Waist - p.z) / (Waist - Hem), 0, 1.3);
        double fold = Math.Sqrt(t) * (0.012 * Math.Sin(7 * a + 1) + 0.007 * Math.Sin(13 * a));
        double sheet = Math.Abs(far - (WaistRound - 0.012 + (HemRound - WaistRound) * t + fold)) - 0.012;
        double hem = Hem + 0.02 + 0.090 * BellRingerBody.Torn(7 * a + 1.3) + 0.050 * BellRingerBody.Torn(17 * a) + 0.050 * Math.Sin(2 * a + 1);
        double tear = Math.Max(0.09 * (t - 0.40) - Math.Abs(Math.Abs(a) - 0.5) * far, -1);
        double skirt = Math.Max(Math.Max(sheet, tear), Math.Max(p.z - (Waist + 0.03), hem - p.z));
        // a hole for the neck
        return Math.Max(Join(d, skirt, 0.02), -Rod(p, new(0, 0, 1.36), new(0, 0, 1.55), 0.052, 0.060));
    }

    private static double Face(Vector3d p)
    {
        double d = Egg(p, new(0, 0.010, 1.570), 0.095, 0.108, 0.125);
        d = Join(d, Egg(p, new(0, 0.040, 1.505), 0.062, 0.070, 0.050), 0.03);
        d = Join(d, Rod(p, new(0, 0.108, 1.575), new(0, 0.130, 1.535), 0.012, 0.017), 0.012);
        foreach (double s in new[] { -0.038, 0.038 }) d = Math.Max(d, -Egg(p, new(s, 0.112, 1.580), 0.026, 0.030, 0.018));
        d = Math.Max(d, -Egg(p, new(0, 0.108, 1.500), 0.034, 0.030, 0.011));
        return Join(d, Rod(p, new(0, -0.01, 1.36), new(0, 0.005, 1.49), 0.050, 0.046), 0.03);
    }

    /// <summary>The hair that clings to the skull and hangs down the back and past the ears.</summary>
    private static double Hair(Vector3d p)
    {
        double cap = Egg(p, new(0, -0.004, 1.578), 0.108, 0.120, 0.137);
        // open below the brow
        cap = Math.Max(cap, -Egg(p, new(0, 0.125, 1.520), 0.083, 0.090, 0.135));
        cap = Math.Max(cap, 1.47 - p.z);
        double d = cap;
        for (int i = 0; i < 17; i++)
        {
            double a = Math.PI * (0.40 + 1.20 * i / 16.0), len = 0.30 + 0.11 * Math.Sin(i * 2.9) + (Math.Cos(a) < -0.7 ? 0.08 : 0);
            var out_ = new Vector3d(Math.Sin(a), Math.Cos(a), 0);
            Vector3d root = out_ * 0.080 + new Vector3d(0, 0, 1.64), low = out_ * 0.108 + new Vector3d(0, 0, 1.52);
            var end = out_ * (0.135 + 0.015 * Math.Sin(i * 1.7)) + new Vector3d(0, -0.02, 1.52 - len);
            d = Join(d, Math.Min(Rod(p, root, low, 0.022, 0.025), Rod(p, low, end, 0.024, 0.004)), 0.006);
        }
        return d;
    }

    private static double Sleeve(Vector3d p, int s)
    {
        Vector3d sh = Shoulder(s), el = Elbow(s), way = ArmWay(s), fore = el + way * 0.14;
        double d = Join(Rod(p, sh - way * 0.015, el, 0.075, 0.062), Rod(p, el, fore, 0.064, 0.078), 0.03);
        var q = p - el;
        double edge = 0.085 + 0.055 * BellRingerBody.Torn(4 * Math.Atan2(q.x, q.y) + s);
        // open at the end, so that the arm comes out of it
        d = Math.Max(d, -Rod(p, el + way * 0.02, fore + way * 0.05, 0.040, 0.060));
        return Math.Max(d, q.Dot(way) - edge);
    }

    private static double Arm(Vector3d p, int s)
    {
        Vector3d el = Elbow(s), way = ArmWay(s), wrist = Wrist(s), fist = wrist + way * 0.050;
        double d = Rod(p, el - way * 0.02, wrist, 0.046, 0.030);
        d = Join(d, Egg(p, fist, 0.032, 0.048, 0.055), 0.02);
        // swollen fingers
        for (int i = -1; i <= 1; i++)
            d = Join(d, Rod(p, fist + new Vector3d(0, 0.026 * i, -0.01), fist + way * 0.090 + new Vector3d(-0.012 * s, 0.033 * i + 0.012, 0), 0.018, 0.010), 0.008);
        return Join(d, Rod(p, fist + new Vector3d(0, 0.03, 0.02), fist + new Vector3d(-0.042 * s, 0.062, -0.040), 0.019, 0.011), 0.01);
    }

    private static double Leg(Vector3d p, int s)
    {
        Vector3d knee = Knee(s), ankle = Ankle(s);
        double d = Join(Rod(p, Hip(s), knee, 0.088, 0.058), Rod(p, knee, ankle, 0.056, 0.036), 0.02);
        d = Join(d, Egg(p, knee + (ankle - knee) * 0.28 + new Vector3d(0, -0.012, 0), 0.052, 0.060, 0.095), 0.03);
        // a bare foot with its toes
        d = Join(d, Rod(p, ankle + new Vector3d(0, -0.020, -0.035), ankle + new Vector3d(0.006 * s, 0.115, -0.055), 0.048, 0.040), 0.02);
        for (int i = -1; i <= 1; i++)
            d = Join(d, Rod(p, ankle + new Vector3d(0.026 * i, 0.110, -0.060), ankle + new Vector3d(0.032 * i, 0.160, -0.066), 0.018, 0.013), 0.008);
        return Math.Max(d, 0.004 - p.z);
    }

    // ---------------------------------------------------------------- meshing

    private static readonly Colorf Rag = new(0.072f, 0.100f, 0.085f), Rag2 = new(0.055f, 0.080f, 0.068f), Skin = new(0.170f, 0.225f, 0.190f),
        Wet = new(0.016f, 0.024f, 0.020f);

    private static List<HunterBody.Part>? made;

    /// <summary>The figure as stored in Characters/drowned/figure.bin, so that the game need not make it.</summary>
    public static IReadOnlyList<HunterBody.Part> Parts => made ??= Stored() ?? Build();

    private static List<HunterBody.Part>? Stored()
    {
        using var stream = typeof(DrownedBody).Assembly.GetManifestResourceStream("drowned.figure");
        return stream == null ? null : HunterBody.Read(stream);
    }

    /// <summary>After a change here: run the game once with <c>-- --bake-drowned=src/LanternLane.Vigil.Godot/Characters/drowned/figure.bin</c>.</summary>
    public static List<HunterBody.Part> Build()
    {
        var jobs = new List<Func<HunterBody.Part>>();

        void Add(string name, Colorf colour, Func<Vector3d, double> f, Vector3d low, Vector3d high, int triangles, params int[] bones) => jobs.Add(() =>
        {
            var mesh = HunterBody.Facets(f, low, high, triangles);
            var (bone, weight) = Skinning.Weights(mesh, Rest, bones, name is "sleeve" or "arm" or "leg" ? 8 : 1);
            return new HunterBody.Part(name, null, 0, colour, mesh, bone, weight);
        });

        var smock = new List<int> { Pelvis, Belly, Chest };
        for (int i = 0; i < 12; i++) smock.Add(SkirtUpper + i);
        Add("smock", Rag, Smock, new(-0.42, -0.34, 0.14), new(0.42, 0.34, 1.50), 3600, smock.ToArray());
        Add("face", Skin, Face, new(-0.13, -0.11, 1.30), new(0.13, 0.16, 1.72), 800, Head);
        Add("hair", Wet, Hair, new(-0.20, -0.22, 0.96), new(0.20, 0.17, 1.76), 1300, Head);
        foreach (int k in new[] { 0, 1 })
        {
            int s = k == 0 ? -1 : 1, arm = k == 0 ? ArmL : ArmR, leg = k == 0 ? LegL : LegR;
            Vector3d shoulder = Shoulder(s), wrist = Wrist(s), elbow = Elbow(s), tip = wrist + ArmWay(s) * 0.16;
            Vector3d Low(Vector3d a, Vector3d b, double m) => new(Math.Min(a.x, b.x) - m, -0.12, Math.Min(a.z, b.z) - m);
            Vector3d High(Vector3d a, Vector3d b, double m) => new(Math.Max(a.x, b.x) + m, 0.13, Math.Max(a.z, b.z) + m);
            var cuff = elbow + ArmWay(s) * 0.16;
            Add("sleeve", Rag2, p => Sleeve(p, s), Low(shoulder, cuff, 0.12), High(shoulder, cuff, 0.10), 520, Chest, arm, arm + 1);
            Add("arm", Skin, p => Arm(p, s), Low(elbow, tip, 0.08), High(elbow, tip, 0.08), 520, arm + 1, arm + 2);
            Add("leg", Skin, p => Leg(p, s), new(0.12 * s - 0.11, -0.11, 0.0), new(0.12 * s + 0.11, 0.21, 1.02), 560, Pelvis, leg, leg + 1, leg + 2);
        }
        var parts = new HunterBody.Part[jobs.Count];
        Parallel.For(0, jobs.Count, i => parts[i] = jobs[i]());
        return parts.ToList();
    }
}
