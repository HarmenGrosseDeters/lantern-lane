using g3;

namespace LanternLane.Vigil.Core.Vigil25DNext;

/// <summary>
/// Two-dimensional line-segment occluder controlling lantern and directional moonlight shadowing.
/// </summary>
/// <param name="A">First segment endpoint in world XY coordinates.</param>
/// <param name="B">Second segment endpoint in world XY coordinates.</param>
/// <param name="BlocksLantern">Whether this segment occludes point/area lantern visibility.</param>
/// <param name="BlocksMoonlight">Whether this segment occludes directional aperture light shafts.</param>
public readonly record struct OccluderSegment2d(
    Vector2d A,
    Vector2d B,
    bool BlocksLantern = true,
    bool BlocksMoonlight = true);

/// <summary>
/// Single triangular sector emitted by 2D soft visibility analysis (either a core lit fan triangle
/// anchored at the light position or a penumbra transition wedge anchored at an occluder corner).
/// </summary>
/// <param name="Center">Apex of the triangle sector.</param>
/// <param name="LeftRayEnd">First ray endpoint (for penumbra wedges, the lit shadow-boundary edge).</param>
/// <param name="RightRayEnd">Second ray endpoint (for penumbra wedges, the faded shadow-side edge).</param>
/// <param name="LeftAlpha">Normalized alpha weight in [0, 1] at <paramref name="LeftRayEnd"/>.</param>
/// <param name="RightAlpha">Normalized alpha weight in [0, 1] at <paramref name="RightRayEnd"/>.</param>
public readonly record struct SoftVisibilitySector(
    Vector2d Center,
    Vector2d LeftRayEnd,
    Vector2d RightRayEnd,
    double LeftAlpha,
    double RightAlpha);

/// <summary>
/// Shadow-casting discontinuity ray connecting an occluder silhouette corner to the downstream
/// wall or outer light-radius hit point, used to extrude 3D volumetric ray-ribbon sheets.
/// </summary>
/// <param name="Corner">Silhouette corner where occlusion transitions.</param>
/// <param name="WallHit">Point where the grazing ray next strikes an occluder or the light radius.</param>
/// <param name="Direction">Unit ray direction from the light through the corner.</param>
/// <param name="CornerDistance">Distance from the light position to <paramref name="Corner"/>.</param>
/// <param name="HitDistance">Distance from the light position to <paramref name="WallHit"/>.</param>
public readonly record struct ShadowBoundaryRay2d(
    Vector2d Corner,
    Vector2d WallHit,
    Vector2d Direction,
    double CornerDistance,
    double HitDistance);

/// <summary>
/// Rectangular window aperture in world XY coordinates that transmits stained-glass mullion beams
/// when intact or a wider moonlight shaft clipped to <paramref name="JaggedHolePoly"/> when shattered.
/// </summary>
/// <param name="X0">First horizontal bound.</param>
/// <param name="X1">Second horizontal bound.</param>
/// <param name="Y0">First vertical bound.</param>
/// <param name="Y1">Second vertical bound.</param>
/// <param name="Tint">RGB stained-glass tint in linear/sRGB [0, 1] space.</param>
/// <param name="Shattered">Whether the glass has been broken open.</param>
/// <param name="JaggedHolePoly">Optional broken-glass opening polygon; clipped to window bounds.</param>
public readonly record struct ApertureWindow(
    double X0,
    double X1,
    double Y0,
    double Y1,
    Vector3f Tint,
    bool Shattered,
    IReadOnlyList<Vector2d>? JaggedHolePoly = null);

/// <summary>
/// Complete deterministic output of <see cref="VolumetricShadowFrustum3d.ComputeSoftVisibility2d"/>.
/// </summary>
public sealed class SoftVisibility2dResult
{
    public Vector2d LightPosition { get; }
    public double Radius { get; }
    public double LightSourceRadius { get; }
    public IReadOnlyList<SoftVisibilitySector> CoreSectors { get; }
    public IReadOnlyList<SoftVisibilitySector> PenumbraWedges { get; }
    public IReadOnlyList<ShadowBoundaryRay2d> ShadowBoundaries { get; }
    public IReadOnlyList<Vector2d> VisibilityPolygon { get; }

    public SoftVisibility2dResult(
        Vector2d lightPosition,
        double radius,
        double lightSourceRadius,
        IReadOnlyList<SoftVisibilitySector> coreSectors,
        IReadOnlyList<SoftVisibilitySector> penumbraWedges,
        IReadOnlyList<ShadowBoundaryRay2d> shadowBoundaries,
        IReadOnlyList<Vector2d> visibilityPolygon)
    {
        LightPosition = lightPosition;
        Radius = radius;
        LightSourceRadius = lightSourceRadius;
        CoreSectors = coreSectors;
        PenumbraWedges = penumbraWedges;
        ShadowBoundaries = shadowBoundaries;
        VisibilityPolygon = visibilityPolygon;
    }

    public static SoftVisibility2dResult Empty(Vector2d lightPosition, double radius, double lightSourceRadius)
    {
        return new SoftVisibility2dResult(
            lightPosition,
            radius,
            lightSourceRadius,
            Array.Empty<SoftVisibilitySector>(),
            Array.Empty<SoftVisibilitySector>(),
            Array.Empty<ShadowBoundaryRay2d>(),
            Array.Empty<Vector2d>());
    }
}

/// <summary>
/// Deterministic 2.5D/3D volumetric soft-shadow visibility, multi-plane frustum extrusion,
/// and directional stained-glass / shattered-aperture light shaft builder.
/// Uses pure geometry3Sharp primitives so it can graduate directly into geometry3Sharp.
/// </summary>
public static class VolumetricShadowFrustum3d
{
    public const int DefaultRadialSegments = 48;
    public const double CornerRayAngleEpsilon = 1e-5;
    public const double MaxPenumbraHalfAngleRad = 0.45;
    public const int PenumbraMeshSubdivisions = 3;

    private const double TwoPi = Math.PI * 2.0;
    private const double AngleDedupTolerance = 1e-7;
    private const double DiscontinuityMaxAngleGap = 2e-3;
    private const double MinSegmentLengthSq = 1e-14;
    private const double RayParamTolerance = 1e-9;
    private const double SelfHitMinT = 1e-4;
    private const double LightOriginMinT = 1e-5;

    private static readonly Vector3f DefaultLanternTint = new(1.0f, 0.72f, 0.32f);
    private static readonly Vector3f MoonlightTargetTint = new(0.86f, 0.93f, 1.0f);

    // Intact Gothic lancet layout (3 narrow vertical lancets x 2 iron-transom tiers).
    // Outer bounding span is [0.14, 0.86] on both axes so shattered openings are strictly wider
    // for every directional light angle while intact glass transmits distinct mullion sub-beams.
    private static readonly (double Min, double Max)[] IntactColumnFractions =
    {
        (0.14, 0.29),
        (0.425, 0.575),
        (0.71, 0.86)
    };

    private static readonly (double Min, double Max)[] IntactRowFractions =
    {
        (0.14, 0.45),
        (0.55, 0.86)
    };

    private readonly struct PreparedSegment
    {
        public readonly double Ax;
        public readonly double Ay;
        public readonly double Ex;
        public readonly double Ey;

        public PreparedSegment(Vector2d a, Vector2d b)
        {
            Ax = a.x;
            Ay = a.y;
            Ex = b.x - a.x;
            Ey = b.y - a.y;
        }
    }

