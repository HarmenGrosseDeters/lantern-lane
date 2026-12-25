namespace LanternLane.Hunt.Core;

/// <summary>
/// The second way to play: tap where the figure shall go, tap a thing to use it, hold the finger to shine.
/// Turns taps into the same intentions the keys give, so the rules do not know which way somebody plays.
/// Needs one button only. Uses nothing a player cannot see.
/// </summary>
public sealed class TapPilot
{
    /// <summary>A press this long lights the lantern beam; a shorter one is a tap.</summary>
    public const double HoldSec = 0.25;
    /// <summary>While the ghost hangs on the light rope, a finger this close to it holds it.</summary>
    public const double TugAimAssist = 2.5;

    private const double GiveUpSec = 4.0;
    private const double ToyTapX = 0.9, ToyTapY = 1.0;

    private enum Kind { None, Walk, Door, Link, Use, Trap, Poke }

    private Kind kind;
    private int room, linkId;
    private int lampId = -1;
    private double goalX;
    private bool pressed;
    private double pressedSec, fingerX, fingerY;
    private double stuckSec, lastX;
    private int lastRoom;

    public bool Listening { get; private set; }
    public bool Shining => pressed && pressedSec >= HoldSec;
    /// <summary>Where the figure is going, for a mark on the floor.</summary>
    public (int Room, double X)? Goal => kind == Kind.None ? null : (room, goalX);
    /// <summary>The way out that is chosen; <c>Waiting</c>: for a second tap on it.</summary>
    public (int Room, int Link, bool Waiting)? Door => kind is Kind.Door or Kind.Link ? (room, linkId, kind == Kind.Door) : null;

    public void Reset()
    {
        kind = Kind.None;
        pressed = Listening = false;
    }

    public void Press(double x, double y)
    {
        pressed = true;
        pressedSec = 0;
        (fingerX, fingerY) = (x, y);
    }

    public void Drag(double x, double y)
    {
        if (pressed) (fingerX, fingerY) = (x, y);
    }

    /// <summary>A short press that ends is a tap on that place.</summary>
    public void Release(ManorSimulation sim, ManorChildState me)
    {
        if (!pressed) return;
        pressed = false;
        if (pressedSec < HoldSec) Tap(sim, me, fingerX, fingerY);
    }

