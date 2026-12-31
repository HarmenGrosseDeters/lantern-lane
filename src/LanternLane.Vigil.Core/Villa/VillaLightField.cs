using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Villa;

public enum VillaLightMode
{
    OneLight,
    TwoLights
}

public sealed record ActiveSecondaryLight(
    int Id,
    VillaLightKind Kind,
    VillaRoomId Room,
    Vector2d Origin,
    double Range,
    Polygon2d VisibilityPolygon);

/// <summary>
/// Computes lantern and secondary room visibility across the 60 x 40 m Villa.
/// Uses local-window dark-region clipping and caches static secondary light visibility polygons
/// (recomputed only when <see cref="VillaGeometry.LightRebuildVersion"/> changes) so rule steps
/// stay well within the 0.5 ms budget even with two active shadow-casting lights.
/// </summary>
public sealed class VillaLightField
{
    public const double LanternRange = 14.5;
    public const double LocalWindowHalfSize = 15.0;

    public Vector2d Eye { get; private set; }
    public bool Open { get; private set; }
    public VillaLightMode Mode { get; private set; } = VillaLightMode.TwoLights;
    public Polygon2d? LanternSeen { get; private set; }
    public IReadOnlyList<ActiveSecondaryLight> SecondaryLights { get; private set; } = Array.Empty<ActiveSecondaryLight>();
    public IReadOnlyList<GeneralPolygon2d> Dark { get; private set; } = Array.Empty<GeneralPolygon2d>();
    public IReadOnlyList<Segment2d> Borders { get; private set; } = Array.Empty<Segment2d>();
    public bool LightningActive { get; private set; }
    public AxisAlignedBox2d LightningBounds { get; private set; }

    private Vector2d cachedEye = new(double.NaN, double.NaN);
    private int cachedLightVersion = -1;
    private bool cachedOpen;
    private readonly Dictionary<int, (int Version, Polygon2d Vis)> staticVisCache = new();
    private readonly Dictionary<int, (int Version, IReadOnlyList<GeneralPolygon2d> Polys)> staticClippedCache = new();
    private Polygon2d? lastLanternVis;

    /// <summary>
    /// Updates light visibility for a single rule step.
    /// Set <paramref name="computeDarkPolygons"/> to true when shadows/borders are needed (for shadow-trapped ghosts or visual dark veil),
    /// and <paramref name="forceUncachedSecondary"/> only for worst-case benchmark comparison.
    /// </summary>
    public void Update(
        VillaGeometry geo,
        Vector2d eye,
        bool open,
        VillaLightMode mode,
        IReadOnlyList<VillaRoomLightDef> activeRoomLights,
        bool lightningActive,
        AxisAlignedBox2d conservatoryBounds,
        bool computeDarkPolygons = true,
        bool forceUncachedSecondary = false)
    {
        Eye = eye;
        Open = open;
        Mode = mode;
        LightningActive = lightningActive;
        LightningBounds = conservatoryBounds;

        bool geoChanged = cachedLightVersion != geo.LightRebuildVersion;
        if (geoChanged)
        {
            staticVisCache.Clear();
            staticClippedCache.Clear();
            lastLanternVis = null;
        }

        // 1. Hunter's lantern visibility polygon (recompute only when eye moved or geometry changed)
        if (open)
        {
            if (geoChanged || !cachedOpen || (eye - cachedEye).LengthSquared > 1e-6 || lastLanternVis == null)
            {
                var safeEye = geo.EnsureInsideLightMesh(eye);
                var res = geo.LightVisibilitySolver.Compute(safeEye);
                lastLanternVis = res.Ok && res.Polygon != null && res.Polygon.VertexCount >= 3
                    ? EnsureCcw(res.Polygon)
                    : null;
                cachedEye = eye;
            }
            LanternSeen = lastLanternVis;
        }
        else
        {
            LanternSeen = null;
        }
        cachedOpen = open;
        cachedLightVersion = geo.LightRebuildVersion;

        // 2. Secondary room lights (Hearth, intact Chandelier, Library Moonlight, active Gallery Candles)
        var sec = new List<ActiveSecondaryLight>();
        if (mode == VillaLightMode.TwoLights && activeRoomLights.Count > 0)
        {
            for (int i = 0; i < activeRoomLights.Count; i++)
            {
                var l = activeRoomLights[i];
                // Only evaluate lights within interaction/camera range of the hunter
                if ((l.Origin - eye).LengthSquared > (l.Range + LocalWindowHalfSize + 6.0) * (l.Range + LocalWindowHalfSize + 6.0))
                    continue;

                Polygon2d? vis = null;
                if (!forceUncachedSecondary &&
                    staticVisCache.TryGetValue(l.Id, out var entry) &&
                    entry.Version == geo.LightRebuildVersion)
                {
                    vis = entry.Vis;
                }
                else
                {
                    var safeOrigin = geo.EnsureInsideLightMesh(l.Origin);
                    var res = geo.LightVisibilitySolver.Compute(safeOrigin);
                    if (res.Ok && res.Polygon != null && res.Polygon.VertexCount >= 3)
                    {
                        vis = EnsureCcw(res.Polygon);
                        staticVisCache[l.Id] = (geo.LightRebuildVersion, vis);
                    }
                }

                if (vis != null)
                    sec.Add(new ActiveSecondaryLight(l.Id, l.Kind, l.Room, l.Origin, l.Range, vis));
            }
        }
        SecondaryLights = sec;

        if (!computeDarkPolygons)
        {
            Dark = Array.Empty<GeneralPolygon2d>();
            Borders = Array.Empty<Segment2d>();
            return;
        }

        ComputeLocalDarkAndBorders(geo, eye, open, sec);
    }

