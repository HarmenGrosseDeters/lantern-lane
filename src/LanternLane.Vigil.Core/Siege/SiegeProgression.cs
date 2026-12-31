namespace LanternLane.Vigil.Core.Siege;

public enum DistrictPerk { None, Quarry, Waterworks, Armory, Foundry }

public enum SiegeUpgradeId
{
    TwinSalvo,
    AutoBastions,
    ShrapnelBoulders,
    IronFloodgates,
    MoatSpikes,
    DeepExcavator,
    BasaltMasonry,
    SinaBallistas,
    PinballMastery,
    BossParryCounter,
    VanguardBanner,
    MasterMasons
}

public sealed record SiegeUpgradeCard(SiegeUpgradeId Id, string Title, string Subtitle, string Category);

public sealed record BossRelics(bool ColossusCounterweight, bool StolenWarhorn, bool TitanHeart);

/// <summary>
/// Pure-C# progression, level-up, 3-card Citadel Council upgrade draft, and Boss relic system
/// for the 512x512 m 360-degree Concentric Citadel Siege.
/// </summary>
public sealed class SiegeProgression
{
    public const int MaxUpgradeRank = 3;

    private static readonly SiegeUpgradeCard[] Catalog =
    {
        new(SiegeUpgradeId.TwinSalvo, "Doppelsalve", "Tribock feuert 2 Felsen pro Schuss", "Tribock"),
        new(SiegeUpgradeId.AutoBastions, "Auto-Bastionen", "Freie Ecktürme beschießen Bosse & Katapulte", "Tribock"),
        new(SiegeUpgradeId.ShrapnelBoulders, "Splittermunition", "+8 m Radius & +25% Tribock-Schaden", "Tribock"),
        new(SiegeUpgradeId.IronFloodgates, "Eisenschleusen", "Dämme wieder schließbar & 2× Nachfüllung", "Wasser"),
        new(SiegeUpgradeId.MoatSpikes, "Grabenpfähle", "2× Ertrinken & bremst sogar den Titan", "Wasser"),
        new(SiegeUpgradeId.DeepExcavator, "Tiefgräber", "2× größerer Graben- & Damm-Pinsel", "Wasser"),
        new(SiegeUpgradeId.BasaltMasonry, "Basaltmauer", "Neue Blöcke: 14 m³ & -40% Kratergröße", "Festung"),
        new(SiegeUpgradeId.SinaBallistas, "Sina-Ballisten", "Wall-Sina-Schützen: 3,2× gegen Bosse", "Festung"),
        new(SiegeUpgradeId.MasterMasons, "Meistermaurer", "Sofort +35 m³ Stein, +15% Burgfried & Schrottbergung", "Festung"),
        new(SiegeUpgradeId.PinballMastery, "Kettenstoß-Meister", "+3 Domino-Ketten & stärkere Würfe", "Stab"),
        new(SiegeUpgradeId.BossParryCounter, "Boss-Konter", "Wächter-Parade macht Bosse verwundbar (×2,5)", "Stab"),
        new(SiegeUpgradeId.VanguardBanner, "Sturmbanner", "Gegenangriff: +2 Wächter & -10 m³ Kosten", "Stab")
    };

    private readonly Random rng;
    private readonly Dictionary<SiegeUpgradeId, int> ownedCounts = new();

    public int Level { get; private set; } = 1;
    public int Xp { get; private set; }
    public int TotalXp { get; private set; }
    public int XpToNextLevel => 240 + (Level - 1) * 160;
    public int PendingDrafts { get; private set; }
    public List<SiegeUpgradeCard> CurrentChoices { get; } = new();
    public IReadOnlyDictionary<SiegeUpgradeId, int> OwnedCounts => ownedCounts;

    public BossRelics Relics { get; private set; } = new(false, false, false);
    public bool FreeCounterAttackReady { get; set; }

    public SiegeProgression(uint seed)
    {
        rng = new Random(unchecked((int)(seed * 73856093u + 19349663u)));
    }

    public int Rank(SiegeUpgradeId id) => ownedCounts.TryGetValue(id, out int r) ? r : 0;
    public bool Has(SiegeUpgradeId id) => Rank(id) > 0;

    public double LevelDamageMultiplier => 1.0 + (Level - 1) * 0.08;

    public double TrebuchetDamageMultiplier(bool hasFoundry)
    {
        double m = LevelDamageMultiplier;
        if (hasFoundry) m *= 1.35;
        if (Has(SiegeUpgradeId.ShrapnelBoulders)) m *= 1.0 + 0.25 * Rank(SiegeUpgradeId.ShrapnelBoulders);
        if (Relics.ColossusCounterweight) m *= 1.35;
        return m;
    }

    public double TrebuchetSplashRadius(bool hasFoundry)
    {
        double r = 22.0;
        if (hasFoundry) r += 6.0;
        if (Has(SiegeUpgradeId.ShrapnelBoulders)) r += 8.0 * Rank(SiegeUpgradeId.ShrapnelBoulders);
        if (Relics.ColossusCounterweight) r += 4.0;
        return r;
    }

