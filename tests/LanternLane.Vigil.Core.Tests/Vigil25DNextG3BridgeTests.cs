using g3;
using g3.Clipper2;
using gs;
using LanternLane.Vigil.Core.Vigil25DNext;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>
/// End-to-end integration tests verifying all 10 classes from geometry3Sharp Parallax PRs
/// (#4267, #4266, #4268) work cleanly through <see cref="G3ParallaxBridge"/>.
/// </summary>
public sealed class Vigil25DNextG3BridgeTests
{
    [Fact]
    public void BuildOrganicTerrainIsland_ExercisesCatmullRomFilletFeatheredSkirtGradientAndEdgeRibbons()
    {
        var controlPts = new[]
        {
            new Vector2d(-3.2, -0.8),
            new Vector2d(0.0, -1.3),
            new Vector2d(3.4, -0.7),
            new Vector2d(3.1, 0.4),
            new Vector2d(1.2, 0.9),
            new Vector2d(-1.4, 0.8),
            new Vector2d(-3.3, 0.2)
        };

        var build = G3ParallaxBridge.BuildOrganicTerrainIsland(controlPts, smoothWithCatmullRom: true, filletRadius: 0.18);

        Assert.True(build.Silhouette.VertexCount >= 18);
        Assert.True(build.CoreTriangles > 0);
        Assert.True(build.SkirtTriangles > 0);
        Assert.True(build.CoreAndSkirt.TriangleCount == build.CoreTriangles + build.SkirtTriangles);
        Assert.Contains(build.CoreAndSkirt.Colors, c => c.w >= 0.99f);
        Assert.Contains(build.CoreAndSkirt.Colors, c => c.w <= 0.01f);

        Assert.True(build.GradientFill.TriangleCount > 0);
        Assert.True(build.MaxInteriorDepth > 0.35);

        Assert.True(build.TopTrimRibbon.TriangleCount > 0);
        Assert.True(build.SideTrimRibbon.TriangleCount > 0);
        Assert.True(build.BottomTrimRibbon.TriangleCount > 0);
    }

    [Fact]
    public void BuildCurvedBevelRelief_ProducesCurved3DQuarterCircleReliefFromPolygonReliefGenerator()
    {
        GeneralPolygon2d arch = PolygonRelief2d.CreateGothicPointedArchSilhouette(width: 2.8, height: 4.0, pillarWidth: 0.55, archThickness: 0.55);
        NextGenMeshBuffer mesh = G3ParallaxBridge.BuildCurvedBevelRelief(
            arch,
            bevelWidth: 0.20,
            height: 0.36,
            profileSteps: 4,
            profile: ReliefBevelProfile.QuarterCircle);

        Assert.True(mesh.VertexCount > 40);
        Assert.True(mesh.TriangleCount > 40);
        Assert.Contains(mesh.Positions, p => p.z > 0.25);
        Assert.Contains(mesh.Positions, p => p.z < 0.05);
        Assert.All(mesh.Normals, n => Assert.InRange(n.Length, 0.99, 1.01));
    }

