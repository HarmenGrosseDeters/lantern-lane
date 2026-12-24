using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// How the fight is seen. Low is the standard: a flat view with a wide lens, in rooms with high walls and, in the choir, depth around the
/// fighting floor. High is the view from above of the first versions (F2 switches, --view=high). The rules know nothing of it.
/// </summary>
public sealed record Eye(string Title, double Tilt, float Pitch, float Lens, double Distance, bool Deep)
{
    public static readonly Eye Low = new("Flache Kamera", 27, 21, 42, 10.8, true), High = new("Kamera von oben", 50, 50, 19, 22, false);

    public Camera3D Camera() => new() { Fov = Lens, Near = Near, Far = 120 };
    public float Near => (float)Math.Min(4, Distance * 0.12);

    /// <summary>
    /// Where the mouse points in the rules, from the place and the direction of the view through it. On the body of a ghost it means the
    /// ghost, at the head as well as at the feet: on a level plane the head would lie more than a metre behind it at this angle. Up and
    /// down on the body still counts a little, so that a stroke drawn that way keeps its direction.
    /// </summary>
    public static Vector2d Mouse(Vector3 from, Vector3 way, DuelSimulation sim)
    {
        var plain = Stage.MouseAt(from, way, 0.9 + Stage.Ground(sim.Hunter));
        var flat = new Vector2d(way.X, -way.Z);
        if (flat.Length < 0.2) return plain;
        var ahead = flat.Normalized;
        Vector2d start = MeshBin.ToGame(from), best = plain;
        double weight = 0;
        foreach (var g in sim.Ghosts)
        {
            if (!g.Alive) continue;
            var to = g.Position - start;
            double far = to.Dot(ahead), beside = to.DotPerp(ahead);
            if (far < 1) continue;
            double height = from.Y + way.Y * far / flat.Length - Stage.Ground(g.Position), top = g.Kind is GhostKind.Warden or GhostKind.BellRinger or GhostKind.Drowned ? 1.9 : 1.2;
            double off = Math.Sqrt(beside * beside + Math.Pow(height - Math.Clamp(height, 0, top), 2));
            double t = Math.Clamp((0.75 - off) / 0.35, 0, 1), w = t * t * (3 - 2 * t);
            if (w <= weight) continue;
            weight = w;
            best = start + ahead * (far + 0.35 * (height - 0.9));
        }
        return plain * (1 - weight) + best * weight;
    }

    /// <summary>
    /// The camera sees the fighters under the angle Tilt, which decides how well shapes on the floor can be read. It looks flatter than
    /// that itself (Pitch), so that they stand in the lower half and the picture reaches up to the horizon.
    /// </summary>
    public void Aim(Camera3D cam, Vector2d target, double rise = 0)
    {
        Stage.Look(cam, target, Distance, Tilt, rise);
        cam.RotationDegrees = new Vector3(-Pitch, 0, 0);
    }
}
