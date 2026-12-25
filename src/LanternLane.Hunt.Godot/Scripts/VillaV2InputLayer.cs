using System.Diagnostics;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Input layer for Villa Hunt v2 (grey test):
/// 1P: A/D walk, W/S diagonal stairs + back doors + trapdoor + secret passages, Space jump (gap & trunk),
///     E open/close doors, lamps, traps, trapdoor latch, slide secret furniture (1.5 s), gate;
///     LMB hold narrow beam, RMB hold thermometer, Q partner wait/follow.
/// 2P: Arrow keys (auto-join P2, Up/Down stairs & back doors), Right Ctrl jump, Enter hook, Right Shift use.
/// </summary>
public sealed class VillaV2InputLayer
{
    private readonly VillaV2ControlsConfig cfg;

    private bool latchUp, latchDown, latchJump, latchUse, latchTrap, latchPartnerToggle;
    private bool latchP2Up, latchP2Down, latchP2Jump, latchP2Hook, latchP2Use, latchP2Trap;
    private bool p2Joined;

    public bool FullscreenRequested { get; set; }
    public bool PauseRequested { get; set; }
    public bool RestartRequested { get; set; }
    public bool DebugToggleRequested { get; set; }

    public Vector2 MouseScreenPos { get; private set; } = new(960, 540);
    public bool HasMouseMoved { get; private set; }
    public long LastInputTimestampTicks { get; private set; }
    public bool PendingInputLatencyMeasure { get; set; }

    public VillaV2InputLayer(VillaV2ControlsConfig config)
    {
        cfg = config;
    }

    public void ResetMatchState()
    {
        p2Joined = false;
        ClearLatches();
    }

    public void LeavePlayer2()
    {
        p2Joined = false;
        ClearLatches();
    }

    public void ClearLatches()
    {
        latchUp = latchDown = latchJump = latchUse = latchTrap = latchPartnerToggle = false;
        latchP2Up = latchP2Down = latchP2Jump = latchP2Hook = latchP2Use = latchP2Trap = false;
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
            if (mb.ButtonIndex is MouseButton.Left or MouseButton.Right)
                MarkInputTimestamp();
            return;
        }

        if (ev is InputEventKey ke)
        {
            if (!ke.Pressed || ke.Echo) return;
            Key k = ke.Keycode;
            if (k == cfg.Fullscreen) { FullscreenRequested = true; return; }
            if (k == cfg.Pause) { PauseRequested = true; return; }
            if (k == cfg.Restart) { RestartRequested = true; return; }
            if (k == Key.F3) { DebugToggleRequested = true; return; }

            if (k == cfg.Up) { latchUp = true; MarkInputTimestamp(); }
            if (k == cfg.Down) { latchDown = true; MarkInputTimestamp(); }
            if (k == cfg.Jump) { latchJump = true; MarkInputTimestamp(); }
            if (k == cfg.Use) { latchUse = true; MarkInputTimestamp(); }
            if (k == cfg.Trap) { latchTrap = true; MarkInputTimestamp(); }
            if (k == cfg.PartnerToggle) { latchPartnerToggle = true; MarkInputTimestamp(); }

            if (k == cfg.P2Left || k == cfg.P2Right || k == cfg.P2Up || k == cfg.P2Down)
            {
                p2Joined = true;
                if (k == cfg.P2Up) latchP2Up = true;
                if (k == cfg.P2Down) latchP2Down = true;
                MarkInputTimestamp();
            }
            if (k == cfg.P2Jump && (!cfg.P2JumpRequiresRightCtrl || ke.Location == KeyLocation.Right))
            {
                p2Joined = true;
                latchP2Jump = true;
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
                p2Joined = true;
                latchP2Use = true;
                MarkInputTimestamp();
            }
            if (k == cfg.P2Trap)
            {
                p2Joined = true;
                latchP2Trap = true;
                MarkInputTimestamp();
            }
        }
    }

    private void MarkInputTimestamp()
    {
        LastInputTimestampTicks = Stopwatch.GetTimestamp();
        PendingInputLatencyMeasure = true;
    }

    public VillaV2FrameInput ConsumeFixedStepInput(double mouseWorldX, double mouseWorldY)
    {
        double p1Move = 0.0;
        if (Input.IsPhysicalKeyPressed(cfg.Left) || Input.IsKeyPressed(cfg.Left)) p1Move -= 1.0;
        if (Input.IsPhysicalKeyPressed(cfg.Right) || Input.IsKeyPressed(cfg.Right)) p1Move += 1.0;
        bool p1UpHeld = Input.IsPhysicalKeyPressed(cfg.Up) || Input.IsKeyPressed(cfg.Up);
        bool p1DownHeld = Input.IsPhysicalKeyPressed(cfg.Down) || Input.IsKeyPressed(cfg.Down);
        bool p1JumpHeld = Input.IsKeyPressed(cfg.Jump);
        bool lmbHeld = Input.IsMouseButtonPressed(MouseButton.Left);
        bool rmbHeld = Input.IsMouseButtonPressed(MouseButton.Right);

        double p2Move = 0.0;
        if (Input.IsKeyPressed(cfg.P2Left)) p2Move -= 1.0;
        if (Input.IsKeyPressed(cfg.P2Right)) p2Move += 1.0;
        bool p2UpHeld = Input.IsKeyPressed(cfg.P2Up);
        bool p2DownHeld = Input.IsKeyPressed(cfg.P2Down);
        if (Math.Abs(p2Move) > 0.01 || p2UpHeld || p2DownHeld) p2Joined = true;
        bool p2JumpHeld = Input.IsKeyPressed(cfg.P2Jump);

        var p1 = new VillaV2PlayerInput(
            MoveX: Math.Clamp(p1Move, -1.0, 1.0),
            UpHeld: p1UpHeld,
            UpPressed: latchUp,
            DownHeld: p1DownHeld,
            DownPressed: latchDown,
            JumpPressed: latchJump,
            JumpHeld: p1JumpHeld,
            AimX: mouseWorldX,
            AimY: mouseWorldY,
            HasAim: HasMouseMoved,
            BeamHeld: lmbHeld,
            InstrumentHeld: rmbHeld,
            UsePressed: latchUse,
            PartnerTogglePressed: latchPartnerToggle,
            TrapPressed: latchTrap);

        var p2 = new VillaV2PlayerInput(
            MoveX: Math.Clamp(p2Move, -1.0, 1.0),
            UpHeld: p2UpHeld,
            UpPressed: latchP2Up,
            DownHeld: p2DownHeld,
            DownPressed: latchP2Down,
            JumpPressed: latchP2Jump,
            JumpHeld: p2JumpHeld,
            InstrumentHeld: p2JumpHeld, // the villa's second child listens with this key; nobody jumps there
            UsePressed: latchP2Use,
            HookPressed: latchP2Hook,
            TrapPressed: latchP2Trap);

        ClearLatches();
        return new VillaV2FrameInput(p1, p2, Player2Active: p2Joined);
    }
}
