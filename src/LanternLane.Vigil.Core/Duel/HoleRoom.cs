using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// A room to try one thing: a thin wall across it, out of which any shape can be cut. One walks through the hole, and the piece that fell out is a shield
/// against the guard behind the wall, or a bridge over the gap before the door. The fight itself is that of every other room; this class stands around it:
/// <see cref="Before"/> sees the keys first, <see cref="After"/> looks at what the step has done.
/// </summary>
public sealed class HoleRoom
{
    public const double Width = 9, Depth = 12.6, WallY = 4.2, Thick = 0.16, WallHeight = 2.7;
    /// <summary>The gap in the floor, from wall to wall. Too wide for a jump aside.</summary>
    public const double GapSouth = 8.7, GapNorth = 10.2;
    /// <summary>So near the wall the blade draws on it.</summary>
    public const double DrawFrom = 1.7, DrawReach = 1.7;
    /// <summary>A bridge has to lie on both edges with so much stone, in square metres.</summary>
    public const double Rest = 0.04;
    public static readonly Vector2d Door = new(Width / 2, Depth), Start = new(Width / 2, 1.6), GuardAt = new(Width / 2, 7.4);

    public CutWall Wall { get; } = new(Width, WallHeight);
    public List<WallPiece> Pieces { get; } = new();
    /// <summary>The line drawn on the wall so far; empty when none is being drawn.</summary>
    public IReadOnlyList<Vector2d> Line => line;
    /// <summary>What has just happened, for sounds and hints; emptied by the next step.</summary>
    public List<(string What, Vector2d At)> News { get; } = new();
    public WallPiece? Carried => Pieces.FirstOrDefault(p => p.Carried);
    public WallPiece? Bridge => Pieces.FirstOrDefault(p => p.Bridge);

    private readonly List<Vector2d> line = new();
    private bool drawing, spent, bladeWas, gripWas;
    private Vector2d last;
    private int next = 1;

    public DuelSimulation Enter(uint seed)
    {
        var outer = new Polygon2d(new Vector2d[] { new(0, 0), new(Width, 0), new(Width, Depth), new(0, Depth) });
        var room = new DuelRoom(outer, Stones(), Start, GuardAt);
        var guard = new DuelGhost
        {
            Id = 1, Kind = GhostKind.Warden, Helper = true, Radius = 0.60, MaxHp = 110, Hp = 110, Position = GuardAt, Heading = -Math.PI / 2, Armour = DuelGhost.WardenPlate(),
            Cooldown = 1.2, Knows = Start, Asleep = true
        };
        last = Start;
        return new DuelSimulation(room, seed, new[] { guard }) { Harm = 0.9, Bearer = Bears };
    }

    private List<LevelObstacle> Stones() => Wall.Blocked().Select((b, i) => VigilLevelGeometry.CreateObstacle(100 + i, "Wand", ObstacleKind.SolidWall, new Vector2d[]
    {
        new(b.a, WallY - Thick / 2), new(b.b, WallY - Thick / 2), new(b.b, WallY + Thick / 2), new(b.a, WallY + Thick / 2)
    }, WallHeight)).ToList();

    /// <summary>
    /// Before every step. <paramref name="onWall"/> is the place on the wall the mouse points at, or null. While a line is drawn or a piece is carried the
    /// keys mean something else, and the fight does not hear of them.
    /// </summary>
    public DuelInput Before(DuelSimulation sim, DuelInput input, Vector2d? onWall)
    {
        News.Clear();
        bool down = input.BladeHeld, pressed = down && !bladeWas, grip = input.SaltHeld && !gripWas;
        (bladeWas, gripWas) = (input.BladeHeld, input.SaltHeld);
        bool busy = sim.State is not (HunterState.Free or HunterState.Strike or HunterState.DrawCut) || sim.Lost;

        bool near = Math.Abs(sim.Hunter.y - WallY) < DrawFrom && !sim.Ghosts.Any(g => g is { Alive: true, Asleep: false } && g.Position.Distance(sim.Hunter) < 2.6);
        if (pressed && near && Carried == null && !busy && onWall is { } p && InReach(sim, p)) { drawing = spent = true; line.Clear(); }
        if (drawing)
        {
            if (busy || !near) { drawing = false; line.Clear(); }
            else
            {
                if (input.BladeHeld && onWall is { } q) Draw(sim, q);
                if (!input.BladeHeld || Closed()) Finish(sim);
            }
            input = input with { BladeHeld = false, Strike = false, CutHeld = false, Move = Vector2d.Zero, Aim = new Vector2d(line.Count > 0 ? line[^1].x : sim.Hunter.x, WallY) };
        }

        // a line may close while the button is still down: that press was for the wall and is no blow
        if (!down) spent = false;
        if (spent) input = input with { BladeHeld = false, Strike = false, CutHeld = false };

        if (grip && !busy) Grip(sim);
        if (Carried is { } load)
            // both hands are full, and it is heavy: no jump aside and no blade, but it stops what comes from the front
            input = input with { BladeHeld = false, Strike = false, CutHeld = false, Dodge = false, Glare = false, Move = input.Move * (1 - 0.35 * Math.Min(1, load.Area / 2.5)) };
        return input with { SaltHeld = false };
    }

