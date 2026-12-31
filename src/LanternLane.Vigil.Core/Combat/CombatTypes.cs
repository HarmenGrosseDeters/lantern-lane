using System.Reflection;
using System.Text.Json;
using g3;

namespace LanternLane.Vigil.Core.Combat;

public enum DifficultyPreset
{
    Standard,  // 170 ms perfect parry window
    Generous   // 240 ms perfect parry window + slightly softer damage
}

public enum ParryOutcome
{
    None,
    PartialDeflect,
    PerfectParry
}

public enum TrapKind
{
    SaltSeal = 0,
    AnchorTrap = 1,
    BellLure = 2,
    MirrorPrism = 3
}

public enum RelicKind
{
    /// <summary>Perfect/near-miss dodge drops a brief radiant salt trail behind the hunter.</summary>
    SaltStepCharm = 0,
    /// <summary>Perfect parry immediately shatters a ghost's armor shell &amp; deals bonus posture damage.</summary>
    ShatterGuardCrest = 1,
    /// <summary>Sprung Iron Anchor Trap conducts lantern light, keeping the tethered ghost manifested.</summary>
    AnchorConduit = 2,
    /// <summary>Lantern Flash and Mirror Prism beams manifest ghosts 60% faster and widen cone reach.</summary>
    EchoLens = 3
}

public enum GhostArchetype
{
    /// <summary>Fast ectoplasmic flanker (SoftBlobBody2d) that hugs shadows outside the lantern cone.</summary>
    LanternStalker,
    /// <summary>Armored heavy duelist (MVC CageDeformer2d + shatterable shell) built for crisp parry tests.</summary>
    ChainWarden,
    /// <summary>Ethereal mirror caster (MVC CageDeformer2d) that fires parryable spirit bolts and teleports unless warded.</summary>
    MirrorWraith,
    /// <summary>Multi-phase chapel boss: Der Küster von St. Grauen (sweeping censer + Phase 2 Voronoi mantle burst).</summary>
    SextonBoss
}

public enum VigilEventKind
{
    Footstep,
    LightSwing,
    HeavySwing,
    RiposteStrike,
    HitGhost,
    HitEtherealResisted,
    PerfectParry,
    PartialDeflect,
    DodgeDash,
    NearMissDodge,
    PlayerHurt,
    PlayerDefeated,
    GhostManifested,
    GhostStaggered,
    ArmorShattered,
    GhostBanished,
    PillarShattered,
    LanternFlash,
    SaltSealClosed,
    AnchorPlaced,
    AnchorSprung,
    BellLureRung,
    MirrorPlaced,
    MirrorRotated,
    ProjectileReflected,
    WraithTeleported,
    TeleportBlocked,
    BossMirrorsSummoned,
    ShortcutOpened,
    PickupCollected,
    ShrineRested,
    GameSaved,
    BossPhase2,
    Victory
}

public sealed record VigilEvent(VigilEventKind Kind, Vector2d Position, string Detail = "");

public readonly record struct VigilInput(
    Vector2d Move,
    Vector2d AimDir,
    bool LightAttackPressed = false,
    bool HeavyAttackPressed = false,
    bool ParryPressed = false,
    bool DodgePressed = false,
    bool LanternFlashPressed = false,
    bool UseTrapPressed = false,
    bool CycleTrapPressed = false,
    bool InteractPressed = false,
    bool ToggleDifficultyPressed = false,
    int SwapRelicIndex = -1,
    IReadOnlyList<Vector2d>? FreehandSaltStroke = null);

public sealed class AttackSpec
{
    public double WindupSec { get; set; }
    public double ActiveSec { get; set; }
    public double RecoverySec { get; set; }
    public double CancelAfterSec { get; set; }
    public int Damage { get; set; }
    public double PostureDamage { get; set; }
    public double Range { get; set; }
    public double ArcDeg { get; set; }
    public double ForwardStep { get; set; }
    public bool BreaksBrittle { get; set; }

