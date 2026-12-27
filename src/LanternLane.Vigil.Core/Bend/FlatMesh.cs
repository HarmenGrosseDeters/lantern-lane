using g3;

namespace LanternLane.Vigil.Core.Bend;

/// <summary>A painted part covered with triangles. Places are pixels of the painting, counted from the first joint of the part.</summary>
public sealed record FlatMesh(Vector2d[] Points, Index3i[] Triangles)
{
    /// <summary>Clean triangles inside an outline, small enough to bend.</summary>
    public static FlatMesh Cover(IReadOnlyList<Vector2d> outline, double largest)
    {
        var input = new ConstrainedMesh2Input();
        input.Points.AddRange(outline);
        input.Rings.Add(new Mesh2Ring(Enumerable.Range(0, outline.Count).ToArray()));
        var made = new QualityMesh2 { MinAngle = 25, MaxArea = largest, Conforming = true }.Compute(input);
        if (made.Mesh is null) throw new InvalidOperationException($"no triangles for this outline: {made.FailureKind} {made.FailureDetail}");
        // the mesher keeps input points that no triangle uses
        var place = new Dictionary<int, int>();
        var points = new List<Vector2d>();
        int Corner(int v)
        {
            if (place.TryGetValue(v, out int i)) return i;
            points.Add(made.Mesh.Vertices[v]);
            return place[v] = points.Count - 1;
        }
        var triangles = made.Mesh.Triangles.Select(t => new Index3i(Corner(t.a), Corner(t.b), Corner(t.c))).ToArray();
        return new FlatMesh(points.ToArray(), triangles);
    }

    /// <summary>
    /// How much each bone pulls each point. A bone reaches from joint i to joint i + 1, and the nearest one pulls most. The sum is always one.
    /// </summary>
    public double[][] Pulls(IReadOnlyList<Vector2d> joints)
    {
        var pulls = new double[joints.Count - 1][];
        for (int b = 0; b < pulls.Length; b++) pulls[b] = new double[Points.Length];
        for (int i = 0; i < Points.Length; i++)
        {
            double sum = 0;
            for (int b = 0; b < pulls.Length; b++)
            {
                double d2 = new Segment2d(joints[b], joints[b + 1]).DistanceSquared(Points[i]) + 4;
                sum += pulls[b][i] = 1 / (d2 * d2);
            }
            for (int b = 0; b < pulls.Length; b++) pulls[b][i] /= sum;
        }
        return pulls;
    }
}
