using System.Diagnostics;
using g3;
using gs;

namespace LanternLane.Vigil.Core.Siege;

public sealed class WallBlock
{
    public const int GroupOldStone = 0;
    public const int GroupFreshBreak = 1;

    public int Id { get; init; }
    public required DMesh3 Mesh { get; set; }
    public AxisAlignedBox3d Bounds { get; set; }
    public double Volume { get; set; }
    public bool IsTower { get; init; }
    public int Course { get; init; }
    public int Tier { get; init; } = 1;
}

public sealed record RubblePiece(
    DMesh3 Mesh,
    Vector3d Centroid,
    Vector3d[] HullVertices,
    double Volume,
    bool IsCollapse);

public sealed record WallImpactResult(
    Vector3d HitPoint,
    List<int> RemovedBlockIds,
    List<WallBlock> AddedOrUpdatedBlocks,
    List<RubblePiece> Rubble,
    double BreachedVolume,
    int CollapsedCount,
    double ElapsedMs);

/// <summary>
/// Modular 3-tier citadel fortress walls made of separate closed manifold DMesh3 stone blocks:
///   Tier 1 (Wall Maria, outer y=+16.0, z=2.60)
///   Tier 2 (Wall Rose, mid   y=-3.0,  z=8.40)
///   Tier 3 (Wall Sina, inner y=-25.0, z=15.00)
/// Uses geometry3Sharp ExactMeshBoolean, Reducer, MeshConnectedComponents, and Voronoi ConvexHull3 rubble.
/// </summary>
public sealed class SiegeWall
{
    private readonly List<WallBlock> blocks = new();
    private int nextId = 1;
    private readonly object sync = new();

    public IReadOnlyList<WallBlock> Blocks
    {
        get { lock (sync) return blocks.ToList(); }
    }

    public SiegeWall(double baseZ = SiegeTerrain.Tier1Z)
    {
        BuildTierWall(tier: 1, wallY: SiegeTerrain.WallOuterY, baseZ: baseZ, spanHalf: 22.0, bays: 6, thick: 2.1, courseH: 2.40, towerX: 24.2);
        BuildTierWall(tier: 2, wallY: SiegeTerrain.WallMidY,   baseZ: SiegeTerrain.Tier2Z, spanHalf: 18.0, bays: 5, thick: 2.1, courseH: 2.50, towerX: 20.2);
        BuildTierWall(tier: 3, wallY: SiegeTerrain.WallInnerY, baseZ: SiegeTerrain.Tier3Z, spanHalf: 14.0, bays: 4, thick: 2.2, courseH: 2.50, towerX: 16.0);
    }

