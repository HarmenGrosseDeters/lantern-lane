using System.Diagnostics;
using g3;
using gs;

namespace LanternLane.Vigil.Core.Siege;

public sealed record TowerStabilityInfo(
    Vector3d CenterOfMass,
    Vector2d SupportCenter,
    Vector2d TipDirection,
    double MinEdgeMargin,
    double StressFraction,
    double TowerHeight);

public sealed class WallBlock
{
    public const int GroupOldStone = 0;
    public const int GroupFreshBreak = 1;

    public int Id { get; set; }
    public required DMesh3 Mesh { get; set; }
    public AxisAlignedBox3d Bounds { get; set; }
    public double Volume { get; set; }
    public bool IsTower { get; init; }
    public int Course { get; init; }
    public int Tier { get; init; } = 1;
    public FlankDir Flank { get; init; } = FlankDir.North;
    public bool IsBasalt { get; init; }
    public bool IsDamaged { get; set; }
    public TowerStabilityInfo? Stability { get; set; }
    internal DMeshAABBTree3? SpatialTree { get; set; }
}

public sealed record RubblePiece(
    DMesh3 Mesh,
    Vector3d Centroid,
    Vector3d[] HullVertices,
    double Volume,
    bool IsCollapse,
    Vector3d ToppleDir = default,
    bool IsTopple = false,
    double TowerHeight = 0.0);

public sealed record WallImpactResult(
    Vector3d HitPoint,
    List<int> RemovedBlockIds,
    List<WallBlock> AddedOrUpdatedBlocks,
    List<RubblePiece> Rubble,
    double BreachedVolume,
    int CollapsedCount,
    double ElapsedMs,
    int BaseVersion = 0);

/// <summary>
/// 360-degree concentric triple-ring Attack-on-Titan fortress walls made of separate closed manifold DMesh3 blocks:
///   Tier 1 (Wall Maria, outer  R=112 m, z=3.0  m, 16-sided + 8 towers)
///   Tier 2 (Wall Rose,  middle R=66  m, z=11.0 m, 12-sided + 4 towers)
///   Tier 3 (Wall Sina,  inner  R=32  m, z=21.0 m,  8-sided + 4 towers)
/// All 4 cardinal approaches (N/E/S/W) have 2-course breakable walls so blasting lower blocks collapses upper masonry.
/// </summary>
public sealed class SiegeWall
{
    public static double DefaultFractureRoughness = 0.0;

    private readonly List<WallBlock> blocks = new();
    private readonly List<(Vector3d Pos, double Radius)> breachSites = new();
    private int nextId = 1;
    private int version;
    private readonly object sync = new();
    private readonly object impactLock = new();

    public int Version
    {
        get { lock (sync) return version; }
    }

    public IReadOnlyList<WallBlock> Blocks
    {
        get { lock (sync) return blocks.ToList(); }
    }

    public IReadOnlyList<(Vector3d Pos, double Radius)> BreachSites
    {
        get { lock (sync) return breachSites.ToList(); }
    }

    public SiegeWall(double baseZ = SiegeTerrain.Tier1Z)
    {
        BuildRingWall(tier: 1, radius: SiegeTerrain.OuterRadius, baseZ: baseZ, sides: 16, thick: 6.0, totalH: 14.0, towerCount: 8, towerHalf: 4.2, towerExtraH: 4.5);
        BuildRingWall(tier: 2, radius: SiegeTerrain.MidRadius,   baseZ: SiegeTerrain.Tier2Z, sides: 12, thick: 5.6, totalH: 13.5, towerCount: 4, towerHalf: 4.0, towerExtraH: 4.2);
        BuildRingWall(tier: 3, radius: SiegeTerrain.InnerRadius, baseZ: SiegeTerrain.Tier3Z, sides: 8,  thick: 5.2, totalH: 13.0, towerCount: 4, towerHalf: 3.8, towerExtraH: 4.0);
    }

