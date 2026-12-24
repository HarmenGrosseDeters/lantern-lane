using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Shutter;

/// <summary>What the player holds down or presses in one step. Aim is the place the mouse points at.</summary>
public readonly record struct ShutterInput(Vector2d Walk, Vector2d Aim, bool Slit, bool Ring, bool Shadow, bool Blade = false);

/// <summary>A ball of the ghost's own pale light. Turned by the slit or off something shiny, it bites the ghost.</summary>
public sealed class ShutterBall
{
    public Vector2d At, Velocity;
    public bool Turned;
    public double Age;
}

public enum ShutterGhostState { Drift, Gather, Lunge, Reel, Inhale, Dead, Hurl }

public enum ShutterEventKind { SlitBurns, Cut, Slip, RingCast, Caught, Freed, ShadowBroke, Wail, Hurt, Blocked, Won, Lost, Planted, Taken, Thrown, TurnedBack, Bounced, Swallowed, Bitten, Banked }

public readonly record struct ShutterEvent(ShutterEventKind Kind, Vector2d At, double Amount = 0);

/// <summary>
/// One ghost in one room, fought with the shape of the lantern's light and nothing else. The slit burns away exactly the part of the
/// ghost it covers, a ring of light holds it while the ring is closed, and it cannot enter the wedge of shadow. All light starts at
/// the lantern, so pillars cut into every shape and the place where the hunter stands matters.
/// </summary>
public sealed class ShutterFight
{
    /// <summary>A stretch of the slit's light. Weak light (off something round or out of water) burns less.</summary>
    public readonly record struct Leg(Vector2d From, Vector2d To, bool Weak);
    public const double Dt = 1.0 / 60;
    public const double HalfWidth = 7, HalfHeight = 4.5;
    public const double HunterRadius = 0.28, HunterSpeed = 3.4, ShadowSlow = 0.6;
    public const int Lives = 3;
    public const double SlitWidth = 0.16, SlitReach = 9, SlitCharge = 0.28, SlitRest = 0.8;
    public const double RingRadius = 1.5, RingBand = 0.28, RingLife = 3.6, RingThrow = 4.5, RingOil = 0.7, OilPerSecond = 0.12;
    public const double ShadowHalfAngle = 40 * Math.PI / 180, ShadowReach = 9;
    public const double GhostRadius = 0.85, LastShare = 0.15, Kept = 0.45, WaryShare = 0.55, HealPerSecond = 0.018;
    public const double GatherTime = 0.85, LungeSpeed = 12, LungeLength = 6, ReelTime = 1.5, InhaleTime = 1.1, WailReach = 7;

    public const double SlitRange = 16, BladeLength = 1.4, PickUp = 0.8, HurlTime = 0.8, BallSpeed = 2.8, TurnedSpeed = 8, BallRadius = 0.22, BiteRadius = 0.8;
    public const int Bounces = 2, Rays = 33;
    /// <summary>How far light still burns once a round thing has fanned it out.</summary>
    public const double FanReach = 5;
    /// <summary>Two rays further apart than this at both ends have nothing between them that is known to be lit.</summary>
    private const double Gap = 0.4;
    /// <summary>What weak light takes, of what the strong would.</summary>
    public const double WeakShare = 0.5;

    private const int Corners = 48;

    /// <summary>The flat brass plate that leans against the far wall: it keeps the shape of the light.</summary>
    public Segment2d Plate { get; init; } = new(new Vector2d(4.8, -4.3), new Vector2d(6.8, -2.3));
    /// <summary>Round copper: two pipes and the kettle. They stand like pillars, and they spread the light that meets them.</summary>
    public IReadOnlyList<(Vector2d At, double Radius)> Coppers { get; }
    /// <summary>Water on the floor: light that crosses it is thrown up and burns a little whatever floats over it.</summary>
    public Polygon2d Puddle { get; init; } = new(Enumerable.Range(0, 24).Select(i =>
        new Vector2d(-0.2, 0.1) + new Vector2d(Math.Cos(i * Math.PI / 12) * 1.3, Math.Sin(i * Math.PI / 12) * 0.85) * (1 + 0.07 * Math.Sin(i * 2.6))));
    /// <summary>The hunter's blade where it stands in the floor; null while the hunter carries it.</summary>
    public Segment2d? Blade { get; private set; }
    public List<ShutterBall> Balls { get; } = new();
    public bool Throws { get; set; } = true;
    /// <summary>Off in the first lessons: then the brass, the copper and the water are only there to be looked at.</summary>
    public bool Shines { get; set; } = true;
    private bool bladeHeld;

