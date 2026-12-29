using g3;
using LanternLane.Vigil.Core.Exact;

namespace LanternLane.Vigil.Core.Dance;

/// <summary>Inputs for one 60 Hz step of the 3D Geometric Sword Dance. Move is world-space XZ floor movement (mapped by camera/lock-on).</summary>
public readonly record struct DanceInput(Vector2d Move, double Look, bool Strike = false, bool Heavy = false, bool Guard = false, bool Evade = false, bool Shove = false);

public enum DanceState { Ready, Windup, Strike, Recovery, Evade, Guard, Deflect, Staggered, Reel, Down }

public enum DanceEvade { None, SlipLeft, SlipRight, Duck, Hop }

public enum DanceBlow
{
    None,
    QuickR,
    QuickL,
    QuickThrust,
    FlowCounter,
    Heavy,
    Finisher,
    Shove,
    SlipKick,
    DuckKick,
    HopKick,
    Thrust,
    HighSweep,
    HighBackhand,
    LowSweep,
    OverheadChop
}

public enum DanceEventKind
{
    Windup,
    Swing,
    Hit,
    HeavyHit,
    FinisherHit,
    ShoveHit,
    WallSlam,
    GuardClash,
    Deflected,
    GuardBroken,
    Graze,
    TempoUp,
    PostureBreak,
    PhaseTwo,
    HunterHurt,
    HunterDown,
    GuardDown,
    Evade,
    Step,
    Stone
}

public readonly record struct DanceEvent(
    DanceEventKind Kind,
    int Who,
    Vector3d At,
    Part Part = Part.Chest,
    double Amount = 0,
    Vector3d Along = default,
    Vector3d Swept = default);

public sealed record DanceBlowData(
    double Windup,
    double Strike,
    double Recovery,
    double Damage,
    double Posture,
    double Lunge,
    Pose Ready,
    Pose Middle,
    Pose End,
    bool Heavy = false,
    bool IsShove = false,
    double Knockback = 0);

/// <summary>One fighter in the 3D Sword Dance duel.</summary>
public sealed class DanceFighter
{
    public Vector2d Position, Velocity;
    public double Heading, Timer, ReelFor;
    public DanceState State;
    public DanceBlow Blow;
    public DanceBlowData? Data;
    public bool Spent;
    public DanceEvade EvadeKind;
    /// <summary>-1 left orbit, 0 none, +1 right orbit.</summary>
    public int EvadeArcDir;
    public Vector2d EvadeWay;
    public Pose Pose = DanceMoves.HunterRest;
    internal Pose From = DanceMoves.HunterRest;
    internal double Phase, Gait;
    internal double Nearest;
    public double Hp, Posture;
    public Body Body { get; internal set; }
    internal Body Next;

    public DanceFighter(Vector2d at, double heading, double size, double hp)
    {
        (Position, Heading, Hp) = (at, heading, hp);
        Body = new Body { Size = size };
        Next = new Body { Size = size };
    }

    public Vector2d Facing => new(Math.Cos(Heading), Math.Sin(Heading));
}
