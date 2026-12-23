using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The way to the verger: small rooms that teach one thing each. A door only counts what its room teaches, so nobody gets through with
/// something else, and nobody dies on the way.
/// </summary>
public static class DuelRooms
{
    public sealed record Entry(Lesson Teaches, string Name, Func<uint, DuelSimulation> Enter);

    public static readonly IReadOnlyList<Entry> All = new Entry[]
    {
        new(Lesson.Light, "Die Vorhalle", s => Room(Lesson.Light, s, Hall(10, 8.5, (3.0, 4.4), (7.0, 4.4)), DuelGhost.Shade(new(3.0, 6.0), 1), DuelGhost.Shade(new(7.0, 6.0), 2))),
        new(Lesson.Dodge, "Die Glockenstube", s => Room(Lesson.Dodge, s, Hall(10, 9), DuelGhost.Guard(new(5, 6.4), new(5, 1.6), firm: true))),
        new(Lesson.Glare, "Die Wachstube", s => Room(Lesson.Glare, s, Hall(10, 9), DuelGhost.Guard(new(5, 6.4), new(5, 1.6), turn: 6))),
        new(Lesson.Cut, "Der Lettner", s => Room(Lesson.Cut, s, Screen(), DuelGhost.Guard(new(5.25, 8.6), new(5.25, 1.6), plate: DuelGhost.ClosedPlate()))),
        new(Lesson.Shadow, "Der Kreuzgang", s => Room(Lesson.Shadow, s, Hall(12, 10, (3.5, 5.0), (8.5, 5.0)), DuelGhost.Guard(new(6, 7.8), new(6, 1.6), firm: true, turn: 6, pace: 0.5))),
        new(Lesson.Salt, "Die Sakristei", s => Room(Lesson.Salt, s, Hall(11, 10), DuelGhost.Guard(new(5.5, 6.6), new(5.5, 1.6), firm: true, turn: 6))),
        new(Lesson.Sneak, "Die Schatzkammer", s => Room(Lesson.Sneak, s, Hall(11, 10, (2.6, 5.4), (8.4, 5.4)), DuelGhost.Guard(new(5.5, 6.8), new(5.5, 1.6), still: true, firm: true, turn: 12))),
        new(Lesson.Flash, "Die Turmtreppe", s => Room(Lesson.Flash, s, Hall(12, 10.5, (6.0, 5.4)), DuelGhost.Guard(new(3.4, 7.6), new(6, 1.6), firm: true, turn: 6), DuelGhost.Guard(new(8.6, 7.6), new(6, 1.6), id: 2, firm: true, turn: 6)))
    };

    private static DuelSimulation Room(Lesson lesson, uint seed, DuelRoom room, params DuelGhost[] ghosts) => new(room, seed, ghosts, new RoomTeacher(lesson));

    private static DuelRoom Hall(double wide, double deep, params (double X, double Y)[] pillars)
    {
        const double k = 1.2;
        var outer = new Polygon2d(new[]
        {
            new Vector2d(k, 0), new(wide - k, 0), new(wide, k), new(wide, deep - k), new(wide - k, deep), new(k, deep), new(0, deep - k), new(0, k)
        });
        var stones = pillars.Select((p, i) => Pillar(1 + i, Enumerable.Range(0, 8)
            .Select(j => new Vector2d(p.X, p.Y) + new Vector2d(Math.Cos(Math.PI / 8 + j * Math.PI / 4), Math.Sin(Math.PI / 8 + j * Math.PI / 4)) * 0.85))).ToList();
        return new DuelRoom(outer, stones, new Vector2d(wide / 2, 1.6), new Vector2d(wide / 2, deep - 2), new Vector2d(wide / 2, deep - 0.4));
    }

    /// <summary>A row of square pillars across the room, too close together to pass. A slice off one of them is enough.</summary>
    private static DuelRoom Screen()
    {
        const double side = 1.5, gap = 0.5;
        const int n = 5;
        double wide = n * side + (n + 1) * gap;
        var hall = Hall(wide, 11);
        double first = (wide - n * side - (n - 1) * gap) / 2;
        var row = Enumerable.Range(0, n).Select(i =>
        {
            double x = first + i * (side + gap);
            return Pillar(1 + i, new Vector2d[] { new(x, 4.4), new(x + side, 4.4), new(x + side, 5.6), new(x, 5.6) });
        }).ToList();
        return hall with { Pillars = row };
    }

    private static LevelObstacle Pillar(int id, IEnumerable<Vector2d> ring) =>
        VigilLevelGeometry.CreateObstacle(id, "Pfeiler", ObstacleKind.BrittlePillar, ring.ToArray(), 2.1);
}

