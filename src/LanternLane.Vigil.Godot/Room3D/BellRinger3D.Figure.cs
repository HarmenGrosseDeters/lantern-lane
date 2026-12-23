using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// High-craft procedural figure parts for the finished Bell-Ringer (matching the Küster standard in PR 70):
/// a folded hooded cowl with a gaunt blind face in the hood shadow, wide creased sleeves with dark cuffs,
/// articulated pale hands gripping a braided hemp bell rope with a crimson-ochre wool sally,
/// and a heavy forged bronze-and-iron clapper swinging from inside her cast bronze bell body.
/// </summary>
public sealed partial class BellRinger3D
{
    private static readonly Color ClothDark = new(0.38f, 0.35f, 0.32f);
    private static readonly Color ClothMid = new(0.49f, 0.45f, 0.40f);
    private static readonly Color ClothHem = new(0.58f, 0.53f, 0.47f);
    private static readonly Color BackShroud = new(0.72f, 0.69f, 0.64f);
    private static readonly Color SkinPale = new(0.78f, 0.72f, 0.64f);
    private static readonly Color SkinShadow = new(0.30f, 0.27f, 0.24f);
    private static readonly Color SocketDark = new(0.04f, 0.03f, 0.04f);
    private static readonly Color HempLight = new(0.74f, 0.61f, 0.41f);
    private static readonly Color HempDark = new(0.52f, 0.41f, 0.26f);
    private static readonly Color SallyRed = new(0.70f, 0.19f, 0.14f);
    private static readonly Color SallyGold = new(0.86f, 0.66f, 0.28f);
    private static readonly Color IronDark = new(0.26f, 0.24f, 0.23f, 0.40f);
    private static readonly Color ClapperBronze = new(0.92f, 0.72f, 0.38f, 0.0f);
    private static readonly Color ClapperWear = new(0.72f, 0.54f, 0.30f, 0.0f);

    /// <summary>A smooth-shaded skin of rings with per-vertex normals and colors.</summary>
    private static void Skin(MeshBin bin, int rings, int sides, Func<int, double, Vector3d> on, Func<int, Vector3d> middle, Func<int, double, Color> color)
    {
        var pts = new Vector3d[rings, sides];
        var nrm = new Vector3d[rings, sides];
        var col = new Color[rings, sides];
        for (int k = 0; k < rings; k++)
            for (int i = 0; i < sides; i++)
            {
                double a = i / (double)sides;
                pts[k, i] = on(k, a);
                col[k, i] = color(k, a);
            }
        for (int k = 0; k < rings; k++)
            for (int i = 0; i < sides; i++)
            {
                int ip = (i + sides - 1) % sides, inext = (i + 1) % sides;
                int kp = Math.Max(0, k - 1), kn = Math.Min(rings - 1, k + 1);
                var n = (pts[k, inext] - pts[k, ip]).Cross(pts[kn, i] - pts[kp, i]);
                var outward = pts[k, i] - middle(k);
                if (n.LengthSquared < 1e-12) n = outward.LengthSquared > 1e-12 ? outward : new Vector3d(0, 0, 1);
                if (n.Dot(outward) < 0) n = -n;
                nrm[k, i] = n.Normalized;
            }
        for (int k = 0; k < rings - 1; k++)
            for (int i = 0; i < sides; i++)
            {
                int ni = (i + 1) % sides;
                bin.TriSmooth(pts[k, i], pts[k, ni], pts[k + 1, ni], nrm[k, i], nrm[k, ni], nrm[k + 1, ni], col[k, i], col[k, ni], col[k + 1, ni]);
                bin.TriSmooth(pts[k, i], pts[k + 1, ni], pts[k + 1, i], nrm[k, i], nrm[k + 1, ni], nrm[k + 1, i], col[k, i], col[k + 1, ni], col[k + 1, i]);
            }
    }

