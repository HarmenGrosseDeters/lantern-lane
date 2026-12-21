using System.Text.Json;
using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;
using Microsoft.JSInterop;

namespace LanternLane.Web;

/// <summary>
/// Blazor WASM bridge around the 8-room Lantern Lane manor simulation.
/// Exposes full gadget controls, Clue Notebook deduction, trap switching, and showcase presets.
/// </summary>
public sealed class GameBridge
{
    private const double FixedDt = 1.0 / 60.0;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly GameSimulation sim;
    private double accumulator;
    private int lastSentNavVersion = -1;
    private long lastSentEventSeq;
    private int runCounter = 1;
    private bool showNavDebug;

    // One-shot latches prevent dropped taps/keypresses on 120 Hz displays (e.g. iPad Pro ProMotion).
    private bool pendingP0Interact, pendingP0Light, pendingP0Uv;
    private bool pendingP1Interact, pendingP1Light, pendingP1Salt, pendingP1CycleTrap, pendingP1Music, pendingP1Trap;

    private void ClearPendingInputs()
    {
        pendingP0Interact = pendingP0Light = pendingP0Uv = false;
        pendingP1Interact = pendingP1Light = pendingP1Salt = pendingP1CycleTrap = pendingP1Music = pendingP1Trap = false;
    }

