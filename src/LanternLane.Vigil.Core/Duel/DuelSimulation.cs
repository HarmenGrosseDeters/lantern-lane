using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The fight in one room, 60 steps a second, the same result for the same input. Three rules carry it: the blade cuts stone and
/// plate exactly along the drawn stroke; the border of a pillar's shadow is a wall for the armoured warden and home for the lurker;
/// a closed salt line holds a ghost, the harder the smaller it is.
/// </summary>
public sealed partial class DuelSimulation
{
    public const double Dt = 1.0 / 60.0;
    public const double HunterRadius = 0.34;
    /// <summary>The lantern is held this far in front of the hunter.</summary>
    public const double LanternReach = 0.45;
    public const double CutReach = 2.5, StrikeReach = 1.80, StrikeArc = 120;
    public const double CutWindup = 0.14, CutActive = 0.07, CutRecovery = 0.42, LongestDraw = 2.0;
    /// <summary>A cut that takes plate off makes the ghost reel this long, time for three quick blows, but not again for a while.</summary>
    public const double StaggerTime = 1.5, StaggerRest = 10;
    public const double StrikeWindup = 0.10, StrikeActive = 0.10, StrikeRecovery = 0.17;
    public const double DodgeTime = 0.24, DodgeSafe = 0.20, DodgeRest = 0.30;
    /// <summary>The lifted lantern glares for the first time, then its flame sinks and the hunter stands in the dark until the second.</summary>
    public const double GlareTime = 0.14, GlareTotal = 0.62;
    /// <summary>So long before a blow lands the eyes behind it can be blinded.</summary>
    public const double GlareMoment = 0.10;
    /// <summary>A button that is still down this long after the press draws a stroke instead of striking.</summary>
    public const double HoldForCut = 0.18;
    /// <summary>A mouse that has moved this far with the button down has drawn a stroke, however fast it was.</summary>
    public const double Drawn = 0.30;
    /// <summary>So long a blinded ghost stands with its open side to the hunter.</summary>
    public const double OpenTime = 1.15;
    public const double FullHp = 100;

    public VigilLevelGeometry Level { get; }
    public LightField Light { get; private set; } = null!;
    public List<DuelGhost> Ghosts { get; } = new();
    public List<CutPiece> Pieces { get; } = new();
    public HabitMemory Memory { get; } = new();
    /// <summary>The teaching first fight, or null.</summary>
    public DuelTeacher? Lessons { get; }
    public IReadOnlyList<DuelEvent> Events => events;

    public Vector2d Hunter { get; set; }
    public Vector2d HunterVelocity { get; private set; }
    public Vector2d Aim { get; private set; } = new(0, 1);
    public HunterState State { get; private set; } = HunterState.Free;
    public double StateTime { get; private set; }
    public double Hp { get; private set; } = FullHp;
    public double Safe { get; private set; }
    public int SwingSide { get; private set; } = 1;
    public bool ShutterClosed { get; private set; }
    /// <summary>The stroke being drawn, relative to the hunter.</summary>
    public Vector2d CutFrom { get; private set; }
    public Vector2d CutTo { get; private set; }

    public double Time { get; private set; }
    public double Pause { get; private set; }
    public bool Won { get; private set; }
    public bool Lost => State == HunterState.Down;
    public int Attacks { get; private set; }
    public int HitsTaken { get; private set; }

    private readonly DuelHooks? hooks;
    private readonly List<DuelEvent> events = new();
    private readonly HashSet<int> hitThisSwing = new();
    private Vector2d dodgeDir;
    private double dodgeRest;
    private double stepLength;
    private bool cutWasHeld, cutWanted, bladeWasHeld, raised;
    private double bladeAge;
    private Vector2d bladeFrom, bladeTo, bladeAim;
    private double bladeMoved;
    private bool shed;
    private double cutWantedAge;
    private int nextPiece = 1;
    private uint dice;

