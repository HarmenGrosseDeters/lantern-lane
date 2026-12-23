using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The air of the villa, shared by all its rooms: sick yellow-green fog against violet shadow, wet stone, and amber only where the
/// hunter's lantern is. Colours are taken from docs/vigil/concepts/gothic by eye. Fog glows by itself and never lights the fighting
/// floor, so that only the lantern decides what is dark there. The plain renderer gets sheets instead of fog and no reflections.
/// </summary>
public static class Gloom
{
    public static readonly Color FogMid = new("9fb86a"), FogBright = new("bcd67a"), Violet = new("211a25"), Lilac = new(0.52f, 0.47f, 0.57f), Amber = new(1f, 0.77f, 0.47f),
        Stone = new(0.52f, 0.49f, 0.52f), Carved = new(0.58f, 0.55f, 0.57f), Slab = new(0.66f, 0.66f, 0.67f);

    /// <summary>What costs something on a graphics card. Each can be switched off for a weaker one (--without=fog,mirror,corners,beams,bounce).
    /// Without fog there are the thin sheets of the plain look instead; it is the most expensive of them.</summary>
    public static bool Fog { get; set; } = true;
    public static bool Mirror { get; set; } = true;
    public static bool Corners { get; set; } = true;
    public static bool Beams { get; set; } = true;
    public static bool Bounce { get; set; } = true;

    /// <summary>Reads the switches from the command line. Rooms ask for it before they build anything.</summary>
    public static void Without(IEnumerable<string> arguments)
    {
        var off = arguments.Where(a => a.StartsWith("--without=")).SelectMany(a => a[10..].Split(',')).ToHashSet();
        foreach (var name in off.Except(new[] { "fog", "mirror", "corners", "beams", "bounce" })) GD.PushWarning($"--without: there is no '{name}'");
        (Fog, Mirror, Corners, Beams, Bounce) = (!off.Contains("fog"), !off.Contains("mirror"), !off.Contains("corners"), !off.Contains("beams"), !off.Contains("bounce"));
    }

    private static bool Foggy => StrongLight.Runs && Fog;

