namespace LanternLane.Hunt.Core;

public readonly record struct PlayerInput(
    double MoveX = 0.0,
    bool JumpPressed = false,
    bool JumpHeld = false,
    double AimX = 0.0,
    double AimY = 0.0,
    bool HasAim = false,
    bool FocusHeld = false,
    bool ActionPressed = false,
    bool UsePressed = false,
    bool SmartHook = false);

public readonly record struct HuntFrameInput(
    PlayerInput Lighter,
    PlayerInput Tinkerer,
    bool SwapPressed = false,
    bool Player2Active = false);

public enum HuntTargetKind
{
    None = 0,
    Sheet = 1,
    Lamp = 2,
    Door = 3,
    Ghost = 4
}

public readonly record struct HuntTargetHint(
    HuntTargetKind Kind,
    int Index,
    double X,
    double Y);

public enum GhostPhase
{
    Hidden = 0,
    Revealed = 1,
    Fleeing = 2,
    Cornered = 3,
    Tired = 4,
    Caught = 5,
    Complete = 6
}

public enum HookState
{
    Idle = 0,
    Extending = 1,
    LatchedSheet = 2,
    LatchedDoor = 3,
    LatchedGhost = 4,
    Retracting = 5
}