    /// <summary>
    /// Without <paramref name="ghosts"/> the verger waits in the room and the lurker comes later. With them only these are there, and the
    /// fight is won when they are gone: this is how a new ghost is tried out alone.
    /// </summary>
    public DuelSimulation(DuelRoom? room = null, uint seed = 1, IEnumerable<DuelGhost>? ghosts = null, DuelTeacher? lessons = null, DuelHooks? hooks = null)
    {
        this.hooks = hooks;
        Lessons = lessons;
        var r = room ?? DuelRoom.Choir();
        dice = seed * 2654435761u + 12345u;
        Level = hooks?.Level ?? new VigilLevelGeometry(r.Outer, r.Pillars, 0.40);
        pillarsAtFirst = Standing;
        Hunter = r.Hunter;
        if (ghosts != null)
        {
            Ghosts.AddRange(ghosts);
            lurkerCame = true;
        }
        else Ghosts.Add(DuelGhost.Warden(r.Warden, r.Hunter));
        Door = r.Door;
        Loft = r.Loft;
        Ledge = r.Ledge;
        darkWays = r.DarkWays;
        Light = ComputeLight(true);
    }

    /// <summary>The raised floor of this room, if it has one.</summary>
    public Loft? Loft { get; }

    /// <summary>The wall between the choir and the loft stands between them: no blow goes through it.</summary>
    private bool Apart(Vector2d a, Vector2d b)
    {
        if (Loft == null) return false;
        // without stairs nothing joins the two floors
        if (Ledge != null && Loft.Floor.Contains(a) != Loft.Floor.Contains(b)) return true;
        var way = new Segment2d(a, b);
        return Level.OuterBoundary.SegmentItr().Any(e => way.Intersects(e));
    }

    private LightField ComputeLight(bool open) => hooks?.ComputeLight?.Invoke(Eye, open) ?? LightField.Compute(Level, Eye, open, Loft?.Dark(Hunter, Eye));

    public const double DoorReach = 1.0;
    /// <summary>In a room with a door the way on is through it, not the end of the fight.</summary>
    public Vector2d? Door { get; }
    public bool DoorOpen { get; private set; }

    /// <summary>What had to be done is done: the door opens, and optionally remaining ghosts leave.</summary>
    public void OpenDoor(bool banishRemaining = true)
    {
        if (DoorOpen || Door == null) return;
        DoorOpen = true;
        if (banishRemaining) foreach (var g in Ghosts.Where(g => g.Alive)) Leave(g);
        Tell(DuelEventKind.DoorOpened, Door.Value);
    }

    /// <summary>Applies environmental hazard damage and stun (such as a falling chandelier) through the standard duel pipeline.</summary>
    public void ImpactGhost(DuelGhost g, double damage, double stunSeconds = 0)
    {
        if (!g.Alive) return;
        Wound(g, damage);
        if (g.Alive && stunSeconds > 0) Stun(g, stunSeconds);
    }

    private void Leave(DuelGhost g)
    {
        g.Mood = GhostMood.Gone;
        g.Attack = null;
        g.Seal = null;
        Tell(DuelEventKind.GhostGone, g.Position);
    }

    public Vector2d Eye
    {
        get
        {
            double reach = Math.Min(LanternReach, Math.Max(0, Level.RaycastWalls(Hunter, Aim, LanternReach + 0.1) - 0.08));
            return Hunter + Aim * reach;
        }
    }

    private double Roll()
    {
        dice = dice * 1664525u + 1013904223u;
        return (dice >> 8) / 16777216.0;
    }

    private void Tell(DuelEventKind kind, Vector2d at, double amount = 0) => events.Add(new DuelEvent(kind, at, amount));

    public void Step(in DuelInput given)
    {
        var input = given;
        if (!double.IsFinite(input.Move.x + input.Move.y)) input = input with { Move = Vector2d.Zero };
        if (!double.IsFinite(input.Aim.x + input.Aim.y)) input = input with { Aim = Hunter + Aim };
        events.Clear();
        if (Lessons != null && Lessons.Waits(this, input))
        {
            // the first time, the fight stands still at the right moment until the hunter gives the answer
            Remember(input);
            bladeWasHeld = input.BladeHeld;
            return;
        }
        if (Pause > 0)
        {
            // a short stop when something lands; presses are kept for the next step
            Pause -= Dt;
            Remember(input);
            if (input.CutHeld && !cutWasHeld) (cutWanted, cutWantedAge) = (true, 0);
            cutWasHeld = input.CutHeld;
            PressBlade(input);
            return;
        }
        Time += Dt;
        StepHunter(input);
        StepLantern(input);
        StepSalt(input);
        StepPieces();
        StepGhosts();
        PickUp();
        StepStones();
        StepSoundRings();
        StepRaised();
        if (Door is { } door)
        {
            if (DoorOpen && !Won && (Hunter - door).Length < DoorReach) { Won = true; Tell(DuelEventKind.Won, Hunter); }
        }
        else if (!Won && !Lost && Ghosts.All(g => !g.Alive) && lurkerCame)
        {
            Won = true;
            Tell(DuelEventKind.Won, Hunter);
        }
        Lessons?.Watch(this);
    }

