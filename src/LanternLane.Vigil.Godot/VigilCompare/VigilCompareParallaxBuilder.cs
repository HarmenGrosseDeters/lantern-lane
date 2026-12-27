using System;
using System.Collections.Generic;
using Godot;
using g3;
using g3.Clipper2;
using gs;
using LanternLane.Vigil.Core.Vigil25DNext;
using LanternLane.Vigil.Godot.Vigil25DNext;

namespace LanternLane.Vigil.Godot.VigilCompare;

/// <summary>
/// Mode B — Pure 2.5D Painterly Relit Parallax (Ori and the Will of the Wisps / Hollow Knight / Replaced paradigm).
/// Strict discipline: ZERO clunky extruded 3D cutaway boxes or comic-outlined wallpaper.
/// Uses bespoke lineless painterly layers with paired multi-scale Normal Maps, true Godot PBR shadow-casting
/// lighting, 8-plane atmospheric depth/contrast hierarchy, and the new geometry3Sharp Parallax stack
/// (CatmullRomCurve2, PolygonFillet2d, PolygonEdgeRibbon2d, FeatheredSkirt2d, PolygonGradient2d,
/// DirectionalLightShafts2d, CageWeights2d, and ParallaxLayerBlender2d).
/// </summary>
public sealed class VigilCompareParallaxBuilder
{
    public sealed class Rig
    {
        public required Node3D WorldRoot { get; init; }
        public required Node3D HunterRoot { get; init; }
        public required Node3D HunterBody { get; init; }
        public required OmniLight3D HunterLantern { get; init; }
        public required DirectionalLight3D MoonLight { get; init; }
        public required WorldEnvironment WorldEnv { get; init; }
        public required Camera3D Camera { get; init; }
        public required CameraAttributesPractical CamAttrs { get; init; }
        public required List<(G3ParallaxBridge.BoundFloraCage Cage, MeshInstance3D Mesh, double LocalS, double BaseY, double ZOff, NextGenMeshBuffer Buf)> G3Ferns { get; init; }
        public required List<(MeshInstance3D Mesh, Vector3 BasePos, double Phase)> DustMotes { get; init; }
        public required List<(MeshInstance3D Mesh, double S, double BaseY, double ZOff, double Phase)> RainDrops { get; init; }
    }

    private readonly BishopFrameCurve3d curve;
    private readonly Shader painterlyShader;
    private readonly Shader organicTerrainShader;
    private readonly Shader dioramaShader;
    private readonly Shader godrayShader;
    private readonly Shader mistShader;
    private readonly Shader moteShader;
    private readonly Dictionary<string, Texture2D> texCache = new();

    public VigilCompareParallaxBuilder(BishopFrameCurve3d curve)
    {
        this.curve = curve;
        painterlyShader = GD.Load<Shader>("res://VigilCompare/Shaders/painterly_relit.gdshader");
        organicTerrainShader = GD.Load<Shader>("res://VigilCompare/Shaders/g3_organic_terrain.gdshader");
        dioramaShader = GD.Load<Shader>("res://VigilCompare/Shaders/diorama_pbr.gdshader");
        godrayShader = GD.Load<Shader>("res://VigilCompare/Shaders/godray_cone.gdshader");
        mistShader = GD.Load<Shader>("res://Vigil25D/Shaders/mist_band.gdshader");
        moteShader = GD.Load<Shader>("res://VigilCompare/Shaders/soft_mote.gdshader");
    }

    private Texture2D LoadTex(string path)
    {
        if (texCache.TryGetValue(path, out var t)) return t;
        t = GD.Load<Texture2D>(path) ?? throw new InvalidOperationException($"Missing texture: {path}");
        texCache[path] = t;
        return t;
    }

