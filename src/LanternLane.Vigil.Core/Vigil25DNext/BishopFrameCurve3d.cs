using g3;

namespace LanternLane.Vigil.Core.Vigil25DNext;

/// <summary>
/// Orthonormal right-handed moving frame sampled along a 3D curve.
/// When moving along <c>+X</c> with world up <c>+Y</c>,
/// <see cref="Side"/> = <see cref="Tangent"/> × <see cref="Up"/> points along <c>+Z</c>
/// (toward the viewer/camera in right-handed 3D), while <c>-Side</c> points deeper into the background.
/// </summary>
/// <param name="ArcLength">Cumulative arc length along the curve in meters.</param>
/// <param name="Position">World-space centerline position.</param>
/// <param name="Tangent">Unit forward tangent vector along increasing arc length.</param>
/// <param name="Up">Unit vertical/normal vector orthogonal to <see cref="Tangent"/>.</param>
/// <param name="Side">Unit lateral vector equal to <see cref="Tangent"/> × <see cref="Up"/>.</param>
public readonly record struct CurveFrame3d(
    double ArcLength,
    Vector3d Position,
    Vector3d Tangent,
    Vector3d Up,
    Vector3d Side)
{
    /// <summary>
    /// Maps a local cross-section offset (<paramref name="y"/> along <see cref="Up"/>,
    /// <paramref name="zOffset"/> along <see cref="Side"/>) into world space.
    /// </summary>
    public Vector3d LocalToWorld(double y, double zOffset)
        => Position + Up * y + Side * zOffset;

    /// <summary>
    /// Rotates a local direction expressed in the (<see cref="Tangent"/>, <see cref="Up"/>, <see cref="Side"/>)
    /// basis into world space.
    /// </summary>
    public Vector3d RotateDirection(Vector3d localDirection)
        => Tangent * localDirection.x + Up * localDirection.y + Side * localDirection.z;
}

/// <summary>
/// Playable parallel depth lane defined by a constant lateral <paramref name="ZOffset"/>
/// along a <see cref="BishopFrameCurve3d"/>. Negative offsets lie deeper into the background (<c>-Side</c>).
/// </summary>
/// <param name="Index">Unique integer identifier for the lane.</param>
/// <param name="ZOffset">Lateral offset along the curve frame <see cref="CurveFrame3d.Side"/> axis.</param>
/// <param name="Name">Human-readable lane name.</param>
public readonly record struct DepthLane(int Index, double ZOffset, string Name);

/// <summary>
/// Connection portal between two parallel depth lanes at a given arc length and elevation.
/// </summary>
/// <param name="S">Arc length along the host curve where the portal sits.</param>
/// <param name="Y">Local elevation along <see cref="CurveFrame3d.Up"/>.</param>
/// <param name="FromLane">Source lane index.</param>
/// <param name="ToLane">Destination lane index.</param>
/// <param name="Label">Human-readable portal label.</param>
public readonly record struct DepthPortal(
    double S,
    double Y,
    int FromLane,
    int ToLane,
    string Label);

/// <summary>
/// Evaluated state along a smooth cubic cross-lane transition through a <see cref="DepthPortal"/>.
/// </summary>
/// <param name="Progress">Clamped normalized transition progress in <c>[0, 1]</c>.</param>
/// <param name="ArcLength">Evaluated arc length along the host curve.</param>
/// <param name="Y">Evaluated local elevation along <see cref="CurveFrame3d.Up"/>.</param>
/// <param name="ZOffset">Evaluated lateral offset along <see cref="CurveFrame3d.Side"/>.</param>
/// <param name="WorldPosition">Mapped 3D world-space position.</param>
public readonly record struct DepthTransitionSample(
    double Progress,
    double ArcLength,
    double Y,
    double ZOffset,
    Vector3d WorldPosition);

/// <summary>
/// Centripetal Catmull-Rom 3D spline (<c>alpha = 0.5</c>) with precomputed cumulative arc-length
/// table and twist-free moving frames. Supports both upright 2.5D architectural mode
/// (<see cref="LockWorldUp"/> = <see langword="true"/>) and true rotation-minimizing Bishop
/// parallel-transport frames (<see cref="LockWorldUp"/> = <see langword="false"/>) computed via
/// the double-reflection method (Wang et al., 2008).
/// </summary>
public sealed class BishopFrameCurve3d
{
    private const double DuplicatePointEpsilon = 1e-9;
    private const double KnotEpsilon = 1e-9;
    private const double LengthEpsilon = 1e-12;
    private const double ParallelSinEpsilon = 1e-5;

    private readonly Vector3d[] _controlPoints;
    private readonly double[] _arcLengths;
    private readonly CurveFrame3d[] _samples;

    /// <summary>Total arc length of the sampled spline in meters.</summary>
    public double TotalLength { get; }

    /// <summary>Number of precomputed frame samples along the curve.</summary>
    public int SampleCount => _samples.Length;

    /// <summary>Number of subdivisions generated per spline segment.</summary>
    public int SamplesPerSegment { get; }

