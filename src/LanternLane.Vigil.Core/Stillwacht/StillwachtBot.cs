namespace LanternLane.Vigil.Core.Stillwacht;

public enum StillwachtBotStrategy
{
    Loud,
    Wait,
    Solo,
    Mixed
}

public sealed record StillwachtRunSummary(bool Won, int Act, int QuietClears, int AlarmClears, int NodesCleared, int TurnsPlayed);

/// <summary>
/// Automated Stillwacht player implementing all 4 benchmark strategies (Loud, Wait, Solo, Mixed)
/// and step-by-step demo/smoke execution for CI and tests.
/// </summary>
public static class StillwachtBot
{
    public static StillwachtRunSummary RunFullSimulation(
        StillwachtBotStrategy strategy,
        IReadOnlyList<string> heroes,
        uint seed,
        Action<StillwachtEngine>? onStep = null)
    {
        var eng = new StillwachtEngine(seed);
        eng.StartRun(seed, heroes);
        int guard = 0;
        int totalTurns = 0;

        while (guard++ < 160)
        {
            onStep?.Invoke(eng);
            var s = eng.State;
            if (s.Screen == StillwachtScreen.Victory)
                return new StillwachtRunSummary(true, 2, s.QuietClears, s.AlarmClears, s.NodesCleared, totalTurns);
            if (s.Screen == StillwachtScreen.Defeat)
                return new StillwachtRunSummary(false, s.Act, s.QuietClears, s.AlarmClears, s.NodesCleared, totalTurns);

            if (s.Screen == StillwachtScreen.Combat)
            {
                int turns = 0;
                while (s.Screen == StillwachtScreen.Combat && turns++ < 35)
                {
                    PlayTurn(eng, strategy);
                    totalTurns++;
                    onStep?.Invoke(eng);
                }
                if (s.Screen == StillwachtScreen.Combat)
                    return new StillwachtRunSummary(false, s.Act, s.QuietClears, s.AlarmClears, s.NodesCleared, totalTurns);
            }
            else
            {
                StepNonCombat(eng, strategy);
            }
        }
        return new StillwachtRunSummary(false, eng.State.Act, eng.State.QuietClears, eng.State.AlarmClears, eng.State.NodesCleared, totalTurns);
    }

    /// <summary>Executes a single tactical decision (one weapon use, end turn, or non-combat screen action) for live Godot --demo.</summary>
    public static void StepSingleDemoAction(StillwachtEngine eng, StillwachtBotStrategy strategy = StillwachtBotStrategy.Mixed)
    {
        var s = eng.State;
        if (s.Screen == StillwachtScreen.Select) { eng.StartRun(); return; }
        if (s.Screen is StillwachtScreen.Victory or StillwachtScreen.Defeat) return;
        if (s.Screen == StillwachtScreen.Combat)
        {
            if (!TrySingleCombatAction(eng, strategy)) eng.EndPlayerTurn();
            return;
        }
        StepNonCombat(eng, strategy);
    }

    public static void PlayTurn(StillwachtEngine eng, StillwachtBotStrategy strategy)
    {
        var c = eng.State.Combat;
        if (c is null) return;
        for (int step = 0; step < 8 && eng.State.Combat == c && c.Ap > 0; step++)
        {
            if (!TrySingleCombatAction(eng, strategy)) break;
        }
        if (eng.State.Combat == c) eng.EndPlayerTurn();
    }