    public double TrebuchetBoulderScale => Relics.ColossusCounterweight ? 1.38 : 1.0;

    public int DominoChainCap => 4 + Rank(SiegeUpgradeId.PinballMastery) * 3;

    public int CounterAttackSpawnCount => 4 + Rank(SiegeUpgradeId.VanguardBanner) * 2;

    public double CounterAttackCost => Math.Max(15.0, SiegeWaveDirector.CounterAttackCost - Rank(SiegeUpgradeId.VanguardBanner) * 10.0);

    public double BlockStoneCost => Has(SiegeUpgradeId.BasaltMasonry) ? 14.0 : SiegeSimulation.BlockStoneCost;

    public double SpringRefillMultiplier(bool hasWaterworks) =>
        (hasWaterworks ? 3.0 : 1.0) * (Has(SiegeUpgradeId.IronFloodgates) ? 2.0 : 1.0);

    public bool CanResealDams(bool hasWaterworks) => hasWaterworks || Has(SiegeUpgradeId.IronFloodgates);

    public bool SuppressDrafts { get; set; }
    public double DigBrushRadius => Has(SiegeUpgradeId.DeepExcavator) ? 19.0 : 9.5;
    public double DigBrushDepth => Has(SiegeUpgradeId.DeepExcavator) ? 4.4 : 2.2;

    public int AddXp(int amount, SiegeWaveDirector waves, SiegeStepEvents? events = null)
    {
        if (amount <= 0) return 0;
        Xp += amount;
        TotalXp += amount;
        int leveled = 0;

        while (Xp >= XpToNextLevel)
        {
            Xp -= XpToNextLevel;
            Level++;
            leveled++;
            waves.StoneBudget += 15.0;
            waves.KeepHp = Math.Min(waves.KeepMaxHp, waves.KeepHp + 8.0);
            if (!SuppressDrafts)
            {
                PendingDrafts++;
                if (CurrentChoices.Count == 0)
                    RollChoices();
                events?.Toasts.Add($"Stufe {Level}! +15 m³ Stein · [U] Upgrade wählen");
            }
        }
        return leveled;
    }

    public void QueueWaveDraft()
    {
        if (SuppressDrafts) return;
        PendingDrafts++;
        if (CurrentChoices.Count == 0)
            RollChoices();
    }

    public bool ChooseUpgrade(SiegeUpgradeId id, SiegeWaveDirector waves, SiegeStepEvents? events = null)
    {
        if (PendingDrafts <= 0) return false;
        if (!CurrentChoices.Any(c => c.Id == id)) return false;

        ownedCounts[id] = Rank(id) + 1;

        if (id == SiegeUpgradeId.MasterMasons)
        {
            waves.StoneBudget += 35.0;
            waves.KeepHp = Math.Min(waves.KeepMaxHp, waves.KeepHp + 15.0);
        }

        var card = Catalog.First(c => c.Id == id);
        events?.Toasts.Add($"Upgrade: {card.Title} (Rang {ownedCounts[id]})!");

        PendingDrafts--;
        CurrentChoices.Clear();
        if (PendingDrafts > 0)
            RollChoices();
        return true;
    }

    public void GrantRelicFor(EnemyKind boss, SiegeWaveDirector waves, SiegeStepEvents? events = null)
    {
        switch (boss)
        {
            case EnemyKind.BossBreaker when !Relics.ColossusCounterweight:
                Relics = Relics with { ColossusCounterweight = true };
                events?.Toasts.Add("Relikt: Koloss-Gegengewicht! (+35% Tribock)");
                break;
            case EnemyKind.BossWarlord when !Relics.StolenWarhorn:
                Relics = Relics with { StolenWarhorn = true };
                FreeCounterAttackReady = true;
                events?.Toasts.Add("Relikt: Kriegshorn! (1× Gegenangriff frei & Tempo+)");
                break;
            case EnemyKind.BossTitan when !Relics.TitanHeart:
                Relics = Relics with { TitanHeart = true };
                waves.StoneBudget += 60.0;
                waves.KeepHp = Math.Min(waves.KeepMaxHp, waves.KeepHp + 25.0);
                events?.Toasts.Add("Relikt: Titanenherz! (+60 m³ Stein & +25% Burgfried)");
                break;
        }
    }

    public void OnWaveStarted()
    {
        if (Relics.StolenWarhorn)
            FreeCounterAttackReady = true;
    }

    public void RollChoices()
    {
        CurrentChoices.Clear();
        var pool = Catalog.Where(c => Rank(c.Id) < MaxUpgradeRank).ToList();
        if (pool.Count == 0)
            pool = Catalog.ToList();

        // Fisher-Yates shuffle partial selection for 3 distinct upgrades
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }
        int take = Math.Min(3, pool.Count);
        for (int i = 0; i < take; i++)
            CurrentChoices.Add(pool[i]);
    }
}
