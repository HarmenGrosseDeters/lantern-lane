using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Godot;

namespace LanternLane.Vigil.Godot.VigilRooftop;

/// <summary>
/// Concept-Faithful Vertical Target Scene (<c>--vigil-rooftop</c>, launcher <c>VigilRooftop.bat</c>):
/// directly recreates <c>concept_rooftop_witch.jpg</c> using 100% <c>geometry3Sharp</c> sculpted low-poly
/// faceted assets (<c>DualContouring (ExactHermite)</c> bat-winged gargoyles, rippling tattered witch cape,
/// gnarled broomstick, weathered chiseled stone coping; <c>ConstrainedDelaunayMesh2</c> + <c>CatmullRomCurve2</c>
/// Gothic lancet balustrades, quatrefoil house tracery, roof dormers, and wrought-iron canopy), velvety dusky
/// lavender-plum stonework, painterly storm-cloud sulfur sky with moonbeam shafts, organic silvery-pewter wet
/// flagstones, and Windows Vulkan Forward+ SSR / SSIL / SSAO / Volumetric Fog.
///
/// Press <c>[V]</c> anytime to glide between <b>Concept 3/4 Camera</b> and <b>Playable 2.5D Side View</b>.
/// CLI: <c>--vigil-rooftop [--cam=concept|side|gargoyle] [--pos=0.0] [--shot=file.png] [--at=N] [--smoke=file.txt] [--quiet]</c>
/// </summary>
public sealed partial class VigilRooftopScene : Node3D
{
    private enum CamMode { Concept34 = 0, Side25D = 1, GargoyleCloseup = 2 }

    private const float BridgeMinX = -6.2f;
    private const float BridgeMaxX = 14.2f;
    private const float MoveSpeed = 5.4f;
    private const float DashSpeed = 11.8f;
    private const float JumpVel = 8.4f;
    private const float Gravity = -23.0f;

    private Camera3D camera = null!;
    private DirectionalLight3D moonLight = null!;
    private RooftopCharacters.HunterRig hunter = null!;
    private RooftopCharacters.WitchRig witch = null!;
    private readonly List<(MeshInstance3D Mesh, Vector3 BasePos, float Speed, float Phase)> rainStreaks = new();
    private PanelContainer hudBadge = null!, hudControls = null!;
    private Label hudBadgeLabel = null!;

    private CamMode camMode = CamMode.Concept34;
    private float hunterX = 0.0f, hunterY = 0.0f, hunterZ = 0.24f;
    private float velX = 0.0f, velY = 0.0f;
    private float camFocusX = 0.0f, camBlend = 0.0f;
    private bool facingRight = true;
    private float dashLeft = 0.0f, slashTimer = 0.0f, walkCycle = 0.0f;
    private bool lanternBoost = false, hudVisible = true;
    private double animTime = 0.0;

    private string? shotPath, smokePath;
    private int shotAt = 18, frameSteps = 0;
    private bool quiet, shotSaved, quitQueued;

    public override void _Ready()
    {
        ParseArgs();
        camBlend = camMode == CamMode.Side25D ? 1.0f : 0.0f;
        camFocusX = hunterX;

        // Warm up all 5 parallel g3.DualContouring (ExactHermite) low-poly hero sculptures once!
        RooftopSculptKit.EnsureHeroSculptsBuilt();

        bool isForwardPlus = RenderingServer.GetCurrentRenderingMethod() != "gl_compatibility";

        Shader facetedShader = GD.Load<Shader>("res://VigilRooftop/Shaders/faceted_diorama.gdshader");
        Shader flagstoneShader = GD.Load<Shader>("res://VigilRooftop/Shaders/wet_flagstones.gdshader");
        Shader skyShader = GD.Load<Shader>("res://VigilRooftop/Shaders/sulfur_sky.gdshader");
        Shader sparkShader = GD.Load<Shader>("res://VigilRooftop/Shaders/soft_spark.gdshader");
        Shader godrayShader = GD.Load<Shader>("res://VigilRooftop/Shaders/godray_shaft.gdshader");
        Shader rainShader = GD.Load<Shader>("res://VigilRooftop/Shaders/soft_rain.gdshader");
        Shader mistShader = GD.Load<Shader>("res://Villa/Forecourt/fogbank.gdshader");

        BuildEnvironmentAndLights(skyShader, isForwardPlus);
        BuildRooftopWorld(facetedShader, flagstoneShader, mistShader, godrayShader);
        BuildCharacters(facetedShader, sparkShader);
        BuildRainStreaks(rainShader);
        BuildMinimalHud();

        UpdateScene(1.0 / 60.0);

        if (!string.IsNullOrEmpty(smokePath))
            RunSmokeAndQuit();
    }

