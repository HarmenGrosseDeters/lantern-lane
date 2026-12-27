using System;
using System.Collections.Generic;
using g3;
using g3.Clipper2;
using gs;
using G3SoftVisibility2d = g3.SoftVisibility2d;
using G3SoftVisibility2dResult = g3.SoftVisibility2dResult;

namespace LanternLane.Vigil.Core.Vigil25DNext;

/// <summary>
/// Live integration bridge connecting all 10 classes from the three ready geometry3Sharp
/// Parallax &amp; 2.5D PR branches directly into the Vigil Next-Gen 2.5D Engine Lab:
/// <list type="bullet">
/// <item><b>PR #4267</b> (<c>feat/2d-splines-fillets-ribbons</c>): <see cref="CatmullRomCurve2"/>, <see cref="PolygonFillet2d"/>, <see cref="PolygonEdgeRibbon2d"/>, <see cref="FeatheredSkirt2d"/>.</item>
/// <item><b>PR #4266</b> (<c>feat/2d-gradients-soft-lighting</c>): <see cref="PolygonGradient2d"/>, <see cref="G3SoftVisibility2d"/>, <see cref="DirectionalLightShafts2d"/>, <see cref="PolygonReliefGenerator"/>.</item>
/// <item><b>PR #4268</b> (<c>feat/2d-cage-weights-parallax</c>): <see cref="CageWeights2d"/>, <see cref="ParallaxLayerBlender2d"/>.</item>
/// </list>
/// </summary>
public static class G3ParallaxBridge
{
    /// <summary>
    /// Complete Ori-style organic island built by chaining PR #4267 + PR #4266:
    /// smooth <see cref="CatmullRomCurve2"/> / <see cref="PolygonFillet2d"/> outline,
    /// zero-T-junction opaque core + feathered alpha skirt (<see cref="FeatheredSkirt2d"/>),
    /// boundary distance / medial-axis shaded fill (<see cref="PolygonGradient2d"/>),
    /// and slope-classified edge trim ribbons (<see cref="PolygonEdgeRibbon2d"/>: Top moss, Side cliff, Bottom roots).
    /// </summary>
    public sealed class OrganicIslandBuild
    {
        public required Polygon2d Silhouette { get; init; }
        public required NextGenMeshBuffer CoreAndSkirt { get; init; }
        public required NextGenMeshBuffer GradientFill { get; init; }
        public required NextGenMeshBuffer TopTrimRibbon { get; init; }
        public required NextGenMeshBuffer SideTrimRibbon { get; init; }
        public required NextGenMeshBuffer BottomTrimRibbon { get; init; }
        public int CoreTriangles { get; init; }
        public int SkirtTriangles { get; init; }
        public double MaxInteriorDepth { get; init; }
    }

    /// <summary>
    /// Zero-overdraw multi-layer silhouette build from PR #4268 (<see cref="ParallaxLayerBlender2d"/>):
    /// each back layer has hidden front-occluded pixels subtracted cleanly via Clipper2,
    /// accompanied by exact overlap cross-fade blend meshes between adjacent depth planes.
    /// </summary>
    public sealed class ZeroOverdrawParallaxBuild
    {
        public required IReadOnlyList<NextGenMeshBuffer> LayerMeshes { get; init; }
        public required IReadOnlyList<NextGenMeshBuffer> TransitionBlendMeshes { get; init; }
        public required double[] OriginalAreas { get; init; }
        public required double[] VisibleAreas { get; init; }
    }

    /// <summary>
    /// Living flora / canopy frond bound to a 2D polygon cage via PR #4268 (<see cref="CageWeights2d"/>),
    /// supporting both Mean-Value and Harmonic coordinates with real-time zero-tear UV deformation.
    /// </summary>
    public sealed class BoundFloraCage
    {
        private readonly CageWeights2d _weights;
        private readonly Vector2d[] _restMeshPoints;
        private readonly Vector2d[] _deformedPoints;
        private readonly Vector2d[] _uvs;
        private readonly float[] _tipWeights;
        private readonly int[] _indices;
        private readonly Vector2d[] _restCage;
        private readonly Vector2d[] _workCage;
        private readonly double _baseY;
        private readonly double _height;

