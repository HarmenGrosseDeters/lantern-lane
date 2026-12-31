namespace LanternLane.Vigil.Core.Duel;

public enum Habit { None, DodgeLeft, DodgeRight, DodgeBack, Glare, KeepDistance, BehindPillar, DodgeThrough, BackCut }

/// <summary>
/// What the hunter did against the last attacks. Two of the last three answers alike, and the ghosts expect it again and prepare
/// for it. Answering differently each time gives them nothing to go by.
/// </summary>
public sealed class HabitMemory
{
    private readonly Queue<Habit> last = new();

    public void Note(Habit answer)
    {
        last.Enqueue(answer);
        if (last.Count > 3) last.Dequeue();
    }

    /// <summary>Two different answers among the last three: the ghosts cannot tell what comes next.</summary>
    public bool Puzzled => last.Where(h => h != Habit.None).Distinct().Count() > 1;

    public Habit Expect
    {
        get
        {
            foreach (var g in last.Where(h => h != Habit.None).GroupBy(h => h))
                if (g.Count() >= 2) return g.Key;
            return Habit.None;
        }
    }
}
