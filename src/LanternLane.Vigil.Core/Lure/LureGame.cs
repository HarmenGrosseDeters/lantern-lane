using g3;

namespace LanternLane.Vigil.Core.Lure;

/// <summary>
/// The Küster and the light (docs/vigil/lure-trial.md): one room, seen from the side, 60 steps a second, always the same for the same seed and keys.
/// He goes to the nearest light that falls on his face. Screens throw exact shadows, and the picture draws the same ones.
/// </summary>
public sealed class LureGame
{
    public const double Dt = 1 / 60.0, Width = 16.1;
    public const double WalkSpeed = 3.1, PushSpeed = 1.9, StepTime = 0.30, StepLength = 2.5, StepRest = 0.45;
    public const double StrikeTime = 0.44, StrikeHit = 0.16, StrikeReach = 1.75;
    public const double CarryHeight = 1.25, FloorHeight = 0.28, EyeHeight = 1.98, Near = 0.95;
    public const double KeeperSpeed = 1.15, WanderSpeed = 0.65, NoticeTime = 0.55, SnuffReach = 0.9, SnuffTime = 1.7;
    public const double AimReach = 2.05, AimTime = 0.9, ThrustTime = 0.16, ThrustReach = 2.6, RecoverTime = 1.35;
    public const double LookTime = 1.5, KneelTime = 4.0, CoilTime = 0.7, WhirlTime = 0.35, WhirlReach = 1.9;
    public const double BellX = 8.15, BellReach = 1.3, BellRest = 4.0, RopeDelay = 0.2, RopeX = 4.45;
    public const double DoorX = 15.55, DoorNeeds = 9, LitReach = 4.2, HurtSafe = 1.3, MatchTime = 1.1;
    public const int MaxFlames = 3, MaxHp = 36, KneelBlow = 4, OpenBlow = 3, Rounds = 3;

    private readonly Random dice;
    private readonly List<LureEvent> events = new();
    private readonly List<LureLamp> lamps = new();
    private readonly List<LureScreen> screens = new();
    private double strikeRest, stepRest, safe, stagger, match, wanderTo, wanderRest, ropePull = -1, bellRest, seenX;
    private int stepWay, kneelBlows;
    private bool struckOnce, thrustMet, carriedSeen, openBlowUsed;
    private object? target;

    public LurePlace Place { get; }
    public double Clock { get; private set; }
    public IReadOnlyList<LureEvent> Events => events;
    public IReadOnlyList<LureLamp> Lamps => lamps;
    public IReadOnlyList<LureScreen> Screens => screens;

    // the hunter
    public double Hunter { get; private set; }
    public double HunterSpeed { get; private set; }
    public int Side { get; private set; } = 1;
    public double StrikeLeft { get; private set; }
    public double StepLeft { get; private set; }
    public double Staggered => stagger;
    public double Safe => safe;
    public LureScreen? Held { get; private set; }

    // the lantern
    public bool Carried { get; private set; } = true;
    public bool Flame { get; private set; } = true;
    public bool Open { get; private set; } = true;
    public double LanternX { get; private set; }
    public Vector2d Lantern => Carried ? new Vector2d(Hunter + 0.42 * Side, CarryHeight) : new Vector2d(LanternX, FloorHeight);
    public bool Shines => Flame && Open;
    public int Flames { get; private set; } = MaxFlames;

    // the Küster
    public double Keeper { get; private set; }
    public int KeeperSide { get; private set; } = -1;
    public KeeperState State { get; private set; }
    public double StateTime { get; private set; }
    public int Hp { get; private set; } = MaxHp;
    public int Round { get; private set; } = 1;
    public double KeeperSpeedNow { get; private set; }
    /// <summary>The light on his face that he is after, or null.</summary>
    public Vector2d? Seen { get; private set; }
    public Vector2d Eye => new(Keeper + 0.12 * KeeperSide, State == KeeperState.Kneel ? 1.2 : EyeHeight);