    private Vector2d cachedDarkEye = new(double.NaN, double.NaN);
    private int cachedDarkGeoVersion = -1;
    private int cachedDarkMask;
    private bool cachedDarkOpen;
    private bool cachedDarkLightning;
    private IReadOnlyList<GeneralPolygon2d> cachedDarkPolys = Array.Empty<GeneralPolygon2d>();
    private IReadOnlyList<Segment2d> cachedFastBorders = Array.Empty<Segment2d>();
    private Vector2d cachedBorderEye = new(double.NaN, double.NaN);
    private int cachedBorderGeoVersion = -1;
    private int cachedBorderMask;
    private bool cachedBorderOpen;
    private bool cachedBorderLightning;

    /// <summary>Builds a <see cref="LanternLane.Vigil.Core.Duel.LightField"/> adapter backed by this multi-light field with fast radial shadow borders and lazy cached local dark polygons.</summary>
    public LanternLane.Vigil.Core.Duel.LightField ToDuelLightField(VillaGeometry geo) =>
        LanternLane.Vigil.Core.Duel.LightField.External(
            Eye,
            Open,
            LanternSeen,
            IsLit,
            () => GetLazyLocalDark(geo),
            () => GetFastShadowBorders(geo));

    /// <summary>
    /// Extracts shadow-ray borders directly from <see cref="LanternSeen"/> without Clipper2 boolean difference,
    /// omitting shadow rays covered by active secondary lights. Runs in microseconds so 11 awake ghosts stay &lt; 0.5 ms.
    /// </summary>
    public IReadOnlyList<Segment2d> GetFastShadowBorders(VillaGeometry geo)
    {
        if (!Open || LanternSeen == null || LanternSeen.VertexCount < 3)
            return Array.Empty<Segment2d>();

        int mask = SecondaryLightMask();
        if (cachedBorderGeoVersion == geo.LightRebuildVersion &&
            cachedBorderOpen == Open &&
            cachedBorderLightning == LightningActive &&
            cachedBorderMask == mask &&
            (cachedBorderEye - Eye).LengthSquared < 1e-4)
            return cachedFastBorders;

        var borders = new List<Segment2d>(16);
        int vc = LanternSeen.VertexCount;
        double maxRangeSq = (LanternRange + 1.0) * (LanternRange + 1.0);
        for (int i = 0; i < vc; i++)
        {
            var a = LanternSeen[i];
            var b = LanternSeen[(i + 1) % vc];
            var edge = b - a;
            double lenSq = edge.LengthSquared;
            if (lenSq < 0.04) continue;
            var mid = 0.5 * (a + b);
            var fromEye = mid - Eye;
            double distSq = fromEye.LengthSquared;
            if (distSq < 1e-4 || distSq > maxRangeSq) continue;
            double len = Math.Sqrt(lenSq);
            var dir = edge / len;
            var rayDir = fromEye / Math.Sqrt(distSq);
            if (Math.Abs(dir.DotPerp(rayDir)) >= 0.03) continue;
            if (IsLitBySecondary(mid)) continue;
            if (LightningActive && LightningBounds.Contains(mid)) continue;
            borders.Add(new Segment2d(a, b));
        }

        cachedBorderEye = Eye;
        cachedBorderGeoVersion = geo.LightRebuildVersion;
        cachedBorderMask = mask;
        cachedBorderOpen = Open;
        cachedBorderLightning = LightningActive;
        cachedFastBorders = borders;
        Borders = borders;
        return borders;
    }

