using g3;
using LanternLane.Core.Geometry;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;

namespace LanternLane.Core.Simulation;

/// <summary>
/// Headless, deterministic simulation for Lantern Lane.
/// Zero engine/Godot dependencies; advances at fixed timesteps and produces read-only WorldSnapshots.
/// </summary>
public sealed class GameSimulation
{
    public const double PlayerRadius = 0.36;
    public const double GhostRadius = 0.40;
    public const double PlayerSpeed = 3.6;
    public const double GhostPatrolSpeed = 1.95;
    public const double GhostChaseSpeed = 2.65;
    public const double GhostSightRange = 6.2;
    public const double InteractRange = 1.45;
    public const double TrapTriggerRadius = 1.15;
    public const double LighterConeRange = 7.8;
    public const double LighterConeHalfAngle = 28.0 * Math.PI / 180.0;
    public const double TinkererConeRange = 5.2;
    public const double TinkererConeHalfAngle = 36.0 * Math.PI / 180.0;
    public const double ScareFillPerSecond = 0.38;
    public const double ScareDecayPerSecond = 0.14;
    public const double NavClearance = 0.28;

    private readonly FloorPlan floor;
    private readonly int seed;
    private readonly HashSet<string> barredDoorIds = new(StringComparer.Ordinal);
    private readonly List<RectBox> extraObstacles = new();
    private readonly List<Polygon2d> hidingPolys;
    private readonly FlourField flour;
    private readonly List<SimEvent> recentEvents = new();

    private List<Polygon2d> lightOccluders = new();
    private List<Polygon2d> sightOccluders = new();
    private List<RectBox> solidColliders = new();
    private NavMesh2d navMesh = null!;
    private int navBuildVersion;

    private readonly PlayerState[] players = new PlayerState[2];
    private Vector2d ghostPos;
    private Vector2d ghostForward = Vector2d.AxisX;
    private GhostState ghostState = GhostState.Patrol;
    private bool ghostLit;
    private List<GeneralPolygon2d> ghostVisibility = new();
    private List<Vector2d> ghostPath = new();
    private int patrolIndex;
    private double ghostRepathTimer;

    private TrapState trapState = TrapState.Carried;
    private Vector2d trapPos;
    private RunStatus runStatus = RunStatus.Playing;
    private double scareMeter;
    private int scareResets;
    private double elapsedTime;

    public FloorPlan Floor => floor;
    public NavMesh2d NavMesh => navMesh;
    public int Seed => seed;
    public RunStatus Status => runStatus;
    public double ScareMeter => scareMeter;
    public int ScareResets => scareResets;
    public Vector2d GhostPosition => ghostPos;
    public GhostState CurrentGhostState => ghostState;
    public IReadOnlyList<Vector2d> GhostPath => ghostPath;
    public IReadOnlySet<string> BarredDoorIds => barredDoorIds;

    public GameSimulation(FloorPlan? floorPlan = null, int seed = 1401)
    {
        floor = floorPlan ?? VillaLayout.CreateLanternLane14();
        this.seed = seed;
        hidingPolys = floor.CollectHidingPolygons();
        flour = new FlourField(floor.FlourPatches.Select(p => p.ToPolygonCCW()));

        Reset();
    }

    public void Reset()
    {
        barredDoorIds.Clear();
        extraObstacles.Clear();
        recentEvents.Clear();
        flour.Reset();

        elapsedTime = 0.0;
        scareMeter = 0.0;
        scareResets = 0;
        runStatus = RunStatus.Playing;

        players[0] = new PlayerState
        {
            Id = 0,
            Role = PlayerRole.Lighter,
            Name = "Lighter",
            Position = floor.LighterSpawn,
            Aim = new Vector2d(-0.7, 0.7).Normalized,
            FlashlightOn = true
        };

        players[1] = new PlayerState
        {
            Id = 1,
            Role = PlayerRole.Tinkerer,
            Name = "Tinkerer",
            Position = floor.TinkererSpawn,
            Aim = new Vector2d(0.4, 0.9).Normalized,
            FlashlightOn = true
        };

        ghostPos = floor.GhostSpawn;
        ghostForward = Vector2d.AxisX;
        ghostState = GhostState.Patrol;
        ghostLit = false;
        patrolIndex = 1 % Math.Max(1, floor.PatrolWaypoints.Count);
        ghostRepathTimer = 0.0;

        trapState = TrapState.Carried;
        trapPos = players[1].Position;

        RebuildGeometry(initialBuild: true);
        RecomputeVisibilityAndLight();
        ComputeGhostPathToCurrentPatrol();
        PushEvent("info", "Explore Lantern Lane No. 14 and trap the Dustwick.", floor.SafeZone.Center);
    }

