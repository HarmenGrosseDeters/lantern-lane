using Godot;
using g3;
using LanternLane.Vigil.Core.Village;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Village.Props.PropKit;

namespace LanternLane.Vigil.Godot.Village.Props;

/// <summary>
/// Step 2 — The village well as the centre of the square: worn circular stone steps, coursed stone ring
/// with bevelled coping, compact timber gable roof with winch, crank, coiled rope and bucket, offerings
/// and burnt-down candles, and a readable lurker hiding niche on the dark north-east shadow side.
/// Every piece sits inside or within 0.25 m of the Well rule obstacle (radius 1.25 m).
/// </summary>
public static class WellProp
{
    public static void Build(
        VillageLayout lane, MeshBin stoneBin, MeshBin woodBin, MeshBin ironBin,
        MeshBin waterBin, MeshBin glowBin, List<(Vector3d Pos, float Energy, float Range)> lights)
    {
        var well = lane.Level.Obstacles.First(o => o.Name == "Well");
        var c = well.Center;
        var up = new Vector3d(0, 0, 1);
        Vector3d At(double dx, double dy, double z) => new(c.x + dx, c.y + dy, z);
        var rng = new RandomNumberGenerator { Seed = 2026 };

        // 1. Two worn circular stone steps (outer radius 1.28 m -> within 0.03 m of the 1.25 m obstacle)
        RingBlocks(stoneBin, c, 1.02, 1.28, 0.0, 0.14, 14, 0.0, StoneDark, rng);
        RingBlocks(stoneBin, c, 0.92, 1.13, 0.14, 0.28, 12, 0.25, Shade(StoneMid, 0.94f), rng);

        // 2. Three staggered masonry courses of the stone ring (r 0.70..0.98 m, z 0.28..0.98 m)
        double[] cz = { 0.28, 0.52, 0.75, 0.97 };
        for (int row = 0; row < 3; row++)
            RingBlocks(stoneBin, c, 0.70, 0.98, cz[row], cz[row + 1] - 0.012, 12, row * 0.5, StoneMid, rng);

        // bevelled coping rim (z 0.97..1.09 m)
        RingBlocks(stoneBin, c, 0.66, 1.04, 0.97, 1.09, 12, 0.2, StonePale, rng);

        // dark glossy water down inside the shaft
        var wCol = new Color(0.05f, 0.08f, 0.13f);
        var wMid = At(0, 0, 0.70);
        for (int i = 0; i < 12; i++)
        {
            double a0 = 2 * Math.PI * i / 12, a1 = 2 * Math.PI * (i + 1) / 12;
            waterBin.Tri(wMid, At(Math.Cos(a0) * 0.69, Math.Sin(a0) * 0.69, 0.70), At(Math.Cos(a1) * 0.69, Math.Sin(a1) * 0.69, 0.70), up, wCol);
        }

        // 3. Compact timber canopy: two oak posts with knee braces, windlass winch, crank, rope, roof and bucket
        foreach (double sx in new[] { -0.84, 0.84 })
        {
            // oak post seated into the coping
            OrientedBox(woodBin, At(sx, 0, 1.68), new(0.065, 0, 0), new(0, 0.065, 0), new(0, 0, 0.62), WoodDark);
            // iron strap collar at base of post
            OrientedBox(ironBin, At(sx, 0, 1.14), new(0.074, 0, 0), new(0, 0.074, 0), new(0, 0, 0.035), Iron);
            // diagonal knee braces
            var topP = At(sx, 0, 2.22);
            Cylinder(woodBin, At(sx, 0, 1.88), topP + new Vector3d(-sx * 0.34, 0, 0), 0.04, 0.038, 5, WoodMid);
            // cross tie beam supporting the eaves
            OrientedBox(woodBin, At(sx, 0, 2.28), new(0.055, 0, 0), new(0, 0.80, 0), new(0, 0, 0.055), WoodDark);
        }
        // ridge beam and purlins
        OrientedBox(woodBin, At(0, 0, 2.84), new(1.06, 0, 0), new(0, 0.045, 0), new(0, 0, 0.055), WoodDark);
        foreach (double sy in new[] { -0.78, 0.78 })
            OrientedBox(woodBin, At(0, sy, 2.28), new(1.06, 0, 0), new(0, 0.045, 0), new(0, 0, 0.045), WoodDark);

        // pitched roof in 3 overlapping shingle tiers on south and north slopes (compact so the alley stays visible!)
        var roofCol = new Color(0.32f, 0.32f, 0.38f);
        for (int tier = 0; tier < 3; tier++)
        {
            double t0 = tier / 3.0, t1 = (tier + 1) / 3.0;
            double halfW = 1.05;
            foreach (double side in new[] { -1.0, 1.0 })
            {
                double y0 = side * (0.86 * (1 - t0));
                double y1 = side * (0.86 * (1 - t1));
                double z0 = 2.24 + (2.88 - 2.24) * t0 + 0.015;
                double z1 = 2.24 + (2.88 - 2.24) * t1 + 0.025;
                var n = new Vector3d(0, side * 0.60, 0.80).Normalized;
                var col = Shade(roofCol, 0.90f + 0.08f * tier + (side < 0 ? 0.06f : -0.05f));
                var a = At(-halfW, y0, z0); var b = At(halfW, y0, z0);
                var d = At(halfW, y1, z1); var e = At(-halfW, y1, z1);
                if (side < 0)
                {
                    woodBin.Tri(a, b, d, n, col);
                    woodBin.Tri(a, d, e, n, col);
                }
                else
                {
                    woodBin.Tri(b, a, e, n, col);
                    woodBin.Tri(b, e, d, n, col);
                }
            }
        }
        // gable timber triangles
        foreach (double sx in new[] { -0.94, 0.94 })
        {
            var n = new Vector3d(Math.Sign(sx), 0, 0);
            var a = At(sx, -0.78, 2.28); var b = At(sx, 0.78, 2.28); var top = At(sx, 0, 2.86);
            if (sx > 0) woodBin.Tri(a, b, top, n, WoodMid);
            else woodBin.Tri(b, a, top, n, WoodMid);
        }

        // windlass winch roller, iron axle, crank handle and coiled rope
        Cylinder(woodBin, At(-0.76, 0, 1.78), At(0.76, 0, 1.78), 0.095, 0.095, 8, WoodPale);
        Cylinder(ironBin, At(-0.96, 0, 1.78), At(0.96, 0, 1.78), 0.024, 0.024, 6, Iron);
        // S-crank handle on the west post
        Cylinder(ironBin, At(-0.96, 0, 1.78), At(-0.96, -0.22, 1.62), 0.020, 0.018, 5, Iron);
        Cylinder(woodBin, At(-0.96, -0.22, 1.62), At(-1.14, -0.22, 1.62), 0.026, 0.026, 5, WoodPale);
        // hemp rope wrapped around roller and descending into shaft
        var ropeCol = new Color(0.58f, 0.50f, 0.35f);
        for (int i = -2; i <= 2; i++)
            Cylinder(woodBin, At(i * 0.055 - 0.02, 0, 1.78), At(i * 0.055 + 0.02, 0, 1.78), 0.115, 0.115, 8, ropeCol);
        Cylinder(woodBin, At(0.06, -0.08, 1.72), At(0.06, -0.08, 0.72), 0.018, 0.018, 5, ropeCol);

        // wooden bucket with iron hoops perched on the south-west coping rim + wet splash
        var bBase = At(-0.62, -0.58, 1.09);
        var bAxis = new Vector3d(-0.10, -0.06, 0.99).Normalized;
        Cylinder(woodBin, bBase, bBase + bAxis * 0.34, 0.13, 0.165, 8, WoodMid, cap0: true, cap1: false);
        Cylinder(ironBin, bBase + bAxis * 0.07, bBase + bAxis * 0.10, 0.142, 0.145, 8, Iron, false, false);
        Cylinder(ironBin, bBase + bAxis * 0.25, bBase + bAxis * 0.28, 0.160, 0.163, 8, Iron, false, false);
        // water inside bucket
        Cylinder(waterBin, bBase + bAxis * 0.24, bBase + bAxis * 0.27, 0.145, 0.145, 8, wCol, false, true);
        // iron bail arch
        Cylinder(ironBin, bBase + new Vector3d(-0.15, 0.08, 0.32), bBase + new Vector3d(0.15, -0.08, 0.44), 0.010, 0.010, 4, Iron);

        // 4. Offerings and burnt-down candles on the south/west coping and upper step
        // small terracotta/stone offering bowls and folded linen cloth
        Basket(stoneBin, At(0.42, -0.74, 1.09), up, 0.09, 0.14, 0.09, new Color(0.54f, 0.36f, 0.26f));
        Basket(stoneBin, At(-0.10, -1.04, 0.28), up, 0.08, 0.13, 0.08, StonePale);
        OrientedBox(woodBin, At(0.16, -0.84, 1.10), new(0.14, 0.03, 0), new(-0.03, 0.10, 0), new(0, 0, 0.016), ClothRed);

        // cluster of burnt-down candles (some snuffed, three still burning weakly on layer 2)
        var candles = new (double Dx, double Dy, double Z, double R, double H, bool Lit)[]
        {
            (-0.28, -0.82, 1.09, 0.034, 0.14, true),
            (-0.18, -0.86, 1.09, 0.028, 0.07, false),
            (-0.36, -0.76, 1.09, 0.030, 0.05, false),
            (0.24, -0.80, 1.09, 0.032, 0.12, true),
            (0.56, -0.64, 1.09, 0.026, 0.08, false),
            (0.32, -1.00, 0.28, 0.034, 0.15, true),
            (0.44, -0.96, 0.28, 0.028, 0.06, false),
            (-0.48, -0.92, 0.28, 0.030, 0.09, false)
        };
        foreach (var cd in candles)
            Candle(stoneBin, glowBin, At(cd.Dx, cd.Dy, cd.Z), cd.R, cd.H, cd.Lit);
        lights.Add((At(0.05, -0.92, 1.32), 0.72f, 2.8f));

        // 5. Lurker's hiding place on the dark north-east shadow side of the well:
        //    dark recessed drainage niche in the stone ring, overturned offering bowl, snuffed tilted candles,
        //    mossy damp boulders and dark wet claw/drip marks trailing down into the shadow pocket.
        var ne = new Vector2d(0.76, 0.65).Normalized;
        var nePerp = new Vector2d(-ne.y, ne.x);
        var nichePos = At(ne.x * 0.94, ne.y * 0.94, 0.56);
        var nX = new Vector3d(nePerp.x, nePerp.y, 0);
        var nY = new Vector3d(ne.x, ne.y, 0);
        // dark arched recess framed by protruding mossy stones
        OrientedBox(stoneBin, nichePos, nX * 0.26, nY * 0.08, up * 0.24, new Color(0.04f, 0.04f, 0.06f));
        OrientedBox(stoneBin, nichePos + up * 0.26, nX * 0.34, nY * 0.13, up * 0.055, StoneDark);
        foreach (double s in new[] { -0.28, 0.28 })
            OrientedBox(stoneBin, nichePos + nX * s, nX * 0.06, nY * 0.12, up * 0.25, StoneDark);
        // overturned offering bowl and two knocked-over snuffed candles on the NE step
        Basket(stoneBin, At(ne.x * 1.18 - 0.14, ne.y * 1.18 + 0.12, 0.20), new Vector3d(ne.x, ne.y, 0.15), 0.08, 0.13, 0.09, new Color(0.46f, 0.32f, 0.24f));
        Cylinder(stoneBin, At(ne.x * 1.24 + 0.12, ne.y * 1.24 - 0.08, 0.16), At(ne.x * 1.36 + 0.16, ne.y * 1.36 - 0.04, 0.16), 0.028, 0.025, 5, Wax);
        // mossy rocks tucked at the foot of the dark side (within 0.18 m of obstacle)
        Rock(stoneBin, At(ne.x * 1.26 - 0.28, ne.y * 1.26 + 0.24, 0.0), 0.22, 0.18, 0.14, 91, Moss);
        Rock(stoneBin, At(ne.x * 1.22 + 0.30, ne.y * 1.22 - 0.22, 0.0), 0.18, 0.16, 0.11, 97, Moss);
    }

