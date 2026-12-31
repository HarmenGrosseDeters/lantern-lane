using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Small blue flames that the dead leave on old candles. They are only for the eye: whether a ghost counts as lit is decided by
/// the lantern alone, and amber stays its colour. Deeper blue than the white rings of the bell-ringer.
/// </summary>
public sealed partial class ColdFlames : Node3D
{
    private static readonly Color Blue = new(0.20f, 0.42f, 1f);
    private readonly MeshBin flames = new();
    private readonly List<(OmniLight3D Light, float Energy, double Beat)> lights = new();
    private double clock;

    /// <summary>Flames on the tips of a group of candles, with one light for all of them.</summary>
    public void Light(IReadOnlyList<Vector3d> tips, float energy = 1.5f, float reach = 2.7f)
    {
        if (tips.Count == 0) return;
        var middle = Vector3d.Zero;
        foreach (var p in tips)
        {
            middle += p / tips.Count;
            double tall = 0.15 + 0.03 * Math.Sin(p.x * 31 + p.y * 17);
            // a dark foot, a broad blue belly, a pale tip
            foreach (var (z0, z1, r0, r1, c) in new[] { (0.0, 0.25, 0.010, 0.026, new Color(0.10f, 0.20f, 0.9f)), (0.25, 0.55, 0.026, 0.020, new Color(0.25f, 0.50f, 1f)), (0.55, 1.0, 0.020, 0.001, new Color(0.62f, 0.82f, 1f)) })
                Hunter3D.Ring(flames, p + new Vector3d(0, 0, z0 * tall), p + new Vector3d(0, 0, z1 * tall), r0, r1, c, 6);
        }
        var light = new OmniLight3D
        {
            Position = MeshBin.ToGodot(middle + new Vector3d(0, 0, 0.10)), LightColor = Blue, OmniRange = reach, OmniAttenuation = 1.3f, LightEnergy = StrongLight.Runs ? energy : energy * 0.5f,
            LightSpecular = 0.4f, LightVolumetricFogEnergy = 0.5f, ShadowEnabled = false
        };
        AddChild(light);
        lights.Add((light, light.LightEnergy, middle.x * 3.1 + middle.y * 1.7));
    }

    public override void _Ready()
    {
        var skin = Stage.Shade("glow");
        skin.SetShaderParameter("strength", 1.8f);
        if (flames.TriangleCount > 0) AddChild(flames.Node(skin));
    }

    /// <summary>They breathe slowly, not like a fire.</summary>
    public override void _Process(double delta)
    {
        clock += delta;
        foreach (var (light, energy, beat) in lights) light.LightEnergy = energy * (float)(0.88 + 0.12 * Math.Sin(clock * 1.7 + beat) * Math.Sin(clock * 0.6 + 2 * beat));
    }
}
