using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Core.Villa;

public enum VillaRoute
{
    WestRouteA, // EntranceHall -> Conservatory -> Library -> HouseChapel -> Shortcut -> KuesterDoor
    EastRouteB  // EntranceHall -> Kitchen -> Gallery -> HouseChapel -> Shortcut -> KuesterDoor
}

public sealed record VillaBotResult(
    bool Won,
    bool Lost,
    bool Stuck,
    double ElapsedSeconds,
    double HunterHp,
    bool ShortcutOpened,
    bool ChandelierCut,
    IReadOnlyCollection<VillaRoomId> VisitedRooms);

/// <summary>
/// Practice players for the 60 x 40 m Villa:
/// - <see cref="RunIdle"/>: stands still and never wins.
/// - <see cref="RunRoute"/>: navigates either Route A (West) or Route B (East) via <see cref="NavMeshPath2d"/>,
///   fights room ghosts using dodge/parry/cut/strike, unlatches the behind-only shortcut, and reaches the Door to the Kuester.
/// </summary>
public static class VillaBots
{
    public static VillaBotResult RunIdle(uint seed = 1, double maxSeconds = 45.0, VillaLightMode mode = VillaLightMode.TwoLights)
    {
        var sim = new VillaSimulation(seed: seed, lightMode: mode);
        int ticks = (int)(maxSeconds / VillaSimulation.Dt);
        for (int i = 0; i < ticks && !sim.Won && !sim.Lost; i++)
            sim.Step(new DuelInput(Vector2d.Zero, sim.Hunter + new Vector2d(0, 2)));

        return new VillaBotResult(
            sim.Won,
            sim.Lost,
            Stuck: false,
            sim.Time,
            sim.HunterHp,
            sim.ShortcutOpen,
            !sim.ChandelierIntact,
            sim.VisitedRooms.ToList());
    }

    public static VillaBotResult RunRoute(
        VillaRoute route,
        uint seed = 1,
        double maxSeconds = 260.0,
        VillaLightMode mode = VillaLightMode.TwoLights,
        bool cutChandelier = true,
        bool computeDarkPolygons = false)
    {
        var sim = new VillaSimulation(seed: seed, lightMode: mode);
        var waypoints = BuildWaypoints(route, sim.Layout);
        int wpIndex = 0;
        int ticks = (int)(maxSeconds / VillaSimulation.Dt);

        Vector2d lastProgressPos = sim.Hunter;
        double stuckTimer = 0;
        bool stuck = false;
        int cutPhase = 0;
        Vector2d cutStart = Vector2d.Zero;
        Vector2d cutEnd = Vector2d.Zero;

        for (int t = 0; t < ticks && !sim.Won && !sim.Lost; t++)
        {
            var input = Decide(sim, waypoints, ref wpIndex, cutChandelier, ref cutPhase, ref cutStart, ref cutEnd);
            sim.Step(input, computeDarkPolygons: computeDarkPolygons);

            // Detect genuine navigation lockups (ignore active combat exchanges)
            bool fightingNearby = sim.Ghosts.Any(g => g.Awake && g.Ghost.Alive && (g.Ghost.Position - sim.Hunter).Length < 5.5);
            if ((sim.Hunter - lastProgressPos).Length > 0.65 || fightingNearby)
            {
                lastProgressPos = sim.Hunter;
                stuckTimer = 0;
            }
            else
            {
                stuckTimer += VillaSimulation.Dt;
                if (stuckTimer > 8.0)
                {
                    stuck = true;
                    break;
                }
            }
        }

        return new VillaBotResult(
            sim.Won,
            sim.Lost,
            stuck,
            sim.Time,
            sim.HunterHp,
            sim.ShortcutOpen,
            !sim.ChandelierIntact,
            sim.VisitedRooms.ToList());
    }

