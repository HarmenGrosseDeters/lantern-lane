using g3;
using LanternLane.Vigil.Core.Geometry;
using Yard = LanternLane.Vigil.Core.Villa.Forecourt;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The forecourt of the villa as the rules see it (docs/vigil/first-loop.md, part 1), with the first fight of the game: whoever fetched
/// the water here climbs out of the well as the hunter walks past. Outline and places are those of <see cref="Yard"/>. One instance is one
/// visit of the yard: it remembers how far the ghost has climbed.
/// </summary>
public sealed class ForecourtYard
{
    /// <summary>So near the well the boards start to rattle.</summary>
    public const double RattlesAt = 3.4;
    /// <summary>Who goes a wide way round the well finds it coming past these lines, before the front door.</summary>
    public const double PastX = 11.2, PastY = 11.8;
    /// <summary>From the first rattle to the ghost standing on the cobbles; it can neither hurt nor be hurt until then.</summary>
    public const double ClimbTime = 2.2;
    /// <summary>How far from the middle of the well it comes to stand.</summary>
    public const double Rim = Yard.WellRadius + 0.7;

    /// <summary>A stroke across the locked door has to cover so much of its width to split it.</summary>
    public const double DoorCut = 0.9;
    private const double SeenFrom = 4;

    private double? since;

    /// <summary>The front door is locked and has to be cut open.</summary>
    public bool DoorBroken { get; private set; }
    /// <summary>The stroke that split the door, in the plan; the picture cuts it along this line.</summary>
    public (Vector2d From, Vector2d To)? Stroke { get; private set; }
    /// <summary>How often the door has been struck without giving way.</summary>
    public int Notches { get; private set; }

    /// <summary>Where the hunter stands after coming through a door, and which way they look; null for a door nobody comes through.</summary>
    public static (Vector2d At, Vector2d Facing)? Arrival(string door) => door is "arch" or "front" ? Yard.Entry(door) : null;