    /// <summary>Draped crypt-linen shoulder mantle over the bell yoke, leaving the front bronze bell and rope clear.</summary>
    private void DrawMantle(Color tint)
    {
        const int rings = 7, sides = 24;
        double[] z = { 1.34, 1.29, 1.22, 1.14, 1.06, 0.98, 0.90 };
        double[] r = { 0.22, 0.29, 0.36, 0.40, 0.43, 0.45, 0.46 };

        Vector3d On(int k, double turn)
        {
            double a = turn * Math.PI * 2;
            double front = Math.Max(0, Math.Cos(a));
            double back = Math.Max(0, -Math.Cos(a));
            double t = k / (rings - 1.0);
            double dropZ = z[k] + front * 0.26 * t - back * 0.14 * t;
            double fold = (0.009 + 0.024 * t) * Math.Sin(a * 9 + 0.5 * Math.Sin(a * 3));
            double rad = r[k] - front * 0.08 * t + fold;
            return BellPoint(Math.Cos(a) * rad, Math.Sin(a) * rad * 1.06, dropZ);
        }

        Color Col(int k, double turn)
        {
            double a = turn * Math.PI * 2;
            double back = Math.Clamp((-Math.Cos(a) - 0.62) / 0.38, 0, 1);
            var baseCol = k >= rings - 2 ? ClothHem : ClothDark;
            return BlendColor(baseCol, BackShroud, back * 0.72) * tint;
        }

        Skin(bodyBin, rings, sides, On, k => BellPoint(0, 0, z[k]), Col);
    }

