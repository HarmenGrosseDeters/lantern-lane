namespace LanternLane.Vigil.Core.AlpineSiege;

public enum AlpineCastellanId
{
    AvalancheWarden = 0,
    GlacierEngineer = 1,
    CliffAlchemist = 2,
    ViaductMarshal = 3,
    EyrieArchitect = 4
}

public enum AlpineTag
{
    Avalanche = 0,
    Hydraulic = 1,
    Pyro = 2,
    Abyss = 3,
    Bastion = 4
}

public enum AlpineRelicId
{
    GlacialRunoff = 0,
    OilOnWaterfall = 1,
    BottomlessChasm = 2,
    LivingScree = 3,
    OneWayBridges = 4,
    FriendlyFireMagnet = 5,
    RubbleThorns = 6,
    DoubleChute = 7,
    SnowmeltSurge = 8,
    CounterweightFury = 9,
    KillBoxSlits = 10,
    MountainEcho = 11
}

public sealed record AlpineCastellanDef(
    AlpineCastellanId Id,
    string Name,
    string Upside,
    string TradeOff,
    bool AllowRockslides,
    bool AllowMillstones,
    bool AllowBridgeDrops,
    bool AllowSluices,
    bool AllowPitch,
    bool AllowStaffDefenders,
    bool AllowBallistas,
    int StartingBallistas,
    int StartingDefenders,
    double GateDurabilityMult);

public sealed record AlpineShopItemDef(
    string Id,
    string Name,
    string Description,
    AlpineTag PrimaryTag,
    AlpineTag? SecondaryTag,
    int Cost,
    AlpineRelicId? Relic = null,
    int BonusBallistas = 0,
    int BonusDefenders = 0,
    int BonusRockslideDamage = 0,
    int BonusMillstones = 0,
    double BonusPitchPower = 0.0,
    double BonusWaterForce = 0.0,
    double BonusKnockback = 0.0,
    double BonusGateHp = 0.0);

public sealed class AlpineShopOffer
{
    public required AlpineShopItemDef Item { get; init; }
    public bool Locked { get; set; }
    public bool Purchased { get; set; }
}

/// <summary>
/// Full Brotato-style build progression for Alpine Citadel:
///   - 5 Castellans with hard mechanical bans & distinct physical win conditions
///   - 6 Hardpoint/Blueprint Slots + 5 Tag Synergies (2 / 4 / 6 piece bonuses)
///   - 12 Rule-Bending Relics
///   - 4-card deterministic Quartermaster Shop with Buy, Lock (persists across reroll/waves), and escalating Reroll cost.
/// </summary>
public sealed class AlpineBuildState
{
    public const int MaxSlots = 6;
    public static readonly int[] RerollCosts = { 12, 20, 30, 45, 65 };

    public static readonly AlpineCastellanDef[] Castellans =
    {
        new(
            AlpineCastellanId.AvalancheWarden,
            "Avalanche Warden",
            "+75% boulder dmg · +30% radius · Double rockslides · Rubble thorns",
            "No Sluices · No Pitch · No Defenders · No Ballistas",
            AllowRockslides: true, AllowMillstones: true, AllowBridgeDrops: true,
            AllowSluices: false, AllowPitch: false, AllowStaffDefenders: false, AllowBallistas: false,
            StartingBallistas: 0, StartingDefenders: 0, GateDurabilityMult: 1.05),
        new(
            AlpineCastellanId.GlacierEngineer,
            "Glacier Engineer",
            "+160% snowmelt refill · +85% wash-off force · Glacial Ice cascades",
            "-35% Gate HP · No Rockslides · No Millstones · No Pitch · No Defenders · No Ballistas",
            AllowRockslides: false, AllowMillstones: false, AllowBridgeDrops: true,
            AllowSluices: true, AllowPitch: false, AllowStaffDefenders: false, AllowBallistas: false,
            StartingBallistas: 0, StartingDefenders: 0, GateDurabilityMult: 0.65),
        new(
            AlpineCastellanId.CliffAlchemist,
            "Cliffside Alchemist",
            "+120% pitch & burn DPS · Oil-on-Waterfall · Fire cascades",
            "No Rockslides · No Millstones · No Bridge Drops · No Defenders · No Ballistas",
            AllowRockslides: false, AllowMillstones: false, AllowBridgeDrops: false,
            AllowSluices: true, AllowPitch: true, AllowStaffDefenders: false, AllowBallistas: false,
            StartingBallistas: 0, StartingDefenders: 0, GateDurabilityMult: 0.90),
        new(
            AlpineCastellanId.ViaductMarshal,
            "Viaduct Marshal",
            "4x Staff-Defender cliff-pushers · +100% knockback · Auto ledge sweepers",
            "No Rockslides · No Millstones · No Sluices · No Pitch · No Ballistas",
            AllowRockslides: false, AllowMillstones: false, AllowBridgeDrops: true,
            AllowSluices: false, AllowPitch: false, AllowStaffDefenders: true, AllowBallistas: false,
            StartingBallistas: 0, StartingDefenders: 4, GateDurabilityMult: 1.0),
        new(
            AlpineCastellanId.EyrieArchitect,
            "Eyrie Architect",
            "6x elevated 3D-LOS Ballistas · +60% Gate HP · +53% fire rate",
            "No Rockslides · No Millstones · No Bridges · No Sluices · No Pitch · No Defenders",
            AllowRockslides: false, AllowMillstones: false, AllowBridgeDrops: false,
            AllowSluices: false, AllowPitch: false, AllowStaffDefenders: false, AllowBallistas: true,
            StartingBallistas: 6, StartingDefenders: 0, GateDurabilityMult: 1.60)
    };

