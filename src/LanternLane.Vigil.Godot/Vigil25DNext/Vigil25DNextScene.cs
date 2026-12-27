using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Godot;
using g3;
using g3.Clipper2;
using gs;
using LanternLane.Vigil.Core.Vigil25DNext;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Vigil25DNext;

/// <summary>
/// Interactive Next-Gen 2.5D Engine Lab Prototype for Vigil (<c>--vigil25d-lab</c>):
/// showcases all six beyond-Ori geometric breakthroughs + all ten live classes from
/// geometry3Sharp Parallax PRs (#4267, #4266, #4268) + an interactive M.C. Escher
/// Mezzotint Engraving cross-hatch mode (F5) &amp; Relativity staircase vista across a
/// continuous 96 m curved 3D Bishop-frame spline:
/// <list type="bullet">
/// <item><b>Segment 0 (0..30 m) — Curving Viaduct &amp; Multi-Depth Courtyard</b>: curved 3D spline,
/// Foreground &lt;-&gt; Background Nave lane switching (E), sculpted bas-relief arches &amp; boulders,
/// PR #4267/#4266 organic spline/fillet/skirt/edge-ribbon rock islands, PR #4268 zero-overdraw
/// parallax ridges, rain-puddle planar reflections, and living CageWeights2d ferns.</item>
/// <item><b>Segment 1 (30..60 m) — Live Cutaway Villa Hall</b>: solid 3D Gothic Villa wing slicing
/// open dynamically around the Hunter with capped masonry cross-sections (F2), real-time 3D volumetric
/// amber lantern shadow frustums + PR #4266 SoftVisibility2d &amp; DirectionalLightShafts2d,
/// Sabre-tearable ornate velvet tapestry (TearableCloth2d), Voronoi-shatterable stone pillar
/// (PolygonFractureSim2d), and breakable stained-glass rose lancet widening moonlight shafts.</item>
/// <item><b>Segment 2 (60..96 m) — 75° Clockwork Belfry Spiral &amp; Escher Relativity Vista</b>:
/// sweeping 75° curve with 42° wide cinema lens, 4 interlocking procedural 3D brass spur gears
/// (GearMesh2d) driving a counterweight lift, reactive VerletCage2d &amp; CageWeights2d foliage,
/// sideways/inverted Escher Gothic staircases, F3 storm-lightning silhouette inversion, and F5
/// M.C. Escher engraving cross-hatching.</item>
/// </list>
/// CLI: <c>--vigil25d-lab [--seg=0|1|2] [--action=none|lane1|destroy|escher|lightning|escher_destroy]
/// [--shot=file.png] [--at=N] [--smoke=file.txt] [--quiet]</c>
/// </summary>
public sealed partial class Vigil25DNextScene : Node3D
{
    private const double Gravity = -24.0;
    private const double MoveSpeed = 6.2;
    private const double DashSpeed = 13.8;
    private const double JumpVel = 9.4;

    // Curved 3D manifold & multi-depth lane graph
    private BishopFrameCurve3d curve = null!;
    private MultiDepthLaneGraph laneGraph = null!;

    // Shaders & shared dynamic materials
    private Shader reliefShader = null!, cutawayShader = null!, volumetricShader = null!, waterShader = null!, nextCardShader = null!, mistShader = null!;
    private readonly List<ShaderMaterial> lanternMaterials = new();
    private readonly List<ShaderMaterial> escherMaterials = new();
    private readonly List<ShaderMaterial> lightningMaterials = new();
    private readonly Dictionary<string, Texture2D> texCache = new();

    // Scene roots, camera, HUD, audio
    private Node3D worldRoot = null!, dynamicRoot = null!, actorRoot = null!, fxRoot = null!;
    private Camera3D cam = null!;
    private CameraAttributesPractical camAttrs = null!;
    private WorldEnvironment worldEnv = null!;
    private ProceduralSkyMaterial skyMat = null!;
    private OmniLight3D lanternLight = null!;
    private Vigil25DNextHud hud = null!;
    private DuelSounds sounds = null!;

    // Live Cutaway Villa Wing (Segment 1: s = 32..58 m)
    private SolidArchitectureShell villaShell = null!;
    private MeshInstance3D cutawayShellMesh = null!, cutawayCapMesh = null!;
    private double lastCutS = -999.0, lastCutY = -999.0;
    private bool lastCutEnabled = false;

    // Live Volumetric Shadow Frustum + PR #4266 SoftVisibility2d + Breakable Stained Glass (Segment 1)
    private MeshInstance3D lanternFrustumMesh = null!, g3SoftPoolMesh = null!, stainedShaftsMesh = null!;
    private MeshInstance3D stainedWindowCard = null!;
    private readonly List<OccluderSegment2d> hallOccluders = new();
    private GeneralPolygon2d hallSoftVisRoom = null!;
    private bool stainedWindowShattered;
    private double lastVisS = -999.0, lastVisY = -999.0;

    // Kinetic World 2D setpieces: Tapestry (Seg 1), Shatter Pillar (Seg 1), Gears + Lift (Seg 2), Ferns (Seg 0 & 2)
    private TearableCloth2d tapestryCloth = null!;
    private MeshInstance3D tapestryMesh = null!;
    private readonly NextGenMeshBuffer tapestryBuf = new();
    private bool tapestrySlashed;

    private MeshInstance3D intactPillarMesh = null!, rubbleMesh = null!;
    private readonly List<FractureShard2d> rubbleShards = new();
    private readonly NextGenMeshBuffer rubbleBuf = new();
    private bool pillarShattered;

    private readonly List<(Node3D Node, int Teeth, double Ratio, double Phase, double Dir)> clockworkGears = new();
    private Node3D counterweightLift = null!;
    private double gearDriverAngle;

    private readonly List<(VerletCage2d Cage, MeshInstance3D Mesh, double LocalS, double BaseY, double ZOff, NextGenMeshBuffer Buf)> verletFerns = new();
    private readonly List<(G3ParallaxBridge.BoundFloraCage Cage, MeshInstance3D Mesh, double LocalS, double BaseY, double ZOff, NextGenMeshBuffer Buf)> g3Ferns = new();
    private readonly List<(MeshInstance3D Mesh, double S, double BaseY, double ZOff, double Phase)> rainDrops = new();
    private readonly List<MeshInstance3D> portalRings = new();

    // Painterly Hunter rig
    private Node3D hunterRoot = null!, hunterBody = null!;
    private MeshInstance3D sabreSprite = null!, staffSprite = null!, slashArcMesh = null!, lanternHalo = null!;
    private ShaderMaterial sabreMat = null!, staffMat = null!;
    private bool useStaff;

    // Hunter kinematics along curved manifold (s, y, lane)
    private double hunterS = 11.5, hunterY = 0.0, hunterVelS = 0.0, hunterVelY = 0.0;
    private int activeLane = 0;
    private bool facingRight = true;
    private double dashLeft, slashFlash, animTime, lightningFlash, escherBlend;
    private bool inLaneTransition;
    private DepthPortal activePortal;
    private double laneTransProgress;
    private bool laneTransForward = true;

    // Interactive engine toggles (F1..F5)
    private bool cinemaOn = true;
    private bool cutawayOn = true;
    private bool dofOn = true;
    private bool escherOn = false;

    // Smoothed cinema camera state
    private double camS = 11.5, camY = 2.6, camZLane = 0.0;
    private float currentFov = 35.0f, currentYawDeg = 0.0f;

    // CLI / automation flags
    private int startSeg = 0;
    private string startAction = "none";
    private string? shotPath, smokePath;
    private int shotAt = 24, frameSteps = 0;
    private bool quiet, shotSaved, quitQueued, actionApplied;

    public override void _Ready()
    {
        ParseArgs();
        LoadShaders();

        curve = BishopFrameCurve3d.CreateVigilShowcaseCurve(samplesPerSegment: 24);
        laneGraph = new MultiDepthLaneGraph(
            curve,
            lanes: new[]
            {
                new DepthLane(0, 0.0, "Foreground Viaduct"),
                new DepthLane(1, -4.2, "Background Nave")
            },
            portals: new[]
            {
                new DepthPortal(14.5, 0.0, 0, 1, "Viaduct West Arch"),
                new DepthPortal(23.0, 0.0, 0, 1, "Viaduct East Arch")
            });

        SetupEnvironmentAndCamera();

        sounds = new DuelSounds();
        AddChild(sounds);

        worldRoot = new Node3D { Name = "NextGenWorld" };
        dynamicRoot = new Node3D { Name = "NextGenDynamic" };
        actorRoot = new Node3D { Name = "NextGenActors" };
        fxRoot = new Node3D { Name = "NextGenFx" };
        AddChild(worldRoot);
        AddChild(dynamicRoot);
        AddChild(actorRoot);
        AddChild(fxRoot);

        var hudLayer = new CanvasLayer();
        AddChild(hudLayer);
        hud = new Vigil25DNextHud { Quiet = quiet };
        hudLayer.AddChild(hud);

        BuildWorld();
        BuildHunter();
        ApplyStartSegment();

        if (!string.IsNullOrEmpty(smokePath))
            RunSmokeAndQuit();
    }