    public static bool TrySingleCombatAction(StillwachtEngine eng, StillwachtBotStrategy strategy)
    {
        var s = eng.State;
        var c = s.Combat;
        if (c is null || c.Ap <= 0) return false;

        if (strategy == StillwachtBotStrategy.Wait)
        {
            if (c.Turn < 4) return false;
            int ti = eng.FindFirstTargetableEnemyIdx();
            if (ti < 0) return false;
            c.SelectedProp = false;
            c.SelectedEnemy = ti;
            for (int hi = 0; hi < s.Party.Count; hi++)
            {
                var h = s.Party[hi];
                if (h.Hp <= 0) continue;
                int wi = h.Weapons.FindIndex(w => !w.Used && w.Def.Noise <= 0 && w.Def.Dmg > 0);
                if (wi >= 0) return eng.UseWeapon(hi, wi);
            }
            return false;
        }

        if (strategy == StillwachtBotStrategy.Solo)
        {
            var h = s.Party[0];
            if (h.Hp <= 0) return false;
            int ti = eng.FindFirstTargetableEnemyIdx();
            if (ti < 0) return false;
            c.SelectedProp = false;
            c.SelectedEnemy = ti;
            int bestWi = -1;
            double bestSc = -1;
            for (int wi = 0; wi < h.Weapons.Count; wi++)
            {
                var w = h.Weapons[wi];
                if (w.Used || w.Def.Ap > c.Ap) continue;
                var pv = eng.PreviewWeapon(h, w, c.Enemies[ti]);
                double sc = pv.Dmg + (pv.Reactions.Count > 0 ? 15 : 0) + w.Def.BlockSelf * 0.5;
                if (sc > bestSc) { bestSc = sc; bestWi = wi; }
            }
            return bestWi >= 0 && eng.UseWeapon(0, bestWi);
        }

        if (strategy == StillwachtBotStrategy.Loud)
        {
            int ti = eng.FindFirstTargetableEnemyIdx();
            if (ti < 0) return false;
            c.SelectedProp = false;
            c.SelectedEnemy = ti;
            int bestHi = -1, bestWi = -1;
            double bestSc = double.NegativeInfinity;
            for (int hi = 0; hi < s.Party.Count; hi++)
            {
                var h = s.Party[hi];
                if (h.Hp <= 0) continue;
                for (int wi = 0; wi < h.Weapons.Count; wi++)
                {
                    var w = h.Weapons[wi];
                    if (w.Used || w.Def.Ap > c.Ap || w.Def.Noise < 0) continue;
                    var pv = eng.PreviewWeapon(h, w, c.Enemies[ti]);
                    double sc = w.Def.Noise * 12 + pv.Dmg + (w.Def.Target == WeaponTarget.All ? 8 : 0);
                    if (sc > bestSc) { bestSc = sc; bestHi = hi; bestWi = wi; }
                }
            }
            return bestHi >= 0 && eng.UseWeapon(bestHi, bestWi);
        }

        // MIXED TACTICAL PLAY
        var alive = c.Enemies.Select((e, i) => (Enemy: e, Index: i)).Where(x => x.Enemy.Hp > 0).ToList();
        var targetable = alive.Where(x => !eng.IsEnemyCovered(x.Enemy)).ToList();
        if (targetable.Count == 0) return false;

        var mid = s.Party.Count > 1 ? s.Party[1] : null;
        int midDamp = mid is not null && mid.Hp > 0 && !mid.Acted ? (mid.Def.PassiveId == "hush_mid" ? 2 : 1) : 0;
        int fl = eng.NoiseFloor(c.Turn, c.IsBoss);
        bool urgentAlarm = alive.Any(x => x.Enemy.Intent?.IsAlarm == true && !x.Enemy.Silenced && !x.Enemy.Stunned);

        int pickHi = -1, pickWi = -1, pickEi = -1;
        bool pickProp = false;
        double pickSc = double.NegativeInfinity;

        if (!c.Prop.Triggered)
        {
            int unoiledCount = alive.Count(x => !x.Enemy.Oil);
            bool activeTorch = alive.Any(x => x.Enemy.Kind == "torch" && !x.Enemy.Extinguished && !x.Enemy.Slipped && !x.Enemy.Silenced);
            for (int hi = 0; hi < s.Party.Count; hi++)
            {
                var h = s.Party[hi];
                if (h.Hp <= 0) continue;
                for (int wi = 0; wi < h.Weapons.Count; wi++)
                {
                    var w = h.Weapons[wi];
                    if (w.Used || w.Def.Ap > c.Ap || w.Def.Target == WeaponTarget.Self) continue;
                    c.SelectedProp = true;
                    var pv = eng.PreviewWeaponCard(h, w, targetable[0].Enemy);
                    c.SelectedProp = false;
                    bool willKeepQuiet = (c.Noise + pv.Noise - (hi == 1 ? 0 : midDamp)) <= 3 && fl <= 3;
                    double sc = 0;
                    if (c.Prop.Id == "prop_tar")
                    {
                        bool isFire = StillwachtEngine.WeaponTags(w).Contains("fire");
                        if (!isFire && unoiledCount >= 2 && pv.Noise <= 0) sc = 24 + unoiledCount * 6;
                        else if (isFire && alive.Count >= 2 && willKeepQuiet) sc = 22 + alive.Count * 7;
                    }
                    else if (c.Prop.Id == "prop_lantern" && alive.Count >= 1 && pv.Noise <= 0)
                    {
                        sc = 28 + (alive[0].Enemy.Intent?.IsAlarm == true ? 16 : 0);
                    }
                    else if (c.Prop.Id == "prop_steam" && activeTorch && pv.Noise <= 0)
                    {
                        sc = 24;
                    }
                    if (sc > 0 && !willKeepQuiet) sc -= pv.Noise * 10;
                    if (sc > 0 && sc > pickSc) { pickSc = sc; pickHi = hi; pickWi = wi; pickProp = true; }
                }
            }
        }

        foreach (var (e, ei) in targetable)
        {
            for (int hi = 0; hi < s.Party.Count; hi++)
            {
                var h = s.Party[hi];
                if (h.Hp <= 0) continue;
                for (int wi = 0; wi < h.Weapons.Count; wi++)
                {
                    var w = h.Weapons[wi];
                    if (w.Used || w.Def.Ap > c.Ap) continue;
                    var pv = eng.PreviewWeapon(h, w, e);
                    bool willKeepQuiet = (c.Noise + pv.Noise - (hi == 1 ? 0 : midDamp)) <= 3 && fl <= 3;
                    int effDmg = pv.Dmg > 0 ? Math.Max(1, pv.Dmg - (w.Def.Pierce ? 0 : e.Armor)) : 0;

                    double sc = effDmg * (w.Def.Target == WeaponTarget.All ? alive.Count * 0.85 : 1.0);
                    if (pv.Reactions.Count > 0) sc += 16;
                    if (pv.GrantsChainAp) sc += 18;
                    if (pv.UsesHeavyCharge) sc += 14;
                    if ((e.Kind == "guard" || e.Armor >= 3) && !e.Slipped)
                    {
                        if (StillwachtEngine.WeaponHasOil(w) && !e.Oil) sc += 22;
                        if (pv.Slips) sc += 36;
                    }
                    if (e.Kind == "torch" && !e.Extinguished && !e.Slipped && !e.Silenced && (pv.Slips || pv.Silences || effDmg >= e.Hp)) sc += 14;
                    if (e.Intent?.IsAlarm == true && !e.Silenced && !e.Stunned)
                    {
                        if (pv.Silences) sc += 38;
                        if (effDmg >= e.Hp + e.Block) sc += 40;
                        if (w.Def.Stun && !willKeepQuiet && e.Intent.NoiseAdd >= 4) sc += 14;
                    }
                    if (StillwachtEngine.WeaponHasOil(w) && !e.Oil) sc += 10;
                    if (StillwachtEngine.WeaponHasMark(w) && !e.Mark) sc += 12;
                    if (w.Def.Bleed > 0 && e.Bleed == 0) sc += 8;
                    if (effDmg >= e.Hp + e.Block) sc += 18;
                    if (pv.Noise < 0 && c.Noise >= 2 && c.Noise < 8) sc += 14;
                    if (e.Riposte > 0 && !e.Slipped && !e.Silenced && !pv.Slips && !pv.Silences && effDmg > 0 && h.Block < e.Riposte) sc -= 8;
                    bool killsLast = alive.Count == 1 && effDmg >= e.Hp + e.Block;
                    if (!willKeepQuiet && !killsLast) sc -= pv.Noise * (urgentAlarm ? 4 : 11);
                    if (hi == 0 && !h.Acted)
                    {
                        int incFront = alive.Where(x => x.Enemy.Intent?.TargetSlot == 0).Sum(x => x.Enemy.Intent!.Dmg);
                        if (incFront >= 11 && !pv.Slips && !pv.GrantsChainAp && !pv.UsesHeavyCharge) sc -= 9;
                    }
                    if (hi == 1 && !h.Acted && c.Noise == 4 && pv.Noise >= 0 && !pv.GrantsChainAp && !killsLast) sc -= 25;

                    if (sc > pickSc) { pickSc = sc; pickHi = hi; pickWi = wi; pickEi = ei; pickProp = false; }
                }
            }
        }

        if (pickHi < 0 || pickSc < 4) return false;
        c.SelectedHero = pickHi;
        if (pickProp) c.SelectedProp = true;
        else { c.SelectedProp = false; c.SelectedEnemy = pickEi; }
        return eng.UseWeapon(pickHi, pickWi);
    }

