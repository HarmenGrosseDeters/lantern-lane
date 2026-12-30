using System.Threading.Tasks;
using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Playable 3D Castle Siege vertical slice (Belagerung.bat / --siege):
/// 3-wave Build -> Defend -> Repair loop + Free Sandbox toggle, alpine mountain valley &amp; pine forest,
/// medieval Keep with mounted defensive catapult, wall-bound archers, advancing raiders/sappers/ram/catapults,
/// async ExactMeshBoolean breaches + Voronoi convex rubble + structural collapse, and crack-free 2D pipe-model water.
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
    private SiegeEnvironmentBuilder.ScenerySet scenery = null!;
    private MeshInstance3D outerMountains = null!;
    private Camera3D cam = null!;
    private Node3D wallRoot = null!;
    private Node3D playerCatapultRoot = null!;
    private Node3D playerCatapultArm = null!;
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

    private Vector3 camTarget = new(0.0f, 2.8f, -1.8f);
    private double camYaw = 1.88, camPitch = 0.50, camDist = 40.0;
    private double shakeIntensity;
    private double animClock;
    private bool orbiting;
    private bool digging;
    private double armRecoil;
    private double terrainTimer, waterMeshTimer, sceneryTimer;
    private bool terrainDirty = true;
    private bool sceneryDirty;
    private uint seed = 7;

    private Vector3d hoverTarget = new(0, SiegeTerrain.WallY, SiegeTerrain.PlateauZ + 1.5);
    private bool hoverHitsWall;

    private bool demo;
    private string? shotPath, smokePath;
    private int[] stops = { 250 };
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
            hud.Toast("Welle 1 beginnt!");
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
            RotationDegrees = new Vector3(-36, 138, 0)
        };
        AddChild(sun);

        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.20f, 0.42f, 0.74f),
            SkyHorizonColor = new Color(0.76f, 0.83f, 0.90f),
            GroundBottomColor = new Color(0.18f, 0.22f, 0.15f),
            GroundHorizonColor = new Color(0.54f, 0.62f, 0.58f),
            SunAngleMax = 22f
        };
        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            AmbientLightSource = global::Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.24f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
            FogEnabled = true,
            FogLightColor = new Color(0.70f, 0.79f, 0.88f),
            FogDensity = 0.0018f,
            FogSkyAffect = 0.25f
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(cam = new Camera3D { Fov = 48, Near = 0.2f, Far = 260 });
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
            Mesh = new TorusMesh { InnerRadius = 1.25f, OuterRadius = 1.52f, Rings = 24, RingSegments = 10 },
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
            Mesh = new BoxMesh { Size = new Vector3(2.60f, 1.50f, 1.56f) },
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
            hud.Toast(t == SiegeTool.Catapult ? "Katapult" : t == SiegeTool.Dig ? "Graben / Shift = Damm" : t == SiegeTool.Block ? "Mauer bauen (9 m³ Stein)" : "Stabwächter rufen / sammeln");
        };
        hud.StartWaveClicked += StartWave;
        hud.BreachClicked += TriggerDamBreach;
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
        foreach (var s in shots) s.Boulder.QueueFree();
        shots.Clear();
        foreach (var p in puffs) p.Node.QueueFree();
        puffs.Clear();
        foreach (var kv in blockNodes) kv.Value.QueueFree();
        blockNodes.Clear();
        foreach (var kv in towerCaps) kv.Value.QueueFree();
        towerCaps.Clear();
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

        // Mount the player's defensive catapult atop the Keep front terrace
        (playerCatapultRoot, playerCatapultArm) = SiegeMeshBuilder.BuildCatapult();
        playerCatapultRoot.Scale = new Vector3(0.86f, 0.86f, 0.86f);
        keepRig.CatapultMount.AddChild(playerCatapultRoot);
        armRecoil = 0;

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
            var cap = SiegeEnvironmentBuilder.BuildTowerRoofCap(top, new Color(0.16f, 0.38f, 0.68f));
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
        hud.Hits = sim.Hits;
        hud.MoatWater = sim.Water.MoatVolume();
        hud.BreachedVol = sim.TotalBreachedVolume;
        hud.CollapsedCount = sim.TotalCollapsedCount;
        hud.LastBoolMs = sim.LastBooleanMs;
        hud.ComputingCut = shots.Any(s => s.CutTask is { IsCompleted: false });
        if (basins is { } b) hud.BasinCount = b;
    }

    private void TriggerDamBreach()
    {
        sim.BreachDam();
        sim.ConnectMoatToRiver();
        terrainDirty = true;
        sceneryDirty = true;
        shakeIntensity = Math.Max(shakeIntensity, 0.55);
        audio.PlayDamBreach();
        SpawnPuffs(SiegeMeshBuilder.ToGodot(sim.Terrain.DamSaddle, 4.4), 20, new Color(0.60f, 0.48f, 0.34f), 2.8f, gravity: false);
        SpawnSplash(SiegeMeshBuilder.ToGodot(sim.Terrain.DamSaddle, 3.8), 16, 1.4f);
        hud.Toast("Damm gesprengt — Flutwelle!");
    }

    private void FireShotFrom(Vector3d origin, Vector3d target, bool hitsWall, bool isEnemy, double radius = SiegeSimulation.DefaultCraterRadius)
    {
        var plan = sim.PlanShotFrom(origin, target, hitsWall, isEnemy, radius);
        var boulder = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.50f, Height = 1.0f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = isEnemy ? new Color(0.32f, 0.28f, 0.26f) : new Color(0.46f, 0.44f, 0.40f),
                Roughness = 0.90f
            },
            Position = SiegeMeshBuilder.ToGodot(origin),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(boulder);

        var shot = new ActiveShot { Plan = plan, Boulder = boulder };
        // Start ExactMeshBoolean off-thread while the boulder flies so impacts feel instantaneous!
        if (hitsWall && !shots.Any(s => s.CutTask is { IsCompleted: false }))
            shot.CutTask = Task.Run(() => sim.Wall.ComputeImpact(plan.Target, plan.CraterRadius, plan.Seed, sim.Terrain));

        shots.Add(shot);
        audio.PlayCatapultFire();

        if (!isEnemy)
        {
            playerCatapultRoot.LookAt(SiegeMeshBuilder.ToGodot(target), Vector3.Up);
            playerCatapultRoot.RotateY(Mathf.Pi);
            armRecoil = 1.0;
        }
        SpawnPuffs(SiegeMeshBuilder.ToGodot(origin), 5, new Color(0.84f, 0.80f, 0.72f), 0.7f, gravity: false);
    }

    private void SpawnPuffs(Vector3 at, int count, Color color, float spread, bool gravity, float maxRadius = 0.65f, float alpha = 0.68f)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(color, alpha),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 1.0f
        };
        for (int i = 0; i < count; i++)
        {
            float minR = Math.Min(0.14f, maxRadius * 0.55f);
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
            if (mb2.ButtonIndex == MouseButton.WheelUp && mb2.Pressed) camDist = Math.Max(14.0, camDist - 2.6);
            if (mb2.ButtonIndex == MouseButton.WheelDown && mb2.Pressed) camDist = Math.Min(68.0, camDist + 2.6);
            if (mb2.ButtonIndex == MouseButton.Left)
            {
                if (mb2.Pressed)
                {
                    if (hud.TryClick(mb2.Position)) return;
                    if (sim.Waves.Phase == SiegePhase.Victory || sim.Waves.Phase == SiegePhase.Defeat) return;
                    UpdateHover(mb2.Position);
                    if (hud.ActiveTool == SiegeTool.Catapult)
                        FireShotFrom(sim.PlayerCatapultOrigin, hoverTarget, hoverHitsWall, isEnemy: false);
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
                        var block = sim.PlaceBlock(hoverTarget + new Vector3d(0, 0, 0.72));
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
                        hud.Toast(spawned ? "Stabwächter bereit!" : "Stabwächter zur Bresche befohlen!");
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
                camPitch = Math.Clamp(camPitch + mm.Relative.Y * 0.0055, 0.24, 1.32);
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
                case Key.B: TriggerDamBreach(); break;
                case Key.F: ToggleSandbox(); break;
                case Key.N: BuildWorld(seed + 1); break;
                case Key.R: BuildWorld(seed); break;
                case Key.H: hud.ShowStats = !hud.ShowStats; break;
                case Key.Space:
                    if (sim.Waves.Phase == SiegePhase.Build && !sim.Waves.SandboxMode) StartWave();
                    else FireShotFrom(sim.PlayerCatapultOrigin, hoverTarget, hoverHitsWall, isEnemy: false);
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
        if (!sim.TrySpendEarth(0.5))
        {
            hud.Toast("Erde erschöpft (nächste Welle füllt auf)");
            return;
        }
        if (raise) sim.Terrain.Raise(hoverTarget.xy, 2.35, 0.42);
        else sim.Terrain.Dig(hoverTarget.xy, 2.35, 0.42);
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

        if (hud.ActiveTool != SiegeTool.Dig && sim.Wall.Raycast(cOrigin, cDir) is { } wallHit)
        {
            hoverTarget = wallHit.Point;
            hoverHitsWall = true;
            return;
        }

        double lo = 0.5, hi = 120.0;
        for (double t = 1.0; t < 120.0; t += 0.9)
        {
            var p = cOrigin + cDir * t;
            if (Math.Abs(p.x) > SiegeTerrain.HalfExtent || Math.Abs(p.y) > SiegeTerrain.HalfExtent) continue;
            if (p.z <= sim.Terrain.SampleHeight(p.x, p.y)) { hi = t; lo = Math.Max(0.5, t - 0.9); break; }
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
        shakeIntensity = Math.Max(shakeIntensity, res.CollapsedCount > 0 ? 0.50 : 0.28);
        audio.PlayWallImpact();
        if (res.CollapsedCount > 0)
        {
            audio.PlayWallCollapse();
            hud.Toast($"Einsturz! {res.CollapsedCount} Mauerblock{(res.CollapsedCount > 1 ? "e" : "")} gefallen");
        }
        SpawnPuffs(SiegeMeshBuilder.ToGodot(res.HitPoint), 14, new Color(0.84f, 0.78f, 0.66f), 1.8f, gravity: false);
    }

    private void StepDemoScript()
    {
        if (!demo || smokePath != null) return;
        // Action-packed deterministic Wave 1 battle showcase:
        //   step  75: enemy siege catapult on dry east spur slams center-left lower wall -> real boolean hole + flying rubble
        //   step 155: player breaches northern dam -> flood wave sweeps advancing raiders into moat
        //   step 225: second hit collapses upper course -> player catapult fires back at the enemy spur
        var catPos = new Vector3d(sim.Terrain.CatapultSpot.x, sim.Terrain.CatapultSpot.y,
            sim.Terrain.SampleHeight(sim.Terrain.CatapultSpot.x, sim.Terrain.CatapultSpot.y) + 2.1);
        if (steps == 75)
            FireShotFrom(catPos,
                new Vector3d(-2.2, SiegeTerrain.WallY + 0.05, SiegeTerrain.PlateauZ + 0.90), true, isEnemy: true, radius: 1.65);
        if (steps == 155)
            TriggerDamBreach();
        if (steps == 225)
            FireShotFrom(catPos,
                new Vector3d(-0.8, SiegeTerrain.WallY + 0.05, SiegeTerrain.PlateauZ + 1.15), true, isEnemy: true, radius: 1.68);
        if (steps == 260)
            FireShotFrom(sim.PlayerCatapultOrigin,
                new Vector3d(sim.Terrain.CatapultSpot.x, sim.Terrain.CatapultSpot.y,
                    sim.Terrain.SampleHeight(sim.Terrain.CatapultSpot.x, sim.Terrain.CatapultSpot.y)), false, isEnemy: false, radius: 1.85);
    }

    private void StepSim(double dt)
    {
        steps++;
        animClock += dt;
        StepDemoScript();
        sim.StepWater(dt);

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
            if (demo && shotPath != null) continue; // demo shots are tightly choreographed above
            FireShotFrom(es.Origin, es.Target, hitsWall: true, isEnemy: true, radius: es.Radius);
        }
        foreach (var rh in battleEv.RamHits)
        {
            audio.PlayRamSlam();
            shakeIntensity = Math.Max(shakeIntensity, 0.34);
            var res = sim.Wall.ApplyImpact(rh.Target, rh.Radius, steps * 17, sim.Terrain);
            CommitWallImpact(res);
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
                SpawnPuffs(SiegeMeshBuilder.ToGodot(pos), 1, new Color(0.84f, 0.80f, 0.74f), 0.14f, gravity: false, maxRadius: 0.24f, alpha: 0.38f);
            }

            if (u >= 1.0)
            {
                s.Boulder.QueueFree();
                shots.RemoveAt(i);
                if (s.Plan.HitsWall)
                {
                    WallImpactResult res;
                    if (s.CutTask != null)
                        res = s.CutTask.GetAwaiter().GetResult();
                    else
                        res = sim.Wall.ApplyImpact(s.Plan.Target, s.Plan.CraterRadius, s.Plan.Seed, sim.Terrain);
                    CommitWallImpact(res);
                }
                else
                {
                    double depth = sim.Water.SampleDepth(s.Plan.Target.x, s.Plan.Target.y);
                    sim.ImpactTerrain(s.Plan.Target, 2.5, 2.2);
                    terrainDirty = true;
                    sceneryDirty = true;
                    shakeIntensity = Math.Max(shakeIntensity, 0.28);
                    if (!s.Plan.IsEnemy)
                    {
                        var splashEv = new SiegeStepEvents();
                        int killed = sim.ApplyBoulderSplash(s.Plan.Target, 3.6, 92.0, splashEv);
                        foreach (var t in splashEv.Toasts) hud.Toast(t);
                        if (killed > 0 && splashEv.Toasts.Count == 0) hud.Toast($"Volltreffer! {killed} ausgeschaltet");
                    }
                    if (depth > 0.12)
                        SpawnSplash(SiegeMeshBuilder.ToGodot(s.Plan.Target), 14, 1.2f);
                    else
                        SpawnPuffs(SiegeMeshBuilder.ToGodot(s.Plan.Target), 12, new Color(0.56f, 0.44f, 0.30f), 1.9f, gravity: true);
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

        // Subtle brazier flicker & banner flutter
        float flick = 2.2f + 0.45f * (float)Math.Sin(animClock * 9.5) + 0.2f * (float)Math.Cos(animClock * 17.0);
        keepRig.BrazierLeft.LightEnergy = flick;
        keepRig.BrazierRight.LightEnergy = flick * 0.94f;
        keepRig.Banner.Rotation = new Vector3(0, (float)Math.Sin(animClock * 2.4) * 0.14f, 0);

        // Catapult throwing arm recoil animation
        if (armRecoil > 0)
        {
            armRecoil = Math.Max(0.0, armRecoil - dt * 2.6);
            playerCatapultArm.RotationDegrees = new Vector3((float)Math.Sin(armRecoil * Math.PI) * -56f, 0, 0);
        }
        else playerCatapultArm.RotationDegrees = Vector3.Zero;

        shakeIntensity = Math.Max(0.0, shakeIntensity - dt * 1.8);
    }

    public override void _Process(double delta)
    {
        if (!hud.ShowHelp && shotPath == null)
        {
            double panSpeed = (16.0 + camDist * 0.22) * delta;
            Vector3 fwd = new((float)-Math.Sin(camYaw), 0, (float)-Math.Cos(camYaw));
            Vector3 right = new((float)Math.Cos(camYaw), 0, (float)-Math.Sin(camYaw));
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) camTarget += fwd * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) camTarget -= fwd * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) camTarget += right * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) camTarget -= right * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.Q)) camYaw += 1.4 * delta;
            if (Input.IsPhysicalKeyPressed(Key.E)) camYaw -= 1.4 * delta;
            camTarget.X = Math.Clamp(camTarget.X, -22f, 22f);
            camTarget.Z = Math.Clamp(camTarget.Z, -22f, 22f);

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
                    unitRenderer.Sync(sim, cam, fixedDt);
                }
                SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh);
                SiegeMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Water, waterMesh);
                SiegeEnvironmentBuilder.RefreshScenery(scenery, sim.Terrain);
            }
            unitRenderer.Sync(sim, cam, 0.0);
            SyncHud();
            if (++waitFrames < 8) return;
            waitFrames = 0;
            string outFile = stops.Length == 1
                ? shotPath
                : $"{System.IO.Path.GetDirectoryName(shotPath) ?? "."}/{System.IO.Path.GetFileNameWithoutExtension(shotPath)}_{stops[stopIdx]:0000}.png";
            GetViewport().GetTexture().GetImage().SavePng(outFile);
            GD.Print($"siege: step {steps}, moat={sim.Water.MoatVolume():0.0} m3, breached={sim.TotalBreachedVolume:0.0} m3, collapsed={sim.TotalCollapsedCount}, enemies={sim.Waves.AliveEnemyCount}, drowned={sim.Waves.EnemiesDrowned}, launches={sim.Waves.StaffLaunchesCount}, ffHits={sim.Waves.FriendlyFireHitsCount}, ffKills={sim.Waves.FriendlyFireKills}, keepHp={sim.Waves.KeepHp:0}, blocks={sim.Wall.Blocks.Count}, boolMs={sim.LastBooleanMs:0}");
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

        unitRenderer.Sync(sim, cam, delta);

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
            ghostBlock.Position = gp + new Vector3(0, 0.72f, 0);
            return;
        }

        ghostBlock.Visible = false;
        aimRing.Visible = true;
        aimRing.Position = gp + new Vector3(0, 0.10f, 0);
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
        sim.ConnectMoatToRiver();
        for (int i = 0; i < 240; i++)
        {
            sim.StepWater(1.0 / 30.0);
            sim.StepBattle(1.0 / 30.0);
        }

        double maxBool = 0;
        var r1 = sim.Wall.ApplyImpact(new Vector3d(-2.7, SiegeTerrain.WallY, SiegeTerrain.PlateauZ + 0.78), 1.65, 11, sim.Terrain);
        sim.RecordImpact(r1);
        maxBool = Math.Max(maxBool, r1.ElapsedMs);

        var r2 = sim.Wall.ApplyImpact(new Vector3d(-0.9, SiegeTerrain.WallY, SiegeTerrain.PlateauZ + 0.78), 1.65, 12, sim.Terrain);
        sim.RecordImpact(r2);
        maxBool = Math.Max(maxBool, r2.ElapsedMs);

        var r3 = sim.Wall.ApplyImpact(new Vector3d(-1.8, SiegeTerrain.WallY, SiegeTerrain.PlateauZ + 2.35), 1.65, 13, sim.Terrain);
        sim.RecordImpact(r3);
        maxBool = Math.Max(maxBool, r3.ElapsedMs);

        double moatWater = sim.Water.MoatVolume();
        string line = $"SMOKE_OK siege seed={seed} basins={analysis.BasinCount} hits={sim.Hits} breachVol={sim.TotalBreachedVolume:F2} collapsed={sim.TotalCollapsedCount} moatWater={moatWater:F1} drowned={sim.Waves.EnemiesDrowned} ffHits={sim.Waves.FriendlyFireHitsCount} ffKills={sim.Waves.FriendlyFireKills} keepHp={sim.Waves.KeepHp:F0} maxBoolMs={maxBool:F0}\n";
        System.IO.File.WriteAllText(smokePath!, line);
        GD.Print(line.Trim());
        if (sim.TotalBreachedVolume <= 0.5 || sim.TotalCollapsedCount <= 0 || moatWater <= 10.0)
            GetTree().Quit(1);
        else
            GetTree().Quit(0);
    }
}