    /// <summary>Lazily computes local dark polygons within +/-11 m of the lantern eye (cached across micro-movements).</summary>
    public IReadOnlyList<GeneralPolygon2d> GetLazyLocalDark(VillaGeometry geo)
    {
        int mask = SecondaryLightMask();
        if (cachedDarkGeoVersion == geo.LightRebuildVersion &&
            cachedDarkOpen == Open &&
            cachedDarkLightning == LightningActive &&
            cachedDarkMask == mask &&
            (cachedDarkEye - Eye).LengthSquared < 0.09)
            return cachedDarkPolys;

        ComputeLocalDarkAndBorders(geo, Eye, Open, SecondaryLights is List<ActiveSecondaryLight> l ? l : SecondaryLights.ToList(), windowHalf: 11.0);
        cachedDarkEye = Eye;
        cachedDarkGeoVersion = geo.LightRebuildVersion;
        cachedDarkOpen = Open;
        cachedDarkLightning = LightningActive;
        cachedDarkMask = mask;
        cachedDarkPolys = Dark;
        return Dark;
    }

    private int SecondaryLightMask()
    {
        int h = 17;
        for (int i = 0; i < SecondaryLights.Count; i++) h = h * 31 + SecondaryLights[i].Id;
        return h;
    }

    /// <summary>True when <paramref name="p"/> is lit by the hunter's lantern, an active secondary room light, or Conservatory lightning.</summary>
    public bool IsLit(Vector2d p)
    {
        if (LightningActive && LightningBounds.Contains(p))
            return true;

        if (Open && LanternSeen != null &&
            (p - Eye).LengthSquared <= LanternRange * LanternRange &&
            LanternSeen.Contains(p))
            return true;

        for (int i = 0; i < SecondaryLights.Count; i++)
        {
            var s = SecondaryLights[i];
            if ((p - s.Origin).LengthSquared <= s.Range * s.Range && s.VisibilityPolygon.Contains(p))
                return true;
        }

        return false;
    }

    /// <summary>True if <paramref name="p"/> is lit specifically by the hunter's lantern.</summary>
    public bool IsLitByLantern(Vector2d p) =>
        Open && LanternSeen != null &&
        (p - Eye).LengthSquared <= LanternRange * LanternRange &&
        LanternSeen.Contains(p);

    /// <summary>True if <paramref name="p"/> is lit specifically by any secondary room light.</summary>
    public bool IsLitBySecondary(Vector2d p, VillaLightKind? kind = null)
    {
        for (int i = 0; i < SecondaryLights.Count; i++)
        {
            var s = SecondaryLights[i];
            if (kind.HasValue && s.Kind != kind.Value) continue;
            if ((p - s.Origin).LengthSquared <= s.Range * s.Range && s.VisibilityPolygon.Contains(p))
                return true;
        }
        return false;
    }