        internal BoundFloraCage(
            CageWeights2d weights,
            Vector2d[] restCage,
            Vector2d[] restMeshPoints,
            Vector2d[] uvs,
            float[] tipWeights,
            int[] indices,
            double baseY,
            double height)
        {
            _weights = weights;
            _restCage = restCage;
            _workCage = new Vector2d[restCage.Length];
            _restMeshPoints = restMeshPoints;
            _deformedPoints = new Vector2d[restMeshPoints.Length];
            _uvs = uvs;
            _tipWeights = tipWeights;
            _indices = indices;
            _baseY = baseY;
            _height = Math.Max(1e-4, height);
        }

        public int CageVertexCount => _restCage.Length;
        public int MeshVertexCount => _restMeshPoints.Length;
        public int TriangleCount => _indices.Length / 3;
        public CageWeightMethod Method => _weights.Method;

        /// <summary>
        /// Evaluates smooth wind sway + Hunter proximity wake parting on the cage and deforms
        /// all bound mesh vertices via <see cref="CageWeights2d.DeformInto"/>.
        /// </summary>
        public void BuildDeformedMesh(
            NextGenMeshBuffer dst,
            double time,
            double windStrength,
            double hunterLocalX,
            double hunterLocalY,
            double hunterVelX,
            double z)
        {
            ArgumentNullException.ThrowIfNull(dst);
            dst.Clear();

            for (int i = 0; i < _restCage.Length; i++)
            {
                Vector2d r = _restCage[i];
                double hNorm = Math.Clamp((r.y - _baseY) / _height, 0.0, 1.0);
                double flex = hNorm * hNorm;

                double sway = Math.Sin(time * 2.1 + r.x * 1.3 + hNorm * 1.1) * windStrength * flex;
                double wake = 0.0;
                double dx = r.x - hunterLocalX;
                double dy = r.y - hunterLocalY;
                double dSq = dx * dx + dy * dy;
                if (dSq < 2.25 * 2.25)
                {
                    double d = Math.Sqrt(dSq);
                    double fall = 1.0 - d / 2.25;
                    double dir = Math.Abs(dx) > 0.05 ? Math.Sign(dx) : (Math.Abs(hunterVelX) > 0.1 ? Math.Sign(hunterVelX) : 1.0);
                    wake = (dir * 0.62 + Math.Clamp(hunterVelX * 0.09, -0.50, 0.50)) * fall * fall * flex;
                }

                _workCage[i] = new Vector2d(r.x + sway + wake, r.y - Math.Abs(sway + wake) * 0.18 * flex);
            }

            _weights.DeformInto(_workCage, _deformedPoints);

            for (int i = 0; i < _deformedPoints.Length; i++)
            {
                Vector2d p = _deformedPoints[i];
                float tip = _tipWeights[i];
                var n = new Vector3d(Math.Clamp((p.x - _restMeshPoints[i].x) * 0.8, -0.45, 0.45), 0.18, 1.0).Normalized;
                dst.AddVertex(
                    new Vector3d(p.x, p.y, z),
                    n,
                    _uvs[i],
                    new Vector4f(0.18f * (1.0f - tip), 0.55f + 0.45f * tip, tip, 1.0f));
            }

            for (int i = 0; i < _indices.Length; i += 3)
                dst.AddTriangle(_indices[i], _indices[i + 1], _indices[i + 2]);
        }
    }

