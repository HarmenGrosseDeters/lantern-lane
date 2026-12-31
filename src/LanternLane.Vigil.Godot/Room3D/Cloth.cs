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
    private readonly int[] ta, tb;
    private readonly double[] tl, ts, wa, wb, xs, ys, zs, bs = new double[4 * 24];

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
        list.RemoveAll(t => pinned[t.Item1] && pinned[t.Item2]);
        ta = list.Select(t => t.Item1).ToArray();
        tb = list.Select(t => t.Item2).ToArray();
        tl = list.Select(t => t.Item3).ToArray();
        ts = list.Select(t => t.Item4).ToArray();
        wa = list.Select(t => pinned[t.Item1] ? 0.0 : pinned[t.Item2] ? 1 : 0.5).ToArray();
        wb = list.Select(t => pinned[t.Item2] ? 0.0 : pinned[t.Item1] ? 1 : 0.5).ToArray();
        xs = new double[n];
        ys = new double[n];
        zs = new double[n];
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
        // plain numbers from here on: in a Debug build every vector operator would be a call
        int n = P.Length, balls = body.Count;
        double[] x = xs, y = ys, z = zs;
        for (int i = 0; i < n; i++) { var p = P[i]; x[i] = p.x; y[i] = p.y; z[i] = p.z; }
        for (int k = 0; k < balls; k++) { var ball = body[k]; bs[k * 4] = ball.Centre.x; bs[k * 4 + 1] = ball.Centre.y; bs[k * 4 + 2] = ball.Centre.z; bs[k * 4 + 3] = ball.Radius; }
        for (int r = 0; r < Rounds; r++)
        {
            for (int k = 0; k < ta.Length; k++)
            {
                int a = ta[k], b = tb[k];
                double dx = x[b] - x[a], dy = y[b] - y[a], dz = z[b] - z[a], l = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (l < 1e-9) continue;
                double f = (l - tl[k]) / l * ts[k], fa = f * wa[k], fb = f * wb[k];
                x[a] += dx * fa; y[a] += dy * fa; z[a] += dz * fa;
                x[b] -= dx * fb; y[b] -= dy * fb; z[b] -= dz * fb;
            }
            for (int i = 0; i < n; i++)
            {
                if (pinned[i]) continue;
                for (int k = 0; k < balls * 4; k += 4)
                {
                    double dx = x[i] - bs[k], dy = y[i] - bs[k + 1], dz = z[i] - bs[k + 2], rad = bs[k + 3], l2 = dx * dx + dy * dy + dz * dz;
                    if (l2 >= rad * rad || l2 < 1e-18) continue;
                    double f = rad / Math.Sqrt(l2);
                    x[i] = bs[k] + dx * f; y[i] = bs[k + 1] + dy * f; z[i] = bs[k + 2] + dz * f;
                }
                if (z[i] < Floor) z[i] = Floor;
            }
        }
        for (int i = 0; i < n; i++) P[i] = new Vector3d(x[i], y[i], z[i]);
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
