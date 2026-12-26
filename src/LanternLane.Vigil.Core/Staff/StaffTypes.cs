using g3;

namespace LanternLane.Vigil.Core.Staff;

public enum StaffMode
{
    Playground = 0,
    Wave1 = 1,
    Wave2 = 2,
    Wave3 = 3
}

public enum StaffEnemyKind
{
    Charger = 0,
    Warden = 1,
    Slinger = 2
}

public enum StaffEnemyState
{
    Spawn = 0,
    Approach = 1,
    Windup = 2,
    Attack = 3,
    Recover = 4,
    Staggered = 5,
    Launched = 6,
    Dead = 7
}

public readonly record struct StaffInput(
    Vector2d Walk,
    Vector2d Aim,
    bool Strike,
    bool Parry,
    bool Dash);

public sealed class StaffEnemy
{
    public int Id { get; init; }
    public StaffEnemyKind Kind { get; init; }
    public Vector2d Position { get; set; }
    public Vector2d Velocity { get; set; }
    public double Heading { get; set; }
    public int Hp { get; set; }
    public int MaxHp { get; init; }
    public double Radius { get; init; }
    public StaffEnemyState State { get; set; } = StaffEnemyState.Spawn;
    public double StateTime { get; set; }
    public double WindupDuration { get; set; }
    public double Cooldown { get; set; }
    public double Flash { get; set; }
    public double Tumble { get; set; }
    public Vector2d AttackDir { get; set; } = new(1, 0);
    public double AttackLength { get; set; }
    public double AttackMoved { get; set; }
    public bool HasHitHunter { get; set; }
    public HashSet<int> HitEnemies { get; } = new();

    // Flying-missile / Domino state
    public double LaunchLeft { get; set; }
    public int DominoChain { get; set; }
    public bool LaunchedByPlayer { get; set; }

    public bool Alive => State != StaffEnemyState.Dead;
    public bool InParryFlashWindow => State == StaffEnemyState.Windup && WindupDuration > 0 && (WindupDuration - StateTime) <= 0.36;
    public double WindupProgress => State == StaffEnemyState.Windup && WindupDuration > 0 ? Math.Clamp(StateTime / WindupDuration, 0, 1) : 0;
}

public sealed class StaffOrb
{
    public int OwnerId { get; init; }
    public Vector2d Position { get; set; }
    public Vector2d Velocity { get; set; }
    public bool Reflected { get; set; }
    public double Age { get; set; }
}

public enum StaffEventKind
{
    Dash,
    Strike,
    ChargedLaunch,
    ParryStart,
    ParrySuccess,
    ParryOrbReflect,
    ParryChargerDeflect,
    EnemyWindup,
    EnemyAttack,
    EnemyHit,
    DominoCrash,
    WallSlam,
    FriendlyFireHit,
    EnemyKilled,
    OrbExplode,
    HunterHurt,
    WaveCleared,
    WaveStarted,
    Won,
    Lost
}

public readonly record struct StaffEvent(
    StaffEventKind Kind,
    Vector2d At,
    Vector2d Dir = default,
    int Amount = 0,
    int Chain = 0,
    string Label = "");