    /// <summary>
    /// Builds a smooth, rounded organic Ori-style terrain island using PR #4267
    /// (<see cref="CatmullRomCurve2"/>, <see cref="PolygonFillet2d"/>, <see cref="FeatheredSkirt2d"/>,
    /// <see cref="PolygonEdgeRibbon2d"/>) and PR #4266 (<see cref="PolygonGradient2d"/>).
    /// </summary>
    public static OrganicIslandBuild BuildOrganicTerrainIsland(
        IReadOnlyList<Vector2d> controlPoints,
        bool smoothWithCatmullRom = true,
        double filletRadius = 0.22,
        double featherWidth = 0.24,
        double ribbonOuterWidth = 0.16,
        double ribbonInnerWidth = 0.18,
        double uvScale = 0.35)
    {
        ArgumentNullException.ThrowIfNull(controlPoints);
        if (controlPoints.Count < 3)
            throw new ArgumentException("At least 3 control points are required.", nameof(controlPoints));

        Polygon2d poly;
        if (smoothWithCatmullRom)
        {
            var spline = new CatmullRomCurve2(controlPoints, closed: true, CatmullRomType.Centripetal);
            poly = spline.ToPolygon2dAdaptive(maxChordError: 0.035, maxAngleDegrees: 12.0, maxSubdivisionsPerSegment: 6);
        }
        else
        {
            poly = new Polygon2d(controlPoints);
        }

        if (poly.IsClockwise)
            poly.Reverse();

        // Apply intersection-free corner rounding via PolygonFillet2d (PR #4267)
        if (filletRadius > 1e-4)
        {
            var fillet = new PolygonFillet2d
            {
                InputPolygon = poly,
                Radius = filletRadius,
                ArcSegments = 4,
                MinTurnAngleDegrees = 12.0,
                ClampRadiusPerEdge = true
            };
            if (fillet.Compute() && fillet.ResultPolygon != null && fillet.ResultPolygon.VertexCount >= 3)
                poly = fillet.ResultPolygon;
        }

        if (poly.IsClockwise)
            poly.Reverse();

        // 1. Opaque inner core + zero-T-junction feathered alpha skirt (PR #4267)
        FeatheredSkirt2d skirtOp = FeatheredSkirt2d.BuildOpaqueCoreAndSkirt(
            poly,
            featherWidth: featherWidth,
            coreMaxEdgeLength: 0.45,
            miterLimit: 2.0,
            uvScale: uvScale);

        var coreSkirtBuf = new NextGenMeshBuffer();
        if (skirtOp.Status == RibbonStatus.Success && skirtOp.Result != null)
            AppendDMesh3AsFeathered(skirtOp.Result, coreSkirtBuf, zOffset: 0.0);

        // 2. Boundary distance & medial-axis normalized interior depth gradient mesh (PR #4266)
        var gradOp = new PolygonGradient2d
        {
            Polygon = poly,
            TargetEdgeLength = 0.40,
            UseStraightSkeletonMaxDepth = true
        };
        var gradBuf = new NextGenMeshBuffer();
        double maxDepth = 0.0;
        if (gradOp.Compute())
        {
            maxDepth = gradOp.MaxDepth;
            DMesh3? shaded = gradOp.ToShadedMesh2d(uvScale);
            if (shaded != null)
                AppendDMesh3AsGradient(shaded, gradBuf, zOffset: 0.02);
        }

        // 3. Normal-classified smart terrain edge ribbons: Top(1)=moss/cobble, Side(2)=cliff, Bottom(3)=roots (PR #4267)
        var ribbonOp = new PolygonEdgeRibbon2d
        {
            Polygon = poly,
            OuterWidth = ribbonOuterWidth,
            InnerWidth = ribbonInnerWidth,
            TopMinNormalY = 0.42,
            BottomMaxNormalY = -0.42,
            MiterLimit = 2.0,
            UvScale = uvScale
        };

        var topBuf = new NextGenMeshBuffer();
        var sideBuf = new NextGenMeshBuffer();
        var bottomBuf = new NextGenMeshBuffer();
        if (ribbonOp.Compute() && ribbonOp.Result != null)
        {
            AppendDMesh3ByGroup(ribbonOp.Result, groupId: 1, topBuf, zOffset: 0.05, upBias: 1.0f);
            AppendDMesh3ByGroup(ribbonOp.Result, groupId: 2, sideBuf, zOffset: 0.04, upBias: 0.45f);
            AppendDMesh3ByGroup(ribbonOp.Result, groupId: 3, bottomBuf, zOffset: 0.03, upBias: 0.1f);
        }

        return new OrganicIslandBuild
        {
            Silhouette = poly,
            CoreAndSkirt = coreSkirtBuf,
            GradientFill = gradBuf,
            TopTrimRibbon = topBuf,
            SideTrimRibbon = sideBuf,
            BottomTrimRibbon = bottomBuf,
            CoreTriangles = skirtOp.CoreTriangleCount,
            SkirtTriangles = skirtOp.SkirtTriangleCount,
            MaxInteriorDepth = maxDepth
        };
    }

