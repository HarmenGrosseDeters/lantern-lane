using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>What a room gets to build itself with.</summary>
public sealed record RoomKit(DuelSimulation Sim, ShaderMaterial Rock, ShaderMaterial Slabs, ShaderMaterial Wall, ShaderMaterial Shine, ShaderMaterial Glow, bool Deep);

/// <summary>
/// A room of the villa inside <see cref="DuelRoom3D"/>, which brings the hunter, the keys, both cameras, the pause, the sounds and the
/// fight itself. One instance is one visit: a room that remembers something during a visit keeps it here. What stays for good is told by
/// whoever joins the rooms (VillaWalk).
/// </summary>
public abstract class WalkedRoom
{
    /// <summary>The door the hunter comes in by. Null: the fight starts at once, as when the room is chosen by itself.</summary>
    public string? Door { get; init; }
    /// <summary>What the hunter brings along from the other rooms, and takes on from here.</summary>
    public VillaMemory Memory { get; init; } = new();
    /// <summary>Its fight was won, in an earlier visit or in this one: whoever begins the room again finds it quiet.</summary>
    public bool Beaten { get; set; }
    /// <summary>Its fight has just been won.</summary>
    public virtual void Win() => Beaten = true;

    /// <summary>The rules of the room with the hunter at the door. <paramref name="again"/>: the fight had begun and the hunter lost it.</summary>
    public abstract DuelSimulation Enter(uint seed, bool again, DuelTeacher? lessons);
    public abstract QuietView Quiet();
    /// <summary>The name of the door the hunter is going through, or null.</summary>
    public abstract string? Through(DuelSimulation sim);

    /// <summary>Called after every step. True in the step in which the fight begins: from then on the fight camera looks on until it is over.</summary>
    public virtual bool Wake(DuelSimulation sim) => false;
    /// <summary>What the screen says when the fight begins.</summary>
    public virtual string? Stirs => null;
    /// <summary>Called after every step, also when nobody fights. What it gives back is written on the screen.</summary>
    public virtual string? Step(DuelSimulation sim) => null;
    /// <summary>Where the fight camera looks, for a room in which the usual rule would put a wall in front of the hunter.</summary>
    public virtual Vector2d? Middle(DuelSimulation sim) => null;
    /// <summary>For a moment every ghost is seen as if it stood in the light. The rules know nothing of it.</summary>
    public virtual bool Bright(DuelSimulation sim) => false;
    /// <summary>A ghost the room draws itself, or that is not to be seen yet.</summary>
    public virtual bool Hides(DuelSimulation sim, DuelGhost ghost) => false;
    /// <summary>What stands over a ghost's health, if not the name of its kind.</summary>
    public virtual string? Name(DuelGhost ghost) => null;
    /// <summary>The two lines after the victory; null: nothing covers the picture.</summary>
    public virtual (string Title, string Next)? Won(DuelSimulation sim) => null;

    /// <summary>How high the floor lies at a place, where it is not level.</summary>
    public virtual Func<Vector2d, double>? Ground => null;
    public virtual global::Godot.Environment Air() => Gloom.Air();
    /// <summary>Is the light thrown back by the stone prepared? Its box holds a room of 16 metres and replaces the even light inside: in a larger room its edge is seen as a line.</summary>
    public virtual bool Bounced => true;
    /// <summary>Floor and walls. Marks of heavy blows appear on these two.</summary>
    public abstract (ShaderMaterial Floor, ShaderMaterial Wall) Stone();
    /// <summary>Everything that stands in the room, with its own lights. It is thrown away and built again after a defeat.</summary>
    public abstract Node3D Build(RoomKit kit);
    /// <summary>
    /// Sees the keys before the rules do, for a room in which they may mean something else. <paramref name="grip"/>: the key for the salt is held;
    /// <paramref name="from"/> and <paramref name="way"/>: the view through the mouse. <paramref name="shown"/>: a practice player holds the keys.
    /// </summary>
    public virtual DuelInput Keys(DuelSimulation sim, DuelInput input, bool grip, Vector3 from, Vector3 way, bool shown) => input;
    /// <summary>The room is at its end, and the key for a new start begins it again.</summary>
    public virtual bool Done => false;
    /// <summary>Something heavy has come down: the picture shakes.</summary>
    public event Action<double>? Shook;
    protected void Shake(double much) => Shook?.Invoke(much);
    /// <summary>The room makes a sound of the fight's collection (DuelSounds) at a place.</summary>
    public event Action<string, Vector2d>? Heard;
    protected void Sound(string name, Vector2d at) => Heard?.Invoke(name, at);
    /// <summary>Before every picture.</summary>
    public virtual void Draw(DuelSimulation sim, Camera3D cam, double delta) { }
}

