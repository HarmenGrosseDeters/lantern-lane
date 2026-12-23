using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Duel;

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
    /// <summary>Its fight was won in an earlier visit.</summary>
    public bool Beaten { get; init; }

    /// <summary>The rules of the room with the hunter at the door. <paramref name="again"/>: the fight had begun and the hunter lost it.</summary>
    public abstract DuelSimulation Enter(uint seed, bool again, DuelTeacher? lessons);
    public abstract QuietView Quiet();
    /// <summary>The name of the door the hunter is going through, or null.</summary>
    public abstract string? Through(DuelSimulation sim);

    /// <summary>Called after every step. True in the step in which the fight begins: from then on the fight camera looks on until it is over.</summary>
    public virtual bool Wake(DuelSimulation sim) => false;
    /// <summary>What the screen says when the fight begins.</summary>
    public virtual string? Stirs => null;
    /// <summary>A ghost the room draws itself, or that is not to be seen yet.</summary>
    public virtual bool Hides(DuelSimulation sim, DuelGhost ghost) => false;
    /// <summary>The two lines after the victory; null: nothing covers the picture.</summary>
    public virtual (string Title, string Next)? Won(DuelSimulation sim) => null;

    /// <summary>How high the floor lies at a place, where it is not level.</summary>
    public virtual Func<Vector2d, double>? Ground => null;
    public virtual global::Godot.Environment Air() => Gloom.Air();
    /// <summary>Floor and walls. Marks of heavy blows appear on these two.</summary>
    public abstract (ShaderMaterial Floor, ShaderMaterial Wall) Stone();
    /// <summary>Everything that stands in the room, with its own lights. It is thrown away and built again after a defeat.</summary>
    public abstract Node3D Build(RoomKit kit);
    /// <summary>Before every picture.</summary>
    public virtual void Draw(DuelSimulation sim, Camera3D cam, double delta) { }
}

/// <summary>The entrance hall.</summary>
public sealed class HallRoom : WalkedRoom
{
    public override DuelSimulation Enter(uint seed, bool again, DuelTeacher? lessons) =>
        // beaten by him the hunter starts again in front of him, not at the door
        Door == null || again ? EntranceHall.Fight(seed, lessons) : EntranceHall.Enter(Door, seed, Beaten, lessons);

    public override QuietView Quiet() => EntranceHall.Quiet();
    public override string? Through(DuelSimulation sim) => EntranceHall.Through(sim.Hunter);
    public override bool Wake(DuelSimulation sim) => EntranceHall.Wake(sim);
    public override string Stirs => "Der Küster hebt den Kopf";
    public override (string, string)? Won(DuelSimulation sim) => ("Er ist nach oben geflohen", "Die Haustür führt zurück in den Hof");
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
        var place = new ChoirPlace(k.Sim, k.Rock, k.Slabs, k.Wall, k.Shine, k.Glow, k.Deep, villa: true);
        if (Beaten) place.Tear(before: true);
        return place;
    }
}
