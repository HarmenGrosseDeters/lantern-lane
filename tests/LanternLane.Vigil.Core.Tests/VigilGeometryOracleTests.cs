using g3;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.World;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilGeometryOracleTests
{
    [Fact]
    public void Visibility2d_And_VoronoiShatter_OpenLightAndConserveArea()
    {
        var bp = ChapelLayout.BuildCombatTestArena();
        var level = new VigilLevelGeometry(bp.OuterBoundary, bp.Obstacles, agentRadius: 0.48);

        var eye = new Vector2d(5.0, 8.0);
        var aim = new Vector2d(1.0, 0.0);
        var hiddenBehindPillar = new Vector2d(11.0, 8.0);

        // Before shattering pillar at (8, 8): point at (11, 8) is strictly in shadow!
        var lightBefore = level.ComputeLanternLight(eye, aim, range: 10.5, halfAngleRad: 0.6, ambientRadius: 2.0, Array.Empty<MirrorSegmentDef>());
        Assert.NotNull(lightBefore.FullVisibility);
        Assert.False(level.IsPointIlluminated(hiddenBehindPillar, lightBefore, out _));

        // Shatter brittle pillar 301 via PolygonFracture2d.Voronoi
        var pillar = level.Obstacles.Single(o => o.Id == 301);
        double areaBefore = Math.Abs(pillar.Polygon.Area);
        int verBefore = level.RebuildVersion;

        var shards = level.ShatterObstacle(301, impactPoint: new Vector2d(7.1, 8.0), shardCount: 9, seed: 123);

        Assert.True(shards.Count >= 5);
        Assert.Equal(verBefore + 1, level.RebuildVersion);

        // Oracle 1: Voronoi shard areas sum to original pillar area within 0.5%
        double shardAreaSum = shards.Sum(s => Math.Abs(s.LocalPolygon.SignedArea));
        Assert.InRange(shardAreaSum, areaBefore * 0.995, areaBefore * 1.005);

        // Oracle 2: Every shard's Hertel-Mehlhorn convex partition pieces are strictly convex CCW
        foreach (var sh in shards)
        {
            Assert.NotEmpty(sh.ConvexPieces);
            foreach (var piece in sh.ConvexPieces)
                AssertStrictlyConvexCcw(piece);
        }

        // Oracle 3: Light immediately spills through the shattered pillar gap!
        var lightAfter = level.ComputeLanternLight(eye, aim, range: 10.5, halfAngleRad: 0.6, ambientRadius: 2.0, Array.Empty<MirrorSegmentDef>());
        Assert.True(level.IsPointIlluminated(hiddenBehindPillar, lightAfter, out bool inCone));
        Assert.True(inCone);
    }

    [Fact]
    public void NavMeshPath2d_TraversesFullChapel_AndShortcutGateShortensRoute()
    {
        var bp = ChapelLayout.BuildFullChapel();
        var level = new VigilLevelGeometry(bp.OuterBoundary, bp.Obstacles, agentRadius: 0.48);

        var shrinePos = new Vector2d(7.5, 8.0);
        var sanctuaryVestibule = new Vector2d(20.5, 8.5);

        // With Shortcut Gate closed, NavMeshPath2d must route north through Nave & Mirror Cloister!
        var longPath = level.FindNavPath(shrinePos, sanctuaryVestibule);
        Assert.True(longPath.Ok, $"Expected valid chapel nav path, got {longPath.Status}");
        Assert.True(longPath.Length > 45.0, $"Expected long detour path (>45m), got {longPath.Length:F2}m");

        // Pull shortcut lever -> open ShortcutGate -> NavMesh rebuilds & direct path opens!
        Assert.True(level.OpenShortcutGate(ChapelLayout.ShortcutGateObstacleId));
        var shortPath = level.FindNavPath(shrinePos, sanctuaryVestibule);
        Assert.True(shortPath.Ok, $"Expected valid shortcut path, got {shortPath.Status}");
        Assert.True(shortPath.Length < 15.0, $"Expected short direct path (<15m), got {shortPath.Length:F2}m");
    }

    [Fact]
    public void ConvexPartition2d_AllChapelObstaclesAreStrictlyConvex()
    {
        var bp = ChapelLayout.BuildFullChapel();
        var level = new VigilLevelGeometry(bp.OuterBoundary, bp.Obstacles);

        foreach (var obs in level.Obstacles)
        {
            Assert.NotEmpty(obs.ConvexPieces);
            foreach (var piece in obs.ConvexPieces)
                AssertStrictlyConvexCcw(piece);
        }
    }

    [Fact]
    public void Arrangement2d_SaltSealDetectsClosedLoop_AndRejectsOpenLine()
    {
        var closedSegs = SaltSealGeometry.BuildRuneHexSegments(new Vector2d(10, 10), radius: 2.0);
        var closedCells = SaltSealGeometry.ExtractClosedSeals(closedSegs, minArea: 1.0, snapTol: 0.25);
        Assert.Single(closedCells);
        Assert.True(closedCells[0].OuterPolygon.Contains(new Vector2d(10, 10)));
        Assert.Equal(0, closedCells[0].Mesh.CountFlippedTriangles());

        var openSegs = new List<(Vector2d, Vector2d)>
        {
            (new Vector2d(0, 0), new Vector2d(3, 0)),
            (new Vector2d(3, 0), new Vector2d(3, 3)),
            (new Vector2d(3, 3), new Vector2d(1, 4))
        };
        var openCells = SaltSealGeometry.ExtractClosedSeals(openSegs, minArea: 1.0, snapTol: 0.25);
        Assert.Empty(openCells);
    }

    [Fact]
    public void MirrorCloister_PermanentMirrorReflectsLanternAroundAltarWall()
    {
        var bp = ChapelLayout.BuildFullChapel();
        var level = new VigilLevelGeometry(bp.OuterBoundary, bp.Obstacles);

        var mirrorDefs = bp.PermanentMirrors.Select(m => m.ToSegmentDef()).ToList();
        var eye = new Vector2d(29.0, 27.5);
        var aimTowardMirror = (bp.PermanentMirrors[0].Position - eye).Normalized;

        var light = level.ComputeLanternLight(eye, aimTowardMirror, range: 12.0, halfAngleRad: 0.6, ambientRadius: 2.4, mirrorDefs);
        Assert.NotEmpty(light.ReflectedBeams);
    }

    [Fact]
    public void PolygonShapeCatalog_AllShapesHaveValidQualityTriangulation()
    {
        var catalog = PolygonShapeCatalog.Default;
        Assert.NotEmpty(catalog.Names);
        foreach (var name in catalog.Names)
        {
            var mesh = catalog.GetMeshClone(name);
            Assert.True(mesh.TriangleCount >= 4, $"{name} has too few triangles: {mesh.TriangleCount}");
            Assert.Equal(0, mesh.CountFlippedTriangles());
            Assert.True(mesh.RestSignedArea() > 0.0);
            Assert.Equal(mesh.VertexCount, mesh.EdgeDistance.Length);
            Assert.All(mesh.EdgeDistance, d => Assert.InRange(d, 0.0, 1.0));
        }
    }

    [Fact]
    public void SvgPolygonLoader_ParsesPolygonAndPathCommandsIntoQualityMesh()
    {
        const string svg = """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">
              <path d="M 10 10 L 90 10 V 50 H 50 V 90 H 10 Z" />
              <polygon points="0,0 40,0 40,40 0,40" />
            </svg>
            """;

        var rings = SvgPolygonLoader.ParseSvgMarkup(svg, scale: 0.02, flipY: true);
        Assert.Equal(2, rings.Count);
        Assert.All(rings, r => Assert.True(r.SignedArea > 0.0));

        var mesh = SvgPolygonLoader.BuildMeshFromSvg(svg, scale: 0.02, simplifyTolerance: 0.005, minAngle: 22.0, maxArea: 0.08);
        Assert.True(mesh.TriangleCount >= 8);
        Assert.Equal(0, mesh.CountFlippedTriangles());
        Assert.True(mesh.RestSignedArea() > 0.0);
    }

    private static void AssertStrictlyConvexCcw(Polygon2d poly)
    {
        int n = poly.VertexCount;
        Assert.True(n >= 3);
        Assert.True(poly.SignedArea > 0.0);
        for (int i = 0; i < n; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % n];
            var c = poly[(i + 2) % n];
            double orient = ExactPredicates.Orient2d(a, b, c);
            Assert.True(orient >= 0.0, $"Non-convex reflex corner found at vertex {i}");
        }
    }
}
