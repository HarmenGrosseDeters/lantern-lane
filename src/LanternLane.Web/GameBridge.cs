using System.Text.Json;
using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;
using Microsoft.JSInterop;

namespace LanternLane.Web;

/// <summary>
/// Thin Blazor WASM bridge around LanternLane.Core.GameSimulation.
/// Sends static villa/navmesh geometry only when the navmesh version changes, and compact
/// dynamic frame snapshots every animation frame for smooth 60 FPS Canvas 2D rendering.
/// </summary>
public sealed class GameBridge
{
    private const double FixedDt = 1.0 / 60.0;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly GameSimulation sim = new();
    private double accumulator;
    private int lastSentNavVersion = -1;
    private int lastSentEventCount;
    private bool showNavDebug;

    [JSInvokable]
    public void ResetGame()
    {
        sim.Reset();
        showNavDebug = false;
        lastSentNavVersion = -1;
        lastSentEventCount = 0;
        accumulator = 0;
    }

    [JSInvokable]
    public bool ToggleNavDebug()
    {
        showNavDebug = !showNavDebug;
        return showNavDebug;
    }

    [JSInvokable]
    public bool SetNavDebug(bool enabled)
    {
        showNavDebug = enabled;
        return showNavDebug;
    }

    [JSInvokable]
    public void LoadScenario(string name)
    {
        sim.Reset();
        accumulator = 0;
        lastSentNavVersion = -1;
        lastSentEventCount = 0;

        switch (name)
        {
            case "flour":
                showNavDebug = false;
                sim.SetGhostPoseForScenario(new Vector2d(3.2, 9.3), Vector2d.AxisX);
                for (int i = 0; i < 95; i++)
                    sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                sim.SetPlayerPoseForScenario(0, new Vector2d(1.6, 9.3), new Vector2d(0.98, 0.14), true);
                sim.SetPlayerPoseForScenario(1, new Vector2d(12.0, 8.6), new Vector2d(0.0, 1.0), true);
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;

            case "hide":
                showNavDebug = false;
                sim.SetGhostPoseForScenario(new Vector2d(4.4, 3.3), new Vector2d(-1.0, 0.0));
                sim.SetPlayerPoseForScenario(0, sim.Floor.HidingSpots[0].Bounds.Center, Vector2d.AxisX, true, hidden: true, spotId: "hide_wardrobe");
                sim.SetPlayerPoseForScenario(1, new Vector2d(11.8, 5.2), new Vector2d(-0.9, -0.2), true);
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;

            case "nav":
                showNavDebug = true;
                sim.SetGhostPoseForScenario(new Vector2d(19.8, 9.5), new Vector2d(0.0, -1.0));
                sim.SetPlayerPoseForScenario(0, new Vector2d(13.8, 2.5), new Vector2d(-0.3, 0.95), true);
                sim.SetPlayerPoseForScenario(1, new Vector2d(19.8, 6.2), new Vector2d(0.0, 1.0), true);
                sim.SetDoorBarred("door_hs", true);
                break;

            case "caught":
                showNavDebug = false;
                sim.PlaceTrap(new Vector2d(18.0, 9.8));
                sim.SetGhostPoseForScenario(new Vector2d(17.5, 9.8), Vector2d.AxisX);
                sim.SetPlayerPoseForScenario(0, new Vector2d(16.6, 8.8), new Vector2d(0.8, 0.6), true);
                sim.SetPlayerPoseForScenario(1, new Vector2d(19.8, 8.8), new Vector2d(-0.7, 0.7), true);
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;

            default:
                showNavDebug = false;
                break;
        }
    }