    private void BuildEnvironmentAndLights(Shader skyShader, bool isForwardPlus)
    {
        var skyMat = new ShaderMaterial { Shader = skyShader };
        skyMat.SetShaderParameter("moon_dir", new Vector3(0.68f, 0.26f, -0.68f).Normalized());
        skyMat.SetShaderParameter("core_color", new Color(0.96f, 0.97f, 0.66f));
        skyMat.SetShaderParameter("mid_glow_color", new Color(0.56f, 0.61f, 0.42f));
        skyMat.SetShaderParameter("outer_sky_color", new Color(0.18f, 0.22f, 0.19f));
        skyMat.SetShaderParameter("zenith_color", new Color(0.11f, 0.14f, 0.13f));
        skyMat.SetShaderParameter("ground_mist_color", new Color(0.24f, 0.27f, 0.22f));

        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            // Smoky cool slate ambient with ONLY a subtle plum undertone (no electric indigo!)
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.36f, 0.36f, 0.42f),
            AmbientLightEnergy = 0.46f,
            TonemapMode = global::Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.04f,
            GlowEnabled = true,
            GlowIntensity = 0.40f,
            GlowBloom = 0.16f,
            GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Softlight,
            // Atmospheric depth fog keeps mid-ground Gothic silhouettes crisp while letting dark storm clouds frame the sky!
            FogEnabled = true,
            FogMode = global::Godot.Environment.FogModeEnum.Depth,
            FogLightColor = new Color(0.52f, 0.57f, 0.42f),
            FogLightEnergy = 0.84f,
            FogDensity = 0.80f,
            FogDepthBegin = 13.5f,
            FogDepthEnd = 58.0f,
            FogDepthCurve = 1.30f,
            FogSkyAffect = 0.10f
        };
        if (isForwardPlus)
        {
            env.SsrEnabled = true;
            env.SsrMaxSteps = 64;
            env.SsrFadeIn = 0.12f;
            env.SsrFadeOut = 1.8f;
            env.SsrDepthTolerance = 0.22f;

            env.SsilEnabled = true;
            env.SsilRadius = 4.2f;
            env.SsilIntensity = 0.68f;
            env.SsilSharpness = 0.90f;

            env.SsaoEnabled = true;
            env.SsaoIntensity = 1.20f;
            env.SsaoRadius = 0.95f;

            env.VolumetricFogEnabled = true;
            env.VolumetricFogDensity = 0.011f;
            env.VolumetricFogAlbedo = new Color(0.60f, 0.66f, 0.46f);
            env.VolumetricFogEmission = new Color(0.08f, 0.10f, 0.06f);
            env.VolumetricFogEmissionEnergy = 0.26f;
            env.VolumetricFogLength = 54.0f;
        }
        AddChild(new WorldEnvironment { Environment = env });

        var camAttrs = new CameraAttributesPractical
        {
            DofBlurFarEnabled = isForwardPlus,
            DofBlurFarDistance = 28.0f,
            DofBlurFarTransition = 16.0f,
            DofBlurAmount = 0.05f
        };
        camera = new Camera3D
        {
            Name = "RooftopCamera",
            Fov = 44.0f,
            Near = 0.15f,
            Far = 145.0f,
            Current = true,
            Attributes = isForwardPlus ? camAttrs : null
        };
        AddChild(camera);

        // Soft Back-Top Moonlight casting crisp diagonal Gothic balustrade & canopy shadows across the wet stones!
        moonLight = new DirectionalLight3D
        {
            Name = "SulfurMoonDirectional",
            LightColor = new Color(0.84f, 0.88f, 0.72f),
            LightEnergy = 0.80f,
            ShadowEnabled = true,
            ShadowBias = 0.04f,
            ShadowNormalBias = 0.95f,
            ShadowOpacity = 0.76f,
            DirectionalShadowMaxDistance = 58.0f,
            DirectionalShadowBlendSplits = true
        };
        moonLight.LookAtFromPosition(new Vector3(16.0f, 18.0f, -18.0f), new Vector3(2.0f, 0.0f, 0.0f), Vector3.Up);
        AddChild(moonLight);

        // Neutral cool smoky-slate front-left sky bounce (sculptural near house & balustrade WITHOUT neon indigo!)
        var fillLight = new DirectionalLight3D
        {
            Name = "PlumSkyBounce",
            LightColor = new Color(0.62f, 0.62f, 0.72f),
            LightEnergy = 0.64f,
            ShadowEnabled = false
        };
        fillLight.LookAtFromPosition(new Vector3(-12.0f, 12.0f, 18.0f), new Vector3(3.0f, 1.0f, 0.0f), Vector3.Up);
        AddChild(fillLight);
    }

    private void BuildRooftopWorld(Shader facetedShader, Shader flagstoneShader, Shader mistShader, Shader godrayShader)
    {
        var world = new Node3D { Name = "RooftopDioramaWorld" };
        AddChild(world);

        ShaderMaterial stoneMat = MakeFacetedMat(facetedShader, roughness: 0.86f, metallic: 0.02f, specular: 0.28f, patternMode: 0.0f, edgeHL: 0.10f, skyBounce: 0.09f);
        ShaderMaterial gargoyleMat = MakeFacetedMat(facetedShader, roughness: 0.80f, metallic: 0.03f, specular: 0.34f, patternMode: 0.0f, edgeHL: 0.13f, skyBounce: 0.11f, rim: 0.24f);
        ShaderMaterial ashlarWallMat = MakeFacetedMat(facetedShader, roughness: 0.88f, metallic: 0.02f, specular: 0.22f, patternMode: 1.0f, edgeHL: 0.07f, skyBounce: 0.08f);
        ShaderMaterial slateRoofMat = MakeFacetedMat(facetedShader, roughness: 0.72f, metallic: 0.03f, specular: 0.34f, patternMode: 2.0f, edgeHL: 0.08f, skyBounce: 0.08f);
        ShaderMaterial ironMat = MakeFacetedMat(facetedShader, roughness: 0.42f, metallic: 0.68f, specular: 0.66f, patternMode: 0.0f, edgeHL: 0.14f, skyBounce: 0.08f);
        ShaderMaterial brassMat = MakeFacetedMat(facetedShader, roughness: 0.34f, metallic: 0.80f, specular: 0.82f, patternMode: 0.0f, edgeHL: 0.16f, skyBounce: 0.06f);
        ShaderMaterial distantMat = MakeFacetedMat(facetedShader, roughness: 0.94f, metallic: 0.0f, specular: 0.10f, patternMode: 1.0f, edgeHL: 0.03f, skyBounce: 0.05f);
        ShaderMaterial distantRoofMat = MakeFacetedMat(facetedShader, roughness: 0.86f, metallic: 0.0f, specular: 0.14f, patternMode: 2.0f, edgeHL: 0.03f, skyBounce: 0.06f);

        // 1. HERO WET FLAGSTONE BRIDGE DECK (dark matte charcoal-slate stones + crisp silvery-pewter puddles!)
        var floorMat = new ShaderMaterial { Shader = flagstoneShader };
        floorMat.SetShaderParameter("stone_dark", new Color(0.072f, 0.070f, 0.095f));
        floorMat.SetShaderParameter("stone_mid", new Color(0.138f, 0.134f, 0.168f));
        floorMat.SetShaderParameter("grout_color", new Color(0.028f, 0.026f, 0.040f));
        floorMat.SetShaderParameter("sky_refl_color", new Color(0.72f, 0.76f, 0.78f));
        floorMat.SetShaderParameter("sky_core_color", new Color(0.92f, 0.94f, 0.80f));
        floorMat.SetShaderParameter("tile_scale", new Vector2(1.02f, 1.58f));
        floorMat.SetShaderParameter("puddle_amount", 0.54f);

        world.AddChild(new MeshInstance3D
        {
            Name = "WetFlagstoneBridgeDeck",
            Mesh = new BoxMesh { Size = new Vector3(26.0f, 0.16f, 4.72f) },
            MaterialOverride = floorMat,
            Position = new Vector3(4.0f, -0.08f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        // Sculpted Bridge Masonry Substructure (chamfered cornice, corbels & stone piers)
        var deckSubMb = new RooftopGeometryKit.FlatMeshBuilder(100);
        deckSubMb.AddChamferBlock(new Vector3(4.0f, -0.45f, 0.0f), new Vector3(26.2f, 0.62f, 5.06f), 0.07f, RooftopGeometryKit.PlumStoneMid);
        deckSubMb.AddBox(new Vector3(4.0f, -2.10f, 0.0f), new Vector3(25.8f, 2.75f, 4.60f), RooftopGeometryKit.PlumStoneDark);
        for (float cx = -7.5f; cx <= 15.5f; cx += 1.45f)
        {
            foreach (float cz in new[] { -2.52f, +2.52f })
                deckSubMb.AddChamferBlock(new Vector3(cx, -0.92f, cz), new Vector3(0.30f, 0.46f, 0.26f), 0.03f, RooftopGeometryKit.PlumStoneLight);
        }
        for (float px = -6.0f; px <= 14.5f; px += 6.6f)
            deckSubMb.AddBox(new Vector3(px, -6.0f, 0.0f), new Vector3(1.55f, 8.8f, 5.15f), RooftopGeometryKit.PlumStoneDark);
        world.AddChild(new MeshInstance3D { Name = "BridgeSubstructure", Mesh = deckSubMb.ToArrayMesh(), MaterialOverride = ashlarWallMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });

        // 2. GOTHIC LANCET-ARCH BALUSTRADES (2-step molded arch reveals + DualContouring ExactHermite weathered stone coping!)
        ArrayMesh farBayIntact = RooftopGeometryKit.BuildBalustradeBayMesh(span: 3.15f, height: 0.98f, thickness: 0.28f, brokenRight: false, includeFlatCoping: false, seed: 101);
        ArrayMesh farBayBroken = RooftopGeometryKit.BuildBalustradeBayMesh(span: 3.15f, height: 0.98f, thickness: 0.28f, brokenRight: true, includeFlatCoping: false, seed: 102);
        ArrayMesh nearBayIntact = RooftopGeometryKit.BuildBalustradeBayMesh(span: 3.15f, height: 0.84f, thickness: 0.28f, brokenRight: false, includeFlatCoping: false, seed: 103);
        ArrayMesh weatheredCoping = RooftopSculptKit.GetWeatheredCopingRailMesh();
        ArrayMesh farPierMesh = RooftopGeometryKit.BuildBalustradePierMesh(width: 0.60f, height: 1.14f, seed: 202);
        ArrayMesh nearPierMesh = RooftopGeometryKit.BuildBalustradePierMesh(width: 0.60f, height: 1.00f, seed: 203);

        float[] bayCenters = { -6.6f, -3.1f, 0.4f, 3.9f, 7.4f, 10.9f, 14.4f };
        for (int i = 0; i < bayCenters.Length; i++)
        {
            float bx = bayCenters[i];
            bool broken = (i == 3);
            world.AddChild(new MeshInstance3D
            {
                Name = $"FarBalustrade_{i}",
                Mesh = broken ? farBayBroken : farBayIntact,
                MaterialOverride = stoneMat,
                Position = new Vector3(bx, 0.0f, -2.36f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
            if (!broken)
            {
                world.AddChild(new MeshInstance3D
                {
                    Name = $"FarCopingDC_{i}",
                    Mesh = weatheredCoping,
                    MaterialOverride = stoneMat,
                    Position = new Vector3(bx, 0.98f, -2.36f),
                    Rotation = new Vector3(0, (i % 2 == 0) ? 0.0f : MathF.PI, 0),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.On
                });
            }

            world.AddChild(new MeshInstance3D
            {
                Name = $"NearBalustrade_{i}",
                Mesh = nearBayIntact,
                MaterialOverride = stoneMat,
                Position = new Vector3(bx, 0.0f, +2.36f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
            world.AddChild(new MeshInstance3D
            {
                Name = $"NearCopingDC_{i}",
                Mesh = weatheredCoping,
                MaterialOverride = stoneMat,
                Position = new Vector3(bx, 0.84f, +2.36f),
                Rotation = new Vector3(0, (i % 2 == 1) ? 0.0f : MathF.PI, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
        }
        for (int i = 0; i <= bayCenters.Length; i++)
        {
            float px = -8.35f + i * 3.50f;
            world.AddChild(new MeshInstance3D { Name = $"FarPier_{i}", Mesh = farPierMesh, MaterialOverride = stoneMat, Position = new Vector3(px, 0.0f, -2.36f), CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
            world.AddChild(new MeshInstance3D { Name = $"NearPier_{i}", Mesh = nearPierMesh, MaterialOverride = stoneMat, Position = new Vector3(px, 0.0f, +2.36f), CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        }

        // 3. TWO SCULPTED g3.DualContouring (ExactHermite) CROUCHED BAT-WINGED STONE GARGOYLES!
        ArrayMesh gargoyleMesh = RooftopGeometryKit.BuildGargoyleMesh(303);
        world.AddChild(new MeshInstance3D
        {
            Name = "GargoyleFarDC",
            Mesh = gargoyleMesh,
            MaterialOverride = gargoyleMat,
            Position = new Vector3(2.15f, 1.32f, -2.36f),
            Rotation = new Vector3(0, Mathf.DegToRad(26.0f), 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });
        world.AddChild(new MeshInstance3D
        {
            Name = "GargoyleNearDC",
            Mesh = gargoyleMesh,
            MaterialOverride = gargoyleMat,
            Position = new Vector3(5.65f, 1.18f, +2.36f),
            Rotation = new Vector3(0, Mathf.DegToRad(-146.0f), 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        // 3b. CARVED GOTHIC STONE CANOPY ENTRANCE PINNACLES on the far parapet piers (keeps 2.5D Side View foreground clean!)
        ArrayMesh pinnacleMesh = RooftopGeometryKit.BuildGothicPinnacleMesh(baseW: 0.46f, spireH: 1.80f, seed: 255);
        world.AddChild(new MeshInstance3D
        {
            Name = "CanopyPinnacleFarEntrance",
            Mesh = pinnacleMesh,
            MaterialOverride = stoneMat,
            Position = new Vector3(5.65f, 1.33f, -2.36f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });
        world.AddChild(new MeshInstance3D
        {
            Name = "CanopyPinnacleFarMid",
            Mesh = pinnacleMesh,
            MaterialOverride = stoneMat,
            Position = new Vector3(12.65f, 1.33f, -2.36f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        // 4. TUCKED-IN BURNISHED ANTIQUE BRONZE STEAM PIPES
        world.AddChild(new MeshInstance3D
        {
            Name = "BrassSteamPipes",
            Mesh = RooftopGeometryKit.BuildBrassPipesMesh(707),
            MaterialOverride = brassMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        // 5. REFINED CURVED WROUGHT-IRON CONSERVATORY CANOPY (CatmullRomCurve2 ribs + Gothic side arches + broken stubs!)
        world.AddChild(new MeshInstance3D
        {
            Name = "IronConservatoryCanopy",
            Mesh = RooftopGeometryKit.BuildConservatoryCanopyMesh(length: 10.6f, halfWidth: 2.38f, wallH: 2.02f, crownH: 3.58f, seed: 404),
            MaterialOverride = ironMat,
            Position = new Vector3(5.65f, 0.0f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        // 6. PROPORTIONATE VICTORIAN GOTHIC SKYLINE (Gothic CDT quatrefoil windows + pitched roof dormers!)
        BuildVictorianSkyline(world, ashlarWallMat, slateRoofMat, distantMat, distantRoofMat);

        // 7. SOFT BILLOWING VALLEY MIST + SLANTED VOLUMETRIC MOONBEAM SHAFTS!
        BuildValleyMistLayers(world, mistShader);
        BuildMoonbeamShafts(world, godrayShader);
    }

    private void BuildVictorianSkyline(Node3D parent, Material nearWall, Material nearRoof, Material farWall, Material farRoof)
    {
        void AddHouse(string name, Vector3 pos, float yawDeg, float w, float d, float wallH, float roofH,
            bool timber, bool spire, bool cresting, bool dormers, bool tracery, int seed, Material wMat, Material rMat, bool shadow)
        {
            var (walls, roof) = RooftopGeometryKit.BuildVictorianHouseMeshes(w, d, wallH, roofH, timber, spire, cresting, dormers, tracery, seed);
            var g = new Node3D { Name = name, Position = pos, Rotation = new Vector3(0, Mathf.DegToRad(yawDeg), 0) };
            g.AddChild(new MeshInstance3D { Mesh = walls, MaterialOverride = wMat, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off });
            g.AddChild(new MeshInstance3D { Mesh = roof, MaterialOverride = rMat, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off });
            parent.AddChild(g);
        }

        // Tier 1: Flanking Near Victorian Townhouses with true CDT quatrefoil Gothic windows & roof dormers!
        AddHouse("NearHouse_Left", new Vector3(-5.2f, -5.7f, -7.9f), 24.0f, 5.2f, 5.4f, 6.2f, 3.5f, true, false, true, true, true, 501, nearWall, nearRoof, true);
        AddHouse("NearHouse_MidLeft", new Vector3(1.6f, -6.8f, -9.8f), -10.0f, 4.8f, 4.8f, 6.0f, 3.2f, true, false, true, true, true, 502, nearWall, nearRoof, true);
        // Bottom-right lower roof peeks BELOW the near parapet (never blocks Side 2.5D camera!)
        AddHouse("NearHouse_LowerRight", new Vector3(8.6f, -9.2f, +6.2f), -18.0f, 5.6f, 5.2f, 5.2f, 3.3f, true, false, true, false, true, 503, nearWall, nearRoof, false);
        AddHouse("NearHouse_BackRight", new Vector3(14.2f, -6.2f, -8.4f), -20.0f, 5.6f, 5.4f, 6.6f, 3.8f, true, true, true, true, true, 504, nearWall, nearRoof, true);
        AddHouse("NearHouse_FarLeft", new Vector3(-10.4f, -6.0f, -8.8f), 8.0f, 5.4f, 5.2f, 6.2f, 3.6f, true, true, true, true, true, 505, nearWall, nearRoof, true);

        // Tier 2: Mid-Distance Clustered Victorian Townhouses with dormers (open glowing moonlit sky canyon behind Witch!)
        AddHouse("MidHouse_0", new Vector3(-8.5f, -7.2f, -16.2f), 10.0f, 6.4f, 5.8f, 8.2f, 4.1f, true, true, true, true, false, 511, farWall, farRoof, false);
        AddHouse("MidHouse_1", new Vector3(-2.4f, -7.8f, -18.2f), -8.0f, 5.8f, 5.6f, 7.2f, 3.8f, true, false, true, true, false, 512, farWall, farRoof, false);
        AddHouse("MidHouse_2", new Vector3(5.6f, -10.4f, -20.0f), 6.0f, 5.2f, 5.0f, 5.6f, 3.1f, true, false, true, true, false, 513, farWall, farRoof, false);
        AddHouse("MidHouse_3", new Vector3(14.2f, -9.0f, -18.8f), -14.0f, 6.2f, 5.8f, 7.2f, 3.8f, true, false, true, true, false, 514, farWall, farRoof, false);
        AddHouse("MidHouse_4", new Vector3(20.0f, -7.0f, -15.4f), -18.0f, 6.4f, 5.8f, 8.4f, 4.2f, true, true, true, true, false, 515, farWall, farRoof, false);
        AddHouse("MidHouse_5", new Vector3(23.8f, -6.4f, -8.8f), -28.0f, 6.2f, 5.8f, 8.2f, 4.2f, true, true, true, false, false, 516, farWall, farRoof, false);
        AddHouse("MidHouse_CanopyEndR1", new Vector3(21.8f, -6.6f, -2.5f), -62.0f, 5.8f, 5.4f, 7.8f, 4.1f, true, false, true, true, true, 517, nearWall, nearRoof, false);
        AddHouse("MidHouse_CanopyEndR2", new Vector3(24.5f, -6.5f, +4.2f), -75.0f, 6.0f, 5.4f, 8.0f, 4.2f, true, true, true, false, false, 518, farWall, farRoof, false);

        // Tier 3: Stately Distant Gothic Cathedral Towers & Slender Needle Spires framing the glowing central sky canyon!
        var towers = new (Vector3 Pos, float W, float H, float SpireH, bool Pinnacles, int Seed)[]
        {
            (new Vector3(-11.2f, -7.5f, -29.5f), 4.2f, 15.0f, 9.0f, true, 601),
            (new Vector3(-3.4f, -7.5f, -33.5f), 4.8f, 16.5f, 10.6f, true, 602),
            (new Vector3(2.6f, -7.8f, -38.5f), 3.4f, 12.8f, 8.2f, false, 603),
            (new Vector3(15.2f, -7.5f, -31.5f), 4.6f, 16.2f, 10.8f, true, 604),
            (new Vector3(22.4f, -7.5f, -28.5f), 4.2f, 15.0f, 9.4f, true, 605),
            (new Vector3(28.5f, -7.5f, -19.5f), 4.4f, 15.4f, 10.0f, true, 606),
            (new Vector3(31.0f, -7.2f, -9.0f), 4.6f, 15.0f, 9.6f, true, 608),
            (new Vector3(32.5f, -7.0f, +1.5f), 4.2f, 14.2f, 8.8f, false, 609),
            (new Vector3(9.4f, -8.2f, -43.5f), 2.8f, 11.8f, 7.6f, false, 607),
        };
        for (int i = 0; i < towers.Length; i++)
        {
            var t = towers[i];
            parent.AddChild(new MeshInstance3D
            {
                Name = $"DistantCathedralSpire_{i}",
                Mesh = RooftopGeometryKit.BuildCathedralTowerMesh(t.W, t.H, t.SpireH, t.Pinnacles, t.Seed),
                MaterialOverride = farWall,
                Position = t.Pos,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    private void BuildValleyMistLayers(Node3D parent, Shader mistShader)
    {
        var sheets = new (Vector3 Pos, Vector2 Size, Color Col, float Alpha)[]
        {
            (new Vector3(4.0f, -3.4f, -4.8f), new Vector2(36.0f, 6.0f), new Color(0.54f, 0.59f, 0.44f), 0.30f),
            (new Vector3(6.0f, -2.0f, -13.0f), new Vector2(48.0f, 9.0f), new Color(0.60f, 0.65f, 0.46f), 0.28f),
            (new Vector3(8.0f, 0.2f, -24.0f), new Vector2(64.0f, 13.0f), new Color(0.66f, 0.72f, 0.50f), 0.22f),
        };
        for (int i = 0; i < sheets.Length; i++)
        {
            var s = sheets[i];
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            Color c = new(s.Col.R, s.Col.G, s.Col.B, s.Alpha);
            float hw = s.Size.X * 0.5f, hh = s.Size.Y * 0.5f;
            void V(float x, float y, float aMult) { st.SetColor(new Color(c.R, c.G, c.B, c.A * aMult)); st.AddVertex(new Vector3(x, y, 0)); }
            V(-hw, -hh, 0.2f); V(+hw, -hh, 0.2f); V(+hw, 0, 1.0f);
            V(-hw, -hh, 0.2f); V(+hw, 0, 1.0f); V(-hw, 0, 1.0f);
            V(-hw, 0, 1.0f); V(+hw, 0, 1.0f); V(+hw, +hh, 0.0f);
            V(-hw, 0, 1.0f); V(+hw, +hh, 0.0f); V(-hw, +hh, 0.0f);

            var mat = new ShaderMaterial { Shader = mistShader };
            mat.SetShaderParameter("flash", 0.0f);
            parent.AddChild(new MeshInstance3D
            {
                Name = $"ValleyMistLayer_{i}",
                Mesh = st.Commit(),
                MaterialOverride = mat,
                Position = s.Pos,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    private void BuildMoonbeamShafts(Node3D parent, Shader godrayShader)
    {
        var shafts = new (Vector3 Pos, Vector2 Size, float YawDeg, float TiltDeg, float Intensity, float Phase)[]
        {
            (new Vector3(6.5f, 7.2f, -15.5f), new Vector2(6.5f, 19.0f), 10.0f, -20.0f, 0.13f, 0.0f),
            (new Vector3(11.8f, 7.6f, -17.5f), new Vector2(5.2f, 20.0f), -6.0f, -22.0f, 0.11f, 2.1f),
            (new Vector3(1.8f, 6.8f, -19.5f), new Vector2(5.6f, 18.0f), 14.0f, -18.0f, 0.09f, 4.3f),
        };
        for (int i = 0; i < shafts.Length; i++)
        {
            var sh = shafts[i];
            var mat = new ShaderMaterial { Shader = godrayShader };
            mat.SetShaderParameter("shaft_color", new Color(0.88f, 0.92f, 0.64f));
            mat.SetShaderParameter("intensity", sh.Intensity);
            mat.SetShaderParameter("phase_offset", sh.Phase);
            parent.AddChild(new MeshInstance3D
            {
                Name = $"MoonbeamShaft_{i}",
                Mesh = new QuadMesh { Size = sh.Size },
                MaterialOverride = mat,
                Position = sh.Pos,
                Rotation = new Vector3(0, Mathf.DegToRad(sh.YawDeg), Mathf.DegToRad(sh.TiltDeg)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    private void BuildCharacters(Shader facetedShader, Shader sparkShader)
    {
        ShaderMaterial charMatte = MakeFacetedMat(facetedShader, roughness: 0.78f, metallic: 0.02f, specular: 0.28f, patternMode: 0.0f, edgeHL: 0.12f, skyBounce: 0.14f, rim: 0.24f);
        ShaderMaterial charMetal = MakeFacetedMat(facetedShader, roughness: 0.28f, metallic: 0.85f, specular: 0.90f, patternMode: 0.0f, edgeHL: 0.20f, skyBounce: 0.10f, rim: 0.20f);

        hunter = RooftopCharacters.BuildFacetedHunter3D(this, charMatte, charMetal, sparkShader);
        witch = RooftopCharacters.BuildFacetedWitch3D(this, charMatte, sparkShader);
        witch.Root.Position = new Vector3(4.35f, 3.05f, -0.35f);
    }

    private void BuildRainStreaks(Shader rainShader)
    {
        var rainMat = new ShaderMaterial { Shader = rainShader };
        rainMat.SetShaderParameter("rain_color", new Color(0.84f, 0.88f, 0.78f));
        rainMat.SetShaderParameter("opacity", 0.24f);
        var streakMesh = new QuadMesh { Size = new Vector2(0.018f, 1.45f) };
        var rng = new Random(1707);
        for (int i = 0; i < 84; i++)
        {
            Vector3 bp = new(
                -7.0f + (float)rng.NextDouble() * 25.0f,
                0.5f + (float)rng.NextDouble() * 10.0f,
                -11.0f + (float)rng.NextDouble() * 15.5f);
            var mi = new MeshInstance3D
            {
                Mesh = streakMesh,
                MaterialOverride = rainMat,
                Position = bp,
                Rotation = new Vector3(0, 0, Mathf.DegToRad(-16.0f)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(mi);
            rainStreaks.Add((mi, bp, 10.0f + (float)rng.NextDouble() * 3.8f, (float)rng.NextDouble() * 12.0f));
        }
    }

    private void BuildMinimalHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var vigShader = new Shader
        {
            Code = """
                shader_type canvas_item;
                void fragment() {
                    vec2 d = UV * 2.0 - 1.0;
                    d.x *= 0.82;
                    float vig = smoothstep(0.76, 1.52, length(d));
                    COLOR = vec4(0.05, 0.04, 0.08, vig * 0.22);
                }
                """
        };
        var vig = new ColorRect { Material = new ShaderMaterial { Shader = vigShader }, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(vig);
        vig.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        hudBadge = new PanelContainer { Position = new Vector2(14, 14), MouseFilter = Control.MouseFilterEnum.Ignore };
        hudBadge.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.07f, 0.05f, 0.10f, 0.72f),
            BorderColor = new Color(0.68f, 0.72f, 0.48f, 0.58f),
            BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 6, ContentMarginBottom = 6
        });
        hudBadgeLabel = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        hudBadgeLabel.AddThemeFontSizeOverride("font_size", 13);
        hudBadgeLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.90f, 0.74f));
        hudBadge.AddChild(hudBadgeLabel);
        root.AddChild(hudBadge);

        hudControls = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(hudControls);
        hudControls.SetAnchorAndOffset(Side.Right, 1.0f, 0);
        hudControls.SetAnchorAndOffset(Side.Left, 0.0f, 0);
        hudControls.SetAnchorAndOffset(Side.Bottom, 1.0f, 0);
        hudControls.SetAnchorAndOffset(Side.Top, 1.0f, -28);
        hudControls.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.06f, 0.05f, 0.09f, 0.74f), ContentMarginTop = 3, ContentMarginBottom = 3 });
        var cLbl = new Label
        {
            Text = "[V] Toggle Camera: Concept 3/4 <-> Playable 2.5D Side   |   [G] Gargoyle Sculpt Close-Up   |   A/D Walk   W/Space Jump   Shift Dash   LMB Slash   [F] Lantern   [H] HUD",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        cLbl.AddThemeFontSizeOverride("font_size", 12);
        cLbl.AddThemeColorOverride("font_color", new Color(0.86f, 0.86f, 0.78f, 0.92f));
        hudControls.AddChild(cLbl);

        hudVisible = !quiet;
        ApplyHudVisibility();
    }

    private void ApplyHudVisibility()
    {
        hudBadge.Visible = hudVisible;
        hudControls.Visible = hudVisible;
        hudBadgeLabel.Text = camMode switch
        {
            CamMode.Concept34 => "VIGIL ROOFTOP — CONCEPT 3/4 VIEW  (g3Sharp DualContouring ExactHermite — Press [V] for 2.5D Side, [G] for Gargoyle Close-Up)",
            CamMode.Side25D => "VIGIL ROOFTOP — PLAYABLE 2.5D SIDE VIEW  (g3Sharp DualContouring ExactHermite — Press [V] for Concept 3/4)",
            _ => "VIGIL ROOFTOP — g3Sharp DualContouring (ExactHermite) GARGOYLE & WEATHERED COPING CLOSE-UP  (Press [V] or [G] to exit)"
        };
    }

    private static ShaderMaterial MakeFacetedMat(Shader shader, float roughness, float metallic, float specular,
        float patternMode, float edgeHL, float skyBounce, float rim = 0.20f)
    {
        var m = new ShaderMaterial { Shader = shader };
        m.SetShaderParameter("roughness_val", roughness);
        m.SetShaderParameter("metallic_val", metallic);
        m.SetShaderParameter("specular_val", specular);
        m.SetShaderParameter("pattern_mode", patternMode);
        m.SetShaderParameter("edge_highlight", edgeHL);
        m.SetShaderParameter("sky_bounce_strength", skyBounce);
        m.SetShaderParameter("sky_bounce_color", new Color(0.68f, 0.71f, 0.62f));
        m.SetShaderParameter("plum_shadow_ambient", new Color(0.155f, 0.152f, 0.195f));
        m.SetShaderParameter("rim_strength", rim);
        return m;
    }

    private void ParseArgs()
    {
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--cam="))
            {
                string c = a[6..].ToLowerInvariant();
                camMode = c switch
                {
                    "side" or "25d" or "sideview" => CamMode.Side25D,
                    "gargoyle" or "closeup" or "sculpt" => CamMode.GargoyleCloseup,
                    _ => CamMode.Concept34
                };
            }
            else if (a.StartsWith("--pos=") && float.TryParse(a[6..], NumberStyles.Float, CultureInfo.InvariantCulture, out float px))
                hunterX = Math.Clamp(px, BridgeMinX, BridgeMaxX);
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

    public override void _Input(InputEvent ev)
    {
        if (ev is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.V:
                    camMode = camMode == CamMode.Side25D ? CamMode.Concept34 : CamMode.Side25D;
                    ApplyHudVisibility();
                    break;
                case Key.G:
                    camMode = camMode == CamMode.GargoyleCloseup ? CamMode.Concept34 : CamMode.GargoyleCloseup;
                    ApplyHudVisibility();
                    break;
                case Key.F:
                    lanternBoost = !lanternBoost;
                    break;
                case Key.H:
                    hudVisible = !hudVisible;
                    ApplyHudVisibility();
                    break;
                case Key.W:
                case Key.Space:
                    if (hunterY <= 0.03f) velY = JumpVel;
                    break;
                case Key.Shift:
                    if (dashLeft <= 0.04f)
                    {
                        dashLeft = 0.24f;
                        velX = (facingRight ? 1.0f : -1.0f) * DashSpeed;
                    }
                    break;
                case Key.J:
                    slashTimer = 0.28f;
                    break;
            }
        }
        else if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
        {
            slashTimer = 0.28f;
        }
    }

    public override void _Process(double delta)
    {
        double dt = Math.Min(delta, 1.0 / 30.0);
        animTime += dt;
        frameSteps++;

        StepHunter((float)dt);
        UpdateScene(dt);

        if (!string.IsNullOrEmpty(shotPath) && !shotSaved && frameSteps >= shotAt)
            CaptureScreenshotAndQuit();
    }

    private void StepHunter(float dt)
    {
        float input = 0.0f;
        if (string.IsNullOrEmpty(shotPath))
        {
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) input -= 1.0f;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) input += 1.0f;
        }
        if (dashLeft > 0.0f)
            dashLeft = MathF.Max(0.0f, dashLeft - dt);
        else
            velX = input * MoveSpeed;

        if (MathF.Abs(input) > 0.1f) facingRight = input > 0.0f;

        hunterX = Math.Clamp(hunterX + velX * dt, BridgeMinX, BridgeMaxX);
        velY += Gravity * dt;
        hunterY += velY * dt;
        if (hunterY < 0.0f)
        {
            hunterY = 0.0f;
            velY = 0.0f;
        }
        if (slashTimer > 0.0f) slashTimer = MathF.Max(0.0f, slashTimer - dt);
        if (MathF.Abs(velX) > 0.3f) walkCycle += dt * (MathF.Abs(velX) * 2.0f);
    }

    private void UpdateScene(double dt)
    {
        float fdt = (float)dt;
        float t = (float)animTime;

        // 1. Update Sculpted 30-Bone Hunter Rig (slightly open 3/4 stance toward Witch so lantern bathes face & coat!)
        hunter.Root.Position = new Vector3(hunterX, hunterY, hunterZ);
        double heading = facingRight ? -0.34 : (Math.PI + 0.34);
        double slashArc = slashTimer > 0.0f ? Math.Sin((1.0 - slashTimer / 0.28) * Math.PI) : 0.0;
        RooftopCharacters.PoseHunter(hunter, heading, walkCycle, MathF.Abs(velX) > 0.3f, slashArc, animTime);

        float flicker = 1.0f + 0.07f * MathF.Sin(t * 7.8f) + 0.04f * MathF.Sin(t * 17.5f);
        hunter.LanternLight.LightEnergy = (lanternBoost ? 7.0f : 4.2f) * flicker;

        // 2. Update Hovering Sculpted Rooftop Witch, DualContouring tattered cape, emerald flask & trailing sparks!
        Vector3 witchBase = new(4.35f, 3.05f, -0.35f);
        witch.Root.Position = witchBase + new Vector3(
            MathF.Sin(t * 0.85f) * 0.28f,
            MathF.Sin(t * 1.65f) * 0.18f,
            MathF.Cos(t * 0.70f) * 0.20f);
        witch.Root.Rotation = new Vector3(0, Mathf.DegToRad(10.0f), MathF.Sin(t * 1.4f) * 0.05f);
        witch.CapePivot.Rotation = new Vector3(0, MathF.Sin(t * 5.2f) * 0.12f, MathF.Sin(t * 6.5f) * 0.08f);
        witch.PotionPivot.Rotation = new Vector3(0, 0, MathF.Sin(t * 2.3f) * 0.15f);
        witch.PotionLight.LightEnergy = 2.0f * (0.94f + 0.06f * MathF.Sin(t * 5.6f));

        for (int i = 0; i < witch.Sparks.Length; i++)
        {
            var sp = witch.Sparks[i];
            float drift = (t * 0.65f + sp.Phase) % 1.0f;
            sp.Mesh.Position = sp.LocalBase + new Vector3(
                drift * 0.65f,
                MathF.Sin(t * 3.1f + sp.Phase * 4.0f) * 0.16f,
                MathF.Cos(t * 2.5f + sp.Phase * 3.0f) * 0.12f);
        }

        // 3. Camera positioning: Concept 3/4 <-> Playable 2.5D Side View, plus Gargoyle Close-Up inspection mode [G]!
        camFocusX = Mathf.Lerp(camFocusX, hunterX, 1.0f - MathF.Exp(-fdt * 6.0f));
        if (camMode == CamMode.GargoyleCloseup)
        {
            Vector3 gPos = new(0.85f, 2.38f, -0.45f);
            Vector3 gTarget = new(2.22f, 1.82f, -2.35f);
            camera.Fov = Mathf.Lerp(camera.Fov, 36.0f, 1.0f - MathF.Exp(-fdt * 7.0f));
            camera.GlobalPosition = camera.GlobalPosition.Lerp(gPos, 1.0f - MathF.Exp(-fdt * 7.0f));
            if (frameSteps <= 2) camera.GlobalPosition = gPos;
            camera.LookAt(gTarget, Vector3.Up);
        }
        else
        {
            float targetBlend = camMode == CamMode.Side25D ? 1.0f : 0.0f;
            camBlend = Mathf.Lerp(camBlend, targetBlend, 1.0f - MathF.Exp(-fdt * 6.5f));

            Vector3 conceptPos = new(camFocusX - 4.55f, 3.88f, 4.65f);
            Vector3 conceptTarget = new(camFocusX + 5.15f, 1.08f, -1.72f);

            Vector3 sidePos = new(camFocusX + 1.90f, 3.85f, 13.6f);
            Vector3 sideTarget = new(camFocusX + 1.95f, 1.80f, -0.80f);

            camera.Fov = Mathf.Lerp(44.0f, 34.0f, camBlend);
            camera.GlobalPosition = conceptPos.Lerp(sidePos, camBlend);
            camera.LookAt(conceptTarget.Lerp(sideTarget, camBlend), Vector3.Up);
        }

        // 4. Step subtle diagonal rain drizzle
        for (int i = 0; i < rainStreaks.Count; i++)
        {
            var r = rainStreaks[i];
            float y = ((r.BasePos.Y - (t * r.Speed + r.Phase) % 10.5f) + 10.5f) % 10.5f;
            float x = r.BasePos.X - (9.5f - y) * 0.25f;
            r.Mesh.Position = new Vector3(x, y, r.BasePos.Z);
        }
    }

    private void RunSmokeAndQuit()
    {
        var sb = new StringBuilder();
        foreach (CamMode m in new[] { CamMode.Concept34, CamMode.Side25D, CamMode.GargoyleCloseup })
        {
            camMode = m;
            camBlend = m == CamMode.Side25D ? 1.0f : 0.0f;
            for (int i = 0; i < 6; i++)
            {
                StepHunter(1.0f / 60.0f);
                UpdateScene(1.0 / 60.0);
            }
            sb.AppendLine($"cam_{m}=ok");
        }
        sb.AppendLine($"dc_gargoyle_tris={RooftopSculptKit.GargoyleTriCount}");
        sb.AppendLine($"dc_cape_tris={RooftopSculptKit.CapeTriCount}");
        sb.AppendLine($"dc_coping_tris={RooftopSculptKit.CopingTriCount}");
        sb.AppendLine($"dc_build_ms={RooftopSculptKit.SculptBuildMs}");
        sb.AppendLine($"witch_sparks={witch.Sparks.Length}");
        sb.AppendLine($"rain_streaks={rainStreaks.Count}");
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
