using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LanternLane.Vigil.Core.Combat;

public enum EnemyDeformerKind
{
    SoftBlob,
    MvcCage
}

public enum AttackConditionMatchMode
{
    All,
    Any
}

public sealed class EnemySensesDefinition
{
    public double AggroRange { get; set; } = 12.0;
}

public sealed class EnemyArmourDefinition
{
    public bool HasShell { get; set; }
    public string? ShellShape { get; set; }
}

public sealed class EnemyVisualDefinition
{
    public string BodyShape { get; set; } = "ghost_stalker";
    public EnemyDeformerKind Deformer { get; set; } = EnemyDeformerKind.MvcCage;
}

public sealed class EnemyAttackDefinition
{
    public string Name { get; set; } = "";
    public int Phase { get; set; } = 1;
    public double WindupSec { get; set; } = 0.45;
    public double ParryFlashLeadSec { get; set; } = 0.18;
    public double HitSec { get; set; } = 0.16;
    public double RecoverySec { get; set; } = 0.45;
    public int Damage { get; set; } = 16;
    public double PostureDamage { get; set; } = 20.0;
    public double Range { get; set; } = 2.4;
    public double ArcDeg { get; set; } = 110.0;
    public double LungeSpeed { get; set; } = 2.5;
    public bool IsThrust { get; set; }
    public bool FiresProjectile { get; set; }
    public bool BreaksBrittle { get; set; }

    // Optional deterministic selection criteria (distance & sequence cadence)
    public double? MinDistance { get; set; }
    public double? MaxDistance { get; set; }
    public int? SequenceModulo { get; set; }
    public int? SequenceRemainder { get; set; }
    public AttackConditionMatchMode MatchMode { get; set; } = AttackConditionMatchMode.All;

    public bool HasCondition =>
        MinDistance.HasValue || MaxDistance.HasValue || SequenceModulo.HasValue;

    public bool Matches(double distToPlayer, int attackSeqIndex)
    {
        if (!HasCondition) return true;

        bool anyMatched = false;
        bool allMatched = true;

        if (MinDistance.HasValue)
        {
            bool ok = distToPlayer > MinDistance.Value;
            anyMatched |= ok;
            allMatched &= ok;
        }
        if (MaxDistance.HasValue)
        {
            bool ok = distToPlayer < MaxDistance.Value;
            anyMatched |= ok;
            allMatched &= ok;
        }
        if (SequenceModulo.HasValue && SequenceModulo.Value > 0)
        {
            int rem = SequenceRemainder ?? 0;
            bool ok = (attackSeqIndex % SequenceModulo.Value) == rem;
            anyMatched |= ok;
            allMatched &= ok;
        }

        return MatchMode == AttackConditionMatchMode.Any ? anyMatched : allMatched;
    }

    public GhostAttackPattern ToPattern() => new(
        Name,
        WindupSec,
        ParryFlashLeadSec,
        HitSec,
        RecoverySec,
        Damage,
        PostureDamage,
        Range,
        ArcDeg,
        LungeSpeed,
        IsThrust,
        FiresProjectile,
        BreaksBrittle);
}

public sealed class EnemyDefinition
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public GhostArchetype Archetype { get; set; } = GhostArchetype.LanternStalker;
    public bool IsBoss { get; set; }
    public int Health { get; set; } = 70;
    public double Posture { get; set; } = 55.0;
    public double Speed { get; set; } = 4.0;
    public double Radius { get; set; } = 0.6;
    public EnemySensesDefinition Senses { get; set; } = new();
    public EnemyArmourDefinition Armour { get; set; } = new();
    public EnemyVisualDefinition Visual { get; set; } = new();
    public List<EnemyAttackDefinition> Attacks { get; set; } = new();

    public GhostAttackPattern PickAttack(double distToPlayer, int attackSeqIndex, bool phase2)
    {
        int targetPhase = phase2 ? 2 : 1;
        var phaseAttacks = Attacks.Where(a => a.Phase == targetPhase).ToList();
        if (phaseAttacks.Count == 0)
            phaseAttacks = Attacks;

        if (phaseAttacks.Count == 0)
            throw new InvalidOperationException($"Enemy definition '{Id}' has no attacks defined.");

        // First check conditional attacks in authored order
        for (int i = 0; i < phaseAttacks.Count; i++)
        {
            var atk = phaseAttacks[i];
            if (atk.HasCondition && atk.Matches(distToPlayer, attackSeqIndex))
                return atk.ToPattern();
        }

        // Fallback to unconditional attacks (cycles if multiple unconditional attacks exist)
        var fallbacks = phaseAttacks.Where(a => !a.HasCondition).ToList();
        if (fallbacks.Count > 0)
        {
            int idx = Math.Abs(attackSeqIndex - 1) % fallbacks.Count;
            return fallbacks[idx].ToPattern();
        }

        return phaseAttacks[Math.Abs(attackSeqIndex - 1) % phaseAttacks.Count].ToPattern();
    }
}

