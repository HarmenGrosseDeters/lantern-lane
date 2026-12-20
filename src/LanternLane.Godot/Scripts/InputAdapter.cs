using Godot;
using g3;
using LanternLane.Core.Simulation;

namespace LanternLane.Godot;

/// <summary>
/// Maps dual gamepads (Joypad 0 = Lighter, Joypad 1 = Tinkerer) with keyboard fallback
/// into pure LanternLane.Core PlayerInput values.
/// </summary>
public sealed class InputAdapter
{
    private const float DeadZone = 0.22f;

    private bool prevP0Interact;
    private bool prevP0Light;
    private bool prevP1Interact;
    private bool prevP1Light;
    private bool prevDebug;
    private bool prevRestart;

    public bool DebugTogglePressed { get; private set; }
    public bool RestartPressed { get; private set; }

    public (PlayerInput P0, PlayerInput P1) Poll()
    {
        var pads = Input.GetConnectedJoypads();
        int p0Pad = pads.Count > 0 ? pads[0] : -1;
        int p1Pad = pads.Count > 1 ? pads[1] : -1;

        Vector2d p0Move = ReadMove(p0Pad, Key.A, Key.D, Key.W, Key.S);
        Vector2d p0Aim = ReadAim(p0Pad);
        bool p0InteractNow = IsHeld(p0Pad, JoyButton.A, Key.E);
        bool p0LightNow = IsHeld(p0Pad, JoyButton.B, Key.F);

        Vector2d p1Move = ReadMove(p1Pad, Key.Left, Key.Right, Key.Up, Key.Down);
        Vector2d p1Aim = ReadAim(p1Pad);
        bool p1InteractNow = IsHeld(p1Pad, JoyButton.A, Key.Enter);
        bool p1LightNow = IsHeld(p1Pad, JoyButton.B, Key.Shift);

        bool debugNow = Input.IsKeyPressed(Key.Tab) ||
                        (p0Pad >= 0 && Input.IsJoyButtonPressed(p0Pad, JoyButton.Back)) ||
                        (p1Pad >= 0 && Input.IsJoyButtonPressed(p1Pad, JoyButton.Back));

        bool restartNow = Input.IsKeyPressed(Key.R) ||
                          (p0Pad >= 0 && Input.IsJoyButtonPressed(p0Pad, JoyButton.Start)) ||
                          (p1Pad >= 0 && Input.IsJoyButtonPressed(p1Pad, JoyButton.Start));

        DebugTogglePressed = debugNow && !prevDebug;
        RestartPressed = restartNow && !prevRestart;
        prevDebug = debugNow;
        prevRestart = restartNow;

        var p0 = new PlayerInput(p0Move, p0Aim, p0InteractNow && !prevP0Interact, p0LightNow && !prevP0Light);
        var p1 = new PlayerInput(p1Move, p1Aim, p1InteractNow && !prevP1Interact, p1LightNow && !prevP1Light);

        prevP0Interact = p0InteractNow;
        prevP0Light = p0LightNow;
        prevP1Interact = p1InteractNow;
        prevP1Light = p1LightNow;

        return (p0, p1);
    }

    private static Vector2d ReadMove(int pad, Key left, Key right, Key up, Key down)
    {
        double x = 0, y = 0;
        if (pad >= 0)
        {
            float ax = Input.GetJoyAxis(pad, JoyAxis.LeftX);
            float ay = Input.GetJoyAxis(pad, JoyAxis.LeftY);
            if (MathF.Abs(ax) > DeadZone) x += ax;
            if (MathF.Abs(ay) > DeadZone) y -= ay; // Godot joypad +Y is down; Core world +Y is up.
        }

        if (Input.IsKeyPressed(left)) x -= 1;
        if (Input.IsKeyPressed(right)) x += 1;
        if (Input.IsKeyPressed(up)) y += 1;
        if (Input.IsKeyPressed(down)) y -= 1;

        var v = new Vector2d(x, y);
        return v.LengthSquared > 1.0 ? v.Normalized : v;
    }

    private static Vector2d ReadAim(int pad)
    {
        if (pad < 0) return Vector2d.Zero;
        float ax = Input.GetJoyAxis(pad, JoyAxis.RightX);
        float ay = Input.GetJoyAxis(pad, JoyAxis.RightY);
        var v = new Vector2d(ax, -ay); // Flip Y to Core world coordinates.
        return v.LengthSquared > DeadZone * DeadZone ? v.Normalized : Vector2d.Zero;
    }

    private static bool IsHeld(int pad, JoyButton btn, Key key)
    {
        if (Input.IsKeyPressed(key)) return true;
        return pad >= 0 && Input.IsJoyButtonPressed(pad, btn);
    }
}
