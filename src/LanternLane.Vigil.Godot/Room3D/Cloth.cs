using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// A piece of cloth cut from a flat pattern. <see cref="QualityMesh2"/> fills the pattern with even triangles, so the threads (mesh
/// edges) are all about as long and the cloth folds the same way in every direction. Position-based dynamics (Müller et al. 2007).
/// </summary>
public sealed class Cloth
{
    public readonly record struct Ball(Vector3d Centre, double Radius);

    public PolygonMesh2d Pattern { get; }
    public Vector3d[] P { get; }
    private readonly Vector3d[] old;
    private readonly bool[] pinned;
    private readonly (int A, int B, double Length, double Stiff)[] threads;

    public double Gravity = 7.0;
    public double Drag = 1.6;
    public double Floor = 0.03;
    public int Rounds = 7;

    public Cloth(GeneralPolygon2d pattern, double maxArea, Func<Vector2d, Vector3d> start, Func<Vector2d, bool> pin)
    {
        Pattern = PolygonMeshBuilder.BuildQualityMesh(pattern, 28, maxArea);
        int n = Pattern.VertexCount;
        P = new Vector3d[n];
        old = new Vector3d[n];
        pinned = new bool[n];
        for (int i = 0; i < n; i++)
        {
            P[i] = old[i] = start(Pattern.RestPositions[i]);
            pinned[i] = pin(Pattern.RestPositions[i]);
        }

        var opposite = new Dictionary<(int, int), int>();
        var list = new List<(int, int, double, double)>();
        foreach (var t in Pattern.Triangles)
            foreach (var (a, b, c) in new[] { (t.a, t.b, t.c), (t.b, t.c, t.a), (t.c, t.a, t.b) })
            {
                var key = a < b ? (a, b) : (b, a);
                if (opposite.TryGetValue(key, out int d)) list.Add((c, d, Rest(c, d), 0.10)); // across the edge: resists folding
                else
                {
                    opposite[key] = c;
                    list.Add((a, b, Rest(a, b), 1.0));
                }
            }
        threads = list.ToArray();
        double Rest(int a, int b) => (Pattern.RestPositions[a] - Pattern.RestPositions[b]).Length;
    }

    public void Step(double dt, Func<Vector2d, Vector3d> pinAt, IReadOnlyList<Ball> body, Func<Vector3d, Vector3d> wind)
    {
        double keep = Math.Exp(-Drag * dt);
        for (int i = 0; i < P.Length; i++)
        {
            if (pinned[i])
            {
                old[i] = P[i];
                P[i] = pinAt(Pattern.RestPositions[i]);
                continue;
            }
            var v = (P[i] - old[i]) * keep;
            double limit = 14 * dt;
            if (v.Length > limit) v *= limit / v.Length;
            old[i] = P[i];
            P[i] += v + (wind(P[i]) + new Vector3d(0, 0, -Gravity)) * (dt * dt);
        }
        for (int r = 0; r < Rounds; r++)
        {
            foreach (var (a, b, length, stiff) in threads)
            {
                var d = P[b] - P[a];
                double l = d.Length;
                if (l < 1e-9) continue;
                double wa = pinned[a] ? 0 : 1, wb = pinned[b] ? 0 : 1;
                if (wa + wb == 0) continue;
                var fix = d * ((l - length) / l * stiff / (wa + wb));
                P[a] += fix * wa;
                P[b] -= fix * wb;
            }
            for (int i = 0; i < P.Length; i++)
            {
                if (pinned[i]) continue;
                foreach (var ball in body)
                {
                    var d = P[i] - ball.Centre;
                    double l = d.Length;
                    if (l < ball.Radius && l > 1e-9) P[i] = ball.Centre + d * (ball.Radius / l);
                }
                if (P[i].z < Floor) P[i] = new Vector3d(P[i].x, P[i].y, Floor);
            }
        }
    }

    public void Move(Vector3d by)
    {
        for (int i = 0; i < P.Length; i++) { P[i] += by; old[i] += by; }
    }

    /// <summary>Flat facets with the outside given by the pattern's winding.</summary>
    public void Draw(MeshBin bin, Func<Vector2d, Color> colour, bool flip = false)
    {
        foreach (var t in Pattern.Triangles)
        {
            Vector3d a = P[t.a], b = P[t.b], c = P[t.c];
            var n = (b - a).Cross(c - a);
            if (flip) n = -n;
            bin.Tri(a, b, c, n, colour(Pattern.RestPositions[t.a]), colour(Pattern.RestPositions[t.b]), colour(Pattern.RestPositions[t.c]));
        }
    }
}