    /// <summary>
    /// When <see langword="true"/>, keeps the frame horizontal/upright relative to the world up hint
    /// so vertical walls remain vertical while curving in XZ. When <see langword="false"/>, uses true
    /// rotation-minimizing parallel transport for banked or arbitrary 3D paths.
    /// </summary>
    public bool LockWorldUp { get; }

    /// <summary>Read-only copy of the original control points passed to the constructor.</summary>
    public IReadOnlyList<Vector3d> ControlPoints => _controlPoints;

    /// <summary>Read-only list of precomputed curve frame samples ordered by increasing arc length.</summary>
    public IReadOnlyList<CurveFrame3d> Samples => _samples;

    /// <summary>
    /// Builds a centripetal Catmull-Rom 3D spline with precomputed arc-length and Bishop frames.
    /// </summary>
    /// <param name="controlPoints">Ordered 3D control points (at least 2 required, all finite).</param>
    /// <param name="samplesPerSegment">Subdivisions per segment between consecutive control points (at least 1).</param>
    /// <param name="lockWorldUp">
    /// If <see langword="true"/>, keeps walls upright relative to <paramref name="initialUpHint"/>
    /// (falling back smoothly to parallel transport near vertical tangents). If <see langword="false"/>,
    /// computes true twist-free double-reflection Bishop frames.
    /// </param>
    /// <param name="initialUpHint">Optional reference up vector; defaults to <see cref="Vector3d.AxisY"/>.</param>
    public BishopFrameCurve3d(
        IReadOnlyList<Vector3d> controlPoints,
        int samplesPerSegment = 24,
        bool lockWorldUp = true,
        Vector3d? initialUpHint = null)
    {
        ArgumentNullException.ThrowIfNull(controlPoints);
        if (controlPoints.Count < 2)
            throw new ArgumentException("At least two control points are required.", nameof(controlPoints));
        if (samplesPerSegment < 1)
            throw new ArgumentOutOfRangeException(nameof(samplesPerSegment), "Samples per segment must be at least 1.");

        _controlPoints = new Vector3d[controlPoints.Count];
        for (int i = 0; i < controlPoints.Count; i++)
        {
            Vector3d pt = controlPoints[i];
            if (!pt.IsFinite)
                throw new ArgumentException($"Control point at index {i} contains non-finite coordinates.", nameof(controlPoints));
            _controlPoints[i] = pt;
        }

        SamplesPerSegment = samplesPerSegment;
        LockWorldUp = lockWorldUp;

        Vector3d upHint = NormalizeOrDefault(initialUpHint ?? Vector3d.AxisY, Vector3d.AxisY);

        List<Vector3d> deduped = DeduplicateConsecutive(_controlPoints);
        if (deduped.Count < 2)
        {
            Vector3d pos = deduped[0];
            Vector3d tangent = Vector3d.AxisX;
            Vector3d up = ProjectPerpendicularOrFallback(upHint, tangent, Vector3d.AxisY);
            Vector3d side = SafeNormalize(tangent.Cross(up), Vector3d.AxisZ);
            _arcLengths = new[] { 0.0 };
            _samples = new[] { new CurveFrame3d(0.0, pos, tangent, up, side) };
            TotalLength = 0.0;
            return;
        }

        int segmentCount = deduped.Count - 1;
        int totalSamples = segmentCount * samplesPerSegment + 1;
        Vector3d[] positions = new Vector3d[totalSamples];
        Vector3d[] tangents = new Vector3d[totalSamples];

        // Linear phantom endpoints preserve straight entry/exit lines cleanly on open curves.
        Vector3d phantomStart = deduped[0] + (deduped[0] - deduped[1]);
        Vector3d phantomEnd = deduped[^1] + (deduped[^1] - deduped[^2]);

        int writeIndex = 0;
        for (int seg = 0; seg < segmentCount; seg++)
        {
            Vector3d p0 = seg == 0 ? phantomStart : deduped[seg - 1];
            Vector3d p1 = deduped[seg];
            Vector3d p2 = deduped[seg + 1];
            Vector3d p3 = seg == segmentCount - 1 ? phantomEnd : deduped[seg + 2];

            int count = seg == segmentCount - 1 ? samplesPerSegment + 1 : samplesPerSegment;
            for (int step = 0; step < count; step++)
            {
                double u = (double)step / samplesPerSegment;
                EvaluateCentripetalCatmullRom(p0, p1, p2, p3, u, out Vector3d pos, out Vector3d deriv);

                Vector3d fallbackDir = p2 - p1;
                Vector3d prevTangent = writeIndex > 0 ? tangents[writeIndex - 1] : NormalizeOrDefault(fallbackDir, Vector3d.AxisX);
                Vector3d tangent = deriv.LengthSquared > 1e-24
                    ? deriv.Normalized
                    : NormalizeOrDefault(fallbackDir, prevTangent);

                positions[writeIndex] = pos;
                tangents[writeIndex] = tangent;
                writeIndex++;
            }
        }

        _arcLengths = new double[totalSamples];
        _arcLengths[0] = 0.0;
        double cumulative = 0.0;
        for (int i = 1; i < totalSamples; i++)
        {
            cumulative += positions[i].Distance(positions[i - 1]);
            _arcLengths[i] = cumulative;
        }
        TotalLength = cumulative;

        _samples = BuildFrames(positions, tangents, _arcLengths, upHint, lockWorldUp);
    }

