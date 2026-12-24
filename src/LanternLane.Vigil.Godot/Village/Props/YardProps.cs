using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Village;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Village.Props.PropKit;

namespace LanternLane.Vigil.Godot.Village.Props;

/// <summary>
/// Yard objects (loaded hay cart, stone watering trough, stacked log pile) and the stone archway
/// bridging the two wings of the U-shaped manor. Every part is reusable by other places and levels.
/// </summary>
public static class YardProps
{
    public static void Build(
        VillageLayout lane, MeshBin stoneBin, MeshBin woodBin, MeshBin ironBin,
        MeshBin waterBin, MeshBin glowBin, List<(Vector3d Pos, float Energy, float Range)> lights)
    {
        foreach (var o in lane.Level.Obstacles)
        {
            switch (o.Name)
            {
                case "Haycart":
                    HayCart(woodBin, ironBin, o.Center, -14 * Math.PI / 180);
                    break;
                case "Trough":
                    Trough(stoneBin, woodBin, waterBin, o.Center, 1.5 * Math.PI / 180);
                    break;
                case "Logpile":
                    LogPile(woodBin, ironBin, o.Center, 25 * Math.PI / 180);
                    break;
            }
        }
        if (lane.Alleys.Count >= 2)
            ManorArchway(lane.Alleys[1], stoneBin, woodBin, ironBin, glowBin, lights);
    }

    /// <summary>A four-wheeled timber hay cart heaped with faceted golden hay bales and shafts resting on the ground.</summary>
    public static void HayCart(MeshBin wood, MeshBin iron, Vector2d center, double yaw)
    {
        var dx = Dir(yaw);
        var dy = Perp(yaw);
        var up = new Vector3d(0, 0, 1);
        Vector3d At(double lx, double ly, double lz) => new Vector3d(center.x, center.y, 0) + dx * lx + dy * ly + up * lz;

        // undercarriage beams and axles
        foreach (double sy in new[] { -0.46, 0.46 })
            OrientedBox(wood, At(0, sy, 0.56), dx * 1.15, dy * 0.05, up * 0.055, WoodDark);
        foreach (double sx in new[] { -0.78, 0.72 })
            Cylinder(wood, At(sx, -0.66, 0.44), At(sx, 0.66, 0.44), 0.05, 0.05, 6, WoodDark);

        // four spoked wheels (larger at the back)
        foreach (double sy in new[] { -0.64, 0.64 })
        {
            Wheel(wood, iron, At(-0.78, sy, 0.48), dy, 0.48, 0.07, 8);
            Wheel(wood, iron, At(0.72, sy, 0.39), dy, 0.39, 0.06, 7);
        }

        // bed planks and slatted side rails
        OrientedBox(wood, At(0, 0, 0.64), dx * 1.18, dy * 0.54, up * 0.035, WoodMid);
        foreach (double sy in new[] { -0.53, 0.53 })
        {
            OrientedBox(wood, At(0, sy, 0.96), dx * 1.16, dy * 0.03, up * 0.04, WoodMid);
            OrientedBox(wood, At(0, sy, 1.20), dx * 1.20, dy * 0.03, up * 0.035, WoodPale);
            for (double sx = -1.05; sx <= 1.06; sx += 0.42)
                OrientedBox(wood, At(sx, sy, 0.94), dx * 0.03, dy * 0.035, up * 0.30, WoodDark);
        }
        // front and back boards
        foreach (double sx in new[] { -1.16, 1.16 })
            OrientedBox(wood, At(sx, 0, 0.92), dx * 0.03, dy * 0.52, up * 0.25, WoodMid);

        // pulling shafts sloping down to rest on the cobbles (within 0.3 m of the obstacle)
        foreach (double sy in new[] { -0.34, 0.34 })
            Cylinder(wood, At(1.12, sy, 0.58), At(1.52, sy * 0.85, 0.07), 0.035, 0.028, 5, WoodDark);

        // heaped faceted hay mound + lashed rope bands
        Rock(wood, At(-0.35, 0.0, 0.72), 0.72, 0.56, 0.92, 11, Hay);
        Rock(wood, At(0.38, 0.04, 0.72), 0.68, 0.54, 0.86, 23, Shade(Hay, 0.94f));
        Rock(wood, At(0.02, -0.04, 0.95), 0.78, 0.50, 0.78, 37, Shade(Hay, 1.06f));
        foreach (double sx in new[] { -0.45, 0.45 })
            Cylinder(iron, At(sx, -0.55, 1.05), At(sx, 0.55, 1.05), 0.014, 0.014, 5, WoodDark);
    }

