using g3;
using g3.Clipper2;

namespace LanternLane.Poly.Core;

public sealed record BlobOpResult(
    bool Ok,
    List<DeformEngine.SoftBlobBody> Blobs,
    double AreaBefore,
    double AreaAfter,
    double AreaDriftPct,
    int ComponentCount,
    string? Failure);

/// <summary>
/// Section 5: Soft-blob merge via Clipper2Polygons.Union and split via Clipper2Polygons.Difference.
/// Re-triangulates every resulting component via ConstrainedDelaunayMesh2 and re-seeds Verlet springs.
/// </summary>
public static class BlobMergeSplit
{
    public static GeneralPolygon2d ExtractBoundaryPolygon(PolyMesh2d m)
    {
        var adj = new Dictionary<int, int>();
        foreach (var e in m.BoundaryEdges) adj[e.A] = e.B;
        var visited = new HashSet<int>();
        Polygon2d? best = null;
        double bestArea = -1.0;

        foreach (var start in adj.Keys)
        {
            if (visited.Contains(start)) continue;
            var pts = new List<Vector2d>();
            int cur = start;
            while (!visited.Contains(cur) && adj.TryGetValue(cur, out int next))
            {
                visited.Add(cur);
                pts.Add(m.Positions[cur]);
                cur = next;
                if (pts.Count > m.Positions.Length + 2) break;
            }
            if (pts.Count < 3) continue;
            var p = new Polygon2d(pts);
            double a = Math.Abs(p.SignedArea);
            if (a > bestArea) { bestArea = a; best = p; }
        }
        if (best == null) return new GeneralPolygon2d(new Polygon2d());
        if (best.SignedArea < 0) best.Reverse();
        return new GeneralPolygon2d(best);
    }

    public static BlobOpResult MergeBlobs(
        IReadOnlyList<DeformEngine.SoftBlobBody> blobs,
        double worldScale,
        int nextIdSeed = 800)
    {
        if (blobs.Count < 2)
            return new BlobOpResult(true, blobs.ToList(), 0, 0, 0, blobs.Count, null);

        double areaBefore = 0.0;
        var subjects = new List<GeneralPolygon2d>(blobs.Count);
        // If physics drift separated the blobs, gently slide them together toward their midpoint X
        // so Clipper2.Union fuses them into a single connected polygon mesh.
        double minOverlap = 0.35 * worldScale;
        var boundsList = blobs.Select(b => b.Mesh.ComputeBounds()).ToList();
        bool needsPull = false;
        if (blobs.Count == 2)
        {
            double ovX = Math.Min(boundsList[0].Max.x, boundsList[1].Max.x) - Math.Max(boundsList[0].Min.x, boundsList[1].Min.x);
            double ovY = Math.Min(boundsList[0].Max.y, boundsList[1].Max.y) - Math.Max(boundsList[0].Min.y, boundsList[1].Min.y);
            if (ovX < minOverlap || ovY < minOverlap) needsPull = true;
        }
        double midX = boundsList.Average(b => b.Center.x);
        double midY = boundsList.Average(b => b.Center.y);

        for (int i = 0; i < blobs.Count; i++)
        {
            areaBefore += Math.Abs(blobs[i].Mesh.SignedArea());
            var gp = ExtractBoundaryPolygon(blobs[i].Mesh);
            if (needsPull)
            {
                double dx = (midX - boundsList[i].Center.x) * 0.58;
                double dy = (midY - boundsList[i].Center.y) * 0.80;
                gp.Outer.Translate(new Vector2d(dx, dy));
            }
            subjects.Add(gp);
        }

        var box = AxisAlignedBox2d.Empty;
        foreach (var gp in subjects) { var pb = gp.Outer.Bounds; box.Contain(pb.Min); box.Contain(pb.Max); }
        ClipperFrame.ForBounds(box, margin: 0.0, precisionBits: CutAndUvEngine.PrecisionBits, out ClipperFrame frame);
        var opts = new Clipper2Options { FillRule = FillRule.NonZero, PrecisionBits = CutAndUvEngine.PrecisionBits, Frame = frame };

        // Union first pair into running result (handles 2+ blobs deterministically)
        var res = Clipper2Polygons.Union(new[] { subjects[0] }, subjects.Skip(1), opts);
        if (!res.Ok)
            return new BlobOpResult(false, blobs.ToList(), areaBefore, areaBefore, 0, blobs.Count, $"Clipper2 Union failed: {res.Status}");

        var outBlobs = new List<DeformEngine.SoftBlobBody>(res.Polygons.Count);
        double areaAfter = 0.0;
        for (int i = 0; i < res.Polygons.Count; i++)
        {
            var gp = res.Polygons[i];
            if (Math.Abs(gp.Outer.SignedArea) < 1e-3 * worldScale * worldScale) continue;
            var mesh = CutAndUvEngine.TriangulateGeneralPolygon(
                nextIdSeed + i, PolyMaterial.Ectoplasm, gp, worldSpaceUv: true, tileSize: 2.2 * worldScale,
                destructible: true, hasRimGlow: true, prevMesh: null, cutterEdges: null, prevCutEdges: null);
            areaAfter += Math.Abs(mesh.SignedArea());
            outBlobs.Add(new DeformEngine.SoftBlobBody(mesh, worldScale));
        }

        double driftPct = areaBefore > 1e-12 ? Math.Abs(areaAfter - areaBefore) / areaBefore * 100.0 : 0.0;
        bool ok = outBlobs.Count >= 1 && outBlobs.All(b => b.Mesh.CountFlippedTriangles() == 0);
        return new BlobOpResult(ok, outBlobs, areaBefore, areaAfter, Math.Round(driftPct, 3), outBlobs.Count, ok ? null : "Merge produced flipped triangle or empty mesh");
    }