    private void BuildTierWall(int tier, double wallY, double baseZ, double spanHalf, int bays, double thick, double courseH, double towerX)
    {
        const double gap = 0.04;
        double spanMin = -spanHalf, spanMax = spanHalf;
        double bayW = (spanMax - spanMin) / bays;

        for (int course = 0; course < 3; course++)
        {
            double z0 = baseZ + course * (courseH + gap);
            double z1 = z0 + courseH;
            double offset = (course % 2 == 1) ? 0.5 * bayW : 0.0;

            if (course % 2 == 0)
            {
                for (int b = 0; b < bays; b++)
                {
                    double x0 = spanMin + b * bayW + gap * 0.5;
                    double x1 = spanMin + (b + 1) * bayW - gap * 0.5;
                    AddInternal(CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(x0, wallY - thick * 0.5, z0), new Vector3d(x1, wallY + thick * 0.5, z1))), false, course, tier);
                }
            }
            else
            {
                AddInternal(CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(spanMin + gap * 0.5, wallY - thick * 0.5, z0), new Vector3d(spanMin + offset - gap * 0.5, wallY + thick * 0.5, z1))), false, course, tier);
                for (int b = 0; b < bays - 1; b++)
                {
                    double x0 = spanMin + offset + b * bayW + gap * 0.5;
                    double x1 = x0 + bayW - gap;
                    AddInternal(CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(x0, wallY - thick * 0.5, z0), new Vector3d(x1, wallY + thick * 0.5, z1))), false, course, tier);
                }
                AddInternal(CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(spanMax - offset + gap * 0.5, wallY - thick * 0.5, z0), new Vector3d(spanMax - gap * 0.5, wallY + thick * 0.5, z1))), false, course, tier);
            }
        }

        // Twin flanking towers (2 tall courses each)
        foreach (double tx in new[] { -towerX, towerX })
        {
            const double halfT = 2.15;
            double totalH = 3 * courseH + 2 * gap + 1.25;
            double tCourseH = (totalH - gap) * 0.5;
            for (int course = 0; course < 2; course++)
            {
                double z0 = baseZ + course * (tCourseH + gap);
                double z1 = z0 + tCourseH;
                double expand = course == 1 ? 0.18 : 0.0;
                var box = new AxisAlignedBox3d(
                    new Vector3d(tx - halfT - expand, wallY - halfT - expand, z0),
                    new Vector3d(tx + halfT + expand, wallY + halfT + expand, z1));
                AddInternal(CreateBeveledBox(box), true, course == 1 ? 2 : 0, tier);
            }
        }
    }

    private WallBlock AddInternal(DMesh3 mesh, bool isTower, int course, int tier)
    {
        var block = MakeBlock(nextId++, mesh, isTower, course, tier);
        blocks.Add(block);
        return block;
    }

    private static WallBlock MakeBlock(int id, DMesh3 mesh, bool isTower, int course, int tier)
    {
        if (!mesh.HasTriangleGroups) mesh.EnableTriangleGroups(WallBlock.GroupOldStone);
        mesh.CompactInPlace();
        var vol = Math.Max(0.0, MeshMeasurements.VolumeArea(mesh, mesh.TriangleIndices(), mesh.GetVertex).x);
        return new WallBlock
        {
            Id = id,
            Mesh = mesh,
            Bounds = mesh.CachedBounds,
            Volume = vol,
            IsTower = isTower,
            Course = course,
            Tier = tier
        };
    }

    public WallBlock AddBlock(Vector3d center, SiegeTerrain terrain)
    {
        const double hx = 2.10, hy = 1.15, hz = 1.20;
        double ground = terrain.SampleHeight(center.x, center.y);
        double minZ = Math.Max(ground - 0.20, center.z - hz);
        var box = new AxisAlignedBox3d(
            new Vector3d(center.x - hx, center.y - hy, minZ),
            new Vector3d(center.x + hx, center.y + hy, minZ + hz * 2.0));
        var mesh = CreateBeveledBox(box);
        WallBlock block;
        int tier = center.y > 6.0 ? 1 : center.y > -14.0 ? 2 : 3;
        lock (sync)
        {
            block = AddInternal(mesh, false, 0, tier);
        }
        terrain.AddRubbleMound(new Vector2d(center.x, center.y), 2.25, Math.Min(block.Volume * 0.55, 4.2));
        return block;
    }

    /// <summary>Raycasts a ray (origin, dir) against all wall block AABBs; returns closest hit or null.</summary>
    public (Vector3d Point, int BlockId)? Raycast(Vector3d origin, Vector3d dir, double maxDist = 120.0)
    {
        if (dir.LengthSquared < 1e-12) return null;
        var ray = new Ray3d(origin, dir.Normalized);
        double bestT = maxDist;
        int bestId = -1;
        lock (sync)
        {
            foreach (var b in blocks)
            {
                var box = b.Bounds;
                if (IntrRay3AxisAlignedBox3.Intersects(ref ray, ref box, double.MaxValue))
                {
                    var intr = new IntrRay3AxisAlignedBox3(ray, box);
                    if (intr.Find() && intr.RayParam0 >= 0 && intr.RayParam0 < bestT)
                    {
                        bestT = intr.RayParam0;
                        bestId = b.Id;
                    }
                }
            }
        }
        return bestId >= 0 ? (ray.PointAt(bestT), bestId) : null;
    }

    /// <summary>
    /// Computes an exact boolean wall breach + Voronoi convex rubble shatter + structural collapse BFS.
    /// Thread-safe: takes a snapshot under lock, runs ExactMeshBoolean off-thread, then commits via CommitImpact.
    /// </summary>
    public WallImpactResult ComputeImpact(Vector3d hitPoint, double radius, int seed, SiegeTerrain terrain)
    {
        var clock = Stopwatch.StartNew();
        var crater = CreateCraterSolid(hitPoint, radius, seed);
        var craterBounds = crater.CachedBounds;
        craterBounds.Expand(0.06);

        List<WallBlock> snapshot;
        int localNextId;
        lock (sync)
        {
            snapshot = blocks.Select(b => new WallBlock
            {
                Id = b.Id,
                Mesh = new DMesh3(b.Mesh),
                Bounds = b.Bounds,
                Volume = b.Volume,
                IsTower = b.IsTower,
                Course = b.Course,
                Tier = b.Tier
            }).ToList();
            localNextId = nextId;
        }

        var removedIds = new List<int>();
        var addedBlocks = new List<WallBlock>();
        var survivors = new List<WallBlock>();
        var rubble = new List<RubblePiece>();
        double breachedVol = 0.0;

        foreach (var block in snapshot)
        {
            if (!block.Bounds.Intersects(craterBounds))
            {
                survivors.Add(block);
                continue;
            }

            // 1. Exact Difference: block - crater, tracking provenance to tag fresh broken faces as Group 1
            var diffOp = new ExactMeshBoolean(block.Mesh, crater, ExactMeshBoolean.Operations.Difference)
            {
                TrackFaceProvenance = true
            };
            if (!diffOp.Compute() || diffOp.Status != ExactMeshBoolean.BooleanStatus.Success)
            {
                survivors.Add(block);
                continue;
            }

            var diffMesh = diffOp.Result;
            var prov = diffOp.ResultProvenance;
            diffMesh.EnableTriangleGroups(WallBlock.GroupOldStone);
            foreach (int t in diffMesh.TriangleIndices())
            {
                if (prov != null && t < prov.Length && prov[t].IsValid && prov[t].MeshIndex == 0)
                {
                    int srcGroup = block.Mesh.HasTriangleGroups && block.Mesh.IsTriangle(prov[t].SourceTriangle)
                        ? block.Mesh.GetTriangleGroup(prov[t].SourceTriangle)
                        : WallBlock.GroupOldStone;
                    diffMesh.SetTriangleGroup(t, srcGroup);
                }
                else
                {
                    diffMesh.SetTriangleGroup(t, WallBlock.GroupFreshBreak);
                }
            }

            // 2. Exact Intersection: blasted-out stone chunk
            var interOp = new ExactMeshBoolean(block.Mesh, crater, ExactMeshBoolean.Operations.Intersection)
            {
                TrackFaceProvenance = true
            };
            DMesh3? cutChunk = null;
            if (interOp.Compute() && interOp.Status == ExactMeshBoolean.BooleanStatus.Success && interOp.Result.TriangleCount > 0)
            {
                cutChunk = interOp.Result;
                TagFreshGroups(cutChunk, interOp.ResultProvenance, block.Mesh);
            }

            double afterVol = diffMesh.TriangleCount > 0
                ? Math.Max(0.0, MeshMeasurements.VolumeArea(diffMesh, diffMesh.TriangleIndices(), diffMesh.GetVertex).x)
                : 0.0;
            double delta = block.Volume - afterVol;
            if (delta < 0.01 && cutChunk == null)
            {
                survivors.Add(block);
                continue;
            }

            removedIds.Add(block.Id);
            breachedVol += Math.Max(0.0, delta);

            // 3. Optional Reducer pass if triangle count grew heavy (only accept if mesh remains closed!)
            if (diffMesh.TriangleCount > 700)
            {
                var reduced = TryReducePreservingGroups(diffMesh, 480);
                if (reduced != null) diffMesh = reduced;
            }

            // 4. Split remaining solid into connected components
            if (diffMesh.TriangleCount > 0)
            {
                var parts = SplitComponents(diffMesh);
                foreach (var part in parts)
                {
                    double partVol = Math.Max(0.0, MeshMeasurements.VolumeArea(part, part.TriangleIndices(), part.GetVertex).x);
                    if (partVol < 0.08)
                    {
                        var piece = BuildRubblePiece(part, false);
                        if (piece != null) rubble.Add(piece);
                        continue;
                    }
                    var newBlock = MakeBlock(localNextId++, part, block.IsTower, block.Course, block.Tier);
                    addedBlocks.Add(newBlock);
                    survivors.Add(newBlock);
                }
            }

            // 5. Shatter blasted-out stone chunk into Voronoi convex pieces
            if (cutChunk != null)
            {
                var shards = ShatterVoronoi(cutChunk, seed + block.Id * 31, maxCells: 5, isCollapse: false);
                rubble.AddRange(shards);
            }
        }

        // 6. Structural support BFS: only evaluate blocks in tiers actually struck by this crater,
        //    and ground-check using the footprint corners + center so cliff-anchored towers stay solid.
        int collapsedCount = 0;
        if (removedIds.Count > 0)
        {
            var affectedTiers = new HashSet<int>();
            foreach (var b in snapshot)
                if (removedIds.Contains(b.Id))
                    affectedTiers.Add(b.Tier);

            var supported = new HashSet<int>();
            var queue = new Queue<WallBlock>();

            foreach (var b in survivors)
            {
                if (!affectedTiers.Contains(b.Tier))
                {
                    supported.Add(b.Id);
                    continue;
                }
                double maxG = terrain.SampleHeight(b.Bounds.Center.x, b.Bounds.Center.y);
                maxG = Math.Max(maxG, terrain.SampleHeight(b.Bounds.Min.x, b.Bounds.Min.y));
                maxG = Math.Max(maxG, terrain.SampleHeight(b.Bounds.Max.x, b.Bounds.Min.y));
                maxG = Math.Max(maxG, terrain.SampleHeight(b.Bounds.Min.x, b.Bounds.Max.y));
                maxG = Math.Max(maxG, terrain.SampleHeight(b.Bounds.Max.x, b.Bounds.Max.y));
                if (b.Bounds.Min.z <= maxG + 0.55 || (b.IsTower && b.Course == 0))
                {
                    supported.Add(b.Id);
                    queue.Enqueue(b);
                }
            }

            while (queue.Count > 0)
            {
                var a = queue.Dequeue();
                foreach (var b in survivors)
                {
                    if (supported.Contains(b.Id)) continue;
                    double footB = Math.Max(0.1, b.Bounds.Width * b.Bounds.Depth);
                    double totalOverlap = 0.0;
                    foreach (var s in survivors)
                    {
                        if (!supported.Contains(s.Id)) continue;
                        bool verticalTouch = b.Bounds.Min.z <= s.Bounds.Max.z + 0.18
                                          && b.Bounds.Min.z >= s.Bounds.Min.z + 0.25;
                        if (!verticalTouch) continue;
                        double ox = Math.Min(s.Bounds.Max.x, b.Bounds.Max.x) - Math.Max(s.Bounds.Min.x, b.Bounds.Min.x);
                        double oy = Math.Min(s.Bounds.Max.y, b.Bounds.Max.y) - Math.Max(s.Bounds.Min.y, b.Bounds.Min.y);
                        if (ox > 0 && oy > 0) totalOverlap += ox * oy;
                    }
                    if (totalOverlap >= footB * 0.45)
                    {
                        supported.Add(b.Id);
                        queue.Enqueue(b);
                    }
                }
            }

            var collapsed = survivors.Where(b => !supported.Contains(b.Id)).ToList();
            foreach (var c in collapsed)
            {
                collapsedCount++;
                breachedVol += c.Volume;
                if (!removedIds.Contains(c.Id)) removedIds.Add(c.Id);
                addedBlocks.RemoveAll(ab => ab.Id == c.Id);

                int cellCount = c.Volume < 1.2 ? 1 : c.Volume < 3.5 ? 2 : 3;
                if (cellCount == 1)
                {
                    var p = BuildRubblePiece(c.Mesh, true);
                    if (p != null) rubble.Add(p);
                }
                else
                {
                    rubble.AddRange(ShatterVoronoi(c.Mesh, seed * 17 + c.Id, maxCells: cellCount, isCollapse: true));
                }
            }
        }

        return new WallImpactResult(hitPoint, removedIds, addedBlocks, rubble, breachedVol, collapsedCount, clock.Elapsed.TotalMilliseconds);
    }

    public void CommitImpact(WallImpactResult result)
    {
        lock (sync)
        {
            var removedSet = new HashSet<int>(result.RemovedBlockIds);
            blocks.RemoveAll(b => removedSet.Contains(b.Id));
            foreach (var nb in result.AddedOrUpdatedBlocks)
            {
                blocks.Add(nb);
                if (nb.Id >= nextId) nextId = nb.Id + 1;
            }
        }
    }

    public WallImpactResult ApplyImpact(Vector3d hitPoint, double radius, int seed, SiegeTerrain terrain)
    {
        var result = ComputeImpact(hitPoint, radius, seed, terrain);
        CommitImpact(result);
        return result;
    }

    private static void TagFreshGroups(DMesh3 mesh, TriangleProvenance[]? prov, DMesh3 srcBlock)
    {
        mesh.EnableTriangleGroups(WallBlock.GroupFreshBreak);
        foreach (int t in mesh.TriangleIndices())
        {
            if (prov != null && t < prov.Length && prov[t].IsValid && prov[t].MeshIndex == 0)
            {
                int g = srcBlock.HasTriangleGroups && srcBlock.IsTriangle(prov[t].SourceTriangle)
                    ? srcBlock.GetTriangleGroup(prov[t].SourceTriangle)
                    : WallBlock.GroupOldStone;
                mesh.SetTriangleGroup(t, g);
            }
            else
            {
                mesh.SetTriangleGroup(t, WallBlock.GroupFreshBreak);
            }
        }
    }

    private static DMesh3? TryReducePreservingGroups(DMesh3 source, int targetTris)
    {
        try
        {
            var copy = new DMesh3(source);
            var reducer = new Reducer(copy);
            reducer.ReduceToTriangleCount(targetTris);
            copy.CompactInPlace();
            if (!copy.IsClosed() || copy.TriangleCount == 0) return null;

            // Transfer triangle groups from original via nearest triangle centroid
            var tree = new DMeshAABBTree3(source, autoBuild: true);
            copy.EnableTriangleGroups(WallBlock.GroupOldStone);
            foreach (int t in copy.TriangleIndices())
            {
                var c = copy.GetTriCentroid(t);
                int nearT = tree.FindNearestTriangle(c, out _);
                if (nearT >= 0 && source.HasTriangleGroups)
                    copy.SetTriangleGroup(t, source.GetTriangleGroup(nearT));
            }
            return copy;
        }
        catch
        {
            return null;
        }
    }

    private static List<DMesh3> SplitComponents(DMesh3 mesh)
    {
        var cc = new MeshConnectedComponents(mesh);
        cc.FindConnectedT();
        if (cc.Count <= 1) return new List<DMesh3> { mesh };

        var list = new List<DMesh3>(cc.Count);
        for (int i = 0; i < cc.Count; i++)
        {
            var sub = new DMesh3();
            sub.EnableTriangleGroups(WallBlock.GroupOldStone);
            var map = new Dictionary<int, int>();
            foreach (int t in cc.Components[i].Indices)
            {
                var tri = mesh.GetTriangle(t);
                int nv0 = GetOrAdd(tri.a), nv1 = GetOrAdd(tri.b), nv2 = GetOrAdd(tri.c);
                int nt = sub.AppendTriangle(nv0, nv1, nv2, mesh.HasTriangleGroups ? mesh.GetTriangleGroup(t) : WallBlock.GroupOldStone);
                int GetOrAdd(int v)
                {
                    if (map.TryGetValue(v, out int existing)) return existing;
                    int nv = sub.AppendVertex(mesh.GetVertex(v));
                    map[v] = nv;
                    return nv;
                }
            }
            if (sub.TriangleCount > 0)
            {
                sub.CompactInPlace();
                list.Add(sub);
            }
        }
        return list;
    }

    private static List<RubblePiece> ShatterVoronoi(DMesh3 chunk, int seed, int maxCells, bool isCollapse)
    {
        var results = new List<RubblePiece>();
        var box = chunk.CachedBounds;
        var diag = box.Diagonal;
        if (diag.x < 0.05 || diag.y < 0.05 || diag.z < 0.05)
        {
            var single = BuildRubblePiece(chunk, isCollapse);
            if (single != null) results.Add(single);
            return results;
        }

        var rng = new Random(seed);
        int count = Math.Clamp(maxCells, 2, 6);
        var sites = Enumerable.Range(0, count)
            .Select(_ => box.Min + new Vector3d(rng.NextDouble(), rng.NextDouble(), rng.NextDouble()) * diag)
            .ToList();
        var expanded = box;
        expanded.Expand(0.06);

        foreach (var cell in VoronoiCells(expanded, sites))
        {
            var op = new ExactMeshBoolean(chunk, cell, ExactMeshBoolean.Operations.Intersection)
            {
                TrackFaceProvenance = true
            };
            if (!op.Compute() || op.Status != ExactMeshBoolean.BooleanStatus.Success || op.Result.TriangleCount == 0)
                continue;
            TagFreshGroups(op.Result, op.ResultProvenance, chunk);
            var piece = BuildRubblePiece(op.Result, isCollapse);
            if (piece != null) results.Add(piece);
        }

        if (results.Count == 0)
        {
            var fallback = BuildRubblePiece(chunk, isCollapse);
            if (fallback != null) results.Add(fallback);
        }
        return results;
    }

    private static RubblePiece? BuildRubblePiece(DMesh3 solid, bool isCollapse)
    {
        solid.CompactInPlace();
        if (solid.TriangleCount < 4) return null;
        double vol = MeshMeasurements.VolumeArea(solid, solid.TriangleIndices(), solid.GetVertex).x;
        if (vol < 0.015 || !double.IsFinite(vol)) return null;

        var verts = solid.Vertices().ToList();
        var centroid = verts.Aggregate(Vector3d.Zero, (a, v) => a + v) / verts.Count;

        // Re-center mesh around its centroid for clean Godot RigidBody3D inertia
        var centered = new DMesh3(solid);
        foreach (int vid in centered.VertexIndices())
            centered.SetVertex(vid, centered.GetVertex(vid) - centroid);

        var hull = new ConvexHull3(centered.Vertices().ToList());
        var hullVerts = hull.Compute() && hull.Result.VertexCount >= 4
            ? hull.Result.Vertices().ToArray()
            : centered.Vertices().ToArray();

        if (hullVerts.Length < 4) return null;
        return new RubblePiece(centered, centroid, hullVerts, vol, isCollapse);
    }

    private static IEnumerable<DMesh3> VoronoiCells(AxisAlignedBox3d box, IReadOnlyList<Vector3d> sites)
    {
        foreach (var s in sites)
        {
            var faces = BoxFaces(box);
            foreach (var other in sites)
            {
                if (other == s) continue;
                var n = (other - s).Normalized;
                faces = ClipPolyhedra(faces, n, n.Dot((other + s) * 0.5));
            }
            var pts = faces.SelectMany(f => f).ToList();
            if (pts.Count < 4) continue;
            var hull = new ConvexHull3(pts);
            if (hull.Compute() && hull.Result.TriangleCount > 0)
                yield return hull.Result;
        }
    }

    private static List<List<Vector3d>> BoxFaces(AxisAlignedBox3d b)
    {
        var c = Enumerable.Range(0, 8).Select(b.Corner).ToArray();
        int[][] sides = { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 1, 2, 6, 5 }, new[] { 2, 3, 7, 6 }, new[] { 3, 0, 4, 7 } };
        return sides.Select(f => f.Select(i => c[i]).ToList()).ToList();
    }

    private static List<List<Vector3d>> ClipPolyhedra(List<List<Vector3d>> faces, Vector3d n, double d)
    {
        var kept = new List<List<Vector3d>>();
        var cap = new List<Vector3d>();
        foreach (var f in faces)
        {
            var g = new List<Vector3d>();
            for (int i = 0; i < f.Count; i++)
            {
                Vector3d a = f[i], b = f[(i + 1) % f.Count];
                double da = n.Dot(a) - d, db = n.Dot(b) - d;
                if (da <= 0) g.Add(a);
                if (da * db >= 0) continue;
                var p = a + (b - a) * (da / (da - db));
                g.Add(p);
                cap.Add(p);
            }
            if (g.Count > 2) kept.Add(g);
        }
        if (cap.Count < 3) return kept;
        var mid = cap.Aggregate(Vector3d.Zero, (x, y) => x + y) / cap.Count;
        Vector3d u = (cap[0] - mid).Normalized, v = n.Cross(u);
        kept.Add(cap.OrderBy(p => Math.Atan2((p - mid).Dot(v), (p - mid).Dot(u))).ToList());
        return kept;
    }

    /// <summary>Closed outward-oriented box solid (Group 0 = old weathered masonry).</summary>
    public static DMesh3 CreateBeveledBox(AxisAlignedBox3d box)
    {
        var gen = new TrivialBox3Generator
        {
            Box = new Box3d(box.Center, box.Extents),
            NoSharedVertices = false
        };
        var mesh = gen.Generate().MakeDMesh();
        mesh.EnableTriangleGroups(WallBlock.GroupOldStone);
        // Ensure outward positive signed volume
        if (MeshMeasurements.VolumeArea(mesh, mesh.TriangleIndices(), mesh.GetVertex).x < 0)
            mesh.ReverseOrientation();
        return mesh;
    }

    /// <summary>Closed outward-oriented rugged crater/boulder solid for exact boolean subtraction.</summary>
    public static DMesh3 CreateCraterSolid(Vector3d center, double radius, int seed)
    {
        const int segs = 16;
        const int rings = 10;
        var mesh = new DMesh3();

        double RadialNoise(Vector3d dir)
        {
            double n = 0.60 * Math.Sin(dir.x * 3.7 + seed * 1.1) * Math.Cos(dir.y * 3.3 - seed * 0.7)
                     + 0.40 * Math.Sin(dir.z * 4.5 + dir.x * 2.1 + seed * 1.9);
            return 1.0 + 0.16 * n;
        }

        var southDir = new Vector3d(0, 0, -1);
        int southPole = mesh.AppendVertex(center + southDir * (radius * RadialNoise(southDir)));

        for (int r = 1; r < rings; r++)
        {
            double phi = -Math.PI * 0.5 + Math.PI * r / rings;
            double cp = Math.Cos(phi), sp = Math.Sin(phi);
            for (int s = 0; s < segs; s++)
            {
                double theta = (s + 0.017) * 2.0 * Math.PI / segs;
                var dir = new Vector3d(cp * Math.Cos(theta), cp * Math.Sin(theta), sp);
                mesh.AppendVertex(center + dir * (radius * RadialNoise(dir)));
            }
        }

        var northDir = new Vector3d(0, 0, 1);
        int northPole = mesh.AppendVertex(center + northDir * (radius * RadialNoise(northDir)));

        // South cap
        for (int s = 0; s < segs; s++)
            mesh.AppendTriangle(southPole, 1 + (s + 1) % segs, 1 + s);

        // Middle bands
        for (int r = 0; r < rings - 2; r++)
        {
            int rowA = 1 + r * segs;
            int rowB = rowA + segs;
            for (int s = 0; s < segs; s++)
            {
                int next = (s + 1) % segs;
                mesh.AppendTriangle(rowA + s, rowA + next, rowB + next);
                mesh.AppendTriangle(rowA + s, rowB + next, rowB + s);
            }
        }

        // North cap
        int topRow = 1 + (rings - 2) * segs;
        for (int s = 0; s < segs; s++)
            mesh.AppendTriangle(northPole, topRow + s, topRow + (s + 1) % segs);

        if (MeshMeasurements.VolumeArea(mesh, mesh.TriangleIndices(), mesh.GetVertex).x < 0)
            mesh.ReverseOrientation();
        return mesh;
    }
}