    public static readonly AlpineShopItemDef[] Catalog =
    {
        new("rock_rig",       "Twin Scree Gate",    "Double rockslide volley & +40 crush dmg", AlpineTag.Avalanche, null, 26, AlpineRelicId.DoubleChute, BonusRockslideDamage: 40),
        new("millstone_plus", "Granite Millstone",  "Heavy rolling millstone +45% knockback",  AlpineTag.Avalanche, AlpineTag.Abyss, 30, BonusMillstones: 1, BonusKnockback: 0.45),
        new("living_scree",   "Living Scree",       "Wall hits trigger mini-rockslides below", AlpineTag.Avalanche, AlpineTag.Bastion, 34, AlpineRelicId.LivingScree),
        new("rubble_thorns",  "Rubble Spikes",      "Rockslide mounds deal thorns DPS",        AlpineTag.Avalanche, null, 24, AlpineRelicId.RubbleThorns, BonusRockslideDamage: 20),

        new("glacial_runoff", "Glacial Runoff",     "Cascades freeze switchbacks into ice",    AlpineTag.Hydraulic, null, 28, AlpineRelicId.GlacialRunoff, BonusWaterForce: 0.35),
        new("snowmelt_surge", "Snowmelt Surge",     "+60% reservoir refill between waves",     AlpineTag.Hydraulic, null, 24, AlpineRelicId.SnowmeltSurge, BonusWaterForce: 0.25),
        new("diversion_weir", "Diversion Weir",     "+55% water sideways wash-off force",      AlpineTag.Hydraulic, AlpineTag.Abyss, 32, BonusWaterForce: 0.55, BonusKnockback: 0.25),

        new("oil_waterfall",  "Oil on Waterfall",   "Burning pitch ignites mountain torrents", AlpineTag.Pyro, AlpineTag.Hydraulic, 36, AlpineRelicId.OilOnWaterfall, BonusPitchPower: 0.40),
        new("boiling_cauld",  "Boiling Cauldron",   "+65% pitch volume & burn DPS",            AlpineTag.Pyro, null, 26, BonusPitchPower: 0.65),
        new("echo_barrels",   "Mountain Echo",      "Fire kills burst enemies sideways",       AlpineTag.Pyro, AlpineTag.Abyss, 30, AlpineRelicId.MountainEcho, BonusPitchPower: 0.25),

        new("bottomless",     "Bottomless Chasm",   "Halves lethal drop height · 2x push",     AlpineTag.Abyss, null, 34, AlpineRelicId.BottomlessChasm, BonusKnockback: 0.60),
        new("one_way_br",     "One-Way Bridges",    "Viaducts drop 2x faster & auto-reset",    AlpineTag.Abyss, AlpineTag.Bastion, 28, AlpineRelicId.OneWayBridges, BonusKnockback: 0.20),
        new("ff_magnet",      "Parry Magnet",       "Staff defenders launch foes 2x farther",  AlpineTag.Abyss, null, 32, AlpineRelicId.FriendlyFireMagnet, BonusDefenders: 1, BonusKnockback: 0.70),
        new("cw_sweepers",    "Counterweight Fury", "Ledge sweepers swing 2x faster & harder", AlpineTag.Abyss, AlpineTag.Bastion, 28, AlpineRelicId.CounterweightFury, BonusKnockback: 0.40),

        new("eyrie_ballista", "Eyrie Ballista",     "+1 elevated 3D-LOS wall ballista",        AlpineTag.Bastion, null, 30, BonusBallistas: 1),
        new("killbox_slits",  "Kill-Box Slits",     "+50% Ballista dmg vs switchback foes",    AlpineTag.Bastion, null, 34, AlpineRelicId.KillBoxSlits, BonusGateHp: 0.25),
        new("garrison_squad", "Cliff Wardens",      "+2 Staff-Defender cliff-pushers",         AlpineTag.Bastion, AlpineTag.Abyss, 32, BonusDefenders: 2),
        new("iron_buttress",  "Iron Buttress",      "+40% Gate durability vs rams/sappers",    AlpineTag.Bastion, null, 24, BonusGateHp: 0.40)
    };