    /// <summary>A carved stone watering trough with dark water inside and a wooden spout post at one end.</summary>
    public static void Trough(MeshBin stone, MeshBin wood, MeshBin water, Vector2d center, double yaw)
    {
        var dx = Dir(yaw);
        var dy = Perp(yaw);
        var up = new Vector3d(0, 0, 1);
        Vector3d At(double lx, double ly, double lz) => new Vector3d(center.x, center.y, 0) + dx * lx + dy * ly + up * lz;

        // stone plinth feet
        foreach (double sx in new[] { -0.78, 0.78 })
            OrientedBox(stone, At(sx, 0, 0.12), dx * 0.20, dy * 0.40, up * 0.12, StoneDark);
        // hollowed stone basin (bottom + 4 bevelled rim walls)
        OrientedBox(stone, At(0, 0, 0.29), dx * 1.02, dy * 0.42, up * 0.09, StoneDark);
        foreach (double sy in new[] { -0.36, 0.36 })
            OrientedBox(stone, At(0, sy, 0.58), dx * 1.04, dy * 0.08, up * 0.24, StoneMid);
        foreach (double sx in new[] { -0.96, 0.96 })
            OrientedBox(stone, At(sx, 0, 0.58), dx * 0.08, dy * 0.42, up * 0.24, StoneMid);
        // slightly proud coping lip
        foreach (double sy in new[] { -0.37, 0.37 })
            OrientedBox(stone, At(0, sy, 0.83), dx * 1.06, dy * 0.095, up * 0.03, StonePale);
        foreach (double sx in new[] { -0.97, 0.97 })
            OrientedBox(stone, At(sx, 0, 0.83), dx * 0.095, dy * 0.44, up * 0.03, StonePale);

        // dark glossy water inside the basin
        var wCol = new Color(0.08f, 0.11f, 0.16f);
        var a = At(-0.87, -0.27, 0.72);
        var b = At(0.87, -0.27, 0.72);
        var c = At(0.87, 0.27, 0.72);
        var d = At(-0.87, 0.27, 0.72);
        water.Tri(a, b, c, up, wCol);
        water.Tri(a, c, d, up, wCol);

        // wooden pump/spout post at the west end
        Cylinder(wood, At(-1.02, 0.0, 0.0), At(-1.02, 0.0, 1.42), 0.085, 0.075, 7, WoodDark);
        Cylinder(wood, At(-1.00, 0.0, 1.12), At(-0.62, 0.0, 1.04), 0.04, 0.03, 6, WoodMid);
    }

    /// <summary>A timber log pile held by end stakes, with a chopping block and embedded axe beside it.</summary>
    public static void LogPile(MeshBin wood, MeshBin iron, Vector2d center, double yaw)
    {
        var dx = Dir(yaw);
        var dy = Perp(yaw);
        var up = new Vector3d(0, 0, 1);
        Vector3d At(double lx, double ly, double lz) => new Vector3d(center.x, center.y, 0) + dx * lx + dy * ly + up * lz;

        // end retaining stakes
        foreach (double sy in new[] { -0.58, 0.58 })
            foreach (double sx in new[] { -0.42, 0.42 })
                Cylinder(wood, At(sx, sy, 0.0), At(sx, sy, 1.05), 0.045, 0.038, 5, WoodDark);

        // tiered rows of stacked cut logs (bark outside, pale sawn end grain)
        var rng = new RandomNumberGenerator { Seed = 731 };
        int[] rowCounts = { 6, 5, 4, 3 };
        double z = 0.13;
        for (int row = 0; row < rowCounts.Length; row++)
        {
            int n = rowCounts[row];
            double span = (n - 1) * 0.21;
            for (int i = 0; i < n; i++)
            {
                double ly = -span * 0.5 + i * 0.21 + (rng.Randf() - 0.5) * 0.025;
                double r = 0.095 + 0.022 * rng.Randf();
                double halfLen = 0.72 + 0.10 * rng.Randf();
                double shift = (rng.Randf() - 0.5) * 0.08;
                var bark = Shade(WoodDark, 0.85f + 0.30f * rng.Randf());
                Cylinder(wood, At(shift - halfLen, ly, z), At(shift + halfLen, ly, z), r, r * 0.96, 7, bark, true, true, WoodPale);
            }
            z += 0.185;
        }

        // chopping block and hatchet tucked within 0.22 m of the west end
        Cylinder(wood, At(-0.96, -0.22, 0.0), At(-0.96, -0.22, 0.54), 0.21, 0.19, 8, WoodDark, true, true, WoodPale);
        // axe blade embedded in the block + angled ash handle
        OrientedBox(iron, At(-0.94, -0.22, 0.58), dx * 0.09, dy * 0.015, up * 0.06, Iron);
        Cylinder(wood, At(-0.92, -0.22, 0.59), At(-0.62, -0.18, 0.94), 0.022, 0.018, 5, WoodPale);
    }