    public VigilLevelGeometry Room { get; }
    public IReadOnlyList<Polygon2d> Pillars { get; }

    public Vector2d Hunter { get; private set; } = new(-4.5, 0);
    public int Life { get; private set; } = Lives;
    public double Oil { get; private set; } = 1;
    public Polygon2d Seen { get; private set; } = null!;
    public Vector2d Aim { get; private set; } = new(1, 0);

    public bool Shading { get; private set; }
    public Vector2d ShadowWay { get; private set; } = new(1, 0);

    /// <summary>Seconds until the slit burns; 0 when none is charging.</summary>
    public double Charging { get; private set; }
    public Vector2d SlitFrom { get; private set; }
    public Vector2d SlitWay { get; private set; }
    /// <summary>The light of the slit that is forming or has just burnt.</summary>
    public IReadOnlyList<(GeneralPolygon2d Shape, bool Weak, int Turn)> SlitShape { get; private set; } = Array.Empty<(GeneralPolygon2d, bool, int)>();
    private double slitRest, rounded;

    public IReadOnlyList<GeneralPolygon2d> Ring { get; private set; } = Array.Empty<GeneralPolygon2d>();
    public Vector2d RingAt { get; private set; }
    public double RingLeft { get; private set; }
    /// <summary>Where the ghost can go while the ring closes around it; null when it is free.</summary>
    public GeneralPolygon2d? Cage { get; private set; }
    public bool Held => Cage != null;
    /// <summary>Badly cut, the ghost stops throwing itself at the hunter: it keeps away, cries from afar and slides out of every line.</summary>
    public bool Wary => !Mercy && Share < WaryShare;

    public ShutterGhostState State { get; private set; } = ShutterGhostState.Drift;
    public double StateTime { get; private set; }
    public Vector2d Ghost { get; private set; } = new(3.5, 0.5);
    /// <summary>The ghost's outline around <see cref="Ghost"/>.</summary>
    public Polygon2d Body { get; private set; } = null!;
    public double FullArea { get; }
    public double Share => (settle > 0 ? rounded : Body.Area) / FullArea;
    public Vector2d LungeWay { get; private set; }

    public bool Over => Life <= 0 || State == ShutterGhostState.Dead;
    public bool Won => State == ShutterGhostState.Dead;
    public double Time { get; private set; }
    public List<ShutterEvent> Events { get; } = new();

    /// <summary>What a lesson leaves out: a ghost that stands, does not slip, or does not attack.</summary>
    public bool Stands { get; set; }
    public bool Slips { get; set; } = true;
    public bool Lunges { get; set; } = true;
    public bool Wails { get; set; } = true;
    public bool Mercy { get; set; }

    private static readonly GeneralPolygon2d[] outerWalls =
    {
        Slab(-HalfWidth - 3, -HalfHeight - 3, -HalfWidth, HalfHeight + 3), Slab(HalfWidth, -HalfHeight - 3, HalfWidth + 3, HalfHeight + 3),
        Slab(-HalfWidth, -HalfHeight - 3, HalfWidth, -HalfHeight), Slab(-HalfWidth, HalfHeight, HalfWidth, HalfHeight + 3)
    };

    private static GeneralPolygon2d Slab(double x0, double y0, double x1, double y1) =>
        new(new Polygon2d(new Vector2d[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }));

    private ulong rng;
    private double nextAttack = 2.5, lunged, slipFor, settle, turn = 1, turnFor, hurtRest;
    private Vector2d slipWay;
    private int attacks;
    private Vector2d pace;
    private bool slitHeld, ringHeld;

    public ShutterFight(uint seed, IReadOnlyList<Polygon2d>? pillars = null, IReadOnlyList<(Vector2d At, double Radius)>? coppers = null)
    {
        // a room set up by hand for a test has only what it is given
        Coppers = coppers ?? (pillars != null ? Array.Empty<(Vector2d, double)>() : new (Vector2d, double)[] { (new(1.0, 1.9), 0.35), (new(-1.6, -1.6), 0.35), (new(2.6, -1.5), 0.75) });
        if (pillars != null) Puddle = new Polygon2d(new Vector2d[] { new(-20, -20), new(-19.9, -20), new(-20, -19.9) });
        rng = seed * 0x9E3779B97F4A7C15UL + 1;
        Pillars = (pillars ?? new[] { Block(-1.8, 1.6, 0.5), Block(3.4, 1.9, 0.45), Block(-3.6, -2.2, 0.4), Block(4.6, -0.6, 0.4) })
            .Concat(Coppers.Select(c => Circle(c.At, c.Radius, 16))).ToArray();
        var outer = new Polygon2d(new Vector2d[] { new(-HalfWidth, -HalfHeight), new(HalfWidth, -HalfHeight), new(HalfWidth, HalfHeight), new(-HalfWidth, HalfHeight) });
        Room = new VigilLevelGeometry(outer, Pillars.Select((p, i) =>
            VigilLevelGeometry.CreateObstacle(i + 1, "pillar", ObstacleKind.SolidPillar, p.Vertices.ToArray())), HunterRadius);
        Body = Blob(GhostRadius);
        FullArea = Body.Area;
        Look();
    }

