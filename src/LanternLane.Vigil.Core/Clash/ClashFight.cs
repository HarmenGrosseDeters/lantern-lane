using g3;

namespace LanternLane.Vigil.Core.Clash;

/// <summary>The keys of one step. Strike and Guard are held, the others count when they go down.</summary>
public readonly record struct ClashKeys(double Walk = 0, bool Strike = false, bool Guard = false, bool Dodge = false, bool Heal = false, bool SwitchWeapon = false);

public enum ClashHappened { Swing, HeavySwing, Hit, HeavyHit, Clash, Parried, Held, Hurt, Rammed, Broke, HunterBroke, Finished, Slipped, Dodged, Healed, Charged, Learned, Angry, Won, Lost, Landed, Windup, Riposte, Deflected, Slammed, PropShattered, FlameStolen, FlameReclaimed, WeaponSwitched }

/// <param name="At">Where, in metres.</param>
/// <param name="ByHunter">Who did it.</param>
public readonly record struct ClashEvent(ClashHappened What, Vector2d At, bool ByHunter, double Much = 1);

/// <summary>A destructible crate or iron-hooped barrel standing in the cellar corridor.</summary>
public readonly record struct CellarProp(int Id, double X, bool Crate, bool Broken);

/// <summary>
/// A sword fight of one against one, seen from the side (docs/vigil/clash-trial.md): 60 steps a second, always the same for the same seed and keys.
/// A blow hurts when the blade, as it is drawn, goes through the body, as it is drawn.
/// </summary>
public sealed class ClashFight
{
    public const double Dt = Fighter.Dt, Left = 1.6, Right = 14.6;
    public const double Forward = 3.1, Backward = 2.5, Guarding = 1.35, GuardForward = 2.2, GuardBackward = 1.7;
    public const double ParryTime = 0.17, SafeFrom = 0.03, SafeTo = 0.21, SafeAgain = 0.10, Winded = 1.3, Held = 0.24, FullCharge = 0.42, MostCharge = 0.95, HealAt = 0.52;
    public const double HunterHp = 100, GuardHp = 500, HealBy = 38, Remember = 0.20, ParryChainWindow = 2.8, RallyDuration = 2.5;
    public const int Gulps = 2;
    /// <summary>Nearer they do not come to each other, except in a dash.</summary>
    public const double Between = 0.95;

    private readonly List<ClashEvent> events = new();
    private readonly Queue<Seen> past = new();
    private readonly CellarProp[] props =
    [
        new(0, 3.1, false, false),
        new(1, 5.1, true, false),
        new(2, 11.6, true, false),
        new(3, 13.3, false, false)
    ];
    private readonly Mind mind;
    private ClashKeys last;
    private (Act Act, double Age) wish = (Act.Stand, 99);
    private double calm = 9, guardCalm = 9, parryAge = 99, window = ParryTime, safe, freeze, firm, sinceParry = 99;
    private int step, flinches, dodges;
    private double sinceFlinch = 9, sinceDodge = 9;
    private bool healed, charged, landed, wound, told;
    private Outcome outcome;

    public Fighter Hunter { get; }
    public Fighter Guard { get; }
    public IReadOnlyList<ClashEvent> Events => events;
    public IReadOnlyList<CellarProp> Props => props;
    public double Clock { get; private set; }
    public double MaxGuardHp { get; }
    public int GulpsLeft { get; private set; } = Gulps;
    public int ParryChain { get; private set; }
    public double RallyPool { get; private set; }
    public double RallyTimer { get; private set; }
    public double LanternGlow { get; private set; } = 1.0;
    public WeaponKind Weapon => Hunter.Weapon;
    public bool Angry { get; private set; }
    public bool Won => Guard.Act == Act.Fall;
    public bool Lost => Hunter.Act == Act.Fall;
    public bool Over => Won || Lost;
    /// <summary>In practice the guard always gets up again and the hunter does not die.</summary>
    public bool Practice { get; init; }
    public Mind Mind => mind;
    /// <summary>The moment in which a guard still throws a blow back.</summary>
    public bool ParryOpen => Hunter.Act == Act.Guard && parryAge < window;
    public bool Safe => Hunter.Act is Act.Dash or Act.Hop && Hunter.Time >= SafeFrom && Hunter.Time < (dodges > 1 ? SafeAgain : SafeTo) || safe > 0;
    /// <summary>The picture stands still for a moment when something hits.</summary>
    public bool Frozen => freeze > 0;
    public bool Ready => Guard.Act == Act.Broken && Guard.Time < GuardMoves.Broken.Free - 0.15 && Apart < 2.2 && Facing(Hunter, Guard);
    private double Apart => Math.Abs(Hunter.X - Guard.X);

