using g3;
using g3.Clipper2;

namespace LanternLane.Poly.Core;

public sealed record ClippedBeamResult(
    List<PolyLine2d> Segments,
    bool BlockedByEctoplasm,
    bool HitMirror,
    bool HitBoss);

/// <summary>
/// Section 5: Golden lantern beam reflection off an angled brass mirror, clipped directly against
/// carved ectoplasm wall polygons using <see cref="Clipper2Polygons.ClipPolyLines"/>.
/// Carving a hole through the ectoplasm wall literally lets the beam shine through!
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
        double worldScale)
    {
        var d = dir;
        if (d.Length > 1e-12) d.Normalize(); else d = new Vector2d(1, 0);

        // 1. Trace raw ray + optional single bounce off the brass mirror
        double mirrorT = maxLen;
        bool hitMirror = false;
        Vector2d hitPt = origin + d * maxLen;
        var line = new Line2d(origin, d);
        var mSeg = new Segment2d(mirror.A, mirror.B);
        var intr = new IntrLine2Segment2(line, mSeg);
        intr.Find();
        if (intr.Quantity > 0 && intr.Parameter > 1e-4 * worldScale && intr.Parameter < mirrorT)
        {
            mirrorT = intr.Parameter;
            hitPt = origin + d * mirrorT;
            hitMirror = true;
        }

        var rawLines = new List<PolyLine2d>();
        rawLines.Add(new PolyLine2d(new[] { origin, hitPt }));
        if (hitMirror)
        {
            var n = mirror.Normal.Dot(d) <= 0 ? mirror.Normal : -mirror.Normal;
            var rDir = d - 2.0 * d.Dot(n) * n;
            rDir.Normalize();
            rawLines.Add(new PolyLine2d(new[] { hitPt + n * (0.01 * worldScale), hitPt + rDir * Math.Max(0.5 * worldScale, maxLen - mirrorT) }));
        }

        // 2. Clip raw beam polylines against current carved ectoplasm barrier polygons using Clipper2Polygons.ClipPolyLines!
        var walls = new List<GeneralPolygon2d>();
        for (int i = 0; i < ectoplasmWalls.Count; i++)
        {
            var gp = BlobMergeSplit.ExtractBoundaryPolygon(ectoplasmWalls[i]);
            if (gp.Outer.VertexCount >= 3) walls.Add(gp);
        }

        List<PolyLine2d> kept;
        bool blocked = false;
        if (walls.Count > 0)
        {
            var opts = new Clipper2Options { FillRule = FillRule.NonZero, PrecisionBits = CutAndUvEngine.PrecisionBits };
            var clipRes = Clipper2Polygons.ClipPolyLines(ClipType.Difference, rawLines, walls, opts);
            kept = clipRes.Ok ? clipRes.PolyLines : rawLines;
            var hitCheck = Clipper2Polygons.ClipPolyLines(ClipType.Intersection, rawLines, walls, opts);
            blocked = hitCheck.Ok && hitCheck.PolyLines.Count > 0;
        }
        else
        {
            kept = rawLines;
        }

        // Keep only the first contiguous segment reachable from origin so carved holes open passage truthfully
        bool hitBoss = false;
        var outLines = new List<PolyLine2d>();
        double bestOriginDist = double.PositiveInfinity;
        PolyLine2d? firstSeg = null;
        foreach (var pl in kept)
        {
            if (pl.VertexCount < 2) continue;
            double d0 = Math.Min((pl[0] - origin).Length, (pl[pl.VertexCount - 1] - origin).Length);
            if (d0 < bestOriginDist) { bestOriginDist = d0; firstSeg = pl; }
        }
        if (firstSeg != null)
        {
            outLines.Add(firstSeg);
            // If firstSeg reaches the mirror (not blocked early), include the reflected bounce too!
            if (hitMirror && !blocked)
            {
                foreach (var pl in kept)
                {
                    if (ReferenceEquals(pl, firstSeg) || pl.VertexCount < 2) continue;
                    outLines.Add(pl);
                }
            }
        }

        foreach (var pl in outLines)
        {
            for (int i = 0; i < pl.VertexCount - 1; i++)
            {
                var s = new Segment2d(pl[i], pl[i + 1]);
                if (s.DistanceSquared(bossCenter) <= bossRadius * bossRadius) hitBoss = true;
            }
        }
        return new ClippedBeamResult(outLines, blocked, hitMirror, hitBoss);
    }
}
