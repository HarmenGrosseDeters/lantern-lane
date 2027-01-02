namespace LanternLane.Vigil.Core.Stillwacht;

/// <summary>
/// Deterministic 32-bit LCG PRNG matching the JavaScript verification harness so runs and Undo are 100% reproducible.
/// </summary>
public sealed class StillwachtRng
{
    public uint State { get; set; }

    public StillwachtRng(uint seed)
    {
        State = seed == 0 ? 1u : seed;
    }

    public double NextDouble()
    {
        unchecked
        {
            State = State * 1664525u + 1013904223u;
        }
        return State / 4294967296.0;
    }

    public int NextInt(int maxExclusive) => maxExclusive <= 1 ? 0 : (int)(NextDouble() * maxExclusive);
}

public sealed class WeaponSlot
{
    public required WeaponDef Def { get; init; }
    public bool Used { get; set; }
    public int BonusDmg { get; set; }
    public int NoiseMod { get; set; }
    public List<string> Mods { get; init; } = [];

    public WeaponSlot Clone() => new()
    {
        Def = Def,
        Used = Used,
        BonusDmg = BonusDmg,
        NoiseMod = NoiseMod,
        Mods = [.. Mods]
    };
}

public sealed class HeroUnit
{
    public required HeroDef Def { get; init; }
    public string Id => Def.Id;
    public string Name => Def.Name;
    public int MaxHp { get; set; }
    public int Hp { get; set; }
    public int Armor { get; set; }
    public int Block { get; set; }
    public int Dodge { get; set; }
    public int Bleed { get; set; }
    public bool Acted { get; set; }
    public bool ChargedHeavy { get; set; }
    public string? QuirkId { get; set; }
    public List<WeaponSlot> Weapons { get; init; } = [];

    public HeroUnit Clone() => new()
    {
        Def = Def,
        MaxHp = MaxHp,
        Hp = Hp,
        Armor = Armor,
        Block = Block,
        Dodge = Dodge,
        Bleed = Bleed,
        Acted = Acted,
        ChargedHeavy = ChargedHeavy,
        QuirkId = QuirkId,
        Weapons = Weapons.Select(w => w.Clone()).ToList()
    };
}

public sealed class EnemyIntent
{
    public required EnemyIntentKind Kind { get; init; }
    public int TargetSlot { get; init; }
    public int Dmg { get; init; }
    public int NoiseAdd { get; init; }
    public int BlkSelf { get; init; }
    public int BlkAll { get; init; }
    public int Bleed { get; init; }
    public bool BloodTrail { get; init; }
    public bool IsAlarm { get; init; }
    public bool NoSummon { get; init; }
    public required string Label { get; init; }

    public EnemyIntent Clone() => new()
    {
        Kind = Kind,
        TargetSlot = TargetSlot,
        Dmg = Dmg,
        NoiseAdd = NoiseAdd,
        BlkSelf = BlkSelf,
        BlkAll = BlkAll,
        Bleed = Bleed,
        BloodTrail = BloodTrail,
        IsAlarm = IsAlarm,
        NoSummon = NoSummon,
        Label = Label
    };
}

public sealed class EnemyUnit
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string Name { get; init; }
    public int Hp { get; set; }
    public int MaxHp { get; set; }
    public int Atk { get; set; }
    public int Armor { get; set; }
    public int MaxArmor { get; set; }
    public bool IsBoss { get; init; }
    public required string ColorHex { get; init; }
    public required string[] Pattern { get; init; }
    public int TurnIdx { get; set; }
    public bool IsReinforcement { get; init; }
    public int Riposte { get; set; }
    public bool Alarmed { get; set; }
    public bool Sabotaged { get; set; }
    public bool Extinguished { get; set; }
    public int ImmunityDisabledUntilTurn { get; set; }
    public bool SpilledOnDeath { get; set; }
    public int Block { get; set; }
    public int Bleed { get; set; }
    public string? BleedBy { get; set; }
    public bool BleedByAp { get; set; }
    public int Burn { get; set; }
    public bool Oil { get; set; }
    public string? OilBy { get; set; }
    public bool OilByAp { get; set; }
    public bool Mark { get; set; }
    public string? MarkBy { get; set; }
    public bool MarkByAp { get; set; }
    public bool Silenced { get; set; }
    public bool Slipped { get; set; }
    public bool Stunned { get; set; }
    public bool CoverBroken { get; set; }
    public string? ImmuneReaction { get; set; }
    public string? LastHitReaction { get; set; }
    public EnemyIntent? Intent { get; set; }
    public EnemyIntent? NextIntent { get; set; }

    public EnemyUnit Clone() => new()
    {
        Id = Id,
        Kind = Kind,
        Name = Name,
        Hp = Hp,
        MaxHp = MaxHp,
        Atk = Atk,
        Armor = Armor,
        MaxArmor = MaxArmor,
        IsBoss = IsBoss,
        ColorHex = ColorHex,
        Pattern = Pattern,
        TurnIdx = TurnIdx,
        IsReinforcement = IsReinforcement,
        Riposte = Riposte,
        Alarmed = Alarmed,
        Sabotaged = Sabotaged,
        Extinguished = Extinguished,
        ImmunityDisabledUntilTurn = ImmunityDisabledUntilTurn,
        SpilledOnDeath = SpilledOnDeath,
        Block = Block,
        Bleed = Bleed,
        BleedBy = BleedBy,
        BleedByAp = BleedByAp,
        Burn = Burn,
        Oil = Oil,
        OilBy = OilBy,
        OilByAp = OilByAp,
        Mark = Mark,
        MarkBy = MarkBy,
        MarkByAp = MarkByAp,
        Silenced = Silenced,
        Slipped = Slipped,
        Stunned = Stunned,
        CoverBroken = CoverBroken,
        ImmuneReaction = ImmuneReaction,
        LastHitReaction = LastHitReaction,
        Intent = Intent?.Clone(),
        NextIntent = NextIntent?.Clone()
    };
}

