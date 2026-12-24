using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The body of the hunter as it is made once, standing with arms and legs a little apart. Coordinates are (right, forward, up) in metres.
/// Each part is a field of distances, rounded shapes joined softly, meshed by marching cubes and brought down to large facets by the
/// reducer of geometry3Sharp; the bones get their pull on it from <see cref="Skinning"/>.
/// </summary>
public static class HunterBody
{
    public const double Belt = 0.68, CoatLong = 0.46;
    // the skirt: half as wide as deep times these, at the belt and how much more at the hem
    public const double SkirtWaist = 0.165, SkirtFlare = 0.060, SkirtWide = 1.10, SkirtDeep = 0.76;
    internal const double Cell = 0.009;

    // the bones
    public const int Pelvis = 0, Belly = 1, Chest = 2, Neck = 3, Head = 4, ArmL = 5, ArmR = 8, LegL = 11, LegR = 14, CoatUpper = 17, CoatLower = 23, Hat = 29, BoneCount = 30;

    /// <summary>Where the six strips of the skirt hang, -1 to 1 around the hips; 0 is the back.</summary>
    public static readonly double[] Strips = { -0.83, -0.50, -0.17, 0.17, 0.50, 0.83 };

    public sealed record Part(string Name, string? Picture, float Tint, Colorf Colour, DMesh3 Mesh, int[] Bone, float[] Weight);

    private static List<Part>? made;

    // The shapes are laid out with a big head and short legs; these heights and widths bring them to the proportions of the sheet.
    private static readonly (double From, double To)[] Heights = { (0, 0), (0.075, 0.085), (0.358, 0.45), (0.64, 0.79), (0.68, 0.88), (0.90, 1.06), (1.10, 1.23), (1.22, 1.32) };
    private const double HeadHigh = 0.70, HeadWide = 0.84;

    /// <summary>A height of the layout as a height of the finished figure.</summary>
    public static double Height(double z)
    {
        var last = Heights[^1];
        if (z >= last.From) return last.To + (z - last.From) * HeadHigh;
        int i = 1;
        while (z > Heights[i].From) i++;
        var (a, b) = (Heights[i - 1], Heights[i]);
        return a.To + (b.To - a.To) * (z - a.From) / (b.From - a.From);
    }

    private static Vector3d Fit(Vector3d p, bool head) => new(p.x * (head ? HeadWide : 1), p.y * (head ? HeadWide : 1), Height(p.z));

    /// <summary>A point of the skirt at rest: <paramref name="u"/> around, <paramref name="t"/> from belt (0) to hem (1).</summary>
    public static Vector3d SkirtRest(double u, double t)
    {
        double a = u * Math.PI * (0.95 - 0.07 * t), far = SkirtWaist + SkirtFlare * t;
        return new Vector3d(Math.Sin(a) * SkirtWide * far, -Math.Cos(a) * SkirtDeep * far, Belt - CoatLong * t);
    }

    public static Vector3d Shoulder(int side) => new(0.19 * side, 0, 1.10);
    public static Vector3d ArmWay(int side) => new Vector3d(0.22 * side, 0, -0.975).Normalized;
    public static Vector3d Elbow(int side) => Shoulder(side) + ArmWay(side) * ArmHalf;
    public static Vector3d Fist(int side) => Elbow(side) + ArmWay(side) * ArmHalf;
    public const double ArmHalf = 0.28, Thigh = 0.35, Shin = 0.37;
    public static Vector3d Hip(int side) => new(0.085 * side, 0, 0.64);
    public static Vector3d Knee(int side) => new(0.112 * side, 0.030, 0.358);
    public static Vector3d Ankle(int side) => new(0.132 * side, 0, 0.075);

    /// <summary>The bones in the layout the shapes are made in.</summary>
    public static readonly (Vector3d Head, Vector3d Tail)[] Layout = MakeRest();

    /// <summary>The bones as they stand in the finished figure.</summary>
    public static readonly (Vector3d Head, Vector3d Tail)[] Rest = Layout.Select((b, i) => (Fit(b.Head, i is Head or Hat), Fit(b.Tail, i is Head or Hat))).ToArray();