    /// <summary>
    /// Builds a curved multi-segment 2.5D architectural relief mesh via PR #4266
    /// (<see cref="PolygonReliefGenerator"/> with <see cref="ReliefBevelProfile.QuarterCircle"/>)
    /// with smooth computed 3D vertex normals and StraightSkeleton crease-depth AO.
    /// </summary>
    public static NextGenMeshBuffer BuildCurvedBevelRelief(
        GeneralPolygon2d shape,
        double bevelWidth = 0.32,
        double height = 0.42,
        int profileSteps = 5,
        ReliefBevelProfile profile = ReliefBevelProfile.QuarterCircle,
        double uvScale = 0.45)
    {
        ArgumentNullException.ThrowIfNull(shape);

        var gen = new PolygonReliefGenerator
        {
            GeneralPolygon = shape,
            BevelWidth = bevelWidth,
            Height = height,
            ProfileSteps = profileSteps,
            Profile = profile,
            IncludeBackCap = false,
            UvScale = uvScale
        };

        var buf = new NextGenMeshBuffer();
        if (!gen.Compute() || gen.Result == null)
            return buf;

        DMesh3 dm = gen.Result;
        MeshNormals.QuickCompute(dm);

        double maxZ = Math.Max(1e-5, gen.MaxHeight);
        var remap = new Dictionary<int, int>(dm.VertexCount);
        foreach (int vid in dm.VertexIndices())
        {
            Vector3d v = dm.GetVertex(vid);
            Vector3d n = dm.HasVertexNormals ? (Vector3d)dm.GetVertexNormal(vid) : Vector3d.AxisZ;
            if (n.LengthSquared < 1e-12) n = Vector3d.AxisZ;
            else n.Normalize();
            if (n.z < 0.0) n = -n;

            Vector2d uv = dm.HasVertexUVs ? (Vector2d)dm.GetVertexUV(vid) : new Vector2d(v.x * uvScale, v.y * uvScale);
            // PolygonReliefGenerator stores AO in vertex color (1 = exposed top, lower = crease/rim).
            // Map into relief_bas.gdshader convention where COLOR.r = cavity darkness (0 = exposed, 1 = deep cavity).
            float prAo = dm.HasVertexColors ? dm.GetVertexColor(vid).x : 1.0f;
            float cavity = Math.Clamp(1.0f - prAo, 0.0f, 1.0f);
            float upBias = (float)Math.Clamp(n.y * 0.5 + 0.5, 0.0, 1.0);
            float hNorm = (float)Math.Clamp(v.z / maxZ, 0.0, 1.0);

            remap[vid] = buf.AddVertex(v, n, uv, new Vector4f(cavity, upBias, hNorm, 1.0f));
        }

        foreach (int tid in dm.TriangleIndices())
        {
            Index3i t = dm.GetTriangle(tid);
            buf.AddTriangle(remap[t.a], remap[t.b], remap[t.c]);
        }

        return buf;
    }

