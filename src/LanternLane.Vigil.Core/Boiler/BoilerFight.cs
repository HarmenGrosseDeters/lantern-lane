using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Boiler;

/// <summary>
/// Deterministic 60 Hz rules for the 3D boiler cellar trial (docs/vigil/boiler-3d-trial.md).
/// Room coordinates are metres: (0, 0) south-west to (14, 9) north-east.
/// No dodge roll, stamina or health bar: four physical actions (slit/sabre, ring, shutter shield, blade E, lantern Q).
/// </summary>
public sealed partial class BoilerFight
{
    public const double Dt = 1.0 / 60.0;
    public const double Width = 14.0, Depth = 9.0;
    public const double HunterRadius = 0.28, HunterSpeed = 3.40, ShadowSlow = 0.60, RelightSlow = 0.72;
    public const double LanternCarriedHeight = 1.15, LanternFloorHeight = 0.22;
    public const double HunterBodyShadowRadius = 0.34;
    public const int Lives = 3;

    public const double SlitWidth = 0.16, SlitCharge = 0.28, SlitRest = 0.80, SlitRange = 18.0;
    public const double HotWidthScale = 1.50, HotCutBonus = 1.30;
    public const double RingRadius = 1.55, RingBand = 0.28, RingLife = 3.0, RingThrow = 4.6, RingOil = 0.70, OilPerSecond = 0.10;
    public const double ShadowHalfAngle = 42 * Math.PI / 180, ShadowReach = 10.0;
    public const double PressureFullTime = 2.0, PressureOverheatTime = 2.8, PressureKeepTime = 1.7;

    public const double BladeLength = 1.45, PickUpRange = 1.10;
    public const double LanternDropDist = 0.50, LanternMaxThrow = 4.40, LanternThrowSpeed = 12.0, LanternRelightTime = 1.0;
    public const double SabreReach = 1.75, SabreArcCos = 0.35, SabreRest = 0.42;

    public const double GhostRadius = 0.85, LastShare = 0.15, Kept = 0.54, WaryShare = 0.55, HealPerSecond = 0.024;
    public const double GatherTime = 0.65, LungeSpeed = 12.8, LungeLength = 6.6, ReelTime = 1.35, InhaleTime = 0.80, WailReach = 9.5;
    public const double HurlTime = 0.66, BallSpeed = 4.3, TurnedSpeed = 8.8, BallRadius = 0.22, BiteRadius = 0.82;
    public const double SplitDuration = 3.2, SplitPullSpeed = 2.4, SplitMinRatio = 0.22;
    public const double PinMaxStrain = 3.2, PinSwingSpeed = 9.6, PinAttackDelay = 1.90;

    public const int Bounces = 2, Rays = 33;
    public const double FanReach = 5.4, WeakShare = 0.55;
    private const double Gap = 0.42;
    private const int Corners = 48;

    private static readonly GeneralPolygon2d[] outerWalls =
    {
        Slab(-3, -3, 0, Depth + 3),
        Slab(Width, -3, Width + 3, Depth + 3),
        Slab(0, -3, Width, 0),
        Slab(0, Depth, Width, Depth + 3)
    };

    private static GeneralPolygon2d Slab(double x0, double y0, double x1, double y1) =>
        new(new Polygon2d(new Vector2d[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }));

    public BoilerStage Stage { get; }
    public VigilLevelGeometry RoomHigh { get; }
    public VigilLevelGeometry RoomLow { get; }

    /// <summary>Four tall stone pillars (cast shadows at every height).</summary>
    public IReadOnlyList<Polygon2d> StonePillars { get; }
    /// <summary>Three tall round copper reflectors (kettle + two vertical pipes).</summary>
    public IReadOnlyList<(Vector2d At, double Radius)> Coppers { get; }
    /// <summary>Tall pillars + copper polygons combined.</summary>
    public IReadOnlyList<Polygon2d> TallObstacles { get; }
    /// <summary>Two low curbs (0.46 m): block walking always, cast shadows only when lantern is on the floor.</summary>
    public IReadOnlyList<LowObstacle> LowObstacles { get; }
    /// <summary>All walk-blocking polygons (stone pillars + coppers + low curbs).</summary>
    public IReadOnlyList<Polygon2d> WalkObstacles { get; }
    /// <summary>Fixed flat brass reflectors mounted against the cellar walls.</summary>
    public IReadOnlyList<Segment2d> BrassPlates { get; }
    /// <summary>Shallow puddle near the centre: lights up when a slit crosses it.</summary>
    public Polygon2d Puddle { get; }

    public Vector2d Hunter { get; private set; } = new(2.4, 4.5);
    public Vector2d HunterVelocity { get; private set; }
    public Vector2d Aim { get; private set; } = new(1, 0);
    public int Life { get; private set; } = Lives;
    public double Oil { get; private set; } = 1.0;
    public double Time { get; private set; }
    /// <summary>Hitstop frames for heavy 2-bounce / split / plate-strip impacts.</summary>
    public int Hold { get; private set; }
    public List<BoilerEvent> Events { get; } = new();

    // ---- Lantern state (Q) ----
    public bool LanternPlaced { get; private set; }
    public bool LanternLit { get; private set; } = true;
    public Vector2d LanternPos { get; private set; } = new(2.4, 4.5);
    public double LanternZ { get; private set; } = LanternCarriedHeight;
    private Vector2d lanternVel;
    private double lanternAirTime, lanternAirTotal, lanternFloorTime;
    public bool LanternFlying => lanternAirTime > 0;
    /// <summary>Remaining seconds of striking sparks (1.0 s) after picking up an extinguished lantern.</summary>
    public double RelightLeft { get; private set; }
    public bool Relighting => RelightLeft > 0;
    private double sparkTick;
    private bool lanternKeyHeld, lanternPickedOnPress;
    private double lanternHoldTime;

    // ---- Shutter shield & pressure kettle (Space) ----
    public bool Shading { get; private set; }
    public Vector2d ShadowWay { get; private set; } = new(1, 0);
    /// <summary>0..1 stored lantern pressure from holding Space; supercharges the next slit.</summary>
    public double Pressure { get; private set; }
    private double shadeHoldTime, pressureKeepLeft, overheatLock;

    // ---- Blade state (E) ----
    public Segment2d? Blade { get; private set; }
    private bool bladeKeyHeld;
    private double sabreRest;
    /// <summary>Active visual timer for a physical sabre cut.</summary>
    public double SabreSwingLeft { get; private set; }
    public Vector2d SabreSwingDir { get; private set; } = new(1, 0);

