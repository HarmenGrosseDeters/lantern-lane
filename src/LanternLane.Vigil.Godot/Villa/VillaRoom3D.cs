using System.Diagnostics;
using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Playable 3D scene for the connected 60 x 40 m Villa level.
/// Supports:
///   --lights=1|2          1-light (lantern only) vs 2-light (lantern + room light) rules &amp; shadows
///   --grey                pure grey blockout without Library style sample (for baseline grey measurement)
///   --bench=FILE          runs a 300-frame live FPS &amp; rule-step benchmark and writes results to FILE
///   --demo=west|east      runs Route A (West) or Route B (East) practice player live
///   --tour=DIR            captures one screenshot of each of the 6 rooms into DIR and exits
///   --record=DIR          records 60 seconds (1800 frames at 30 fps) into DIR for video assembly
///   --shot=FILE --room=NAME  captures a single room screenshot and exits
/// </summary>
public sealed partial class VillaRoom3D : Node3D
{
    private const double CameraDistance = 25.5;

    private VillaSimulation sim = null!;
    private VillaGreyWorld world = null!;
    private Hunter3D hunter = null!;
    private readonly List<(VillaGhostState State, Warden3D Show)> wardens = new();
    private readonly List<(VillaGhostState State, Lurker3D Show)> lurkers = new();

    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!, rim = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial stone = null!, floorMat = null!, wallMat = null!, shineMat = null!, glowMat = null!, veilMat = null!;
    private MeshBin darkBin = new(), fxBin = new();
    private ArrayMesh darkMesh = new(), fxMesh = new();

    private Label hudTitle = null!;
    private Label hudStatus = null!;
    private Label hudPerf = null!;
    private DuelEffects effects = null!;
    private DuelSounds sounds = null!;

    private Vector2d look;
    private double accumulator;
    private double lamp = 1.0, glare;
    private double ruleStepMsSum;
    private int ruleStepCount;
    private double fpsSmooth = 60.0;
    private bool showPerf;

    // Shared keys & grip matching Choir (DuelRoom3D)
    private const string ProfileFile = "user://duel_profile.json";
    private DuelProfile profile = new();
    private DuelGrip grip = new();
    private bool bladePressed, dodgePressed, glarePressed;
    private bool twoLights = true;
    private bool decorateLibrary = true;
    private VillaRoute? demoRoute;
    private IReadOnlyList<Vector2d>? demoWaypoints;
    private int demoWpIndex;
    private int demoCutPhase;
    private Vector2d demoCutStart, demoCutEnd;

    // CLI automation modes
    private string? benchFile;
    private string? tourDir;
    private string? recordDir;
    private string? shotFile;
    private string? shotRoom;
    private int frameIndex;
    private int benchFrames;
    private double benchElapsed;
    private int tourIndex;
    private int tourWarmup;
    private int recordFrame;
    private readonly List<VillaRoomId> tourRooms = new()
    {
        VillaRoomId.EntranceHall,
        VillaRoomId.Conservatory,
        VillaRoomId.Library,
        VillaRoomId.Kitchen,
        VillaRoomId.Gallery,
        VillaRoomId.HouseChapel
    };

    private static readonly Stopwatch StepWatch = new();

    public override void _Ready()
    {
        ParseArgs();
        profile = LoadProfile();

        stone = Stage.Shade("stone");
        floorMat = Stage.Shade("stone");
        floorMat.SetShaderParameter("rough", 0.75f);
        wallMat = Stage.Shade("stone");
        wallMat.SetShaderParameter("rough", 0.85f);
        wallMat.SetShaderParameter("cutaway", true);
        shineMat = Stage.Shade("shine");
        glowMat = Stage.Shade("glow");
        veilMat = Stage.Shade("veil");

        (halo, cone, ghostLight) = Stage.Lights(this);
        halo.OmniRange = 14.5f;
        rim = new OmniLight3D
        {
            LightColor = new Color(0.95f, 0.86f, 0.72f),
            LightEnergy = 1.0f,
            OmniRange = 2.6f,
            OmniAttenuation = 1.3f,
            ShadowEnabled = false
        };
        AddChild(rim);

        cam = new Camera3D { Fov = 19, Near = 1, Far = 95 };
        AddChild(cam);
        sounds = new DuelSounds();
        AddChild(sounds);
        Stage.Quality(GetViewport(), fine: profile.Fine && benchFile == null && recordDir == null);

        BuildHud();
        StartVilla();
    }

