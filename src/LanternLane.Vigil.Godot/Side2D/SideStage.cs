using Godot;

namespace LanternLane.Vigil.Godot.Side2D;

/// <summary>
/// The place: painted layers, each moving with the camera by its own share, with fog between them so that figures stand out.
/// The far ones move little, the ones in front of the figures more than the ground.
/// </summary>
public sealed partial class SideStage : Node2D
{
    public const float PerMetre = 104, Ground = 596;
    public static readonly Vector2 Screen = new(1280, 720);

    private readonly List<(Node2D Layer, float Share)> layers = new();
    private readonly List<PointLight2D> lamps = new();
    private GradientTexture2D round = null!;
    private double time;

    /// <summary>What moves with the ground: figures, lights and sparks belong in here.</summary>
    public Node2D World { get; private set; } = null!;
    public GradientTexture2D Round => round;

    public override void _Ready()
    {
        round = new GradientTexture2D
        {
            Width = 256, Height = 256, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
            Gradient = new Gradient { Offsets = [0, 0.18f, 0.5f, 1], Colors = [Colors.White, new Color(1, 1, 1, 0.55f), new Color(1, 1, 1, 0.14f), new Color(1, 1, 1, 0)] }
        };

        var sky = Layer(0.05f);
        Picture(sky, "belfry_storm_skyline", new Vector2(-40, -45), 1.06f, new Color(0.92f, 1.0f, 0.86f));
        Mist(sky, 380, 240, new Color(0.66f, 0.80f, 0.50f, 0.55f), 0.006f, 1);

        var town = Layer(0.22f);
        Row(town, "skyline_mid_gables", 120, 0.78f, 3, new Color(0.42f, 0.52f, 0.42f, 0.92f));
        Mist(town, 330, 290, new Color(0.62f, 0.76f, 0.48f, 0.85f), 0.010f, 2);

        var bridge = Layer(0.45f);
        Row(bridge, "ori_viaduct_far", 150, 0.72f, 4, new Color(0.62f, 0.74f, 0.64f));
        Mist(bridge, 300, 310, new Color(0.60f, 0.74f, 0.47f, 0.90f), 0.014f, 3);

        var cloister = Layer(0.90f);
        Row(cloister, "ori_cloister_mid", Ground - 8 - 742 * 0.90f, 0.90f, 3, new Color(0.80f, 0.86f, 0.84f));
        Mist(cloister, 250, 350, new Color(0.58f, 0.72f, 0.46f, 0.62f), 0.018f, 4);

        World = Layer(1);
        Row(World, "ribbon_cobble_moss", Ground - 340 * 0.95f, 0.95f, 3, new Color(0.62f, 0.66f, 0.66f));
        foreach (float x in new[] { 4.4f, 13.6f })
        {
            var lamp = Picture(World, "prop_streetlamp", new Vector2(x * PerMetre - 82 * 0.70f, Ground - 14 - 661 * 0.70f), 0.70f, new Color(0.72f, 0.72f, 0.75f));
            lamp.LightMask = 0;
            lamps.Add(Light(World, new Vector2(x * PerMetre, Ground - 14 - 520 * 0.70f), new Color(1, 0.62f, 0.26f), 0.85f, 4.2f));
            Halo(World, new Vector2(x * PerMetre, Ground - 14 - 515 * 0.70f), 150, new Color(1.0f, 0.55f, 0.18f, 0.40f));
        }
        Picture(World, "prop_gargoyle_plinth", new Vector2(-1.05f * PerMetre, Ground + 8 - 600 * 0.62f), 0.62f, new Color(0.72f, 0.76f, 0.74f), true);
        Picture(World, "prop_gargoyle_plinth", new Vector2(17.65f * PerMetre, Ground + 8 - 600 * 0.62f), 0.62f, new Color(0.72f, 0.76f, 0.74f));

        // in front of the figures: only at the edges and below their feet
        var front = Layer(1.28f);
        front.ZIndex = 20;
        var dark = new Color(0.30f, 0.34f, 0.36f);
        Picture(front, "ori_fg_left", new Vector2(-190, -60), 1.06f, dark).LightMask = 0;
        Picture(front, "ori_fg_right", new Vector2(18.0f * PerMetre * 1.28f - 262, -60), 1.06f, dark).LightMask = 0;
        for (int i = 0; i < 7; i++)
        {
            float x = 330 + i * 290 + 70 * Mathf.Sin(i * 2.7f);
            Picture(front, "foliage_fern_tuft", new Vector2(x, 652 + 10 * Mathf.Sin(i * 4.1f)), 0.42f + 0.08f * Mathf.Sin(i * 1.9f), new Color(0.16f, 0.19f, 0.17f), i % 2 == 0).LightMask = 0;
        }
    }