    private static (Vector3d, Vector3d)[] MakeRest()
    {
        var b = new (Vector3d, Vector3d)[BoneCount];
        b[Pelvis] = (new(0, 0, 0.60), new(0, 0, 0.75));
        b[Belly] = (new(0, 0, 0.75), new(0, 0, 0.90));
        b[Chest] = (new(0, 0, 0.90), new(0, 0, 1.17));
        b[Neck] = (new(0, 0, 1.17), new(0, 0, 1.27));
        b[Head] = (new(0, 0.012, 1.27), new(0, 0.012, 1.50));
        // the hat rides the head on a spring of its own
        b[Hat] = b[Head];
        for (int k = 0; k < 2; k++)
        {
            int s = k == 0 ? -1 : 1, arm = k == 0 ? ArmL : ArmR, leg = k == 0 ? LegL : LegR;
            var wrist = Elbow(s) + ArmWay(s) * 0.22;
            b[arm] = (Shoulder(s), Elbow(s));
            b[arm + 1] = (Elbow(s), wrist);
            b[arm + 2] = (wrist, Fist(s) + ArmWay(s) * 0.03);
            b[leg] = (Hip(s), Knee(s));
            b[leg + 1] = (Knee(s), Ankle(s));
            b[leg + 2] = (Ankle(s), Ankle(s) + new Vector3d(0, 0.15, -0.04));
        }
        for (int i = 0; i < Strips.Length; i++)
        {
            b[CoatUpper + i] = (SkirtRest(Strips[i], 0), SkirtRest(Strips[i], 0.5));
            b[CoatLower + i] = (SkirtRest(Strips[i], 0.5), SkirtRest(Strips[i], 1));
        }
        return b;
    }

    // ---------------------------------------------------------------- fields: distance to the surface, negative inside

    private sealed class Field(Func<Vector3d, double> f, AxisAlignedBox3d box) : BoundedImplicitFunction3d
    {
        public double Value(ref Vector3d p) => f(p);
        public AxisAlignedBox3d Bounds() => box;
    }

    /// <summary>
    /// Union with a fillet of about <paramref name="k"/> metres. ImplicitSmoothUnion3d of the library cannot do this: its zero surface is
    /// that of the plain union, so the crease stays.
    /// </summary>
    internal static double Join(double a, double b, double k)
    {
        double h = Math.Max(k - Math.Abs(a - b), 0) / k;
        return Math.Min(a, b) - h * h * k * 0.25;
    }

    /// <summary>A rod with round ends that gets thinner; the library has no such shape. <paramref name="deep"/> flattens it front to back.</summary>
    internal static double Rod(Vector3d p, Vector3d a, Vector3d b, double ra, double rb, double deep = 1)
    {
        p.y /= deep;
        a.y /= deep;
        b.y /= deep;
        var d = b - a;
        double t = Math.Clamp((p - a).Dot(d) / d.LengthSquared, 0, 1);
        return (p - a - d * t).Length - (ra + (rb - ra) * t);
    }

    internal static double Egg(Vector3d p, Vector3d c, double rx, double ry, double rz)
    {
        var q = p - c;
        double k = Math.Sqrt(q.x * q.x / (rx * rx) + q.y * q.y / (ry * ry) + q.z * q.z / (rz * rz));
        return (k - 1) * Math.Min(rx, Math.Min(ry, rz));
    }

    private static double Torso(Vector3d p)
    {
        double d = Rod(p, new(0, 0, 0.60), new(0, 0, 0.76), 0.146, 0.146, 0.78);
        d = Join(d, Rod(p, new(0, 0, 0.76), new(0, 0.004, 0.98), 0.146, 0.176, 0.70), 0.05);
        d = Join(d, Rod(p, new(-0.075, 0, 1.075), new(0.075, 0, 1.075), 0.092, 0.092, 0.92), 0.06);
        d = Join(d, Rod(p, new(0, 0, 1.06), new(0, 0, 1.19), 0.105, 0.060), 0.05);
        // the two lapels folded back, and the edge of the coat down the front
        foreach (int s in new[] { -1, 1 })
        {
            d = Join(d, Rod(p, new(0.050 * s, 0.075, 1.185), new(0.100 * s, 0.122, 1.050), 0.026, 0.030), 0.008);
            d = Join(d, Rod(p, new(0.100 * s, 0.122, 1.050), new(0.022 * s, 0.122, 0.900), 0.030, 0.012), 0.008);
            d = Join(d, Rod(p, new(0.022 * s, 0.112, 0.900), new(0.020 * s, 0.112, 0.690), 0.012, 0.012), 0.006);
        }
        return d;
    }