    private bool IsHalberd => Hunter.Weapon == WeaponKind.Halberd;
    private double BaseParryTime => IsHalberd ? HalberdMoves.ParryTime : ParryTime;
    private Clip StandClip => IsHalberd ? HalberdMoves.Stand : HunterMoves.Stand;
    private Clip GuardClip => IsHalberd ? HalberdMoves.Guard : HunterMoves.Guard;
    private Clip ChargeClip => IsHalberd ? HalberdMoves.Charge : HunterMoves.Charge;
    private Blow FirstBlow => IsHalberd ? HalberdMoves.Sweep1 : HunterMoves.First;
    private Blow SecondBlow => IsHalberd ? HalberdMoves.Sweep2 : HunterMoves.Second;
    private Blow ThirdBlow => IsHalberd ? HalberdMoves.Lunge : HunterMoves.Third;
    private Blow HeavyBlow => IsHalberd ? HalberdMoves.Crush : HunterMoves.Heavy;
    private Blow RiposteBlow => IsHalberd ? HalberdMoves.Riposte : HunterMoves.Riposte;
    private Blow FinishBlow => IsHalberd ? HalberdMoves.Finish : HunterMoves.Finish;

    public ClashFight(uint seed, double guardHp = GuardHp, WeaponKind weapon = WeaponKind.Sabre)
    {
        MaxGuardHp = guardHp;
        mind = new Mind(seed);
        Hunter = new Fighter(Build.Hunter, weapon == WeaponKind.Halberd ? HalberdMoves.Stand : HunterMoves.Stand, 6.0, 1, HunterHp) { Weapon = weapon };
        Guard = new Fighter(Build.Guard, GuardMoves.Stand, 10.4, -1, guardHp);
        window = BaseParryTime;
        for (int i = 0; i < Mind.Late; i++) past.Enqueue(See());
    }

    /// <summary>Carries Hunter health, gulps, weapon stance, and entry position into the boss room from an outer loop.</summary>
    public void SyncHunter(double hp, int gulps, double x, WeaponKind weapon = WeaponKind.Sabre)
    {
        Hunter.Hp = Math.Clamp(hp, 1, HunterHp);
        GulpsLeft = Math.Clamp(gulps, 0, Gulps);
        Hunter.Weapon = weapon;
        Hunter.Begin(Act.Stand, StandClip);
        Hunter.X = Math.Clamp(x, Left, Right);
        Hunter.Feet.Snap(Hunter.X, Hunter.Side);
        window = BaseParryTime;
    }

    private Seen See() => new(Hunter.X, Hunter.Side, Hunter.Speed, Hunter.Act, Hunter.Time, step);
    private static bool Facing(Fighter a, Fighter b) => (b.X - a.X) * a.Side > 0;
    private void Tell(ClashHappened what, Vector2d at, bool hunter, double much = 1) => events.Add(new ClashEvent(what, at, hunter, much));

