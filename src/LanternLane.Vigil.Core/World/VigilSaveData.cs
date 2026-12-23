using System.Text.Json;
using LanternLane.Vigil.Core.Combat;

namespace LanternLane.Vigil.Core.World;

public enum SaveParseStatus
{
    Ok,
    Corrupt,
    NewerVersion
}

/// <summary>
/// Compact JSON-serializable per-room progression state saved automatically at Shrines,
/// Shortcuts, and upon Victory / Level Completion.
/// </summary>
public sealed class VigilSaveData
{
    public const int MinSupportedVersion = 1;
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;
    public string? LevelId { get; set; } = "chapel";
    public DifficultyPreset Difficulty { get; set; } = DifficultyPreset.Standard;
    public List<TrapKind>? UnlockedTraps { get; set; } = new();
    public TrapKind SelectedTrap { get; set; } = TrapKind.SaltSeal;
    public List<RelicKind>? CollectedRelics { get; set; } = new();
    public List<RelicKind>? EquippedRelics { get; set; } = new();
    public List<int>? DestroyedObstacleIds { get; set; } = new();
    public List<int>? PulledLeverIds { get; set; } = new();
    public List<int>? CollectedPickupIds { get; set; } = new();
    public bool BossDefeated { get; set; }
    public bool VictoryAchieved { get; set; }
    public List<string>? CompletedLevelIds { get; set; } = new();
    public double SimTimeSec { get; set; }
    public long SavedAtUtcTicks { get; set; }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static VigilSaveData? FromJson(string json) =>
        TryParseAndClean(json, out var cleaned, out _, out _) ? cleaned : null;

    /// <summary>
    /// Parses, validates, and sanitizes a save payload completely without side effects.
    /// Rejects malformed JSON, unsupported versions, negative/non-finite timestamps, and v2+ saves
    /// missing a level id; cleans null collections and out-of-range enum entries so applying
    /// the result can never leave the game in a half-loaded or unsaveable state.
    /// </summary>
    public static bool TryParseAndClean(string? json, out VigilSaveData? cleaned, out string error) =>
        TryParseAndClean(json, out cleaned, out _, out error);

    public static bool TryParseAndClean(string? json, out VigilSaveData? cleaned, out SaveParseStatus status, out string error)
    {
        cleaned = null;
        status = SaveParseStatus.Corrupt;
        error = "";

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Save JSON is empty.";
            return false;
        }

        VigilSaveData? raw;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = "Save JSON root must be an object.";
                return false;
            }

            if (TryInspectVersion(doc.RootElement, out bool hasVersion, out int parsedVersion))
            {
                if (hasVersion && parsedVersion > CurrentVersion)
                {
                    status = SaveParseStatus.NewerVersion;
                    error = $"Save version {parsedVersion} is newer than supported version {CurrentVersion}.";
                    return false;
                }
                if (hasVersion && parsedVersion < MinSupportedVersion)
                {
                    error = $"Unsupported save version {parsedVersion} (supported: {MinSupportedVersion}..{CurrentVersion}).";
                    return false;
                }
            }
            else
            {
                error = "Save JSON has a non-integer 'version' field.";
                return false;
            }

            raw = JsonSerializer.Deserialize<VigilSaveData>(json, JsonOpts);
        }
        catch (Exception ex)
        {
            error = $"Save JSON is unreadable: {ex.Message}";
            return false;
        }

        if (raw == null)
        {
            error = "Save JSON deserialized to null.";
            return false;
        }

        if (raw.Version > CurrentVersion)
        {
            status = SaveParseStatus.NewerVersion;
            error = $"Save version {raw.Version} is newer than supported version {CurrentVersion}.";
            return false;
        }

        if (raw.Version < MinSupportedVersion)
        {
            error = $"Unsupported save version {raw.Version} (supported: {MinSupportedVersion}..{CurrentVersion}).";
            return false;
        }

        if (!double.IsFinite(raw.SimTimeSec) || raw.SimTimeSec < 0.0)
        {
            error = $"Invalid save timestamp SimTimeSec={raw.SimTimeSec}.";
            return false;
        }

        string? levelId = string.IsNullOrWhiteSpace(raw.LevelId) ? null : raw.LevelId.Trim();
        if (levelId == null)
        {
            if (raw.Version == 1)
            {
                // Legacy v1 saves predate multi-room support and always belonged to the chapel.
                levelId = "chapel";
            }
            else
            {
                error = "Save version 2 is missing a valid 'levelId'.";
                return false;
            }
        }

        var difficulty = Enum.IsDefined(typeof(DifficultyPreset), raw.Difficulty)
            ? raw.Difficulty
            : DifficultyPreset.Standard;

        var traps = new List<TrapKind> { TrapKind.SaltSeal };
        if (raw.UnlockedTraps != null)
        {
            foreach (var t in raw.UnlockedTraps)
            {
                if (Enum.IsDefined(typeof(TrapKind), t) && !traps.Contains(t))
                    traps.Add(t);
            }
        }
        traps.Sort((a, b) => ((int)a).CompareTo((int)b));

        var selectedTrap = Enum.IsDefined(typeof(TrapKind), raw.SelectedTrap) && traps.Contains(raw.SelectedTrap)
            ? raw.SelectedTrap
            : TrapKind.SaltSeal;

        var collectedRelics = new List<RelicKind>();
        if (raw.CollectedRelics != null)
        {
            foreach (var r in raw.CollectedRelics)
            {
                if (Enum.IsDefined(typeof(RelicKind), r) && !collectedRelics.Contains(r))
                    collectedRelics.Add(r);
            }
        }

        var equippedRelics = new List<RelicKind>();
        if (raw.EquippedRelics != null)
        {
            foreach (var r in raw.EquippedRelics)
            {
                if (Enum.IsDefined(typeof(RelicKind), r)
                    && collectedRelics.Contains(r)
                    && !equippedRelics.Contains(r)
                    && equippedRelics.Count < PlayerState.MaxRelicSockets)
                {
                    equippedRelics.Add(r);
                }
            }
        }

        var destroyedIds = raw.DestroyedObstacleIds != null
            ? raw.DestroyedObstacleIds.Distinct().ToList()
            : new List<int>();
        var pulledIds = raw.PulledLeverIds != null
            ? raw.PulledLeverIds.Distinct().ToList()
            : new List<int>();
        var pickupIds = raw.CollectedPickupIds != null
            ? raw.CollectedPickupIds.Distinct().ToList()
            : new List<int>();

        var completedIds = new List<string>();
        if (raw.CompletedLevelIds != null)
        {
            foreach (var id in raw.CompletedLevelIds)
            {
                if (!string.IsNullOrWhiteSpace(id))
                {
                    string trimmed = id.Trim();
                    if (!completedIds.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                        completedIds.Add(trimmed);
                }
            }
        }

        cleaned = new VigilSaveData
        {
            Version = CurrentVersion,
            LevelId = levelId,
            Difficulty = difficulty,
            UnlockedTraps = traps,
            SelectedTrap = selectedTrap,
            CollectedRelics = collectedRelics,
            EquippedRelics = equippedRelics,
            DestroyedObstacleIds = destroyedIds,
            PulledLeverIds = pulledIds,
            CollectedPickupIds = pickupIds,
            BossDefeated = raw.BossDefeated,
            VictoryAchieved = raw.VictoryAchieved,
            CompletedLevelIds = completedIds,
            SimTimeSec = raw.SimTimeSec,
            SavedAtUtcTicks = raw.SavedAtUtcTicks > 0 ? raw.SavedAtUtcTicks : 0
        };
        status = SaveParseStatus.Ok;
        return true;
    }

    internal static bool TryInspectVersion(JsonElement root, out bool hasVersion, out int version)
    {
        hasVersion = false;
        version = 0;
        foreach (var prop in root.EnumerateObject())
        {
            if (string.Equals(prop.Name, "version", StringComparison.OrdinalIgnoreCase))
            {
                hasVersion = true;
                if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt32(out int v))
                {
                    version = v;
                    return true;
                }
                return false;
            }
        }
        return true;
    }
}

