using Godot;
using g3;
using LanternLane.Vigil.Core.Village;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Village.Props.PropKit;

namespace LanternLane.Vigil.Godot.Village.Props;

/// <summary>
/// Step 4 (Edges: picket fences, garden beds, gnarled bare winter tree, stacked woodpiles, wayside shrine,
/// rain barrel and drainpipe so no empty wall stretch exceeds 3 m) and Step 5 (dark framing shapes at most
/// 0.5 m high in the lower corners south of the floor).
/// Every element above 2 cm stands outside the fighting floor or within 0.28 m of a house/wall obstacle.
/// </summary>
public static class WellEdges
{
    public sealed class Built
    {
        public Vector3d TreeCrowPerch { get; set; }
        public Vector3d WallCrowPerch { get; set; }
        public List<(Node3D Node, double Phase, double Amp)> SwayingSigns { get; } = new();
        public int ExtraTriangles { get; set; }
    }

    public static Built Build(
        Node parent, VillageLayout lane, ShaderMaterial stoneMat, ShaderMaterial ironMat,
        MeshBin stoneBin, MeshBin woodBin, MeshBin ironBin, MeshBin glowBin,
        List<(Vector3d Pos, float Energy, float Range)> lights)
    {
        var result = new Built();

        // 1. Bare winter tree just outside the NW west wall, framing the moonlit gap
        result.TreeCrowPerch = BareTree(woodBin, new Vector2d(-0.95, 13.1), -0.06);
        result.WallCrowPerch = new Vector3d(-0.28, 7.2, VillageWorld.WallH + 0.66);

        // 2. Wayside stone shrine tucked against the outside of the west low wall (fully inside Eye.Low, breaks the west wall run)
        WaysideShrine(stoneBin, woodBin, glowBin, new Vector2d(-0.46, 8.8), lights);

        // 3. Garden beds and MultiMesh picket fences just outside the west low wall
        GardenAndFence(parent, stoneMat, stoneBin, woodBin, result);

        // 4. Wood stacks, rain barrel, drainpipe and swinging iron sign breaking up the north house walls (<= 0.28 m deep)
        NorthWallDetails(parent, lane, stoneMat, ironMat, stoneBin, woodBin, ironBin, result);

        // 5. Lower-corner dark foreground shapes south of the kerb and along the west wall edge (strictly z <= 0.48 m < 0.50 m)
        LowerCornerShapes(stoneBin, woodBin, ironBin);

        return result;
    }

    /// <summary>Gnarled leafless winter tree with twisting limbs; returns the perch point for a crow.</summary>
    public static Vector3d BareTree(MeshBin wood, Vector2d at, double baseZ)
    {
        var bark = new Color(0.18f, 0.16f, 0.16f);
        var twig = new Color(0.14f, 0.13f, 0.14f);
        var p0 = new Vector3d(at.x, at.y, baseZ);
        var p1 = p0 + new Vector3d(0.14, 0.08, 1.35);
        var p2 = p1 + new Vector3d(-0.18, 0.12, 1.15);
        // gnarled trunk + exposed roots
        Cylinder(wood, p0, p1, 0.26, 0.18, 7, bark);
        Cylinder(wood, p1, p2, 0.18, 0.12, 7, bark);
        foreach (var (rx, ry) in new[] { (0.45, -0.25), (-0.42, 0.30), (0.28, 0.44), (-0.36, -0.35) })
            Cylinder(wood, p0 + new Vector3d(0, 0, 0.35), p0 + new Vector3d(rx, ry, 0.02), 0.10, 0.04, 5, bark);

        // primary boughs reaching over the west corner (crow perches on bough A)
        var bA1 = p2 + new Vector3d(0.95, -0.35, 0.88);
        var bA2 = bA1 + new Vector3d(0.78, -0.25, 0.58);
        Cylinder(wood, p2, bA1, 0.10, 0.065, 6, bark);
        Cylinder(wood, bA1, bA2, 0.065, 0.028, 5, twig);
        Cylinder(wood, bA1, bA1 + new Vector3d(0.45, 0.52, 0.65), 0.048, 0.018, 4, twig);

        var bB1 = p2 + new Vector3d(-0.82, 0.42, 0.96);
        var bB2 = bB1 + new Vector3d(-0.72, 0.18, 0.72);
        Cylinder(wood, p2, bB1, 0.095, 0.058, 6, bark);
        Cylinder(wood, bB1, bB2, 0.058, 0.022, 5, twig);
        Cylinder(wood, bB1, bB1 + new Vector3d(0.32, 0.58, 0.78), 0.042, 0.016, 4, twig);

        var bC1 = p1 + new Vector3d(0.68, 0.52, 0.92);
        var bC2 = bC1 + new Vector3d(0.62, 0.35, 0.82);
        Cylinder(wood, p1, bC1, 0.085, 0.048, 5, bark);
        Cylinder(wood, bC1, bC2, 0.048, 0.018, 4, twig);
        Cylinder(wood, p2, p2 + new Vector3d(0.18, 0.72, 1.25), 0.075, 0.024, 5, twig);
        Cylinder(wood, p2 + new Vector3d(0.10, 0.38, 0.65), p2 + new Vector3d(-0.42, 0.85, 1.32), 0.040, 0.014, 4, twig);

        return bA1 + new Vector3d(0.12, -0.04, 0.10);
    }

