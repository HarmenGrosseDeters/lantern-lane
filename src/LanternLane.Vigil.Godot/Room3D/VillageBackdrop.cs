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
    private static readonly Core.Geometry.Village.Plot[] Plots =
    {
        new("cottage", -25, 28, -11.0, 62), new("farmhouse", -13, 37, -10.5, -28), new("hall", -29, 43, -9.5, 24),
        new("cottage", -15, 50, -9.0, 12), new("chapel", -22, 57, -11.0, -14),
        new("farmhouse", 45, 30, -15.0, -58), new("cottage", 33, 43, -13.8, 33), new("cottage", 48, 41, -13.5, -18),
        new("hall", 37, 50, -12.6, -32), new("cottage", 27, 52, -11.5, 20)
    };

    private static readonly Vector3d Moon = new Vector3d(-0.45, -0.55, 0.70).Normalized;

    public int Triangles { get; private set; }

    public VillageBackdrop(int seed = 5)
    {
        if (OS.GetCmdlineUserArgs().Contains("--no-village")) return;
        // Forward+ shows unshaded colours much brighter
        float weight = StrongLight.Runs ? 0.45f : 1f;
        var bin = new MeshBin();
        var tops = new List<Vector3d>();
        foreach (var house in Core.Geometry.Village.Lay(Plots, seed))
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
        AddChild(new ChimneySmoke(tops.Select(t => MeshBin.ToGodot(t))));
    }
}