public sealed class EnemyCatalogDocument
{
    public int Version { get; set; } = 1;
    public List<EnemyDefinition> Enemies { get; set; } = new();
}

/// <summary>
/// Data-driven catalog of ghost adversaries loaded from JSON (<c>Data/enemies.json</c>).
/// New enemies can be authored purely in JSON with custom health, speed, senses, armour,
/// and attack timing lists without modifying C# simulation or renderer code.
/// </summary>
public sealed class EnemyCatalog
{
    private static readonly Lazy<EnemyCatalog> Shared = new(LoadEmbedded);
    public static EnemyCatalog Default => Shared.Value;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true) }
    };

    private readonly Dictionary<string, EnemyDefinition> byId = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<EnemyDefinition> All => byId.Values;

    private EnemyCatalog(IEnumerable<EnemyDefinition> definitions)
    {
        foreach (var def in definitions)
        {
            if (string.IsNullOrWhiteSpace(def.Id))
                throw new InvalidOperationException("Enemy definition is missing a non-empty 'id'.");
            if (def.Health <= 0)
                throw new InvalidOperationException($"Enemy '{def.Id}' must have positive health.");
            if (def.Speed <= 0)
                throw new InvalidOperationException($"Enemy '{def.Id}' must have positive speed.");
            if (def.Radius <= 0)
                throw new InvalidOperationException($"Enemy '{def.Id}' must have positive radius.");
            if (def.Attacks.Count == 0)
                throw new InvalidOperationException($"Enemy '{def.Id}' must define at least one attack.");
            byId[def.Id] = def;
        }
    }

    public bool TryGet(string enemyId, out EnemyDefinition definition) =>
        byId.TryGetValue(enemyId, out definition!);

    public EnemyDefinition GetById(string enemyId)
    {
        if (byId.TryGetValue(enemyId, out var def)) return def;
        throw new KeyNotFoundException($"Unknown enemy id '{enemyId}' in EnemyCatalog.");
    }

    public EnemyDefinition GetDefaultForArchetype(GhostArchetype archetype)
    {
        string defaultId = archetype switch
        {
            GhostArchetype.LanternStalker => "lantern_stalker",
            GhostArchetype.ChainWarden => "chain_warden",
            GhostArchetype.MirrorWraith => "mirror_wraith",
            GhostArchetype.SextonBoss => "sexton_boss",
            _ => throw new ArgumentOutOfRangeException(nameof(archetype), archetype, null)
        };
        if (byId.TryGetValue(defaultId, out var byCanonical)) return byCanonical;
        var first = byId.Values.FirstOrDefault(e => e.Archetype == archetype);
        if (first != null) return first;
        throw new KeyNotFoundException($"No enemy definition registered for archetype '{archetype}'.");
    }

    public static EnemyCatalog FromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<EnemyCatalogDocument>(json, JsonOpts)
            ?? throw new InvalidOperationException("Failed to deserialize EnemyCatalog JSON.");
        return new EnemyCatalog(doc.Enemies);
    }

    public static EnemyCatalog FromFile(string path) => FromJson(File.ReadAllText(path));

    private static EnemyCatalog LoadEmbedded()
    {
        var asm = Assembly.GetExecutingAssembly();
        const string resName = "LanternLane.Vigil.Core.Data.enemies.json";
        using var stream = asm.GetManifestResourceStream(resName)
            ?? throw new InvalidOperationException($"Missing embedded resource {resName}");
        using var reader = new StreamReader(stream);
        return FromJson(reader.ReadToEnd());
    }
}