    private readonly struct AngleSample
    {
        public readonly double Angle;
        public readonly int Seq;

        public AngleSample(double angle, int seq)
        {
            Angle = angle;
            Seq = seq;
        }
    }

    private readonly struct RayHit
    {
        public readonly double Angle;
        public readonly Vector2d Direction;
        public readonly Vector2d HitPoint;
        public readonly double Distance;
        public readonly int SegmentIndex;

        public RayHit(double angle, Vector2d direction, Vector2d hitPoint, double distance, int segmentIndex)
        {
            Angle = angle;
            Direction = direction;
            HitPoint = hitPoint;
            Distance = distance;
            SegmentIndex = segmentIndex;
        }
    }

    private readonly struct LightSpaceSegment
    {
        public readonly double S0;
        public readonly double U0;
        public readonly double S1;
        public readonly double U1;

        public LightSpaceSegment(double s0, double u0, double s1, double u1)
        {
            S0 = s0;
            U0 = u0;
            S1 = s1;
            U1 = u1;
        }

        public double EvaluateU(double s)
        {
            double ds = S1 - S0;
            if (Math.Abs(ds) <= 1e-12)
                return Math.Min(U0, U1);
            double t = Math.Clamp((s - S0) / ds, 0.0, 1.0);
            return U0 + t * (U1 - U0);
        }
    }

    private readonly struct StripEdgeSpan
    {
        public readonly double UStartA;
        public readonly double UStartB;
        public readonly double UEndA;
        public readonly double UEndB;
        public readonly double UStartMid;
        public readonly double UEndMid;
        public readonly float ColorScale;

        public StripEdgeSpan(
            double uStartA,
            double uStartB,
            double uEndA,
            double uEndB,
            float colorScale)
        {
            UStartA = uStartA;
            UStartB = uStartB;
            UEndA = uEndA;
            UEndB = uEndB;
            UStartMid = 0.5 * (uStartA + uStartB);
            UEndMid = 0.5 * (uEndA + uEndB);
            ColorScale = colorScale;
        }
    }

    private readonly struct PreparedSubPane
    {
        public readonly List<LightSpaceSegment> Edges;
        public readonly float ColorScale;

        public PreparedSubPane(List<LightSpaceSegment> edges, float colorScale)
        {
            Edges = edges;
            ColorScale = colorScale;
        }
    }

    private readonly struct UCrossing
    {
        public readonly double UMid;
        public readonly LightSpaceSegment Edge;

        public UCrossing(double uMid, LightSpaceSegment edge)
        {
            UMid = uMid;
            Edge = edge;
        }
    }

    /// <summary>
    /// Computes exact deterministic 2D angular visibility sectors, shadow discontinuity boundary rays,
    /// and soft area-light penumbra wedges around <paramref name="lightPos"/>.
    /// </summary>
    /// <param name="lightPos">Point/area light center in XY.</param>
    /// <param name="radius">Maximum influence radius (&gt; 0).</param>
    /// <param name="lightSourceRadius">Effective physical bulb radius driving penumbra width (&gt;= 0).</param>
    /// <param name="occluders">Optional occluder segments; filtered by lantern or moonlight flag.</param>
    /// <param name="radialSegments">Uniform ring samples around [0, 2pi) for smooth circular falloff.</param>
    /// <param name="forMoonlight">When true, filters on <see cref="OccluderSegment2d.BlocksMoonlight"/>; otherwise <see cref="OccluderSegment2d.BlocksLantern"/>.</param>
    public static SoftVisibility2dResult ComputeSoftVisibility2d(
        Vector2d lightPos,
        double radius,
        double lightSourceRadius,
        IReadOnlyList<OccluderSegment2d>? occluders,
        int radialSegments = DefaultRadialSegments,
        bool forMoonlight = false)
    {
        if (!lightPos.IsFinite || !double.IsFinite(radius) || radius <= 1e-9)
        {
            return SoftVisibility2dResult.Empty(
                lightPos.IsFinite ? lightPos : Vector2d.Zero,
                double.IsFinite(radius) && radius > 0.0 ? radius : 0.0,
                0.0);
        }

        double safeSourceRadius = double.IsFinite(lightSourceRadius) && lightSourceRadius > 0.0
            ? lightSourceRadius
            : 0.0;
        int ringCount = Math.Clamp(radialSegments, 8, 512);
        double radiusSq = radius * radius;

        // Filter valid occluders intersecting the light influence disc.
        var activeOccluders = new List<PreparedSegment>();
        var candidateAngles = new List<AngleSample>(ringCount + 64);
        int seq = 0;

        if (occluders != null)
        {
            for (int i = 0; i < occluders.Count; i++)
            {
                OccluderSegment2d seg = occluders[i];
                if (forMoonlight ? !seg.BlocksMoonlight : !seg.BlocksLantern)
                    continue;
                if (!seg.A.IsFinite || !seg.B.IsFinite)
                    continue;

                double ex = seg.B.x - seg.A.x;
                double ey = seg.B.y - seg.A.y;
                double lenSq = ex * ex + ey * ey;
                if (lenSq <= MinSegmentLengthSq || !double.IsFinite(lenSq))
                    continue;

                if (PointToSegmentDistanceSq(lightPos, seg.A, seg.B, lenSq) > radiusSq + 1e-6)
                    continue;

                activeOccluders.Add(new PreparedSegment(seg.A, seg.B));

                TryAddEndpointAngles(lightPos, seg.A, radius, candidateAngles, ref seq);
                TryAddEndpointAngles(lightPos, seg.B, radius, candidateAngles, ref seq);
            }
        }

        // Add uniform circle angles so unobstructed falloff stays smooth across 360 degrees.
        for (int k = 0; k < ringCount; k++)
        {
            double angle = TwoPi * k / ringCount;
            candidateAngles.Add(new AngleSample(NormalizeAngle(angle), seq++));
        }

        candidateAngles.Sort(static (a, b) =>
        {
            int cmp = a.Angle.CompareTo(b.Angle);
            return cmp != 0 ? cmp : a.Seq.CompareTo(b.Seq);
        });

        // Deduplicate near-identical angles while preserving +/- 1e-5 corner pairs.
        var uniqueAngles = new List<double>(candidateAngles.Count);
        for (int i = 0; i < candidateAngles.Count; i++)
        {
            double angle = candidateAngles[i].Angle;
            if (uniqueAngles.Count == 0 || angle - uniqueAngles[^1] > AngleDedupTolerance)
                uniqueAngles.Add(angle);
        }
        if (uniqueAngles.Count > 1 && (uniqueAngles[0] + TwoPi) - uniqueAngles[^1] <= AngleDedupTolerance)
            uniqueAngles.RemoveAt(uniqueAngles.Count - 1);

        if (uniqueAngles.Count < 3)
            return SoftVisibility2dResult.Empty(lightPos, radius, safeSourceRadius);

        // Cast deterministic visibility rays for every sorted angle.
        var hits = new RayHit[uniqueAngles.Count];
        var poly = new List<Vector2d>(uniqueAngles.Count);
        for (int i = 0; i < uniqueAngles.Count; i++)
        {
            double angle = uniqueAngles[i];
            Vector2d dir = new(Math.Cos(angle), Math.Sin(angle));
            double bestT = CastRayAgainstSegments(lightPos, dir, LightOriginMinT, radius, activeOccluders, out int hitSeg);
            Vector2d hitPt = new(lightPos.x + dir.x * bestT, lightPos.y + dir.y * bestT);
            hits[i] = new RayHit(angle, dir, hitPt, bestT, hitSeg);
            poly.Add(hitPt);
        }

        double jumpThreshold = Math.Max(0.02, 0.015 * radius);
        var coreSectors = new List<SoftVisibilitySector>(hits.Length);
        var penumbraWedges = new List<SoftVisibilitySector>(8);
        var shadowBoundaries = new List<ShadowBoundaryRay2d>(8);

        for (int i = 0; i < hits.Length; i++)
        {
            RayHit r0 = hits[i];
            RayHit r1 = hits[(i + 1) % hits.Length];

            double dAngle = r1.Angle - r0.Angle;
            if (dAngle < 0.0)
                dAngle += TwoPi;

            double distJump = Math.Abs(r1.Distance - r0.Distance);
            bool isDiscontinuity =
                dAngle <= DiscontinuityMaxAngleGap &&
                r0.SegmentIndex != r1.SegmentIndex &&
                distJump > jumpThreshold;

            if (isDiscontinuity)
            {
                bool r0IsCorner = r0.Distance < r1.Distance;
                RayHit cornerHit = r0IsCorner ? r0 : r1;
                RayHit wallHit = r0IsCorner ? r1 : r0;

                if (cornerHit.Distance > 1e-5 && cornerHit.Distance < radius - 1e-6)
                {
                    shadowBoundaries.Add(new ShadowBoundaryRay2d(
                        cornerHit.HitPoint,
                        wallHit.HitPoint,
                        cornerHit.Direction,
                        cornerHit.Distance,
                        wallHit.Distance));

                    if (safeSourceRadius > 0.0)
                    {
                        double shadowSign = r0IsCorner ? -1.0 : 1.0;
                        double angularWidth = Math.Clamp(
                            Math.Atan2(safeSourceRadius, Math.Max(cornerHit.Distance, 0.05)),
                            0.0,
                            MaxPenumbraHalfAngleRad);

                        if (angularWidth > 1e-5)
                        {
                            double cosA = Math.Cos(shadowSign * angularWidth);
                            double sinA = Math.Sin(shadowSign * angularWidth);
                            Vector2d dirShadow = new(
                                cornerHit.Direction.x * cosA - cornerHit.Direction.y * sinA,
                                cornerHit.Direction.x * sinA + cornerHit.Direction.y * cosA);

                            Vector2d relCorner = cornerHit.HitPoint - lightPos;
                            double circleMaxLen = CircleForwardDistance(relCorner, dirShadow, radius);
                            double litEdgeLen = Math.Max(0.0, wallHit.Distance - cornerHit.Distance);
                            double maxShadowLen = Math.Min(litEdgeLen, circleMaxLen);

                            if (maxShadowLen > 1e-4)
                            {
                                double shadowLen = CastRayAgainstSegments(
                                    cornerHit.HitPoint,
                                    dirShadow,
                                    SelfHitMinT,
                                    maxShadowLen,
                                    activeOccluders,
                                    out _);

                                if (shadowLen > 1e-4)
                                {
                                    Vector2d shadowEnd = new(
                                        cornerHit.HitPoint.x + dirShadow.x * shadowLen,
                                        cornerHit.HitPoint.y + dirShadow.y * shadowLen);

                                    penumbraWedges.Add(new SoftVisibilitySector(
                                        cornerHit.HitPoint,
                                        wallHit.HitPoint,
                                        shadowEnd,
                                        1.0,
                                        0.0));
                                }
                            }
                        }
                    }
                }
                continue;
            }

            if (dAngle <= 1e-9 || r0.HitPoint.DistanceSquared(r1.HitPoint) <= 1e-12)
                continue;

            coreSectors.Add(new SoftVisibilitySector(
                lightPos,
                r0.HitPoint,
                r1.HitPoint,
                RadialAttenuation(r0.Distance, radius),
                RadialAttenuation(r1.Distance, radius)));
        }

        return new SoftVisibility2dResult(
            lightPos,
            radius,
            safeSourceRadius,
            coreSectors,
            penumbraWedges,
            shadowBoundaries,
            poly);
    }

