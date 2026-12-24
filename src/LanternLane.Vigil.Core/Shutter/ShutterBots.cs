using g3;

namespace LanternLane.Vigil.Core.Shutter;

/// <summary>Ways of playing the shutter fight, to see which of them wins.</summary>
public enum ShutterHabit
{
    /// <summary>Watches the ghost and takes the shape that fits.</summary>
    Changes,
    /// <summary>Only cuts, and walks out of the way.</summary>
    OnlyCuts,
    /// <summary>Cuts and shades, never rings.</summary>
    NoRing,
    /// <summary>Rings and cuts, never shades.</summary>
    NoShadow,
    /// <summary>Ring, cut, cut, shadow, over and over, whatever the ghost does.</summary>
    FixedOrder,
    /// <summary>Like <see cref="Changes"/>, but throws the ring without a look at what the pillars leave of it.</summary>
    BlindToPillars
}

/// <summary>A practice player: it sees the ghost a moment late and aims a little beside.</summary>
public sealed class ShutterBot
{
    public ShutterHabit Habit { get; }
    public double Reaction { get; init; } = 0.3;
    public double Scatter { get; init; } = 0.22;

    private readonly Queue<(Vector2d Ghost, ShutterGhostState State, bool Held)> late = new();
    private ulong rng;
    private double clock, pressed, side = 1, sideFor, shade;
    private int beat;

    public ShutterBot(ShutterHabit habit, uint seed)
    {
        Habit = habit;
        rng = seed * 0xD1B54A32D192ED03UL + 7;
    }

    private double Random()
    {
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        return (rng >> 11) * (1.0 / (1UL << 53));
    }

    private Vector2d Near(Vector2d at)
    {
        double a = Random() * 2 * Math.PI, r = Scatter * Math.Sqrt(-2 * Math.Log(1 - Random() * 0.999)) * 0.8;
        return at + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
    }

    public ShutterInput Act(ShutterFight f)
    {
        clock += ShutterFight.Dt;
        pressed -= ShutterFight.Dt;
        late.Enqueue((f.Ghost, f.State, f.Held));
        while (late.Count > 1 + (int)(Reaction / ShutterFight.Dt)) late.Dequeue();
        var (ghost, state, held) = late.Peek();

        var to = ghost - f.Hunter;
        double far = to.Length;
        var way = far > 1e-6 ? to / far : new Vector2d(1, 0);
        if ((sideFor -= ShutterFight.Dt) <= 0)
        {
            sideFor = 0.5 + Random();
            side = -side;
        }
        // keeps its distance, goes round, and comes back from the walls
        var walk = way.Perp * side * 0.8 + way * Math.Clamp((far - 3.2) * 0.8, -1, 1);
        if (Math.Abs(f.Hunter.x) > ShutterFight.HalfWidth - 1.6 || Math.Abs(f.Hunter.y) > ShutterFight.HalfHeight - 1.3)
            walk = walk * 0.3 - f.Hunter.Normalized;

        bool slit = false, ring = false, shadow = false;
        var aim = ghost;
        bool ready = pressed <= 0 && f.Charging <= 0;
        void Cut()
        {
            if (!ready) return;
            aim = Near(ghost);
            slit = true;
            pressed = ShutterFight.SlitCharge + ShutterFight.SlitRest + 0.1;
        }
        void Throw(bool looks)
        {
            if (!ready || f.Oil < ShutterFight.RingOil || far > ShutterFight.RingThrow) return;
            var at = Near(ghost);
            var d = at - f.Hunter;
            if (d.Length > ShutterFight.RingThrow) at = f.Hunter + d.Normalized * ShutterFight.RingThrow;
            if (looks && f.CageOf(f.RingLight(at), at, ghost) == null) return;
            aim = at;
            ring = true;
            pressed = 0.4;
        }

        bool threat = state is ShutterGhostState.Gather or ShutterGhostState.Lunge or ShutterGhostState.Inhale;
        switch (Habit)
        {
            case ShutterHabit.Changes:
            case ShutterHabit.BlindToPillars:
                if (threat) shadow = true;
                else if (held || state == ShutterGhostState.Reel) Cut();
                else Throw(Habit == ShutterHabit.Changes);
                break;
            case ShutterHabit.OnlyCuts:
                if (threat) walk = way.Perp * side + way * -0.3;
                Cut();
                break;
            case ShutterHabit.NoRing:
                if (threat) shadow = true;
                else Cut();
                break;
            case ShutterHabit.NoShadow:
                if (threat) walk = way.Perp * side + way * -0.3;
                if (held || state == ShutterGhostState.Reel) Cut();
                else Throw(true);
                break;
            case ShutterHabit.FixedOrder:
                if (beat == 0)
                {
                    Throw(false);
                    if (ring) beat = 1;
                }
                else if (beat is 1 or 2)
                {
                    Cut();
                    if (slit) beat++;
                }
                else if (pressed <= 0)
                {
                    if (shade <= 0) shade = 1.6;
                    shadow = true;
                    if ((shade -= ShutterFight.Dt) <= 0) beat = 0;
                }
                break;
        }
        return new ShutterInput(walk, aim, slit, ring, shadow);
    }

    public static double Wins(ShutterHabit habit, int fights = 100, double reaction = 0.4, double scatter = 0.22)
    {
        int won = 0;
        Parallel.For(0, fights, i =>
        {
            var f = new ShutterFight((uint)i + 1);
            var bot = new ShutterBot(habit, (uint)i + 1) { Reaction = reaction, Scatter = scatter };
            while (!f.Over && f.Time < 120) f.Step(bot.Act(f));
            if (f.Won) Interlocked.Increment(ref won);
        });
        return (double)won / fights;
    }
}
