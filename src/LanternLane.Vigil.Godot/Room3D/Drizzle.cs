using Godot;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Fine rain around whatever the camera looks at, for a room without a roof, with small rings where it hits the ground.</summary>
public sealed partial class Drizzle : Node3D
{
    private readonly CpuParticles3D rain, rings;

    /// <param name="ground">How high the ground lies that the rings are drawn on.</param>
    /// <param name="strength">1 is the fine rain; a storm takes more.</param>
    public Drizzle(float ground = 0, float strength = 1)
    {
        var fall = new Vector3(0.10f, -1, 0.04f).Normalized();
        AddChild(rain = Picture.Dust(new CpuParticles3D
        {
            Amount = (int)(700 * strength), Lifetime = 0.8, Preprocess = 0.8, EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(8, 0.8f, 7), Position = new Vector3(0, ground + 6.2f, 0),
            Direction = fall, Spread = 1.5f, Gravity = Vector3.Zero, InitialVelocityMin = 7.0f, InitialVelocityMax = 8.6f,
            Mesh = new QuadMesh { Size = new Vector2(0.007f, 0.34f) }, MaterialOverride = Stage.Shade("rain"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));
        AddChild(rings = Picture.Dust(new CpuParticles3D
        {
            Amount = (int)(170 * strength), Lifetime = 0.38, EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(6, 0, 6), Position = new Vector3(0, ground + 0.02f, 0),
            Gravity = Vector3.Zero, ScaleAmountMin = 0.5f, ScaleAmountMax = 1.2f,
            ColorRamp = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { Colors.White, new Color(1, 1, 1, 0) } },
            Mesh = new PlaneMesh { Size = Vector2.One * 0.11f }, MaterialOverride = Stage.Shade("splash"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not { } cam) return;
        // some metres in front of the camera, on the ground
        Vector3 at = cam.GlobalPosition, way = -cam.GlobalBasis.Z;
        var ahead = at + new Vector3(way.X, 0, way.Z).Normalized() * 6.5f;
        rain.Position = new Vector3(ahead.X, rain.Position.Y, ahead.Z);
        rings.Position = new Vector3(ahead.X, rings.Position.Y, ahead.Z);
    }
}
