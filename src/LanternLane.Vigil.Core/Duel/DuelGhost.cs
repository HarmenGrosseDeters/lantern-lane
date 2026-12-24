using g3;

namespace LanternLane.Vigil.Core.Duel;

public enum GhostKind { Warden, Lurker, BellRinger, Drowned, Moth }

public enum GhostMood
{
    /// <summary>Warden: going for the hunter. Lurker: waiting in or slipping between shadows.</summary>
    Hunt,
    Windup, Attack, Recover,
    /// <summary>Held or hit so hard that it cannot act.</summary>
    Stunned,
    /// <summary>Lurker: the light has caught it.</summary>
    Exposed,
    /// <summary>Lost the hunter: goes to where it last saw or heard them.</summary>
    Search,
    Gone,
    /// <summary>The fight is over for now: it runs to where <see cref="DuelGhost.FleesTo"/> leads and cannot be touched. New moods go to the end: stored fights know them by number.</summary>
    Flee,
    /// <summary>The pole sticks in stone, see DuelSimulation.Pole.</summary>
    Stuck
}

public enum AttackShape { Sweep, Slam, HookLeft, HookRight, LateSweep, Leap, Throw, Toll, BellSwing, DoubleToll, BellBackSwing, BucketSwing, BucketDrop, Dive, Thrust }

/// <summary>
/// Times in seconds, reach in metres, arcs in degrees. Offset turns the middle of the arc to the ghost's left.
/// </summary>
public sealed record GhostAttack(AttackShape Shape, double Windup, double Active, double Recovery, double Reach, double Arc, double Offset, double Damage)
{
    public static readonly GhostAttack Sweep = new(AttackShape.Sweep, 0.62, 0.14, 0.60, 2.35, 140, 0, 22);
    public static readonly GhostAttack Slam = new(AttackShape.Slam, 0.78, 0.12, 0.85, 3.4, 0, 0, 30);
    public static readonly GhostAttack HookLeft = new(AttackShape.HookLeft, 0.66, 0.14, 0.60, 2.65, 120, 62, 22);
    public static readonly GhostAttack HookRight = new(AttackShape.HookRight, 0.66, 0.14, 0.60, 2.65, 120, -62, 22);
    public static readonly GhostAttack LateSweep = new(AttackShape.LateSweep, 1.02, 0.14, 0.60, 2.35, 140, 0, 28);
    public static readonly GhostAttack Leap = new(AttackShape.Leap, 0.72, 0.42, 0.10, 0.80, 0, 0, 20);
    public static readonly GhostAttack Toll = new(AttackShape.Toll, 0.90, 0.80, 0.65, 5.5, 360, 0, 20);
    public static readonly GhostAttack BellSwing = new(AttackShape.BellSwing, 0.55, 0.14, 0.55, 1.75, 150, 0, 22);
    public static readonly GhostAttack DoubleToll = new(AttackShape.DoubleToll, 0.85, 1.05, 0.72, 5.5, 360, 0, 24);
    public static readonly GhostAttack BellBackSwing = new(AttackShape.BellBackSwing, 0.68, 0.20, 0.58, 2.25, 220, 180, 26);

    /// <summary>The well bucket at the end of its rope: once round in front, or over the head and down. Long to see coming, long to get over.</summary>
    public static readonly GhostAttack BucketSwing = new(AttackShape.BucketSwing, 1.05, 0.16, 1.40, 2.3, 120, 0, 14);
    public static readonly GhostAttack BucketDrop = new(AttackShape.BucketDrop, 1.20, 0.12, 1.60, 3.2, 0, 0, 18);

    /// <summary>The moth flies into the flame.</summary>
    public static readonly GhostAttack Dive = new(AttackShape.Dive, 0.95, 0.50, 0.60, 0.62, 0, 0, 12);

    /// <summary>Straight ahead with the end of the pole: narrow and far.</summary>
    public static readonly GhostAttack Thrust = new(AttackShape.Thrust, 0.74, 0.14, 0.72, 3.15, 0, 0, 22);

