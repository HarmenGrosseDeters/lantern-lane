namespace LanternLane.Vigil.Core.Armour;

/// <summary>
/// What the guard remembers of the hunter: the last answers to his blows, and the last places that were struck. Three answers of four alike (of the light
/// already two), or four places of five, and he expects it again. He forgets it as soon as it is no longer the most of what he sees.
/// </summary>
public sealed class SwiftHabits
{
    private readonly Queue<SwiftHabit> answers = new();
    private readonly Queue<Plate> places = new();

    public SwiftHabit Expects { get; private set; }
    public Plate Place { get; private set; }
    /// <summary>What he has just understood, until he has shown it.</summary>
    public (SwiftHabit Habit, Plate Place)? New { get; private set; }

    public void Answered(SwiftHabit how)
    {
        answers.Enqueue(how);
        if (answers.Count > 4) answers.Dequeue();
        var most = answers.Where(a => a != SwiftHabit.None).GroupBy(a => a).MaxBy(g => g.Count());
        if (most != null && most.Count() >= 3 && Expects != most.Key) New = (most.Key, default);
        // light in the eyes he does not let happen a third time
        else if (how == SwiftHabit.Glare && Expects != how && answers.Count(a => a == how) >= 2) New = (how, default);
    }

    public void Struck(Plate where)
    {
        places.Enqueue(where);
        if (places.Count > 5) places.Dequeue();
        var most = places.GroupBy(p => p).MaxBy(g => g.Count())!;
        // how somebody answers matters more to him than where they strike: one thing at a time
        if (most.Count() >= 4 && Expects is (SwiftHabit.None or SwiftHabit.Place) && New is not { Habit: not SwiftHabit.Place } && (Expects != SwiftHabit.Place || Place != most.Key)) New = (SwiftHabit.Place, most.Key);
    }

    /// <summary>He cannot use it: without a sword no place can be held.</summary>
    public void Drop() => New = null;

    /// <summary>He has shown that he understands, and from now on he acts on it.</summary>
    public void Take()
    {
        if (New is { } n) (Expects, Place) = n;
        New = null;
    }

    /// <summary>True when what he expected is no longer what the hunter does.</summary>
    public bool Forgets()
    {
        bool still = Expects switch
        {
            SwiftHabit.None => true,
            SwiftHabit.Place => places.Count(p => p == Place) >= 3,
            _ => answers.Count(a => a == Expects) >= 2
        };
        if (still) return false;
        Expects = SwiftHabit.None;
        return true;
    }
}
