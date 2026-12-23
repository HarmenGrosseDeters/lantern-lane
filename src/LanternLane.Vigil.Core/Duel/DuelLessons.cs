using g3;

namespace LanternLane.Vigil.Core.Duel;

public enum Lesson { Come, Parry, Strike, Cut, Dodge, Salt, None }

/// <summary>
/// Teaches the fight inside the fight, one thing at a time. While it lasts the verger attacks slowly and only with the blow the lesson
/// needs, nothing kills, and the first blow to parry and the first to dodge stand still at the right moment until the answer comes.
/// Afterwards it only gives a tip now and then.
/// </summary>
public sealed class DuelLessons
{
    /// <summary>Share of the damage the hunter takes during the lessons.</summary>
    public const double Gentle = 0.4;
    /// <summary>The ring of salt is not needed to win: whoever does not manage it gets on without.</summary>
    public const double SaltTime = 45;
    private const double HoldParry = 0.10, HoldDodge = 0.14;

    public Lesson Current { get; private set; } = Lesson.Come;
    public bool Over => Current == Lesson.None;
    /// <summary>Seconds since this lesson began.</summary>
    public double Age { get; private set; }
    /// <summary>The fight stands still and waits for the key that is shown.</summary>
    public bool Waiting { get; private set; }

    private readonly HashSet<Lesson> waited = new();
    private bool almostCut, emptyRing, dodged, hurt;
    private double tipAge = 99, tipRest = 6;
    private bool tipLearnt, flashLearnt;

    /// <param name="onlyTips">For whoever has been through the lessons already.</param>
    public DuelLessons(bool onlyTips = false)
    {
        if (onlyTips) Current = Lesson.None;
    }

    /// <summary>What the screen shows now: the key and what to do with it, or null.</summary>
    public (string Key, string Text)? Shown(DuelSimulation s)
    {
        var g = s.Ghosts[0];
        bool open = g.ThrownTo != null;
        switch (Current)
        {
            case Lesson.Come: return ("W A S D", "Geh zu ihm");
            case Lesson.Strike when open: return ("Linke Maustaste", "Er ist offen: schlag in den goldenen Bogen");
            case Lesson.Parry or Lesson.Strike:
                return ("Rechte Maustaste", Waiting ? "Jetzt!" : Current == Lesson.Parry ? "Wehre seinen Schlag ab, wenn der Ring sich schließt" : "Wehre ihn noch einmal ab, dann schlag zu");
            case Lesson.Cut:
                return ("Linke Maustaste halten und ziehen", almostCut ? "Fast: zieh ganz durch, von Rand zu Rand" : "Zieh quer durch seine Platte und lass los");
            case Lesson.Dodge:
                return ("Leertaste und Richtung", Waiting ? "Jetzt zur Seite!" : "Diesem Schlag weichst du aus: heraus aus der Fläche");
            case Lesson.Salt:
                return ("Umschalt halten und laufen", emptyRing ? "Er muss im Ring stehen: lauf noch einmal um ihn herum" : "Lauf eng um ihn herum, zurück zum Anfang der Linie");
        }
        if (!flashLearnt && s.Charge >= DuelSimulation.FullCharge) return ("Q antippen", "Die Laterne ist geladen: ihr Blitz blendet alle, die im Licht stehen");
        return tipAge < 5 ? ("Tipp", "Schneide den Pfeiler neben ihm: das Stück trifft ihn, trotz Platte") : null;
    }

    /// <summary>How much longer a parry opens him while that is being learnt.</summary>
    internal double Patience => Current is Lesson.Parry or Lesson.Strike ? 2.6 : 1;

    /// <summary>The fight itself begins after the lessons.</summary>
    internal double LeastHp(DuelGhost g) => Over ? double.MinValue : g.MaxHp * 0.82;

    internal double MoreRest => Over ? 0 : 1.2;

    /// <summary>The blow that this lesson needs, or null for none.</summary>
    internal GhostAttack? Attack(double distance) => Current switch
    {
        Lesson.Come or Lesson.Salt => null,
        Lesson.Dodge => distance < 2.8 ? GhostAttack.Slam : null,
        _ => distance < 2.2 ? GhostAttack.Sweep : null
    };