    /// <summary>A small stone wayside shrine facing east over the low west wall, with a votive candle.</summary>
    private static void WaysideShrine(
        MeshBin stone, MeshBin wood, MeshBin glow, Vector2d at,
        List<(Vector3d Pos, float Energy, float Range)> lights)
    {
        var up = new Vector3d(0, 0, 1);
        Vector3d P(double dx, double dy, double z) => new(at.x + dx, at.y + dy, z);
        // stepped plinth and stone pedestal
        OrientedBox(stone, P(0, 0, 0.15), new(0.42, 0, 0), new(0, 0.46, 0), new(0, 0, 0.18), StoneDark);
        OrientedBox(stone, P(0, 0, 0.66), new(0.32, 0, 0), new(0, 0.36, 0), new(0, 0, 0.34), StoneMid);
        // offering ledge
        OrientedBox(stone, P(0.06, 0, 1.04), new(0.38, 0, 0), new(0, 0.42, 0), new(0, 0, 0.045), StonePale);
        // open niche housing (back wall + two side piers facing east)
        OrientedBox(stone, P(-0.24, 0, 1.44), new(0.08, 0, 0), new(0, 0.34, 0), new(0, 0, 0.36), StoneMid);
        foreach (double sy in new[] { -0.28, 0.28 })
            OrientedBox(stone, P(0.04, sy, 1.44), new(0.26, 0, 0), new(0, 0.07, 0), new(0, 0, 0.36), StoneMid);
        // peaked gable roof and small stone cross finial
        var rL = P(0.02, -0.44, 1.80); var rR = P(0.02, 0.44, 1.80); var rTop = P(0.02, 0, 2.22);
        foreach (double sx in new[] { -0.36, 0.40 })
        {
            var a = new Vector3d(at.x + sx, rL.y, rL.z);
            var b = new Vector3d(at.x + sx, rR.y, rR.z);
            var t = new Vector3d(at.x + sx, rTop.y, rTop.z);
            var n = new Vector3d(Math.Sign(sx), 0, 0);
            if (sx > 0) stone.Tri(a, b, t, n, StonePale);
            else stone.Tri(b, a, t, n, StoneDark);
        }
        // pitched roof slopes
        var fL = P(0.40, -0.44, 1.80); var bL = P(-0.36, -0.44, 1.80);
        var fR = P(0.40, 0.44, 1.80); var bR = P(-0.36, 0.44, 1.80);
        var fT = P(0.40, 0, 2.22); var bT = P(-0.36, 0, 2.22);
        var roof = new Color(0.32f, 0.33f, 0.38f);
        stone.Tri(bL, fL, fT, new(0, -0.7, 0.7), roof); stone.Tri(bL, fT, bT, new(0, -0.7, 0.7), roof);
        stone.Tri(fR, bR, bT, new(0, 0.7, 0.7), Shade(roof, 0.85f)); stone.Tri(fR, bT, fT, new(0, 0.7, 0.7), Shade(roof, 0.85f));
        // finial cross
        OrientedBox(stone, P(0.02, 0, 2.38), new(0.035, 0, 0), new(0, 0.035, 0), new(0, 0, 0.17), StonePale);
        OrientedBox(stone, P(0.02, 0, 2.43), new(0.032, 0, 0), new(0, 0.11, 0), new(0, 0, 0.032), StonePale);

        // inner carved cross + two votive candles (one lit)
        OrientedBox(wood, P(-0.08, 0, 1.38), new(0.03, 0, 0), new(0, 0.04, 0), new(0, 0, 0.24), WoodPale);
        OrientedBox(wood, P(-0.08, 0, 1.46), new(0.028, 0, 0), new(0, 0.13, 0), new(0, 0, 0.035), WoodPale);
        Candle(stone, glow, P(0.14, -0.10, 1.085), 0.032, 0.14, true);
        Candle(stone, glow, P(0.16, 0.11, 1.085), 0.028, 0.07, false);
        lights.Add((P(0.24, -0.06, 1.32), 0.82f, 3.2f));
    }

