using g3;

namespace LanternLane.Vigil.Core.Siege;

public enum CastellanTrait
{
    Cautious = 0,
    Hothead = 1,
    Engineer = 2
}

/// <summary>
/// Deterministic decision policy for <see cref="SiegeMode.SiegeWorks"/>.
/// Used for headless simulations, CI smoke checks, and optional hands-free watch mode.
/// </summary>
public interface ISiegeWorksPolicy
{
    string Name { get; }
    void ConfigureForCycle(SiegeSimulation sim, SiegeWorksState works);
    HeraldChoice ChooseHerald(SiegeSimulation sim, SiegeWorksState works, Random rng);
    void ResolveDraft(SiegeSimulation sim, SiegeWorksState works, Random rng);
    void ResolveBuild(SiegeSimulation sim, SiegeWorksState works, Random rng);
    void StepDiggingActions(SiegeSimulation sim, SiegeWorksState works, Random rng, SiegeStepEvents events);
    bool ChooseCrisisOrder(SiegeSimulation sim, SiegeWorksState works, SiegeCrisisState crisis, Random rng);
}

/// <summary>Idle baseline policy: disables Commander, never counter-works, skips drafts and upgrades. Must win 0%.</summary>
public sealed class IdleSiegeWorksPolicy : ISiegeWorksPolicy
{
    public string Name => "sw-idle";

    public void ConfigureForCycle(SiegeSimulation sim, SiegeWorksState works)
    {
        sim.Commander.Enabled = false;
    }

    public HeraldChoice ChooseHerald(SiegeSimulation sim, SiegeWorksState works, Random rng) =>
        works.Gold >= works.Parley.TributeCost ? HeraldChoice.PayTribute : HeraldChoice.Refuse;

    public void ResolveDraft(SiegeSimulation sim, SiegeWorksState works, Random rng)
    {
        works.ApplyDraftSkip();
    }

    public void ResolveBuild(SiegeSimulation sim, SiegeWorksState works, Random rng)
    {
        // Intentionally never builds or upgrades.
    }

    public void StepDiggingActions(SiegeSimulation sim, SiegeWorksState works, Random rng, SiegeStepEvents events)
    {
        // Intentionally never triggers sluices or counter-works.
    }

    public bool ChooseCrisisOrder(SiegeSimulation sim, SiegeWorksState works, SiegeCrisisState crisis, Random rng) =>
        crisis.Kind != SiegeCrisisKind.EnemiesAtGate;
}

/// <summary>Seeded random policy across all legal Herald, Draft, BuildSpot, Crisis, and Doctrine choices.</summary>
public sealed class RandomSiegeWorksPolicy : ISiegeWorksPolicy
{
    public string Name => "sw-random";

    public void ConfigureForCycle(SiegeSimulation sim, SiegeWorksState works)
    {
        sim.Commander.Enabled = true;
    }

    public HeraldChoice ChooseHerald(SiegeSimulation sim, SiegeWorksState works, Random rng)
    {
        var legal = new List<HeraldChoice> { HeraldChoice.Refuse, HeraldChoice.ExchangePrisoners };
        if (works.Gold >= works.Parley.TributeCost) legal.Add(HeraldChoice.PayTribute);
        var pick = legal[rng.Next(legal.Count)];
        sim.Commander.Doctrine = (SiegeDoctrine)rng.Next(4);
        return pick;
    }

    public void ResolveDraft(SiegeSimulation sim, SiegeWorksState works, Random rng)
    {
        var affordable = new List<int>();
        for (int i = 0; i < works.Parley.Offers.Count; i++)
            if (!works.Parley.Offers[i].Purchased && works.Gold >= works.Parley.Offers[i].Card.Cost)
                affordable.Add(i);

        if (affordable.Count > 0 && rng.Next(3) != 0)
            works.ApplyDraftPick(affordable[rng.Next(affordable.Count)]);
        else
            works.ApplyDraftSkip();
    }

    public void ResolveBuild(SiegeSimulation sim, SiegeWorksState works, Random rng)
    {
        var spots = works.BuildSpots.Where(s => !s.IsUpgraded).ToList();
        if (spots.Count == 0) return;
        if (rng.Next(2) == 0) return;
        var spot = spots[rng.Next(spots.Count)];
        var path = rng.Next(2) == 0 ? BuildSpotPath.PathA : BuildSpotPath.PathB;
        works.TryUpgradeBuildSpot(spot.Index, path, sim);
    }

    public void StepDiggingActions(SiegeSimulation sim, SiegeWorksState works, Random rng, SiegeStepEvents events)
    {
        // Occasionally opens a dam if a trench gets close to the moat.
        if (rng.Next(600) == 0)
        {
            var close = works.Trenches.FirstOrDefault(t => t.Active && t.HeadXY.Length < 250.0);
            if (close != null)
            {
                bool nw = close.Flank is FlankDir.North or FlankDir.West;
                if (nw && !sim.NwDamBreached) sim.ToggleNorthwestDam(events);
                else if (!nw && !sim.SeDamBreached) sim.ToggleSoutheastDam(events);
            }
        }
    }

