using g3;

namespace LanternLane.Vigil.Core.Vigil25DNext;

/// <summary>
/// Warps flat local 2.5D meshes onto a <see cref="BishopFrameCurve3d"/> manifold and builds
/// distortion-free curved stone terrain/balcony strips with beveled edges and vertex AO attributes.
/// Designed to remain engine-agnostic for direct graduation into <c>geometry3Sharp</c>.
/// </summary>
public static class CurveManifoldWarp3d
{
    private const float StoneMaterialTag = 0.25f;

    /// <summary>
    /// Warps a local-space <see cref="NextGenMeshBuffer"/> onto <paramref name="curve"/>,
    /// mapping each local vertex <c>(x = s, y, z)</c> to <c>curve.MapLocalToWorld(x, y, z + baseZOffset)</c>
    /// and rotating local normals into the local orthonormal Bishop frame.
    /// </summary>
    /// <param name="flatLocalMesh">Input mesh authored in local <c>(s, y, z)</c> coordinates.</param>
    /// <param name="curve">Target 3D curve manifold.</param>
    /// <param name="baseZOffset">Constant lateral offset added to every vertex <c>z</c> along <see cref="CurveFrame3d.Side"/>.</param>
    /// <param name="recomputeSmoothNormals">
    /// If <see langword="true"/>, recomputes area-weighted smooth vertex normals from the warped triangles
    /// (falling back to frame-rotated normals for degenerate vertices).
    /// </param>
    /// <param name="allowExtrapolation">
    /// If <see langword="true"/>, linearly extrapolates vertices whose local <c>x</c> lies outside <c>[0, curve.TotalLength]</c>.
    /// </param>
    public static NextGenMeshBuffer WarpBuffer(
        NextGenMeshBuffer flatLocalMesh,
        BishopFrameCurve3d curve,
        double baseZOffset = 0.0,
        bool recomputeSmoothNormals = false,
        bool allowExtrapolation = false)
    {
        ArgumentNullException.ThrowIfNull(flatLocalMesh);
        ArgumentNullException.ThrowIfNull(curve);
        if (!double.IsFinite(baseZOffset))
            throw new ArgumentException("Base Z offset must be finite.", nameof(baseZOffset));

        int vCount = flatLocalMesh.Positions.Count;
        if (flatLocalMesh.Normals.Count != vCount ||
            flatLocalMesh.Uvs.Count != vCount ||
            flatLocalMesh.Colors.Count != vCount)
        {
            throw new ArgumentException("Input mesh attribute lists must have identical counts.", nameof(flatLocalMesh));
        }

        var result = new NextGenMeshBuffer();
        if (vCount == 0)
            return result;

        for (int i = 0; i < vCount; i++)
        {
            Vector3d localPos = flatLocalMesh.Positions[i];
            Vector3d localN = flatLocalMesh.Normals[i];

            double s = double.IsFinite(localPos.x) ? localPos.x : 0.0;
            double y = double.IsFinite(localPos.y) ? localPos.y : 0.0;
            double z = (double.IsFinite(localPos.z) ? localPos.z : 0.0) + baseZOffset;

            CurveFrame3d frame = curve.SampleAtArcLength(s, allowExtrapolation);
            Vector3d worldPos = frame.LocalToWorld(y, z);

            Vector3d worldN = localN.IsFinite ? frame.RotateDirection(localN) : frame.Up;
            worldN = SafeNormalize(worldN, frame.Up);

            result.AddVertex(worldPos, worldN, flatLocalMesh.Uvs[i], flatLocalMesh.Colors[i]);
        }

        int indexCount = flatLocalMesh.Indices.Count - (flatLocalMesh.Indices.Count % 3);
        for (int i = 0; i < indexCount; i += 3)
        {
            int a = flatLocalMesh.Indices[i];
            int b = flatLocalMesh.Indices[i + 1];
            int c = flatLocalMesh.Indices[i + 2];
            if ((uint)a >= (uint)vCount || (uint)b >= (uint)vCount || (uint)c >= (uint)vCount)
                throw new ArgumentException($"Triangle index out of range at offset {i}.", nameof(flatLocalMesh));

            result.AddTriangle(a, b, c);
        }

        if (recomputeSmoothNormals && result.TriangleCount > 0)
            RecomputeSmoothNormalsInPlace(result);

        return result;
    }

