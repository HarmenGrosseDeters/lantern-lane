using g3;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>The first six are taught in this order inside the first fight; the small rooms teach all but <see cref="Come"/>.</summary>
public enum Lesson { Come, Glare, Strike, Cut, Dodge, Salt, None, Light, Shadow, Sneak, Flash }

/// <summary>Somebody who watches the fight, shows what to do and holds the ghosts back meanwhile.</summary>
public abstract class DuelTeacher
{
    /// <summary>Share of the damage the hunter takes while learning.</summary>
    public const double Gentle = 0.4;

    public Lesson Current { get; protected set; } = Lesson.None;
    public bool Over => Current == Lesson.None;
    /// <summary>Seconds since this lesson began.</summary>
    public double Age { get; protected set; }
    /// <summary>The fight stands still and waits for the key that is shown.</summary>
    public bool Waiting { get; protected set; }

    /// <summary>What the screen shows now: the key and what to do with it, or null.</summary>
    public abstract (string Key, string Text)? Shown(DuelSimulation s);
    /// <summary>What the screen shows: the lesson, else how the full lantern is let out.</summary>
    public (string Key, string Text)? Says(DuelSimulation s) => Shown(s) ?? (s.Won ? null : Flash.Shown);
    public FlashHint Flash { get; set; } = new();
    internal void Watch(DuelSimulation s)
    {
        Step(s);
        Flash.Step(s, Shown(s) == null);
    }
    /// <summary>A stroke drawn as an example, over and over, until the hunter has done it: from here to there.</summary>
    public virtual (Vector2d From, Vector2d To)? Example(DuelSimulation s) => null;
    /// <summary>Across a ghost, as the hunter sees it.</summary>
    protected static (Vector2d, Vector2d)? Across(DuelSimulation s, DuelGhost g)
    {
        var d = g.Position - s.Hunter;
        if (!g.Alive || g.Armour == null || g.ThrownTo != null || d.Length > 4) return null;
        var side = new Vector2d(-d.y, d.x).Normalized * 1.15;
        return (g.Position + side - d.Normalized * 0.2, g.Position - side - d.Normalized * 0.2);
    }
    /// <summary>How often it has been done and how often it has to be, or null.</summary>
    public virtual (int Done, int Of)? Progress => null;

    internal virtual double Patience => 1;
    internal virtual double MoreRest => 0;
    /// <summary>The ghost lets itself be ringed.</summary>
    internal virtual bool HoldsStill => false;
    /// <summary>The ghost breaks no pillars: in the small rooms they are what is being learnt.</summary>
    internal virtual bool SparesStone => false;
    internal virtual double LeastHp(DuelGhost g) => double.MinValue;
    /// <summary>Null leaves the choice to the ghost; otherwise the blow it may strike now, which may be none.</summary>
    internal virtual (GhostAttack? Attack, bool Decided) Choose(DuelGhost g, double distance) => (null, false);
    internal abstract void Step(DuelSimulation s);

    private const double HoldGlare = 0.10, HoldDodge = 0.14;
    private readonly HashSet<Lesson> waited = new();
    /// <summary>The button was right, but the mouse is not on the ghost.</summary>
    protected bool Astray { get; private set; }
    protected string GlareNow => Astray ? "Erst die Maus auf ihn, dann blenden" : "Jetzt! Maus auf ihn";

    /// <summary>The first blow to blind and the first to dodge stand still at the right moment until the answer comes.</summary>
    internal bool Waits(DuelSimulation s, in DuelInput input)
    {
        Waiting = false;
        if (Current is not (Lesson.Glare or Lesson.Dodge) || waited.Contains(Current)) return false;
        var g = s.Ghosts[0];
        if (g.Mood != GhostMood.Windup || s.Pause > 0 || s.State != HunterState.Free || g.Smashing) return false;
        if (g.Attack!.Windup - g.Timer > (Current == Lesson.Glare ? HoldGlare : HoldDodge) || !s.WouldTouch(g)) return false;
        var to = g.Position - s.Hunter;
        bool there = (input.Aim - s.Hunter).Normalized.Dot(to.Normalized) > 0.9;
        // a glare past him would only teach that it does not work
        if (Current == Lesson.Glare) Astray = !there && (Astray || input.Glare);
        if (Current == Lesson.Glare ? input.Glare && there : input.Dodge)
        {
            waited.Add(Current);
            return false;
        }
        return Waiting = true;
    }
}

/// <summary>
/// Teaches the fight inside the fight, one thing at a time. While it lasts the verger attacks slowly and only with the blow the lesson
/// needs, nothing kills, and the first blow to blind and the first to dodge stand still at the right moment until the answer comes.
/// Afterwards it only gives a tip now and then.
/// </summary>
public sealed class DuelLessons : DuelTeacher
{
    /// <summary>The ring of salt is not needed to win: whoever does not manage it gets on without.</summary>
    public const double SaltTime = 45;

    private bool almostCut, emptyRing, dodged, hurt;
    private double tipAge = 99, tipRest = 6;
    private bool tipLearnt;