    /// <summary>
    /// Draped hood with deep cloth folds, top crown seam, overhanging gothic brim, dark shadow recess,
    /// and a sculpted gaunt blind face peering softly from inside the shadow of the hood.
    /// </summary>
    private Vector3d DrawHoodAndFace(Color tint)
    {
        var headCenter = BellPoint(0.03, 0.0, BellRingerBell.Height + 0.30);
        double nod = 0.20 + pose.LeanForward * 0.24;
        double cn = Math.Cos(nod), sn = Math.Sin(nod);
        var hFwd = (bellFwd * cn - bellUp * sn).Normalized;
        var hUp = (bellUp * cn + bellFwd * sn).Normalized;
        var hLeft = bellLeft;

        Vector3d H(double f, double l, double u) => headCenter + hFwd * f + hLeft * l + hUp * u;

        // 1. Smooth folded hood cowl (open gothic arch on the front so the face sits inside the shadow)
        double[] z = { -0.26, -0.19, -0.11, -0.02, 0.07, 0.15, 0.22, 0.275, 0.315, 0.34, 0.355 };
        double[] r = { 0.33, 0.295, 0.268, 0.256, 0.252, 0.242, 0.214, 0.172, 0.120, 0.062, 0.0 };
        double[] back = { 0.02, 0.015, 0.005, 0.0, 0.0, 0.01, 0.028, 0.052, 0.080, 0.108, 0.132 };
        double sway = Math.Sin(clock * 1.6) * 0.009;

        const int sides = 28;
        var hoodPts = new Vector3d[z.Length, sides];
        var hoodNrm = new Vector3d[z.Length, sides];
        for (int k = 0; k < z.Length; k++)
            for (int i = 0; i < sides; i++)
            {
                double a = i / (double)sides * Math.PI * 2;
                double low = Math.Clamp((0.06 - z[k]) / 0.34, 0, 1);
                double side = 0.5 - 0.5 * Math.Cos(a);
                double front = Math.Max(0, Math.Cos(a));
                double fold = side * (0.006 + 0.028 * low) * Math.Sin(a * 9 + 0.6 * Math.Sin(a * 2));
                double seam = k is > 4 and < 10 ? 0.016 * Math.Exp(-Math.Pow(Math.IEEERemainder(a - Math.PI, Math.PI * 2) / 0.16, 2)) : 0;
                double browPeak = k is >= 3 and <= 7 ? 0.090 * Math.Pow(front, 2.2) * Math.Sin((k - 2) / 6.0 * Math.PI) : 0;
                double rad = r[k] + fold + seam;
                hoodPts[k, i] = H(Math.Cos(a) * rad + browPeak - back[k] - side * low * sway, Math.Sin(a) * rad * 0.94 + low * sway, z[k]);
            }
        for (int k = 0; k < z.Length; k++)
            for (int i = 0; i < sides; i++)
            {
                int ip = (i + sides - 1) % sides, inext = (i + 1) % sides;
                int kp = Math.Max(0, k - 1), kn = Math.Min(z.Length - 1, k + 1);
                var n = (hoodPts[k, inext] - hoodPts[k, ip]).Cross(hoodPts[kn, i] - hoodPts[kp, i]);
                var outward = hoodPts[k, i] - H(-back[k], 0, z[k] - 0.02);
                if (n.LengthSquared < 1e-12) n = hUp;
                if (n.Dot(outward) < 0) n = -n;
                hoodNrm[k, i] = n.Normalized;
            }

        for (int k = 0; k < z.Length - 1; k++)
        {
            double zm = (z[k] + z[k + 1]) * 0.5;
            for (int i = 0; i < sides; i++)
            {
                int ni = (i + 1) % sides;
                double am = (i + 0.5) / sides * Math.PI * 2;
                if (am > Math.PI) am -= Math.PI * 2;
                if (Math.Abs(am) < 0.78 && zm > -0.18 && zm < 0.14) continue;

                double brim = Math.Abs(am) < 1.05 && zm > -0.18 && zm < 0.18 ? 1 : 0;
                var col = (brim > 0 ? ClothHem : (k >= 6 ? ClothMid : ClothDark)) * tint;
                bodyBin.TriSmooth(hoodPts[k, i], hoodPts[k, ni], hoodPts[k + 1, ni], hoodNrm[k, i], hoodNrm[k, ni], hoodNrm[k + 1, ni], col, col, col);
                bodyBin.TriSmooth(hoodPts[k, i], hoodPts[k + 1, ni], hoodPts[k + 1, i], hoodNrm[k, i], hoodNrm[k + 1, ni], hoodNrm[k + 1, i], col, col, col);
            }
        }

        // Natural folded cloth edge framing the shadowed face opening (dark inner fold so the face emerges from deep hood shadow)
        const int rimSegs = 18;
        Vector3d RimPt(int i)
        {
            double u = i / (double)rimSegs * Math.PI * 2;
            double archY = Math.Sin(u) * 0.192;
            double archZ = -0.025 + Math.Cos(u) * 0.178 + Math.Max(0, Math.Cos(u)) * 0.032;
            double archF = 0.214 + Math.Max(0, Math.Cos(u)) * 0.088 - Math.Abs(Math.Sin(u)) * 0.032;
            return H(archF, archY, archZ);
        }
        for (int i = 0; i < rimSegs; i++)
            Hunter3D.Ring(bodyBin, RimPt(i), RimPt(i + 1), 0.019, 0.019, ClothDark * tint, 6);

        // 2. Pitch-black shadow cavity lining the inside of the hood behind the face
        var shadowBack = H(0.055, 0, -0.01);
        for (int i = 0; i < rimSegs; i++)
            darkBin.Tri(shadowBack, RimPt(i + 1), RimPt(i), hFwd, new Color(0.012f, 0.011f, 0.015f));

        // 3. Smooth-shaded sculpted gaunt blind face recessed deep inside the hood shadow
        const int fCols = 14, fRows = 14;
        var facePts = new Vector3d[fRows + 1, fCols + 1];
        var faceNrm = new Vector3d[fRows + 1, fCols + 1];
        var faceCols = new Color[fRows + 1, fCols + 1];

        for (int rIdx = 0; rIdx <= fRows; rIdx++)
        {
            double v = -1.0 + 2.0 * rIdx / fRows;
            for (int cIdx = 0; cIdx <= fCols; cIdx++)
            {
                double u = -1.0 + 2.0 * cIdx / fCols;
                double az = u * 0.76;

                double width = 0.155 * (1.0 - 0.36 * Math.Pow(Math.Max(0, -v), 1.5)) * (1.0 - 0.24 * v * v);
                double fBase = 0.068 + Math.Cos(az) * (0.148 - 0.028 * v * v);
                double yPos = Math.Sin(az) * width;
                double zPos = -0.02 + v * 0.155;

                double browRidge = 0.020 * Math.Exp(-Math.Pow((v - 0.34) / 0.16, 2)) * (1.0 - 0.4 * u * u);
                double leftEye = Math.Exp(-(Math.Pow((u - 0.36) / 0.22, 2) + Math.Pow((v - 0.14) / 0.15, 2)));
                double rightEye = Math.Exp(-(Math.Pow((u + 0.36) / 0.22, 2) + Math.Pow((v - 0.14) / 0.15, 2)));
                double eyeHollow = Math.Max(leftEye, rightEye);
                double nose = 0.038 * Math.Exp(-Math.Pow(u / 0.14, 2)) * Math.Exp(-Math.Pow((v + 0.06) / 0.26, 2)) * Math.Clamp((0.28 - v) / 0.25, 0, 1);
                double cheekBone = 0.017 * (Math.Exp(-(Math.Pow((u - 0.44) / 0.24, 2) + Math.Pow((v + 0.14) / 0.18, 2)))
                                          + Math.Exp(-(Math.Pow((u + 0.44) / 0.24, 2) + Math.Pow((v + 0.14) / 0.18, 2))));
                double hollowCheek = 0.018 * (Math.Exp(-(Math.Pow((u - 0.42) / 0.22, 2) + Math.Pow((v + 0.44) / 0.22, 2)))
                                            + Math.Exp(-(Math.Pow((u + 0.42) / 0.22, 2) + Math.Pow((v + 0.44) / 0.22, 2))));
                double mouth = 0.016 * Math.Exp(-(Math.Pow(u / 0.24, 2) + Math.Pow((v + 0.56) / 0.075, 2)));
                double chin = 0.015 * Math.Exp(-(Math.Pow(u / 0.25, 2) + Math.Pow((v + 0.84) / 0.16, 2)));

                double f = fBase + browRidge - 0.034 * eyeHollow + nose + cheekBone - hollowCheek - mouth + chin;
                facePts[rIdx, cIdx] = H(f, yPos, zPos);

                double hoodShade = Math.Clamp((0.46 - v) / 0.92, 0.06, 1.0) * (1.0 - 0.46 * u * u);
                var c = BlendColor(SkinShadow, SkinPale, hoodShade);
                c = BlendColor(c, SocketDark, Math.Clamp(eyeHollow * 0.96 + mouth * 18.0, 0, 0.97));
                faceCols[rIdx, cIdx] = c * tint;
            }
        }

        for (int rIdx = 0; rIdx <= fRows; rIdx++)
            for (int cIdx = 0; cIdx <= fCols; cIdx++)
            {
                int cp = Math.Max(0, cIdx - 1), cn2 = Math.Min(fCols, cIdx + 1);
                int rp = Math.Max(0, rIdx - 1), rn = Math.Min(fRows, rIdx + 1);
                var n = (facePts[rIdx, cn2] - facePts[rIdx, cp]).Cross(facePts[rn, cIdx] - facePts[rp, cIdx]);
                if (n.LengthSquared < 1e-12) n = hFwd;
                if (n.Dot(hFwd) < 0) n = -n;
                faceNrm[rIdx, cIdx] = n.Normalized;
            }

        for (int rIdx = 0; rIdx < fRows; rIdx++)
            for (int cIdx = 0; cIdx < fCols; cIdx++)
            {
                bodyBin.TriSmooth(
                    facePts[rIdx, cIdx], facePts[rIdx, cIdx + 1], facePts[rIdx + 1, cIdx + 1],
                    faceNrm[rIdx, cIdx], faceNrm[rIdx, cIdx + 1], faceNrm[rIdx + 1, cIdx + 1],
                    faceCols[rIdx, cIdx], faceCols[rIdx, cIdx + 1], faceCols[rIdx + 1, cIdx + 1]);
                bodyBin.TriSmooth(
                    facePts[rIdx, cIdx], facePts[rIdx + 1, cIdx + 1], facePts[rIdx + 1, cIdx],
                    faceNrm[rIdx, cIdx], faceNrm[rIdx + 1, cIdx + 1], faceNrm[rIdx + 1, cIdx],
                    faceCols[rIdx, cIdx], faceCols[rIdx + 1, cIdx + 1], faceCols[rIdx + 1, cIdx]);
            }

        return headCenter;
    }