    private Node2D Layer(float share)
    {
        var n = new Node2D();
        AddChild(n);
        layers.Add((n, share));
        return n;
    }

    private static Sprite2D Picture(Node parent, string name, Vector2 at, float size, Color tint, bool mirrored = false)
    {
        var s = new Sprite2D
        {
            Texture = PuppetArt.Smooth($"res://Side2D/Layers/{name}.png"), Centered = false, Position = at, Scale = new Vector2(size, size),
            Modulate = tint, FlipH = mirrored, TextureFilter = TextureFilterEnum.LinearWithMipmaps
        };
        parent.AddChild(s);
        return s;
    }

    /// <summary>The same picture again and again, every second one mirrored, so that no seam shows.</summary>
    private static void Row(Node parent, string name, float y, float size, int count, Color tint)
    {
        var texture = PuppetArt.Smooth($"res://Side2D/Layers/{name}.png");
        float wide = texture.GetWidth() * size;
        for (int i = 0; i < count; i++)
            parent.AddChild(new Sprite2D
            {
                Texture = texture, Centered = false, Position = new Vector2(-420 + i * (wide - 1), y), Scale = new Vector2(size, size), Modulate = tint,
                FlipH = i % 2 == 1, TextureFilter = TextureFilterEnum.LinearWithMipmaps
            });
    }

    private static void Mist(Node parent, float y, float tall, Color colour, float speed, float offset)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/mist.gdshader") };
        m.SetShaderParameter("colour", colour);
        m.SetShaderParameter("speed", speed);
        m.SetShaderParameter("offset", offset * 3.7f);
        parent.AddChild(new ColorRect { Position = new Vector2(-400, y), Size = new Vector2(3000, tall), Material = m, MouseFilter = Control.MouseFilterEnum.Ignore });
    }

    public PointLight2D Light(Node parent, Vector2 at, Color colour, float energy, float metres)
    {
        var l = new PointLight2D { Position = at, Texture = round, Color = colour, Energy = energy, TextureScale = metres * 2 * PerMetre / 256 };
        parent.AddChild(l);
        return l;
    }

    public Sprite2D Halo(Node parent, Vector2 at, float radius, Color colour)
    {
        var s = new Sprite2D
        {
            Texture = round, Position = at, Scale = Vector2.One * radius / 128, Modulate = colour,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
        };
        parent.AddChild(s);
        return s;
    }

    /// <summary>left: the left edge of the picture, in pixels of the ground.</summary>
    public void Look(float left, Vector2 shake, double dt)
    {
        time += dt;
        foreach (var (layer, share) in layers) layer.Position = new Vector2(-left * share, 0) + shake * share;
        for (int i = 0; i < lamps.Count; i++)
            lamps[i].Energy = 0.85f + 0.06f * Mathf.Sin((float)time * 9 + i * 2) + 0.05f * Mathf.Sin((float)time * 23 + i);
    }

    public static Vector2 At(double x, double y) => new((float)x * PerMetre, Ground - (float)y * PerMetre);
}
