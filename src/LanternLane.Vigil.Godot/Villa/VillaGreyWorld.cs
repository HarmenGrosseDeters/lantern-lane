using Godot;
using g3;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Builds the 60 x 40 m grey architectural blockout of the Villa with exact shadow-casting furniture,
/// transparent glass Conservatory walls, cuttable Entrance Hall chandelier, Kitchen hearth,
/// Gallery sequential candle sconces, behind-only Chapel shortcut gate, and Door to the Kuester.
/// Optionally swaps the Library room over to the finished 3D style sample (<see cref="VillaLibraryArt"/>).
/// </summary>
public sealed partial class VillaGreyWorld : Node3D
{
    private readonly VillaSimulation sim;
    private readonly Material floorMat;
    private readonly Material wallMat;
    private readonly Material glowMat;
    private readonly Material shineMat;
    private readonly StandardMaterial3D glassMat;
    private readonly StandardMaterial3D shadowOnlyMat;

    private readonly Dictionary<int, Node3D> obstacleNodes = new();
    private readonly Dictionary<int, Node3D> switchableFlames = new();
    private Node3D? chandelierHangNode;
    private Node3D? chandelierFallenNode;
    private Node3D? shortcutLatchNode;
    private Node3D? kuesterGlowNode;
    private OmniLight3D? chandelierLight;
    private OmniLight3D? hearthLight;
    private OmniLight3D? lightningLight;
    private OmniLight3D? galleryActiveLight;
    private OmniLight3D? moonlightLight;

    private bool lastChandelierIntact = true;
    private bool lastShortcutOpen;
    private bool lastKuesterOpen;
    private double clock;

    public bool TwoLightVisuals { get; }
    public bool DecorateLibrary { get; }

    public VillaGreyWorld(
        VillaSimulation sim,
        Material floorMat,
        Material wallMat,
        Material glowMat,
        Material shineMat,
        bool twoLightVisuals,
        bool decorateLibrary)
    {
        this.sim = sim;
        this.floorMat = floorMat;
        this.wallMat = wallMat;
        this.glowMat = glowMat;
        this.shineMat = shineMat;
        TwoLightVisuals = twoLightVisuals;
        DecorateLibrary = decorateLibrary;

        glassMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.55f, 0.72f, 0.78f, 0.34f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.12f,
            Metallic = 0.25f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        shadowOnlyMat = new StandardMaterial3D
        {
            CullMode = BaseMaterial3D.CullModeEnum.Front
        };

        BuildFloorAndPerimeter();
        BuildObstacles();
        BuildInteractiveFixtures();
    }