    public GameBridge()
    {
        sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 2026, shuffleGhost: true);
        sim.SetLanguage(GameLanguage.De);
    }

    [JSInvokable]
    public string SetLanguage(string code)
    {
        GameLanguage lang = GameText.Parse(code);
        sim.SetLanguage(lang);
        lastSentNavVersion = -1; // resend staticData with translated room/door/hiding labels
        return GameText.Code(lang);
    }

    [JSInvokable]
    public void ResetGame()
    {
        runCounter++;
        sim.Reset(newSeed: 2026 + runCounter * 137, shuffle: true, ghostId: "");
        showNavDebug = false;
        lastSentNavVersion = -1;
        lastSentEventSeq = sim.EventSequence;
        accumulator = 0;
        ClearPendingInputs();
    }

    [JSInvokable]
    public bool ToggleNavDebug()
    {
        showNavDebug = !showNavDebug;
        return showNavDebug;
    }

    [JSInvokable]
    public void ToggleClue(string clueName)
    {
        if (Enum.TryParse<ClueType>(clueName, out var clue))
            sim.ToggleNotebookClue(clue);
    }

    [JSInvokable]
    public void SelectTrap(string trapName)
    {
        if (Enum.TryParse<TrapKind>(trapName, out var trap))
            sim.SelectTrap(trap);
    }

    [JSInvokable]
    public void SetBuddyFollow(bool enabled, int leaderId)
    {
        sim.SetBuddyFollow(enabled, leaderId);
    }

    [JSInvokable]
    public void SetDifficulty(string mode)
    {
        sim.SetDifficulty(string.Equals(mode, "detective", StringComparison.OrdinalIgnoreCase)
            ? DifficultyMode.Detective
            : DifficultyMode.Cozy);
    }

    [JSInvokable]
    public string FindPlayerPathJson(int playerId, double worldX, double worldY)
    {
        WorldSnapshot s = sim.BuildSnapshot(includeNavTriangles: false);
        int idx = Math.Clamp(playerId, 0, s.Players.Count - 1);
        Vector2d start = s.Players[idx].Position;
        Vector2d goal = new(worldX, worldY);
        List<Vector2d>? path = sim.NavMesh.FindPath(start, goal, requireExactLocate: false);
        if (path == null || path.Count == 0)
            return JsonSerializer.Serialize(new[] { new[] { worldX, worldY } });
        return JsonSerializer.Serialize(path.Select(p => new[] { p.x, p.y }));
    }

    [JSInvokable]
    public void LoadScenario(string name)
    {
        accumulator = 0;
        lastSentNavVersion = -1;
        ClearPendingInputs();

        switch (name)
        {
            case "uv":
                sim.Reset(2026, shuffle: false, ghostId: "hushmire");
                showNavDebug = false;
                sim.SetPlayerPoseForScenario(0, new Vector2d(17.0, 9.0), new Vector2d(0.0, 1.0), true, mode: LampMode.UvLamp);
                sim.SetPlayerPoseForScenario(1, new Vector2d(27.2, 4.9), new Vector2d(0.3, 0.95), true);
                sim.SetGhostPoseForScenario(new Vector2d(5.8, 4.8), new Vector2d(1.0, 0.0));
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;

            case "emf":
                sim.Reset(3033, shuffle: false, ghostId: "frostbell");
                showNavDebug = false;
                sim.SetGhostPoseForScenario(new Vector2d(17.0, 8.8), Vector2d.AxisX);
                for (int i = 0; i < 65; i++)
                    sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                Vector2d gPos = sim.BuildSnapshot(includeNavTriangles: false).Ghost.Position;
                sim.SetPlayerPoseForScenario(0, new Vector2d(gPos.x - 0.65, gPos.y - 0.2), new Vector2d(0.95, 0.3), true);
                sim.SetPlayerPoseForScenario(1, new Vector2d(27.4, 14.6), new Vector2d(0.9, 0.2), true);
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;

            case "nav":
                sim.Reset(4044, shuffle: false, ghostId: "dustwick");
                showNavDebug = true;
                sim.TryPushCrate("crate_kitchen", new Vector2d(-1, 0));
                foreach (var c in sim.BuildSnapshot(includeNavTriangles: false).Puzzles.TargetBookOrder)
                    sim.TryPressBook(c);
                sim.RepairFuseBox();
                sim.SetDoorBarred("door_hs", true);
                sim.SetGhostPoseForScenario(new Vector2d(26.4, 8.6), new Vector2d(-1, 0));
                sim.SetPlayerPoseForScenario(0, new Vector2d(19.2, 2.6), new Vector2d(-0.2, 0.98), true);
                sim.SetPlayerPoseForScenario(1, new Vector2d(28.2, 5.1), new Vector2d(0.0, 1.0), true);
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;

            case "music":
                sim.Reset(5055, shuffle: false, ghostId: "clatterkin");
                showNavDebug = false;
                sim.SetMusicBox(true, new Vector2d(17.0, 8.2));
                sim.DropSaltLine(new Vector2d(11.6, 9.0), Vector2d.AxisX);
                sim.SetGhostPoseForScenario(new Vector2d(8.4, 9.0), Vector2d.AxisX);
                sim.SetPlayerPoseForScenario(0, new Vector2d(15.6, 4.4), new Vector2d(0.3, 0.95), true);
                sim.SetPlayerPoseForScenario(1, new Vector2d(18.4, 4.4), new Vector2d(-0.2, 0.98), true);
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;

            case "caught":
                sim.Reset(6066, shuffle: false, ghostId: "inkwell");
                showNavDebug = false;
                sim.SelectTrap(TrapKind.PrismLight);
                sim.PlaceTrap(new Vector2d(25.0, 8.6));
                sim.SetGhostPoseForScenario(new Vector2d(24.5, 8.6), Vector2d.AxisX);
                sim.SetPlayerPoseForScenario(0, new Vector2d(23.5, 7.6), new Vector2d(0.8, 0.6), true, mode: LampMode.UvLamp);
                sim.SetPlayerPoseForScenario(1, new Vector2d(26.6, 7.8), new Vector2d(-0.7, 0.6), true);
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;

            default:
                ResetGame();
                break;
        }
        lastSentEventSeq = sim.EventSequence;
    }

    [JSInvokable]
    public string StepFrame(
        double deltaSeconds,
        double p0mx, double p0my, double p0ax, double p0ay, bool p0Interact, bool p0Light, bool p0Uv, bool p0Sneak, bool p0Run,
        double p1mx, double p1my, double p1ax, double p1ay, bool p1Interact, bool p1Light, bool p1Salt, bool p1CycleTrap, bool p1Music, bool p1Run, bool p1Trap = false)
    {
        // Latch one-shot inputs until a fixed 60 Hz simulation step consumes them.
        pendingP0Interact |= p0Interact;
        pendingP0Light |= p0Light;
        pendingP0Uv |= p0Uv;
        pendingP1Interact |= p1Interact;
        pendingP1Light |= p1Light;
        pendingP1Salt |= p1Salt;
        pendingP1CycleTrap |= p1CycleTrap;
        pendingP1Music |= p1Music;
        pendingP1Trap |= p1Trap;

        double clamped = Math.Clamp(deltaSeconds, 0.0, 0.05);
        accumulator += clamped;
        int steps = 0;
        while (accumulator >= FixedDt && steps < 4)
        {
            var p0 = new PlayerInput(
                new Vector2d(p0mx, p0my), new Vector2d(p0ax, p0ay),
                pendingP0Interact, pendingP0Light, pendingP0Uv, p0Sneak, p0Run);
            var p1 = new PlayerInput(
                new Vector2d(p1mx, p1my), new Vector2d(p1ax, p1ay),
                pendingP1Interact, pendingP1Light, false, false, p1Run,
                pendingP1Salt, pendingP1CycleTrap, pendingP1Music, pendingP1Trap);

            ClearPendingInputs();
            sim.Step(FixedDt, p0, p1);
            accumulator -= FixedDt;
            steps++;
        }

        bool needNavTris = sim.NavMesh.BuildVersion != lastSentNavVersion;
        WorldSnapshot s = sim.BuildSnapshot(includeNavTriangles: needNavTris);

        string? newEventKind = null;
        if (sim.EventSequence > lastSentEventSeq && s.RecentEvents.Count > 0)
            newEventKind = s.RecentEvents[^1].Kind;
        lastSentEventSeq = sim.EventSequence;

        object? staticData = null;
        if (needNavTris)
        {
            lastSentNavVersion = s.NavMeshVersion;
            staticData = new
            {
                floorName = s.FloorName,
                width = s.Width,
                height = s.Height,
                safeZone = Box(s.SafeZone),
                recommendedTrapSpot = Pt(s.RecommendedTrapSpot),
                chargingStation = s.ChargingStation.HasValue ? Pt(s.ChargingStation.Value) : null,
                fuseBoxPosition = s.FuseBoxPosition.HasValue ? Pt(s.FuseBoxPosition.Value) : null,
                paintingPosition = s.PaintingPosition.HasValue ? Pt(s.PaintingPosition.Value) : null,
                poweredLights = s.PoweredLights.Select(Pt),
                rooms = s.Rooms.Select(r => new { r.Id, r.DisplayName, r.Theme, bounds = Box(r.Bounds) }),
                walls = s.Walls.Select(w => new { w.Id, w.IsExterior, bounds = Box(w.Bounds) }),
                doors = s.Doors.Select(d => new { d.Id, d.Label, d.Barrable, d.IsSecret, d.RequiresUvUnlock, bounds = Box(d.Bounds) }),
                furniture = s.Furniture.Select(f => new { f.Id, f.Kind, f.BlocksLight, f.BlocksSight, f.BlocksNav, bounds = Box(f.Bounds) }),
                hidingSpots = s.HidingSpots.Select(h => new { h.Id, h.Label, bounds = Box(h.Bounds) }),
                flourPatches = s.FlourPatches.Select(Poly),
                navTriangles = s.NavTriangles.Select(t => new[] { Pt(t.A), Pt(t.B), Pt(t.C) })
            };
        }

        var frame = new
        {
            lang = GameText.Code(sim.Language),
            staticData,
            showNavDebug,
            time = s.ElapsedTime,
            runStatus = s.RunStatus.ToString(),
            scareMeter = s.ScareMeter,
            scareResets = s.ScareResets,
            evidenceCount = s.EvidenceCount,
            saltCharges = s.SaltCharges,
            navMeshVersion = s.NavMeshVersion,
            navMeshTriangleCount = s.NavMeshTriangleCount,
            barredDoorIds = s.BarredDoorIds,
            frozenDoorIds = s.FrozenDoorIds ?? (IReadOnlySet<string>)new HashSet<string>(),
            buddyFollow = sim.BuddyFollowEnabled,
            difficulty = sim.Difficulty == DifficultyMode.Detective ? "detective" : "cozy",
            paintingTiltDeg = s.PaintingTiltDeg,
            eventMessage = s.RecentEvents.Count > 0 ? s.RecentEvents[^1].Message : "",
            eventKind = newEventKind,
            footprints = s.Footprints.Select(f => new
            {
                x = f.Position.x, y = f.Position.y,
                fx = f.Forward.x, fy = f.Forward.y,
                left = f.IsLeft, age = f.Age, maxAge = f.MaxAge, discovered = f.Discovered
            }),
            saltLines = s.SaltLines.Select(sl => new
            {
                x = sl.Position.x, y = sl.Position.y,
                nx = sl.Normal.x, ny = sl.Normal.y,
                disturbed = sl.Disturbed
            }),
            mirrors = s.Mirrors.Select(m => new
            {
                m.Id, m.Label, ax = m.A.x, ay = m.A.y, bx = m.B.x, by = m.B.y,
                cx = m.Center.x, cy = m.Center.y, nx = m.Normal.x, ny = m.Normal.y
            }),
            crates = s.Crates.Select(c => new { c.Id, bounds = Box(c.Bounds) }),
            uvRunes = s.UvRunes.Select(r => new { r.Id, x = r.Position.x, y = r.Position.y, r.Symbol, r.HintText, r.Revealed }),
            books = s.Books.Select(b => new { b.Id, b.ColorName, x = b.Position.x, y = b.Position.y, b.PressedCorrectly }),
            batteries = s.Batteries.Select(b => new { b.Id, x = b.Position.x, y = b.Position.y, b.Collected }),
            musicBox = s.MusicBox == null ? null : new
            {
                x = s.MusicBox.Position.x, y = s.MusicBox.Position.y,
                s.MusicBox.Active, s.MusicBox.Carried,
                noise = Poly(s.MusicBox.NoisePolygon)
            },
            coldCells = s.ColdCells.Select(cc => new { cc.X, cc.Y, cc.HalfSize, cc.Intensity }),
            puzzles = new
            {
                s.Puzzles.FuseRepaired,
                s.Puzzles.PaintingStraightened,
                s.Puzzles.SecretPassageOpen,
                s.Puzzles.UvLockRevealed,
                s.Puzzles.TargetBookOrder,
                s.Puzzles.EnteredBookOrder
            },
            notebook = new
            {
                discovered = s.Notebook.DiscoveredClues.Select(c => c.ToString()),
                @checked = s.Notebook.CheckedClues.Select(c => c.ToString()),
                ruledOut = (s.Notebook.RuledOutClues ?? (IReadOnlySet<ClueType>)new HashSet<ClueType>()).Select(c => c.ToString()),
                candidates = s.Notebook.CandidateGhostIds,
                selectedTrap = s.Notebook.SelectedTrap.ToString(),
                selectedTrapName = GhostCatalog.TrapDisplayName(s.Notebook.SelectedTrap, sim.Language)
            },
            players = s.Players.Select(p => new
            {
                id = p.Id, role = p.Role.ToString(), name = p.Name,
                x = p.Position.x, y = p.Position.y,
                ax = p.Aim.x, ay = p.Aim.y,
                flashlightOn = p.FlashlightOn,
                lampMode = p.LampMode.ToString(),
                battery = p.Battery,
                flickering = p.IsFlickering,
                isHidden = p.IsHidden,
                seenByGhost = p.SeenByGhost,
                sneaking = p.IsSneaking,
                running = p.IsRunning,
                tempC = p.TemperatureC,
                breath = p.BreathVisible,
                emf = p.EmfLevel,
                prompt = p.NearbyPrompt,
                cone = GenPolys(p.LightCone),
                reflected = GenPolys(p.ReflectedCones),
                noise = Poly(p.NoisePolygon)
            }),
            ghost = new
            {
                id = s.Ghost.Id, name = s.Ghost.Name, personality = s.Ghost.Personality,
                x = s.Ghost.Position.x, y = s.Ghost.Position.y,
                fx = s.Ghost.Forward.x, fy = s.Ghost.Forward.y,
                state = s.Ghost.State.ToString(),
                lit = s.Ghost.IsLitByFlashlight,
                lured = sim.GhostLuredByMusic,
                echoAge = s.ElapsedTime - sim.LastEchoTime,
                mirrorLocked = sim.IsMirrorLocked,
                visibility = GenPolys(s.Ghost.VisibilityPolygons),
                path = s.Ghost.CurrentPath.Select(Pt)
            },
            trap = new
            {
                kind = s.Trap.Kind.ToString(),
                name = s.Trap.Name,
                inPhrase = GameText.TrapInPhrase(s.Trap.Kind, sim.Language),
                state = s.Trap.State.ToString(),
                x = s.Trap.Position.x, y = s.Trap.Position.y,
                radius = s.Trap.TriggerRadius
            }
        };

        return JsonSerializer.Serialize(frame, JsonOpts);
    }

    private static object Box(RectBox b) => new { minX = b.MinX, minY = b.MinY, maxX = b.MaxX, maxY = b.MaxY };
    private static double[] Pt(Vector2d p) => new[] { p.x, p.y };

    private static double[][] Poly(Polygon2d poly)
    {
        if (poly.VertexCount < 3) return Array.Empty<double[]>();
        var pts = new double[poly.VertexCount][];
        for (int i = 0; i < poly.VertexCount; i++)
            pts[i] = new[] { poly[i].x, poly[i].y };
        return pts;
    }

    private static object GenPolys(IReadOnlyList<GeneralPolygon2d> polys) =>
        polys.Select(gp => new { outer = Poly(gp.Outer), holes = gp.Holes.Select(Poly) });
}