    /// <summary>
    /// Builds a watertight, beveled 2.5D curved stone floor/balcony strip along <paramref name="curve"/>
    /// from <paramref name="s0"/> to <paramref name="s1"/>, with per-rail arc-length UVs,
    /// <c>COLOR.r</c> depth/height ambient occlusion, and <c>COLOR.g</c> upward rim bias.
    /// </summary>
    /// <param name="curve">Host 3D curve manifold.</param>
    /// <param name="s0">Start arc length along <paramref name="curve"/>.</param>
    /// <param name="s1">End arc length along <paramref name="curve"/>.</param>
    /// <param name="topY">Top walkable elevation along <see cref="CurveFrame3d.Up"/>.</param>
    /// <param name="thickness">Vertical thickness downward from <paramref name="topY"/>.</param>
    /// <param name="zBack">One lateral edge offset (typically background, e.g. negative).</param>
    /// <param name="zFront">Opposite lateral edge offset (typically foreground, e.g. positive).</param>
    /// <param name="segsPerMeter">Longitudinal subdivision density in segments per meter (clamped to at least 1).</param>
    public static NextGenMeshBuffer BuildCurvedTerrainStrip(
        BishopFrameCurve3d curve,
        double s0,
        double s1,
        double topY,
        double thickness,
        double zBack,
        double zFront,
        int segsPerMeter = 2)
    {
        ArgumentNullException.ThrowIfNull(curve);
        if (!double.IsFinite(s0) || !double.IsFinite(s1) ||
            !double.IsFinite(topY) || !double.IsFinite(thickness) ||
            !double.IsFinite(zBack) || !double.IsFinite(zFront))
        {
            throw new ArgumentException("Strip dimensions must be finite.");
        }

        var mesh = new NextGenMeshBuffer();

        double sStart = Math.Clamp(Math.Min(s0, s1), 0.0, curve.TotalLength);
        double sEnd = Math.Clamp(Math.Max(s0, s1), 0.0, curve.TotalLength);
        double zMin = Math.Min(zBack, zFront);
        double zMax = Math.Max(zBack, zFront);

        double spanS = sEnd - sStart;
        double spanZ = zMax - zMin;
        if (spanS <= 1e-6 || thickness <= 1e-6 || spanZ <= 1e-6)
            return mesh;

        int density = Math.Max(1, segsPerMeter);
        int segCount = Math.Max(1, (int)Math.Ceiling(spanS * density));
        int stationCount = segCount + 1;

        double yBot = topY - thickness;
        double bevel = Math.Min(0.08, Math.Min(thickness * 0.28, spanZ * 0.18));

        // Ordered so Quad(A0, B0, B1, A1) with A->B along +T yields outward local normal (0, -dz, +dy).
        ProfilePoint[] profile =
        {
            new(topY,         zMax - bevel), // 0: top-front bevel seam
            new(topY,         zMin + bevel), // 1: top-back bevel seam
            new(topY - bevel, zMin),         // 2: back upper bevel
            new(yBot + bevel, zMin),         // 3: back lower bevel
            new(yBot,         zMin + bevel), // 4: bottom-back bevel
            new(yBot,         zMax - bevel), // 5: bottom-front bevel
            new(yBot + bevel, zMax),         // 6: front lower bevel
            new(topY - bevel, zMax),         // 7: front upper bevel
        };

        int faceCount = profile.Length;

        var frames = new CurveFrame3d[stationCount];
        for (int i = 0; i < stationCount; i++)
        {
            double s = sStart + (spanS * i) / segCount;
            frames[i] = curve.SampleAtArcLength(s);
        }

        // Accumulate true 3D arc length along each profile rail to avoid UV stretching on outer/inner curves.
        var railPositions = new Vector3d[stationCount, faceCount];
        var railArc = new double[stationCount, faceCount];
        for (int k = 0; k < faceCount; k++)
        {
            double py = profile[k].Y;
            double pz = profile[k].Z;
            railPositions[0, k] = frames[0].LocalToWorld(py, pz);
            railArc[0, k] = 0.0;

            for (int i = 1; i < stationCount; i++)
            {
                Vector3d p = frames[i].LocalToWorld(py, pz);
                railPositions[i, k] = p;
                railArc[i, k] = railArc[i - 1, k] + p.Distance(railPositions[i - 1, k]);
            }
        }

        // Cumulative cross-section perimeter distance for isotropic 1 UV unit = 1 meter mapping.
        var profileV = new double[faceCount + 1];
        for (int k = 0; k < faceCount; k++)
        {
            ProfilePoint a = profile[k];
            ProfilePoint b = profile[(k + 1) % faceCount];
            double dy = b.Y - a.Y;
            double dz = b.Z - a.Z;
            profileV[k + 1] = profileV[k] + Math.Sqrt(dy * dy + dz * dz);
        }

        // Build each faceted side/bevel ribbon with hard cross-section creases and smooth curvature along S.
        for (int k = 0; k < faceCount; k++)
        {
            int kNext = (k + 1) % faceCount;
            ProfilePoint p0 = profile[k];
            ProfilePoint p1 = profile[kNext];

            double dy = p1.Y - p0.Y;
            double dz = p1.Z - p0.Z;
            Vector3d localN = SafeNormalize(new Vector3d(0.0, -dz, dy), Vector3d.AxisY);

            double v0 = profileV[k];
            double v1 = profileV[k + 1];

            Vector4f c0 = BuildStoneColor(p0.Y, p0.Z, yBot, topY, zMin, zMax, localN.y);
            Vector4f c1 = BuildStoneColor(p1.Y, p1.Z, yBot, topY, zMin, zMax, localN.y);

            int baseVertex = mesh.VertexCount;
            for (int i = 0; i < stationCount; i++)
            {
                Vector3d worldN = SafeNormalize(frames[i].RotateDirection(localN), frames[i].Up);
                mesh.AddVertex(railPositions[i, k], worldN, new Vector2d(railArc[i, k], v0), c0);
                mesh.AddVertex(railPositions[i, kNext], worldN, new Vector2d(railArc[i, kNext], v1), c1);
            }

            for (int i = 0; i < segCount; i++)
            {
                int a0 = baseVertex + i * 2;
                int a1 = a0 + 1;
                int b0 = a0 + 2;
                int b1 = a0 + 3;
                mesh.AddQuad(a0, b0, b1, a1);
            }
        }

        // Closed start cap (normal = -Tangent) and end cap (normal = +Tangent).
        double midY = 0.5 * (yBot + topY);
        double midZ = 0.5 * (zMin + zMax);

        AddEndCap(mesh, frames[0], profile, midY, midZ, yBot, topY, zMin, zMax, outwardSign: -1.0);
        AddEndCap(mesh, frames[^1], profile, midY, midZ, yBot, topY, zMin, zMax, outwardSign: +1.0);

        return mesh;
    }