    /// <summary>
    /// Computes 2D soft visibility and extrudes it into a multi-plane 3D volumetric lantern frustum
    /// spanning <paramref name="zBack"/> to <paramref name="zFront"/> with shadow-boundary ray ribbons.
    /// Encodes <c>UV = (u_radial, v_depth)</c> and <c>COLOR = (r, g, b, alpha)</c>.
    /// </summary>
    public static NextGenMeshBuffer BuildLanternVolumetricFrustum(
        Vector2d lightPos,
        double radius,
        double lightSourceRadius,
        IReadOnlyList<OccluderSegment2d>? occluders,
        double zBack = -5.5,
        double zFront = 0.5,
        double zLight = -0.35,
        int midSlices = 3,
        Vector3f? tint = null,
        int radialSegments = DefaultRadialSegments)
    {
        var mesh = new NextGenMeshBuffer();
        SoftVisibility2dResult visibility = ComputeSoftVisibility2d(
            lightPos,
            radius,
            lightSourceRadius,
            occluders,
            radialSegments,
            forMoonlight: false);

        AppendLanternVolumetricFrustum(mesh, visibility, zBack, zFront, zLight, midSlices, tint);
        return mesh;
    }

    /// <summary>
    /// Appends a multi-plane 3D volumetric lantern frustum generated from an already computed
    /// <see cref="SoftVisibility2dResult"/> into <paramref name="mesh"/>.
    /// </summary>
    public static void AppendLanternVolumetricFrustum(
        NextGenMeshBuffer mesh,
        SoftVisibility2dResult visibility,
        double zBack = -5.5,
        double zFront = 0.5,
        double zLight = -0.35,
        int midSlices = 3,
        Vector3f? tint = null)
    {
        if (mesh == null || visibility == null)
            return;
        if (visibility.CoreSectors.Count == 0 || visibility.Radius <= 1e-9 || !double.IsFinite(visibility.Radius))
            return;
        if (!double.IsFinite(zBack) || !double.IsFinite(zFront) || !double.IsFinite(zLight))
            return;

        Vector3f rgb = SanitizeRgb(tint ?? DefaultLanternTint);
        double zSpan = zFront - zBack;
        bool hasDepthSpan = Math.Abs(zSpan) >= 1e-6;
        double safeZSpan = hasDepthSpan ? zSpan : 1.0;

        // 1. Back-wall projection sheet at zBack (strong crisp + soft shadows on stone wall).
        EmitVisibilitySlice(mesh, visibility, zBack, 0.0, 1.0f, rgb);

        if (!hasDepthSpan)
            return;

        // 2. Mid-air translucent volumetric light curtains between zBack and zFront.
        int clampedMid = Math.Clamp(midSlices, 0, 16);
        double absSpan = Math.Abs(zSpan);
        for (int s = 1; s <= clampedMid; s++)
        {
            double t = (double)s / (clampedMid + 1);
            double z = zBack + t * zSpan;
            double zAtten = Math.Clamp(1.0 - 0.55 * Math.Abs(z - zLight) / absSpan, 0.25, 1.0);
            float sliceScale = (float)((0.34 / Math.Max(1, clampedMid)) * zAtten);
            EmitVisibilitySlice(mesh, visibility, z, t, sliceScale, rgb);
        }

        // Subtle foreground haze sheet at zFront so the volumetric frustum spans [zBack, zFront].
        EmitVisibilitySlice(mesh, visibility, zFront, 1.0, 0.08f, rgb);

        // 3. Tilted ray-ribbon sheets along occluder shadow boundaries extruded from zLight to zBack.
        double vLight = Math.Clamp((zLight - zBack) / safeZSpan, 0.0, 1.0);
        double ribbonDepthDz = zBack - zLight;
        if (Math.Abs(ribbonDepthDz) < 1e-6)
            return;

        const float ribbonAlphaScale = 0.42f;
        const float ribbonBackWallFade = 0.80f;

        for (int i = 0; i < visibility.ShadowBoundaries.Count; i++)
        {
            ShadowBoundaryRay2d b = visibility.ShadowBoundaries[i];
            Vector3d v0 = new(b.Corner.x, b.Corner.y, zLight);
            Vector3d v1 = new(b.WallHit.x, b.WallHit.y, zLight);
            Vector3d v2 = new(b.WallHit.x, b.WallHit.y, zBack);
            Vector3d v3 = new(b.Corner.x, b.Corner.y, zBack);

            Vector3d e1 = v1 - v0;
            Vector3d e2 = v3 - v0;
            Vector3d normal = e1.Cross(e2);
            double nLen = normal.Length;
            if (nLen <= 1e-12 || !double.IsFinite(nLen))
                continue;
            normal = normal * (1.0 / nLen);

            double uCorner = Math.Clamp(b.CornerDistance / visibility.Radius, 0.0, 1.0);
            double uHit = Math.Clamp(b.HitDistance / visibility.Radius, 0.0, 1.0);
            float aCorner = Sanitize01(ribbonAlphaScale * (float)RadialAttenuation(b.CornerDistance, visibility.Radius));
            float aHit = Sanitize01(ribbonAlphaScale * (float)RadialAttenuation(b.HitDistance, visibility.Radius));

            int i0 = mesh.AddVertex(v0, normal, new Vector2d(uCorner, vLight), new Vector4f(rgb.x, rgb.y, rgb.z, aCorner));
            int i1 = mesh.AddVertex(v1, normal, new Vector2d(uHit, vLight), new Vector4f(rgb.x, rgb.y, rgb.z, aHit));
            int i2 = mesh.AddVertex(v2, normal, new Vector2d(uHit, 0.0), new Vector4f(rgb.x, rgb.y, rgb.z, aHit * ribbonBackWallFade));
            int i3 = mesh.AddVertex(v3, normal, new Vector2d(uCorner, 0.0), new Vector4f(rgb.x, rgb.y, rgb.z, aCorner * ribbonBackWallFade));
            mesh.AddQuad(i0, i1, i2, i3);
        }
    }