    public void Pass(in ClashKeys keys)
    {
        events.Clear();
        Clock += Dt;
        bool switchDown = keys.SwitchWeapon && !last.SwitchWeapon;
        if (keys.Dodge && !last.Dodge) wish = (Act.Dash, 0);
        else if (keys.Strike && !last.Strike) wish = (Act.Strike, 0);
        else if (keys.Heal && !last.Heal) wish = (Act.Heal, 0);
        else if (keys.Guard && !last.Guard) wish = (Act.Guard, 0);
        else wish.Age += Dt;
        bool let = !keys.Strike;
        last = keys;
        if (freeze > 0) { freeze -= Dt; return; }

        if (switchDown && Hunter.Free && !Over)
        {
            Hunter.Weapon = Hunter.Weapon == WeaponKind.Sabre ? WeaponKind.Halberd : WeaponKind.Sabre;
            window = BaseParryTime;
            Hunter.Begin(Act.Stand, StandClip);
            Tell(ClashHappened.WeaponSwitched, Hunter.Body.Hand, true, (int)Hunter.Weapon);
        }

        MoveHunter(keys, let);
        past.Enqueue(See());
        MoveGuard(past.Dequeue());

        // nobody walks through anybody, but a dash goes through
        double leftEnd = Left, rightEnd = Right;
        Hunter.Pass(leftEnd, rightEnd);
        Guard.Pass(leftEnd, rightEnd);
        if (Hunter.Act != Act.Dash && !Over && Apart < Between)
        {
            double push = Between - Apart + 1e-6;
            int way = Hunter.X == Guard.X ? -Hunter.Side : Math.Sign(Hunter.X - Guard.X);
            // out of each other in a few steps, not in one
            push = Math.Min(push, 0.08);
            Hunter.X = Math.Clamp(Hunter.X + way * push * 0.6, Left, Right);
            Guard.X = Math.Clamp(Guard.X - way * push * 0.4, Left, Right);
        }

        Meet(Hunter, Guard);
        Meet(Guard, Hunter);

        calm += Dt;
        guardCalm += Dt;
        safe -= Dt;
        firm -= Dt;
        sinceFlinch += Dt;
        sinceDodge += Dt;
        parryAge += Dt;
        sinceParry += Dt;
        if (sinceParry > ParryChainWindow) ParryChain = 0;
        if (RallyTimer > 0 && (RallyTimer -= Dt) <= 0) RallyPool = 0;
        double glowTarget = Lost ? 0 : RallyPool > 0 ? 0.48 : 1.0;
        LanternGlow += (glowTarget - LanternGlow) * (1 - Math.Exp(-4.0 * Dt));
        if (calm > 0.7 && Hunter.Act != Act.Broken) Hunter.Shaken = Math.Max(0, Hunter.Shaken - (Hunter.Act == Act.Guard ? 14 : 30) * Dt);
        if (guardCalm > 1.6 && Guard.Act != Act.Broken) Guard.Shaken = Math.Max(0, Guard.Shaken - 8 * Dt);
    }

    // ------------------------------------------------------------------ the hunter

    private void MoveHunter(in ClashKeys keys, bool let)
    {
        var h = Hunter;
        h.Speed = Toward(h.Speed, 0, 26 * Dt);
        if (h.Act is Act.Fall) return;
        if (Won) { if (h.Act != Act.Won && h.Free) h.Begin(Act.Won, HunterMoves.Won); return; }

        if (h.Act == Act.Charge)
        {
            if (h.Time >= FullCharge && !charged) { charged = true; Tell(ClashHappened.Charged, h.Body.Tip, true); }
            if (wish is { Act: Act.Dash, Age: < Remember } || wish is { Act: Act.Guard, Age: < Remember }) { if (TryWish(keys)) return; }
            if (h.Time > MostCharge || let) Heavy();
            return;
        }
        // held down through the wind-up: it becomes the heavy blow
        if (h.Act == Act.Strike && h.Blow == FirstBlow && !wound && h.Time >= (IsHalberd ? 0.12 : 0.105))
        {
            wound = true;
            if (!let) { h.Begin(Act.Charge, ChargeClip); charged = false; return; }
        }
        if (h.Act == Act.Heal && !healed && h.Time >= HealAt)
        {
            healed = true;
            h.Hp = Math.Min(HunterHp, h.Hp + HealBy);
            Tell(ClashHappened.Healed, h.Body.Head, true);
        }
        if (h.Act == Act.Guard && !keys.Guard && h.Time > 0.10) h.Begin(Act.Stand, StandClip);
        if (h.Time >= h.Clip.Free && wish.Age < Remember && TryWish(keys)) return;
        // the beginning of a strike can still be taken back
        if (h.Act == Act.Strike && h.Time < (IsHalberd ? 0.10 : 0.08) && wish.Act is Act.Dash or Act.Guard && wish.Age < Remember && TryWish(keys)) return;
        if (h.Act is Act.Stand or Act.Guard && wish.Age < Remember && TryWish(keys)) return;
        if (h.Time >= h.Clip.Free && keys.Guard && h.Act != Act.Guard && h.Act != Act.Strike) { Raise(false); return; }
        // whoever wants to walk does not have to wait for the last bit of a movement
        if (h.Act is not (Act.Stand or Act.Guard or Act.Charge) && (h.Time >= h.Clip.Length || h.Time >= h.Clip.Free + 0.05 && keys.Walk != 0)) h.Begin(Act.Stand, StandClip);

        if (h.Act is Act.Stand or Act.Guard)
        {
            if (!Over) h.Side = Guard.X > h.X ? 1 : -1;
            if (h.Act == Act.Stand && keys.Guard && h.Time > 0.05) { Raise(false); return; }
            bool ahead = keys.Walk * h.Side > 0;
            double most = h.Act == Act.Guard ? Guarding : ahead ? Forward : Backward;
            h.Speed = Toward(h.Speed, Math.Clamp(keys.Walk, -1, 1) * most, 52 * Dt);
        }
    }

