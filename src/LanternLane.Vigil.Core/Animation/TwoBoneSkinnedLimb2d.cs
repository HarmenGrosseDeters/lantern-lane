using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Animation;

/// <summary>
/// True 2-Bone Linear Blend Skinning (LBS) over a continuous <see cref="QualityMesh2"/> limb mesh.
/// Each vertex carries smooth blend weights (w0, w1) across the joint (shoulder→elbow→hand or
/// hip→knee→foot) so bent arms and legs deform smoothly with zero capsule seams and a built-in
/// flip-oracle guard!
/// </summary>
public sealed class TwoBoneSkinnedLimb2d
{
    public PolygonMesh2d Mesh { get; }
    public double Bone0Length { get; }
    public double Bone1Length { get; }

    private readonly Vector2d[] localInBone0;
    private readonly Vector2d[] localInBone1;
    private readonly double[] weight0;
    private readonly double[] weight1;

    public TwoBoneSkinnedLimb2d(
        double bone0Length,
        double bone1Length,
        double rootRadius,
        double jointRadius,
        double tipRadius)
    {
        Bone0Length = bone0Length;
        Bone1Length = bone1Length;
        double total = bone0Length + bone1Length;

        // Build a continuous tapered sleeve outline covering bone0 + joint + bone1
        var ring = new List<Vector2d>
        {
            new(-rootRadius * 0.55, 0.0),
            new(0.0, -rootRadius),
            new(bone0Length * 0.55, -(rootRadius * 0.45 + jointRadius * 0.55)),
            new(bone0Length, -jointRadius),
            new(bone0Length + bone1Length * 0.55, -(jointRadius * 0.45 + tipRadius * 0.55)),
            new(total, -tipRadius),
            new(total + tipRadius * 0.55, 0.0),
            new(total, tipRadius),
            new(bone0Length + bone1Length * 0.55, (jointRadius * 0.45 + tipRadius * 0.55)),
            new(bone0Length, jointRadius),
            new(bone0Length * 0.55, (rootRadius * 0.45 + jointRadius * 0.55)),
            new(0.0, rootRadius)
        };

        Mesh = PolygonMeshBuilder.BuildFromRing(ring, minAngle: 22.0, maxArea: Math.Max(0.008, total * rootRadius * 0.30));

        int vc = Mesh.VertexCount;
        localInBone0 = new Vector2d[vc];
        localInBone1 = new Vector2d[vc];
        weight0 = new double[vc];
        weight1 = new double[vc];

        // Smooth Hermite blend zone around the elbow/knee joint
        double blendHalf = Math.Max(0.04, Math.Min(bone0Length, bone1Length) * 0.34);
        for (int i = 0; i < vc; i++)
        {
            var r = Mesh.RestPositions[i];
            localInBone0[i] = r;
            localInBone1[i] = new Vector2d(r.x - bone0Length, r.y);

            double t = Math.Clamp((r.x - (bone0Length - blendHalf)) / (2.0 * blendHalf), 0.0, 1.0);
            double smooth = t * t * (3.0 - 2.0 * t); // smoothstep: 0 on upper limb, 1 on lower limb
            weight1[i] = smooth;
            weight0[i] = 1.0 - smooth;
        }
    }

    /// <summary>
    /// Deforms the continuous limb mesh via Linear Blend Skinning between (root -> joint) and (joint -> end).
    /// </summary>
    public bool Apply(Vector2d root, Vector2d joint, Vector2d end)
    {
        var d0 = joint - root;
        var d1 = end - joint;
        double len0 = Math.Max(1e-4, d0.Length);
        double len1 = Math.Max(1e-4, d1.Length);

        var x0 = d0 / len0;
        var y0 = new Vector2d(-x0.y, x0.x);
        double s0 = len0 / Bone0Length;

        var x1 = d1 / len1;
        var y1 = new Vector2d(-x1.y, x1.x);
        double s1 = len1 / Bone1Length;

        var next = new Vector2d[Mesh.VertexCount];
        for (int i = 0; i < next.Length; i++)
        {
            var p0 = root + x0 * (localInBone0[i].x * s0) + y0 * localInBone0[i].y;
            var p1 = joint + x1 * (localInBone1[i].x * s1) + y1 * localInBone1[i].y;
            next[i] = p0 * weight0[i] + p1 * weight1[i];
        }

        // Flip-oracle guard: if an extreme hairpin fold would invert a crease triangle,
        // smoothly relax the lower-bone bend angle until every triangle has strictly positive area.
        if (HasFlippedTriangle(next))
        {
            for (int relax = 1; relax <= 8; relax++)
            {
                double blend = relax / 8.0;
                var rx1 = (x1 * (1.0 - blend) + x0 * blend);
                if (rx1.LengthSquared < 1e-12) rx1 = x0;
                else rx1.Normalize();
                var ry1 = new Vector2d(-rx1.y, rx1.x);

                for (int i = 0; i < next.Length; i++)
                {
                    var p0 = root + x0 * (localInBone0[i].x * s0) + y0 * localInBone0[i].y;
                    var p1 = joint + rx1 * (localInBone1[i].x * s1) + ry1 * localInBone1[i].y;
                    next[i] = p0 * weight0[i] + p1 * weight1[i];
                }
                if (!HasFlippedTriangle(next)) break;
            }
        }

        Array.Copy(next, Mesh.Positions, next.Length);
        return Mesh.CountFlippedTriangles() == 0;
    }

    private bool HasFlippedTriangle(Vector2d[] verts)
    {
        for (int ti = 0; ti < Mesh.Triangles.Length; ti++)
        {
            var tr = Mesh.Triangles[ti];
            if (PolygonMesh2d.TriSignedArea(verts[tr.a], verts[tr.b], verts[tr.c]) <= 0.0)
                return true;
        }
        return false;
    }
}
