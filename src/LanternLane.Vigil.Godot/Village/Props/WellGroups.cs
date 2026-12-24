using Godot;
using g3;
using LanternLane.Vigil.Core.Village;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Village.Props.PropKit;

namespace LanternLane.Vigil.Godot.Village.Props;

/// <summary>
/// Step 3 — Three story groups around the well square, with calm fighting floor between them:
///   1. Abandoned market stall (NW) with torn awning, tilted crates, fallen wicker baskets and MultiMesh apples.
///   2. Cart with a broken wheel (SE) tilted on one corner, broken spokes and spilled hooped oak barrels.
///   3. Farm front door (N) with a worn bench, a child's wooden rocking horse and blocks, and animated washing lines.
/// Every element above 2 cm sits within 0.30 m of its rule obstacle or above head height (z &gt; 1.8 m).
/// </summary>
public static class WellGroups
{
    public sealed class Built
    {
        public List<(Node3D Node, double Phase, double Amp)> SwayingCloth { get; } = new();
        public List<(Node3D Node, double Phase, double Amp)> SwayingLamps { get; } = new();
        public int ExtraTriangles { get; set; }
    }

    public static Built Build(
        Node parent, VillageLayout lane, ShaderMaterial stoneMat, ShaderMaterial ironMat, ShaderMaterial glowMat,
        MeshBin stoneBin, MeshBin woodBin, MeshBin ironBin, MeshBin glowBin,
        List<(Vector3d Pos, float Energy, float Range)> lights)
    {
        var result = new Built();

        var stall = lane.Level.Obstacles.First(o => o.Name == "MarketStall");
        MarketStall(parent, stall.Center, -14 * Math.PI / 180, stoneMat, ironMat, glowMat, woodBin, ironBin, lights, result);

        var cart = lane.Level.Obstacles.First(o => o.Name == "Cart");
        BrokenCart(cart.Center, -24 * Math.PI / 180, woodBin, ironBin, glowBin, lights);

        var bench = lane.Level.Obstacles.First(o => o.Name == "DoorBench");
        FrontDoorGroup(parent, lane, bench.Center, 2 * Math.PI / 180, stoneMat, stoneBin, woodBin, ironBin, result);

        return result;
    }

    // ---------------------------------------------------------------- Group 1: Abandoned Market Stall