    private void BuildFloorAndPerimeter()
    {
        var floorBin = new MeshBin();
        var trimBin = new MeshBin();

        // Neutral grey floor slabs (skip Library slab if decorated Library builds its own slate floor)
        foreach (var room in sim.Layout.Rooms)
        {
            if (DecorateLibrary && room.Id == VillaRoomId.Library) continue;
            var b = room.Bounds;
            var baseCol = room.Id switch
            {
                VillaRoomId.EntranceHall => new Color(0.46f, 0.45f, 0.44f),
                VillaRoomId.Conservatory => new Color(0.42f, 0.46f, 0.46f),
                VillaRoomId.Library => new Color(0.40f, 0.41f, 0.45f),
                VillaRoomId.Kitchen => new Color(0.48f, 0.45f, 0.42f),
                VillaRoomId.Gallery => new Color(0.45f, 0.42f, 0.43f),
                _ => new Color(0.49f, 0.48f, 0.47f)
            };
            AddTileGrid(floorBin, b.Min.x, b.Min.y, b.Max.x, b.Max.y, 2.0, baseCol, (int)room.Id * 137);
        }

        // Fill doorway threshold strips so there are zero floor seams between rooms
        AddQuad(floorBin, 19.5, 12.6, 20.5, 16.6, 0.002, new Color(0.45f, 0.44f, 0.44f));
        AddQuad(floorBin, 39.5, 12.6, 40.5, 16.6, 0.002, new Color(0.45f, 0.44f, 0.44f));
        AddQuad(floorBin, 19.5, 31.6, 20.5, 35.6, 0.002, new Color(0.45f, 0.44f, 0.44f));
        AddQuad(floorBin, 39.5, 31.6, 40.5, 35.6, 0.002, new Color(0.45f, 0.44f, 0.44f));
        AddQuad(floorBin, 7.8, 19.0, 11.8, 20.0, 0.002, new Color(0.44f, 0.44f, 0.45f));
        AddQuad(floorBin, 48.2, 19.0, 52.2, 20.0, 0.002, new Color(0.45f, 0.44f, 0.43f));
        AddQuad(floorBin, 28.0, 26.5, 32.0, 27.5, 0.002, new Color(0.47f, 0.46f, 0.45f));

        AddChild(floorBin.Node(floorMat));

        // Exterior boundary walls (1.0 m thick outside 0..60 x 0..40)
        var outerBin = new MeshBin();
        var outerCast = new MeshBin();
        var wallCol = new Color(0.56f, 0.56f, 0.58f);
        AddBox(outerBin, outerCast, -1.0, -1.0, 61.0, 0.0, 0.0, 3.6, wallCol, castShadow: true);
        AddBox(outerBin, outerCast, -1.0, 40.0, 61.0, 41.0, 0.0, 3.6, wallCol, castShadow: true);
        AddBox(outerBin, outerCast, -1.0, 0.0, 0.0, 40.0, 0.0, 3.6, wallCol, castShadow: true);
        AddBox(outerBin, outerCast, 60.0, 0.0, 61.0, 40.0, 0.0, 3.6, wallCol, castShadow: true);

        // Subtle carpet runner markers in Entrance Hall and Gallery (grey-tinted strips in grey mode)
        AddQuad(trimBin, 28.4, 2.0, 31.6, 25.0, 0.015, new Color(0.52f, 0.40f, 0.40f));
        AddQuad(trimBin, 48.6, 21.5, 51.4, 38.2, 0.015, new Color(0.52f, 0.40f, 0.40f));

        AddChild(outerBin.Node(wallMat));
        AddChild(trimBin.Node(floorMat));
        var caster = outerCast.Node(shadowOnlyMat);
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        AddChild(caster);
    }

    private void BuildObstacles()
    {
        foreach (var obs in sim.Geometry.Obstacles)
        {
            if (DecorateLibrary && obs.Def.Room == VillaRoomId.Library && obs.Def.PropKind != VillaPropKind.Wall)
                continue;

            var node = new Node3D { Name = obs.Def.Name };
            AddChild(node);
            BuildObstacleVisual(node, obs);
            obstacleNodes[obs.Def.Id] = node;
        }
    }

    private void BuildObstacleVisual(Node3D parent, VillaObstacleState obs)
    {
        var def = obs.Def;
        var poly = obs.Geometry.Polygon;

        if (def.PropKind == VillaPropKind.GlassWall)
        {
            // Translucent glass pane + thin iron mullion frame (casts NO shadow so light passes through visually too!)
            var glassBin = new MeshBin();
            AddExtrudedPoly(glassBin, poly, 0.15, def.Height - 0.15, new Color(0.75f, 0.88f, 0.92f));
            parent.AddChild(glassBin.Node(glassMat, castsShadow: false));

            var frameBin = new MeshBin();
            AddExtrudedPoly(frameBin, poly, 0.0, 0.18, new Color(0.28f, 0.30f, 0.32f));
            AddExtrudedPoly(frameBin, poly, def.Height - 0.16, def.Height, new Color(0.28f, 0.30f, 0.32f));
            parent.AddChild(frameBin.Node(wallMat, castsShadow: false));
            return;
        }

        var col = def.PropKind switch
        {
            VillaPropKind.Wall => new Color(0.58f, 0.58f, 0.60f),
            VillaPropKind.ShortcutGate => new Color(0.36f, 0.37f, 0.40f),
            VillaPropKind.ChandelierAnchor => new Color(0.68f, 0.62f, 0.46f),
            VillaPropKind.Hearth => new Color(0.60f, 0.48f, 0.44f),
            VillaPropKind.Bookshelf => new Color(0.48f, 0.45f, 0.42f),
            VillaPropKind.Pillar => new Color(0.64f, 0.63f, 0.61f),
            _ => new Color(0.52f, 0.52f, 0.54f)
        };

        var bin = new MeshBin();
        AddExtrudedPoly(bin, poly, 0.0, def.Height, col);

        // Add subtle grey silhouette accents for the 3 recognisable props per room (pure grey shapes)
        AddGreyPropDetail(bin, def, poly);
        parent.AddChild(bin.Node(wallMat));

        if (def.BlocksLight)
        {
            var cast = new MeshBin();
            StoneMason.ShadowCaster(cast, poly, Math.Max(def.Height, 3.6));
            var caster = cast.Node(shadowOnlyMat);
            caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            parent.AddChild(caster);
        }
    }

