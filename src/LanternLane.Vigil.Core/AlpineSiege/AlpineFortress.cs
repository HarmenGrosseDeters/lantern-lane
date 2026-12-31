using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Core.AlpineSiege;

public enum AlpineBridgeState { Intact = 0, Dropping = 1, Collapsed = 2 }

public sealed class AlpineBridge
{
    public required AlpineBridgeSpec Spec;
    public AlpineBridgeState State { get; set; } = AlpineBridgeState.Intact;
    public double DropAngle { get; set; } // 0 = horizontal intact, PI/2 = fully dropped
    public double Cooldown { get; set; }
    public double RebuildCost { get; set; } = 32.0;

    public bool IsWalkable => State == AlpineBridgeState.Intact;

    public bool ContainsXY(double x, double y, double pad = 0.5) =>
        Math.Abs(x - Spec.CenterX) <= Spec.HalfWidth + pad &&
        y >= Spec.SouthY - pad &&
        y <= Spec.NorthY + pad;
}

public sealed class AlpineWallBlock
{
    public int Id { get; init; }
    public required DMesh3 Mesh { get; set; }
    public AxisAlignedBox3d Bounds { get; set; }
    public DMeshAABBTree3? SpatialTree { get; set; }
    public double Volume { get; set; }
    public double IntactVolume { get; set; }
    public int Tier { get; init; }
    public int Side { get; init; } // 0 = West, 1 = East, -1 = Center
    public bool IsGate { get; init; }
    public bool IsBastion { get; init; }
    public double FractureStress { get; set; } // Accumulated from enemy catapult chipping
    public double MaxHp { get; set; } = 100.0;
    public WallStructuralInfo? StructuralInfo { get; set; }
}

public sealed record AlpineBreachResult(
    int BlockId,
    double BreachedVolume,
    bool Collapsed,
    IReadOnlyList<RubblePiece> Rubble,
    IReadOnlyList<int> RemovedIds,
    IReadOnlyList<AlpineWallBlock> AddedBlocks);

/// <summary>
/// Precious alpine fortress masonry (zero player self-demolition API) plus two collapsible
/// gorge viaduct bridges spanning the 44 m chasm. Enemy catapults chip stone and raise
/// fracture stress; only concentrated fire, rams, and sappers carve real ExactMeshBoolean /
/// ExactMeshSweptVolume walk-through breaches.
/// </summary>
public sealed class AlpineFortress
{
    private readonly List<AlpineWallBlock> blocks = new();
    private readonly List<Vector3d> breachSites = new();
    private readonly HashSet<(int Tier, int Side)> breachedGates = new();
    public readonly AlpineBridge[] Bridges;
    private int nextId = 1;
    public int Version { get; private set; }
    public double GateDurabilityMultiplier { get; set; } = 1.0;
    public bool FractureVisualRubble { get; set; } = true;

    public IReadOnlyList<AlpineWallBlock> Blocks => blocks;
    public IReadOnlyList<Vector3d> BreachSites => breachSites;

    public AlpineFortress(AlpineTerrain terrain)
    {
        Bridges = terrain.Bridges.Select(s => new AlpineBridge { Spec = s }).ToArray();
        BuildFortressMasonry();
    }