    // ---------------------------------------------------------------- hunter

    private enum Wish { None, Strike, Dodge, Glare }
    private Wish wish;
    private double wishAge;

    private void Remember(in DuelInput input)
    {
        var w = input.Dodge ? Wish.Dodge : input.Glare ? Wish.Glare : input.Strike ? Wish.Strike : Wish.None;
        if (w == Wish.None) return;
        wish = w;
        wishAge = 0;
    }

    /// <summary>The one button for strike and cut: pressing it is a strike that waits with a raised blade while the button is down.</summary>
    private void PressBlade(in DuelInput input)
    {
        bladeAge += Dt;
        if (input.BladeHeld && !bladeWasHeld)
        {
            bladeAge = bladeMoved = 0;
            bladeFrom = bladeTo = Reach(input.Aim - Hunter);
            bladeAim = input.Aim;
            if (!input.Dodge && !input.Glare) (wish, wishAge) = (Wish.Strike, 0);
        }
        // whoever keeps it down while still busy wants the stroke as soon as they are free
        else if (input.BladeHeld && wish == Wish.Strike) wishAge = 0;
        if (input.BladeHeld)
        {
            // walking moves the aim against the hunter, the camera moves it over the ground: only the mouse does both
            bladeTo = Reach(input.Aim - Hunter);
            bladeMoved = Math.Max(bladeMoved, Math.Min((input.Aim - bladeAim).Length, (bladeTo - bladeFrom).Length));
        }
        bladeWasHeld = input.BladeHeld;
    }

    private void Enter(HunterState s)
    {
        State = s;
        StateTime = 0;
    }

