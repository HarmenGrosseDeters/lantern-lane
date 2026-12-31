using Godot;
using g3;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Finished 3D style sample for the Villa Library, rebuilt purely in 3D geometry from the shapes,
/// colours, and three recognisable props of <c>room_library.jpg</c>:
///   1. Tall arched oak bookcases packed with multi-toned 3D book rows (cutaway-enabled) forming dark aisles.
///   2. Leaning wooden library ladders, elevated mezzanine gallery balustrade &amp; gothic moonlit north window with floor beam.
///   3. Sloped wooden reading desks with open tomes, brass terrestrial globe, stacked book piles, and hanging amber lanterns.
/// </summary>
public sealed partial class VillaLibraryArt : Node3D
{
    private readonly VillaSimulation sim;
    private readonly Material floorMat;
    private readonly Material wallMat;
    private readonly Material glowMat;
    private readonly Material shineMat;
    private readonly StandardMaterial3D shadowOnlyMat;
    private readonly StandardMaterial3D windowGlassMat;
    private readonly Dictionary<int, Node3D> dynamicPillars = new();
    private readonly Dictionary<int, GeneralPolygon2d> dynamicPillarPolys = new();
    private readonly Dictionary<int, List<Node3D>> switchableLights = new();
    private readonly List<(int Id, OmniLight3D Light)> roomScopedLights = new();

    public int Triangles { get; private set; }

    private static readonly Color SlateFloor = new(0.28f, 0.28f, 0.38f);
    private static readonly Color SlateHighlight = new(0.42f, 0.46f, 0.62f);
    private static readonly Color VaultStone = new(0.32f, 0.30f, 0.42f);
    private static readonly Color DarkOak = new(0.36f, 0.25f, 0.16f);
    private static readonly Color WarmOak = new(0.48f, 0.34f, 0.22f);
    private static readonly Color ShelfBack = new(0.20f, 0.14f, 0.10f);
    private static readonly Color Brass = new(0.84f, 0.66f, 0.30f);
    private static readonly Color AmberLantern = new(1.0f, 0.78f, 0.36f);
    private static readonly Color MoonPane = new(0.58f, 0.74f, 0.98f);
    private static readonly Color Parchment = new(0.88f, 0.82f, 0.68f);

    private static readonly Color[] BookPalette =
    {
        new(0.56f, 0.20f, 0.22f), // burgundy
        new(0.22f, 0.38f, 0.28f), // forest green
        new(0.24f, 0.32f, 0.50f), // midnight navy
        new(0.72f, 0.56f, 0.30f), // ochre leather
        new(0.42f, 0.24f, 0.38f), // plum
        new(0.52f, 0.34f, 0.22f)  // chestnut
    };

    private readonly MeshBin libWallBin = new();
    private readonly MeshBin libCastBin = new();

    public VillaLibraryArt(
        VillaSimulation sim,
        Material floorMat,
        Material wallMat,
        Material glowMat,
        Material shineMat)
    {
        this.sim = sim;
        this.floorMat = floorMat;
        this.wallMat = wallMat;
        this.glowMat = glowMat;
        this.shineMat = shineMat;
        shadowOnlyMat = new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Front };
        windowGlassMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.52f, 0.70f, 0.96f, 0.24f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.15f,
            Metallic = 0.15f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        BuildSlateFloorAndMoonbeam();
        BuildGothicNorthWindowAndGallery();
        BuildAisleBookcasesAndWallShelves();
        BuildReadingDesksAndProps();
        BuildHangingLanterns();
        BuildLibraryPillars();

