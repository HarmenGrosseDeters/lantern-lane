using System;
using System.Collections.Generic;
using Godot;
using g3;
using gs;
using LanternLane.Vigil.Core.Vigil25DNext;
using LanternLane.Vigil.Godot.Vigil25DNext;

namespace LanternLane.Vigil.Godot.VigilCompare;

/// <summary>
/// Mode A — Pure 3D Stylized Architectural Diorama (Little Nightmares / Inside / Trine 5 paradigm).
/// Strict discipline: ZERO pasted 2D architectural background cards. Every stone arch, column,
/// vaulted gallery, oblique receding townhouse gable, iron railing, under-bridge arch, streetlamp,
/// and distant cathedral spire is real 3D geometry lit by Godot's real triplanar PBR normal/roughness
/// pipeline, real shadow-casting directional/spot/omni lights, and real 3D atmospheric depth fog.
/// </summary>
public sealed class VigilCompareDioramaBuilder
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
        public required List<(MeshInstance3D Mesh, Vector3 BasePos, double Phase)> DustMotes { get; init; }
        public required List<(MeshInstance3D Mesh, double S, double BaseY, double ZOff, double Phase)> RainDrops { get; init; }
    }

    private readonly BishopFrameCurve3d curve;
    private readonly Shader dioramaShader;
    private readonly Shader painterlyShader;
    private readonly Shader godrayShader;
    private readonly Shader moteShader;
    private readonly Dictionary<string, Texture2D> texCache = new();

    public VigilCompareDioramaBuilder(BishopFrameCurve3d curve)
    {
        this.curve = curve;
        dioramaShader = GD.Load<Shader>("res://VigilCompare/Shaders/diorama_pbr.gdshader");
        painterlyShader = GD.Load<Shader>("res://VigilCompare/Shaders/painterly_relit.gdshader");
        godrayShader = GD.Load<Shader>("res://VigilCompare/Shaders/godray_cone.gdshader");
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
        var root = new Node3D { Name = "ModeA_Pure3DDiorama" };
        parent.AddChild(root);

        // 1. Velvety 70%-Shadow / 30%-Light 3D World Environment (Inside / Little Nightmares contrast!)
        //    Sky glows subtly brighter than distant 3D cathedral spires so silhouettes read crisp & natural!
        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.055f, 0.115f, 0.145f),
            SkyHorizonColor = new Color(0.28f, 0.44f, 0.40f),
            GroundHorizonColor = new Color(0.22f, 0.34f, 0.32f),
            GroundBottomColor = new Color(0.018f, 0.028f, 0.042f),
            SkyCurve = 0.34f,
            GroundCurve = 0.15f,
            SunAngleMax = 24.0f
        };

        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.15f, 0.24f, 0.30f),
            AmbientLightEnergy = 0.10f,
            TonemapMode = global::Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.10f,
            GlowEnabled = true,
            GlowIntensity = 0.50f,
            GlowBloom = 0.20f,
            GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Softlight,
            // Real 3D depth fog — blends softly into horizon mist without making distant spires glow brighter than sky!
            FogEnabled = true,
            FogMode = global::Godot.Environment.FogModeEnum.Depth,
            FogLightColor = new Color(0.18f, 0.29f, 0.28f),
            FogLightEnergy = 0.82f,
            FogDensity = 0.82f,
            FogDepthBegin = 7.0f,
            FogDepthEnd = 36.0f,
            FogDepthCurve = 1.25f,
            FogSkyAffect = 0.78f
        };
        if (isForwardPlus)
        {
            env.VolumetricFogEnabled = true;
            env.VolumetricFogDensity = 0.030f;
            env.VolumetricFogAlbedo = new Color(0.42f, 0.54f, 0.46f);
            env.VolumetricFogEmission = new Color(0.06f, 0.09f, 0.08f);
            env.VolumetricFogEmissionEnergy = 0.30f;
            env.VolumetricFogLength = 42.0f;
            env.SsaoEnabled = true;
            env.SsaoIntensity = 1.9f;
            env.SsaoRadius = 1.4f;
        }

        var worldEnv = new WorldEnvironment { Environment = env };
        root.AddChild(worldEnv);

        var camAttrs = new CameraAttributesPractical
        {
            DofBlurFarEnabled = isForwardPlus,
            DofBlurFarDistance = 20.0f,
            DofBlurFarTransition = 9.0f,
            DofBlurNearEnabled = isForwardPlus,
            DofBlurNearDistance = 7.2f,
            DofBlurNearTransition = 3.0f,
            DofBlurAmount = 0.08f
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

        // 2. Real Shadow-Casting 3D Lights
        //    A. Cool Silver-Sage Moon Backlight raking diagonally through the 3D cloister arches!
        var moonLight = new DirectionalLight3D
        {
            Name = "MoonDirectional",
            LightColor = new Color(0.66f, 0.85f, 0.72f),
            LightEnergy = 1.48f,
            ShadowEnabled = true,
            ShadowBias = 0.05f,
            ShadowNormalBias = 1.15f,
            ShadowOpacity = 0.94f,
            DirectionalShadowMaxDistance = 48.0f,
            DirectionalShadowBlendSplits = true
        };
        moonLight.LookAtFromPosition(new Vector3(-14.0f, 21.0f, -18.0f), new Vector3(12.0f, 0.0f, 0.0f), Vector3.Up);
        root.AddChild(moonLight);

        //    B. Subtle cool sky-bounce fill (no shadows) just to pick out carved normal bevels in deep shadow
        var bounceLight = new DirectionalLight3D
        {
            Name = "LunarSkyBounce",
            LightColor = new Color(0.36f, 0.54f, 0.62f),
            LightEnergy = 0.22f,
            ShadowEnabled = false
        };
        bounceLight.LookAtFromPosition(new Vector3(18.0f, 14.0f, 18.0f), new Vector3(12.0f, 1.5f, -3.0f), Vector3.Up);
        root.AddChild(bounceLight);

        // 3. Triplanar PBR Normal-Mapped Stylized Materials (ZERO UV stretching anywhere!)
        ShaderMaterial cobbleMat = MakePbrMat(
            "res://Vigil25DNext/Art/tex_wet_cobbles.png",
            "res://VigilCompare/Art/tex_wet_cobbles_normal.png",
            "res://VigilCompare/Art/tex_wet_cobbles_rough.png",
            new Vector2(0.46f, 0.46f), new Color(0.50f, 0.48f, 0.60f), moss: 0.34f, normalDepth: 1.95f, roughScale: 0.72f, wetness: 0.95f, grime: 0.35f);

        ShaderMaterial stoneMat = MakePbrMat(
            "res://Vigil25DNext/Art/tex_plum_stone.png",
            "res://VigilCompare/Art/tex_plum_stone_normal.png",
            "res://VigilCompare/Art/tex_plum_stone_rough.png",
            new Vector2(0.32f, 0.32f), new Color(0.46f, 0.43f, 0.56f), moss: 0.42f, normalDepth: 1.85f, roughScale: 0.88f, grime: 0.48f);

        ShaderMaterial darkStoneMat = MakePbrMat(
            "res://Vigil25DNext/Art/tex_plum_stone.png",
            "res://VigilCompare/Art/tex_plum_stone_normal.png",
            "res://VigilCompare/Art/tex_plum_stone_rough.png",
            new Vector2(0.30f, 0.30f), new Color(0.26f, 0.26f, 0.36f), moss: 0.32f, normalDepth: 1.75f, roughScale: 0.92f, grime: 0.54f);

        ShaderMaterial slateMat = MakePbrMat(
            "res://Vigil25DNext/Art/tex_slate_roof.png",
            "res://VigilCompare/Art/tex_slate_roof_normal.png",
            "res://VigilCompare/Art/tex_slate_roof_rough.png",
            new Vector2(0.48f, 0.48f), new Color(0.36f, 0.42f, 0.54f), moss: 0.22f, normalDepth: 1.70f, roughScale: 0.54f, wetness: 0.65f, grime: 0.36f);

        ShaderMaterial bronzeMat = MakePbrMat(
            "res://Vigil25DNext/Art/tex_antique_brass.png",
            "res://VigilCompare/Art/tex_antique_brass_normal.png",
            "res://VigilCompare/Art/tex_antique_brass_rough.png",
            new Vector2(0.65f, 0.65f), new Color(0.68f, 0.56f, 0.38f), moss: 0.08f, normalDepth: 1.50f, roughScale: 0.52f, metallic: 0.60f, grime: 0.25f);

        var ironMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.08f, 0.09f, 0.13f),
            Metallic = 0.72f,
            Roughness = 0.42f
        };
        var oakMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.18f, 0.12f, 0.09f),
            Roughness = 0.82f,
            NormalEnabled = true,
            NormalTexture = LoadTex("res://VigilCompare/Art/tex_plum_stone_normal.png"),
            NormalScale = 0.55f
        };
        var amberGlassMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.74f, 0.34f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.62f, 0.20f),
            EmissionEnergyMultiplier = 1.65f,
            Roughness = 0.22f
        };
        var lampGlassMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.80f, 0.42f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.68f, 0.24f),
            EmissionEnergyMultiplier = 2.05f,
            Roughness = 0.18f
        };
        var distantTowerMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.11f, 0.15f, 0.20f),
            Roughness = 0.94f
        };
        var distantPinlightMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.74f, 0.36f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.68f, 0.28f),
            EmissionEnergyMultiplier = 1.8f
        };

        // 4. Curved 3D Wet-Cobblestone Bridge Deck + Chamfered Coping + Under-Bridge Sculpted Viaduct Arches
        NextGenMeshBuffer deckBuf = CurveManifoldWarp3d.BuildCurvedTerrainStrip(
            curve, s0: 0.0, s1: curve.TotalLength, topY: 0.0, thickness: 0.56, zBack: -2.5, zFront: 2.05, segsPerMeter: 2);
        AddMesh(root, Vigil25DNextMeshUpload.ToArrayMesh(deckBuf), cobbleMat, "BridgeDeck3D");

        NextGenMeshBuffer frontCurb = CurveManifoldWarp3d.BuildCurvedTerrainStrip(
            curve, s0: 0.0, s1: curve.TotalLength, topY: 0.22, thickness: 0.36, zBack: 1.70, zFront: 2.16, segsPerMeter: 2);
        AddMesh(root, Vigil25DNextMeshUpload.ToArrayMesh(frontCurb), stoneMat, "FrontBridgeCurb3D");

        // Under-bridge thick masonry piers & sculpted Gothic viaduct arches
        GeneralPolygon2d underArchPoly = PolygonRelief2d.CreateGothicPointedArchSilhouette(width: 4.4, height: 5.2, pillarWidth: 0.92, archThickness: 0.85);
        ArrayMesh underArchMesh = Vigil25DNextMeshUpload.ToArrayMesh(BuildExtrudedArch3D(underArchPoly, depthZ: 3.8));
        for (double s = 2.0; s <= 26.2; s += 4.35)
        {
            PlaceOnCurve(root, underArchMesh, darkStoneMat, s, y: -5.45, zOff: -0.20, name: $"UnderBridgeArch_{s:F0}");
        }

        // 5. Real 3D Deep Vaulted Gothic Cloister Arcade (z = -2.3 .. -7.5 m — 5.2 m true recessed depth!)
        NextGenMeshBuffer cloisterFloor = CurveManifoldWarp3d.BuildCurvedTerrainStrip(
            curve, s0: 0.0, s1: curve.TotalLength, topY: -0.04, thickness: 0.65, zBack: -7.9, zFront: -2.3, segsPerMeter: 1);
        AddMesh(root, Vigil25DNextMeshUpload.ToArrayMesh(cloisterFloor), darkStoneMat, "CloisterGalleryFloor3D");

        GeneralPolygon2d frontArchPoly = PolygonRelief2d.CreateGothicPointedArchSilhouette(width: 4.55, height: 5.75, pillarWidth: 0.88, archThickness: 0.82);
        ArrayMesh frontArchMesh = Vigil25DNextMeshUpload.ToArrayMesh(BuildExtrudedArch3D(frontArchPoly, depthZ: 1.05));
        ArrayMesh rearArchMesh = Vigil25DNextMeshUpload.ToArrayMesh(BuildExtrudedArch3D(frontArchPoly, depthZ: 0.85));

        for (int i = 0; i < 4; i++)
        {
            double bayS = 4.6 + i * 4.45;
            PlaceOnCurve(root, frontArchMesh, stoneMat, bayS, y: -0.05, zOff: -2.55, name: $"CloisterFrontArch_{i}");
            PlaceOnCurve(root, rearArchMesh, darkStoneMat, bayS + 0.18, y: -0.05, zOff: -7.10, name: $"CloisterRearArch_{i}");

            // Sculpted stone keystone & Gothic corbel apex on each arch
            AddBoxOnCurve(root, bayS, y: 5.25, zOff: -1.96, new Vector3(0.36f, 0.54f, 0.24f), darkStoneMat, $"ArchKeystone_{i}");

            double pierS = bayS - 2.22;
            AddCloisterColumn3D(root, pierS, zOff: -2.02, stoneMat, darkStoneMat);

            // Real 3D transverse stone ceiling vault beam + weathered Gothic pinnacle/finial above piers!
            AddBoxOnCurve(root, pierS, y: 5.38, zOff: -4.85, new Vector3(0.55f, 0.62f, 5.4f), darkStoneMat, $"VaultRib_{i}");
            float merlonH = i == 1 ? 0.92f : (i == 2 ? 0.54f : 0.78f);
            AddBoxOnCurve(root, pierS, y: 5.82 + merlonH * 0.5f, zOff: -2.30, new Vector3(0.76f, merlonH, 0.58f), darkStoneMat, $"ParapetPier_{i}");
            if (i != 2)
            {
                var finial = new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.36f, Height = 0.62f, RadialSegments = 4 },
                    MaterialOverride = stoneMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.On
                };
                CurveFrame3d pf = curve.SampleAtArcLength(Math.Clamp(pierS, 0.0, curve.TotalLength));
                finial.GlobalTransform = new Transform3D(FrameBasis(pf) * Basis.FromEuler(new Vector3(0, Mathf.DegToRad(45.0f), 0)), ToGodot(pf.LocalToWorld(5.82 + merlonH + 0.30, -2.30)));
                root.AddChild(finial);
            }

            // Hanging wrought-iron censer chain inside alternate deep cloister bays
            if (i == 0 || i == 2)
            {
                AddBoxOnCurve(root, bayS, y: 4.10, zOff: -4.60, new Vector3(0.04f, 2.25f, 0.04f), ironMat, $"VaultChain_{i}");
                AddBoxOnCurve(root, bayS, y: 2.95, zOff: -4.60, new Vector3(0.24f, 0.34f, 0.24f), bronzeMat, $"VaultCenser_{i}");
            }

            // Soft volumetric moonlight god-ray slanting diagonally through open 3D cloister bays
            if (i == 0 || i == 1 || i == 2)
                AddGodRayShaft(root, bayS + 0.45, y: 2.8, zOff: -4.4, width: 2.6f, height: 7.2f, tiltDeg: -26.0f, intensity: i == 1 ? 0.24f : 0.17f);
        }
        AddCloisterColumn3D(root, 4.6 + 4 * 4.45 - 2.22, zOff: -2.02, stoneMat, darkStoneMat);

        // Broken ruined cloister cornice (stops low enough that moonlit sky & distant 3D spires crown the top of frame!)
        NextGenMeshBuffer arcadeRoof = CurveManifoldWarp3d.BuildCurvedTerrainStrip(
            curve, s0: 1.5, s1: 19.8, topY: 5.82, thickness: 0.38, zBack: -7.5, zFront: -2.0, segsPerMeter: 1);
        AddMesh(root, Vigil25DNextMeshUpload.ToArrayMesh(arcadeRoof), slateMat, "CloisterRoofSlab3D");

        // Recessed 3D Stone Crypt Steps descending into deep shadow behind Bay 1
        for (int st = 0; st < 6; st++)
        {
            AddBoxOnCurve(root, 9.05, y: -0.15 - st * 0.24, zOff: -3.5 - st * 0.48,
                new Vector3(2.8f, 0.24f, 0.56f), darkStoneMat, $"CryptStep_{st}");
        }

        // 6. Real 3D Oblique Receding Gothic Townhouse Wing (s = 20.3 m, angled 24° into -Z) + Right Courtyard Wall Continuation
        BuildObliqueGothicWing3D(root, s: 20.3, zOff: -4.3, yawDeg: -24.0f, stoneMat, darkStoneMat, slateMat, oakMat, amberGlassMat);
        // Dark masonry embankment wall + distant arch continuing past the townhouse so right edge NEVER drops into void!
        AddBoxOnCurve(root, 25.4, y: 2.4, zOff: -6.8, new Vector3(6.8f, 5.4f, 1.4f), darkStoneMat, "EastRetainingWall3D");
        PlaceOnCurve(root, rearArchMesh, darkStoneMat, 25.0, y: -0.05, zOff: -3.6, name: "EastCourtyardArch3D");

        // 7. Real 3D Wrought-Iron Spiked Bridge Railings (casts crisp real shadows across wet cobbles!)
        BuildWroughtIronRailing3D(root, s0: 13.6, s1: 18.6, zOff: 1.88, stoneMat, ironMat);
        BuildWroughtIronRailing3D(root, s0: 2.2, s1: 6.8, zOff: 1.88, stoneMat, ironMat);

        // 8. Real 3D Gothic Wrought-Iron Streetlamps + Real Shadow-Casting SpotLight3D!
        BuildStreetLamp3D(root, s: 8.6, zOff: -1.55, ironMat, bronzeMat, lampGlassMat, castShadows: true, lightEnergy: 11.8f);
        BuildStreetLamp3D(root, s: 17.8, zOff: -1.55, ironMat, bronzeMat, lampGlassMat, castShadows: false, lightEnergy: 7.4f);

        // 9. Real 3D Beveled Wooden Barrels & Crates grounded beside the cloister pier
        BuildBarrelsAndCrates3D(root, s: 15.1, zOff: -1.45, oakMat, ironMat);

        // 10. Sculpted Foreground 3D Dark Gothic Framing Piers (outside main alley frame so they frame edges cleanly!)
        AddForegroundPier3D(root, s: 5.2, zOff: 3.45, darkStoneMat, ironMat, isLeft: true);
        AddForegroundPier3D(root, s: 21.8, zOff: 3.50, darkStoneMat, ironMat, isLeft: false);

        // 11. Rich Layered Distant 3D Gothic Cathedral Spires, Viaduct Arches & Pinpoint Candlelit Windows in 3D Depth Fog!
        BuildDistantCathedral3D(root, distantTowerMat, distantPinlightMat, underArchMesh);

        // 12. Shared Grounded Lit Normal-Mapped Hunter Rig (balanced exposure, crisp silhouette, real shadows!)
        var (hunterRoot, hunterBody, hunterLantern) = BuildGroundedLitHunter(root);

        // 13. Soft Circular Glowing Dust Motes & Subtle Slanted Rain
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
            DustMotes = dustMotes,
            RainDrops = rainDrops
        };
    }

    private void AddCloisterColumn3D(Node3D parent, double s, double zOff, Material stoneMat, Material darkStoneMat)
    {
        AddBoxOnCurve(parent, s, y: 0.28, zOff: zOff, new Vector3(0.96f, 0.56f, 0.96f), darkStoneMat, $"ColPlinth_{s:F1}");
        AddBoxOnCurve(parent, s, y: 0.62, zOff: zOff, new Vector3(0.80f, 0.16f, 0.80f), stoneMat, $"ColBaseTrim_{s:F1}");
        var shaft = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.29f, BottomRadius = 0.32f, Height = 4.05f, RadialSegments = 8 },
            MaterialOverride = stoneMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        shaft.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(2.70, zOff)));
        parent.AddChild(shaft);
        AddBoxOnCurve(parent, s, y: 4.80, zOff: zOff, new Vector3(0.84f, 0.24f, 0.84f), stoneMat, $"ColCap1_{s:F1}");
        AddBoxOnCurve(parent, s, y: 5.02, zOff: zOff, new Vector3(1.04f, 0.22f, 1.04f), darkStoneMat, $"ColCap2_{s:F1}");
    }

    private void BuildObliqueGothicWing3D(Node3D parent, double s, double zOff, float yawDeg,
        Material stoneMat, Material darkStoneMat, Material slateMat, Material oakMat, Material amberGlassMat)
    {
        var wing = new Node3D { Name = "ObliqueGothicTownhouse3D" };
        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        Basis b = FrameBasis(f) * Basis.FromEuler(new Vector3(0, Mathf.DegToRad(yawDeg), 0));
        wing.GlobalTransform = new Transform3D(b, ToGodot(f.LocalToWorld(0.0, zOff)));
        parent.AddChild(wing);

        // Main 3D stone masonry body + projecting corner buttresses + overhanging upper timber jetty
        AddLocalBox(wing, new Vector3(0, 3.8f, 0), new Vector3(6.2f, 7.6f, 4.4f), stoneMat);
        AddLocalBox(wing, new Vector3(-3.0f, 3.6f, 2.25f), new Vector3(0.65f, 7.2f, 0.55f), darkStoneMat);
        AddLocalBox(wing, new Vector3(+3.0f, 3.6f, 2.25f), new Vector3(0.65f, 7.2f, 0.55f), darkStoneMat);
        // Timber corbel stringcourses (Fachwerk Gothic overhang)
        AddLocalBox(wing, new Vector3(0, 4.1f, 2.30f), new Vector3(6.6f, 0.26f, 0.44f), oakMat);
        AddLocalBox(wing, new Vector3(0, 7.55f, 2.25f), new Vector3(6.8f, 0.34f, 0.58f), darkStoneMat);
        for (float bx = -2.4f; bx <= 2.45f; bx += 1.2f)
            AddLocalBox(wing, new Vector3(bx, 3.85f, 2.34f), new Vector3(0.22f, 0.38f, 0.36f), oakMat);

        // Steep pitched wet slate gable roof + tall stone chimney stack
        var roofFront = AddLocalBox(wing, new Vector3(0, 9.2f, 1.25f), new Vector3(6.9f, 0.35f, 3.9f), slateMat);
        roofFront.Rotation = new Vector3(Mathf.DegToRad(46.0f), 0, 0);
        var roofBack = AddLocalBox(wing, new Vector3(0, 9.2f, -1.25f), new Vector3(6.9f, 0.35f, 3.9f), slateMat);
        roofBack.Rotation = new Vector3(Mathf.DegToRad(-46.0f), 0, 0);
        AddLocalBox(wing, new Vector3(1.8f, 10.7f, -0.4f), new Vector3(0.85f, 2.7f, 0.85f), darkStoneMat);

        // Recessed Gothic candlelit leaded windows with detailed mullions & stone hood moldings
        foreach (float wx in new[] { -1.35f, +1.25f })
        {
            foreach (float wy in new[] { 2.35f, 5.55f })
            {
                AddLocalBox(wing, new Vector3(wx, wy - 0.96f, 2.34f), new Vector3(1.48f, 0.22f, 0.38f), darkStoneMat);
                AddLocalBox(wing, new Vector3(wx - 0.62f, wy, 2.28f), new Vector3(0.22f, 1.88f, 0.28f), darkStoneMat);
                AddLocalBox(wing, new Vector3(wx + 0.62f, wy, 2.28f), new Vector3(0.22f, 1.88f, 0.28f), darkStoneMat);
                AddLocalBox(wing, new Vector3(wx, wy + 0.94f, 2.32f), new Vector3(1.56f, 0.24f, 0.36f), darkStoneMat);
                // Warm amber candlelit leaded glass (subtle warm glow, NOT blown-out flat white!)
                AddLocalBox(wing, new Vector3(wx, wy, 2.18f), new Vector3(1.06f, 1.66f, 0.08f), amberGlassMat, castShadow: false);
                // 3-pane Gothic vertical & transom wood mullions
                AddLocalBox(wing, new Vector3(wx - 0.22f, wy, 2.25f), new Vector3(0.06f, 1.70f, 0.08f), oakMat);
                AddLocalBox(wing, new Vector3(wx + 0.22f, wy, 2.25f), new Vector3(0.06f, 1.70f, 0.08f), oakMat);
                AddLocalBox(wing, new Vector3(wx, wy + 0.34f, 2.25f), new Vector3(1.10f, 0.07f, 0.08f), oakMat);
                AddLocalBox(wing, new Vector3(wx, wy - 0.22f, 2.25f), new Vector3(1.10f, 0.07f, 0.08f), oakMat);
            }
        }

        // Warm interior candle spill onto oblique stonework & wet cobbles
        var winLight = new OmniLight3D
        {
            Position = new Vector3(-0.6f, 2.5f, 3.2f),
            LightColor = new Color(1.0f, 0.64f, 0.22f),
            LightEnergy = 3.2f,
            OmniRange = 9.0f,
            ShadowEnabled = false
        };
        wing.AddChild(winLight);
    }

    private void BuildWroughtIronRailing3D(Node3D parent, double s0, double s1, double zOff, Material stoneMat, Material ironMat)
    {
        foreach (double ps in new[] { s0, s1 })
        {
            AddBoxOnCurve(parent, ps, y: 0.72, zOff: zOff, new Vector3(0.46f, 1.44f, 0.46f), stoneMat, $"FencePost_{ps:F1}");
            AddBoxOnCurve(parent, ps, y: 1.50, zOff: zOff, new Vector3(0.56f, 0.16f, 0.56f), stoneMat, $"FenceCap_{ps:F1}");
        }
        double midS = 0.5 * (s0 + s1);
        float span = (float)(s1 - s0);
        AddBoxOnCurve(parent, midS, y: 1.24, zOff: zOff, new Vector3(span, 0.06f, 0.06f), ironMat, $"RailTop_{s0:F0}");
        AddBoxOnCurve(parent, midS, y: 0.36, zOff: zOff, new Vector3(span, 0.06f, 0.06f), ironMat, $"RailBot_{s0:F0}");

        int count = Math.Max(4, (int)(span / 0.28f));
        for (int i = 1; i < count; i++)
        {
            double ps = s0 + span * i / count;
            AddBoxOnCurve(parent, ps, y: 0.88, zOff: zOff, new Vector3(0.038f, 1.24f, 0.038f), ironMat, $"Picket_{ps:F2}");
        }
    }

    private void BuildStreetLamp3D(Node3D parent, double s, double zOff, Material ironMat, Material bronzeMat, Material glassMat, bool castShadows, float lightEnergy)
    {
        var lamp = new Node3D { Name = $"StreetLamp3D_{s:F1}" };
        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        lamp.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(0.0, zOff)));
        parent.AddChild(lamp);

        // Stepped iron base + tapered fluted pole + bronze lantern cage with corner bars + pointed spire
        AddLocalBox(lamp, new Vector3(0, 0.26f, 0), new Vector3(0.42f, 0.52f, 0.42f), ironMat);
        AddLocalBox(lamp, new Vector3(0, 0.58f, 0), new Vector3(0.30f, 0.14f, 0.30f), bronzeMat);
        var pole = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.052f, BottomRadius = 0.095f, Height = 3.05f, RadialSegments = 8 },
            MaterialOverride = ironMat,
            Position = new Vector3(0, 2.08f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        lamp.AddChild(pole);
        // Crossbar bracket
        AddLocalBox(lamp, new Vector3(0, 3.38f, 0), new Vector3(0.56f, 0.05f, 0.05f), ironMat);
        AddLocalBox(lamp, new Vector3(0, 3.60f, 0), new Vector3(0.36f, 0.08f, 0.36f), bronzeMat);
        AddLocalBox(lamp, new Vector3(0, 4.20f, 0), new Vector3(0.46f, 0.12f, 0.46f), bronzeMat);
        var spire = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.01f, BottomRadius = 0.22f, Height = 0.38f, RadialSegments = 6 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0, 4.44f, 0)
        };
        lamp.AddChild(spire);
        // Lantern corner iron bars framing the warm glowing glass
        foreach (float cx in new[] { -0.15f, 0.15f })
            foreach (float cz in new[] { -0.15f, 0.15f })
                AddLocalBox(lamp, new Vector3(cx, 3.90f, cz), new Vector3(0.032f, 0.56f, 0.032f), ironMat, castShadow: false);
        AddLocalBox(lamp, new Vector3(0, 3.90f, 0), new Vector3(0.24f, 0.48f, 0.24f), glassMat, castShadow: false);

        var spot = new SpotLight3D
        {
            Position = new Vector3(0, 3.55f, 0.14f),
            Rotation = new Vector3(Mathf.DegToRad(-82.0f), 0, 0),
            LightColor = new Color(1.0f, 0.66f, 0.24f),
            LightEnergy = lightEnergy,
            SpotRange = 13.0f,
            SpotAngle = 52.0f,
            SpotAttenuation = 1.20f,
            ShadowEnabled = castShadows,
            ShadowBias = 0.06f
        };
        lamp.AddChild(spot);

        // Soft warm radial bloom halo + subtle downward warm light cone
        var haloMat = new ShaderMaterial { Shader = godrayShader };
        haloMat.SetShaderParameter("ray_color", new Color(1.0f, 0.68f, 0.24f));
        haloMat.SetShaderParameter("intensity", 0.46f);
        haloMat.SetShaderParameter("radial_mode", 1.0f);
        lamp.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.6f, 2.6f) },
            MaterialOverride = haloMat,
            Position = new Vector3(0, 3.90f, 0.22f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var coneMat = new ShaderMaterial { Shader = godrayShader };
        coneMat.SetShaderParameter("ray_color", new Color(1.0f, 0.66f, 0.22f));
        coneMat.SetShaderParameter("intensity", 0.14f);
        coneMat.SetShaderParameter("radial_mode", 0.0f);
        lamp.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.8f, 3.6f) },
            MaterialOverride = coneMat,
            Position = new Vector3(0, 1.95f, 0.18f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private void BuildBarrelsAndCrates3D(Node3D parent, double s, double zOff, Material oakMat, Material ironMat)
    {
        var g = new Node3D { Name = "Props3D" };
        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        g.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(0.0, zOff)));
        parent.AddChild(g);

        foreach (var (bx, bz, h) in new[] { (-0.42f, 0.0f, 0.98f), (0.36f, -0.22f, 0.92f) })
        {
            g.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.30f, BottomRadius = 0.30f, Height = h, RadialSegments = 12 },
                MaterialOverride = oakMat,
                Position = new Vector3(bx, h * 0.5f, bz),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
            foreach (float hy in new[] { 0.22f, h - 0.20f })
            {
                g.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.312f, BottomRadius = 0.312f, Height = 0.06f, RadialSegments = 12 },
                    MaterialOverride = ironMat,
                    Position = new Vector3(bx, hy, bz)
                });
            }
        }
        var crate = AddLocalBox(g, new Vector3(0.75f, 0.34f, 0.26f), new Vector3(0.68f, 0.68f, 0.68f), oakMat);
        crate.Rotation = new Vector3(0, Mathf.DegToRad(22.0f), 0);
    }

    private void AddForegroundPier3D(Node3D parent, double s, double zOff, Material darkStoneMat, Material ironMat, bool isLeft)
    {
        // Stepped Gothic buttress framing pier (NOT a raw slab box!)
        AddBoxOnCurve(parent, s, y: 2.6, zOff: zOff, new Vector3(0.95f, 7.6f, 0.95f), darkStoneMat, isLeft ? "FgPierLeft3D" : "FgPierRight3D");
        AddBoxOnCurve(parent, s + (isLeft ? 0.35 : -0.35), y: 5.5, zOff: zOff, new Vector3(1.25f, 0.42f, 1.15f), darkStoneMat, isLeft ? "FgCorniceLeft3D" : "FgCorniceRight3D");
        AddBoxOnCurve(parent, s + (isLeft ? 0.65 : -0.65), y: 4.4, zOff: zOff, new Vector3(0.05f, 2.6f, 0.05f), ironMat, isLeft ? "FgChainLeft3D" : "FgChainRight3D");
    }

    private void BuildDistantCathedral3D(Node3D parent, Material towerMat, Material pinlightMat, ArrayMesh viaductArchMesh)
    {
        // Layered distant 3D Gothic viaduct + cathedral skyline receding across Z = -13..-26 m
        // Eliminates ALL empty horizon gaps and shows off Godot's real 3D Depth Fog!
        for (double s = 0.5; s <= 26.5; s += 4.35)
        {
            PlaceOnCurve(parent, viaductArchMesh, towerMat, s, y: -1.8, zOff: -14.2, name: $"DistantViaductArch_{s:F0}");
        }

        var specs = new (double S, double Z, float W, float H, float SpireH, bool HasPinlights)[]
        {
            (1.5, -18.5, 2.8f, 8.2f, 4.4f, true),
            (5.4, -21.0, 3.2f, 9.4f, 5.2f, true),
            (9.2, -24.0, 3.8f, 10.6f, 6.2f, true),
            (12.6, -19.5, 2.4f, 7.6f, 4.0f, false),
            (15.8, -22.5, 3.4f, 9.8f, 5.6f, true),
            (19.5, -24.5, 3.6f, 9.4f, 5.2f, true),
            (23.6, -19.0, 3.0f, 8.6f, 4.6f, true),
            (26.8, -21.5, 3.2f, 9.0f, 4.8f, false)
        };
        for (int i = 0; i < specs.Length; i++)
        {
            var sp = specs[i];
            CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(sp.S, 0.0, curve.TotalLength));
            var t = new Node3D { Name = $"DistantCathedral3D_{i}" };
            t.GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(-4.2, sp.Z)));
            parent.AddChild(t);

            AddLocalBox(t, new Vector3(0, sp.H * 0.5f, 0), new Vector3(sp.W, sp.H, sp.W), towerMat, castShadow: false);
            var cone = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = sp.W * 0.44f, Height = sp.SpireH, RadialSegments = 4 },
                MaterialOverride = towerMat,
                Position = new Vector3(0, sp.H + sp.SpireH * 0.5f, 0),
                Rotation = new Vector3(0, Mathf.DegToRad(45.0f), 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            t.AddChild(cone);

            if (sp.HasPinlights)
            {
                AddLocalBox(t, new Vector3(-sp.W * 0.16f, sp.H * 0.64f, sp.W * 0.52f), new Vector3(0.28f, 0.72f, 0.06f), pinlightMat, castShadow: false);
                AddLocalBox(t, new Vector3(+sp.W * 0.16f, sp.H * 0.64f, sp.W * 0.52f), new Vector3(0.28f, 0.72f, 0.06f), pinlightMat, castShadow: false);
            }
        }
    }

    private void AddGodRayShaft(Node3D parent, double s, double y, double zOff, float width, float height, float tiltDeg, float intensity)
    {
        var mat = new ShaderMaterial { Shader = godrayShader };
        mat.SetShaderParameter("ray_color", new Color(0.68f, 0.86f, 0.70f));
        mat.SetShaderParameter("intensity", intensity);
        mat.SetShaderParameter("radial_mode", 0.0f);

        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        Basis b = FrameBasis(f) * Basis.FromEuler(new Vector3(0, 0, Mathf.DegToRad(tiltDeg)));
        var mi = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(width, height) },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        mi.GlobalTransform = new Transform3D(b, ToGodot(f.LocalToWorld(y, zOff)));
        parent.AddChild(mi);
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
        mat.SetShaderParameter("self_illuminate", 0.05f);
        mat.SetShaderParameter("emissive_warm_boost", 0.45f);
        mat.SetShaderParameter("rim_strength", 0.34f);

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
        haloMat.SetShaderParameter("intensity", 0.44f);
        haloMat.SetShaderParameter("radial_mode", 1.0f);
        hBody.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.85f, 1.85f) },
            MaterialOverride = haloMat,
            Position = new Vector3(0.45f, 1.18f, 0.12f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // REAL Shadow-Casting Moving Hunter Lantern OmniLight3D (warm amber, balanced so Hunter stays crisp!)
        var lantern = new OmniLight3D
        {
            Name = "HunterLanternOmni",
            Position = new Vector3(0.48f, 1.32f, 0.62f),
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
        moteMat.SetShaderParameter("mote_color", new Color(1.0f, 0.86f, 0.50f));
        moteMat.SetShaderParameter("intensity", 0.85f);
        var moteMesh = new QuadMesh { Size = new Vector2(0.14f, 0.14f) };
        var rng = new Random(101);
        for (int i = 0; i < 38; i++)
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
            AlbedoColor = new Color(0.76f, 0.90f, 0.80f, 0.16f),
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

    private static NextGenMeshBuffer BuildExtrudedArch3D(GeneralPolygon2d archPoly, double depthZ)
    {
        NextGenMeshBuffer front = G3ParallaxBridge.BuildCurvedBevelRelief(
            archPoly, bevelWidth: 0.18, height: 0.22, profileSteps: 3, profile: ReliefBevelProfile.QuarterCircle, uvScale: 0.42);
        var buf = new NextGenMeshBuffer();
        double halfZ = depthZ * 0.5;

        for (int i = 0; i < front.VertexCount; i++)
        {
            Vector3d p = front.Positions[i];
            buf.AddVertex(new Vector3d(p.x, p.y, p.z + halfZ), front.Normals[i], front.Uvs[i], front.Colors[i]);
        }
        for (int i = 0; i + 2 < front.Indices.Count; i += 3)
            buf.AddTriangle(front.Indices[i], front.Indices[i + 1], front.Indices[i + 2]);

        int backOff = buf.VertexCount;
        for (int i = 0; i < front.VertexCount; i++)
        {
            Vector3d p = front.Positions[i];
            Vector3d n = front.Normals[i];
            buf.AddVertex(new Vector3d(p.x, p.y, -p.z - halfZ), new Vector3d(n.x, n.y, -n.z), front.Uvs[i], front.Colors[i]);
        }
        for (int i = 0; i + 2 < front.Indices.Count; i += 3)
            buf.AddTriangle(backOff + front.Indices[i], backOff + front.Indices[i + 2], backOff + front.Indices[i + 1]);

        void ExtrudeLoop(Polygon2d loop, bool invertNormal)
        {
            int n = loop.VertexCount;
            double accU = 0.0;
            for (int i = 0; i < n; i++)
            {
                Vector2d a = loop[i];
                Vector2d b = loop[(i + 1) % n];
                Vector2d e = b - a;
                double len = e.Length;
                if (len < 1e-6) continue;
                Vector3d sideN = invertNormal
                    ? new Vector3d(-e.y / len, e.x / len, 0.0)
                    : new Vector3d(e.y / len, -e.x / len, 0.0);
                int idx = buf.VertexCount;
                buf.AddVertex(new Vector3d(a.x, a.y, +halfZ), sideN, new Vector2d(accU * 0.42, 0.0), new Vector4f(0.45f, 0, 0, 1));
                buf.AddVertex(new Vector3d(b.x, b.y, +halfZ), sideN, new Vector2d((accU + len) * 0.42, 0.0), new Vector4f(0.45f, 0, 0, 1));
                buf.AddVertex(new Vector3d(b.x, b.y, -halfZ), sideN, new Vector2d((accU + len) * 0.42, depthZ * 0.42), new Vector4f(0.72f, 0, 0, 1));
                buf.AddVertex(new Vector3d(a.x, a.y, -halfZ), sideN, new Vector2d(accU * 0.42, depthZ * 0.42), new Vector4f(0.72f, 0, 0, 1));
                if (invertNormal)
                    buf.AddQuad(idx, idx + 3, idx + 2, idx + 1);
                else
                    buf.AddQuad(idx, idx + 1, idx + 2, idx + 3);
                accU += len;
            }
        }
        ExtrudeLoop(archPoly.Outer, invertNormal: false);
        foreach (var h in archPoly.Holes)
            ExtrudeLoop(h, invertNormal: true);
        return buf;
    }

    private ShaderMaterial MakePbrMat(string albedo, string normal, string rough, Vector2 uvScale, Color tint,
        float moss = 0.30f, float normalDepth = 1.65f, float roughScale = 0.85f, float metallic = 0.04f, float wetness = 0.0f, float grime = 0.42f)
    {
        var m = new ShaderMaterial { Shader = dioramaShader };
        m.SetShaderParameter("albedo_tex", LoadTex(albedo));
        m.SetShaderParameter("normal_tex", LoadTex(normal));
        m.SetShaderParameter("roughness_tex", LoadTex(rough));
        m.SetShaderParameter("uv_scale", uvScale);
        m.SetShaderParameter("base_tint", tint);
        m.SetShaderParameter("moss_strength", moss);
        m.SetShaderParameter("normal_depth", normalDepth);
        m.SetShaderParameter("roughness_scale", roughScale);
        m.SetShaderParameter("metallic_val", metallic);
        m.SetShaderParameter("wetness", wetness);
        m.SetShaderParameter("grime_strength", grime);
        m.SetShaderParameter("use_triplanar", 1.0f);
        return m;
    }

    private MeshInstance3D AddMesh(Node3D parent, ArrayMesh mesh, Material mat, string name)
    {
        var mi = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        parent.AddChild(mi);
        return mi;
    }

    private MeshInstance3D PlaceOnCurve(Node3D parent, Mesh mesh, Material mat, double s, double y, double zOff, string name)
    {
        CurveFrame3d f = curve.SampleAtArcLength(Math.Clamp(s, 0.0, curve.TotalLength));
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            GlobalTransform = new Transform3D(FrameBasis(f), ToGodot(f.LocalToWorld(y, zOff)))
        };
        parent.AddChild(mi);
        return mi;
    }

    private MeshInstance3D AddBoxOnCurve(Node3D parent, double s, double y, double zOff, Vector3 size, Material mat, string name)
    {
        return PlaceOnCurve(parent, new BoxMesh { Size = size }, mat, s, y, zOff, name);
    }

    private static MeshInstance3D AddLocalBox(Node3D parent, Vector3 pos, Vector3 size, Material mat, bool castShadow = true)
    {
        var mi = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat,
            Position = pos,
            CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(mi);
        return mi;
    }

    private static Vector3 ToGodot(Vector3d v) => new((float)v.x, (float)v.y, (float)v.z);
    private static Basis FrameBasis(CurveFrame3d f) => new(ToGodot(f.Tangent), ToGodot(f.Up), ToGodot(f.Side));
}