    // the room
    public double DoorDial { get; private set; }
    public bool DoorOpen { get; private set; }
    public bool Won { get; private set; }
    public bool Lost { get; private set; }
    public bool Over => Won || Lost;
    public int TimesOut { get; private set; }
    public int BellKneels { get; private set; }

    public LureGame(uint seed, LurePlace place)
    {
        dice = new Random((int)seed);
        Place = place;
        if (place == LurePlace.DiningRoom)
        {
            Hunter = 1.2;
            Keeper = 9.6;
            lamps.Add(new LureLamp { At = new Vector2d(2.75, 1.15), Lit = true, Again = 5 });
            lamps.Add(new LureLamp { At = new Vector2d(7.6, 1.75), Lit = true });
            lamps.Add(new LureLamp { At = new Vector2d(11.7, 1.75), Lit = true });
            lamps.Add(new LureLamp { At = new Vector2d(14.55, 1.75), Door = true });
            screens.Add(new LureScreen { X = 3.55 });
            screens.Add(new LureScreen { X = 5.1, OnWheels = true });
            Open = false;
        }
        else
        {
            Hunter = 1.4;
            Keeper = 13.4;
            lamps.Add(new LureLamp { At = new Vector2d(14.9, 1.75) });
        }
        wanderTo = Keeper;
    }

    /// <summary>For tests: puts the two where they are needed.</summary>
    public void Put(double hunter, double keeper, int keeperSide = -1)
    {
        (Hunter, Keeper, KeeperSide) = (hunter, keeper, keeperSide);
        wanderTo = keeper;
    }

    // ------------------------------------------------------------------ light

    /// <summary>Whether light goes straight from one point to the other.</summary>
    public bool Clear(Vector2d a, Vector2d b)
    {
        foreach (var s in screens)
            if (new Segment2d(a, b).Intersects(new Segment2d(new Vector2d(s.X, 0), new Vector2d(s.X, LureScreen.Tall)))) return false;
        return true;
    }

    /// <summary>In the dark a ghost is smoke. Any light that is near and reaches his middle makes him solid.</summary>
    public bool KeeperLit
    {
        get
        {
            var middle = new Vector2d(Keeper, State == KeeperState.Kneel ? 0.8 : 1.2);
            bool By(Vector2d p) => Math.Abs(p.x - middle.x) < LitReach && Clear(p, middle);
            return Shines && By(Lantern) || lamps.Any(l => l.Lit && By(l.At));
        }
    }

    /// <summary>The nearest light on his face. The one he is after stays it unless another one is clearly nearer.</summary>
    private (object What, Vector2d At)? Light()
    {
        (object, Vector2d)? best = null;
        double least = double.MaxValue;
        void Try(object what, Vector2d at)
        {
            if (!Clear(Eye, at)) return;
            double d = Math.Abs(at.x - Keeper) - (ReferenceEquals(what, target) ? 1.2 : 0);
            if (d < least) (least, best) = (d, (what, at));
        }
        if (Shines) Try(this, Lantern);
        foreach (var l in lamps) if (l.Lit) Try(l, l.At);
        return best;
    }

    // ------------------------------------------------------------------ one step

    public void Step(in LureInput keys)
    {
        events.Clear();
        if (Over) return;
        Clock += Dt;
        StateTime += Dt;
        strikeRest = Math.Max(0, strikeRest - Dt);
        stepRest = Math.Max(0, stepRest - Dt);
        safe = Math.Max(0, safe - Dt);
        bellRest = Math.Max(0, bellRest - Dt);
        MoveHunter(keys);
        MoveKeeper();
        House();
    }

    private void Tell(LureEventKind kind, Vector2d at, int amount = 0) => events.Add(new LureEvent(kind, at, amount));
    private Vector2d Chest => new(Hunter, 1.2);
    private Vector2d Body => new(Keeper, 1.3);

