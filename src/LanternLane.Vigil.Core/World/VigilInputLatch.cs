using LanternLane.Vigil.Core.Combat;

namespace LanternLane.Vigil.Core.World;

/// <summary>
/// Carries one-shot presses from rendered frames to the fixed 60 Hz simulation. Above 60 frames per second
/// many frames run no simulation step, so a press polled in such a frame has to wait for the next step.
/// Movement and aim always follow the newest frame; each press reaches exactly one step.
/// </summary>
public sealed class VigilInputLatch
{
    private VigilInput pending;
    private bool hasPending;

    /// <summary>Adds the input of one rendered frame, whether or not a simulation step follows in it.</summary>
    public void Add(in VigilInput frame)
    {
        if (!hasPending)
        {
            pending = frame;
            hasPending = true;
            return;
        }

        pending = frame with
        {
            LightAttackPressed = pending.LightAttackPressed || frame.LightAttackPressed,
            HeavyAttackPressed = pending.HeavyAttackPressed || frame.HeavyAttackPressed,
            ParryPressed = pending.ParryPressed || frame.ParryPressed,
            DodgePressed = pending.DodgePressed || frame.DodgePressed,
            LanternFlashPressed = pending.LanternFlashPressed || frame.LanternFlashPressed,
            UseTrapPressed = pending.UseTrapPressed || frame.UseTrapPressed,
            CycleTrapPressed = pending.CycleTrapPressed || frame.CycleTrapPressed,
            InteractPressed = pending.InteractPressed || frame.InteractPressed,
            ToggleDifficultyPressed = pending.ToggleDifficultyPressed || frame.ToggleDifficultyPressed,
            SwapRelicIndex = frame.SwapRelicIndex >= 0 ? frame.SwapRelicIndex : pending.SwapRelicIndex,
            FreehandSaltStroke = frame.FreehandSaltStroke ?? pending.FreehandSaltStroke
        };
    }

    /// <summary>Input for the next simulation step. The presses are handed out once; movement and aim stay.</summary>
    public VigilInput TakeForStep()
    {
        var step = hasPending ? pending : new VigilInput(g3.Vector2d.Zero, g3.Vector2d.Zero);
        pending = new VigilInput(step.Move, step.AimDir);
        hasPending = true;
        return step;
    }

    public void Clear()
    {
        pending = default;
        hasPending = false;
    }
}
