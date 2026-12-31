using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// The library: in from the terrace on the low gallery, down through its broken railing, a guard and a lurker, then the bolt of the door to
/// the hall. By itself: godot res://Room3D/DuelRoom3D.tscn -- --library
/// </summary>
public sealed class LibraryRoom : WalkedRoom
{
    private bool atGap, atTrail, atTerrace;

    public override DuelSimulation Enter(uint seed, bool again, DuelTeacher? lessons)
    {
        atGap = atTrail = atTerrace = false;
        return Door == null ? Library.Fight(seed, lessons) : Library.Enter(Door, seed, Beaten, again, lessons);
    }

    public override QuietView Quiet() => Library.Quiet(() => Beaten);
    public override string? Through(DuelSimulation sim) => Library.Through(sim);
    public override bool Wake(DuelSimulation sim) => Library.Wake(sim);
    public override string? Name(DuelGhost ghost) => ghost.Helper ? "Der Wächter" : null;
    public override string Stirs => "Zwischen den Regalen rührt sich etwas";
    public override (string, string)? Won(DuelSimulation sim) => ("In der Bibliothek ist es still", "Links, am Ende der Regale, führt eine Tür zurück in die Halle");
    public override Vector2d? Middle(DuelSimulation sim) => Look(sim);

    /// <summary>
    /// What the fight camera looks at: between the hunter and the nearest ghost, but never so far north that the chimney or so far east that the wall under
    /// the gallery stands before them.
    /// </summary>
    public static Vector2d Look(DuelSimulation sim)
    {
        var h = sim.Hunter;
        var g = sim.Ghosts.Where(g => g.Alive && !g.Asleep).OrderBy(g => g.Kind == GhostKind.Warden ? 0 : 1).ThenBy(g => g.Position.Distance(h)).FirstOrDefault();
        var m = g == null ? h : h * 0.62 + g.Position * 0.38;
        m = new Vector2d(Math.Clamp(m.x, h.x - 4.4, h.x + 4.4), Math.Clamp(m.y, h.y - 3, h.y + 3));
        return new Vector2d(Math.Clamp(m.x, 4.4, Library.OnGallery(h) ? 17 : 13.4), Math.Clamp(m.y, 4.2, Library.BreastSouth - 2.6));
    }

    public override string? Step(DuelSimulation sim)
    {
        var h = sim.Hunter;
        bool gap = Library.OnGallery(h) && h.x < Library.GalleryWest + 1.1 && Math.Abs(h.y - (Library.GapSouth + Library.GapNorth) / 2) < 1.4, trail = h.Distance(Library.TrailEnd) < 1.9 && sim.Ghosts.All(g => !g.Alive),
            terrace = Library.At(h) == "terrace";
        string? word = gap && !atGap ? "Das Geländer ist gebrochen. Hier geht es nur hinunter"
            : trail && !atTrail ? "Die Flamme neigt sich zum Regal"
            : terrace && !atTerrace ? "Hinter dir ist die Tür zugefallen" : null;
        (atGap, atTrail, atTerrace) = (gap, trail, terrace);
        return word;
    }

    public override bool Bounced => false;
    public override global::Godot.Environment Air()
    {
        // a wide room: more of it is to be seen away from the lantern
        var air = Gloom.Air();
        float more = StrongLight.Runs ? 1.15f : 1.3f;
        (air.AmbientLightColor, air.AmbientLightEnergy) = (new Color(0.56f, 0.49f, 0.54f), air.AmbientLightEnergy * more);
        if (air.HasMeta("ambient")) air.SetMeta("ambient", (float)air.GetMeta("ambient") * more);
        return air;
    }

    public override (ShaderMaterial, ShaderMaterial) Stone() =>
        (Surfaces.Of("parquet", wet: 0.04f, slabs: true), Surfaces.Of("wall-stone-plain", cutaway: true, tone: new Color(0.28f, 0.25f, 0.29f)));

    private ChoirPlace place = null!;
    public override Node3D Build(RoomKit k) => place = new ChoirPlace(k.Sim, k.Rock, k.Slabs, k.Wall, k.Shine, k.Glow, k.Deep, villa: true, library: true, unbolted: Beaten);

    public override void Draw(DuelSimulation sim, Camera3D cam, double delta)
    {
        if (sim.Hunter.Distance(new Vector2d(0.3, Library.HallDoorY)) < 3.2 && sim.Ghosts.All(g => !g.Alive) && place.Unbolt(delta)) Sound("latch", new(0.2, Library.HallDoorY));
    }
}
