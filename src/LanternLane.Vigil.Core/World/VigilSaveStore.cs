using System.Text;

namespace LanternLane.Vigil.Core.World;

public enum SaveLoadStatus
{
    Loaded,
    NotFound,
    ReadError,
    NewerVersion,
    CorruptBackedUp
}

/// <summary>
/// Manages one save file per level (<c>vigil_save_&lt;levelId&gt;.json</c>) plus a small cross-room
/// profile (<c>vigil_profile.json</c>) using atomic write-to-temp-and-rename, retry on transient
/// read/lock errors, non-overwriting <c>.bak</c> preservation of corrupt files, and hands-off
/// handling of newer-version save files.
/// </summary>
public sealed class VigilSaveStore
{
    public const string ProfileFileName = "vigil_profile.json";
    public const string LegacySaveFileName = "vigil_save.json";

    public const int DefaultReadRetryAttempts = 5;
    public const int DefaultReadRetryDelayMs = 25;

    private readonly Func<string, bool> levelExistsPredicate;
    private readonly int readRetryAttempts;
    private readonly int readRetryDelayMs;
    private readonly Action<int>? onReadRetry;
    private long lastStampedUtcTicks;

    public string DirectoryPath { get; }

    public VigilSaveStore(string directoryPath)
        : this(directoryPath, levelExists: null, DefaultReadRetryAttempts, DefaultReadRetryDelayMs, onReadRetry: null)
    {
    }

