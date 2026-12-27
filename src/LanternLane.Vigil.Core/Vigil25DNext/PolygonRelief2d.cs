using g3;

namespace LanternLane.Vigil.Core.Vigil25DNext;

/// <summary>
/// Local sculptural height constraint (e.g., Gothic arch rib, raised keystone, brow ridge, or carved groove)
/// blended harmonically into the discrete Poisson bas-relief heightfield.
/// </summary>
/// <param name="Point">2D position of the sculpting pin in the silhouette's coordinate space.</param>
/// <param name="TargetHeight">Desired world-space relief height (Z) near the pin center. Values below zero are clamped to zero.</param>
/// <param name="Radius">Smooth influence radius in 2D coordinate units. Must be positive and finite to take effect.</param>
public readonly record struct ReliefRidgePin(Vector2d Point, double TargetHeight, double Radius);

/// <summary>
/// Configuration parameters for <see cref="PolygonRelief2d.InflateRelief(GeneralPolygon2d, ReliefOptions?)"/>.
/// </summary>
public sealed class ReliefOptions
{
    /// <summary>Target interior triangulation edge length (used to compute maximum triangle area).</summary>
    public double CellSize { get; set; } = 0.25;

    /// <summary>Peak relief extrusion depth along +Z for the unpinned Poisson dome.</summary>
    public double MaxDepth { get; set; } = 0.45;

    /// <summary>
    /// Power shaping exponent applied to normalized Poisson height: <c>z = MaxDepth * pow(hNorm, ProfilePower)</c>.
    /// Values around 0.55–0.75 produce rounded, sculptural stone volume rising cleanly from the rim.
    /// </summary>
    public double ProfilePower { get; set; } = 0.65;

    /// <summary>Number of deterministic SOR Gauss-Seidel iterations for the discrete Poisson solve.</summary>
    public int SolverIterations { get; set; } = 120;

    /// <summary>Successive over-relaxation factor clamped to [1.0, 1.88].</summary>
    public double SorOmega { get; set; } = 1.6;

    /// <summary>Optional outward feathered skirt width around outer silhouette loops (0 disables skirt generation).</summary>
    public double SkirtWidth { get; set; } = 0.0;

    /// <summary>Minimum angle bound in degrees passed to <see cref="QualityMesh2"/>, clamped to [0.0, 25.65].</summary>
    public double MinAngleDeg { get; set; } = 20.0;

    /// <summary>Post-refinement Steiner-point smoothing passes passed to <see cref="QualityMesh2"/>, clamped to [0, 8].</summary>
    public int QualitySmoothingPasses { get; set; } = 2;

    /// <summary>When true, planar UVs are normalized to [0, 1] across the outer silhouette bounds; otherwise scaled by <see cref="UvScale"/>.</summary>
    public bool NormalizeUvs { get; set; } = true;

    /// <summary>UV scale factor per world unit when <see cref="NormalizeUvs"/> is false.</summary>
    public double UvScale { get; set; } = 1.0;

    /// <summary>Safety cap on approximate interior triangle count to prevent pathological refinement blow-up.</summary>
    public int MaxTrianglesBudget { get; set; } = 60000;

    /// <summary>Optional local sculptural ridge/groove pins blended harmonically into the heightfield.</summary>
    public IReadOnlyList<ReliefRidgePin>? RidgePins { get; set; }
}

/// <summary>
/// Inflates arbitrary 2D silhouettes (<see cref="Polygon2d"/> or <see cref="GeneralPolygon2d"/> with holes)
/// into smooth, organically sculpted 3D bas-relief meshes using constrained Delaunay quality refinement,
/// a discrete cotangent-weighted Laplacian Poisson heightfield solver, smooth area-weighted 3D normals,
/// crevice/cavity ambient occlusion, planar UVs, and optional outward feathered silhouette skirts.
/// Structured with engine-agnostic <see cref="g3"/> types for direct graduation into geometry3Sharp.
/// </summary>
public static class PolygonRelief2d
{
    private const double MinCotWeight = 1e-8;
    private const double MinDoubleAreaEps = 1e-20;

    /// <summary>
    /// Inflates a simple 2D polygon silhouette into a sculpted 3D bas-relief mesh buffer.
    /// Does not mutate <paramref name="silhouette"/>.
    /// </summary>
    public static NextGenMeshBuffer InflateRelief(Polygon2d silhouette, ReliefOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(silhouette);
        return InflateRelief(new GeneralPolygon2d(silhouette), options);
    }