    private readonly Random rng;
    public AlpineCastellanDef Castellan { get; }
    public List<AlpineShopItemDef> EquippedItems { get; } = new();
    public HashSet<AlpineRelicId> Relics { get; } = new();
    public Dictionary<AlpineTag, int> TagCounts { get; } = new();
    public List<AlpineShopOffer> Offers { get; } = new();

    public int RerollsThisWave { get; private set; }
    public int Currency { get; set; } = 68;
    public int BonusBallistas { get; private set; }
    public int BonusDefenders { get; private set; }
    public int BonusRockslideDamage { get; private set; }
    public int BonusMillstones { get; private set; }
    public double BonusPitchPower { get; private set; }
    public double BonusWaterForce { get; private set; }
    public double BonusKnockback { get; private set; }
    public double BonusGateHp { get; private set; }

    public AlpineBuildState(AlpineCastellanId castellanId, uint seed)
    {
        rng = new Random(unchecked((int)(seed * 2246822519u + (uint)castellanId * 3266489917u + 17u)));
        Castellan = Castellans.First(c => c.Id == castellanId);
        foreach (AlpineTag t in Enum.GetValues<AlpineTag>())
            TagCounts[t] = 0;

        // Signature starting relics per Castellan for immediate archetype identity
        switch (castellanId)
        {
            case AlpineCastellanId.AvalancheWarden:
                Relics.Add(AlpineRelicId.DoubleChute);
                Relics.Add(AlpineRelicId.RubbleThorns);
                AddTagCount(AlpineTag.Avalanche, 2);
                break;
            case AlpineCastellanId.GlacierEngineer:
                Relics.Add(AlpineRelicId.GlacialRunoff);
                Relics.Add(AlpineRelicId.SnowmeltSurge);
                AddTagCount(AlpineTag.Hydraulic, 2);
                break;
            case AlpineCastellanId.CliffAlchemist:
                Relics.Add(AlpineRelicId.OilOnWaterfall);
                AddTagCount(AlpineTag.Pyro, 2);
                break;
            case AlpineCastellanId.ViaductMarshal:
                Relics.Add(AlpineRelicId.CounterweightFury);
                Relics.Add(AlpineRelicId.BottomlessChasm);
                AddTagCount(AlpineTag.Abyss, 2);
                break;
            case AlpineCastellanId.EyrieArchitect:
                Relics.Add(AlpineRelicId.KillBoxSlits);
                AddTagCount(AlpineTag.Bastion, 2);
                break;
        }

        RollOffers(keepLocked: false);
    }

    public static AlpineCastellanDef GetDef(AlpineCastellanId id) => Castellans.First(c => c.Id == id);

    public bool HasRelic(AlpineRelicId r) => Relics.Contains(r);

    public int CurrentRerollCost => RerollCosts[Math.Min(RerollsThisWave, RerollCosts.Length - 1)];

    /// <summary>Tiered Brotato tag synergy bonus: 0 (&lt;2), 1 (2+), 2 (4+), or 3 (6+).</summary>
    public int SynergyTier(AlpineTag tag)
    {
        int c = TagCounts.TryGetValue(tag, out int v) ? v : 0;
        return c >= 6 ? 3 : c >= 4 ? 2 : c >= 2 ? 1 : 0;
    }

    public void OnNextWaveBuildPhase(int waveReward)
    {
        Currency += waveReward;
        RerollsThisWave = 0;
        RollOffers(keepLocked: true);
    }

