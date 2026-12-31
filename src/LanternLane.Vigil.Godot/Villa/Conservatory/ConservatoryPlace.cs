using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Builds the Gothic Victorian glasshouse Conservatory (docs/vigil/first-loop.md #3, target docs/vigil/concepts/gothic/05-conservatory.jpg).
/// Every opaque material comes from <see cref="Surfaces.Of"/> and all fog/light from <see cref="Gloom"/>.
/// Rules-only shadow casters (<see cref="GeometryInstance3D.ShadowCastingSetting.ShadowsOnly"/>) keep lantern shadows exact and fast.
/// </summary>
public sealed partial class ConservatoryPlace : Node3D
{
    private const int StairSteps = 10;
    private const double WallXWest = -0.52, WallXEast = Conservatory.Width + 0.52;
    private const double WallYNorth = Conservatory.Depth + 0.14;
    private const double EavesZ = 5.4, RidgeZ = 7.4;

    private readonly DuelSimulation sim;
    private readonly Random rng = new(37);

    private readonly MeshBin floorBin = new();
    private readonly MeshBin wallBin = new();
    private readonly MeshBin stonePlainCutBin = new();
    private readonly MeshBin stonePlainBin = new();
    private readonly MeshBin ironCutBin = new();
    private readonly MeshBin ironBin = new();
    private readonly MeshBin brassBin = new();
    private readonly MeshBin soilBin = new();
    private readonly MeshBin woodBin = new();
    private readonly MeshBin fernBin = new();
    private readonly MeshBin terracottaBin = new();
    private readonly MeshBin outsideBin = new();
    private readonly MeshBin glassBin = new();
    private readonly MeshBin glowBin = new();
    private readonly MeshBin casterBin = new();

    private readonly List<MeshBin> solidForViewCheck = new();
    private readonly List<(OmniLight3D Light, float BaseEnergy, float Phase)> greenLamps = new();
    private readonly List<Node3D> fogVolumes = new();

    public Node3D ConservatoryDoorLeaf { get; private set; } = null!;
    public Node3D TerraceDoorLeaf { get; private set; } = null!;
    public Node3D FoldingMirrorNode { get; private set; } = null!;
    public OmniLight3D MirrorGlint { get; private set; } = null!;
    public DirectionalLight3D LightningFill { get; private set; } = null!;
    public ShaderMaterial OutsideMat { get; private set; } = null!;

    public int RoomTriangles { get; private set; }

    private double westDoorOpen, eastDoorOpen;
    private double clock;

    public ConservatoryPlace(DuelSimulation sim)
    {
        this.sim = sim;
        BuildFloorAndPipes();
        BuildColumnsAndRoofVault();
        BuildGlassWallsAndNorthWindow();
        BuildDividingWallStairAndTerrace();
        BuildPlantersAndClutter();
        BuildDoors();
        BuildFoldingMirror();
        BuildSouthKerb();
        BuildExteriorSkyline();
        BuildShadowCasters();
        Commit();
        BuildAtmosphereAndLights();
        LayStains();
    }

    public IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> SolidTriangles()
    {
        foreach (var bin in solidForViewCheck)
            foreach (var tri in bin.Triangles())
                yield return tri;
    }

    // ---- helper primitives ----

    private Color Vary(Color c, double amount)
    {
        float k = 1f + (float)((rng.NextDouble() * 2 - 1) * amount);
        return new Color(c.R * k, c.G * k, c.B * k, c.A);
    }

    private static WallFrame Frame(double x, double y, double turn = 0) =>
        new(new Vector2d(x, y), new Vector2d(Math.Cos(turn), Math.Sin(turn)), new Vector2d(Math.Sin(turn), -Math.Cos(turn)));

    private void Solid(MeshBin bin, Color colour, Action<List<HouseFacet>> make)
    {
        var facets = new List<HouseFacet>();
        make(facets);
        foreach (var f in facets)
        {
            var c = new Color(colour.R * f.Shade, colour.G * f.Shade, colour.B * f.Shade, 1f);
            bin.Tri(f.A, f.B, f.C, f.Outward, c);
        }
    }

    private static void Box(List<HouseFacet> to, double x0, double x1, double y0, double y1, double z0, double z1, float shade = 1) =>
        Gothic.Block(to, Frame(0, 0), x0, x1, z0, z1, -y1, -y0, HousePart.Stone, shade);

    private static void Slab(MeshBin bin, Vector2d[] ring, double z0, double z1, Color c, double bevel = 0.015)
    {
        var mid = ring.Aggregate(Vector2d.Zero, (s, p) => s + p) / ring.Length;
        Vector3d At(Vector2d p, double z) => new(p.x, p.y, z);
        var inner = ring.Select(p => p + (mid - p).Normalized * Math.Min(bevel, p.Distance(mid) * 0.4)).ToArray();
        for (int i = 0; i < ring.Length; i++)
        {
            int j = (i + 1) % ring.Length;
            Vector2d a = ring[i], b = ring[j], ia = inner[i], ib = inner[j];
            var o = (a + b) / 2 - mid;
            var side = new Vector3d(o.x, o.y, 0.25);
            bin.Tri(At(a, z0), At(b, z0), At(ib, z1), side, c * 0.88f);
            bin.Tri(At(a, z0), At(ib, z1), At(ia, z1), side, c * 0.88f);
        }
        for (int i = 1; i + 1 < inner.Length; i++)
            bin.Tri(At(inner[0], z1), At(inner[i], z1), At(inner[i + 1], z1), Vector3d.AxisZ, c);
    }

    private static void Tube(MeshBin bin, Vector3d a, Vector3d b, double r0, double r1, Color c, int sides = 8)
    {
        var d = b - a;
        if (d.Length < 1e-6) return;
        d = d.Normalized;
        var side = (Math.Abs(d.z) > 0.92 ? Vector3d.AxisX : d.Cross(Vector3d.AxisZ)).Normalized;
        var up = side.Cross(d);
        for (int i = 0; i < sides; i++)
        {
            double a0 = 2 * Math.PI * i / sides, a1 = 2 * Math.PI * (i + 1) / sides;
            Vector3d d0 = side * Math.Cos(a0) + up * Math.Sin(a0);
            Vector3d d1 = side * Math.Cos(a1) + up * Math.Sin(a1);
            var n = d0 + d1;
            float sh = i % 2 == 0 ? 1.07f : 0.92f;
            var col = new Color(c.R * sh, c.G * sh, c.B * sh, 1f);
            bin.Tri(a + d0 * r0, a + d1 * r0, b + d1 * r1, n, col);
            bin.Tri(a + d0 * r0, b + d1 * r1, b + d0 * r1, n, col);
        }
    }

    private static void AddBeam(MeshBin bin, Vector3d a, Vector3d b, double halfW, double halfH, Color c)
    {
        var d = b - a;
        if (d.Length < 1e-6) return;
        d = d.Normalized;
        var side = (Math.Abs(d.z) > 0.95 ? Vector3d.AxisX : d.Cross(Vector3d.AxisZ)).Normalized * halfW;
        var up = side.Normalized.Cross(d) * halfH;
        Vector3d[] p0 = { a - side - up, a + side - up, a + side + up, a - side + up };
        Vector3d[] p1 = { b - side - up, b + side - up, b + side + up, b - side + up };
        Vector3d[] ns = { -up, side, up, -side };
        for (int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4;
            var col = i == 2 ? c * 1.08f : i == 0 ? c * 0.78f : c * 0.94f;
            col.A = 1f;
            bin.Tri(p0[i], p0[j], p1[j], ns[i], col);
            bin.Tri(p0[i], p1[j], p1[i], ns[i], col);
        }
    }

    // ---- 1. Wet weathered flagstone floor, mirror puddles, and flat recessed brass heating pipes ----

    /// <summary>Rain comes through the broken panes: moss, lime, rust and cracks, sparingly.</summary>
    private void LayStains()
    {
        Vector3d up = new(0, 0, 1), north = new(0, 1, 0), south = new(0, -1, 0), west = new(-1, 0, 0);
        Stains.Lay(this, "moss-corner", new(6.6, 5.0, 0.02), up, north, 1.6, 1.4, 0.7, 0.08);
        Stains.Lay(this, "moss-corner", new(Conservatory.WallWestX, 16.0, 0.65), west, up, 1.6, 1.4, 0.85);
        Stains.Lay(this, "lime-streaks", new(Conservatory.WallWestX, 18.3, 0.9), west, up, 1.2, 1.4, 0.4);
        Stains.Lay(this, "rust-bolt", new(Conservatory.WallWestX, 14.6, 1.0), west, up, 1.3, 1.3, 0.9);
        Stains.Lay(this, "cracks-stone", new(8.25, Conservatory.TerraceMinY, 0.8), south, up, 1.2, 1.2, 0.7);
    }

    private void BuildFloorAndPipes()
    {
        // Dark wet sub-bed beneath the flagstones so joints never leak to void
        Solid(floorBin, ConservatoryLook.SlabDark * 0.62f, f =>
            Box(f, WallXWest - 0.2, WallXEast + 0.2, -0.4, WallYNorth + 0.3, -0.22, -0.015));

        const double tile = 0.75;
        // Pipe channels lie at x = 4.15 and x = 7.85 from y = 0.9 to y = 13.1 (framing the nave cleanly inside the columns)
        static bool InPipeChannel(double x, double y) =>
            y is >= 0.85 and <= 13.15 && (Math.Abs(x - 4.15) < 0.22 || Math.Abs(x - 7.85) < 0.22);

        for (int iy = 0; iy * tile < Conservatory.Depth; iy++)
            for (int ix = 0; ix * tile < Conservatory.Width; ix++)
            {
                double x0 = ix * tile, x1 = Math.Min(Conservatory.Width, x0 + tile);
                double y0 = iy * tile, y1 = Math.Min(Conservatory.Depth, y0 + tile);
                double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
                if (cx >= Conservatory.WallWestX && cy >= Conservatory.StairFootY) continue;
                bool alt = ((ix + iy) & 1) == 0;
                // Keep tile top strictly <= 0.012 m so floor stays flat
                double h = InPipeChannel(cx, cy) ? -0.008 : 0.003 + 0.007 * rng.NextDouble();
                var baseCol = alt ? ConservatoryLook.SlabLight : ConservatoryLook.SlabDark;
                // Slightly dampen side borders beneath planters and broken glass
                float edgeDim = cx < 1.3 || cx > Conservatory.Width - 1.3 ? 0.88f : 1.0f;
                var col = Vary(baseCol * edgeDim, 0.10);
                const double gap = 0.014;
                var ring = new Vector2d[]
                {
                    new(x0 + gap, y0 + gap), new(x1 - gap, y0 + gap), new(x1 - gap, y1 - gap), new(x0 + gap, y1 - gap)
                };
                Slab(floorBin, ring, -0.02, h, col, 0.016);
            }

        // Exterior walkway skirt outside the glass walls (0.52 m side strips so planters sit on stone)
        Solid(floorBin, ConservatoryLook.SlabDark * 0.80f, f =>
        {
            Box(f, WallXWest, 0.02, -0.1, Conservatory.Depth + 0.1, -0.05, 0.005);
            Box(f, Conservatory.Width - 0.02, WallXEast, -0.1, Conservatory.Depth + 0.1, -0.05, 0.005);
        });

        // Flat aged-brass heating pipes in recessed floor channels (top strictly <= 0.017 m per first-loop.md!)
        foreach (double px in new[] { 4.15, 7.85 })
        {
            // Dark cast-iron channel curb and flush grate bars
            Solid(ironBin, ConservatoryLook.IronDark, f =>
            {
                Box(f, px - 0.21, px - 0.17, 0.85, 13.15, -0.015, 0.011);
                Box(f, px + 0.17, px + 0.21, 0.85, 13.15, -0.015, 0.011);
                for (double y = 1.05; y < 13.0; y += 0.45)
                    Box(f, px - 0.18, px + 0.18, y - 0.016, y + 0.016, -0.012, 0.009);
            });
            // Twin flat-lying aged brass pipes inside the channel (radius 0.042 centered at z = -0.025 => top at +0.017 m)
            foreach (double off in new[] { -0.078, 0.078 })
            {
                Tube(brassBin, new(px + off, 0.90, -0.025), new(px + off, 13.10, -0.025), 0.042, 0.042, Vary(ConservatoryLook.Brass, 0.06), 8);
                for (double y = 1.6; y <= 12.6; y += 1.6)
                    Tube(brassBin, new(px + off, y - 0.045, -0.025), new(px + off, y + 0.045, -0.025), 0.043, 0.043, ConservatoryLook.Brass * 1.10f, 8);
            }
            // End manifold boxes flush with the floor
            Solid(ironBin, ConservatoryLook.Iron, f =>
            {
                Box(f, px - 0.17, px + 0.17, 0.82, 0.96, -0.02, 0.015);
                Box(f, px - 0.17, px + 0.17, 13.04, 13.18, -0.02, 0.015);
            });
        }

        // Cross-feed flat pipe connecting the channels along the south edge (y = 0.90)
        Tube(brassBin, new(4.15, 0.90, -0.026), new(7.85, 0.90, -0.026), 0.040, 0.040, ConservatoryLook.Brass, 8);

        // Dark cast-iron steam risers with small dull-brass collars tucked at the outer wall bays
        foreach (double wy in new[] { 3.0, 9.0, 15.0 })
        {
            Tube(ironBin, new(WallXWest + 0.16, wy, 0.0), new(WallXWest + 0.16, wy, EavesZ - 0.3), 0.042, 0.042, ConservatoryLook.IronDark, 6);
            Tube(ironBin, new(WallXEast - 0.16, wy, 0.0), new(WallXEast - 0.16, wy, EavesZ - 0.3), 0.042, 0.042, ConservatoryLook.IronDark, 6);
            foreach (double z in new[] { 1.5, 3.2 })
            {
                Tube(brassBin, new(WallXWest + 0.16, wy, z), new(WallXWest + 0.16, wy, z + 0.07), 0.056, 0.056, ConservatoryLook.Brass, 6);
                Tube(brassBin, new(WallXEast - 0.16, wy, z), new(WallXEast - 0.16, wy, z + 0.07), 0.056, 0.056, ConservatoryLook.Brass, 6);
            }
        }
    }

    // ---- 2. Three slender octagonal Gothic iron cover columns + cathedral glasshouse roof vault ----

    private void BuildColumnsAndRoofVault()
    {
        // The 3 rules-matching cover columns (cutaway-enabled; plinth strictly <= ColumnRadius = 0.52 so lurkers never clip!)
        foreach (var c in Conservatory.Columns)
        {
            double r = Conservatory.ColumnRadius;
            // Stepped octagonal stone plinth strictly inside the rules footprint (r * 0.88 = 0.46 m)
            Slab(stonePlainCutBin, Octagon(c, r * 0.88), -0.02, 0.42, Vary(ConservatoryLook.StonePlain, 0.06), 0.025);
            Slab(stonePlainCutBin, Octagon(c, r * 0.72), 0.42, 0.62, Vary(ConservatoryLook.StonePlain * 1.06f, 0.05), 0.02);
            // Cast-iron collar base
            Slab(ironCutBin, Octagon(c, r * 0.60), 0.62, 0.74, ConservatoryLook.Iron, 0.018);

            // Slender fluted octagonal cast-iron pier shaft (0.74..4.85 m)
            Tube(ironCutBin, new(c.x, c.y, 0.74), new(c.x, c.y, 4.88), r * 0.46, r * 0.42, Vary(ConservatoryLook.Iron, 0.06), 8);
            // Mid-shaft Gothic banding collar
            Tube(ironCutBin, new(c.x, c.y, 2.72), new(c.x, c.y, 2.84), r * 0.53, r * 0.53, ConservatoryLook.Iron * 1.08f, 8);
            // Moulded Gothic capital + abacus springing into vault ribs (4.85..5.48 m)
            Tube(ironCutBin, new(c.x, c.y, 4.82), new(c.x, c.y, 4.94), r * 0.54, r * 0.54, ConservatoryLook.Iron * 1.08f, 8);
            Tube(ironCutBin, new(c.x, c.y, 4.94), new(c.x, c.y, 5.36), r * 0.44, r * 0.78, ConservatoryLook.Iron * 1.05f, 8);
            Slab(ironCutBin, Octagon(c, r * 0.84), 5.36, 5.50, ConservatoryLook.Iron * 1.08f, 0.02);
            // 4 slim vertical colonnette ribs hugging the shaft
            for (int k = 0; k < 4; k++)
            {
                double a = k * Math.PI / 2;
                var off = new Vector2d(Math.Cos(a), Math.Sin(a)) * (r * 0.45);
                Tube(ironCutBin, new(c.x + off.x, c.y + off.y, 0.74), new(c.x + off.x, c.y + off.y, 4.88), 0.026, 0.024, ConservatoryLook.IronDark, 5);
            }
            // Creeping dead vine coiling gently around the lower plinth & shaft (strictly inside r * 0.88)
            BuildColumnVine(c, r * 0.48);

            // Overhead pointed vault ribs springing from column capital to outer bay & central ridge
            double wallX = c.x < Conservatory.Width / 2 ? WallXWest : WallXEast;
            PointedRib(ironCutBin, new(c.x, c.y, 5.45), new(wallX, c.y, EavesZ), 0.85, 0.065);
            PointedRib(ironCutBin, new(c.x, c.y, 5.45), new(Conservatory.Width / 2, c.y, RidgeZ), 0.55, 0.075);
        }

        // Full glasshouse iron arch bays every 3.0 m along the 21 m length (matching 05-conservatory.jpg cathedral nave!)
        for (double y = 0.0; y <= Conservatory.Depth + 0.01; y += 3.0)
        {
            PointedRib(ironBin, new(WallXWest, y, EavesZ), new(Conservatory.Width / 2, y, RidgeZ), 0.78, 0.085);
            PointedRib(ironBin, new(WallXEast, y, EavesZ), new(Conservatory.Width / 2, y, RidgeZ), 0.78, 0.085);
            OculusRing(ironBin, new(Conservatory.Width / 2, y, RidgeZ - 0.62), Vector3d.AxisX, Vector3d.AxisZ, 0.36, 0.036, 10);
            // Gothic spandrel rings on the haunches of each roof truss
            OculusRing(ironBin, new(2.6, y, EavesZ + 0.72), Vector3d.AxisX, Vector3d.AxisZ, 0.24, 0.026, 8);
            OculusRing(ironBin, new(Conservatory.Width - 2.6, y, EavesZ + 0.72), Vector3d.AxisX, Vector3d.AxisZ, 0.24, 0.026, 8);
        }

        // Longitudinal iron purlins & central ridge beam + glazed roof skylight panes
        double midX = Conservatory.Width / 2;
        AddBeam(ironBin, new(midX, -0.1, RidgeZ), new(midX, WallYNorth, RidgeZ), 0.09, 0.11, ConservatoryLook.Iron);
        foreach (double frac in new[] { 0.0, 0.35, 0.70 })
        {
            double lx = WallXWest + (midX - WallXWest) * frac;
            double rx = WallXEast - (WallXEast - midX) * frac;
            double z = EavesZ + (RidgeZ - EavesZ) * Math.Pow(frac, 0.85);
            AddBeam(ironBin, new(lx, -0.1, z), new(lx, WallYNorth, z), 0.05, 0.06, ConservatoryLook.Iron);
            AddBeam(ironBin, new(rx, -0.1, z), new(rx, WallYNorth, z), 0.05, 0.06, ConservatoryLook.Iron);
        }
        for (int s = 0; s < 2; s++)
        {
            double xOut = s == 0 ? WallXWest : WallXEast;
            var n = new Vector3d(s == 0 ? 0.3 : -0.3, 0, -1).Normalized;
            Vector3d a = new(xOut, 0, EavesZ), b = new(midX, 0, RidgeZ), c = new(midX, WallYNorth, RidgeZ), d = new(xOut, WallYNorth, EavesZ);
            glassBin.Tri(a, b, c, n, ConservatoryLook.GlassTint * 0.85f);
            glassBin.Tri(a, c, d, n, ConservatoryLook.GlassTint * 0.85f);
        }
    }

    private void BuildColumnVine(Vector2d c, double radius)
    {
        Vector3d prev = new(c.x + radius, c.y, 0.70);
        const int segs = 12;
        for (int i = 1; i <= segs; i++)
        {
            double t = (double)i / segs;
            double a = t * Math.PI * 2.4 + c.y;
            Vector3d next = new(c.x + Math.Cos(a) * radius, c.y + Math.Sin(a) * radius, 0.70 + t * 2.5);
            Tube(woodBin, prev, next, 0.018 * (1 - 0.5 * t), 0.016 * (1 - 0.55 * t), ConservatoryLook.DeadVine, 4);
            prev = next;
        }
    }

    private void PointedRib(MeshBin bin, Vector3d a, Vector3d b, double archBow, double thick)
    {
        const int segs = 7;
        Vector3d prev = a;
        for (int i = 1; i <= segs; i++)
        {
            double t = (double)i / segs;
            Vector3d p = a * (1 - t) + b * t;
            p.z += Math.Sin(t * Math.PI) * archBow;
            AddBeam(bin, prev, p, thick, thick * 1.25, ConservatoryLook.Iron);
            prev = p;
        }
    }

    private void OculusRing(MeshBin bin, Vector3d center, Vector3d uAxis, Vector3d vAxis, double r, double thick, int segs)
    {
        for (int i = 0; i < segs; i++)
        {
            double a0 = 2 * Math.PI * i / segs, a1 = 2 * Math.PI * (i + 1) / segs;
            Vector3d p0 = center + uAxis * (Math.Cos(a0) * r) + vAxis * (Math.Sin(a0) * r);
            Vector3d p1 = center + uAxis * (Math.Cos(a1) * r) + vAxis * (Math.Sin(a1) * r);
            AddBeam(bin, p0, p1, thick, thick, ConservatoryLook.Iron);
        }
    }

    // ---- 3. Pointed Gothic glass walls, broken panes, and grand north cathedral window ----

    private void BuildGlassWallsAndNorthWindow()
    {
        // West wall (x = WallXWest) & East wall (x = WallXEast), 7 Gothic bays of 3.0 m each
        // Bay 6 (y = 18..21) houses the 'conservatory' door on West and 'terrace' door on East!
        int[] brokenWest = { 1, 2, 4 };
        int[] brokenEast = { 0, 3 };

        for (int bay = 0; bay < 7; bay++)
        {
            double y0 = bay * 3.0, y1 = y0 + 3.0, ym = (y0 + y1) / 2;
            // West bay
            if (bay != 6)
                BuildLancetBay(WallXWest, y0, y1, inwardX: 1, sillZ: 0.92, springZ: 3.75, topZ: EavesZ, broken: brokenWest.Contains(bay));
            else
                BuildDoorWallBay(WallXWest, y0, y1, inwardX: 1, doorY: Conservatory.ConservatoryDoorY, baseZ: 0.0);

            // East bay
            if (bay != 6)
                BuildLancetBay(WallXEast, y0, y1, inwardX: -1, sillZ: bay == 5 ? 1.55 : 0.92, springZ: 3.75, topZ: EavesZ, broken: brokenEast.Contains(bay));
            else
                BuildDoorWallBay(WallXEast, y0, y1, inwardX: -1, doorY: Conservatory.TerraceDoorY, baseZ: Conservatory.TerraceHeight);

            // Slender iron wall pilasters between bays
            Solid(ironBin, ConservatoryLook.Iron, f =>
            {
                Box(f, WallXWest - 0.14, WallXWest + 0.14, y0 - 0.14, y0 + 0.14, 0, EavesZ + 0.1);
                Box(f, WallXEast - 0.14, WallXEast + 0.14, y0 - 0.14, y0 + 0.14, 0, EavesZ + 0.1);
            });
        }
        // Final north corner pilasters
        Solid(ironBin, ConservatoryLook.Iron, f =>
        {
            Box(f, WallXWest - 0.18, WallXWest + 0.18, WallYNorth - 0.18, WallYNorth + 0.18, 0, EavesZ + 0.2);
            Box(f, WallXEast - 0.18, WallXEast + 0.18, WallYNorth - 0.18, WallYNorth + 0.18, 0, EavesZ + 0.2);
        });

        // Grand north wall (y = WallYNorth): huge central pointed Gothic window + two flanking lancets
        BuildNorthCathedralWall();
    }

    private void BuildLancetBay(double x, double y0, double y1, int inwardX, double sillZ, double springZ, double topZ, bool broken)
    {
        double w = y1 - y0 - 0.32, ym = (y0 + y1) / 2;
        // Stone dado wall under the window sill with recessed panel moulding
        Solid(wallBin, Vary(ConservatoryLook.StoneWall, 0.06), f =>
        {
            Box(f, x - 0.22, x + 0.22, y0, y1, -0.05, sillZ);
            Box(f, x - 0.26, x + 0.26, y0 - 0.04, y1 + 0.04, sillZ, sillZ + 0.12, 1.12f);
        });

        var nOut = new Vector3d(inwardX, 0, 0);

        // Gothic pointed arch iron frame
        double rise = topZ - springZ - 0.18;
        var arch = Gothic.Arch(w, sillZ + 0.12, springZ, Math.Max(w * 0.55, rise), 7);
        for (int i = 1; i < arch.Length; i++)
        {
            int j = (i + 1) % arch.Length;
            if (j == 0) break;
            Vector3d a = new(x, ym + arch[i].x, arch[i].y);
            Vector3d b = new(x, ym + arch[j].x, arch[j].y);
            AddBeam(ironBin, a, b, 0.078, 0.095, ConservatoryLook.Iron);
        }
        // Two vertical mullions + 3 horizontal iron transoms + pointed sub-arches
        foreach (double dy in new[] { -w * 0.18, w * 0.18 })
            AddBeam(ironBin, new(x, ym + dy, sillZ + 0.12), new(x, ym + dy, springZ + rise * 0.52), 0.032, 0.04, ConservatoryLook.Iron);
        foreach (double z in new[] { sillZ + 0.95, sillZ + 1.90, springZ })
            AddBeam(ironBin, new(x, ym - w / 2, z), new(x, ym + w / 2, z), 0.026, 0.032, ConservatoryLook.Iron);
        // Gothic trefoil / quatrefoil tracery in the pointed arch head (matching 05-conservatory.jpg!)
        double oz = springZ + rise * 0.44;
        OculusRing(ironBin, new(x, ym, oz), Vector3d.AxisY, Vector3d.AxisZ, w * 0.17, 0.028, 10);
        OculusRing(ironBin, new(x, ym - w * 0.17, oz - 0.22), Vector3d.AxisY, Vector3d.AxisZ, w * 0.085, 0.022, 8);
        OculusRing(ironBin, new(x, ym + w * 0.17, oz - 0.22), Vector3d.AxisY, Vector3d.AxisZ, w * 0.085, 0.022, 8);
        OculusRing(ironBin, new(x, ym, oz + 0.24), Vector3d.AxisY, Vector3d.AxisZ, w * 0.075, 0.022, 8);

        // Glass panes: intact bays get rain-streaked glass; broken bays have a jagged hole with clinging shards!
        double gx = x - inwardX * 0.04;
        if (!broken)
        {
            glassBin.Tri(new(gx, ym - w / 2, sillZ + 0.12), new(gx, ym + w / 2, sillZ + 0.12), new(gx, ym + w / 2, springZ), nOut, ConservatoryLook.GlassTint);
            glassBin.Tri(new(gx, ym - w / 2, sillZ + 0.12), new(gx, ym + w / 2, springZ), new(gx, ym - w / 2, springZ), nOut, ConservatoryLook.GlassTint);
        }
        else
        {
            // Jagged shattered glass shards around the perimeter of the broken bay
            Color shard = new(0.55f, 0.68f, 0.56f, 0.52f);
            double zBot = sillZ + 0.14, zMid = sillZ + 1.45;
            glassBin.Tri(new(gx, ym - w / 2, zBot), new(gx, ym - w * 0.06, zBot), new(gx, ym - w / 2, zMid + 0.55), nOut, shard);
            glassBin.Tri(new(gx, ym - w / 2, zMid), new(gx, ym - w * 0.24, zBot + 0.35), new(gx, ym - w / 2, springZ), nOut, shard);
            glassBin.Tri(new(gx, ym + w / 2, zBot), new(gx, ym + w / 2, zMid + 0.35), new(gx, ym + w * 0.12, zBot), nOut, shard);
            glassBin.Tri(new(gx, ym - w / 2, springZ), new(gx, ym + w * 0.14, springZ), new(gx, ym - w * 0.28, zMid + 0.62), nOut, shard);
            glassBin.Tri(new(gx, ym + w / 2, springZ), new(gx, ym + w * 0.22, zMid + 0.72), new(gx, ym - w * 0.08, springZ), nOut, shard);
            // Scattered glass splinters lying flat (< 1 cm) on the stone floor near the broken sill
            for (int s = 0; s < 6; s++)
            {
                double sy = ym + (rng.NextDouble() - 0.5) * (w * 0.8);
                double sx = x + inwardX * (0.35 + 0.55 * rng.NextDouble());
                glassBin.Tri(new(sx, sy, 0.014), new(sx + 0.11, sy + 0.04, 0.014), new(sx + 0.03, sy - 0.09, 0.014), Vector3d.AxisZ, shard);
            }
        }
    }

    private void BuildDoorWallBay(double x, double y0, double y1, int inwardX, double doorY, double baseZ)
    {
        double half = Conservatory.DoorWidth / 2;
        Solid(wallBin, ConservatoryLook.StoneWall, f =>
        {
            Box(f, x - 0.26, x + 0.26, y0, doorY - half, -0.05, EavesZ);
            Box(f, x - 0.26, x + 0.26, doorY + half, y1, -0.05, EavesZ);
            Box(f, x - 0.26, x + 0.26, doorY - half - 0.1, doorY + half + 0.1, baseZ + Conservatory.DoorHeight, EavesZ);
            if (baseZ > 0.1) Box(f, x - 0.26, x + 0.26, y0, y1, -0.05, baseZ);
        });
        var frame = new WallFrame(new(x + inwardX * 0.16, doorY), new(0, 1), new(inwardX, 0));
        Solid(stonePlainBin, ConservatoryLook.StonePlain * 1.08f, f =>
        {
            Gothic.Block(f, frame, -half - 0.18, -half, baseZ, baseZ + Conservatory.DoorHeight, -0.18, 0.14);
            Gothic.Block(f, frame, half, half + 0.18, baseZ, baseZ + Conservatory.DoorHeight, -0.18, 0.14);
            Gothic.Block(f, frame, -half - 0.24, half + 0.24, baseZ + Conservatory.DoorHeight, baseZ + Conservatory.DoorHeight + 0.24, -0.22, 0.18, shade: 1.10f);
        });
        // Subtle green conservatory light glow in the door gap
        double gx = x - inwardX * 0.28;
        var n = new Vector3d(inwardX, 0, 0);
        glowBin.Tri(new(gx, doorY - half + 0.05, baseZ + 0.02), new(gx, doorY + half - 0.05, baseZ + 0.02), new(gx, doorY + half - 0.05, baseZ + Conservatory.DoorHeight - 0.05), n, ConservatoryLook.GreenLampGlow * 0.55f);
        glowBin.Tri(new(gx, doorY - half + 0.05, baseZ + 0.02), new(gx, doorY + half - 0.05, baseZ + Conservatory.DoorHeight - 0.05), new(gx, doorY - half + 0.05, baseZ + Conservatory.DoorHeight - 0.05), n, ConservatoryLook.GreenLampGlow * 0.55f);
    }

    private void BuildNorthCathedralWall()
    {
        double y = WallYNorth;
        Solid(wallBin, ConservatoryLook.StoneWall, f =>
        {
            Box(f, WallXWest - 0.2, Conservatory.WallEastX, y, y + 0.45, -0.05, 0.96);
            Box(f, Conservatory.WallEastX, WallXEast + 0.2, y, y + 0.45, -0.05, Conservatory.TerraceHeight + 0.72);
            // Moulded sill ledges along north wall
            Box(f, WallXWest - 0.2, Conservatory.WallEastX, y - 0.06, y + 0.48, 0.96, 1.08, 1.12f);
            Box(f, Conservatory.WallEastX, WallXEast + 0.2, y - 0.06, y + 0.48, Conservatory.TerraceHeight + 0.72, Conservatory.TerraceHeight + 0.84, 1.12f);
            // Heavy stone piers flanking the grand cathedral window
            Box(f, WallXWest - 0.2, 1.35, y, y + 0.45, 0.96, EavesZ + 0.2);
            Box(f, 7.25, 8.35, y, y + 0.45, 0.96, RidgeZ);
            Box(f, 11.45, WallXEast + 0.2, y, y + 0.45, Conservatory.TerraceHeight + 0.72, EavesZ + 0.2);
            // Upper spandrel masonry closing the gable neatly above the pointed arch
            Box(f, WallXWest - 0.2, WallXEast + 0.2, y, y + 0.45, RidgeZ - 0.25, RidgeZ + 1.2);
        });

        // Grand central pointed cathedral window (west nave: x = 1.4..7.2, height 1.0..7.1 m!)
        BuildNorthWindow(xCenter: 4.3, width: 5.5, sillZ: 1.06, springZ: 3.95, rise: 3.15, mullions: 4, bigRose: true);
        // Secondary tall pointed terrace window (east terrace: x = 8.4..11.4, height 2.3..6.0 m!)
        BuildNorthWindow(xCenter: 9.9, width: 2.8, sillZ: Conservatory.TerraceHeight + 0.82, springZ: 4.25, rise: 1.75, mullions: 2, bigRose: false);
    }

    private void BuildNorthWindow(double xCenter, double width, double sillZ, double springZ, double rise, int mullions, bool bigRose)
    {
        double y = WallYNorth + 0.08;
        var arch = Gothic.Arch(width, sillZ, springZ, rise, 9);
        for (int i = 1; i < arch.Length; i++)
        {
            int j = (i + 1) % arch.Length;
            if (j == 0) break;
            AddBeam(ironBin, new(xCenter + arch[i].x, y, arch[i].y), new(xCenter + arch[j].x, y, arch[j].y), 0.095, 0.11, ConservatoryLook.Iron);
        }
        // Slender vertical mullions
        for (int m = 1; m <= mullions; m++)
        {
            double x = xCenter - width / 2 + width * m / (mullions + 1);
            double distFromMid = Math.Abs(x - xCenter) / (width / 2);
            double top = springZ + rise * Math.Max(0.15, 1 - distFromMid * 0.92);
            AddBeam(ironBin, new(x, y, sillZ), new(x, y, top), 0.042, 0.05, ConservatoryLook.Iron);
        }
        // Horizontal iron transoms
        for (double z = sillZ + 1.02; z <= springZ + 0.05; z += 1.02)
            AddBeam(ironBin, new(xCenter - width / 2, y, z), new(xCenter + width / 2, y, z), 0.030, 0.036, ConservatoryLook.Iron);
        // Rose / quatrefoil tracery in the pointed head (just like 05-conservatory.jpg!)
        if (bigRose)
        {
            double rz = springZ + rise * 0.44;
            OculusRing(ironBin, new(xCenter, y, rz), Vector3d.AxisX, Vector3d.AxisZ, 0.88, 0.048, 16);
            OculusRing(ironBin, new(xCenter, y, rz), Vector3d.AxisX, Vector3d.AxisZ, 0.24, 0.032, 10);
            for (int k = 0; k < 4; k++)
            {
                double a = k * Math.PI / 2 + Math.PI / 4;
                OculusRing(ironBin, new(xCenter + Math.Cos(a) * 0.48, y, rz + Math.Sin(a) * 0.48), Vector3d.AxisX, Vector3d.AxisZ, 0.30, 0.032, 8);
            }
            // Flanking spandrel quatrefoils below the big rose
            OculusRing(ironBin, new(xCenter - 1.38, y, springZ + 0.55), Vector3d.AxisX, Vector3d.AxisZ, 0.34, 0.030, 10);
            OculusRing(ironBin, new(xCenter + 1.38, y, springZ + 0.55), Vector3d.AxisX, Vector3d.AxisZ, 0.34, 0.030, 10);
        }
        else
        {
            double rz = springZ + rise * 0.44;
            OculusRing(ironBin, new(xCenter, y, rz), Vector3d.AxisX, Vector3d.AxisZ, 0.44, 0.036, 10);
            OculusRing(ironBin, new(xCenter - 0.42, y, rz - 0.30), Vector3d.AxisX, Vector3d.AxisZ, 0.18, 0.025, 8);
            OculusRing(ironBin, new(xCenter + 0.42, y, rz - 0.30), Vector3d.AxisX, Vector3d.AxisZ, 0.18, 0.025, 8);
        }
        // Subtle leaded glass sheet
        glassBin.Tri(new(xCenter - width / 2, y + 0.05, sillZ), new(xCenter + width / 2, y + 0.05, sillZ), new(xCenter + width / 2, y + 0.05, springZ), new(0, -1, 0), ConservatoryLook.GlassTint * 0.65f);
        glassBin.Tri(new(xCenter - width / 2, y + 0.05, sillZ), new(xCenter + width / 2, y + 0.05, springZ), new(xCenter - width / 2, y + 0.05, springZ), new(0, -1, 0), ConservatoryLook.GlassTint * 0.65f);
    }

    // ---- 4. Solid dividing wall at x = 8, north-climbing stair, and 1.5 m raised terrace ----

    private void BuildDividingWallStairAndTerrace()
    {
        double wallTop = Conservatory.TerraceHeight + Loft.Parapet + 0.15; // 2.95 m (strictly > 2.8 m parapet)

        // Solid dividing wall x = 7.65..8.0, y = 13.7..21.0 (cutaway-enabled so fighters behind or on stairs stay visible!)
        Solid(stonePlainCutBin, ConservatoryLook.StonePlain, f =>
        {
            // Main dividing masonry wall + stepped base plinth
            Box(f, Conservatory.WallWestX, Conservatory.WallEastX, Conservatory.StairFootY, Conservatory.Depth + 0.12, -0.04, wallTop);
            Box(f, Conservatory.WallWestX - 0.05, Conservatory.WallEastX + 0.03, Conservatory.StairFootY - 0.05, Conservatory.Depth + 0.12, -0.04, 0.26, 0.90f);
            // Moulded stone coping along top of parapet
            Box(f, Conservatory.WallWestX - 0.06, Conservatory.WallEastX + 0.06, Conservatory.StairFootY - 0.06, Conservatory.Depth + 0.12, wallTop, wallTop + 0.14, 1.12f);
            // Gothic buttress pilasters dividing the west face of the wall into 3 architectural bays
            for (double py = 14.0; py <= 20.6; py += 2.15)
                Box(f, Conservatory.WallWestX - 0.07, Conservatory.WallWestX + 0.02, py - 0.14, py + 0.14, 0, wallTop, 1.06f);
            // West stair cheek block (x = 8.0..8.5, y = 13.7..16.5) stepping smoothly up beside the treads
            Box(f, Conservatory.WallEastX, Conservatory.StairMinX, Conservatory.StairFootY, Conservatory.TerraceMinY, -0.04, wallTop * 0.72);
            Box(f, Conservatory.WallEastX - 0.04, Conservatory.StairMinX + 0.04, Conservatory.StairFootY - 0.06, Conservatory.TerraceMinY + 0.04, wallTop * 0.72, wallTop * 0.72 + 0.12, 1.10f);
            // East stair cheek block against outer wall (x = 11.5..12.0, y = 13.7..16.5)
            Box(f, Conservatory.StairMaxX, Conservatory.Width + 0.12, Conservatory.StairFootY, Conservatory.TerraceMinY, -0.04, Conservatory.TerraceHeight + 0.85);
            // Carved stone newel piers at the foot of the stairs (x = 8.25 and 11.75, y = 13.7)
            Box(f, 7.95, 8.55, Conservatory.StairFootY - 0.25, Conservatory.StairFootY + 0.25, 0, 1.28, 1.05f);
            Box(f, 7.90, 8.60, Conservatory.StairFootY - 0.30, Conservatory.StairFootY + 0.30, 1.28, 1.38, 1.12f);
            Box(f, 11.45, 12.05, Conservatory.StairFootY - 0.25, Conservatory.StairFootY + 0.25, 0, 1.28, 1.05f);
            Box(f, 11.40, 12.10, Conservatory.StairFootY - 0.30, Conservatory.StairFootY + 0.30, 1.28, 1.38, 1.12f);
            // Solid stone under-structure supporting the terrace slab
            Box(f, Conservatory.TerraceMinX, Conservatory.Width + 0.15, Conservatory.TerraceMinY, Conservatory.Depth + 0.12, -0.05, Conservatory.TerraceHeight - 0.04);
        });

        // Ornate wrought-iron conservatory screen arches rising atop the dividing wall (z = wallTop..EavesZ)
        for (double y = 14.3; y <= 20.5; y += 2.1)
        {
            Tube(ironCutBin, new(7.82, y, wallTop + 0.14), new(7.82, y, EavesZ), 0.065, 0.065, ConservatoryLook.Iron, 6);
            if (y + 2.1 <= 20.8)
            {
                PointedRib(ironCutBin, new(7.82, y, wallTop + 1.15), new(7.82, y + 2.1, wallTop + 1.15), 0.85, 0.045);
                OculusRing(ironCutBin, new(7.82, y + 1.05, wallTop + 1.55), Vector3d.AxisY, Vector3d.AxisZ, 0.26, 0.025, 8);
            }
        }
        AddBeam(ironCutBin, new(7.82, Conservatory.StairFootY, EavesZ - 0.08), new(7.82, WallYNorth, EavesZ - 0.08), 0.08, 0.09, ConservatoryLook.Iron);

        // 10 worn bevelled stone steps climbing north (x = 8.5..11.5, y = 13.7..16.5, z = 0..1.5 m)
        double stepRun = (Conservatory.TerraceMinY - Conservatory.StairFootY) / StairSteps;
        double stepRise = Conservatory.TerraceHeight / StairSteps;
        for (int i = 0; i < StairSteps; i++)
        {
            double y0 = Conservatory.StairFootY + i * stepRun;
            double y1 = y0 + stepRun + 0.03;
            double zTop = (i + 1) * stepRise;
            Solid(stonePlainBin, Vary(ConservatoryLook.StonePlain, 0.06), f =>
                Box(f, Conservatory.StairMinX, Conservatory.StairMaxX, y0, Conservatory.TerraceMinY, -0.02, zTop - 0.04));
            for (int k = 0; k < 3; k++)
            {
                double x0 = Conservatory.StairMinX + k * 1.0 + 0.01;
                double x1 = x0 + 0.98;
                var tread = new Vector2d[] { new(x0, y0 - 0.02), new(x1, y0 - 0.02), new(x1, y1), new(x0, y1) };
                Slab(floorBin, tread, zTop - 0.055, zTop + 0.004 * rng.NextDouble(), Vary(ConservatoryLook.SlabLight, 0.08), 0.015);
            }
            if (i % 2 == 0)
            {
                var mossRing = Octagon(new(Conservatory.StairMinX + 0.14, y0 + stepRun * 0.5), 0.11);
                Slab(soilBin, mossRing, zTop - 0.01, zTop + 0.032, Vary(ConservatoryLook.SoilMoss, 0.12), 0.03);
            }
        }

        // Wrought-iron stair handrails along both cheeks & Gothic iron pedestal lanterns atop the two stair newels!
        AddBeam(ironBin, new(Conservatory.StairMaxX - 0.06, Conservatory.StairFootY, 1.05), new(Conservatory.StairMaxX - 0.06, Conservatory.TerraceMinY, Conservatory.TerraceHeight + 1.05), 0.032, 0.032, ConservatoryLook.Iron);
        AddBeam(ironBin, new(Conservatory.StairMinX + 0.06, Conservatory.StairFootY, 1.05), new(Conservatory.StairMinX + 0.06, Conservatory.TerraceMinY, Conservatory.TerraceHeight + 1.05), 0.030, 0.030, ConservatoryLook.Iron);
        for (int i = 0; i <= 5; i++)
        {
            double u = i / 5.0;
            double y = Conservatory.StairFootY + (Conservatory.TerraceMinY - Conservatory.StairFootY) * u;
            double z = u * Conservatory.TerraceHeight;
            Tube(ironBin, new(Conservatory.StairMaxX - 0.06, y, z), new(Conservatory.StairMaxX - 0.06, y, z + 1.05), 0.018, 0.018, ConservatoryLook.IronDark, 5);
            Tube(ironBin, new(Conservatory.StairMinX + 0.06, y, z), new(Conservatory.StairMinX + 0.06, y, z + 1.05), 0.016, 0.016, ConservatoryLook.IronDark, 5);
        }
        // Ornate wrought-iron Gothic pedestal lanterns on the two stair newel piers (sickly green glass, never orange!)
        foreach (double nx in new[] { 8.25, 11.75 })
        {
            double ny = Conservatory.StairFootY;
            Tube(ironBin, new(nx, ny, 1.38), new(nx, ny, 1.50), 0.11, 0.07, ConservatoryLook.IronDark, 6);
            Tube(glowBin, new(nx, ny, 1.50), new(nx, ny, 1.76), 0.075, 0.095, ConservatoryLook.GreenLampGlow * 0.95f, 6);
            for (int c = 0; c < 4; c++)
            {
                double a = c * Math.PI / 2 + Math.PI / 4;
                AddBeam(ironBin, new(nx + Math.Cos(a) * 0.08, ny + Math.Sin(a) * 0.08, 1.48), new(nx + Math.Cos(a) * 0.10, ny + Math.Sin(a) * 0.10, 1.78), 0.012, 0.012, ConservatoryLook.IronDark);
            }
            Tube(ironBin, new(nx, ny, 1.77), new(nx, ny, 1.94), 0.13, 0.015, ConservatoryLook.IronDark, 6);
        }

        // Raised terrace wet flagstones (x = 8.0..12.0, y = 16.5..21.0, z = 1.5 m)
        const double tTile = 0.65;
        for (int iy = 0; Conservatory.TerraceMinY + iy * tTile < Conservatory.Depth; iy++)
            for (int ix = 0; Conservatory.TerraceMinX + ix * tTile < Conservatory.Width; ix++)
            {
                double x0 = Conservatory.TerraceMinX + ix * tTile, x1 = Math.Min(Conservatory.Width, x0 + tTile);
                double y0 = Conservatory.TerraceMinY + iy * tTile, y1 = Math.Min(Conservatory.Depth, y0 + tTile);
                bool alt = ((ix + iy) & 1) == 0;
                var ring = new Vector2d[] { new(x0 + 0.012, y0 + 0.012), new(x1 - 0.012, y0 + 0.012), new(x1 - 0.012, y1 - 0.012), new(x0 + 0.012, y1 - 0.012) };
                Slab(floorBin, ring, Conservatory.TerraceHeight - 0.05, Conservatory.TerraceHeight + 0.005 * rng.NextDouble(), Vary(alt ? ConservatoryLook.SlabLight : ConservatoryLook.SlabDark, 0.09), 0.015);
            }
    }

    // ---- 5. Carved stone planters, soil-moss, drooping ferns, vines, birdcage, pots, bench, watering can ----

    private void BuildPlantersAndClutter()
    {
        // All planters stay strictly in x = -0.50..0.28 (west) and x = 11.72..12.50 (east) — <= 0.28 m into [0,12]!
        (double x0, double x1, double y0, double y1, bool birdcage)[] planters =
        {
            (WallXWest + 0.04, 0.26, 1.2, 3.6, true),
            (WallXWest + 0.04, 0.26, 6.4, 8.8, false),
            (WallXWest + 0.04, 0.26, 11.6, 13.8, false),
            (WallXWest + 0.04, 0.26, 15.2, 17.4, false),
            (Conservatory.Width - 0.26, WallXEast - 0.04, 1.4, 3.8, false),
            (Conservatory.Width - 0.26, WallXEast - 0.04, 6.2, 8.6, false),
            (Conservatory.Width - 0.26, WallXEast - 0.04, 10.2, 12.6, false)
        };

        foreach (var (x0, x1, y0, y1, birdcage) in planters)
        {
            bool west = (x0 + x1) * 0.5 < 6;
            double faceX = west ? x1 : x0;
            double dirX = west ? 1 : -1;
            // Carved classical stone planter trough with stepped plinth, recessed side panels, and moulded cornice lip
            Solid(stonePlainBin, Vary(ConservatoryLook.StonePlain, 0.07), f =>
            {
                // Base plinth foot
                Box(f, x0 - 0.03, x1 + 0.03, y0 - 0.03, y1 + 0.03, 0, 0.11, 0.90f);
                // Main trough body
                Box(f, x0, x1, y0, y1, 0.11, 0.62);
                // Corner stiles & mid pilaster framing two recessed side panels along the inward face
                foreach (double py in new[] { y0 + 0.10, (y0 + y1) * 0.5, y1 - 0.10 })
                    Box(f, faceX - dirX * 0.03, faceX + dirX * 0.03, py - 0.09, py + 0.09, 0.11, 0.62, 1.06f);
                // Moulded cornice lip around top
                Box(f, x0 - 0.05, x1 + 0.05, y0 - 0.05, y1 + 0.05, 0.62, 0.72, 1.10f);
            });
            // Mounded damp soil & moss filling the trough
            var soilRing = new Vector2d[] { new(x0 + 0.06, y0 + 0.06), new(x1 - 0.06, y0 + 0.06), new(x1 - 0.06, y1 - 0.06), new(x0 + 0.06, y1 - 0.06) };
            Slab(soilBin, soilRing, 0.56, 0.75, Vary(ConservatoryLook.SoilMoss, 0.10), 0.08);

            // Lush drooping botanical fern fronds sprouting out of the mossy soil
            double cx = (x0 + x1) / 2;
            for (int fIdx = 0; fIdx < 2; fIdx++)
            {
                double fy = y0 + 0.58 + fIdx * (y1 - y0 - 1.16);
                BuildFernClump(new(cx, fy, 0.73), inwardX: west ? 1 : -1);
            }

            // Twisted dead vines creeping up the adjacent glasshouse mullion and cascading down the planter side
            BuildVine(new(west ? WallXWest + 0.14 : WallXEast - 0.14, y0 + 0.35, 0.72), height: 3.1 + 1.4 * rng.NextDouble(), inwardX: west ? 1 : -1);
            BuildVine(new(faceX + dirX * 0.03, y1 - 0.35, 0.72), height: -0.68, inwardX: west ? 1 : -1);

            if (birdcage)
                BuildBrokenBirdcage(new(cx + 0.04, y1 - 0.52, 0.73));
        }

        // Two ornate wrought-iron garden benches tucked cleanly against the side walls (<= 0.28 m into [0,12])
        BuildIronBench(xWall: WallXWest + 0.14, yCenter: 10.1, inwardX: 1);
        BuildIronBench(xWall: WallXEast - 0.14, yCenter: 4.9, inwardX: -1);

        // Overturned terracotta flowerpots & spilled damp soil (matching 05-conservatory.jpg!)
        BuildOverturnedPot(new(0.24, 4.15, 0.13), yaw: 0.42);
        BuildOverturnedPot(new(11.76, 3.95, 0.13), yaw: 2.75);
        BuildOverturnedPot(new(0.22, 14.35, 0.13), yaw: -0.35);

        // Vintage iron watering can sitting beside the east-south planter
        BuildWateringCan(new(11.72, 9.25, 0.01));

        // Fallen dead leaves & creeping root tendrils lying flat (< 1.5 cm) along the side walls
        for (int i = 0; i < 42; i++)
        {
            bool west = i % 2 == 0;
            double lx = west ? 0.15 + rng.NextDouble() * 0.95 : 10.90 + rng.NextDouble() * 0.95;
            double ly = 0.8 + rng.NextDouble() * 12.2;
            double a = rng.NextDouble() * Math.PI * 2;
            var p = new Vector2d(lx, ly);
            var d = new Vector2d(Math.Cos(a), Math.Sin(a)) * 0.08;
            var s = d.Perp * 0.42;
            var col = Vary(ConservatoryLook.DeadFern * 0.85f, 0.15);
            fernBin.Tri(new(p.x - d.x, p.y - d.y, 0.012), new(p.x + s.x, p.y + s.y, 0.012), new(p.x + d.x, p.y + d.y, 0.012), Vector3d.AxisZ, col);
            fernBin.Tri(new(p.x - d.x, p.y - d.y, 0.012), new(p.x + d.x, p.y + d.y, 0.012), new(p.x - s.x, p.y - s.y, 0.012), Vector3d.AxisZ, col);
        }
    }

    private void BuildFernClump(Vector3d origin, int inwardX)
    {
        // Multi-segment gracefully arching fern fronds (tapered organic silhouette instead of rigid triangles)
        const int fronds = 13;
        for (int i = 0; i < fronds; i++)
        {
            double a = (i / (double)fronds) * Math.PI * 2 + rng.NextDouble() * 0.35;
            double reach = 0.42 + 0.24 * rng.NextDouble();
            double peakH = 0.28 + 0.18 * rng.NextDouble();
            double droopZ = -0.08 + 0.14 * rng.NextDouble();
            var dir = new Vector2d(Math.Cos(a) * 0.62 + inwardX * 0.38, Math.Sin(a)).Normalized;
            var perp = new Vector3d(-dir.y, dir.x, 0);
            var col = Vary(ConservatoryLook.DeadFern, 0.16);

            Vector3d At(double t)
            {
                double z = 4 * peakH * t * (1 - t) + droopZ * t * t;
                return origin + new Vector3d(dir.x * reach * t, dir.y * reach * t, z);
            }

            const int segs = 4;
            for (int s = 0; s < segs; s++)
            {
                double t0 = s / (double)segs, t1 = (s + 1) / (double)segs;
                double w0 = 0.015 + 0.055 * Math.Sin(t0 * Math.PI);
                double w1 = 0.010 + 0.055 * Math.Sin(t1 * Math.PI);
                Vector3d p0 = At(t0), p1 = At(t1);
                var n = (new Vector3d(dir.x * 0.2, dir.y * 0.2, 1)).Normalized;
                var segCol = col * (float)(0.85 + 0.22 * t0);
                segCol.A = 1f;
                fernBin.Tri(p0 - perp * w0, p0 + perp * w0, p1 + perp * w1, n, segCol);
                fernBin.Tri(p0 - perp * w0, p1 + perp * w1, p1 - perp * w1, n, segCol);
                // Double-sided underside so camera sees drooping tips cleanly from below too
                fernBin.Tri(p0 - perp * w0, p1 + perp * w1, p0 + perp * w0, -n, segCol * 0.75f);
                fernBin.Tri(p0 - perp * w0, p1 - perp * w1, p1 + perp * w1, -n, segCol * 0.75f);
            }
        }
    }

    private void BuildVine(Vector3d basePos, double height, int inwardX)
    {
        Vector3d prev = basePos;
        const int segs = 10;
        for (int i = 1; i <= segs; i++)
        {
            double t = (double)i / segs;
            Vector3d next = new(
                basePos.x + inwardX * (0.04 + 0.05 * Math.Sin(t * 9.0)),
                basePos.y + 0.22 * Math.Sin(t * 7.5 + basePos.y),
                basePos.z + height * t);
            Tube(woodBin, prev, next, 0.026 * (1 - 0.55 * t), 0.024 * (1 - 0.6 * t), ConservatoryLook.DeadVine, 5);
            prev = next;
        }
    }

    private void BuildBrokenBirdcage(Vector3d basePos)
    {
        const double r = 0.22, h = 0.40;
        Tube(ironBin, basePos, basePos + new Vector3d(0, 0, 0.06), r, r, ConservatoryLook.Iron, 12);
        Tube(ironBin, basePos + new Vector3d(0, 0, h), basePos + new Vector3d(0, 0, h + 0.025), r, r, ConservatoryLook.Iron, 12);
        for (int i = 0; i < 10; i++)
        {
            double a = i * Math.PI * 2 / 10;
            Vector3d foot = basePos + new Vector3d(Math.Cos(a) * r, Math.Sin(a) * r, 0.05);
            // Leave two bars bent wide outward so the cage reads clearly as broken
            double bend = i is 1 or 2 ? 0.09 : 0;
            Vector3d mid = basePos + new Vector3d(Math.Cos(a) * (r + bend), Math.Sin(a) * (r + bend), h);
            Vector3d tip = basePos + new Vector3d(0, 0, h + 0.18);
            Tube(ironBin, foot, mid, 0.008, 0.008, ConservatoryLook.IronDark, 4);
            Tube(ironBin, mid, tip, 0.008, 0.008, ConservatoryLook.IronDark, 4);
        }
        // Top hanging ring finial
        OculusRing(ironBin, basePos + new Vector3d(0, 0, h + 0.23), Vector3d.AxisY, Vector3d.AxisZ, 0.045, 0.008, 8);
    }

    private void BuildIronBench(double xWall, double yCenter, int inwardX)
    {
        double xBack = xWall + inwardX * 0.06;
        double xFront = xWall + inwardX * 0.54;
        double y0 = yCenter - 0.80, y1 = yCenter + 0.80;
        for (int i = 0; i < 4; i++)
        {
            double x = xBack + (xFront - xBack) * (0.14 + 0.26 * i);
            AddBeam(ironBin, new(x, y0, 0.44), new(x, y1, 0.44), 0.026, 0.014, ConservatoryLook.Iron);
        }
        AddBeam(ironBin, new(xBack, y0, 0.62), new(xBack, y1, 0.62), 0.016, 0.020, ConservatoryLook.Iron);
        AddBeam(ironBin, new(xBack, y0, 0.92), new(xBack, y1, 0.92), 0.018, 0.024, ConservatoryLook.Iron);
        // Gothic decorative backrest rings & spindles
        for (int k = 0; k < 4; k++)
        {
            double y = y0 + 0.22 + k * 0.38;
            Tube(ironBin, new(xBack, y, 0.44), new(xBack, y, 0.92), 0.012, 0.012, ConservatoryLook.IronDark, 4);
            OculusRing(ironBin, new(xBack, y + 0.19, 0.77), Vector3d.AxisY, Vector3d.AxisZ, 0.11, 0.012, 8);
        }
        foreach (double y in new[] { y0 + 0.06, y1 - 0.06 })
        {
            AddBeam(ironBin, new(xBack, y, 0), new(xBack, y, 0.94), 0.022, 0.022, ConservatoryLook.IronDark);
            AddBeam(ironBin, new(xFront, y, 0), new(xFront, y, 0.64), 0.022, 0.022, ConservatoryLook.IronDark);
            AddBeam(ironBin, new(xBack, y, 0.64), new(xFront, y, 0.64), 0.020, 0.018, ConservatoryLook.IronDark);
        }
    }

    private void BuildOverturnedPot(Vector3d at, double yaw)
    {
        var dir = new Vector3d(Math.Cos(yaw), Math.Sin(yaw), 0);
        Tube(terracottaBin, at - dir * 0.14, at + dir * 0.14, 0.085, 0.135, Vary(ConservatoryLook.Terracotta, 0.08), 8);
        Tube(terracottaBin, at + dir * 0.12, at + dir * 0.16, 0.145, 0.145, ConservatoryLook.Terracotta * 1.1f, 8);
        // Spilled mound of dark soil right outside the mouth
        var spill = Octagon(new(at.x + dir.x * 0.24, at.y + dir.y * 0.24), 0.16);
        Slab(soilBin, spill, 0.0, 0.045, ConservatoryLook.SoilMoss, 0.05);
    }

    private void BuildWateringCan(Vector3d at)
    {
        Tube(ironBin, at, at + new Vector3d(0, 0, 0.30), 0.12, 0.105, ConservatoryLook.Iron * 1.15f, 8);
        Tube(ironBin, at + new Vector3d(-0.08, 0, 0.08), at + new Vector3d(-0.32, 0, 0.26), 0.024, 0.014, ConservatoryLook.Iron * 1.1f, 6);
        Tube(ironBin, at + new Vector3d(-0.31, 0, 0.25), at + new Vector3d(-0.36, 0, 0.30), 0.016, 0.042, ConservatoryLook.Brass, 6);
        AddBeam(ironBin, at + new Vector3d(0.10, 0, 0.06), at + new Vector3d(0.18, 0, 0.24), 0.012, 0.012, ConservatoryLook.IronDark);
        AddBeam(ironBin, at + new Vector3d(0.18, 0, 0.24), at + new Vector3d(0.02, 0, 0.33), 0.012, 0.012, ConservatoryLook.IronDark);
    }

    // ---- 6. Separate movable doors ('conservatory' and 'terrace') ----

    private void BuildDoors()
    {
        // West 'conservatory' door: hinged at north jamb (0, 20.6) opening outward west
        ConservatoryDoorLeaf = BuildMovableDoor(
            hinge: new Vector3d(-0.14, Conservatory.ConservatoryDoorY + Conservatory.DoorWidth / 2, 0.02),
            spanY: -Conservatory.DoorWidth,
            height: Conservatory.DoorHeight - 0.04,
            woodTone: ConservatoryLook.WoodDoor,
            glazed: false);
        AddChild(ConservatoryDoorLeaf);

        // East 'terrace' door: glass-and-iron French door on raised terrace (z = 1.5), hinged at north jamb (12, 20.1)
        TerraceDoorLeaf = BuildMovableDoor(
            hinge: new Vector3d(Conservatory.Width + 0.14, Conservatory.TerraceDoorY + Conservatory.DoorWidth / 2, Conservatory.TerraceHeight + 0.02),
            spanY: -Conservatory.DoorWidth,
            height: Conservatory.DoorHeight - 0.04,
            woodTone: ConservatoryLook.WoodDoor * 0.9f,
            glazed: true);
        AddChild(TerraceDoorLeaf);
    }

    private Node3D BuildMovableDoor(Vector3d hinge, double spanY, double height, Color woodTone, bool glazed)
    {
        var leaf = new Node3D { Position = MeshBin.ToGodot(hinge) };
        var wood = new MeshBin();
        var iron = new MeshBin();
        double y0 = Math.Min(0, spanY), y1 = Math.Max(0, spanY);
        if (!glazed)
        {
            Solid(wood, woodTone, f => Box(f, -0.05, 0.05, y0 + 0.03, y1 - 0.03, 0, height));
        }
        else
        {
            // Terrace French door: oak kickplate + iron stile/rail frame with dark mullions
            Solid(wood, woodTone, f => Box(f, -0.05, 0.05, y0 + 0.03, y1 - 0.03, 0, 0.95));
            Solid(iron, ConservatoryLook.Iron, f =>
            {
                Box(f, -0.05, 0.05, y0 + 0.02, y0 + 0.14, 0.95, height);
                Box(f, -0.05, 0.05, y1 - 0.14, y1 - 0.02, 0.95, height);
                Box(f, -0.05, 0.05, y0 + 0.02, y1 - 0.02, height - 0.16, height);
                Box(f, -0.04, 0.04, (y0 + y1) / 2 - 0.03, (y0 + y1) / 2 + 0.03, 0.95, height - 0.16);
                Box(f, -0.04, 0.04, y0 + 0.12, y1 - 0.12, 1.85, 1.92);
            });
        }
        // Iron strap hinges & handle
        Solid(iron, ConservatoryLook.IronDark, f =>
        {
            foreach (double z in new[] { 0.45, 1.45, 2.35 })
                Box(f, -0.065, 0.065, y0 + 0.08, y1 - 0.08, z, z + 0.08);
            // Brass/iron ring pull
            Box(f, -0.10, 0.10, y0 + 0.22, y0 + 0.34, 1.05, 1.24);
        });
        leaf.AddChild(wood.Node(Surfaces.Of("wood-dark")));
        leaf.AddChild(iron.Node(Surfaces.Of("iron")));
        RoomTriangles += wood.TriangleCount + iron.TriangleCount;
        return leaf;
    }

    // ---- 7. Folding mirror pickup at the south end ----

    private void BuildFoldingMirror()
    {
        var at = Conservatory.MirrorAt;
        // Low mossy stone slab plinth (flat, <= 0.08 m high so it never obstructs camera or movement)
        Slab(stonePlainBin, Octagon(at, 0.44), -0.02, 0.08, ConservatoryLook.StonePlain * 1.05f, 0.025);

        FoldingMirrorNode = new Node3D { Position = MeshBin.ToGodot(at, 0.08) };
        AddChild(FoldingMirrorNode);
        var frameBin = new MeshBin();
        var paneBin = new MeshBin();

        // Hinged 3-panel aged-brass folding mirror standing 0.56 m tall on the low stone slab
        (double xOff, double yaw, double w)[] wings = { (-0.20, 0.42, 0.18), (0, 0, 0.24), (0.20, -0.42, 0.18) };
        foreach (var (xOff, yaw, w) in wings)
        {
            var wf = Frame(xOff, 0, yaw);
            Solid(frameBin, ConservatoryLook.Brass * 1.15f, f =>
            {
                Gothic.Block(f, wf, -w / 2 - 0.025, w / 2 + 0.025, 0.0, 0.54, -0.018, 0.018);
                Gothic.Cone(f, new(xOff, 0), 0.54, 0.025, 0.07, 4, HousePart.Stone);
            });
            // Pale silvered mirror surface facing north & south
            var n = new Vector3d(wf.Out.x, wf.Out.y, 0);
            Vector3d a = wf.At(-w / 2, 0.04, 0.020), b = wf.At(w / 2, 0.04, 0.020), c = wf.At(w / 2, 0.50, 0.020), d = wf.At(-w / 2, 0.50, 0.020);
            paneBin.Tri(a, b, c, n, ConservatoryLook.MirrorGlass);
            paneBin.Tri(a, c, d, n, ConservatoryLook.MirrorGlass);
            Vector3d a2 = wf.At(-w / 2, 0.04, -0.020), b2 = wf.At(w / 2, 0.04, -0.020), c2 = wf.At(w / 2, 0.50, -0.020), d2 = wf.At(-w / 2, 0.50, -0.020);
            paneBin.Tri(a2, c2, b2, -n, ConservatoryLook.MirrorGlass);
            paneBin.Tri(a2, d2, c2, -n, ConservatoryLook.MirrorGlass);
        }
        FoldingMirrorNode.AddChild(frameBin.Node(Surfaces.Of("brass")));
        FoldingMirrorNode.AddChild(paneBin.Node(Stage.Shade("glow")));
        RoomTriangles += frameBin.TriangleCount + paneBin.TriangleCount;

        // Tiny subtle cold glint strictly on the mirror (range 1.4 m, never lights fighting floor shadows!)
        MirrorGlint = new OmniLight3D
        {
            Position = MeshBin.ToGodot(at, 0.45),
            LightColor = new Color(0.75f, 0.90f, 0.92f),
            LightEnergy = 0.55f,
            OmniRange = 1.4f,
            OmniAttenuation = 1.8f,
            ShadowEnabled = false,
            LightVolumetricFogEnergy = 0
        };
        AddChild(MirrorGlint);
    }

    // ---- 8. Low south kerb (<= 0.45 m, no south exit) ----

    private void BuildSouthKerb()
    {
        Solid(stonePlainBin, ConservatoryLook.StonePlain * 0.92f, f =>
        {
            Box(f, WallXWest, WallXEast, -0.34, -0.04, -0.05, 0.24);
            for (double x = 0.2; x <= Conservatory.Width - 0.1; x += 2.95)
                Box(f, x - 0.16, x + 0.16, -0.36, -0.02, 0, 0.44, 1.08f);
        });
        AddBeam(ironBin, new(WallXWest, -0.18, 0.42), new(WallXEast, -0.18, 0.42), 0.025, 0.022, ConservatoryLook.Iron);
    }

    // ---- 9. Exterior wrought-iron garden fence, gnarled bare trees, and distant glowing yellow-green fog ----

    private void BuildExteriorSkyline()
    {
        // Distant glowing yellow-green fog planes placed BEHIND the bare trees and iron fence (Gloom.Outside paints misty spires & roofs!)
        Color fogLow = new(0.96f, 0.96f, 0.96f), fogMid = new(0.76f, 0.76f, 0.76f), fogHigh = new(0.48f, 0.48f, 0.48f);
        // North fog plane behind the grand cathedral window & exterior trees (y = 26.8)
        double ny = 26.8;
        outsideBin.Tri(new(-12, ny, -0.5), new(24, ny, -0.5), new(24, ny, 13.0), new(0, -1, 0), fogMid, fogLow, fogHigh);
        outsideBin.Tri(new(-12, ny, -0.5), new(24, ny, 13.0), new(-12, ny, 13.0), new(0, -1, 0), fogMid, fogHigh, fogHigh);
        // West fog plane extending well south (-8..28) so even foreground west lancets glow cleanly
        double wx = -4.8;
        outsideBin.Tri(new(wx, -8, -0.5), new(wx, 28, -0.5), new(wx, 28, 12.0), new(1, 0, 0), fogMid, fogLow, fogHigh);
        outsideBin.Tri(new(wx, -8, -0.5), new(wx, 28, 12.0), new(wx, -8, 12.0), new(1, 0, 0), fogMid, fogHigh, fogHigh);
        // East fog plane extending well south (-8..28) so all east lancets glow cleanly
        double ex = 16.8;
        outsideBin.Tri(new(ex, 28, -0.5), new(ex, -8, -0.5), new(ex, -8, 12.0), new(-1, 0, 0), fogLow, fogMid, fogHigh);
        outsideBin.Tri(new(ex, 28, -0.5), new(ex, -8, 12.0), new(ex, 28, 12.0), new(-1, 0, 0), fogLow, fogHigh, fogHigh);

        // Wrought-iron Victorian garden fence visible just outside the broken west glass bays (matching 05-conservatory.jpg!)
        double fx = WallXWest - 1.35;
        AddBeam(ironBin, new(fx, 0.5, 0.35), new(fx, 18.5, 0.35), 0.024, 0.024, ConservatoryLook.IronDark);
        AddBeam(ironBin, new(fx, 0.5, 1.55), new(fx, 18.5, 1.55), 0.024, 0.024, ConservatoryLook.IronDark);
        for (double fy = 0.6; fy <= 18.4; fy += 0.38)
            Tube(ironBin, new(fx, fy, 0.0), new(fx, fy, 1.85), 0.016, 0.008, ConservatoryLook.IronDark, 4);

        // Gnarled bare winter trees silhouetted clearly against the glowing yellow-green fog outside the north, west, and east bays
        foreach (var (tx, ty) in new[] { (2.3, 23.4), (6.4, 23.8), (10.1, 23.6), (-2.4, 13.8), (-2.5, 7.6), (-2.3, 2.8), (14.4, 7.8), (14.5, 14.2) })
            BuildBareTree(new(tx, ty, 0));
    }

    private void BuildBareTree(Vector3d root)
    {
        Vector3d trunkTop = root + new Vector3d(0.25 * (rng.NextDouble() - 0.5), 0.25 * (rng.NextDouble() - 0.5), 2.3);
        Tube(woodBin, root, trunkTop, 0.19, 0.11, ConservatoryLook.DeadVine * 0.55f, 6);
        for (int b = 0; b < 5; b++)
        {
            double a = b * Math.PI * 2 / 5 + rng.NextDouble() * 0.4;
            Vector3d mid = trunkTop + new Vector3d(Math.Cos(a) * 1.15, Math.Sin(a) * 1.15, 1.35 + 0.5 * rng.NextDouble());
            Vector3d tip = mid + new Vector3d(Math.Cos(a + 0.35) * 1.15, Math.Sin(a + 0.35) * 1.15, 1.0 + 0.6 * rng.NextDouble());
            Tube(woodBin, trunkTop, mid, 0.085, 0.042, ConservatoryLook.DeadVine * 0.52f, 5);
            Tube(woodBin, mid, tip, 0.042, 0.014, ConservatoryLook.DeadVine * 0.48f, 4);
        }
    }

    // ---- 10. Exact rules-only ShadowsOnly shadow casters ----

    private void BuildShadowCasters()
    {
        // 3 iron cover columns matching exact Level.Obstacles polygons
        foreach (var o in sim.Level.Obstacles)
            StoneMason.ShadowCaster(casterBin, o.Polygon, 5.2);

        // Dividing wall, stair cheeks, terrace slab, and steps (just like ChoirLoft.cs!)
        void SolidCaster(double x0, double y0, double x1, double y1, double z0, double z1)
        {
            Vector3d P(int i) => new((i & 1) == 0 ? x0 : x1, (i & 2) == 0 ? y0 : y1, (i & 4) == 0 ? z0 : z1);
            var c = (P(0) + P(7)) / 2;
            foreach (var (a, b, d, e) in new[] { (0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5) })
            {
                var o = (P(a) + P(d)) / 2 - c;
                casterBin.Tri(P(a), P(b), P(d), o, Colors.White);
                casterBin.Tri(P(a), P(d), P(e), o, Colors.White);
            }
        }
        // Slightly inset so visible stone faces don't self-shadow
        SolidCaster(Conservatory.WallWestX + 0.04, Conservatory.StairFootY + 0.02, Conservatory.WallEastX - 0.04, Conservatory.Depth + 0.1, 0, Conservatory.TerraceHeight + Loft.Parapet + 0.12);
        SolidCaster(Conservatory.WallEastX, Conservatory.StairFootY + 0.02, Conservatory.StairMinX - 0.04, Conservatory.TerraceMinY, 0, 2.0);
        SolidCaster(Conservatory.StairMaxX + 0.04, Conservatory.StairFootY + 0.02, Conservatory.Width + 0.1, Conservatory.TerraceMinY, 0, 2.0);
        SolidCaster(Conservatory.TerraceMinX, Conservatory.TerraceMinY, Conservatory.Width + 0.1, Conservatory.Depth + 0.1, 0.05, Conservatory.TerraceHeight - 0.03);
        for (int i = 0; i < StairSteps - 1; i++)
        {
            double y0 = Conservatory.StairFootY + (Conservatory.TerraceMinY - Conservatory.StairFootY) * i / StairSteps;
            double z1 = Conservatory.TerraceHeight * (i + 1) / StairSteps - 0.03;
            SolidCaster(Conservatory.StairMinX, y0, Conservatory.StairMaxX, Conservatory.TerraceMinY, 0.02, z1);
        }
    }

    // ---- Commit all bins through Surfaces.Of(...) & Gloom ----

    private static string SurfaceName(string preferred, string fallback) =>
        Surfaces.Names.Contains(preferred) ? preferred : fallback;

    private void Commit()
    {
        var floorMat = Surfaces.Of(SurfaceName("floor-slabs-plain", "floor-slabs"), wet: 0.96f);
        var wallMat = (ShaderMaterial)Surfaces.Of("wall-stone").Duplicate();
        wallMat.SetShaderParameter("grime", 0.38f);
        wallMat.SetShaderParameter("yard", new Vector4(0, -(float)Conservatory.Depth, (float)Conservatory.Width, 0));

        string plainStone = SurfaceName("wall-stone-plain", "wall-stone");
        var stonePlainCutMat = Surfaces.Of(plainStone, cutaway: true);
        var stonePlainMat = (ShaderMaterial)Surfaces.Of(plainStone).Duplicate();
        stonePlainMat.SetShaderParameter("grime", 0.34f);
        stonePlainMat.SetShaderParameter("yard", new Vector4(0, -(float)Conservatory.Depth, (float)Conservatory.Width, 0));

        var ironCutMat = Surfaces.Of("iron", cutaway: true);
        var ironMat = Surfaces.Of("iron");
        var brassMat = Surfaces.Of("brass");
        var soilMat = Surfaces.Of("soil-moss");
        var woodMat = Surfaces.Of("wood-dark");
        var fernMat = Surfaces.Of("soil-moss");
        var terracottaMat = Surfaces.Of(plainStone);
        OutsideMat = Gloom.Outside(0.84f);
        var glassMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.62f, 0.76f, 0.64f, 0.32f),
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Roughness = 0.08f,
            Metallic = 0.12f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        void Put(MeshBin bin, Material mat, bool viewSolid = false)
        {
            if (bin.TriangleCount == 0) return;
            RoomTriangles += bin.TriangleCount;
            if (viewSolid) solidForViewCheck.Add(bin);
            AddChild(bin.Node(mat, castsShadow: false));
        }

        Put(floorBin, floorMat);
        Put(wallBin, wallMat, viewSolid: true);
        Put(stonePlainCutBin, stonePlainCutMat, viewSolid: true);
        Put(stonePlainBin, stonePlainMat, viewSolid: true);
        Put(ironCutBin, ironCutMat, viewSolid: true);
        Put(ironBin, ironMat);
        Put(brassBin, brassMat);
        Put(soilBin, soilMat);
        Put(woodBin, woodMat);
        Put(fernBin, fernMat);
        Put(terracottaBin, terracottaMat);
        Put(outsideBin, OutsideMat);
        Put(glassBin, glassMat);
        Put(glowBin, Stage.Shade("glow"));

        // Rules-only shadow caster (never visible, casts crisp exact lantern shadows)
        if (casterBin.TriangleCount > 0)
        {
            var casterNode = casterBin.Node(new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Front }, castsShadow: true);
            casterNode.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            AddChild(casterNode);
        }
    }

    // ---- Atmosphere, green conservatory lamps, fog off the fighting floor, lightning ----

    private void BuildAtmosphereAndLights()
    {
        // Weak violet dusk fill opposite the main north window so dark stone facets read in cool violet
        AddChild(Gloom.Dusk(new Vector3d(16, -8, 10)));

        // Storm lightning flash light (energy = 0 except during brief bolts)
        LightningFill = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-48, 165, 0),
            LightColor = ConservatoryLook.LightningColor,
            LightEnergy = 0f,
            LightSpecular = 0.6f,
            ShadowEnabled = false,
            LightVolumetricFogEnergy = 0
        };
        AddChild(LightningFill);

        // Green conservatory lamps & high-window fog seepage strictly outside/above the fighting floor (amber stays solely on the hunter's lantern)
        (Vector3d Pos, float Energy, float Range, bool Hanging)[] lamps =
        {
            (new(0.15, 19.5, 2.75), 1.35f, 4.0f, true),   // beside west 'conservatory' doorway
            (new(11.75, 19.0, 4.15), 1.45f, 4.4f, true),  // beside east 'terrace' doorway (z = 1.5 + 2.65)
            (new(8.25, Conservatory.StairFootY, 1.72), 0.95f, 3.2f, false),  // west stair newel pedestal lamp
            (new(11.75, Conservatory.StairFootY, 1.72), 0.95f, 3.2f, false), // east stair newel pedestal lamp
            (new(0.35, 4.5, 2.35), 1.25f, 3.8f, false),   // broken west glass bay sickly fog spill (off fighting floor)
            (new(0.35, 7.5, 2.35), 1.30f, 3.8f, false),   // broken west glass bay sickly fog spill
            (new(0.35, 13.5, 2.55), 1.15f, 3.6f, false),  // north-west glass bay fog spill
            (new(11.65, 4.5, 2.35), 1.15f, 3.6f, false),  // east planter bay fog spill
            (new(11.65, 10.5, 2.35), 1.20f, 3.6f, false), // broken east glass bay fog spill
            (new(4.2, 19.9, 3.65), 1.65f, 4.8f, false)    // high north cathedral window spill (above floor)
        };
        var lampCage = new MeshBin();
        var lampBulb = new MeshBin();
        foreach (var (pos, energy, range, hanging) in lamps)
        {
            if (hanging)
            {
                AddBeam(lampCage, pos + new Vector3d(0, 0, 0.16), pos + new Vector3d(0, 0, 0.55), 0.015, 0.015, ConservatoryLook.Iron);
                Tube(lampCage, pos + new Vector3d(0, 0, -0.14), pos + new Vector3d(0, 0, 0.16), 0.11, 0.13, ConservatoryLook.IronDark, 6);
                Tube(lampBulb, pos + new Vector3d(0, 0, -0.10), pos + new Vector3d(0, 0, 0.11), 0.075, 0.085, ConservatoryLook.GreenLampGlow, 6);
            }
            var l = Gloom.Seep(pos, energy, range);
            AddChild(l);
            greenLamps.Add((l, l.LightEnergy, 1.3f + 0.4f * greenLamps.Count));
        }
        if (lampCage.TriangleCount > 0) AddChild(lampCage.Node(Surfaces.Of("iron")));
        if (lampBulb.TriangleCount > 0) AddChild(lampBulb.Node(Stage.Shade("glow")));
        RoomTriangles += lampCage.TriangleCount + lampBulb.TriangleCount;

        // Yellow-green fog shafts & creeping roll through the broken panes — strictly kept OFF the clear fighting floor!
        var westWindows = new[]
        {
            new Gloom.Lancet(4.5, 1.25, 1.0, 3.7),
            new Gloom.Lancet(7.5, 1.25, 1.0, 3.7),
            new Gloom.Lancet(13.5, 1.25, 1.0, 3.7)
        };
        AddChild(Gloom.Shafts(WallXWest, westWindows, new Vector3d(0.75, -0.12, -0.64), reach: 3.1, strength: 1.25f));

        // Soft swirling sickly yellow-green fog rolling in through the broken side glass & under the north cathedral window
        foreach (var (fogPos, reach, high, str) in new[]
        {
            (new Vector3d(0.45, 4.5, 0.35), 2.1, 1.15, 1.05f),
            (new Vector3d(0.45, 7.5, 0.35), 2.1, 1.15, 1.05f),
            (new Vector3d(0.45, 13.5, 0.35), 2.1, 1.15, 0.95f),
            (new Vector3d(11.55, 10.5, 0.35), 2.0, 1.10, 0.95f),
            (new Vector3d(3.1, 19.6, 0.45), 2.6, 1.25, 0.92f),
            (new Vector3d(5.6, 19.6, 0.45), 2.6, 1.25, 0.92f),
            (new Vector3d(10.0, 19.8, Conservatory.TerraceHeight + 0.35), 2.1, 1.10, 0.95f)
        })
        {
            var r = Gloom.Roll(fogPos, reach: reach, high: high, strength: str);
            AddChild(r);
            fogVolumes.Add(r);
        }

        // Sparse floating conservatory dust & spores catching the pale green window light (same pattern as Entrance Hall)
        AddChild(Picture.Dust(new CpuParticles3D
        {
            Amount = 140,
            Lifetime = 9,
            Preprocess = 9,
            Position = MeshBin.ToGodot(new Vector3d(6.0, 10.5, 2.3)),
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(5.2f, 2.0f, 8.5f),
            Gravity = new Vector3(0.010f, -0.006f, 0),
            InitialVelocityMin = 0.02f,
            InitialVelocityMax = 0.08f,
            Direction = new Vector3(1, 0.25f, 0.15f),
            Spread = 90,
            Mesh = new QuadMesh { Size = new Vector2(0.012f, 0.012f) },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(0.84f, 0.92f, 0.60f, 0.34f)
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));
    }

    public void Animate(double dt, bool nearWestDoor, bool nearEastDoor, bool mirrorPicked, double lightningStrength)
    {
        clock += dt;
        // Subtle green conservatory lamp breathing
        foreach (var (light, baseEnergy, phase) in greenLamps)
            light.LightEnergy = baseEnergy * (float)(0.92 + 0.08 * Math.Sin(clock * 2.1 * phase + phase));

        // Smooth door swing when hunter approaches either exit
        double wWant = nearWestDoor ? 1 : 0, eWant = nearEastDoor ? 1 : 0;
        westDoorOpen += (wWant - westDoorOpen) * (1 - Math.Exp(-6 * dt));
        eastDoorOpen += (eWant - eastDoorOpen) * (1 - Math.Exp(-6 * dt));
        ConservatoryDoorLeaf.Rotation = new Vector3(0, (float)(-1.35 * westDoorOpen), 0);
        TerraceDoorLeaf.Rotation = new Vector3(0, (float)(1.35 * eastDoorOpen), 0);

        // Folding mirror shimmer & pickup visibility
        FoldingMirrorNode.Visible = !mirrorPicked;
        MirrorGlint.Visible = !mirrorPicked;
        if (!mirrorPicked)
            MirrorGlint.LightEnergy = (float)(0.45 + 0.18 * Math.Sin(clock * 3.4));

        // Storm lightning flash across glasshouse skylight & exterior fog backdrop
        LightningFill.LightEnergy = (float)(1.35 * lightningStrength);
        OutsideMat.SetShaderParameter("strength", (float)((0.86 + 1.55 * lightningStrength) * (StrongLight.Runs ? 1.25 : 1.0)));
    }

    private static Vector2d[] Octagon(Vector2d c, double r) =>
        Enumerable.Range(0, 8).Select(k =>
        {
            double a = Math.PI / 8 + k * Math.PI / 4;
            return c + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
        }).ToArray();
}