    // ---- Visibility & optical shapes ----
    public Polygon2d Seen { get; private set; } = null!;
    /// <summary>The hunter's own moving body shadow polygon when the lantern sits on the floor.</summary>
    public Polygon2d? HunterBodyShadow { get; private set; }
    /// <summary>Faint preview rays along the current aim direction (for diegetic 3D dust beams).</summary>
    public IReadOnlyList<SlitLeg> PreviewLegs { get; private set; } = Array.Empty<SlitLeg>();
    public double Charging { get; private set; }
    public Vector2d SlitFrom { get; private set; }
    public Vector2d SlitWay { get; private set; }
    public double SlitChargePower { get; private set; }
    public IReadOnlyList<SlitLeg> SlitLegs { get; private set; } = Array.Empty<SlitLeg>();
    public IReadOnlyList<SlitPatch> SlitShape { get; private set; } = Array.Empty<SlitPatch>();
    public bool SlitWets { get; private set; }
    private double slitRest;
    private bool slitKeyHeld;

    public IReadOnlyList<GeneralPolygon2d> Ring { get; private set; } = Array.Empty<GeneralPolygon2d>();
    public Vector2d RingAt { get; private set; }
    public double RingLeft { get; private set; }
    public GeneralPolygon2d? Cage { get; private set; }
    public bool Held => Cage != null;
    private bool ringKeyHeld;

    // ---- Projectiles, hotspots & dropped mirrors ----
    public List<BoilerBall> Balls { get; } = new();
    public List<LightHotspot> Hotspots { get; } = new();
    public List<DroppedPlate> DroppedPlates { get; } = new();
    private int nextPlateId = 1;

    // ---- Stage 1 & 2 Boiler Ghost ----
    public bool HasGhost => Stage is BoilerStage.LightBilliard or BoilerStage.ShadowPin;
    public BoilerGhostState GhostState { get; private set; } = BoilerGhostState.Dead;
    public double GhostStateTime { get; private set; }
    public Vector2d Ghost { get; private set; } = new(10.5, 5.0);
    public Polygon2d GhostBody { get; private set; } = null!;
    public double FullGhostArea { get; private set; }
    public double GhostShare => FullGhostArea > 0 ? TotalGhostArea / FullGhostArea : 0;
    public double TotalGhostArea => (ghostSettle > 0 ? Math.Max(GhostBody.Area, ghostRounded) : GhostBody.Area) + (SplitHalf?.Body.Area ?? 0);
    public double GhostReach => Math.Sqrt(Math.Max(0.05, GhostBody.Area) / Math.PI);
    public bool GhostWary => HasGhost && GhostShare < WaryShare;
    public Vector2d GhostLungeWay { get; private set; } = new(-1, 0);
    public SplitGhostHalf? SplitHalf { get; private set; }
    public double ShadowSeveredLeft { get; private set; }
    public Polygon2d? GhostShadow { get; private set; }

    // ---- Shadow pin (Stages 2 & 3) ----
    public ShadowPinState? Pin { get; private set; }

    // ---- Stage 3 Chaos (1 Moth + Armoured Küster) ----
    public BoilerMoth? Moth { get; private set; }
    public BoilerKuster? Kuster { get; private set; }
    public Polygon2d? KusterShadow { get; private set; }

    // ---- Test / sandbox switches ----
    public bool Stands { get; set; }
    public bool Slips { get; set; } = true;
    public bool Lunges { get; set; } = true;
    public bool Wails { get; set; } = true;
    public bool Throws { get; set; } = true;
    public bool Mercy { get; set; }

    // ---- Telemetry counters (for 200-fight trials) ----
    public int SlitsFired { get; private set; }
    public int BankHits { get; private set; }
    public int HotHits { get; private set; }
    public int SplitsTriggered { get; private set; }
    public int PinsLanded { get; private set; }
    public int PinSlams { get; private set; }
    public int FriendlyFireEvents { get; private set; }
    public int LanternSnuffs { get; private set; }

    private ulong rng;
    private double hurtRest;

    public bool Won => Stage switch
    {
        BoilerStage.Sandbox => false,
        BoilerStage.Chaos => Moth is { Alive: false } && Kuster is { Alive: false },
        _ => GhostState == BoilerGhostState.Dead
    };

    public bool Lost => Life <= 0;
    public bool Over => Stage != BoilerStage.Sandbox && (Won || Lost);

    /// <summary>Whether the lantern can currently fire light shapes (carried, lit, not relighting, not shaded).</summary>
    public bool CanCastLight => !LanternPlaced && LanternLit && !Relighting && !Shading;

    public BoilerFight(uint seed, BoilerStage stage = BoilerStage.LightBilliard)
    {
        Stage = stage;
        rng = seed * 0x9E3779B97F4A7C15UL + 1;

        StonePillars = new[]
        {
            Block(5.1, 6.6, 0.48),
            Block(10.5, 6.6, 0.44),
            Block(3.3, 2.2, 0.40),
            Block(11.6, 3.8, 0.40)
        };
        Coppers = new (Vector2d, double)[]
        {
            (new(8.0, 6.5), 0.35),
            (new(5.4, 2.8), 0.35),
            (new(9.6, 2.9), 0.75)
        };
        LowObstacles = new[]
        {
            new LowObstacle(1, LowBox(4.7, 4.6, 0.46, 0.19), 0.46),
            new LowObstacle(2, LowBox(9.2, 5.2, 0.46, 0.19), 0.46)
        };
        TallObstacles = StonePillars.Concat(Coppers.Select(c => Circle(c.At, c.Radius, 16))).ToArray();
        WalkObstacles = TallObstacles.Concat(LowObstacles.Select(l => l.Polygon)).ToArray();

        BrassPlates = new[]
        {
            new Segment2d(new Vector2d(11.8, 0.4), new Vector2d(13.7, 2.3)),
            new Segment2d(new Vector2d(0.4, 6.9), new Vector2d(2.1, 8.6))
        };
        Puddle = new Polygon2d(Enumerable.Range(0, 24).Select(i =>
            new Vector2d(6.8, 4.6) + new Vector2d(Math.Cos(i * Math.PI / 12) * 1.25, Math.Sin(i * Math.PI / 12) * 0.82) * (1 + 0.06 * Math.Sin(i * 2.6))));

        var outer = new Polygon2d(new Vector2d[] { new(0, 0), new(Width, 0), new(Width, Depth), new(0, Depth) });
        RoomHigh = new VigilLevelGeometry(outer, TallObstacles.Select((p, i) =>
            VigilLevelGeometry.CreateObstacle(i + 1, "pillar", ObstacleKind.SolidPillar, p.Vertices.ToArray())), HunterRadius);
        RoomLow = new VigilLevelGeometry(outer, WalkObstacles.Select((p, i) =>
            VigilLevelGeometry.CreateObstacle(i + 1, i < TallObstacles.Count ? "pillar" : "curb", ObstacleKind.SolidPillar, p.Vertices.ToArray())), HunterRadius);

        GhostBody = Blob(GhostRadius);
        FullGhostArea = GhostBody.Area;

        if (HasGhost)
        {
            Ghost = new Vector2d(10.5, 4.8);
            GhostState = BoilerGhostState.Drift;
        }
        else if (Stage == BoilerStage.Chaos)
        {
            // Stage 3: 1 moth and the armoured Küster
            Moth = new BoilerMoth { Position = new Vector2d(8.4, 7.6), LastLight = Hunter, Heading = -Math.PI / 2 };
            Kuster = new BoilerKuster { Position = new Vector2d(11.2, 4.5), Heading = Math.PI };
        }

        LanternPos = Hunter;
        LanternZ = LanternCarriedHeight;
        Look();
        UpdateShadows();
        PreviewLegs = LanternLit ? Trace(LanternPos, Aim) : Array.Empty<SlitLeg>();
    }