    private void StepHunter(in DuelInput input)
    {
        StateTime += Dt;
        Safe = Math.Max(0, Safe - Dt);
        dodgeRest = Math.Max(0, dodgeRest - Dt);
        wishAge += Dt;
        // a drawn cut takes long: what is pressed during it waits until it can be broken off
        if (wishAge > (State == HunterState.Cut ? 0.30 : 0.14)) wish = Wish.None;
        PressBlade(input);
        Remember(input);
        if (State == HunterState.Down) return;
        if (State == HunterState.Drop) { StepDrop(); return; }

        var to = input.Aim - Hunter;
        bool committed = State is HunterState.Strike or HunterState.Cut or HunterState.Dodge;
        if (to.Length > 0.05 && !committed) Aim = to.Normalized;

        var move = input.Move.Length > 1 ? input.Move.Normalized : input.Move;
        double speed = 0;
        bool released = cutWasHeld && !input.CutHeld;
        bool pressed = !cutWasHeld && input.CutHeld;
        cutWasHeld = input.CutHeld;
        // a stroke begun while the hunter is still busy starts as soon as they are free
        cutWantedAge += Dt;
        if (pressed) (cutWanted, cutWantedAge) = (true, 0);
        if (!input.CutHeld && cutWantedAge > 0.14) cutWanted = false;

        switch (State)
        {
            case HunterState.Free:
                speed = saltDrawing ? 4.7 : ClosedFor > BlinkTime ? SneakSpeed : 4.3;
                Begin(move, cutWanted, input.Aim);
                break;
            case HunterState.DrawCut:
                speed = 1.7;
                CutTo = Reach(input.Aim - Hunter);
                if (wish is Wish.Dodge or Wish.Glare) Begin(move, false, input.Aim);
                else if (raised && !input.BladeHeld && StateTime < 0.16 && bladeMoved < Drawn)
                {
                    // a slow click, not a stroke
                    raised = false;
                    Enter(HunterState.Strike);
                    StateTime = StrikeWindup;
                    Tell(DuelEventKind.Swing, Hunter);
                }
                else if (raised ? !input.BladeHeld : released || !input.CutHeld) LooseCut();
                // the blade does not wait for ever, except for whoever is just learning it
                else if (StateTime > LongestDraw && Lessons?.Current != Lesson.Cut) LooseCut(byItself: true);
                break;
            case HunterState.Dodge:
                HunterVelocity = dodgeDir * (9.6 * (1 - 0.35 * StateTime / DodgeTime));
                if (StateTime >= DodgeTime) { Enter(HunterState.Free); dodgeRest = DodgeRest; }
                break;
            case HunterState.Glare:
                speed = 0.8;
                if (StateTime >= GlareTotal) Enter(HunterState.Free);
                break;
            case HunterState.Strike:
                speed = StateTime < StrikeWindup + StrikeActive ? 1.4 : 2.2;
                if (raised && StateTime >= StrikeWindup)
                {
                    if (!input.BladeHeld)
                    {
                        raised = false;
                        if (bladeMoved >= Drawn) { FlickCut(); break; }
                        StateTime = StrikeWindup;
                        Tell(DuelEventKind.Swing, Hunter);
                        Hear(Hunter, 7);
                    }
                    else if (bladeAge >= HoldForCut || bladeMoved >= Drawn)
                    {
                        CutFrom = bladeFrom;
                        CutTo = Reach(input.Aim - Hunter);
                        Enter(HunterState.DrawCut);
                        break;
                    }
                    else
                    {
                        StateTime = StrikeWindup - 1e-6;
                        if (wish is Wish.Dodge or Wish.Glare) Begin(move, false, input.Aim);
                        break;
                    }
                }
                StepStrike(move, input.Aim);
                break;
            case HunterState.Cut:
                speed = 0.6;
                double before = StateTime - Dt;
                if (before < CutWindup && StateTime >= CutWindup) LandCut();
                if (StateTime >= CutWindup + CutActive + CutRecovery) Enter(HunterState.Free);
                else if (StateTime >= CutWindup + CutActive + 0.12 && wish is Wish.Dodge or Wish.Glare) Begin(move, false, input.Aim);
                break;
            case HunterState.Hurt:
                HunterVelocity *= 0.86;
                if (StateTime >= 0.30) Enter(HunterState.Free);
                break;
        }
        bool uneven = slabsUp.Count > 0 && RaisedUnder(Hunter) != null;
        if (uneven) speed *= RaisedPace;
        if (State is not (HunterState.Dodge or HunterState.Hurt))
            HunterVelocity += (move * speed - HunterVelocity) * 0.42;
        var was = Hunter;
        if (State != HunterState.Dodge) KeepOffGhosts();
        Hunter = Level.ResolveCircleCollision(Hunter + HunterVelocity * Dt, HunterRadius);
        if (StepsOff(State == HunterState.Dodge ? dodgeDir : move)) return;
        stepLength += (Hunter - was).Length;
        if (stepLength > 0.9 && State != HunterState.Dodge)
        {
            stepLength = 0;
            Tell(DuelEventKind.Step, Hunter);
            if (uneven || HunterVelocity.Length > 2.6 && !ShutterClosed) Hear(Hunter, 5.5);
        }
    }

    /// <summary>Nobody stands inside a ghost: whoever comes too near is pushed out, and only a dodge goes through.</summary>
    private void KeepOffGhosts()
    {
        foreach (var g in Ghosts)
        {
            if (!g.Alive || g.Asleep || g.Mood == GhostMood.Attack && g.Attack!.Shape is AttackShape.Leap or AttackShape.Dive) continue;
            var d = Hunter - g.Position;
            double near = HunterRadius + 0.7 * g.Radius - d.Length;
            if (near <= 0) continue;
            var away = d.Length > 1e-6 ? d.Normalized : -Aim;
            double into = HunterVelocity.Dot(away);
            if (into < 0) HunterVelocity -= away * into;
            Hunter += away * Math.Min(near, 7 * Dt);
        }
    }