    private static void AddGreyPropDetail(MeshBin bin, VillaObstacleDef def, GeneralPolygon2d poly)
    {
        var b = poly.Outer.Bounds;
        var c = b.Center;
        switch (def.PropKind)
        {
            case VillaPropKind.StairStub:
                // Stepped grey treads on front of stair stub
                for (int s = 0; s < 5; s++)
                {
                    double y0 = b.Min.y + s * (b.Height / 5.0);
                    double y1 = y0 + b.Height / 5.0;
                    AddBox(bin, null, b.Min.x + 0.1, y0, b.Max.x - 0.1, y1, 0.0, 0.35 + s * 0.35, new Color(0.50f, 0.48f, 0.46f), false);
                }
                break;
            case VillaPropKind.GrandfatherClock:
                // Pendulum dial face plate on south side
                AddBox(bin, null, c.x - 0.35, b.Min.y - 0.06, c.x + 0.35, b.Min.y + 0.02, 1.75, 2.25, new Color(0.76f, 0.74f, 0.68f), false);
                break;
            case VillaPropKind.Hearth:
                // Chimney hood tapering above hearth
                AddBox(bin, null, b.Min.x + 0.25, b.Min.y + 0.45, b.Max.x - 0.25, b.Max.y - 0.45, def.Height, def.Height + 1.4, new Color(0.56f, 0.46f, 0.42f), false);
                break;
            case VillaPropKind.ShortcutGate:
                // Vertical iron gate bars
                for (int i = 0; i < 7; i++)
                {
                    double x = b.Min.x + 0.25 + i * ((b.Width - 0.5) / 6.0);
                    AddBox(bin, null, x - 0.06, b.Min.y - 0.05, x + 0.06, b.Max.y + 0.05, 0.0, def.Height + 0.15, new Color(0.30f, 0.32f, 0.35f), false);
                }
                break;
        }
    }

