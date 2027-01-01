using Godot;
using g3;
using gs;
using LanternLane.Vigil.Core.AlpineSiege;
using LanternLane.Vigil.Core.Siege;
using LanternLane.Vigil.Godot.Siege;

namespace LanternLane.Vigil.Godot.AlpineSiege;

/// <summary>
/// Godot 3D scene controller for Alpine Citadel ("Belagerung Alpin" / --alpine).
/// Renders the 200 m stepped mountainside amphitheater, steep-slope glacial cascades,
/// downhill boiling pitch/fire, collapsible viaduct bridges, vertical trap rigs,
/// enemies (with 3D airborne falls), background TerrainContours minimap, and Brotato UI.
/// </summary>
public sealed partial class AlpineSiegeRoom : Node3D
{
    private AlpineSimulation sim = null!;
    private AlpineHud hud = null!;
    private SiegeAudio audio = null!;
    private Camera3D cam = null!;

    private MeshInstance3D terrainNode = null!;
    private ArrayMesh terrainMesh = new();
    private MeshInstance3D waterNode = null!;
    private ArrayMesh waterMesh = new();
    private MeshInstance3D pitchNode = null!;
    private ArrayMesh pitchMesh = new();
    private Node3D wallRoot = null!;
    private Node3D dynamicRoot = null!;
    private Node3D trapRoot = null!;
    private Node3D bridgeRoot = null!;

    private ShaderMaterial terrainMat = null!;
    private ShaderMaterial waterMat = null!;
    private ShaderMaterial stoneMat = null!;
    private StandardMaterial3D pitchMat = null!;

    private readonly Dictionary<int, MeshInstance3D> wallNodes = new();
    private readonly List<(Node3D Pivot, MeshInstance3D Deck)> bridgeRigs = new();
    private readonly List<MeshInstance3D> enemyMeshes = new();
    private readonly Dictionary<int, MeshInstance3D> boulderNodes = new();
    private readonly CylinderMesh millstoneMesh = new() { TopRadius = 1.0f, BottomRadius = 1.0f, Height = 2.6f, RadialSegments = 12 };
    private readonly SphereMesh fallbackBoulderMesh = new() { Radius = 1.0f, Height = 2.0f, RadialSegments = 7, Rings = 5 };
    private readonly StandardMaterial3D boulderMat = new() { AlbedoColor = new Color(0.44f, 0.40f, 0.36f), Roughness = 0.88f };
    private readonly List<MeshInstance3D> defenderMeshes = new();
    private readonly List<MeshInstance3D> sweeperBeams = new();
    private List<MeshInstance3D> damBreachSegments = new();
    private readonly List<(MeshInstance3D Node, double Life)> transientNodes = new();

    private readonly LatestAsyncRunner<AlpineHeightSnapshot, IReadOnlyList<TerrainContourLine>> contourRunner =
        new(snap => AlpineTerrain.ComputeContoursFromSnapshot(snap, interval: 12.0));

    private Vector3 camTarget = new(0f, 88f, -15f);
    private double camYaw = -0.34, camPitch = 0.36, camDist = 470.0;
    private bool orbiting;
    private bool paused;
    private int speedScale = 1;
    private double terrainTimer, fluidTimer, contourCooldown;
    private bool terrainDirty;
    private bool contoursDirty;
    private int steps, waitFrames;
    private double accumulator;
    private uint seed = 7;
    private AlpineCastellanId startCastellan = AlpineCastellanId.AvalancheWarden;
    private bool autoFlag;
    private bool demoFlag;
    private string? shotPath;
    private string? shopShotPath;
    private string? smokePath;
    private int shotAtStep = 140;