    /// <summary>
    /// Forged iron-and-bronze clapper suspended from inside the bell crown, hanging prominently below the
    /// cracked rim so its heavy rounded striker ball visibly swings whenever she moves or rings.
    /// </summary>
    private void DrawClapper()
    {
        var pivot = BellPoint(0, 0, BellRingerBell.Height - 0.08);
        var dir = new Vector3d(Math.Sin(clapperAngle.x), Math.Sin(clapperAngle.y), -Math.Sqrt(Math.Max(0.25, 1.0 - clapperAngle.LengthSquared)));
        dir.Normalize();

        var bellAxisDown = -bellUp;
        var lateral = dir - bellAxisDown * dir.Dot(bellAxisDown);
        double maxTilt = 0.36;
        if (lateral.Length > maxTilt)
            dir = (bellAxisDown * Math.Sqrt(1.0 - maxTilt * maxTilt) + lateral.Normalized * maxTilt).Normalized;

        // Rounded church-bell clapper pear + forged iron flight bob (dark forged iron with burnished bronze strike band)
        var clapperMetal = new Color(0.56f, 0.45f, 0.29f, 0.08f);
        var clapperBright = new Color(0.76f, 0.59f, 0.34f, 0.0f);
        double[] along = { 0.00, 0.14, 0.88, 1.05, 1.13, 1.21, 1.28, 1.33, 1.37, 1.41 };
        double[] rad = { 0.042, 0.025, 0.030, 0.056, 0.118, 0.132, 0.112, 0.068, 0.034, 0.018 };
        Color[] col = { IronDark, IronDark, IronDark, IronDark, clapperMetal, clapperBright, clapperMetal, IronDark, IronDark, clapperMetal };

        for (int i = 0; i < along.Length - 1; i++)
        {
            var a = pivot + dir * along[i];
            var b = pivot + dir * along[i + 1];
            if (a.z < 0.05) a = new(a.x, a.y, 0.05);
            if (b.z < 0.04) b = new(b.x, b.y, 0.04);
            Hunter3D.Ring(clapperBin, a, b, rad[i], rad[i + 1], col[i], i is >= 3 and <= 7 ? 16 : 8);
        }
    }