    /// <summary>
    /// Computes exact 2D area-light visibility with smoothstep penumbra wedges via PR #4266
    /// (<see cref="G3SoftVisibility2d"/>) inside an enclosed Gothic hall with pillar holes,
    /// returning a volumetric light mesh ready for <c>volumetric_frustum.gdshader</c>.
    /// </summary>
    public static NextGenMeshBuffer BuildSoftVisibilityLightMesh(
        GeneralPolygon2d hallRoom,
        Vector2d eye,
        double lightRadius,
        double maxRange,
        double zPlane = 0.0)
    {
        ArgumentNullException.ThrowIfNull(hallRoom);
        var buf = new NextGenMeshBuffer();

        var cdt = new ConstrainedMesh2Input();
        int[] outerIds = AddRingToInput(cdt, hallRoom.Outer, isHole: false);
        cdt.Rings.Add(new Mesh2Ring(outerIds, hole: false));
        foreach (Polygon2d hole in hallRoom.Holes)
        {
            int[] holeIds = AddRingToInput(cdt, hole, isHole: true);
            cdt.Rings.Add(new Mesh2Ring(holeIds, hole: true));
        }

        ConstrainedTriangulation2Result tri = new ConstrainedDelaunayMesh2().Compute(cdt);
        if (tri.Status != Triangulation2Status.Success || tri.Mesh == null)
            return buf;

        var vis = new G3SoftVisibility2d(tri.Mesh);
        G3SoftVisibility2dResult res = vis.Compute(eye, lightRadius);
        DMesh3? dm = res.ToLightMesh2d();
        if (dm == null)
            return buf;

        double invRange = 1.0 / Math.Max(0.25, maxRange);
        var remap = new Dictionary<int, int>(dm.VertexCount);
        foreach (int vid in dm.VertexIndices())
        {
            Vector3d v = dm.GetVertex(vid);
            double dist = Math.Sqrt((v.x - eye.x) * (v.x - eye.x) + (v.y - eye.y) * (v.y - eye.y));
            float radial = (float)Math.Clamp(1.0 - dist * invRange, 0.0, 1.0);
            float penumbra = dm.HasVertexColors ? Math.Clamp(dm.GetVertexColor(vid).x, 0.0f, 1.0f) : 1.0f;
            float u = (float)Math.Clamp(dist * invRange, 0.0, 1.0);

            remap[vid] = buf.AddVertex(
                new Vector3d(v.x, v.y, zPlane),
                Vector3d.AxisZ,
                new Vector2d(u, penumbra),
                new Vector4f(radial, penumbra, 0.0f, radial * penumbra));
        }

        foreach (int tid in dm.TriangleIndices())
        {
            Index3i t = dm.GetTriangle(tid);
            buf.AddTriangle(remap[t.a], remap[t.b], remap[t.c]);
        }

        return buf;
    }

    /// <summary>
    /// Computes directional clipped canopy / stained-glass moonlight god-rays via PR #4266
    /// (<see cref="DirectionalLightShafts2d"/>), emitting volumetric shaft geometry.
    /// </summary>
    public static NextGenMeshBuffer BuildCanopyLightShafts(
        AxisAlignedBox2d bounds,
        Vector2d lightDirection,
        IReadOnlyList<Segment2d> occluders,
        double zPlane = 0.0)
    {
        ArgumentNullException.ThrowIfNull(occluders);
        var op = new DirectionalLightShafts2d
        {
            Bounds = bounds,
            LightDirection = lightDirection,
            OccluderSegments = occluders
        };

        var buf = new NextGenMeshBuffer();
        if (!op.Compute())
            return buf;

        DMesh3? dm = op.ToShaftMesh2d();
        if (dm == null)
            return buf;

        var remap = new Dictionary<int, int>(dm.VertexCount);
        foreach (int vid in dm.VertexIndices())
        {
            Vector3d v = dm.GetVertex(vid);
            Vector2d uv = dm.HasVertexUVs ? (Vector2d)dm.GetVertexUV(vid) : Vector2d.Zero;
            float fade = dm.HasVertexColors ? Math.Clamp(dm.GetVertexColor(vid).x, 0.0f, 1.0f) : 1.0f;
            float acrossSoft = (float)Math.Sin(Math.Clamp(uv.x, 0.0, 1.0) * Math.PI);
            remap[vid] = buf.AddVertex(
                new Vector3d(v.x, v.y, zPlane),
                Vector3d.AxisZ,
                uv,
                new Vector4f(fade, acrossSoft, 1.0f, fade * (0.35f + 0.65f * acrossSoft)));
        }

        foreach (int tid in dm.TriangleIndices())
        {
            Index3i t = dm.GetTriangle(tid);
            buf.AddTriangle(remap[t.a], remap[t.b], remap[t.c]);
        }

        return buf;
    }

