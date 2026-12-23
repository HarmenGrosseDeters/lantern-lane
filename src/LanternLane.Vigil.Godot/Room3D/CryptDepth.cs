using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Neutral grey-shapes surround for the Low Crypt under the flat camera (<see cref="Eye.Low"/>).
/// Kept in its own partial file so <see cref="ChoirPlace"/> stays minimal and unaffected by parallel work.
/// - Fighting floor (22 x 14 m) remains completely flat and matches the rules verbatim.
/// - North far wall and East/West colonnades reach 6.6 m with arches, an upper gallery below 5 m (z = 3.35 m),
///   recessed lower crypt aisles (z = -1.5 m / -1.4 m), and show-only stairs (including a stair up toward the Villa).
/// - South camera side is only a low 0.38 m kerb so nothing obscures the fight.
/// - Show pieces cast zero shadows; outside lamps are weak and short-range (4.4 - 4.6 m).
/// </summary>
public sealed partial class ChoirPlace
{
    private void BuildCryptDepth()
    {
        var northBin = new MeshBin();
        var eastBin = new MeshBin();
        var westBin = new MeshBin();
        var southBin = new MeshBin();
        var glowBin = new MeshBin();

        var wallGrey = new Color(0.50f, 0.50f, 0.53f);
        var darkGrey = new Color(0.34f, 0.35f, 0.38f);
        var paleGrey = new Color(0.62f, 0.61f, 0.62f);
        var stairGrey = new Color(0.44f, 0.44f, 0.47f);
        var railGrey = new Color(0.56f, 0.56f, 0.58f);
        var lampWarm = new Color(0.95f, 0.78f, 0.48f);

        const double wallH = 6.6;
        const double galleryZ = 3.35; // strictly below 5 m so it reads cleanly in the upper third of Eye.Low
        const double apseZ = 0.54;
        const double eastLowZ = -1.50;
        const double westLowZ = -1.40;

        // 1. South side (camera side): low 0.16 m chamfered stone kerb continuing flat as stone paving down to Y = -5.8
        // (no south-facing vertical drop-off cliff, so the lower edge of Eye.Low is solid lit stonework with zero black strip)
        const double kerbZ = 0.16;
        AddCryptBox(southBin, -5.8, -5.8, east + 5.8, 0.02, -0.20, kerbZ - 0.02, new Color(0.30f, 0.30f, 0.33f));
        // Paved stone courses across the kerb/apron from Y = 0.02 down to Y = -5.8
        for (int row = 0; row < 5; row++)
        {
            double ry1 = 0.02 - row * 1.16;
            double ry0 = ry1 - 1.12;
            double stagger = (row % 2) * 0.72;
            for (double sx = -5.6 + stagger; sx < east + 5.6; sx += 1.44)
            {
                double x0 = Math.Max(-5.6, sx);
                double x1 = Math.Min(east + 5.6, sx + 1.38);
                if (x1 - x0 < 0.12) continue;
                float tone = 0.90f + 0.18f * (float)(0.5 + 0.5 * StoneMason.Noise(x0 * 1.3, ry0 * 1.3, 0.7));
                var slabCol = new Color(0.44f * tone, 0.42f * tone, 0.43f * tone);
                AddCryptBox(southBin, x0, ry0, x1, ry1, kerbZ - 0.03, kerbZ, slabCol);
            }
        }
        // Subtle chamfer edge coping along the two 45-degree south corners of the fighting floor
        AddCryptBeam(southBin, new Vector3d(-0.18, 1.05, kerbZ - 0.01), new Vector3d(1.05, -0.18, kerbZ - 0.01), 0.18, darkGrey);
        AddCryptBeam(southBin, new Vector3d(east - 1.05, -0.18, kerbZ - 0.01), new Vector3d(east + 0.18, 1.05, kerbZ - 0.01), 0.18, darkGrey);

        // 2. North far wall (Y = 14..14.65, full height 6.6 m) with 5 lower arches + 5 upper gallery arches
        var northBays = new (double X0, double X1)[]
        {
            (2.0, 4.8), (5.8, 8.6), (9.5, 12.5), (13.4, 16.2), (17.2, 20.0)
        };
        BuildArchedNorthWall(northBin, 0.8, east - 0.8, north, north + 0.65, 0.0, wallH, northBays, lowerCrown: 3.15, galleryZ: galleryZ, wallGrey, paleGrey);

        // North-west & north-east corner piers closing the 45-degree chamfer cleanly (matching wall tone)
        AddCryptBox(westBin, -0.7, north - 1.0, 1.0, north + 0.7, -0.1, wallH, wallGrey);
        AddCryptBox(eastBin, east - 1.0, north - 1.0, east + 0.7, north + 0.7, -0.1, wallH, wallGrey);

        // 3. Behind the North wall (Y = 14.05..18.6): stepped ossuary apse + upper gallery (< 5 m) + back vault wall + roof ribs
        // Three show-only steps up into the north apse
        for (int s = 0; s < 3; s++)
        {
            double y0 = north + 0.04 + s * 0.34;
            double z1 = apseZ * (s + 1) / 3.0;
            AddCryptBox(northBin, 1.4, y0, east - 1.4, y0 + 0.35, -0.05, z1, paleGrey);
        }
        // Apse floor + central grey bell-plinth block visible through central arch
        AddCryptBox(northBin, 0.8, north + 1.05, east - 0.8, north + 4.7, apseZ - 0.25, apseZ, darkGrey);
        AddCryptBox(northBin, 9.6, north + 2.3, 12.4, north + 3.6, apseZ, apseZ + 0.22, paleGrey);
        AddCryptBox(northBin, 10.1, north + 2.55, 11.9, north + 3.35, apseZ + 0.22, apseZ + 1.15, railGrey);
        // Back enclosing vault wall (Y = 18.6..19.2, full height 6.8 m) with recessed grey niches
        AddCryptBox(northBin, -5.6, north + 4.6, east + 5.6, north + 5.2, eastLowZ, wallH + 0.2, darkGrey);
        foreach (var (x0, x1) in northBays)
        {
            double cx = (x0 + x1) * 0.5;
            AddCryptBox(northBin, x0 - 0.25, north + 4.25, x0 + 0.15, north + 4.65, apseZ, wallH, wallGrey);
            AddCryptBox(northBin, x1 - 0.15, north + 4.25, x1 + 0.25, north + 4.65, apseZ, wallH, wallGrey);
            // Low recessed grey ossuary shelf inside each north niche
            AddCryptBox(northBin, cx - 0.85, north + 4.15, cx + 0.85, north + 4.62, apseZ, apseZ + 0.72, stairGrey);
        }

        // Upper north viewing gallery at z = 3.35 m (clearly visible below 5 m) + balustrade + overhead ceiling ribs
        AddCryptBox(northBin, 1.0, north + 2.4, east - 1.0, north + 4.65, galleryZ - 0.24, galleryZ, wallGrey);
        AddCryptBalustrade(northBin, new Vector2d(1.6, north + 2.48), new Vector2d(east - 1.6, north + 2.48), galleryZ, 0.78, paleGrey);
        // Show-only grey stone stair climbing up to the north gallery along the east apse bay
        for (int i = 0; i < 11; i++)
        {
            double t = (i + 1) / 11.0;
            double sx0 = east - 5.2 + i * 0.34;
            double sz = apseZ + (galleryZ - apseZ) * t;
            AddCryptBox(northBin, sx0, north + 1.25, sx0 + 0.36, north + 2.42, apseZ, sz, stairGrey);
        }
        // Overhead transverse grey vault ribs & ceiling soffit at z = 5.4..6.6 m (closes top edge cleanly)
        AddCryptBox(northBin, -5.6, north + 0.2, east + 5.6, north + 5.2, 6.25, wallH + 0.2, darkGrey);
        for (double x = 1.4; x <= east - 1.4; x += 3.8)
            AddCryptBox(northBin, x - 0.28, north + 0.1, x + 0.28, north + 4.65, 5.45, 6.25, wallGrey);

        // 4. East arcade wall (X = 22..22.65, full height 6.6 m) + sunken lower aisle (z = -1.5 m) + stair up to gallery (z = 3.1 m)
        var sideBays = new (double Y0, double Y1)[] { (1.8, 4.6), (5.6, 8.4), (9.4, 12.2) };
        BuildArchedSideWall(eastBin, east, east + 0.65, 0.8, north - 0.8, 0.0, wallH, sideBays, sillZ: 0.45, crownZ: 3.15, wallGrey, paleGrey);
        // Lower sunken east catacomb floor (1.5 m below fighting floor)
        AddCryptBox(eastBin, east + 0.6, -5.8, east + 5.4, north + 4.6, eastLowZ - 0.25, eastLowZ, stairGrey);
        // Far east enclosing wall (X = 27.4..28.0) with piers & ceiling slab
        AddCryptBox(eastBin, east + 5.4, -5.8, east + 6.0, north + 4.8, eastLowZ, wallH + 0.2, darkGrey);
        AddCryptBox(eastBin, east + 0.4, -5.8, east + 5.6, north + 4.8, 6.25, wallH + 0.2, darkGrey);
        for (double y = 1.5; y <= north + 2.5; y += 3.6)
            AddCryptBox(eastBin, east + 4.95, y - 0.30, east + 5.45, y + 0.30, eastLowZ, wallH, wallGrey);
        // Show-only grey stone stair climbing northwards in the sunken east aisle from z = -1.5 m up to z = 3.1 m
        for (int i = 0; i < 16; i++)
        {
            double sy = 2.0 + i * 0.48;
            double sz = eastLowZ + (3.10 - eastLowZ) * (i + 1) / 16.0;
            AddCryptBox(eastBin, east + 2.6, sy, east + 4.8, sy + 0.50, eastLowZ, sz, paleGrey);
        }
        AddCryptBox(eastBin, east + 2.2, 9.7, east + 5.35, north + 4.5, 2.82, 3.10, wallGrey);
        AddCryptBalustrade(eastBin, new Vector2d(east + 2.3, 9.8), new Vector2d(east + 2.3, north + 2.0), 3.10, 0.78, paleGrey);
        // Supporting piers under east gallery
        AddCryptBox(eastBin, east + 2.2, 9.8, east + 2.75, 10.35, eastLowZ, 2.85, darkGrey);
        AddCryptBox(eastBin, east + 2.2, 12.6, east + 2.75, 13.15, eastLowZ, 2.85, darkGrey);

        // 5. West arcade wall (X = -0.65..0.0, full height 6.6 m) + sunken west undercroft (z = -1.4 m) + stair down from Villa above
        BuildArchedSideWall(westBin, -0.65, 0.0, 0.8, north - 0.8, 0.0, wallH, sideBays, sillZ: 0.45, crownZ: 3.15, wallGrey, paleGrey);
        AddCryptBox(westBin, -5.4, -5.8, -0.6, north + 4.6, westLowZ - 0.25, westLowZ, stairGrey);
        AddCryptBox(westBin, -6.0, -5.8, -5.4, north + 4.8, westLowZ, wallH + 0.2, darkGrey);
        AddCryptBox(westBin, -5.6, -5.8, -0.4, north + 4.8, 6.25, wallH + 0.2, darkGrey);
        for (double y = 1.5; y <= north + 2.5; y += 3.6)
            AddCryptBox(westBin, -5.45, y - 0.30, -4.95, y + 0.30, westLowZ, wallH, wallGrey);
        // Show-only grand stair descending from Villa floor above (z = 3.6 m at north down to z = 0.0 m)
        for (int i = 0; i < 15; i++)
        {
            double sy = 3.6 + i * 0.52;
            double sz = 0.0 + 3.60 * (i + 1) / 15.0;
            AddCryptBox(westBin, -4.6, sy, -2.3, sy + 0.54, westLowZ, sz, paleGrey);
        }
        AddCryptBox(westBin, -5.3, 11.4, -2.0, north + 4.4, 3.32, 3.60, wallGrey);
        AddCryptBalustrade(westBin, new Vector2d(-2.1, 11.5), new Vector2d(-2.1, north + 2.0), 3.60, 0.78, paleGrey);

        // 6. Weak, short-range outside sconce lamps (4.2 - 4.5 m reach, tucked well outside the fighting floor)
        var lampSpots = new (Vector3d Pos, float Energy, float Range, MeshBin Target)[]
        {
            (new(6.8, north + 2.4, 2.3), 1.85f, 4.5f, northBin),
            (new(11.0, north + 2.4, 2.4), 1.95f, 4.5f, northBin),
            (new(15.2, north + 2.4, 2.3), 1.85f, 4.5f, northBin),
            (new(east + 3.4, 8.2, 1.4), 2.5f, 4.5f, eastBin),
            (new(east + 3.4, 13.4, 2.2), 2.4f, 4.5f, eastBin),
            (new(-3.4, 8.2, 1.4), 2.5f, 4.5f, westBin),
            (new(-3.4, 13.4, 2.2), 2.4f, 4.5f, westBin)
        };
        foreach (var (lp, energy, range, target) in lampSpots)
        {
            AddCryptBox(target, lp.x - 0.10, lp.y - 0.10, lp.x + 0.10, lp.y + 0.10, lp.z - 0.28, lp.z - 0.04, darkGrey);
            AddCryptBox(glowBin, lp.x - 0.07, lp.y - 0.07, lp.x + 0.07, lp.y + 0.07, lp.z - 0.04, lp.z + 0.18, lampWarm);
            Flame(lp, energy: energy, range: range);
        }

        // All show geometry uses CastShadow = Off (MeshBin.Node defaults to castsShadow: false)
        Put(northBin, stone);
        Put(eastBin, stone);
        Put(westBin, stone);
        Put(southBin, stone);
        Put(glowBin, glow);
    }