    public static DuelInput StepRouteAgent(
        VillaSimulation sim,
        IReadOnlyList<Vector2d> waypoints,
        ref int wpIndex,
        bool cutChandelier,
        ref int cutPhase,
        ref Vector2d cutStart,
        ref Vector2d cutEnd) =>
        Decide(sim, waypoints, ref wpIndex, cutChandelier, ref cutPhase, ref cutStart, ref cutEnd);

    public static IReadOnlyList<Vector2d> BuildWaypoints(VillaRoute route, VillaLayout layout)
    {
        if (route == VillaRoute.WestRouteA)
        {
            return new[]
            {
                new Vector2d(30.0, 14.5), // Entrance Hall center
                new Vector2d(19.5, 14.6), // West doorway
                new Vector2d(10.0, 10.0), // Conservatory center
                new Vector2d(9.8, 19.5),  // Conservatory -> Library doorway
                new Vector2d(9.8, 29.0),  // Library nave
                new Vector2d(19.5, 33.6), // Library -> House Chapel doorway
                layout.ShortcutLatchPos,  // Unlatch behind-only shortcut from Chapel side
                new Vector2d(30.0, 34.0), // Chapel combat center
                layout.KuesterDoorPos     // Door to the Kuester
            };
        }

        return new[]
        {
            new Vector2d(30.0, 14.5), // Entrance Hall center
            new Vector2d(40.5, 14.6), // East doorway
            new Vector2d(50.2, 10.0), // Kitchen center
            new Vector2d(50.2, 19.5), // Kitchen -> Gallery doorway
            new Vector2d(50.0, 30.0), // Gallery center
            new Vector2d(40.5, 33.6), // Gallery -> House Chapel doorway
            layout.ShortcutLatchPos,  // Unlatch behind-only shortcut from Chapel side
            new Vector2d(30.0, 34.0), // Chapel combat center
            layout.KuesterDoorPos     // Door to the Kuester
        };
    }