    /// <summary>
    /// Runs PR #4268 (<see cref="ParallaxLayerBlender2d"/>) across a stack of parallax hill/arch
    /// silhouettes from front to back: subtracts occluded back-layer pixels for zero overdraw
    /// and generates exact cross-fade overlap meshes between consecutive layers.
    /// </summary>
    public static ZeroOverdrawParallaxBuild BuildZeroOverdrawParallaxStack(
        IReadOnlyList<ParallaxLayerInput> layersFrontToBack,
        double skirtOverlapMargin = 0.15,
        double transitionWidth = 0.30,
        double uvScale = 0.25)
    {
        ArgumentNullException.ThrowIfNull(layersFrontToBack);

        IReadOnlyList<VisibleParallaxLayer> visible = ParallaxLayerBlender2d.ComputeVisibleRegions(
            layersFrontToBack,
            skirtOverlapMargin);

        var layerMeshes = new List<NextGenMeshBuffer>(visible.Count);
        var originalAreas = new double[visible.Count];
        var visibleAreas = new double[visible.Count];

        for (int i = 0; i < visible.Count; i++)
        {
            originalAreas[i] = visible[i].OriginalArea;
            visibleAreas[i] = visible[i].VisibleArea;

            var buf = new NextGenMeshBuffer();
            foreach (GeneralPolygon2d shape in visible[i].VisibleShapes)
            {
                FeatheredSkirt2d skirt = FeatheredSkirt2d.BuildOpaqueCoreAndSkirt(
                    shape,
                    featherWidth: Math.Max(0.08, skirtOverlapMargin),
                    coreMaxEdgeLength: 0.75,
                    uvScale: uvScale);
                if (skirt.Status == RibbonStatus.Success && skirt.Result != null)
                    AppendDMesh3AsFeathered(skirt.Result, buf, zOffset: 0.0);
            }
            layerMeshes.Add(buf);
        }

        var transitions = new List<NextGenMeshBuffer>(Math.Max(0, layersFrontToBack.Count - 1));
        for (int i = 0; i + 1 < layersFrontToBack.Count; i++)
        {
            ParallaxTransitionZone zone = ParallaxLayerBlender2d.ComputeTransitionMask(
                layersFrontToBack[i],
                layersFrontToBack[i + 1],
                transitionWidth: transitionWidth,
                meshEdgeLength: 0.55);

            var tBuf = new NextGenMeshBuffer();
            if (zone.BlendMesh != null)
                AppendDMesh3AsBlendMask(zone.BlendMesh, tBuf, uvScale);
            transitions.Add(tBuf);
        }

        return new ZeroOverdrawParallaxBuild
        {
            LayerMeshes = layerMeshes,
            TransitionBlendMeshes = transitions,
            OriginalAreas = originalAreas,
            VisibleAreas = visibleAreas
        };
    }

