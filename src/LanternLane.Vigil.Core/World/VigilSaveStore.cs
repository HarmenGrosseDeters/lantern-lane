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

public enum SaveMutationStatus
{
    Succeeded,
    InvalidPayload,
    BlockedByLockedFile,
    BlockedByNewerVersion
}

/// <summary>
/// Manages one save file per level (<c>vigil_save_&lt;levelId&gt;.json</c>) plus a small cross-room
/// profile (<c>vigil_profile.json</c>) using atomic write-to-temp-and-rename, retry on transient
/// read/write/lock errors, non-overwriting <c>.bak</c> preservation of corrupt canonical files,
/// and hands-off handling of locked, newer-version, and user-copied files.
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

    internal Action<string, string> AtomicMoveFile { get; set; } =
        (src, dst) => File.Move(src, dst, overwrite: true);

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

    /// <summary>
    /// Inspects the save state for <paramref name="levelId"/> without backing up or mutating files.
    /// Useful for UI decisions so locked or newer-version saves are reported rather than silently
    /// treated as absent.
    /// </summary>
    public SaveLoadStatus InspectLevelSave(string levelId)
    {
        if (string.IsNullOrWhiteSpace(levelId)) return SaveLoadStatus.NotFound;

        string path = GetLevelSavePath(levelId);
        var perRoomStatus = TryLoadSingleSaveFile(
            path,
            expectedLevelId: levelId,
            backupOnCorrupt: false,
            backupOnLevelMismatch: false,
            out _,
            out _,
            out _);

        if (perRoomStatus != SaveLoadStatus.NotFound)
            return perRoomStatus;

        string legacyPath = GetLegacySavePath();
        return TryLoadSingleSaveFile(
            legacyPath,
            expectedLevelId: levelId,
            backupOnCorrupt: false,
            backupOnLevelMismatch: false,
            out _,
            out _,
            out _);
    }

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
            backupOnCorrupt: true,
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
            backupOnCorrupt: true,
            backupOnLevelMismatch: false,
            out save,
            out cleanJson,
            out _);
    }

    public bool SaveLevel(string levelId, string saveJson, IEnumerable<string>? additionalCompletedLevels = null) =>
        SaveLevel(levelId, saveJson, out _, additionalCompletedLevels);

    public bool SaveLevel(
        string levelId,
        string saveJson,
        out SaveMutationStatus status,
        IEnumerable<string>? additionalCompletedLevels = null)
    {
        status = SaveMutationStatus.InvalidPayload;
        if (string.IsNullOrWhiteSpace(levelId)) return false;
        if (!VigilSaveData.TryParseAndClean(saveJson, out var cleaned, out _, out _) || cleaned == null)
            return false;

        // Enforce slot ownership so a payload can never be stamped onto another level
        if (!string.Equals(cleaned.LevelId, levelId, StringComparison.OrdinalIgnoreCase))
            return false;

        // Never overwrite a room save file that is locked or from a newer version
        string levelPath = GetLevelSavePath(levelId);
        var existingRoomStatus = TryLoadSingleSaveFile(
            levelPath,
            expectedLevelId: levelId,
            backupOnCorrupt: false,
            backupOnLevelMismatch: false,
            out _,
            out _,
            out _);

        if (existingRoomStatus == SaveLoadStatus.ReadError)
        {
            status = SaveMutationStatus.BlockedByLockedFile;
            return false;
        }
        if (existingRoomStatus == SaveLoadStatus.NewerVersion)
        {
            status = SaveMutationStatus.BlockedByNewerVersion;
            return false;
        }
        if (existingRoomStatus == SaveLoadStatus.CorruptBackedUp)
            BackupCorruptFile(levelPath);

        var existingEntries = EnumerateValidSaveEntries();
        var profile = BuildMergedProfile(existingEntries, out _, out bool preserveExistingProfileFile);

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

        try
        {
            WriteFileAtomic(levelPath, cleaned.ToJson());
        }
        catch (IOException)
        {
            status = SaveMutationStatus.BlockedByLockedFile;
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            status = SaveMutationStatus.BlockedByLockedFile;
            return false;
        }

        // Never overwrite vigil_profile.json if it exists but could not be read or is from a newer version
        if (!preserveExistingProfileFile)
        {
            try
            {
                WriteFileAtomic(GetProfilePath(), profile.ToJson());
            }
            catch (IOException)
            {
                // Keep room save intact; profile wins will still merge on next LoadProfile
            }
            catch (UnauthorizedAccessException)
            {
                // Keep room save intact; profile wins will still merge on next LoadProfile
            }
        }

        status = SaveMutationStatus.Succeeded;
        return true;
    }

    public SaveMutationStatus DeleteLevelSave(string levelId)
    {
        if (string.IsNullOrWhiteSpace(levelId)) return SaveMutationStatus.InvalidPayload;

        string path = GetLevelSavePath(levelId);
        var existingRoomStatus = TryLoadSingleSaveFile(
            path,
            expectedLevelId: levelId,
            backupOnCorrupt: false,
            backupOnLevelMismatch: false,
            out _,
            out _,
            out _);

        if (existingRoomStatus == SaveLoadStatus.ReadError)
            return SaveMutationStatus.BlockedByLockedFile;
        if (existingRoomStatus == SaveLoadStatus.NewerVersion)
            return SaveMutationStatus.BlockedByNewerVersion;

        bool deletedRoomFile = false;
        if (existingRoomStatus != SaveLoadStatus.NotFound && File.Exists(path))
        {
            if (!TryDeleteFileWithRetry(path))
                return SaveMutationStatus.BlockedByLockedFile;
            deletedRoomFile = true;
        }

        // Also remove legacy vigil_save.json only if it belonged to this level
        string legacyPath = GetLegacySavePath();
        var legacyRead = TryReadFileWithRetry(legacyPath, out string rawLegacy);
        if (legacyRead == FileReadResult.ReadError)
        {
            // Never delete or rename a locked legacy file
            if (!deletedRoomFile)
                return SaveMutationStatus.BlockedByLockedFile;
        }
        else if (legacyRead == FileReadResult.Ok)
        {
            if (VigilSaveData.TryParseAndClean(rawLegacy, out var legacy, out var parseStatus, out _) && legacy != null)
            {
                if (string.Equals(legacy.LevelId, levelId, StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryDeleteFileWithRetry(legacyPath))
                        return SaveMutationStatus.BlockedByLockedFile;
                }
            }
            else if (parseStatus == SaveParseStatus.NewerVersion)
            {
                // Newer-version legacy file is intentionally left untouched
                if (!deletedRoomFile)
                    return SaveMutationStatus.BlockedByNewerVersion;
            }
            else if (parseStatus == SaveParseStatus.Corrupt)
            {
                BackupCorruptFile(legacyPath);
            }
        }

        var existingEntries = EnumerateValidSaveEntries();
        var profile = BuildMergedProfile(existingEntries, out _, out bool preserveExistingProfileFile);
        if (!preserveExistingProfileFile && File.Exists(GetProfilePath()))
        {
            profile.LastLevelId = FindMostRecentValidSavedLevelId(existingEntries, excludeLevelId: levelId);
            try
            {
                WriteFileAtomic(GetProfilePath(), profile.ToJson());
            }
            catch (IOException)
            {
                // Leave existing profile untouched if transiently locked
            }
            catch (UnauthorizedAccessException)
            {
                // Leave existing profile untouched if transiently locked
            }
        }

        return SaveMutationStatus.Succeeded;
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
        out bool preserveExistingProfileFile)
    {
        backedUpCorrupt = false;
        preserveExistingProfileFile = false;

        var profile = new VigilProfileData();
        string? storedLastLevelId = null;

        string path = GetProfilePath();
        var readResult = TryReadFileWithRetry(path, out string raw);
        if (readResult == FileReadResult.ReadError)
        {
            // Profile exists on disk but could not be read: never overwrite it, or profile-only wins would be lost
            preserveExistingProfileFile = true;
        }
        else if (readResult == FileReadResult.Ok)
        {
            if (VigilProfileData.TryParseAndClean(raw, out var parsed, out var parseStatus, out _) && parsed != null)
            {
                profile = parsed;
                storedLastLevelId = parsed.LastLevelId;
            }
            else if (parseStatus == SaveParseStatus.NewerVersion)
            {
                preserveExistingProfileFile = true;
                // Newer-version profile is intentionally left untouched
            }
            else
            {
                BackupCorruptFile(path);
                backedUpCorrupt = true;
            }
        }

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
            string fileName = Path.GetFileName(file);
            // Skip player copies or non-canonical names (e.g. "vigil_save_chapel - Kopie.json") without touching them
            if (!TryExtractCanonicalLevelStem(fileName, out string stem))
                continue;

            var status = TryLoadSingleSaveFile(
                file,
                expectedLevelId: null,
                backupOnCorrupt: levelExistsPredicate(stem),
                backupOnLevelMismatch: false,
                out var cleaned,
                out _,
                out long writeTicks,
                skipIfFileNameMismatch: true);

            if (status == SaveLoadStatus.Loaded && cleaned != null && !string.IsNullOrWhiteSpace(cleaned.LevelId))
                rawEntries.Add(new SaveEntry(cleaned.LevelId!, cleaned, writeTicks, IsLegacy: false));
        }

        string legacyPath = GetLegacySavePath();
        var legacyStatus = TryLoadSingleSaveFile(
            legacyPath,
            expectedLevelId: null,
            backupOnCorrupt: true,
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

    /// <summary>
    /// Orders saves by monotonic <see cref="VigilSaveData.SavedAtUtcTicks"/> first, falling back to
    /// filesystem last-write time only for unstamped saves (<c>SavedAtUtcTicks == 0</c>).
    /// This ensures copying a save directory or rolling the system clock back never flips Continue order.
    /// </summary>
    private static List<SaveEntry> OrderEntriesByRecency(List<SaveEntry> entries, string? preferredLevelId)
    {
        return entries
            .OrderByDescending(e => e.Save.SavedAtUtcTicks)
            .ThenByDescending(e => e.Save.SavedAtUtcTicks > 0 ? 0L : e.FileWriteUtcTicks)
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
        bool backupOnCorrupt,
        bool backupOnLevelMismatch,
        out VigilSaveData? save,
        out string? cleanJson,
        out long fileWriteUtcTicks,
        bool skipIfFileNameMismatch = false)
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

            if (backupOnCorrupt)
                BackupCorruptFile(path);
            return SaveLoadStatus.CorruptBackedUp;
        }

        if (skipIfFileNameMismatch)
        {
            string expectedFileName = $"vigil_save_{SanitizeLevelId(cleaned.LevelId!)}.json";
            if (!string.Equals(Path.GetFileName(path), expectedFileName, StringComparison.OrdinalIgnoreCase))
            {
                // Skip copies with non-matching names (e.g. vigil_save_chapel_copy.json) without touching them
                return SaveLoadStatus.NotFound;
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

    private bool TryDeleteFileWithRetry(string path)
    {
        for (int attempt = 0; attempt < readRetryAttempts; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return true;
                File.Delete(path);
                return true;
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (IOException) when (attempt + 1 < readRetryAttempts)
            {
                if (readRetryDelayMs > 0)
                    Thread.Sleep(readRetryDelayMs);
            }
            catch (UnauthorizedAccessException) when (attempt + 1 < readRetryAttempts)
            {
                if (readRetryDelayMs > 0)
                    Thread.Sleep(readRetryDelayMs);
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
        return !File.Exists(path);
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
            for (int attempt = 0; attempt < readRetryAttempts; attempt++)
            {
                try
                {
                    File.WriteAllText(tmpPath, content, utf8NoBom);
                    break;
                }
                catch (IOException) when (attempt + 1 < readRetryAttempts)
                {
                    if (readRetryDelayMs > 0)
                        Thread.Sleep(readRetryDelayMs);
                }
                catch (UnauthorizedAccessException) when (attempt + 1 < readRetryAttempts)
                {
                    if (readRetryDelayMs > 0)
                        Thread.Sleep(readRetryDelayMs);
                }
            }

            for (int attempt = 0; attempt < readRetryAttempts; attempt++)
            {
                try
                {
                    AtomicMoveFile(tmpPath, targetPath);
                    return;
                }
                catch (IOException) when (attempt + 1 < readRetryAttempts)
                {
                    if (readRetryDelayMs > 0)
                        Thread.Sleep(readRetryDelayMs);
                }
                catch (UnauthorizedAccessException) when (attempt + 1 < readRetryAttempts)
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

    public static bool IsCanonicalLevelSaveFileName(string fileName) =>
        TryExtractCanonicalLevelStem(fileName, out _);

    private static bool TryExtractCanonicalLevelStem(string fileName, out string stem)
    {
        stem = "";
        const string prefix = "vigil_save_";
        const string suffix = ".json";
        if (string.IsNullOrEmpty(fileName)
            || fileName.Length <= prefix.Length + suffix.Length
            || !fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || !fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            return false;

        ReadOnlySpan<char> span = fileName.AsSpan(prefix.Length, fileName.Length - prefix.Length - suffix.Length);
        for (int i = 0; i < span.Length; i++)
        {
            char c = span[i];
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-'))
                return false;
        }
        stem = span.ToString();
        return true;
    }

    public static string SanitizeLevelId(string levelId)
    {
        var sb = new StringBuilder(levelId.Length);
        foreach (char c in levelId.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-')
                sb.Append(c);
            else
                sb.Append('_');
        }
        return sb.Length > 0 ? sb.ToString() : "unknown";
    }
}