    private void BuildInteractiveFixtures()
    {
        // 1. Entrance Hall Cuttable Chandelier (overhead iron ring + candles + chain to anchor)
        chandelierHangNode = new Node3D { Name = "ChandelierHanging" };
        AddChild(chandelierHangNode);
        var chBin = new MeshBin();
        var chGlow = new MeshBin();
        var cp = sim.Layout.ChandelierPos;
        const int segs = 12;
        for (int i = 0; i < segs; i++)
        {
            double a0 = i * Math.PI * 2.0 / segs;
            double a1 = (i + 1) * Math.PI * 2.0 / segs;
            var p0 = cp + new Vector2d(Math.Cos(a0), Math.Sin(a0)) * 1.45;
            var p1 = cp + new Vector2d(Math.Cos(a1), Math.Sin(a1)) * 1.45;
            AddBeam(chBin, new Vector3d(p0.x, p0.y, 3.05), new Vector3d(p1.x, p1.y, 3.05), 0.08, new Color(0.32f, 0.32f, 0.35f));
            if (i % 2 == 0)
                AddBox(chGlow, null, p0.x - 0.07, p0.y - 0.07, p0.x + 0.07, p0.y + 0.07, 3.12, 3.38, new Color(1f, 0.84f, 0.48f), false);
        }
        // Chain line visually connecting chandelier to cuttable anchor
        var anchor = sim.Geometry.FindObstacle(sim.Layout.ChandelierAnchorId)!;
        AddBeam(chBin, new Vector3d(cp.x, cp.y, 3.15), new Vector3d(anchor.Geometry.Center.x, anchor.Geometry.Center.y, 1.95), 0.05, new Color(0.75f, 0.65f, 0.38f));
        chandelierHangNode.AddChild(chBin.Node(wallMat));
        var chGlowNode = chGlow.Node(glowMat);
        chandelierHangNode.AddChild(chGlowNode);
        switchableFlames[sim.Layout.ChandelierLightId] = chGlowNode;

        // Fallen chandelier rubble (hidden until cut)
        chandelierFallenNode = new Node3D { Name = "ChandelierFallen", Visible = false };
        AddChild(chandelierFallenNode);
        var rubBin = new MeshBin();
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4.0 + 0.3;
            double r = 0.6 + (i % 3) * 0.45;
            var q = cp + new Vector2d(Math.Cos(a) * r, Math.Sin(a) * r);
            AddBox(rubBin, null, q.x - 0.22, q.y - 0.14, q.x + 0.22, q.y + 0.14, 0.02, 0.20, new Color(0.34f, 0.34f, 0.36f), false);
        }
        chandelierFallenNode.AddChild(rubBin.Node(floorMat));

        // 2. Behind-only shortcut latch indicator on Chapel side
        shortcutLatchNode = new Node3D { Name = "ShortcutLatch" };
        AddChild(shortcutLatchNode);
        var latchBin = new MeshBin();
        var lp = sim.Layout.ShortcutLatchPos;
        AddBox(latchBin, null, lp.x - 0.28, lp.y - 0.28, lp.x + 0.28, lp.y + 0.28, 0.05, 0.85, new Color(0.95f, 0.78f, 0.38f), false);
        shortcutLatchNode.AddChild(latchBin.Node(glowMat));

        // 3. House Chapel Door to the Kuester (warm golden doorway once unlocked)
        var doorFrame = new MeshBin();
        var dp = sim.Layout.KuesterDoorPos;
        AddBox(doorFrame, null, dp.x - 1.9, 39.55, dp.x - 1.55, 40.05, 0.0, 3.0, new Color(0.68f, 0.65f, 0.60f), false);
        AddBox(doorFrame, null, dp.x + 1.55, 39.55, dp.x + 1.9, 40.05, 0.0, 3.0, new Color(0.68f, 0.65f, 0.60f), false);
        AddBox(doorFrame, null, dp.x - 1.9, 39.55, dp.x + 1.9, 40.05, 2.7, 3.15, new Color(0.68f, 0.65f, 0.60f), false);
        AddChild(doorFrame.Node(wallMat));

        kuesterGlowNode = new Node3D { Name = "KuesterDoorGlow", Visible = false };
        AddChild(kuesterGlowNode);
        var doorGlow = new MeshBin();
        AddBox(doorGlow, null, dp.x - 1.5, 39.62, dp.x + 1.5, 39.95, 0.05, 2.7, new Color(1.0f, 0.76f, 0.38f), false);
        kuesterGlowNode.AddChild(doorGlow.Node(glowMat));

        // 4. Kitchen Hearth warm flame glow + shadow-casting 2nd light (when 2-light mode is enabled)
        var hearthGlow = new MeshBin();
        AddBox(hearthGlow, null, 57.3, 8.9, 57.7, 11.1, 0.15, 1.35, new Color(1.0f, 0.58f, 0.18f), false);
        var hearthGlowNode = hearthGlow.Node(glowMat);
        AddChild(hearthGlowNode);
        switchableFlames[3] = hearthGlowNode;

