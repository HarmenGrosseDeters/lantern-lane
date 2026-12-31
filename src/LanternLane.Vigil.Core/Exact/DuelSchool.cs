namespace LanternLane.Vigil.Core.Exact;

/// <summary>
/// The way into the duel, one new thing at a time. In each lesson the shadow knows one kind of blow, shows it longer and does
/// not defend itself, and nobody falls; three blows met in a row bring the next. Then comes a first fight with all four blows,
/// still a little slower, and after that is won the shadow as it is.
/// </summary>
public sealed class DuelSchool
{
    public const int Needed = 3, FirstFight = 4, Master = 5;
    /// <summary>How near the blow must have begun for ducking under it to count.</summary>
    private const double DuckedFrom = 1.45;
    public const double LessonPace = 1.5, FirstPace = 1.25;
    /// <summary>The blow of each lesson, in the order they are learned.</summary>
    public static readonly BlowKind[] Lessons = { BlowKind.Chop, BlowKind.Thrust, BlowKind.Low, BlowKind.High };

    private readonly uint seed;
    private DuelMind shadow = null!;
    private bool open;
    private double swungFrom;

    public ExactDuel Duel { get; } = new();
    public int Stage { get; private set; }
    /// <summary>Blows of this lesson met in a row.</summary>
    public int Met { get; private set; }
    public bool Teaching => Stage < FirstFight;

    /// <summary>Fair rather than strict: the player counts a little slimmer than drawn and the shadow a little fuller.</summary>
    public const double PlayerGirth = 0.9, ShadowGirth = 1.1;

    public DuelSchool(uint seed, int stage = 0)
    {
        this.seed = seed;
        Duel.Fighters[0].Girth = PlayerGirth;
        Duel.Fighters[0].Rewarded = true;
        Duel.Fighters[1].Girth = ShadowGirth;
        Enter(Math.Clamp(stage, 0, Master));
    }

    private void Enter(int stage)
    {
        Stage = stage;
        Met = 0;
        open = false;
        shadow = Teaching ? new DuelMind(seed + (uint)stage) { Only = Lessons[stage], Defends = false, Patience = 50, Reach = 1.3 }
            : stage == FirstFight ? DuelMind.Apprentice(seed) : DuelMind.Shadow(seed);
        Duel.Fighters[1].Pace = Teaching ? LessonPace : stage == FirstFight ? FirstPace : 1;
    }

    public void Step(Intent me)
    {
        Duel.Step(me, shadow.Act(Duel, 1));
        if (!Teaching) return;
        foreach (var f in Duel.Fighters) f.Hp = ExactDuel.FullHp;
        var (one, other) = (Duel.Fighters[0], Duel.Fighters[1]);
        foreach (var e in Duel.Events)
        {
            if (e.Kind == ExactEventKind.Swing && e.Who == 1) (open, swungFrom) = (true, Duel.Apart);
            if (e.Kind == ExactEventKind.Hit && e.Who == 0) (Met, open) = (0, false);
            if (e.Kind == ExactEventKind.Clash && e.Who == 1 && open) (Met, open) = (Met + 1, false);
        }
        // a blow ducked under counts too, if it goes over a ducked head and would have reached; walking away does not
        if (open && other.State == FighterState.Recovery)
        {
            if (one.Duck > 0.5 && other.Blow is BlowKind.High or BlowKind.Thrust && swungFrom <= DuckedFrom) Met++;
            open = false;
        }
        // the next lesson begins when the shadow is at rest, so that no blow changes while it is on its way
        if (Met >= Needed && other.State == FighterState.Ready) Enter(Stage + 1);
    }
}