    private static void StepNonCombat(StillwachtEngine eng, StillwachtBotStrategy strategy)
    {
        var s = eng.State;
        bool mixed = strategy == StillwachtBotStrategy.Mixed;

        switch (s.Screen)
        {
            case StillwachtScreen.Map:
            {
                var ids = eng.GetReachableIds();
                if (ids.Count == 0) return;
                string pick = ids[0];
                if (mixed)
                {
                    double avgHp = s.Party.Average(h => (double)h.Hp / Math.Max(1, h.MaxHp));
                    pick = ids.OrderByDescending(id =>
                    {
                        var n = eng.FindNode(id)!;
                        if (n.Status is MapNodeStatus.Patrol or MapNodeStatus.Locked) return -5;
                        return n.Kind switch
                        {
                            MapNodeKind.Sabotage => 26,
                            MapNodeKind.Warehouse => 22,
                            MapNodeKind.Camp => avgHp < 0.72 || s.Unrest >= 3 ? 18 : 9,
                            MapNodeKind.BlackMarket => s.Gold >= 14 && avgHp < 0.75 ? 16 : (s.Gold >= 26 ? 12 : 4),
                            MapNodeKind.Shop => s.Gold >= 24 ? 11 : 3,
                            MapNodeKind.Event => 8,
                            MapNodeKind.Combat => 5,
                            _ => 2
                        };
                    }).First();
                }
                else
                {
                    pick = ids[eng.Rng.NextInt(ids.Count)];
                }
                eng.EnterNode(pick);
                break;
            }
            case StillwachtScreen.Talent:
                eng.PickTalent(0);
                break;
            case StillwachtScreen.Mod:
                if (s.ModPicker is not null && s.ModPicker.Options.Count > 0) eng.ApplyWeaponMod(0);
                else eng.CancelModPicker();
                break;
            case StillwachtScreen.Quirk:
                if (s.QuirkPicker is not null && s.QuirkPicker.Options.Count > 0) eng.ApplyHeroQuirk(0);
                else eng.CancelQuirkPicker();
                break;
            case StillwachtScreen.Reward when s.Reward is not null:
            {
                var rw = s.Reward;
                int ri = rw.Choices.FindIndex(c => c.Kind == "relic");
                int wi = rw.Choices.FindIndex(c => c.Kind == "weapon");
                if (ri >= 0) eng.PickReward(ri, 0);
                else if (wi >= 0 && s.Party.Any(h => h.Weapons.Count < 4))
                    eng.PickReward(wi, s.Party.FindIndex(h => h.Weapons.Count < 4));
                else eng.PickReward(rw.Choices.Count - 1, 0);
                break;
            }
            case StillwachtScreen.Shop when s.Shop is not null:
            {
                double avgHp = s.Party.Average(h => (double)h.Hp / Math.Max(1, h.MaxHp));
                if (mixed && s.Shop.IsBlackMarket && avgHp < 0.72 && s.Gold >= 14) eng.BuyBlackMarketHeal();
                for (int oi = 0; oi < s.Shop.Offers.Count; oi++)
                {
                    var o = s.Shop.Offers[oi];
                    if (o.Bought || s.Gold < o.Cost) continue;
                    if (o.Kind == "relic") eng.BuyOffer(oi, 0);
                    else if (strategy == StillwachtBotStrategy.Loud && o.Weapon?.Noise >= 3)
                    {
                        int hi = s.Party.FindIndex(h => h.Weapons.Count < 4);
                        if (hi >= 0) eng.BuyOffer(oi, hi);
                    }
                    else if (mixed && o.Weapon?.Noise <= 1 && s.Party.Any(h => h.Weapons.Count < 3))
                    {
                        int hi = s.Party.FindIndex(h => h.Weapons.Count < 3);
                        if (hi >= 0) eng.BuyOffer(oi, hi);
                    }
                }
                if (mixed && s.Shop.IsBlackMarket && s.Gold >= 10 && !s.Shop.QuirkUsed && s.Party.Any(p => p.QuirkId is null))
                {
                    if (eng.OpenQuirkPicker(StillwachtScreen.Shop))
                    {
                        if (s.QuirkPicker!.Options.Count > 0) eng.ApplyHeroQuirk(0);
                        else eng.CancelQuirkPicker();
                    }
                }
                if (mixed && s.Gold >= 20 && !s.Shop.ModUsed)
                {
                    eng.OpenModPicker(StillwachtScreen.Shop);
                    if (s.ModPicker!.Options.Count > 0) eng.ApplyWeaponMod(0);
                    else eng.CancelModPicker();
                }
                eng.ReturnToMapFromModal();
                break;
            }
            case StillwachtScreen.Camp:
            {
                if (s.Camp is not null && s.Camp.Done) { eng.ReturnToMapFromModal(); break; }
                double avgHp = s.Party.Average(h => (double)h.Hp / Math.Max(1, h.MaxHp));
                if (mixed && avgHp >= 0.74 && s.Unrest <= 2)
                {
                    eng.CampAction("mod");
                    if (s.Screen == StillwachtScreen.Mod && s.ModPicker is not null && s.ModPicker.Options.Count > 0)
                        eng.ApplyWeaponMod(0);
                    eng.ReturnToMapFromModal();
                }
                else
                {
                    eng.CampAction(s.Unrest >= 3 && mixed ? "hide" : "rest");
                    eng.ReturnToMapFromModal();
                }
                break;
            }
            case StillwachtScreen.Sabotage when s.Sabotage is not null:
                if (s.Sabotage.Result is null)
                {
                    if (mixed) { if (!eng.PickSabotageChoice(0)) eng.PickSabotageChoice(1); }
                    else eng.PickSabotageChoice(2);
                }
                eng.ReturnToMapFromModal();
                break;
            case StillwachtScreen.Event when s.Mystery is not null:
            {
                if (s.Mystery.Result is not null) { eng.ReturnToMapFromModal(); break; }
                var ev = s.Mystery.Event;
                double avgHp = s.Party.Average(h => (double)h.Hp / Math.Max(1, h.MaxHp));
                int ci = 0;
                if (mixed)
                {
                    if (ev.Id == "ev_smuggler" && s.Unrest > 2) ci = s.Gold >= 18 ? 1 : 2;
                    else if (ev.Id == "ev_apothecary") ci = avgHp < 0.70 && s.Gold >= 16 ? 0 : (s.Unrest <= 2 || s.Gold >= 10 ? 1 : 2);
                    else if (ev.Id == "ev_deserter") ci = s.Gold >= 16 ? 0 : (s.Unrest <= 1 ? 1 : 2);
                    else if (ev.Id == "ev_sewer_grate") ci = s.Unrest >= 3 && avgHp > 0.60 ? 0 : 2;
                    else if (ev.Id == "ev_whisper_doctor") ci = s.Party.Any(h => h.QuirkId is null) && avgHp >= 0.65 ? 0 : (avgHp < 0.65 ? 2 : 1);
                }
                eng.PickEventChoice(Math.Min(ci, ev.Choices.Length - 1));
                if (s.Screen == StillwachtScreen.Mod)
                {
                    if (s.ModPicker is not null && s.ModPicker.Options.Count > 0) eng.ApplyWeaponMod(0);
                    else eng.CancelModPicker();
                    eng.ReturnToMapFromModal();
                }
                else if (s.Screen == StillwachtScreen.Quirk)
                {
                    if (s.QuirkPicker is not null && s.QuirkPicker.Options.Count > 0) eng.ApplyHeroQuirk(0);
                    else eng.CancelQuirkPicker();
                    eng.ReturnToMapFromModal();
                }
                else
                {
                    eng.ReturnToMapFromModal();
                }
                break;
            }
        }
    }
}
