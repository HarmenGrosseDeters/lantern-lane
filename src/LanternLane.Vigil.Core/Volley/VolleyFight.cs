using g3;

namespace LanternLane.Vigil.Core.Volley;

/// <summary>
/// The staff fight seen from the side: 60 steps a second, always the same for the same seed and the same keys.
/// x runs to the right, y up, the ground is y = 0, all in metres. See docs/vigil/side-staff-trial.md.
/// </summary>
public sealed class VolleyFight
{
    public const double Dt = 1.0 / 60.0;
    public const double Width = 18.0;
    public const double Gravity = 26.0;

    // the hunter
    public const int MaxLives = 4, MaxCharge = 3;
    public const double WalkSpeed = 5.6, HunterRadius = 0.27, HunterTall = 1.75, ChestHeight = 1.2;
    public const double VaultUp = 9.2, VaultAlong = 7.6, VaultRest = 0.38;
    public const double ParryTime = 0.24, ParryMiss = 0.42, ParryReach = 1.35;
    public const double SwingTime = 0.15, SwingRest = 0.17, StaffReach = 2.05, StaffThick = 0.10;
    public const double SwingFrom = 1.95, SwingTo = -0.65;      // angle of the staff against the aim, from above to below
    public const double LaunchSpeed = 15.5, HurtSafe = 1.0;

    // the enemies
    public const double PoleReach = 2.65, SweepTime = 0.20, LeapTime = 0.25;   // until it reaches the hunter, from near and from far
    public const double SweepFrom = 2.5, SweepTo = -0.42;       // angle of the halberd, from over the shoulder to the shins
    public const double SweepBites = -0.02;                      // below this angle it hurts, so that a vault passes over it
    public const double FireRadius = 0.24, BurstRadius = 1.15, FireGravity = 13.0, ReturnSpeed = 17.0;
    public const double SeesFlightAfter = 0.20;
    public static double WindupOf(VolleyKind k) => k switch { VolleyKind.Hound => 0.50, VolleyKind.Guard => 0.75, _ => 0.72 };
    public static int HpOf(VolleyKind k) => k switch { VolleyKind.Hound => 4, VolleyKind.Guard => 10, _ => 4 };

    /// <summary>Two blows never land closer together than this.</summary>
    public double Rhythm => Wave switch { 1 => 0.70, 2 => 0.58, _ => 0.50 };

    public Vector2d Hunter { get; private set; } = new(Width / 2, 0);
    public Vector2d HunterSpeed { get; private set; }
    public Vector2d Chest => Hunter + new Vector2d(0, ChestHeight);
    public Segment2d HunterSpine => new(Hunter + new Vector2d(0, HunterRadius), Hunter + new Vector2d(0, HunterTall - HunterRadius));
    public int Side { get; private set; } = 1;
    public double AimAngle { get; private set; }                 // above the horizontal, on the side where he looks
    public bool Vaulting { get; private set; }
    public double VaultWait { get; private set; }
    public double ParryLeft { get; private set; }
    public double ParryWait { get; private set; }
    public double SinceParry { get; private set; } = 9;
    public double SwingLeft { get; private set; }
    public double SwingWait { get; private set; }
    public bool SwingLit { get; private set; }
    public double SwingAim { get; private set; }
    public int SwingSide { get; private set; } = 1;
    public double SwingProgress => SwingLeft > 0 ? 1 - SwingLeft / SwingTime : 0;
    public double Safe { get; private set; }
    public int Lives { get; private set; } = MaxLives;
    public int Charge { get; private set; }
    public int Hold { get; private set; }
    public double Clock { get; private set; }
    public int Wave { get; private set; }
    public bool Practice { get; }
    public bool Won { get; private set; }
    public bool Lost => Lives <= 0;
    public bool Over => Won || Lost;

    public List<VolleyEnemy> Enemies { get; } = new();
    public List<VolleyFire> Fires { get; } = new();
    public List<VolleyEvent> Events { get; } = new();

    // counted for the practice players
    public int Kills { get; private set; }
    public int KillsByFriends { get; private set; }
    public int Parries { get; private set; }
    public int Launches { get; private set; }
    public int Evasions { get; private set; }
    public List<double> Landings { get; } = new();

    private readonly HashSet<int> swingHit = new();
    private ulong rng;
    private int nextId = 1;
    private double pause;
    private bool alone;   // for tests: nobody new comes in
    private double wantStrike, wantParry, wantVault;
    private bool heldStrike, heldParry, heldVault;

    /// <summary>Wave 0 is for practice: nobody can lose, and whoever falls comes back.</summary>
    public VolleyFight(uint seed, int wave = 1)
    {
        rng = seed * 0x9E3779B97F4A7C15UL + 1;
        Practice = wave == 0;
        Begin(Math.Clamp(wave, 0, 3));
    }

    private double Chance()
    {
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        return (rng >> 11) * (1.0 / (1UL << 53));
    }

    private void Tell(VolleyEventKind k, Vector2d at, Vector2d way = default, int amount = 0, VolleyKind who = default) =>
        Events.Add(new VolleyEvent(k, at, way, amount, who));