    /// <summary>A block of a fallen pillar. The damage comes when it lands, see DuelSimulation.Stones.</summary>
    public static readonly GhostAttack Throw = new(AttackShape.Throw, 1.10, 0.12, 0.50, DuelSimulation.ThrowFar, 0, 0, 26);

    /// <summary>The direction is fixed this long before the blow falls, so that a step aside works.</summary>
    public const double Lock = 0.18;
    public const double SlamHalfWidth = 0.45, ThrustHalfWidth = 0.28;
}

public sealed class DuelGhost
{
    public required int Id { get; init; }
    public required GhostKind Kind { get; init; }
    public required double Radius { get; init; }
    public required double MaxHp { get; init; }
    public double Hp { get; set; }
    public Vector2d Position { get; set; }
    public Vector2d Velocity { get; set; }
    public double Heading { get; set; }
    public GhostMood Mood { get; set; } = GhostMood.Hunt;
    public double Timer { get; set; }
    public GhostAttack? Attack { get; set; }
    public Vector2d AttackDir { get; set; }
    /// <summary>Where it stood when the blow began. The blow covers the marked ground and does not travel with the body.</summary>
    public Vector2d BlowFrom { get; set; }
    public bool HasHit { get; set; }
    public double Cooldown { get; set; }

    /// <summary>What it expects of the hunter while it winds up. Shown by its eyes.</summary>
    public Habit Expects { get; set; }

    /// <summary>The plate in its own frame, x forward and y to its left. Null when it has lost everything.</summary>
    public GeneralPolygon2d? Armour { get; set; }
    public int ArmourVersion { get; set; }

    public bool InDark { get; set; }
    public double DarkTime { get; set; }
    /// <summary>How long a lurker has been ready to leap without finding a place to leap from.</summary>
    internal double Waited;
    /// <summary>How long it has been ready to leap.</summary>
    internal double Lurks;
    /// <summary>While above zero it forces its way through borders.</summary>
    public double Forces { get; set; }
    /// <summary>For how long it has not come forward in the light.</summary>
    public double HeldTime { get; set; }
    public double PinTime { get; set; }
    public double PinRest { get; set; }
    public SaltSeal? Seal { get; set; }
    public double Slow { get; set; }
    /// <summary>A glare or a cut has thrown it round; it turns to this heading while it is stunned.</summary>
    public double? ThrownTo { get; set; }
    /// <summary>How fast it turns to the hunter, in radians per second.</summary>
    public double TurnRate { get; init; } = 2.3;
    /// <summary>Its share of the usual walking speed.</summary>
    public double Pace { get; init; } = 1;
    /// <summary>It never moves from its place.</summary>
    public bool Still { get; init; }
    /// <summary>It shields its eyes from every glare in time.</summary>
    public bool Firm { get; init; }
    /// <summary>The hunter has begun a dodge out of the blow that is coming.</summary>
    public bool Escaped { get; set; }
    /// <summary>The lantern's flash has blinded it. It cannot act, but nothing holds it, so blows do not count double.</summary>
    public bool Dazzled { get; set; }
    /// <summary>The glare has hit its eyes: it covers them while it reels.</summary>
    public bool Blinded { get; set; }
    /// <summary>It starts to reel round at this time.</summary>
    public double ReelsFrom { get; set; }
    /// <summary>For so long after a fright a lantern without a charge does not startle it again.</summary>
    public double StartleRest { get; init; } = 10;
    /// <summary>Until then a lantern without a charge does not startle it again.</summary>
    public double StartledUntil { get; set; }
    public double Flash { get; set; }
    /// <summary>Until then losing plate does not make it reel again.</summary>
    public double SteadyUntil { get; set; }

    public Vector2d Knows { get; set; }
    public double KnowsAge { get; set; }
    public Vector2d Goal { get; set; }
    public double GoalAge { get; set; } = 99;
    /// <summary>The next place on the darkest way to the goal.</summary>
    internal Vector2d? Over;
    public List<Vector2d> Path { get; } = new();
    /// <summary>It has noticed the salt line closing and makes for the gap.</summary>
    public bool RunsForGap { get; set; }
    public double GapTime { get; set; }
    public bool Smashing { get; set; }

