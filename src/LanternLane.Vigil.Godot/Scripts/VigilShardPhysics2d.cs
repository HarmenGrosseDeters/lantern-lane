using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Purely visual Godot 4.8 <see cref="PhysicsServer2D"/> rigid-body layer for Voronoi shards,
/// driven directly by geometry3Sharp's <see cref="ConvexPartition2d.HertelMehlhorn"/> convex hulls.
/// Gameplay collision remains 100% deterministic inside <see cref="VigilSimulation"/>, while fractured
/// stone, bone, and ectoplasm shards physically bounce and tumble against chapel walls and pillars!
/// </summary>
public partial class VigilShardPhysics2d : Node2D
{
    private const uint WallLayer = 1u << 4;
    private const uint ShardLayer = 1u << 5;

    private Rid spaceRid;
    private Rid staticWallsBody;
    private readonly List<Rid> staticWallShapes = new();
    private readonly Dictionary<int, ShardBodyEntry> shardBodies = new();
    private int syncedLevelVersion = -1;

    private sealed class ShardBodyEntry
    {
        public Rid Body;
        public List<Rid> Shapes { get; } = new();
    }

    public override void _Ready()
    {
        spaceRid = GetWorld2D().Space;
    }

    public void Sync(VigilSimulation sim)
    {
        if (!spaceRid.IsValid) spaceRid = GetWorld2D().Space;
        if (!spaceRid.IsValid) return;

        // 1. Rebuild static wall & obstacle Hertel-Mehlhorn colliders whenever a pillar shatters or gate opens
        if (syncedLevelVersion != sim.Level.RebuildVersion)
        {
            RebuildStaticWallColliders(sim.Level);
            syncedLevelVersion = sim.Level.RebuildVersion;
        }

        // 2. Spawn PhysicsServer2D rigid bodies for newly created Voronoi shards
        var aliveIds = new HashSet<int>(sim.Shards.Count);
        for (int i = 0; i < sim.Shards.Count; i++)
        {
            var sh = sim.Shards[i];
            aliveIds.Add(sh.Id);
            if (!shardBodies.ContainsKey(sh.Id))
                SpawnShardBody(sh);
        }

        // 3. Free expired shard rigid bodies
        var toRemove = new List<int>();
        foreach (var id in shardBodies.Keys)
            if (!aliveIds.Contains(id)) toRemove.Add(id);
        for (int i = 0; i < toRemove.Count; i++)
            DestroyShardBody(toRemove[i]);
    }

    public bool TryGetVisualTransform(int shardId, out Vector2 posPx, out float angleRad)
    {
        if (shardBodies.TryGetValue(shardId, out var entry) && entry.Body.IsValid)
        {
            var xform = PhysicsServer2D.BodyGetState(entry.Body, PhysicsServer2D.BodyState.Transform).AsTransform2D();
            posPx = xform.Origin;
            angleRad = xform.Rotation;
            return true;
        }
        posPx = Vector2.Zero;
        angleRad = 0f;
        return false;
    }

    public void ClearAllShards()
    {
        foreach (var id in shardBodies.Keys.ToList())
            DestroyShardBody(id);
    }

    private void RebuildStaticWallColliders(VigilLevelGeometry level)
    {
        FreeStaticWallColliders();

        staticWallsBody = PhysicsServer2D.BodyCreate();
        PhysicsServer2D.BodySetMode(staticWallsBody, PhysicsServer2D.BodyMode.Static);
        PhysicsServer2D.BodySetSpace(staticWallsBody, spaceRid);
        PhysicsServer2D.BodySetCollisionLayer(staticWallsBody, WallLayer);
        PhysicsServer2D.BodySetCollisionMask(staticWallsBody, ShardLayer);

        // Outer chapel walls as exact segments
        var outer = level.OuterBoundary;
        int n = outer.VertexCount;
        for (int i = 0; i < n; i++)
        {
            var a = VigilPolygonRenderer.WorldToPx(outer[i]);
            var b = VigilPolygonRenderer.WorldToPx(outer[(i + 1) % n]);
            var shape = PhysicsServer2D.SegmentShapeCreate();
            PhysicsServer2D.ShapeSetData(shape, new Rect2(a, b - a));
            PhysicsServer2D.BodyAddShape(staticWallsBody, shape);
            staticWallShapes.Add(shape);
        }

        // Active obstacles directly from geometry3Sharp ConvexPartition2d.HertelMehlhorn pieces!
        for (int oi = 0; oi < level.Obstacles.Count; oi++)
        {
            var obs = level.Obstacles[oi];
            if (!obs.Active) continue;
            for (int ci = 0; ci < obs.ConvexPieces.Count; ci++)
            {
                var pts = ToPxConvexArray(obs.ConvexPieces[ci]);
                if (pts.Length < 3) continue;
                var shape = PhysicsServer2D.ConvexPolygonShapeCreate();
                PhysicsServer2D.ShapeSetData(shape, pts);
                PhysicsServer2D.BodyAddShape(staticWallsBody, shape);
                staticWallShapes.Add(shape);
            }
        }
    }

