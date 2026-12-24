using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// One step of input. <see cref="Aim"/> is a point in the room, not a direction: holding <see cref="CutHeld"/> and moving it draws
/// the stroke. Strike, Dodge and Glare are presses, the others are held. <see cref="BladeHeld"/> is one button for both blows: let go at
/// once it strikes, kept down or drawn along it becomes the cut, and the stroke begins where the button went down. <see cref="Flash"/>
/// says that the open lantern is to let its charge out now, however long it had been closed.
/// </summary>
public readonly record struct DuelInput(
    Vector2d Move,
    Vector2d Aim,
    bool Strike = false,
    bool CutHeld = false,
    bool Dodge = false,
    bool Glare = false,
    bool SaltHeld = false,
    bool ShutterHeld = false,
    bool BladeHeld = false,
    bool Flash = false);

public enum HunterState { Free, Dodge, Glare, Strike, DrawCut, Cut, Hurt, Down, Drop }

public enum DuelEventKind
{
    Step, Swing, CutSwing, Dodge, Glare, Glared,
    Wound, Clang, Nothing,
    ArmourCut, ArmourFell, StoneCut, StoneFell, StoneShattered, ChunkHit,
    HunterHurt, HunterDown,
    SaltScattered, SealClosed, SealFizzled, SealBurnt,
    Swallowed, Freed, Pinned, Caught,
    Windup, Crouch, GhostStrike, Leap, LearnedHabit, LurkerCame, GhostGone, Won, ShutterClosed, ShutterOpened,
    /// <summary>The glare of the lantern has blinded the ghost: it reels round and its open side faces the hunter.</summary>
    Opened,
    /// <summary>A piece of its plate has come off: it reels, with the hole towards the hunter.</summary>
    Staggered,
    /// <summary>It had expected the glare and shields its eyes: the blow is broken off, but nothing opens.</summary>
    Braced,
    /// <summary>The blow landed on a hunter whose glare was already over.</summary>
    GlaredTooEarly,
    /// <summary>The lantern is closed: no glare comes out of it.</summary>
    GlareShut,
    /// <summary>The moment was right, but the cone did not reach the eyes; the amount is 1 if stone was in the way.</summary>
    GlareAstray,
    /// <summary>A good glare has charged the lantern; the amount is the charge.</summary>
    LanternCharged,
    LanternFlash,
    /// <summary>The shutter was blinked, but there was not enough charge.</summary>
    LanternEmpty,
    Dazzled,
    /// <summary>The lantern was opened close to a ghost that was still searching.</summary>
    Startled,
    /// <summary>The same, but the ghost knew what to expect: the hunter's last answers were all alike.</summary>
    Unmoved,
    /// <summary>A dodge began where the blow would have landed, and it missed.</summary>
    Evaded,
    DoorOpened,
    /// <summary>The head of a pole hit the floor in a heavy blow; the amount is how hard.</summary>
    FloorStruck,
    /// <summary>A block of a fallen pillar hangs over the head of the verger.</summary>
    StoneLifted,
    /// <summary>It has come down, on the floor, on a pillar or on himself.</summary>
    StoneLanded,
    /// <summary>A lesson is over; the amount says which.</summary>
    Learned,
    /// <summary>The bell-ringer lets out a ring of sound that stops at pillars.</summary>
    SoundToll,
    /// <summary>A salt ring around the hunter stopped a sound ring and broke.</summary>
    SoundBlocked,
    /// <summary>The blind bell-ringer was cut from behind while lured or open and is stunned.</summary>
    BackstabStun,
    /// <summary>The ghost gives up this part of the fight and runs.</summary>
    Fled,
    /// <summary>It tears open what bars its way.</summary>
    GrilleTorn,
    /// <summary>A piece of its plate lies there for the hunter.</summary>
    PlateLeft,
    /// <summary>The hunter has picked it up; the amount is the share of a blow it takes.</summary>
    PlateTaken,
    /// <summary>The hunter steps off a ledge; the amount is how deep it goes.</summary>
    Dropped,
    /// <summary>They have landed, and everybody near has heard it.</summary>
    Landed,
    /// <summary>A wave in the floor has broken at a pillar and left a slab standing up.</summary>
    FloorRaised,
    /// <summary>That slab has fallen back.</summary>
    FloorSettled,
    /// <summary>The bell-ringer has tripped over one; the amount is how long she reels.</summary>
    Stumbled,
    /// <summary>The lantern was closed before a moth that was about to dive, and it has dropped to the floor.</summary>
    MothFell,
    /// <summary>The Küster's pole sticks in a pillar; the amount is for how long.</summary>
    PoleStuck,
    /// <summary>He has pulled it out.</summary>
    PoleFree,
    /// <summary>The shaft is cut; the amount is how much he has lost.</summary>
    PoleCut,
    /// <summary>He has been caught often enough and does not swing beside this stone.</summary>
    MindsStone
}

public sealed record DuelEvent(DuelEventKind Kind, Vector2d At, double Amount = 0);

/// <summary>An expanding ring of sound cast by the bell-ringer; clipped by Visibility2d so pillars throw sound shadows.</summary>
public sealed class SoundRing
{
    public required Vector2d Origin { get; init; }
    public required Polygon2d? SoundField { get; init; }
    public required int AttackerId { get; init; }
    public double MinRadius { get; init; } = 0.6;
    public double MaxRadius { get; init; } = 5.5;
    public double Width { get; init; } = 0.35;
    public double Duration { get; init; } = 0.80;
    public double Damage { get; init; } = 18;
    public double Push { get; init; } = 1.5;
    public double Age { get; set; }
    public double Radius { get; set; } = 0.6;
    public bool HasHitHunter { get; set; }
    /// <summary>Where stone will stop its wave in the floor, and how far it has to run there.</summary>
    internal IReadOnlyList<(double Far, Vector2d At)> Breaks { get; init; } = Array.Empty<(double, Vector2d)>();
    internal double RaisedTo { get; set; }
}

