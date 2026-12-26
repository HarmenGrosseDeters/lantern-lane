using Godot;
using g3;
using LanternLane.Vigil.Core.Vigil25D;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Vigil25D;

/// <summary>
/// Playable 2.5D Ori-style layered parallax vertical slice for Vigil:
/// Street Approach (0..26 m) -> Entrance Hall (26..52 m) -> Shattered Conservatory (52..78 m).
/// Uses a narrow-FOV (30 deg) perspective Camera3D across 18+ depth planes, hand-painted Gothic character
/// &amp; architecture cutouts, dynamic world-space amber lantern lighting shared across shaders, GPU wind sway,
/// volumetric god-rays, and Bloodborne-inspired trick-weapon combat.
/// CLI: --vigil25d [--zone=0|1|2] [--form=sabre|staff] [--seed=N] [--shot=file.png] [--at=N] [--smoke=file.txt] [--quiet]
/// </summary>
public sealed partial class Vigil25DScene : Node3D
{
    private const float CamFov = 30.0f;
    private const float CamZ = 16.5f;

    private Vigil25DSim sim = null!;
    private Camera3D cam = null!;
    private Vigil25DHud hud = null!;
    private DuelSounds sounds = null!;
    private OmniLight3D lanternLight = null!;
    private Node3D worldRoot = null!, actorRoot = null!, fxRoot = null!;

    // Shaders & dynamic materials updated each frame with lantern_pos / lantern_energy / hunter_pos
    private Shader cardShader = null!, terrainBodyShader = null!, terrainRibbonShader = null!, godrayShader = null!, softLightShader = null!, mistShader = null!;
    private readonly List<ShaderMaterial> lanternMaterials = new();
    private readonly List<ShaderMaterial> cutawayMaterials = new();
    private readonly List<(Node3D Node, float Speed)> spinningGears = new();
    private readonly Dictionary<string, Texture2D> texCache = new();

    // Painterly 2.5D Hunter rig
    private Node3D hunterNode = null!, hunterBody = null!, lanternPivot = null!;
    private MeshInstance3D sabreSprite = null!, staffSprite = null!;
    private ShaderMaterial sabreMat = null!, staffMat = null!;
    private MeshInstance3D parryCone = null!, slashArc = null!, lanternHalo = null!, hunterShadow = null!;
    private readonly MeshInstance3D[] chargeOrbs = new MeshInstance3D[Vigil25DSim.MaxCharge];
    private readonly MeshInstance3D[] rallyEmbers = new MeshInstance3D[4];

    // Painterly 2.5D Enemies, Orbs, Rain, Dust, Burst sparks
    private readonly Dictionary<int, EnemyVisual> enemyVisuals = new();
    private readonly List<MeshInstance3D> orbPool = new();
    private readonly List<(MeshInstance3D Mesh, float BaseX, float BaseY, float Z, float Speed, float Phase)> rainDrops = new();
    private readonly List<(MeshInstance3D Mesh, float BaseX, float BaseY, float Z, float Phase)> dustMotes = new();
    private readonly List<BurstSpark> sparks = new();

    // Camera & feel state
    private float camX = 8.9f, camY = 2.65f, shakeAmt;
    private double accumulator, slashFlash, parryFlash, animTime;
    private int steps, shotAt = 24;
    private uint seed = 1;
    private Vigil25DZone startZone = Vigil25DZone.StreetApproach;
    private bool startStaff;
    private string? shotPath, smokePath;
    private bool quiet, shotSaved, quitQueued;
    private bool holdLmb, holdRmb;
    private bool pressJump, pressDash, pressStrike, pressParry, pressTransform;

    private sealed class EnemyVisual
    {
        public Node3D Root = null!;
        public Node3D Body = null!;
        public MeshInstance3D Sprite = null!;
        public ShaderMaterial SpriteMat = null!;
        public MeshInstance3D TelegraphRing = null!;
        public StandardMaterial3D TeleMat = null!;
        public MeshInstance3D? CenserGlow;
        public readonly List<MeshInstance3D> HpPips = new();
    }

    private sealed class BurstSpark
    {
        public MeshInstance3D Mesh = null!;
        public Vector3 Vel;
        public float Age, Life;
    }

    public override void _Ready()
    {
        ParseArgs();
        LoadShaders();
        SetupEnvironmentAndCamera();

        sounds = new DuelSounds();
        AddChild(sounds);

        worldRoot = new Node3D { Name = "World25D" };
        actorRoot = new Node3D { Name = "Actors25D" };
        fxRoot = new Node3D { Name = "Fx25D" };
        AddChild(worldRoot);
        AddChild(actorRoot);
        AddChild(fxRoot);

        var hudLayer = new CanvasLayer();
        AddChild(hudLayer);
        hud = new Vigil25DHud { Quiet = quiet };
        hudLayer.AddChild(hud);

        BuildSimAndWorld();

        if (!string.IsNullOrEmpty(smokePath))
            RunSmokeAndQuit();
    }

