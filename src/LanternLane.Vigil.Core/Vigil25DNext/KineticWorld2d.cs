using g3;

namespace LanternLane.Vigil.Core.Vigil25DNext;

/// <summary>
/// Pure deterministic geometry utilities and kinetic 2.5D simulation systems:
/// Voronoi painterly polygon fracture, tearable Verlet velvet cloth, Mean-Value Coordinates
/// flora cage skinning, and procedural meshing brass spur gears.
/// Designed without engine dependencies for direct graduation into geometry3Sharp.
/// </summary>
internal struct DeterministicRng32
{
    private ulong _state;

    public DeterministicRng32(uint seed)
    {
        _state = seed == 0u ? 0x9E3779B97F4A7C15UL : ((ulong)seed << 32) ^ (seed * 0xBF58476D1CE4E5B9UL);
    }

    public ulong NextU64()
    {
        ulong z = (_state += 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Returns a uniform value in [0, 1).</summary>
    public double NextDouble()
    {
        return (NextU64() >> 11) * (1.0 / (1UL << 53));
    }

    public double Range(double min, double max)
    {
        return min + (max - min) * NextDouble();
    }
}

/// <summary>
/// A single convex stone/glass shard produced by <see cref="PolygonFractureSim2d.FractureConvexPolygon"/>.
/// Vertices of <see cref="LocalPoly"/> are centered at the shard's centroid in CCW order.
/// </summary>
public sealed class FractureShard2d
{
    internal double SettleTimer;

    /// <summary>Convex CCW shard polygon re-centered at its centroid.</summary>
    public Polygon2d LocalPoly { get; }

    /// <summary>Current centroid position in 2D world space.</summary>
    public Vector2d Position { get; set; }

    /// <summary>Current linear velocity in 2D world space.</summary>
    public Vector2d Velocity { get; set; }

    /// <summary>Current planar rotation in radians.</summary>
    public double Angle { get; set; }

    /// <summary>Current angular velocity in radians per second.</summary>
    public double AngularVelocity { get; set; }

    /// <summary>Mass proportional to shard area.</summary>
    public double Mass { get; }

    /// <summary>True once the shard has come to rest on the floor.</summary>
    public bool Settled { get; set; }

    /// <summary>Original centroid inside the unfractured parent polygon (used to preserve world UVs).</summary>
    public Vector2d RestCentroid { get; }

    /// <summary>Per-edge flag: true if edge i->(i+1)%n originated from an internal Voronoi fracture cut.</summary>
    public IReadOnlyList<bool> EdgeIsFracture { get; }

    /// <summary>Maximum vertex distance from the centroid.</summary>
    public double BoundingRadius { get; }

    /// <summary>Unsigned polygon area.</summary>
    public double Area { get; }

    public FractureShard2d(
        Polygon2d localPoly,
        Vector2d restCentroid,
        Vector2d velocity,
        double angularVelocity,
        bool[] edgeIsFracture)
    {
        LocalPoly = localPoly ?? throw new ArgumentNullException(nameof(localPoly));
        RestCentroid = restCentroid;
        Position = restCentroid;
        Velocity = velocity;
        Angle = 0.0;
        AngularVelocity = angularVelocity;
        Area = Math.Max(0.0, localPoly.Area);
        Mass = Math.Max(Area, 1e-6);
        EdgeIsFracture = edgeIsFracture ?? Array.Empty<bool>();

        double maxR2 = 0.0;
        for (int i = 0; i < localPoly.VertexCount; i++)
        {
            double r2 = localPoly[i].LengthSquared;
            if (r2 > maxR2)
                maxR2 = r2;
        }
        BoundingRadius = Math.Sqrt(maxR2);
    }

    /// <summary>
    /// Allocates and builds a beveled 2.5D stone/glass mesh for this shard centered on Z = 0,
    /// preserving original parent world UVs and writing fresh fracture-edge AO into COLOR.r.
    /// </summary>
    public NextGenMeshBuffer BuildShardMesh(double depthZ, double uvScale)
    {
        var dst = new NextGenMeshBuffer();
        BuildShardMesh(dst, depthZ, uvScale);
        return dst;
    }

    /// <summary>
    /// Appends a beveled 2.5D stone/glass mesh for this shard centered on Z = 0 into <paramref name="dst"/>.
    /// COLOR.r stores AO (interior brightest, fresh fracture rims deeper crevice AO),
    /// COLOR.g stores upward normal bias, COLOR.b tags fresh fracture edges (1.0 vs 0.0).
    /// </summary>
    public void BuildShardMesh(NextGenMeshBuffer dst, double depthZ, double uvScale)
    {
        ArgumentNullException.ThrowIfNull(dst);

        int n = LocalPoly.VertexCount;
        if (n < 3)
            return;

        double safeDepth = double.IsFinite(depthZ) && depthZ > 0.0 ? depthZ : 0.0;
        double safeUvScale = double.IsFinite(uvScale) ? uvScale : 1.0;
        double halfZ = safeDepth * 0.5;

        // Compute minimum distance from centroid to any edge (guaranteed > 0 for non-degenerate convex CCW polygon).
        double minEdgeDist = double.MaxValue;
        for (int i = 0; i < n; i++)
        {
            Vector2d a = LocalPoly[i];
            Vector2d b = LocalPoly[(i + 1) % n];
            Vector2d e = b - a;
            double len = e.Length;
            if (len > 1e-12)
            {
                // For CCW polygon, centroid (0,0) lies to the left of (b - a), so cross((b-a), -a) / len is positive distance.
                double dist = e.Cross(-a) / len;
                if (dist > 0.0 && dist < minEdgeDist)
                    minEdgeDist = dist;
            }
        }
        if (minEdgeDist == double.MaxValue)
            minEdgeDist = 0.0;

        bool hasDepth = safeDepth > 1e-9;
        double bevelZ = hasDepth ? Math.Min(halfZ * 0.35, minEdgeDist * 0.35) : 0.0;
        double bevelScale = (hasDepth && minEdgeDist > 1e-9)
            ? Math.Clamp(1.0 - (bevelZ / minEdgeDist) * 0.60, 0.72, 1.0)
            : 1.0;
        bool hasBevel = hasDepth && bevelZ > 1e-9 && bevelScale < 0.9999;

        double frontOuterZ = hasBevel ? (halfZ - bevelZ) : halfZ;
        var frontN = new Vector3d(0.0, 0.0, 1.0);
        var backN = new Vector3d(0.0, 0.0, -1.0);

        bool VertexTouchesFracture(int idx)
        {
            int prev = (idx - 1 + n) % n;
            bool fPrev = prev < EdgeIsFracture.Count && EdgeIsFracture[prev];
            bool fCurr = idx < EdgeIsFracture.Count && EdgeIsFracture[idx];
            return fPrev || fCurr;
        }

        // Front face fan from centroid (always strictly inside convex polygon).
        int frontCenter = dst.AddVertex(
            new Vector3d(0.0, 0.0, halfZ),
            frontN,
            RestCentroid * safeUvScale,
            new Vector4f(1.0f, 0.5f, 0.0f, 1.0f));

        int[] innerFrontIds = new int[n];
        for (int i = 0; i < n; i++)
        {
            Vector2d lp = LocalPoly[i] * bevelScale;
            bool fracTouch = VertexTouchesFracture(i);
            float ao = fracTouch ? 0.78f : 0.90f;
            float tag = fracTouch ? 0.5f : 0.0f;
            innerFrontIds[i] = dst.AddVertex(
                new Vector3d(lp.x, lp.y, halfZ),
                frontN,
                (RestCentroid + lp) * safeUvScale,
                new Vector4f(ao, 0.5f, tag, 1.0f));
        }

        for (int i = 0; i < n; i++)
        {
            dst.AddTriangle(frontCenter, innerFrontIds[i], innerFrontIds[(i + 1) % n]);
        }

        if (!hasDepth)
            return;

        // Beveled transition skirt from inner front face to outer perimeter edge.
        double accumPerim = 0.0;
        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            Vector2d a = LocalPoly[i];
            Vector2d b = LocalPoly[next];
            Vector2d edge = b - a;
            double edgeLen = edge.Length;
            if (edgeLen <= 1e-12)
                continue;

            bool isFrac = i < EdgeIsFracture.Count && EdgeIsFracture[i];
            float fracTag = isFrac ? 1.0f : 0.0f;
            Vector2d outN2 = edge.Perp / edgeLen; // CCW right-perp points outward.

            if (hasBevel)
            {
                Vector2d ai = a * bevelScale;
                Vector2d bi = b * bevelScale;
                var b0 = new Vector3d(ai.x, ai.y, halfZ);
                var b1 = new Vector3d(a.x, a.y, frontOuterZ);
                var b2 = new Vector3d(b.x, b.y, frontOuterZ);
                var b3 = new Vector3d(bi.x, bi.y, halfZ);

                Vector3d bevelN = (b1 - b0).Cross(b2 - b0).Normalized;
                if (bevelN.LengthSquared < 0.5)
                    bevelN = new Vector3d(outN2.x, outN2.y, 1.0).Normalized;

                float upBias = (float)Math.Clamp(bevelN.y * 0.5 + 0.5, 0.0, 1.0);
                float innerAo = isFrac ? 0.72f : 0.90f;
                float outerAo = isFrac ? 0.54f : 0.80f;

                int vb0 = dst.AddVertex(b0, bevelN, (RestCentroid + ai) * safeUvScale, new Vector4f(innerAo, upBias, fracTag, 1.0f));
                int vb1 = dst.AddVertex(b1, bevelN, (RestCentroid + a) * safeUvScale, new Vector4f(outerAo, upBias, fracTag, 1.0f));
                int vb2 = dst.AddVertex(b2, bevelN, (RestCentroid + b) * safeUvScale, new Vector4f(outerAo, upBias, fracTag, 1.0f));
                int vb3 = dst.AddVertex(b3, bevelN, (RestCentroid + bi) * safeUvScale, new Vector4f(innerAo, upBias, fracTag, 1.0f));
                dst.AddQuad(vb0, vb1, vb2, vb3);
            }

            // Extruded 3D stone side rim.
            var sideN = new Vector3d(outN2.x, outN2.y, 0.0);
            float sideUp = (float)Math.Clamp(sideN.y * 0.5 + 0.5, 0.0, 1.0);
            float sideAoFront = isFrac ? 0.58f : 0.82f;
            float sideAoBack = isFrac ? 0.44f : 0.68f;

            double u0 = accumPerim * safeUvScale;
            double u1 = (accumPerim + edgeLen) * safeUvScale;
            double vFront = frontOuterZ * safeUvScale;
            double vBack = -halfZ * safeUvScale;

            int s0 = dst.AddVertex(new Vector3d(a.x, a.y, frontOuterZ), sideN, new Vector2d(u0, vFront), new Vector4f(sideAoFront, sideUp, fracTag, 1.0f));
            int s1 = dst.AddVertex(new Vector3d(a.x, a.y, -halfZ), sideN, new Vector2d(u0, vBack), new Vector4f(sideAoBack, sideUp, fracTag, 1.0f));
            int s2 = dst.AddVertex(new Vector3d(b.x, b.y, -halfZ), sideN, new Vector2d(u1, vBack), new Vector4f(sideAoBack, sideUp, fracTag, 1.0f));
            int s3 = dst.AddVertex(new Vector3d(b.x, b.y, frontOuterZ), sideN, new Vector2d(u1, vFront), new Vector4f(sideAoFront, sideUp, fracTag, 1.0f));
            dst.AddQuad(s0, s1, s2, s3);

            accumPerim += edgeLen;
        }

        // Closed back face fan (reversed winding for -Z normal).
        int backCenter = dst.AddVertex(
            new Vector3d(0.0, 0.0, -halfZ),
            backN,
            RestCentroid * safeUvScale,
            new Vector4f(0.65f, 0.5f, 0.0f, 1.0f));

        int[] backIds = new int[n];
        for (int i = 0; i < n; i++)
        {
            Vector2d lp = LocalPoly[i];
            bool fracTouch = VertexTouchesFracture(i);
            backIds[i] = dst.AddVertex(
                new Vector3d(lp.x, lp.y, -halfZ),
                backN,
                (RestCentroid + lp) * safeUvScale,
                new Vector4f(fracTouch ? 0.50f : 0.65f, 0.5f, fracTouch ? 0.5f : 0.0f, 1.0f));
        }

        for (int i = 0; i < n; i++)
        {
            dst.AddTriangle(backCenter, backIds[(i + 1) % n], backIds[i]);
        }
    }
}

/// <summary>
/// Deterministic Voronoi half-plane convex polygon fracture generator and 2D rigid-body rubble stepper.
/// Uses canonical Sutherland-Hodgman bisector clipping so sibling shard areas conserve the parent area.
/// </summary>
public static class PolygonFractureSim2d
{
    private readonly struct ClipVertex
    {
        public readonly Vector2d Pos;
        public readonly bool OutgoingIsFracture;

        public ClipVertex(Vector2d pos, bool outgoingIsFracture)
        {
            Pos = pos;
            OutgoingIsFracture = outgoingIsFracture;
        }
    }