    /// <summary>His pole stops at pillars and sticks there, see DuelSimulation.Pole.</summary>
    public bool Sticks { get; init; }
    /// <summary>From his middle to the end of what he has left of the pole.</summary>
    public double Pole { get; set; } = DuelSimulation.WholePole;
    public Vector2d StuckAt { get; set; }
    public double StuckFor { get; set; }
    public int StuckStone { get; set; }
    /// <summary>How often the pole has stuck.</summary>
    public int Caught { get; set; }
    /// <summary>Where the blow down that is falling has bitten into a pillar.</summary>
    internal (Vector2d At, int Stone)? Bit;
    /// <summary>One of the Küster's helpers, not he himself: it fights like him and is called and drawn differently.</summary>
    public bool Helper { get; init; }
    /// <summary>Ghosts in other rooms of a larger level sleep until the hunter enters their room.</summary>
    public bool Asleep { get; set; }
    /// <summary>Comes into the fight only when that one is gone.</summary>
    public DuelGhost? After { get; init; }
    /// <summary>
    /// Where it runs when its health is gone instead of leaving for good: first a place in the room, then places beyond what bars the way.
    /// </summary>
    public IReadOnlyList<Vector2d>? FleesTo { get; init; }
    public int FleesPast { get; set; }
    /// <summary>The largest piece that was cut off its plate.</summary>
    public CutPiece? BestPiece { get; set; }
    /// <summary>Optional room bounds that keep a searching ghost patrolling inside its own room.</summary>
    public AxisAlignedBox2d? HomeBounds { get; set; }

    /// <summary>It throws the blocks of fallen pillars.</summary>
    public bool Throws { get; init; }
    /// <summary>The block it is going for or has in its hands.</summary>
    public LooseStone? Fetches { get; set; }
    /// <summary>The block hangs over its head.</summary>
    public bool Carries { get; set; }
    /// <summary>Where the block will come down.</summary>
    public Vector2d Lands { get; set; }
    public double FarTime { get; set; }
    public double FetchUntil { get; set; }
    public double NextThrow { get; set; }
    public bool HasThrown { get; set; }
    /// <summary>On its way to a block it is only a breath: the blade goes through it. With the block over its head it is solid again.</summary>
    public bool Faded { get; set; }
    /// <summary>The hunter did what it had expected: it recovers sooner.</summary>
    public bool Ready { get; set; }

    public static DuelGhost Warden(Vector2d at, Vector2d knows, int id = 1, double health = 230, IReadOnlyList<Vector2d>? fleesTo = null, bool sticks = false) => new()
    {
        Id = id, Kind = GhostKind.Warden, Radius = 0.60, MaxHp = health, Hp = health, FleesTo = fleesTo, Position = at, Heading = -Math.PI / 2,
        Armour = WardenPlate(), Cooldown = 1.4, Knows = knows, Throws = true, Sticks = sticks
    };

    /// <summary>A helper of the verger in the small rooms, with less health.</summary>
    public static DuelGhost Guard(Vector2d at, Vector2d knows, int id = 1, bool still = false, bool firm = false, double turn = 2.3, double pace = 1, GeneralPolygon2d? plate = null) => new()
    {
        Id = id, Kind = GhostKind.Warden, Helper = true, Radius = 0.60, MaxHp = 60, Hp = 60, Position = at, Heading = -Math.PI / 2,
        Armour = plate ?? WardenPlate(), Cooldown = 1.2, Knows = knows, Still = still, StartleRest = still ? 3 : 10, Firm = firm, Pace = pace, TurnRate = turn
    };

    /// <summary>A shade that only stands there, in the shadow of a pillar.</summary>
    public static DuelGhost Shade(Vector2d at, int id) => new()
    {
        Id = id, Kind = GhostKind.Lurker, Radius = 0.42, MaxHp = 14, Hp = 14, Position = at, Heading = -Math.PI / 2, Knows = at, InDark = true, Still = true
    };

    public static DuelGhost Lurker(Vector2d at, Vector2d knows, int id = 2) => new()
    {
        Id = id, Kind = GhostKind.Lurker, Radius = 0.42, MaxHp = 46, Hp = 46, Position = at, Heading = 0, Cooldown = 2.0, Knows = knows, InDark = true
    };