    private static bool InReach(DuelSimulation sim, Vector2d p) => Math.Abs(p.x - sim.Hunter.x) < DrawReach && p.y > -0.2 && p.y < WallHeight + 0.2;

    private void Draw(DuelSimulation sim, Vector2d p)
    {
        p = new Vector2d(Math.Clamp(p.x, Math.Max(0, sim.Hunter.x - DrawReach), Math.Min(Width, sim.Hunter.x + DrawReach)), Math.Clamp(p.y, -0.05, WallHeight));
        if (line.Count == 0 || line[^1].Distance(p) > 0.04) line.Add(p);
    }

    private double Long => Enumerable.Range(1, Math.Max(0, line.Count - 1)).Sum(i => line[i].Distance(line[i - 1]));

    /// <summary>The line has come back to where it began.</summary>
    private bool Closed() => line.Count > 8 && line[^1].Distance(line[0]) < 0.12 && Long > 1.0;

    private void Finish(DuelSimulation sim)
    {
        drawing = false;
        var falls = Wall.Cut(line);
        var at = line.Count > 0 ? new Vector2d(line[0].x, WallY) : sim.Hunter;
        line.Clear();
        if (falls.Count == 0) { News.Add(("scratch", at)); return; }
        double side = sim.Hunter.y < WallY ? 1 : -1;
        foreach (var f in falls)
        {
            // it falls away from the hunter and lies flat, its upper end pointing away from the wall
            var middle = f.Outer.Bounds.Center;
            var shape = StoneBreak.Shift(f, -middle);
            // seen from the other side left and right are swapped
            if (side < 0) shape = WallPiece.Turned(shape);
            double y = WallY + side * (Thick + shape.Outer.Bounds.Height / 2 + 0.1);
            Pieces.Add(new WallPiece { Id = next++, Shape = shape, From = middle, Side = (int)side, At = new Vector2d(middle.x, Math.Min(y, GapSouth - 0.2 - shape.Outer.Bounds.Height / 2)), Up = new Vector2d(0, side) });
        }
        News.Add(("fell", Pieces[^falls.Count].At));
        Rebuild(sim);
    }

    private void Rebuild(DuelSimulation sim)
    {
        sim.Level.Obstacles.Clear();
        sim.Level.Obstacles.AddRange(Stones());
        sim.Level.RebuildAll();
    }

    // ---------------------------------------------------------------- the piece in the hands

    /// <summary>Near enough to be picked up: the hunter stands on it or beside it.</summary>
    public WallPiece? InHandsReach(DuelSimulation sim) => Pieces.Where(p => p is { Gone: false, Carried: false } && !(p.Bridge && Over(sim.Hunter)))
        .Select(p => (Piece: p, Far: p.OnFloor() is var o && o.Contains(sim.Hunter) ? 0 : Math.Sqrt(o.Outer.DistanceSquared(sim.Hunter)))).Where(p => p.Far < 0.7).OrderBy(p => p.Far).Select(p => p.Piece).FirstOrDefault();

    /// <summary>The hunter with a piece stands at the edge of the gap and looks across.</summary>
    public static bool AtEdge(DuelSimulation sim) => Edge(sim) != 0;

    private static int Edge(DuelSimulation sim) =>
        sim.Hunter.y < GapSouth && GapSouth - sim.Hunter.y < 1.1 && sim.Aim.y > 0.4 ? 1 : sim.Hunter.y > GapNorth && sim.Hunter.y - GapNorth < 1.1 && sim.Aim.y < -0.4 ? -1 : 0;