    private static double Toward(double v, double goal, double most) => v + Math.Clamp(goal - v, -most, most);

    private bool TryWish(in ClashKeys keys)
    {
        var h = Hunter;
        var want = wish.Act;
        switch (want)
        {
            case Act.Strike:
                if (h.Act is Act.Stand or Act.Guard or Act.Parry or Act.Dash or Act.Hop) h.Side = Guard.X > h.X ? 1 : -1;
                if (Ready) { h.Begin(Act.Finish, FinishBlow.Clip, FinishBlow); break; }
                if (h.Act == Act.Parry)
                {
                    wound = true;
                    step = 1;
                    h.Speed *= 0.35;
                    h.Begin(Act.Strike, RiposteBlow.Clip, RiposteBlow);
                    Tell(ClashHappened.Riposte, h.Body.Hand, true);
                    break;
                }
                // after a dash comes the thrust at once
                step = h.Act == Act.Strike && h.Blow == FirstBlow ? 2 : h.Act == Act.Strike && h.Blow == SecondBlow || h.Act == Act.Dash ? 3 : 1;
                if (h.Act == Act.Strike && h.Time > 0.50) step = 1;
                var blow = step switch { 1 => FirstBlow, 2 => SecondBlow, _ => ThirdBlow };
                wound = false;
                h.Speed *= 0.4;
                h.Begin(Act.Strike, blow.Clip, blow);
                Tell(ClashHappened.Swing, h.Body.Hand, true, step);
                break;
            case Act.Dash:
                // a third one in a row has to wait a little
                if (sinceDodge < 0.70 && dodges >= 2) return false;
                // and the second one is already less safe than the first
                dodges = sinceDodge < Winded ? dodges + 1 : 1;
                sinceDodge = 0;
                h.Side = Guard.X > h.X ? 1 : -1;
                bool ahead = keys.Walk * h.Side > 0;
                h.Speed = 0;
                h.Begin(ahead ? Act.Dash : Act.Hop, ahead ? HunterMoves.Dash : HunterMoves.Hop);
                Tell(ClashHappened.Dodged, new Vector2d(h.X, 0), true);
                break;
            case Act.Heal:
                if (GulpsLeft == 0 || h.Hp >= HunterHp) { wish.Age = 99; return false; }
                GulpsLeft--;
                healed = false;
                h.Speed = 0;
                h.Begin(Act.Heal, IsHalberd ? HalberdMoves.Heal : HunterMoves.Heal);
                break;
            case Act.Guard: Raise(true); break;
            default: return false;
        }
        wish.Age = 99;
        return true;
    }

    private void Raise(bool pressed)
    {
        // whoever hammers on the button gets a shorter moment each time
        if (pressed) { window = parryAge < 0.42 ? Math.Max(0.05, window * 0.55) : BaseParryTime; parryAge = 0; }
        Hunter.Side = Guard.X > Hunter.X ? 1 : -1;
        Hunter.Begin(Act.Guard, GuardClip);
    }

    private void Heavy()
    {
        var h = Hunter;
        bool full = h.Time >= FullCharge;
        if (full) { h.Begin(Act.Strike, HeavyBlow.Clip, HeavyBlow); Tell(ClashHappened.HeavySwing, h.Body.Hand, true); }
        else
        {
            // let go early: it is the common first blow, from where the weapon is
            var quick = IsHalberd ? FirstBlow : Short;
            h.Begin(Act.Strike, quick.Clip, quick);
            Tell(ClashHappened.Swing, h.Body.Hand, true);
        }
        wound = true;
        step = 1;
    }

