using Godot;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Palette and atmosphere for the Conservatory (docs/vigil/concepts/gothic/05-conservatory.jpg).
/// Built directly on <see cref="Gloom"/> and <see cref="Surfaces"/>: sickly yellow-green fog outside
/// the tall glasshouse arches, deep violet shadows, wet blue-grey flagstones, aged brass heating pipes,
/// moss-choked stone planters, and green conservatory lamps (amber stays reserved for the hunter's lantern).
/// A vertex colour around 0.6 grey leaves a painted surface texture untinted.
/// </summary>
public static class ConservatoryLook
{
    public static readonly Color FogMid = Gloom.FogMid;
    public static readonly Color FogBright = Gloom.FogBright;
    public static readonly Color VioletShadow = Gloom.Violet;

    // Tints applied over Surfaces.Of(...) painted textures (0.60 grey = untinted; matches Gloom.Stone/Carved/Slab)
    public static readonly Color StoneWall = Gloom.Stone;
    public static readonly Color StonePlain = Gloom.Carved;
    public static readonly Color SlabLight = Gloom.Slab;
    public static readonly Color SlabDark = new(0.56f, 0.58f, 0.62f);
    public static readonly Color Iron = new(0.56f, 0.58f, 0.62f);
    public static readonly Color IronDark = new(0.42f, 0.44f, 0.48f);
    public static readonly Color Brass = new(0.64f, 0.62f, 0.56f);
    public static readonly Color WoodDoor = new(0.58f, 0.55f, 0.53f);
    public static readonly Color SoilMoss = new(0.60f, 0.62f, 0.56f);
    public static readonly Color DeadFern = new(0.54f, 0.62f, 0.42f);
    public static readonly Color DeadVine = new(0.46f, 0.43f, 0.36f);
    public static readonly Color Terracotta = new(0.66f, 0.40f, 0.30f);
    public static readonly Color MirrorGlass = new(0.74f, 0.84f, 0.82f);

    // Conservatory lamps burn sickly green (never amber — amber stays solely with the hunter's lantern)
    public static readonly Color GreenLampGlow = new(0.68f, 0.88f, 0.46f);
    public static readonly Color GreenLampLight = new(0.66f, 0.88f, 0.42f);
    public static readonly Color GlassTint = new(0.28f, 0.38f, 0.32f, 0.22f);
    public static readonly Color LightningColor = new(0.78f, 0.90f, 0.96f);
}
