using System.Threading.Tasks;
using Godot;
using g3;
using gs;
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
    private readonly SiegeCameraDirector cameraDirector = new();
    private readonly SiegeWorksVisuals worksVisuals = new();
    private DirectionalLight3D sun = null!;
    private Camera3D cam = null!;
    private global::Godot.Environment environment = null!;
    private readonly HashSet<string> without = new();
    private Node3D wallRoot = null!;
    private readonly Node3D[] trebRoots = new Node3D[4];
    private readonly Node3D[] trebArms = new Node3D[4];
    private readonly double[] trebRecoil = new double[4];
    private readonly Dictionary<int, MeshInstance3D> blockNodes = new();
    private readonly Dictionary<int, Node3D> towerCaps = new();
    private readonly Dictionary<int, Node3D> repairBraces = new();

    private MeshInstance3D terrainNode = null!;
    private ArrayMesh terrainMesh = new();
    private MeshInstance3D waterNode = null!;
    private ArrayMesh waterMesh = new();
    private MeshInstance3D sightlineNode = null!;
    private ArrayMesh sightlineMesh = new();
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
        public InFlightCut? PrecomputedCut;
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
    private readonly SiegeAsyncCoordinator asyncCoord = new();
    private readonly LatestAsyncRunner<TerrainHeightSnapshot, IReadOnlyList<TerrainContourLine>> contourRunner = new(snap => SiegeTerrain.ComputeContoursFromSnapshot(snap, interval: 4.0));

    // Closer low-haze overview showing all 3 concentric rings, breaches, and danger flanks clearly
    private Vector3 camTarget = new(0.0f, 14.0f, 0.0f);
    private double camYaw = 0.72, camPitch = 0.68, camDist = 205.0;
    private double shakeIntensity;
    private double animClock;
    private bool orbiting;
    private bool digging;
    private double terrainTimer, waterMeshTimer, sceneryTimer, contourCooldown;
    private bool terrainDirty = true;
    private bool sceneryDirty;
    private bool contoursDirty;
    private uint seed = 7;
    private SiegeMode mode = SiegeMode.Citadel;
    private bool showSightlines;
    private int sightlineWallVersion = -1;
    private int simSpeed = 1;
    private bool paused;
    private bool autoCamera;
    private bool worksAutoFlag;
    private double manualCamHoldTimer;
    private double autoCamTimer;
    private Vector3 autoCamGoalTarget = new(0.0f, 18.0f, 0.0f);
    private double autoCamGoalYaw = 0.72, autoCamGoalPitch = 0.66, autoCamGoalDist = 340.0;

    private Vector3d hoverTarget = new(0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 4.0);
    private bool hoverHitsWall;
    private int hoverBlockId = -1;

    private bool demo;
    private bool benchHits;
    private string? shotPath, smokePath, towerShotPrefix, parleyShotPath, crisisShotPath, assaultShotPath;
    private int towerShotFrame, towerShotsFired;
    private bool towerShotToppled;
    private int towerToppleFrame = -1;
    private Vector3d towerShotCenter, towerShotCamPos;
    private Vector2d towerShotOutward, towerShotTangent;
    private int[] stops = { 210 };
    private int stopIdx, steps, waitFrames;
    private double accumulator;
    private readonly Random rng = new(13);

    // Hit frame-time benchmark state (--bench-hits)
    private sealed class BenchHitRecord
    {
        public int Index;
        public long LandedTick;
        public bool Landed;
        public bool Committed;
        public double HoleDelayMs;
        public double MaxFrameMsWithin500ms;
        public double CommitFrameMs;
        public string CommitDetail = "";
        public double WindowElapsedMs;
    }
    private readonly List<BenchHitRecord> benchRecords = new();
    private BenchHitRecord? activeBench;
    private int benchShotIndex;
    private int benchCurrentShotId = -1;
    private long benchLastFrameTick;
    private double lastFinalizeRecordMs, lastFinalizeNodesMs, lastFinalizeRubbleMs, lastFinalizeTotalMs;
    private string lastFinalizeStepDetail = "";
    private bool committedThisFrame;
    private Vector3d[] benchTargets = Array.Empty<Vector3d>();

    public override void _Ready()
    {
        bool hasWorks = false, hasAuto = false, hasToybox = false;
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a == "--demo") demo = true;
            if (a == "--bench-hits") benchHits = true;
            if (a is "--toybox" or "--small") hasToybox = true;
            if (a is "--auto" or "--commander") hasAuto = true;
            if (a == "--works") hasWorks = true;
            if (a.StartsWith("--shot=")) shotPath = a[7..];
            if (a.StartsWith("--parley-shot=")) parleyShotPath = a[14..];
            if (a.StartsWith("--crisis-shot=")) crisisShotPath = a[14..];
            if (a.StartsWith("--assault-shot=")) assaultShotPath = a[15..];
            if (a.StartsWith("--tower-shot=")) towerShotPrefix = a[13..];
            if (a.StartsWith("--at=")) stops = a[5..].Split(',').Select(int.Parse).ToArray();
            if (a.StartsWith("--smoke=")) (smokePath, demo) = (a[8..], true);
            if (a.StartsWith("--without=")) without.UnionWith(a[10..].Split(','));
        }
        if (hasWorks)
        {
            mode = SiegeMode.SiegeWorks;
            autoCamera = true;
            worksAutoFlag = hasAuto;
        }
        else if (hasAuto)
        {
            mode = SiegeMode.Commander;
            autoCamera = true;
        }
        else if (hasToybox)
        {
            mode = SiegeMode.Toybox;
        }

        if (shotPath == null && smokePath == null && parleyShotPath == null && crisisShotPath == null && assaultShotPath == null)
            _ = SiegeWall.WarmUpAsync();

        SetupEnvironment();
        SetupMaterials();
        SetupHud();
        BuildWorld(seed);
        // pictures from the command line are taken with everything on, on any machine
        ApplyPicture(Picture.Choose(shotPath != null || towerShotPrefix != null || parleyShotPath != null || crisisShotPath != null || assaultShotPath != null ? PictureLevel.High : null));

        if (towerShotPrefix != null)
        {
            var tower = sim.Wall.Blocks.First(b => b.IsTower && b.Tier == 1);
            towerShotCenter = tower.Bounds.Center;
            towerShotOutward = towerShotCenter.xy.Normalized;
            towerShotTangent = new Vector2d(-towerShotOutward.y, towerShotOutward.x);
            double aimZ = sim.Terrain.TierZ(1) + 3.5;
            towerShotCamPos = new Vector3d(towerShotCenter.x + towerShotOutward.x * 40.0, towerShotCenter.y + towerShotOutward.y * 40.0, aimZ);

            // Place camera high and unobstructed above the trees looking at both the notched tower and full landing zone.
            var lookTarget = new Vector3d(towerShotCenter.x + towerShotOutward.x * 12.0, towerShotCenter.y + towerShotOutward.y * 12.0, sim.Terrain.TierZ(1) + 4.0);
            camTarget = SiegeMeshBuilder.ToGodot(lookTarget);
            double sideAng = Math.Atan2(towerShotOutward.x, -towerShotOutward.y) - 1.35;
            camYaw = sideAng;
            camPitch = 0.78;
            camDist = 66.0;
            hud.ActiveTool = SiegeTool.Catapult;
            UpdateCamera();
        }

        if (demo && smokePath == null)
        {
            SpawnDemoUnits();
        }

        if (benchHits)
        {
            double r = sim.Terrain.ActiveOuterRadius;
            double z = sim.Terrain.TierZ(1) + 4.0;
            double twAng = 0.5 * (Math.PI * 2.0 / 8.0);
            benchTargets = new[]
            {
                new Vector3d(0.0, r, z),                             // 1: North gate (very first action!)
                new Vector3d(6.0, r, z),                             // 2: North gate adjacent
                new Vector3d(r, 0.0, z),                             // 3: East gate
                new Vector3d(0.0, -r, z),                            // 4: South gate
                new Vector3d(-r, 0.0, z),                            // 5: West gate
                new Vector3d(Math.Cos(twAng) * (r + 3.2), Math.Sin(twAng) * (r + 3.2), sim.Terrain.TierZ(1) + 2.5), // 6: NE tower notch
                new Vector3d(Math.Cos(twAng) * (r + 2.2), Math.Sin(twAng) * (r + 2.2), sim.Terrain.TierZ(1) + 2.2), // 7: NE tower deepen
                new Vector3d(-6.0, r, z),                            // 8: North gate west side
                new Vector3d(r, 6.0, z),                             // 9: East gate north side
                new Vector3d(6.0, -r, z),                            // 10: South gate east side
                new Vector3d(-r, -6.0, z),                           // 11: West gate south side
            };
            benchShotIndex = 0;
            benchLastFrameTick = 0;
        }

        if (smokePath != null)
            RunSmoke();
    }

    private void SpawnDemoUnits()
    {
        if (mode == SiegeMode.SiegeWorks && sim.Works != null)
        {
            var works = sim.Works;
            if (parleyShotPath != null)
            {
                // Advance digging briefly so trenches carve visibly, then complete an assault into Parley with rich intel.
                for (int i = 0; i < 65; i++) sim.StepSiegeWorks(0.05);
                works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
                var targets = sim.Waves.Enemies.Where(e => e.Alive).Take(8).ToList();
                for (int i = 0; i < targets.Count; i++)
                {
                    targets[i].Hp = 1.0;
                    if (i < 6) sim.Waves.ApplyFireDamageInRadius(targets[i].Pos.xy, 2.0, 20.0);
                }
                foreach (var e in sim.Waves.Enemies) e.Alive = false;
                sim.Waves.ForcePhase(SiegePhase.Build);
                works.PostBattleStep(sim, new SiegeStepEvents());
                works.AddGold(120);
                terrainDirty = true;
                return;
            }
            if (crisisShotPath != null)
            {
                for (int i = 0; i < 45; i++) sim.StepSiegeWorks(0.05);
                works.CrisisAutoResolve = false;
                works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
                var hit = new WallImpactResult(new Vector3d(0, sim.Terrain.ActiveOuterRadius, 7), new List<int>(), new List<WallBlock>(), new List<RubblePiece>(), 80.0, 0, 1.0, 0, IsPlayerTriggered: false);
                works.ObserveWallImpact(hit, sim, new SiegeStepEvents());
                terrainDirty = true;
                return;
            }
            if (assaultShotPath != null)
            {
                // Dig until the trench reaches the moat and launches a live Assault, then step 90 battle ticks.
                works.CrisisAutoResolve = true;
                for (int i = 0; i < 800 && works.Phase == SiegeWorksPhase.Digging; i++)
                    sim.StepSiegeWorks(0.05);
                if (works.Phase == SiegeWorksPhase.Digging)
                    works.LaunchAssaultFromTrenches(sim, new SiegeStepEvents());
                for (int i = 0; i < 90; i++)
                    StepSim(1.0 / 30.0);
                terrainDirty = true;
                return;
            }
            // Regular --works --demo: carve visible sap segments and keep trenches advancing (or launch assault if at>=100)
            for (int i = 0; i < 80; i++)
                sim.StepSiegeWorks(0.05);
            if (works.Trenches.Count > 0)
                works.Trenches[0].BossKind = TrenchBossKind.GiantTrebuchet;
            terrainDirty = true;
            hud.Toast("Schanzwerk — Annäherungsgräben im Vortrieb!");
            return;
        }

        if (mode == SiegeMode.Commander)
        {
            var ev = new SiegeStepEvents();
            sim.Commander.Doctrine = SiegeDoctrine.BastionTraps;
            sim.Commander.StartWaveWithAutoPrep(sim, ev);
            ApplyCommanderStepVisuals(ev);
            sim.Waves.SpawnEnemy(EnemyKind.BossBreaker, new Vector3d(0.0, 236.0, sim.Terrain.SampleHeight(0.0, 236.0)), FlankDir.North);
            sim.Waves.SpawnEnemy(EnemyKind.BossTitan, new Vector3d(244.0, 0.0, sim.Terrain.SampleHeight(244.0, 0.0)), FlankDir.East);
            sim.Waves.SpawnEnemy(EnemyKind.SiegeTower, new Vector3d(-224.0, 0.0, sim.Terrain.SampleHeight(-224.0, 0.0)), FlankDir.West);
            sim.Waves.SpawnEnemy(EnemyKind.WarShaman, new Vector3d(-18.0, -236.0, sim.Terrain.SampleHeight(-18.0, -236.0)), FlankDir.South);
            for (int i = 0; i < 6; i++)
            {
                double sx = 228.0 + (i - 2.5) * 5.0, sy = -18.0 + i * 4.0;
                sim.Waves.SpawnEnemy(EnemyKind.ShieldBearer, new Vector3d(sx, sy, sim.Terrain.SampleHeight(sx, sy)), FlankDir.East);
            }
            hud.Toast("960m Großbelagerung Auto — Kommandant übernimmt alle Systeme!");
            return;
        }

        sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        if (mode == SiegeMode.Toybox)
        {
            sim.Waves.SpawnEnemy(EnemyKind.SiegeTower, new Vector3d(-68.0, 0.0, sim.Terrain.SampleHeight(-68.0, 0.0)), FlankDir.West);
            sim.Waves.SpawnEnemy(EnemyKind.BossBreaker, new Vector3d(0.0, 74.0, sim.Terrain.SampleHeight(0.0, 74.0)), FlankDir.North);
            sim.Waves.SpawnEnemy(EnemyKind.ShieldBearer, new Vector3d(68.0, 10.0, sim.Terrain.SampleHeight(68.0, 10.0)), FlankDir.East);
            sim.Waves.SpawnEnemy(EnemyKind.PowderRunner, new Vector3d(68.0, 14.0, sim.Terrain.SampleHeight(68.0, 14.0)), FlankDir.East);
            hud.Toast("Kleine Festung — Kerben, Fluten, Strebepfeiler & Sichtlinie!");
            return;
        }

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

    /// <summary>Evening: a low warm sun against blue shade, so that walls get depth and every breach stands out.</summary>
    private void SetupEnvironment()
    {
        sun = new DirectionalLight3D
        {
            LightColor = new Color(1.0f, 0.80f, 0.60f),
            LightEnergy = 1.55f,
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = mode.IsGrandLayout() ? 720f : 420f,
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
        AddChild(cam = new Camera3D { Fov = 52, Near = 0.8f, Far = 2800 });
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
        AddChild(sightlineNode = new MeshInstance3D
        {
            Mesh = sightlineMesh,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(0.24f, 0.90f, 1.0f, 0.24f),
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                NoDepthTest = false
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        });
        AddChild(wallRoot = new Node3D { Name = "Wall" });

        unitRenderer = new SiegeUnitRenderer();
        AddChild(unitRenderer);
        AddChild(worksVisuals.Root);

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
            if (mode == SiegeMode.Toybox)
            {
                hud.Toast(t == SiegeTool.Catapult ? "[1] Kerben & Kippen" : t == SiegeTool.Dig ? "[2] Flut & Graben (Shift = Damm)" : "[3] Strebepfeiler (18 Holz / Shift = 28 Basalt)");
            }
            else
            {
                hud.Toast(t == SiegeTool.Catapult ? "4-Ecken-Tribock" : t == SiegeTool.Dig ? "Graben / Shift = Damm" : t == SiegeTool.Block ? $"Mauer ({sim.Waves.Progression.BlockStoneCost:0} m³)" : "Stabwächter rufen");
            }
        };
        hud.StartWaveClicked += StartWave;
        hud.CounterAttackClicked += TriggerCounterAttack;
        hud.BreachClicked += TriggerDamBreach;
        hud.MiddleBreachClicked += TriggerMiddleDamBreach;
        hud.ToggleSightlinesClicked += ToggleSightlines;
        hud.ToggleModeClicked += ToggleMode;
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
        hud.DoctrineSelected += SelectDoctrine;
        hud.CycleFocusClicked += CycleFocusFlank;
        hud.PrepOrderClicked += ExecutePrepOrder;
        hud.SpeedSelected += SetSpeedOrPause;
        hud.ToggleAutoCamClicked += ToggleAutoCamera;
        WireWorksHudEvents();
        layer.AddChild(hud);
    }

    private void WireWorksHudEvents()
    {
        var wh = hud.WorksHud;
        wh.SpeedSelected += sp =>
        {
            cameraDirector.SpeedMultiplier = sp;
            simSpeed = sp;
        };
        wh.ToggleCrisisAutoClicked += () =>
        {
            if (sim.Works == null) return;
            sim.Works.CrisisAutoResolve = !sim.Works.CrisisAutoResolve;
            hud.Toast(sim.Works.CrisisAutoResolve ? "Krisen an Kastellan übergeben" : "Krisen manuell entscheiden");
            if (sim.Works.CrisisAutoResolve && sim.Works.Phase == SiegeWorksPhase.Crisis && sim.Works.ActiveCrisis != null)
            {
                var policy = sim.WorksPolicy ?? FocusedSiegeWorksPolicy.CreateBalanced();
                bool chooseA = policy.ChooseCrisisOrder(sim, sim.Works, sim.Works.ActiveCrisis, rng);
                ApplyCrisisOrderWithFeedback(chooseA);
            }
        };
        wh.CounterWorkFloodClicked += tid =>
        {
            if (sim.Works == null) return;
            var ev = new SiegeStepEvents();
            if (sim.Works.TryCounterWorkFlood(tid, sim, ev))
            {
                if (ev.TerrainChanged) terrainDirty = true;
                foreach (var t in ev.Toasts) hud.Toast(t);
                audio.PlayDig();
            }
            else
            {
                var tr = sim.Works.Trenches.FirstOrDefault(t => t.Id == tid && t.Active);
                bool nw = tr != null && tr.Flank is FlankDir.North or FlankDir.West;
                if (tr != null && tr.HeadXY.Length > SiegeWorksState.CounterWorkMaxRange)
                    hud.Toast($"Graben noch zu weit entfernt ({tr.HeadXY.Length:0} m > {SiegeWorksState.CounterWorkMaxRange:0} m)!");
                else if (tr != null && sim.Water.ReservoirChargeFraction(nw) < 0.30)
                    hud.Toast("Speicher zu niedrig (<30%)!");
                else if (sim.Works.Gold < SiegeWorksState.CounterWorkFloodCost)
                    hud.Toast("Zu wenig Gold zum Fluten!");
            }
        };
        wh.CounterWorkMineClicked += tid =>
        {
            if (sim.Works == null) return;
            var ev = new SiegeStepEvents();
            if (sim.Works.TryCounterWorkMine(tid, sim, ev))
            {
                if (ev.TerrainChanged) terrainDirty = true;
                foreach (var t in ev.Toasts) hud.Toast(t);
                audio.PlayWallCollapse();
            }
            else
            {
                var tr = sim.Works.Trenches.FirstOrDefault(t => t.Id == tid && t.Active);
                if (tr != null && tr.HeadXY.Length > SiegeWorksState.CounterWorkMaxRange)
                    hud.Toast($"Graben noch zu weit entfernt ({tr.HeadXY.Length:0} m)!");
                else if (sim.Works.Gold < sim.Works.GetCounterWorkMineCost())
                    hud.Toast("Zu wenig Gold für Gegenmine!");
            }
        };
        wh.CounterWorkSortieClicked += tid =>
        {
            if (sim.Works == null) return;
            var ev = new SiegeStepEvents();
            if (sim.Works.TryCounterWorkSortie(tid, sim, ev))
            {
                foreach (var t in ev.Toasts) hud.Toast(t);
                audio.PlayParry();
            }
            else
            {
                var tr = sim.Works.Trenches.FirstOrDefault(t => t.Id == tid && t.Active);
                if (tr != null && tr.HeadXY.Length > SiegeWorksState.CounterWorkMaxRange)
                    hud.Toast($"Graben noch zu weit entfernt ({tr.HeadXY.Length:0} m)!");
                else if (sim.Works.Gold < SiegeWorksState.CounterWorkSortieCost)
                    hud.Toast("Zu wenig Gold für Ausfall!");
            }
        };
        wh.CrisisOrderClicked += ApplyCrisisOrderWithFeedback;
        wh.HeraldChoiceClicked += choice =>
        {
            var ev = new SiegeStepEvents();
            if (sim.Works != null && sim.Works.ApplyHeraldChoice(choice, sim, ev))
                foreach (var t in ev.Toasts) hud.Toast(t);
        };
        wh.DraftPickClicked += idx =>
        {
            var ev = new SiegeStepEvents();
            if (sim.Works != null && sim.Works.ApplyDraftPick(idx, ev))
                foreach (var t in ev.Toasts) hud.Toast(t);
        };
        wh.DraftLockClicked += idx => sim.Works?.ToggleLockOffer(idx);
        wh.DraftRerollClicked += () => sim.Works?.TryRerollDraft();
        wh.DraftSkipClicked += () =>
        {
            var ev = new SiegeStepEvents();
            if (sim.Works != null && sim.Works.ApplyDraftSkip(ev))
                foreach (var t in ev.Toasts) hud.Toast(t);
        };
        wh.BuildSpotUpgradeClicked += (idx, path) =>
        {
            var ev = new SiegeStepEvents();
            if (sim.Works != null && sim.Works.TryUpgradeBuildSpot(idx, path, sim, ev))
            {
                foreach (var t in ev.Toasts) hud.Toast(t);
                audio.PlayPlaceBlock();
            }
        };
        wh.FinishParleyClicked += () =>
        {
            var ev = new SiegeStepEvents();
            if (sim.Works != null && sim.Works.FinishParley(sim, ev))
                foreach (var t in ev.Toasts) hud.Toast(t);
        };
        wh.RestartClicked += () => BuildWorld(seed + 1);
        wh.ToggleModeClicked += ToggleMode;
    }

    private void SelectDoctrine(SiegeDoctrine doc)
    {
        if (mode != SiegeMode.Commander) return;
        sim.Commander.Doctrine = doc;
        audio.PlayParry();
        hud.Toast($"Doktrin: {SiegeCommander.DoctrineTitle(doc)}");
    }

    private void CycleFocusFlank()
    {
        if (mode != SiegeMode.Commander) return;
        sim.Commander.CycleFocusFlank();
        audio.PlayParry();
        hud.Toast(SiegeCommander.FocusLabel(sim.Commander.FocusFlank));
    }

    private void ExecutePrepOrder(CommanderPrepOrder order)
    {
        if (mode != SiegeMode.Commander) return;
        if (sim.Waves.Phase != SiegePhase.Build)
        {
            hud.Toast("Erlasse sind nur vor Wellenbeginn verfügbar.");
            return;
        }
        var ev = new SiegeStepEvents();
        if (!sim.Commander.TryExecutePrepOrder(order, sim, ev))
        {
            bool atCap = (order == CommanderPrepOrder.MusterGarrison && sim.Waves.AliveDefenderCount >= 20)
                      || (order == CommanderPrepOrder.ArmTowerTraps && !sim.Wall.Blocks.Any(b => b.IsTower && b.Tier == 1 && !b.IsDamaged && b.Stability == null));
            double cost = SiegeCommander.PrepOrderCost(order, sim);
            hud.Toast(!atCap && sim.Waves.StoneBudget < cost ? $"Nicht genug Stein ({cost:0} m³)!" : "Erlass derzeit nicht nötig oder Maximum erreicht.");
            return;
        }
        ApplyCommanderStepVisuals(ev);
        audio.PlayPlaceBlock();
        foreach (var t in ev.Toasts) hud.Toast(t);
    }

    private void SetSpeedOrPause(int speedCode)
    {
        if (mode != SiegeMode.Commander) return;
        if (speedCode == 0)
        {
            paused = !paused;
            hud.Toast(paused ? "Gefecht pausiert" : $"Weiter ({simSpeed}×)");
        }
        else
        {
            paused = false;
            simSpeed = Math.Clamp(speedCode, 1, 4);
            hud.Toast($"Spieltempo: {simSpeed}×");
        }
    }

    private void ToggleAutoCamera()
    {
        autoCamera = !autoCamera;
        manualCamHoldTimer = 0.0;
        autoCamTimer = 0.0;
        hud.Toast(autoCamera ? "Auto-Regie-Kamera ein" : "Freie Kamera");
    }

    private void ApplyCommanderStepVisuals(SiegeStepEvents ev)
    {
        if (ev.TerrainChanged)
        {
            terrainDirty = true;
            sceneryDirty = true;
        }
        foreach (var b in ev.PlacedBlocks)
        {
            if (!blockNodes.ContainsKey(b.Id))
                AddWallNode(b);
            terrainDirty = true;
        }
        foreach (var res in ev.CommittedWallImpacts)
            ApplyCommittedWallImpactVisuals(res);
    }

    private void ApplyCommittedWallImpactVisuals(WallImpactResult res)
    {
        foreach (int id in res.RemovedBlockIds) RemoveWallNode(id);
        foreach (var b in res.AddedOrUpdatedBlocks)
        {
            RemoveWallNode(b.Id);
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
        rubble.Spawn(res.Rubble, res.HitPoint);
        SpawnPuffs(SiegeMeshBuilder.ToGodot(res.HitPoint), 14, new Color(0.55f, 0.48f, 0.39f), 9.0f, gravity: false, maxRadius: 2.4f);
        audio.PlayWallImpact();
    }

    private void ToggleSightlines()
    {
        showSightlines = !showSightlines;
        sightlineWallVersion = -1;
        sightlineNode.Visible = showSightlines;
        hud.ShowSightlines = showSightlines;
        hud.Toast(showSightlines ? "Sichtlinie (Visibility2d) ein" : "Sichtlinie aus");
    }

    private void ToggleMode()
    {
        mode = mode switch
        {
            SiegeMode.Citadel => SiegeMode.Toybox,
            SiegeMode.Toybox => SiegeMode.Commander,
            SiegeMode.Commander => SiegeMode.SiegeWorks,
            _ => SiegeMode.Citadel
        };
        simSpeed = 1;
        paused = false;
        worksAutoFlag = false;
        autoCamera = mode.IsGrandLayout();
        BuildWorld(seed);
        hud.Toast(mode switch
        {
            SiegeMode.Toybox => "Modus: Kleine Festung",
            SiegeMode.Commander => "Modus: 960m Großbelagerung Auto",
            SiegeMode.SiegeWorks => "Modus: Schanzwerk (ohne Zeitlimit)",
            _ => "Modus: 512m Zitadelle"
        });
    }

    private void ApplyCrisisOrderWithFeedback(bool chooseOrderA)
    {
        var ev = new SiegeStepEvents();
        if (sim.Works != null && sim.Works.ApplyCrisisOrder(chooseOrderA, sim, ev))
        {
            if (ev.TerrainChanged) terrainDirty = true;
            foreach (var t in ev.Toasts) hud.Toast(t);
            foreach (var cp in ev.CrushImpacts)
            {
                audio.PlayWallCollapse();
                shakeIntensity = Math.Max(shakeIntensity, 2.0);
                SpawnPuffs(SiegeMeshBuilder.ToGodot(cp), 22, new Color(0.95f, 0.72f, 0.34f), 16.0f, gravity: false, maxRadius: 3.2f);
            }
            foreach (var px in ev.PowderExplosions)
            {
                shakeIntensity = Math.Max(shakeIntensity, 1.5);
                audio.PlayWallImpact();
                SpawnPuffs(SiegeMeshBuilder.ToGodot(px.Pos), 24, new Color(1.0f, 0.58f, 0.12f), 15.0f, gravity: false, maxRadius: 3.4f, fire: true);
            }
            audio.PlayParry();
        }
    }

    private void OpenDraft()
    {
        if (mode is SiegeMode.Toybox or SiegeMode.SiegeWorks) return;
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
        simSpeed = 1;
        paused = false;
        manualCamHoldTimer = 0.0;
        autoCamTimer = 0.0;
        cameraDirector.Reset();
        worksVisuals.Clear();
        if (sun != null)
            sun.DirectionalShadowMaxDistance = mode.IsGrandLayout() ? 720f : 420f;
        if (environment != null)
            environment.FogDensity = mode.IsGrandLayout() ? 0.00014f : 0.00022f;

        asyncCoord.Reset();
        contourRunner.CancelAll();
        sim?.CancelBackgroundWork();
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
        foreach (var kv in repairBraces) kv.Value.QueueFree();
        repairBraces.Clear();
        foreach (var df in districtFlags) df.Root.QueueFree();
        districtFlags.Clear();
        districtTowns?.QueueFree();
        districtLandmarks?.QueueFree();
        outerMountains?.QueueFree();
        keepRig?.Root.QueueFree();
        scenery?.Root.QueueFree();
        rubble?.QueueFree();
        unitRenderer?.ClearAll();
        sightlineMesh.ClearSurfaces();
        sightlineWallVersion = -1;
        sightlineNode.Visible = showSightlines;

        sim = new SiegeSimulation(seed, mode, useBackgroundNavigation: shotPath == null && smokePath == null && towerShotPrefix == null && parleyShotPath == null && crisisShotPath == null && assaultShotPath == null);
        if (mode == SiegeMode.SiegeWorks && sim.Works != null && worksAutoFlag)
        {
            sim.AutoDecideAll = true;
            sim.Works.CrisisAutoResolve = true;
        }
        hoverTarget = new Vector3d(0, sim.Terrain.ActiveOuterRadius, sim.Terrain.TierZ(1) + 4.0);
        hoverBlockId = -1;
        var analysis = sim.Terrain.AnalyzeBasins();

        rubble = new SiegeRubble(sim, stoneMat);
        AddChild(rubble);
        if (mode.IsGrandLayout())
            rubble.SetPhysicsProcess(false);

        outerMountains = SiegeEnvironmentBuilder.BuildSurroundingMountains(sim.Terrain, terrainMat);
        AddChild(outerMountains);

        keepRig = SiegeEnvironmentBuilder.BuildCastleKeep(sim.Terrain);
        AddChild(keepRig.Root);

        // Mount 4 cardinal Trebuchets atop the High Keep bastions for full 360-degree coverage
        float trebScale = mode == SiegeMode.Toybox ? 1.5f : mode.IsGrandLayout() ? 2.35f : 2.1f;
        for (int i = 0; i < 4; i++)
        {
            (trebRoots[i], trebArms[i]) = SiegeMeshBuilder.BuildCatapult();
            trebRoots[i].Scale = new Vector3(trebScale, trebScale, trebScale);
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
        hud.TerrainContours = Array.Empty<TerrainContourLine>();
        contourRunner.Request(sim.Terrain.SnapshotHeights());
        contoursDirty = false;
        contourCooldown = 0.0;
        hud.FloodContourLevel = SiegeTerrain.ValleyZ;
        terrainDirty = false;
        sceneryDirty = false;
        SetCameraPreset(1);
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

        if (block.IsRepairPatch)
        {
            var brace = SiegeEnvironmentBuilder.BuildRepairCrossBrace(block);
            wallRoot.AddChild(brace);
            repairBraces[block.Id] = brace;
        }
    }

    private void RemoveWallNode(int id)
    {
        if (blockNodes.TryGetValue(id, out var n)) { n.QueueFree(); blockNodes.Remove(id); }
        if (towerCaps.TryGetValue(id, out var cap)) { cap.QueueFree(); towerCaps.Remove(id); }
        if (repairBraces.TryGetValue(id, out var brace)) { brace.QueueFree(); repairBraces.Remove(id); }
    }

    private void StartWave()
    {
        if (sim.Waves.SandboxMode) sim.Waves.SandboxMode = false;
        if (sim.Waves.Phase == SiegePhase.Build)
        {
            hud.ShowDraft = false;
            var ev = new SiegeStepEvents();
            if (mode == SiegeMode.Commander)
            {
                sim.Commander.StartWaveWithAutoPrep(sim, ev);
                ApplyCommanderStepVisuals(ev);
            }
            else
            {
                sim.Waves.StartNextWave(sim.Terrain, sim.Wall, ev);
            }
            audio.PlayWaveBell();
            foreach (var t in ev.Toasts) hud.Toast(t);
        }
    }

    private void TriggerCounterAttack()
    {
        if (mode != SiegeMode.Citadel) return;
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
        if (mode != SiegeMode.Citadel) return;
        if (sim.Waves.SandboxMode) { sim.Waves.SandboxMode = false; hud.Toast("Wellenmodus aktiv"); }
        else { sim.Waves.ForceBuildPhaseForSandbox(); hud.Toast("Freies Spiel — unbegrenzter Stein & Erde"); }
    }

    private void RefreshSightlineMesh()
    {
        if (!showSightlines)
        {
            sightlineNode.Visible = false;
            return;
        }
        if (sightlineWallVersion == sim.Visibility.WallVersion)
        {
            sightlineNode.Visible = true;
            return;
        }

        Vector2d eye = mode == SiegeMode.Toybox ? new Vector2d(8.0, 8.0) : new Vector2d(14.0, 14.0);
        // Prefer an active tower/Keep vantage near the breached outer flank so open sightlines fan outward clearly
        var breached = sim.Wall.BreachSites.FirstOrDefault();
        if (breached != default)
        {
            var dir = breached.Pos.xy;
            if (dir.Length > 1.0)
            {
                dir.Normalize();
                eye = dir * (sim.Terrain.ActiveOuterRadius - 9.0);
            }
        }

        var poly = sim.Visibility.ComputeVisibilityPolygon(eye);
        sightlineMesh.ClearSurfaces();
        if (poly != null && poly.VertexCount >= 3)
        {
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            Vector3 c = SiegeMeshBuilder.ToGodot(eye, sim.Terrain.SampleHeight(eye.x, eye.y) + 1.15);
            int n = poly.VertexCount;
            for (int i = 0; i < n; i++)
            {
                var p0 = poly[i];
                var p1 = poly[(i + 1) % n];
                Vector3 v0 = SiegeMeshBuilder.ToGodot(p0, sim.Terrain.SampleHeight(p0.x, p0.y) + 1.15);
                Vector3 v1 = SiegeMeshBuilder.ToGodot(p1, sim.Terrain.SampleHeight(p1.x, p1.y) + 1.15);
                st.AddVertex(c);
                st.AddVertex(v0);
                st.AddVertex(v1);
            }
            st.Commit(sightlineMesh);
        }

        sightlineWallVersion = sim.Visibility.WallVersion;
        sightlineNode.Visible = true;
    }

    private void SyncHud(int? basins = null)
    {
        hud.Sim = sim;
        hud.Cam = cam;
        hud.Seed = sim.Seed;
        hud.ShowSightlines = showSightlines;
        hud.SimSpeed = mode == SiegeMode.SiegeWorks ? cameraDirector.SpeedMultiplier : simSpeed;
        hud.IsPaused = paused;
        hud.AutoCamera = autoCamera;
        hud.IsSlowMo = mode == SiegeMode.SiegeWorks && cameraDirector.IsSlowMoActive;
        if (mode == SiegeMode.SiegeWorks)
            worksVisuals.Sync(sim, keepRig);
        hud.HoverTowerId = hoverBlockId;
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
        hud.ComputingCut = asyncCoord.HasPendingRetryOrLandingCuts;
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

    private void FireShotFrom(Vector3d origin, Vector3d target, bool hitsWall, bool isEnemy, double radius = SiegeSimulation.DefaultCraterRadius, bool isDirectKeepShot = false)
    {
        var plan = sim.PlanShotFrom(origin, target, hitsWall && !isDirectKeepShot, isEnemy, radius, isDirectKeepShot);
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
        if (plan.HitsWall && shotPath == null && smokePath == null)
            shot.PrecomputedCut = asyncCoord.BeginShotCut(sim.Wall, sim.Terrain, plan.Target, plan.CraterRadius, plan.Seed, !plan.IsEnemy);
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
        if (mode.IsGrandLayout())
        {
            switch (idx)
            {
                case 1: camTarget = new Vector3(0.0f, 18.0f, 0.0f); camYaw = 0.72; camPitch = 0.66; camDist = 340.0; break;
                case 2: camTarget = new Vector3(0.0f, 10.0f, -185.0f); camYaw = 0.42; camPitch = 0.52; camDist = 185.0; break;
                case 3: camTarget = new Vector3(185.0f, 10.0f, 0.0f); camYaw = 1.95; camPitch = 0.52; camDist = 185.0; break;
                case 4: camTarget = new Vector3(0.0f, 10.0f, 185.0f); camYaw = 3.45; camPitch = 0.52; camDist = 185.0; break;
                case 5: camTarget = new Vector3(-185.0f, 10.0f, 0.0f); camYaw = 4.95; camPitch = 0.52; camDist = 185.0; break;
            }
            autoCamGoalTarget = camTarget;
            autoCamGoalYaw = camYaw;
            autoCamGoalPitch = camPitch;
            autoCamGoalDist = camDist;
            return;
        }

        if (mode == SiegeMode.Toybox)
        {
            switch (idx)
            {
                case 1: camTarget = new Vector3(0.0f, 10.0f, 0.0f); camYaw = 0.72; camPitch = 0.64; camDist = 112.0; break;
                case 2: camTarget = new Vector3(0.0f, 7.0f, -44.0f); camYaw = 0.45; camPitch = 0.50; camDist = 72.0; break;
                case 3: camTarget = new Vector3(44.0f, 7.0f, 0.0f); camYaw = 1.95; camPitch = 0.50; camDist = 72.0; break;
                case 4: camTarget = new Vector3(0.0f, 7.0f, 44.0f); camYaw = 3.45; camPitch = 0.50; camDist = 72.0; break;
                case 5: camTarget = new Vector3(-44.0f, 7.0f, 0.0f); camYaw = 4.95; camPitch = 0.50; camDist = 72.0; break;
            }
            return;
        }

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

    private void SpawnSpillwaySpray(Vector3d pos, Vector2d surgeDir)
    {
        var dir = surgeDir.Length > 0.01 ? surgeDir.Normalized : new Vector2d(0, 1);
        var basePos = SiegeMeshBuilder.ToGodot(pos);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.72f, 0.94f, 1.0f, 0.76f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.35f
        };
        for (int i = 0; i < 18; i++)
        {
            float r = 0.9f + (float)rng.NextDouble() * 1.6f;
            var m = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 6, Rings = 4 },
                MaterialOverride = mat,
                Position = basePos + new Vector3(((float)rng.NextDouble() - 0.5f) * 3.5f, 1.0f + (float)rng.NextDouble() * 2.5f, ((float)rng.NextDouble() - 0.5f) * 3.5f)
            };
            AddChild(m);
            float spd = 12.0f + (float)rng.NextDouble() * 14.0f;
            var vDir = new Vector3((float)dir.x, 0.32f + (float)rng.NextDouble() * 0.25f, -(float)dir.y).Normalized();
            var jitter = new Vector3(((float)rng.NextDouble() - 0.5f) * 5.0f, 0f, ((float)rng.NextDouble() - 0.5f) * 5.0f);
            puffs.Add(new Puff { Node = m, Vel = vDir * spd + jitter, Life = 0.8 + rng.NextDouble() * 0.6, Gravity = true, StartScale = 1.0f });
        }
        audio.PlayDamBreach();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (shotPath != null || parleyShotPath != null || crisisShotPath != null || assaultShotPath != null) return;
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
            double maxZoom = mode.IsGrandLayout() ? 760.0 : 420.0;
            double zoomStep = mode.IsGrandLayout() ? 22.0 : 13.0;
            if (mb2.ButtonIndex == MouseButton.Right)
            {
                orbiting = mb2.Pressed;
                if (mb2.Pressed && mode.IsGrandLayout()) { manualCamHoldTimer = 8.0; cameraDirector.HoldManualControl(8.0); }
            }
            if (mb2.ButtonIndex == MouseButton.WheelUp && mb2.Pressed)
            {
                camDist = Math.Max(42.0, camDist - zoomStep);
                if (mode.IsGrandLayout()) { manualCamHoldTimer = 8.0; cameraDirector.HoldManualControl(8.0); }
            }
            if (mb2.ButtonIndex == MouseButton.WheelDown && mb2.Pressed)
            {
                camDist = Math.Min(maxZoom, camDist + zoomStep);
                if (mode.IsGrandLayout()) { manualCamHoldTimer = 8.0; cameraDirector.HoldManualControl(8.0); }
            }
            if (mb2.ButtonIndex == MouseButton.Left)
            {
                if (mb2.Pressed)
                {
                    if (hud.TryClick(mb2.Position)) return;
                    if (mode.IsGrandLayout()) return; // Commander and SiegeWorks use HUD decrees/modals, never frantic ground clicks
                    if (sim.Waves.Phase == SiegePhase.Victory || sim.Waves.Phase == SiegePhase.Defeat) return;
                    UpdateHover(mb2.Position);
                    if (hud.ActiveTool == SiegeTool.Catapult) FirePlayerVolley(hoverTarget, hoverHitsWall);
                    else if (hud.ActiveTool == SiegeTool.Dig) { digging = true; ApplyDigTool(); }
                    else if (hud.ActiveTool == SiegeTool.Block)
                    {
                        bool forceBasalt = mode == SiegeMode.Toybox && Input.IsPhysicalKeyPressed(Key.Shift);
                        double cost = mode == SiegeMode.Toybox
                            ? (forceBasalt ? SiegeSimulation.ToyboxBasaltCost : SiegeSimulation.ToyboxTimberCost)
                            : sim.Waves.Progression.BlockStoneCost;
                        if (!sim.TrySpendStone(cost)) { hud.Toast($"Nicht genug Stein ({cost:0} m³)!"); return; }
                        AddWallNode(sim.PlaceBlock(hoverTarget + new Vector3d(0, 0, 3.6), forceBasalt));
                        terrainDirty = true; audio.PlayPlaceBlock();
                        if (mode == SiegeMode.Toybox)
                            hud.Toast(forceBasalt ? "Basalt-Strebepfeiler gesetzt" : "Holz-Strebepfeiler gesetzt");
                    }
                    else if (hud.ActiveTool == SiegeTool.Staff && mode != SiegeMode.Toybox)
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
            if (orbiting)
            {
                camYaw -= mm.Relative.X * 0.0065;
                camPitch = Math.Clamp(camPitch + mm.Relative.Y * 0.0055, 0.22, 1.38);
                if (mode.IsGrandLayout()) { manualCamHoldTimer = 8.0; cameraDirector.HoldManualControl(8.0); }
            }
            if (!mode.IsGrandLayout())
                UpdateHover(mm.Position);
        }
        else if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (mode == SiegeMode.SiegeWorks && sim.Works != null)
            {
                if (sim.Works.Phase == SiegeWorksPhase.Crisis)
                {
                    if (key.PhysicalKeycode == Key.Key1) { ApplyCrisisOrderWithFeedback(true); return; }
                    if (key.PhysicalKeycode == Key.Key2) { ApplyCrisisOrderWithFeedback(false); return; }
                    if (key.PhysicalKeycode == Key.Escape) { hud.ShowHelp = true; return; }
                    return;
                }
                switch (key.PhysicalKeycode)
                {
                    case Key.Key1: cameraDirector.SpeedMultiplier = 1; simSpeed = 1; return;
                    case Key.Key2: cameraDirector.SpeedMultiplier = 2; simSpeed = 2; return;
                    case Key.Key4: cameraDirector.SpeedMultiplier = 4; simSpeed = 4; return;
                    case Key.C:
                        cameraDirector.Enabled = !cameraDirector.Enabled;
                        autoCamera = cameraDirector.Enabled;
                        hud.Toast(cameraDirector.Enabled ? "Auto-Kamera: EIN" : "Auto-Kamera: AUS");
                        return;
                    case Key.V: ToggleSightlines(); return;
                    case Key.M: ToggleMode(); return;
                    case Key.N:
                        if (sim.Works.Phase is SiegeWorksPhase.Victory or SiegeWorksPhase.Defeat) BuildWorld(seed + 1);
                        else hud.ShowConfirmNew = true;
                        return;
                    case Key.Escape: hud.ShowHelp = true; return;
                    case Key.F1: SetCameraPreset(1); manualCamHoldTimer = 10.0; cameraDirector.HoldManualControl(10.0); return;
                    case Key.F2: SetCameraPreset(2); manualCamHoldTimer = 10.0; cameraDirector.HoldManualControl(10.0); return;
                    case Key.F3: SetCameraPreset(3); manualCamHoldTimer = 10.0; cameraDirector.HoldManualControl(10.0); return;
                    case Key.F4: SetCameraPreset(4); manualCamHoldTimer = 10.0; cameraDirector.HoldManualControl(10.0); return;
                    case Key.F5: SetCameraPreset(5); manualCamHoldTimer = 10.0; cameraDirector.HoldManualControl(10.0); return;
                    case Key.F6:
                        var level = (PictureLevel)(((int)Picture.Level + 1) % Enum.GetValues<PictureLevel>().Length);
                        ApplyPicture(level);
                        hud.Toast($"Bild: {Picture.Name(level)}");
                        return;
                    case Key.F11:
                        var m = DisplayServer.WindowGetMode();
                        DisplayServer.WindowSetMode(m == DisplayServer.WindowMode.Fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                        return;
                    default:
                        return;
                }
            }
            if (mode == SiegeMode.Commander)
            {
                switch (key.PhysicalKeycode)
                {
                    case Key.Key1: SelectDoctrine(SiegeDoctrine.Balanced); return;
                    case Key.Key2: SelectDoctrine(SiegeDoctrine.BastionTraps); return;
                    case Key.Key3: SelectDoctrine(SiegeDoctrine.FloodAttrition); return;
                    case Key.Key4: SelectDoctrine(SiegeDoctrine.SortieCommand); return;
                    case Key.Tab: CycleFocusFlank(); return;
                    case Key.Q when sim.Waves.Phase == SiegePhase.Build: ExecutePrepOrder(CommanderPrepOrder.FortifyBreaches); return;
                    case Key.E when sim.Waves.Phase == SiegePhase.Build: ExecutePrepOrder(CommanderPrepOrder.MusterGarrison); return;
                    case Key.T when sim.Waves.Phase == SiegePhase.Build: ExecutePrepOrder(CommanderPrepOrder.ArmTowerTraps); return;
                    case Key.P: SetSpeedOrPause(0); return;
                    case Key.C: ToggleAutoCamera(); return;
                    case Key.Bracketleft:
                    case Key.Minus:
                        SetSpeedOrPause(simSpeed >= 4 ? 2 : 1);
                        return;
                    case Key.Bracketright:
                    case Key.Equal:
                        SetSpeedOrPause(simSpeed <= 1 ? 2 : 4);
                        return;
                    case Key.Space:
                        if (sim.Waves.Phase == SiegePhase.Build && !sim.Waves.SandboxMode) StartWave();
                        else if (sim.Waves.Phase == SiegePhase.WaveActive) SetSpeedOrPause(0);
                        return;
                }
            }

            switch (key.PhysicalKeycode)
            {
                case Key.Key1: hud.ActiveTool = SiegeTool.Catapult; break;
                case Key.Key2: hud.ActiveTool = SiegeTool.Dig; break;
                case Key.Key3: hud.ActiveTool = SiegeTool.Block; break;
                case Key.Key4:
                    if (mode == SiegeMode.Citadel) hud.ActiveTool = SiegeTool.Staff;
                    break;
                case Key.Key5:
                    if (mode == SiegeMode.Citadel) TriggerCounterAttack();
                    break;
                case Key.U:
                    if (mode != SiegeMode.Toybox) OpenDraft();
                    break;
                case Key.V: ToggleSightlines(); break;
                case Key.M: ToggleMode(); break;
                case Key.B:
                    if (mode != SiegeMode.Commander) TriggerDamBreach();
                    break;
                case Key.G:
                    if (mode != SiegeMode.Commander) TriggerMiddleDamBreach();
                    break;
                case Key.F:
                    if (mode == SiegeMode.Citadel) ToggleSandbox();
                    break;
                case Key.N:
                    if (sim.Waves.Phase == SiegePhase.Victory || sim.Waves.Phase == SiegePhase.Defeat)
                        BuildWorld(seed + 1);
                    else
                        hud.ShowConfirmNew = true;
                    break;
                case Key.R: BuildWorld(seed); break;
                case Key.H: hud.ShowStats = !hud.ShowStats; break;
                case Key.F1: SetCameraPreset(1); manualCamHoldTimer = 10.0; break;
                case Key.F2: SetCameraPreset(2); manualCamHoldTimer = 10.0; break;
                case Key.F3: SetCameraPreset(3); manualCamHoldTimer = 10.0; break;
                case Key.F4: SetCameraPreset(4); manualCamHoldTimer = 10.0; break;
                case Key.F5: SetCameraPreset(5); manualCamHoldTimer = 10.0; break;
                case Key.F6:
                    var level = (PictureLevel)(((int)Picture.Level + 1) % Enum.GetValues<PictureLevel>().Length);
                    ApplyPicture(level);
                    hud.Toast($"Bild: {Picture.Name(level)}");
                    break;
                case Key.Space:
                    if (sim.Waves.Phase == SiegePhase.Build && !sim.Waves.SandboxMode) StartWave();
                    else if (mode != SiegeMode.Commander) FirePlayerVolley(hoverTarget, hoverHitsWall);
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
        else
        {
            sim.Terrain.Dig(hoverTarget.xy, r, d, out double clearedRubble);
            if (clearedRubble > 0.5)
            {
                double gain = clearedRubble * 0.35;
                sim.Waves.StoneBudget += gain;
                sim.Waves.RecordRubbleSalvage(gain);
                hud.Toast($"Trümmer geräumt: +{gain:0.0} m³ Stein");
            }
        }
        sim.RebuildNavigation(rebuildVisibility: false);
        terrainDirty = true; sceneryDirty = true;
        audio.PlayDig();
    }

    private void UpdateHover(Vector2 mousePos)
    {
        double halfExt = sim.Terrain.WorldHalfExtent;
        double maxRay = mode.IsGrandLayout() ? 1650.0 : 900.0;
        Vector3 origin = cam.ProjectRayOrigin(mousePos);
        Vector3 dir = cam.ProjectRayNormal(mousePos);
        var cOrigin = SiegeMeshBuilder.ToCore(origin);
        var cDir = new Vector3d(dir.X, -dir.Z, dir.Y);
        if (hud.ActiveTool != SiegeTool.Dig && sim.Wall.Raycast(cOrigin, cDir, maxRay) is { } wallHit)
        {
            hoverTarget = wallHit.Point;
            hoverHitsWall = true;
            hoverBlockId = wallHit.BlockId;
            return;
        }
        double lo = 1.0, hi = maxRay;
        for (double t = 4.0; t < maxRay; t += 4.5)
        {
            var p = cOrigin + cDir * t;
            if (Math.Abs(p.x) > halfExt || Math.Abs(p.y) > halfExt) continue;
            if (p.z <= sim.Terrain.SampleHeight(p.x, p.y)) { hi = t; lo = Math.Max(1.0, t - 4.5); break; }
        }
        for (int i = 0; i < 8; i++)
        {
            double mid = 0.5 * (lo + hi);
            var p = cOrigin + cDir * mid;
            if (p.z <= sim.Terrain.SampleHeight(p.x, p.y)) hi = mid; else lo = mid;
        }
        var gHit = cOrigin + cDir * hi;
        gHit.x = Math.Clamp(gHit.x, -halfExt + 4.0, halfExt - 4.0);
        gHit.y = Math.Clamp(gHit.y, -halfExt + 4.0, halfExt - 4.0);
        gHit.z = sim.Terrain.SampleHeight(gHit.x, gHit.y);
        hoverTarget = gHit;
        hoverHitsWall = false;
        hoverBlockId = -1;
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
        var swTotal = System.Diagnostics.Stopwatch.StartNew();
        var ev = new SiegeStepEvents();
        var swRec = System.Diagnostics.Stopwatch.StartNew();
        sim.RecordImpact(res, ev);
        swRec.Stop();
        if (mode == SiegeMode.SiegeWorks)
        {
            if (res.CollapsedCount > 0)
            {
                cameraDirector.EnqueueEvent(SiegeCameraEventKind.TowerCollapse, res.HitPoint, dist: 195.0);
                cameraDirector.TriggerSlowMo(1.5);
            }
            else if (res.BreachedVolume >= 25.0)
            {
                cameraDirector.EnqueueEvent(SiegeCameraEventKind.Breach, res.HitPoint, dist: 205.0);
                cameraDirector.TriggerSlowMo(1.5);
            }
        }
        var swNodes = System.Diagnostics.Stopwatch.StartNew();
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
        swNodes.Stop();

        var swRubble = System.Diagnostics.Stopwatch.StartNew();
        rubble.Spawn(res.Rubble, res.HitPoint);
        swRubble.Stop();
        shakeIntensity = Math.Max(shakeIntensity, res.CollapsedCount > 0 ? 1.8 : 0.9);
        audio.PlayWallImpact();
        if (res.CollapsedCount > 0) { audio.PlayWallCollapse(); hud.Toast($"Einsturz! {res.CollapsedCount} Mauerblock{(res.CollapsedCount > 1 ? "e" : "")} gefallen"); }
        foreach (var cp in ev.CrushImpacts)
            SpawnPuffs(SiegeMeshBuilder.ToGodot(cp), 20, new Color(1.0f, 0.72f, 0.22f), 14.0f, gravity: false, maxRadius: 3.0f);
        foreach (var sp in ev.SpillwaySurges)
            SpawnSpillwaySpray(sp.Pos, sp.Dir);
        foreach (var t in ev.Toasts) hud.Toast(t);
        SpawnPuffs(SiegeMeshBuilder.ToGodot(res.HitPoint), 16, new Color(0.55f, 0.48f, 0.39f), 10.0f, gravity: false, maxRadius: 2.8f);
        swTotal.Stop();

        if (benchHits)
        {
            committedThisFrame = true;
            lastFinalizeRecordMs = swRec.Elapsed.TotalMilliseconds;
            lastFinalizeNodesMs = swNodes.Elapsed.TotalMilliseconds;
            lastFinalizeRubbleMs = swRubble.Elapsed.TotalMilliseconds;
            lastFinalizeTotalMs = swTotal.Elapsed.TotalMilliseconds;
            lastFinalizeStepDetail = $"rec={lastFinalizeRecordMs:F1}ms(visLast={sim.Visibility.LastRebuildMs:F1}) nodes={lastFinalizeNodesMs:F1}ms rub={lastFinalizeRubbleMs:F1}ms bool={res.ElapsedMs:F0}ms";
            if (activeBench != null && activeBench.Landed && !activeBench.Committed)
            {
                activeBench.Committed = true;
                activeBench.HoleDelayMs = (System.Diagnostics.Stopwatch.GetTimestamp() - activeBench.LandedTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                activeBench.CommitDetail = lastFinalizeStepDetail;
            }
        }
    }

    private void StepDemoScript()
    {
        if (!demo || smokePath != null || mode == SiegeMode.SiegeWorks) return;
        if (mode == SiegeMode.Commander)
        {
            if (steps == 50 && shotPath != null)
            {
                double r = sim.Terrain.ActiveOuterRadius;
                FinalizeWallImpact(sim.Wall.ApplyImpact(new Vector3d(0, r, sim.Terrain.TierZ(1) + 4.0), 6.2, 71, sim.Terrain, isPlayerShot: false));
                double ang = 0.5 * (Math.PI * 2.0 / 12.0);
                var radial = new Vector2d(Math.Cos(ang), Math.Sin(ang));
                FinalizeWallImpact(sim.Wall.ApplyImpact(new Vector3d(radial.x * (r + 5.2), radial.y * (r + 5.2), sim.Terrain.TierZ(1) + 2.5), 5.4, 72, sim.Terrain, isPlayerShot: true));
            }
            if (steps == 110 && !sim.NwDamBreached)
                TriggerDamBreach();
            if (steps == 165)
            {
                showSightlines = true;
                sightlineWallVersion = -1;
                hud.ShowSightlines = true;
            }
            return;
        }
        if (mode == SiegeMode.Toybox)
        {
            double ang = 0.5 * (Math.PI * 2.0 / 6.0);
            var radial = new Vector2d(Math.Cos(ang), Math.Sin(ang));
            var notchSpot = new Vector3d(radial.x * (SiegeTerrain.ToyboxOuterRadius + 5.2), radial.y * (SiegeTerrain.ToyboxOuterRadius + 5.2), SiegeTerrain.Tier1Z + 2.5);
            if (steps == 40)
            {
                // Single player trebuchet hit notches the East watchtower so live tipping arrow shows at step 60
                if (shotPath != null) FinalizeWallImpact(sim.Wall.ApplyImpact(notchSpot, 5.2, 41, sim.Terrain, isPlayerShot: true));
                else asyncCoord.EnqueueImmediateCut(notchSpot, 5.2, 41, true);
            }
            if (steps == 110)
            {
                TriggerDamBreach();
                FireShotFrom(new Vector3d(24, 82, 12), new Vector3d(0, SiegeTerrain.ToyboxOuterRadius, SiegeTerrain.Tier1Z + 4.0), true, true, 6.2);
            }
            if (steps == 155)
            {
                AddWallNode(sim.PlaceBlock(new Vector3d(0, SiegeTerrain.ToyboxOuterRadius, SiegeTerrain.Tier1Z + 3.6)));
                showSightlines = true;
                sightlineWallVersion = -1;
                hud.ShowSightlines = true;
            }
            if (steps == 180)
            {
                var finishSpot = new Vector3d(radial.x * (SiegeTerrain.ToyboxOuterRadius + 3.2), radial.y * (SiegeTerrain.ToyboxOuterRadius + 3.2), SiegeTerrain.Tier1Z + 2.2);
                if (shotPath != null) FinalizeWallImpact(sim.Wall.ApplyImpact(finishSpot, 6.0, 42, sim.Terrain, isPlayerShot: true));
                else asyncCoord.EnqueueImmediateCut(finishSpot, 6.0, 42, true);
            }
            return;
        }

        if (steps == 60)
        {
            FireShotFrom(new Vector3d(46, 168, 12), new Vector3d(0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 4.0), true, true, 6.0);
            FireShotFrom(new Vector3d(168, 42, 12), new Vector3d(SiegeTerrain.OuterRadius, 0, SiegeTerrain.Tier1Z + 4.0), true, true, 6.5);
            double ang = 0.5 * (Math.PI * 2.0 / 8.0);
            var radial = new Vector2d(Math.Cos(ang), Math.Sin(ang));
            var notchSpot = new Vector3d(radial.x * (SiegeTerrain.OuterRadius + 5.6), radial.y * (SiegeTerrain.OuterRadius + 5.6), SiegeTerrain.Tier1Z + 2.5);
            if (shotPath != null) FinalizeWallImpact(sim.Wall.ApplyImpact(notchSpot, 5.4, 61, sim.Terrain, isPlayerShot: true));
            else asyncCoord.EnqueueImmediateCut(notchSpot, 5.4, 61, true);
        }
        if (steps == 135)
        {
            TriggerDamBreach();
            TriggerMiddleDamBreach();
        }
        if (steps == 165)
        {
            AddWallNode(sim.PlaceBlock(new Vector3d(0, SiegeTerrain.OuterRadius, SiegeTerrain.Tier1Z + 3.6)));
            showSightlines = true;
            sightlineWallVersion = -1;
            hud.ShowSightlines = true;
        }
        if (steps == 185)
            TriggerCounterAttack();
        if (steps == 215)
        {
            double ang = 0.5 * (Math.PI * 2.0 / 8.0);
            var radial = new Vector2d(Math.Cos(ang), Math.Sin(ang));
            var finishSpot = new Vector3d(radial.x * (SiegeTerrain.OuterRadius + 3.6), radial.y * (SiegeTerrain.OuterRadius + 3.6), SiegeTerrain.Tier1Z + 2.2);
            if (shotPath != null) FinalizeWallImpact(sim.Wall.ApplyImpact(finishSpot, 6.4, 62, sim.Terrain, isPlayerShot: true));
            else asyncCoord.EnqueueImmediateCut(finishSpot, 6.4, 62, true);
            FireShotFrom(sim.NextTrebuchetOrigin(new Vector3d(0, 155, 4)), new Vector3d(0, 152, 4), false, false, 6.0);
            FireShotFrom(sim.NextTrebuchetOrigin(new Vector3d(155, 0, 4)), new Vector3d(152, 0, 4), false, false, 6.0);
        }
    }

    private void PumpQueuedCuts()
    {
        sim.PumpBackgroundWork();
        foreach (var res in asyncCoord.PumpCuts(sim.Wall, sim.Terrain))
            FinalizeWallImpact(res);
    }

    private void StepSim(double dt)
    {
        steps++; animClock += dt;
        StepDemoScript();
        if (mode != SiegeMode.SiegeWorks)
            sim.StepWater(dt);
        PumpQueuedCuts();

        var prevPhase = sim.Waves.Phase;
        var battleEv = mode == SiegeMode.SiegeWorks
            ? sim.StepSiegeWorks(dt)
            : sim.StepBattle(dt);
        if (battleEv.TerrainChanged)
            terrainDirty = true;
        if (mode == SiegeMode.SiegeWorks && battleEv.CrushImpacts.Count > 0)
            cameraDirector.EnqueueEvent(SiegeCameraEventKind.TrapKill, battleEv.CrushImpacts[0], dist: 195.0);
        ApplyCommanderStepVisuals(battleEv);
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
        foreach (var sp in battleEv.SpillwaySurges) { SpawnSpillwaySpray(sp.Pos, sp.Dir); }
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
            FireShotFrom(es.Origin, es.Target, !es.IsDirectKeepShot, true, es.Radius, es.IsDirectKeepShot);
        }
        foreach (var ab in battleEv.AutoTrebuchetShots)
        {
            FireShotFrom(ab.Origin, ab.Target, false, false, ab.Radius);
        }
        foreach (var cs in battleEv.CommanderShots)
        {
            if (demo && shotPath != null) continue;
            FireShotFrom(cs.Origin, cs.Target, cs.HitsWall, isEnemy: false, cs.Radius);
        }
        foreach (var rh in battleEv.RamHits)
        {
            audio.PlayRamSlam();
            if (rh.IsSweptTunnel)
            {
                if (shotPath != null) FinalizeWallImpact(sim.Wall.ApplySweptImpact(rh.SweepStart, rh.SweepEnd, rh.HalfWidth, rh.HalfHeight, steps * 17, sim.Terrain, isPlayerShot: false));
                else asyncCoord.EnqueueImmediateSweptCut(rh.SweepStart, rh.SweepEnd, rh.HalfWidth, rh.HalfHeight, steps * 17, false);
            }
            else
            {
                if (shotPath != null) FinalizeWallImpact(sim.Wall.ApplyImpact(rh.Target, rh.Radius, steps * 17, sim.Terrain, isPlayerShot: false));
                else asyncCoord.EnqueueImmediateCut(rh.Target, rh.Radius, steps * 17, false);
            }
        }

        // Return calmly to 1x unpaused when a wave ends, and auto-open Council draft if available
        if (prevPhase == SiegePhase.WaveActive && sim.Waves.Phase != SiegePhase.WaveActive)
        {
            simSpeed = 1;
            cameraDirector.SpeedMultiplier = 1;
            paused = false;
        }
        if (!hud.Quiet && mode is not (SiegeMode.Toybox or SiegeMode.SiegeWorks) && prevPhase == SiegePhase.WaveActive && sim.Waves.Phase == SiegePhase.Build && sim.Waves.Progression.PendingDrafts > 0)
            hud.ShowDraft = true;

        if (rubble.TerrainDirty) { rubble.TerrainDirty = false; terrainDirty = true; }

        bool hasFoundry = sim.Waves.HasDistrictPerk(DistrictPerk.Foundry);
        bool hasBeacon = sim.Waves.HasDistrictPerk(DistrictPerk.WatchBeacon);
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
                if (s.Plan.IsDirectKeepShot)
                {
                    var kev = new SiegeStepEvents();
                    sim.Waves.ApplyDirectKeepDamage(sim.Mode.IsGrandLayout() ? 2.8 : 4.5, kev);
                    foreach (var t in kev.Toasts) hud.Toast(t);
                    SpawnPuffs(SiegeMeshBuilder.ToGodot(s.Plan.Target), 18, new Color(1.0f, 0.45f, 0.14f), 11.0f, gravity: false, maxRadius: 2.8f);
                    audio.PlayWallImpact();
                    shakeIntensity = Math.Max(shakeIntensity, 1.2);
                }
                else if (s.Plan.HitsWall)
                {
                    if (benchHits && activeBench != null && s.Plan.Id == benchCurrentShotId && !activeBench.Landed)
                    {
                        activeBench.Landed = true;
                        activeBench.LandedTick = System.Diagnostics.Stopwatch.GetTimestamp();
                    }
                    bool isPlayerShot = !s.Plan.IsEnemy;
                    if (shotPath != null) FinalizeWallImpact(sim.Wall.ApplyImpact(s.Plan.Target, s.Plan.CraterRadius, s.Plan.Seed, sim.Terrain, isPlayerShot));
                    else if (s.PrecomputedCut != null)
                    {
                        if (asyncCoord.CompleteOrQueueLandingCut(s.PrecomputedCut, sim.Wall) is { } committed)
                            FinalizeWallImpact(committed);
                    }
                    else asyncCoord.EnqueueImmediateCut(s.Plan.Target, s.Plan.CraterRadius, s.Plan.Seed, isPlayerShot);
                }
                else
                {
                    sim.ImpactTerrain(s.Plan.Target, 9.0, 4.0);
                    terrainDirty = true; sceneryDirty = true;
                    if (!s.Plan.IsEnemy)
                    {
                        double splashR = sim.Waves.Progression.TrebuchetSplashRadius(hasFoundry, hasBeacon);
                        double splashDmg = 260.0 * sim.Waves.Progression.TrebuchetDamageMultiplier(hasFoundry, hasBeacon) * (sim.Works?.TrebuchetDamageBonus() ?? 1.0);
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

    private void UpdateAutoDirectorCamera(double delta)
    {
        if (mode == SiegeMode.SiegeWorks)
        {
            if (shotPath != null || towerShotPrefix != null || benchHits)
                return;
            cameraDirector.Enabled = autoCamera;
            cameraDirector.UpdateCamera(delta, sim, ref camTarget, ref camYaw, ref camPitch, ref camDist);
            return;
        }
        if (mode != SiegeMode.Commander || !autoCamera || manualCamHoldTimer > 0.0 || shotPath != null || towerShotPrefix != null || benchHits)
            return;

        autoCamTimer -= delta;
        if (sim.Waves.Phase == SiegePhase.Build)
        {
            autoCamGoalTarget = new Vector3(0.0f, 18.0f, 0.0f);
            autoCamGoalPitch = 0.65;
            autoCamGoalDist = 335.0;
            autoCamGoalYaw += 0.045 * delta;
        }
        else if (autoCamTimer <= 0.0 || sim.Waves.CitadelUnderThreat)
        {
            autoCamTimer = sim.Waves.CitadelUnderThreat ? 1.8 : 4.6;
            if (sim.Waves.CitadelUnderThreat)
            {
                autoCamGoalTarget = new Vector3(0.0f, 22.0f, 0.0f);
                autoCamGoalPitch = 0.62;
                autoCamGoalDist = 145.0;
            }
            else if (sim.Waves.ActiveBoss is { Alive: true } boss)
            {
                var bp = SiegeMeshBuilder.ToGodot(boss.Pos) * 0.72f;
                autoCamGoalTarget = new Vector3(bp.X, Math.Max(10f, bp.Y + 6f), bp.Z);
                autoCamGoalYaw = Math.Atan2(bp.X, bp.Z) + 0.42;
                autoCamGoalPitch = 0.56;
                autoCamGoalDist = 215.0;
            }
            else
            {
                // Frame the heaviest active flank engagement smoothly
                FlankDir bestFlank = sim.Commander.FocusFlank ?? FlankDir.North;
                double bestScore = -1.0;
                Vector3d bestCentroid = new(0, sim.Terrain.ActiveOuterRadius, sim.Terrain.TierZ(1));
                foreach (FlankDir f in Enum.GetValues<FlankDir>())
                {
                    double wSum = 0, sx = 0, sy = 0, sz = 0;
                    foreach (var e in sim.Waves.Enemies)
                    {
                        if (!e.Alive || e.Flank != f) continue;
                        double w = e.Kind is EnemyKind.SiegeTower or EnemyKind.BatteringRam or EnemyKind.Breaker ? 2.5 : 1.0;
                        if (sim.Commander.FocusFlank == f) w *= 1.35;
                        sx += e.Pos.x * w; sy += e.Pos.y * w; sz += e.Pos.z * w;
                        wSum += w;
                    }
                    if (wSum > bestScore)
                    {
                        bestScore = wSum;
                        bestFlank = f;
                        if (wSum > 0) bestCentroid = new Vector3d(sx / wSum, sy / wSum, sz / wSum);
                    }
                }
                if (bestScore > 0.0)
                {
                    var gp = SiegeMeshBuilder.ToGodot(bestCentroid) * 0.68f;
                    autoCamGoalTarget = new Vector3(gp.X, Math.Max(12f, gp.Y + 6f), gp.Z);
                    autoCamGoalYaw = bestFlank switch
                    {
                        FlankDir.North => 0.45,
                        FlankDir.East => 1.95,
                        FlankDir.South => 3.45,
                        _ => 4.95
                    };
                    autoCamGoalPitch = 0.58;
                    autoCamGoalDist = 245.0;
                }
                else
                {
                    autoCamGoalTarget = new Vector3(0.0f, 18.0f, 0.0f);
                    autoCamGoalPitch = 0.65;
                    autoCamGoalDist = 330.0;
                }
            }
        }

        float blend = (float)(1.0 - Math.Exp(-delta * 1.35));
        camTarget = camTarget.Lerp(autoCamGoalTarget, blend);
        double yawDiff = Math.IEEERemainder(autoCamGoalYaw - camYaw, Math.PI * 2.0);
        camYaw += yawDiff * blend;
        camPitch += (autoCamGoalPitch - camPitch) * blend;
        camDist += (autoCamGoalDist - camDist) * blend;
    }

    public override void _Process(double delta)
    {
        if (contourRunner.TryTakeCompleted(out var readyContours))
            hud.TerrainContours = readyContours;

        long procStartTick = 0;
        double wallFrameMs = 0.0;
        if (benchHits)
        {
            procStartTick = System.Diagnostics.Stopwatch.GetTimestamp();
            wallFrameMs = benchLastFrameTick != 0
                ? (procStartTick - benchLastFrameTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency
                : delta * 1000.0;
            benchLastFrameTick = procStartTick;
            committedThisFrame = false;

            // Fire hit 1 immediately on the very first frame, then each subsequent hit after commit + 0.55 s window
            if (activeBench == null && benchShotIndex < benchTargets.Length)
            {
                var target = benchTargets[benchShotIndex];
                activeBench = new BenchHitRecord { Index = benchShotIndex + 1 };
                benchRecords.Add(activeBench);
                FireShotFrom(sim.NextTrebuchetOrigin(target), target, true, false);
                benchCurrentShotId = shots[^1].Plan.Id;
                benchShotIndex++;
            }
            // Continuously move/orbit the camera while shots fly and land
            camYaw += 0.55 * delta;
            camTarget = new Vector3((float)Math.Sin(animClock * 0.7) * 18f, 14f, (float)Math.Cos(animClock * 0.5) * 18f);
        }

        if (!hud.ShowHelp && !hud.ShowDraft && !hud.ShowConfirmNew && shotPath == null && parleyShotPath == null && crisisShotPath == null && assaultShotPath == null)
        {
            manualCamHoldTimer = Math.Max(0.0, manualCamHoldTimer - delta);
            double panSpeed = (65.0 + camDist * 0.45) * delta;
            Vector3 fwd = new((float)-Math.Sin(camYaw), 0, (float)-Math.Cos(camYaw));
            Vector3 right = new((float)Math.Cos(camYaw), 0, (float)-Math.Sin(camYaw));
            bool manualInput = false;
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) { camTarget += fwd * (float)panSpeed; manualInput = true; }
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) { camTarget -= fwd * (float)panSpeed; manualInput = true; }
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) { camTarget += right * (float)panSpeed; manualInput = true; }
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) { camTarget -= right * (float)panSpeed; manualInput = true; }
            bool allowQE = mode != SiegeMode.Commander || sim.Waves.Phase != SiegePhase.Build;
            if (allowQE && Input.IsPhysicalKeyPressed(Key.Q)) { camYaw += 1.4 * delta; manualInput = true; }
            if (allowQE && Input.IsPhysicalKeyPressed(Key.E)) { camYaw -= 1.4 * delta; manualInput = true; }
            if (manualInput && mode.IsGrandLayout())
            {
                manualCamHoldTimer = 8.0;
                cameraDirector.HoldManualControl(8.0);
            }
            else
                UpdateAutoDirectorCamera(delta);

            float panLim = (float)(sim.Terrain.WorldHalfExtent - 30.0);
            camTarget.X = Math.Clamp(camTarget.X, -panLim, panLim);
            camTarget.Z = Math.Clamp(camTarget.Z, -panLim, panLim);
            if (!mode.IsGrandLayout() && digging && hud.ActiveTool == SiegeTool.Dig) ApplyDigTool();
            UpdateCamera();
            UpdateAimVisual();
        }
        else
        {
            if (!hud.ShowHelp && !hud.ShowDraft && !hud.ShowConfirmNew && mode == SiegeMode.SiegeWorks)
                UpdateAutoDirectorCamera(delta);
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
                RefreshSightlineMesh();
                if (hud.TerrainContours.Count == 0 && contourRunner.IsBusy)
                    contourRunner.WaitForIdle(c => hud.TerrainContours = c);
            }
            unitRenderer.Sync(sim, cam, districtFlags, 0.0);
            SyncHud();
            if (++waitFrames < 8) return;
            waitFrames = 0;
            string outFile = stops.Length == 1 ? shotPath : $"{System.IO.Path.GetDirectoryName(shotPath) ?? "."}/{System.IO.Path.GetFileNameWithoutExtension(shotPath)}_{stops[stopIdx]:0000}.png";
            GetViewport().GetTexture().GetImage().SavePng(outFile);
            GD.Print($"siege: mode={mode} step {steps}, lvl={sim.Waves.Progression.Level}, xp={sim.Waves.Progression.Xp}, moat={sim.Water.MoatVolume():0.0} m3, breached={sim.TotalBreachedVolume:0.0} m3, collapsed={sim.TotalCollapsedCount}, enemies={sim.Waves.AliveEnemyCount}, defenders={sim.Waves.AliveDefenderCount}, drowned={sim.Waves.EnemiesDrowned}, ffHits={sim.Waves.FriendlyFireHitsCount}, ffKills={sim.Waves.FriendlyFireKills}, keepHp={sim.Waves.KeepHp:0}, blocks={sim.Wall.Blocks.Count}, visExact={sim.Visibility.UsedExactVisibility2d}, visMs={sim.Visibility.LastRebuildMs:0.0}, boolMs={sim.LastBooleanMs:0}");
            if (++stopIdx == stops.Length) GetTree().Quit();
            return;
        }

        if (towerShotPrefix != null)
        {
            towerShotFrame++;
            double aimZ = sim.Terrain.TierZ(1) + 3.5;
            void FireTowerShot()
            {
                double[] fallbackOffsets = { 0.0, 2.0, -2.0 };
                (Vector3d Point, int BlockId)? hit = null;
                foreach (double off in fallbackOffsets)
                {
                    var dir = (new Vector3d(towerShotCenter.x + towerShotTangent.x * off, towerShotCenter.y + towerShotTangent.y * off, aimZ) - towerShotCamPos).Normalized;
                    hit = sim.Wall.Raycast(towerShotCamPos, dir, 120.0);
                    if (hit != null) break;
                }
                if (hit == null)
                {
                    GD.Print($"TOWER_SHOT miss at frame {towerShotFrame}");
                    return;
                }
                towerShotsFired++;
                var res = sim.Wall.ApplyImpact(hit.Value.Point, SiegeSimulation.DefaultCraterRadius, 7100 + towerShotsFired, sim.Terrain, isPlayerShot: true);
                FinalizeWallImpact(res);
                var topple = res.Rubble.FirstOrDefault(p => p.IsTopple);
                if (topple != null)
                {
                    towerShotToppled = true;
                    towerToppleFrame = towerShotFrame;
                    var ld = sim.PendingTowerFalls.FirstOrDefault();
                    GD.Print($"TOWER_SHOT hit {towerShotsFired} TOPPLED dir=({topple.ToppleDir.x:F3},{topple.ToppleDir.y:F3}) landing=({ld.LandingPoint.x:F1},{ld.LandingPoint.y:F1})");
                }
                else
                {
                    var st = sim.Wall.GetStressedTowers(0.22).FirstOrDefault().Info;
                    GD.Print($"TOWER_SHOT hit {towerShotsFired} STANDING stress={st.StressFraction:F2} tip=({st.TipDirection.x:F3},{st.TipDirection.y:F3}) margin={st.MarginToEdge:F2}");
                }
            }

            if (towerShotFrame == 5) FireTowerShot();
            if (towerShotFrame == 15)
            {
                GetViewport().GetTexture().GetImage().SavePng($"{towerShotPrefix}_before.png");
                GD.Print($"TOWER_SHOT saved {towerShotPrefix}_before.png");
            }
            if (towerShotFrame == 20 && !towerShotToppled) FireTowerShot();
            if (towerShotFrame == 26 && !towerShotToppled) FireTowerShot();
            if (towerShotToppled && towerShotFrame >= towerToppleFrame + 55)
            {
                GetViewport().GetTexture().GetImage().SavePng($"{towerShotPrefix}_after.png");
                GD.Print($"TOWER_SHOT saved {towerShotPrefix}_after.png (shots={towerShotsFired}) {rubble.DebugSummary()}");
                GetTree().Quit(0);
                return;
            }
            if (towerShotFrame > 220)
            {
                GetViewport().GetTexture().GetImage().SavePng($"{towerShotPrefix}_after.png");
                GD.Print($"TOWER_SHOT timeout saved {towerShotPrefix}_after.png (toppled={towerShotToppled}, shots={towerShotsFired}) {rubble.DebugSummary()}");
                GetTree().Quit(towerShotToppled ? 0 : 1);
                return;
            }
        }

        if (parleyShotPath != null || crisisShotPath != null || assaultShotPath != null)
        {
            if (waitFrames == 0)
            {
                SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh);
                SiegeMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Water, waterMesh);
                SiegeEnvironmentBuilder.RefreshScenery(scenery, sim.Terrain);
                RefreshSightlineMesh();
                if (hud.TerrainContours.Count == 0 && contourRunner.IsBusy)
                    contourRunner.WaitForIdle(c => hud.TerrainContours = c);
            }
            unitRenderer.Sync(sim, cam, districtFlags, 0.0);
            SyncHud();
            if (++waitFrames < 8) return;
            string outFile = parleyShotPath ?? crisisShotPath ?? assaultShotPath!;
            GetViewport().GetTexture().GetImage().SavePng(outFile);
            GD.Print($"siegeworks: saved {outFile} phase={sim.Works?.Phase} enemies={sim.Waves.AliveEnemyCount} trenches={sim.Works?.TotalTrenchesOpened} carved={sim.Works?.TrenchSegmentsCarved}");
            GetTree().Quit(0);
            return;
        }

        bool isSimPaused = mode == SiegeMode.Commander && paused && sim.Waves.Phase == SiegePhase.WaveActive;
        double effSpeed = mode == SiegeMode.SiegeWorks && sim.Works != null
            ? cameraDirector.EffectiveSimulationSpeed(sim.Works.Phase)
            : mode == SiegeMode.Commander && sim.Waves.Phase == SiegePhase.WaveActive ? simSpeed : 1.0;
        if (mode == SiegeMode.SiegeWorks && effSpeed <= 0.0)
        {
            isSimPaused = true;
            accumulator = 0.0;
        }

        if (!hud.ShowHelp && !hud.ShowDraft && !hud.ShowConfirmNew && !isSimPaused)
        {
            accumulator = Math.Min(accumulator + delta * effSpeed, 0.1 * Math.Max(1.0, effSpeed));
            while (accumulator >= fixedDt)
            {
                accumulator -= fixedDt;
                StepSim(fixedDt);
                if (mode.IsGrandLayout())
                    rubble._PhysicsProcess(fixedDt);
            }
        }
        unitRenderer.Sync(sim, cam, districtFlags, isSimPaused ? 0.0 : delta * effSpeed);

        terrainTimer += delta;
        if (terrainDirty && terrainTimer >= 0.08)
        {
            terrainDirty = false;
            terrainTimer = 0.0;
            SiegeMeshBuilder.BuildTerrainMesh(sim.Terrain, sim.Water, terrainMesh);
            contoursDirty = true;
        }
        contourCooldown += delta;
        if (contoursDirty && contourCooldown >= 1.0)
        {
            contoursDirty = false;
            contourCooldown = 0.0;
            contourRunner.Request(sim.Terrain.SnapshotHeights());
        }
        sceneryTimer += delta;
        if (sceneryDirty && sceneryTimer >= 0.18) { sceneryDirty = false; sceneryTimer = 0.0; SiegeEnvironmentBuilder.RefreshScenery(scenery, sim.Terrain); }
        waterMeshTimer += delta;
        if (waterMeshTimer >= 0.08) { waterMeshTimer = 0.0; SiegeMeshBuilder.BuildWaterMesh(sim.Terrain, sim.Water, waterMesh); }
        RefreshSightlineMesh();
        SyncHud();

        if (benchHits && activeBench != null)
        {
            double procMs = (System.Diagnostics.Stopwatch.GetTimestamp() - procStartTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            if (activeBench.Landed)
            {
                activeBench.WindowElapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - activeBench.LandedTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (activeBench.WindowElapsedMs <= 500.0)
                {
                    if (procMs > activeBench.MaxFrameMsWithin500ms)
                        activeBench.MaxFrameMsWithin500ms = procMs;
                }
                if (committedThisFrame)
                {
                    activeBench.CommitFrameMs = Math.Max(activeBench.CommitFrameMs, procMs);
                }
                if (activeBench.Committed && activeBench.WindowElapsedMs >= 550.0)
                {
                    GD.Print($"BENCH_HIT {activeBench.Index:00}: max500={activeBench.MaxFrameMsWithin500ms:F1}ms commitFrame={activeBench.CommitFrameMs:F1}ms holeDelay={activeBench.HoleDelayMs:F1}ms wallDelta={wallFrameMs:F1}ms {activeBench.CommitDetail}");
                    activeBench = null;
                    if (benchShotIndex >= benchTargets.Length)
                    {
                        string row = string.Join(", ", benchRecords.Select(r => $"{r.MaxFrameMsWithin500ms:F1}"));
                        string commitRow = string.Join(", ", benchRecords.Select(r => $"{r.CommitFrameMs:F1}"));
                        string delayRow = string.Join(", ", benchRecords.Select(r => $"{r.HoleDelayMs:F0}"));
                        GD.Print($"BENCH_HITS_SUMMARY max500ms=[{row}]");
                        GD.Print($"BENCH_HITS_COMMIT  commitMs=[{commitRow}]");
                        GD.Print($"BENCH_HITS_DELAY   holeDelayMs=[{delayRow}]");
                        GetTree().Quit(0);
                    }
                }
            }
        }
    }

    private void UpdateAimVisual()
    {
        if (mode.IsGrandLayout())
        {
            aimRing.Visible = false;
            ghostBlock.Visible = false;
            arcLine.Visible = false;
            return;
        }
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
        if (mode == SiegeMode.SiegeWorks && sim.Works != null)
        {
            var works = sim.Works;
            sim.AutoDecideAll = true;
            works.CrisisAutoResolve = true;
            sim.Wall.FractureVisualRubble = false;
            sim.Wall.ComputeDetailedStructuralMetrics = false;
            for (int i = 0; i < 650; i++)
            {
                double dt = works.Phase == SiegeWorksPhase.Digging ? 0.05 : 1.0 / 30.0;
                sim.StepSiegeWorks(dt);
                if (works.AssaultsLaunched >= 1 && i >= 120)
                    break;
            }
            // Verify one crisis triggers & auto-resolves cleanly without timer
            if (works.CrisesResolvedCount == 0 && works.Phase == SiegeWorksPhase.Assault)
            {
                var hit = new WallImpactResult(new Vector3d(0, sim.Terrain.ActiveOuterRadius, 7), new List<int>(), new List<WallBlock>(), new List<RubblePiece>(), 80.0, 0, 1.0, 0, IsPlayerTriggered: false);
                works.ObserveWallImpact(hit, sim);
            }
            string wLine = $"SMOKE_OK siege mode={mode} seed={seed} phase={works.Phase} trenches={works.TotalTrenchesOpened} carved={works.TrenchSegmentsCarved} assaults={works.AssaultsLaunched} crises={works.CrisesResolvedCount} resolve={works.EnemyResolve:F1} morale={works.GarrisonMorale:F1} keepHp={sim.Waves.KeepHp:F1}\n";
            System.IO.File.WriteAllText(smokePath!, wLine);
            GD.Print(wLine.Trim());
            bool ok = works.TrenchSegmentsCarved >= 1 && works.AssaultsLaunched >= 1 && works.CrisesResolvedCount >= 1 && works.Phase != SiegeWorksPhase.Crisis;
            GetTree().Quit(ok ? 0 : 1);
            return;
        }

        var analysis = sim.Terrain.AnalyzeBasins();
        if (mode == SiegeMode.Commander)
            sim.Commander.StartWaveWithAutoPrep(sim);
        else
            sim.Waves.StartNextWave(sim.Terrain, sim.Wall);
        double bossR = mode == SiegeMode.Toybox ? 74.0 : mode == SiegeMode.Commander ? 226.0 : 150.0;
        sim.Waves.SpawnEnemy(EnemyKind.BossTitan, new Vector3d(bossR, 0.0, sim.Terrain.SampleHeight(bossR, 0.0)), FlankDir.East);
        sim.BreachDam();
        sim.BreachMiddleDam();
        for (int i = 0; i < 240; i++) { sim.StepWater(1.0 / 30.0); sim.StepBattle(1.0 / 30.0); }
        if (mode == SiegeMode.Commander)
            for (int i = 0; i < 480; i++) sim.StepWater(0.05);

        double outerR = sim.Terrain.ActiveOuterRadius;
        double tier1Z = sim.Terrain.TierZ(1);
        var r1 = sim.Wall.ApplyImpact(new Vector3d(0.0, outerR, tier1Z + 3.5), 6.2, 11, sim.Terrain, isPlayerShot: true);
        sim.RecordImpact(r1);
        var r2 = sim.Wall.ApplyImpact(new Vector3d(outerR, 0.0, tier1Z + 3.5), 6.5, 12, sim.Terrain, isPlayerShot: false);
        sim.RecordImpact(r2);

        double moatWater = sim.Water.MoatVolume();
        double bossHp = sim.Waves.ActiveBoss?.Hp ?? 0;
        int minDistricts = mode == SiegeMode.Commander ? 9 : mode == SiegeMode.Toybox ? 1 : 5;
        double minMoat = mode == SiegeMode.Toybox ? 20.0 : 100.0;
        int worldSize = (int)Math.Round(sim.Terrain.WorldExtent);
        string line = $"SMOKE_OK siege mode={mode} seed={seed} size={worldSize} basins={analysis.BasinCount} districts={sim.Waves.Districts.Count} lvl={sim.Waves.Progression.Level} xp={sim.Waves.Progression.TotalXp} hits={sim.Hits} breachVol={sim.TotalBreachedVolume:F2} collapsed={sim.TotalCollapsedCount} moatWater={moatWater:F1} visExact={sim.Visibility.UsedExactVisibility2d} visMs={sim.Visibility.LastRebuildMs:F1} bossHp={bossHp:F0} bossKilled={sim.Waves.BossesDefeated} keepHp={sim.Waves.KeepHp:F0} maxBoolMs={Math.Max(r1.ElapsedMs, r2.ElapsedMs):F0}\n";
        System.IO.File.WriteAllText(smokePath!, line);
        GD.Print(line.Trim());
        if (sim.TotalBreachedVolume <= 5.0 || moatWater <= minMoat || sim.Waves.Districts.Count < minDistricts || (sim.Waves.ActiveBoss == null && sim.Waves.BossesDefeated == 0)) GetTree().Quit(1);
        else GetTree().Quit(0);
    }
}