    /// <summary>
    /// Shatters a convex 2D polygon into up to <paramref name="shardCount"/> convex CCW shards using
    /// Voronoi cells clustered toward <paramref name="impactLocal"/>.
    /// </summary>
    public static List<FractureShard2d> FractureConvexPolygon(
        Polygon2d poly,
        Vector2d impactLocal,
        int shardCount,
        uint seed)
    {
        var result = new List<FractureShard2d>();
        if (poly == null || poly.VertexCount < 3 || shardCount < 1)
            return result;

        var baseVerts = SanitizeConvexCcw(poly);
        if (baseVerts.Count < 3)
            return result;

        double totalArea = ComputeSignedArea(baseVerts);
        if (totalArea <= 1e-12 || !double.IsFinite(totalArea))
            return result;

        Vector2d polyCentroid = ComputeCentroid(baseVerts);
        AxisAlignedBox2d bounds = AxisAlignedBox2d.Empty;
        for (int i = 0; i < baseVerts.Count; i++)
            bounds.Contain(baseVerts[i]);
        double diag = Math.Max(bounds.DiagonalLength, 1e-6);
        double dedupEpsSq = (diag * 1e-9) * (diag * 1e-9);

        if (shardCount == 1)
        {
            var localVerts = new List<Vector2d>(baseVerts.Count);
            var flags = new bool[baseVerts.Count];
            for (int i = 0; i < baseVerts.Count; i++)
                localVerts.Add(baseVerts[i] - polyCentroid);
            result.Add(new FractureShard2d(new Polygon2d(localVerts), polyCentroid, Vector2d.Zero, 0.0, flags));
            return result;
        }

        Vector2d safeImpact = impactLocal.IsFinite ? impactLocal : polyCentroid;
        Vector2d siteOrigin = EnsureStrictlyInside(baseVerts, safeImpact, polyCentroid);

        var rng = new DeterministicRng32(seed);
        var sites = GenerateImpactBiasedSites(baseVerts, siteOrigin, shardCount, diag, ref rng);
        if (sites.Count <= 1)
        {
            var localVerts = new List<Vector2d>(baseVerts.Count);
            var flags = new bool[baseVerts.Count];
            for (int i = 0; i < baseVerts.Count; i++)
                localVerts.Add(baseVerts[i] - polyCentroid);
            result.Add(new FractureShard2d(new Polygon2d(localVerts), polyCentroid, Vector2d.Zero, 0.0, flags));
            return result;
        }

        var initialClip = new List<ClipVertex>(baseVerts.Count);
        for (int i = 0; i < baseVerts.Count; i++)
            initialClip.Add(new ClipVertex(baseVerts[i], false));

        var cellA = new List<ClipVertex>(baseVerts.Count + 8);
        var cellB = new List<ClipVertex>(baseVerts.Count + 8);

        for (int i = 0; i < sites.Count; i++)
        {
            cellA.Clear();
            cellA.AddRange(initialClip);

            for (int j = 0; j < sites.Count; j++)
            {
                if (i == j || cellA.Count < 3)
                    continue;

                // Canonical bisector ordering ensures adjacent cells evaluate the exact same plane expression.
                int lo = i < j ? i : j;
                int hi = i < j ? j : i;
                bool keepPositive = i == lo;

                Vector2d mid = 0.5 * (sites[lo] + sites[hi]);
                Vector2d n = sites[lo] - sites[hi];
                double nLen = n.Length;
                if (nLen <= 1e-12)
                    continue;
                n /= nLen;

                ClipHalfPlane(cellA, mid, n, keepPositive, dedupEpsSq, cellB);
                (cellA, cellB) = (cellB, cellA);
            }

            if (cellA.Count < 3)
                continue;

            var worldVerts = new List<Vector2d>(cellA.Count);
            for (int k = 0; k < cellA.Count; k++)
                worldVerts.Add(cellA[k].Pos);

            double cellArea = ComputeSignedArea(worldVerts);
            if (cellArea <= totalArea * 1e-9 || !double.IsFinite(cellArea))
                continue;

            Vector2d centroid = ComputeCentroid(worldVerts);
            var localVerts = new List<Vector2d>(cellA.Count);
            var flags = new bool[cellA.Count];
            for (int k = 0; k < cellA.Count; k++)
            {
                localVerts.Add(cellA[k].Pos - centroid);
                flags[k] = cellA[k].OutgoingIsFracture;
            }

            Vector2d radial = centroid - siteOrigin;
            double dist = radial.Length;
            Vector2d dir;
            if (dist > diag * 1e-4)
            {
                dir = radial / dist;
            }
            else
            {
                double ang = rng.Range(0.0, Math.PI * 2.0);
                dir = Vector2d.FromAngleRad(ang);
            }

            double proximity = 1.0 - Math.Clamp(dist / diag, 0.0, 1.0);
            double speed = (0.7 + 2.2 * proximity) * rng.Range(0.82, 1.22);
            Vector2d vel = dir * speed + new Vector2d(0.0, 0.8 + 1.4 * proximity);
            double spin = (dir.x >= 0.0 ? -1.0 : 1.0) * rng.Range(0.6, 3.8) * (0.4 + proximity);

            result.Add(new FractureShard2d(new Polygon2d(localVerts), centroid, vel, spin, flags));
        }

        return result;
    }

    /// <summary>
    /// Advances fracture shards deterministically under gravity, 2D rigid-corner floor bounce,
    /// Coulomb friction, and angular settle damping.
    /// </summary>
    public static void StepShards(IList<FractureShard2d> shards, double dt, double floorY)
    {
        StepShards(shards, dt, floorY, -9.81);
    }

    /// <summary>
    /// Advances fracture shards deterministically with configurable vertical gravity.
    /// </summary>
    public static void StepShards(IList<FractureShard2d> shards, double dt, double floorY, double gravity)
    {
        if (shards == null || shards.Count == 0 || !double.IsFinite(dt) || dt <= 0.0 || !double.IsFinite(floorY))
            return;

        double safeGravity = double.IsFinite(gravity) ? gravity : -9.81;
        const double maxStep = 1.0 / 60.0;
        double remaining = Math.Min(dt, 1.0);

        while (remaining > 1e-9)
        {
            double h = remaining > maxStep ? maxStep : remaining;
            remaining -= h;

            for (int i = 0; i < shards.Count; i++)
            {
                FractureShard2d s = shards[i];
                if (s == null || s.Settled || s.LocalPoly.VertexCount < 3)
                    continue;

                Vector2d vel = s.Velocity;
                double omega = s.AngularVelocity;
                Vector2d pos = s.Position;
                double angle = s.Angle;

                vel.y += safeGravity * h;
                pos += vel * h;
                angle += omega * h;

                double cos = Math.Cos(angle);
                double sin = Math.Sin(angle);

                int vc = s.LocalPoly.VertexCount;
                double minY = double.MaxValue;
                for (int k = 0; k < vc; k++)
                {
                    Vector2d lv = s.LocalPoly[k];
                    double wy = pos.y + (lv.x * sin + lv.y * cos);
                    if (wy < minY)
                        minY = wy;
                }

                if (minY <= floorY)
                {
                    pos.y += floorY - minY;

                    double rxSum = 0.0;
                    int contactCount = 0;
                    for (int k = 0; k < vc; k++)
                    {
                        Vector2d lv = s.LocalPoly[k];
                        double rx = lv.x * cos - lv.y * sin;
                        double wy = pos.y + (lv.x * sin + lv.y * cos);
                        if (wy <= floorY + 0.012)
                        {
                            rxSum += rx;
                            contactCount++;
                        }
                    }

                    double avgRx = contactCount > 0 ? rxSum / contactCount : 0.0;
                    double ry = floorY - pos.y;
                    double mass = s.Mass;
                    double invMass = 1.0 / mass;
                    double inertia = Math.Max(mass * s.BoundingRadius * s.BoundingRadius * 0.5, 1e-6);
                    double invInertia = 1.0 / inertia;

                    double vcx = vel.x - omega * ry;
                    double vcy = vel.y + omega * avgRx;

                    if (vcy < 0.0)
                    {
                        double restitution = Math.Abs(vcy) < 0.9 ? 0.0 : 0.25;
                        double denomN = invMass + avgRx * avgRx * invInertia;
                        double jn = -(1.0 + restitution) * vcy / denomN;
                        vel.y += jn * invMass;
                        omega += avgRx * jn * invInertia;

                        double denomT = invMass + ry * ry * invInertia;
                        double jt = -vcx / denomT;
                        const double mu = 0.65;
                        double maxJt = mu * jn;
                        jt = Math.Clamp(jt, -maxJt, maxJt);
                        vel.x += jt * invMass;
                        omega -= ry * jt * invInertia;

                        if (Math.Abs(vcy) < 1.5)
                            omega *= 0.80;
                    }

                    // Gentle tipping torque if balanced on a single offset corner.
                    if (contactCount == 1 && Math.Abs(avgRx) > 0.04 * s.BoundingRadius && Math.Abs(omega) < 2.5)
                    {
                        omega -= avgRx * Math.Abs(safeGravity) * h * mass * invInertia * 0.45;
                    }

                    double linDamp = Math.Pow(contactCount >= 2 ? 0.03 : 0.09, h);
                    double angDamp = Math.Pow(contactCount >= 2 ? 0.02 : 0.08, h);
                    vel.x *= linDamp;
                    omega *= angDamp;

                    double speedSq = vel.LengthSquared;
                    if (speedSq < 0.025 && Math.Abs(omega) < 0.30)
                        s.SettleTimer += h;
                    else
                        s.SettleTimer = Math.Max(0.0, s.SettleTimer - h);

                    if (s.SettleTimer >= 0.16 || (speedSq < 0.002 && Math.Abs(omega) < 0.08))
                    {
                        vel = Vector2d.Zero;
                        omega = 0.0;
                        s.Settled = true;
                    }
                }
                else
                {
                    s.SettleTimer = 0.0;
                }

                if (!pos.IsFinite || !vel.IsFinite || !double.IsFinite(angle) || !double.IsFinite(omega))
                {
                    s.Velocity = Vector2d.Zero;
                    s.AngularVelocity = 0.0;
                    s.Settled = true;
                    continue;
                }

                s.Position = pos;
                s.Velocity = vel;
                s.Angle = angle;
                s.AngularVelocity = omega;
            }
        }
    }