    public static DuelRoom Room()
    {
        var outer = new Polygon2d(new[] { new Vector2d(0, 0), new(Yard.Width, 0), new(Yard.Width, Yard.Depth), new(0, Yard.Depth) });
        var stones = new List<LevelObstacle>
        {
            Stone(1, "Brunnen", Round(Yard.Well, Yard.WellRadius), 0.8),
            Stone(2, "Nachtlicht", Round(Yard.NightLight, Yard.NightLightRadius), 1.9),
            Stone(3, "Karren", Box(6.9, 9.65, 15.3, Yard.Depth), 0.95),
            Stone(4, "Fässer", Box(4.7, 6.0, 15.5, Yard.Depth), 0.8),
            Stone(5, "Fass", Box(0, 0.55, 12.9, 13.5), 0.8)
        };
        return new DuelRoom(outer, stones, Yard.Arrival, Yard.Well);

        static LevelObstacle Stone(int id, string name, IReadOnlyList<Vector2d> ring, double height) =>
            VigilLevelGeometry.CreateObstacle(id, name, ObstacleKind.SolidWall, ring, height);
        static Vector2d[] Round(Vector2d at, double radius) =>
            Enumerable.Range(0, 12).Select(k => at + new Vector2d(Math.Cos(k * Math.PI / 6), Math.Sin(k * Math.PI / 6)) * radius).ToArray();
        static Vector2d[] Box(double x0, double x1, double y0, double y1) => new Vector2d[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) };
    }

    /// <summary>
    /// The room for a hunter who walks in: the ghost is still down the well, or, once it has been laid to rest, nobody. A player who
    /// knows the fight can leave the lessons out.
    /// </summary>
    public DuelSimulation Enter(string door, uint seed, bool beaten, bool teach = true)
    {
        (since, Stroke, Notches, DoorBroken) = (null, null, 0, beaten);
        var room = Room() with { Hunter = Arrival(door)!.Value.At };
        if (beaten) return new DuelSimulation(room, seed, Array.Empty<DuelGhost>());
        var carrier = WaterCarrier(Yard.Well, room.Hunter);
        carrier.Asleep = true;
        return new DuelSimulation(room, seed, new[] { carrier }, teach ? new YardTeacher(this) : null);
    }

    /// <summary>
    /// A guard with its plate, so that a blow from the front only rings: the glare opens it. Tougher than a helper of the verger, so
    /// that mashing and one answer to everything are not enough.
    /// </summary>
    public static DuelGhost WaterCarrier(Vector2d at, Vector2d knows) => new()
    {
        Id = 1, Kind = GhostKind.Warden, Helper = true, Radius = 0.55, MaxHp = 140, Hp = 140, Position = at, Heading = -Math.PI / 2,
        Armour = DuelGhost.WardenPlate(), Cooldown = 1.4, Knows = knows
    };

    /// <summary>How far the ghost has climbed, 0 to 1; null while nothing stirs and once it is out.</summary>
    public double? Climbing(DuelSimulation sim) =>
        since is { } from && sim.Ghosts is [{ Alive: true, Asleep: true }] ? Math.Clamp((sim.Time - from) / ClimbTime, 0, 1) : null;

    /// <summary>
    /// To be called after every step. Starts the climb when the hunter passes, lets the ghost loose at its end, and watches the blade at
    /// the door. True in the one step in which the climb starts: from then on there is a fight.
    /// </summary>
    public bool Wake(DuelSimulation sim)
    {
        Door(sim);
        if (sim.Ghosts is not [{ Alive: true, Asleep: true } g]) return false;
        if (since is not { } from)
        {
            var h = sim.Hunter;
            if (h.Distance(Yard.Well) > RattlesAt && h.x < PastX && h.y < PastY) return false;
            since = sim.Time;
            g.Position = OnRim(h);
            return true;
        }
        if (sim.Time - from < ClimbTime) return false;
        var to = OnRim(sim.Hunter);
        // never up into the hunter: then over the far side
        if (to.Distance(sim.Hunter) < 1.6) to = Yard.Well * 2 - to;
        g.Position = to;
        var look = sim.Hunter - to;
        (g.Asleep, g.Knows, g.KnowsAge, g.Heading) = (false, sim.Hunter, 0, Math.Atan2(look.y, look.x));
        return false;
    }

    /// <summary>Lays the ghost to rest at once, for the automatic walk and for pictures.</summary>
    public void Rest(DuelSimulation sim)
    {
        (sim.Lessons as YardTeacher)?.Stop();
        foreach (var g in sim.Ghosts) sim.ImpactGhost(g, 9999);
    }

    /// <summary>Breaks the door without a stroke, for the automatic walk and for pictures.</summary>
    public void Break() => (DoorBroken, Stroke) = (true, (new(Yard.Width, Yard.FrontY - 0.6), new(Yard.Width, Yard.FrontY + 0.5)));

    /// <summary>
    /// The door gives way to one drawn cut across it, once the yard is quiet. A tap, or a stroke that only grazes it, leaves a notch.
    /// </summary>
    private void Door(DuelSimulation sim)
    {
        if (DoorBroken || sim.Ghosts.Any(g => g.Alive) || Yard.Width - sim.Hunter.x > DuelSimulation.CutReach) return;
        double low = Yard.FrontY - Yard.DoorWidth / 2, high = Math.Min(Yard.Depth, Yard.FrontY + Yard.DoorWidth / 2);
        if (sim.State == HunterState.Cut && Math.Abs(sim.StateTime - DuelSimulation.CutWindup) <= DuelSimulation.Dt * 0.6)
        {
            if (OnDoor(sim.Hunter, sim.Hunter + sim.CutFrom, sim.Hunter + sim.CutTo) is not var (a, b)) return;
            double from = Math.Min(a.y, b.y), to = Math.Max(a.y, b.y);
            if (Math.Min(high, to) - Math.Max(low, from) >= DoorCut) (DoorBroken, Stroke) = (true, (a, b));
            else if (to > low && from < high) Notches++;
        }
        else if (sim.Events.Any(e => e.Kind == DuelEventKind.Swing) && Yard.Width - sim.Hunter.x < DuelSimulation.StrikeReach &&
                 sim.Aim.x > 0.3 && sim.Hunter.y > low - 0.3 && sim.Hunter.y < high + 0.3)
            Notches++;
    }

    /// <summary>
    /// The stroke as it lies on the door. The door stands upright but the rules aim on a level plane, so a mouse that rests on the wood
    /// means a place far behind it: each end is laid onto the wall along the line from where one looks, some way behind the hunter. From
    /// the hunter's own place the door would shrink to nothing for somebody standing right at it. Each end keeps its own distance in x,
    /// which leans the split. Null if the stroke does not come within a metre of the wall.
    /// </summary>
    private static (Vector2d From, Vector2d To)? OnDoor(Vector2d hunter, Vector2d a, Vector2d b)
    {
        if (Math.Max(a.x, b.x) < Yard.Width - 1.0) return null;
        // a blade reaches less far back than the eye stands, so both ends lie in front of it
        double eye = hunter.x - SeenFrom;
        Vector2d Lay(Vector2d p) => new(p.x, hunter.y + (p.y - hunter.y) * (Yard.Width - eye) / (p.x - eye));
        return (Lay(a), Lay(b));
    }

    private static Vector2d OnRim(Vector2d towards)
    {
        var d = towards - Yard.Well;
        return Yard.Well + (d.Length > 1e-6 ? d.Normalized : -Vector2d.AxisX) * Rim;
    }

    /// <summary>The front door, once it has been cut open; the arch behind the hunter stays shut.</summary>
    public string? Through(DuelSimulation sim) =>
        !DoorBroken || sim.Ghosts.Any(g => g.Alive) || sim.Hunter.x < Yard.Width - DuelSimulation.HunterRadius - 0.05 ||
        Math.Abs(sim.Hunter.y - Yard.FrontY) > Yard.DoorWidth / 2 - 0.2 ? null : "front";

    public static QuietView Quiet(string? cameBy) => new() { Focus = p => Yard.Focus(p, cameBy), Blocked = Yard.Sight.Blocked };
}

