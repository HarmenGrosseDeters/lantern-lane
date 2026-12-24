namespace LanternLane.Vigil.Core.Villa;

/// <summary>
/// What has happened in the villa since the hunter came through the gate, and who waits where because of it (docs/vigil/first-loop.md).
/// Until the library is there, the Küster comes down into the hall once the conservatory is quiet.
/// </summary>
public sealed class VillaMemory
{
    public enum Waits { Helper, Kuster, Nobody }

    public bool YardQuiet { get; set; }
    public bool HelperGone { get; private set; }
    public bool KusterFled { get; private set; }
    public bool ConservatoryQuiet { get; set; }
    public bool Mirror { get; set; }
    /// <summary>The part of every blow that the hunter's best piece of plate takes (<see cref="Duel.DuelSimulation.ArmourShare"/>).</summary>
    public double Armour { get; private set; }

    /// <summary>The rules of the next room: the hunter wears what they have found so far.</summary>
    public Duel.DuelSimulation Dress(Duel.DuelSimulation sim)
    {
        sim.ArmourShare = Math.Max(sim.ArmourShare, Armour);
        return sim;
    }

    /// <summary>Called when a piece has been picked up. A weaker one changes nothing.</summary>
    public void Wear(double share) => Armour = Math.Max(Armour, share);

    public Waits InHall => KusterFled ? Waits.Nobody : ConservatoryQuiet ? Waits.Kuster : HelperGone ? Waits.Nobody : Waits.Helper;

    /// <param name="who">Who waited there when the hunter came in: the conservatory may have become quiet since.</param>
    public void WonInHall(Waits who)
    {
        if (who == Waits.Helper) HelperGone = true;
        if (who == Waits.Kuster) KusterFled = true;
    }
}
