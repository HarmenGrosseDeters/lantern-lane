using System.Diagnostics;
using g3;
using LanternLane.Vigil.Core.Vigil25DNext;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class Vigil25DNextCutawayTests
{
    [Fact]
    public void BuildGothicVillaWing_IsWatertightMultiStorySolidWithAllMaterials()
    {
        SolidArchitectureShell shell = LiveCrossSection3d.BuildGothicVillaWing(28.0, 58.0);

        Assert.True(shell.BlockCount >= 20);
        Assert.True(shell.TriangleCount > 500);

        for (int i = 0; i < shell.Blocks.Count; i++)
        {
            SolidArchitectureBlock block = shell.Blocks[i];
            Assert.True(block.IsWatertight(), $"Block '{block.Name}' (id={block.SolidId}) is not watertight.");
            Assert.True(block.ComputeSignedVolume() > 0.0, $"Block '{block.Name}' must have positive signed volume.");
        }

        Assert.True(shell.IsWatertight());
        Assert.True(shell.ComputeTotalSignedVolume() > 100.0);

        // Verify expected architectural envelope: cellar below -2.2, hall 0..7.4, roof ridge at 11.2.
        Assert.InRange(shell.Bounds.Min.x, 28.0 - 1e-6, 28.0 + 1e-6);
        Assert.InRange(shell.Bounds.Max.x, 58.0 - 1e-6, 58.0 + 1e-6);
        Assert.True(shell.Bounds.Min.y < -2.2);
        Assert.InRange(shell.Bounds.Max.y, 11.2 - 1e-6, 11.2 + 1e-6);
        Assert.True(shell.Bounds.Min.z < -6.8); // Rear eave overhang.
        Assert.True(shell.Bounds.Max.z > 2.4);  // Front stepped buttresses.

        // All architectural surface material tags (0, 1, 2) must be present.
        var mats = new HashSet<int>();
        foreach (SolidTriangle tri in shell.Triangles)
            mats.Add(tri.MaterialId);
        Assert.Contains(SolidArchitectureShell.MaterialExteriorStone, mats);
        Assert.Contains(SolidArchitectureShell.MaterialRoofSlate, mats);
        Assert.Contains(SolidArchitectureShell.MaterialInteriorVaulted, mats);

        // Verify lossless manifold DMesh3 conversion with zero boundary edges per welded block.
        DMesh3 dmesh = shell.ToDMesh3(weldPerBlock: true);
        Assert.Equal(shell.TriangleCount, dmesh.TriangleCount);
        foreach (int eid in dmesh.EdgeIndices())
            Assert.False(dmesh.IsBoundaryEdge(eid), $"Exported DMesh3 edge {eid} is open/boundary.");
    }

    [Fact]
    public void SliceWithPlane_FrontWallCut_KeepsHalfSpaceAndGeneratesValidBeveledCaps()
    {
        SolidArchitectureShell shell = LiveCrossSection3d.BuildGothicVillaWing(28.0, 58.0);
        Vector3d origin = new(0.0, 0.0, 1.95);
        Vector3d normal = new(0.0, 0.0, -1.0); // Keep z <= 1.95; cap normal is +Z.

        LiveCrossSection3d.SliceWithPlane(shell, origin, normal, out NextGenMeshBuffer body, out NextGenMeshBuffer caps);

        AssertValidMesh(body);
        AssertValidMesh(caps);
        Assert.True(body.TriangleCount > 0);
        Assert.True(caps.TriangleCount > 0);

        // Kept mesh vertices must satisfy Dot(p - origin, normal) >= -1e-6.
        for (int i = 0; i < body.VertexCount; i++)
        {
            double dist = (body.Positions[i] - origin).Dot(normal);
            Assert.True(dist >= -1e-6, $"Vertex {i} protruded past cut plane by {-dist}.");
        }

        // Cap vertices must lie on the cut plane with outward normal -normal, seam highlight g=1, and bevel gradient in r.
        Vector3d expectedNormal = -normal.Normalized;
        float minR = float.MaxValue;
        float maxR = float.MinValue;
        for (int i = 0; i < caps.VertexCount; i++)
        {
            double dist = (caps.Positions[i] - origin).Dot(normal);
            Assert.InRange(dist, -1e-6, 1e-6);
            Assert.True((caps.Normals[i] - expectedNormal).Length <= 1e-6);
            Assert.Equal(1.0f, caps.Colors[i].y);
            Assert.InRange(caps.Colors[i].x, 0.30f, 1.0f);
            minR = Math.Min(minR, caps.Colors[i].x);
            maxR = Math.Max(maxR, caps.Colors[i].x);
        }

        Assert.True(maxR >= 0.98f, $"Expected bright cut-edge bevel near 1.0, got {maxR}.");
        Assert.True(minR <= 0.60f, $"Expected darkened inner masonry core < 0.60, got {minR}.");
        Assert.True(ComputeTotalArea(caps) > 100.0);
    }

    [Fact]
    public void SliceWithPlane_HollowBoxWall_MatchesExactAnalyticalCrossSectionArea()
    {
        // Build a single closed watertight hollow rectangular frame (outer 10x6x1, inner opening 6x3x1).
        SolidArchitectureShell shell = BuildSingleBlockHollowFrame(
            x0: 0.0, x1: 10.0,
            y0: 0.0, y1: 6.0,
            hx0: 2.0, hx1: 8.0,
            hy0: 1.5, hy1: 4.5,
            z0: 0.0, z1: 1.0);

        Assert.True(shell.IsWatertight());

        // Vertical Z-slice through the hollow frame: outer loop + inner hole loop => 10*6 - 6*3 = 42.0 m^2.
        LiveCrossSection3d.SliceWithPlane(
            shell,
            new Vector3d(0.0, 0.0, 0.5),
            new Vector3d(0.0, 0.0, -1.0),
            out NextGenMeshBuffer zBody,
            out NextGenMeshBuffer zCaps);

        AssertValidMesh(zBody);
        AssertValidMesh(zCaps);
        Assert.InRange(ComputeTotalArea(zCaps), 42.0 - 1e-5, 42.0 + 1e-5);

        // Horizontal Y-slice through the two vertical piers: (2.0 + 2.0) * 1.0 = 4.0 m^2.
        LiveCrossSection3d.SliceWithPlane(
            shell,
            new Vector3d(0.0, 3.0, 0.0),
            new Vector3d(0.0, -1.0, 0.0),
            out NextGenMeshBuffer yBody,
            out NextGenMeshBuffer yCaps);

        AssertValidMesh(yBody);
        AssertValidMesh(yCaps);
        Assert.InRange(ComputeTotalArea(yCaps), 4.0 - 1e-5, 4.0 + 1e-5);
    }

    [Fact]
    public void SliceWithPlane_BackWallThreeLancetOpenings_MatchesAnalyticalPiercedArea()
    {
        SolidArchitectureShell full = LiveCrossSection3d.BuildGothicVillaWing(28.0, 58.0);

        // Extract only the pierced back wall block to verify the 3 Gothic lancet hole loops analytically.
        SolidArchitectureBlock backWallBlock = full.Blocks.First(b => b.Name == "grand_hall_back_wall");
        var solo = new SolidArchitectureShell();
        int sid = solo.BeginBlock(backWallBlock.Name);
        foreach (SolidTriangle t in backWallBlock.Triangles)
            solo.AddTriangle(sid, t.A, t.B, t.C, t.NormalA, t.NormalB, t.NormalC, t.UvA, t.UvB, t.UvC, t.MaterialId);
        solo.FinalizeBounds();

        Assert.True(solo.IsWatertight());

        // Expected cross-section area equals total exterior +Z face area of the pierced wall.
        double expectedFaceArea = 0.0;
        foreach (SolidTriangle t in backWallBlock.Triangles)
        {
            if (t.ComputeGeometricNormal().z > 0.9)
                expectedFaceArea += t.ComputeArea();
        }
        Assert.True(expectedFaceArea < 30.0 * 7.4 - 15.0); // Confirm 3 real openings cut cleanly through wall.

        // Slice straight down the middle of the 0.85 m back wall (z = -6.8 + 0.425).
        LiveCrossSection3d.SliceWithPlane(
            solo,
            new Vector3d(0.0, 0.0, -6.8 + 0.425),
            new Vector3d(0.0, 0.0, -1.0),
            out NextGenMeshBuffer body,
            out NextGenMeshBuffer caps);

        AssertValidMesh(body);
        AssertValidMesh(caps);
        double capArea = ComputeTotalArea(caps);
        Assert.InRange(capArea, expectedFaceArea - 1e-4, expectedFaceArea + 1e-4);
    }

    [Fact]
    public void SliceWithPlane_HorizontalFloorPlanAndObliquePlane_ProduceValidCappedSlices()
    {
        SolidArchitectureShell shell = LiveCrossSection3d.BuildGothicVillaWing(28.0, 58.0);

        // Horizontal slice through lancet windows & buttresses at y = 3.2 m.
        LiveCrossSection3d.SliceWithPlane(
            shell,
            new Vector3d(0.0, 3.2, 0.0),
            new Vector3d(0.0, -1.0, 0.0),
            out NextGenMeshBuffer hBody,
            out NextGenMeshBuffer hCaps);

        AssertValidMesh(hBody);
        AssertValidMesh(hCaps);
        Assert.True(ComputeTotalArea(hCaps) > 30.0);
        for (int i = 0; i < hBody.VertexCount; i++)
            Assert.True(hBody.Positions[i].y <= 3.2 + 1e-6);

        // Oblique tilted diagonal cutaway plane.
        Vector3d obliqueOrigin = new(43.0, 3.5, 0.0);
        Vector3d obliqueNormal = new Vector3d(-0.6, -0.35, -0.72).Normalized;
        LiveCrossSection3d.SliceWithPlane(
            shell,
            obliqueOrigin,
            obliqueNormal,
            out NextGenMeshBuffer oBody,
            out NextGenMeshBuffer oCaps);

        AssertValidMesh(oBody);
        AssertValidMesh(oCaps);
        Assert.True(ComputeTotalArea(oCaps) > 10.0);
        for (int i = 0; i < oBody.VertexCount; i++)
            Assert.True((oBody.Positions[i] - obliqueOrigin).Dot(obliqueNormal) >= -1e-6);
        for (int i = 0; i < oCaps.VertexCount; i++)
            Assert.InRange((oCaps.Positions[i] - obliqueOrigin).Dot(obliqueNormal), -1e-5, 1e-5);
    }

    [Fact]
    public void SliceWithPlane_MissGrazingAndDegenerateInputs_ReturnValidMeshesWithoutExceptions()
    {
        SolidArchitectureShell shell = LiveCrossSection3d.BuildGothicVillaWing(28.0, 58.0);

        // Completely kept (plane well in front of facade).
        LiveCrossSection3d.SliceWithPlane(shell, new Vector3d(0, 0, 20.0), new Vector3d(0, 0, -1),
            out NextGenMeshBuffer allBody, out NextGenMeshBuffer allCaps);
        Assert.Equal(shell.TriangleCount, allBody.TriangleCount);
        Assert.Equal(0, allCaps.TriangleCount);

        // Completely discarded (plane well behind eave overhang).
        LiveCrossSection3d.SliceWithPlane(shell, new Vector3d(0, 0, -20.0), new Vector3d(0, 0, -1),
            out NextGenMeshBuffer noneBody, out NextGenMeshBuffer noneCaps);
        Assert.Equal(0, noneBody.TriangleCount);
        Assert.Equal(0, noneCaps.TriangleCount);

        // Tangential grazing plane touching outermost buttress face without straddling any block.
        LiveCrossSection3d.SliceWithPlane(shell, new Vector3d(0, 0, shell.Bounds.Max.z), new Vector3d(0, 0, -1),
            out NextGenMeshBuffer grazeBody, out NextGenMeshBuffer grazeCaps);
        AssertValidMesh(grazeBody);
        Assert.Equal(shell.TriangleCount, grazeBody.TriangleCount);
        Assert.Equal(0, grazeCaps.TriangleCount);

        // Zero and NaN normals must fail gracefully with valid empty buffers.
        LiveCrossSection3d.SliceWithPlane(shell, Vector3d.Zero, Vector3d.Zero,
            out NextGenMeshBuffer zeroBody, out NextGenMeshBuffer zeroCaps);
        Assert.Equal(0, zeroBody.TriangleCount);
        Assert.Equal(0, zeroCaps.TriangleCount);

        LiveCrossSection3d.SliceWithPlane(shell, new Vector3d(double.NaN, 0, 0), new Vector3d(0, 0, -1),
            out NextGenMeshBuffer nanBody, out NextGenMeshBuffer nanCaps);
        Assert.Equal(0, nanBody.TriangleCount);
        Assert.Equal(0, nanCaps.TriangleCount);
    }

    [Fact]
    public void SliceWithCutawayBox_SolidWall_MatchesExactAnalyticalCapAreas()
    {
        var wall = new SolidArchitectureShell();
        int wid = wall.BeginBlock("front_wall");
        wall.AddBox(wid, 0.0, 10.0, 0.0, 7.0, 0.0, 0.85, SolidArchitectureShell.MaterialExteriorStone);
        wall.FinalizeBounds();

        // Through-cut (cutZ = -1.0 pierces completely behind wall): 2*(4*0.85) + 2*(6*0.85) = 17.0 m^2.
        LiveCrossSection3d.SliceWithCutawayBox(
            wall, 2.0, 8.0, 1.0, 5.0, -1.0,
            out NextGenMeshBuffer throughShell, out NextGenMeshBuffer throughCaps);

        AssertValidMesh(throughShell);
        AssertValidMesh(throughCaps);
        Assert.InRange(ComputeTotalArea(throughCaps), 17.0 - 1e-5, 17.0 + 1e-5);
        AssertNoTriangleInsideCutawayBox(throughShell, 2.0, 8.0, 1.0, 5.0, -1.0);

        // Partial-depth cut (cutZ = 0.40 leaves 0.40 m intact behind cut, removes 0.45 m depth):
        // Side caps = 2*(4*0.45) + 2*(6*0.45) = 9.0 m^2; back cap = 6*4 = 24.0 m^2; total = 33.0 m^2.
        LiveCrossSection3d.SliceWithCutawayBox(
            wall, 2.0, 8.0, 1.0, 5.0, 0.40,
            out NextGenMeshBuffer partialShell, out NextGenMeshBuffer partialCaps);

        AssertValidMesh(partialShell);
        AssertValidMesh(partialCaps);
        Assert.InRange(ComputeTotalArea(partialCaps), 33.0 - 1e-5, 33.0 + 1e-5);
        AssertNoTriangleInsideCutawayBox(partialShell, 2.0, 8.0, 1.0, 5.0, 0.40);
    }

    [Fact]
    public void SliceWithCutawayBox_MovingWindow_OpensPreservesFlanksAndClosesSeamlessly()
    {
        SolidArchitectureShell shell = LiveCrossSection3d.BuildGothicVillaWing(28.0, 58.0);

        // Closed window (minX == maxX) leaves full facade intact with zero caps.
        LiveCrossSection3d.SliceWithCutawayBox(shell, 43.0, 43.0, 0.0, 6.0, 1.2,
            out NextGenMeshBuffer closedShell, out NextGenMeshBuffer closedCaps);
        Assert.Equal(shell.TriangleCount, closedShell.TriangleCount);
        Assert.Equal(0, closedCaps.TriangleCount);

        // Window sweeping left-to-right across the wing: completely outside -> inside -> completely outside.
        (double minX, double maxX, bool expectOpen)[] steps =
        {
            (10.0, 20.0, false),
            (36.0, 48.0, true),
            (40.0, 52.0, true),
            (66.0, 76.0, false)
        };

        foreach (var step in steps)
        {
            LiveCrossSection3d.SliceWithCutawayBox(
                shell, step.minX, step.maxX, -1.0, 8.5, 1.2,
                out NextGenMeshBuffer vis, out NextGenMeshBuffer caps);

            AssertValidMesh(vis);
            AssertValidMesh(caps);

            if (!step.expectOpen)
            {
                Assert.Equal(shell.TriangleCount, vis.TriangleCount);
                Assert.Equal(0, caps.TriangleCount);
            }
            else
            {
                Assert.True(caps.TriangleCount > 0);
                Assert.True(ComputeTotalArea(caps) > 15.0);
                AssertNoTriangleInsideCutawayBox(vis, step.minX, step.maxX, -1.0, 8.5, 1.2);

                // Outer stone facade & pitched roof remain intact on both left and right outside the window.
                bool hasIntactFrontLeft = false;
                bool hasIntactFrontRight = false;
                for (int i = 0; i < vis.VertexCount; i++)
                {
                    Vector3d p = vis.Positions[i];
                    if (p.z > 2.35 && p.x < step.minX) hasIntactFrontLeft = true;
                    if (p.z > 2.35 && p.x > step.maxX) hasIntactFrontRight = true;
                }
                Assert.True(hasIntactFrontLeft, "Left outer facade must stay intact outside cutaway window.");
                Assert.True(hasIntactFrontRight, "Right outer facade must stay intact outside cutaway window.");

                for (int i = 0; i < caps.VertexCount; i++)
                {
                    Assert.Equal(1.0f, caps.Colors[i].y);
                    Assert.InRange(caps.Colors[i].x, 0.30f, 1.0f);
                }
            }
        }
    }

    [Fact]
    public void Slicers_AreBitDeterministicAndFast()
    {
        SolidArchitectureShell shellA = LiveCrossSection3d.BuildGothicVillaWing(28.0, 58.0);
        SolidArchitectureShell shellB = LiveCrossSection3d.BuildGothicVillaWing(28.0, 58.0);

        LiveCrossSection3d.SliceWithPlane(shellA, new Vector3d(0, 0, 1.9), new Vector3d(0, 0, -1),
            out NextGenMeshBuffer pBodyA, out NextGenMeshBuffer pCapsA);
        LiveCrossSection3d.SliceWithPlane(shellB, new Vector3d(0, 0, 1.9), new Vector3d(0, 0, -1),
            out NextGenMeshBuffer pBodyB, out NextGenMeshBuffer pCapsB);
        AssertMeshesBitEqual(pBodyA, pBodyB);
        AssertMeshesBitEqual(pCapsA, pCapsB);

        LiveCrossSection3d.SliceWithCutawayBox(shellA, 37.0, 49.0, -0.5, 8.2, 1.2,
            out NextGenMeshBuffer bBodyA, out NextGenMeshBuffer bCapsA);
        LiveCrossSection3d.SliceWithCutawayBox(shellB, 37.0, 49.0, -0.5, 8.2, 1.2,
            out NextGenMeshBuffer bBodyB, out NextGenMeshBuffer bCapsB);
        AssertMeshesBitEqual(bBodyA, bBodyB);
        AssertMeshesBitEqual(bCapsA, bCapsB);

        // Warm-up JIT and verify interactive slicing speed stays comfortably responsive.
        var sw = Stopwatch.StartNew();
        const int iterations = 10;
        for (int i = 0; i < iterations; i++)
        {
            LiveCrossSection3d.SliceWithCutawayBox(shellA, 34.0 + i * 0.5, 46.0 + i * 0.5, -0.5, 8.2, 1.2,
                out NextGenMeshBuffer _, out NextGenMeshBuffer _);
        }
        sw.Stop();
        double avgMs = sw.Elapsed.TotalMilliseconds / iterations;
        Assert.True(avgMs < 50.0, $"Expected fast dynamic cutaway slice, got {avgMs:F2} ms avg (unoptimized/debug guard).");
    }

    // --- Test Helpers ---

    private static SolidArchitectureShell BuildSingleBlockHollowFrame(
        double x0, double x1, double y0, double y1,
        double hx0, double hx1, double hy0, double hy1,
        double z0, double z1)
    {
        var shell = new SolidArchitectureShell();
        int id = shell.BeginBlock("hollow_frame");
        const int mat = SolidArchitectureShell.MaterialExteriorStone;

        void AddFrontBackQuad(double ax0, double ax1, double ay0, double ay1)
        {
            shell.AddQuad(id, new Vector3d(ax0, ay0, z1), new Vector3d(ax1, ay0, z1), new Vector3d(ax1, ay1, z1), new Vector3d(ax0, ay1, z1), mat);
            shell.AddQuad(id, new Vector3d(ax1, ay0, z0), new Vector3d(ax0, ay0, z0), new Vector3d(ax0, ay1, z0), new Vector3d(ax1, ay1, z0), mat);
        }

        // Front & back faces split cleanly along hole lines (zero T-junctions).
        AddFrontBackQuad(x0, hx0, y0, hy0);
        AddFrontBackQuad(hx0, hx1, y0, hy0);
        AddFrontBackQuad(hx1, x1, y0, hy0);

        AddFrontBackQuad(x0, hx0, hy0, hy1);
        AddFrontBackQuad(hx1, x1, hy0, hy1);

        AddFrontBackQuad(x0, hx0, hy1, y1);
        AddFrontBackQuad(hx0, hx1, hy1, y1);
        AddFrontBackQuad(hx1, x1, hy1, y1);

        // Outer boundary rim matching vertex tiers.
        double[] xs = { x0, hx0, hx1, x1 };
        double[] ys = { y0, hy0, hy1, y1 };
        for (int i = 0; i < 3; i++)
        {
            shell.AddQuad(id, new Vector3d(xs[i], y0, z0), new Vector3d(xs[i + 1], y0, z0), new Vector3d(xs[i + 1], y0, z1), new Vector3d(xs[i], y0, z1), mat);
            shell.AddQuad(id, new Vector3d(xs[i], y1, z1), new Vector3d(xs[i + 1], y1, z1), new Vector3d(xs[i + 1], y1, z0), new Vector3d(xs[i], y1, z0), mat);
            shell.AddQuad(id, new Vector3d(x0, ys[i], z0), new Vector3d(x0, ys[i], z1), new Vector3d(x0, ys[i + 1], z1), new Vector3d(x0, ys[i + 1], z0), mat);
            shell.AddQuad(id, new Vector3d(x1, ys[i], z1), new Vector3d(x1, ys[i], z0), new Vector3d(x1, ys[i + 1], z0), new Vector3d(x1, ys[i + 1], z1), mat);
        }

        // Inner hole reveals facing inward into the opening.
        shell.AddQuad(id, new Vector3d(hx0, hy0, z1), new Vector3d(hx1, hy0, z1), new Vector3d(hx1, hy0, z0), new Vector3d(hx0, hy0, z0), mat); // sill (+Y)
        shell.AddQuad(id, new Vector3d(hx0, hy1, z0), new Vector3d(hx1, hy1, z0), new Vector3d(hx1, hy1, z1), new Vector3d(hx0, hy1, z1), mat); // soffit (-Y)
        shell.AddQuad(id, new Vector3d(hx0, hy0, z1), new Vector3d(hx0, hy0, z0), new Vector3d(hx0, hy1, z0), new Vector3d(hx0, hy1, z1), mat); // left jamb (+X)
        shell.AddQuad(id, new Vector3d(hx1, hy0, z0), new Vector3d(hx1, hy0, z1), new Vector3d(hx1, hy1, z1), new Vector3d(hx1, hy1, z0), mat); // right jamb (-X)

        shell.FinalizeBounds();
        return shell;
    }

    private static void AssertValidMesh(NextGenMeshBuffer mesh)
    {
        Assert.True(mesh.AllFinite(), "Mesh contains NaN or Infinity.");
        Assert.Equal(mesh.VertexCount, mesh.Normals.Count);
        Assert.Equal(mesh.VertexCount, mesh.Uvs.Count);
        Assert.Equal(mesh.VertexCount, mesh.Colors.Count);
        Assert.Equal(0, mesh.Indices.Count % 3);

        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            int ia = mesh.Indices[i];
            int ib = mesh.Indices[i + 1];
            int ic = mesh.Indices[i + 2];
            Assert.InRange(ia, 0, mesh.VertexCount - 1);
            Assert.InRange(ib, 0, mesh.VertexCount - 1);
            Assert.InRange(ic, 0, mesh.VertexCount - 1);

            Vector3d a = mesh.Positions[ia];
            Vector3d b = mesh.Positions[ib];
            Vector3d c = mesh.Positions[ic];
            double area = 0.5 * (b - a).Cross(c - a).Length;
            Assert.True(area > 1e-11, $"Degenerate triangle {i / 3} with area {area}.");
        }
    }

    private static double ComputeTotalArea(NextGenMeshBuffer mesh)
    {
        double area = 0.0;
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            Vector3d a = mesh.Positions[mesh.Indices[i]];
            Vector3d b = mesh.Positions[mesh.Indices[i + 1]];
            Vector3d c = mesh.Positions[mesh.Indices[i + 2]];
            area += 0.5 * (b - a).Cross(c - a).Length;
        }
        return area;
    }

    private static void AssertNoTriangleInsideCutawayBox(
        NextGenMeshBuffer mesh,
        double minX, double maxX, double minY, double maxY, double cutZ)
    {
        const double eps = 1e-5;
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            Vector3d a = mesh.Positions[mesh.Indices[i]];
            Vector3d b = mesh.Positions[mesh.Indices[i + 1]];
            Vector3d c = mesh.Positions[mesh.Indices[i + 2]];
            Vector3d centroid = (a + b + c) / 3.0;
            bool inside = centroid.x > minX + eps && centroid.x < maxX - eps &&
                          centroid.y > minY + eps && centroid.y < maxY - eps &&
                          centroid.z > cutZ + eps;
            Assert.False(inside, $"Triangle {i / 3} centroid {centroid} lies strictly inside cutaway box.");
        }
    }

    private static void AssertMeshesBitEqual(NextGenMeshBuffer a, NextGenMeshBuffer b)
    {
        Assert.Equal(a.VertexCount, b.VertexCount);
        Assert.Equal(a.Indices.Count, b.Indices.Count);

        for (int i = 0; i < a.VertexCount; i++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Positions[i].x), BitConverter.DoubleToInt64Bits(b.Positions[i].x));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Positions[i].y), BitConverter.DoubleToInt64Bits(b.Positions[i].y));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Positions[i].z), BitConverter.DoubleToInt64Bits(b.Positions[i].z));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Normals[i].x), BitConverter.DoubleToInt64Bits(b.Normals[i].x));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Normals[i].y), BitConverter.DoubleToInt64Bits(b.Normals[i].y));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Normals[i].z), BitConverter.DoubleToInt64Bits(b.Normals[i].z));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Uvs[i].x), BitConverter.DoubleToInt64Bits(b.Uvs[i].x));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Uvs[i].y), BitConverter.DoubleToInt64Bits(b.Uvs[i].y));
            Assert.Equal(BitConverter.SingleToInt32Bits(a.Colors[i].x), BitConverter.SingleToInt32Bits(b.Colors[i].x));
            Assert.Equal(BitConverter.SingleToInt32Bits(a.Colors[i].y), BitConverter.SingleToInt32Bits(b.Colors[i].y));
            Assert.Equal(BitConverter.SingleToInt32Bits(a.Colors[i].z), BitConverter.SingleToInt32Bits(b.Colors[i].z));
            Assert.Equal(BitConverter.SingleToInt32Bits(a.Colors[i].w), BitConverter.SingleToInt32Bits(b.Colors[i].w));
        }

        for (int i = 0; i < a.Indices.Count; i++)
            Assert.Equal(a.Indices[i], b.Indices[i]);
    }
}