    /// <summary>What the key would do here.</summary>
    public LureUse Use
    {
        get
        {
            if (Over || stagger > 0 || StepLeft > 0) return LureUse.Nothing;
            if (Held is not null) return LureUse.LetGo;
            if (!Carried && Math.Abs(LanternX - Hunter) < Near) return LureUse.PickUp;
            if (Place == LurePlace.Cellar && Math.Abs(RopeX - Hunter) < 0.75) return LureUse.Ring;
            foreach (var l in lamps)
            {
                if (Math.Abs(l.At.x - Hunter) > Near || !Carried || !Clear(l.At, Chest)) continue;
                if (l.Lit && !Flame) return LureUse.TakeFire;
                if (!l.Lit && Flame && !l.Smokes) return LureUse.LightLamp;
            }
            foreach (var s in screens)
                if (s.OnWheels && Math.Abs(s.X - Hunter) < Near) return LureUse.HoldScreen;
            return Carried ? LureUse.PutDown : LureUse.Nothing;
        }
    }

    private void MoveHunter(in LureInput keys)
    {
        double before = Hunter;
        if (stagger > 0)
        {
            stagger -= Dt;
            Hunter += stepWay * 2.6 * Dt * Math.Max(0, stagger / 0.5);
        }
        else if (StepLeft > 0)
        {
            StepLeft -= Dt;
            Hunter += stepWay * StepLength / StepTime * Dt;
        }
        else
        {
            double walk = Math.Clamp(keys.Walk, -1, 1);
            if (walk != 0 && StrikeLeft <= 0) Side = Math.Sign(walk);
            double speed = Held is not null ? PushSpeed : StrikeLeft > 0 ? 0.6 : WalkSpeed;
            Hunter += walk * speed * Dt;
            if (keys.Shutter && (Carried || Math.Abs(LanternX - Hunter) < Near))
            {
                Open = !Open;
                Tell(Open ? LureEventKind.ShutterOpen : LureEventKind.ShutterClosed, Lantern);
            }
            if (keys.Use) UseThing();
            if (keys.Strike && strikeRest <= 0)
            {
                Held = null;
                // the blow goes to him when he is near and can be seen
                if (KeeperLit && Math.Abs(Keeper - Hunter) is > 0.1 and < StrikeReach + 0.2) Side = Math.Sign(Keeper - Hunter);
                (StrikeLeft, strikeRest, struckOnce) = (StrikeTime, StrikeTime + 0.06, false);
                Tell(LureEventKind.Swing, Chest);
            }
            else if (keys.Step && stepRest <= 0 && StrikeLeft <= StrikeTime - StrikeHit - 0.05)
            {
                Held = null;
                stepWay = walk != 0 ? Math.Sign(walk) : -Side;
                (StepLeft, stepRest, StrikeLeft) = (StepTime, StepTime + StepRest, 0);
                Tell(LureEventKind.Step, new Vector2d(Hunter, 0.1), stepWay);
            }
        }
        Hunter = Math.Clamp(Hunter, 0.5, Place == LurePlace.DiningRoom && DoorOpen ? Width + 1 : Width - 0.6);
        HunterSpeed = (Hunter - before) / Dt;
        if (Held is not null)
        {
            Held.X = Math.Clamp(Held.X + Hunter - before, 4.6, Width - 0.7);
            if (Math.Abs(Held.X - Hunter) > Near + 0.05) LetGo();
        }

        if (StrikeLeft > 0)
        {
            StrikeLeft -= Dt;
            if (!struckOnce && StrikeLeft <= StrikeTime - StrikeHit) { struckOnce = true; Blow(); }
        }

        // the last matches are the flames that are left
        if (Place == LurePlace.Cellar && Carried && !Flame && Flames > 0 && stagger <= 0)
        {
            match += Dt;
            if (match >= MatchTime) { match = 0; Flame = true; Tell(LureEventKind.Match, Lantern); }
        }
        else match = 0;
    }

    private void LetGo()
    {
        if (Held is null) return;
        Held = null;
        Tell(LureEventKind.ScreenLeft, Chest);
    }

