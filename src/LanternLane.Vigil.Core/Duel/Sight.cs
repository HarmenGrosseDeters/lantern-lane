using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>What the camera must always be able to see, and how far a high shaft stands in its way. The rules of the fight do not depend on it.</summary>
public static class Sight
{
    /// <summary>The fighters, the place between two that are close, and where a blow will land, each with its height.</summary>
    public static IEnumerable<(Vector2d At, double Height)> Matters(DuelSimulation sim)
    {
        yield return (sim.Hunter, 0.9);
        foreach (var f in sim.Flying) yield return (f.To, 0);
        foreach (var g in sim.Ghosts)
        {
            if (!g.Alive) continue;
            yield return (g.Position, 0.9);
            if ((g.Position - sim.Hunter).Length < 6) yield return ((g.Position + sim.Hunter) / 2, 0.4);
            if (g is { Mood: GhostMood.Windup or GhostMood.Attack, Attack: { } attack })
                foreach (var p in sim.Swing(g, attack, 1)) yield return (VigilLevelGeometry.ComputeCentroid(p.Outer), 0);
        }
    }

    /// <summary>
    /// How far a shaft hides that place from the camera: 0 not at all, 1 fully. The shaft stands on a foot of the given height; what is
    /// seen past the foot alone is no matter of the shaft.
    /// </summary>
    public static double Hides(Vector2d camera, double cameraHeight, Vector2d shaft, double reach, double foot, Vector2d place, double height)
    {
        Vector2d way = place - camera, to = shaft - camera;
        double far = way.Length;
        if (far < 1e-6) return 0;
        double along = to.Dot(way) / far;
        if (along < 0.5 || along > far - 0.3) return 0;
        // 0.9 above the place is still part of a figure
        if (cameraHeight + (height + 0.9 - cameraHeight) * along / far < foot - 0.3) return 0;
        // measured where the place is, so that near and far shafts open alike
        double beside = (Math.Abs(to.DotPerp(way)) / far - reach) * far / along;
        double t = Math.Clamp((1.3 - beside) / 0.9, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
