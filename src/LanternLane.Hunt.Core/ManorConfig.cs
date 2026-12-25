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
    public double WideGlowRadius { get; set; } = 5.6;
    public double BeamRange { get; set; } = 10.5;
    public double BeamHalfAngleRad { get; set; } = 0.30;
    public double BeamFocusAuraRadius { get; set; } = 1.35;

    public int MaxFlames { get; set; } = 5;
    public int StartingTraps { get; set; } = 1;
    public int MaxTraps { get; set; } = 2;
    public double TrapSetSec { get; set; } = 0.85;
    public double SecretSlideSec { get; set; } = 1.3;
    public double InteractRange { get; set; } = 2.8;
    public double LampSafeRadius { get; set; } = 5.0;

    public int GhostFavoriteSpotCount { get; set; } = 5;
    public double GhostTravelSecPerSpot { get; set; } = 3.8;
    public double GhostStayMinSec { get; set; } = 18.0;
    public double GhostStayMaxSec { get; set; } = 28.0;
    public double GhostRadius { get; set; } = 0.78;
    public double GhostFleeSpeed { get; set; } = 10.5;
    public double GhostFrightCooldownSec { get; set; } = 6.0;
    public double GhostHuntDurationSec { get; set; } = 6.5;
    public double GhostHuntSpeed { get; set; } = 4.9;
    public double GhostPostHuntBreakSec { get; set; } = 22.0;
    public double GhostSoundMinSec { get; set; } = 3.2;
    public double GhostSoundMaxSec { get; set; } = 5.2;
    public double GhostDisturbanceMinSec { get; set; } = 36.0;
    public double GhostDisturbanceMaxSec { get; set; } = 50.0;

    public double FootprintFadeSec { get; set; } = 30.0;
    public double FootprintStrideUnits { get; set; } = 1.6;
    public double ChildBlockRadius { get; set; } = 4.2;

    public double ThermoStep3MaxDist { get; set; } = 4.6;
    public double ThermoStep2MaxDist { get; set; } = 13.5;
    public double ThermoStep1MaxDist { get; set; } = 28.0;
    public double ThermoFloorPenalty { get; set; } = 1.8;
    public double EarTrumpetStillSec { get; set; } = 0.45;

    public double TugDurationSec { get; set; } = 7.0;
    public double TugArrivalGraceSec { get; set; } = 25.0;
    public double TugBeamGraceSec { get; set; } = 1.8;
    public double TugLungeIntervalMinSec { get; set; } = 2.2;
    public double TugLungeIntervalMaxSec { get; set; } = 3.4;
    public double TugLeanSec { get; set; } = 0.70;
    public double TugLungeSec { get; set; } = 0.68;
    public double TugLungeShiftUnits { get; set; } = 1.6;
    public double TugPullStrength { get; set; } = 1.8;
    public double TugCounterBonus { get; set; } = 1.55;

    // A gentler rope for whoever plays by tapping: the figure cannot step against the pull while the finger shines.
    public double TapTugDurationSec { get; set; } = 5.0;
    public double TapTugBeamGraceSec { get; set; } = 3.5;
    public double TapTugLungeShiftUnits { get; set; } = 1.0;
    public double TapTugPullStrength { get; set; } = 0.6;

    public double PartnerFollowDistance { get; set; } = 2.4;
    public double PartnerStuckHopSec { get; set; } = 2.8;
    public double RoomFadeSec { get; set; } = 0.22;
    public double DoorPushSec { get; set; } = 0.16;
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
    public string Ambience { get; set; } = "clock";
    public string FloorType { get; set; } = "wood";
    public int FloorLevel { get; set; } = 1;
    public int MapX { get; set; }
    public int MapY { get; set; }
    public double WorldX { get; set; }
    public double WorldY { get; set; }
    public double DepthZ { get; set; }
    public bool HasChristmasTree { get; set; }
    public double TreeX { get; set; }
    public double StarX { get; set; } = 14.0;
    public double StarY { get; set; } = 2.6;
    public ManorLampDef[] Lamps { get; set; } = Array.Empty<ManorLampDef>();
}

public sealed class ManorLinkDef
{
    public int Id { get; set; }
    public string Kind { get; set; } = "SideDoor"; // SideDoor, Stairs, BackDoor, SecretPassage, Trapdoor, Dumbwaiter, BelfryGate
    public int RoomA { get; set; }
    public double XA { get; set; }
    public double YA { get; set; }
    public string LabelADe { get; set; } = "";
    public int RoomB { get; set; }
    public double XB { get; set; }
    public double YB { get; set; }
    public string LabelBDe { get; set; } = "";
    public bool GhostCanUse { get; set; } = true;
    public bool StartsOpen { get; set; } = true;
    public bool StartsUnlocked { get; set; } = true;
}

public sealed class ManorSpotDef
{
    public int Id { get; set; }
    public int RoomId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 2.0;
    public double H { get; set; } = 2.4;
    public string Shape { get; set; } = "wardrobe";
    /// <summary>Where the witch sits here (trunk lid, windowsill, chair), in room units.</summary>
    public double PerchX { get; set; }
    public double PerchY { get; set; }
    public string NameDe { get; set; } = "";
    public string TraceDe { get; set; } = "";
    public int[] Neighbors { get; set; } = Array.Empty<int>();
}