    private void UseThing()
    {
        switch (Use)
        {
            case LureUse.LetGo: LetGo(); break;
            case LureUse.PickUp: Carried = true; Tell(LureEventKind.PickUp, Lantern); break;
            case LureUse.PutDown: LanternX = Hunter + 0.25 * Side; Carried = false; Tell(LureEventKind.PutDown, Lantern); break;
            case LureUse.HoldScreen:
                Held = screens.First(s => s.OnWheels && Math.Abs(s.X - Hunter) < Near);
                Tell(LureEventKind.ScreenHeld, Chest);
                break;
            case LureUse.Ring:
                if (bellRest <= 0 && ropePull < 0) { ropePull = RopeDelay; bellRest = BellRest; Tell(LureEventKind.Rope, new Vector2d(RopeX, 1.5)); }
                break;
            case LureUse.LightLamp:
                var dark = lamps.First(l => !l.Lit && !l.Smokes && Math.Abs(l.At.x - Hunter) <= Near);
                dark.Lit = true;
                Tell(LureEventKind.LampLit, dark.At);
                break;
            case LureUse.TakeFire: Flame = true; Tell(LureEventKind.FireTaken, Lantern); break;
        }
    }

    private void Blow()
    {
        double d = (Keeper - Hunter) * Side;
        if (d < -0.25 || d > StrikeReach || State is KeeperState.Retreat or KeeperState.Beaten || Place == LurePlace.DiningRoom && !KeeperLit) return;
        var at = new Vector2d(Keeper - 0.25 * Side, State == KeeperState.Kneel ? 0.9 : 1.25);
        if (!KeeperLit) { Tell(LureEventKind.ThroughSmoke, at); return; }
        bool front = (Hunter - Keeper) * KeeperSide > 0;
        if (front || State is KeeperState.Coil or KeeperState.Whirl)
        {
            Tell(LureEventKind.Iron, at);
            // iron rings, and he answers
            if (State is KeeperState.Walk or KeeperState.Wander or KeeperState.Notice or KeeperState.Look or KeeperState.Snuff) Go(KeeperState.Aim);
            return;
        }
        if (Place == LurePlace.DiningRoom) { Tell(LureEventKind.Struck, at); Go(KeeperState.Coil); return; }
        if (State == KeeperState.Kneel)
        {
            Hp -= KneelBlow;
            Tell(LureEventKind.Struck, at, KneelBlow);
            if (++kneelBlows >= 3 || RoundDone) Go(KeeperState.Coil);
            return;
        }
        if (openBlowUsed) { Tell(LureEventKind.Iron, at); return; }
        openBlowUsed = true;
        Hp -= OpenBlow;
        Tell(LureEventKind.Struck, at, OpenBlow);
        Go(KeeperState.Coil);
    }

    // ------------------------------------------------------------------ the Küster

    private bool RoundDone => Hp <= MaxHp - MaxHp / Rounds * Round;

    private void Go(KeeperState s)
    {
        (State, StateTime) = (s, 0);
        switch (s)
        {
            case KeeperState.Aim: thrustMet = false; Tell(LureEventKind.Aim, Body); break;
            case KeeperState.Thrust: Tell(LureEventKind.Thrust, Body, KeeperSide); break;
            case KeeperState.Coil: Tell(LureEventKind.Coil, Body); break;
            case KeeperState.Whirl: thrustMet = false; Tell(LureEventKind.Whirl, Body); break;
            case KeeperState.Snuff: Tell(LureEventKind.SnuffStart, Body); break;
            case KeeperState.Notice: Tell(LureEventKind.Notices, Eye); break;
            case KeeperState.Kneel: kneelBlows = 0; BellKneels++; Tell(LureEventKind.Kneels, Body); break;
            case KeeperState.Wander: wanderTo = Keeper; wanderRest = 0.6; break;
        }
        if (s is KeeperState.Walk or KeeperState.Wander) openBlowUsed = false;
    }

    private void WalkTo(double x, double speed)
    {
        double d = x - Keeper;
        if (Math.Abs(d) > 0.02) KeeperSide = Math.Sign(d);
        double by = Math.Clamp(d, -speed * Dt, speed * Dt);
        Keeper = Math.Clamp(Keeper + by, 0.8, Width - 0.8);
        KeeperSpeedNow = by / Dt;
    }

