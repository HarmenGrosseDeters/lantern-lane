using Godot;
using g3;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Show-only flat-camera architectural depth for the 60 x 40 m Villa under <see cref="Eye.Low"/>:
/// - South camera edge: low 0.42 m stone kerb so nothing obscures fights.
/// - North, East, West walls and room dividers built to 6.6 m (&gt;= 6.4 m) with arched windows,
///   galleries strictly below 5 m (z = 3.25 - 3.45 m), sunken exterior floors (z = -1.45 to -1.55 m),
///   show-only stairs, and painted night distance (<c>distance.gdshader</c>) behind every exterior opening.
/// - Neutral grey shapes across all five grey rooms; the finished Library art lives in <see cref="VillaLibraryArt"/>.
/// - Every show piece casts ZERO shadows (<c>CastShadow = Off</c>); outside lamps are weak and short-range (3.5 - 4.8 m).
/// </summary>
public sealed partial class VillaGreyWorld
{
    private const double WallH = 6.6;

    private void BuildFlatCameraDepth()
    {
        var wallGrey = new Color(0.54f, 0.54f, 0.56f);
        var darkGrey = new Color(0.36f, 0.37f, 0.40f);
        var paleGrey = new Color(0.64f, 0.63f, 0.62f);
        var stairGrey = new Color(0.46f, 0.46f, 0.49f);
        var lampWarm = new Color(0.95f, 0.78f, 0.46f);

        // 1. South exterior kerb (<= 0.42 m, open camera side across the entire 60 m south facade) + south stone apron so low views never show black void
        AddBox(sharedFixtureWallBin, null, -0.6, -0.55, 60.6, 0.0, -0.05, 0.42, darkGrey, false);
        AddBox(sharedFixtureWallBin, null, -8.5, -5.5, 67.5, -0.55, -0.35, -0.02, new Color(0.24f, 0.24f, 0.27f), false);

        // 2. Doorway lintel headers spanning the 3.6 m doorways in the north-south spine walls (X = 19.5..20.5, 39.5..40.5)
        foreach (double x0 in new[] { 19.5, 39.5 })
        {
            foreach (var (y0, y1) in new[] { (12.8, 16.4), (31.8, 35.4) })
            {
                AddBox(sharedFixtureWallBin, null, x0, y0, x0 + 1.0, y1, 3.25, WallH, wallGrey, false);
                AddBox(sharedFixtureWallBin, null, x0 - 0.08, y0, x0 + 1.08, y1, 3.15, 3.35, paleGrey, false);
            }
        }

        // 3. Entrance Hall north divider (Y = 26.5..27.5): 6.6 m arched grand-stair gallery (< 5 m) looking toward House Chapel
        divHallChapelUpper = new Node3D { Name = "DivHallChapelUpper" };
        AddChild(divHallChapelUpper);
        var hallBin = new MeshBin();
        var hallGlow = new MeshBin();
        BuildArchedNorthSpan(hallBin, 20.5, 39.5, 26.5, 27.5, 0.48, WallH,
            lowerOpenings: new[] { (28.2, 31.8, 0.48, 3.15) },
            upperOpenings: new[] { (22.0, 26.2, 3.45, 5.10), (27.6, 32.4, 3.45, 5.20), (33.8, 38.0, 3.45, 5.10) },
            wallGrey, paleGrey);
        // Upper landing gallery walkway at z = 3.40 m (strictly < 5 m!) connecting the twin stairs
        AddBox(hallBin, null, 20.7, 25.0, 39.3, 26.55, 3.16, 3.40, stairGrey, false);
        AddBalustrade(hallBin, new Vector2d(21.2, 25.12), new Vector2d(38.8, 25.12), 3.40, 0.78, paleGrey);
        // Show-only upper stair risers continuing behind the rule stair stubs up to the z = 3.40 m landing
        for (int s = 0; s < 5; s++)
        {
            double z = 2.35 + (s + 1) * 0.21;
            double y0 = 25.0 + s * 0.30;
            AddBox(hallBin, null, 21.5, y0, 26.7, y0 + 0.32, z - 0.16, z, paleGrey, false);
            AddBox(hallBin, null, 33.3, y0, 38.5, y0 + 0.32, z - 0.16, z, paleGrey, false);
        }
        // Overhead transverse grey beams closing the top edge cleanly (z = 5.6..6.5)
        foreach (double bx in new[] { 24.0, 30.0, 36.0 })
            AddBox(hallBin, null, bx - 0.24, 24.4, bx + 0.24, 27.4, 5.65, 6.45, darkGrey, false);
        AddOutsideLamp(VillaRoomId.EntranceHall, hallBin, hallGlow, new Vector3d(30.0, 25.8, 4.1), 1.9f, 4.6f, darkGrey, lampWarm);
        Put(hallBin, wallMat, divHallChapelUpper);
        Put(hallGlow, glowMat, divHallChapelUpper);

        // 4. Conservatory: 6.6 m west glasshouse arcade opening to sunken night garden (-1.45 m) + 6.6 m north transom wall
        var consWestBin = new MeshBin();
        var consGlassBin = new MeshBin();
        BuildArchedWestSpan(consWestBin, -0.75, 0.0, 0.2, 19.0, 0.0, WallH,
            bays: new[] { (1.8, 5.2), (6.2, 9.6), (10.6, 14.0), (15.0, 18.2) },
            sillZ: 0.48, crownZ: 5.15, wallGrey, paleGrey);
        foreach (var (y0, y1) in new[] { (1.8, 5.2), (6.2, 9.6), (10.6, 14.0), (15.0, 18.2) })
        {
            AddBox(consGlassBin, null, -0.44, y0 + 0.05, -0.34, y1 - 0.05, 0.50, 4.95, new Color(0.68f, 0.84f, 0.90f), false);
            double ym = (y0 + y1) * 0.5;
            AddBox(consWestBin, null, -0.48, ym - 0.05, -0.30, ym + 0.05, 0.48, 5.05, darkGrey, false);
        }
        AddBox(consWestBin, null, -8.5, -1.0, -0.75, 20.5, -1.75, -1.45, darkGrey, false);
        AddBalustrade(consWestBin, new Vector2d(-8.2, 0.5), new Vector2d(-8.2, 19.2), -1.45, 0.72, stairGrey);
        for (int i = 0; i < 6; i++)
        {
            double sx = -1.1 - i * 0.42;
            double sz = -0.15 - i * 0.22;
            AddBox(consWestBin, null, sx - 0.44, 7.6, sx, 11.8, -1.45, sz, paleGrey, false);
        }
        AddBox(consWestBin, null, -5.8, 4.0, -4.0, 5.8, -1.45, -0.45, stairGrey, false);
        AddBox(consWestBin, null, -5.8, 13.6, -4.0, 15.4, -1.45, -0.45, stairGrey, false);
        AddOutsideLamp(VillaRoomId.Conservatory, consWestBin, sharedDepthGlowBin, new Vector3d(-3.2, 9.6, 0.9), 2.2f, 4.7f, darkGrey, lampWarm);
        Put(consWestBin, wallMat);
        Put(consGlassBin, glassMat);

        // Conservatory north divider (Y = 19.0..20.0): tall arched glass-and-stone transom wall peering into Library
        divConsLibUpper = new Node3D { Name = "DivConsLibUpper" };
        AddChild(divConsLibUpper);
        var divConsBin = new MeshBin();
        var divConsGlass = new MeshBin();
        BuildArchedNorthSpan(divConsBin, 0.0, 19.5, 19.0, 20.0, 0.48, WallH,
            lowerOpenings: new[] { (8.0, 11.6, 0.48, 3.25) },
            upperOpenings: new[] { (1.8, 6.8, 1.45, 5.05), (8.2, 11.4, 3.55, 5.15), (12.8, 17.8, 1.45, 5.05) },
            wallGrey, paleGrey);
        AddBox(divConsGlass, null, 1.9, 19.45, 6.7, 19.55, 1.50, 4.95, new Color(0.68f, 0.84f, 0.90f), false);
        AddBox(divConsGlass, null, 12.9, 19.45, 17.7, 19.55, 1.50, 4.95, new Color(0.68f, 0.84f, 0.90f), false);
        Put(divConsBin, wallMat, divConsLibUpper);
        Put(divConsGlass, glassMat, divConsLibUpper);

        // 5. Library exterior walls (X = -0.75..0.0 west & Y = 40.0..40.8 north, 6.6 m tall with real gothic north window opening!)
        if (!FurnishLibrary)
        {
            var libExtBin = new MeshBin();
            BuildArchedNorthSpan(libExtBin, -0.75, 19.5, 40.0, 40.8, 0.0, WallH,
                lowerOpenings: new[] { (7.4, 12.2, 0.70, 5.25) },
                upperOpenings: Array.Empty<(double, double, double, double)>(),
                DecorateLibrary ? new Color(0.32f, 0.30f, 0.40f) : wallGrey,
                DecorateLibrary ? new Color(0.42f, 0.40f, 0.50f) : paleGrey);
            BuildArchedWestSpan(libExtBin, -0.75, 0.0, 19.0, 40.8, 0.0, WallH,
                bays: new[] { (23.2, 26.8), (33.0, 36.8) },
                sillZ: 3.35, crownZ: 5.10,
                DecorateLibrary ? new Color(0.32f, 0.30f, 0.40f) : wallGrey,
                DecorateLibrary ? new Color(0.42f, 0.40f, 0.50f) : paleGrey);
            Put(libExtBin, wallMat);
        }

        // 6. Kitchen: 6.6 m east hearth chimney wall + sunken cellar stairwell (-1.55 m) + 6.6 m north service gallery (< 5 m)
        var kitEastBin = new MeshBin();
        BuildArchedEastSpan(kitEastBin, 60.0, 60.75, 0.2, 19.0, 0.0, WallH,
            bays: new[] { (2.4, 5.8), (13.8, 17.6) },
            sillZ: 0.95, crownZ: 4.95, wallGrey, paleGrey);
        AddBox(kitEastBin, null, 58.2, 7.6, 60.05, 12.4, 3.20, 4.70, wallGrey, false);
        AddBox(kitEastBin, null, 58.7, 8.2, 60.05, 11.8, 4.70, WallH, stairGrey, false);
        AddBox(kitEastBin, null, 60.75, 11.5, 67.2, 19.6, -1.85, -1.55, darkGrey, false);
        AddBox(kitEastBin, null, 66.8, 11.5, 67.4, 19.6, -1.55, 2.2, stairGrey, false);
        for (int i = 0; i < 8; i++)
        {
            double sy = 12.4 + i * 0.56;
            double sz = -1.55 + (i + 1) * 0.28;
            AddBox(kitEastBin, null, 62.6, sy, 65.8, sy + 0.58, -1.55, sz, paleGrey, false);
        }
        AddOutsideLamp(VillaRoomId.Kitchen, kitEastBin, sharedDepthGlowBin, new Vector3d(63.4, 15.2, 1.1), 2.3f, 4.6f, darkGrey, lampWarm);
        Put(kitEastBin, wallMat);

        // Kitchen north divider (Y = 19.0..20.0): 6.6 m arched kitchen gallery (< 5 m) looking toward Gallery
        divKitGalUpper = new Node3D { Name = "DivKitGalUpper" };
        AddChild(divKitGalUpper);
        var divKitBin = new MeshBin();
        BuildArchedNorthSpan(divKitBin, 40.5, 60.0, 19.0, 20.0, 0.48, WallH,
            lowerOpenings: new[] { (48.4, 52.0, 0.48, 3.20) },
            upperOpenings: new[] { (42.0, 47.0, 3.45, 5.05), (53.2, 58.2, 3.45, 5.05) },
            wallGrey, paleGrey);
        AddBox(divKitBin, null, 41.0, 17.9, 59.5, 19.05, 3.12, 3.35, stairGrey, false);
        AddBalustrade(divKitBin, new Vector2d(41.4, 18.02), new Vector2d(59.0, 18.02), 3.35, 0.72, paleGrey);
        Put(divKitBin, wallMat, divKitGalUpper);

        // 7. Gallery: 6.6 m north portrait arcade + 6.6 m east colonnade opening to sunken courtyard (-1.5 m) & upper cloister gallery (3.3 m)
        var galBin = new MeshBin();
        BuildArchedNorthSpan(galBin, 40.5, 60.75, 40.0, 40.8, 0.0, WallH,
            lowerOpenings: new[] { (43.0, 46.6, 1.35, 5.05), (55.2, 58.4, 1.35, 5.05) },
            upperOpenings: Array.Empty<(double, double, double, double)>(),
            wallGrey, paleGrey);
        foreach (double px in new[] { 48.2, 50.2 })
            AddBox(galBin, null, px - 0.72, 39.84, px + 0.72, 40.02, 1.45, 3.85, darkGrey, false);
        BuildArchedEastSpan(galBin, 60.0, 60.75, 19.0, 40.0, 0.0, WallH,
            bays: new[] { (21.8, 25.8), (27.8, 31.8), (33.8, 37.8) },
            sillZ: 0.48, crownZ: 4.85, wallGrey, paleGrey);
        AddBox(galBin, null, 60.75, 20.0, 67.5, 40.5, -1.80, -1.50, darkGrey, false);
        AddBalustrade(galBin, new Vector2d(67.1, 21.0), new Vector2d(67.1, 39.5), -1.50, 0.75, stairGrey);
        for (int i = 0; i < 14; i++)
        {
            double sy = 22.8 + i * 0.56;
            double sz = -1.50 + (3.30 - -1.50) * (i + 1) / 14.0;
            AddBox(galBin, null, 63.0, sy, 65.8, sy + 0.58, -1.50, sz, paleGrey, false);
        }
        AddBox(galBin, null, 62.4, 30.8, 66.8, 39.8, 3.04, 3.30, wallGrey, false);
        AddBalustrade(galBin, new Vector2d(62.55, 31.0), new Vector2d(62.55, 39.4), 3.30, 0.75, paleGrey);
        AddOutsideLamp(VillaRoomId.Gallery, galBin, sharedDepthGlowBin, new Vector3d(63.4, 29.8, 1.1), 2.3f, 4.8f, darkGrey, lampWarm);
        Put(galBin, wallMat);

        // 8. House Chapel: 6.6 m north chancel wall framing the Door to the Kuester with 3 tall lancet windows -> distance.gdshader!
        var chapBin = new MeshBin();
        BuildArchedNorthSpan(chapBin, 19.5, 40.5, 40.0, 40.8, 0.0, WallH,
            lowerOpenings: new[] { (22.6, 25.4, 1.35, 5.15), (28.0, 32.0, 3.35, 5.45), (34.6, 37.4, 1.35, 5.15) },
            upperOpenings: Array.Empty<(double, double, double, double)>(),
            wallGrey, paleGrey);
        AddBox(chapBin, null, 25.4, 39.15, 34.6, 40.0, 0.0, 0.24, paleGrey, false);
        AddBox(chapBin, null, 20.5, 29.0, 22.3, 38.8, 3.16, 3.40, stairGrey, false);
        AddBalustrade(chapBin, new Vector2d(22.2, 29.2), new Vector2d(22.2, 38.6), 3.40, 0.75, paleGrey);
        AddBox(chapBin, null, 37.7, 29.0, 39.5, 38.8, 3.16, 3.40, stairGrey, false);
        AddBalustrade(chapBin, new Vector2d(37.8, 29.2), new Vector2d(37.8, 38.6), 3.40, 0.75, paleGrey);
        foreach (double bx in new[] { 23.2, 27.2, 32.8, 36.8 })
            AddBox(chapBin, null, bx - 0.22, 37.8, bx + 0.22, 40.2, 5.45, WallH, darkGrey, false);
        AddOutsideLamp(VillaRoomId.HouseChapel, chapBin, sharedDepthGlowBin, new Vector3d(26.4, 39.1, 4.0), 1.85f, 4.5f, darkGrey, lampWarm);
        AddOutsideLamp(VillaRoomId.HouseChapel, chapBin, sharedDepthGlowBin, new Vector3d(33.6, 39.1, 4.0), 1.85f, 4.5f, darkGrey, lampWarm);
        Put(chapBin, wallMat);

        // 9. Painted distant night sky, moon & fir ridges wrapping the entire Villa (distance.gdshader, CastShadow = Off)
        BuildNightDistance();
    }

