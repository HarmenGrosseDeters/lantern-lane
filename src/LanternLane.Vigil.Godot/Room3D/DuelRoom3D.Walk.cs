using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The hall as a room one walks into: the quiet camera until the Küster wakes and again once he is gone, and the front door out.
/// Nothing of this runs in a fight that is started from the menu.
/// </summary>
public partial class DuelRoom3D
{
    /// <summary>The door the hunter comes in by, set before the room is added to the tree. Null: the fight starts at once.</summary>
    public string? ArriveBy { get; init; }
    /// <summary>He is gone already.</summary>
    public bool Beaten { get; init; }
    /// <summary>Raised once, with the door's name, when the hunter leaves by it.</summary>
    public event Action<string>? Through;
    public event Action? Won;

    private QuietCamera? quiet;
    private bool arrived, gone, walks;
    private double calm;
    /// <summary>Keys that were held while the camera changed go on meaning the same direction until one of them changes.</summary>
    private Vector2d pressed, forward = Vector2d.AxisY;

    private DuelSimulation? Arrive()
    {
        walks = ArriveBy != null;
        if (ArriveBy == null) return null;
        // beaten by him the hunter starts again in front of him, not at the door
        bool again = arrived && !Beaten;
        arrived = true;
        var lessons = new DuelLessons(onlyTips: true);
        return again ? new DuelSimulation(EntranceHall.Room(), seed, lessons: lessons) : EntranceHall.Enter(ArriveBy, seed, Beaten, lessons);
    }

    internal DuelSimulation Rules => sim;
    internal QuietCamera? Quiet => quiet;

    /// <summary>Puts the camera where it belongs in the first picture.</summary>
    private void Settle()
    {
        calm = 0;
        hud.WalksOn = walks;
        if (!walks) { quiet = null; return; }
        var b = sim.Level.OuterBoundary.Bounds;
        // the walls of the hall are straight; to the south it is open, but too far out one would see behind their ends
        quiet = new QuietCamera(new QuietView { Focus = EntranceHall.Focus, Allowed = p => p.x > b.Min.x + 0.35 && p.x < b.Max.x - 0.35 && p.y > -1.2 && p.y < b.Max.y - 0.35 }, eye) { On = Peace };
        quiet.Aim(cam, sim.Hunter, look, Peace ? 0 : 10);
        forward = quiet.On ? quiet.View.Heading : Vector2d.AxisY;
    }

    private bool Peace => sim.Ghosts.All(g => !g.Alive || g.Asleep) && !sim.Lost;

    private void WalkStep(double dt)
    {
        if (!walks || quiet == null) return;
        if (EntranceHall.Wake(sim)) hud.Say("Der Küster hebt den Kopf");
        // the end of a fight is seen from where it was fought
        calm = Peace ? calm + dt : 0;
        quiet.On = Peace && (sim.Ghosts.Count == 0 || sim.Ghosts.Any(g => g.Asleep) || calm > 2.5);
        if (gone || !Peace || EntranceHall.Through(sim.Hunter) is not { } door || Through == null) return;
        gone = true;
        Through(door);
    }

    /// <summary>The keys as a direction in the room: forward is where the camera looks.</summary>
    private Vector2d Heading(Vector2d keys)
    {
        if (quiet == null) return keys;
        if (gone) return Vector2d.Zero;
        if (quiet.Share > 0.99) forward = quiet.View.Heading;
        else if ((keys - pressed).Length > 1e-9 || keys.Length < 1e-9) forward = quiet.On ? quiet.View.Heading : Vector2d.AxisY;
        pressed = keys;
        return new Vector2d(forward.y, -forward.x) * keys.x + forward * keys.y;
    }

    /// <summary>The quiet camera sees above the horizon; there the mouse means far away in that direction.</summary>
    private Vector3 Level(Vector3 way) => quiet is { Share: > 0 } && way.Y > -0.12f ? new Vector3(way.X, -0.12f, way.Z).Normalized() : way;
}
