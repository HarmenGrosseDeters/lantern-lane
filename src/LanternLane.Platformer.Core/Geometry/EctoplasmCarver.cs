using g3;
using g3.Clipper2;
using LanternLane.Platformer.Core.Simulation;

namespace LanternLane.Platformer.Core.Geometry;

public sealed record CarveResult(
    IReadOnlyList<GeneralPolygon2d> Remaining,
    double AreaBefore,
    double AreaAfter,
    double AreaRemoved,
    InvariantCheckResult Check);

/// <summary>
/// Destructible ectoplasm barrier carved via geometry3Sharp's Clipper2Polygons addon.
/// Uses an explicit power-of-two PrecisionBits=40 frame so scaling by 2^k stays bit-for-bit invariant.
/// </summary>
public sealed class EctoplasmCarver
{
    // Exact 12-gon unit directions (constants evaluated once, multiplied strictly by radius).
    private static readonly (double Cx, double Cy)[] UnitBlast = BuildUnitBlast(12);

    private static (double, double)[] BuildUnitBlast(int sides)
    {
        var pts = new (double, double)[sides];
        for (int i = 0; i < sides; i++)
        {
            double ang = (2.0 * Math.PI * i) / sides;
            pts[i] = (Math.Cos(ang), Math.Sin(ang));
        }
        return pts;
    }

    public List<GeneralPolygon2d> Barrier { get; private set; }
    public Rect2d InitialBounds { get; }
    public double InitialArea { get; }
    public double WorldScale { get; }
    public int CarveCount { get; private set; }
    public InvariantCheckResult LastCheck { get; private set; } = new(true, 0.0, "none");

    public EctoplasmCarver(Rect2d initialBounds, double worldScale = 1.0)
    {
        InitialBounds = initialBounds;
        WorldScale = worldScale;
        var poly = new GeneralPolygon2d(initialBounds.ToPolygonCCW());
        Barrier = new List<GeneralPolygon2d> { poly };
        InitialArea = PlatformerGeometryChecks.TotalArea(Barrier);
    }

    public double CurrentArea => PlatformerGeometryChecks.TotalArea(Barrier);

    public bool IsCleared => CurrentArea <= InitialArea * 0.18;

    /// <summary>
    /// Fast AABB overlap probe used by hero/projectile collision.
    /// Returns true only if <paramref name="box"/> actually intersects at least one carved polygon piece.
    /// </summary>
    public bool Overlaps(Rect2d box)
    {
        if (Barrier.Count == 0 || !box.Intersects(InitialBounds))
            return false;

        var probe = new[] { new GeneralPolygon2d(box.ToPolygonCCW()) };
        var opts = DefaultOptions();
        Clipper2Result inter = Clipper2Polygons.Intersection(Barrier, probe, opts);
        return inter.Ok && PlatformerGeometryChecks.TotalArea(inter.Polygons) > 1e-6 * WorldScale * WorldScale;
    }

    public CarveResult CarveBlast(Vector2d center, double radius)
    {
        var blastPts = new Vector2d[UnitBlast.Length];
        for (int i = 0; i < UnitBlast.Length; i++)
            blastPts[i] = new Vector2d(center.x + UnitBlast[i].Cx * radius, center.y + UnitBlast[i].Cy * radius);

        var blast = new[] { new GeneralPolygon2d(new Polygon2d(blastPts)) };
        return CarvePolygon(blast);
    }

    public CarveResult CarvePolygon(IReadOnlyList<GeneralPolygon2d> clip)
    {
        double areaBefore = PlatformerGeometryChecks.TotalArea(Barrier);
        var opts = DefaultOptions();

        // Compute both remaining area and actually removed intersection using the exact same Clipper2 grid frame
        // (union of subject + clip bounds ensures both Difference and Intersection share the identical integer grid!).
        ClipperFrame sharedFrame = BuildSharedFrame(Barrier, clip, opts.PrecisionBits);
        var framedOpts = new Clipper2Options
        {
            FillRule = opts.FillRule,
            PrecisionBits = opts.PrecisionBits,
            Frame = sharedFrame
        };

        Clipper2Result diff = Clipper2Polygons.Difference(Barrier, clip, framedOpts);
        Clipper2Result removed = Clipper2Polygons.Intersection(Barrier, clip, framedOpts);

        if (!diff.Ok || !removed.Ok)
        {
            var err = new InvariantCheckResult(false, double.NaN,
                $"Clipper2 carve failed: diff={diff.Status}/{diff.Error}, rem={removed.Status}/{removed.Error}");
            LastCheck = err;
            return new CarveResult(Barrier, areaBefore, areaBefore, 0.0, err);
        }

        double areaAfter = PlatformerGeometryChecks.TotalArea(diff.Polygons);
        double areaRemoved = PlatformerGeometryChecks.TotalArea(removed.Polygons);
        InvariantCheckResult check = PlatformerGeometryChecks.CheckAreaConserved(areaBefore, areaAfter, areaRemoved, WorldScale);

        Barrier = diff.Polygons;
        CarveCount++;
        LastCheck = check;
        return new CarveResult(Barrier, areaBefore, areaAfter, areaRemoved, check);
    }

    private static ClipperFrame BuildSharedFrame(
        IReadOnlyList<GeneralPolygon2d> a,
        IReadOnlyList<GeneralPolygon2d> b,
        int precisionBits)
    {
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;

        void Expand(IEnumerable<GeneralPolygon2d> list)
        {
            foreach (var gp in list)
            {
                for (int i = 0; i < gp.Outer.VertexCount; i++)
                {
                    Vector2d v = gp.Outer[i];
                    if (v.x < minX) minX = v.x;
                    if (v.y < minY) minY = v.y;
                    if (v.x > maxX) maxX = v.x;
                    if (v.y > maxY) maxY = v.y;
                }
                foreach (var h in gp.Holes)
                {
                    for (int i = 0; i < h.VertexCount; i++)
                    {
                        Vector2d v = h[i];
                        if (v.x < minX) minX = v.x;
                        if (v.y < minY) minY = v.y;
                        if (v.x > maxX) maxX = v.x;
                        if (v.y > maxY) maxY = v.y;
                    }
                }
            }
        }

        Expand(a);
        Expand(b);
        var bounds = new AxisAlignedBox2d(minX, minY, maxX, maxY);
        if (!ClipperFrame.ForBounds(bounds, 0.0, precisionBits, out ClipperFrame frame))
            throw new InvalidOperationException($"Failed to construct ClipperFrame for bounds {bounds}.");
        return frame;
    }

    public static Clipper2Options DefaultOptions() => new()
    {
        FillRule = FillRule.NonZero,
        PrecisionBits = 40
    };
}
