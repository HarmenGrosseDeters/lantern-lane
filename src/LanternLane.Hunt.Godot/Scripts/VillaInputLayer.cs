using System.Diagnostics;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Input layer for Villa Hunt (grey test):
/// 1P: A/D, Space, E (use/lamp/trap/gate), LMB (hold narrow beam), RMB (hold thermometer), Q (partner wait/follow).
/// 2P: Arrow keys (auto-join P2), Enter (hook), Right Shift (use).
/// Latches one-shot inputs cleanly across frames for 120/144 Hz reliability.
/// </summary>
public sealed class VillaInputLayer
{
    private readonly VillaControlsConfig cfg;

    private bool latchJump, latchUse, latchPartnerToggle, latchDrop;
    private bool latchP2Jump, latchP2Hook, latchP2Use, latchP2Drop;
    private bool p2Joined;

    public bool FullscreenRequested { get; set; }
    public bool PauseRequested { get; set; }
    public bool RestartRequested { get; set; }
    public bool DebugToggleRequested { get; set; }

    public Vector2 MouseScreenPos { get; private set; } = new(960, 540);
    public bool HasMouseMoved { get; private set; }
    public long LastInputTimestampTicks { get; private set; }
    public bool PendingInputLatencyMeasure { get; set; }

    public VillaInputLayer(VillaControlsConfig config)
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
        latchJump = latchUse = latchPartnerToggle = latchDrop = false;
        latchP2Jump = latchP2Hook = latchP2Use = latchP2Drop = false;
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

            if (k == cfg.Jump) { latchJump = true; MarkInputTimestamp(); }
            if (k == cfg.DropDown) { latchDrop = true; MarkInputTimestamp(); }
            if (k == cfg.Use) { latchUse = true; MarkInputTimestamp(); }
            if (k == cfg.PartnerToggle) { latchPartnerToggle = true; MarkInputTimestamp(); }

            if (k == cfg.P2Left || k == cfg.P2Right || k == cfg.P2Jump || k == cfg.P2DropDown)
            {
                p2Joined = true;
                if (k == cfg.P2Jump) latchP2Jump = true;
                if (k == cfg.P2DropDown) latchP2Drop = true;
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
        }
    }

    private void MarkInputTimestamp()
    {
        LastInputTimestampTicks = Stopwatch.GetTimestamp();
        PendingInputLatencyMeasure = true;
    }

    public VillaFrameInput ConsumeFixedStepInput(double mouseWorldX, double mouseWorldY)
    {
        double p1Move = 0.0;
        if (Input.IsPhysicalKeyPressed(cfg.Left) || Input.IsKeyPressed(cfg.Left)) p1Move -= 1.0;
        if (Input.IsPhysicalKeyPressed(cfg.Right) || Input.IsKeyPressed(cfg.Right)) p1Move += 1.0;
        bool p1JumpHeld = Input.IsKeyPressed(cfg.Jump);
        bool lmbHeld = Input.IsMouseButtonPressed(MouseButton.Left);
        bool rmbHeld = Input.IsMouseButtonPressed(MouseButton.Right);

        double p2Move = 0.0;
        if (Input.IsKeyPressed(cfg.P2Left)) p2Move -= 1.0;
        if (Input.IsKeyPressed(cfg.P2Right)) p2Move += 1.0;
        if (Math.Abs(p2Move) > 0.01) p2Joined = true;
        bool p2JumpHeld = Input.IsKeyPressed(cfg.P2Jump);

        var p1 = new VillaPlayerInput(
            MoveX: Math.Clamp(p1Move, -1.0, 1.0),
            JumpPressed: latchJump,
            JumpHeld: p1JumpHeld,
            DropDown: latchDrop,
            AimX: mouseWorldX,
            AimY: mouseWorldY,
            HasAim: HasMouseMoved,
            BeamHeld: lmbHeld,
            InstrumentHeld: rmbHeld,
            UsePressed: latchUse,
            PartnerTogglePressed: latchPartnerToggle);

        var p2 = new VillaPlayerInput(
            MoveX: Math.Clamp(p2Move, -1.0, 1.0),
            JumpPressed: latchP2Jump,
            JumpHeld: p2JumpHeld,
            DropDown: latchP2Drop,
            UsePressed: latchP2Use,
            HookPressed: latchP2Hook);

        ClearLatches();
        return new VillaFrameInput(p1, p2, Player2Active: p2Joined);
    }
}