    public static Polygon2d Block(double x, double y, double half) => new(Enumerable.Range(0, 8)
        .Select(i => new Vector2d(x, y) + new Vector2d(Math.Cos((i + 0.5) * Math.PI / 4), Math.Sin((i + 0.5) * Math.PI / 4)) * half * 1.12));

    public static Polygon2d LowBox(double x, double y, double hx, double hy) => new(new Vector2d[]
    {
        new(x - hx, y - hy), new(x + hx, y - hy), new(x + hx, y + hy), new(x - hx, y + hy)
    });

    public static Polygon2d Circle(Vector2d at, double radius, int corners = Corners) => new(Enumerable.Range(0, corners)
        .Select(i => at + new Vector2d(Math.Cos(i * 2 * Math.PI / corners), Math.Sin(i * 2 * Math.PI / corners)) * radius));

    private static Polygon2d Blob(double radius) => new(Enumerable.Range(0, 28).Select(i =>
    {
        double a = i * Math.PI / 14, r = radius * (1 + 0.08 * Math.Sin(3 * a + 1.3) + (i % 2 == 0 ? 0.04 : -0.04));
        return new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
    }));

    public Polygon2d WorldGhostBody() => new(GhostBody.Vertices.Select(v => v + Ghost));
    public Polygon2d? WorldSplitBody() => SplitHalf == null ? null : new(SplitHalf.Body.Vertices.Select(v => v + SplitHalf.Position));

    public double Random()
    {
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        return (rng >> 11) * (1.0 / (1UL << 53));
    }

    private void Tell(BoilerEventKind kind, Vector2d at, double amount = 0, int extra = 0) =>
        Events.Add(new BoilerEvent(kind, at, amount, extra));

    /// <summary>For unit tests: place entities directly.</summary>
    internal void Put(Vector2d hunter, Vector2d? ghost = null, BoilerGhostState state = BoilerGhostState.Drift)
    {
        Hunter = hunter;
        if (!LanternPlaced) LanternPos = hunter;
        if (ghost is { } g)
        {
            Ghost = g;
            GhostState = state;
            GhostStateTime = 0;
        }
        Look();
        UpdateShadows();
        PreviewLegs = LanternLit ? Trace(LanternPos, Aim) : Array.Empty<SlitLeg>();
    }

    /// <summary>For unit tests: place Stage 3 moth and Küster directly.</summary>
    internal void PutChaos(Vector2d hunter, Vector2d? moth, Vector2d? kuster)
    {
        Hunter = hunter;
        if (!LanternPlaced) LanternPos = hunter;
        if (Moth != null && moth is { } m) Moth.Position = m;
        if (Kuster != null && kuster is { } k) Kuster.Position = k;
        Look();
        UpdateShadows();
    }

    private Vector2d lastLookLantern = new(-99, -99), lastLookHunter = new(-99, -99);
    private bool lastLookPlaced, lastLookLit;

    /// <summary>Two-height visibility: chest-height carried lantern shines over low curbs; floor lantern is blocked by low curbs and casts the hunter's body shadow.</summary>
    private void Look(bool force = false)
    {
        if (!force && lastLookLit == LanternLit && lastLookPlaced == LanternPlaced &&
            LanternPos.DistanceSquared(lastLookLantern) < 1e-8 &&
            (!LanternPlaced || Hunter.DistanceSquared(lastLookHunter) < 1e-8))
            return;
        (lastLookLantern, lastLookHunter, lastLookPlaced, lastLookLit) = (LanternPos, Hunter, LanternPlaced, LanternLit);

        if (!LanternLit)
        {
            Seen = Circle(LanternPos, 0.35, 16);
            HunterBodyShadow = null;
            return;
        }
        var geo = LanternPlaced ? RoomLow : RoomHigh;
        var seen = geo.SeenFrom(LanternPos);
        var basePoly = seen.Ok && seen.Polygon.VertexCount >= 3 ? seen.Polygon : geo.OuterBoundary;
        HunterBodyShadow = null;

        if (LanternPlaced)
        {
            var bodyShadow = CastCircleShadow(LanternPos, Hunter, HunterBodyShadowRadius, includeLow: true);
            if (bodyShadow != null)
            {
                HunterBodyShadow = bodyShadow;
                var diff = Clipper2Polygons.Difference(new[] { new GeneralPolygon2d(basePoly) }, new[] { new GeneralPolygon2d(bodyShadow) });
                if (diff.Ok && diff.Polygons.Count > 0)
                {
                    var keep = diff.Polygons.FirstOrDefault(p => p.Outer.Contains(LanternPos)) ?? diff.Polygons.MaxBy(p => p.Area)!;
                    basePoly = keep.Outer;
                }
            }
        }
        Seen = basePoly;
    }

    private bool BlocksLight(Vector2d p, bool includeLow)
    {
        if (p.x <= 0 || p.x >= Width || p.y <= 0 || p.y >= Depth) return true;
        var list = includeLow ? WalkObstacles : TallObstacles;
        for (int i = 0; i < list.Count; i++)
            if (list[i].Contains(p)) return true;
        return false;
    }

    public bool Stone(Vector2d p, double margin)
    {
        if (p.x < margin || p.x > Width - margin || p.y < margin || p.y > Depth - margin) return true;
        for (int i = 0; i < WalkObstacles.Count; i++)
            if (WalkObstacles[i].Contains(p) || (margin > 0 && WalkObstacles[i].DistanceSquared(p) < margin * margin)) return true;
        return false;
    }

    public bool TallStone(Vector2d p, double margin)
    {
        if (p.x < margin || p.x > Width - margin || p.y < margin || p.y > Depth - margin) return true;
        for (int i = 0; i < TallObstacles.Count; i++)
            if (TallObstacles[i].Contains(p) || (margin > 0 && TallObstacles[i].DistanceSquared(p) < margin * margin)) return true;
        return false;
    }

    private double Clearance(Vector2d p)
    {
        double least = Math.Min(Math.Min(p.x, Width - p.x), Math.Min(p.y, Depth - p.y));
        foreach (var o in WalkObstacles) least = Math.Min(least, Math.Sqrt(o.DistanceSquared(p)));
        return least;
    }