    private void BuildRingWall(int tier, double radius, double baseZ, int sides, double thick, double totalH, int towerCount, double towerHalf, double towerExtraH)
    {
        double angleStep = (Math.PI * 2.0) / sides;
        // Center segments squarely around the 4 cardinal axes (0, 90, 180, 270 deg)
        double segLen = 2.0 * radius * Math.Tan(angleStep * 0.5) * 0.985;
        const double gap = 0.08;

        for (int i = 0; i < sides; i++)
        {
            double ang = i * angleStep;
            var radial = new Vector2d(Math.Cos(ang), Math.Sin(ang));
            var tangent = new Vector2d(-radial.y, radial.x);
            var mid = radial * radius;
            var flank = SiegeTerrain.ClassifyFlank(mid.x, mid.y);

            // Split cardinal gate segments into 2 vertical courses for realistic boolean breach + collapse!
            bool isCardinal = Math.Abs(radial.x) > 0.96 || Math.Abs(radial.y) > 0.96;
            if (isCardinal)
            {
                double h0 = (totalH - gap) * 0.5;
                AddInternal(CreateOrientedBox(mid, tangent, radial, segLen * 0.5, thick * 0.5, baseZ, baseZ + h0), false, 0, tier, flank);
                AddInternal(CreateOrientedBox(mid, tangent, radial, segLen * 0.5, thick * 0.5, baseZ + h0 + gap, baseZ + totalH), false, 2, tier, flank);
            }
            else
            {
                AddInternal(CreateOrientedBox(mid, tangent, radial, segLen * 0.5, thick * 0.5, baseZ, baseZ + totalH), false, 2, tier, flank);
            }
        }

        // Flanking watchtowers evenly offset from the cardinal gate faces
        for (int t = 0; t < towerCount; t++)
        {
            double ang = (t + 0.5) * (Math.PI * 2.0 / towerCount);
            var radial = new Vector2d(Math.Cos(ang), Math.Sin(ang));
            var tangent = new Vector2d(-radial.y, radial.x);
            var pos = radial * (radius + 0.8);
            var flank = SiegeTerrain.ClassifyFlank(pos.x, pos.y);
            AddInternal(CreateOrientedBox(pos, tangent, radial, towerHalf, towerHalf, baseZ - 1.2, baseZ + totalH + towerExtraH), true, 2, tier, flank);
        }
    }

    private WallBlock AddInternal(DMesh3 mesh, bool isTower, int course, int tier, FlankDir flank, bool isBasalt = false)
    {
        var block = MakeBlock(nextId++, mesh, isTower, course, tier, flank, isBasalt);
        blocks.Add(block);
        return block;
    }