    private void Begin(int wave)
    {
        Wave = wave;
        pause = 0;
        switch (wave)
        {
            case 1:
                Add(VolleyKind.Hound, -1.0);
                Add(VolleyKind.Bearer, Width + 1.0);
                Add(VolleyKind.Hound, Width + 3.5);
                Add(VolleyKind.Hound, -9.0);
                break;
            case 2:
                Add(VolleyKind.Guard, Width + 1.0);
                Add(VolleyKind.Hound, -1.5);
                Add(VolleyKind.Bearer, Width + 2.6);
                Add(VolleyKind.Hound, -5.0);
                Add(VolleyKind.Bearer, -6.0);
                break;
            case 3:
                Add(VolleyKind.Guard, -1.0);
                Add(VolleyKind.Hound, Width + 1.0);
                Add(VolleyKind.Bearer, Width + 2.0);
                Add(VolleyKind.Hound, -3.5);
                Add(VolleyKind.Guard, Width + 7.0);
                Add(VolleyKind.Bearer, -8.0);
                Add(VolleyKind.Hound, Width + 22.0);
                break;
            default:
                Add(VolleyKind.Hound, -1.0);
                Add(VolleyKind.Guard, Width + 1.0);
                Add(VolleyKind.Bearer, Width + 2.6);
                break;
        }
        Tell(VolleyEventKind.WaveStart, Chest, amount: wave);
    }

    internal VolleyEnemy Add(VolleyKind kind, double x, VolleyState state = VolleyState.Enter)
    {
        var e = new VolleyEnemy
        {
            Id = nextId++, Kind = kind, MaxHp = HpOf(kind), Hp = HpOf(kind), At = new Vector2d(x, 0),
            State = state, Facing = x < Hunter.x ? 1 : -1, Rest = 0.5 + 0.6 * Chance()
        };
        Enemies.Add(e);
        return e;
    }

    internal void Clear(double x, int charge = 0)
    {
        Enemies.Clear();
        Fires.Clear();
        alone = true;
        Hunter = new Vector2d(x, 0);
        HunterSpeed = Vector2d.Zero;
        Charge = charge;
    }

    // ------------------------------------------------------------------ measures

    /// <summary>Distance between two lines of finite length.</summary>
    public static double Distance(in Segment2d a, in Segment2d b)
    {
        double d1 = Cross(a.P1 - a.P0, b.P0 - a.P0), d2 = Cross(a.P1 - a.P0, b.P1 - a.P0);
        double d3 = Cross(b.P1 - b.P0, a.P0 - b.P0), d4 = Cross(b.P1 - b.P0, a.P1 - b.P0);
        if (d1 * d2 < 0 && d3 * d4 < 0) return 0;
        return Math.Sqrt(Math.Min(
            Math.Min(a.DistanceSquared(b.P0), a.DistanceSquared(b.P1)),
            Math.Min(b.DistanceSquared(a.P0), b.DistanceSquared(a.P1))));
        static double Cross(Vector2d u, Vector2d v) => u.x * v.y - u.y * v.x;
    }

    private static Vector2d Way(int side, double angle) => new(side * Math.Cos(angle), Math.Sin(angle));

    /// <summary>Where the staff is while it swings. The picture uses the same line.</summary>
    public Segment2d Staff(double progress)
    {
        double p = Math.Clamp(progress, 0, 1);
        double a = SwingAim + SwingFrom + (SwingTo - SwingFrom) * p;
        return new Segment2d(Chest + Way(SwingSide, a) * 0.25, Chest + Way(SwingSide, a) * StaffReach);
    }

    /// <summary>Where the halberd is. Progress 0 is the raised weapon, 1 the end of the sweep.</summary>
    public static Segment2d Pole(VolleyEnemy e, double progress)
    {
        double p = Math.Clamp(progress, 0, 1);
        double a = SweepFrom + (SweepTo - SweepFrom) * p;
        var hand = e.At + new Vector2d(e.Facing * 0.25, 1.05);
        return new Segment2d(hand + Way(e.Facing, a) * 0.3, hand + Way(e.Facing, a) * (PoleReach - 0.25));
    }

    /// <summary>
    /// The way a launched enemy will take: where the player points, never into the ground, and bent by a few degrees if
    /// that lets him meet somebody.
    /// </summary>
    public Vector2d LaunchWay(VolleyEnemy who)
    {
        double wish = Math.Clamp(AimAngle, 0.16, 1.35), best = wish, cost = 0.22;
        foreach (var o in Enemies)
        {
            if (o == who || !o.Alive || o.State == VolleyState.Enter) continue;
            for (double a = Math.Max(0.12, wish - 0.21); a <= wish + 0.21; a += 0.03)
            {
                if (Math.Abs(a - wish) >= cost || !Meets(who, a, o)) continue;
                (best, cost) = (a, Math.Abs(a - wish));
            }
        }
        return Way(Side, best);
    }

