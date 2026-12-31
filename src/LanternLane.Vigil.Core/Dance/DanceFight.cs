using g3;
using LanternLane.Vigil.Core.Armour;
using LanternLane.Vigil.Core.Exact;

namespace LanternLane.Vigil.Core.Dance;

/// <summary>
/// Pure 60 Hz deterministic 3D Geometric Sword Dance simulation (docs/vigil/dance-trial.md):
/// zero i-frames, zero armour stripping, exact continuous swept-mesh collision via ExactHits,
/// single-button directional 3D evades (curved slip, low duck, vault hop), physical 3D blade guard/deflect,
/// Blade-Kiss grazes, Tempo streak, and multi-plane escalating phrases.
/// </summary>
public sealed class DanceFight
{
    public const double Dt = 1.0 / 60, GuardSize = 1.22;
    public const double HunterMaxHp = 100, GuardMaxHp = 340, MaxPosture = 100;
    public const double HunterRadius = 0.32, GuardRadius = 0.42, Closest = 0.96;
    public const double Run = 4.6, OrbitSpeed = 4.8;
    public const double Remembered = 0.22;
    public const double SlipTime = 0.22, DuckTime = 0.26, HopTime = 0.28, EvadeCooldown = 0.10, ShoveCooldown = 1.05, DodgeKickCooldown = 0.45, WallSlamCooldown = 2.6;
    public const double DeflectBaseWindow = 0.20, DeflectMinWindow = 0.06, DeflectMashTime = 0.35;
    public const double GrazeClearance = 0.28, EvadeGrazeClearance = 0.62, CounterWindowDuration = 0.70, TempoDecayTime = 4.6;
    public const double Lock = 0.11, GuardReach = 2.05;

    private static readonly DanceBlow[][] Phase1Phrases =
    [
        [DanceBlow.Thrust, DanceBlow.HighBackhand],
        [DanceBlow.HighSweep, DanceBlow.LowSweep],
        [DanceBlow.LowSweep, DanceBlow.OverheadChop],
        [DanceBlow.HighSweep, DanceBlow.OverheadChop]
    ];

    private static readonly DanceBlow[][] Phase2Phrases =
    [
        [DanceBlow.Thrust, DanceBlow.HighSweep, DanceBlow.OverheadChop],
        [DanceBlow.HighSweep, DanceBlow.HighBackhand, DanceBlow.LowSweep],
        [DanceBlow.LowSweep, DanceBlow.Thrust, DanceBlow.HighBackhand],
        [DanceBlow.Thrust, DanceBlow.LowSweep, DanceBlow.OverheadChop]
    ];

    public readonly DanceFighter Hunter, Guard;
    public readonly SwiftRoom Room;
    public readonly List<DanceEvent> Events = new();

    private readonly ExactHits onHunter = new(), onGuard;
    private readonly Vector3d[] leftHand = new Vector3d[2];
    private static readonly Vector3d HunterCarries = new(-0.36, 0.20, 0.96);

    private uint rng;
    private enum Wish { None, Strike, Heavy, Evade, Shove }
    private Wish wish;
    private double wished, evadeRest, shoveRest, wallSlamRest, guardWished, guardAge = 99, deflectWindow = DeflectBaseWindow, sinceGuardRelease = 99;
    private bool guardHeldLast, queuedKick, evadedDuringStrike;
    private int lastEvadeArcDir;
    private double rest = 0.32, guardLunge, tempoTimer;
    private double knockbackSlamTimer;
    private Vector2d knockbackDir;
    private DanceBlow[] phrase = [];
    private int phraseIdx, lastPhrase = -1;
    private int comboStep;

    public bool Practice { get; init; }
    public double Time { get; private set; }
    public int Hold { get; private set; }
    public int Tempo { get; private set; }
    public double CounterWindow { get; private set; }
    public bool PhaseTwo { get; private set; }
    public int Attacks { get; private set; }
    public int Grazes { get; private set; }
    public int Deflects { get; private set; }
    public int Shoves { get; private set; }
    public int WallSlams { get; private set; }
    public double LastNearest => Guard.Nearest;
    public bool Won => Guard.State == DanceState.Down;
    public bool Lost => Hunter.State == DanceState.Down;
    public bool Over => Won || Lost;
    public bool CanFinish => Guard.State == DanceState.Staggered && Hunter.Position.Distance(Guard.Position) < 2.25;
    public Vector3d Lantern => Hunter.Body.Bones[(int)Part.HandL].Tail + new Vector3d(Hunter.Facing.x * 0.03, Hunter.Facing.y * 0.03, -0.20);

    public DanceFight(uint seed, SwiftRoom? room = null, Vector2d? hunter = null, Vector2d? guard = null)
    {
        rng = Math.Max(1, seed * 2654435761u + 1);
        Room = room ?? SwiftRoom.Hall();
        Vector2d h = hunter ?? new(9.0, 5.2), g = guard ?? new(9.0, 7.6);
        double towards = AngleOf(g - h);
        Hunter = new DanceFighter(h, towards, 1.0, HunterMaxHp) { Pose = DanceMoves.HunterRest, From = DanceMoves.HunterRest };
        Guard = new DanceFighter(g, towards + Math.PI, GuardSize, GuardMaxHp) { Pose = DanceMoves.GuardRest, From = DanceMoves.GuardRest };
        (Guard.Body.Shape, Guard.Next.Shape) = (DanceMoves.LongSword, DanceMoves.LongSword);
        onGuard = new ExactHits(Enum.GetValues<Part>().Select(p => PlateShapes.Mesh(p, ghost: false)).ToArray());
        leftHand[0] = HunterCarries;
        leftHand[1] = new(0, 0.20, 0.80);
        for (int i = 0; i < 2; i++)
            foreach (var f in new[] { Hunter, Guard }) { Stand(f); (f.Body, f.Next) = (f.Next, f.Body); }
    }

    /// <summary>Deterministic test helper to force the Guard into a specific attack plane at the current position.</summary>
    public void ForceGuardBlow(DanceBlow blow, double lunge = -1)
    {
        phrase = [blow];
        phraseIdx = 0;
        var to = Hunter.Position - Guard.Position;
        Guard.Heading = AngleOf(to);
        Enter(Guard, DanceState.Windup);
        Guard.Blow = blow;
        Guard.Data = DanceMoves.Of(blow);
        Guard.Spent = false;
        Guard.Nearest = double.MaxValue;
        guardLunge = lunge >= 0 ? lunge : Guard.Data.Lunge;
        Attacks++;
        Tell(DanceEventKind.Windup, 1, Guard.Body.BladeTip, amount: (int)blow);
    }

