using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Procedural smooth-shaded cast bronze church bell forming the Bell-Ringer's body:
/// flared sound-bow, concave waist, raised ornamental bands and inscription frieze,
/// vertical mold seams, six crown canons with a forged iron-and-oak yoke, and a sharp jagged
/// cracked rim with organic green verdigris patina gathering under every band and inside the fracture.
/// Built once into a static <see cref="ArrayMesh"/> (~6,200 triangles) so per-frame cost is zero.
/// </summary>
public static class BellRingerBell
{
    public const double Height = 1.18;
    public const double LipRadius = 0.55;
    public const double CrownRadius = 0.17;

    /// <summary>Primary jagged rim crack angle in local bell frame (front-right facing hunter &amp; camera).</summary>
    public const double PrimaryCrackAngle = -0.34;
    /// <summary>Secondary chipped rim notch on the south-facing side so side-on combat views also read the cracked rim.</summary>
    public const double SecondaryChipAngle = 0.72;

    private const int RadialSteps = 60;
    private const int HeightSteps = 30;

    /// <summary>Authentic Gothic church-bell outer radius profile for normalized height t in [0, 1].</summary>
    public static double RadiusAt(double t)
    {
        t = Math.Clamp(t, 0, 1);
        double[] ks = { 0.00, 0.04, 0.10, 0.18, 0.30, 0.48, 0.66, 0.80, 0.90, 0.96, 1.00 };
        double[] rs = { 0.550, 0.534, 0.478, 0.422, 0.376, 0.336, 0.312, 0.296, 0.272, 0.232, 0.170 };
        for (int i = 0; i < ks.Length - 1; i++)
        {
            if (t <= ks[i + 1])
            {
                double u = (t - ks[i]) / (ks[i + 1] - ks[i]);
                double s = u * u * (3 - 2 * u);
                return rs[i] + (rs[i + 1] - rs[i]) * s;
            }
        }
        return rs[^1];
    }

    private static double ThicknessAt(double t) => 0.052 - 0.022 * Math.Clamp(t / 0.65, 0, 1);

    /// <summary>Raised horizontal ornamental bands, inscription frieze bosses, and patina pools directly beneath each molding.</summary>
    private static (double Lift, double BandWeight, double PatinaBelow) BandProfile(double t, double theta)
    {
        double lift = 0;
        double band = 0;
        double below = 0;

        void Ridge(double center, double halfWidth, double proud, double drip)
        {
            double d = Math.Abs(t - center);
            if (d < halfWidth)
            {
                double w = Math.Cos(d / halfWidth * Math.PI * 0.5);
                lift = Math.Max(lift, proud * w);
                band = Math.Max(band, w * w);
            }
            if (t < center && center - t < drip)
            {
                double k = 1.0 - (center - t) / drip;
                below = Math.Max(below, k * k);
            }
        }

        // Flared sound-bow lip bevel & double lower molding cordons
        Ridge(0.024, 0.022, 0.016, 0.0);
        Ridge(0.105, 0.018, 0.016, 0.065);
        Ridge(0.158, 0.015, 0.014, 0.055);
        // Prominent mid-waist cordon
        Ridge(0.475, 0.020, 0.018, 0.085);
        // Upper inscription frieze framed by twin raised bronze rings
        Ridge(0.710, 0.018, 0.018, 0.095);
        Ridge(0.840, 0.018, 0.018, 0.075);
        if (t is > 0.728 and < 0.822)
        {
            double glyph = 0.5 + 0.5 * Math.Sin(theta * 24.0 + Math.Sin(theta * 6.0) * 0.5);
            if (glyph > 0.55)
            {
                double gw = (glyph - 0.55) / 0.45;
                lift = Math.Max(lift, 0.011 * gw);
                band = Math.Max(band, gw * 0.85);
            }
            below = Math.Max(below, 0.48);
        }
        // Crown shoulder ring
        Ridge(0.928, 0.018, 0.016, 0.075);

        // Four subtle vertical casting seam ribs from sound-bow to shoulder
        double seamWave = Math.Pow(Math.Max(0, Math.Cos((theta - Math.PI * 0.25) * 4.0)), 22.0);
        if (seamWave > 0.15 && t > 0.10 && t < 0.94)
            lift += 0.008 * seamWave;

        return (lift, band, below);
    }

