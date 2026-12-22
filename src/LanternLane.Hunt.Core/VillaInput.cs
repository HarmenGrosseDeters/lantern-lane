namespace LanternLane.Hunt.Core;

public readonly record struct VillaPlayerInput(
    double MoveX = 0.0,
    bool JumpPressed = false,
    bool JumpHeld = false,
    bool DropDown = false,
    double AimX = 0.0,
    double AimY = 0.0,
    bool HasAim = false,
    bool BeamHeld = false,
    bool InstrumentHeld = false,
    bool UsePressed = false,
    bool HookPressed = false,
    bool PartnerTogglePressed = false);

public readonly record struct VillaFrameInput(
    VillaPlayerInput Player1,
    VillaPlayerInput Player2,
    bool Player2Active = false);

public enum VillaGhostPhase
{
    Calm = 0,
    Fleeing = 1,
    Hunting = 2,
    TrappedTugOfWar = 3,
    Caught = 4,
    Lost = 5
}

public enum VillaRoundOutcome
{
    InProgress = 0,
    Won = 1,
    Lost = 2
}

public enum EarDirection
{
    None = 0,
    Here = 1,
    Left = 2,
    Right = 3,
    Up = 4,
    Down = 5,
    UpLeft = 6,
    UpRight = 7,
    DownLeft = 8,
    DownRight = 9
}

public enum VillaHookState
{
    Idle = 0,
    Extending = 1,
    HoldingLever = 2,
    Retracting = 3
}

public enum VillaSignKind
{
    None = 0,
    GhostSound = 1,
    LampBlowout = 2,
    DoorSlam = 3,
    GhostVisible = 4,
    FootprintSeen = 5
}

public readonly record struct VillaSoundCue(
    VillaSignKind Kind,
    double Pan,       // -1 = far left, 0 = centered, +1 = far right
    double Loudness,  // 0..1
    double Time,
    int RoomIndex);

public readonly record struct VillaFootprint(
    double X,
    double Y,
    double DirX,
    bool IsLeft,
    double Age,
    double MaxAge);

/// <summary>
/// Strict instrument-only perception snapshot for human HUD and fair bots.
/// Intentionally exposes ZERO true ghost coordinates, hidden spot IDs, or favourite lists!
/// </summary>
public readonly record struct VillaSensorView(
    double Time,
    VillaRoundOutcome Outcome,
    int Flames,
    int TrapsCarried,
    double PlayerX,
    double PlayerY,
    double PartnerX,
    double PartnerY,
    bool PartnerWaiting,
    bool IsSettingTrap,
    double TrapSetProgress,
    int ThermometerStep,           // 0..3 when raised (or -1 if not raised)
    EarDirection EarReading,       // Direction only, valid after partner still >= 1 s
    bool EarReady,
    VillaSoundCue LastSound,
    bool GhostVisibleNow,          // True ONLY when currently revealed (beam/fleeing/hunting/trapped)
    double VisibleGhostX,          // NaN unless GhostVisibleNow
    double VisibleGhostY,          // NaN unless GhostVisibleNow
    bool GhostInTugOfWar,
    int TugLungeState,             // 0=calm, 1=lean warning, 2=lunging
    int TugLungeDir,               // -1 or +1
    bool GhostHuntingNow,
    bool PlayerInLitLamp,
    int[] TrappedSpotIds,
    int[] LitLampIds,
    VillaFootprint[] LitFootprints);