    private void Grip(DuelSimulation sim)
    {
        if (Carried is not { } load)
        {
            if (InHandsReach(sim) is not { } p) return;
            (p.Carried, p.Bridge) = (true, false);
            News.Add(("lifted", sim.Hunter));
            return;
        }
        load.Carried = false;
        if (Edge(sim) is var way && way != 0) { Lay(load, sim, way); return; }
        load.Up = sim.Aim;
        double ahead = 0.5 + load.Shape.Outer.Bounds.Height / 2;
        load.At = new Vector2d(Math.Clamp(sim.Hunter.x + sim.Aim.x * ahead, 0.4, Width - 0.4), Math.Clamp(sim.Hunter.y + sim.Aim.y * ahead, 0.4, Depth - 0.4));
        if (Over(load.At)) load.At = sim.Hunter;
        News.Add(("laid", load.At));
    }

    /// <summary>Laid across the gap, the long way over. It holds if there is stone on both edges, otherwise it goes down.</summary>
    private void Lay(WallPiece p, DuelSimulation sim, int way)
    {
        var size = p.Shape.Outer.Bounds;
        p.Up = size.Height >= size.Width ? new Vector2d(0, way) : new Vector2d(way, 0);
        p.At = new Vector2d(Math.Clamp(sim.Hunter.x, 0.6, Width - 0.6), (GapSouth + GapNorth) / 2);
        double On(double y0, double y1)
        {
            var r = Clipper2Polygons.Intersection(new[] { p.OnFloor() }, new[] { CutWall.Box(-5, y0, Width + 5, y1) });
            return r.Ok ? r.Polygons.Sum(q => q.Area) : 0;
        }
        p.Bridge = On(GapSouth - 5, GapSouth) >= Rest && On(GapNorth, GapNorth + 5) >= Rest;
        p.Gone = !p.Bridge;
        News.Add((p.Bridge ? "bridge" : "lost", p.At));
    }

    /// <summary>What <see cref="DuelSimulation.Bearer"/> asks: does the piece in the hands take this blow?</summary>
    private bool Bears(DuelSimulation sim, DuelGhost by)
    {
        if (Carried is not { } p) return false;
        // held at arm's length across the way the hunter looks: where does the line to the attacker go through it?
        Vector2d to = by.Position - sim.Hunter, side = sim.Aim.Perp;
        double ahead = to.Dot(sim.Aim);
        if (ahead <= 0.1) return false;
        double beside = to.Dot(side) / ahead * 0.5;
        if (Math.Abs(beside) > 1.2 || !p.Covers(beside)) return false;
        bool holds = p.Bite(beside, p.Id + p.Version);
        if (!holds) (p.Carried, p.Gone) = (false, true);
        News.Add((holds ? "borne" : "shattered", sim.Hunter + sim.Aim * 0.5));
        return true;
    }

    // ---------------------------------------------------------------- the gap

    public static bool Over(Vector2d p) => p.y > GapSouth && p.y < GapNorth;

    /// <summary>Is there something to stand on? Whoever crosses steps over what a blow has bitten out of the piece, but not over a wide hole.</summary>
    private bool Held(Vector2d p) => !Over(p) || Pieces.Any(b =>
    {
        if (!b.Bridge) return false;
        var o = b.OnFloor();
        return o.Contains(p) || o.Outer.DistanceSquared(p) < 0.10 * 0.10 || o.Holes.Any(h => h.Contains(p) && h.DistanceSquared(p) < 0.32 * 0.32);
    });

    /// <summary>After every step: nobody walks over the gap where nothing lies. True in the step in which the guard wakes.</summary>
    public bool After(DuelSimulation sim)
    {
        if (!Held(sim.Hunter))
        {
            // along the edge, if one of the two ways is free
            Vector2d along = new(sim.Hunter.x, last.y), across = new(last.x, sim.Hunter.y);
            sim.Hunter = Held(along) ? along : Held(across) ? across : last;
        }
        last = sim.Hunter;
        foreach (var g in sim.Ghosts)
            if (Over(g.Position)) g.Position = new Vector2d(g.Position.x, g.Position.y < (GapSouth + GapNorth) / 2 ? GapSouth : GapNorth);
        if (sim.Ghosts is not [{ Alive: true, Asleep: true } sleeper] || sim.Hunter.y < WallY + 0.3) return false;
        (sleeper.Asleep, sleeper.Knows, sleeper.KnowsAge) = (false, sim.Hunter, 0);
        return true;
    }

    /// <summary>The way out, behind the gap.</summary>
    public static bool Out(DuelSimulation sim) => sim.Hunter.Distance(Door) < 0.75;
}
