using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LanternLane.Hunt.Core;

public sealed class ManorSettings
{
    public double FixedDt { get; set; } = 1.0 / 60.0;
    public double Gravity { get; set; } = 28.0;
    public double MaxFallSpeed { get; set; } = 18.0;
    public double MoveSpeed { get; set; } = 8.4;
    public double FocusMoveSpeed { get; set; } = 4.8;
    public double GroundAccel { get; set; } = 60.0;
    public double AirAccel { get; set; } = 36.0;
    public double JumpSpeed { get; set; } = 11.8;
    public double CoyoteSec { get; set; } = 0.12;
    public double JumpBufferSec { get; set; } = 0.12;
    public double PlayerHalfWidth { get; set; } = 0.42;
    public double PlayerHeight { get; set; } = 1.65;
    public double WideGlowRadius { get; set; } = 4.8;
    public double BeamRange { get; set; } = 15.5;
    public double BeamHalfAngleRad { get; set; } = 0.28;
    public double BeamFocusAuraRadius { get; set; } = 1.25;

    public int MaxFlames { get; set; } = 5;
    public int StartingTraps { get; set; } = 1;
    public int MaxTraps { get; set; } = 2;
    public double TrapSetSec { get; set; } = 1.5;
    public double SecretSlideSec { get; set; } = 1.5;
    public double InteractRange { get; set; } = 2.6;
    public double LampSafeRadius { get; set; } = 4.8;

    public int GhostFavoriteSpotCount { get; set; } = 5;
    public double GhostTravelSecPerSpot { get; set; } = 3.8;
    public double GhostStayMinSec { get; set; } = 15.0;
    public double GhostStayMaxSec { get; set; } = 25.0;
    public double GhostRadius { get; set; } = 0.72;
    public double GhostFleeSpeed { get; set; } = 11.0;
    public double GhostFrightCooldownSec { get; set; } = 7.5;
    public double GhostHuntDurationSec { get; set; } = 9.0;
    public double GhostHuntSpeed { get; set; } = 5.4;
    public double GhostPostHuntBreakSec { get; set; } = 22.0;
    public double GhostSoundMinSec { get; set; } = 5.0;
    public double GhostSoundMaxSec { get; set; } = 8.5;
    public double GhostDisturbanceMinSec { get; set; } = 42.0;
    public double GhostDisturbanceMaxSec { get; set; } = 58.0;

    public double FootprintFadeSec { get; set; } = 26.0;
    public double FootprintStrideUnits { get; set; } = 1.8;
    public double ChildBlockRadius { get; set; } = 4.2;

    public double ThermoStep3MaxDist { get; set; } = 9.5;
    public double ThermoStep2MaxDist { get; set; } = 22.0;
    public double ThermoStep1MaxDist { get; set; } = 40.0;
    public double ThermoFloorPenalty { get; set; } = 1.8;
    public double EarTrumpetStillSec { get; set; } = 0.9;

    public double TugDurationSec { get; set; } = 9.5;
    public double TugArrivalGraceSec { get; set; } = 22.0;
    public double TugBeamGraceSec { get; set; } = 1.2;
    public double TugLungeIntervalMinSec { get; set; } = 2.0;
    public double TugLungeIntervalMaxSec { get; set; } = 3.2;
    public double TugLeanSec { get; set; } = 0.65;
    public double TugLungeSec { get; set; } = 0.72;
    public double TugLungeShiftUnits { get; set; } = 2.0;
    public double TugPullStrength { get; set; } = 2.6;
    public double TugCounterBonus { get; set; } = 1.45;

    public double PartnerFollowDistance { get; set; } = 2.4;
    public double PartnerStuckHopSec { get; set; } = 2.8;
    public double RoomFadeSec { get; set; } = 0.22;
    public bool EasyMode { get; set; } = true;
}

