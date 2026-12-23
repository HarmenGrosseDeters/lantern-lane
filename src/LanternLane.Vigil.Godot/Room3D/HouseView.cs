using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>How houses are coloured: for Vigil's night with slate or old brick-red roofs, or in the bright colours of day.</summary>
public enum HousePalette { Slate, Rust, Day }

/// <summary>
/// Puts the facets of houses into two bins, one lit by the room (the stone shader) and one that shines by itself, so that any number of
/// houses in them costs two draw calls.
/// </summary>
public static class HouseView
{
    /// <summary>The colour of a part; only the windows stay warm at night.</summary>
    public static Color Colour(HousePart p, HousePalette palette = HousePalette.Slate) => palette == HousePalette.Day ? Day(p) : p switch
    {
        HousePart.Stone => new(0.44f, 0.45f, 0.49f),
        HousePart.Wall => new(0.60f, 0.57f, 0.52f),
        HousePart.Timber => new(0.17f, 0.13f, 0.11f),
        HousePart.Roof => palette == HousePalette.Rust ? new(0.38f, 0.23f, 0.20f) : new(0.31f, 0.31f, 0.33f),
        HousePart.RoofDark => palette == HousePalette.Rust ? new(0.19f, 0.13f, 0.13f) : new(0.15f, 0.15f, 0.17f),
        HousePart.Door => new(0.27f, 0.19f, 0.14f),
        _ => Day(p)
    };

    /// <summary>A painted thing under the night sky: most of its colour is gone.</summary>
    private static Color Muted(Color c)
    {
        float grey = 0.3f * c.R + 0.59f * c.G + 0.11f * c.B;
        return new Color(Mathf.Lerp(grey, c.R, 0.45f) * 0.82f, Mathf.Lerp(grey, c.G, 0.45f) * 0.82f, Mathf.Lerp(grey, c.B, 0.45f) * 0.84f);
    }

    private static Color Day(HousePart p) => p switch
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
    public static void Add(MeshBin solid, MeshBin glow, IEnumerable<HouseFacet> facets, Func<Vector3d, Vector3d> place, Func<Vector3d, Vector3d> turn, int seed = 7, HousePalette palette = HousePalette.Slate)
    {
        var rough = new RandomNumberGenerator { Seed = (ulong)seed };
        foreach (var f in facets)
        {
            bool shines = f.Part == HousePart.Glass;
            var c = Colour(f.Part, palette);
            if (f.Tint is { } t)
            {
                c = new Color(t.x, t.y, t.z);
                if (palette != HousePalette.Day && !shines) c = Muted(c);
            }
            float k = f.Shade * (shines || f.Part == HousePart.Roof ? 1f : 0.94f + 0.12f * rough.Randf());
            (shines ? glow : solid).Tri(place(f.A), place(f.B), place(f.C), turn(f.Outward), new Color(c.R * k, c.G * k, c.B * k));
        }
    }
}