    public bool ChooseCrisisOrder(SiegeSimulation sim, SiegeWorksState works, SiegeCrisisState crisis, Random rng) =>
        rng.Next(2) == 0;
}

/// <summary>
/// Doctrine- and tag-guided autonomous policy for balanced or pure-tag simulation profiles.
/// </summary>
public sealed class FocusedSiegeWorksPolicy : ISiegeWorksPolicy
{
    public string Name { get; }
    public SiegeDoctrine Doctrine { get; }
    public CastellanTrait Trait { get; }
    public SiegeTag? PrimaryTag { get; }
    public SiegeTag? SecondaryTag { get; }
    public bool PureSingleTag { get; }

    public FocusedSiegeWorksPolicy(
        string name,
        SiegeDoctrine doctrine,
        CastellanTrait trait,
        SiegeTag? primaryTag = null,
        SiegeTag? secondaryTag = null,
        bool pureSingleTag = false)
    {
        Name = name;
        Doctrine = doctrine;
        Trait = trait;
        PrimaryTag = primaryTag;
        SecondaryTag = secondaryTag;
        PureSingleTag = pureSingleTag;
    }

    public static FocusedSiegeWorksPolicy CreateBalanced() =>
        new("sw-balanced", SiegeDoctrine.Balanced, CastellanTrait.Cautious, SiegeTag.Stone, SiegeTag.Water, pureSingleTag: false);

    public static FocusedSiegeWorksPolicy CreatePureTag(string name, SiegeDoctrine doctrine, CastellanTrait trait, SiegeTag tag) =>
        new(name, doctrine, trait, tag, null, pureSingleTag: true);

    public void ConfigureForCycle(SiegeSimulation sim, SiegeWorksState works)
    {
        sim.Commander.Enabled = true;
        sim.Commander.Doctrine = Doctrine;
        var lead = works.Trenches.FirstOrDefault(t => t.Active);
        sim.Commander.FocusFlank = works.Trenches.Count(t => t.Active) == 1 && lead != null ? lead.Flank : null;
    }

    public HeraldChoice ChooseHerald(SiegeSimulation sim, SiegeWorksState works, Random rng)
    {
        if (works.Lieutenants.Any(l => l.Alive && l.Captured))
            return HeraldChoice.ExchangePrisoners;

        if (PureSingleTag)
        {
            if (PrimaryTag == SiegeTag.Earthworks && sim.Waves.KeepHp < 70.0 && works.Gold >= works.Parley.TributeCost)
                return HeraldChoice.PayTribute;
            return sim.Waves.AliveDefenderCount < 6 ? HeraldChoice.ExchangePrisoners : HeraldChoice.Refuse;
        }

        if (Trait == CastellanTrait.Cautious && sim.Waves.KeepHp < 65.0 && works.Gold >= works.Parley.TributeCost)
            return HeraldChoice.PayTribute;
        if (Trait == CastellanTrait.Hothead && sim.Waves.KeepHp >= 45.0)
            return HeraldChoice.Refuse;
        if (Trait == CastellanTrait.Engineer && sim.Waves.AliveDefenderCount < 8)
            return HeraldChoice.ExchangePrisoners;
        if (sim.Waves.KeepHp < 55.0 && works.Gold >= works.Parley.TributeCost)
            return HeraldChoice.PayTribute;
        if (sim.Waves.AliveDefenderCount < 6)
            return HeraldChoice.ExchangePrisoners;
        if (works.GarrisonMorale < 75.0 || sim.Waves.KeepHp >= 80.0)
            return HeraldChoice.Refuse;
        return HeraldChoice.ExchangePrisoners;
    }

