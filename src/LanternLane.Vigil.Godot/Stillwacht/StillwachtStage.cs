using Godot;

namespace LanternLane.Vigil.Godot.Stillwacht;

/// <summary>
/// Hand-painted 2D gothic night alley &amp; Act-2 belfry courtyard stage ("Tusche &amp; Laternenlicht")
/// with drifting mist shader, flickering amber streetlamp PointLight2D pools, and live Alarm glow.
/// </summary>
public sealed partial class StillwachtStage : Node2D
{
    public const float GroundY = 468f;
    public static readonly Vector2 Screen = new(1280f, 720f);

    private sealed record VenueLighting(Vector2[] Lamps, Color LampColor, float Energy, Color QuietTint);

    private static readonly Dictionary<string, VenueLighting> VenueLights = new(StringComparer.Ordinal)
    {
        ["alley"] = new([new(202f, 252f), new(1085f, 256f)], new(1.0f, 0.68f, 0.26f), 0.86f, new(0.96f, 0.96f, 0.98f)),
        ["canal_bridge"] = new([new(506f, 122f), new(780f, 122f)], new(1.0f, 0.72f, 0.30f), 0.90f, new(0.90f, 0.95f, 1.00f)),
        ["market_square"] = new([new(168f, 228f), new(1108f, 198f)], new(1.0f, 0.66f, 0.24f), 0.88f, new(0.94f, 0.95f, 0.99f)),
        ["sewer_vault"] = new([new(148f, 252f), new(512f, 252f), new(1156f, 258f)], new(1.0f, 0.62f, 0.22f), 0.88f, new(0.92f, 0.96f, 0.92f)),
        ["watchhouse"] = new([new(282f, 362f), new(998f, 362f)], new(1.0f, 0.56f, 0.18f), 1.04f, new(0.98f, 0.93f, 0.90f)),
        ["foundry"] = new([new(370f, 396f), new(695f, 398f), new(1030f, 404f)], new(1.0f, 0.48f, 0.14f), 1.06f, new(1.00f, 0.91f, 0.85f)),
        ["cloister"] = new([new(256f, 294f), new(640f, 294f), new(1012f, 294f)], new(1.0f, 0.74f, 0.34f), 0.82f, new(0.90f, 0.94f, 1.00f)),
        ["rooftops"] = new([new(168f, 348f), new(1124f, 348f)], new(1.0f, 0.60f, 0.20f), 0.96f, new(0.88f, 0.92f, 1.00f)),
        ["clockworks"] = new([new(320f, 184f), new(960f, 184f), new(640f, 240f)], new(1.0f, 0.76f, 0.38f), 0.86f, new(0.94f, 0.95f, 1.00f)),
        ["belfry"] = new([new(468f, 408f), new(808f, 408f)], new(1.0f, 0.58f, 0.20f), 1.04f, new(0.92f, 0.90f, 1.00f))
    };

    private Sprite2D bgSprite = null!;
    private Node2D backdropLayer = null!;
    private ColorRect alarmWash = null!;
    private ColorRect vignetteTop = null!;
    private ColorRect dockScrim = null!;
    private GradientTexture2D radialGlow = null!;
    private readonly List<PointLight2D> lamps = [];
    private readonly List<Sprite2D> halos = [];
    private readonly List<Sprite2D> floorPools = [];
    private double time;
    private float smoothedNoise;
    private string activeVenueId = "";
    private VenueLighting activeLighting = VenueLights["alley"];

    public StillwachtArt? Art { get; set; }
    public Node2D World { get; private set; } = null!;
    public GradientTexture2D RadialGlow => radialGlow;