        Put(libWallBin, wallMat);
        if (libCastBin.TriangleCount > 0)
        {
            var caster = libCastBin.Node(shadowOnlyMat);
            caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            AddChild(caster);
        }
    }

    private MeshInstance3D Put(MeshBin bin, Material mat, Node3D? parent = null)
    {
        Triangles += bin.TriangleCount;
        var node = bin.Node(mat, castsShadow: false);
        (parent ?? this).AddChild(node);
        return node;
    }

    private void RegisterLightNode(int lightId, Node3D node)
    {
        if (!switchableLights.TryGetValue(lightId, out var list))
        {
            list = new List<Node3D>();
            switchableLights[lightId] = list;
        }
        list.Add(node);
        node.Visible = sim.IsLightOn(lightId);
    }

    public override void _Process(double delta)
    {
        foreach (var obs in sim.Geometry.Obstacles)
        {
            if (!dynamicPillars.TryGetValue(obs.Def.Id, out var node)) continue;
            node.Visible = obs.Active;
            if (obs.Active && (!dynamicPillarPolys.TryGetValue(obs.Def.Id, out var prev) || !ReferenceEquals(prev, obs.Geometry.Polygon)))
            {
                foreach (var child in node.GetChildren()) child.QueueFree();
                BuildLibraryPillarVisual(node, obs);
            }
        }

        foreach (var (id, nodes) in switchableLights)
        {
            bool on = sim.IsLightOn(id);
            foreach (var n in nodes) n.Visible = on;
        }

        bool inLib = sim.CurrentRoom == VillaRoomId.Library;
        foreach (var (id, light) in roomScopedLights)
            light.Visible = inLib && sim.IsLightOn(id);
    }

    private void BuildSlateFloorAndMoonbeam()
    {
        var floorBin = new MeshBin();
        var b = sim.Layout.GetRoom(VillaRoomId.Library).Bounds;
        int nx = 14, ny = 14;
        double dx = b.Width / nx, dy = b.Height / ny;
        for (int ix = 0; ix < nx; ix++)
        {
            for (int iy = 0; iy < ny; iy++)
            {
                double x0 = b.Min.x + ix * dx;
                double y0 = b.Min.y + iy * dy;
                double cx = x0 + dx * 0.5;
                double cy = y0 + dy * 0.5;
                double moonPull = Math.Exp(-((cx - 9.8) * (cx - 9.8) / 14.0 + Math.Max(0, 38.5 - cy) * 0.08));
                float n = 0.90f + 0.18f * (float)(0.5 + 0.5 * StoneMason.Noise(ix * 2.1, iy * 2.1, 1.4));
                var c = SlateFloor.Lerp(SlateHighlight, (float)(moonPull * 0.55));
                c = new Color(c.R * n, c.G * n, c.B * n);
                floorBin.Middle = new Vector2d(cx, cy);
                VillaGreyWorld.AddQuad(floorBin, x0 + 0.02, y0 + 0.02, x0 + dx - 0.02, y0 + dy - 0.02, 0.008, c);
            }
        }
        floorBin.Middle = new Vector2d(0, -100);
        VillaGreyWorld.AddQuad(floorBin, b.Min.x, b.Min.y, b.Max.x, b.Max.y, 0.0, new Color(0.14f, 0.14f, 0.20f));
        Put(floorBin, floorMat);

        // Translucent pale-blue moonlight shaft cast south across the floor from the tall north window
        var beamBin = new MeshBin();
        var nearCol = new Color(0.58f, 0.74f, 1.0f, 0.34f);
        var midCol = new Color(0.50f, 0.68f, 0.98f, 0.18f);
        var farCol = new Color(0.45f, 0.62f, 0.95f, 0.0f);
        var up = new Vector3d(0, 0, 1);

        Vector3d l0 = new(7.5, 39.6, 0.020), r0 = new(12.1, 39.6, 0.020);
        Vector3d l1 = new(6.4, 33.4, 0.020), r1 = new(13.2, 33.4, 0.020);
        Vector3d l2 = new(5.3, 27.2, 0.020), r2 = new(14.3, 27.2, 0.020);
        beamBin.Tri(l0, r0, r1, up, nearCol, nearCol, midCol);
        beamBin.Tri(l0, r1, l1, up, nearCol, midCol, midCol);
        beamBin.Tri(l1, r1, r2, up, midCol, midCol, farCol);
        beamBin.Tri(l1, r2, l2, up, midCol, farCol, farCol);
        Put(beamBin, shineMat);
    }

    private void BuildGothicNorthWindowAndGallery()
    {
        var glassBin = new MeshBin();
        var rng = new Random(777);

        double wx0 = 7.4, wx1 = 12.2, wy = 40.15;
        var south = new Vector3d(0, -1, 0);
        glassBin.Tri(new(wx0, wy, 0.72), new(wx1, wy, 0.72), new(wx1, wy, 5.20), south, MoonPane);
        glassBin.Tri(new(wx0, wy, 0.72), new(wx1, wy, 5.20), new(wx0, wy, 5.20), south, MoonPane);

        foreach (double mx in new[] { 7.4, 8.6, 9.8, 11.0, 12.2 })
            VillaGreyWorld.AddBox(libWallBin, null, mx - 0.08, 39.82, mx + 0.08, 40.35, 0.65, 5.25, VaultStone, false);
        foreach (double mz in new[] { 0.68, 1.85, 3.05, 4.25, 5.22 })
            VillaGreyWorld.AddBox(libWallBin, null, wx0 - 0.14, 39.80, wx1 + 0.14, 40.38, mz - 0.08, mz + 0.08, VaultStone, false);

        foreach (double px in new[] { 0.25, 4.8, 7.1, 12.5, 14.8, 19.2 })
            VillaGreyWorld.AddBox(libWallBin, null, px - 0.26, 39.45, px + 0.26, 40.05, 0.0, 6.6, VaultStone, false);
        foreach (double rx in new[] { 4.8, 9.8, 14.8 })
            VillaGreyWorld.AddBox(libWallBin, null, rx - 0.22, 22.0, rx + 0.22, 40.0, 5.65, 6.45, DarkOak, false);
        VillaGreyWorld.AddBox(libWallBin, null, 0.0, 38.4, 19.5, 40.1, 6.25, 6.6, VaultStone, false);

        VillaGreyWorld.AddBox(libWallBin, null, 0.1, 38.1, 7.1, 39.95, 2.72, 2.94, DarkOak, false);
        VillaGreyWorld.AddBox(libWallBin, null, 12.5, 38.1, 19.4, 39.95, 2.72, 2.94, DarkOak, false);
        VillaGreyWorld.AddBox(libWallBin, null, 6.9, 38.65, 12.7, 39.60, 2.74, 2.94, DarkOak, false);

        void AddBalustrade(double x0, double x1, double y)
        {
            VillaGreyWorld.AddBox(libWallBin, null, x0, y - 0.14, x1, y + 0.14, 2.86, 2.98, DarkOak, false);
            VillaGreyWorld.AddBox(libWallBin, null, x0, y - 0.10, x1, y + 0.10, 3.60, 3.72, WarmOak, false);
            int posts = Math.Max(2, (int)((x1 - x0) / 0.55));
            for (int i = 0; i <= posts; i++)
            {
                double x = x0 + (x1 - x0) * i / posts;
                VillaGreyWorld.AddBox(libWallBin, null, x - 0.045, y - 0.045, x + 0.045, y + 0.045, 2.96, 3.62, WarmOak, false);
            }
        }

        AddBalustrade(0.3, 6.9, 38.2);
        AddBalustrade(12.7, 19.2, 38.2);
        AddBalustrade(6.9, 12.7, 38.75);

        BuildUpperGalleryShelf(libWallBin, libWallBin, 0.8, 6.8, 39.42, 39.92, 2.95, 5.45, rng);
        BuildUpperGalleryShelf(libWallBin, libWallBin, 12.8, 18.8, 39.42, 39.92, 2.95, 5.45, rng);

        Put(glassBin, windowGlassMat);
    }

    private static void BuildUpperGalleryShelf(
        MeshBin woodBin, MeshBin bookBin, double x0, double x1, double y0, double y1, double z0, double z1, Random rng)
    {
        VillaGreyWorld.AddBox(woodBin, null, x0, y0, x1, y1, z0, z0 + 0.12, DarkOak, false);
        VillaGreyWorld.AddBox(woodBin, null, x0 - 0.04, y0 - 0.04, x1 + 0.04, y1, z1 - 0.14, z1, DarkOak, false);
        VillaGreyWorld.AddBox(woodBin, null, x0, y1 - 0.10, x1, y1, z0, z1, ShelfBack, false);
        const int tiers = 4;
        double tierH = (z1 - z0 - 0.26) / tiers;
        for (int t = 0; t < tiers; t++)
        {
            double sz = z0 + 0.12 + t * tierH;
            VillaGreyWorld.AddBox(woodBin, null, x0, y0, x1, y1, sz, sz + 0.05, WarmOak, false);
            for (double bx = x0 + 0.14; bx < x1 - 0.28;)
            {
                double w = 0.24 + rng.NextDouble() * 0.24;
                double bh = tierH * (0.58 + rng.NextDouble() * 0.24);
                var col = BookPalette[rng.Next(BookPalette.Length)];
                VillaGreyWorld.AddBox(bookBin, null, bx, y0 + 0.04, Math.Min(x1 - 0.12, bx + w), y1 - 0.10, sz + 0.05, sz + 0.05 + bh, col, false);
                bx += w + 0.04;
            }
        }
    }

    private void BuildAisleBookcasesAndWallShelves()
    {
        var rng = new Random(404);

        // 1. All gameplay obstacle bookcases (LibraryShelfW1, W2, E1, E2) with exact footprints + shadow casters
        foreach (var obs in sim.Geometry.Obstacles.Where(o => o.Def.Room == VillaRoomId.Library && o.Def.PropKind == VillaPropKind.Bookshelf))
        {
            var b = obs.Geometry.Polygon.Outer.Bounds;
            BuildDetailedBookcase(libWallBin, libWallBin, b.Min.x, b.Min.y, b.Max.x, b.Max.y, obs.Def.Height, rng, addLadder: b.Height > 4.0);
            StoneMason.ShadowCaster(libCastBin, obs.Geometry.Polygon, Math.Max(obs.Def.Height, 3.6));
        }

        // 2. Decorative recessed wall bookcases flush along west wall (X: 0.02..0.55) and east wall south bay (X: 18.95..19.48)
        BuildDetailedBookcase(libWallBin, libWallBin, 0.02, 21.6, 0.58, 28.4, 3.2, rng, addLadder: true);
        BuildDetailedBookcase(libWallBin, libWallBin, 0.02, 32.0, 0.58, 38.0, 3.2, rng, addLadder: false);
        BuildDetailedBookcase(libWallBin, libWallBin, 18.92, 21.6, 19.48, 28.4, 3.2, rng, addLadder: true);
    }

    private static void BuildDetailedBookcase(
        MeshBin woodBin,
        MeshBin bookBin,
        double x0,
        double y0,
        double x1,
        double y1,
        double height,
        Random rng,
        bool addLadder)
    {
        bool tallY = (y1 - y0) >= (x1 - x0);
        // Core oak plinth, dark backing, side uprights, and gothic crown cornice
        VillaGreyWorld.AddBox(woodBin, null, x0, y0, x1, y1, 0.0, 0.22, DarkOak, false);
        VillaGreyWorld.AddBox(woodBin, null, x0 - 0.05, y0 - 0.05, x1 + 0.05, y1 + 0.05, height - 0.16, height, DarkOak, false);

        if (tallY)
        {
            double midX = (x0 + x1) * 0.5;
            VillaGreyWorld.AddBox(woodBin, null, midX - 0.08, y0 + 0.06, midX + 0.08, y1 - 0.06, 0.22, height - 0.16, ShelfBack, false);
            int bays = Math.Max(1, (int)Math.Round((y1 - y0) / 1.65));
            for (int i = 0; i <= bays; i++)
            {
                double y = y0 + (y1 - y0) * i / bays;
                VillaGreyWorld.AddBox(woodBin, null, x0, y - 0.06, x1, y + 0.06, 0.20, height - 0.14, WarmOak, false);
            }
            // 5 tiers of shelves + multi-toned 3D book rows on both faces
            const int tiers = 5;
            double tierH = (height - 0.42) / tiers;
            for (int t = 0; t < tiers; t++)
            {
                double sz = 0.24 + t * tierH;
                VillaGreyWorld.AddBox(woodBin, null, x0 + 0.02, y0 + 0.04, x1 - 0.02, y1 - 0.04, sz, sz + 0.06, WarmOak, false);
                for (double by = y0 + 0.14; by < y1 - 0.22;)
                {
                    double w = 0.16 + rng.NextDouble() * 0.18;
                    double bh = tierH * (0.58 + rng.NextDouble() * 0.24);
                    var col = BookPalette[rng.Next(BookPalette.Length)];
                    // West & East book clusters
                    VillaGreyWorld.AddBox(bookBin, null, x0 + 0.04, by, midX - 0.08, Math.Min(y1 - 0.12, by + w), sz + 0.06, sz + 0.06 + bh, col, false);
                    var col2 = BookPalette[rng.Next(BookPalette.Length)];
                    VillaGreyWorld.AddBox(bookBin, null, midX + 0.08, by, x1 - 0.04, Math.Min(y1 - 0.12, by + w), sz + 0.06, sz + 0.06 + bh, col2, false);
                    by += w + 0.03;
                }
            }

            // Leaning rolling oak library ladder (Prop #2) on nave-facing side
            if (addLadder)
            {
                double faceX = midX < 10.0 ? x1 : x0;
                double outSign = midX < 10.0 ? 1.0 : -1.0;
                double ly = (y0 + y1) * 0.5;
                var bL = new Vector3d(faceX + outSign * 0.62, ly - 0.24, 0.02);
                var tL = new Vector3d(faceX + outSign * 0.06, ly - 0.24, height - 0.22);
                var bR = new Vector3d(faceX + outSign * 0.62, ly + 0.24, 0.02);
                var tR = new Vector3d(faceX + outSign * 0.06, ly + 0.24, height - 0.22);
                VillaGreyWorld.AddBeam(woodBin, bL, tL, 0.035, WarmOak);
                VillaGreyWorld.AddBeam(woodBin, bR, tR, 0.035, WarmOak);
                for (int r = 1; r <= 7; r++)
                {
                    double u = r / 8.0;
                    VillaGreyWorld.AddBeam(woodBin, bL + (tL - bL) * u, bR + (tR - bR) * u, 0.022, WarmOak);
                }
            }
        }
        else
        {
            double midY = (y0 + y1) * 0.5;
            VillaGreyWorld.AddBox(woodBin, null, x0 + 0.06, midY - 0.08, x1 - 0.06, midY + 0.08, 0.22, height - 0.16, ShelfBack, false);
            const int tiers = 5;
            double tierH = (height - 0.42) / tiers;
            for (int t = 0; t < tiers; t++)
            {
                double sz = 0.24 + t * tierH;
                VillaGreyWorld.AddBox(woodBin, null, x0 + 0.04, y0 + 0.02, x1 - 0.04, y1 - 0.02, sz, sz + 0.06, WarmOak, false);
                for (double bx = x0 + 0.14; bx < x1 - 0.22;)
                {
                    double w = 0.18 + rng.NextDouble() * 0.18;
                    double bh = tierH * (0.58 + rng.NextDouble() * 0.24);
                    var col = BookPalette[rng.Next(BookPalette.Length)];
                    VillaGreyWorld.AddBox(bookBin, null, bx, y0 + 0.04, Math.Min(x1 - 0.12, bx + w), midY - 0.08, sz + 0.06, sz + 0.06 + bh, col, false);
                    bx += w + 0.03;
                }
            }
        }
    }

    private void BuildReadingDesksAndProps()
    {
        foreach (var obs in sim.Geometry.Obstacles.Where(o => o.Def.Room == VillaRoomId.Library && o.Def.PropKind == VillaPropKind.ReadingDesk))
        {
            var b = obs.Geometry.Polygon.Outer.Bounds;
            var c = b.Center;

            double leg = 0.11;
            VillaGreyWorld.AddBox(libWallBin, null, b.Min.x + 0.05, b.Min.y + 0.05, b.Min.x + 0.05 + leg, b.Min.y + 0.05 + leg, 0.0, 0.82, DarkOak, false);
            VillaGreyWorld.AddBox(libWallBin, null, b.Max.x - 0.05 - leg, b.Min.y + 0.05, b.Max.x - 0.05, b.Min.y + 0.05 + leg, 0.0, 0.82, DarkOak, false);
            VillaGreyWorld.AddBox(libWallBin, null, b.Min.x + 0.05, b.Max.y - 0.05 - leg, b.Min.x + 0.05 + leg, b.Max.y - 0.05, 0.0, 0.82, DarkOak, false);
            VillaGreyWorld.AddBox(libWallBin, null, b.Max.x - 0.05 - leg, b.Max.y - 0.05 - leg, b.Max.x - 0.05, b.Max.y - 0.05, 0.0, 0.82, DarkOak, false);
            VillaGreyWorld.AddBox(libWallBin, null, b.Min.x, b.Min.y, b.Max.x, b.Max.y, 0.80, 0.92, WarmOak, false);

            VillaGreyWorld.AddBox(libWallBin, null, c.x - 0.34, c.y - 0.22, c.x + 0.34, c.y + 0.22, 0.92, 0.98, BookPalette[0], false);
            VillaGreyWorld.AddBox(libWallBin, null, c.x - 0.30, c.y - 0.18, c.x - 0.02, c.y + 0.18, 0.98, 1.02, Parchment, false);
            VillaGreyWorld.AddBox(libWallBin, null, c.x + 0.02, c.y - 0.18, c.x + 0.30, c.y + 0.18, 0.98, 1.02, Parchment, false);

            VillaGreyWorld.AddBox(libWallBin, null, b.Max.x - 0.24, b.Max.y - 0.24, b.Max.x - 0.14, b.Max.y - 0.14, 0.92, 1.16, Parchment, false);
            var flameBin = new MeshBin();
            VillaGreyWorld.AddBox(flameBin, null, b.Max.x - 0.22, b.Max.y - 0.22, b.Max.x - 0.16, b.Max.y - 0.16, 1.16, 1.28, AmberLantern, false);
            var flameNode = Put(flameBin, glowMat);
            RegisterLightNode(c.x < 10.0 ? 23 : 24, flameNode);

            if (c.x < 10.0)
            {
                double gx = c.x, gy = b.Min.y - 0.42;
                VillaGreyWorld.AddBox(libWallBin, null, gx - 0.20, gy - 0.20, gx + 0.20, gy + 0.20, 0.0, 0.45, DarkOak, false);
                var globeRing = Poly(Enumerable.Range(0, 10)
                    .Select(k => new Vector2d(gx + Math.Cos(k * Math.PI / 5.0) * 0.28, gy + Math.Sin(k * Math.PI / 5.0) * 0.28)).ToArray());
                VillaGreyWorld.AddExtrudedPoly(libWallBin, globeRing, 0.50, 0.98, new Color(0.28f, 0.50f, 0.46f));
                VillaGreyWorld.AddBox(libWallBin, null, gx - 0.32, gy - 0.03, gx + 0.32, gy + 0.03, 0.44, 1.04, Brass, false);
            }
            else
            {
                for (int s = 0; s < 5; s++)
                {
                    double z0 = s * 0.09;
                    VillaGreyWorld.AddBox(libWallBin, null, c.x - 0.25 + (s % 2) * 0.04, b.Min.y - 0.58, c.x + 0.22, b.Min.y - 0.20, z0, z0 + 0.08, BookPalette[s % BookPalette.Length], false);
                }
            }

            StoneMason.ShadowCaster(libCastBin, obs.Geometry.Polygon, 1.5);
        }
    }

    private void BuildHangingLanterns()
    {
        var fixtures = new (int Id, Vector2d Pos)[]
        {
            (26, new Vector2d(4.6, 25.5)),
            (27, new Vector2d(15.0, 25.5)),
            (28, new Vector2d(4.6, 34.5)),
            (29, new Vector2d(15.0, 34.5))
        };
        foreach (var (id, p) in fixtures)
        {
            VillaGreyWorld.AddBeam(libWallBin, new Vector3d(p.x, p.y, 6.2), new Vector3d(p.x, p.y, 3.60), 0.03, DarkOak);
            VillaGreyWorld.AddBox(libWallBin, null, p.x - 0.22, p.y - 0.22, p.x + 0.22, p.y + 0.22, 3.52, 3.64, Brass, false);
            VillaGreyWorld.AddBox(libWallBin, null, p.x - 0.18, p.y - 0.18, p.x + 0.18, p.y + 0.18, 3.12, 3.22, Brass, false);

            var glowSingle = new MeshBin();
            VillaGreyWorld.AddBox(glowSingle, null, p.x - 0.14, p.y - 0.14, p.x + 0.14, p.y + 0.14, 3.22, 3.52, AmberLantern, false);
            var glowNode = Put(glowSingle, glowMat);
            RegisterLightNode(id, glowNode);

            var lampLight = new OmniLight3D
            {
                Position = MeshBin.ToGodot(p, 3.35),
                LightColor = new Color(1.0f, 0.72f, 0.36f),
                LightEnergy = 1.25f,
                OmniRange = 4.6f,
                OmniAttenuation = 1.3f,
                ShadowEnabled = false
            };
            AddChild(lampLight);
            roomScopedLights.Add((id, lampLight));
        }
    }

    private void BuildLibraryPillars()
    {
        foreach (var obs in sim.Geometry.Obstacles.Where(o => o.Def.Room == VillaRoomId.Library && o.Def.PropKind == VillaPropKind.Pillar))
        {
            var node = new Node3D { Name = obs.Def.Name + "_Art" };
            AddChild(node);
            BuildLibraryPillarVisual(node, obs);
            dynamicPillars[obs.Def.Id] = node;
        }
    }

    private void BuildLibraryPillarVisual(Node3D node, VillaObstacleState obs)
    {
        dynamicPillarPolys[obs.Def.Id] = obs.Geometry.Polygon;
        var bin = new MeshBin();
        double[] drums = { 0.0, 0.35, 1.05, 1.80, 2.55, 3.10 };
        for (int i = 0; i < drums.Length - 1; i++)
        {
            StoneMason.Block(bin, obs.Geometry.Polygon, drums[i], drums[i + 1] - 0.015, VaultStone, new StoneMason.Cut
            {
                Bevel = 0.05,
                Relief = 0.012,
                Grain = 0.32,
                MaxArea = 0.04,
                Tilt = 0
            }, 4200 + obs.Def.Id * 13 + i);
        }
        Put(bin, wallMat, node);
        var cast = new MeshBin();
        StoneMason.ShadowCaster(cast, obs.Geometry.Polygon, 3.8);
        var caster = cast.Node(shadowOnlyMat);
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        node.AddChild(caster);
    }
}