    /// <summary>The environment for the camera of such a room.</summary>
    public static global::Godot.Environment Air()
    {
        bool strong = StrongLight.Runs;
        var e = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.020f, 0.014f, 0.026f),
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color, AmbientLightColor = Lilac, AmbientLightEnergy = strong ? 1.0f : 0.035f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic, TonemapExposure = 0.80f, TonemapWhite = 1.6f,
            GlowEnabled = true, GlowIntensity = strong ? 0.45f : 0.3f, GlowBloom = 0.03f,
            AdjustmentEnabled = true, AdjustmentContrast = 1.08f, AdjustmentSaturation = 1.0f
        };
        if (!strong)
        {
            // this renderer has no curve that keeps bright colours apart
            (e.TonemapExposure, e.AdjustmentContrast, e.AdjustmentSaturation) = (0.32f, 1.0f, 0.80f);
            return e;
        }
        e.TonemapMode = global::Godot.Environment.ToneMapper.Agx;
        e.TonemapExposure = 1.35f;
        e.TonemapWhite = 6;
        e.GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive;
        e.VolumetricFogEnabled = Fog;
        e.VolumetricFogDensity = 0;
        e.VolumetricFogLength = 60;
        e.VolumetricFogDetailSpread = 1;
        e.VolumetricFogAnisotropy = 0.2f;
        // stone in corners and under ledges darkens; small enough not to be taken for a shadow that counts
        e.SsaoEnabled = Corners;
        (e.SsaoRadius, e.SsaoIntensity, e.SsaoPower) = (0.7f, 2.2f, 1.4f);
        // the wet floor
        e.SsrEnabled = Mirror;
        (e.SsrMaxSteps, e.SsrFadeIn, e.SsrFadeOut, e.SsrDepthTolerance) = (56, 0.05f, 1.6f, 0.35f);
        return e;
    }

    /// <summary>A weak violet light from the side opposite the windows, so that every facet of the walls has its own shade.</summary>
    public static DirectionalLight3D Dusk(Vector3d from) => Aim(new DirectionalLight3D { LightColor = new Color(0.58f, 0.50f, 0.74f), LightEnergy = StrongLight.Runs ? 0.30f : 0.02f, LightSpecular = 0.1f, ShadowEnabled = false, LightVolumetricFogEnergy = 0 }, from);

    private static DirectionalLight3D Aim(DirectionalLight3D l, Vector3d from)
    {
        l.LookAtFromPosition(MeshBin.ToGodot(from), Vector3.Zero, Vector3.Up);
        return l;
    }

    /// <summary>The glow around an opening: short, and only for walls and what stands at them.</summary>
    public static OmniLight3D Seep(Vector3d at, float energy, float range) => new()
    {
        Position = MeshBin.ToGodot(at), LightColor = new Color(0.80f, 0.92f, 0.52f), LightEnergy = StrongLight.Runs ? energy : energy * 0.45f, OmniRange = range, OmniAttenuation = 1.2f, LightVolumetricFogEnergy = 0, ShadowEnabled = false
    };

    /// <summary>A pointed window in the plane x = Plane: Middle and Half along the wall, from Foot to Spring straight, then the arch.</summary>
    public readonly record struct Lancet(double Middle, double Half, double Foot, double Spring);

    /// <summary>
    /// Beams that stand under the windows of a wall that faces east. <paramref name="way"/> is the direction of the light. As fog in the strong
    /// look, as thin sheets in the plain one.
    /// </summary>
    public static Node3D Shafts(double plane, IReadOnlyList<Lancet> windows, Vector3d way, double reach, float strength = 1)
    {
        if (!Beams) return new Node3D();
        way = way.Normalized;
        double south = windows.Min(w => w.Middle) - 2, north = windows.Max(w => w.Middle) + 2;
        if (Foggy)
        {
            var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Room3D/shafts.gdshader") };
            m.SetShaderParameter("windows", Enumerable.Range(0, 4).Select(i => i < windows.Count ? new Vector4((float)-windows[i].Middle, (float)windows[i].Half, (float)windows[i].Foot, (float)windows[i].Spring) : new Vector4(0, 0, 0, 0)).ToArray());
            m.SetShaderParameter("plane", (float)plane);
            m.SetShaderParameter("way", MeshBin.ToGodot(way));
            m.SetShaderParameter("reach", (float)reach);
            m.SetShaderParameter("tint", FogMid);
            m.SetShaderParameter("strength", 1.5f * strength);
            return new FogVolume
            {
                Shape = RenderingServer.FogVolumeShape.Box, Material = m, Size = new Vector3((float)reach, 6, (float)(north - south)),
                Position = MeshBin.ToGodot(new Vector3d(plane + reach / 2, (north + south) / 2, 3))
            };
        }
        var bin = new MeshBin();
        foreach (var w in windows)
            for (int i = -3; i <= 3; i++)
            {
                double y = w.Middle + w.Half * i / 3.6, top = w.Spring + w.Half * 1.5 * (1 - Math.Abs(i) / 3.6), far = reach * 0.8;
                Vector3d a = new(plane, y, w.Foot), b = new(plane, y, top), c = b + way * far, d = a + way * far;
                Color near = new(FogMid, 0.060f * strength), gone = new(FogMid, 0);
                bin.Tri(a, b, c, new(0, -1, 0), near, near, gone);
                bin.Tri(a, c, d, new(0, -1, 0), near, gone, gone);
            }
        return bin.Node(Stage.Shade("shine"));
    }

    /// <summary>Fog that rolls in low from <paramref name="source"/> and thins out over <paramref name="reach"/> metres.</summary>
    public static Node3D Roll(Vector3d source, double reach, double high, float strength = 1)
    {
        if (Foggy)
        {
            var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Room3D/roll.gdshader") };
            m.SetShaderParameter("source", MeshBin.ToGodot(source));
            m.SetShaderParameter("reach", (float)reach);
            m.SetShaderParameter("high", (float)high);
            m.SetShaderParameter("tint", FogBright);
            m.SetShaderParameter("strength", strength);
            return new FogVolume { Shape = RenderingServer.FogVolumeShape.Box, Material = m, Size = new Vector3((float)reach * 2, (float)high * 2, (float)reach * 2), Position = MeshBin.ToGodot(source) };
        }
        var node = new Node3D();
        for (int i = 0; i < 4; i++)
        {
            var m = Stage.Shade("mist");
            m.SetShaderParameter("tint", new Color(FogMid, 0.34f * strength));
            node.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2((float)reach * 1.7f, (float)reach * 1.5f) }, Position = MeshBin.ToGodot(source + new Vector3d(0, 0, 0.12 + i * high / 5)), RotationDegrees = new Vector3(-90, 0, 0), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        return node;
    }

    /// <summary>What shows through an opening: bright fog with the outlines of the town in it. Shapes are given in the plane of the opening.</summary>
    public static ShaderMaterial Outside(float strength = 1)
    {
        var m = Stage.Shade("outside");
        m.SetShaderParameter("low", FogBright);
        m.SetShaderParameter("high", FogMid);
        m.SetShaderParameter("strength", strength * (StrongLight.Runs ? 1.25f : 0.9f));
        return m;
    }
}
