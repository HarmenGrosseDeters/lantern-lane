using System.Diagnostics;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Reads keyboard, mouse pointer, scroll wheel, and minimal gamepads, latching one-shot
/// presses until a fixed 1/60 s simulation step consumes them (zero dropped inputs at 120/144 Hz).
/// </summary>
public sealed class HuntInputLayer
{
    private readonly ControlsConfig cfg;

    private bool latchJump;
    private bool latchUse;
    private bool latchSwap;
    private bool latchLmbClick;
    private bool latchP2Jump;
    private bool latchP2Hook;
    private bool latchP2Use;
    private bool prevPad0Jump;
    private bool prevPad0Act;
    private bool prevPad0Swap;
    private bool prevPad1Jump;
    private bool prevPad1Act;
    private bool p2Joined;

    public bool RightShiftHeld { get; private set; }
    public bool FullscreenRequested { get; set; }
    public bool PauseRequested { get; set; }
    public bool RestartRequested { get; set; }
    public bool DebugToggleRequested { get; set; }

    public Vector2 MouseScreenPos { get; private set; } = new(960, 540);
    public bool HasMouseMoved { get; private set; }
    public long LastInputTimestampTicks { get; private set; }
    public bool PendingInputLatencyMeasure { get; set; }

    public HuntInputLayer(ControlsConfig config)
    {
        cfg = config;
    }

    public void ResetMatchState()
    {
        p2Joined = false;
        ClearLatches();
    }

    public void ClearLatches()
    {
        latchJump = false;
        latchUse = false;
        latchSwap = false;
        latchLmbClick = false;
        latchP2Jump = false;
        latchP2Hook = false;
        latchP2Use = false;
    }

    public void HandleEvent(InputEvent ev)
    {
        if (ev is InputEventMouseMotion mm)
        {
            MouseScreenPos = mm.Position;
            HasMouseMoved = true;
            return;
        }

        if (ev is InputEventMouseButton mb && mb.Pressed)
        {
            MouseScreenPos = mb.Position;
            HasMouseMoved = true;
            if (mb.ButtonIndex == MouseButton.Left)
            {
                latchLmbClick = true;
                MarkInputTimestamp();
            }
            else if (cfg.MouseWheelSwaps && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                latchSwap = true;
                MarkInputTimestamp();
            }
            return;
        }

        if (ev is InputEventKey ke)
        {
            if (cfg.P2UseRequiresRightShift && ke.Keycode == Key.Shift && ke.Location == KeyLocation.Right)
                RightShiftHeld = ke.Pressed;

            if (!ke.Pressed || ke.Echo) return;

            Key k = ke.Keycode;
            if (k == cfg.Fullscreen) { FullscreenRequested = true; return; }
            if (k == cfg.Pause) { PauseRequested = true; return; }
            if (k == cfg.Restart) { RestartRequested = true; return; }
            if (k == Key.F3) { DebugToggleRequested = true; return; }

            if (k == cfg.Jump) { latchJump = true; MarkInputTimestamp(); }
            if (k == cfg.Use) { latchUse = true; MarkInputTimestamp(); }
            if (k == cfg.Swap) { latchSwap = true; MarkInputTimestamp(); }

            if (k == cfg.P2Left || k == cfg.P2Right || k == cfg.P2Jump)
            {
                p2Joined = true;
                if (k == cfg.P2Jump) latchP2Jump = true;
                MarkInputTimestamp();
            }
            if (k == cfg.P2Hook || k == Key.KpEnter)
            {
                p2Joined = true;
                latchP2Hook = true;
                MarkInputTimestamp();
            }
            if (k == cfg.P2Use && (!cfg.P2UseRequiresRightShift || ke.Location == KeyLocation.Right))
            {
                latchP2Use = true;
                MarkInputTimestamp();
            }
        }
    }

    public void MarkInputTimestamp()
    {
        LastInputTimestampTicks = Stopwatch.GetTimestamp();
        PendingInputLatencyMeasure = true;
    }