    private bool Meets(VolleyEnemy who, double angle, VolleyEnemy other)
    {
        var at = who.Middle;
        var v = Way(Side, angle) * LaunchSpeedOf(who);
        for (int i = 0; i < 60; i += 3)
        {
            at += v * (3 * Dt);
            v.y -= Gravity * 3 * Dt;
            if (at.y < 0.3) return false;
            if (Math.Sqrt(other.Spine.DistanceSquared(at)) < other.Radius + who.Radius) return true;
        }
        return false;
    }

    private static double LaunchSpeedOf(VolleyEnemy e) => LaunchSpeed * (e.Kind == VolleyKind.Guard ? 0.78 : 1.0);

    // ------------------------------------------------------------------ one step

    public void Step(in VolleyInput input)
    {
        Events.Clear();
        Remember(input.Strike, ref heldStrike, ref wantStrike);
        Remember(input.Parry, ref heldParry, ref wantParry);
        Remember(input.Vault, ref heldVault, ref wantVault);
        if (Hold > 0) { Hold--; return; }
        if (Over) { StepBodies(); return; }

        Clock += Dt;
        Safe = Math.Max(0, Safe - Dt);
        SinceParry += Dt;
        StepHunter(input);
        StepFires();
        StepEnemies();
        StepBodies();
        StepWaves();
    }

    /// <summary>A key counts for a moment after it was pressed, so that nothing gets lost at this speed.</summary>
    private static void Remember(bool now, ref bool held, ref double want)
    {
        want = now && !held ? 0.13 : Math.Max(0, want - Dt);
        held = now;
    }

    private void StepHunter(in VolleyInput input)
    {
        var to = input.Aim - Chest;
        if (SwingLeft <= 0 && Math.Abs(to.x) > 0.05) Side = to.x > 0 ? 1 : -1;
        AimAngle = Math.Clamp(Math.Atan2(to.y, Math.Abs(to.x)), -0.5, 1.45);
        VaultWait = Math.Max(0, VaultWait - Dt);
        ParryWait = Math.Max(0, ParryWait - Dt);
        SwingWait = Math.Max(0, SwingWait - Dt);

        if (ParryLeft > 0)
        {
            ParryLeft = Math.Max(0, ParryLeft - Dt);
            if (ParryLeft <= 0 && SinceParry > ParryTime) ParryWait = ParryMiss;
        }
        if (wantParry > 0 && ParryLeft <= 0 && ParryWait <= 0)
        {
            wantParry = 0;
            ParryLeft = ParryTime;
            SwingLeft = 0;
            Tell(VolleyEventKind.ParryStart, Chest);
        }
        if (wantVault > 0 && !Vaulting && VaultWait <= 0)
        {
            wantVault = 0;
            Vaulting = true;
            HunterSpeed = new Vector2d(Math.Sign(input.Walk) * VaultAlong, VaultUp);
            Tell(VolleyEventKind.Vault, Hunter, HunterSpeed);
        }
        if (wantStrike > 0 && SwingLeft <= 0 && SwingWait <= 0 && ParryLeft <= 0)
        {
            wantStrike = 0;
            SwingLeft = SwingTime;
            SwingWait = SwingTime + SwingRest;
            (SwingAim, SwingSide, SwingLit) = (AimAngle, Side, Charge > 0);
            swingHit.Clear();
            Tell(VolleyEventKind.Swing, Chest, Way(Side, AimAngle), SwingLit ? 1 : 0);
        }

        // walking
        double x = HunterSpeed.x, y = HunterSpeed.y;
        if (Vaulting)
        {
            y -= Gravity * 1.15 * Dt;
            x += (Math.Clamp(input.Walk, -1, 1) * VaultAlong - x) * 0.04;
        }
        else
        {
            double goal = Math.Clamp(input.Walk, -1, 1) * WalkSpeed * (ParryLeft > 0 ? 0.35 : SwingLeft > 0 ? 0.55 : 1);
            x += (goal - x) * 0.28;
        }
        var at = Hunter + new Vector2d(x, y) * Dt;
        if (at.y <= 0)
        {
            if (Vaulting)
            {
                Vaulting = false;
                VaultWait = VaultRest;
                Tell(VolleyEventKind.VaultLanded, at);
            }
            (at.y, y) = (0, 0);
        }
        // a guard on his feet is in the way, so one has to go over him or move him
        foreach (var e in Enemies)
        {
            if (e.Kind != VolleyKind.Guard || e.State is not (VolleyState.Move or VolleyState.Windup or VolleyState.Attack or VolleyState.Recover)) continue;
            double gap = at.x - e.At.x, room = e.Radius + HunterRadius;
            if (Math.Abs(gap) < room && at.y < e.Tall - 0.5) at.x = e.At.x + (gap >= 0 ? 1 : -1) * Math.Min(room, Math.Abs(gap) + 4 * Dt);
        }
        at.x = Math.Clamp(at.x, 0.5, Width - 0.5);
        Hunter = at;
        HunterSpeed = new Vector2d(x, y);

        if (SwingLeft > 0) StepSwing();
    }