    /// <summary>
    /// What was tapped in the child's room, first the small things, then doors and stairs, else the floor.
    /// Only two taps on the same door or stair lead out of the room: the first walks there, the second goes through,
    /// at any time later (a double tap does both at once).
    /// </summary>
    public void Tap(ManorSimulation sim, ManorChildState me, double x, double y)
    {
        Listening = false;
        var layout = sim.Layout;
        var here = sim.Rooms[me.RoomId];

        if (!sim.CollectedStars[me.RoomId] && Math.Abs(x - here.StarX) <= 1.0 && Math.Abs(y - here.StarY) <= 1.0)
        {
            Start(Kind.Walk, me.RoomId, here.StarX); // walking under a star picks it up
            return;
        }
        foreach (var l in sim.Lamps)
            if (l.RoomId == me.RoomId && !l.Lit && Math.Abs(x - l.X) <= 1.0 && Math.Abs(y - l.Y) <= 1.2) { Start(Kind.Use, me.RoomId, LampStand(sim, me, l)); lampId = l.Id; return; } // high up: first, so a gift below does not take the tap
        // Something to poke, hit closely: before the gift, the lever and the signs of doors, some of which hang over it.
        // A tap on it only pokes. A set trap on the floor goes first.
        if (!(y <= 2.5 && sim.Spots.Any(s => s.RoomId == me.RoomId && s.HasTrap && Math.Abs(x - s.X) <= 1.2)))
            for (int i = 0; i < sim.ToyCount; i++)
                if (sim.Toy(i) is { } toy && toy.Room == me.RoomId && Math.Abs(x - toy.X) <= ToyTapX && Math.Abs(y - toy.Y) <= ToyTapY)
                {
                    Start(Kind.Poke, me.RoomId, toy.X);
                    return;
                }
        if (me.RoomId == layout.BelfryGiftRoomId)
        {
            if (sim.BelfryTrapWaiting && Math.Abs(x - layout.BelfryRewardTrapX) <= 1.2) { Start(Kind.Use, me.RoomId, layout.BelfryRewardTrapX); return; }
            if (Math.Abs(x - layout.BelfryGiftX) <= 1.4) { Start(Kind.Use, me.RoomId, layout.BelfryGiftX); return; }
        }
        if (me.RoomId == layout.BelfryLeverRoomId && sim.IsRoomOpenThisNight(layout.BelfryGiftRoomId) && !sim.BelfryGateBolted
            && Math.Abs(x - layout.BelfryLeverX) <= 1.2) { Start(Kind.Use, me.RoomId, layout.BelfryLeverX); return; }

        // Doors, stairs and the like; where two share a place (the dumbwaiter), the height of the tap decides.
        ManorLinkState? best = null;
        double bestScore = double.MaxValue;
        foreach (var l in sim.Links)
        {
            if (l.Kind == "SecretPassage" && !l.IsOpen && Math.Abs(me.X - l.EndpointX(me.RoomId)) > 2.2) continue; // not seen yet
            if (!l.ConnectsRoom(me.RoomId) || !sim.IsRoomOpenThisNight(l.OtherRoom(me.RoomId))) continue;
            if (l.Kind == "Trapdoor" && !l.IsOpen && me.RoomId != l.RoomA) continue; // nothing to see from below
            if (!DoorPlaces.Holds(layout, l, me.RoomId, x, y)) continue;
            double dx = Math.Abs(x - l.EndpointX(me.RoomId));
            bool goesUp = sim.Rooms[l.OtherRoom(me.RoomId)].FloorLevel > here.FloorLevel;
            double score = dx + (goesUp == y > 2.5 ? 0.0 : 0.5);
            if (score < bestScore) (best, bestScore) = (l, score);
        }
        double door = best == null ? double.MaxValue : Math.Abs(x - best.EndpointX(me.RoomId));
        foreach (var spot in sim.Spots)
            if (spot.RoomId == me.RoomId && spot.HasTrap && Math.Abs(x - spot.X) <= Math.Min(1.2, door) && y <= 2.5)
            {
                Start(Kind.Trap, me.RoomId, spot.X);
                return;
            }
        if (best != null)
        {
            bool again = kind is Kind.Door or Kind.Link && room == me.RoomId && linkId == best.Id;
            linkId = best.Id;
            // opening a secret, a hatch or the gate does not leave the room: one tap is enough for that
            again |= best.Kind is "SecretPassage" or "Trapdoor" or "BelfryGate" && !best.IsOpen;
            // waiting before the door, a little away from the side walls: walking into an open one would go through
            Start(again ? Kind.Link : Kind.Door, me.RoomId, again ? best.EndpointX(me.RoomId) : Math.Clamp(best.EndpointX(me.RoomId), 2.0, layout.RoomWidth - 2.0));
            return;
        }

        Start(Kind.Walk, me.RoomId, Math.Clamp(x, 2.0, layout.RoomWidth - 2.0));
    }

    /// <summary>Where to stand so that "use" means this lamp and not a door or a loose shelf beside it.</summary>
    private static double LampStand(ManorSimulation sim, ManorChildState me, ManorLampState lamp)
    {
        var probe = new ManorChildState { RoomId = me.RoomId };
        double first = me.X < lamp.X ? -1.0 : 1.0; // the side the child comes from
        foreach (double off in new[] { 0.0, 1.0, 1.6, 2.2 })
            foreach (double side in new[] { first, -first })
            {
                double x = Math.Clamp(lamp.X + side * off, 1.8, sim.Layout.RoomWidth - 1.8);
                // the figure stops within half a step of the place: all of that must mean the lamp
                if (new[] { x - 0.5, x, x + 0.5 }.All(at => { probe.X = at; return sim.BuildPrompts(probe).Any(p => p.TextDe == "Lampe anzünden"); }))
                    return x;
            }
        return lamp.X;
    }

    /// <summary>A tap on a room of the house plan: walk there.</summary>
    public void GoTo(ManorSimulation sim, int targetRoom, double x)
    {
        Listening = false;
        if (!sim.IsRoomOpenThisNight(targetRoom)) return;
        Start(Kind.Walk, targetRoom, Math.Clamp(x, 1.8, sim.Layout.RoomWidth - 1.8));
    }