    private void MoveKeeper()
    {
        KeeperSpeedNow = 0;
        var light = Light();
        bool busy = State is KeeperState.Aim or KeeperState.Thrust or KeeperState.Recover or KeeperState.Kneel or KeeperState.Coil or KeeperState.Whirl or KeeperState.Retreat or KeeperState.Beaten;
        if (!busy)
        {
            if (light is { } l)
            {
                Seen = l.At;
                seenX = l.At.x;
                carriedSeen = ReferenceEquals(l.What, this) && Carried;
                bool other = !ReferenceEquals(target, l.What);
                target = l.What;
                if (State == KeeperState.Wander) Go(KeeperState.Notice);
                else if (State == KeeperState.Look || State == KeeperState.Snuff && other) Go(KeeperState.Walk);
            }
            else if (Seen is not null)
            {
                Seen = null;
                target = null;
                Tell(LureEventKind.Loses, Eye);
                if (State is KeeperState.Snuff) Go(KeeperState.Look);
            }
        }
        else if (light is null) { Seen = null; target = null; }

        switch (State)
        {
            case KeeperState.Wander: Wander(); break;
            case KeeperState.Notice:
                KeeperSide = seenX > Keeper ? 1 : -1;
                if (StateTime >= NoticeTime) Go(KeeperState.Walk);
                break;
            case KeeperState.Walk:
                double far = Math.Abs(seenX - Keeper);
                if (Seen is null && far < 0.5) Go(KeeperState.Look);
                else if (Seen is not null && carriedSeen && far < AimReach) { KeeperSide = seenX > Keeper ? 1 : -1; Go(KeeperState.Aim); }
                else if (Seen is not null && !carriedSeen && far < SnuffReach) { KeeperSide = seenX > Keeper ? 1 : -1; Go(KeeperState.Snuff); }
                else WalkTo(seenX, KeeperSpeed);
                break;
            case KeeperState.Snuff:
                if (carriedSeen) { Go(KeeperState.Walk); break; }
                if (StateTime >= SnuffTime) PutOut();
                break;
            case KeeperState.Aim:
                if (StateTime >= AimTime) Go(KeeperState.Thrust);
                break;
            case KeeperState.Thrust:
                double d = (Hunter - Keeper) * KeeperSide;
                if (!thrustMet && StepLeft <= 0 && d > 0 && d < ThrustReach * Math.Min(1, StateTime / ThrustTime * 1.4)) Meet();
                if (StateTime >= ThrustTime) Go(KeeperState.Recover);
                break;
            case KeeperState.Recover:
                if (StateTime >= RecoverTime) Go(Seen is null && light is null ? KeeperState.Look : KeeperState.Walk);
                break;
            case KeeperState.Look:
                if (StateTime >= LookTime) Go(KeeperState.Wander);
                break;
            case KeeperState.Kneel:
                if (StateTime >= KneelTime) Go(KeeperState.Coil);
                break;
            case KeeperState.Coil:
                if (StateTime >= CoilTime) Go(KeeperState.Whirl);
                break;
            case KeeperState.Whirl:
                if (!thrustMet && Math.Abs(Hunter - Keeper) < WhirlReach) Meet();
                if (StateTime >= WhirlTime)
                {
                    if (Place == LurePlace.Cellar && RoundDone) EndRound();
                    else Go(KeeperState.Look);
                }
                break;
            case KeeperState.Retreat:
                double home = Round % 2 == 1 ? 13.4 : 3.0;
                WalkTo(home, 2.3);
                if (Math.Abs(home - Keeper) < 0.05)
                {
                    KeeperSide = Keeper < BellX ? 1 : -1;
                    lamps[0].Lit = true;
                    lamps[0].Again = 7;
                    Go(KeeperState.Wander);
                    wanderRest = 1.5;
                    Tell(LureEventKind.RoundStart, Body, Round);
                }
                break;
        }
    }