    private static List<Vector2d> GenerateImpactBiasedSites(
        List<Vector2d> ccwPoly,
        Vector2d origin,
        int targetCount,
        double diag,
        ref DeterministicRng32 rng)
    {
        var sites = new List<Vector2d>(targetCount);
        double minDistSq = (diag * 1e-3 / Math.Sqrt(targetCount)) * (diag * 1e-3 / Math.Sqrt(targetCount));
        const double goldenAngle = 2.39996322972865332; // pi * (3 - sqrt(5))
        double phase = rng.Range(0.0, Math.PI * 2.0);

        for (int i = 0; i < targetCount; i++)
        {
            Vector2d chosen = origin;
            bool accepted = false;
            int maxAttempts = 12;

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                double baseAngle = phase + i * goldenAngle;
                double jitter = rng.Range(-0.28, 0.28);
                Vector2d dir = Vector2d.FromAngleRad(baseAngle + jitter);
                double rayDist = RayDistanceToConvexBoundary(ccwPoly, origin, dir);
                if (rayDist <= 1e-8)
                    continue;

                double u = i == 0 && attempt == 0 ? 0.08 : (i + rng.Range(0.15, 0.95)) / targetCount;
                // Exponent > 1 clusters fracture seeds near impactLocal for radial stress cracks.
                double rFrac = Math.Clamp(0.05 + 0.89 * Math.Pow(u, 1.65), 0.04, 0.95);
                Vector2d candidate = origin + dir * (rFrac * rayDist);

                bool farEnough = true;
                for (int k = 0; k < sites.Count; k++)
                {
                    if ((candidate - sites[k]).LengthSquared < minDistSq)
                    {
                        farEnough = false;
                        break;
                    }
                }

                if (farEnough)
                {
                    chosen = candidate;
                    accepted = true;
                    break;
                }
            }

            if (accepted)
                sites.Add(chosen);
        }

        return sites;
    }

    private static void ClipHalfPlane(
        List<ClipVertex> input,
        Vector2d planePoint,
        Vector2d planeNormal,
        bool keepPositive,
        double dedupEpsSq,
        List<ClipVertex> output)
    {
        output.Clear();
        int count = input.Count;
        if (count < 3)
            return;

        for (int i = 0; i < count; i++)
        {
            ClipVertex a = input[i];
            ClipVertex b = input[(i + 1) % count];
            double da = (a.Pos - planePoint).Dot(planeNormal);
            double db = (b.Pos - planePoint).Dot(planeNormal);

            bool inA = keepPositive ? da >= 0.0 : da <= 0.0;
            bool inB = keepPositive ? db >= 0.0 : db <= 0.0;

            if (inA && inB)
            {
                output.Add(a);
            }
            else if (inA && !inB)
            {
                output.Add(a);
                double denom = da - db;
                double t = Math.Abs(denom) > 1e-18 ? Math.Clamp(da / denom, 0.0, 1.0) : 0.0;
                Vector2d inter = a.Pos + (b.Pos - a.Pos) * t;
                output.Add(new ClipVertex(inter, true));
            }
            else if (!inA && inB)
            {
                double denom = da - db;
                double t = Math.Abs(denom) > 1e-18 ? Math.Clamp(da / denom, 0.0, 1.0) : 0.0;
                Vector2d inter = a.Pos + (b.Pos - a.Pos) * t;
                output.Add(new ClipVertex(inter, a.OutgoingIsFracture));
            }
        }

        if (output.Count < 2)
        {
            output.Clear();
            return;
        }

        // Collapse degenerate zero-length edges while preserving outgoing edge fracture flags.
        int write = 0;
        for (int read = 0; read < output.Count; read++)
        {
            ClipVertex cur = output[read];
            if (write > 0 && (cur.Pos - output[write - 1].Pos).LengthSquared <= dedupEpsSq)
            {
                output[write - 1] = new ClipVertex(output[write - 1].Pos, cur.OutgoingIsFracture);
            }
            else
            {
                output[write++] = cur;
            }
        }

        while (write > 1 && (output[write - 1].Pos - output[0].Pos).LengthSquared <= dedupEpsSq)
            write--;

        if (write < output.Count)
            output.RemoveRange(write, output.Count - write);

        if (output.Count < 3)
            output.Clear();
    }

    private static List<Vector2d> SanitizeConvexCcw(Polygon2d poly)
    {
        var verts = new List<Vector2d>(poly.VertexCount);
        for (int i = 0; i < poly.VertexCount; i++)
        {
            Vector2d v = poly[i];
            if (!v.IsFinite)
                return new List<Vector2d>();
            if (verts.Count == 0 || (v - verts[^1]).LengthSquared > 1e-18)
                verts.Add(v);
        }

        while (verts.Count > 1 && (verts[^1] - verts[0]).LengthSquared <= 1e-18)
            verts.RemoveAt(verts.Count - 1);

        if (verts.Count < 3)
            return new List<Vector2d>();

        if (ComputeSignedArea(verts) < 0.0)
            verts.Reverse();

        return verts;
    }

    private static Vector2d EnsureStrictlyInside(List<Vector2d> ccwPoly, Vector2d pt, Vector2d centroid)
    {
        bool inside = true;
        int n = ccwPoly.Count;
        for (int i = 0; i < n; i++)
        {
            Vector2d a = ccwPoly[i];
            Vector2d b = ccwPoly[(i + 1) % n];
            if ((b - a).Cross(pt - a) <= 1e-9)
            {
                inside = false;
                break;
            }
        }

        if (inside)
            return pt;

        // Project onto closest boundary segment and pull slightly toward centroid.
        double bestDistSq = double.MaxValue;
        Vector2d best = centroid;
        for (int i = 0; i < n; i++)
        {
            Vector2d a = ccwPoly[i];
            Vector2d b = ccwPoly[(i + 1) % n];
            Vector2d ab = b - a;
            double lenSq = ab.LengthSquared;
            double t = lenSq > 1e-18 ? Math.Clamp((pt - a).Dot(ab) / lenSq, 0.0, 1.0) : 0.0;
            Vector2d q = a + ab * t;
            double dSq = (pt - q).LengthSquared;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = q;
            }
        }

        return best * 0.94 + centroid * 0.06;
    }

    private static double RayDistanceToConvexBoundary(List<Vector2d> ccwPoly, Vector2d origin, Vector2d dir)
    {
        double minT = double.MaxValue;
        int n = ccwPoly.Count;
        for (int i = 0; i < n; i++)
        {
            Vector2d a = ccwPoly[i];
            Vector2d e = ccwPoly[(i + 1) % n] - a;
            double denom = dir.Cross(e);
            if (Math.Abs(denom) <= 1e-14)
                continue;
            Vector2d ao = a - origin;
            double t = ao.Cross(e) / denom;
            double u = ao.Cross(dir) / denom;
            if (t > 0.0 && u >= -1e-9 && u <= 1.0 + 1e-9 && t < minT)
                minT = t;
        }
        return minT == double.MaxValue ? 0.0 : minT;
    }

    private static double ComputeSignedArea(List<Vector2d> verts)
    {
        int n = verts.Count;
        if (n < 3)
            return 0.0;
        Vector2d o = verts[0];
        double sum = 0.0;
        for (int i = 1; i + 1 < n; i++)
            sum += (verts[i] - o).Cross(verts[i + 1] - o);
        return 0.5 * sum;
    }

    private static Vector2d ComputeCentroid(List<Vector2d> verts)
    {
        int n = verts.Count;
        if (n == 0)
            return Vector2d.Zero;
        Vector2d o = verts[0];
        double twiceArea = 0.0;
        double cx = 0.0;
        double cy = 0.0;
        for (int i = 1; i + 1 < n; i++)
        {
            Vector2d v1 = verts[i] - o;
            Vector2d v2 = verts[i + 1] - o;
            double cross = v1.Cross(v2);
            twiceArea += cross;
            cx += (v1.x + v2.x) * cross;
            cy += (v1.y + v2.y) * cross;
        }
        if (Math.Abs(twiceArea) <= 1e-18)
        {
            Vector2d avg = Vector2d.Zero;
            for (int i = 0; i < n; i++)
                avg += verts[i];
            return avg / n;
        }
        double inv = 1.0 / (3.0 * twiceArea);
        return new Vector2d(o.x + cx * inv, o.y + cy * inv);
    }
}

/// <summary>
/// Live tearable 2D velvet tapestry simulated with Verlet spring-mass particles.
/// Calling <see cref="Slash"/> severs every intersecting structural/shear spring and cleanly
/// splits affected triangles along the blade cut while preserving original texture UVs.
/// </summary>
public sealed class TearableCloth2d
{
    private struct ClothParticle
    {
        public Vector2d Pos;
        public Vector2d PrevPos;
        public Vector2d RestPos;
        public Vector2d Uv;
        public float SwayWeight;
        public double InvMass;
        public bool Pinned;
        public bool IsSeam;
        public int AnchorIdx;
        public int AnchorRefIdx;
        public Vector2d AnchorOffset;
        public double AnchorRestAngle;
    }

    private struct ClothSpring
    {
        public int A;
        public int B;
        public double RestLength;
        public double Stiffness;
        public bool Active;
    }

    private struct ClothTriangle
    {
        public int A;
        public int B;
        public int C;
        public bool Active;
    }

    private readonly List<ClothParticle> _particles = new();
    private readonly List<ClothSpring> _springs = new();
    private readonly List<ClothTriangle> _triangles = new();
    private readonly double _clothDiag;
    private double _time;

    /// <summary>Number of horizontal cloth grid cells (<c>Cols + 1</c> vertex columns).</summary>
    public int Cols { get; }

    /// <summary>Number of vertical cloth grid cells (<c>Rows + 1</c> vertex rows).</summary>
    public int Rows { get; }

    /// <summary>Total particle count including any cut-seam vertices introduced by slashes.</summary>
    public int ParticleCount => _particles.Count;

    /// <summary>Total original spring count.</summary>
    public int TotalSpringCount => _springs.Count;