    private static double Skirt(Vector3d p)
    {
        double x = p.x / SkirtWide, y = p.y / SkirtDeep, around = Math.Atan2(x, -y), far = Math.Sqrt(x * x + y * y);
        double t = Math.Clamp((Belt - p.z) / CoatLong, 0, 1.2);
        // folds that deepen towards the hem, and a hem that is nowhere quite level
        double fold = t * (0.017 * Math.Sin(11 * around) + 0.007 * Math.Sin(23 * around + 2));
        double sheet = Math.Abs(far - (SkirtWaist + SkirtFlare * t + fold)) - 0.012;
        double hem = Belt - CoatLong * (1 + 0.045 * Math.Sin(5 * around + 1) + 0.035 * Math.Sin(13 * around) + 0.05 * Math.Pow(Math.Cos(around / 2), 8));
        double open = (Math.Abs(around) - Math.PI * (0.95 - 0.13 * t)) * far;
        double slit = (Math.PI * 0.05 * Math.Max(0, t - 0.35) - Math.Abs(around)) * far;
        return Math.Max(Math.Max(sheet, Math.Max(open, slit)), Math.Max(p.z - (Belt + 0.03), hem - p.z));
    }

    private static double Cape(Vector3d p)
    {
        double around = Math.Atan2(p.x, p.y), t = Math.Clamp((1.215 - p.z) / 0.215, 0, 1.3);
        double wx = 0.085 + 0.192 * Math.Sqrt(t), wy = 0.075 + 0.075 * Math.Sqrt(t) + 0.008 * t * Math.Sin(7 * around);
        double far = Math.Sqrt(p.x * p.x / (wx * wx) + p.y * p.y / (wy * wy));
        double sheet = Math.Abs(far - 1) * Math.Min(wx, wy) - 0.011;
        double hem = 1.000 - 0.020 * Math.Pow(Math.Cos(around), 2) - 0.010 * Math.Sin(5 * around + 0.6) + 0.035 * Math.Pow(Math.Sin(around), 2);
        double open = (0.30 * t - Math.Abs(around)) * Math.Sqrt(p.x * p.x + p.y * p.y);
        double cape = Math.Max(Math.Max(sheet, open), Math.Max(hem - p.z, p.z - 1.215));

        // the collar stands up, high at the back, open in front
        double high = 1.215 + 0.058 - 0.035 * Math.Max(0, Math.Cos(around)), lift = Math.Clamp((p.z - 1.185) / 0.10, 0, 1.2);
        double rx = 0.078 + 0.040 * lift, ry = 0.074 + 0.020 * lift, out_ = Math.Sqrt(p.x * p.x / (rx * rx) + p.y * p.y / (ry * ry));
        double collar = Math.Max(Math.Abs(out_ - 1) * ry - 0.010, Math.Max(1.175 - p.z, p.z - high));
        collar = Math.Max(collar, (0.62 - Math.Abs(around)) * Math.Sqrt(p.x * p.x + p.y * p.y));
        return Join(cape, collar, 0.015);
    }

    // The limbs have a man's measures with the cloth on them: for this height a forearm narrows from 4 to under 3 cm in radius, a thigh
    // from 7 cm to 5 at the knee. Thicker reads as balloons from the side.
    private static double Sleeve(Vector3d p, int s)
    {
        Vector3d sh = Shoulder(s), el = Elbow(s), way = ArmWay(s);
        double d = Join(Rod(p, sh + way * 0.012, el, 0.046, 0.043), Rod(p, el, el + way * 0.185, 0.043, 0.033), 0.02);
        // the cloth sags behind and below the elbow, and lies in two folds in its crook
        var back = new Vector3d(0, -0.022, 0);
        d = Join(d, Rod(p, el - way * 0.050 + back, el + way * 0.060 + back * 1.3, 0.026, 0.020), 0.020);
        var front = new Vector3d(0, 0.036, 0);
        foreach (double at in new[] { -0.020, 0.022 })
            d = Join(d, Rod(p, el + way * at + front + new Vector3d(-0.028 * s, -0.008, 0), el + way * at + front + new Vector3d(0.022 * s, -0.008, 0), 0.011, 0.008), 0.005);
        // the turned-back cuff, open and wider than the wrist in it
        return Join(d, Rod(p, el + way * 0.170, el + way * 0.212, 0.043, 0.048), 0.003);
    }