    private void BuildFortressMasonry()
    {
        // Tier 1 Outer Curtain Wall & West/East Gatehouses (y = -88, z = 42..56)
        AddWallBox(-114.0, -90.0, AlpineTerrain.Tier1WallY - 3.2, AlpineTerrain.Tier1WallY + 3.2, AlpineTerrain.Tier1Z - 1.0, AlpineTerrain.Tier1Z + 14.5, tier: 1, side: 0, isBastion: true);
        AddWallBox(-86.0,  -58.0, AlpineTerrain.Tier1WallY - 3.0, AlpineTerrain.Tier1WallY + 3.0, AlpineTerrain.Tier1Z - 0.5, AlpineTerrain.Tier1Z + 12.5, tier: 1, side: 0, isGate: true);
        AddWallBox(-58.0,   58.0, AlpineTerrain.Tier1WallY - 3.2, AlpineTerrain.Tier1WallY + 3.2, AlpineTerrain.Tier1Z - 0.5, AlpineTerrain.Tier1Z + 14.0, tier: 1, side: -1);
        AddWallBox( 58.0,   86.0, AlpineTerrain.Tier1WallY - 3.0, AlpineTerrain.Tier1WallY + 3.0, AlpineTerrain.Tier1Z - 0.5, AlpineTerrain.Tier1Z + 12.5, tier: 1, side: 1, isGate: true);
        AddWallBox( 90.0,  114.0, AlpineTerrain.Tier1WallY - 3.2, AlpineTerrain.Tier1WallY + 3.2, AlpineTerrain.Tier1Z - 1.0, AlpineTerrain.Tier1Z + 14.5, tier: 1, side: 1, isBastion: true);

        // Tier 2 Middle Curtain Wall & Central Gatehouse (y = +54, z = 84..99)
        AddWallBox(-82.0, -18.0, AlpineTerrain.Tier2WallY - 3.2, AlpineTerrain.Tier2WallY + 3.2, AlpineTerrain.Tier2Z - 0.8, AlpineTerrain.Tier2Z + 15.0, tier: 2, side: 0, isBastion: true);
        AddWallBox(-18.0,  18.0, AlpineTerrain.Tier2WallY - 3.0, AlpineTerrain.Tier2WallY + 3.0, AlpineTerrain.Tier2Z - 0.5, AlpineTerrain.Tier2Z + 13.5, tier: 2, side: -1, isGate: true);
        AddWallBox( 18.0,  82.0, AlpineTerrain.Tier2WallY - 3.2, AlpineTerrain.Tier2WallY + 3.2, AlpineTerrain.Tier2Z - 0.8, AlpineTerrain.Tier2Z + 15.0, tier: 2, side: 1, isBastion: true);

        // Tier 3 High Alpine Keep Gate Bastion (y = +140, z = 126..142)
        AddWallBox(-42.0, -14.0, AlpineTerrain.KeepGateY - 3.2, AlpineTerrain.KeepGateY + 3.2, AlpineTerrain.Tier3Z - 1.0, AlpineTerrain.Tier3Z + 16.5, tier: 3, side: 0, isBastion: true);
        AddWallBox(-14.0,  14.0, AlpineTerrain.KeepGateY - 3.0, AlpineTerrain.KeepGateY + 3.0, AlpineTerrain.Tier3Z - 0.5, AlpineTerrain.Tier3Z + 14.5, tier: 3, side: -1, isGate: true);
        AddWallBox( 14.0,  42.0, AlpineTerrain.KeepGateY - 3.2, AlpineTerrain.KeepGateY + 3.2, AlpineTerrain.Tier3Z - 1.0, AlpineTerrain.Tier3Z + 16.5, tier: 3, side: 1, isBastion: true);
    }