    public void ResolveDraft(SiegeSimulation sim, SiegeWorksState works, Random rng)
    {
        int bestIdx = -1;
        int bestScore = int.MinValue;
        for (int i = 0; i < works.Parley.Offers.Count; i++)
        {
            var offer = works.Parley.Offers[i];
            if (offer.Purchased || works.Gold < offer.Card.Cost) continue;
            if (PureSingleTag && PrimaryTag.HasValue
                && offer.Card.PrimaryTag != PrimaryTag.Value
                && offer.Card.SecondaryTag != PrimaryTag.Value)
                continue;
            int score = ScoreCard(offer.Card);
            if (score <= 0 && PureSingleTag) continue;
            if (score > bestScore)
            {
                bestScore = score;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0)
            works.ApplyDraftPick(bestIdx);
        else
            works.ApplyDraftSkip();
    }

    public void ResolveBuild(SiegeSimulation sim, SiegeWorksState works, Random rng)
    {
        int maxUpgrades = PureSingleTag ? 1 : 2;
        for (int step = 0; step < maxUpgrades; step++)
        {
            BuildSpot? bestSpot = null;
            BuildSpotPath bestPath = BuildSpotPath.None;
            int bestScore = 0;

            foreach (var spot in works.BuildSpots)
            {
                if (spot.IsUpgraded) continue;
                foreach (BuildSpotPath path in new[] { BuildSpotPath.PathA, BuildSpotPath.PathB })
                {
                    if (works.Gold < spot.UpgradeCost(path)) continue;
                    int score = ScoreTags(spot.PathTags(path));
                    if (PureSingleTag && PrimaryTag.HasValue && !spot.PathTags(path).Contains(PrimaryTag.Value))
                        continue;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestSpot = spot;
                        bestPath = path;
                    }
                }
            }

            if (bestSpot == null || bestPath == BuildSpotPath.None)
                break;
            works.TryUpgradeBuildSpot(bestSpot.Index, bestPath, sim);
        }
    }

    public void StepDiggingActions(SiegeSimulation sim, SiegeWorksState works, Random rng, SiegeStepEvents events)
    {
        // Prefer destroying a boss siege engine early via Sortie when affordable.
        var bossTrench = works.Trenches.FirstOrDefault(t => t.Active && t.BossKind != TrenchBossKind.None && !t.BossDestroyed && t.HeadXY.Length <= 280.0);
        if (bossTrench != null && works.Gold >= SiegeWorksState.CounterWorkSortieCost + 20)
        {
            if (works.TryCounterWorkSortie(bossTrench.Id, sim, events))
                return;
        }

        // Earthworks focus uses discounted counter-mines when affordable.
        if (PrimaryTag == SiegeTag.Earthworks && works.Gold >= works.GetCounterWorkMineCost() + 26)
        {
            var close = works.Trenches.FirstOrDefault(t => t.Active && t.HeadXY.Length <= 255.0);
            if (close != null && works.TryCounterWorkMine(close.Id, sim, events))
                return;
        }

        bool waterFocus = !PureSingleTag || PrimaryTag == SiegeTag.Water;
        if (!waterFocus) return;

        foreach (var tr in works.Trenches)
        {
            if (!tr.Active || tr.HeadXY.Length > 285.0) continue;
            bool nw = tr.Flank is FlankDir.North or FlankDir.West;
            if (works.TryDivertSluiceToTrench(tr.Id, sim, events))
                continue;
            if (tr.HeadXY.Length <= 265.0 && sim.Water.ReservoirChargeFraction(nw) >= 0.60)
            {
                if (nw && !sim.NwDamBreached) sim.ToggleNorthwestDam(events);
                else if (!nw && !sim.SeDamBreached) sim.ToggleSoutheastDam(events);
            }
        }
    }

    public bool ChooseCrisisOrder(SiegeSimulation sim, SiegeWorksState works, SiegeCrisisState crisis, Random rng) =>
        Trait switch
        {
            CastellanTrait.Cautious => crisis.Kind != SiegeCrisisKind.EnemiesAtGate,
            CastellanTrait.Hothead => crisis.Kind == SiegeCrisisKind.EnemiesAtGate,
            CastellanTrait.Engineer => crisis.Kind == SiegeCrisisKind.LieutenantInDanger,
            _ => true
        };

    private int ScoreCard(SiegeWorksCardDef card)
    {
        int score = 0;
        if (PrimaryTag.HasValue && (card.PrimaryTag == PrimaryTag.Value || card.SecondaryTag == PrimaryTag.Value))
            score += 10;
        if (SecondaryTag.HasValue && (card.PrimaryTag == SecondaryTag.Value || card.SecondaryTag == SecondaryTag.Value))
            score += 6;
        if (!PureSingleTag)
            score += 2;
        if (card.SecondaryTag.HasValue && score > 0)
            score += 2;
        score += TraitPreferenceBonus(card.PrimaryTag);
        return score;
    }

    private int ScoreTags(SiegeTag[] tags)
    {
        int score = PureSingleTag ? 0 : 2;
        foreach (var t in tags)
        {
            if (PrimaryTag.HasValue && t == PrimaryTag.Value) score += 10;
            if (SecondaryTag.HasValue && t == SecondaryTag.Value) score += 6;
            score += TraitPreferenceBonus(t);
        }
        return score;
    }

    private int TraitPreferenceBonus(SiegeTag tag) => Trait switch
    {
        CastellanTrait.Cautious when tag is SiegeTag.Stone or SiegeTag.Archery => 1,
        CastellanTrait.Hothead when tag is SiegeTag.Fire or SiegeTag.Gravity => 1,
        CastellanTrait.Engineer when tag is SiegeTag.Earthworks or SiegeTag.Water => 1,
        _ => 0
    };
}
