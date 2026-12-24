namespace LanternLane.Vigil.Core.Duel;

/// <summary>One thing to learn: the key, a short line, the line while the fight stands still for it, and the event that shows it was done.</summary>
public sealed record TaughtStep(Lesson Lesson, string Key, string Text, string Now, DuelEventKind Done);

/// <summary>
/// Teaches what the first ghost of a room asks for, one short line at a time, and nothing else. Each enemy on the way through the villa
/// brings one new thing. While it lasts the ghost strikes seldom and hurts little.
/// </summary>
public abstract class VillaTeacher : DuelTeacher
{
    /// <summary>A move that will not come is not insisted on: after so long the next one follows.</summary>
    public const double GivesUp = 20;
    private readonly TaughtStep[] steps;
    private int at;

    protected VillaTeacher(params TaughtStep[] steps) => (this.steps, Current) = (steps, steps[0].Lesson);

    /// <summary>Ends the lessons at once, for the automatic walk.</summary>
    public void Stop() => (at, Current) = (steps.Length, Lesson.None);

    public override (string Key, string Text)? Shown(DuelSimulation s) =>
        Over || s.Won || s.Ghosts[0] is { Asleep: true } or { Alive: false } ? null : (steps[at].Key, Waiting ? steps[at].Now : steps[at].Text);

    internal override double MoreRest => Over ? 0 : 0.8;
    // whoever is still learning does not end the fight by accident
    internal override double LeastHp(DuelGhost g) => Over || g != Pupil ? double.MinValue : g.MaxHp * 0.7;
    private DuelGhost? Pupil { get; set; }

    internal override void Step(DuelSimulation s)
    {
        Pupil = s.Ghosts[0];
        if (Over || Pupil.Asleep) return;
        Age += DuelSimulation.Dt;
        bool done = s.Events.Any(e => e.Kind == steps[at].Done);
        if (!done && Age < GivesUp) return;
        if (done) s.Learnt(Current);
        Current = ++at < steps.Length ? steps[at].Lesson : Lesson.None;
        Age = 0;
    }
}

/// <summary>The yard: walking, stepping aside, striking, and at the end the locked door.</summary>
public sealed class YardTeacher : VillaTeacher
{
    /// <summary>Whoever has walked this far knows how.</summary>
    private const double Walked = 2.5;
    private readonly ForecourtYard yard;
    private g3.Vector2d? start;
    private bool walks;

    public YardTeacher(ForecourtYard yard) : base(
        new(Lesson.Dodge, "{dodge} + Richtung", "Weich aus, wenn er ausholt", "Jetzt, zur Seite!", DuelEventKind.Evaded),
        new(Lesson.Strike, "{blade}", "Geh nah heran und schlag zu", "", DuelEventKind.Wound)) => this.yard = yard;

    public override (string Key, string Text)? Shown(DuelSimulation s)
    {
        if (s.Ghosts is not [var g]) return null;
        if (g.Asleep) return walks || yard.Climbing(s) != null ? null : ("{move}", "Gehen");
        // the last lesson of the yard is taught by the locked door
        if (!g.Alive)
            return yard.DoorBroken ? ("{move}", "Durch die Tür")
                : yard.Notches > 0 ? ("{blade} halten, Maus ziehen", "Länger halten, quer über die Tür")
                : ("{blade} halten, Maus ziehen", "Schneid die Tür auf");
        return base.Shown(s);
    }

    internal override (GhostAttack? Attack, bool Decided) Choose(DuelGhost g, double distance) =>
        Over ? (null, false) : (distance < 1.9 ? GhostAttack.BucketSwing : null, true);

    internal override void Step(DuelSimulation s)
    {
        if (s.Ghosts.Count == 0) return;
        start ??= s.Hunter;
        walks |= s.Hunter.Distance(start.Value) > Walked;
        base.Step(s);
    }
}

/// <summary>The first visit of the hall: plate, and the light that opens it.</summary>
public sealed class GuardTeacher : VillaTeacher
{
    public GuardTeacher() : base(
        new(Lesson.Glare, "{glare}", "Er ist gepanzert: blende ihn", "Maus auf ihn, jetzt!", DuelEventKind.Opened),
        new(Lesson.Strike, "{blade}", "Geblendet ist er offen: schlag zu", "", DuelEventKind.Wound)) { }

    public override (string Key, string Text)? Shown(DuelSimulation s) =>
        Current == Lesson.Strike && s.Ghosts[0].ThrownTo == null ? ("{glare}", "Blende ihn noch einmal") : Astray && Waiting ? ("{glare}", GlareNow) : base.Shown(s);

    internal override double Patience => Over ? 1 : 2.6;
    internal override (GhostAttack? Attack, bool Decided) Choose(DuelGhost g, double distance) =>
        Over ? (null, false) : (distance < 2.2 ? GhostAttack.Sweep : null, true);
}

/// <summary>The conservatory: somebody who leaps out of the shadow and can be struck where the light falls.</summary>
public sealed class ShadeTeacher : VillaTeacher
{
    public ShadeTeacher() : base(
        new(Lesson.Dodge, "{dodge} + Richtung", "Er springt aus dem Schatten", "Jetzt, zur Seite!", DuelEventKind.Evaded),
        new(Lesson.Strike, "{blade}", "Im Licht triffst du ihn", "", DuelEventKind.Wound)) { }

    private bool fell, struck;

    /// <summary>When the shade is gone the moths come. They want the flame, and what stops them is new: one line, until it has worked once.</summary>
    public override (string Key, string Text)? Shown(DuelSimulation s)
    {
        if (s.Won || struck || !s.Ghosts.Any(g => g is { Alive: true, Asleep: false, Kind: GhostKind.Moth })) return base.Shown(s);
        return fell ? ("{blade}", "Er liegt am Boden: Licht auf, schlag zu") : ("{lantern}{hold}", "Er will in dein Licht: mach es aus, bevor er da ist");
    }

    internal override void Step(DuelSimulation s)
    {
        base.Step(s);
        if (fell && s.Events.Any(e => e.Kind == DuelEventKind.Wound)) struck = true;
        fell |= s.Events.Any(e => e.Kind == DuelEventKind.MothFell);
    }
}
