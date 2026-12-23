namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// Turns the keys for salt and lantern into what the rules want to know: does salt run, is the lantern closed? Nobody has to hold a key
/// while walking: one press starts the salt and the next one ends it, one press closes the lantern and the next one opens it. A charged
/// lantern flashes at a single tap; keeping the key down a moment longer closes it instead. With <see cref="DuelKeys.Hold"/> both
/// last only as long as their key is down.
/// </summary>
public sealed class DuelGrip
{
    private bool saltWas, lanternWas, fresh;
    private double down;

    public bool Salt { get; private set; }
    public bool Shut { get; private set; }

    public void Step(bool salt, bool lantern, bool hold, DuelSimulation s)
    {
        if (hold) (Salt, Shut, fresh) = (salt, lantern, false);
        else
        {
            if (salt && !saltWas) Salt = !Salt;
            // the line is finished: closed, or no salt is left
            if (s.Salt <= 0 || s.Lost || s.Events.Any(e => e.Kind == DuelEventKind.SealClosed)) Salt = false;

            down += DuelSimulation.Dt;
            if (lantern && !lanternWas) (Shut, fresh, down) = (!Shut, !Shut, 0);
            if (!lantern && lanternWas && fresh && s.Charge >= DuelSimulation.FullCharge && down <= DuelSimulation.BlinkTime) Shut = false;
        }
        (saltWas, lanternWas) = (salt, lantern);
    }
}