    /// <summary>
    /// Inflates a general 2D polygon silhouette (outer loop plus optional interior holes)
    /// into a sculpted 3D bas-relief mesh buffer.
    /// Does not mutate <paramref name="silhouette"/>.
    /// </summary>
    /// <remarks>
    /// Vertex attribute layout in <see cref="NextGenMeshBuffer.Colors"/>:
    /// <list type="bullet">
    /// <item><c>x (R)</c>: crevice/interior ambient occlusion in [0, 1] (higher in valleys, rim seams, and concave corners; lower on exposed ridges).</item>
    /// <item><c>y (G)</c>: upward-facing rim normal bias <c>clamp(normal.y * 0.5 + 0.5, 0, 1)</c>.</item>
    /// <item><c>z (B)</c>: normalized relief height <c>clamp(z / MaxDepth, 0, 1)</c>.</item>
    /// <item><c>w (A)</c>: opacity mask (<c>1.0</c> inside core relief, fading to <c>0.0</c> along the outer feathered skirt).</item>
    /// </list>
    /// </remarks>
    public static NextGenMeshBuffer InflateRelief(GeneralPolygon2d silhouette, ReliefOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(silhouette);

        var output = new NextGenMeshBuffer();
        if (silhouette.Outer == null || silhouette.Outer.VertexCount < 3)
            return output;

        var opts = options ?? new ReliefOptions();

        // 1. Validate and sanitize outer boundary (ensure CCW) and holes (ensure CW).
        if (!TrySanitizeOuterAndHoles(
                silhouette,
                out List<Vector2d> outerWorld,
                out List<List<Vector2d>> holesWorld,
                out AxisAlignedBox2d outerBounds,
                out double outerArea,
                out double totalHoleArea))
        {
            return output;
        }

        double width = outerBounds.Width;
        double height = outerBounds.Height;
        double diag = Math.Sqrt(width * width + height * height);
        if (!double.IsFinite(diag) || diag <= 1e-12)
            return output;

        Vector2d origin = outerBounds.Center;

        double cellSize = (double.IsFinite(opts.CellSize) && opts.CellSize > 0.0)
            ? opts.CellSize
            : Math.Max(1e-4, diag * 0.04);

        double maxDepth = (double.IsFinite(opts.MaxDepth) && opts.MaxDepth > 0.0)
            ? opts.MaxDepth
            : 0.0;

        double profilePower = (double.IsFinite(opts.ProfilePower) && opts.ProfilePower > 0.0)
            ? Math.Clamp(opts.ProfilePower, 0.15, 4.0)
            : 0.65;

        int iterations = opts.SolverIterations > 0
            ? Math.Clamp(opts.SolverIterations, 1, 2000)
            : 120;

        double omega = double.IsFinite(opts.SorOmega)
            ? Math.Clamp(opts.SorOmega, 1.0, 1.88)
            : 1.6;

        double skirtWidth = (double.IsFinite(opts.SkirtWidth) && opts.SkirtWidth > 0.0)
            ? opts.SkirtWidth
            : 0.0;

        double minAngleDeg = double.IsFinite(opts.MinAngleDeg)
            ? Math.Clamp(opts.MinAngleDeg, 0.0, 25.65)
            : 20.0;

        int smoothingPasses = Math.Clamp(opts.QualitySmoothingPasses, 0, 8);
        int maxTrisBudget = Math.Clamp(opts.MaxTrianglesBudget, 64, 500000);
        double uvScale = (double.IsFinite(opts.UvScale) && opts.UvScale > 0.0) ? opts.UvScale : 1.0;

        // 2. Build constrained quality triangulation in origin-centered coordinates.
        double domainArea = Math.Max(diag * diag * 1e-12, outerArea - totalHoleArea);
        double targetMaxArea = (Math.Sqrt(3.0) * 0.25) * cellSize * cellSize;
        double minSafeArea = domainArea / Math.Max(64.0, maxTrisBudget * 0.65);
        double effectiveMaxArea = Math.Max(targetMaxArea, minSafeArea);
        int steinerLimit = Math.Clamp(
            (int)Math.Ceiling(domainArea / effectiveMaxArea * 5.0) + 1000,
            1000,
            Math.Max(2000, maxTrisBudget * 2));

        var meshInput = new ConstrainedMesh2Input();
        int[] outerIds = new int[outerWorld.Count];
        for (int i = 0; i < outerWorld.Count; ++i)
        {
            outerIds[i] = meshInput.Points.Count;
            meshInput.Points.Add(outerWorld[i] - origin);
        }
        meshInput.Rings.Add(new Mesh2Ring(outerIds, hole: false));

        for (int h = 0; h < holesWorld.Count; ++h)
        {
            List<Vector2d> hole = holesWorld[h];
            int[] holeIds = new int[hole.Count];
            for (int i = 0; i < hole.Count; ++i)
            {
                holeIds[i] = meshInput.Points.Count;
                meshInput.Points.Add(hole[i] - origin);
            }
            meshInput.Rings.Add(new Mesh2Ring(holeIds, hole: true));
        }

        var qualityMesher = new QualityMesh2
        {
            MinAngle = minAngleDeg,
            MaxArea = effectiveMaxArea,
            SteinerLimit = steinerLimit,
            ResolveCrossings = true,
            SmoothingPasses = smoothingPasses
        };

        ConstrainedTriangulation2Result triResult = qualityMesher.Compute(meshInput);
        if (triResult.Status != Triangulation2Status.Success || triResult.Mesh == null || triResult.Mesh.TriangleCount == 0)
            return output;

        // 3. Extract compact indexed mesh and identify boundary half-edges.
        ExtractCompactMesh(
            triResult.Mesh,
            out Vector2d[] pts,
            out Index3i[] tris,
            out bool[] isBoundary,
            out List<(int From, int To)> boundaryEdges);

        int vCount = pts.Length;
        int tCount = tris.Length;
        if (vCount == 0 || tCount == 0)
            return output;

        // 4. Assemble deterministic cotangent-weighted Laplacian (CSR sorted by neighbor id) and lumped vertex areas.
        BuildCotangentLaplacian(
            pts,
            tris,
            out int[] rowOffsets,
            out int[] colIndices,
            out double[] edgeWeights,
            out double[] diagWeights,
            out double[] vertexAreas);

        // 5. Solve discrete Poisson equation (-Delta u = 1, u = 0 on boundary) and blend optional ridge pins.
        double[] z = SolveReliefHeights(
            pts,
            tris,
            isBoundary,
            rowOffsets,
            colIndices,
            edgeWeights,
            diagWeights,
            vertexAreas,
            origin,
            cellSize,
            maxDepth,
            profilePower,
            iterations,
            omega,
            opts.RidgePins);

        // 6. Compute smooth area-weighted 3D normals on the core relief surface.
        var localPositions = new Vector3d[vCount];
        var positions = new Vector3d[vCount];
        for (int i = 0; i < vCount; ++i)
        {
            localPositions[i] = new Vector3d(pts[i].x, pts[i].y, z[i]);
            positions[i] = new Vector3d(pts[i].x + origin.x, pts[i].y + origin.y, z[i]);
        }

        Vector3d[] normals = ComputeSmoothNormals(localPositions, tris);

        // 7. Compute crevice/cavity AO (horizon occlusion + discrete mean curvature + boundary distance + concavity).
        double[] boundaryDist = ComputeBoundaryDistances(pts, isBoundary, rowOffsets, colIndices);
        List<List<int>> boundaryLoops = ExtractDirectedBoundaryLoops(boundaryEdges, vCount);
        double[] boundaryConcavity = ComputeBoundaryConcavity(pts, boundaryLoops, vCount);

        double maxDist = 0.0;
        double actualMaxZ = 0.0;
        for (int i = 0; i < vCount; ++i)
        {
            if (boundaryDist[i] > maxDist) maxDist = boundaryDist[i];
            if (z[i] > actualMaxZ) actualMaxZ = z[i];
        }

        double invMaxDist = maxDist > 1e-12 ? 1.0 / maxDist : 0.0;
        double invActualMaxZ = actualMaxZ > 1e-12 ? 1.0 / actualMaxZ : 0.0;
        double curvScale = (diag * 0.15) / Math.Max(actualMaxZ, 1e-6);

        // Two-ring maximum neighbor height for true relief horizon occlusion (darkens valleys & rims, brightens peaks).
        var ring1MaxZ = new double[vCount];
        for (int i = 0; i < vCount; ++i)
        {
            double m = z[i];
            int start = rowOffsets[i];
            int end = rowOffsets[i + 1];
            for (int e = start; e < end; ++e)
                if (z[colIndices[e]] > m) m = z[colIndices[e]];
            ring1MaxZ[i] = m;
        }
        var ring2MaxZ = new double[vCount];
        for (int i = 0; i < vCount; ++i)
        {
            double m = ring1MaxZ[i];
            int start = rowOffsets[i];
            int end = rowOffsets[i + 1];
            for (int e = start; e < end; ++e)
                if (ring1MaxZ[colIndices[e]] > m) m = ring1MaxZ[colIndices[e]];
            ring2MaxZ[i] = m;
        }

        var coreColors = new Vector4f[vCount];
        for (int i = 0; i < vCount; ++i)
        {
            double ao;
            if (maxDepth <= 1e-12)
            {
                double distAoFlat = maxDist > 1e-12 ? 1.0 - Math.Clamp(boundaryDist[i] * invMaxDist, 0.0, 1.0) : 1.0;
                ao = Math.Clamp(0.65 * distAoFlat + 0.35 * boundaryConcavity[i], 0.0, 1.0);
            }
            else
            {
                double lapZ = 0.0;
                int start = rowOffsets[i];
                int end = rowOffsets[i + 1];
                double zi = z[i];
                for (int e = start; e < end; ++e)
                    lapZ += edgeWeights[e] * (zi - z[colIndices[e]]);

                double area = vertexAreas[i];
                double meanCurv = area > 1e-20 ? (lapZ / area) * curvScale : 0.0;
                if (!double.IsFinite(meanCurv)) meanCurv = 0.0;

                // Positive meanCurv = convex exposed ridge (low AO); negative meanCurv = concave valley (high AO).
                double valleyFactor = Math.Clamp(0.5 - 0.5 * Math.Tanh(meanCurv * 1.6), 0.0, 1.0);
                // Horizon occlusion: how much higher nearby relief rises above this vertex.
                double horizonOcc = Math.Clamp(((ring2MaxZ[i] - zi) * invActualMaxZ) * 2.2, 0.0, 1.0);
                // Rim seam proximity (only strong near the actual z=0 boundary, not penalizing interior ridge peaks!).
                double normDist = maxDist > 1e-12 ? Math.Clamp(boundaryDist[i] * invMaxDist, 0.0, 1.0) : 0.0;
                double rimSeam = Math.Pow(1.0 - normDist, 3.0);
                // Exposed high peaks reduce AO; low sheltered valleys keep AO high.
                double heightExpose = Math.Clamp(zi * invActualMaxZ, 0.0, 1.0);
                ao = Math.Clamp(0.42 * horizonOcc + 0.32 * valleyFactor + 0.22 * rimSeam * (1.0 - 0.65 * heightExpose) + 0.10 * boundaryConcavity[i], 0.0, 1.0);
            }

            float g = (float)Math.Clamp(normals[i].y * 0.5 + 0.5, 0.0, 1.0);
            float b = maxDepth > 1e-12 ? (float)Math.Clamp(z[i] / maxDepth, 0.0, 1.0) : 0.0f;
            coreColors[i] = new Vector4f((float)ao, g, b, 1.0f);
        }

        // 8. Emit core vertices and triangles with clean planar UVs.
        double minX = outerBounds.Min.x;
        double minY = outerBounds.Min.y;
        double invW = width > 1e-12 ? 1.0 / width : 0.0;
        double invH = height > 1e-12 ? 1.0 / height : 0.0;

        for (int i = 0; i < vCount; ++i)
        {
            Vector2d uv = ComputePlanarUv(positions[i].x, positions[i].y, minX, minY, invW, invH, opts.NormalizeUvs, uvScale);
            output.AddVertex(positions[i], normals[i], uv, coreColors[i]);
        }

        for (int t = 0; t < tCount; ++t)
        {
            Index3i tri = tris[t];
            output.AddTriangle(tri.a, tri.b, tri.c);
        }

        // 9. Optionally append feathered outer skirt (outer CCW loops only so hole interiors remain strictly empty).
        if (skirtWidth > 0.0)
        {
            AppendFeatheredOuterSkirt(
                output,
                pts,
                coreColors,
                boundaryLoops,
                origin,
                skirtWidth,
                minX,
                minY,
                invW,
                invH,
                opts.NormalizeUvs,
                uvScale);
        }

        return output;
    }