/// <summary>The entrance hall.</summary>
public sealed class HallRoom : WalkedRoom
{
    /// <summary>The first visit: one of his helpers, not yet the Küster.</summary>
    public bool First { get; init; }
    /// <summary>The Küster has torn the grille at the foot of the stair.</summary>
    public bool Torn { get; set; }
    public override void Win() => (Beaten, Torn) = (true, Torn || !First);

    public override DuelSimulation Enter(uint seed, bool again, DuelTeacher? lessons) =>
        // beaten by him the hunter starts again in front of him, not at the door
        Door != null && !again ? EntranceHall.Enter(Door, seed, Beaten, First ? new GuardTeacher() : lessons, First)
        : First ? EntranceHall.FirstFight(seed, new GuardTeacher()) : EntranceHall.Fight(seed, lessons);

    public override QuietView Quiet() => EntranceHall.Quiet(() => way);
    /// <summary>The door the hunter should find next; null: none, or not yet.</summary>
    private string? way;
    public override string? Through(DuelSimulation sim) => EntranceHall.Through(sim.Hunter, Memory.LibraryQuiet);
    public override bool Wake(DuelSimulation sim) => EntranceHall.Wake(sim);
    public override string? Step(DuelSimulation sim)
    {
        way = Beaten && !(Torn && sim.Loot is { Taken: false }) ? EntranceHall.Next(Torn, Memory.LibraryQuiet) : null;
        bool shut = !Memory.LibraryQuiet && EntranceHall.At(sim.Hunter) == "library";
        if (shut == tried) return null;
        tried = shut;
        return shut ? "Von der anderen Seite verriegelt. Der Weg dorthin führt durch den Wintergarten" : null;
    }

    private bool tried;
    public override string? Name(DuelGhost ghost) => ghost.Helper ? "Der Wächter" : null;
    public override string Stirs => First ? "Etwas rührt sich unter der Uhr" : "Der Küster hebt den Kopf";
    public override (string, string)? Won(DuelSimulation sim) =>
        First ? ("In der Halle ist es still", "Hinter dem offenen Bogen liegt der Wintergarten") : ("Er ist nach oben geflohen", "Weiter ist die Villa noch nicht gebaut. Die Haustür führt zurück in den Hof");
    public override Func<Vector2d, double> Ground => ChoirPlace.HallStair;

    public override (ShaderMaterial, ShaderMaterial) Stone()
    {
        var wall = Surfaces.Of("wall-stone-plain", cutaway: true, tone: new Color(0.52f, 0.52f, 0.58f));
        // wide piers: they open sooner and farther around a figure
        wall.SetShaderParameter("clear_from", 0.3f);
        wall.SetShaderParameter("clear_size", new Vector2(0.95f, 1.75f));
        return (Surfaces.Of("floor-slabs-plain", wet: 1, slabs: true), wall);
    }

    public override Node3D Build(RoomKit k)
    {
        var place = new ChoirPlace(k.Sim, k.Rock, k.Slabs, k.Wall, k.Shine, k.Glow, k.Deep, villa: true, unbolted: Memory.LibraryQuiet);
        if (Torn) place.Tear(before: true);
        return place;
    }
}
