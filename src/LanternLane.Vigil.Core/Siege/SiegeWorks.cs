using g3;

namespace LanternLane.Vigil.Core.Siege;

public enum SiegeWorksPhase
{
    Digging = 0,
    Assault = 1,
    Parley = 2,
    Victory = 3,
    Defeat = 4,
    Crisis = 5
}

public enum SiegeWorksParleyStep
{
    None = 0,
    Herald = 1,
    Draft = 2,
    Build = 3,
    Done = 4
}

public enum SiegeTag
{
    Fire = 0,
    Water = 1,
    Stone = 2,
    Gravity = 3,
    Archery = 4,
    Earthworks = 5
}

public enum HeraldChoice
{
    PayTribute = 0,
    Refuse = 1,
    ExchangePrisoners = 2
}

public enum BuildSpotKind
{
    GateBastion = 0,
    SluiceWorks = 1,
    ForelandRedoubt = 2,
    InnerBattery = 3
}

public enum BuildSpotPath
{
    None = 0,
    PathA = 1,
    PathB = 2
}

public enum SiegeCrisisKind
{
    WallBreach = 0,
    TowerCollapse = 1,
    EnemiesAtGate = 2,
    LieutenantInDanger = 3
}

public enum TrenchBossKind
{
    None = 0,
    GiantTrebuchet = 1,
    WarElephant = 2,
    EngineerGeneral = 3
}

public sealed record CampVisualState(double BannerFraction, int ActiveFires, int DeserterCount);

public sealed record SiegeWorksCardDef(
    string Id,
    string Name,
    string Description,
    SiegeTag PrimaryTag,
    SiegeTag? SecondaryTag,
    int Cost,
    double FirePower = 0.0,
    double WaterPower = 0.0,
    double StonePower = 0.0,
    double GravityPower = 0.0,
    double ArcheryPower = 0.0,
    double EarthworksPower = 0.0,
    int BonusGold = 0,
    double MoraleBonus = 0.0);

public sealed class SiegeWorksOffer
{
    public required SiegeWorksCardDef Card { get; init; }
    public bool Locked { get; set; }
    public bool Purchased { get; set; }
}

public sealed class BuildSpot
{
    public int Index { get; init; }
    public required string Name { get; init; }
    public BuildSpotKind Kind { get; init; }
    public FlankDir Flank { get; init; }
    public Vector2d PosXY { get; init; }
    public BuildSpotPath ChosenPath { get; set; } = BuildSpotPath.None;
    public bool UsedThisCycle { get; set; }

    public int CostA { get; init; }
    public int CostB { get; init; }
    public required string NameA { get; init; }
    public required string NameB { get; init; }
    public SiegeTag[] TagsA { get; init; } = Array.Empty<SiegeTag>();
    public SiegeTag[] TagsB { get; init; } = Array.Empty<SiegeTag>();

    public int UpgradeCost(BuildSpotPath path) => path == BuildSpotPath.PathA ? CostA : CostB;
    public string PathName(BuildSpotPath path) => path == BuildSpotPath.PathA ? NameA : NameB;
    public SiegeTag[] PathTags(BuildSpotPath path) => path == BuildSpotPath.PathA ? TagsA : TagsB;
    public bool IsUpgraded => ChosenPath != BuildSpotPath.None;
}

public sealed class SiegeCrisisState
{
    public SiegeCrisisKind Kind { get; init; }
    public Vector2d FocusXY { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string OrderATitle { get; init; }
    public required string OrderADesc { get; init; }
    public required string OrderBTitle { get; init; }
    public required string OrderBDesc { get; init; }
    public int TargetLieutenantIndex { get; init; } = -1;
    public bool Resolved { get; set; }
    public bool ChosenOrderA { get; set; }
    public string OutcomeSummary { get; set; } = string.Empty;
}

public sealed record CrossSynergyDescriptor(
    string Id,
    string Name,
    string Description,
    SiegeTag TagA,
    SiegeTag TagB);

public sealed record AssaultDamageBreakdown(
    int Archer,
    int Water,
    int Crush,
    int Fire,
    int Melee,
    int FriendlyFire)
{
    public static readonly AssaultDamageBreakdown Empty = new(0, 0, 0, 0, 0, 0);

    public int TotalKills => Archer + Water + Crush + Fire + Melee + FriendlyFire;

    public (string Source, int Count, double Share) GetDominant()
    {
        var items = new (string Label, int Count)[]
        {
            ("archer", Archer),
            ("water", Water),
            ("crush", Crush),
            ("fire", Fire),
            ("melee", Melee),
            ("ff", FriendlyFire)
        };
        var best = items[0];
        for (int i = 1; i < items.Length; i++)
            if (items[i].Count > best.Count) best = items[i];
        int total = TotalKills;
        return (best.Label, best.Count, total <= 0 ? 0.0 : best.Count / (double)total);
    }

    public string DominantSource => GetDominant().Source;
    public double DominantShare => GetDominant().Share;

    public static AssaultDamageBreakdown Delta(AssaultDamageBreakdown current, AssaultDamageBreakdown baseline) => new(
        Math.Max(0, current.Archer - baseline.Archer),
        Math.Max(0, current.Water - baseline.Water),
        Math.Max(0, current.Crush - baseline.Crush),
        Math.Max(0, current.Fire - baseline.Fire),
        Math.Max(0, current.Melee - baseline.Melee),
        Math.Max(0, current.FriendlyFire - baseline.FriendlyFire));

    public static AssaultDamageBreakdown FromWaves(SiegeWaveDirector waves) => new(
        waves.ArcherKills,
        waves.EnemiesDrowned,
        waves.TotalCrushKills,
        waves.FireKills,
        waves.DefenderMeleeKills,
        waves.FriendlyFireKills);
}

public sealed class HeraldIntelState
{
    public List<FlankDir> UpcomingFlanks { get; set; } = new();
    public string PlannedUnitSummary { get; set; } = string.Empty;
    public TrenchBossKind UpcomingBoss { get; set; } = TrenchBossKind.None;
    public string BossWarning { get; set; } = string.Empty;
    public string AdaptiveCounterNote { get; set; } = string.Empty;
}

public sealed class SiegeLieutenant
{
    public required string Name { get; init; }
    public required string Role { get; init; }
    public int Level { get; set; } = 1;
    public int Xp { get; set; }
    public bool Alive { get; set; } = true;
    public bool Captured { get; set; }
    public SiegeTag BonusTag { get; init; }

    public bool AddXp(int amount)
    {
        if (!Alive || Captured || amount <= 0) return false;
        Xp += amount;
        bool leveled = false;
        while (Xp >= 100)
        {
            Xp -= 100;
            Level++;
            leveled = true;
        }
        return leveled;
    }
}

public sealed class SiegeChronicle
{
    private readonly List<string> entries = new();
    public IReadOnlyList<string> Entries => entries;

    public void Add(string entry)
    {
        if (!string.IsNullOrWhiteSpace(entry))
            entries.Add(entry.Trim());
    }

    public List<string> BuildSummarySentences(SiegeWorksState works)
    {
        var sentences = new List<string>(8);
        string outcome = works.Phase switch
        {
            SiegeWorksPhase.Victory => "Die Belagerer brachen die Schanzarbeiten schließlich ab und zogen geschlagen von den Mauern fort.",
            SiegeWorksPhase.Defeat when works.GarrisonMorale <= 0.0 => "Nach schweren Schlägen brach die Moral der Besatzung, sodass das Tor geöffnet werden musste.",
            SiegeWorksPhase.Defeat => "Der Feind stürmte bis in den Bergfried vor und brachte die Festung schließlich zu Fall.",
            _ => "Die Chronik verzeichnet eine noch laufende Belagerung unter schwerem Druck."
        };
        sentences.Add(outcome);

        sentences.Add($"Insgesamt hoben die Schanzer {works.TotalTrenchesOpened} Annäherungsgräben aus, von denen {works.TrenchesStoppedByCounterWork} durch Gegenwerke gestoppt wurden.");
        sentences.Add($"Die Garnison wehrte {works.AssaultsRepelled} von {works.AssaultsLaunched} Sturmangriffen ab und führte {works.ParleyCount} Unterhandlungen mit dem Herold.");

        if (works.CrisesResolvedCount > 0)
            sentences.Add($"In {works.CrisesResolvedCount} brenzligen Krisen entschied das Kommando über das Schicksal der Breschen und Tore.");

        if (works.BossesDestroyedEarlyCount > 0)
            sentences.Add($"Kühne Ausfälle zerstörten {works.BossesDestroyedEarlyCount} feindliche Belagerungswaffe{(works.BossesDestroyedEarlyCount == 1 ? "" : "n")} noch vor dem Sturm.");

        foreach (var entry in entries)
        {
            if (sentences.Count >= 7) break;
            if (!sentences.Contains(entry))
                sentences.Add(entry);
        }

        if (sentences.Count < 5)
        {
            var ltSummary = string.Join(" und ", works.Lieutenants.Select(l =>
                l.Captured ? $"{l.Name} (gefangen)" : l.Alive ? $"{l.Name} (Stufe {l.Level})" : $"{l.Name} (gefallen)"));
            sentences.Add($"An der Spitze der Verteidigung standen {ltSummary}.");
        }

        if (sentences.Count < 5)
        {
            var dom = works.CumulativeBreakdown.GetDominant();
            string srcDe = SiegeWorksState.SourceLabelDe(dom.Source);
            sentences.Add(works.CumulativeBreakdown.TotalKills > 0
                ? $"Den größten Blutzoll forderte {srcDe} mit {dom.Count} von {works.CumulativeBreakdown.TotalKills} besiegten Feinden."
                : "Das Kampfgeschehen entschied sich vor allem an den Befestigungen und im Vorland.");
        }

        if (sentences.Count > 8)
            sentences.RemoveRange(8, sentences.Count - 8);
        return sentences;
    }
}

public sealed class ApproachTrench
{
    public int Id { get; init; }
    public FlankDir Flank { get; init; }
    public Vector2d OriginXY { get; init; }
    public Vector2d HeadXY { get; set; }
    public List<Vector2d> Segments { get; init; } = new();
    public int CompletedSegments { get; set; }
    public double SegmentProgress { get; set; }
    public bool Flooded { get; set; }
    public bool Collapsed { get; set; }
    public bool StoppedByCounterWork { get; set; }
    public bool DivertedThisCycle { get; set; }
    public bool ReachedWall { get; set; }
    public bool Active { get; set; } = true;
    public bool PersistentMoat { get; set; }
    public TrenchBossKind BossKind { get; set; } = TrenchBossKind.None;
    public bool BossDestroyed { get; set; }
    public EnemyKind[] PlannedUnits { get; set; } = Array.Empty<EnemyKind>();
}

public sealed class ParleyState
{
    public SiegeWorksParleyStep Step { get; set; } = SiegeWorksParleyStep.None;
    public HeraldChoice? LastHeraldChoice { get; set; }
    public List<SiegeWorksOffer> Offers { get; } = new();
    public int RerollCount { get; set; }
    public bool DraftResolved { get; set; }
    public int TributeCost { get; set; } = 28;
    public int SkipGoldReward { get; set; } = 18;

    public int NextRerollCost =>
        SiegeWorksState.RerollCosts[Math.Min(RerollCount, SiegeWorksState.RerollCosts.Length - 1)];
}

/// <summary>
/// Timer-free "Siege Works &amp; Parley" campaign loop for <see cref="SiegeMode.SiegeWorks"/>.
/// Pacing comes solely from physically carved approach trenches advancing across the 196 m foreland.
/// Victory triggers when EnemyResolve reaches 0; Defeat triggers when KeepHp or GarrisonMorale reaches 0.
/// </summary>
public sealed class SiegeWorksState
{
    public const double MoatAssaultRadius = 198.0;
    public const double TrenchDigWidth = 6.5;
    public const double TrenchDigDepth = 2.2;
    public const double FloodDepthThreshold = 0.45;
    public const double BaseSegmentDigRate = 0.55; // segments per sim-second on normal ground
    public const int MaxTrenchSegments = 10;
    public const int MaxBreachResolveGainPerAssault = 4;
    public const int MaxEnemyWallEventsPerAssault = 3;
    public const int CounterWorkFloodCost = 22;
    public const int CounterWorkMineCost = 28;
    public const int CounterWorkSortieCost = 20;
    public const double CounterWorkMaxRange = 330.0;

    public static readonly int[] RerollCosts = { 12, 20, 30, 45 };

