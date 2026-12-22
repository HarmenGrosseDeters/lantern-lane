using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LanternLane.Hunt.Core;

public sealed class VillaSettings
{
    public double FixedDt { get; set; } = 1.0 / 60.0;
    public double Gravity { get; set; } = 28.0;
    public double MaxFallSpeed { get; set; } = 18.0;
    public double MoveSpeed { get; set; } = 7.4;
    public double FocusMoveSpeed { get; set; } = 4.2;
    public double GroundAccel { get; set; } = 52.0;
    public double AirAccel { get; set; } = 32.0;
    public double JumpSpeed { get; set; } = 12.8;
    public double CoyoteSec { get; set; } = 0.100;
    public double JumpBufferSec { get; set; } = 0.100;
    public double PlayerHalfWidth { get; set; } = 0.38;
    public double PlayerHeight { get; set; } = 1.35;
    public double WideGlowRadius { get; set; } = 4.2;
    public double BeamRange { get; set; } = 15.0;
    public double BeamHalfAngleRad { get; set; } = 0.24;
    public double BeamFocusAuraRadius { get; set; } = 1.1;
    public double CameraWidthUnits { get; set; } = 28.0;

    public int MaxFlames { get; set; } = 5;
    public int StartingTraps { get; set; } = 1;
    public int MaxTraps { get; set; } = 2;
    public double TrapSetSec { get; set; } = 2.0;
    public double TrapInteractRange { get; set; } = 2.6;
    public double LampInteractRange { get; set; } = 2.8;
    public double LampSafeRadius { get; set; } = 4.5;
    public double GateInteractRange { get; set; } = 2.8;

    public double HookRange { get; set; } = 8.0;
    public double HookSpeed { get; set; } = 24.0;
    public double HookRetractSpeed { get; set; } = 20.0;
    public double HookLeverHoldSec { get; set; } = 8.5;

    public int GhostFavoriteSpotCount { get; set; } = 5;
    public double GhostTravelSecPerSpot { get; set; } = 3.5;
    public double GhostStayMinSec { get; set; } = 14.0;
    public double GhostStayMaxSec { get; set; } = 24.0;
    public double GhostRadius { get; set; } = 0.62;
    public double GhostFleeSpeed { get; set; } = 11.5;
    public double GhostFrightCooldownSec { get; set; } = 8.0;
    public double GhostHuntDurationSec { get; set; } = 10.0;
    public double GhostHuntSpeed { get; set; } = 6.0;
    public double GhostPostHuntBreakSec { get; set; } = 20.0;
    public double GhostSoundMinSec { get; set; } = 5.5;
    public double GhostSoundMaxSec { get; set; } = 9.5;
    public double GhostDisturbanceMinSec { get; set; } = 45.0;
    public double GhostDisturbanceMaxSec { get; set; } = 60.0;

    public double FootprintFadeSec { get; set; } = 20.0;
    public double FootprintStrideUnits { get; set; } = 2.0;
    public double ChildBlockRadius { get; set; } = 4.2;

    public double ThermoStep3MaxDist { get; set; } = 11.0;
    public double ThermoStep2MaxDist { get; set; } = 25.0;
    public double ThermoStep1MaxDist { get; set; } = 42.0;
    public double ThermoFloorPenalty { get; set; } = 2.2;
    public double EarTrumpetStillSec { get; set; } = 1.0;

    public double TugDurationSec { get; set; } = 12.0;
    public double TugBeamGraceSec { get; set; } = 0.8;
    public double TugLungeIntervalMinSec { get; set; } = 1.8;
    public double TugLungeIntervalMaxSec { get; set; } = 3.0;
    public double TugLeanSec { get; set; } = 0.6;
    public double TugLungeSec { get; set; } = 0.75;
    public double TugLungeShiftUnits { get; set; } = 2.2;
    public double TugPullStrength { get; set; } = 3.2;
    public double TugCounterBonus { get; set; } = 1.35;

    public double PartnerFollowDistance { get; set; } = 2.4;
    public double PartnerStuckHopSec { get; set; } = 3.0;
    public double TwoPlayerMaxSeparation { get; set; } = 23.0;
    public double PuffDurationSec { get; set; } = 0.55;
}

public sealed class VillaRoomData
{
    public double RoomWidth { get; set; } = 45.0;
    public int RoomCount { get; set; } = 3;
    public double Height { get; set; } = 14.0;
    public double WallThickness { get; set; } = 0.45;
    public double UpperFloorY { get; set; } = 6.5;
    public SpawnPoint[] PlayerSpawns { get; set; } = Array.Empty<SpawnPoint>();
    public VillaStairData[] Stairs { get; set; } = Array.Empty<VillaStairData>();
    public VillaChamberData Chamber { get; set; } = new();
    public VillaLampData[] Lamps { get; set; } = Array.Empty<VillaLampData>();
    public VillaSpotData[] Spots { get; set; } = Array.Empty<VillaSpotData>();

    public double TotalWidth => RoomWidth * RoomCount;
}

public sealed class VillaStairData
{
    public int Id { get; set; }
    public int Room { get; set; }
    public double X { get; set; }
    public double Width { get; set; } = 3.6;
}

public sealed class VillaChamberData
{
    public double FloorX { get; set; } = 115.0;
    public double FloorY { get; set; } = 10.0;
    public double FloorW { get; set; } = 19.55;
    public double StepX { get; set; } = 112.0;
    public double StepY { get; set; } = 8.25;
    public double StepW { get; set; } = 3.2;
    public double GateX { get; set; } = 118.2;
    public double GateY { get; set; } = 10.0;
    public double GateW { get; set; } = 0.45;
    public double GateH { get; set; } = 3.55;
    public double LeverX { get; set; } = 110.2;
    public double LeverY { get; set; } = 8.9;
    public double BoltX { get; set; } = 120.8;
    public double BoltY { get; set; } = 10.0;
    public double TrapPickupX { get; set; } = 127.5;
    public double TrapPickupY { get; set; } = 10.0;
}

public sealed class VillaLampData
{
    public int Id { get; set; }
    public int Room { get; set; }
    public int Floor { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
}

public sealed class VillaSpotData
{
    public int Id { get; set; }
    public int Room { get; set; }
    public int Floor { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 1.8;
    public double H { get; set; } = 2.0;
    public string Shape { get; set; } = "wardrobe";
    public int[] Neighbors { get; set; } = Array.Empty<int>();
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(VillaSettings))]
[JsonSerializable(typeof(VillaRoomData))]
internal partial class VillaJsonContext : JsonSerializerContext
{
}

public static class VillaDataLoader
{
    public static VillaSettings LoadSettings()
    {
        string json = ReadEmbedded("LanternLane.Hunt.Core.Data.villa_settings.json");
        return JsonSerializer.Deserialize(json, VillaJsonContext.Default.VillaSettings)
               ?? throw new InvalidOperationException("Failed to load villa_settings.json");
    }

    public static VillaRoomData LoadVillaRoom()
    {
        string json = ReadEmbedded("LanternLane.Hunt.Core.Data.villa_room.json");
        return JsonSerializer.Deserialize(json, VillaJsonContext.Default.VillaRoomData)
               ?? throw new InvalidOperationException("Failed to load villa_room.json");
    }

    private static string ReadEmbedded(string name)
    {
        Assembly asm = typeof(VillaDataLoader).Assembly;
        using Stream stream = asm.GetManifestResourceStream(name)
                              ?? throw new InvalidOperationException($"Missing embedded resource: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