    private static DuelInput Decide(
        VillaSimulation sim,
        IReadOnlyList<Vector2d> waypoints,
        ref int wpIndex,
        bool cutChandelier,
        ref int cutPhase,
        ref Vector2d cutStart,
        ref Vector2d cutEnd)
    {
        // Highest priority: parry or dodge any incoming enemy blow (including mid-leap Lurkers)
        var threat = sim.Ghosts
            .Where(s => s.Awake && s.Ghost.Alive &&
                        ((s.Ghost.Mood == GhostMood.Windup && s.Ghost.Attack != null) ||
                         (s.Ghost.Mood == GhostMood.Attack && s.Ghost.Attack?.Shape == AttackShape.Leap && !s.Ghost.HasHit)))
            .OrderBy(s => s.Ghost.Mood == GhostMood.Attack ? 0.0 : s.Ghost.Attack!.Windup - s.Ghost.Timer)
            .FirstOrDefault();

        if (threat != null)
        {
            var g = threat.Ghost;
            double dist = (g.Position - sim.Hunter).Length;
            double left = g.Mood == GhostMood.Attack ? 0.05 : g.Attack!.Windup - g.Timer;
            bool isLeap = g.Attack!.Shape == AttackShape.Leap;
            double dangerDist = isLeap ? 5.5 : g.Attack.Reach + 1.5;
            double reactWindow = isLeap ? 0.24 : 0.20;

            if (dist <= dangerDist)
            {
                cutPhase = 0;
                if (left <= reactWindow)
                {
                    if (!isLeap)
                        return new DuelInput(Vector2d.Zero, g.Position, Parry: true);
                    var side = g.AttackDir.Perp;
                    return new DuelInput(side, g.Position, Dodge: true);
                }
                // Wait cleanly for the parry/dodge window instead of locking into a strike/cut
                return new DuelInput(Vector2d.Zero, g.Position);
            }
        }

        // Finish an in-progress cut stroke cleanly when no imminent threat is landing
        if (cutPhase > 0)
        {
            cutPhase++;
            if (cutPhase <= 5) return new DuelInput(Vector2d.Zero, cutEnd, CutHeld: true);
            cutPhase = 0;
            return new DuelInput(Vector2d.Zero, cutEnd, CutHeld: false);
        }

        // Engage any awake living ghost in the current room (or close by)
        var targetGhost = sim.Ghosts
            .Where(s => s.Awake && s.Ghost.Alive &&
                        (s.Spawn.Room == sim.CurrentRoom || (s.Ghost.Position - sim.Hunter).Length < 7.5))
            .OrderBy(s => (s.Ghost.Position - sim.Hunter).LengthSquared)
            .FirstOrDefault();

        if (targetGhost != null)
        {
            var g = targetGhost.Ghost;
            var to = g.Position - sim.Hunter;
            double dist = to.Length;

            // If ghost is armoured and not stunned/open, draw a blade cut across its plate
            if (g.Armour != null && g.Bare(sim.Hunter) < 0.45 && dist <= 2.35 && sim.IsSolid(g) && g.Mood != GhostMood.Stunned && g.ThrownTo == null)
            {
                var perp = to.Length > 1e-4 ? to.Normalized.Perp * 0.95 : new Vector2d(0.95, 0);
                cutStart = g.Position - perp;
                cutEnd = g.Position + perp;
                cutPhase = 1;
                return new DuelInput(Vector2d.Zero, cutStart, CutHeld: true);
            }

            // Strike when within reach and solid
            if (dist <= VillaSimulation.StrikeReach + g.Radius - 0.12 && sim.IsSolid(g))
                return new DuelInput(Vector2d.Zero, g.Position, Strike: true);

            // Approach via NavMesh
            var moveDir = NavigateDirection(sim, g.Position);
            return new DuelInput(moveDir, g.Position);
        }

        // Optional Entrance Hall chandelier cut once room is clear
        if (cutChandelier && sim.ChandelierIntact && sim.CurrentRoom == VillaRoomId.EntranceHall)
        {
            var anchor = sim.Geometry.FindObstacle(sim.Layout.ChandelierAnchorId);
            if (anchor != null && anchor.Active)
            {
                var pos = anchor.Geometry.Center;
                double dist = (pos - sim.Hunter).Length;
                if (dist <= 1.8)
                {
                    var perp = (pos - sim.Hunter).Normalized.Perp * 0.85;
                    cutStart = pos - perp;
                    cutEnd = pos + perp;
                    cutPhase = 1;
                    return new DuelInput(Vector2d.Zero, cutStart, CutHeld: true);
                }
                return new DuelInput(NavigateDirection(sim, pos), pos);
            }
        }

        // Advance along route waypoints
        while (wpIndex < waypoints.Count - 1 && (waypoints[wpIndex] - sim.Hunter).Length < 1.35)
            wpIndex++;

        var goal = waypoints[Math.Min(wpIndex, waypoints.Count - 1)];
        var navDir = NavigateDirection(sim, goal);
        return new DuelInput(navDir, goal);
    }

    private static Vector2d NavigateDirection(VillaSimulation sim, Vector2d goal)
    {
        if (sim.Geometry.MovementLevel.HasLineOfSight(sim.Hunter, goal))
        {
            var d = goal - sim.Hunter;
            return d.LengthSquared > 1e-6 ? d.Normalized : Vector2d.Zero;
        }
        var path = sim.Geometry.MovementLevel.FindNavPath(sim.Hunter, goal);
        if (path.Ok && path.Path.Count >= 2)
        {
            for (int i = 1; i < path.Path.Count; i++)
            {
                var step = path.Path[i] - sim.Hunter;
                if (step.Length > 0.25) return step.Normalized;
            }
        }
        var fallback = goal - sim.Hunter;
        return fallback.LengthSquared > 1e-6 ? fallback.Normalized : Vector2d.Zero;
    }
}