    /// <summary>
    /// Builds clipped directional stained-glass / shattered-moonlight 3D frustum shafts passing through
    /// <paramref name="apertures"/> along <paramref name="lightDir"/>, occluded against segments with
    /// <see cref="OccluderSegment2d.BlocksMoonlight"/> enabled.
    /// </summary>
    public static NextGenMeshBuffer BuildApertureLightShafts(
        IReadOnlyList<ApertureWindow>? apertures,
        Vector2d lightDir,
        IReadOnlyList<OccluderSegment2d>? occluders,
        double zWindow = -4.8,
        double zFloor = 0.4,
        double shaftLength = 8.5,
        double? floorY = null)
    {
        var mesh = new NextGenMeshBuffer();
        AppendApertureLightShafts(mesh, apertures, lightDir, occluders, zWindow, zFloor, shaftLength, floorY);
        return mesh;
    }

    /// <summary>
    /// Appends clipped directional stained-glass / shattered-moonlight 3D frustum shafts into <paramref name="mesh"/>.
    /// </summary>
    public static void AppendApertureLightShafts(
        NextGenMeshBuffer mesh,
        IReadOnlyList<ApertureWindow>? apertures,
        Vector2d lightDir,
        IReadOnlyList<OccluderSegment2d>? occluders,
        double zWindow = -4.8,
        double zFloor = 0.4,
        double shaftLength = 8.5,
        double? floorY = null)
    {
        if (mesh == null || apertures == null || apertures.Count == 0)
            return;
        if (!lightDir.IsFinite || !double.IsFinite(zWindow) || !double.IsFinite(zFloor) ||
            !double.IsFinite(shaftLength) || shaftLength <= 1e-6)
            return;
        if (floorY.HasValue && !double.IsFinite(floorY.Value))
            return;

        double dirLen = lightDir.Length;
        if (dirLen <= 1e-12 || !double.IsFinite(dirLen))
            return;

        Vector2d dir = new(lightDir.x / dirLen, lightDir.y / dirLen);
        Vector2d perp = new(-dir.y, dir.x);
        double zSpan = zFloor - zWindow;

        // Pre-transform moonlight occluders into light-aligned (s, u) coordinates once.
        var moonOccluders = new List<LightSpaceSegment>();
        if (occluders != null)
        {
            for (int i = 0; i < occluders.Count; i++)
            {
                OccluderSegment2d seg = occluders[i];
                if (!seg.BlocksMoonlight || !seg.A.IsFinite || !seg.B.IsFinite)
                    continue;
                if ((seg.B - seg.A).LengthSquared <= MinSegmentLengthSq)
                    continue;

                double s0 = seg.A.Dot(perp);
                double u0 = seg.A.Dot(dir);
                double s1 = seg.B.Dot(perp);
                double u1 = seg.B.Dot(dir);
                if (Math.Abs(s1 - s0) <= 1e-12)
                    continue;

                moonOccluders.Add(s0 <= s1
                    ? new LightSpaceSegment(s0, u0, s1, u1)
                    : new LightSpaceSegment(s1, u1, s0, u0));
            }
        }

        // Precompute pairwise occluder crossing s-coordinates for exact strip ordering.
        var occluderCrossingS = new List<double>();
        if (moonOccluders.Count <= 128)
        {
            for (int i = 0; i < moonOccluders.Count; i++)
            {
                LightSpaceSegment a = moonOccluders[i];
                double aDs = a.S1 - a.S0;
                double aSlope = (a.U1 - a.U0) / aDs;
                for (int j = i + 1; j < moonOccluders.Count; j++)
                {
                    LightSpaceSegment b = moonOccluders[j];
                    if (a.S1 <= b.S0 || b.S1 <= a.S0)
                        continue;

                    double bDs = b.S1 - b.S0;
                    double bSlope = (b.U1 - b.U0) / bDs;
                    double slopeDiff = aSlope - bSlope;
                    if (Math.Abs(slopeDiff) <= 1e-12)
                        continue;

                    double sCross = (b.U0 - bSlope * b.S0 - (a.U0 - aSlope * a.S0)) / slopeDiff;
                    if (sCross > Math.Max(a.S0, b.S0) + 1e-9 && sCross < Math.Min(a.S1, b.S1) - 1e-9)
                        occluderCrossingS.Add(sCross);
                }
            }
        }

        bool clipFloor = floorY.HasValue && dir.y < -1e-6;
        double floorVal = floorY ?? 0.0;

        for (int wi = 0; wi < apertures.Count; wi++)
        {
            ApertureWindow window = apertures[wi];
            if (!double.IsFinite(window.X0) || !double.IsFinite(window.X1) ||
                !double.IsFinite(window.Y0) || !double.IsFinite(window.Y1))
                continue;

            double x0 = Math.Min(window.X0, window.X1);
            double x1 = Math.Max(window.X0, window.X1);
            double y0 = Math.Min(window.Y0, window.Y1);
            double y1 = Math.Max(window.Y0, window.Y1);
            if (x1 - x0 <= 1e-6 || y1 - y0 <= 1e-6)
                continue;

            Vector3f baseTint = SanitizeRgb(window.Tint);
            Vector3f beamTint = window.Shattered
                ? new Vector3f(
                    Sanitize01(baseTint.x * 0.35f + MoonlightTargetTint.x * 0.65f),
                    Sanitize01(baseTint.y * 0.35f + MoonlightTargetTint.y * 0.65f),
                    Sanitize01(baseTint.z * 0.35f + MoonlightTargetTint.z * 0.65f))
                : baseTint;

            float glassBaseAlpha = window.Shattered ? 0.95f : 0.62f;
            float shaftBaseAlpha = window.Shattered ? 0.85f : 0.48f;

            var subPanes = BuildApertureSubPanes(window, x0, x1, y0, y1, dir, perp, out double sMin, out double sMax);
            if (subPanes.Count == 0 || sMax - sMin <= 1e-6)
                continue;

            double sSpan = sMax - sMin;

            // Gather critical s coordinates from sub-pane vertices, overlapping occluders, and crossings.
            var criticalS = new List<double>(subPanes.Count * 8 + moonOccluders.Count * 2 + 4);
            for (int p = 0; p < subPanes.Count; p++)
            {
                List<LightSpaceSegment> edges = subPanes[p].Edges;
                for (int e = 0; e < edges.Count; e++)
                {
                    criticalS.Add(edges[e].S0);
                    criticalS.Add(edges[e].S1);
                }
            }

            var windowOccluders = new List<LightSpaceSegment>();
            for (int oi = 0; oi < moonOccluders.Count; oi++)
            {
                LightSpaceSegment occ = moonOccluders[oi];
                if (occ.S1 <= sMin + 1e-9 || occ.S0 >= sMax - 1e-9)
                    continue;
                windowOccluders.Add(occ);
                if (occ.S0 > sMin && occ.S0 < sMax) criticalS.Add(occ.S0);
                if (occ.S1 > sMin && occ.S1 < sMax) criticalS.Add(occ.S1);
            }

            for (int ci = 0; ci < occluderCrossingS.Count; ci++)
            {
                double sc = occluderCrossingS[ci];
                if (sc > sMin + 1e-9 && sc < sMax - 1e-9)
                    criticalS.Add(sc);
            }

            // Include intersections where active occluders meet floorY inside [sMin, sMax].
            if (clipFloor)
            {
                for (int oi = 0; oi < windowOccluders.Count; oi++)
                {
                    LightSpaceSegment occ = windowOccluders[oi];
                    double occDs = occ.S1 - occ.S0;
                    double occSlope = (occ.U1 - occ.U0) / occDs;
                    double floorSlope = -perp.y / dir.y;
                    double slopeDiff = occSlope - floorSlope;
                    if (Math.Abs(slopeDiff) <= 1e-12)
                        continue;

                    double floorIntercept = floorVal / dir.y;
                    double occIntercept = occ.U0 - occSlope * occ.S0;
                    double sCross = (floorIntercept - occIntercept) / slopeDiff;
                    if (sCross > Math.Max(occ.S0, sMin) + 1e-9 && sCross < Math.Min(occ.S1, sMax) - 1e-9)
                        criticalS.Add(sCross);
                }
            }

            criticalS.Sort();
            var uniqueS = new List<double>(criticalS.Count);
            for (int i = 0; i < criticalS.Count; i++)
            {
                double sv = criticalS[i];
                if (sv < sMin - 1e-9 || sv > sMax + 1e-9)
                    continue;
                if (uniqueS.Count == 0 || sv - uniqueS[^1] > 1e-7)
                    uniqueS.Add(Math.Clamp(sv, sMin, sMax));
            }

            var crossings = new List<UCrossing>(8);
            var sweptSpans = new List<StripEdgeSpan>(8);
            var mergedSpans = new List<StripEdgeSpan>(8);

            for (int si = 0; si < uniqueS.Count - 1; si++)
            {
                double sa = uniqueS[si];
                double sb = uniqueS[si + 1];
                if (sb - sa <= 1e-7)
                    continue;

                double sMid = 0.5 * (sa + sb);
                double uNormA = Math.Clamp((sa - sMin) / sSpan, 0.0, 1.0);
                double uNormB = Math.Clamp((sb - sMin) / sSpan, 0.0, 1.0);
                sweptSpans.Clear();

                // Intersect every sub-pane polygon with s = sMid using even-odd parity.
                for (int pi = 0; pi < subPanes.Count; pi++)
                {
                    PreparedSubPane pane = subPanes[pi];
                    crossings.Clear();
                    List<LightSpaceSegment> edges = pane.Edges;
                    for (int ei = 0; ei < edges.Count; ei++)
                    {
                        LightSpaceSegment edge = edges[ei];
                        if (edge.S0 < sMid && edge.S1 > sMid)
                            crossings.Add(new UCrossing(edge.EvaluateU(sMid), edge));
                    }

                    if (crossings.Count < 2)
                        continue;

                    crossings.Sort(static (a, b) => a.UMid.CompareTo(b.UMid));
                    int pairCount = crossings.Count / 2;
                    for (int pair = 0; pair < pairCount; pair++)
                    {
                        LightSpaceSegment enterEdge = crossings[pair * 2].Edge;
                        LightSpaceSegment exitEdge = crossings[pair * 2 + 1].Edge;

                        double u0A = enterEdge.EvaluateU(sa);
                        double u0B = enterEdge.EvaluateU(sb);
                        double u1A = Math.Max(u0A, exitEdge.EvaluateU(sa));
                        double u1B = Math.Max(u0B, exitEdge.EvaluateU(sb));
                        double u0Mid = 0.5 * (u0A + u0B);
                        double u1Mid = 0.5 * (u1A + u1B);

                        if (u1Mid - u0Mid <= 1e-7)
                            continue;

                        // Emit exact window-plane stained-glass or jagged-hole opening trapezoid at zWindow.
                        EmitWindowPaneQuad(
                            mesh, dir, perp,
                            sa, sb, u0A, u1A, u1B, u0B,
                            zWindow, uNormA, uNormB,
                            beamTint, pane.ColorScale, glassBaseAlpha);

                        // Compute clipped swept end along +lightDir against moonlight occluders & optional floorY.
                        double uEndA = u1A + shaftLength;
                        double uEndB = u1B + shaftLength;
                        double uEndMid = u1Mid + shaftLength;

                        int bestOccIndex = -1;
                        double bestOccUMid = uEndMid;
                        for (int oi = 0; oi < windowOccluders.Count; oi++)
                        {
                            LightSpaceSegment occ = windowOccluders[oi];
                            if (occ.S0 >= sMid || occ.S1 <= sMid)
                                continue;
                            double occUMid = occ.EvaluateU(sMid);
                            if (occUMid > u0Mid + 1e-4 && occUMid < bestOccUMid)
                            {
                                bestOccUMid = occUMid;
                                bestOccIndex = oi;
                            }
                        }

                        if (bestOccIndex >= 0)
                        {
                            LightSpaceSegment hitOcc = windowOccluders[bestOccIndex];
                            double hitA = hitOcc.EvaluateU(sa);
                            double hitB = hitOcc.EvaluateU(sb);
                            if (hitA < uEndA) uEndA = Math.Max(u0A, hitA);
                            if (hitB < uEndB) uEndB = Math.Max(u0B, hitB);
                        }

                        if (clipFloor)
                        {
                            double floorA = (floorVal - sa * perp.y) / dir.y;
                            double floorB = (floorVal - sb * perp.y) / dir.y;
                            if (floorA < uEndA) uEndA = Math.Max(u0A, floorA);
                            if (floorB < uEndB) uEndB = Math.Max(u0B, floorB);
                        }

                        sweptSpans.Add(new StripEdgeSpan(u0A, u0B, uEndA, uEndB, pane.ColorScale));
                    }
                }

                if (sweptSpans.Count == 0)
                    continue;

                // Merge overlapping swept intervals per strip so intact lancet sub-beams never double-count area.
                sweptSpans.Sort(static (a, b) => a.UStartMid.CompareTo(b.UStartMid));
                mergedSpans.Clear();
                StripEdgeSpan current = sweptSpans[0];
                for (int k = 1; k < sweptSpans.Count; k++)
                {
                    StripEdgeSpan next = sweptSpans[k];
                    if (next.UStartMid <= current.UEndMid + 1e-7)
                    {
                        bool extend = next.UEndMid > current.UEndMid;
                        current = new StripEdgeSpan(
                            current.UStartA,
                            current.UStartB,
                            extend ? next.UEndA : current.UEndA,
                            extend ? next.UEndB : current.UEndB,
                            Math.Max(current.ColorScale, next.ColorScale));
                    }
                    else
                    {
                        mergedSpans.Add(current);
                        current = next;
                    }
                }
                mergedSpans.Add(current);

                for (int k = 0; k < mergedSpans.Count; k++)
                {
                    StripEdgeSpan span = mergedSpans[k];
                    if ((span.UEndA - span.UStartA) + (span.UEndB - span.UStartB) <= 1e-6)
                        continue;

                    double tauA = Math.Clamp((span.UEndA - span.UStartA) / shaftLength, 0.0, 1.0);
                    double tauB = Math.Clamp((span.UEndB - span.UStartB) / shaftLength, 0.0, 1.0);

                    Vector3d vStartA = ToWorld3d(dir, perp, span.UStartA, sa, zWindow);
                    Vector3d vEndA = ToWorld3d(dir, perp, span.UEndA, sa, zWindow + tauA * zSpan);
                    Vector3d vEndB = ToWorld3d(dir, perp, span.UEndB, sb, zWindow + tauB * zSpan);
                    Vector3d vStartB = ToWorld3d(dir, perp, span.UStartB, sb, zWindow);

                    Vector3d normal = (vEndA - vStartA).Cross(vStartB - vStartA);
                    double nLen = normal.Length;
                    if (nLen <= 1e-12 || !double.IsFinite(nLen))
                    {
                        normal = (vEndB - vStartA).Cross(vStartB - vStartA);
                        nLen = normal.Length;
                    }
                    if (nLen <= 1e-12 || !double.IsFinite(nLen))
                        normal = Vector3d.AxisZ;
                    else
                        normal = normal * (1.0 / nLen);

                    float r = Sanitize01(beamTint.x * span.ColorScale);
                    float g = Sanitize01(beamTint.y * span.ColorScale);
                    float b = Sanitize01(beamTint.z * span.ColorScale);
                    float aStart = Sanitize01(shaftBaseAlpha);
                    float aEndA = Sanitize01(shaftBaseAlpha * (float)(1.0 - 0.65 * tauA));
                    float aEndB = Sanitize01(shaftBaseAlpha * (float)(1.0 - 0.65 * tauB));

                    int i0 = mesh.AddVertex(vStartA, normal, new Vector2d(uNormA, 0.0), new Vector4f(r, g, b, aStart));
                    int i1 = mesh.AddVertex(vEndA, normal, new Vector2d(uNormA, tauA), new Vector4f(r, g, b, aEndA));
                    int i2 = mesh.AddVertex(vEndB, normal, new Vector2d(uNormB, tauB), new Vector4f(r, g, b, aEndB));
                    int i3 = mesh.AddVertex(vStartB, normal, new Vector2d(uNormB, 0.0), new Vector4f(r, g, b, aStart));
                    mesh.AddQuad(i0, i1, i2, i3);
                }
            }
        }
    }

