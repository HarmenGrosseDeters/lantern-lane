using Godot;
using LanternLane.Vigil.Core.Loop;
using LanternLane.Vigil.Godot.Side2D.Clash;

namespace LanternLane.Vigil.Godot.Side2D.Loop;

/// <summary>
/// Holds the 3 painted rooms of Trial B (Porch, Dining Hall, Boiler Cellar), reusing existing art packs
/// and DeepCellar with unified atmospheric lighting, rain, and slanted Gothic window moonbeams.
/// </summary>
public sealed partial class LoopStage : Node2D
{
    private const float PerMetre = SideStage.PerMetre, Floor = SideStage.Ground + 12;

    private Node2D porch = null!, dining = null!, cellarWrap = null!;
    private Sprite2D porchGateShut = null!, porchGateOpen = null!, cellarGateShut = null!, cellarGateOpen = null!;
    private Sprite2D brazierHalo = null!;
    private PointLight2D brazierLight = null!, cellarGateLight = null!;
    private Node2D rain = null!, porchBrazier = null!;
    private float rainTime;
    private readonly List<Sprite2D> parallax = new();
    private readonly List<float> parallaxSpeed = new();

    public DeepCellar Deep { get; private set; } = null!;
    public Vector2 BrazierPos => new((float)LoopWorld.BrazierX * PerMetre, Floor - 64);

    public override void _Ready()
    {
        BuildPorch();
        BuildDining();
        BuildCellar();
    }

    private static GradientTexture2D Radial(float[] at, float[] much) => new()
    {
        Width = 256, Height = 256, Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
        Gradient = new Gradient { Offsets = at, Colors = much.Select(m => new Color(1, 1, 1, m)).ToArray() }
    };

    private Sprite2D Pic(Node parent, string path, Vector2 pos, float scale = 1, Color? tint = null, int z = 0)
    {
        var s = new Sprite2D
        {
            Texture = PuppetArt.Smooth(path), Centered = false, Position = pos,
            Scale = Vector2.One * scale, Modulate = tint ?? Colors.White, ZIndex = z,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps
        };
        parent.AddChild(s);
        return s;
    }

