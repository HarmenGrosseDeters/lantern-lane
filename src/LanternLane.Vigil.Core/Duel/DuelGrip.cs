namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// Turns the keys for salt and lantern into what the rules want to know: does salt run, is the lantern closed, shall it flash? Nobody has to hold a
/// key while walking: one press starts the salt and the next one ends it, one press closes the lantern and the next one opens it. A charged
/// lantern flashes at a single tap; keeping the key down longer than <see cref="TapTime"/> closes it instead. With <see cref="DuelKeys.Hold"/> both
/// last only as long as their key is down.
/// </summary>
public sealed class DuelGrip
{
    /// <summary>
    /// A press up to so long is a tap. A quarter of a second, as before, was too short for a calm press in the middle of a fight: the lantern went dark
    /// where a flash was meant. Whoever wants it closed holds the key anyway.
    /// </summary>
    public const double TapTime = 0.40;
    /// <summary>A flash asked for while the fight stands still for a moment waits so long for it to go on.</summary>
    private const double Waits = 0.5;

    private bool saltWas, lanternWas, fresh;
    private double down, wanted = 99, seen;

    public bool Salt { get; private set; }
    public bool Shut { get; private set; }
    /// <summary>The charge is to be let out; stays until the rules have done it.</summary>
    public bool Flash => wanted <= Waits;

    public void Step(bool salt, bool lantern, bool hold, DuelSimulation s)
    {
        bool full = s.Charge >= DuelSimulation.FullCharge, let = !lantern && lanternWas;
        down += DuelSimulation.Dt;
        // only the fight's own time counts: right after a glare, when the lantern has just become full, it stands still
        wanted = full ? wanted + Math.Max(0, s.Time - seen) : 99;
        seen = s.Time;
        if (lantern && !lanternWas) (down, wanted) = (0, 99);
        bool tap = let && full && down <= TapTime + 1e-9;
        if (hold)
        {
            (Salt, Shut, fresh) = (salt, lantern, false);
            if (tap) wanted = 0;
        }
        else
        {
            if (salt && !saltWas) Salt = !Salt;
            // the line is finished: closed, or no salt is left
            if (s.Salt <= 0 || s.Lost || s.Events.Any(e => e.Kind == DuelEventKind.SealClosed)) Salt = false;
            if (lantern && !lanternWas) (Shut, fresh) = (!Shut, !Shut);
            if (tap && fresh) (Shut, wanted) = (false, 0);
        }
        (saltWas, lanternWas) = (salt, lantern);
    }
}