    public override void _Ready()
    {
        radialGlow = new GradientTexture2D
        {
            Width = 256,
            Height = 256,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
            Gradient = new Gradient
            {
                Offsets = [0f, 0.18f, 0.52f, 1f],
                Colors = [Colors.White, new Color(1f, 1f, 1f, 0.52f), new Color(1f, 1f, 1f, 0.12f), new Color(1f, 1f, 1f, 0f)]
            }
        };

        // 1. Hand-painted 16:9 gothic stage backdrop (10 unique locations across Act 1 & Act 2)
        // Shifted upward (-84 px) so the painted cobblestone/stone floor aligns cleanly at GroundY = 468 above the bottom dock.
        backdropLayer = new Node2D();
        AddChild(backdropLayer);

        bgSprite = new Sprite2D
        {
            Texture = Art?.BgAlley,
            Centered = false,
            Position = new Vector2(-24f, -84f),
            Scale = new Vector2(1.038f, 1.038f),
            TextureFilter = TextureFilterEnum.LinearWithMipmaps
        };
        backdropLayer.AddChild(bgSprite);

        // Subtle atmospheric drifting mist right above the cobblestones
        AddMist(backdropLayer, 285f, 195f, new Color(0.32f, 0.40f, 0.48f, 0.34f), 0.012f, 1.0f);
        AddMist(backdropLayer, 345f, 155f, new Color(0.42f, 0.48f, 0.54f, 0.24f), 0.019f, 2.4f);

        // 2. World layer for arena characters, alley props, sparks & lantern pools
        World = new Node2D { ZIndex = 4 };
        AddChild(World);

        // Subtle dark gradient backdrop behind bottom tactical dock
        dockScrim = new ColorRect
        {
            Position = new Vector2(-60f, GroundY + 14f),
            Size = new Vector2(1400f, 290f),
            Color = new Color(0.04f, 0.038f, 0.045f, 0.96f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 1
        };
        World.AddChild(dockScrim);

        // Soft top vignette so top bar & enemy intent plates remain 100% crisp
        vignetteTop = new ColorRect
        {
            Position = new Vector2(-60f, 0f),
            Size = new Vector2(1400f, 128f),
            Color = new Color(0.02f, 0.022f, 0.032f, 0.42f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 2
        };
        AddChild(vignetteTop);

        // 3 pooled dynamic lantern/brazier light emitters repositioned per venue
        for (int i = 0; i < 3; i++)
        {
            Vector2 lp = new(202f + i * 440f, 252f);
            lamps.Add(AddLight(World, lp, new Color(1.0f, 0.68f, 0.26f), 0.85f, 3.8f));
            halos.Add(AddHalo(World, lp, 148f, new Color(1.0f, 0.64f, 0.22f, 0.26f)));
            floorPools.Add(AddHalo(World, new Vector2(lp.X, GroundY - 6f), 192f, new Color(1.0f, 0.64f, 0.22f, 0.14f)));
        }
        ApplyVenue("alley");

        // Subtle red-crimson alarm atmospheric pulse across the sky when Noise >= 8
        alarmWash = new ColorRect
        {
            Position = new Vector2(-60f, -20f),
            Size = new Vector2(1400f, 520f),
            Color = new Color(0.80f, 0.14f, 0.12f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 3
        };
        AddChild(alarmWash);
    }

    private void ApplyVenue(string venueId)
    {
        if (string.IsNullOrEmpty(venueId)) venueId = "alley";
        activeVenueId = venueId;
        activeLighting = VenueLights.GetValueOrDefault(venueId) ?? VenueLights["alley"];
        if (Art is not null) bgSprite.Texture = Art.GetVenueBackdrop(venueId);

        var pts = activeLighting.Lamps;
        for (int i = 0; i < lamps.Count; i++)
        {
            bool active = i < pts.Length;
            lamps[i].Visible = active;
            halos[i].Visible = active;
            floorPools[i].Visible = active;
            if (active)
            {
                lamps[i].Position = pts[i];
                halos[i].Position = pts[i];
                floorPools[i].Position = new Vector2(pts[i].X, GroundY - 6f);
            }
        }
    }

    public void UpdateAtmosphere(string venueId, int noise, Vector2 shake, float dt)
    {
        time += dt;
        if (!string.Equals(venueId, activeVenueId, StringComparison.Ordinal))
            ApplyVenue(venueId);

        smoothedNoise = Mathf.Lerp(smoothedNoise, noise, 1f - Mathf.Exp(-5f * dt));

        float swayX = Mathf.Sin((float)time * 0.24f) * 6f;
        backdropLayer.Position = new Vector2(swayX * 0.35f, 0f) + shake * 0.55f;
        World.Position = shake;

        float alarmT = Mathf.Clamp((smoothedNoise - 6f) / 6f, 0f, 1f);
        Color alarmTint = new(1.0f, 0.72f, 0.66f);
        bgSprite.Modulate = activeLighting.QuietTint.Lerp(alarmTint, alarmT * 0.55f);

        float pulse = 0.5f + 0.5f * Mathf.Sin((float)time * 5.2f);
        alarmWash.Color = new Color(0.82f, 0.14f, 0.12f, alarmT * (0.07f + 0.10f * pulse));

        Color baseLamp = activeLighting.LampColor;
        for (int i = 0; i < lamps.Count; i++)
        {
            if (!lamps[i].Visible) continue;
            float flicker = 0.07f * Mathf.Sin((float)time * 8.2f + i * 2.1f) + 0.04f * Mathf.Sin((float)time * 22.5f + i);
            lamps[i].Energy = activeLighting.Energy + flicker;
            Color shifted = new(baseLamp.R, Mathf.Max(0.15f, baseLamp.G - alarmT * 0.20f), Mathf.Max(0.08f, baseLamp.B - alarmT * 0.10f));
            lamps[i].Color = shifted;
            halos[i].Modulate = shifted with { A = 0.25f + flicker * 0.5f };
            floorPools[i].Modulate = shifted with { A = 0.14f + flicker * 0.25f };
        }
    }

    private static void AddMist(Node parent, float y, float tall, Color colour, float speed, float offset)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/mist.gdshader") };
        m.SetShaderParameter("colour", colour);
        m.SetShaderParameter("speed", speed);
        m.SetShaderParameter("offset", offset * 3.7f);
        parent.AddChild(new ColorRect
        {
            Position = new Vector2(-180f, y),
            Size = new Vector2(1640f, tall),
            Material = m,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
    }

    private PointLight2D AddLight(Node parent, Vector2 at, Color colour, float energy, float metres)
    {
        var l = new PointLight2D
        {
            Position = at,
            Texture = radialGlow,
            Color = colour,
            Energy = energy,
            TextureScale = metres * 2f * 96f / 256f
        };
        parent.AddChild(l);
        return l;
    }

    private Sprite2D AddHalo(Node parent, Vector2 at, float radius, Color colour)
    {
        var s = new Sprite2D
        {
            Texture = radialGlow,
            Position = at,
            Scale = Vector2.One * radius / 128f,
            Modulate = colour,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
        };
        parent.AddChild(s);
        return s;
    }
}