/// <summary>A piece the blade has cut off. It slides off, hits what is in its way once, and stays as rubble.</summary>
public sealed class CutPiece
{
    public int Id { get; init; }
    public required Polygon2d Ring { get; init; }
    public bool Iron { get; init; }
    public double Bottom { get; init; }
    /// <summary>The heavy blow that broke it off, or null for a piece cut by the blade.</summary>
    public StoneBreak? Break { get; init; }
    public Vector2d Shift { get; set; }
    public Vector2d Velocity { get; set; }
    public double Age { get; set; }
    public HashSet<int> Hit { get; } = new();
    public Polygon2d Now
    {
        get
        {
            var p = new Polygon2d(Ring);
            p.Translate(Shift);
            return p;
        }
    }
}

public sealed class SaltSeal
{
    public required Polygon2d Ring { get; init; }
    public double Area { get; init; }
    /// <summary>1 for a ring tight around the ghost, falling with the area.</summary>
    public double Power { get; init; }
    public double Life { get; set; }
    public double FullLife { get; init; }
    public int Holds { get; set; }
    /// <summary>A ring closed around the hunter stops one sound ring and then breaks.</summary>
    public bool HunterShield { get; init; }
}

/// <summary>Optional general hooks for larger multi-room levels, multiple light sources, pack lurkers, and external geometry sync.</summary>
public sealed record DuelHooks(
    VigilLevelGeometry? Level = null,
    Func<Vector2d, bool, LightField>? ComputeLight = null,
    Action? OnGeometryChanged = null,
    bool LargeLevel = false,
    bool PackLurkers = false);

public sealed record DuelRoom(Polygon2d Outer, IReadOnlyList<LevelObstacle> Pillars, Vector2d Hunter, Vector2d Warden, Vector2d? Door = null, Loft? Loft = null)
{
    /// <summary>Where one can drop from a raised floor to the ground.</summary>
    public Ledge? Ledge { get; init; }

    /// <summary>Lurkers look for a way through the dark, and walls beside them do not lead them astray. The old arenas stay as they were measured.</summary>
    public bool DarkWays { get; init; }

    /// <summary>
    /// A room from docs/vigil/rooms.json: "outer", "pillars" (can be cut), "walls" (cannot), "start", and the places of "ghosts".
    /// </summary>
    public static DuelRoom FromJson(string json, string name)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var room = doc.RootElement.GetProperty(name);
        static Vector2d Point(System.Text.Json.JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble());
        IEnumerable<LevelObstacle> Stones(string key, string title, ObstacleKind kind, int first) => room.GetProperty(key).EnumerateArray()
            .Select((ring, i) => VigilLevelGeometry.CreateObstacle(first + i, title, kind, ring.EnumerateArray().Select(Point).ToArray(), 2.1));
        var stones = Stones("pillars", "Pfeiler", ObstacleKind.BrittlePillar, 1).ToList();
        stones.AddRange(Stones("walls", "Mauer", ObstacleKind.SolidWall, 1 + stones.Count).ToList());
        return new DuelRoom(new Polygon2d(room.GetProperty("outer").EnumerateArray().Select(Point)), stones, Point(room.GetProperty("start")),
            Point(room.GetProperty("ghosts")[0].GetProperty("at")));
    }

    /// <summary>The choir with a side chapel in the east: stairs lead up from its foot to a loft that looks down into the choir.</summary>
    public static DuelRoom ChoirWithLoft()
    {
        var choir = Choir();
        var outer = new Polygon2d(new[]
        {
            new Vector2d(2.4, 0), new(15.6, 0), new(18, 2.4), new(21.6, 2.4), new(21.6, 11.0), new(18.6, 11.0), new(18.6, 4.9), new(18, 4.9),
            new(18, 10.6), new(15.6, 13), new(2.4, 13), new(0, 10.6), new(0, 2.4)
        });
        return choir with { Outer = outer, Loft = new Loft(new(21.6, 4.9), new(0, 1), 3.0, 2.8, 3.3, 1.5) };
    }

    /// <summary>A chapel choir: 18 by 13 with cut corners and four pillars.</summary>
    public static DuelRoom Choir()
    {
        var outer = new Polygon2d(new[]
        {
            new Vector2d(2.4, 0), new(15.6, 0), new(18, 2.4), new(18, 10.6), new(15.6, 13), new(2.4, 13), new(0, 10.6), new(0, 2.4)
        });
        var at = new[] { new Vector2d(5.4, 4.1), new(12.6, 4.1), new(5.4, 8.9), new(12.6, 8.9) };
        var pillars = at.Select((c, i) => VigilLevelGeometry.CreateObstacle(1 + i, "Pfeiler", ObstacleKind.BrittlePillar,
            Enumerable.Range(0, 8).Select(k => c + new Vector2d(Math.Cos(Math.PI / 8 + k * Math.PI / 4), Math.Sin(Math.PI / 8 + k * Math.PI / 4)) * 0.85).ToArray(), 2.1)).ToList();
        return new DuelRoom(outer, pillars, new Vector2d(9, 2.6), new Vector2d(9, 10.4));
    }
}