        // 5. Switchable candles and wall lamps across every room (Gallery candles, WallLamps, Chapel altar candles)
        foreach (var cl in sim.Layout.RoomLights.Where(l => l.Kind is VillaLightKind.GalleryCandle or VillaLightKind.WallLamp or VillaLightKind.ChapelCandle).OrderBy(l => l.Id))
        {
            if (DecorateLibrary && cl.Room == VillaRoomId.Library) continue;
            var sconce = new Node3D { Name = cl.Name };
            AddChild(sconce);
            var sBin = new MeshBin();
            double zBase = cl.Height - 0.35;
            AddBox(sBin, null, cl.Origin.x - 0.13, cl.Origin.y - 0.13, cl.Origin.x + 0.13, cl.Origin.y + 0.13, zBase, cl.Height, new Color(0.56f, 0.50f, 0.36f), false);
            sconce.AddChild(sBin.Node(wallMat));

            var flameNode = new Node3D { Name = cl.Name + "_Flame" };
            sconce.AddChild(flameNode);
            var fBin = new MeshBin();
            AddBox(fBin, null, cl.Origin.x - 0.08, cl.Origin.y - 0.08, cl.Origin.x + 0.08, cl.Origin.y + 0.08, cl.Height + 0.02, cl.Height + 0.32, new Color(1.0f, 0.80f, 0.36f), false);
            flameNode.AddChild(fBin.Node(glowMat));
            switchableFlames[cl.Id] = flameNode;
        }

        // 5b. Grey recessed dark ways out for future Kuester encounters (Entrance Hall & Gallery, grey shapes only)
        var exitFrame = new MeshBin();
        var exitDark = new MeshBin();
        foreach (var ex in sim.Layout.KuesterDarkExits)
        {
            var b = ex.RecessBounds;
            var darkCol = new Color(0.05f, 0.05f, 0.07f);
            var jambCol = new Color(0.32f, 0.32f, 0.36f);
            AddBox(exitDark, null, b.Min.x + 0.12, b.Min.y + 0.12, b.Max.x - 0.12, b.Max.y - 0.12, 0.02, 2.35, darkCol, false);
            AddBox(exitFrame, null, b.Min.x, b.Min.y, b.Max.x, b.Max.y, 2.35, 2.68, jambCol, false);
        }
        AddChild(exitDark.Node(floorMat));
        AddChild(exitFrame.Node(wallMat));

        // 6. Dynamic Room Lights (always <= 1 active extra shadow-casting light in 2-light mode so GPU shadow atlas stays sharp)
        chandelierLight = new OmniLight3D
        {
            Position = MeshBin.ToGodot(sim.Layout.ChandelierPos, 3.0),
            LightColor = new Color(1.0f, 0.82f, 0.54f),
            LightEnergy = TwoLightVisuals ? 2.8f : 0.0f,
            OmniRange = 13.0f,
            OmniAttenuation = 1.0f,
            ShadowEnabled = TwoLightVisuals,
            ShadowBias = 0.03f,
            Visible = TwoLightVisuals
        };
        AddChild(chandelierLight);

        hearthLight = new OmniLight3D
        {
            Position = MeshBin.ToGodot(new Vector2d(56.7, 10.0), 1.35),
            LightColor = new Color(1.0f, 0.56f, 0.22f),
            LightEnergy = TwoLightVisuals ? 3.8f : 1.8f,
            OmniRange = 15.0f,
            OmniAttenuation = 0.95f,
            ShadowEnabled = TwoLightVisuals,
            ShadowBias = 0.03f,
            Visible = true
        };
        AddChild(hearthLight);

        moonlightLight = new OmniLight3D
        {
            Position = MeshBin.ToGodot(new Vector2d(9.8, 38.2), 2.9),
            LightColor = new Color(0.55f, 0.72f, 1.0f),
            LightEnergy = 2.6f,
            OmniRange = 14.0f,
            OmniAttenuation = 0.9f,
            ShadowEnabled = TwoLightVisuals,
            ShadowBias = 0.03f
        };
        AddChild(moonlightLight);