    private void AddOutsideLamp(VillaRoomId room, MeshBin bracketBin, MeshBin glowBin, Vector3d at, float energy, float range, Color ironCol, Color flameCol)
    {
        AddBox(bracketBin, null, at.x - 0.10, at.y - 0.10, at.x + 0.10, at.y + 0.10, at.z - 0.26, at.z - 0.04, ironCol, false);
        AddBox(glowBin, null, at.x - 0.07, at.y - 0.07, at.x + 0.07, at.y + 0.07, at.z - 0.04, at.z + 0.18, flameCol, false);
        var light = new OmniLight3D
        {
            Position = MeshBin.ToGodot(at),
            LightColor = new Color(1.0f, 0.70f, 0.34f),
            LightEnergy = energy,
            OmniRange = Math.Clamp(range, 3.0f, 5.0f),
            OmniAttenuation = 1.3f,
            ShadowEnabled = false
        };
        AddChild(light);
        outsideLights.Add((room, light));
    }

    private void BuildNightDistance()
    {
        const int n = 48;
        const float r = 95f, low = -38f, high = 36f;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < n; i++)
        {
            void P(int k, bool up)
            {
                float u = (float)k / n;
                float a = Mathf.Pi * (1.28f - 1.56f * u);
                tool.SetUV(new Vector2(u * 0.55f, (up ? high : low) / r));
                tool.AddVertex(new Vector3(30f + r * Mathf.Cos(a), up ? high : low, -20f - r * Mathf.Sin(a)));
            }
            P(i, false); P(i, true); P(i + 1, true);
            P(i, false); P(i + 1, true); P(i + 1, false);
        }
        var mat = Stage.Shade("distance");
        if (StrongLight.Runs) mat.SetShaderParameter("weight", 0.4f);
        AddChild(new MeshInstance3D
        {
            Mesh = tool.Commit(),
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private static void BuildArchedNorthSpan(
        MeshBin bin, double xMin, double xMax, double y0, double y1, double z0, double z1,
        (double X0, double X1, double Oz0, double Oz1)[] lowerOpenings,
        (double X0, double X1, double Oz0, double Oz1)[] upperOpenings,
        Color wallCol, Color trimCol)
    {
        // Build clean horizontal wall segments sliced around all openings (x breakpoints sorted)
        var xs = new SortedSet<double> { xMin, xMax };
        foreach (var o in lowerOpenings) { xs.Add(Math.Clamp(o.X0, xMin, xMax)); xs.Add(Math.Clamp(o.X1, xMin, xMax)); }
        foreach (var o in upperOpenings) { xs.Add(Math.Clamp(o.X0, xMin, xMax)); xs.Add(Math.Clamp(o.X1, xMin, xMax)); }
        var cuts = xs.ToArray();

        for (int i = 0; i < cuts.Length - 1; i++)
        {
            double a = cuts[i], b = cuts[i + 1];
            if (b - a < 0.05) continue;
            double mid = (a + b) * 0.5;
            var gaps = lowerOpenings.Concat(upperOpenings)
                .Where(o => mid >= o.X0 && mid <= o.X1)
                .OrderBy(o => o.Oz0)
                .ToList();

            double curZ = z0;
            foreach (var g in gaps)
            {
                if (g.Oz0 > curZ + 0.04)
                    AddBox(bin, null, a, y0, b, y1, curZ, g.Oz0, wallCol, false);
                // Arch haunches at top corners of the opening
                double w = b - a;
                double haunch = Math.Min(0.32, w * 0.16);
                AddBox(bin, null, a, y0, a + haunch, y1, Math.Max(g.Oz0, g.Oz1 - 0.55), g.Oz1, trimCol, false);
                AddBox(bin, null, b - haunch, y0, b, y1, Math.Max(g.Oz0, g.Oz1 - 0.55), g.Oz1, trimCol, false);
                curZ = Math.Max(curZ, g.Oz1);
            }
            if (z1 > curZ + 0.04)
                AddBox(bin, null, a, y0, b, y1, curZ, z1, wallCol, false);
        }

        // Cornice band at z = 3.35 m
        AddBox(bin, null, xMin, y0 - 0.08, xMax, y1 + 0.06, 3.26, 3.42, trimCol, false);
    }

    private static void BuildArchedWestSpan(
        MeshBin bin, double x0, double x1, double yMin, double yMax, double z0, double z1,
        (double Y0, double Y1)[] bays, double sillZ, double crownZ, Color wallCol, Color trimCol)
    {
        double cur = yMin;
        foreach (var (by0, by1) in bays)
        {
            if (by0 > cur + 0.05)
                AddBox(bin, null, x0, cur, x1, by0, z0, z1, wallCol, false);
            AddBox(bin, null, x0, by0, x1, by1, z0, sillZ, wallCol, false);
            double haunch = Math.Min(0.35, (by1 - by0) * 0.15);
            AddBox(bin, null, x0, by0, x1, by0 + haunch, crownZ - 0.55, crownZ, trimCol, false);
            AddBox(bin, null, x0, by1 - haunch, x1, by1, crownZ - 0.55, crownZ, trimCol, false);
            AddBox(bin, null, x0, by0, x1, by1, crownZ - 0.18, z1, wallCol, false);
            cur = by1;
        }
        if (yMax > cur + 0.05)
            AddBox(bin, null, x0, cur, x1, yMax, z0, z1, wallCol, false);
    }

    private static void BuildArchedEastSpan(
        MeshBin bin, double x0, double x1, double yMin, double yMax, double z0, double z1,
        (double Y0, double Y1)[] bays, double sillZ, double crownZ, Color wallCol, Color trimCol) =>
        BuildArchedWestSpan(bin, x0, x1, yMin, yMax, z0, z1, bays, sillZ, crownZ, wallCol, trimCol);

    private static void AddBalustrade(MeshBin bin, Vector2d a, Vector2d b, double z, double h, Color col)
    {
        var d = (b - a).Normalized;
        double len = (b - a).Length;
        var n = new Vector2d(-d.y, d.x) * 0.08;
        AddQuadStrip(bin, a, b, n, z, z + 0.09, col);
        AddQuadStrip(bin, a, b, n * 1.15, z + h - 0.09, z + h, col);
        int posts = Math.Max(2, (int)(len / 0.75));
        for (int i = 0; i <= posts; i++)
        {
            var p = a + d * (len * i / posts);
            AddBox(bin, null, p.x - 0.05, p.y - 0.05, p.x + 0.05, p.y + 0.05, z + 0.09, z + h - 0.09, col, false);
        }
    }

    private static void AddQuadStrip(MeshBin bin, Vector2d a, Vector2d b, Vector2d halfN, double z0, double z1, Color col)
    {
        Vector3d a0 = new(a.x - halfN.x, a.y - halfN.y, z0), b0 = new(b.x - halfN.x, b.y - halfN.y, z0);
        Vector3d c0 = new(b.x + halfN.x, b.y + halfN.y, z0), d0 = new(a.x + halfN.x, a.y + halfN.y, z0);
        Vector3d a1 = new(a0.x, a0.y, z1), b1 = new(b0.x, b0.y, z1), c1 = new(c0.x, c0.y, z1), d1 = new(d0.x, d0.y, z1);
        bin.Tri(a1, b1, c1, new(0, 0, 1), col); bin.Tri(a1, c1, d1, new(0, 0, 1), col);
        bin.Tri(a0, c0, b0, new(0, 0, -1), col); bin.Tri(a0, d0, c0, new(0, 0, -1), col);
        var sideOut = new Vector3d(-halfN.x, -halfN.y, 0).Normalized;
        bin.Tri(a0, b0, b1, sideOut, col); bin.Tri(a0, b1, a1, sideOut, col);
        bin.Tri(c0, d0, d1, -sideOut, col); bin.Tri(c0, d1, c1, -sideOut, col);
    }
}