    private void ComputeLocalDarkAndBorders(
        VillaGeometry geo,
        Vector2d eye,
        bool open,
        List<ActiveSecondaryLight> sec,
        double windowHalf = LocalWindowHalfSize)
    {
        if (!open && sec.Count == 0 && !LightningActive)
        {
            Dark = Array.Empty<GeneralPolygon2d>();
            Borders = Array.Empty<Segment2d>();
            return;
        }

        double x0 = Math.Max(0.0, eye.x - windowHalf);
        double y0 = Math.Max(0.0, eye.y - windowHalf);
        double x1 = Math.Min(VillaLayout.Width, eye.x + windowHalf);
        double y1 = Math.Min(VillaLayout.Depth, eye.y + windowHalf);
        if (x1 - x0 < 0.5 || y1 - y0 < 0.5)
        {
            Dark = Array.Empty<GeneralPolygon2d>();
            Borders = Array.Empty<Segment2d>();
            return;
        }

        var winBox = new AxisAlignedBox2d(new Vector2d(x0, y0), new Vector2d(x1, y1));
        var winPoly = new GeneralPolygon2d(new Polygon2d(new[]
        {
            new Vector2d(x0, y0),
            new Vector2d(x1, y0),
            new Vector2d(x1, y1),
            new Vector2d(x0, y1)
        }));

        var subtract = new List<GeneralPolygon2d>();

        // Local light-blocking obstacles overlapping window
        for (int i = 0; i < geo.Obstacles.Count; i++)
        {
            var o = geo.Obstacles[i];
            if (!o.Active || !o.Def.BlocksLight) continue;
            if (o.Geometry.Polygon.Outer.Bounds.Intersects(winBox))
                subtract.Add(o.Geometry.Polygon);
        }

        // Subtract lit areas inside local window (single Clipper2 Difference pass for speed)
        if (open && LanternSeen != null)
            subtract.Add(new GeneralPolygon2d(LanternSeen));

        for (int i = 0; i < sec.Count; i++)
        {
            var s = sec[i];
            if (s.Range < windowHalf * 0.9)
            {
                if (!staticClippedCache.TryGetValue(s.Id, out var cached) || cached.Version != geo.LightRebuildVersion)
                {
                    var disc = VigilLevelGeometry.BuildDiscPolygon(s.Origin, s.Range, sides: 16);
                    var lit = Clipper2Polygons.Intersection(
                        new[] { new GeneralPolygon2d(s.VisibilityPolygon) },
                        new[] { new GeneralPolygon2d(disc) });
                    IReadOnlyList<GeneralPolygon2d> polys = lit.Ok ? lit.Polygons : Array.Empty<GeneralPolygon2d>();
                    cached = (geo.LightRebuildVersion, polys);
                    staticClippedCache[s.Id] = cached;
                }
                subtract.AddRange(cached.Polys);
            }
            else
            {
                subtract.Add(new GeneralPolygon2d(s.VisibilityPolygon));
            }
        }

        if (LightningActive)
        {
            var b = LightningBounds;
            subtract.Add(new GeneralPolygon2d(new Polygon2d(new[]
            {
                new Vector2d(b.Min.x, b.Min.y),
                new Vector2d(b.Max.x, b.Min.y),
                new Vector2d(b.Max.x, b.Max.y),
                new Vector2d(b.Min.x, b.Max.y)
            })));
        }

        var diff = Clipper2Polygons.Difference(new[] { winPoly }, subtract);
        var darkList = diff.Ok ? diff.Polygons.Where(p => p.Area > 0.04).ToList() : new List<GeneralPolygon2d>();
        Dark = darkList;

        // Extract shadow-ray border segments (pointing from lantern eye) for visual clarity and shadow trapping
        var borders = new List<Segment2d>();
        if (open)
        {
            foreach (var d in darkList)
            {
                var r = d.Outer;
                for (int i = 0; i < r.VertexCount; i++)
                {
                    var a = r[i];
                    var b = r[(i + 1) % r.VertexCount];
                    if ((b - a).Length < 0.25) continue;
                    // Skip outer window boundary edges
                    if ((Math.Abs(a.x - x0) < 1e-3 && Math.Abs(b.x - x0) < 1e-3) ||
                        (Math.Abs(a.x - x1) < 1e-3 && Math.Abs(b.x - x1) < 1e-3) ||
                        (Math.Abs(a.y - y0) < 1e-3 && Math.Abs(b.y - y0) < 1e-3) ||
                        (Math.Abs(a.y - y1) < 1e-3 && Math.Abs(b.y - y1) < 1e-3))
                        continue;
                    var mid = 0.5 * (a + b);
                    var dir = (b - a).Normalized;
                    var fromEye = (mid - Eye).Normalized;
                    if (Math.Abs(dir.DotPerp(fromEye)) < 0.06)
                        borders.Add(new Segment2d(a, b));
                }
            }
        }
        Borders = borders;
    }

    private static Polygon2d EnsureCcw(Polygon2d poly)
    {
        var copy = new Polygon2d(poly);
        if (copy.SignedArea < 0.0) copy.Reverse();
        return copy;
    }
}
