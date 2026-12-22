using System.Text.Json;
using LanternLane.Vigil.Core.Combat;

namespace LanternLane.Vigil.Core.World;

/// <summary>
/// Compact JSON-serializable progression state saved automatically at Shrines, Shortcuts,
/// and upon Victory / Level Completion.
/// </summary>
public sealed class VigilSaveData
{
    public int Version { get; set; } = 2;
    public string LevelId { get; set; } = "chapel";
    public DifficultyPreset Difficulty { get; set; } = DifficultyPreset.Standard;
    public List<TrapKind> UnlockedTraps { get; set; } = new();
    public TrapKind SelectedTrap { get; set; } = TrapKind.SaltSeal;
    public List<RelicKind> CollectedRelics { get; set; } = new();
    public List<RelicKind> EquippedRelics { get; set; } = new();
    public List<int> DestroyedObstacleIds { get; set; } = new();
    public List<int> PulledLeverIds { get; set; } = new();
    public List<int> CollectedPickupIds { get; set; } = new();
    public bool BossDefeated { get; set; }
    public bool VictoryAchieved { get; set; }
    public List<string> CompletedLevelIds { get; set; } = new();
    public double SimTimeSec { get; set; }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static VigilSaveData? FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        return JsonSerializer.Deserialize<VigilSaveData>(json, JsonOpts);
    }
}
