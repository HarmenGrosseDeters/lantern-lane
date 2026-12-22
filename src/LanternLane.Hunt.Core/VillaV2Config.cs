using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LanternLane.Hunt.Core;

public sealed class VillaV2Settings
{
    public double FixedDt { get; set; } = 1.0 / 60.0;
    public double Gravity { get; set; } = 28.0;
    public double MaxFallSpeed { get; set; } = 18.0;
    public double MoveSpeed { get; set; } = 8.0;
    public double StairSpeed { get; set; } = 7.6;
    public double FocusMoveSpeed { get; set; } = 4.4;
    public double GroundAccel { get; set; } = 56.0;
    public double AirAccel { get; set; } = 34.0;
    public double JumpSpeed { get; set; } = 12.6;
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
    public double SecretSlideSec { get; set; } = 1.5;
    public double TrapInteractRange { get; set; } = 2.6;
    public double DoorInteractRange { get; set; } = 2.6;
    public double LampInteractRange { get; set; } = 2.6;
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
    public double TwoPlayerLayerHopSec { get; set; } = 1.2;
    public double PuffDurationSec { get; set; } = 0.55;
}

public sealed class VillaV2RoomData
{
    public double RoomWidth { get; set; } = 45.0;
    public int RoomCount { get; set; } = 3;
    public double Height { get; set; } = 14.0;
    public double WallThickness { get; set; } = 0.45;
    public double UpperFloorY { get; set; } = 6.5;
    public SpawnPoint[] PlayerSpawns { get; set; } = Array.Empty<SpawnPoint>();
    public DiagonalStairData[] DiagonalStairs { get; set; } = Array.Empty<DiagonalStairData>();
    public BrokenGapData BrokenGap { get; set; } = new();
    public ClimbTrunkData ClimbTrunk { get; set; } = new();
    public RoomDoorData[] RoomDoors { get; set; } = Array.Empty<RoomDoorData>();
    public BackRoomData[] BackRooms { get; set; } = Array.Empty<BackRoomData>();
    public TrapdoorData Trapdoor { get; set; } = new();
    public SecretPassageData[] SecretPassages { get; set; } = Array.Empty<SecretPassageData>();
    public VillaChamberData Chamber { get; set; } = new();
    public VillaLampData[] Lamps { get; set; } = Array.Empty<VillaLampData>();
    public VillaSpotData[] Spots { get; set; } = Array.Empty<VillaSpotData>();

    public double TotalWidth => RoomWidth * RoomCount;
}

public sealed class DiagonalStairData
{
    public int Id { get; set; }
    public int Room { get; set; }
    public double BottomX { get; set; }
    public double BottomY { get; set; }
    public double TopX { get; set; }
    public double TopY { get; set; }
}

public sealed class BrokenGapData
{
    public double X { get; set; } = 74.0;
    public double Width { get; set; } = 3.2;
    public double FloorY { get; set; } = 6.5;
}

public sealed class ClimbTrunkData
{
    public double X { get; set; } = 30.0;
    public double Y { get; set; } = 0.0;
    public double W { get; set; } = 2.2;
    public double H { get; set; } = 1.25;
}

public sealed class RoomDoorData
{
    public int Id { get; set; }
    public double X { get; set; }
    public int Floor { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 0.45;
    public double H { get; set; } = 3.8;
    public bool StartsOpen { get; set; }
}

public sealed class BackRoomData
{
    public int Id { get; set; }
    public string Name { get; set; } = "B1";
    public double Width { get; set; } = 22.0;
    public double Height { get; set; } = 10.0;
    public double MainFloorY { get; set; }
    public double LeftMainX { get; set; }
    public double LeftBackX { get; set; } = 3.0;
    public string LeftMark { get; set; } = "R1";
    public double RightMainX { get; set; }
    public double RightBackX { get; set; } = 19.0;
    public string RightMark { get; set; } = "R2";
    public double LampX { get; set; } = 11.0;
    public double LampY { get; set; } = 3.0;
}

public sealed class TrapdoorData
{
    public double X { get; set; } = 85.5;
    public double W { get; set; } = 2.2;
    public double TopY { get; set; } = 6.5;
    public double BottomY { get; set; } = 0.0;
}

public sealed class SecretPassageData
{
    public int Id { get; set; }
    public string FurnitureShape { get; set; } = "wardrobe";
    public double EntryX { get; set; }
    public double EntryY { get; set; }
    public double ExitX { get; set; }
    public double ExitY { get; set; }
    public string MarkA { get; set; } = "S1→";
    public string MarkB { get; set; } = "←S1";
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(VillaV2Settings))]
[JsonSerializable(typeof(VillaV2RoomData))]
internal partial class VillaV2JsonContext : JsonSerializerContext
{
}

public static class VillaV2DataLoader
{
    public static VillaV2Settings LoadSettings()
    {
        string json = ReadEmbedded("LanternLane.Hunt.Core.Data.villa_v2_settings.json");
        return JsonSerializer.Deserialize(json, VillaV2JsonContext.Default.VillaV2Settings)
               ?? throw new InvalidOperationException("Failed to load villa_v2_settings.json");
    }

    public static VillaV2RoomData LoadVillaV2Room()
    {
        string json = ReadEmbedded("LanternLane.Hunt.Core.Data.villa_v2_room.json");
        return JsonSerializer.Deserialize(json, VillaV2JsonContext.Default.VillaV2RoomData)
               ?? throw new InvalidOperationException("Failed to load villa_v2_room.json");
    }

    private static string ReadEmbedded(string name)
    {
        Assembly asm = typeof(VillaV2DataLoader).Assembly;
        using Stream stream = asm.GetManifestResourceStream(name)
                              ?? throw new InvalidOperationException($"Missing embedded resource: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