    public bool ToggleLock(int index)
    {
        if (index < 0 || index >= Offers.Count || Offers[index].Purchased) return false;
        Offers[index].Locked = !Offers[index].Locked;
        return true;
    }

    public bool Reroll()
    {
        int cost = CurrentRerollCost;
        if (Currency < cost) return false;
        Currency -= cost;
        RerollsThisWave++;
        RollOffers(keepLocked: true);
        return true;
    }

    public bool Buy(int index)
    {
        if (index < 0 || index >= Offers.Count) return false;
        var offer = Offers[index];
        if (offer.Purchased || Currency < offer.Item.Cost) return false;
        if (EquippedItems.Count >= MaxSlots) return false;

        Currency -= offer.Item.Cost;
        offer.Purchased = true;
        offer.Locked = false;
        ApplyItem(offer.Item);
        return true;
    }

    public void ApplyItem(AlpineShopItemDef item)
    {
        EquippedItems.Add(item);
        AddTagCount(item.PrimaryTag, 1);
        if (item.SecondaryTag is { } st) AddTagCount(st, 1);
        if (item.Relic is { } r) Relics.Add(r);
        BonusBallistas += item.BonusBallistas;
        BonusDefenders += item.BonusDefenders;
        BonusRockslideDamage += item.BonusRockslideDamage;
        BonusMillstones += item.BonusMillstones;
        BonusPitchPower += item.BonusPitchPower;
        BonusWaterForce += item.BonusWaterForce;
        BonusKnockback += item.BonusKnockback;
        BonusGateHp += item.BonusGateHp;
    }

    private void AddTagCount(AlpineTag tag, int delta)
    {
        TagCounts[tag] = (TagCounts.TryGetValue(tag, out int cur) ? cur : 0) + delta;
    }

    private bool IsAllowedForCastellan(AlpineShopItemDef item)
    {
        if (item.Relic is { } r && Relics.Contains(r)) return false;
        if (item.PrimaryTag == AlpineTag.Hydraulic && !Castellan.AllowSluices) return false;
        if (item.PrimaryTag == AlpineTag.Pyro && !Castellan.AllowPitch) return false;
        if (item.PrimaryTag == AlpineTag.Avalanche && !Castellan.AllowRockslides && !Castellan.AllowMillstones) return false;
        if (item.BonusBallistas > 0 && !Castellan.AllowBallistas) return false;
        if (item.BonusDefenders > 0 && !Castellan.AllowStaffDefenders) return false;
        if (item.Relic == AlpineRelicId.KillBoxSlits && !Castellan.AllowBallistas) return false;
        if (item.Relic is AlpineRelicId.LivingScree or AlpineRelicId.RubbleThorns or AlpineRelicId.DoubleChute && !Castellan.AllowRockslides) return false;
        if (item.Relic == AlpineRelicId.MountainEcho && !Castellan.AllowPitch) return false;
        if (item.Relic == AlpineRelicId.OilOnWaterfall && !Castellan.AllowPitch) return false;
        if (item.Relic == AlpineRelicId.FriendlyFireMagnet && !Castellan.AllowStaffDefenders) return false;
        if (item.Relic == AlpineRelicId.OneWayBridges && !Castellan.AllowBridgeDrops) return false;
        return true;
    }

    private void RollOffers(bool keepLocked)
    {
        var locked = keepLocked
            ? Offers.Where(o => o.Locked && !o.Purchased).ToList()
            : new List<AlpineShopOffer>();

        var pool = Catalog.Where(IsAllowedForCastellan).ToList();
        if (pool.Count == 0)
            pool = Catalog.Where(i => !i.Relic.HasValue && IsAllowedForCastellan(i)).ToList();
        if (pool.Count == 0)
            pool = Catalog.Where(i => i.Relic == null || !Relics.Contains(i.Relic.Value)).ToList();

        var next = new List<AlpineShopOffer>(4);
        foreach (var lo in locked)
            if (next.Count < 4) next.Add(lo);

        int guard = 0;
        while (next.Count < 4 && pool.Count > 0 && guard++ < 48)
        {
            var pick = pool[rng.Next(pool.Count)];
            if (next.Any(o => o.Item.Id == pick.Id) && guard < 24) continue;
            next.Add(new AlpineShopOffer { Item = pick });
        }

        Offers.Clear();
        Offers.AddRange(next);
    }
}
