using System.Threading.Tasks;
using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Siege;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Playable 512x512 m 360-degree Concentric Citadel Siege (Belagerung.bat / --siege):
/// Attack-on-Titan-style triple ring fortress (Wall Maria R=112 m -> Wall Rose R=66 m -> Wall Sina R=32 m -> High Keep),
/// attacks from all 4 cardinal flanks, tactical flank-switching AI, 3 towering Boss archetypes,
/// 4 corner Citadel Trebuchets, dual NW/SE high mountain reservoir dams, and autonomous Kampfstab defenders.
/// </summary>
public sealed partial class SiegeRoom : Node3D
{
    private SiegeSimulation sim = null!;
    private SiegeHud hud = null!;
    private SiegeRubble rubble = null!;
    private SiegeUnitRenderer unitRenderer = null!;
    private SiegeAudio audio = null!;
    private SiegeEnvironmentBuilder.KeepRig keepRig = null!;
    private Node3D? districtTowns;
    private Node3D? districtLandmarks;
    private List<SiegeEnvironmentBuilder.DistrictFlagRig> districtFlags = new();
    private SiegeEnvironmentBuilder.ScenerySet scenery = null!;
    private MeshInstance3D outerMountains = null!;
    private Camera3D cam = null!;
    private global::Godot.Environment environment = null!;
    private readonly HashSet<string> without = new();
    private Node3D wallRoot = null!;
    private readonly Node3D[] trebRoots = new Node3D[4];
    private readonly Node3D[] trebArms = new Node3D[4];
    private readonly double[] trebRecoil = new double[4];
    private readonly Dictionary<int, MeshInstance3D> blockNodes = new();
    private readonly Dictionary<int, Node3D> towerCaps = new();

    private MeshInstance3D terrainNode = null!;
    private ArrayMesh terrainMesh = new();
    private MeshInstance3D waterNode = null!;
    private ArrayMesh waterMesh = new();
    private ShaderMaterial terrainMat = null!;
    private ShaderMaterial waterMat = null!;
    private ShaderMaterial stoneMat = null!;

    private MeshInstance3D aimRing = null!;
    private MeshInstance3D ghostBlock = null!;
    private MeshInstance3D arcLine = null!;
    private ImmediateMesh arcImm = new();

    private sealed class ActiveShot
    {
        public required ShotPlan Plan;
        public required MeshInstance3D Boulder;
        public double Elapsed;
        public double TrailTimer;
    }

    private sealed class Puff
    {
        public required MeshInstance3D Node;
        public Vector3 Vel;
        public double Age, Life;
        public bool Gravity;
        public float StartScale;
    }

    private readonly List<ActiveShot> shots = new();
    private readonly List<Puff> puffs = new();
    private readonly List<(MeshInstance3D Node, double Age, double Life, StandardMaterial3D Mat)> hitFlashes = new();
    private readonly List<(int BlockId, double Age, double Life, StandardMaterial3D OverlayMat)> blockFlashes = new();
    private readonly Queue<(Vector3d Target, double Radius, int Seed)> pendingCuts = new();
    private (Vector3d Target, double Radius, int Seed)? activeCutSpec;
    private Task<WallImpactResult>? queuedCutTask;

    // Closer low-haze overview showing all 3 concentric rings, breaches, and danger flanks clearly
    private Vector3 camTarget = new(0.0f, 14.0f, 0.0f);
    private double camYaw = 0.72, camPitch = 0.68, camDist = 205.0;
    private double shakeIntensity;
    private double animClock;
    private bool orbiting;
    private bool digging;
    private double terrainTimer, waterMeshTimer, sceneryTimer;
    private bool terrainDirty = true;
    private bool sceneryDirty;
    private uint seed = 7;

    private Vector3d hoverTarget = new(0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 4.0);
    private bool hoverHitsWall;

    private bool demo;
    private string? shotPath, smokePath;
    private int[] stops = { 210 };
    private int stopIdx, steps, waitFrames;
    private double accumulator;
    private readonly Random rng = new(13);

