namespace LanternLane.Vigil.Core.Shutter;

/// <summary>Six short lessons before the fight, each with one new thing. Nobody loses a life in them.</summary>
public sealed class ShutterLessons
{
    public const int Fight = 6;

    public int Stage { get; private set; }
    public ShutterFight Room { get; private set; } = null!;
    private uint seed;
    private int done;
    private double wait;

    public ShutterLessons(uint seed, int stage = 0)
    {
        this.seed = seed;
        Stage = Math.Clamp(stage, 0, Fight);
        Begin();
    }

    public string Hint => Stage switch
    {
        0 => "Linke Taste: Der Spalt brennt weg, was er trifft. Durch die Mitte nimmt er mehr.",
        1 => "Er weicht dem Spalt aus. Rechte Taste: Ein geschlossener Lichtring hält ihn. Säulen reißen Lücken.",
        2 => "Jetzt stürzt er auf dich. Halte die Leertaste gegen ihn: In den Schatten kommt er nicht.",
        3 => "Gefangen schreit er. Dein Schatten schluckt den Schrei.",
        4 => "Er wirft sein Licht. Der Spalt schleudert es dorthin, wohin du zeigst.",
        5 => "E: Steck deine Klinge in den Boden. Licht prallt von ihr ab, und das sieht er nicht kommen.",
        _ => ""
    };

    public void Begin()
    {
        done = 0;
        wait = 0;
        Room = new ShutterFight(seed)
        {
            Stands = Stage is 0 or 5, Slips = Stage is not (0 or 2), Lunges = Stage is 2 or Fight, Wails = Stage is 3 or Fight,
            Throws = Stage is 4 or Fight, Shines = Stage >= 5, Mercy = Stage < Fight
        };
    }

    public void Again()
    {
        seed++;
        Begin();
    }

    public void Skip()
    {
        Stage = Fight;
        Again();
    }

    public void Step(in ShutterInput input)
    {
        Room.Step(input);
        if (Stage == Fight) return;
        foreach (var e in Room.Events)
        {
            bool met = Stage switch
            {
                0 => e.Kind == ShutterEventKind.Cut,
                1 => e.Kind == ShutterEventKind.Cut && Room.Held,
                2 => e.Kind == ShutterEventKind.ShadowBroke,
                3 => e.Kind == ShutterEventKind.Blocked,
                4 => e.Kind == ShutterEventKind.Bitten,
                _ => e.Kind == ShutterEventKind.Banked
            };
            if (met) done++;
        }
        int enough = Stage >= 3 ? 1 : 2;
        if (done < enough && !Room.Over) return;
        if ((wait += ShutterFight.Dt) < 1.4) return;
        // a ghost cut down before the lesson was learnt comes again
        if (done >= enough) Stage++;
        Again();
    }
}