    private static Vector2d Reach(Vector2d v)
    {
        double l = v.Length;
        return l < 1e-6 ? new Vector2d(0.35, 0) : v * (Math.Clamp(l, 0.35, CutReach) / l);
    }

    private void Begin(Vector2d move, bool cutPressed, Vector2d aim)
    {
        var w = wish;
        if (w == Wish.Dodge && dodgeRest <= 0)
        {
            wish = Wish.None;
            dodgeDir = move.Length > 0.2 ? move.Normalized : -Aim;
            Safe = Math.Max(Safe, DodgeSafe);
            Enter(HunterState.Dodge);
            Tell(DuelEventKind.Dodge, Hunter);
            foreach (var g in Ghosts) g.Escaped = !g.Asleep && g.Busy && WouldTouch(g);
        }
        else if (w == Wish.Glare)
        {
            wish = Wish.None;
            if (ShutterClosed) { Tell(DuelEventKind.GlareShut, Hunter); return; }
            astray = false;
            Enter(HunterState.Glare);
            Tell(DuelEventKind.Glare, Hunter);
        }
        else if (w == Wish.Strike)
        {
            wish = Wish.None;
            if (!bladeWasHeld && bladeMoved >= Drawn && bladeAge < 0.6) { FlickCut(); return; }
            SwingSide = -SwingSide;
            hitThisSwing.Clear();
            Enter(HunterState.Strike);
            raised = bladeWasHeld;
            if (raised) return;
            Tell(DuelEventKind.Swing, Hunter);
            Hear(Hunter, 7);
        }
        else if (cutPressed)
        {
            cutWanted = false;
            raised = false;
            CutFrom = CutTo = Reach(aim - Hunter);
            Enter(HunterState.DrawCut);
        }
    }

    /// <summary>A chop without a drawn stroke has less force.</summary>
    public const double ChopFactor = 0.6;

    private bool chop;

    /// <summary>A stroke drawn so fast that the blade was not even raised yet.</summary>
    private void FlickCut()
    {
        (CutFrom, CutTo, bladeMoved) = (bladeFrom, bladeTo, 0);
        LooseCut();
    }

    private void LooseCut(bool byItself = false)
    {
        chop = (CutTo - CutFrom).Length < Drawn;
        if (chop)
        {
            // no stroke drawn: a straight chop away from the hunter
            CutFrom = Aim * 0.35;
            CutTo = Aim * CutReach;
        }
        else (CutFrom, CutTo) = Pulled(CutFrom, CutTo);
        shed = false;
        Enter(HunterState.Cut);
        Tell(DuelEventKind.CutSwing, Hunter, byItself ? 1 : 0);
        Hear(Hunter, 8);
    }

    /// <summary>A stroke that ends or passes this close to the middle of a ghost is meant for it.</summary>
    public const double MeantFor = 1.35;

    /// <summary>
    /// Where the blade will really go for a stroke drawn from and to these points, seen from the hunter. A stroke that takes a good piece
    /// of plate or stone off stays as it was drawn. One that passes close to a ghost keeps its direction and is drawn across it from edge to edge,
    /// on the hunter's side of the middle, so that the hole faces them.
    /// </summary>
    public (Vector2d From, Vector2d To) Pulled(Vector2d from, Vector2d to)
    {
        Vector2d a = Hunter + from, b = Hunter + to;
        var way = b - a;
        if (way.Length < Drawn || CrossesShaft(a, b)) return (from, to);
        var line = new Segment2d(a, b);
        const int n = 24;
        if (Level.Obstacles.Any(o => o.Active && Enumerable.Range(0, n).Count(i => o.Polygon.Contains(a + way * ((i + 0.5) / n))) * way.Length / n > 0.4)) return (from, to);
        var g = Ghosts.Where(o => o.Alive && !o.Asleep && (o.Position - Hunter).Length < CutReach + 0.4 && line.DistanceSquared(o.Position) < MeantFor * MeantFor).MinBy(o => line.DistanceSquared(o.Position));
        if (g == null || g.Armour != null && Blade.Cut(g.Armour, g.ToLocal(a), g.ToLocal(b), 0.16).Falls.Sum(f => f.Area) > 0.25) return (from, to);
        Vector2d d = way.Normalized, side = d.Perp, toHunter = (Hunter - g.Position).Normalized;
        if (side.Dot(toHunter) < 0) side = -side;
        double off = Math.Clamp((a - g.Position).Dot(side), side.Dot(toHunter) > 0.5 ? 0.05 : -0.30, 0.34);
        var middle = g.Position + side * off - Hunter;
        return (middle - d * 1.05, middle + d * 1.05);
    }