    private void StepSwing()
    {
        // the staff moves far in one step, so three lines in between are looked at too
        double p0 = SwingProgress;
        SwingLeft = Math.Max(0, SwingLeft - Dt);
        double p1 = SwingLeft > 0 ? SwingProgress : 1;
        for (int i = 1; i <= 3; i++)
        {
            var staff = Staff(p0 + (p1 - p0) * i / 3);
            foreach (var e in Enemies)
            {
                if (!Touchable(e) || swingHit.Contains(e.Id)) continue;
                if (Distance(staff, e.Spine) > e.Radius + StaffThick) continue;
                swingHit.Add(e.Id);
                Strike(e);
            }
            foreach (var f in Fires)
            {
                if (f.Returned || Math.Sqrt(staff.DistanceSquared(f.At)) > FireRadius + StaffThick) continue;
                Return(f);
                Hold = Math.Max(Hold, 3);
            }
        }
    }

    private static bool Touchable(VolleyEnemy e) => e.Alive && e.State != VolleyState.Enter;

    private void Strike(VolleyEnemy e)
    {
        bool lit = SwingLit && Charge > 0;
        if (lit)
        {
            Charge--;
            SwingLit = false;   // one light throws one enemy, the others get a common blow
            Launches++;
            Hold = Math.Max(Hold, 6);
            var way = LaunchWay(e);
            Tell(VolleyEventKind.Launched, e.Middle, way, Charge, e.Kind);
            Damage(e, 1, false);
            Throw(e, way * LaunchSpeedOf(e), 1);
            return;
        }
        bool open = e.State is VolleyState.Stagger or VolleyState.Down or VolleyState.Recover or VolleyState.Flying;
        Hold = Math.Max(Hold, 2);
        Tell(VolleyEventKind.Struck, e.Middle, Way(SwingSide, SwingAim), 1, e.Kind);
        Damage(e, 1, false);
        if (!e.Alive) return;
        if (e.State == VolleyState.Flying)
        {
            e.Speed = new Vector2d(SwingSide * 6.0, 6.5);   // kept in the air
            e.Hit.Clear();
        }
        else if (e.State is VolleyState.Windup or VolleyState.Attack)
        {
            // whoever has begun a blow finishes it: common blows do not stop it, only a parry or a lit blow does
        }
        else if (e.Kind != VolleyKind.Guard && Clock - e.StruckAt < 1.3 && e.State != VolleyState.Down)
        {
            // the second blow in a row does not find him waiting: he gets away and is soon back
            e.StruckAt = -9;
            Change(e, VolleyState.Evade);
            e.Rest = 0.1;
            e.Speed = new Vector2d(SwingSide * 7.5, e.Kind == VolleyKind.Hound ? 4.5 : 0);
            if (e.Kind == VolleyKind.Hound) e.At += new Vector2d(0, 0.03);
        }
        else if (e.Kind != VolleyKind.Guard || open)
        {
            e.StruckAt = Clock;
            e.Speed = new Vector2d(SwingSide * (e.Kind == VolleyKind.Guard ? 2.0 : 4.5), e.Speed.y);
            if (e.State != VolleyState.Down) Change(e, VolleyState.Stagger);
        }
    }

    private void Damage(VolleyEnemy e, int amount, bool byFriend)
    {
        if (!e.Alive) return;
        e.Hp -= amount;
        e.Flash = 1;
        if (e.Hp > 0) return;
        Kills++;
        if (byFriend) KillsByFriends++;
        Change(e, VolleyState.Dead);
        e.LandsAt = -1;
        Tell(VolleyEventKind.Died, e.Middle, e.Speed, 0, e.Kind);
    }

    private static void Change(VolleyEnemy e, VolleyState s)
    {
        e.State = s;
        e.Time = 0;
        if (s is not (VolleyState.Windup or VolleyState.Attack)) e.LandsAt = -1;
        if (s != VolleyState.Move) e.SawFlight = 0;
    }

    private void Throw(VolleyEnemy e, Vector2d speed, int chain)
    {
        e.Speed = speed;
        e.Chain = chain;
        e.Hit.Clear();
        e.HitHunter = true;
        if (e.Alive) Change(e, VolleyState.Flying);
        else e.At += new Vector2d(0, 0.03);
    }

    /// <summary>True if the hunter's staff stopped it.</summary>
    private bool Guarded(Vector2d from)
    {
        if (ParryLeft <= 0) return false;
        Parries++;
        SinceParry = 0;
        Charge = Math.Min(MaxCharge, Charge + 1);
        ParryLeft = Math.Max(ParryLeft, 0.12);   // a second blow close behind is stopped as well
        ParryWait = 0;
        VaultWait = 0;
        Hold = Math.Max(Hold, 5);
        Tell(VolleyEventKind.Parried, from, amount: Charge);
        return true;
    }