    /// <summary>The trap symbol: to the nearest hiding place of this room, then set or pick up the trap there.</summary>
    public void TrapSymbol(ManorSimulation sim, ManorChildState me)
    {
        Listening = false;
        double x = me.X, nearest = double.MaxValue;
        foreach (var s in sim.Spots)
            if (s.RoomId == me.RoomId && Math.Abs(me.X - s.X) < nearest) (nearest, x) = (Math.Abs(me.X - s.X), s.X);
        Start(Kind.Trap, me.RoomId, x);
    }

    /// <summary>The ear symbol: stand and listen until the next tap.</summary>
    public void EarSymbol()
    {
        Listening = !Listening;
        kind = Kind.None;
    }

    private void Start(Kind what, int targetRoom, double x)
    {
        (kind, room, goalX) = (what, targetRoom, x);
        stuckSec = 0;
        lastRoom = -1;
        lampId = -1;
    }

    private static VillaV2PlayerInput Through(ManorSimulation sim, ManorChildState me, ManorLinkState link)
    {
        double end = link.EndpointX(me.RoomId), half = sim.Layout.RoomWidth * 0.5;
        // A door in a side wall is walked into, as with the keys: it swings open, no "up" can take the lift next to it,
        // and no "use" is repeated while the picture of the other PC is still on its way.
        if (link.Kind == "SideDoor" && (end > half ? me.X >= end - 1.25 : me.X <= end + 1.25))
            return new VillaV2PlayerInput(MoveX: Math.Sign(end - half));
        return sim.SteerThroughLink(me, link);
    }

    /// <summary>The intentions of this step.</summary>
    public VillaV2PlayerInput Step(ManorSimulation sim, ManorChildState me, double dt)
    {
        if (pressed)
        {
            pressedSec += dt;
            if (Shining)
            {
                kind = Kind.None; // the figure stands still while it shines
                Listening = false;
                double ax = fingerX, ay = fingerY;
                if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar && sim.GhostRoomId == me.RoomId
                    && Math.Abs(ax - sim.GhostX) <= TugAimAssist && Math.Abs(ay - sim.GhostY) <= TugAimAssist)
                    (ax, ay) = (sim.GhostX, sim.GhostY);
                return new VillaV2PlayerInput(AimX: ax, AimY: ay, HasAim: true, BeamHeld: true);
            }
            return default; // it may become a long press: wait
        }
        if (Listening) return new VillaV2PlayerInput(InstrumentHeld: true);
        if (kind == Kind.None) return default;
        if (kind == Kind.Door)
        {
            if (me.RoomId != room) { kind = Kind.None; return default; }
            double to = goalX - me.X;
            return Math.Abs(to) > 0.45 ? new VillaV2PlayerInput(MoveX: Math.Sign(to)) : default;
        }

        // A goal that cannot be reached must not hold the figure for ever.
        if (me.RoomId != lastRoom || Math.Abs(me.X - lastX) > 0.05) (stuckSec, lastRoom, lastX) = (0, me.RoomId, me.X);
        else if ((stuckSec += dt) > GiveUpSec) { kind = Kind.None; return default; }

        if (kind == Kind.Link)
        {
            var link = sim.Links[linkId];
            if (me.RoomId != room) { kind = Kind.None; return default; } // through
            if (Math.Abs(link.EndpointX(me.RoomId) - me.X) <= 1.25 && (link.Kind is "SecretPassage" or "Trapdoor" or "BelfryGate") && !link.IsOpen)
            {
                kind = Kind.Door; // one "use": it slides, unlatches, or the partner is sent to the lever; then tap again
                goalX = me.X;
                return new VillaV2PlayerInput(UsePressed: true);
            }
            return Through(sim, me, link);
        }

        if (me.RoomId != room)
        {
            var next = sim.FirstLinkTowards(me.RoomId, room, allowSecrets: true);
            if (next == null) { kind = Kind.None; return default; }
            return Through(sim, me, next);
        }
        double dx = goalX - me.X;
        if (Math.Abs(dx) > 0.45) return new VillaV2PlayerInput(MoveX: Math.Sign(dx));

        var arrived = kind;
        kind = Kind.None;
        // the partner was quicker: "use" would now mean the stairs beside the lamp
        if (arrived == Kind.Use && lampId >= 0 && sim.Lamps[lampId].Lit) return default;
        return arrived switch
        {
            Kind.Use => new VillaV2PlayerInput(UsePressed: true),
            Kind.Trap => new VillaV2PlayerInput(TrapPressed: true),
            Kind.Poke => new VillaV2PlayerInput(PokePressed: true),
            _ => default
        };
    }
}
