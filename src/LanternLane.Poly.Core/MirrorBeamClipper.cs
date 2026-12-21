using g3;
using g3.Clipper2;

namespace LanternLane.Poly.Core;

public sealed record ClippedBeamResult(
    List<PolyLine2d> Segments,
    bool BlockedByEctoplasm,
    bool HitMirror,
    bool HitBoss,
    int BounceCount = 0);

/// <summary>
/// Multi-mirror golden lantern beam reflection tracer clipped directly against carved ectoplasm
/// wall polygons using <see cref="Clipper2Polygons.ClipPolyLines"/>.
/// Supports single-bounce (Act I Dustwick) and chained double-bounce (Act II Hushmire / Act III Frostbell) bank shots!
/// </summary>
public static class MirrorBeamClipper
{
    public static ClippedBeamResult TraceAndClip(
        Vector2d origin,
        Vector2d dir,
        double maxLen,
        IReadOnlyList<PolyMesh2d> ectoplasmWalls,
        (Vector2d A, Vector2d B, Vector2d Normal) mirror,
        Vector2d bossCenter,
        double bossRadius,
        double worldScale) =>
        TraceMultiBounce(origin, dir, maxLen, ectoplasmWalls, new[] { mirror }, bossCenter, bossRadius, worldScale, maxBounces: 2);

    public static ClippedBeamResult TraceMultiBounce(
        Vector2d origin,
        Vector2d dir,
        double maxLen,
        IReadOnlyList<PolyMesh2d> ectoplasmWalls,
        IReadOnlyList<(Vector2d A, Vector2d B, Vector2d Normal)> mirrors,
        Vector2d bossCenter,
        double bossRadius,
        double worldScale,
        int maxBounces = 3)
    {
        var walls = new List<GeneralPolygon2d>(ectoplasmWalls.Count);
        for (int i = 0; i < ectoplasmWalls.Count; i++)
        {
            var gp = BlobMergeSplit.ExtractBoundaryPolygon(ectoplasmWalls[i]);
            if (gp.Outer.VertexCount >= 3) walls.Add(gp);
        }

        Clipper2Options? opts = walls.Count > 0
            ? new Clipper2Options { FillRule = FillRule.NonZero, PrecisionBits = CutAndUvEngine.PrecisionBits }
            : null;

        var d = dir;
        if (d.Length > 1e-12) d.Normalize(); else d = new Vector2d(1, 0);

        var curOrigin = origin;
        double remaining = maxLen;
        int lastMirrorIdx = -1;
        bool blocked = false;
        bool hitMirrorAny = false;
        bool hitBoss = false;
        int bounceCount = 0;
        var outLines = new List<PolyLine2d>();

        for (int bounce = 0; bounce <= maxBounces && remaining > 0.2 * worldScale; bounce++)
        {
            // Find closest mirror ahead along curOrigin + t * d
            double bestT = remaining;
            int hitIdx = -1;
            Vector2d hitPt = curOrigin + d * remaining;
            var line = new Line2d(curOrigin, d);
            for (int mi = 0; mi < mirrors.Count; mi++)
            {
                if (mi == lastMirrorIdx) continue;
                var mSeg = new Segment2d(mirrors[mi].A, mirrors[mi].B);
                var intr = new IntrLine2Segment2(line, mSeg);
                intr.Find();
                if (intr.Quantity > 0 && intr.Parameter > 1e-3 * worldScale && intr.Parameter < bestT)
                {
                    bestT = intr.Parameter;
                    hitPt = curOrigin + d * bestT;
                    hitIdx = mi;
                }
            }

            var rawSeg = new PolyLine2d(new[] { curOrigin, hitPt });
            PolyLine2d? keptSeg = rawSeg;
            bool segBlocked = false;

            if (walls.Count > 0 && opts != null)
            {
                var diff = Clipper2Polygons.ClipPolyLines(ClipType.Difference, new[] { rawSeg }, walls, opts);
                var inter = Clipper2Polygons.ClipPolyLines(ClipType.Intersection, new[] { rawSeg }, walls, opts);
                segBlocked = inter.Ok && inter.PolyLines.Count > 0;
                if (diff.Ok)
                {
                    double bestDist = double.PositiveInfinity;
                    keptSeg = null;
                    foreach (var pl in diff.PolyLines)
                    {
                        if (pl.VertexCount < 2) continue;
                        double d0 = Math.Min((pl[0] - curOrigin).Length, (pl[pl.VertexCount - 1] - curOrigin).Length);
                        if (d0 < bestDist) { bestDist = d0; keptSeg = pl; }
                    }
                    // If origin started inside a wall, don't emit past the wall
                    if (keptSeg != null && segBlocked && bestDist > 0.25 * worldScale)
                        keptSeg = null;
                }
            }

            if (keptSeg != null && keptSeg.VertexCount >= 2)
            {
                outLines.Add(keptSeg);
                for (int i = 0; i < keptSeg.VertexCount - 1; i++)
                {
                    var s = new Segment2d(keptSeg[i], keptSeg[i + 1]);
                    if (s.DistanceSquared(bossCenter) <= bossRadius * bossRadius) hitBoss = true;
                }
            }

            if (segBlocked)
            {
                blocked = true;
                break; // Wall genuinely stops the beam before it reaches the next mirror!
            }

            if (hitIdx < 0) break;

            // Bounce off mirror hitIdx!
            hitMirrorAny = true;
            bounceCount++;
            lastMirrorIdx = hitIdx;
            var n = mirrors[hitIdx].Normal.Dot(d) <= 0 ? mirrors[hitIdx].Normal : -mirrors[hitIdx].Normal;
            n.Normalize();
            d = d - 2.0 * d.Dot(n) * n;
            d.Normalize();
            curOrigin = hitPt + n * (0.015 * worldScale);
            remaining -= bestT;
        }

        return new ClippedBeamResult(outLines, blocked, hitMirrorAny, hitBoss, bounceCount);
    }
}
