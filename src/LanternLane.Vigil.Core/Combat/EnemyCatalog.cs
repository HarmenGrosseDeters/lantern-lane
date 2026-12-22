using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using LanternLane.Vigil.Core.Geometry;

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
    [JsonRequired]
    public double AggroRange { get; set; } = 12.0;
}

public sealed class EnemyArmourDefinition
{
    [JsonRequired]
    public bool HasShell { get; set; }
    public string? ShellShape { get; set; }
}

public sealed class EnemyVisualDefinition
{
    [JsonRequired]
    public string BodyShape { get; set; } = "ghost_stalker";
    [JsonRequired]
    public EnemyDeformerKind Deformer { get; set; } = EnemyDeformerKind.MvcCage;
}

public sealed class EnemyAttackDefinition
{
    [JsonRequired]
    public string Name { get; set; } = "";
    public int Phase { get; set; } = 1;
    [JsonRequired]
    public double WindupSec { get; set; } = 0.45;
    [JsonRequired]
    public double ParryFlashLeadSec { get; set; } = 0.18;
    [JsonRequired]
    public double HitSec { get; set; } = 0.16;
    [JsonRequired]
    public double RecoverySec { get; set; } = 0.45;
    [JsonRequired]
    public int Damage { get; set; } = 16;
    [JsonRequired]
    public double PostureDamage { get; set; } = 20.0;
    [JsonRequired]
    public double Range { get; set; } = 2.4;
    [JsonRequired]
    public double ArcDeg { get; set; } = 110.0;
    [JsonRequired]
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
    [JsonRequired]
    public string Id { get; set; } = "";
    [JsonRequired]
    public string DisplayName { get; set; } = "";
    [JsonRequired]
    public GhostArchetype Archetype { get; set; } = GhostArchetype.LanternStalker;
    public bool IsBoss { get; set; }
    [JsonRequired]
    public int Health { get; set; } = 70;
    [JsonRequired]
    public double Posture { get; set; } = 55.0;
    [JsonRequired]
    public double Speed { get; set; } = 4.0;
    [JsonRequired]
    public double Radius { get; set; } = 0.6;
    [JsonRequired]
    public EnemySensesDefinition Senses { get; set; } = new();
    [JsonRequired]
    public EnemyArmourDefinition Armour { get; set; } = new();
    [JsonRequired]
    public EnemyVisualDefinition Visual { get; set; } = new();
    [JsonRequired]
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
    [JsonRequired]
    public int Version { get; set; } = 1;
    [JsonRequired]
    public List<EnemyDefinition> Enemies { get; set; } = new();
}

/// <summary>
/// Strict data-driven catalog of ghost adversaries loaded from JSON (<c>Data/enemies.json</c>).
/// Rejects unknown/misspelt fields, unsupported versions, missing required fields, duplicate IDs,
/// and out-of-range values with error messages naming both the file and the offending field.
/// </summary>
public sealed class EnemyCatalog
{
    public const int SupportedVersion = 1;

    private static readonly Lazy<EnemyCatalog> Shared = new(LoadEmbedded);
    public static EnemyCatalog Default => Shared.Value;

    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private readonly Dictionary<string, EnemyDefinition> byId = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<EnemyDefinition> All => byId.Values;

