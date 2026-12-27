using g3;
using LanternLane.Vigil.Core.Vigil25DNext;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class Vigil25DNextReliefTests
{
    private static Polygon2d CreateSquare(double halfSize, double offsetX = 0.0, double offsetY = 0.0)
    {
        return new Polygon2d(new[]
        {
            new Vector2d(offsetX - halfSize, offsetY - halfSize),
            new Vector2d(offsetX + halfSize, offsetY - halfSize),
            new Vector2d(offsetX + halfSize, offsetY + halfSize),
            new Vector2d(offsetX - halfSize, offsetY + halfSize)
        });
    }

    private static Polygon2d CreateRegularPolygon(double radius, int segments, bool clockwise = false)
    {
        var verts = new Vector2d[segments];
        for (int i = 0; i < segments; ++i)
        {
            double angle = (i / (double)segments) * Math.PI * 2.0;
            if (clockwise)
                angle = -angle;
            verts[i] = new Vector2d(Math.Cos(angle) * radius, Math.Sin(angle) * radius);
        }
        return new Polygon2d(verts);
    }

    private static bool IsBoundaryVertex(Vector2d p, GeneralPolygon2d silhouette, double tol)
    {
        double tolSq = tol * tol;
        if (silhouette.Outer.DistanceSquared(p, out _, out _) <= tolSq)
            return true;
        foreach (Polygon2d hole in silhouette.Holes)
        {
            if (hole.DistanceSquared(p, out _, out _) <= tolSq)
                return true;
        }
        return false;
    }

    private static void AssertValidMeshInvariants(NextGenMeshBuffer mesh, bool expectUnitNormals = true)
    {
        Assert.True(mesh.VertexCount > 0, "Expected non-empty vertex buffer.");
        Assert.True(mesh.TriangleCount > 0, "Expected non-empty triangle buffer.");
        Assert.Equal(mesh.VertexCount, mesh.Normals.Count);
        Assert.Equal(mesh.VertexCount, mesh.Uvs.Count);
        Assert.Equal(mesh.VertexCount, mesh.Colors.Count);
        Assert.Equal(0, mesh.Indices.Count % 3);
        Assert.True(mesh.AllFinite(), "All vertex positions, normals, UVs, and colors must be finite.");

        var edgeCounts = new Dictionary<ulong, int>();
        double totalArea2D = 0.0;

        for (int t = 0; t < mesh.TriangleCount; ++t)
        {
            int a = mesh.Indices[t * 3];
            int b = mesh.Indices[t * 3 + 1];
            int c = mesh.Indices[t * 3 + 2];

            Assert.InRange(a, 0, mesh.VertexCount - 1);
            Assert.InRange(b, 0, mesh.VertexCount - 1);
            Assert.InRange(c, 0, mesh.VertexCount - 1);
            Assert.True(a != b && b != c && c != a, "Degenerate repeated vertex index in triangle.");

            Vector3d pa = mesh.Positions[a];
            Vector3d pb = mesh.Positions[b];
            Vector3d pc = mesh.Positions[c];

            double twoAreaXY = (pb.x - pa.x) * (pc.y - pa.y) - (pb.y - pa.y) * (pc.x - pa.x);
            Assert.True(twoAreaXY > 0.0, $"Expected positive CCW triangle area in XY, got {twoAreaXY}.");
            totalArea2D += 0.5 * twoAreaXY;

            void CountEdge(int u, int v)
            {
                int lo = u < v ? u : v;
                int hi = u < v ? v : u;
                ulong key = ((ulong)(uint)lo << 32) | (uint)hi;
                edgeCounts[key] = edgeCounts.TryGetValue(key, out int count) ? count + 1 : 1;
            }

            CountEdge(a, b);
            CountEdge(b, c);
            CountEdge(c, a);
        }

        Assert.True(totalArea2D > 0.0, "Total mesh XY area must be strictly positive.");

        foreach (var kv in edgeCounts)
            Assert.InRange(kv.Value, 1, 2);

        if (expectUnitNormals)
        {
            for (int i = 0; i < mesh.VertexCount; ++i)
            {
                Vector3d n = mesh.Normals[i];
                double len = n.Length;
                Assert.True(Math.Abs(len - 1.0) < 1e-6, $"Normal {i} is not unit length: {len}.");
                Assert.True(n.z > 0.0, $"Front relief normal {i} must face +Z, got {n.z}.");
            }
        }

        for (int i = 0; i < mesh.VertexCount; ++i)
        {
            Vector4f c = mesh.Colors[i];
            Assert.InRange(c.x, 0.0f, 1.0f);
            Assert.InRange(c.y, 0.0f, 1.0f);
            Assert.InRange(c.z, 0.0f, 1.0f);
            Assert.InRange(c.w, 0.0f, 1.0f);
        }
    }

    [Fact]
    public void InflateRelief_Disk_HasZeroBoundaryStrictlyPositiveInteriorAndExpectedPeak()
    {
        Polygon2d disk = CreateRegularPolygon(radius: 1.5, segments: 32);
        var silhouette = new GeneralPolygon2d(disk);
        var options = new ReliefOptions
        {
            CellSize = 0.22,
            MaxDepth = 0.6,
            ProfilePower = 0.65,
            SolverIterations = 120
        };

        NextGenMeshBuffer mesh = PolygonRelief2d.InflateRelief(silhouette, options);
        AssertValidMeshInvariants(mesh);

        int boundaryCount = 0;
        int interiorCount = 0;
        double maxZ = 0.0;
        double minInteriorZ = double.PositiveInfinity;

        for (int i = 0; i < mesh.VertexCount; ++i)
        {
            Vector3d p = mesh.Positions[i];
            bool onBoundary = IsBoundaryVertex(new Vector2d(p.x, p.y), silhouette, tol: 1e-5);
            if (onBoundary)
            {
                boundaryCount++;
                Assert.Equal(0.0, p.z, precision: 10);
            }
            else
            {
                interiorCount++;
                Assert.True(p.z > 0.0, $"Interior vertex {i} at ({p.x}, {p.y}) must have z > 0, got {p.z}.");
                if (p.z < minInteriorZ) minInteriorZ = p.z;
                if (p.z > maxZ) maxZ = p.z;
            }
        }

        Assert.True(boundaryCount >= 32, "Expected at least the disk rim boundary vertices.");
        Assert.True(interiorCount > 10, "Expected refined interior vertices inside the disk.");
        Assert.True(minInteriorZ > 0.0);
        Assert.InRange(maxZ, options.MaxDepth * 0.99, options.MaxDepth * 1.001);

        // Peak should sit close to the center of the symmetric disk.
        int peakIdx = 0;
        for (int i = 1; i < mesh.VertexCount; ++i)
            if (mesh.Positions[i].z > mesh.Positions[peakIdx].z) peakIdx = i;
        Vector3d peakPos = mesh.Positions[peakIdx];
        double peakRadius = Math.Sqrt(peakPos.x * peakPos.x + peakPos.y * peakPos.y);
        Assert.True(peakRadius < 0.35, $"Disk peak should lie near center, got r={peakRadius}.");
    }

    [Fact]
    public void InflateRelief_NormalsHaveNonTrivialXYGrazingSlopes()
    {
        GeneralPolygon2d boulder = PolygonRelief2d.CreateMossyBoulderSilhouette(width: 2.6, height: 1.8, seed: 42u);
        var options = new ReliefOptions
        {
            CellSize = 0.22,
            MaxDepth = 0.55,
            ProfilePower = 0.65
        };

        NextGenMeshBuffer mesh = PolygonRelief2d.InflateRelief(boulder, options);
        AssertValidMeshInvariants(mesh);

        double maxAbsNx = 0.0;
        double maxAbsNy = 0.0;
        double minPosNx = double.PositiveInfinity;
        double maxPosNx = double.NegativeInfinity;
        double minPosNy = double.PositiveInfinity;
        double maxPosNy = double.NegativeInfinity;

        for (int i = 0; i < mesh.VertexCount; ++i)
        {
            Vector3d n = mesh.Normals[i];
            maxAbsNx = Math.Max(maxAbsNx, Math.Abs(n.x));
            maxAbsNy = Math.Max(maxAbsNy, Math.Abs(n.y));
            minPosNx = Math.Min(minPosNx, n.x);
            maxPosNx = Math.Max(maxPosNx, n.x);
            minPosNy = Math.Min(minPosNy, n.y);
            maxPosNy = Math.Max(maxPosNy, n.y);

            // COLOR.g must match clamp(normal.y * 0.5 + 0.5, 0, 1).
            float expectedG = (float)Math.Clamp(n.y * 0.5 + 0.5, 0.0, 1.0);
            Assert.True(Math.Abs(mesh.Colors[i].y - expectedG) < 1e-5f);

            // COLOR.b must match clamp(z / maxDepth, 0, 1).
            float expectedB = (float)Math.Clamp(mesh.Positions[i].z / options.MaxDepth, 0.0, 1.0);
            Assert.True(Math.Abs(mesh.Colors[i].z - expectedB) < 1e-5f);
        }

        Assert.True(maxAbsNx > 0.25, $"Expected meaningful X grazing slope, got max |nx|={maxAbsNx}.");
        Assert.True(maxAbsNy > 0.25, $"Expected meaningful Y grazing slope, got max |ny|={maxAbsNy}.");
        Assert.True(minPosNx < -0.2 && maxPosNx > 0.2, "Expected both left- and right-facing relief slopes.");
        Assert.True(minPosNy < -0.2 && maxPosNy > 0.2, "Expected both upward- and downward-facing relief slopes.");
    }

    [Fact]
    public void GothicPointedArch_HasNoVerticesInsideHollowOpeningAndZeroOnBothRims()
    {
        GeneralPolygon2d arch = PolygonRelief2d.CreateGothicPointedArchSilhouette(
            width: 3.0,
            height: 4.5,
            pillarWidth: 0.55,
            archThickness: 0.60);

        Assert.False(arch.Outer.IsClockwise, "Outer Gothic arch loop must be CCW.");
        Assert.Single(arch.Holes);
        Assert.True(arch.Holes[0].IsClockwise, "Inner Gothic lancet hole must be CW.");
        Assert.True(arch.Outer.Contains(arch.Holes[0]), "Outer arch must strictly contain the inner lancet hole.");

        AxisAlignedBox2d bounds = arch.Outer.GetBounds();
        Assert.InRange(bounds.Width, 2.99, 3.01);
        Assert.InRange(bounds.Height, 4.49, 4.51);

        var options = new ReliefOptions
        {
            CellSize = 0.22,
            MaxDepth = 0.42,
            ProfilePower = 0.65,
            SkirtWidth = 0.14
        };

        NextGenMeshBuffer mesh = PolygonRelief2d.InflateRelief(arch, options);
        AssertValidMeshInvariants(mesh);

        Polygon2d hole = arch.Holes[0];
        const double insideTol = 1e-4;

        int coreVertexCount = 0;
        int skirtVertexCount = 0;
        int outerRimCount = 0;
        int holeRimCount = 0;
        int interiorCount = 0;

        for (int i = 0; i < mesh.VertexCount; ++i)
        {
            Vector3d p = mesh.Positions[i];
            Vector2d p2 = new Vector2d(p.x, p.y);
            Vector4f c = mesh.Colors[i];

            // Neither core nor skirt vertices may lie strictly inside the hollow archway opening.
            bool inHole = hole.Contains(p2);
            if (inHole)
            {
                double distToHoleRim = Math.Sqrt(hole.DistanceSquared(p2, out _, out _));
                Assert.True(distToHoleRim <= insideTol, $"Vertex {i} at ({p.x:F3}, {p.y:F3}) lies {distToHoleRim:F4} inside the hollow archway!");
            }

            if (c.w < 0.5f)
            {
                skirtVertexCount++;
                Assert.Equal(0.0f, c.w);
                Assert.Equal(0.0, p.z, precision: 10);
            }
            else
            {
                coreVertexCount++;
                Assert.Equal(1.0f, c.w);

                bool onOuter = Math.Sqrt(arch.Outer.DistanceSquared(p2, out _, out _)) <= 1e-5;
                bool onHole = Math.Sqrt(hole.DistanceSquared(p2, out _, out _)) <= 1e-5;

                if (onOuter)
                {
                    outerRimCount++;
                    Assert.Equal(0.0, p.z, precision: 10);
                }
                else if (onHole)
                {
                    holeRimCount++;
                    Assert.Equal(0.0, p.z, precision: 10);
                }
                else
                {
                    interiorCount++;
                    Assert.True(p.z > 0.0, $"Arch interior vertex {i} at ({p.x:F3}, {p.y:F3}) must have z > 0.");
                }
            }
        }

        // Verify no triangle centroid lies inside the hollow archway.
        for (int t = 0; t < mesh.TriangleCount; ++t)
        {
            Vector3d a = mesh.Positions[mesh.Indices[t * 3]];
            Vector3d b = mesh.Positions[mesh.Indices[t * 3 + 1]];
            Vector3d c = mesh.Positions[mesh.Indices[t * 3 + 2]];
            Vector2d centroid = new Vector2d((a.x + b.x + c.x) / 3.0, (a.y + b.y + c.y) / 3.0);
            Assert.False(hole.Contains(centroid), $"Triangle {t} centroid ({centroid.x:F3}, {centroid.y:F3}) falls inside hollow archway!");
        }

        Assert.True(coreVertexCount > 0);
        Assert.True(skirtVertexCount > 0, "Expected feathered outer skirt vertices when SkirtWidth > 0.");
        Assert.True(outerRimCount > 20);
        Assert.True(holeRimCount > 20);
        Assert.True(interiorCount > 10);
    }

    [Fact]
    public void GothicPointedArch_HandlesSquatAndTallAspectRatios()
    {
        GeneralPolygon2d squat = PolygonRelief2d.CreateGothicPointedArchSilhouette(width: 5.0, height: 2.0, pillarWidth: 0.6, archThickness: 0.5);
        GeneralPolygon2d lancet = PolygonRelief2d.CreateGothicPointedArchSilhouette(width: 1.6, height: 5.0, pillarWidth: 0.3, archThickness: 0.45);

        Assert.True(squat.Outer.Contains(squat.Holes[0]));
        Assert.True(lancet.Outer.Contains(lancet.Holes[0]));

        NextGenMeshBuffer squatMesh = PolygonRelief2d.InflateRelief(squat, new ReliefOptions { CellSize = 0.25, MaxDepth = 0.35 });
        NextGenMeshBuffer lancetMesh = PolygonRelief2d.InflateRelief(lancet, new ReliefOptions { CellSize = 0.22, MaxDepth = 0.35 });

        AssertValidMeshInvariants(squatMesh);
        AssertValidMeshInvariants(lancetMesh);
    }

    [Fact]
    public void RidgePins_RaiseHeightLocallyWhileKeepingBoundaryPinnedToZero()
    {
        var silhouette = new GeneralPolygon2d(CreateSquare(1.5));
        var baseOptions = new ReliefOptions
        {
            CellSize = 0.22,
            MaxDepth = 0.40,
            ProfilePower = 0.65,
            SolverIterations = 120
        };

        var pinPoint = new Vector2d(0.75, 0.0);
        var pinnedOptions = new ReliefOptions
        {
            CellSize = 0.22,
            MaxDepth = 0.40,
            ProfilePower = 0.65,
            SolverIterations = 120,
            RidgePins = new[]
            {
                new ReliefRidgePin(pinPoint, TargetHeight: 0.95, Radius: 0.42)
            }
        };

        NextGenMeshBuffer baseMesh = PolygonRelief2d.InflateRelief(silhouette, baseOptions);
        NextGenMeshBuffer pinnedMesh = PolygonRelief2d.InflateRelief(silhouette, pinnedOptions);

        AssertValidMeshInvariants(baseMesh);
        AssertValidMeshInvariants(pinnedMesh);
        Assert.Equal(baseMesh.VertexCount, pinnedMesh.VertexCount);

        double maxNearGain = double.NegativeInfinity;
        int nearestIdx = 0;
        double nearestDistSq = double.PositiveInfinity;

        for (int i = 0; i < baseMesh.VertexCount; ++i)
        {
            Vector2d p = new Vector2d(baseMesh.Positions[i].x, baseMesh.Positions[i].y);
            if (IsBoundaryVertex(p, silhouette, tol: 1e-5))
            {
                Assert.Equal(0.0, pinnedMesh.Positions[i].z, precision: 10);
                continue;
            }

            double dSq = p.DistanceSquared(pinPoint);
            if (dSq < nearestDistSq)
            {
                nearestDistSq = dSq;
                nearestIdx = i;
            }

            if (dSq < 0.30 * 0.30)
            {
                double gain = pinnedMesh.Positions[i].z - baseMesh.Positions[i].z;
                if (gain > maxNearGain) maxNearGain = gain;
            }
        }

        double nearestGain = pinnedMesh.Positions[nearestIdx].z - baseMesh.Positions[nearestIdx].z;
        Assert.True(maxNearGain > 0.25, $"Expected ridge pin to substantially raise nearby height, got maxNearGain={maxNearGain}.");
        Assert.True(nearestGain > 0.25, $"Expected nearest vertex to ridge pin to rise strongly, got nearestGain={nearestGain}.");
        Assert.True(pinnedMesh.Positions[nearestIdx].z > 0.65, $"Expected pinned height toward 0.95, got {pinnedMesh.Positions[nearestIdx].z}.");

        // Pin placed inside the hollow opening of a Gothic arch must not disturb the arch.
        GeneralPolygon2d arch = PolygonRelief2d.CreateGothicPointedArchSilhouette(3.0, 4.5, 0.55, 0.60);
        NextGenMeshBuffer archBase = PolygonRelief2d.InflateRelief(arch, new ReliefOptions { CellSize = 0.25, MaxDepth = 0.4 });
        NextGenMeshBuffer archHolePin = PolygonRelief2d.InflateRelief(arch, new ReliefOptions
        {
            CellSize = 0.25,
            MaxDepth = 0.4,
            RidgePins = new[] { new ReliefRidgePin(new Vector2d(0.0, 1.5), TargetHeight: 1.5, Radius: 0.4) }
        });

        Assert.Equal(archBase.VertexCount, archHolePin.VertexCount);
        for (int i = 0; i < archBase.VertexCount; ++i)
            Assert.Equal(archBase.Positions[i].z, archHolePin.Positions[i].z);
    }

    [Fact]
    public void CreviceAo_IsHigherAtRimAndValleyBetweenRidgesThanOnExposedPeaks()
    {
        var silhouette = new GeneralPolygon2d(CreateSquare(1.8));
        var options = new ReliefOptions
        {
            CellSize = 0.20,
            MaxDepth = 0.30,
            ProfilePower = 0.65,
            SolverIterations = 120,
            RidgePins = new[]
            {
                new ReliefRidgePin(new Vector2d(-0.75, 0.0), TargetHeight: 0.90, Radius: 0.35),
                new ReliefRidgePin(new Vector2d(0.75, 0.0), TargetHeight: 0.90, Radius: 0.35)
            }
        };

        NextGenMeshBuffer mesh = PolygonRelief2d.InflateRelief(silhouette, options);
        AssertValidMeshInvariants(mesh);

        double leftPeakAo = FindClosestVertexColor(mesh, new Vector2d(-0.75, 0.0)).x;
        double rightPeakAo = FindClosestVertexColor(mesh, new Vector2d(0.75, 0.0)).x;
        double valleyAo = FindClosestVertexColor(mesh, new Vector2d(0.0, 0.0)).x;
        double rimAo = FindClosestVertexColor(mesh, new Vector2d(0.0, -1.8)).x;

        Assert.True(valleyAo > leftPeakAo, $"Valley AO ({valleyAo:F3}) should exceed left ridge peak AO ({leftPeakAo:F3}).");
        Assert.True(valleyAo > rightPeakAo, $"Valley AO ({valleyAo:F3}) should exceed right ridge peak AO ({rightPeakAo:F3}).");
        Assert.True(rimAo > leftPeakAo, $"Rim seam AO ({rimAo:F3}) should exceed exposed ridge peak AO ({leftPeakAo:F3}).");
    }

    [Fact]
    public void MossyBoulderAndCarvedPillar_GenerateDistinctValidSculptures()
    {
        GeneralPolygon2d boulderA = PolygonRelief2d.CreateMossyBoulderSilhouette(2.4, 1.6, seed: 7u);
        GeneralPolygon2d boulderB = PolygonRelief2d.CreateMossyBoulderSilhouette(2.4, 1.6, seed: 7u);
        GeneralPolygon2d boulderC = PolygonRelief2d.CreateMossyBoulderSilhouette(2.4, 1.6, seed: 99u);

        Assert.Equal(boulderA.Outer.VertexCount, boulderB.Outer.VertexCount);
        bool anyDifferent = false;
        for (int i = 0; i < boulderA.Outer.VertexCount; ++i)
        {
            Assert.Equal(boulderA.Outer[i].x, boulderB.Outer[i].x);
            Assert.Equal(boulderA.Outer[i].y, boulderB.Outer[i].y);
            if (boulderA.Outer[i].DistanceSquared(boulderC.Outer[i]) > 1e-6)
                anyDifferent = true;
        }
        Assert.True(anyDifferent, "Different boulder seeds must generate distinct silhouettes.");

        NextGenMeshBuffer boulderMesh = PolygonRelief2d.InflateRelief(boulderA, new ReliefOptions { CellSize = 0.22, MaxDepth = 0.5 });
        AssertValidMeshInvariants(boulderMesh);

        GeneralPolygon2d pillar = PolygonRelief2d.CreateCarvedPillarSilhouette(width: 1.2, height: 4.0);
        Assert.False(pillar.Outer.IsClockwise);
        AxisAlignedBox2d pillarBounds = pillar.Outer.GetBounds();
        Assert.InRange(pillarBounds.Width, 1.19, 1.21);
        Assert.InRange(pillarBounds.Height, 3.99, 4.01);

        // Shaft midpoint region should be narrower than stepped plinth and flared capital.
        double maxPlinthX = 0.0;
        double maxMidShaftX = 0.0;
        double maxCapitalX = 0.0;
        for (int i = 0; i < pillar.Outer.VertexCount; ++i)
        {
            Vector2d v = pillar.Outer[i];
            if (v.y <= 0.4) maxPlinthX = Math.Max(maxPlinthX, Math.Abs(v.x));
            if (v.y >= 1.2 && v.y <= 1.6) maxMidShaftX = Math.Max(maxMidShaftX, Math.Abs(v.x));
            if (v.y >= 3.6) maxCapitalX = Math.Max(maxCapitalX, Math.Abs(v.x));
        }
        Assert.True(maxPlinthX > maxMidShaftX + 0.15, "Base plinth must flare wider than the fluted shaft.");
        Assert.True(maxCapitalX > maxMidShaftX + 0.15, "Foliate capital must flare wider than the fluted shaft.");

        NextGenMeshBuffer pillarMesh = PolygonRelief2d.InflateRelief(pillar, new ReliefOptions { CellSize = 0.20, MaxDepth = 0.35 });
        AssertValidMeshInvariants(pillarMesh);
    }

    [Fact]
    public void InflateRelief_IsBitDeterministicAcrossRepeatedRuns()
    {
        GeneralPolygon2d arch = PolygonRelief2d.CreateGothicPointedArchSilhouette(3.0, 4.5, 0.55, 0.60);
        var options = new ReliefOptions
        {
            CellSize = 0.22,
            MaxDepth = 0.45,
            ProfilePower = 0.65,
            SolverIterations = 120,
            SkirtWidth = 0.12,
            RidgePins = new[]
            {
                new ReliefRidgePin(new Vector2d(0.0, 4.18), TargetHeight: 0.72, Radius: 0.35),
                new ReliefRidgePin(new Vector2d(-1.22, 1.5), TargetHeight: 0.55, Radius: 0.30),
                new ReliefRidgePin(new Vector2d(1.22, 1.5), TargetHeight: 0.55, Radius: 0.30)
            }
        };

        NextGenMeshBuffer run1 = PolygonRelief2d.InflateRelief(arch, options);
        NextGenMeshBuffer run2 = PolygonRelief2d.InflateRelief(arch, options);

        Assert.Equal(run1.VertexCount, run2.VertexCount);
        Assert.Equal(run1.TriangleCount, run2.TriangleCount);

        for (int i = 0; i < run1.VertexCount; ++i)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(run1.Positions[i].x), BitConverter.DoubleToInt64Bits(run2.Positions[i].x));
            Assert.Equal(BitConverter.DoubleToInt64Bits(run1.Positions[i].y), BitConverter.DoubleToInt64Bits(run2.Positions[i].y));
            Assert.Equal(BitConverter.DoubleToInt64Bits(run1.Positions[i].z), BitConverter.DoubleToInt64Bits(run2.Positions[i].z));

            Assert.Equal(BitConverter.DoubleToInt64Bits(run1.Normals[i].x), BitConverter.DoubleToInt64Bits(run2.Normals[i].x));
            Assert.Equal(BitConverter.DoubleToInt64Bits(run1.Normals[i].y), BitConverter.DoubleToInt64Bits(run2.Normals[i].y));
            Assert.Equal(BitConverter.DoubleToInt64Bits(run1.Normals[i].z), BitConverter.DoubleToInt64Bits(run2.Normals[i].z));

            Assert.Equal(BitConverter.DoubleToInt64Bits(run1.Uvs[i].x), BitConverter.DoubleToInt64Bits(run2.Uvs[i].x));
            Assert.Equal(BitConverter.DoubleToInt64Bits(run1.Uvs[i].y), BitConverter.DoubleToInt64Bits(run2.Uvs[i].y));

            Assert.Equal(BitConverter.SingleToInt32Bits(run1.Colors[i].x), BitConverter.SingleToInt32Bits(run2.Colors[i].x));
            Assert.Equal(BitConverter.SingleToInt32Bits(run1.Colors[i].y), BitConverter.SingleToInt32Bits(run2.Colors[i].y));
            Assert.Equal(BitConverter.SingleToInt32Bits(run1.Colors[i].z), BitConverter.SingleToInt32Bits(run2.Colors[i].z));
            Assert.Equal(BitConverter.SingleToInt32Bits(run1.Colors[i].w), BitConverter.SingleToInt32Bits(run2.Colors[i].w));
        }

        for (int i = 0; i < run1.Indices.Count; ++i)
            Assert.Equal(run1.Indices[i], run2.Indices[i]);
    }

    [Fact]
    public void InflateRelief_NormalizesWindingHandlesTranslationAndProducesNormalizedUvs()
    {
        Polygon2d cwOuter = CreateRegularPolygon(radius: 1.4, segments: 12, clockwise: true);
        Polygon2d ccwHole = CreateRegularPolygon(radius: 0.45, segments: 10, clockwise: false);
        var unoriented = new GeneralPolygon2d(cwOuter);
        unoriented.AddHole(ccwHole, bCheckContainment: true, bCheckOrientation: false);

        NextGenMeshBuffer mesh = PolygonRelief2d.InflateRelief(unoriented, new ReliefOptions { CellSize = 0.25, MaxDepth = 0.40 });
        AssertValidMeshInvariants(mesh);

        // Caller's polygon winding must not be mutated.
        Assert.True(cwOuter.IsClockwise);
        Assert.False(ccwHole.IsClockwise);

        // Normalized UVs must cover [0, 1] x [0, 1].
        double minU = double.PositiveInfinity, maxU = double.NegativeInfinity;
        double minV = double.PositiveInfinity, maxV = double.NegativeInfinity;
        for (int i = 0; i < mesh.VertexCount; ++i)
        {
            minU = Math.Min(minU, mesh.Uvs[i].x);
            maxU = Math.Max(maxU, mesh.Uvs[i].x);
            minV = Math.Min(minV, mesh.Uvs[i].y);
            maxV = Math.Max(maxV, mesh.Uvs[i].y);
        }
        Assert.InRange(minU, -1e-9, 1e-6);
        Assert.InRange(maxU, 1.0 - 1e-6, 1.0 + 1e-9);
        Assert.InRange(minV, -1e-9, 1e-6);
        Assert.InRange(maxV, 1.0 - 1e-6, 1.0 + 1e-9);

        // Translation invariance far from origin (exact power-of-two shift + dyadic half-size avoids ULP tie-break flips on symmetric square diagonals).
        Polygon2d sqOrigin = CreateSquare(1.25, 0.0, 0.0);
        Polygon2d sqFar = CreateSquare(1.25, 512.0, -256.0);
        var opts = new ReliefOptions { CellSize = 0.28, MaxDepth = 0.45 };

        NextGenMeshBuffer mOrigin = PolygonRelief2d.InflateRelief(sqOrigin, opts);
        NextGenMeshBuffer mFar = PolygonRelief2d.InflateRelief(sqFar, opts);

        Assert.Equal(mOrigin.VertexCount, mFar.VertexCount);
        for (int i = 0; i < mOrigin.VertexCount; ++i)
        {
            Assert.True(Math.Abs((mFar.Positions[i].x - 512.0) - mOrigin.Positions[i].x) < 1e-9);
            Assert.True(Math.Abs((mFar.Positions[i].y + 256.0) - mOrigin.Positions[i].y) < 1e-9);
            Assert.True(Math.Abs(mFar.Positions[i].z - mOrigin.Positions[i].z) < 1e-9);
            Assert.True(mFar.Normals[i].Distance(mOrigin.Normals[i]) < 1e-9);
        }
    }

    [Fact]
    public void InflateRelief_ProfilePowerControlsVolumeFullness()
    {
        Polygon2d disk = CreateRegularPolygon(radius: 1.5, segments: 28);
        NextGenMeshBuffer plump = PolygonRelief2d.InflateRelief(disk, new ReliefOptions { CellSize = 0.25, MaxDepth = 0.5, ProfilePower = 0.45 });
        NextGenMeshBuffer peaked = PolygonRelief2d.InflateRelief(disk, new ReliefOptions { CellSize = 0.25, MaxDepth = 0.5, ProfilePower = 1.25 });

        Assert.Equal(plump.VertexCount, peaked.VertexCount);

        double avgPlump = 0.0;
        double avgPeaked = 0.0;
        for (int i = 0; i < plump.VertexCount; ++i)
        {
            avgPlump += plump.Positions[i].z;
            avgPeaked += peaked.Positions[i].z;
        }
        avgPlump /= plump.VertexCount;
        avgPeaked /= peaked.VertexCount;

        Assert.True(avgPlump > avgPeaked + 0.08, $"Lower profilePower ({avgPlump:F3}) should produce fuller volume than higher profilePower ({avgPeaked:F3}).");
    }

    [Fact]
    public void InflateRelief_HandlesNullZeroDepthAndDegenerateInputsGracefully()
    {
        Assert.Throws<ArgumentNullException>(() => PolygonRelief2d.InflateRelief((Polygon2d)null!));
        Assert.Throws<ArgumentNullException>(() => PolygonRelief2d.InflateRelief((GeneralPolygon2d)null!));

        Assert.Equal(0, PolygonRelief2d.InflateRelief(new Polygon2d()).VertexCount);
        Assert.Equal(0, PolygonRelief2d.InflateRelief(new Polygon2d(new[] { Vector2d.Zero, new Vector2d(1, 0) })).VertexCount);

        var collinear = new Polygon2d(new[]
        {
            new Vector2d(0, 0),
            new Vector2d(1, 0),
            new Vector2d(2, 0),
            new Vector2d(3, 0)
        });
        Assert.Equal(0, PolygonRelief2d.InflateRelief(collinear).VertexCount);

        var nanPoly = new Polygon2d(new[]
        {
            new Vector2d(0, 0),
            new Vector2d(double.NaN, 0),
            new Vector2d(1, 1)
        });
        Assert.Equal(0, PolygonRelief2d.InflateRelief(nanPoly).VertexCount);

        NextGenMeshBuffer flat = PolygonRelief2d.InflateRelief(CreateSquare(1.0), new ReliefOptions { CellSize = 0.35, MaxDepth = 0.0 });
        AssertValidMeshInvariants(flat);
        for (int i = 0; i < flat.VertexCount; ++i)
        {
            Assert.Equal(0.0, flat.Positions[i].z);
            Assert.Equal(1.0, flat.Normals[i].z, precision: 10);
        }
    }

    private static Vector4f FindClosestVertexColor(NextGenMeshBuffer mesh, Vector2d target)
    {
        int bestIdx = 0;
        double bestDistSq = double.PositiveInfinity;
        for (int i = 0; i < mesh.VertexCount; ++i)
        {
            Vector2d p = new Vector2d(mesh.Positions[i].x, mesh.Positions[i].y);
            double dSq = p.DistanceSquared(target);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }
        return mesh.Colors[bestIdx];
    }
}
