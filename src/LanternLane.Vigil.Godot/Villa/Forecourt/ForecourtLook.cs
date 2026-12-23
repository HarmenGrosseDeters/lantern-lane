using Godot;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Every colour and light value of the forecourt, in one place: the shared light of the game is to replace them (the fog and shadow
/// picture of the street, docs/vigil/concepts/gothic/00-street-approach.jpg).
/// </summary>
public static class ForecourtLook
{
    public static readonly Color SkyLow = new(0.776f, 0.816f, 0.573f), SkyHigh = new(0.24f, 0.28f, 0.22f),
        Fog = new(0.639f, 0.694f, 0.494f), Ambient = new(0.54f, 0.52f, 0.62f), Backlight = new(0.72f, 0.80f, 0.56f),
        Fill = new(0.58f, 0.52f, 0.66f), Lantern = new(1.0f, 0.68f, 0.34f), Sheen = new(0.44f, 0.50f, 0.42f);

    public const float AmbientEnergy = 1.7f, BacklightEnergy = 0.5f, FillEnergy = 0.7f, TopEnergy = 0.55f, FogBegin = 17, FogEnd = 150, FogCurve = 0.8f;

    public static readonly Color Stone = new(0.34f, 0.33f, 0.36f), Slate = new(0.25f, 0.24f, 0.31f), Iron = new(0.09f, 0.08f, 0.11f),
        Wood = new(0.40f, 0.30f, 0.23f), Brass = new(0.42f, 0.32f, 0.16f), Cobble = new(0.40f, 0.38f, 0.43f), Flag = new(0.35f, 0.33f, 0.37f),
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