    private static void AddEndCap(
        NextGenMeshBuffer mesh,
        CurveFrame3d frame,
        ProfilePoint[] profile,
        double midY,
        double midZ,
        double yBot,
        double topY,
        double zMin,
        double zMax,
        double outwardSign)
    {
        Vector3d capN = SafeNormalize(frame.Tangent * outwardSign, outwardSign < 0.0 ? -frame.Tangent : frame.Tangent);
        Vector4f centerColor = BuildStoneColor(midY, midZ, yBot, topY, zMin, zMax, localNormalY: 0.0);
        int centerId = mesh.AddVertex(
            frame.LocalToWorld(midY, midZ),
            capN,
            new Vector2d(midZ - zMin, midY - yBot),
            centerColor);

        int ringStart = mesh.VertexCount;
        for (int k = 0; k < profile.Length; k++)
        {
            ProfilePoint p = profile[k];
            Vector4f col = BuildStoneColor(p.Y, p.Z, yBot, topY, zMin, zMax, localNormalY: 0.0);
            mesh.AddVertex(
                frame.LocalToWorld(p.Y, p.Z),
                capN,
                new Vector2d(p.Z - zMin, p.Y - yBot),
                col);
        }

        // In profile order P0->P1 (+U, +S)->(+U, -S): (P0 - C) × (P1 - C) points along -Tangent.
        for (int k = 0; k < profile.Length; k++)
        {
            int a = ringStart + k;
            int b = ringStart + ((k + 1) % profile.Length);
            if (outwardSign < 0.0)
                mesh.AddTriangle(centerId, a, b);
            else
                mesh.AddTriangle(centerId, b, a);
        }
    }

    private static Vector4f BuildStoneColor(
        double y,
        double z,
        double yBot,
        double topY,
        double zMin,
        double zMax,
        double localNormalY)
    {
        double depthT = Math.Clamp((z - zMin) / Math.Max(1e-9, zMax - zMin), 0.0, 1.0);
        double heightT = Math.Clamp((y - yBot) / Math.Max(1e-9, topY - yBot), 0.0, 1.0);

        float ao = (float)Math.Clamp((0.42 + 0.58 * depthT) * (0.55 + 0.45 * heightT), 0.0, 1.0);
        float rim = (float)Math.Clamp(0.5 + 0.5 * localNormalY, 0.0, 1.0);
        return new Vector4f(ao, rim, StoneMaterialTag, 1.0f);
    }

    private static void RecomputeSmoothNormalsInPlace(NextGenMeshBuffer mesh)
    {
        int vCount = mesh.VertexCount;
        var accum = new Vector3d[vCount];

        int triCount = mesh.TriangleCount;
        for (int t = 0; t < triCount; t++)
        {
            int baseIdx = t * 3;
            int i0 = mesh.Indices[baseIdx];
            int i1 = mesh.Indices[baseIdx + 1];
            int i2 = mesh.Indices[baseIdx + 2];

            Vector3d e1 = mesh.Positions[i1] - mesh.Positions[i0];
            Vector3d e2 = mesh.Positions[i2] - mesh.Positions[i0];
            Vector3d faceN = e1.Cross(e2);
            if (faceN.IsFinite && faceN.LengthSquared > 1e-30)
            {
                accum[i0] += faceN;
                accum[i1] += faceN;
                accum[i2] += faceN;
            }
        }

        for (int i = 0; i < vCount; i++)
        {
            if (accum[i].IsFinite && accum[i].LengthSquared > 1e-30)
                mesh.Normals[i] = accum[i].Normalized;
        }
    }

    private static Vector3d SafeNormalize(Vector3d v, Vector3d fallback)
    {
        if (v.IsFinite && v.LengthSquared > 1e-24)
            return v.Normalized;
        return fallback;
    }

    private readonly record struct ProfilePoint(double Y, double Z);
}