    /// <summary>A gloved hand closed round a grip that points ahead: the palm towards the thigh, four fingers curled under, the thumb in front.</summary>
    private static double Glove(Vector3d p, int s)
    {
        Vector3d el = Elbow(s), way = ArmWay(s), fist = Fist(s), inward = new(-s, 0, 0);
        double d = Rod(p, el + way * 0.190, fist - way * 0.040, 0.026, 0.025);
        d = Join(d, Egg(p, fist - way * 0.012 - inward * 0.008, 0.026, 0.041, 0.048), 0.012);
        for (int i = 0; i < 4; i++)
        {
            var at = new Vector3d(0, 0.027 - 0.018 * i, 0);
            var knuckle = fist + at + way * 0.022 - inward * 0.010;
            var tip = fist + at + way * 0.026 + inward * 0.024;
            double finger = Join(Rod(p, knuckle, tip, 0.015, 0.013), Rod(p, tip, tip - way * 0.024, 0.013, 0.012), 0.004);
            d = Join(d, finger, 0.002);
        }
        var thumb = fist - way * 0.030 + new Vector3d(0, 0.030, 0);
        var over = fist + way * 0.006 + inward * 0.026 + new Vector3d(0, 0.052, 0);
        return Join(d, Rod(p, thumb, over, 0.019, 0.013), 0.005);
    }

    private static double Leg(Vector3d p, int s) =>
        Join(Rod(p, Hip(s) + new Vector3d(0, 0, 0.02), Knee(s), 0.074, 0.050), Rod(p, Knee(s), Ankle(s) + new Vector3d(0, 0, 0.08), 0.049, 0.040), 0.02);

    private static double Boot(Vector3d p, int s)
    {
        Vector3d knee = Knee(s), ankle = Ankle(s), shin = ankle - knee;
        // the shaft follows the calf down to a narrow ankle
        double d = Join(Rod(p, knee + shin * 0.22, knee + shin * 0.42, 0.055, 0.058), Rod(p, knee + shin * 0.42, ankle + new Vector3d(0, 0, 0.012), 0.058, 0.040), 0.02);
        // a turned-down cuff that stands off the leg
        d = Join(d, Rod(p, knee + shin * 0.17, knee + shin * 0.29, 0.070, 0.064), 0.002);
        // the foot with a rounded toe, on a heel and a sole with the arch open between them
        var toe = new Vector3d(ankle.x + 0.008 * s, ankle.y + 0.118, 0.034);
        d = Join(d, Rod(p, ankle + new Vector3d(0, -0.012, -0.030), toe, 0.042, 0.032), 0.022);
        d = Join(d, Block(p, new(ankle.x, ankle.y - 0.026, 0.022), new(0.040, 0.036, 0.022), 0.008), 0.006);
        var sole = new Vector3d(ankle.x + 0.006 * s, ankle.y + 0.094, 0.012);
        d = Join(d, Block(p, sole, new(0.042, 0.056, 0.012), 0.010), 0.004);
        d = Math.Max(d, -Block(p, new(ankle.x, ankle.y + 0.024, 0.000), new(0.070, 0.016, 0.017), 0.006));
        return Math.Max(d, 0.002 - p.z);
    }

    private static double Skull(Vector3d p)
    {
        var c = new Vector3d(0, 0.012, 1.345);
        double d = Egg(p, c + new Vector3d(0, -0.004, 0.012), 0.076, 0.086, 0.090);
        d = Join(d, Rod(p, c + new Vector3d(-0.028, 0.030, -0.050), c + new Vector3d(0.028, 0.030, -0.050), 0.040, 0.040), 0.035);
        d = Join(d, Egg(p, c + new Vector3d(0, 0.062, -0.075), 0.028, 0.022, 0.022), 0.020);
        d = Join(d, Rod(p, c + new Vector3d(-0.042, 0.066, 0.030), c + new Vector3d(0.042, 0.066, 0.030), 0.016, 0.016), 0.012);
        foreach (int s in new[] { -1, 1 })
        {
            d = Math.Max(d, -Egg(p, c + new Vector3d(0.031 * s, 0.092, 0.008), 0.019, 0.018, 0.012));
            d = Join(d, Egg(p, c + new Vector3d(0.080 * s, -0.008, -0.005), 0.012, 0.022, 0.028), 0.008);
        }
        d = Join(d, Rod(p, c + new Vector3d(0, 0.080, 0.022), c + new Vector3d(0, 0.104, -0.022), 0.009, 0.015), 0.008);
        return Join(d, Rod(p, new(0, -0.004, 1.17), new(0, 0.004, 1.31), 0.047, 0.045), 0.020);
    }