    /// <summary>Zigzag centerline angle of the primary crack climbing from the lip halfway up the waist.</summary>
    public static double CrackCenter(double t) =>
        PrimaryCrackAngle
        + 0.050 * Math.Sin(t * 23.0) * Math.Clamp(t * 3.0, 0.25, 1.0)
        + 0.024 * Math.Sin(t * 51.0 + 1.1) * Math.Clamp(t * 2.0, 0.2, 1.0)
        + 0.16 * t;

    private static double CrackHalfGap(double t)
    {
        if (t > 0.50) return 0;
        // Bold chipped wedge at the rim lip tapering cleanly into a sharp jagged fracture up the waist
        double rimChip = t < 0.11 ? 0.088 * Math.Pow(1.0 - t / 0.11, 1.35) : 0;
        double split = 0.040 * Math.Pow(1.0 - t / 0.50, 0.80);
        return rimChip + split;
    }

    private static double WrapDiff(double a, double b)
    {
        double d = (a - b) % (Math.PI * 2);
        if (d > Math.PI) d -= Math.PI * 2;
        if (d < -Math.PI) d += Math.PI * 2;
        return d;
    }

    private static double CrackProximity(double theta, double t)
    {
        double p = 0;
        if (t < 0.60)
        {
            double dist = Math.Abs(WrapDiff(theta, CrackCenter(Math.Min(t, 0.50)))) - CrackHalfGap(t);
            if (dist < 0.28)
                p = Math.Max(p, Math.Clamp(1.0 - Math.Max(0, dist) / 0.28, 0, 1) * (1.0 - Math.Max(0, t - 0.46) / 0.14));
        }
        if (t < 0.20)
        {
            double dist2 = Math.Abs(WrapDiff(theta, SecondaryChipAngle));
            if (dist2 < 0.20) p = Math.Max(p, (1.0 - dist2 / 0.20) * (1.0 - t / 0.20));
        }
        return p;
    }

    private static Vector3d ShellPoint(double theta, double t, bool outer)
    {
        var (lift, _, _) = BandProfile(t, theta);
        double r = RadiusAt(t) + (outer ? lift : -ThicknessAt(t));
        double dent = 0.008 * StoneMason.Noise(Math.Cos(theta) * 4.5, Math.Sin(theta) * 4.5 + t * 5.0, 13);
        r += outer ? dent : dent * 0.4;

        // Stress droop & slight outward curl on the torn rim lip so lantern light catches the cracked edge
        double dz = 0;
        if (t < 0.48)
        {
            double signed = WrapDiff(theta, CrackCenter(t));
            double near = Math.Exp(-signed * signed / (0.26 * 0.26)) * Math.Pow(1.0 - t / 0.48, 1.4);
            if (signed > 0)
            {
                r += 0.025 * near;
                dz -= 0.022 * near;
            }
            else
            {
                r -= 0.009 * near;
            }
        }

        return new Vector3d(Math.Cos(theta) * r, Math.Sin(theta) * r, t * Height + dz);
    }

    private static Vector3d ShellNormal(double theta, double t, bool outer)
    {
        const double dTh = 0.015, dT = 0.008;
        var pTh0 = ShellPoint(theta - dTh, t, outer);
        var pTh1 = ShellPoint(theta + dTh, t, outer);
        var pT0 = ShellPoint(theta, Math.Max(0, t - dT), outer);
        var pT1 = ShellPoint(theta, Math.Min(1, t + dT), outer);
        var n = (pTh1 - pTh0).Cross(pT1 - pT0);
        if (n.LengthSquared < 1e-12) n = new Vector3d(Math.Cos(theta), Math.Sin(theta), 0);
        n.Normalize();
        var radial = new Vector3d(Math.Cos(theta), Math.Sin(theta), 0);
        if (outer ? n.Dot(radial) < 0 : n.Dot(radial) > 0) n = -n;
        return n;
    }

