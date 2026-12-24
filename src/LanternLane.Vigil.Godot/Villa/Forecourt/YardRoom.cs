using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// The forecourt of the villa as the fight screen runs it: the hunter comes in by the shut archway, the ghost climbs out of the well, the
/// locked front door is cut open. A visit that starts at the archway begins with one short look up to the belfry, until the hunter moves.
/// </summary>
public sealed class YardRoom : WalkedRoom
{
    private const double LookUp = 5;

    private readonly ForecourtYard yard = new();
    private ForecourtSet? set;
    private ShaderMaterial? walls;
    private global::Godot.Environment? air;
    private double looked;

    public override DuelSimulation Enter(uint seed, bool again, DuelTeacher? lessons)
    {
        looked = again || Door != "arch" || Beaten ? LookUp : 0;
        return yard.Enter(Door ?? "arch", seed, Beaten);
    }

    /// <summary>The rules of this visit, for the automatic walk.</summary>
    internal ForecourtYard Rules => yard;

    public override QuietView Quiet() => ForecourtYard.Quiet(Door);
    public override string? Through(DuelSimulation sim) => yard.Through(sim);
    public override bool Wake(DuelSimulation sim) => yard.Wake(sim);
    public override string Stirs => "Im Brunnen rührt sich etwas";
    /// <summary>Until the hunter has gone through the door the yard begins again as it was: the door still has to be cut.</summary>
    public override void Win() { }
    public override string Name(DuelGhost ghost) => "Der Ertrunkene";
    public override bool Hides(DuelSimulation sim, DuelGhost ghost) => ghost.Asleep;
    public override global::Godot.Environment Air() => air = ForecourtSet.Air();

    public override (ShaderMaterial, ShaderMaterial) Stone() => (Surfaces.Of("cobbles", wet: 1), walls = ForecourtSet.Wall());

    public override Node3D Build(RoomKit kit)
    {
        set = new ForecourtSet(walls ?? ForecourtSet.Wall());
        set.Show(yard, kit.Sim);
        if (air != null) set.Under(air);
        return set;
    }

    public override void Draw(DuelSimulation sim, Camera3D cam, double delta)
    {
        var none = new Vector3(0, -100, 0);
        set?.Cutaway(sim.Ghosts.Where(g => g.Alive && !g.Asleep).Select(g => MeshBin.ToGodot(g.Position, 1.1))
            .Prepend(MeshBin.ToGodot(sim.Hunter, 0.8)).Concat(new[] { none, none, none }).Take(4).ToArray());
        if (looked >= LookUp) return;
        looked = sim.HunterVelocity.Length > 0.2 || sim.Ghosts.Any(g => !g.Asleep) ? LookUp : looked + delta;
        // up the house to the bell and back: the camera stands still and tips up
        double up = Math.Min(1, Math.Sin(Math.Clamp(looked / LookUp, 0, 1) * Math.PI) * 1.4);
        up = up * up * (3 - 2 * up);
        var toBell = MeshBin.ToGodot(new Vector3d(13.6, 25.9, 14)) - cam.Position;
        float pitch = Mathf.RadToDeg(Mathf.Atan2(toBell.Y, new Vector2(toBell.X, toBell.Z).Length())), yaw = Mathf.RadToDeg(Mathf.Atan2(-toBell.X, -toBell.Z));
        var now = cam.RotationDegrees;
        cam.RotationDegrees = new Vector3(Mathf.Lerp(now.X, pitch - 4, (float)up), Mathf.RadToDeg(Mathf.LerpAngle(Mathf.DegToRad(now.Y), Mathf.DegToRad(yaw), (float)up)), 0);
    }
}