    /// <summary>Number of currently intact structural and shear springs.</summary>
    public int ActiveSpringCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _springs.Count; i++)
                if (_springs[i].Active) count++;
            return count;
        }
    }

    /// <summary>Number of springs severed by <see cref="Slash"/>.</summary>
    public int CutSpringCount { get; private set; }

    /// <summary>Number of currently active render triangles.</summary>
    public int ActiveTriangleCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _triangles.Count; i++)
                if (_triangles[i].Active) count++;
            return count;
        }
    }

    /// <summary>
    /// Creates a subdivided cloth grid pinned along its top row (<c>y = topLeft.y</c>).
    /// </summary>
    /// <param name="topLeft">Top-left corner of the tapestry hanging downward (-Y).</param>
    /// <param name="width">Total width in world units (+X).</param>
    /// <param name="height">Total drop height in world units (-Y).</param>
    /// <param name="cols">Horizontal cell subdivisions (clamped to &gt;= 1).</param>
    /// <param name="rows">Vertical cell subdivisions (clamped to &gt;= 1).</param>
    public TearableCloth2d(Vector2d topLeft, double width, double height, int cols, int rows)
    {
        Cols = Math.Max(1, cols);
        Rows = Math.Max(1, rows);
        double safeW = double.IsFinite(width) && width > 1e-6 ? width : 1.0;
        double safeH = double.IsFinite(height) && height > 1e-6 ? height : 1.0;
        Vector2d origin = topLeft.IsFinite ? topLeft : Vector2d.Zero;
        _clothDiag = Math.Sqrt(safeW * safeW + safeH * safeH);

        int stride = Cols + 1;
        for (int r = 0; r <= Rows; r++)
        {
            double v = r / (double)Rows;
            bool pinned = r == 0;
            for (int c = 0; c <= Cols; c++)
            {
                double u = c / (double)Cols;
                var pos = new Vector2d(origin.x + u * safeW, origin.y - v * safeH);
                _particles.Add(new ClothParticle
                {
                    Pos = pos,
                    PrevPos = pos,
                    RestPos = pos,
                    Uv = new Vector2d(u, v),
                    SwayWeight = (float)v,
                    InvMass = pinned ? 0.0 : 1.0,
                    Pinned = pinned,
                    IsSeam = false,
                    AnchorIdx = -1,
                    AnchorRefIdx = -1,
                    AnchorOffset = Vector2d.Zero,
                    AnchorRestAngle = 0.0
                });
            }
        }

        for (int r = 0; r <= Rows; r++)
        {
            for (int c = 0; c <= Cols; c++)
            {
                int a = r * stride + c;
                if (c < Cols)
                    AddSpring(a, a + 1, 1.0);
                if (r < Rows)
                    AddSpring(a, a + stride, 1.0);
                if (c < Cols && r < Rows)
                {
                    AddSpring(a, a + stride + 1, 0.12);
                    AddSpring(a + 1, a + stride, 0.12);

                    int v00 = a;
                    int v10 = a + 1;
                    int v01 = a + stride;
                    int v11 = a + stride + 1;
                    // CCW triangles in XY (+Z normal) since rows descend in -Y.
                    _triangles.Add(new ClothTriangle { A = v00, B = v01, C = v11, Active = true });
                    _triangles.Add(new ClothTriangle { A = v00, B = v11, C = v10, Active = true });
                }
            }
        }
    }

    public Vector2d GetParticlePosition(int index) => _particles[index].Pos;
    public Vector2d GetParticleRestPosition(int index) => _particles[index].RestPos;
    public bool IsParticlePinned(int index) => _particles[index].Pinned;

    /// <summary>
    /// Severs every active structural/shear spring intersecting the slash segment (<paramref name="p0"/>, <paramref name="p1"/>)
    /// and cleanly splits affected triangles along the blade cut without adding springs.
    /// Returns the number of newly severed springs.
    /// </summary>
    public int Slash(Vector2d p0, Vector2d p1)
    {
        if (!p0.IsFinite || !p1.IsFinite)
            return 0;

        Vector2d seg = p1 - p0;
        double segLen = seg.Length;
        if (segLen <= 1e-8)
            return 0;

        Vector2d dir = seg / segLen;
        Vector2d normal = new Vector2d(-dir.y, dir.x);
        double eps = Math.Max(1e-7, _clothDiag * 1e-6);

        int origParticleCount = _particles.Count;
        int origSpringCount = _springs.Count;
        int origTriCount = _triangles.Count;

        // Precompute signed distances and along-segment projections for existing particles.
        double[] sd = new double[origParticleCount];
        double[] proj = new double[origParticleCount];
        for (int i = 0; i < origParticleCount; i++)
        {
            Vector2d rel = _particles[i].Pos - p0;
            sd[i] = rel.Dot(normal);
            proj[i] = rel.Dot(dir);
        }

        // Determine if an exact-on-blade vertex is fully severed (not an interior hinge tip past a partial slash).
        bool[] hasPastStart = new bool[origParticleCount];
        bool[] hasPastEnd = new bool[origParticleCount];
        for (int i = 0; i < origSpringCount; i++)
        {
            ClothSpring s = _springs[i];
            if (!s.Active)
                continue;
            if (proj[s.B] < -eps) hasPastStart[s.A] = true;
            if (proj[s.A] < -eps) hasPastStart[s.B] = true;
            if (proj[s.B] > segLen + eps) hasPastEnd[s.A] = true;
            if (proj[s.A] > segLen + eps) hasPastEnd[s.B] = true;
        }

        // Create independent twin particles for any non-seam vertex lying directly on the slash line.
        var twins = new Dictionary<int, int>();
        for (int i = 0; i < origParticleCount; i++)
        {
            if (_particles[i].IsSeam)
                continue;
            if (Math.Abs(sd[i]) > eps || proj[i] < -eps || proj[i] > segLen + eps)
                continue;
            bool isInteriorTip = (Math.Abs(proj[i]) <= eps && hasPastStart[i]) ||
                                 (Math.Abs(proj[i] - segLen) <= eps && hasPastEnd[i]);
            if (isInteriorTip)
                continue;

            ClothParticle src = _particles[i];
            int twinId = _particles.Count;
            _particles.Add(new ClothParticle
            {
                Pos = src.Pos,
                PrevPos = src.PrevPos,
                RestPos = src.RestPos,
                Uv = src.Uv,
                SwayWeight = src.SwayWeight,
                InvMass = 1.0,
                Pinned = false,
                IsSeam = false,
                AnchorIdx = -1,
                AnchorRefIdx = -1,
                AnchorOffset = Vector2d.Zero,
                AnchorRestAngle = 0.0
            });
            twins[i] = twinId;
        }

        // 1. Cut every active spring intersecting or lying along the slash segment.
        int cutNow = 0;
        for (int i = 0; i < origSpringCount; i++)
        {
            ClothSpring s = _springs[i];
            if (!s.Active)
                continue;

            double da = sd[s.A];
            double db = sd[s.B];
            bool aOn = Math.Abs(da) <= eps;
            bool bOn = Math.Abs(db) <= eps;

            if (aOn && bOn)
            {
                // Spring lies collinearly on the slash line: cut if it overlaps [0, segLen].
                double minP = Math.Min(proj[s.A], proj[s.B]);
                double maxP = Math.Max(proj[s.A], proj[s.B]);
                if (maxP >= -eps && minP <= segLen + eps && (twins.ContainsKey(s.A) || twins.ContainsKey(s.B)))
                {
                    s.Active = false;
                    _springs[i] = s;
                    cutNow++;
                }
                continue;
            }

            if (SegmentIntersectsSegment(_particles[s.A].Pos, _particles[s.B].Pos, p0, p1, eps))
            {
                // Only sever when crossing strictly between sides, or touching a twinned vertex from opposite sides.
                if ((da > eps && db < -eps) || (da < -eps && db > eps))
                {
                    s.Active = false;
                    _springs[i] = s;
                    cutNow++;
                    continue;
                }
            }

            // Rewire springs connecting the negative side to a twinned on-blade vertex.
            if (twins.TryGetValue(s.A, out int twinA) && db < -eps)
            {
                s.A = twinA;
                _springs[i] = s;
            }
            else if (twins.TryGetValue(s.B, out int twinB) && da < -eps)
            {
                s.B = twinB;
                _springs[i] = s;
            }
        }

        // Build quick neighbor map for smooth same-side seam orientation (using only remaining active springs).
        var seamAnchorRef = new Dictionary<int, int>();
        for (int i = 0; i < _springs.Count; i++)
        {
            ClothSpring s = _springs[i];
            if (!s.Active)
                continue;
            if (!seamAnchorRef.ContainsKey(s.A)) seamAnchorRef[s.A] = s.B;
            if (!seamAnchorRef.ContainsKey(s.B)) seamAnchorRef[s.B] = s.A;
        }

        // Cache seam vertices keyed by (side, minEdgeVert, maxEdgeVert) so adjacent triangles share clean hems.
        var seamCache = new Dictionary<(int Side, int Lo, int Hi), int>();

        int GetOrCreateSeam(int side, int vIn, int vOut, double t)
        {
            int anchor = side < 0 && twins.TryGetValue(vIn, out int tw) ? tw : vIn;
            int lo = vIn < vOut ? vIn : vOut;
            int hi = vIn < vOut ? vOut : vIn;
            var key = (side, lo, hi);
            if (seamCache.TryGetValue(key, out int existing))
                return existing;

            ClothParticle pa = _particles[vIn];
            ClothParticle pb = _particles[vOut];
            Vector2d pos = pa.Pos + (pb.Pos - pa.Pos) * t;
            Vector2d prevPos = pa.PrevPos + (pb.PrevPos - pa.PrevPos) * t;
            Vector2d restPos = pa.RestPos + (pb.RestPos - pa.RestPos) * t;
            Vector2d uv = pa.Uv + (pb.Uv - pa.Uv) * t;
            float sway = (float)(pa.SwayWeight + (pb.SwayWeight - pa.SwayWeight) * t);

            ClothParticle anc = _particles[anchor];
            int refIdx = seamAnchorRef.TryGetValue(anchor, out int r) ? r : -1;
            double restAng = 0.0;
            if (refIdx >= 0)
            {
                Vector2d refVec = _particles[refIdx].Pos - anc.Pos;
                if (refVec.LengthSquared > 1e-12)
                    restAng = Math.Atan2(refVec.y, refVec.x);
                else
                    refIdx = -1;
            }

            int id = _particles.Count;
            _particles.Add(new ClothParticle
            {
                Pos = pos,
                PrevPos = prevPos,
                RestPos = restPos,
                Uv = uv,
                SwayWeight = sway,
                InvMass = anc.InvMass,
                Pinned = anc.Pinned,
                IsSeam = true,
                AnchorIdx = anchor,
                AnchorRefIdx = refIdx,
                AnchorOffset = pos - anc.Pos,
                AnchorRestAngle = restAng
            });
            seamCache[key] = id;
            return id;
        }

        // 2. Cleanly split or rewire triangles along the blade cut.
        var posPoly = new List<int>(4);
        var negPoly = new List<int>(4);
        int[] triVerts = new int[3];

        for (int i = 0; i < origTriCount; i++)
        {
            ClothTriangle tri = _triangles[i];
            if (!tri.Active)
                continue;

            triVerts[0] = tri.A;
            triVerts[1] = tri.B;
            triVerts[2] = tri.C;

            bool hasPos = false;
            bool hasNeg = false;
            for (int k = 0; k < 3; k++)
            {
                double d = sd[triVerts[k]];
                if (d > eps) hasPos = true;
                else if (d < -eps) hasNeg = true;
            }

            if (hasPos && hasNeg)
            {
                // Verify the cut crosses within the finite blade segment [0, segLen].
                bool crossesInSegment = false;
                for (int k = 0; k < 3; k++)
                {
                    int va = triVerts[k];
                    int vb = triVerts[(k + 1) % 3];
                    double da = sd[va];
                    double db = sd[vb];
                    if ((da > eps && db < -eps) || (da < -eps && db > eps))
                    {
                        double t = da / (da - db);
                        double pInter = proj[va] + (proj[vb] - proj[va]) * t;
                        if (pInter >= -eps && pInter <= segLen + eps)
                        {
                            crossesInSegment = true;
                            break;
                        }
                    }
                }

                if (!crossesInSegment)
                    continue;

                posPoly.Clear();
                negPoly.Clear();
                for (int k = 0; k < 3; k++)
                {
                    int va = triVerts[k];
                    int vb = triVerts[(k + 1) % 3];
                    double da = sd[va];
                    double db = sd[vb];

                    bool aPos = da >= -eps;
                    bool aStrictPos = da > eps;
                    bool bStrictPos = db > eps;
                    bool aStrictNeg = da < -eps;
                    bool bStrictNeg = db < -eps;

                    if (aPos)
                        posPoly.Add(va);
                    if (aStrictPos && bStrictNeg)
                    {
                        double t = Math.Clamp(da / (da - db), 0.0, 1.0);
                        posPoly.Add(GetOrCreateSeam(+1, va, vb, t));
                    }
                    else if (aStrictNeg && bStrictPos)
                    {
                        double t = Math.Clamp(db / (db - da), 0.0, 1.0);
                        posPoly.Add(GetOrCreateSeam(+1, vb, va, t));
                    }

                    bool aNeg = da <= eps;
                    int vaNeg = twins.TryGetValue(va, out int ta) ? ta : va;
                    if (aNeg)
                        negPoly.Add(vaNeg);
                    if (aStrictNeg && bStrictPos)
                    {
                        double t = Math.Clamp(da / (da - db), 0.0, 1.0);
                        negPoly.Add(GetOrCreateSeam(-1, va, vb, t));
                    }
                    else if (aStrictPos && bStrictNeg)
                    {
                        double t = Math.Clamp(db / (db - da), 0.0, 1.0);
                        negPoly.Add(GetOrCreateSeam(-1, vb, va, t));
                    }
                }

                tri.Active = false;
                _triangles[i] = tri;
                AppendFanTriangles(posPoly);
                AppendFanTriangles(negPoly);
            }
            else if (hasNeg && !hasPos)
            {
                if (twins.TryGetValue(tri.A, out int ta)) tri.A = ta;
                if (twins.TryGetValue(tri.B, out int tb)) tri.B = tb;
                if (twins.TryGetValue(tri.C, out int tc)) tri.C = tc;
                _triangles[i] = tri;
            }
        }

        CutSpringCount += cutNow;
        return cutNow;
    }

    /// <summary>
    /// Applies a Hunter Quickstep / movement wake impulse to nearby unpinned cloth particles.
    /// </summary>
    public void ApplyWakeImpulse(Vector2d hunterPos, Vector2d hunterVel, double radius)
    {
        if (!hunterPos.IsFinite || !hunterVel.IsFinite || !double.IsFinite(radius) || radius <= 1e-9)
            return;

        double rSq = radius * radius;
        double speed = hunterVel.Length;
        for (int i = 0; i < _particles.Count; i++)
        {
            ClothParticle p = _particles[i];
            if (p.Pinned || p.IsSeam)
                continue;

            Vector2d d = p.Pos - hunterPos;
            double dSq = d.LengthSquared;
            if (dSq >= rSq)
                continue;

            double dist = Math.Sqrt(dSq);
            double falloff = 1.0 - dist / radius;
            Vector2d pushDir = dist > 1e-6 ? d / dist : (speed > 1e-6 ? hunterVel.Perp.Normalized : Vector2d.AxisX);
            Vector2d delta = (pushDir * (0.35 + 0.25 * speed) + hunterVel * 0.75) * (falloff * 0.042 * p.SwayWeight);
            double maxDelta = Math.Min(radius * 0.40, 0.14);
            double dLen = delta.Length;
            if (dLen > maxDelta)
                delta *= maxDelta / dLen;

            p.Pos += delta;
            _particles[i] = p;
        }
    }

    /// <summary>
    /// Steps the Verlet cloth simulation deterministically under gravity and wind.
    /// </summary>
    public void Step(double dt, Vector2d wind)
    {
        if (!double.IsFinite(dt) || dt <= 0.0)
            return;

        Vector2d safeWind = wind.IsFinite ? wind : Vector2d.Zero;
        const double maxStep = 1.0 / 60.0;
        double remaining = Math.Min(dt, 0.25);

        while (remaining > 1e-9)
        {
            double h = remaining > maxStep ? maxStep : remaining;
            remaining -= h;
            _time += h;
            double h2 = h * h;

            for (int i = 0; i < _particles.Count; i++)
            {
                ClothParticle p = _particles[i];
                if (p.Pinned || p.IsSeam)
                    continue;

                double flutter = Math.Sin(_time * 3.1 + p.RestPos.x * 2.4 + p.RestPos.y * 1.7);
                Vector2d accel = new Vector2d(
                    safeWind.x * (0.85 + 0.35 * flutter) + flutter * 0.45 * p.SwayWeight,
                    -9.81 + safeWind.y);

                Vector2d vel = (p.Pos - p.PrevPos) * 0.99;
                p.PrevPos = p.Pos;
                p.Pos += vel + accel * h2;
                _particles[i] = p;
            }

            // Gauss-Seidel distance constraint solver.
            for (int iter = 0; iter < 6; iter++)
            {
                for (int i = 0; i < _springs.Count; i++)
                {
                    ClothSpring s = _springs[i];
                    if (!s.Active)
                        continue;

                    ClothParticle pa = _particles[s.A];
                    ClothParticle pb = _particles[s.B];
                    double invSum = pa.InvMass + pb.InvMass;
                    if (invSum <= 0.0)
                        continue;

                    Vector2d delta = pb.Pos - pa.Pos;
                    double dist = delta.Length;
                    if (dist <= 1e-12)
                        continue;

                    double corr = (dist - s.RestLength) / dist * s.Stiffness / invSum;
                    if (!pa.Pinned)
                        pa.Pos += delta * (corr * pa.InvMass);
                    if (!pb.Pinned)
                        pb.Pos -= delta * (corr * pb.InvMass);

                    _particles[s.A] = pa;
                    _particles[s.B] = pb;
                }
            }

            UpdateSeamParticles();
        }
    }

    /// <summary>
    /// Clears <paramref name="dst"/> and writes deformed cloth positions, smooth 3D pseudo-drape normals,
    /// preserved original UVs, and sway weight in COLOR.r.
    /// </summary>
    public void BuildMesh(NextGenMeshBuffer dst, double z)
    {
        ArgumentNullException.ThrowIfNull(dst);
        dst.Clear();

        double safeZ = double.IsFinite(z) ? z : 0.0;
        var remap = new Dictionary<int, int>(_particles.Count);

        int EmitVertex(int particleIdx)
        {
            if (remap.TryGetValue(particleIdx, out int id))
                return id;

            ClothParticle p = _particles[particleIdx];
            Vector2d vel = p.Pos - p.PrevPos;
            double wave = Math.Sin(_time * 2.7 + p.Uv.x * Math.PI * 2.0) * 0.14 * p.SwayWeight;
            var normal = new Vector3d(
                Math.Clamp(vel.x * 2.5 + wave, -0.55, 0.55),
                Math.Clamp(vel.y * 1.2, -0.35, 0.35),
                1.0).Normalized;

            float upBias = (float)Math.Clamp(normal.y * 0.5 + 0.5, 0.0, 1.0);
            id = dst.AddVertex(
                new Vector3d(p.Pos.x, p.Pos.y, safeZ),
                normal,
                p.Uv,
                new Vector4f(p.SwayWeight, upBias, p.IsSeam ? 1.0f : 0.0f, 1.0f));
            remap[particleIdx] = id;
            return id;
        }

        for (int i = 0; i < _triangles.Count; i++)
        {
            ClothTriangle tri = _triangles[i];
            if (!tri.Active)
                continue;

            int ia = EmitVertex(tri.A);
            int ib = EmitVertex(tri.B);
            int ic = EmitVertex(tri.C);
            dst.AddTriangle(ia, ib, ic);
        }
    }

    private void AddSpring(int a, int b, double stiffness)
    {
        double rest = _particles[a].RestPos.Distance(_particles[b].RestPos);
        _springs.Add(new ClothSpring { A = a, B = b, RestLength = rest, Stiffness = stiffness, Active = true });
    }

    private void UpdateSeamParticles()
    {
        for (int i = 0; i < _particles.Count; i++)
        {
            ClothParticle p = _particles[i];
            if (!p.IsSeam || p.AnchorIdx < 0)
                continue;

            ClothParticle anc = _particles[p.AnchorIdx];
            Vector2d offset = p.AnchorOffset;
            if (p.AnchorRefIdx >= 0)
            {
                Vector2d curVec = _particles[p.AnchorRefIdx].Pos - anc.Pos;
                if (curVec.LengthSquared > 1e-12)
                {
                    double deltaAng = Math.Atan2(curVec.y, curVec.x) - p.AnchorRestAngle;
                    double c = Math.Cos(deltaAng);
                    double s = Math.Sin(deltaAng);
                    offset = new Vector2d(offset.x * c - offset.y * s, offset.x * s + offset.y * c);
                }
            }

            p.PrevPos = p.Pos;
            p.Pos = anc.Pos + offset;
            _particles[i] = p;
        }
    }

    private void AppendFanTriangles(List<int> poly)
    {
        if (poly.Count < 3)
            return;

        // Deduplicate any adjacent identical indices before triangulating.
        var clean = new List<int>(poly.Count);
        for (int i = 0; i < poly.Count; i++)
        {
            if (clean.Count == 0 || clean[^1] != poly[i])
                clean.Add(poly[i]);
        }
        if (clean.Count > 1 && clean[^1] == clean[0])
            clean.RemoveAt(clean.Count - 1);

        if (clean.Count < 3)
            return;

        for (int i = 1; i + 1 < clean.Count; i++)
        {
            int a = clean[0];
            int b = clean[i];
            int c = clean[i + 1];
            double twiceArea = (_particles[b].Pos - _particles[a].Pos).Cross(_particles[c].Pos - _particles[a].Pos);
            if (Math.Abs(twiceArea) <= 1e-14)
                continue;
            if (twiceArea < 0.0)
                (b, c) = (c, b);
            _triangles.Add(new ClothTriangle { A = a, B = b, C = c, Active = true });
        }
    }

    private static bool SegmentIntersectsSegment(Vector2d a, Vector2d b, Vector2d c, Vector2d d, double eps)
    {
        double d1 = (b - a).Cross(c - a);
        double d2 = (b - a).Cross(d - a);
        double d3 = (d - c).Cross(a - c);
        double d4 = (d - c).Cross(b - c);

        if (((d1 > eps && d2 < -eps) || (d1 < -eps && d2 > eps)) &&
            ((d3 > eps && d4 < -eps) || (d3 < -eps && d4 > eps)))
            return true;

        return (Math.Abs(d1) <= eps && OnSegment(a, b, c, eps)) ||
               (Math.Abs(d2) <= eps && OnSegment(a, b, d, eps)) ||
               (Math.Abs(d3) <= eps && OnSegment(c, d, a, eps)) ||
               (Math.Abs(d4) <= eps && OnSegment(c, d, b, eps));
    }

    private static bool OnSegment(Vector2d a, Vector2d b, Vector2d p, double eps)
    {
        return p.x >= Math.Min(a.x, b.x) - eps && p.x <= Math.Max(a.x, b.x) + eps &&
               p.y >= Math.Min(a.y, b.y) - eps && p.y <= Math.Max(a.y, b.y) + eps;
    }
}