    /// <summary>What the blade has swept so far in this strike, or null outside the active time.</summary>
    public WeaponSmearPolygon? Swept
    {
        get
        {
            if (State != HunterState.Strike || StateTime < StrikeWindup || StateTime > StrikeWindup + StrikeActive + 1e-9) return null;
            double t = Math.Clamp((StateTime - StrikeWindup) / StrikeActive, 0.15, 1);
            double mid = Math.Atan2(Aim.y, Aim.x), half = StrikeArc * Math.PI / 360 * SwingSide;
            return HitboxGeometry.BuildArcSmear(Hunter, mid - half, mid - half + 2 * half * t, 0.30, StrikeReach, 1 - t * 0.4);
        }
    }

    private void StepStrike(Vector2d move, Vector2d aim)
    {
        var swept = Swept;
        if (swept != null)
            foreach (var g in Ghosts)
            {
                if (!g.Alive || g.Asleep || hitThisSwing.Contains(g.Id) || Apart(Hunter, g.Position) || !HitboxGeometry.CircleIntersectsPolygon(g.Position, g.Radius, swept.Polygon)) continue;
                hitThisSwing.Add(g.Id);
                if (!IsSolid(g))
                {
                    Tell(DuelEventKind.Nothing, g.Position);
                    if (Flutters(g)) g.Velocity += (g.Position - Hunter).Normalized * 5;
                }
                else if (g.Bare(Hunter) >= 0.5)
                {
                    Hew(g, 7);
                    g.Velocity += (g.Position - Hunter).Normalized * 1.5;
                }
                else
                {
                    Tell(DuelEventKind.Clang, g.Position + (Hunter - g.Position).Normalized * g.Radius);
                    HunterVelocity = (Hunter - g.Position).Normalized * 3.5;
                    StateTime = StrikeWindup + StrikeActive; // the blade bounces off
                    Pause = 0.05;
                    return;
                }
            }
        if (StateTime >= StrikeWindup + StrikeActive + StrikeRecovery) Enter(HunterState.Free);
        else if (StateTime >= StrikeWindup + StrikeActive && wish is Wish.Dodge or Wish.Glare) Begin(move, false, aim);
    }

    /// <summary>A ghost can only be touched where light falls on it, or inside a salt ring, and not while it has faded. The blind bell-ringer and the drowned one ignore light and shadow.</summary>
    public bool IsSolid(DuelGhost g) => g.Kind is GhostKind.BellRinger or GhostKind.Drowned || g.Seal != null || !g.Faded && !Flutters(g) && Light.IsLit(g.Position);