    /// <summary>
    /// Bridges the open archway between the two manor wings above z = 2.15 m: cut-stone arch piers,
    /// voussoir arch ring, barrel vault ceiling, slate pitched roof matching the manor's eaves and ridge,
    /// and a warm hanging lantern inside the passage.
    /// </summary>
    public static void ManorArchway(
        (Vector2d A, Vector2d B) mouth, MeshBin stone, MeshBin wood, MeshBin iron,
        MeshBin glow, List<(Vector3d Pos, float Energy, float Range)> lights)
    {
        // A is east archway corner, B is west archway corner
        var across = (mouth.A - mouth.B).Normalized;
        double span = (mouth.A - mouth.B).Length;
        var along = new Vector2d(-across.y, across.x);
        if (along.y < 0) along = -along;
        var mid = (mouth.A + mouth.B) * 0.5;
        const double depth = 5.0; // matches the manor middle wing depth (0.625..5.625)
        const double eaves = VillageLayout.Eaves;
        const double ridge = 4.45;
        const double spring = 1.65;
        double half = span * 0.5;

        Vector3d P(double x, double y, double z)
        {
            var q = mid + across * x + along * y;
            return new Vector3d(q.x, q.y, z);
        }
        var ax = new Vector3d(across.x, across.y, 0);
        var ay = new Vector3d(along.x, along.y, 0);
        var up = new Vector3d(0, 0, 1);

        // cut-stone jamb piers on both sides of the archway opening (hugging the two wing walls)
        foreach (double side in new[] { -1.0, 1.0 })
            foreach (double fy in new[] { 0.14, depth - 0.14 })
                OrientedBox(stone, P(side * (half - 0.10), fy, spring * 0.5), ax * 0.14, ay * 0.18, up * (spring * 0.5), StoneMid);

        // segmental stone arch ring on both front and back faces, plus masonry spandrel up to eaves
        const int segs = 10;
        double archRise = 0.68;
        for (int i = 0; i < segs; i++)
        {
            double t0 = (double)i / segs, t1 = (double)(i + 1) / segs;
            double a0 = Math.PI * (1 - t0), a1 = Math.PI * (1 - t1);
            double x0 = Math.Cos(a0) * (half - 0.08), z0 = spring + Math.Sin(a0) * archRise;
            double x1 = Math.Cos(a1) * (half - 0.08), z1 = spring + Math.Sin(a1) * archRise;
            var col = i % 2 == 0 ? StoneMid : StonePale;

            // soffit (underside of the barrel vault through the full 5 m depth)
            var v00 = P(x0, 0, z0); var v10 = P(x1, 0, z1);
            var v11 = P(x1, depth, z1); var v01 = P(x0, depth, z0);
            var inN = new Vector3d(-Math.Cos((a0 + a1) * 0.5) * across.x, -Math.Cos((a0 + a1) * 0.5) * across.y, -Math.Sin((a0 + a1) * 0.5));
            stone.Tri(v00, v10, v11, inN, Shade(StoneDark, 0.85f));
            stone.Tri(v00, v11, v01, inN, Shade(StoneDark, 0.85f));

            // south and north masonry spandrel faces from arch curve up to eaves
            var sFace = new Vector3d(-along.x, -along.y, 0);
            stone.Tri(P(x0, 0, z0), P(x1, 0, z1), P(x1, 0, eaves), sFace, col);
            stone.Tri(P(x0, 0, z0), P(x1, 0, eaves), P(x0, 0, eaves), sFace, col);
            var nFace = new Vector3d(along.x, along.y, 0);
            stone.Tri(P(x1, depth, z1), P(x0, depth, z0), P(x0, depth, eaves), nFace, col);
            stone.Tri(P(x1, depth, z1), P(x0, depth, eaves), P(x1, depth, eaves), nFace, col);
        }

        // dark timber tie-beam / lintel across the eaves
        OrientedBox(wood, P(0, -0.04, eaves - 0.06), ax * (half + 0.15), ay * 0.08, up * 0.09, WoodDark);
        OrientedBox(wood, P(0, depth + 0.04, eaves - 0.06), ax * (half + 0.15), ay * 0.08, up * 0.09, WoodDark);

        // continuous pitched slate roof joining the two manor wings smoothly
        var roofCol = new Color(0.42f, 0.42f, 0.48f);
        var roofDark = new Color(0.28f, 0.28f, 0.33f);
        double over = 0.22;
        double rw = half + 0.35;
        var sEaveL = P(-rw, -over, eaves - 0.06);
        var sEaveR = P(rw, -over, eaves - 0.06);
        var nEaveL = P(-rw, depth + over, eaves - 0.06);
        var nEaveR = P(rw, depth + over, eaves - 0.06);
        var rL = P(-rw, depth * 0.5, ridge);
        var rR = P(rw, depth * 0.5, ridge);
        var sNorm = new Vector3d(-along.x * 0.65, -along.y * 0.65, 0.76).Normalized;
        var nNorm = new Vector3d(along.x * 0.65, along.y * 0.65, 0.76).Normalized;
        stone.Tri(sEaveL, sEaveR, rR, sNorm, roofCol);
        stone.Tri(sEaveL, rR, rL, sNorm, roofCol);
        stone.Tri(nEaveR, nEaveL, rL, nNorm, roofDark);
        stone.Tri(nEaveR, rL, rR, nNorm, roofDark);

        // warm wrought-iron lantern hanging from the crown of the arch
        var crown = P(0, 1.35, spring + archRise);
        var lampAt = crown + new Vector3d(0, 0, -0.34);
        Cylinder(iron, crown, lampAt + new Vector3d(0, 0, 0.14), 0.012, 0.012, 4, Iron, false, false);
        Lantern(iron, glow, lampAt, 0.13);
        lights.Add((lampAt + new Vector3d(0, 0, -0.05), 1.45f, 6.2f));
    }
}