    private void Hurt(Vector2d from, VolleyKind by)
    {
        if (Safe > 0) return;
        Safe = HurtSafe;
        if (!Practice) Lives--;
        HunterSpeed = new Vector2d(Hunter.x >= from.x ? 6 : -6, Vaulting ? HunterSpeed.y : 0);
        SwingLeft = 0;
        Hold = Math.Max(Hold, 6);
        Tell(VolleyEventKind.Hurt, Chest, amount: Lives, who: by);
        if (Lost) Tell(VolleyEventKind.Lost, Chest);
    }

    // ------------------------------------------------------------------ fire

    private void Return(VolleyFire f)
    {
        f.Returned = true;
        f.Age = 0;
        // the nearest enemy close to the line where the player points
        double wish = AimAngle, best = wish, cost = 0.30;
        foreach (var e in Enemies)
        {
            if (!Touchable(e)) continue;
            var d = e.Middle - f.At;
            if (d.x * Side < 0.3) continue;
            double a = Math.Atan2(d.y, Math.Abs(d.x));
            if (Math.Abs(a - wish) < cost) (best, cost) = (a, Math.Abs(a - wish));
        }
        f.Speed = Way(Side, best) * ReturnSpeed;
        Tell(VolleyEventKind.FireReturned, f.At, f.Speed);
    }

    private void StepFires()
    {
        for (int i = Fires.Count - 1; i >= 0; i--)
        {
            var f = Fires[i];
            f.Age += Dt;
            if (!f.Returned) f.Speed += new Vector2d(0, -FireGravity * Dt);
            f.At += f.Speed * Dt;
            double near = Math.Sqrt(HunterSpine.DistanceSquared(f.At));
            if (!f.Returned && ParryLeft > 0 && near < ParryReach * 0.8 && Guarded(f.At))
            {
                Return(f);
                continue;
            }
            bool burst = f.At.y < FireRadius || f.At.x < 0 || f.At.x > Width || f.Age > 3;
            if (!burst && !f.Returned && near < HunterRadius + FireRadius) burst = true;
            if (!burst)
                foreach (var e in Enemies)
                    if (Touchable(e) && !(e.Id == f.Owner && !f.Returned && f.Age < 0.4) && Math.Sqrt(e.Spine.DistanceSquared(f.At)) < e.Radius + FireRadius) burst = true;
            if (!burst) continue;
            Fires.RemoveAt(i);
            Burst(f);
        }
    }

    private void Burst(VolleyFire f)
    {
        Tell(VolleyEventKind.Burst, f.At, amount: f.Returned ? 1 : 0);
        if (!f.Returned)
        {
            if (Math.Abs(f.At.x - Hunter.x) < 2) Landings.Add(Clock);
            // the edge of the fire is weaker than it looks, and only to the hunter's advantage
            if (Math.Sqrt(HunterSpine.DistanceSquared(f.At)) < HunterRadius + BurstRadius * 0.62) Hurt(f.At, VolleyKind.Bearer);
        }
        foreach (var e in Enemies)
        {
            if (!Touchable(e) || Math.Sqrt(e.Spine.DistanceSquared(f.At)) > e.Radius + BurstRadius) continue;
            Damage(e, f.Returned ? 3 : 2, true);
            double way = e.At.x >= f.At.x ? 1 : -1;
            Tell(VolleyEventKind.Struck, e.Middle, new Vector2d(way, 0.4), 2, e.Kind);
            if (e.Kind == VolleyKind.Guard && e.Alive) { e.Speed = new Vector2d(way * 2.5, 0); Change(e, VolleyState.Stagger); }
            else Throw(e, new Vector2d(way * 5.0, 6.0), 1);
        }
    }

    // ------------------------------------------------------------------ enemies

    /// <summary>May a blow land at this time without crowding another one?</summary>
    private bool RoomInRhythm(double lands)
    {
        foreach (var e in Enemies)
            if (e.Alive && e.LandsAt >= 0 && Math.Abs(e.LandsAt - lands) < Rhythm) return false;
        return true;
    }