    /// <param name="onlyTips">For whoever has been through the lessons already.</param>
    public DuelLessons(bool onlyTips = false)
    {
        Current = onlyTips ? Lesson.None : Lesson.Come;
    }

    /// <summary>What the screen shows now: the key and what to do with it, or null.</summary>
    public override (string Key, string Text)? Shown(DuelSimulation s)
    {
        // whoever has won and walks on needs none of these any more
        if (s.Won) return null;
        var g = s.Ghosts[0];
        bool open = g.ThrownTo != null;
        switch (Current)
        {
            case Lesson.Come: return ("{move}", "Geh zu ihm");
            case Lesson.Strike when open: return ("{blade}", "Er ist offen: schlag in den goldenen Bogen");
            case Lesson.Glare or Lesson.Strike:
                return ("{glare}", Waiting ? GlareNow : Current == Lesson.Glare ? "Maus auf ihn: blende ihn, wenn der Ring sich schließt" : "Blende ihn noch einmal, dann schlag zu");
            case Lesson.Cut:
                return ("{blade} halten, Maus ziehen", almostCut ? "Fast: zieh ganz hinüber, von Rand zu Rand" : "Drück neben ihm, zieh quer über ihn, lass los");
            case Lesson.Dodge:
                return ("{dodge} und Richtung", Waiting ? "Jetzt zur Seite!" : "Diesem Schlag weichst du aus: heraus aus der Fläche");
            case Lesson.Salt:
                return ("{salt}{hold} und laufen", emptyRing ? "Er muss im Ring stehen: lauf noch einmal um ihn herum" : "Lauf eng um ihn herum, zurück zum Anfang der Linie");
        }
        return tipAge < 5 ? ("Tipp", "Schneide den Pfeiler neben ihm: das Stück trifft ihn, trotz Platte") : null;
    }

    public override (Vector2d From, Vector2d To)? Example(DuelSimulation s) => Current == Lesson.Cut ? Across(s, s.Ghosts[0]) : null;

    /// <summary>How much longer a glare opens him while that is being learnt.</summary>
    internal override double Patience => Current is Lesson.Glare or Lesson.Strike ? 2.6 : 1;

    /// <summary>The fight itself begins after the lessons.</summary>
    internal override double LeastHp(DuelGhost g) => Over ? double.MinValue : g.MaxHp * 0.82;

    internal override double MoreRest => Over ? 0 : 1.2;

    internal override bool HoldsStill => Current == Lesson.Salt;

    internal override (GhostAttack? Attack, bool Decided) Choose(DuelGhost g, double distance) => (Over ? null : Attack(distance), !Over);

    /// <summary>The blow that this lesson needs, or null for none.</summary>
    private GhostAttack? Attack(double distance) => Current switch
    {
        Lesson.Come or Lesson.Salt => null,
        Lesson.Dodge => distance < 2.8 ? GhostAttack.Slam : null,
        _ => distance < 2.2 ? GhostAttack.Sweep : null
    };

    internal override void Step(DuelSimulation s)
    {
        Age += DuelSimulation.Dt;
        var g = s.Ghosts[0];
        if (Over) { StepTip(s, g); return; }
        bool done = false;
        if (Current == Lesson.Come) done = (g.Position - s.Hunter).Length < 3.4;
        if (Current == Lesson.Salt && Age > SaltTime && g.Seal == null) done = true;
        foreach (var e in s.Events.ToList())
            switch (e.Kind)
            {
                case DuelEventKind.Opened: done |= Current == Lesson.Glare; break;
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
        DuelEventKind.Nothing => s.ShutterClosed ? "Ohne Licht triffst du nichts" : "Er steht im Dunkeln: erst muss dein Licht auf ihn fallen",
        DuelEventKind.GlaredTooEarly => "Zu früh geblendet: dein Licht war schon gesunken",
        DuelEventKind.GlareShut => "Die Laterne ist zu",
        DuelEventKind.GlareAstray => e.Amount > 0 ? "Der Pfeiler hält dein Licht auf" : "Vorbei geleuchtet: Maus auf ihn",
        DuelEventKind.Opened => s.Ghosts.Any(g => g.Blinded) ? "Geblendet! Schlag zu!" : "Offen!",
        DuelEventKind.Staggered => "Offen! Schlag zu!",
        DuelEventKind.CutSwing when e.Amount > 0 => "Zu lange gewartet: der Schnitt ging von selbst los",
        DuelEventKind.Braced => "Damit hat er gerechnet: Hand vor den Augen",
        DuelEventKind.LanternEmpty => $"Der Blitz braucht noch {DuelSimulation.FullCharge - (int)e.Amount} × Blenden",
        DuelEventKind.Dazzled => "Vom Blitz getroffen!",
        DuelEventKind.Startled => "Erschrocken!",
        DuelEventKind.Unmoved => "Er erschrickt nur, wenn du vorher auf zwei Arten geantwortet hast",
        DuelEventKind.SealFizzled => "Der Ring war leer",
        DuelEventKind.SaltScattered => "Er hat die Linie zertreten",
        DuelEventKind.ChunkHit => "Der Stein trifft durch die Platte",
        _ => null
    };
}
