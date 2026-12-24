using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// A room of the villa that one walks into: the quiet camera until its ghost wakes and again once it is gone, and the doors out.
/// Nothing of this runs in a fight that is started from the menu.
/// </summary>
public partial class DuelRoom3D
{
    /// <summary>The room, set before this is added to the tree. Null: whatever the menu or the start chose.</summary>
    public WalkedRoom? Walked { get; init; }
    /// <summary>Raised once, with the door's name, when the hunter leaves by it.</summary>
    public event Action<string>? Through;
    public event Action? Won;

    private WalkedRoom? walked;
    private bool heard;
    private QuietCamera? quiet;
    private bool woke, gone, walks;
    /// <summary>The library by itself, for pictures and checks.</summary>
    private bool alone;
    /// <summary>For pictures and films: the yard with its fight, without the walk around it.</summary>
    private bool yard;
    /// <summary>The cellar with the wall one cuts shapes out of.</summary>
    private bool inCellar;
    private double calm;
    /// <summary>Keys that were held while the camera changed go on meaning the same direction until one of them changes.</summary>
    private Vector2d pressed, forward = Vector2d.AxisY;

    private DuelSimulation? Arrive()
    {
        walked = Walked ?? (inCellar ? new CellarRoom { Door = "stair", Labels = profile.Keys } : yard ? new LanternLane.Vigil.Godot.Villa.YardRoom { Door = "arch" } : alone ? new LanternLane.Vigil.Godot.Villa.LibraryRoom() : after != null ? Quieted() : villa ? new HallRoom() : null);
        walks = walked?.Door != null;
        if (walked == null) return null;
        if (Walked == null || !heard) walked.Heard += (name, at) => sounds.Play(name, at, sim.Hunter);
        if (Walked == null || !heard) walked.Shook += much => shaking = Math.Max(shaking, much);
        heard = true;
        bool again = woke && !walked.Beaten;
        var entered = walked.Enter(seed, again, walks ? new DuelLessons(onlyTips: true) : demo == null || demo == DuelBots.Newcomer ? new DuelLessons(onlyTips: !teach) : null);
        woke = walks && entered.Ghosts.Any(g => g.Alive && !g.Asleep);
        return entered;
    }

    /// <summary>A room after its fight, for pictures: helper and kuster in the hall, shade in the conservatory, guard in the library. The hunter has just come in.</summary>
    private WalkedRoom Quieted()
    {
        if (after == "shade") return new LanternLane.Vigil.Godot.Villa.ConservatoryWalk { Door = "conservatory", Beaten = true };
        if (after == "guard") return new LanternLane.Vigil.Godot.Villa.LibraryRoom { Door = "terrace", Beaten = true };
        var memory = new VillaMemory();
        memory.WonInHall(VillaMemory.Waits.Helper);
        if (after == "kuster")
        {
            memory.ConservatoryQuiet = memory.LibraryQuiet = true;
            memory.WonInHall(VillaMemory.Waits.Kuster);
        }
        return new HallRoom { Memory = memory, Door = after == "kuster" ? "library" : "front", Beaten = true, Torn = memory.KusterFled };
    }

    private DuelInput Keys(DuelInput input)
    {
        if (walked == null) return input;
        var mouse = GetViewport().GetMousePosition();
        return walked.Keys(sim, input, profile.Keys.All(DuelAction.Salt).Any(DuelMenu.Held), cam.ProjectRayOrigin(mouse), cam.ProjectRayNormal(mouse), demo != null);
    }

    internal DuelSimulation Rules => sim;
    internal QuietCamera? Quiet => quiet;

    /// <summary>Puts the camera where it belongs in the first picture.</summary>
    private void Settle()
    {
        calm = 0;
        hud.WalksOn = walks;
        hud.Over = walks ? walked!.Won : null;
        hud.Named = walks ? walked!.Name : null;
        if (!walks) { quiet = null; return; }
        quiet = new QuietCamera(walked!.Quiet(), eye) { On = Peace };
        quiet.Aim(cam, sim.Hunter, look, Peace ? 0 : 10, rise);
        forward = quiet.On ? quiet.View.Heading : Vector2d.AxisY;
    }

    private bool Peace => sim.Ghosts.All(g => !g.Alive || g.Asleep && (!woke || g.Mood == GhostMood.Flee)) && !sim.Lost;
    private bool Hidden(DuelGhost g) => walks && walked!.Hides(sim, g);

    private void WalkStep(double dt)
    {
        if (!walks || quiet == null) return;
        if (walked!.Wake(sim))
        {
            woke = true;
            if (walked.Stirs is { } stirs) hud.Say(stirs);
        }
        if (walked.Step(sim) is { } word) hud.Say(word);
        // the end of a fight is seen from where it was fought
        calm = Peace ? calm + dt : 0;
        quiet.On = Peace && (sim.Ghosts.Count == 0 || sim.Ghosts.Any(g => g.Asleep) || calm > 2.5);
        if (gone || !Peace || walked.Through(sim) is not { } door || Through == null) return;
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