    private static double Hair(Vector3d p)
    {
        double d = Egg(p, new(0, -0.004, 1.348), 0.087, 0.095, 0.098);
        return Math.Max(d, Math.Max(p.y - (0.012 + 0.6 * (p.z - 1.37) + 0.015 * Math.Sin(p.x * 160)), 1.265 + 0.012 * Math.Sin(p.x * 120) - p.z));
    }

    private static double HatShape(Vector3d p)
    {
        double x = p.x, y = p.y - 0.012, around = Math.Atan2(x, y), side = Math.Pow(Math.Sin(around), 2);
        // the brim curls up at the sides and dips in front and behind
        double flat = Math.Sqrt(x * x / (0.212 * 0.212) + y * y / (0.240 * 0.240));
        double brimZ = 1.400 + Math.Min(1, flat * flat) * (0.040 * side - 0.022 * (1 - side)) - 0.06 * y * (1 - side);
        double brim = Math.Max(Math.Abs(p.z - brimZ) - 0.009, (flat - 1) * 0.20);
        // the crown: narrower at the top, pinched in front, with a fold along it
        double up = Math.Clamp((p.z - 1.40) / 0.15, 0, 1);
        double pinch = 1 - 0.28 * up * Math.Max(0, y) / 0.09;
        double rx = (0.096 - 0.020 * up) * pinch, ry = 0.106 - 0.018 * up;
        double wall = (Math.Sqrt(x * x / (rx * rx) + y * y / (ry * ry)) - 1) * rx;
        double top = 1.548 - 0.030 * Math.Exp(-x * x / 0.0006) - 0.05 * y;
        double crown = Math.Max(Math.Max(wall, p.z - top), 1.39 - p.z);
        return Join(brim, crown, 0.012);
    }

    private static double Band(Vector3d p)
    {
        double x = p.x, y = p.y - 0.012;
        double wall = Math.Abs(Math.Sqrt(x * x / (0.097 * 0.097) + y * y / (0.107 * 0.107)) - 1) * 0.097 - 0.008;
        return Math.Max(wall, Math.Abs(p.z - (1.405 - 0.03 * y)) - 0.016);
    }

    private static double Scarf(Vector3d p)
    {
        double d = double.MaxValue;
        // two turns round the neck and the ends tucked into the coat
        for (int i = 0; i < 2; i++)
        {
            double z = 1.180 + 0.030 * i + 0.012 * p.y / 0.07 * (i == 0 ? -1 : 0.4);
            double ring = Math.Sqrt(p.x * p.x + p.y * p.y * 1.05) - (0.062 - 0.006 * i);
            d = Join(d == double.MaxValue ? 1 : d, Math.Sqrt(ring * ring + (p.z - z) * (p.z - z)) - 0.021, 0.008);
        }
        d = Join(d, Rod(p, new(0, 0.070, 1.170), new(0.006, 0.118, 1.095), 0.030, 0.034, 0.9), 0.015);
        return Join(d, Rod(p, new(0.006, 0.118, 1.105), new(-0.004, 0.142, 1.030), 0.034, 0.010, 0.9), 0.012);
    }

    private static double Block(Vector3d p, Vector3d c, Vector3d half, double round)
    {
        var q = new Vector3d(Math.Abs(p.x - c.x), Math.Abs(p.y - c.y), Math.Abs(p.z - c.z)) - half + round * Vector3d.One;
        var out_ = new Vector3d(Math.Max(q.x, 0), Math.Max(q.y, 0), Math.Max(q.z, 0));
        return out_.Length + Math.Min(Math.Max(q.x, Math.Max(q.y, q.z)), 0) - round;
    }

    /// <summary>Four sacks of salt at the back, two pouches in front, two holsters at the hips. Heights are those of the layout, where the belt is narrow.</summary>
    private static double Bags(Vector3d p)
    {
        double d = double.MaxValue;
        for (int i = 0; i < 4; i++)
        {
            double x = (i - 1.5) * 0.072;
            var sack = Join(Egg(p, new(x, -0.148, 0.652), 0.037, 0.036, 0.022), Rod(p, new(x, -0.140, 0.668), new(x, -0.136, 0.684), 0.016, 0.022), 0.012);
            d = Math.Min(d, sack);
        }
        foreach (int s in new[] { -1, 1 })
        {
            d = Math.Min(d, Block(p, new(0.108 * s, 0.122, 0.668), new(0.036, 0.022, 0.016), 0.010));
            d = Math.Min(d, Block(p, new(0.184 * s, 0.030, 0.615), new(0.022, 0.036, 0.030), 0.012));
        }
        return d;
    }