    private Vector2d Walked(Vector2d from, Vector2d step, double margin)
    {
        if (!Stone(from + step, margin)) return from + step;
        var x = from + new Vector2d(step.x, 0);
        if (step.x != 0 && !Stone(x, margin)) return x;
        var y = from + new Vector2d(0, step.y);
        if (step.y != 0 && !Stone(y, margin)) return y;
        foreach (double a in new[] { 0.7, -0.7, 1.35, -1.35 })
        {
            var side = from + new Vector2d(step.x * Math.Cos(a) - step.y * Math.Sin(a), step.x * Math.Sin(a) + step.y * Math.Cos(a));
            if (!Stone(side, margin)) return side;
        }
        return from;
    }

    /// <summary>Clear light sightline respecting two-height rules (low curbs only block when lantern sits on the floor).</summary>
    public bool ClearLight(Vector2d a, Vector2d b, bool? includeLowOverride = null)
    {
        bool incLow = includeLowOverride ?? LanternPlaced;
        var d = b - a;
        int n = Math.Max(1, (int)(d.Length / 0.12));
        var obs = incLow ? WalkObstacles : TallObstacles;
        for (int i = 1; i < n; i++)
        {
            var p = a + d * ((double)i / n);
            for (int k = 0; k < obs.Count; k++)
                if (obs[k].Contains(p)) return false;
        }
        return true;
    }

    /// <summary>Whether point p lies inside the hunter's active shutter shadow wedge or the hunter's floor body shadow.</summary>
    public bool Shaded(Vector2d p)
    {
        if (Shading && !LanternPlaced && LanternLit)
        {
            var d = p - LanternPos;
            double far = d.Length;
            if (far > 1e-6 && d.Dot(ShadowWay) / far >= Math.Cos(ShadowHalfAngle)) return true;
        }
        if (LanternPlaced && LanternLit && HunterBodyShadow != null && HunterBodyShadow.Contains(p))
            return true;
        return false;
    }

    /// <summary>Whether point p is lit by the lantern right now.</summary>
    public bool IsLit(Vector2d p) => LanternLit && !Shaded(p) && ClearLight(LanternPos, p);

    public Polygon2d ShadowWedge() => new(new[] { LanternPos }.Concat(Enumerable.Range(0, 13).Select(i =>
    {
        double a = Math.Atan2(ShadowWay.y, ShadowWay.x) - ShadowHalfAngle + i * ShadowHalfAngle / 6;
        return LanternPos + new Vector2d(Math.Cos(a), Math.Sin(a)) * ShadowReach;
    })));

    /// <summary>Casts a wall-reaching shadow polygon behind a body circle from a light lower than the body's head.</summary>
    public Polygon2d? CastCircleShadow(Vector2d light, Vector2d center, double radius, bool includeLow)
    {
        var d = center - light;
        double dist = d.Length;
        if (dist <= radius + 0.12 || !ClearLight(light, center, includeLow)) return null;
        double baseAngle = Math.Atan2(d.y, d.x);
        double half = Math.Asin(Math.Clamp(radius / dist, 0.05, 0.82));
        const int steps = 10;
        var nearPts = new List<Vector2d>(steps + 1);
        var farPts = new List<Vector2d>(steps + 1);
        for (int i = 0; i <= steps; i++)
        {
            double t = i / (double)steps;
            double a = baseAngle - half + 2 * half * t;
            var dir = new Vector2d(Math.Cos(a), Math.Sin(a));
            double hit = RayToStone(light, dir, 22.0, includeLow);
            double start = Math.Min(hit, dist + radius * 0.35);
            if (hit <= start + 0.05) hit = start + 0.05;
            nearPts.Add(light + dir * start);
            farPts.Add(light + dir * hit);
        }
        var verts = new List<Vector2d>(nearPts.Count + farPts.Count);
        verts.AddRange(nearPts);
        for (int i = farPts.Count - 1; i >= 0; i--) verts.Add(farPts[i]);
        var poly = new Polygon2d(verts);
        if (poly.SignedArea < 0) poly.Reverse();
        return poly.Area > 0.04 ? poly : null;
    }

    private double RayToStone(Vector2d from, Vector2d way, double maxDist, bool includeLow)
    {
        double near = maxDist;
        if (way.x > 1e-9) near = Math.Min(near, (Width - from.x) / way.x);
        else if (way.x < -1e-9) near = Math.Min(near, -from.x / way.x);
        if (way.y > 1e-9) near = Math.Min(near, (Depth - from.y) / way.y);
        else if (way.y < -1e-9) near = Math.Min(near, -from.y / way.y);
        var obs = includeLow ? WalkObstacles : TallObstacles;
        for (int o = 0; o < obs.Count; o++)
        {
            var ring = obs[o];
            for (int i = 0; i < ring.VertexCount; i++)
                near = Math.Min(near, Meets(from, way, ring[i], ring[(i + 1) % ring.VertexCount]));
        }
        return Math.Max(0, near);
    }

    /// <summary>All flat mirrors currently in the room: wall brass plates, planted blade, dropped Küster plates, and (on direct shots) the Küster's own front breastplate.</summary>
    public IEnumerable<(Segment2d Segment, int Kind)> Mirrors(bool includeKusterPlate)
    {
        foreach (var b in BrassPlates) yield return (b, 0);
        if (Blade is { } blade) yield return (blade, 1);
        foreach (var dp in DroppedPlates) yield return (dp.Mirror, 2);
        if (includeKusterPlate && Kuster is { Alive: true, Plates: > 0 } k)
            yield return (KusterChestMirror(k), 3);
    }

    public static Segment2d KusterChestMirror(BoilerKuster k)
    {
        var fwd = new Vector2d(Math.Cos(k.Heading), Math.Sin(k.Heading));
        var side = fwd.Perp * 0.56;
        var front = k.Position + fwd * 0.36;
        return new Segment2d(front - side, front + side);
    }

    private static double Cross(Vector2d a, Vector2d b) => a.x * b.y - a.y * b.x;

    private static double Meets(Vector2d from, Vector2d way, Vector2d a, Vector2d b)
    {
        var edge = b - a;
        double turn = Cross(way, edge);
        if (Math.Abs(turn) < 1e-12) return double.PositiveInfinity;
        double t = Cross(a - from, edge) / turn, u = Cross(a - from, way) / turn;
        return t > 1e-6 && u >= 0 && u <= 1 ? t : double.PositiveInfinity;
    }

    private static double MeetsCircle(Vector2d from, Vector2d way, Vector2d centre, double radius)
    {
        var d = from - centre;
        double half = d.Dot(way), under = half * half - (d.LengthSquared - radius * radius);
        if (under < 0) return double.PositiveInfinity;
        double t = -half - Math.Sqrt(under);
        return t > 1e-6 ? t : double.PositiveInfinity;
    }

    private static Vector2d Off(Vector2d way, Segment2d mirror)
    {
        var along = (mirror.P1 - mirror.P0).Normalized;
        return along * (2 * way.Dot(along)) - way;
    }