    private void AddWallBox(double x0, double x1, double y0, double y1, double z0, double z1, int tier, int side, bool isGate = false, bool isBastion = false)
    {
        var mesh = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(x0, y0, z0), new Vector3d(x1, y1, z1)));
        double vol = Math.Max(0.0, MeshMeasurements.VolumeArea(mesh, mesh.TriangleIndices(), mesh.GetVertex).x);
        blocks.Add(new AlpineWallBlock
        {
            Id = nextId++,
            Mesh = mesh,
            Bounds = mesh.CachedBounds,
            SpatialTree = new DMeshAABBTree3(mesh, autoBuild: true),
            Volume = vol,
            IntactVolume = vol,
            Tier = tier,
            Side = side,
            IsGate = isGate,
            IsBastion = isBastion
        });
    }

    public bool TryDropBridge(int side, bool oneWayFast = false)
    {
        if (side < 0 || side >= Bridges.Length) return false;
        var b = Bridges[side];
        if (b.State != AlpineBridgeState.Intact || b.Cooldown > 0.0) return false;
        b.State = AlpineBridgeState.Dropping;
        b.DropAngle = 0.0;
        b.Cooldown = oneWayFast ? 6.0 : 12.0;
        Version++;
        return true;
    }

    public void RebuildAllBridges()
    {
        foreach (var b in Bridges)
        {
            b.State = AlpineBridgeState.Intact;
            b.DropAngle = 0.0;
            b.Cooldown = 0.0;
        }
        Version++;
    }

    public bool RebuildBridge(int side)
    {
        if (side < 0 || side >= Bridges.Length) return false;
        var b = Bridges[side];
        if (b.State == AlpineBridgeState.Intact) return false;
        b.State = AlpineBridgeState.Intact;
        b.DropAngle = 0.0;
        Version++;
        return true;
    }

    public void StepBridges(double dt, bool oneWayFast = false, bool autoResetCollapsed = false)
    {
        double dropSpeed = oneWayFast ? 3.8 : 2.1;
        foreach (var b in Bridges)
        {
            if (b.Cooldown > 0.0) b.Cooldown = Math.Max(0.0, b.Cooldown - dt);
            if (b.State == AlpineBridgeState.Dropping)
            {
                b.DropAngle += dropSpeed * dt;
                if (b.DropAngle >= Math.PI * 0.52)
                {
                    b.DropAngle = Math.PI * 0.52;
                    b.State = AlpineBridgeState.Collapsed;
                    if (autoResetCollapsed)
                        b.Cooldown = oneWayFast ? 6.0 : 16.0;
                    Version++;
                }
            }
            else if (autoResetCollapsed && b.State == AlpineBridgeState.Collapsed && b.Cooldown <= 0.0)
            {
                b.State = AlpineBridgeState.Intact;
                b.DropAngle = 0.0;
                b.Cooldown = oneWayFast ? 6.0 : 10.0;
                Version++;
            }
        }
    }

    public bool IsOnWalkableBridge(double x, double y, out double deckZ)
    {
        foreach (var b in Bridges)
        {
            if (b.IsWalkable && b.ContainsXY(x, y, pad: 1.0))
            {
                deckZ = b.Spec.DeckZ;
                return true;
            }
        }
        deckZ = double.NaN;
        return false;
    }

    public void MarkGateBreached(int tier, int side)
    {
        if (breachedGates.Add((tier, side)))
            Version++;
    }

    /// <summary>
    /// Realistic enemy catapult chip damage: shallow spall (r = 1.8..2.2 m) + accumulated
    /// fracture stress. Intact masonry resists instant scoops; repeated hits fracture deeper.
    /// </summary>
    public AlpineBreachResult ApplyChipImpact(Vector3d hitPoint, double baseRadius, int seed, AlpineTerrain terrain)
    {
        var target = blocks
            .Where(b => b.Bounds.Distance(hitPoint) <= baseRadius + 2.5)
            .OrderBy(b => b.Bounds.Distance(hitPoint))
            .FirstOrDefault();
        if (target == null)
            return new AlpineBreachResult(-1, 0.0, false, Array.Empty<RubblePiece>(), Array.Empty<int>(), Array.Empty<AlpineWallBlock>());

        target.FractureStress += 0.35 / Math.Max(0.45, GateDurabilityMultiplier);
        // Only carve shallow spall at first; sustained fire deepens the crater
        double effRadius = Math.Min(3.4, baseRadius * (0.42 + 0.25 * Math.Min(2.2, target.FractureStress)));
        var crater = SiegeWall.CreateCraterSolid(hitPoint, effRadius, seed);
        var res = SubtractFromBlock(target, crater, hitPoint, effRadius, seed, terrain);
        if (res.BreachedVolume > 0.5)
            breachSites.Add(hitPoint);
        if (target.IsGate && (target.FractureStress >= 1.5 || res.Collapsed || res.AddedBlocks.Count != 1 || res.AddedBlocks[0].Volume < target.IntactVolume * 0.80))
            MarkGateBreached(target.Tier, target.Side);
        return res;
    }

    /// <summary>
    /// Heavy enemy Battering Ram or Sapper breach using ExactMeshSweptVolume + ExactMeshBoolean
    /// to carve a real closed-manifold walk-through tunnel.
    /// </summary>
    public AlpineBreachResult ApplySweptBreach(Vector3d start, Vector3d end, double halfWidth, double halfHeight, int seed, AlpineTerrain terrain)
    {
        var mid = 0.5 * (start + end);
        var swept = SiegeWall.CreateSweptTunnelSolid(start, end, halfWidth, halfHeight)
                    ?? SiegeWall.CreateCraterSolid(mid, Math.Max(halfWidth, halfHeight), seed);
        var box = swept.CachedBounds;
        box.Expand(0.2);

        var target = blocks
            .Where(b => b.Bounds.Intersects(box))
            .OrderBy(b => b.Bounds.Center.DistanceSquared(mid))
            .FirstOrDefault();
        if (target == null)
            return new AlpineBreachResult(-1, 0.0, false, Array.Empty<RubblePiece>(), Array.Empty<int>(), Array.Empty<AlpineWallBlock>());

        var res = SubtractFromBlock(target, swept, mid, Math.Max(halfWidth, halfHeight), seed, terrain);
        if (res.BreachedVolume > 12.0)
            breachSites.Add(mid);
        if (target.IsGate && (res.BreachedVolume > 12.0 || res.AddedBlocks.Count != 1 || res.Collapsed))
            MarkGateBreached(target.Tier, target.Side);
        return res;
    }

    private AlpineBreachResult SubtractFromBlock(AlpineWallBlock block, DMesh3 tool, Vector3d hitPoint, double radius, int seed, AlpineTerrain terrain)
    {
        bool useProvenance = block.Mesh.HasVertexUVs;
        var diffOp = new ExactMeshBoolean(block.Mesh, tool, ExactMeshBoolean.Operations.Difference)
        {
            TrackFaceProvenance = useProvenance,
            PreserveTriangleGroups = !useProvenance
        };
        if (!diffOp.Compute() || diffOp.Status != ExactMeshBoolean.BooleanStatus.Success)
            return new AlpineBreachResult(block.Id, 0.0, false, Array.Empty<RubblePiece>(), Array.Empty<int>(), Array.Empty<AlpineWallBlock>());

        var diffMesh = diffOp.Result;
        if (useProvenance && diffOp.ResultProvenance != null)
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

        if (!diffMesh.HasTriangleGroups)
            diffMesh.EnableTriangleGroups(WallBlock.GroupOldStone);

        double afterVol = diffMesh.TriangleCount >= 4
            ? Math.Max(0.0, MeshMeasurements.VolumeArea(diffMesh, diffMesh.TriangleIndices(), diffMesh.GetVertex).x)
            : 0.0;
        double delta = Math.Max(0.0, block.Volume - afterVol);
        if (delta < 0.2)
            return new AlpineBreachResult(block.Id, 0.0, false, Array.Empty<RubblePiece>(), Array.Empty<int>(), Array.Empty<AlpineWallBlock>());

        var rubble = new List<RubblePiece>();
        if (FractureVisualRubble)
        {
            var interOp = new ExactMeshBoolean(block.Mesh, tool, ExactMeshBoolean.Operations.Intersection)
            {
                PreserveTriangleGroups = true
            };
            if (interOp.Compute() && interOp.Status == ExactMeshBoolean.BooleanStatus.Success && interOp.Result.TriangleCount >= 4)
            {
                rubble.AddRange(SiegeWall.ShatterSolidFracture(interOp.Result, hitPoint, radius, seed + block.Id * 17, maxCells: 4, isCollapse: false));
            }
        }

        blocks.Remove(block);
        var removedIds = new List<int> { block.Id };
        var addedBlocks = new List<AlpineWallBlock>();
        bool collapsed = false;

        // Split remaining components & assign proportional IntactVolume
        var parts = SplitComponents(diffMesh);
        var validParts = new List<(DMesh3 Mesh, double Vol)>();
        double totalVol = 0.0;
        foreach (var p in parts)
        {
            p.CompactInPlace();
            if (p.TriangleCount < 4) continue;
            double v = Math.Max(0.0, MeshMeasurements.VolumeArea(p, p.TriangleIndices(), p.GetVertex).x);
            if (v >= 0.5)
            {
                validParts.Add((p, v));
                totalVol += v;
            }
        }

        double groundZ = terrain.SampleHeight(block.Bounds.Center.x, block.Bounds.Center.y);
        foreach (var (part, vol) in validParts)
        {
            double intactShare = validParts.Count > 1 && totalVol > 1e-6
                ? block.IntactVolume * (vol / totalVol)
                : block.IntactVolume;
            WallStructuralInfo info;
            if (intactShare > 1e-3 && vol >= intactShare * 0.62)
            {
                info = new WallStructuralInfo(nextId, 0.0, 0, 0.0, 0.0, false, Vector3d.AxisX);
            }
            else
            {
                info = SiegeWall.EvaluateWallStructure(part, nextId, groundZ, intactShare);
            }
            if (info.ShouldCollapse)
            {
                collapsed = true;
                if (FractureVisualRubble)
                    rubble.AddRange(SiegeWall.ShatterSolidFracture(part, part.CachedBounds.Center, Math.Max(2.5, part.CachedBounds.Diagonal.Length * 0.35), seed + nextId * 13, maxCells: 4, isCollapse: true));
                terrain.AddRubbleMound(part.CachedBounds.Center.xy, radius: 7.0, volume: Math.Min(vol * 0.28, 90.0));
                continue;
            }

            var nb = new AlpineWallBlock
            {
                Id = nextId++,
                Mesh = part,
                Bounds = part.CachedBounds,
                SpatialTree = new DMeshAABBTree3(part, autoBuild: true),
                Volume = vol,
                IntactVolume = intactShare,
                Tier = block.Tier,
                Side = block.Side,
                IsGate = block.IsGate,
                IsBastion = block.IsBastion,
                FractureStress = block.FractureStress,
                StructuralInfo = info
            };
            blocks.Add(nb);
            addedBlocks.Add(nb);
        }

        Version++;
        return new AlpineBreachResult(block.Id, delta, collapsed, rubble, removedIds, addedBlocks);
    }

    private static List<DMesh3> SplitComponents(DMesh3 mesh)
    {
        if (mesh.TriangleCount == 0) return new List<DMesh3>();
        var comps = new List<List<int>>();
        var visited = new bool[mesh.MaxTriangleID];
        var stack = new Stack<int>();

        foreach (int tid in mesh.TriangleIndices())
        {
            if (visited[tid]) continue;
            var comp = new List<int>();
            stack.Push(tid);
            visited[tid] = true;
            while (stack.Count > 0)
            {
                int cur = stack.Pop();
                comp.Add(cur);
                var nbrs = mesh.GetTriNeighbourTris(cur);
                for (int k = 0; k < 3; k++)
                {
                    int n = nbrs[k];
                    if (n >= 0 && !visited[n])
                    {
                        visited[n] = true;
                        stack.Push(n);
                    }
                }
            }
            comps.Add(comp);
        }

        if (comps.Count <= 1) return new List<DMesh3> { mesh };
        var result = new List<DMesh3>(comps.Count);
        foreach (var comp in comps)
            result.Add(DSubmesh3.QuickSubmesh(mesh, comp));
        return result;
    }

    /// <summary>Batched 3D ray-occlusion check via MeshBatchQueries.IntersectBatch for elevated Wall Ballistas.</summary>
    public bool[] BatchLineOfSightBlocked3D(IReadOnlyList<(Vector3d From, Vector3d To)> segments)
    {
        var blocked = new bool[segments.Count];
        if (segments.Count == 0 || blocks.Count == 0) return blocked;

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
        foreach (var b in blocks)
        {
            b.SpatialTree ??= new DMeshAABBTree3(b.Mesh, autoBuild: true);
            rayIdxList.Clear();
            raysList.Clear();
            double maxLen = 0.0;
            for (int i = 0; i < segments.Count; i++)
            {
                if (blocked[i] || segLens[i] <= 0.8) continue;
                if (!b.Bounds.Intersects(segBoxes[i])) continue;
                rayIdxList.Add(i);
                raysList.Add(new Ray3d(segments[i].From, segDirs[i]));
                if (segLens[i] > maxLen) maxLen = segLens[i];
            }
            if (raysList.Count == 0) continue;

            var rays = raysList.ToArray();
            var hits = new RayHit[rays.Length];
            var st = MeshBatchQueries.IntersectBatch(
                b.SpatialTree,
                rays,
                hits,
                options: new BatchOptions { Parallel = false, SortForCoherence = false, MaxDistance = maxLen });
            if (st != BatchStatus.Ok) continue;

            for (int k = 0; k < hits.Length; k++)
            {
                int si = rayIdxList[k];
                if (hits[k].Triangle != DMesh3.InvalidID && hits[k].T > 1.0 && hits[k].T < segLens[si] - 1.0)
                    blocked[si] = true;
            }
        }
        return blocked;
    }

    public bool IsPointNearIntactGate(Vector3d p, double maxDist, out AlpineWallBlock? gate)
    {
        gate = null;
        double best = maxDist;
        foreach (var b in blocks)
        {
            if (!b.IsGate) continue;
            if (breachedGates.Contains((b.Tier, b.Side))) continue;
            if (b.Volume < b.IntactVolume * 0.78) continue;
            double d = b.Bounds.Distance(p);
            if (d < best)
            {
                best = d;
                gate = b;
            }
        }
        return gate != null;
    }

    public bool IsBlockedBySolidWall(double x, double y, double pad = 0.5)
    {
        foreach (var b in blocks)
        {
            if (b.IsGate) continue;
            var bb = b.Bounds;
            if (x >= bb.Min.x - pad && x <= bb.Max.x + pad &&
                y >= bb.Min.y - pad && y <= bb.Max.y + pad)
                return true;
        }
        return false;
    }

    public bool IsBlockedByIntactGate(double x, double y, out AlpineWallBlock? gate, double padY = 1.0)
    {
        gate = null;
        foreach (var b in blocks)
        {
            if (!b.IsGate) continue;
            if (breachedGates.Contains((b.Tier, b.Side))) continue;
            if (b.Volume < b.IntactVolume * 0.78) continue;
            var bb = b.Bounds;
            if (x >= bb.Min.x && x <= bb.Max.x &&
                y >= bb.Min.y - padY && y <= bb.Max.y + padY)
            {
                gate = b;
                return true;
            }
        }
        return false;
    }
}