    private void ParseArgs()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--zone="))
            {
                int z = Math.Clamp(int.Parse(a[7..]), 0, 2);
                startZone = (Vigil25DZone)z;
            }
            else if (a == "--form=staff") startStaff = true;
            else if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            else if (a.StartsWith("--shot=")) shotPath = a[7..];
            else if (a.StartsWith("--at=")) shotAt = Math.Max(4, int.Parse(a[5..]));
            else if (a.StartsWith("--smoke=")) smokePath = a[8..];
            else if (a == "--quiet") quiet = true;
        }
    }

    private void LoadShaders()
    {
        cardShader = GD.Load<Shader>("res://Vigil25D/Shaders/parallax_card.gdshader");
        terrainBodyShader = GD.Load<Shader>("res://Vigil25D/Shaders/terrain_body.gdshader");
        terrainRibbonShader = GD.Load<Shader>("res://Vigil25D/Shaders/terrain_ribbon.gdshader");
        godrayShader = GD.Load<Shader>("res://Vigil25D/Shaders/godray_shaft.gdshader");
        softLightShader = GD.Load<Shader>("res://Vigil25D/Shaders/lantern_soft_light.gdshader");
        mistShader = GD.Load<Shader>("res://Vigil25D/Shaders/mist_band.gdshader");
    }

    private Texture2D LoadTex(string path)
    {
        if (texCache.TryGetValue(path, out var t)) return t;
        t = GD.Load<Texture2D>(path);
        texCache[path] = t;
        return t;
    }

    private void SetupEnvironmentAndCamera()
    {
        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.56f, 0.62f, 0.43f), // Vigil misty yellow-green sky behind far spires
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.56f, 0.62f, 0.48f),
            AmbientLightEnergy = 0.72f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
            GlowEnabled = true,
            GlowIntensity = 0.62f,
            GlowStrength = 0.90f,
            GlowBloom = 0.16f,
            GlowHdrThreshold = 0.90f
        };
        AddChild(new WorldEnvironment { Environment = env });

        var moon = new DirectionalLight3D
        {
            LightColor = new Color(0.76f, 0.84f, 0.64f),
            LightEnergy = 0.95f,
            ShadowEnabled = false
        };
        moon.RotationDegrees = new Vector3(-34, -22, 0);
        AddChild(moon);

        lanternLight = new OmniLight3D
        {
            LightColor = new Color(1.0f, 0.68f, 0.28f),
            LightEnergy = 3.2f,
            OmniRange = 9.5f,
            OmniAttenuation = 1.3f
        };
        AddChild(lanternLight);

        cam = new Camera3D
        {
            Fov = CamFov,
            Near = 0.3f,
            Far = 120.0f,
            Current = true
        };
        AddChild(cam);
    }

    private void BuildSimAndWorld()
    {
        sim = new Vigil25DSim(seed);
        if (startZone != Vigil25DZone.StreetApproach)
            sim.TeleportToZone(startZone);
        if (startStaff)
            sim.Step(new Input25D(0, false, false, false, false, Transform: true));

        hud.Sim = sim;
        hud.ShowZone(Vigil25DSim.ZoneTitle(sim.CurrentZone), 3.2);

        ClearNode(worldRoot);
        ClearNode(actorRoot);
        ClearNode(fxRoot);
        lanternMaterials.Clear();
        cutawayMaterials.Clear();
        spinningGears.Clear();
        enemyVisuals.Clear();
        orbPool.Clear();
        rainDrops.Clear();
        dustMotes.Clear();
        sparks.Clear();

        BuildParallaxWorld();
        BuildPlayableTerrain();
        BuildHunterVisual();
        BuildEnemyVisuals();
        BuildAtmosphereParticles();

        camX = Math.Clamp((float)sim.Hunter.x + sim.Facing * 1.45f, 7.8f, 70.2f);
        camY = (float)sim.Hunter.y + 2.65f;
        SyncVisuals(0);
    }

    private static void ClearNode(Node n)
    {
        foreach (var c in n.GetChildren())
        {
            n.RemoveChild(c);
            c.QueueFree();
        }
    }

    // -------------------------------------------------------------------------
    // 22-LAYER ORI-STYLE 2.5D PARALLAX WORLD (Street -> Hall -> Conservatory)
    // True Ori Value Hierarchy: luminous misty sky -> backlit silhouetted gables
    // -> drifting inter-plane mist -> moody violet shadow stone -> glowing amber lantern!
    // -------------------------------------------------------------------------
    private void BuildParallaxWorld()
    {
        // Depth Plane 1 (z = -36 m): Far luminous misty Gothic cathedral spires panorama
        for (int i = 0; i < 4; i++)
        {
            AddCard("Vigil25D/Art/skyline_far_spires.png",
                x: -10f + i * 44.0f, y: -3.0f, z: -36.0f, width: 44.5f, height: 25.0f,
                tint: new Color(1.02f, 1.06f, 0.90f), fogAmount: 0.24f, rimGlow: 0.25f, lanternReceive: 0.0f,
                painterlySoften: 0.72f, renderPriority: -40);
        }

        // Drifting luminous yellow-green sky mist rising behind the mid-distance gables (z = -24 m)
        AddMistBand(x0: -12f, x1: 96f, y0: -2.0f, y1: 15.0f, z: -24.0f,
            opacity: 0.44f, driftSpeed: 0.025f, noiseScale: 0.75f, priority: -34);

        // Depth Plane 2 (z = -18 m): Mid-distant Victorian Gothic mansard gables — dreamy backlit Ori silhouettes!
        for (int i = 0; i < 5; i++)
        {
            AddCard("Vigil25D/Art/skyline_mid_gables.png",
                x: -6f + i * 28.0f, y: -3.2f, z: -18.0f, width: 28.6f, height: 16.1f,
                tint: new Color(0.32f, 0.35f, 0.44f), fogAmount: 0.42f, rimGlow: 0.75f, lanternReceive: 0.03f,
                painterlySoften: 0.78f, renderPriority: -28);
        }

        // Drifting ethereal mist veil between distant skyline & open Street / Conservatory zones (z = -10.5 m)
        AddMistBand(x0: -4f, x1: 27f, y0: -1.5f, y1: 9.5f, z: -10.5f,
            opacity: 0.38f, driftSpeed: 0.042f, noiseScale: 1.15f, priority: -22);
        AddMistBand(x0: 51f, x1: 84f, y0: -1.5f, y1: 10.5f, z: -10.5f,
            opacity: 0.36f, driftSpeed: -0.038f, noiseScale: 1.10f, priority: -22);

        // =====================================================================
        // ZONE A: RAIN-SLICK STREET APPROACH (x = 0 .. 26 m)
        // =====================================================================
        // Looming outer Gothic villa stone wall rising behind the right half of the street (x = 18..26.8 m)
        AddStoneBackdrop(x0: 18.0f, x1: 26.8f, y0: -2.0f, y1: 10.5f, z: -7.5f,
            tint: new Color(0.20f, 0.17f, 0.27f), fogAmount: 0.24f, renderPriority: -16);
        AddCard("Vigil25D/Art/hall_lancet_stained.png",
            x: 22.0f, y: 2.0f, z: -7.1f, width: 3.1f, height: 5.56f,
            tint: new Color(1.06f, 1.12f, 0.90f), fogAmount: 0.10f, rimGlow: 0.45f, lanternReceive: 0.3f,
            painterlySoften: 0.45f, renderPriority: -14);
        AddMoonBloom(x: 22.0f, y: 4.9f, z: -6.9f, size: 6.4f, intensity: 0.34f, priority: -13);

        // Diagonal multi-streak volumetric moonlight beams cutting across the rain-slick street
        AddGodRay(topX: 3.8f, topY: 9.8f, topW: 3.4f, shiftX: 4.0f, lenY: 11.4f, botW: 5.8f, z: -4.8f, intensity: 0.42f, priority: -9);
        AddGodRay(topX: 11.2f, topY: 9.8f, topW: 3.8f, shiftX: 4.2f, lenY: 11.4f, botW: 6.2f, z: -4.5f, intensity: 0.46f, priority: -9);

        // Creeping low street fog drifting right behind the iron fence & mossy stone well (z = -3.9 m)
        AddMistBand(x0: -2f, x1: 26.5f, y0: -0.6f, y1: 4.8f, z: -3.9f,
            opacity: 0.32f, driftSpeed: 0.055f, noiseScale: 1.55f, priority: -8);

        // Continuous wrought-iron spiked Gothic fence — moody backlit shadow silhouette catching amber lantern!
        for (int i = 0; i < 6; i++)
        {
            float fx = 1.6f + i * 3.7f;
            AddCard("Vigil25D/Art/prop_iron_fence.png",
                x: fx, y: -0.15f, z: -3.2f, width: 3.9f, height: 3.29f,
                tint: new Color(0.46f, 0.44f, 0.56f), fogAmount: 0.16f, rimGlow: 0.58f, lanternReceive: 1.45f,
                painterlySoften: 0.65f, renderPriority: -6);
        }

        // Mossy creepers & storm-blown street weeds hugging the iron fence
        AddCard("Vigil25D/Art/foliage_briar.png", x: 3.4f, y: -0.1f, z: -2.6f, width: 2.4f, height: 2.16f,
            tint: new Color(0.42f, 0.42f, 0.52f), windStrength: 0.10f, swayPinTop: false, fogAmount: 0.12f,
            rimGlow: 0.48f, lanternReceive: 1.45f, painterlySoften: 0.68f, renderPriority: -4);
        AddCard("Vigil25D/Art/foliage_fern_tuft.png", x: 9.2f, y: -0.1f, z: -2.5f, width: 2.2f, height: 1.91f,
            tint: new Color(0.48f, 0.50f, 0.54f), windStrength: 0.11f, swayPinTop: false, fogAmount: 0.08f,
            rimGlow: 0.52f, lanternReceive: 1.60f, painterlySoften: 0.62f, renderPriority: -4);
        AddCard("Vigil25D/Art/foliage_dead_branch.png", x: 16.5f, y: 2.3f, z: -3.5f, width: 3.6f, height: 3.09f,
            tint: new Color(0.38f, 0.36f, 0.46f), windStrength: 0.06f, swayPinTop: false, fogAmount: 0.16f,
            rimGlow: 0.55f, lanternReceive: 1.15f, painterlySoften: 0.68f, renderPriority: -5);

        // Iconic mossy Stone Well (from 00-street-approach.jpg) — rich damp shadow + moonlit roof rim + amber glow!
        AddCard("Vigil25D/Art/prop_stone_well.png",
            x: 12.0f, y: -0.12f, z: -2.1f, width: 2.95f, height: 3.52f,
            tint: new Color(0.56f, 0.56f, 0.64f), fogAmount: 0.05f, rimGlow: 0.54f, lanternReceive: 1.60f,
            painterlySoften: 0.58f, renderPriority: -3);

        // Warm Gothic street hanging lanterns with gentle storm sway & lush amber sanctuary halos
        AddHangingLanternProp(x: 6.4f, topY: 5.8f, z: -1.9f, height: 2.8f, priority: -2);
        AddHangingLanternProp(x: 18.8f, topY: 6.2f, z: -1.8f, height: 2.7f, priority: -2);

        // Street Approach foreground framing silhouettes (velvety deep Gothic shadows with moonlight edge!)
        AddCard("Vigil25D/Art/prop_gargoyle.png", x: 1.8f, y: 2.5f, z: 2.4f, width: 2.3f, height: 3.20f,
            tint: new Color(0.16f, 0.14f, 0.24f), rimGlow: 0.44f, lanternReceive: 0.55f,
            painterlySoften: 0.68f, foregroundCutaway: true, renderPriority: 5);
        AddCard("Vigil25D/Art/foliage_fern_droop.png", x: 5.0f, y: -1.35f, z: 2.5f, width: 3.3f, height: 2.90f,
            tint: new Color(0.13f, 0.14f, 0.21f), windStrength: 0.12f, swayPinTop: false, rimGlow: 0.36f,
            lanternReceive: 0.42f, painterlySoften: 0.72f, foregroundCutaway: true, renderPriority: 6);

        // GRAND VILLA DOORWAY ARCH separating Street Approach -> Entrance Hall (softly edge-feathered!)
        AddCard("Vigil25D/Art/villa_foreground_arch.png",
            x: 25.8f, y: -0.9f, z: 2.5f, width: 10.4f, height: 7.4f,
            tint: new Color(0.20f, 0.17f, 0.28f), rimGlow: 0.30f, lanternReceive: 0.70f,
            painterlySoften: 0.65f, foregroundCutaway: true, edgeFadeX: 0.24f, renderPriority: 5);

        // =====================================================================
        // ZONE B: OPEN ENTRANCE HALL (x = 26 .. 52 m)
        // =====================================================================
        // Velvety dark Gothic stone hall back wall so stained glass, god-rays & amber lantern GLOW!
        AddStoneBackdrop(x0: 25.5f, x1: 52.8f, y0: -2.2f, y1: 11.4f, z: -8.4f,
            tint: new Color(0.16f, 0.14f, 0.23f), fogAmount: 0.08f, renderPriority: -18);

        // Brass organ / boiler pipes climbing the back stone piers
        AddCard("Vigil25D/Art/prop_brass_pipes.png", x: 28.0f, y: 0.2f, z: -6.8f, width: 3.1f, height: 3.31f,
            tint: new Color(0.52f, 0.48f, 0.54f), fogAmount: 0.08f, rimGlow: 0.42f, lanternReceive: 1.25f,
            painterlySoften: 0.55f, renderPriority: -13);
        AddCard("Vigil25D/Art/prop_brass_pipes.png", x: 37.8f, y: 3.2f, z: -6.8f, width: 3.1f, height: 3.31f,
            tint: new Color(0.52f, 0.48f, 0.54f), fogAmount: 0.08f, rimGlow: 0.42f, lanternReceive: 1.25f,
            painterlySoften: 0.55f, renderPriority: -13);

        // Four towering stained-glass lancet windows glowing with luminous yellow-green moonlight & bloom!
        float[] hallWinX = { 29.8f, 35.0f, 40.4f, 46.2f };
        foreach (float wx in hallWinX)
        {
            AddCard("Vigil25D/Art/hall_lancet_stained.png",
                x: wx, y: 0.9f, z: -7.5f, width: 3.7f, height: 6.64f,
                tint: new Color(1.08f, 1.16f, 0.94f), fogAmount: 0.04f, rimGlow: 0.46f, lanternReceive: 0.35f,
                painterlySoften: 0.42f, renderPriority: -14);
            // Soft luminous moonlight bloom pouring through the lancet stained glass!
            AddMoonBloom(x: wx, y: 4.3f, z: -7.1f, size: 6.8f, intensity: 0.42f, priority: -13);
            // Multi-streak Ori volumetric god-rays streaming diagonally onto the dark stone floor!
            AddGodRay(topX: wx - 0.1f, topY: 7.7f, topW: 2.5f, shiftX: 3.7f, lenY: 8.8f, botW: 4.6f, z: -4.4f, intensity: 0.56f, priority: -8);
            AddGodRay(topX: wx + 0.3f, topY: 7.2f, topW: 1.8f, shiftX: 3.4f, lenY: 8.4f, botW: 3.5f, z: -1.6f, intensity: 0.28f, priority: -1);
        }

        // Low atmospheric cathedral floor mist drifting quietly across the Entrance Hall (z = -3.6 m)
        AddMistBand(x0: 26.0f, x1: 52.0f, y0: -0.4f, y1: 3.8f, z: -3.6f,
            opacity: 0.24f, driftSpeed: 0.032f, noiseScale: 1.35f, priority: -7);

        // Animated meshing Clockwork Gears mounted prominently on the east wall of the Entrance Hall!
        AddSpinningGear("Vigil25D/Art/gear_large.png", x: 45.2f, y: 5.1f, z: -6.7f, size: 4.4f, speed: 0.24f, priority: -12);
        AddSpinningGear("Vigil25D/Art/gear_medium.png", x: 42.2f, y: 3.3f, z: -6.4f, size: 3.0f, speed: -0.36f, priority: -11);
        AddSpinningGear("Vigil25D/Art/gear_small.png", x: 47.4f, y: 2.8f, z: -6.2f, size: 2.0f, speed: -0.58f, priority: -10);

        // Wrought-iron vertical Lift Grille shaft (iconic central Villa lift)
        AddCard("Vigil25D/Art/prop_lift_grille.png",
            x: 47.8f, y: 0.0f, z: -4.2f, width: 2.55f, height: 5.37f,
            tint: new Color(0.56f, 0.52f, 0.62f), fogAmount: 0.06f, rimGlow: 0.42f, lanternReceive: 1.35f,
            painterlySoften: 0.55f, renderPriority: -6);

        // Swaying crimson velvet curtains framing the hall piers & balconies
        AddCard("Vigil25D/Art/prop_velvet_curtain.png", x: 31.8f, y: 2.5f, z: -3.2f, width: 2.6f, height: 3.91f,
            tint: new Color(0.58f, 0.50f, 0.60f), windStrength: 0.07f, swayPinTop: true, fogAmount: 0.06f,
            rimGlow: 0.40f, lanternReceive: 1.45f, painterlySoften: 0.60f, renderPriority: -5);
        AddCard("Vigil25D/Art/prop_velvet_curtain.png", x: 37.8f, y: 2.6f, z: -3.2f, width: 2.7f, height: 4.06f,
            tint: new Color(0.58f, 0.50f, 0.60f), windStrength: 0.06f, swayPinTop: true, fogAmount: 0.06f,
            rimGlow: 0.40f, lanternReceive: 1.45f, painterlySoften: 0.60f, renderPriority: -5);
        AddCard("Vigil25D/Art/prop_velvet_curtain.png", x: 43.4f, y: 2.5f, z: -3.2f, width: 2.5f, height: 3.76f,
            tint: new Color(0.58f, 0.50f, 0.60f), windStrength: 0.07f, swayPinTop: true, fogAmount: 0.06f,
            rimGlow: 0.40f, lanternReceive: 1.45f, painterlySoften: 0.60f, renderPriority: -5);

        // Warm hanging Hall brass lamps
        AddHangingLanternProp(x: 33.4f, topY: 6.7f, z: -1.9f, height: 2.6f, priority: -2);
        AddHangingLanternProp(x: 41.6f, topY: 6.7f, z: -1.9f, height: 2.6f, priority: -2);

        // Foreground Hall Gargoyle silhouette & feathered Conservatory portal arch (x = 51.8 m)
        AddCard("Vigil25D/Art/prop_gargoyle.png", x: 29.6f, y: 4.5f, z: 2.4f, width: 2.1f, height: 2.92f,
            tint: new Color(0.14f, 0.12f, 0.22f), rimGlow: 0.36f, lanternReceive: 0.45f,
            painterlySoften: 0.68f, foregroundCutaway: true, renderPriority: 5);
        AddCard("Vigil25D/Art/villa_foreground_arch.png",
            x: 51.8f, y: -0.9f, z: 2.5f, width: 10.4f, height: 7.4f,
            tint: new Color(0.18f, 0.16f, 0.26f), rimGlow: 0.30f, lanternReceive: 0.70f,
            painterlySoften: 0.65f, foregroundCutaway: true, edgeFadeX: 0.24f, renderPriority: 5);

        // =====================================================================
        // ZONE C: SHATTERED CONSERVATORY (x = 52 .. 78 m)
        // =====================================================================
        // Five soaring shattered glasshouse lancet arches — backlit by luminous mist & distant spires!
        for (int i = 0; i < 5; i++)
        {
            float cx = 54.6f + i * 5.2f;
            AddCard("Vigil25D/Art/conservatory_lancet_arch.png",
                x: cx, y: -0.4f, z: -5.6f, width: 5.65f, height: 8.02f,
                tint: new Color(0.50f, 0.54f, 0.56f), fogAmount: 0.16f, rimGlow: 0.68f, lanternReceive: 1.05f,
                painterlySoften: 0.64f, renderPriority: -10);

            // Radiant yellow-green moonlight bloom streaming through each broken glasshouse arch!
            AddMoonBloom(x: cx, y: 4.9f, z: -5.3f, size: 7.4f, intensity: 0.36f, priority: -9);

            // Multi-streak Ori volumetric moonlight shafts pouring onto the mossy flagstones
            AddGodRay(topX: cx - 0.3f, topY: 8.5f, topW: 2.9f, shiftX: 3.9f, lenY: 9.6f, botW: 5.2f, z: -3.5f, intensity: 0.58f, priority: -7);
            AddGodRay(topX: cx + 0.5f, topY: 7.9f, topW: 1.8f, shiftX: 3.4f, lenY: 8.8f, botW: 3.3f, z: -1.4f, intensity: 0.28f, priority: -1);
        }

        // Drifting damp Conservatory ground mist weaving between the glass arches & ferns (z = -3.8 m)
        AddMistBand(x0: 52.0f, x1: 79.0f, y0: -0.4f, y1: 5.2f, z: -3.8f,
            opacity: 0.34f, driftSpeed: 0.048f, noiseScale: 1.45f, priority: -8);

        // Back conservatory swaying ivy drapes, hanging moss vines & twisted dead branches
        float[] backIvyX = { 53.8f, 58.2f, 63.0f, 68.4f, 73.6f };
        for (int i = 0; i < backIvyX.Length; i++)
        {
            string tex = i % 2 == 0 ? "Vigil25D/Art/foliage_ivy_drape.png" : "Vigil25D/Art/foliage_moss_vine.png";
            float aspect = i % 2 == 0 ? 0.699f : 0.974f;
            float h = 3.9f + (i % 2) * 0.6f;
            AddCard(tex, x: backIvyX[i], y: 4.6f, z: -3.9f, width: h * aspect, height: h,
                tint: new Color(0.50f, 0.56f, 0.52f), windStrength: 0.14f, swayPinTop: true, fogAmount: 0.14f,
                rimGlow: 0.64f, lanternReceive: 1.05f, painterlySoften: 0.68f, renderPriority: -6);
        }
        AddCard("Vigil25D/Art/foliage_dead_branch.png", x: 56.8f, y: 2.6f, z: -3.4f, width: 4.1f, height: 3.52f,
            tint: new Color(0.40f, 0.38f, 0.48f), windStrength: 0.05f, swayPinTop: false, fogAmount: 0.12f,
            rimGlow: 0.58f, lanternReceive: 1.15f, painterlySoften: 0.68f, renderPriority: -5);
        AddCard("Vigil25D/Art/foliage_dead_branch.png", x: 71.2f, y: 3.2f, z: -3.4f, width: 4.2f, height: 3.61f,
            tint: new Color(0.40f, 0.38f, 0.48f), windStrength: 0.05f, swayPinTop: false, fogAmount: 0.12f,
            rimGlow: 0.58f, lanternReceive: 1.15f, painterlySoften: 0.68f, renderPriority: -5);

        // Midground lush swaying ferns & briars right behind the walkable path (glows warm gold under lantern!)
        (string Tex, float X, float Y, float W, float H, float Z, bool PinTop)[] midFlora =
        {
            ("Vigil25D/Art/foliage_fern_droop.png", 55.2f, -0.1f, 3.1f, 2.72f, -1.8f, false),
            ("Vigil25D/Art/foliage_briar.png",      58.6f, -0.1f, 2.7f, 2.43f, -2.1f, false),
            ("Vigil25D/Art/foliage_fern_tuft.png",  61.2f, -0.1f, 2.8f, 2.43f, -1.7f, false),
            ("Vigil25D/Art/foliage_fern_droop.png", 64.4f,  0.7f, 3.2f, 2.81f, -1.9f, false),
            ("Vigil25D/Art/foliage_briar.png",      67.8f,  0.7f, 2.8f, 2.52f, -2.0f, false),
            ("Vigil25D/Art/foliage_fern_tuft.png",  71.6f,  0.7f, 2.7f, 2.35f, -1.7f, false),
            ("Vigil25D/Art/foliage_fern_droop.png", 74.8f,  0.7f, 3.1f, 2.72f, -1.8f, false),
            ("Vigil25D/Art/foliage_ivy_drape.png",  60.6f,  4.4f, 2.5f, 3.58f, -1.6f, true),
            ("Vigil25D/Art/foliage_moss_vine.png",  66.6f,  4.9f, 3.2f, 3.29f, -1.6f, true),
        };
        foreach (var f in midFlora)
        {
            AddCard(f.Tex, x: f.X, y: f.Y, z: f.Z, width: f.W, height: f.H,
                tint: new Color(0.52f, 0.56f, 0.56f), windStrength: f.PinTop ? 0.16f : 0.12f, swayPinTop: f.PinTop,
                fogAmount: 0.04f, rimGlow: 0.60f, lanternReceive: 1.65f, painterlySoften: 0.62f, renderPriority: -3);
        }

        // Conservatory warm sanctuary lanterns + far exit wrought-iron gate
        AddHangingLanternProp(x: 59.0f, topY: 6.4f, z: -1.7f, height: 2.5f, priority: -2);
        AddHangingLanternProp(x: 74.2f, topY: 6.9f, z: -1.7f, height: 2.6f, priority: -2);
        AddCard("Vigil25D/Art/prop_iron_fence.png", x: 77.2f, y: 0.7f, z: -1.9f, width: 3.5f, height: 2.95f,
            tint: new Color(0.48f, 0.46f, 0.56f), fogAmount: 0.04f, rimGlow: 0.52f, lanternReceive: 1.45f,
            painterlySoften: 0.62f, renderPriority: -3);

        // Foreground Conservatory velvety dark silhouette ferns & hanging ivy (z = +2.3..+2.8 m, auto-cutaway!)
        AddCard("Vigil25D/Art/foliage_fern_droop.png", x: 56.0f, y: -1.4f, z: 2.4f, width: 3.6f, height: 3.16f,
            tint: new Color(0.12f, 0.14f, 0.20f), windStrength: 0.14f, swayPinTop: false, rimGlow: 0.36f,
            lanternReceive: 0.40f, painterlySoften: 0.72f, foregroundCutaway: true, renderPriority: 6);
        AddCard("Vigil25D/Art/foliage_ivy_drape.png", x: 64.2f, y: 4.8f, z: 2.3f, width: 2.6f, height: 3.72f,
            tint: new Color(0.13f, 0.16f, 0.20f), windStrength: 0.18f, swayPinTop: true, rimGlow: 0.38f,
            lanternReceive: 0.40f, painterlySoften: 0.72f, foregroundCutaway: true, renderPriority: 6);
        AddCard("Vigil25D/Art/foliage_fern_tuft.png", x: 69.2f, y: -0.6f, z: 2.5f, width: 3.4f, height: 2.95f,
            tint: new Color(0.12f, 0.14f, 0.19f), windStrength: 0.13f, swayPinTop: false, rimGlow: 0.34f,
            lanternReceive: 0.40f, painterlySoften: 0.72f, foregroundCutaway: true, renderPriority: 6);
        AddCard("Vigil25D/Art/prop_gargoyle.png", x: 76.2f, y: 1.0f, z: 2.4f, width: 2.3f, height: 3.20f,
            tint: new Color(0.15f, 0.13f, 0.22f), rimGlow: 0.38f, lanternReceive: 0.45f,
            painterlySoften: 0.68f, foregroundCutaway: true, renderPriority: 5);

        // Delicate foreground ankle-mist wisps drifting slowly across the very front depth plane (z = +1.7 m)
        AddMistBand(x0: 0f, x1: 78f, y0: -1.6f, y1: 1.9f, z: 1.7f,
            opacity: 0.16f, driftSpeed: 0.065f, noiseScale: 2.1f, priority: 4);
    }

    private void AddCard(
        string relPath, float x, float y, float z, float width, float height,
        Color? tint = null, float fogAmount = 0.0f, float rimGlow = 0.0f,
        float lanternReceive = 1.0f, float windStrength = 0.0f, bool swayPinTop = true,
        bool foregroundCutaway = false, float edgeFadeX = 0.0f, float painterlySoften = 0.0f,
        int renderPriority = 0, bool pivotBottom = true)
    {
        var tex = LoadTex("res://" + relPath);
        var mat = new ShaderMaterial { Shader = cardShader, RenderPriority = renderPriority };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("tint", tint ?? Colors.White);
        mat.SetShaderParameter("fog_amount", fogAmount);
        mat.SetShaderParameter("rim_glow", rimGlow);
        mat.SetShaderParameter("painterly_soften", painterlySoften);
        mat.SetShaderParameter("lantern_receive", lanternReceive);
        mat.SetShaderParameter("wind_strength", windStrength);
        mat.SetShaderParameter("wind_phase", x * 0.73f + z * 1.1f);
        mat.SetShaderParameter("sway_pin_top", swayPinTop ? 1.0f : 0.0f);
        mat.SetShaderParameter("foreground_cutaway", foregroundCutaway ? 1.0f : 0.0f);
        mat.SetShaderParameter("edge_fade_x", edgeFadeX);

        if (lanternReceive > 0.001f) lanternMaterials.Add(mat);
        if (foregroundCutaway) cutawayMaterials.Add(mat);

        int subdiv = windStrength > 0.001f ? 6 : 1;
        var mesh = Vigil25DGeometryAdapter.BuildParallaxCard(width, height, pivotBottom: pivotBottom, pinTopForSway: swayPinTop, subdivX: 2, subdivY: subdiv);
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = new Vector3(x, y, z) };
        worldRoot.AddChild(mi);
    }

    private void AddMistBand(float x0, float x1, float y0, float y1, float z, float opacity, float driftSpeed, float noiseScale, int priority)
    {
        float w = x1 - x0, h = y1 - y0;
        var mat = new ShaderMaterial { Shader = mistShader, RenderPriority = priority };
        mat.SetShaderParameter("opacity", opacity);
        mat.SetShaderParameter("drift_speed", driftSpeed);
        mat.SetShaderParameter("noise_scale", noiseScale);
        lanternMaterials.Add(mat);

        var mesh = Vigil25DGeometryAdapter.BuildParallaxCard(w, h, pivotBottom: true);
        worldRoot.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = new Vector3((x0 + x1) * 0.5f, y0, z) });
    }

    private void AddMoonBloom(float x, float y, float z, float size, float intensity, int priority)
    {
        var mat = new ShaderMaterial { Shader = softLightShader, RenderPriority = priority };
        mat.SetShaderParameter("glow_color", new Vector3(0.84f, 0.92f, 0.58f));
        mat.SetShaderParameter("intensity", intensity);
        var mesh = Vigil25DGeometryAdapter.BuildParallaxCard(size, size, pivotBottom: false);
        worldRoot.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = new Vector3(x, y, z) });
    }

    private void AddStoneBackdrop(float x0, float x1, float y0, float y1, float z, Color tint, float fogAmount, int renderPriority)
    {
        var tex = LoadTex("res://Textures/wall-stone.png");
        float w = x1 - x0, h = y1 - y0;
        var mat = new ShaderMaterial { Shader = cardShader, RenderPriority = renderPriority };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("uv_scale", new Vector2(w / 3.4f, h / 3.4f));
        mat.SetShaderParameter("tint", tint);
        mat.SetShaderParameter("fog_amount", fogAmount);
        mat.SetShaderParameter("lantern_receive", 0.95f);
        lanternMaterials.Add(mat);

        var mesh = Vigil25DGeometryAdapter.BuildParallaxCard(w, h, pivotBottom: true);
        worldRoot.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = new Vector3((x0 + x1) * 0.5f, y0, z) });
    }

    private void AddSpinningGear(string relPath, float x, float y, float z, float size, float speed, int priority)
    {
        var tex = LoadTex("res://" + relPath);
        var mat = new ShaderMaterial { Shader = cardShader, RenderPriority = priority };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("tint", new Color(0.56f, 0.50f, 0.48f));
        mat.SetShaderParameter("fog_amount", 0.10f);
        mat.SetShaderParameter("rim_glow", 0.44f);
        mat.SetShaderParameter("painterly_soften", 0.52f);
        mat.SetShaderParameter("lantern_receive", 1.20f);
        lanternMaterials.Add(mat);

        var mesh = Vigil25DGeometryAdapter.BuildParallaxCard(size, size, pivotBottom: false);
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = new Vector3(x, y, z) };
        worldRoot.AddChild(mi);
        spinningGears.Add((mi, speed));
    }

    private void AddHangingLanternProp(float x, float topY, float z, float height, int priority)
    {
        float w = height * 0.344f;
        AddCard("Vigil25D/Art/prop_hanging_lantern.png",
            x: x, y: topY - height, z: z, width: w, height: height,
            tint: new Color(0.86f, 0.74f, 0.68f), windStrength: 0.05f, swayPinTop: true,
            fogAmount: 0.02f, rimGlow: 0.30f, lanternReceive: 0.55f, painterlySoften: 0.45f, renderPriority: priority);

        // Warm amber soft radial glow cleanly behind the hanging lantern cage!
        var glowMat = new ShaderMaterial { Shader = softLightShader, RenderPriority = priority - 1 };
        glowMat.SetShaderParameter("glow_color", new Vector3(1.0f, 0.68f, 0.24f));
        glowMat.SetShaderParameter("intensity", 0.56f);
        var glowMesh = Vigil25DGeometryAdapter.BuildParallaxCard(4.6f, 4.6f, pivotBottom: false);
        worldRoot.AddChild(new MeshInstance3D
        {
            Mesh = glowMesh,
            MaterialOverride = glowMat,
            Position = new Vector3(x, topY - height * 0.72f, z - 0.08f)
        });
    }

    private void AddGodRay(float topX, float topY, float topW, float shiftX, float lenY, float botW, float z, float intensity, int priority)
    {
        var mat = new ShaderMaterial { Shader = godrayShader, RenderPriority = priority };
        mat.SetShaderParameter("intensity", intensity);
        var mesh = Vigil25DGeometryAdapter.BuildGodRayShaft(topX, topY, topW, shiftX, lenY, botW, z);
        worldRoot.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = mat });
    }

    // -------------------------------------------------------------------------
    // PLAYABLE SCULPTED 2.5D TERRAIN + ARCHED GOTHIC BALCONIES (z = 0.0 m)
    // -------------------------------------------------------------------------
    private void BuildPlayableTerrain()
    {
        var stoneTex = LoadTex("res://Textures/wall-stone.png");
        var cobbleTex = LoadTex("res://Textures/cobbles.png");
        var topRibbonTex = LoadTex("res://Vigil25D/Art/ribbon_cobble_moss.png");
        var underRibbonTex = LoadTex("res://Vigil25D/Art/ribbon_crag_underside.png");

        var groundMat = new ShaderMaterial { Shader = terrainBodyShader, RenderPriority = 0 };
        groundMat.SetShaderParameter("stone_tex", stoneTex);
        groundMat.SetShaderParameter("meters_per_tile", new Vector2(2.8f, 2.8f));
        lanternMaterials.Add(groundMat);

        var streetMat = new ShaderMaterial { Shader = terrainBodyShader, RenderPriority = 0 };
        streetMat.SetShaderParameter("stone_tex", cobbleTex);
        streetMat.SetShaderParameter("meters_per_tile", new Vector2(2.4f, 2.4f));
        lanternMaterials.Add(streetMat);

        var topRibbonMat = new ShaderMaterial { Shader = terrainRibbonShader, RenderPriority = 1 };
        topRibbonMat.SetShaderParameter("ribbon_tex", topRibbonTex);
        topRibbonMat.SetShaderParameter("tint", new Color(0.46f, 0.45f, 0.55f));
        topRibbonMat.SetShaderParameter("wetness", 0.85f);
        lanternMaterials.Add(topRibbonMat);

        var underRibbonMat = new ShaderMaterial { Shader = terrainRibbonShader, RenderPriority = 1 };
        underRibbonMat.SetShaderParameter("ribbon_tex", underRibbonTex);
        underRibbonMat.SetShaderParameter("tint", new Color(0.36f, 0.34f, 0.46f));
        underRibbonMat.SetShaderParameter("wetness", 0.0f);
        lanternMaterials.Add(underRibbonMat);

        foreach (var p in sim.Platforms)
        {
            ArrayMesh bodyMesh = p.OneWay
                ? Vigil25DGeometryAdapter.BuildArchedBalcony(p.X0, p.X1, p.TopY, p.Thickness, zBack: -1.15, zFront: 0.48)
                : Vigil25DGeometryAdapter.BuildTerrainBlock(p.X0, p.X1, p.TopY, p.Thickness, zBack: -1.8, zFront: 0.62, bevelLeftShoulder: p.TopY > 0.2);

            worldRoot.AddChild(new MeshInstance3D
            {
                Mesh = bodyMesh,
                MaterialOverride = p.X0 < 25.0 && !p.OneWay ? streetMat : groundMat
            });

            // PolygonEdgeRibbon2d-compatible painted mossy cobble top lip with feathered curved shoulders on balconies!
            double ribZ = p.OneWay ? 0.56 : 0.74;
            var topRib = Vigil25DGeometryAdapter.BuildHorizontalRibbon(
                p.X0 - (p.OneWay ? 0.04 : 0.12), p.X1 + (p.OneWay ? 0.04 : 0.12),
                p.TopY - 0.68, p.TopY + 0.30, ribZ, metersPerRepeat: 5.4, taperEnds: p.OneWay);
            worldRoot.AddChild(new MeshInstance3D { Mesh = topRib, MaterialOverride = topRibbonMat });

            // Sculpted arch-following crag & hanging root trim beneath Gothic balconies!
            if (p.HasUnderside)
            {
                double botY = p.TopY - p.Thickness * 0.92;
                var underRib = Vigil25DGeometryAdapter.BuildHorizontalRibbon(
                    p.X0 + 0.12, p.X1 - 0.12, botY - 0.46, botY + 0.26, ribZ - 0.02,
                    metersPerRepeat: 4.8, taperEnds: true, followGothicArch: true);
                worldRoot.AddChild(new MeshInstance3D { Mesh = underRib, MaterialOverride = underRibbonMat });
            }
        }
    }

    // -------------------------------------------------------------------------
    // PAINTERLY 2.5D HUNTER RIG (Hand-Painted Gothic Sabre <-> Clockwork Staff Sprites)
    // -------------------------------------------------------------------------
    private void BuildHunterVisual()
    {
        hunterNode = new Node3D { Name = "Hunter25D" };
        actorRoot.AddChild(hunterNode);

        // Soft ground contact shadow under Hunter's boots
        hunterShadow = MakeGroundShadow(1.25f, 0.42f);
        hunterNode.AddChild(hunterShadow);

        hunterBody = new Node3D();
        hunterNode.AddChild(hunterBody);

        // Form 1: Painterly Sabre & Shuttered Brass Lantern (crisp rich dark-violet coat, gentle amber rim)
        sabreMat = CreateSpriteMat("Vigil25D/Art/hunter_sabre.png", renderPriority: 3, lanternReceive: 0.28f,
            rimGlow: 0.32f, rimColor: new Vector3(1.0f, 0.84f, 0.48f), tint: new Color(0.95f, 0.93f, 0.98f));
        sabreSprite = new MeshInstance3D
        {
            Mesh = Vigil25DGeometryAdapter.BuildParallaxCard(1.66, 2.38, pivotBottom: true),
            MaterialOverride = sabreMat,
            Position = new Vector3(0.06f, -0.05f, 0.12f)
        };
        hunterBody.AddChild(sabreSprite);

        // Form 2: Painterly Extended Clockwork Fighting Staff (aspect 0.983, height 2.38 m -> width 2.34 m)
        staffMat = CreateSpriteMat("Vigil25D/Art/hunter_staff.png", renderPriority: 3, lanternReceive: 0.28f,
            rimGlow: 0.32f, rimColor: new Vector3(1.0f, 0.84f, 0.48f), tint: new Color(0.95f, 0.93f, 0.98f));
        staffSprite = new MeshInstance3D
        {
            Mesh = Vigil25DGeometryAdapter.BuildParallaxCard(2.34, 2.38, pivotBottom: true),
            MaterialOverride = staffMat,
            Position = new Vector3(0.18f, -0.05f, 0.12f),
            Visible = false
        };
        hunterBody.AddChild(staffSprite);

        // Radiant Ori-style warm amber halo positioned BEHIND the Hunter sprite so his coat & face stay crisp!
        lanternPivot = new Node3D { Position = new Vector3(0.56f, 1.08f, -0.06f) };
        hunterBody.AddChild(lanternPivot);
        var haloMat = new ShaderMaterial { Shader = softLightShader, RenderPriority = 2 };
        haloMat.SetShaderParameter("glow_color", new Vector3(1.0f, 0.68f, 0.24f));
        haloMat.SetShaderParameter("intensity", 0.60f);
        lanternHalo = new MeshInstance3D
        {
            Mesh = Vigil25DGeometryAdapter.BuildParallaxCard(6.6f, 6.6f, pivotBottom: false),
            MaterialOverride = haloMat,
            Position = Vector3.Zero
        };
        lanternPivot.AddChild(lanternHalo);

        // Orbiting Staff Charge gems (1..3)
        var gemMat = MakeEmissiveMat(new Color(0.45f, 0.94f, 1.0f), 2.8f);
        for (int i = 0; i < chargeOrbs.Length; i++)
        {
            chargeOrbs[i] = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.085f, Height = 0.17f }, MaterialOverride = gemMat, Visible = false };
            hunterNode.AddChild(chargeOrbs[i]);
        }

        // Ember Rally sparks orbiting the Hunter when Rally window is active!
        var emberMat = MakeEmissiveMat(new Color(1.0f, 0.54f, 0.16f), 2.6f);
        for (int i = 0; i < rallyEmbers.Length; i++)
        {
            rallyEmbers[i] = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.065f, Height = 0.13f }, MaterialOverride = emberMat, Visible = false };
            hunterNode.AddChild(rallyEmbers[i]);
        }

        // Lantern-Flash Parry golden cone burst
        var parryMat = new ShaderMaterial { Shader = softLightShader, RenderPriority = 7 };
        parryMat.SetShaderParameter("glow_color", new Vector3(1.0f, 0.88f, 0.42f));
        parryMat.SetShaderParameter("intensity", 1.25f);
        parryCone = new MeshInstance3D
        {
            Mesh = Vigil25DGeometryAdapter.BuildParallaxCard(4.0f, 3.2f, pivotBottom: false),
            MaterialOverride = parryMat,
            Position = new Vector3(1.35f, 1.15f, 0.30f),
            Visible = false
        };
        hunterBody.AddChild(parryCone);

        // Crisp glowing Slash / Charged Launch arc
        var slashMat = new ShaderMaterial { Shader = softLightShader, RenderPriority = 7 };
        slashMat.SetShaderParameter("glow_color", new Vector3(0.55f, 0.95f, 1.0f));
        slashMat.SetShaderParameter("intensity", 1.15f);
        slashArc = new MeshInstance3D
        {
            Mesh = Vigil25DGeometryAdapter.BuildParallaxCard(3.5f, 2.3f, pivotBottom: false),
            MaterialOverride = slashMat,
            Position = new Vector3(1.55f, 1.15f, 0.25f),
            Visible = false
        };
        hunterBody.AddChild(slashArc);
    }

    // -------------------------------------------------------------------------
    // 5 PAINTERLY GOTHIC ENEMY SPRITES + CLEAR PARRY-WINDOW TELEGRAPHS & HP PIPS
    // -------------------------------------------------------------------------
    private void BuildEnemyVisuals()
    {
        foreach (var e in sim.Enemies)
        {
            var root = new Node3D();
            actorRoot.AddChild(root);
            if (!e.Flying)
                root.AddChild(MakeGroundShadow((float)(e.HalfWidth * 3.1), 0.42f));

            var body = new Node3D();
            root.AddChild(body);

            var (texPath, h, aspect, yOff) = e.Kind switch
            {
                Enemy25DKind.WellDrowned  => ("Vigil25D/Art/enemy_welldrowned.png",  2.35f, 1.006f, -0.05f),
                Enemy25DKind.HallGuard    => ("Vigil25D/Art/enemy_hallguard.png",    2.70f, 1.084f, -0.05f),
                Enemy25DKind.CenserServer => ("Vigil25D/Art/enemy_censerserver.png", 2.40f, 0.959f, -0.05f),
                Enemy25DKind.ShadowLurker => ("Vigil25D/Art/enemy_shadowlurker.png", 1.55f, 1.703f, -0.04f),
                _                         => ("Vigil25D/Art/enemy_lanternmoth.png",  1.85f, 1.039f, -0.30f)
            };

            var spriteMat = CreateSpriteMat(texPath, renderPriority: 2, lanternReceive: 1.45f,
                rimGlow: 0.44f, rimColor: new Vector3(0.82f, 0.90f, 0.62f), tint: new Color(0.84f, 0.84f, 0.90f));
            var sprite = new MeshInstance3D
            {
                Mesh = Vigil25DGeometryAdapter.BuildParallaxCard(h * aspect, h, pivotBottom: true),
                MaterialOverride = spriteMat,
                Position = new Vector3(0, yOff, 0.08f)
            };
            body.AddChild(sprite);

            // Soft warm ember glow right around the Censer Server's swinging fire-censer or Moth's glowing abdomen!
            MeshInstance3D? censerGlow = null;
            if (e.Kind is Enemy25DKind.CenserServer or Enemy25DKind.LanternMoth)
            {
                var cgMat = new ShaderMaterial { Shader = softLightShader, RenderPriority = 4 };
                cgMat.SetShaderParameter("glow_color", e.Kind == Enemy25DKind.CenserServer ? new Vector3(1.0f, 0.56f, 0.16f) : new Vector3(0.95f, 0.88f, 0.44f));
                cgMat.SetShaderParameter("intensity", 0.68f);
                censerGlow = new MeshInstance3D
                {
                    Mesh = Vigil25DGeometryAdapter.BuildParallaxCard(2.6f, 2.6f, pivotBottom: false),
                    MaterialOverride = cgMat,
                    Position = e.Kind == Enemy25DKind.CenserServer ? new Vector3(-0.85f, 0.72f, 0.14f) : new Vector3(0.28f, 0.25f, 0.14f)
                };
                body.AddChild(censerGlow);
            }

            // Crisp Crimson -> White-Gold Parry Telegraph Halo
            var teleMat = MakeEmissiveMat(new Color(1.0f, 0.24f, 0.18f), 2.8f);
            teleMat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            var teleRing = new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.52f, OuterRadius = 0.64f, Rings = 20, RingSegments = 10 },
                MaterialOverride = teleMat,
                Position = new Vector3(0, h * 0.52f, 0.34f),
                Visible = false
            };
            root.AddChild(teleRing);

            var ev = new EnemyVisual
            {
                Root = root,
                Body = body,
                Sprite = sprite,
                SpriteMat = spriteMat,
                TelegraphRing = teleRing,
                TeleMat = teleMat,
                CenserGlow = censerGlow
            };

            // Crisp overhead HP diamonds
            for (int p = 0; p < e.MaxHp; p++)
            {
                float px = (p - (e.MaxHp - 1) * 0.5f) * 0.22f;
                var pip = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.14f, 0.05f) },
                    MaterialOverride = MakeEmissiveMat(new Color(0.96f, 0.30f, 0.22f), 1.5f),
                    Position = new Vector3(px, h + (e.Flying ? 0.10f : 0.34f), 0.28f),
                    RotationDegrees = new Vector3(0, 0, 45)
                };
                root.AddChild(pip);
                ev.HpPips.Add(pip);
            }

            enemyVisuals[e.Id] = ev;
        }
    }

    private ShaderMaterial CreateSpriteMat(string relPath, int renderPriority, float lanternReceive,
        float rimGlow = 0.0f, Vector3? rimColor = null, Color? tint = null)
    {
        var tex = LoadTex("res://" + relPath);
        var mat = new ShaderMaterial { Shader = cardShader, RenderPriority = renderPriority };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("tint", tint ?? new Color(0.92f, 0.90f, 0.95f));
        mat.SetShaderParameter("fog_amount", 0.0f);
        mat.SetShaderParameter("rim_glow", rimGlow);
        if (rimColor.HasValue) mat.SetShaderParameter("rim_color", rimColor.Value);
        mat.SetShaderParameter("painterly_soften", 0.0f);
        mat.SetShaderParameter("lantern_receive", lanternReceive);
        mat.SetShaderParameter("alpha_cutoff", 0.08f);
        lanternMaterials.Add(mat);
        return mat;
    }

    private static MeshInstance3D MakeGroundShadow(float width, float depth)
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.04f, 0.03f, 0.07f, 0.52f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            RenderPriority = 1
        };
        return new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = width * 0.5f, BottomRadius = width * 0.5f, Height = 0.02f, RadialSegments = 16 },
            MaterialOverride = mat,
            Scale = new Vector3(1.0f, 1.0f, depth / Math.Max(0.1f, width)),
            Position = new Vector3(0, 0.015f, 0.08f)
        };
    }

    // -------------------------------------------------------------------------
    // ATMOSPHERIC STORM RAIN & DRIFTING YELLOW-GREEN DUST MOTES
    // -------------------------------------------------------------------------
    private void BuildAtmosphereParticles()
    {
        var rng = new Random((int)seed + 77);

        var rainMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.76f, 0.84f, 0.68f, 0.34f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            RenderPriority = 7
        };
        var rainMesh = new BoxMesh { Size = new Vector3(0.020f, 0.65f, 0.02f) };
        for (int i = 0; i < 88; i++)
        {
            bool inStreet = i < 48;
            float bx = inStreet ? (float)(rng.NextDouble() * 26.5) : 52.2f + (float)(rng.NextDouble() * 25.8);
            float by = (float)(rng.NextDouble() * 10.0);
            float z = -3.0f + (float)(rng.NextDouble() * 5.4);
            var mi = new MeshInstance3D { Mesh = rainMesh, MaterialOverride = rainMat, RotationDegrees = new Vector3(0, 0, -14) };
            fxRoot.AddChild(mi);
            rainDrops.Add((mi, bx, by, z, 11.0f + (float)rng.NextDouble() * 4.5f, (float)rng.NextDouble() * 10f));
        }

        var moteMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.86f, 0.92f, 0.62f, 0.55f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            RenderPriority = 6
        };
        var moteMesh = new SphereMesh { Radius = 0.040f, Height = 0.080f };
        for (int i = 0; i < 64; i++)
        {
            float bx = 1.0f + (float)(rng.NextDouble() * 76.0);
            float by = 0.4f + (float)(rng.NextDouble() * 6.5);
            float z = -3.8f + (float)(rng.NextDouble() * 5.8);
            var mi = new MeshInstance3D { Mesh = moteMesh, MaterialOverride = moteMat };
            fxRoot.AddChild(mi);
            dustMotes.Add((mi, bx, by, z, (float)(rng.NextDouble() * Math.PI * 2.0)));
        }
    }

    // -------------------------------------------------------------------------
    // INPUT & FIXED 60 Hz SIMULATION LOOP
    // -------------------------------------------------------------------------
    public override void _UnhandledInput(InputEvent ev)
    {
        if (ev is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == Key.Space || k.Keycode == Key.W || k.Keycode == Key.Up) pressJump = true;
            if (k.Keycode == Key.Shift) pressDash = true;
            if (k.Keycode == Key.Q || k.Keycode == Key.E) pressTransform = true;
            if (k.Keycode == Key.J) pressStrike = true;
            if (k.Keycode == Key.K) pressParry = true;
            if (k.Keycode == Key.R) BuildSimAndWorld();
            if (k.Keycode == Key.Key1) { sim.TeleportToZone(Vigil25DZone.StreetApproach); hud.ShowZone(Vigil25DSim.ZoneTitle(Vigil25DZone.StreetApproach)); }
            if (k.Keycode == Key.Key2) { sim.TeleportToZone(Vigil25DZone.EntranceHall); hud.ShowZone(Vigil25DSim.ZoneTitle(Vigil25DZone.EntranceHall)); }
            if (k.Keycode == Key.Key3) { sim.TeleportToZone(Vigil25DZone.Conservatory); hud.ShowZone(Vigil25DSim.ZoneTitle(Vigil25DZone.Conservatory)); }
            if (k.Keycode == Key.F11)
            {
                var mode = DisplayServer.WindowGetMode();
                DisplayServer.WindowSetMode(mode == DisplayServer.WindowMode.Fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
            }
        }
        else if (ev is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                holdLmb = mb.Pressed;
                if (mb.Pressed) pressStrike = true;
            }
            else if (mb.ButtonIndex == MouseButton.Right)
            {
                holdRmb = mb.Pressed;
                if (mb.Pressed) pressParry = true;
            }
        }
    }

    public override void _Process(double delta)
    {
        if (quitQueued) return;
        animTime += delta;
        accumulator += Math.Min(delta, 0.05);

        while (accumulator >= Vigil25DSim.Dt)
        {
            accumulator -= Vigil25DSim.Dt;
            var inp = ReadInput();
            sim.Step(inp);
            HandleSimEvents();
            steps++;
        }

        SyncVisuals(delta);

        if (!string.IsNullOrEmpty(shotPath) && !shotSaved && steps >= shotAt)
        {
            shotSaved = true;
            var img = GetViewport().GetTexture().GetImage();
            img.SavePng(shotPath);
            GD.Print($"Saved 2.5D screenshot ({Vigil25DSim.ZoneTitle(sim.CurrentZone)}) to {shotPath}");
            quitQueued = true;
            GetTree().Quit(0);
        }
    }

    private Input25D ReadInput()
    {
        double moveX = 0;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) moveX -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) moveX += 1;
        bool down = Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down);

        var inp = new Input25D(
            MoveX: moveX,
            Jump: pressJump || Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.W),
            Dash: pressDash,
            Strike: pressStrike || holdLmb,
            Parry: pressParry || holdRmb,
            Transform: pressTransform,
            DownHeld: down);

        pressJump = pressDash = pressStrike = pressParry = pressTransform = false;
        return inp;
    }

    private void HandleSimEvents()
    {
        foreach (var e in sim.Events)
        {
            switch (e.Kind)
            {
                case Event25DKind.Jump:
                    sounds.Play("step", e.At, sim.Hunter, -10, 1.25);
                    break;
                case Event25DKind.Dash:
                    sounds.Play("cloth", e.At, sim.Hunter, -6, 1.15);
                    SpawnBurst(e.At, new Color(0.75f, 0.82f, 0.64f), 8);
                    break;
                case Event25DKind.Transform:
                    sounds.Play("latch", e.At, sim.Hunter, -5, 1.1);
                    sounds.Play("steel", e.At, sim.Hunter, -8, 1.3);
                    hud.Callout(e.Label, new Color(0.68f, 0.94f, 1.0f), 1.0);
                    SpawnBurst(e.At, new Color(0.95f, 0.78f, 0.38f), 10);
                    break;
                case Event25DKind.Strike:
                    slashFlash = 0.16;
                    sounds.Play("swish", e.At, sim.Hunter, -7, sim.Form == TrickForm.ClockworkStaff ? 0.85 : 1.15);
                    if (!string.IsNullOrEmpty(e.Label)) hud.Callout(e.Label, new Color(0.72f, 0.96f, 1.0f), 1.1);
                    if (e.Amount > 0) SpawnBurst(e.At, new Color(0.92f, 0.96f, 1.0f), 10);
                    break;
                case Event25DKind.ChargedLaunch:
                    slashFlash = 0.22;
                    shakeAmt = Math.Max(shakeAmt, 0.34f);
                    sounds.Play("steel", e.At, sim.Hunter, -2, 0.9);
                    sounds.Play("thump", e.At, sim.Hunter, -3, 0.85);
                    hud.Callout(e.Label, new Color(1.0f, 0.82f, 0.34f), 1.4);
                    SpawnBurst(e.At, new Color(1.0f, 0.78f, 0.28f), 18);
                    break;
                case Event25DKind.ParryStart:
                    parryFlash = 0.28;
                    sounds.Play("latch", e.At, sim.Hunter, -9, 1.4);
                    break;
                case Event25DKind.ParrySuccess:
                    parryFlash = 0.35;
                    shakeAmt = Math.Max(shakeAmt, 0.30f);
                    sounds.Play("flash", e.At, sim.Hunter, -2, 1.25);
                    sounds.Play("glass", e.At, sim.Hunter, -4, 1.3);
                    hud.Callout(e.Label, new Color(1.0f, 0.90f, 0.42f), 1.5);
                    SpawnBurst(e.At, new Color(1.0f, 0.90f, 0.44f), 20);
                    break;
                case Event25DKind.EmberRallyHealed:
                    sounds.Play("seal", e.At, sim.Hunter, -6, 1.1);
                    hud.Callout(e.Label, new Color(1.0f, 0.68f, 0.26f), 1.8);
                    SpawnBurst(e.At, new Color(1.0f, 0.62f, 0.20f), 18);
                    break;
                case Event25DKind.DominoCrash:
                case Event25DKind.FriendlyFire:
                case Event25DKind.WallSlam:
                    shakeAmt = Math.Max(shakeAmt, 0.38f);
                    sounds.Play("rock", e.At, sim.Hunter, -2, 0.9);
                    hud.Callout(e.Label, new Color(1.0f, 0.72f, 0.26f), 1.6);
                    SpawnBurst(e.At, new Color(1.0f, 0.65f, 0.22f), 16);
                    break;
                case Event25DKind.EnemyHit:
                    sounds.Play("thump", e.At, sim.Hunter, -6, 1.1);
                    SpawnBurst(e.At, new Color(0.96f, 0.85f, 0.60f), 7);
                    break;
                case Event25DKind.EnemyKilled:
                    sounds.Play("gone", e.At, sim.Hunter, -6, 1.0);
                    SpawnBurst(e.At, new Color(0.75f, 0.84f, 0.62f), 16);
                    break;
                case Event25DKind.HunterHurt:
                    shakeAmt = Math.Max(shakeAmt, 0.44f);
                    sounds.Play("hurt", e.At, sim.Hunter, -2, 1.0);
                    hud.Callout(e.Label, new Color(1.0f, 0.34f, 0.26f), 1.9);
                    SpawnBurst(e.At, new Color(1.0f, 0.42f, 0.16f), 14);
                    break;
                case Event25DKind.ZoneChanged:
                    hud.ShowZone(e.Label, 2.8);
                    break;
            }
        }
    }

    private void SpawnBurst(Vector2d at, Color color, int count)
    {
        var rng = new Random(steps * 31 + sparks.Count + 1);
        var mat = MakeEmissiveMat(color, 2.4f);
        var mesh = new BoxMesh { Size = new Vector3(0.10f, 0.10f, 0.06f) };
        for (int i = 0; i < count; i++)
        {
            double ang = rng.NextDouble() * Math.PI * 2.0;
            double spd = 2.8 + rng.NextDouble() * 5.8;
            var mi = new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = mat,
                Position = new Vector3((float)at.x, (float)at.y, 0.35f)
            };
            fxRoot.AddChild(mi);
            sparks.Add(new BurstSpark
            {
                Mesh = mi,
                Vel = new Vector3((float)(Math.Cos(ang) * spd), (float)(Math.Sin(ang) * spd + 1.5), (float)((rng.NextDouble() - 0.5) * 1.5)),
                Age = 0,
                Life = 0.26f + (float)rng.NextDouble() * 0.24f
            });
        }
    }

    // -------------------------------------------------------------------------
    // FRAME VISUAL SYNC (Camera, Shaders, Painterly Hunter & Enemies, Gears, Rain, Sparks)
    // -------------------------------------------------------------------------
    private void SyncVisuals(double dt)
    {
        float fdt = (float)dt;
        slashFlash = Math.Max(0, slashFlash - dt);
        parryFlash = Math.Max(0, parryFlash - dt);
        shakeAmt = Math.Max(0, shakeAmt - fdt * 1.8f);

        // Smooth narrow-FOV perspective camera tracking Hunter on (x, y)
        float targetX = Math.Clamp((float)sim.Hunter.x + sim.Facing * 1.45f, 7.8f, 70.2f);
        float targetY = (float)sim.Hunter.y + 2.65f;
        float smooth = dt > 0 ? 1f - MathF.Exp(-7.5f * fdt) : 1f;
        camX += (targetX - camX) * smooth;
        camY += (targetY - camY) * smooth;

        float sx = shakeAmt > 0 ? MathF.Sin((float)animTime * 68f) * shakeAmt * 0.25f : 0f;
        float sy = shakeAmt > 0 ? MathF.Cos((float)animTime * 54f) * shakeAmt * 0.22f : 0f;
        cam.Position = new Vector3(camX + sx, camY + sy, CamZ);
        cam.LookAt(new Vector3(camX, camY - 0.15f, 0f), Vector3.Up);

        // Painterly Hunter sprite pose & squash-and-stretch animation
        hunterNode.Position = new Vector3((float)sim.Hunter.x, (float)sim.Hunter.y, 0f);
        hunterShadow.Visible = sim.Grounded;
        float runSpeed = (float)Math.Abs(sim.Velocity.x);
        float breathe = 1.0f + MathF.Sin((float)animTime * 2.8f) * 0.015f;
        float squashY = sim.Dashing ? 0.88f : !sim.Grounded ? 1.05f : breathe;
        float stretchX = sim.Dashing ? 1.16f : 1.0f / squashY;
        hunterBody.Scale = new Vector3(sim.Facing * stretchX, squashY, 1f);

        float strikeTilt = sim.StrikeLeft > 0 ? (sim.ComboStep == 0 ? -0.18f : 0.12f) : 0f;
        float lean = (sim.Dashing ? -0.22f : Math.Clamp((float)sim.Velocity.x * -0.018f, -0.14f, 0.14f)) + strikeTilt;
        float bob = sim.Grounded && runSpeed > 0.4f ? MathF.Abs(MathF.Sin((float)animTime * 13f)) * 0.09f : 0f;
        hunterBody.Position = new Vector3(0, bob, 0);
        hunterBody.Rotation = new Vector3(0, 0, lean);

        bool staffMode = sim.Form == TrickForm.ClockworkStaff;
        sabreSprite.Visible = !staffMode;
        staffSprite.Visible = staffMode;
        lanternPivot.Position = staffMode ? new Vector3(-0.08f, 0.96f, -0.06f) : new Vector3(0.56f, 1.08f, -0.06f);

        float hurtFlash = (float)Math.Clamp(sim.HurtFlash, 0, 1);
        sabreMat.SetShaderParameter("flash_amount", hurtFlash * 0.75f);
        sabreMat.SetShaderParameter("flash_color", new Vector3(1.0f, 0.32f, 0.24f));
        staffMat.SetShaderParameter("flash_amount", hurtFlash * 0.75f);
        staffMat.SetShaderParameter("flash_color", new Vector3(1.0f, 0.32f, 0.24f));

        parryCone.Visible = sim.Parrying || parryFlash > 0;
        slashArc.Visible = slashFlash > 0;
        if (slashArc.MaterialOverride is ShaderMaterial sm)
        {
            sm.SetShaderParameter("glow_color", sim.StrikeWasCharged ? new Vector3(1.0f, 0.78f, 0.26f) : new Vector3(0.55f, 0.94f, 1.0f));
            sm.SetShaderParameter("intensity", (float)(slashFlash / 0.16) * 1.15f);
        }

        // Orbiting Charge pips & Ember Rally sparks
        for (int i = 0; i < chargeOrbs.Length; i++)
        {
            chargeOrbs[i].Visible = i < sim.Charge;
            if (chargeOrbs[i].Visible)
            {
                float a = (float)animTime * 3.8f + i * (MathF.Tau / Math.Max(1, sim.Charge));
                chargeOrbs[i].Position = new Vector3(MathF.Cos(a) * 0.72f, 1.35f + MathF.Sin(a) * 0.38f, 0.28f);
            }
        }
        for (int i = 0; i < rallyEmbers.Length; i++)
        {
            rallyEmbers[i].Visible = sim.RallyLeft > 0;
            if (rallyEmbers[i].Visible)
            {
                float a = (float)animTime * 6.0f + i * (MathF.Tau / rallyEmbers.Length);
                float r = 0.62f + 0.16f * MathF.Sin((float)animTime * 8f + i);
                rallyEmbers[i].Position = new Vector3(MathF.Cos(a) * r, 1.10f + MathF.Sin(a) * 0.45f, 0.32f);
            }
        }

        // Dynamic world-space warm amber lantern sync across ALL 2.5D shaders!
        float flicker = 0.95f + 0.05f * MathF.Sin((float)animTime * 9.5f) * MathF.Cos((float)animTime * 6.1f);
        float lanternEnergy = (sim.Parrying ? 1.85f : 1.10f + sim.Charge * 0.14f) * flicker;
        var lPos = new Vector3((float)sim.Hunter.x + sim.Facing * (staffMode ? 0.05f : 0.56f), (float)sim.Hunter.y + 1.12f, 0.28f);
        lanternLight.Position = lPos;
        lanternLight.LightEnergy = 3.2f * lanternEnergy;

        var hPos = new Vector3((float)sim.Hunter.x, (float)sim.Hunter.y, 0f);
        foreach (var m in lanternMaterials)
        {
            m.SetShaderParameter("lantern_pos", lPos);
            m.SetShaderParameter("lantern_energy", lanternEnergy);
        }
        foreach (var m in cutawayMaterials)
            m.SetShaderParameter("hunter_pos", hPos);

        // Rotate Entrance Hall background clockwork gears
        foreach (var (node, spd) in spinningGears)
            node.RotateZ(spd * fdt);

        // Sync Painterly 2.5D Enemies (art faces LEFT -> unflipped when e.Facing == -1!)
        foreach (var e in sim.Enemies)
        {
            if (!enemyVisuals.TryGetValue(e.Id, out var ev)) continue;
            ev.Root.Visible = e.Alive;
            if (!e.Alive) continue;

            ev.Root.Position = new Vector3((float)e.Position.x, (float)e.Position.y, 0f);
            float faceScale = -e.Facing;
            float idleY = e.Flying
                ? 1.0f + MathF.Sin((float)animTime * 14f + e.Id) * 0.08f
                : 1.0f + MathF.Sin((float)animTime * 3.2f + e.Id) * 0.02f;
            float windScale = e.State == Enemy25DState.Windup ? 1.0f + 0.08f * (float)e.WindupProgress : 1.0f;
            ev.Body.Scale = new Vector3(faceScale * windScale, idleY * windScale, 1f);

            float rotZ = e.State switch
            {
                Enemy25DState.Launched => (float)e.Tumble,
                Enemy25DState.Staggered => 0.22f * e.Facing,
                Enemy25DState.Windup => 0.18f * e.Facing * (float)e.WindupProgress,
                Enemy25DState.Attack => -0.24f * e.Facing,
                _ => 0f
            };
            ev.Body.Rotation = new Vector3(0, 0, rotZ);

            // Crisp hit-flash white / parry-flash gold / stagger amber tint on painterly sprite
            if (e.Flash > 0.08)
            {
                ev.SpriteMat.SetShaderParameter("flash_amount", (float)Math.Clamp(e.Flash, 0, 1));
                ev.SpriteMat.SetShaderParameter("flash_color", new Vector3(1.0f, 0.96f, 0.88f));
            }
            else if (e.InParryFlash)
            {
                ev.SpriteMat.SetShaderParameter("flash_amount", 0.35f);
                ev.SpriteMat.SetShaderParameter("flash_color", new Vector3(1.0f, 0.92f, 0.55f));
            }
            else if (e.State == Enemy25DState.Staggered)
            {
                ev.SpriteMat.SetShaderParameter("flash_amount", 0.28f);
                ev.SpriteMat.SetShaderParameter("flash_color", new Vector3(1.0f, 0.78f, 0.28f));
            }
            else
            {
                ev.SpriteMat.SetShaderParameter("flash_amount", 0.0f);
            }

            // Unmistakable Crimson -> White-Gold Parry-Window Telegraph
            ev.TelegraphRing.Visible = e.State == Enemy25DState.Windup;
            if (ev.TelegraphRing.Visible)
            {
                float sc = 1.35f - 0.55f * (float)e.WindupProgress;
                ev.TelegraphRing.Scale = new Vector3(sc, sc, sc);
                ev.TeleMat.AlbedoColor = e.InParryFlash ? new Color(1.0f, 0.96f, 0.72f, 0.95f) : new Color(1.0f, 0.22f, 0.16f, 0.82f);
                ev.TeleMat.Emission = e.InParryFlash ? new Color(1.0f, 0.94f, 0.60f) : new Color(1.0f, 0.22f, 0.14f);
            }

            for (int p = 0; p < ev.HpPips.Count; p++)
                ev.HpPips[p].Visible = p < e.Hp;
        }

        // Sync Censer Fire-Orbs
        while (orbPool.Count < sim.Orbs.Count)
        {
            var mi = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.24f, Height = 0.48f }, MaterialOverride = MakeEmissiveMat(new Color(1.0f, 0.54f, 0.14f), 3.0f) };
            fxRoot.AddChild(mi);
            orbPool.Add(mi);
        }
        for (int i = 0; i < orbPool.Count; i++)
        {
            bool active = i < sim.Orbs.Count;
            orbPool[i].Visible = active;
            if (active)
            {
                var o = sim.Orbs[i];
                orbPool[i].Position = new Vector3((float)o.Position.x, (float)o.Position.y, 0.22f);
                if (orbPool[i].MaterialOverride is StandardMaterial3D om)
                    om.Emission = o.Reflected ? new Color(0.45f, 0.95f, 1.0f) : new Color(1.0f, 0.48f, 0.12f);
            }
        }

        // Animate diagonal storm rain & floating yellow-green dust motes
        float t = (float)animTime;
        foreach (var r in rainDrops)
        {
            float fall = (r.BaseY - t * r.Speed + r.Phase) % 10.5f;
            if (fall < 0) fall += 10.5f;
            float drift = (10.5f - fall) * 0.25f;
            r.Mesh.Position = new Vector3(r.BaseX + drift, fall - 0.5f, r.Z);
        }
        foreach (var m in dustMotes)
        {
            float mx = m.BaseX + MathF.Sin(t * 0.55f + m.Phase) * 0.55f;
            float my = m.BaseY + MathF.Cos(t * 0.42f + m.Phase * 1.3f) * 0.35f;
            m.Mesh.Position = new Vector3(mx, my, m.Z);
        }

        // Animate burst sparks
        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var sp = sparks[i];
            sp.Age += fdt;
            if (sp.Age >= sp.Life)
            {
                sp.Mesh.QueueFree();
                sparks.RemoveAt(i);
                continue;
            }
            sp.Vel.Y -= 12.0f * fdt;
            sp.Mesh.Position += sp.Vel * fdt;
            float sc = 1.0f - sp.Age / sp.Life;
            sp.Mesh.Scale = new Vector3(sc, sc, sc);
        }
    }

    // -------------------------------------------------------------------------
    // HEADLESS SMOKE CHECK (--vigil25d --smoke=file.txt)
    // -------------------------------------------------------------------------
    private void RunSmokeAndQuit()
    {
        for (int i = 0; i < 180; i++)
        {
            var inp = new Input25D(
                MoveX: 1.0,
                Jump: i == 30,
                Dash: i == 60,
                Strike: i == 95,
                Parry: i == 110,
                Transform: i == 80);
            sim.Step(inp);
        }
        SyncVisuals(1.0 / 60.0);
        string report = $"vigil25d ok zone={sim.CurrentZone} hunter=({sim.Hunter.x:F2},{sim.Hunter.y:F2}) form={sim.Form} enemies={sim.Enemies.Count} mats={lanternMaterials.Count}";
        File.WriteAllText(smokePath!, report + "\n");
        GD.Print(report);
        quitQueued = true;
        GetTree().Quit(0);
    }

    private static StandardMaterial3D MakeEmissiveMat(Color col, float energy) => new()
    {
        AlbedoColor = col,
        EmissionEnabled = true,
        Emission = col,
        EmissionEnergyMultiplier = energy,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };
}
