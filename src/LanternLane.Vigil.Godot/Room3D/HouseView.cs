using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Puts the facets of houses into two bins, one lit by the room (the stone shader) and one that shines by itself, so that any number of
/// houses in them costs two draw calls.
/// </summary>
public static class HouseView
{
    public static Color Colour(HousePart p) => p switch
    {
        HousePart.Stone => new(0.52f, 0.52f, 0.56f),
        HousePart.Wall => new(0.84f, 0.76f, 0.62f),
        HousePart.Timber => new(0.23f, 0.15f, 0.10f),
        HousePart.Roof => new(0.66f, 0.40f, 0.36f),
        HousePart.RoofDark => new(0.30f, 0.19f, 0.21f),
        HousePart.Door => new(0.34f, 0.20f, 0.11f),
        HousePart.DarkGlass => new(0.07f, 0.09f, 0.15f),
        _ => new(1.0f, 0.68f, 0.28f)
    };

    /// <param name="place">Where a point of the house stands in the room.</param>
    /// <param name="turn">The same for a direction.</param>
    public static void Add(MeshBin solid, MeshBin glow, IEnumerable<HouseFacet> facets, Func<Vector3d, Vector3d> place, Func<Vector3d, Vector3d> turn, int seed = 7)
    {
        var rough = new RandomNumberGenerator { Seed = (ulong)seed };
        foreach (var f in facets)
        {
            var c = f.Tint is { } t ? new Color(t.x, t.y, t.z) : Colour(f.Part);
            bool shines = f.Part == HousePart.Glass;
            float k = f.Shade * (shines || f.Part == HousePart.Roof ? 1f : 0.94f + 0.12f * rough.Randf());
            (shines ? glow : solid).Tri(place(f.A), place(f.B), place(f.C), turn(f.Outward), new Color(c.R * k, c.G * k, c.B * k));
        }
    }
}
