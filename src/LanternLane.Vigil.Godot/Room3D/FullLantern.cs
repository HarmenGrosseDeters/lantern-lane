using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// A full lantern wants to be let out, and one sees and hears it: the light swells and sinks back in a slow beat, sparks press out through the panes,
/// and the glass sings softly. Nothing of it touches the rules.
/// </summary>
public sealed class FullLantern
{
    /// <summary>Seconds from one swell to the next.</summary>
    public const double Beat = 1.3;
    private double since;
    private int beats;

    /// <summary>How much brighter the light is now, 0 to 1. Call it after every step of the rules.</summary>
    public double Step(double dt, DuelSimulation s, DuelEffects effects, DuelSounds sounds)
    {
        if (s.Charge < DuelSimulation.FullCharge || s.ShutterClosed || s.Sunk || s.Lost) { (since, beats) = (0, 0); return 0; }
        since += dt;
        if (since >= beats * Beat)
        {
            effects.Leak(s);
            // every other time, and quieter than any blow
            if (beats++ % 2 == 1) sounds.Play("charge" + DuelSimulation.FullCharge, s.Eye, s.Hunter, -23, 1);
        }
        double t = since % Beat / Beat;
        // up quickly, down slowly
        return t < 0.18 ? t / 0.18 : Math.Pow(1 - (t - 0.18) / 0.82, 2);
    }
}
