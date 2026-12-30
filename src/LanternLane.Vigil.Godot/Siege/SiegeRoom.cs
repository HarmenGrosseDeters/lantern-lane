using System.Threading.Tasks;
using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Interactive 3D Castle Siege sandbox (Belagerung.bat / --siege):
/// procedural valley with elevated reservoir &amp; earthen dam, dry moat, modular DMesh3 stone wall,
/// catapult firing real async ExactMeshBoolean breaches + Voronoi convex rubble + structural collapse,
/// and 2D pipe-model water flow that interacts with dug channels and fallen stone rubble.
/// CLI flags: --siege, --seed=N, --demo, --at=N[,M,...], --shot=file.png, --smoke=file.txt.
/// </summary>
public sealed partial class SiegeRoom : Node3D
{
    private SiegeSimulation sim = null!;
    private SiegeHud hud = null!;
    private SiegeRubble rubble = null!;
    private Camera3D cam = null!;
    private Node3D wallRoot = null!;
    private Node3D catapultRoot = null!;
    private Node3D catapultArm = null!;
    private readonly Dictionary<int, MeshInstance3D> blockNodes = new();
    private readonly List<Node3D> banners = new();

    private MeshInstance3D terrainNode = null!;
    private ArrayMesh terrainMesh = new();
    private MeshInstance3D waterNode = null!;
    private ArrayMesh waterMesh = new();
    private ShaderMaterial terrainMat = null!;
    private ShaderMaterial waterMat = null!;
    private ShaderMaterial stoneMat = null!;

    private MeshInstance3D aimRing = null!;
    private MeshInstance3D arcLine = null!;
    private ImmediateMesh arcImm = new();
    private MeshInstance3D dustGroup = null!;

    private sealed class ActiveShot
    {
        public required ShotPlan Plan;
        public required MeshInstance3D Boulder;
        public double Elapsed;
        public Task<WallImpactResult>? CutTask;
    }

    private sealed class DustPuff
    {
        public required MeshInstance3D Node;
        public Vector3 Vel;
        public double Age, Life;
    }

    private readonly List<ActiveShot> shots = new();
    private readonly List<DustPuff> puffs = new();

    private Vector3 camTarget = new(-0.5f, 2.4f, -3.5f);
    private double camYaw = 2.02, camPitch = 0.54, camDist = 34.0;
    private bool orbiting;
    private bool digging;
    private double armRecoil;
    private double terrainTimer, waterMeshTimer;
    private bool terrainDirty = true;
    private uint seed = 7;

    private Vector3d hoverTarget = new(0, SiegeTerrain.WallY, SiegeTerrain.PlateauZ + 1.5);
    private bool hoverHitsWall;

    private bool demo;
    private string? shotPath, smokePath;
    private int[] stops = { 175 };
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

