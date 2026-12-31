namespace LanternLane.Vigil.Core.Exact;

/// <summary>
/// A fighter played by the rules: the other one in the game, and with other settings the practice players of the tests. It
/// only sees what a person sees, the other's posture a reaction time late. Seeded, so a fight can be played again.
/// </summary>
public sealed class DuelMind
{
    /// <summary>Steps until it answers a blow it sees begin, give or take <see cref="Scatter"/>.</summary>
    public int Reaction { get; init; } = 20;
    public int Scatter { get; init; } = 8;
    /// <summary>How often the answer is one drawn by lot.</summary>
    public double Mistakes { get; init; } = 0.15;
    /// <summary>Steps between two blows of its own, at least; and as many again by lot.</summary>
    public int Patience { get; init; } = 50;
    /// <summary>The one blow it knows; none for any.</summary>
    public BlowKind Only { get; init; }
    /// <summary>How near it wants to be before it strikes; it stops within a tenth of a metre beyond.</summary>
    public double Reach { get; init; } = 1.45;
    /// <summary>The one answer it knows; none for the right one.</summary>
    public GuardKind OnlyGuard { get; init; }
    public bool Defends { get; init; } = true;
    /// <summary>Whether it learns habits: a blow that follows the last one as it did before (again, or in turns) fools it not.</summary>
    public bool Learns { get; init; }
    /// <summary>Practice players of the roll: rolls whenever it can, or answers every blow by rolling.</summary>
    public bool Tumbles { get; init; }
    public int RollsBack { get; init; }
    public bool Attacks { get; init; } = true;

    private uint state;
    private int wait, seen, answerAt, lot, tumble;
    private BlowKind answering, last;
    private readonly BlowKind[] after = new BlowKind[5];
    private bool gives;

    /// <summary>The other one in the duel: slow to answer and often wrong.</summary>
    public static DuelMind Shadow(uint seed) => new(seed) { Reaction = 24, Mistakes = 0.35, Patience = 70, Learns = true };

    /// <summary>The shadow of the first real fight: it answers late, more often wrongly, and waits longer.</summary>
    public static DuelMind Apprentice(uint seed) => new(seed) { Reaction = 30, Mistakes = 0.55, Patience = 90, Learns = true };

    public DuelMind(uint seed) => state = seed * 2654435761u + 1;

    private double Next()
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state / 4294967296.0;
    }

    public Intent Act(ExactDuel duel, int me)
    {
        var self = duel.Fighters[me];
        var other = duel.Fighters[1 - me];
        if (wait > 0) wait--;
        if (tumble > 0) tumble--;
        // a blow coming
        bool coming = other.State is FighterState.Windup or FighterState.Strike && !other.Spent;
        if (coming)
        {
            if (answering != other.Blow)
            {
                answering = other.Blow;
                seen = 0;
                answerAt = Reaction + (int)((Next() - 0.5) * 2 * Scatter);
                gives = Next() < Mistakes && !(Learns && (other.Blow == last || other.Blow == after[(int)last]));
                after[(int)last] = other.Blow;
                last = other.Blow;
                lot = (int)(Next() * 4);
            }
            if (++seen >= answerAt && Defends)
            {
                if (RollsBack == 0) return Answer(gives ? (BlowKind)(1 + lot) : other.Blow);
                // rolls as the blow is about to leave its wind-up, away or through as it pleases
                if (seen == answerAt + 6) return new Intent(Walk: RollsBack > 0 ? -1 : 1, Roll: true);
                return new Intent();
            }
        }
        else answering = BlowKind.None;

        if (!Attacks || self.State != FighterState.Ready) return new Intent(Guard: OnlyGuard);
        if (Tumbles && tumble == 0 && duel.Apart < 1.7)
        {
            tumble = 50;
            return new Intent(Walk: Next() < 0.5 ? -1 : 1, Roll: true);
        }
        // close to striking distance, and strike when the other is open or it has waited long enough
        bool open = other.State is FighterState.Recovery or FighterState.Reel;
        if (duel.Apart > Reach + 0.1) return new Intent(Walk: 1, Guard: OnlyGuard);
        if ((open || wait == 0) && !coming)
        {
            wait = Patience + (int)(Next() * Patience);
            var blow = Only != BlowKind.None ? Only : (BlowKind)(1 + (int)(Next() * 4));
            return new Intent(Blow: blow);
        }
        return new Intent(Guard: OnlyGuard);
    }

    private Intent Answer(BlowKind blow)
    {
        if (OnlyGuard != GuardKind.None) return new Intent(Guard: OnlyGuard);
        return blow switch
        {
            // the high guard is up sooner than knees are bent
            BlowKind.High => new Intent(Guard: GuardKind.High),
            BlowKind.Low => new Intent(Guard: GuardKind.Low),
            BlowKind.Thrust => new Intent(Guard: GuardKind.Middle),
            _ => new Intent(Guard: GuardKind.High)
        };
    }
}