    private void BuildPorch()
    {
        porch = new Node2D();
        AddChild(porch);

        // layered gothic skyline & cloister
        var sky = Pic(porch, "res://Side2D/Layers/belfry_storm_skyline.png", new Vector2(-120, -40), 1.32f, new Color(0.72f, 0.78f, 0.96f), -6);
        parallax.Add(sky); parallaxSpeed.Add(0.22f);
        var far = Pic(porch, "res://Side2D/Layers/ori_viaduct_far.png", new Vector2(-120, -30), 1.28f, new Color(0.68f, 0.74f, 0.90f), -5);
        parallax.Add(far); parallaxSpeed.Add(0.42f);
        Pic(porch, "res://Side2D/Layers/ori_cloister_mid.png", new Vector2(-80, -30), 1.25f, new Color(0.84f, 0.82f, 0.92f), -4);
        Pic(porch, "res://Side2D/Layers/ribbon_cobble_moss.png", new Vector2(-100, Floor - 510), 1.28f, new Color(0.78f, 0.74f, 0.84f), -3);
        Pic(porch, "res://Side2D/Layers/prop_streetlamp.png", new Vector2(960, Floor - 440), 0.68f, new Color(0.9f, 0.86f, 0.92f), -2);
        Pic(porch, "res://Side2D/Layers/ori_fg_left.png", new Vector2(-140, -20), 1.05f, new Color(0.42f, 0.42f, 0.50f), 8);
        Pic(porch, "res://Side2D/Layers/ori_fg_right.png", new Vector2(1260, -20), 1.05f, new Color(0.42f, 0.42f, 0.50f), 8);

        // locked iron shortcut gate back to the Cellar
        var gatePos = new Vector2((float)LoopWorld.PorchGateX * PerMetre - 88, Floor - 270);
        porchGateOpen = Pic(porch, "res://Side2D/Lure/Rooms/door_open.png", gatePos, 0.96f, new Color(0.95f, 0.82f, 0.72f), -2);
        porchGateShut = Pic(porch, "res://Side2D/Lure/Rooms/door_shut.png", gatePos, 0.96f, new Color(0.78f, 0.78f, 0.88f), -2);
        Pic(porch, "res://Side2D/Lure/Rooms/grille.png", gatePos + new Vector2(18, -32), 0.48f, new Color(0.65f, 0.68f, 0.78f), -1);

        // right entrance doorway leading into the Dining Hall
        Pic(porch, "res://Side2D/Lure/Rooms/door_open.png", new Vector2((float)LoopWorld.PorchRight * PerMetre - 130, Floor - 266), 0.94f, new Color(0.9f, 0.84f, 0.80f), -2);

        // painted iron Checkpoint Lantern Brazier with wrought-iron rim, coals, and flickering flame
        var brazier = new Node2D { Position = new Vector2((float)LoopWorld.BrazierX * PerMetre, Floor), ZIndex = -1 };
        brazier.Draw += () =>
        {
            var iron = new Color(0.09f, 0.08f, 0.11f);
            var ironMid = new Color(0.24f, 0.20f, 0.20f);
            var rim = new Color(0.46f, 0.36f, 0.28f);
            brazier.DrawLine(new Vector2(-24, 2), new Vector2(-11, -46), iron, 7, true);
            brazier.DrawLine(new Vector2(24, 2), new Vector2(11, -46), iron, 7, true);
            brazier.DrawLine(new Vector2(0, 2), new Vector2(0, -46), ironMid, 6, true);
            brazier.DrawLine(new Vector2(-17, -20), new Vector2(17, -20), iron, 4, true);
            brazier.DrawColoredPolygon([new(-32, -58), new(32, -58), new(20, -42), new(-20, -42)], iron);
            brazier.DrawLine(new Vector2(-32, -58), new Vector2(32, -58), rim, 2.5f, true);
            brazier.DrawLine(new Vector2(-28, -66), new Vector2(28, -66), iron, 4, true);
            brazier.DrawColoredPolygon([new(-20, -58), new(20, -58), new(12, -64), new(-12, -64)], new Color(0.95f, 0.38f, 0.10f));
            float sway = Mathf.Sin(rainTime * 9.5f) * 3.5f;
            brazier.DrawColoredPolygon([new(-16, -60), new(16, -60), new(sway + 4, -92), new(sway - 6, -78)], new Color(1.0f, 0.56f, 0.14f, 0.92f));
            brazier.DrawColoredPolygon([new(-9, -60), new(9, -60), new(sway * 0.7f, -84)], new Color(1.0f, 0.90f, 0.56f, 0.95f));
        };
        porch.AddChild(brazier);
        porchBrazier = brazier;

        var radial = Radial([0, 0.20f, 0.55f, 1], [1, 0.60f, 0.16f, 0]);
        brazierHalo = new Sprite2D
        {
            Texture = radial, Position = BrazierPos, Scale = Vector2.One * 1.4f,
            Modulate = new Color(1.0f, 0.62f, 0.24f, 0.42f), ZIndex = 4,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
        };
        porch.AddChild(brazierHalo);
        brazierLight = new PointLight2D { Position = BrazierPos, Texture = radial, Color = new Color(1.0f, 0.66f, 0.30f), Energy = 1.25f, TextureScale = 3.8f };
        porch.AddChild(brazierLight);
        porch.AddChild(new PointLight2D { Position = new Vector2(1040, 210), Texture = radial, Color = new Color(0.75f, 0.80f, 1.0f), Energy = 0.72f, TextureScale = 3.2f });

        // subtle diagonal rain
        rain = new Node2D { ZIndex = 9, Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded } };
        rain.Draw += DrawRain;
        porch.AddChild(rain);
    }

    private void DrawRain()
    {
        var c = new Color(0.68f, 0.78f, 0.96f, 0.20f);
        for (int i = 0; i < 65; i++)
        {
            float sx = ((i * 97 + rainTime * 220) % 1760) - 120;
            float sy = ((i * 151 + rainTime * 760) % 820) - 80;
            rain.DrawLine(new Vector2(sx, sy), new Vector2(sx - 10, sy + 32), c, 1.2f, true);
        }
    }

    private void BuildDining()
    {
        dining = new Node2D();
        AddChild(dining);
        Pic(dining, "res://Side2D/Lure/Rooms/dining_wall.png", new Vector2(-60, 0), 1.0f, Colors.White, -4);
        var radial = Radial([0, 0.16f, 0.45f, 1], [1, 0.68f, 0.22f, 0]);
        // 3 slanted moonlight shafts through the tall Gothic windows
        foreach (float wx in new[] { 5.55f, 9.68f, 13.15f })
        {
            float x = wx * PerMetre;
            var shaft = new Polygon2D
            {
                Polygon = [new(x - 58, 170), new(x + 58, 170), new(x + 210, Floor + 26), new(x - 24, Floor + 26)],
                VertexColors = [new(0.56f, 0.74f, 1.0f, 0.20f), new(0.56f, 0.74f, 1.0f, 0.20f), new(0.46f, 0.66f, 0.96f, 0.0f), new(0.46f, 0.66f, 0.96f, 0.0f)],
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded },
                ZIndex = -1
            };
            dining.AddChild(shaft);
            dining.AddChild(new PointLight2D { Position = new Vector2(x + 30, 320), Texture = radial, Color = new Color(0.52f, 0.72f, 1.0f), Energy = 0.85f, TextureScale = 3.2f });
        }
        Pic(dining, "res://Side2D/Lure/Rooms/chandelier_out.png", new Vector2(8.6f * PerMetre - 105, -108), 0.63f, new Color(0.86f, 0.86f, 0.92f), -2);
        Pic(dining, "res://Side2D/Lure/Rooms/dining_table.png", new Vector2(8.95f * PerMetre - 320, Floor - 196), 1.0f, new Color(0.88f, 0.82f, 0.84f), -2);
        Pic(dining, "res://Side2D/Lure/Rooms/door_open.png", new Vector2(16.15f * PerMetre - 90, Floor - 280 - 22), 0.96f, Colors.White, -2);
        Pic(dining, "res://Side2D/Lure/Rooms/door_open.png", new Vector2(1.4f * PerMetre - 90, Floor - 280), 0.96f, new Color(0.82f, 0.86f, 0.98f), -2);
        // raised stone gallery step matching LoopWorld.FloorHeight(x)
        var step = new Node2D { ZIndex = -1 };
        step.Draw += () =>
        {
            Vector2[] poly =
            [
                new(10.2f * PerMetre, Floor + 4),
                new(11.2f * PerMetre, Floor - 0.22f * PerMetre + 4),
                new(18.0f * PerMetre, Floor - 0.22f * PerMetre + 4),
                new(18.0f * PerMetre, Floor + 180),
                new(10.2f * PerMetre, Floor + 180)
            ];
            step.DrawColoredPolygon(poly, new Color(0.16f, 0.14f, 0.19f));
            step.DrawPolyline([poly[0], poly[1], poly[2]], new Color(0.46f, 0.44f, 0.56f), 3.0f, true);
        };
        dining.AddChild(step);
    }

    private void BuildCellar()
    {
        cellarWrap = new Node2D();
        AddChild(cellarWrap);
        Deep = new DeepCellar();
        cellarWrap.AddChild(Deep);
        var radial = Radial([0, 0.20f, 0.55f, 1], [1, 0.55f, 0.15f, 0]);
        var gatePos = new Vector2((float)LoopWorld.CellarGateX * PerMetre - 64, Floor - 266);
        cellarGateOpen = Pic(cellarWrap, "res://Side2D/Lure/Rooms/door_open.png", gatePos, 0.95f, new Color(1.0f, 0.82f, 0.60f), 1);
        cellarGateShut = Pic(cellarWrap, "res://Side2D/Lure/Rooms/door_shut.png", gatePos, 0.95f, new Color(0.68f, 0.66f, 0.74f), 1);
        cellarGateLight = new PointLight2D { Position = gatePos + new Vector2(85, 130), Texture = radial, Color = new Color(1.0f, 0.68f, 0.34f), Energy = 0, TextureScale = 2.6f };
        cellarWrap.AddChild(cellarGateLight);
    }

    public void UpdateRoom(LoopWorld w, float camX, float dt, Vector2 rootPos, float zoom)
    {
        rainTime += dt;
        porch.Visible = w.Room == LoopRoomId.Porch;
        dining.Visible = w.Room == LoopRoomId.DiningHall;
        cellarWrap.Visible = w.Room == LoopRoomId.Cellar;
        porch.Position = dining.Position = rootPos;
        porch.Scale = dining.Scale = Vector2.One * zoom;
        cellarGateOpen.Position = cellarGateShut.Position = rootPos + new Vector2((float)LoopWorld.CellarGateX * PerMetre - 64, Floor - 266) * zoom;
        cellarGateOpen.Scale = cellarGateShut.Scale = Vector2.One * (0.95f * zoom);
        cellarGateLight.Position = cellarGateOpen.Position + new Vector2(85, 130) * zoom;

        if (w.Room == LoopRoomId.Porch)
        {
            porchGateOpen.Visible = w.ShortcutUnlocked;
            porchGateShut.Visible = !w.ShortcutUnlocked;
            float flicker = 0.85f + 0.15f * Mathf.Sin(rainTime * 11.3f) + 0.08f * Mathf.Sin(rainTime * 23.1f);
            float lit = w.BrazierLit ? flicker : 0.22f;
            brazierLight.Energy = 1.3f * lit;
            brazierHalo.Modulate = new Color(1.0f, 0.62f, 0.24f, 0.45f * lit);
            for (int i = 0; i < parallax.Count; i++)
                parallax[i].Position = new Vector2(-120 + (camX - 7.5f) * PerMetre * (1 - parallaxSpeed[i]) * 0.18f, i == 0 ? -40 : -30);
            porchBrazier.QueueRedraw();
            rain.QueueRedraw();
        }
        else if (w.Room == LoopRoomId.Cellar)
        {
            cellarGateOpen.Visible = w.ShortcutUnlocked;
            cellarGateShut.Visible = !w.ShortcutUnlocked;
            cellarGateLight.Energy = w.ShortcutUnlocked ? 0.95f : 0;
        }
    }
}