    /// <summary>Builds a circular course of individually shaded annular cut-stone blocks.</summary>
    private static void RingBlocks(
        MeshBin bin, Vector2d c, double rIn, double rOut, double z0, double z1,
        int count, double phase, Color baseCol, RandomNumberGenerator rng)
    {
        var up = new Vector3d(0, 0, 1);
        const double gap = 0.012;
        for (int i = 0; i < count; i++)
        {
            double a0 = 2 * Math.PI * (i + phase) / count + gap / rOut;
            double a1 = 2 * Math.PI * (i + 1 + phase) / count - gap / rOut;
            double am = (a0 + a1) * 0.5;
            double topZ = z1 + (rng.Randf() - 0.5) * 0.012;
            float k = 0.84f + 0.30f * rng.Randf();
            var col = Shade(baseCol, k);
            var side = Shade(col, 0.82f);

            Vector3d P(double r, double a, double z) => new(c.x + Math.Cos(a) * r, c.y + Math.Sin(a) * r, z);
            var bi0 = P(rIn, a0, z0); var bi1 = P(rIn, a1, z0);
            var bo0 = P(rOut, a0, z0); var bo1 = P(rOut, a1, z0);
            var ti0 = P(rIn, a0, topZ); var ti1 = P(rIn, a1, topZ);
            var to0 = P(rOut, a0, topZ); var to1 = P(rOut, a1, topZ);

            var outN = new Vector3d(Math.Cos(am), Math.Sin(am), 0);
            // top face
            bin.Tri(ti0, to0, to1, up, col);
            bin.Tri(ti0, to1, ti1, up, col);
            // outer face
            bin.Tri(bo0, bo1, to1, outN, side);
            bin.Tri(bo0, to1, to0, outN, side);
            // inner face
            bin.Tri(bi1, bi0, ti0, -outN, Shade(side, 0.72f));
            bin.Tri(bi1, ti0, ti1, -outN, Shade(side, 0.72f));
            // end joint faces
            var t0N = new Vector3d(Math.Sin(a0), -Math.Cos(a0), 0);
            var t1N = new Vector3d(-Math.Sin(a1), Math.Cos(a1), 0);
            bin.Tri(bi0, bo0, to0, t0N, Shade(side, 0.78f));
            bin.Tri(bi0, to0, ti0, t0N, Shade(side, 0.78f));
            bin.Tri(bo1, bi1, ti1, t1N, Shade(side, 0.78f));
            bin.Tri(bo1, ti1, to1, t1N, Shade(side, 0.78f));
        }
    }
}
