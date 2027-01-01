using System.Diagnostics;
using System.Numerics;
using g3;
using gs;

namespace LanternLane.Vigil.Core.Siege;

public readonly record struct TowerStabilityInfo(
    int BlockId,
    Vector3d CenterOfMass,
    Vector2d SupportCentroid,
    Vector2d TipDirection,
    double MarginToEdge,
    double StressFraction,
    bool IsUnstable,
    double TowerHeight)
{
    public Vector2d SupportCenter => SupportCentroid;
    public double MinEdgeMargin => MarginToEdge;
}

public readonly record struct WallStructuralInfo(
    int BlockId,
    double OverhangFraction,
    int UnsupportedMinimaCount,
    double MinThickness,
    double ThinFraction,
    bool ShouldCollapse,
    Vector3d CollapseDir);

public sealed class WallBlock
{
    public const int GroupOldStone = 0;
    public const int GroupFreshBreak = 1;
    public const int GroupRepairTimber = 2;
    public const int GroupRepairBasalt = 3;

    public int Id { get; set; }
    public required DMesh3 Mesh { get; set; }
    public AxisAlignedBox3d Bounds { get; set; }
    public double Volume { get; set; }
    public double IntactVolume { get; set; }
    public bool IsTower { get; init; }
    public int Course { get; init; }
    public int Tier { get; init; } = 1;
    public FlankDir Flank { get; init; } = FlankDir.North;
    public bool IsBasalt { get; init; }
    public bool IsRepairPatch { get; init; }
    public bool IsDamaged { get; set; }
    public double IntactCrossSectionArea { get; set; }
    public TowerStabilityInfo? Stability { get; set; }
    public WallStructuralInfo? StructuralInfo { get; set; }
    internal ulong ApproximateVoxelLo { get; set; } = ulong.MaxValue;
    internal ulong ApproximateVoxelHi { get; set; } = ulong.MaxValue;
    internal List<ApproxCarve>? ApproximateCarves { get; set; }
    internal bool IsApproximatelyCarved => ApproximateCarves != null && ApproximateCarves.Count > 0;

    private bool IsPointApproximatelyCarved(double x, double y, double z)
    {
        if (ApproximateCarves == null) return false;
        for (int i = 0; i < ApproximateCarves.Count; i++)
        {
            if (ApproximateCarves[i].Contains(x, y, z))
                return true;
        }
        return false;
    }

    internal bool IsApproximateSolidAtSlice(double xc, double yc, double z, double pad)
    {
        if (ApproximateCarves == null || ApproximateCarves.Count == 0)
            return true;
        if (!IsPointApproximatelyCarved(xc, yc, z)) return true;
        if (pad <= 0.0) return false;
        if (Bounds.Contains(new Vector3d(xc - pad, yc, z)) && !IsPointApproximatelyCarved(xc - pad, yc, z)) return true;
        if (Bounds.Contains(new Vector3d(xc + pad, yc, z)) && !IsPointApproximatelyCarved(xc + pad, yc, z)) return true;
        if (Bounds.Contains(new Vector3d(xc, yc - pad, z)) && !IsPointApproximatelyCarved(xc, yc - pad, z)) return true;
        if (Bounds.Contains(new Vector3d(xc, yc + pad, z)) && !IsPointApproximatelyCarved(xc, yc + pad, z)) return true;
        return false;
    }

    internal DMeshAABBTree3? SpatialTree { get; set; }
}

internal readonly record struct ApproxCarve(
    bool IsSwept,
    Vector3d A,
    Vector3d B,
    double RadiusSq,
    double HalfHeight)
{
    public bool Contains(double x, double y, double z)
    {
        if (IsSwept)
        {
            var sVec = B - A;
            double sLen2 = Math.Max(1e-9, sVec.LengthSquared);
            double t = Math.Clamp(((x - A.x) * sVec.x + (y - A.y) * sVec.y + (z - A.z) * sVec.z) / sLen2, 0.0, 1.0);
            double qx = A.x + sVec.x * t;
            double qy = A.y + sVec.y * t;
            double qz = A.z + sVec.z * t;
            double dxy2 = (x - qx) * (x - qx) + (y - qy) * (y - qy);
            return dxy2 <= RadiusSq && Math.Abs(z - qz) <= HalfHeight;
        }

        double dx = x - A.x;
        double dy = y - A.y;
        double dz = z - A.z;
        return dx * dx + dy * dy + dz * dz <= RadiusSq;
    }
}

public sealed record RubblePiece(
    DMesh3 Mesh,
    Vector3d Centroid,
    Vector3d[] HullVertices,
    double Volume,
    bool IsCollapse,
    Vector3d ToppleDir = default,
    bool IsTopple = false,
    double TowerHeight = 0.0,
    bool IsPlayerTriggered = false,
    IReadOnlyList<Vector3d[]>? SubHulls = null);

public sealed record WallImpactResult(
    Vector3d HitPoint,
    List<int> RemovedBlockIds,
    List<WallBlock> AddedOrUpdatedBlocks,
    List<RubblePiece> Rubble,
    double BreachedVolume,
    int CollapsedCount,
    double ElapsedMs,
    int BaseVersion = 0,
    bool IsPlayerTriggered = false,
    bool NavOpeningChanged = true);

/// <summary>
/// Concentric fortress walls made of separate closed manifold DMesh3 blocks:
///   - Citadel: 3 rings (Maria R=112 m, Rose R=66 m, Sina R=32 m) + 16 towers
///   - Toybox:  1 heroic ring (R=44 m, 12-sided + 6 flanking towers)
/// All 4 cardinal approaches (N/E/S/W) have 2-course breakable walls so blasting lower blocks collapses upper masonry.
/// </summary>
public sealed class SiegeWall
{
    public const double TowerMinCrossSectionFraction = 0.35;
    public const double TowerSliceStep = 0.75;
    public const double TowerMinVolumeAboveSlice = 20.0;

    public static double DefaultFractureRoughness = 0.0;

    private readonly List<WallBlock> blocks = new();
    private readonly List<(Vector3d Pos, double Radius)> breachSites = new();
    private int nextId = 1;
    private int version;
    private readonly object sync = new();
    private readonly object impactLock = new();

    public SiegeMode Mode { get; }

    /// <summary>
    /// When true (default in 3D gameplay and tests), blasted-out chunks and collapsed masonry are intersected
    /// and Voronoi-shattered via SolidFracture into visual 3D rubble meshes. Headless balance runners may set
    /// false to skip decorative shard meshing while keeping exact wall Difference booleans, topples, and volumes.
    /// </summary>
    public bool FractureVisualRubble { get; set; } = true;

    internal const double OverhangCollapseVolumeFraction = 0.62;

    /// <summary>
    /// When true (default in 3D gameplay and tests), damaged wall blocks always compute detailed
    /// <see cref="WallStructuralInfo"/> metrics. Headless runners that never read StructuralInfo
    /// may set false to skip analysis above <see cref="OverhangCollapseVolumeFraction"/> (leaving
    /// <see cref="WallBlock.StructuralInfo"/> null instead of storing fabricated zeros).
    /// </summary>
    public bool ComputeDetailedStructuralMetrics { get; set; } = true;

    /// <summary>
    /// When true (opt-in for headless balance runners only; never enabled in 3D gameplay, default tests, or exact
    /// verification runs), wall impacts approximate breaches, tower stress/topples, and structural collapses using
    /// pure AABB/volume/HP math instead of exact 3D CSG booleans.
    /// </summary>
    public bool ApproximateWallImpacts { get; set; } = false;

    private static void EmitSyntheticRubble(List<RubblePiece> rubble, Vector3d centroid, double totalVolume, int pieces, bool isCollapse)
    {
        if (totalVolume <= 0.02 || pieces <= 0) return;
        double share = totalVolume / pieces;
        var emptyMesh = new DMesh3();
        for (int i = 0; i < pieces; i++)
            rubble.Add(new RubblePiece(emptyMesh, centroid, Array.Empty<Vector3d>(), share, isCollapse));
    }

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

    public List<(WallBlock Block, TowerStabilityInfo Info)> GetStressedTowers(double minStress = 0.22)
    {
        lock (sync)
        {
            var list = new List<(WallBlock, TowerStabilityInfo)>();
            foreach (var b in blocks)
            {
                if (b.IsTower && b.Stability is { } info && info.StressFraction >= minStress)
                    list.Add((b, info));
            }
            return list;
        }
    }

    private static readonly object warmUpLock = new();
    private static Task? warmUpTask;

    private SiegeWall(SiegeMode mode, bool empty)
    {
        Mode = mode;
        _ = empty;
    }

    /// <summary>Runs one isolated practice impact on a tiny throwaway wall and terrain to warm JIT/geometry paths.</summary>
    public static void RunPracticeHit()
    {
        var practiceTerrain = new SiegeTerrain(1, SiegeMode.Toybox);
        var practiceWall = new SiegeWall(SiegeMode.Toybox, empty: true);
        double r = SiegeTerrain.ToyboxOuterRadius;
        double baseZ = SiegeTerrain.Tier1Z;
        var radial = new Vector2d(0.0, 1.0);
        var tangent = new Vector2d(-1.0, 0.0);
        var mid = radial * r;
        practiceWall.AddInternal(CreateOrientedBox(mid, tangent, radial, 10.0, 2.9, baseZ, baseZ + 6.7), false, 0, 1, FlankDir.North);
        practiceWall.AddInternal(CreateOrientedBox(mid, tangent, radial, 10.0, 2.9, baseZ + 6.78, baseZ + 13.5), false, 2, 1, FlankDir.North);
        var heights = practiceTerrain.SnapshotHeights();
        _ = practiceWall.ComputeImpact(new Vector3d(0.0, r, baseZ + 3.5), 4.6, 1, heights, isPlayerShot: true);
    }

    /// <summary>Starts a single guarded background practice hit during loading without touching any real wall.</summary>
    public static Task WarmUpAsync()
    {
        lock (warmUpLock)
        {
            if (warmUpTask == null || warmUpTask.IsFaulted)
                warmUpTask = Task.Run(RunPracticeHit);
            return warmUpTask;
        }
    }