    // ---------------------------------------------------------------- meshing

    internal static DMesh3 Facets(Func<Vector3d, double> f, Vector3d low, Vector3d high, int triangles, double cell = Cell)
    {
        var box = new AxisAlignedBox3d(low - 0.02 * Vector3d.One, high + 0.02 * Vector3d.One);
        var cubes = new MarchingCubes { Implicit = new Field(f, box), Bounds = box, CubeSize = cell, RootMode = MarchingCubes.RootfindingModes.LerpSteps, ParallelCompute = false };
        cubes.Generate();
        var reducer = new Reducer(cubes.Mesh);
        reducer.ReduceToTriangleCount(triangles);
        if (!cubes.Mesh.IsClosed()) Console.Error.WriteLine($"HunterBody: a part is open ({f.Method.Name}), its box is too small");
        return new DMesh3(cubes.Mesh, true);
    }

    /// <summary>The figure at rest as an OBJ, one object for each part.</summary>
    public static string Obj()
    {
        var text = new System.Text.StringBuilder();
        var c = System.Globalization.CultureInfo.InvariantCulture;
        int at = 1;
        foreach (var part in Parts)
        {
            text.Append("o ").AppendLine(part.Name);
            foreach (var v in part.Mesh.Vertices()) text.AppendLine(string.Create(c, $"v {v.x} {v.y} {v.z}"));
            foreach (var t in part.Mesh.Triangles()) text.AppendLine($"f {t.a + at} {t.b + at} {t.c + at}");
            at += part.Mesh.VertexCount;
        }
        return text.ToString();
    }

    /// <summary>The figure as stored in Characters/hunter/figure.bin, so that the game need not make it.</summary>
    public static IReadOnlyList<Part> Parts => made ??= Stored() ?? Build();

    private static List<Part>? Stored()
    {
        using var stream = typeof(HunterBody).Assembly.GetManifestResourceStream("hunter.figure");
        return stream == null ? null : Read(stream);
    }

