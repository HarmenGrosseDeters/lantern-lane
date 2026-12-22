using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Maps Keyboard+Mouse and Gamepad inputs into pure <see cref="VigilInput"/> ticks, including
/// world-space mouse cursor aim and optional Alt+LMB freehand Salt Chalk circle drawing!
/// </summary>
public sealed class VigilInputLayer
{
    private const float DeadZone = 0.22f;
    private readonly Dictionary<Key, bool> prevKeys = new();
    private readonly Dictionary<MouseButton, bool> prevMouse = new();
    private readonly Dictionary<JoyButton, bool> prevJoy = new();

    private bool drawingSalt;
    private readonly List<Vector2d> activeSaltStroke = new();
    private List<Vector2d>? completedSaltStroke;

    public IReadOnlyList<Vector2d> PreviewSaltStroke => drawingSalt ? activeSaltStroke : Array.Empty<Vector2d>();
    public bool DebugTogglePressed { get; private set; }
    public bool HelpTogglePressed { get; private set; }
    public bool RestartPressed { get; private set; }

    public void HandleFreehandInput(InputEvent @event, Func<Vector2, Vector2d> screenToWorld)
    {
        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed && Input.IsKeyPressed(Key.Alt))
            {
                drawingSalt = true;
                activeSaltStroke.Clear();
                activeSaltStroke.Add(screenToWorld(mb.Position));
            }
            else if (!mb.Pressed && drawingSalt)
            {
                drawingSalt = false;
                if (activeSaltStroke.Count >= 3)
                    completedSaltStroke = new List<Vector2d>(activeSaltStroke);
                activeSaltStroke.Clear();
            }
        }
        else if (@event is InputEventMouseMotion mm && drawingSalt)
        {
            var wp = screenToWorld(mm.Position);
            if (activeSaltStroke.Count == 0 || (wp - activeSaltStroke[^1]).Length > 0.30)
                activeSaltStroke.Add(wp);
        }
    }

    public VigilInput Poll(Vector2d playerWorldPos, Vector2d mouseWorldPos, bool hasMouseAim)
    {
        var pads = Input.GetConnectedJoypads();
        int pad = pads.Count > 0 ? pads[0] : -1;

        // Movement (WASD / Arrows / Gamepad Left Stick)
        double mx = 0, my = 0;
        if (pad >= 0)
        {
            float ax = Input.GetJoyAxis(pad, JoyAxis.LeftX);
            float ay = Input.GetJoyAxis(pad, JoyAxis.LeftY);
            if (MathF.Abs(ax) > DeadZone) mx += ax;
            if (MathF.Abs(ay) > DeadZone) my -= ay;
        }
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) mx -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) mx += 1;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) my += 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) my -= 1;
        var move = new Vector2d(mx, my);
        if (move.LengthSquared > 1.0) move.Normalize();

        // Aim (Gamepad Right Stick or World-Space Mouse Cursor)
        var aim = Vector2d.Zero;
        if (pad >= 0)
        {
            float rx = Input.GetJoyAxis(pad, JoyAxis.RightX);
            float ry = Input.GetJoyAxis(pad, JoyAxis.RightY);
            if (rx * rx + ry * ry > DeadZone * DeadZone)
                aim = new Vector2d(rx, -ry).Normalized;
        }
        if (aim.LengthSquared < 1e-4 && hasMouseAim)
        {
            var delta = mouseWorldPos - playerWorldPos;
            if (delta.LengthSquared > 0.04) aim = delta.Normalized;
        }

        bool shiftHeld = Input.IsKeyPressed(Key.Shift);
        bool altHeld = Input.IsKeyPressed(Key.Alt);
        bool lmbEdge = MouseEdge(MouseButton.Left) && !altHeld;
        bool rmbEdge = MouseEdge(MouseButton.Right);

        bool lightPressed = (lmbEdge && !shiftHeld) || KeyEdge(Key.J) || JoyEdge(pad, JoyButton.X);
        bool heavyPressed = (lmbEdge && shiftHeld) || KeyEdge(Key.K) || JoyEdge(pad, JoyButton.Y);
        bool parryPressed = rmbEdge || KeyEdge(Key.L) || JoyEdge(pad, JoyButton.LeftShoulder);
        bool dodgePressed = KeyEdge(Key.Space) || JoyEdge(pad, JoyButton.B);
        bool flashPressed = KeyEdge(Key.F) || JoyEdge(pad, JoyButton.RightShoulder);
        bool trapPressed = KeyEdge(Key.Q) || JoyEdge(pad, JoyButton.DpadUp);
        bool cycleTrap = KeyEdge(Key.Tab) || JoyEdge(pad, JoyButton.DpadRight);
        bool interact = KeyEdge(Key.E) || JoyEdge(pad, JoyButton.A);
        bool toggleDiff = KeyEdge(Key.F2);

        int swapRelic = -1;
        if (KeyEdge(Key.Key1)) swapRelic = 0;
        else if (KeyEdge(Key.Key2)) swapRelic = 1;
        else if (KeyEdge(Key.Key3)) swapRelic = 2;
        else if (KeyEdge(Key.Key4)) swapRelic = 3;

        DebugTogglePressed = KeyEdge(Key.F3);
        HelpTogglePressed = KeyEdge(Key.H);
        RestartPressed = KeyEdge(Key.R) || JoyEdge(pad, JoyButton.Start);

        var stroke = completedSaltStroke;
        completedSaltStroke = null;

        return new VigilInput(
            Move: move,
            AimDir: aim,
            LightAttackPressed: lightPressed,
            HeavyAttackPressed: heavyPressed,
            ParryPressed: parryPressed,
            DodgePressed: dodgePressed,
            LanternFlashPressed: flashPressed,
            UseTrapPressed: trapPressed,
            CycleTrapPressed: cycleTrap,
            InteractPressed: interact,
            ToggleDifficultyPressed: toggleDiff,
            SwapRelicIndex: swapRelic,
            FreehandSaltStroke: stroke);
    }

    private bool KeyEdge(Key k)
    {
        bool now = Input.IsKeyPressed(k);
        prevKeys.TryGetValue(k, out bool prev);
        prevKeys[k] = now;
        return now && !prev;
    }

    private bool MouseEdge(MouseButton b)
    {
        bool now = Input.IsMouseButtonPressed(b);
        prevMouse.TryGetValue(b, out bool prev);
        prevMouse[b] = now;
        return now && !prev;
    }

    private bool JoyEdge(int pad, JoyButton b)
    {
        bool now = pad >= 0 && Input.IsJoyButtonPressed(pad, b);
        prevJoy.TryGetValue(b, out bool prev);
        prevJoy[b] = now;
        return now && !prev;
    }
}
