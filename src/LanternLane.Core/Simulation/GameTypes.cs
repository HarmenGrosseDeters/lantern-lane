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
    InvestigateNoise,
    FleeLight,
    SlowedBySalt,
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
/// Per-tick input for one player, decoupled from Godot/browser APIs.
/// </summary>
public readonly record struct PlayerInput(
    Vector2d Move,
    Vector2d Aim,
    bool InteractPressed,
    bool ToggleFlashlightPressed,
    bool ToggleUvPressed = false,
    bool SneakHeld = false,
    bool RunHeld = false,
    bool DropSaltPressed = false,
    bool CycleTrapPressed = false,
    bool ToggleMusicBoxPressed = false,
    bool TrapPressed = false)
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
    public LampMode LampMode { get; set; } = LampMode.Flashlight;
    public double Battery { get; set; } = 1.0;
    public bool IsFlickering { get; set; }
    public bool IsHidden { get; set; }
    public string? HiddenInSpotId { get; set; }
    public bool SeenByGhost { get; set; }
    public bool IsSneaking { get; set; }
    public bool IsRunning { get; set; }
    public double TemperatureC { get; set; } = 18.0;
    public bool BreathVisible { get; set; }
    public int EmfLevel { get; set; }
    public List<GeneralPolygon2d> LightCone { get; set; } = new();
    public List<GeneralPolygon2d> ReflectedCones { get; set; } = new();
    public Polygon2d NoisePolygon { get; set; } = new();
    public string? NearbyPrompt { get; set; }
}

public sealed record SimEvent(string Kind, string Message, Vector2d Position, double Time);

public sealed record SaltLineState(Vector2d Position, Vector2d Normal, bool Disturbed);

public sealed record MirrorState(string Id, string Label, Vector2d Center, double HalfWidth, double AngleRad)
{
    public Vector2d Tangent => new(Math.Cos(AngleRad), Math.Sin(AngleRad));
    public Vector2d Normal => new(-Math.Sin(AngleRad), Math.Cos(AngleRad));
    public Vector2d A => Center - Tangent * HalfWidth;
    public Vector2d B => Center + Tangent * HalfWidth;
}

public sealed record CrateState(string Id, double Width, double Height, Vector2d Center)
{
    public World.RectBox Bounds => new(Center.x - Width * 0.5, Center.y - Height * 0.5, Center.x + Width * 0.5, Center.y + Height * 0.5);
}