    private static void BuildArchedNorthWall(
        MeshBin bin, double xMin, double xMax, double y0, double y1, double z0, double z1,
        (double X0, double X1)[] bays, double lowerCrown, double galleryZ, Color wallCol, Color trimCol)
    {
        double cur = xMin;
        foreach (var (bx0, bx1) in bays)
        {
            if (bx0 > cur + 0.05)
                AddCryptBox(bin, cur, y0, bx0, y1, z0, z1, wallCol);

            // Lower arch haunches & spandrel between lowerCrown and gallery floor
            double w = bx1 - bx0;
            double spring = lowerCrown - 0.65;
            AddCryptBox(bin, bx0, y0, bx0 + w * 0.14, y1, spring, lowerCrown, trimCol);
            AddCryptBox(bin, bx1 - w * 0.14, y0, bx1, y1, spring, lowerCrown, trimCol);
            AddCryptBox(bin, bx0, y0, bx1, y1, lowerCrown - 0.24, galleryZ + 0.12, wallCol);

            // Upper gallery arch opening (z = galleryZ + 0.12 .. 4.95) and solid upper spandrel to wallH
            AddCryptBox(bin, bx0, y0, bx0 + w * 0.12, y1, 4.45, 4.95, trimCol);
            AddCryptBox(bin, bx1 - w * 0.12, y0, bx1, y1, 4.45, 4.95, trimCol);
            AddCryptBox(bin, bx0, y0, bx1, y1, 4.90, z1, wallCol);
            cur = bx1;
        }
        if (xMax > cur + 0.05)
            AddCryptBox(bin, cur, y0, xMax, y1, z0, z1, wallCol);

        // Moulded cornice ledge along gallery height
        AddCryptBox(bin, xMin, y0 - 0.10, xMax, y1 + 0.06, galleryZ - 0.12, galleryZ + 0.06, trimCol);
    }