    /// <summary>MultiMesh timber picket fence and raised winter garden beds outside the west low wall.</summary>
    private static void GardenAndFence(Node parent, ShaderMaterial mat, MeshBin stone, MeshBin wood, Built built)
    {
        // MultiMesh timber picket prototype
        var picketProto = new MeshBin();
        OrientedBox(picketProto, new Vector3d(0, 0, 0.52), new(0.022, 0, 0), new(0, 0.055, 0), new(0, 0, 0.52), new Color(1, 1, 1));
        var insts = new List<(Transform3D, Color)>();
        var rng = new RandomNumberGenerator { Seed = 3091 };

        // fence line running north-south outside the west wall on the upper ledge (x = -1.65, y = 1.2..11.2)
        double fx = -1.65;
        for (double y = 1.2; y <= 11.2; y += 0.24)
        {
            if (Math.Abs(y - 8.8) < 0.7) continue; // gap behind the shrine
            float k = 0.80f + 0.34f * rng.Randf();
            var col = Shade(WoodMid, k);
            double tilt = (rng.Randf() - 0.5) * 0.12;
            insts.Add((GameTransform(new Vector3d(fx, y, -0.06), (rng.Randf() - 0.5) * 0.08, tilt, 0, 0.90 + 0.18 * rng.Randf()), col));
        }
        // cross fence along the north-west ledge (x = -1.6..2.4, y = 18.9)
        for (double x = -1.5; x <= 2.4; x += 0.25)
        {
            float k = 0.80f + 0.32f * rng.Randf();
            insts.Add((GameTransform(new Vector3d(x, 18.9, -0.06), Math.PI / 2, (rng.Randf() - 0.5) * 0.10, 0, 0.92 + 0.16 * rng.Randf()), Shade(WoodMid, k)));
        }
        AddMultiMesh(parent, "GardenPickets", picketProto, insts, mat, VillageSlope.Surroundings);
        built.ExtraTriangles += picketProto.TriangleCount * insts.Count;

        // horizontal rails tying the pickets together
        foreach (double rz in new[] { 0.30, 0.78 })
        {
            Cylinder(wood, new Vector3d(fx + 0.03, 1.2, rz), new Vector3d(fx + 0.03, 8.1, rz), 0.025, 0.025, 4, WoodDark);
            Cylinder(wood, new Vector3d(fx + 0.03, 9.5, rz), new Vector3d(fx + 0.03, 11.2, rz), 0.025, 0.025, 4, WoodDark);
            Cylinder(wood, new Vector3d(-1.5, 18.86, rz), new Vector3d(2.4, 18.86, rz), 0.025, 0.025, 4, WoodDark);
        }

        // two raised timber-framed garden beds visible over the west railing (x = -1.1, y = 4.6 and y = 10.6)
        foreach (double gy in new[] { 4.6, 10.6 })
        {
            OrientedBox(wood, new Vector3d(-1.05, gy, 0.12), new(0.42, 0, 0), new(0, 1.25, 0), new(0, 0, 0.16), WoodDark);
            OrientedBox(stone, new Vector3d(-1.05, gy, 0.22), new(0.36, 0, 0), new(0, 1.18, 0), new(0, 0, 0.08), Earth);
            // winter cabbage mounds and leaning bean poles
            for (int i = -2; i <= 2; i++)
                Rock(stone, new Vector3d(-1.05 + (i % 2) * 0.12, gy + i * 0.42, 0.28), 0.14, 0.14, 0.11, 200 + i * 7 + (int)gy, Moss);
            Cylinder(wood, new Vector3d(-1.18, gy - 0.55, 0.25), new Vector3d(-0.98, gy - 0.20, 1.55), 0.020, 0.014, 4, WoodPale);
            Cylinder(wood, new Vector3d(-0.92, gy + 0.15, 0.25), new Vector3d(-0.98, gy - 0.20, 1.55), 0.020, 0.014, 4, WoodPale);
        }
    }

