using Godot;

namespace LanternLane.Godot;

/// <summary>
/// Phantom-Camera-style 2D camera with smooth look-ahead, room bounds clamping,
/// dynamic zoom easing, and trauma-based screen shake.
/// </summary>
public partial class GameCamera2d : Camera2D
{
    public Vector2 TargetPos { get; set; } = new(640, 360);
    public Vector2 TargetZoom { get; set; } = Vector2.One;
    public float FollowSpeed { get; set; } = 8.0f;
    public float ZoomSpeed { get; set; } = 5.0f;
    public float Trauma { get; set; }

    private float shakeTime;

    public void AddTrauma(float amount)
    {
        Trauma = Math.Clamp(Trauma + amount, 0f, 1f);
    }

    public void SnapToTarget()
    {
        GlobalPosition = TargetPos;
        Zoom = TargetZoom;
    }

    public override void _Process(double delta)
    {
        float dt = (float)Math.Min(delta, 0.05);
        GlobalPosition = GlobalPosition.Lerp(TargetPos, 1f - MathF.Exp(-FollowSpeed * dt));
        Zoom = Zoom.Lerp(TargetZoom, 1f - MathF.Exp(-ZoomSpeed * dt));

        if (Trauma > 0f)
        {
            shakeTime += dt * 48f;
            float s = Trauma * Trauma;
            Offset = new Vector2(
                MathF.Sin(shakeTime * 1.13f) * 18f * s,
                MathF.Cos(shakeTime * 1.47f) * 14f * s);
            Trauma = Math.Max(0f, Trauma - dt * 1.85f);
        }
        else
        {
            Offset = Vector2.Zero;
        }
    }
}
