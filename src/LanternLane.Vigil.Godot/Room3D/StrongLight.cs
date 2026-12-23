using Godot;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The second look, only with Godot's Forward+ renderer (start with --rendering-method forward_plus): haze in which beams stand,
/// shadows that soften with distance, and weak bounced light. The plain renderer stays the usual one. The rules know nothing of it, so
/// the edge of a shadow must stay where it counts: a small lamp, and too little bounced light to blur it (ShadowCheck measures it).
/// </summary>
public static class StrongLight
{
    /// <summary>False as well when the graphics card has no Vulkan or Direct3D 12 and Godot has fallen back to the plain renderer.</summary>
    public static bool Runs { get; } = RenderingServer.GetCurrentRenderingMethod() == "forward_plus";

    /// <summary>Forward+ adds and mixes light before the picture is brightened for the screen: glowing sheets need less there, the dark needs more.</summary>
    public const float Shine = 0.35f, Dark = 0.6f;
    private const float Haze = 0.015f, Bounced = 0.05f;

    public static void Dress(Node3D on, global::Godot.Environment env, DirectionalLight3D moon, OmniLight3D halo, SpotLight3D cone, OmniLight3D ghost)
    {
        env.AdjustmentEnabled = true;
        env.AdjustmentContrast = 1.2f;
        env.GlowIntensity = 0.3f;
        env.GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive;
        env.AmbientLightEnergy = 0.06f;
        moon.LightEnergy = 0.08f;
        moon.LightVolumetricFogEnergy = 0;
        // haze only inside the room: the camera stands far away, and haze all the way to it would cover everything
        env.VolumetricFogEnabled = true;
        env.VolumetricFogDensity = 0;
        env.VolumetricFogLength = 60;
        env.VolumetricFogDetailSpread = 1;
        env.VolumetricFogAnisotropy = 0.2f;
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(160, 128);
        on.AddChild(new FogVolume
        {
            Shape = RenderingServer.FogVolumeShape.Box, Size = new Vector3(24, 3.4f, 24), Position = new Vector3(9, 1.7f, -7),
            Material = new FogMaterial { Density = Haze, Albedo = new Color(0.9f, 0.92f, 1f), EdgeFade = 0.1f }
        });
        // the size of the flame softens the shadow; more than this moves its edge away from the one that counts
        halo.LightSize = cone.LightSize = 0.05f;
        halo.ShadowBias = cone.ShadowBias = 0.004f;
        ghost.LightVolumetricFogEnergy = 0.4f;
        halo.LightVolumetricFogEnergy = 0.6f;
        cone.LightVolumetricFogEnergy = 4;
    }

    /// <summary>
    /// Weak light thrown back by lit stone, prepared once when the room stands. That takes too long to do again in a fight; when a
    /// pillar falls its share stays, which at this strength cannot be seen.
    /// </summary>
    public static void Bounce(Node3D on)
    {
        var probe = new VoxelGI { Size = new Vector3(20, 6, 16), Position = new Vector3(9, 2.5f, -7), Subdiv = VoxelGI.SubdivEnum.Subdiv128 };
        on.AddChild(probe);
        probe.Bake(on);
        probe.Data.Energy = Bounced;
        probe.Data.Interior = true;
    }
}