    /// <summary>Smooth per-vertex bronze color and continuous oxidation weight in alpha [0..1].</summary>
    private static Color BronzeColor(double theta, double t, bool outer, bool fractureEdge = false)
    {
        if (fractureEdge)
            return new Color(0.24f, 0.50f, 0.37f, 0.92f); // heavily oxidized green verdigris on jagged crack edges

        if (!outer)
            return new Color(0.16f, 0.13f, 0.10f, 0.35f); // dark shadowed interior bronze cavity

        var (_, bandWeight, patinaBelow) = BandProfile(t, theta);
        double nearCrack = CrackProximity(theta, t);
        double shoulderDamp = Math.Clamp((t - 0.82) / 0.18, 0, 1) * 0.60;
        double rimDamp = Math.Clamp((0.15 - t) / 0.15, 0, 1) * 0.42;
        double blotch = 0.5 + 0.5 * StoneMason.Noise(Math.Cos(theta) * 4.2 + 2.1, Math.Sin(theta) * 4.2 + t * 5.2, 29);
        double backSide = Math.Clamp((-Math.Cos(theta) - 0.55) / 0.45, 0, 1);

        // Continuous oxidation weight (suppressed on raised burnished bands, concentrated under bands & around crack)
        double greenAmt = Math.Clamp(
            patinaBelow * 0.72 + nearCrack * 0.92 + shoulderDamp * (0.55 + 0.45 * blotch) + rimDamp * blotch * 0.60 + backSide * 0.46,
            0, 0.95) * (1.0 - 0.80 * bandWeight * (1.0 - nearCrack * 0.75));

        // Base warm antique church bronze -> burnished golden bronze on bands -> verdigris green patina
        double brR = 0.58 + 0.08 * blotch + 0.26 * bandWeight;
        double brG = 0.43 + 0.06 * blotch + 0.22 * bandWeight;
        double brB = 0.24 + 0.04 * blotch + 0.11 * bandWeight;

        double vgR = 0.20 + 0.06 * blotch;
        double vgG = 0.55 + 0.10 * blotch;
        double vgB = 0.42 + 0.08 * blotch;

        float r = (float)(brR + (vgR - brR) * greenAmt);
        float g = (float)(brG + (vgG - brG) * greenAmt);
        float b = (float)(brB + (vgB - brB) * greenAmt);
        float ox = (float)Math.Clamp(0.38 * (1.0 - bandWeight) + greenAmt * 0.62, 0.0, 1.0);
        return new Color(r, g, b, ox);
    }

