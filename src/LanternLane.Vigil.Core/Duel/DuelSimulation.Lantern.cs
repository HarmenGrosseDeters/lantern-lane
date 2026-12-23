using g3;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The lantern. Parries charge it. Opening it with a charge lets a flash out that dazzles everything it lights, and stone keeps
/// the flash off like any light. Kept closed it hides the hunter, who then walks slowly and unheard; opening it close to a ghost that is
/// still searching startles it, and the flash is strongest then. Afterwards the lantern burns low, and the lurker makes use of that.
/// </summary>
public sealed partial class DuelSimulation
{
    public const int FullCharge = 3;
    public const double BlinkTime = 0.25, FlashReach = 7, DazzleTime = 1.8, LowTime = 5, SneakSpeed = 2.4;
    /// <summary>A ghost is startled when the lantern was closed this long and it stands this near without knowing where the hunter is.</summary>
    public const double HiddenTime = 0.8, StartleReach = 3.4;

    /// <summary>One for each parry, up to <see cref="FullCharge"/>. The fight begins with one, so that it can be seen what a charge is.</summary>
    public int Charge { get; private set; } = 1;
    /// <summary>For so long the lantern still burns low after a flash.</summary>
    public double Low { get; private set; }
    /// <summary>How long the lantern has been closed.</summary>
    public double ClosedFor { get; private set; }

    private void StepLantern(in DuelInput input)
    {
        Low = Math.Max(0, Low - Dt);
        bool opened = ShutterClosed && !input.ShutterHeld;
        if (input.ShutterHeld != ShutterClosed)
        {
            ShutterClosed = input.ShutterHeld;
            Tell(ShutterClosed ? DuelEventKind.ShutterClosed : DuelEventKind.ShutterOpened, Hunter);
        }
        Light = LightField.Compute(Level, Eye, !ShutterClosed);
        if (ShutterClosed) ClosedFor += Dt;
        if (!opened) return;
        double closed = ClosedFor;
        ClosedFor = 0;
        if (!Lost) LetOut(closed);
    }

    private void LetOut(double closed)
    {
        bool blink = closed <= BlinkTime;
        var lit = Ghosts.Where(g => g.Alive && (g.Position - Hunter).Length < FlashReach && Light.IsLit(g.Position)).ToList();
        var startled = lit.Where(g => closed >= HiddenTime && g.Kind == GhostKind.Warden && g.Mood == GhostMood.Search && g.Seal == null &&
                                      (g.Position - Hunter).Length < StartleReach).ToList();
        // whoever opens a charged lantern with nobody before it keeps the charge, unless it was meant as a flash
        if (Charge >= FullCharge && (blink || lit.Count > 0))
        {
            Charge = 0;
            Low = LowTime;
            Tell(DuelEventKind.LanternFlash, Hunter, FlashReach);
            foreach (var g in lit) Dazzle(g, startled.Contains(g));
            return;
        }
        if (blink && Charge < FullCharge) { Tell(DuelEventKind.LanternEmpty, Hunter, Charge); return; }
        foreach (var g in startled)
        {
            if (Time < g.StartledUntil) continue;
            g.StartledUntil = Time + g.StartleRest;
            Tell(DuelEventKind.Startled, g.Position);
            Open(g);
        }
    }

    private void Dazzle(DuelGhost g, bool startled)
    {
        double time = DazzleTime * (startled ? 1.7 : 1);
        // even a heavy blow breaks off
        if (startled) Open(g); else Stun(g, time);
        g.Timer = -time;
        g.Dazzled = true;
        g.Expects = Habit.None;
        Tell(DuelEventKind.Dazzled, g.Position, time);
    }

    internal void LoseCharge() => Charge = Math.Max(0, Charge - 1);

    private void ChargeLantern()
    {
        if (Charge >= FullCharge) return;
        Charge++;
        Tell(DuelEventKind.LanternCharged, Hunter, Charge);
    }
}
