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
    BlindToPillars,
    /// <summary>Like <see cref="Changes"/>, but never looks for a way over a mirror.</summary>
    NoMirror,
    /// <summary>Like <see cref="Changes"/>, but only shades a ball and never turns one back.</summary>
    NoParry
}

/// <summary>A practice player: it sees the ghost a moment late and aims a little beside.</summary>
public sealed class ShutterBot
{
    public ShutterHabit Habit { get; }
    public double Reaction { get; init; } = 0.3;
    public double Scatter { get; init; } = 0.22;

    private readonly Queue<(Vector2d Ghost, ShutterGhostState State, bool Held)> late = new();
    private ulong rng;
    private Vector2d stoodAt;
    private double still, clock, pressed, side = 1, sideFor, shade;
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

        still = (ghost - stoodAt).Length < 1e-9 && state == ShutterGhostState.Drift ? still + ShutterFight.Dt : 0;
        stoodAt = ghost;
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

        bool mirrors = f.Shines && Habit is (ShutterHabit.Changes or ShutterHabit.BlindToPillars or ShutterHabit.NoParry);
        bool parries = Habit is ShutterHabit.Changes or ShutterHabit.BlindToPillars or ShutterHabit.NoMirror;
        bool shades = Habit is ShutterHabit.Changes or ShutterHabit.BlindToPillars or ShutterHabit.NoMirror or ShutterHabit.NoParry or ShutterHabit.NoRing;

        // the nearest ball on its way in, seen a moment late like everything else
        ShutterBall? coming = null;
        foreach (var b in f.Balls)
            if (!b.Turned && b.Age > Reaction && (coming == null || (b.At - f.Hunter).Length < (coming.At - f.Hunter).Length)) coming = b;
        bool plant = false;
        if (coming != null && Habit != ShutterHabit.FixedOrder)
        {
            double gap = (coming.At - f.Hunter).Length;
            if (parries && f.Charging <= 0 && gap > 1.25)
            {
                // back at the ghost if the ball lies on that line, else just back the way it came
                var line = (ghost - f.Hunter).Normalized;
                // where the ball will be when the slit burns
                var then = coming.At + coming.Velocity * ShutterFight.SlitCharge;
                var at = then - f.Hunter;
                aim = Math.Abs(line.DotPerp(at)) < 0.25 ? Near(ghost) : then;
                slit = true;
                pressed = ShutterFight.SlitCharge + ShutterFight.SlitRest + 0.1;
                return new ShutterInput(walk, aim, slit, false, false);
            }
            if (gap < 1.8 && !(parries && f.Charging > 0))
            {
                if (shades) return new ShutterInput(walk, coming.At, false, false, true);
                walk = coming.Velocity.Normalized.Perp * side;
            }
        }
        // over a mirror: the ghost does not see that light coming
        if (mirrors && ready && !held && state is ShutterGhostState.Drift or ShutterGhostState.Hurl && Bank(f, ghost) is { } bank)
        {
            aim = Near(bank);
            pressed = ShutterFight.SlitCharge + ShutterFight.SlitRest + 0.1;
            return new ShutterInput(walk, aim, true, false, false);
        }
        // the blade stays where it was planted, in the middle of the room
        if (mirrors && f.Blade == null && ready && !threat0(state) && Math.Abs(f.Hunter.x) < 3 && Math.Abs(f.Hunter.y) < 2.5 && state == ShutterGhostState.Drift)
        {
            plant = true;
            // across the way to the ghost, so that light off it goes sideways
            aim = f.Hunter + new Vector2d(way.x - way.y, way.x + way.y);
        }

        bool threat = state is ShutterGhostState.Gather or ShutterGhostState.Lunge or ShutterGhostState.Inhale;
        switch (Habit)
        {
            case ShutterHabit.Changes:
            case ShutterHabit.BlindToPillars:
            case ShutterHabit.NoMirror:
            case ShutterHabit.NoParry:
                if (threat) shadow = true;
                // a ghost that only stands there needs no ring
                else if (held || state == ShutterGhostState.Reel || (still > 1.5 && !f.Throws)) Cut();
                else Throw(Habit != ShutterHabit.BlindToPillars);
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
        return new ShutterInput(walk, aim, slit, ring, shadow, plant);
    }

    private static bool threat0(ShutterGhostState state) => state is ShutterGhostState.Gather or ShutterGhostState.Lunge or ShutterGhostState.Inhale;

    /// <summary>A place to aim at so that the slit reaches the ghost only after a mirror; null when there is none.</summary>
    private static Vector2d? Bank(ShutterFight f, Vector2d ghost)
    {
        // places worth aiming at: along the flat mirrors, on the near side of the copper, and the water
        var spots = f.Mirrors().SelectMany(m => Enumerable.Range(1, 7).Select(i => m.P0 + (m.P1 - m.P0) * (i / 8.0)))
            .Concat(f.Coppers.SelectMany(c => Enumerable.Range(-3, 7).Select(i => c.At + (f.Hunter - c.At).Normalized.Perp * (c.Radius * i / 4.0))));
        if (new Segment2d(f.Hunter, f.Puddle.Vertices[0]).Length < 6 && f.Puddle.DistanceSquared(ghost) < 0.1 || f.Puddle.Contains(ghost))
        {
            var water = ShutterFight.Middle(f.Puddle);
            var line = f.Trace(f.Hunter, (water - f.Hunter).Normalized)[0];
            if (new Segment2d(line.From, line.To).DistanceSquared(water) < 0.3) return water;
        }
            foreach (var spot in spots)
            {
                var d = spot - f.Hunter;
                if (d.Length < 0.3) continue;
                var legs = f.Trace(f.Hunter, d.Normalized);
                if (legs.Count < 2) continue;
                if (new Segment2d(legs[0].From, legs[0].To).DistanceSquared(ghost) < Math.Pow(f.Reach + 0.1, 2)) continue;
                for (int k = 1; k < legs.Count; k++)
                    if (new Segment2d(legs[k].From, legs[k].To).DistanceSquared(ghost) < Math.Pow(f.Reach * 0.75, 2)) return spot;
            }
        return null;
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
