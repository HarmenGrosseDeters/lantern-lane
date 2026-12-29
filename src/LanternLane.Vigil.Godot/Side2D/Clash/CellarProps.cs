using Godot;
using LanternLane.Vigil.Core.Clash;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>
/// Destructible cellar crates and barrels cropped directly from the painted Cellar/props.png sheet
/// so intact props match the ink linework and lighting of the vaulted cellar.
/// </summary>
public sealed partial class CellarProps : Node2D
{
    private readonly float floorY;
    private readonly float perMetre;
    private readonly Dictionary<int, (Sprite2D Sprite, Sprite2D Shadow, bool Broken, bool Crate)> views = new();
    private Texture2D sheet = null!;
    private AtlasTexture crateTex = null!, barrelTex = null!;
    private GradientTexture2D shadowTex = null!;
    private IReadOnlyList<CellarProp> props = [];

    public CellarProps(float floorY, float perMetre)
    {
        this.floorY = floorY;
        this.perMetre = perMetre;
        ZIndex = -1;
    }

    public override void _Ready()
    {
        sheet = PuppetArt.Smooth("res://Side2D/Clash/Cellar/props.png");
        crateTex = new AtlasTexture { Atlas = sheet, Region = new Rect2(1426, 144, 182, 194) };
        barrelTex = new AtlasTexture { Atlas = sheet, Region = new Rect2(807, 4, 318, 328) };
        shadowTex = new GradientTexture2D
        {
            Width = 128, Height = 64, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
            Gradient = new Gradient { Offsets = [0, 0.55f, 1], Colors = [new Color(0.02f, 0.015f, 0.03f, 0.72f), new Color(0.02f, 0.015f, 0.03f, 0.32f), new Color(0.02f, 0.015f, 0.03f, 0)] }
        };
        Sync();
    }

    public void UpdateProps(IReadOnlyList<CellarProp> current)
    {
        props = current;
        if (IsInsideTree() && sheet is not null) Sync();
    }

    private void Sync()
    {
        foreach (var p in props)
        {
            float cx = (float)p.X * perMetre;
            if (!views.TryGetValue(p.Id, out var v))
            {
                float scale = p.Crate ? 0.36f : 0.28f;
                var sh = new Sprite2D
                {
                    Texture = shadowTex,
                    Position = new Vector2(cx, floorY - 2),
                    Scale = new Vector2(p.Crate ? 0.72f : 0.88f, 0.28f),
                    Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
                };
                var sp = new Sprite2D
                {
                    Texture = p.Crate ? crateTex : barrelTex,
                    Centered = false,
                    Scale = Vector2.One * scale,
                    TextureFilter = TextureFilterEnum.LinearWithMipmaps,
                    Modulate = new Color(0.68f, 0.60f, 0.64f),
                    Offset = p.Crate ? new Vector2(-91, -184) : new Vector2(-159, -314),
                    Position = new Vector2(cx, floorY - 12)
                };
                AddChild(sh);
                AddChild(sp);
                v = (sp, sh, p.Broken, p.Crate);
                views[p.Id] = v;
            }
            v.Sprite.Visible = !p.Broken;
            v.Shadow.Modulate = p.Broken ? new Color(1, 1, 1, 0.45f) : Colors.White;
            views[p.Id] = (v.Sprite, v.Shadow, p.Broken, p.Crate);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        var woodDark = new Color(0.14f, 0.09f, 0.06f);
        var woodMid = new Color(0.24f, 0.15f, 0.095f);
        var woodRim = new Color(0.36f, 0.23f, 0.14f);
        foreach (var p in props)
        {
            if (!p.Broken) continue;
            float cx = (float)p.X * perMetre;
            for (int i = -3; i <= 3; i++)
            {
                float ox = i * 9 + (p.Id % 2 == 0 ? 2 : -2);
                float ang = i * 0.38f + (p.Id % 3) * 0.18f;
                float len = i == 0 ? 18 : 13;
                var a = new Vector2(cx + ox - MathF.Cos(ang) * len, floorY - 3 - MathF.Sin(ang) * 3);
                var b = new Vector2(cx + ox + MathF.Cos(ang) * len, floorY - 3 + MathF.Sin(ang) * 3);
                DrawLine(a, b, i % 2 == 0 ? woodDark : woodMid, 4.2f, true);
                DrawLine(a + new Vector2(0, -1.2f), b + new Vector2(0, -1.2f), woodRim, 1.0f, true);
            }
        }
    }
}
