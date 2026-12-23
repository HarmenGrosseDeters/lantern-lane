using System.Text;

namespace LanternLane.Vigil.Core.World;

/// <summary>
/// Manages one save file per level (<c>vigil_save_&lt;levelId&gt;.json</c>) plus a small cross-room
/// profile (<c>vigil_profile.json</c>) using atomic write-to-temp-and-rename and automatic
/// <c>.bak</c> preservation of unreadable/damaged files.
/// </summary>
public sealed class VigilSaveStore
{
    public const string ProfileFileName = "vigil_profile.json";
    public const string LegacySaveFileName = "vigil_save.json";

    public string DirectoryPath { get; }

    public VigilSaveStore(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
            throw new ArgumentException("Save directory path cannot be empty.", nameof(directoryPath));
        DirectoryPath = directoryPath;
    }

    public string GetProfilePath() => Path.Combine(DirectoryPath, ProfileFileName);

    public string GetLegacySavePath() => Path.Combine(DirectoryPath, LegacySaveFileName);

    public string GetLevelSavePath(string levelId) =>
        Path.Combine(DirectoryPath, $"vigil_save_{SanitizeLevelId(levelId)}.json");

    public bool HasLevelSave(string levelId) =>
        TryLoadLevelSave(levelId, out _, out _, out _);

    public bool TryLoadLevelSave(string levelId, out VigilSaveData? save, out string? cleanJson, out bool backedUpCorrupt)
    {
        save = null;
        cleanJson = null;
        backedUpCorrupt = false;
        if (string.IsNullOrWhiteSpace(levelId)) return false;

        string path = GetLevelSavePath(levelId);
        if (File.Exists(path))
        {
            if (TryReadAndValidateLevelFile(path, expectedLevelId: levelId, out save, out cleanJson))
                return true;

            BackupCorruptFile(path);
            backedUpCorrupt = true;
            return false;
        }

        // Backward compatibility: migrate/read legacy single-slot vigil_save.json only if it matches this level
        string legacyPath = GetLegacySavePath();
        if (File.Exists(legacyPath))
        {
            string raw;
            try
            {
                raw = File.ReadAllText(legacyPath, Encoding.UTF8);
            }
            catch
            {
                BackupCorruptFile(legacyPath);
                backedUpCorrupt = true;
                return false;
            }

            if (!VigilSaveData.TryParseAndClean(raw, out var cleaned, out _) || cleaned == null)
            {
                BackupCorruptFile(legacyPath);
                backedUpCorrupt = true;
                return false;
            }

            if (string.Equals(cleaned.LevelId, levelId, StringComparison.OrdinalIgnoreCase))
            {
                save = cleaned;
                cleanJson = cleaned.ToJson();
                return true;
            }
        }

        return false;
    }

    public bool SaveLevel(string levelId, string saveJson, IEnumerable<string>? additionalCompletedLevels = null)
    {
        if (string.IsNullOrWhiteSpace(levelId)) return false;
        if (!VigilSaveData.TryParseAndClean(saveJson, out var cleaned, out _) || cleaned == null)
            return false;

        // Enforce slot ownership so a payload can never be stamped onto another level
        if (!string.Equals(cleaned.LevelId, levelId, StringComparison.OrdinalIgnoreCase))
            return false;

        var profile = LoadProfile(out _);
        var mergedCompleted = new HashSet<string>(profile.CompletedLevelIds, StringComparer.OrdinalIgnoreCase);
        if (cleaned.CompletedLevelIds != null)
            foreach (var c in cleaned.CompletedLevelIds) mergedCompleted.Add(c);
        if (additionalCompletedLevels != null)
            foreach (var c in additionalCompletedLevels)
                if (!string.IsNullOrWhiteSpace(c)) mergedCompleted.Add(c.Trim());
        if (cleaned.VictoryAchieved)
            mergedCompleted.Add(levelId);

        cleaned.CompletedLevelIds = mergedCompleted.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
        profile.CompletedLevelIds = new List<string>(cleaned.CompletedLevelIds);
        profile.LastLevelId = levelId;

        WriteFileAtomic(GetLevelSavePath(levelId), cleaned.ToJson());
        WriteFileAtomic(GetProfilePath(), profile.ToJson());
        return true;
    }

