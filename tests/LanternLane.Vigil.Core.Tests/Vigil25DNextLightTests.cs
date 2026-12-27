using g3;
using LanternLane.Vigil.Core.Vigil25DNext;
using Xunit;
using SoftVisibility2dResult = LanternLane.Vigil.Core.Vigil25DNext.SoftVisibility2dResult;

namespace LanternLane.Vigil.Core.Tests;

public class Vigil25DNextLightTests
{
    private static bool PointInTriangle(Vector2d p, Vector2d a, Vector2d b, Vector2d c, double eps = 1e-6)
    {
        double area = (b - a).Cross(c - a);
        if (Math.Abs(area) <= 1e-12)
            return false;

        double c1 = (b - a).Cross(p - a);
        double c2 = (c - b).Cross(p - b);
        double c3 = (a - c).Cross(p - c);

        if (area > 0.0)
            return c1 >= -eps && c2 >= -eps && c3 >= -eps;
        return c1 <= eps && c2 <= eps && c3 <= eps;
    }

    private static bool CoveredByAnySector(Vector2d p, IReadOnlyList<SoftVisibilitySector> sectors)
    {
        for (int i = 0; i < sectors.Count; i++)
        {
            SoftVisibilitySector s = sectors[i];
            if (PointInTriangle(p, s.Center, s.LeftRayEnd, s.RightRayEnd))
                return true;
        }
        return false;
    }