    public Rig Build(Node parent, bool isForwardPlus)
    {
        var root = new Node3D { Name = "ModeB_Pure25DPainterlyRelit" };
        parent.AddChild(root);

        // 1. Ori-Style Luminous Twilight Atmosphere Environment (deep dark foreground vs glowing lunar teal depth!)
        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.020f, 0.042f, 0.064f),
            SkyHorizonColor = new Color(0.28f, 0.42f, 0.38f),
            GroundHorizonColor = new Color(0.18f, 0.28f, 0.26f),
            GroundBottomColor = new Color(0.016f, 0.024f, 0.038f),
            SkyCurve = 0.20f
        };
        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.20f, 0.30f, 0.34f),
            AmbientLightEnergy = 0.24f,
            TonemapMode = global::Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.08f,
            GlowEnabled = true,
            GlowIntensity = 0.56f,
            GlowBloom = 0.22f,
            GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Softlight
        };
        if (isForwardPlus)
        {
            env.VolumetricFogEnabled = true;
            env.VolumetricFogDensity = 0.020f;
            env.VolumetricFogAlbedo = new Color(0.46f, 0.60f, 0.48f);
            env.VolumetricFogEmission = new Color(0.07f, 0.10f, 0.08f);
            env.VolumetricFogEmissionEnergy = 0.28f;
            env.VolumetricFogLength = 40.0f;
        }

        var worldEnv = new WorldEnvironment { Environment = env };
        root.AddChild(worldEnv);

        var camAttrs = new CameraAttributesPractical
        {
            DofBlurFarEnabled = isForwardPlus,
            DofBlurFarDistance = 19.0f,
            DofBlurFarTransition = 8.5f,
            DofBlurNearEnabled = isForwardPlus,
            DofBlurNearDistance = 7.4f,
            DofBlurNearTransition = 3.0f,
            DofBlurAmount = 0.09f
        };
        var cam = new Camera3D
        {
            Fov = 36.0f,
            Near = 0.2f,
            Far = 120.0f,
            Current = true,
            Attributes = isForwardPlus ? camAttrs : null
        };
        root.AddChild(cam);

        // 2. Real Shadow-Casting Directional Moonlight angled HIGH so Hunter shadows stay grounded on cobbles & lower plinths!
        var moonLight = new DirectionalLight3D
        {
            Name = "MoonDirectional",
            LightColor = new Color(0.68f, 0.86f, 0.72f),
            LightEnergy = 1.02f,
            ShadowEnabled = true,
            ShadowBias = 0.06f,
            ShadowNormalBias = 1.0f,
            ShadowOpacity = 0.48f,
            DirectionalShadowMaxDistance = 44.0f,
            DirectionalShadowBlendSplits = true
        };
        moonLight.LookAtFromPosition(new Vector3(-14.0f, 27.0f, 9.0f), new Vector3(12.0f, 0.0f, -2.0f), Vector3.Up);
        root.AddChild(moonLight);

        // 3. PLANE -4 (Z = -21.5 m): Expansive Lineless Moonlit Cathedral Storm Horizon (shines cleanly through EVERY arch!)
        AddRelitCard(root,
            "res://VigilCompare/Art/ori_cathedral_horizon.png",
            "res://VigilCompare/Art/ori_viaduct_far_normal.png",
            s: 12.2, y: 4.8, zOff: -21.5, width: 48.0f, height: 27.0f,
            tint: new Color(0.95f, 0.98f, 0.94f), normalDepth: 0.0f, contrastCompress: 0.0f, mistVeil: 0.0f,
            selfIlluminate: 0.92f, castShadow: false, name: "PlaneM4_OriCathedralHorizon");

        // 4. PLANE -3 (Z = -13.0 m): PR #4268 Zero-Overdraw Low Twilight Valley Silhouettes (ParallaxLayerBlender2d)
        //    Kept low at valley floor so the painted stormy moonlit sky & cathedral spires breathe freely through the arches!
        BuildG3ZeroOverdrawMistyRidges(root);

        // 5. PLANE -2 (Z = -6.8 m): Lineless Misty Weathered Gothic Viaduct & Hanging Vines (paired normal map + atmospheric veil!)
        AddRelitCard(root,
            "res://VigilCompare/Art/ori_viaduct_far.png",
            "res://VigilCompare/Art/ori_viaduct_far_normal.png",
            s: 12.2, y: 2.55, zOff: -6.8, width: 25.0f, height: 14.06f,
            tint: new Color(0.72f, 0.80f, 0.86f), normalDepth: 1.05f, contrastCompress: 0.28f, mistVeil: 0.34f,
            selfIlluminate: 0.26f, rim: 0.32f, castShadow: false, name: "PlaneM2_OriViaductFar");

        // Inter-plane drifting lunar Ori mist sheet between Viaduct (-6.8) and Cloister (-2.4)
        AddDriftingMistBand(root, s: 12.2, y: 1.2, zOff: -4.8, width: 28.0f, height: 4.8f, density: 0.22f);

        // 6. PLANE -1.5 (Z = -3.6 m): PR #4266 DirectionalLightShafts2d + Diagonal Moonlight God-Rays cutting through arches!
        BuildG3MoonlightShafts(root);
        AddGodRayShaft(root, s: 7.5, y: 3.1, zOff: -3.5, width: 3.0f, height: 8.2f, tiltDeg: -26.0f, intensity: 0.22f);
        AddGodRayShaft(root, s: 12.5, y: 3.2, zOff: -3.5, width: 3.4f, height: 8.5f, tiltDeg: -26.0f, intensity: 0.28f);
        AddGodRayShaft(root, s: 17.6, y: 3.1, zOff: -3.5, width: 2.9f, height: 8.0f, tiltDeg: -26.0f, intensity: 0.20f);

        // 7. PLANE -1 (Z = -2.45 m): Lineless Painterly Ruined Gothic Cloister Colonnade with PAIRED NORMAL MAP!
        //    Centered at s=13.0, width=20.2 (spans s=2.9..23.1) so BOTH center & alley views frame seamlessly
        //    with the ruined Gothic arch crowns silhouetted against the moonlit storm sky!
        const float cloisterW = 20.2f;
        const float cloisterH = 11.36f;
        const double cloisterY = 3.45;
        AddRelitCard(root,
            "res://VigilCompare/Art/ori_cloister_mid.png",
            "res://VigilCompare/Art/ori_cloister_mid_normal.png",
            s: 13.0, y: cloisterY, zOff: -2.45, width: cloisterW, height: cloisterH,
            tint: new Color(0.82f, 0.80f, 0.90f), normalDepth: 1.85f, contrastCompress: 0.14f, mistVeil: 0.10f,
            selfIlluminate: 0.08f, rim: 0.36f, castShadow: true, name: "PlaneM1_OriCloisterMid");

        // Mirrored far-right continuation extrapolated cleanly past curve.TotalLength (no clamping overlap!)
        CurveFrame3d endF = curve.SampleAtArcLength(curve.TotalLength);
        Vector3 rightPos = ToGodot(endF.LocalToWorld(cloisterY, -2.46) + endF.Tangent * (13.0 + cloisterW - curve.TotalLength - 0.15));
        MeshInstance3D rightCloister = AddRelitCardAt(root,
            "res://VigilCompare/Art/ori_cloister_mid.png",
            "res://VigilCompare/Art/ori_cloister_mid_normal.png",
            new Transform3D(FrameBasis(endF), rightPos), width: cloisterW, height: cloisterH,
            tint: new Color(0.82f, 0.80f, 0.90f), normalDepth: 1.80f, contrastCompress: 0.14f, mistVeil: 0.10f,
            selfIlluminate: 0.08f, rim: 0.34f, castShadow: false, name: "PlaneM1_OriCloisterRight");
        rightCloister.Scale = new Vector3(-1.0f, 1.0f, 1.0f);

        // Mirrored far-left continuation extrapolated cleanly before s=0 (no clamping overlap!)
        CurveFrame3d startF = curve.SampleAtArcLength(0.0);
        Vector3 leftPos = ToGodot(startF.LocalToWorld(cloisterY, -2.46) + startF.Tangent * (13.0 - cloisterW + 0.15));
        MeshInstance3D leftCloister = AddRelitCardAt(root,
            "res://VigilCompare/Art/ori_cloister_mid.png",
            "res://VigilCompare/Art/ori_cloister_mid_normal.png",
            new Transform3D(FrameBasis(startF), leftPos), width: cloisterW, height: cloisterH,
            tint: new Color(0.82f, 0.80f, 0.90f), normalDepth: 1.80f, contrastCompress: 0.14f, mistVeil: 0.10f,
            selfIlluminate: 0.08f, rim: 0.34f, castShadow: false, name: "PlaneM1_OriCloisterLeft");
        leftCloister.Scale = new Vector3(-1.0f, 1.0f, 1.0f);

        // 8. PLANE 0 (Z = 0.0 m): Organic geometry3Sharp Terrain Bridge (CatmullRomCurve2 + PolygonFillet2d +
        //    PolygonEdgeRibbon2d + FeatheredSkirt2d + PolygonGradient2d) + Wet Shadow-Receiving Walk Surface!
        BuildG3OrganicBridgeTerrain(root);

        // 9. Midground Grounded Props (with real shadow-casting SpotLight3D streetlamp + contact shadows!)
        BuildRelitStreetLamp(root, s: 8.6, zOff: -1.35, castShadows: true, lightEnergy: 11.2f);
        BuildRelitStreetLamp(root, s: 17.8, zOff: -1.35, castShadows: false, lightEnergy: 7.4f);

        AddRelitCard(root,
            "res://Vigil25DNext/Art/prop_crates_cart.png",
            "res://VigilCompare/Art/tex_plum_stone_normal.png",
            s: 15.3, y: 0.78, zOff: -1.30, width: 2.20f, height: 1.55f,
            tint: new Color(0.80f, 0.76f, 0.82f), normalDepth: 0.90f, contrastCompress: 0.06f, mistVeil: 0.04f,
            selfIlluminate: 0.05f, rim: 0.25f, castShadow: true, name: "Prop_BarrelsCart");
        AddContactShadow(root, s: 15.3, zOff: -1.30, width: 2.2f, depth: 0.9f, alpha: 0.72f);

        AddRelitCard(root,
            "res://Vigil25D/Art/prop_iron_fence.png",
            "res://VigilCompare/Art/tex_plum_stone_normal.png",
            s: 16.0, y: 0.88, zOff: 1.55, width: 3.15f, height: 1.85f,
            tint: new Color(0.40f, 0.40f, 0.50f), normalDepth: 0.85f, contrastCompress: 0.12f, mistVeil: 0.02f,
            selfIlluminate: 0.03f, rim: 0.24f, castShadow: false, name: "Prop_ForeIronFence");

        // 10. PR #4268 Living CageWeights2d Swaying Ferns (MeanValue & Harmonic!) along foreground & midground bridge curbs
        var g3Ferns = new List<(G3ParallaxBridge.BoundFloraCage, MeshInstance3D, double, double, double, NextGenMeshBuffer)>();
        Texture2D fernTex = LoadTex("res://Vigil25D/Art/foliage_fern_tuft.png");
        Texture2D fernNorm = LoadTex("res://VigilCompare/Art/tex_plum_stone_normal.png");
        AddG3BoundFern(root, g3Ferns, s: 7.4, y: -0.06, zOff: -1.05, width: 1.35, height: 1.65, CageWeightMethod.MeanValue, fernTex, fernNorm, isFore: false);
        AddG3BoundFern(root, g3Ferns, s: 10.2, y: -0.10, zOff: 1.35, width: 1.25, height: 1.45, CageWeightMethod.Harmonic, fernTex, fernNorm, isFore: true);
        AddG3BoundFern(root, g3Ferns, s: 14.2, y: -0.06, zOff: -1.10, width: 1.30, height: 1.55, CageWeightMethod.MeanValue, fernTex, fernNorm, isFore: false);
        AddG3BoundFern(root, g3Ferns, s: 18.4, y: -0.10, zOff: 1.30, width: 1.35, height: 1.58, CageWeightMethod.Harmonic, fernTex, fernNorm, isFore: true);

        // 11. PLANE +2 (Z = +3.45 m): Near-Black Lineless Ori Foreground Framing Silhouettes (Ivy Arch & Cemetery Gate!)
        AddRelitCard(root,
            "res://VigilCompare/Art/ori_fg_left.png",
            "res://VigilCompare/Art/ori_cloister_mid_normal.png",
            s: 4.8, y: 2.95, zOff: 3.40, width: 4.05f, height: 7.58f,
            tint: new Color(0.22f, 0.22f, 0.30f), normalDepth: 0.80f, contrastCompress: 0.10f, mistVeil: 0.0f,
            selfIlluminate: 0.03f, rim: 0.20f, castShadow: false, name: "PlaneP2_OriFgLeft");
        AddRelitCard(root,
            "res://VigilCompare/Art/ori_fg_right.png",
            "res://VigilCompare/Art/ori_cloister_mid_normal.png",
            s: 21.6, y: 2.85, zOff: 3.45, width: 3.65f, height: 7.55f,
            tint: new Color(0.20f, 0.20f, 0.28f), normalDepth: 0.80f, contrastCompress: 0.10f, mistVeil: 0.0f,
            selfIlluminate: 0.03f, rim: 0.20f, castShadow: false, name: "PlaneP2_OriFgRight");

        // Soft low ground-hugging Ori mist band drifting along the abyss beneath the organic bridge!
        AddDriftingMistBand(root, s: 12.2, y: -2.1, zOff: 0.2, width: 28.0f, height: 3.8f, density: 0.26f);

        // 12. Exact Same Grounded Lit Normal-Mapped Hunter Rig (100% fair apples-to-apples comparison!)
        var (hunterRoot, hunterBody, hunterLantern) = BuildGroundedLitHunter(root);

        // 13. Soft Circular Ori Firefly/Dust Motes & Subtle Slanted Rain
        var dustMotes = BuildDustMotes(root);
        var rainDrops = BuildRainDrops(root);

        return new Rig
        {
            WorldRoot = root,
            HunterRoot = hunterRoot,
            HunterBody = hunterBody,
            HunterLantern = hunterLantern,
            MoonLight = moonLight,
            WorldEnv = worldEnv,
            Camera = cam,
            CamAttrs = camAttrs,
            G3Ferns = g3Ferns,
            DustMotes = dustMotes,
            RainDrops = rainDrops
        };
    }

    private void BuildG3OrganicBridgeTerrain(Node3D parent)
    {
        // A. Wet cobblestone shadow-receiving walkable lane (triplanar PBR wet reflections & crisp shadows!)
        var deckMat = new ShaderMaterial { Shader = dioramaShader };
        deckMat.SetShaderParameter("albedo_tex", LoadTex("res://Vigil25DNext/Art/tex_wet_cobbles.png"));
        deckMat.SetShaderParameter("normal_tex", LoadTex("res://VigilCompare/Art/tex_wet_cobbles_normal.png"));
        deckMat.SetShaderParameter("roughness_tex", LoadTex("res://VigilCompare/Art/tex_wet_cobbles_rough.png"));
        deckMat.SetShaderParameter("uv_scale", new Vector2(0.46f, 0.46f));
        deckMat.SetShaderParameter("base_tint", new Color(0.50f, 0.48f, 0.60f));
        deckMat.SetShaderParameter("moss_strength", 0.36f);
        deckMat.SetShaderParameter("normal_depth", 1.90f);
        deckMat.SetShaderParameter("roughness_scale", 0.72f);
        deckMat.SetShaderParameter("wetness", 0.94f);
        deckMat.SetShaderParameter("grime_strength", 0.35f);
        deckMat.SetShaderParameter("use_triplanar", 1.0f);

        NextGenMeshBuffer walkDeck = CurveManifoldWarp3d.BuildCurvedTerrainStrip(
            curve, s0: 0.0, s1: curve.TotalLength, topY: 0.0, thickness: 0.42, zBack: -1.9, zFront: 1.55, segsPerMeter: 2);
        parent.AddChild(new MeshInstance3D
        {
            Name = "ModeB_WetCobbleWalkDeck",
            Mesh = Vigil25DNextMeshUpload.ToArrayMesh(walkDeck),
            MaterialOverride = deckMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        // B. Organic sculpted rocky bridge-cliff islands built natively with geometry3Sharp PR #4267 + PR #4266!
        var cliffMat = new ShaderMaterial { Shader = organicTerrainShader };
        cliffMat.SetShaderParameter("albedo_tex", LoadTex("res://Vigil25DNext/Art/tex_plum_stone.png"));
        cliffMat.SetShaderParameter("normal_tex", LoadTex("res://VigilCompare/Art/tex_plum_stone_normal.png"));
        cliffMat.SetShaderParameter("roughness_tex", LoadTex("res://VigilCompare/Art/tex_plum_stone_rough.png"));
        cliffMat.SetShaderParameter("uv_scale", new Vector2(0.75f, 0.75f));
        cliffMat.SetShaderParameter("base_tint", new Color(0.42f, 0.40f, 0.54f));
        cliffMat.SetShaderParameter("moss_tint", new Color(0.44f, 0.60f, 0.34f));

        var mossTrimMat = new ShaderMaterial { Shader = organicTerrainShader };
        mossTrimMat.SetShaderParameter("albedo_tex", LoadTex("res://Vigil25DNext/Art/tex_wet_cobbles.png"));
        mossTrimMat.SetShaderParameter("normal_tex", LoadTex("res://VigilCompare/Art/tex_wet_cobbles_normal.png"));
        mossTrimMat.SetShaderParameter("roughness_tex", LoadTex("res://VigilCompare/Art/tex_wet_cobbles_rough.png"));
        mossTrimMat.SetShaderParameter("uv_scale", new Vector2(0.68f, 0.68f));
        mossTrimMat.SetShaderParameter("base_tint", new Color(0.46f, 0.62f, 0.34f));
        mossTrimMat.SetShaderParameter("moss_tint", new Color(0.56f, 0.72f, 0.38f));

        var spanCtrl = new[]
        {
            new Vector2d(-6.2, -0.35),
            new Vector2d(-4.2, -1.95),
            new Vector2d(-1.4, -1.45),
            new Vector2d(1.6, -2.25),
            new Vector2d(4.4, -1.50),
            new Vector2d(6.2, -0.45),
            new Vector2d(5.8, 0.12),
            new Vector2d(2.0, 0.16),
            new Vector2d(-2.2, 0.14),
            new Vector2d(-5.8, 0.10)
        };
        var island = G3ParallaxBridge.BuildOrganicTerrainIsland(spanCtrl, smoothWithCatmullRom: true, filletRadius: 0.26, featherWidth: 0.32, uvScale: 0.42);

        foreach (double centerS in new[] { 6.2, 14.5, 22.8 })
        {
            NextGenMeshBuffer core = ShiftBuffer(island.CoreAndSkirt, centerS, -0.18, 0.0);
            NextGenMeshBuffer grad = ShiftBuffer(island.GradientFill, centerS, -0.18, 0.04);
            NextGenMeshBuffer topRibbon = ShiftBuffer(island.TopTrimRibbon, centerS, -0.18, 0.08);
            NextGenMeshBuffer sideRibbon = ShiftBuffer(island.SideTrimRibbon, centerS, -0.18, 0.06);

            parent.AddChild(new MeshInstance3D
            {
                Name = $"G3OrganicBridgeCliff_{centerS:F0}",
                Mesh = Vigil25DNextMeshUpload.ToArrayMesh(CurveManifoldWarp3d.WarpBuffer(core, curve, baseZOffset: 1.56, allowExtrapolation: true)),
                MaterialOverride = cliffMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
            parent.AddChild(new MeshInstance3D
            {
                Name = $"G3OrganicBridgeGrad_{centerS:F0}",
                Mesh = Vigil25DNextMeshUpload.ToArrayMesh(CurveManifoldWarp3d.WarpBuffer(grad, curve, baseZOffset: 1.56, allowExtrapolation: true)),
                MaterialOverride = cliffMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            parent.AddChild(new MeshInstance3D
            {
                Name = $"G3OrganicMossTopTrim_{centerS:F0}",
                Mesh = Vigil25DNextMeshUpload.ToArrayMesh(CurveManifoldWarp3d.WarpBuffer(topRibbon, curve, baseZOffset: 1.56, allowExtrapolation: true)),
                MaterialOverride = mossTrimMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            parent.AddChild(new MeshInstance3D
            {
                Name = $"G3OrganicSideTrim_{centerS:F0}",
                Mesh = Vigil25DNextMeshUpload.ToArrayMesh(CurveManifoldWarp3d.WarpBuffer(sideRibbon, curve, baseZOffset: 1.56, allowExtrapolation: true)),
                MaterialOverride = cliffMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    private void BuildG3ZeroOverdrawMistyRidges(Node3D parent)
    {
        // Low rolling dark-slate twilight hills grounded in the valley floor (Y <= +1.1 m) so
        // the painted moonlit cathedral horizon & storm clouds shine cleanly through EVERY arch!
        var hillFront = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(-2.0, -6.0), new Vector2d(30.0, -6.0), new Vector2d(29.0, 0.15),
            new Vector2d(21.0, 0.55), new Vector2d(13.0, -0.25), new Vector2d(5.0, 0.45), new Vector2d(-1.0, 0.10)
        }));
        var hillBack = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(-4.0, -6.0), new Vector2d(32.0, -6.0), new Vector2d(31.0, 1.05),
            new Vector2d(22.0, 1.35), new Vector2d(14.0, 0.72), new Vector2d(6.0, 1.25), new Vector2d(-3.0, 0.85)
        }));
        var stack = G3ParallaxBridge.BuildZeroOverdrawParallaxStack(
            new[]
            {
                new ParallaxLayerInput(0, new[] { hillFront }),
                new ParallaxLayerInput(1, new[] { hillBack })
            },
            skirtOverlapMargin: 0.18,
            transitionWidth: 0.42,
            uvScale: 0.25);

        for (int i = 0; i < 2; i++)
        {
            var mat = new ShaderMaterial { Shader = organicTerrainShader };
            mat.SetShaderParameter("albedo_tex", LoadTex("res://Vigil25DNext/Art/tex_slate_roof.png"));
            mat.SetShaderParameter("normal_tex", LoadTex("res://VigilCompare/Art/tex_slate_roof_normal.png"));
            mat.SetShaderParameter("roughness_tex", LoadTex("res://VigilCompare/Art/tex_slate_roof_rough.png"));
            mat.SetShaderParameter("uv_scale", new Vector2(1.4f, 1.4f));
            mat.SetShaderParameter("base_tint", new Color(0.08f, 0.13f, 0.18f));
            mat.SetShaderParameter("mist_color", new Color(0.24f, 0.36f, 0.36f));
            mat.SetShaderParameter("mist_veil", i == 0 ? 0.30f : 0.45f);
            mat.SetShaderParameter("wetness", 0.0f);

            parent.AddChild(new MeshInstance3D
            {
                Name = $"G3ZeroOverdrawMistyRidge_{i}",
                Mesh = Vigil25DNextMeshUpload.ToArrayMesh(CurveManifoldWarp3d.WarpBuffer(stack.LayerMeshes[i], curve, baseZOffset: i == 0 ? -11.5 : -15.2, allowExtrapolation: true)),
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    private void BuildG3MoonlightShafts(Node3D parent)
    {
        var canopyOccluders = new[]
        {
            new Segment2d(new Vector2d(2.0, 6.6), new Vector2d(5.8, 6.6)),
            new Segment2d(new Vector2d(8.6, 6.6), new Vector2d(10.8, 6.6)),
            new Segment2d(new Vector2d(13.8, 6.6), new Vector2d(16.0, 6.6)),
            new Segment2d(new Vector2d(18.8, 6.6), new Vector2d(24.0, 6.6))
        };
        NextGenMeshBuffer g3Shafts = G3ParallaxBridge.BuildCanopyLightShafts(
            new AxisAlignedBox2d(2.0, -0.5, 24.0, 6.8),
            new Vector2d(0.42, -0.91),
            canopyOccluders,
            zPlane: -4.2);

        var shaftMat = new ShaderMaterial { Shader = godrayShader };
        shaftMat.SetShaderParameter("ray_color", new Color(0.68f, 0.86f, 0.72f));
        shaftMat.SetShaderParameter("intensity", 0.12f);
        shaftMat.SetShaderParameter("radial_mode", 0.0f);

        parent.AddChild(new MeshInstance3D
        {
            Name = "G3DirectionalLightShafts",
            Mesh = Vigil25DNextMeshUpload.ToArrayMesh(CurveManifoldWarp3d.WarpBuffer(g3Shafts, curve, baseZOffset: 0.0, allowExtrapolation: true)),
            MaterialOverride = shaftMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private void BuildRelitStreetLamp(Node3D parent, double s, double zOff, bool castShadows, float lightEnergy)
    {
        AddRelitCard(parent,
            "res://Vigil25DNext/Art/prop_streetlamp.png",
            "res://VigilCompare/Art/tex_antique_brass_normal.png",
            s: s, y: 2.08, zOff: zOff, width: 1.05f, height: 4.24f,
            tint: new Color(0.86f, 0.84f, 0.90f), normalDepth: 1.15f, contrastCompress: 0.04f, mistVeil: 0.03f,
            selfIlluminate: 0.06f, emissiveWarmBoost: 1.65f, rim: 0.28f, castShadow: true, name: $"StreetLampCard_{s:F1}");
        AddContactShadow(parent, s, zOff, width: 0.95f, depth: 0.55f, alpha: 0.75f);

        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));

        var spot = new SpotLight3D
        {
            LightColor = new Color(1.0f, 0.66f, 0.24f),
            LightEnergy = lightEnergy,
            SpotRange = 13.0f,
            SpotAngle = 52.0f,
            SpotAttenuation = 1.20f,
            ShadowEnabled = castShadows,
            ShadowBias = 0.06f
        };
        var spotNode = new Node3D { GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(3.55, zOff + 0.28))) };
        spot.Rotation = new Vector3(Mathf.DegToRad(-82.0f), 0, 0);
        spotNode.AddChild(spot);
        parent.AddChild(spotNode);

        var haloMat = new ShaderMaterial { Shader = godrayShader };
        haloMat.SetShaderParameter("ray_color", new Color(1.0f, 0.68f, 0.24f));
        haloMat.SetShaderParameter("intensity", 0.48f);
        haloMat.SetShaderParameter("radial_mode", 1.0f);
        var halo = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.8f, 2.8f) },
            MaterialOverride = haloMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(3.64, zOff + 0.16)))
        };
        parent.AddChild(halo);
    }

    private MeshInstance3D AddRelitCard(Node3D parent, string albedoPath, string normalPath, double s, double y, double zOff,
        float width, float height, Color tint, float normalDepth, float contrastCompress, float mistVeil,
        float selfIlluminate = 0.0f, float emissiveWarmBoost = 0.0f, float rim = 0.25f, bool castShadow = true, string name = "RelitCard")
    {
        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        return AddRelitCardAt(parent, albedoPath, normalPath, new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(y, zOff))),
            width, height, tint, normalDepth, contrastCompress, mistVeil, selfIlluminate, emissiveWarmBoost, rim, castShadow, name);
    }

    private MeshInstance3D AddRelitCardAt(Node3D parent, string albedoPath, string normalPath, Transform3D xform,
        float width, float height, Color tint, float normalDepth, float contrastCompress, float mistVeil,
        float selfIlluminate = 0.0f, float emissiveWarmBoost = 0.0f, float rim = 0.25f, bool castShadow = true, string name = "RelitCard")
    {
        var mat = new ShaderMaterial { Shader = painterlyShader };
        mat.SetShaderParameter("albedo_tex", LoadTex(albedoPath));
        mat.SetShaderParameter("normal_tex", LoadTex(normalPath));
        mat.SetShaderParameter("tint", tint);
        mat.SetShaderParameter("normal_depth", normalDepth);
        mat.SetShaderParameter("contrast_compress", contrastCompress);
        mat.SetShaderParameter("mist_veil", mistVeil);
        mat.SetShaderParameter("mist_color", new Color(0.32f, 0.48f, 0.46f));
        mat.SetShaderParameter("self_illuminate", selfIlluminate);
        mat.SetShaderParameter("emissive_warm_boost", emissiveWarmBoost);
        mat.SetShaderParameter("rim_strength", rim);

        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = new QuadMesh { Size = new Vector2(width, height) },
            MaterialOverride = mat,
            CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            GlobalTransform = xform
        };
        parent.AddChild(mi);
        return mi;
    }

    private void AddContactShadow(Node3D parent, double s, double zOff, float width, float depth, float alpha)
    {
        var sh = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, depth_draw_never, cull_disabled;
                uniform float max_a = 0.7;
                void fragment() {
                    vec2 p = UV * 2.0 - 1.0;
                    float a = pow(max(0.0, 1.0 - length(p)), 1.9) * max_a;
                    ALBEDO = vec3(0.02, 0.02, 0.04);
                    ALPHA = a;
                }
                """
        };
        var mat = new ShaderMaterial { Shader = sh };
        mat.SetShaderParameter("max_a", alpha);
        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        Basis b = FrameBasis(f) * Basis.FromEuler(new Vector3(Mathf.DegToRad(-90.0f), 0, 0));
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(width, depth) },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GlobalTransform = new Transform3D(b, ToGodot(f.LocalToWorld(0.022, zOff)))
        });
    }

    private void AddGodRayShaft(Node3D parent, double s, double y, double zOff, float width, float height, float tiltDeg, float intensity)
    {
        var mat = new ShaderMaterial { Shader = godrayShader };
        mat.SetShaderParameter("ray_color", new Color(0.68f, 0.86f, 0.72f));
        mat.SetShaderParameter("intensity", intensity);
        mat.SetShaderParameter("radial_mode", 0.0f);

        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        Basis b = FrameBasis(f) * Basis.FromEuler(new Vector3(0, 0, Mathf.DegToRad(tiltDeg)));
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(width, height) },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GlobalTransform = new Transform3D(b, ToGodot(f.LocalToWorld(y, zOff)))
        });
    }

    private void AddDriftingMistBand(Node3D parent, double s, double y, double zOff, float width, float height, float density)
    {
        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        var mMat = new ShaderMaterial { Shader = mistShader };
        mMat.SetShaderParameter("mist_color", new Color(0.38f, 0.56f, 0.50f));
        mMat.SetShaderParameter("density", density);
        mMat.SetShaderParameter("scroll_speed", 0.032f);
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(width, height) },
            MaterialOverride = mMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(y, zOff)))
        });
    }

    private void AddG3BoundFern(Node3D parent, List<(G3ParallaxBridge.BoundFloraCage, MeshInstance3D, double, double, double, NextGenMeshBuffer)> list,
        double s, double y, double zOff, double width, double height, CageWeightMethod method, Texture2D tex, Texture2D norm, bool isFore)
    {
        var cage = G3ParallaxBridge.CreateBoundGothicFern(width, height, method);
        var mat = new ShaderMaterial { Shader = painterlyShader };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("normal_tex", norm);
        mat.SetShaderParameter("tint", isFore ? new Color(0.24f, 0.36f, 0.28f) : new Color(0.34f, 0.52f, 0.34f));
        mat.SetShaderParameter("normal_depth", 0.75f);
        mat.SetShaderParameter("self_illuminate", 0.05f);
        mat.SetShaderParameter("rim_strength", 0.32f);

        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        var mi = new MeshInstance3D
        {
            Name = $"ModeB_G3Fern_{method}_{s:F0}",
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(y, zOff)))
        };
        parent.AddChild(mi);
        list.Add((cage, mi, s, y, zOff, new NextGenMeshBuffer()));
    }

    private (Node3D Root, Node3D Body, OmniLight3D Lantern) BuildGroundedLitHunter(Node3D parent)
    {
        var hRoot = new Node3D { Name = "HunterRig" };
        var hBody = new Node3D { Name = "Body" };
        hRoot.AddChild(hBody);
        parent.AddChild(hRoot);

        Texture2D tex = LoadTex("res://Vigil25D/Art/hunter_sabre.png");
        Texture2D norm = LoadTex("res://VigilCompare/Art/hunter_sabre_normal.png");
        float aspect = (float)tex.GetWidth() / Math.Max(1, tex.GetHeight());
        const float height = 2.15f;

        var mat = new ShaderMaterial { Shader = painterlyShader };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("normal_tex", norm);
        mat.SetShaderParameter("tint", new Color(0.84f, 0.80f, 0.86f));
        mat.SetShaderParameter("normal_depth", 1.15f);
        mat.SetShaderParameter("roughness_val", 0.70f);
        mat.SetShaderParameter("self_illuminate", 0.06f);
        mat.SetShaderParameter("emissive_warm_boost", 0.45f);
        mat.SetShaderParameter("rim_strength", 0.36f);

        hBody.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(height * aspect, height) },
            MaterialOverride = mat,
            Position = new Vector3(0, height * 0.49f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        var contactShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, depth_draw_never, cull_disabled;
                void fragment() {
                    vec2 p = UV * 2.0 - 1.0;
                    float a = pow(max(0.0, 1.0 - length(p)), 1.9) * 0.78;
                    ALBEDO = vec3(0.02, 0.02, 0.04);
                    ALPHA = a;
                }
                """
        };
        hRoot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.45f, 0.75f) },
            MaterialOverride = new ShaderMaterial { Shader = contactShader },
            Position = new Vector3(0, 0.025f, 0),
            Rotation = new Vector3(Mathf.DegToRad(-90.0f), 0, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var haloMat = new ShaderMaterial { Shader = godrayShader };
        haloMat.SetShaderParameter("ray_color", new Color(1.0f, 0.70f, 0.26f));
        haloMat.SetShaderParameter("intensity", 0.46f);
        haloMat.SetShaderParameter("radial_mode", 1.0f);
        hBody.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.85f, 1.85f) },
            MaterialOverride = haloMat,
            Position = new Vector3(0.45f, 1.18f, 0.12f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var lantern = new OmniLight3D
        {
            Name = "HunterLanternOmni",
            Position = new Vector3(0.48f, 1.32f, 0.65f),
            LightColor = new Color(1.0f, 0.66f, 0.24f),
            LightEnergy = 4.9f,
            OmniRange = 11.5f,
            OmniAttenuation = 1.35f,
            ShadowEnabled = true,
            ShadowBias = 0.08f
        };
        hBody.AddChild(lantern);

        return (hRoot, hBody, lantern);
    }

    private List<(MeshInstance3D, Vector3, double)> BuildDustMotes(Node3D parent)
    {
        var list = new List<(MeshInstance3D, Vector3, double)>();
        var moteMat = new ShaderMaterial { Shader = moteShader };
        moteMat.SetShaderParameter("mote_color", new Color(0.94f, 0.94f, 0.58f));
        moteMat.SetShaderParameter("intensity", 0.88f);
        var moteMesh = new QuadMesh { Size = new Vector2(0.15f, 0.15f) };
        var rng = new Random(101);
        for (int i = 0; i < 42; i++)
        {
            double s = 3.0 + rng.NextDouble() * 21.0;
            double y = 0.5 + rng.NextDouble() * 5.0;
            double z = -3.8 + rng.NextDouble() * 5.4;
            CurveFrame3d f = curve.SampleAtArcLength(s);
            Vector3 p = ToGodot(f.LocalToWorld(y, z));
            var mi = new MeshInstance3D { Mesh = moteMesh, MaterialOverride = moteMat, Position = p, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            parent.AddChild(mi);
            list.Add((mi, p, rng.NextDouble() * 6.28));
        }
        return list;
    }

    private List<(MeshInstance3D, double, double, double, double)> BuildRainDrops(Node3D parent)
    {
        var list = new List<(MeshInstance3D, double, double, double, double)>();
        var rainMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.76f, 0.90f, 0.80f, 0.15f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        var rainMesh = new QuadMesh { Size = new Vector2(0.016f, 0.68f) };
        var rng = new Random(303);
        for (int i = 0; i < 46; i++)
        {
            double rs = 2.0 + rng.NextDouble() * 22.0;
            double ry = 0.5 + rng.NextDouble() * 7.5;
            double rz = -4.0 + rng.NextDouble() * 6.0;
            var mi = new MeshInstance3D { Mesh = rainMesh, MaterialOverride = rainMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            parent.AddChild(mi);
            list.Add((mi, rs, ry, rz, rng.NextDouble() * 10.0));
        }
        return list;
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

    private static Vector3 ToGodot(Vector3d v) => new((float)v.x, (float)v.y, (float)v.z);
    private static Basis FrameBasis(CurveFrame3d f) => new(ToGodot(f.Tangent), ToGodot(f.Up), ToGodot(f.Side));
}