    private void SpawnShardBody(FracturedShard2d sh)
    {
        var body = PhysicsServer2D.BodyCreate();
        PhysicsServer2D.BodySetMode(body, PhysicsServer2D.BodyMode.Rigid);
        PhysicsServer2D.BodySetSpace(body, spaceRid);
        PhysicsServer2D.BodySetCollisionLayer(body, ShardLayer);
        PhysicsServer2D.BodySetCollisionMask(body, WallLayer | ShardLayer);
        PhysicsServer2D.BodySetParam(body, PhysicsServer2D.BodyParameter.GravityScale, 0.0f); // Top-down plane!
        PhysicsServer2D.BodySetParam(body, PhysicsServer2D.BodyParameter.LinearDamp, 3.0f);
        PhysicsServer2D.BodySetParam(body, PhysicsServer2D.BodyParameter.AngularDamp, 2.6f);
        PhysicsServer2D.BodySetParam(body, PhysicsServer2D.BodyParameter.Bounce, 0.42f);
        PhysicsServer2D.BodySetParam(body, PhysicsServer2D.BodyParameter.Mass, 1.0f);

        var entry = new ShardBodyEntry { Body = body };

        for (int ci = 0; ci < sh.ConvexPieces.Count; ci++)
        {
            var piece = sh.ConvexPieces[ci];
            if (piece.VertexCount < 3) continue;
            var pts = new Vector2[piece.VertexCount];
            for (int k = 0; k < pts.Length; k++)
                pts[k] = new Vector2((float)(piece[k].x * VigilPolygonRenderer.Ppu), -(float)(piece[k].y * VigilPolygonRenderer.Ppu));
            // Ensure clockwise winding in Godot Y-down screen space for ConvexPolygonShape
            if (SignedAreaPx(pts) < 0f) Array.Reverse(pts);
            var shape = PhysicsServer2D.ConvexPolygonShapeCreate();
            PhysicsServer2D.ShapeSetData(shape, pts);
            PhysicsServer2D.BodyAddShape(body, shape);
            entry.Shapes.Add(shape);
        }

        var originPx = VigilPolygonRenderer.WorldToPx(sh.Position);
        var xform = new Transform2D((float)-sh.Angle, originPx);
        PhysicsServer2D.BodySetState(body, PhysicsServer2D.BodyState.Transform, xform);

        var velPx = new Vector2((float)(sh.Velocity.x * VigilPolygonRenderer.Ppu), -(float)(sh.Velocity.y * VigilPolygonRenderer.Ppu));
        PhysicsServer2D.BodySetState(body, PhysicsServer2D.BodyState.LinearVelocity, velPx);
        PhysicsServer2D.BodySetState(body, PhysicsServer2D.BodyState.AngularVelocity, (float)-sh.AngularVelocity);

        shardBodies[sh.Id] = entry;
    }

    private void DestroyShardBody(int id)
    {
        if (!shardBodies.Remove(id, out var entry)) return;
        if (entry.Body.IsValid) PhysicsServer2D.FreeRid(entry.Body);
        for (int i = 0; i < entry.Shapes.Count; i++)
            if (entry.Shapes[i].IsValid) PhysicsServer2D.FreeRid(entry.Shapes[i]);
    }

    private void FreeStaticWallColliders()
    {
        if (staticWallsBody.IsValid)
        {
            PhysicsServer2D.FreeRid(staticWallsBody);
            staticWallsBody = default;
        }
        for (int i = 0; i < staticWallShapes.Count; i++)
            if (staticWallShapes[i].IsValid) PhysicsServer2D.FreeRid(staticWallShapes[i]);
        staticWallShapes.Clear();
    }

    public override void _ExitTree()
    {
        ClearAllShards();
        FreeStaticWallColliders();
    }

    private static Vector2[] ToPxConvexArray(Polygon2d poly)
    {
        var pts = new Vector2[poly.VertexCount];
        for (int i = 0; i < pts.Length; i++)
            pts[i] = VigilPolygonRenderer.WorldToPx(poly[i]);
        if (SignedAreaPx(pts) < 0f) Array.Reverse(pts);
        return pts;
    }

    private static float SignedAreaPx(Vector2[] pts)
    {
        float sum = 0f;
        for (int i = 0; i < pts.Length; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Length];
            sum += a.X * b.Y - b.X * a.Y;
        }
        return sum * 0.5f;
    }
}