    /// <summary>
    /// Creates a classic Gothic two-centered pointed arch silhouette with a strictly contained hollow pointed lancet opening.
    /// Centered on <c>x = 0</c> and resting on <c>y = 0</c>. Outer loop is CCW; hole loop is CW.
    /// </summary>
    /// <param name="width">Total outer width of the arch frame.</param>
    /// <param name="height">Total outer height from base plinth to pointed apex.</param>
    /// <param name="pillarWidth">Thickness of each vertical side jamb pillar.</param>
    /// <param name="archThickness">Radial/crown thickness at the pointed apex.</param>
    public static GeneralPolygon2d CreateGothicPointedArchSilhouette(
        double width,
        double height,
        double pillarWidth,
        double archThickness)
    {
        double w = (double.IsFinite(width) && width > 0.0) ? Math.Max(0.4, width) : 3.0;
        double h = (double.IsFinite(height) && height > 0.0) ? Math.Max(0.6, height) : 4.5;
        double halfW = w * 0.5;

        double rawPillar = (double.IsFinite(pillarWidth) && pillarWidth > 0.0) ? pillarWidth : w * 0.18;
        double pillarW = Math.Clamp(rawPillar, halfW * 0.16, halfW * 0.72);
        double innerHalfW = halfW - pillarW;

        double archH = Math.Min(h * 0.62, Math.Max(h * 0.46, halfW * 1.15));
        double springY = h - archH;

        double rawArchT = (double.IsFinite(archThickness) && archThickness > 0.0) ? archThickness : pillarW;
        double maxArchT = Math.Min(h * 0.38, archH * 0.72);
        double minArchT = Math.Min(maxArchT, h * 0.06);
        double archT = Math.Clamp(rawArchT, minArchT, maxArchT);

        double sillY = Math.Min(h * 0.05, Math.Max(0.02, Math.Min(pillarW, archT) * 0.25));
        double innerApexY = h - archT;
        double innerSpringY = Math.Min(springY, innerApexY - Math.Max(0.15 * innerHalfW, 0.08 * h));
        if (innerSpringY < sillY + 0.08 * h)
            innerSpringY = sillY + 0.5 * (innerApexY - sillY);

        const int arcSegments = 16;
        Vector2d[] outerRightArc = SamplePointedArchRightCurve(halfW, springY, h, arcSegments);
        Vector2d[] innerRightArc = SamplePointedArchRightCurve(innerHalfW, innerSpringY, innerApexY, arcSegments);

        // Enforce strict containment against the piecewise-linear outer right arch polyline even on extreme aspect ratios.
        double minClearance = Math.Max(1e-3, Math.Min(pillarW, archT) * 0.20);
        for (int i = 0; i < innerRightArc.Length - 1; ++i)
        {
            double y = innerRightArc[i].y;
            double maxOuterX = SampleRightArchHalfWidthAtY(outerRightArc, halfW, springY, y);
            double clampedX = Math.Min(innerRightArc[i].x, Math.Max(0.0, maxOuterX - minClearance));
            innerRightArc[i] = new Vector2d(clampedX, y);
        }
        // Keep the top vertex centered at x = 0 and strictly below outer apex.
        innerRightArc[innerRightArc.Length - 1] = new Vector2d(0.0, Math.Min(innerApexY, h - minClearance));

        // Build outer loop in CCW order: bottom-left -> bottom-right -> right jamb -> right arc -> apex -> left arc -> left jamb.
        var outerVerts = new List<Vector2d>(2 * arcSegments + 4)
        {
            new Vector2d(-halfW, 0.0),
            new Vector2d(halfW, 0.0)
        };
        for (int i = 0; i < outerRightArc.Length; ++i)
            outerVerts.Add(outerRightArc[i]);
        for (int i = outerRightArc.Length - 2; i >= 0; --i)
            outerVerts.Add(new Vector2d(-outerRightArc[i].x, outerRightArc[i].y));

        // Build inner hole loop in CW order: bottom-left -> left jamb -> left arc -> inner apex -> right arc -> right jamb -> bottom-right.
        double holeHalfBase = Math.Min(innerHalfW, innerRightArc[0].x);
        var holeVerts = new List<Vector2d>(2 * arcSegments + 4)
        {
            new Vector2d(-holeHalfBase, sillY)
        };
        for (int i = 0; i < innerRightArc.Length; ++i)
            holeVerts.Add(new Vector2d(-innerRightArc[i].x, innerRightArc[i].y));
        for (int i = innerRightArc.Length - 2; i >= 0; --i)
            holeVerts.Add(innerRightArc[i]);
        holeVerts.Add(new Vector2d(holeHalfBase, sillY));

        var outerPoly = new Polygon2d(outerVerts.ToArray());
        if (outerPoly.IsClockwise)
            outerPoly.Reverse();

        var holePoly = new Polygon2d(holeVerts.ToArray());
        if (!holePoly.IsClockwise)
            holePoly.Reverse();

        var general = new GeneralPolygon2d(outerPoly);
        general.AddHole(holePoly, bCheckContainment: true, bCheckOrientation: true);
        return general;
    }

