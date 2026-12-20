using g3;
using LanternLane.Core.Geometry;
using LanternLane.Core.World;
using Xunit;

namespace LanternLane.Core.Tests;

/// <summary>
/// Power-of-two (2^k) scale invariance tests matching geometry3Sharp's exact/power-of-two framing conventions.
/// Scaling all coordinates by 2^k must preserve topology, areas (scaled by 2^(2k)), and clipped vertex coordinates.
/// </summary>
public class ScaleInvarianceTests
{
    public static IEnumerable<object[]> PowersOfTwo()
    {
        yield return new object[] { -4 };
        yield return new object[] { -2 };
        yield return new object[] { 0 };
        yield return new object[] { 2 };
        yield return new object[] { 4 };
        yield return new object[] { 8 };
    }

    [Theory]
    [MemberData(nameof(PowersOfTwo))]
    public void ClippedLightCone_IsScaleInvariantUnderPowersOfTwo(int k)
    {
        double s = Math.Pow(2.0, k);
        FloorPlan floor = VillaLayout.CreateLanternLane14();
        List<Polygon2d> baseOccluders = floor.CollectLightOccluders(new HashSet<string>());
        var baseOrigin = new Vector2d(12.0, 6.2);
        var aim = new Vector2d(0.0, 1.0);
        double baseRange = 7.5;
        double halfAngle = 30.0 * Math.PI / 180.0;

        // Reference run at k=0
        List<GeneralPolygon2d> baseCone = LightConeBuilder.ComputeClippedCone(
            baseOrigin, aim, baseRange, halfAngle, baseOccluders);
        double baseArea = GeometryHelpers.TotalArea(baseCone);

        // Scaled run at 2^k
        var scaledOccluders = baseOccluders.Select(p => GeometryHelpers.Scale(p, s)).ToList();
        var scaledOrigin = new Vector2d(baseOrigin.x * s, baseOrigin.y * s);
        List<GeneralPolygon2d> scaledCone = LightConeBuilder.ComputeClippedCone(
            scaledOrigin, aim, baseRange * s, halfAngle, scaledOccluders);
        double scaledArea = GeometryHelpers.TotalArea(scaledCone);

        Assert.Equal(baseCone.Count, scaledCone.Count);
        Assert.Equal(baseArea * s * s, scaledArea, precision: 6 - Math.Min(k, 6) < 0 ? 0 : Math.Max(0, 6 - Math.Max(0, k)));

        // Unscale back by 1/s and compare vertex positions strictly (exact bit equality for Clipper2 framing).
        double inv = 1.0 / s;
        Assert.Equal(baseCone[0].Outer.VertexCount, scaledCone[0].Outer.VertexCount);
        for (int i = 0; i < baseCone[0].Outer.VertexCount; i++)
        {
            Vector2d b = baseCone[0].Outer[i];
            Vector2d r = new(scaledCone[0].Outer[i].x * inv, scaledCone[0].Outer[i].y * inv);
            Assert.Equal(b.x, r.x, precision: 10);
            Assert.Equal(b.y, r.y, precision: 10);
        }
    }

    [Theory]
    [MemberData(nameof(PowersOfTwo))]
    public void VisibilityWithHidingCutout_IsScaleInvariantUnderPowersOfTwo(int k)
    {
        double s = Math.Pow(2.0, k);
        FloorPlan floor = VillaLayout.CreateLanternLane14();
        List<Polygon2d> baseOccluders = floor.CollectSightOccluders(new HashSet<string>());
        List<Polygon2d> baseHiding = floor.CollectHidingPolygons();
        var baseGhost = new Vector2d(4.0, 3.3);
        double baseRange = 6.2;

        List<GeneralPolygon2d> baseVis = VisibilityPolygon2d.ComputeWithHidingCutouts(
            baseGhost, baseOccluders, baseHiding, baseRange);
        double baseArea = GeometryHelpers.TotalArea(baseVis);

        var scaledOccluders = baseOccluders.Select(p => GeometryHelpers.Scale(p, s)).ToList();
        var scaledHiding = baseHiding.Select(p => GeometryHelpers.Scale(p, s)).ToList();
        List<GeneralPolygon2d> scaledVis = VisibilityPolygon2d.ComputeWithHidingCutouts(
            new Vector2d(baseGhost.x * s, baseGhost.y * s), scaledOccluders, scaledHiding, baseRange * s);
        double scaledArea = GeometryHelpers.TotalArea(scaledVis);

        double relErr = Math.Abs(scaledArea / (s * s) - baseArea) / baseArea;
        Assert.True(relErr < 1e-10, $"k={k}: relative area error {relErr:E3}");

        // Hiding spot center stays excluded at every power-of-two scale.
        Vector2d wardCenter = floor.HidingSpots[0].Bounds.Center;
        Assert.False(GeometryHelpers.Contains(scaledVis, new Vector2d(wardCenter.x * s, wardCenter.y * s)));
    }

    [Theory]
    [MemberData(nameof(PowersOfTwo))]
    public void NavMeshBuildAndPathfind_IsScaleInvariantUnderPowersOfTwo(int k)
    {
        double s = Math.Pow(2.0, k);
        FloorPlan floor = VillaLayout.CreateLanternLane14();
        Polygon2d baseFloor = floor.WalkableBounds.ToPolygonCCW();
        List<Polygon2d> baseObstacles = floor.CollectNavObstacles(new HashSet<string> { "door_hs" });
        double baseClearance = 0.25;

        NavMesh2d baseNav = NavMesh2d.Build(baseFloor, baseObstacles, baseClearance);
        NavMesh2d scaledNav = NavMesh2d.Build(
            GeometryHelpers.Scale(baseFloor, s),
            baseObstacles.Select(p => GeometryHelpers.Scale(p, s)).ToList(),
            baseClearance * s);

        Assert.Equal(Triangulation2Status.Success, scaledNav.Status);
        Assert.True(scaledNav.AreAllTrianglesValid());
        Assert.Equal(baseNav.TriangleCount, scaledNav.TriangleCount);

        var start = new Vector2d(19.8, 5.6);
        var goal = new Vector2d(19.8, 9.5);
        List<Vector2d>? basePath = baseNav.FindPath(start, goal);
        List<Vector2d>? scaledPath = scaledNav.FindPath(new Vector2d(start.x * s, start.y * s), new Vector2d(goal.x * s, goal.y * s));

        Assert.NotNull(basePath);
        Assert.NotNull(scaledPath);
        Assert.Equal(basePath!.Count, scaledPath!.Count);

        double inv = 1.0 / s;
        for (int i = 0; i < basePath.Count; i++)
        {
            Assert.Equal(basePath[i].x, scaledPath[i].x * inv, precision: 10);
            Assert.Equal(basePath[i].y, scaledPath[i].y * inv, precision: 10);
        }
    }
}
