using Godot;
using g3;
using LanternLane.Vigil.Core;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Puts a room's camera where <see cref="QuietView"/> wants it, and changes softly to the fight camera (<see cref="Eye"/>) and back:
/// set <see cref="On"/> and call <see cref="Aim"/> every frame.
/// </summary>
public sealed class QuietCamera(QuietView view, Eye fight)
{
    public const float Lens = 50;
    /// <summary>Seconds a change between the two cameras takes.</summary>
    public const double Change = 1.2;

    public bool On = true;
    public QuietView View => view;
    /// <summary>1: quiet, 0: the fight camera.</summary>
    public double Share { get; private set; } = 1;

    /// <summary><paramref name="middle"/> is what the fight camera would look at.</summary>
    public void Aim(Camera3D cam, Vector2d hunter, Vector2d middle, double seconds, double rise = 0)
    {
        Share = Math.Clamp(Share + (On ? seconds : -seconds) / Change, 0, 1);
        fight.Aim(cam, middle, rise);
        Vector3 farPlace = cam.Position;
        var farLook = cam.Basis.GetRotationQuaternion();
        var (eye, target) = view.Follow(hunter, seconds);
        // on a raised floor it goes up with the hunter
        var up = Vector3.Up * (float)rise;
        cam.Position = MeshBin.ToGodot(eye) + up;
        cam.LookAt(MeshBin.ToGodot(target) + up, Vector3.Up);
        var nearLook = cam.Basis.GetRotationQuaternion();
        float s = (float)(Share * Share * (3 - 2 * Share));
        cam.Position = farPlace.Lerp(cam.Position, s);
        cam.Basis = new Basis(farLook.Slerp(nearLook, s));
        cam.Fov = Mathf.Lerp(fight.Lens, Lens, s);
        cam.Near = Mathf.Lerp(fight.Near, 0.15f, s);
    }
}
