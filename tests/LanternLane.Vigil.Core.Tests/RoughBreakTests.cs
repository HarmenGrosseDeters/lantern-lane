using g3;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class RoughBreakTests
{
    // two halves of a block that broke along x = 0
    private const double High = 0.5;
    private static DMesh3 Half(int side)
    {
        var box = new TrivialBox3Generator { Box = new Box3d(new Vector3d(side * 0.4, 0, 0), new Vector3d(0.4, High, High)) };
        return box.Generate().MakeDMesh();
    }

    private static double Inside(Vector3d p) => Math.Min(High - Math.Abs(p.y), High - Math.Abs(p.z));

    private static (DMesh3 Mesh, HashSet<int> Fresh) Rough(int side)
    {
        var half = Half(side);
        return RoughBreak.Of(half, t => Math.Abs(half.GetTriCentroid(t).x) < 1e-9, Inside);
    }

    [Fact]
    public void ABreakFaceIsRough_AndTheOldSurfaceKeepsItsShape()
    {
        foreach (int side in new[] { -1, 1 })
        {
            var (mesh, fresh) = Rough(side);
            Assert.True(mesh.IsClosed());
            Assert.True(mesh.CheckValidity(eFailMode: FailMode.ReturnOnly));
            Assert.True(fresh.Count > 200, $"{fresh.Count} triangles");
            var deep = fresh.SelectMany(t => { var v = mesh.GetTriangle(t); return new[] { v.a, v.b, v.c }; }).Distinct().Select(v => mesh.GetVertex(v).x).ToList();
            Assert.InRange(deep.Max(), 0.012, RoughBreak.Deepest);
            Assert.InRange(deep.Min(), -RoughBreak.Deepest, -0.012);
            foreach (int t in mesh.TriangleIndices())
            {
                if (fresh.Contains(t)) continue;
                var p = mesh.GetTriCentroid(t);
                double off = new[] { Math.Abs(p.x - side * 0.8), High - Math.Abs(p.y), High - Math.Abs(p.z) }.Min(Math.Abs);
                Assert.True(off < 1e-9, $"{p} left the old surface");
            }
            Assert.All(mesh.Vertices(), p => Assert.True(Inside(p) > -1e-9, $"{p} broke through"));
        }
    }

    /// <summary>The measure of depth is only roughly right near a bevelled rim: a corner on the rim stays all the same.</summary>
    [Fact]
    public void TheRimStays_AlsoWhenTheDepthThereIsWrong()
    {
        var half = Half(1);
        var (mesh, fresh) = RoughBreak.Of(half, t => Math.Abs(half.GetTriCentroid(t).x) < 1e-9, _ => 1);
        int rim = 0;
        foreach (int v in mesh.VertexIndices())
        {
            if (mesh.VtxTrianglesItr(v).All(fresh.Contains)) continue;
            var p = mesh.GetVertex(v);
            Assert.True(Math.Abs(p.x) < 1e-12 || Math.Abs(p.x - 0.8) < 1e-12, $"{p} moved");
            rim++;
        }
        Assert.True(rim > 40);
    }

    [Fact]
    public void WhatTheOnePieceLoses_TheOtherOneHas()
    {
        var (a, fa) = Rough(-1);
        var (b, fb) = Rough(1);
        double Volume(DMesh3 m) => MeshMeasurements.VolumeArea(m, m.TriangleIndices(), m.GetVertex).x;
        Assert.InRange(Volume(a) + Volume(b), 1.6 - 1e-3, 1.6 + 1e-3);
        var other = new DMeshAABBTree3(b, true);
        foreach (int t in fa)
        {
            var p = a.GetTriCentroid(t);
            Assert.True(b.GetVertex(b.GetTriangle(other.FindNearestTriangle(p)).a).Distance(p) < 0.2);
            Assert.True(Math.Sqrt(MeshQueries.TriDistanceSqr(b, other.FindNearestTriangle(p), p)) < 0.02, $"a gap at {p}");
        }
    }

    /// <summary>A cut often leaves a fan of thin triangles behind. Bent, they would show as scratches.</summary>
    [Fact]
    public void AFanOfThinTrianglesIsEvenedOutFirst()
    {
        var half = Half(1);
        bool OnFace(int t) => Math.Abs(half.GetTriCentroid(t).x) < 1e-9;
        for (int i = 0; i < 24; i++)
        {
            // one side of the face gets many corners, all joined to the same one far away
            int e = half.EdgeIndices().Where(k => { var t = half.GetEdgeT(k); return OnFace(t.a) != OnFace(t.b); })
                .Where(k => half.GetEdgePoint(k, 0.5).y > High - 1e-9).MaxBy(k => { var v = half.GetEdgeV(k); return half.GetVertex(v.a).Distance(half.GetVertex(v.b)); });
            half.SplitEdge(e, out _);
        }
        var (mesh, fresh) = RoughBreak.Of(half, OnFace, _ => 0);
        int thin = fresh.Count(t => { return Enumerable.Range(0, 3).Min(k => mesh.GetTriInternalAngleR(t, k)) < 12 * MathUtil.Deg2Rad; });
        Assert.True(mesh.IsClosed());
        Assert.True(thin < 0.03 * fresh.Count, $"{thin} of {fresh.Count} are thin");
        Assert.InRange(fresh.Sum(mesh.GetTriArea), 1 - 1e-9, 1 + 1e-9);
    }

    [Fact]
    public void TheSamePieceGivesTheSameFaces_AndIsNotChangedItself()
    {
        var half = Half(1);
        var before = half.Vertices().ToList();
        var one = RoughBreak.Of(half, t => Math.Abs(half.GetTriCentroid(t).x) < 1e-9, Inside).Mesh;
        Assert.Equal(before, half.Vertices().ToList());
        Assert.Equal(one.Vertices().ToList(), Rough(1).Mesh.Vertices().ToList());
    }
}