    /// <summary>
    /// Creates an organic, grounded mossy boulder silhouette deterministically derived from <paramref name="seed"/>.
    /// Centered on <c>x = 0</c> with its resting base at <c>y = 0</c>.
    /// </summary>
    public static GeneralPolygon2d CreateMossyBoulderSilhouette(double width, double height, uint seed)
    {
        double w = (double.IsFinite(width) && width > 0.0) ? Math.Max(0.2, width) : 2.0;
        double h = (double.IsFinite(height) && height > 0.0) ? Math.Max(0.2, height) : 1.4;

        ulong state = seed == 0 ? 0x9E3779B97F4A7C15UL : ((ulong)seed * 0xBF58476D1CE4E5B9UL) ^ 0x94D049BB133111EBUL;
        double NextUnit() => (SplitMix64(ref state) >> 11) * (1.0 / (1UL << 53));

        double p2 = NextUnit() * Math.PI * 2.0;
        double p3 = NextUnit() * Math.PI * 2.0;
        double p4 = NextUnit() * Math.PI * 2.0;
        double p5 = NextUnit() * Math.PI * 2.0;
        double p7 = NextUnit() * Math.PI * 2.0;

        double a2 = 0.045 + 0.040 * NextUnit();
        double a3 = 0.035 + 0.035 * NextUnit();
        double a4 = 0.020 + 0.025 * NextUnit();
        double a5 = 0.015 + 0.020 * NextUnit();
        double a7 = 0.008 + 0.012 * NextUnit();
        double flatBottomStrength = 0.22 + 0.14 * NextUnit();

        const int sampleCount = 40;
        var raw = new Vector2d[sampleCount];
        double minX = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity;
        double maxY = double.NegativeInfinity;

        for (int i = 0; i < sampleCount; ++i)
        {
            double angle = (i / (double)sampleCount) * (Math.PI * 2.0);
            double modulation =
                1.0
                + a2 * Math.Cos(2.0 * angle + p2)
                + a3 * Math.Cos(3.0 * angle + p3)
                + a4 * Math.Cos(4.0 * angle + p4)
                + a5 * Math.Cos(5.0 * angle + p5)
                + a7 * Math.Cos(7.0 * angle + p7);

            double x = Math.Cos(angle) * modulation;
            double y = Math.Sin(angle) * modulation;

            // Gently flatten the underside so boulders sit convincingly on stone ledges.
            if (y < 0.0)
                y *= (1.0 - flatBottomStrength * Math.Min(1.0, -y));

            raw[i] = new Vector2d(x, y);
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }

        double rawW = Math.Max(1e-9, maxX - minX);
        double rawH = Math.Max(1e-9, maxY - minY);
        double rawCenterX = 0.5 * (minX + maxX);

        var scaled = new Vector2d[sampleCount];
        for (int i = 0; i < sampleCount; ++i)
        {
            double sx = ((raw[i].x - rawCenterX) / rawW) * w;
            double sy = ((raw[i].y - minY) / rawH) * h;
            scaled[i] = new Vector2d(sx, sy);
        }

        var poly = new Polygon2d(scaled);
        if (poly.IsClockwise)
            poly.Reverse();

        return new GeneralPolygon2d(poly);
    }

    /// <summary>
    /// Creates a Gothic carved stone pillar silhouette featuring a stepped base plinth,
    /// subtly fluted/banded shaft with mid-shaft annulet ring, and a flared foliate capital beneath a chamfered abacus.
    /// Centered on <c>x = 0</c> and resting on <c>y = 0</c>.
    /// </summary>
    public static GeneralPolygon2d CreateCarvedPillarSilhouette(double width, double height)
    {
        double w = (double.IsFinite(width) && width > 0.0) ? Math.Max(0.2, width) : 1.1;
        double h = (double.IsFinite(height) && height > 0.0) ? Math.Max(0.6, height) : 4.2;
        double hw = w * 0.5;

        // Right-side symmetric profile (normalized half-width fraction, normalized height fraction).
        // Strictly non-decreasing y, strictly positive x -> guaranteed simple CCW polygon after mirroring.
        (double xFrac, double yFrac)[] profile =
        {
            // Stepped base plinth
            (1.00, 0.000),
            (1.00, 0.055),
            (0.88, 0.068),
            (0.88, 0.095),
            (0.74, 0.112),
            (0.78, 0.128),
            (0.62, 0.145),

            // Fluted lower shaft (gentle scalloped flutes + entasis)
            (0.58, 0.195),
            (0.61, 0.245),
            (0.57, 0.300),
            (0.60, 0.355),
            (0.56, 0.415),

            // Mid-shaft Gothic annulet collar band
            (0.66, 0.435),
            (0.66, 0.460),
            (0.55, 0.480),

            // Fluted upper shaft
            (0.58, 0.535),
            (0.54, 0.595),
            (0.57, 0.655),
            (0.53, 0.715),
            (0.55, 0.760),

            // Astragal necking & flared foliate capital with sculpted crocket lobes
            (0.66, 0.778),
            (0.66, 0.798),
            (0.56, 0.812),
            (0.68, 0.835),
            (0.63, 0.855),
            (0.82, 0.882),
            (0.76, 0.902),
            (0.94, 0.928),

            // Top abacus cap
            (1.00, 0.942),
            (1.00, 0.982),
            (0.95, 1.000)
        };

        var verts = new List<Vector2d>(profile.Length * 2);
        for (int i = 0; i < profile.Length; ++i)
            verts.Add(new Vector2d(profile[i].xFrac * hw, profile[i].yFrac * h));
        for (int i = profile.Length - 1; i >= 0; --i)
            verts.Add(new Vector2d(-profile[i].xFrac * hw, profile[i].yFrac * h));

        var poly = new Polygon2d(verts.ToArray());
        if (poly.IsClockwise)
            poly.Reverse();

        return new GeneralPolygon2d(poly);
    }