    private static void EmitVisibilitySlice(
        NextGenMeshBuffer mesh,
        SoftVisibility2dResult visibility,
        double z,
        double vDepth,
        float alphaScale,
        Vector3f rgb)
    {
        Vector2d lightPos = visibility.LightPosition;
        double radius = visibility.Radius;
        Vector3d normal = Vector3d.AxisZ;

        // Core visibility fan sectors.
        for (int i = 0; i < visibility.CoreSectors.Count; i++)
        {
            SoftVisibilitySector sector = visibility.CoreSectors[i];
            double uLeft = Math.Clamp(sector.LeftRayEnd.Distance(lightPos) / radius, 0.0, 1.0);
            double uRight = Math.Clamp(sector.RightRayEnd.Distance(lightPos) / radius, 0.0, 1.0);

            float aCenter = Sanitize01(alphaScale);
            float aLeft = Sanitize01(alphaScale * (float)sector.LeftAlpha);
            float aRight = Sanitize01(alphaScale * (float)sector.RightAlpha);

            int idC = mesh.AddVertex(
                new Vector3d(sector.Center.x, sector.Center.y, z),
                normal,
                new Vector2d(0.0, vDepth),
                new Vector4f(rgb.x, rgb.y, rgb.z, aCenter));
            int idL = mesh.AddVertex(
                new Vector3d(sector.LeftRayEnd.x, sector.LeftRayEnd.y, z),
                normal,
                new Vector2d(uLeft, vDepth),
                new Vector4f(rgb.x, rgb.y, rgb.z, aLeft));
            int idR = mesh.AddVertex(
                new Vector3d(sector.RightRayEnd.x, sector.RightRayEnd.y, z),
                normal,
                new Vector2d(uRight, vDepth),
                new Vector4f(rgb.x, rgb.y, rgb.z, aRight));

            EmitOrientedTriangleXY(mesh, idC, idL, idR, sector.Center, sector.LeftRayEnd, sector.RightRayEnd);
        }

        // Smoothstep-subdivided soft area-light penumbra wedges fading 1 -> 0 across the edge.
        for (int i = 0; i < visibility.PenumbraWedges.Count; i++)
        {
            SoftVisibilitySector wedge = visibility.PenumbraWedges[i];
            double cornerDist = wedge.Center.Distance(lightPos);
            double uCenter = Math.Clamp(cornerDist / radius, 0.0, 1.0);
            float aCenter = Sanitize01(alphaScale * (float)RadialAttenuation(cornerDist, radius));

            for (int sub = 0; sub < PenumbraMeshSubdivisions; sub++)
            {
                double t0 = (double)sub / PenumbraMeshSubdivisions;
                double t1 = (double)(sub + 1) / PenumbraMeshSubdivisions;

                Vector2d p0 = Vector2d.Lerp(wedge.LeftRayEnd, wedge.RightRayEnd, t0);
                Vector2d p1 = Vector2d.Lerp(wedge.LeftRayEnd, wedge.RightRayEnd, t1);

                double d0 = p0.Distance(lightPos);
                double d1 = p1.Distance(lightPos);
                double u0 = Math.Clamp(d0 / radius, 0.0, 1.0);
                double u1 = Math.Clamp(d1 / radius, 0.0, 1.0);

                double f0 = Lerp(wedge.LeftAlpha, wedge.RightAlpha, Smoothstep(t0));
                double f1 = Lerp(wedge.LeftAlpha, wedge.RightAlpha, Smoothstep(t1));

                float a0 = Sanitize01(alphaScale * (float)(f0 * RadialAttenuation(d0, radius)));
                float a1 = Sanitize01(alphaScale * (float)(f1 * RadialAttenuation(d1, radius)));

                int idC = mesh.AddVertex(
                    new Vector3d(wedge.Center.x, wedge.Center.y, z),
                    normal,
                    new Vector2d(uCenter, vDepth),
                    new Vector4f(rgb.x, rgb.y, rgb.z, aCenter));
                int id0 = mesh.AddVertex(
                    new Vector3d(p0.x, p0.y, z),
                    normal,
                    new Vector2d(u0, vDepth),
                    new Vector4f(rgb.x, rgb.y, rgb.z, a0));
                int id1 = mesh.AddVertex(
                    new Vector3d(p1.x, p1.y, z),
                    normal,
                    new Vector2d(u1, vDepth),
                    new Vector4f(rgb.x, rgb.y, rgb.z, a1));

                EmitOrientedTriangleXY(mesh, idC, id0, id1, wedge.Center, p0, p1);
            }
        }
    }

