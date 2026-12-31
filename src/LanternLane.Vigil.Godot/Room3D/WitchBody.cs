using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The small witch's body after docs/vigil/turnarounds/witch.jpg, made as the hunter's is (<see cref="HunterBody"/>). Coordinates are
/// (right, forward, up) in metres, standing with arms a little apart. About 1.5 m to the tip of the hat.
/// </summary>
public static class WitchBody
{
    public const int Pelvis = 0, Belly = 1, Chest = 2, Head = 3, ArmL = 4, ArmR = 7, LegL = 10, LegR = 13, SkirtUpper = 16, SkirtLower = 22, BoneCount = 28;
    public static readonly double[] Strips = { -0.83, -0.50, -0.17, 0.17, 0.50, 0.83 };

    public const double Waist = 0.80, Hem = 0.34, WaistRound = 0.112, HemRound = 0.215, Wide = 1.10, Deep = 0.82, UpperArm = 0.22, Forearm = 0.21;

    public static Vector3d Shoulder(int side) => new(0.135 * side, 0, 1.015);
    public static Vector3d ArmWay(int side) => new Vector3d(0.27 * side, 0, -0.963).Normalized;
    public static Vector3d Elbow(int side) => Shoulder(side) + ArmWay(side) * UpperArm;
    public static Vector3d Wrist(int side) => Elbow(side) + ArmWay(side) * Forearm;
    public static Vector3d Hip(int side) => new(0.065 * side, 0, 0.72);
    public static Vector3d Knee(int side) => new(0.075 * side, 0.030, 0.41);
    public static Vector3d Ankle(int side) => new(0.085 * side, 0, 0.085);

    public static Vector3d SkirtRest(double u, double t)
    {
        double a = u * Math.PI, far = WaistRound + (HemRound - WaistRound) * t;
        return new Vector3d(Math.Sin(a) * Wide * far, -Math.Cos(a) * Deep * far, Waist - (Waist - Hem) * t);
    }

    public static readonly (Vector3d Head, Vector3d Tail)[] Rest = MakeRest();

