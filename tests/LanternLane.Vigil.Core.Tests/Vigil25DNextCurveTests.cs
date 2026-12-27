using g3;
using LanternLane.Vigil.Core.Vigil25DNext;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class Vigil25DNextCurveTests
{
    private const double FrameTol = 1e-9;

    [Fact]
    public void StraightCurveAlongX_MatchesGodotRightHandedBasis()
    {
        var curve = new BishopFrameCurve3d(
            new[] { new Vector3d(0, 0, 0), new Vector3d(20, 0, 0) },
            samplesPerSegment: 16,
            lockWorldUp: true);

        Assert.InRange(Math.Abs(curve.TotalLength - 20.0), 0.0, 1e-9);

        CurveFrame3d f = curve.SampleAtArcLength(10.0);
        AssertVectorClose(new Vector3d(10, 0, 0), f.Position, 1e-9);
        AssertVectorClose(Vector3d.AxisX, f.Tangent, FrameTol);
        AssertVectorClose(Vector3d.AxisY, f.Up, FrameTol);
        AssertVectorClose(Vector3d.AxisZ, f.Side, FrameTol);
        AssertOrthonormalRightHanded(f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShowcaseCurve_AllFramesOrthonormalRightHandedAndExpectedLength(bool lockWorldUp)
    {
        var curve = CreateShowcaseVariant(lockWorldUp);

        Assert.InRange(curve.TotalLength, 90.0, 102.0);
        Assert.True(curve.SampleCount > 100);

        // Verify stored samples and dense intermediate samples.
        for (int i = 0; i < curve.SampleCount; i++)
            AssertOrthonormalRightHanded(curve.Samples[i]);

        const int probes = 250;
        CurveFrame3d prev = curve.SampleAtArcLength(0.0);
        for (int i = 0; i <= probes; i++)
        {
            double s = curve.TotalLength * i / probes;
            CurveFrame3d curr = curve.SampleAtArcLength(s);
            AssertOrthonormalRightHanded(curr);
            Assert.True(curr.ArcLength >= prev.ArcLength - 1e-12);
            if (lockWorldUp)
                Assert.True(curr.Up.y > 0.9, $"Expected upright frame at s={s}, got Up={curr.Up}");
            Assert.True(curr.Up.Dot(prev.Up) > 0.95, $"Unexpected Up jump at s={s}");
            Assert.True(curr.Side.Dot(prev.Side) > 0.95, $"Unexpected Side jump at s={s}");
            prev = curr;
        }
    }

    [Fact]
    public void ShowcaseCurve_HasExpectedSectionCurvatureProfile()
    {
        BishopFrameCurve3d curve = BishopFrameCurve3d.CreateVigilShowcaseCurve();

        CurveFrame3d f0 = curve.SampleAtArcLength(0.0);
        CurveFrame3d f30 = curve.SampleAtArcLength(30.0);
        CurveFrame3d f60 = curve.SampleAtArcLength(60.0);
        CurveFrame3d fEnd = curve.SampleAtArcLength(curve.TotalLength);

        double startHeading = Math.Atan2(-f0.Tangent.z, f0.Tangent.x) * (180.0 / Math.PI);
        double heading30 = Math.Atan2(-f30.Tangent.z, f30.Tangent.x) * (180.0 / Math.PI);
        double heading60 = Math.Atan2(-f60.Tangent.z, f60.Tangent.x) * (180.0 / Math.PI);
        double headingEnd = Math.Atan2(-fEnd.Tangent.z, fEnd.Tangent.x) * (180.0 / Math.PI);

        Assert.InRange(Math.Abs(startHeading), 0.0, 5.0);
        Assert.InRange(heading30, 26.0, 38.0);
        Assert.InRange(heading60, 24.0, 42.0);
        Assert.InRange(headingEnd - heading60, 62.0, 86.0);
        Assert.True(fEnd.Position.z < f30.Position.z && f30.Position.z < f0.Position.z);
        Assert.True(fEnd.Position.y > f60.Position.y && f60.Position.y > f0.Position.y);
    }

    [Fact]
    public void HelicalPath_ParallelTransportAndArcLengthAccurateUnderOnePercent()
    {
        const double radius = 8.0;
        const double turns = 1.5;
        const double height = 9.0;
        const int controlCount = 25;

        var pts = new Vector3d[controlCount];
        for (int i = 0; i < controlCount; i++)
        {
            double frac = (double)i / (controlCount - 1);
            double angle = frac * turns * 2.0 * Math.PI;
            pts[i] = new Vector3d(radius * Math.Cos(angle), height * frac, radius * Math.Sin(angle));
        }

        double expectedLength = Math.Sqrt(
            Math.Pow(2.0 * Math.PI * radius * turns, 2.0) +
            Math.Pow(height, 2.0));

        var bishopCurve = new BishopFrameCurve3d(pts, samplesPerSegment: 24, lockWorldUp: false);
        double relError = Math.Abs(bishopCurve.TotalLength - expectedLength) / expectedLength;
        Assert.True(relError < 0.01, $"Helix arc-length relative error {relError:P4} exceeded 1%.");

        CurveFrame3d prev = bishopCurve.Samples[0];
        foreach (CurveFrame3d frame in bishopCurve.Samples)
        {
            AssertOrthonormalRightHanded(frame);
            Assert.True(frame.Up.Dot(prev.Up) > 0.98);
            Assert.True(frame.Side.Dot(prev.Side) > 0.98);
            prev = frame;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Turn180Degrees_HasZeroTwistFlip(bool lockWorldUp)
    {
        // Semicircle turning 180° from +X through -Z to -X.
        const double r = 10.0;
        const int n = 17;
        var pts = new Vector3d[n];
        for (int i = 0; i < n; i++)
        {
            double theta = Math.PI * i / (n - 1);
            pts[i] = new Vector3d(r * Math.Sin(theta), 0.0, -r * (1.0 - Math.Cos(theta)));
        }

        double expectedArc = Math.PI * r;
        var curve = new BishopFrameCurve3d(pts, samplesPerSegment: 24, lockWorldUp: lockWorldUp);
        double relError = Math.Abs(curve.TotalLength - expectedArc) / expectedArc;
        Assert.True(relError < 0.01, $"Semicircle arc-length relative error {relError:P4} exceeded 1%.");

        CurveFrame3d start = curve.SampleAtArcLength(0.0);
        CurveFrame3d end = curve.SampleAtArcLength(curve.TotalLength);
        Assert.True(start.Tangent.Dot(end.Tangent) < -0.98);
        Assert.True(start.Up.Dot(end.Up) > 0.98, $"Expected no Up flip across 180° turn; dot={start.Up.Dot(end.Up)}");
        Assert.True(start.Side.Dot(end.Side) < -0.98);

        // Stepwise continuity proves no mid-turn sign flip.
        CurveFrame3d prev = curve.Samples[0];
        for (int i = 1; i < curve.SampleCount; i++)
        {
            CurveFrame3d curr = curve.Samples[i];
            AssertOrthonormalRightHanded(curr);
            Assert.True(curr.Up.Dot(prev.Up) > 0.99);
            Assert.True(curr.Side.Dot(prev.Side) > 0.99);
            prev = curr;
        }
    }

    [Fact]
    public void VerticalLoopAndClimb_RemainsFiniteAndTwistFree()
    {
        // Vertical S-climb passing straight along +Y tests polar fallback in both modes.
        var pts = new[]
        {
            new Vector3d(0, 0, 0),
            new Vector3d(0, 4, 0),
            new Vector3d(0, 9, 0.2),
            new Vector3d(1.5, 14, 0.5),
            new Vector3d(5.0, 16, 0.5),
        };

        foreach (bool lockUp in new[] { false, true })
        {
            var curve = new BishopFrameCurve3d(pts, samplesPerSegment: 20, lockWorldUp: lockUp);
            CurveFrame3d prev = curve.Samples[0];
            for (int i = 1; i < curve.SampleCount; i++)
            {
                CurveFrame3d curr = curve.Samples[i];
                AssertOrthonormalRightHanded(curr);
                Assert.True(curr.Up.Dot(prev.Up) > 0.85);
                Assert.True(curr.Side.Dot(prev.Side) > 0.85);
                prev = curr;
            }
        }
    }

    [Fact]
    public void SampleAtArcLength_ClampsAndExtrapolatesCleanly()
    {
        BishopFrameCurve3d curve = BishopFrameCurve3d.CreateVigilShowcaseCurve();

        CurveFrame3d cLow = curve.SampleAtArcLength(-5.0, allowExtrapolation: false);
        AssertVectorClose(curve.Samples[0].Position, cLow.Position, 1e-12);
        Assert.Equal(0.0, cLow.ArcLength);

        CurveFrame3d cHigh = curve.SampleAtArcLength(curve.TotalLength + 5.0, allowExtrapolation: false);
        AssertVectorClose(curve.Samples[^1].Position, cHigh.Position, 1e-12);
        Assert.Equal(curve.TotalLength, cHigh.ArcLength);

        CurveFrame3d eLow = curve.SampleAtArcLength(-4.0, allowExtrapolation: true);
        AssertVectorClose(curve.Samples[0].Position - curve.Samples[0].Tangent * 4.0, eLow.Position, 1e-12);
        AssertOrthonormalRightHanded(eLow);

        CurveFrame3d eHigh = curve.SampleAtArcLength(curve.TotalLength + 4.0, allowExtrapolation: true);
        AssertVectorClose(curve.Samples[^1].Position + curve.Samples[^1].Tangent * 4.0, eHigh.Position, 1e-12);
        AssertOrthonormalRightHanded(eHigh);

        CurveFrame3d cNan = curve.SampleAtArcLength(double.NaN);
        AssertOrthonormalRightHanded(cNan);
        Assert.Equal(0.0, cNan.ArcLength);
    }

    [Fact]
    public void MapLocalToWorld_And_ProjectWorldToArcLength_RoundTripAccurately()
    {
        BishopFrameCurve3d curve = BishopFrameCurve3d.CreateVigilShowcaseCurve();

        (double s, double y, double z)[] probes =
        {
            (0.0, 0.0, 0.0),
            (5.25, 1.5, -2.0),
            (18.7, 3.2, 1.4),
            (37.4, -0.5, -6.2),
            (59.9, 2.0, 0.0),
            (74.3, 4.1, 2.5),
            (88.8, 0.75, -1.8),
            (curve.TotalLength, 1.25, 0.5),
        };

        foreach (var (s, y, z) in probes)
        {
            Vector3d world = curve.MapLocalToWorld(s, y, z);
            var (projS, projY, projZ) = curve.ProjectWorldToArcLength(world);

            Assert.InRange(Math.Abs(projS - s), 0.0, 1e-4);
            Assert.InRange(Math.Abs(projY - y), 0.0, 1e-4);
            Assert.InRange(Math.Abs(projZ - z), 0.0, 1e-4);
        }

        // Non-finite input must fail gracefully without throwing or producing NaN.
        var (badS, badY, badZ) = curve.ProjectWorldToArcLength(new Vector3d(double.NaN, 1.0, 2.0));
        Assert.Equal((0.0, 0.0, 0.0), (badS, badY, badZ));
    }

    [Fact]
    public void DegenerateAndDuplicateControlPoints_HandleGracefully()
    {
        var coincident = new BishopFrameCurve3d(
            new[] { new Vector3d(3, 4, 5), new Vector3d(3, 4, 5) },
            samplesPerSegment: 8);
        Assert.Equal(0.0, coincident.TotalLength);
        AssertOrthonormalRightHanded(coincident.SampleAtArcLength(0.0));
        AssertVectorClose(new Vector3d(3, 4, 5), coincident.MapLocalToWorld(0, 0, 0), 1e-12);

        var withDupes = new BishopFrameCurve3d(
            new[]
            {
                new Vector3d(0, 0, 0),
                new Vector3d(0, 0, 0),
                new Vector3d(5, 0, 0),
                new Vector3d(5, 0, 0),
                new Vector3d(10, 0, -3),
            },
            samplesPerSegment: 12);
        Assert.True(withDupes.TotalLength > 10.0);
        foreach (CurveFrame3d f in withDupes.Samples)
            AssertOrthonormalRightHanded(f);

        Assert.Throws<ArgumentException>(() => new BishopFrameCurve3d(new[] { Vector3d.Zero }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new BishopFrameCurve3d(new[] { Vector3d.Zero, Vector3d.AxisX }, samplesPerSegment: 0));
    }

    [Fact]
    public void MultiDepthLaneGraph_LanesAndSmoothCubicTransitionsAreExact()
    {
        BishopFrameCurve3d curve = BishopFrameCurve3d.CreateVigilShowcaseCurve();
        var portals = new[]
        {
            new DepthPortal(24.0, 1.0, 0, 1, "CourtyardArch"),
            new DepthPortal(52.0, 2.5, 1, 0, "VillaGalleryStair"),
        };

        MultiDepthLaneGraph graph = MultiDepthLaneGraph.CreateDefaultVigilLanes(curve, portals);
        Assert.Equal(0.0, graph.GetLaneZOffset(0));
        Assert.Equal(-6.2, graph.GetLaneZOffset(1));

        DepthPortal? found = graph.FindNearestPortal(0, 24.5, 1.2);
        Assert.NotNull(found);
        Assert.Equal("CourtyardArch", found.GetValueOrDefault().Label);

        // Bidirectional query works from lane 1 back toward lane 0 through the first portal.
        DepthPortal? reverseFound = graph.FindNearestPortal(1, 23.8, 1.0, bidirectional: true);
        Assert.NotNull(reverseFound);
        Assert.Equal("CourtyardArch", reverseFound.GetValueOrDefault().Label);
        Assert.Null(graph.FindNearestPortal(1, 23.8, 1.0, bidirectional: false));

        DepthTransitionSample start = graph.EvaluateTransition(portals[0], fromLane: 0, t: 0.0, arcLead: 2.0, yArcLift: 0.6);
        DepthTransitionSample mid = graph.EvaluateTransition(portals[0], fromLane: 0, t: 0.5, arcLead: 2.0, yArcLift: 0.6);
        DepthTransitionSample end = graph.EvaluateTransition(portals[0], fromLane: 0, t: 1.0, arcLead: 2.0, yArcLift: 0.6);

        Assert.Equal(0.0, start.ZOffset, 12);
        Assert.Equal(-3.1, mid.ZOffset, 12);
        Assert.Equal(-6.2, end.ZOffset, 12);
        Assert.Equal(1.0, start.Y, 12);
        Assert.Equal(1.6, mid.Y, 12);
        Assert.Equal(1.0, end.Y, 12);
        Assert.Equal(23.0, start.ArcLength, 12);
        Assert.Equal(24.0, mid.ArcLength, 12);
        Assert.Equal(25.0, end.ArcLength, 12);
        AssertVectorClose(graph.MapLanePointToWorld(0, 23.0, 1.0), start.WorldPosition, 1e-10);
        AssertVectorClose(graph.MapLanePointToWorld(1, 25.0, 1.0), end.WorldPosition, 1e-10);

        // Strictly monotonic depth progress with ease-in / ease-out slope slower at endpoints than midpoint.
        double prevZ = start.ZOffset;
        double dStart = Math.Abs(graph.EvaluateTransition(portals[0], 0, 0.05).ZOffset - start.ZOffset);
        double dMid = Math.Abs(graph.EvaluateTransition(portals[0], 0, 0.55).ZOffset - graph.EvaluateTransition(portals[0], 0, 0.50).ZOffset);
        Assert.True(dMid > dStart * 3.0);

        for (int i = 1; i <= 20; i++)
        {
            DepthTransitionSample sample = graph.EvaluateTransition(portals[0], 0, i / 20.0);
            Assert.True(sample.ZOffset <= prevZ + 1e-12);
            Assert.True(sample.WorldPosition.IsFinite);
            prevZ = sample.ZOffset;
        }
    }

    [Fact]
    public void CurveManifoldWarp3d_WarpBufferPreservesInvariantsAndRotatesNormals()
    {
        BishopFrameCurve3d curve = BishopFrameCurve3d.CreateVigilShowcaseCurve();
        NextGenMeshBuffer flat = BuildFlatWallPatch(s0: 12.0, s1: 28.0, y0: 0.0, y1: 5.0, z: 0.5, segsX: 16, segsY: 4);

        NextGenMeshBuffer warped = CurveManifoldWarp3d.WarpBuffer(flat, curve, baseZOffset: -1.5, recomputeSmoothNormals: false);
        Assert.Equal(flat.VertexCount, warped.VertexCount);
        Assert.Equal(flat.TriangleCount, warped.TriangleCount);
        Assert.True(warped.AllFinite());

        for (int i = 0; i < flat.VertexCount; i++)
        {
            Vector3d lp = flat.Positions[i];
            CurveFrame3d frame = curve.SampleAtArcLength(lp.x);
            AssertVectorClose(frame.LocalToWorld(lp.y, lp.z - 1.5), warped.Positions[i], 1e-10);
            AssertVectorClose(frame.Side, warped.Normals[i], 1e-9);
            Assert.InRange(Math.Abs(warped.Normals[i].Length - 1.0), 0.0, 1e-9);
            Assert.Equal(flat.Uvs[i].x, warped.Uvs[i].x, 12);
            Assert.Equal(flat.Uvs[i].y, warped.Uvs[i].y, 12);
        }

        NextGenMeshBuffer warpedSmooth = CurveManifoldWarp3d.WarpBuffer(flat, curve, baseZOffset: -1.5, recomputeSmoothNormals: true);
        Assert.True(warpedSmooth.AllFinite());
        for (int i = 0; i < warpedSmooth.VertexCount; i++)
        {
            CurveFrame3d frame = curve.SampleAtArcLength(flat.Positions[i].x);
            Assert.InRange(Math.Abs(warpedSmooth.Normals[i].Length - 1.0), 0.0, 1e-9);
            Assert.True(warpedSmooth.Normals[i].Dot(frame.Side) > 0.95);
        }

        // Degenerate zero normal falls back cleanly without NaN.
        var badNormalMesh = new NextGenMeshBuffer();
        badNormalMesh.AddVertex(new Vector3d(5, 1, 0), Vector3d.Zero, Vector2d.Zero, Vector4f.One);
        NextGenMeshBuffer warpedBad = CurveManifoldWarp3d.WarpBuffer(badNormalMesh, curve);
        Assert.True(warpedBad.AllFinite());
        Assert.InRange(Math.Abs(warpedBad.Normals[0].Length - 1.0), 0.0, 1e-9);
    }

    [Fact]
    public void BuildCurvedTerrainStrip_IsWatertightPositiveVolumeWithValidUvsAndVertexColors()
    {
        BishopFrameCurve3d curve = BishopFrameCurve3d.CreateVigilShowcaseCurve();
        NextGenMeshBuffer strip = CurveManifoldWarp3d.BuildCurvedTerrainStrip(
            curve,
            s0: 6.0,
            s1: 42.0,
            topY: 1.2,
            thickness: 0.9,
            zBack: -3.2,
            zFront: 1.8,
            segsPerMeter: 2);

        Assert.True(strip.VertexCount > 0);
        Assert.True(strip.TriangleCount > 0);
        Assert.True(strip.AllFinite());

        double signedVol = ComputeSignedVolume(strip);
        Assert.True(signedVol > 100.0, $"Expected positive closed volume > 100 m³, got {signedVol:F3}.");

        // Verify all normals unit length, triangle areas positive, UV spans match world arc length,
        // and AO/rim colors sit inside [0, 1] with front brighter than back and top higher rim than soffit.
        double maxFrontAo = 0.0;
        double minBackAo = 1.0;
        double maxTopRim = 0.0;
        double minBotRim = 1.0;
        double maxU = 0.0;

        for (int i = 0; i < strip.VertexCount; i++)
        {
            Assert.InRange(Math.Abs(strip.Normals[i].Length - 1.0), 0.0, 1e-9);
            Vector4f c = strip.Colors[i];
            Assert.InRange(c.x, 0.0f, 1.0f);
            Assert.InRange(c.y, 0.0f, 1.0f);
            Assert.InRange(c.z, 0.0f, 1.0f);
            Assert.InRange(c.w, 0.0f, 1.0f);
            if (strip.Normals[i].y > 0.9)
            {
                maxTopRim = Math.Max(maxTopRim, c.y);
                maxFrontAo = Math.Max(maxFrontAo, c.x);
                minBackAo = Math.Min(minBackAo, c.x);
            }
            if (strip.Normals[i].y < -0.9)
                minBotRim = Math.Min(minBotRim, c.y);
            maxU = Math.Max(maxU, strip.Uvs[i].x);
        }

        Assert.True(maxFrontAo > minBackAo + 0.35);
        Assert.True(maxTopRim > 0.95);
        Assert.True(minBotRim < 0.05);
        Assert.InRange(maxU, 35.0, 42.0);

        for (int t = 0; t < strip.TriangleCount; t++)
        {
            Vector3d p0 = strip.Positions[strip.Indices[t * 3]];
            Vector3d p1 = strip.Positions[strip.Indices[t * 3 + 1]];
            Vector3d p2 = strip.Positions[strip.Indices[t * 3 + 2]];
            double doubleArea = (p1 - p0).Cross(p2 - p0).Length;
            Assert.True(doubleArea > 1e-9, $"Degenerate triangle {t}.");
        }

        // Verify geometrically closed edges by quantized vertex position (every undirected edge has count 2).
        var edgeCounts = new Dictionary<(long, long, long, long, long, long), int>();
        for (int t = 0; t < strip.TriangleCount; t++)
        {
            var q0 = Quantize(strip.Positions[strip.Indices[t * 3]]);
            var q1 = Quantize(strip.Positions[strip.Indices[t * 3 + 1]]);
            var q2 = Quantize(strip.Positions[strip.Indices[t * 3 + 2]]);
            AddEdge(edgeCounts, q0, q1);
            AddEdge(edgeCounts, q1, q2);
            AddEdge(edgeCounts, q2, q0);
        }

        Assert.All(edgeCounts.Values, count => Assert.Equal(2, count));

        // Degenerate zero-length strip returns empty buffer cleanly.
        NextGenMeshBuffer empty = CurveManifoldWarp3d.BuildCurvedTerrainStrip(curve, 10.0, 10.0, 0.0, 1.0, -1.0, 1.0);
        Assert.Equal(0, empty.VertexCount);
        Assert.Equal(0, empty.TriangleCount);
    }

    [Fact]
    public void Generation_IsBitDeterministicAcrossRepeatedRuns()
    {
        BishopFrameCurve3d c1 = BishopFrameCurve3d.CreateVigilShowcaseCurve();
        BishopFrameCurve3d c2 = BishopFrameCurve3d.CreateVigilShowcaseCurve();

        Assert.Equal(c1.TotalLength, c2.TotalLength);
        Assert.Equal(c1.SampleCount, c2.SampleCount);
        for (int i = 0; i < c1.SampleCount; i++)
            Assert.Equal(c1.Samples[i], c2.Samples[i]);

        NextGenMeshBuffer s1 = CurveManifoldWarp3d.BuildCurvedTerrainStrip(c1, 0.0, 30.0, 0.5, 0.8, -2.5, 1.5, segsPerMeter: 2);
        NextGenMeshBuffer s2 = CurveManifoldWarp3d.BuildCurvedTerrainStrip(c2, 0.0, 30.0, 0.5, 0.8, -2.5, 1.5, segsPerMeter: 2);

        Assert.Equal(s1.VertexCount, s2.VertexCount);
        Assert.Equal(s1.TriangleCount, s2.TriangleCount);
        for (int i = 0; i < s1.VertexCount; i++)
        {
            Assert.Equal(s1.Positions[i], s2.Positions[i]);
            Assert.Equal(s1.Normals[i], s2.Normals[i]);
            Assert.Equal(s1.Uvs[i], s2.Uvs[i]);
            Assert.Equal(s1.Colors[i], s2.Colors[i]);
        }
        Assert.Equal(s1.Indices, s2.Indices);
    }

    private static BishopFrameCurve3d CreateShowcaseVariant(bool lockWorldUp)
    {
        if (lockWorldUp)
            return BishopFrameCurve3d.CreateVigilShowcaseCurve();

        BishopFrameCurve3d baseCurve = BishopFrameCurve3d.CreateVigilShowcaseCurve();
        return new BishopFrameCurve3d(baseCurve.ControlPoints, baseCurve.SamplesPerSegment, lockWorldUp: false);
    }

    private static NextGenMeshBuffer BuildFlatWallPatch(
        double s0, double s1, double y0, double y1, double z, int segsX, int segsY)
    {
        var mesh = new NextGenMeshBuffer();
        for (int iy = 0; iy <= segsY; iy++)
        {
            double fy = (double)iy / segsY;
            double y = y0 + (y1 - y0) * fy;
            for (int ix = 0; ix <= segsX; ix++)
            {
                double fx = (double)ix / segsX;
                double s = s0 + (s1 - s0) * fx;
                mesh.AddVertex(new Vector3d(s, y, z), Vector3d.AxisZ, new Vector2d(s - s0, y - y0), Vector4f.One);
            }
        }

        int stride = segsX + 1;
        for (int iy = 0; iy < segsY; iy++)
        {
            for (int ix = 0; ix < segsX; ix++)
            {
                int a = iy * stride + ix;
                int b = a + 1;
                int c = a + stride + 1;
                int d = a + stride;
                mesh.AddQuad(a, b, c, d);
            }
        }
        return mesh;
    }

    private static double ComputeSignedVolume(NextGenMeshBuffer mesh)
    {
        double vol6 = 0.0;
        for (int t = 0; t < mesh.TriangleCount; t++)
        {
            Vector3d a = mesh.Positions[mesh.Indices[t * 3]];
            Vector3d b = mesh.Positions[mesh.Indices[t * 3 + 1]];
            Vector3d c = mesh.Positions[mesh.Indices[t * 3 + 2]];
            vol6 += a.Dot(b.Cross(c));
        }
        return vol6 / 6.0;
    }

    private static (long, long, long) Quantize(Vector3d p)
        => ((long)Math.Round(p.x * 1e6), (long)Math.Round(p.y * 1e6), (long)Math.Round(p.z * 1e6));

    private static void AddEdge(
        Dictionary<(long, long, long, long, long, long), int> counts,
        (long, long, long) a,
        (long, long, long) b)
    {
        var key = a.CompareTo(b) <= 0
            ? (a.Item1, a.Item2, a.Item3, b.Item1, b.Item2, b.Item3)
            : (b.Item1, b.Item2, b.Item3, a.Item1, a.Item2, a.Item3);
        counts[key] = counts.GetValueOrDefault(key) + 1;
    }

    private static void AssertOrthonormalRightHanded(CurveFrame3d f)
    {
        Assert.True(f.Position.IsFinite);
        Assert.True(f.Tangent.IsFinite);
        Assert.True(f.Up.IsFinite);
        Assert.True(f.Side.IsFinite);
        Assert.True(double.IsFinite(f.ArcLength));

        Assert.InRange(Math.Abs(f.Tangent.Length - 1.0), 0.0, FrameTol);
        Assert.InRange(Math.Abs(f.Up.Length - 1.0), 0.0, FrameTol);
        Assert.InRange(Math.Abs(f.Side.Length - 1.0), 0.0, FrameTol);

        Assert.InRange(Math.Abs(f.Tangent.Dot(f.Up)), 0.0, FrameTol);
        Assert.InRange(Math.Abs(f.Tangent.Dot(f.Side)), 0.0, FrameTol);
        Assert.InRange(Math.Abs(f.Up.Dot(f.Side)), 0.0, FrameTol);

        double det = f.Tangent.Dot(f.Up.Cross(f.Side));
        Assert.InRange(Math.Abs(det - 1.0), 0.0, FrameTol);
        AssertVectorClose(f.Tangent.Cross(f.Up), f.Side, FrameTol);
    }

    private static void AssertVectorClose(Vector3d expected, Vector3d actual, double tol)
    {
        Assert.InRange(Math.Abs(expected.x - actual.x), 0.0, tol);
        Assert.InRange(Math.Abs(expected.y - actual.y), 0.0, tol);
        Assert.InRange(Math.Abs(expected.z - actual.z), 0.0, tol);
    }
}