    /// <summary>For tests: a scene set up by hand.</summary>
    internal void Put(Vector2d hunter, Vector2d ghost, ShutterGhostState state = ShutterGhostState.Drift)
    {
        Hunter = hunter;
        Ghost = ghost;
        Look();
        Enter(state);
    }

    public static Polygon2d Block(double x, double y, double half) => new(Enumerable.Range(0, 8)
        .Select(i => new Vector2d(x, y) + new Vector2d(Math.Cos((i + 0.5) * Math.PI / 4), Math.Sin((i + 0.5) * Math.PI / 4)) * half * 1.15));

    public static Polygon2d Circle(Vector2d at, double radius, int corners = Corners) => new(Enumerable.Range(0, corners)
        .Select(i => at + new Vector2d(Math.Cos(i * 2 * Math.PI / corners), Math.Sin(i * 2 * Math.PI / corners)) * radius));

    /// <summary>A ragged round of this size around the origin.</summary>
    private Polygon2d Blob(double radius) => new(Enumerable.Range(0, 28).Select(i =>
    {
        double a = i * Math.PI / 14, r = radius * (1 + 0.09 * Math.Sin(3 * a + 1.3) + (i % 2 == 0 ? 0.05 : -0.05));
        return new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
    }));

    /// <summary>How far the ghost reaches from its middle.</summary>
    public double Reach => Math.Sqrt(Body.Area / Math.PI);

    public Polygon2d WorldBody() => new(Body.Vertices.Select(v => v + Ghost));

    public double Random()
    {
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        return (rng >> 11) * (1.0 / (1UL << 53));
    }

    private void Tell(ShutterEventKind kind, Vector2d at, double amount = 0) => Events.Add(new ShutterEvent(kind, at, amount));

    private void Look()
    {
        var seen = Room.SeenFrom(Hunter);
        if (seen.Ok && seen.Polygon.VertexCount >= 3) Seen = seen.Polygon;
        else Seen ??= Room.OuterBoundary;
    }

    private bool Stone(Vector2d p, double margin)
    {
        if (Math.Abs(p.x) > HalfWidth - margin || Math.Abs(p.y) > HalfHeight - margin) return true;
        foreach (var pillar in Pillars)
            if (pillar.Contains(p) || (margin > 0 && pillar.DistanceSquared(p) < margin * margin)) return true;
        return false;
    }

    private double Clearance(Vector2d p)
    {
        double least = Math.Min(HalfWidth - Math.Abs(p.x), HalfHeight - Math.Abs(p.y));
        foreach (var pillar in Pillars) least = Math.Min(least, Math.Sqrt(pillar.DistanceSquared(p)));
        return least;
    }

    private Vector2d Walked(Vector2d from, Vector2d step, double margin)
    {
        if (!Stone(from + step, margin)) return from + step;
        var x = from + new Vector2d(step.x, 0);
        if (step.x != 0 && !Stone(x, margin)) return x;
        var y = from + new Vector2d(0, step.y);
        if (step.y != 0 && !Stone(y, margin)) return y;
        // round a pillar's corner
        foreach (double a in new[] { 0.7, -0.7, 1.35, -1.35 })
        {
            var side = from + new Vector2d(step.x * Math.Cos(a) - step.y * Math.Sin(a), step.x * Math.Sin(a) + step.y * Math.Cos(a));
            if (!Stone(side, margin)) return side;
        }
        return from;
    }

    /// <summary>Whether stone stands between the two places.</summary>
    public bool Clear(Vector2d a, Vector2d b)
    {
        var d = b - a;
        int n = Math.Max(1, (int)(d.Length / 0.1));
        for (int i = 1; i < n; i++)
            foreach (var pillar in Pillars)
                if (pillar.Contains(a + d * ((double)i / n))) return false;
        return true;
    }

    /// <summary>Whether the shadow the hunter holds up lies over this place.</summary>
    public bool Shaded(Vector2d p)
    {
        if (!Shading) return false;
        var d = p - Hunter;
        double far = d.Length;
        return far > 1e-6 && d.Dot(ShadowWay) / far >= Math.Cos(ShadowHalfAngle);
    }