    private static void EmitOrientedTriangleXY(
        NextGenMeshBuffer mesh,
        int idA,
        int idB,
        int idC,
        Vector2d a,
        Vector2d b,
        Vector2d c)
    {
        double cross = (b - a).Cross(c - a);
        if (Math.Abs(cross) <= 1e-14)
            return;

        if (cross > 0.0)
            mesh.AddTriangle(idA, idB, idC);
        else
            mesh.AddTriangle(idA, idC, idB);
    }

    private static void EmitWindowPaneQuad(
        NextGenMeshBuffer mesh,
        Vector2d dir,
        Vector2d perp,
        double sa,
        double sb,
        double u0A,
        double u1A,
        double u1B,
        double u0B,
        double zWindow,
        double uNormA,
        double uNormB,
        Vector3f tint,
        float colorScale,
        float alpha)
    {
        Vector3d v0 = ToWorld3d(dir, perp, u0A, sa, zWindow);
        Vector3d v1 = ToWorld3d(dir, perp, u1A, sa, zWindow);
        Vector3d v2 = ToWorld3d(dir, perp, u1B, sb, zWindow);
        Vector3d v3 = ToWorld3d(dir, perp, u0B, sb, zWindow);

        Vector4f col = new(
            Sanitize01(tint.x * colorScale),
            Sanitize01(tint.y * colorScale),
            Sanitize01(tint.z * colorScale),
            Sanitize01(alpha));

        int i0 = mesh.AddVertex(v0, Vector3d.AxisZ, new Vector2d(uNormA, 0.0), col);
        int i1 = mesh.AddVertex(v1, Vector3d.AxisZ, new Vector2d(uNormA, 0.0), col);
        int i2 = mesh.AddVertex(v2, Vector3d.AxisZ, new Vector2d(uNormB, 0.0), col);
        int i3 = mesh.AddVertex(v3, Vector3d.AxisZ, new Vector2d(uNormB, 0.0), col);
        mesh.AddQuad(i0, i1, i2, i3);
    }

