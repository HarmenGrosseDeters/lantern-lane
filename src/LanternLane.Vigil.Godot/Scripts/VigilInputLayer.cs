using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Maps remappable Keyboard+Mouse and Gamepad inputs into pure <see cref="VigilInput"/> ticks,
/// reading each key's rising edge at most once per frame against the previous frame's state.
/// </summary>
public sealed class VigilInputLayer
{
    private const float DeadZone = 0.22f;
    private readonly KeyEdgeTracker<Key> keyEdges = new();
    private readonly KeyEdgeTracker<MouseButton> mouseEdges = new();
    private readonly KeyEdgeTracker<JoyButton> joyEdges = new();

    private bool drawingSalt;
    private readonly List<Vector2d> activeSaltStroke = new();
    private List<Vector2d>? completedSaltStroke;

    public VigilSettings? Settings { get; set; }
    public IReadOnlyList<Vector2d> PreviewSaltStroke => drawingSalt ? activeSaltStroke : Array.Empty<Vector2d>();
    public bool DebugTogglePressed { get; private set; }
    public bool HelpTogglePressed { get; private set; }
    public bool RestartPressed { get; private set; }

    public void ResetEdgeState()
    {
        keyEdges.Reset();
        mouseEdges.Reset();
        joyEdges.Reset();
        drawingSalt = false;
        activeSaltStroke.Clear();
        completedSaltStroke = null;
        DebugTogglePressed = false;
        HelpTogglePressed = false;
        RestartPressed = false;
    }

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
        keyEdges.BeginFrame();
        mouseEdges.BeginFrame();
        joyEdges.BeginFrame();

        var pads = Input.GetConnectedJoypads();
        int pad = pads.Count > 0 ? pads[0] : -1;

        var keyUp = Bind("MoveUp", Key.W);
        var keyDown = Bind("MoveDown", Key.S);
        var keyLeft = Bind("MoveLeft", Key.A);
        var keyRight = Bind("MoveRight", Key.D);
        var keyLight = Bind("LightAttack", Key.J);
        var keyHeavy = Bind("HeavyAttack", Key.K);
        var keyParry = Bind("Parry", Key.L);
        var keyDodge = Bind("Dodge", Key.Space);
        var keyFlash = Bind("LanternFlash", Key.F);
        var keyTrap = Bind("UseTrap", Key.Q);
        var keyCycle = Bind("CycleTrap", Key.Tab);
        var keyInteract = Bind("Interact", Key.E);

        // Movement (remapped keys / Arrows / Gamepad Left Stick)
        double mx = 0, my = 0;
        if (pad >= 0)
        {
            float ax = Input.GetJoyAxis(pad, JoyAxis.LeftX);
            float ay = Input.GetJoyAxis(pad, JoyAxis.LeftY);
            if (MathF.Abs(ax) > DeadZone) mx += ax;
            if (MathF.Abs(ay) > DeadZone) my -= ay;
        }
        if (Input.IsKeyPressed(keyLeft) || Input.IsKeyPressed(Key.Left)) mx -= 1;
        if (Input.IsKeyPressed(keyRight) || Input.IsKeyPressed(Key.Right)) mx += 1;
        if (Input.IsKeyPressed(keyUp) || Input.IsKeyPressed(Key.Up)) my += 1;
        if (Input.IsKeyPressed(keyDown) || Input.IsKeyPressed(Key.Down)) my -= 1;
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

        bool lightPressed = (lmbEdge && !shiftHeld) || KeyEdge(keyLight) || JoyEdge(pad, JoyButton.X);
        bool heavyPressed = (lmbEdge && shiftHeld) || KeyEdge(keyHeavy) || JoyEdge(pad, JoyButton.Y);
        bool parryPressed = rmbEdge || KeyEdge(keyParry) || JoyEdge(pad, JoyButton.LeftShoulder);
        bool dodgePressed = KeyEdge(keyDodge) || JoyEdge(pad, JoyButton.B);
        bool flashPressed = KeyEdge(keyFlash) || JoyEdge(pad, JoyButton.RightShoulder);
        bool trapPressed = KeyEdge(keyTrap) || JoyEdge(pad, JoyButton.DpadUp);
        bool cycleTrap = KeyEdge(keyCycle) || JoyEdge(pad, JoyButton.DpadRight);
        bool interact = KeyEdge(keyInteract) || JoyEdge(pad, JoyButton.A);
        bool toggleDiff = KeyEdge(Key.F2);

        int swapRelic = -1;
        if (KeyEdge(Key.Key1)) swapRelic = 0;
        else if (KeyEdge(Key.Key2)) swapRelic = 1;
        else if (KeyEdge(Key.Key3)) swapRelic = 2;
        else if (KeyEdge(Key.Key4)) swapRelic = 3;

        DebugTogglePressed = KeyEdge(Key.F3);
        HelpTogglePressed = KeyEdge(Key.H);
        RestartPressed = KeyEdge(Key.R) || JoyEdge(pad, JoyButton.Start);

        keyEdges.EndFrame();
        mouseEdges.EndFrame();
        joyEdges.EndFrame();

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

    private Key Bind(string actionId, Key fallback) => Settings?.GetKey(actionId) ?? fallback;

    private bool KeyEdge(Key k) =>
        k != Key.None && keyEdges.IsJustPressed(k, Input.IsKeyPressed(k));

    private bool MouseEdge(MouseButton b) =>
        mouseEdges.IsJustPressed(b, Input.IsMouseButtonPressed(b));

    private bool JoyEdge(int pad, JoyButton b) =>
        pad >= 0 && joyEdges.IsJustPressed(b, Input.IsJoyButtonPressed(pad, b));
}