    /// <summary>
    /// Braided hemp bell rope descending from the yoke lever arm through her sculpted pale hands (gripping
    /// the crimson-and-ochre wool sally) down to a swaying knotted tail, with wide creased sleeves and dark cuffs.
    /// </summary>
    private void DrawRopeAndArms(Color tint)
    {
        var ropeAnchor = BellPoint(0.36, -0.09, BellRingerBell.Height + 0.01);
        var upperHand = BellPoint(pose.RopeHand.x, pose.RopeHand.y - 0.015, pose.RopeHand.z + 0.115);
        var lowerHand = BellPoint(pose.RopeHand.x + 0.015, pose.RopeHand.y + 0.015, Math.Max(0.28, pose.RopeHand.z - 0.115));

        var tail = lowerHand - bellUp * 0.44 + bellFwd * 0.04 + new Vector3d(ropeSwing.x, ropeSwing.y, 0) * 0.34;
        if (tail.z < 0.10) tail = new(tail.x, tail.y, 0.10);

        var pts = new List<Vector3d>(22);
        void AddCurve(Vector3d p0, Vector3d ctrl, Vector3d p1, int count, bool skipFirst)
        {
            for (int i = skipFirst ? 1 : 0; i <= count; i++)
            {
                double t = i / (double)count;
                double omt = 1.0 - t;
                pts.Add(p0 * (omt * omt) + ctrl * (2 * omt * t) + p1 * (t * t));
            }
        }

        var upperMid = (ropeAnchor + upperHand) * 0.5 + bellFwd * (pose.RopeSlack * 0.14);
        AddCurve(ropeAnchor, upperMid, upperHand, 6, skipFirst: false);
        AddCurve(upperHand, (upperHand + lowerHand) * 0.5, lowerHand, 5, skipFirst: true);
        var tailCtrl = (lowerHand + tail) * 0.5 + new Vector3d(ropeSwing.x, ropeSwing.y, 0) * 0.14;
        AddCurve(lowerHand, tailCtrl, tail, 6, skipFirst: true);

        for (int i = 0; i < pts.Count - 1; i++)
        {
            bool inSally = i is >= 5 and <= 11;
            double baseR = inSally ? 0.034 + 0.005 * Math.Sin((i - 5) / 6.0 * Math.PI) : 0.023;
            double r0 = baseR * (1.0 + 0.12 * Math.Sin(i * 2.4));
            double r1 = baseR * (1.0 + 0.12 * Math.Sin((i + 1) * 2.4));
            Color c = inSally
                ? ((i % 2 == 0) ? SallyRed : SallyGold)
                : ((i % 2 == 0) ? HempLight : HempDark);
            Hunter3D.Ring(bodyBin, pts[i], pts[i + 1], r0, r1, c * tint, 8);
        }

        var tailDir = (pts[^1] - pts[^2]).Normalized;
        Hunter3D.Ring(bodyBin, tail - tailDir * 0.02, tail + tailDir * 0.035, 0.044, 0.036, HempDark * tint, 8);
        Hunter3D.Ring(bodyBin, tail + tailDir * 0.035, tail + tailDir * 0.10, 0.030, 0.012, HempLight * tint, 7);

        var ropeDir = (lowerHand - upperHand).Length > 1e-4 ? (lowerHand - upperHand).Normalized : -bellUp;
        bool highPull = pose.RopeHand.z > BellRingerBell.Height - 0.15;

        foreach (double side in new[] { -1.0, 1.0 })
        {
            var shoulder = BellPoint(0.05, 0.28 * side, BellRingerBell.Height - 0.06);
            var hand = side < 0 ? upperHand : lowerHand;
            var elbowHint = highPull
                ? shoulder + bellFwd * 0.22 + bellLeft * (0.72 * side) + bellUp * 0.35
                : shoulder + bellFwd * 0.08 + bellLeft * (0.65 * side) - bellUp * 0.22;
            var elbow = Hunter3D.Bend(shoulder, hand, 0.46, 0.46, elbowHint);
            DrawSleeve(shoulder, elbow, hand, ropeDir, side, tint);
        }
    }

