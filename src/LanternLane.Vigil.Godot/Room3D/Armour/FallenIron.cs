using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Pieces of armour that have come off: they tumble, strike the floor with their lowest point and stay lying. Only for the eye; the rules know nothing of them.
/// </summary>
public sealed partial class FallenIron : Node3D
{
    private sealed class Piece
    {
        public required MeshInstance3D Node;
        public required Vector3[] Hull;
        public Vector3 Speed, Spin, Middle;
        public float Wide;
        public double Still, Heard;
    }

    private readonly List<Piece> pieces = new();
    private readonly Random dice = new(4);
    /// <summary>A piece has struck the floor: where, and how hard.</summary>
    public event Action<Vector3, double>? Landed;
    private readonly ShaderMaterial iron = Stage.Shade("iron");

    public FallenIron()
    {
        iron.SetShaderParameter("lift", 0.05f);
        iron.SetShaderParameter("rim", 0.20f);
        iron.SetShaderParameter("rusting", 0.45f);
        iron.SetShaderParameter("moon", 0.35f);
    }

    public void Drop(MeshBin bin, Transform3D place, Vector3 speed)
    {
        var points = bin.Triangles().Select(t => t.A).ToList();
        if (points.Count < 12) return;
        var middle = points.Aggregate(Vector3.Zero, (a, b) => a + b) / points.Count;
        var node = bin.Node(iron);
        node.Transform = place;
        AddChild(node);
        // a few dozen points on the outside stand for the piece
        var hull = Enumerable.Range(0, 40).Select(i =>
        {
            float z = 1 - 2 * (i + 0.5f) / 40, r = Mathf.Sqrt(1 - z * z), a = i * 2.39996f;
            var way = new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
            return points.MaxBy(p => way.Dot(p - middle));
        }).Distinct().ToArray();
        float scale = place.Basis.Scale.X;
        pieces.Add(new Piece
        {
            Node = node, Hull = hull, Middle = middle, Speed = speed, Wide = Math.Max(0.05f, hull.Max(p => (p - middle).Length()) * scale),
            Spin = new Vector3((float)dice.NextDouble() - 0.5f, (float)dice.NextDouble() - 0.5f, (float)dice.NextDouble() - 0.5f) * 7 + speed.Cross(Vector3.Up) * -1.2f
        });
    }

    public void Step(double seconds)
    {
        const int parts = 3;
        float dt = (float)seconds / parts;
        foreach (var p in pieces)
        {
            if (p.Still > 0.6) continue;
            p.Heard -= seconds;
            for (int k = 0; k < parts; k++)
            {
                p.Speed += Vector3.Down * (9.8f * dt);
                var t = p.Node.Transform;
                var middle = t * p.Middle + p.Speed * dt;
                float turn = p.Spin.Length();
                if (turn > 1e-4f) t.Basis = new Basis(p.Spin / turn, turn * dt) * t.Basis;
                t.Origin = middle - t.Basis * p.Middle;
                // the lowest point takes the blow, which also turns the piece
                Vector3 low = t * p.Hull[0];
                foreach (var h in p.Hull) { var w = t * h; if (w.Y < low.Y) low = w; }
                const float floor = 0.07f;
                if (low.Y < floor)
                {
                    t.Origin += Vector3.Up * (floor - low.Y);
                    var arm = low - middle;
                    float inertia = 0.35f * p.Wide * p.Wide;
                    var there = p.Speed + p.Spin.Cross(arm);
                    if (there.Y < 0)
                    {
                        float hard = -there.Y, bounce = hard > 0.8f ? 0.28f : 0;
                        var flat = new Vector2(arm.X, arm.Z);
                        float push = (1 + bounce) * hard / (1 + flat.LengthSquared() / inertia);
                        p.Speed += Vector3.Up * push;
                        p.Spin += arm.Cross(Vector3.Up * push) / inertia;
                        if (hard > 1.0f && p.Heard <= 0) { p.Heard = 0.18; Landed?.Invoke(low, hard); }
                    }
                    float drag = Mathf.Exp(-7 * dt);
                    (p.Speed.X, p.Speed.Z) = (p.Speed.X * drag, p.Speed.Z * drag);
                    p.Spin *= Mathf.Exp(-5 * dt);
                }
                p.Node.Transform = t;
            }
            p.Still = p.Speed.Length() < 0.25f && p.Spin.Length() < 0.8f ? p.Still + seconds : 0;
        }
    }
}