    private static readonly Blow Short = HunterMoves.First with
    {
        Clip = new Clip("short",
        [
            new(0) { Hip = (-0.05, 0.79), Lean = -0.04, Bend = -0.14, Nod = 0.08, Twist = -1, Hand = (-0.42, 1.60), Blade = 2.5, Off = (0.44, 1.10), Feet = (-0.27, 0.27) },
            new(0.05) { Hip = (0.12, 0.76), Lean = 0.12, Bend = 0.12, Nod = -0.04, Twist = 0.5, Hand = (0.28, 1.34), Blade = 0.35, Off = (0.20, 1.02), Feet = (0.30, -0.22) },
            new(0.09) { Hip = (0.15, 0.73), Lean = 0.18, Bend = 0.24, Nod = -0.08, Twist = 1, Hand = (0.30, 0.98), Blade = -0.42, Off = (0.10, 0.98) },
            new(0.22) { Hip = (0.14, 0.74), Lean = 0.17, Bend = 0.22, Twist = 0.9, Hand = (0.18, 0.88), Blade = -0.66 },
            new(0.42) { Hip = (0, 0.80), Lean = 0.07, Bend = 0.05, Nod = -0.03, Twist = -0.1, Hand = (0.08, 1.02), Blade = 0.70, Off = (0.42, 0.98), Feet = (-0.27, 0.27) }
        ], (0, 0.12, 0.5)) { Active = (0.015, 0.11), Free = 0.17, Blend = 0.04 }
    };

    // ------------------------------------------------------------------ the guard

    private void MoveGuard(in Seen seen)
    {
        var g = Guard;
        g.Speed = Toward(g.Speed, 0, 20 * Dt);
        if (g.Act == Act.Fall) return;
        if (g.Act == Act.Broken && g.Time < g.Clip.Free) return;
        // when his blow has gone past he knows it himself
        if (g.Blow is { } b0 && !g.Met && !told && g.Time >= b0.Clip.Active.To)
        {
            told = true;
            if (outcome == Outcome.None) outcome = Outcome.Missed;
        }
        if (g.Blow is { Leaps: true } && !landed && g.Time >= 0.75) { landed = true; Tell(ClashHappened.Landed, new Vector2d(g.X + 1.0 * g.Side, 0), false); BreakPropsNear(g.X + 1.0 * g.Side, 1.5); }

        bool link = g.Blow is { } b && g.Time >= b.Link && g.Time < b.Clip.Free;
        var own = new Own(g.X, g.Side, g.Act, g.Time, g.Free, link, outcome, g.Hp / MaxGuardHp, Angry, Math.Min(g.X - Left, Right - g.X), g.Shaken / 100);
        var o = mind.Next(seen, own);
        outcome = Outcome.None;
        if (mind.JustLearned) Tell(ClashHappened.Learned, g.Body.Head, false, (int)(mind.LearnedHabit ?? Custom.Parries));

        bool turns = g.Act is Act.Stand or Act.Guard or Act.Tired || g.Blow is { } w && g.Time < w.Aims || g.Free || link && (o.Blow is not null || o.Hop);
        if (turns && !Lost && o.Side != 0) g.Side = o.Side;
        if (Lost) { if (g.Free && g.Act != Act.Stand) g.Begin(Act.Stand, GuardMoves.Stand); return; }

        if (o.Blow is { } blow && (g.Free || link))
        {
            landed = told = false;
            g.Speed *= 0.5;
            g.Begin(Act.Strike, blow.Clip, blow);
            if (blow.Leaps) g.Reach = Math.Clamp(o.Reach, 0.6, 3.6);
            Tell(ClashHappened.Windup, g.Body.Hand, false, blow.Clip.Active.From);
            return;
        }
        if (!g.Free && !(link && o.Hop)) return;
        if (o.Hop) { g.Speed = 0; g.Begin(Act.Hop, GuardMoves.Hop); return; }
        var (act, clip) = o.Guard ? (Act.Guard, GuardMoves.Guard) : o.Tired ? (Act.Tired, GuardMoves.Tired) : (Act.Stand, GuardMoves.Stand);
        bool ends = g.Act is not (Act.Stand or Act.Guard or Act.Tired);
        if (g.Act != act && (!ends || o.Guard || g.Time >= g.Clip.Length || g.Time > g.Clip.Free && o.Walk != 0)) g.Begin(act, clip);
        if (g.Act is Act.Stand or Act.Guard or Act.Tired)
        {
            bool ahead = o.Walk * g.Side > 0;
            double most = g.Act == Act.Tired ? 0.7 : ahead ? GuardForward : GuardBackward;
            g.Speed = Toward(g.Speed, o.Walk * most * (g.Act == Act.Guard ? 0.6 : 1), 34 * Dt);
        }
    }

