using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Walks the whole way of <see cref="VillaWalk"/> by pressing the player's own keys, with a picture at every station: gate, the ghost
/// in the well, front door, hall,
/// the helper wakes, the conservatory with its storm and its mirror, over the terrace into the library, down from its gallery, the bolt of its door, the Küster in the hall, his flight, back into the yard, and in again. It
/// says how long the camera had before the first blow. The fights themselves are cut short. For checking an exported program as well as the project.
/// </summary>
public sealed partial class VillaTour(VillaWalk walk, string folder) : Node
{
    private static readonly Vector2d[] Yard = { new(6.5, 5.2), new(10.8, 6.0), new(11.4, 10.0), new(8.0, 11.6), new(4.5, 12.6), new(7.0, 14.3), new(11.5, 14.4), new(15.4, Forecourt.FrontY) };
    private readonly HashSet<Key> down = new();
    private int station, leg, number, floor, stopped, drawn;
    private Vector2d last;
    private double time, woke, camera, settled;
    private bool blow, shown, awake, opened, opened2;

    public override void _Process(double delta)
    {
        time += delta;
        if (time > 1200) { GD.PushError($"tour: stuck at station {station}"); GetTree().Quit(1); }
        if (walk.Room is not { } room) { Press(Vector2d.Zero, Vector2d.AxisY); settled = 0; return; }
        // the black goes first
        if ((settled += Math.Min(delta, 0.05)) < 1) return;
        if (room.Name == "ForecourtRoom") InYard((DuelRoom3D)room);
        else InHall((DuelRoom3D)room);
    }

    private void InYard(DuelRoom3D yard)
    {
        var sim = yard.Rules;
        var ahead = yard.Quiet!.Share > 0.99 ? yard.Quiet.View.Heading : Vector2d.AxisY;
        if (station == 0) { Tap(Key.Space); Picture("gate"); station = 1; return; }
        if (station == 21) { Picture("back in the yard"); station = 5; leg = 0; }
        var door = new Vector2d(15.4, Forecourt.FrontY);
        if (station == 5)
        {
            Press(new Vector2d(11.5, 14.4).x > sim.Hunter.x ? new Vector2d(11.5, 14.4) - sim.Hunter : door - sim.Hunter, ahead);
            return;
        }
        if (sim.Ghosts is [{ Alive: true } g])
        {
            // to the well, then stand while it climbs; the fight itself is cut short
            Press(g.Asleep && woke == 0 ? Forecourt.Well - sim.Hunter : Vector2d.Zero, ahead);
            if (woke == 0 && g.Position.Distance(Forecourt.Well) > 0.1) { woke = sim.Time; Picture("it climbs"); }
            if (!g.Asleep && sim.Time - woke > ForecourtYard.ClimbTime + 1.5) { Picture("out of the well"); ((YardRoom)yard.Walked!).Rules.Rest(sim); }
            return;
        }
        var stand = new Vector2d(14.7, Forecourt.FrontY);
        if (sim.Hunter.Distance(stand) > 0.4 && leg == 0) { Press(stand - sim.Hunter, ahead); return; }
        leg = 1;
        var rules = ((YardRoom)yard.Walked!).Rules;
        if (!rules.DoorBroken) { Press(Vector2d.Zero, ahead); Cut(rules); return; }
        Press(door - sim.Hunter, ahead);
        if (!opened) { Picture("door open"); opened = true; }
    }

