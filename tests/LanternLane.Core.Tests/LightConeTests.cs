using g3;
using LanternLane.Core.Geometry;
using Xunit;

namespace LanternLane.Core.Tests;

public class LightConeTests
{
    [Fact]
    public void UnobstructedCone_IsFiniteAndMatchesExpectedSectorArea()
    {
        var origin = new Vector2d(10, 10);
        double range = 6.0;
        double halfAngle = Math.PI / 6.0; // 30 deg half -> 60 deg full sector

        List<GeneralPolygon2d> lit = LightConeBuilder.ComputeClippedCone(
            origin, Vector2d.AxisX, range, halfAngle, Array.Empty<Polygon2d>());

        Assert.NotEmpty(lit);
        Assert.True(GeometryHelpers.AllFinite(lit));

        double area = GeometryHelpers.TotalArea(lit);
        double analytic = 0.5 * range * range * (2.0 * halfAngle);
        // Discrete polygon approximation with 24 arc segments should be close but <= analytic area.
        Assert.InRange(area, analytic * 0.985, analytic * 1.001);
        Assert.True(LightConeBuilder.IsPointLit(lit, new Vector2d(13.0, 10.0)));
        Assert.False(LightConeBuilder.IsPointLit(lit, new Vector2d(7.0, 10.0))); // behind origin
        Assert.False(LightConeBuilder.IsPointLit(lit, new Vector2d(17.0, 10.0))); // beyond range
    }

    [Fact]
    public void WallAcrossBeam_BlocksLightBehindWall()
    {
        var origin = new Vector2d(2.0, 5.0);
        var wall = GeometryHelpers.CreateRectCCW(5.0, 2.0, 5.5, 8.0);

        List<GeneralPolygon2d> lit = LightConeBuilder.ComputeClippedCone(
            origin, Vector2d.AxisX, 8.0, 35.0 * Math.PI / 180.0, new[] { wall });

        Assert.NotEmpty(lit);
        Assert.True(GeometryHelpers.AllFinite(lit));
        Assert.True(LightConeBuilder.IsPointLit(lit, new Vector2d(4.2, 5.0)));   // in front of wall
        Assert.False(LightConeBuilder.IsPointLit(lit, new Vector2d(5.25, 5.0))); // inside wall
        Assert.False(LightConeBuilder.IsPointLit(lit, new Vector2d(7.0, 5.0)));  // shadow behind wall!
        Assert.False(LightConeBuilder.IsPointLit(lit, new Vector2d(8.5, 5.0)));  // deep shadow behind wall!
    }

    [Fact]
    public void PillarInsideBeam_CastsPartialShadowWedgeButKeepsSidesLit()
    {
        var origin = new Vector2d(2.0, 5.0);
        var pillar = GeometryHelpers.CreateRectCCW(4.5, 4.7, 5.1, 5.3);

        List<GeneralPolygon2d> lit = LightConeBuilder.ComputeClippedCone(
            origin, Vector2d.AxisX, 8.0, 35.0 * Math.PI / 180.0, new[] { pillar });

        Assert.NotEmpty(lit);
        Assert.True(GeometryHelpers.AllFinite(lit));
        Assert.False(LightConeBuilder.IsPointLit(lit, new Vector2d(7.0, 5.0))); // directly behind pillar
        Assert.True(LightConeBuilder.IsPointLit(lit, new Vector2d(7.0, 6.8)));  // upper flank around pillar
        Assert.True(LightConeBuilder.IsPointLit(lit, new Vector2d(7.0, 3.2)));  // lower flank around pillar
    }

    [Fact]
    public void FlashlightOff_ReturnsEmptyPolygon()
    {
        List<GeneralPolygon2d> lit = LightConeBuilder.ComputeClippedCone(
            new Vector2d(2, 2), Vector2d.AxisX, 6.0, 0.5, Array.Empty<Polygon2d>(), enabled: false);

        Assert.Empty(lit);
    }
}
