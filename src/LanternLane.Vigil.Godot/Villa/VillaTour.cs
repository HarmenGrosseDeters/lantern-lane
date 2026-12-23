using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Walks the whole way of <see cref="VillaWalk"/> by pressing the player's own keys, with a picture at every station: gate, front door, hall,
/// the Küster wakes, the first blow, the hall afterwards, back into the yard, and in again. It says how long the camera had before the first
/// blow. The fight itself is cut short. For checking an exported program as well as the project.
/// </summary>
public sealed partial class VillaTour(VillaWalk walk, string folder) : Node
{
    private static readonly Vector2d[] Yard = { new(6.5, 5.2), new(10.8, 6.0), new(11.4, 10.0), new(8.0, 11.6), new(4.5, 12.6), new(7.0, 14.3), new(11.5, 14.4), new(15.4, Forecourt.FrontY) };
    private readonly HashSet<Key> down = new();
    private int station, leg, number, floor;
    private double time, woke, camera, settled;
    private bool blow, shown;

    public override void _Process(double delta)
    {
        time += delta;
        if (time > 400) { GD.PushError($"tour: stuck at station {station}"); GetTree().Quit(1); }
        if (walk.Room is not { } room) { Press(Vector2d.Zero, Vector2d.AxisY); settled = 0; return; }
        // the black goes first
        if ((settled += Math.Min(delta, 0.05)) < 1) return;
        if (room is ForecourtRoom yard) InYard(yard);
        else InHall((DuelRoom3D)room);
    }

    private void InYard(ForecourtRoom yard)
    {
        if (station == 0) { Tap(Key.Space); Picture("gate"); station = 1; return; }
        if (station == 4) { Picture("back in the yard"); station = 5; leg = 0; }
        var way = station == 1 ? Yard : new Vector2d[] { new(11.5, 14.4), new(15.4, Forecourt.FrontY) };
        if (leg < way.Length - 1 && yard.At.Distance(way[leg]) < 0.4) leg++;
        Press(way[leg] - yard.At, yard.Ahead);
    }

    private void InHall(DuelRoom3D hall)
    {
        var sim = hall.Rules;
        var ahead = hall.Quiet!.Share > 0.99 ? hall.Quiet.View.Heading : Vector2d.AxisY;
        switch (station)
        {
            case 1: Picture("in the hall"); station = 2; break;
            case 2:
                Press(new Vector2d(9, 6) - sim.Hunter, ahead);
                if (sim.Ghosts[0].Asleep) break;
                (woke, station) = (sim.Time, 3);
                GD.Print($"tour: he wakes at {sim.Hunter.Distance(sim.Ghosts[0].Position):0.0} m");
                Picture("he wakes");
                break;
            case 3:
                Press(Vector2d.Zero, ahead);
                if (camera == 0 && hall.Quiet.Share <= 0) { camera = sim.Time - woke; Picture("fight camera"); }
                if (!blow && sim.Ghosts[0].Mood == GhostMood.Attack)
                {
                    blow = true;
                    GD.Print($"tour: camera at rest after {camera:0.00} s, first blow after {sim.Time - woke:0.00} s");
                    if (camera == 0) GD.PushError("tour: the first blow falls while the camera moves");
                }
                if (!blow || camera == 0) break;
                foreach (var g in sim.Ghosts) sim.ImpactGhost(g, 9999);
                station = 4;
                Picture("he flees");
                break;
            case 4:
                if (sim.Ghosts[0].FleesPast != floor) { floor = sim.Ghosts[0].FleesPast; if (floor is 1 or 4) Picture($"on the stair {floor}"); }
                if (!sim.Won || hall.Quiet.Share < 1) break;
                if (sim.Loot is not { Taken: true } loot)
                {
                    Press(sim.Loot!.At - sim.Hunter, ahead);
                    if (time > 300) GD.PushError($"tour: cannot reach the plate at {sim.Loot.At}");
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
                GetTree().Quit();
                break;
        }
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