    /// <summary>Wood stacks, rain barrel, drainpipe and swinging iron sign tucked within 0.28 m of north house walls.</summary>
    private static void NorthWallDetails(
        Node parent, VillageLayout lane, ShaderMaterial stoneMat, ShaderMaterial ironMat,
        MeshBin stone, MeshBin wood, MeshBin iron, Built built)
    {
        // stacked firewood under a small plank lean-to roof along a wall (strictly <= 0.27 m proud of the wall!)
        void WoodStack(Vector2d wallBase, double yaw, double width, int seed)
        {
            var dx = Dir(yaw);
            var dy = Perp(yaw); // points north into the wall; -dy points south into the square
            var up = new Vector3d(0, 0, 1);
            Vector3d At(double lx, double ly, double lz) => new Vector3d(wallBase.x, wallBase.y, 0) + dx * lx + dy * ly + up * lz;
            double hw = width * 0.5;
            // side stakes (0.14 m out from the wall)
            foreach (double sx in new[] { -hw, hw })
                Cylinder(wood, At(sx, -0.14, 0), At(sx, -0.14, 1.05), 0.036, 0.032, 5, WoodDark);
            // slanted lean-to plank roof (0.26 m out at most)
            OrientedBox(wood, At(0, -0.12, 1.06), dx * (hw + 0.08), (dy * 0.94 + up * 0.34).Normalized * 0.16, (up * 0.94 - dy * 0.34).Normalized * 0.024, WoodMid);
            // stacked logs facing south with bright sawn end-grain
            var rng = new RandomNumberGenerator { Seed = (ulong)(seed * 997 + 17) };
            for (int row = 0; row < 5; row++)
            {
                double z = 0.09 + row * 0.16;
                for (double lx = -hw + 0.10; lx <= hw - 0.08; lx += 0.17)
                {
                    double r = 0.068 + 0.018 * rng.Randf();
                    Cylinder(wood, At(lx, -0.25, z), At(lx, 0.02, z), r, r, 6, Shade(WoodDark, 0.86f + 0.26f * rng.Randf()), true, false, WoodPale);
                }
            }
        }

        // farm south wall stretches: stack west of bench, stack east of door, rain barrel + drainpipe at east corner
        WoodStack(new Vector2d(3.95, 15.02), 2 * Math.PI / 180, 1.35, 1);
        WoodStack(new Vector2d(10.25, 15.18), 2 * Math.PI / 180, 1.45, 2);

        // lowcot south wall stretch east of the alley: wood stack + stone planter
        WoodStack(new Vector2d(16.85, 14.72), -6 * Math.PI / 180, 1.45, 3);

        // wooden rainwater barrel + vertical iron drainpipe at the farm's south-east corner (within 0.25 m of wall)
        Barrel(wood, iron, new Vector3d(12.35, 15.05, 0.0), new Vector3d(12.35, 15.05, 0.78), 0.24);
        Cylinder(iron, new Vector3d(12.66, 15.16, 0.72), new Vector3d(12.66, 15.16, 2.52), 0.042, 0.042, 6, Iron);
        // stone trough planter beside the farm's west window
        OrientedBox(stone, new Vector3d(4.15, 14.95, 1.12), new(0.45, 0.015, 0), new(-0.01, 0.11, 0), new(0, 0, 0.09), WoodDark);
        Rock(stone, new Vector3d(4.15, 14.95, 1.20), 0.36, 0.10, 0.11, 77, Moss);

        // swinging wrought-iron street/market sign projecting from the farm's alley corner (animated in Step 7!)
        var bracketAt = new Vector3d(13.02, 15.18, 2.30);
        // horizontal iron bracket jutting into the alley mouth
        Cylinder(iron, bracketAt + new Vector3d(-0.18, 0, 0), bracketAt + new Vector3d(0.72, -0.08, 0), 0.022, 0.018, 5, Iron);
        Cylinder(iron, bracketAt + new Vector3d(-0.18, 0, -0.32), bracketAt + new Vector3d(0.42, -0.05, 0), 0.016, 0.014, 5, Iron);
        // pivoting wooden sign board with iron frame hanging under the bracket
        var signPivot = new Node3D { Name = "AlleySignPivot", Position = MeshBin.ToGodot(bracketAt + new Vector3d(0.36, -0.04, -0.02)) };
        parent.AddChild(signPivot);
        var sWood = new MeshBin();
        var sIron = new MeshBin();
        foreach (double sx in new[] { -0.22, 0.22 })
            Cylinder(sIron, new Vector3d(sx, 0, 0), new Vector3d(sx, 0, -0.14), 0.010, 0.010, 4, Iron, false, false);
        OrientedBox(sWood, new Vector3d(0, 0, -0.34), new(0.32, 0, 0), new(0, 0.025, 0), new(0, 0, 0.20), WoodPale);
        OrientedBox(sIron, new Vector3d(0, 0, -0.34), new(0.34, 0, 0), new(0, 0.030, 0), new(0, 0, 0.025), Iron);
        // carved lantern emblem on both sides of the sign
        OrientedBox(sWood, new Vector3d(0, -0.028, -0.34), new(0.08, 0, 0), new(0, 0.008, 0), new(0, 0, 0.11), new Color(0.76f, 0.56f, 0.24f));
        var wNode = sWood.Node(stoneMat); wNode.Layers = VillageSlope.Surroundings; signPivot.AddChild(wNode);
        var iNode = sIron.Node(ironMat); iNode.Layers = VillageSlope.Surroundings; signPivot.AddChild(iNode);
        built.ExtraTriangles += sWood.TriangleCount + sIron.TriangleCount;
        built.SwayingSigns.Add((signPivot, 0.8, 0.11));
    }

