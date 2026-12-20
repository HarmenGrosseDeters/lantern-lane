using g3;

namespace LanternLane.Core.Simulation;

public enum PlayerRole
{
    Lighter,
    Tinkerer
}

public enum GhostState
{
    Patrol,
    Spotted,
    Trapped
}

public enum RunStatus
{
    Playing,
    Caught
}

public enum TrapState
{
    Carried,
    Armed,
    Triggered
}

/// <summary>
/// Per-tick input for one player, decoupled from Godot/gamepad APIs.
/// </summary>
public readonly record struct PlayerInput(
    Vector2d Move,
    Vector2d Aim,
    bool InteractPressed,
    bool ToggleFlashlightPressed)
{
    public static PlayerInput Empty => new(Vector2d.Zero, Vector2d.Zero, false, false);
}

public sealed record PlayerState
{
    public int Id { get; init; }
    public PlayerRole Role { get; init; }
    public string Name { get; init; } = "";
    public Vector2d Position { get; set; }
    public Vector2d Aim { get; set; } = Vector2d.AxisY;
    public bool FlashlightOn { get; set; } = true;
    public bool IsHidden { get; set; }
    public string? HiddenInSpotId { get; set; }
    public bool SeenByGhost { get; set; }
    public List<GeneralPolygon2d> LightCone { get; set; } = new();
    public string? NearbyPrompt { get; set; }
}

public sealed record SimEvent(string Kind, string Message, Vector2d Position, double Time);