    public static readonly SiegeWorksCardDef[] Catalog =
    {
        // Fire (3)
        new("pitch_cauldrons", "Pechkessel",        "+25% Pech- und Feuerschaden",        SiegeTag.Fire, null, 24, FirePower: 0.25),
        new("greek_oil",       "Griechisches Öl",   "Feuer greift auf Nachbarn über",     SiegeTag.Fire, SiegeTag.Water, 32, FirePower: 0.20, WaterPower: 0.15),
        new("sally_torches",   "Ausfall-Fackeln",   "Vorland-Pioniere brennen schneller", SiegeTag.Fire, SiegeTag.Earthworks, 28, FirePower: 0.20, EarthworksPower: 0.15),

        // Water (3)
        new("mountain_sluice", "Bergschleuse",      "Speicher füllen schneller nach",     SiegeTag.Water, null, 24, WaterPower: 0.25),
        new("deep_ditch",      "Tiefgraben",        "Ertrinken im Graben +30%",           SiegeTag.Water, SiegeTag.Earthworks, 30, WaterPower: 0.25, EarthworksPower: 0.15),
        new("torrent_gate",    "Sturzflut-Tor",     "Stärkere Flutwellen & Rückstoß",     SiegeTag.Water, SiegeTag.Gravity, 32, WaterPower: 0.20, GravityPower: 0.20),

        // Stone (3)
        new("ashlar_bonds",    "Quaderverband",     "Geringerer Moralverlust bei Bresche", SiegeTag.Stone, null, 24, StonePower: 0.25, MoraleBonus: 6.0),
        new("basalt_buttress", "Basaltpfeiler",     "Höhere Mauerstabilität & Reparatur", SiegeTag.Stone, SiegeTag.Earthworks, 30, StonePower: 0.25, EarthworksPower: 0.15),
        new("heavy_trebuchet", "Schweres Geschütz", "Artillerie +20% Flächenschaden",     SiegeTag.Stone, SiegeTag.Gravity, 32, StonePower: 0.20, GravityPower: 0.20),

        // Gravity (3)
        new("deadfall_rig",    "Fallturm-Winde",    "Turmstürze richten +30% Schaden an", SiegeTag.Gravity, null, 24, GravityPower: 0.30),
        new("counter_weight",  "Kontergewicht",     "Bliden laden spürbar schneller",     SiegeTag.Gravity, SiegeTag.Stone, 28, GravityPower: 0.25, StonePower: 0.15),
        new("plummet_bolts",   "Sturzbolzen",       "Bolzen durchschlagen Rüstungen",     SiegeTag.Gravity, SiegeTag.Archery, 30, GravityPower: 0.20, ArcheryPower: 0.20),

        // Archery (3)
        new("yew_longbows",    "Eiben-Langbögen",   "Schützen feuern schneller",          SiegeTag.Archery, null, 24, ArcheryPower: 0.25),
        new("bodkin_tips",     "Panzerbrecher",     "Pfeile durchdringen Schilde",        SiegeTag.Archery, SiegeTag.Stone, 30, ArcheryPower: 0.25, StonePower: 0.10),
        new("flaming_arrows",  "Brandpfeile",       "Schützen lösen Brände aus",          SiegeTag.Archery, SiegeTag.Fire, 32, ArcheryPower: 0.20, FirePower: 0.20),

        // Earthworks (3)
        new("sapper_mines",    "Gegenminen",        "Gräben graben 15% langsamer",        SiegeTag.Earthworks, null, 24, EarthworksPower: 0.25),
        new("mud_works",       "Sumpfwall",         "Geflutete Gräben rauben mehr Mut",   SiegeTag.Earthworks, SiegeTag.Water, 28, EarthworksPower: 0.20, WaterPower: 0.20),
        new("palisade_berm",   "Vorland-Palisade",  "Bessere Vorwarnung & +12 Gold",      SiegeTag.Earthworks, SiegeTag.Archery, 26, EarthworksPower: 0.20, ArcheryPower: 0.15, BonusGold: 12),
    };

    private readonly Random rng;
    private readonly uint seed;
    private readonly int[] tagCounts = new int[6];
    private readonly List<SiegeWorksCardDef> ownedCards = new();
    private int nextTrenchId = 1;
    private int assaultBreachResolveGain;
    private double cycleTrenchResolveLoss;
    private int assaultEnemyBreaches;
    private int assaultEnemyCollapses;
    private int lastSeenDistrictsLost;
    private double lastSeenKeepHp = 100.0;
    private double keepDamageAtAssaultStart;
    private bool refusedLastHerald;
    private double tributeSlowFactor = 1.0;
    private double nextAssaultIntensity = 1.0;
    private double pitchVolleyTimer = 2.0;
    private double sluiceAutoTimer = 3.0;
    private double fireSpreadTimer = 2.2;
    private double sortieCooldown = 4.0;
    private int consecutiveStoppedCycles;
    private bool crisisArcherPenaltyActive;
    private bool crisisArcherFocusActive;
    private AssaultDamageBreakdown assaultBaselineBreakdown = AssaultDamageBreakdown.Empty;
    private string nextAdaptiveCounterSource = string.Empty;
    private List<FlankDir>? preplannedFlanks;
    private TrenchBossKind? preplannedBoss;
    private int divertsUsedThisCycle;
    private readonly List<(Vector2d PosXY, bool IsNorthwest)> persistentMoatSites = new();
    private double trenchMoatRefreshTimer = 2.5;
    public int PersistentMoatCount => persistentMoatSites.Count;

    public SiegeWorksPhase Phase { get; private set; } = SiegeWorksPhase.Digging;
    public double EnemyResolve { get; private set; } = 100.0;
    public double GarrisonMorale { get; private set; } = 80.0;
    public int Gold { get; private set; } = 60;
    public int ParleyCount { get; private set; }
    public int AssaultsLaunched { get; private set; }
    public int AssaultsRepelled { get; private set; }
    public int TotalTrenchesOpened { get; private set; }
    public int TrenchesStoppedByCounterWork { get; private set; }
    public int CounterWorksUsedCount { get; private set; }
    public int BossesDestroyedEarlyCount { get; private set; }
    public int TrenchSegmentsCarved { get; private set; }
    public double TrenchVolumeCarved { get; private set; }
    public int TotalBreachesObserved { get; private set; }
    public int TotalTowersCollapsedObserved { get; private set; }

    public bool CrisisAutoResolve { get; set; }
    public SiegeCrisisState? ActiveCrisis { get; private set; }
    public bool CrisisTriggeredThisAssault { get; private set; }
    public int CrisesResolvedCount { get; private set; }

    public AssaultDamageBreakdown LastAssaultBreakdown { get; private set; } = AssaultDamageBreakdown.Empty;
    public AssaultDamageBreakdown CumulativeBreakdown { get; private set; } = AssaultDamageBreakdown.Empty;
    public HeraldIntelState HeraldIntel { get; } = new();
    public List<SiegeLieutenant> Lieutenants { get; } = new();
    public SiegeChronicle Chronicle { get; } = new();

    public double FirePower { get; private set; }
    public double WaterPower { get; private set; }
    public double StonePower { get; private set; }
    public double GravityPower { get; private set; }
    public double ArcheryPower { get; private set; }
    public double EarthworksPower { get; private set; }

    public List<ApproachTrench> Trenches { get; } = new();
    public List<BuildSpot> BuildSpots { get; } = new();
    public ParleyState Parley { get; } = new();
    public IReadOnlyList<SiegeWorksCardDef> OwnedCards => ownedCards;
    public IReadOnlyList<CrossSynergyDescriptor> ActiveCrossSynergies => GetActiveCrossSynergies();

    public SiegeWorksState(uint seed, SiegeTerrain terrain)
    {
        this.seed = seed;
        rng = new Random(unchecked((int)(seed * 2246822519u + 3266489917u)));
        InitLieutenants();
        InitBuildSpots();
        OpenNewDiggingCycle(terrain, events: null);
    }

    private void InitLieutenants()
    {
        Lieutenants.Clear();
        Lieutenants.Add(new SiegeLieutenant
        {
            Name = "Hauptmann Albrecht",
            Role = "Bogen-Kommandant",
            BonusTag = SiegeTag.Archery
        });
        Lieutenants.Add(new SiegeLieutenant
        {
            Name = "Wehrbaumeisterin Hedwig",
            Role = "Festungsbaumeisterin",
            BonusTag = SiegeTag.Stone
        });
    }

    public int GetTagCount(SiegeTag tag) => tagCounts[(int)tag];

    public int GetSynergyTier(SiegeTag tag)
    {
        int c = tagCounts[(int)tag];
        return c >= 6 ? 6 : c >= 4 ? 4 : c >= 2 ? 2 : 0;
    }

    public int GetCounterWorkMineCost() =>
        GetSynergyTier(SiegeTag.Earthworks) >= 2 ? CounterWorkMineCost / 2 : CounterWorkMineCost;

    public bool HasSteamSynergy =>
        GetSynergyTier(SiegeTag.Fire) >= 2 && GetSynergyTier(SiegeTag.Water) >= 2;

    public bool HasRubbleAvalancheSynergy =>
        GetSynergyTier(SiegeTag.Stone) >= 2 && GetSynergyTier(SiegeTag.Gravity) >= 2;

    public bool HasTrenchMoatSynergy =>
        GetSynergyTier(SiegeTag.Earthworks) >= 2 && GetSynergyTier(SiegeTag.Water) >= 2;

    public IReadOnlyList<CrossSynergyDescriptor> GetActiveCrossSynergies()
    {
        var list = new List<CrossSynergyDescriptor>(3);
        if (HasSteamSynergy)
            list.Add(new CrossSynergyDescriptor("steam", "Dampf", "Feindlicher Bergfriedschaden −18%", SiegeTag.Fire, SiegeTag.Water));
        if (HasRubbleAvalancheSynergy)
            list.Add(new CrossSynergyDescriptor("avalanche", "Gerölllawine", "+35% Einsturzschaden & +25% Artilleriebonus", SiegeTag.Stone, SiegeTag.Gravity));
        if (HasTrenchMoatSynergy)
            list.Add(new CrossSynergyDescriptor("moat", "Graben-Burggraben", "Geflutete Gräben bleiben unpassierbar & Feindwille −2,5 extra", SiegeTag.Earthworks, SiegeTag.Water));
        return list;
    }

    public double StoppedTrenchFraction =>
        TotalTrenchesOpened == 0 ? 0.0 : TrenchesStoppedByCounterWork / (double)TotalTrenchesOpened;

    public CampVisualState GetCampVisualState()
    {
        double f = Math.Clamp(EnemyResolve / 100.0, 0.0, 1.0);
        int fires = (int)Math.Ceiling(f * 6.0);
        int deserters = f >= 0.85 ? 0 : (int)Math.Floor((1.0 - f) * 8.0);
        return new CampVisualState(f, fires, deserters);
    }

    public static string SourceLabelDe(string source) => source switch
    {
        "archer" => "Bogenschützen",
        "water" => "Flut & Graben",
        "crush" => "Einsturz & Fels",
        "fire" => "Pech & Feuer",
        "melee" => "Nahkampf",
        "ff" => "Eigenbeschuss",
        _ => source
    };

    public static string BossLabelDe(TrenchBossKind boss) => boss switch
    {
        TrenchBossKind.GiantTrebuchet => "Riesen-Blide",
        TrenchBossKind.WarElephant => "Kriegselefant",
        TrenchBossKind.EngineerGeneral => "Sappeur-General",
        _ => "Kein Boss"
    };

    public static string TrenchBossWarningDe(TrenchBossKind boss) => boss switch
    {
        TrenchBossKind.GiantTrebuchet => "Warnung: Riesen-Blide im Bau am Hauptgraben — Ausfall zerstört sie früh (−10 Feindwille).",
        TrenchBossKind.WarElephant => "Warnung: Gepanzerter Kriegselefant rückt am Hauptgraben an — Ausfall schwächt den Feind (−10 Feindwille).",
        TrenchBossKind.EngineerGeneral => "Warnung: Sappeur-General plant, den Burggraben bei Sturmbeginn anzuzapfen!",
        _ => string.Empty
    };

    private static string AdaptiveCounterNoteDe(string source) => source switch
    {
        "archer" => "Gegner passt sich an: Schilde gegen eure Schützen (>60% Bogen-Tötungen).",
        "fire" => "Gegner passt sich an: Schwere Brecher & Rammen gegen Feuer (>60% Feuer-Tötungen).",
        "water" => "Gegner passt sich an: Pioniere & Kletterer auf trockener Flanke (>60% Flut-Tötungen).",
        "crush" => "Gegner passt sich an: Schnelle Plünderer & Pulverläufer gegen Einsturz (>60% Trümmer-Tötungen).",
        _ => string.Empty
    };