    private static void MarketStall(
        Node parent, Vector2d center, double yaw,
        ShaderMaterial stoneMat, ShaderMaterial ironMat, ShaderMaterial glowMat,
        MeshBin wood, MeshBin iron, List<(Vector3d Pos, float Energy, float Range)> lights, Built built)
    {
        var dx = Dir(yaw);
        var dy = Perp(yaw);
        var up = new Vector3d(0, 0, 1);
        Vector3d At(double lx, double ly, double lz) => new Vector3d(center.x, center.y, 0) + dx * lx + dy * ly + up * lz;

        // 4 corner timber posts (slightly taller in front to slant the rain off the back)
        foreach (double sx in new[] { -1.06, 1.06 })
        {
            OrientedBox(wood, At(sx, -0.50, 1.05), dx * 0.048, dy * 0.048, up * 1.05, WoodDark);
            OrientedBox(wood, At(sx, 0.50, 0.92), dx * 0.048, dy * 0.048, up * 0.92, WoodDark);
            // side cross-braces
            Cylinder(wood, At(sx, -0.48, 2.02), At(sx, 0.48, 1.78), 0.036, 0.034, 5, WoodMid);
        }
        // front and back awning beams
        Cylinder(wood, At(-1.14, -0.50, 2.04), At(1.14, -0.50, 2.04), 0.040, 0.040, 5, WoodDark);
        Cylinder(wood, At(-1.14, 0.50, 1.78), At(1.14, 0.50, 1.78), 0.040, 0.040, 5, WoodDark);

        // striped faded awning (4 cloth strips across the frame, one corner torn and sagging down!)
        for (int i = 0; i < 4; i++)
        {
            double x0 = -1.10 + i * 0.55, x1 = x0 + 0.54;
            var col = i % 2 == 0 ? ClothRed : Linen;
            var f0 = At(x0, -0.58, i == 3 ? 1.84 : 2.08);
            var f1 = At(x1, -0.58, i == 3 ? 1.62 : 2.08);
            var b0 = At(x0, 0.56, 1.80);
            var b1 = At(x1, 0.56, 1.80);
            var n = new Vector3d(0, 0.25, 0.96).Normalized;
            wood.Tri(f0, f1, b1, n, col);
            wood.Tri(f0, b1, b0, n, col);
            // front valance flap
            var v0 = f0 - up * 0.22; var v1 = f1 - up * (i == 3 ? 0.34 : 0.22);
            wood.Tri(v0, v1, f1, -dy, Shade(col, 0.85f));
            wood.Tri(v0, f1, f0, -dy, Shade(col, 0.85f));
        }

        // counter planks, trestle shelf and side boards
        OrientedBox(wood, At(0, 0, 0.84), dx * 1.12, dy * 0.54, up * 0.035, WoodMid);
        OrientedBox(wood, At(0, 0.06, 0.34), dx * 1.04, dy * 0.42, up * 0.025, WoodDark);
        OrientedBox(wood, At(0, -0.49, 0.44), dx * 1.06, dy * 0.025, up * 0.38, Shade(WoodMid, 0.88f));

        // tilted produce crates on the counter
        OrientedBox(wood, At(-0.62, 0.04, 1.02), dx * 0.30, dy * 0.22, up * 0.14, WoodPale);
        OrientedBox(wood, At(0.68, -0.02, 1.00), (dx + dy * 0.22).Normalized * 0.26, (dy - dx * 0.22).Normalized * 0.20, up * 0.13, WoodMid);

        // three woven wicker baskets: one upright on counter, two fallen on their sides within 0.24 m of the stall
        var wicker = new Color(0.56f, 0.45f, 0.28f);
        Basket(wood, At(0.08, 0.02, 0.88), up, 0.16, 0.22, 0.24, wicker);
        Basket(wood, At(-0.42, -0.68, 0.19), (-dy * 0.95 + dx * 0.30).Normalized, 0.15, 0.21, 0.28, Shade(wicker, 0.92f));
        Basket(wood, At(0.54, -0.70, 0.18), (-dy * 0.80 - dx * 0.58).Normalized, 0.14, 0.20, 0.26, Shade(wicker, 1.05f));

        // MultiMesh of 36 spilled faceted apples (on counter and rolling out of the fallen baskets within 0.26 m of stall)
        var appleProto = new MeshBin();
        Rock(appleProto, Vector3d.Zero, 0.052, 0.052, 0.048, 3, new Color(1, 1, 1));
        var appleInsts = new List<(Transform3D, Color)>();
        var rng = new RandomNumberGenerator { Seed = 5150 };
        for (int i = 0; i < 36; i++)
        {
            Vector3d p;
            if (i < 12)
                p = At(-0.62 + (rng.Randf() - 0.5) * 0.46, 0.04 + (rng.Randf() - 0.5) * 0.32, 1.15);
            else if (i < 24)
                p = At(-0.32 + (rng.Randf() - 0.5) * 0.72, -0.78 - rng.Randf() * 0.12, 0.014);
            else
                p = At(0.45 + (rng.Randf() - 0.5) * 0.70, -0.76 - rng.Randf() * 0.14, 0.014);
            var c = i % 3 == 0 ? new Color(0.58f, 0.16f, 0.14f)
                : i % 3 == 1 ? new Color(0.48f, 0.44f, 0.16f)
                : new Color(0.62f, 0.26f, 0.14f);
            appleInsts.Add((GameTransform(p, rng.Randf() * 6.28, 0, 0, 0.85 + 0.30 * rng.Randf()), c));
        }
        AddMultiMesh(parent, "StallApples", appleProto, appleInsts, stoneMat, VillageSlope.Surroundings);
        built.ExtraTriangles += appleProto.TriangleCount * appleInsts.Count;

        // hanging oil lantern pivoting from the front-west post (animated gently in Step 7)
        var pivotPos = At(-0.98, -0.58, 2.02);
        var pivot = new Node3D { Name = "StallLanternPivot", Position = MeshBin.ToGodot(pivotPos) };
        parent.AddChild(pivot);
        var lIron = new MeshBin();
        var lGlow = new MeshBin();
        Cylinder(lIron, Vector3d.Zero, new Vector3d(0, 0, -0.26), 0.010, 0.010, 4, Iron, false, false);
        Lantern(lIron, lGlow, new Vector3d(0, 0, -0.38), 0.11);
        var iNode = lIron.Node(ironMat); iNode.Layers = VillageSlope.Surroundings; pivot.AddChild(iNode);
        var gNode = lGlow.Node(glowMat); gNode.Layers = VillageSlope.Surroundings; pivot.AddChild(gNode);
        built.ExtraTriangles += lIron.TriangleCount + lGlow.TriangleCount;
        built.SwayingLamps.Add((pivot, 0.4, 0.075));
        lights.Add((At(-0.15, -0.70, 1.55), 1.55f, 4.8f));
    }