    private double Next()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return rng / 4294967296.0;
    }

    public void Step(DanceInput input)
    {
        Events.Clear();
        BufferWish(input);
        if (Hold > 0) { Hold--; return; }
        Time += Dt;
        CounterWindow = Math.Max(0, CounterWindow - Dt);
        if (Tempo > 0 && (tempoTimer -= Dt) <= 0) Tempo--;
        if (Tempo > 0 && tempoTimer <= 0) tempoTimer = TempoDecayTime * 0.6;
        if (Hunter.State != DanceState.Guard && Hunter.Posture > 0) Hunter.Posture = Math.Max(0, Hunter.Posture - 14 * Dt);
        if (Guard.State != DanceState.Staggered && Guard.Posture > 0) Guard.Posture = Math.Max(0, Guard.Posture - 7 * Dt);

        HunterActs(input);
        GuardActs();
        MoveBodies();
        Stand(Hunter);
        Stand(Guard);
        if (!Over)
        {
            ResolveGuardAttack();
            ResolveHunterAttack();
        }
        foreach (var f in new[] { Hunter, Guard }) (f.Body, f.Next) = (f.Next, f.Body);
    }

    private void BufferWish(in DanceInput i)
    {
        wished -= Dt;
        var w = i.Evade ? Wish.Evade : i.Shove ? Wish.Shove : i.Heavy ? Wish.Heavy : i.Strike ? Wish.Strike : Wish.None;
        if (w != Wish.None) (wish, wished) = (w, Remembered);
        else if (wished <= 0) wish = Wish.None;
        if (i.Shove && Hunter.State == DanceState.Evade) queuedKick = true;
    }

    private void Tell(DanceEventKind kind, int who, Vector3d at, Part part = Part.Chest, double amount = 0, Vector3d along = default, Vector3d swept = default) =>
        Events.Add(new(kind, who, at, part, amount, along, swept));

    private static void Enter(DanceFighter f, DanceState s)
    {
        (f.State, f.Timer, f.From) = (s, 0, f.Pose);
        if (s is not (DanceState.Windup or DanceState.Strike or DanceState.Recovery)) (f.Blow, f.Data) = (DanceBlow.None, null);
        if (s != DanceState.Evade) (f.EvadeKind, f.EvadeArcDir) = (DanceEvade.None, 0);
    }

    private static double Turned(double from, double to, double most) => from + Math.Clamp(Math.IEEERemainder(to - from, Math.PI * 2), -most, most);
    private static double AngleOf(Vector2d v) => Math.Atan2(v.y, v.x);
    private static double Smooth(double t) => t * t * (3 - 2 * t);
    private static double Share(double t, double over) => Smooth(Math.Clamp(t / Math.Max(1e-6, over), 0, 1));

    // ---------------------------------------------------------------- Hunter

    private void HunterActs(in DanceInput i)
    {
        var f = Hunter;
        f.Timer += Dt;
        evadeRest = Math.Max(0, evadeRest - Dt);
        shoveRest = Math.Max(0, shoveRest - Dt);
        wallSlamRest = Math.Max(0, wallSlamRest - Dt);
        guardWished = Math.Max(0, guardWished - Dt);
        knockbackSlamTimer = Math.Max(0, knockbackSlamTimer - Dt);
        guardAge += Dt;
        sinceGuardRelease += Dt;
        if (f.State == DanceState.Down) { f.Velocity *= 0.88; return; }

        double evadeLimit = f.EvadeKind switch
        {
            DanceEvade.SlipLeft or DanceEvade.SlipRight => SlipTime,
            DanceEvade.Hop => HopTime,
            _ => DuckTime
        };

        switch (f.State)
        {
            case DanceState.Windup when f.Timer >= f.Data!.Windup - 1e-9:
                (f.State, f.Timer, f.From) = (DanceState.Strike, 0, f.Pose);
                Tell(DanceEventKind.Swing, 0, f.Body.BladeTip, amount: f.Data.IsShove ? 3 : f.Blow == DanceBlow.Heavy ? 1 : f.Blow == DanceBlow.FlowCounter ? 2 : 0);
                break;
            case DanceState.Strike when f.Timer >= f.Data!.Strike + Dt - 1e-9:
                (f.State, f.Timer, f.From) = (DanceState.Recovery, 0, f.Pose);
                break;
            case DanceState.Recovery when f.Timer >= f.Data!.Recovery - 1e-9:
                Enter(f, DanceState.Ready);
                comboStep = 0;
                break;
            case DanceState.Evade when f.Timer >= evadeLimit - 1e-9:
                Enter(f, DanceState.Ready);
                queuedKick = false;
                evadeRest = EvadeCooldown;
                break;
            case DanceState.Deflect when f.Timer >= 0.14 - 1e-9:
                Enter(f, DanceState.Ready);
                break;
            case DanceState.Guard when !i.Guard && f.Timer >= 0.10 - 1e-9:
                Enter(f, DanceState.Ready);
                sinceGuardRelease = 0;
                break;
            case DanceState.Staggered when f.Timer >= f.ReelFor - 1e-9:
            case DanceState.Reel when f.Timer >= f.ReelFor - 1e-9:
                Enter(f, DanceState.Ready);
                queuedKick = false;
                break;
        }

        bool guardPressed = i.Guard && !guardHeldLast;
        if (guardPressed) guardWished = 0.16;
        guardHeldLast = i.Guard;

        bool free = f.State == DanceState.Ready;
        bool deflectOpen = f.State == DanceState.Deflect && f.Timer >= 0.04;
        bool evadeEnd = f.State == DanceState.Evade && f.Timer >= evadeLimit * 0.58;
        bool canStrike = free || f.State == DanceState.Guard || deflectOpen || evadeEnd
            || f.State == DanceState.Recovery && f.Timer >= (f.Blow == DanceBlow.Heavy ? 0.22 : 0.08);
        bool canShove = (free || f.State == DanceState.Guard || deflectOpen
            || f.State == DanceState.Recovery && f.Timer >= 0.06) && shoveRest <= 0;
        bool canEvade = (free || f.State == DanceState.Guard || deflectOpen
            || f.State == DanceState.Windup && f.Timer < 0.09
            || f.State == DanceState.Recovery && f.Timer >= 0.06) && evadeRest <= 0;
        bool canGuard = free || deflectOpen
            || f.State == DanceState.Windup && f.Timer < 0.10
            || f.State == DanceState.Recovery && f.Timer >= 0.06
            || evadeEnd;

        var move = i.Move.Length > 1 ? i.Move.Normalized : i.Move;
        var toGuard = Guard.Position - f.Position;
        var to = toGuard.Length > 1e-6 ? toGuard / toGuard.Length : f.Facing;
        var right = new Vector2d(to.y, -to.x);

        if (f.State == DanceState.Evade && queuedKick && f.Timer >= evadeLimit * 0.58)
        {
            var kick = f.EvadeKind switch
            {
                DanceEvade.SlipLeft or DanceEvade.SlipRight => DanceBlow.SlipKick,
                DanceEvade.Hop => DanceBlow.HopKick,
                _ => DanceBlow.DuckKick
            };
            lastEvadeArcDir = f.EvadeArcDir;
            queuedKick = false;
            wish = Wish.None;
            StartHunterShove(kick);
        }
        else if (wish == Wish.Evade && canEvade)
        {
            queuedKick = false;
            StartEvade(move, to, right);
            wish = Wish.None;
        }
        else if (wish == Wish.Shove && canShove)
        {
            lastEvadeArcDir = 0;
            StartHunterShove(DanceBlow.Shove);
            wish = Wish.None;
        }
        else if ((guardPressed || (guardWished > 0 && i.Guard)) && canGuard)
        {
            queuedKick = false;
            guardWished = 0;
            deflectWindow = sinceGuardRelease < DeflectMashTime ? Math.Max(DeflectMinWindow, deflectWindow * 0.55) : DeflectBaseWindow;
            guardAge = 0;
            Enter(f, DanceState.Guard);
            f.Heading = AngleOf(to);
        }
        else if (wish is Wish.Strike or Wish.Heavy && canStrike && !(f.State == DanceState.Evade && queuedKick))
        {
            StartHunterAttack(wish == Wish.Heavy);
            wish = Wish.None;
        }
        else if (i.Guard && free && f.Timer >= 0.04)
        {
            Enter(f, DanceState.Guard);
        }

        // Heading tracks Guard cleanly so orbit footwork feels like a tight sword dance
        double lookAt = AngleOf(to);
        double track = Math.Abs(Math.IEEERemainder(lookAt - i.Look, Math.PI * 2)) < 1.15 ? lookAt : i.Look;
        f.Heading = f.State switch
        {
            DanceState.Strike or DanceState.Reel or DanceState.Staggered => f.Heading,
            DanceState.Evade => Turned(f.Heading, lookAt, 18 * Dt),
            _ => Turned(f.Heading, track, 18 * Dt)
        };

        // Velocity / orbit footwork
        double tempoBoost = 1.0 + 0.06 * Tempo;
        if (f.State == DanceState.Evade)
        {
            switch (f.EvadeKind)
            {
                case DanceEvade.SlipLeft:
                case DanceEvade.SlipRight:
                {
                    double apart = toGuard.Length;
                    double speed = (5.2 + 0.35 * Tempo) * (1.0 - 0.50 * (f.Timer / SlipTime));
                    double inward = apart > 1.78 ? 1.85 : apart < 1.28 ? -0.6 : 0.30;
                    f.Velocity = right * (f.EvadeArcDir * speed) + to * inward;
                    break;
                }
                case DanceEvade.Hop:
                {
                    double speed = (5.0 + 0.25 * Tempo) * (1.0 - 0.45 * (f.Timer / HopTime));
                    f.Velocity = f.EvadeWay * speed;
                    break;
                }
                case DanceEvade.Duck:
                {
                    double speed = 2.0 * (1.0 - 0.85 * (f.Timer / DuckTime));
                    f.Velocity = f.EvadeWay * speed;
                    break;
                }
            }
        }
        else if (f.State == DanceState.Reel) f.Velocity *= Math.Exp(-7 * Dt);
        else if (f.State == DanceState.Staggered) f.Velocity *= Math.Exp(-9 * Dt);
        else if (f.State == DanceState.Deflect) f.Velocity *= Math.Exp(-10 * Dt);
        else
        {
            double pace = f.State switch
            {
                DanceState.Ready => Run * tempoBoost,
                DanceState.Guard => Run * 0.55,
                DanceState.Windup => Run * 0.30,
                DanceState.Recovery => Run * 0.45,
                _ => 0
            };
            // Slight tangent boost when circling close
            double tang = move.Dot(right), rad = move.Dot(to);
            var want = (right * (tang * Math.Max(pace, f.State == DanceState.Ready ? OrbitSpeed * tempoBoost : pace)) + to * (rad * pace));
            if (f.Data is { } d && f.State is DanceState.Windup or DanceState.Strike && toGuard.Length > 1.15)
                want += f.Facing * (d.Lunge / (d.Windup + d.Strike));
            f.Velocity += (want - f.Velocity) * (1 - Math.Exp(-20 * Dt));
        }
    }

    private void StartEvade(Vector2d move, Vector2d to, Vector2d right)
    {
        var f = Hunter;
        double ahead = move.Dot(to), side = move.Dot(right);
        if (Math.Abs(side) > 0.35 && Math.Abs(side) >= Math.Abs(ahead))
        {
            f.EvadeKind = side > 0 ? DanceEvade.SlipRight : DanceEvade.SlipLeft;
            f.EvadeArcDir = side > 0 ? 1 : -1;
            f.EvadeWay = right * f.EvadeArcDir;
        }
        else if (ahead > 0.45)
        {
            f.EvadeKind = DanceEvade.Hop;
            f.EvadeArcDir = 0;
            var dir = to + right * (side * 0.45);
            f.EvadeWay = dir.Length > 1e-6 ? dir.Normalized : to;
        }
        else
        {
            f.EvadeKind = DanceEvade.Duck;
            f.EvadeArcDir = 0;
            var settle = move.Length > 0.1 ? move.Normalized : -to * 0.5;
            f.EvadeWay = settle;
        }
        Enter(f, DanceState.Evade);
        Tell(DanceEventKind.Evade, 0, f.Body.Bones[0].Head, amount: (int)f.EvadeKind);
    }

    private void StartHunterAttack(bool heavy)
    {
        var f = Hunter;
        DanceBlow blow;
        if (!heavy && CanFinish)
        {
            blow = DanceBlow.Finisher;
            comboStep = 0;
        }
        else if (!heavy && CounterWindow > 0)
        {
            blow = DanceBlow.FlowCounter;
            CounterWindow = 0;
            comboStep = 1;
        }
        else if (heavy)
        {
            blow = DanceBlow.Heavy;
            comboStep = 0;
        }
        else
        {
            blow = (f.State == DanceState.Recovery && f.Blow == DanceBlow.QuickR) ? DanceBlow.QuickL
                 : (f.State == DanceState.Recovery && f.Blow == DanceBlow.QuickL) ? DanceBlow.QuickThrust
                 : DanceBlow.QuickR;
            comboStep = blow == DanceBlow.QuickR ? 1 : blow == DanceBlow.QuickL ? 2 : 0;
        }
        Enter(f, DanceState.Windup);
        f.Blow = blow;
        f.Data = DanceMoves.Of(blow);
        f.Spent = false;
        f.Heading = AngleOf(Guard.Position - f.Position);
        Tell(DanceEventKind.Windup, 0, f.Body.BladeTip, amount: blow == DanceBlow.Heavy ? 1 : blow == DanceBlow.FlowCounter ? 2 : 0);
    }

    private void StartHunterShove(DanceBlow blow)
    {
        var f = Hunter;
        Enter(f, DanceState.Windup);
        f.Blow = blow;
        f.Data = DanceMoves.Of(blow);
        f.Spent = false;
        shoveRest = blow == DanceBlow.Shove ? ShoveCooldown : DodgeKickCooldown;
        comboStep = 0;
        f.Heading = AngleOf(Guard.Position - f.Position);
        Tell(DanceEventKind.Windup, 0, f.Body.Bones[(int)Part.FootR].Tail, amount: 3);
    }

    // ---------------------------------------------------------------- Guard

    private void GuardActs()
    {
        var f = Guard;
        f.Timer += Dt;
        rest -= Dt;
        var to = Hunter.Position - f.Position;
        double apart = to.Length;
        var want = Vector2d.Zero;

        switch (f.State)
        {
            case DanceState.Down:
                f.Velocity *= 0.88;
                return;
            case DanceState.Staggered:
            case DanceState.Reel:
                if (f.Timer >= f.ReelFor - 1e-9) Enter(f, DanceState.Ready);
                break;
            case DanceState.Ready:
                f.Heading = Turned(f.Heading, AngleOf(to), 5.6 * Dt);
                if (Lost) break;
                var goal = Room.Towards(f.Position, Hunter.Position, GuardRadius + 0.1);
                var way = goal - f.Position;
                bool aligned = goal == Hunter.Position && Math.Abs(Math.IEEERemainder(AngleOf(to) - f.Heading, Math.PI * 2)) < 0.42;
                if (rest <= 0 && aligned && (apart < GuardReach + 0.20 || apart < GuardReach + 1.55 && Next() < 0.06))
                {
                    StartPhrase(apart);
                    break;
                }
                double pace = PhaseTwo ? (apart > 4.0 ? 3.5 : 2.5) : (apart > 4.0 ? 3.1 : 2.2);
                if (goal != Hunter.Position || apart > GuardReach - 0.12) want = way.Normalized * pace;
                else if (apart < 1.25) want = to.Normalized * (-0.75 * pace);
                break;
            case DanceState.Windup:
            {
                double windup = f.Data!.Windup * (PhaseTwo ? 0.90 : 1.0);
                if (f.Timer < windup - Lock) f.Heading = Turned(f.Heading, AngleOf(to), 5.2 * Dt);
                if (f.Timer >= windup - Lock)
                    want = f.Facing * (Hunter.Position.Distance(f.Position) > 1.15 ? guardLunge / (Lock + f.Data.Strike) : 0);
                if (f.Timer < windup - 1e-9) break;
                (f.State, f.Timer, f.From) = (DanceState.Strike, 0, f.Pose);
                f.Nearest = double.MaxValue;
                evadedDuringStrike = Hunter.State == DanceState.Evade;
                Tell(DanceEventKind.Swing, 1, f.Body.BladeTip, amount: (int)f.Blow);
                break;
            }
            case DanceState.Strike:
                if (Hunter.State == DanceState.Evade || Hunter.Blow is DanceBlow.SlipKick or DanceBlow.DuckKick or DanceBlow.HopKick)
                    evadedDuringStrike = true;
                want = f.Facing * (Hunter.Position.Distance(f.Position) > 1.15 ? guardLunge / (Lock + f.Data!.Strike) : 0);
                if (f.Timer < f.Data!.Strike + Dt - 1e-9) break;
                double grazeThreshold = evadedDuringStrike ? EvadeGrazeClearance : GrazeClearance;
                if (!f.Spent && f.Nearest < grazeThreshold && !Lost)
                {
                    Grazes++;
                    CounterWindow = CounterWindowDuration;
                    int oldTempo = Tempo;
                    Tempo = Math.Min(3, Tempo + 1);
                    tempoTimer = TempoDecayTime;
                    Hunter.Posture = Math.Max(0, Hunter.Posture - 12);
                    Hold = 2;
                    Tell(DanceEventKind.Graze, 0, Hunter.Body.Bones[(int)Part.Chest].Head, amount: f.Nearest);
                    if (Tempo > oldTempo) Tell(DanceEventKind.TempoUp, 0, Lantern, amount: Tempo);
                }
                (f.State, f.Timer, f.From) = (DanceState.Recovery, 0, f.Pose);
                break;
            case DanceState.Recovery:
            {
                double recScale = PhaseTwo ? 0.85 : 1.0;
                bool moreInPhrase = phraseIdx + 1 < phrase.Length;
                if (moreInPhrase && !Lost && f.Timer >= (PhaseTwo ? 0.14 : 0.18))
                {
                    phraseIdx++;
                    BeginGuardBlow(phrase[phraseIdx]);
                    break;
                }
                if (f.Timer < f.Data!.Recovery * recScale - 1e-9) break;
                Enter(f, DanceState.Ready);
                rest = PhaseTwo ? 0.18 + 0.20 * Next() : 0.30 + 0.25 * Next();
                break;
            }
        }
        double drag = knockbackSlamTimer > 0 && f.State is DanceState.Reel or DanceState.Staggered or DanceState.Ready ? 5.0 : 11.0;
        f.Velocity = f.State is DanceState.Strike || f.State == DanceState.Windup && want != Vector2d.Zero
            ? want
            : f.Velocity + (want - f.Velocity) * (1 - Math.Exp(-drag * Dt));
    }

    private void StartPhrase(double apart)
    {
        if (apart > GuardReach + 0.25 && Next() < 0.72)
        {
            phrase = PhaseTwo ? [DanceBlow.Thrust, DanceBlow.HighBackhand] : [DanceBlow.Thrust];
        }
        else
        {
            var pool = PhaseTwo ? Phase2Phrases : Phase1Phrases;
            int idx;
            do idx = (int)(Next() * pool.Length); while (idx == lastPhrase && pool.Length > 1);
            lastPhrase = idx;
            phrase = pool[idx];
        }
        phraseIdx = 0;
        BeginGuardBlow(phrase[0]);
    }

    private void BeginGuardBlow(DanceBlow blow)
    {
        Enter(Guard, DanceState.Windup);
        Guard.Blow = blow;
        Guard.Data = DanceMoves.Of(blow);
        Guard.Spent = false;
        Guard.Nearest = double.MaxValue;
        guardLunge = Guard.Data.Lunge;
        Attacks++;
        Tell(DanceEventKind.Windup, 1, Guard.Body.BladeTip, amount: (int)blow);
    }

    // ---------------------------------------------------------------- Movement & Poses

    private void MoveBodies()
    {
        foreach (var f in new[] { Hunter, Guard }) f.Position += f.Velocity * Dt;
        var d = Guard.Position - Hunter.Position;
        double near = Closest - d.Length;
        if (near > 0)
        {
            var way = d.Length > 1e-6 ? d.Normalized : new Vector2d(1, 0);
            Hunter.Position -= way * (near * 0.75);
            Guard.Position += way * (near * 0.25);
        }
        Hunter.Position = Room.Keep(Hunter.Position, HunterRadius);
        var guardBefore = Guard.Position;
        double slamSpeed = Guard.Velocity.Dot(knockbackDir);
        Guard.Position = Room.Keep(Guard.Position, GuardRadius);
        if (knockbackSlamTimer > 0 && wallSlamRest <= 0 && slamSpeed > 2.2 && !Over)
        {
            var pushed = guardBefore - Guard.Position;
            if (pushed.Length > 0.012 && pushed.Dot(knockbackDir) > 0.008)
            {
                knockbackSlamTimer = 0;
                wallSlamRest = WallSlamCooldown;
                TriggerWallSlam(Guard.Body.Bones[(int)Part.Chest].Head);
            }
        }
        d = Guard.Position - Hunter.Position;
        if (d.Length < Closest)
            Guard.Position = Room.Keep(Hunter.Position + (d.Length > 1e-6 ? d.Normalized : new Vector2d(1, 0)) * Closest, GuardRadius);
    }

    private void TriggerWallSlam(Vector3d at)
    {
        if (Guard.State == DanceState.Down) return;
        WallSlams++;
        Guard.Velocity = Vector2d.Zero;
        Guard.Hp -= 12;
        Hold = 6;
        Tell(DanceEventKind.WallSlam, 1, at, Part.Chest, 12, new Vector3d(-knockbackDir.x, -knockbackDir.y, 0));
        if (Guard.Hp <= 0)
        {
            if (Practice)
            {
                Guard.Hp = GuardMaxHp;
                Guard.Posture = 0;
                PhaseTwo = false;
            }
            else
            {
                Guard.Hp = 0;
                Enter(Guard, DanceState.Down);
                Tell(DanceEventKind.GuardDown, 1, at, Part.Chest);
                return;
            }
        }
        if (!PhaseTwo && Guard.Hp <= GuardMaxHp * 0.5)
        {
            PhaseTwo = true;
            Tell(DanceEventKind.PhaseTwo, 1, Guard.Body.Bones[(int)Part.Chest].Head);
        }
        if (Guard.State != DanceState.Staggered)
        {
            AddGuardPosture(36, at);
            if (Guard.State != DanceState.Staggered)
            {
                phrase = [];
                phraseIdx = 0;
                Enter(Guard, DanceState.Reel);
                Guard.ReelFor = 0.65;
            }
        }
    }

    private Pose PoseOf(DanceFighter f)
    {
        bool hunter = f == Hunter;
        var rested = hunter ? DanceMoves.HunterRest : DanceMoves.GuardRest;
        switch (f.State)
        {
            case DanceState.Windup:
            {
                double windup = hunter ? f.Data!.Windup : f.Data!.Windup * (PhaseTwo ? 0.90 : 1.0);
                return Pose.Mix(f.From, f.Data!.Ready, Share(f.Timer, windup * (hunter ? 0.85 : 0.72)));
            }
            case DanceState.Strike:
            {
                double u = Math.Clamp(f.Timer / f.Data!.Strike, 0, 1);
                return u < 0.5 ? Pose.Mix(f.Data.Ready, f.Data.Middle, u * 2) : Pose.Mix(f.Data.Middle, f.Data.End, u * 2 - 1);
            }
            case DanceState.Recovery:
                return Pose.Mix(f.From, rested, Smooth(Math.Clamp((f.Timer / f.Data!.Recovery - 0.30) / 0.70, 0, 1)));
            case DanceState.Evade:
            {
                if (f.EvadeKind == DanceEvade.Hop)
                {
                    double u = Math.Clamp(f.Timer / HopTime, 0, 1);
                    double arc = Math.Sin(Math.PI * u);
                    var basePose = Pose.Mix(rested, DanceMoves.HunterHop, arc);
                    return basePose with { Rise = DanceMoves.HunterHop.Rise * arc, Tuck = DanceMoves.HunterHop.Tuck * arc };
                }
                if (f.EvadeKind == DanceEvade.Duck)
                {
                    double k = Share(f.Timer, 0.055) * (1 - Smooth(Math.Clamp((f.Timer - 0.19) / 0.07, 0, 1)));
                    return Pose.Mix(rested, DanceMoves.HunterDuck, k);
                }
                var slip = f.EvadeKind == DanceEvade.SlipLeft ? DanceMoves.HunterSlipLeft : DanceMoves.HunterSlipRight;
                double sk = Share(f.Timer, 0.055) * (1 - Smooth(Math.Clamp((f.Timer - 0.15) / 0.07, 0, 1)));
                return Pose.Mix(rested, slip, sk);
            }
            case DanceState.Guard:
                return Pose.Mix(f.From, DanceMoves.HunterGuard, Share(f.Timer, 0.05));
            case DanceState.Deflect:
                return Pose.Mix(f.From, DanceMoves.HunterDeflect, Share(f.Timer, 0.04));
            case DanceState.Staggered:
                return Pose.Mix(f.From, hunter ? DanceMoves.HunterStaggered : DanceMoves.GuardStaggered, Share(f.Timer, 0.12));
            case DanceState.Reel:
                return Pose.Mix(f.From, hunter ? DanceMoves.HunterReel : DanceMoves.GuardReel, Share(f.Timer, 0.10));
            case DanceState.Down:
                return Pose.Mix(f.From, hunter ? DanceMoves.HunterDown : DanceMoves.GuardDown, Share(f.Timer, 0.45));
            default:
                return Pose.Mix(f.From, rested, Share(f.Timer, hunter ? 0.12 : 0.18));
        }
    }

    private void Stand(DanceFighter f)
    {
        bool hunter = f == Hunter;
        f.Pose = PoseOf(f);
        var pose = f.Pose;
        double speed = f.Velocity.Length, size = f.Next.Size;
        double far = (hunter ? 0.34 : 0.26) * Math.Clamp(speed / (hunter ? 3.4 : 1.8), 0.3, 1);
        bool steps = f.State is DanceState.Ready or DanceState.Recovery or DanceState.Guard;
        f.Gait += ((steps && speed > 0.25 ? 1 : 0) - f.Gait) * (1 - Math.Exp(-14 * Dt));
        double before = f.Phase;
        f.Phase += speed * Dt / (4 * far * size);
        if (f.Gait > 0.5 && Math.Floor(before * 2) != Math.Floor(f.Phase * 2))
            Tell(DanceEventKind.Step, hunter ? 0 : 1, new Vector3d(f.Position.x, f.Position.y, 0));
        f.Phase -= Math.Floor(f.Phase);

        var way = speed > 0.05 ? f.Velocity / speed : Vector2d.Zero;
        double ahead = way.Dot(f.Facing), right = way.Dot(new Vector2d(f.Facing.y, -f.Facing.x));
        for (int side = 0; side < 2; side++)
        {
            double p = f.Phase + side * 0.5;
            p -= Math.Floor(p);
            double along, up = 0;
            if (p < 0.5) along = 1 - 4 * p;
            else
            {
                double q = (p - 0.5) * 2;
                along = -1 + 2 * Smooth(q);
                up = 0.14 * Math.Sin(Math.PI * q);
            }
            var step = new Vector3d(right * along * far, ahead * along * far, up) * f.Gait;
            if (side == 0) f.Next.StepL = step; else f.Next.StepR = step;
        }
        // Physical boot-kick leg extension for Shove & Dodge-Kicks
        if (hunter && f.Data is { IsShove: true } sd && f.State is DanceState.Windup or DanceState.Strike or DanceState.Recovery)
        {
            double k = f.State == DanceState.Windup
                ? Share(f.Timer, sd.Windup) * 0.35
                : f.State == DanceState.Strike
                    ? 0.35 + 0.65 * Math.Sin(Math.PI * Math.Clamp(f.Timer / Math.Max(1e-6, sd.Strike), 0.15, 0.85))
                    : (1.0 - Share(f.Timer, sd.Recovery)) * 0.45;
            double lift = f.Blow == DanceBlow.HopKick ? 0.56 : f.Blow == DanceBlow.DuckKick ? 0.66 : f.Blow == DanceBlow.SlipKick ? 0.72 : 0.62;
            double ext = f.Blow == DanceBlow.Shove ? 0.52 : 0.68;
            if (f.Blow == DanceBlow.SlipKick && lastEvadeArcDir < 0)
                f.Next.StepL = new Vector3d(-0.18 * k, ext * k, lift * k);
            else
                f.Next.StepR = new Vector3d((f.Blow == DanceBlow.SlipKick ? 0.18 : 0.0) * k, ext * k, lift * k);
        }
        double crouch = Math.Min(1, pose.Crouch + f.Gait * (hunter ? 0.10 : 0.06));
        pose = pose with
        {
            Crouch = crouch,
            Lean = pose.Lean + 0.08 * f.Gait * ahead * Math.Min(1, speed / 3.5),
            FootL = pose.FootL * (1 - f.Gait),
            FootR = pose.FootR * (1 - f.Gait)
        };
        int who = hunter ? 0 : 1;
        var hand = hunter ? HunterLeftHand(f) : GuardLeftHand(pose);
        leftHand[who] += (hand - leftHand[who]) * (1 - Math.Exp(-(f.State is DanceState.Strike or DanceState.Deflect ? 38 : 16) * Dt));
        f.Next.Left = leftHand[who];
        f.Next.Stand(pose, f.Position, f.Heading);
    }

    private static Vector3d HunterLeftHand(DanceFighter f) => f.State switch
    {
        DanceState.Evade => new(-0.34, 0.04, f.EvadeKind == DanceEvade.Duck ? 0.78 : 0.96),
        DanceState.Guard => new(-0.28, 0.24, 1.04),
        DanceState.Deflect => new(-0.34, 0.18, 1.08),
        DanceState.Reel => new(-0.42, 0.04, 0.92),
        DanceState.Down => new(-0.36, 0.25, 0.62),
        DanceState.Strike when f.Blow == DanceBlow.Shove => new(-0.12, 0.56, 1.08),
        DanceState.Windup or DanceState.Strike => new(-0.38, 0.08, 0.98),
        _ => HunterCarries
    };

    private Vector3d GuardLeftHand(in Pose pose) =>
        Guard.State is DanceState.Reel or DanceState.Staggered or DanceState.Down
            ? new(-0.32, 0.20, 0.72)
            : pose.Hand - pose.Blade * 0.13;

    // ---------------------------------------------------------------- Exact 3D Collision

    private void ResolveGuardAttack()
    {
        var g = Guard;
        if (g.State != DanceState.Strike || g.Spent) return;

        var to = (Hunter.Position - g.Position).Normalized;
        bool hunterGuarding = Hunter.State == DanceState.Guard;
        bool facingGuard = Hunter.Facing.Dot(-to) > 0.35;

        // 1. Physical 3D blade clash check (or frontal guard intercept when tip enters close guard arc)
        Vector3d? clashPoint = null;
        if (hunterGuarding && facingGuard)
        {
            if (ExactHits.Clash(g.Body, g.Next, Hunter.Body, Hunter.Next) is { } cl)
                clashPoint = cl.Point;
            else if (g.Next.BladeTip.xy.Distance(Hunter.Position) < 1.25 && onHunter.Blow(g.Body, g.Next, Hunter.Body, Hunter.Next) is { } hb)
                clashPoint = hb.Point;
        }

        if (clashPoint is { } cp)
        {
            g.Spent = true;
            if (guardAge <= deflectWindow)
            {
                // Timed 3D blade deflection!
                Deflects++;
                deflectWindow = DeflectBaseWindow;
                sinceGuardRelease = 99;
                Enter(Hunter, DanceState.Deflect);
                CounterWindow = CounterWindowDuration;
                int oldTempo = Tempo;
                Tempo = Math.Min(3, Tempo + 1);
                tempoTimer = TempoDecayTime;
                Hunter.Posture = Math.Max(0, Hunter.Posture - 15);
                Hold = 4;
                Tell(DanceEventKind.Deflected, 0, cp, amount: Tempo);
                if (Tempo > oldTempo) Tell(DanceEventKind.TempoUp, 0, Lantern, amount: Tempo);
                AddGuardPosture(24, cp);
            }
            else
            {
                // Held block (chip damage + posture loss so holding forever is dangerous)
                Hold = 3;
                double chip = g.Data!.Heavy ? 6 : 3;
                Hunter.Hp = Math.Max(Practice ? 1 : 0, Hunter.Hp - chip);
                Hunter.Posture += g.Data!.Posture;
                Hunter.Velocity = to * 3.2;
                if (Hunter.Hp <= 0)
                {
                    Enter(Hunter, DanceState.Down);
                    Tell(DanceEventKind.HunterDown, 0, cp);
                }
                else if (Hunter.Posture >= MaxPosture)
                {
                    Hunter.Posture = 0;
                    Enter(Hunter, DanceState.Staggered);
                    Hunter.ReelFor = 1.15;
                    Tempo = 0;
                    CounterWindow = 0;
                    Tell(DanceEventKind.GuardBroken, 0, cp);
                }
                else
                {
                    Tell(DanceEventKind.GuardClash, 0, cp);
                }
            }
            return;
        }

        // 2. True continuous swept-mesh collision against Hunter's posed 3D body (zero i-frames!)
        if (onHunter.Blow(g.Body, g.Next, Hunter.Body, Hunter.Next) is { } hit)
        {
            g.Spent = true;
            Vector3d a = Vector3d.Lerp(g.Body.BladeBase, g.Next.BladeBase, hit.Time), b = Vector3d.Lerp(g.Body.BladeTip, g.Next.BladeTip, hit.Time);
            double u = Math.Clamp((hit.Point - a).Dot(b - a) / Math.Max(1e-9, (b - a).LengthSquared), 0, 1);
            Vector3d along = (b - a).Normalized, swept = g.Next.Blade(u) - g.Body.Blade(u);
            swept = swept.Length > 1e-6 ? swept.Normalized : new Vector3d(g.Facing.x, g.Facing.y, 0);

            double dmg = g.Data!.Damage;
            Hunter.Hp -= dmg;
            if (Hunter.Hp <= 0 && Practice) Hunter.Hp = 1;
            Tempo = 0;
            CounterWindow = 0;
            Hold = 4;
            Hunter.Velocity = (g.Facing * 0.7 + swept.xy * 0.3) * 4.0;
            Tell(DanceEventKind.HunterHurt, 0, hit.Point, hit.Part, dmg, along, swept);
            if (Hunter.Hp > 0)
            {
                Enter(Hunter, DanceState.Reel);
                Hunter.ReelFor = 0.30;
            }
            else
            {
                Hunter.Hp = 0;
                Enter(Hunter, DanceState.Down);
                Tell(DanceEventKind.HunterDown, 0, hit.Point);
            }
            return;
        }

        // 3. Exact 3D near-miss clearance tracking for Blade-Kiss (Graze)
        g.Nearest = Math.Min(g.Nearest, ExactHits.Clearance(g.Body, g.Next, Hunter.Body, Hunter.Next, 1));

        // 4. Stone pillars stop the blade
        if (Room.Stone(g.Next.BladeBase.xy, g.Next.BladeTip.xy) is { } far)
        {
            g.Spent = true;
            Enter(g, DanceState.Recovery);
            Tell(DanceEventKind.Stone, 1, Vector3d.Lerp(g.Next.BladeBase, g.Next.BladeTip, far));
        }
    }

    private void ResolveHunterAttack()
    {
        var h = Hunter;
        if (h.State != DanceState.Strike || h.Spent) return;

        if (h.Data!.IsShove)
        {
            ResolveHunterShove();
            return;
        }

        if (onGuard.Blow(h.Body, h.Next, Guard.Body, Guard.Next) is { } hit)
        {
            h.Spent = true;
            Vector3d a = Vector3d.Lerp(h.Body.BladeBase, h.Next.BladeBase, hit.Time), b = Vector3d.Lerp(h.Body.BladeTip, h.Next.BladeTip, hit.Time);
            double u = Math.Clamp((hit.Point - a).Dot(b - a) / Math.Max(1e-9, (b - a).LengthSquared), 0, 1);
            Vector3d along = (b - a).Normalized, swept = h.Next.Blade(u) - h.Body.Blade(u);
            swept = swept.Length > 1e-6 ? swept.Normalized : new Vector3d(h.Facing.x, h.Facing.y, 0);

            bool isFinisher = h.Blow == DanceBlow.Finisher;
            bool isFlow = h.Blow == DanceBlow.FlowCounter;
            bool isHeavy = h.Data!.Heavy;
            double dmg = h.Data.Damage * (isFlow ? 1.0 + 0.12 * Tempo : 1.0 + 0.05 * Tempo);
            double posture = isFinisher ? 0 : h.Data.Posture * (1.0 + 0.08 * Tempo);

            Guard.Hp -= dmg;
            Hold = isFinisher ? 8 : isHeavy ? 5 : 3;
            var kind = isFinisher ? DanceEventKind.FinisherHit : isHeavy ? DanceEventKind.HeavyHit : DanceEventKind.Hit;
            Tell(kind, 1, hit.Point, hit.Part, dmg, along, swept);

            if (Guard.Hp <= 0)
            {
                if (Practice)
                {
                    Guard.Hp = GuardMaxHp;
                    Guard.Posture = 0;
                    PhaseTwo = false;
                }
                else
                {
                    Guard.Hp = 0;
                    Enter(Guard, DanceState.Down);
                    Tell(DanceEventKind.GuardDown, 1, hit.Point, hit.Part);
                    return;
                }
            }

            if (!PhaseTwo && Guard.Hp <= GuardMaxHp * 0.5)
            {
                PhaseTwo = true;
                Tell(DanceEventKind.PhaseTwo, 1, Guard.Body.Bones[(int)Part.Chest].Head);
            }

            if (isFinisher)
            {
                Guard.Posture = 0;
                Enter(Guard, DanceState.Reel);
                Guard.ReelFor = 0.72;
                rest = 0.45;
            }
            else if (Guard.State != DanceState.Staggered)
            {
                AddGuardPosture(posture, hit.Point);
            }
            return;
        }

        if (Room.Stone(h.Next.BladeBase.xy, h.Next.BladeTip.xy) is { } far)
        {
            h.Spent = true;
            Enter(h, DanceState.Recovery);
            Tell(DanceEventKind.Stone, 0, Vector3d.Lerp(h.Next.BladeBase, h.Next.BladeTip, far));
        }
    }

    private void ResolveHunterShove()
    {
        var h = Hunter;
        var g = Guard;
        var toVec = g.Position - h.Position;
        double apart = toVec.Length;
        var to = apart > 1e-6 ? toVec / apart : h.Facing;

        // Physical contact check using the kicking boot / shoving palm against Guard's torso
        bool useLeftFoot = h.Blow == DanceBlow.SlipKick && lastEvadeArcDir < 0;
        var limb = h.Blow == DanceBlow.Shove ? h.Next.Bones[(int)Part.HandL].Tail : h.Next.Bones[(int)(useLeftFoot ? Part.FootL : Part.FootR)].Tail;
        var chest = g.Next.Bones[(int)Part.Chest].Head;
        var belly = g.Next.Bones[(int)Part.Belly].Head;
        double limbDist = Math.Min(limb.Distance(chest), limb.Distance(belly));
        double maxReach = h.Blow == DanceBlow.Shove ? 1.72 : 1.98;
        bool facing = h.Facing.Dot(to) > 0.35;
        if (!facing || (limbDist > 0.78 && apart > maxReach)) return;
        if (apart > maxReach + 0.15) return;

        h.Spent = true;
        Shoves++;
        bool isDodgeKick = h.Blow != DanceBlow.Shove;
        bool bonusFlow = isDodgeKick && CounterWindow > 0;
        double dmg = h.Data!.Damage * (1.0 + 0.05 * Tempo);
        double posture = h.Data.Posture + (bonusFlow ? 8 : 0);

        // Direction: SlipKick pushes angled along the spin tangent so players can steer Guard into pillars
        var right = new Vector2d(to.y, -to.x);
        var pushDir = h.Blow == DanceBlow.SlipKick
            ? (to + right * (-lastEvadeArcDir * 0.48)).Normalized
            : to;

        g.Hp -= dmg;
        knockbackDir = pushDir;
        knockbackSlamTimer = 0.46;
        g.Velocity = pushDir * h.Data.Knockback;
        if (isDodgeKick) CounterWindow = Math.Max(CounterWindow, 0.50);
        Hold = isDodgeKick ? 5 : 3;

        var contact = Vector3d.Lerp(limb, belly, 0.5);
        Tell(DanceEventKind.ShoveHit, 1, contact, Part.Belly, dmg, new Vector3d(pushDir.x, pushDir.y, 0));

        if (g.Hp <= 0)
        {
            if (Practice)
            {
                g.Hp = GuardMaxHp;
                g.Posture = 0;
                PhaseTwo = false;
            }
            else
            {
                g.Hp = 0;
                Enter(g, DanceState.Down);
                Tell(DanceEventKind.GuardDown, 1, contact, Part.Belly);
                return;
            }
        }

        if (!PhaseTwo && g.Hp <= GuardMaxHp * 0.5)
        {
            PhaseTwo = true;
            Tell(DanceEventKind.PhaseTwo, 1, g.Body.Bones[(int)Part.Chest].Head);
        }

        // Interrupt open / recovering / early windup states, NOT committed late swings or active strikes
        bool earlyWindup = g.State == DanceState.Windup && g.Timer < g.Data!.Windup * (PhaseTwo ? 0.90 : 1.0) * 0.35;
        bool interruptible = g.State is DanceState.Ready or DanceState.Recovery || earlyWindup;
        if (g.State != DanceState.Staggered)
        {
            AddGuardPosture(posture, contact);
            if (g.State != DanceState.Staggered && interruptible)
            {
                phrase = [];
                phraseIdx = 0;
                Enter(g, DanceState.Reel);
                g.ReelFor = isDodgeKick ? 0.44 : 0.32;
            }
        }
    }

    private void AddGuardPosture(double much, Vector3d at)
    {
        if (Guard.State is DanceState.Down or DanceState.Staggered) return;
        Guard.Posture += much;
        if (Guard.Posture < MaxPosture) return;
        Guard.Posture = MaxPosture;
        phrase = [];
        phraseIdx = 0;
        Enter(Guard, DanceState.Staggered);
        Guard.ReelFor = 1.45;
        Hold = 6;
        Tell(DanceEventKind.PostureBreak, 1, at);
    }
}