    // ------------------------------------------------------------------ blows

    private void Meet(Fighter a, Fighter d)
    {
        if (a.Blow is not { } blow) return;
        bool hunter = a == Hunter;
        // the leap has its way in the air
        if (blow.Leaps && a.Time is > 0.30 and < 0.70)
            a.X = Math.Clamp(a.X + a.Side * (a.Reach - 1.25) * Dt / 0.40, Left, Right);
        if (blow == FinishBlow && a.Time < 0.24 && Apart is var far0) a.X += (far0 - 1.55) * 0.12 * a.Side;
        if (!a.Hits || a.Met || d.Act == Act.Fall) return;
        if (!hunter && a.Time - Dt < blow.Clip.Active.From)
        {
            Tell(ClashHappened.HeavySwing, a.Body.Hand, false);
            if (blow.Rams || blow == GuardMoves.Cleave || blow == GuardMoves.Round) BreakPropsNear(a.X + a.Side * 0.9, 1.25);
        }
        else if (hunter && blow.Heavy && a.Time - Dt < blow.Clip.Active.From)
            BreakPropsNear(a.X + a.Side * 1.15, 1.35);

        var body = d.Body;
        double far;
        Vector2d at;
        if (blow.Rams)
        {
            double ahead = (d.X - a.X) * a.Side;
            (far, at) = (ahead is > -0.1 and < 1.02 ? -1 : 1, body.Chest);
        }
        else
        {
            bool parries = d.Act == Act.Guard && Facing(d, a);
            (far, at) = a.Sweep(body, parries ? body.Hand : null, parries ? body.Tip : null);
        }
        if (far > 0 || !Facing(a, d) && Apart > 0.3) return;
        if (hunter) HitGuard(blow, at); else HitHunter(blow, at);
    }

    private void ReclaimFlame(double amount, Vector2d at, double extendSeconds = 0)
    {
        if (RallyPool <= 0) return;
        if (extendSeconds > 0) RallyTimer = Math.Min(RallyDuration, RallyTimer + extendSeconds);
        double take = Math.Min(RallyPool, amount);
        Hunter.Hp = Math.Min(HunterHp, Hunter.Hp + take);
        RallyPool -= take;
        if (RallyPool < 0.1) (RallyPool, RallyTimer) = (0, 0);
        LanternGlow = 1.55;
        Tell(ClashHappened.FlameReclaimed, at, true, take);
    }