    // ---------------------------------------------------------------- Group 2: Cart with Broken Wheel & Spilled Barrels

    private static void BrokenCart(Vector2d center, double yaw, MeshBin wood, MeshBin iron, MeshBin glow, List<(Vector3d Pos, float Energy, float Range)> lights)
    {
        var dx = Dir(yaw);
        var dy = Perp(yaw);
        var up = new Vector3d(0, 0, 1);

        // tilt the whole cart down toward its broken north-west corner (-dx, +dy)
        double pitch = 0.11; // front-back tilt
        double roll = -0.14; // side tilt toward broken wheel
        var cDx = (dx * Math.Cos(pitch) + up * Math.Sin(pitch)).Normalized;
        var cDy = (dy * Math.Cos(roll) + up * Math.Sin(roll)).Normalized;
        var cUp = cDx.Cross(cDy).Normalized;
        cDy = cUp.Cross(cDx).Normalized;

        Vector3d Bed(double lx, double ly, double lz) => new Vector3d(center.x, center.y, 0.42) + cDx * lx + cDy * ly + cUp * lz;
        Vector3d Ground(double lx, double ly, double lz) => new Vector3d(center.x, center.y, 0) + dx * lx + dy * ly + up * lz;

        // chassis frame and axles
        foreach (double sy in new[] { -0.44, 0.44 })
            OrientedBox(wood, Bed(0, sy, 0.06), cDx * 1.10, cDy * 0.048, cUp * 0.05, WoodDark);
        Cylinder(wood, Bed(-0.62, -0.60, -0.02), Bed(-0.62, 0.60, -0.02), 0.048, 0.048, 6, WoodDark);
        Cylinder(wood, Bed(0.62, -0.60, -0.02), Bed(0.62, 0.60, -0.02), 0.048, 0.048, 6, WoodDark);

        // 3 intact spoked wheels + 1 broken wheel collapsed at (-0.62, +0.58)
        Wheel(wood, iron, Bed(0.62, -0.58, -0.02), cDy, 0.42, 0.065, 8);
        Wheel(wood, iron, Bed(0.62, 0.58, -0.02), cDy, 0.42, 0.065, 8);
        Wheel(wood, iron, Bed(-0.62, -0.58, -0.02), cDy, 0.44, 0.065, 8);
        // broken wheel canted awkwardly outward on the ground
        var brokenAxis = (cDy * 0.72 + up * 0.68).Normalized;
        Wheel(wood, iron, Ground(-0.68, 0.72, 0.16), brokenAxis, 0.44, 0.065, 8, broken: true);
        // loose broken spokes lying on the cobbles right beside the broken wheel (within 0.24 m of obstacle)
        Cylinder(wood, Ground(-0.92, 0.78, 0.03), Ground(-0.58, 0.88, 0.03), 0.018, 0.016, 5, WoodPale);
        Cylinder(wood, Ground(-0.36, 0.80, 0.03), Ground(-0.62, 0.86, 0.03), 0.018, 0.016, 5, WoodMid);

        // wagon floor and slatted wooden sides
        OrientedBox(wood, Bed(0, 0, 0.14), cDx * 1.12, cDy * 0.50, cUp * 0.032, WoodMid);
        foreach (double sy in new[] { -0.49, 0.49 })
        {
            OrientedBox(wood, Bed(0, sy, 0.36), cDx * 1.10, cDy * 0.028, cUp * 0.04, WoodMid);
            OrientedBox(wood, Bed(0, sy, 0.56), cDx * 1.12, cDy * 0.028, cUp * 0.04, WoodPale);
            for (double sx = -0.98; sx <= 1.00; sx += 0.49)
                OrientedBox(wood, Bed(sx, sy, 0.38), cDx * 0.028, cDy * 0.032, cUp * 0.24, WoodDark);
        }
        OrientedBox(wood, Bed(1.10, 0, 0.36), cDx * 0.028, cDy * 0.48, cUp * 0.22, WoodMid);
        // fallen tailboard angled down off the back
        OrientedBox(wood, Bed(-1.26, 0, -0.02), (cDx * 0.70 + cUp * 0.70).Normalized * 0.24, cDy * 0.46, (cUp * 0.70 - cDx * 0.70).Normalized * 0.026, WoodMid);

        // shafts sloping down to the east cobbles (within 0.28 m of obstacle)
        foreach (double sy in new[] { -0.30, 0.30 })
            Cylinder(wood, Bed(1.06, sy, 0.06), Ground(1.48, sy * 0.88, 0.06), 0.032, 0.026, 5, WoodDark);

        // oak barrels: one wedged inside the tilted cart, two spilled out beside it (within 0.25 m of obstacle)
        Barrel(wood, iron, Bed(0.24, -0.06, 0.18), Bed(0.24, -0.06, 0.86), 0.25);
        // rolled barrel lying on its side near the collapsed corner
        var bDir = (dx * 0.35 + dy * 0.93).Normalized;
        Barrel(wood, iron, Ground(-1.22, 0.26, 0.26), Ground(-1.22, 0.26, 0.26) + bDir * 0.68, 0.24);
        // second spilled barrel standing askew by the south-west corner
        Barrel(wood, iron, Ground(-0.98, -0.62, 0.0), Ground(-0.94, -0.64, 0.66), 0.24, col: Shade(WoodMid, 0.88f));

        // small abandoned cart lantern hanging on a bent hook on the front rail (weak warm accent on layer 2 only)
        var lampAt = Bed(-0.95, -0.58, 0.82);
        Cylinder(iron, Bed(-0.95, -0.50, 0.62), Bed(-0.95, -0.58, 0.96), 0.014, 0.012, 4, Iron);
        Lantern(iron, glow, lampAt, 0.095);
        lights.Add((lampAt + new Vector3d(-0.15, -0.25, 0.10), 1.05f, 4.2f));
    }