    private static bool CoveredByMeshSlice(Vector2d p, NextGenMeshBuffer mesh, double targetZ, double zTol = 1e-5)
    {
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            Vector3d a = mesh.Positions[mesh.Indices[i]];
            Vector3d b = mesh.Positions[mesh.Indices[i + 1]];
            Vector3d c = mesh.Positions[mesh.Indices[i + 2]];
            if (Math.Abs(a.z - targetZ) > zTol || Math.Abs(b.z - targetZ) > zTol || Math.Abs(c.z - targetZ) > zTol)
                continue;
            if (PointInTriangle(p, new Vector2d(a.x, a.y), new Vector2d(b.x, b.y), new Vector2d(c.x, c.y)))
                return true;
        }
        return false;
    }

    private static double SumSectorArea(IReadOnlyList<SoftVisibilitySector> sectors)
    {
        double total = 0.0;
        for (int i = 0; i < sectors.Count; i++)
        {
            SoftVisibilitySector s = sectors[i];
            total += 0.5 * Math.Abs((s.LeftRayEnd - s.Center).Cross(s.RightRayEnd - s.Center));
        }
        return total;
    }

    private static double MeshTotalArea3d(NextGenMeshBuffer mesh)
    {
        double total = 0.0;
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            Vector3d a = mesh.Positions[mesh.Indices[i]];
            Vector3d b = mesh.Positions[mesh.Indices[i + 1]];
            Vector3d c = mesh.Positions[mesh.Indices[i + 2]];
            total += 0.5 * (b - a).Cross(c - a).Length;
        }
        return total;
    }

    private static double MeshTotalAreaXY(NextGenMeshBuffer mesh)
    {
        double total = 0.0;
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            Vector3d a = mesh.Positions[mesh.Indices[i]];
            Vector3d b = mesh.Positions[mesh.Indices[i + 1]];
            Vector3d c = mesh.Positions[mesh.Indices[i + 2]];
            Vector2d ab = new(b.x - a.x, b.y - a.y);
            Vector2d ac = new(c.x - a.x, c.y - a.y);
            total += 0.5 * Math.Abs(ab.Cross(ac));
        }
        return total;
    }

    private static void AssertMeshInvariants(NextGenMeshBuffer mesh)
    {
        Assert.True(mesh.AllFinite());
        Assert.Equal(mesh.VertexCount, mesh.Normals.Count);
        Assert.Equal(mesh.VertexCount, mesh.Uvs.Count);
        Assert.Equal(mesh.VertexCount, mesh.Colors.Count);
        Assert.Equal(0, mesh.Indices.Count % 3);

        for (int i = 0; i < mesh.Indices.Count; i++)
        {
            int idx = mesh.Indices[i];
            Assert.InRange(idx, 0, mesh.VertexCount - 1);
        }

        for (int i = 0; i < mesh.VertexCount; i++)
        {
            Assert.InRange(mesh.Normals[i].Length, 0.999, 1.001);
            Assert.InRange(mesh.Uvs[i].x, 0.0, 1.0);
            Assert.InRange(mesh.Uvs[i].y, 0.0, 1.0);
            Assert.InRange(mesh.Colors[i].x, 0.0f, 1.0f);
            Assert.InRange(mesh.Colors[i].y, 0.0f, 1.0f);
            Assert.InRange(mesh.Colors[i].z, 0.0f, 1.0f);
            Assert.InRange(mesh.Colors[i].w, 0.0f, 1.0f);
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

    private static List<OccluderSegment2d> MakeBoxOccluders(double x0, double y0, double x1, double y1)
    {
        return new List<OccluderSegment2d>
        {
            new(new Vector2d(x0, y0), new Vector2d(x1, y0)),
            new(new Vector2d(x1, y0), new Vector2d(x1, y1)),
            new(new Vector2d(x1, y1), new Vector2d(x0, y1)),
            new(new Vector2d(x0, y1), new Vector2d(x0, y0))
        };
    }

    private static bool PointInPolygon(Vector2d p, IReadOnlyList<Vector2d> poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            Vector2d a = poly[i];
            Vector2d b = poly[j];
            bool intersects = (a.y > p.y) != (b.y > p.y) &&
                              p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x;
            if (intersects)
                inside = !inside;
        }
        return inside;
    }

    [Fact]
    public void UnobstructedLightFormsFull360CircleMesh()
    {
        const double radius = 6.0;
        const double zBack = -5.5;
        const double zFront = 0.5;
        var lightPos = new Vector2d(1.5, 2.0);

        SoftVisibility2dResult vis = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(
            lightPos,
            radius,
            lightSourceRadius: 0.25,
            occluders: Array.Empty<OccluderSegment2d>());

        Assert.Equal(VolumetricShadowFrustum3d.DefaultRadialSegments, vis.CoreSectors.Count);
        Assert.Empty(vis.PenumbraWedges);
        Assert.Empty(vis.ShadowBoundaries);

        double expectedCircleArea = Math.PI * radius * radius;
        double actualArea = SumSectorArea(vis.CoreSectors);
        Assert.InRange(actualArea, expectedCircleArea * 0.99, expectedCircleArea);

        // Verify all 8 compass points strictly inside the circle are lit.
        for (int k = 0; k < 8; k++)
        {
            double ang = k * Math.PI * 0.25;
            var probe = lightPos + new Vector2d(Math.Cos(ang), Math.Sin(ang)) * (radius * 0.75);
            Assert.True(CoveredByAnySector(probe, vis.CoreSectors));
        }

        // Verify 3D volumetric frustum spans [zBack, zFront] with clean attributes.
        NextGenMeshBuffer mesh = VolumetricShadowFrustum3d.BuildLanternVolumetricFrustum(
            lightPos,
            radius,
            lightSourceRadius: 0.25,
            occluders: null,
            zBack: zBack,
            zFront: zFront,
            zLight: -0.35,
            midSlices: 3);

        AssertMeshInvariants(mesh);
        Assert.True(mesh.TriangleCount >= VolumetricShadowFrustum3d.DefaultRadialSegments * 5);

        double minZ = mesh.Positions.Min(p => p.z);
        double maxZ = mesh.Positions.Max(p => p.z);
        Assert.Equal(zBack, minZ, 6);
        Assert.Equal(zFront, maxZ, 6);

        // Back wall sheet center has alpha ~ 1 and outer rim has alpha ~ 0.
        bool sawBackCenter = false;
        bool sawBackRim = false;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            if (Math.Abs(mesh.Positions[i].z - zBack) > 1e-6)
                continue;
            Assert.Equal(0.0, mesh.Uvs[i].y, 6);
            if (mesh.Uvs[i].x < 1e-6 && mesh.Colors[i].w > 0.99f) sawBackCenter = true;
            if (mesh.Uvs[i].x > 0.999 && mesh.Colors[i].w < 0.01f) sawBackRim = true;
        }
        Assert.True(sawBackCenter);
        Assert.True(sawBackRim);
    }

    [Fact]
    public void PillarOccluderCastsGenuineShadowBehindIt()
    {
        var lightPos = Vector2d.Zero;
        const double radius = 8.0;
        const double zBack = -5.5;
        List<OccluderSegment2d> pillar = MakeBoxOccluders(-0.5, 2.0, 0.5, 3.0);

        SoftVisibility2dResult vis = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(
            lightPos,
            radius,
            lightSourceRadius: 0.25,
            pillar);

        // Strictly inside shadow behind the pillar: neither core sectors nor penumbra wedges may cover.
        Vector2d[] shadowPoints =
        {
            new(0.0, 4.0),
            new(0.0, 5.5),
            new(0.1, 6.2),
            new(-0.1, 6.2)
        };

        foreach (Vector2d sp in shadowPoints)
        {
            Assert.False(CoveredByAnySector(sp, vis.CoreSectors), $"Core sector leaked into shadow at {sp}");
            Assert.False(CoveredByAnySector(sp, vis.PenumbraWedges), $"Penumbra leaked into umbra at {sp}");
        }

        // Points in front of and beside the pillar remain illuminated.
        Vector2d[] litPoints =
        {
            new(0.0, 1.0),
            new(-2.5, 3.0),
            new(2.5, 3.0),
            new(0.0, -3.0)
        };

        foreach (Vector2d lp in litPoints)
            Assert.True(CoveredByAnySector(lp, vis.CoreSectors), $"Lit point {lp} unexpectedly shadowed");

        // Total lit area must be strictly less than the full unobstructed circle.
        Assert.True(SumSectorArea(vis.CoreSectors) + SumSectorArea(vis.PenumbraWedges) < Math.PI * radius * radius * 0.96);

        // Back-wall volumetric projection sheet must preserve the pillar shadow.
        NextGenMeshBuffer mesh = VolumetricShadowFrustum3d.BuildLanternVolumetricFrustum(
            lightPos, radius, lightSourceRadius: 0.25, pillar, zBack: zBack, zFront: 0.5, zLight: -0.35);

        AssertMeshInvariants(mesh);
        Assert.False(CoveredByMeshSlice(new Vector2d(0.0, 4.0), mesh, zBack));
        Assert.False(CoveredByMeshSlice(new Vector2d(0.0, 5.5), mesh, zBack));
        Assert.True(CoveredByMeshSlice(new Vector2d(0.0, 1.0), mesh, zBack));
    }

    [Fact]
    public void PenumbraWedgesEmittedAtShadowCornersWithValidAlpha()
    {
        var lightPos = Vector2d.Zero;
        const double radius = 9.0;
        var occluders = new List<OccluderSegment2d>
        {
            new(new Vector2d(-0.6, 2.2), new Vector2d(0.6, 2.2))
        };

        SoftVisibility2dResult soft = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(
            lightPos, radius, lightSourceRadius: 0.30, occluders);

        Assert.Equal(2, soft.ShadowBoundaries.Count);
        Assert.Equal(2, soft.PenumbraWedges.Count);

        foreach (SoftVisibilitySector wedge in soft.PenumbraWedges)
        {
            Assert.InRange(wedge.LeftAlpha, 0.0, 1.0);
            Assert.InRange(wedge.RightAlpha, 0.0, 1.0);
            Assert.True(wedge.LeftAlpha > wedge.RightAlpha);
            Assert.True(wedge.LeftRayEnd.Distance(lightPos) <= radius + 1e-5);
            Assert.True(wedge.RightRayEnd.Distance(lightPos) <= radius + 1e-5);
            Assert.True(Math.Abs((wedge.LeftRayEnd - wedge.Center).Cross(wedge.RightRayEnd - wedge.Center)) > 1e-4);
        }

        // Sharp light (zero source radius) keeps boundary rays for ribbons but emits no penumbra wedges.
        SoftVisibility2dResult sharp = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(
            lightPos, radius, lightSourceRadius: 0.0, occluders);
        Assert.Equal(2, sharp.ShadowBoundaries.Count);
        Assert.Empty(sharp.PenumbraWedges);

        // Volumetric frustum must contain tilted ray-ribbon triangles with non-Z normals.
        NextGenMeshBuffer frustum = VolumetricShadowFrustum3d.BuildLanternVolumetricFrustum(
            lightPos, radius, lightSourceRadius: 0.30, occluders, zBack: -5.5, zFront: 0.5, zLight: -0.35);
        AssertMeshInvariants(frustum);
        Assert.Contains(frustum.Normals, n => Math.Abs(n.z) < 0.1);
    }

    [Fact]
    public void OccluderStraddlingAngleZeroWrapAroundHandledCleanly()
    {
        var lightPos = Vector2d.Zero;
        const double radius = 7.0;
        var occluders = new List<OccluderSegment2d>
        {
            new(new Vector2d(2.0, -0.6), new Vector2d(2.0, 0.6))
        };

        SoftVisibility2dResult vis = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(
            lightPos, radius, lightSourceRadius: 0.2, occluders);

        Assert.Equal(2, vis.ShadowBoundaries.Count);
        Assert.Equal(2, vis.PenumbraWedges.Count);
        Assert.False(CoveredByAnySector(new Vector2d(4.5, 0.0), vis.CoreSectors));
        Assert.False(CoveredByAnySector(new Vector2d(4.5, 0.0), vis.PenumbraWedges));
        Assert.True(CoveredByAnySector(new Vector2d(1.0, 0.0), vis.CoreSectors));
        Assert.True(CoveredByAnySector(new Vector2d(-3.0, 0.0), vis.CoreSectors));
    }

    [Fact]
    public void EnclosingBoxProducesZeroFalsePenumbraeAndClipsToWalls()
    {
        List<OccluderSegment2d> room = MakeBoxOccluders(-4.0, -3.0, 4.0, 3.0);
        SoftVisibility2dResult vis = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(
            Vector2d.Zero, radius: 10.0, lightSourceRadius: 0.25, room);

        Assert.Empty(vis.ShadowBoundaries);
        Assert.Empty(vis.PenumbraWedges);
        Assert.Equal(48.0, SumSectorArea(vis.CoreSectors), 2);
        Assert.All(vis.VisibilityPolygon, p => Assert.True(p.Length <= 5.0 + 1e-4));
    }

    [Fact]
    public void ApertureLightShaftsIncreaseAreaWhenShattered()
    {
        var emerald = new Vector3f(0.22f, 0.85f, 0.56f);
        var lightDir = new Vector2d(0.48, -0.88);
        const double zWindow = -4.8;
        const double zFloor = 0.4;

        var intact = new[]
        {
            new ApertureWindow(0.0, 2.0, 2.0, 5.0, emerald, Shattered: false, JaggedHolePoly: null)
        };
        var shatteredFull = new[]
        {
            new ApertureWindow(0.0, 2.0, 2.0, 5.0, emerald, Shattered: true, JaggedHolePoly: null)
        };
        var jaggedPoly = new List<Vector2d>
        {
            new(0.08, 2.15),
            new(1.00, 2.45),
            new(1.92, 2.10),
            new(1.65, 3.55),
            new(1.90, 4.88),
            new(1.05, 4.45),
            new(0.10, 4.90),
            new(0.32, 3.40)
        };
        var shatteredJagged = new[]
        {
            new ApertureWindow(0.0, 2.0, 2.0, 5.0, emerald, Shattered: true, JaggedHolePoly: jaggedPoly)
        };

        NextGenMeshBuffer intactMesh = VolumetricShadowFrustum3d.BuildApertureLightShafts(
            intact, lightDir, occluders: null, zWindow: zWindow, zFloor: zFloor, shaftLength: 8.5, floorY: 0.0);
        NextGenMeshBuffer fullMesh = VolumetricShadowFrustum3d.BuildApertureLightShafts(
            shatteredFull, lightDir, occluders: null, zWindow: zWindow, zFloor: zFloor, shaftLength: 8.5, floorY: 0.0);
        NextGenMeshBuffer jaggedMesh = VolumetricShadowFrustum3d.BuildApertureLightShafts(
            shatteredJagged, lightDir, occluders: null, zWindow: zWindow, zFloor: zFloor, shaftLength: 8.5, floorY: 0.0);

        AssertMeshInvariants(intactMesh);
        AssertMeshInvariants(fullMesh);
        AssertMeshInvariants(jaggedMesh);

        Assert.True(MeshTotalArea3d(fullMesh) > MeshTotalArea3d(intactMesh) * 1.2);
        Assert.True(MeshTotalAreaXY(fullMesh) > MeshTotalAreaXY(intactMesh) * 1.2);
        Assert.True(MeshTotalArea3d(jaggedMesh) > MeshTotalArea3d(intactMesh) * 1.1);
        Assert.True(MeshTotalAreaXY(jaggedMesh) > MeshTotalAreaXY(intactMesh) * 1.1);

        // Intact Gothic stone mullion gap (between left and center lancets) must remain unlit on zWindow.
        Assert.False(CoveredByMeshSlice(new Vector2d(0.715, 3.5), intactMesh, zWindow));
        // Shattered full window covers that same spot cleanly on zWindow.
        Assert.True(CoveredByMeshSlice(new Vector2d(0.715, 3.5), fullMesh, zWindow));

        // Window-plane vertices of the jagged shattered opening must stay inside the jagged polygon (or on its edges).
        Vector2d toothProbe = new(1.88, 3.55); // Inside the window rect, outside concave right notch.
        Assert.False(PointInPolygon(toothProbe, jaggedPoly));
        Assert.False(CoveredByMeshSlice(toothProbe, jaggedMesh, zWindow));
    }

    [Fact]
    public void ApertureLightShaftsRespectMoonlightFlagAndFloorPlane()
    {
        var window = new[]
        {
            new ApertureWindow(0.0, 2.0, 2.5, 5.0, new Vector3f(0.9f, 0.7f, 0.35f), Shattered: true)
        };
        var lightDir = new Vector2d(0.0, -1.0);

        // Lantern-only occluder must NOT block moonlight shafts.
        var lanternOnly = new[]
        {
            new OccluderSegment2d(new Vector2d(-1.0, 1.5), new Vector2d(3.0, 1.5), BlocksLantern: true, BlocksMoonlight: false)
        };
        // Moonlight balcony occluder MUST clip shafts at y = 1.5.
        var moonlightBalcony = new[]
        {
            new OccluderSegment2d(new Vector2d(-1.0, 1.5), new Vector2d(3.0, 1.5), BlocksLantern: false, BlocksMoonlight: true)
        };

        NextGenMeshBuffer unblocked = VolumetricShadowFrustum3d.BuildApertureLightShafts(
            window, lightDir, lanternOnly, zWindow: -4.8, zFloor: 0.4, shaftLength: 8.5, floorY: 0.0);
        NextGenMeshBuffer blocked = VolumetricShadowFrustum3d.BuildApertureLightShafts(
            window, lightDir, moonlightBalcony, zWindow: -4.8, zFloor: 0.4, shaftLength: 8.5, floorY: 0.0);

        AssertMeshInvariants(unblocked);
        AssertMeshInvariants(blocked);

        Assert.All(unblocked.Positions, p => Assert.True(p.y >= -1e-6));
        Assert.All(blocked.Positions, p => Assert.True(p.y >= 1.5 - 1e-6));
        Assert.True(MeshTotalArea3d(blocked) < MeshTotalArea3d(unblocked));

        // Moonlight-only occluder must NOT block lantern visibility.
        SoftVisibility2dResult lanternVis = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(
            new Vector2d(1.0, 3.0), radius: 5.0, lightSourceRadius: 0.2, moonlightBalcony, forMoonlight: false);
        Assert.Empty(lanternVis.ShadowBoundaries);
        Assert.Empty(lanternVis.PenumbraWedges);
    }

    [Fact]
    public void DegenerateInputsProduceFiniteEmptyOutputs()
    {
        var badOccluders = new[]
        {
            new OccluderSegment2d(new Vector2d(double.NaN, 0.0), new Vector2d(1.0, 1.0)),
            new OccluderSegment2d(new Vector2d(2.0, 2.0), new Vector2d(2.0, 2.0)),
            new OccluderSegment2d(new Vector2d(0.0, double.PositiveInfinity), new Vector2d(1.0, 0.0))
        };

        Assert.Empty(VolumetricShadowFrustum3d.ComputeSoftVisibility2d(new Vector2d(double.NaN, 0.0), 5.0, 0.2, badOccluders).CoreSectors);
        Assert.Empty(VolumetricShadowFrustum3d.ComputeSoftVisibility2d(Vector2d.Zero, 0.0, 0.2, badOccluders).CoreSectors);
        Assert.Empty(VolumetricShadowFrustum3d.ComputeSoftVisibility2d(Vector2d.Zero, -3.0, -1.0, badOccluders).CoreSectors);

        SoftVisibility2dResult safeWithBadOcc = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(
            Vector2d.Zero, 5.0, -0.5, badOccluders);
        Assert.Equal(VolumetricShadowFrustum3d.DefaultRadialSegments, safeWithBadOcc.CoreSectors.Count);
        Assert.Empty(safeWithBadOcc.PenumbraWedges);

        // Coincident zBack == zFront emits only a single flat sheet with zero NaNs.
        NextGenMeshBuffer flat = VolumetricShadowFrustum3d.BuildLanternVolumetricFrustum(
            Vector2d.Zero, 5.0, 0.2, null, zBack: -2.0, zFront: -2.0, zLight: -2.0);
        AssertMeshInvariants(flat);
        Assert.All(flat.Positions, p => Assert.Equal(-2.0, p.z, 9));

        // Degenerate aperture inputs.
        var badApertures = new[]
        {
            new ApertureWindow(1.0, 1.0, 2.0, 5.0, new Vector3f(1f, 1f, 1f), Shattered: false),
            new ApertureWindow(0.0, 2.0, 2.0, 5.0, new Vector3f(float.NaN, 0.5f, 0.5f), Shattered: true,
                JaggedHolePoly: new[] { new Vector2d(0.0, 2.0), new Vector2d(double.NaN, 3.0), new Vector2d(1.0, 4.0) }),
            new ApertureWindow(0.0, 2.0, 2.0, 5.0, new Vector3f(0.5f, 0.5f, 0.5f), Shattered: true,
                JaggedHolePoly: new[] { new Vector2d(10.0, 10.0), new Vector2d(12.0, 10.0), new Vector2d(11.0, 12.0) })
        };

        NextGenMeshBuffer emptyShafts = VolumetricShadowFrustum3d.BuildApertureLightShafts(
            badApertures, new Vector2d(0.48, -0.88), badOccluders);
        AssertMeshInvariants(emptyShafts);
        Assert.Equal(0, emptyShafts.TriangleCount);

        NextGenMeshBuffer zeroDirShafts = VolumetricShadowFrustum3d.BuildApertureLightShafts(
            new[] { new ApertureWindow(0.0, 2.0, 2.0, 5.0, Vector3f.One, Shattered: true) },
            Vector2d.Zero,
            null);
        AssertMeshInvariants(zeroDirShafts);
        Assert.Equal(0, zeroDirShafts.TriangleCount);
    }

    [Fact]
    public void AllAlgorithmsAreBitDeterministic()
    {
        var occluders = new List<OccluderSegment2d>();
        occluders.AddRange(MakeBoxOccluders(-1.2, 2.1, -0.2, 3.2));
        occluders.AddRange(MakeBoxOccluders(1.8, 1.4, 2.6, 2.5));
        occluders.Add(new OccluderSegment2d(new Vector2d(-3.5, -1.8), new Vector2d(1.5, -2.4)));
        occluders.Add(new OccluderSegment2d(new Vector2d(0.0, 0.8), new Vector2d(4.0, 0.8), BlocksLantern: false, BlocksMoonlight: true));

        var lightPos = new Vector2d(0.35, -0.15);
        SoftVisibility2dResult v1 = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(lightPos, 7.5, 0.28, occluders);
        SoftVisibility2dResult v2 = VolumetricShadowFrustum3d.ComputeSoftVisibility2d(lightPos, 7.5, 0.28, occluders);

        Assert.Equal(v1.CoreSectors.Count, v2.CoreSectors.Count);
        Assert.Equal(v1.PenumbraWedges.Count, v2.PenumbraWedges.Count);
        Assert.Equal(v1.ShadowBoundaries.Count, v2.ShadowBoundaries.Count);
        Assert.Equal(v1.CoreSectors, v2.CoreSectors);
        Assert.Equal(v1.PenumbraWedges, v2.PenumbraWedges);
        Assert.Equal(v1.ShadowBoundaries, v2.ShadowBoundaries);

        NextGenMeshBuffer f1 = VolumetricShadowFrustum3d.BuildLanternVolumetricFrustum(lightPos, 7.5, 0.28, occluders);
        NextGenMeshBuffer f2 = VolumetricShadowFrustum3d.BuildLanternVolumetricFrustum(lightPos, 7.5, 0.28, occluders);
        AssertMeshesBitEqual(f1, f2);

        var apertures = new[]
        {
            new ApertureWindow(-2.0, 0.0, 2.5, 5.5, new Vector3f(0.2f, 0.85f, 0.55f), Shattered: false),
            new ApertureWindow(1.5, 3.8, 2.2, 5.2, new Vector3f(0.95f, 0.7f, 0.35f), Shattered: true,
                JaggedHolePoly: new[]
                {
                    new Vector2d(1.6, 2.3),
                    new Vector2d(2.6, 2.6),
                    new Vector2d(3.7, 2.35),
                    new Vector2d(3.4, 3.8),
                    new Vector2d(3.65, 5.0),
                    new Vector2d(1.65, 4.9),
                    new Vector2d(1.9, 3.6)
                })
        };
        var lightDir = new Vector2d(0.48, -0.88);

        NextGenMeshBuffer s1 = VolumetricShadowFrustum3d.BuildApertureLightShafts(apertures, lightDir, occluders, floorY: 0.0);
        NextGenMeshBuffer s2 = VolumetricShadowFrustum3d.BuildApertureLightShafts(apertures, lightDir, occluders, floorY: 0.0);
        AssertMeshesBitEqual(s1, s2);
    }

    [Fact]
    public void MultiOccluderSceneProducesCompactBoundedMesh()
    {
        var occluders = new List<OccluderSegment2d>();
        for (int i = 0; i < 8; i++)
        {
            double x = -7.0 + i * 2.0;
            occluders.AddRange(MakeBoxOccluders(x - 0.3, 2.2, x + 0.3, 3.2));
        }

        NextGenMeshBuffer frustum = VolumetricShadowFrustum3d.BuildLanternVolumetricFrustum(
            Vector2d.Zero, radius: 10.0, lightSourceRadius: 0.25, occluders, midSlices: 3);

        AssertMeshInvariants(frustum);
        Assert.True(frustum.TriangleCount > 0 && frustum.TriangleCount < 4000);
    }
}
