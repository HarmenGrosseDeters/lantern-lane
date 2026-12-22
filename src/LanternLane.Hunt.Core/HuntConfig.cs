using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LanternLane.Hunt.Core;

public sealed class HuntSettings
{
    public double FixedDt { get; set; } = 1.0 / 60.0;
    public double Gravity { get; set; } = 28.0;
    public double MaxFallSpeed { get; set; } = 18.0;
    public double MoveSpeed { get; set; } = 6.4;
    public double FocusMoveSpeed { get; set; } = 3.1;
    public double GroundAccel { get; set; } = 48.0;
    public double AirAccel { get; set; } = 30.0;
    public double JumpSpeed { get; set; } = 11.4;
    public double CoyoteSec { get; set; } = 0.100;
    public double JumpBufferSec { get; set; } = 0.100;
    public double PlayerHalfWidth { get; set; } = 0.36;
    public double PlayerHeight { get; set; } = 1.35;
    public double WideGlowRadius { get; set; } = 3.4;
    public double BeamRange { get; set; } = 11.5;
    public double BeamHalfAngleRad { get; set; } = 0.34;
    public double BeamFocusAuraRadius { get; set; } = 1.15;
    public double BeamAssistEnterRad { get; set; } = 0.56;
    public double BeamAssistStayRad { get; set; } = 0.72;
    public double BeamAssistBlend { get; set; } = 0.28;
    public double LampLightRadius { get; set; } = 3.6;
    public double LampInteractRange { get; set; } = 2.4;
    public double HookRange { get; set; } = 6.8;
    public double HookSpeed { get; set; } = 22.0;
    public double HookRetractSpeed { get; set; } = 18.0;
    public double HookHitRadius { get; set; } = 1.15;
    public double HookCooldownSec { get; set; } = 0.25;
    public double HookHoldSec { get; set; } = 0.45;
    public double SheetPullOpenSec { get; set; } = 1.4;
    public double SheetBreathHz { get; set; } = 0.95;
    public double SheetBreathAmp { get; set; } = 0.12;
    public double DoorInteractRange { get; set; } = 2.6;
    public double GhostRadius { get; set; } = 0.58;
    public double GhostFleeSpeed { get; set; } = 6.2;
    public double GhostRevealPauseSec { get; set; } = 0.35;
    public double GhostCorneredStruggleMinSec { get; set; } = 10.0;
    public double GhostCorneredStruggleMaxSec { get; set; } = 20.0;
    public double GhostBurstMinSec { get; set; } = 1.0;
    public double GhostBurstMaxSec { get; set; } = 2.0;
    public double GhostBurstWarningSec { get; set; } = 0.4;
    public double GhostBurstIntervalMinSec { get; set; } = 2.4;
    public double GhostBurstIntervalMaxSec { get; set; } = 3.8;
    public double GhostBurstPullStrength { get; set; } = 1.0;
    public double GhostBeamGraceSec { get; set; } = 0.8;
    public double GhostBeamDrainPerSec { get; set; } = 1.0;
    public double GhostBeamHitRadius { get; set; } = 1.05;
    public double QuietAfterCatchSec { get; set; } = 1.5;
    public double VictoryLampIntervalSec { get; set; } = 0.55;
    public double FollowDistance { get; set; } = 2.2;
    public double FollowJumpHeight { get; set; } = 1.2;
    public double FollowMaxSpeed { get; set; } = 5.8;
}

public sealed class RoomData
{
    public double Width { get; set; } = 28.0;
    public double Height { get; set; } = 14.0;
    public double WallThickness { get; set; } = 0.4;
    public SpawnPoint[] PlayerSpawns { get; set; } = Array.Empty<SpawnPoint>();
    public PlatformData[] Platforms { get; set; } = Array.Empty<PlatformData>();
    public DoorData Door { get; set; } = new();
    public SheetData[] Sheets { get; set; } = Array.Empty<SheetData>();
    public LampData[] Lamps { get; set; } = Array.Empty<LampData>();
}

public sealed class SpawnPoint
{
    public double X { get; set; }
    public double Y { get; set; }
}

public sealed class PlatformData
{
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public bool OneWay { get; set; }
}

public sealed class DoorData
{
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public string Zone { get; set; } = "rightGround";
}

public sealed class SheetData
{
    public int Id { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public string Zone { get; set; } = "main";
}

public sealed class LampData
{
    public int Id { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public int SheetId { get; set; }
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(HuntSettings))]
[JsonSerializable(typeof(RoomData))]
internal partial class HuntJsonContext : JsonSerializerContext
{
}

public static class HuntDataLoader
{
    public static HuntSettings LoadSettings()
    {
        string json = ReadEmbedded("LanternLane.Hunt.Core.Data.settings.json");
        return JsonSerializer.Deserialize(json, HuntJsonContext.Default.HuntSettings)
               ?? throw new InvalidOperationException("Failed to load settings.json");
    }

    public static RoomData LoadRoom1()
    {
        string json = ReadEmbedded("LanternLane.Hunt.Core.Data.room1.json");
        return JsonSerializer.Deserialize(json, HuntJsonContext.Default.RoomData)
               ?? throw new InvalidOperationException("Failed to load room1.json");
    }

    private static string ReadEmbedded(string name)
    {
        Assembly asm = typeof(HuntDataLoader).Assembly;
        using Stream stream = asm.GetManifestResourceStream(name)
                              ?? throw new InvalidOperationException($"Missing embedded resource: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