    private void StepEnemies()
    {
        foreach (var e in Enemies)
        {
            e.Time += Dt;
            e.Flash = Math.Max(0, e.Flash - 5 * Dt);
            if (!e.Alive) continue;
            e.Rest = Math.Max(0, e.Rest - Dt);
            double to = Hunter.x - e.At.x, far = Math.Abs(to);
            int side = to >= 0 ? 1 : -1;
            switch (e.State)
            {
                case VolleyState.Enter:
                    e.Facing = side;
                    e.At += new Vector2d((e.At.x < Width / 2 ? 1 : -1) * RunOf(e.Kind) * Dt, 0);
                    if (e.At.x > 0.9 && e.At.x < Width - 0.9) Change(e, VolleyState.Move);
                    break;
                case VolleyState.Move:
                    e.Facing = side;
                    if (SeesFriendFly(e)) break;
                    if (e.Kind == VolleyKind.Hound) MoveHound(e, far, side);
                    else if (e.Kind == VolleyKind.Guard) MoveGuard(e, far, side);
                    else MoveBearer(e, far, side);
                    break;
                case VolleyState.Windup:
                    e.Speed = new Vector2d(e.Speed.x * 0.8, e.Speed.y);
                    if (e.Kind == VolleyKind.Bearer) e.Facing = side;
                    if (e.Time >= WindupOf(e.Kind)) Attack(e);
                    break;
                case VolleyState.Attack:
                    if (e.Kind == VolleyKind.Guard) Sweep(e);
                    else if (e.Kind == VolleyKind.Hound) Leap(e);
                    else if (e.Time > 0.15) Change(e, VolleyState.Recover);
                    break;
                case VolleyState.Recover:
                    e.Speed = new Vector2d(e.Speed.x * 0.88, e.Speed.y);
                    if (e.Time >= (e.Kind == VolleyKind.Guard ? 0.60 : 0.35)) { Change(e, VolleyState.Move); e.Rest = RestOf(e.Kind); }
                    break;
                case VolleyState.Stagger:
                    e.Speed = new Vector2d(e.Speed.x * 0.9, e.Speed.y);
                    if (e.Time >= (e.Kind == VolleyKind.Guard ? 1.0 : 0.38)) { Change(e, VolleyState.Move); e.Rest = 0.15 + 0.3 * Chance(); }
                    break;
                case VolleyState.Down:
                    e.Speed = new Vector2d(e.Speed.x * 0.9, e.Speed.y);
                    if (e.Time >= 0.75) { Change(e, VolleyState.Move); e.Rest = 0.3 + 0.4 * Chance(); }
                    break;
                case VolleyState.Evade:
                    if (e.Time >= 0.42 && !e.Airborne) Change(e, VolleyState.Move);
                    break;
            }
        }
        // nobody stands inside somebody else
        for (int i = 0; i < Enemies.Count; i++)
            for (int j = i + 1; j < Enemies.Count; j++)
            {
                var (a, b) = (Enemies[i], Enemies[j]);
                if (a.State != VolleyState.Move || b.State != VolleyState.Move) continue;
                double gap = b.At.x - a.At.x, room = 0.95;
                if (Math.Abs(gap) >= room) continue;
                double push = (gap >= 0 ? 1 : -1) * (room - Math.Abs(gap)) * 0.06;
                a.At -= new Vector2d(push, 0);
                b.At += new Vector2d(push, 0);
            }
    }

    private static double RunOf(VolleyKind k) => k switch { VolleyKind.Hound => 6.8, VolleyKind.Guard => 2.7, _ => 3.6 };
    private double RestOf(VolleyKind k) => (k switch { VolleyKind.Hound => 0.45, VolleyKind.Guard => 0.30, _ => 0.8 }) + 0.4 * Chance();

    private static void Walk(VolleyEnemy e, double speed) => e.Speed = new Vector2d(e.Speed.x + (speed - e.Speed.x) * 0.16, e.Speed.y);

    /// <summary>The hound wants the hunter between itself and the others.</summary>
    private void MoveHound(VolleyEnemy e, double far, int side)
    {
        double others = 0;
        foreach (var o in Enemies)
            if (o != e && o.Alive && o.State != VolleyState.Enter) others += o.At.x > Hunter.x ? 1 : -1;
        int want = others > 0 ? -1 : others < 0 ? 1 : -side;    // the side of the hunter where it wants to be
        double goal = Hunter.x + want * 3.2;
        // no room there: then from here
        if (goal < 1.0 || goal > Width - 1.0) (want, goal) = (-side, Hunter.x - side * 3.2);
        bool there = want == -side;
        double gap = goal - e.At.x;
        Walk(e, Math.Clamp(gap * 5, -1, 1) * RunOf(e.Kind));
        if (Math.Abs(e.Speed.x) > 2) e.Facing = Math.Sign(e.Speed.x);
        // behind the hunter's back it dares more
        bool behind = Side == side;
        if (there && far is > 2.0 and < 4.4 && e.Rest <= (behind ? 0.35 : 0)) TryWindup(e, LeapTime);
    }

    private void MoveGuard(VolleyEnemy e, double far, int side)
    {
        Walk(e, far > 2.0 ? side * RunOf(e.Kind) : far < 1.1 ? -side * 1.5 : 0);
        if (far < 2.5 && e.Rest <= 0) TryWindup(e, SweepTime * 0.85);
    }

    /// <summary>The bearer keeps his distance and likes to have the guard in between.</summary>
    private void MoveBearer(VolleyEnemy e, double far, int side)
    {
        int stand = -side;
        foreach (var o in Enemies)
            if (o.Kind == VolleyKind.Guard && o.Alive && far > 4) stand = o.At.x > Hunter.x ? 1 : -1;
        double goal = Math.Clamp(Hunter.x + stand * 6.2, 1.2, Width - 1.2);
        double gap = goal - e.At.x;
        // with his back to the wall he runs past the hunter instead of waiting for the blow
        if (far < 2.2 && Math.Abs(gap) < 1.2) gap = side * 6;
        Walk(e, Math.Clamp(gap * 2, -1, 1) * RunOf(e.Kind));
        if (far is > 3.2 and < 9.5 && e.Rest <= 0) TryWindup(e, FlightTime(far));
    }