/// <summary>
/// Small cross-room profile recording which level was played last and which levels have been completed.
/// </summary>
public sealed class VigilProfileData
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public string? LastLevelId { get; set; }
    public List<string> CompletedLevelIds { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static bool TryParseAndClean(string? json, out VigilProfileData? cleaned, out string error) =>
        TryParseAndClean(json, out cleaned, out _, out error);

    public static bool TryParseAndClean(string? json, out VigilProfileData? cleaned, out SaveParseStatus status, out string error)
    {
        cleaned = null;
        status = SaveParseStatus.Corrupt;
        error = "";

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Profile JSON is empty.";
            return false;
        }

        VigilProfileData? raw;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = "Profile JSON root must be an object.";
                return false;
            }

            if (VigilSaveData.TryInspectVersion(doc.RootElement, out bool hasVersion, out int parsedVersion))
            {
                if (hasVersion && parsedVersion > CurrentVersion)
                {
                    status = SaveParseStatus.NewerVersion;
                    error = $"Profile version {parsedVersion} is newer than supported version {CurrentVersion}.";
                    return false;
                }
                if (hasVersion && parsedVersion < CurrentVersion)
                {
                    error = $"Unsupported profile version {parsedVersion}.";
                    return false;
                }
            }
            else
            {
                error = "Profile JSON has a non-integer 'version' field.";
                return false;
            }

            raw = JsonSerializer.Deserialize<VigilProfileData>(json, JsonOpts);
        }
        catch (Exception ex)
        {
            error = $"Profile JSON is unreadable: {ex.Message}";
            return false;
        }

        if (raw == null)
        {
            error = "Profile JSON deserialized to null.";
            return false;
        }

        if (raw.Version > CurrentVersion)
        {
            status = SaveParseStatus.NewerVersion;
            error = $"Profile version {raw.Version} is newer than supported version {CurrentVersion}.";
            return false;
        }

        if (raw.Version != CurrentVersion)
        {
            error = $"Unsupported profile version {raw.Version}.";
            return false;
        }

        var completed = new List<string>();
        if (raw.CompletedLevelIds != null)
        {
            foreach (var id in raw.CompletedLevelIds)
            {
                if (!string.IsNullOrWhiteSpace(id))
                {
                    string trimmed = id.Trim();
                    if (!completed.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                        completed.Add(trimmed);
                }
            }
        }

        cleaned = new VigilProfileData
        {
            Version = CurrentVersion,
            LastLevelId = string.IsNullOrWhiteSpace(raw.LastLevelId) ? null : raw.LastLevelId.Trim(),
            CompletedLevelIds = completed
        };
        status = SaveParseStatus.Ok;
        return true;
    }
}