    public Polygon2d ShadowWedge() => new(new[] { Hunter }.Concat(Enumerable.Range(0, 13).Select(i =>
    {
        double a = Math.Atan2(ShadowWay.y, ShadowWay.x) - ShadowHalfAngle + i * ShadowHalfAngle / 6;
        return Hunter + new Vector2d(Math.Cos(a), Math.Sin(a)) * ShadowReach;
    })));

    public IEnumerable<Segment2d> Mirrors()
    {
        if (!Shines) yield break;
        yield return Plate;
        if (Blade is { } blade) yield return blade;
    }

    private static double Cross(Vector2d a, Vector2d b) => a.x * b.y - a.y * b.x;

    /// <summary>How far along the ray the segment is met; infinity when it is not.</summary>
    private static double Meets(Vector2d from, Vector2d way, Vector2d a, Vector2d b)
    {
        var edge = b - a;
        double turn = Cross(way, edge);
        if (Math.Abs(turn) < 1e-12) return double.PositiveInfinity;
        double t = Cross(a - from, edge) / turn, u = Cross(a - from, way) / turn;
        return t > 1e-6 && u >= 0 && u <= 1 ? t : double.PositiveInfinity;
    }

    private static double Meets(Vector2d from, Vector2d way, Vector2d centre, double radius, bool _)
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

    /// <summary>One ray: straight until stone stops it, and off whatever shines, at most <see cref="Bounces"/> times.</summary>
    public List<Leg> Trace(Vector2d from, Vector2d way)
    {
        var legs = new List<Leg>();
        double left = SlitRange;
        bool weak = false;
        for (int bounce = 0; bounce <= Bounces && left > 1e-6; bounce++)
        {
            double near = left;
            Vector2d? on = null;
            bool spreads = false;
            if (way.x != 0) near = Math.Min(near, ((way.x > 0 ? HalfWidth : -HalfWidth) - from.x) / way.x);
            if (way.y != 0) near = Math.Min(near, ((way.y > 0 ? HalfHeight : -HalfHeight) - from.y) / way.y);
            foreach (var pillar in Pillars.Take(Pillars.Count - Coppers.Count))
                for (int i = 0; i < pillar.VertexCount; i++)
                    near = Math.Min(near, Meets(from, way, pillar[i], pillar[(i + 1) % pillar.VertexCount]));
            foreach (var mirror in Mirrors())
            {
                double t = Meets(from, way, mirror.P0, mirror.P1);
                if (t < near) (near, on, spreads) = (t, Off(way, mirror), false);
            }
            foreach (var copper in Coppers)
            {
                double t = Meets(from, way, copper.At, copper.Radius, true);
                if (t >= near) continue;
                if (!Shines) { (near, on) = (t, null); continue; }
                var normal = (from + way * t - copper.At).Normalized;
                (near, on, spreads) = (t, way - normal * (2 * way.Dot(normal)), true);
            }
            var to = from + way * near;
            legs.Add(new Leg(from, to, weak));
            if (on is not { } turned) break;
            left -= near;
            // fanned out light thins away
            if (spreads && !weak) left = Math.Min(left, FanReach);
            weak |= spreads;
            (from, way) = (to, turned.Normalized);
        }
        return legs;
    }

    /// <summary>
    /// The light of a slit: many rays side by side across its width, and the strip between two neighbours that stay together. Off a
    /// flat thing the strips stay as wide as the slit; off round copper they open into a fan. Where neighbours part ways, no light
    /// is laid between them.
    /// </summary>
    public IReadOnlyList<(GeneralPolygon2d Shape, bool Weak, int Turn)> SlitLight(Vector2d from, Vector2d way)
    {
        var rays = Enumerable.Range(0, Rays).Select(i => Trace(from + way.Perp * SlitWidth * (i / (double)(Rays - 1) - 0.5), way)).ToList();
        var light = new List<(GeneralPolygon2d, bool, int)>();
        var stone = Pillars.Select(p => new GeneralPolygon2d(p)).ToList();
        for (int turn = 0; turn <= Bounces; turn++)
        {
            var strips = new List<(Polygon2d Strip, bool Weak)>();
            for (int i = 0; i + 1 < Rays; i++)
            {
                if (rays[i].Count <= turn || rays[i + 1].Count <= turn) continue;
                Leg a = rays[i][turn], b = rays[i + 1][turn];
                // the first stretch is cut down to what the lantern sees; a reflected one must not be bridged across
                if (turn > 0 && new Segment2d(a.From, a.To).DistanceSquared(b.To) > Gap * Gap && new Segment2d(b.From, b.To).DistanceSquared(a.To) > Gap * Gap) continue;
                var strip = new Polygon2d(new[] { a.From, a.To, b.To, b.From });
                if (strip.Area < 1e-6) continue;
                if (strip.SignedArea < 0) strip.Reverse();
                strips.Add((strip, a.Weak || b.Weak));
            }
            foreach (var kind in strips.GroupBy(x => x.Weak))
            {
                var joined = Clipper2Polygons.Union(kind.Select(x => new GeneralPolygon2d(x.Strip)).ToList(), null).Polygons;
                var kept = turn == 0
                    ? Clipper2Polygons.Intersection(joined, new[] { new GeneralPolygon2d(Seen) }).Polygons
                    : Clipper2Polygons.Difference(joined, stone).Polygons;
                light.AddRange(kept.Select(s => (s, kind.Key, turn)));
            }
        }
        return light;
    }

