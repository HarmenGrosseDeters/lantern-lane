using Godot;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Puffs of smoke rising from the given places; all of them in one draw call.</summary>
public sealed partial class ChimneySmoke : Node3D
{
    private const int PerChimney = 5;
    private readonly Vector3[] tops;
    private MultiMesh? puffs;

    /// <param name="tops">The chimney mouths, in Godot's space.</param>
    public ChimneySmoke(IEnumerable<Vector3> tops) => this.tops = tops.ToArray();

    public ChimneySmoke() : this(Array.Empty<Vector3>()) { }

    public override void _Ready()
    {
        // Forward+ shows unshaded colours much brighter
        float weight = StrongLight.Runs ? 0.45f : 1f;
        var fade = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { new Color(1, 1, 1, 0.55f), new Color(1, 1, 1, 0) } };
        var round = new GradientTexture2D { Gradient = fade, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0), Width = 32, Height = 32 };
        var quad = new QuadMesh
        {
            Size = new Vector2(1.6f, 1.6f),
            Material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true,
                AlbedoTexture = round, AlbedoColor = new Color(0.32f * weight, 0.36f * weight, 0.48f * weight)
            }
        };
        puffs = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = quad, InstanceCount = tops.Length * PerChimney };
        AddChild(new MultiMeshInstance3D { Multimesh = puffs, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _Process(0);
    }

    public override void _Process(double delta)
    {
        if (puffs == null) return;
        float t = Time.GetTicksMsec() / 6000f;
        for (int i = 0; i < puffs.InstanceCount; i++)
        {
            float a = (t + i % PerChimney / (float)PerChimney) % 1f, size = (0.35f + a) * (1f - a * a);
            puffs.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * size), tops[i / PerChimney] + new Vector3(a * a * 2.2f, a * 3.4f, 0)));
        }
    }
}