    public static ArrayMesh Build()
    {
        var bin = new MeshBin();
        var outerPts = new Vector3d[HeightSteps + 1, RadialSteps];
        var innerPts = new Vector3d[HeightSteps + 1, RadialSteps];
        var outerN = new Vector3d[HeightSteps + 1, RadialSteps];
        var innerN = new Vector3d[HeightSteps + 1, RadialSteps];
        var outerCol = new Color[HeightSteps + 1, RadialSteps];
        var innerCol = new Color[HeightSteps + 1, RadialSteps];
        var cellSolid = new bool[HeightSteps, RadialSteps];

        for (int k = 0; k <= HeightSteps; k++)
        {
            double t = k / (double)HeightSteps;
            for (int i = 0; i < RadialSteps; i++)
            {
                double theta = i * Math.PI * 2.0 / RadialSteps;
                outerPts[k, i] = ShellPoint(theta, t, outer: true);
                innerPts[k, i] = ShellPoint(theta, t, outer: false);
                outerN[k, i] = ShellNormal(theta, t, outer: true);
                innerN[k, i] = ShellNormal(theta, t, outer: false);
                outerCol[k, i] = BronzeColor(theta, t, outer: true);
                innerCol[k, i] = BronzeColor(theta, t, outer: false);
            }
        }

        // Build a guaranteed-continuous jagged crack path climbing from the bottom lip up to row 14 (~47% height)
        const int crackTopRow = 14;
        var crackCol = new int[HeightSteps];
        for (int k = 0; k < HeightSteps; k++)
        {
            double tm = (k + 0.5) / HeightSteps;
            double th = CrackCenter(tm);
            double norm = ((th / (Math.PI * 2.0)) % 1.0 + 1.0) % 1.0;
            crackCol[k] = (int)Math.Floor(norm * RadialSteps) % RadialSteps;
        }

        for (int k = 0; k < HeightSteps; k++)
        {
            double tm = (k + 0.5) / HeightSteps;
            for (int i = 0; i < RadialSteps; i++)
            {
                double thm = (i + 0.5) * Math.PI * 2.0 / RadialSteps;
                bool chipped = false;
                if (k <= crackTopRow)
                {
                    int dist = Math.Min(Math.Abs(i - crackCol[k]), RadialSteps - Math.Abs(i - crackCol[k]));
                    // Wide chipped wedge at the bottom rim (rows 0..2), continuous single-cell jagged fissure climbing to row 14
                    int halfSpan = k <= 1 ? 1 : 0;
                    if (dist <= halfSpan) chipped = true;
                }
                // Secondary small chipped notch on the south-facing rim lip (rows 0..1)
                if (k <= 1 && Math.Abs(WrapDiff(thm, SecondaryChipAngle)) < 0.075)
                    chipped = true;
                cellSolid[k, i] = !chipped;
            }
        }

        // Snap vertices right along the primary crack edges cleanly onto the narrow zigzag fissure so the split looks razor-sharp
        for (int k = 0; k <= crackTopRow + 1; k++)
        {
            double t = k / (double)HeightSteps;
            double center = CrackCenter(t);
            double halfGap = CrackHalfGap(t);
            int ci = crackCol[Math.Min(k, crackTopRow)];
            int leftEdge = k <= 2 ? (ci + RadialSteps - 1) % RadialSteps : ci;
            int rightEdge = k <= 2 ? (ci + 2) % RadialSteps : (ci + 1) % RadialSteps;
            double thL = center - halfGap;
            double thR = center + halfGap;
            outerPts[k, leftEdge] = ShellPoint(thL, t, outer: true);
            innerPts[k, leftEdge] = ShellPoint(thL, t, outer: false);
            outerPts[k, rightEdge] = ShellPoint(thR, t, outer: true);
            innerPts[k, rightEdge] = ShellPoint(thR, t, outer: false);
        }

        // 1. Smooth-shaded outer & inner bronze shells with sharp sealed fracture walls across the jagged crack
        for (int k = 0; k < HeightSteps; k++)
        {
            double tm = (k + 0.5) / HeightSteps;
            for (int i = 0; i < RadialSteps; i++)
            {
                if (!cellSolid[k, i]) continue;
                int ni = (i + 1) % RadialSteps;
                double thm = (i + 0.5) * Math.PI * 2.0 / RadialSteps;

                bin.TriSmooth(
                    outerPts[k, i], outerPts[k, ni], outerPts[k + 1, ni],
                    outerN[k, i], outerN[k, ni], outerN[k + 1, ni],
                    outerCol[k, i], outerCol[k, ni], outerCol[k + 1, ni]);
                bin.TriSmooth(
                    outerPts[k, i], outerPts[k + 1, ni], outerPts[k + 1, i],
                    outerN[k, i], outerN[k + 1, ni], outerN[k + 1, i],
                    outerCol[k, i], outerCol[k + 1, ni], outerCol[k + 1, i]);

                bin.TriSmooth(
                    innerPts[k, i], innerPts[k + 1, ni], innerPts[k, ni],
                    innerN[k, i], innerN[k + 1, ni], innerN[k, ni],
                    innerCol[k, i], innerCol[k + 1, ni], innerCol[k, ni]);
                bin.TriSmooth(
                    innerPts[k, i], innerPts[k + 1, i], innerPts[k + 1, ni],
                    innerN[k, i], innerN[k + 1, i], innerN[k + 1, ni],
                    innerCol[k, i], innerCol[k + 1, i], innerCol[k + 1, ni]);

                int prevI = (i + RadialSteps - 1) % RadialSteps;
                if (!cellSolid[k, prevI])
                {
                    var fn = new Vector3d(Math.Sin(thm), -Math.Cos(thm), 0);
                    var fc = BronzeColor(thm, tm, outer: true, fractureEdge: true);
                    bin.Tri(outerPts[k, i], outerPts[k + 1, i], innerPts[k + 1, i], fn, fc);
                    bin.Tri(outerPts[k, i], innerPts[k + 1, i], innerPts[k, i], fn, fc);
                }
                if (!cellSolid[k, ni])
                {
                    var fn = new Vector3d(-Math.Sin(thm), Math.Cos(thm), 0);
                    var fc = BronzeColor(thm, tm, outer: true, fractureEdge: true);
                    bin.Tri(outerPts[k, ni], innerPts[k + 1, ni], outerPts[k + 1, ni], fn, fc);
                    bin.Tri(outerPts[k, ni], innerPts[k, ni], innerPts[k + 1, ni], fn, fc);
                }
                if (k == 0 || !cellSolid[k - 1, i])
                {
                    var bn = new Vector3d(0, 0, -1);
                    var bc = k == 0
                        ? new Color(0.86f, 0.66f, 0.34f, 0.0f)
                        : BronzeColor(thm, tm, outer: true, fractureEdge: true);
                    bin.Tri(outerPts[k, i], innerPts[k, ni], outerPts[k, ni], bn, bc);
                    bin.Tri(outerPts[k, i], innerPts[k, i], innerPts[k, ni], bn, bc);
                }
                if (k < HeightSteps - 1 && !cellSolid[k + 1, i])
                {
                    var tn = new Vector3d(0, 0, 1);
                    var tc = BronzeColor(thm, tm, outer: true, fractureEdge: true);
                    bin.Tri(outerPts[k + 1, i], outerPts[k + 1, ni], innerPts[k + 1, ni], tn, tc);
                    bin.Tri(outerPts[k + 1, i], innerPts[k + 1, ni], innerPts[k + 1, i], tn, tc);
                }
            }
        }

        // 2. Crown cap sealing the top of the bronze bell
        var crownTop = new Vector3d(0, 0, Height + 0.055);
        var crownInner = new Vector3d(0, 0, Height - 0.025);
        var crownCol = new Color(0.28f, 0.54f, 0.41f, 0.85f);
        var innerTopCol = new Color(0.13f, 0.11f, 0.09f, 0.35f);
        for (int i = 0; i < RadialSteps; i++)
        {
            int ni = (i + 1) % RadialSteps;
            bin.TriSmooth(outerPts[HeightSteps, i], outerPts[HeightSteps, ni], crownTop, outerN[HeightSteps, i], outerN[HeightSteps, ni], new Vector3d(0, 0, 1), outerCol[HeightSteps, i], outerCol[HeightSteps, ni], crownCol);
            bin.Tri(innerPts[HeightSteps, ni], innerPts[HeightSteps, i], crownInner, new Vector3d(0, 0, -1), innerTopCol);
        }

        // 3. Six cast bronze crown canons (arched hanging loops)
        var canonBronze = new Color(0.76f, 0.58f, 0.30f, 0.05f);
        var canonPatina = new Color(0.26f, 0.54f, 0.42f, 0.85f);
        for (int c = 0; c < 6; c++)
        {
            double a = c * Math.PI / 3.0 + Math.PI / 6.0;
            Vector3d d = new(Math.Cos(a), Math.Sin(a), 0);
            Vector3d p0 = d * 0.21 + new Vector3d(0, 0, Height - 0.04);
            Vector3d p1 = d * 0.24 + new Vector3d(0, 0, Height + 0.08);
            Vector3d p2 = d * 0.14 + new Vector3d(0, 0, Height + 0.16);
            Vector3d p3 = d * 0.06 + new Vector3d(0, 0, Height + 0.12);
            Hunter3D.Ring(bin, p0, p1, 0.032, 0.030, canonPatina, 6);
            Hunter3D.Ring(bin, p1, p2, 0.030, 0.028, canonBronze, 6);
            Hunter3D.Ring(bin, p2, p3, 0.028, 0.026, canonBronze, 6);
        }

        // 4. Forged iron-and-bronze headstock yoke & belfry rope-lever arm
        var yokeIron = new Color(0.30f, 0.28f, 0.26f, 0.40f);
        var yokeStrap = new Color(0.82f, 0.63f, 0.33f, 0.0f);
        AddBox(bin, new Vector3d(-0.04, 0, Height + 0.10), new Vector3d(0.11, 0.34, 0.07), yokeIron);
        foreach (double sy in new[] { -0.22, 0.22 })
            AddBox(bin, new Vector3d(-0.04, sy, Height + 0.10), new Vector3d(0.125, 0.032, 0.082), yokeStrap);

        Vector3d arm0 = new(0.02, -0.24, Height + 0.10);
        Vector3d arm1 = new(0.22, -0.20, Height + 0.16);
        Vector3d arm2 = new(0.36, -0.09, Height + 0.05);
        Hunter3D.Ring(bin, arm0, arm1, 0.024, 0.020, yokeIron, 6);
        Hunter3D.Ring(bin, arm1, arm2, 0.020, 0.018, yokeStrap, 6);
        Hunter3D.Ring(bin, arm2 + new Vector3d(0, 0, 0.01), arm2 + new Vector3d(0, 0, -0.05), 0.032, 0.026, yokeStrap, 8);

        // 5. Rear verdigris spine rib along her back (theta = PI) for clear front-vs-back combat reading
        for (int k = 1; k < HeightSteps - 1; k++)
        {
            double t0 = k / (double)HeightSteps, t1 = (k + 1) / (double)HeightSteps;
            var a = ShellPoint(Math.PI, t0, outer: true) + new Vector3d(-0.018, 0, 0);
            var b = ShellPoint(Math.PI, t1, outer: true) + new Vector3d(-0.018, 0, 0);
            Hunter3D.Ring(bin, a, b, 0.022, 0.020, new Color(0.28f, 0.60f, 0.46f, 0.90f), 6);
        }

        var mesh = new ArrayMesh();
        bin.Commit(mesh);
        return mesh;
    }

    private static void AddBox(MeshBin bin, Vector3d c, Vector3d half, Color col)
    {
        Vector3d[] v =
        {
            c + new Vector3d(-half.x, -half.y, -half.z),
            c + new Vector3d( half.x, -half.y, -half.z),
            c + new Vector3d( half.x,  half.y, -half.z),
            c + new Vector3d(-half.x,  half.y, -half.z),
            c + new Vector3d(-half.x, -half.y,  half.z),
            c + new Vector3d( half.x, -half.y,  half.z),
            c + new Vector3d( half.x,  half.y,  half.z),
            c + new Vector3d(-half.x,  half.y,  half.z),
        };
        void Quad(int a, int b, int d, int e, Vector3d n)
        {
            bin.Tri(v[a], v[b], v[d], n, col);
            bin.Tri(v[a], v[d], v[e], n, col);
        }
        Quad(0, 3, 2, 1, new(0, 0, -1));
        Quad(4, 5, 6, 7, new(0, 0,  1));
        Quad(0, 1, 5, 4, new(0, -1, 0));
        Quad(2, 3, 7, 6, new(0,  1, 0));
        Quad(1, 2, 6, 5, new(1,  0, 0));
        Quad(3, 0, 4, 7, new(-1, 0, 0));
    }
}
