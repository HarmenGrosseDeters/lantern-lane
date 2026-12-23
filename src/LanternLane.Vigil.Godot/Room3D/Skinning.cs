using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// How strongly each bone pulls on each point of a mesh, computed from the mesh alone: heat flows from the nearest bone over the surface
/// (Baran and Popovic 2007, "Automatic rigging and animation of 3D characters", without their visibility test). It works on any
/// connected or unconnected mesh with shared corners, also one that was made elsewhere. The sparse solver is geometry3Sharp's.
/// </summary>
public static class Skinning
{
    public const int PerPoint = 4;

    /// <param name="mesh">Compact: vertex ids from 0 without gaps.</param>
    /// <param name="bones">Head and tail of every bone, in the pose of the mesh.</param>
    /// <param name="allowed">The bones that may pull on this mesh.</param>
    /// <param name="tight">Above 1 the joints bend over a shorter length.</param>
    /// <returns>For vertex v: Bone[4v..4v+3] and Weight[4v..4v+3], the weights sum to 1.</returns>
    public static (int[] Bone, float[] Weight) Weights(DMesh3 mesh, IReadOnlyList<(Vector3d Head, Vector3d Tail)> bones, IReadOnlyList<int> allowed, double tight = 1)
    {
        int n = mesh.VertexCount, m = allowed.Count;
        var bone = new int[n * PerPoint];
        var weight = new float[n * PerPoint];
        for (int i = 0; i < bone.Length; i++) bone[i] = allowed[0];
        if (m == 1)
        {
            for (int v = 0; v < n; v++) weight[v * PerPoint] = 1;
            return (bone, weight);
        }

        var area = new double[n];
        var edge = new Dictionary<(int, int), double>();
        foreach (int t in mesh.TriangleIndices())
        {
            var tri = mesh.GetTriangle(t);
            double twice = (mesh.GetVertex(tri.b) - mesh.GetVertex(tri.a)).Cross(mesh.GetVertex(tri.c) - mesh.GetVertex(tri.a)).Length;
            for (int k = 0; k < 3; k++)
            {
                int i = tri[k], j = tri[(k + 1) % 3], o = tri[(k + 2) % 3];
                area[i] += twice / 6;
                Vector3d a = mesh.GetVertex(i) - mesh.GetVertex(o), b = mesh.GetVertex(j) - mesh.GetVertex(o);
                double cot = a.Dot(b) / Math.Max(1e-12, a.Cross(b).Length);
                var key = i < j ? (i, j) : (j, i);
                edge[key] = edge.GetValueOrDefault(key) + 0.5 * cot;
            }
        }

        var solver = new SparseCholesky(n);
        var diagonal = new double[n];
        var heat = new double[n];
        var source = new double[m, n];
        foreach (var ((i, j), w) in edge)
        {
            // obtuse corners can make the weight negative, which would let a bone push
            double k = Math.Max(1e-6, w);
            solver.Add(i, j, -k);
            diagonal[i] += k;
            diagonal[j] += k;
        }
        var far = new double[m];
        for (int v = 0; v < n; v++)
        {
            var p = mesh.GetVertex(v);
            double near = double.MaxValue;
            for (int b = 0; b < m; b++)
            {
                var (head, tail) = bones[allowed[b]];
                far[b] = Math.Sqrt(new Segment3d(head, tail).DistanceSquared(p));
                near = Math.Min(near, far[b]);
            }
            heat[v] = tight * Math.Max(area[v], 1e-10) / Math.Pow(Math.Max(near, 0.01), 2);
            int ties = far.Count(d => d <= near * 1.05 + 1e-4);
            for (int b = 0; b < m; b++) if (far[b] <= near * 1.05 + 1e-4) source[b, v] = 1.0 / ties;
            solver.Add(v, v, diagonal[v] + heat[v]);
        }
        if (!solver.Factorize()) throw new InvalidOperationException("Skinning: " + solver.Error);

        var all = new double[m][];
        var rhs = new double[n];
        for (int b = 0; b < m; b++)
        {
            for (int v = 0; v < n; v++) rhs[v] = heat[v] * source[b, v];
            all[b] = new double[n];
            solver.Solve(rhs, all[b]);
        }
        for (int v = 0; v < n; v++)
        {
            var best = Enumerable.Range(0, m).OrderByDescending(b => all[b][v]).Take(PerPoint).ToArray();
            double sum = best.Sum(b => Math.Max(0, all[b][v]));
            for (int k = 0; k < best.Length; k++)
            {
                bone[v * PerPoint + k] = allowed[best[k]];
                weight[v * PerPoint + k] = (float)(Math.Max(0, all[best[k]][v]) / sum);
            }
        }
        return (bone, weight);
    }
}