    private void InitBuildSpots()
    {
        BuildSpots.Clear();
        // 4 Gate Bastions (R = 156 m)
        FlankDir[] flanks = { FlankDir.North, FlankDir.East, FlankDir.South, FlankDir.West };
        string[] flankNames = { "Nord", "Ost", "Süd", "West" };
        for (int i = 0; i < 4; i++)
        {
            var xy = SiegeTerrain.FlankUnit(flanks[i]) * SiegeTerrain.CommanderOuterRadius;
            BuildSpots.Add(new BuildSpot
            {
                Index = BuildSpots.Count,
                Name = $"{flankNames[i]}-Torbastion",
                Kind = BuildSpotKind.GateBastion,
                Flank = flanks[i],
                PosXY = xy,
                CostA = 34,
                CostB = 34,
                NameA = "Langbogen-Bastion",
                NameB = "Pech-Bastion",
                TagsA = new[] { SiegeTag.Archery },
                TagsB = new[] { SiegeTag.Fire }
            });
        }

        // 2 Sluice Works (NW & SE dam heads)
        BuildSpots.Add(new BuildSpot
        {
            Index = BuildSpots.Count,
            Name = "NW-Schleusenwerk",
            Kind = BuildSpotKind.SluiceWorks,
            Flank = FlankDir.West,
            PosXY = new Vector2d(-232.0, 222.0),
            CostA = 32,
            CostB = 38,
            NameA = "Schnellfüll-Wehr",
            NameB = "Sturmschleuse",
            TagsA = new[] { SiegeTag.Water },
            TagsB = new[] { SiegeTag.Water, SiegeTag.Gravity }
        });
        BuildSpots.Add(new BuildSpot
        {
            Index = BuildSpots.Count,
            Name = "SO-Schleusenwerk",
            Kind = BuildSpotKind.SluiceWorks,
            Flank = FlankDir.East,
            PosXY = new Vector2d(232.0, -222.0),
            CostA = 32,
            CostB = 38,
            NameA = "Schnellfüll-Wehr",
            NameB = "Sturmschleuse",
            TagsA = new[] { SiegeTag.Water },
            TagsB = new[] { SiegeTag.Water, SiegeTag.Gravity }
        });

        // 2 Foreland Redoubts (N & S at R = 268 m covering both halves of the valley)
        BuildSpots.Add(new BuildSpot
        {
            Index = BuildSpots.Count,
            Name = "Nord-Vorwerk",
            Kind = BuildSpotKind.ForelandRedoubt,
            Flank = FlankDir.North,
            PosXY = new Vector2d(0.0, SiegeTerrain.CommanderOutpostRadius),
            CostA = 34,
            CostB = 36,
            NameA = "Gegenmine",
            NameB = "Ausfalltor",
            TagsA = new[] { SiegeTag.Earthworks },
            TagsB = new[] { SiegeTag.Fire, SiegeTag.Stone }
        });
        BuildSpots.Add(new BuildSpot
        {
            Index = BuildSpots.Count,
            Name = "Süd-Vorwerk",
            Kind = BuildSpotKind.ForelandRedoubt,
            Flank = FlankDir.South,
            PosXY = new Vector2d(0.0, -SiegeTerrain.CommanderOutpostRadius),
            CostA = 34,
            CostB = 36,
            NameA = "Gegenmine",
            NameB = "Ausfalltor",
            TagsA = new[] { SiegeTag.Earthworks },
            TagsB = new[] { SiegeTag.Fire, SiegeTag.Stone }
        });

        // 2 Inner Keep Batteries (N & S at R = 46 m)
        BuildSpots.Add(new BuildSpot
        {
            Index = BuildSpots.Count,
            Name = "Nord-Batterie",
            Kind = BuildSpotKind.InnerBattery,
            Flank = FlankDir.North,
            PosXY = new Vector2d(0.0, SiegeTerrain.CommanderInnerRadius),
            CostA = 38,
            CostB = 34,
            NameA = "Gegengewicht-Blide",
            NameB = "Bollwerk-Mauer",
            TagsA = new[] { SiegeTag.Stone, SiegeTag.Gravity },
            TagsB = new[] { SiegeTag.Stone }
        });
        BuildSpots.Add(new BuildSpot
        {
            Index = BuildSpots.Count,
            Name = "Süd-Batterie",
            Kind = BuildSpotKind.InnerBattery,
            Flank = FlankDir.South,
            PosXY = new Vector2d(0.0, -SiegeTerrain.CommanderInnerRadius),
            CostA = 38,
            CostB = 34,
            NameA = "Gegengewicht-Blide",
            NameB = "Bollwerk-Mauer",
            TagsA = new[] { SiegeTag.Stone, SiegeTag.Gravity },
            TagsB = new[] { SiegeTag.Stone }
        });
    }

    private TrenchBossKind DetermineBossForCycle(int cycle)
    {
        if (cycle < 2) return TrenchBossKind.None;
        int idx = (cycle + (int)(seed % 3)) % 3;
        return idx switch
        {
            0 => TrenchBossKind.GiantTrebuchet,
            1 => TrenchBossKind.WarElephant,
            _ => TrenchBossKind.EngineerGeneral
        };
    }

    public void OpenNewDiggingCycle(SiegeTerrain terrain, SiegeStepEvents? events, FlankDir? forcedSingleFlank = null)
    {
        Trenches.Clear();
        consecutiveStoppedCycles = 0;
        divertsUsedThisCycle = 0;
        cycleTrenchResolveLoss = 0.0;
        foreach (var spot in BuildSpots)
            spot.UsedThisCycle = false;

        int cycle = AssaultsRepelled + 1;
        List<FlankDir> flanks;
        if (forcedSingleFlank.HasValue)
        {
            flanks = new List<FlankDir> { forcedSingleFlank.Value };
        }
        else if (preplannedFlanks != null && preplannedFlanks.Count > 0)
        {
            flanks = new List<FlankDir>(preplannedFlanks);
        }
        else
        {
            int trenchCount = Math.Clamp(1 + cycle / 2, 1, 3);
            flanks = PickTrenchFlanks(trenchCount, forced: null);
        }
        var leadBoss = preplannedBoss ?? DetermineBossForCycle(cycle);
        preplannedFlanks = null;
        preplannedBoss = null;

        for (int i = 0; i < flanks.Count; i++)
        {
            var flank = flanks[i];
            var boss = i == 0 ? leadBoss : TrenchBossKind.None;
            var trench = BuildApproachTrench(flank, cycle, isLead: i == 0, boss, terrain);
            Trenches.Add(trench);
            TotalTrenchesOpened++;
        }

        UpdateHeraldIntelFromCurrentCycle(flanks, leadBoss, Trenches.Count > 0 ? Trenches[0].PlannedUnits : Array.Empty<EnemyKind>());
        Phase = SiegeWorksPhase.Digging;
        events?.Toasts.Add($"Schanzarbeiten: {Trenches.Count} Annäherungsgraben{(Trenches.Count == 1 ? "" : "e")} im Vortrieb");
        if (leadBoss != TrenchBossKind.None)
            events?.Toasts.Add($"Feind errichtet {BossLabelDe(leadBoss)} am Hauptgraben ({SiegeCommander.FlankShort(flanks[0])})!");
    }

    private void PrepareNextCycleIntel(SiegeSimulation sim)
    {
        int nextCycle = AssaultsRepelled + 1;
        int trenchCount = Math.Clamp(1 + nextCycle / 2, 1, 3);
        var flanks = PickTrenchFlanks(trenchCount, forced: null);
        if (nextAdaptiveCounterSource == "water")
        {
            var dry = FindDriestFlank(sim);
            flanks.Remove(dry);
            flanks.Insert(0, dry);
            if (flanks.Count > trenchCount)
                flanks.RemoveRange(trenchCount, flanks.Count - trenchCount);
        }
        var boss = DetermineBossForCycle(nextCycle);
        var previewUnits = BuildPlannedUnits(nextCycle, isLead: true);
        preplannedFlanks = flanks;
        preplannedBoss = boss;
        UpdateHeraldIntelFromCurrentCycle(flanks, boss, previewUnits);
    }

    private void UpdateHeraldIntelFromCurrentCycle(List<FlankDir> flanks, TrenchBossKind boss, EnemyKind[] leadUnits)
    {
        HeraldIntel.UpcomingFlanks = new List<FlankDir>(flanks);
        HeraldIntel.UpcomingBoss = boss;
        HeraldIntel.BossWarning = TrenchBossWarningDe(boss);
        HeraldIntel.AdaptiveCounterNote = AdaptiveCounterNoteDe(nextAdaptiveCounterSource);
        HeraldIntel.PlannedUnitSummary = FormatUnitSummaryDe(leadUnits);
    }

    private static string FormatUnitSummaryDe(EnemyKind[] units)
    {
        if (units.Length == 0) return "Unbekannte Streitmacht";
        int raiders = units.Count(u => u == EnemyKind.Raider);
        int sappers = units.Count(u => u == EnemyKind.Sapper);
        int shields = units.Count(u => u == EnemyKind.ShieldBearer);
        int rams = units.Count(u => u == EnemyKind.BatteringRam);
        int towers = units.Count(u => u == EnemyKind.SiegeTower);
        int breakers = units.Count(u => u == EnemyKind.Breaker);
        int grapplers = units.Count(u => u == EnemyKind.Grappler);
        int powder = units.Count(u => u == EnemyKind.PowderRunner);
        var parts = new List<string>();
        if (raiders > 0) parts.Add($"{raiders} Plünderer");
        if (sappers > 0) parts.Add($"{sappers} Sappeure");
        if (shields > 0) parts.Add($"{shields} Schilde");
        if (rams > 0) parts.Add($"{rams} Ramme{(rams == 1 ? "" : "n")}");
        if (towers > 0) parts.Add($"{towers} {(towers == 1 ? "Turm" : "Türme")}");
        if (breakers > 0) parts.Add($"{breakers} Brecher");
        if (grapplers > 0) parts.Add($"{grapplers} Kletterer");
        if (powder > 0) parts.Add($"{powder} Pulverläufer");
        return string.Join(" · ", parts);
    }

    private List<FlankDir> PickTrenchFlanks(int count, FlankDir? forced)
    {
        if (forced.HasValue)
            return new List<FlankDir> { forced.Value };
        var pool = new List<FlankDir> { FlankDir.North, FlankDir.East, FlankDir.South, FlankDir.West };
        var picked = new List<FlankDir>(count);
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            int idx = rng.Next(pool.Count);
            picked.Add(pool[idx]);
            pool.RemoveAt(idx);
        }
        return picked;
    }

    private ApproachTrench BuildApproachTrench(FlankDir flank, int cycle, bool isLead, TrenchBossKind boss, SiegeTerrain terrain)
    {
        var u = SiegeTerrain.FlankUnit(flank);
        var t = new Vector2d(-u.y, u.x);
        double startR = SiegeTerrain.CommanderCampRadius;
        double endR = MoatAssaultRadius - 2.0; // 196 m outer moat lip
        double lateralBias = (rng.NextDouble() - 0.5) * 16.0;
        var segs = new List<Vector2d>(MaxTrenchSegments + 1);

        for (int s = 0; s <= MaxTrenchSegments; s++)
        {
            double f = s / (double)MaxTrenchSegments;
            double r = startR + (endR - startR) * f;
            double zig = (s == 0 || s == MaxTrenchSegments) ? 0.0 : ((s % 2 == 0 ? 1.0 : -1.0) * (18.0 + rng.NextDouble() * 10.0));
            var pt = u * r + t * (lateralBias * (1.0 - f) + zig);
            // Keep sap paths outside NW/SE reservoir basins.
            double sideSign = Math.Sign(zig == 0.0 ? 1.0 : zig);
            for (int attempt = 0; attempt < 3 && terrain.InReservoir(pt.x, pt.y); attempt++)
                pt -= t * sideSign * 36.0;
            segs.Add(pt);
        }

        var planned = BuildPlannedUnits(cycle, isLead);
        return new ApproachTrench
        {
            Id = nextTrenchId++,
            Flank = flank,
            OriginXY = segs[0],
            HeadXY = segs[0],
            Segments = segs,
            CompletedSegments = 0,
            SegmentProgress = 0.0,
            BossKind = isLead ? boss : TrenchBossKind.None,
            PlannedUnits = planned
        };
    }

