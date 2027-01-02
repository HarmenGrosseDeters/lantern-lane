using LanternLane.Vigil.Core.Stillwacht;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class StillwachtTests
{
    private static StillwachtEngine StartWith(uint seed, params string[] heroes)
    {
        var eng = new StillwachtEngine(seed);
        Assert.True(eng.StartRun(seed, heroes));
        return eng;
    }

    private static CombatState EnterSyntheticNode(StillwachtEngine eng, MapNode node)
    {
        eng.State.Map!.Rows[0][0] = node;
        eng.State.Map.CurrentNodeId = null;
        Assert.True(eng.EnterNode(node.Id));
        return eng.State.Combat!;
    }

    [Fact]
    public void ThreeHeroChain_BreaksGuardArmorAndCover_RefundsApOnce_AndOilBladeFeedsBack()
    {
        var eng = StartWith(101, "bellringer", "ashwitch", "nightblade");
        eng.State.Relics.Add(StillwachtCatalog.Relic("oil_blade"));
        Assert.True(eng.EnterNode(eng.GetReachableIds()[0]));
        var c = eng.State.Combat!;
        var guard = c.Enemies.First(e => e.Kind == "guard");
        var scout = c.Enemies.First(e => e.Kind == "scout");

        Assert.Equal(3, guard.Armor);
        Assert.True(eng.IsEnemyCovered(scout));
        c.SelectedEnemy = c.Enemies.IndexOf(guard);

        Assert.True(eng.UseWeapon(1, 0)); // ashwitch oil_flask
        Assert.True(eng.UseWeapon(0, 0)); // bellringer muted_bash -> AUSGERUTSCHT! (+1 AP refund)
        Assert.Equal(2, guard.Armor);
        Assert.True(guard.Mark);
        Assert.False(eng.IsEnemyCovered(scout));
        Assert.Equal(2, c.Ap);
        Assert.True(c.ChainApUsed);

        Assert.True(eng.UseWeapon(2, 0)); // nightblade shadow_dagger -> MEUCHELSCHLAG!
        Assert.Equal(1, c.Ap);
        if (guard.Hp > 0)
        {
            Assert.Equal(3, guard.Bleed);
            Assert.True(guard.Oil);
        }
    }

    [Fact]
    public void SoloCombo_NoApRefund_UndoRestoresExactState_AndPistolIgnitesOil()
    {
        var eng = StartWith(102, "bellringer", "ashwitch", "gunner");
        Assert.True(eng.EnterNode(eng.GetReachableIds()[0]));
        var c = eng.State.Combat!;
        c.SelectedEnemy = 0;

        Assert.True(eng.UseWeapon(1, 0)); // ashwitch oil
        Assert.True(eng.UseWeapon(1, 1)); // ashwitch fire (solo -> no AP refund)
        Assert.Equal(1, c.Ap);
        Assert.False(c.ChainApUsed);

        Assert.True(eng.UndoAction());
        var c2 = eng.State.Combat!;
        Assert.Equal(2, c2.Ap);
        Assert.True(c2.Enemies[0].Oil);

        Assert.True(eng.UseWeapon(2, 0)); // gunner lead_pistol ignites oil -> cross-hero +1 AP!
        Assert.True(c2.ChainApUsed);
        Assert.Equal(2, c2.Ap);
    }

    [Fact]
    public void Passives_FrontChargeWuchtZeroNoise_BackDodgeMarksAndGrantsAp()
    {
        var eng = StartWith(104, "bellringer", "reaper", "scout");
        Assert.True(eng.EnterNode(eng.GetReachableIds()[0]));
        var c = eng.State.Combat!;
        c.Enemies[0].Intent = new EnemyIntent { Kind = EnemyIntentKind.Single, TargetSlot = 1, Dmg = 10, Label = "test" };
        c.Enemies[1].Intent = new EnemyIntent { Kind = EnemyIntentKind.Single, TargetSlot = 2, Dmg = 8, Label = "test" };

        eng.EndPlayerTurn();
        Assert.True(eng.State.Party[0].ChargedHeavy);
        var pv = eng.PreviewWeapon(eng.State.Party[0], eng.State.Party[0].Weapons[1], c.Enemies[0]);
        Assert.True(pv.UsesHeavyCharge);
        Assert.Equal(18, pv.Dmg);
        Assert.Equal(0, pv.Noise);
        Assert.True(c.Enemies[1].Mark);
        Assert.True(c.Enemies[1].MarkByAp);
        Assert.Equal(4, c.MaxAp);
        Assert.Equal(4, c.Ap);
    }

    [Fact]
    public void NoiseClock_MitteForgiveness_AndAlarmBlockAndAtkPersist()
    {
        var eng = StartWith(109, "bellringer", "ashwitch", "nightblade");
        Assert.Equal(2, eng.NoiseFloor(4, false));
        Assert.Equal(8, eng.NoiseFloor(7, false));
        Assert.Equal(2, eng.NoiseFloor(6, true));
        Assert.Equal(8, eng.NoiseFloor(9, true));

        Assert.True(eng.EnterNode(eng.GetReachableIds()[0]));
        var c = eng.State.Combat!;
        int guardAtk0 = c.Enemies[0].Atk;
        int scoutAtk0 = c.Enemies[1].Atk;
        c.Noise = 8;
        eng.EndPlayerTurn();

        Assert.Equal(10, c.Enemies[0].Block); // Alarm +4 + front_guard +6
        Assert.Equal(4, c.Enemies[1].Block);  // Scout keeps Alarm +4
        var reinf = c.Enemies[^1];
        Assert.Equal(10, reinf.Block);
        Assert.Equal(guardAtk0 + 2, reinf.Atk);
        Assert.Equal(scoutAtk0 + 2, c.Enemies[1].Atk);
    }

    [Fact]
    public void IronBuckler_FollowsFrontDynamically_AndDownedSwapBlocked()
    {
        var eng = StartWith(110, "bellringer", "ashwitch", "gunner");
        eng.State.Relics.Add(StillwachtCatalog.Relic("iron_buckler"));
        Assert.True(eng.EnterNode(eng.GetReachableIds()[0]));

        Assert.Equal(2, eng.State.Party[0].Armor);
        Assert.Equal(4, eng.EffectiveArmor(0));
        Assert.Equal(1, eng.EffectiveArmor(2));
        Assert.True(eng.SwapPositions(0, 2));
        Assert.Equal(3, eng.EffectiveArmor(0));
        Assert.Equal(2, eng.EffectiveArmor(2));

        eng.State.Party[2].Hp = 0;
        Assert.False(eng.SwapPositions(0, 2));
    }

    [Fact]
    public void ShopModPicker_CachesOptions_AndCancelPreservesGold()
    {
        var eng = StartWith(111, "bellringer", "ashwitch", "nightblade");
        eng.State.Gold = 50;
        eng.OpenShop(false);
        eng.OpenModPicker(StillwachtScreen.Shop);

        var first = eng.State.ModPicker!.Options.Select(o => o.Id).ToList();
        Assert.Equal(3, first.Count);
        Assert.Equal(3, first.Distinct().Count());
        eng.SelectModWeapon(1, 0);
        eng.SelectModWeapon(0, 0);
        Assert.Equal(first, eng.State.ModPicker.Options.Select(o => o.Id).ToList());

        eng.CancelModPicker();
        Assert.Equal(StillwachtScreen.Shop, eng.State.Screen);
        Assert.Equal(50, eng.State.Gold);
        Assert.False(eng.State.Shop!.ModUsed);

        eng.OpenModPicker(StillwachtScreen.Shop);
        Assert.True(eng.ApplyWeaponMod(0));
        Assert.Equal(30, eng.State.Gold);
        Assert.True(eng.State.Shop.ModUsed);
    }

    [Fact]
    public void AoeChargedHeavy_AndNonPrimaryStichflammeNoise_AreConsistent()
    {
        var eng = StartWith(112, "bellringer", "ashwitch", "nightblade");
        Assert.True(eng.EnterNode(eng.GetReachableIds()[0]));
        var c = eng.State.Combat!;
        var bombSlot = new WeaponSlot { Def = StillwachtCatalog.Weapon("thunder_bomb"), Mods = ["mod_heavy"] };
        eng.State.Party[0].Weapons.Add(bombSlot);
        eng.State.Party[0].ChargedHeavy = true;
        c.Enemies[0].Oil = false; c.Enemies[0].Armor = 0; c.Enemies[0].Hp = 50;
        c.Enemies[1].Oil = true; c.Enemies[1].Armor = 0; c.Enemies[1].Hp = 50;
        c.SelectedEnemy = 0;

        var cardPv = eng.PreviewWeaponCard(eng.State.Party[0], bombSlot, c.Enemies[0]);
        Assert.True(cardPv.UsesHeavyCharge);
        Assert.Equal(2, cardPv.Noise);
        Assert.Contains("STICHFLAMME!", cardPv.Reactions);

        Assert.True(eng.UseWeapon(0, eng.State.Party[0].Weapons.Count - 1));
        Assert.Equal(30, c.Enemies[0].Hp);
        Assert.Equal(21, c.Enemies[1].Hp);
        Assert.Equal(2, c.Noise);
    }

    [Fact]
    public void MapStructure_EightStopActs_ForwardReachablePatrols_AndBossSabotages()
    {
        var eng = StartWith(119, "bellringer", "ashwitch", "nightblade");
        var map = eng.State.Map!;
        Assert.Equal(9, map.Rows.Count);
        Assert.Equal(MapNodeKind.Boss, map.Rows[8][0].Kind);
        Assert.Equal(2, map.Rows.Count(row => row.Any(n => n.Kind == MapNodeKind.Camp)));
        var sabs = map.Rows[5].Where(n => n.Kind == MapNodeKind.Sabotage).ToList();
        Assert.Equal(2, sabs.Count);
        Assert.NotEqual(sabs[0].SabotageId, sabs[1].SabotageId);

        // Stand on left branch Row 0 -> a1_r1_c2 is unreachable
        map.Rows[0][0].Visited = true;
        map.CurrentNodeId = map.Rows[0][0].Id;
        var reach = eng.GetReachableFutureNodes().Select(n => n.Id).ToHashSet();
        Assert.DoesNotContain("a1_r1_c2", reach);

        eng.State.Unrest = 4;
        eng.TriggerAlarmMapShift();
        eng.SyncUnrestMapEffects();
        var all = map.Rows.SelectMany(r => r).ToList();
        Assert.All(all.Where(n => n.Status == MapNodeStatus.Patrol), p => Assert.Contains(p.Id, reach));
        Assert.All(all.Where(n => n.Kind == MapNodeKind.Warehouse), w => Assert.Contains(w.Id, reach));
        Assert.All(all.Where(n => n.Kind == MapNodeKind.BlackMarket), b => Assert.Contains(b.Id, reach));

        // Patrol on Event/Shop/Camp forces patrol combat
        foreach (var kind in new[] { MapNodeKind.Event, MapNodeKind.Shop, MapNodeKind.Camp })
        {
            var e2 = StartWith(118, "bellringer", "ashwitch", "nightblade");
            var pNode = new MapNode { Id = $"pat_{kind}", Row = 2, Col = 0, OrigKind = kind, Kind = kind, Status = MapNodeStatus.Patrol };
            var cp = EnterSyntheticNode(e2, pNode);
            Assert.Equal(StillwachtScreen.Combat, e2.State.Screen);
            Assert.Equal(3, cp.Enemies.Count);
            Assert.All(cp.Enemies, en => Assert.True(en.Block >= 4));
        }

        // Boss sabotage sab_bellrope delays Boss noise floor from R6 to R8 & disables STURMGLOCKE
        var eSab = StartWith(1203, "bellringer", "ashwitch", "nightblade");
        eSab.State.Act = 2;
        eSab.State.ActSabotages.Add("sab_bellrope");
        Assert.Equal(0, eSab.NoiseFloor(6, true));
        Assert.Equal(2, eSab.NoiseFloor(8, true));
        var cb2 = EnterSyntheticNode(eSab, new MapNode { Id = "b2r", Row = 8, Col = 0, OrigKind = MapNodeKind.Boss, Kind = MapNodeKind.Boss });
        cb2.Enemies[0].Intent = eSab.BuildIntentForIndex(cb2.Enemies[0], 1, false);
        Assert.Equal(EnemyIntentKind.SabotagedBell, cb2.Enemies[0].Intent!.Kind);
        cb2.Noise = 0;
        eSab.EndPlayerTurn();
        Assert.Equal(0, cb2.Noise);
        Assert.Equal(2, cb2.Enemies[0].Block);
        Assert.Equal(0, cb2.Enemies[1].Block);
    }

    [Fact]
    public void AlleyProps_AllFourPropsAndUndoAndLanternEndCombatWork()
    {
        // prop_tar: non-fire oils all, Undo restores, fire blasts all
        var eTar = StartWith(1231, "bellringer", "ashwitch", "gunner");
        Assert.True(eTar.EnterNode(eTar.GetReachableIds()[0])); // row 0 col 0 -> prop_tar
        var ct = eTar.State.Combat!;
        Assert.Equal("prop_tar", ct.Prop.Id);
        ct.SelectedProp = true;
        Assert.True(eTar.UseWeapon(0, 0));
        Assert.True(ct.Prop.Triggered);
        Assert.All(ct.Enemies, e => Assert.True(e.Oil));

        Assert.True(eTar.UndoAction());
        ct = eTar.State.Combat!;
        Assert.False(ct.Prop.Triggered);
        ct.SelectedProp = true;
        int[] hp0 = ct.Enemies.Select(e => e.Hp).ToArray();
        Assert.True(eTar.UseWeapon(1, 1)); // ashwitch ember_spark (2) + tar blast (2) = 4
        Assert.Equal(4, ct.Noise);
        for (int i = 0; i < ct.Enemies.Count; i++)
        {
            Assert.Equal(9, hp0[i] - ct.Enemies[i].Hp);
            Assert.Equal(3, ct.Enemies[i].Burn);
        }

        // prop_lantern: auto-drops at noise >= 4, Undo restores, and noise-floor kill ends combat without 4+ hound
        var eLan = StartWith(1232, "bellringer", "ashwitch", "nightblade");
        var cl = EnterSyntheticNode(eLan, new MapNode { Id = "p_lan", Row = 1, Col = 0, OrigKind = MapNodeKind.Combat, Kind = MapNodeKind.Combat });
        Assert.Equal("prop_lantern", cl.Prop.Id);
        cl.SelectedEnemy = 0;
        Assert.True(eLan.UseWeapon(0, 1)); // bell_hammer (+4 noise)
        Assert.True(cl.Prop.Triggered);
        Assert.True(cl.Enemies[0].Stunned);
        Assert.True(eLan.UndoAction());
        Assert.False(eLan.State.Combat!.Prop.Triggered);

        eLan.State.Combat.Enemies[0].Hp = 5;
        for (int i = 1; i < eLan.State.Combat.Enemies.Count; i++) eLan.State.Combat.Enemies[i].Hp = 0;
        eLan.State.Combat.Turn = 5; // noiseFloor = 4 -> lantern drops and kills last enemy
        eLan.EndPlayerTurn();
        Assert.Null(eLan.State.Combat);
        Assert.True(eLan.State.Screen is StillwachtScreen.Reward or StillwachtScreen.Talent);

        // prop_rats: loud >= 3 opens cage & bites lowest-HP enemy or hero
        var eRat = StartWith(1233, "bellringer", "ashwitch", "gunner");
        var cr = EnterSyntheticNode(eRat, new MapNode { Id = "p_rat", Row = 2, Col = 0, OrigKind = MapNodeKind.Combat, Kind = MapNodeKind.Combat });
        Assert.Equal("prop_rats", cr.Prop.Id);
        cr.Enemies[0].Hp = 40;
        cr.Enemies[1].Hp = 15;
        cr.SelectedEnemy = 0;
        Assert.True(eRat.UseWeapon(0, 1));
        Assert.True(cr.Prop.Released);
        foreach (var en in cr.Enemies) en.Intent = new EnemyIntent { Kind = EnemyIntentKind.Surprised, Label = "wait" };
        eRat.EndPlayerTurn();
        Assert.Equal(9, cr.Enemies[1].Hp);
        Assert.Equal(3, cr.Enemies[1].Bleed);

        // prop_steam: grants +1 dodge all, clears burn, extinguishes Torchbearer
        var eStm = StartWith(1234, "bellringer", "ashwitch", "nightblade");
        var cs = EnterSyntheticNode(eStm, new MapNode { Id = "p_stm", Row = 3, Col = 0, OrigKind = MapNodeKind.Combat, Kind = MapNodeKind.Combat });
        Assert.Equal("prop_steam", cs.Prop.Id);
        var torch = cs.Enemies.First(e => e.Kind == "torch");
        cs.Enemies[0].Burn = 5;
        cs.SelectedProp = true;
        Assert.True(eStm.UseWeapon(2, 0));
        Assert.All(eStm.State.Party, h => Assert.Equal(1, h.Dodge));
        Assert.Equal(0, cs.Enemies[0].Burn);
        Assert.True(torch.Extinguished);
    }

    [Fact]
    public void KnockbackCollision_ZeroNoiseChainStichflamme_AndCrossbowFriendlyFire()
    {
        var eng = StartWith(124, "bellringer", "ashwitch", "nightblade");
        var c = EnterSyntheticNode(eng, new MapNode { Id = "kb_x", Row = 1, Col = 0, OrigKind = MapNodeKind.Combat, Kind = MapNodeKind.Combat });
        var hound = c.Enemies[0];
        var xbow = c.Enemies[1];
        hound.Hp = 60; hound.Burn = 4; hound.Bleed = 3; hound.Oil = true; hound.Armor = 1;
        xbow.Hp = 40; xbow.Oil = true; xbow.Armor = 0; xbow.Block = 0;
        c.SelectedEnemy = 0;

        int noise0 = c.Noise;
        Assert.True(eng.UseWeapon(0, 0));
        Assert.Equal(hound.Id, c.Enemies[1].Id);
        Assert.Equal(xbow.Id, c.Enemies[0].Id);
        Assert.Equal(1, c.SelectedEnemy);
        Assert.Equal(noise0, c.Noise); // 0-noise KETTEN-STICHFLAMME!
        Assert.False(xbow.Oil);
        Assert.Equal(3, xbow.Burn);
        Assert.Equal(2, xbow.Bleed);
        Assert.Equal(26, xbow.Hp); // 5 collision + 9 chain Stichflamme

        xbow.Intent = new EnemyIntent { Kind = EnemyIntentKind.Single, TargetSlot = 1, Dmg = 10, BloodTrail = true, Label = "test" };
        hound.Intent = new EnemyIntent { Kind = EnemyIntentKind.Surprised, Label = "wait" };
        int houndHpBefore = hound.Hp;
        int[] heroHpsBefore = eng.State.Party.Select(h => h.Hp).ToArray();
        eng.EndPlayerTurn();
        Assert.Equal(23, houndHpBefore - hound.Hp); // 7 DoT + 16 friendly fire (10 + 6 Blood-Trail)
        Assert.Equal(heroHpsBefore, eng.State.Party.Select(h => h.Hp).ToArray());
    }

    [Fact]
    public void DeathSpillover_SpillsOilHalfBurnHalfBleed_OnDirectAndDotKills()
    {
        var eng = StartWith(125, "bellringer", "ashwitch", "nightblade");
        Assert.True(eng.EnterNode(eng.GetReachableIds()[0]));
        var c = eng.State.Combat!;
        var e0 = c.Enemies[0];
        var e1 = c.Enemies[1];
        e0.Hp = 3; e0.Armor = 0; e0.Oil = true; e0.Burn = 4; e0.Bleed = 5;
        e1.Hp = 40; e1.Oil = false; e1.Burn = 0; e1.Bleed = 0;
        c.SelectedEnemy = 0;

        Assert.True(eng.UseWeapon(2, 0));
        Assert.Equal(0, e0.Hp);
        Assert.True(e0.SpilledOnDeath);
        Assert.True(e1.Oil);
        Assert.Equal(2, e1.Burn);
        Assert.Equal(3, e1.Bleed);

        var e2 = eng.MakeEnemy("scout", 1, 0, 1.0);
        e2.Hp = 40;
        c.Enemies.Add(e2);
        e1.Hp = 2; e1.Oil = true; e1.Burn = 0; e1.Bleed = 3;
        e2.Intent = new EnemyIntent { Kind = EnemyIntentKind.Surprised, Label = "wait" };
        eng.EndPlayerTurn();
        Assert.Equal(0, e1.Hp);
        Assert.True(e2.Oil);
        Assert.Equal(1, e2.Bleed);
    }

    [Fact]
    public void HeroQuirks_AllFourMechanics_QuirkPickerCaching_AndEighthEvent()
    {
        // q_echo
        var e1 = StartWith(1261, "bellringer", "ashwitch", "nightblade");
        e1.State.Party[0].QuirkId = "q_echo";
        e1.State.Party[2].QuirkId = "q_echo";
        Assert.True(e1.EnterNode(e1.GetReachableIds()[0]));
        var g = e1.State.Combat!.Enemies[0];
        g.Hp = 60; g.Armor = 3; g.Oil = true;
        e1.State.Combat.SelectedEnemy = 0;
        Assert.True(e1.UseWeapon(0, 0));
        Assert.Equal(1, g.Armor); // -2 armor
        Assert.Equal(2, e1.State.Combat.Noise);
        Assert.True(e1.UseWeapon(2, 0));
        Assert.Equal(6, g.Bleed);

        // q_twitch stops alarming Scout
        var e2 = StartWith(1262, "bellringer", "ashwitch", "gunner");
        e2.State.Party[2].QuirkId = "q_twitch";
        Assert.True(e2.EnterNode(e2.GetReachableIds()[0]));
        var c2 = e2.State.Combat!;
        c2.Enemies[0].Intent = new EnemyIntent { Kind = EnemyIntentKind.Surprised, Label = "wait" };
        c2.Enemies[1].Hp = 6;
        c2.Enemies[1].Intent = new EnemyIntent { Kind = EnemyIntentKind.Alarm, NoiseAdd = 5, IsAlarm = true, Label = "ALARM" };
        c2.Noise = 0;
        e2.EndPlayerTurn();
        Assert.Equal(0, c2.Enemies[1].Hp);
        Assert.Equal(1, c2.Noise);

        // q_oilhands
        var e3 = StartWith(1263, "bellringer", "ashwitch", "nightblade");
        e3.State.Party[2].QuirkId = "q_oilhands";
        Assert.True(e3.EnterNode(e3.GetReachableIds()[0]));
        var c3 = e3.State.Combat!;
        c3.SelectedEnemy = 0;
        Assert.True(e3.UseWeapon(2, 0));
        Assert.True(c3.Enemies[0].Oil);
        Assert.True(c3.Enemies[1].Oil);
        Assert.Equal(1, c3.Noise);

        // q_pyro_swap + Undo
        var e4 = StartWith(1264, "bellringer", "ashwitch", "nightblade");
        e4.State.Party[1].QuirkId = "q_pyro_swap";
        Assert.True(e4.EnterNode(e4.GetReachableIds()[0]));
        var c4 = e4.State.Combat!;
        c4.Enemies[0].Hp = 40; c4.Enemies[0].Oil = true;
        c4.Enemies[1].Hp = 40; c4.Enemies[1].Oil = false;
        int hp0 = e4.State.Party[0].Hp;
        int hp1 = e4.State.Party[1].Hp;
        Assert.True(e4.SwapPositions(0, 1));
        Assert.Equal(1, c4.SwapsUsed);
        Assert.False(c4.SwappedThisCombat);
        Assert.Equal(hp1 - 3, e4.State.Party[0].Hp);
        Assert.Equal(hp0 - 3, e4.State.Party[1].Hp);
        Assert.Equal(30, c4.Enemies[0].Hp);
        Assert.Equal(36, c4.Enemies[1].Hp);
        Assert.True(e4.SwapPositions(0, 2));
        Assert.False(e4.SwapPositions(0, 1));
        Assert.True(e4.UndoAction());
        Assert.Equal(1, e4.State.Combat!.SwapsUsed);

        // Quirk picker caching, Black Market 10G cancel guard, and 8th event ev_whisper_doctor
        var e5 = StartWith(127, "bellringer", "ashwitch", "nightblade");
        Assert.True(StillwachtCatalog.MysteryEvents.Count >= 8);
        e5.State.Gold = 25;
        e5.OpenShop(true);
        Assert.True(e5.OpenQuirkPicker(StillwachtScreen.Shop));
        var qFirst = e5.State.QuirkPicker!.Options.Select(q => q.Id).ToList();
        e5.SelectQuirkHero(1);
        e5.SelectQuirkHero(0);
        Assert.Equal(qFirst, e5.State.QuirkPicker.Options.Select(q => q.Id).ToList());
        e5.CancelQuirkPicker();
        Assert.Equal(25, e5.State.Gold);
        Assert.False(e5.State.Shop!.QuirkUsed);

        Assert.True(e5.OpenQuirkPicker(StillwachtScreen.Shop));
        string chosen = e5.State.QuirkPicker.Options[0].Id;
        Assert.True(e5.ApplyHeroQuirk(0));
        Assert.Equal(15, e5.State.Gold);
        Assert.True(e5.State.Shop.QuirkUsed);
        Assert.Equal(chosen, e5.State.Party[0].QuirkId);

        var evDoc = StillwachtCatalog.MysteryEvents.First(e => e.Id == "ev_whisper_doctor");
        e5.State.QuirkCache.Clear();
        e5.State.Mystery = new MysteryState { Event = evDoc };
        e5.State.Screen = StillwachtScreen.Event;
        Assert.True(e5.PickEventChoice(0));
        Assert.Equal(StillwachtScreen.Quirk, e5.State.Screen);
        Assert.DoesNotContain(e5.State.QuirkPicker!.Options, q => q.Id == chosen);
        Assert.True(e5.ApplyHeroQuirk(0));
        Assert.NotNull(e5.State.Party[1].QuirkId);
    }

    [Fact]
    public void Determinism_AndFourStrategyBalanceWithZeroDuplicates()
    {
        // Bit-exact determinism across two independent runs on same seed
        var rA = StillwachtBot.RunFullSimulation(StillwachtBotStrategy.Mixed, ["bellringer", "ashwitch", "nightblade"], 4242);
        var rB = StillwachtBot.RunFullSimulation(StillwachtBotStrategy.Mixed, ["bellringer", "ashwitch", "nightblade"], 4242);
        Assert.Equal(rA, rB);

        // 120 seeds per profile: degenerate strategies <= 5%, mixed trios >= 40%, zero duplicate options ever!
        const int seeds = 120;
        static void VerifyNoDuplicates(StillwachtEngine eng)
        {
            var s = eng.State;
            if (s.Screen == StillwachtScreen.Reward && s.Reward is not null)
                Assert.Equal(s.Reward.Choices.Count, s.Reward.Choices.Select(x => x.Id).Distinct().Count());
            if (s.Screen == StillwachtScreen.Talent && s.PendingTalents.Count > 0)
            {
                var ids = s.PendingTalents[0].Select(x => x.Id).ToList();
                Assert.Equal(ids.Count, ids.Distinct().Count());
                Assert.All(ids, id => Assert.DoesNotContain(s.Talents, t => t.Id == id));
            }
            if (s.Screen == StillwachtScreen.Shop && s.Shop is not null)
            {
                var ids = s.Shop.Offers.Select(x => x.Id).ToList();
                Assert.Equal(ids.Count, ids.Distinct().Count());
            }
            if (s.Screen == StillwachtScreen.Mod && s.ModPicker is not null)
                Assert.Equal(s.ModPicker.Options.Count, s.ModPicker.Options.Select(x => x.Id).Distinct().Count());
            if (s.Screen == StillwachtScreen.Quirk && s.QuirkPicker is not null)
            {
                var ids = s.QuirkPicker.Options.Select(x => x.Id).ToList();
                Assert.Equal(ids.Count, ids.Distinct().Count());
                Assert.All(ids, id => Assert.DoesNotContain(s.Party, h => h.QuirkId == id));
            }
        }

        int WinCount(StillwachtBotStrategy strat, params string[] heroes)
        {
            int wins = 0;
            for (uint i = 1; i <= seeds; i++)
            {
                var sum = StillwachtBot.RunFullSimulation(strat, heroes, i * 131u + 17u, VerifyNoDuplicates);
                if (sum.Won) wins++;
            }
            return wins;
        }

        int loudWins = WinCount(StillwachtBotStrategy.Loud, "bellringer", "ashwitch", "gunner");
        int waitWins = WinCount(StillwachtBotStrategy.Wait, "bellringer", "ashwitch", "nightblade");
        int soloWins = WinCount(StillwachtBotStrategy.Solo, "nightblade", "ashwitch", "scout");
        int trioWins = WinCount(StillwachtBotStrategy.Mixed, "bellringer", "ashwitch", "nightblade");
        int shadowWins = WinCount(StillwachtBotStrategy.Mixed, "bellringer", "reaper", "scout");
        int pistolWins = WinCount(StillwachtBotStrategy.Mixed, "bellringer", "ashwitch", "gunner");

        Assert.True(loudWins <= seeds * 0.05, $"Loud won {loudWins}/{seeds}");
        Assert.True(waitWins <= seeds * 0.05, $"Wait won {waitWins}/{seeds}");
        Assert.True(soloWins <= seeds * 0.05, $"Solo won {soloWins}/{seeds}");
        Assert.True(trioWins >= seeds * 0.40, $"Ketten-Trio won only {trioWins}/{seeds}");
        Assert.True(shadowWins >= seeds * 0.40, $"Schatten won only {shadowWins}/{seeds}");
        Assert.True(pistolWins >= seeds * 0.35, $"Öl+Pistole won only {pistolWins}/{seeds}");
    }

    [Fact]
    public void Venues_TenDistinctLocations_NoRepeatWithinAct_AndDedicatedBossArenas()
    {
        Assert.Equal(10, StillwachtCatalog.Venues.Count);
        Assert.Equal(10, StillwachtCatalog.Venues.Select(v => v.Id).Distinct().Count());
        Assert.Equal("watchhouse", StillwachtCatalog.ActBossVenue(1).Id);
        Assert.Equal("belfry", StillwachtCatalog.ActBossVenue(2).Id);

        var eng = StartWith(777, "bellringer", "ashwitch", "nightblade");
        var act1Seen = new List<string>();
        // Play 5 consecutive non-boss fights in Act 1: first 4 must all be distinct, 5th never repeats 4th
        for (int i = 0; i < 5; i++)
        {
            var node = new MapNode { Id = $"a1_test_{i}", Row = i, Col = 0, OrigKind = MapNodeKind.Combat, Kind = MapNodeKind.Combat };
            eng.StartCombat(node);
            string vid = eng.State.Combat!.Venue.Id;
            Assert.Equal(1, eng.State.Combat.Venue.Act);
            Assert.False(eng.State.Combat.Venue.IsBoss);
            if (i > 0) Assert.NotEqual(act1Seen[^1], vid);
            act1Seen.Add(vid);
        }
        Assert.Equal(4, act1Seen.Take(4).Distinct().Count());

        // Act 1 Boss always uses watchhouse
        eng.StartCombat(new MapNode { Id = "a1_boss", Row = 8, Col = 0, OrigKind = MapNodeKind.Boss, Kind = MapNodeKind.Boss });
        Assert.Equal("watchhouse", eng.State.Combat!.Venue.Id);

        // Switch to Act 2: first 4 non-boss fights must all be distinct Act 2 venues, Boss uses belfry
        eng.State.Act = 2;
        eng.State.ActVisitedVenues.Clear();
        var act2Seen = new List<string>();
        for (int i = 0; i < 5; i++)
        {
            var node = new MapNode { Id = $"a2_test_{i}", Row = i, Col = 0, OrigKind = MapNodeKind.Combat, Kind = MapNodeKind.Combat };
            eng.StartCombat(node);
            string vid = eng.State.Combat!.Venue.Id;
            Assert.Equal(2, eng.State.Combat.Venue.Act);
            Assert.False(eng.State.Combat.Venue.IsBoss);
            if (i > 0) Assert.NotEqual(act2Seen[^1], vid);
            act2Seen.Add(vid);
        }
        Assert.Equal(4, act2Seen.Take(4).Distinct().Count());
        Assert.Empty(act1Seen.Intersect(act2Seen));

        eng.StartCombat(new MapNode { Id = "a2_boss", Row = 8, Col = 0, OrigKind = MapNodeKind.Boss, Kind = MapNodeKind.Boss });
        Assert.Equal("belfry", eng.State.Combat!.Venue.Id);
    }
}