    /// <summary>Creased hanging sleeve ending before the wrist so both pale hands gripping the rope read clearly.</summary>
    private void DrawSleeve(Vector3d shoulder, Vector3d elbow, Vector3d hand, Vector3d ropeAxis, double sideSign, Color tint)
    {
        const int rings = 11, sides = 14;
        var at = new Vector3d[rings];
        var ctrl = elbow * 2 - (shoulder + hand) * 0.5;
        for (int k = 0; k < rings; k++)
        {
            double t = k / (rings - 1.0) * 0.78;
            double omt = 1.0 - t;
            at[k] = shoulder * (omt * omt) + ctrl * (2 * omt * t) + hand * (t * t);
        }

        Vector3d Along(int k) => (at[Math.Min(rings - 1, k + 1)] - at[Math.Max(0, k - 1)]).Normalized;
        Vector3d On(int k, double turn)
        {
            var d = Along(k);
            var side = d.Cross(new Vector3d(0, 0, 1));
            side = side.Length < 0.05 ? bellFwd : side.Normalized;
            var down = d.Cross(side);
            if (down.z > 0) (down, side) = (-down, -side);
            double t = k / (rings - 1.0), a = turn * Math.PI * 2, c = Math.Cos(a);
            double wide = 0.095 - 0.032 * Math.Sin(t * Math.PI * 0.8) + 0.026 * Math.Pow(t, 4);
            double crease = 0.008 * Math.Sin(t * 32 + 2.0 * Math.Sin(a)) * Math.Exp(-Math.Pow((t - 0.5) / 0.22, 2))
                          + 0.005 * Math.Sin(a * 5 + sideSign) * t;
            double hang = Math.Max(0, c) * (0.012 + 0.054 * Math.Pow(t, 3.5));
            return at[k] + down * (c * (wide + crease) + hang) + side * (Math.Sin(a) * (wide + crease) * 0.90);
        }

        Skin(bodyBin, rings, sides, On, k => at[k], (k, _) => (k >= rings - 2 ? ClothHem : ClothDark) * tint);

        var mouth = at[rings - 1] - Along(rings - 1) * 0.025;
        for (int i = 0; i < sides; i++)
            darkBin.Tri(mouth, On(rings - 1, i / (double)sides), On(rings - 1, (i + 1) / (double)sides), Along(rings - 1), new Color(0.014f, 0.013f, 0.017f));

        // Exposed gaunt forearm/wrist leading cleanly from sleeve cuff into her pale gripping hand
        var wristStart = at[rings - 1] - Along(rings - 1) * 0.015;
        var wristEnd = hand - Along(rings - 1) * 0.02;
        Hunter3D.Ring(bodyBin, wristStart, wristEnd, 0.034, 0.030, SkinPale * tint, 8);
        DrawHand(hand, Along(rings - 1), ropeAxis, sideSign, tint);
    }

