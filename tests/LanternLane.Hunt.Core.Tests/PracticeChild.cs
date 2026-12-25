using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Core.Tests;

/// <summary>
/// A child that takes a moment before it does what the hint bot would do at once. With keys it then walks and aims
/// exactly; with taps it has to tap (a little beside the place), open the house plan for another room, and keep a
/// finger on the ghost.
/// </summary>
internal sealed class PracticeChild(bool taps, double reactionSec, int seed) : IBotHands
{
    private enum Wish { Nothing, Walk, Listen, Trap, Use, Shine }

    private readonly TapPilot pilot = new();
    private readonly Random random = new(seed);
    private readonly Queue<(double X, double Y)> ghostSeen = new();
    private Wish doing, wanted;
    private (int Room, double X) doingAt, wantedAt;
    private double wait, fingerNoiseX, fingerNoiseY, sinceNoise;
    private (double X, double Y) shineAt;

    public VillaV2PlayerInput Do(ManorSimulation sim, VillaV2PlayerInput wish, (int Room, double X) walking)
    {
        var me = sim.Player1;
        double dt = sim.Settings.FixedDt;
        bool tug = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar && sim.GhostRoomId == me.RoomId;

        var now = wish.BeamHeld ? Wish.Shine
            : wish.TrapPressed ? Wish.Trap
            : wish.UsePressed ? Wish.Use
            : wish.MoveX != 0 || wish.UpPressed || wish.DownPressed ? Wish.Walk
            : wish.InstrumentHeld ? Wish.Listen
            : Wish.Nothing;
        var at = now == Wish.Walk ? walking : (me.RoomId, me.X);
        if (now == Wish.Shine) shineAt = (wish.AimX, wish.AimY);

        // A new wish takes a moment to reach the hand. The bot's one-step presses count as soon as they are seen.
        bool differs = now != Wish.Nothing && (now != doing || now == Wish.Walk && (at.Item1 != doingAt.Room || Math.Abs(at.Item2 - doingAt.X) > 1.5));
        if (wanted == now) wantedAt = at; // still the same wish: the hand is on its way
        else if (differs && wanted == Wish.Nothing)
        {
            wanted = now;
            wantedAt = at;
            wait = reactionSec * (0.8 + 0.4 * random.NextDouble());
            if (taps && now == Wish.Walk && at.Item1 != me.RoomId) wait += 1.5; // open the house plan first
        }
        if (wanted != Wish.Nothing && (wait -= dt) <= 0)
        {
            (doing, doingAt, wanted) = (wanted, wantedAt, Wish.Nothing);
            if (taps) Touch(sim);
        }

        // The eyes lag behind a moving ghost, and the finger or mouse is not exactly on it.
        ghostSeen.Enqueue((sim.GhostX, sim.GhostY));
        while (ghostSeen.Count > 20) ghostSeen.Dequeue();
        if ((sinceNoise += dt) > 0.6) (sinceNoise, fingerNoiseX, fingerNoiseY) = (0, random.NextDouble() - 0.5, random.NextDouble() - 0.5);
        if (tug && doing == Wish.Shine)
        {
            var seen = ghostSeen.Peek();
            shineAt = (seen.X + fingerNoiseX, seen.Y + fingerNoiseY);
        }

        if (taps)
        {
            pilot.Drag(shineAt.X, shineAt.Y);
            return pilot.Step(sim, me, dt);
        }
        switch (doing)
        {
            case Wish.Walk:
                var way = sim.SteerChildTo(me, doingAt.Room, doingAt.X, allowSecrets: true);
                if (sim.Tick % 3 != 0) way = way with { UpPressed = false, DownPressed = false, UsePressed = false };
                return way;
            case Wish.Listen: return new VillaV2PlayerInput(InstrumentHeld: true);
            case Wish.Trap: doing = Wish.Nothing; return new VillaV2PlayerInput(TrapPressed: true);
            case Wish.Use: doing = Wish.Nothing; return new VillaV2PlayerInput(UsePressed: true);
            case Wish.Shine:
                // countering the pull, like the movement, comes a moment late: only the wish that is on now counts
                return new VillaV2PlayerInput(MoveX: tug ? wish.MoveX : 0, AimX: shineAt.X, AimY: shineAt.Y, HasAim: true, BeamHeld: true);
            default: return default;
        }
    }

    private void Touch(ManorSimulation sim)
    {
        var me = sim.Player1;
        double off = random.NextDouble() - 0.5;
        pilot.Release(sim, me); // lifts the finger if it was down (a long press is no tap)
        switch (doing)
        {
            case Wish.Walk: pilot.GoTo(sim, doingAt.Room, doingAt.X + off); break;
            case Wish.Listen: if (!pilot.Listening) pilot.EarSymbol(); break;
            case Wish.Trap: pilot.TrapSymbol(sim, me); doing = Wish.Nothing; break;
            case Wish.Use:
                var lamp = sim.Lamps.Where(l => l.RoomId == me.RoomId && !l.Lit).OrderBy(l => Math.Abs(l.X - me.X)).FirstOrDefault();
                if (lamp != null) pilot.Tap(sim, me, lamp.X + off, lamp.Y);
                doing = Wish.Nothing;
                break;
            case Wish.Shine: pilot.Press(shineAt.X, shineAt.Y); break;
        }
    }
}
