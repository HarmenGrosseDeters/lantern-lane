using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>What the rules say happens now; how the body follows is in <see cref="HunterMotion"/>.</summary>
public sealed partial class Hunter3D
{
    private readonly HunterMotion motion;
    private HunterPose pose => motion.Pose;
    private bool raise;
    private int charge = 1; // rooms without a fight never call Act: their lantern burns with one
    private double lifted;

    /// <summary>The shutter of the lantern is closed.</summary>
    public bool Dim { get; set; }

    public void Act(DuelSimulation s)
    {
        Dim = s.ShutterClosed;
        raise = s.Glaring;
        charge = s.Charge;
        motion.Act(s);
    }
}