    /// <summary>
    /// Samples an orthonormal frame at arc length <paramref name="s"/> using binary search,
    /// spherical direction interpolation, and Gram-Schmidt re-orthonormalization.
    /// Clamps to <c>[0, TotalLength]</c> unless <paramref name="allowExtrapolation"/> is <see langword="true"/>.
    /// </summary>
    public CurveFrame3d SampleAtArcLength(double s, bool allowExtrapolation = false)
    {
        if (double.IsNaN(s) || double.IsNegativeInfinity(s))
            s = 0.0;
        else if (double.IsPositiveInfinity(s))
            s = TotalLength;

        int lastIdx = _samples.Length - 1;
        if (lastIdx == 0 || TotalLength <= LengthEpsilon)
        {
            CurveFrame3d f0 = _samples[0];
            if (!allowExtrapolation || s == 0.0)
                return f0;
            return new CurveFrame3d(s, f0.Position + f0.Tangent * s, f0.Tangent, f0.Up, f0.Side);
        }

        if (s <= 0.0)
        {
            CurveFrame3d f0 = _samples[0];
            if (!allowExtrapolation || s == 0.0)
                return f0;
            return new CurveFrame3d(s, f0.Position + f0.Tangent * s, f0.Tangent, f0.Up, f0.Side);
        }

        if (s >= TotalLength)
        {
            CurveFrame3d fLast = _samples[lastIdx];
            if (!allowExtrapolation || s == TotalLength)
                return fLast;
            double over = s - TotalLength;
            return new CurveFrame3d(s, fLast.Position + fLast.Tangent * over, fLast.Tangent, fLast.Up, fLast.Side);
        }

        int idx = FindSegmentIndex(s);
        CurveFrame3d a = _samples[idx];
        CurveFrame3d b = _samples[idx + 1];
        double segLen = _arcLengths[idx + 1] - _arcLengths[idx];
        double alpha = segLen > LengthEpsilon ? (s - _arcLengths[idx]) / segLen : 0.0;

        Vector3d pos = Lerp(a.Position, b.Position, alpha);
        Vector3d t = SlerpUnit(a.Tangent, b.Tangent, alpha, a.Up);
        Vector3d u = SlerpUnit(a.Up, b.Up, alpha, a.Side);

        t = SafeNormalize(t, a.Tangent);
        u = u - u.Dot(t) * t;
        if (u.LengthSquared <= LengthEpsilon)
        {
            Vector3d blendedSide = Lerp(a.Side, b.Side, alpha);
            u = blendedSide.Cross(t);
        }
        u = ProjectPerpendicularOrFallback(u, t, a.Up);
        Vector3d side = SafeNormalize(t.Cross(u), a.Side);

        return new CurveFrame3d(s, pos, t, u, side);
    }

    /// <summary>
    /// Maps local curve-space coordinates (<paramref name="s"/>, <paramref name="y"/>, <paramref name="zOffset"/>)
    /// into world space via <c>frame.Position + frame.Up * y + frame.Side * zOffset</c>.
    /// </summary>
    public Vector3d MapLocalToWorld(double s, double y, double zOffset, bool allowExtrapolation = false)
    {
        if (!double.IsFinite(y)) y = 0.0;
        if (!double.IsFinite(zOffset)) zOffset = 0.0;

        CurveFrame3d frame = SampleAtArcLength(s, allowExtrapolation);
        return frame.Position + frame.Up * y + frame.Side * zOffset;
    }

    /// <summary>
    /// Projects a world-space point onto the curve centerline and returns the closest
    /// <c>(ArcLength, Y, ZOffset)</c> local coordinates matching <see cref="MapLocalToWorld"/>.
    /// </summary>
    public (double ArcLength, double Y, double ZOffset) ProjectWorldToArcLength(Vector3d worldPos)
    {
        if (!worldPos.IsFinite)
            return (0.0, 0.0, 0.0);

        if (_samples.Length == 1 || TotalLength <= LengthEpsilon)
        {
            CurveFrame3d f0 = _samples[0];
            Vector3d d0 = worldPos - f0.Position;
            return (0.0, d0.Dot(f0.Up), d0.Dot(f0.Side));
        }

        // Stage 1: coarse nearest point on all polyline segments.
        int bestSeg = 0;
        double bestS = 0.0;
        double bestDistSq = double.PositiveInfinity;

        for (int i = 0; i < _samples.Length - 1; i++)
        {
            Vector3d a = _samples[i].Position;
            Vector3d b = _samples[i + 1].Position;
            Vector3d ab = b - a;
            double lenSq = ab.LengthSquared;
            double t = lenSq > 1e-24 ? Math.Clamp((worldPos - a).Dot(ab) / lenSq, 0.0, 1.0) : 0.0;
            Vector3d q = a + ab * t;
            double distSq = worldPos.DistanceSquared(q);
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestSeg = i;
                bestS = _arcLengths[i] + (_arcLengths[i + 1] - _arcLengths[i]) * t;
            }
        }