    public void DeleteLevelSave(string levelId)
    {
        if (string.IsNullOrWhiteSpace(levelId)) return;

        string path = GetLevelSavePath(levelId);
        if (File.Exists(path))
            File.Delete(path);

        // Also remove legacy vigil_save.json only if it belonged to this level
        string legacyPath = GetLegacySavePath();
        if (File.Exists(legacyPath))
        {
            try
            {
                string raw = File.ReadAllText(legacyPath, Encoding.UTF8);
                if (VigilSaveData.TryParseAndClean(raw, out var legacy, out _) && legacy != null
                    && string.Equals(legacy.LevelId, levelId, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(legacyPath);
                }
            }
            catch
            {
                BackupCorruptFile(legacyPath);
            }
        }

        var profile = LoadProfile(out _);
        if (string.Equals(profile.LastLevelId, levelId, StringComparison.OrdinalIgnoreCase))
        {
            profile.LastLevelId = FindAnyValidSavedLevelId(excludeLevelId: levelId);
            WriteFileAtomic(GetProfilePath(), profile.ToJson());
        }
    }

    public VigilProfileData LoadProfile(out bool backedUpCorrupt)
    {
        backedUpCorrupt = false;
        string path = GetProfilePath();
        if (File.Exists(path))
        {
            try
            {
                string raw = File.ReadAllText(path, Encoding.UTF8);
                if (VigilProfileData.TryParseAndClean(raw, out var profile, out _) && profile != null)
                    return profile;
            }
            catch
            {
                // Fall through to backup
            }

            BackupCorruptFile(path);
            backedUpCorrupt = true;
        }

        // Recover profile summary from any valid per-level or legacy save file
        var recovered = new VigilProfileData();
        var completed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (lvlId, save) in EnumerateValidSaves())
        {
            recovered.LastLevelId ??= lvlId;
            if (save.VictoryAchieved) completed.Add(lvlId);
            if (save.CompletedLevelIds != null)
                foreach (var c in save.CompletedLevelIds) completed.Add(c);
        }

        recovered.CompletedLevelIds = completed.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
        return recovered;
    }

    public bool TryGetContinueSave(out string levelId, out VigilSaveData? save, out VigilProfileData profile)
    {
        profile = LoadProfile(out _);
        save = null;
        levelId = "";

        if (!string.IsNullOrWhiteSpace(profile.LastLevelId)
            && TryLoadLevelSave(profile.LastLevelId!, out var lastSave, out _, out _)
            && lastSave != null)
        {
            levelId = profile.LastLevelId!;
            save = lastSave;
            return true;
        }

        foreach (var (candidateId, candidateSave) in EnumerateValidSaves())
        {
            levelId = candidateId;
            save = candidateSave;
            return true;
        }

        return false;
    }

    public IReadOnlyList<(string LevelId, VigilSaveData Save)> EnumerateValidSaves()
    {
        var results = new List<(string, VigilSaveData)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(DirectoryPath)) return results;

        foreach (var file in Directory.GetFiles(DirectoryPath, "vigil_save_*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                string raw = File.ReadAllText(file, Encoding.UTF8);
                if (VigilSaveData.TryParseAndClean(raw, out var cleaned, out _) && cleaned != null && !string.IsNullOrWhiteSpace(cleaned.LevelId))
                {
                    if (seen.Add(cleaned.LevelId!))
                        results.Add((cleaned.LevelId!, cleaned));
                }
                else
                {
                    BackupCorruptFile(file);
                }
            }
            catch
            {
                BackupCorruptFile(file);
            }
        }

        string legacyPath = GetLegacySavePath();
        if (File.Exists(legacyPath))
        {
            try
            {
                string raw = File.ReadAllText(legacyPath, Encoding.UTF8);
                if (VigilSaveData.TryParseAndClean(raw, out var cleaned, out _) && cleaned != null && !string.IsNullOrWhiteSpace(cleaned.LevelId))
                {
                    if (seen.Add(cleaned.LevelId!))
                        results.Add((cleaned.LevelId!, cleaned));
                }
                else
                {
                    BackupCorruptFile(legacyPath);
                }
            }
            catch
            {
                BackupCorruptFile(legacyPath);
            }
        }

        return results;
    }

    private string? FindAnyValidSavedLevelId(string? excludeLevelId)
    {
        foreach (var (id, _) in EnumerateValidSaves())
        {
            if (excludeLevelId != null && string.Equals(id, excludeLevelId, StringComparison.OrdinalIgnoreCase))
                continue;
            return id;
        }
        return null;
    }

    private static bool TryReadAndValidateLevelFile(string path, string expectedLevelId, out VigilSaveData? save, out string? cleanJson)
    {
        save = null;
        cleanJson = null;
        try
        {
            string raw = File.ReadAllText(path, Encoding.UTF8);
            if (!VigilSaveData.TryParseAndClean(raw, out var cleaned, out _) || cleaned == null)
                return false;
            if (!string.Equals(cleaned.LevelId, expectedLevelId, StringComparison.OrdinalIgnoreCase))
                return false;

            save = cleaned;
            cleanJson = cleaned.ToJson();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void WriteFileAtomic(string targetPath, string content)
    {
        string? dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string tmpPath = targetPath + ".tmp";
        File.WriteAllText(tmpPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tmpPath, targetPath, overwrite: true);
    }

    private static void BackupCorruptFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            string bakPath = path + ".bak";
            File.Move(path, bakPath, overwrite: true);
        }
        catch
        {
            // Keep game running even if filesystem blocks rename
        }
    }

    public static string SanitizeLevelId(string levelId)
    {
        var sb = new StringBuilder(levelId.Length);
        foreach (char c in levelId.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
                sb.Append(c);
            else
                sb.Append('_');
        }
        return sb.Length > 0 ? sb.ToString() : "unknown";
    }
}
