using Godot;
using g3;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Builds the 60 x 40 m grey architectural blockout of the Villa with exact shadow-casting rule polygons,
/// transparent glass Conservatory walls, cuttable Entrance Hall chandelier, Kitchen hearth,
/// Gallery sequential candle sconces, behind-only Chapel shortcut gate, and Door to the Kuester.
/// Under the flat camera (<see cref="Eye.Low"/>), <see cref="BuildFlatCameraDepth"/> adds full-height (6.6 m)
/// north/east/west walls with galleries below 5 m, sunken exterior floors/stairs, painted night distance,
/// low south kerbs, and room-aware upper divider cutaways.
/// Show pieces cast zero shadows; only rule polygons cast shadows via <see cref="StoneMason.ShadowCaster"/>.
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
    private readonly bool tall;

    private readonly Dictionary<int, Node3D> dynamicObstacleNodes = new();
    private readonly Dictionary<int, GeneralPolygon2d> dynamicPolygons = new();
    private readonly List<(int Id, VillaRoomId Room, MeshInstance3D Caster)> dynamicShadowCasters = new();
    private readonly List<(VillaRoomLightDef Def, bool IsLibrary)> flameDefs = new();
    private readonly Dictionary<int, bool> lastFlameStates = new();
    private readonly MeshBin flameBin = new();
    private readonly ArrayMesh flameMesh = new();
    private readonly MeshBin sharedFloorBin = new();
    private readonly MeshBin sharedFixtureWallBin = new();
    private readonly MeshBin sharedDepthGlowBin = new();

    private Node3D? chandelierHangNode;
    private Node3D? chandelierFallenNode;
    private Node3D? chandelierFlameNode;
    private Node3D? hearthFlameNode;
    private Node3D? shortcutLatchNode;
    private Node3D? kuesterGlowNode;

    // Upper sections (z = 0.48..6.6 m) of east-west interior dividing walls:
    // shown at full height when standing in the SOUTH room, lowered to the 0.48 m kerb when standing in the NORTH room.
    private Node3D? divConsLibUpper;
    private Node3D? divKitGalUpper;
    private Node3D? divHallChapelUpper;

    // Room-scoped weak outside accent lights (3.5 - 4.8 m, ShadowEnabled = false)
    private readonly List<(VillaRoomId Room, OmniLight3D Light)> outsideLights = new();

    private OmniLight3D? hearthLight;
    private SpotLight3D? chandelierLight;
    private SpotLight3D? moonlightLight;
    private OmniLight3D? lightningLight;
    private OmniLight3D? galleryActiveLight;
    private readonly MeshBin sharedStaticCast = new();

    private bool lastChandelierIntact = true;
    private bool lastShortcutOpen;
    private bool lastKuesterOpen;
    private double clock;

    public bool TwoLightVisuals { get; }
    public bool DecorateLibrary { get; }
    /// <summary>The furnished Library (<see cref="LibraryFurnishing"/>) builds its own outer walls.</summary>
    public bool FurnishLibrary { get; }
    public int Triangles { get; private set; }

    public VillaGreyWorld(
        VillaSimulation sim,
        Material floorMat,
        Material wallMat,
        Material glowMat,
        Material shineMat,
        bool twoLightVisuals,
        bool decorateLibrary,
        bool tall = true,
        bool furnishLibrary = false)
    {
        this.sim = sim;
        FurnishLibrary = decorateLibrary && furnishLibrary;
        this.floorMat = floorMat;
        this.wallMat = wallMat;
        this.glowMat = glowMat;
        this.shineMat = shineMat;
        TwoLightVisuals = twoLightVisuals;
        DecorateLibrary = decorateLibrary;
        this.tall = tall;

        glassMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.55f, 0.72f, 0.78f, 0.32f),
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
        if (tall) BuildFlatCameraDepth();

        if (sharedFloorBin.TriangleCount > 0) Put(sharedFloorBin, floorMat);
        if (sharedFixtureWallBin.TriangleCount > 0) Put(sharedFixtureWallBin, wallMat);
        if (sharedDepthGlowBin.TriangleCount > 0) Put(sharedDepthGlowBin, glowMat);
        PutShadowCaster(sharedStaticCast);
        SyncRoomDividers(sim.CurrentRoom);
    }

    private MeshInstance3D Put(MeshBin bin, Material mat, Node3D? parent = null, bool castsShadow = false)
    {
        Triangles += bin.TriangleCount;
        var node = bin.Node(mat, castsShadow);
        (parent ?? this).AddChild(node);
        return node;
    }

    private MeshInstance3D? PutShadowCaster(MeshBin castBin, Node3D? parent = null)
    {
        if (castBin.TriangleCount == 0) return null;
        var caster = castBin.Node(shadowOnlyMat);
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        (parent ?? this).AddChild(caster);
        return caster;
    }

    private static bool IsEastWestDivider(string name) =>
        name is "WallConsLibWest" or "WallConsLibEast"
            or "WallKitGalWest" or "WallKitGalEast"
            or "WallHallChapelWest" or "WallHallChapelEast";

    private void BuildFloorAndPerimeter()
    {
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
            AddTileGrid(sharedFloorBin, b.Min.x, b.Min.y, b.Max.x, b.Max.y, 1.6, baseCol, (int)room.Id * 137);
        }

        // Fill doorway threshold strips so there are zero floor seams between rooms
        static void AddSlabQuad(MeshBin bin, double x0, double y0, double x1, double y1, double z, Color col)
        {
            bin.Middle = new Vector2d((x0 + x1) * 0.5, (y0 + y1) * 0.5);
            AddQuad(bin, x0, y0, x1, y1, z, col);
        }
        AddSlabQuad(sharedFloorBin, 19.5, 12.6, 20.5, 16.6, 0.002, new Color(0.45f, 0.44f, 0.44f));
        AddSlabQuad(sharedFloorBin, 39.5, 12.6, 40.5, 16.6, 0.002, new Color(0.45f, 0.44f, 0.44f));
        AddSlabQuad(sharedFloorBin, 19.5, 31.6, 20.5, 35.6, 0.002, new Color(0.45f, 0.44f, 0.44f));
        AddSlabQuad(sharedFloorBin, 39.5, 31.6, 40.5, 35.6, 0.002, new Color(0.45f, 0.44f, 0.44f));
        AddSlabQuad(sharedFloorBin, 7.8, 19.0, 11.8, 20.0, 0.002, new Color(0.44f, 0.44f, 0.45f));
        AddSlabQuad(sharedFloorBin, 48.2, 19.0, 52.2, 20.0, 0.002, new Color(0.45f, 0.44f, 0.43f));
        AddSlabQuad(sharedFloorBin, 28.0, 26.5, 32.0, 27.5, 0.002, new Color(0.47f, 0.46f, 0.45f));

        // Subtle carpet runner markers in Entrance Hall and Gallery (flat on the floor, <= 2 cm)
        sharedFloorBin.Middle = new Vector2d(0, -100);
        AddQuad(sharedFloorBin, 28.4, 2.0, 31.6, 25.0, 0.015, new Color(0.52f, 0.40f, 0.40f));
        AddQuad(sharedFloorBin, 48.6, 21.5, 51.4, 38.2, 0.015, new Color(0.52f, 0.40f, 0.40f));

        // Rule-boundary exterior shadow casters (batched into sharedStaticCast)
        var wallCol = new Color(0.56f, 0.56f, 0.58f);
        if (!tall)
        {
            AddBox(sharedFixtureWallBin, sharedStaticCast, -1.0, -0.5, 61.0, 0.0, 0.0, 0.45, wallCol, castShadow: true);
            AddBox(sharedFixtureWallBin, sharedStaticCast, -1.0, 40.0, 61.0, 41.0, 0.0, 3.6, wallCol, castShadow: true);
            AddBox(sharedFixtureWallBin, sharedStaticCast, -1.0, 0.0, 0.0, 40.0, 0.0, 3.6, wallCol, castShadow: true);
            AddBox(sharedFixtureWallBin, sharedStaticCast, 60.0, 0.0, 61.0, 40.0, 0.0, 3.6, wallCol, castShadow: true);
        }
        else
        {
            StoneMason.ShadowCaster(sharedStaticCast, Rect(-1.0, 40.0, 61.0, 41.0), 4.0);
            StoneMason.ShadowCaster(sharedStaticCast, Rect(-1.0, 0.0, 0.0, 40.0), 4.0);
            StoneMason.ShadowCaster(sharedStaticCast, Rect(60.0, 0.0, 61.0, 40.0), 4.0);
        }
    }

    private void BuildObstacles()
    {
        // Batch static obstacles into two regional meshes (West+Center vs East) so draw calls stay well under 100
        var westCenterBin = new MeshBin();
        var eastBin = new MeshBin();
        var glassBin = new MeshBin();

        MeshBin RegionBin(VillaRoomId room) => room is VillaRoomId.Kitchen or VillaRoomId.Gallery ? eastBin : westCenterBin;

        foreach (var obs in sim.Geometry.Obstacles)
        {
            if (DecorateLibrary && obs.Def.Room == VillaRoomId.Library && obs.Def.PropKind != VillaPropKind.Wall)
                continue;

            var def = obs.Def;
            var poly = obs.Geometry.Polygon;

            if (def.Cuttable || def.PropKind == VillaPropKind.ShortcutGate)
            {
                var node = new Node3D { Name = def.Name };
                AddChild(node);
                BuildDynamicObstacleVisual(node, obs);
                dynamicObstacleNodes[def.Id] = node;
                continue;
            }

            if (def.PropKind == VillaPropKind.GlassWall)
            {
                AddExtrudedPoly(glassBin, poly, 0.14, def.Height - 0.12, new Color(0.75f, 0.88f, 0.92f));
                var rBin = RegionBin(def.Room);
                AddExtrudedPoly(rBin, poly, 0.0, 0.16, new Color(0.28f, 0.30f, 0.32f));
                AddExtrudedPoly(rBin, poly, def.Height - 0.14, def.Height, new Color(0.28f, 0.30f, 0.32f));
                continue;
            }

            if (def.BlocksLight)
                StoneMason.ShadowCaster(sharedStaticCast, poly, Math.Max(def.Height, 3.6));

            if (tall && def.PropKind == VillaPropKind.Wall && IsEastWestDivider(def.Name))
            {
                AddExtrudedPoly(RegionBin(def.Room), poly, 0.0, 0.48, new Color(0.56f, 0.56f, 0.58f));
                continue;
            }

            double visHeight = tall && def.PropKind == VillaPropKind.Wall ? 6.6 : def.Height;
            var col = ColorForProp(def.PropKind);
            var bin = RegionBin(def.Room);
            AddExtrudedPoly(bin, poly, 0.0, visHeight, col);
            AddPropAccentDetails(bin, def);
        }

        if (westCenterBin.TriangleCount > 0) Put(westCenterBin, wallMat);
        if (eastBin.TriangleCount > 0) Put(eastBin, wallMat);
        if (glassBin.TriangleCount > 0) Put(glassBin, glassMat, castsShadow: false);
    }

    private void BuildDynamicObstacleVisual(Node3D parent, VillaObstacleState obs)
    {
        var def = obs.Def;
        var poly = obs.Geometry.Polygon;
        dynamicPolygons[def.Id] = poly;
        var bin = new MeshBin();
        AddExtrudedPoly(bin, poly, 0.0, def.Height, ColorForProp(def.PropKind));
        AddPropAccentDetails(bin, def);
        Put(bin, wallMat, parent);

        if (def.BlocksLight)
        {
            var cast = new MeshBin();
            StoneMason.ShadowCaster(cast, poly, Math.Max(def.Height, 3.6));
            var caster = PutShadowCaster(cast, parent);
            if (caster != null && def.PropKind != VillaPropKind.ShortcutGate)
                dynamicShadowCasters.Add((def.Id, def.Room, caster));
        }
    }

    private static Color ColorForProp(VillaPropKind kind) => kind switch
    {
        VillaPropKind.Wall => new Color(0.56f, 0.56f, 0.58f),
        VillaPropKind.ShortcutGate => new Color(0.36f, 0.37f, 0.40f),
        VillaPropKind.ChandelierAnchor => new Color(0.68f, 0.62f, 0.46f),
        VillaPropKind.Hearth => new Color(0.60f, 0.48f, 0.44f),
        VillaPropKind.Bookshelf => new Color(0.48f, 0.45f, 0.42f),
        VillaPropKind.Pillar => new Color(0.64f, 0.63f, 0.61f),
        _ => new Color(0.52f, 0.52f, 0.54f)
    };

    private static void AddPropAccentDetails(MeshBin bin, VillaObstacleDef def)
    {
        var poly = new Polygon2d(def.Ring);
        var b = poly.Bounds;
        switch (def.PropKind)
        {
            case VillaPropKind.StairStub:
                for (int s = 0; s < 7; s++)
                {
                    double t0 = s / 7.0;
                    double t1 = (s + 1) / 7.0;
                    double y0 = b.Min.y + (b.Max.y - b.Min.y) * t0;
                    double y1 = b.Min.y + (b.Max.y - b.Min.y) * t1;
                    double z = 0.28 + t1 * (def.Height - 0.15);
                    AddBox(bin, null, b.Min.x + 0.08, y0, b.Max.x - 0.08, y1, z - 0.14, z, new Color(0.66f, 0.65f, 0.64f), false);
                }
                break;
            case VillaPropKind.Hearth:
                AddBox(bin, null, b.Min.x - 0.15, b.Min.y - 0.1, b.Max.x, b.Max.y + 0.1, 2.2, 2.5, new Color(0.72f, 0.66f, 0.62f), false);
                break;
            case VillaPropKind.GrandfatherClock:
                AddBox(bin, null, b.Min.x + 0.15, b.Min.y - 0.08, b.Max.x - 0.15, b.Min.y + 0.05, 1.85, 2.35, new Color(0.82f, 0.78f, 0.66f), false);
                break;
            case VillaPropKind.ChevalMirror:
                AddBox(bin, null, b.Min.x - 0.06, b.Min.y + 0.25, b.Min.x + 0.05, b.Max.y - 0.25, 0.35, 2.1, new Color(0.78f, 0.84f, 0.88f), false);
                break;
            case VillaPropKind.ShortcutGate:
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
        var anchor = sim.Geometry.FindObstacle(sim.Layout.ChandelierAnchorId)!;
        AddBeam(chBin, new Vector3d(cp.x, cp.y, 3.15), new Vector3d(anchor.Geometry.Center.x, anchor.Geometry.Center.y, 1.95), 0.05, new Color(0.75f, 0.65f, 0.38f));
        Put(chBin, wallMat, chandelierHangNode);
        chandelierFlameNode = Put(chGlow, glowMat, chandelierHangNode);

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
        Put(rubBin, wallMat, chandelierFallenNode);

        // 2. Behind-only shortcut latch indicator on Chapel side
        shortcutLatchNode = new Node3D { Name = "ShortcutLatch" };
        AddChild(shortcutLatchNode);
        var latchBin = new MeshBin();
        var lp = sim.Layout.ShortcutLatchPos;
        AddBox(latchBin, null, lp.x - 0.28, lp.y - 0.28, lp.x + 0.28, lp.y + 0.28, 0.05, 0.85, new Color(0.95f, 0.78f, 0.38f), false);
        Put(latchBin, glowMat, shortcutLatchNode);

        // 3. House Chapel Door to the Kuester + sconce brackets + Kuester dark exit frames batched into sharedFixtureWallBin
        var dp = sim.Layout.KuesterDoorPos;
        AddBox(sharedFixtureWallBin, null, dp.x - 1.9, 39.55, dp.x - 1.55, 40.05, 0.0, 3.1, new Color(0.68f, 0.65f, 0.60f), false);
        AddBox(sharedFixtureWallBin, null, dp.x + 1.55, 39.55, dp.x + 1.9, 40.05, 0.0, 3.1, new Color(0.68f, 0.65f, 0.60f), false);
        AddBox(sharedFixtureWallBin, null, dp.x - 1.9, 39.55, dp.x + 1.9, 40.05, 2.75, 3.20, new Color(0.68f, 0.65f, 0.60f), false);

        kuesterGlowNode = new Node3D { Name = "KuesterDoorGlow", Visible = false };
        AddChild(kuesterGlowNode);
        var doorGlow = new MeshBin();
        AddBox(doorGlow, null, dp.x - 1.5, 39.62, dp.x + 1.5, 39.95, 0.05, 2.75, new Color(1.0f, 0.76f, 0.38f), false);
        Put(doorGlow, glowMat, kuesterGlowNode);

        // 4. Kitchen Hearth warm flame glow
        var hearthGlow = new MeshBin();
        AddBox(hearthGlow, null, 57.3, 8.9, 57.7, 11.1, 0.15, 1.35, new Color(1.0f, 0.58f, 0.18f), false);
        hearthFlameNode = Put(hearthGlow, glowMat);

        // 5. Batched switchable candle/wall-lamp brackets + single dynamic flame mesh
        foreach (var cl in sim.Layout.RoomLights.Where(l => l.Kind is VillaLightKind.GalleryCandle or VillaLightKind.WallLamp or VillaLightKind.ChapelCandle).OrderBy(l => l.Id))
        {
            if (DecorateLibrary && cl.Room == VillaRoomId.Library) continue;
            double zBase = cl.Height - 0.35;
            AddBox(sharedFixtureWallBin, null, cl.Origin.x - 0.13, cl.Origin.y - 0.13, cl.Origin.x + 0.13, cl.Origin.y + 0.13, zBase, cl.Height, new Color(0.56f, 0.50f, 0.36f), false);
            flameDefs.Add((cl, false));
        }

        // 5b. Grey recessed dark ways out for future Kuester encounters (Entrance Hall & Gallery)
        foreach (var ex in sim.Layout.KuesterDarkExits)
        {
            var b = ex.RecessBounds;
            AddBox(sharedFixtureWallBin, null, b.Min.x + 0.12, b.Min.y + 0.12, b.Max.x - 0.12, b.Max.y - 0.12, 0.02, 2.35, new Color(0.05f, 0.05f, 0.07f), false);
            AddBox(sharedFixtureWallBin, null, b.Min.x, b.Min.y, b.Max.x, b.Max.y, 2.35, 2.68, new Color(0.32f, 0.32f, 0.36f), false);
        }

        AddChild(new MeshInstance3D
        {
            Mesh = flameMesh,
            MaterialOverride = glowMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        RebuildFlames(force: true);

        // 6. Dynamic Room Lights (SpotLight3D for Chandelier & Moonlight = 1 shadow pass each instead of 6 Omni cube faces!)
        chandelierLight = new SpotLight3D
        {
            Position = MeshBin.ToGodot(sim.Layout.ChandelierPos, 4.4),
            RotationDegrees = new Vector3(-90, 0, 0),
            LightColor = new Color(1.0f, 0.82f, 0.54f),
            LightEnergy = TwoLightVisuals ? 3.2f : 0.0f,
            SpotRange = 14.5f,
            SpotAngle = 72f,
            SpotAttenuation = 0.9f,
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

        moonlightLight = new SpotLight3D
        {
            Position = MeshBin.ToGodot(new Vector2d(9.8, 39.2), 4.0),
            RotationDegrees = new Vector3(-28, 180, 0),
            LightColor = new Color(0.55f, 0.72f, 1.0f),
            LightEnergy = 3.2f,
            SpotRange = 17.0f,
            SpotAngle = 62f,
            SpotAttenuation = 0.85f,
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

    private void RebuildFlames(bool force = false)
    {
        bool changed = force;
        foreach (var (def, _) in flameDefs)
        {
            bool on = sim.IsLightOn(def.Id);
            if (!lastFlameStates.TryGetValue(def.Id, out bool prev) || prev != on)
            {
                lastFlameStates[def.Id] = on;
                changed = true;
            }
        }
        if (!changed) return;

        flameBin.Clear();
        foreach (var (cl, _) in flameDefs)
        {
            if (!sim.IsLightOn(cl.Id)) continue;
            AddBox(flameBin, null, cl.Origin.x - 0.08, cl.Origin.y - 0.08, cl.Origin.x + 0.08, cl.Origin.y + 0.08, cl.Height + 0.02, cl.Height + 0.32, new Color(1.0f, 0.80f, 0.36f), false);
        }
        flameBin.Commit(flameMesh);
    }

    private void SyncRoomDividers(VillaRoomId room)
    {
        foreach (var (_, r, caster) in dynamicShadowCasters) caster.Visible = r == room;
        if (!tall) return;
        // Hide the upper half of an east-west divider when standing north of it so the camera side stays <= 0.48 m kerb
        if (divConsLibUpper != null) divConsLibUpper.Visible = room != VillaRoomId.Library;
        if (divKitGalUpper != null) divKitGalUpper.Visible = room != VillaRoomId.Gallery;
        if (divHallChapelUpper != null) divHallChapelUpper.Visible = room != VillaRoomId.HouseChapel;
        foreach (var (r, l) in outsideLights) l.Visible = r == room;
    }

    public void Sync(double dt)
    {
        clock += dt;

        foreach (var obs in sim.Geometry.Obstacles)
        {
            if (!dynamicObstacleNodes.TryGetValue(obs.Def.Id, out var node)) continue;
            node.Visible = obs.Active;
            if (obs.Active && (!dynamicPolygons.TryGetValue(obs.Def.Id, out var prev) || !ReferenceEquals(prev, obs.Geometry.Polygon)))
            {
                foreach (var child in node.GetChildren()) child.QueueFree();
                dynamicShadowCasters.RemoveAll(c => c.Id == obs.Def.Id);
                BuildDynamicObstacleVisual(node, obs);
            }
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

        var room = sim.CurrentRoom;
        SyncRoomDividers(room);

        if (chandelierFlameNode != null)
            chandelierFlameNode.Visible = sim.ChandelierIntact && sim.IsLightOn(sim.Layout.ChandelierLightId);
        if (hearthFlameNode != null)
            hearthFlameNode.Visible = sim.IsLightOn(3);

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

        RebuildFlames();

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
                double tx0 = x0 + ix * dx, ty0 = y0 + iy * dy;
                bin.Middle = new Vector2d(tx0 + dx * 0.5, ty0 + dy * 0.5);
                AddQuad(bin, tx0, ty0, tx0 + dx, ty0 + dy, 0.0, c);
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
        AddExtrudedPoly(bin, gp, z0, z1, col, includeBottom: z0 > 0.05);
        if (castShadow && cast != null)
            StoneMason.ShadowCaster(cast, gp, Math.Max(z1, 3.6));
    }

    public static void AddExtrudedPoly(MeshBin bin, GeneralPolygon2d gp, double z0, double z1, Color col, bool includeBottom = false)
    {
        var topCol = new Color(Math.Min(1f, col.R * 1.08f), Math.Min(1f, col.G * 1.08f), Math.Min(1f, col.B * 1.08f));
        var botCol = new Color(col.R * 0.76f, col.G * 0.76f, col.B * 0.80f);
        var m = Triangulate(gp);
        if (m != null)
        {
            var up = new Vector3d(0, 0, 1);
            var down = new Vector3d(0, 0, -1);
            foreach (var t in m.Triangles)
            {
                var a = m.Positions[t.a];
                var b = m.Positions[t.b];
                var c = m.Positions[t.c];
                bin.Tri(new(a.x, a.y, z1), new(b.x, b.y, z1), new(c.x, c.y, z1), up, topCol);
                if (includeBottom)
                    bin.Tri(new(a.x, a.y, z0), new(c.x, c.y, z0), new(b.x, b.y, z0), down, botCol);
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
