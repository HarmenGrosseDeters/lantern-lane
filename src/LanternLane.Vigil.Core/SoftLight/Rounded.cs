using g3;
using gs;

namespace LanternLane.Vigil.Core.SoftLight;

/// <summary>
/// A cut-out shape that looks round at its edges: triangles, and for every corner the way the surface faces there. In the middle it looks at the viewer,
/// at the edge outwards. Distances and directions come from PolygonGradient2d of geometry3Sharp.
/// </summary>
public sealed record Rounded(Vector2d[] Points, Index3i[] Triangles, Vector2d[] Tilt)
{
    /// <param name="wide">How far the rounding goes in from the edge.</param>
    /// <param name="fine">The longest edge of a triangle.</param>
    public static Rounded Of(GeneralPolygon2d shape, double wide, double fine)
    {
        var g = new PolygonGradient2d { GeneralPolygon = shape, TargetEdgeLength = fine, UseStraightSkeletonMaxDepth = false };
        if (!g.Compute() || g.Mesh is not { } mesh) throw new ArgumentException("This outline cannot be rounded: " + g.Error);
        var tilt = new Vector2d[mesh.Vertices.Count];
        for (int i = 0; i < tilt.Length; i++)
        {
            // a quarter of a circle: steep at the edge, flat after a while
            double t = Math.Clamp(g.BoundaryDistances![i] / wide, 0, 1);
            tilt[i] = g.InwardNormals![i] * -(1 - t);
        }
        return new Rounded(mesh.Vertices.ToArray(), mesh.Triangles.ToArray(), tilt);
    }
}