    private static double FlightTime(double far) => 0.55 + far * 0.045;

    private void TryWindup(VolleyEnemy e, double way)
    {
        double lands = Clock + WindupOf(e.Kind) + way;
        if (!RoomInRhythm(lands)) return;
        Change(e, VolleyState.Windup);
        e.LandsAt = lands;
        e.HitHunter = false;
        e.Facing = Hunter.x >= e.At.x ? 1 : -1;
        Tell(VolleyEventKind.Windup, e.Middle, who: e.Kind);
    }

    private void Attack(VolleyEnemy e)
    {
        double lands = e.LandsAt;
        Change(e, VolleyState.Attack);
        e.LandsAt = lands;
        e.HitHunter = false;
        e.Hit.Clear();
        if (e.Kind == VolleyKind.Bearer)
        {
            var from = e.At + new Vector2d(e.Facing * 0.6, 1.5);
            // to where the hunter will be if they walk on, a little
            double t = Math.Clamp(lands - Clock, 0.55, 1.2);
            double goal = Math.Clamp(Hunter.x + HunterSpeed.x * (Vaulting ? 0.5 : 0.35), 0.3, Width - 0.3);
            Fires.Add(new VolleyFire { Owner = e.Id, At = from, Speed = new Vector2d((goal - from.x) / t, (0.9 - from.y) / t + FireGravity * t / 2) });
            Tell(VolleyEventKind.Throw, from, who: e.Kind);
            return;
        }
        if (e.Kind == VolleyKind.Hound)
        {
            // always the same time from the jump to the bite, so that one can learn it
            double way = (Hunter.x + HunterSpeed.x * (Vaulting ? 0.40 : LeapTime) - e.At.x) * e.Facing - 0.95;
            e.Speed = new Vector2d(e.Facing * Math.Clamp(way / LeapTime, 5.5, 14), Gravity * 0.22);
            e.At += new Vector2d(0, 0.03);
        }
        Tell(VolleyEventKind.Blow, e.Middle, who: e.Kind);
    }

    private void Sweep(VolleyEnemy e)
    {
        double p0 = (e.Time - Dt) / SweepTime, p1 = e.Time / SweepTime;
        if (p0 >= 1) { if (!e.HitHunter) Landings.Add(Clock); Change(e, VolleyState.Recover); return; }
        for (int i = 1; i <= 4 && e.State == VolleyState.Attack; i++)
        {
            double p = p0 + (p1 - p0) * i / 4;
            if (SweepFrom + (SweepTo - SweepFrom) * p > SweepBites) continue;
            var pole = Pole(e, p);
            if (!e.HitHunter && Distance(pole, HunterSpine) < HunterRadius + 0.08)
            {
                e.HitHunter = true;
                Landings.Add(Clock);
                if (Guarded(pole.P1))
                {
                    e.Speed = new Vector2d(-e.Facing * 3, 0);
                    Change(e, VolleyState.Stagger);
                    return;
                }
                Hurt(e.At, e.Kind);
            }
            foreach (var o in Enemies)
            {
                if (o == e || !Touchable(o) || e.Hit.Contains(o.Id) || Distance(pole, o.Spine) > o.Radius + 0.05) continue;
                // the back swing over the shoulder does not hurt those behind him
                if ((o.At.x - e.At.x) * e.Facing < 0) continue;
                e.Hit.Add(o.Id);
                Damage(o, 2, true);
                Tell(VolleyEventKind.Struck, o.Middle, new Vector2d(e.Facing, 0.3), 2, o.Kind);
                Throw(o, new Vector2d(e.Facing * 8, 5), 1);
            }
        }
    }

    private void Leap(VolleyEnemy e)
    {
        // from very near it bites no sooner than from afar
        if (!e.HitHunter && e.Time > LeapTime * 0.7)
        {
            double near = Distance(e.Spine, HunterSpine);
            if (ParryLeft > 0 && near < e.Radius + ParryReach * 0.55 && Guarded(e.Middle))
            {
                // turned aside with its own speed, to where the player points
                e.HitHunter = true;
                Landings.Add(Clock);
                Throw(e, LaunchWay(e) * (LaunchSpeed * 0.8), 1);
                return;
            }
            if (near < e.Radius + HunterRadius - 0.06)
            {
                e.HitHunter = true;
                Landings.Add(Clock);
                Hurt(e.At, e.Kind);
            }
        }
        if (e.Airborne || e.Time < 0.1) return;
        if (!e.HitHunter) Landings.Add(Clock - e.Time + LeapTime);
        Change(e, VolleyState.Recover);
    }