        if (smokePath != null)
            RunSmoke();
    }

    private void SetupEnvironment()
    {
        var sun = new DirectionalLight3D
        {
            LightColor = new Color(1.0f, 0.90f, 0.72f),
            LightEnergy = 1.05f,
            ShadowEnabled = true,
            RotationDegrees = new Vector3(-38, 142, 0)
        };
        AddChild(sun);

        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.24f, 0.46f, 0.76f),
            SkyHorizonColor = new Color(0.76f, 0.82f, 0.88f),
            GroundBottomColor = new Color(0.20f, 0.24f, 0.16f),
            GroundHorizonColor = new Color(0.55f, 0.62f, 0.56f),
            SunAngleMax = 24f
        };
        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            AmbientLightSource = global::Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.28f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
            FogEnabled = true,
            FogLightColor = new Color(0.70f, 0.78f, 0.84f),
            FogDensity = 0.0022f
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(cam = new Camera3D { Fov = 48, Near = 0.2f, Far = 200 });
        cam.MakeCurrent();
        UpdateCamera();
    }

    private void SetupMaterials()
    {
        terrainMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Siege/Shaders/siege_terrain.gdshader") };
        waterMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Siege/Shaders/siege_water.gdshader") };
        stoneMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Siege/Shaders/siege_stone.gdshader") };

        AddChild(terrainNode = new MeshInstance3D { Mesh = terrainMesh, MaterialOverride = terrainMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        AddChild(waterNode = new MeshInstance3D { Mesh = waterMesh, MaterialOverride = waterMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(wallRoot = new Node3D { Name = "Wall" });

        aimRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 1.28f, OuterRadius = 1.50f, Rings = 24, RingSegments = 10 },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1.0f, 0.78f, 0.24f, 0.88f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            },
            Visible = false
        };
        AddChild(aimRing);

        arcLine = new MeshInstance3D
        {
            Mesh = arcImm,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1.0f, 0.88f, 0.50f, 0.80f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            },
            Visible = false
        };
        AddChild(arcLine);

        dustGroup = new MeshInstance3D();
        AddChild(dustGroup);
    }

    private void SetupHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        hud = new SiegeHud { Quiet = shotPath != null };
        hud.ToolSelected += t => { hud.ActiveTool = t; hud.Toast(t == SiegeTool.Catapult ? "Katapult" : t == SiegeTool.Dig ? "Graben / Shift = Damm" : "Steinblock"); };
        hud.BreachClicked += TriggerDamBreach;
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
        foreach (var b in banners) b.QueueFree();
        banners.Clear();
        catapultRoot?.QueueFree();
        rubble?.QueueFree();

        sim = new SiegeSimulation(seed);
        var analysis = sim.Terrain.AnalyzeBasins();

        rubble = new SiegeRubble(sim, stoneMat);
        AddChild(rubble);

        foreach (var block in sim.Wall.Blocks)
            AddWallNode(block);

        // Twin red/gold banners atop the flanking towers
        double topZ = SiegeTerrain.PlateauZ + 3 * (1.52 + 0.14 + 0.03);
        foreach (double tx in new[] { -12.45, 12.45 })
        {
            var banner = SiegeMeshBuilder.BuildBanner(SiegeMeshBuilder.ToGodot(new Vector3d(tx, SiegeTerrain.WallY, topZ)), new Color(0.72f, 0.14f, 0.12f));
            AddChild(banner);
            banners.Add(banner);
        }

        // Wooden catapult overlooking the valley & wall
        (catapultRoot, catapultArm) = SiegeMeshBuilder.BuildCatapult();
        double catZ = sim.Terrain.SampleHeight(sim.Terrain.CatapultSpot.x, sim.Terrain.CatapultSpot.y);
        catapultRoot.Position = SiegeMeshBuilder.ToGodot(sim.Terrain.CatapultSpot, catZ - 0.10);
        AddChild(catapultRoot);
        catapultRoot.LookAt(SiegeMeshBuilder.ToGodot(new Vector3d(0, SiegeTerrain.WallY, SiegeTerrain.PlateauZ + 1.5)), Vector3.Up);
        // Flip 180 because catapult spoon faces -Z locally and fires toward -Z
        catapultRoot.RotateY(Mathf.Pi);
        armRecoil = 0;

        SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh);
        SiegeMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Water, waterMesh);
        terrainDirty = false;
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
    }

    private void SyncHud(int? basins = null)
    {
        hud.Seed = sim.Seed;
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
        SpawnDust(SiegeMeshBuilder.ToGodot(sim.Terrain.DamSaddle, 4.4), 18, new Color(0.62f, 0.50f, 0.36f), 2.4f);
        SpawnDust(SiegeMeshBuilder.ToGodot(sim.Terrain.MoatPlug, 2.2), 10, new Color(0.66f, 0.54f, 0.38f), 1.8f);
        hud.Toast("Damm gesprengt — Flutwelle!");
    }

    private void FireCatapult(Vector3d target, bool hitsWall, double radius = SiegeSimulation.DefaultCraterRadius)
    {
        var plan = sim.PlanShot(target, hitsWall, radius);
        var boulder = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.52f, Height = 1.04f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.40f, 0.38f), Roughness = 0.90f },
            Position = SiegeMeshBuilder.ToGodot(plan.Start)
        };
        AddChild(boulder);

        Task<WallImpactResult>? cutTask = null;
        if (hitsWall)
        {
            // Kick off the exact boolean wall cut asynchronously while the boulder is flying!
            cutTask = Task.Run(() => sim.Wall.ComputeImpact(plan.Target, plan.CraterRadius, plan.Seed, sim.Terrain));
        }

        shots.Add(new ActiveShot { Plan = plan, Boulder = boulder, CutTask = cutTask });
        armRecoil = 1.0;
    }

    private void SpawnDust(Vector3 at, int count, Color color, float spread)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = 0.95f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        for (int i = 0; i < count; i++)
        {
            var m = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.22f + (float)rng.NextDouble() * 0.28f, Height = 0.45f, RadialSegments = 6, Rings = 4 },
                MaterialOverride = (Material)mat.Duplicate(),
                Position = at + new Vector3((float)(rng.NextDouble() - 0.5) * spread, (float)rng.NextDouble() * 0.6f, (float)(rng.NextDouble() - 0.5) * spread)
            };
            AddChild(m);
            puffs.Add(new DustPuff
            {
                Node = m,
                Vel = new Vector3((float)(rng.NextDouble() - 0.5) * 3.0f, 1.8f + (float)rng.NextDouble() * 2.6f, (float)(rng.NextDouble() - 0.5) * 3.0f),
                Life = 0.75 + rng.NextDouble() * 0.65
            });
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (hud.ShowHelp)
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
                hud.TryClick(mb.Position);
            else if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape })
                hud.ShowHelp = false;
            return;
        }

        switch (e)
        {
            case InputEventMouseButton mb:
                if (mb.ButtonIndex == MouseButton.Right) orbiting = mb.Pressed;
                else if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed) camDist = Math.Clamp(camDist - 2.6, 13.0, 52.0);
                else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed) camDist = Math.Clamp(camDist + 2.6, 13.0, 52.0);
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (mb.Pressed && hud.TryClick(mb.Position)) return;
                    if (mb.Pressed)
                    {
                        UpdateHover();
                        if (hud.ActiveTool == SiegeTool.Catapult) FireCatapult(hoverTarget, hoverHitsWall);
                        else if (hud.ActiveTool == SiegeTool.Dig) { digging = true; ApplyDigTool(); }
                        else if (hud.ActiveTool == SiegeTool.Block)
                        {
                            var placed = sim.PlaceBlock(hoverTarget);
                            AddWallNode(placed);
                            terrainDirty = true;
                            SpawnDust(SiegeMeshBuilder.ToGodot(hoverTarget), 6, new Color(0.75f, 0.72f, 0.64f), 0.9f);
                        }
                    }
                    else digging = false;
                }
                break;

            case InputEventMouseMotion mm when orbiting:
                camYaw -= mm.Relative.X * 0.006;
                camPitch = Math.Clamp(camPitch + mm.Relative.Y * 0.005, 0.24, 1.25);
                break;

            case InputEventKey { Pressed: true, Echo: false } k:
                switch (k.PhysicalKeycode)
                {
                    case Key.Key1: hud.ActiveTool = SiegeTool.Catapult; break;
                    case Key.Key2: hud.ActiveTool = SiegeTool.Dig; break;
                    case Key.Key3: hud.ActiveTool = SiegeTool.Block; break;
                    case Key.B: TriggerDamBreach(); break;
                    case Key.N: BuildWorld(seed + 1); break;
                    case Key.R: BuildWorld(seed); break;
                    case Key.H: hud.ShowStats = !hud.ShowStats; break;
                    case Key.Space: FireCatapult(hoverTarget, hoverHitsWall); break;
                    case Key.Escape: hud.ShowHelp = true; break;
                    case Key.F11:
                        DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen
                            ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                        break;
                }
                break;
        }
    }

    private void ApplyDigTool()
    {
        bool raise = Input.IsPhysicalKeyPressed(Key.Shift);
        if (raise) sim.Terrain.Raise(hoverTarget.xy, 2.2, 0.55);
        else sim.Terrain.Dig(hoverTarget.xy, 2.2, 0.65);
        terrainDirty = true;
    }

    private void UpdateCamera()
    {
        double hDist = camDist * Math.Cos(camPitch);
        var offset = new Vector3((float)(hDist * Math.Sin(camYaw)), (float)(camDist * Math.Sin(camPitch)), (float)(hDist * Math.Cos(camYaw)));
        cam.Position = camTarget + offset;
        cam.LookAt(camTarget, Vector3.Up);
    }

    private void UpdateHover()
    {
        var mouse = GetViewport().GetMousePosition();
        var gOrigin = cam.ProjectRayOrigin(mouse);
        var gDir = cam.ProjectRayNormal(mouse);
        var cOrigin = SiegeMeshBuilder.ToCore(gOrigin);
        var cDir = SiegeMeshBuilder.ToCore(gDir).Normalized;

        if (hud.ActiveTool != SiegeTool.Dig && sim.Wall.Raycast(cOrigin, cDir) is { } wallHit)
        {
            hoverTarget = wallHit.Point;
            hoverHitsWall = true;
            return;
        }

        // Raymarch against terrain heightfield
        double t = 2.0;
        for (int i = 0; i < 80; i++)
        {
            var p = cOrigin + cDir * t;
            if (Math.Abs(p.x) <= SiegeTerrain.HalfExtent && Math.Abs(p.y) <= SiegeTerrain.HalfExtent)
            {
                double h = sim.Terrain.SampleHeight(p.x, p.y);
                if (p.z <= h)
                {
                    hoverTarget = new Vector3d(p.x, p.y, h);
                    hoverHitsWall = false;
                    return;
                }
            }
            t += 0.9;
        }
        hoverHitsWall = false;
    }

    private void StepDemoScript()
    {
        switch (steps)
        {
            case 42:
                TriggerDamBreach();
                break;
            case 90:
                FireCatapult(new Vector3d(-2.7, SiegeTerrain.WallY + 0.05, SiegeTerrain.PlateauZ + 0.80), hitsWall: true, radius: 1.65);
                break;
            case 125:
                FireCatapult(new Vector3d(-0.9, SiegeTerrain.WallY + 0.05, SiegeTerrain.PlateauZ + 0.80), hitsWall: true, radius: 1.65);
                break;
            case 152:
                FireCatapult(new Vector3d(-1.8, SiegeTerrain.WallY + 0.05, SiegeTerrain.PlateauZ + 2.35), hitsWall: true, radius: 1.65);
                break;
            case 205:
            {
                var placed = sim.PlaceBlock(new Vector3d(4.8, SiegeTerrain.WallY, SiegeTerrain.PlateauZ + 0.75));
                AddWallNode(placed);
                terrainDirty = true;
                break;
            }
        }
    }

    private void StepSim(double dt)
    {
        steps++;
        if (demo && smokePath == null) StepDemoScript();

        sim.StepWater(dt);
        armRecoil = Math.Max(0.0, armRecoil - dt * 2.2);
        catapultArm.Rotation = new Vector3((float)(0.25 + 1.05 * Math.Sin(armRecoil * Math.PI)), 0, 0);

        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s.Elapsed += dt;
            double u = Math.Clamp(s.Elapsed / s.Plan.FlightTime, 0.0, 1.0);
            s.Boulder.Position = SiegeMeshBuilder.ToGodot(SiegeSimulation.SampleArc(s.Plan, u));

            if (u < 1.0) continue;

            // Wait for background ExactMeshBoolean cut if still running (only affects frame arrival, normally already done!)
            if (s.CutTask != null && !s.CutTask.IsCompleted)
            {
                if (shotPath != null) s.CutTask.Wait();
                else continue;
            }

            if (s.CutTask != null)
            {
                var res = s.CutTask.Result;
                sim.Wall.CommitImpact(res);
                sim.RecordImpact(res);
                foreach (int remId in res.RemovedBlockIds)
                {
                    if (blockNodes.Remove(remId, out var node)) node.QueueFree();
                }
                foreach (var nb in res.AddedOrUpdatedBlocks)
                    AddWallNode(nb);
                rubble.Spawn(res.Rubble, s.Plan.Target);
                SpawnDust(SiegeMeshBuilder.ToGodot(s.Plan.Target), 16, new Color(0.76f, 0.72f, 0.62f), 1.7f);
                if (res.CollapsedCount > 0)
                    hud.Toast($"Mauer eingestürzt! ({res.CollapsedCount} Teile)");
            }
            else
            {
                sim.ImpactTerrain(s.Plan.Target);
                terrainDirty = true;
                SpawnDust(SiegeMeshBuilder.ToGodot(s.Plan.Target), 16, new Color(0.58f, 0.46f, 0.34f), 2.1f);
            }

            s.Boulder.QueueFree();
            shots.RemoveAt(i);
        }

        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            var p = puffs[i];
            p.Age += dt;
            if (p.Age >= p.Life) { p.Node.QueueFree(); puffs.RemoveAt(i); continue; }
            p.Node.Position += p.Vel * (float)dt;
            p.Vel.Y -= 2.4f * (float)dt;
            float s = (float)(1.0 + p.Age * 2.2);
            p.Node.Scale = Vector3.One * s;
            if (p.Node.MaterialOverride is StandardMaterial3D sm)
                sm.AlbedoColor = new Color(sm.AlbedoColor, (float)(1.0 - p.Age / p.Life) * 0.65f);
        }

        if (rubble.TerrainDirty)
        {
            terrainDirty = true;
            rubble.TerrainDirty = false;
        }
    }

    public override void _Process(double delta)
    {
        if (smokePath != null) return;

        if (!hud.ShowHelp && shotPath == null)
        {
            // Camera pan & orbit
            double panSpeed = 16.0 * delta;
            var fwd = new Vector3((float)-Math.Sin(camYaw), 0, (float)-Math.Cos(camYaw));
            var right = new Vector3((float)Math.Cos(camYaw), 0, (float)-Math.Sin(camYaw));
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) camTarget += fwd * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) camTarget -= fwd * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) camTarget += right * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) camTarget -= right * (float)panSpeed;
            if (Input.IsPhysicalKeyPressed(Key.Q)) camYaw += 1.4 * delta;
            if (Input.IsPhysicalKeyPressed(Key.E)) camYaw -= 1.4 * delta;
            camTarget.X = Mathf.Clamp(camTarget.X, -18f, 18f);
            camTarget.Z = Mathf.Clamp(camTarget.Z, -18f, 18f);
            UpdateCamera();

            UpdateHover();
            if (digging && hud.ActiveTool == SiegeTool.Dig) ApplyDigTool();
            UpdateAimVisual();
        }
        else
        {
            aimRing.Visible = false;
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
                }
                SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh);
                SiegeMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Water, waterMesh);
            }
            SyncHud();
            if (++waitFrames < 8) return;
            waitFrames = 0;
            string outFile = stops.Length == 1
                ? shotPath
                : $"{System.IO.Path.GetDirectoryName(shotPath) ?? "."}/{System.IO.Path.GetFileNameWithoutExtension(shotPath)}_{stops[stopIdx]:0000}.png";
            GetViewport().GetTexture().GetImage().SavePng(outFile);
            GD.Print($"siege: step {steps}, moat={sim.Water.MoatVolume():0.0} m3, breached={sim.TotalBreachedVolume:0.0} m3, collapsed={sim.TotalCollapsedCount}, blocks={sim.Wall.Blocks.Count}, boolMs={sim.LastBooleanMs:0}");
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

        terrainTimer += delta;
        if (terrainDirty && terrainTimer >= 0.04)
        {
            terrainDirty = false;
            terrainTimer = 0.0;
            SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh);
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
        aimRing.Visible = true;
        aimRing.Position = SiegeMeshBuilder.ToGodot(hoverTarget) + new Vector3(0, 0.08f, 0);
        if (hud.ActiveTool == SiegeTool.Catapult)
        {
            arcLine.Visible = true;
            var plan = sim.PlanShot(hoverTarget, hoverHitsWall);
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
        sim.BreachDam();
        sim.ConnectMoatToRiver();
        for (int i = 0; i < 240; i++) sim.StepWater(1.0 / 30.0);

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
        string line = $"SMOKE_OK siege seed={seed} basins={analysis.BasinCount} hits={sim.Hits} breachVol={sim.TotalBreachedVolume:F2} collapsed={sim.TotalCollapsedCount} moatWater={moatWater:F1} maxBoolMs={maxBool:F0}\n";
        System.IO.File.WriteAllText(smokePath!, line);
        GD.Print(line.Trim());
        if (sim.TotalBreachedVolume <= 0.5 || sim.TotalCollapsedCount <= 0 || moatWater <= 10.0)
            GetTree().Quit(1);
        else
            GetTree().Quit(0);
    }
}