/// <summary>Counts what the room teaches and opens the door when it has been done often enough.</summary>
public sealed class RoomTeacher : DuelTeacher
{
    private readonly Lesson lesson;
    private readonly int of;
    private int done;
    private double held;
    private bool through, missed, wasOpen;
    private int opened, blows, taps;
    private string mistake = "";
    private double mistakeAge = 99;

    public RoomTeacher(Lesson lesson)
    {
        Current = this.lesson = lesson;
        of = lesson switch { Lesson.Dodge or Lesson.Glare => 3, Lesson.Light or Lesson.Salt or Lesson.Sneak => 2, _ => 1 };
    }

    public override (int Done, int Of)? Progress => of > 1 && !Over ? (done, of) : null;

    public override (string Key, string Text)? Shown(DuelSimulation s)
    {
        if (s.DoorOpen) return ("{move}", "Die Tür ist offen: geh hindurch");
        var g = s.Ghosts[0];
        bool near = s.Ghosts.Any(o => o.Alive && s.IsSolid(o) && (o.Position - s.Hunter).Length < 2.2);
        switch (lesson)
        {
            case Lesson.Light:
                return near ? ("{blade}", "Dein Licht fällt auf ihn: schlag zu")
                    : ("{move}", "Hinter dem Pfeiler ist es dunkel: geh herum, bis dein Licht auf den Geist fällt");
            case Lesson.Dodge:
                return ("{dodge} und Richtung", Waiting ? "Jetzt zur Seite!" : "Weich aus, wenn der Ring sich schließt");
            case Lesson.Glare when g.ThrownTo != null: return ("{blade}", "Er ist offen: schlag in den goldenen Bogen");
            case Lesson.Glare: return ("{glare}", Waiting ? GlareNow : "Maus auf ihn: blende ihn, wenn der Ring sich schließt");
            case Lesson.Cut when g.ThrownTo != null: return ("{blade}", blows == 0 ? "Schnell: zwei Hiebe in das Loch!" : "Noch einer!");
            case Lesson.Cut:
                return ("{blade} halten, Maus ziehen", mistakeAge < 4 ? mistake
                    : !through ? "Drück neben dem Pfeiler, zieh die Maus quer hinüber, lass los"
                    : missed ? "Zu langsam, er hat sich geschlossen: erst schneiden, dann gleich zwei Hiebe" : "Drück neben ihm, zieh quer über ihn, lass los");
            case Lesson.Shadow:
                return ("{move}", g.InDark ? "Er kommt nicht heraus: bleib so stehen" : "Lauf so, dass ein Pfeiler zwischen euch steht: Schatten hält ihn fest");
            case Lesson.Salt:
                return ("{salt}{hold} und laufen", done == 0 ? "Lauf eng um ihn herum, zurück zum Anfang der Linie" : "Noch einmal, jetzt wehrt er sich");
            case Lesson.Sneak:
                return !s.ShutterClosed ? ("{lantern}{hold}", "Schließ die Laterne: im Dunkeln sieht und hört er dich nicht")
                    : (g.Position - s.Hunter).Length < DuelSimulation.StartleReach - 0.4 && g.Mood == GhostMood.Search &&
                      s.ClosedFor >= DuelSimulation.HiddenTime && s.Time >= g.StartledUntil ? ("{lantern}{release}", "Jetzt öffnen! Das Licht erschreckt ihn")
                    : ("{move}", "Schleich dich dicht an ihn heran");
            default:
                return s.Charge >= DuelSimulation.FullCharge ? ("{lantern} antippen", "Lass den Blitz heraus, wenn beide im Licht stehen")
                    : ("{glare}", "Jedes Blenden zur rechten Zeit lädt die Laterne: drei Flammen sind voll");
        }
    }

    public override (Vector2d From, Vector2d To)? Example(DuelSimulation s)
    {
        if (lesson != Lesson.Cut || Over) return null;
        if (through) return Across(s, s.Ghosts[0]);
        // down through the nearest pillar, a little beside its middle
        var o = s.Level.Obstacles.Where(o => o.Active).MinBy(o => (o.Center - s.Hunter).Length);
        return o == null ? null : (new(o.Center.x - 0.2, o.Polygon.Outer.Bounds.Min.y - 0.35), new(o.Center.x - 0.2, o.Polygon.Outer.Bounds.Max.y + 0.35));
    }

    internal override double Patience => lesson is Lesson.Glare or Lesson.Cut ? 2.0 : 1;
    internal override double MoreRest => 0.7;
    internal override bool SparesStone => true;
    internal override bool HoldsStill => lesson == Lesson.Salt && done == 0;
    // what the door counts is not health
    internal override double LeastHp(DuelGhost g) => lesson is Lesson.Light ? double.MinValue : g.MaxHp * 0.3;