    private static (Vector3d, Vector3d)[] MakeRest()
    {
        var b = new (Vector3d, Vector3d)[BoneCount];
        b[Pelvis] = (new(0, 0, 0.72), new(0, 0, 0.83));
        b[Belly] = (new(0, 0, 0.83), new(0, 0, 0.94));
        b[Chest] = (new(0, 0, 0.94), new(0, 0, 1.07));
        b[Head] = (new(0, 0, 1.08), new(0, 0, 1.40));
        for (int k = 0; k < 2; k++)
        {
            int s = k == 0 ? -1 : 1, arm = k == 0 ? ArmL : ArmR, leg = k == 0 ? LegL : LegR;
            b[arm] = (Shoulder(s), Elbow(s));
            b[arm + 1] = (Elbow(s), Wrist(s));
            b[arm + 2] = (Wrist(s), Wrist(s) + ArmWay(s) * 0.07);
            b[leg] = (Hip(s), Knee(s));
            b[leg + 1] = (Knee(s), Ankle(s));
            b[leg + 2] = (Ankle(s), Ankle(s) + new Vector3d(0, 0.11, -0.04));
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
    private static double Torn(double x) => BellRingerBody.Torn(x);

    private static double Tunic(Vector3d p)
    {
        double d = Rod(p, new(0, 0, 0.75), new(0, 0, 0.83), 0.108, 0.100, 0.78);
        d = Join(d, Rod(p, new(0, 0, 0.83), new(0, 0.004, 0.96), 0.098, 0.118, 0.72), 0.03);
        d = Join(d, Rod(p, new(-0.065, 0, 1.015), new(0.065, 0, 1.015), 0.062, 0.062, 0.90), 0.04);
        double around = Math.Atan2(p.x, p.y);
        return d + 0.004 * Math.Sin(7 * around + 24 * p.z) * Math.Exp(-Math.Pow((p.z - 0.86) / 0.07, 2));
    }

    /// <summary>One tier of the skirt: from the height <paramref name="top"/> down to a torn edge about <paramref name="low"/>.</summary>
    private static double Tier(Vector3d p, double top, double low, double proud, double openAt, double seed)
    {
        double x = p.x / Wide, y = p.y / Deep, around = Math.Atan2(x, y), far = Math.Sqrt(x * x + y * y);
        double t = Math.Clamp((Waist - p.z) / (Waist - Hem), 0, 1.3);
        double fold = Math.Sqrt(t) * (0.012 * Math.Sin(9 * around + seed) + 0.005 * Math.Sin(17 * around));
        double sheet = Math.Abs(far - (WaistRound - 0.006 + proud + (HemRound - WaistRound) * t + fold)) - 0.008;
        double hem = low + 0.040 * Torn(7 * around + seed) + 0.018 * Torn(17 * around + 2 * seed);
        double open = openAt * Math.Max(0.15, t) - Math.Abs(around) * far;
        return Math.Max(Math.Max(sheet, open), Math.Max(p.z - top, hem - p.z));
    }

    private static double Skirt(Vector3d p) => Math.Min(Tier(p, Waist + 0.02, 0.52, 0.010, 0.115, 0.5), Tier(p, 0.62, 0.375, -0.008, 0, 2.3));

    /// <summary>The linen under the open front of the skirt.</summary>
    private static double Apron(Vector3d p) => Math.Max(Tier(p, Waist + 0.01, 0.48, -0.004, 0, 1.4), Math.Max(Math.Abs(p.x) - 0.085, -p.y));

    private static double Cape(Vector3d p)
    {
        double around = Math.Atan2(p.x, p.y), t = Math.Clamp((1.105 - p.z) / 0.19, 0, 1.4);
        double wx = 0.055 + 0.150 * Math.Sqrt(t), wy = 0.052 + 0.068 * Math.Sqrt(t) + 0.006 * t * Math.Sin(7 * around);
        double far = Math.Sqrt(p.x * p.x / (wx * wx) + p.y * p.y / (wy * wy));
        double sheet = Math.Abs(far - 1) * Math.Min(wx, wy) - 0.008;
        double hem = 0.925 + 0.022 * Torn(8 * around) + 0.010 * Torn(19 * around + 1) + 0.020 * Math.Pow(Math.Sin(around), 2);
        double open = (0.055 * t - Math.Abs(around) * 0.12);
        double cape = Math.Max(Math.Max(sheet, open), Math.Max(hem - p.z, p.z - 1.105));
        // the hood folded back
        double fold = Join(Egg(p, new(0, -0.095, 1.055), 0.100, 0.055, 0.050), Rod(p, new(0, -0.10, 1.04), new(0, -0.115, 0.975), 0.040, 0.006), 0.03);
        return Join(cape, fold, 0.015);
    }

    private static double Sleeve(Vector3d p, int s)
    {
        Vector3d sh = Shoulder(s), el = Elbow(s), way = ArmWay(s), roll = el + way * 0.055;
        double d = Join(Rod(p, sh - way * 0.01, el, 0.048, 0.040), Rod(p, el, roll, 0.042, 0.038), 0.02);
        // the turned-up end
        return Join(d, Rod(p, roll - way * 0.030, roll + way * 0.008, 0.047, 0.047), 0.006);
    }

    private static double Hand(Vector3d p, int s)
    {
        Vector3d el = Elbow(s), way = ArmWay(s), wrist = Wrist(s), fist = wrist + way * 0.038;
        double d = Rod(p, el, wrist, 0.030, 0.019);
        d = Join(d, Egg(p, fist, 0.020, 0.030, 0.035), 0.012);
        for (int i = -1; i <= 1; i++)
            d = Join(d, Rod(p, fist + new Vector3d(0, 0.015 * i, -0.008), fist + way * 0.050 + new Vector3d(-0.008 * s, 0.018 * i + 0.006, 0), 0.010, 0.007), 0.005);
        return Join(d, Rod(p, fist + new Vector3d(0, 0.020, 0.012), fist + new Vector3d(-0.026 * s, 0.038, -0.022), 0.011, 0.007), 0.006);
    }

    private static double Cuff(Vector3d p, int s)
    {
        Vector3d way = ArmWay(s), wrist = Wrist(s);
        double d = Rod(p, wrist - way * 0.065, wrist - way * 0.005, 0.031, 0.027);
        return d + 0.0025 * Torn((p - wrist).Dot(way) * 320);
    }

    private static double Face(Vector3d p)
    {
        var c = new Vector3d(0, 0.006, 1.195);
        double d = Egg(p, c, 0.084, 0.086, 0.098);
        d = Join(d, Egg(p, c + new Vector3d(0, 0.038, -0.052), 0.042, 0.040, 0.036), 0.035);
        d = Join(d, Rod(p, c + new Vector3d(0, 0.082, 0.004), c + new Vector3d(0, 0.096, -0.028), 0.006, 0.011), 0.010);
        return Join(d, Rod(p, new(0, -0.004, 1.04), new(0, 0.004, 1.13), 0.036, 0.034), 0.014);
    }

    private static double Features(Vector3d p)
    {
        double d = double.MaxValue;
        foreach (int s in new[] { -1, 1 })
        {
            d = Math.Min(d, Egg(p, new(0.030 * s, 0.088, 1.196), 0.0125, 0.008, 0.010));
            d = Math.Min(d, Rod(p, new(0.014 * s, 0.093, 1.218), new(0.050 * s, 0.078, 1.222), 0.0045, 0.0035));
        }
        return Math.Min(d, Rod(p, new(-0.017, 0.086, 1.140), new(0.017, 0.086, 1.140), 0.0042, 0.0042));
    }

    private static double Hair(Vector3d p)
    {
        var c = new Vector3d(0, -0.006, 1.205);
        double d = Egg(p, c + new Vector3d(0, -0.008, 0.008), 0.102, 0.105, 0.108);
        // falls to the shoulders, wider at the ends
        d = Join(d, Rod(p, new(0, -0.030, 1.20), new(0, -0.040, 1.10), 0.095, 0.112, 0.75), 0.02);
        double around = Math.Atan2(p.x, p.y);
        d += 0.008 * Math.Sin(23 * around) * Math.Clamp((1.22 - p.z) / 0.1, 0, 1);
        double tips = 1.085 + 0.032 * Torn(11 * around) + 0.014 * Torn(29 * around + 2);
        // open for the face, with a ragged fringe over the forehead
        double fringe = 1.240 + 0.018 * Torn(p.x * 190);
        double open = Math.Min(Math.Min(0.076 - Math.Abs(p.x) + 0.2 * (p.z - 1.2), p.y - 0.02), fringe - p.z);
        return Math.Max(d, Math.Max(open, tips - p.z));
    }

    private static double Hat(Vector3d p)
    {
        double around = Math.Atan2(p.x, p.y), far = Math.Sqrt(p.x * p.x + p.y * p.y);
        double flat = far / (0.238 + 0.008 * Math.Sin(3 * around + 1));
        double brimZ = 1.283 - 0.022 * flat * flat * (0.6 + 0.4 * Math.Cos(2 * around)) + 0.012 * flat * flat * Math.Sin(5 * around) + 0.13 * p.y;
        double brim = Math.Max(Math.Abs(p.z - brimZ) - 0.0085, (flat - 1) * 0.22);
        double crown = Rod(p, new(0, -0.006, 1.29), new(-0.006, -0.012, 1.385), 0.102, 0.063);
        crown = Math.Max(crown, 1.275 - p.z);
        // the crooked tip, over to the witch's left
        crown = Join(crown, Rod(p, new(-0.006, -0.012, 1.385), new(-0.035, -0.018, 1.465), 0.063, 0.032), 0.02);
        crown = Join(crown, Rod(p, new(-0.035, -0.018, 1.465), new(-0.110, -0.022, 1.482), 0.032, 0.018), 0.012);
        crown = Join(crown, Rod(p, new(-0.110, -0.022, 1.482), new(-0.135, -0.022, 1.425), 0.018, 0.004), 0.008);
        return Join(brim, crown, 0.012);
    }

    private static double Band(Vector3d p)
    {
        double far = Math.Sqrt(p.x * p.x + (p.y + 0.006) * (p.y + 0.006));
        return Math.Max(Math.Abs(far - (0.102 - 0.41 * (p.z - 1.29))) - 0.0075, Math.Abs(p.z - (1.312 - 0.02 * p.y / 0.1)) - 0.018);
    }

    private static double Frame(Vector3d p, Vector3d c, double wide, double high)
    {
        double d = double.MaxValue;
        foreach (int s in new[] { -1, 1 })
        {
            d = Math.Min(d, Rod(p, c + new Vector3d(-wide, 0, high * s), c + new Vector3d(wide, 0, high * s), 0.006, 0.006));
            d = Math.Min(d, Rod(p, c + new Vector3d(wide * s, 0, -high), c + new Vector3d(wide * s, 0, high), 0.006, 0.006));
        }
        return d;
    }

    private static double Brass(Vector3d p)
    {
        double d = Frame(p, new(0, 0.105, 1.318), 0.024, 0.018);
        d = Math.Min(d, Frame(p, new(0, 0.094, 0.800), 0.020, 0.016));
        d = Math.Min(d, Egg(p, new(0, 0.096, 1.045), 0.019, 0.010, 0.019));
        return Math.Min(d, Rod(p, new(0.030, 0.108, 0.665), new(0.032, 0.112, 0.640), 0.014, 0.003));
    }

    private static Func<Vector3d, double> Leather()
    {
        double Cloth(Vector3d p) => Math.Min(Tunic(p), Tier(p, Waist + 0.02, 0.52, 0.010, 0, 0.5));
        var lines = new List<(double Thick, Vector3d[] Along)>();
        var belt = new Vector3d[17];
        var slung = new Vector3d[17];
        for (int i = 0; i <= 16; i++)
        {
            double a = i * Math.PI / 8;
            belt[i] = BellRingerBody.On(Cloth, a, Waist, 0.006);
            // the second strap runs down to the pouch on the left hip
            slung[i] = BellRingerBody.On(Cloth, a, 0.755 + 0.035 * Math.Sin(a), 0.006);
        }
        lines.Add((0.016, belt));
        lines.Add((0.011, slung));
        lines.Add((0.011, new[] { BellRingerBody.On(Cloth, 0.15, Waist, 0.012), new Vector3d(0.030, 0.106, 0.665) }));
        var boxed = lines.Select(l => (l.Thick, l.Along, Box: BellRingerBody.Around(l.Along, l.Thick))).ToArray();
        var hung = new Vector3d(-0.150, 0.035, 0.715);
        return p =>
        {
            // the pouch and its flap
            double d = Math.Min(Rod(p, hung + new Vector3d(0, -0.010, 0), hung + new Vector3d(0, 0.025, 0), 0.040, 0.040),
                Rod(p, hung + new Vector3d(-0.012, -0.018, 0.028), hung + new Vector3d(-0.012, 0.032, 0.028), 0.024, 0.024));
            foreach (var (thick, along, box) in boxed)
                if (d > 0 && box.Distance(p) < d || box.Contains(p))
                    for (int i = 0; i + 1 < along.Length; i++) d = Math.Min(d, Rod(p, along[i], along[i + 1], thick, thick));
            return d;
        };
    }

    private static double Leg(Vector3d p, int s) =>
        Join(Rod(p, Hip(s), Knee(s), 0.056, 0.040), Rod(p, Knee(s), Ankle(s) + new Vector3d(0, 0, 0.06), 0.040, 0.027), 0.015);

    private static double Boot(Vector3d p, int s)
    {
        Vector3d knee = Knee(s), ankle = Ankle(s), shin = ankle - knee;
        double d = Rod(p, knee + shin * 0.55, ankle + new Vector3d(0, 0, 0.01), 0.042, 0.036);
        d = Join(d, Rod(p, knee + shin * 0.52, knee + shin * 0.66, 0.053, 0.048), 0.005);
        d = Join(d, Rod(p, ankle + new Vector3d(0, -0.015, -0.035), ankle + new Vector3d(0.006 * s, 0.085, -0.048), 0.045, 0.034), 0.02);
        return Math.Max(d, 0.003 - p.z);
    }

    // ---------------------------------------------------------------- meshing

    private static readonly Colorf Cloak = new(0.180f, 0.160f, 0.205f), Slate = new(0.155f, 0.140f, 0.175f), Shirt = new(0.36f, 0.30f, 0.24f),
        Linen = new(0.25f, 0.22f, 0.16f), Hide = new(0.26f, 0.15f, 0.09f), Gilt = new(0.66f, 0.50f, 0.22f), Flesh = new(0.70f, 0.50f, 0.40f),
        Brown = new(0.105f, 0.070f, 0.052f), Ink = new(0.09f, 0.055f, 0.045f), Olive = new(0.165f, 0.170f, 0.100f);

    private static List<HunterBody.Part>? made;

    /// <summary>The figure as stored in Characters/witch/figure.bin, so that the game need not make it.</summary>
    public static IReadOnlyList<HunterBody.Part> Parts => made ??= Stored() ?? Build();

    private static List<HunterBody.Part>? Stored()
    {
        using var stream = typeof(WitchBody).Assembly.GetManifestResourceStream("witch.figure");
        return stream == null ? null : HunterBody.Read(stream);
    }

    /// <summary>
    /// Make the figure from its shapes. After a change here or in <see cref="Skinning"/>: run the game once with
    /// <c>-- --bake-witch=src/LanternLane.Vigil.Godot/Characters/witch/figure.bin</c>.
    /// </summary>
    public static List<HunterBody.Part> Build()
    {
        var jobs = new List<Func<HunterBody.Part>>();

        void Add(string name, Colorf colour, Func<Vector3d, double> f, Vector3d low, Vector3d high, int triangles, params int[] bones) => jobs.Add(() =>
        {
            var mesh = HunterBody.Facets(f, low, high, triangles);
            var (bone, weight) = Skinning.Weights(mesh, Rest, bones, name is "sleeve" or "leg" or "hand" ? 8 : 1);
            return new HunterBody.Part(name, null, 0, colour, mesh, bone, weight);
        });

        var skirt = new List<int> { Pelvis, Belly };
        for (int i = 0; i < 12; i++) skirt.Add(SkirtUpper + i);
        Add("tunic", Shirt, Tunic, new(-0.16, -0.12, 0.66), new(0.16, 0.12, 1.10), 700, Pelvis, Belly, Chest);
        Add("skirt", Slate, Skirt, new(-0.27, -0.21, 0.30), new(0.27, 0.21, 0.84), 2200, skirt.ToArray());
        Add("apron", Linen, Apron, new(-0.11, 0.0, 0.40), new(0.11, 0.21, 0.83), 250, skirt.ToArray());
        Add("cape", Cloak, Cape, new(-0.23, -0.18, 0.87), new(0.23, 0.15, 1.13), 1000, Chest, ArmL, ArmR);
        Add("face", Flesh, Face, new(-0.10, -0.10, 1.01), new(0.10, 0.12, 1.31), 900, Chest, Head);
        Add("features", Ink, Features, new(-0.06, 0.06, 1.12), new(0.06, 0.11, 1.24), 260, Head);
        Add("hair", Brown, Hair, new(-0.15, -0.14, 1.03), new(0.15, 0.13, 1.33), 1100, Head);
        Add("hat", Cloak, Hat, new(-0.27, -0.27, 1.23), new(0.27, 0.27, 1.52), 1400, Head);
        Add("band", Hide, Band, new(-0.13, -0.13, 1.27), new(0.13, 0.12, 1.36), 200, Head);
        Add("leather", Hide, Leather(), new(-0.21, -0.14, 0.64), new(0.15, 0.14, 0.83), 700, Pelvis, Belly);
        Add("brass", Gilt, Brass, new(-0.05, 0.07, 0.62), new(0.05, 0.12, 1.35), 260, Pelvis, Chest, Head);
        foreach (int k in new[] { 0, 1 })
        {
            int s = k == 0 ? -1 : 1, arm = k == 0 ? ArmL : ArmR, leg = k == 0 ? LegL : LegR;
            Vector3d shoulder = Shoulder(s), wrist = Wrist(s), elbow = Elbow(s);
            Vector3d Low(Vector3d a, Vector3d b, double m) => new(Math.Min(a.x, b.x) - m, -0.08, Math.Min(a.z, b.z) - m);
            Vector3d High(Vector3d a, Vector3d b, double m) => new(Math.Max(a.x, b.x) + m, 0.09, Math.Max(a.z, b.z) + m);
            Add("sleeve", Shirt, p => Sleeve(p, s), Low(shoulder, elbow, 0.13), High(shoulder, elbow, 0.09), 320, Chest, arm, arm + 1);
            Add("hand", Flesh, p => Hand(p, s), Low(elbow, wrist + ArmWay(s) * 0.11, 0.05), High(elbow, wrist, 0.05), 340, arm + 1, arm + 2);
            Add("cuff", Hide, p => Cuff(p, s), Low(elbow, wrist, 0.05), High(elbow, wrist, 0.05), 160, arm + 1);
            Add("leg", Olive, p => Leg(p, s), new(0.08 * s - 0.08, -0.07, 0.11), new(0.08 * s + 0.08, 0.10, 0.80), 260, Pelvis, leg, leg + 1);
            Add("boot", Hide, p => Boot(p, s), new(0.085 * s - 0.08, -0.08, 0.0), new(0.085 * s + 0.08, 0.14, 0.29), 420, leg + 1, leg + 2);
        }
        var parts = new HunterBody.Part[jobs.Count];
        Parallel.For(0, jobs.Count, i => parts[i] = jobs[i]());
        return parts.ToList();
    }
}
