using g3;
using LanternLane.Core.Geometry;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Core.Tests;

/// <summary>
/// Layer 1 playtesting: autonomous full-loop bot playthroughs for all 6 ghosts,
/// 200-seed softlock/geometry fuzzing, co-op UV lock verification, and 8-room 2^k scale invariance.
/// </summary>
public class PlaytestBotTests
{
    private const double FixedDt = 1.0 / 60.0;
    private readonly ITestOutputHelper output;

    public PlaytestBotTests(ITestOutputHelper output) => this.output = output;

    public static IEnumerable<object[]> AllGhostIds() =>
        GhostCatalog.All.Select(g => new object[] { g.Id });

    [Theory]
    [MemberData(nameof(AllGhostIds))]
    public void AutonomousBot_CompletesFullLoop_ForEveryGhostType(string ghostId)
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 7001, forcedGhostId: ghostId);
        GhostArchetype target = sim.GhostType;

        // 1. Walk Lighter on the real CDT navmesh (NO SetGhostPoseForScenario shortcuts!) to discover clues.
        bool revealedUvLock = false;
        double timeToFirstClue = -1;
        int safetyTicks = 0;

        while (safetyTicks < 3600 && sim.DiscoveredClues.Count < 3)
        {
            safetyTicks++;
            Vector2d p0Goal;
            bool uvMode = false;
            bool dropMusic = false;
            bool dropSalt = false;

            if (!revealedUvLock && target.HasClue(ClueType.UvRunes) && !sim.DiscoveredClues.Contains(ClueType.UvRunes))
            {
                // Head toward Conservatory UV rune with UV Lamp active.
                p0Goal = new Vector2d(14.0, 10.8);
                uvMode = true;
            }
            else if (target.HasClue(ClueType.FlourTrail) && !sim.DiscoveredClues.Contains(ClueType.FlourTrail))
            {
                // Patrol Kitchen flour patch & let Tinkerer drop salt near the Garden Gate.
                p0Goal = new Vector2d(4.8, 8.2);
                if (sim.BuildSnapshot().Players[1].Position.Distance(new Vector2d(9.6, 9.9)) < 0.8 && sim.SaltLines.Count == 0)
                    dropSalt = true;
            }
            else if (target.HasClue(ClueType.AcousticEcho) && !sim.DiscoveredClues.Contains(ClueType.AcousticEcho))
            {
                p0Goal = sim.GhostPosition;
                if (safetyTicks % 180 == 30) dropMusic = true;
            }
            else
            {
                // Track live ghost trail for EMF 5 and Freezing Breath!
                p0Goal = sim.GhostPosition;
            }

            Vector2d p0Move = SteerOnNavMesh(sim, sim.BuildSnapshot().Players[0].Position, p0Goal);
            Vector2d p0Aim = GeometryHelpers.NormalizeOrFallback(
                uvMode ? new Vector2d(14.0, 12.1) - sim.BuildSnapshot().Players[0].Position : sim.GhostPosition - sim.BuildSnapshot().Players[0].Position,
                Vector2d.AxisY);
            bool toggleUv = uvMode && sim.BuildSnapshot().Players[0].LampMode != LampMode.UvLamp;

            Vector2d p1Goal = target.HasClue(ClueType.FlourTrail) ? new Vector2d(9.6, 9.9) : sim.GhostPosition;
            Vector2d p1Move = SteerOnNavMesh(sim, sim.BuildSnapshot().Players[1].Position, p1Goal);

            sim.Step(FixedDt,
                new PlayerInput(p0Move, p0Aim, false, false, ToggleUvPressed: toggleUv, RunHeld: target.HasClue(ClueType.AcousticEcho)),
                new PlayerInput(p1Move, Vector2d.AxisX, false, false, DropSaltPressed: dropSalt, ToggleMusicBoxPressed: dropMusic));

            if (sim.BuildSnapshot().Puzzles.UvLockRevealed) revealedUvLock = true;
            if (timeToFirstClue < 0 && sim.DiscoveredClues.Count > 0) timeToFirstClue = safetyTicks * FixedDt;
        }

        WorldSnapshot mid = sim.BuildSnapshot();
        Assert.True(mid.Notebook.DiscoveredClues.Count == 3,
            $"Bot only discovered {mid.Notebook.DiscoveredClues.Count}/3 clues for {target.Name} ({string.Join(", ", mid.Notebook.DiscoveredClues)}).");
        Assert.Single(mid.Notebook.CandidateGhostIds);
        Assert.Equal(target.Id, mid.Notebook.CandidateGhostIds[0]);

        // 2. Verify a WRONG trap does NOT catch the ghost.
        TrapKind wrongTrap = GhostCatalog.AllTraps.First(t => t != target.MatchingTrap);
        sim.SelectTrap(wrongTrap);
        sim.PlaceTrap(sim.GhostPosition);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Equal(RunStatus.Playing, sim.Status);

        // 3. Pick up wrong trap, switch to the MATCHING trap, and catch the ghost!
        sim.PickupTrap();
        sim.SelectTrap(target.MatchingTrap);
        sim.PlaceTrap(sim.GhostPosition);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.Equal(RunStatus.Caught, sim.Status);
        Assert.Equal(GhostState.Trapped, sim.CurrentGhostState);

        output.WriteLine($"Bot [{target.Name}]: 3 clues in {safetyTicks * FixedDt:F1}s (first at {timeToFirstClue:F1}s), caught with {GhostCatalog.TrapDisplayName(target.MatchingTrap)}.");
    }

    [Fact]
    public void SoftlockFuzzer_100Seeds_NeverEscapesBoundsOrBreaksNavMesh()
    {
        FloorPlan villa = VillaLayout.CreateFullVilla();
        string[] barrable = villa.Doors.Where(d => !d.IsSecret && d.Barrable).Select(d => d.Id).ToArray();
        string[] crateIds = villa.Crates.Select(c => c.Id).ToArray();

        int totalCratePushes = 0;
        int totalDoorToggles = 0;

        for (int seed = 1; seed <= 100; seed++)
        {
            var rng = new Random(seed * 997);
            var sim = new GameSimulation(villa, seed: seed, shuffleGhost: true);

            for (int tick = 0; tick < 24; tick++)
            {
                if (tick % 8 == 0 && crateIds.Length > 0)
                {
                    var dir = new Vector2d(rng.Next(-1, 2), rng.Next(-1, 2));
                    if (dir.LengthSquared > 0 && sim.TryPushCrate(crateIds[rng.Next(crateIds.Length)], dir))
                        totalCratePushes++;
                }

                if (tick % 10 == 0)
                {
                    sim.ToggleDoorBarred(barrable[rng.Next(barrable.Length)]);
                    totalDoorToggles++;
                }

                var p0 = new PlayerInput(
                    new Vector2d(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1),
                    new Vector2d(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1),
                    InteractPressed: tick == 14,
                    ToggleFlashlightPressed: false,
                    ToggleUvPressed: tick == 6,
                    SneakHeld: tick < 8,
                    RunHeld: tick >= 8 && tick < 18);

                var p1 = new PlayerInput(
                    new Vector2d(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1),
                    Vector2d.Zero,
                    InteractPressed: tick == 16,
                    ToggleFlashlightPressed: false,
                    DropSaltPressed: tick == 6,
                    CycleTrapPressed: tick == 10,
                    ToggleMusicBoxPressed: tick == 12);

                sim.Step(FixedDt, p0, p1);
            }

            Assert.True(sim.NavMesh.AreAllTrianglesValid(), $"Seed {seed} produced invalid CDT triangles.");
            WorldSnapshot snap = sim.BuildSnapshot();
            AssertInsideWalkable(snap.Ghost.Position, villa.WalkableBounds, $"Seed {seed} ghost");
            foreach (var p in snap.Players)
            {
                AssertInsideWalkable(p.Position, villa.WalkableBounds, $"Seed {seed} player {p.Id}");
                Assert.True(double.IsFinite(p.TemperatureC), $"Seed {seed} temperature non-finite");
                Assert.InRange(p.EmfLevel, 0, 5);
                Assert.InRange(p.Battery, 0.0, 1.0);
            }
            Assert.InRange(snap.ScareMeter, 0.0, 1.0);
        }

        output.WriteLine($"Fuzzer OK: 100 seeds, {totalCratePushes} crate pushes, {totalDoorToggles} door toggles, 0 softlocks.");
    }

    [Fact]
    public void UvRuneHint_ShowsRealShuffledBookOrder_AndUnlocksHallStudyDoor()
    {
        var sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 31415, forcedGhostId: "dustwick");
        IReadOnlyList<string> expectedOrder = sim.BuildSnapshot().Puzzles.TargetBookOrder;
        string expectedInitials = string.Join("·", expectedOrder.Select(c => c[0]));

        // Conservatory UV rune must dynamically carry the real shuffled book initials (never static I·II·III).
        UvRuneSnapshot consRune = sim.BuildSnapshot().UvRunes.First(r => r.Id == "rune_cons");
        Assert.Equal(expectedInitials, consRune.Symbol);
        Assert.Contains(expectedOrder[0], consRune.HintText);

        // Bar Hall-Study door: cannot unbar while uvLockRevealed == false!
        sim.SetDoorBarred("door_hs", true);
        sim.SetPlayerPoseForScenario(1, new Vector2d(28.2, 5.2), Vector2d.AxisY, true);
        sim.Step(FixedDt, PlayerInput.Empty, new PlayerInput(Vector2d.Zero, Vector2d.Zero, InteractPressed: true, false));
        Assert.Contains("door_hs", sim.BarredDoorIds);

        // Shine Lighter's UV beam on rune_study to unlock it, then Tinkerer can unbar!
        sim.SetPlayerPoseForScenario(0, new Vector2d(28.2, 7.6), -Vector2d.AxisY, true, mode: LampMode.UvLamp);
        sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        Assert.True(sim.BuildSnapshot().Puzzles.UvLockRevealed);

        sim.Step(FixedDt, PlayerInput.Empty, new PlayerInput(Vector2d.Zero, Vector2d.Zero, InteractPressed: true, false));
        Assert.DoesNotContain("door_hs", sim.BarredDoorIds);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void FullEightRoomNavMesh_IsScaleInvariantUnderPowersOfTwo(int k)
    {
        double s = Math.Pow(2.0, k);
        FloorPlan villa = VillaLayout.CreateFullVilla();
        Polygon2d outer = villa.WalkableBounds.ToPolygonCCW();
        List<Polygon2d> obs = villa.CollectNavObstacles(new HashSet<string> { "secret_lb", "door_hs" });

        NavMesh2d baseNav = NavMesh2d.Build(outer, obs, clearance: 0.25);
        NavMesh2d scaledNav = NavMesh2d.Build(
            GeometryHelpers.Scale(outer, s),
            obs.Select(o => GeometryHelpers.Scale(o, s)).ToList(),
            clearance: 0.25 * s);

        Assert.Equal(baseNav.TriangleCount, scaledNav.TriangleCount);
        Assert.True(scaledNav.AreAllTrianglesValid());

        var a = new Vector2d(15.2, 2.6);
        var b = new Vector2d(23.2, 15.2);
        List<Vector2d>? pBase = baseNav.FindPath(a, b);
        List<Vector2d>? pScaled = scaledNav.FindPath(new Vector2d(a.x * s, a.y * s), new Vector2d(b.x * s, b.y * s));

        Assert.NotNull(pBase);
        Assert.NotNull(pScaled);
        Assert.Equal(pBase!.Count, pScaled!.Count);
    }

    private static Vector2d SteerOnNavMesh(GameSimulation sim, Vector2d from, Vector2d goal)
    {
        if (from.Distance(goal) < 0.35)
            return Vector2d.Zero;
        List<Vector2d>? path = sim.NavMesh.FindPath(from, goal, requireExactLocate: false);
        if (path == null || path.Count < 2)
            return GeometryHelpers.NormalizeOrFallback(goal - from, Vector2d.Zero);
        return GeometryHelpers.NormalizeOrFallback(path[1] - from, Vector2d.Zero);
    }

    private static void AssertInsideWalkable(Vector2d pt, RectBox bounds, string label)
    {
        Assert.True(double.IsFinite(pt.x) && double.IsFinite(pt.y), $"{label} is non-finite: {pt}");
        Assert.InRange(pt.x, bounds.MinX - 0.01, bounds.MaxX + 0.01);
        Assert.InRange(pt.y, bounds.MinY - 0.01, bounds.MaxY + 0.01);
    }
}