    private void LandCut()
    {
        Vector2d a = Hunter + CutFrom, b = Hunter + CutTo;
        CutPoles(a, b);
        foreach (var g in Ghosts)
        {
            if (!g.Alive || g.Asleep || Apart(Hunter, g.Position)) continue;
            if (!IsSolid(g))
            {
                if (new Segment2d(a, b).DistanceSquared(g.Position) < g.Radius * g.Radius) Tell(DuelEventKind.Nothing, g.Position);
                continue;
            }
            Vector2d la = g.ToLocal(a), lb = g.ToLocal(b);
            // how much of the stroke runs through the bare ghost?
            const int n = 48;
            int bare = 0;
            for (int i = 0; i < n; i++)
            {
                var p = la + (lb - la) * ((i + 0.5) / n);
                if (p.Length < g.Radius && (g.Armour == null || !g.Armour.Contains(p))) bare++;
            }
            double length = (lb - la).Length * bare / n;
            if (g.Armour != null)
            {
                var plate = g.Armour;
                var cut = Blade.Cut(plate, la, lb, 0.16);
                if (cut.Touched)
                {
                    g.Armour = cut.Stays;
                    g.ArmourVersion++;
                    Pause = 0.07;
                    Tell(DuelEventKind.ArmourCut, g.Position);
                    shed |= cut.Falls.Sum(f => f.Area) > 0.15;
                    foreach (var f in cut.Falls)
                    {
                        var ring = new Polygon2d(f.Outer.Vertices.Select(g.ToWorld));
                        var c = VigilLevelGeometry.ComputeCentroid(ring);
                        Drop(ring, true, (c - g.Position).Normalized * 3.2, 0.5);
                        if (g.BestPiece == null || Math.Abs(ring.SignedArea) > Math.Abs(g.BestPiece.Ring.SignedArea)) g.BestPiece = Pieces[^1];
                        Tell(DuelEventKind.ArmourFell, c, f.Area);
                    }
                }
            }
            if (g.Kind == GhostKind.Warden && shed && g.Seal == null && g.Mood != GhostMood.Attack && Time >= g.SteadyUntil)
            {
                g.SteadyUntil = Time + StaggerTime + (Lessons?.Current == Lesson.Cut ? 0 : StaggerRest);
                Open(g, StaggerTime, DuelEventKind.Staggered);
            }
            if (length > 0.12)
            {
                double baseDmg = (chop ? 17 * ChopFactor : 17) * Math.Min(1, length / (1.6 * g.Radius));
                if (g.Kind == GhostKind.BellRinger) OnBellRingerCut(g, baseDmg, chop);
                else { Hew(g, baseDmg); Pause = 0.09; }
            }
        }
        bool geoChanged = false;
        for (int i = 0; i < Level.Obstacles.Count; i++)
        {
            var o = Level.Obstacles[i];
            if (!o.Active || o.Kind != ObstacleKind.BrittlePillar) continue;
            var cut = Blade.Cut(o.Polygon, a, b, 0.30);
            if (!cut.Touched) continue;
            Pause = 0.08;
            if (cut.Stays == null && LastToStand()) { Tell(DuelEventKind.StoneShattered, o.Center, 0.5); continue; }
            Tell(DuelEventKind.StoneCut, o.Center);
            var middle = cut.Stays != null ? VigilLevelGeometry.ComputeCentroid(cut.Stays.Outer) : Hunter;
            if (cut.Stays != null)
                Level.Obstacles[i] = VigilLevelGeometry.CreateObstacle(o.Id, o.Name, o.Kind, cut.Stays.Outer.Vertices.ToArray(), o.ExtrudeHeight, o.Integrity);
            else o.Active = false;
            Level.RebuildAll();
            geoChanged = true;
            if (cut.Stays == null) LeaveBlocks(o.Center, Aim, 2);
            foreach (var f in cut.Falls)
            {
                var c = VigilLevelGeometry.ComputeCentroid(f.Outer);
                var off = (c - middle).Normalized;
                Drop(f.Outer, false, off * (3.0 + 3.4 / (0.6 + f.Area)), 0);
                Tell(DuelEventKind.StoneFell, c, f.Area);
                Hear(c, 9, bellRingerOnly: true);
            }
        }
        if (geoChanged) hooks?.OnGeometryChanged?.Invoke();
    }

    private void Drop(Polygon2d ring, bool iron, Vector2d velocity, double bottom) =>
        Pieces.Add(new CutPiece { Id = nextPiece++, Ring = ring, Iron = iron, Velocity = velocity, Bottom = bottom });

    private void StepPieces()
    {
        foreach (var p in Pieces)
        {
            p.Age += Dt;
            if (p.Age > 0.55) continue;
            p.Shift += p.Velocity * Dt;
            p.Velocity *= 0.955;
            if (p.Iron) continue;
            var now = p.Now;
            foreach (var g in Ghosts)
                if (g.Alive && !g.Asleep && !p.Hit.Contains(g.Id) && HitboxGeometry.CircleIntersectsPolygon(g.Position, g.Radius, now))
                {
                    // falling stone does not ask for light or armour
                    p.Hit.Add(g.Id);
                    double weight = Math.Min(1, Math.Abs(p.Ring.SignedArea) / 0.8);
                    Tell(DuelEventKind.ChunkHit, g.Position, weight);
                    Wound(g, 14 + 22 * weight);
                    if (g.Alive) Stun(g, 0.8 + 1.0 * weight);
                    Pause = 0.09;
                }
        }
    }