    public override void _Ready()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a.StartsWith("--castellan=") && Enum.TryParse<AlpineCastellanId>(a[12..], true, out var cid)) startCastellan = cid;
            if (a == "--auto") autoFlag = true;
            if (a == "--demo") demoFlag = true;
            if (a.StartsWith("--shot=")) shotPath = a[7..];
            if (a.StartsWith("--shop-shot=")) shopShotPath = a[12..];
            if (a.StartsWith("--at=")) shotAtStep = int.Parse(a[5..]);
            if (a.StartsWith("--smoke=")) smokePath = a[8..];
        }

        SetupEnvironment();
        SetupMaterials();
        SetupHud();
        BuildWorld(seed, startCastellan, autoFlag);

        if (smokePath != null)
        {
            RunSmoke();
            return;
        }

        if (shotPath != null)
        {
            hud.ShowCastellanPicker = false;
            hud.ShowShopModal = false;
            sim.AutoCommanderEnabled = true;
        }
        else if (shopShotPath != null)
        {
            hud.ShowCastellanPicker = false;
            hud.ShowShopModal = true;
            sim.AutoCommanderEnabled = false;
        }
        else if (autoFlag || demoFlag)
        {
            hud.ShowCastellanPicker = false;
            hud.ShowShopModal = false;
            if (autoFlag) sim.AutoCommanderEnabled = true;
        }
        else
        {
            hud.ShowCastellanPicker = true;
        }
    }

    private void SetupEnvironment()
    {
        var sun = new DirectionalLight3D
        {
            LightColor = new Color(1.0f, 0.90f, 0.78f),
            LightEnergy = 1.65f,
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = 720f,
            RotationDegrees = new Vector3(-28f, 138f, 0f)
        };
        AddChild(sun);

        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Sky,
            Sky = new Sky
            {
                SkyMaterial = new ProceduralSkyMaterial
                {
                    SkyTopColor = new Color(0.14f, 0.28f, 0.52f),
                    SkyHorizonColor = new Color(0.76f, 0.80f, 0.88f),
                    GroundBottomColor = new Color(0.12f, 0.14f, 0.18f),
                    GroundHorizonColor = new Color(0.56f, 0.60f, 0.66f)
                }
            },
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.56f, 0.68f, 0.86f),
            AmbientLightEnergy = 0.68f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
            FogEnabled = true,
            FogLightColor = new Color(0.68f, 0.76f, 0.86f),
            FogDensity = 0.00018f
        };
        AddChild(new WorldEnvironment { Environment = env });

        cam = new Camera3D { Fov = 50f, Near = 1.0f, Far = 2200f };
        AddChild(cam);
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
        pitchMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.28f,
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.36f, 0.06f),
            EmissionEnergyMultiplier = 1.3f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        AddChild(terrainNode = new MeshInstance3D { Mesh = terrainMesh, MaterialOverride = terrainMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        AddChild(waterNode = new MeshInstance3D { Mesh = waterMesh, MaterialOverride = waterMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(pitchNode = new MeshInstance3D { Mesh = pitchMesh, MaterialOverride = pitchMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(wallRoot = new Node3D { Name = "AlpineWalls" });
        AddChild(bridgeRoot = new Node3D { Name = "AlpineBridges" });
        AddChild(trapRoot = new Node3D { Name = "AlpineTraps" });
        AddChild(dynamicRoot = new Node3D { Name = "AlpineDynamic" });
    }

    private void SetupHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        hud = new AlpineHud { Quiet = shotPath != null || shopShotPath != null };
        hud.CastellanChosen += id =>
        {
            sim.SelectCastellan(id);
            hud.ShowCastellanPicker = false;
            hud.ShowShopModal = true;
            hud.Toast($"Selected {sim.Build.Castellan.Name}!");
        };
        hud.BuyOfferClicked += idx =>
        {
            if (sim.Build.Buy(idx))
            {
                sim.SyncFromBuild();
                audio.PlayPlaceBlock();
            }
        };
        hud.LockOfferClicked += idx => sim.Build.ToggleLock(idx);
        hud.RerollClicked += () => { if (sim.Build.Reroll()) audio.PlayParry(); };
        hud.StartWaveClicked += () =>
        {
            hud.ShowShopModal = false;
            var ev = new AlpineEventLog();
            sim.StartNextWave(ev);
            HandleEvents(ev);
            audio.PlayWaveBell();
        };
        hud.RockslideClicked += () => TriggerTrapGroup(0);
        hud.MillstoneClicked += () => TriggerTrapGroup(1);
        hud.DropBridgeClicked += () => TriggerTrapGroup(2);
        hud.SluiceClicked += () => TriggerTrapGroup(3);
        hud.PitchClicked += () => TriggerTrapGroup(4);
        hud.BlowDamClicked += () =>
        {
            var ev = new AlpineEventLog();
            if (sim.BlowMainDam(ev))
            {
                audio.PlayDamBreach();
                HandleEvents(ev);
            }
        };
        hud.AutoToggleClicked += () =>
        {
            sim.AutoCommanderEnabled = !sim.AutoCommanderEnabled;
            hud.Toast(sim.AutoCommanderEnabled ? "Auto-Commander ON" : "Auto-Commander OFF");
        };
        hud.SpeedCycleClicked += () =>
        {
            if (paused) { paused = false; speedScale = 1; }
            else if (speedScale == 1) speedScale = 2;
            else if (speedScale == 2) speedScale = 4;
            else { paused = true; speedScale = 1; }
            hud.Paused = paused;
            hud.SpeedScale = speedScale;
        };
        layer.AddChild(hud);
    }

    public override void _ExitTree()
    {
        contourRunner.CancelAll();
        base._ExitTree();
    }

    private void BuildWorld(uint s, AlpineCastellanId castellan, bool autoOn)
    {
        contourRunner.CancelAll();
        sim = new AlpineSimulation(s, castellan, autoOn);
        hud.Sim = sim;

        foreach (var kv in wallNodes) kv.Value.QueueFree();
        wallNodes.Clear();
        foreach (var ch in bridgeRoot.GetChildren()) ch.QueueFree();
        bridgeRigs.Clear();
        foreach (var ch in trapRoot.GetChildren()) ch.QueueFree();
        sweeperBeams.Clear();
        damBreachSegments.Clear();
        foreach (var ch in dynamicRoot.GetChildren()) ch.QueueFree();
        enemyMeshes.Clear();
        boulderNodes.Clear();
        defenderMeshes.Clear();
        transientNodes.Clear();

        foreach (var b in sim.Fortress.Blocks)
            AddWallNode(b);

        foreach (var br in sim.Fortress.Bridges)
        {
            var rig = AlpineMeshBuilder.BuildCollapsibleBridge(br.Spec);
            bridgeRoot.AddChild(rig.Pivot);
            bridgeRigs.Add(rig);
        }

        // Static landmarks: High Alpine Keep, Glacial Dam Wall, Terraced Houses, Pines
        trapRoot.AddChild(AlpineMeshBuilder.BuildHighAlpineKeep(sim.Terrain));
        var (damRoot, breachSegs) = AlpineMeshBuilder.BuildAlpineDamWall(sim.Terrain);
        trapRoot.AddChild(damRoot);
        damBreachSegments = breachSegs;
        trapRoot.AddChild(AlpineMeshBuilder.BuildTerracedVillage(sim.Terrain));
        trapRoot.AddChild(AlpineMeshBuilder.BuildPines(sim.Terrain));

        // Visible vertical trap rigs anchored to cliffs & switchbacks
        foreach (var a in sim.Terrain.RockslideChutes)
            trapRoot.AddChild(AlpineMeshBuilder.BuildTrapRig(a, new Color(0.56f, 0.36f, 0.20f), new Vector3(14f, 6f, 5f)));
        foreach (var a in sim.Terrain.MillstoneChutes)
            trapRoot.AddChild(AlpineMeshBuilder.BuildTrapRig(a, new Color(0.46f, 0.46f, 0.48f), new Vector3(7f, 6f, 7f)));
        foreach (var a in sim.Terrain.PitchCauldrons)
            trapRoot.AddChild(AlpineMeshBuilder.BuildTrapRig(a, new Color(0.24f, 0.14f, 0.12f), new Vector3(6f, 4f, 6f)));
        foreach (var a in sim.Terrain.SluiceGates)
            trapRoot.AddChild(AlpineMeshBuilder.BuildTrapRig(a, new Color(0.26f, 0.56f, 0.78f), new Vector3(16f, 8f, 6f)));
        foreach (var a in sim.Terrain.LedgeSweepers)
        {
            var beam = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(18f, 2.2f, 2.2f) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.60f, 0.38f, 0.18f), Roughness = 0.85f },
                Position = AlpineMeshBuilder.ToGodot(a.Position + new Vector3d(0, 0, 3.2))
            };
            trapRoot.AddChild(beam);
            sweeperBeams.Add(beam);
        }

        AlpineMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Fluids, terrainMesh);
        AlpineMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Fluids, waterMesh);
        AlpineMeshBuilder.BuildPitchFireMesh(sim.Terrain, sim.Fluids, pitchMesh);
        hud.TerrainContours = Array.Empty<TerrainContourLine>();
        if (smokePath == null)
            contourRunner.Request(sim.Terrain.SnapshotHeights());
        contoursDirty = false;
        contourCooldown = 0.0;
        SetCameraPreset(1);
    }

    private void AddWallNode(AlpineWallBlock b)
    {
        var inst = new MeshInstance3D
        {
            Mesh = SiegeMeshBuilder.BuildStoneMesh(b.Mesh, b.IsBastion),
            MaterialOverride = stoneMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        wallRoot.AddChild(inst);
        wallNodes[b.Id] = inst;
    }

    private void TriggerTrapGroup(int kind)
    {
        var ev = new AlpineEventLog();
        bool any = false;
        switch (kind)
        {
            case 0:
                for (int i = 0; i < 4; i++) any |= sim.TriggerRockslide(i, ev);
                if (any) audio.PlayWallCollapse();
                break;
            case 1:
                for (int i = 0; i < 4; i++) any |= sim.LaunchMillstone(i, ev);
                if (any) audio.PlayWallImpact();
                break;
            case 2:
                any |= sim.DropBridge(0, ev) | sim.DropBridge(1, ev);
                if (any) audio.PlayWallCollapse();
                break;
            case 3:
                any |= sim.OpenSluice(0, ev) | sim.OpenSluice(1, ev);
                if (any) audio.PlayDamBreach();
                break;
            case 4:
                for (int i = 0; i < sim.Terrain.PitchCauldrons.Length; i++) any |= sim.PourPitch(i, ev);
                if (any) audio.PlayCatapultFire();
                break;
        }
        HandleEvents(ev);
    }

    private void HandleEvents(AlpineEventLog ev)
    {
        foreach (var t in ev.Toasts) hud.Toast(t);
        if (ev.TerrainDirty) { terrainDirty = true; contoursDirty = true; }
        if (ev.WallMeshDirty)
        {
            foreach (int id in ev.RemovedWallIds)
            {
                if (wallNodes.TryGetValue(id, out var n)) { n.QueueFree(); wallNodes.Remove(id); }
            }
            foreach (var b in ev.AddedWallBlocks) AddWallNode(b);
        }
        foreach (var (from, to) in ev.BallistaBolts)
        {
            var p0 = AlpineMeshBuilder.ToGodot(from);
            var p1 = AlpineMeshBuilder.ToGodot(to);
            float len = p0.DistanceTo(p1);
            if (len < 0.5f) continue;
            var bolt = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.25f, Height = len, RadialSegments = 5 },
                MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.92f, 0.55f) },
                Position = (p0 + p1) * 0.5f
            };
            dynamicRoot.AddChild(bolt);
            bolt.LookAt(p1, Vector3.Up);
            bolt.RotateObjectLocal(Vector3.Right, Mathf.Pi * 0.5f);
            transientNodes.Add((bolt, 0.16));
            audio.PlayArrow();
        }
        foreach (var pos in ev.FireBursts)
        {
            var orb = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 6f, Height = 12f, RadialSegments = 8, Rings = 5 },
                MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.48f, 0.10f, 0.72f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
                Position = AlpineMeshBuilder.ToGodot(pos)
            };
            dynamicRoot.AddChild(orb);
            transientNodes.Add((orb, 0.45));
        }
    }

    private void SetCameraPreset(int idx)
    {
        switch (idx)
        {
            case 1: // Sweeping 200 m amphitheater hero shot showing chasm -> viaducts -> switchbacks -> Keep -> glacial dam
                camTarget = new Vector3(0f, 88f, -15f); camYaw = -0.34; camPitch = 0.36; camDist = 470.0; break;
            case 2: // Canyon viaducts & chasm drop
                camTarget = new Vector3(0f, 18f, 140f); camYaw = 0.42; camPitch = 0.34; camDist = 215.0; break;
            case 3: // Mid-cliff hairpin switchbacks & traps
                camTarget = new Vector3(0f, 68f, 12f); camYaw = -0.52; camPitch = 0.42; camDist = 240.0; break;
            case 4: // High Alpine Keep & snow-capped glacial dam
                camTarget = new Vector3(0f, 152f, -185f); camYaw = 0.28; camPitch = 0.32; camDist = 240.0; break;
        }
        UpdateCamera();
    }

    private void UpdateCamera()
    {
        Vector3 off = new(
            (float)(Math.Sin(camYaw) * Math.Cos(camPitch) * camDist),
            (float)(Math.Sin(camPitch) * camDist),
            (float)(Math.Cos(camYaw) * Math.Cos(camPitch) * camDist));
        cam.Position = camTarget + off;
        cam.LookAt(camTarget, Vector3.Up);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (shotPath != null || shopShotPath != null) return;
        if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right) orbiting = mb.Pressed;
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed) camDist = Math.Max(80.0, camDist - 22.0);
            if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed) camDist = Math.Min(900.0, camDist + 24.0);
            if (mb.ButtonIndex == MouseButton.Left && mb.Pressed && hud.TryClick(mb.Position)) return;
        }
        else if (e is InputEventMouseMotion mm && orbiting)
        {
            camYaw -= mm.Relative.X * 0.0065;
            camPitch = Math.Clamp(camPitch + mm.Relative.Y * 0.0055, 0.14, 1.25);
        }
        else if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (hud.ShowCastellanPicker) return;
            if (hud.IsShopModalOpen)
            {
                switch (k.PhysicalKeycode)
                {
                    case Key.F1: SetCameraPreset(1); break;
                    case Key.F2: SetCameraPreset(2); break;
                    case Key.F3: SetCameraPreset(3); break;
                    case Key.F4: SetCameraPreset(4); break;
                    case Key.Space:
                        if (sim.Phase == AlpinePhase.Build)
                        {
                            hud.ShowShopModal = false;
                            var sev = new AlpineEventLog();
                            sim.StartNextWave(sev);
                            HandleEvents(sev);
                        }
                        break;
                }
                return;
            }
            switch (k.PhysicalKeycode)
            {
                case Key.Key1: TriggerTrapGroup(0); break;
                case Key.Key2: TriggerTrapGroup(1); break;
                case Key.Key3: TriggerTrapGroup(2); break;
                case Key.Key4: TriggerTrapGroup(3); break;
                case Key.Key5: TriggerTrapGroup(4); break;
                case Key.B:
                    var ev = new AlpineEventLog();
                    if (sim.BlowMainDam(ev)) HandleEvents(ev);
                    break;
                case Key.T:
                    sim.AutoCommanderEnabled = !sim.AutoCommanderEnabled;
                    hud.Toast(sim.AutoCommanderEnabled ? "Auto-Commander ON" : "Auto-Commander OFF");
                    break;
                case Key.F1: SetCameraPreset(1); break;
                case Key.F2: SetCameraPreset(2); break;
                case Key.F3: SetCameraPreset(3); break;
                case Key.F4: SetCameraPreset(4); break;
                case Key.Space:
                    if (sim.Phase == AlpinePhase.Build)
                    {
                        hud.ShowShopModal = false;
                        var sev = new AlpineEventLog();
                        sim.StartNextWave(sev);
                        HandleEvents(sev);
                    }
                    break;
            }
        }
    }

    public override void _Process(double delta)
    {
        if (contourRunner.TryTakeCompleted(out var readyContours))
            hud.TerrainContours = readyContours;

        const double fixedDt = 1.0 / 20.0;

        if (shopShotPath != null)
        {
            if (waitFrames == 0 && hud.TerrainContours.Count == 0 && contourRunner.IsBusy)
                contourRunner.WaitForIdle(c => hud.TerrainContours = c);
            SyncDynamicMeshes(0.0);
            if (++waitFrames < 8) return;
            GetViewport().GetTexture().GetImage().SavePng(shopShotPath);
            GD.Print($"alpine: saved shop shot {shopShotPath}");
            contourRunner.CancelAll();
            GetTree().Quit(0);
            return;
        }

        if (shotPath != null)
        {
            if (waitFrames == 0)
            {
                while (steps < shotAtStep)
                {
                    steps++;
                    var ev = new AlpineEventLog();
                    sim.Step(fixedDt, ev);
                    if (steps == 60 && shotAtStep >= 80)
                    {
                        sim.Fluids.OpenSluice(0);
                        sim.Fluids.OpenSluice(1);
                        sim.Fluids.PourPitch(new Vector2d(-72.0, 10.0), 2.2, 18.0, igniteImmediately: true);
                        sim.Fluids.PourPitch(new Vector2d( 72.0, -68.0), 2.0, 16.0, igniteImmediately: true);
                        sim.TriggerRockslide(0, ev);
                        sim.LaunchMillstone(1, ev);
                        sim.DropBridge(0, ev);
                    }
                    HandleEvents(ev);
                }
                AlpineMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Fluids, terrainMesh);
                AlpineMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Fluids, waterMesh);
                AlpineMeshBuilder.BuildPitchFireMesh(sim.Terrain, sim.Fluids, pitchMesh);
                if (hud.TerrainContours.Count == 0 && contourRunner.IsBusy)
                    contourRunner.WaitForIdle(c => hud.TerrainContours = c);
            }
            SyncDynamicMeshes(0.0);
            if (++waitFrames < 8) return;
            GetViewport().GetTexture().GetImage().SavePng(shotPath);
            GD.Print($"alpine: step={steps} castellan={sim.Build.Castellan.Id} wave={sim.WaveNumber} kills={sim.TotalKills} keep={sim.KeepHp:0} minZ={sim.Terrain.MinElevation:0.0} maxZ={sim.Terrain.MaxElevation:0.0} reservoir={sim.Fluids.ReservoirFraction * 100:0}%");
            contourRunner.CancelAll();
            GetTree().Quit(0);
            return;
        }

        if (!paused && !hud.ShowCastellanPicker && !hud.ShowShopModal)
        {
            Vector3 fwd = new((float)-Math.Sin(camYaw), 0f, (float)-Math.Cos(camYaw));
            Vector3 right = new((float)Math.Cos(camYaw), 0f, (float)-Math.Sin(camYaw));
            float pan = (float)(110.0 * delta);
            if (Input.IsPhysicalKeyPressed(Key.W)) camTarget += fwd * pan;
            if (Input.IsPhysicalKeyPressed(Key.S)) camTarget -= fwd * pan;
            if (Input.IsPhysicalKeyPressed(Key.D)) camTarget += right * pan;
            if (Input.IsPhysicalKeyPressed(Key.A)) camTarget -= right * pan;

            accumulator = Math.Min(accumulator + delta * speedScale, 0.25);
            while (accumulator >= fixedDt)
            {
                accumulator -= fixedDt;
                var ev = new AlpineEventLog();
                sim.Step(fixedDt, ev);
                HandleEvents(ev);
            }
        }

        UpdateCamera();
        SyncDynamicMeshes(delta);

        terrainTimer += delta;
        if (terrainDirty && terrainTimer >= 0.14)
        {
            terrainDirty = false;
            terrainTimer = 0.0;
            AlpineMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Fluids, terrainMesh);
        }
        fluidTimer += delta;
        if (fluidTimer >= 0.08)
        {
            fluidTimer = 0.0;
            AlpineMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Fluids, waterMesh);
            AlpineMeshBuilder.BuildPitchFireMesh(sim.Terrain, sim.Fluids, pitchMesh);
        }
        contourCooldown += delta;
        if (contoursDirty && contourCooldown >= 1.0)
        {
            contoursDirty = false;
            contourCooldown = 0.0;
            contourRunner.Request(sim.Terrain.SnapshotHeights());
        }
    }

    private void SyncDynamicMeshes(double dt)
    {
        // Glacial dam breach opening
        bool showDamCenter = !sim.Fluids.MainDamBreached;
        for (int i = 0; i < damBreachSegments.Count; i++)
            damBreachSegments[i].Visible = showDamCenter;

        // Collapsible bridge drop hinges (+DropAngle rotates +Z deck downward into chasm)
        for (int i = 0; i < bridgeRigs.Count && i < sim.Fortress.Bridges.Length; i++)
            bridgeRigs[i].Pivot.Rotation = new Vector3((float)sim.Fortress.Bridges[i].DropAngle, 0f, 0f);

        // Ledge sweeper beams
        for (int i = 0; i < sweeperBeams.Count && i < sim.Sweepers.Length; i++)
        {
            sweeperBeams[i].Visible = sim.Sweepers[i].Active;
            sweeperBeams[i].Rotation = new Vector3(0f, (float)sim.Sweepers[i].Angle, 0f);
        }

        // Sync enemies
        while (enemyMeshes.Count < sim.Enemies.Count)
        {
            var mi = new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 1.6f, Height = 5.2f, RadialSegments = 6, Rings = 2 } };
            dynamicRoot.AddChild(mi);
            enemyMeshes.Add(mi);
        }
        for (int i = 0; i < enemyMeshes.Count; i++)
        {
            if (i >= sim.Enemies.Count || !sim.Enemies[i].Alive) { enemyMeshes[i].Visible = false; continue; }
            var e = sim.Enemies[i];
            var mi = enemyMeshes[i];
            mi.Visible = true;
            mi.Position = AlpineMeshBuilder.ToGodot(e.Pos) + new Vector3(0f, 2.6f, 0f);
            float sc = e.Kind switch { AlpineEnemyKind.BossColossus => 2.8f, AlpineEnemyKind.BatteringRam => 1.85f, AlpineEnemyKind.ShieldBearer => 1.15f, _ => 1.0f };
            mi.Scale = new Vector3(sc, sc, sc);
            mi.Rotation = e.Airborne ? new Vector3((float)(sim.SimClock * 7.0), 0f, (float)(sim.SimClock * 5.0)) : Vector3.Zero;
            var col = e.Kind switch
            {
                AlpineEnemyKind.BossColossus => new Color(0.88f, 0.14f, 0.12f),
                AlpineEnemyKind.BatteringRam => new Color(0.46f, 0.24f, 0.12f),
                AlpineEnemyKind.Sapper => new Color(0.95f, 0.72f, 0.16f),
                AlpineEnemyKind.PowderRunner => new Color(1.0f, 0.42f, 0.08f),
                _ => new Color(0.76f, 0.20f, 0.20f)
            };
            if (mi.MaterialOverride is not StandardMaterial3D mat)
            {
                mat = new StandardMaterial3D { Roughness = 0.7f };
                mi.MaterialOverride = mat;
            }
            mat.AlbedoColor = e.BurnTimer > 0.1 ? new Color(1.0f, 0.55f, 0.12f) : col;
        }

        // Sync boulders & rolling millstones (cached per ID, rendering SolidFracture shards when present)
        var liveBoulderIds = new HashSet<int>();
        for (int i = 0; i < sim.Boulders.Count; i++)
        {
            var b = sim.Boulders[i];
            liveBoulderIds.Add(b.Id);
            if (!boulderNodes.TryGetValue(b.Id, out var mi))
            {
                float r = (float)b.Radius;
                if (!b.IsMillstone && b.VisualMesh != null && b.VisualMesh.TriangleCount >= 4)
                {
                    float maxExt = (float)Math.Max(0.5, b.VisualMesh.CachedBounds.MaxDim * 0.5);
                    float sc = r / maxExt;
                    mi = new MeshInstance3D
                    {
                        Mesh = SiegeMeshBuilder.BuildStoneMesh(b.VisualMesh),
                        MaterialOverride = stoneMat,
                        Scale = new Vector3(sc, sc, sc)
                    };
                }
                else
                {
                    mi = new MeshInstance3D
                    {
                        Mesh = b.IsMillstone ? millstoneMesh : fallbackBoulderMesh,
                        MaterialOverride = boulderMat,
                        Scale = b.IsMillstone ? new Vector3(r, 1.0f, r) : new Vector3(r, r, r)
                    };
                }
                dynamicRoot.AddChild(mi);
                boulderNodes[b.Id] = mi;
            }
            mi.Visible = true;
            mi.Position = AlpineMeshBuilder.ToGodot(b.Pos);
            mi.Rotation = new Vector3((float)b.SpinAngle, 0f, b.IsMillstone ? Mathf.Pi * 0.5f : (float)b.SpinAngle * 0.5f);
        }
        if (boulderNodes.Count > liveBoulderIds.Count)
        {
            var stale = new List<int>();
            foreach (var kv in boulderNodes)
            {
                if (!liveBoulderIds.Contains(kv.Key))
                {
                    kv.Value.QueueFree();
                    stale.Add(kv.Key);
                }
            }
            foreach (int id in stale) boulderNodes.Remove(id);
        }

        // Sync staff defenders
        while (defenderMeshes.Count < sim.Defenders.Count)
        {
            var mi = new MeshInstance3D
            {
                Mesh = new CapsuleMesh { Radius = 1.5f, Height = 5.0f, RadialSegments = 6, Rings = 2 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.66f, 0.96f), Roughness = 0.6f }
            };
            dynamicRoot.AddChild(mi);
            defenderMeshes.Add(mi);
        }
        for (int i = 0; i < defenderMeshes.Count; i++)
        {
            if (i >= sim.Defenders.Count) { defenderMeshes[i].Visible = false; continue; }
            defenderMeshes[i].Visible = true;
            defenderMeshes[i].Position = AlpineMeshBuilder.ToGodot(sim.Defenders[i].Pos) + new Vector3(0f, 2.5f, 0f);
        }

        for (int i = transientNodes.Count - 1; i >= 0; i--)
        {
            var tn = transientNodes[i];
            tn.Life -= dt;
            if (tn.Life <= 0.0) { tn.Node.QueueFree(); transientNodes.RemoveAt(i); }
            else transientNodes[i] = tn;
        }
    }

    private void RunSmoke()
    {
        var analysis = sim.Terrain.AnalyzeBasins();
        sim.AutoCommanderEnabled = true;
        sim.StartNextWave();
        for (int i = 0; i < 400 && sim.Phase == AlpinePhase.WaveActive; i++)
            sim.Step(0.05);

        string line = $"SMOKE_OK alpine castellan={sim.Build.Castellan.Id} relief={sim.Terrain.MaxElevation - sim.Terrain.MinElevation:F1} basins={analysis.BasinCount} wave={sim.WaveNumber} kills={sim.TotalKills} keep={sim.KeepHp:F0}\n";
        System.IO.File.WriteAllText(smokePath!, line);
        GD.Print(line.Trim());
        bool ok = (sim.Terrain.MaxElevation - sim.Terrain.MinElevation) >= 195.0 && sim.Fluids.ReservoirVolume() > 100.0;
        contourRunner.CancelAll();
        GetTree().Quit(ok ? 0 : 1);
    }
}