        // Stage 2: refine locally so (worldPos - pos(s)) is orthogonal to the interpolated tangent.
        int searchStart = Math.Max(0, bestSeg - 1);
        int searchEnd = Math.Min(_samples.Length - 2, bestSeg + 1);
        double refinedS = bestS;
        double refinedDistSq = worldPos.DistanceSquared(SampleAtArcLength(bestS).Position);
        bool foundRoot = false;

        for (int seg = searchStart; seg <= searchEnd; seg++)
        {
            double lo = _arcLengths[seg];
            double hi = _arcLengths[seg + 1];
            if (hi - lo <= LengthEpsilon)
                continue;

            double gLo = OrthogonalityResidual(worldPos, lo);
            double gHi = OrthogonalityResidual(worldPos, hi);

            if (gLo >= 0.0 && gHi <= 0.0)
            {
                double rLo = lo;
                double rHi = hi;
                for (int iter = 0; iter < 36; iter++)
                {
                    double mid = 0.5 * (rLo + rHi);
                    double gMid = OrthogonalityResidual(worldPos, mid);
                    if (gMid > 0.0)
                        rLo = mid;
                    else
                        rHi = mid;
                }

                double candidateS = 0.5 * (rLo + rHi);
                double candidateDistSq = worldPos.DistanceSquared(SampleAtArcLength(candidateS).Position);
                if (!foundRoot || candidateDistSq < refinedDistSq)
                {
                    foundRoot = true;
                    refinedS = candidateS;
                    refinedDistSq = candidateDistSq;
                }
            }
        }