    private static List<PreparedSubPane> BuildApertureSubPanes(
        ApertureWindow window,
        double x0,
        double x1,
        double y0,
        double y1,
        Vector2d dir,
        Vector2d perp,
        out double sMin,
        out double sMax)
    {
        var panes = new List<PreparedSubPane>(6);
        sMin = double.PositiveInfinity;
        sMax = double.NegativeInfinity;

        if (window.Shattered)
        {
            List<Vector2d> poly;
            if (window.JaggedHolePoly != null)
            {
                if (!TrySanitizePolygon(window.JaggedHolePoly, out poly))
                    return panes;

                poly = ClipPolygonToRect(poly, x0, x1, y0, y1);
                if (poly.Count < 3 || Math.Abs(SignedArea(poly)) <= 1e-8)
                    return panes;
            }
            else
            {
                poly = new List<Vector2d>(4)
                {
                    new(x0, y0),
                    new(x1, y0),
                    new(x1, y1),
                    new(x0, y1)
                };
            }

            AddPreparedSubPane(panes, poly, 1.0f, dir, perp, ref sMin, ref sMax);
            return panes;
        }

        // Intact Gothic stained-glass window split into narrow lancet/transom sub-panes.
        double width = x1 - x0;
        double height = y1 - y0;
        for (int ci = 0; ci < IntactColumnFractions.Length; ci++)
        {
            double px0 = x0 + width * IntactColumnFractions[ci].Min;
            double px1 = x0 + width * IntactColumnFractions[ci].Max;
            float colScale = ci == 1 ? 1.0f : 0.88f;

            for (int ri = 0; ri < IntactRowFractions.Length; ri++)
            {
                double py0 = y0 + height * IntactRowFractions[ri].Min;
                double py1 = y0 + height * IntactRowFractions[ri].Max;
                var rect = new List<Vector2d>(4)
                {
                    new(px0, py0),
                    new(px1, py0),
                    new(px1, py1),
                    new(px0, py1)
                };
                AddPreparedSubPane(panes, rect, colScale, dir, perp, ref sMin, ref sMax);
            }
        }

        return panes;
    }

    private static void AddPreparedSubPane(
        List<PreparedSubPane> panes,
        List<Vector2d> poly,
        float colorScale,
        Vector2d dir,
        Vector2d perp,
        ref double sMin,
        ref double sMax)
    {
        var edges = new List<LightSpaceSegment>(poly.Count);
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2d a = poly[i];
            Vector2d b = poly[(i + 1) % poly.Count];
            double sa = a.Dot(perp);
            double ua = a.Dot(dir);
            double sb = b.Dot(perp);
            double ub = b.Dot(dir);

            if (sa < sMin) sMin = sa;
            if (sa > sMax) sMax = sa;
            if (sb < sMin) sMin = sb;
            if (sb > sMax) sMax = sb;

            if (Math.Abs(sb - sa) <= 1e-12)
                continue;

            edges.Add(sa <= sb
                ? new LightSpaceSegment(sa, ua, sb, ub)
                : new LightSpaceSegment(sb, ub, sa, ua));
        }