    public void SetDoorBarred(string doorId, bool barred)
    {
        bool changed = barred ? barredDoorIds.Add(doorId) : barredDoorIds.Remove(doorId);
        if (!changed) return;

        RebuildGeometry(initialBuild: false);
        PushEvent("door", barred ? $"Barred {DoorLabel(doorId)} — navmesh rebuilt." : $"Unbarred {DoorLabel(doorId)}.", GetDoorCenter(doorId));
        if (ghostState != GhostState.Trapped)
            ComputeGhostPathToCurrentPatrol();
    }

    public bool ToggleDoorBarred(string doorId)
    {
        bool next = !barredDoorIds.Contains(doorId);
        SetDoorBarred(doorId, next);
        return next;
    }

    public void AddBlockingObstacle(RectBox box)
    {
        extraObstacles.Add(box);
        RebuildGeometry(initialBuild: false);
        if (ghostState != GhostState.Trapped)
            ComputeGhostPathToCurrentPatrol();
    }

    public void PlaceTrap(Vector2d pos)
    {
        trapState = TrapState.Armed;
        trapPos = pos;
        PushEvent("trap", "Bell-Net Trap armed!", pos);
    }

    public void PickupTrap()
    {
        trapState = TrapState.Carried;
        trapPos = players[1].Position;
        PushEvent("trap", "Bell-Net Trap picked up.", trapPos);
    }

    public void SetPlayerPoseForScenario(int playerId, Vector2d pos, Vector2d aim, bool flashlightOn, bool hidden = false, string? spotId = null)
    {
        PlayerState p = players[playerId];
        p.Position = pos;
        p.Aim = GeometryHelpers.NormalizeOrFallback(aim, p.Aim);
        p.FlashlightOn = flashlightOn;
        p.IsHidden = hidden;
        p.HiddenInSpotId = hidden ? spotId : null;
        RecomputeVisibilityAndLight();
    }

    public void SetGhostPoseForScenario(Vector2d pos, Vector2d forward)
    {
        ghostPos = pos;
        ghostForward = GeometryHelpers.NormalizeOrFallback(forward, ghostForward);
        RecomputeVisibilityAndLight();
        ComputeGhostPathToCurrentPatrol();
    }

    public void Step(double dt, PlayerInput p0Input, PlayerInput p1Input)
    {
        if (dt <= 0 || !double.IsFinite(dt))
            return;

        elapsedTime += dt;
        TrimEvents();

        if (runStatus == RunStatus.Caught)
        {
            RecomputeVisibilityAndLight();
            return;
        }

        UpdatePlayer(players[0], p0Input, dt);
        UpdatePlayer(players[1], p1Input, dt);

        if (trapState == TrapState.Carried)
            trapPos = players[1].Position;

        UpdateGhost(dt);
        RecomputeVisibilityAndLight();

        // Update flour footprints and detect newly illuminated prints.
        var cones = new IReadOnlyList<GeneralPolygon2d>[] { players[0].LightCone, players[1].LightCone };
        int beforeEvidence = flour.Footprints.Count(f => f.Discovered);
        flour.UpdateGhost(ghostPos, ghostForward, dt, cones);
        int afterEvidence = flour.Footprints.Count(f => f.Discovered);
        if (afterEvidence > beforeEvidence && beforeEvidence == 0)
            PushEvent("clue", "Flour footprints lit! Follow the Dustwick's trail.", ghostPos);

        // Check ghost visibility against both players (excluding safe zone & hiding spots).
        bool anySeen = false;
        for (int i = 0; i < players.Length; i++)
        {
            PlayerState p = players[i];
            bool inSafe = floor.SafeZone.Contains(p.Position);
            bool seen = !inSafe && !p.IsHidden && GeometryHelpers.Contains(ghostVisibility, p.Position);
            p.SeenByGhost = seen;
            anySeen |= seen;
        }

        ghostState = anySeen ? GhostState.Spotted : GhostState.Patrol;

        if (anySeen)
        {
            scareMeter = Math.Min(1.0, scareMeter + ScareFillPerSecond * dt);
            if (scareMeter >= 1.0)
            {
                TriggerScareReset();
            }
        }
        else
        {
            scareMeter = Math.Max(0.0, scareMeter - ScareDecayPerSecond * dt);
        }

        // Check trap capture!
        if (trapState == TrapState.Armed && ghostPos.Distance(trapPos) <= TrapTriggerRadius)
        {
            trapState = TrapState.Triggered;
            ghostState = GhostState.Trapped;
            runStatus = RunStatus.Caught;
            ghostPath.Clear();
            foreach (var p in players)
                p.SeenByGhost = false;
            PushEvent("caught", "The Dustwick is caught in the Bell-Net Trap!", trapPos);
        }
    }