        CurveFrame3d frame = SampleAtArcLength(refinedS);
        Vector3d delta = worldPos - frame.Position;
        return (refinedS, delta.Dot(frame.Up), delta.Dot(frame.Side));
    }

    /// <summary>
    /// Creates the continuous ~96 m Vigil 3D showcase path with upright architectural frames:
    /// <list type="bullet">
    /// <item><description><c>s ≈ 0..30 m</c>: Rain-slick street &amp; viaduct curving smoothly ~32° into <c>-Z</c> around a Gothic courtyard.</description></item>
    /// <item><description><c>s ≈ 30..60 m</c>: Straight-to-gentle-arc cutaway Gothic villa hall.</description></item>
    /// <item><description><c>s ≈ 60..96 m</c>: Sweeping ~75° rising curve around a Clockwork Belfry spiral.</description></item>
    /// </list>
    /// </summary>
    public static BishopFrameCurve3d CreateVigilShowcaseCurve(int samplesPerSegment = 24)
    {
        Vector3d[] points =
        {
            // s ≈ 0..30 m: Street & Viaduct curving ~32° into -Z.
            new(0.00, 0.00, 0.00),
            new(10.00, 0.00, 0.00),
            new(19.65, 0.20, -2.60),
            new(28.15, 0.55, -7.85),

            // s ≈ 30..60 m: Straight-to-gentle-arc Gothic Villa Hall.
            new(36.65, 0.80, -13.15),
            new(45.25, 0.90, -18.25),
            new(54.20, 1.00, -22.70),

            // s ≈ 60..96 m: Dramatic ~75° sweeping curve around Clockwork Belfry spiral.
            new(61.40, 1.35, -28.10),
            new(66.15, 1.90, -35.75),
            new(67.85, 2.55, -44.60),
            new(65.98, 3.25, -53.40),
        };

        return new BishopFrameCurve3d(points, samplesPerSegment: samplesPerSegment, lockWorldUp: true);
    }

    private double OrthogonalityResidual(Vector3d worldPos, double s)
    {
        CurveFrame3d f = SampleAtArcLength(s);
        return (worldPos - f.Position).Dot(f.Tangent);
    }

    private int FindSegmentIndex(double s)
    {
        int lo = 0;
        int hi = _arcLengths.Length - 2;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_arcLengths[mid + 1] < s)
                lo = mid + 1;
            else
                hi = mid;
        }
        return lo;
    }

    private static CurveFrame3d[] BuildFrames(
        Vector3d[] positions,
        Vector3d[] tangents,
        double[] arcLengths,
        Vector3d upHint,
        bool lockWorldUp)
    {
        int n = positions.Length;
        CurveFrame3d[] frames = new CurveFrame3d[n];

        Vector3d t0 = tangents[0];
        Vector3d u0;
        Vector3d s0;
        if (lockWorldUp)
        {
            Vector3d rawSide0 = t0.Cross(upHint);
            if (rawSide0.LengthSquared <= 1e-4)
            {
                // If the curve starts straight vertical, peek ahead for the first non-vertical tangent
                // so the initial frame matches the exit side without flipping.
                for (int k = 1; k < n; k++)
                {
                    Vector3d probe = tangents[k].Cross(upHint);
                    if (probe.LengthSquared > 1e-4)
                    {
                        rawSide0 = probe;
                        break;
                    }
                }
            }

            if (rawSide0.LengthSquared > ParallelSinEpsilon * ParallelSinEpsilon)
            {
                s0 = ProjectPerpendicularOrFallback(rawSide0, t0, Vector3d.AxisZ);
                u0 = SafeNormalize(s0.Cross(t0), Vector3d.AxisY);
            }
            else
            {
                u0 = ProjectPerpendicularOrFallback(upHint, t0, Vector3d.AxisY);
                s0 = SafeNormalize(t0.Cross(u0), Vector3d.AxisZ);
                u0 = SafeNormalize(s0.Cross(t0), u0);
            }
        }
        else
        {
            u0 = ProjectPerpendicularOrFallback(upHint, t0, Vector3d.AxisY);
            s0 = SafeNormalize(t0.Cross(u0), Vector3d.AxisZ);
            u0 = SafeNormalize(s0.Cross(t0), u0);
        }

        frames[0] = new CurveFrame3d(arcLengths[0], positions[0], t0, u0, s0);

        for (int i = 1; i < n; i++)
        {
            Vector3d prevPos = positions[i - 1];
            Vector3d prevT = frames[i - 1].Tangent;
            Vector3d prevU = frames[i - 1].Up;
            Vector3d prevS = frames[i - 1].Side;

            Vector3d currPos = positions[i];
            Vector3d currT = tangents[i];

            Vector3d currU;
            Vector3d currS;

            if (lockWorldUp)
            {
                Vector3d rawSide = currT.Cross(upHint);
                double sinSq = rawSide.LengthSquared;
                if (sinSq >= 0.0025)
                {
                    currS = rawSide.Normalized;
                    currU = SafeNormalize(currS.Cross(currT), prevU);
                }
                else if (sinSq <= ParallelSinEpsilon * ParallelSinEpsilon)
                {
                    // Near-vertical tangent: double-reflect previous up to avoid polar flipping.
                    currU = DoubleReflectUp(prevPos, prevT, prevU, prevS, currPos, currT);
                    currS = SafeNormalize(currT.Cross(currU), prevS);
                }
                else
                {
                    Vector3d transportedU = DoubleReflectUp(prevPos, prevT, prevU, prevS, currPos, currT);
                    Vector3d uprightS = rawSide.Normalized;
                    Vector3d uprightU = SafeNormalize(uprightS.Cross(currT), transportedU);
                    if (transportedU.Dot(uprightU) > -0.5)
                    {
                        double sinAngle = Math.Sqrt(sinSq);
                        double tBlend = Math.Clamp((sinAngle - ParallelSinEpsilon) / (0.05 - ParallelSinEpsilon), 0.0, 1.0);
                        double w = tBlend * tBlend * (3.0 - 2.0 * tBlend);
                        currU = ProjectPerpendicularOrFallback(SlerpUnit(transportedU, uprightU, w, prevS), currT, transportedU);
                    }
                    else
                    {
                        currU = transportedU;
                    }
                    currS = SafeNormalize(currT.Cross(currU), prevS);
                }
            }
            else
            {
                currU = DoubleReflectUp(prevPos, prevT, prevU, prevS, currPos, currT);
                currS = SafeNormalize(currT.Cross(currU), prevS);
            }

            frames[i] = new CurveFrame3d(arcLengths[i], currPos, currT, currU, currS);
        }

        return frames;
    }

    /// <summary>
    /// Advances a frame normal by the double-reflection rotation-minimizing transport step
    /// (Wang, Jüttler, Zheng &amp; Liu, 2008).
    /// </summary>
    private static Vector3d DoubleReflectUp(
        Vector3d prevPos,
        Vector3d prevT,
        Vector3d prevU,
        Vector3d prevS,
        Vector3d currPos,
        Vector3d currT)
    {
        Vector3d rL = prevU;
        Vector3d tL = prevT;

        Vector3d v1 = currPos - prevPos;
        double c1 = v1.LengthSquared;
        if (c1 > 1e-24)
        {
            double invC1 = 2.0 / c1;
            rL = prevU - (invC1 * v1.Dot(prevU)) * v1;
            tL = prevT - (invC1 * v1.Dot(prevT)) * v1;
        }

        Vector3d v2 = currT - tL;
        double c2 = v2.LengthSquared;
        Vector3d nextU = c2 > 1e-24
            ? rL - ((2.0 / c2) * v2.Dot(rL)) * v2
            : rL;

        nextU = nextU - nextU.Dot(currT) * currT;
        if (nextU.LengthSquared <= LengthEpsilon)
            nextU = prevS.Cross(currT);

        return ProjectPerpendicularOrFallback(nextU, currT, prevU);
    }

    /// <summary>
    /// Evaluates a centripetal Catmull-Rom segment (<c>alpha = 0.5</c>) between <paramref name="p1"/>
    /// and <paramref name="p2"/> together with its analytical derivative <c>dc/dt</c>.
    /// </summary>
    private static void EvaluateCentripetalCatmullRom(
        Vector3d p0,
        Vector3d p1,
        Vector3d p2,
        Vector3d p3,
        double u,
        out Vector3d position,
        out Vector3d derivative)
    {
        double dt0 = Math.Max(KnotEpsilon, Math.Sqrt(p0.Distance(p1)));
        double dt1 = Math.Max(KnotEpsilon, Math.Sqrt(p1.Distance(p2)));
        double dt2 = Math.Max(KnotEpsilon, Math.Sqrt(p2.Distance(p3)));

        double t0 = 0.0;
        double t1 = dt0;
        double t2 = t1 + dt1;
        double t3 = t2 + dt2;
        double t = t1 + u * dt1;

        double inv10 = 1.0 / (t1 - t0);
        double inv21 = 1.0 / (t2 - t1);
        double inv32 = 1.0 / (t3 - t2);
        double inv20 = 1.0 / (t2 - t0);
        double inv31 = 1.0 / (t3 - t1);

        Vector3d a1 = ((t1 - t) * inv10) * p0 + ((t - t0) * inv10) * p1;
        Vector3d a2 = ((t2 - t) * inv21) * p1 + ((t - t1) * inv21) * p2;
        Vector3d a3 = ((t3 - t) * inv32) * p2 + ((t - t2) * inv32) * p3;

        Vector3d b1 = ((t2 - t) * inv20) * a1 + ((t - t0) * inv20) * a2;
        Vector3d b2 = ((t3 - t) * inv31) * a2 + ((t - t1) * inv31) * a3;

        position = ((t2 - t) * inv21) * b1 + ((t - t1) * inv21) * b2;

        Vector3d da1 = (p1 - p0) * inv10;
        Vector3d da2 = (p2 - p1) * inv21;
        Vector3d da3 = (p3 - p2) * inv32;

        Vector3d db1 = (a2 - a1) * inv20 + ((t2 - t) * inv20) * da1 + ((t - t0) * inv20) * da2;
        Vector3d db2 = (a3 - a2) * inv31 + ((t3 - t) * inv31) * da2 + ((t - t1) * inv31) * da3;

        derivative = (b2 - b1) * inv21 + ((t2 - t) * inv21) * db1 + ((t - t1) * inv21) * db2;
    }

    private static List<Vector3d> DeduplicateConsecutive(Vector3d[] points)
    {
        var list = new List<Vector3d>(points.Length) { points[0] };
        double epsSq = DuplicatePointEpsilon * DuplicatePointEpsilon;
        for (int i = 1; i < points.Length; i++)
        {
            if (points[i].DistanceSquared(list[^1]) > epsSq)
                list.Add(points[i]);
        }
        return list;
    }

    private static Vector3d Lerp(Vector3d a, Vector3d b, double t)
        => a + (b - a) * t;

    private static Vector3d SlerpUnit(Vector3d a, Vector3d b, double t, Vector3d fallbackOrtho)
    {
        double dot = Math.Clamp(a.Dot(b), -1.0, 1.0);
        if (dot > 0.9995)
            return SafeNormalize(Lerp(a, b, t), a);

        if (dot < -0.9995)
        {
            Vector3d axis = ProjectPerpendicularOrFallback(fallbackOrtho, a, Vector3d.AxisY);
            double angle = Math.PI * t;
            return SafeNormalize(a * Math.Cos(angle) + axis * Math.Sin(angle), a);
        }

        double theta = Math.Acos(dot);
        double sinTheta = Math.Sin(theta);
        double wA = Math.Sin((1.0 - t) * theta) / sinTheta;
        double wB = Math.Sin(t * theta) / sinTheta;
        return SafeNormalize(a * wA + b * wB, a);
    }

    private static Vector3d ProjectPerpendicularOrFallback(Vector3d candidate, Vector3d axis, Vector3d fallback)
    {
        Vector3d projected = candidate - candidate.Dot(axis) * axis;
        if (projected.LengthSquared > 1e-18 && projected.IsFinite)
            return projected.Normalized;

        projected = fallback - fallback.Dot(axis) * axis;
        if (projected.LengthSquared > 1e-18 && projected.IsFinite)
            return projected.Normalized;

        Vector3d alt = Math.Abs(axis.z) < 0.9 ? Vector3d.AxisZ : Vector3d.AxisX;
        projected = alt - alt.Dot(axis) * axis;
        return projected.LengthSquared > 1e-24 ? projected.Normalized : Vector3d.AxisY;
    }

    private static Vector3d NormalizeOrDefault(Vector3d v, Vector3d fallback)
    {
        if (v.IsFinite && v.LengthSquared > 1e-24)
            return v.Normalized;
        return fallback;
    }

    private static Vector3d SafeNormalize(Vector3d v, Vector3d fallback)
    {
        if (v.IsFinite && v.LengthSquared > 1e-24)
            return v.Normalized;
        return fallback;
    }
}