/// <summary>
/// 2D Mean-Value Coordinates (Floater 2003 / Hormann &amp; Floater 2006) cage skinning deformer
/// backed by a Verlet spring control cage that sways with wind and parts around Hunter wakes.
/// </summary>
public sealed class VerletCage2d
{
    private struct CageSpring
    {
        public int A;
        public int B;
        public double RestLength;
        public double Stiffness;
    }

    private readonly Vector2d[] _restCage;
    private readonly Vector2d[] _pos;
    private readonly Vector2d[] _prevPos;
    private readonly bool[] _pinned;
    private readonly List<CageSpring> _springs = new();

    private Vector2d[] _boundRestPos = Array.Empty<Vector2d>();
    private Vector2d[] _boundUvs = Array.Empty<Vector2d>();
    private float[] _boundSway = Array.Empty<float>();
    private int[] _boundIndices = Array.Empty<int>();
    private double[][] _boundWeights = Array.Empty<double[]>();
    private double _time;

    public int CageVertexCount => _restCage.Length;
    public int BoundVertexCount => _boundRestPos.Length;

    /// <summary>
    /// Creates a Verlet cage from a closed ordered 2D polygon (typically 6-8 vertices).
    /// When <paramref name="pinnedMask"/> is null, vertices along the bottom 5% of cage height are pinned as roots.
    /// </summary>
    public VerletCage2d(IReadOnlyList<Vector2d> restCage, IReadOnlyList<bool>? pinnedMask = null)
    {
        ArgumentNullException.ThrowIfNull(restCage);
        int n = restCage.Count;
        if (n < 3)
            throw new ArgumentException("Control cage requires at least 3 vertices.", nameof(restCage));

        _restCage = new Vector2d[n];
        _pos = new Vector2d[n];
        _prevPos = new Vector2d[n];
        _pinned = new bool[n];

        double minY = double.MaxValue;
        double maxY = double.MinValue;
        for (int i = 0; i < n; i++)
        {
            Vector2d v = restCage[i].IsFinite ? restCage[i] : Vector2d.Zero;
            _restCage[i] = v;
            _pos[i] = v;
            _prevPos[i] = v;
            if (v.y < minY) minY = v.y;
            if (v.y > maxY) maxY = v.y;
        }

        double height = Math.Max(maxY - minY, 1e-6);
        for (int i = 0; i < n; i++)
        {
            _pinned[i] = pinnedMask != null && i < pinnedMask.Count
                ? pinnedMask[i]
                : _restCage[i].y <= minY + 0.05 * height;
        }

        // Perimeter structural springs + skip-2 cross bracing to prevent cage inversion.
        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            _springs.Add(new CageSpring
            {
                A = i,
                B = next,
                RestLength = _restCage[i].Distance(_restCage[next]),
                Stiffness = 0.90
            });

            if (n >= 4)
            {
                int skip = (i + 2) % n;
                // Only add soft anti-collapse bracing between unpinned vertices so roots never truss-lock upper tips!
                if (!_pinned[i] && !_pinned[skip])
                {
                    _springs.Add(new CageSpring
                    {
                        A = i,
                        B = skip,
                        RestLength = _restCage[i].Distance(_restCage[skip]),
                        Stiffness = 0.14
                    });
                }
            }
        }
    }

    public Vector2d GetCageVertex(int index) => _pos[index];
    public Vector2d GetRestCageVertex(int index) => _restCage[index];
    public bool IsPinned(int index) => _pinned[index];
    public IReadOnlyList<double> GetBoundWeights(int vertexIndex) => _boundWeights[vertexIndex];

    /// <summary>
    /// Computes exact Floater (2003) / Hormann &amp; Floater (2006) 2D Mean-Value Coordinates
    /// for <paramref name="point"/> with respect to <paramref name="cagePoly"/>.
    /// Uses the trig-free half-angle tangent identity <c>tan(alpha_i/2) = A_i / (r_i * r_{i+1} + D_i)</c>,
    /// normalizes weights to sum to 1.0, and handles points directly on cage vertices or edges.
    /// </summary>
    public static double[] ComputeMeanValueWeights(Vector2d point, IReadOnlyList<Vector2d> cagePoly)
    {
        ArgumentNullException.ThrowIfNull(cagePoly);
        int n = cagePoly.Count;
        if (n == 0)
            return Array.Empty<double>();

        var weights = new double[n];
        if (n == 1)
        {
            weights[0] = 1.0;
            return weights;
        }

        if (!point.IsFinite)
        {
            double inv = 1.0 / n;
            for (int i = 0; i < n; i++) weights[i] = inv;
            return weights;
        }

        AxisAlignedBox2d box = AxisAlignedBox2d.Empty;
        for (int i = 0; i < n; i++)
            box.Contain(cagePoly[i]);
        double scale = Math.Max(box.DiagonalLength, 1.0);
        double vertexEps = 1e-12 * scale;
        double edgeAreaEps = 1e-12 * scale;

        var s = new Vector2d[n];
        var r = new double[n];
        for (int i = 0; i < n; i++)
        {
            s[i] = cagePoly[i] - point;
            r[i] = s[i].Length;
            if (r[i] <= vertexEps)
            {
                weights[i] = 1.0;
                return weights;
            }
        }

        if (n == 2)
        {
            double totalR = r[0] + r[1];
            weights[0] = totalR > 1e-18 ? r[1] / totalR : 0.5;
            weights[1] = 1.0 - weights[0];
            return weights;
        }

        var tanHalf = new double[n];
        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            double cross = s[i].Cross(s[next]); // r_i * r_{next} * sin(alpha_i)
            double dot = s[i].Dot(s[next]);     // r_i * r_{next} * cos(alpha_i)
            double edgeLen = cagePoly[i].Distance(cagePoly[next]);

            // Check whether point lies directly on open edge (i, next).
            if (dot <= 0.0 && Math.Abs(cross) <= edgeAreaEps * Math.Max(edgeLen, 1e-12))
            {
                double sumR = r[i] + r[next];
                if (sumR > 1e-18)
                {
                    weights[i] = r[next] / sumR;
                    weights[next] = r[i] / sumR;
                }
                else
                {
                    weights[i] = 0.5;
                    weights[next] = 0.5;
                }
                return weights;
            }

            double denom = r[i] * r[next] + dot;
            if (Math.Abs(denom) <= 1e-18)
            {
                double sumR = r[i] + r[next];
                weights[i] = sumR > 1e-18 ? r[next] / sumR : 0.5;
                weights[next] = 1.0 - weights[i];
                return weights;
            }

            tanHalf[i] = cross / denom;
        }

        double weightSum = 0.0;
        for (int i = 0; i < n; i++)
        {
            int prev = (i - 1 + n) % n;
            double wi = (tanHalf[prev] + tanHalf[i]) / r[i];
            weights[i] = wi;
            weightSum += wi;
        }

        if (Math.Abs(weightSum) > 1e-18 && double.IsFinite(weightSum))
        {
            double invSum = 1.0 / weightSum;
            for (int i = 0; i < n; i++)
                weights[i] *= invSum;
            return weights;
        }

        // Fallback inverse-distance weighting for degenerate collapsed cages.
        double idwSum = 0.0;
        for (int i = 0; i < n; i++)
        {
            double w = 1.0 / Math.Max(r[i], vertexEps);
            weights[i] = w;
            idwSum += w;
        }
        double invIdw = 1.0 / idwSum;
        for (int i = 0; i < n; i++)
            weights[i] *= invIdw;
        return weights;
    }

    /// <summary>
    /// Precomputes MVC skinning weights binding a subdivided 2D flora mesh to this cage's rest polygon.
    /// </summary>
    public void BindMesh(
        IReadOnlyList<Vector2d> restPositions,
        IReadOnlyList<Vector2d> uvs,
        IReadOnlyList<int> indices,
        IReadOnlyList<float>? swayWeights = null)
    {
        ArgumentNullException.ThrowIfNull(restPositions);
        ArgumentNullException.ThrowIfNull(uvs);
        ArgumentNullException.ThrowIfNull(indices);

        int count = restPositions.Count;
        _boundRestPos = new Vector2d[count];
        _boundUvs = new Vector2d[count];
        _boundSway = new float[count];
        _boundWeights = new double[count][];
        _boundIndices = new int[indices.Count];
        for (int i = 0; i < indices.Count; i++)
            _boundIndices[i] = indices[i];

        double minY = double.MaxValue;
        double maxY = double.MinValue;
        for (int i = 0; i < count; i++)
        {
            double y = restPositions[i].y;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        double spanY = Math.Max(maxY - minY, 1e-6);

        for (int i = 0; i < count; i++)
        {
            Vector2d rp = restPositions[i].IsFinite ? restPositions[i] : Vector2d.Zero;
            _boundRestPos[i] = rp;
            _boundUvs[i] = i < uvs.Count && uvs[i].IsFinite ? uvs[i] : Vector2d.Zero;
            _boundSway[i] = swayWeights != null && i < swayWeights.Count && float.IsFinite(swayWeights[i])
                ? Math.Clamp(swayWeights[i], 0.0f, 1.0f)
                : (float)Math.Clamp((rp.y - minY) / spanY, 0.0, 1.0);
            _boundWeights[i] = ComputeMeanValueWeights(rp, _restCage);
        }
    }

    /// <summary>
    /// Binds an existing <see cref="NextGenMeshBuffer"/> by projecting its XY rest coordinates,
    /// preserving UVs, triangle indices, and COLOR.r sway weights.
    /// </summary>
    public void BindMesh(NextGenMeshBuffer source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var rest = new Vector2d[source.VertexCount];
        var sway = new float[source.VertexCount];
        for (int i = 0; i < source.VertexCount; i++)
        {
            Vector3d p = source.Positions[i];
            rest[i] = new Vector2d(p.x, p.y);
            sway[i] = source.Colors[i].x;
        }
        BindMesh(rest, source.Uvs, source.Indices, sway);
    }

    /// <summary>
    /// Applies a wake impulse parting free cage vertices away from the Hunter's passage.
    /// Pinned root vertices remain fixed.
    /// </summary>
    public void ApplyWakeImpulse(Vector2d hunterPos, Vector2d hunterVel, double radius)
    {
        if (!hunterPos.IsFinite || !hunterVel.IsFinite || !double.IsFinite(radius) || radius <= 1e-9)
            return;

        double rSq = radius * radius;
        double speed = hunterVel.Length;
        Vector2d velPerp = speed > 1e-6 ? hunterVel.Perp / speed : Vector2d.AxisX;

        for (int i = 0; i < _pos.Length; i++)
        {
            if (_pinned[i])
                continue;

            Vector2d d = _pos[i] - hunterPos;
            double dSq = d.LengthSquared;
            if (dSq >= rSq)
                continue;

            double dist = Math.Sqrt(dSq);
            double falloff = 1.0 - dist / radius;
            falloff *= falloff;
            Vector2d radial = dist > 1e-6 ? d / dist : velPerp;
            Vector2d impulse = (radial * (0.65 * speed + 1.2) + hunterVel * 0.45) * (falloff * 0.05);
            double maxDisp = radius * 0.35;
            double len = impulse.Length;
            if (len > maxDisp)
                impulse *= maxDisp / len;

            _pos[i] += impulse;
        }
    }

    /// <summary>
    /// Steps the Verlet control cage deterministically under wind sway and soft rest-shape recovery.
    /// </summary>
    public void Step(double dt, Vector2d wind)
    {
        if (!double.IsFinite(dt) || dt <= 0.0)
            return;

        Vector2d safeWind = wind.IsFinite ? wind : Vector2d.Zero;
        const double maxStep = 1.0 / 60.0;
        double remaining = Math.Min(dt, 0.25);

        while (remaining > 1e-9)
        {
            double h = remaining > maxStep ? maxStep : remaining;
            remaining -= h;
            _time += h;
            double h2 = h * h;

            for (int i = 0; i < _pos.Length; i++)
            {
                if (_pinned[i])
                    continue;

                double gust = Math.Sin(_time * 2.3 + _restCage[i].x * 1.9 + _restCage[i].y * 1.3);
                Vector2d restore = (_restCage[i] - _pos[i]) * 6.5;
                Vector2d accel = restore + new Vector2d(safeWind.x * (2.2 + 0.7 * gust), safeWind.y * 1.6);

                Vector2d vel = (_pos[i] - _prevPos[i]) * 0.96;
                _prevPos[i] = _pos[i];
                _pos[i] += vel + accel * h2;
            }

            for (int iter = 0; iter < 4; iter++)
            {
                for (int s = 0; s < _springs.Count; s++)
                {
                    CageSpring sp = _springs[s];
                    double invA = _pinned[sp.A] ? 0.0 : 1.0;
                    double invB = _pinned[sp.B] ? 0.0 : 1.0;
                    double invSum = invA + invB;
                    if (invSum <= 0.0)
                        continue;

                    Vector2d delta = _pos[sp.B] - _pos[sp.A];
                    double dist = delta.Length;
                    if (dist <= 1e-12)
                        continue;

                    double corr = (dist - sp.RestLength) / dist * sp.Stiffness / invSum;
                    if (invA > 0.0) _pos[sp.A] += delta * (corr * invA);
                    if (invB > 0.0) _pos[sp.B] -= delta * (corr * invB);
                }
            }
        }
    }

    /// <summary>
    /// Clears <paramref name="dst"/> and writes the deformed flora mesh by evaluating
    /// <c>p' = sum(w_i * cageVert_i)</c> for every bound vertex.
    /// </summary>
    public void DeformMesh(NextGenMeshBuffer dst, double z)
    {
        ArgumentNullException.ThrowIfNull(dst);
        dst.Clear();

        double safeZ = double.IsFinite(z) ? z : 0.0;
        int nCage = _pos.Length;
        for (int k = 0; k < _boundRestPos.Length; k++)
        {
            double[] w = _boundWeights[k];
            double x = 0.0;
            double y = 0.0;
            for (int i = 0; i < nCage; i++)
            {
                double wi = w[i];
                x += wi * _pos[i].x;
                y += wi * _pos[i].y;
            }

            Vector2d disp = new Vector2d(x - _boundRestPos[k].x, y - _boundRestPos[k].y);
            var normal = new Vector3d(
                Math.Clamp(disp.x * 0.65, -0.45, 0.45),
                Math.Clamp(disp.y * 0.65, -0.45, 0.45),
                1.0).Normalized;
            float upBias = (float)Math.Clamp(normal.y * 0.5 + 0.5, 0.0, 1.0);

            dst.AddVertex(
                new Vector3d(x, y, safeZ),
                normal,
                _boundUvs[k],
                new Vector4f(_boundSway[k], upBias, 0.0f, 1.0f));
        }

        for (int i = 0; i + 2 < _boundIndices.Length; i += 3)
        {
            dst.AddTriangle(_boundIndices[i], _boundIndices[i + 1], _boundIndices[i + 2]);
        }
    }
}