    /// <summary>
    /// Creates a living Gothic fern / hanging vine frond bound to a 6-vertex cage using PR #4268
    /// (<see cref="CageWeights2d"/> — Mean-Value or Harmonic coordinates).
    /// </summary>
    public static BoundFloraCage CreateBoundGothicFern(
        double width = 1.35,
        double height = 2.15,
        CageWeightMethod method = CageWeightMethod.MeanValue)
    {
        double hw = width * 0.5;
        // 6-vertex simple CCW cage enclosing the frond cleanly
        var restCage = new[]
        {
            new Vector2d(-hw * 0.65, 0.0),
            new Vector2d(+hw * 0.65, 0.0),
            new Vector2d(+hw * 1.12, height * 0.45),
            new Vector2d(+hw * 0.85, height * 1.06),
            new Vector2d(-hw * 0.85, height * 1.06),
            new Vector2d(-hw * 1.12, height * 0.45)
        };
        var cagePoly = new Polygon2d(restCage);

        // Build a gracefully curved serrated fern frond inside the cage
        const int segsY = 7;
        var pts = new List<Vector2d>();
        var uvs = new List<Vector2d>();
        var tips = new List<float>();
        var tris = new List<int>();

        for (int r = 0; r <= segsY; r++)
        {
            double t = r / (double)segsY;
            double y = t * height;
            double spineX = Math.Sin(t * Math.PI * 0.85) * width * 0.14;
            double halfSpan = Math.Max(0.05, Math.Sin(Math.Pow(t, 0.72) * Math.PI) * hw * 0.88);
            if (r == 0) halfSpan = hw * 0.22;
            if (r == segsY) halfSpan = hw * 0.05;

            pts.Add(new Vector2d(spineX - halfSpan, y));
            uvs.Add(new Vector2d(0.0, 1.0 - t));
            tips.Add((float)t);

            pts.Add(new Vector2d(spineX, y));
            uvs.Add(new Vector2d(0.5, 1.0 - t));
            tips.Add((float)t);

            pts.Add(new Vector2d(spineX + halfSpan, y));
            uvs.Add(new Vector2d(1.0, 1.0 - t));
            tips.Add((float)t);
        }

        for (int r = 0; r < segsY; r++)
        {
            int row0 = r * 3;
            int row1 = (r + 1) * 3;
            // Left half
            tris.Add(row0 + 0); tris.Add(row0 + 1); tris.Add(row1 + 1);
            tris.Add(row0 + 0); tris.Add(row1 + 1); tris.Add(row1 + 0);
            // Right half
            tris.Add(row0 + 1); tris.Add(row0 + 2); tris.Add(row1 + 2);
            tris.Add(row0 + 1); tris.Add(row1 + 2); tris.Add(row1 + 1);
        }

        var cw = new CageWeights2d
        {
            Cage = cagePoly,
            Points = pts,
            Method = method,
            HarmonicTargetEdgeLength = Math.Max(0.18, width * 0.18),
            UseParallel = false
        };
        if (!cw.Compute() || cw.Status != CageWeightsStatus.Success)
            throw new InvalidOperationException($"CageWeights2d failed ({cw.Status}): {cw.Error}");

        return new BoundFloraCage(cw, restCage, pts.ToArray(), uvs.ToArray(), tips.ToArray(), tris.ToArray(), baseY: 0.0, height: height);
    }

    private static int[] AddRingToInput(ConstrainedMesh2Input input, Polygon2d ring, bool isHole)
    {
        var copy = new Polygon2d(ring);
        if (isHole && !copy.IsClockwise) copy.Reverse();
        if (!isHole && copy.IsClockwise) copy.Reverse();

        int[] ids = new int[copy.VertexCount];
        for (int i = 0; i < copy.VertexCount; i++)
        {
            ids[i] = input.Points.Count;
            input.Points.Add(copy[i]);
        }
        return ids;
    }

    private static void AppendDMesh3AsFeathered(DMesh3 dm, NextGenMeshBuffer dst, double zOffset)
    {
        var remap = new Dictionary<int, int>(dm.VertexCount);
        foreach (int vid in dm.VertexIndices())
        {
            Vector3d v = dm.GetVertex(vid);
            Vector2d uv = dm.HasVertexUVs ? (Vector2d)dm.GetVertexUV(vid) : new Vector2d(v.x, v.y);
            float alpha = dm.HasVertexColors ? Math.Clamp(dm.GetVertexColor(vid).x, 0.0f, 1.0f) : 1.0f;
            // Encode cavity=0.25*(1-alpha), upBias=0.5, height=alpha, opacity=alpha
            remap[vid] = dst.AddVertex(
                new Vector3d(v.x, v.y, v.z + zOffset),
                Vector3d.AxisZ,
                uv,
                new Vector4f(0.28f * (1.0f - alpha), 0.55f, alpha, alpha));
        }

        foreach (int tid in dm.TriangleIndices())
        {
            Index3i t = dm.GetTriangle(tid);
            dst.AddTriangle(remap[t.a], remap[t.b], remap[t.c]);
        }
    }

