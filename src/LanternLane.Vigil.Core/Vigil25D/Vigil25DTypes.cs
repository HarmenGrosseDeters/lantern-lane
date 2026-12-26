using g3;

namespace LanternLane.Vigil.Core.Vigil25D;

public enum Vigil25DZone
{
    StreetApproach = 0,
    EntranceHall = 1,
    Conservatory = 2
}

public enum TrickForm
{
    SabreLantern = 0,
    ClockworkStaff = 1
}

public enum Enemy25DKind
{
    WellDrowned = 0,
    HallGuard = 1,
    CenserServer = 2,
    ShadowLurker = 3,
    LanternMoth = 4
}

public enum Enemy25DState
{
    Idle = 0,
    Patrol = 1,
    Windup = 2,
    Attack = 3,
    Recover = 4,
    Staggered = 5,
    Launched = 6,
    Dead = 7
}

public readonly record struct Input25D(
    double MoveX,
    bool Jump,
    bool Dash,
    bool Strike,
    bool Parry,
    bool Transform,
    bool DownHeld = false);

public readonly record struct Platform25D(
    double X0,
    double X1,
    double TopY,
    double Thickness,
    bool OneWay = false,
    bool HasUnderside = true);

public sealed class Enemy25D
{
    public int Id { get; init; }
    public Enemy25DKind Kind { get; init; }
    public Vigil25DZone Zone { get; init; }
    public Vector2d Position { get; set; }
    public Vector2d Velocity { get; set; }
    public double HomeX { get; init; }
    public int Facing { get; set; } = -1;
    public int Hp { get; set; }
    public int MaxHp { get; init; }
    public double HalfWidth { get; init; }
    public double Height { get; init; }
    public bool Flying { get; init; }
    public Enemy25DState State { get; set; } = Enemy25DState.Patrol;
    public double StateTime { get; set; }
    public double WindupDuration { get; set; }
    public double Cooldown { get; set; }
    public double Flash { get; set; }
    public double Tumble { get; set; }
    public double LaunchLeft { get; set; }
    public int DominoChain { get; set; }
    public bool HasHitHunter { get; set; }
    public HashSet<int> HitEnemies { get; } = new();

    public bool Alive => State != Enemy25DState.Dead;
    public bool InParryFlash => State == Enemy25DState.Windup && WindupDuration > 0 && (WindupDuration - StateTime) <= 0.34;
    public double WindupProgress => State == Enemy25DState.Windup && WindupDuration > 0 ? Math.Clamp(StateTime / WindupDuration, 0, 1) : 0;
}

public sealed class Orb25D
{
    public int OwnerId { get; init; }
    public Vector2d Position { get; set; }
    public Vector2d Velocity { get; set; }
    public bool Reflected { get; set; }
    public double Age { get; set; }
}

public enum Event25DKind
{
    Jump,
    Dash,
    Transform,
    Strike,
    ChargedLaunch,
    ParryStart,
    ParrySuccess,
    OrbReflect,
    EmberRallyHealed,
    EnemyWindup,
    EnemyAttack,
    EnemyHit,
    DominoCrash,
    WallSlam,
    FriendlyFire,
    EnemyKilled,
    HunterHurt,
    ZoneChanged
}

public readonly record struct Event25D(
    Event25DKind Kind,
    Vector2d At,
    int Dir = 1,
    int Amount = 0,
    string Label = "");