    private void HitHunter(Blow blow, Vector2d at)
    {
        var (h, g) = (Hunter, Guard);
        if (Safe)
        {
            if (blow.Rams && h.Act == Act.Dash && dodges == 1 && h.Time is >= 0.04 and <= 0.16 && !g.Met && h.Side == -g.Side)
            {
                g.Met = true;
                told = true;
                outcome = Outcome.Parried;
                h.Begin(Act.Parry, HunterMoves.Deflect);
                h.Shaken = Math.Max(0, h.Shaken - 10);
                freeze = 0.10;
                Tell(ClashHappened.Deflected, at, true);
                ReclaimFlame(IsHalberd ? 9 : 7, g.Body.Chest, 0.6);
                if (!ShakeGuard(10, at)) g.Begin(Act.Turned, GuardMoves.Turned);
                TryWallSlam(at);
                return;
            }
            if (told) return;
            told = true;
            Tell(ClashHappened.Slipped, h.Body.Chest, true);
            outcome = Outcome.Slipped;
            return;
        }
        g.Met = true;
        bool faces = Facing(h, g) && h.Act is Act.Guard or Act.Held && !blow.Rams;
        if (faces && h.Act == Act.Guard && parryAge < window)
        {
            // thrown back; consecutive parries escalate pitch, sparks, and stance shock
            outcome = Outcome.Parried;
            (window, parryAge) = (BaseParryTime, 99);       // the next one may be thrown back at once
            ParryChain = sinceParry <= ParryChainWindow ? ParryChain + 1 : 1;
            sinceParry = 0;
            h.Begin(Act.Parry, HunterMoves.Parry);
            h.Shaken = Math.Max(0, h.Shaken - 12);
            freeze = 0.10;
            Tell(ClashHappened.Parried, at, true, ParryChain);
            ReclaimFlame(IsHalberd ? 6 : 4, g.Body.Chest, 0.6);
            bool goesOn = blow.Link < 90 && mind.GoesOn;
            double chainBonus = Math.Min(4, Math.Max(0, ParryChain - 1) * 2);
            if (ShakeGuard((goesOn ? 18 : 28) + chainBonus, at)) return;
            if (goesOn) g.Begin(Act.Turned, GuardMoves.Turned); else g.Begin(Act.Thrown, GuardMoves.Thrown);
            return;
        }
        calm = 0;
        if (faces)
        {
            outcome = Outcome.Held;
            ParryChain = 0;
            h.Shaken += blow.Shake;
            freeze = 0.05;
            if (h.Shaken < 100)
            {
                h.Begin(Act.Held, HunterMoves.Held);
                Tell(ClashHappened.Held, at, true);
                return;
            }
            h.Shaken = 0;
            h.Begin(Act.Broken, HunterMoves.Broken);
            Tell(ClashHappened.HunterBroke, at, false);
            return;
        }
        outcome = Outcome.Hit;
        ParryChain = 0;
        double baseDmg = h.Act is Act.Broken ? blow.Hurt * 1.25 : blow.Hurt;
        double dmg = baseDmg * 1.22;
        h.Hp -= dmg;
        freeze = blow.Stop;
        safe = 0.42;
        h.Speed = 0;
        Tell(blow.Rams ? ClashHappened.Rammed : ClashHappened.Hurt, at, false, blow.Hurt / 20.0);
        if (h.Hp <= 0 && Practice) h.Hp = HunterHp;
        if (h.Hp > 0)
        {
            if (RallyPool > 0)
            {
                // Hit again before reclaiming the loose ember: the flame is snuffed out
                RallyPool = 0;
                RallyTimer = 0;
                LanternGlow = 0.40;
            }
            else
            {
                RallyPool = Math.Min(dmg * 0.32, HunterHp - h.Hp);
                RallyTimer = RallyDuration;
                LanternGlow = 0.45;
                Tell(ClashHappened.FlameStolen, g.Body.Chest, false, RallyPool);
            }
            h.Side = g.X > h.X ? 1 : -1;
            h.Begin(Act.Hurt, HunterMoves.Hurt);
            if (blow.Rams) h.Reach = 2.2;
            return;
        }
        h.Hp = 0;
        RallyPool = 0;
        RallyTimer = 0;
        LanternGlow = 0;
        h.Begin(Act.Fall, HunterMoves.Fall);
        freeze = 0.2;
        Tell(ClashHappened.Lost, at, false);
    }