    private void ParseArgs()
    {
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seg=") && int.TryParse(a[6..], out int seg))
                startSeg = Math.Clamp(seg, 0, 2);
            else if (a.StartsWith("--action="))
                startAction = a[9..].ToLowerInvariant();
            else if (a.StartsWith("--shot="))
                shotPath = a[7..];
            else if (a.StartsWith("--at=") && int.TryParse(a[5..], out int at))
                shotAt = Math.Max(4, at);
            else if (a.StartsWith("--smoke="))
                smokePath = a[8..];
            else if (a == "--quiet")
                quiet = true;
        }
    }

    private void LoadShaders()
    {
        reliefShader = GD.Load<Shader>("res://Vigil25DNext/Shaders/relief_bas.gdshader");
        cutawayShader = GD.Load<Shader>("res://Vigil25DNext/Shaders/cutaway_shell.gdshader");
        volumetricShader = GD.Load<Shader>("res://Vigil25DNext/Shaders/volumetric_frustum.gdshader");
        waterShader = GD.Load<Shader>("res://Vigil25DNext/Shaders/water_reflection.gdshader");
        nextCardShader = GD.Load<Shader>("res://Vigil25DNext/Shaders/nextgen_card.gdshader");
        mistShader = GD.Load<Shader>("res://Vigil25D/Shaders/mist_band.gdshader");
    }

    private Texture2D LoadTex(string resPath)
    {
        if (texCache.TryGetValue(resPath, out Texture2D? cached))
            return cached;
        var tex = GD.Load<Texture2D>(resPath);
        if (tex == null)
            throw new FileNotFoundException($"Missing Vigil25DNext texture: {resPath}");
        texCache[resPath] = tex;
        return tex;
    }

    private void SetupEnvironmentAndCamera()
    {
        skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.11f, 0.13f, 0.18f),
            SkyHorizonColor = new Color(0.56f, 0.64f, 0.44f),
            GroundBottomColor = new Color(0.06f, 0.05f, 0.09f),
            GroundHorizonColor = new Color(0.32f, 0.36f, 0.28f),
            SkyCurve = 0.22f
        };
        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.46f, 0.50f, 0.44f),
            AmbientLightEnergy = 0.55f,
            GlowEnabled = true,
            GlowIntensity = 0.48f,
            GlowBloom = 0.18f,
            GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Softlight,
            TonemapMode = global::Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.08f
        };

        camAttrs = new CameraAttributesPractical
        {
            DofBlurFarEnabled = false,
            DofBlurFarDistance = 24.0f,
            DofBlurFarTransition = 10.0f,
            DofBlurNearEnabled = false,
            DofBlurNearDistance = 7.5f,
            DofBlurNearTransition = 3.5f,
            DofBlurAmount = 0.06f
        };

        worldEnv = new WorldEnvironment { Environment = env };
        AddChild(worldEnv);

        cam = new Camera3D
        {
            Fov = 35.0f,
            Near = 0.2f,
            Far = 160.0f,
            Current = true,
            Attributes = camAttrs
        };
        AddChild(cam);

        lanternLight = new OmniLight3D
        {
            LightColor = new Color(1.0f, 0.72f, 0.32f),
            LightEnergy = 1.4f,
            OmniRange = 12.5f
        };
        AddChild(lanternLight);
    }

    private void BuildWorld()
    {
        Texture2D stoneTex = LoadTex("res://Textures/wall-stone.png");
        Texture2D cobbleTex = LoadTex("res://Textures/cobbles.png");
        Texture2D slateTex = LoadTex("res://Textures/slate-roof.png");
        Texture2D mossRockTex = LoadTex("res://Textures/soil-moss.png");
        Texture2D brassTex = LoadTex("res://Textures/brass.png");
        Texture2D cracksTex = LoadTex("res://Textures/cracks-stone.png");

        // 1. Continuous 96 m Curved 3D Viaduct & Courtyard Floor along BishopFrameCurve3d
        NextGenMeshBuffer mainFloor = CurveManifoldWarp3d.BuildCurvedTerrainStrip(
            curve, s0: 0.0, s1: curve.TotalLength, topY: 0.0, thickness: 1.8, zBack: -2.0, zFront: 1.9, segsPerMeter: 2);
        AddWarpedReliefMesh(mainFloor, cobbleTex, new Color(0.56f, 0.54f, 0.64f), new Color(0.42f, 0.56f, 0.38f), new Vector2(0.55f, 0.55f), fogAmount: 0.02f, name: "CurvedViaductFloor");

        // Deep stone under-arch viaduct plinth below main floor
        NextGenMeshBuffer underPlinth = CurveManifoldWarp3d.BuildCurvedTerrainStrip(
            curve, s0: 0.0, s1: curve.TotalLength, topY: -1.75, thickness: 4.5, zBack: -2.4, zFront: 1.5, segsPerMeter: 1);
        AddWarpedReliefMesh(underPlinth, stoneTex, new Color(0.30f, 0.27f, 0.38f), new Color(0.28f, 0.36f, 0.28f), new Vector2(0.38f, 0.38f), fogAmount: 0.14f, name: "ViaductUnderPlinth");

        // Segment 0: Background Depth Lane (Lane 1, z = -4.2 m) Elevated Nave Balcony + Portals
        NextGenMeshBuffer bgBalcony = CurveManifoldWarp3d.BuildCurvedTerrainStrip(
            curve, s0: 4.5, s1: 28.5, topY: 0.35, thickness: 1.4, zBack: -5.5, zFront: -2.9, segsPerMeter: 2);
        AddWarpedReliefMesh(bgBalcony, cobbleTex, new Color(0.44f, 0.44f, 0.56f), new Color(0.38f, 0.50f, 0.36f), new Vector2(0.52f, 0.52f), fogAmount: 0.16f, name: "BgNaveBalcony");

        BuildSegment0ViaductShowcase(stoneTex, mossRockTex, cobbleTex);
        BuildSegment1LiveCutawayHall(stoneTex, slateTex, cracksTex);
        BuildSegment2ClockworkBelfryAndEscher(stoneTex, brassTex);
        BuildAtmosphericRainAndMist();
    }

    private void BuildSegment0ViaductShowcase(Texture2D stoneTex, Texture2D mossRockTex, Texture2D cobbleTex)
    {
        // A. PR #4267 + PR #4266 Organic Terrain Islands (CatmullRomCurve2 + PolygonFillet2d + FeatheredSkirt2d + PolygonGradient2d + PolygonEdgeRibbon2d)
        var islandCtrl = new[]
        {
            new Vector2d(-3.4, -0.7),
            new Vector2d(0.0, -1.25),
            new Vector2d(3.5, -0.65),
            new Vector2d(3.1, 0.45),
            new Vector2d(1.0, 0.85),
            new Vector2d(-1.5, 0.78),
            new Vector2d(-3.3, 0.25)
        };
        var island = G3ParallaxBridge.BuildOrganicTerrainIsland(islandCtrl, smoothWithCatmullRom: true, filletRadius: 0.22, featherWidth: 0.28, uvScale: 0.32);

        PlaceIslandOnCurve(island, centerS: 9.0, baseY: -0.65, zOff: -2.45, mossRockTex, stoneTex, fog: 0.12f, name: "G3OrganicIsland_Back");
        PlaceIslandOnCurve(island, centerS: 20.5, baseY: -0.85, zOff: 2.25, mossRockTex, stoneTex, fog: 0.03f, name: "G3OrganicIsland_Fore");

        // B. Sculpted 3D Bas-Relief Arches & Mossy Boulders:
        //    - PolygonRelief2d (Poisson Laplacian inflated relief)
        //    - PR #4266 PolygonReliefGenerator (QuarterCircle curved bevel relief)
        GeneralPolygon2d archPoly = PolygonRelief2d.CreateGothicPointedArchSilhouette(width: 4.4, height: 6.2, pillarWidth: 0.78, archThickness: 0.72);
        NextGenMeshBuffer poissonArch = PolygonRelief2d.InflateRelief(archPoly, new ReliefOptions { CellSize = 0.26, MaxDepth = 0.62, ProfilePower = 0.58, SkirtWidth = 0.12 });
        NextGenMeshBuffer g3QuarterArch = G3ParallaxBridge.BuildCurvedBevelRelief(archPoly, bevelWidth: 0.26, height: 0.52, profileSteps: 5, profile: ReliefBevelProfile.QuarterCircle, uvScale: 0.42);

        PlaceLocalReliefOnCurve(poissonArch, centerS: 6.5, baseY: -0.15, zOff: -2.15, stoneTex, new Color(0.56f, 0.53f, 0.66f), fog: 0.08f, name: "ReliefArch_Poisson_0");
        PlaceLocalReliefOnCurve(g3QuarterArch, centerS: 14.5, baseY: -0.15, zOff: -2.20, stoneTex, new Color(0.58f, 0.55f, 0.68f), fog: 0.09f, name: "ReliefArch_G3Quarter_1");
        PlaceLocalReliefOnCurve(poissonArch, centerS: 23.0, baseY: -0.15, zOff: -2.15, stoneTex, new Color(0.54f, 0.51f, 0.64f), fog: 0.09f, name: "ReliefArch_Poisson_2");

        // Background Lane 1 arches along the parallel Nave Balcony (z = -5.4 m)
        PlaceLocalReliefOnCurve(g3QuarterArch, centerS: 11.5, baseY: 0.20, zOff: -5.55, stoneTex, new Color(0.44f, 0.44f, 0.56f), fog: 0.22f, name: "BgNaveArch_0");
        PlaceLocalReliefOnCurve(poissonArch, centerS: 23.5, baseY: 0.20, zOff: -5.55, stoneTex, new Color(0.44f, 0.44f, 0.56f), fog: 0.22f, name: "BgNaveArch_1");

        // Sculpted mossy boulders along viaduct curb catching warm amber grazing specular!
        GeneralPolygon2d boulderPoly = PolygonRelief2d.CreateMossyBoulderSilhouette(width: 2.2, height: 1.35, seed: 42);
        NextGenMeshBuffer boulderMesh = PolygonRelief2d.InflateRelief(boulderPoly, new ReliefOptions { CellSize = 0.20, MaxDepth = 0.58, ProfilePower = 0.55, SkirtWidth = 0.08 });
        PlaceLocalReliefOnCurve(boulderMesh, centerS: 8.8, baseY: -0.12, zOff: -1.35, mossRockTex, new Color(0.46f, 0.50f, 0.44f), fog: 0.04f, name: "ReliefBoulder_0");
        PlaceLocalReliefOnCurve(boulderMesh, centerS: 16.8, baseY: -0.12, zOff: -1.30, mossRockTex, new Color(0.46f, 0.50f, 0.44f), fog: 0.04f, name: "ReliefBoulder_1");

        // C. Two Upright Glowing Amber Depth Portals connecting Lane 0 <-> Lane 1 (at s = 14.5 & s = 23.0 inside archways!)
        var portalShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, blend_add, depth_draw_never, cull_disabled;
                void fragment() {
                    vec2 p = UV * 2.0 - 1.0;
                    float r = length(p);
                    float ring = exp(-pow((r - 0.72) * 8.5, 2.0));
                    float core = pow(max(0.0, 1.0 - r), 2.5) * 0.28;
                    float pulse = 0.78 + 0.22 * sin(TIME * 3.2 + atan(p.y, p.x) * 4.0);
                    float a = (ring * 0.78 + core) * pulse;
                    ALBEDO = vec3(1.0, 0.76, 0.34) * a * 1.15;
                    ALPHA = clamp(a, 0.0, 0.85);
                }
                """
        };
        var portalMat = new ShaderMaterial { Shader = portalShader };
        foreach (double ps in new[] { 14.5, 23.0 })
        {
            CurveFrame3d f = curve.SampleAtArcLength(ps);
            var ring = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(2.3f, 2.3f) },
                MaterialOverride = portalMat,
                Name = $"DepthPortal_{ps:F0}"
            };
            ring.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(1.55, -2.02)));
            worldRoot.AddChild(ring);
            portalRings.Add(ring);
        }

        // D. Rain-Puddle Planar Reflection Strip hovering cleanly at y = +0.025 m on curving viaduct
        NextGenMeshBuffer puddle = BuildCurvedRibbonSurface(s0: 2.5, s1: 29.0, y: 0.025, z0: -1.45, z1: 1.35, segs: 52);
        var waterMat = new ShaderMaterial { Shader = waterShader };
        lanternMaterials.Add(waterMat);
        lightningMaterials.Add(waterMat);
        worldRoot.AddChild(new MeshInstance3D
        {
            Mesh = Vigil25DNextMeshUpload.ToArrayMesh(puddle),
            MaterialOverride = waterMat,
            Name = "RainPuddleReflections"
        });

        // E. PR #4268 Zero-Overdraw Layered Parallax Hills (ParallaxLayerBlender2d) + Distant Gothic Spires
        var hillFront = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(0.0, -2.0), new Vector2d(34.0, -2.0), new Vector2d(32.0, 4.2),
            new Vector2d(22.0, 5.4), new Vector2d(12.0, 3.8), new Vector2d(4.0, 5.1)
        }));
        var hillBack = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(-2.0, -2.0), new Vector2d(36.0, -2.0), new Vector2d(34.0, 8.6),
            new Vector2d(24.0, 9.8), new Vector2d(14.0, 7.6), new Vector2d(5.0, 9.2), new Vector2d(-1.0, 7.4)
        }));
        var parallaxStack = G3ParallaxBridge.BuildZeroOverdrawParallaxStack(
            new[]
            {
                new ParallaxLayerInput(0, new[] { hillFront }),
                new ParallaxLayerInput(1, new[] { hillBack })
            },
            skirtOverlapMargin: 0.16,
            transitionWidth: 0.35,
            uvScale: 0.22);

        AddWarpedReliefMesh(CurveManifoldWarp3d.WarpBuffer(parallaxStack.LayerMeshes[0], curve, baseZOffset: -9.8, allowExtrapolation: true),
            mossRockTex, new Color(0.28f, 0.30f, 0.40f), new Color(0.30f, 0.38f, 0.30f), new Vector2(0.25f, 0.25f), fogAmount: 0.42f, name: "G3ZeroOverdrawHill_Front");
        AddWarpedReliefMesh(CurveManifoldWarp3d.WarpBuffer(parallaxStack.LayerMeshes[1], curve, baseZOffset: -14.2, allowExtrapolation: true),
            stoneTex, new Color(0.24f, 0.28f, 0.36f), new Color(0.30f, 0.38f, 0.32f), new Vector2(0.20f, 0.20f), fogAmount: 0.62f, name: "G3ZeroOverdrawHill_Back");

        // Painterly Ori skyline cards with feathered horizontal edges (ZERO vertical edge seams!)
        AddCurvedCard("res://Vigil25D/Art/skyline_mid_gables.png", s: 15.0, y: 5.5, zOff: -16.5, width: 42.0f, height: 15.5f, fog: 0.56f, soften: 0.72f, lanternReceive: 0.08f, edgeFadeX: 0.16f, escherWeight: 0.35f);
        AddCurvedCard("res://Vigil25D/Art/skyline_far_spires.png", s: 17.0, y: 7.4, zOff: -24.0, width: 52.0f, height: 19.0f, fog: 0.74f, soften: 0.85f, lanternReceive: 0.0f, edgeFadeX: 0.18f, escherWeight: 0.25f);
        // Atmospheric foreground framing archway (+Z)
        AddCurvedCard("res://Vigil25D/Art/villa_foreground_arch.png", s: 5.2, y: 3.1, zOff: 3.5, width: 6.4f, height: 7.6f, fog: 0.04f, soften: 0.4f, lanternReceive: 0.45f, tint: new Color(0.44f, 0.42f, 0.54f));
        AddCurvedCard("res://Vigil25D/Art/prop_iron_fence.png", s: 18.5, y: 1.02, zOff: 1.75, width: 3.4f, height: 2.1f, fog: 0.02f, soften: 0.3f, lanternReceive: 0.55f);
        AddCurvedCard("res://Vigil25D/Art/prop_stone_well.png", s: 10.2, y: 1.32, zOff: -3.55, width: 2.6f, height: 2.8f, fog: 0.16f, soften: 0.4f, lanternReceive: 0.65f);

        // F. PR #4268 Living CageWeights2d Ferns (both MeanValue and Harmonic!) along Segment 0
        Texture2D fernTex = LoadTex("res://Vigil25D/Art/foliage_fern_tuft.png");
        AddG3BoundFern(s: 7.6, y: -0.08, zOff: -0.95, width: 1.55, height: 2.1, CageWeightMethod.MeanValue, fernTex);
        AddG3BoundFern(s: 13.0, y: -0.08, zOff: 1.15, width: 1.45, height: 1.9, CageWeightMethod.Harmonic, fernTex);
        AddG3BoundFern(s: 18.2, y: -0.08, zOff: -1.05, width: 1.60, height: 2.2, CageWeightMethod.MeanValue, fernTex);
    }

    private void BuildSegment1LiveCutawayHall(Texture2D stoneTex, Texture2D slateTex, Texture2D cracksTex)
    {
        // A. Live Architectural 3D Cutaway Dollhouse (LiveCrossSection3d.BuildGothicVillaWing)
        // Spans s = 32..58 m, with cellar floor below, 3 pierced Gothic lancet windows (centers 36.77, 45.00, 53.23),
        // pitched wet slate roof & attic rafters!
        villaShell = LiveCrossSection3d.BuildGothicVillaWing(
            x0: 32.0, x1: 58.0, floorY: 0.0, wallHeight: 7.4, zBack: -6.4, zFront: 2.25);

        var shellMat = new ShaderMaterial { Shader = cutawayShader };
        shellMat.SetShaderParameter("stone_tex", stoneTex);
        shellMat.SetShaderParameter("roof_tex", slateTex);
        shellMat.SetShaderParameter("is_cut_cap", 0.0f);
        lanternMaterials.Add(shellMat);
        escherMaterials.Add(shellMat);
        lightningMaterials.Add(shellMat);

        var capMat = new ShaderMaterial { Shader = cutawayShader };
        capMat.SetShaderParameter("stone_tex", stoneTex);
        capMat.SetShaderParameter("roof_tex", slateTex);
        capMat.SetShaderParameter("is_cut_cap", 1.0f);
        lanternMaterials.Add(capMat);
        escherMaterials.Add(capMat);
        lightningMaterials.Add(capMat);

        cutawayShellMesh = new MeshInstance3D { Name = "LiveCutawayVillaShell", MaterialOverride = shellMat };
        cutawayCapMesh = new MeshInstance3D { Name = "LiveCutawayVillaCaps", MaterialOverride = capMat };
        dynamicRoot.AddChild(cutawayShellMesh);
        dynamicRoot.AddChild(cutawayCapMesh);

        // Distant misty cathedral backdrop seen through the 3 pierced Gothic lancet windows
        AddCurvedCard("res://Vigil25D/Art/skyline_far_spires.png", s: 45.0, y: 6.2, zOff: -18.0, width: 46.0f, height: 18.0f, fog: 0.68f, soften: 0.8f, lanternReceive: 0.0f, edgeFadeX: 0.16f, escherWeight: 0.30f);

        // B. Solid Carved Stone Pillars inside the Villa Hall acting as real 2D/3D light occluders!
        GeneralPolygon2d pillarPoly = PolygonRelief2d.CreateCarvedPillarSilhouette(width: 0.92, height: 6.4);
        NextGenMeshBuffer pillarRelief = PolygonRelief2d.InflateRelief(pillarPoly, new ReliefOptions { CellSize = 0.22, MaxDepth = 0.45, ProfilePower = 0.60 });
        foreach (double ps in new[] { 39.2, 42.6, 53.0 })
        {
            PlaceLocalReliefOnCurve(pillarRelief, centerS: ps, baseY: -0.05, zOff: -1.45, stoneTex, new Color(0.52f, 0.48f, 0.62f), fog: 0.04f, name: $"HallOccluderPillar_{ps:F0}");
            hallOccluders.Add(new OccluderSegment2d(new Vector2d(ps - 0.34, 0.0), new Vector2d(ps - 0.34, 5.6), BlocksLantern: true, BlocksMoonlight: true));
            hallOccluders.Add(new OccluderSegment2d(new Vector2d(ps + 0.34, 0.0), new Vector2d(ps + 0.34, 5.6), BlocksLantern: true, BlocksMoonlight: true));
        }

        // PR #4266 SoftVisibility2d enclosed hall with pillar holes!
        hallSoftVisRoom = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(32.5, 0.05), new Vector2d(57.5, 0.05), new Vector2d(57.5, 6.8), new Vector2d(32.5, 6.8)
        }));
        foreach (double ps in new[] { 39.2, 42.6, 53.0 })
        {
            hallSoftVisRoom.AddHole(new Polygon2d(new[]
            {
                new Vector2d(ps - 0.32, 0.6), new Vector2d(ps - 0.32, 4.8), new Vector2d(ps + 0.32, 4.8), new Vector2d(ps + 0.32, 0.6)
            }), bCheckContainment: true, bCheckOrientation: true);
        }

        // Real-time Volumetric Lantern Shadow Frustum + PR #4266 SoftVisibility2d pool (vivid volumetric haze!)
        var frustumMat = new ShaderMaterial { Shader = volumetricShader };
        frustumMat.SetShaderParameter("tint_color", new Color(1.0f, 0.72f, 0.28f));
        frustumMat.SetShaderParameter("intensity", 1.15f);
        frustumMat.SetShaderParameter("mist_strength", 0.26f);
        lanternFrustumMesh = new MeshInstance3D { Name = "VolumetricLanternFrustum", MaterialOverride = frustumMat };
        dynamicRoot.AddChild(lanternFrustumMesh);

        var g3SoftMat = new ShaderMaterial { Shader = volumetricShader };
        g3SoftMat.SetShaderParameter("tint_color", new Color(1.0f, 0.80f, 0.38f));
        g3SoftMat.SetShaderParameter("intensity", 0.58f);
        g3SoftMat.SetShaderParameter("mist_strength", 0.16f);
        g3SoftPoolMesh = new MeshInstance3D { Name = "G3SoftVisibilityPool", MaterialOverride = g3SoftMat };
        dynamicRoot.AddChild(g3SoftPoolMesh);

        // C. Breakable Stained-Glass Rose Window aligned DEAD-CENTER inside the real pierced middle Gothic lancet (s = 45.00 m)!
        stainedWindowCard = AddCurvedCard("res://Vigil25DNext/Art/stained_rose_window.png", s: 45.00, y: 3.77, zOff: -5.65, width: 2.48f, height: 4.48f, fog: 0.04f, soften: 0.15f, lanternReceive: 0.65f, rimGlow: 0.75f, tint: new Color(1.12f, 1.06f, 1.10f));
        var shaftMat = new ShaderMaterial { Shader = volumetricShader };
        shaftMat.SetShaderParameter("tint_color", new Color(0.86f, 0.94f, 0.72f));
        shaftMat.SetShaderParameter("intensity", 1.05f);
        shaftMat.SetShaderParameter("mist_strength", 0.30f);
        stainedShaftsMesh = new MeshInstance3D { Name = "StainedGlassMoonlightShafts", MaterialOverride = shaftMat };
        dynamicRoot.AddChild(stainedShaftsMesh);
        RebuildStainedGlassShafts();

        // PR #4266 DirectionalLightShafts2d clerestory shafts filtering between attic beams!
        var clerestoryOccluders = new[]
        {
            new Segment2d(new Vector2d(32.5, 6.2), new Vector2d(35.8, 6.2)),
            new Segment2d(new Vector2d(38.2, 6.2), new Vector2d(46.2, 6.2)),
            new Segment2d(new Vector2d(49.0, 6.2), new Vector2d(57.5, 6.2))
        };
        NextGenMeshBuffer g3Shafts = G3ParallaxBridge.BuildCanopyLightShafts(
            new AxisAlignedBox2d(32.5, 0.0, 57.5, 6.5),
            new Vector2d(0.32, -0.95),
            clerestoryOccluders,
            zPlane: -2.4);
        var g3ShaftMat = new ShaderMaterial { Shader = volumetricShader };
        g3ShaftMat.SetShaderParameter("tint_color", new Color(0.76f, 0.88f, 0.62f));
        g3ShaftMat.SetShaderParameter("intensity", 0.42f);
        worldRoot.AddChild(new MeshInstance3D
        {
            Mesh = Vigil25DNextMeshUpload.ToArrayMesh(CurveManifoldWarp3d.WarpBuffer(g3Shafts, curve, baseZOffset: 0.0, allowExtrapolation: true)),
            MaterialOverride = g3ShaftMat,
            Name = "G3ClerestoryLightShafts"
        });

        // D. Sabre-Slashable Ornate Velvet Tapestry (TearableCloth2d + ornate_tapestry.png) at s = 46.6..48.85 m
        Texture2D tapTex = LoadTex("res://Vigil25DNext/Art/ornate_tapestry.png");
        var tapMat = new ShaderMaterial { Shader = nextCardShader };
        tapMat.SetShaderParameter("albedo_tex", tapTex);
        tapMat.SetShaderParameter("tint", new Color(0.96f, 0.90f, 0.88f));
        tapMat.SetShaderParameter("lantern_receive", 0.72f);
        tapMat.SetShaderParameter("rim_glow", 0.30f);
        lanternMaterials.Add(tapMat);
        escherMaterials.Add(tapMat);
        lightningMaterials.Add(tapMat);

        tapestryMesh = new MeshInstance3D { Name = "TearableOrnateTapestry", MaterialOverride = tapMat };
        dynamicRoot.AddChild(tapestryMesh);

        // E. Voronoi-Shatterable Cracked Stone Pillar (PolygonFractureSim2d) at s = 50.2 m
        GeneralPolygon2d crackPoly = PolygonRelief2d.CreateCarvedPillarSilhouette(width: 1.15, height: 4.5);
        NextGenMeshBuffer crackBuf = PolygonRelief2d.InflateRelief(crackPoly, new ReliefOptions { CellSize = 0.20, MaxDepth = 0.46, ProfilePower = 0.60 });
        intactPillarMesh = PlaceLocalReliefOnCurve(crackBuf, centerS: 50.2, baseY: -0.04, zOff: -0.50, stoneTex, new Color(0.76f, 0.68f, 0.76f), fog: 0.02f, name: "ShatterableStonePillar");

        var rubbleMat = MakeReliefMat(stoneTex, new Color(0.86f, 0.78f, 0.76f), new Color(0.58f, 0.64f, 0.48f), new Vector2(0.55f, 0.55f), fogAmount: 0.01f);
        rubbleMesh = new MeshInstance3D { Name = "VoronoiFractureRubble", MaterialOverride = rubbleMat };
        dynamicRoot.AddChild(rubbleMesh);

        ResetDestructibles();
    }

    private void BuildSegment2ClockworkBelfryAndEscher(Texture2D stoneTex, Texture2D brassTex)
    {
        // A. Sweeping 75° Clockwork Belfry Backdrop with wide seamless edge-feathering (ZERO rectangle border!)
        AddCurvedCard("res://Vigil25DNext/Art/belfry_storm_skyline.png", s: 75.5, y: 7.2, zOff: -18.5, width: 60.0f, height: 26.0f, fog: 0.36f, soften: 0.50f, lanternReceive: 0.10f, edgeFadeX: 0.18f, bottomFadeY: 0.12f, escherWeight: 0.32f);

        // B. 4 Interlocking Procedural 3D Burnished Brass Spur Gears (GearMesh2d.BuildSpurGearMesh + brass.png!)
        var gearSpecs = new (int Teeth, double Radius, double LocalS, double LocalY, double ZOff, int Dir)[]
        {
            (24, 2.15, 70.0, 3.6, -2.85, +1),
            (16, 1.43, 73.58, 3.6, -2.85, -1),
            (12, 1.07, 75.55, 5.15, -2.85, +1),
            (20, 1.79, 78.30, 4.35, -2.85, -1)
        };
        double runningRatio = 1.0;
        for (int i = 0; i < gearSpecs.Length; i++)
        {
            var g = gearSpecs[i];
            if (i > 0)
                runningRatio *= (double)gearSpecs[i - 1].Teeth / g.Teeth;
            double phase = i == 0 ? 0.0 : GearMesh2d.ComputeMeshingPhaseOffset(g.Teeth);

            NextGenMeshBuffer gearBuf = GearMesh2d.BuildSpurGearMesh(g.Teeth, g.Radius, thicknessZ: 0.40, hubRadius: g.Radius * 0.26, spokes: 6);
            var gearMat = MakeReliefMat(brassTex, new Color(1.0f, 0.80f, 0.42f), new Color(0.92f, 0.76f, 0.42f), new Vector2(0.55f, 0.55f), fogAmount: 0.04f);
            gearMat.SetShaderParameter("specular_strength", 1.35f);
            gearMat.SetShaderParameter("deep_ao_tint", new Color(0.24f, 0.16f, 0.10f));

            var pivot = new Node3D { Name = $"ClockworkGear_{i}_{g.Teeth}T" };
            CurveFrame3d f = curve.SampleAtArcLength(g.LocalS);
            pivot.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(g.LocalY, g.ZOff)));
            pivot.AddChild(new MeshInstance3D { Mesh = Vigil25DNextMeshUpload.ToArrayMesh(gearBuf), MaterialOverride = gearMat });
            worldRoot.AddChild(pivot);
            clockworkGears.Add((pivot, g.Teeth, runningRatio, phase, g.Dir));
        }

        // Moving Brass Counterweight Lift driven by the clockwork gears (s = 74.8 m)
        counterweightLift = new Node3D { Name = "ClockworkCounterweightLift" };
        var liftMat = MakeReliefMat(brassTex, new Color(0.88f, 0.68f, 0.34f), new Color(0.76f, 0.60f, 0.32f), new Vector2(0.6f, 0.6f), fogAmount: 0.04f);
        counterweightLift.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.8f, 0.32f, 1.8f) },
            MaterialOverride = liftMat
        });
        worldRoot.AddChild(counterweightLift);

        // C. M.C. Escher "Relativity" Impossible Architecture Vista (crisp hollow stone arches & narrow stepped staircases!)
        BuildEscherRelativityVista(stoneTex);

        // D. Kinetic Reactive Foliage along the Belfry Spiral: VerletCage2d + PR #4268 CageWeights2d (Harmonic)
        Texture2D fernTex = LoadTex("res://Vigil25D/Art/foliage_fern_droop.png");
        AddVerletFern(s: 67.5, y: -0.10, zOff: -1.10, width: 1.5, height: 2.15, fernTex);
        AddG3BoundFern(s: 72.2, y: -0.10, zOff: 1.15, width: 1.55, height: 2.25, CageWeightMethod.Harmonic, fernTex);
        AddVerletFern(s: 77.4, y: -0.10, zOff: -1.05, width: 1.65, height: 2.35, fernTex);
        AddG3BoundFern(s: 82.0, y: -0.10, zOff: 1.05, width: 1.50, height: 2.05, CageWeightMethod.MeanValue, fernTex);

        // Belfry sculpted pointed arches framing the sweeping 75° curve (planted cleanly into floor!)
        GeneralPolygon2d belfryArch = PolygonRelief2d.CreateGothicPointedArchSilhouette(width: 4.8, height: 6.8, pillarWidth: 0.82, archThickness: 0.78);
        NextGenMeshBuffer belfryRelief = G3ParallaxBridge.BuildCurvedBevelRelief(belfryArch, bevelWidth: 0.28, height: 0.55, profileSteps: 5, profile: ReliefBevelProfile.QuarterCircle);
        PlaceLocalReliefOnCurve(belfryRelief, centerS: 65.5, baseY: -0.18, zOff: -2.25, stoneTex, new Color(0.56f, 0.53f, 0.66f), fog: 0.08f, name: "BelfryReliefArch_0");
        PlaceLocalReliefOnCurve(belfryRelief, centerS: 83.5, baseY: -0.18, zOff: -2.25, stoneTex, new Color(0.56f, 0.53f, 0.66f), fog: 0.10f, name: "BelfryReliefArch_1");
    }

    private void BuildEscherRelativityVista(Texture2D stoneTex)
    {
        // Sculpt crisp Gothic pointed colonnade arches & narrow stepped stair flights (NO bulky trapezoid!)
        GeneralPolygon2d escherArch = PolygonRelief2d.CreateGothicPointedArchSilhouette(width: 3.4, height: 4.8, pillarWidth: 0.54, archThickness: 0.52);
        NextGenMeshBuffer archBuf = PolygonRelief2d.InflateRelief(escherArch, new ReliefOptions { CellSize = 0.24, MaxDepth = 0.44, ProfilePower = 0.60 });
        ArrayMesh archMesh = Vigil25DNextMeshUpload.ToArrayMesh(archBuf);

        // Slender Escher stair flight beam (underside steps parallel to topside -> architectural bridge, not solid triangle!)
        var stairPts = new List<Vector2d>();
        const int nSteps = 6;
        const double stepW = 0.68, stepH = 0.44, beamThick = 0.58;
        stairPts.Add(new Vector2d(0.0, 0.0));
        for (int i = 0; i < nSteps; i++)
        {
            stairPts.Add(new Vector2d(i * stepW, (i + 1) * stepH));
            stairPts.Add(new Vector2d((i + 1) * stepW, (i + 1) * stepH));
        }
        stairPts.Add(new Vector2d(nSteps * stepW, nSteps * stepH - beamThick));
        stairPts.Add(new Vector2d(beamThick * 0.8, -beamThick * 0.2));
        NextGenMeshBuffer stairBuf = PolygonRelief2d.InflateRelief(new Polygon2d(stairPts), new ReliefOptions { CellSize = 0.22, MaxDepth = 0.36, ProfilePower = 0.58 });
        ArrayMesh stairMesh = Vigil25DNextMeshUpload.ToArrayMesh(stairBuf);

        var escherMat = MakeReliefMat(stoneTex, new Color(0.58f, 0.56f, 0.68f), new Color(0.46f, 0.56f, 0.46f), new Vector2(0.75f, 0.75f), fogAmount: 0.18f);

        // Frame left, top-center, and right behind the meshing brass gears like an M.C. Escher Relativity cathedral!
        PlaceEscherPiece(archMesh, escherMat, s: 68.0, y: 6.4, zOff: -7.4, rollDeg: 90.0f, scale: 0.92f, "EscherArch_LeftSideways90");
        PlaceEscherPiece(stairMesh, escherMat, s: 69.2, y: 5.8, zOff: -8.0, rollDeg: 90.0f, scale: 0.95f, "EscherStair_LeftSideways90");
        PlaceEscherPiece(archMesh, escherMat, s: 74.5, y: 9.8, zOff: -8.2, rollDeg: 180.0f, scale: 1.05f, "EscherArch_TopInverted180");
        PlaceEscherPiece(stairMesh, escherMat, s: 77.2, y: 8.6, zOff: -7.8, rollDeg: 180.0f, scale: 0.95f, "EscherStair_TopInverted180");
        PlaceEscherPiece(archMesh, escherMat, s: 81.2, y: 6.2, zOff: -7.4, rollDeg: -90.0f, scale: 0.92f, "EscherArch_RightNeg90");
        PlaceEscherPiece(stairMesh, escherMat, s: 80.6, y: 2.2, zOff: -7.9, rollDeg: -15.0f, scale: 0.90f, "EscherStair_RightDiag");
    }

    private void PlaceEscherPiece(ArrayMesh mesh, ShaderMaterial mat, double s, double y, double zOff, float rollDeg, float scale, string name)
    {
        CurveFrame3d f = curve.SampleAtArcLength(s);
        Basis b = FrameBasis(f) * Basis.FromEuler(new Vector3(0, 0, Mathf.DegToRad(rollDeg)));
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = mat,
            Scale = new Vector3(scale, scale, scale)
        };
        mi.GlobalTransform = new Transform3D(b.Scaled(new Vector3(scale, scale, scale)), ToGodot(f.LocalToWorld(y, zOff)));
        worldRoot.AddChild(mi);
    }

    private void BuildAtmosphericRainAndMist()
    {
        // Soft Ori-style inter-plane drifting yellow-green mist sheets along curved spline
        for (int i = 0; i < 6; i++)
        {
            double ms = 8.0 + i * 15.0;
            CurveFrame3d f = curve.SampleAtArcLength(ms);
            var mMat = new ShaderMaterial { Shader = mistShader };
            mMat.SetShaderParameter("mist_color", new Color(0.64f, 0.72f, 0.50f));
            mMat.SetShaderParameter("density", i % 2 == 0 ? 0.24f : 0.18f);
            mMat.SetShaderParameter("scroll_speed", 0.035f + i * 0.005f);
            var quad = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(22.0f, 5.2f) },
                MaterialOverride = mMat,
                Name = $"DriftingMist_{i}"
            };
            quad.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(1.5, i % 2 == 0 ? -3.4 : -7.2)));
            fxRoot.AddChild(quad);
        }

        // Slanted rain streaks along curve
        var rainMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.84f, 0.90f, 0.76f, 0.24f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        var rainMesh = new QuadMesh { Size = new Vector2(0.022f, 0.85f) };
        var rng = new Random(777);
        for (int i = 0; i < 72; i++)
        {
            double rs = 1.0 + rng.NextDouble() * (curve.TotalLength - 2.0);
            double ry = 0.5 + rng.NextDouble() * 8.5;
            double rz = -4.5 + rng.NextDouble() * 6.7;
            var mi = new MeshInstance3D { Mesh = rainMesh, MaterialOverride = rainMat };
            fxRoot.AddChild(mi);
            rainDrops.Add((mi, rs, ry, rz, rng.NextDouble() * 10.0));
        }
    }

    private void BuildHunter()
    {
        hunterRoot = new Node3D { Name = "Hunter25DNext" };
        hunterBody = new Node3D { Name = "Body" };
        hunterRoot.AddChild(hunterBody);
        actorRoot.AddChild(hunterRoot);

        Texture2D sabreTex = LoadTex("res://Vigil25D/Art/hunter_sabre.png");
        Texture2D staffTex = LoadTex("res://Vigil25D/Art/hunter_staff.png");

        sabreMat = new ShaderMaterial { Shader = nextCardShader };
        sabreMat.SetShaderParameter("albedo_tex", sabreTex);
        sabreMat.SetShaderParameter("tint", new Color(0.86f, 0.84f, 0.82f));
        sabreMat.SetShaderParameter("rim_glow", 0.42f);
        sabreMat.SetShaderParameter("lantern_receive", 0.36f);
        lanternMaterials.Add(sabreMat);
        escherMaterials.Add(sabreMat);
        lightningMaterials.Add(sabreMat);

        staffMat = new ShaderMaterial { Shader = nextCardShader };
        staffMat.SetShaderParameter("albedo_tex", staffTex);
        staffMat.SetShaderParameter("tint", new Color(0.86f, 0.84f, 0.82f));
        staffMat.SetShaderParameter("rim_glow", 0.42f);
        staffMat.SetShaderParameter("lantern_receive", 0.36f);
        lanternMaterials.Add(staffMat);
        escherMaterials.Add(staffMat);
        lightningMaterials.Add(staffMat);

        float sabreAspect = (float)sabreTex.GetWidth() / Math.Max(1, sabreTex.GetHeight());
        float staffAspect = (float)staffTex.GetWidth() / Math.Max(1, staffTex.GetHeight());
        const float hHeight = 2.15f;

        sabreSprite = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(hHeight * sabreAspect, hHeight) },
            MaterialOverride = sabreMat,
            Position = new Vector3(0, hHeight * 0.49f, 0)
        };
        staffSprite = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(hHeight * staffAspect, hHeight) },
            MaterialOverride = staffMat,
            Position = new Vector3(0, hHeight * 0.49f, 0),
            Visible = false
        };
        hunterBody.AddChild(sabreSprite);
        hunterBody.AddChild(staffSprite);

        // Warm glowing amber lantern halo beside Hunter's hand
        var haloMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode unshaded, blend_add, depth_draw_never, cull_disabled;
                    void fragment() {
                        float d = length(UV * 2.0 - 1.0);
                        float g = pow(max(0.0, 1.0 - d), 2.4);
                        ALBEDO = vec3(1.0, 0.72, 0.28) * g * 0.95;
                        ALPHA = g * 0.58;
                    }
                    """
            }
        };
        lanternHalo = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.4f, 2.4f) },
            MaterialOverride = haloMat,
            Position = new Vector3(0.45f, 1.18f, 0.14f)
        };
        hunterBody.AddChild(lanternHalo);

        // Crisp glowing Sabre slash arc FX
        slashArcMesh = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.4f, 1.8f) },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1.0f, 0.88f, 0.56f, 0.0f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add
            },
            Position = new Vector3(1.1f, 1.25f, 0.18f),
            Visible = false
        };
        hunterBody.AddChild(slashArcMesh);
    }

    private void ApplyStartSegment()
    {
        JumpToSegment(startSeg, silent: true);
    }

    private void JumpToSegment(int seg, bool silent = false)
    {
        activeLane = 0;
        inLaneTransition = false;
        hunterVelS = 0.0;
        hunterVelY = 0.0;
        hunterY = 0.0;

        hunterS = seg switch
        {
            0 => 12.2,
            1 => 46.2,
            _ => 74.0
        };
        camS = hunterS;
        camY = seg == 1 ? 3.25 : 2.6;
        camZLane = 0.0;
        lastCutS = -999.0;
        lastVisS = -999.0;

        if (!silent)
        {
            string title = seg switch
            {
                0 => "SEGMENT I  —  CURVING VIADUCT & MULTI-DEPTH COURTYARD",
                1 => "SEGMENT II  —  LIVE 3D CUTAWAY VILLA & VOLUMETRIC SHADOWS",
                _ => "SEGMENT III  —  CLOCKWORK BELFRY SPIRAL & ESCHER VISTA"
            };
            hud.ShowBanner(title, 3.2);
        }
    }

    private void ResetDestructibles()
    {
        tapestryCloth = new TearableCloth2d(new Vector2d(46.6, 4.95), width: 2.25, height: 3.95, cols: 8, rows: 10);
        tapestrySlashed = false;

        pillarShattered = false;
        rubbleShards.Clear();
        rubbleBuf.Clear();
        if (intactPillarMesh != null) intactPillarMesh.Visible = true;
        if (rubbleMesh != null) rubbleMesh.Mesh = new ArrayMesh();

        stainedWindowShattered = false;
        if (stainedWindowCard != null) stainedWindowCard.Visible = true;
        RebuildStainedGlassShafts();
    }

    public override void _Input(InputEvent ev)
    {
        if (ev is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.Key1: JumpToSegment(0); break;
                case Key.Key2: JumpToSegment(1); break;
                case Key.Key3: JumpToSegment(2); break;
                case Key.Q:
                    useStaff = !useStaff;
                    sabreSprite.Visible = !useStaff;
                    staffSprite.Visible = useStaff;
                    hud.Callout(useStaff ? "TRICK WEAPON: IRON STAFF" : "TRICK WEAPON: LANTERN SABRE", new Color(1.0f, 0.86f, 0.52f), 1.4);
                    break;
                case Key.E: TryToggleDepthLane(); break;
                case Key.F1:
                    cinemaOn = !cinemaOn;
                    hud.Callout(cinemaOn ? "CINEMA LENS: DYNAMIC YAW & BREATHING FOV" : "CINEMA LENS: FLAT LOCKED", new Color(0.84f, 0.94f, 0.72f), 1.6);
                    break;
                case Key.F2:
                    cutawayOn = !cutawayOn;
                    lastCutS = -999.0;
                    hud.Callout(cutawayOn ? "LIVE 3D CUTAWAY: OPEN AROUND HUNTER" : "LIVE 3D CUTAWAY: SOLID FACADE CLOSED", new Color(1.0f, 0.82f, 0.44f), 1.6);
                    break;
                case Key.F3:
                    lightningFlash = 1.0;
                    hud.Callout("STORM-LIGHTNING SILHOUETTE INVERSION", new Color(0.92f, 0.98f, 0.74f), 1.4);
                    break;
                case Key.F4:
                    dofOn = !dofOn;
                    hud.Callout(dofOn ? "BOKEH DEPTH-OF-FIELD: ON" : "BOKEH DEPTH-OF-FIELD: OFF", new Color(0.80f, 0.92f, 0.98f), 1.4);
                    break;
                case Key.F5:
                    escherOn = !escherOn;
                    hud.Callout(escherOn ? "M.C. ESCHER MEZZOTINT ENGRAVING MODE" : "ORI PAINTERLY ATMOSPHERE MODE", new Color(0.94f, 0.90f, 0.76f), 1.8);
                    break;
                case Key.R:
                    ResetDestructibles();
                    hud.Callout("DESTRUCTIBLES RESTORED", new Color(0.84f, 0.92f, 0.76f), 1.4);
                    break;
                case Key.Shift:
                    TriggerQuickstep();
                    break;
                case Key.Space:
                case Key.W:
                    if (hunterY <= ActiveFloorY() + 0.04)
                        hunterVelY = JumpVel;
                    break;
            }
        }
        else if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
        {
            PerformSabreSlash();
        }
    }

    private void TriggerQuickstep()
    {
        if (dashLeft > 0.05) return;
        dashLeft = 0.24;
        double dir = facingRight ? 1.0 : -1.0;
        hunterVelS = dir * DashSpeed;
        // Billow nearby tapestry & kinetic ferns!
        tapestryCloth.ApplyWakeImpulse(new Vector2d(hunterS, hunterY + 1.1), new Vector2d(hunterVelS, 0.0), 2.8);
        foreach (var vf in verletFerns)
            vf.Cage.ApplyWakeImpulse(new Vector2d(hunterS - vf.LocalS, hunterY + 1.0 - vf.BaseY), new Vector2d(hunterVelS, 0.0), 2.6);
    }

    private void TryToggleDepthLane()
    {
        if (inLaneTransition) return;
        DepthPortal? near = laneGraph.FindNearestPortal(activeLane, hunterS, hunterY, maxArcDistance: 4.5, maxVerticalDistance: 3.0, bidirectional: true);
        if (near == null)
        {
            hud.Callout("WALK NEAR A GLOWING DEPTH PORTAL (S=14m / S=23m) TO SWITCH LANE", new Color(0.95f, 0.74f, 0.42f), 1.8);
            return;
        }
        activePortal = near.Value;
        laneTransForward = activeLane == activePortal.FromLane;
        inLaneTransition = true;
        laneTransProgress = 0.0;
        hud.Callout(laneTransForward ? "STEPPING INTO BACKGROUND NAVE (Z = -4.2m)" : "RETURNING TO FOREGROUND VIADUCT (Z = 0m)", new Color(1.0f, 0.84f, 0.44f), 1.8);
    }

    private void PerformSabreSlash(bool forceAllInSegment1 = false)
    {
        slashFlash = 0.22;
        double dir = facingRight ? 1.0 : -1.0;

        // 1. Dramatic Diagonal Sabre Slash across Ornate Velvet Tapestry -> cleanly shears lower half off!
        if (!tapestrySlashed && (forceAllInSegment1 || Math.Abs(hunterS - 47.7) < 3.6))
        {
            int cut = tapestryCloth.Slash(new Vector2d(46.2, 3.45), new Vector2d(49.2, 2.25));
            tapestryCloth.ApplyWakeImpulse(new Vector2d(47.7, 2.2), new Vector2d(dir * 6.5, -1.2), 2.4);
            tapestrySlashed = cut > 0;
            if (tapestrySlashed && !forceAllInSegment1)
                hud.Callout($"VELVET TAPESTRY SHEARED IN TWO ({cut} SPRINGS SEVERED!)", new Color(1.0f, 0.72f, 0.48f), 1.8);
        }

        // 2. Voronoi-Shatter Cracked Stone Pillar (PolygonFractureSim2d) at s = 50.2 m -> 14 3D stone shards!
        if (!pillarShattered && (forceAllInSegment1 || Math.Abs(hunterS - 50.2) < 4.5))
        {
            var pillarBox = new Polygon2d(new[]
            {
                new Vector2d(49.60, 0.12), new Vector2d(50.80, 0.12),
                new Vector2d(50.80, 4.45), new Vector2d(49.60, 4.45)
            });
            List<FractureShard2d> shards = PolygonFractureSim2d.FractureConvexPolygon(
                pillarBox, new Vector2d(49.8, 1.9), shardCount: 14, seed: 2026);
            for (int i = 0; i < shards.Count; i++)
            {
                double spread = ((i % 5) - 2) * 1.15;
                shards[i].Velocity = new Vector2d(dir * (1.8 + (i % 3) * 1.1) + spread, 2.6 + (i % 4) * 1.35);
                shards[i].AngularVelocity = ((i % 2 == 0) ? 1.0 : -1.0) * (3.0 + (i % 4) * 1.4);
            }
            rubbleShards.Clear();
            rubbleShards.AddRange(shards);
            pillarShattered = true;
            if (intactPillarMesh != null) intactPillarMesh.Visible = false;
            if (!forceAllInSegment1)
                hud.Callout($"STONE PILLAR VORONOI-SHATTERED ({shards.Count} 3D SHARDS!)", new Color(1.0f, 0.84f, 0.46f), 1.8);
        }

        // 3. Shatter Stained-Glass Rose Lancet (s = 45.00 m) -> Widens Volumetric Moonlight Shaft!
        if (!stainedWindowShattered && (forceAllInSegment1 || Math.Abs(hunterS - 45.0) < 4.5))
        {
            stainedWindowShattered = true;
            if (stainedWindowCard != null) stainedWindowCard.Visible = false;
            RebuildStainedGlassShafts();
            if (!forceAllInSegment1)
                hud.Callout("STAINED ROSE WINDOW SHATTERED — MOONLIGHT FLOOD!", new Color(0.86f, 0.96f, 0.68f), 1.9);
        }
    }

    private void RebuildStainedGlassShafts()
    {
        if (stainedShaftsMesh == null) return;
        IReadOnlyList<Vector2d>? jagged = stainedWindowShattered
            ? new[]
            {
                new Vector2d(43.5, 1.5), new Vector2d(46.5, 1.5),
                new Vector2d(46.4, 5.4), new Vector2d(45.0, 6.1), new Vector2d(43.6, 5.4)
            }
            : null;
        var windows = new[]
        {
            new ApertureWindow(
                X0: 43.8, X1: 46.2, Y0: 1.65, Y1: 5.85,
                Tint: stainedWindowShattered ? new Vector3f(0.90f, 0.98f, 0.74f) : new Vector3f(0.92f, 0.62f, 0.88f),
                Shattered: stainedWindowShattered,
                JaggedHolePoly: jagged)
        };
        NextGenMeshBuffer localShafts = VolumetricShadowFrustum3d.BuildApertureLightShafts(
            windows,
            lightDir: new Vector2d(0.42, -0.91).Normalized,
            occluders: hallOccluders,
            zWindow: -5.65,
            zFloor: 0.75,
            shaftLength: 10.8,
            floorY: 0.0);
        NextGenMeshBuffer warped = CurveManifoldWarp3d.WarpBuffer(localShafts, curve, baseZOffset: 0.0, allowExtrapolation: true);
        stainedShaftsMesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(warped);
    }

    private double ActiveFloorY() => activeLane == 1 ? 0.35 : 0.0;

    public override void _Process(double delta)
    {
        double dt = Math.Min(delta, 1.0 / 30.0);
        animTime += dt;
        frameSteps++;

        // Apply automated CLI showcase action cleanly once the scene settles
        if (!actionApplied && frameSteps == 6)
        {
            actionApplied = true;
            ApplyCliAction();
        }

        StepHunter(dt);
        StepKineticWorld(dt);
        UpdateLiveCutaway();
        UpdateVolumetricShadows();
        UpdateCameraAndShaders(dt);
        UpdateRain(dt);

        if (!string.IsNullOrEmpty(shotPath) && !shotSaved && frameSteps >= shotAt)
            CaptureScreenshotAndQuit();
    }

    private void ApplyCliAction()
    {
        switch (startAction)
        {
            case "lane1":
                activeLane = 1;
                hunterS = 14.5;
                hunterY = 0.35;
                camS = hunterS;
                camZLane = -4.2;
                break;
            case "destroy":
                hunterS = 46.5;
                PerformSabreSlash(forceAllInSegment1: true);
                for (int k = 0; k < 14; k++)
                {
                    tapestryCloth.Step(1.0 / 60.0, new Vector2d(1.6, 0.0));
                    PolygonFractureSim2d.StepShards(rubbleShards, 1.0 / 60.0, floorY: 0.12);
                }
                break;
            case "escher":
                escherOn = true;
                escherBlend = 1.0;
                break;
            case "escher_destroy":
                escherOn = true;
                escherBlend = 1.0;
                hunterS = 46.5;
                PerformSabreSlash(forceAllInSegment1: true);
                for (int k = 0; k < 14; k++)
                {
                    tapestryCloth.Step(1.0 / 60.0, new Vector2d(1.6, 0.0));
                    PolygonFractureSim2d.StepShards(rubbleShards, 1.0 / 60.0, floorY: 0.12);
                }
                break;
            case "lightning":
                lightningFlash = 0.92;
                break;
        }
    }

    private void StepHunter(double dt)
    {
        double moveInput = 0.0;
        if (string.IsNullOrEmpty(shotPath))
        {
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) moveInput -= 1.0;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) moveInput += 1.0;
        }

        if (inLaneTransition)
        {
            laneTransProgress = Math.Min(1.0, laneTransProgress + dt * 1.9);
            DepthTransitionSample sample = laneGraph.EvaluateTransition(activePortal, activeLane, laneTransProgress, arcLead: 0.0, yArcLift: 0.55);
            hunterS = sample.ArcLength;
            hunterY = sample.Y;
            if (laneTransProgress >= 1.0)
            {
                inLaneTransition = false;
                activeLane = laneTransForward ? activePortal.ToLane : activePortal.FromLane;
                hunterY = ActiveFloorY();
            }
        }
        else
        {
            if (dashLeft > 0.0)
                dashLeft = Math.Max(0.0, dashLeft - dt);
            else
                hunterVelS = moveInput * MoveSpeed;

            if (Math.Abs(moveInput) > 0.1) facingRight = moveInput > 0.0;

            hunterS = Math.Clamp(hunterS + hunterVelS * dt, 1.5, curve.TotalLength - 2.0);
            if (activeLane == 1)
                hunterS = Math.Clamp(hunterS, 5.2, 27.8);

            hunterVelY += Gravity * dt;
            hunterY += hunterVelY * dt;
            double floorY = ActiveFloorY();
            if (hunterY < floorY)
            {
                hunterY = floorY;
                hunterVelY = 0.0;
            }
        }

        // Compute current Hunter Z offset along the curved manifold
        double zLane = inLaneTransition
            ? laneGraph.EvaluateTransition(activePortal, activeLane, laneTransProgress, arcLead: 0.0, yArcLift: 0.55).ZOffset
            : laneGraph.GetLaneZOffset(activeLane);

        CurveFrame3d f = curve.SampleAtArcLength(hunterS);
        Vector3d wPos = f.LocalToWorld(hunterY, zLane);
        hunterRoot.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(wPos));

        float bob = Math.Abs(hunterVelS) > 0.4 ? (float)Math.Sin(animTime * 11.5) * 0.06f : (float)Math.Sin(animTime * 2.4) * 0.025f;
        hunterBody.Position = new Vector3(0, bob, 0);
        hunterBody.Scale = new Vector3(facingRight ? 1.0f : -1.0f, 1.0f, 1.0f);

        if (slashFlash > 0.0)
        {
            slashFlash = Math.Max(0.0, slashFlash - dt);
            slashArcMesh.Visible = slashFlash > 0.01;
            if (slashArcMesh.MaterialOverride is StandardMaterial3D sm)
                sm.AlbedoColor = new Color(1.0f, 0.88f, 0.56f, (float)(slashFlash / 0.22) * 0.85f);
        }
        else slashArcMesh.Visible = false;
    }

    private void StepKineticWorld(double dt)
    {
        // 1. Tapestry Verlet cloth (Segment 1)
        if (Math.Abs(hunterS - 47.7) < 2.2 && Math.Abs(hunterVelS) > 0.5)
            tapestryCloth.ApplyWakeImpulse(new Vector2d(hunterS, hunterY + 1.15), new Vector2d(hunterVelS, 0.0), 1.9);
        tapestryCloth.Step(dt, new Vector2d(0.75 + Math.Sin(animTime * 1.4) * 0.45, 0.0));
        tapestryCloth.BuildMesh(tapestryBuf, z: -0.95);
        NextGenMeshBuffer warpedTap = CurveManifoldWarp3d.WarpBuffer(tapestryBuf, curve, baseZOffset: 0.0, allowExtrapolation: true);
        tapestryMesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(warpedTap);

        // 2. Voronoi fracture shards (Segment 1) — transform each local shard mesh by its live rigid-body Position & Angle!
        if (pillarShattered && rubbleShards.Count > 0)
        {
            PolygonFractureSim2d.StepShards(rubbleShards, dt, floorY: 0.12);
            rubbleBuf.Clear();
            var tmp = new NextGenMeshBuffer();
            foreach (FractureShard2d sh in rubbleShards)
            {
                tmp.Clear();
                sh.BuildShardMesh(tmp, depthZ: 0.65, uvScale: 0.55);
                AppendTransformedShard(rubbleBuf, tmp, sh.Position, sh.Angle, zOffset: -0.45);
            }
            NextGenMeshBuffer warpedRubble = CurveManifoldWarp3d.WarpBuffer(rubbleBuf, curve, baseZOffset: 0.0, allowExtrapolation: true);
            rubbleMesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(warpedRubble);
        }

        // 3. Interlocking Clockwork Brass Gears + Counterweight Lift (Segment 2)
        gearDriverAngle += dt * 0.65;
        for (int i = 0; i < clockworkGears.Count; i++)
        {
            var g = clockworkGears[i];
            double ang = i == 0
                ? gearDriverAngle
                : GearMesh2d.ComputeMeshingAngle(gearDriverAngle, clockworkGears[0].Teeth, g.Teeth, g.Phase) * (g.Dir < 0 ? 1.0 : -1.0);
            if (g.Node.GetChildCount() > 0 && g.Node.GetChild(0) is Node3D meshChild)
                meshChild.Rotation = new Vector3(0, 0, (float)ang);
        }
        if (counterweightLift != null)
        {
            double liftY = 1.65 + Math.Sin(gearDriverAngle * 0.9) * 1.15;
            CurveFrame3d f = curve.SampleAtArcLength(74.8);
            counterweightLift.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(liftY, -0.8)));
        }

        // 4. Reactive VerletCage2d Ferns + PR #4268 CageWeights2d Ferns
        foreach (var vf in verletFerns)
        {
            if (Math.Abs(hunterS - vf.LocalS) < 2.4 && Math.Abs(hunterVelS) > 0.4)
                vf.Cage.ApplyWakeImpulse(new Vector2d(hunterS - vf.LocalS, hunterY + 0.9 - vf.BaseY), new Vector2d(hunterVelS, 0.0), 2.3);
            vf.Cage.Step(dt, new Vector2d(0.9 + Math.Sin(animTime * 1.9 + vf.LocalS) * 0.7, 0.0));
            vf.Cage.DeformMesh(vf.Buf, z: 0.0);
            vf.Mesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(vf.Buf);
        }

        foreach (var gf in g3Ferns)
        {
            gf.Cage.BuildDeformedMesh(
                gf.Buf,
                time: animTime,
                windStrength: 0.14,
                hunterLocalX: hunterS - gf.LocalS,
                hunterLocalY: hunterY + 1.0 - gf.BaseY,
                hunterVelX: hunterVelS,
                z: 0.0);
            gf.Mesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(gf.Buf);
        }
    }

    private void UpdateLiveCutaway()
    {
        if (Math.Abs(hunterS - lastCutS) < 0.12 && Math.Abs(hunterY - lastCutY) < 0.12 && cutawayOn == lastCutEnabled)
            return;
        lastCutS = hunterS;
        lastCutY = hunterY;
        lastCutEnabled = cutawayOn;

        NextGenMeshBuffer visShell, caps;
        if (cutawayOn)
        {
            // Open a framed dollhouse cutaway window (showing intact Gothic stone facade, pitched slate roof & BOTH vertical masonry end-caps!)
            double focusS = Math.Clamp(hunterS, 38.0, 52.0);
            LiveCrossSection3d.SliceWithCutawayBox(
                villaShell,
                minX: focusS - 7.6,
                maxX: focusS + 7.6,
                minY: -1.5,
                maxY: 6.25,
                cutZ: -0.65,
                out visShell,
                out caps);
        }
        else
        {
            // Snap the solid rain-streaked Gothic exterior facade completely closed!
            LiveCrossSection3d.SliceWithCutawayBox(villaShell, 0, 0, 0, 0, 10.0, out visShell, out caps);
        }

        NextGenMeshBuffer warpedShell = CurveManifoldWarp3d.WarpBuffer(visShell, curve, baseZOffset: 0.0, allowExtrapolation: true);
        NextGenMeshBuffer warpedCaps = CurveManifoldWarp3d.WarpBuffer(caps, curve, baseZOffset: 0.0, allowExtrapolation: true);
        cutawayShellMesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(warpedShell);
        cutawayCapMesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(warpedCaps);
    }

    private void UpdateVolumetricShadows()
    {
        if (Math.Abs(hunterS - lastVisS) < 0.08 && Math.Abs(hunterY - lastVisY) < 0.08)
            return;
        lastVisS = hunterS;
        lastVisY = hunterY;

        bool inHall = hunterS >= 28.0 && hunterS <= 62.0;
        lanternFrustumMesh.Visible = inHall;
        g3SoftPoolMesh.Visible = inHall;
        if (!inHall) return;

        var light2d = new Vector2d(Math.Clamp(hunterS + (facingRight ? 0.45 : -0.45), 33.2, 56.8), Math.Clamp(hunterY + 1.35, 0.4, 5.8));
        NextGenMeshBuffer frustumLocal = VolumetricShadowFrustum3d.BuildLanternVolumetricFrustum(
            light2d,
            radius: 12.0,
            lightSourceRadius: 0.36,
            occluders: hallOccluders,
            zBack: -5.4,
            zFront: 0.85,
            zLight: -0.25,
            midSlices: 3);
        lanternFrustumMesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(
            CurveManifoldWarp3d.WarpBuffer(frustumLocal, curve, baseZOffset: 0.0, allowExtrapolation: true));

        // PR #4266 SoftVisibility2d exact soft-penumbra light pool inside the hall!
        NextGenMeshBuffer g3SoftLocal = G3ParallaxBridge.BuildSoftVisibilityLightMesh(
            hallSoftVisRoom,
            eye: light2d,
            lightRadius: 0.32,
            maxRange: 10.5,
            zPlane: -1.85);
        g3SoftPoolMesh.Mesh = Vigil25DNextMeshUpload.ToArrayMesh(
            CurveManifoldWarp3d.WarpBuffer(g3SoftLocal, curve, baseZOffset: 0.0, allowExtrapolation: true));
    }

    private void UpdateCameraAndShaders(double dt)
    {
        double targetZLane = inLaneTransition
            ? laneGraph.EvaluateTransition(activePortal, activeLane, laneTransProgress, arcLead: 0.0, yArcLift: 0.55).ZOffset
            : laneGraph.GetLaneZOffset(activeLane);

        double lerpT = 1.0 - Math.Exp(-dt * 6.5);
        camS += (hunterS - camS) * lerpT;
        double targetCamY = camS >= 30.0 && camS < 60.0 ? hunterY + 3.25 : hunterY + 2.55;
        camY += (targetCamY - camY) * lerpT;
        camZLane += (targetZLane - camZLane) * lerpT;

        // Zone-breathing Cinema FOV + velocity-driven micro-yaw (±7.5°)
        float targetFov = cinemaOn
            ? (camS < 30.0 ? 35.0f : camS < 60.0 ? 33.5f : 42.0f)
            : 32.0f;
        float targetYaw = cinemaOn
            ? Mathf.Clamp((float)hunterVelS * 0.95f + (camS > 60.0 ? 5.5f : camS < 30.0 ? -3.0f : 0.0f), -7.8f, 7.8f)
            : 0.0f;

        currentFov = Mathf.Lerp(currentFov, targetFov, (float)(1.0 - Math.Exp(-dt * 4.5)));
        currentYawDeg = Mathf.Lerp(currentYawDeg, targetYaw, (float)(1.0 - Math.Exp(-dt * 5.0)));
        cam.Fov = currentFov;

        float camDist = camS < 30.0 ? 15.8f : camS < 60.0 ? 21.8f : 16.5f;
        CurveFrame3d cf = curve.SampleAtArcLength(camS);
        Vector3 camPos = ToGodot(cf.LocalToWorld(camY + 0.35, camZLane + camDist));
        Vector3 lookTarget = ToGodot(cf.LocalToWorld(camY - 0.15, camZLane - 1.2));
        Vector3 camUp = ToGodot(cf.Up);

        cam.GlobalPosition = camPos;
        cam.LookAt(lookTarget, camUp);
        if (Math.Abs(currentYawDeg) > 0.01f)
            cam.RotateObjectLocal(Vector3.Up, Mathf.DegToRad(currentYawDeg));

        // Real Godot Bokeh Depth-of-Field locked dynamically onto the active depth lane!
        camAttrs.DofBlurFarEnabled = dofOn;
        camAttrs.DofBlurNearEnabled = dofOn;
        camAttrs.DofBlurFarDistance = camDist + 7.5f;
        camAttrs.DofBlurFarTransition = 11.0f;
        camAttrs.DofBlurNearDistance = Math.Max(3.5f, camDist - 6.8f);
        camAttrs.DofBlurNearTransition = 3.2f;

        // Update lantern light & shared world-space uniforms
        CurveFrame3d hf = curve.SampleAtArcLength(hunterS);
        Vector3 lanternWorld = ToGodot(hf.LocalToWorld(hunterY + 1.35, targetZLane + 0.35));
        float flicker = 1.15f + 0.14f * (float)Math.Sin(animTime * 8.3) + 0.07f * (float)Math.Sin(animTime * 19.7);
        lanternLight.GlobalPosition = lanternWorld;
        lanternLight.LightEnergy = flicker * 1.25f;

        // Smooth Escher engraving & storm-lightning decay
        double targetEscher = escherOn ? 1.0 : 0.0;
        escherBlend += (targetEscher - escherBlend) * (1.0 - Math.Exp(-dt * 7.5));
        if (string.IsNullOrEmpty(shotPath) && lightningFlash > 0.0)
            lightningFlash = Math.Max(0.0, lightningFlash - dt * 1.65);

        skyMat.SkyHorizonColor = new Color(0.56f, 0.64f, 0.44f).Lerp(new Color(0.92f, 0.98f, 0.78f), (float)lightningFlash * 0.85f);
        skyMat.SkyTopColor = new Color(0.11f, 0.13f, 0.18f).Lerp(new Color(0.76f, 0.86f, 0.66f), (float)lightningFlash * 0.75f);

        foreach (ShaderMaterial m in lanternMaterials)
        {
            m.SetShaderParameter("lantern_pos", lanternWorld);
            m.SetShaderParameter("lantern_energy", flicker);
        }
        foreach (ShaderMaterial m in escherMaterials)
            m.SetShaderParameter("escher_hatch", (float)escherBlend);
        foreach (ShaderMaterial m in lightningMaterials)
            m.SetShaderParameter("lightning_flash", (float)lightningFlash);

        string segName = hunterS < 30.0 ? "I. CURVED VIADUCT" : hunterS < 60.0 ? "II. LIVE CUTAWAY VILLA" : "III. CLOCKWORK BELFRY";
        string laneName = activeLane == 0 ? "FRONT LANE (Z=0m)" : "BG NAVE (Z=-4.2m)";
        hud.SetTelemetry(segName, laneName, useStaff ? "IRON STAFF" : "LANTERN SABRE", currentFov, currentYawDeg, cinemaOn, cutawayOn, dofOn, escherOn);
    }

    private void UpdateRain(double dt)
    {
        for (int i = 0; i < rainDrops.Count; i++)
        {
            var r = rainDrops[i];
            double y = (r.BaseY - (animTime * 9.5 + r.Phase) % 9.5 + 9.5) % 9.5;
            CurveFrame3d f = curve.SampleAtArcLength(r.S);
            Basis b = FrameBasis(f) * Basis.FromEuler(new Vector3(0, 0, Mathf.DegToRad(-12.0f)));
            r.Mesh.GlobalTransform = new Transform3D(b, ToGodot(f.LocalToWorld(y, r.ZOff)));
        }
    }

    private void PlaceIslandOnCurve(G3ParallaxBridge.OrganicIslandBuild island, double centerS, double baseY, double zOff, Texture2D cobbleTex, Texture2D cragTex, float fog, string name)
    {
        NextGenMeshBuffer core = ShiftBuffer(island.CoreAndSkirt, centerS, baseY, 0.0);
        NextGenMeshBuffer grad = ShiftBuffer(island.GradientFill, centerS, baseY, 0.03);
        NextGenMeshBuffer top = ShiftBuffer(island.TopTrimRibbon, centerS, baseY, 0.08);
        NextGenMeshBuffer side = ShiftBuffer(island.SideTrimRibbon, centerS, baseY, 0.06);
        NextGenMeshBuffer bot = ShiftBuffer(island.BottomTrimRibbon, centerS, baseY, 0.05);

        AddWarpedReliefMesh(CurveManifoldWarp3d.WarpBuffer(core, curve, zOff, allowExtrapolation: true), cragTex, new Color(0.28f, 0.27f, 0.38f), new Color(0.32f, 0.42f, 0.32f), new Vector2(0.4f, 0.4f), fog, $"{name}_Skirt");
        AddWarpedReliefMesh(CurveManifoldWarp3d.WarpBuffer(grad, curve, zOff, allowExtrapolation: true), cragTex, new Color(0.36f, 0.34f, 0.46f), new Color(0.38f, 0.50f, 0.36f), new Vector2(0.4f, 0.4f), fog, $"{name}_Gradient");
        AddWarpedReliefMesh(CurveManifoldWarp3d.WarpBuffer(top, curve, zOff, allowExtrapolation: true), cobbleTex, new Color(0.48f, 0.58f, 0.40f), new Color(0.56f, 0.66f, 0.42f), new Vector2(0.45f, 0.45f), fog, $"{name}_TopMoss");
        AddWarpedReliefMesh(CurveManifoldWarp3d.WarpBuffer(side, curve, zOff, allowExtrapolation: true), cobbleTex, new Color(0.44f, 0.42f, 0.52f), new Color(0.40f, 0.46f, 0.38f), new Vector2(0.45f, 0.45f), fog, $"{name}_SideCliff");
        AddWarpedReliefMesh(CurveManifoldWarp3d.WarpBuffer(bot, curve, zOff, allowExtrapolation: true), cragTex, new Color(0.26f, 0.24f, 0.34f), new Color(0.28f, 0.32f, 0.26f), new Vector2(0.45f, 0.45f), fog, $"{name}_BottomRoots");
    }

    private MeshInstance3D PlaceLocalReliefOnCurve(NextGenMeshBuffer localRelief, double centerS, double baseY, double zOff, Texture2D tex, Color baseTint, float fog, string name)
    {
        NextGenMeshBuffer shifted = ShiftBuffer(localRelief, centerS, baseY, 0.0);
        NextGenMeshBuffer warped = CurveManifoldWarp3d.WarpBuffer(shifted, curve, zOff, allowExtrapolation: true);
        return AddWarpedReliefMesh(warped, tex, baseTint, new Color(0.38f, 0.50f, 0.34f), new Vector2(1.4f, 1.4f), fog, name);
    }

    private MeshInstance3D AddWarpedReliefMesh(NextGenMeshBuffer buf, Texture2D tex, Color baseTint, Color mossTint, Vector2 uvTile, float fogAmount, string name)
    {
        ShaderMaterial mat = MakeReliefMat(tex, baseTint, mossTint, uvTile, fogAmount);
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = Vigil25DNextMeshUpload.ToArrayMesh(buf),
            MaterialOverride = mat
        };
        worldRoot.AddChild(mi);
        return mi;
    }

    private ShaderMaterial MakeReliefMat(Texture2D tex, Color baseTint, Color mossTint, Vector2 uvTile, float fogAmount)
    {
        var mat = new ShaderMaterial { Shader = reliefShader };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("meters_per_tile", uvTile);
        mat.SetShaderParameter("base_tint", baseTint);
        mat.SetShaderParameter("moss_tint", mossTint);
        mat.SetShaderParameter("fog_amount", fogAmount);
        lanternMaterials.Add(mat);
        escherMaterials.Add(mat);
        lightningMaterials.Add(mat);
        return mat;
    }

    private MeshInstance3D AddCurvedCard(string texPath, double s, double y, double zOff, float width, float height, float fog, float soften, float lanternReceive, float rimGlow = 0.25f, Color? tint = null, float edgeFadeX = 0.0f, float bottomFadeY = 0.0f, float escherWeight = 1.0f)
    {
        Texture2D tex = LoadTex(texPath);
        var mat = new ShaderMaterial { Shader = nextCardShader };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("fog_amount", fog);
        mat.SetShaderParameter("painterly_soften", soften);
        mat.SetShaderParameter("lantern_receive", lanternReceive);
        mat.SetShaderParameter("rim_glow", rimGlow);
        mat.SetShaderParameter("edge_fade_x", edgeFadeX);
        mat.SetShaderParameter("bottom_fade_y", bottomFadeY);
        mat.SetShaderParameter("escher_weight", escherWeight);
        if (tint.HasValue) mat.SetShaderParameter("tint", tint.Value);
        lanternMaterials.Add(mat);
        escherMaterials.Add(mat);
        lightningMaterials.Add(mat);

        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        var mi = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(width, height) },
            MaterialOverride = mat
        };
        mi.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(y, zOff)));
        worldRoot.AddChild(mi);
        return mi;
    }

    private void AddG3BoundFern(double s, double y, double zOff, double width, double height, CageWeightMethod method, Texture2D tex)
    {
        G3ParallaxBridge.BoundFloraCage fern = G3ParallaxBridge.CreateBoundGothicFern(width, height, method);
        var mat = new ShaderMaterial { Shader = nextCardShader };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("tint", new Color(0.42f, 0.62f, 0.38f));
        mat.SetShaderParameter("rim_glow", 0.32f);
        mat.SetShaderParameter("lantern_receive", 0.48f);
        lanternMaterials.Add(mat);
        escherMaterials.Add(mat);
        lightningMaterials.Add(mat);

        CurveFrame3d f = curve.SampleAtArcLength(s);
        var mi = new MeshInstance3D { Name = $"G3CageFern_{method}_{s:F0}", MaterialOverride = mat };
        mi.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(y, zOff)));
        dynamicRoot.AddChild(mi);
        g3Ferns.Add((fern, mi, s, y, zOff, new NextGenMeshBuffer()));
    }

    private void AddVerletFern(double s, double y, double zOff, double width, double height, Texture2D tex)
    {
        double hw = width * 0.5;
        var restCage = new[]
        {
            new Vector2d(-hw * 0.55, 0.0), new Vector2d(+hw * 0.55, 0.0),
            new Vector2d(+hw, height * 0.5), new Vector2d(+hw * 0.75, height),
            new Vector2d(-hw * 0.75, height), new Vector2d(-hw, height * 0.5)
        };
        var pinned = new[] { true, true, false, false, false, false };
        var cage = new VerletCage2d(restCage, pinned);

        // Bind a subdivided quad grid cleanly inside the Verlet cage
        var src = new NextGenMeshBuffer();
        const int segY = 6;
        for (int r = 0; r <= segY; r++)
        {
            double t = r / (double)segY;
            double span = hw * (0.35 + 0.55 * Math.Sin(t * Math.PI * 0.85));
            src.AddVertex(new Vector3d(-span, t * height, 0), Vector3d.AxisZ, new Vector2d(0, 1 - t), new Vector4f((float)t, 0.7f, (float)t, 1));
            src.AddVertex(new Vector3d(+span, t * height, 0), Vector3d.AxisZ, new Vector2d(1, 1 - t), new Vector4f((float)t, 0.7f, (float)t, 1));
        }
        for (int r = 0; r < segY; r++)
        {
            int b = r * 2;
            src.AddQuad(b, b + 1, b + 3, b + 2);
        }
        cage.BindMesh(src);

        var mat = new ShaderMaterial { Shader = nextCardShader };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("tint", new Color(0.40f, 0.58f, 0.36f));
        mat.SetShaderParameter("rim_glow", 0.30f);
        mat.SetShaderParameter("lantern_receive", 0.48f);
        lanternMaterials.Add(mat);
        escherMaterials.Add(mat);
        lightningMaterials.Add(mat);

        CurveFrame3d f = curve.SampleAtArcLength(s);
        var mi = new MeshInstance3D { Name = $"VerletCageFern_{s:F0}", MaterialOverride = mat };
        mi.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(y, zOff)));
        dynamicRoot.AddChild(mi);
        verletFerns.Add((cage, mi, s, y, zOff, new NextGenMeshBuffer()));
    }

    private NextGenMeshBuffer BuildCurvedRibbonSurface(double s0, double s1, double y, double z0, double z1, int segs)
    {
        var buf = new NextGenMeshBuffer();
        for (int i = 0; i <= segs; i++)
        {
            double t = i / (double)segs;
            double s = s0 + (s1 - s0) * t;
            CurveFrame3d f = curve.SampleAtArcLength(s);
            Vector3d up = f.Up;
            float fade = (float)(Math.Sin(t * Math.PI));
            buf.AddVertex(f.LocalToWorld(y, z0), up, new Vector2d(s * 0.25, 0.0), new Vector4f(0, 1, 0, fade));
            buf.AddVertex(f.LocalToWorld(y, z1), up, new Vector2d(s * 0.25, 1.0), new Vector4f(0, 1, 0, fade));
        }
        for (int i = 0; i < segs; i++)
        {
            int b = i * 2;
            buf.AddQuad(b, b + 1, b + 3, b + 2);
        }
        return buf;
    }

    private static NextGenMeshBuffer ShiftBuffer(NextGenMeshBuffer src, double dx, double dy, double dz)
    {
        var dst = new NextGenMeshBuffer();
        for (int i = 0; i < src.VertexCount; i++)
        {
            Vector3d p = src.Positions[i];
            dst.AddVertex(new Vector3d(p.x + dx, p.y + dy, p.z + dz), src.Normals[i], src.Uvs[i], src.Colors[i]);
        }
        for (int i = 0; i + 2 < src.Indices.Count; i += 3)
            dst.AddTriangle(src.Indices[i], src.Indices[i + 1], src.Indices[i + 2]);
        return dst;
    }

    private static void AppendTransformedShard(NextGenMeshBuffer dst, NextGenMeshBuffer src, Vector2d pos, double angle, double zOffset)
    {
        double c = Math.Cos(angle);
        double s = Math.Sin(angle);
        int baseIdx = dst.VertexCount;
        for (int i = 0; i < src.VertexCount; i++)
        {
            Vector3d p = src.Positions[i];
            Vector3d n = src.Normals[i];
            double rx = p.x * c - p.y * s + pos.x;
            double ry = p.x * s + p.y * c + pos.y;
            double nx = n.x * c - n.y * s;
            double ny = n.x * s + n.y * c;
            dst.AddVertex(new Vector3d(rx, ry, p.z + zOffset), new Vector3d(nx, ny, n.z), src.Uvs[i], src.Colors[i]);
        }
        for (int i = 0; i + 2 < src.Indices.Count; i += 3)
            dst.AddTriangle(baseIdx + src.Indices[i], baseIdx + src.Indices[i + 1], baseIdx + src.Indices[i + 2]);
    }

    private static Vector3 ToGodot(Vector3d v) => new((float)v.x, (float)v.y, (float)v.z);

    private static Basis FrameBasis(CurveFrame3d f) => new(ToGodot(f.Tangent), ToGodot(f.Up), ToGodot(f.Side));

    private void RunSmokeAndQuit()
    {
        var sb = new StringBuilder();
        sb.AppendLine(FormattableString.Invariant($"curve_len={curve.TotalLength:F2}"));
        sb.AppendLine($"villa_blocks={villaShell.BlockCount}");
        sb.AppendLine($"gears={clockworkGears.Count}");
        sb.AppendLine($"g3_ferns={g3Ferns.Count}");
        sb.AppendLine($"verlet_ferns={verletFerns.Count}");

        for (int seg = 0; seg < 3; seg++)
        {
            JumpToSegment(seg, silent: true);
            if (seg == 1)
                PerformSabreSlash(forceAllInSegment1: true);
            for (int t = 0; t < 10; t++)
            {
                StepHunter(1.0 / 60.0);
                StepKineticWorld(1.0 / 60.0);
                UpdateLiveCutaway();
                UpdateVolumetricShadows();
                UpdateCameraAndShaders(1.0 / 60.0);
            }
            sb.AppendLine(FormattableString.Invariant($"seg{seg}_ok=true s={hunterS:F2} fov={currentFov:F1} cut_tris={cutawayShellMesh.Mesh?.GetSurfaceCount() ?? 0} caps={cutawayCapMesh.Mesh?.GetSurfaceCount() ?? 0}"));
        }

        sb.AppendLine($"tapestry_slashed={tapestrySlashed}");
        sb.AppendLine($"pillar_shattered={pillarShattered} shards={rubbleShards.Count}");
        sb.AppendLine($"window_shattered={stainedWindowShattered}");
        sb.AppendLine("smoke=PASS");

        string? dir = Path.GetDirectoryName(smokePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(smokePath!, sb.ToString());
        GetTree().Quit(0);
    }

    private void CaptureScreenshotAndQuit()
    {
        shotSaved = true;
        Image img = GetViewport().GetTexture().GetImage();
        string? dir = Path.GetDirectoryName(shotPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        img.SavePng(shotPath!);
        if (!quitQueued)
        {
            quitQueued = true;
            GetTree().Quit(0);
        }
    }
}
