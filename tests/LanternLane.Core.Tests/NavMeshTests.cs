using g3;
using LanternLane.Core.Geometry;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

public class NavMeshTests
{
    private static NavMesh2d BuildVilla(HashSet<string>? barred = null, IEnumerable<RectBox>? extra = null)
    {
        FloorPlan floor = VillaLayout.CreateLanternLane14();
        var set = barred ?? new HashSet<string>();
        var obstacles = floor.CollectNavObstacles(set, extra);
        return NavMesh2d.Build(floor.WalkableBounds.ToPolygonCCW(), obstacles, clearance: 0.25);
    }

    [Fact]
    public void InitialVilla_BuildsValidCdtAndConnectsAllFiveRooms()
    {
        FloorPlan floor = VillaLayout.CreateLanternLane14();
        NavMesh2d nav = BuildVilla();

        Assert.Equal(Triangulation2Status.Success, nav.Status);
        Assert.True(nav.TriangleCount > 10);
        Assert.True(nav.AreAllTrianglesValid());

        var roomPoints = new[]
        {
            floor.LighterSpawn,          // Hallway
            new Vector2d(4.0, 5.2),      // Parlor
            new Vector2d(4.2, 9.3),      // Kitchen
            new Vector2d(12.0, 9.5),     // Conservatory
            new Vector2d(19.5, 9.8)      // Study
        };

        foreach (var pt in roomPoints)
            Assert.True(nav.TryLocate(pt, out _), $"Expected room point {pt} to lie on CDT navmesh.");

        for (int i = 0; i < roomPoints.Length; i++)
        {
            for (int j = i + 1; j < roomPoints.Length; j++)
            {
                List<Vector2d>? path = nav.FindPath(roomPoints[i], roomPoints[j]);
                Assert.NotNull(path);
                Assert.True(path!.Count >= 2);
            }
        }
    }

    [Fact]
    public void BarringDirectDoor_RebuildsNavMeshAndReroutesThroughLoop()
    {
        var hallwayToStudy = new Vector2d(19.8, 5.6);
        var studyCenter = new Vector2d(19.8, 9.5);
        var barredDoor = new RectBox(18.7, 7.2, 20.9, 7.6);

        NavMesh2d openNav = BuildVilla();
        List<Vector2d>? openPath = openNav.FindPath(hallwayToStudy, studyCenter);
        Assert.NotNull(openPath);
        double openLen = PolylineLength(openPath!);

        // Bar the direct Hallway -> Study door (door_hs).
        NavMesh2d barredNav = BuildVilla(new HashSet<string> { "door_hs" });
        Assert.True(barredNav.AreAllTrianglesValid());
        List<Vector2d>? detourPath = barredNav.FindPath(hallwayToStudy, studyCenter);
        Assert.NotNull(detourPath);
        double detourLen = PolylineLength(detourPath!);

        // Detour through the Conservatory must be strictly longer and never cross the barred door rect.
        Assert.True(detourLen > openLen + 3.0, $"Expected detour ({detourLen:F2}) to be significantly longer than direct ({openLen:F2}).");
        for (int i = 0; i < detourPath!.Count - 1; i++)
        {
            Assert.False(
                SegmentCrossesRectInterior(detourPath[i], detourPath[i + 1], barredDoor),
                $"Detour segment {detourPath[i]} -> {detourPath[i + 1]} crossed barred door!");
        }
    }

    [Fact]
    public void BarringBothStudyDoors_CleanlyIsolatesStudy()
    {
        NavMesh2d nav = BuildVilla(new HashSet<string> { "door_hs", "door_cs" });
        Assert.True(nav.AreAllTrianglesValid());

        List<Vector2d>? path = nav.FindPath(new Vector2d(12.0, 9.5), new Vector2d(19.8, 9.5));
        Assert.Null(path);
    }

    [Fact]
    public void PushedObstacleInDoorway_BlocksDoorAndReroutes()
    {
        // Slide a blocking crate squarely across door_pk (Parlor <-> Kitchen, x=3.1..5.3, y=7.2..7.6).
        var crate = new RectBox(2.9, 6.8, 5.5, 8.0);
        NavMesh2d nav = BuildVilla(extra: new[] { crate });
        Assert.True(nav.AreAllTrianglesValid());

        List<Vector2d>? path = nav.FindPath(new Vector2d(4.2, 5.4), new Vector2d(4.2, 9.3));
        Assert.NotNull(path);
        for (int i = 0; i < path!.Count - 1; i++)
            Assert.False(SegmentCrossesRectInterior(path[i], path[i + 1], crate));
    }

    private static double PolylineLength(IReadOnlyList<Vector2d> pts)
    {
        double len = 0;
        for (int i = 0; i < pts.Count - 1; i++)
            len += pts[i].Distance(pts[i + 1]);
        return len;
    }

    private static bool SegmentCrossesRectInterior(Vector2d a, Vector2d b, RectBox r)
    {
        // Sample along the segment inside the interior of r (shrunk slightly to ignore grazing corners).
        const int steps = 40;
        for (int i = 1; i < steps; i++)
        {
            double t = (double)i / steps;
            double x = a.x + (b.x - a.x) * t;
            double y = a.y + (b.y - a.y) * t;
            if (x > r.MinX + 0.02 && x < r.MaxX - 0.02 && y > r.MinY + 0.02 && y < r.MaxY - 0.02)
                return true;
        }
        return false;
    }
}