    /// <summary>Traces one optical ray from the lantern through up to two bounces (flat mirrors, round copper, and on direct shots the Küster's breastplate).</summary>
    public List<SlitLeg> Trace(Vector2d from, Vector2d way, double rangeBonus = 0, bool recordHotspots = false)
    {
        var legs = new List<SlitLeg>();
        double left = SlitRange + rangeBonus;
        bool weak = false;
        bool fromKuster = false;
        bool incLow = LanternPlaced;
        for (int bounce = 0; bounce <= Bounces && left > 1e-6; bounce++)
        {
            double near = left;
            Vector2d? on = null;
            bool spreads = false;
            int hitKind = -1;
            if (way.x > 1e-9) near = Math.Min(near, (Width - from.x) / way.x);
            else if (way.x < -1e-9) near = Math.Min(near, -from.x / way.x);
            if (way.y > 1e-9) near = Math.Min(near, (Depth - from.y) / way.y);
            else if (way.y < -1e-9) near = Math.Min(near, -from.y / way.y);

            foreach (var pillar in StonePillars)
                for (int i = 0; i < pillar.VertexCount; i++)
                    near = Math.Min(near, Meets(from, way, pillar[i], pillar[(i + 1) % pillar.VertexCount]));
            if (incLow)
                foreach (var low in LowObstacles)
                    for (int i = 0; i < low.Polygon.VertexCount; i++)
                        near = Math.Min(near, Meets(from, way, low.Polygon[i], low.Polygon[(i + 1) % low.Polygon.VertexCount]));

            // Direct 0-bounce slits from the front always reflect off the Küster's polished breastplate; 1+ bounce cuts or strips it!
            bool reflectKuster = bounce == 0 && Kuster is { Alive: true, Plates: > 0 };
            foreach (var (mirror, kind) in Mirrors(reflectKuster))
            {
                double t = Meets(from, way, mirror.P0, mirror.P1);
                if (t >= near) continue;
                if (kind == 3 && Kuster != null)
                {
                    var fwd = new Vector2d(Math.Cos(Kuster.Heading), Math.Sin(Kuster.Heading));
                    // Only front half reflects cleanly; shots from behind bypass the breastplate
                    if (way.Dot(fwd) > -0.20) continue;
                }
                (near, on, spreads, hitKind) = (t, Off(way, mirror), false, kind);
            }
            foreach (var copper in Coppers)
            {
                double t = MeetsCircle(from, way, copper.At, copper.Radius);
                if (t >= near) continue;
                var normal = (from + way * t - copper.At).Normalized;
                (near, on, spreads, hitKind) = (t, way - normal * (2 * way.Dot(normal)), true, 4);
            }

            var to = from + way * near;
            bool hot = bounce >= 2;
            legs.Add(new SlitLeg(from, to, weak && !hot, bounce, hot, fromKuster));
            if (on is not { } turned) break;

            if (recordHotspots && hitKind is 0 or 1 or 2 or 3 or 4)
            {
                AddHotspot(to, onKuster: hitKind == 3);
                if (hitKind == 3)
                {
                    Tell(BoilerEventKind.KusterReflected, to);
                    FriendlyFireEvents++;
                }
            }

            left -= near;
            if (spreads && !weak && bounce < 1) left = Math.Min(left, FanReach);
            weak |= spreads;
            fromKuster = hitKind == 3;
            (from, way) = (to, turned.Normalized);
        }
        return legs;
    }

    /// <summary>Lazy preview rays for the 3D dust-beam glint, computed only when the renderer draws.</summary>
    public IReadOnlyList<SlitLeg> AimPreview(Vector2d aimAt)
    {
        if (!LanternLit || Shading || Relighting) return Array.Empty<SlitLeg>();
        var d = aimAt - LanternPos;
        var dir = d.Length > 1e-6 ? d.Normalized : Aim;
        return Trace(LanternPos, dir);
    }

    private void AddHotspot(Vector2d at, bool onKuster)
    {
        Hotspots.RemoveAll(h => h.OnKuster == onKuster && (onKuster || h.At.Distance(at) < 0.7));
        Hotspots.Add(new LightHotspot { At = at, Life = onKuster ? 2.4 : 1.8, OnKuster = onKuster });
        if (onKuster && Moth is { Alive: true, State: BoilerMothState.Orbit })
            Moth.Cooldown = Math.Min(Moth.Cooldown, 0.20);
    }

    public IReadOnlyList<SlitPatch> SlitLight(Vector2d from, Vector2d way, double widthScale = 1.0, double rangeBonus = 0)
    {
        double w = SlitWidth * widthScale;
        var rays = Enumerable.Range(0, Rays)
            .Select(i => Trace(from + way.Perp * w * (i / (double)(Rays - 1) - 0.5), way, rangeBonus))
            .ToList();
        var light = new List<SlitPatch>();
        var stone = (LanternPlaced ? WalkObstacles : TallObstacles).Select(p => new GeneralPolygon2d(p)).ToList();

        for (int turn = 0; turn <= Bounces; turn++)
        {
            var strips = new List<(Polygon2d Strip, bool Weak, bool Hot, bool FromKuster)>();
            for (int i = 0; i + 1 < Rays; i++)
            {
                if (rays[i].Count <= turn || rays[i + 1].Count <= turn) continue;
                SlitLeg a = rays[i][turn], b = rays[i + 1][turn];
                if (turn > 0 && new Segment2d(a.From, a.To).DistanceSquared(b.To) > Gap * Gap && new Segment2d(b.From, b.To).DistanceSquared(a.To) > Gap * Gap) continue;
                Polygon2d strip;
                if (a.Hot || b.Hot)
                {
                    // 2-bounce white-hot beam widens by HotWidthScale
                    var mid0 = (a.From + b.From) * 0.5;
                    var mid1 = (a.To + b.To) * 0.5;
                    strip = new Polygon2d(new[]
                    {
                        mid0 + (a.From - mid0) * HotWidthScale,
                        mid1 + (a.To - mid1) * HotWidthScale,
                        mid1 + (b.To - mid1) * HotWidthScale,
                        mid0 + (b.From - mid0) * HotWidthScale
                    });
                }
                else strip = new Polygon2d(new[] { a.From, a.To, b.To, b.From });

                if (strip.Area < 1e-6) continue;
                if (strip.SignedArea < 0) strip.Reverse();
                strips.Add((strip, (a.Weak || b.Weak) && !a.Hot && !b.Hot, a.Hot || b.Hot, a.FromKuster || b.FromKuster));
            }
            foreach (var group in strips.GroupBy(x => (x.Weak, x.Hot, x.FromKuster)))
            {
                var joined = Clipper2Polygons.Union(group.Select(x => new GeneralPolygon2d(x.Strip)).ToList(), null).Polygons;
                var kept = turn == 0
                    ? Clipper2Polygons.Intersection(joined, new[] { new GeneralPolygon2d(Seen) }).Polygons
                    : Clipper2Polygons.Difference(joined, stone).Polygons;
                light.AddRange(kept.Select(s => new SlitPatch(s, group.Key.Weak, turn, group.Key.Hot, group.Key.FromKuster)));
            }
        }
        return light;
    }