    internal override (GhostAttack? Attack, bool Decided) Choose(DuelGhost g, double distance) => lesson switch
    {
        Lesson.Dodge => (distance < 2.8 ? GhostAttack.Slam : null, true),
        Lesson.Shadow => (distance < 2.2 ? GhostAttack.HookLeft : null, true),
        Lesson.Salt when done == 0 => (null, true),
        // not through the gaps of the screen
        Lesson.Cut when !through => (null, true),
        _ => (distance < 2.2 ? GhostAttack.Sweep : null, true)
    };

    internal override void Step(DuelSimulation s)
    {
        Age += DuelSimulation.Dt;
        if (Over) return;
        int before = done;
        foreach (var e in s.Events.ToList())
            switch (e.Kind)
            {
                case DuelEventKind.GhostGone when lesson == Lesson.Light: done++; break;
                case DuelEventKind.Evaded when lesson == Lesson.Dodge: done++; break;
                case DuelEventKind.Opened when lesson == Lesson.Glare: opened++; break;
                case DuelEventKind.Wound when lesson == Lesson.Glare && s.Ghosts[0].ThrownTo != null && opened > done: opened = ++done; break;
                // whoever is hit has not got the hang of it yet: luck alone opens no door
                case DuelEventKind.HunterHurt when lesson == Lesson.Flash: s.LoseCharge(); break;
                case DuelEventKind.HunterHurt when done > 0 && lesson != Lesson.Salt: before = --done; opened = Math.Min(opened, done); break;
                case DuelEventKind.StoneFell: through = true; mistakeAge = 99; break;
                case DuelEventKind.SealClosed when lesson == Lesson.Salt && s.Ghosts[0].Seal != null: done++; break;
                case DuelEventKind.Startled when lesson == Lesson.Sneak: done++; break;
                case DuelEventKind.LanternFlash when lesson == Lesson.Flash: done += s.Ghosts.Count(g => g.Dazzled) / 2; break;
            }
        if (lesson == Lesson.Cut) StepCut(s);
        if (lesson == Lesson.Shadow)
        {
            held = s.Ghosts[0].InDark && s.Light.Open ? held + DuelSimulation.Dt : 0;
            if (held > 1.5) done++;
        }
        if (done == before) return;
        s.Learnt(lesson);
        if (done < of) return;
        s.OpenDoor();
        Current = Lesson.None;
    }

    /// <summary>
    /// The rhythm of the fight against iron: one cut, then quick blows into the hole before it closes. Only both in this order count. For
    /// whoever is too slow the plate closes again, so that every try is the same.
    /// </summary>
    private void StepCut(DuelSimulation s)
    {
        var g = s.Ghosts[0];
        bool open = g.ThrownTo != null, cut = s.Events.Any(e => e.Kind == DuelEventKind.ArmourCut);
        if (s.Events.Any(e => e.Kind == DuelEventKind.Staggered)) (blows, mistakeAge) = (0, 99);
        else if (open && !cut && s.Events.Any(e => e.Kind == DuelEventKind.Wound) && ++blows == 2) done++;
        if (wasOpen && !open && blows < 2 && through)
        {
            missed = true;
            g.Armour = DuelGhost.ClosedPlate();
            g.ArmourVersion++;
        }
        wasOpen = open;

        // what went wrong, in the order of what is seen most often
        mistakeAge += DuelSimulation.Dt;
        void Say(string what) => (mistake, mistakeAge) = (what, 0);
        if (s.Events.Any(e => e.Kind == DuelEventKind.Swing) && !open && ++taps % 2 == 0) Say("Nicht tippen: halt die Taste fest, während du die Maus ziehst");
        if (s.State != HunterState.Cut || Math.Abs(s.StateTime - DuelSimulation.CutWindup) > DuelSimulation.Dt * 0.6) return;
        Vector2d a = s.Hunter + s.CutFrom, b = s.Hunter + s.CutTo;
        taps = 0;
        if (cut || s.Events.Any(e => e.Kind == DuelEventKind.StoneFell)) return;
        // the slit is no stone any more, so look beside it
        var beside = (b - a).Normalized.Perp * 0.06;
        bool InStone(Vector2d p) => s.Level.Obstacles.Any(o => o.Active && o.Polygon.Contains(p + beside));
        double far = through ? (g.Position - s.Hunter).Length - 0.8 : s.Level.Obstacles.Where(o => o.Active).Min(o => Math.Sqrt(o.Polygon.Outer.DistanceSquared(s.Hunter)));
        if (far > DuelSimulation.CutReach - (through ? 0.4 : 1.3)) Say("Zu weit weg: geh näher heran");
        else if (through ? (a - g.Position).Length < 0.8 : InStone(a)) Say("Zu spät gedrückt: fang neben ihm an, nicht auf ihm");
        else if (through ? (b - g.Position).Length < 0.8 : InStone(b)) Say("Zu früh losgelassen: zieh bis auf die andere Seite");
        else Say("Daneben: der Strich muss ganz hinüber, von einer Seite zur anderen");
    }
}
