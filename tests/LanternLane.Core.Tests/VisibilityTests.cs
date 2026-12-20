using g3;
using LanternLane.Core.Geometry;
using Xunit;

namespace LanternLane.Core.Tests;

public class VisibilityTests
{
    [Fact]
    public void OpenRoom_VisibilityMatchesFullRoomArea()
    {
        var walls = new[]
        {
            GeometryHelpers.CreateRectCCW(0, 0, 10, 0.4),
            GeometryHelpers.CreateRectCCW(0, 7.6, 10, 8),
            GeometryHelpers.CreateRectCCW(0, 0.4, 0.4, 7.6),
            GeometryHelpers.CreateRectCCW(9.6, 0.4, 10, 7.6)
        };

        Polygon2d vis = VisibilityPolygon2d.Compute(new Vector2d(5, 4), walls, 12.0);
        Assert.True(vis.VertexCount >= 4);
        Assert.True(GeometryHelpers.AllFinite(vis));
        Assert.False(vis.IsClockwise);

        double expected = (9.6 - 0.4) * (7.6 - 0.4);
        Assert.InRange(Math.Abs(vis.SignedArea), expected * 0.995, expected * 1.005);
    }

    [Fact]
    public void DividingWallWithDoorway_HidesCornerAndSeesThroughDoor()
    {
        var walls = new[]
        {
            GeometryHelpers.CreateRectCCW(0, 0, 10, 0.4),
            GeometryHelpers.CreateRectCCW(0, 7.6, 10, 8),
            GeometryHelpers.CreateRectCCW(0, 0.4, 0.4, 7.6),
            GeometryHelpers.CreateRectCCW(9.6, 0.4, 10, 7.6),
            // Vertical divider at x=5 with doorway y=3..5
            GeometryHelpers.CreateRectCCW(4.8, 0.4, 5.2, 3.0),
            GeometryHelpers.CreateRectCCW(4.8, 5.0, 5.2, 7.6)
        };

        Polygon2d vis = VisibilityPolygon2d.Compute(new Vector2d(2.5, 4.0), walls, 10.0);
        Assert.True(GeometryHelpers.AllFinite(vis));
        Assert.True(vis.Contains(new Vector2d(7.5, 4.0)));  // straight through doorway
        Assert.False(vis.Contains(new Vector2d(7.5, 7.0))); // hidden upper corner
        Assert.False(vis.Contains(new Vector2d(7.5, 1.0))); // hidden lower corner
    }

    [Fact]
    public void HidingSpotCutout_ExcludesPlayerEvenInDirectLineOfSight()
    {
        var walls = new[]
        {
            GeometryHelpers.CreateRectCCW(0, 0, 10, 0.4),
            GeometryHelpers.CreateRectCCW(0, 7.6, 10, 8),
            GeometryHelpers.CreateRectCCW(0, 0.4, 0.4, 7.6),
            GeometryHelpers.CreateRectCCW(9.6, 0.4, 10, 7.6)
        };

        var wardrobe = GeometryHelpers.CreateRectCCW(1.0, 3.0, 2.4, 5.0);
        var ghostPos = new Vector2d(6.0, 4.0);

        // Without hiding cutout, wardrobe center is directly visible.
        Polygon2d raw = VisibilityPolygon2d.Compute(ghostPos, walls, 10.0);
        Assert.True(raw.Contains(new Vector2d(1.7, 4.0)));

        // With hiding cutout via Clipper2Polygons.Difference, wardrobe center is cut OUT!
        List<GeneralPolygon2d> cut = VisibilityPolygon2d.ComputeWithHidingCutouts(
            ghostPos, walls, new[] { wardrobe }, 10.0);

        Assert.NotEmpty(cut);
        Assert.True(GeometryHelpers.AllFinite(cut));
        Assert.False(GeometryHelpers.Contains(cut, new Vector2d(1.7, 4.0))); // hidden!
        Assert.True(GeometryHelpers.Contains(cut, new Vector2d(3.2, 4.0)));  // just outside wardrobe: visible!
        Assert.True(GeometryHelpers.TotalArea(cut) < Math.Abs(raw.SignedArea) - (1.4 * 2.0) * 0.99);
    }

    [Fact]
    public void DegenerateZeroLengthEdge_DoesNotCrash()
    {
        var badPoly = new Polygon2d(new[]
        {
            new Vector2d(4, 3),
            new Vector2d(4, 3), // duplicate vertex -> zero-length edge
            new Vector2d(4.4, 3),
            new Vector2d(4.4, 5),
            new Vector2d(4, 5)
        });

        Polygon2d vis = VisibilityPolygon2d.Compute(new Vector2d(2, 4), new[] { badPoly }, 8.0);
        Assert.True(vis.VertexCount >= 3);
        Assert.True(GeometryHelpers.AllFinite(vis));
    }
}
