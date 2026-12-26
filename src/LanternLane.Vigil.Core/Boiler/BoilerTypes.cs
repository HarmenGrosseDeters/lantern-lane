using g3;

namespace LanternLane.Vigil.Core.Boiler;

/// <summary>The four stages of the 3D boiler cellar trial (docs/vigil/boiler-3d-trial.md).</summary>
public enum BoilerStage
{
    /// <summary>Empty cellar with no enemies: play with light, reflections, two-height curbs and the placed lantern.</summary>
    Sandbox = 0,
    /// <summary>One Boiler Ghost: 2-bounce white-hot slits, magnetic splitting, placed lantern and frozen projectiles.</summary>
    LightBilliard = 1,
    /// <summary>Adds wall-reaching floor shadows and blade shadow-pinning that swings the ghost around the blade.</summary>
    ShadowPin = 2,
    /// <summary>One moth and the armoured Küster in the same cellar, with full friendly fire and live dropped-plate mirrors.</summary>
    Chaos = 3
}

/// <summary>One step of player input. Slit, Ring, Blade and Lantern are edge/hold inputs; Walk is in room metres.</summary>
public readonly record struct BoilerInput(
    Vector2d Walk,
    Vector2d Aim,
    bool Slit,
    bool Ring,
    bool Shadow,
    bool Blade = false,
    bool Lantern = false);

public enum BoilerGhostState { Drift, Gather, Lunge, Reel, Inhale, Hurl, Dead }

public enum BoilerMothState { Orbit, Windup, Dive, Stunned, Dead }

public enum BoilerKusterState { Patrol, HuntLantern, Windup, Swing, PoleStuck, Stunned, Recover, Freed }

public enum BoilerEventKind
{
    SlitCharged,
    SlitBurns,
    SlitHot,
    Cut,
    Banked,
    GhostSplit,
    GhostSnagged,
    GhostReunited,
    RingCast,
    Caught,
    Freed,
    ShadowBroke,
    Blocked,
    BallFrozen,
    BallReleased,
    TurnedBack,
    Thrown,
    Bounced,
    Bitten,
    Wail,
    Slip,
    BladePlanted,
    BladeTaken,
    LanternDropped,
    LanternThrown,
    LanternClink,
    LanternPickedUp,
    LanternSnuffed,
    LanternSpark,
    LanternRelit,
    PressureBurst,
    SabreCut,
    ShadowPinned,
    PinSlam,
    PinBroken,
    ShadowSevered,
    MothDive,
    MothDropped,
    MothHitKuster,
    MothDead,
    KusterReflected,
    KusterPlateOff,
    KusterPoleStuck,
    KusterPoleCut,
    KusterSwing,
    KusterWound,
    KusterFreed,
    Hurt,
    Won,
    Lost
}

public readonly record struct BoilerEvent(BoilerEventKind Kind, Vector2d At, double Amount = 0, int Extra = 0);

/// <summary>A segment of a slit ray, carrying bounce index and whether round copper fanned it out.</summary>
public readonly record struct SlitLeg(Vector2d From, Vector2d To, bool Weak, int Turn, bool Hot, bool FromKuster = false);

/// <summary>One polygon patch of the slit's light, tagged by bounce count and heat.</summary>
public readonly record struct SlitPatch(GeneralPolygon2d Shape, bool Weak, int Turn, bool Hot, bool FromKuster = false);

/// <summary>A glowing light ball hurled by the Boiler Ghost; freezes inside the hunter's shadow wedge.</summary>
public sealed class BoilerBall
{
    public Vector2d At;
    public Vector2d Velocity;
    public bool Turned;
    public bool Frozen;
    public double Age;
}

/// <summary>A low curb or pipe channel (0.46 m tall): blocks walking always, blocks light only when the lantern sits on the floor.</summary>
public sealed record LowObstacle(int Id, Polygon2d Polygon, double Height);

/// <summary>A bright reflection spot left on brass, copper, or armour that lures the moth like a laser pointer.</summary>
public sealed class LightHotspot
{
    public Vector2d At;
    public double Life;
    public bool OnKuster;
}

/// <summary>A stripped Küster armour plate lying on the cellar floor as a live flat mirror segment.</summary>
public sealed record DroppedPlate(int Id, Segment2d Mirror, Vector2d Facing);

/// <summary>Active shadow-pin tether: the pinned enemy must remain on the segment between the lantern and the planted blade.</summary>
public sealed class ShadowPinState
{
    /// <summary>0 = Boiler Ghost, 1 = Küster.</summary>
    public int Target;
    /// <summary>Preferred radial distance from the planted blade along the ray toward the lantern.</summary>
    public double Distance;
    /// <summary>Accumulated strain seconds; snaps free at <see cref="BoilerFight.PinMaxStrain"/>.</summary>
    public double Strain;
    /// <summary>Cooldown before another stone-slam impact triggers.</summary>
    public double SlamRest;
}

/// <summary>Second half of a Boiler Ghost split cleanly down the middle by a slit.</summary>
public sealed class SplitGhostHalf
{
    public Vector2d Position;
    public Vector2d Velocity;
    public Polygon2d Body = null!;
    public double Timer;
    public bool Snagged;
}

/// <summary>Stage 3 moth: tracks the brightest visible light spot (reflection hotspot > placed lantern > carried lantern).</summary>
public sealed class BoilerMoth
{
    public Vector2d Position;
    public Vector2d Velocity;
    public Vector2d DiveDir;
    public Vector2d LastLight;
    public double Heading;
    public double Timer;
    public double Cooldown = 1.4;
    public int Hp = 2;
    public BoilerMothState State = BoilerMothState.Orbit;
    public bool Alive => State != BoilerMothState.Dead;
}

/// <summary>Stage 3 armoured Küster: three reflective plates (no HP bar), pole that sticks in pillars, hunts placed lanterns.</summary>
public sealed class BoilerKuster
{
    public Vector2d Position;
    public Vector2d Velocity;
    public Vector2d AttackDir = new(-1, 0);
    public Vector2d? StuckAt;
    public double Heading = Math.PI;
    public double Timer;
    public double Cooldown = 1.6;
    public double PoleReach = 2.55;
    public bool PoleCut;
    public int Plates = 3;
    public double InnerLight = 1.0;
    public double Flash;
    public double HoodGlow;
    public bool HasHit;
    public bool SideSwing = true;
    public int Swings;
    public BoilerKusterState State = BoilerKusterState.Patrol;
    public bool Alive => State != BoilerKusterState.Freed;
}