    // ---------------------------------------------------------------- Group 3: Front Door, Bench, Toy & Washing Line

    private static void FrontDoorGroup(
        Node parent, VillageLayout lane, Vector2d benchCenter, double yaw,
        ShaderMaterial stoneMat, MeshBin stone, MeshBin wood, MeshBin iron, Built built)
    {
        var dx = Dir(yaw);
        var dy = Perp(yaw);
        var up = new Vector3d(0, 0, 1);
        Vector3d At(double lx, double ly, double lz) => new Vector3d(benchCenter.x, benchCenter.y, 0) + dx * lx + dy * ly + up * lz;

        // worn timber bench against the farm wall beside the front door
        OrientedBox(wood, At(0, -0.04, 0.44), dx * 0.74, dy * 0.22, up * 0.028, WoodMid);
        // backrest slats and uprights
        foreach (double sx in new[] { -0.60, 0.60 })
        {
            OrientedBox(wood, At(sx, -0.18, 0.22), dx * 0.035, dy * 0.035, up * 0.22, WoodDark);
            OrientedBox(wood, At(sx, 0.14, 0.44), dx * 0.035, dy * 0.035, up * 0.44, WoodDark);
            OrientedBox(wood, At(sx, -0.02, 0.14), dx * 0.026, dy * 0.16, up * 0.026, WoodDark);
        }
        OrientedBox(wood, At(0, 0.16, 0.64), dx * 0.72, dy * 0.022, up * 0.042, WoodPale);
        OrientedBox(wood, At(0, 0.16, 0.80), dx * 0.72, dy * 0.022, up * 0.048, WoodMid);

        // low worn doorstep slab right in front of the farm door (z <= 0.018 m -> strictly < 2 cm!)
        var farm = lane.Houses.First(h => h.Name == "farm");
        if (farm.Doors.Length > 0)
        {
            var doorMid = farm.Doors[0] + new Vector2d(0, 0.78);
            OrientedBox(stone, new Vector3d(doorMid.x, doorMid.y, 0.009), dx * 0.68, dy * 0.28, up * 0.009, StonePale);
        }

        // child's wooden rocking horse + painted wooden blocks tucked right beside the bench (within 0.25 m of obstacle)
        var toyC = At(0.86, -0.04, 0);
        var tYaw = yaw - 0.35;
        var tDx = Dir(tYaw); var tDy = Perp(tYaw);
        Vector3d T(double lx, double ly, double lz) => toyC + tDx * lx + tDy * ly + up * lz;
        // curved wooden rockers
        foreach (double sy in new[] { -0.11, 0.11 })
        {
            Cylinder(wood, T(-0.26, sy, 0.06), T(0, sy, 0.02), 0.018, 0.018, 5, WoodDark);
            Cylinder(wood, T(0, sy, 0.02), T(0.26, sy, 0.06), 0.018, 0.018, 5, WoodDark);
            // angled legs
            Cylinder(wood, T(-0.14, sy, 0.04), T(-0.10, sy * 0.75, 0.28), 0.018, 0.018, 5, WoodPale);
            Cylinder(wood, T(0.14, sy, 0.04), T(0.10, sy * 0.75, 0.28), 0.018, 0.018, 5, WoodPale);
        }
        // body, painted saddle, neck and horse head
        OrientedBox(wood, T(0, 0, 0.30), tDx * 0.17, tDy * 0.075, up * 0.065, WoodPale);
        OrientedBox(wood, T(-0.01, 0, 0.37), tDx * 0.08, tDy * 0.080, up * 0.018, ClothRed);
        Cylinder(wood, T(0.12, 0, 0.31), T(0.22, 0, 0.47), 0.055, 0.042, 6, WoodPale);
        OrientedBox(wood, T(0.26, 0, 0.48), (tDx * 0.85 - up * 0.5).Normalized * 0.085, tDy * 0.042, (up * 0.85 + tDx * 0.5).Normalized * 0.045, WoodPale);
        // three tiny painted toy blocks beside the rocking horse
        OrientedBox(wood, At(0.68, -0.22, 0.045), dx * 0.045, dy * 0.045, up * 0.045, ClothRed);
        OrientedBox(wood, At(0.79, -0.26, 0.045), (dx + dy * 0.4).Normalized * 0.045, (dy - dx * 0.4).Normalized * 0.045, up * 0.045, new Color(0.24f, 0.38f, 0.52f));
        OrientedBox(wood, At(0.73, -0.24, 0.135), dx * 0.042, dy * 0.042, up * 0.042, Hay);

        // washing lines strung high above head height (z > 2.2 m) with animated hanging laundry
        // Line 1: NW from farm west corner to a timber clothes-post outside the west wall
        var postAt = new Vector2d(-0.35, 14.3);
        Cylinder(wood, new Vector3d(postAt.x, postAt.y, 0), new Vector3d(postAt.x, postAt.y, 3.05), 0.055, 0.048, 6, WoodDark);
        WashingLine(parent, stoneMat, iron,
            new Vector3d(postAt.x, postAt.y, 2.88), new Vector3d(3.2, 15.1, 2.78),
            new[] { (0.20, 0.62, 0.72, Linen), (0.45, 0.46, 0.58, ClothRed), (0.68, 0.52, 0.66, Shade(Linen, 0.92f)), (0.86, 0.34, 0.44, new Color(0.32f, 0.38f, 0.46f)) },
            built);

        // Line 2: high across the alley mouth from farm east eave to lowcot west eave
        var (cotC, farmC) = lane.Alleys[0];
        WashingLine(parent, stoneMat, iron,
            new Vector3d(farmC.x, farmC.y, 2.55), new Vector3d(cotC.x, cotC.y, 2.52),
            new[] { (0.28, 0.55, 0.70, Linen), (0.56, 0.42, 0.56, new Color(0.45f, 0.34f, 0.28f)), (0.80, 0.38, 0.50, Linen) },
            built);
    }