    private EnemyKind[] BuildPlannedUnits(int cycle, bool isLead)
    {
        var list = new List<EnemyKind>();
        int earthTier = GetSynergyTier(SiegeTag.Earthworks);
        double earthUnitPenalty = earthTier >= 4 ? 0.92 : 1.0;
        int scale = Math.Max(1, cycle);

        int raiders = (int)Math.Round((isLead ? 12 + scale * 4 : 7 + scale * 3) * nextAssaultIntensity * earthUnitPenalty);
        int sappers = (int)Math.Round((isLead ? 4 + scale : 3 + scale / 2) * nextAssaultIntensity * earthUnitPenalty);
        int shields = cycle >= 2 ? (int)Math.Round((isLead ? 3 + scale / 2 : 2) * earthUnitPenalty) : (isLead ? 1 : 0);
        int powder = cycle >= 2 ? (isLead ? 2 : 1) : 0;
        int grapplers = cycle >= 2 ? (isLead ? 2 + scale / 3 : 1) : 0;
        int shamans = cycle >= 2 && isLead ? 1 : 0;
        int rams = isLead ? Math.Min(4, 1 + cycle / 2) : 0;
        int towers = cycle >= 2 && isLead ? Math.Min(2, 1 + cycle / 4) : 0;
        int breakers = cycle >= 3 && isLead ? (cycle >= 5 ? 2 : 1) : 0;

        // Adaptive Attacker: counter previous assault's dominant (>60%) kill source
        switch (nextAdaptiveCounterSource)
        {
            case "archer":
                shields += isLead ? 4 : 2;
                break;
            case "fire":
                breakers += isLead ? 2 : 1;
                if (isLead) rams += 1;
                break;
            case "water":
                sappers += isLead ? 3 : 2;
                grapplers += isLead ? 2 : 1;
                break;
            case "crush":
                raiders += isLead ? 4 : 2;
                powder += isLead ? 2 : 1;
                break;
        }

        for (int i = 0; i < raiders; i++) list.Add(EnemyKind.Raider);
        for (int i = 0; i < sappers; i++) list.Add(EnemyKind.Sapper);
        for (int i = 0; i < shields; i++) list.Add(EnemyKind.ShieldBearer);
        for (int i = 0; i < powder; i++) list.Add(EnemyKind.PowderRunner);
        for (int i = 0; i < grapplers; i++) list.Add(EnemyKind.Grappler);
        for (int i = 0; i < shamans; i++) list.Add(EnemyKind.WarShaman);
        for (int i = 0; i < rams; i++) list.Add(EnemyKind.BatteringRam);
        for (int i = 0; i < towers; i++) list.Add(EnemyKind.SiegeTower);
        for (int i = 0; i < breakers; i++) list.Add(EnemyKind.Breaker);

        return list.ToArray();
    }

    public void AdjustEnemyResolve(double delta)
    {
        EnemyResolve = Math.Clamp(EnemyResolve + delta, 0.0, 100.0);
    }

    public void AdjustGarrisonMorale(double delta)
    {
        GarrisonMorale = Math.Clamp(GarrisonMorale + delta, 0.0, 100.0);
    }

    public void AddGold(int amount)
    {
        Gold = Math.Max(0, Gold + amount);
    }

    public void Step(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
        if (Phase is SiegeWorksPhase.Victory or SiegeWorksPhase.Defeat or SiegeWorksPhase.Parley or SiegeWorksPhase.Crisis)
            return;

        double clampedDt = Math.Clamp(dt, 0.0, 0.1);
        ApplyPassiveModifiers(sim);

        if (Phase == SiegeWorksPhase.Digging)
        {
            StepDigging(clampedDt, sim, events);
            return;
        }

        if (Phase == SiegeWorksPhase.Assault)
        {
            StepAssaultEffects(clampedDt, sim, events);
        }
    }

    /// <summary>
    /// Updates Resolve, Morale, and Crisis state for significant enemy-caused wall damage only.
    /// Friendly/Commander tower traps (<see cref="WallImpactResult.IsPlayerTriggered"/>) never penalize morale or trigger crises.
    /// </summary>
    public void ObserveWallImpact(WallImpactResult result, SiegeSimulation? sim = null, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Assault || result.IsPlayerTriggered)
            return;

        bool breachTriggered = false;
        bool collapseTriggered = false;

        if (result.BreachedVolume >= 25.0 && assaultEnemyBreaches < MaxEnemyWallEventsPerAssault)
        {
            assaultEnemyBreaches++;
            TotalBreachesObserved++;
            int resolveGain = Math.Min(2, Math.Max(0, MaxBreachResolveGainPerAssault - assaultBreachResolveGain));
            assaultBreachResolveGain += resolveGain;
            AdjustEnemyResolve(resolveGain);
            double moraleLoss = (GetSynergyTier(SiegeTag.Stone) >= 6 || ownedCards.Any(c => c.Id == "ashlar_bonds")) ? 1.2 : 2.5;
            AdjustGarrisonMorale(-moraleLoss);
            breachTriggered = true;
        }

        if (result.CollapsedCount > 0 && assaultEnemyCollapses < 1)
        {
            assaultEnemyCollapses++;
            TotalTowersCollapsedObserved++;
            AdjustEnemyResolve(2.0);
            AdjustGarrisonMorale(-4.0);
            collapseTriggered = true;
        }