    internal bool Waits(DuelSimulation s, in DuelInput input)
    {
        Waiting = false;
        if (Current is not (Lesson.Parry or Lesson.Dodge) || waited.Contains(Current)) return false;
        var g = s.Ghosts[0];
        if (g.Mood != GhostMood.Windup || s.Pause > 0 || s.State != HunterState.Free || g.Smashing) return false;
        if (g.Attack!.Windup - g.Timer > (Current == Lesson.Parry ? HoldParry : HoldDodge) || !s.WouldTouch(g)) return false;
        if (Current == Lesson.Parry ? input.Parry : input.Dodge)
        {
            waited.Add(Current);
            return false;
        }
        return Waiting = true;
    }

    internal void Step(DuelSimulation s)
    {
        Age += DuelSimulation.Dt;
        flashLearnt |= s.Events.Any(e => e.Kind == DuelEventKind.LanternFlash);
        var g = s.Ghosts[0];
        if (Over) { StepTip(s, g); return; }
        bool done = false;
        if (Current == Lesson.Come) done = (g.Position - s.Hunter).Length < 3.4;
        if (Current == Lesson.Salt && Age > SaltTime && g.Seal == null) done = true;
        foreach (var e in s.Events.ToList())
            switch (e.Kind)
            {
                case DuelEventKind.Opened: done |= Current == Lesson.Parry; break;
                case DuelEventKind.Wound: done |= Current == Lesson.Strike && g.ThrownTo != null; break;
                case DuelEventKind.ArmourFell: done |= Current == Lesson.Cut; break;
                case DuelEventKind.ArmourCut: almostCut = true; break;
                case DuelEventKind.Windup: dodged = hurt = false; break;
                case DuelEventKind.Dodge: dodged = true; break;
                case DuelEventKind.HunterHurt: hurt = true; break;
                case DuelEventKind.SealFizzled: emptyRing = true; break;
                case DuelEventKind.SealClosed: done |= Current == Lesson.Salt && g.Seal != null; break;
            }
        if (Current == Lesson.Dodge && g.Mood == GhostMood.Recover && dodged && !hurt) done = true;
        if (!done) return;
        s.Learnt(Current);
        Current++;
        Age = 0;
        dodged = almostCut = false;
        if (Over) s.Refresh();
    }

    private void StepTip(DuelSimulation s, DuelGhost g)
    {
        tipAge += DuelSimulation.Dt;
        tipRest -= DuelSimulation.Dt;
        if (s.Events.Any(e => e.Kind == DuelEventKind.ChunkHit)) { tipLearnt = true; tipAge = 99; }
        if (tipLearnt || tipRest > 0 || !g.Alive) return;
        bool near = s.Level.Obstacles.Any(o => o.Active && o.Kind == Geometry.ObstacleKind.BrittlePillar && (o.Center - g.Position).Length < 1.9 && (o.Center - s.Hunter).Length < 2.4);
        if (!near) return;
        tipAge = 0;
        tipRest = 25;
    }
}

/// <summary>One short sentence that says why something did or did not work. It stands where it happened.</summary>
public static class DuelReasons
{
    public static string? For(DuelEvent e, DuelSimulation s) => e.Kind switch
    {
        DuelEventKind.Clang => "Die Platte hält",
        DuelEventKind.Nothing => s.ShutterClosed ? "Ohne Licht triffst du nichts" : "Im Schatten triffst du ihn nicht",
        DuelEventKind.ParriedTooEarly => "Zu früh abgewehrt",
        DuelEventKind.Opened => "Offen!",
        DuelEventKind.Braced => "Damit hat er gerechnet",
        DuelEventKind.LanternEmpty => $"Der Blitz braucht noch {DuelSimulation.FullCharge - (int)e.Amount} × Abwehren",
        DuelEventKind.Dazzled => "Geblendet!",
        DuelEventKind.Startled => "Erschrocken!",
        DuelEventKind.SealFizzled => "Der Ring war leer",
        DuelEventKind.SaltScattered => "Er hat die Linie zertreten",
        DuelEventKind.ChunkHit => "Der Stein trifft durch die Platte",
        _ => null
    };
}