    private static void WashingLine(
        Node parent, ShaderMaterial mat, MeshBin ropeBin,
        Vector3d a, Vector3d b, (double T, double W, double Drop, Color Col)[] items, Built built)
    {
        // segmented sagging hemp rope
        const int segs = 10;
        Vector3d RopeAt(double t) => a + (b - a) * t - new Vector3d(0, 0, 0.24 * 4 * t * (1 - t));
        for (int i = 0; i < segs; i++)
            Cylinder(ropeBin, RopeAt((double)i / segs), RopeAt((double)(i + 1) / segs), 0.009, 0.009, 4, new Color(0.50f, 0.45f, 0.36f), false, false);

        var lineDir = new Vector3d(b.x - a.x, b.y - a.y, 0).Normalized;
        var outDir = new Vector3d(lineDir.y, -lineDir.x, 0);

        for (int i = 0; i < items.Length; i++)
        {
            var (t, w, drop, col) = items[i];
            var p = RopeAt(t);
            var pivot = new Node3D { Name = $"Wash_{built.SwayingCloth.Count}", Position = MeshBin.ToGodot(p) };
            parent.AddChild(pivot);
            var cBin = new MeshBin();
            // slight 2-row pleated cloth sheet hanging down from local z=0 to -drop
            double hw = w * 0.5;
            var tl = -lineDir * hw; var tr = lineDir * hw;
            var ml = -lineDir * hw + outDir * 0.05 + new Vector3d(0, 0, -drop * 0.52);
            var mr = lineDir * hw + outDir * 0.03 + new Vector3d(0, 0, -drop * 0.52);
            var bl = -lineDir * (hw * 0.96) - outDir * 0.04 + new Vector3d(0, 0, -drop);
            var br = lineDir * (hw * 0.96) + outDir * 0.05 + new Vector3d(0, 0, -drop);
            // front and back faces so both sides catch moon and lantern light
            cBin.Tri(tl, tr, mr, outDir, col); cBin.Tri(tl, mr, ml, outDir, col);
            cBin.Tri(ml, mr, br, outDir, Shade(col, 0.90f)); cBin.Tri(ml, br, bl, outDir, Shade(col, 0.90f));
            cBin.Tri(tr, tl, ml, -outDir, Shade(col, 0.85f)); cBin.Tri(tr, ml, mr, -outDir, Shade(col, 0.85f));
            cBin.Tri(mr, ml, bl, -outDir, Shade(col, 0.78f)); cBin.Tri(mr, bl, br, -outDir, Shade(col, 0.78f));
            var n = cBin.Node(mat);
            n.Layers = VillageSlope.Surroundings;
            pivot.AddChild(n);
            built.ExtraTriangles += cBin.TriangleCount;
            built.SwayingCloth.Add((pivot, i * 1.15 + t * 4.0, 0.14 + 0.05 * (i % 2)));
        }
    }
}