    private static void AppendDMesh3AsGradient(DMesh3 dm, NextGenMeshBuffer dst, double zOffset)
    {
        var remap = new Dictionary<int, int>(dm.VertexCount);
        foreach (int vid in dm.VertexIndices())
        {
            Vector3d v = dm.GetVertex(vid);
            Vector2d uv = dm.HasVertexUVs ? (Vector2d)dm.GetVertexUV(vid) : new Vector2d(v.x, v.y);
            Vector3f c = dm.HasVertexColors ? dm.GetVertexColor(vid) : Vector3f.One;
            // PolygonGradient2d stores normalized interior depth (0 at rim -> 1 at medial axis) in c.x,
            // inward normal in c.y / c.z. Use subtle curved pseudo-normal so rim lighting pops!
            double nx = (c.y * 2.0 - 1.0) * (1.0 - c.x) * 0.55;
            double ny = (c.z * 2.0 - 1.0) * (1.0 - c.x) * 0.55;
            var n = new Vector3d(-nx, -ny, 1.0).Normalized;
            float cavity = Math.Clamp(c.x * 0.65f, 0.0f, 1.0f); // deeper interior rock occlusion
            float upBias = (float)Math.Clamp(n.y * 0.5 + 0.5, 0.0, 1.0);
            remap[vid] = dst.AddVertex(
                new Vector3d(v.x, v.y, v.z + zOffset + c.x * 0.14),
                n,
                uv,
                new Vector4f(cavity, upBias, c.x, 1.0f));
        }

        foreach (int tid in dm.TriangleIndices())
        {
            Index3i t = dm.GetTriangle(tid);
            dst.AddTriangle(remap[t.a], remap[t.b], remap[t.c]);
        }
    }

    private static void AppendDMesh3ByGroup(DMesh3 dm, int groupId, NextGenMeshBuffer dst, double zOffset, float upBias)
    {
        var remap = new Dictionary<int, int>();
        foreach (int tid in dm.TriangleIndices())
        {
            if (dm.HasTriangleGroups && dm.GetTriangleGroup(tid) != groupId)
                continue;

            Index3i t = dm.GetTriangle(tid);
            int ia = MapVert(t.a);
            int ib = MapVert(t.b);
            int ic = MapVert(t.c);
            dst.AddTriangle(ia, ib, ic);
        }

        int MapVert(int vid)
        {
            if (remap.TryGetValue(vid, out int existing))
                return existing;

            Vector3d v = dm.GetVertex(vid);
            Vector2d uv = dm.HasVertexUVs ? (Vector2d)dm.GetVertexUV(vid) : Vector2d.Zero;
            Vector3f c = dm.HasVertexColors ? dm.GetVertexColor(vid) : Vector3f.One;
            // Ribbon v across width in c.y: feather slightly at outer edge (v=1) for buttery blend!
            float vCross = Math.Clamp(c.y, 0.0f, 1.0f);
            float alpha = 1.0f - MathF.Pow(vCross, 2.2f) * 0.45f;
            int id = dst.AddVertex(
                new Vector3d(v.x, v.y, v.z + zOffset),
                new Vector3d(0.0, upBias * 0.45 - 0.15, 1.0).Normalized,
                uv,
                new Vector4f(0.18f * vCross, upBias, 1.0f - vCross, alpha));
            remap[vid] = id;
            return id;
        }
    }

    private static void AppendDMesh3AsBlendMask(DMesh3 dm, NextGenMeshBuffer dst, double uvScale)
    {
        var remap = new Dictionary<int, int>(dm.VertexCount);
        foreach (int vid in dm.VertexIndices())
        {
            Vector3d v = dm.GetVertex(vid);
            float w = dm.HasVertexColors ? Math.Clamp(dm.GetVertexColor(vid).x, 0.0f, 1.0f) : 0.5f;
            remap[vid] = dst.AddVertex(
                v,
                Vector3d.AxisZ,
                new Vector2d(v.x * uvScale, v.y * uvScale),
                new Vector4f(w, 0.5f, w, w));
        }

        foreach (int tid in dm.TriangleIndices())
        {
            Index3i t = dm.GetTriangle(tid);
            dst.AddTriangle(remap[t.a], remap[t.b], remap[t.c]);
        }
    }
}
