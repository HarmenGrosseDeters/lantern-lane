using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// The conservatory as a room of the way through the villa. Its rules, its shapes and its sounds are those of <see cref="ConservatoryRoom"/>,
/// which shows it by itself; here it only learns to be walked into.
/// </summary>
public sealed class ConservatoryWalk : WalkedRoom
{
    /// <summary>The mirror was found in an earlier visit.</summary>
    public bool MirrorTaken { get; init; }
    public event Action? FoundMirror;

    private bool mirror, atDoor, atTerrace, soft, flashing;
    private double before;
    private ConservatoryPlace place = null!;
    private ConservatoryStormAudio storm = null!;

    public override DuelSimulation Enter(uint seed, bool again, DuelTeacher? lessons)
    {
        (mirror, before) = (mirror || MirrorTaken, 0);
        return Conservatory.WalkIn(seed, Beaten, again, new ShadeTeacher());
    }

    public override QuietView Quiet() => Conservatory.Quiet();
    public override string? Through(DuelSimulation sim) => Conservatory.Through(sim);
    public override bool Wake(DuelSimulation sim) => Conservatory.Wake(sim);
    public override string Stirs => "Zwischen den Säulen bewegt sich etwas";
    public override (string, string)? Won(DuelSimulation sim) => ("Im Wintergarten ist es still", "Oben auf der Terrasse steht eine Tür offen");
    public override Vector2d? Middle(DuelSimulation sim) => ConservatoryRoom.Middle(sim);
    public override bool Bright(DuelSimulation sim) => Conservatory.LightningReveals(sim.Time);
    /// <summary>Until they wake only the lightning shows that somebody is there.</summary>
    public override bool Hides(DuelSimulation sim, DuelGhost ghost) => ghost.Asleep && !Bright(sim);

    public override string? Step(DuelSimulation sim)
    {
        if (Conservatory.ThunderTriggered(before, sim.Time)) storm.PlayThunder();
        before = sim.Time;
        if (sim.Hunter.Distance(Conservatory.MirrorAt) < 0.65 && !mirror)
        {
            mirror = true;
            storm.PlayMirrorPickup();
            FoundMirror?.Invoke();
            return "Ein Klappspiegel";
        }
        return null;
    }

    public override (ShaderMaterial, ShaderMaterial) Stone() => (Surfaces.Of("floor-slabs-plain", wet: 1, slabs: true), Surfaces.Of("wall-stone-plain", cutaway: true));

    public override Node3D Build(RoomKit k)
    {
        place = new ConservatoryPlace(k.Sim);
        place.AddChild(storm = new ConservatoryStormAudio());
        return place;
    }

    public override void Draw(DuelSimulation sim, Camera3D cam, double delta)
    {
        bool west = sim.Hunter.Distance(new Vector2d(0.2, Conservatory.ConservatoryDoorY)) < 1.9;
        if (west && !atDoor) storm.PlayDoorCreak();
        bool terrace = sim.Ghosts.All(g => !g.Alive) && sim.Hunter.Distance(new Vector2d(Conservatory.Width - 0.2, Conservatory.TerraceDoorY)) < 2.2;
        if (terrace && !atTerrace) storm.PlayDoorCreak();
        (atDoor, atTerrace) = (west, terrace);
        double bolt = Conservatory.LightningStrength(sim.Time);
        // the menu may have changed it: asked again at the start of every bolt
        if (bolt > 0 && !flashing) soft = DuelRoom3D.LoadProfile().SoftFlashes;
        flashing = bolt > 0;
        if (soft) bolt *= 0.35;
        storm.UpdateAmbience(false, delta, bolt);
        place.Animate(delta, west, terrace, mirror, bolt);
    }
}
