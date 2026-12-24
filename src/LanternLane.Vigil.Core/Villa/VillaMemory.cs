namespace LanternLane.Vigil.Core.Villa;

/// <summary>
/// What has happened in the villa since the hunter came through the gate, and who waits where because of it (docs/vigil/first-loop.md).
/// The Küster comes down into the hall once the library is quiet: the hunter walks back in through its door and he stands there.
/// </summary>
public sealed class VillaMemory
{
    public enum Waits { Helper, Kuster, Nobody }

    public bool YardQuiet { get; set; }
    public bool HelperGone { get; private set; }
    public bool KusterFled { get; private set; }
    public bool ConservatoryQuiet { get; set; }
    /// <summary>The library's fight is won and its door to the hall unbolted, for good.</summary>
    public bool LibraryQuiet { get; set; }
    public bool Mirror { get; set; }
    /// <summary>Whether the hunter has found out how the full lantern flashes.</summary>
    public Duel.FlashHint Flash { get; } = new();
    /// <summary>The part of every blow that the hunter's best piece of plate takes (<see cref="Duel.DuelSimulation.ArmourShare"/>).</summary>
    public double Armour { get; private set; }

    /// <summary>The rules of the next room: the hunter wears what they have found so far.</summary>
    public Duel.DuelSimulation Dress(Duel.DuelSimulation sim)
    {
        sim.ArmourShare = Math.Max(sim.ArmourShare, Armour);
        if (sim.Lessons != null) sim.Lessons.Flash = Flash;
        return sim;
    }

    /// <summary>Called when a piece has been picked up. A weaker one changes nothing.</summary>
    public void Wear(double share) => Armour = Math.Max(Armour, share);

    public Waits InHall => KusterFled ? Waits.Nobody : LibraryQuiet ? Waits.Kuster : HelperGone ? Waits.Nobody : Waits.Helper;

    /// <param name="who">Who waited there when the hunter came in: the library may have become quiet since.</param>
    public void WonInHall(Waits who)
    {
        if (who == Waits.Helper) HelperGone = true;
        if (who == Waits.Kuster) KusterFled = true;
    }
}