    private bool Wet(IEnumerable<GeneralPolygon2d> light) => Shines &&
        Clipper2Polygons.Intersection(light, new[] { new GeneralPolygon2d(Puddle) }).Polygons.Sum(p => p.Outer.Area) > 0.03;

    /// <summary>The middle rays of the slit that is forming or has just burnt.</summary>
    public IReadOnlyList<Leg> SlitLegs { get; private set; } = Array.Empty<Leg>();
    /// <summary>The water lights up with the slit that is forming or has just burnt.</summary>
    public bool SlitWets { get; private set; }

    /// <summary>The ring of light the lantern would throw around a place now.</summary>
    public IReadOnlyList<GeneralPolygon2d> RingLight(Vector2d at)
    {
        var band = new GeneralPolygon2d(Circle(at, RingRadius));
        var hole = Circle(at, RingRadius - RingBand);
        hole.Reverse();
        band.AddHole(hole, false, false);
        return Clipper2Polygons.Intersection(new[] { band }, new[] { new GeneralPolygon2d(Seen) }).Polygons;
    }

    /// <summary>The floor the ghost can reach from <paramref name="from"/> without crossing that light or stone; null when it leads out.</summary>
    public GeneralPolygon2d? CageOf(IReadOnlyList<GeneralPolygon2d> light, Vector2d at, Vector2d from)
    {
        const double Out = RingRadius + 0.5;
        if ((from - at).Length > RingRadius - RingBand) return null;
        var walls = light.Concat(Pillars.Select(p => new GeneralPolygon2d(p))).ToList();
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

    /// <summary>A step of the ghost: it goes through neither stone nor ring light.</summary>
    private bool MoveGhost(Vector2d step)
    {
        var to = Ghost + step;
        // a cut can leave its middle closer to stone than it walks: from there any step into the open will do
        if (Stone(to, 0.25) && !(Stone(Ghost, 0.25) && !Stone(to, 0) && Clearance(to) > Clearance(Ghost))) return false;
        if (Cage != null) { if (!Cage.Contains(to)) return false; }
        else if (InRingLight(to)) return false;
        Ghost = to;
        return true;
    }

    private void Enter(ShutterGhostState state)
    {
        State = state;
        StateTime = 0;
    }

    public void Step(in ShutterInput input)
    {
        Events.Clear();
        if (Over)
        {
            // the fight is over, the beaten ghost still fades
            if (Won) StateTime += Dt;
            Balls.Clear();
            return;
        }
        Time += Dt;
        StateTime += Dt;
        hurtRest -= Dt;

        var to = input.Aim - Hunter;
        if (to.Length > 1e-6) Aim = to.Normalized;

        Shading = input.Shadow;
        if (Shading) ShadowWay = Aim;

        var walk = input.Walk;
        if (walk.Length > 1) walk = walk.Normalized;
        var was = Hunter;
        if (walk.Length > 0)
        {
            Hunter = Walked(Hunter, walk * HunterSpeed * (Shading ? ShadowSlow : 1) * Dt, HunterRadius);
            Look();
        }
        pace = (Hunter - was) / Dt;

        Lantern(input);
        if (!Over) Fly();
        if (!Over) Ghost_();
    }

    private void Lantern(in ShutterInput input)
    {
        slitRest -= Dt;
        // one shutter: while it forms the shadow it forms nothing else
        if (Shading) Charging = 0;
        else if (input.Slit && !slitHeld && Charging <= 0 && slitRest <= 0)
        {
            Charging = SlitCharge;
            SlitWay = Aim;
            // the line lies where it was drawn: what the hunter sees is what will burn
            SlitFrom = Hunter;
            SlitLegs = Trace(SlitFrom, SlitWay);
            SlitShape = SlitLight(SlitFrom, SlitWay);
            SlitWets = Wet(SlitShape.Select(p => p.Shape));
            Slip_();
        }
        slitHeld = input.Slit;
        if (Charging > 0)
        {
            Charging -= Dt;
            if (Charging <= 0) Burn();
        }

        if (input.Blade && !bladeHeld && Shines) Plant();
        bladeHeld = input.Blade;

        if (input.Ring && !ringHeld && !Shading && Oil >= RingOil)
        {
            var d = input.Aim - Hunter;
            RingAt = d.Length > RingThrow ? Hunter + d.Normalized * RingThrow : input.Aim;
            Ring = RingLight(RingAt);
            RingLeft = RingLife;
            Oil -= RingOil;
            Tell(ShutterEventKind.RingCast, RingAt);
            Cage = CageOf(Ring, RingAt, Ghost);
            if (Cage != null)
            {
                Tell(ShutterEventKind.Caught, Ghost);
                if (State == ShutterGhostState.Lunge) Enter(ShutterGhostState.Reel);
                // caught, it soon cries out: the ring is no safe place to cut from
                nextAttack = 0.9;
            }
        }
        ringHeld = input.Ring;
        if (!input.Ring && RingLeft <= 0) Oil = Math.Min(1, Oil + OilPerSecond * Dt);
        if (RingLeft > 0 && (RingLeft -= Dt) <= 0)
        {
            Ring = Array.Empty<GeneralPolygon2d>();
            if (Cage != null) Tell(ShutterEventKind.Freed, Ghost);
            Cage = null;
        }
    }

    /// <summary>The blade goes into the floor a step ahead, its flat towards where the hunter points; close by, it is taken back.</summary>
    private void Plant()
    {
        if (Blade is { } blade)
        {
            if ((blade.Center - Hunter).Length > PickUp + BladeLength / 2) return;
            Blade = null;
            Tell(ShutterEventKind.Taken, Hunter);
            return;
        }
        var centre = Hunter + Aim * 0.6;
        if (Stone(centre, 0.1)) return;
        var side = Aim.Perp * (BladeLength / 2);
        Blade = new Segment2d(centre - side, centre + side);
        Tell(ShutterEventKind.Planted, centre);
    }

    /// <summary>A free ghost sees the thin line form and slides out of it, to the side it is already on.</summary>
    private void Slip_()
    {
        if (!Slips || Held || State is not (ShutterGhostState.Drift or ShutterGhostState.Inhale)) return;
        var d = Ghost - Hunter;
        double along = d.Dot(SlitWay), beside = d.Dot(SlitWay.Perp);
        if (along <= 0 || along > (SlitLegs[0].To - SlitFrom).Length + Reach || Math.Abs(beside) > Reach + SlitWidth || !Clear(Hunter, Ghost)) return;
        var side = SlitWay.Perp * (beside >= 0 ? 1 : -1);
        if (Stone(Ghost + side * 1.3, 0.25) && !Stone(Ghost - side * 1.8, 0.25)) side = -side;
        slipWay = side;
        slipFor = SlitCharge;
        Tell(ShutterEventKind.Slip, Ghost);
    }

    private void Burn()
    {
        slitRest = SlitRest;
        Tell(ShutterEventKind.SlitBurns, SlitFrom);
        foreach (var ball in Balls) Turn(ball);
        if (SlitShape.Count == 0) return;
        var strong = SlitShape.Where(p => !p.Weak).Select(p => p.Shape).ToList();
        var weak = SlitShape.Where(p => p.Weak).Select(p => p.Shape).ToList();
        if (SlitWets) weak.Add(new GeneralPolygon2d(Puddle));
        // did the ghost only get it off something shiny or out of the water?
        bool banked = !Touches(SlitShape.Where(p => p.Turn == 0).Select(p => p.Shape).ToList());
        bool cut = strong.Count > 0 && Touches(strong) && Take(strong, 1);
        if (!cut && weak.Count > 0 && State != ShutterGhostState.Dead) cut = Take(weak, WeakShare);
        if (cut && banked) Tell(ShutterEventKind.Banked, Ghost);
    }

    private bool Touches(IReadOnlyList<GeneralPolygon2d> light) =>
        light.Count > 0 && Clipper2Polygons.Intersection(new[] { new GeneralPolygon2d(WorldBody()) }, light).Polygons.Count > 0;

    /// <summary>A ball the slit burns through flies off the way that leg of the light runs.</summary>
    private void Turn(ShutterBall ball)
    {
        foreach (var leg in SlitLegs)
        {
            var d = leg.To - leg.From;
            if (d.Length < 1e-6) continue;
            if (new Segment2d(leg.From, leg.To).DistanceSquared(ball.At) > Math.Pow(BallRadius + SlitWidth, 2)) continue;
            ball.Velocity = d.Normalized * TurnedSpeed;
            ball.Turned = true;
            ball.Age = 0;
            Tell(ShutterEventKind.TurnedBack, ball.At);
            return;
        }
    }

    /// <summary>Burns this out of the ghost; false when nothing of it was there.</summary>
    private bool Take(IEnumerable<GeneralPolygon2d> light, double share)
    {
        var left = Clipper2Polygons.Difference(new[] { new GeneralPolygon2d(WorldBody()) }, light).Polygons;
        double before = Body.Area;
        GeneralPolygon2d? most = null;
        foreach (var part in left)
            if (most == null || part.Outer.Area > most.Outer.Area) most = part;
        double after = most?.Outer.Area ?? 0;
        if (before - after < 1e-4) return false;
        // part of what was cut off flows back into it
        double left_ = before - (1 - Kept) * share * (before - after);
        Tell(ShutterEventKind.Cut, Ghost, (before - left_) / FullArea);
        if (most == null || left_ < LastShare * FullArea)
        {
            Body = most == null ? Body : new Polygon2d(most.Outer.Vertices.Select(v => v - Ghost));
            Enter(ShutterGhostState.Dead);
            Tell(ShutterEventKind.Won, Ghost);
            return true;
        }
        // weak light leaves its mark but the ghost keeps its outline until it pulls itself round
        var middle = Middle(most.Outer);
        Body = new Polygon2d(most.Outer.Vertices.Select(v => v - middle));
        rounded = left_;
        if (!Stone(middle, 0.1) && (Cage == null || Cage.Contains(middle))) Ghost = middle;
        // the rest of it keeps the wound for a moment before it pulls itself together
        settle = 0.7;
        return true;
    }

    private void Fly()
    {
        for (int i = Balls.Count - 1; i >= 0; i--)
        {
            var ball = Balls[i];
            ball.Age += Dt;
            bool gone = ball.Age > 6;
            var step = ball.Velocity * Dt;
            double length = step.Length;
            foreach (var mirror in Mirrors())
            {
                if (Meets(ball.At, step / length, mirror.P0, mirror.P1) > length) continue;
                ball.Velocity = Off(ball.Velocity, mirror);
                ball.Turned = true;
                step = ball.Velocity * Dt;
                Tell(ShutterEventKind.Bounced, ball.At);
                break;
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
                Tell(ShutterEventKind.Bounced, ball.At);
            }
            if (Shaded(ball.At)) { gone = true; Tell(ShutterEventKind.Swallowed, ball.At); }
            else if (Stone(ball.At, 0)) gone = true;
            else if (ball.Turned && (ball.At - Ghost).Length < Reach + BallRadius)
            {
                gone = true;
                Tell(ShutterEventKind.Bitten, ball.At);
                Take(new[] { new GeneralPolygon2d(Circle(ball.At, BiteRadius, 16)) }, 1);
                // its own light stuns it: the parry opens it, it does not slip out of the next slit
                if (State != ShutterGhostState.Dead) Enter(ShutterGhostState.Reel);
            }
            else if ((ball.At - Hunter).Length < HunterRadius + BallRadius) { gone = true; Hurt(); }
            if (gone) Balls.RemoveAt(i);
            if (Over) return;
        }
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

    private void Ghost_()
    {
        if (State == ShutterGhostState.Dead) return;
        if (settle > 0 && (settle -= Dt) <= 0)
        {
            var round = Blob(1);
            double grow = Math.Sqrt(rounded / round.Area);
            Body = new Polygon2d(round.Vertices.Select(v => v * grow));
        }
        // left alone it heals
        if (!Held && State == ShutterGhostState.Drift && settle <= 0 && Share < 1)
        {
            double grow = Math.Sqrt(Math.Min(1, Share + HealPerSecond * Dt) / Share);
            Body = new Polygon2d(Body.Vertices.Select(v => v * grow));
        }

        var to = Hunter - Ghost;
        double far = to.Length;
        var way = far > 1e-6 ? to / far : new Vector2d(1, 0);

        if (slipFor > 0)
        {
            slipFor -= Dt;
            // out of the line, and round a corner of stone if one is in the way
            if (!MoveGhost(slipWay * 5.5 * Dt) && !MoveGhost((slipWay + SlitWay).Normalized * 5.5 * Dt) && !MoveGhost((slipWay - SlitWay).Normalized * 5.5 * Dt)) slipFor = 0;
        }

        switch (State)
        {
            case ShutterGhostState.Drift:
                if (slipFor > 0) break;
                Drift(way, far);
                break;
            case ShutterGhostState.Gather:
                if (StateTime >= GatherTime)
                {
                    // it goes for where the hunter is walking to; only a turn or the shadow gets out of its way
                    LungeWay = (Hunter + pace * (far / LungeSpeed) - Ghost).Normalized;
                    lunged = 0;
                    Enter(ShutterGhostState.Lunge);
                }
                break;
            case ShutterGhostState.Lunge:
                for (int k = 0; k < 4 && State == ShutterGhostState.Lunge; k++)
                {
                    double step = LungeSpeed * Dt / 4;
                    var ahead = Ghost + LungeWay * Reach * 0.6;
                    if (Shaded(ahead) || Shaded(Ghost + LungeWay * step))
                    {
                        Tell(ShutterEventKind.ShadowBroke, ahead);
                        Enter(ShutterGhostState.Reel);
                    }
                    else if (!MoveGhost(LungeWay * step)) Enter(ShutterGhostState.Drift);
                    else
                    {
                        lunged += step;
                        if ((Hunter - Ghost).Length < HunterRadius + Reach * 0.7) { Hurt(); Enter(ShutterGhostState.Drift); }
                        else if (lunged >= LungeLength) Enter(ShutterGhostState.Drift);
                    }
                }
                break;
            case ShutterGhostState.Reel:
                if (StateTime >= ReelTime) { Enter(ShutterGhostState.Drift); nextAttack = 1.2; }
                break;
            case ShutterGhostState.Hurl:
                if (StateTime < HurlTime) break;
                var lead = (Hunter + pace * (far / BallSpeed) * 0.5 - Ghost).Normalized;
                Balls.Add(new ShutterBall { At = Ghost + lead * (Reach * 0.5), Velocity = lead * BallSpeed });
                Tell(ShutterEventKind.Thrown, Ghost);
                Enter(ShutterGhostState.Drift);
                break;
            case ShutterGhostState.Inhale:
                if (StateTime < InhaleTime) break;
                Tell(ShutterEventKind.Wail, Ghost);
                if (far < WailReach && Clear(Ghost, Hunter))
                {
                    // the cry comes through the air: only the shadow held towards it swallows it
                    if (Shading && ShadowWay.Dot(-way) >= Math.Cos(ShadowHalfAngle)) Tell(ShutterEventKind.Blocked, Hunter);
                    else Hurt();
                }
                Enter(ShutterGhostState.Drift);
                break;
        }
    }

    private void Drift(Vector2d way, double far)
    {
        if (!Stands && settle <= 0)
        {
            if ((turnFor -= Dt) <= 0)
            {
                turnFor = 1 + 2 * Random();
                turn = Random() < 0.5 ? -1 : 1;
            }
            double speed = 1.5 + 1.0 * (1 - Share);
            var go = way.Perp * turn + way * Math.Clamp((far - (Wary ? 5 : 3.4)) * 0.8, -1, 1);
            if (go.Length > 1) go = go.Normalized;
            // it will not walk into the shadow
            if (Shaded(Ghost + go * 0.3)) go = way.Perp * (way.Perp.Dot(ShadowWay) >= 0 ? 1 : -1) * 0.8;
            if (!MoveGhost(go * speed * Dt))
            {
                turn = -turn;
                if (!MoveGhost(go.Perp * speed * Dt)) MoveGhost(-go.Perp * speed * Dt);
            }
        }
        if ((nextAttack -= Dt) > 0) return;
        bool sight = Clear(Ghost, Hunter);
        // it waits out a shadow that is already up: a lunge must be broken after it has begun
        if (!sight || Shaded(Ghost)) return;
        bool cry = Wails && (Held || !Lunges || Wary);
        bool hurl = Throws && !Held && far > 2.2 && (Wary ? attacks % 3 != 2 : Lunges ? attacks % 2 == 1 : !Wails);
        if (hurl) Enter(ShutterGhostState.Hurl);
        else if (cry && far < WailReach) Enter(ShutterGhostState.Inhale);
        else if (Lunges && !Held && !Wary && far < LungeLength) Enter(ShutterGhostState.Gather);
        else return;
        attacks++;
        nextAttack = 1.8 + 1.4 * Random();
    }

    private void Hurt()
    {
        if (hurtRest > 0) return;
        hurtRest = 1;
        if (!Mercy) Life--;
        Tell(ShutterEventKind.Hurt, Hunter);
        if (Life <= 0) Tell(ShutterEventKind.Lost, Hunter);
    }
}
