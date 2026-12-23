using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>What every room in this look shares: night, lantern light with exact shadows, camera and mouse.</summary>
public static class Stage
{
    /// <summary>The raised floor of the room that is shown, if it has one.</summary>
    public static LanternLane.Vigil.Core.Duel.Loft? Loft { get; set; }

    /// <summary>How high the floor lies at this place.</summary>
    public static double Ground(Vector2d p) => Loft == null ? 0 : ChoirPlace.Underfoot(Loft, p);

    /// <summary>A place above the floor as it is there.</summary>
    public static Vector3 At(Vector2d p, double h = 0) => MeshBin.ToGodot(p, h + Ground(p));

    public static ShaderMaterial Shade(string name)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>($"res://Room3D/{name}.gdshader") };
        if (StrongLight.Runs && name == "shine") m.SetShaderParameter("weight", StrongLight.Shine);
        return m;
    }

    /// <summary>Night, moon, the lantern (a glow all around and a beam) and one light for a ghost.</summary>
    public static (OmniLight3D Halo, SpotLight3D Cone, OmniLight3D Ghost) Lights(Node3D on)
    {
        var view = on.GetViewport();
        view.PositionalShadowAtlas16Bits = false;
        view.SetPositionalShadowAtlasQuadrantSubdiv(0, Viewport.PositionalShadowAtlasQuadrantSubdiv.Subdiv1);
        view.SetPositionalShadowAtlasQuadrantSubdiv(1, Viewport.PositionalShadowAtlasQuadrantSubdiv.Subdiv1);

        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.006f, 0.008f, 0.016f),
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.52f, 0.60f, 0.78f),
            AmbientLightEnergy = 0.20f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = 1.0f,
            GlowEnabled = true,
            GlowIntensity = 0.55f,
            GlowBloom = 0.02f
        };
        on.AddChild(new WorldEnvironment { Environment = env });
        var moon = new DirectionalLight3D { RotationDegrees = new Vector3(-38, -32, 0), LightColor = new Color(0.62f, 0.74f, 1f), LightEnergy = 0.20f, ShadowEnabled = false };
        on.AddChild(moon);
        moon.AddToGroup("moon");

        var warm = new Color(1f, 0.66f, 0.34f);
        var halo = new OmniLight3D { LightColor = warm, LightEnergy = 1.5f, OmniRange = 9, OmniAttenuation = 1.1f, ShadowEnabled = true, ShadowBias = 0.02f, ShadowNormalBias = 0, ShadowBlur = 0.7f };
        var cone = new SpotLight3D { LightColor = warm, LightEnergy = 7f, SpotRange = 15, SpotAttenuation = 0.9f, SpotAngle = 40, SpotAngleAttenuation = 0.8f, ShadowEnabled = true, ShadowBias = 0.02f, ShadowNormalBias = 0, ShadowBlur = 0.7f };
        var ghostLight = new OmniLight3D { LightColor = new Color(0.30f, 0.75f, 1f), LightEnergy = 1.5f, OmniRange = 4.5f, OmniAttenuation = 1.2f };
        on.AddChild(halo);
        on.AddChild(cone);
        on.AddChild(ghostLight);
        if (StrongLight.Runs) StrongLight.Dress(on, env, moon, halo, cone, ghostLight);
        return (halo, cone, ghostLight);
    }

    /// <summary>Fine draws more points than the screen has and sharper shadows; plain is for a weak graphics card.</summary>
    public static void Quality(Viewport view, bool fine)
    {
        view.PositionalShadowAtlasSize = fine ? 8192 : 2048;
        view.Msaa3D = fine ? Viewport.Msaa.Msaa4X : Viewport.Msaa.Msaa2X;
        view.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
        view.Scaling3DScale = fine ? 1.5f : 0.85f;
    }

    public static void Look(Camera3D cam, Vector2d target, double far, double tilt = 50, double rise = 0)
    {
        tilt *= Math.PI / 180;
        cam.Position = MeshBin.ToGodot(new Vector3d(target.x, target.y - Math.Cos(tilt) * far, Math.Sin(tilt) * far + rise));
        cam.LookAt(MeshBin.ToGodot(target, 0.3 + rise), Vector3.Up);
    }

    /// <summary>
    /// Where the mouse points: the view ray cut with a level plane. At chest height, pointing at a figure on the screen aims at
    /// the figure; on the floor plane the aim would go past it, because the camera is tilted.
    /// </summary>
    public static Vector2d MouseAt(Camera3D cam, Vector2 screen, double height = 0.9) => MouseAt(cam.ProjectRayOrigin(screen), cam.ProjectRayNormal(screen), height);

    public static Vector2d MouseAt(Vector3 o, Vector3 d, double height = 0.9)
    {
        // at or above the horizon there is no such place: far away in that direction
        float along = d.Y < -0.02f ? (o.Y - (float)height) / -d.Y : 100;
        return MeshBin.ToGame(o + d * along);
    }
}