    private static Vector2d[] SamplePointedArchRightCurve(double halfSpan, double springY, double apexY, int segments)
    {
        double archH = Math.Max(1e-6, apexY - springY);
        var pts = new Vector2d[segments + 1];

        if (archH >= halfSpan)
        {
            // Classic two-centered circular Gothic arch centered on the spring line at (-cx, springY).
            double cx = (archH * archH - halfSpan * halfSpan) / (2.0 * halfSpan);
            double radius = halfSpan + cx;
            double maxAngle = Math.Asin(Math.Clamp(archH / radius, 0.0, 1.0));

            pts[0] = new Vector2d(halfSpan, springY);
            for (int i = 1; i < segments; ++i)
            {
                double angle = (i / (double)segments) * maxAngle;
                pts[i] = new Vector2d(-cx + radius * Math.Cos(angle), springY + radius * Math.Sin(angle));
            }
            pts[segments] = new Vector2d(0.0, apexY);
        }
        else
        {
            // Pointed quadratic Bezier fallback for very squat wide arches.
            var p0 = new Vector2d(halfSpan, springY);
            var p1 = new Vector2d(halfSpan * 0.72, springY + archH * 0.72);
            var p2 = new Vector2d(0.0, apexY);

            pts[0] = p0;
            for (int i = 1; i < segments; ++i)
            {
                double t = i / (double)segments;
                double omt = 1.0 - t;
                pts[i] = omt * omt * p0 + 2.0 * omt * t * p1 + t * t * p2;
            }
            pts[segments] = p2;
        }

        return pts;
    }

    private static double SampleRightArchHalfWidthAtY(Vector2d[] rightArc, double baseHalfW, double springY, double y)
    {
        if (y <= springY)
            return baseHalfW;

        for (int i = 0; i < rightArc.Length - 1; ++i)
        {
            Vector2d a = rightArc[i];
            Vector2d b = rightArc[i + 1];
            if (y >= a.y && y <= b.y)
            {
                double dy = b.y - a.y;
                if (dy <= 1e-12)
                    return Math.Min(a.x, b.x);
                double t = (y - a.y) / dy;
                return a.x + t * (b.x - a.x);
            }
        }

        return 0.0;
    }

    private static bool TrySanitizeOuterAndHoles(
        GeneralPolygon2d silhouette,
        out List<Vector2d> outer,
        out List<List<Vector2d>> holes,
        out AxisAlignedBox2d outerBounds,
        out double outerArea,
        out double totalHoleArea)
    {
        outer = new List<Vector2d>();
        holes = new List<List<Vector2d>>();
        outerBounds = AxisAlignedBox2d.Empty;
        outerArea = 0.0;
        totalHoleArea = 0.0;

        if (!TryComputeRawBounds(silhouette.Outer, out AxisAlignedBox2d rawBounds))
            return false;

        double diag = Math.Sqrt(rawBounds.Width * rawBounds.Width + rawBounds.Height * rawBounds.Height);
        if (!double.IsFinite(diag) || diag <= 1e-12)
            return false;

        double minEdgeLen = Math.Max(1e-9, diag * 1e-7);
        double areaEps = Math.Max(1e-14, diag * diag * 1e-12);

        List<Vector2d>? cleanedOuter = CleanLoop(silhouette.Outer, minEdgeLen, areaEps, wantCcw: true, out outerArea);
        if (cleanedOuter == null)
            return false;

        outer = cleanedOuter;
        outerBounds = AxisAlignedBox2d.Empty;
        foreach (Vector2d v in outer)
            outerBounds.Contain(v);

        foreach (Polygon2d hole in silhouette.Holes)
        {
            if (hole == null || hole.VertexCount < 3)
                continue;
            List<Vector2d>? cleanedHole = CleanLoop(hole, minEdgeLen, areaEps, wantCcw: false, out double holeArea);
            if (cleanedHole == null)
                continue;
            holes.Add(cleanedHole);
            totalHoleArea += holeArea;
        }

        return true;
    }

    private static bool TryComputeRawBounds(Polygon2d poly, out AxisAlignedBox2d bounds)
    {
        bounds = AxisAlignedBox2d.Empty;
        int count = poly.VertexCount;
        if (count < 3)
            return false;

        for (int i = 0; i < count; ++i)
        {
            Vector2d v = poly[i];
            if (!double.IsFinite(v.x) || !double.IsFinite(v.y))
                return false;
            bounds.Contain(v);
        }

        return bounds.Width > 0.0 || bounds.Height > 0.0;
    }

    private static List<Vector2d>? CleanLoop(Polygon2d poly, double minEdgeLen, double areaEps, bool wantCcw, out double absArea)
    {
        absArea = 0.0;
        int n = poly.VertexCount;
        if (n < 3)
            return null;

        double minEdgeSq = minEdgeLen * minEdgeLen;
        var result = new List<Vector2d>(n);

        for (int i = 0; i < n; ++i)
        {
            Vector2d v = poly[i];
            if (!double.IsFinite(v.x) || !double.IsFinite(v.y))
                return null;

            if (result.Count > 0 && result[^1].DistanceSquared(v) <= minEdgeSq)
                continue;

            result.Add(v);
        }

        while (result.Count >= 2 && result[^1].DistanceSquared(result[0]) <= minEdgeSq)
            result.RemoveAt(result.Count - 1);

        if (result.Count < 3)
            return null;

        double signedArea = ComputeSignedArea(result);
        absArea = Math.Abs(signedArea);
        if (!double.IsFinite(absArea) || absArea <= areaEps)
            return null;

        bool isCcw = signedArea > 0.0;
        if (isCcw != wantCcw)
            result.Reverse();

        return result;
    }

    private static double ComputeSignedArea(IReadOnlyList<Vector2d> loop)
    {
        int n = loop.Count;
        if (n < 3)
            return 0.0;

        double sum = 0.0;
        Vector2d o = loop[0];
        for (int i = 1; i + 1 < n; ++i)
        {
            Vector2d v1 = loop[i] - o;
            Vector2d v2 = loop[i + 1] - o;
            sum += v1.x * v2.y - v1.y * v2.x;
        }
        return 0.5 * sum;
    }

    private static void ExtractCompactMesh(
        ConstrainedMesh2 mesh,
        out Vector2d[] pts,
        out Index3i[] tris,
        out bool[] isBoundary,
        out List<(int From, int To)> boundaryEdges)
    {
        IReadOnlyList<Vector2d> rawVerts = mesh.Vertices;
        IReadOnlyList<Index3i> rawTris = mesh.Triangles;
        IReadOnlyList<Index3i> rawNeighbours = mesh.Neighbours;

        int rawV = rawVerts.Count;
        int tCount = rawTris.Count;

        var used = new bool[rawV];
        for (int t = 0; t < tCount; ++t)
        {
            Index3i tri = rawTris[t];
            used[tri.a] = true;
            used[tri.b] = true;
            used[tri.c] = true;
        }

        var remap = new int[rawV];
        int compactCount = 0;
        for (int v = 0; v < rawV; ++v)
            remap[v] = used[v] ? compactCount++ : -1;

        pts = new Vector2d[compactCount];
        for (int v = 0; v < rawV; ++v)
        {
            int id = remap[v];
            if (id >= 0)
                pts[id] = rawVerts[v];
        }

        tris = new Index3i[tCount];
        isBoundary = new bool[compactCount];
        boundaryEdges = new List<(int From, int To)>();

        for (int t = 0; t < tCount; ++t)
        {
            Index3i rt = rawTris[t];
            int a = remap[rt.a];
            int b = remap[rt.b];
            int c = remap[rt.c];
            tris[t] = new Index3i(a, b, c);

            Index3i nb = rawNeighbours[t];
            if (nb.a == -1)
            {
                isBoundary[b] = true;
                isBoundary[c] = true;
                boundaryEdges.Add((b, c));
            }
            if (nb.b == -1)
            {
                isBoundary[c] = true;
                isBoundary[a] = true;
                boundaryEdges.Add((c, a));
            }
            if (nb.c == -1)
            {
                isBoundary[a] = true;
                isBoundary[b] = true;
                boundaryEdges.Add((a, b));
            }
        }
    }