    private bool Wet(IEnumerable<GeneralPolygon2d> light) =>
        Clipper2Polygons.Intersection(light, new[] { new GeneralPolygon2d(Puddle) }).Polygons.Sum(p => p.Outer.Area) > 0.03;

    public IReadOnlyList<GeneralPolygon2d> RingLight(Vector2d at)
    {
        if (!LanternLit) return Array.Empty<GeneralPolygon2d>();
        var band = new GeneralPolygon2d(Circle(at, RingRadius));
        var hole = Circle(at, RingRadius - RingBand);
        hole.Reverse();
        band.AddHole(hole, false, false);
        return Clipper2Polygons.Intersection(new[] { band }, new[] { new GeneralPolygon2d(Seen) }).Polygons;
    }

    public GeneralPolygon2d? CageOf(IReadOnlyList<GeneralPolygon2d> light, Vector2d at, Vector2d from)
    {
        const double Out = RingRadius + 0.5;
        if ((from - at).Length > RingRadius - RingBand) return null;
        var walls = light.Concat(WalkObstacles.Select(p => new GeneralPolygon2d(p))).ToList();
        foreach (var w in outerWalls) walls.Add(w);
        var free = Clipper2Polygons.Difference(new[] { new GeneralPolygon2d(Circle(at, Out)) }, walls).Polygons;
        foreach (var part in free)
        {
            if (!part.Contains(from)) continue;
            foreach (var v in part.Outer.Vertices)
                if ((v - at).Length > Out - 0.05) return null;
            return part;
        }
        return null;
    }

    private bool InRingLight(Vector2d p) => RingLeft > 0 && Ring.Any(r => r.Contains(p));

    // ---------------------------------------------------------------- main tick

    public void Step(in BoilerInput input)
    {
        Events.Clear();
        if (Hold > 0)
        {
            Hold--;
            return;
        }
        if (Over)
        {
            if (Won && HasGhost) GhostStateTime += Dt;
            Balls.Clear();
            return;
        }

        Time += Dt;
        hurtRest = Math.Max(0, hurtRest - Dt);
        sabreRest = Math.Max(0, sabreRest - Dt);
        SabreSwingLeft = Math.Max(0, SabreSwingLeft - Dt);
        overheatLock = Math.Max(0, overheatLock - Dt);
        ShadowSeveredLeft = Math.Max(0, ShadowSeveredLeft - Dt);

        for (int i = Hotspots.Count - 1; i >= 0; i--)
        {
            Hotspots[i].Life -= Dt;
            if (Hotspots[i].OnKuster && Kuster is { Alive: true }) Hotspots[i].At = Kuster.Position;
            if (Hotspots[i].Life <= 0) Hotspots.RemoveAt(i);
        }

        var to = input.Aim - Hunter;
        if (to.Length > 1e-6) Aim = to.Normalized;

        // 1. Lantern Q handling (walk to it to pick up; 1.0 s striking sparks if snuffed)
        StepLanternTool(input);

        // 2. Shutter shield & pressure kettle (Space) — only while carrying a lit, non-relighting lantern
        bool canShade = !LanternPlaced && LanternLit && !Relighting && overheatLock <= 0;
        bool wasShading = Shading;
        Shading = canShade && input.Shadow;
        if (Shading)
        {
            ShadowWay = Aim;
            shadeHoldTime += Dt;
            Pressure = Math.Clamp(shadeHoldTime / PressureFullTime, 0, 1);
            pressureKeepLeft = PressureKeepTime;
            if (shadeHoldTime >= PressureOverheatTime)
            {
                // Held too greedily: vents an uncontrolled burst that reveals the hunter
                Shading = false;
                shadeHoldTime = 0;
                Pressure = 0;
                pressureKeepLeft = 0;
                overheatLock = 0.65;
                AddHotspot(LanternPos, onKuster: false);
                Tell(BoilerEventKind.PressureBurst, LanternPos);
            }
        }
        else
        {
            if (wasShading && shadeHoldTime > 0.25) pressureKeepLeft = PressureKeepTime;
            shadeHoldTime = 0;
            if (pressureKeepLeft > 0)
            {
                pressureKeepLeft -= Dt;
                if (pressureKeepLeft <= 0) Pressure = 0;
            }
        }

        // 3. Movement
        var walk = input.Walk;
        if (walk.Length > 1) walk = walk.Normalized;
        double speed = HunterSpeed * (Shading ? ShadowSlow : Relighting ? RelightSlow : 1.0);
        var was = Hunter;
        if (walk.Length > 1e-6) Hunter = Walked(Hunter, walk * speed * Dt, HunterRadius);
        HunterVelocity = (Hunter - was) / Dt;
        if (!LanternPlaced)
        {
            LanternPos = Hunter;
            LanternZ = LanternCarriedHeight;
        }

        // 4. Blade E handling (plant as mirror OR pin an enemy's wall-reaching shadow)
        StepBladeTool(input);

        // 5. Refresh two-height visibility & floor shadows
        Look();
        UpdateShadows();

        // 6. Slit / Sabre / Ring casting
        StepCasting(input);

        // 7. Projectiles & enemies
        if (!Over) StepBalls();
        if (!Over && HasGhost) StepGhost();
        if (!Over && Stage == BoilerStage.Chaos) StepChaos();

        // 8. Refresh shadows if entities moved (Look is cached if lantern/hunter did not move)
        Look();
        if (Stage >= BoilerStage.ShadowPin) UpdateShadows();
    }