    public VigilSaveStore(
        string directoryPath,
        Func<string, bool>? levelExists = null,
        int readRetryAttempts = DefaultReadRetryAttempts,
        int readRetryDelayMs = DefaultReadRetryDelayMs,
        Action<int>? onReadRetry = null)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
            throw new ArgumentException("Save directory path cannot be empty.", nameof(directoryPath));
        DirectoryPath = directoryPath;
        levelExistsPredicate = levelExists ?? LevelLoader.LevelExists;
        this.readRetryAttempts = Math.Max(1, readRetryAttempts);
        this.readRetryDelayMs = Math.Max(0, readRetryDelayMs);
        this.onReadRetry = onReadRetry;
    }

    public string GetProfilePath() => Path.Combine(DirectoryPath, ProfileFileName);

    public string GetLegacySavePath() => Path.Combine(DirectoryPath, LegacySaveFileName);

    public string GetLevelSavePath(string levelId) =>
        Path.Combine(DirectoryPath, $"vigil_save_{SanitizeLevelId(levelId)}.json");

    public bool HasLevelSave(string levelId) =>
        TryLoadLevelSave(levelId, out _, out _, out _);

    public bool TryLoadLevelSave(string levelId, out VigilSaveData? save, out string? cleanJson, out bool backedUpCorrupt)
    {
        var status = LoadLevelSave(levelId, out save, out cleanJson);
        backedUpCorrupt = status == SaveLoadStatus.CorruptBackedUp;
        return status == SaveLoadStatus.Loaded;
    }

    public SaveLoadStatus LoadLevelSave(string levelId, out VigilSaveData? save, out string? cleanJson)
    {
        save = null;
        cleanJson = null;
        if (string.IsNullOrWhiteSpace(levelId)) return SaveLoadStatus.NotFound;

        string path = GetLevelSavePath(levelId);
        var perRoomStatus = TryLoadSingleSaveFile(
            path,
            expectedLevelId: levelId,
            backupOnLevelMismatch: true,
            out save,
            out cleanJson,
            out _);

        if (perRoomStatus != SaveLoadStatus.NotFound)
            return perRoomStatus;

        // Backward compatibility: read legacy single-slot vigil_save.json only if it matches this level
        string legacyPath = GetLegacySavePath();
        return TryLoadSingleSaveFile(
            legacyPath,
            expectedLevelId: levelId,
            backupOnLevelMismatch: false,
            out save,
            out cleanJson,
            out _);
    }

    public bool SaveLevel(string levelId, string saveJson, IEnumerable<string>? additionalCompletedLevels = null)
    {
        if (string.IsNullOrWhiteSpace(levelId)) return false;
        if (!VigilSaveData.TryParseAndClean(saveJson, out var cleaned, out _, out _) || cleaned == null)
            return false;

        // Enforce slot ownership so a payload can never be stamped onto another level
        if (!string.Equals(cleaned.LevelId, levelId, StringComparison.OrdinalIgnoreCase))
            return false;

        var existingEntries = EnumerateValidSaveEntries();
        var profile = BuildMergedProfile(existingEntries, out _, out bool profileWasNewerVersion);

        var mergedCompleted = new HashSet<string>(profile.CompletedLevelIds, StringComparer.OrdinalIgnoreCase);
        if (cleaned.CompletedLevelIds != null)
            foreach (var c in cleaned.CompletedLevelIds) mergedCompleted.Add(c);
        if (additionalCompletedLevels != null)
            foreach (var c in additionalCompletedLevels)
                if (!string.IsNullOrWhiteSpace(c)) mergedCompleted.Add(c.Trim());
        if (cleaned.VictoryAchieved)
            mergedCompleted.Add(levelId);

        long maxExistingStamp = existingEntries.Count > 0
            ? existingEntries.Max(e => e.Save.SavedAtUtcTicks)
            : 0;
        long nowTicks = DateTime.UtcNow.Ticks;
        long stampTicks = Math.Max(nowTicks, Math.Max(lastStampedUtcTicks, maxExistingStamp) + 1);
        lastStampedUtcTicks = stampTicks;

        cleaned.SavedAtUtcTicks = stampTicks;
        cleaned.CompletedLevelIds = mergedCompleted.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
        profile.CompletedLevelIds = new List<string>(cleaned.CompletedLevelIds);
        profile.LastLevelId = levelId;

        WriteFileAtomic(GetLevelSavePath(levelId), cleaned.ToJson());
        if (!profileWasNewerVersion)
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
        var legacyRead = TryReadFileWithRetry(legacyPath, out string rawLegacy);
        if (legacyRead == FileReadResult.Ok)
        {
            if (VigilSaveData.TryParseAndClean(rawLegacy, out var legacy, out var parseStatus, out _) && legacy != null)
            {
                if (string.Equals(legacy.LevelId, levelId, StringComparison.OrdinalIgnoreCase))
                    File.Delete(legacyPath);
            }
            else if (parseStatus == SaveParseStatus.Corrupt)
            {
                BackupCorruptFile(legacyPath);
            }
            // NewerVersion is intentionally left untouched
        }
        // ReadError (locked) is intentionally left untouched

        var existingEntries = EnumerateValidSaveEntries();
        var profile = BuildMergedProfile(existingEntries, out _, out bool profileWasNewerVersion);
        if (!profileWasNewerVersion && File.Exists(GetProfilePath()))
        {
            profile.LastLevelId = FindMostRecentValidSavedLevelId(existingEntries, excludeLevelId: levelId);
            WriteFileAtomic(GetProfilePath(), profile.ToJson());
        }
    }

    public VigilProfileData LoadProfile(out bool backedUpCorrupt)
    {
        var entries = EnumerateValidSaveEntries();
        return BuildMergedProfile(entries, out backedUpCorrupt, out _);
    }

    public bool TryGetContinueSave(out string levelId, out VigilSaveData? save, out VigilProfileData profile)
    {
        var entries = EnumerateValidSaveEntries();
        profile = BuildMergedProfile(entries, out _, out _);
        save = null;
        levelId = "";

        foreach (var entry in OrderEntriesByRecency(entries, profile.LastLevelId))
        {
            if (!levelExistsPredicate(entry.LevelId))
                continue;

            levelId = entry.LevelId;
            save = entry.Save;
            return true;
        }

        return false;
    }

    public IReadOnlyList<(string LevelId, VigilSaveData Save)> EnumerateValidSaves()
    {
        var entries = EnumerateValidSaveEntries();
        return OrderEntriesByRecency(entries, preferredLevelId: null)
            .Select(e => (e.LevelId, e.Save))
            .ToList();
    }

    private sealed record SaveEntry(
        string LevelId,
        VigilSaveData Save,
        long FileWriteUtcTicks,
        bool IsLegacy);

    private VigilProfileData BuildMergedProfile(
        List<SaveEntry> entries,
        out bool backedUpCorrupt,
        out bool profileWasNewerVersion)
    {
        backedUpCorrupt = false;
        profileWasNewerVersion = false;

        var profile = new VigilProfileData();
        string? storedLastLevelId = null;

        string path = GetProfilePath();
        var readResult = TryReadFileWithRetry(path, out string raw);
        if (readResult == FileReadResult.Ok)
        {
            if (VigilProfileData.TryParseAndClean(raw, out var parsed, out var parseStatus, out _) && parsed != null)
            {
                profile = parsed;
                storedLastLevelId = parsed.LastLevelId;
            }
            else if (parseStatus == SaveParseStatus.NewerVersion)
            {
                profileWasNewerVersion = true;
                // Newer-version profile is intentionally left untouched
            }
            else
            {
                BackupCorruptFile(path);
                backedUpCorrupt = true;
            }
        }
        // ReadError (locked) and NotFound leave the profile file untouched

        // Always merge wins from valid room saves so a crash between writing the room save
        // and updating vigil_profile.json never loses progress.
        var completed = new HashSet<string>(profile.CompletedLevelIds, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (entry.Save.VictoryAchieved)
                completed.Add(entry.LevelId);
            if (entry.Save.CompletedLevelIds != null)
            {
                foreach (var c in entry.Save.CompletedLevelIds)
                    if (!string.IsNullOrWhiteSpace(c)) completed.Add(c.Trim());
            }
        }
        profile.CompletedLevelIds = completed.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();

        // Update LastLevelId to the most recently saved existing room so Continue opens the
        // room saved last (even after a crash before vigil_profile.json was rewritten) and
        // never points at a removed room.
        var ordered = OrderEntriesByRecency(entries, storedLastLevelId);
        var latestExisting = ordered.FirstOrDefault(e => levelExistsPredicate(e.LevelId));
        if (latestExisting != null)
        {
            profile.LastLevelId = latestExisting.LevelId;
        }
        else if (!string.IsNullOrWhiteSpace(storedLastLevelId) && levelExistsPredicate(storedLastLevelId))
        {
            // Keep storedLastLevelId if no room saves were readable (e.g. transiently locked)
            profile.LastLevelId = storedLastLevelId;
        }
        else
        {
            profile.LastLevelId = null;
        }

        return profile;
    }

    private List<SaveEntry> EnumerateValidSaveEntries()
    {
        var rawEntries = new List<SaveEntry>();
        if (!Directory.Exists(DirectoryPath)) return rawEntries;

        foreach (var file in Directory.GetFiles(DirectoryPath, "vigil_save_*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                continue;

            var status = TryLoadSingleSaveFile(
                file,
                expectedLevelId: null,
                backupOnLevelMismatch: false,
                out var cleaned,
                out _,
                out long writeTicks,
                validateFileNameMatchesLevelId: true);

            if (status == SaveLoadStatus.Loaded && cleaned != null && !string.IsNullOrWhiteSpace(cleaned.LevelId))
                rawEntries.Add(new SaveEntry(cleaned.LevelId!, cleaned, writeTicks, IsLegacy: false));
        }

        string legacyPath = GetLegacySavePath();
        var legacyStatus = TryLoadSingleSaveFile(
            legacyPath,
            expectedLevelId: null,
            backupOnLevelMismatch: false,
            out var legacyCleaned,
            out _,
            out long legacyWriteTicks);

        if (legacyStatus == SaveLoadStatus.Loaded && legacyCleaned != null && !string.IsNullOrWhiteSpace(legacyCleaned.LevelId))
            rawEntries.Add(new SaveEntry(legacyCleaned.LevelId!, legacyCleaned, legacyWriteTicks, IsLegacy: true));

        // Deduplicate per levelId keeping the most recently saved entry
        var deduped = new List<SaveEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in OrderEntriesByRecency(rawEntries, preferredLevelId: null))
        {
            if (seen.Add(entry.LevelId))
                deduped.Add(entry);
        }

        return deduped;
    }

    private static List<SaveEntry> OrderEntriesByRecency(List<SaveEntry> entries, string? preferredLevelId)
    {
        return entries
            .OrderByDescending(e => e.FileWriteUtcTicks)
            .ThenByDescending(e => e.Save.SavedAtUtcTicks)
            .ThenByDescending(e =>
                !string.IsNullOrWhiteSpace(preferredLevelId)
                && string.Equals(e.LevelId, preferredLevelId, StringComparison.OrdinalIgnoreCase))
            .ThenBy(e => e.IsLegacy ? 1 : 0)
            .ThenBy(e => e.LevelId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private string? FindMostRecentValidSavedLevelId(List<SaveEntry> entries, string? excludeLevelId)
    {
        foreach (var entry in OrderEntriesByRecency(entries, preferredLevelId: null))
        {
            if (excludeLevelId != null && string.Equals(entry.LevelId, excludeLevelId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!levelExistsPredicate(entry.LevelId))
                continue;
            return entry.LevelId;
        }
        return null;
    }

    private SaveLoadStatus TryLoadSingleSaveFile(
        string path,
        string? expectedLevelId,
        bool backupOnLevelMismatch,
        out VigilSaveData? save,
        out string? cleanJson,
        out long fileWriteUtcTicks,
        bool validateFileNameMatchesLevelId = false)
    {
        save = null;
        cleanJson = null;
        fileWriteUtcTicks = 0;

        var readResult = TryReadFileWithRetry(path, out string raw);
        if (readResult == FileReadResult.NotFound)
            return SaveLoadStatus.NotFound;
        if (readResult == FileReadResult.ReadError)
            return SaveLoadStatus.ReadError;

        try { fileWriteUtcTicks = File.GetLastWriteTimeUtc(path).Ticks; }
        catch { fileWriteUtcTicks = 0; }

        if (!VigilSaveData.TryParseAndClean(raw, out var cleaned, out var parseStatus, out _) || cleaned == null)
        {
            if (parseStatus == SaveParseStatus.NewerVersion)
                return SaveLoadStatus.NewerVersion;

            BackupCorruptFile(path);
            return SaveLoadStatus.CorruptBackedUp;
        }

        if (validateFileNameMatchesLevelId)
        {
            string expectedFileName = $"vigil_save_{SanitizeLevelId(cleaned.LevelId!)}.json";
            if (!string.Equals(Path.GetFileName(path), expectedFileName, StringComparison.OrdinalIgnoreCase))
            {
                BackupCorruptFile(path);
                return SaveLoadStatus.CorruptBackedUp;
            }
        }

        if (expectedLevelId != null && !string.Equals(cleaned.LevelId, expectedLevelId, StringComparison.OrdinalIgnoreCase))
        {
            if (backupOnLevelMismatch)
            {
                BackupCorruptFile(path);
                return SaveLoadStatus.CorruptBackedUp;
            }
            return SaveLoadStatus.NotFound;
        }

        save = cleaned;
        cleanJson = cleaned.ToJson();
        return SaveLoadStatus.Loaded;
    }

    private enum FileReadResult
    {
        Ok,
        NotFound,
        ReadError
    }

    private FileReadResult TryReadFileWithRetry(string path, out string content)
    {
        content = "";
        for (int attempt = 0; attempt < readRetryAttempts; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var reader = new StreamReader(fs, Encoding.UTF8);
                content = reader.ReadToEnd();
                return FileReadResult.Ok;
            }
            catch (FileNotFoundException)
            {
                return FileReadResult.NotFound;
            }
            catch (DirectoryNotFoundException)
            {
                return FileReadResult.NotFound;
            }
            catch (IOException)
            {
                if (attempt + 1 < readRetryAttempts)
                {
                    onReadRetry?.Invoke(attempt + 1);
                    if (readRetryDelayMs > 0)
                        Thread.Sleep(readRetryDelayMs);
                }
            }
            catch (UnauthorizedAccessException)
            {
                if (attempt + 1 < readRetryAttempts)
                {
                    onReadRetry?.Invoke(attempt + 1);
                    if (readRetryDelayMs > 0)
                        Thread.Sleep(readRetryDelayMs);
                }
            }
        }
        return FileReadResult.ReadError;
    }

    private void WriteFileAtomic(string targetPath, string content)
    {
        string? dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string tmpPath = targetPath + ".tmp";
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        try
        {
            File.WriteAllText(tmpPath, content, utf8NoBom);
            for (int attempt = 0; attempt < readRetryAttempts; attempt++)
            {
                try
                {
                    File.Move(tmpPath, targetPath, overwrite: true);
                    return;
                }
                catch (IOException) when (attempt + 1 < readRetryAttempts)
                {
                    if (readRetryDelayMs > 0)
                        Thread.Sleep(readRetryDelayMs);
                }
            }
        }
        catch
        {
            try { if (File.Exists(tmpPath)) File.Delete(tmpPath); }
            catch { /* ignore cleanup failure */ }
            throw;
        }
    }

    private static string? BackupCorruptFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                string candidate = attempt == 0 ? $"{path}.bak" : $"{path}.bak.{attempt}";
                if (File.Exists(candidate)) continue;
                try
                {
                    File.Move(path, candidate, overwrite: false);
                    return candidate;
                }
                catch (IOException) when (File.Exists(candidate))
                {
                    // Another writer claimed this backup name; try next index
                }
            }

            string fallback = $"{path}.bak.{Guid.NewGuid():N}";
            File.Move(path, fallback, overwrite: false);
            return fallback;
        }
        catch
        {
            // Keep game running even if filesystem blocks rename
            return null;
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