/// <summary>
/// Procedural 3D brass spur gear generator with involute-approximated teeth, hollowed spoked cutout,
/// raised axle hub boss, and exact meshing angle phase math.
/// </summary>
public static class GearMesh2d
{
    /// <summary>
    /// Computes the driven gear rotation angle for exact interlocking tooth-in-groove meshing.
    /// </summary>
    public static double ComputeMeshingAngle(double driverAngle, int driverTeeth, int drivenTeeth, double phaseOffset = 0.0)
    {
        if (driverTeeth <= 0 || drivenTeeth <= 0 || !double.IsFinite(driverAngle) || !double.IsFinite(phaseOffset))
            return 0.0;
        return -driverAngle * (driverTeeth / (double)drivenTeeth) + phaseOffset;
    }

    /// <summary>
    /// Returns the angular phase offset that places a tooth groove of the driven gear at angle PI
    /// (facing the driver's tooth 0 at angle 0 along the +X centerline).
    /// </summary>
    public static double ComputeMeshingPhaseOffset(int drivenTeeth)
    {
        if (drivenTeeth <= 0)
            return 0.0;
        return (drivenTeeth % 2 == 0) ? Math.PI / drivenTeeth : 0.0;
    }

    /// <summary>
    /// Builds a crisp 3D toothed brass clockwork spur gear mesh centered at the origin.
    /// Tooth 0 is centered along +X.
    /// </summary>
    public static NextGenMeshBuffer BuildSpurGearMesh(
        int teeth,
        double pitchRadius,
        double thicknessZ,
        double hubRadius,
        int spokes = 5)
    {
        var dst = new NextGenMeshBuffer();
        BuildSpurGearMesh(dst, teeth, pitchRadius, thicknessZ, hubRadius, spokes);
        return dst;
    }