    public HuntFrameInput ConsumeFixedStepInput(HuntSimulation sim, double mouseWorldX, double mouseWorldY, bool allowGamepad = true)
    {
        // Poll held keyboard keys directly for rock-solid responsiveness.
        double p1Move = 0.0;
        if (Input.IsPhysicalKeyPressed(cfg.Left) || Input.IsKeyPressed(cfg.Left)) p1Move -= 1.0;
        if (Input.IsPhysicalKeyPressed(cfg.Right) || Input.IsKeyPressed(cfg.Right)) p1Move += 1.0;
        bool p1JumpHeld = Input.IsKeyPressed(cfg.Jump);
        bool lmbHeld = Input.IsMouseButtonPressed(MouseButton.Left);

        double p2Move = 0.0;
        if (Input.IsKeyPressed(cfg.P2Left)) p2Move -= 1.0;
        if (Input.IsKeyPressed(cfg.P2Right)) p2Move += 1.0;
        if (Math.Abs(p2Move) > 0.01) p2Joined = true;
        bool p2JumpHeld = Input.IsKeyPressed(cfg.P2Jump);

        bool p1Jump = latchJump;
        bool p1Use = latchUse;
        bool swap = latchSwap;
        bool lmbClick = latchLmbClick;
        bool p2Jump = latchP2Jump;
        bool p2Hook = latchP2Hook;
        bool p2Use = latchP2Use;
        ClearLatches();

        bool pad0Focus = false, pad0Act = false;
        bool pad1Focus = false, pad1Act = false;

        if (allowGamepad)
        {
            var pads = Input.GetConnectedJoypads();
            if (pads.Count > 0)
            {
                int id = pads[0];
                double lx = Input.GetJoyAxis(id, JoyAxis.LeftX);
                if (Math.Abs(lx) > 0.18) p1Move = Math.Clamp(p1Move + lx, -1.0, 1.0);
                bool j = Input.IsJoyButtonPressed(id, JoyButton.A);
                if (j && !prevPad0Jump) p1Jump = true;
                p1JumpHeld |= j;
                prevPad0Jump = j;

                bool act = Input.IsJoyButtonPressed(id, JoyButton.X) || Input.GetJoyAxis(id, JoyAxis.TriggerRight) > 0.45;
                if (act && !prevPad0Act) pad0Act = true;
                pad0Focus = act;
                prevPad0Act = act;

                bool sw = Input.IsJoyButtonPressed(id, JoyButton.Y);
                if (sw && !prevPad0Swap) swap = true;
                prevPad0Swap = sw;
            }
            if (pads.Count > 1)
            {
                int id = pads[1];
                double lx = Input.GetJoyAxis(id, JoyAxis.LeftX);
                if (Math.Abs(lx) > 0.18) { p2Joined = true; p2Move = Math.Clamp(p2Move + lx, -1.0, 1.0); }
                bool j = Input.IsJoyButtonPressed(id, JoyButton.A);
                if (j) p2Joined = true;
                if (j && !prevPad1Jump) p2Jump = true;
                p2JumpHeld |= j;
                prevPad1Jump = j;

                bool act = Input.IsJoyButtonPressed(id, JoyButton.X) || Input.GetJoyAxis(id, JoyAxis.TriggerRight) > 0.45;
                if (act) p2Joined = true;
                if (act && !prevPad1Act) pad1Act = true;
                pad1Focus = act;
                prevPad1Act = act;
            }
        }

        if (p2Joined || sim.Player2Active)
        {
            // 2P mode: P1 is Lighter (mouse + A/D + Space + E + LMB), P2 is Tinkerer (arrow keys + Enter SmartHook).
            var lIn = new PlayerInput(
                MoveX: Math.Clamp(p1Move, -1.0, 1.0),
                JumpPressed: p1Jump,
                JumpHeld: p1JumpHeld,
                AimX: mouseWorldX,
                AimY: mouseWorldY,
                HasAim: HasMouseMoved,
                FocusHeld: lmbHeld || pad0Focus,
                UsePressed: p1Use);

            var tIn = new PlayerInput(
                MoveX: Math.Clamp(p2Move, -1.0, 1.0),
                JumpPressed: p2Jump,
                JumpHeld: p2JumpHeld,
                HasAim: false,
                ActionPressed: p2Hook || pad1Act,
                UsePressed: p2Use,
                SmartHook: true);

            return new HuntFrameInput(lIn, tIn, SwapPressed: false, Player2Active: true);
        }
        else
        {
            // 1P mode: active child always aims at the mouse pointer without holding a button.
            bool isLighter = sim.ActiveChild == 0;
            var activeInput = new PlayerInput(
                MoveX: Math.Clamp(p1Move, -1.0, 1.0),
                JumpPressed: p1Jump,
                JumpHeld: p1JumpHeld,
                AimX: mouseWorldX,
                AimY: mouseWorldY,
                HasAim: HasMouseMoved,
                FocusHeld: isLighter && (lmbHeld || pad0Focus),
                ActionPressed: !isLighter && (lmbClick || pad0Act),
                UsePressed: p1Use);

            return isLighter
                ? new HuntFrameInput(activeInput, default, SwapPressed: swap, Player2Active: false)
                : new HuntFrameInput(default, activeInput, SwapPressed: swap, Player2Active: false);
        }
    }
}
