namespace LanternLane.Core.Simulation;

public enum ClueType
{
    UvRunes,
    FreezingBreath,
    EmfSpike,
    FlourTrail,
    AcousticEcho
}

public enum TrapKind
{
    BellNet,
    PrismLight,
    ChimeJar
}

public enum LampMode
{
    Flashlight,
    UvLamp
}

public sealed record GhostArchetype(
    string Id,
    string Name,
    string Personality,
    IReadOnlyList<ClueType> Clues,
    TrapKind MatchingTrap,
    bool LightShy,
    bool LovesNoise,
    bool FreezesDoors,
    double BaseSpeed,
    double BatteryDrainFactor)
{
    public bool HasClue(ClueType clue) => Clues.Contains(clue);
}

/// <summary>
/// Catalog of 6 original kid-friendly spooky ghosts (ages 10-12).
/// Every ghost has a unique 3-clue subset of the 5 clue types so the Notebook always narrows uniquely to 1 ghost.
/// </summary>
public static class GhostCatalog
{
    public static readonly IReadOnlyList<ClueType> AllClues = new[]
    {
        ClueType.UvRunes,
        ClueType.FreezingBreath,
        ClueType.EmfSpike,
        ClueType.FlourTrail,
        ClueType.AcousticEcho
    };

    public static readonly IReadOnlyList<TrapKind> AllTraps = new[]
    {
        TrapKind.BellNet,
        TrapKind.PrismLight,
        TrapKind.ChimeJar
    };

    public static readonly IReadOnlyList<GhostArchetype> All = new[]
    {
        new GhostArchetype(
            "dustwick", "Dustwick", "Paper-lantern drifter",
            new[] { ClueType.FlourTrail, ClueType.UvRunes, ClueType.EmfSpike },
            TrapKind.BellNet,
            LightShy: false, LovesNoise: false, FreezesDoors: false,
            BaseSpeed: 1.95, BatteryDrainFactor: 1.0),

        new GhostArchetype(
            "hushmire", "Hushmire", "Light-shy shadow spirit",
            new[] { ClueType.UvRunes, ClueType.FreezingBreath, ClueType.FlourTrail },
            TrapKind.PrismLight,
            LightShy: true, LovesNoise: false, FreezesDoors: false,
            BaseSpeed: 2.05, BatteryDrainFactor: 1.0),

        new GhostArchetype(
            "clatterkin", "Clatterkin", "Noisy mischief spirit",
            new[] { ClueType.EmfSpike, ClueType.AcousticEcho, ClueType.FlourTrail },
            TrapKind.BellNet,
            LightShy: false, LovesNoise: true, FreezesDoors: false,
            BaseSpeed: 2.15, BatteryDrainFactor: 1.0),

        new GhostArchetype(
            "frostbell", "Frostbell", "Chilly attic chime ghost",
            new[] { ClueType.FreezingBreath, ClueType.EmfSpike, ClueType.AcousticEcho },
            TrapKind.ChimeJar,
            LightShy: false, LovesNoise: false, FreezesDoors: true,
            BaseSpeed: 1.85, BatteryDrainFactor: 1.0),

        new GhostArchetype(
            "inkwell", "Inkwell", "Bookish library shade",
            new[] { ClueType.UvRunes, ClueType.AcousticEcho, ClueType.FreezingBreath },
            TrapKind.PrismLight,
            LightShy: true, LovesNoise: true, FreezesDoors: false,
            BaseSpeed: 1.90, BatteryDrainFactor: 1.0),

        new GhostArchetype(
            "emberwisp", "Emberwisp", "Restless lantern spark",
            new[] { ClueType.EmfSpike, ClueType.UvRunes, ClueType.AcousticEcho },
            TrapKind.ChimeJar,
            LightShy: false, LovesNoise: false, FreezesDoors: false,
            BaseSpeed: 2.25, BatteryDrainFactor: 1.35)
    };

    public static GhostArchetype ById(string id) =>
        All.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    public static string TrapDisplayName(TrapKind kind) => GameText.TrapName(kind, GameLanguage.En);
    public static string TrapDisplayName(TrapKind kind, GameLanguage lang) => GameText.TrapName(kind, lang);

    public static string ClueDisplayName(ClueType clue) => GameText.ClueName(clue, GameLanguage.En);
    public static string ClueDisplayName(ClueType clue, GameLanguage lang) => GameText.ClueName(clue, lang);

    public static string GhostDisplayName(GhostArchetype ghost, GameLanguage lang) => GameText.GhostName(ghost, lang);
    public static string GhostPersonality(GhostArchetype ghost, GameLanguage lang) => GameText.GhostPersonality(ghost, lang);

    /// <summary>
    /// Filters the 6 ghost types to those containing EVERY checked clue.
    /// </summary>
    public static List<GhostArchetype> FilterByClues(IReadOnlySet<ClueType> checkedClues)
    {
        return All.Where(g => checkedClues.All(g.HasClue)).ToList();
    }

    /// <summary>
    /// Filters the 6 ghost types to those containing EVERY checked clue and NONE of the ruled-out clues.
    /// </summary>
    public static List<GhostArchetype> FilterByClues(IReadOnlySet<ClueType> checkedClues, IReadOnlySet<ClueType> ruledOutClues)
    {
        return All.Where(g => checkedClues.All(g.HasClue) && ruledOutClues.All(c => !g.HasClue(c))).ToList();
    }
}