    public SiegeWall(double baseZ = SiegeTerrain.Tier1Z, SiegeMode mode = SiegeMode.Citadel)
    {
        Mode = mode;
        if (mode == SiegeMode.Toybox)
        {
            BuildRingWall(tier: 1, radius: SiegeTerrain.ToyboxOuterRadius, baseZ: baseZ, sides: 12, thick: 5.8, totalH: 13.5, towerCount: 6, towerHalf: 3.8, towerExtraH: 4.5);
        }
        else if (mode.IsGrandLayout())
        {
            BuildRingWall(tier: 1, radius: SiegeTerrain.CommanderOuterRadius, baseZ: SiegeTerrain.CommanderTier1Z, sides: 24, thick: 6.2, totalH: 14.5, towerCount: 12, towerHalf: 4.4, towerExtraH: 4.8);
            BuildRingWall(tier: 2, radius: SiegeTerrain.CommanderMidRadius,   baseZ: SiegeTerrain.CommanderTier2Z, sides: 16, thick: 5.8, totalH: 14.0, towerCount: 8,  towerHalf: 4.1, towerExtraH: 4.4);
            BuildRingWall(tier: 3, radius: SiegeTerrain.CommanderInnerRadius, baseZ: SiegeTerrain.CommanderTier3Z, sides: 12, thick: 5.4, totalH: 13.5, towerCount: 4,  towerHalf: 3.9, towerExtraH: 4.2);
        }
        else
        {
            BuildRingWall(tier: 1, radius: SiegeTerrain.OuterRadius, baseZ: baseZ, sides: 16, thick: 6.0, totalH: 14.0, towerCount: 8, towerHalf: 4.2, towerExtraH: 4.5);
            BuildRingWall(tier: 2, radius: SiegeTerrain.MidRadius,   baseZ: SiegeTerrain.Tier2Z, sides: 12, thick: 5.6, totalH: 13.5, towerCount: 4, towerHalf: 4.0, towerExtraH: 4.2);
            BuildRingWall(tier: 3, radius: SiegeTerrain.InnerRadius, baseZ: SiegeTerrain.Tier3Z, sides: 8,  thick: 5.2, totalH: 13.0, towerCount: 4, towerHalf: 3.8, towerExtraH: 4.0);
        }
    }