public sealed class AlleyPropState
{
    public required AlleyPropDef Def { get; init; }
    public string Id => Def.Id;
    public string Code => Def.Code;
    public string Name => Def.Name;
    public string Desc => Def.Desc;
    public bool Triggered { get; set; }
    public bool Released { get; set; }

    public AlleyPropState Clone() => new()
    {
        Def = Def,
        Triggered = Triggered,
        Released = Released
    };
}

public sealed record RatSwarmTarget(bool IsEnemy, EnemyUnit? Enemy, HeroUnit? Hero)
{
    public string Name => IsEnemy ? Enemy!.Name : Hero!.Name;
    public int Hp => IsEnemy ? Enemy!.Hp : Hero!.Hp;
    public string UnitId => IsEnemy ? Enemy!.Id : $"h_{Hero!.Id}";
}

public sealed class CombatState
{
    public required MapNode Node { get; init; }
    public required VenueDef Venue { get; init; }
    public List<EnemyUnit> Enemies { get; init; } = [];
    public required AlleyPropState Prop { get; init; }
    public int Turn { get; set; } = 1;
    public bool IsBoss { get; init; }
    public int Noise { get; set; }
    public int PeakNoise { get; set; }
    public int Ap { get; set; } = 3;
    public int MaxAp { get; set; } = 3;
    public bool Ambush { get; init; }
    public bool NextTurnDodgeAp { get; set; }
    public int SelectedHero { get; set; }
    public int SelectedEnemy { get; set; }
    public bool SelectedProp { get; set; }
    public int SwapsUsed { get; set; }
    public bool SwappedThisCombat { get; set; }
    public bool FirstAttackDone { get; set; }
    public bool FirstLoudDone { get; set; }
    public bool ChainApUsed { get; set; }
    public int ReactionsThisTurn { get; set; }
    public bool Spawned4 { get; set; }
    public bool Spawned8 { get; set; }
    public bool Spawned12 { get; set; }
    public List<string> Log { get; init; } = [];

    public CombatState Clone() => new()
    {
        Node = Node,
        Venue = Venue,
        Enemies = Enemies.Select(e => e.Clone()).ToList(),
        Prop = Prop.Clone(),
        Turn = Turn,
        IsBoss = IsBoss,
        Noise = Noise,
        PeakNoise = PeakNoise,
        Ap = Ap,
        MaxAp = MaxAp,
        Ambush = Ambush,
        NextTurnDodgeAp = NextTurnDodgeAp,
        SelectedHero = SelectedHero,
        SelectedEnemy = SelectedEnemy,
        SelectedProp = SelectedProp,
        SwapsUsed = SwapsUsed,
        SwappedThisCombat = SwappedThisCombat,
        FirstAttackDone = FirstAttackDone,
        FirstLoudDone = FirstLoudDone,
        ChainApUsed = ChainApUsed,
        ReactionsThisTurn = ReactionsThisTurn,
        Spawned4 = Spawned4,
        Spawned8 = Spawned8,
        Spawned12 = Spawned12,
        Log = [.. Log]
    };
}

public sealed class MapNode
{
    public required string Id { get; init; }
    public int Row { get; init; }
    public int Col { get; init; }
    public MapNodeKind OrigKind { get; init; }
    public MapNodeKind Kind { get; set; }
    public string? SabotageId { get; init; }
    public string VenueId { get; set; } = "";
    public MapNodeStatus Status { get; set; } = MapNodeStatus.Calm;
    public List<string> Next { get; init; } = [];
    public bool Visited { get; set; }
}

public sealed class ActMap
{
    public int Act { get; init; }
    public List<List<MapNode>> Rows { get; init; } = [];
    public string? CurrentNodeId { get; set; }
}

public sealed class RewardOption
{
    public required string Id { get; init; }
    public required string Kind { get; init; } // "weapon", "relic", "gold_heal"
    public WeaponDef? Weapon { get; init; }
    public RelicDef? Relic { get; init; }
    public int Gold { get; init; }
    public int Heal { get; init; }
}