    private void TriggerScareReset()
    {
        scareMeter = 0.0;
        scareResets++;
        ghostState = GhostState.Patrol;

        players[0].Position = floor.LighterSpawn;
        players[0].IsHidden = false;
        players[0].HiddenInSpotId = null;
        players[0].SeenByGhost = false;

        players[1].Position = floor.TinkererSpawn;
        players[1].IsHidden = false;
        players[1].HiddenInSpotId = null;
        players[1].SeenByGhost = false;

        // Evidence (discovered footprints) is intentionally kept — no game over!
        PushEvent("scare", "Too spooky! Back to the Front Hallway — clues kept.", floor.SafeZone.Center);
        ComputeGhostPathToCurrentPatrol();
    }

    private void UpdatePlayer(PlayerState p, PlayerInput input, double dt)
    {
        if (input.ToggleFlashlightPressed)
            p.FlashlightOn = !p.FlashlightOn;

        if (input.Aim.LengthSquared > 0.04)
            p.Aim = GeometryHelpers.NormalizeOrFallback(input.Aim, p.Aim);

        if (!p.IsHidden && input.Move.LengthSquared > 0.0001)
        {
            Vector2d move = input.Move;
            if (move.LengthSquared > 1.0)
                move = move.Normalized;
            if (input.Aim.LengthSquared <= 0.04)
                p.Aim = move.Normalized;

            Vector2d next = p.Position + move * (PlayerSpeed * dt);
            next = ResolveEntityCollisions(next, PlayerRadius);
            p.Position = next;
        }

        p.NearbyPrompt = ComputePrompt(p);

        if (input.InteractPressed)
            HandleInteract(p);
    }

    private string? ComputePrompt(PlayerState p)
    {
        if (p.IsHidden)
            return "[A] Leave hiding spot";

        foreach (var spot in floor.HidingSpots)
        {
            if (spot.Bounds.Center.Distance(p.Position) <= InteractRange + 0.35)
                return $"[A] Hide in {spot.Label}";
        }

        foreach (var door in floor.Doors)
        {
            if (door.Barrable && door.InteractPoint.Distance(p.Position) <= InteractRange)
                return barredDoorIds.Contains(door.Id) ? $"[A] Unbar {door.Label}" : $"[A] Bar {door.Label}";
        }

        if (p.Role == PlayerRole.Tinkerer)
        {
            if (trapState == TrapState.Armed && trapPos.Distance(p.Position) <= InteractRange)
                return "[A] Pick up Bell-Net Trap";
            if (trapState == TrapState.Carried && !floor.SafeZone.Contains(p.Position))
                return "[A] Set Bell-Net Trap";
        }

        return null;
    }

    private void HandleInteract(PlayerState p)
    {
        if (p.IsHidden)
        {
            HidingSpotDef? spot = floor.HidingSpots.FirstOrDefault(s => s.Id == p.HiddenInSpotId);
            p.IsHidden = false;
            p.HiddenInSpotId = null;
            if (spot != null)
                p.Position = spot.ExitPoint;
            return;
        }

        // Priority 1: Hiding spots
        HidingSpotDef? nearestSpot = floor.HidingSpots
            .Where(s => s.Bounds.Center.Distance(p.Position) <= InteractRange + 0.35)
            .OrderBy(s => s.Bounds.Center.DistanceSquared(p.Position))
            .FirstOrDefault();
        if (nearestSpot != null)
        {
            p.IsHidden = true;
            p.HiddenInSpotId = nearestSpot.Id;
            p.Position = nearestSpot.Bounds.Center;
            p.SeenByGhost = false;
            PushEvent("hide", $"{p.Name} hid in {nearestSpot.Label}.", nearestSpot.Bounds.Center);
            return;
        }

        // Priority 2: Barrable doors (triggers live CDT navmesh rebuild!)
        DoorDef? nearestDoor = floor.Doors
            .Where(d => d.Barrable && d.InteractPoint.Distance(p.Position) <= InteractRange)
            .OrderBy(d => d.InteractPoint.DistanceSquared(p.Position))
            .FirstOrDefault();
        if (nearestDoor != null)
        {
            ToggleDoorBarred(nearestDoor.Id);
            return;
        }

        // Priority 3: Tinkerer's Bell-Net Trap
        if (p.Role == PlayerRole.Tinkerer)
        {
            if (trapState == TrapState.Armed && trapPos.Distance(p.Position) <= InteractRange)
                PickupTrap();
            else if (trapState == TrapState.Carried && !floor.SafeZone.Contains(p.Position))
                PlaceTrap(p.Position);
        }
    }