    private void HitGuard(Blow blow, Vector2d at)
    {
        var (h, g) = (Hunter, Guard);
        h.Met = true;
        if (blow == FinishBlow)
        {
            g.Shaken = 0;
            freeze = blow.Stop;
            Tell(ClashHappened.Finished, at, true);
            ReclaimFlame(16, g.Body.Chest);
            if (Damage(blow.Hurt, at)) return;
            g.Begin(Act.Pierced, GuardMoves.Pierced);
            firm = 1.2;
            TryWallSlam(at);
            return;
        }
        bool guards = g.Act is Act.Guard or Act.Held && Facing(g, h);
        if (guards && !blow.Heavy)
        {
            freeze = 0.04;
            outcome = Outcome.Guarded;
            Tell(ClashHappened.Clash, at, true);
            if (!ShakeGuard(blow.Shake * 0.6, at)) g.Begin(Act.Held, GuardMoves.Held);
            return;
        }
        freeze = blow.Stop;
        outcome = Outcome.Struck;
        Tell(blow.Heavy ? ClashHappened.HeavyHit : ClashHappened.Hit, at, true);
        double reclaim = blow.Heavy ? (IsHalberd ? 13 : 10) : blow == RiposteBlow ? (IsHalberd ? 10 : 8) : (IsHalberd ? 7 : 4);
        ReclaimFlame(reclaim, g.Body.Chest);
        if (blow.Heavy) BreakPropsNear(g.X, 1.35);
        if (Damage(guards ? blow.Hurt * 0.4 : g.Act is Act.Broken ? blow.Hurt * 1.3 : blow.Hurt, at)) return;
        bool wasBroken = g.Act == Act.Broken;
        if (wasBroken || ShakeGuard(blow.Shake, at))
        {
            if (blow.Heavy || !wasBroken) TryWallSlam(at);
            return;
        }
        if (blow.Heavy && TryWallSlam(at)) return;
        // iron does not give way for every blow: never in a blow of his own that is already coming, and not again and again
        bool own = g.Blow is { } w && g.Time < w.Clip.Active.To, early = own && g.Time < g.Blow!.Clip.Active.From - 0.10;
        if (sinceFlinch > 1.1) flinches = 0;
        if (own && !(blow.Heavy && early) || !blow.Heavy && (firm > 0 || flinches >= 3) || g.Act == Act.Pierced) return;
        flinches++;
        sinceFlinch = 0;
        if (flinches >= 3) firm = 1.3;
        // thrown back he stays open for as long as he would have been
        if (g.Act == Act.Thrown && g.Time < 0.45) return;
        g.Speed = 0;
        g.Begin(Act.Hurt, GuardMoves.Hurt);
        if (blow.Heavy) g.Reach = 2;
    }

    /// <summary>Slamming the guard into the left boiler or right stone furnace pillars deals bonus stagger and shatters nearby props.</summary>
    private bool TryWallSlam(Vector2d at)
    {
        var g = Guard;
        if (g.Act == Act.Fall) return false;
        bool leftBoiler = g.X <= Left + 1.35 && Hunter.Side < 0;
        bool rightFurnace = g.X >= Right - 1.35 && Hunter.Side > 0;
        if (!leftBoiler && !rightFurnace) return false;
        double wallKind = leftBoiler ? -1 : 1;
        Tell(ClashHappened.Slammed, at, true, wallKind);
        BreakPropsNear(g.X, 1.5);
        freeze = Math.Max(freeze, 0.12);
        if (g.Act != Act.Broken && !ShakeGuard(6, at))
        {
            g.Speed = 0;
            g.Begin(Act.Thrown, GuardMoves.Thrown);
        }
        return true;
    }

    private void BreakPropsNear(double x, double radius = 1.25)
    {
        for (int i = 0; i < props.Length; i++)
        {
            if (props[i].Broken || Math.Abs(props[i].X - x) > radius) continue;
            props[i] = props[i] with { Broken = true };
            Tell(ClashHappened.PropShattered, new Vector2d(props[i].X, 0.45), true, props[i].Id);
        }
    }

    /// <summary>Returns whether his stance has broken.</summary>
    private bool ShakeGuard(double much, Vector2d at)
    {
        guardCalm = 0;
        Guard.Shaken += much;
        if (Guard.Shaken < 100) return false;
        Guard.Shaken = 100;
        Guard.Speed = 0;
        Guard.Begin(Act.Broken, GuardMoves.Broken);
        mind.Forget();
        freeze = 0.14;
        Tell(ClashHappened.Broke, at, true);
        BreakPropsNear(Guard.X, 1.35);
        return true;
    }

    private bool Damage(double much, Vector2d at)
    {
        var g = Guard;
        g.Hp -= much;
        if (g.Hp <= 0 && Practice) g.Hp = MaxGuardHp;
        if (g.Hp <= 0)
        {
            g.Hp = 0;
            g.Speed = 0;
            g.Begin(Act.Fall, GuardMoves.Fall);
            freeze = 0.25;
            Tell(ClashHappened.Won, at, true);
            return true;
        }
        if (!Angry && g.Hp <= MaxGuardHp / 2)
        {
            Angry = true;
            Tell(ClashHappened.Angry, g.Body.Head, false);
        }
        return false;
    }
}
