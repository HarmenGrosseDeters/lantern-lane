using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Manages live RigidBody3D stone rubble chunks from boolean wall cuts and structural collapses.
/// Applies water buoyancy and current forces; once chunks settle in the valley/moat, they freeze
/// and raise SiegeTerrain.Rubble so fallen masonry physically dams and bridges water.
/// </summary>
public sealed partial class SiegeRubble : Node3D
{
    private const int MaxLiveBodies = 140;

    private sealed class Chunk
    {
        public required RigidBody3D Body;
        public required double Volume;
        public required double Radius;
        public double StillTime;
        public double Age;
    }

    private readonly List<Chunk> live = new();
    private readonly List<MeshInstance3D> settledMeshes = new();
    private readonly Material stoneMat;
    private readonly SiegeSimulation sim;
    private readonly Random rng = new(2026);
    public bool TerrainDirty { get; set; }

    public SiegeRubble(SiegeSimulation sim, Material stoneMat)
    {
        this.sim = sim;
        this.stoneMat = stoneMat;
    }

    public void ClearAll()
    {
        foreach (var c in live) c.Body.QueueFree();
        live.Clear();
        foreach (var m in settledMeshes) m.QueueFree();
        settledMeshes.Clear();
    }

    public void Spawn(IEnumerable<RubblePiece> pieces, Vector3d blastOrigin)
    {
        foreach (var piece in pieces)
        {
            while (live.Count >= MaxLiveBodies)
                SettleOldest();

            var body = new RigidBody3D
            {
                Mass = piece.IsTopple
                    ? (float)Math.Clamp(piece.Volume * 1.4, 8.0, 48.0)
                    : (float)Math.Clamp(piece.Volume * 2.2, 0.35, 16.0),
                Position = SiegeMeshBuilder.ToGodot(piece.Centroid),
                LinearDamp = piece.IsTopple ? 0.12f : 0.25f,
                AngularDamp = piece.IsTopple ? 0.15f : 0.35f
            };

            var meshInst = new MeshInstance3D
            {
                Mesh = SiegeMeshBuilder.BuildStoneMesh(piece.Mesh),
                MaterialOverride = stoneMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            body.AddChild(meshInst);

            var shapePts = piece.HullVertices.Select(SiegeMeshBuilder.ToGodot).ToArray();
            var shape = new ConvexPolygonShape3D { Points = shapePts };
            body.AddChild(new CollisionShape3D { Shape = shape });

            AddChild(body);

            if (piece.IsTopple)
            {
                var tip = piece.ToppleDir.LengthSquared > 1e-6 ? piece.ToppleDir.Normalized : new Vector3d(1, 0, 0);
                var tipGodot = SiegeMeshBuilder.ToGodot(tip).Normalized();
                var axis = Vector3.Up.Cross(tipGodot);
                if (axis.LengthSquared() < 1e-6f) axis = Vector3.Right;
                body.ApplyCentralImpulse(tipGodot * body.Mass * 3.8f);
                body.AngularVelocity = axis.Normalized() * 1.85f;
            }
            else
            {
                var away = piece.Centroid - blastOrigin;
                if (away.LengthSquared < 1e-4) away = new Vector3d(rng.NextDouble() - 0.5, 1.0, 0.5);
                away.Normalize();
                double impulse = piece.IsCollapse ? 0.95 : 3.6 + rng.NextDouble() * 3.0;
                double lift = piece.IsCollapse ? -0.4 + rng.NextDouble() * 0.5 : 1.2 + rng.NextDouble() * 1.4;
                var push = SiegeMeshBuilder.ToGodot(away * impulse + new Vector3d((rng.NextDouble() - 0.5) * 1.1, piece.IsCollapse ? 1.2 : 1.4, lift));
                body.ApplyCentralImpulse(push * body.Mass * 0.42f);
                body.AngularVelocity = new Vector3((float)(rng.NextDouble() - 0.5) * 3.5f, (float)(rng.NextDouble() - 0.5) * 3.5f, (float)(rng.NextDouble() - 0.5) * 3.5f);
            }

            double radius = Math.Clamp(Math.Cbrt(piece.Volume) * 0.95, 0.45, piece.IsTopple ? 3.2 : 1.35);
            live.Add(new Chunk { Body = body, Volume = piece.Volume, Radius = radius });
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var c = live[i];
            c.Age += delta;

            var corePos = SiegeMeshBuilder.ToCore(c.Body.GlobalPosition);
            var (depth, vel, surfZ) = sim.Water.FlowAt(corePos.xy);

            // Water drag and river/surge current push
            if (depth > 0.08 && corePos.z < surfZ + 0.3)
            {
                double sub = Math.Clamp((surfZ - corePos.z + 0.25) / 0.65, 0.0, 1.0);
                var current = new Vector3((float)vel.x, 0.2f, (float)-vel.y) * (float)(sub * 2.8 * c.Body.Mass);
                c.Body.ApplyCentralForce(current);
                c.Body.LinearVelocity *= MathF.Exp(-2.2f * (float)sub * dt);
            }

            // Simple terrain height safety floor if a chunk slips past coarse physics collider
            double bedZ = sim.Terrain.SampleHeight(corePos.x, corePos.y);
            if (corePos.z < bedZ + 0.18)
            {
                var p = c.Body.GlobalPosition;
                p.Y = (float)(bedZ + 0.22);
                c.Body.GlobalPosition = p;
                if (c.Body.LinearVelocity.Y < 0)
                    c.Body.LinearVelocity = new Vector3(c.Body.LinearVelocity.X * 0.65f, 0, c.Body.LinearVelocity.Z * 0.65f);
            }

            if (c.Body.LinearVelocity.Length() < 0.24f && c.Age > 0.8)
                c.StillTime += delta;
            else
                c.StillTime = 0.0;

            if (c.StillTime >= 1.5 || c.Age > 7.5)
            {
                SettleAt(i);
            }
        }
    }

    private void SettleOldest()
    {
        if (live.Count == 0) return;
        SettleAt(0);
    }

    private void SettleAt(int index)
    {
        var c = live[index];
        live.RemoveAt(index);

        var corePos = SiegeMeshBuilder.ToCore(c.Body.GlobalPosition);
        var meshSrc = c.Body.GetChildren().OfType<MeshInstance3D>().FirstOrDefault();
        if (meshSrc != null)
        {
            var frozen = new MeshInstance3D
            {
                Mesh = meshSrc.Mesh,
                MaterialOverride = stoneMat,
                GlobalTransform = c.Body.GlobalTransform,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            AddChild(frozen);
            settledMeshes.Add(frozen);
            if (settledMeshes.Count > 220)
            {
                settledMeshes[0].QueueFree();
                settledMeshes.RemoveAt(0);
            }
        }

        c.Body.QueueFree();
        sim.Terrain.AddRubbleMound(corePos.xy, c.Radius * 1.15, c.Volume * 0.75);
        sim.RecordRubbleSettled(c.Volume);
        TerrainDirty = true;
    }
}