/// <summary>
/// Manages parallel playable depth lanes along a <see cref="BishopFrameCurve3d"/> connected by
/// <see cref="DepthPortal"/> transitions with smooth cubic cross-lane interpolation.
/// </summary>
public sealed class MultiDepthLaneGraph
{
    private readonly DepthLane[] _lanes;
    private readonly DepthPortal[] _portals;
    private readonly Dictionary<int, DepthLane> _laneByIndex;

    /// <summary>Host 3D spine curve shared by all lanes.</summary>
    public BishopFrameCurve3d Curve { get; }

    /// <summary>All configured depth lanes.</summary>
    public IReadOnlyList<DepthLane> Lanes => _lanes;

    /// <summary>All configured portals connecting lanes.</summary>
    public IReadOnlyList<DepthPortal> Portals => _portals;

    /// <summary>
    /// Creates a multi-depth lane graph anchored on <paramref name="curve"/>.
    /// When <paramref name="lanes"/> is <see langword="null"/>, defaults to <c>Lane0</c>
    /// (foreground, <c>zOffset = 0.0</c>) and <c>Lane1</c> (background nave, <c>zOffset = -6.2</c>).
    /// </summary>
    public MultiDepthLaneGraph(
        BishopFrameCurve3d curve,
        IReadOnlyList<DepthLane>? lanes = null,
        IReadOnlyList<DepthPortal>? portals = null)
    {
        ArgumentNullException.ThrowIfNull(curve);
        Curve = curve;

        _lanes = lanes is null
            ? new[]
            {
                new DepthLane(0, 0.0, "Foreground"),
                new DepthLane(1, -6.2, "BackgroundNave"),
            }
            : CopyAndValidateLanes(lanes);

        _laneByIndex = new Dictionary<int, DepthLane>(_lanes.Length);
        foreach (DepthLane lane in _lanes)
        {
            if (!_laneByIndex.TryAdd(lane.Index, lane))
                throw new ArgumentException($"Duplicate lane index {lane.Index}.", nameof(lanes));
        }

        _portals = portals is null ? Array.Empty<DepthPortal>() : CopyAndValidatePortals(portals, _laneByIndex);
    }

