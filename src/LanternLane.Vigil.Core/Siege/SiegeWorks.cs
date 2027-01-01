using g3;

namespace LanternLane.Vigil.Core.Siege;

public enum SiegeWorksPhase
{
    Digging = 0,
    Assault = 1,
    Parley = 2,
    Victory = 3,
    Defeat = 4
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
    private int divertsUsedThisCycle;

    public SiegeWorksPhase Phase { get; private set; } = SiegeWorksPhase.Digging;
    public double EnemyResolve { get; private set; } = 100.0;
    public double GarrisonMorale { get; private set; } = 80.0;
    public int Gold { get; private set; } = 60;
    public int ParleyCount { get; private set; }
    public int AssaultsLaunched { get; private set; }
    public int AssaultsRepelled { get; private set; }
    public int TotalTrenchesOpened { get; private set; }
    public int TrenchesStoppedByCounterWork { get; private set; }
    public int TrenchSegmentsCarved { get; private set; }
    public double TrenchVolumeCarved { get; private set; }
    public int TotalBreachesObserved { get; private set; }
    public int TotalTowersCollapsedObserved { get; private set; }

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

    public SiegeWorksState(uint seed, SiegeTerrain terrain)
    {
        rng = new Random(unchecked((int)(seed * 2246822519u + 3266489917u)));
        InitBuildSpots();
        OpenNewDiggingCycle(terrain, events: null);
    }

    public int GetTagCount(SiegeTag tag) => tagCounts[(int)tag];