    /// <summary>
    /// Whoever is free and has seen a friend come his way for a moment gets out of the way: the hound over it, the bearer back,
    /// the guard braces himself. Nobody else can.
    /// </summary>
    private bool SeesFriendFly(VolleyEnemy e)
    {
        bool comes = false;
        double from = 0;
        foreach (var o in Enemies)
        {
            if (o == e || o.State != VolleyState.Flying) continue;
            double gap = e.At.x - o.At.x;
            if (gap * o.Speed.x <= 0 || Math.Abs(o.Speed.x) < 3) continue;
            double t = gap / o.Speed.x;
            if (t > 0.5) { comes |= t < 0.9; from = o.Speed.x; continue; }
            comes = true;
            from = o.Speed.x;
        }
        e.SawFlight = comes ? e.SawFlight + Dt : 0;
        if (e.SawFlight < SeesFlightAfter) return false;
        Change(e, VolleyState.Evade);
        Evasions++;
        int way = from >= 0 ? 1 : -1;
        e.Facing = -way;
        e.Speed = e.Kind switch
        {
            VolleyKind.Hound => new Vector2d(-way * 5.0, 8.5),
            VolleyKind.Bearer => new Vector2d(way * 6.0, 0),
            _ => Vector2d.Zero
        };
        if (e.Kind == VolleyKind.Hound) e.At += new Vector2d(0, 0.03);
        Tell(VolleyEventKind.Evaded, e.Middle, who: e.Kind);
        return true;
    }

    /// <summary>Everything that flies, slides and falls, the dead as well.</summary>
    private void StepBodies()
    {
        for (int i = 0; i < Enemies.Count; i++)
        {
            var e = Enemies[i];
            if (e.State == VolleyState.Enter) continue;
            var v = e.Speed;
            var at = e.At + v * Dt;
            if (at.y > 0) v.y -= Gravity * Dt;
            bool thrown = e.State == VolleyState.Flying;
            if (thrown || !e.Alive) e.Spin += v.x * Dt * 1.1;
            double edge = 0.6;
            if (at.x < edge || at.x > Width - edge)
            {
                at.x = Math.Clamp(at.x, edge, Width - edge);
                if (thrown && Math.Abs(v.x) > 5)
                {
                    Tell(VolleyEventKind.Wall, e.Middle, new Vector2d(-Math.Sign(v.x), 0), 1, e.Kind);
                    Hold = Math.Max(Hold, 3);
                    Damage(e, 2, false);
                }
                v.x *= -0.35;
            }
            if (at.y <= 0)
            {
                if (thrown && v.y < 0)
                {
                    Tell(VolleyEventKind.Landed, new Vector2d(at.x, 0), who: e.Kind);
                    Change(e, VolleyState.Down);
                    v.x *= 0.5;
                }
                at.y = 0;
                if (v.y < 0) v.y = 0;
                if (!e.Alive) v.x *= 0.88;
            }
            e.At = at;
            e.Speed = v;
            // friends in the way. The dead still count: the last blow may take somebody along.
            bool heavy = (thrown || (!e.Alive && e.Airborne && e.Time < 0.8)) && e.Speed.Length > 4;
            if (heavy) Collide(e);
        }
        Enemies.RemoveAll(e => e.State == VolleyState.Dead && e.Time > 1.4);
    }

    private void Collide(VolleyEnemy e)
    {
        foreach (var o in Enemies)
        {
            if (o == e || !Touchable(o) || o.State == VolleyState.Flying || e.Hit.Contains(o.Id)) continue;
            if (Distance(e.Spine, o.Spine) > (e.Radius + o.Radius) * 0.92) continue;
            e.Hit.Add(o.Id);
            int way = e.Speed.x >= 0 ? 1 : -1;
            // a guard who braces himself stands, and the one who flew drops at his feet
            bool braced = o.Kind == VolleyKind.Guard && o.State == VolleyState.Evade;
            Hold = Math.Max(Hold, 5);
            Tell(VolleyEventKind.Collided, (e.Middle + o.Middle) * 0.5, new Vector2d(way, 0.2), e.Chain, o.Kind);
            Damage(o, braced ? 1 : 4, true);
            Damage(e, 2, true);
            if (braced)
            {
                e.Speed = new Vector2d(-way * 2, 2);
                continue;
            }
            double keep = o.Kind == VolleyKind.Guard ? 0.42 : 0.72;
            var push = new Vector2d(e.Speed.x * keep, Math.Max(3.5, e.Speed.y * 0.5 + 2.5));
            Throw(o, push, e.Chain + 1);
            o.Hit.Add(e.Id);
            e.Speed = new Vector2d(e.Speed.x * 0.45, Math.Max(e.Speed.y, 2));
        }
    }

    private void StepWaves()
    {
        if (Lost || alone) return;
        if (Practice)
        {
            foreach (var kind in new[] { VolleyKind.Hound, VolleyKind.Guard, VolleyKind.Bearer })
                if (!Enemies.Exists(e => e.Kind == kind)) Add(kind, kind == VolleyKind.Hound ? -3.0 : Width + 3.0);
            return;
        }
        if (Enemies.Exists(e => e.Alive)) return;
        pause += Dt;
        if (Wave >= 3)
        {
            if (pause < 0.3) return;
            Won = true;
            Tell(VolleyEventKind.Won, Chest);
        }
        else if (pause > 1.6)
        {
            Begin(Wave + 1);
        }
    }
}