    private static void BuildArchedSideWall(
        MeshBin bin, double x0, double x1, double yMin, double yMax, double z0, double z1,
        (double Y0, double Y1)[] bays, double sillZ, double crownZ, Color wallCol, Color trimCol)
    {
        double cur = yMin;
        foreach (var (by0, by1) in bays)
        {
            if (by0 > cur + 0.05)
                AddCryptBox(bin, x0, cur, x1, by0, z0, z1, wallCol);

            double w = by1 - by0;
            AddCryptBox(bin, x0, by0, x1, by1, z0, sillZ, wallCol);
            AddCryptBox(bin, x0, by0, x1, by0 + w * 0.14, crownZ - 0.55, crownZ, trimCol);
            AddCryptBox(bin, x0, by1 - w * 0.14, x1, by1, crownZ - 0.55, crownZ, trimCol);
            AddCryptBox(bin, x0, by0, x1, by1, crownZ - 0.22, z1, wallCol);
            cur = by1;
        }
        if (yMax > cur + 0.05)
            AddCryptBox(bin, x0, cur, x1, yMax, z0, z1, wallCol);
    }

    private static void AddCryptBalustrade(MeshBin bin, Vector2d a, Vector2d b, double z, double h, Color col)
    {
        var d = (b - a).Normalized;
        double len = (b - a).Length;
        var n = new Vector2d(-d.y, d.x) * 0.09;
        // Base + top rail
        AddCryptQuadStrip(bin, a, b, n, z, z + 0.10, col);
        AddCryptQuadStrip(bin, a, b, n * 1.2, z + h - 0.10, z + h, col);
        int posts = Math.Max(2, (int)(len / 0.65));
        for (int i = 0; i <= posts; i++)
        {
            var p = a + d * (len * i / posts);
            AddCryptBox(bin, p.x - 0.06, p.y - 0.06, p.x + 0.06, p.y + 0.06, z + 0.10, z + h - 0.10, col);
        }
    }