    /// <summary>Pale gaunt hand with thumb and three articulated fingers wrapped visibly around the front of the bell rope.</summary>
    private void DrawHand(Vector3d hand, Vector3d arm, Vector3d ropeAxis, double sideSign, Color tint)
    {
        var skin = SkinPale * tint;
        var knuckle = BlendColor(SkinPale, SkinShadow, 0.22) * tint;
        Hunter3D.Ring(bodyBin, hand - arm * 0.055, hand - arm * 0.008, 0.032, 0.044, skin, 8);

        var from = arm - ropeAxis * arm.Dot(ropeAxis);
        from = from.Length < 0.05 ? bellLeft * sideSign : from.Normalized;
        var over = ropeAxis.Cross(from);
        if (over.Length < 1e-4) over = bellFwd;
        over.Normalize();
        // Ensure fingers wrap prominently across the front (bellFwd) side of the rope so they catch the lantern light
        if (over.Dot(bellFwd) < 0) over = -over;

        for (int f = 0; f < 4; f++)
        {
            bool thumb = f == 3;
            var root = hand + ropeAxis * (thumb ? -0.042 * sideSign : (f - 1) * 0.032);
            double way = thumb ? -1.0 : 1.0;
            double angle = 0;
            var last = root - from * 0.045;
            for (int j = 1; j <= (thumb ? 2 : 3); j++)
            {
                angle += 1.12;
                var next = root - from * (0.050 * Math.Cos(angle)) + over * (way * 0.052 * Math.Sin(angle));
                Hunter3D.Ring(bodyBin, last, next, 0.018 - 0.0025 * (j - 1), 0.018 - 0.0025 * j, j == 1 ? skin : knuckle, 6);
                last = next;
            }
        }
    }

    private static Color BlendColor(Color a, Color b, double t)
    {
        float k = (float)Math.Clamp(t, 0, 1);
        return new Color(a.R + (b.R - a.R) * k, a.G + (b.G - a.G) * k, a.B + (b.B - a.B) * k, a.A + (b.A - a.A) * k);
    }
}