    [JSInvokable]
    public string StepFrame(
        double deltaSeconds,
        double p0mx, double p0my, double p0ax, double p0ay, bool p0Interact, bool p0Light,
        double p1mx, double p1my, double p1ax, double p1ay, bool p1Interact, bool p1Light)
    {
        var p0 = new PlayerInput(new Vector2d(p0mx, p0my), new Vector2d(p0ax, p0ay), p0Interact, p0Light);
        var p1 = new PlayerInput(new Vector2d(p1mx, p1my), new Vector2d(p1ax, p1ay), p1Interact, p1Light);

        double clamped = Math.Clamp(deltaSeconds, 0.0, 0.05);
        accumulator += clamped;
        int steps = 0;
        while (accumulator >= FixedDt && steps < 4)
        {
            sim.Step(FixedDt, p0, p1);
            p0 = p0 with { InteractPressed = false, ToggleFlashlightPressed = false };
            p1 = p1 with { InteractPressed = false, ToggleFlashlightPressed = false };
            accumulator -= FixedDt;
            steps++;
        }

        WorldSnapshot s = sim.BuildSnapshot();
        string? newEventKind = null;
        if (s.RecentEvents.Count > lastSentEventCount && s.RecentEvents.Count > 0)
            newEventKind = s.RecentEvents[^1].Kind;
        lastSentEventCount = s.RecentEvents.Count;

        object? staticData = null;
        if (s.NavMeshVersion != lastSentNavVersion)
        {
            lastSentNavVersion = s.NavMeshVersion;
            staticData = new
            {
                floorName = s.FloorName,
                width = s.Width,
                height = s.Height,
                safeZone = Box(s.SafeZone),
                recommendedTrapSpot = Pt(s.RecommendedTrapSpot),
                rooms = s.Rooms.Select(r => new { r.Id, r.DisplayName, r.Theme, bounds = Box(r.Bounds) }),
                walls = s.Walls.Select(w => new { w.Id, w.IsExterior, bounds = Box(w.Bounds) }),
                doors = s.Doors.Select(d => new { d.Id, d.Label, d.Barrable, bounds = Box(d.Bounds) }),
                furniture = s.Furniture.Select(f => new { f.Id, f.Kind, f.BlocksLight, f.BlocksSight, f.BlocksNav, bounds = Box(f.Bounds) }),
                hidingSpots = s.HidingSpots.Select(h => new { h.Id, h.Label, bounds = Box(h.Bounds) }),
                flourPatches = s.FlourPatches.Select(Poly),
                navTriangles = s.NavTriangles.Select(t => new[] { Pt(t.A), Pt(t.B), Pt(t.C) })
            };
        }

        var frame = new
        {
            staticData,
            showNavDebug,
            time = s.ElapsedTime,
            runStatus = s.RunStatus.ToString(),
            scareMeter = s.ScareMeter,
            scareResets = s.ScareResets,
            evidenceCount = s.EvidenceCount,
            navMeshVersion = s.NavMeshVersion,
            navMeshTriangleCount = s.NavMeshTriangleCount,
            barredDoorIds = s.BarredDoorIds,
            eventMessage = s.RecentEvents.Count > 0 ? s.RecentEvents[^1].Message : "",
            eventKind = newEventKind,
            footprints = s.Footprints.Select(f => new
            {
                x = f.Position.x, y = f.Position.y,
                fx = f.Forward.x, fy = f.Forward.y,
                left = f.IsLeft,
                age = f.Age,
                maxAge = f.MaxAge,
                discovered = f.Discovered
            }),
            players = s.Players.Select(p => new
            {
                id = p.Id,
                role = p.Role.ToString(),
                name = p.Name,
                x = p.Position.x, y = p.Position.y,
                ax = p.Aim.x, ay = p.Aim.y,
                flashlightOn = p.FlashlightOn,
                isHidden = p.IsHidden,
                seenByGhost = p.SeenByGhost,
                prompt = p.NearbyPrompt,
                cone = GenPolys(p.LightCone)
            }),
            ghost = new
            {
                name = s.Ghost.Name,
                x = s.Ghost.Position.x, y = s.Ghost.Position.y,
                fx = s.Ghost.Forward.x, fy = s.Ghost.Forward.y,
                state = s.Ghost.State.ToString(),
                lit = s.Ghost.IsLitByFlashlight,
                visibility = GenPolys(s.Ghost.VisibilityPolygons),
                path = s.Ghost.CurrentPath.Select(Pt)
            },
            trap = new
            {
                name = s.Trap.Name,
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
        var pts = new double[poly.VertexCount][];
        for (int i = 0; i < poly.VertexCount; i++)
            pts[i] = new[] { poly[i].x, poly[i].y };
        return pts;
    }

    private static object GenPolys(IReadOnlyList<GeneralPolygon2d> polys) =>
        polys.Select(gp => new
        {
            outer = Poly(gp.Outer),
            holes = gp.Holes.Select(Poly)
        });
}