public sealed class ManorNightDef
{
    public int NightNumber { get; set; } = 1;
    public string GhostKey { get; set; } = "dustwick";
    public string GhostNameDe { get; set; } = "Staubwicht";
    public string HabitHintDe { get; set; } = "";
    public string AlbumQuoteDe { get; set; } = "";
    public int[] OpenRoomIds { get; set; } = [0, 1, 2, 3];
    public double FootprintFadeMult { get; set; } = 1.0;
    public double SoundIntervalMult { get; set; } = 1.0;
    public double StayDurationMult { get; set; } = 1.0;
    public double ColdTrailSec { get; set; } = 0.0;
    public double LampBlowoutBias { get; set; } = 0.30;
    public double SoundLoudnessMult { get; set; } = 1.0;
    /// <summary>How often this ghost has to be held before it gives up (later ghosts wriggle free first).</summary>
    public int HoldsNeeded { get; set; } = 1;
    /// <summary>The witch: sits still like a doll while light falls on her, and is gone when it leaves her.</summary>
    public bool SitsLikeADoll { get; set; }
    /// <summary>Every ghost has its own voice: above 1 is small and bright, below 1 is big and deep.</summary>
    public double VoicePitch { get; set; } = 1.0;
}

public sealed class ManorLayoutData
{
    public double RoomWidth { get; set; } = 28.0;
    public double RoomHeight { get; set; } = 14.0;
    public int StartRoomId { get; set; } = 0;
    public double StartP1X { get; set; } = 7.0;
    public double StartP2X { get; set; } = 4.8;
    public int BelfryLeverRoomId { get; set; } = 7;
    public double BelfryLeverX { get; set; } = 11.4;
    public int BelfryGateLinkId { get; set; } = 12;
    public int BelfryGiftRoomId { get; set; } = 8;
    public double BelfryGiftX { get; set; } = 16.5;
    public double BelfryRewardTrapX { get; set; } = 10.2;
    public ManorRoomDef[] Rooms { get; set; } = Array.Empty<ManorRoomDef>();
    public ManorLinkDef[] Links { get; set; } = Array.Empty<ManorLinkDef>();
    public ManorSpotDef[] Spots { get; set; } = Array.Empty<ManorSpotDef>();
    public ManorNightDef[] Nights { get; set; } = Array.Empty<ManorNightDef>();
}

public sealed class ManorSaveData
{
    public int HighestUnlockedNight { get; set; } = 1;
    public int[] CompletedNights { get; set; } = Array.Empty<int>();
    public int[] CollectedStarRooms { get; set; } = Array.Empty<int>();
    public bool BelfryGiftOpened { get; set; }
    public bool FunnyHatUnlocked { get; set; }
    public double MasterVolume { get; set; } = 1.0;
    public double GhostVolume { get; set; } = 1.0;
    public double RoomVolume { get; set; } = 1.0;
    public double MusicVolume { get; set; } = 0.72;
    public bool TapToPlay { get; set; } // the second way to play: taps instead of keys

    public bool IsNightCompleted(int n) => CompletedNights.Contains(n);
    public int CaughtGhostCount => CompletedNights.Distinct().Count();

    public void MarkNightCompleted(int nightNumber, int totalNights = 6)
    {
        if (!CompletedNights.Contains(nightNumber))
            CompletedNights = CompletedNights.Append(nightNumber).OrderBy(x => x).ToArray();
        if (nightNumber + 1 <= totalNights && HighestUnlockedNight < nightNumber + 1)
            HighestUnlockedNight = nightNumber + 1;
    }

    /// <summary>Saves from before a night was added: whoever finished the last night of then may go on to the new one.</summary>
    public void UnlockNewNights(int totalNights)
    {
        if (CompletedNights.Length > 0)
            HighestUnlockedNight = Math.Clamp(CompletedNights.Max() + 1, HighestUnlockedNight, Math.Max(HighestUnlockedNight, totalNights));
    }

    public void MarkStarCollected(int roomId, int totalRooms = 9)
    {
        if (!CollectedStarRooms.Contains(roomId))
            CollectedStarRooms = CollectedStarRooms.Append(roomId).OrderBy(x => x).ToArray();
        if (CollectedStarRooms.Length >= totalRooms)
            FunnyHatUnlocked = true;
    }

    public string ToJson() => JsonSerializer.Serialize(this, ManorJsonContext.Default.ManorSaveData);

    public static ManorSaveData FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new ManorSaveData();
        try
        {
            return JsonSerializer.Deserialize(json, ManorJsonContext.Default.ManorSaveData) ?? new ManorSaveData();
        }
        catch
        {
            return new ManorSaveData();
        }
    }

    public void SaveToFile(string path)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, ToJson());
    }

    public static ManorSaveData LoadFromFile(string path) =>
        File.Exists(path) ? FromJson(File.ReadAllText(path)) : new ManorSaveData();
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, WriteIndented = true)]
[JsonSerializable(typeof(ManorSettings))]
[JsonSerializable(typeof(ManorLayoutData))]
[JsonSerializable(typeof(ManorSaveData))]
internal sealed partial class ManorJsonContext : JsonSerializerContext
{
}

public static class ManorDataLoader
{
    public static ManorSettings LoadSettings(string? jsonOverride = null)
    {
        string json = jsonOverride ?? ReadEmbedded("Data.manor_settings.json");
        return JsonSerializer.Deserialize(json, ManorJsonContext.Default.ManorSettings) ?? new ManorSettings();
    }

    public static ManorLayoutData LoadLayout(string? jsonOverride = null)
    {
        string json = jsonOverride ?? ReadEmbedded("Data.manor_layout.json");
        return JsonSerializer.Deserialize(json, ManorJsonContext.Default.ManorLayoutData) ?? new ManorLayoutData();
    }

    private static string ReadEmbedded(string suffix)
    {
        var asm = typeof(ManorDataLoader).Assembly;
        string? name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        if (name == null) throw new FileNotFoundException($"Missing embedded Manor resource '{suffix}'.");
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