    private static void AddCryptQuadStrip(MeshBin bin, Vector2d a, Vector2d b, Vector2d halfN, double z0, double z1, Color col)
    {
        Vector3d a0 = new(a.x - halfN.x, a.y - halfN.y, z0), b0 = new(b.x - halfN.x, b.y - halfN.y, z0);
        Vector3d c0 = new(b.x + halfN.x, b.y + halfN.y, z0), d0 = new(a.x + halfN.x, a.y + halfN.y, z0);
        Vector3d a1 = new(a0.x, a0.y, z1), b1 = new(b0.x, b0.y, z1), c1 = new(c0.x, c0.y, z1), d1 = new(d0.x, d0.y, z1);
        bin.Tri(a1, b1, c1, new(0, 0, 1), col); bin.Tri(a1, c1, d1, new(0, 0, 1), col);
        var sideOut = new Vector3d(-halfN.x, -halfN.y, 0).Normalized;
        bin.Tri(a0, b0, b1, sideOut, col); bin.Tri(a0, b1, a1, sideOut, col);
        bin.Tri(c0, d0, d1, -sideOut, col); bin.Tri(c0, d1, c1, -sideOut, col);
    }

    private static void AddCryptBeam(MeshBin bin, Vector3d a, Vector3d b, double halfW, Color col)
    {
        var dir = b - a;
        if (dir.LengthSquared < 1e-8) return;
        var flat = new Vector2d(dir.x, dir.y).Normalized;
        var n = new Vector2d(-flat.y, flat.x) * halfW;
        AddCryptQuadStrip(bin, new Vector2d(a.x, a.y), new Vector2d(b.x, b.y), n, a.z - halfW, a.z + halfW, col);
    }