    /// <summary>
    /// Clears <paramref name="dst"/> and builds a crisp 3D toothed brass clockwork spur gear mesh
    /// with involute-profile teeth, hollowed spoked cutout, raised hub boss, and brass UVs.
    /// </summary>
    public static void BuildSpurGearMesh(
        NextGenMeshBuffer dst,
        int teeth,
        double pitchRadius,
        double thicknessZ,
        double hubRadius,
        int spokes = 5)
    {
        ArgumentNullException.ThrowIfNull(dst);
        dst.Clear();

        if (teeth < 3 ||
            !double.IsFinite(pitchRadius) || pitchRadius <= 1e-6 ||
            !double.IsFinite(thicknessZ) || thicknessZ < 0.0 ||
            !double.IsFinite(hubRadius))
            return;

        double module = 2.0 * pitchRadius / teeth;
        double addendum = 0.95 * module;
        double dedendum = 1.15 * module;
        double outerRadius = pitchRadius + addendum;
        double rootRadius = Math.Max(pitchRadius - dedendum, pitchRadius * 0.42);
        double halfZ = thicknessZ * 0.5;
        bool hasDepth = thicknessZ > 1e-9;

        double hubOuter = Math.Clamp(hubRadius, rootRadius * 0.12, rootRadius * 0.62);
        double boreRadius = hubOuter * 0.38;
        double rimInner = Math.Max(hubOuter + rootRadius * 0.10, rootRadius * 0.72);
        bool useSpokes = spokes > 0 && rimInner < rootRadius * 0.94 && rimInner > hubOuter * 1.15;
        double innerRingR = useSpokes ? rimInner : hubOuter;
        double uvNorm = 1.0 / (2.0 * outerRadius);

        // 6-sample involute-approximated profile per tooth (strictly monotonic CCW angles).
        double pitchAngle = 2.0 * Math.PI / teeth;
        double halfRoot = pitchAngle * 0.30;
        double halfPitch = pitchAngle * 0.24;
        double halfTip = pitchAngle * 0.145;

        int ringCount = teeth * 6;
        var outerPts = new Vector2d[ringCount];
        var innerPts = new Vector2d[ringCount];
        var ringAo = new float[ringCount];

        for (int k = 0; k < teeth; k++)
        {
            double mid = k * pitchAngle;
            int b = k * 6;

            WriteToothPoint(b + 0, mid - halfRoot, rootRadius, 0.66f);
            WriteToothPoint(b + 1, mid - halfPitch, pitchRadius, 0.86f);
            WriteToothPoint(b + 2, mid - halfTip, outerRadius, 1.00f);
            WriteToothPoint(b + 3, mid + halfTip, outerRadius, 1.00f);
            WriteToothPoint(b + 4, mid + halfPitch, pitchRadius, 0.86f);
            WriteToothPoint(b + 5, mid + halfRoot, rootRadius, 0.66f);
        }

        void WriteToothPoint(int idx, double ang, double r, float ao)
        {
            double c = Math.Cos(ang);
            double s = Math.Sin(ang);
            outerPts[idx] = new Vector2d(c * r, s * r);
            innerPts[idx] = new Vector2d(c * innerRingR, s * innerRingR);
            ringAo[idx] = ao;
        }

        Vector2d PlanarUv(Vector2d p) => new Vector2d(p.x * uvNorm + 0.5, p.y * uvNorm + 0.5);
        var frontN = new Vector3d(0.0, 0.0, 1.0);
        var backN = new Vector3d(0.0, 0.0, -1.0);

        // Front and back toothed rim annulus.
        int[] frontOuterIds = new int[ringCount];
        int[] frontInnerIds = new int[ringCount];
        for (int i = 0; i < ringCount; i++)
        {
            frontOuterIds[i] = dst.AddVertex(
                new Vector3d(outerPts[i].x, outerPts[i].y, halfZ),
                frontN,
                PlanarUv(outerPts[i]),
                new Vector4f(ringAo[i], 0.5f, 0.0f, 1.0f));
            frontInnerIds[i] = dst.AddVertex(
                new Vector3d(innerPts[i].x, innerPts[i].y, halfZ),
                frontN,
                PlanarUv(innerPts[i]),
                new Vector4f(0.70f, 0.5f, 0.0f, 1.0f));
        }
        for (int i = 0; i < ringCount; i++)
        {
            int next = (i + 1) % ringCount;
            dst.AddQuad(frontInnerIds[i], frontOuterIds[i], frontOuterIds[next], frontInnerIds[next]);
        }

        if (hasDepth)
        {
            int[] backOuterIds = new int[ringCount];
            int[] backInnerIds = new int[ringCount];
            for (int i = 0; i < ringCount; i++)
            {
                backOuterIds[i] = dst.AddVertex(
                    new Vector3d(outerPts[i].x, outerPts[i].y, -halfZ),
                    backN,
                    PlanarUv(outerPts[i]),
                    new Vector4f(ringAo[i] * 0.85f, 0.5f, 0.0f, 1.0f));
                backInnerIds[i] = dst.AddVertex(
                    new Vector3d(innerPts[i].x, innerPts[i].y, -halfZ),
                    backN,
                    PlanarUv(innerPts[i]),
                    new Vector4f(0.58f, 0.5f, 0.0f, 1.0f));
            }
            for (int i = 0; i < ringCount; i++)
            {
                int next = (i + 1) % ringCount;
                dst.AddQuad(backInnerIds[i], backInnerIds[next], backOuterIds[next], backOuterIds[i]);
            }

            // Outer faceted tooth perimeter walls + inner cutout rim walls.
            double perim = 0.0;
            for (int i = 0; i < ringCount; i++)
            {
                int next = (i + 1) % ringCount;
                Vector2d a = outerPts[i];
                Vector2d b = outerPts[next];
                Vector2d e = b - a;
                double eLen = e.Length;
                if (eLen > 1e-12)
                {
                    Vector2d n2 = e.Perp / eLen;
                    var sideN = new Vector3d(n2.x, n2.y, 0.0);
                    float upBias = (float)Math.Clamp(sideN.y * 0.5 + 0.5, 0.0, 1.0);
                    float ao = Math.Min(ringAo[i], ringAo[next]);
                    double u0 = perim * uvNorm;
                    double u1 = (perim + eLen) * uvNorm;
                    double vf = halfZ * uvNorm + 0.5;
                    double vb = -halfZ * uvNorm + 0.5;

                    int s0 = dst.AddVertex(new Vector3d(a.x, a.y, halfZ), sideN, new Vector2d(u0, vf), new Vector4f(ao, upBias, 0.0f, 1.0f));
                    int s1 = dst.AddVertex(new Vector3d(a.x, a.y, -halfZ), sideN, new Vector2d(u0, vb), new Vector4f(ao * 0.80f, upBias, 0.0f, 1.0f));
                    int s2 = dst.AddVertex(new Vector3d(b.x, b.y, -halfZ), sideN, new Vector2d(u1, vb), new Vector4f(ao * 0.80f, upBias, 0.0f, 1.0f));
                    int s3 = dst.AddVertex(new Vector3d(b.x, b.y, halfZ), sideN, new Vector2d(u1, vf), new Vector4f(ao, upBias, 0.0f, 1.0f));
                    dst.AddQuad(s0, s1, s2, s3);
                    perim += eLen;
                }

                if (useSpokes)
                {
                    // Inward-facing rim wall lining the hollowed spoke cutouts.
                    Vector2d ia = innerPts[i];
                    Vector2d ib = innerPts[next];
                    Vector2d inA = -ia.Normalized;
                    Vector2d inB = -ib.Normalized;
                    var nA = new Vector3d(inA.x, inA.y, 0.0);
                    var nB = new Vector3d(inB.x, inB.y, 0.0);
                    float upA = (float)Math.Clamp(nA.y * 0.5 + 0.5, 0.0, 1.0);
                    float upB = (float)Math.Clamp(nB.y * 0.5 + 0.5, 0.0, 1.0);
                    double iu0 = i / (double)ringCount;
                    double iu1 = (i + 1) / (double)ringCount;

                    int r0 = dst.AddVertex(new Vector3d(ia.x, ia.y, halfZ), nA, new Vector2d(iu0, 1.0), new Vector4f(0.60f, upA, 0.0f, 1.0f));
                    int r1 = dst.AddVertex(new Vector3d(ib.x, ib.y, halfZ), nB, new Vector2d(iu1, 1.0), new Vector4f(0.60f, upB, 0.0f, 1.0f));
                    int r2 = dst.AddVertex(new Vector3d(ib.x, ib.y, -halfZ), nB, new Vector2d(iu1, 0.0), new Vector4f(0.50f, upB, 0.0f, 1.0f));
                    int r3 = dst.AddVertex(new Vector3d(ia.x, ia.y, -halfZ), nA, new Vector2d(iu0, 0.0), new Vector4f(0.50f, upA, 0.0f, 1.0f));
                    dst.AddQuad(r0, r1, r2, r3);
                }
            }
        }

        // Tapered recessed radial spokes connecting hub boss to outer rim.
        if (useSpokes)
        {
            double spokeHalfZ = halfZ * 0.72;
            double r0 = hubOuter * 0.94;
            double r1 = rimInner * 1.02;
            double maxHalfWidth = hubOuter * Math.Sin(Math.PI / Math.Max(spokes, 2)) * 0.70;
            double wHub = Math.Min(Math.Max(hubOuter * 0.28, pitchRadius * 0.055), Math.Max(maxHalfWidth, pitchRadius * 0.02));
            double wRim = wHub * 0.76;

            for (int s = 0; s < spokes; s++)
            {
                double ang = (s + 0.5) * (2.0 * Math.PI / spokes);
                var u = Vector2d.FromAngleRad(ang);
                var v = new Vector2d(-u.y, u.x);

                Vector2d p0 = u * r0 - v * wHub;
                Vector2d p1 = u * r1 - v * wRim;
                Vector2d p2 = u * r1 + v * wRim;
                Vector2d p3 = u * r0 + v * wHub;

                // Front spoke face.
                int f0 = dst.AddVertex(new Vector3d(p0.x, p0.y, spokeHalfZ), frontN, PlanarUv(p0), new Vector4f(0.68f, 0.5f, 0.5f, 1.0f));
                int f1 = dst.AddVertex(new Vector3d(p1.x, p1.y, spokeHalfZ), frontN, PlanarUv(p1), new Vector4f(0.76f, 0.5f, 0.5f, 1.0f));
                int f2 = dst.AddVertex(new Vector3d(p2.x, p2.y, spokeHalfZ), frontN, PlanarUv(p2), new Vector4f(0.76f, 0.5f, 0.5f, 1.0f));
                int f3 = dst.AddVertex(new Vector3d(p3.x, p3.y, spokeHalfZ), frontN, PlanarUv(p3), new Vector4f(0.68f, 0.5f, 0.5f, 1.0f));
                dst.AddQuad(f0, f1, f2, f3);

                if (hasDepth && spokeHalfZ > 1e-9)
                {
                    // Back spoke face.
                    int b0 = dst.AddVertex(new Vector3d(p0.x, p0.y, -spokeHalfZ), backN, PlanarUv(p0), new Vector4f(0.56f, 0.5f, 0.5f, 1.0f));
                    int b1 = dst.AddVertex(new Vector3d(p1.x, p1.y, -spokeHalfZ), backN, PlanarUv(p1), new Vector4f(0.62f, 0.5f, 0.5f, 1.0f));
                    int b2 = dst.AddVertex(new Vector3d(p2.x, p2.y, -spokeHalfZ), backN, PlanarUv(p2), new Vector4f(0.62f, 0.5f, 0.5f, 1.0f));
                    int b3 = dst.AddVertex(new Vector3d(p3.x, p3.y, -spokeHalfZ), backN, PlanarUv(p3), new Vector4f(0.56f, 0.5f, 0.5f, 1.0f));
                    dst.AddQuad(b0, b3, b2, b1);

                    // Left and right tapered side faces of spoke.
                    AddSpokeSide(dst, p0, p1, spokeHalfZ, uvNorm);
                    AddSpokeSide(dst, p2, p3, spokeHalfZ, uvNorm);
                }
            }
        }

        // Raised cylindrical hub boss with central axle bore hole.
        double hubHalfZ = halfZ * 1.38;
        int hubSegs = Math.Max(24, Math.Max(spokes, 1) * 6);
        int[] hfOut = new int[hubSegs];
        int[] hfIn = new int[hubSegs];

        for (int i = 0; i < hubSegs; i++)
        {
            double ang = i * (2.0 * Math.PI / hubSegs);
            double c = Math.Cos(ang);
            double s = Math.Sin(ang);
            var pOut = new Vector2d(c * hubOuter, s * hubOuter);
            var pIn = new Vector2d(c * boreRadius, s * boreRadius);
            hfOut[i] = dst.AddVertex(new Vector3d(pOut.x, pOut.y, hubHalfZ), frontN, PlanarUv(pOut), new Vector4f(0.95f, 0.5f, 1.0f, 1.0f));
            hfIn[i] = dst.AddVertex(new Vector3d(pIn.x, pIn.y, hubHalfZ), frontN, PlanarUv(pIn), new Vector4f(0.75f, 0.5f, 1.0f, 1.0f));
        }

        for (int i = 0; i < hubSegs; i++)
        {
            int next = (i + 1) % hubSegs;
            dst.AddQuad(hfIn[i], hfOut[i], hfOut[next], hfIn[next]);
        }

        if (hasDepth && hubHalfZ > 1e-9)
        {
            int[] hbOut = new int[hubSegs];
            int[] hbIn = new int[hubSegs];
            for (int i = 0; i < hubSegs; i++)
            {
                double ang = i * (2.0 * Math.PI / hubSegs);
                double c = Math.Cos(ang);
                double s = Math.Sin(ang);
                var pOut = new Vector2d(c * hubOuter, s * hubOuter);
                var pIn = new Vector2d(c * boreRadius, s * boreRadius);
                hbOut[i] = dst.AddVertex(new Vector3d(pOut.x, pOut.y, -hubHalfZ), backN, PlanarUv(pOut), new Vector4f(0.80f, 0.5f, 1.0f, 1.0f));
                hbIn[i] = dst.AddVertex(new Vector3d(pIn.x, pIn.y, -hubHalfZ), backN, PlanarUv(pIn), new Vector4f(0.60f, 0.5f, 1.0f, 1.0f));
            }

            for (int i = 0; i < hubSegs; i++)
            {
                int next = (i + 1) % hubSegs;
                dst.AddQuad(hbIn[i], hbIn[next], hbOut[next], hbOut[i]);
            }

            for (int i = 0; i < hubSegs; i++)
            {
                int next = (i + 1) % hubSegs;
                double a0 = i * (2.0 * Math.PI / hubSegs);
                double a1 = next * (2.0 * Math.PI / hubSegs);
                double c0 = Math.Cos(a0), s0 = Math.Sin(a0);
                double c1 = Math.Cos(a1), s1 = Math.Sin(a1);
                double u0 = i / (double)hubSegs;
                double u1 = (i + 1) / (double)hubSegs;

                // Outer hub cylinder wall.
                var outN0 = new Vector3d(c0, s0, 0.0);
                var outN1 = new Vector3d(c1, s1, 0.0);
                float up0 = (float)Math.Clamp(outN0.y * 0.5 + 0.5, 0.0, 1.0);
                float up1 = (float)Math.Clamp(outN1.y * 0.5 + 0.5, 0.0, 1.0);
                int o0 = dst.AddVertex(new Vector3d(c0 * hubOuter, s0 * hubOuter, hubHalfZ), outN0, new Vector2d(u0, 1.0), new Vector4f(0.88f, up0, 1.0f, 1.0f));
                int o1 = dst.AddVertex(new Vector3d(c0 * hubOuter, s0 * hubOuter, -hubHalfZ), outN0, new Vector2d(u0, 0.0), new Vector4f(0.72f, up0, 1.0f, 1.0f));
                int o2 = dst.AddVertex(new Vector3d(c1 * hubOuter, s1 * hubOuter, -hubHalfZ), outN1, new Vector2d(u1, 0.0), new Vector4f(0.72f, up1, 1.0f, 1.0f));
                int o3 = dst.AddVertex(new Vector3d(c1 * hubOuter, s1 * hubOuter, hubHalfZ), outN1, new Vector2d(u1, 1.0), new Vector4f(0.88f, up1, 1.0f, 1.0f));
                dst.AddQuad(o0, o1, o2, o3);

                // Inner axle bore wall (inward radial normals).
                var inN0 = new Vector3d(-c0, -s0, 0.0);
                var inN1 = new Vector3d(-c1, -s1, 0.0);
                float iup0 = (float)Math.Clamp(inN0.y * 0.5 + 0.5, 0.0, 1.0);
                float iup1 = (float)Math.Clamp(inN1.y * 0.5 + 0.5, 0.0, 1.0);
                int bi0 = dst.AddVertex(new Vector3d(c0 * boreRadius, s0 * boreRadius, hubHalfZ), inN0, new Vector2d(u0, 1.0), new Vector4f(0.45f, iup0, 1.0f, 1.0f));
                int bi1 = dst.AddVertex(new Vector3d(c1 * boreRadius, s1 * boreRadius, hubHalfZ), inN1, new Vector2d(u1, 1.0), new Vector4f(0.45f, iup1, 1.0f, 1.0f));
                int bi2 = dst.AddVertex(new Vector3d(c1 * boreRadius, s1 * boreRadius, -hubHalfZ), inN1, new Vector2d(u1, 0.0), new Vector4f(0.38f, iup1, 1.0f, 1.0f));
                int bi3 = dst.AddVertex(new Vector3d(c0 * boreRadius, s0 * boreRadius, -hubHalfZ), inN0, new Vector2d(u0, 0.0), new Vector4f(0.38f, iup0, 1.0f, 1.0f));
                dst.AddQuad(bi0, bi1, bi2, bi3);
            }
        }
    }

