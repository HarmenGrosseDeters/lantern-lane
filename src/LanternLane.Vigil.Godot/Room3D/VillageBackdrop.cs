using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The village below the choir, seen through its open sides. It takes no light from the room: moonlight and windows are baked into its
/// colours, kept darker than anything on the fighting floor, so that ghosts and warnings stay easy to read. One mesh and a few puffs of
/// smoke. "-- --no-village" leaves it out.
/// </summary>
public sealed partial class VillageBackdrop : Node3D
{
    /// <summary>West and east of the church, in game metres; houses further north stand higher up the slope.</summary>
    private static readonly Village.Plot[] Plots =
    {
        new("cottage", -25, 28, -11.0, 62), new("farmhouse", -13, 37, -10.5, -28), new("hall", -29, 43, -9.5, 24),
        new("cottage", -15, 50, -9.0, 12), new("chapel", -22, 57, -11.0, -14),
        new("farmhouse", 45, 30, -15.0, -58), new("cottage", 33, 43, -13.8, 33), new("cottage", 48, 41, -13.5, -18),
        new("hall", 37, 50, -12.6, -32), new("cottage", 27, 52, -11.5, 20)
    };

    private static readonly Vector3d Moon = new Vector3d(-0.45, -0.55, 0.70).Normalized;
    private readonly List<(Vector3 From, float Phase)> smoke = new();
    private MultiMesh? puffs;

    public int Triangles { get; private set; }

    public VillageBackdrop(int seed = 5)
    {
        if (OS.GetCmdlineUserArgs().Contains("--no-village")) return;
        // Forward+ shows unshaded colours much brighter
        float weight = StrongLight.Runs ? 0.45f : 1f;
        var bin = new MeshBin();
        var tops = new List<Vector3d>();
        foreach (var house in Village.Lay(Plots, seed))
        {
            foreach (var f in house.Facets)
            {
                float lit = 0.18f + 0.48f * (float)Math.Max(0, f.Outward.Normalized.Dot(Moon));
                var c = f.Part switch
                {
                    HousePart.Glass => new Color(0.78f, 0.50f, 0.20f) * house.Glow,
                    HousePart.DarkGlass => new Color(0.05f, 0.07f, 0.12f),
                    HousePart.Wall => new Color(0.33f, 0.34f, 0.40f) * (lit * house.Tone * f.Shade),
                    HousePart.Roof => new Color(0.34f, 0.27f, 0.38f) * (lit * house.Tone * f.Shade),
                    HousePart.Stone => new Color(0.24f, 0.26f, 0.34f) * lit,
                    _ => new Color(0.09f, 0.08f, 0.10f) * lit
                } * weight;
                c.A = 1;
                bin.Tri(f.A, f.B, f.C, f.Outward, c);
            }
            tops.AddRange(house.Smoke);
        }
        var paint = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true };
        AddChild(bin.Node(paint));
        Triangles = bin.TriangleCount;
        GD.Print($"village: {Triangles} triangles, {tops.Count} smoking chimneys");
        Smoke(tops, weight);
    }

    private void Smoke(List<Vector3d> tops, float weight)
    {
        var fade = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { new Color(1, 1, 1, 0.55f), new Color(1, 1, 1, 0) } };
        var round = new GradientTexture2D { Gradient = fade, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0), Width = 32, Height = 32 };
        var quad = new QuadMesh { Size = new Vector2(1.6f, 1.6f) };
        var grey = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true,
            AlbedoTexture = round, AlbedoColor = new Color(0.32f * weight, 0.36f * weight, 0.48f * weight)
        };
        foreach (var top in tops)
            for (int i = 0; i < 5; i++) smoke.Add((MeshBin.ToGodot(top), i / 5f));
        // all puffs in one draw call
        quad.Material = grey;
        puffs = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = quad, InstanceCount = smoke.Count };
        AddChild(new MultiMeshInstance3D { Multimesh = puffs, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _Process(0);
    }

    public override void _Process(double delta)
    {
        if (puffs == null) return;
        float t = Time.GetTicksMsec() / 6000f;
        for (int i = 0; i < smoke.Count; i++)
        {
            var (from, phase) = smoke[i];
            float a = (t + phase) % 1f, size = (0.35f + a) * (1f - a * a);
            puffs!.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * size), from + new Vector3(a * a * 2.2f, a * 3.4f, 0)));
        }
    }
}
