using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The houses of <see cref="HousePlans"/> in the game's own light, seen at the angle of the flat camera. For pictures only; no level
/// uses it yet.
/// godot res://Room3D/HouseStudy.tscn -- [--house=cottage] [--shot=file.png]
/// </summary>
public partial class HouseStudy : Node3D
{
    private string? shot;
    private int frame;

    public override void _Ready()
    {
        string only = "";
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--house=")) only = a[8..];
        }
        var houses = HousePlans.All.Where(h => only == "" || h.Name == only).ToList();
        for (int i = 0; i < houses.Count; i++)
        {
            // one house in the middle, or all of them in two rows
            var at = houses.Count == 1 ? Vector2d.Zero : new Vector2d((i % 3 - 1) * 18.0, i < 3 ? 17 : 0);
            Raise(houses[i].Name, houses[i].Blocks, at);
        }
        Ground(reach: houses.Count == 1 ? 30 : 46);
        Light(houses.Count);
        Distance(houses.Count == 1 ? 60 : 95);
        var cam = Eye.Low.Camera();
        AddChild(cam);
        cam.Far = 300;
        var (target, far) = houses.Count > 1 ? (new Vector2d(0, 6), 55.0) : (new Vector2d(0, -1), 22.0);
        Stage.Look(cam, target, far, Eye.Low.Tilt);
        cam.RotationDegrees = new Vector3(-(houses.Count > 1 ? 24f : Eye.Low.Pitch), 0, 0);
        cam.Current = true;
    }

    private static Color Colour(HousePart p) => p switch
    {
        HousePart.Stone => new(0.42f, 0.42f, 0.46f),
        HousePart.Wall => new(0.66f, 0.58f, 0.47f),
        HousePart.Timber => new(0.23f, 0.15f, 0.10f),
        HousePart.Roof => new(0.55f, 0.36f, 0.36f),
        HousePart.RoofDark => new(0.30f, 0.19f, 0.21f),
        HousePart.Door => new(0.34f, 0.20f, 0.11f),
        _ => new(1.0f, 0.68f, 0.28f)
    };

    private void Raise(string name, HouseBlock[] blocks, Vector2d at)
    {
        MeshBin solid = new(), glass = new();
        var shift = new Vector3d(at.x, at.y, 0);
        foreach (var block in blocks)
        {
            var house = HouseBuilder.Build(block);
            GD.Print($"house {name}: roof {house.Roof}, {house.GablesBuilt} gables, {house.Facets.Count} triangles, {house.Top:0.0} m high {house.Refusal}");
            var rough = new RandomNumberGenerator { Seed = 7 };
            foreach (var f in house.Facets)
            {
                var c = Colour(f.Part);
                float k = f.Shade * (f.Part is HousePart.Glass or HousePart.Roof ? 1f : 0.94f + 0.12f * rough.Randf());
                (f.Part == HousePart.Glass ? glass : solid).Tri(f.A + shift, f.B + shift, f.C + shift, f.Outward, new Color(c.R * k, c.G * k, c.B * k));
            }
            // warm light falls out of the house
            if (block.Door >= 0)
            {
                Vector2d a = block.Outline[block.Door], b = block.Outline[(block.Door + 1) % block.Outline.Length];
                var d = (b - a).Normalized;
                var front = (a + b) / 2 + new Vector2d(d.y, -d.x) * 1.0 + at;
                AddChild(new OmniLight3D { Position = MeshBin.ToGodot(front, 1.8), LightColor = new Color(1f, 0.6f, 0.3f), LightEnergy = 1.6f, OmniRange = 6, OmniAttenuation = 1.2f });
            }
        }
        var stone = Stage.Shade("stone");
        stone.SetShaderParameter("gloss", 0.2f);
        stone.SetShaderParameter("rough", 0.35f);
        AddChild(solid.Node(stone, true));
        AddChild(glass.Node(new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true }));
    }

    private void Ground(double reach)
    {
        var bin = new MeshBin();
        // cobbles: a grid of uneven stones
        for (int i = -70; i < 70; i++)
            for (int j = -40; j < 60; j++)
            {
                if (new Vector2d(i * 0.8, j * 0.8).Length > reach) continue;
                var p = new Vector2d(i * 0.8 + (j % 2) * 0.4, j * 0.8);
                float k = 0.8f + 0.3f * (float)(StoneMason.Noise(i * 0.7, j * 0.9, 0.5) * 0.5 + 0.5);
                var c = new Color(0.20f * k, 0.21f * k, 0.25f * k);
                Vector3d P(double x, double y) => new(p.x + x, p.y + y, -0.02);
                bin.Tri(P(0, 0), P(0.76, 0), P(0.76, 0.76), new(0, 0, 1), c);
                bin.Tri(P(0, 0), P(0.76, 0.76), P(0, 0.76), new(0, 0, 1), c);
            }
        var m = Stage.Shade("stone");
        m.SetShaderParameter("gloss", 0.3f);
        AddChild(bin.Node(m));
    }

    private void Light(int houses)
    {
        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.035f, 0.055f, 0.11f),
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.52f, 0.60f, 0.78f),
            AmbientLightEnergy = 0.55f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
            GlowEnabled = true,
            GlowIntensity = 0.55f,
            GlowBloom = 0.02f,
            FogEnabled = true,
            FogLightColor = new Color(0.07f, 0.10f, 0.18f),
            FogDensity = houses > 1 ? 0.003f : 0.005f
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-48, -28, 0), LightColor = new Color(0.68f, 0.78f, 1f), LightEnergy = 1.5f,
            ShadowEnabled = true, DirectionalShadowMaxDistance = 120
        });
    }

    /// <summary>The painted night of the choir (moon, ridges, a village), bent around the north.</summary>
    private void Distance(float r)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        const int n = 48;
        float low = -0.22f * r, high = 0.55f * r;
        for (int i = 0; i < n; i++)
        {
            void P(int k, bool up)
            {
                float u = (float)k / n, a = Mathf.Pi * (1.25f - 1.5f * u);
                tool.SetUV(new Vector2(u * 0.5f, (up ? high : low) / r));
                tool.AddVertex(new Vector3(r * Mathf.Cos(a), up ? high : low, -r * Mathf.Sin(a)));
            }
            P(i, false); P(i, true); P(i + 1, true);
            P(i, false); P(i + 1, true); P(i + 1, false);
        }
        AddChild(new MeshInstance3D { Mesh = tool.Commit(), MaterialOverride = Stage.Shade("distance"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public override void _Process(double delta)
    {
        if (shot == null || ++frame != 8) return;
        GetViewport().GetTexture().GetImage().SavePng(shot);
        GetTree().Quit();
    }
}