    [Fact]
    public void BuildSoftVisibilityLightMesh_AndCanopyLightShafts_ProduceFiniteLitMeshes()
    {
        var hall = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(-6.0, 0.0),
            new Vector2d(6.0, 0.0),
            new Vector2d(6.0, 5.5),
            new Vector2d(-6.0, 5.5)
        }));
        var pillar = new Polygon2d(new[]
        {
            new Vector2d(1.5, 0.8),
            new Vector2d(1.5, 3.8),
            new Vector2d(2.3, 3.8),
            new Vector2d(2.3, 0.8)
        });
        hall.AddHole(pillar, bCheckContainment: true, bCheckOrientation: true);

        NextGenMeshBuffer visMesh = G3ParallaxBridge.BuildSoftVisibilityLightMesh(
            hall,
            eye: new Vector2d(-1.0, 2.0),
            lightRadius: 0.22,
            maxRange: 9.0,
            zPlane: 0.2);

        Assert.True(visMesh.TriangleCount >= 6);
        Assert.Contains(visMesh.Colors, c => c.y >= 0.95f);
        Assert.All(visMesh.Positions, p => Assert.True(p.IsFinite));

        var occluders = new[]
        {
            new Segment2d(new Vector2d(-6.0, 5.0), new Vector2d(-2.0, 5.0)),
            new Segment2d(new Vector2d(0.2, 5.0), new Vector2d(2.0, 5.0)),
            new Segment2d(new Vector2d(3.8, 5.0), new Vector2d(6.0, 5.0))
        };
        NextGenMeshBuffer shafts = G3ParallaxBridge.BuildCanopyLightShafts(
            new AxisAlignedBox2d(-6.0, 0.0, 6.0, 5.5),
            new Vector2d(0.32, -0.95),
            occluders,
            zPlane: -0.5);

        Assert.True(shafts.TriangleCount >= 4);
        Assert.All(shafts.Positions, p => Assert.True(p.IsFinite));
    }

    [Fact]
    public void BuildZeroOverdrawParallaxStack_RemovesOccludedBackAreaAndBuildsBlendMask()
    {
        var frontHill = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(-5.0, 0.0),
            new Vector2d(5.0, 0.0),
            new Vector2d(4.0, 2.2),
            new Vector2d(0.0, 2.8),
            new Vector2d(-4.0, 2.0)
        }));
        var backHill = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(-6.0, 0.0),
            new Vector2d(6.0, 0.0),
            new Vector2d(5.2, 4.4),
            new Vector2d(-1.0, 5.0),
            new Vector2d(-5.4, 3.8)
        }));

        var stack = G3ParallaxBridge.BuildZeroOverdrawParallaxStack(
            new[]
            {
                new ParallaxLayerInput(layerId: 0, new[] { frontHill }),
                new ParallaxLayerInput(layerId: 1, new[] { backHill })
            },
            skirtOverlapMargin: 0.12,
            transitionWidth: 0.25);

        Assert.Equal(2, stack.LayerMeshes.Count);
        Assert.Single(stack.TransitionBlendMeshes);
        Assert.True(stack.VisibleAreas[1] < stack.OriginalAreas[1] * 0.72,
            $"Expected front hill to strip occluded area from back hill (orig={stack.OriginalAreas[1]:F2}, vis={stack.VisibleAreas[1]:F2}).");
        Assert.True(stack.LayerMeshes[0].TriangleCount > 0);
        Assert.True(stack.LayerMeshes[1].TriangleCount > 0);
        Assert.True(stack.TransitionBlendMeshes[0].TriangleCount > 0);
    }

    [Theory]
    [InlineData(CageWeightMethod.MeanValue)]
    [InlineData(CageWeightMethod.Harmonic)]
    public void CreateBoundGothicFern_DeformsSmoothlyUnderWindAndHunterWake(CageWeightMethod method)
    {
        var fern = G3ParallaxBridge.CreateBoundGothicFern(width: 1.4, height: 2.2, method: method);
        var restBuf = new NextGenMeshBuffer();
        var wakeBuf = new NextGenMeshBuffer();

        fern.BuildDeformedMesh(restBuf, time: 0.0, windStrength: 0.0, hunterLocalX: 10.0, hunterLocalY: 0.0, hunterVelX: 0.0, z: 0.0);
        fern.BuildDeformedMesh(wakeBuf, time: 0.4, windStrength: 0.16, hunterLocalX: -0.2, hunterLocalY: 1.0, hunterVelX: 5.0, z: 0.0);

        Assert.Equal(restBuf.VertexCount, wakeBuf.VertexCount);
        Assert.Equal(restBuf.TriangleCount, wakeBuf.TriangleCount);
        Assert.True(restBuf.TriangleCount >= 24);

        // Root stays anchored while tip parts visibly away from Hunter
        double rootShift = restBuf.Positions[1].Distance(wakeBuf.Positions[1]);
        double tipShift = restBuf.Positions[^2].Distance(wakeBuf.Positions[^2]);
        Assert.True(rootShift < 1e-6);
        Assert.True(tipShift > 0.10, $"Expected fern tip to sway/part > 0.10m, got {tipShift:F4}m.");
    }
}
