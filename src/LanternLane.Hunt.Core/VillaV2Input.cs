namespace LanternLane.Hunt.Core;

public readonly record struct VillaV2PlayerInput(
    double MoveX = 0.0,
    bool UpHeld = false,
    bool UpPressed = false,
    bool DownHeld = false,
    bool DownPressed = false,
    bool JumpPressed = false,
    bool JumpHeld = false,
    double AimX = 0.0,
    double AimY = 0.0,
    bool HasAim = false,
    bool BeamHeld = false,
    bool InstrumentHeld = false,
    bool UsePressed = false,
    bool HookPressed = false,
    bool PartnerTogglePressed = false,
    bool TrapPressed = false,
    bool PokePressed = false); // a tap on a playful thing: does that and nothing else (villa)

public readonly record struct VillaV2FrameInput(
    VillaV2PlayerInput Player1,
    VillaV2PlayerInput Player2,
    bool Player2Active = false);

/// <summary>
/// Strict instrument-only perception snapshot for Villa Hunt v2 (ZERO hidden ghost coordinates leaked).
/// </summary>
public readonly record struct VillaV2SensorView(
    double Time,
    VillaRoundOutcome Outcome,
    int Flames,
    int TrapsCarried,
    int PlayerLayer,
    double PlayerX,
    double PlayerY,
    int PlayerOnStairId,
    int PartnerLayer,
    double PartnerX,
    double PartnerY,
    bool PartnerWaiting,
    bool IsSettingTrap,
    double TrapSetProgress,
    bool IsSlidingSecret,
    double SecretSlideProgress,
    int ThermometerStep,
    EarDirection EarReading,
    bool EarReady,
    VillaSoundCue LastSound,
    bool GhostVisibleNow,
    double VisibleGhostX,
    double VisibleGhostY,
    bool GhostInTugOfWar,
    int TugLungeState,
    int TugLungeDir,
    bool GhostHuntingNow,
    bool PlayerInLitLamp,
    int[] TrappedSpotIds,
    int[] LitLampIds,
    bool[] DoorOpenStates,
    bool TrapdoorOpen,
    bool[] SecretPassageOpened,
    VillaFootprint[] LitFootprints);