        if (!CrisisTriggeredThisAssault)
        {
            if (collapseTriggered)
                TriggerCrisis(CreateCrisis(SiegeCrisisKind.TowerCollapse, result.HitPoint.xy), sim, events);
            else if (breachTriggered)
                TriggerCrisis(CreateCrisis(SiegeCrisisKind.WallBreach, result.HitPoint.xy), sim, events);
        }
    }

    public SiegeCrisisState CreateCrisis(SiegeCrisisKind kind, Vector2d focusXY, int targetLtIndex = -1) => kind switch
    {
        SiegeCrisisKind.WallBreach => new SiegeCrisisState
        {
            Kind = kind,
            FocusXY = focusXY,
            Title = "Mauerbresche!",
            Description = "Der Feind hat eine gefährliche Lücke in den Außenring geschlagen. Wähle sofort einen Befehl:",
            OrderATitle = "Bresche stopfen",
            OrderADesc = "Maurer sichern den Bergfried (+6 Bergfried-HP, +25 Stein). Schützen ziehen sich kurz zurück.",
            OrderBTitle = "Todeszone",
            OrderBDesc = "Pechsalve auf die Bresche und erhöhtes Bogenfeuer auf den Durchbruch."
        },
        SiegeCrisisKind.TowerCollapse => new SiegeCrisisState
        {
            Kind = kind,
            FocusXY = focusXY,
            Title = "Turmeinsturz!",
            Description = "Ein Wehrturm stürzt unter dem Beschuss ein. Wie reagiert die Garnison?",
            OrderATitle = "Garnison retten",
            OrderADesc = "Bergungstrupp sammelt 2 Wächter und stützt die Moral.",
            OrderBTitle = "Trümmerfalle",
            OrderBDesc = "Fallendes Mauerwerk wird gezielt auf anstürmende Feinde gelenkt."
        },
        SiegeCrisisKind.EnemiesAtGate => new SiegeCrisisState
        {
            Kind = kind,
            FocusXY = focusXY,
            Title = "Feinde am Tor!",
            Description = "Erste Stoßtrupps drängen unmittelbar bis zum inneren Torbereich vor.",
            OrderATitle = "Ausfall am Tor",
            OrderADesc = "Gewagter Feuer-Ausfall trifft Feinde am Tor und senkt den Feindwillen deutlich.",
            OrderBTitle = "Fallgatter senken",
            OrderBDesc = "Sichere Abwehr: Feinde werden zurückgedrängt, Schützen kurz im Schussfeld gehemmt."
        },
        _ => CreateLieutenantDangerCrisis(focusXY, targetLtIndex)
    };

    private SiegeCrisisState CreateLieutenantDangerCrisis(Vector2d focusXY, int targetLtIndex)
    {
        int resolvedIdx = targetLtIndex >= 0 ? targetLtIndex : FindEndangeredLieutenantIndex();
        return new SiegeCrisisState
        {
            Kind = SiegeCrisisKind.LieutenantInDanger,
            FocusXY = focusXY,
            TargetLieutenantIndex = resolvedIdx,
            Title = "Anführer in Gefahr!",
            Description = resolvedIdx >= 0 && resolvedIdx < Lieutenants.Count
                ? $"{Lieutenants[resolvedIdx].Name} wird im Hof hart bedrängt!"
                : "Einer eurer Offiziere wird im Hof hart bedrängt!",
            OrderATitle = "Rückzug decken",
            OrderADesc = "Rettet den Offizier sicher und schützt die Moral mit Entsatzwächtern.",
            OrderBTitle = "Linie halten",
            OrderBDesc = "Offizier gewinnt +40 XP und schwächt den Feindwillen — Risiko der Gefangennahme."
        };
    }

    private int FindEndangeredLieutenantIndex()
    {
        for (int i = 0; i < Lieutenants.Count; i++)
            if (Lieutenants[i].Alive && !Lieutenants[i].Captured)
                return i;
        return -1;
    }

    private void TriggerCrisis(SiegeCrisisState crisis, SiegeSimulation? sim, SiegeStepEvents? events)
    {
        if (CrisisTriggeredThisAssault) return;
        CrisisTriggeredThisAssault = true;
        ActiveCrisis = crisis;
        Phase = SiegeWorksPhase.Crisis;
        events?.Toasts.Add($"Krise: {crisis.Title}");

        if (sim != null && (CrisisAutoResolve || sim.AutoDecideAll))
        {
            bool chooseA = sim.ChooseCrisisOrderViaPolicy(crisis);
            ApplyCrisisOrder(chooseA, sim, events);
        }
    }

    public void AutoResolveActiveCrisis(SiegeSimulation sim, ISiegeWorksPolicy? policy, Random policyRng, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Crisis) return;
        if (ActiveCrisis == null)
        {
            Phase = SiegeWorksPhase.Assault;
            return;
        }
        bool chooseA = policy?.ChooseCrisisOrder(sim, this, ActiveCrisis, policyRng) ?? true;
        ApplyCrisisOrder(chooseA, sim, events);
    }

    public bool ApplyCrisisOrder(bool chooseOrderA, SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Crisis || ActiveCrisis == null)
            return false;

        var crisis = ActiveCrisis;
        crisis.ChosenOrderA = chooseOrderA;
        crisis.Resolved = true;
        CrisesResolvedCount++;
        bool moraleReward = true;

        var focus3 = new Vector3d(crisis.FocusXY.x, crisis.FocusXY.y, sim.Terrain.SampleHeight(crisis.FocusXY.x, crisis.FocusXY.y));

        switch (crisis.Kind)
        {
            case SiegeCrisisKind.WallBreach:
                if (chooseOrderA)
                {
                    sim.Waves.KeepHp = Math.Min(sim.Waves.KeepMaxHp, sim.Waves.KeepHp + 6.0);
                    sim.Waves.StoneBudget += 25.0;
                    crisisArcherPenaltyActive = true;
                    crisis.OutcomeSummary = "Bresche gestopft: +6 Bergfried-HP, +25 Stein, Schützen für diesen Sturm zurückgezogen.";
                }
                else
                {
                    int hit = sim.Waves.ApplyFireDamageInRadius(crisis.FocusXY, 30.0, 55.0 + FirePower * 30.0, events);
                    crisisArcherFocusActive = true;
                    crisis.OutcomeSummary = $"Todeszone gezündet: {hit} Feinde im Feuer, Bogenfokus für diesen Sturm erhöht.";
                }
                break;

            case SiegeCrisisKind.TowerCollapse:
                if (chooseOrderA)
                {
                    int spawned = 0;
                    for (int i = 0; i < 2; i++)
                    {
                        if (sim.Waves.AliveDefenderCount >= 20) break;
                        var sp = crisis.FocusXY + new Vector2d(i == 0 ? -5.0 : 5.0, 0.0);
                        sp = sp.Length > sim.Terrain.ActiveOuterRadius - 12.0 ? sp.Normalized * (sim.Terrain.ActiveOuterRadius - 16.0) : sp;
                        sim.Waves.SpawnOrRallyDefender(new Vector3d(sp.x, sp.y, sim.Terrain.SampleHeight(sp.x, sp.y)), sim.Terrain);
                        spawned++;
                    }
                    AdjustGarrisonMorale(2.0);
                    crisis.OutcomeSummary = spawned > 0
                        ? $"Garnison gerettet: {spawned} Wächter gesammelt, Moral gefestigt."
                        : "Garnison gerettet: Garnison voll, Moral gefestigt.";
                }
                else
                {
                    int crushed = sim.Waves.ApplyCollapseCrush(focus3, 28.0, events);
                    events?.CrushImpacts.Add(focus3);
                    crisis.OutcomeSummary = $"Trümmerfalle ausgelöst: {crushed} Feinde von Geröll getroffen.";
                }
                break;

            case SiegeCrisisKind.EnemiesAtGate:
                if (chooseOrderA)
                {
                    int hit = sim.Waves.ApplyFireDamageInRadius(crisis.FocusXY, 32.0, 65.0 + FirePower * 25.0, events);
                    double drop = hit > 0 ? 4.0 : 1.5;
                    AdjustEnemyResolve(-drop);
                    crisis.OutcomeSummary = $"Ausfall am Tor: {hit} Feinde getroffen, Feindwille −{drop:0.#}.";
                }
                else
                {
                    int pushed = 0;
                    double maxCoord = sim.Terrain.WorldHalfExtent - 20.0;
                    for (int i = 0; i < sim.Waves.Enemies.Count; i++)
                    {
                        var e = sim.Waves.Enemies[i];
                        if (!e.Alive) continue;
                        if (e.Pos.xy.Distance(crisis.FocusXY) > 34.0) continue;
                        var dir = e.Pos.xy.LengthSquared > 1e-4 ? e.Pos.xy.Normalized : new Vector2d(0.0, 1.0);
                        var bestPos = e.Pos.xy;
                        bool moved = false;
                        for (double dist = 2.0; dist <= 18.0; dist += 2.0)
                        {
                            var cand = new Vector2d(
                                Math.Clamp(e.Pos.x + dir.x * dist, -maxCoord, maxCoord),
                                Math.Clamp(e.Pos.y + dir.y * dist, -maxCoord, maxCoord));
                            if (sim.Nav.IsBlockedAt(cand.x, cand.y) || sim.Terrain.InReservoir(cand.x, cand.y))
                                break;
                            bestPos = cand;
                            moved = true;
                        }
                        if (moved)
                        {
                            e.Pos = new Vector3d(bestPos.x, bestPos.y, sim.Terrain.SampleHeight(bestPos.x, bestPos.y));
                            pushed++;
                        }
                    }
                    crisisArcherPenaltyActive = true;
                    crisis.OutcomeSummary = $"Fallgatter gesenkt: {pushed} Feinde zurückgedrängt.";
                }
                break;

            case SiegeCrisisKind.LieutenantInDanger:
                int ltIdx = crisis.TargetLieutenantIndex >= 0 ? crisis.TargetLieutenantIndex : FindEndangeredLieutenantIndex();
                var lt = ltIdx >= 0 && ltIdx < Lieutenants.Count ? Lieutenants[ltIdx] : null;
                if (chooseOrderA)
                {
                    int spawned = 0;
                    if (sim.Waves.AliveDefenderCount < 20)
                    {
                        var sp = new Vector2d(0.0, Math.Max(18.0, sim.Terrain.ActiveInnerRadius - 10.0));
                        sim.Waves.SpawnOrRallyDefender(new Vector3d(sp.x, sp.y, sim.Terrain.SampleHeight(sp.x, sp.y)), sim.Terrain);
                        spawned = 1;
                    }
                    string guardNote = spawned > 0 ? "+1 Wächter" : "Garnison voll";
                    crisis.OutcomeSummary = lt != null
                        ? $"{lt.Name} sicher zurückgedeckt ({guardNote})."
                        : $"Rückzug erfolgreich gedeckt ({guardNote}).";
                }
                else
                {
                    if (lt != null)
                    {
                        bool leveled = lt.AddXp(40);
                        AdjustEnemyResolve(-2.5);
                        if (rng.NextDouble() < 0.35)
                        {
                            lt.Captured = true;
                            moraleReward = false;
                            AdjustGarrisonMorale(-2.0);
                            Chronicle.Add($"{lt.Name} hielt die Linie tapfer, geriet jedoch in feindliche Gefangenschaft.");
                            crisis.OutcomeSummary = $"{lt.Name} hielt stand (+40 XP), geriet aber in Gefangenschaft!";
                        }
                        else
                        {
                            crisis.OutcomeSummary = $"{lt.Name} hielt die Linie (+40 XP{(leveled ? ", Stufenaufstieg!" : "")}), Feindwille −2,5.";
                        }
                    }
                    else
                    {
                        AdjustEnemyResolve(-2.0);
                        crisis.OutcomeSummary = "Linie gehalten, Feindwille −2.";
                    }
                }
                break;
        }

        if (moraleReward)
            AdjustGarrisonMorale(5.0);

        string orderLabel = chooseOrderA ? crisis.OrderATitle : crisis.OrderBTitle;
        Chronicle.Add($"In der Krise „{crisis.Title}“ befahl die Führung: {orderLabel}.");
        events?.Toasts.Add($"{orderLabel}: {crisis.OutcomeSummary}");

        ActiveCrisis = null;
        ApplyPassiveModifiers(sim);

        if (GarrisonMorale <= 0.0)
        {
            Phase = SiegeWorksPhase.Defeat;
            sim.Waves.ForcePhase(SiegePhase.Defeat);
            Chronicle.Add("Die gebrochene Moral zwang die Garnison schließlich zur Aufgabe.");
            return true;
        }

        if (EnemyResolve <= 0.0)
        {
            Phase = SiegeWorksPhase.Victory;
            sim.Waves.ForcePhase(SiegePhase.Victory);
            Chronicle.Add("Die entschlossene Gegenwehr brach den letzten Willen des Feindes.");
            return true;
        }

        Phase = SiegeWorksPhase.Assault;
        return true;
    }

    public void PostBattleStep(SiegeSimulation sim, SiegeStepEvents events)
    {
        if (Phase != SiegeWorksPhase.Assault) return;

        int lostNow = sim.Waves.DistrictsLost;
        if (lostNow > lastSeenDistrictsLost)
        {
            int delta = lostNow - lastSeenDistrictsLost;
            lastSeenDistrictsLost = lostNow;
            AdjustGarrisonMorale(-delta * 2.0);
        }

        if (sim.Waves.KeepHp > lastSeenKeepHp)
            lastSeenKeepHp = sim.Waves.KeepHp;

        if (sim.Waves.KeepHp < lastSeenKeepHp - 10.0)
        {
            double drop = lastSeenKeepHp - sim.Waves.KeepHp;
            int chunks = (int)(drop / 10.0);
            lastSeenKeepHp -= chunks * 10.0;
            AdjustGarrisonMorale(-chunks * 4.0);
        }

        if (sim.Waves.Phase == SiegePhase.Defeat || sim.Waves.KeepHp <= 0.0 || GarrisonMorale <= 0.0)
        {
            UpdateDamageBreakdowns(sim.Waves);
            Phase = SiegeWorksPhase.Defeat;
            if (GarrisonMorale <= 0.0)
            {
                sim.Waves.ForcePhase(SiegePhase.Defeat);
                events.Toasts.Add("Moral gebrochen! Die Garnison ergibt sich.");
                Chronicle.Add("Die gebrochene Moral zwang die Garnison schließlich zur Aufgabe.");
            }
            else
            {
                Chronicle.Add("Der Bergfried fiel im Ansturm der Belagerer.");
            }
            return;
        }

        // Check non-wall crisis triggers (EnemiesAtGate or LieutenantInDanger) at most once per assault
        if (!CrisisTriggeredThisAssault && sim.Waves.AliveEnemyCount > 0)
        {
            int ltIdx = FindEndangeredLieutenantIndex();
            bool innerDanger = sim.Waves.AliveDefenderCount <= 4 || sim.Waves.KeepHp < 60.0;
            double gateR = sim.Terrain.ActiveOuterRadius - 8.0;
            double innerR = sim.Terrain.ActiveInnerRadius + 10.0;

            for (int i = 0; i < sim.Waves.Enemies.Count; i++)
            {
                var e = sim.Waves.Enemies[i];
                if (!e.Alive) continue;
                double d = e.Pos.xy.Length;
                if (ltIdx >= 0 && (d <= innerR || (d <= gateR && innerDanger)))
                {
                    TriggerCrisis(CreateCrisis(SiegeCrisisKind.LieutenantInDanger, e.Pos.xy, ltIdx), sim, events);
                    if (Phase == SiegeWorksPhase.Crisis) return;
                    break;
                }
                if (d <= gateR)
                {
                    TriggerCrisis(CreateCrisis(SiegeCrisisKind.EnemiesAtGate, e.Pos.xy), sim, events);
                    if (Phase == SiegeWorksPhase.Crisis) return;
                    break;
                }
            }
        }

        if (sim.Waves.Phase == SiegePhase.Build && sim.Waves.AliveEnemyCount == 0)
        {
            OnAssaultRepelled(sim, events);
        }
    }

    private void UpdateDamageBreakdowns(SiegeWaveDirector waves)
    {
        var current = AssaultDamageBreakdown.FromWaves(waves);
        LastAssaultBreakdown = AssaultDamageBreakdown.Delta(current, assaultBaselineBreakdown);
        CumulativeBreakdown = current;
    }

    private static bool IsFloodedAt(SiegeSimulation sim, Vector2d pt)
    {
        double depth = sim.Water.SampleDepth(pt.x, pt.y);
        return depth > FloodDepthThreshold && (sim.NwDamBreached || sim.SeDamBreached);
    }

    /// <summary>
    /// Player/policy action: diverts reservoir water into an active approach trench once Water synergy &gt;= 2.
    /// Always drains the matching side's reservoir (min 35% charge) and stops the trench honestly.
    /// </summary>
    public bool TryDivertSluiceToTrench(int trenchId, SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Digging) return false;
        int waterCount = GetTagCount(SiegeTag.Water);
        if (waterCount < 2) return false;
        int maxDiverts = waterCount >= 4 ? 2 : 1;
        if (divertsUsedThisCycle >= maxDiverts) return false;

        var tr = Trenches.FirstOrDefault(t => t.Id == trenchId && t.Active && !t.DivertedThisCycle);
        if (tr == null || tr.HeadXY.Length > 285.0) return false;

        bool nw = tr.Flank is FlankDir.North or FlankDir.West;
        if (!sim.Water.TryDrainReservoirFraction(nw, minCharge: 0.35, drainFraction: 0.25))
            return false;

        tr.DivertedThisCycle = true;
        divertsUsedThisCycle++;
        sim.Water.AddDepthInRadius(tr.HeadXY, 22.0, 1.4);
        if (events != null) events.TerrainChanged = true;
        StopTrench(tr, flooded: true, collapsed: false, sim, events ?? new SiegeStepEvents(), resealDams: false);
        return true;
    }

    /// <summary>Explicit counter-work during Digging: surges water onto a trench head and reseals dams cleanly.</summary>
    public bool TryCounterWorkFlood(int trenchId, SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Digging || Gold < CounterWorkFloodCost) return false;
        var tr = Trenches.FirstOrDefault(t => t.Id == trenchId && t.Active);
        if (tr == null || tr.HeadXY.Length > CounterWorkMaxRange) return false;

        bool nw = tr.Flank is FlankDir.North or FlankDir.West;
        if (!sim.Water.TryDrainReservoirFraction(nw, 0.30, 0.20)) return false;

        Gold -= CounterWorkFloodCost;
        CounterWorksUsedCount++;
        bool wasBreached = nw ? sim.NwDamBreached : sim.SeDamBreached;
        if (!wasBreached)
        {
            if (nw) sim.BreachDam();
            else sim.BreachMiddleDam();
        }
        sim.Water.AddDepthInRadius(tr.HeadXY, 26.0, 2.0);
        if (events != null) events.TerrainChanged = true;

        bool flooded = IsFloodedAt(sim, tr.HeadXY) || sim.Water.SampleDepth(tr.HeadXY.x, tr.HeadXY.y) > FloodDepthThreshold;
        if (flooded)
        {
            double appliedLoss = StopTrench(tr, flooded: true, collapsed: false, sim, events, resealDams: false);
            if (HasTrenchMoatSynergy)
            {
                events?.Toasts.Add(appliedLoss > 0.0
                    ? $"Graben-Burggraben aktiv! Feindwille −{appliedLoss:0.#} (dauerhafter Graben)."
                    : "Graben-Burggraben aktiv! Dauerhafter Graben angelegt.");
            }
        }
        // Cleanly reseal dam back to closed state
        if (!wasBreached)
            sim.ResealDam(nw, events);
        CheckImmediateDiggingEnd(sim, events);
        return true;
    }

    /// <summary>Explicit counter-work during Digging: collapses a trench segment (50% off with Earthworks ≥ 2).</summary>
    public bool TryCounterWorkMine(int trenchId, SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        int cost = GetCounterWorkMineCost();
        if (Phase != SiegeWorksPhase.Digging || Gold < cost) return false;
        var tr = Trenches.FirstOrDefault(t => t.Id == trenchId && t.Active);
        if (tr == null || tr.HeadXY.Length > CounterWorkMaxRange) return false;

        Gold -= cost;
        CounterWorksUsedCount++;
        sim.Terrain.CarveTrenchSegment(tr.HeadXY, tr.HeadXY + SiegeTerrain.FlankUnit(tr.Flank) * 8.0, width: 8.5, depth: 3.4);
        sim.Terrain.AddRubbleMound(tr.HeadXY, radius: 10.0, volume: 90.0);
        if (events != null) events.TerrainChanged = true;
        StopTrench(tr, flooded: false, collapsed: true, sim, events);
        CheckImmediateDiggingEnd(sim, events);
        return true;
    }

    /// <summary>Explicit counter-work during Digging: burns trench head and destroys any boss siege engine under construction.</summary>
    public bool TryCounterWorkSortie(int trenchId, SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Digging || Gold < CounterWorkSortieCost) return false;
        var tr = Trenches.FirstOrDefault(t => t.Id == trenchId && t.Active);
        if (tr == null || tr.HeadXY.Length > CounterWorkMaxRange) return false;

        Gold -= CounterWorkSortieCost;
        CounterWorksUsedCount++;
        AdjustGarrisonMorale(-2.0); // Sortie risk cost

        tr.Active = false;
        tr.StoppedByCounterWork = true;
        TrenchesStoppedByCounterWork++;

        if (tr.BossKind != TrenchBossKind.None && !tr.BossDestroyed)
        {
            string bossName = BossLabelDe(tr.BossKind);
            tr.BossDestroyed = true;
            tr.BossKind = TrenchBossKind.None;
            BossesDestroyedEarlyCount++;
            AdjustEnemyResolve(-10.0);
            Chronicle.Add($"Ein kühner Ausfall zerstörte die {bossName} noch im Graben ({SiegeCommander.FlankShort(tr.Flank)}).");
            events?.Toasts.Add($"Ausfall erfolgreich! {bossName} zerstört · Feindwille −10");
        }
        else
        {
            double drop = Math.Min(3.0, Math.Max(0.0, (GetSynergyTier(SiegeTag.Earthworks) >= 6 ? 8.0 : 6.0) - cycleTrenchResolveLoss));
            cycleTrenchResolveLoss += drop;
            AdjustEnemyResolve(-drop);
            string resolveNote = drop > 0.0 ? $" · Feindwille −{drop:0.#}" : string.Empty;
            events?.Toasts.Add($"Ausfall brennt Graben ({SiegeCommander.FlankShort(tr.Flank)}) nieder!{resolveNote}");
        }
        CheckImmediateDiggingEnd(sim, events);
        return true;
    }

    private void CheckImmediateDiggingEnd(SiegeSimulation sim, SiegeStepEvents? events)
    {
        if (GarrisonMorale <= 0.0)
        {
            Phase = SiegeWorksPhase.Defeat;
            sim.Waves.ForcePhase(SiegePhase.Defeat);
            events?.Toasts.Add("Moral gebrochen! Die Garnison ergibt sich.");
            Chronicle.Add("Die gebrochene Moral zwang die Garnison schließlich zur Aufgabe.");
        }
        else if (EnemyResolve <= 0.0)
        {
            Phase = SiegeWorksPhase.Victory;
            sim.Waves.ForcePhase(SiegePhase.Victory);
            events?.Toasts.Add("Sieg! Der Belagerer bricht die Schanzarbeiten ab und zieht sich zurück.");
            Chronicle.Add("Die entschlossene Gegenwehr brach den letzten Willen des Feindes.");
        }
    }

    private void MaintainPersistentMoats(double dt, SiegeSimulation sim)
    {
        if (!HasTrenchMoatSynergy || persistentMoatSites.Count == 0) return;
        trenchMoatRefreshTimer -= dt;
        if (trenchMoatRefreshTimer > 0.0) return;
        trenchMoatRefreshTimer = 2.5;
        for (int i = 0; i < persistentMoatSites.Count; i++)
        {
            var site = persistentMoatSites[i];
            if (sim.Water.SampleDepth(site.PosXY.x, site.PosXY.y) < 1.0
                && sim.Water.TryDrainReservoirFraction(site.IsNorthwest, minCharge: 0.20, drainFraction: 0.04))
            {
                sim.Water.AddDepthInRadius(site.PosXY, 16.0, 0.9);
            }
        }
    }

    private void StepDigging(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
        // Maintain persistent flooded moat sites across cycles backed by the matching reservoir
        MaintainPersistentMoats(dt, sim);

        double earthSlow = GetSynergyTier(SiegeTag.Earthworks) >= 2 ? 0.78 : 1.0;
        earthSlow *= Math.Max(0.55, 1.0 - EarthworksPower * 0.25);

        int activeCount = 0;
        bool assaultTriggered = false;
        bool resealNw = false;
        bool resealSe = false;

        foreach (var tr in Trenches)
        {
            if (!tr.Active) continue;
            activeCount++;

            // 1. Check physical water depth at trench head (only breached-dam / deep flood stops sappers)
            if (IsFloodedAt(sim, tr.HeadXY))
            {
                StopTrench(tr, flooded: true, collapsed: false, sim, events, resealDams: false);
                if (tr.Flank is FlankDir.North or FlankDir.West) resealNw = true;
                else resealSe = true;
                activeCount--;
                continue;
            }

            // 2. Check Foreland Redoubt Path A (Counter-Mine) when trench enters outer approach band
            if (TryTriggerForelandCounterMine(tr, sim, events))
            {
                activeCount--;
                continue;
            }

            // 3. Check Sluice Works Path B (Storm Sluice) auto-flush when trench passes R <= 285 m
            if (TryTriggerStormSluiceFlush(tr, sim, events))
            {
                activeCount--;
                continue;
            }

            // 4. Advance current sap segment physically based on ground elevation/hardness
            if (tr.CompletedSegments >= tr.Segments.Count - 1)
            {
                tr.ReachedWall = true;
                assaultTriggered = true;
                break;
            }

            var from = tr.Segments[tr.CompletedSegments];
            var to = tr.Segments[tr.CompletedSegments + 1];
            double groundZ = sim.Terrain.SampleHeight(tr.HeadXY.x, tr.HeadXY.y);
            double groundFactor = groundZ > 11.0 ? 0.65 : groundZ > 7.5 ? 0.85 : 1.05;
            double rate = BaseSegmentDigRate * groundFactor * tributeSlowFactor * earthSlow;
            tr.SegmentProgress += rate * dt;

            double segT = Math.Min(1.0, tr.SegmentProgress);
            tr.HeadXY = Vector2d.Lerp(from, to, segT);

            if (tr.SegmentProgress >= 1.0)
            {
                tr.SegmentProgress = 0.0;
                tr.CompletedSegments++;
                double vol = sim.Terrain.CarveTrenchSegment(from, to, TrenchDigWidth, TrenchDigDepth);
                TrenchSegmentsCarved++;
                TrenchVolumeCarved += vol;
                events.TerrainChanged = true;

                if (tr.HeadXY.Length <= MoatAssaultRadius || tr.CompletedSegments >= tr.Segments.Count - 1)
                {
                    tr.ReachedWall = true;
                    assaultTriggered = true;
                    break;
                }
            }
        }

        if (resealNw && sim.NwDamBreached) sim.ToggleNorthwestDam(events);
        if (resealSe && sim.SeDamBreached) sim.ToggleSoutheastDam(events);

        if (EnemyResolve <= 0.0)
        {
            Phase = SiegeWorksPhase.Victory;
            sim.Waves.ForcePhase(SiegePhase.Victory);
            events.Toasts.Add("Sieg! Der Belagerer bricht die Schanzarbeiten ab und zieht sich zurück.");
            Chronicle.Add("Die gestoppten Gräben zwangen den Feind schließlich zum Rückzug.");
            return;
        }

        if (assaultTriggered)
        {
            LaunchAssaultFromTrenches(sim, events);
            return;
        }

        if (activeCount == 0)
        {
            // Prevent any stall by opening a fresh sap line on the driest flank (or triggering a desperate assault after 2 stopped cycles).
            consecutiveStoppedCycles++;
            if (consecutiveStoppedCycles >= 2)
            {
                var dryFlank = FindDriestFlank(sim);
                var fresh = BuildApproachTrench(dryFlank, AssaultsRepelled + 1, isLead: true, TrenchBossKind.None, sim.Terrain);
                for (int si = 0; si < fresh.Segments.Count - 2; si++)
                {
                    double vol = sim.Terrain.CarveTrenchSegment(fresh.Segments[si], fresh.Segments[si + 1], TrenchDigWidth, TrenchDigDepth);
                    TrenchSegmentsCarved++;
                    TrenchVolumeCarved += vol;
                }
                events.TerrainChanged = true;
                fresh.HeadXY = fresh.Segments[^2];
                fresh.CompletedSegments = fresh.Segments.Count - 2;
                Trenches.Add(fresh);
                TotalTrenchesOpened++;
                events.Toasts.Add("Feind wagt verzweifelten Sturmangriff nach gestoppten Gräben!");
                LaunchAssaultFromTrenches(sim, events);
            }
            else
            {
                var dryFlank = FindDriestFlank(sim);
                var fresh = BuildApproachTrench(dryFlank, AssaultsRepelled + 1, isLead: true, TrenchBossKind.None, sim.Terrain);
                Trenches.Add(fresh);
                TotalTrenchesOpened++;
                events.Toasts.Add($"Feind weicht auf die {SiegeCommander.FlankShort(dryFlank)}-Flanke aus!");
            }
        }
    }

    private double StopTrench(ApproachTrench tr, bool flooded, bool collapsed, SiegeSimulation sim, SiegeStepEvents? events, bool resealDams = true)
    {
        tr.Active = false;
        tr.Flooded = flooded;
        tr.Collapsed = collapsed;
        tr.StoppedByCounterWork = true;
        TrenchesStoppedByCounterWork++;

        double cycleCap = GetSynergyTier(SiegeTag.Earthworks) >= 6 ? 8.0 : 6.0;
        double rawLoss = 3.0 + (GetSynergyTier(SiegeTag.Earthworks) >= 6 ? 1.5 : 0.0);
        if (flooded && WaterPower > 0.0)
            rawLoss += WaterPower * 1.0;
        if (flooded && HasTrenchMoatSynergy)
        {
            tr.PersistentMoat = true;
            if (persistentMoatSites.Count < 6 && !persistentMoatSites.Any(s => s.PosXY.Distance(tr.HeadXY) < 18.0))
                persistentMoatSites.Add((tr.HeadXY, tr.Flank is FlankDir.North or FlankDir.West));
            rawLoss += 2.5;
            cycleCap += 2.5;
        }
        double resolveLoss = Math.Min(rawLoss, Math.Max(0.0, cycleCap - cycleTrenchResolveLoss));
        cycleTrenchResolveLoss += resolveLoss;
        AdjustEnemyResolve(-resolveLoss);
        AdjustGarrisonMorale(2.0);
        AddGold(8);

        if (flooded && resealDams)
        {
            if (tr.Flank is FlankDir.North or FlankDir.West && sim.NwDamBreached) sim.ToggleNorthwestDam(events);
            else if (tr.Flank is FlankDir.South or FlankDir.East && sim.SeDamBreached) sim.ToggleSoutheastDam(events);
        }

        string reason = flooded ? "geflutet" : "eingestürzt";
        events?.Toasts.Add($"Graben ({SiegeCommander.FlankShort(tr.Flank)}) {reason}! Feindwille -{resolveLoss:0} · +8 Gold");
        if (TrenchesStoppedByCounterWork <= 3)
            Chronicle.Add($"Der Annäherungsgraben an der {SiegeCommander.FlankShort(tr.Flank)}-Flanke wurde {reason}.");
        return resolveLoss;
    }

    private bool TryTriggerForelandCounterMine(ApproachTrench tr, SiegeSimulation sim, SiegeStepEvents events)
    {
        if (tr.HeadXY.Length > 290.0) return false;
        bool northHalf = tr.Flank is FlankDir.North or FlankDir.East;
        var redoubt = BuildSpots.FirstOrDefault(s =>
            s.Kind == BuildSpotKind.ForelandRedoubt &&
            s.ChosenPath == BuildSpotPath.PathA &&
            !s.UsedThisCycle &&
            ((s.Flank == FlankDir.North) == northHalf));
        if (redoubt == null) return false;

        redoubt.UsedThisCycle = true;
        sim.Terrain.CarveTrenchSegment(tr.HeadXY, tr.HeadXY + SiegeTerrain.FlankUnit(tr.Flank) * 8.0, width: 8.5, depth: 3.4);
        sim.Terrain.AddRubbleMound(tr.HeadXY, radius: 10.0, volume: 90.0);
        events.TerrainChanged = true;
        StopTrench(tr, flooded: false, collapsed: true, sim, events);
        return true;
    }

    private bool TryTriggerStormSluiceFlush(ApproachTrench tr, SiegeSimulation sim, SiegeStepEvents events)
    {
        if (tr.HeadXY.Length > 285.0) return false;
        bool westHalf = tr.Flank is FlankDir.North or FlankDir.West;
        var sluice = BuildSpots.FirstOrDefault(s =>
            s.Kind == BuildSpotKind.SluiceWorks &&
            s.ChosenPath == BuildSpotPath.PathB &&
            !s.UsedThisCycle &&
            ((s.Flank == FlankDir.West) == westHalf));
        if (sluice == null) return false;
        if (!sim.Water.TryDrainReservoirFraction(westHalf, minCharge: 0.35, drainFraction: 0.25))
            return false;

        sluice.UsedThisCycle = true;
        sim.Water.AddDepthInRadius(tr.HeadXY, 24.0, 1.8);
        events.TerrainChanged = true;
        events.Toasts.Add($"{sluice.Name}: Sturzflut lenkt Wasser in den Graben!");
        StopTrench(tr, flooded: true, collapsed: false, sim, events, resealDams: false);
        return true;
    }

    private FlankDir FindDriestFlank(SiegeSimulation sim)
    {
        FlankDir best = FlankDir.North;
        double minD = double.PositiveInfinity;
        foreach (FlankDir f in Enum.GetValues<FlankDir>())
        {
            var pt = SiegeTerrain.FlankUnit(f) * 260.0;
            double d = sim.Water.SampleDepth(pt.x, pt.y);
            if (d < minD)
            {
                minD = d;
                best = f;
            }
        }
        return best;
    }

    public void LaunchAssaultFromTrenches(SiegeSimulation sim, SiegeStepEvents events)
    {
        var groups = new List<(Vector2d HeadXY, FlankDir Flank, EnemyKind[] Units)>();
        bool spawnStragglers = consecutiveStoppedCycles == 0;
        bool engineerGeneralSpawned = false;

        foreach (var tr in Trenches)
        {
            var u = SiegeTerrain.FlankUnit(tr.Flank);
            if (tr.StoppedByCounterWork)
            {
                if (spawnStragglers)
                {
                    var stragglers = tr.PlannedUnits
                        .Where(k => k is EnemyKind.Raider or EnemyKind.Sapper)
                        .Take(4)
                        .ToArray();
                    if (stragglers.Length > 0)
                        groups.Add((u * 320.0, tr.Flank, stragglers));
                }
                continue;
            }

            var anchor = tr.HeadXY.Length < MoatAssaultRadius ? u * MoatAssaultRadius : tr.HeadXY;
            var units = tr.PlannedUnits;
            if (tr.BossKind != TrenchBossKind.None && !tr.BossDestroyed)
            {
                var bossUnit = tr.BossKind switch
                {
                    TrenchBossKind.GiantTrebuchet => EnemyKind.BossBreaker,
                    TrenchBossKind.WarElephant => EnemyKind.BossTitan,
                    TrenchBossKind.EngineerGeneral => EnemyKind.BossWarlord,
                    _ => EnemyKind.BossWarlord
                };
                units = units.Append(bossUnit).ToArray();
                if (tr.BossKind == TrenchBossKind.EngineerGeneral)
                    engineerGeneralSpawned = true;
            }
            groups.Add((anchor, tr.Flank, units));
        }

        if (groups.Count == 0)
        {
            var f = FindDriestFlank(sim);
            groups.Add((SiegeTerrain.FlankUnit(f) * 225.0, f, BuildPlannedUnits(AssaultsRepelled + 1, true)));
        }

        double hpMult = 0.98 + AssaultsRepelled * 0.11 + (nextAssaultIntensity - 1.0) * 0.5;
        double dmgMult = nextAssaultIntensity;
        int cats = Math.Clamp(1 + AssaultsRepelled / 2, 1, 3);

        // Reset per-assault tracking & crisis state
        assaultBreachResolveGain = 0;
        assaultEnemyBreaches = 0;
        assaultEnemyCollapses = 0;
        lastSeenDistrictsLost = sim.Waves.DistrictsLost;
        lastSeenKeepHp = sim.Waves.KeepHp;
        keepDamageAtAssaultStart = sim.Waves.KeepHp;
        tributeSlowFactor = 1.0;
        nextAssaultIntensity = 1.0;
        CrisisTriggeredThisAssault = false;
        ActiveCrisis = null;
        crisisArcherPenaltyActive = false;
        crisisArcherFocusActive = false;
        assaultBaselineBreakdown = AssaultDamageBreakdown.FromWaves(sim.Waves);
        AssaultsLaunched++;
        Phase = SiegeWorksPhase.Assault;

        // Foreland Redoubt Path B (Ausfalltor) spawns vanguard defenders at start of assault (never rallies interior guards out)
        foreach (var redoubt in BuildSpots.Where(s => s.Kind == BuildSpotKind.ForelandRedoubt && s.ChosenPath == BuildSpotPath.PathB))
        {
            if (sim.Waves.AliveDefenderCount >= 20) break;
            var spawn = new Vector3d(redoubt.PosXY.x, redoubt.PosXY.y, sim.Terrain.SampleHeight(redoubt.PosXY.x, redoubt.PosXY.y));
            sim.Waves.SpawnOrRallyDefender(spawn, sim.Terrain);
        }

        if (engineerGeneralSpawned)
        {
            double drained = sim.Water.DrainMoatFraction(0.18);
            events.Toasts.Add("Sappeur-General zapft den Burggraben an!");
            if (drained > 1.0)
                Chronicle.Add("Der Sappeur-General senkte vor dem Sturm den Pegel des Burggrabens.");
        }

        sim.Waves.LaunchSiegeWorksAssault(sim.Terrain, sim.Wall, groups, hpMult, dmgMult, cats, events);
        sim.RebuildNavigation(rebuildVisibility: true);
    }

    private void StepAssaultEffects(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
        // Gate Bastion Path B (Pech-Bastion): boiling pitch volleys around upgraded gates
        pitchVolleyTimer -= dt;
        if (pitchVolleyTimer <= 0.0)
        {
            pitchVolleyTimer = 2.6;
            double fireDmg = (18.0 + FirePower * 24.0) * (GetSynergyTier(SiegeTag.Fire) >= 2 ? 1.25 : 1.0);
            foreach (var gate in BuildSpots.Where(s => s.Kind == BuildSpotKind.GateBastion && s.ChosenPath == BuildSpotPath.PathB))
            {
                var target = gate.PosXY * (1.0 + 18.0 / Math.Max(1.0, gate.PosXY.Length));
                sim.Waves.ApplyFireDamageInRadius(target, 28.0, fireDmg, events);
            }
            // Fire 6: burning approach right at outer wall hits rams & towers
            if (GetSynergyTier(SiegeTag.Fire) >= 6)
            {
                foreach (var e in sim.Waves.Enemies)
                {
                    if (!e.Alive) continue;
                    if (e.Kind is EnemyKind.BatteringRam or EnemyKind.SiegeTower && e.Pos.xy.Length <= sim.Terrain.ActiveOuterRadius + 24.0)
                        sim.Waves.ApplyFireDamageInRadius(e.Pos.xy, 12.0, 16.0, events);
                }
            }
        }

        // Fire 4: periodic spread splash near front-line enemies
        if (GetSynergyTier(SiegeTag.Fire) >= 4)
        {
            fireSpreadTimer -= dt;
            if (fireSpreadTimer <= 0.0)
            {
                fireSpreadTimer = 3.0;
                var front = sim.Waves.Enemies.FirstOrDefault(e => e.Alive && e.Pos.xy.Length <= sim.Terrain.ActiveMoatOuterR + 10.0);
                if (front != null)
                    sim.Waves.ApplyFireDamageInRadius(front.Pos.xy, 16.0, 14.0 + FirePower * 14.0, events);
            }
        }

        // Sluice Works Path B auto-surge during assaults if reservoir >= 65%
        sluiceAutoTimer -= dt;
        if (sluiceAutoTimer <= 0.0)
        {
            sluiceAutoTimer = 9.0;
            foreach (var sluice in BuildSpots.Where(s => s.Kind == BuildSpotKind.SluiceWorks && s.ChosenPath == BuildSpotPath.PathB))
            {
                bool nw = sluice.Flank == FlankDir.West;
                if (sim.Water.ReservoirChargeFraction(nw) >= 0.65)
                {
                    if (nw && !sim.NwDamBreached) sim.ToggleNorthwestDam(events);
                    else if (!nw && !sim.SeDamBreached) sim.ToggleSoutheastDam(events);
                }
            }
        }

        // Foreland Redoubt Path B periodic burning sortie
        sortieCooldown -= dt;
        if (sortieCooldown <= 0.0)
        {
            sortieCooldown = 6.0;
            foreach (var redoubt in BuildSpots.Where(s => s.Kind == BuildSpotKind.ForelandRedoubt && s.ChosenPath == BuildSpotPath.PathB))
                sim.Waves.ApplyFireDamageInRadius(redoubt.PosXY, 30.0, 18.0 + FirePower * 18.0, events);
        }

        // Maintain persistent flooded moat sites during Assaults as well
        MaintainPersistentMoats(dt, sim);
    }

    private void OnAssaultRepelled(SiegeSimulation sim, SiegeStepEvents events)
    {
        AssaultsRepelled++;
        UpdateDamageBreakdowns(sim.Waves);

        // Adaptive attacker detection (>60% of kills from a counterable source)
        var dom = LastAssaultBreakdown.GetDominant();
        if (LastAssaultBreakdown.TotalKills >= 3
            && dom.Share > 0.60
            && dom.Source is "archer" or "fire" or "water" or "crush")
        {
            nextAdaptiveCounterSource = dom.Source;
        }
        else
        {
            nextAdaptiveCounterSource = string.Empty;
        }

        // Lieutenants gain XP on repelled assaults
        foreach (var lt in Lieutenants)
        {
            if (lt.AddXp(50))
                events.Toasts.Add($"{lt.Name} erreicht Stufe {lt.Level}!");
        }

        bool cleanDefense = sim.Waves.KeepHp >= keepDamageAtAssaultStart - 2.0;
        double resolveDrop = cleanDefense ? 17.0 : 14.0;
        if (refusedLastHerald)
        {
            resolveDrop += 3.0;
            refusedLastHerald = false;
        }
        AdjustEnemyResolve(-resolveDrop);
        AdjustGarrisonMorale(8.0);
        int goldReward = 28 + (cleanDefense ? 8 : 0);
        AddGold(goldReward);

        // Bollwerk-Mauer and Stone synergy restore morale, Keep HP, and repair stone between assaults
        int bulwarks = BuildSpots.Count(s => s.Kind == BuildSpotKind.InnerBattery && s.ChosenPath == BuildSpotPath.PathB);
        if (bulwarks > 0)
            AdjustGarrisonMorale(bulwarks * 4.0);
        int basaltCards = ownedCards.Count(c => c.Id == "basalt_buttress");
        double keepHeal = bulwarks * 5.0 + (GetSynergyTier(SiegeTag.Stone) >= 2 ? 3.0 : 0.0) + basaltCards * 2.0;
        if (keepHeal > 0.0)
            sim.Waves.KeepHp = Math.Min(sim.Waves.KeepMaxHp, sim.Waves.KeepHp + keepHeal);
        if (GetSynergyTier(SiegeTag.Stone) >= 2)
            sim.Waves.StoneBudget += 25.0;
        if (basaltCards > 0)
            sim.Waves.StoneBudget += basaltCards * 12.0;

        if (EnemyResolve <= 0.0)
        {
            Phase = SiegeWorksPhase.Victory;
            sim.Waves.ForcePhase(SiegePhase.Victory);
            events.Toasts.Add("Sieg! Der Belagerer hat keinen Willen mehr und hebt die Belagerung auf.");
            Chronicle.Add($"Nach {AssaultsRepelled} abgewehrten Stürmen gab der Belagerer erschöpft auf.");
            return;
        }

        // Populate Herald intelligence BEFORE Parley opens so player previews next cycle accurately
        PrepareNextCycleIntel(sim);

        // Open Parley (3 sequential steps, no timer!)
        ParleyCount++;
        Phase = SiegeWorksPhase.Parley;
        ActiveCrisis = null;
        Parley.Step = SiegeWorksParleyStep.Herald;
        Parley.LastHeraldChoice = null;
        Parley.DraftResolved = false;
        Parley.RerollCount = 0;
        RollDraftOffers(keepLocked: true);
        events.Toasts.Add($"Herold erscheint (Unterhandlung {ParleyCount})! +{goldReward} Gold · Feindwille -{resolveDrop:0}");
    }

    public bool ApplyHeraldChoice(HeraldChoice choice, SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Parley || Parley.Step != SiegeWorksParleyStep.Herald)
            return false;

        switch (choice)
        {
            case HeraldChoice.PayTribute:
                if (Gold < Parley.TributeCost) return false;
                Gold -= Parley.TributeCost;
                tributeSlowFactor = 0.65;
                AdjustEnemyResolve(8.0);
                events?.Toasts.Add($"Tribut gezahlt (-{Parley.TributeCost} Gold): Gräben langsamer, Feindwille +8");
                break;

            case HeraldChoice.Refuse:
                AdjustGarrisonMorale(10.0);
                nextAssaultIntensity = 1.15;
                refusedLastHerald = true;
                events?.Toasts.Add("Forderung abgelehnt! Moral +10, nächster Sturm härter");
                Chronicle.Add($"In Unterhandlung {ParleyCount} wies die Festung den Tribut trotzig zurück.");
                break;

            case HeraldChoice.ExchangePrisoners:
                AdjustEnemyResolve(-5.0);
                int spawned = 0;
                for (int i = 0; i < 2; i++)
                {
                    if (sim.Waves.AliveDefenderCount >= 20) break;
                    var xy = SiegeTerrain.FlankUnit(FlankDir.North) * (sim.Terrain.ActiveOuterRadius - 18.0) + new Vector2d(i == 0 ? -6.0 : 6.0, 0.0);
                    sim.Waves.SpawnOrRallyDefender(new Vector3d(xy.x, xy.y, sim.Terrain.SampleHeight(xy.x, xy.y)), sim.Terrain);
                    spawned++;
                }
                string guardNote = spawned > 0 ? $"+{spawned} Wächter" : "Garnison voll";
                var rescued = Lieutenants.FirstOrDefault(l => l.Alive && l.Captured);
                if (rescued != null)
                {
                    rescued.Captured = false;
                    ApplyPassiveModifiers(sim);
                    Chronicle.Add($"{rescued.Name} kehrte beim Gefangenenaustausch unversehrt auf die Burg zurück.");
                    events?.Toasts.Add($"{rescued.Name} befreit! {guardNote}, Feindwille −5");
                }
                else
                {
                    events?.Toasts.Add($"Gefangene ausgetauscht! {guardNote}, Feindwille -5");
                }
                break;
        }

        Parley.LastHeraldChoice = choice;
        if (EnemyResolve <= 0.0)
        {
            Phase = SiegeWorksPhase.Victory;
            Parley.Step = SiegeWorksParleyStep.Done;
            sim.Waves.ForcePhase(SiegePhase.Victory);
            events?.Toasts.Add("Sieg! Der Feind bricht die Belagerung nach der Unterhandlung ab.");
            Chronicle.Add("Die Unterhandlung besiegelte den Abzug des erschöpften Belagerers.");
            return true;
        }

        Parley.Step = SiegeWorksParleyStep.Draft;
        return true;
    }

    public bool ToggleLockOffer(int index)
    {
        if (Phase != SiegeWorksPhase.Parley || Parley.Step != SiegeWorksParleyStep.Draft)
            return false;
        if (index < 0 || index >= Parley.Offers.Count || Parley.Offers[index].Purchased)
            return false;
        Parley.Offers[index].Locked = !Parley.Offers[index].Locked;
        return true;
    }

    public bool TryRerollDraft()
    {
        if (Phase != SiegeWorksPhase.Parley || Parley.Step != SiegeWorksParleyStep.Draft)
            return false;
        int cost = Parley.NextRerollCost;
        if (Gold < cost) return false;
        Gold -= cost;
        Parley.RerollCount++;
        RollDraftOffers(keepLocked: true);
        return true;
    }

    public bool ApplyDraftPick(int offerIndex, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Parley || Parley.Step != SiegeWorksParleyStep.Draft)
            return false;
        if (offerIndex < 0 || offerIndex >= Parley.Offers.Count)
            return false;
        var offer = Parley.Offers[offerIndex];
        if (offer.Purchased || Gold < offer.Card.Cost)
            return false;

        Gold -= offer.Card.Cost;
        offer.Purchased = true;
        offer.Locked = false;
        GrantCard(offer.Card);
        Parley.DraftResolved = true;
        Parley.Step = SiegeWorksParleyStep.Build;
        events?.Toasts.Add($"Karte gewählt: {offer.Card.Name} (-{offer.Card.Cost} Gold)");
        return true;
    }

    public bool ApplyDraftSkip(SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Parley || Parley.Step != SiegeWorksParleyStep.Draft)
            return false;
        AddGold(Parley.SkipGoldReward);
        Parley.DraftResolved = true;
        Parley.Step = SiegeWorksParleyStep.Build;
        events?.Toasts.Add($"Kartenwahl übersprungen (+{Parley.SkipGoldReward} Gold)");
        return true;
    }

    public bool TryUpgradeBuildSpot(int spotIndex, BuildSpotPath path, SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Parley || Parley.Step != SiegeWorksParleyStep.Build)
            return false;
        if (path == BuildSpotPath.None || spotIndex < 0 || spotIndex >= BuildSpots.Count)
            return false;
        var spot = BuildSpots[spotIndex];
        if (spot.IsUpgraded)
            return false;
        int cost = spot.UpgradeCost(path);
        if (Gold < cost)
            return false;

        Gold -= cost;
        spot.ChosenPath = path;
        foreach (var tag in spot.PathTags(path))
            tagCounts[(int)tag]++;
        ApplyPassiveModifiers(sim);
        events?.Toasts.Add($"{spot.Name} ausgebaut: {spot.PathName(path)} (-{cost} Gold)");
        return true;
    }

    public bool FinishParley(SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        if (Phase != SiegeWorksPhase.Parley || Parley.Step != SiegeWorksParleyStep.Build)
            return false;
        Parley.Step = SiegeWorksParleyStep.Done;
        ApplyPassiveModifiers(sim);
        OpenNewDiggingCycle(sim.Terrain, events);
        return true;
    }

    private void GrantCard(SiegeWorksCardDef card)
    {
        ownedCards.Add(card);
        tagCounts[(int)card.PrimaryTag]++;
        if (card.SecondaryTag.HasValue)
            tagCounts[(int)card.SecondaryTag.Value]++;
        FirePower += card.FirePower;
        WaterPower += card.WaterPower;
        StonePower += card.StonePower;
        GravityPower += card.GravityPower;
        ArcheryPower += card.ArcheryPower;
        EarthworksPower += card.EarthworksPower;
        if (card.BonusGold > 0) AddGold(card.BonusGold);
        if (card.MoraleBonus > 0.0) AdjustGarrisonMorale(card.MoraleBonus);
    }

    private void RollDraftOffers(bool keepLocked)
    {
        var kept = keepLocked ? Parley.Offers.Where(o => o.Locked && !o.Purchased).ToList() : new List<SiegeWorksOffer>();
        var usedIds = new HashSet<string>(kept.Select(o => o.Card.Id));
        Parley.Offers.Clear();
        foreach (var k in kept)
            Parley.Offers.Add(k);

        int attempts = 0;
        while (Parley.Offers.Count < 3 && attempts < 60)
        {
            attempts++;
            var candidate = Catalog[rng.Next(Catalog.Length)];
            if (usedIds.Contains(candidate.Id)) continue;
            usedIds.Add(candidate.Id);
            Parley.Offers.Add(new SiegeWorksOffer { Card = candidate });
        }
    }

    public double ActiveLieutenantTagBonus(SiegeTag tag)
    {
        double bonus = 0.0;
        for (int i = 0; i < Lieutenants.Count; i++)
        {
            var lt = Lieutenants[i];
            if (lt.Alive && !lt.Captured && lt.BonusTag == tag)
                bonus += 0.05 * lt.Level;
        }
        return bonus;
    }

    public void ApplyPassiveModifiers(SiegeSimulation sim)
    {
        int archTier = GetSynergyTier(SiegeTag.Archery);
        double ltArchBonus = ActiveLieutenantTagBonus(SiegeTag.Archery);
        double archScale = archTier >= 4 ? 0.78 : archTier >= 2 ? 0.88 : 1.0;
        archScale *= Math.Max(0.78, 1.0 - ArcheryPower * 0.18);
        archScale *= Math.Max(0.75, 1.0 - ltArchBonus);
        int longbowGates = BuildSpots.Count(s => s.Kind == BuildSpotKind.GateBastion && s.ChosenPath == BuildSpotPath.PathA);
        archScale *= Math.Max(0.84, 1.0 - longbowGates * 0.04);
        if (GarrisonMorale < 30.0)
            archScale *= 1.333; // 25% slower fire rate at low morale
        if (crisisArcherPenaltyActive)
            archScale *= 1.25;
        if (crisisArcherFocusActive)
            archScale *= 0.80;
        sim.Waves.ArcherCooldownScale = Math.Clamp(archScale, 0.52, 1.85);
        sim.Waves.ArcherShieldPierce = Math.Min(0.75, (archTier >= 4 ? 0.25 : 0.0) + ArcheryPower * 0.18 + ltArchBonus * 0.5);
        sim.Waves.ArcherExtraArrows = archTier >= 6 ? 1 : 0;
        sim.Waves.ArcherFlamingArrows = ownedCards.Any(c => c.Id == "flaming_arrows");

        // Water drowning speed
        int waterTier = GetSynergyTier(SiegeTag.Water);
        sim.Waves.DrownSpeedMultiplier = (waterTier >= 6 ? 1.85 : waterTier >= 4 ? 1.35 : 1.0) + WaterPower * 0.40;

        // Gravity crush/topple multiplier (+ Stone+Gravity Rubble Avalanche cross-synergy)
        int gravTier = GetSynergyTier(SiegeTag.Gravity);
        double crushMult = (gravTier >= 2 ? 1.50 : 1.0) + GravityPower * 0.45;
        if (HasRubbleAvalancheSynergy)
            crushMult *= 1.35;
        sim.Waves.CrushDamageMultiplier = crushMult;

        // Steam cross-synergy (Fire + Water): reduces enemy wall/keep damage
        sim.Waves.EnemyKeepDamageMultiplier = HasSteamSynergy ? 0.82 : 1.0;
    }

    public double TrebuchetDamageBonus() =>
        1.0
        + StonePower * 0.25
        + ActiveLieutenantTagBonus(SiegeTag.Stone)
        + (GetSynergyTier(SiegeTag.Stone) >= 4 ? 0.18 : 0.0)
        + (HasRubbleAvalancheSynergy ? 0.25 : 0.0)
        + BuildSpots.Count(s => s.Kind == BuildSpotKind.InnerBattery && s.ChosenPath == BuildSpotPath.PathA) * 0.12;

    public double TrebuchetReloadScale() =>
        Math.Max(0.72, 1.0 - ownedCards.Count(c => c.Id == "counter_weight") * 0.12);

    public double ReservoirRefillBonus()
    {
        int fastSluices = BuildSpots.Count(s => s.Kind == BuildSpotKind.SluiceWorks && s.ChosenPath == BuildSpotPath.PathA);
        double mult = 1.0 + fastSluices * 0.55 + WaterPower * 0.60;
        if (GetSynergyTier(SiegeTag.Water) >= 2)
            mult *= 1.75;
        return mult;
    }

    public string DominantKillSource(SiegeWaveDirector waves)
    {
        var items = new (string Label, int Count)[]
        {
            ("archer", waves.ArcherKills),
            ("water", waves.EnemiesDrowned),
            ("crush", waves.TotalCrushKills),
            ("fire", waves.FireKills),
            ("melee", waves.DefenderMeleeKills),
            ("ff", waves.FriendlyFireKills)
        };
        var best = items.OrderByDescending(x => x.Count).First();
        return $"{best.Label} ({best.Count})";
    }
}