    private void UpdateGhost(double dt)
    {
        ghostRepathTimer -= dt;

        // Pick target: chase closest seen player, otherwise follow patrol loop.
        PlayerState? seenPlayer = players
            .Where(p => p.SeenByGhost && !p.IsHidden && !floor.SafeZone.Contains(p.Position))
            .OrderBy(p => p.Position.DistanceSquared(ghostPos))
            .FirstOrDefault();

        double speed = seenPlayer != null ? GhostChaseSpeed : GhostPatrolSpeed;

        if (seenPlayer != null && ghostRepathTimer <= 0.0)
        {
            List<Vector2d>? chasePath = navMesh.FindPath(ghostPos, seenPlayer.Position, requireExactLocate: false);
            if (chasePath != null && chasePath.Count > 1)
                ghostPath = chasePath;
            ghostRepathTimer = 0.25;
        }
        else if (ghostPath.Count <= 1 || ghostRepathTimer <= 0.0 && seenPlayer == null && ghostPath.Count == 0)
        {
            AdvancePatrolTarget();
        }

        // Move along current smoothed CDT waypoints.
        double remainingMove = speed * dt;
        while (remainingMove > 1e-6 && ghostPath.Count > 0)
        {
            Vector2d target = ghostPath[0];
            Vector2d delta = target - ghostPos;
            double dist = delta.Length;
            if (dist <= 0.12)
            {
                ghostPath.RemoveAt(0);
                continue;
            }

            Vector2d dir = delta / dist;
            ghostForward = dir;
            double step = Math.Min(remainingMove, dist);
            Vector2d next = ghostPos + dir * step;
            ghostPos = ResolveEntityCollisions(next, GhostRadius);
            remainingMove -= step;
        }

        if (seenPlayer == null && ghostPath.Count == 0)
            AdvancePatrolTarget();
    }

    private void AdvancePatrolTarget()
    {
        if (floor.PatrolWaypoints.Count == 0)
            return;

        // Try waypoints starting at patrolIndex until one is reachable after any door barring.
        for (int attempt = 0; attempt < floor.PatrolWaypoints.Count; attempt++)
        {
            int idx = (patrolIndex + attempt) % floor.PatrolWaypoints.Count;
            Vector2d wp = floor.PatrolWaypoints[idx];
            if (wp.Distance(ghostPos) < 0.4)
                continue;

            List<Vector2d>? path = navMesh.FindPath(ghostPos, wp, requireExactLocate: false);
            if (path != null && path.Count > 1)
            {
                ghostPath = path;
                patrolIndex = (idx + 1) % floor.PatrolWaypoints.Count;
                ghostRepathTimer = 2.0;
                return;
            }
        }

        ghostPath.Clear();
        ghostRepathTimer = 0.5;
    }

    private void ComputeGhostPathToCurrentPatrol()
    {
        if (floor.PatrolWaypoints.Count == 0)
        {
            ghostPath.Clear();
            return;
        }

        Vector2d wp = floor.PatrolWaypoints[patrolIndex % floor.PatrolWaypoints.Count];
        List<Vector2d>? path = navMesh.FindPath(ghostPos, wp, requireExactLocate: false);
        ghostPath = path ?? new List<Vector2d>();
        if (ghostPath.Count == 0)
            AdvancePatrolTarget();
    }

    private void RebuildGeometry(bool initialBuild)
    {
        lightOccluders = floor.CollectLightOccluders(barredDoorIds);
        sightOccluders = floor.CollectSightOccluders(barredDoorIds);
        solidColliders = floor.CollectSolidColliders(barredDoorIds, extraObstacles);

        var navObstacles = floor.CollectNavObstacles(barredDoorIds, extraObstacles);
        navBuildVersion++;
        navMesh = NavMesh2d.Build(
            floor.WalkableBounds.ToPolygonCCW(),
            navObstacles,
            clearance: NavClearance,
            buildVersion: navBuildVersion);

        if (!initialBuild)
            RecomputeVisibilityAndLight();
    }