    public static BlobOpResult SplitBlobVertical(
        DeformEngine.SoftBlobBody blob,
        double cutX,
        double halfGap,
        double worldScale,
        int nextIdSeed = 850)
    {
        double areaBefore = Math.Abs(blob.Mesh.SignedArea());
        var gp = ExtractBoundaryPolygon(blob.Mesh);
        var bounds = gp.Outer.Bounds;
        var slice = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(cutX - halfGap, bounds.Min.y - 1.0 * worldScale),
            new Vector2d(cutX + halfGap, bounds.Min.y - 1.0 * worldScale),
            new Vector2d(cutX + halfGap, bounds.Max.y + 1.0 * worldScale),
            new Vector2d(cutX - halfGap, bounds.Max.y + 1.0 * worldScale)
        }));

        var box = bounds;
        box.Contain(slice.Outer.Bounds.Min);
        box.Contain(slice.Outer.Bounds.Max);
        ClipperFrame.ForBounds(box, margin: 0.0, precisionBits: CutAndUvEngine.PrecisionBits, out ClipperFrame frame);
        var opts = new Clipper2Options { FillRule = FillRule.NonZero, PrecisionBits = CutAndUvEngine.PrecisionBits, Frame = frame };

        var diff = Clipper2Polygons.Difference(new[] { gp }, new[] { slice }, opts);
        var inter = Clipper2Polygons.Intersection(new[] { gp }, new[] { slice }, opts);
        if (!diff.Ok || !inter.Ok)
            return new BlobOpResult(false, new List<DeformEngine.SoftBlobBody> { blob }, areaBefore, areaBefore, 0, 1, "Clipper2 Split failed");

        var outBlobs = new List<DeformEngine.SoftBlobBody>(diff.Polygons.Count);
        double areaAfter = 0.0;
        for (int i = 0; i < diff.Polygons.Count; i++)
        {
            var part = diff.Polygons[i];
            if (Math.Abs(part.Outer.SignedArea) < 1e-3 * worldScale * worldScale) continue;
            var mesh = CutAndUvEngine.TriangulateGeneralPolygon(
                nextIdSeed + i, PolyMaterial.Ectoplasm, part, worldSpaceUv: true, tileSize: 2.2 * worldScale,
                destructible: true, hasRimGlow: true, prevMesh: null, cutterEdges: null, prevCutEdges: null);
            areaAfter += Math.Abs(mesh.SignedArea());
            outBlobs.Add(new DeformEngine.SoftBlobBody(mesh, worldScale));
        }

        double removed = 0.0;
        foreach (var rp in inter.Polygons) removed += Math.Abs(rp.Area);
        double driftPct = areaBefore > 1e-12 ? Math.Abs(areaBefore - (areaAfter + removed)) / areaBefore * 100.0 : 0.0;
        bool ok = outBlobs.Count >= 1 && driftPct <= 1e-4 && outBlobs.All(b => b.Mesh.CountFlippedTriangles() == 0);
        return new BlobOpResult(ok, outBlobs, areaBefore, areaAfter, Math.Round(driftPct, 5), outBlobs.Count, ok ? null : $"Split oracle fail: drift={driftPct}%, count={outBlobs.Count}");
    }
}