    public override void _Ready()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a == "--demo") demo = true;
            if (a.StartsWith("--shot=")) shotPath = a[7..];
            if (a.StartsWith("--at=")) stops = a[5..].Split(',').Select(int.Parse).ToArray();
            if (a.StartsWith("--smoke=")) (smokePath, demo) = (a[8..], true);
            if (a.StartsWith("--without=")) without.UnionWith(a[10..].Split(','));
        }

        SetupEnvironment();
        SetupMaterials();
        SetupHud();
        BuildWorld(seed);
        // pictures from the command line are taken with everything on, on any machine
        ApplyPicture(Picture.Choose(shotPath != null ? PictureLevel.High : null));

        if (demo && smokePath == null)
        {
            sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
            // Make the demo showcase all 3 giant Bosses AND all 5 new distinctive enemy archetypes!
            sim.Waves.SpawnEnemy(EnemyKind.BossBreaker, new Vector3d(0.0, 152.0, sim.Terrain.SampleHeight(0.0, 152.0)), FlankDir.North);
            sim.Waves.SpawnEnemy(EnemyKind.BossTitan, new Vector3d(152.0, 0.0, sim.Terrain.SampleHeight(152.0, 0.0)), FlankDir.East);
            sim.Waves.SpawnEnemy(EnemyKind.BossWarlord, new Vector3d(0.0, -162.0, sim.Terrain.SampleHeight(0.0, -162.0)), FlankDir.South);
            sim.Waves.SpawnEnemy(EnemyKind.SiegeTower, new Vector3d(-136.0, 0.0, sim.Terrain.SampleHeight(-136.0, 0.0)), FlankDir.West);
            sim.Waves.SpawnEnemy(EnemyKind.WarShaman, new Vector3d(-20.0, -150.0, sim.Terrain.SampleHeight(-20.0, -150.0)), FlankDir.South);
            for (int i = 0; i < 4; i++)
            {
                double ang = 0.55 + i * 0.09;
                double sx = Math.Cos(ang) * 148.0, sy = Math.Sin(ang) * 148.0;
                sim.Waves.SpawnEnemy(EnemyKind.ShieldBearer, new Vector3d(sx, sy, sim.Terrain.SampleHeight(sx, sy)), FlankDir.East);
                double px = 148.0 + (i - 1.5) * 4.5, py = -32.0 + i * 3.0;
                sim.Waves.SpawnEnemy(EnemyKind.PowderRunner, new Vector3d(px, py, sim.Terrain.SampleHeight(px, py)), FlankDir.East);
            }
            for (int i = 0; i < 3; i++)
            {
                double gx = -84.0 - i * 4.0, gy = -84.0 - i * 4.0;
                sim.Waves.SpawnEnemy(EnemyKind.Grappler, new Vector3d(gx, gy, sim.Terrain.SampleHeight(gx, gy)), FlankDir.South);
            }
            for (int i = 0; i < 12; i++)
            {
                double x = (i - 5.5) * 4.5;
                sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(x, -168.0, sim.Terrain.SampleHeight(x, -168.0)), FlankDir.South);
            }
            hud.Toast("360°-Belagerung! Türme, Schamanen, Pulverläufer & Bosse!");
        }

        if (smokePath != null)
            RunSmoke();
    }

    /// <summary>Evening: a low warm sun against blue shade, so that walls get depth and every breach stands out.</summary>
    private void SetupEnvironment()
    {
        var sun = new DirectionalLight3D
        {
            LightColor = new Color(1.0f, 0.80f, 0.60f),
            LightEnergy = 1.55f,
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = 420f,
            DirectionalShadowBlendSplits = true,
            ShadowNormalBias = 1.5f,
            RotationDegrees = new Vector3(-23, 128, 0)
        };
        AddChild(sun);

        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.14f, 0.21f, 0.38f),
            SkyHorizonColor = new Color(0.78f, 0.60f, 0.48f),
            GroundBottomColor = new Color(0.10f, 0.11f, 0.13f),
            GroundHorizonColor = new Color(0.46f, 0.40f, 0.38f),
            SunAngleMax = 22f
        };
        environment = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            // the shade gets its own cool colour, not the sky's, which is warm at the horizon
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.48f, 0.60f, 0.84f),
            AmbientLightEnergy = 0.66f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
            // contact shadows: houses, stones and walls stand on the ground (radius in metres)
            SsaoRadius = 3.0f,
            SsaoIntensity = 4.0f,
            SsaoPower = 1.5f,
            SsaoLightAffect = 0.4f,
            // only what is brighter than a lit wall shines: fire, embers, hits
            GlowIntensity = 0.7f,
            GlowBloom = 0.0f,
            GlowHdrThreshold = 1.1f,
            GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive,
            FogEnabled = true,
            FogLightColor = new Color(0.50f, 0.52f, 0.60f),
            FogDensity = 0.00022f,
            FogSkyAffect = 0.08f
        };
        AddChild(new WorldEnvironment { Environment = environment });
        AddChild(cam = new Camera3D { Fov = 52, Near = 0.8f, Far = 1450 });
        cam.MakeCurrent();
        UpdateCamera();

        audio = new SiegeAudio();
        AddChild(audio);
    }

    /// <summary>
    /// The three graphics settings of the villa (--picture=low|medium|high, else by graphics card; F6 changes them in the game).
    /// Low has neither contact shadows nor glow; --without=corners,glow switches one of them off alone.
    /// </summary>
    private void ApplyPicture(PictureLevel level)
    {
        Picture.Apply(this, level);
        bool more = level > PictureLevel.Low;
        environment.SsaoEnabled = more && StrongLight.Runs && !without.Contains("corners");
        environment.GlowEnabled = more && !without.Contains("glow");
    }

    private void SetupMaterials()
    {
        terrainMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Siege/Shaders/siege_terrain.gdshader") };
        waterMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Siege/Shaders/siege_water.gdshader") };
        stoneMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Siege/Shaders/siege_stone.gdshader") };

        AddChild(terrainNode = new MeshInstance3D { Mesh = terrainMesh, MaterialOverride = terrainMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        AddChild(waterNode = new MeshInstance3D { Mesh = waterMesh, MaterialOverride = waterMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(wallRoot = new Node3D { Name = "Wall" });

        unitRenderer = new SiegeUnitRenderer();
        AddChild(unitRenderer);

        aimRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 3.6f, OuterRadius = 4.6f, Rings = 24, RingSegments = 10 },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.78f, 0.24f, 0.88f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
            Visible = false
        };
        AddChild(aimRing);

        ghostBlock = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(11.0f, 7.6f, 7.2f) },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.95f, 0.85f, 0.45f, 0.42f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
            Visible = false
        };
        AddChild(ghostBlock);

        arcLine = new MeshInstance3D
        {
            Mesh = arcImm,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.88f, 0.48f, 0.82f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
            Visible = false
        };
        AddChild(arcLine);
    }

    private void SetupHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        hud = new SiegeHud { Quiet = shotPath != null };
        hud.ToolSelected += t =>
        {
            hud.ActiveTool = t;
            hud.Toast(t == SiegeTool.Catapult ? "4-Ecken-Tribock" : t == SiegeTool.Dig ? "Graben / Shift = Damm" : t == SiegeTool.Block ? $"Mauer ({sim.Waves.Progression.BlockStoneCost:0} m³)" : "Stabwächter rufen");
        };
        hud.StartWaveClicked += StartWave;
        hud.CounterAttackClicked += TriggerCounterAttack;
        hud.BreachClicked += TriggerDamBreach;
        hud.MiddleBreachClicked += TriggerMiddleDamBreach;
        hud.SandboxToggled += ToggleSandbox;
        hud.NewValleyClicked += () =>
        {
            if (sim.Waves.Phase == SiegePhase.Victory || sim.Waves.Phase == SiegePhase.Defeat)
                BuildWorld(seed + 1);
            else
            {
                hud.ShowHelp = false;
                hud.ShowDraft = false;
                hud.ShowConfirmNew = true;
            }
        };
        hud.ConfirmNewClicked += () => { hud.ShowConfirmNew = false; BuildWorld(seed + 1); };
        hud.CancelConfirmClicked += () => hud.ShowConfirmNew = false;
        hud.ResetClicked += () => BuildWorld(seed);
        hud.ResumeClicked += () => hud.ShowHelp = false;
        hud.QuitClicked += () => GetTree().Quit();
        hud.OpenDraftClicked += OpenDraft;
        hud.UpgradeChosen += ChooseUpgrade;
        hud.ContinueEndlessClicked += () =>
        {
            var ev = new SiegeStepEvents();
            sim.Waves.ContinueEndless(sim.Terrain, sim.Wall, ev);
            foreach (var t in ev.Toasts) hud.Toast(t);
            if (!hud.Quiet && sim.Waves.Progression.PendingDrafts > 0)
                hud.ShowDraft = true;
        };
        layer.AddChild(hud);
    }

    private void OpenDraft()
    {
        if (sim.Waves.Progression.PendingDrafts > 0)
        {
            hud.ShowHelp = false;
            hud.ShowDraft = true;
        }
    }

    private void ChooseUpgrade(SiegeUpgradeId id)
    {
        var ev = new SiegeStepEvents();
        if (sim.Waves.Progression.ChooseUpgrade(id, sim.Waves, ev))
        {
            audio.PlayParry();
            foreach (var t in ev.Toasts) hud.Toast(t);
            if (sim.Waves.Progression.PendingDrafts <= 0)
                hud.ShowDraft = false;
        }
    }

    private void BuildWorld(uint newSeed)
    {
        seed = newSeed;
        pendingCuts.Clear();
        activeCutSpec = null;
        queuedCutTask = null;
        foreach (var s in shots) s.Boulder.QueueFree();
        shots.Clear();
        foreach (var p in puffs) p.Node.QueueFree();
        puffs.Clear();
        foreach (var hf in hitFlashes) hf.Node.QueueFree();
        hitFlashes.Clear();
        blockFlashes.Clear();
        foreach (var kv in blockNodes) kv.Value.QueueFree();
        blockNodes.Clear();
        foreach (var kv in towerCaps) kv.Value.QueueFree();
        towerCaps.Clear();
        foreach (var df in districtFlags) df.Root.QueueFree();
        districtFlags.Clear();
        districtTowns?.QueueFree();
        districtLandmarks?.QueueFree();
        outerMountains?.QueueFree();
        keepRig?.Root.QueueFree();
        scenery?.Root.QueueFree();
        rubble?.QueueFree();
        unitRenderer?.ClearAll();

        sim = new SiegeSimulation(seed);
        var analysis = sim.Terrain.AnalyzeBasins();

        rubble = new SiegeRubble(sim, stoneMat);
        AddChild(rubble);

        outerMountains = SiegeEnvironmentBuilder.BuildSurroundingMountains(sim.Terrain, terrainMat);
        AddChild(outerMountains);

        keepRig = SiegeEnvironmentBuilder.BuildCastleKeep(sim.Terrain);
        AddChild(keepRig.Root);

        // Mount 4 cardinal Trebuchets atop the High Keep bastions for full 360-degree coverage
        for (int i = 0; i < 4; i++)
        {
            (trebRoots[i], trebArms[i]) = SiegeMeshBuilder.BuildCatapult();
            trebRoots[i].Scale = new Vector3(2.1f, 2.1f, 2.1f);
            keepRig.TrebuchetMounts[i].AddChild(trebRoots[i]);
            trebRecoil[i] = 0;
        }

        districtTowns = SiegeEnvironmentBuilder.BuildDistrictTowns(sim.Terrain);
        AddChild(districtTowns);

        districtLandmarks = SiegeEnvironmentBuilder.BuildDistrictLandmarks(sim.Terrain);
        AddChild(districtLandmarks);

        districtFlags = SiegeEnvironmentBuilder.BuildDistrictFlags(sim.Waves.Districts);
        foreach (var df in districtFlags) AddChild(df.Root);

        scenery = SiegeEnvironmentBuilder.BuildScenery(sim.Terrain, sim.Water);
        AddChild(scenery.Root);

        foreach (var block in sim.Wall.Blocks)
            AddWallNode(block);

        SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh);
        SiegeMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Water, waterMesh);
        terrainDirty = false;
        sceneryDirty = false;
        SyncHud(analysis.BasinCount);
        hud.ShowHelp = false;
        hud.ShowDraft = false;
        hud.ShowConfirmNew = false;
        steps = 0; waitFrames = 0; stopIdx = 0;
    }

    private void AddWallNode(WallBlock block)
    {
        var mesh = SiegeMeshBuilder.BuildStoneMesh(block.Mesh, block.IsTower);
        var inst = new MeshInstance3D { Mesh = mesh, MaterialOverride = stoneMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        wallRoot.AddChild(inst);
        blockNodes[block.Id] = inst;

        if (block.IsTower && block.Course >= 2)
        {
            var top = SiegeMeshBuilder.ToGodot(new Vector3d(block.Bounds.Center.x, block.Bounds.Center.y, block.Bounds.Max.z));
            Color capCol = block.Tier switch { 1 => new Color(0.21f, 0.26f, 0.34f), 2 => new Color(0.24f, 0.30f, 0.34f), _ => new Color(0.40f, 0.18f, 0.16f) };
            var cap = SiegeEnvironmentBuilder.BuildTowerRoofCap(top, capCol);
            wallRoot.AddChild(cap);
            towerCaps[block.Id] = cap;
        }
    }

    private void RemoveWallNode(int id)
    {
        if (blockNodes.TryGetValue(id, out var n)) { n.QueueFree(); blockNodes.Remove(id); }
        if (towerCaps.TryGetValue(id, out var cap)) { cap.QueueFree(); towerCaps.Remove(id); }
    }

    private void StartWave()
    {
        if (sim.Waves.SandboxMode) sim.Waves.SandboxMode = false;
        if (sim.Waves.Phase == SiegePhase.Build)
        {
            hud.ShowDraft = false;
            var ev = new SiegeStepEvents();
            sim.Waves.StartNextWave(sim.Terrain, sim.Wall, ev);
            audio.PlayWaveBell();
            foreach (var t in ev.Toasts) hud.Toast(t);
        }
    }

    private void TriggerCounterAttack()
    {
        var ev = new SiegeStepEvents();
        var (target, ok) = sim.LaunchCounterAttack(ev);
        if (!ok) { hud.Toast($"Nicht genug Stein ({sim.Waves.Progression.CounterAttackCost:0} m³)!"); return; }
        audio.PlayWaveBell();
        if (target != null)
            SpawnPuffs(SiegeMeshBuilder.ToGodot(target.Center.xy, target.Center.z + 4.0), 14, new Color(0.32f, 0.78f, 1.0f), 8.0f, gravity: false, maxRadius: 1.4f, alpha: 0.76f);
        foreach (var t in ev.Toasts) hud.Toast(t);
    }

    private void ToggleSandbox()
    {
        if (sim.Waves.SandboxMode) { sim.Waves.SandboxMode = false; hud.Toast("Wellenmodus aktiv"); }
        else { sim.Waves.ForceBuildPhaseForSandbox(); hud.Toast("Freies Spiel — unbegrenzter Stein & Erde"); }
    }

    private void SyncHud(int? basins = null)
    {
        hud.Sim = sim;
        hud.Cam = cam;
        hud.Seed = sim.Seed;
        hud.Phase = sim.Waves.Phase;
        hud.WaveNumber = sim.Waves.WaveNumber;
        hud.SandboxMode = sim.Waves.SandboxMode;
        hud.KeepHp = sim.Waves.KeepHp;
        hud.KeepMaxHp = sim.Waves.KeepMaxHp;
        hud.StoneBudget = sim.Waves.StoneBudget;
        hud.AliveEnemies = sim.Waves.AliveEnemyCount;
        hud.AliveDefenders = sim.Waves.AliveDefenderCount;
        hud.DrownedEnemies = sim.Waves.EnemiesDrowned;
        hud.FriendlyFireKills = sim.Waves.FriendlyFireKills;
        hud.DefeatedEnemies = sim.Waves.EnemiesDefeated;
        hud.BossesDefeated = sim.Waves.BossesDefeated;
        hud.Recaptures = sim.Waves.DistrictsRecaptured;
        hud.MoatWater = sim.Water.MoatVolume();
        hud.BreachedVol = sim.TotalBreachedVolume;
        hud.CollapsedCount = sim.TotalCollapsedCount;
        hud.LastBoolMs = sim.LastBooleanMs;
        hud.Districts = sim.Waves.Districts;
        hud.ComputingCut = pendingCuts.Count > 0 || queuedCutTask is { IsCompleted: false };
        if (basins is { } b) hud.BasinCount = b;

        if (keepRig != null)
        {
            var rel = sim.Waves.Progression.Relics;
            keepRig.TrophyBreaker.Visible = rel.ColossusCounterweight;
            keepRig.TrophyWarlord.Visible = rel.StolenWarhorn;
            keepRig.TrophyTitan.Visible = rel.TitanHeart;
        }
    }

    private void TriggerDamBreach()
    {
        bool wasBreached = sim.NwDamBreached;
        var ev = new SiegeStepEvents();
        if (!sim.ToggleNorthwestDam(ev))
        {
            foreach (var t in ev.Toasts) hud.Toast(t);
            return;
        }
        terrainDirty = true; sceneryDirty = true;
        if (!wasBreached)
        {
            shakeIntensity = Math.Max(shakeIntensity, 1.4);
            audio.PlayDamBreach();
            SpawnPuffs(SiegeMeshBuilder.ToGodot(sim.Terrain.DamSaddle, 20.0), 22, new Color(0.60f, 0.48f, 0.34f), 14.0f, gravity: false, maxRadius: 2.2f);
        }
        else audio.PlayPlaceBlock();
        foreach (var t in ev.Toasts) hud.Toast(t);
    }

    private void TriggerMiddleDamBreach()
    {
        bool wasBreached = sim.SeDamBreached;
        var ev = new SiegeStepEvents();
        if (!sim.ToggleSoutheastDam(ev))
        {
            foreach (var t in ev.Toasts) hud.Toast(t);
            return;
        }
        terrainDirty = true; sceneryDirty = true;
        if (!wasBreached)
        {
            shakeIntensity = Math.Max(shakeIntensity, 1.4);
            audio.PlayDamBreach();
            SpawnPuffs(SiegeMeshBuilder.ToGodot(sim.Terrain.MiddleDamSaddle, 19.0), 22, new Color(0.60f, 0.48f, 0.34f), 14.0f, gravity: false, maxRadius: 2.2f);
        }
        else audio.PlayPlaceBlock();
        foreach (var t in ev.Toasts) hud.Toast(t);
    }

    private void FirePlayerVolley(Vector3d target, bool hitsWall)
    {
        if (!sim.TryConsumeTrebuchetReload())
        {
            hud.Toast($"Tribock lädt nach ({sim.TrebuchetReloadRemaining:0.0} s)");
            return;
        }
        var origin = sim.NextTrebuchetOrigin(target);
        FireShotFrom(origin, target, hitsWall, false);
        if (sim.Waves.Progression.Has(SiegeUpgradeId.TwinSalvo))
        {
            var offset = new Vector3d((rng.NextDouble() - 0.5) * 8.0, (rng.NextDouble() - 0.5) * 8.0, 0);
            FireShotFrom(origin, target + offset, hitsWall, false);
        }
    }

    private void FireShotFrom(Vector3d origin, Vector3d target, bool hitsWall, bool isEnemy, double radius = SiegeSimulation.DefaultCraterRadius)
    {
        var plan = sim.PlanShotFrom(origin, target, hitsWall, isEnemy, radius);
        float bScale = isEnemy ? 1.0f : (float)sim.Waves.Progression.TrebuchetBoulderScale;
        var boulder = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1.6f * bScale, Height = 3.2f * bScale, RadialSegments = 10, Rings = 6 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = isEnemy ? new Color(0.32f, 0.24f, 0.22f) : new Color(0.48f, 0.46f, 0.42f), Roughness = 0.90f },
            Position = SiegeMeshBuilder.ToGodot(origin),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(boulder);

        var shot = new ActiveShot { Plan = plan, Boulder = boulder };
        shots.Add(shot);
        audio.PlayCatapultFire();
        if (!isEnemy)
        {
            int idx = (int)SiegeTerrain.ClassifyFlank(target.x, target.y);
            trebRoots[idx].LookAt(SiegeMeshBuilder.ToGodot(target), Vector3.Up);
            trebRoots[idx].RotateY(Mathf.Pi);
            trebRecoil[idx] = 1.0;
        }
    }

    private void SetCameraPreset(int idx)
    {
        switch (idx)
        {
            case 1: camTarget = new Vector3(0.0f, 14.0f, 0.0f); camYaw = 0.72; camPitch = 0.68; camDist = 205.0; break;
            case 2: camTarget = new Vector3(0.0f, 8.0f, -110.0f); camYaw = 0.45; camPitch = 0.50; camDist = 115.0; break;
            case 3: camTarget = new Vector3(110.0f, 8.0f, 0.0f); camYaw = 1.95; camPitch = 0.50; camDist = 115.0; break;
            case 4: camTarget = new Vector3(0.0f, 8.0f, 110.0f); camYaw = 3.45; camPitch = 0.50; camDist = 115.0; break;
            case 5: camTarget = new Vector3(-110.0f, 8.0f, 0.0f); camYaw = 4.95; camPitch = 0.50; camDist = 115.0; break;
        }
    }

    private void SpawnPuffs(Vector3 at, int count, Color color, float spread, bool gravity, float maxRadius = 2.0f, float alpha = 0.68f, bool fire = false)
    {
        var mat = new StandardMaterial3D { AlbedoColor = new Color(color, alpha), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 1.0f };
        if (fire) (mat.EmissionEnabled, mat.Emission, mat.EmissionEnergyMultiplier) = (true, color, 2.2f);
        for (int i = 0; i < count; i++)
        {
            float r = Math.Max(0.4f, maxRadius * (0.5f + (float)rng.NextDouble() * 0.5f));
            var m = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 6, Rings = 4 },
                MaterialOverride = mat,
                Position = at + new Vector3(((float)rng.NextDouble() - 0.5f) * spread * 0.5f, (float)rng.NextDouble() * 1.5f, ((float)rng.NextDouble() - 0.5f) * spread * 0.5f)
            };
            AddChild(m);
            puffs.Add(new Puff { Node = m, Vel = new Vector3(((float)rng.NextDouble() - 0.5f) * spread, 3.0f + (float)rng.NextDouble() * 6.0f, ((float)rng.NextDouble() - 0.5f) * spread), Life = 0.7 + rng.NextDouble() * 0.7, Gravity = gravity, StartScale = 1.0f });
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (shotPath != null) return;
        if (hud.ShowConfirmNew)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } cmb)
                hud.TryClick(cmb.Position);
            else if (e is InputEventKey { Pressed: true, Echo: false } ck)
            {
                if (ck.PhysicalKeycode is Key.Enter or Key.KpEnter) { hud.ShowConfirmNew = false; BuildWorld(seed + 1); }
                else if (ck.PhysicalKeycode == Key.Escape) hud.ShowConfirmNew = false;
            }
            return;
        }
        if (hud.ShowHelp)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } hmb)
                hud.TryClick(hmb.Position);
            if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape }) hud.ShowHelp = false;
            return;
        }
        if (hud.ShowDraft)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } dmb)
                hud.TryClick(dmb.Position);
            else if (e is InputEventKey { Pressed: true, Echo: false } dk)
            {
                var choices = sim.Waves.Progression.CurrentChoices;
                if (dk.PhysicalKeycode == Key.Key1 && choices.Count > 0) ChooseUpgrade(choices[0].Id);
                else if (dk.PhysicalKeycode == Key.Key2 && choices.Count > 1) ChooseUpgrade(choices[1].Id);
                else if (dk.PhysicalKeycode == Key.Key3 && choices.Count > 2) ChooseUpgrade(choices[2].Id);
                else if (dk.PhysicalKeycode is Key.Escape or Key.U) hud.ShowDraft = false;
            }
            return;
        }

        if (e is InputEventMouseButton mb2)
        {
            if (mb2.ButtonIndex == MouseButton.Right) orbiting = mb2.Pressed;
            if (mb2.ButtonIndex == MouseButton.WheelUp && mb2.Pressed) camDist = Math.Max(42.0, camDist - 12.0);
            if (mb2.ButtonIndex == MouseButton.WheelDown && mb2.Pressed) camDist = Math.Min(420.0, camDist + 14.0);
            if (mb2.ButtonIndex == MouseButton.Left)
            {
                if (mb2.Pressed)
                {
                    if (hud.TryClick(mb2.Position)) return;
                    if (sim.Waves.Phase == SiegePhase.Victory || sim.Waves.Phase == SiegePhase.Defeat) return;
                    UpdateHover(mb2.Position);
                    if (hud.ActiveTool == SiegeTool.Catapult) FirePlayerVolley(hoverTarget, hoverHitsWall);
                    else if (hud.ActiveTool == SiegeTool.Dig) { digging = true; ApplyDigTool(); }
                    else if (hud.ActiveTool == SiegeTool.Block)
                    {
                        double cost = sim.Waves.Progression.BlockStoneCost;
                        if (!sim.TrySpendStone(cost)) { hud.Toast($"Nicht genug Stein ({cost:0} m³)!"); return; }
                        AddWallNode(sim.PlaceBlock(hoverTarget + new Vector3d(0, 0, 3.6)));
                        terrainDirty = true; audio.PlayPlaceBlock();
                    }
                    else if (hud.ActiveTool == SiegeTool.Staff)
                    {
                        var (spawned, ok) = sim.DeployOrRallyStaffDefender(hoverTarget);
                        if (!ok) { hud.Toast("Nicht genug Stein!"); return; }
                        audio.PlayParry();
                        hud.Toast(spawned ? "Stabwächter bereit!" : "Stabwächter gesammelt!");
                    }
                }
                else digging = false;
            }
        }
        else if (e is InputEventMouseMotion mm)
        {
            if (orbiting) { camYaw -= mm.Relative.X * 0.0065; camPitch = Math.Clamp(camPitch + mm.Relative.Y * 0.0055, 0.22, 1.38); }
            UpdateHover(mm.Position);
        }
        else if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (key.PhysicalKeycode)
            {
                case Key.Key1: hud.ActiveTool = SiegeTool.Catapult; break;
                case Key.Key2: hud.ActiveTool = SiegeTool.Dig; break;
                case Key.Key3: hud.ActiveTool = SiegeTool.Block; break;
                case Key.Key4: hud.ActiveTool = SiegeTool.Staff; break;
                case Key.Key5: TriggerCounterAttack(); break;
                case Key.U: OpenDraft(); break;
                case Key.B: TriggerDamBreach(); break;
                case Key.G: TriggerMiddleDamBreach(); break;
                case Key.F: ToggleSandbox(); break;
                case Key.N:
                    if (sim.Waves.Phase == SiegePhase.Victory || sim.Waves.Phase == SiegePhase.Defeat)
                        BuildWorld(seed + 1);
                    else
                        hud.ShowConfirmNew = true;
                    break;
                case Key.R: BuildWorld(seed); break;
                case Key.H: hud.ShowStats = !hud.ShowStats; break;
                case Key.F1: SetCameraPreset(1); break;
                case Key.F2: SetCameraPreset(2); break;
                case Key.F3: SetCameraPreset(3); break;
                case Key.F4: SetCameraPreset(4); break;
                case Key.F5: SetCameraPreset(5); break;
                case Key.F6:
                    var level = (PictureLevel)(((int)Picture.Level + 1) % Enum.GetValues<PictureLevel>().Length);
                    ApplyPicture(level);
                    hud.Toast($"Bild: {Picture.Name(level)}");
                    break;
                case Key.Space:
                    if (sim.Waves.Phase == SiegePhase.Build && !sim.Waves.SandboxMode) StartWave();
                    else FirePlayerVolley(hoverTarget, hoverHitsWall);
                    break;
                case Key.Escape: hud.ShowHelp = true; break;
                case Key.F11:
                    var m = DisplayServer.WindowGetMode();
                    DisplayServer.WindowSetMode(m == DisplayServer.WindowMode.Fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                    break;
            }
        }
    }

    private void ApplyDigTool()
    {
        bool raise = Input.IsPhysicalKeyPressed(Key.Shift);
        if (!sim.TrySpendEarth(2.0)) { hud.Toast("Erde erschöpft"); return; }
        double r = sim.Waves.Progression.DigBrushRadius;
        double d = sim.Waves.Progression.DigBrushDepth;
        if (raise) sim.Terrain.Raise(hoverTarget.xy, r, d);
        else sim.Terrain.Dig(hoverTarget.xy, r, d);
        sim.RebuildNavigation();
        terrainDirty = true; sceneryDirty = true;
        audio.PlayDig();
    }

    private void UpdateHover(Vector2 mousePos)
    {
        Vector3 origin = cam.ProjectRayOrigin(mousePos);
        Vector3 dir = cam.ProjectRayNormal(mousePos);
        var cOrigin = SiegeMeshBuilder.ToCore(origin);
        var cDir = new Vector3d(dir.X, -dir.Z, dir.Y);
        if (hud.ActiveTool != SiegeTool.Dig && sim.Wall.Raycast(cOrigin, cDir, 900.0) is { } wallHit)
        {
            hoverTarget = wallHit.Point; hoverHitsWall = true; return;
        }
        double lo = 1.0, hi = 900.0;
        for (double t = 4.0; t < 900.0; t += 4.5)
        {
            var p = cOrigin + cDir * t;
            if (Math.Abs(p.x) > SiegeTerrain.HalfExtent || Math.Abs(p.y) > SiegeTerrain.HalfExtent) continue;
            if (p.z <= sim.Terrain.SampleHeight(p.x, p.y)) { hi = t; lo = Math.Max(1.0, t - 4.5); break; }
        }
        for (int i = 0; i < 8; i++)
        {
            double mid = 0.5 * (lo + hi);
            var p = cOrigin + cDir * mid;
            if (p.z <= sim.Terrain.SampleHeight(p.x, p.y)) hi = mid; else lo = mid;
        }
        var gHit = cOrigin + cDir * hi;
        gHit.x = Math.Clamp(gHit.x, -SiegeTerrain.HalfExtent + 4.0, SiegeTerrain.HalfExtent - 4.0);
        gHit.y = Math.Clamp(gHit.y, -SiegeTerrain.HalfExtent + 4.0, SiegeTerrain.HalfExtent - 4.0);
        gHit.z = sim.Terrain.SampleHeight(gHit.x, gHit.y);
        hoverTarget = gHit; hoverHitsWall = false;
    }

    private void UpdateCamera()
    {
        Vector3 offset = new((float)(Math.Sin(camYaw) * Math.Cos(camPitch) * camDist), (float)(Math.Sin(camPitch) * camDist), (float)(Math.Cos(camYaw) * Math.Cos(camPitch) * camDist));
        Vector3 shake = shakeIntensity > 0.02 ? new Vector3(((float)rng.NextDouble() - 0.5f) * (float)shakeIntensity, ((float)rng.NextDouble() - 0.5f) * (float)shakeIntensity * 0.6f, ((float)rng.NextDouble() - 0.5f) * (float)shakeIntensity) : Vector3.Zero;
        cam.Position = camTarget + offset + shake;
        cam.LookAt(camTarget + shake * 0.3f, Vector3.Up);
    }

    private void FinalizeWallImpact(WallImpactResult res)
    {
        var ev = new SiegeStepEvents();
        sim.RecordImpact(res, ev);
        foreach (int id in res.RemovedBlockIds) RemoveWallNode(id);
        foreach (var b in res.AddedOrUpdatedBlocks)
        {
            AddWallNode(b);
            if (blockNodes.TryGetValue(b.Id, out var inst))
            {
                var overlay = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    AlbedoColor = new Color(1.0f, 0.35f, 0.12f, 0.65f),
                    EmissionEnabled = true,
                    Emission = new Color(1.0f, 0.30f, 0.08f),
                    EmissionEnergyMultiplier = 2.4f
                };
                inst.MaterialOverlay = overlay;
                blockFlashes.Add((b.Id, 0.0, 0.75, overlay));
            }
        }

        // Expanding glowing hit-section sphere visible even from inside the gate
        var flashMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1.0f, 0.42f, 0.14f, 0.72f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.36f, 0.10f),
            EmissionEnergyMultiplier = 2.6f
        };
        var flashNode = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 4.5f, Height = 9.0f, RadialSegments = 12, Rings = 8 },
            MaterialOverride = flashMat,
            Position = SiegeMeshBuilder.ToGodot(res.HitPoint),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(flashNode);
        hitFlashes.Add((flashNode, 0.0, 0.70, flashMat));

        rubble.Spawn(res.Rubble, res.HitPoint);
        shakeIntensity = Math.Max(shakeIntensity, res.CollapsedCount > 0 ? 1.8 : 0.9);
        audio.PlayWallImpact();
        if (res.CollapsedCount > 0) { audio.PlayWallCollapse(); hud.Toast($"Einsturz! {res.CollapsedCount} Mauerblock{(res.CollapsedCount > 1 ? "e" : "")} gefallen"); }
        foreach (var cp in ev.CrushImpacts)
            SpawnPuffs(SiegeMeshBuilder.ToGodot(cp), 20, new Color(1.0f, 0.72f, 0.22f), 14.0f, gravity: false, maxRadius: 3.0f);
        foreach (var t in ev.Toasts) hud.Toast(t);
        SpawnPuffs(SiegeMeshBuilder.ToGodot(res.HitPoint), 16, new Color(0.55f, 0.48f, 0.39f), 10.0f, gravity: false, maxRadius: 2.8f);
    }

    private void StepDemoScript()
    {
        if (!demo || smokePath != null) return;
        if (steps == 60)
        {
            FireShotFrom(new Vector3d(46, 168, 12), new Vector3d(0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 4.0), true, true, 6.0);
            FireShotFrom(new Vector3d(168, 42, 12), new Vector3d(SiegeTerrain.OuterRadius, 0, SiegeTerrain.Tier1Z + 4.0), true, true, 6.5);
        }
        if (steps == 135)
        {
            TriggerDamBreach();
            TriggerMiddleDamBreach();
        }
        if (steps == 185)
            TriggerCounterAttack();
        if (steps == 220)
        {
            FireShotFrom(sim.NextTrebuchetOrigin(new Vector3d(0, 155, 4)), new Vector3d(0, 152, 4), false, false, 6.0);
            FireShotFrom(sim.NextTrebuchetOrigin(new Vector3d(155, 0, 4)), new Vector3d(152, 0, 4), false, false, 6.0);
        }
    }

    private void PumpQueuedCuts()
    {
        if (queuedCutTask != null && queuedCutTask.IsCompleted)
        {
            var res = queuedCutTask.GetAwaiter().GetResult();
            var spec = activeCutSpec;
            queuedCutTask = null;
            activeCutSpec = null;
            if (sim.Wall.TryCommitImpact(res))
                FinalizeWallImpact(res);
            else if (spec != null)
                pendingCuts.Enqueue(spec.Value);
        }
        if (queuedCutTask == null && pendingCuts.Count > 0)
        {
            var next = pendingCuts.Dequeue();
            activeCutSpec = next;
            queuedCutTask = Task.Run(() => sim.Wall.ComputeImpact(next.Target, next.Radius, next.Seed, sim.Terrain));
        }
    }

    private void StepSim(double dt)
    {
        steps++; animClock += dt;
        StepDemoScript();
        sim.StepWater(dt);
        PumpQueuedCuts();

        var prevPhase = sim.Waves.Phase;
        var battleEv = sim.StepBattle(dt);
        if (battleEv.TerrainChanged) { terrainDirty = true; sceneryDirty = true; }
        foreach (var t in battleEv.Toasts) hud.Toast(t);
        foreach (var ar in battleEv.Arrows) { unitRenderer.SpawnArrow(ar); audio.PlayArrow(); }
        foreach (var pr in battleEv.StaffParries) { audio.PlayParry(); }
        foreach (var ln in battleEv.StaffLaunches) { audio.PlayStaffLaunch(); }
        foreach (var ff in battleEv.FriendlyFireHits) { audio.PlayFriendlyFire(); }
        if (battleEv.CitadelIntrusionAlarm) { audio.PlayCitadelAlarm(); }
        foreach (var cp in battleEv.CrushImpacts)
        {
            audio.PlayWallCollapse();
            shakeIntensity = Math.Max(shakeIntensity, 2.0);
            SpawnPuffs(SiegeMeshBuilder.ToGodot(cp), 22, new Color(0.95f, 0.72f, 0.34f), 16.0f, gravity: false, maxRadius: 3.2f);
        }
        foreach (var sl in battleEv.BossSlams)
        {
            shakeIntensity = Math.Max(shakeIntensity, 2.2);
            SpawnPuffs(SiegeMeshBuilder.ToGodot(sl.Pos), 18, new Color(1.0f, 0.42f, 0.14f), 16.0f, gravity: false, maxRadius: 3.2f, fire: true);
        }
        foreach (var px in battleEv.PowderExplosions)
        {
            shakeIntensity = Math.Max(shakeIntensity, 1.5);
            audio.PlayWallImpact();
            SpawnPuffs(SiegeMeshBuilder.ToGodot(px.Pos), 24, new Color(1.0f, 0.58f, 0.12f), 15.0f, gravity: false, maxRadius: 3.4f, fire: true);
        }
        foreach (var es in battleEv.EnemyShots)
        {
            if (demo && shotPath != null) continue;
            FireShotFrom(es.Origin, es.Target, true, true, es.Radius);
        }
        foreach (var ab in battleEv.AutoTrebuchetShots)
        {
            FireShotFrom(ab.Origin, ab.Target, false, false, ab.Radius);
        }
        foreach (var rh in battleEv.RamHits)
        {
            audio.PlayRamSlam();
            if (shotPath != null) FinalizeWallImpact(sim.Wall.ApplyImpact(rh.Target, rh.Radius, steps * 17, sim.Terrain));
            else pendingCuts.Enqueue((rh.Target, rh.Radius, steps * 17));
        }

        // Auto-open Citadel Council draft modal right when a wave is cleared (in interactive play)
        if (!hud.Quiet && prevPhase == SiegePhase.WaveActive && sim.Waves.Phase == SiegePhase.Build && sim.Waves.Progression.PendingDrafts > 0)
            hud.ShowDraft = true;

        if (rubble.TerrainDirty) { rubble.TerrainDirty = false; terrainDirty = true; }

        bool hasFoundry = sim.Waves.HasDistrictPerk(DistrictPerk.Foundry);
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s.Elapsed += dt;
            s.TrailTimer += dt;
            double u = s.Elapsed / s.Plan.FlightTime;
            var pos = SiegeMeshBuilder.ToGodot(SiegeSimulation.SampleArc(s.Plan, u));
            s.Boulder.Position = pos;
            if (s.TrailTimer >= 0.08 && u < 0.96)
            {
                s.TrailTimer = 0.0;
                SpawnPuffs(pos, 1, new Color(0.62f, 0.58f, 0.52f), 1.4f, gravity: false, maxRadius: 1.0f, alpha: 0.34f);
            }
            if (u >= 1.0)
            {
                s.Boulder.QueueFree(); shots.RemoveAt(i);
                if (s.Plan.HitsWall)
                {
                    if (shotPath != null) FinalizeWallImpact(sim.Wall.ApplyImpact(s.Plan.Target, s.Plan.CraterRadius, s.Plan.Seed, sim.Terrain));
                    else pendingCuts.Enqueue((s.Plan.Target, s.Plan.CraterRadius, s.Plan.Seed));
                }
                else
                {
                    sim.ImpactTerrain(s.Plan.Target, 9.0, 4.0);
                    terrainDirty = true; sceneryDirty = true;
                    if (!s.Plan.IsEnemy)
                    {
                        double splashR = sim.Waves.Progression.TrebuchetSplashRadius(hasFoundry);
                        double splashDmg = 260.0 * sim.Waves.Progression.TrebuchetDamageMultiplier(hasFoundry);
                        var splashEv = new SiegeStepEvents();
                        sim.ApplyBoulderSplash(s.Plan.Target, splashR, splashDmg, splashEv);
                        foreach (var t in splashEv.Toasts) hud.Toast(t);
                    }
                    SpawnPuffs(SiegeMeshBuilder.ToGodot(s.Plan.Target), 14, new Color(0.72f, 0.54f, 0.36f), 12.0f, gravity: true, maxRadius: 2.6f);
                    audio.PlayWallImpact();
                }
            }
        }

        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            var p = puffs[i]; p.Age += dt;
            if (p.Age >= p.Life) { p.Node.QueueFree(); puffs.RemoveAt(i); continue; }
            if (p.Gravity) p.Vel += new Vector3(0, -16.0f * (float)dt, 0);
            else p.Vel *= (float)Math.Pow(0.4, dt);
            p.Node.Position += p.Vel * (float)dt;
        }

        for (int i = blockFlashes.Count - 1; i >= 0; i--)
        {
            var bf = blockFlashes[i];
            bf.Age += dt;
            if (bf.Age >= bf.Life)
            {
                if (blockNodes.TryGetValue(bf.BlockId, out var inst) && IsInstanceValid(inst))
                    inst.MaterialOverlay = null;
                blockFlashes.RemoveAt(i);
            }
            else
            {
                float alpha = (float)(1.0 - bf.Age / bf.Life) * 0.65f;
                bf.OverlayMat.AlbedoColor = new Color(1.0f, 0.35f, 0.12f, alpha);
                bf.OverlayMat.EmissionEnergyMultiplier = alpha * 3.6f;
                blockFlashes[i] = bf;
            }
        }

        for (int i = hitFlashes.Count - 1; i >= 0; i--)
        {
            var hf = hitFlashes[i];
            hf.Age += dt;
            if (hf.Age >= hf.Life)
            {
                hf.Node.QueueFree();
                hitFlashes.RemoveAt(i);
            }
            else
            {
                float t = (float)(hf.Age / hf.Life);
                float scale = 1.0f + t * 1.45f;
                hf.Node.Scale = new Vector3(scale, scale, scale);
                hf.Mat.AlbedoColor = new Color(1.0f, 0.42f, 0.14f, (1.0f - t) * 0.72f);
                hf.Mat.EmissionEnergyMultiplier = (1.0f - t) * 2.6f;
                hitFlashes[i] = hf;
            }
        }

        keepRig.Banner.Rotation = new Vector3(0, (float)Math.Sin(animClock * 2.2) * 0.14f, 0);
        for (int i = 0; i < 4; i++)
        {
            if (trebRecoil[i] > 0) { trebRecoil[i] = Math.Max(0, trebRecoil[i] - dt * 2.4); trebArms[i].RotationDegrees = new Vector3((float)Math.Sin(trebRecoil[i] * Math.PI) * -56f, 0, 0); }
            else trebArms[i].RotationDegrees = Vector3.Zero;
        }
        shakeIntensity = Math.Max(0.0, shakeIntensity - dt * 3.5);
    }

    public override void _Process(double delta)
    {
        if (!hud.ShowHelp && !hud.ShowDraft && !hud.ShowConfirmNew && shotPath == null)
        {
            double panSpeed = (65.0 + camDist * 0.45) * delta;
            Vector3 fwd = new((float)-Math.Sin(camYaw), 0, (float)-Math.Cos(camYaw));
            Vector3 right = new((float)Math.Cos(camYaw), 0, (float)-Math.Sin(camYaw));
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) camTarget += fwd * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) camTarget -= fwd * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) camTarget += right * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) camTarget -= right * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.Q)) camYaw += 1.4 * delta;
            if (Input.IsPhysicalKeyPressed(Key.E)) camYaw -= 1.4 * delta;
            camTarget.X = Math.Clamp(camTarget.X, -230f, 230f);
            camTarget.Z = Math.Clamp(camTarget.Z, -230f, 230f);
            if (digging && hud.ActiveTool == SiegeTool.Dig) ApplyDigTool();
            UpdateCamera();
            UpdateAimVisual();
        }
        else { UpdateCamera(); aimRing.Visible = false; ghostBlock.Visible = false; arcLine.Visible = false; }

        const double fixedDt = 1.0 / 30.0;
        if (shotPath != null)
        {
            if (waitFrames == 0)
            {
                while (steps < stops[stopIdx])
                {
                    StepSim(fixedDt);
                    rubble._PhysicsProcess(fixedDt);
                    unitRenderer.Sync(sim, cam, districtFlags, fixedDt);
                }
                SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh);
                SiegeMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Water, waterMesh);
                SiegeEnvironmentBuilder.RefreshScenery(scenery, sim.Terrain);
            }
            unitRenderer.Sync(sim, cam, districtFlags, 0.0);
            SyncHud();
            if (++waitFrames < 8) return;
            waitFrames = 0;
            string outFile = stops.Length == 1 ? shotPath : $"{System.IO.Path.GetDirectoryName(shotPath) ?? "."}/{System.IO.Path.GetFileNameWithoutExtension(shotPath)}_{stops[stopIdx]:0000}.png";
            GetViewport().GetTexture().GetImage().SavePng(outFile);
            GD.Print($"siege: step {steps}, lvl={sim.Waves.Progression.Level}, xp={sim.Waves.Progression.Xp}, moat={sim.Water.MoatVolume():0.0} m3, breached={sim.TotalBreachedVolume:0.0} m3, collapsed={sim.TotalCollapsedCount}, enemies={sim.Waves.AliveEnemyCount}, defenders={sim.Waves.AliveDefenderCount}, drowned={sim.Waves.EnemiesDrowned}, ffHits={sim.Waves.FriendlyFireHitsCount}, ffKills={sim.Waves.FriendlyFireKills}, keepHp={sim.Waves.KeepHp:0}, blocks={sim.Wall.Blocks.Count}, boolMs={sim.LastBooleanMs:0}");
            if (++stopIdx == stops.Length) GetTree().Quit();
            return;
        }

        if (!hud.ShowHelp && !hud.ShowDraft && !hud.ShowConfirmNew)
        {
            accumulator = Math.Min(accumulator + delta, 0.1);
            while (accumulator >= fixedDt) { accumulator -= fixedDt; StepSim(fixedDt); }
        }
        unitRenderer.Sync(sim, cam, districtFlags, delta);

        terrainTimer += delta;
        if (terrainDirty && terrainTimer >= 0.08) { terrainDirty = false; terrainTimer = 0.0; SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh); }
        sceneryTimer += delta;
        if (sceneryDirty && sceneryTimer >= 0.18) { sceneryDirty = false; sceneryTimer = 0.0; SiegeEnvironmentBuilder.RefreshScenery(scenery, sim.Terrain); }
        waterMeshTimer += delta;
        if (waterMeshTimer >= 0.08) { waterMeshTimer = 0.0; SiegeMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Water, waterMesh); }
        SyncHud();
    }

    private void UpdateAimVisual()
    {
        Vector3 gp = SiegeMeshBuilder.ToGodot(hoverTarget);
        if (hud.ActiveTool == SiegeTool.Block) { aimRing.Visible = false; arcLine.Visible = false; ghostBlock.Visible = true; ghostBlock.Position = gp + new Vector3(0, 3.8f, 0); return; }
        ghostBlock.Visible = false; aimRing.Visible = true; aimRing.Position = gp + new Vector3(0, 0.4f, 0);
        if (hud.ActiveTool == SiegeTool.Catapult)
        {
            bool ready = sim.CanFireTrebuchet;
            if (aimRing.MaterialOverride is StandardMaterial3D rm)
                rm.AlbedoColor = ready ? new Color(1.0f, 0.78f, 0.24f, 0.88f) : new Color(0.75f, 0.52f, 0.30f, 0.32f);
            if (arcLine.MaterialOverride is StandardMaterial3D am)
                am.AlbedoColor = ready ? new Color(1.0f, 0.88f, 0.48f, 0.82f) : new Color(0.75f, 0.62f, 0.44f, 0.24f);
            arcLine.Visible = true;
            var plan = sim.PlanShotFrom(sim.NextTrebuchetOrigin(hoverTarget), hoverTarget, hoverHitsWall, false);
            arcImm.ClearSurfaces();
            arcImm.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
            for (int i = 0; i <= 24; i++) arcImm.SurfaceAddVertex(SiegeMeshBuilder.ToGodot(SiegeSimulation.SampleArc(plan, i / 24.0)));
            arcImm.SurfaceEnd();
        }
        else
        {
            if (aimRing.MaterialOverride is StandardMaterial3D rm)
                rm.AlbedoColor = new Color(1.0f, 0.78f, 0.24f, 0.88f);
            arcLine.Visible = false;
        }
    }

    private void RunSmoke()
    {
        var analysis = sim.Terrain.AnalyzeBasins();
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        sim.Waves.SpawnEnemy(EnemyKind.BossTitan, new Vector3d(150.0, 0.0, sim.Terrain.SampleHeight(150.0, 0.0)), FlankDir.East);
        sim.BreachDam();
        sim.BreachMiddleDam();
        for (int i = 0; i < 240; i++) { sim.StepWater(1.0 / 30.0); sim.StepBattle(1.0 / 30.0); }

        var r1 = sim.Wall.ApplyImpact(new Vector3d(0.0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 3.5), 6.2, 11, sim.Terrain);
        sim.RecordImpact(r1);
        var r2 = sim.Wall.ApplyImpact(new Vector3d(SiegeTerrain.OuterRadius, 0.0, SiegeTerrain.Tier1Z + 3.5), 6.5, 12, sim.Terrain);
        sim.RecordImpact(r2);

        double moatWater = sim.Water.MoatVolume();
        double bossHp = sim.Waves.ActiveBoss?.Hp ?? 0;
        string line = $"SMOKE_OK siege seed={seed} size=512 basins={analysis.BasinCount} districts={sim.Waves.Districts.Count} lvl={sim.Waves.Progression.Level} xp={sim.Waves.Progression.TotalXp} hits={sim.Hits} breachVol={sim.TotalBreachedVolume:F2} collapsed={sim.TotalCollapsedCount} moatWater={moatWater:F1} bossHp={bossHp:F0} bossKilled={sim.Waves.BossesDefeated} keepHp={sim.Waves.KeepHp:F0} maxBoolMs={Math.Max(r1.ElapsedMs, r2.ElapsedMs):F0}\n";
        System.IO.File.WriteAllText(smokePath!, line);
        GD.Print(line.Trim());
        if (sim.TotalBreachedVolume <= 5.0 || moatWater <= 100.0 || sim.Waves.Districts.Count < 5 || (sim.Waves.ActiveBoss == null && sim.Waves.BossesDefeated == 0)) GetTree().Quit(1);
        else GetTree().Quit(0);
    }
}
