using Godot;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Smooth top-down Soulslite camera with subtle aim look-ahead, parry/shatter zoom punch, and trauma shake.
/// </summary>
public partial class VigilCamera2d : Camera2D
{
    public Vector2 TargetPos { get; set; }
    public Vector2 BaseZoom { get; set; } = new(1.0f, 1.0f);
    public float FollowSpeed { get; set; } = 7.5f;
    public float Trauma { get; set; }
    private float zoomPunch;
    private float shakeClock;

    public void AddTrauma(float amount) => Trauma = Math.Clamp(Trauma + amount, 0f, 1f);
    public void AddZoomPunch(float amount) => zoomPunch = Math.Clamp(zoomPunch + amount, 0f, 0.14f);

    public void SnapToTarget()
    {
        GlobalPosition = TargetPos;
        Zoom = BaseZoom;
    }

    public override void _Process(double delta)
    {
        float dt = (float)Math.Min(delta, 0.05);
        GlobalPosition = GlobalPosition.Lerp(TargetPos, 1f - MathF.Exp(-FollowSpeed * dt));

        zoomPunch = MathF.Max(0f, zoomPunch - dt * 0.48f);
        var desiredZoom = BaseZoom * (1f + zoomPunch);
        Zoom = Zoom.Lerp(desiredZoom, 1f - MathF.Exp(-14f * dt));

        if (Trauma > 0f)
        {
            shakeClock += dt * 52f;
            float s = Trauma * Trauma;
            Offset = new Vector2(
                MathF.Sin(shakeClock * 1.17f) * 16f * s,
                MathF.Cos(shakeClock * 1.51f) * 13f * s);
            Trauma = MathF.Max(0f, Trauma - dt * 2.1f);
        }
        else
        {
            Offset = Vector2.Zero;
        }
    }
}