        lightningLight = new OmniLight3D
        {
            Position = MeshBin.ToGodot(sim.Layout.GetRoom(VillaRoomId.Conservatory).Center, 5.0),
            LightColor = new Color(0.75f, 0.90f, 1.0f),
            LightEnergy = 0.0f,
            OmniRange = 18.0f,
            ShadowEnabled = false,
            Visible = false
        };
        AddChild(lightningLight);

        galleryActiveLight = new OmniLight3D
        {
            Position = MeshBin.ToGodot(sim.Layout.GetRoom(VillaRoomId.Gallery).Center, 2.6),
            LightColor = new Color(1.0f, 0.76f, 0.42f),
            LightEnergy = TwoLightVisuals ? 2.4f : 0.0f,
            OmniRange = 13.5f,
            ShadowEnabled = false,
            Visible = TwoLightVisuals
        };
        AddChild(galleryActiveLight);
    }

    public void Sync(double dt)
    {
        clock += dt;

        // Disable destroyed or opened obstacle nodes
        foreach (var obs in sim.Geometry.Obstacles)
        {
            if (obstacleNodes.TryGetValue(obs.Def.Id, out var node))
                node.Visible = obs.Active;
        }

        if (lastChandelierIntact != sim.ChandelierIntact)
        {
            lastChandelierIntact = sim.ChandelierIntact;
            if (chandelierHangNode != null) chandelierHangNode.Visible = sim.ChandelierIntact;
            if (chandelierFallenNode != null) chandelierFallenNode.Visible = !sim.ChandelierIntact;
            if (chandelierLight != null) chandelierLight.Visible = sim.ChandelierIntact && TwoLightVisuals;
        }

        if (lastShortcutOpen != sim.ShortcutOpen)
        {
            lastShortcutOpen = sim.ShortcutOpen;
            if (shortcutLatchNode != null) shortcutLatchNode.Visible = !sim.ShortcutOpen;
        }

        if (lastKuesterOpen != sim.KuesterDoorOpen)
        {
            lastKuesterOpen = sim.KuesterDoorOpen;
            if (kuesterGlowNode != null) kuesterGlowNode.Visible = sim.KuesterDoorOpen;
        }

        // Only keep the nearest room's secondary shadow-casting light enabled at a time so Godot renders 1 extra shadow map max
        var room = sim.CurrentRoom;
        if (chandelierLight != null)
            chandelierLight.Visible = TwoLightVisuals && sim.ChandelierIntact && sim.IsLightOn(sim.Layout.ChandelierLightId) && room == VillaRoomId.EntranceHall;
        if (hearthLight != null)
        {
            bool hearthOn = sim.IsLightOn(3);
            hearthLight.Visible = hearthOn && room == VillaRoomId.Kitchen;
            hearthLight.ShadowEnabled = TwoLightVisuals && sim.HearthAffectsRules;
            hearthLight.LightEnergy = (TwoLightVisuals ? 3.8f : 1.6f) * (0.92f + 0.08f * (float)Math.Sin(clock * 11.0));
        }
        if (moonlightLight != null)
            moonlightLight.Visible = room == VillaRoomId.Library;

        if (lightningLight != null)
        {
            lightningLight.Visible = sim.LightningActive;
            lightningLight.LightEnergy = sim.LightningActive ? 6.5f : 0.0f;
        }

        foreach (var (id, flame) in switchableFlames)
            flame.Visible = sim.IsLightOn(id);

        if (galleryActiveLight != null)
        {
            int lit = sim.GalleryCandlesRemaining;
            galleryActiveLight.Visible = TwoLightVisuals && room == VillaRoomId.Gallery && lit > 0;
            galleryActiveLight.LightEnergy = lit * 0.55f;
        }
    }

    // ---------------- Low-level geometry helpers ----------------

    public static void AddTileGrid(MeshBin bin, double x0, double y0, double x1, double y1, double tileSize, Color baseCol, int seed)
    {
        int nx = Math.Max(1, (int)Math.Round((x1 - x0) / tileSize));
        int ny = Math.Max(1, (int)Math.Round((y1 - y0) / tileSize));
        double dx = (x1 - x0) / nx;
        double dy = (y1 - y0) / ny;
        for (int ix = 0; ix < nx; ix++)
        {
            for (int iy = 0; iy < ny; iy++)
            {
                float k = 0.94f + 0.12f * (float)(0.5 + 0.5 * StoneMason.Noise(ix * 1.7 + seed, iy * 1.7, 0.3));
                var c = new Color(baseCol.R * k, baseCol.G * k, baseCol.B * k);
                AddQuad(bin, x0 + ix * dx, y0 + iy * dy, x0 + (ix + 1) * dx, y0 + (iy + 1) * dy, 0.0, c);
            }
        }
    }

    public static void AddQuad(MeshBin bin, double x0, double y0, double x1, double y1, double z, Color col)
    {
        var a = new Vector3d(x0, y0, z);
        var b = new Vector3d(x1, y0, z);
        var c = new Vector3d(x1, y1, z);
        var d = new Vector3d(x0, y1, z);
        var up = new Vector3d(0, 0, 1);
        bin.Tri(a, b, c, up, col);
        bin.Tri(a, c, d, up, col);
    }

    public static void AddBox(MeshBin bin, MeshBin? cast, double x0, double y0, double x1, double y1, double z0, double z1, Color col, bool castShadow)
    {
        var gp = Rect(x0, y0, x1, y1);
        AddExtrudedPoly(bin, gp, z0, z1, col);
        if (castShadow && cast != null)
            StoneMason.ShadowCaster(cast, gp, Math.Max(z1, 3.6));
    }

    public static void AddExtrudedPoly(MeshBin bin, GeneralPolygon2d gp, double z0, double z1, Color col)
    {
        var topCol = new Color(Math.Min(1f, col.R * 1.08f), Math.Min(1f, col.G * 1.08f), Math.Min(1f, col.B * 1.08f));
        var m = Triangulate(gp);
        if (m != null)
        {
            var up = new Vector3d(0, 0, 1);
            foreach (var t in m.Triangles)
            {
                var a = m.Positions[t.a];
                var b = m.Positions[t.b];
                var c = m.Positions[t.c];
                bin.Tri(new(a.x, a.y, z1), new(b.x, b.y, z1), new(c.x, c.y, z1), up, topCol);
            }
        }

        var r = gp.Outer;
        for (int i = 0; i < r.VertexCount; i++)
        {
            var a = r[i];
            var b = r[(i + 1) % r.VertexCount];
            var edge = b - a;
            if (edge.LengthSquared < 1e-10) continue;
            var n = new Vector3d(edge.y, -edge.x, 0).Normalized;
            float shade = n.y < -0.2 ? 1.0f : (n.x > 0.2 ? 0.90f : 0.82f);
            var sideCol = new Color(col.R * shade, col.G * shade, col.B * shade);
            bin.Tri(new(a.x, a.y, z0), new(b.x, b.y, z0), new(b.x, b.y, z1), n, sideCol);
            bin.Tri(new(a.x, a.y, z0), new(b.x, b.y, z1), new(a.x, a.y, z1), n, sideCol);
        }
    }

    public static void AddBeam(MeshBin bin, Vector3d a, Vector3d b, double halfWidth, Color col)
    {
        var d = b - a;
        if (d.Length < 1e-5) return;
        var up = Math.Abs(d.Normalized.z) < 0.9 ? new Vector3d(0, 0, 1) : new Vector3d(1, 0, 0);
        var side = d.Cross(up).Normalized * halfWidth;
        var vert = side.Cross(d).Normalized * halfWidth;

        void Face(Vector3d o1, Vector3d o2, Vector3d o3, Vector3d o4, Vector3d n)
        {
            bin.Tri(a + o1, b + o1, b + o2, n, col);
            bin.Tri(a + o1, b + o2, a + o2, n, col);
        }

        Face(side + vert, -side + vert, -side - vert, side - vert, vert);
        Face(-side + vert, -side - vert, side - vert, side + vert, -side);
        Face(-side - vert, side - vert, side + vert, -side + vert, -vert);
        Face(side - vert, side + vert, -side + vert, -side - vert, side);
    }
}