    private static WallBlock MakeBlock(int id, DMesh3 mesh, bool isTower, int course, int tier, FlankDir flank, bool isBasalt = false)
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
            Tier = tier,
            Flank = flank,
            IsBasalt = isBasalt
        };
    }

    public WallBlock AddBlock(Vector3d center, SiegeTerrain terrain, bool isBasalt = false)
    {
        const double hx = 5.5, hy = 3.6, hz = 3.8;
        double ground = terrain.SampleHeight(center.x, center.y);
        double minZ = Math.Max(ground - 0.50, center.z - hz);
        double r = Math.Sqrt(center.x * center.x + center.y * center.y);
        var radial = r > 1.0 ? new Vector2d(center.x / r, center.y / r) : new Vector2d(0, 1);
        var tangent = new Vector2d(-radial.y, radial.x);
        var mesh = CreateOrientedBox(center.xy, tangent, radial, hx, hy, minZ, minZ + hz * 2.0);
        int tier = r > 88.0 ? 1 : r > 48.0 ? 2 : 3;
        var flank = SiegeTerrain.ClassifyFlank(center.x, center.y);
        WallBlock block;
        lock (sync)
        {
            block = AddInternal(mesh, false, 0, tier, flank, isBasalt);
            version++;
        }
        terrain.AddRubbleMound(center.xy, 6.5, Math.Min(block.Volume * 0.15, 45.0));
        return block;
    }

    /// <summary>Raycasts a ray (origin, dir) against exact wall block meshes via lazy DMeshAABBTree3; returns closest hit or null.</summary>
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
                if (b.Mesh.TriangleCount == 0) continue;
                var box = b.Bounds;
                if (!IntrRay3AxisAlignedBox3.Intersects(ref ray, ref box, bestT))
                    continue;

                var tree = b.SpatialTree ??= new DMeshAABBTree3(b.Mesh, autoBuild: true);
                int hitTri = tree.FindNearestHitTriangle(ray, bestT);
                if (hitTri == DMesh3.InvalidID)
                    continue;

                Vector3d v0 = Vector3d.Zero, v1 = Vector3d.Zero, v2 = Vector3d.Zero;
                b.Mesh.GetTriVertices(hitTri, ref v0, ref v1, ref v2);
                var triIntr = new IntrRay3Triangle3(ray, new Triangle3d(v0, v1, v2));
                if (triIntr.Find() && triIntr.RayParameter >= 0.0 && triIntr.RayParameter < bestT)
                {
                    bestT = triIntr.RayParameter;
                    bestId = b.Id;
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
        DMesh3? basaltCrater = null;
        AxisAlignedBox3d basaltBounds = default;

        List<WallBlock> snapshot;
        int localNextId;
        int snapVersion;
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
                Tier = b.Tier,
                Flank = b.Flank,
                IsBasalt = b.IsBasalt
            }).ToList();
            localNextId = nextId;
            snapVersion = version;
        }

        var removedIds = new List<int>();
        var addedBlocks = new List<WallBlock>();
        var survivors = new List<WallBlock>();
        var rubble = new List<RubblePiece>();
        double breachedVol = 0.0;

        foreach (var block in snapshot)
        {
            DMesh3 activeCrater = crater;
            AxisAlignedBox3d activeBounds = craterBounds;
            if (block.IsBasalt)
            {
                if (basaltCrater == null)
                {
                    basaltCrater = CreateCraterSolid(hitPoint, radius * 0.60, seed);
                    basaltBounds = basaltCrater.CachedBounds;
                    basaltBounds.Expand(0.06);
                }
                activeCrater = basaltCrater;
                activeBounds = basaltBounds;
            }

            if (!block.Bounds.Intersects(activeBounds))
            {
                survivors.Add(block);
                continue;
            }

            // 1. Exact Difference: block - crater, tracking provenance to tag fresh broken faces as Group 1
            var diffOp = new ExactMeshBoolean(block.Mesh, activeCrater, ExactMeshBoolean.Operations.Difference)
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
            var interOp = new ExactMeshBoolean(block.Mesh, activeCrater, ExactMeshBoolean.Operations.Intersection)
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
                    var newBlock = MakeBlock(localNextId++, part, block.IsTower, block.Course, block.Tier, block.Flank, block.IsBasalt);
                    newBlock.IsDamaged = true;
                    addedBlocks.Add(newBlock);
                    survivors.Add(newBlock);
                }
            }

            // 5. Shatter blasted-out stone chunk into gap-free interlocking SolidFracture pieces
            if (cutChunk != null)
            {
                var shards = ShatterSolidFracture(cutChunk, hitPoint, radius, seed + block.Id * 31, maxCells: 5, isCollapse: false, DefaultFractureRoughness);
                rubble.AddRange(shards);
            }
        }

        // 5b. Towers that topple: check exact volume & CoM against the base support polygon!
        int collapsedCount = 0;
        var toppledTowers = new List<WallBlock>();
        foreach (var b in survivors)
        {
            if (!b.IsTower || !b.IsDamaged) continue;
            bool stable = EvaluateTowerStability(b.Mesh, out var info);
            b.Stability = info;
            if (!stable)
            {
                toppledTowers.Add(b);
                collapsedCount++;
                breachedVol += b.Volume;
                if (!removedIds.Contains(b.Id)) removedIds.Add(b.Id);
                addedBlocks.RemoveAll(ab => ab.Id == b.Id);
                var topplePiece = BuildRubblePiece(
                    b.Mesh,
                    isCollapse: true,
                    toppleDir: new Vector3d(info.TipDirection.x, info.TipDirection.y, 0.0),
                    isTopple: true,
                    towerHeight: info.TowerHeight);
                if (topplePiece != null) rubble.Add(topplePiece);
            }
        }
        if (toppledTowers.Count > 0)
        {
            var toppleIds = new HashSet<int>(toppledTowers.Select(t => t.Id));
            survivors.RemoveAll(b => toppleIds.Contains(b.Id));
        }

        // 6. Structural support BFS: only evaluate blocks in tiers actually struck by this crater,
        //    and ground-check using the footprint corners + center so cliff-anchored towers stay solid.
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
                    rubble.AddRange(ShatterSolidFracture(c.Mesh, c.Bounds.Center, c.Bounds.Diagonal.Length * 0.5, seed * 17 + c.Id, maxCells: cellCount, isCollapse: true, DefaultFractureRoughness));
                }
            }
        }

        return new WallImpactResult(hitPoint, removedIds, addedBlocks, rubble, breachedVol, collapsedCount, clock.Elapsed.TotalMilliseconds, snapVersion);
    }

    public bool TryCommitImpact(WallImpactResult result)
    {
        lock (sync)
        {
            if (result.BaseVersion != version)
                return false;
            var removedSet = new HashSet<int>(result.RemovedBlockIds);
            blocks.RemoveAll(b => removedSet.Contains(b.Id));
            foreach (var nb in result.AddedOrUpdatedBlocks)
            {
                nb.Id = nextId++;
                blocks.Add(nb);
            }
            if ((result.RemovedBlockIds.Count > 0 || result.BreachedVolume > 1.0)
                && !breachSites.Any(s => s.Pos.xy.Distance(result.HitPoint.xy) < 5.0))
            {
                breachSites.Add((result.HitPoint, 6.0));
            }
            version++;
            return true;
        }
    }

    public void CommitImpact(WallImpactResult result)
    {
        if (!TryCommitImpact(result))
            throw new InvalidOperationException("Stale wall impact snapshot.");
    }

    public WallImpactResult ApplyImpact(Vector3d hitPoint, double radius, int seed, SiegeTerrain terrain)
    {
        lock (impactLock)
        {
            var result = ComputeImpact(hitPoint, radius, seed, terrain);
            CommitImpact(result);
            return result;
        }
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

    /// <summary>
    /// Splits a solid into gap-free interlocking pieces using geometry3Sharp's SolidFracture.
    /// </summary>
    public static List<RubblePiece> ShatterSolidFracture(DMesh3 chunk, Vector3d impactPoint, double radius, int seed, int maxCells, bool isCollapse, double roughness = 0.0)
    {
        var results = new List<RubblePiece>();
        var box = chunk.CachedBounds;
        var diag = box.Diagonal;
        if (diag.x < 0.05 || diag.y < 0.05 || diag.z < 0.05 || chunk.TriangleCount < 4)
        {
            var single = BuildRubblePiece(chunk, isCollapse);
            if (single != null) results.Add(single);
            return results;
        }

        int count = Math.Clamp(maxCells, 2, 6);
        double seedRadius = Math.Max(radius * 1.4, diag.Length * 0.6);
        var seeds = SolidFracture.ImpactSeeds(chunk, impactPoint, seedRadius, count, seed);
        if (seeds.Count < 2)
            seeds = SolidFracture.RandomSeeds(chunk, count, seed);

        if (seeds.Count >= 2)
        {
            var frac = new SolidFracture(chunk, seeds)
            {
                InteriorGroupID = WallBlock.GroupFreshBreak,
                MinPieceFraction = 0.02,
                Roughness = roughness,
                RoughnessSize = 0.22,
                RoughnessSeed = seed
            };
            if (frac.Compute() && frac.Status == SolidFractureStatus.Success && frac.Pieces.Count > 0)
            {
                foreach (var fp in frac.Pieces)
                {
                    var piece = BuildRubblePiece(fp.Mesh, isCollapse);
                    if (piece != null) results.Add(piece);
                }
            }
        }

        if (results.Count == 0)
        {
            var fallback = BuildRubblePiece(chunk, isCollapse);
            if (fallback != null) results.Add(fallback);
        }
        return results;
    }

    /// <summary>
    /// Computes exact volume, center of mass, weak-edge tipping direction, stress fraction (0..1),
    /// and tower height over the 2D convex hull of the bottom support vertices.
    /// Returns false when unstable.
    /// </summary>
    public static bool EvaluateTowerStability(DMesh3 mesh, out TowerStabilityInfo info)
    {
        double height = Math.Max(0.0, mesh.CachedBounds.Max.z - mesh.CachedBounds.Min.z);
        if (mesh.TriangleCount < 4)
        {
            info = new TowerStabilityInfo(Vector3d.Zero, Vector2d.Zero, new Vector2d(1.0, 0.0), -1.0, 1.0, height);
            return false;
        }

        MeshMeasurements.MassProperties(mesh.Triangles(), mesh.GetVertex, out double volume, out Vector3d centerOfMass, out _, bodyCoords: true);
        if (volume <= 0.05 || !double.IsFinite(volume) || !double.IsFinite(centerOfMass.x) || !double.IsFinite(centerOfMass.y))
        {
            info = new TowerStabilityInfo(Vector3d.Zero, Vector2d.Zero, new Vector2d(1.0, 0.0), -1.0, 1.0, height);
            return false;
        }

        double baseCutZ = mesh.CachedBounds.Min.z + 0.70;
        var supportPts = new List<Vector2d>();
        foreach (int vid in mesh.VertexIndices())
        {
            var v = mesh.GetVertex(vid);
            if (v.z <= baseCutZ)
                supportPts.Add(new Vector2d(v.x, v.y));
        }

        var hull = ConvexHull2D(supportPts);
        Vector2d supportCenter = hull.Count > 0
            ? hull.Aggregate(Vector2d.Zero, (a, p) => a + p) / hull.Count
            : (supportPts.Count > 0 ? supportPts.Aggregate(Vector2d.Zero, (a, p) => a + p) / supportPts.Count : Vector2d.Zero);

        if (hull.Count < 3)
        {
            var tip = centerOfMass.xy - supportCenter;
            var tipDir = tip.LengthSquared > 1e-6
                ? tip.Normalized
                : (centerOfMass.xy.LengthSquared > 1e-6 ? centerOfMass.xy.Normalized : new Vector2d(1.0, 0.0));
            info = new TowerStabilityInfo(centerOfMass, supportCenter, tipDir, -1.0, 1.0, height);
            return false;
        }

        // Find the closest hull edge and its outward normal (weak edge where the tower tips first)
        double minMargin = double.MaxValue;
        Vector2d weakOutward = Vector2d.Zero;
        double maxRadius = 0.0;
        for (int i = 0; i < hull.Count; i++)
        {
            var a = hull[i];
            var b = hull[(i + 1) % hull.Count];
            maxRadius = Math.Max(maxRadius, a.Distance(supportCenter));
            var e = b - a;
            double len = e.Length;
            if (len < 1e-9) continue;
            // Signed distance inside CCW edge (positive = inside)
            double side = (e.x * (centerOfMass.y - a.y) - e.y * (centerOfMass.x - a.x)) / len;
            if (side < minMargin)
            {
                minMargin = side;
                weakOutward = new Vector2d(e.y / len, -e.x / len);
            }
        }

        var comOffset = centerOfMass.xy - supportCenter;
        Vector2d tipDirection = weakOutward.LengthSquared > 1e-6 && comOffset.Length > 0.15
            ? (comOffset.Normalized * 0.4 + weakOutward * 0.6).Normalized
            : (comOffset.LengthSquared > 1e-6 ? comOffset.Normalized : weakOutward);
        if (tipDirection.LengthSquared < 1e-6)
            tipDirection = centerOfMass.xy.LengthSquared > 1e-6 ? centerOfMass.xy.Normalized : new Vector2d(1.0, 0.0);

        bool stable = minMargin >= -0.05;
        double halfSpan = Math.Max(1.0, maxRadius * 0.85);
        double stress = stable ? Math.Clamp(1.0 - minMargin / halfSpan, 0.0, 0.99) : 1.0;
        info = new TowerStabilityInfo(centerOfMass, supportCenter, tipDirection, minMargin, stress, height);
        return stable;
    }

    /// <summary>
    /// Computes exact volume and center of mass via MeshMeasurements.MassProperties and checks whether
    /// the CoM projects inside the 2D convex hull of the tower's bottom support vertices.
    /// Returns false when unstable, with toppleDir pointing from the support centroid toward the CoM.
    /// </summary>
    public static bool CheckTowerStability(DMesh3 mesh, out double volume, out Vector3d centerOfMass, out Vector2d toppleDir)
    {
        volume = 0.0;
        centerOfMass = Vector3d.Zero;
        if (mesh.TriangleCount >= 4)
            MeshMeasurements.MassProperties(mesh.Triangles(), mesh.GetVertex, out volume, out centerOfMass, out _, bodyCoords: true);

        bool stable = EvaluateTowerStability(mesh, out var info);
        toppleDir = stable ? Vector2d.Zero : info.TipDirection;
        return stable;
    }

    private static List<Vector2d> ConvexHull2D(List<Vector2d> pts)
    {
        if (pts.Count <= 1) return pts;
        var sorted = pts
            .OrderBy(p => p.x)
            .ThenBy(p => p.y)
            .ToList();
        var unique = new List<Vector2d>(sorted.Count);
        foreach (var p in sorted)
        {
            if (unique.Count == 0 || unique[^1].DistanceSquared(p) > 1e-6)
                unique.Add(p);
        }
        if (unique.Count <= 2) return unique;

        static double Cross(in Vector2d o, in Vector2d a, in Vector2d b) =>
            (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

        var lower = new List<Vector2d>();
        foreach (var p in unique)
        {
            while (lower.Count >= 2 && Cross(lower[^2], lower[^1], p) <= 0.0)
                lower.RemoveAt(lower.Count - 1);
            lower.Add(p);
        }
        var upper = new List<Vector2d>();
        for (int i = unique.Count - 1; i >= 0; i--)
        {
            var p = unique[i];
            while (upper.Count >= 2 && Cross(upper[^2], upper[^1], p) <= 0.0)
                upper.RemoveAt(upper.Count - 1);
            upper.Add(p);
        }
        lower.RemoveAt(lower.Count - 1);
        upper.RemoveAt(upper.Count - 1);
        lower.AddRange(upper);
        return lower;
    }

    private static RubblePiece? BuildRubblePiece(DMesh3 solid, bool isCollapse, Vector3d toppleDir = default, bool isTopple = false, double towerHeight = 0.0)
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
        return new RubblePiece(centered, centroid, hullVerts, vol, isCollapse, toppleDir, isTopple, towerHeight);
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

    /// <summary>Closed outward-oriented box aligned to radial/tangent ring axes (Group 0 = old weathered masonry).</summary>
    public static DMesh3 CreateOrientedBox(Vector2d centerXY, Vector2d tangentXY, Vector2d radialXY, double halfTangent, double halfRadial, double z0, double z1)
    {
        var ax = new Vector3d(tangentXY.x, tangentXY.y, 0.0).Normalized;
        var ay = new Vector3d(radialXY.x, radialXY.y, 0.0).Normalized;
        var az = new Vector3d(0.0, 0.0, 1.0);
        double hz = 0.5 * (z1 - z0);
        var center = new Vector3d(centerXY.x, centerXY.y, 0.5 * (z0 + z1));
        var gen = new TrivialBox3Generator
        {
            Box = new Box3d(center, ax, ay, az, new Vector3d(halfTangent, halfRadial, hz)),
            NoSharedVertices = false
        };
        var mesh = gen.Generate().MakeDMesh();
        mesh.EnableTriangleGroups(WallBlock.GroupOldStone);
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