    /// <summary>
    /// Convenience factory creating the standard two-lane Vigil stage graph
    /// (<c>Lane0</c> foreground at <c>zOffset = 0.0</c>, <c>Lane1</c> background nave at <c>zOffset = -6.2</c>).
    /// </summary>
    public static MultiDepthLaneGraph CreateDefaultVigilLanes(
        BishopFrameCurve3d curve,
        IReadOnlyList<DepthPortal>? portals = null)
        => new(curve, lanes: null, portals: portals);

    /// <summary>Gets the lane definition for <paramref name="laneIndex"/>.</summary>
    public DepthLane GetLane(int laneIndex)
    {
        if (!_laneByIndex.TryGetValue(laneIndex, out DepthLane lane))
            throw new ArgumentOutOfRangeException(nameof(laneIndex), $"Lane index {laneIndex} does not exist.");
        return lane;
    }

    /// <summary>Attempts to retrieve the lane definition for <paramref name="laneIndex"/>.</summary>
    public bool TryGetLane(int laneIndex, out DepthLane lane)
        => _laneByIndex.TryGetValue(laneIndex, out lane);

    /// <summary>Returns the lateral <c>ZOffset</c> for <paramref name="laneIndex"/>.</summary>
    public double GetLaneZOffset(int laneIndex) => GetLane(laneIndex).ZOffset;

    /// <summary>Maps a point in the specified lane into 3D world space.</summary>
    public Vector3d MapLanePointToWorld(int laneIndex, double s, double y, bool allowExtrapolation = false)
    {
        DepthLane lane = GetLane(laneIndex);
        return Curve.MapLocalToWorld(s, y, lane.ZOffset, allowExtrapolation);
    }

    /// <summary>
    /// Returns all portals reachable from <paramref name="laneIndex"/>, preserving registration order.
    /// </summary>
    public IReadOnlyList<DepthPortal> GetPortalsFromLane(int laneIndex, bool bidirectional = true)
    {
        _ = GetLane(laneIndex);
        var results = new List<DepthPortal>();
        foreach (DepthPortal portal in _portals)
        {
            if (portal.FromLane == laneIndex || (bidirectional && portal.ToLane == laneIndex))
                results.Add(portal);
        }
        return results;
    }

