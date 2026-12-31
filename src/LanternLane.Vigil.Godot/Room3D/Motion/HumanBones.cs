using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The bones a recording can move, by one naming for every figure; left is the figure's own left. A figure gives each of them head and
/// tail at rest as (right, forward, up) in metres. What else it has (coat, hat) is not moved by recordings.
/// </summary>
public enum HumanBone
{
    Hips, Spine, Chest, Neck, Head,
    LeftUpperArm, LeftForearm, LeftHand, LeftThigh, LeftShin, LeftFoot,
    RightUpperArm, RightForearm, RightHand, RightThigh, RightShin, RightFoot,
}