    public int GetSynergyTier(SiegeTag tag)
    {
        int c = tagCounts[(int)tag];
        return c >= 6 ? 6 : c >= 4 ? 4 : c >= 2 ? 2 : 0;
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

    public void OpenNewDiggingCycle(SiegeTerrain terrain, SiegeStepEvents? events, FlankDir? forcedSingleFlank = null)
    {
        Trenches.Clear();
        consecutiveStoppedCycles = 0;
        divertsUsedThisCycle = 0;
        cycleTrenchResolveLoss = 0.0;
        foreach (var spot in BuildSpots)
            spot.UsedThisCycle = false;

        int cycle = AssaultsRepelled + 1;
        int trenchCount = forcedSingleFlank.HasValue ? 1 : Math.Clamp(1 + cycle / 2, 1, 3);
        var flanks = PickTrenchFlanks(trenchCount, forcedSingleFlank);

        for (int i = 0; i < flanks.Count; i++)
        {
            var flank = flanks[i];
            var trench = BuildApproachTrench(flank, cycle, isLead: i == 0, terrain);
            Trenches.Add(trench);
            TotalTrenchesOpened++;
        }

        Phase = SiegeWorksPhase.Digging;
        events?.Toasts.Add($"Schanzarbeiten: {Trenches.Count} Annäherungsgraben{(Trenches.Count == 1 ? "" : "e")} im Vortrieb");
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

    private ApproachTrench BuildApproachTrench(FlankDir flank, int cycle, bool isLead, SiegeTerrain terrain)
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

        for (int i = 0; i < raiders; i++) list.Add(EnemyKind.Raider);
        for (int i = 0; i < sappers; i++) list.Add(EnemyKind.Sapper);
        for (int i = 0; i < shields; i++) list.Add(EnemyKind.ShieldBearer);
        for (int i = 0; i < powder; i++) list.Add(EnemyKind.PowderRunner);
        for (int i = 0; i < grapplers; i++) list.Add(EnemyKind.Grappler);
        for (int i = 0; i < shamans; i++) list.Add(EnemyKind.WarShaman);
        for (int i = 0; i < rams; i++) list.Add(EnemyKind.BatteringRam);
        for (int i = 0; i < towers; i++) list.Add(EnemyKind.SiegeTower);
        for (int i = 0; i < breakers; i++) list.Add(EnemyKind.Breaker);

        if (cycle >= 3 && isLead)
            list.Add(cycle >= 6 ? EnemyKind.BossTitan : cycle >= 4 ? EnemyKind.BossBreaker : EnemyKind.BossWarlord);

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
        if (Phase is SiegeWorksPhase.Victory or SiegeWorksPhase.Defeat or SiegeWorksPhase.Parley)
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
    /// Updates Resolve and Morale for significant enemy-caused wall damage only.
    /// Friendly/Commander tower traps (<see cref="WallImpactResult.IsPlayerTriggered"/>) never penalize morale.
    /// </summary>
    public void ObserveWallImpact(WallImpactResult result)
    {
        if (Phase != SiegeWorksPhase.Assault || result.IsPlayerTriggered)
            return;

        if (result.BreachedVolume >= 25.0 && assaultEnemyBreaches < MaxEnemyWallEventsPerAssault)
        {
            assaultEnemyBreaches++;
            TotalBreachesObserved++;
            int resolveGain = Math.Min(2, Math.Max(0, MaxBreachResolveGainPerAssault - assaultBreachResolveGain));
            assaultBreachResolveGain += resolveGain;
            AdjustEnemyResolve(resolveGain);
            double moraleLoss = (GetSynergyTier(SiegeTag.Stone) >= 6 || ownedCards.Any(c => c.Id == "ashlar_bonds")) ? 1.2 : 2.5;
            AdjustGarrisonMorale(-moraleLoss);
        }

        if (result.CollapsedCount > 0 && assaultEnemyCollapses < 1)
        {
            assaultEnemyCollapses++;
            TotalTowersCollapsedObserved++;
            AdjustEnemyResolve(2.0);
            AdjustGarrisonMorale(-4.0);
        }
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
            Phase = SiegeWorksPhase.Defeat;
            if (GarrisonMorale <= 0.0)
            {
                sim.Waves.ForcePhase(SiegePhase.Defeat);
                events.Toasts.Add("Moral gebrochen! Die Garnison ergibt sich.");
            }
            return;
        }

        if (sim.Waves.Phase == SiegePhase.Build && sim.Waves.AliveEnemyCount == 0)
        {
            OnAssaultRepelled(sim, events);
        }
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

    private void StepDigging(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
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
            return;
        }

        if (assaultTriggered)
        {
            LaunchAssaultFromTrenches(sim, events);
            return;
        }

        if (activeCount == 0)
        {
            // All trenches in this cycle were stopped by counter-works!
            // Prevent any stall by opening a fresh sap line on the driest flank (or triggering a desperate assault after 2 stopped cycles).
            consecutiveStoppedCycles++;
            if (consecutiveStoppedCycles >= 2)
            {
                var dryFlank = FindDriestFlank(sim);
                var fresh = BuildApproachTrench(dryFlank, AssaultsRepelled + 1, isLead: true, sim.Terrain);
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
                var fresh = BuildApproachTrench(dryFlank, AssaultsRepelled + 1, isLead: true, sim.Terrain);
                Trenches.Add(fresh);
                TotalTrenchesOpened++;
                events.Toasts.Add($"Feind weicht auf die {SiegeCommander.FlankShort(dryFlank)}-Flanke aus!");
            }
        }
    }

    private void StopTrench(ApproachTrench tr, bool flooded, bool collapsed, SiegeSimulation sim, SiegeStepEvents events, bool resealDams = true)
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
        events.Toasts.Add($"Graben ({SiegeCommander.FlankShort(tr.Flank)}) {reason}! Feindwille -{resolveLoss:0} · +8 Gold");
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
        // Complete carving any active segment up to the head so the terrain shows the assault jump-off line.
        var groups = new List<(Vector2d HeadXY, FlankDir Flank, EnemyKind[] Units)>();
        bool spawnStragglers = consecutiveStoppedCycles == 0;
        foreach (var tr in Trenches)
        {
            var u = SiegeTerrain.FlankUnit(tr.Flank);
            if (tr.StoppedByCounterWork)
            {
                if (spawnStragglers)
                {
                    // Heavy siege gear is lost in the flood/collapse; at most 4 surviving foot soldiers advance across open foreland.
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
            groups.Add((anchor, tr.Flank, tr.PlannedUnits));
        }
        if (groups.Count == 0)
        {
            var f = FindDriestFlank(sim);
            groups.Add((SiegeTerrain.FlankUnit(f) * 225.0, f, BuildPlannedUnits(AssaultsRepelled + 1, true)));
        }

        double hpMult = 0.98 + AssaultsRepelled * 0.11 + (nextAssaultIntensity - 1.0) * 0.5;
        double dmgMult = nextAssaultIntensity;
        int cats = Math.Clamp(1 + AssaultsRepelled / 2, 1, 3);

        // Reset per-assault tracking
        assaultBreachResolveGain = 0;
        assaultEnemyBreaches = 0;
        assaultEnemyCollapses = 0;
        lastSeenDistrictsLost = sim.Waves.DistrictsLost;
        lastSeenKeepHp = sim.Waves.KeepHp;
        keepDamageAtAssaultStart = sim.Waves.KeepHp;
        tributeSlowFactor = 1.0;
        nextAssaultIntensity = 1.0;
        AssaultsLaunched++;
        Phase = SiegeWorksPhase.Assault;

        // Foreland Redoubt Path B (Ausfalltor) spawns vanguard defenders at start of assault (never rallies interior guards out)
        foreach (var redoubt in BuildSpots.Where(s => s.Kind == BuildSpotKind.ForelandRedoubt && s.ChosenPath == BuildSpotPath.PathB))
        {
            if (sim.Waves.AliveDefenderCount >= 20) break;
            var spawn = new Vector3d(redoubt.PosXY.x, redoubt.PosXY.y, sim.Terrain.SampleHeight(redoubt.PosXY.x, redoubt.PosXY.y));
            sim.Waves.SpawnOrRallyDefender(spawn, sim.Terrain);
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
    }

    private void OnAssaultRepelled(SiegeSimulation sim, SiegeStepEvents events)
    {
        AssaultsRepelled++;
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
            return;
        }

        // Open Parley (3 sequential steps, no timer!)
        ParleyCount++;
        Phase = SiegeWorksPhase.Parley;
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
                events?.Toasts.Add($"Gefangene ausgetauscht! {guardNote}, Feindwille -5");
                break;
        }

        Parley.LastHeraldChoice = choice;
        if (EnemyResolve <= 0.0)
        {
            Phase = SiegeWorksPhase.Victory;
            Parley.Step = SiegeWorksParleyStep.Done;
            sim.Waves.ForcePhase(SiegePhase.Victory);
            events?.Toasts.Add("Sieg! Der Feind bricht die Belagerung nach der Unterhandlung ab.");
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

    public void ApplyPassiveModifiers(SiegeSimulation sim)
    {
        // Archery cooldown: baseline 1.0, improved by Archery cards/synergies, penalized when Morale < 30.
        int archTier = GetSynergyTier(SiegeTag.Archery);
        double archScale = archTier >= 4 ? 0.78 : archTier >= 2 ? 0.88 : 1.0;
        archScale *= Math.Max(0.78, 1.0 - ArcheryPower * 0.18);
        int longbowGates = BuildSpots.Count(s => s.Kind == BuildSpotKind.GateBastion && s.ChosenPath == BuildSpotPath.PathA);
        archScale *= Math.Max(0.84, 1.0 - longbowGates * 0.04);
        if (GarrisonMorale < 30.0)
            archScale *= 1.333; // 25% slower fire rate at low morale
        sim.Waves.ArcherCooldownScale = Math.Clamp(archScale, 0.58, 1.60);
        sim.Waves.ArcherShieldPierce = Math.Min(0.75, (archTier >= 4 ? 0.25 : 0.0) + ArcheryPower * 0.18);
        sim.Waves.ArcherExtraArrows = archTier >= 6 ? 1 : 0;
        sim.Waves.ArcherFlamingArrows = ownedCards.Any(c => c.Id == "flaming_arrows");

        // Water drowning speed
        int waterTier = GetSynergyTier(SiegeTag.Water);
        sim.Waves.DrownSpeedMultiplier = (waterTier >= 6 ? 1.85 : waterTier >= 4 ? 1.35 : 1.0) + WaterPower * 0.40;

        // Gravity crush/topple multiplier
        int gravTier = GetSynergyTier(SiegeTag.Gravity);
        sim.Waves.CrushDamageMultiplier = (gravTier >= 2 ? 1.50 : 1.0) + GravityPower * 0.45;
    }

    public double TrebuchetDamageBonus() =>
        1.0
        + StonePower * 0.25
        + (GetSynergyTier(SiegeTag.Stone) >= 4 ? 0.18 : 0.0)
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