    /// <summary>One stroke across the front door with the mouse, as the screen asks for it.</summary>
    private void Cut(ForecourtYard rules)
    {
        const int wait = 6, draw = 14, rest = 16;
        int at = drawn++ % (wait + draw + rest);
        double share = Math.Clamp((at - wait) / (double)draw, 0, 1);
        if (at <= wait + draw) Input.WarpMouse(GetViewport().GetCamera3D().UnprojectPosition(MeshBin.ToGodot(new Vector2d(Forecourt.Width - 0.2, Forecourt.FrontY + 1.1 - 2.2 * share), 0.9)));
        if (at == wait || at == wait + draw) Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = at == wait });
        if (at == wait + draw) Picture("the stroke");
        if (drawn < 3 * (wait + draw + rest)) return;
        GD.PushError("tour: three strokes do not open the door");
        rules.Break();
    }

    private void InHall(DuelRoom3D hall)
    {
        var sim = hall.Rules;
        var ahead = hall.Quiet!.Share > 0.99 ? hall.Quiet.View.Heading : Vector2d.AxisY;
        switch (station)
        {
            case 1: Picture("in the hall"); Next(2); break;
            case 2: if (Fought(hall, ahead, "the helper wakes", new Vector2d(9, 6)) && sim.Won) Next(3); break;
            case 3:
                if (hall.Quiet.Share < 1) { Press(Vector2d.Zero, ahead); break; }
                if (hall.Name == "Conservatory") { Picture("in the conservatory"); Next(10); break; }
                Walk(sim, ahead, new(9, 3), new(15, 2.5), new(19, 2.5));
                break;
            case 10:
                // from the door one sees them only while the lightning lasts
                Press(Vector2d.Zero, ahead);
                if (Conservatory.LightningStrength(sim.Time) > 0.8) { Picture("lightning"); Next(11); }
                break;
            case 11: if (Fought(hall, ahead, "they wake", new(4, 17), new(5, 10)) && sim.Won) Next(12); break;
            case 12:
                if (hall.Quiet.Share < 1) { Press(Vector2d.Zero, ahead); break; }
                if (Walk(sim, ahead, new(6, 6), Conservatory.MirrorAt)) { Picture("the mirror"); Next(13); }
                break;
            case 13:
                if (hall.Name == "Library") { Picture("on the gallery of the library"); Next(14); break; }
                if (!shown && sim.Hunter.Distance(new(Conservatory.Width, Conservatory.TerraceDoorY)) < 1.2) { Picture("the door on the terrace"); shown = true; }
                Walk(sim, ahead, new(6, 6), new(9.9, 12), new(9.9, 18), new(10.5, 19), new(13, 19));
                break;
            case 14:
                if (sim.State == HunterState.Drop) { Picture("down from the gallery"); Next(15); break; }
                Walk(sim, ahead, new(17.4, 5), new(17.2, 7), new(14, 7));
                break;
            case 15:
                if (sim.State == HunterState.Drop) { Press(Vector2d.Zero, ahead); break; }
                if (!Fought(hall, ahead, "the guard wakes", new Vector2d(13, 7))) break;
                // the lurker comes after the guard: it is seen when it leaps
                if (sim.Ghosts.FirstOrDefault(g => g.Alive) is { Mood: GhostMood.Attack } lurker) { Picture("a lurker"); sim.ImpactGhost(lurker, 9999); }
                if (sim.Won) Next(16);
                break;
            case 16:
                if (hall.Quiet.Share < 1) { Press(Vector2d.Zero, ahead); break; }
                if (hall.Name == "Hall") { Picture("he stands in the hall"); Next(20); break; }
                if (leg == 1 && !shown) { Picture("the library is quiet"); shown = true; }
                if (sim.Hunter.x < 1.6 && shown && !opened2) { Picture("the bolt"); opened2 = true; }
                Walk(sim, ahead, new(9.5, 9), new(10.4, 14.5), new(9.5, 9), new(4.8, 4.2), new(-1, Library.HallDoorY));
                break;
            case 20: if (Fought(hall, ahead, "he wakes", new Vector2d(13, 9), new Vector2d(9, 6))) Next(21); break;
            case 21:
                if (sim.Ghosts[0].FleesPast != floor) { floor = sim.Ghosts[0].FleesPast; if (floor is 1 or 4) Picture($"on the stair {floor}"); }
                if (!sim.Won || hall.Quiet.Share < 1) break;
                if (sim.Loot is not { Taken: true } loot)
                {
                    Press(sim.Loot!.At - sim.Hunter, ahead);
                    break;
                }
                if (!shown) { Picture("he is gone"); GD.Print($"tour: armour takes {loot.Guards:0.00} of a blow"); }
                shown = true;
                Press(sim.Hunter.x > 3 ? new Vector2d(2, 3) - sim.Hunter : new Vector2d(-1, 3) - sim.Hunter, ahead);
                break;
            case 5:
                Picture("in again");
                GD.Print($"tour: {(sim.Ghosts.Count == 0 ? "he stays gone" : "he is back")}, {number} pictures in {time:0} s");
                if (sim.Ghosts.Count > 0) GD.PushError("tour: he is back");
                if (sim.ArmourShare == 0) GD.PushError("tour: his plate stayed behind in the hall");
                GetTree().Quit();
                break;
        }
    }

    private void Next(int to) => (station, leg, awake, camera, blow, shown) = (to, 0, false, 0, false, false);

    /// <summary>Walks from place to place; true at the last one, or when a wall or a shut door stops the hunter just before it.</summary>
    private bool Walk(DuelSimulation sim, Vector2d ahead, params Vector2d[] way)
    {
        if (leg < way.Length - 1 && sim.Hunter.Distance(way[leg]) < 0.4) leg++;
        stopped = sim.Hunter.Distance(last) < 0.01 ? stopped + 1 : 0;
        last = sim.Hunter;
        bool there = leg == way.Length - 1 && (sim.Hunter.Distance(way[leg]) < 0.4 || stopped > 20 && sim.Hunter.Distance(way[leg]) < 1.8);
        Press(there ? Vector2d.Zero : way[leg] - sim.Hunter, ahead);
        return there;
    }

    /// <summary>Walks towards them until they wake, waits for the first blow and ends the fight. True once it is over.</summary>
    private bool Fought(DuelRoom3D room, Vector2d ahead, string wakes, params Vector2d[] way)
    {
        var sim = room.Rules;
        if (!awake)
        {
            Walk(sim, ahead, way);
            if (sim.Ghosts[0].Asleep) return false;
            (woke, awake) = (sim.Time, true);
            Picture(wakes);
            return false;
        }
        // a lesson would wait for its key, and while something is taught nobody dies
        (sim.Lessons as VillaTeacher)?.Stop();
        Press(Vector2d.Zero, ahead);
        if (blow && camera > 0) return true;
        if (camera == 0 && room.Quiet!.Share <= 0) { camera = sim.Time - woke; Picture("fight camera"); }
        if (!blow && sim.Ghosts.Any(g => g.Mood == GhostMood.Attack))
        {
            blow = true;
            GD.Print($"tour: camera at rest after {camera:0.00} s, first blow after {sim.Time - woke:0.00} s");
            if (camera == 0) GD.PushError("tour: the first blow falls while the camera moves");
        }
        if (!blow || camera == 0) return false;
        foreach (var g in sim.Ghosts) sim.ImpactGhost(g, 9999);
        Picture("the fight ends");
        return true;
    }

    private void Picture(string what)
    {
        number++;
        GD.Print($"tour: {number} {what}");
        GetViewport().GetTexture().GetImage().SavePng($"{folder}/{number} {what}.png");
    }

    /// <summary>Holds the keys that lead that way, seen along the camera.</summary>
    private void Press(Vector2d way, Vector2d ahead)
    {
        way = way.Length > 1e-6 ? way.Normalized : Vector2d.Zero;
        double forward = way.Dot(ahead), right = way.Dot(new Vector2d(ahead.y, -ahead.x));
        Hold(Key.W, forward > 0.38);
        Hold(Key.S, forward < -0.38);
        Hold(Key.D, right > 0.38);
        Hold(Key.A, right < -0.38);
    }

    private void Hold(Key k, bool on)
    {
        if (on ? !down.Add(k) : !down.Remove(k)) return;
        Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = on });
    }

    private void Tap(Key k)
    {
        Hold(k, true);
        Hold(k, false);
    }
}