    /// <summary>A ghost that is held or stunned cannot give way to the blade.</summary>
    public const double HeldFactor = 2.0;

    private void Hew(DuelGhost g, double damage) => Wound(g, (g.Seal != null || g.Mood == GhostMood.Stunned && g.ThrownTo == null && !g.Dazzled ? damage * HeldFactor : damage) * BellRingerHitFactor(g));

    private void Wound(DuelGhost g, double damage)
    {
        g.Hp = Math.Max(g.Hp - damage, Lessons?.LeastHp(g) ?? double.MinValue);
        g.Flash = 0.14;
        g.Cooldown = Math.Min(g.Cooldown, 0.2); // whoever is hit hits back
        Tell(DuelEventKind.Wound, g.Position, damage);
        if (g.Hp > 0) return;
        Pause = 0.12;
        if (g.FleesTo != null) { Flee(g); return; }
        Leave(g);
    }

    private static void Stun(DuelGhost g, double seconds)
    {
        // what ended the fight, a falling stone or the edge of a shadow, must not hold him back as well
        if (g.Mood == GhostMood.Flee) return;
        g.Mood = GhostMood.Stunned;
        g.Timer = -seconds;
        g.Attack = null;
        g.Smashing = false;
        g.Bit = null;
        g.Dazzled = g.Blinded = false;
        g.ThrownTo = null;
    }

    /// <summary>
    /// A glare hits its eyes, or a cut takes plate off, and the ghost reels round, so that its most open side faces the hunter for a moment. Blows do not
    /// count double then: it staggers, but nothing holds it.
    /// </summary>
    private void Open(DuelGhost g, double time = OpenTime, DuelEventKind how = DuelEventKind.Opened)
    {
        Stun(g, time * (Lessons?.Patience ?? 1));
        double toHunter = Angle(Hunter - g.Position), best = -1;
        for (int i = 0; i < 24; i++)
        {
            double heading = toHunter + Math.PI * 2 * i / 24;
            double bare = g.Bare(Hunter, heading - g.Heading) - 0.02 * Math.Abs(Math.IEEERemainder(heading - g.Heading, Math.PI * 2));
            if (bare <= best) continue;
            best = bare;
            g.ThrownTo = heading;
        }
        Tell(how, g.Position);
    }

    /// <summary>Called when the lessons are over: the real fight starts with both unhurt and the plate whole.</summary>
    internal void Refresh()
    {
        Hp = FullHp;
        foreach (var g in Ghosts.Where(g => g.Alive && g.Kind == GhostKind.Warden))
        {
            g.Hp = g.MaxHp;
            g.Armour = DuelGhost.WardenPlate();
            g.ArmourVersion++;
        }
    }

    internal void Learnt(Lesson lesson) => Tell(DuelEventKind.Learned, Hunter, (int)lesson);

    /// <summary>Share of the damage the hunter takes in this room. The early rooms of the villa hurt less, so that it gets harder in small steps.</summary>
    public double Harm { get; init; } = 1;

    /// <summary>Something in the hunter's hands may take a blow for them. Null in rooms without such things.</summary>
    public Func<DuelSimulation, DuelGhost, bool>? Bearer { get; init; }

    private void Hurt(DuelGhost by, double damage)
    {
        if (Bearer?.Invoke(this, by) == true)
        {
            Safe = 0.40;
            Pause = 0.10;
            HunterVelocity = (Hunter - by.Position).Normalized * 3.5;
            return;
        }
        HitsTaken++;
        damage *= (1 - ArmourShare) * Harm;
        Hp = Lessons is { Over: false } ? Math.Max(Hp - damage * DuelTeacher.Gentle, 25) : Hp - damage;
        Safe = 0.75;
        Pause = 0.10;
        HunterVelocity = (Hunter - by.Position).Normalized * 6.5;
        Tell(DuelEventKind.HunterHurt, Hunter, damage);
        if (Sunk && !astray) Tell(DuelEventKind.GlaredTooEarly, Hunter);
        if (Hp > 0) { Enter(HunterState.Hurt); return; }
        Enter(HunterState.Down);
        Tell(DuelEventKind.HunterDown, Hunter);
    }
}