public sealed class ManorLampDef
{
    public int Id { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public bool StartsLit { get; set; }
}

public sealed class ManorRoomDef
{
    public int Id { get; set; }
    public string Key { get; set; } = "";
    public string NameDe { get; set; } = "";
    public string ArtKey { get; set; } = "";
    public string Ambience { get; set; } = "quiet";
    public string FloorType { get; set; } = "wood";
    public int FloorLevel { get; set; } = 1;
    public int MapX { get; set; }
    public int MapY { get; set; }
    public double WorldX { get; set; }
    public double WorldY { get; set; }
    public double DepthZ { get; set; }
    public bool HasChristmasTree { get; set; }
    public double TreeX { get; set; }
    public double StarX { get; set; }
    public double StarY { get; set; }
    public ManorLampDef[] Lamps { get; set; } = Array.Empty<ManorLampDef>();
}

public sealed class ManorLinkDef
{
    public int Id { get; set; }
    public string Kind { get; set; } = "SideDoor"; // SideDoor, BackDoor, Stairs, Trapdoor, Dumbwaiter, SecretPassage, LockedGate
    public int RoomA { get; set; }
    public double XA { get; set; }
    public double YA { get; set; }
    public string LabelADe { get; set; } = "";
    public int RoomB { get; set; }
    public double XB { get; set; }
    public double YB { get; set; }
    public string LabelBDe { get; set; } = "";
    public bool GhostCanUse { get; set; } = true;
    public bool StartsOpen { get; set; }
    public bool StartsUnlocked { get; set; } = true;
}

public sealed class ManorSpotDef
{
    public int Id { get; set; }
    public int RoomId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 1.8;
    public double H { get; set; } = 2.2;
    public string Shape { get; set; } = "wardrobe";
    public string NameDe { get; set; } = "";
    public int[] Neighbors { get; set; } = Array.Empty<int>();
}

public sealed class ManorNightDef
{
    public int NightNumber { get; set; } = 1;
    public string GhostKey { get; set; } = "dustwick";
    public string GhostNameDe { get; set; } = "Staubwicht";
    public string AlbumQuoteDe { get; set; } = "";
    public int[] OpenRoomIds { get; set; } = Array.Empty<int>();
}

public sealed class ManorLayoutData
{
    public double RoomWidth { get; set; } = 28.0;
    public double RoomHeight { get; set; } = 14.0;
    public int StartRoomId { get; set; }
    public double StartP1X { get; set; } = 5.4;
    public double StartP2X { get; set; } = 3.4;
    public ManorRoomDef[] Rooms { get; set; } = Array.Empty<ManorRoomDef>();
    public ManorLinkDef[] Links { get; set; } = Array.Empty<ManorLinkDef>();
    public ManorSpotDef[] Spots { get; set; } = Array.Empty<ManorSpotDef>();
    public ManorNightDef[] Nights { get; set; } = Array.Empty<ManorNightDef>();
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ManorSettings))]
[JsonSerializable(typeof(ManorLayoutData))]
internal partial class ManorJsonContext : JsonSerializerContext
{
}

public static class ManorDataLoader
{
    public static ManorSettings LoadSettings()
    {
        string json = ReadEmbedded("LanternLane.Hunt.Core.Data.manor_settings.json");
        return JsonSerializer.Deserialize(json, ManorJsonContext.Default.ManorSettings)
               ?? throw new InvalidOperationException("Failed to load manor_settings.json");
    }

    public static ManorLayoutData LoadLayout()
    {
        string json = ReadEmbedded("LanternLane.Hunt.Core.Data.manor_layout.json");
        return JsonSerializer.Deserialize(json, ManorJsonContext.Default.ManorLayoutData)
               ?? throw new InvalidOperationException("Failed to load manor_layout.json");
    }

    private static string ReadEmbedded(string name)
    {
        Assembly asm = typeof(ManorDataLoader).Assembly;
        using Stream stream = asm.GetManifestResourceStream(name)
                              ?? throw new InvalidOperationException($"Missing embedded resource: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
