using g3;
using g3.Clipper2;

namespace LanternLane.Poly.Core;

/// <summary>
/// Polygon construction, Clipper2 cutting, CDT/Quality triangulation, barycentric UV recomputation
/// via <see cref="TriangulationMesh2.TryLocate"/>, cut-edge rim flagging, and glass shattering.
/// Implements plan sections 4.1–4.4 and cut oracles.
/// </summary>
public static class CutAndUvEngine
{
    public const int PrecisionBits = 40;

    public static PolyMesh2d BuildWorldRect(int id, PolyMaterial mat, double minX, double minY, double maxX, double maxY, double tileSize, bool destructible = false)
    {
        var outer = new Polygon2d(new[]
        {
            new Vector2d(minX, minY),
            new Vector2d(maxX, minY),
            new Vector2d(maxX, maxY),
            new Vector2d(minX, maxY)
        });
        return TriangulateGeneralPolygon(id, mat, new GeneralPolygon2d(outer), worldSpaceUv: true, tileSize, destructible, hasRimGlow: destructible, prevMesh: null, cutterEdges: null, prevCutEdges: null);
    }

    public static PolyMesh2d BuildRegularPolygon(int id, PolyMaterial mat, Vector2d center, double radius, int sides, double tileSize, bool worldSpaceUv = true)
    {
        var pts = new Vector2d[sides];
        for (int i = 0; i < sides; i++)
        {
            double a = (Math.PI * 2.0 * i) / sides;
            pts[i] = new Vector2d(center.x + Math.Cos(a) * radius, center.y + Math.Sin(a) * radius);
        }
        return TriangulateGeneralPolygon(id, mat, new GeneralPolygon2d(new Polygon2d(pts)), worldSpaceUv, tileSize, destructible: false, hasRimGlow: true, prevMesh: null, cutterEdges: null, prevCutEdges: null);
    }