    private static void AddSpokeSide(NextGenMeshBuffer dst, Vector2d a, Vector2d b, double halfZ, double uvNorm)
    {
        Vector2d e = b - a;
        double eLen = e.Length;
        if (eLen <= 1e-12)
            return;

        Vector2d n2 = e.Perp / eLen;
        var n = new Vector3d(n2.x, n2.y, 0.0);
        float up = (float)Math.Clamp(n.y * 0.5 + 0.5, 0.0, 1.0);
        double u1 = eLen * uvNorm;
        double vf = halfZ * uvNorm + 0.5;
        double vb = -halfZ * uvNorm + 0.5;

        int s0 = dst.AddVertex(new Vector3d(a.x, a.y, halfZ), n, new Vector2d(0.0, vf), new Vector4f(0.62f, up, 0.5f, 1.0f));
        int s1 = dst.AddVertex(new Vector3d(a.x, a.y, -halfZ), n, new Vector2d(0.0, vb), new Vector4f(0.50f, up, 0.5f, 1.0f));
        int s2 = dst.AddVertex(new Vector3d(b.x, b.y, -halfZ), n, new Vector2d(u1, vb), new Vector4f(0.50f, up, 0.5f, 1.0f));
        int s3 = dst.AddVertex(new Vector3d(b.x, b.y, halfZ), n, new Vector2d(u1, vf), new Vector4f(0.62f, up, 0.5f, 1.0f));
        dst.AddQuad(s0, s1, s2, s3);
    }
}