    /// <summary>
    /// Make the figure from its shapes. This takes a few seconds; the game reads the stored one. After a change here or in
    /// <see cref="Skinning"/>: run the game once with <c>-- --bake-figure=src/LanternLane.Vigil.Godot/Characters/hunter/figure.bin</c>.
    /// </summary>
    public static List<Part> Build()
    {
            var jobs = new List<Func<Part>>();
            var grey = new Colorf(0.6f, 0.6f, 0.6f);

            // a sleeve bends at a crease, not along its length: more heat from the bones makes their reach shorter
            void Add(string name, string? picture, float tint, Colorf colour, Func<DMesh3> make, params int[] bones) => jobs.Add(() =>
            {
                var mesh = make();
                bool head = bones.Contains(Head) || bones.Contains(Hat);
                foreach (int v in mesh.VertexIndices()) mesh.SetVertex(v, Fit(mesh.GetVertex(v), head));
                var (bone, weight) = Skinning.Weights(mesh, Rest, bones, name is "sleeve" or "leg" ? 8 : 1);
                return new Part(name, picture, tint, colour, mesh, bone, weight);
            });

            var coatBones = new List<int> { Pelvis, Belly, Chest };
            for (int i = 0; i < 12; i++) coatBones.Add(CoatUpper + i);
            Add("coat", "coat-leather", 0.60f, grey, () => Facets(p => Join(Torso(p), Skirt(p), 0.02), new(-0.40, -0.36, 0.10), new(0.40, 0.36, 1.24), 3800), coatBones.ToArray());
            Add("cape", "coat-leather", 0.68f, grey, () => Facets(Cape, new(-0.36, -0.24, 0.96), new(0.36, 0.24, 1.31), 1400), Chest, Neck, ArmL, ArmR);
            foreach (int k in new[] { 0, 1 })
            {
                int s = k == 0 ? -1 : 1, arm = k == 0 ? ArmL : ArmR, leg = k == 0 ? LegL : LegR;
                var fist = Fist(s);
                var shoulder = Shoulder(s);
                Add("sleeve", "coat-leather", 0.58f, grey, () => Facets(p => Sleeve(p, s), new(Math.Min(shoulder.x, fist.x) - 0.09, -0.09, fist.z - 0.02), new(Math.Max(shoulder.x, fist.x) + 0.09, 0.09, 1.20), 520), Chest, arm, arm + 1);
                Add("glove", "coat-leather", 0.36f, grey, () => Facets(p => Glove(p, s), fist - 0.14 * Vector3d.One, fist + 0.14 * Vector3d.One, 700, 0.005), arm + 1, arm + 2);
                Add("leg", "trousers-cloth", 0.60f, grey, () => Facets(p => Leg(p, s), new(0.11 * s - 0.11, -0.11, 0.08), new(0.11 * s + 0.11, 0.12, 0.76), 420), Pelvis, leg, leg + 1);
                Add("boot", "coat-leather", 0.46f, grey, () => Facets(p => Boot(p, s), new(0.12 * s - 0.12, -0.11, 0.0), new(0.12 * s + 0.12, 0.20, 0.45), 760, 0.006), leg + 1, leg + 2);
            }
            Add("bags", "coat-leather", 0.66f, grey, () => Facets(Bags, new(-0.22, -0.20, 0.56), new(0.22, 0.16, 0.72), 560), Pelvis, Belly);
            Add("head", "hunter-face", 0.60f, grey, () => Facets(Skull, new(-0.11, -0.10, 1.12), new(0.11, 0.14, 1.46), 1100), Neck, Head);
            Add("hair", null, 0, new(0.16f, 0.11f, 0.09f), () => Facets(Hair, new(-0.10, -0.11, 1.24), new(0.10, 0.07, 1.46), 300), Head);
            Add("hat", "hat-felt", 0.60f, grey, () => Facets(HatShape, new(-0.25, -0.26, 1.35), new(0.25, 0.28, 1.60), 1100), Hat);
            Add("band", "coat-leather", 0.30f, grey, () => Facets(Band, new(-0.12, -0.12, 1.39), new(0.12, 0.13, 1.47), 160), Hat);
            Add("scarf", null, 0, new(0.62f, 0.07f, 0.06f), () => Facets(Scarf, new(-0.10, -0.10, 0.99), new(0.10, 0.17, 1.28), 420), Chest, Neck);
            var parts = new Part[jobs.Count];
            Parallel.For(0, jobs.Count, i => parts[i] = jobs[i]());
            return parts.ToList();
    }

    public static void Write(Stream stream, IReadOnlyList<Part> parts)
    {
        using var w = new BinaryWriter(stream);
        w.Write(parts.Count);
        foreach (var part in parts)
        {
            w.Write(part.Name);
            w.Write(part.Picture ?? "");
            w.Write(part.Tint);
            w.Write(part.Colour.r); w.Write(part.Colour.g); w.Write(part.Colour.b);
            w.Write(part.Mesh.VertexCount);
            foreach (var v in part.Mesh.Vertices()) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
            w.Write(part.Mesh.TriangleCount);
            foreach (var t in part.Mesh.Triangles()) { w.Write(t.a); w.Write(t.b); w.Write(t.c); }
            foreach (int b in part.Bone) w.Write((byte)b);
            foreach (float f in part.Weight) w.Write(f);
        }
    }

    public static List<Part> Read(Stream stream)
    {
        using var r = new BinaryReader(stream);
        var parts = new List<Part>();
        for (int n = r.ReadInt32(); n > 0; n--)
        {
            string name = r.ReadString(), picture = r.ReadString();
            float tint = r.ReadSingle();
            var colour = new Colorf(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var mesh = new DMesh3();
            int verts = r.ReadInt32();
            for (int i = 0; i < verts; i++) mesh.AppendVertex(new Vector3d(r.ReadDouble(), r.ReadDouble(), r.ReadDouble()));
            for (int i = r.ReadInt32(); i > 0; i--) mesh.AppendTriangle(r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            var bone = new int[verts * Skinning.PerPoint];
            var weight = new float[bone.Length];
            for (int i = 0; i < bone.Length; i++) bone[i] = r.ReadByte();
            for (int i = 0; i < weight.Length; i++) weight[i] = r.ReadSingle();
            parts.Add(new Part(name, picture.Length == 0 ? null : picture, tint, colour, mesh, bone, weight));
        }
        return parts;
    }
}
