using Godot;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The second look, only with Godot's Forward+ renderer: beams that stand in the air, shadows that soften with distance, and
/// weak bounced light. The plain renderer stays the usual one.
/// </summary>
public static class StrongLight
{
    public static bool Runs { get; } = RenderingServer.GetCurrentRenderingMethod() == "forward_plus";

    public static float Shine { get; } = Try("shine", 0.35f);

    /// <summary>How much the dark covers; mixed before the picture is brightened, it needs more than in the plain look.</summary>
    public static float Dark { get; } = Try("dark", 0.6f);

    public static void Dress(Node3D on, global::Godot.Environment env, DirectionalLight3D moon, OmniLight3D halo, SpotLight3D cone, OmniLight3D ghost)
    {
        env.TonemapExposure = Try("exposure", 1);
        env.AdjustmentEnabled = true;
        env.AdjustmentContrast = Try("contrast", 1.2f);
        env.AdjustmentSaturation = Try("colour", 1.1f);
        env.GlowIntensity = Try("glow", 0.3f);
        env.GlowEnabled = env.GlowIntensity > 0;
        env.GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive;
        env.AmbientLightEnergy = Try("ambient", 0.06f);
        moon.LightEnergy = Try("moon", 0.08f);
        moon.LightVolumetricFogEnergy = Try("moonfog", 0);
        // haze only inside the room: the camera stands far away, and haze all the way to it would cover everything
        env.VolumetricFogEnabled = Try("fog", 0.015f) > 0;
        env.VolumetricFogDensity = 0;
        env.VolumetricFogLength = Try("length", 60);
        env.VolumetricFogDetailSpread = Try("spread", 1);
        env.VolumetricFogAnisotropy = Try("aniso", 0.2f);
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize((int)Try("wide", 160), (int)Try("deep", 128));
        on.AddChild(new FogVolume
        {
            Shape = RenderingServer.FogVolumeShape.Box, Size = new Vector3(24, 3.4f, 24), Position = new Vector3(9, 1.7f, -7),
            Material = new FogMaterial { Density = Try("fog", 0.015f), Albedo = new Color(0.9f, 0.92f, 1f), EdgeFade = 0.1f, HeightFalloff = Try("falloff", 0) }
        });
        halo.LightSize = cone.LightSize = Try("size", 0.05f);
        ghost.LightVolumetricFogEnergy = 0.4f;
        halo.LightVolumetricFogEnergy = Try("halofog", 0.6f);
        cone.LightVolumetricFogEnergy = Try("conefog", 4);
    }

    /// <summary>Weak light thrown back by lit stone. Call when the room stands.</summary>
    public static void Bounce(Node3D on, global::Godot.Environment env)
    {
        int kind = (int)Try("gi", 2);
        if (kind == 1)
        {
            env.SdfgiEnabled = true;
            env.SdfgiMinCellSize = Try("cell", 0.2f);
            env.SdfgiEnergy = Try("bounce", 0.05f);
            env.SdfgiUseOcclusion = true;
        }
        if (kind != 2) return;
        var probe = new VoxelGI { Size = new Vector3(20, 6, 16), Position = new Vector3(9, 2.5f, -7), Subdiv = VoxelGI.SubdivEnum.Subdiv128 };
        on.AddChild(probe);
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            probe.Bake(on);
            GD.Print($"strong light: bounced light prepared in {clock.ElapsedMilliseconds} ms");
        }
        probe.Data.Energy = Try("bounce", 0.05f);
        probe.Data.Interior = true;
    }

    internal static float Try(string name, float usual)
    {
        foreach (var a in OS.GetCmdlineUserArgs()) if (a.StartsWith($"--{name}=")) return float.Parse(a[(name.Length + 3)..], System.Globalization.CultureInfo.InvariantCulture);
        return usual;
    }
}