    private void StepLanternTool(in BoilerInput input)
    {
        if (LanternPlaced && !LanternFlying && LanternLit) lanternFloorTime += Dt;
        else lanternFloorTime = 0;

        // Flying thrown lantern
        if (lanternAirTime > 0)
        {
            lanternAirTime = Math.Max(0, lanternAirTime - Dt);
            var next = LanternPos + lanternVel * Dt;
            if (Stone(next, 0.22))
            {
                lanternAirTime = 0;
                lanternVel = Vector2d.Zero;
            }
            else LanternPos = next;
            double u = lanternAirTotal > 0 ? 1 - lanternAirTime / lanternAirTotal : 1;
            LanternZ = LanternFloorHeight + Math.Sin(u * Math.PI) * 0.72 + (1 - u) * (LanternCarriedHeight - LanternFloorHeight);
            if (lanternAirTime <= 0)
            {
                LanternZ = LanternFloorHeight;
                lanternFloorTime = 0;
                Tell(BoilerEventKind.LanternClink, LanternPos);
            }
        }

        // 1.0 s striking sparks relight timer
        if (RelightLeft > 0)
        {
            RelightLeft -= Dt;
            sparkTick -= Dt;
            if (sparkTick <= 0 && RelightLeft > 0.05)
            {
                sparkTick = 0.20;
                Tell(BoilerEventKind.LanternSpark, Hunter);
            }
            if (RelightLeft <= 0)
            {
                RelightLeft = 0;
                LanternLit = true;
                Tell(BoilerEventKind.LanternRelit, Hunter);
            }
        }

        // Q key press / hold-release
        if (input.Lantern)
        {
            if (!lanternKeyHeld)
            {
                lanternKeyHeld = true;
                lanternHoldTime = 0;
                lanternPickedOnPress = false;
                if (LanternPlaced && !LanternFlying)
                {
                    // Must walk to the placed lantern to get it back!
                    if (Hunter.Distance(LanternPos) <= PickUpRange)
                    {
                        LanternPlaced = false;
                        lanternPickedOnPress = true;
                        lanternFloorTime = 0;
                        LanternPos = Hunter;
                        LanternZ = LanternCarriedHeight;
                        Tell(BoilerEventKind.LanternPickedUp, Hunter);
                        if (!LanternLit)
                        {
                            RelightLeft = LanternRelightTime;
                            sparkTick = 0.05;
                            Tell(BoilerEventKind.LanternSpark, Hunter);
                        }
                    }
                }
            }
            else if (!LanternPlaced && !lanternPickedOnPress)
            {
                lanternHoldTime += Dt;
            }
        }
        else if (lanternKeyHeld)
        {
            lanternKeyHeld = false;
            if (!LanternPlaced && !Relighting && !lanternPickedOnPress)
            {
                Shading = false;
                Charging = 0;
                lanternFloorTime = 0;
                if (lanternHoldTime < 0.12)
                {
                    // Gentle drop right ahead
                    var spot = Hunter + Aim * LanternDropDist;
                    if (Stone(spot, 0.22)) spot = Hunter;
                    LanternPlaced = true;
                    LanternPos = spot;
                    LanternZ = LanternFloorHeight;
                    Tell(BoilerEventKind.LanternDropped, spot);
                }
                else
                {
                    // Toss up to LanternMaxThrow (full throw at 0.36 s total hold)
                    double power = Math.Clamp((lanternHoldTime - 0.12) / 0.24, 0.25, 1.0);
                    double dist = 1.3 + (LanternMaxThrow - 1.3) * power;
                    LanternPlaced = true;
                    LanternPos = Hunter + Aim * 0.25;
                    if (Stone(LanternPos, 0.20)) LanternPos = Hunter;
                    lanternVel = Aim * LanternThrowSpeed;
                    lanternAirTotal = dist / LanternThrowSpeed;
                    lanternAirTime = lanternAirTotal;
                    Tell(BoilerEventKind.LanternThrown, LanternPos, dist);
                }
            }
            lanternPickedOnPress = false;
            lanternHoldTime = 0;
        }
    }

    /// <summary>Snuffs the placed lantern (called when the ghost, moth, or Küster reaches it).</summary>
    internal void SnuffLantern(Vector2d at)
    {
        if (!LanternLit) return;
        LanternLit = false;
        Charging = 0;
        Shading = false;
        Pressure = 0;
        LanternSnuffs++;
        ReleasePin(dislodgeBlade: false, at);
        Tell(BoilerEventKind.LanternSnuffed, at);
    }

    private void StepBladeTool(in BoilerInput input)
    {
        if (input.Blade && !bladeKeyHeld)
        {
            if (Blade is { } blade)
            {
                if ((blade.Center - Hunter).Length <= PickUpRange + BladeLength * 0.45)
                {
                    Blade = null;
                    ReleasePin(dislodgeBlade: false, Hunter);
                    Tell(BoilerEventKind.BladeTaken, Hunter);
                }
            }
            else
            {
                var centre = Hunter + Aim * 0.60;
                if (!Stone(centre, 0.12))
                {
                    var side = Aim.Perp * (BladeLength / 2);
                    Blade = new Segment2d(centre - side, centre + side);
                    Tell(BoilerEventKind.BladePlanted, centre);
                    TryPinShadowAt(centre);
                }
            }
        }
        bladeKeyHeld = input.Blade;
    }

    private void StepCasting(in BoilerInput input)
    {
        slitRest = Math.Max(0, slitRest - Dt);

        // When carrying a lit lantern, LMB fires the slit.
        // When the lantern is placed or extinguished (and the hunter still holds the blade), LMB swings the sabre physically!
        bool slitPressed = input.Slit && !slitKeyHeld;
        slitKeyHeld = input.Slit;

        if (Shading || LanternPlaced || !LanternLit || Relighting)
        {
            Charging = 0;
            if (slitPressed && Blade == null && sabreRest <= 0 && !Relighting)
                SwingSabre();
        }
        else if (slitPressed && Charging <= 0 && slitRest <= 0)
        {
            Charging = SlitCharge;
            SlitWay = Aim;
            SlitFrom = LanternPos;
            SlitChargePower = Pressure;
            Pressure = 0;
            pressureKeepLeft = 0;
            double wScale = (1.0 + 0.35 * SlitChargePower) * (Pin is { Target: 0 } ? 1.85 : 1.0);
            double rBonus = 3.5 * SlitChargePower;
            SlitLegs = Trace(SlitFrom, SlitWay, rBonus);
            SlitShape = SlitLight(SlitFrom, SlitWay, wScale, rBonus);
            SlitWets = Wet(SlitShape.Select(p => p.Shape));
            Tell(BoilerEventKind.SlitCharged, SlitFrom, SlitChargePower);
            if (HasGhost) GhostSlipCheck();
        }

        if (Charging > 0)
        {
            Charging -= Dt;
            if (Charging <= 0) BurnSlit();
        }

        // Right mouse: cast Light Ring
        if (input.Ring && !ringKeyHeld && CanCastLight && Oil >= RingOil)
        {
            var d = input.Aim - Hunter;
            RingAt = d.Length > RingThrow ? Hunter + d.Normalized * RingThrow : input.Aim;
            Ring = RingLight(RingAt);
            RingLeft = RingLife;
            Oil -= RingOil;
            Tell(BoilerEventKind.RingCast, RingAt);
            if (HasGhost && GhostState != BoilerGhostState.Dead)
            {
                Cage = CageOf(Ring, RingAt, Ghost);
                if (Cage != null)
                {
                    Tell(BoilerEventKind.Caught, Ghost);
                    if (GhostState == BoilerGhostState.Lunge) EnterGhost(BoilerGhostState.Reel);
                    ghostNextAttack = 0.90;
                }
            }
        }
        ringKeyHeld = input.Ring;

        if (!input.Ring && RingLeft <= 0 && LanternLit && !LanternPlaced)
            Oil = Math.Min(1.0, Oil + OilPerSecond * Dt);
        if (RingLeft > 0 && (RingLeft -= Dt) <= 0)
        {
            Ring = Array.Empty<GeneralPolygon2d>();
            if (Cage != null) Tell(BoilerEventKind.Freed, Ghost);
            Cage = null;
        }
    }