    /// <summary>
    /// Finds the nearest portal accessible from <paramref name="fromLane"/> within the given arc and vertical tolerances.
    /// </summary>
    public DepthPortal? FindNearestPortal(
        int fromLane,
        double s,
        double y,
        double maxArcDistance = 2.0,
        double maxVerticalDistance = 2.5,
        bool bidirectional = true)
    {
        _ = GetLane(fromLane);
        if (!double.IsFinite(s) || !double.IsFinite(y))
            return null;

        DepthPortal? best = null;
        double bestDistSq = double.PositiveInfinity;
        double bestArcDist = double.PositiveInfinity;

        foreach (DepthPortal portal in _portals)
        {
            bool matches = portal.FromLane == fromLane || (bidirectional && portal.ToLane == fromLane);
            if (!matches)
                continue;

            double ds = Math.Abs(portal.S - s);
            double dy = Math.Abs(portal.Y - y);
            if (ds > maxArcDistance || dy > maxVerticalDistance)
                continue;

            double distSq = ds * ds + dy * dy;
            if (distSq < bestDistSq || (distSq == bestDistSq && ds < bestArcDist))
            {
                bestDistSq = distSq;
                bestArcDist = ds;
                best = portal;
            }
        }

        return best;
    }

    /// <summary>
    /// Evaluates a smooth cubic Hermite transition (<c>3t² - 2t³</c>) across <paramref name="portal"/>
    /// starting from <paramref name="fromLane"/>.
    /// </summary>
    /// <param name="portal">Portal connecting two lanes.</param>
    /// <param name="fromLane">Origin lane index (must match <see cref="DepthPortal.FromLane"/> or <see cref="DepthPortal.ToLane"/>).</param>
    /// <param name="t">Normalized transition progress; clamped to <c>[0, 1]</c>.</param>
    /// <param name="arcLead">Optional arc-length sweep centered on <see cref="DepthPortal.S"/>.</param>
    /// <param name="yArcLift">Optional vertical arch peak added at <c>t = 0.5</c>.</param>
    public DepthTransitionSample EvaluateTransition(
        DepthPortal portal,
        int fromLane,
        double t,
        double arcLead = 0.0,
        double yArcLift = 0.0)
    {
        int toLane;
        if (fromLane == portal.FromLane)
            toLane = portal.ToLane;
        else if (fromLane == portal.ToLane)
            toLane = portal.FromLane;
        else
            throw new ArgumentException($"Portal '{portal.Label}' does not connect lane {fromLane}.", nameof(fromLane));

        if (!double.IsFinite(arcLead)) arcLead = 0.0;
        if (!double.IsFinite(yArcLift)) yArcLift = 0.0;

        double clampedT = double.IsNaN(t) ? 0.0 : Math.Clamp(t, 0.0, 1.0);
        double h = SmoothCubic(clampedT);

        double zFrom = GetLane(fromLane).ZOffset;
        double zTo = GetLane(toLane).ZOffset;
        double zOffset = zFrom + (zTo - zFrom) * h;

        double s = portal.S + arcLead * (h - 0.5);
        double y = portal.Y + yArcLift * (4.0 * clampedT * (1.0 - clampedT));
        Vector3d worldPos = Curve.MapLocalToWorld(s, y, zOffset);

        return new DepthTransitionSample(clampedT, s, y, zOffset, worldPos);
    }

    /// <summary>
    /// Evaluates the smooth cubic Hermite ease curve <c>h(t) = 3t² - 2t³</c> clamped to <c>[0, 1]</c>.
    /// </summary>
    public static double SmoothCubic(double t)
    {
        if (double.IsNaN(t))
            return 0.0;
        double c = Math.Clamp(t, 0.0, 1.0);
        return c * c * (3.0 - 2.0 * c);
    }

    private static DepthLane[] CopyAndValidateLanes(IReadOnlyList<DepthLane> lanes)
    {
        if (lanes.Count == 0)
            throw new ArgumentException("At least one depth lane is required.", nameof(lanes));

        var copy = new DepthLane[lanes.Count];
        for (int i = 0; i < lanes.Count; i++)
        {
            DepthLane lane = lanes[i];
            if (!double.IsFinite(lane.ZOffset))
                throw new ArgumentException($"Lane '{lane.Name}' has a non-finite ZOffset.", nameof(lanes));
            if (lane.Name is null)
                throw new ArgumentException($"Lane at index {i} has a null name.", nameof(lanes));
            copy[i] = lane;
        }
        return copy;
    }

    private static DepthPortal[] CopyAndValidatePortals(
        IReadOnlyList<DepthPortal> portals,
        Dictionary<int, DepthLane> laneByIndex)
    {
        var copy = new DepthPortal[portals.Count];
        for (int i = 0; i < portals.Count; i++)
        {
            DepthPortal p = portals[i];
            if (!double.IsFinite(p.S) || !double.IsFinite(p.Y))
                throw new ArgumentException($"Portal at index {i} contains non-finite coordinates.", nameof(portals));
            if (p.FromLane == p.ToLane)
                throw new ArgumentException($"Portal '{p.Label}' must connect two distinct lanes.", nameof(portals));
            if (!laneByIndex.ContainsKey(p.FromLane) || !laneByIndex.ContainsKey(p.ToLane))
                throw new ArgumentException($"Portal '{p.Label}' references an unknown lane index.", nameof(portals));
            if (p.Label is null)
                throw new ArgumentException($"Portal at index {i} has a null label.", nameof(portals));
            copy[i] = p;
        }
        return copy;
    }
}