public sealed class RewardState
{
    public bool QuietWin { get; init; }
    public bool AlarmWin { get; init; }
    public bool IsWarehouse { get; init; }
    public int PeakNoise { get; init; }
    public int RoomGold { get; init; }
    public int RoomXp { get; init; }
    public int PrevUnrest { get; init; }
    public List<RewardOption> Choices { get; init; } = [];
    public bool Picked { get; set; }
    public string Toast { get; set; } = "";
}

public sealed class ShopOffer
{
    public required string Id { get; init; }
    public required string Kind { get; init; } // "weapon", "relic"
    public WeaponDef? Weapon { get; init; }
    public RelicDef? Relic { get; init; }
    public int Cost { get; init; }
    public bool Bought { get; set; }
}

public sealed class ShopState
{
    public List<ShopOffer> Offers { get; init; } = [];
    public bool IsBlackMarket { get; init; }
    public bool BribeUsed { get; set; }
    public bool ModUsed { get; set; }
    public bool HealUsed { get; set; }
    public bool QuirkUsed { get; set; }
    public int InspectHero { get; set; }
    public string Toast { get; set; } = "";
}

public sealed class ModPickerState
{
    public StillwachtScreen ReturnScreen { get; init; }
    public int HeroIdx { get; set; }
    public int WeaponIdx { get; set; }
    public List<WeaponModDef> Options { get; set; } = [];
}

public sealed class QuirkPickerState
{
    public StillwachtScreen ReturnScreen { get; init; }
    public int HeroIdx { get; set; }
    public List<QuirkDef> Options { get; set; } = [];
}

public sealed class CampState
{
    public bool Done { get; set; }
    public string Message { get; set; } = "";
}

public sealed class SabotageState
{
    public required SabotageDef Def { get; init; }
    public string? Result { get; set; }
}

public sealed class MysteryState
{
    public required EventDef Event { get; init; }
    public string? Result { get; set; }
}

public sealed class WeaponPreview
{
    public int Dmg { get; init; }
    public int BaseNoise { get; init; }
    public int ReactionNoise { get; init; }
    public int Noise => BaseNoise + ReactionNoise;
    public int ResonanceAdd { get; init; }
    public bool UsesHeavyCharge { get; init; }
    public bool UsedMuffledShot { get; init; }
    public int ExtraArmorBreak { get; init; }
    public bool EchoSilenceHush { get; init; }
    public List<string> Reactions { get; init; } = [];
    public List<string> BlockedByImmunity { get; init; } = [];
    public int ExtraAoe { get; init; }
    public int ExtraBurn { get; init; }
    public int ExtraBleed { get; init; }
    public bool Silences { get; init; }
    public bool Slips { get; init; }
    public bool GrantsChainAp { get; init; }
    public string? PropHint { get; init; }
}

public sealed record StillwachtVisualEvent(
    StillwachtVisualEventKind Kind,
    string SourceId,
    string TargetId,
    string Text,
    string ColorHex,
    int Amount = 0);

public sealed record CombatUndoSnapshot(
    CombatState Combat,
    List<HeroUnit> Party,
    uint RngState,
    int NextEntityId);

public sealed class StillwachtState
{
    public StillwachtScreen Screen { get; set; } = StillwachtScreen.Select;
    public List<string> PickedIds { get; } = ["bellringer", "ashwitch", "nightblade"];
    public List<HeroUnit> Party { get; set; } = [];
    public List<RelicDef> Relics { get; } = [];
    public List<TalentDef> Talents { get; } = [];
    public List<string> ActSabotages { get; } = [];
    public int Gold { get; set; } = 32;
    public int Xp { get; set; }
    public int Level { get; set; } = 1;
    public int Unrest { get; set; }
    public int Act { get; set; } = 1;
    public int NodesCleared { get; set; }
    public int QuietClears { get; set; }
    public int AlarmClears { get; set; }
    public bool NextAmbush { get; set; }
    public bool NextSilentBonus { get; set; }
    public bool NextMarkAll { get; set; }
    public uint RunSeed { get; set; } = 101;
    public List<string> ActVisitedVenues { get; } = [];
    public string? LastVenueId { get; set; }
    public List<string> SeenEvents { get; } = [];
    public string? LastEventId { get; set; }
    public List<List<TalentDef>> PendingTalents { get; } = [];
    public ActMap? Map { get; set; }
    public CombatState? Combat { get; set; }
    public RewardState? Reward { get; set; }
    public ShopState? Shop { get; set; }
    public CampState? Camp { get; set; }
    public SabotageState? Sabotage { get; set; }
    public MysteryState? Mystery { get; set; }
    public ModPickerState? ModPicker { get; set; }
    public QuirkPickerState? QuirkPicker { get; set; }
    public Dictionary<string, List<WeaponModDef>> ModCache { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<QuirkDef>> QuirkCache { get; } = new(StringComparer.Ordinal);
    public List<string> MapEvents { get; } = [];
    public List<CombatUndoSnapshot> UndoStack { get; } = [];
}