    private void BuildRingWall(int tier, double radius, double baseZ, int sides, double thick, double totalH, int towerCount, double towerHalf, double towerExtraH)
    {
        double angleStep = (Math.PI * 2.0) / sides;
        // Center segments squarely around the 4 cardinal axes (0, 90, 180, 270 deg)
        double segScale = Mode.IsGrandLayout() ? 1.035 : 0.985;
        double segLen = 2.0 * radius * Math.Tan(angleStep * 0.5) * segScale;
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
            AddInternal(CreateOrientedBox(pos, tangent, radial, towerHalf, towerHalf, baseZ - 1.2, baseZ + totalH + towerExtraH), true, 2, tier, flank, intactCrossSectionArea: 4.0 * towerHalf * towerHalf);
        }
    }

    private WallBlock AddInternal(DMesh3 mesh, bool isTower, int course, int tier, FlankDir flank, bool isBasalt = false, bool isRepairPatch = false, double intactCrossSectionArea = 0.0)
    {
        var block = MakeBlock(nextId++, mesh, isTower, course, tier, flank, isBasalt, isRepairPatch, intactCrossSectionArea);
        blocks.Add(block);
        return block;
    }

    private static WallBlock MakeBlock(int id, DMesh3 mesh, bool isTower, int course, int tier, FlankDir flank, bool isBasalt = false, bool isRepairPatch = false, double intactCrossSectionArea = 0.0, double intactVolume = 0.0)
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
            IntactVolume = intactVolume > 0.0 ? intactVolume : vol,
            IsTower = isTower,
            Course = course,
            Tier = tier,
            Flank = flank,
            IsBasalt = isBasalt,
            IsRepairPatch = isRepairPatch,
            IntactCrossSectionArea = intactCrossSectionArea
        };
    }

    public WallBlock AddBlock(Vector3d center, SiegeTerrain terrain, bool isBasalt = false)
    {
        const double hx = 5.8, hy = 3.8, hz = 4.0;
        double ground = terrain.SampleHeight(center.x, center.y);
        double minZ = Math.Max(ground - 0.50, center.z - hz);
        double r = Math.Sqrt(center.x * center.x + center.y * center.y);
        var radial = r > 1.0 ? new Vector2d(center.x / r, center.y / r) : new Vector2d(0, 1);
        var tangent = new Vector2d(-radial.y, radial.x);
        int patchGroup = isBasalt ? WallBlock.GroupRepairBasalt : WallBlock.GroupRepairTimber;

        DMesh3 patchMesh = CreateButtressPatch(center.xy, tangent, radial, hx, hy, minZ, minZ + hz * 2.0, patchGroup);
        var patchBounds = patchMesh.CachedBounds;
        patchBounds.Expand(0.05);

        // Snapshot up to 4 nearest overlapping blocks and boolean-fit the buttress plug into the ragged gap
        List<DMesh3> neighbors;
        lock (sync)
        {
            neighbors = blocks
                .Where(b => b.Bounds.Intersects(patchBounds))
                .OrderBy(b => b.Bounds.Center.DistanceSquared(center))
                .Take(4)
                .Select(b => new DMesh3(b.Mesh))
                .ToList();
        }

        if (neighbors.Count > 0)
        {
            patchMesh.EnableTriangleGroups(patchGroup);
            foreach (int t in patchMesh.TriangleIndices())
                patchMesh.SetTriangleGroup(t, patchGroup);

            bool narySucceeded = false;
            var inputs = new List<DMesh3>(1 + neighbors.Count) { patchMesh };
            inputs.AddRange(neighbors);
            var naryDiffOp = new ExactMeshBoolean(inputs, ExactMeshBoolean.Operations.Difference)
            {
                PreserveTriangleGroups = true
            };
            if (naryDiffOp.Compute() && naryDiffOp.Status == ExactMeshBoolean.BooleanStatus.Success && naryDiffOp.Result.TriangleCount >= 4)
            {
                var candidate = naryDiffOp.Result;
                candidate.CompactInPlace();
                if (candidate.IsClosed())
                {
                    double candVol = MeshMeasurements.VolumeArea(candidate, candidate.TriangleIndices(), candidate.GetVertex).x;
                    if (candVol >= 1.5 && double.IsFinite(candVol))
                    {
                        candidate.EnableTriangleGroups(patchGroup);
                        foreach (int t in candidate.TriangleIndices())
                            candidate.SetTriangleGroup(t, patchGroup);
                        patchMesh = candidate;
                        narySucceeded = true;
                    }
                }
            }

            if (!narySucceeded)
            {
                foreach (var nMesh in neighbors)
                {
                    var diffOp = new ExactMeshBoolean(patchMesh, nMesh, ExactMeshBoolean.Operations.Difference)
                    {
                        PreserveTriangleGroups = true
                    };
                    if (!diffOp.Compute() || diffOp.Status != ExactMeshBoolean.BooleanStatus.Success || diffOp.Result.TriangleCount < 4)
                        continue;
                    var candidate = diffOp.Result;
                    candidate.CompactInPlace();
                    if (!candidate.IsClosed()) continue;
                    double candVol = MeshMeasurements.VolumeArea(candidate, candidate.TriangleIndices(), candidate.GetVertex).x;
                    if (candVol < 1.5 || !double.IsFinite(candVol)) continue;
                    candidate.EnableTriangleGroups(patchGroup);
                    foreach (int t in candidate.TriangleIndices())
                        candidate.SetTriangleGroup(t, patchGroup);
                    patchMesh = candidate;
                }
            }
        }

        int tier = terrain.Mode == SiegeMode.Toybox
            ? 1
            : terrain.Mode.IsGrandLayout()
                ? (r > 127.0 ? 1 : r > 72.0 ? 2 : 3)
                : (r > 88.0 ? 1 : r > 48.0 ? 2 : 3);
        var flank = SiegeTerrain.ClassifyFlank(center.x, center.y);
        WallBlock block;
        lock (sync)
        {
            block = AddInternal(patchMesh, false, 0, tier, flank, isBasalt, isRepairPatch: true);
            breachSites.RemoveAll(s => s.Pos.xy.Distance(center.xy) < 7.5);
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
    public WallImpactResult ComputeImpact(Vector3d hitPoint, double radius, int seed, SiegeTerrain terrain, bool isPlayerShot = false) =>
        ComputeImpact(hitPoint, radius, seed, terrain.SnapshotHeights(), isPlayerShot);

    /// <summary>
    /// Computes an exact boolean wall breach + Voronoi convex rubble shatter + structural collapse BFS.
    /// Thread-safe: takes a snapshot under lock, reads only the immutable TerrainHeightSnapshot,
    /// runs ExactMeshBoolean off-thread, then commits via CommitImpact.
    /// </summary>
    public WallImpactResult ComputeImpact(Vector3d hitPoint, double radius, int seed, TerrainHeightSnapshot heights, bool isPlayerShot = false)
    {
        var clock = Stopwatch.StartNew();
        if (ApproximateWallImpacts)
            return ComputeApproximateImpact(hitPoint, radius, isPlayerShot, heights, clock, sweptStart: null, sweptEnd: null, halfWidth: 0.0, halfHeight: 0.0);
        var crater = CreateCraterSolid(hitPoint, radius, seed);
        return ComputeImpactWithSolid(crater, hitPoint, radius, seed, heights, isPlayerShot, clock);
    }

    public WallImpactResult ComputeSweptImpact(
        Vector3d start,
        Vector3d end,
        double halfWidth,
        double halfHeight,
        int seed,
        SiegeTerrain terrain,
        bool isPlayerShot = false) =>
        ComputeSweptImpact(start, end, halfWidth, halfHeight, seed, terrain.SnapshotHeights(), isPlayerShot);

    public WallImpactResult ComputeSweptImpact(
        Vector3d start,
        Vector3d end,
        double halfWidth,
        double halfHeight,
        int seed,
        TerrainHeightSnapshot heights,
        bool isPlayerShot = false)
    {
        var clock = Stopwatch.StartNew();
        var mid = 0.5 * (start + end);
        double equivRadius = Math.Max(halfWidth, halfHeight);
        if (ApproximateWallImpacts)
            return ComputeApproximateImpact(mid, equivRadius, isPlayerShot, heights, clock, sweptStart: start, sweptEnd: end, halfWidth: halfWidth, halfHeight: halfHeight);
        var swept = CreateSweptTunnelSolid(start, end, halfWidth, halfHeight)
                    ?? CreateCraterSolid(mid, equivRadius, seed);
        return ComputeImpactWithSolid(swept, mid, equivRadius, seed, heights, isPlayerShot, clock, sweptStart: start, sweptEnd: end, halfWidth: halfWidth, halfHeight: halfHeight);
    }

    private WallImpactResult ComputeApproximateImpact(
        Vector3d hitPoint,
        double radius,
        bool isPlayerShot,
        TerrainHeightSnapshot heights,
        Stopwatch clock,
        Vector3d? sweptStart,
        Vector3d? sweptEnd,
        double halfWidth,
        double halfHeight)
    {
        List<WallBlock> snapshot;
        int snapVersion;
        lock (sync)
        {
            snapshot = new List<WallBlock>(blocks);
            snapVersion = version;
        }

        AxisAlignedBox3d craterBounds;
        if (sweptStart.HasValue && sweptEnd.HasValue)
        {
            var s = sweptStart.Value;
            var e = sweptEnd.Value;
            craterBounds = new AxisAlignedBox3d(
                new Vector3d(
                    Math.Min(s.x, e.x) - halfWidth,
                    Math.Min(s.y, e.y) - halfWidth,
                    Math.Min(s.z, e.z) - halfHeight),
                new Vector3d(
                    Math.Max(s.x, e.x) + halfWidth,
                    Math.Max(s.y, e.y) + halfWidth,
                    Math.Max(s.z, e.z) + halfHeight));
        }
        else
        {
            craterBounds = new AxisAlignedBox3d(
                new Vector3d(hitPoint.x - radius, hitPoint.y - radius, hitPoint.z - radius),
                new Vector3d(hitPoint.x + radius, hitPoint.y + radius, hitPoint.z + radius));
        }

        var removedIds = new List<int>();
        var addedBlocks = new List<WallBlock>();
        var survivors = new List<WallBlock>(snapshot.Count);
        var rubble = new List<RubblePiece>();
        double breachedVol = 0.0;
        int collapsedCount = 0;
        int nextTempId = -1;

        bool navOpeningChanged = false;
        foreach (var b in snapshot)
        {
            if (!b.Bounds.Intersects(craterBounds))
            {
                survivors.Add(b);
                continue;
            }

            double ix = Math.Min(b.Bounds.Max.x, craterBounds.Max.x) - Math.Max(b.Bounds.Min.x, craterBounds.Min.x);
            double iy = Math.Min(b.Bounds.Max.y, craterBounds.Max.y) - Math.Max(b.Bounds.Min.y, craterBounds.Min.y);
            double iz = Math.Min(b.Bounds.Max.z, craterBounds.Max.z) - Math.Max(b.Bounds.Min.z, craterBounds.Min.z);
            if (ix <= 0.0 || iy <= 0.0 || iz <= 0.0)
            {
                survivors.Add(b);
                continue;
            }

            int nx = b.IsTower ? 4 : 8;
            int ny = b.IsTower ? 4 : 8;
            int nz = b.IsTower ? 8 : 2;
            double dx = b.Bounds.Width / nx;
            double dy = b.Bounds.Height / ny;
            double dz = Math.Max(1e-6, b.Bounds.Max.z - b.Bounds.Min.z) / nz;
            double basaltScale = b.IsBasalt ? 0.79370052598 : 1.0;

            ulong lo = b.ApproximateVoxelLo;
            ulong hi = b.ApproximateVoxelHi;
            int carved = 0;

            bool isSwept = sweptStart.HasValue && sweptEnd.HasValue;
            Vector3d sPt = isSwept ? sweptStart!.Value : default;
            Vector3d sVec = isSwept ? sweptEnd!.Value - sPt : default;
            double sLen2 = isSwept ? Math.Max(1e-9, sVec.LengthSquared) : 1.0;
            double halfWEff2 = Math.Pow(halfWidth * basaltScale, 2.0);
            double halfHEff = halfHeight * basaltScale;
            double rEff2 = Math.Pow(radius * basaltScale, 2.0);

            for (int izV = 0; izV < nz; izV++)
            {
                double vz = b.Bounds.Min.z + (izV + 0.5) * dz;
                for (int iyV = 0; iyV < ny; iyV++)
                {
                    double vy = b.Bounds.Min.y + (iyV + 0.5) * dy;
                    int rowBase = (izV * ny + iyV) * nx;
                    for (int ixV = 0; ixV < nx; ixV++)
                    {
                        int idx = rowBase + ixV;
                        bool alive = idx < 64 ? ((lo & (1UL << idx)) != 0) : ((hi & (1UL << (idx - 64))) != 0);
                        if (!alive) continue;

                        double vx = b.Bounds.Min.x + (ixV + 0.5) * dx;
                        bool inside;
                        if (isSwept)
                        {
                            double t = Math.Clamp(((vx - sPt.x) * sVec.x + (vy - sPt.y) * sVec.y + (vz - sPt.z) * sVec.z) / sLen2, 0.0, 1.0);
                            double qx = sPt.x + sVec.x * t;
                            double qy = sPt.y + sVec.y * t;
                            double qz = sPt.z + sVec.z * t;
                            double dxy2 = (vx - qx) * (vx - qx) + (vy - qy) * (vy - qy);
                            inside = dxy2 <= halfWEff2 && Math.Abs(vz - qz) <= halfHEff;
                        }
                        else
                        {
                            double d2 = (vx - hitPoint.x) * (vx - hitPoint.x)
                                      + (vy - hitPoint.y) * (vy - hitPoint.y)
                                      + (vz - hitPoint.z) * (vz - hitPoint.z);
                            inside = d2 <= rEff2;
                        }

                        if (inside)
                        {
                            if (idx < 64) lo &= ~(1UL << idx);
                            else hi &= ~(1UL << (idx - 64));
                            carved++;
                        }
                    }
                }
            }

            if (carved == 0 && b.Bounds.Contains(hitPoint))
            {
                int nix = Math.Clamp((int)((hitPoint.x - b.Bounds.Min.x) / Math.Max(1e-6, dx)), 0, nx - 1);
                int niy = Math.Clamp((int)((hitPoint.y - b.Bounds.Min.y) / Math.Max(1e-6, dy)), 0, ny - 1);
                int niz = Math.Clamp((int)((hitPoint.z - b.Bounds.Min.z) / Math.Max(1e-6, dz)), 0, nz - 1);
                int nIdx = (niz * ny + niy) * nx + nix;
                bool alive = nIdx < 64 ? ((lo & (1UL << nIdx)) != 0) : ((hi & (1UL << (nIdx - 64))) != 0);
                if (alive)
                {
                    if (nIdx < 64) lo &= ~(1UL << nIdx);
                    else hi &= ~(1UL << (nIdx - 64));
                    carved = 1;
                }
            }

            if (carved == 0)
            {
                survivors.Add(b);
                continue;
            }

            int remBits = BitOperations.PopCount(lo) + BitOperations.PopCount(hi);
            double remVol = b.IntactVolume * (remBits / 128.0);
            double ovVol = Math.Max(0.0, b.Volume - remVol);
            if (ovVol < 0.05)
            {
                survivors.Add(b);
                continue;
            }
            if (!b.IsTower && carved > 0)
                navOpeningChanged = true;

            var carve = isSwept
                ? new ApproxCarve(true, sPt, sweptEnd!.Value, halfWEff2, halfHEff)
                : new ApproxCarve(false, hitPoint, default, rEff2, 0.0);
            List<ApproxCarve> NextCarves()
            {
                var list = b.ApproximateCarves != null
                    ? new List<ApproxCarve>(b.ApproximateCarves.Count + 1)
                    : new List<ApproxCarve>(1);
                if (b.ApproximateCarves != null) list.AddRange(b.ApproximateCarves);
                list.Add(carve);
                return list;
            }

            if (b.IsTower)
            {
                var outXY = b.Bounds.Center.xy - hitPoint.xy;
                var tipDir2 = outXY.LengthSquared > 1e-6
                    ? outXY.Normalized
                    : (b.Bounds.Center.xy.LengthSquared > 1e-6 ? b.Bounds.Center.xy.Normalized : new Vector2d(1.0, 0.0));
                // Z is vertical up in SiegeWall world coordinates (AxisAlignedBox3d.Height is Y-extent).
                double towerH = Math.Max(0.0, b.Bounds.Max.z - b.Bounds.Min.z);
                double stress = Math.Clamp(1.0 - remVol / Math.Max(1.0, b.IntactVolume), 0.0, 1.0);

                if (remVol <= b.IntactVolume * 0.42)
                {
                    removedIds.Add(b.Id);
                    collapsedCount++;
                    breachedVol += b.Volume;
                    rubble.Add(new RubblePiece(
                        new DMesh3(),
                        b.Bounds.Center,
                        Array.Empty<Vector3d>(),
                        b.Volume,
                        IsCollapse: true,
                        ToppleDir: new Vector3d(tipDir2.x, tipDir2.y, 0.0),
                        IsTopple: true,
                        TowerHeight: towerH,
                        IsPlayerTriggered: isPlayerShot));
                }
                else
                {
                    removedIds.Add(b.Id);
                    breachedVol += ovVol;
                    int tempId = nextTempId--;
                    var updated = new WallBlock
                    {
                        Id = tempId,
                        Mesh = b.Mesh,
                        SpatialTree = b.SpatialTree,
                        Bounds = b.Bounds,
                        Volume = remVol,
                        IntactVolume = b.IntactVolume,
                        IsTower = b.IsTower,
                        Course = b.Course,
                        Tier = b.Tier,
                        Flank = b.Flank,
                        IsBasalt = b.IsBasalt,
                        IsRepairPatch = b.IsRepairPatch,
                        IsDamaged = true,
                        IntactCrossSectionArea = b.IntactCrossSectionArea,
                        Stability = new TowerStabilityInfo(
                            tempId,
                            b.Bounds.Center,
                            b.Bounds.Center.xy,
                            tipDir2,
                            Math.Max(0.0, 1.0 - stress),
                            stress,
                            IsUnstable: false,
                            towerH),
                        StructuralInfo = b.StructuralInfo,
                        ApproximateVoxelLo = lo,
                        ApproximateVoxelHi = hi,
                        ApproximateCarves = NextCarves()
                    };
                    addedBlocks.Add(updated);
                    survivors.Add(updated);
                    EmitSyntheticRubble(rubble, hitPoint, ovVol, Math.Clamp((int)Math.Round(ovVol / 18.0), 1, 4), isCollapse: false);
                }
            }
            else
            {
                if (remVol <= b.IntactVolume * 0.48 || remVol < 8.0)
                {
                    removedIds.Add(b.Id);
                    breachedVol += b.Volume;
                    EmitSyntheticRubble(rubble, b.Bounds.Center, b.Volume, Math.Clamp((int)Math.Round(b.Volume / 18.0), 1, 4), isCollapse: false);
                }
                else
                {
                    removedIds.Add(b.Id);
                    breachedVol += ovVol;
                    var updated = new WallBlock
                    {
                        Id = nextTempId--,
                        Mesh = b.Mesh,
                        SpatialTree = b.SpatialTree,
                        Bounds = b.Bounds,
                        Volume = remVol,
                        IntactVolume = b.IntactVolume,
                        IsTower = b.IsTower,
                        Course = b.Course,
                        Tier = b.Tier,
                        Flank = b.Flank,
                        IsBasalt = b.IsBasalt,
                        IsRepairPatch = b.IsRepairPatch,
                        IsDamaged = true,
                        IntactCrossSectionArea = b.IntactCrossSectionArea,
                        Stability = b.Stability,
                        StructuralInfo = b.StructuralInfo,
                        ApproximateVoxelLo = lo,
                        ApproximateVoxelHi = hi,
                        ApproximateCarves = NextCarves()
                    };
                    addedBlocks.Add(updated);
                    survivors.Add(updated);
                    EmitSyntheticRubble(rubble, hitPoint, ovVol, Math.Clamp((int)Math.Round(ovVol / 18.0), 1, 4), isCollapse: false);
                }
            }
        }

        CollapseUnsupportedBlocks(
            snapshot,
            survivors,
            removedIds,
            addedBlocks,
            rubble,
            heights,
            seed: 0,
            forceSyntheticRubble: true,
            ref breachedVol,
            ref collapsedCount);

        if (removedIds.Count > addedBlocks.Count || collapsedCount > 0)
            navOpeningChanged = true;

        return new WallImpactResult(hitPoint, removedIds, addedBlocks, rubble, breachedVol, collapsedCount, clock.Elapsed.TotalMilliseconds, snapVersion, isPlayerShot, navOpeningChanged);
    }

    public WallImpactResult ApplySweptImpact(
        Vector3d start,
        Vector3d end,
        double halfWidth,
        double halfHeight,
        int seed,
        SiegeTerrain terrain,
        bool isPlayerShot = false)
    {
        lock (impactLock)
        {
            var result = ComputeSweptImpact(start, end, halfWidth, halfHeight, seed, terrain, isPlayerShot);
            CommitImpact(result);
            return result;
        }
    }

    private WallImpactResult ComputeImpactWithSolid(
        DMesh3 crater,
        Vector3d hitPoint,
        double radius,
        int seed,
        TerrainHeightSnapshot heights,
        bool isPlayerShot,
        Stopwatch clock,
        Vector3d? sweptStart = null,
        Vector3d? sweptEnd = null,
        double halfWidth = 0.0,
        double halfHeight = 0.0)
    {
        var craterBounds = crater.CachedBounds;
        craterBounds.Expand(0.06);
        DMesh3? basaltCrater = null;
        AxisAlignedBox3d basaltBounds = default;

        List<WallBlock> snapshot;
        int localNextId;
        int snapVersion;
        lock (sync)
        {
            snapshot = new List<WallBlock>(blocks.Count);
            foreach (var b in blocks)
            {
                bool cloneMesh = b.Bounds.Intersects(craterBounds);
                snapshot.Add(new WallBlock
                {
                    Id = b.Id,
                    Mesh = cloneMesh ? new DMesh3(b.Mesh) : b.Mesh,
                    SpatialTree = cloneMesh ? null : b.SpatialTree,
                    Bounds = b.Bounds,
                    Volume = b.Volume,
                    IntactVolume = b.IntactVolume,
                    IsTower = b.IsTower,
                    Course = b.Course,
                    Tier = b.Tier,
                    Flank = b.Flank,
                    IsBasalt = b.IsBasalt,
                    IsRepairPatch = b.IsRepairPatch,
                    IsDamaged = b.IsDamaged,
                    IntactCrossSectionArea = b.IntactCrossSectionArea,
                    Stability = b.Stability,
                    StructuralInfo = b.StructuralInfo
                });
            }
            localNextId = nextId;
            snapVersion = version;
        }

        var removedIds = new List<int>();
        var addedBlocks = new List<WallBlock>();
        var survivors = new List<WallBlock>();
        var rubble = new List<RubblePiece>();
        double breachedVol = 0.0;
        int collapsedCount = 0;

        foreach (var block in snapshot)
        {
            DMesh3 activeCrater = crater;
            AxisAlignedBox3d activeBounds = craterBounds;
            if (block.IsBasalt)
            {
                if (basaltCrater == null)
                {
                    basaltCrater = sweptStart.HasValue && sweptEnd.HasValue
                        ? (CreateSweptTunnelSolid(sweptStart.Value, sweptEnd.Value, halfWidth * 0.65, halfHeight * 0.65)
                           ?? CreateCraterSolid(hitPoint, radius * 0.60, seed))
                        : CreateCraterSolid(hitPoint, radius * 0.60, seed);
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

            // 1. Exact Difference: block - crater.
            // Note: ExactMeshBoolean skips PreserveTriangleGroups if TrackFaceProvenance is true,
            // so use TrackFaceProvenance only when we also transfer UVs (Commit 6), and PreserveTriangleGroups otherwise.
            bool useProvenance = block.Mesh.HasVertexUVs;
            var diffOp = new ExactMeshBoolean(block.Mesh, activeCrater, ExactMeshBoolean.Operations.Difference)
            {
                TrackFaceProvenance = useProvenance,
                PreserveTriangleGroups = !useProvenance
            };
            if (!diffOp.Compute() || diffOp.Status != ExactMeshBoolean.BooleanStatus.Success)
            {
                survivors.Add(block);
                continue;
            }

            var diffMesh = diffOp.Result;
            if (useProvenance)
            {
                TagFreshGroups(diffMesh, diffOp.ResultProvenance, block.Mesh);
                if (diffOp.ResultProvenance != null)
                {
                    MeshAttributeTransfer.Transfer(diffOp, new AttributeTransferOptions
                    {
                        TransferUVs = true,
                        TransferNormals = false,
                        TransferColors = false
                    });
                }
                if (!diffMesh.HasVertexUVs)
                    SiegeArchitecture.ApplyBoxProjectedUVs(diffMesh);
            }
            else if (!diffMesh.HasTriangleGroups)
            {
                diffMesh.EnableTriangleGroups(WallBlock.GroupOldStone);
            }

            // 2. Exact Intersection: blasted-out stone chunk (skipped in headless balance runners)
            DMesh3? cutChunk = null;
            if (FractureVisualRubble)
            {
                var interOp = new ExactMeshBoolean(block.Mesh, activeCrater, ExactMeshBoolean.Operations.Intersection)
                {
                    TrackFaceProvenance = useProvenance,
                    PreserveTriangleGroups = !useProvenance
                };
                if (interOp.Compute() && interOp.Status == ExactMeshBoolean.BooleanStatus.Success && interOp.Result.TriangleCount > 0)
                {
                    cutChunk = interOp.Result;
                    if (useProvenance)
                    {
                        TagFreshGroups(cutChunk, interOp.ResultProvenance, block.Mesh);
                        if (interOp.ResultProvenance != null)
                        {
                            MeshAttributeTransfer.Transfer(interOp, new AttributeTransferOptions
                            {
                                TransferUVs = true,
                                TransferNormals = false,
                                TransferColors = false
                            });
                        }
                        if (!cutChunk.HasVertexUVs)
                            SiegeArchitecture.ApplyBoxProjectedUVs(cutChunk);
                    }
                    else if (!cutChunk.HasTriangleGroups)
                    {
                        cutChunk.EnableTriangleGroups(WallBlock.GroupFreshBreak);
                    }
                }
            }

            double afterVol = diffMesh.TriangleCount > 0
                ? Math.Max(0.0, MeshMeasurements.VolumeArea(diffMesh, diffMesh.TriangleIndices(), diffMesh.GetVertex).x)
                : 0.0;
            double delta = Math.Max(0.0, block.Volume - afterVol);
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
                var partEntries = new List<(DMesh3 Mesh, double Vol)>(parts.Count);
                double totalPartsVol = 0.0;
                foreach (var part in parts)
                {
                    double partVol = Math.Max(0.0, MeshMeasurements.VolumeArea(part, part.TriangleIndices(), part.GetVertex).x);
                    partEntries.Add((part, partVol));
                    if (partVol >= 0.08)
                        totalPartsVol += partVol;
                }
                int keptCount = partEntries.Count(p => p.Vol >= 0.08);
                double ShareIntactVolume(double partVol) =>
                    keptCount > 1 && totalPartsVol > 1e-6
                        ? block.IntactVolume * (partVol / totalPartsVol)
                        : block.IntactVolume;

                var severedTopples = new List<(DMesh3 Mesh, double Vol)>();
                var keptParts = new List<(DMesh3 Mesh, double Vol)>();
                bool hasSeveredUpper = false;

                if (block.IsTower && partEntries.Count >= 1)
                {
                    foreach (var (part, partVol) in partEntries)
                    {
                        if (partVol < 0.08)
                        {
                            var piece = BuildRubblePiece(part, false);
                            if (piece != null) rubble.Add(piece);
                            continue;
                        }
                        bool severedUpper = part.CachedBounds.Min.z > block.Bounds.Min.z + TowerSliceStep
                                         && partVol >= TowerMinVolumeAboveSlice;
                        if (severedUpper)
                        {
                            hasSeveredUpper = true;
                            severedTopples.Add((part, partVol));
                        }
                        else
                        {
                            keptParts.Add((part, partVol));
                        }
                    }

                    foreach (var (part, partVol) in severedTopples)
                    {
                        collapsedCount++;
                        breachedVol += partVol;
                        MeshMeasurements.MassProperties(part.Triangles(), part.GetVertex, out _, out Vector3d partCom, out _, bodyCoords: true);
                        Vector2d tipDir;
                        if (block.Stability is { TipDirection.LengthSquared: > 1e-6 } prevSt)
                        {
                            tipDir = prevSt.TipDirection.Normalized;
                        }
                        else
                        {
                            var towardCut = hitPoint.xy - partCom.xy;
                            tipDir = towardCut.LengthSquared > 1e-6
                                ? towardCut.Normalized
                                : (partCom.xy.LengthSquared > 1e-6 ? partCom.xy.Normalized : new Vector2d(1.0, 0.0));
                        }
                        double towerH = Math.Max(0.0, block.Bounds.Max.z - block.Bounds.Min.z);
                        var topplePiece = BuildRubblePiece(
                            part,
                            isCollapse: true,
                            toppleDir: new Vector3d(tipDir.x, tipDir.y, 0.0),
                            isTopple: true,
                            towerHeight: towerH,
                            isPlayerTriggered: isPlayerShot);
                        if (topplePiece != null) rubble.Add(topplePiece);
                    }

                    foreach (var (part, partVol) in keptParts)
                    {
                        bool stayTower = !hasSeveredUpper;
                        var newBlock = MakeBlock(localNextId++, part, stayTower, block.Course, block.Tier, block.Flank, block.IsBasalt, block.IsRepairPatch, stayTower ? block.IntactCrossSectionArea : 0.0, ShareIntactVolume(partVol));
                        newBlock.IsDamaged = true;
                        newBlock.SpatialTree = new DMeshAABBTree3(newBlock.Mesh, autoBuild: true);
                        addedBlocks.Add(newBlock);
                        survivors.Add(newBlock);
                    }
                }
                else
                {
                    foreach (var (part, partVol) in partEntries)
                    {
                        if (partVol < 0.08)
                        {
                            var piece = BuildRubblePiece(part, false);
                            if (piece != null) rubble.Add(piece);
                            continue;
                        }
                        var newBlock = MakeBlock(localNextId++, part, block.IsTower, block.Course, block.Tier, block.Flank, block.IsBasalt, block.IsRepairPatch, block.IntactCrossSectionArea, ShareIntactVolume(partVol));
                        newBlock.IsDamaged = true;
                        newBlock.SpatialTree = new DMeshAABBTree3(newBlock.Mesh, autoBuild: true);
                        addedBlocks.Add(newBlock);
                        survivors.Add(newBlock);
                    }
                }
            }

            // 5. Shatter blasted-out stone chunk into gap-free interlocking SolidFracture pieces
            if (cutChunk != null)
            {
                var shards = ShatterSolidFracture(cutChunk, hitPoint, radius, seed + block.Id * 31, maxCells: 5, isCollapse: false, DefaultFractureRoughness);
                rubble.AddRange(shards);
            }
            else if (!FractureVisualRubble && delta > 0.05)
            {
                EmitSyntheticRubble(rubble, hitPoint, delta, Math.Clamp((int)Math.Round(delta / 18.0), 1, 4), isCollapse: false);
            }
        }

        // 5b. Towers that topple: sweep horizontal cross-sections + foot check,
        //     and store live tipping stability on surviving damaged towers!
        var newlyAddedIds = new HashSet<int>(addedBlocks.Select(ab => ab.Id));
        var toppledTowers = new List<WallBlock>();
        foreach (var b in survivors)
        {
            if (!b.IsTower || !b.IsDamaged) continue;
            if (!newlyAddedIds.Contains(b.Id) && b.Stability != null) continue;
            var info = EvaluateTowerStability(b.Mesh, b.Id, b.IntactCrossSectionArea);
            b.Stability = info;
            if (info.IsUnstable)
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
                    towerHeight: info.TowerHeight,
                    isPlayerTriggered: isPlayerShot);
                if (topplePiece != null) rubble.Add(topplePiece);
            }
        }
        if (toppledTowers.Count > 0)
        {
            var toppleIds = new HashSet<int>(toppledTowers.Select(t => t.Id));
            survivors.RemoveAll(b => toppleIds.Contains(b.Id));
        }

        // 5c. Wall & gate structural collapse via OverhangAnalysis + ray-based MeshWallThickness
        var collapsedWalls = new List<WallBlock>();
        foreach (var b in survivors)
        {
            if (b.IsTower || !b.IsDamaged || !newlyAddedIds.Contains(b.Id)) continue;
            if (!ComputeDetailedStructuralMetrics && b.IntactVolume > 1e-3 && b.Volume >= b.IntactVolume * OverhangCollapseVolumeFraction)
                continue;
            double groundZ = heights.SampleHeight(b.Bounds.Center.x, b.Bounds.Center.y);
            var sInfo = EvaluateWallStructure(b.Mesh, b.Id, groundZ, b.IntactVolume, b.SpatialTree);
            b.StructuralInfo = sInfo;
            if (sInfo.ShouldCollapse)
            {
                collapsedWalls.Add(b);
                collapsedCount++;
                breachedVol += b.Volume;
                if (!removedIds.Contains(b.Id)) removedIds.Add(b.Id);
                addedBlocks.RemoveAll(ab => ab.Id == b.Id);
                int cells = b.Volume < 3.5 ? 2 : 3;
                if (FractureVisualRubble)
                    rubble.AddRange(ShatterSolidFracture(b.Mesh, b.Bounds.Center, Math.Max(2.0, b.Bounds.Diagonal.Length * 0.4), seed * 23 + b.Id, maxCells: cells, isCollapse: true, DefaultFractureRoughness));
                else
                    EmitSyntheticRubble(rubble, b.Bounds.Center, b.Volume, cells, isCollapse: true);
            }
        }
        if (collapsedWalls.Count > 0)
        {
            var colIds = new HashSet<int>(collapsedWalls.Select(w => w.Id));
            survivors.RemoveAll(b => colIds.Contains(b.Id));
        }

        CollapseUnsupportedBlocks(
            snapshot,
            survivors,
            removedIds,
            addedBlocks,
            rubble,
            heights,
            seed,
            forceSyntheticRubble: false,
            ref breachedVol,
            ref collapsedCount);

        return new WallImpactResult(hitPoint, removedIds, addedBlocks, rubble, breachedVol, collapsedCount, clock.Elapsed.TotalMilliseconds, snapVersion, isPlayerShot);
    }

    private void CollapseUnsupportedBlocks(
        List<WallBlock> snapshot,
        List<WallBlock> survivors,
        List<int> removedIds,
        List<WallBlock> addedBlocks,
        List<RubblePiece> rubble,
        TerrainHeightSnapshot heights,
        int seed,
        bool forceSyntheticRubble,
        ref double breachedVol,
        ref int collapsedCount)
    {
        // 6. Structural support BFS: only evaluate blocks in tiers actually struck by this crater,
        //    and ground-check using the footprint corners + center so cliff-anchored towers stay solid.
        if (removedIds.Count == 0)
            return;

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
            double maxG = heights.SampleHeight(b.Bounds.Center.x, b.Bounds.Center.y);
            maxG = Math.Max(maxG, heights.SampleHeight(b.Bounds.Min.x, b.Bounds.Min.y));
            maxG = Math.Max(maxG, heights.SampleHeight(b.Bounds.Max.x, b.Bounds.Min.y));
            maxG = Math.Max(maxG, heights.SampleHeight(b.Bounds.Min.x, b.Bounds.Max.y));
            maxG = Math.Max(maxG, heights.SampleHeight(b.Bounds.Max.x, b.Bounds.Max.y));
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
            if (forceSyntheticRubble || !FractureVisualRubble)
            {
                EmitSyntheticRubble(rubble, c.Bounds.Center, c.Volume, cellCount, isCollapse: true);
            }
            else
            {
                var collapsedMesh = new DMesh3(c.Mesh);
                if (cellCount == 1)
                {
                    var p = BuildRubblePiece(collapsedMesh, true);
                    if (p != null) rubble.Add(p);
                }
                else
                {
                    rubble.AddRange(ShatterSolidFracture(collapsedMesh, c.Bounds.Center, c.Bounds.Diagonal.Length * 0.5, seed * 17 + c.Id, maxCells: cellCount, isCollapse: true, DefaultFractureRoughness));
                }
            }
        }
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
                if (nb.Stability is { } st)
                    nb.Stability = st with { BlockId = nb.Id };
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

    public WallImpactResult ApplyImpact(Vector3d hitPoint, double radius, int seed, SiegeTerrain terrain, bool isPlayerShot = false)
    {
        lock (impactLock)
        {
            var result = ComputeImpact(hitPoint, radius, seed, terrain, isPlayerShot);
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
            var sub = DSubmesh3.QuickSubmesh(mesh, cc.Components[i].Indices);
            if (sub.TriangleCount > 0)
            {
                if (!sub.HasTriangleGroups)
                    sub.EnableTriangleGroups(WallBlock.GroupOldStone);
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
    /// Computes tower stability by sweeping horizontal cross-sections from Min.z + 0.75 m to Max.z - 1.0 m
    /// in 0.75 m steps (skipping heights with less than 20 m^3 above) alongside the original buried-foot check.
    /// A tower falls if at any height the center of mass above lies outside the cut's 2D convex hull, or if the
    /// cut area drops below <see cref="TowerMinCrossSectionFraction"/> (35%) of the intact cross-section.
    /// </summary>
    public static TowerStabilityInfo EvaluateTowerStability(DMesh3 mesh, int blockId, double intactCrossSectionArea = 0.0)
    {
        var bounds = mesh.CachedBounds;
        double height = Math.Max(0.0, bounds.Max.z - bounds.Min.z);
        if (mesh.TriangleCount < 4)
            return new TowerStabilityInfo(blockId, Vector3d.Zero, Vector2d.Zero, new Vector2d(1.0, 0.0), -1.0, 1.0, true, height);

        MeshMeasurements.MassProperties(mesh.Triangles(), mesh.GetVertex, out double volume, out Vector3d centerOfMass, out _, bodyCoords: true);
        if (volume <= 0.05 || !double.IsFinite(volume) || !double.IsFinite(centerOfMass.x) || !double.IsFinite(centerOfMass.y))
            return new TowerStabilityInfo(blockId, centerOfMass, Vector2d.Zero, new Vector2d(1.0, 0.0), -1.0, 1.0, true, height);

        // Keep the original foot check (lowest 0.70 m).
        double baseCutZ = bounds.Min.z + 0.70;
        var supportPts = new List<Vector2d>();
        foreach (int vid in mesh.VertexIndices())
        {
            var v = mesh.GetVertex(vid);
            if (v.z <= baseCutZ)
                supportPts.Add(new Vector2d(v.x, v.y));
        }

        var footHull = ComputeConvexHull2D(supportPts);
        Vector2d footCentroid = ComputePolygonCentroid(footHull, supportPts);
        ComputeHullMargin(footHull, centerOfMass.xy, out double footMargin, out Vector2d footWeakOutward);
        bool footUnstable = footHull.Count < 3 || footMargin < -0.05;
        Vector2d footLean = centerOfMass.xy - footCentroid;
        double footStress = footUnstable
            ? 1.0
            : (footMargin > 1e-6 ? Math.Clamp(footLean.Length / (footLean.Length + footMargin), 0.0, 0.99) : 1.0);

        // Pre-extract triangles once for fast repeated slicing.
        var tris = new (Vector3d V0, Vector3d V1, Vector3d V2, double MinZ, double MaxZ)[mesh.TriangleCount];
        int ti = 0;
        Vector3d a = Vector3d.Zero, b = Vector3d.Zero, c = Vector3d.Zero;
        foreach (int tid in mesh.TriangleIndices())
        {
            mesh.GetTriVertices(tid, ref a, ref b, ref c);
            double minZ = Math.Min(a.z, Math.Min(b.z, c.z));
            double maxZ = Math.Max(a.z, Math.Max(b.z, c.z));
            tris[ti++] = (a, b, c, minZ, maxZ);
        }

        double ox = bounds.Center.x;
        double oy = bounds.Center.y;
        double maxObservedCutArea = 0.0;
        var slices = new List<(double H, double CutArea, Vector2d CutCentroid, Vector3d ComAbove, double Margin, Vector2d WeakOutward, int HullCount)>();
        var cutPts = new List<Vector2d>(64);

        double startH = bounds.Min.z + TowerSliceStep;
        double endH = bounds.Max.z - 1.0 + 1e-9;

        for (double h = startH; h <= endH; h += TowerSliceStep)
        {
            var p0 = new Vector3d(ox, oy, h);
            double vol6 = 0.0;
            double mx24 = 0.0, my24 = 0.0, mz24 = 0.0;
            double cutArea2 = 0.0, cutMx = 0.0, cutMy = 0.0;
            cutPts.Clear();

            void AddTet(in Vector3d va, in Vector3d vb, in Vector3d vc)
            {
                double rax = va.x - ox, ray = va.y - oy, raz = va.z - h;
                double rbx = vb.x - ox, rby = vb.y - oy, rbz = vb.z - h;
                double rcx = vc.x - ox, rcy = vc.y - oy, rcz = vc.z - h;
                double cx = rby * rcz - rbz * rcy;
                double cy = rbz * rcx - rbx * rcz;
                double cz = rbx * rcy - rby * rcx;
                double v6 = rax * cx + ray * cy + raz * cz;
                vol6 += v6;
                mx24 += v6 * (rax + rbx + rcx);
                my24 += v6 * (ray + rby + rcy);
                mz24 += v6 * (raz + rbz + rcz);
            }

            void AddCutSeg(in Vector3d sA, in Vector3d sB)
            {
                double qax = sA.x - ox, qay = sA.y - oy;
                double qbx = sB.x - ox, qby = sB.y - oy;
                double cr = qax * qby - qay * qbx;
                cutArea2 += cr;
                cutMx += cr * (qax + qbx);
                cutMy += cr * (qay + qby);
                double dx = qbx - qax, dy = qby - qay;
                if (dx * dx + dy * dy > 1e-12)
                {
                    cutPts.Add(new Vector2d(sA.x, sA.y));
                    cutPts.Add(new Vector2d(sB.x, sB.y));
                }
            }

            for (int i = 0; i < ti; i++)
            {
                ref readonly var tri = ref tris[i];
                if (tri.MaxZ <= h) continue;
                if (tri.MinZ >= h)
                {
                    AddTet(tri.V0, tri.V1, tri.V2);
                    continue;
                }

                double d0 = tri.V0.z - h;
                double d1 = tri.V1.z - h;
                double d2 = tri.V2.z - h;
                bool ab0 = d0 > 0.0, ab1 = d1 > 0.0, ab2 = d2 > 0.0;
                int aboveCount = (ab0 ? 1 : 0) + (ab1 ? 1 : 0) + (ab2 ? 1 : 0);
                if (aboveCount == 0) continue;

                // Cyclically rotate so above vertex(es) come first while preserving outward winding.
                Vector3d v0, v1, v2;
                double z0, z1, z2;
                if (aboveCount == 1)
                {
                    if (ab0) { v0 = tri.V0; v1 = tri.V1; v2 = tri.V2; z0 = d0; z1 = d1; z2 = d2; }
                    else if (ab1) { v0 = tri.V1; v1 = tri.V2; v2 = tri.V0; z0 = d1; z1 = d2; z2 = d0; }
                    else { v0 = tri.V2; v1 = tri.V0; v2 = tri.V1; z0 = d2; z1 = d0; z2 = d1; }

                    double t01 = z0 / (z0 - z1);
                    double t02 = z0 / (z0 - z2);
                    var p01 = new Vector3d(v0.x + (v1.x - v0.x) * t01, v0.y + (v1.y - v0.y) * t01, h);
                    var p02 = new Vector3d(v0.x + (v2.x - v0.x) * t02, v0.y + (v2.y - v0.y) * t02, h);
                    AddTet(v0, p01, p02);
                    AddCutSeg(p01, p02);
                }
                else // aboveCount == 2
                {
                    if (!ab2) { v0 = tri.V0; v1 = tri.V1; v2 = tri.V2; z0 = d0; z1 = d1; z2 = d2; }
                    else if (!ab0) { v0 = tri.V1; v1 = tri.V2; v2 = tri.V0; z0 = d1; z1 = d2; z2 = d0; }
                    else { v0 = tri.V2; v1 = tri.V0; v2 = tri.V1; z0 = d2; z1 = d0; z2 = d1; }

                    double t12 = z1 / (z1 - z2);
                    double t02 = z0 / (z0 - z2);
                    var p12 = new Vector3d(v1.x + (v2.x - v1.x) * t12, v1.y + (v2.y - v1.y) * t12, h);
                    var p02 = new Vector3d(v0.x + (v2.x - v0.x) * t02, v0.y + (v2.y - v0.y) * t02, h);
                    AddTet(v0, v1, p12);
                    AddTet(v0, p12, p02);
                    AddCutSeg(p12, p02);
                }
            }

            double volAbove = vol6 / 6.0;
            if (volAbove < TowerMinVolumeAboveSlice || !double.IsFinite(volAbove))
                continue;

            double inv24V = 1.0 / (4.0 * vol6);
            var comAbove = new Vector3d(p0.x + mx24 * inv24V, p0.y + my24 * inv24V, p0.z + mz24 * inv24V);
            double cutArea = 0.5 * cutArea2;
            var cutCentroid = cutArea > 1e-6
                ? new Vector2d(ox + cutMx / (6.0 * cutArea), oy + cutMy / (6.0 * cutArea))
                : new Vector2d(ox, oy);

            var hull = ComputeConvexHull2D(cutPts);
            double sliceMargin;
            Vector2d sliceWeakOutward;
            if (hull.Count < 3 || cutArea <= 1e-6)
            {
                sliceMargin = -1.0;
                sliceWeakOutward = Vector2d.Zero;
            }
            else
            {
                ComputeHullMargin(hull, comAbove.xy, out sliceMargin, out sliceWeakOutward);
            }

            if (cutArea > maxObservedCutArea) maxObservedCutArea = cutArea;
            slices.Add((h, cutArea, cutCentroid, comAbove, sliceMargin, sliceWeakOutward, hull.Count));
        }

        double refArea = intactCrossSectionArea > 1e-6 ? intactCrossSectionArea : maxObservedCutArea;
        bool hasWeakest = false;
        bool weakestUnstable = false;
        double weakestCutArea = double.PositiveInfinity;
        double weakestMargin = double.PositiveInfinity;
        double weakestLostFraction = 0.0;
        double weakestStress = 0.0;
        double weakestH = 0.0;
        Vector2d weakestCentroid = Vector2d.Zero;
        Vector3d weakestCom = centerOfMass;
        Vector2d weakestOutward = Vector2d.Zero;

        foreach (var s in slices)
        {
            bool comOutside = s.HullCount < 3 || s.Margin < -0.01;
            bool areaTooSmall = refArea > 1e-6 && s.CutArea < refArea * TowerMinCrossSectionFraction;
            bool sliceUnstable = comOutside || areaTooSmall;
            double lostFraction = refArea > 1e-6 ? Math.Clamp(1.0 - s.CutArea / refArea, 0.0, 1.0) : 0.0;
            double areaStress = Math.Clamp(lostFraction / (1.0 - TowerMinCrossSectionFraction), 0.0, 1.0);
            Vector2d lean = s.ComAbove.xy - s.CutCentroid;
            double marginStress = comOutside
                ? 1.0
                : (s.Margin > 1e-6 ? Math.Clamp(lean.Length / (lean.Length + s.Margin), 0.0, 0.99) : 1.0);
            double sliceStress = sliceUnstable ? 1.0 : Math.Clamp(Math.Max(areaStress, marginStress), 0.0, 0.99);

            bool better;
            if (!hasWeakest)
            {
                better = true;
            }
            else if (sliceUnstable != weakestUnstable)
            {
                better = sliceUnstable;
            }
            else if (Math.Abs(s.CutArea - weakestCutArea) > 0.05)
            {
                better = s.CutArea < weakestCutArea;
            }
            else if (Math.Abs(s.Margin - weakestMargin) > 1e-4)
            {
                better = s.Margin < weakestMargin;
            }
            else
            {
                better = s.H < weakestH;
            }

            if (better)
            {
                hasWeakest = true;
                weakestUnstable = sliceUnstable;
                weakestCutArea = s.CutArea;
                weakestMargin = s.Margin;
                weakestLostFraction = lostFraction;
                weakestStress = sliceStress;
                weakestH = s.H;
                weakestCentroid = s.CutCentroid;
                weakestCom = s.ComAbove;
                weakestOutward = s.WeakOutward;
            }
        }

        bool unstable = (hasWeakest && weakestUnstable) || footUnstable;
        bool useSlice = hasWeakest
            && (weakestUnstable || !footUnstable)
            && !(!weakestUnstable && weakestLostFraction < 0.01 && footStress > weakestStress);

        if (useSlice)
        {
            var lean = weakestCom.xy - weakestCentroid;
            Vector2d tipDirection = lean.LengthSquared > 1e-8
                ? lean.Normalized
                : (weakestOutward.LengthSquared > 1e-6
                    ? weakestOutward
                    : (weakestCom.xy.LengthSquared > 1e-6 ? weakestCom.xy.Normalized : new Vector2d(1.0, 0.0)));
            double stress = unstable ? 1.0 : Math.Clamp(Math.Max(weakestStress, footStress), 0.0, 0.99);
            double margin = Math.Min(weakestMargin, footMargin);
            return new TowerStabilityInfo(blockId, weakestCom, weakestCentroid, tipDirection, margin, stress, unstable, height);
        }
        else
        {
            Vector2d tipDirection = footLean.LengthSquared > 1e-8
                ? footLean.Normalized
                : (footWeakOutward.LengthSquared > 1e-6
                    ? footWeakOutward
                    : (centerOfMass.xy.LengthSquared > 1e-6 ? centerOfMass.xy.Normalized : new Vector2d(1.0, 0.0)));
            double stress = unstable ? 1.0 : footStress;
            return new TowerStabilityInfo(blockId, centerOfMass, footCentroid, tipDirection, footMargin, stress, unstable, height);
        }
    }

    private static Vector2d ComputePolygonCentroid(List<Vector2d> hull, List<Vector2d> fallbackPts)
    {
        if (hull.Count >= 3)
        {
            double a2 = 0.0, cx = 0.0, cy = 0.0;
            for (int i = 0; i < hull.Count; i++)
            {
                var p0 = hull[i];
                var p1 = hull[(i + 1) % hull.Count];
                double cr = p0.x * p1.y - p0.y * p1.x;
                a2 += cr;
                cx += cr * (p0.x + p1.x);
                cy += cr * (p0.y + p1.y);
            }
            if (Math.Abs(a2) > 1e-9)
                return new Vector2d(cx / (3.0 * a2), cy / (3.0 * a2));
        }
        if (hull.Count > 0)
            return hull.Aggregate(Vector2d.Zero, (acc, p) => acc + p) / hull.Count;
        return fallbackPts.Count > 0
            ? fallbackPts.Aggregate(Vector2d.Zero, (acc, p) => acc + p) / fallbackPts.Count
            : Vector2d.Zero;
    }

    private static void ComputeHullMargin(List<Vector2d> hull, Vector2d pt, out double minMargin, out Vector2d weakOutward)
    {
        minMargin = double.PositiveInfinity;
        weakOutward = Vector2d.Zero;
        if (hull.Count < 3)
        {
            minMargin = -1.0;
            return;
        }
        for (int i = 0; i < hull.Count; i++)
        {
            var p0 = hull[i];
            var p1 = hull[(i + 1) % hull.Count];
            var e = p1 - p0;
            double len = e.Length;
            if (len < 1e-9) continue;
            // Signed distance inside CCW edge (positive = inside)
            double side = (e.x * (pt.y - p0.y) - e.y * (pt.x - p0.x)) / len;
            if (side < minMargin)
            {
                minMargin = side;
                // Outward normal of CCW edge (p0 -> p1) is (e.y, -e.x) / len
                weakOutward = new Vector2d(e.y / len, -e.x / len);
            }
        }
    }

    public static bool CheckTowerStability(DMesh3 mesh, out double volume, out Vector3d centerOfMass, out Vector2d toppleDir)
    {
        var info = EvaluateTowerStability(mesh, 0);
        if (mesh.TriangleCount >= 4)
            MeshMeasurements.MassProperties(mesh.Triangles(), mesh.GetVertex, out volume, out centerOfMass, out _, bodyCoords: true);
        else
        {
            volume = 0.0;
            centerOfMass = Vector3d.Zero;
        }
        toppleDir = info.IsUnstable ? info.TipDirection : Vector2d.Zero;
        return !info.IsUnstable;
    }

    /// <summary>
    /// Evaluates structural integrity of a damaged non-tower wall or gate block using
    /// geometry3Sharp's OverhangAnalysis and fast ray-based MeshWallThickness.
    /// </summary>
    public static WallStructuralInfo EvaluateWallStructure(
        DMesh3 mesh,
        int blockId,
        double groundZ,
        double intactVolume,
        DMeshAABBTree3? spatialTree = null)
    {
        if (mesh.TriangleCount < 4)
            return new WallStructuralInfo(blockId, 0.0, 0, 0.0, 0.0, false, Vector3d.AxisX);

        double curVol = Math.Max(0.0, MeshMeasurements.VolumeArea(mesh, mesh.TriangleIndices(), mesh.GetVertex).x);
        double refVol = intactVolume > 1e-3 ? intactVolume : curVol;
        var center = mesh.CachedBounds.Center;
        var collapseDir = center.xy.LengthSquared > 1e-4
            ? new Vector3d(center.x, center.y, 0.0).Normalized
            : new Vector3d(1.0, 0.0, 0.0);

        double overhangFraction = 0.0;
        int unsupportedMinimaCount = 0;
        bool severeOverhang = false;
        var oa = new OverhangAnalysis(mesh)
        {
            BuildDirection = Vector3d.AxisZ,
            MaxOverhangDegrees = 55.0,
            BuildPlateHeight = groundZ + 0.6
        };
        if (oa.Compute() == OverhangAnalysisStatus.Success)
        {
            overhangFraction = oa.OverhangFraction;
            unsupportedMinimaCount = oa.UnsupportedMinima.Count;
            bool hasHighMinimum = oa.UnsupportedMinima.Any(m => m.Height > groundZ + 2.2);
            bool hasHighIsland = oa.OverhangIslands.Any(i => i.MinHeight > groundZ + 2.2 && i.Area > 4.0);
            severeOverhang = curVol < refVol * OverhangCollapseVolumeFraction &&
                ((overhangFraction > 0.28 && hasHighMinimum) ||
                 (overhangFraction > 0.16 && hasHighIsland));
        }

        double minThickness = double.PositiveInfinity;
        double thinFraction = 0.0;
        bool criticallyThin = false;
        var wt = new MeshWallThickness(mesh)
        {
            Spatial = spatialTree,
            Method = MeshWallThickness.Methods.Ray,
            ComputeVertices = false,
            ComputeTriangles = true
        };
        if (wt.Compute() && wt.TriangleThickness != null)
        {
            double totalArea = 0.0;
            double thinArea = 0.0;
            foreach (int tid in mesh.TriangleIndices())
            {
                if (tid >= wt.TriangleThickness.Length) continue;
                double t = wt.TriangleThickness[tid];
                if (!double.IsFinite(t) || t < 0.0) continue;
                double area = mesh.GetTriArea(tid);
                totalArea += area;
                if (t < minThickness) minThickness = t;
                if (t < 1.2) thinArea += area;
            }
            if (totalArea > 1e-6)
                thinFraction = thinArea / totalArea;
            criticallyThin = thinFraction > 0.45 && curVol < refVol * 0.58;
        }

        if (!double.IsFinite(minThickness)) minThickness = 0.0;
        bool shouldCollapse = refVol > 1e-3 && (severeOverhang || criticallyThin);
        return new WallStructuralInfo(blockId, overhangFraction, unsupportedMinimaCount, minThickness, thinFraction, shouldCollapse, collapseDir);
    }

    internal static List<Vector2d> ComputeConvexHull2D(List<Vector2d> pts)
    {
        if (pts.Count <= 1) return pts;
        var finite = new List<Vector2d>(pts.Count);
        foreach (var p in pts)
            if (p.IsFinite)
                finite.Add(p);
        if (finite.Count <= 2) return finite;

        var hull = new ConvexHull2(finite, 1e-9, QueryNumberType.QT_DOUBLE);
        if (hull.Dimension == 2)
        {
            var poly = hull.GetHullPolygon();
            if (poly.IsClockwise) poly.Reverse();
            return new List<Vector2d>(poly.Vertices);
        }

        // Degenerate 0D/1D fallback: deduplicated sorted points
        var sorted = finite.OrderBy(p => p.x).ThenBy(p => p.y).ToList();
        var unique = new List<Vector2d>(sorted.Count);
        foreach (var p in sorted)
            if (unique.Count == 0 || unique[^1].DistanceSquared(p) > 1e-6)
                unique.Add(p);
        return unique;
    }

    private static RubblePiece? BuildRubblePiece(DMesh3 solid, bool isCollapse, Vector3d toppleDir = default, bool isTopple = false, double towerHeight = 0.0, bool isPlayerTriggered = false)
    {
        var centered = new DMesh3(solid);
        centered.CompactInPlace();
        if (centered.TriangleCount < 4) return null;
        double vol = MeshMeasurements.VolumeArea(centered, centered.TriangleIndices(), centered.GetVertex).x;
        if (vol < 0.015 || !double.IsFinite(vol)) return null;

        var verts = centered.Vertices().ToList();
        var centroid = verts.Aggregate(Vector3d.Zero, (a, v) => a + v) / verts.Count;

        // Re-center mesh around its centroid for clean Godot RigidBody3D inertia
        foreach (int vid in centered.VertexIndices())
            centered.SetVertex(vid, centered.GetVertex(vid) - centroid);

        var hull = new ConvexHull3(centered.Vertices().ToList());
        var hullVerts = hull.Compute() && hull.Result.VertexCount >= 4
            ? hull.Result.Vertices().ToArray()
            : centered.Vertices().ToArray();

        if (hullVerts.Length < 4) return null;

        IReadOnlyList<Vector3d[]>? subHulls = null;
        if (isCollapse && !isTopple && vol > 18.0 && solid.TriangleCount >= 24)
        {
            var decomp = new MeshConvexDecomposition(centered)
            {
                MaxHulls = 4,
                MaxDepth = 4,
                ConcavityThreshold = 0.08,
                EmitParts = false,
                MaxThreads = 1
            };
            if ((decomp.Compute() || decomp.Pieces.Count > 1) && decomp.Pieces.Count > 1)
            {
                var list = new List<Vector3d[]>(decomp.Pieces.Count);
                foreach (var p in decomp.Pieces)
                {
                    if (p.Hull != null && p.Hull.VertexCount >= 4)
                        list.Add(p.Hull.Vertices().ToArray());
                }
                if (list.Count > 1) subHulls = list;
            }
        }

        return new RubblePiece(centered, centroid, hullVerts, vol, isCollapse, toppleDir, isTopple, towerHeight, isPlayerTriggered, subHulls);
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
        SiegeArchitecture.ApplyBoxProjectedUVs(mesh);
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
        SiegeArchitecture.ApplyBoxProjectedUVs(mesh);
        return mesh;
    }

    /// <summary>Closed outward-oriented tapered buttress plug (wider battered base, sloped crest) for scarred wall repairs.</summary>
    public static DMesh3 CreateButtressPatch(Vector2d centerXY, Vector2d tangentXY, Vector2d radialXY, double halfTangent, double halfRadial, double z0, double z1, int group)
    {
        var tx = tangentXY.Normalized;
        var ry = radialXY.Normalized;
        Vector3d Pt(double t, double r, double z) =>
            new(centerXY.x + tx.x * t + ry.x * r, centerXY.y + tx.y * t + ry.y * r, z);

        double bt = halfTangent * 1.04, br = halfRadial * 1.24;
        double tt = halfTangent * 0.96, tr = halfRadial * 0.84;

        var mesh = new DMesh3();
        mesh.EnableTriangleGroups(group);
        int b0 = mesh.AppendVertex(Pt(-bt, -br, z0));
        int b1 = mesh.AppendVertex(Pt( bt, -br, z0));
        int b2 = mesh.AppendVertex(Pt( bt,  br, z0));
        int b3 = mesh.AppendVertex(Pt(-bt,  br, z0));
        int t0 = mesh.AppendVertex(Pt(-tt, -tr, z1));
        int t1 = mesh.AppendVertex(Pt( tt, -tr, z1));
        int t2 = mesh.AppendVertex(Pt( tt,  tr, z1));
        int t3 = mesh.AppendVertex(Pt(-tt,  tr, z1));

        // Bottom (CCW from below -> outward -Z)
        mesh.AppendTriangle(b0, b3, b2, group);
        mesh.AppendTriangle(b0, b2, b1, group);
        // Top (CCW from above -> outward +Z)
        mesh.AppendTriangle(t0, t1, t2, group);
        mesh.AppendTriangle(t0, t2, t3, group);
        // 4 sloped sides
        mesh.AppendTriangle(b0, b1, t1, group);
        mesh.AppendTriangle(b0, t1, t0, group);
        mesh.AppendTriangle(b1, b2, t2, group);
        mesh.AppendTriangle(b1, t2, t1, group);
        mesh.AppendTriangle(b2, b3, t3, group);
        mesh.AppendTriangle(b2, t3, t2, group);
        mesh.AppendTriangle(b3, b0, t0, group);
        mesh.AppendTriangle(b3, t0, t3, group);

        if (MeshMeasurements.VolumeArea(mesh, mesh.TriangleIndices(), mesh.GetVertex).x < 0)
            mesh.ReverseOrientation();
        mesh.CompactInPlace();
        SiegeArchitecture.ApplyBoxProjectedUVs(mesh);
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
        mesh.EnableTriangleGroups(WallBlock.GroupFreshBreak);
        foreach (int t in mesh.TriangleIndices())
            mesh.SetTriangleGroup(t, WallBlock.GroupFreshBreak);
        return mesh;
    }

    /// <summary>
    /// Builds a closed outward-oriented swept tunnel solid using ExactMeshSweptVolume,
    /// tagged with GroupFreshBreak for clean interior masonry shading on ram/sapper breaches.
    /// </summary>
    public static DMesh3? CreateSweptTunnelSolid(Vector3d start, Vector3d end, double halfWidth, double halfHeight)
    {
        var delta = end - start;
        if (delta.Length < 0.25 || !start.IsFinite || !end.IsFinite) return null;

        var radial = new Vector2d(delta.x, delta.y);
        if (radial.LengthSquared < 1e-6) radial = new Vector2d(1.0, 0.0);
        else radial.Normalize();
        var tangent = new Vector2d(-radial.y, radial.x);

        var tool = CreateOrientedBox(Vector2d.Zero, tangent, radial, halfWidth, 0.6, -halfHeight, halfHeight);
        tool.EnableTriangleGroups(WallBlock.GroupFreshBreak);
        foreach (int t in tool.TriangleIndices())
            tool.SetTriangleGroup(t, WallBlock.GroupFreshBreak);

        var sweep = new ExactMeshSweptVolume(tool, new[] { start, end })
        {
            SafeRounding = true,
            SimplifyFlatRegions = true
        };
        if (!sweep.Compute() || sweep.Status != SweepStatus.Success || sweep.Result == null || sweep.Result.TriangleCount < 4)
            return null;
        var res = sweep.Result;
        res.EnableTriangleGroups(WallBlock.GroupFreshBreak);
        foreach (int t in res.TriangleIndices())
            res.SetTriangleGroup(t, WallBlock.GroupFreshBreak);
        if (MeshMeasurements.VolumeArea(res, res.TriangleIndices(), res.GetVertex).x < 0)
            res.ReverseOrientation();
        return res;
    }

    /// <summary>
    /// Batched 3D ray-occlusion check against exact wall DMeshAABBTree3 structures using MeshBatchQueries.IntersectBatch.
    /// Returns one boolean per segment (true = blocked by masonry between From and To).
    /// </summary>
    public bool[] BatchLineOfSightBlocked3D(IReadOnlyList<(Vector3d From, Vector3d To)> segments)
    {
        var blocked = new bool[segments.Count];
        if (segments.Count == 0) return blocked;

        List<(AxisAlignedBox3d Bounds, DMeshAABBTree3 Tree)> trees;
        lock (sync)
        {
            trees = new List<(AxisAlignedBox3d, DMeshAABBTree3)>(blocks.Count);
            foreach (var b in blocks)
            {
                b.SpatialTree ??= new DMeshAABBTree3(b.Mesh, autoBuild: true);
                trees.Add((b.Bounds, b.SpatialTree));
            }
        }
        if (trees.Count == 0) return blocked;

        var segDirs = new Vector3d[segments.Count];
        var segLens = new double[segments.Count];
        var segBoxes = new AxisAlignedBox3d[segments.Count];
        for (int i = 0; i < segments.Count; i++)
        {
            var delta = segments[i].To - segments[i].From;
            double len = delta.Length;
            segLens[i] = len;
            segDirs[i] = len > 1e-6 ? delta / len : Vector3d.AxisZ;
            var box = new AxisAlignedBox3d(segments[i].From, segments[i].To);
            box.Expand(0.1);
            segBoxes[i] = box;
        }

        var rayIdxList = new List<int>();
        var raysList = new List<Ray3d>();
        foreach (var (bounds, tree) in trees)
        {
            rayIdxList.Clear();
            raysList.Clear();
            double maxLen = 0.0;
            for (int i = 0; i < segments.Count; i++)
            {
                if (blocked[i] || segLens[i] <= 0.5) continue;
                if (!bounds.Intersects(segBoxes[i])) continue;
                rayIdxList.Add(i);
                raysList.Add(new Ray3d(segments[i].From, segDirs[i]));
                if (segLens[i] > maxLen) maxLen = segLens[i];
            }
            if (raysList.Count == 0) continue;

            var rays = raysList.ToArray();
            var hits = new RayHit[rays.Length];
            var status = MeshBatchQueries.IntersectBatch(
                tree,
                rays,
                hits,
                options: new BatchOptions { Parallel = false, SortForCoherence = false, MaxDistance = maxLen });
            if (status != BatchStatus.Ok) continue;

            for (int k = 0; k < hits.Length; k++)
            {
                int si = rayIdxList[k];
                if (hits[k].Triangle != DMesh3.InvalidID && hits[k].T > 0.25 && hits[k].T < segLens[si] - 0.25)
                    blocked[si] = true;
            }
        }
        return blocked;
    }

    /// <summary>
    /// Sweeps a low-poly sphere/octahedron projectile solid from <paramref name="from"/> to <paramref name="to"/>
    /// against exact wall meshes using MeshSweepCollision. Returns the earliest collision TOI in [0, 1], or null.
    /// </summary>
    public (double TimeOfImpact, Vector3d ImpactPoint, int BlockId)? SweepSphereAgainstWalls(Vector3d from, Vector3d to, double radius)
    {
        var translation = to - from;
        if (translation.Length < 0.05 || radius <= 0.01) return null;

        var segBox = new AxisAlignedBox3d(from, to);
        segBox.Expand(radius + 0.1);

        List<(int Id, DMesh3 Mesh)> candidates;
        lock (sync)
        {
            candidates = blocks
                .Where(b => b.Bounds.Intersects(segBox))
                .Select(b => (b.Id, new DMesh3(b.Mesh)))
                .ToList();
        }
        if (candidates.Count == 0) return null;

        // Compact closed octahedron proxy (6 vertices, 8 triangles) for fast deterministic continuous collision
        var proxy = CreateOctahedronProxy(from, radius);
        double bestT = double.PositiveInfinity;
        int bestBlock = -1;

        foreach (var (id, wallMesh) in candidates)
        {
            var sweep = new MeshSweepCollision(proxy, translation, wallMesh)
            {
                SubSteps = 2,
                Parallel = false
            };
            var st = sweep.Compute();
            if (st == MeshSweepStatus.Collision && double.IsFinite(sweep.EarliestTimeOfImpact))
            {
                double t = Math.Clamp(sweep.EarliestTimeOfImpact, 0.0, 1.0);
                if (t < bestT)
                {
                    bestT = t;
                    bestBlock = id;
                }
            }
        }

        if (bestBlock < 0) return null;
        return (bestT, from + translation * bestT, bestBlock);
    }

    private static DMesh3 CreateOctahedronProxy(Vector3d center, double r)
    {
        var m = new DMesh3();
        int px = m.AppendVertex(center + new Vector3d(r, 0, 0));
        int nx = m.AppendVertex(center + new Vector3d(-r, 0, 0));
        int py = m.AppendVertex(center + new Vector3d(0, r, 0));
        int ny = m.AppendVertex(center + new Vector3d(0, -r, 0));
        int pz = m.AppendVertex(center + new Vector3d(0, 0, r));
        int nz = m.AppendVertex(center + new Vector3d(0, 0, -r));
        m.AppendTriangle(px, py, pz);
        m.AppendTriangle(py, nx, pz);
        m.AppendTriangle(nx, ny, pz);
        m.AppendTriangle(ny, px, pz);
        m.AppendTriangle(py, px, nz);
        m.AppendTriangle(nx, py, nz);
        m.AppendTriangle(ny, nx, nz);
        m.AppendTriangle(px, ny, nz);
        if (MeshMeasurements.VolumeArea(m, m.TriangleIndices(), m.GetVertex).x < 0)
            m.ReverseOrientation();
        return m;
    }
}
