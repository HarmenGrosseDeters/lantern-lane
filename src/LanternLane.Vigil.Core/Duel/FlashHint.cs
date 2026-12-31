namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// Tells the player how the full lantern is let out: as soon as it is full for the first time, and again whenever it has stayed full for a good while
/// in a fight. Whoever has let it out once is reminded much later. One of these goes through the whole villa (<see cref="Villa.VillaMemory.Flash"/>).
/// </summary>
public sealed class FlashHint
{
    /// <summary>Seconds of fighting: how long the line stands, how long it is gone before it comes again, and how long whoever knows the flash has to have kept it.</summary>
    public const double Stands = 8, Rests = 10, Forgotten = 25;

    /// <summary>The flash has been let out once.</summary>
    public bool Known { get; private set; }
    private double full, shown, rest;

    public (string Key, string Text)? Shown => shown > 0 ? ("{lantern} antippen", "Die Laterne ist geladen: ihr Blitz blendet alle, die im Licht stehen") : null;

    /// <param name="free">Nothing else is on the screen: a lesson goes first.</param>
    internal void Step(DuelSimulation s, bool free)
    {
        if (s.Events.Any(e => e.Kind == DuelEventKind.LanternFlash)) Known = true;
        if (s.Charge < DuelSimulation.FullCharge || s.Won || s.Lost) { full = shown = rest = 0; return; }
        // only where there is somebody to blind
        if (!free || !s.Ghosts.Any(g => g.Alive && !g.Asleep && g.Mood != GhostMood.Flee)) return;
        full += DuelSimulation.Dt;
        if (shown > 0)
        {
            shown -= DuelSimulation.Dt;
            if (shown <= 0) rest = Known ? Forgotten : Rests;
            return;
        }
        rest -= DuelSimulation.Dt;
        if (rest <= 0 && (!Known || full >= Forgotten)) shown = Stands;
    }
}