    private EnemyCatalog(IReadOnlyList<EnemyDefinition?> definitions, string sourceName)
    {
        var shapes = PolygonShapeCatalog.Default;
        for (int i = 0; i < definitions.Count; i++)
        {
            var def = definitions[i];
            if (def == null)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}]': entry cannot be null.");
            if (string.IsNullOrWhiteSpace(def.Id))
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].id': must be non-empty.");
            if (byId.ContainsKey(def.Id))
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].id': duplicate enemy id '{def.Id}'.");
            if (string.IsNullOrWhiteSpace(def.DisplayName))
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].displayName': must be non-empty (enemy '{def.Id}').");
            if (def.Health <= 0)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].health': must be > 0 (got {def.Health} for '{def.Id}').");
            if (!double.IsFinite(def.Posture) || def.Posture <= 0.0)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].posture': must be finite and > 0 (got {def.Posture} for '{def.Id}').");
            if (!double.IsFinite(def.Speed) || def.Speed <= 0.0)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].speed': must be finite and > 0 (got {def.Speed} for '{def.Id}').");
            if (!double.IsFinite(def.Radius) || def.Radius <= 0.0)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].radius': must be finite and > 0 (got {def.Radius} for '{def.Id}').");
            if (def.Senses == null)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].senses': cannot be null (enemy '{def.Id}').");
            if (!double.IsFinite(def.Senses.AggroRange) || def.Senses.AggroRange <= 0.0)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].senses.aggroRange': must be finite and > 0 (got {def.Senses.AggroRange} for '{def.Id}').");
            if (def.Armour == null)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].armour': cannot be null (enemy '{def.Id}').");
            if (def.Armour.HasShell)
            {
                if (string.IsNullOrWhiteSpace(def.Armour.ShellShape) || !shapes.Names.Contains(def.Armour.ShellShape))
                    throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].armour.shellShape': unknown or empty shell shape '{def.Armour.ShellShape}' (enemy '{def.Id}').");
            }
            if (def.Visual == null)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].visual': cannot be null (enemy '{def.Id}').");
            if (string.IsNullOrWhiteSpace(def.Visual.BodyShape) || !shapes.Names.Contains(def.Visual.BodyShape))
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].visual.bodyShape': unknown or empty body shape '{def.Visual.BodyShape}' (enemy '{def.Id}').");
            if (def.Attacks == null || def.Attacks.Count == 0)
                throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies[{i}].attacks': must define at least one attack (enemy '{def.Id}').");

            for (int a = 0; a < def.Attacks.Count; a++)
            {
                var atk = def.Attacks[a];
                string prefix = $"Enemy data error in '{sourceName}' at field 'enemies[{i}].attacks[{a}]'";
                if (atk == null)
                    throw new InvalidDataException($"{prefix}: attack entry cannot be null (enemy '{def.Id}').");
                if (string.IsNullOrWhiteSpace(atk.Name))
                    throw new InvalidDataException($"{prefix}.name: must be non-empty (enemy '{def.Id}').");
                if (atk.Phase != 1 && atk.Phase != 2)
                    throw new InvalidDataException($"{prefix}.phase: must be 1 or 2 (got {atk.Phase} for '{def.Id}').");
                if (!double.IsFinite(atk.WindupSec) || atk.WindupSec <= 0.0)
                    throw new InvalidDataException($"{prefix}.windupSec: must be finite and > 0 (got {atk.WindupSec} for '{def.Id}').");
                if (!double.IsFinite(atk.ParryFlashLeadSec) || atk.ParryFlashLeadSec < 0.0 || atk.ParryFlashLeadSec > atk.WindupSec)
                    throw new InvalidDataException($"{prefix}.parryFlashLeadSec: must be in [0, windupSec] (got {atk.ParryFlashLeadSec} for '{def.Id}').");
                if (!double.IsFinite(atk.HitSec) || atk.HitSec <= 0.0)
                    throw new InvalidDataException($"{prefix}.hitSec: must be finite and > 0 (got {atk.HitSec} for '{def.Id}').");
                if (!double.IsFinite(atk.RecoverySec) || atk.RecoverySec < 0.0)
                    throw new InvalidDataException($"{prefix}.recoverySec: must be finite and >= 0 (got {atk.RecoverySec} for '{def.Id}').");
                if (atk.Damage < 0)
                    throw new InvalidDataException($"{prefix}.damage: must be >= 0 (got {atk.Damage} for '{def.Id}').");
                if (!double.IsFinite(atk.PostureDamage) || atk.PostureDamage < 0.0)
                    throw new InvalidDataException($"{prefix}.postureDamage: must be finite and >= 0 (got {atk.PostureDamage} for '{def.Id}').");
                if (!double.IsFinite(atk.Range) || atk.Range <= 0.0)
                    throw new InvalidDataException($"{prefix}.range: must be finite and > 0 (got {atk.Range} for '{def.Id}').");
                if (!double.IsFinite(atk.ArcDeg) || atk.ArcDeg <= 0.0 || atk.ArcDeg > 360.0)
                    throw new InvalidDataException($"{prefix}.arcDeg: must be in (0, 360] (got {atk.ArcDeg} for '{def.Id}').");
                if (!double.IsFinite(atk.LungeSpeed) || atk.LungeSpeed < 0.0)
                    throw new InvalidDataException($"{prefix}.lungeSpeed: must be finite and >= 0 (got {atk.LungeSpeed} for '{def.Id}').");
                if (atk.MinDistance.HasValue && (!double.IsFinite(atk.MinDistance.Value) || atk.MinDistance.Value < 0.0))
                    throw new InvalidDataException($"{prefix}.minDistance: must be finite and >= 0 (got {atk.MinDistance.Value} for '{def.Id}').");
                if (atk.MaxDistance.HasValue && (!double.IsFinite(atk.MaxDistance.Value) || atk.MaxDistance.Value <= 0.0))
                    throw new InvalidDataException($"{prefix}.maxDistance: must be finite and > 0 (got {atk.MaxDistance.Value} for '{def.Id}').");
                if (atk.SequenceModulo.HasValue && atk.SequenceModulo.Value <= 0)
                    throw new InvalidDataException($"{prefix}.sequenceModulo: must be > 0 (got {atk.SequenceModulo.Value} for '{def.Id}').");
                if (atk.SequenceRemainder.HasValue && atk.SequenceRemainder.Value < 0)
                    throw new InvalidDataException($"{prefix}.sequenceRemainder: must be >= 0 (got {atk.SequenceRemainder.Value} for '{def.Id}').");
            }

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

    public static EnemyCatalog FromJson(string json, string sourceName = "enemies.json")
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException($"Enemy data error in '{sourceName}': JSON cannot be empty.");

        EnemyCatalogDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize<EnemyCatalogDocument>(json, JsonOpts);
        }
        catch (JsonException ex)
        {
            string field = string.IsNullOrWhiteSpace(ex.Path) ? "$" : ex.Path;
            throw new InvalidDataException($"Enemy data error in '{sourceName}' at field '{field}': {ex.Message}", ex);
        }

        if (doc == null)
            throw new InvalidDataException($"Enemy data error in '{sourceName}': failed to deserialize document.");
        if (doc.Version != SupportedVersion)
            throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'version': unsupported version {doc.Version} (supported: {SupportedVersion}).");
        if (doc.Enemies == null)
            throw new InvalidDataException($"Enemy data error in '{sourceName}' at field 'enemies': cannot be null.");

        return new EnemyCatalog(doc.Enemies, sourceName);
    }

    public static EnemyCatalog FromFile(string path) =>
        FromJson(File.ReadAllText(path), Path.GetFileName(path));

    private static EnemyCatalog LoadEmbedded()
    {
        var asm = Assembly.GetExecutingAssembly();
        const string resName = "LanternLane.Vigil.Core.Data.enemies.json";
        using var stream = asm.GetManifestResourceStream(resName)
            ?? throw new InvalidOperationException($"Missing embedded resource {resName}");
        using var reader = new StreamReader(stream);
        return FromJson(reader.ReadToEnd(), "enemies.json");
    }
}
