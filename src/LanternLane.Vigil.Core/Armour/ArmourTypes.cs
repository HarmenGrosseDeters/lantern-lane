using g3;
using LanternLane.Vigil.Core.Exact;

namespace LanternLane.Vigil.Core.Armour;

/// <summary>What the hunter wants in this step. Move is a direction on the floor, Look the way the camera looks, AimAt how high it looks at the guard's distance.</summary>
public readonly record struct SwiftInput(Vector2d Move, double Look, double AimAt = 1.2, bool Strike = false, bool Heavy = false, bool Dodge = false, bool Glare = false);

public enum SwiftState { Ready, Windup, Strike, Recovery, Dodge, Glare, Reel, Insight, Down }

public enum SwiftBlow { None, Right, Left, Heavy, Sweep, Backhand, Chop, Thrust }

/// <summary>Something the hunter does again and again: a way to answer his blows, or always the same place.</summary>
public enum SwiftHabit { None, Left, Right, Back, Through, Glare, Place }

public enum SwiftEventKind
{
    Windup, Swing, Dent, Torn, PlateOff, Wound, Dark, Clash, Stone, HunterHurt, HunterDown, GuardDown, Dodge, Glare, Dazzled, Shielded, Learned, Forgot,
    Step, WeaponLost, Near
}

/// <summary>
/// Who: 0 the hunter, 1 the guard, whoever does it (or, for wounds, has it). Along is the blade at the touch and Swept the way it moved: together they are
/// the plane of a cut.
/// </summary>
public readonly record struct SwiftEvent(SwiftEventKind Kind, int Who, Vector3d At, Part Part = Part.Chest, double Amount = 0, Vector3d Along = default, Vector3d Swept = default);

/// <summary>How a blow goes: how long it shows itself, strikes and leaves the striker open, how far it carries him, and its three postures.</summary>
public sealed record SwiftData(double Windup, double Strike, double Recovery, double Damage, double Lunge, Pose Ready, Pose Middle, Pose End);

/// <summary>A dent where a blade landed, in the part's own measure, on the surface of the whole plate.</summary>
public readonly record struct Dent(Part Part, Vector3d At, Vector3d Along, double Deep);

/// <summary>One plate, and the share of light the ghost has under it.</summary>
public sealed class PlateState(double tears, double share)
{
    /// <summary>What it has taken, and how much of that it takes until light comes out.</summary>
    public double Wear;
    public readonly double Tears = tears, Share = share;
    public double Light = share;
    public bool Off;
    public bool Torn => !Off && Wear >= Tears;
    public bool Dark => Light <= 0;
    public readonly List<Dent> Dents = new();
}

/// <summary>One of the two in the fight.</summary>
public sealed class SwiftFighter
{
    public Vector2d Position, Velocity;
    public double Heading, Timer, ReelFor;
    public SwiftState State;
    public SwiftBlow Blow;
    public SwiftData? Data;
    /// <summary>Whether the blow under way has already landed.</summary>
    public bool Spent;
    public Pose Pose = SwiftMoves.HunterRest;
    internal Pose From = SwiftMoves.HunterRest;
    internal double Phase, Gait;
    internal Vector2d Way;
    internal double Nearest;
    public Body Body { get; internal set; }
    internal Body Next;

    public SwiftFighter(Vector2d at, double heading, double size)
    {
        (Position, Heading) = (at, heading);
        Body = new Body { Size = size };
        Next = new Body { Size = size };
    }

    public Vector2d Facing => new(Math.Cos(Heading), Math.Sin(Heading));
}