    /// <summary>Dark framing silhouettes in the lower corners south of the well square (strictly <= 0.48 m high).</summary>
    private static void LowerCornerShapes(MeshBin stone, MeshBin wood, MeshBin iron)
    {
        var darkStone = new Color(0.14f, 0.15f, 0.18f);
        var darkWood = new Color(0.13f, 0.11f, 0.10f);

        // lower-left corner (south of y = 0, x = -0.3..3.4): dark stone bollards, low chain, mossy boulders and timber beam
        foreach (double x in new[] { 0.4, 2.2 })
            Cylinder(stone, new Vector3d(x, -0.35, -0.10), new Vector3d(x, -0.35, 0.46), 0.16, 0.12, 7, darkStone);
        // sagging low chain between bollards (height <= 0.36 m)
        for (int i = 0; i < 6; i++)
        {
            double t0 = i / 6.0, t1 = (i + 1) / 6.0;
            double z0 = 0.38 - 0.14 * 4 * t0 * (1 - t0);
            double z1 = 0.38 - 0.14 * 4 * t1 * (1 - t1);
            Cylinder(iron, new Vector3d(0.4 + 1.8 * t0, -0.35, z0), new Vector3d(0.4 + 1.8 * t1, -0.35, z1), 0.016, 0.016, 4, Iron, false, false);
        }
        Rock(stone, new Vector3d(-0.15, -0.55, -0.05), 0.55, 0.45, 0.44, 301, darkStone);
        Rock(stone, new Vector3d(1.30, -0.78, -0.05), 0.48, 0.38, 0.36, 303, Shade(Moss, 0.55f));
        OrientedBox(wood, new Vector3d(2.95, -0.52, 0.14), new(0.62, -0.12, 0), new(0.04, 0.16, 0), new(0, 0, 0.14), darkWood);

        // lower-right corner (south of y = 0, x = 14.6..18.8): dark kerb stubs, boulders, mossy stones, low broken rim
        foreach (double x in new[] { 15.6, 17.6 })
            Cylinder(stone, new Vector3d(x, -0.35, -0.10), new Vector3d(x, -0.35, 0.46), 0.17, 0.13, 7, darkStone);
        Rock(stone, new Vector3d(16.6, -0.68, -0.05), 0.65, 0.48, 0.42, 307, darkStone);
        Rock(stone, new Vector3d(18.4, -0.52, -0.05), 0.58, 0.44, 0.45, 311, darkStone);
        Rock(stone, new Vector3d(14.8, -0.62, -0.05), 0.42, 0.35, 0.30, 313, Shade(Moss, 0.50f));
        // dark old wheel lying flat against the south kerb (max height 0.22 m)
        Wheel(wood, iron, new Vector3d(16.5, -0.30, 0.14), new Vector3d(0.15, 0.22, 0.96), 0.36, 0.06, 7, broken: true);
    }
}
