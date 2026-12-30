using System.Threading.Tasks;
using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Playable 96x96 m 3-District Vertical Citadel Siege (Belagerung.bat / --siege):
/// Attack-on-Titan-style terraced fortress (Wall Maria -> Wall Rose -> Wall Sina -> High Keep),
/// capturable &amp; recapturable districts, 5 multi-pulse waves with Colossal Siege Breakers,
/// twin alternating Citadel Trebuchets, dual cliffside waterfall dams, autonomous Kampfstab
/// friendly-fire defenders, and sequential off-thread ExactMeshBoolean breaches.
/// CLI flags: --siege, --seed=N, --demo, --at=N[,M,...], --shot=file.png, --smoke=file.txt.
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
    private List<SiegeEnvironmentBuilder.DistrictFlagRig> districtFlags = new();
    private SiegeEnvironmentBuilder.ScenerySet scenery = null!;
    private MeshInstance3D outerMountains = null!;
    private Camera3D cam = null!;
    private Node3D wallRoot = null!;
    private Node3D trebuchetLeftRoot = null!;
    private Node3D trebuchetLeftArm = null!;
    private Node3D trebuchetRightRoot = null!;
    private Node3D trebuchetRightArm = null!;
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
        public Task<WallImpactResult>? CutTask;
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
    private readonly Queue<(Vector3d Target, double Radius, int Seed)> pendingCuts = new();
    private Task<WallImpactResult>? queuedCutTask;

    // Default dramatic NE -> SW aerial framing showing all 3 vertical tiers, both dams, and the northern siege camp
    private Vector3 camTarget = new(0.0f, 7.5f, -2.0f);
    private double camYaw = 2.15, camPitch = 0.46, camDist = 74.0;
    private double shakeIntensity;
    private double animClock;
    private bool orbiting;
    private bool digging;
    private double armRecoilL, armRecoilR;
    private double terrainTimer, waterMeshTimer, sceneryTimer;
    private bool terrainDirty = true;
    private bool sceneryDirty;
    private uint seed = 7;

    private Vector3d hoverTarget = new(0, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 1.5);
    private bool hoverHitsWall;

    private bool demo;
    private string? shotPath, smokePath;
    private int[] stops = { 240 };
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
        }

        SetupEnvironment();
        SetupMaterials();
        SetupHud();
        BuildWorld(seed);

        if (demo && smokePath == null)
        {
            sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
            // Reinforce demo opening wave so the valley feels genuinely epic (35+ live attackers!)
            for (int i = 0; i < 12; i++)
            {
                double x = (i - 5.5) * 2.4 + (rng.NextDouble() - 0.5) * 1.2;
                double y = 31.0 + (i % 3) * 2.0;
                sim.Waves.SpawnEnemy(EnemyKind.Raider, new Vector3d(x, y, sim.Terrain.SampleHeight(x, y)));
            }
            hud.Toast("Welle 1 beginnt — verteidigt alle 3 Mauern!");
        }

        if (smokePath != null)
            RunSmoke();
    }

    private void SetupEnvironment()
    {
        var sun = new DirectionalLight3D
        {
            LightColor = new Color(1.0f, 0.90f, 0.72f),
            LightEnergy = 1.15f,
            ShadowEnabled = true,
            RotationDegrees = new Vector3(-34, 132, 0)
        };
        AddChild(sun);

        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.18f, 0.39f, 0.72f),
            SkyHorizonColor = new Color(0.75f, 0.82f, 0.90f),
            GroundBottomColor = new Color(0.18f, 0.22f, 0.15f),
            GroundHorizonColor = new Color(0.54f, 0.62f, 0.58f),
            SunAngleMax = 22f
        };
        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            AmbientLightSource = global::Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.25f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
            FogEnabled = true,
            FogLightColor = new Color(0.70f, 0.79f, 0.88f),
            FogDensity = 0.0012f,
            FogSkyAffect = 0.22f
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(cam = new Camera3D { Fov = 50, Near = 0.25f, Far = 420 });
        cam.MakeCurrent();
        UpdateCamera();

        audio = new SiegeAudio();
        AddChild(audio);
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
            Mesh = new TorusMesh { InnerRadius = 1.6f, OuterRadius = 1.95f, Rings = 24, RingSegments = 10 },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1.0f, 0.78f, 0.24f, 0.88f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            },
            Visible = false
        };
        AddChild(aimRing);

        ghostBlock = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(4.20f, 2.40f, 2.30f) },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.95f, 0.85f, 0.45f, 0.42f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            },
            Visible = false
        };
        AddChild(ghostBlock);

        arcLine = new MeshInstance3D
        {
            Mesh = arcImm,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1.0f, 0.88f, 0.48f, 0.82f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            },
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
            hud.Toast(t == SiegeTool.Catapult
                ? "Doppel-Tribock"
                : t == SiegeTool.Dig
                    ? "Graben / Shift = Damm"
                    : t == SiegeTool.Block
                        ? $"Mauer bauen ({SiegeSimulation.BlockStoneCost:0} m³ Stein)"
                        : "Stabwächter rufen / sammeln");
        };
        hud.StartWaveClicked += StartWave;
        hud.CounterAttackClicked += TriggerCounterAttack;
        hud.BreachClicked += TriggerDamBreach;
        hud.MiddleBreachClicked += TriggerMiddleDamBreach;
        hud.SandboxToggled += ToggleSandbox;
        hud.NewValleyClicked += () => BuildWorld(seed + 1);
        hud.ResetClicked += () => BuildWorld(seed);
        hud.ResumeClicked += () => hud.ShowHelp = false;
        hud.QuitClicked += () => GetTree().Quit();
        layer.AddChild(hud);
    }

    private void BuildWorld(uint newSeed)
    {
        seed = newSeed;
        pendingCuts.Clear();
        queuedCutTask = null;
        foreach (var s in shots) s.Boulder.QueueFree();
        shots.Clear();
        foreach (var p in puffs) p.Node.QueueFree();
        puffs.Clear();
        foreach (var kv in blockNodes) kv.Value.QueueFree();
        blockNodes.Clear();
        foreach (var kv in towerCaps) kv.Value.QueueFree();
        towerCaps.Clear();
        foreach (var df in districtFlags) df.Root.QueueFree();
        districtFlags.Clear();
        districtTowns?.QueueFree();
        districtTowns = null;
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

        // Mount twin alternating defensive Trebuchets on the High Keep bastions
        (trebuchetLeftRoot, trebuchetLeftArm) = SiegeMeshBuilder.BuildCatapult();
        trebuchetLeftRoot.Scale = new Vector3(0.95f, 0.95f, 0.95f);
        keepRig.LeftTrebuchetMount.AddChild(trebuchetLeftRoot);

        (trebuchetRightRoot, trebuchetRightArm) = SiegeMeshBuilder.BuildCatapult();
        trebuchetRightRoot.Scale = new Vector3(0.95f, 0.95f, 0.95f);
        keepRig.RightTrebuchetMount.AddChild(trebuchetRightRoot);
        armRecoilL = armRecoilR = 0;

        districtTowns = SiegeEnvironmentBuilder.BuildDistrictTowns(sim.Terrain);
        AddChild(districtTowns);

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
        steps = 0;
        waitFrames = 0;
        stopIdx = 0;
    }

    private void AddWallNode(WallBlock block)
    {
        var mesh = SiegeMeshBuilder.BuildStoneMesh(block.Mesh, block.IsTower);
        var inst = new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = stoneMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        wallRoot.AddChild(inst);
        blockNodes[block.Id] = inst;

        if (block.IsTower && block.Course >= 2)
        {
            var top = SiegeMeshBuilder.ToGodot(new Vector3d(block.Bounds.Center.x, block.Bounds.Center.y, block.Bounds.Max.z));
            Color capCol = block.Tier switch
            {
                1 => new Color(0.16f, 0.36f, 0.66f),
                2 => new Color(0.20f, 0.42f, 0.62f),
                _ => new Color(0.56f, 0.18f, 0.18f)
            };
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
        if (!ok)
        {
            hud.Toast($"Nicht genug Stein ({SiegeWaveDirector.CounterAttackCost:0} m³)!");
            return;
        }
        audio.PlayWaveBell();
        if (target != null)
            SpawnPuffs(SiegeMeshBuilder.ToGodot(target.Center.xy, target.Center.z + 1.5), 14, new Color(0.32f, 0.78f, 1.0f), 2.4f, gravity: false, maxRadius: 0.42f, alpha: 0.76f);
        foreach (var t in ev.Toasts) hud.Toast(t);
    }

    private void ToggleSandbox()
    {
        if (sim.Waves.SandboxMode)
        {
            sim.Waves.SandboxMode = false;
            hud.Toast("Wellenmodus aktiv");
        }
        else
        {
            sim.Waves.ForceBuildPhaseForSandbox();
            hud.Toast("Freies Spiel — unbegrenzter Stein & Erde");
        }
    }

    private void SyncHud(int? basins = null)
    {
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
        hud.Recaptures = sim.Waves.DistrictsRecaptured;
        hud.Hits = sim.Hits;
        hud.MoatWater = sim.Water.MoatVolume();
        hud.BreachedVol = sim.TotalBreachedVolume;
        hud.CollapsedCount = sim.TotalCollapsedCount;
        hud.LastBoolMs = sim.LastBooleanMs;
        hud.Districts = sim.Waves.Districts;
        hud.ComputingCut = pendingCuts.Count > 0 || queuedCutTask is { IsCompleted: false } || shots.Any(s => s.CutTask is { IsCompleted: false });
        if (basins is { } b) hud.BasinCount = b;
    }

    private void TriggerDamBreach()
    {
        sim.BreachDam();
        sim.ConnectMoatToRiver();
        terrainDirty = true;
        sceneryDirty = true;
        shakeIntensity = Math.Max(shakeIntensity, 0.65);
        audio.PlayDamBreach();
        SpawnPuffs(SiegeMeshBuilder.ToGodot(sim.Terrain.DamSaddle, 12.0), 22, new Color(0.60f, 0.48f, 0.34f), 3.2f, gravity: false);
        SpawnSplash(SiegeMeshBuilder.ToGodot(sim.Terrain.DamSaddle, 11.2), 18, 1.6f);
        hud.Toast("Nord-Damm gesprengt — Wasserfall bricht los!");
    }

    private void TriggerMiddleDamBreach()
    {
        sim.BreachMiddleDam();
        terrainDirty = true;
        sceneryDirty = true;
        shakeIntensity = Math.Max(shakeIntensity, 0.58);
        audio.PlayDamBreach();
        SpawnPuffs(SiegeMeshBuilder.ToGodot(sim.Terrain.MiddleDamSaddle, 11.0), 20, new Color(0.60f, 0.48f, 0.34f), 3.0f, gravity: false);
        SpawnSplash(SiegeMeshBuilder.ToGodot(sim.Terrain.MiddleDamSaddle, 10.5), 16, 1.5f);
        hud.Toast("Ost-Schleuse geöffnet — Bezirk I wird geflutet!");
    }

    private void FireShotFrom(Vector3d origin, Vector3d target, bool hitsWall, bool isEnemy, double radius = SiegeSimulation.DefaultCraterRadius)
    {
        var plan = sim.PlanShotFrom(origin, target, hitsWall, isEnemy, radius);
        var boulder = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.62f, Height = 1.24f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = isEnemy ? new Color(0.30f, 0.24f, 0.22f) : new Color(0.46f, 0.44f, 0.40f),
                Roughness = 0.90f
            },
            Position = SiegeMeshBuilder.ToGodot(origin),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(boulder);

        var shot = new ActiveShot { Plan = plan, Boulder = boulder };
        if (hitsWall && !shots.Any(s => s.CutTask is { IsCompleted: false }) && queuedCutTask is not { IsCompleted: false })
            shot.CutTask = Task.Run(() => sim.Wall.ComputeImpact(plan.Target, plan.CraterRadius, plan.Seed, sim.Terrain));

        shots.Add(shot);
        audio.PlayCatapultFire();

        if (!isEnemy)
        {
            bool isLeft = origin.x < 0;
            var root = isLeft ? trebuchetLeftRoot : trebuchetRightRoot;
            root.LookAt(SiegeMeshBuilder.ToGodot(target), Vector3.Up);
            root.RotateY(Mathf.Pi);
            if (isLeft) armRecoilL = 1.0; else armRecoilR = 1.0;
        }
        SpawnPuffs(SiegeMeshBuilder.ToGodot(origin), 6, new Color(0.84f, 0.80f, 0.72f), 0.9f, gravity: false);
    }

    private void SetCameraPreset(int idx)
    {
        switch (idx)
        {
            case 1: camTarget = new Vector3(0.0f, 7.2f, -3.5f); camYaw = 2.04; camPitch = 0.48; camDist = 68.0; break;
            case 2: camTarget = new Vector3(0.0f, 4.5f, -13.0f); camYaw = 1.98; camPitch = 0.46; camDist = 42.0; break;
            case 3: camTarget = new Vector3(0.0f, 9.5f, 9.0f); camYaw = 2.08; camPitch = 0.46; camDist = 38.0; break;
            case 4: camTarget = new Vector3(0.0f, 16.0f, 30.0f); camYaw = 2.22; camPitch = 0.44; camDist = 34.0; break;
        }
    }

    private void SpawnPuffs(Vector3 at, int count, Color color, float spread, bool gravity, float maxRadius = 0.72f, float alpha = 0.68f)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(color, alpha),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 1.0f
        };
        for (int i = 0; i < count; i++)
        {
            float minR = Math.Min(0.16f, maxRadius * 0.55f);
            float r = minR + (float)rng.NextDouble() * Math.Max(0.05f, maxRadius - minR);
            var m = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 6, Rings = 4 },
                MaterialOverride = mat,
                Position = at + new Vector3(((float)rng.NextDouble() - 0.5f) * spread * 0.45f, (float)rng.NextDouble() * 0.35f, ((float)rng.NextDouble() - 0.5f) * spread * 0.45f)
            };
            AddChild(m);
            puffs.Add(new Puff
            {
                Node = m,
                Vel = new Vector3(((float)rng.NextDouble() - 0.5f) * spread * 1.4f, 1.2f + (float)rng.NextDouble() * 2.2f, ((float)rng.NextDouble() - 0.5f) * spread * 1.4f),
                Life = 0.55 + rng.NextDouble() * 0.65,
                Gravity = gravity,
                StartScale = 1.0f
            });
        }
    }

    private void SpawnSplash(Vector3 at, int count, float strength)
    {
        SpawnPuffs(at, count, new Color(0.76f, 0.93f, 1.0f), 1.6f * strength, gravity: true);
        audio.PlaySplash();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (shotPath != null) return;
        if (hud.ShowHelp)
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
                hud.TryClick(mb.Position);
            else if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape })
                hud.ShowHelp = false;
            return;
        }

        if (e is InputEventMouseButton mb2)
        {
            if (mb2.ButtonIndex == MouseButton.Right) orbiting = mb2.Pressed;
            if (mb2.ButtonIndex == MouseButton.WheelUp && mb2.Pressed) camDist = Math.Max(18.0, camDist - 3.6);
            if (mb2.ButtonIndex == MouseButton.WheelDown && mb2.Pressed) camDist = Math.Min(135.0, camDist + 3.6);
            if (mb2.ButtonIndex == MouseButton.Left)
            {
                if (mb2.Pressed)
                {
                    if (hud.TryClick(mb2.Position)) return;
                    if (sim.Waves.Phase == SiegePhase.Victory || sim.Waves.Phase == SiegePhase.Defeat) return;
                    UpdateHover(mb2.Position);
                    if (hud.ActiveTool == SiegeTool.Catapult)
                        FireShotFrom(sim.NextTrebuchetOrigin(), hoverTarget, hoverHitsWall, isEnemy: false);
                    else if (hud.ActiveTool == SiegeTool.Dig)
                    {
                        digging = true;
                        ApplyDigTool();
                    }
                    else if (hud.ActiveTool == SiegeTool.Block)
                    {
                        if (!sim.TrySpendStone(SiegeSimulation.BlockStoneCost))
                        {
                            hud.Toast("Nicht genug Stein!");
                            return;
                        }
                        var block = sim.PlaceBlock(hoverTarget + new Vector3d(0, 0, 1.15));
                        AddWallNode(block);
                        terrainDirty = true;
                        audio.PlayPlaceBlock();
                        SpawnPuffs(SiegeMeshBuilder.ToGodot(hoverTarget), 6, new Color(0.75f, 0.70f, 0.60f), 1.0f, gravity: false);
                    }
                    else if (hud.ActiveTool == SiegeTool.Staff)
                    {
                        var (spawned, ok) = sim.DeployOrRallyStaffDefender(hoverTarget);
                        if (!ok)
                        {
                            hud.Toast($"Nicht genug Stein ({SiegeWaveDirector.StaffDefenderCost:0} m³)!");
                            return;
                        }
                        audio.PlayParry();
                        SpawnPuffs(SiegeMeshBuilder.ToGodot(hoverTarget.xy, hoverTarget.z + 0.8), 8, new Color(0.96f, 0.80f, 0.28f), 1.1f, gravity: false, maxRadius: 0.28f, alpha: 0.72f);
                        hud.Toast(spawned ? "Stabwächter bereit!" : "Stabwächter gesammelt!");
                    }
                }
                else digging = false;
            }
        }
        else if (e is InputEventMouseMotion mm)
        {
            if (orbiting)
            {
                camYaw -= mm.Relative.X * 0.0065;
                camPitch = Math.Clamp(camPitch + mm.Relative.Y * 0.0055, 0.22, 1.32);
            }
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
                case Key.B: TriggerDamBreach(); break;
                case Key.G: TriggerMiddleDamBreach(); break;
                case Key.F: ToggleSandbox(); break;
                case Key.N: BuildWorld(seed + 1); break;
                case Key.R: BuildWorld(seed); break;
                case Key.H: hud.ShowStats = !hud.ShowStats; break;
                case Key.F1: SetCameraPreset(1); break;
                case Key.F2: SetCameraPreset(2); break;
                case Key.F3: SetCameraPreset(3); break;
                case Key.F4: SetCameraPreset(4); break;
                case Key.Space:
                    if (sim.Waves.Phase == SiegePhase.Build && !sim.Waves.SandboxMode) StartWave();
                    else FireShotFrom(sim.NextTrebuchetOrigin(), hoverTarget, hoverHitsWall, isEnemy: false);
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
        if (!sim.TrySpendEarth(0.6))
        {
            hud.Toast("Erde erschöpft (nächste Welle füllt auf)");
            return;
        }
        if (raise) sim.Terrain.Raise(hoverTarget.xy, 2.8, 0.50);
        else sim.Terrain.Dig(hoverTarget.xy, 2.8, 0.50);
        sim.RebuildNavigation();
        terrainDirty = true;
        sceneryDirty = true;
        audio.PlayDig();
    }

    private void UpdateHover(Vector2 mousePos)
    {
        Vector3 origin = cam.ProjectRayOrigin(mousePos);
        Vector3 dir = cam.ProjectRayNormal(mousePos);
        var cOrigin = SiegeMeshBuilder.ToCore(origin);
        var cDir = new Vector3d(dir.X, -dir.Z, dir.Y);

        if (hud.ActiveTool != SiegeTool.Dig && sim.Wall.Raycast(cOrigin, cDir, 220.0) is { } wallHit)
        {
            hoverTarget = wallHit.Point;
            hoverHitsWall = true;
            return;
        }

        double lo = 0.5, hi = 210.0;
        for (double t = 1.0; t < 210.0; t += 1.2)
        {
            var p = cOrigin + cDir * t;
            if (Math.Abs(p.x) > SiegeTerrain.HalfExtent || Math.Abs(p.y) > SiegeTerrain.HalfExtent) continue;
            if (p.z <= sim.Terrain.SampleHeight(p.x, p.y)) { hi = t; lo = Math.Max(0.5, t - 1.2); break; }
        }
        for (int i = 0; i < 8; i++)
        {
            double mid = 0.5 * (lo + hi);
            var p = cOrigin + cDir * mid;
            if (p.z <= sim.Terrain.SampleHeight(p.x, p.y)) hi = mid; else lo = mid;
        }
        var gHit = cOrigin + cDir * hi;
        gHit.x = Math.Clamp(gHit.x, -SiegeTerrain.HalfExtent + 0.8, SiegeTerrain.HalfExtent - 0.8);
        gHit.y = Math.Clamp(gHit.y, -SiegeTerrain.HalfExtent + 0.8, SiegeTerrain.HalfExtent - 0.8);
        gHit.z = sim.Terrain.SampleHeight(gHit.x, gHit.y);
        hoverTarget = gHit;
        hoverHitsWall = false;
    }

    private void UpdateCamera()
    {
        Vector3 offset = new(
            (float)(Math.Sin(camYaw) * Math.Cos(camPitch) * camDist),
            (float)(Math.Sin(camPitch) * camDist),
            (float)(Math.Cos(camYaw) * Math.Cos(camPitch) * camDist));
        Vector3 shake = shakeIntensity > 0.005
            ? new Vector3(((float)rng.NextDouble() - 0.5f) * (float)shakeIntensity, ((float)rng.NextDouble() - 0.5f) * (float)shakeIntensity * 0.7f, ((float)rng.NextDouble() - 0.5f) * (float)shakeIntensity)
            : Vector3.Zero;
        cam.Position = camTarget + offset + shake;
        cam.LookAt(camTarget + shake * 0.4f, Vector3.Up);
    }

    private void CommitWallImpact(WallImpactResult res)
    {
        sim.Wall.CommitImpact(res);
        sim.RecordImpact(res);
        foreach (int id in res.RemovedBlockIds) RemoveWallNode(id);
        foreach (var b in res.AddedOrUpdatedBlocks) AddWallNode(b);
        rubble.Spawn(res.Rubble, res.HitPoint);
        shakeIntensity = Math.Max(shakeIntensity, res.CollapsedCount > 0 ? 0.55 : 0.30);
        audio.PlayWallImpact();
        if (res.CollapsedCount > 0)
        {
            audio.PlayWallCollapse();
            hud.Toast($"Einsturz! {res.CollapsedCount} Mauerblock{(res.CollapsedCount > 1 ? "e" : "")} gefallen");
        }
        SpawnPuffs(SiegeMeshBuilder.ToGodot(res.HitPoint), 16, new Color(0.84f, 0.78f, 0.66f), 2.1f, gravity: false);
    }

    private void StepDemoScript()
    {
        if (!demo || smokePath != null) return;
        // Epic Attack-on-Titan 3-district siege showcase:
        //   step  70: enemy catapult battery & Colossal Breaker smash Wall Maria -> real boolean craters + collapse
        //   step 155: breach BOTH NW High Dam (11 m waterfall) & East Cliff Cistern (floods District 1!)
        //   step 205: launch Attack-on-Titan Counter-Attack (spawns fresh Staff Defenders & rallies army!)
        //   step 255: twin Citadel Trebuchets unleash alternating return fire
        var eastCat = new Vector3d(sim.Terrain.CatapultSpot.x, sim.Terrain.CatapultSpot.y,
            sim.Terrain.SampleHeight(sim.Terrain.CatapultSpot.x, sim.Terrain.CatapultSpot.y) + 2.4);
        var westCat = new Vector3d(sim.Terrain.WestCatapultSpot.x, sim.Terrain.WestCatapultSpot.y,
            sim.Terrain.SampleHeight(sim.Terrain.WestCatapultSpot.x, sim.Terrain.WestCatapultSpot.y) + 2.4);
        if (steps == 65)
            FireShotFrom(eastCat, new Vector3d(-3.0, SiegeTerrain.WallOuterY + 0.1, SiegeTerrain.Tier1Z + 1.4), true, isEnemy: true, radius: 2.15);
        if (steps == 80)
            FireShotFrom(westCat, new Vector3d(2.5, SiegeTerrain.WallOuterY + 0.1, SiegeTerrain.Tier1Z + 1.6), true, isEnemy: true, radius: 2.15);
        if (steps == 155)
        {
            TriggerDamBreach();
            TriggerMiddleDamBreach();
        }
        if (steps == 205)
            TriggerCounterAttack();
        if (steps == 240)
            FireShotFrom(eastCat, new Vector3d(-1.2, SiegeTerrain.WallOuterY + 0.1, SiegeTerrain.Tier1Z + 3.8), true, isEnemy: true, radius: 2.25);
        if (steps == 255)
            FireShotFrom(sim.NextTrebuchetOrigin(), new Vector3d(sim.Terrain.CatapultSpot.x, sim.Terrain.CatapultSpot.y, sim.Terrain.SampleHeight(sim.Terrain.CatapultSpot.x, sim.Terrain.CatapultSpot.y)), false, isEnemy: false, radius: 2.4);
        if (steps == 280)
            FireShotFrom(sim.NextTrebuchetOrigin(), new Vector3d(sim.Terrain.WestCatapultSpot.x, sim.Terrain.WestCatapultSpot.y, sim.Terrain.SampleHeight(sim.Terrain.WestCatapultSpot.x, sim.Terrain.WestCatapultSpot.y)), false, isEnemy: false, radius: 2.4);
    }

    private void PumpQueuedCuts()
    {
        if (queuedCutTask != null && queuedCutTask.IsCompleted)
        {
            var res = queuedCutTask.GetAwaiter().GetResult();
            queuedCutTask = null;
            CommitWallImpact(res);
        }
        if (queuedCutTask == null && pendingCuts.Count > 0 && !shots.Any(s => s.CutTask is { IsCompleted: false }))
        {
            var next = pendingCuts.Dequeue();
            queuedCutTask = Task.Run(() => sim.Wall.ComputeImpact(next.Target, next.Radius, next.Seed, sim.Terrain));
        }
    }

    private void StepSim(double dt)
    {
        steps++;
        animClock += dt;
        StepDemoScript();
        sim.StepWater(dt);
        PumpQueuedCuts();

        var battleEv = sim.StepBattle(dt);
        if (battleEv.TerrainChanged) { terrainDirty = true; sceneryDirty = true; }
        foreach (var t in battleEv.Toasts) hud.Toast(t);
        foreach (var ar in battleEv.Arrows) { unitRenderer.SpawnArrow(ar); audio.PlayArrow(); }
        foreach (var dig in battleEv.SapperDigs)
        {
            SpawnPuffs(SiegeMeshBuilder.ToGodot(dig.Pos), 4, new Color(0.48f, 0.34f, 0.22f), 0.7f, gravity: true);
            audio.PlayDig();
        }
        foreach (var sp in battleEv.Splashes) SpawnSplash(SiegeMeshBuilder.ToGodot(sp.Pos), 7, (float)sp.Strength);
        foreach (var pr in battleEv.StaffParries)
        {
            SpawnPuffs(SiegeMeshBuilder.ToGodot(pr.Pos), 5, new Color(1.0f, 0.88f, 0.30f), 0.9f, gravity: false, maxRadius: 0.24f, alpha: 0.80f);
            audio.PlayParry();
        }
        foreach (var ln in battleEv.StaffLaunches)
        {
            SpawnPuffs(SiegeMeshBuilder.ToGodot(ln.From), 7, new Color(1.0f, 0.72f, 0.22f), 1.3f, gravity: false, maxRadius: 0.32f, alpha: 0.74f);
            shakeIntensity = Math.Max(shakeIntensity, 0.14 + ln.Charge * 0.06);
            audio.PlayStaffLaunch();
        }
        foreach (var ff in battleEv.FriendlyFireHits)
        {
            SpawnPuffs(SiegeMeshBuilder.ToGodot(ff.Pos), 8, new Color(1.0f, 0.45f, 0.14f), 1.4f, gravity: true, maxRadius: 0.28f, alpha: 0.85f);
            shakeIntensity = Math.Max(shakeIntensity, 0.20);
            audio.PlayFriendlyFire();
        }
        foreach (var es in battleEv.EnemyShots)
        {
            if (demo && shotPath != null) continue;
            FireShotFrom(es.Origin, es.Target, hitsWall: true, isEnemy: true, radius: es.Radius);
        }
        foreach (var rh in battleEv.RamHits)
        {
            audio.PlayRamSlam();
            shakeIntensity = Math.Max(shakeIntensity, rh.FromBreaker ? 0.48 : 0.34);
            if (shotPath != null)
            {
                var res = sim.Wall.ApplyImpact(rh.Target, rh.Radius, steps * 17, sim.Terrain);
                CommitWallImpact(res);
            }
            else
            {
                pendingCuts.Enqueue((rh.Target, rh.Radius, steps * 17));
            }
        }

        if (rubble.TerrainDirty)
        {
            rubble.TerrainDirty = false;
            terrainDirty = true;
        }

        // Advance flying boulders
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s.Elapsed += dt;
            double u = s.Elapsed / s.Plan.FlightTime;
            var pos = SiegeSimulation.SampleArc(s.Plan, u);
            s.Boulder.Position = SiegeMeshBuilder.ToGodot(pos);
            s.Boulder.RotateX((float)(dt * 4.5));

            s.TrailTimer += dt;
            if (s.TrailTimer >= 0.09 && u < 0.96)
            {
                s.TrailTimer = 0.0;
                SpawnPuffs(SiegeMeshBuilder.ToGodot(pos), 1, new Color(0.84f, 0.80f, 0.74f), 0.16f, gravity: false, maxRadius: 0.28f, alpha: 0.38f);
            }

            if (u >= 1.0)
            {
                s.Boulder.QueueFree();
                shots.RemoveAt(i);
                if (s.Plan.HitsWall)
                {
                    if (s.CutTask != null)
                    {
                        var res = s.CutTask.GetAwaiter().GetResult();
                        CommitWallImpact(res);
                    }
                    else if (shotPath != null)
                    {
                        var res = sim.Wall.ApplyImpact(s.Plan.Target, s.Plan.CraterRadius, s.Plan.Seed, sim.Terrain);
                        CommitWallImpact(res);
                    }
                    else
                    {
                        pendingCuts.Enqueue((s.Plan.Target, s.Plan.CraterRadius, s.Plan.Seed));
                    }
                }
                else
                {
                    double depth = sim.Water.SampleDepth(s.Plan.Target.x, s.Plan.Target.y);
                    sim.ImpactTerrain(s.Plan.Target, 2.8, 2.4);
                    terrainDirty = true;
                    sceneryDirty = true;
                    shakeIntensity = Math.Max(shakeIntensity, 0.30);
                    if (!s.Plan.IsEnemy)
                    {
                        var splashEv = new SiegeStepEvents();
                        int killed = sim.ApplyBoulderSplash(s.Plan.Target, 4.4, 105.0, splashEv);
                        foreach (var t in splashEv.Toasts) hud.Toast(t);
                        if (killed > 0 && splashEv.Toasts.Count == 0) hud.Toast($"Volltreffer! {killed} ausgeschaltet");
                    }
                    if (depth > 0.12)
                        SpawnSplash(SiegeMeshBuilder.ToGodot(s.Plan.Target), 14, 1.3f);
                    else
                        SpawnPuffs(SiegeMeshBuilder.ToGodot(s.Plan.Target), 14, new Color(0.56f, 0.44f, 0.30f), 2.1f, gravity: true);
                    audio.PlayWallImpact();
                }
            }
        }

        // Advance smoke / splash puffs
        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            var p = puffs[i];
            p.Age += dt;
            if (p.Age >= p.Life) { p.Node.QueueFree(); puffs.RemoveAt(i); continue; }
            if (p.Gravity) p.Vel += new Vector3(0, -11.0f * (float)dt, 0);
            else p.Vel *= (float)Math.Pow(0.4, dt);
            p.Node.Position += p.Vel * (float)dt;
            float t = (float)(p.Age / p.Life);
            float scale = p.Gravity ? (1.0f - t * 0.7f) : (p.StartScale + t * 1.4f);
            p.Node.Scale = new Vector3(scale, scale, scale);
        }

        float flick = 2.4f + 0.45f * (float)Math.Sin(animClock * 9.5) + 0.2f * (float)Math.Cos(animClock * 17.0);
        keepRig.BrazierLeft.LightEnergy = flick;
        keepRig.BrazierRight.LightEnergy = flick * 0.94f;
        keepRig.Banner.Rotation = new Vector3(0, (float)Math.Sin(animClock * 2.4) * 0.14f, 0);

        if (armRecoilL > 0)
        {
            armRecoilL = Math.Max(0.0, armRecoilL - dt * 2.6);
            trebuchetLeftArm.RotationDegrees = new Vector3((float)Math.Sin(armRecoilL * Math.PI) * -56f, 0, 0);
        }
        else trebuchetLeftArm.RotationDegrees = Vector3.Zero;

        if (armRecoilR > 0)
        {
            armRecoilR = Math.Max(0.0, armRecoilR - dt * 2.6);
            trebuchetRightArm.RotationDegrees = new Vector3((float)Math.Sin(armRecoilR * Math.PI) * -56f, 0, 0);
        }
        else trebuchetRightArm.RotationDegrees = Vector3.Zero;

        shakeIntensity = Math.Max(0.0, shakeIntensity - dt * 1.8);
    }

    public override void _Process(double delta)
    {
        if (!hud.ShowHelp && shotPath == null)
        {
            double panSpeed = (22.0 + camDist * 0.26) * delta;
            Vector3 fwd = new((float)-Math.Sin(camYaw), 0, (float)-Math.Cos(camYaw));
            Vector3 right = new((float)Math.Cos(camYaw), 0, (float)-Math.Sin(camYaw));
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) camTarget += fwd * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) camTarget -= fwd * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) camTarget += right * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) camTarget -= right * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.Q)) camYaw += 1.4 * delta;
            if (Input.IsPhysicalKeyPressed(Key.E)) camYaw -= 1.4 * delta;
            camTarget.X = Math.Clamp(camTarget.X, -44f, 44f);
            camTarget.Z = Math.Clamp(camTarget.Z, -44f, 44f);

            if (digging && hud.ActiveTool == SiegeTool.Dig) ApplyDigTool();
            UpdateCamera();
            UpdateAimVisual();
        }
        else
        {
            UpdateCamera();
            aimRing.Visible = false;
            ghostBlock.Visible = false;
            arcLine.Visible = false;
        }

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
            string outFile = stops.Length == 1
                ? shotPath
                : $"{System.IO.Path.GetDirectoryName(shotPath) ?? "."}/{System.IO.Path.GetFileNameWithoutExtension(shotPath)}_{stops[stopIdx]:0000}.png";
            GetViewport().GetTexture().GetImage().SavePng(outFile);
            GD.Print($"siege: step {steps}, moat={sim.Water.MoatVolume():0.0} m3, breached={sim.TotalBreachedVolume:0.0} m3, collapsed={sim.TotalCollapsedCount}, enemies={sim.Waves.AliveEnemyCount}, defenders={sim.Waves.AliveDefenderCount}, drowned={sim.Waves.EnemiesDrowned}, ffHits={sim.Waves.FriendlyFireHitsCount}, ffKills={sim.Waves.FriendlyFireKills}, keepHp={sim.Waves.KeepHp:0}, blocks={sim.Wall.Blocks.Count}, boolMs={sim.LastBooleanMs:0}");
            if (++stopIdx == stops.Length) GetTree().Quit();
            return;
        }

        if (!hud.ShowHelp)
        {
            accumulator = Math.Min(accumulator + delta, 0.1);
            while (accumulator >= fixedDt)
            {
                accumulator -= fixedDt;
                StepSim(fixedDt);
            }
        }

        unitRenderer.Sync(sim, cam, districtFlags, delta);

        terrainTimer += delta;
        if (terrainDirty && terrainTimer >= 0.05)
        {
            terrainDirty = false;
            terrainTimer = 0.0;
            SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh);
        }

        sceneryTimer += delta;
        if (sceneryDirty && sceneryTimer >= 0.12)
        {
            sceneryDirty = false;
            sceneryTimer = 0.0;
            SiegeEnvironmentBuilder.RefreshScenery(scenery, sim.Terrain);
        }

        waterMeshTimer += delta;
        if (waterMeshTimer >= 0.05)
        {
            waterMeshTimer = 0.0;
            SiegeMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Water, waterMesh);
        }

        SyncHud();
    }

    private void UpdateAimVisual()
    {
        Vector3 gp = SiegeMeshBuilder.ToGodot(hoverTarget);
        if (hud.ActiveTool == SiegeTool.Block)
        {
            aimRing.Visible = false;
            arcLine.Visible = false;
            ghostBlock.Visible = true;
            ghostBlock.Position = gp + new Vector3(0, 1.15f, 0);
            return;
        }

        ghostBlock.Visible = false;
        aimRing.Visible = true;
        aimRing.Position = gp + new Vector3(0, 0.12f, 0);
        if (aimRing.MaterialOverride is StandardMaterial3D ringMat)
            ringMat.AlbedoColor = hud.ActiveTool == SiegeTool.Staff
                ? new Color(0.32f, 0.78f, 1.0f, 0.90f)
                : new Color(1.0f, 0.78f, 0.24f, 0.88f);
        if (hud.ActiveTool == SiegeTool.Catapult)
        {
            arcLine.Visible = true;
            var plan = sim.PlanShotFrom(sim.PlayerCatapultOrigin, hoverTarget, hoverHitsWall, isEnemy: false);
            arcImm.ClearSurfaces();
            arcImm.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
            for (int i = 0; i <= 24; i++)
                arcImm.SurfaceAddVertex(SiegeMeshBuilder.ToGodot(SiegeSimulation.SampleArc(plan, i / 24.0)));
            arcImm.SurfaceEnd();
        }
        else arcLine.Visible = false;
    }

    private void RunSmoke()
    {
        var analysis = sim.Terrain.AnalyzeBasins();
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        sim.BreachDam();
        sim.BreachMiddleDam();
        sim.ConnectMoatToRiver();
        sim.LaunchCounterAttack();
        for (int i = 0; i < 240; i++)
        {
            sim.StepWater(1.0 / 30.0);
            sim.StepBattle(1.0 / 30.0);
        }

        double maxBool = 0;
        var r1 = sim.Wall.ApplyImpact(new Vector3d(-3.6, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 1.2), 2.35, 11, sim.Terrain);
        sim.RecordImpact(r1);
        maxBool = Math.Max(maxBool, r1.ElapsedMs);

        var r2 = sim.Wall.ApplyImpact(new Vector3d(-0.6, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 1.2), 2.35, 12, sim.Terrain);
        sim.RecordImpact(r2);
        maxBool = Math.Max(maxBool, r2.ElapsedMs);

        var r3 = sim.Wall.ApplyImpact(new Vector3d(-2.1, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 3.6), 2.35, 13, sim.Terrain);
        sim.RecordImpact(r3);
        maxBool = Math.Max(maxBool, r3.ElapsedMs);

        double moatWater = sim.Water.MoatVolume();
        int districts = sim.Waves.Districts.Count;
        string line = $"SMOKE_OK siege seed={seed} basins={analysis.BasinCount} districts={districts} hits={sim.Hits} breachVol={sim.TotalBreachedVolume:F2} collapsed={sim.TotalCollapsedCount} moatWater={moatWater:F1} drowned={sim.Waves.EnemiesDrowned} ffHits={sim.Waves.FriendlyFireHitsCount} ffKills={sim.Waves.FriendlyFireKills} keepHp={sim.Waves.KeepHp:F0} maxBoolMs={maxBool:F0}\n";
        System.IO.File.WriteAllText(smokePath!, line);
        GD.Print(line.Trim());
        if (sim.TotalBreachedVolume <= 0.5 || sim.TotalCollapsedCount <= 0 || moatWater <= 10.0 || districts < 3)
            GetTree().Quit(1);
        else
            GetTree().Quit(0);
    }
}