    /// <summary>
    /// Builds a subdivided rest-pose skinned quad mesh (cols x rows grid) with fixed [0..1] UVs.
    /// Useful for UV-skinned characters (Lighter, Dustwick) and Tier A/B/C deformation tests.
    /// </summary>
    public static PolyMesh2d BuildSkinnedGrid(int id, PolyMaterial mat, double width, double height, int cols, int rows)
    {
        int vx = cols + 1, vy = rows + 1;
        var rest = new Vector2d[vx * vy];
        var pos = new Vector2d[vx * vy];
        var uvs = new Vector2d[vx * vy];
        for (int j = 0; j < vy; j++)
        {
            double v = (double)j / rows;
            double y = (v - 0.5) * height;
            for (int i = 0; i < vx; i++)
            {
                double u = (double)i / cols;
                double x = (u - 0.5) * width;
                int k = j * vx + i;
                rest[k] = new Vector2d(x, y);
                pos[k] = rest[k];
                uvs[k] = new Vector2d(u, 1.0 - v); // Image top=0 -> world top=+height/2
            }
        }
        var tris = new Index3i[cols * rows * 2];
        int ti = 0;
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < cols; i++)
            {
                int a = j * vx + i, b = a + 1, c = a + vx, d = c + 1;
                tris[ti++] = new Index3i(a, b, d);
                tris[ti++] = new Index3i(a, d, c);
            }
        }
        var bEdges = ExtractBoundaryEdges(tris, cutterEdges: null, prevCutEdges: null, pos, eps: 1e-4);
        return new PolyMesh2d
        {
            Id = id, Material = mat, WorldSpaceUv = false, TileSize = 1.0,
            IsDestructible = false, HasRimGlow = false,
            RestPositions = rest, Positions = pos, RestUvs = uvs, Triangles = tris, BoundaryEdges = bEdges
        };
    }

    public static PolyMesh2d BuildBlastPolygon(Vector2d center, double radius, int sides = 12)
    {
        var pts = new Vector2d[sides];
        for (int i = 0; i < sides; i++)
        {
            double a = (Math.PI * 2.0 * i) / sides;
            pts[i] = new Vector2d(center.x + Math.Cos(a) * radius, center.y + Math.Sin(a) * radius);
        }
        return new PolyMesh2d
        {
            Id = -1, Material = PolyMaterial.SolidGold,
            RestPositions = pts, Positions = (Vector2d[])pts.Clone(), RestUvs = new Vector2d[sides]
        };
    }

    /// <summary>
    /// Cuts a list of destructible polygon pieces with <paramref name="cutterOuter"/> using Clipper2 Difference
    /// and Intersection on a single shared power-of-two integer frame, recomputes barycentric UVs via
    /// <see cref="TriangulationMesh2.TryLocate"/> for skinned meshes, flags newly cut edges, and verifies all 4 cut oracles.
    /// </summary>
    public static PolyCutResult CutPieces(
        IReadOnlyList<PolyMesh2d> sourcePieces,
        Polygon2d cutterOuter,
        double worldScale,
        int nextIdSeed = 100)
    {
        double areaBefore = 0.0;
        double restAreaBefore = 0.0;
        var subjectPolys = new List<GeneralPolygon2d>();
        var cutterEdges = ExtractPolygonSegments(cutterOuter);
        var prevCutEdges = new List<(Vector2d A, Vector2d B)>();

        for (int i = 0; i < sourcePieces.Count; i++)
        {
            var pm = sourcePieces[i];
            areaBefore += Math.Abs(pm.SignedArea());
            restAreaBefore += Math.Abs(pm.RestSignedArea());
            foreach (var gp in ExtractGeneralPolygons(pm))
                subjectPolys.Add(gp);
            foreach (var be in pm.BoundaryEdges)
                if (be.IsCutEdge) prevCutEdges.Add((pm.Positions[be.A], pm.Positions[be.B]));
        }

        if (subjectPolys.Count == 0)
            return new PolyCutResult(new List<PolyMesh2d>(), 0.0, new CutOracleResult(true, 0, 0, 0, 0, 0, true, true, true, null));

        var clipPolys = new[] { new GeneralPolygon2d(cutterOuter) };
        var frame = BuildSharedFrame(subjectPolys, clipPolys);
        var opts = new Clipper2Options { FillRule = FillRule.NonZero, PrecisionBits = PrecisionBits, Frame = frame };

        Clipper2Result diff = Clipper2Polygons.Difference(subjectPolys, clipPolys, opts);
        Clipper2Result inter = Clipper2Polygons.Intersection(subjectPolys, clipPolys, opts);
        if (!diff.Ok || !inter.Ok)
        {
            return new PolyCutResult(sourcePieces.ToList(), 0.0,
                new CutOracleResult(false, areaBefore, areaBefore, 0, 1.0, 0, false, true, true,
                    $"Clipper2 failed: diff={diff.Status}, inter={inter.Status}"));
        }

        var sampleMeta = sourcePieces[0];
        var outPieces = new List<PolyMesh2d>(diff.Polygons.Count);
        double areaAfter = 0.0;
        double restAreaAfter = 0.0;
        int flippedTotal = 0;
        bool allValid = true;
        double eps = 1e-4 * worldScale;

        for (int i = 0; i < diff.Polygons.Count; i++)
        {
            var gp = diff.Polygons[i];
            if (Math.Abs(gp.Outer.SignedArea) < 1e-4 * worldScale * worldScale) continue;
            var piece = TriangulateGeneralPolygon(
                nextIdSeed + i, sampleMeta.Material, gp, sampleMeta.WorldSpaceUv, sampleMeta.TileSize,
                sampleMeta.IsDestructible, hasRimGlow: true,
                prevMesh: sampleMeta.WorldSpaceUv ? null : sampleMeta,
                cutterEdges: cutterEdges, prevCutEdges: prevCutEdges, edgeEps: eps);
            if (!IsValidConstrainedMesh(piece.SourceTriangulation))
                allValid = false;
            flippedTotal += piece.CountFlippedTriangles();
            areaAfter += Math.Abs(piece.SignedArea());
            restAreaAfter += Math.Abs(piece.RestSignedArea());
            outPieces.Add(piece);
        }

        double areaRemoved = 0.0;
        for (int i = 0; i < inter.Polygons.Count; i++) areaRemoved += Math.Abs(inter.Polygons[i].Area);

        double denom = Math.Max(1e-12 * worldScale * worldScale, areaBefore);
        double relErr = Math.Abs(areaBefore - (areaAfter + areaRemoved)) / denom;
        bool restMonotone = sampleMeta.WorldSpaceUv || restAreaAfter <= restAreaBefore * (1.0 + 1e-6);
        bool uvCont = sampleMeta.WorldSpaceUv || VerifyUvContinuity(outPieces, 1e-6 * worldScale);
        bool ok = relErr <= 1e-8 && flippedTotal == 0 && allValid && restMonotone && uvCont;
        string? failure = ok ? null : $"Cut oracle fail: relErr={relErr:E2}, flipped={flippedTotal}, valid={allValid}, restMono={restMonotone}, uvCont={uvCont}";

        return new PolyCutResult(outPieces, areaRemoved,
            new CutOracleResult(ok, areaBefore, areaAfter, areaRemoved, relErr, flippedTotal, allValid, restMonotone, uvCont, failure));
    }

    /// <summary>
    /// Shatters a rectangular glass pane into watertight CDT shards using <see cref="ConstrainedDelaunayMesh2"/>.
    /// </summary>
    public static (List<PolyMesh2d> Shards, double AreaBefore, double RelErr, bool Valid, int Flipped) ShatterPane(
        double minX, double minY, double maxX, double maxY, Vector2d impact, double tileSize, double worldScale, int nextIdSeed = 500)
    {
        double w = maxX - minX, h = maxY - minY;
        double expected = w * h;
        double ix = Math.Clamp(impact.x, minX + w * 0.25, maxX - w * 0.25);
        double iy = Math.Clamp(impact.y, minY + h * 0.25, maxY - h * 0.25);

        var input = new ConstrainedMesh2Input();
        input.Points.Add(new Vector2d(minX, minY));
        input.Points.Add(new Vector2d(maxX, minY));
        input.Points.Add(new Vector2d(maxX, maxY));
        input.Points.Add(new Vector2d(minX, maxY));
        input.Rings.Add(new Mesh2Ring(new[] { 0, 1, 2, 3 }, hole: false));

        var added = new List<Vector2d>();
        double minDistSq = Math.Pow(Math.Min(w, h) * 0.11, 2);
        void TryAdd(double px, double py)
        {
            if (px <= minX + w * 0.08 || px >= maxX - w * 0.08 || py <= minY + h * 0.08 || py >= maxY - h * 0.08) return;
            foreach (var p in added) if ((p.x - px) * (p.x - px) + (p.y - py) * (p.y - py) < minDistSq) return;
            added.Add(new Vector2d(px, py));
            input.Points.Add(new Vector2d(px, py));
        }

        TryAdd(ix, iy);
        for (int i = 0; i < 6; i++)
        {
            double a = (Math.PI * 2.0 * i) / 6.0;
            TryAdd(ix + Math.Cos(a) * w * 0.24, iy + Math.Sin(a) * h * 0.24);
        }
        TryAdd(minX + w * 0.2, minY + h * 0.2); TryAdd(maxX - w * 0.2, minY + h * 0.2);
        TryAdd(maxX - w * 0.2, maxY - h * 0.2); TryAdd(minX + w * 0.2, maxY - h * 0.2);

        var cdt = new ConstrainedDelaunayMesh2 { ResolveCrossings = true };
        var res = cdt.Compute(input);
        if (res.Status == Triangulation2Status.Failed || res.Mesh == null)
            return (new List<PolyMesh2d>(), expected, 1.0, false, 0);

        var mesh = res.Mesh;
        bool valid = IsValidConstrainedMesh(mesh);
        var shards = new List<PolyMesh2d>(mesh.TriangleCount);
        double total = 0.0;
        int flipped = 0;
        for (int t = 0; t < mesh.TriangleCount; t++)
        {
            var tri = mesh.Triangles[t];
            var p0 = mesh.Vertices[tri.a]; var p1 = mesh.Vertices[tri.b]; var p2 = mesh.Vertices[tri.c];
            double area = PolyMesh2d.TriSignedArea(p0, p1, p2);
            if (area <= 0) flipped++;
            total += Math.Abs(area);
            var verts = new[] { p0, p1, p2 };
            var uvs = new[] { p0 / tileSize, p1 / tileSize, p2 / tileSize };
            var bEdges = new[]
            {
                new BoundaryEdge2d(0, 1, true),
                new BoundaryEdge2d(1, 2, true),
                new BoundaryEdge2d(2, 0, true)
            };
            shards.Add(new PolyMesh2d
            {
                Id = nextIdSeed + t, Material = PolyMaterial.Glass, WorldSpaceUv = true, TileSize = tileSize,
                HasRimGlow = true, RestPositions = (Vector2d[])verts.Clone(), Positions = verts, RestUvs = uvs,
                Triangles = new[] { new Index3i(0, 1, 2) }, BoundaryEdges = bEdges
            });
        }
        double relErr = Math.Abs(expected - total) / Math.Max(1e-12 * worldScale * worldScale, expected);
        return (shards, expected, relErr, valid, flipped);
    }

    public static bool IsValidConstrainedMesh(ConstrainedMesh2? cm)
    {
        if (cm == null || cm.TriangleCount == 0) return false;
        for (int i = 0; i < cm.Vertices.Count; i++)
            if (!double.IsFinite(cm.Vertices[i].x) || !double.IsFinite(cm.Vertices[i].y)) return false;
        var edgeCounts = new Dictionary<(int, int), int>();
        for (int t = 0; t < cm.TriangleCount; t++)
        {
            var tri = cm.Triangles[t];
            if (PolyMesh2d.TriSignedArea(cm.Vertices[tri.a], cm.Vertices[tri.b], cm.Vertices[tri.c]) <= 0.0) return false;
            void Inc(int u, int v)
            {
                var k = u < v ? (u, v) : (v, u);
                edgeCounts[k] = edgeCounts.TryGetValue(k, out int c) ? c + 1 : 1;
            }
            Inc(tri.a, tri.b); Inc(tri.b, tri.c); Inc(tri.c, tri.a);
        }
        foreach (int c in edgeCounts.Values) if (c > 2) return false;
        return true;
    }

    public static PolyMesh2d TriangulateGeneralPolygon(
        int id, PolyMaterial mat, GeneralPolygon2d gp, bool worldSpaceUv, double tileSize,
        bool destructible, bool hasRimGlow, PolyMesh2d? prevMesh,
        IReadOnlyList<(Vector2d A, Vector2d B)>? cutterEdges,
        IReadOnlyList<(Vector2d A, Vector2d B)>? prevCutEdges,
        double edgeEps = 1e-4)
    {
        var input = new ConstrainedMesh2Input();
        void AddRing(Polygon2d poly, bool hole)
        {
            var ids = new List<int>(poly.VertexCount);
            for (int i = 0; i < poly.VertexCount; i++)
            {
                ids.Add(input.Points.Count);
                input.Points.Add(poly[i]);
            }
            input.Rings.Add(new Mesh2Ring(ids.ToArray(), hole));
        }
        AddRing(gp.Outer, hole: false);
        foreach (var h in gp.Holes) AddRing(h, hole: true);

        var cdt = new ConstrainedDelaunayMesh2 { ResolveCrossings = true };
        var res = cdt.Compute(input);
        if (res.Status == Triangulation2Status.Failed || res.Mesh == null)
            throw new InvalidOperationException($"CDT failed for poly {id}: {res.FailureKind}");

        var cm = res.Mesh;
        var pos = new Vector2d[cm.Vertices.Count];
        var rest = new Vector2d[cm.Vertices.Count];
        var uvs = new Vector2d[cm.Vertices.Count];
        for (int i = 0; i < pos.Length; i++)
        {
            pos[i] = cm.Vertices[i];
            if (worldSpaceUv)
            {
                rest[i] = pos[i];
                uvs[i] = pos[i] / tileSize;
            }
            else if (prevMesh != null && TryInterpolateRestAndUv(prevMesh, pos[i], out Vector2d rp, out Vector2d ruv))
            {
                rest[i] = rp;
                uvs[i] = ruv;
            }
            else
            {
                rest[i] = pos[i];
                uvs[i] = Vector2d.Zero;
            }
        }

        var tris = cm.Triangles.ToArray();
        var bEdges = ExtractBoundaryEdges(tris, cutterEdges, prevCutEdges, pos, edgeEps);
        return new PolyMesh2d
        {
            Id = id, Material = mat, WorldSpaceUv = worldSpaceUv, TileSize = tileSize,
            IsDestructible = destructible, HasRimGlow = hasRimGlow,
            RestPositions = rest, Positions = pos, RestUvs = uvs,
            Triangles = tris, BoundaryEdges = bEdges, SourceTriangulation = cm
        };
    }

    /// <summary>
    /// Section 4.3: Locates <paramref name="worldPt"/> inside the old triangulation via
    /// <see cref="TriangulationMesh2.TryLocate"/> and interpolates RestPosition and UV barycentrically.
    /// </summary>
    public static bool TryInterpolateRestAndUv(PolyMesh2d prevMesh, Vector2d worldPt, out Vector2d restPos, out Vector2d uv)
    {
        restPos = worldPt;
        uv = Vector2d.Zero;

        int triIdx = -1;
        if (prevMesh.SourceTriangulation != null && prevMesh.SourceTriangulation.TryLocate(worldPt, out int found))
            triIdx = found;

        if (triIdx >= 0 && triIdx < prevMesh.Triangles.Length)
        {
            if (ComputeBary(prevMesh, triIdx, worldPt, out double b0, out double b1, out double b2))
            {
                var t = prevMesh.Triangles[triIdx];
                restPos = prevMesh.RestPositions[t.a] * b0 + prevMesh.RestPositions[t.b] * b1 + prevMesh.RestPositions[t.c] * b2;
                uv = prevMesh.RestUvs[t.a] * b0 + prevMesh.RestUvs[t.b] * b1 + prevMesh.RestUvs[t.c] * b2;
                return true;
            }
        }

        // Fallback linear scan for deformed meshes where SourceTriangulation holds rest coordinates
        double bestDist = double.PositiveInfinity;
        int bestTri = -1;
        double bb0 = 1, bb1 = 0, bb2 = 0;
        for (int i = 0; i < prevMesh.Triangles.Length; i++)
        {
            if (!ComputeBary(prevMesh, i, worldPt, out double b0, out double b1, out double b2)) continue;
            double neg = Math.Max(0, -b0) + Math.Max(0, -b1) + Math.Max(0, -b2);
            if (neg < bestDist) { bestDist = neg; bestTri = i; bb0 = b0; bb1 = b1; bb2 = b2; if (neg <= 1e-9) break; }
        }
        if (bestTri >= 0)
        {
            var t = prevMesh.Triangles[bestTri];
            restPos = prevMesh.RestPositions[t.a] * bb0 + prevMesh.RestPositions[t.b] * bb1 + prevMesh.RestPositions[t.c] * bb2;
            uv = prevMesh.RestUvs[t.a] * bb0 + prevMesh.RestUvs[t.b] * bb1 + prevMesh.RestUvs[t.c] * bb2;
            return true;
        }
        return false;
    }

    private static bool ComputeBary(PolyMesh2d m, int triIdx, Vector2d p, out double u, out double v, out double w)
    {
        var t = m.Triangles[triIdx];
        var a = m.Positions[t.a]; var b = m.Positions[t.b]; var c = m.Positions[t.c];
        double denom = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
        if (Math.Abs(denom) < 1e-18) { u = v = w = 0; return false; }
        u = ((b.y - c.y) * (p.x - c.x) + (c.x - b.x) * (p.y - c.y)) / denom;
        v = ((c.y - a.y) * (p.x - c.x) + (a.x - c.x) * (p.y - c.y)) / denom;
        w = 1.0 - u - v;
        return true;
    }

    private static bool VerifyUvContinuity(List<PolyMesh2d> pieces, double tol)
    {
        double tolSq = tol * tol;
        for (int i = 0; i < pieces.Count; i++)
        {
            for (int j = i + 1; j < pieces.Count; j++)
            {
                var a = pieces[i]; var b = pieces[j];
                foreach (var ea in a.BoundaryEdges)
                {
                    var pa = a.Positions[ea.A];
                    foreach (var eb in b.BoundaryEdges)
                    {
                        var pb = b.Positions[eb.A];
                        if ((pa - pb).LengthSquared <= tolSq && (a.RestUvs[ea.A] - b.RestUvs[eb.A]).LengthSquared > 1e-6)
                            return false;
                    }
                }
            }
        }
        return true;
    }

    public static BoundaryEdge2d[] ExtractBoundaryEdges(
        Index3i[] tris,
        IReadOnlyList<(Vector2d A, Vector2d B)>? cutterEdges,
        IReadOnlyList<(Vector2d A, Vector2d B)>? prevCutEdges,
        Vector2d[] pos,
        double eps)
    {
        var counts = new Dictionary<(int, int), (int A, int B, int C)>();
        void Inc(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            if (counts.TryGetValue(key, out var v)) counts[key] = (v.A, v.B, v.C + 1);
            else counts[key] = (a, b, 1);
        }
        for (int i = 0; i < tris.Length; i++)
        {
            var t = tris[i];
            Inc(t.a, t.b); Inc(t.b, t.c); Inc(t.c, t.a);
        }
        var outEdges = new List<BoundaryEdge2d>();
        foreach (var kv in counts.Values)
        {
            if (kv.C != 1) continue;
            var mid = (pos[kv.A] + pos[kv.B]) * 0.5;
            bool isCut = NearAnySegment(mid, cutterEdges, eps) || NearAnySegment(mid, prevCutEdges, eps);
            outEdges.Add(new BoundaryEdge2d(kv.A, kv.B, isCut));
        }
        return outEdges.ToArray();
    }

    private static bool NearAnySegment(Vector2d pt, IReadOnlyList<(Vector2d A, Vector2d B)>? segs, double eps)
    {
        if (segs == null || segs.Count == 0) return false;
        double epsSq = eps * eps;
        for (int i = 0; i < segs.Count; i++)
        {
            var s = new Segment2d(segs[i].A, segs[i].B);
            if (s.DistanceSquared(pt) <= epsSq) return true;
        }
        return false;
    }

    private static List<(Vector2d A, Vector2d B)> ExtractPolygonSegments(Polygon2d poly)
    {
        var list = new List<(Vector2d, Vector2d)>(poly.VertexCount);
        for (int i = 0; i < poly.VertexCount; i++)
            list.Add((poly[i], poly[(i + 1) % poly.VertexCount]));
        return list;
    }

    private static List<GeneralPolygon2d> ExtractGeneralPolygons(PolyMesh2d m)
    {
        // Reconstruct outer CCW boundary & optional holes from BoundaryEdges (each piece is a single cut polygon).
        var adj = new Dictionary<int, int>();
        foreach (var e in m.BoundaryEdges) adj[e.A] = e.B;
        var visited = new HashSet<int>();
        var outers = new List<Polygon2d>();
        var holes = new List<Polygon2d>();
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
            if (p.SignedArea >= 0) outers.Add(p); else holes.Add(p);
        }
        var result = new List<GeneralPolygon2d>();
        foreach (var o in outers)
        {
            var gp = new GeneralPolygon2d(o);
            foreach (var h in holes)
                if (o.Contains(h[0])) gp.AddHole(h);
            result.Add(gp);
        }
        return result;
    }

    private static ClipperFrame BuildSharedFrame(IReadOnlyList<GeneralPolygon2d> a, IReadOnlyList<GeneralPolygon2d> b)
    {
        var box = AxisAlignedBox2d.Empty;
        foreach (var gp in a) { var pb = gp.Outer.Bounds; box.Contain(pb.Min); box.Contain(pb.Max); }
        foreach (var gp in b) { var pb = gp.Outer.Bounds; box.Contain(pb.Min); box.Contain(pb.Max); }
        ClipperFrame.ForBounds(box, margin: 0.0, precisionBits: PrecisionBits, out ClipperFrame frame);
        return frame;
    }
}
