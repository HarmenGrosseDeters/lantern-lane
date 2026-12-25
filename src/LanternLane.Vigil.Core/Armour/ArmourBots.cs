using g3;

namespace LanternLane.Vigil.Core.Armour;

/// <summary>
/// Practice players for the armour trial. They see the guard's posture as late as a person does and say whether a fight is fair, never whether it is fun.
/// Seeded, so that a fight can be played again.
/// </summary>
public sealed class ArmourBots
{
    /// <summary>Steps from the beginning of his blow until they know which it is, give or take <see cref="Scatter"/>.</summary>
    public int Reaction { get; init; } = 16;
    public int Scatter { get; init; } = 6;
    /// <summary>How often the answer comes at the wrong time or not at all.</summary>
    public double Mistakes { get; init; } = 0.12;
    /// <summary>The answers in turn; null for one drawn by lot each time.</summary>
    public SwiftHabit[]? Answers { get; init; }
    /// <summary>The one height it strikes at; null for wherever a plate is torn or open.</summary>
    public double? Height { get; init; }
    /// <summary>Strikes without a pause and never answers.</summary>
    public bool Hammers { get; init; }
    /// <summary>Uses the heavy cut on torn plates.</summary>
    public bool Heavy { get; init; } = true;
    /// <summary>Blows in one opening, at most.</summary>
    public int Greed { get; init; } = 2;

    private uint state;
    private int seen, answerAt, turn, blows;
    private bool wrong;
    private SwiftHabit chosen;
    private SwiftState was;
    private int attack;

    public ArmourBots(uint seed) => state = Math.Max(1, seed * 2654435761u + 7);

    /// <summary>A used player who varies, a slow beginner, and players who know one thing only.</summary>
    public static ArmourBots Varied(uint seed) => new(seed);
    public static ArmourBots Slow(uint seed) => new(seed) { Reaction = 26, Scatter = 9, Mistakes = 0.30 };
    public static ArmourBots Always(uint seed, params SwiftHabit[] what) => new(seed) { Answers = what };
    public static ArmourBots SamePlace(uint seed, double height) => new(seed) { Height = height };
    public static ArmourBots Hammer(uint seed, double height) => new(seed) { Height = height, Hammers = true };

    private double Next()
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state / 4294967296.0;
    }

    public SwiftInput Act(ArmourFight s)
    {
        Vector2d to = s.Guard.Position - s.Hunter.Position, ahead = to.Normalized, left = new(-ahead.y, ahead.x);
        double look = Math.Atan2(to.y, to.x), apart = to.Length, aim = Height ?? Place(s);
        var goal = s.Room.Towards(s.Hunter.Position, s.Guard.Position, 0.45);
        var walk = (goal - s.Hunter.Position).Normalized;
        if (Hammers) return new(apart > 1.55 ? walk : Vector2d.Zero, look, aim, Strike: apart < 1.9 && s.Hunter.State != SwiftState.Windup);
        var g = s.Guard;
        if (g.State == SwiftState.Windup && s.Attacks != attack)
        {
            (attack, seen, blows) = (s.Attacks, 0, 0);
            wrong = Next() < Mistakes;
            // the answer belongs to the end of the wind-up
            int late = Math.Max(Reaction + (int)((Next() - 0.5) * 2 * Scatter), (int)(g.Data!.Windup * 60) - 10 + (int)((Next() - 0.5) * Scatter));
            answerAt = wrong ? late + 12 : late;
            chosen = Answers != null ? Answers[turn++ % Answers.Length] : Next() switch { < 0.30 => SwiftHabit.Left, < 0.60 => SwiftHabit.Right, < 0.80 => SwiftHabit.Back, _ => SwiftHabit.Glare };
        }
        was = g.State;
        if (g.State is SwiftState.Windup or SwiftState.Strike)
        {
            seen++;
            if (seen == answerAt)
            {
                if (chosen == SwiftHabit.Glare) return new(Vector2d.Zero, look, 1.7, Glare: true);
                var way = chosen switch { SwiftHabit.Left => left, SwiftHabit.Right => -left, SwiftHabit.Through => ahead, _ => -ahead };
                return new(way, look, aim, Dodge: true);
            }
            return new(Vector2d.Zero, look, aim);
        }
        bool open = g.State == SwiftState.Reel && g.ReelFor - g.Timer > 0.15 || g.State == SwiftState.Recovery && g.Timer < g.Data!.Recovery - 0.15 || g.State == SwiftState.Insight;
        if (g.State == SwiftState.Ready) blows = Math.Min(blows, Greed);
        if (apart > 1.60) return new(walk * (open || apart > 2.6 ? 1 : 0.4), look, aim);
        if (s.Hunter.State is SwiftState.Windup or SwiftState.Strike) return new(Vector2d.Zero, look, aim);
        if (open && s.Hunter.State is SwiftState.Ready or SwiftState.Recovery && blows < Greed + 1)
        {
            if (s.Hunter.State == SwiftState.Recovery && s.Hunter.Timer < 0.1) return new(Vector2d.Zero, look, aim);
            blows++;
            bool cut = Heavy && s.Plates.Any(p => p.Torn) && Height == null || Heavy && Height != null && s.Plates.Any(p => p.Torn) && Next() < 0.5;
            return new(Vector2d.Zero, look, aim, Strike: !cut, Heavy: cut);
        }
        return new(-ahead * 0.3, look, aim);
    }

    /// <summary>What a person would look at: a plate that is torn, then a gap that still shines, then the plate that has already been struck.</summary>
    private static double Place(ArmourFight s)
    {
        int best = 0;
        double most = double.MinValue;
        for (int i = 0; i < s.Plates.Length; i++)
        {
            var p = s.Plates[i];
            double worth = p.Off ? p.Dark ? -5 : 3 : p.Torn ? 4 : p.Wear;
            // what he covers is left alone
            if (s.Habits.Expects == SwiftHabit.Place && s.Habits.Place == (Plate)i) worth -= 6;
            if (worth > most) (most, best) = (worth, i);
        }
        return (Plate)best switch { Plate.Helm => 1.72, Plate.Breast => 1.40, Plate.Belt => 1.05, Plate.ArmL or Plate.ArmR => 1.20, _ => 0.50 };
    }

    /// <summary>One whole fight.</summary>
    public static ArmourFight Play(uint seed, Func<uint, ArmourBots> player, double limit = 240, Action<ArmourFight>? watch = null)
    {
        var fight = new ArmourFight(seed);
        var bot = player(seed);
        while (!fight.Over && fight.Time < limit)
        {
            fight.Step(bot.Act(fight));
            watch?.Invoke(fight);
        }
        return fight;
    }
}