    public double TotalDuration => WindupSec + ActiveSec + RecoverySec;
}

public sealed class CombatConfig
{
    private static readonly Lazy<CombatConfig> Shared = new(LoadEmbedded);
    public static CombatConfig Default => Shared.Value;

    public double FixedDt { get; set; } = 1.0 / 60.0;
    public double ParryWindowStandardSec { get; set; } = 0.17;
    public double ParryWindowGenerousSec { get; set; } = 0.24;
    public double PartialDeflectMarginSec { get; set; } = 0.075;
    public double DodgeIFramesSec { get; set; } = 0.20;
    public double DodgeDurationSec { get; set; } = 0.30;
    public double DodgeSpeed { get; set; } = 13.5;
    public double InputBufferSec { get; set; } = 0.125;
    public double HitstopPerfectParrySec { get; set; } = 0.055;
    public double HitstopRiposteSec { get; set; } = 0.065;
    public double HitstopShatterSec { get; set; } = 0.050;
    public double NearMissMargin { get; set; } = 0.55;
    public double NearMissSlowMoSec { get; set; } = 0.22;
    public double PlayerMoveSpeed { get; set; } = 5.4;
    public double PlayerRadius { get; set; } = 0.42;
    public int PlayerMaxHp { get; set; } = 100;
    public double PlayerMaxPosture { get; set; } = 100.0;
    public int PlayerMaxOil { get; set; } = 4;
    public double LanternRange { get; set; } = 10.5;
    public double LanternHalfAngleDeg { get; set; } = 34.0;
    public double LanternAmbientRadius { get; set; } = 2.4;
    public double LanternManifestRate { get; set; } = 1.15;

    public AttackSpec LightAttack { get; set; } = new();
    public AttackSpec HeavyAttack { get; set; } = new();
    public AttackSpec RiposteAttack { get; set; } = new();

    public double GetParryWindow(DifficultyPreset preset) =>
        preset == DifficultyPreset.Generous ? ParryWindowGenerousSec : ParryWindowStandardSec;

    private static CombatConfig LoadEmbedded()
    {
        var asm = Assembly.GetExecutingAssembly();
        const string resName = "LanternLane.Vigil.Core.Data.combat_config.json";
        using var stream = asm.GetManifestResourceStream(resName)
            ?? throw new InvalidOperationException($"Missing embedded resource {resName}");
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return JsonSerializer.Deserialize<CombatConfig>(stream, opts)
            ?? throw new InvalidOperationException("Failed to deserialize combat_config.json");
    }

    public static string TrapDisplayName(TrapKind kind) => kind switch
    {
        TrapKind.SaltSeal => "Salzkreide-Siegel",
        TrapKind.AnchorTrap => "Eisen-Ankerfalle",
        TrapKind.BellLure => "Glocken-Köder",
        TrapKind.MirrorPrism => "Spiegel-Prisma",
        _ => kind.ToString()
    };

    public static string RelicDisplayName(RelicKind kind) => kind switch
    {
        RelicKind.SaltStepCharm => "Salzschritt-Talisman",
        RelicKind.ShatterGuardCrest => "Splitter-Wappen",
        RelicKind.AnchorConduit => "Anker-Leiter",
        RelicKind.EchoLens => "Echo-Linse",
        _ => kind.ToString()
    };

    public static string RelicDescription(RelicKind kind) => kind switch
    {
        RelicKind.SaltStepCharm => "Perfektes Ausweichen legt eine Bann-Salzzone hinter dir ab.",
        RelicKind.ShatterGuardCrest => "Perfektes Parieren zerschmettert Rüstungsschalen sofort (+35 Haltungsschaden).",
        RelicKind.AnchorConduit => "Ausgelöste Eisen-Anker leiten Laternenlicht und halten Geister manifestiert.",
        RelicKind.EchoLens => "Laternenkegel +25% Reichweite & +60% Manifestations-Geschwindigkeit.",
        _ => ""
    };
}