/// <summary>Teaches the three moves a new player needs, on the first ghost: the glare, the blade into what it opens, the step aside.</summary>
public sealed class YardTeacher : DuelTeacher
{
    /// <summary>A move that will not come is not insisted on: after so long the next one follows.</summary>
    public const double GivesUp = 25;

    private readonly ForecourtYard yard;

    public YardTeacher(ForecourtYard yard) => (this.yard, Current) = (yard, Lesson.Glare);

    internal void Stop() => Current = Lesson.None;

    public override (string Key, string Text)? Shown(DuelSimulation s)
    {
        if (s.Ghosts is not [var g] || g.Asleep) return null;
        // the last lesson of the yard is taught by the locked door
        if (!g.Alive)
            return yard.DoorBroken ? ("{move}", "Die Tür ist offen: geh hindurch")
                : yard.Notches > 0 ? ("{blade} halten, Maus ziehen", "Ein Hieb kerbt nur: halt die Taste und zieh quer über die Tür")
                : ("{blade} halten, Maus ziehen", "Die Tür ist verschlossen: schneid sie auf");
        return Current switch
        {
            Lesson.Glare => ("{glare}", Waiting ? GlareNow : "Von vorn ist er gepanzert. Maus auf ihn: blende ihn, wenn der Ring sich schließt"),
            Lesson.Strike => g.ThrownTo != null ? ("{blade}", "Er ist offen: schlag in den goldenen Bogen") : ("{glare}", "Blende ihn noch einmal, dann schlag zu"),
            Lesson.Dodge => ("{dodge} und Richtung", Waiting ? "Jetzt zur Seite!" : "Diesem Schlag weichst du aus: heraus aus der Fläche"),
            _ => null
        };
    }

    internal override double Patience => Current is Lesson.Glare or Lesson.Strike ? 2.4 : 1;
    internal override double MoreRest => Over ? 0 : 0.9;
    // whoever is still learning does not end the fight by accident
    internal override double LeastHp(DuelGhost g) => Over ? double.MinValue : g.MaxHp * 0.5;

    internal override (GhostAttack? Attack, bool Decided) Choose(DuelGhost g, double distance) => Current switch
    {
        Lesson.Glare or Lesson.Strike => (distance < 2.2 ? GhostAttack.Sweep : null, true),
        Lesson.Dodge => (distance < 2.8 ? GhostAttack.Slam : null, true),
        _ => (null, false)
    };

    internal override void Step(DuelSimulation s)
    {
        if (Over || s.Ghosts is not [{ Asleep: false } g]) return;
        Age += DuelSimulation.Dt;
        bool done = Current switch
        {
            Lesson.Glare => s.Events.Any(e => e.Kind == DuelEventKind.Opened),
            Lesson.Strike => g.ThrownTo != null && s.Events.Any(e => e.Kind == DuelEventKind.Wound),
            _ => s.Events.Any(e => e.Kind == DuelEventKind.Evaded)
        };
        if (!done && Age < GivesUp) return;
        if (done) s.Learnt(Current);
        Current = Current switch { Lesson.Glare => Lesson.Strike, Lesson.Strike => Lesson.Dodge, _ => Lesson.None };
        Age = 0;
    }
}