        if (edges.Count >= 2)
            panes.Add(new PreparedSubPane(edges, colorScale));
    }

    private static bool TrySanitizePolygon(IReadOnlyList<Vector2d> raw, out List<Vector2d> clean)
    {
        clean = new List<Vector2d>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
        {
            Vector2d p = raw[i];
            if (!p.IsFinite)
                return false;
            if (clean.Count == 0 || clean[^1].DistanceSquared(p) > 1e-16)
                clean.Add(p);
        }
        if (clean.Count > 1 && clean[0].DistanceSquared(clean[^1]) <= 1e-16)
            clean.RemoveAt(clean.Count - 1);
        return clean.Count >= 3;
    }

    private static List<Vector2d> ClipPolygonToRect(List<Vector2d> poly, double x0, double x1, double y0, double y1)
    {
        poly = ClipHalfPlane(poly, p => p.x >= x0, (a, b) => IntersectVertical(a, b, x0));
        if (poly.Count < 3) return poly;
        poly = ClipHalfPlane(poly, p => p.x <= x1, (a, b) => IntersectVertical(a, b, x1));
        if (poly.Count < 3) return poly;
        poly = ClipHalfPlane(poly, p => p.y >= y0, (a, b) => IntersectHorizontal(a, b, y0));
        if (poly.Count < 3) return poly;
        poly = ClipHalfPlane(poly, p => p.y <= y1, (a, b) => IntersectHorizontal(a, b, y1));
        return poly;
    }

    private static List<Vector2d> ClipHalfPlane(
        List<Vector2d> input,
        Func<Vector2d, bool> inside,
        Func<Vector2d, Vector2d, Vector2d> intersect)
    {
        var output = new List<Vector2d>(input.Count + 2);
        if (input.Count == 0)
            return output;

        Vector2d prev = input[^1];
        bool prevIn = inside(prev);

        for (int i = 0; i < input.Count; i++)
        {
            Vector2d curr = input[i];
            bool currIn = inside(curr);

            if (currIn)
            {
                if (!prevIn)
                    output.Add(intersect(prev, curr));
                output.Add(curr);
            }
            else if (prevIn)
            {
                output.Add(intersect(prev, curr));
            }

            prev = curr;
            prevIn = currIn;
        }

        return output;
    }

    private static Vector2d IntersectVertical(Vector2d a, Vector2d b, double x)
    {
        double dx = b.x - a.x;
        double t = Math.Abs(dx) <= 1e-12 ? 0.0 : Math.Clamp((x - a.x) / dx, 0.0, 1.0);
        return new Vector2d(x, a.y + t * (b.y - a.y));
    }

    private static Vector2d IntersectHorizontal(Vector2d a, Vector2d b, double y)
    {
        double dy = b.y - a.y;
        double t = Math.Abs(dy) <= 1e-12 ? 0.0 : Math.Clamp((y - a.y) / dy, 0.0, 1.0);
        return new Vector2d(a.x + t * (b.x - a.x), y);
    }

    private static double SignedArea(List<Vector2d> poly)
    {
        double sum = 0.0;
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2d a = poly[i];
            Vector2d b = poly[(i + 1) % poly.Count];
            sum += a.x * b.y - b.x * a.y;
        }
        return 0.5 * sum;
    }

    private static void TryAddEndpointAngles(
        Vector2d lightPos,
        Vector2d endpoint,
        double radius,
        List<AngleSample> angles,
        ref int seq)
    {
        double dx = endpoint.x - lightPos.x;
        double dy = endpoint.y - lightPos.y;
        double distSq = dx * dx + dy * dy;
        if (distSq <= 1e-12 || distSq > (radius + 1e-4) * (radius + 1e-4))
            return;

        double baseAngle = Math.Atan2(dy, dx);
        angles.Add(new AngleSample(NormalizeAngle(baseAngle - CornerRayAngleEpsilon), seq++));
        angles.Add(new AngleSample(NormalizeAngle(baseAngle + CornerRayAngleEpsilon), seq++));
    }

    private static double CastRayAgainstSegments(
        Vector2d origin,
        Vector2d dir,
        double tMin,
        double maxDist,
        List<PreparedSegment> segments,
        out int hitSegmentIndex)
    {
        double bestT = maxDist;
        hitSegmentIndex = -1;

        for (int i = 0; i < segments.Count; i++)
        {
            PreparedSegment seg = segments[i];
            double denom = dir.x * seg.Ey - dir.y * seg.Ex;
            if (Math.Abs(denom) <= 1e-12)
                continue;

            double aox = seg.Ax - origin.x;
            double aoy = seg.Ay - origin.y;
            double invDenom = 1.0 / denom;
            double t = (aox * seg.Ey - aoy * seg.Ex) * invDenom;
            if (t < tMin || t >= bestT)
                continue;

            double u = (aox * dir.y - aoy * dir.x) * invDenom;
            if (u >= -RayParamTolerance && u <= 1.0 + RayParamTolerance)
            {
                bestT = t;
                hitSegmentIndex = i;
            }
        }

        return bestT;
    }

    private static double PointToSegmentDistanceSq(Vector2d p, Vector2d a, Vector2d b, double lenSq)
    {
        double ex = b.x - a.x;
        double ey = b.y - a.y;
        double t = Math.Clamp(((p.x - a.x) * ex + (p.y - a.y) * ey) / lenSq, 0.0, 1.0);
        double cx = a.x + t * ex - p.x;
        double cy = a.y + t * ey - p.y;
        return cx * cx + cy * cy;
    }

    private static double CircleForwardDistance(Vector2d relOrigin, Vector2d unitDir, double radius)
    {
        double c = relOrigin.LengthSquared - radius * radius;
        if (c >= 0.0)
            return 0.0;
        double b = relOrigin.Dot(unitDir);
        double disc = b * b - c;
        if (disc <= 0.0)
            return 0.0;
        return Math.Max(0.0, -b + Math.Sqrt(disc));
    }

    private static double RadialAttenuation(double distance, double radius)
    {
        if (radius <= 1e-9 || !double.IsFinite(distance))
            return 0.0;
        double u = Math.Clamp(distance / radius, 0.0, 1.0);
        return 1.0 - u * u;
    }

    private static double Smoothstep(double t)
    {
        double c = Math.Clamp(t, 0.0, 1.0);
        return c * c * (3.0 - 2.0 * c);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double NormalizeAngle(double angle)
    {
        double a = angle % TwoPi;
        if (a < 0.0) a += TwoPi;
        if (a >= TwoPi) a -= TwoPi;
        return a;
    }

    private static Vector3d ToWorld3d(Vector2d dir, Vector2d perp, double u, double s, double z)
    {
        return new Vector3d(
            u * dir.x + s * perp.x,
            u * dir.y + s * perp.y,
            z);
    }

    private static Vector3f SanitizeRgb(Vector3f color)
    {
        return new Vector3f(Sanitize01(color.x), Sanitize01(color.y), Sanitize01(color.z));
    }

    private static float Sanitize01(float value)
    {
        return float.IsFinite(value) ? Math.Clamp(value, 0.0f, 1.0f) : 0.0f;
    }
}
