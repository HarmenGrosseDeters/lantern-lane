using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// The storm over the yard (<see cref="Storm"/>): lightning, thunder, water dripping off the roofs. A flash brightens only the sky, the
/// fog and the light from all sides, never a lamp or a shadow that the rules count, and it holds back while a blow is on its way.
/// </summary>
public partial class ForecourtSet
{
    private global::Godot.Environment? air;
    private float ambient;
    private StormSound sound = null!;
    private double night, shown;
    private bool soft;
    private long bolt;

    /// <summary>The sky and fog that the camera sees, so that lightning can light them.</summary>
    public void Under(global::Godot.Environment e) => (air, ambient) = (e, e.AmbientLightEnergy);

    private void BuildStorm()
    {
        ReadChoice();
        AddChild(sound = new StormSound());
        // off the eaves and the canopy: where roof water comes down
        var eaves = new List<Vector3>();
        for (double y = 0.2; y < Forecourt.Depth - 3; y += 0.9)
        {
            eaves.Add(To(Forecourt.Width - 0.12, y, 4.6));
            eaves.Add(To(0.12, y + 0.4, 4.6));
        }
        for (double u = -1.4; u <= 1.41; u += 0.35) eaves.Add(To(Forecourt.Width - 1.05, Forecourt.FrontY + u, 3.3));
        AddChild(Picture.Dust(new CpuParticles3D
        {
            Amount = 110, Lifetime = 0.95, Preprocess = 1, EmissionShape = CpuParticles3D.EmissionShapeEnum.Points, EmissionPoints = eaves.ToArray(),
            Direction = Vector3.Down, Spread = 0, Gravity = new Vector3(0, -8, 0), InitialVelocityMin = 0.1f, InitialVelocityMax = 0.6f,
            Mesh = new QuadMesh { Size = new Vector2(0.009f, 0.14f) }, MaterialOverride = Stage.Shade("rain"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));
    }

    /// <summary>The menu may have changed it: asked again before every bolt.</summary>
    private void ReadChoice()
    {
        soft = OS.GetCmdlineUserArgs().Contains("--soft-flashes") || DuelRoom3D.LoadProfile().SoftFlashes;
    }

    private void Weather(double delta)
    {
        double before = night;
        night = sim?.Time ?? night + delta;
        if (Storm.Thunder(before, night) is { } close) sound.Clap(close);
        long next = (long)Math.Floor((night - Storm.First) / Storm.Period);
        if (next != bolt) ReadChoice();
        bolt = next;
        double flash = Storm.Flash(night, soft);
        // no flash while a blow is wound up: it must be seen as it always is
        if (sim != null && sim.Ghosts.Any(g => g is { Alive: true, Mood: GhostMood.Windup or GhostMood.Attack })) flash = 0;
        if (flash == shown || air == null) return;
        shown = flash;
        float f = (float)flash;
        ((ShaderMaterial)air.Sky.SkyMaterial).SetShaderParameter("flash", f);
        fog.SetShaderParameter("flash", f);
        air.FogLightColor = ForecourtLook.Fog.Lerp(ForecourtLook.Lightning, f * 0.8f);
        air.AmbientLightEnergy = ambient * (1 + 1.6f * f);
        air.AmbientLightColor = ForecourtLook.Ambient.Lerp(ForecourtLook.Lightning, f * 0.7f);
    }
}