    private static DuelProfile LoadProfile()
    {
        using var f = global::Godot.FileAccess.Open(ProfileFile, global::Godot.FileAccess.ModeFlags.Read);
        return DuelProfile.FromJson(f?.GetAsText());
    }

    private void ParseArgs()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--lights=1") twoLights = false;
            else if (arg == "--lights=2") twoLights = true;
            else if (arg == "--grey") decorateLibrary = false;
            else if (arg == "--perf") showPerf = true;
            else if (arg.StartsWith("--bench=")) { benchFile = arg[8..]; demoRoute = VillaRoute.EastRouteB; showPerf = true; }
            else if (arg.StartsWith("--tour=")) tourDir = arg[7..];
            else if (arg.StartsWith("--record=")) { recordDir = arg[9..]; demoRoute = VillaRoute.WestRouteA; }
            else if (arg.StartsWith("--shot=")) shotFile = arg[7..];
            else if (arg.StartsWith("--room=")) shotRoom = arg[7..];
            else if (arg == "--demo=west") demoRoute = VillaRoute.WestRouteA;
            else if (arg == "--demo=east") demoRoute = VillaRoute.EastRouteB;
        }
    }

    private void StartVilla()
    {
        var mode = twoLights ? VillaLightMode.TwoLights : VillaLightMode.OneLight;
        sim = new VillaSimulation(seed: 1, lightMode: mode, hearthAffectsRules: twoLights);
        grip = new DuelGrip();
        bladePressed = dodgePressed = glarePressed = false;

        world = new VillaGreyWorld(sim, floorMat, wallMat, glowMat, shineMat, twoLights, decorateLibrary);
        AddChild(world);

        if (decorateLibrary)
            AddLibraryStyleSampleIfPresent();

        AddChild(new MeshInstance3D { Mesh = darkMesh, MaterialOverride = veilMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = fxMesh, MaterialOverride = shineMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        hunter = new Hunter3D(stone, glowMat, sim.Hunter);
        AddChild(hunter);

        effects = new DuelEffects(stone);
        AddChild(effects);

        wardens.Clear();
        lurkers.Clear();
        foreach (var st in sim.Ghosts)
        {
            if (st.Ghost.Kind == GhostKind.Warden)
            {
                var w = new Warden3D(stone, glowMat, st.Ghost);
                AddChild(w);
                wardens.Add((st, w));
            }
            else
            {
                var l = new Lurker3D(glowMat, st.Ghost);
                AddChild(l);
                lurkers.Add((st, l));
            }
        }

        if (demoRoute.HasValue)
        {
            demoWaypoints = VillaBots.BuildWaypoints(demoRoute.Value, sim.Layout);
            demoWpIndex = 0;
            demoCutPhase = 0;
        }

        if (shotRoom != null && Enum.TryParse<VillaRoomId>(shotRoom, ignoreCase: true, out var targetRoom))
            TeleportForInspection(targetRoom);
        else if (tourDir != null)
            TeleportForInspection(tourRooms[0]);
        else
        {
            look = sim.Hunter;
            cam.Fov = 22;
            Stage.Look(cam, look, CameraDistance);
        }
        SyncVisuals(VillaSimulation.Dt);
    }

    private void AddLibraryStyleSampleIfPresent()
    {
        var artType = typeof(VillaRoom3D).Assembly.GetType("LanternLane.Vigil.Godot.Villa.VillaLibraryArt");
        if (artType != null)
        {
            var node = Activator.CreateInstance(artType, sim, floorMat, wallMat, glowMat, shineMat) as Node3D;
            if (node != null) AddChild(node);
        }
    }

    private void BuildHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);

        hudTitle = new Label
        {
            Position = new Vector2(20, 14),
            Modulate = new Color(0.96f, 0.90f, 0.78f)
        };
        hudTitle.AddThemeFontSizeOverride("font_size", 22);
        layer.AddChild(hudTitle);

        hudStatus = new Label
        {
            Position = new Vector2(20, 44),
            Modulate = new Color(0.82f, 0.85f, 0.90f)
        };
        hudStatus.AddThemeFontSizeOverride("font_size", 15);
        layer.AddChild(hudStatus);

        hudPerf = new Label
        {
            Position = new Vector2(20, 72),
            Modulate = new Color(0.70f, 0.95f, 0.78f),
            Visible = showPerf
        };
        hudPerf.AddThemeFontSizeOverride("font_size", 14);
        layer.AddChild(hudPerf);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F11 }) { DuelMenu.SwitchFullScreen(); return; }
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F3 }) { showPerf = !showPerf; hudPerf.Visible = showPerf; return; }
        if (DuelMenu.Pressed(e) is not { } key) return;
        if (key == "Escape") { GetTree().Quit(); return; }
        if (key == "R") { GetTree().ReloadCurrentScene(); return; }
        switch (profile.Keys.For(key))
        {
            case DuelAction.Blade: bladePressed = true; break;
            case DuelAction.Glare: glarePressed = true; break;
            case DuelAction.Dodge: dodgePressed = true; break;
        }
    }

    private void StepVillaOnce(in DuelInput inp)
    {
        sim.Step(inp, computeDarkPolygons: false);
        foreach (var ev in sim.DuelEvents)
        {
            effects.Tell(sim.Duel, ev, wardens.Count == 0 ? default : wardens.MinBy(w => (w.State.Ghost.Position - ev.At).Length).Show.Tip);
            sounds.Tell(ev, sim.Hunter);
            if (ev.Kind == DuelEventKind.Glared) glare = 1;
        }
        effects.Step(VillaSimulation.Dt, sim.Duel);
        sounds.Step(VillaSimulation.Dt, sim.Duel);
        glare *= Math.Exp(-8 * VillaSimulation.Dt);
    }

    public override void _Process(double delta)
    {
        frameIndex++;
        if (delta > 1e-4) fpsSmooth += (1.0 / delta - fpsSmooth) * 0.1;

        if (tourDir != null)
        {
            ProcessTourCapture();
            return;
        }

        if (shotFile != null)
        {
            if (frameIndex >= 6)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shotFile))!);
                GetViewport().GetTexture().GetImage().SavePng(shotFile);
                GetTree().Quit();
            }
            SyncVisuals(VillaSimulation.Dt);
            return;
        }

        if (recordDir != null)
        {
            ProcessVideoRecord();
            return;
        }

        if (benchFile != null)
        {
            ProcessBenchmark(delta);
            return;
        }

        // Standard interactive or live demo loop at fixed 60 Hz rule steps
        accumulator = Math.Min(0.10, accumulator + delta);
        while (accumulator >= VillaSimulation.Dt)
        {
            var inp = demoRoute.HasValue ? ReadDemoInput() : ReadPlayerInput();
            StepWatch.Restart();
            StepVillaOnce(inp);
            StepWatch.Stop();
            ruleStepMsSum += StepWatch.Elapsed.TotalMilliseconds;
            ruleStepCount++;
            accumulator -= VillaSimulation.Dt;
        }

        SyncVisuals(delta);
    }

    private void ProcessBenchmark(double delta)
    {
        if (benchFrames == 0)
        {
            sim.Hunter = new Vector2d(48.0, 10.0);
            look = sim.Hunter;
        }

        var inp = ReadDemoInput();
        StepWatch.Restart();
        StepVillaOnce(inp);
        StepWatch.Stop();
        ruleStepMsSum += StepWatch.Elapsed.TotalMilliseconds;
        ruleStepCount++;

        SyncVisuals(VillaSimulation.Dt);

        if (frameIndex == 20)
        {
            ruleStepMsSum = 0;
            ruleStepCount = 0;
        }
        else if (frameIndex > 20)
        {
            benchFrames++;
            benchElapsed += delta;
        }

        if (benchFrames >= 240)
        {
            double meanStepMs = ruleStepMsSum / Math.Max(1, ruleStepCount);
            double fps = benchFrames / Math.Max(1e-4, benchElapsed);
            string summary = $"lights={(twoLights ? 2 : 1)} grey={!decorateLibrary} frames={benchFrames} fps={fps:F1} rule_step_ms={meanStepMs:0.000}";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(benchFile!))!);
            File.WriteAllText(benchFile!, summary + "\n");
            GD.Print("[VILLA_BENCH] " + summary);
            GetTree().Quit();
        }
    }

    private void ProcessTourCapture()
    {
        tourWarmup++;
        SyncVisuals(VillaSimulation.Dt);
        if (tourWarmup < 6) return;

        Directory.CreateDirectory(tourDir!);
        var roomId = tourRooms[tourIndex];
        string file = Path.Combine(tourDir!, $"{tourIndex + 1:00}_{roomId}.png");
        GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print($"[VILLA_TOUR] Saved {file}");

        tourIndex++;
        tourWarmup = 0;
        if (tourIndex >= tourRooms.Count)
        {
            GetTree().Quit();
            return;
        }
        TeleportForInspection(tourRooms[tourIndex]);
    }

    private void ProcessVideoRecord()
    {
        const int totalFrames = 600;
        if (recordFrame == 0)
        {
            var view = GetViewport();
            view.PositionalShadowAtlasSize = 1024;
            view.Msaa3D = Viewport.Msaa.Disabled;
            view.Scaling3DScale = 0.70f;
            Directory.CreateDirectory(recordDir!);
            demoWaypoints = new[]
            {
                new Vector2d(30.0, 14.5),
                new Vector2d(19.5, 14.6),
                new Vector2d(10.0, 10.0),
                new Vector2d(9.8, 19.5),
                new Vector2d(9.8, 30.0),
                new Vector2d(19.5, 33.6),
                sim.Layout.ShortcutLatchPos,
                new Vector2d(30.0, 34.0),
                new Vector2d(40.5, 33.6),
                new Vector2d(50.0, 30.0),
                new Vector2d(50.2, 19.5),
                new Vector2d(50.2, 10.0),
                new Vector2d(40.5, 14.6),
                new Vector2d(30.0, 14.5),
                new Vector2d(30.0, 34.0),
                sim.Layout.KuesterDoorPos
            };
            demoWpIndex = 0;
        }

        for (int s = 0; s < 6; s++)
        {
            var inp = ReadDemoInput();
            StepVillaOnce(inp);
        }

        SyncVisuals(VillaSimulation.Dt * 6.0);

        string path = Path.Combine(recordDir!, $"frame_{recordFrame:0000}.jpg");
        GetViewport().GetTexture().GetImage().SaveJpg(path, 0.86f);
        recordFrame++;

        if (recordFrame >= totalFrames)
        {
            GD.Print($"[VILLA_RECORD] Captured {recordFrame} frames to {recordDir}");
            GetTree().Quit();
        }
    }

    private void TeleportForInspection(VillaRoomId roomId)
    {
        sim.Hunter = roomId switch
        {
            VillaRoomId.EntranceHall => new Vector2d(29.8, 11.4),
            VillaRoomId.Conservatory => new Vector2d(13.2, 8.8),
            VillaRoomId.Library => new Vector2d(9.8, 27.6),
            VillaRoomId.Kitchen => new Vector2d(48.2, 10.0),
            VillaRoomId.Gallery => new Vector2d(50.0, 28.0),
            _ => new Vector2d(30.0, 31.4)
        };
        var aimTarget = roomId switch
        {
            VillaRoomId.EntranceHall => new Vector2d(30.0, 18.0),
            VillaRoomId.Conservatory => new Vector2d(16.2, 8.2),
            VillaRoomId.Library => new Vector2d(9.8, 39.2),
            VillaRoomId.Kitchen => new Vector2d(57.2, 10.0),
            VillaRoomId.Gallery => new Vector2d(50.2, 35.0),
            _ => sim.Layout.KuesterDoorPos
        };
        if (hunter != null)
        {
            hunter.QueueFree();
            hunter = new Hunter3D(stone, glowMat, sim.Hunter);
            AddChild(hunter);
        }
        sim.Step(new DuelInput(Vector2d.Zero, aimTarget), computeDarkPolygons: true);
        look = roomId switch
        {
            VillaRoomId.EntranceHall => new Vector2d(30.0, 18.8),
            VillaRoomId.Conservatory => new Vector2d(11.6, 9.2),
            VillaRoomId.Library => new Vector2d(9.8, 33.0),
            VillaRoomId.Kitchen => new Vector2d(52.2, 9.5),
            VillaRoomId.Gallery => new Vector2d(50.8, 31.2),
            _ => new Vector2d(30.0, 34.4)
        };
        cam.Fov = tourDir != null || shotFile != null ? 27 : 22;
        double dist = tourDir != null || shotFile != null ? 31.5 : CameraDistance;
        Stage.Look(cam, look, dist, tilt: roomId == VillaRoomId.Library && (tourDir != null || shotFile != null) ? 43 : 50);
    }

    private DuelInput ReadPlayerInput()
    {
        var aim = Stage.MouseAt(cam, GetViewport().GetMousePosition());
        var inp = VillaInput.Read(profile.Keys, grip, sim.Duel, DuelMenu.Held, aim, bladePressed, glarePressed, dodgePressed);
        bladePressed = dodgePressed = glarePressed = false;
        return inp;
    }

    private DuelInput ReadDemoInput()
    {
        demoWaypoints ??= VillaBots.BuildWaypoints(demoRoute ?? VillaRoute.WestRouteA, sim.Layout);
        return VillaBots.StepRouteAgent(
            sim,
            demoWaypoints,
            ref demoWpIndex,
            cutChandelier: true,
            ref demoCutPhase,
            ref demoCutStart,
            ref demoCutEnd);
    }

    private void SyncVisuals(double dt)
    {
        world.Sync(dt);

        if (tourDir == null && shotFile == null)
        {
            var desiredLook = sim.Hunter + sim.Aim * 1.5;
            desiredLook.x = Math.Clamp(desiredLook.x, 5.5, VillaLayout.Width - 5.5);
            desiredLook.y = Math.Clamp(desiredLook.y, 4.0, VillaLayout.Depth - 4.0);
            look += (desiredLook - look) * Math.Min(1.0, dt * 6.5);
            cam.Fov = 22;
            Stage.Look(cam, look, CameraDistance);
        }

        // Update Hunter3D using DuelSimulation state directly (glare, strike, cut, dodge, dim)
        hunter.Act(sim.Duel);
        hunter.Step(dt, sim.Hunter, sim.HunterVelocity, sim.Aim);
        hunter.Draw();

        // Update lights attached to hunter's lantern (including glare & sunk flame)
        double burns = sim.ShutterClosed || sim.Lost || sim.Duel.Sunk ? 0.04 : sim.Low > 0 ? 0.35 : 0.90 + 0.13 * sim.Charge;
        lamp += (burns - lamp) * Math.Min(1.0, dt * 16.0);
        var lPos = MeshBin.ToGodot(sim.Eye, Hunter3D.LanternHeight);
        halo.Position = lPos;
        halo.LightEnergy = (float)(1.8 * lamp + 4.0 * glare);
        cone.Position = lPos;
        cone.LookAt(MeshBin.ToGodot(sim.Eye + sim.Aim * 4.0, 0.35), Vector3.Up);
        cone.LightEnergy = (float)(6.8 * lamp + 12.0 * (sim.Duel.Glaring ? 1.0 : glare));
        rim.Position = MeshBin.ToGodot(sim.Hunter - sim.Aim * 0.4, 1.5);

        // Update ghosts & collect nearest figures for stone.gdshader cutaway
        var figArray = new Vector3[4];
        figArray[0] = MeshBin.ToGodot(sim.Hunter, 1.0);
        for (int k = 1; k < 4; k++) figArray[k] = new Vector3(0, -100, 0);

        DuelGhost? nearestGhost = null;
        double nearestDistSq = double.PositiveInfinity;
        int figSlot = 1;

        foreach (var (st, w) in wardens)
        {
            bool vis = st.Ghost.Alive && (st.Ghost.Position - sim.Hunter).Length < 22.0;
            w.Visible = vis;
            if (!vis) continue;
            w.SeenThrough = figArray[0];
            w.Step(dt, st.Ghost, sim.Hunter);
            w.Draw(st.Ghost);
            double dSq = (st.Ghost.Position - sim.Hunter).LengthSquared;
            if (dSq < nearestDistSq) { nearestDistSq = dSq; nearestGhost = st.Ghost; }
            if (figSlot < 4) figArray[figSlot++] = MeshBin.ToGodot(st.Ghost.Position, 1.1);
        }

        foreach (var (st, l) in lurkers)
        {
            bool vis = st.Ghost.Alive && (st.Ghost.Position - sim.Hunter).Length < 22.0;
            l.Visible = vis;
            if (!vis) continue;
            l.SeenThrough = figArray[0];
            l.Step(dt, st.Ghost, sim.Light.IsLit(st.Ghost.Position));
            l.Draw(st.Ghost);
            double dSq = (st.Ghost.Position - sim.Hunter).LengthSquared;
            if (dSq < nearestDistSq) { nearestDistSq = dSq; nearestGhost = st.Ghost; }
            if (figSlot < 4) figArray[figSlot++] = MeshBin.ToGodot(st.Ghost.Position, 0.8);
        }

        wallMat.SetShaderParameter("figures", figArray);

        if (nearestGhost != null)
        {
            ghostLight.Visible = true;
            ghostLight.Position = MeshBin.ToGodot(nearestGhost.Position, 1.2);
            ghostLight.LightEnergy = sim.IsSolid(nearestGhost) ? 1.8f : 0.6f;
        }
        else
        {
            ghostLight.Visible = false;
        }

        DrawFloorOverlays();
        UpdateHud();
    }

    private void DrawFloorOverlays()
    {
        sim.RefreshRenderShadows();
        effects.Draw(sim.Duel);
        darkBin.Clear();
        fxBin.Clear();

        // Draw Gallery gust visual sweep
        if (sim.ActiveGustPulse > 0.05 && sim.CurrentRoom == VillaRoomId.Gallery)
        {
            double y = 21.0 + (1.2 - sim.ActiveGustPulse) * 14.5;
            DrawFloorRibbon(fxBin, new Vector2d(42.0, y), new Vector2d(58.0, y), 0.35, 0.25, new Color(0.62f, 0.78f, 0.96f, (float)(sim.ActiveGustPulse * 0.35)));
        }

        darkBin.Commit(darkMesh);
        fxBin.Commit(fxMesh);
    }

    private static void DrawFloorRibbon(MeshBin bin, Vector2d a, Vector2d b, double halfWidth, double z, Color col)
    {
        var d = b - a;
        if (d.LengthSquared < 1e-8) return;
        var side = d.Normalized.Perp * halfWidth;
        var up = new Vector3d(0, 0, 1);
        bin.Tri(new(a.x - side.x, a.y - side.y, z), new(b.x - side.x, b.y - side.y, z), new(b.x + side.x, b.y + side.y, z), up, col);
        bin.Tri(new(a.x - side.x, a.y - side.y, z), new(b.x + side.x, b.y + side.y, z), new(a.x + side.x, a.y + side.y, z), up, col);
    }

    private void UpdateHud()
    {
        var roomDef = sim.Layout.GetRoom(sim.CurrentRoom);
        string styleTag = decorateLibrary && sim.CurrentRoom == VillaRoomId.Library ? " (Stilmuster)" : " (Grau)";
        hudTitle.Text = $"{roomDef.DisplayName}{styleTag}";

        string state = sim.Won ? "GESCHAFFT — Tür zum Küster erreicht!"
            : sim.Lost ? "GEFALLEN — [R] neu beginnen"
            : $"LP {sim.HunterHp:0}/{VillaSimulation.MaxHunterHp:0}  |  Ladung {sim.Charge}/{DuelSimulation.FullCharge}  |  Kronleuchter: {(sim.ChandelierIntact ? "an (Kette schneidbar)" : "zerbrochen")}  |  Abkürzung: {(sim.ShortcutOpen ? "offen" : "von Kapelle öffnen")}  |  Galerie-Kerzen: {sim.GalleryCandlesRemaining}/5";
        hudStatus.Text = state + "\nWASD/Pfeile Bewegen | LMB tippen Hieb / ziehen Schnitt | RMB Blenden | Leertaste Ausweichen | E/Umschalt Salz | Q Laterne/Blitz | F3 Messung";

        if (showPerf)
        {
            double meanMs = ruleStepCount > 0 ? ruleStepMsSum / ruleStepCount : 0;
            hudPerf.Text = $"Modus: {(twoLights ? "2 Lichter" : "1 Licht")}  |  Regelschritt: {meanMs:0.000} ms (Limit 0.500 ms)  |  FPS: {fpsSmooth:0.0}";
        }
    }
}