    private static void BuildCotangentLaplacian(
        Vector2d[] pts,
        Index3i[] tris,
        out int[] rowOffsets,
        out int[] colIndices,
        out double[] edgeWeights,
        out double[] diagWeights,
        out double[] vertexAreas)
    {
        int vCount = pts.Length;
        vertexAreas = new double[vCount];
        var edgeMap = new Dictionary<ulong, double>(tris.Length * 2);

        void AddEdgeWeight(int u, int v, double w)
        {
            int lo = u < v ? u : v;
            int hi = u < v ? v : u;
            ulong key = ((ulong)(uint)lo << 32) | (uint)hi;
            if (edgeMap.TryGetValue(key, out double existing))
                edgeMap[key] = existing + w;
            else
                edgeMap[key] = w;
        }

        for (int t = 0; t < tris.Length; ++t)
        {
            Index3i tri = tris[t];
            Vector2d pa = pts[tri.a];
            Vector2d pb = pts[tri.b];
            Vector2d pc = pts[tri.c];

            double twoArea = (pb - pa).Cross(pc - pa);
            if (!double.IsFinite(twoArea) || twoArea <= MinDoubleAreaEps)
                continue;

            double thirdArea = twoArea / 6.0;
            vertexAreas[tri.a] += thirdArea;
            vertexAreas[tri.b] += thirdArea;
            vertexAreas[tri.c] += thirdArea;

            double cotA = (pb - pa).Dot(pc - pa) / twoArea;
            double cotB = (pc - pb).Dot(pa - pb) / twoArea;
            double cotC = (pa - pc).Dot(pb - pc) / twoArea;

            AddEdgeWeight(tri.b, tri.c, 0.5 * cotA);
            AddEdgeWeight(tri.c, tri.a, 0.5 * cotB);
            AddEdgeWeight(tri.a, tri.b, 0.5 * cotC);
        }

        // Sort undirected edges deterministically before populating CSR adjacency so summation order is invariant.
        var sortedKeys = new ulong[edgeMap.Count];
        edgeMap.Keys.CopyTo(sortedKeys, 0);
        Array.Sort(sortedKeys);

        var adjCounts = new int[vCount];
        for (int i = 0; i < sortedKeys.Length; ++i)
        {
            int lo = (int)(sortedKeys[i] >> 32);
            int hi = (int)(uint)sortedKeys[i];
            adjCounts[lo]++;
            adjCounts[hi]++;
        }

        rowOffsets = new int[vCount + 1];
        for (int v = 0; v < vCount; ++v)
            rowOffsets[v + 1] = rowOffsets[v] + adjCounts[v];

        int totalEntries = rowOffsets[vCount];
        colIndices = new int[totalEntries];
        edgeWeights = new double[totalEntries];
        diagWeights = new double[vCount];

        var writeCursor = (int[])rowOffsets.Clone();
        for (int i = 0; i < sortedKeys.Length; ++i)
        {
            ulong key = sortedKeys[i];
            int lo = (int)(key >> 32);
            int hi = (int)(uint)key;
            double w = edgeMap[key];
            if (!double.IsFinite(w) || w < MinCotWeight)
                w = MinCotWeight;

            int posLo = writeCursor[lo]++;
            colIndices[posLo] = hi;
            edgeWeights[posLo] = w;
            diagWeights[lo] += w;

            int posHi = writeCursor[hi]++;
            colIndices[posHi] = lo;
            edgeWeights[posHi] = w;
            diagWeights[hi] += w;
        }
    }

    private static double[] SolveReliefHeights(
        Vector2d[] pts,
        Index3i[] tris,
        bool[] isBoundary,
        int[] rowOffsets,
        int[] colIndices,
        double[] edgeWeights,
        double[] diagWeights,
        double[] vertexAreas,
        Vector2d origin,
        double cellSize,
        double maxDepth,
        double profilePower,
        int iterations,
        double omega,
        IReadOnlyList<ReliefRidgePin>? ridgePins)
    {
        int vCount = pts.Length;
        var z = new double[vCount];

        // Collect valid pins once in origin-shifted local space.
        var validPins = new List<ReliefRidgePin>();
        if (ridgePins != null)
        {
            for (int p = 0; p < ridgePins.Count; ++p)
            {
                ReliefRidgePin pin = ridgePins[p];
                if (!double.IsFinite(pin.Point.x) || !double.IsFinite(pin.Point.y) ||
                    !double.IsFinite(pin.TargetHeight) || !double.IsFinite(pin.Radius) ||
                    pin.Radius <= 0.0)
                {
                    continue;
                }
                validPins.Add(new ReliefRidgePin(pin.Point - origin, Math.Max(0.0, pin.TargetHeight), pin.Radius));
            }
        }

        if (maxDepth <= 0.0 && validPins.Count == 0)
            return z;

        // Solve base Poisson system (-Delta u = 1 with Dirichlet u = 0 on outer & hole boundaries).
        var u = new double[vCount];
        if (maxDepth > 0.0)
        {
            for (int iter = 0; iter < iterations; ++iter)
            {
                for (int i = 0; i < vCount; ++i)
                {
                    if (isBoundary[i])
                        continue;

                    double diag = diagWeights[i];
                    if (diag <= 0.0)
                        continue;

                    double sum = vertexAreas[i];
                    int start = rowOffsets[i];
                    int end = rowOffsets[i + 1];
                    for (int e = start; e < end; ++e)
                        sum += edgeWeights[e] * u[colIndices[e]];

                    double gs = sum / diag;
                    double next = (1.0 - omega) * u[i] + omega * gs;
                    u[i] = next > 0.0 ? next : 0.0;
                }
            }

            double uMax = 0.0;
            for (int i = 0; i < vCount; ++i)
                if (!isBoundary[i] && u[i] > uMax) uMax = u[i];

            if (uMax > 1e-18)
            {
                double invMax = 1.0 / uMax;
                for (int i = 0; i < vCount; ++i)
                {
                    if (isBoundary[i])
                    {
                        z[i] = 0.0;
                    }
                    else
                    {
                        double hNorm = Math.Clamp(u[i] * invMax, 0.0, 1.0);
                        z[i] = maxDepth * Math.Pow(hNorm, profilePower);
                    }
                }
            }
        }

        if (validPins.Count == 0)
            return z;

        // Blend ridge pins via a screened-Poisson residual field delta with delta = 0 on all boundaries.
        var pinWeightSum = new double[vCount];
        var pinWeightedTarget = new double[vCount];
        var pinMaxStrength = new double[vCount];
        bool anyPinnedVertex = false;

        for (int p = 0; p < validPins.Count; ++p)
        {
            ReliefRidgePin pin = validPins[p];
            double radius = pin.Radius;
            double radiusSq = radius * radius;
            bool hitAny = false;

            for (int i = 0; i < vCount; ++i)
            {
                if (isBoundary[i])
                    continue;

                double dSq = pts[i].DistanceSquared(pin.Point);
                if (dSq >= radiusSq)
                    continue;

                double t = Math.Sqrt(dSq) / radius;
                double s = 1.0 - t * t * (3.0 - 2.0 * t); // smoothstep C1 falloff: 1 at center, 0 at radius
                if (s <= 0.0)
                    continue;

                pinWeightSum[i] += s;
                pinWeightedTarget[i] += s * pin.TargetHeight;
                if (s > pinMaxStrength[i])
                    pinMaxStrength[i] = s;
                hitAny = true;
                anyPinnedVertex = true;
            }

            // If a tiny pin sits strictly inside the solid mesh without hitting an interior vertex within Radius,
            // anchor it to the nearest interior vertex within one cellSize so it still sculpts deterministically.
            if (!hitAny && IsPointInsideMesh(pts, tris, pin.Point))
            {
                double maxSnapSq = cellSize * cellSize;
                int bestIdx = -1;
                double bestDistSq = maxSnapSq;
                for (int i = 0; i < vCount; ++i)
                {
                    if (isBoundary[i])
                        continue;
                    double dSq = pts[i].DistanceSquared(pin.Point);
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0)
                {
                    pinWeightSum[bestIdx] += 1.0;
                    pinWeightedTarget[bestIdx] += pin.TargetHeight;
                    pinMaxStrength[bestIdx] = 1.0;
                    anyPinnedVertex = true;
                }
            }
        }

        if (!anyPinnedVertex)
            return z;

        const double springGain = 40.0;
        var springK = new double[vCount];
        var deltaTarget = new double[vCount];
        for (int i = 0; i < vCount; ++i)
        {
            if (isBoundary[i] || pinWeightSum[i] <= 0.0)
                continue;
            double targetZ = pinWeightedTarget[i] / pinWeightSum[i];
            springK[i] = springGain * diagWeights[i] * pinMaxStrength[i];
            deltaTarget[i] = targetZ - z[i];
        }

        var delta = new double[vCount];
        double pinnedOmega = Math.Min(omega, 1.15);
        for (int iter = 0; iter < iterations; ++iter)
        {
            for (int i = 0; i < vCount; ++i)
            {
                if (isBoundary[i])
                    continue;

                double k = springK[i];
                double denom = diagWeights[i] + k;
                if (denom <= 0.0)
                    continue;

                double sum = k * deltaTarget[i];
                int start = rowOffsets[i];
                int end = rowOffsets[i + 1];
                for (int e = start; e < end; ++e)
                    sum += edgeWeights[e] * delta[colIndices[e]];

                double gs = sum / denom;
                double localOmega = k > 0.0 ? pinnedOmega : omega;
                delta[i] = (1.0 - localOmega) * delta[i] + localOmega * gs;
            }
        }

        for (int i = 0; i < vCount; ++i)
        {
            if (isBoundary[i])
            {
                z[i] = 0.0;
            }
            else
            {
                double val = z[i] + delta[i];
                z[i] = (double.IsFinite(val) && val > 0.0) ? val : 0.0;
            }
        }

        return z;
    }