    private void EndRound()
    {
        Tell(LureEventKind.RoundEnd, Body, Round);
        if (Round >= Rounds)
        {
            Go(KeeperState.Beaten);
            Won = true;
            Tell(LureEventKind.Won, Body);
            return;
        }
        Round++;
        Go(KeeperState.Retreat);
    }

    /// <summary>Without light he goes a few steps to and fro. In the cellar he keeps away from the bell unless a light draws him.</summary>
    private void Wander()
    {
        if (wanderRest > 0) { wanderRest -= Dt; return; }
        if (Math.Abs(wanderTo - Keeper) < 0.05)
        {
            wanderRest = 0.7 + dice.NextDouble() * 1.4;
            wanderTo = Place == LurePlace.DiningRoom ? 6.2 + dice.NextDouble() * 6.0
                : Keeper < BellX ? 2.2 + dice.NextDouble() * 3.6 : 10.4 + dice.NextDouble() * 4.0;
            return;
        }
        WalkTo(wanderTo, WanderSpeed);
    }

    private void PutOut()
    {
        if (target is LureLamp lamp)
        {
            (lamp.Lit, lamp.Dark) = (false, 0);
            Tell(LureEventKind.LampOut, lamp.At);
        }
        else if (Flame) LanternOut();
        Go(KeeperState.Look);
    }

    private void LanternOut()
    {
        Tell(LureEventKind.LanternOut, Lantern);
        Flame = false;
        TimesOut++;
        LoseFlame();
    }

    private void LoseFlame()
    {
        if (Place == LurePlace.DiningRoom) return;
        Flames--;
        if (Flames > 0) return;
        Flame = false;
        Lost = true;
        Tell(LureEventKind.Lost, Chest);
    }

    /// <summary>The pole meets the hunter. If the lantern is in the hand, it goes out; otherwise a flame is lost as well.</summary>
    private void Meet()
    {
        if (safe > 0 || StepLeft > 0) return;
        thrustMet = true;
        safe = HurtSafe;
        stagger = 0.5;
        stepWay = Hunter >= Keeper ? 1 : -1;
        StrikeLeft = 0;
        LetGo();
        Tell(LureEventKind.Hurt, Chest);
        if (Carried && Flame) LanternOut();
        else LoseFlame();
    }

    // ------------------------------------------------------------------ the house

    private void House()
    {
        if (Over) return;
        foreach (var l in lamps)
        {
            if (l.Lit) continue;
            l.Dark += Dt;
            if (l.Again <= 0) continue;
            // it does not light up under his hands
            if (l.Dark >= l.Again && Math.Abs(Keeper - l.At.x) > 2) { l.Lit = true; Tell(LureEventKind.LampLit, l.At, 1); }
        }

        if (ropePull >= 0 && (ropePull -= Dt) < 0)
        {
            var bell = new Vector2d(BellX, 3.4);
            Tell(LureEventKind.Bell, bell);
            if (Math.Abs(Keeper - BellX) < BellReach && State is not (KeeperState.Retreat or KeeperState.Beaten or KeeperState.Kneel or KeeperState.Coil or KeeperState.Whirl)) Go(KeeperState.Kneel);
            else Tell(LureEventKind.HearsBell, Eye);
        }

        if (Place != LurePlace.DiningRoom) return;
        bool burns = lamps.First(l => l.Door).Lit;
        DoorDial = burns ? Math.Min(DoorNeeds, DoorDial + Dt) : Math.Max(0, DoorDial - 5 * Dt);
        if (!DoorOpen && DoorDial >= DoorNeeds) { DoorOpen = true; Tell(LureEventKind.DoorOpen, new Vector2d(DoorX, 1.2)); }
        if (DoorOpen && !burns && DoorDial < DoorNeeds - 5) { DoorOpen = false; Tell(LureEventKind.DoorShut, new Vector2d(DoorX, 1.2)); }
        if (DoorOpen && Hunter > Width - 0.2)
        {
            Won = true;
            Tell(LureEventKind.Left, Chest);
        }
    }
}