    private void SwingSabre()
    {
        sabreRest = SabreRest;
        SabreSwingLeft = 0.22;
        SabreSwingDir = Aim;
        Tell(BoilerEventKind.SabreCut, Hunter + Aim * 0.85);

        // 1. Cut through a pinned shadow tether between ghost and blade
        if (Pin != null && Blade is { } blade)
        {
            var targetPos = Pin.Target == 0 ? Ghost : Kuster?.Position ?? Ghost;
            var seg = new Segment2d(targetPos, blade.Center);
            var hitPoint = Hunter + Aim * Math.Clamp((seg.Center - Hunter).Length, 0.3, SabreReach);
            if (seg.DistanceSquared(hitPoint) < 0.65 * 0.65)
            {
                ShadowSeveredLeft = 2.6;
                ReleasePin(dislodgeBlade: false, hitPoint);
                Tell(BoilerEventKind.ShadowSevered, hitPoint);
                if (HasGhost && GhostState != BoilerGhostState.Dead) EnterGhost(BoilerGhostState.Reel);
            }
        }

        // 2. Stage 3: finish downed moth, sever stuck Küster pole, or strip exposed Küster armour/light
        if (Stage == BoilerStage.Chaos)
            SabreHitChaos();

        // 3. Stage 1 & 2: close sabre slash clips a stunned/pinned/reeling ghost
        if (HasGhost && GhostState is BoilerGhostState.Reel && Hunter.Distance(Ghost) <= SabreReach + GhostReach)
        {
            var dir = (Ghost - Hunter).Normalized;
            if (dir.Dot(Aim) >= SabreArcCos)
            {
                var patch = new GeneralPolygon2d(Circle(Hunter + Aim * Math.Min(SabreReach, Hunter.Distance(Ghost)), 0.45, 12));
                TakeGhost(new[] { patch }, 0.75, hot: false);
            }
        }
    }

    private void BurnSlit()
    {
        slitRest = SlitRest;
        SlitsFired++;
        // Record reflection hotspots on mirrors/copper/Küster for the laser-pointer moth
        Trace(SlitFrom, SlitWay, 3.5 * SlitChargePower, recordHotspots: true);
        Tell(BoilerEventKind.SlitBurns, SlitFrom);

        foreach (var ball in Balls) TurnBallWithSlit(ball);
        if (SlitShape.Count == 0) return;

        bool anyHot = SlitShape.Any(p => p.Hot);
        if (anyHot) Tell(BoilerEventKind.SlitHot, SlitLegs.LastOrDefault().To);

        if (HasGhost && GhostState != BoilerGhostState.Dead)
            ApplySlitToGhost();

        if (Stage == BoilerStage.Chaos)
            ApplySlitToChaos();
    }

    private void TurnBallWithSlit(BoilerBall ball)
    {
        foreach (var leg in SlitLegs)
        {
            var d = leg.To - leg.From;
            if (d.Length < 1e-6) continue;
            if (new Segment2d(leg.From, leg.To).DistanceSquared(ball.At) > Math.Pow(BallRadius + SlitWidth * 1.3, 2)) continue;
            ball.Frozen = false;
            ball.Velocity = d.Normalized * TurnedSpeed;
            ball.Turned = true;
            ball.Age = 0;
            Tell(BoilerEventKind.TurnedBack, ball.At);
            return;
        }
    }

    private void StepBalls()
    {
        for (int i = Balls.Count - 1; i >= 0; i--)
        {
            var ball = Balls[i];
            // Inside the hunter's shutter shadow wedge: freeze in mid-air instead of deleting!
            if (!ball.Turned && Shaded(ball.At))
            {
                if (!ball.Frozen)
                {
                    ball.Frozen = true;
                    Tell(BoilerEventKind.BallFrozen, ball.At);
                }
                continue;
            }
            if (ball.Frozen)
            {
                ball.Frozen = false;
                Tell(BoilerEventKind.BallReleased, ball.At);
            }

            ball.Age += Dt;
            bool gone = ball.Age > 6.5;
            var step = ball.Velocity * Dt;
            double length = step.Length;
            if (length > 1e-9)
            {
                foreach (var (mirror, _) in Mirrors(includeKusterPlate: true))
                {
                    if (Meets(ball.At, step / length, mirror.P0, mirror.P1) > length) continue;
                    ball.Velocity = Off(ball.Velocity, mirror);
                    ball.Turned = true;
                    step = ball.Velocity * Dt;
                    Tell(BoilerEventKind.Bounced, ball.At);
                    break;
                }
            }
            ball.At += step;
            foreach (var copper in Coppers)
            {
                var from = ball.At - copper.At;
                if (from.Length > copper.Radius + 0.02 || ball.Velocity.Dot(from) >= 0) continue;
                var normal = from.Normalized;
                ball.Velocity -= normal * (2 * ball.Velocity.Dot(normal));
                ball.At = copper.At + normal * (copper.Radius + 0.03);
                ball.Turned = true;
                Tell(BoilerEventKind.Bounced, ball.At);
            }

            if (TallStone(ball.At, 0)) gone = true;
            else if (ball.Turned && HasGhost && GhostState != BoilerGhostState.Dead && (ball.At - Ghost).Length < GhostReach + BallRadius)
            {
                gone = true;
                Tell(BoilerEventKind.Bitten, ball.At);
                TakeGhost(new[] { new GeneralPolygon2d(Circle(ball.At, BiteRadius, 16)) }, 1.0, hot: false);
                if (GhostState != BoilerGhostState.Dead) EnterGhost(BoilerGhostState.Reel);
            }
            else if ((ball.At - Hunter).Length < HunterRadius + BallRadius)
            {
                gone = true;
                HurtHunter();
            }

            if (gone) Balls.RemoveAt(i);
            if (Over) return;
        }
    }

    private void HurtHunter()
    {
        if (hurtRest > 0) return;
        hurtRest = 1.0;
        if (!Mercy && Stage != BoilerStage.Sandbox) Life--;
        Tell(BoilerEventKind.Hurt, Hunter);
        if (Life <= 0) Tell(BoilerEventKind.Lost, Hunter);
    }

    public static Vector2d Middle(Polygon2d p)
    {
        double area = 0;
        var sum = Vector2d.Zero;
        for (int i = 0; i < p.VertexCount; i++)
        {
            Vector2d a = p[i] - p[0], b = p[(i + 1) % p.VertexCount] - p[0];
            double cross = a.x * b.y - a.y * b.x;
            area += cross;
            sum += (a + b) * cross;
        }
        return Math.Abs(area) < 1e-12 ? p[0] : p[0] + sum / (3 * area);
    }
}