    private void RecomputeVisibilityAndLight()
    {
        for (int i = 0; i < players.Length; i++)
        {
            PlayerState p = players[i];
            double range = p.Role == PlayerRole.Lighter ? LighterConeRange : TinkererConeRange;
            double halfAngle = p.Role == PlayerRole.Lighter ? LighterConeHalfAngle : TinkererConeHalfAngle;
            p.LightCone = LightConeBuilder.ComputeClippedCone(
                p.Position,
                p.Aim,
                range,
                halfAngle,
                lightOccluders,
                enabled: p.FlashlightOn && !p.IsHidden);
        }

        ghostVisibility = VisibilityPolygon2d.ComputeWithHidingCutouts(
            ghostPos,
            sightOccluders,
            hidingPolys,
            GhostSightRange);

        ghostLit =
            LightConeBuilder.IsPointLit(players[0].LightCone, ghostPos) ||
            LightConeBuilder.IsPointLit(players[1].LightCone, ghostPos);
    }

    private Vector2d ResolveEntityCollisions(Vector2d candidate, double radius)
    {
        Vector2d pos = GeometryHelpers.ClampInsideBounds(
            candidate,
            floor.WalkableBounds.MinX + radius,
            floor.WalkableBounds.MinY + radius,
            floor.WalkableBounds.MaxX - radius,
            floor.WalkableBounds.MaxY - radius);

        for (int iter = 0; iter < 3; iter++)
        {
            for (int i = 0; i < solidColliders.Count; i++)
            {
                RectBox r = solidColliders[i];
                if (GeometryHelpers.CircleOverlapsRect(pos, radius, r.MinX, r.MinY, r.MaxX, r.MaxY))
                    pos = GeometryHelpers.ResolveCircleOutOfRect(pos, radius, r.MinX, r.MinY, r.MaxX, r.MaxY);
            }
        }
        return pos;
    }

    private string DoorLabel(string doorId) =>
        floor.Doors.FirstOrDefault(d => d.Id == doorId)?.Label ?? doorId;

    private Vector2d GetDoorCenter(string doorId) =>
        floor.Doors.FirstOrDefault(d => d.Id == doorId)?.InteractPoint ?? floor.SafeZone.Center;

    private void PushEvent(string kind, string message, Vector2d pos)
    {
        recentEvents.Add(new SimEvent(kind, message, pos, elapsedTime));
        if (recentEvents.Count > 10)
            recentEvents.RemoveAt(0);
    }

    private void TrimEvents()
    {
        const double maxEventAge = 7.0;
        recentEvents.RemoveAll(e => elapsedTime - e.Time > maxEventAge);
    }

    public WorldSnapshot BuildSnapshot()
    {
        var tris = new List<NavTriangleView>(navMesh.TriangleCount);
        for (int t = 0; t < navMesh.TriangleCount; t++)
        {
            Index3i tri = navMesh.Mesh.Triangles[t];
            tris.Add(new NavTriangleView(
                navMesh.Mesh.Vertices[tri.a],
                navMesh.Mesh.Vertices[tri.b],
                navMesh.Mesh.Vertices[tri.c]));
        }

        var playerSnaps = players.Select(p => new PlayerSnapshot(
            p.Id,
            p.Role,
            p.Name,
            p.Position,
            p.Aim,
            p.FlashlightOn,
            p.IsHidden,
            p.HiddenInSpotId,
            p.SeenByGhost,
            p.LightCone.ToList(),
            p.NearbyPrompt)).ToList();

        var ghostSnap = new GhostSnapshot(
            "Dustwick",
            ghostPos,
            ghostForward,
            ghostState,
            ghostLit,
            ghostVisibility.ToList(),
            ghostPath.ToList());

        return new WorldSnapshot(
            floor.Name,
            floor.Width,
            floor.Height,
            elapsedTime,
            runStatus,
            scareMeter,
            scareResets,
            flour.Footprints.Count(f => f.Discovered),
            navMesh.BuildVersion,
            navMesh.TriangleCount,
            floor.SafeZone,
            floor.RecommendedTrapSpot,
            floor.Rooms,
            floor.Walls,
            floor.Doors,
            new HashSet<string>(barredDoorIds, StringComparer.Ordinal),
            floor.Furniture,
            floor.HidingSpots,
            flour.Patches,
            flour.Footprints.ToList(),
            playerSnaps,
            ghostSnap,
            new TrapSnapshot("Bell-Net Trap", trapState, trapPos, TrapTriggerRadius),
            tris,
            recentEvents.ToList());
    }
}
