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
    private readonly Dictionary<int, Node3D> dynamicPillars = new();
    private readonly Dictionary<int, List<Node3D>> switchableLights = new();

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

        BuildSlateFloorAndMoonbeam();
        BuildGothicNorthWindowAndGallery();
        BuildAisleBookcasesAndWallShelves();
        BuildReadingDesksAndProps();
        BuildHangingLanterns();
        BuildLibraryPillars();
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
        // Keep cuttable library pillars synced with simulation
        foreach (var obs in sim.Geometry.Obstacles)
        {
            if (dynamicPillars.TryGetValue(obs.Def.Id, out var node))
                node.Visible = obs.Active;
        }

        // Keep every desk candle and hanging brass lantern synced to simulation on/off state
        foreach (var (id, nodes) in switchableLights)
        {
            bool on = sim.IsLightOn(id);
            foreach (var n in nodes) n.Visible = on;
        }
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
                // Subtle cool moonlit brightening in the central north nave
                double moonPull = Math.Exp(-((cx - 9.8) * (cx - 9.8) / 14.0 + Math.Max(0, 38.5 - cy) * 0.08));
                float n = 0.90f + 0.18f * (float)(0.5 + 0.5 * StoneMason.Noise(ix * 2.1, iy * 2.1, 1.4));
                var c = SlateFloor.Lerp(SlateHighlight, (float)(moonPull * 0.55));
                c = new Color(c.R * n, c.G * n, c.B * n);
                VillaGreyWorld.AddQuad(floorBin, x0 + 0.02, y0 + 0.02, x0 + dx - 0.02, y0 + dy - 0.02, 0.008, c);
            }
        }
        // Dark mortar underlay beneath flagstones
        VillaGreyWorld.AddQuad(floorBin, b.Min.x, b.Min.y, b.Max.x, b.Max.y, 0.0, new Color(0.14f, 0.14f, 0.20f));
        AddChild(floorBin.Node(floorMat));

        // Translucent pale-blue moonlight shaft cast south across the floor from the tall north window
        var beamBin = new MeshBin();
        var nearCol = new Color(0.58f, 0.74f, 1.0f, 0.34f);
        var midCol = new Color(0.50f, 0.68f, 0.98f, 0.18f);
        var farCol = new Color(0.45f, 0.62f, 0.95f, 0.0f);
        var up = new Vector3d(0, 0, 1);

        Vector3d l0 = new(7.5, 39.6, 0.032), r0 = new(12.1, 39.6, 0.032);
        Vector3d l1 = new(6.4, 33.4, 0.032), r1 = new(13.2, 33.4, 0.032);
        Vector3d l2 = new(5.3, 27.2, 0.032), r2 = new(14.3, 27.2, 0.032);
        beamBin.Tri(l0, r0, r1, up, nearCol, nearCol, midCol);
        beamBin.Tri(l0, r1, l1, up, nearCol, midCol, midCol);
        beamBin.Tri(l1, r1, r2, up, midCol, midCol, farCol);
        beamBin.Tri(l1, r2, l2, up, midCol, farCol, farCol);
        AddChild(beamBin.Node(shineMat));
    }

    private void BuildGothicNorthWindowAndGallery()
    {
        var stoneBin = new MeshBin();
        var woodBin = new MeshBin();
        var glassBin = new MeshBin();

        // Tall pointed gothic window on north wall (X: 7.4..12.2, Y: 39.85, Z: 0.7..4.8)
        double wx0 = 7.4, wx1 = 12.2, wcx = 9.8, wy = 39.88;
        // Glowing moonlit glass arch
        var archPts = new List<Vector2d> { new(wx0, 0.7), new(wx1, 0.7), new(wx1, 3.1) };
        for (int i = 0; i <= 10; i++)
        {
            double a = i * Math.PI / 10.0;
            double x = wcx + 2.4 * Math.Cos(a);
            double z = 3.1 + 1.75 * Math.Sin(a) + 0.32 * Math.Pow(Math.Sin(a), 3);
            archPts.Add(new Vector2d(x, z));
        }
        archPts.Add(new Vector2d(wx0, 3.1));

        var windowPoly = Poly(archPts.ToArray());
        var wm = Triangulate(windowPoly);
        if (wm != null)
        {
            var south = new Vector3d(0, -1, 0);
            foreach (var t in wm.Triangles)
            {
                var p = wm.Positions[t.a];
                var q = wm.Positions[t.b];
                var r = wm.Positions[t.c];
                float bright = (float)Math.Clamp(0.65 + (p.y + q.y + r.y) / 14.0, 0.65, 1.25);
                var col = new Color(MoonPane.R * bright, MoonPane.G * bright, MoonPane.B * bright);
                glassBin.Tri(new(p.x, wy, p.y), new(q.x, wy, q.y), new(r.x, wy, r.y), south, col);
            }
        }

        // Bright full-moon disc visible in upper tracery
        var moonDisc = Poly(Enumerable.Range(0, 16)
            .Select(i => new Vector2d(10.35 + Math.Cos(i * Math.PI / 8.0) * 0.62, 3.55 + Math.Sin(i * Math.PI / 8.0) * 0.62)).ToArray());
        if (Triangulate(moonDisc) is { } mm)
        {
            var moonWhite = new Color(0.92f, 0.96f, 1.0f);
            foreach (var t in mm.Triangles)
                glassBin.Tri(
                    new(mm.Positions[t.a].x, wy - 0.03, mm.Positions[t.a].y),
                    new(mm.Positions[t.b].x, wy - 0.03, mm.Positions[t.b].y),
                    new(mm.Positions[t.c].x, wy - 0.03, mm.Positions[t.c].y),
                    new(0, -1, 0), moonWhite);
        }

        // Gothic stone mullions & transoms over the window
        foreach (double mx in new[] { 7.4, 8.6, 9.8, 11.0, 12.2 })
            VillaGreyWorld.AddBox(stoneBin, null, mx - 0.08, wy - 0.16, mx + 0.08, wy + 0.05, 0.65, 4.4, VaultStone, false);
        foreach (double mz in new[] { 0.65, 1.65, 2.55, 3.35 })
            VillaGreyWorld.AddBox(stoneBin, null, wx0 - 0.12, wy - 0.16, wx1 + 0.12, wy + 0.05, mz - 0.07, mz + 0.07, VaultStone, false);

        // Vaulted stone wall pilasters along the north & west library walls
        foreach (double px in new[] { 0.25, 4.8, 7.1, 12.5, 14.8, 19.2 })
            VillaGreyWorld.AddBox(stoneBin, null, px - 0.26, 39.45, px + 0.26, 40.0, 0.0, 4.8, VaultStone, false);

        // Elevated wooden mezzanine gallery balustrade along the north wall flanks (Z: 2.75..3.75, overhead so floor stays open!)
        void AddBalustrade(double x0, double x1, double y)
        {
            VillaGreyWorld.AddBox(woodBin, null, x0, y - 0.14, x1, y + 0.14, 2.70, 2.88, DarkOak, false);
            VillaGreyWorld.AddBox(woodBin, null, x0, y - 0.10, x1, y + 0.10, 3.55, 3.68, WarmOak, false);
            int posts = Math.Max(2, (int)((x1 - x0) / 0.48));
            for (int i = 0; i <= posts; i++)
            {
                double x = x0 + (x1 - x0) * i / posts;
                VillaGreyWorld.AddBox(woodBin, null, x - 0.045, y - 0.045, x + 0.045, y + 0.045, 2.86, 3.56, WarmOak, false);
            }
        }

        // Mezzanine bridge & side gallery walkways framing the tall moonlit window
        AddBalustrade(0.3, 6.8, 38.2);
        AddBalustrade(12.8, 19.2, 38.2);
        AddBalustrade(6.8, 12.8, 38.8); // arched upper gallery bridge across the window!

        AddChild(stoneBin.Node(wallMat));
        AddChild(woodBin.Node(wallMat));
        AddChild(glassBin.Node(glowMat));
    }

    private void BuildAisleBookcasesAndWallShelves()
    {
        var woodBin = new MeshBin();
        var bookBin = new MeshBin();
        var castBin = new MeshBin();
        var rng = new Random(404);

        // 1. All gameplay obstacle bookcases (LibraryShelfW1, W2, E1, E2) with exact footprints + shadow casters
        foreach (var obs in sim.Geometry.Obstacles.Where(o => o.Def.Room == VillaRoomId.Library && o.Def.PropKind == VillaPropKind.Bookshelf))
        {
            var b = obs.Geometry.Polygon.Outer.Bounds;
            BuildDetailedBookcase(woodBin, bookBin, b.Min.x, b.Min.y, b.Max.x, b.Max.y, obs.Def.Height, rng, addLadder: b.Height > 4.0);
            StoneMason.ShadowCaster(castBin, obs.Geometry.Polygon, Math.Max(obs.Def.Height, 3.6));
        }

        // 2. Decorative recessed wall bookcases flush along west wall (X: 0.02..0.55) and east wall south bay (X: 18.95..19.48)
        BuildDetailedBookcase(woodBin, bookBin, 0.02, 21.6, 0.58, 28.4, 3.2, rng, addLadder: true);
        BuildDetailedBookcase(woodBin, bookBin, 0.02, 32.0, 0.58, 38.0, 3.2, rng, addLadder: false);
        BuildDetailedBookcase(woodBin, bookBin, 18.92, 21.6, 19.48, 28.4, 3.2, rng, addLadder: true);

        AddChild(woodBin.Node(wallMat));
        AddChild(bookBin.Node(wallMat));
        var caster = castBin.Node(shadowOnlyMat);
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        AddChild(caster);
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
        var woodBin = new MeshBin();
        var propBin = new MeshBin();
        var castBin = new MeshBin();

        // Sloped reading desks with open parchment tomes, warm desk candle, and terrestrial globe (Prop #3)
        foreach (var obs in sim.Geometry.Obstacles.Where(o => o.Def.Room == VillaRoomId.Library && o.Def.PropKind == VillaPropKind.ReadingDesk))
        {
            var b = obs.Geometry.Polygon.Outer.Bounds;
            var c = b.Center;

            // Four sturdy oak legs + desk top
            double leg = 0.11;
            VillaGreyWorld.AddBox(woodBin, null, b.Min.x + 0.05, b.Min.y + 0.05, b.Min.x + 0.05 + leg, b.Min.y + 0.05 + leg, 0.0, 0.82, DarkOak, false);
            VillaGreyWorld.AddBox(woodBin, null, b.Max.x - 0.05 - leg, b.Min.y + 0.05, b.Max.x - 0.05, b.Min.y + 0.05 + leg, 0.0, 0.82, DarkOak, false);
            VillaGreyWorld.AddBox(woodBin, null, b.Min.x + 0.05, b.Max.y - 0.05 - leg, b.Min.x + 0.05 + leg, b.Max.y - 0.05, 0.0, 0.82, DarkOak, false);
            VillaGreyWorld.AddBox(woodBin, null, b.Max.x - 0.05 - leg, b.Max.y - 0.05 - leg, b.Max.x - 0.05, b.Max.y - 0.05, 0.0, 0.82, DarkOak, false);
            VillaGreyWorld.AddBox(woodBin, null, b.Min.x, b.Min.y, b.Max.x, b.Max.y, 0.80, 0.92, WarmOak, false);

            // Open illuminated tome on the desk
            VillaGreyWorld.AddBox(propBin, null, c.x - 0.34, c.y - 0.22, c.x + 0.34, c.y + 0.22, 0.92, 0.98, BookPalette[0], false);
            VillaGreyWorld.AddBox(propBin, null, c.x - 0.30, c.y - 0.18, c.x - 0.02, c.y + 0.18, 0.98, 1.02, Parchment, false);
            VillaGreyWorld.AddBox(propBin, null, c.x + 0.02, c.y - 0.18, c.x + 0.30, c.y + 0.18, 0.98, 1.02, Parchment, false);

            // Desk taper candle (flame synced to LibraryDeskLampWest=23 / LibraryDeskLampEast=24)
            VillaGreyWorld.AddBox(propBin, null, b.Max.x - 0.24, b.Max.y - 0.24, b.Max.x - 0.14, b.Max.y - 0.14, 0.92, 1.16, Parchment, false);
            var flameBin = new MeshBin();
            VillaGreyWorld.AddBox(flameBin, null, b.Max.x - 0.22, b.Max.y - 0.22, b.Max.x - 0.16, b.Max.y - 0.16, 1.16, 1.28, AmberLantern, false);
            var flameNode = flameBin.Node(glowMat);
            AddChild(flameNode);
            RegisterLightNode(c.x < 10.0 ? 23 : 24, flameNode);

            // Brass terrestrial globe standing beside west reading desk (or stacked books beside east desk)
            if (c.x < 10.0)
            {
                double gx = c.x, gy = b.Min.y - 0.42;
                VillaGreyWorld.AddBox(woodBin, null, gx - 0.20, gy - 0.20, gx + 0.20, gy + 0.20, 0.0, 0.45, DarkOak, false);
                var globeRing = Poly(Enumerable.Range(0, 10)
                    .Select(k => new Vector2d(gx + Math.Cos(k * Math.PI / 5.0) * 0.28, gy + Math.Sin(k * Math.PI / 5.0) * 0.28)).ToArray());
                VillaGreyWorld.AddExtrudedPoly(propBin, globeRing, 0.50, 0.98, new Color(0.28f, 0.50f, 0.46f));
                VillaGreyWorld.AddBox(propBin, null, gx - 0.32, gy - 0.03, gx + 0.32, gy + 0.03, 0.44, 1.04, Brass, false);
            }
            else
            {
                // Stacked antique tomes beside east desk
                for (int s = 0; s < 5; s++)
                {
                    double z0 = s * 0.09;
                    VillaGreyWorld.AddBox(propBin, null, c.x - 0.25 + (s % 2) * 0.04, b.Min.y - 0.58, c.x + 0.22, b.Min.y - 0.20, z0, z0 + 0.08, BookPalette[s % BookPalette.Length], false);
                }
            }

            StoneMason.ShadowCaster(castBin, obs.Geometry.Polygon, 1.5);
        }

        AddChild(woodBin.Node(wallMat));
        AddChild(propBin.Node(wallMat));
        var caster = castBin.Node(shadowOnlyMat);
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        AddChild(caster);
    }

    private void BuildHangingLanterns()
    {
        var ironBin = new MeshBin();
        // Two pairs of hanging brass lanterns framing the vaulted reading nave (from room_library.jpg), each bound to its simulation light ID
        var fixtures = new (int Id, Vector2d Pos)[]
        {
            (26, new Vector2d(4.6, 25.5)),
            (27, new Vector2d(15.0, 25.5)),
            (28, new Vector2d(4.6, 34.5)),
            (29, new Vector2d(15.0, 34.5))
        };
        foreach (var (id, p) in fixtures)
        {
            VillaGreyWorld.AddBeam(ironBin, new Vector3d(p.x, p.y, 4.6), new Vector3d(p.x, p.y, 3.25), 0.03, DarkOak);
            VillaGreyWorld.AddBox(ironBin, null, p.x - 0.22, p.y - 0.22, p.x + 0.22, p.y + 0.22, 3.16, 3.28, Brass, false);
            VillaGreyWorld.AddBox(ironBin, null, p.x - 0.18, p.y - 0.18, p.x + 0.18, p.y + 0.18, 2.74, 2.84, Brass, false);

            var glowSingle = new MeshBin();
            VillaGreyWorld.AddBox(glowSingle, null, p.x - 0.14, p.y - 0.14, p.x + 0.14, p.y + 0.14, 2.84, 3.16, AmberLantern, false);
            var glowNode = glowSingle.Node(glowMat);
            AddChild(glowNode);
            RegisterLightNode(id, glowNode);

            // Warm non-shadow ambient pool illuminating the carved oak shelves, books, and ladders
            var lampLight = new OmniLight3D
            {
                Position = MeshBin.ToGodot(p, 2.95),
                LightColor = new Color(1.0f, 0.72f, 0.36f),
                LightEnergy = 2.1f,
                OmniRange = 9.5f,
                OmniAttenuation = 1.15f,
                ShadowEnabled = false
            };
            AddChild(lampLight);
            RegisterLightNode(id, lampLight);
        }
        AddChild(ironBin.Node(wallMat));
    }

    private void BuildLibraryPillars()
    {
        foreach (var obs in sim.Geometry.Obstacles.Where(o => o.Def.Room == VillaRoomId.Library && o.Def.PropKind == VillaPropKind.Pillar))
        {
            var node = new Node3D { Name = obs.Def.Name + "_Art" };
            AddChild(node);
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
            node.AddChild(bin.Node(wallMat));
            var cast = new MeshBin();
            StoneMason.ShadowCaster(cast, obs.Geometry.Polygon, 3.8);
            var caster = cast.Node(shadowOnlyMat);
            caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            node.AddChild(caster);
            dynamicPillars[obs.Def.Id] = node;
        }
    }
}