    /// <summary>Blind, hunts by sound, carries no plate, ignores light and shadow.</summary>
    public static DuelGhost BellRinger(Vector2d at, Vector2d knows, int id = 1) => new()
    {
        Id = id, Kind = GhostKind.BellRinger, Radius = 0.55, MaxHp = 185, Hp = 185, Position = at, Heading = Math.PI,
        Cooldown = 1.0, Knows = knows, TurnRate = 3.5
    };

    /// <summary>The first enemy of the game: slow, without plate, and as solid in the dark as in the light.</summary>
    public static DuelGhost Drowned(Vector2d at, Vector2d knows, int id = 1) => new()
    {
        Id = id, Kind = GhostKind.Drowned, Radius = 0.55, MaxHp = 84, Hp = 84, Position = at, Heading = -Math.PI / 2, Cooldown = 1.2, Knows = knows
    };

    /// <summary>Drawn to the lantern and small: three or four strikes, two when it lies on the floor.</summary>
    public static DuelGhost Moth(Vector2d at, Vector2d knows, int id = 1, DuelGhost? after = null) => new()
    {
        Id = id, Kind = GhostKind.Moth, Radius = 0.34, MaxHp = 26, Hp = 26, Position = at, Heading = -Math.PI / 2, Cooldown = 1.6, Knows = knows, After = after, Asleep = after != null
    };

    public bool Alive => Mood != GhostMood.Gone;
    public bool Busy => Mood is GhostMood.Windup or GhostMood.Attack;
    public Vector2d Facing => new(Math.Cos(Heading), Math.Sin(Heading));

    public Vector2d ToLocal(Vector2d p)
    {
        var d = p - Position;
        var f = Facing;
        return new Vector2d(d.Dot(f), d.y * f.x - d.x * f.y);
    }

    public Vector2d ToWorld(Vector2d q)
    {
        var f = Facing;
        return Position + new Vector2d(f.x * q.x - f.y * q.y, f.y * q.x + f.x * q.y);
    }

    /// <summary>Share of the side that faces <paramref name="from"/> which is not covered by plate, 0 to 1.</summary>
    public double Bare(Vector2d from, double headingOffset = 0)
    {
        if (Armour == null) return 1;
        var l = ToLocal(from);
        double mid = Math.Atan2(l.y, l.x) - headingOffset;
        int bare = 0;
        for (int i = -3; i <= 3; i++)
        {
            double a = mid + i * 0.21;
            if (!Armour.Contains(new Vector2d(Math.Cos(a), Math.Sin(a)) * (Radius * 0.92))) bare++;
        }
        return bare / 7.0;
    }

    /// <summary>
    /// The directions, seen from above, in which its body lies open: from there a strike goes through. For the sign on the floor.
    /// </summary>
    public IEnumerable<double> OpenDirections(int steps = 48)
    {
        for (int i = 0; i < steps; i++)
        {
            double a = Math.PI * 2 * i / steps;
            if (Bare(Position + new Vector2d(Math.Cos(a), Math.Sin(a)) * 2) >= 0.5) yield return a;
        }
    }

    /// <summary>A plate all around, open at the back over 80 degrees.</summary>
    public static GeneralPolygon2d WardenPlate() => Plate(140, true);
    /// <summary>Plate all round: nothing but the blade opens it.</summary>
    public static GeneralPolygon2d ClosedPlate() => Plate(173, false);

    private static GeneralPolygon2d Plate(double half, bool notch)
    {
        var pts = new List<Vector2d>();
        if (notch) pts.Add(new(-0.06, 0));
        double open = half * Math.PI / 180;
        for (int i = 0; i <= 14; i++)
        {
            double a = -open + 2 * open * i / 14, r = i % 2 == 0 ? 0.82 : 0.76;
            pts.Add(new Vector2d(Math.Cos(a), Math.Sin(a)) * r);
        }
        var p = new Polygon2d(pts);
        if (p.SignedArea < 0) p.Reverse();
        return new GeneralPolygon2d(p);
    }
}
