using System.Diagnostics;
using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;
using LanternLane.Vigil.Godot.Villa.Furnish;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Playable 3D scene for the connected 60 x 40 m Villa level using the shared camera (<see cref="Eye.Low"/>,
/// <see cref="Eye.High"/>, <see cref="Eye.Mouse"/>). Supports:
///   --lights=1|2          1-light (lantern only) vs 2-light (lantern + room light) rules &amp; shadows
///   --grey                pure grey blockout without Library style sample
///   --furnish=0|1         Library only: 0 = the old style sample, 1 = the furnished room (default)
///   --fighters=0|1        hides the hunter, the ghosts and their effects when 0 (the lantern lights stay); for before/after pictures
///   --hud=0|1             hides the text overlay when 0
///   --view=low|high       starts in flat camera (Eye.Low, default) or top view (Eye.High); F2 switches live
///   --check-views=N       headless view check over N fights per room across all 6 Villa rooms
///   --bench=FILE          runs a live FPS &amp; rule-step benchmark and writes results to FILE
///   --demo=west|east      runs Route A (West) or Route B (East) practice player live
///   --tour=DIR            captures one flat-camera in-fight screenshot of each of the 6 rooms into DIR and exits
///   --record=DIR          records frames into DIR for video assembly
///   --shot=FILE --room=NAME  captures a single room in-fight screenshot and exits
/// </summary>
public sealed partial class VillaRoom3D : Node3D
{
    private VillaSimulation sim = null!;
    private VillaGreyWorld world = null!;
    private VillaLibraryArt? libraryArt;
    private LibraryFurnishing? furnishing;
    private Hunter3D hunter = null!;
    private readonly List<(VillaGhostState State, Warden3D Show)> wardens = new();
    private readonly List<(VillaGhostState State, Lurker3D Show)> lurkers = new();

    private Eye eye = Eye.Low;
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!, rim = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial stone = null!, floorMat = null!, wallMat = null!, shineMat = null!, glowMat = null!, veilMat = null!;
    private MeshBin darkBin = new(), fxBin = new();
    private ArrayMesh darkMesh = new(), fxMesh = new();

    private BlowMarks marks = null!;
    private DuelHud hud = null!;
    private DuelMenu menu = null!;
    private DuelEffects effects = null!;
    private ThrownStones thrown = null!;
    private DuelSounds sounds = null!;

    private Vector2d look;
    private double accumulator;
    private double lamp = 1.0, glare;
    private double ruleStepMsSum;
    private int ruleStepCount;
    private bool paused;

    // Shared keys & grip matching Choir (DuelRoom3D)
    private const string ProfileFile = "user://duel_profile.json";
    private DuelProfile profile = new();
    private DuelGrip grip = new();
    private bool bladePressed, dodgePressed, glarePressed;
    private bool twoLights = true;
    private bool decorateLibrary = true;
    private bool furnishLibrary = true;
    private bool showFighters = true;
    private bool showHud = true;
    private VillaRoute? demoRoute;
    private IReadOnlyList<Vector2d>? demoWaypoints;
    private int demoWpIndex;
    private int demoCutPhase;
    private Vector2d demoCutStart, demoCutEnd;

    // CLI automation modes
    private int checkViews;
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
        floorMat = Stage.Shade("slabs");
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

        cam = eye.Camera();
        AddChild(cam);
        cam.MakeCurrent();

        if (checkViews > 0)
        {
            VillaEyeCheck.Run(checkViews, cam, Middle, diag: OS.GetCmdlineUserArgs().Contains("--diag"));
            SetProcess(false);
            GetTree().Quit();
            return;
        }

        sounds = new DuelSounds();
        AddChild(sounds);
        Stage.Quality(GetViewport(), fine: profile.Fine && benchFile == null && recordDir == null);

        var layer = new CanvasLayer { Visible = showHud };
        AddChild(layer);
        layer.AddChild(hud = new DuelHud
        {
            Quiet = demoRoute.HasValue || tourDir != null || shotFile != null || benchFile != null || recordDir != null,
            Profile = profile,
            OnScreen = (p, h) => cam.UnprojectPosition(MeshBin.ToGodot(p, h))
        });
        layer.AddChild(new FrameTimes());
        layer.AddChild(menu = new DuelMenu
        {
            Profile = profile,
            Resume = () => Pause(false),
            Restart = () => { Pause(false); GetTree().ReloadCurrentScene(); },
            Changed = () => { SaveProfile(); Stage.Quality(GetViewport(), profile.Fine); },
            Choose = _ => { Pause(false); GetTree().ReloadCurrentScene(); }
        });

        StartVilla();
    }

    private static DuelProfile LoadProfile()
    {
        using var f = global::Godot.FileAccess.Open(ProfileFile, global::Godot.FileAccess.ModeFlags.Read);
        return DuelProfile.FromJson(f?.GetAsText());
    }

    private void SaveProfile()
    {
        if (demoRoute.HasValue || tourDir != null || shotFile != null || benchFile != null || recordDir != null) return;
        using (var f = global::Godot.FileAccess.Open(ProfileFile + ".new", global::Godot.FileAccess.ModeFlags.Write))
        {
            if (f == null || !f.StoreString(profile.ToJson())) return;
        }
        DirAccess.RenameAbsolute(ProjectSettings.GlobalizePath(ProfileFile + ".new"), ProjectSettings.GlobalizePath(ProfileFile));
    }

    private void Pause(bool on)
    {
        paused = on;
        if (on) menu.Open(); else menu.Visible = false;
    }

    private void ParseArgs()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--lights=1") twoLights = false;
            else if (arg == "--lights=2") twoLights = true;
            else if (arg == "--grey") decorateLibrary = false;
            else if (arg == "--furnish=0") furnishLibrary = false;
            else if (arg == "--furnish=1") furnishLibrary = true;
            else if (arg == "--fighters=0") showFighters = false;
            else if (arg == "--fighters=1") showFighters = true;
            else if (arg == "--hud=0") showHud = false;
            else if (arg == "--hud=1") showHud = true;
            else if (arg.StartsWith("--view=")) eye = arg[7..] == "high" ? Eye.High : Eye.Low;
            else if (arg.StartsWith("--check-views=")) checkViews = int.Parse(arg[14..]);
            else if (arg.StartsWith("--bench=")) { benchFile = arg[8..]; demoRoute = VillaRoute.EastRouteB; }
            else if (arg.StartsWith("--tour=")) tourDir = arg[7..];
            else if (arg.StartsWith("--record=")) { recordDir = arg[9..]; demoRoute = VillaRoute.WestRouteA; }
            else if (arg.StartsWith("--shot=")) shotFile = arg[7..];
            else if (arg.StartsWith("--room=")) shotRoom = arg[7..];
            else if (arg == "--demo=west") demoRoute = VillaRoute.WestRouteA;
            else if (arg == "--demo=east") demoRoute = VillaRoute.EastRouteB;
        }
    }

    private void BuildWorldGeometry()
    {
        world?.QueueFree();
        libraryArt?.QueueFree();
        libraryArt = null;
        furnishing?.QueueFree();
        furnishing = null;

        bool furnish = decorateLibrary && furnishLibrary;
        world = new VillaGreyWorld(sim, floorMat, wallMat, glowMat, shineMat, twoLights, decorateLibrary, tall: eye.Deep, furnishLibrary: furnish);
        AddChild(world);

        if (furnish)
        {
            furnishing = new LibraryFurnishing(sim, floorMat, wallMat, glowMat, shineMat);
            AddChild(furnishing);
        }
        else if (decorateLibrary)
        {
            libraryArt = new VillaLibraryArt(sim, floorMat, wallMat, glowMat, shineMat);
            AddChild(libraryArt);
        }

        int totalTris = ArtTriangles;
        GD.Print($"villa: built world ({eye.Title}), {totalTris} triangles");
    }

    /// <summary>Triangles of the world plus whichever Library dressing is on.</summary>
    private int ArtTriangles => world.Triangles + (libraryArt?.Triangles ?? 0) + (furnishing?.Triangles ?? 0);

    private void SwitchEye(Eye to)
    {
        eye = to;
        (cam.Fov, cam.Near) = (eye.Lens, eye.Near);
        hud.Say(eye.Title);
        BuildWorldGeometry();
        eye.Aim(cam, look);
    }

    private void StartVilla()
    {
        var mode = twoLights ? VillaLightMode.TwoLights : VillaLightMode.OneLight;
        sim = new VillaSimulation(seed: 1, lightMode: mode, hearthAffectsRules: twoLights);
        grip = new DuelGrip();
        bladePressed = dodgePressed = glarePressed = false;
        marks = new BlowMarks(floorMat, wallMat);
        hud.Begin(sim.Duel);
        hud.Place = sim.Layout.GetRoom(sim.CurrentRoom).DisplayName;

        BuildWorldGeometry();

        AddChild(new MeshInstance3D { Mesh = darkMesh, MaterialOverride = veilMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = fxMesh, MaterialOverride = shineMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        hunter = new Hunter3D(stone, glowMat, sim.Hunter);
        AddChild(hunter);

        effects = new DuelEffects(stone);
        AddChild(effects);
        thrown = new ThrownStones(stone);
        AddChild(thrown);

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
            StageRoomFight(targetRoom);
        else if (tourDir != null)
            StageRoomFight(tourRooms[0]);
        else
        {
            look = Middle(sim);
            eye.Aim(cam, look);
        }
        SyncVisuals(VillaSimulation.Dt);
    }

    /// <summary>
    /// Shared camera target between the hunter and the active room ghost, clamped tightly around the hunter
    /// (and against the outer Villa perimeter rather than interior room dividers) so everything within 5 m
    /// of the hunter — including to the south — stays inside the picture.
    /// </summary>
    private static Vector2d Middle(VillaSimulation sim)
    {
        var outer = sim.Layout.OuterBoundary.Bounds;

        var g = sim.Ghosts
            .Where(s => s.Awake && s.Ghost.Alive && s.Spawn.Room == sim.CurrentRoom)
            .OrderByDescending(s => s.Ghost.Mood == GhostMood.Windup)
            .ThenByDescending(s => s.Ghost.Kind == GhostKind.Warden)
            .ThenBy(s => (s.Ghost.Position - sim.Hunter).LengthSquared)
            .Select(s => s.Ghost)
            .FirstOrDefault();

        var m = g == null ? sim.Hunter : sim.Hunter * 0.68 + g.Position * 0.32;
        m = new Vector2d(
            Math.Clamp(m.x, sim.Hunter.x - 1.8, sim.Hunter.x + 1.8),
            Math.Clamp(m.y, sim.Hunter.y - 1.4, sim.Hunter.y - 0.85));

        return new Vector2d(
            Keep(m.x, outer.Min.x + 4.8, outer.Max.x - 4.8),
            Keep(m.y, outer.Min.y + 2.4, outer.Max.y - 3.0));

        static double Keep(double v, double low, double high) => low < high ? Math.Clamp(v, low, high) : (low + high) / 2;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F11 }) { DuelMenu.SwitchFullScreen(); return; }
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F2 }) { SwitchEye(eye == Eye.Low ? Eye.High : Eye.Low); return; }
        if (paused) { menu.Handle(e); return; }
        if (DuelMenu.Pressed(e) is not { } key) return;
        if (key == "Escape") { Pause(true); return; }
        if (key == "R" && (sim.Won || sim.Lost)) { GetTree().ReloadCurrentScene(); return; }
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
            hud.Tell(ev);
            if (ev.Kind == DuelEventKind.FloorStruck) marks.Floor(ev.At, ev.Amount);
            if (ev.Kind == DuelEventKind.StoneShattered) marks.Stone(ev.At);
            if (ev.Kind == DuelEventKind.Glared) glare = 1;
            if (ev.Kind == DuelEventKind.Dodge) furnishing?.Dodged(sim.Hunter);
        }
        foreach (var ve in sim.Events)
        {
            if (ve.Kind == VillaEventKind.ChandelierCut) hud.Say("Der Kronleuchter stürzt");
            else if (ve.Kind == VillaEventKind.ShortcutOpened) hud.Say("Abkürzung geöffnet");
            else if (ve.Kind == VillaEventKind.VillaWon) hud.Say("Tür zum Küster erreicht");
        }
        hud.Step(VillaSimulation.Dt);
        effects.Step(VillaSimulation.Dt, sim.Duel);
        thrown.Step(VillaSimulation.Dt, sim.Duel, g => wardens.Where(w => w.State.Ghost == g).Select(w => (Vector3d?)w.Show.Overhead).FirstOrDefault());
        marks.Step(VillaSimulation.Dt);
        sounds.Step(VillaSimulation.Dt, sim.Duel);
        glare *= Math.Exp(-8 * VillaSimulation.Dt);
    }

    public override void _Process(double delta)
    {
        frameIndex++;
        hud.Paused = paused;
        if (paused && frameIndex > 1) return;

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
                GD.Print($"villa shot: {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draw calls, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} primitives, world tris {ArtTriangles}");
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
            look = Middle(sim);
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
        var drawCalls = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        var primitives = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
        int worldTris = ArtTriangles;
        GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print($"[VILLA_TOUR] {roomId}: {drawCalls} draw calls, {primitives} primitives, {worldTris} world tris -> {file}");

        tourIndex++;
        tourWarmup = 0;
        if (tourIndex >= tourRooms.Count)
        {
            GetTree().Quit();
            return;
        }
        StageRoomFight(tourRooms[tourIndex]);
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

        for (int s = 0; s < 4; s++)
        {
            var inp = ReadDemoInput();
            StepVillaOnce(inp);
        }
        SyncVisuals(VillaSimulation.Dt * 4);

        string framePath = Path.Combine(recordDir!, $"frame_{recordFrame:0000}.png");
        GetViewport().GetTexture().GetImage().SavePng(framePath);
        recordFrame++;

        if (recordFrame >= totalFrames)
        {
            GD.Print($"[VILLA_RECORD] Saved {recordFrame} frames to {recordDir}");
            GetTree().Quit();
        }
    }

    /// <summary>
    /// Stages a real live combat moment inside <paramref name="roomId"/> for the flat-camera screenshot:
    /// spawns fresh room state, enters the room, and advances the practice bot until a room ghost is mid-windup
    /// or engaged right beside the hunter.
    /// </summary>
    private void StageRoomFight(VillaRoomId roomId)
    {
        var mode = twoLights ? VillaLightMode.TwoLights : VillaLightMode.OneLight;
        sim = new VillaSimulation(seed: (uint)(10 + (int)roomId), lightMode: mode, hearthAffectsRules: twoLights);
        marks = new BlowMarks(floorMat, wallMat);
        hud.Begin(sim.Duel);
        hud.Place = sim.Layout.GetRoom(roomId).DisplayName;
        BuildWorldGeometry();

        // Rebuild figures bound to the fresh simulation
        hunter?.QueueFree();
        hunter = new Hunter3D(stone, glowMat, sim.Hunter);
        AddChild(hunter);
        effects?.QueueFree();
        effects = new DuelEffects(stone);
        AddChild(effects);
        thrown?.QueueFree();
        thrown = new ThrownStones(stone);
        AddChild(thrown);

        foreach (var (_, w) in wardens) w.QueueFree();
        foreach (var (_, l) in lurkers) l.QueueFree();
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

        // Enter the room and wake its ghosts
        sim.Hunter = VillaEyeCheck.RoomEntryPoint(roomId, sim.Layout);
        foreach (var g in sim.Ghosts)
        {
            if (g.Spawn.Room == roomId) g.Awake = true;
            else { g.Awake = false; g.Ghost.Mood = GhostMood.Gone; }
        }
        var roomCenter = sim.Layout.GetRoom(roomId).Center;
        sim.Step(new DuelInput(Vector2d.Zero, roomCenter), computeDarkPolygons: false);

        // Run live bot steps until an enemy in this room is visibly winding up or clashing with the hunter
        var wps = new[] { roomCenter };
        int wpIdx = 0, cPhase = 0;
        Vector2d cStart = Vector2d.Zero, cEnd = Vector2d.Zero;
        int minTicks = 95;
        int maxTicks = 420;
        for (int t = 0; t < maxTicks && !sim.Lost; t++)
        {
            var inp = VillaBots.StepRouteAgent(sim, wps, ref wpIdx, cutChandelier: false, ref cPhase, ref cStart, ref cEnd);
            StepVillaOnce(inp);

            // Step visual figure poses smoothly during the fight
            hunter.Act(sim.Duel);
            hunter.Step(VillaSimulation.Dt, sim.Hunter, sim.HunterVelocity, sim.Aim);
            foreach (var (st, w) in wardens) if (st.Spawn.Room == roomId && st.Ghost.Alive) w.Step(VillaSimulation.Dt, st.Ghost, sim.Hunter);
            foreach (var (st, l) in lurkers) if (st.Spawn.Room == roomId && st.Ghost.Alive) l.Step(VillaSimulation.Dt, st.Ghost, sim.Light.IsLit(st.Ghost.Position));
            furnishing?.Step(VillaSimulation.Dt);

            if (t >= minTicks)
            {
                bool activeWindup = sim.Ghosts.Any(s =>
                    s.Spawn.Room == roomId && s.Ghost.Alive &&
                    s.Ghost.Mood == GhostMood.Windup && s.Ghost.Timer > 0.25 &&
                    (s.Ghost.Position - sim.Hunter).Length < 4.5);
                if (activeWindup) break;
            }
        }

        look = Middle(sim);
        eye.Aim(cam, look);
    }

    private DuelInput ReadPlayerInput()
    {
        var mp = GetViewport().GetMousePosition();
        var aim = Eye.Mouse(cam.ProjectRayOrigin(mp), cam.ProjectRayNormal(mp), sim.Duel);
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
        if (furnishing != null)
        {
            furnishing.Step(dt);
            furnishing.Sync();
        }

        if (tourDir == null && shotFile == null)
        {
            var desiredLook = Middle(sim);
            look += (desiredLook - look) * (1 - Math.Exp(-3.0 * dt));
            eye.Aim(cam, look);
        }

        hunter.Act(sim.Duel);
        hunter.Step(dt, sim.Hunter, sim.HunterVelocity, sim.Aim);
        hunter.Draw();

        double burns = sim.ShutterClosed || sim.Lost || sim.Duel.Sunk ? 0.04 : sim.Low > 0 ? 0.35 : 0.90 + 0.13 * sim.Charge;
        lamp += (burns - lamp) * Math.Min(1.0, dt * 16.0);
        var lPos = MeshBin.ToGodot(sim.Eye, Hunter3D.LanternHeight);
        halo.Position = lPos;
        halo.LightEnergy = (float)(1.8 * lamp + 4.0 * glare);
        cone.Position = lPos;
        cone.LookAt(MeshBin.ToGodot(sim.Eye + sim.Aim * 4.0, 0.35), Vector3.Up);
        cone.LightEnergy = (float)(6.8 * lamp + 12.0 * (sim.Duel.Glaring ? 1.0 : glare));
        rim.Position = MeshBin.ToGodot(sim.Hunter - sim.Aim * 0.4, 1.5);

        // Update ghosts & feed nearest 3 living ghosts + hunter into stone.gdshader cutaway
        var figArray = new Vector3[4];
        figArray[0] = MeshBin.ToGodot(sim.Hunter, 0.85);
        for (int k = 1; k < 4; k++) figArray[k] = new Vector3(0, -100, 0);

        DuelGhost? nearestGhost = null;
        double nearestDistSq = double.PositiveInfinity;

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
        }

        int figSlot = 1;
        foreach (var g in sim.Ghosts.Where(s => s.Ghost.Alive).OrderBy(s => (s.Ghost.Position - sim.Hunter).LengthSquared))
        {
            if (figSlot >= 4) break;
            figArray[figSlot++] = MeshBin.ToGodot(g.Ghost.Position, g.Ghost.Kind == GhostKind.Warden ? 1.1 : 0.7);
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
        if (!showFighters) HideFighters();
        hud.Place = sim.Layout.GetRoom(sim.CurrentRoom).DisplayName;
    }

    /// <summary>For before/after pictures: the room exactly as in the fight, only without the people in it.</summary>
    private void HideFighters()
    {
        hunter.Visible = false;
        foreach (var (_, w) in wardens) w.Visible = false;
        foreach (var (_, l) in lurkers) l.Visible = false;
        effects.Visible = false;
        thrown.Visible = false;
        ghostLight.Visible = false;
        var gone = new Vector3[4];
        for (int k = 0; k < gone.Length; k++) gone[k] = new Vector3(0, -100, 0);
        wallMat.SetShaderParameter("figures", gone);
    }

    private void DrawFloorOverlays()
    {
        sim.RefreshRenderShadows();
        effects.Draw(sim.Duel);
        thrown.Draw();
        darkBin.Clear();
        fxBin.Clear();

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
}