    private static void AddCryptBox(MeshBin bin, double x0, double y0, double x1, double y1, double z0, double z1, Color col)
    {
        Vector3d p000 = new(x0, y0, z0), p100 = new(x1, y0, z0), p110 = new(x1, y1, z0), p010 = new(x0, y1, z0);
        Vector3d p001 = new(x0, y0, z1), p101 = new(x1, y0, z1), p111 = new(x1, y1, z1), p011 = new(x0, y1, z1);
        var topCol = new Color(col.R * 1.06f, col.G * 1.06f, col.B * 1.06f);
        var sideCol = new Color(col.R * 0.92f, col.G * 0.92f, col.B * 0.94f);
        var botCol = new Color(col.R * 0.78f, col.G * 0.78f, col.B * 0.82f);
        bin.Tri(p001, p101, p111, new(0, 0, 1), topCol); bin.Tri(p001, p111, p011, new(0, 0, 1), topCol);
        bin.Tri(p000, p110, p100, new(0, 0, -1), botCol); bin.Tri(p000, p010, p110, new(0, 0, -1), botCol);
        bin.Tri(p000, p100, p101, new(0, -1, 0), sideCol); bin.Tri(p000, p101, p001, new(0, -1, 0), sideCol);
        bin.Tri(p110, p010, p011, new(0, 1, 0), sideCol); bin.Tri(p110, p011, p111, new(0, 1, 0), sideCol);
        bin.Tri(p010, p000, p001, new(-1, 0, 0), col); bin.Tri(p010, p001, p011, new(-1, 0, 0), col);
        bin.Tri(p100, p110, p111, new(1, 0, 0), col); bin.Tri(p100, p111, p101, new(1, 0, 0), col);
    }
}