    private static bool IsPointInsideMesh(Vector2d[] pts, Index3i[] tris, Vector2d p)
    {
        const double eps = -1e-12;
        for (int t = 0; t < tris.Length; ++t)
        {
            Index3i tri = tris[t];
            Vector2d a = pts[tri.a];
            Vector2d b = pts[tri.b];
            Vector2d c = pts[tri.c];

            if ((b - a).Cross(p - a) >= eps &&
                (c - b).Cross(p - b) >= eps &&
                (a - c).Cross(p - c) >= eps)
            {
                return true;
            }
        }
        return false;
    }

    private static Vector3d[] ComputeSmoothNormals(Vector3d[] positions, Index3i[] tris)
    {
        int vCount = positions.Length;
        var normals = new Vector3d[vCount];

        for (int t = 0; t < tris.Length; ++t)
        {
            Index3i tri = tris[t];
            Vector3d a = positions[tri.a];
            Vector3d e1 = positions[tri.b] - a;
            Vector3d e2 = positions[tri.c] - a;
            Vector3d faceNormal = Vector3d.Cross(e1, e2);

            normals[tri.a] += faceNormal;
            normals[tri.b] += faceNormal;
            normals[tri.c] += faceNormal;
        }

        for (int i = 0; i < vCount; ++i)
        {
            Vector3d n = normals[i];
            double lenSq = n.LengthSquared;
            if (double.IsFinite(lenSq) && lenSq > 1e-24)
            {
                double invLen = 1.0 / Math.Sqrt(lenSq);
                normals[i] = new Vector3d(n.x * invLen, n.y * invLen, n.z * invLen);
            }
            else
            {
                normals[i] = Vector3d.AxisZ;
            }
        }

        return normals;
    }

    private static double[] ComputeBoundaryDistances(
        Vector2d[] pts,
        bool[] isBoundary,
        int[] rowOffsets,
        int[] colIndices)
    {
        int vCount = pts.Length;
        var dist = new double[vCount];
        var pq = new PriorityQueue<int, (double Dist, int Id)>();

        for (int i = 0; i < vCount; ++i)
        {
            if (isBoundary[i])
            {
                dist[i] = 0.0;
                pq.Enqueue(i, (0.0, i));
            }
            else
            {
                dist[i] = double.PositiveInfinity;
            }
        }

        while (pq.TryDequeue(out int u, out (double Dist, int Id) priority))
        {
            if (priority.Dist > dist[u])
                continue;

            int start = rowOffsets[u];
            int end = rowOffsets[u + 1];
            Vector2d pu = pts[u];
            for (int e = start; e < end; ++e)
            {
                int v = colIndices[e];
                double next = priority.Dist + pu.Distance(pts[v]);
                if (next < dist[v])
                {
                    dist[v] = next;
                    pq.Enqueue(v, (next, v));
                }
            }
        }

        for (int i = 0; i < vCount; ++i)
            if (!double.IsFinite(dist[i])) dist[i] = 0.0;

        return dist;
    }

    private static List<List<int>> ExtractDirectedBoundaryLoops(List<(int From, int To)> boundaryEdges, int vertexCount)
    {
        var loops = new List<List<int>>();
        if (boundaryEdges.Count == 0)
            return loops;

        // Sort directed boundary edges deterministically for consistent loop extraction.
        var sorted = new List<(int From, int To)>(boundaryEdges);
        sorted.Sort((a, b) =>
        {
            int c = a.From.CompareTo(b.From);
            return c != 0 ? c : a.To.CompareTo(b.To);
        });

        var outEdges = new List<int>?[vertexCount];
        var outEdgeIdx = new List<int>?[vertexCount];
        for (int e = 0; e < sorted.Count; ++e)
        {
            int from = sorted[e].From;
            int to = sorted[e].To;
            List<int> edges = outEdges[from] ??= new List<int>(2);
            List<int> edgeIds = outEdgeIdx[from] ??= new List<int>(2);
            edges.Add(to);
            edgeIds.Add(e);
        }

        var used = new bool[sorted.Count];
        for (int e = 0; e < sorted.Count; ++e)
        {
            if (used[e])
                continue;

            var loop = new List<int>();
            int startV = sorted[e].From;
            int currEdge = e;
            bool closed = false;

            for (int guard = 0; guard <= sorted.Count; ++guard)
            {
                used[currEdge] = true;
                int u = sorted[currEdge].From;
                int v = sorted[currEdge].To;
                loop.Add(u);

                if (v == startV)
                {
                    closed = true;
                    break;
                }

                List<int>? candidates = outEdges[v];
                List<int>? candIds = outEdgeIdx[v];
                if (candidates == null || candIds == null)
                    break;

                int nextEdge = -1;
                for (int k = 0; k < candidates.Count; ++k)
                {
                    if (!used[candIds[k]])
                    {
                        nextEdge = candIds[k];
                        break;
                    }
                }

                if (nextEdge < 0)
                    break;
                currEdge = nextEdge;
            }

            if (closed && loop.Count >= 3)
                loops.Add(loop);
        }

        return loops;
    }

