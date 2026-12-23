using Godot;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The three graphics settings in one place. Everything can change while the game runs. A room says once what it would like
/// (<see cref="Wish"/>, <see cref="InsteadOfFog"/>, <see cref="Dust"/>) and <see cref="Apply"/> decides what it gets. Shadows of the lantern and
/// markings on the floor are never switched off: only their fineness changes.
/// </summary>
public static class Picture
{
    private const string Sheets = "picture-sheets", Motes = "picture-dust";

    public static PictureLevel Level { get; private set; } = PictureLevel.High;

    /// <summary>Fog with beams in it. Without it the beams are thin sheets.</summary>
    public static bool Fog => StrongLight.Runs && Gloom.Fog && Level > PictureLevel.Low;
    public static bool Bounce => StrongLight.Runs && Gloom.Bounce && Level > PictureLevel.Low;

    /// <summary>--picture=low, medium or high wins over what is saved; without either the graphics card decides, and the simple renderer starts low.</summary>
    public static PictureLevel Choose(PictureLevel? saved) =>
        PictureLevels.Read(OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--picture="))?[10..]) ?? saved ?? (StrongLight.Runs ? null : (PictureLevel?)PictureLevel.Low) ?? PictureLevels.Suggest(Card, RenderingServer.GetVideoAdapterName());

    public static CardKind Card => RenderingServer.GetVideoAdapterType() switch
    {
        RenderingDevice.DeviceType.DiscreteGpu => CardKind.Discrete, RenderingDevice.DeviceType.IntegratedGpu => CardKind.Integrated,
        RenderingDevice.DeviceType.VirtualGpu => CardKind.Virtual, RenderingDevice.DeviceType.Cpu => CardKind.Processor, _ => CardKind.Other
    };

    public static string Name(PictureLevel level) => level switch { PictureLevel.High => "hoch", PictureLevel.Medium => "mittel", _ => "niedrig" };

    /// <summary>What an environment uses when the setting allows it.</summary>
    public static global::Godot.Environment Wish(global::Godot.Environment e, bool fog, bool mirror = false, bool corners = false)
    {
        e.SetMeta("fog", fog);
        e.SetMeta("mirror", mirror);
        e.SetMeta("corners", corners);
        e.SetMeta("ambient", e.AmbientLightEnergy);
        Dress(e);
        return e;
    }

    /// <summary>Shown only where there is no fog.</summary>
    public static T InsteadOfFog<T>(T node) where T : Node3D
    {
        node.AddToGroup(Sheets);
        node.Visible = !Fog;
        return node;
    }

    /// <summary>Particles for the mood only; what a player must see is not dust.</summary>
    public static CpuParticles3D Dust(CpuParticles3D dust)
    {
        dust.AddToGroup(Motes);
        dust.SetMeta("amount", dust.Amount);
        Thin(dust);
        return dust;
    }

    public static void Apply(Node room, PictureLevel level)
    {
        Level = level;
        var view = room.GetViewport();
        view.PositionalShadowAtlasSize = level switch { PictureLevel.High => 8192, _ => 4096 };
        view.Msaa3D = level == PictureLevel.High ? Viewport.Msaa.Msaa4X : Viewport.Msaa.Msaa2X;
        // the smaller picture is sharpened when it is enlarged; the simple renderer cannot do that
        bool small = level == PictureLevel.Low;
        view.Scaling3DMode = small && StrongLight.Runs ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        view.Scaling3DScale = !small ? 1 : StrongLight.Runs ? 0.67f : 0.85f;
        if (StrongLight.Runs)
        {
            if (level == PictureLevel.High) RenderingServer.EnvironmentSetVolumetricFogVolumeSize(160, 128);
            else RenderingServer.EnvironmentSetVolumetricFogVolumeSize(96, 64);
            RenderingServer.VoxelGISetQuality(level == PictureLevel.High ? RenderingServer.VoxelGIQuality.High : RenderingServer.VoxelGIQuality.Low);
        }
        foreach (var n in room.FindChildren("*", "WorldEnvironment", true, false)) if (((WorldEnvironment)n).Environment is { } e) Dress(e);
        foreach (var n in room.FindChildren("*", "Camera3D", true, false)) if (((Camera3D)n).Environment is { } e) Dress(e);
        foreach (var n in room.FindChildren("*", "VoxelGI", true, false)) ((VoxelGI)n).Visible = Bounce;
        foreach (var n in room.GetTree().GetNodesInGroup(Sheets)) ((Node3D)n).Visible = !Fog;
        foreach (var n in room.GetTree().GetNodesInGroup(Motes)) Thin((CpuParticles3D)n);
    }

    private static void Dress(global::Godot.Environment e)
    {
        if (!e.HasMeta("fog")) return;
        bool strong = StrongLight.Runs && Level > PictureLevel.Low;
        e.VolumetricFogEnabled = Fog && (bool)e.GetMeta("fog");
        e.SsrEnabled = strong && Gloom.Mirror && (bool)e.GetMeta("mirror");
        e.SsrMaxSteps = Level == PictureLevel.High ? 56 : 24;
        // stone in corners and under ledges darkens; small enough not to be taken for a shadow that counts
        e.SsaoEnabled = strong && Gloom.Corners && (bool)e.GetMeta("corners");
        // without dark corners and fog the same light from all sides would look flat
        e.AmbientLightEnergy = (float)e.GetMeta("ambient") * (StrongLight.Runs && !strong && (bool)e.GetMeta("corners") ? 0.55f : 1);
    }

    private static void Thin(CpuParticles3D dust)
    {
        int amount = Math.Max(1, (int)dust.GetMeta("amount") * (Level switch { PictureLevel.High => 4, PictureLevel.Medium => 2, _ => 1 }) / 4);
        if (dust.Amount != amount) dust.Amount = amount;
    }
}
