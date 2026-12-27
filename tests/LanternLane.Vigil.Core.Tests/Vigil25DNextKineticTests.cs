using g3;
using LanternLane.Vigil.Core.Vigil25DNext;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class Vigil25DNextKineticTests
{
    private static Polygon2d MakeRect(double x0, double y0, double x1, double y1)
    {
        return new Polygon2d(new[]
        {
            new Vector2d(x0, y0),
            new Vector2d(x1, y0),
            new Vector2d(x1, y1),
            new Vector2d(x0, y1)
        });
    }

    private static Polygon2d MakeRegularPolygon(Vector2d center, double radius, int sides)
    {
        var verts = new Vector2d[sides];
        for (int i = 0; i < sides; i++)
        {
            double ang = i * (2.0 * Math.PI / sides);
            verts[i] = center + Vector2d.FromAngleRad(ang) * radius;
        }
        return new Polygon2d(verts);
    }

    private static bool IsConvexCcw(Polygon2d poly, double eps = 1e-9)
    {
        int n = poly.VertexCount;
        if (n < 3 || poly.SignedArea <= 0.0)
            return false;

        for (int i = 0; i < n; i++)
        {
            Vector2d a = poly[i];
            Vector2d b = poly[(i + 1) % n];
            Vector2d c = poly[(i + 2) % n];
            double cross = (b - a).Cross(c - b);
            if (cross < -eps)
                return false;
        }
        return true;
    }

    private static double ComputeSignedMeshVolume(NextGenMeshBuffer mesh)
    {
        double vol = 0.0;
        for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            Vector3d a = mesh.Positions[mesh.Indices[i]];
            Vector3d b = mesh.Positions[mesh.Indices[i + 1]];
            Vector3d c = mesh.Positions[mesh.Indices[i + 2]];
            vol += a.Dot(b.Cross(c)) / 6.0;
        }
        return vol;
    }

    private static void AssertNormalsUnitAndFinite(NextGenMeshBuffer mesh)
    {
        Assert.True(mesh.AllFinite());
        for (int i = 0; i < mesh.Normals.Count; i++)
        {
            double len = mesh.Normals[i].Length;
            Assert.InRange(len, 1.0 - 1e-4, 1.0 + 1e-4);
        }
    }

    private static void AssertMeshesBitIdentical(NextGenMeshBuffer a, NextGenMeshBuffer b)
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

    private static (List<Vector2d> RestPos, List<Vector2d> Uvs, List<int> Indices, List<float> Sway) BuildSubdividedQuad(
        double x0, double y0, double x1, double y1, int cols, int rows)
    {
        var rest = new List<Vector2d>();
        var uvs = new List<Vector2d>();
        var sway = new List<float>();
        var indices = new List<int>();
        int stride = cols + 1;
        for (int r = 0; r <= rows; r++)
        {
            double v = r / (double)rows;
            for (int c = 0; c <= cols; c++)
            {
                double u = c / (double)cols;
                rest.Add(new Vector2d(x0 + (x1 - x0) * u, y0 + (y1 - y0) * v));
                uvs.Add(new Vector2d(u, v));
                sway.Add((float)v);
            }
        }
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                int a = r * stride + c;
                int b = a + 1;
                int d = a + stride;
                int e = d + 1;
                indices.Add(a); indices.Add(b); indices.Add(e);
                indices.Add(a); indices.Add(e); indices.Add(d);
            }
        }
        return (rest, uvs, indices, sway);
    }

    private static double LowestWorldY(FractureShard2d shard)
    {
        double c = Math.Cos(shard.Angle);
        double s = Math.Sin(shard.Angle);
        double minY = double.MaxValue;
        for (int i = 0; i < shard.LocalPoly.VertexCount; i++)
        {
            Vector2d lv = shard.LocalPoly[i];
            double wy = shard.Position.y + lv.x * s + lv.y * c;
            if (wy < minY) minY = wy;
        }
        return minY;
    }

    // -------------------------------------------------------------------------
    // 1. PolygonFractureSim2d
    // -------------------------------------------------------------------------

    [Fact]
    public void FractureConvexPolygon_ConservesArea_AndAllShardsConvexCcwWithBeveledMeshes()
    {
        Polygon2d pillar = MakeRect(-0.8, 0.0, 0.8, 5.2);
        var impact = new Vector2d(0.15, 2.4);
        var shards = PolygonFractureSim2d.FractureConvexPolygon(pillar, impact, shardCount: 14, seed: 1337u);

        Assert.True(shards.Count >= 10);

        double areaSum = 0.0;
        bool sawFractureEdge = false;
        foreach (var shard in shards)
        {
            Assert.True(IsConvexCcw(shard.LocalPoly));
            Assert.True(shard.Area > 0.0);
            Assert.True(shard.Mass > 0.0);
            Assert.True(shard.Position.IsFinite);
            areaSum += shard.Area;

            // Verify area-weighted centroid re-centering at origin.
            Vector2d o = shard.LocalPoly[0];
            double twiceArea = 0.0, cx = 0.0, cy = 0.0;
            for (int i = 1; i + 1 < shard.LocalPoly.VertexCount; i++)
            {
                Vector2d v1 = shard.LocalPoly[i] - o;
                Vector2d v2 = shard.LocalPoly[i + 1] - o;
                double cross = v1.Cross(v2);
                twiceArea += cross;
                cx += (v1.x + v2.x) * cross;
                cy += (v1.y + v2.y) * cross;
            }
            var centroid = new Vector2d(o.x + cx / (3.0 * twiceArea), o.y + cy / (3.0 * twiceArea));
            Assert.True(centroid.Length < 1e-8, $"Expected centroid at origin, got {centroid}");

            // Build beveled 3D shard mesh and check closed outward volume, unit normals, UVs, and fracture AO.
            NextGenMeshBuffer mesh = shard.BuildShardMesh(depthZ: 0.45, uvScale: 0.25);
            Assert.True(mesh.VertexCount > shard.LocalPoly.VertexCount);
            Assert.True(mesh.TriangleCount >= shard.LocalPoly.VertexCount * 4);
            AssertNormalsUnitAndFinite(mesh);

            double vol = ComputeSignedMeshVolume(mesh);
            Assert.True(vol > 0.0, $"Expected positive signed volume for beveled shard, got {vol}");

            // Check COLOR.r AO on fresh fracture rim vertices vs interior center (1.0).
            bool hasCenterAo = false;
            bool hasFractureRimAo = false;
            for (int i = 0; i < mesh.VertexCount; i++)
            {
                if (mesh.Colors[i].x > 0.99f && mesh.Normals[i].z > 0.99)
                    hasCenterAo = true;
                if (mesh.Colors[i].z > 0.99f && mesh.Colors[i].x < 0.75f)
                    hasFractureRimAo = true;
            }
            Assert.True(hasCenterAo);
            if (shard.EdgeIsFracture.Contains(true))
            {
                sawFractureEdge = true;
                Assert.True(hasFractureRimAo);
            }

            // First vertex is front center with preserved world UV = RestCentroid * uvScale.
            Assert.Equal(shard.RestCentroid.x * 0.25, mesh.Uvs[0].x, 9);
            Assert.Equal(shard.RestCentroid.y * 0.25, mesh.Uvs[0].y, 9);
        }

        Assert.True(sawFractureEdge);
        Assert.True(Math.Abs(areaSum - pillar.Area) < 1e-3, $"Expected area conservation: sum={areaSum}, orig={pillar.Area}");
    }

    [Fact]
    public void FractureConvexPolygon_HandlesClockwiseTranslatedAndOctagonInputs()
    {
        Polygon2d oct = MakeRegularPolygon(new Vector2d(120.0, -45.0), 3.0, 8);
        oct.Reverse(); // CW input must still produce CCW shards with conserved area.

        var shards = PolygonFractureSim2d.FractureConvexPolygon(oct, new Vector2d(121.2, -44.1), 10, 42u);
        Assert.True(shards.Count >= 8);

        double sum = 0.0;
        foreach (var s in shards)
        {
            Assert.True(IsConvexCcw(s.LocalPoly));
            sum += s.Area;
        }
        Assert.True(Math.Abs(sum - oct.Area) < 1e-3);
    }

    [Fact]
    public void FractureConvexPolygon_DegenerateAndSingleShardInputsAreSafe()
    {
        Assert.Empty(PolygonFractureSim2d.FractureConvexPolygon(new Polygon2d(), Vector2d.Zero, 6, 1u));
        Assert.Empty(PolygonFractureSim2d.FractureConvexPolygon(MakeRect(0, 0, 1, 1), Vector2d.Zero, 0, 1u));

        var collinear = new Polygon2d(new[]
        {
            new Vector2d(0, 0), new Vector2d(1, 0), new Vector2d(2, 0)
        });
        Assert.Empty(PolygonFractureSim2d.FractureConvexPolygon(collinear, Vector2d.Zero, 5, 1u));

        Polygon2d box = MakeRect(0, 0, 2, 2);
        var single = PolygonFractureSim2d.FractureConvexPolygon(box, new Vector2d(double.NaN, 1.0), 1, 7u);
        Assert.Single(single);
        Assert.Equal(box.Area, single[0].Area, 9);
        Assert.True(single[0].BuildShardMesh(0.0, 1.0).AllFinite());
    }

    [Fact]
    public void StepShards_SettlesCleanlyOnFloor_AndIsBitDeterministic()
    {
        Polygon2d pillar = MakeRect(-0.5, 1.0, 0.5, 3.0);
        var a = PolygonFractureSim2d.FractureConvexPolygon(pillar, new Vector2d(0.0, 2.0), 8, 99u);
        var b = PolygonFractureSim2d.FractureConvexPolygon(pillar, new Vector2d(0.0, 2.0), 8, 99u);

        Assert.Equal(a.Count, b.Count);
        for (int i = 0; i < a.Count; i++)
            AssertMeshesBitIdentical(a[i].BuildShardMesh(0.3, 0.5), b[i].BuildShardMesh(0.3, 0.5));

        const double floorY = 0.0;
        for (int tick = 0; tick < 360; tick++)
        {
            PolygonFractureSim2d.StepShards(a, 1.0 / 60.0, floorY);
            PolygonFractureSim2d.StepShards(b, 1.0 / 60.0, floorY);
        }

        for (int i = 0; i < a.Count; i++)
        {
            Assert.True(a[i].Settled, $"Shard {i} did not settle in 6s (pos={a[i].Position}, vel={a[i].Velocity}, omega={a[i].AngularVelocity})");
            Assert.Equal(0.0, a[i].Velocity.Length, 12);
            Assert.Equal(0.0, a[i].AngularVelocity, 12);
            double minY = LowestWorldY(a[i]);
            Assert.InRange(minY, floorY - 1e-6, floorY + 0.02);

            Assert.Equal(BitConverter.DoubleToInt64Bits(a[i].Position.x), BitConverter.DoubleToInt64Bits(b[i].Position.x));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a[i].Position.y), BitConverter.DoubleToInt64Bits(b[i].Position.y));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a[i].Angle), BitConverter.DoubleToInt64Bits(b[i].Angle));
        }
    }

    // -------------------------------------------------------------------------
    // 2. TearableCloth2d
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(5)] // Cuts strictly between rows (splits interior triangles).
    [InlineData(6)] // Cuts directly along middle vertex row (twins vertices).
    public void TearableCloth2d_HorizontalSlash_ReducesSpringsAndSeparatesHalves(int rows)
    {
        var cloth = new TearableCloth2d(new Vector2d(0.0, 2.0), width: 2.0, height: 2.0, cols: 6, rows: rows);
        int springsBefore = cloth.ActiveSpringCount;
        int stride = cloth.Cols + 1;

        int cut = cloth.Slash(new Vector2d(-0.5, 1.0), new Vector2d(2.5, 1.0));
        Assert.True(cut > 0);
        Assert.True(cloth.ActiveSpringCount < springsBefore);
        Assert.Equal(cut, cloth.CutSpringCount);

        var meshCut = new NextGenMeshBuffer();
        cloth.BuildMesh(meshCut, z: -0.25);
        AssertNormalsUnitAndFinite(meshCut);
        Assert.All(meshCut.Positions, p => Assert.Equal(-0.25, p.z, 9));
        Assert.All(meshCut.Uvs, u =>
        {
            Assert.InRange(u.x, -1e-9, 1.0 + 1e-9);
            Assert.InRange(u.y, -1e-9, 1.0 + 1e-9);
        });

        // Simulate 1.2s under gravity and gentle breeze.
        for (int tick = 0; tick < 72; tick++)
            cloth.Step(1.0 / 60.0, new Vector2d(1.5, 0.0));

        // Top brass rod stays pinned; bottom row drops visibly far below upper half.
        for (int c = 0; c <= cloth.Cols; c++)
        {
            Assert.True(cloth.IsParticlePinned(c));
            Assert.Equal(2.0, cloth.GetParticlePosition(c).y, 9);
        }

        double maxUpperY = double.MinValue;
        double minBottomY = double.MaxValue;
        int bottomStart = rows * stride;
        for (int c = 0; c <= cloth.Cols; c++)
        {
            maxUpperY = Math.Max(maxUpperY, cloth.GetParticlePosition(c).y);
            minBottomY = Math.Min(minBottomY, cloth.GetParticlePosition(bottomStart + c).y);
        }

        Assert.True(maxUpperY - minBottomY > 4.0, $"Expected torn halves to separate sharply, got top={maxUpperY}, bottom={minBottomY}");

        var meshAfter = new NextGenMeshBuffer();
        cloth.BuildMesh(meshAfter, z: -0.25);
        AssertNormalsUnitAndFinite(meshAfter);
        Assert.True(meshAfter.TriangleCount > 0);
        Assert.Contains(meshAfter.Colors, c => c.x == 0.0f); // Pinned rod sway weight = 0.
        Assert.Contains(meshAfter.Colors, c => c.x >= 0.99f); // Bottom hem sway weight = 1.
    }

    [Fact]
    public void TearableCloth2d_VerticalSlash_AndWake_SeparateLeftRightHalves()
    {
        var cloth = new TearableCloth2d(new Vector2d(0.0, 2.0), width: 2.0, height: 2.0, cols: 5, rows: 5);
        int before = cloth.ActiveSpringCount;
        int cut = cloth.Slash(new Vector2d(1.0, 2.5), new Vector2d(1.0, -0.5));
        Assert.True(cut > 0);
        Assert.True(cloth.ActiveSpringCount < before);

        // Push left and right halves outward with clean non-overlapping opposing wakes.
        cloth.ApplyWakeImpulse(new Vector2d(0.40, 0.25), new Vector2d(-8.0, 0.0), 0.58);
        cloth.ApplyWakeImpulse(new Vector2d(1.60, 0.25), new Vector2d(8.0, 0.0), 0.58);
        for (int tick = 0; tick < 18; tick++)
            cloth.Step(1.0 / 60.0, new Vector2d(0.0, 0.0));

        int stride = cloth.Cols + 1;
        int bottomLeftIdx = cloth.Rows * stride;
        int bottomRightIdx = bottomLeftIdx + cloth.Cols;
        double lx = cloth.GetParticlePosition(bottomLeftIdx).x;
        double rx = cloth.GetParticlePosition(bottomRightIdx).x;
        Assert.True(lx < 0.0, $"Expected bottomLeft.x < 0, got lx={lx:F4}, rx={rx:F4}, cut={cut}, active={cloth.ActiveSpringCount}/{before}");
        Assert.True(rx > 2.0, $"Expected bottomRight.x > 2, got lx={lx:F4}, rx={rx:F4}");
        Assert.True(rx - lx > 2.1, $"Expected separation > 2.1, got {rx - lx:F4}");

        var mesh = new NextGenMeshBuffer();
        cloth.BuildMesh(mesh, 0.0);
        AssertNormalsUnitAndFinite(mesh);
    }

    [Fact]
    public void TearableCloth2d_DegenerateSlashesIgnored_AndSimulationIsBitDeterministic()
    {
        var a = new TearableCloth2d(new Vector2d(-1.0, 3.0), 2.0, 2.5, 6, 7);
        var b = new TearableCloth2d(new Vector2d(-1.0, 3.0), 2.0, 2.5, 6, 7);

        Assert.Equal(0, a.Slash(Vector2d.Zero, Vector2d.Zero));
        Assert.Equal(0, a.Slash(new Vector2d(double.NaN, 0.0), new Vector2d(1.0, 1.0)));
        Assert.Equal(0, a.Slash(new Vector2d(10.0, 10.0), new Vector2d(12.0, 10.0)));

        int cutA = a.Slash(new Vector2d(-1.5, 1.8), new Vector2d(1.5, 1.4));
        int cutB = b.Slash(new Vector2d(-1.5, 1.8), new Vector2d(1.5, 1.4));
        Assert.Equal(cutA, cutB);
        Assert.True(cutA > 0);

        for (int tick = 0; tick < 50; tick++)
        {
            if (tick == 12)
            {
                a.ApplyWakeImpulse(new Vector2d(0.0, 2.0), new Vector2d(5.0, -1.0), 1.5);
                b.ApplyWakeImpulse(new Vector2d(0.0, 2.0), new Vector2d(5.0, -1.0), 1.5);
            }
            a.Step(1.0 / 60.0, new Vector2d(2.2, 0.0));
            b.Step(1.0 / 60.0, new Vector2d(2.2, 0.0));
        }

        var ma = new NextGenMeshBuffer();
        var mb = new NextGenMeshBuffer();
        a.BuildMesh(ma, 0.5);
        b.BuildMesh(mb, 0.5);
        AssertMeshesBitIdentical(ma, mb);
    }

    // -------------------------------------------------------------------------
    // 3. VerletCage2d (MVC)
    // -------------------------------------------------------------------------

    [Fact]
    public void ComputeMeanValueWeights_SatisfiesPartitionOfUnityAndLinearPrecision()
    {
        var convexOct = MakeRegularPolygon(new Vector2d(0.0, 1.0), 1.5, 8);
        Vector2d[] interiorSamples =
        {
            new(0.0, 1.0),
            new(0.45, 1.35),
            new(-0.8, 0.4),
            new(1.1, 0.9),
            new(-0.2, 2.1)
        };

        foreach (var p in interiorSamples)
        {
            double[] w = VerletCage2d.ComputeMeanValueWeights(p, convexOct.Vertices);
            double sum = 0.0;
            Vector2d recon = Vector2d.Zero;
            for (int i = 0; i < convexOct.VertexCount; i++)
            {
                Assert.True(w[i] >= -1e-12); // Non-negative on convex cages.
                sum += w[i];
                recon += convexOct[i] * w[i];
            }
            Assert.Equal(1.0, sum, 10);
            Assert.True(recon.Distance(p) < 1e-6, $"Convex MVC failed at {p}: recon={recon}");
        }

        // Non-convex L-shaped cage (Hormann & Floater 2006 signed generalized MVC).
        Vector2d[] lCage =
        {
            new(0.0, 0.0), new(2.0, 0.0), new(2.0, 1.0),
            new(1.0, 1.0), new(1.0, 2.0), new(0.0, 2.0)
        };
        Vector2d[] lSamples = { new(0.5, 0.5), new(1.5, 0.4), new(0.4, 1.6), new(0.95, 0.95) };
        foreach (var p in lSamples)
        {
            double[] w = VerletCage2d.ComputeMeanValueWeights(p, lCage);
            double sum = 0.0;
            Vector2d recon = Vector2d.Zero;
            for (int i = 0; i < lCage.Length; i++)
            {
                sum += w[i];
                recon += lCage[i] * w[i];
            }
            Assert.Equal(1.0, sum, 10);
            Assert.True(recon.Distance(p) < 1e-6, $"Concave MVC failed at {p}: recon={recon}");
        }

        // CW orientation must produce identical precision.
        var cw = lCage.Reverse().ToArray();
        double[] wCw = VerletCage2d.ComputeMeanValueWeights(new Vector2d(0.4, 1.6), cw);
        Assert.Equal(1.0, wCw.Sum(), 10);
        Vector2d reconCw = Vector2d.Zero;
        for (int i = 0; i < cw.Length; i++) reconCw += cw[i] * wCw[i];
        Assert.True(reconCw.Distance(new Vector2d(0.4, 1.6)) < 1e-6);

        // Exact vertex and edge hits.
        double[] wVert = VerletCage2d.ComputeMeanValueWeights(lCage[2], lCage);
        Assert.Equal(1.0, wVert[2], 12);
        Assert.Equal(1.0, wVert.Sum(), 12);

        var edgePt = new Vector2d(0.6, 0.0);
        double[] wEdge = VerletCage2d.ComputeMeanValueWeights(edgePt, lCage);
        Assert.Equal(0.7, wEdge[0], 10);
        Assert.Equal(0.3, wEdge[1], 10);
        Assert.Equal(1.0, wEdge.Sum(), 12);
    }

    [Fact]
    public void VerletCage2d_WakeImpulseDisplacesTipsWhileRootsStayFixed_AndIsDeterministic()
    {
        Vector2d[] fernCage =
        {
            new(-0.35, 0.0),
            new(0.35, 0.0),
            new(0.55, 0.75),
            new(0.45, 1.55),
            new(0.0, 2.05),
            new(-0.45, 1.55),
            new(-0.55, 0.75)
        };

        var cageA = new VerletCage2d(fernCage);
        var cageB = new VerletCage2d(fernCage);
        var quad = BuildSubdividedQuad(-0.28, 0.05, 0.28, 1.85, cols: 3, rows: 6);
        cageA.BindMesh(quad.RestPos, quad.Uvs, quad.Indices, quad.Sway);
        cageB.BindMesh(quad.RestPos, quad.Uvs, quad.Indices, quad.Sway);

        // At rest, MVC reproduces every bound vertex identically.
        var restMesh = new NextGenMeshBuffer();
        cageA.DeformMesh(restMesh, z: 0.2);
        AssertNormalsUnitAndFinite(restMesh);
        for (int i = 0; i < quad.RestPos.Count; i++)
        {
            Assert.Equal(quad.RestPos[i].x, restMesh.Positions[i].x, 9);
            Assert.Equal(quad.RestPos[i].y, restMesh.Positions[i].y, 9);
            Assert.Equal(0.2, restMesh.Positions[i].z, 9);
        }

        // Apply Quickstep wake past upper fern fronds.
        var hunterPos = new Vector2d(-0.15, 1.5);
        var hunterVel = new Vector2d(7.5, 0.0);
        cageA.ApplyWakeImpulse(hunterPos, hunterVel, radius: 1.4);
        cageB.ApplyWakeImpulse(hunterPos, hunterVel, radius: 1.4);

        // Pinned roots stay strictly fixed; tip moves visibly.
        Assert.True(cageA.IsPinned(0));
        Assert.True(cageA.IsPinned(1));
        Assert.Equal(fernCage[0].x, cageA.GetCageVertex(0).x, 12);
        Assert.Equal(fernCage[0].y, cageA.GetCageVertex(0).y, 12);
        Assert.Equal(fernCage[1].x, cageA.GetCageVertex(1).x, 12);
        Assert.Equal(fernCage[1].y, cageA.GetCageVertex(1).y, 12);
        Assert.True(cageA.GetCageVertex(4).Distance(fernCage[4]) > 0.05);

        for (int tick = 0; tick < 40; tick++)
        {
            cageA.Step(1.0 / 60.0, new Vector2d(1.2, 0.0));
            cageB.Step(1.0 / 60.0, new Vector2d(1.2, 0.0));
        }

        var ma = new NextGenMeshBuffer();
        var mb = new NextGenMeshBuffer();
        cageA.DeformMesh(ma, z: 0.2);
        cageB.DeformMesh(mb, z: 0.2);
        AssertNormalsUnitAndFinite(ma);
        AssertMeshesBitIdentical(ma, mb);

        // Bound top vertices remain noticeably displaced while root cage vertices never moved.
        int topVert = quad.RestPos.Count - 2;
        Assert.True(new Vector2d(ma.Positions[topVert].x, ma.Positions[topVert].y).Distance(quad.RestPos[topVert]) > 0.01);
        Assert.Equal(fernCage[0].x, cageA.GetCageVertex(0).x, 12);
        Assert.Equal(fernCage[1].x, cageA.GetCageVertex(1).x, 12);
    }

    // -------------------------------------------------------------------------
    // 4. GearMesh2d
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(8, 1.2, 0.3, 0.35, 4)]
    [InlineData(12, 2.0, 0.4, 0.55, 5)]
    [InlineData(17, 2.6, 0.35, 0.65, 6)]
    [InlineData(24, 3.2, 0.5, 0.85, 0)]
    public void BuildSpurGearMesh_ValidFiniteGeometryWithExactToothCount(
        int teeth, double pitchRadius, double thicknessZ, double hubRadius, int spokes)
    {
        NextGenMeshBuffer meshA = GearMesh2d.BuildSpurGearMesh(teeth, pitchRadius, thicknessZ, hubRadius, spokes);
        NextGenMeshBuffer meshB = GearMesh2d.BuildSpurGearMesh(teeth, pitchRadius, thicknessZ, hubRadius, spokes);

        Assert.True(meshA.VertexCount > 0);
        Assert.True(meshA.TriangleCount > 0);
        AssertNormalsUnitAndFinite(meshA);
        AssertMeshesBitIdentical(meshA, meshB);

        // Positive signed volume confirms outward winding on rim, spokes, and hub boss.
        Assert.True(ComputeSignedMeshVolume(meshA) > 0.0);

        // Raised hub boss extends strictly beyond tooth plate thicknessZ * 0.5.
        double maxZ = meshA.Positions.Max(p => p.z);
        double minZ = meshA.Positions.Min(p => p.z);
        Assert.True(maxZ > thicknessZ * 0.5 + 1e-4);
        Assert.True(minZ < -thicknessZ * 0.5 - 1e-4);

        // Count outer tooth tip corners strictly on the front face (normal +Z, z == thicknessZ * 0.5).
        double maxR = meshA.Positions.Max(p => Math.Sqrt(p.x * p.x + p.y * p.y));
        var tipAngles = new List<double>();
        for (int i = 0; i < meshA.VertexCount; i++)
        {
            Vector3d p = meshA.Positions[i];
            if (meshA.Normals[i].z < 0.99 || Math.Abs(p.z - thicknessZ * 0.5) > 1e-6)
                continue;
            double r = Math.Sqrt(p.x * p.x + p.y * p.y);
            if (r > maxR - 1e-5)
            {
                double ang = Math.Atan2(p.y, p.x);
                if (ang < 0.0) ang += Math.PI * 2.0;
                tipAngles.Add(ang);
            }
        }
        // Each tooth has exactly 2 outer tip corner vertices on the front face.
        Assert.Equal(teeth * 2, tipAngles.Count);
    }

    [Fact]
    public void BuildSpurGearMesh_InvalidInputsReturnEmptyBuffer()
    {
        Assert.Equal(0, GearMesh2d.BuildSpurGearMesh(2, 1.0, 0.2, 0.3).VertexCount);
        Assert.Equal(0, GearMesh2d.BuildSpurGearMesh(10, 0.0, 0.2, 0.3).VertexCount);
        Assert.Equal(0, GearMesh2d.BuildSpurGearMesh(10, 1.0, -0.2, 0.3).VertexCount);
        Assert.Equal(0, GearMesh2d.BuildSpurGearMesh(10, double.NaN, 0.2, 0.3).VertexCount);
    }

    [Theory]
    [InlineData(12, 18)]
    [InlineData(10, 15)]
    [InlineData(9, 21)]
    public void ComputeMeshingAngle_ExactGearRatioAndToothInGroovePhase(int driverTeeth, int drivenTeeth)
    {
        double phase = GearMesh2d.ComputeMeshingPhaseOffset(drivenTeeth);
        double pitch1 = 2.0 * Math.PI / driverTeeth;
        double pitch2 = 2.0 * Math.PI / drivenTeeth;

        // Advancing driver by exactly 1 tooth pitch reverses driven by exactly 1 tooth pitch.
        double a0 = GearMesh2d.ComputeMeshingAngle(0.0, driverTeeth, drivenTeeth, phase);
        double a1 = GearMesh2d.ComputeMeshingAngle(pitch1, driverTeeth, drivenTeeth, phase);
        Assert.Equal(-pitch2, a1 - a0, 12);

        // Arbitrary ratio check.
        const double driverAngle = 0.73;
        double expected = -driverAngle * (driverTeeth / (double)drivenTeeth) + phase;
        Assert.Equal(expected, GearMesh2d.ComputeMeshingAngle(driverAngle, driverTeeth, drivenTeeth, phase), 12);

        // Verify local angle PI (facing driver tooth 0 at +X) lands on the exact midpoint of a driven groove.
        double drivenLocalAtContact = Math.PI - a0;
        double toothPos = (drivenLocalAtContact / pitch2) % 1.0;
        if (toothPos < 0.0) toothPos += 1.0;
        Assert.Equal(0.5, toothPos, 10);
    }
}