    private static double[] ComputeBoundaryConcavity(Vector2d[] pts, List<List<int>> boundaryLoops, int vertexCount)
    {
        var concavity = new double[vertexCount];

        for (int l = 0; l < boundaryLoops.Count; ++l)
        {
            List<int> loop = boundaryLoops[l];
            int n = loop.Count;
            if (n < 3)
                continue;

            for (int i = 0; i < n; ++i)
            {
                int prev = loop[(i - 1 + n) % n];
                int curr = loop[i];
                int next = loop[(i + 1) % n];

                Vector2d dIn = pts[curr] - pts[prev];
                Vector2d dOut = pts[next] - pts[curr];
                double lenIn = dIn.Length;
                double lenOut = dOut.Length;
                if (lenIn <= 1e-12 || lenOut <= 1e-12)
                    continue;

                dIn /= lenIn;
                dOut /= lenOut;

                // Solid domain lies on the left of every directed boundary edge.
                // A right turn (cross < 0) indicates a concave/reflex solid corner.
                double turn = dIn.Cross(dOut);
                double c = Math.Clamp(-turn, 0.0, 1.0);
                if (c > concavity[curr])
                    concavity[curr] = c;
            }
        }

        return concavity;
    }

    private static void AppendFeatheredOuterSkirt(
        NextGenMeshBuffer output,
        Vector2d[] pts,
        Vector4f[] coreColors,
        List<List<int>> boundaryLoops,
        Vector2d origin,
        double skirtWidth,
        double minX,
        double minY,
        double invW,
        double invH,
        bool normalizeUvs,
        double uvScale)
    {
        for (int l = 0; l < boundaryLoops.Count; ++l)
        {
            List<int> loop = boundaryLoops[l];
            int n = loop.Count;
            if (n < 3)
                continue;

            // Only attach feathered skirts to outer loops (CCW -> positive signed area), never hole loops.
            var loopPts = new Vector2d[n];
            for (int i = 0; i < n; ++i)
                loopPts[i] = pts[loop[i]];

            if (ComputeSignedArea(loopPts) <= 0.0)
                continue;

            var miterDir = new Vector2d[n];
            var offsets = new double[n];

            for (int i = 0; i < n; ++i)
            {
                Vector2d pPrev = loopPts[(i - 1 + n) % n];
                Vector2d pCurr = loopPts[i];
                Vector2d pNext = loopPts[(i + 1) % n];

                Vector2d eIn = pCurr - pPrev;
                Vector2d eOut = pNext - pCurr;
                Vector2d nIn = eIn.LengthSquared > 1e-24 ? eIn.Perp.Normalized : Vector2d.Zero;
                Vector2d nOut = eOut.LengthSquared > 1e-24 ? eOut.Perp.Normalized : Vector2d.Zero;

                Vector2d avg = nIn + nOut;
                if (avg.LengthSquared > 1e-12)
                {
                    Vector2d dir = avg.Normalized;
                    double cosHalf = Math.Max(0.4, dir.Dot(nOut));
                    double scale = Math.Min(1.75, 1.0 / cosHalf);
                    miterDir[i] = dir;
                    offsets[i] = skirtWidth * scale;
                }
                else
                {
                    Vector2d fallback = nOut.LengthSquared > 1e-12 ? nOut : nIn;
                    miterDir[i] = fallback;
                    offsets[i] = skirtWidth;
                }
            }

            // Clamp offsets along tightly concave outer corners so skirt quads never fold or invert.
            for (int iter = 0; iter < 4; ++iter)
            {
                bool adjusted = false;
                for (int i = 0; i < n; ++i)
                {
                    int j = (i + 1) % n;
                    Vector2d u0 = loopPts[i];
                    Vector2d u1 = loopPts[j];
                    Vector2d e = u1 - u0;
                    double eLenSq = e.LengthSquared;
                    if (eLenSq <= 1e-24)
                        continue;

                    Vector2d w0 = u0 + miterDir[i] * offsets[i];
                    Vector2d w1 = u1 + miterDir[j] * offsets[j];

                    double a1 = (w0 - u0).Cross(w1 - u0);
                    double a2 = (w1 - u0).Cross(u1 - u0);
                    double proj = (w1 - w0).Dot(e);
                    if (a1 <= 1e-12 || a2 <= 1e-12 || proj <= 0.0)
                    {
                        offsets[i] *= 0.5;
                        offsets[j] *= 0.5;
                        adjusted = true;
                    }
                }
                if (!adjusted)
                    break;
            }

            var outerVertexIds = new int[n];
            for (int i = 0; i < n; ++i)
            {
                int coreIdx = loop[i];
                Vector2d pOut = loopPts[i] + miterDir[i] * offsets[i];
                double wx = pOut.x + origin.x;
                double wy = pOut.y + origin.y;
                Vector2d uv = ComputePlanarUv(wx, wy, minX, minY, invW, invH, normalizeUvs, uvScale);
                Vector4f skirtColor = new Vector4f(coreColors[coreIdx].x, 0.5f, 0.0f, 0.0f);
                outerVertexIds[i] = output.AddVertex(new Vector3d(wx, wy, 0.0), Vector3d.AxisZ, uv, skirtColor);
            }

            for (int i = 0; i < n; ++i)
            {
                int j = (i + 1) % n;
                Vector2d u0 = loopPts[i];
                Vector2d u1 = loopPts[j];
                Vector2d w0 = u0 + miterDir[i] * offsets[i];
                Vector2d w1 = u1 + miterDir[j] * offsets[j];
                if ((w0 - u0).Cross(w1 - u0) <= 1e-14 || (w1 - u0).Cross(u1 - u0) <= 1e-14)
                    continue;

                output.AddQuad(loop[i], outerVertexIds[i], outerVertexIds[j], loop[j]);
            }
        }
    }

    private static Vector2d ComputePlanarUv(
        double worldX,
        double worldY,
        double minX,
        double minY,
        double invW,
        double invH,
        bool normalizeUvs,
        double uvScale)
    {
        if (normalizeUvs)
            return new Vector2d((worldX - minX) * invW, (worldY - minY) * invH);
        return new Vector2d((worldX - minX) * uvScale, (worldY - minY) * uvScale);
    }

    private static ulong SplitMix64(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
