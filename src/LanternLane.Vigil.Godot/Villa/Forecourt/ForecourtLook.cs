using Godot;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// What the forecourt adds to the villa's shared look (<see cref="Gloom"/>, <see cref="Surfaces"/>): the open sky over a yard, and the
/// tints of its meshes. A tint of 0.6 grey leaves a surface's picture as it is.
/// </summary>
public static class ForecourtLook
{
    public static readonly Color Ambient = new(0.52f, 0.44f, 0.58f);
    public static readonly Color SkyLow = Gloom.FogBright, SkyHigh = new(0.24f, 0.28f, 0.22f), Fog = Gloom.FogMid;
    /// <summary>The cold white of lightning.</summary>
    public static readonly Color Lightning = new(0.66f, 0.72f, 0.86f);

    public const float FogBegin = 14, FogEnd = 110, FogCurve = 0.85f, SkylightEnergy = 0.35f, AmbientEnergy = 0.95f;

    public static readonly Color Stone = new(0.38f, 0.39f, 0.39f), Slate = new(0.46f, 0.44f, 0.43f), Iron = new(0.34f, 0.38f, 0.44f),
        Wood = new(0.22f, 0.20f, 0.20f), Brass = new(0.38f, 0.40f, 0.38f), Cobble = new(0.48f, 0.49f, 0.50f), Flag = new(0.45f, 0.46f, 0.47f),
        Pane = new(0.045f, 0.050f, 0.065f), LitPane = new(0.62f, 0.74f, 0.42f);

    public static Color Of(HousePart p) => p switch
    {
        HousePart.Roof => Slate,
        HousePart.RoofDark => Slate * 0.7f,
        HousePart.Timber => Iron,
        HousePart.Door => Wood,
        HousePart.Glass => LitPane,
        HousePart.DarkGlass => Pane,
        _ => Stone
    };
}
