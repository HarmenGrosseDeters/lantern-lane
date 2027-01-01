// Unit tests + 4-Strategy Balance Benchmark driving prototypes/stillwacht/index.html headlessly.
// Usage: node prototypes/stillwacht/test_stillwacht.mjs [seedsPerProfile]
import fs from 'node:fs';
import vm from 'node:vm';
import assert from 'node:assert/strict';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const html = fs.readFileSync(path.join(here, 'index.html'), 'utf8');
const script = html.slice(html.indexOf('<script>\n') + 9, html.lastIndexOf('</script>'));
const compiled = new vm.Script(script);

function loadGame(seed, withRender = false) {
  let st = seed >>> 0;
  const rng = () => { st = (Math.imul(st, 1664525) + 1013904223) >>> 0; return st / 4294967296; };
  const mathObj = Object.create(Math);
  mathObj.random = rng;
  const ctx = {
    __STILLWACHT_HEADLESS: !withRender,
    __STILLWACHT_EXPOSE: withRender,
    Math: mathObj, Date, console,
    document: { addEventListener() {}, getElementById() { return { innerHTML: '' }; } }
  };
  ctx.globalThis = ctx;
  vm.createContext(ctx);
  compiled.runInContext(ctx);
  return { api: ctx.__STILLWACHT_API, rng };
}

// =========================================================================
// PART 1: STRICT RULE & INVARIANT UNIT TESTS (Rev. 2 + Rev. 3 A1-A4 / B1-B4)
// =========================================================================

// Unit 1: 3-hero combo chain + +1 AP refund once + 3-armor guard -> 2 + cover broken + oil_blade feedback (A1)
{
  const { api } = loadGame(101);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api.startRun();
  api.state.relics.push(api.RELIC_DEFS.find(r => r.id === 'oil_blade'));
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  const c = api.state.combat;
  const guard = c.enemies.find(e => e.kind === 'guard');
  const scout = c.enemies.find(e => e.kind === 'scout');
  assert.equal(guard.armor, 3, 'B3: Stadtwächter starts with 3 armor');
  assert.equal(api.isEnemyCovered(c, scout), true, 'Guard covers scout');
  c.selectedEnemy = c.enemies.indexOf(guard);

  api.useWeapon(1, 0); // oil
  api.useWeapon(0, 0); // bash -> AUSGERUTSCHT (-1 armor -> 2, cover broken, Markiert, +1 AP!)
  assert.equal(guard.armor, 2);
  assert.equal(guard.mark, true);
  assert.equal(api.isEnemyCovered(c, scout), false);
  assert.equal(c.ap, 2);
  assert.equal(c.chainApUsed, true);

  api.useWeapon(2, 0); // dagger -> MEUCHELSCHLAG (leaves 3 bleed + A1 oil_blade leaves oil!)
  assert.equal(c.ap, 1);
  if (guard.hp > 0) {
    assert.equal(guard.bleed, 3, 'Meuchelschlag leaves 3 Bleed');
    assert.equal(guard.oil, true, 'A1 oil_blade leaves Oil for feedback loop');
  }
  console.log('UNIT 1 PASS: 3-hero chain, 3-armor guard, +1 AP refund, A1 oil_blade feedback');
}

// Unit 2: Solo combo no AP refund, Undo restores exact state, Bleipistole counts as fire
{
  const { api } = loadGame(102);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'gunner'];
  api.startRun();
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  const c = api.state.combat;
  c.selectedEnemy = 0;
  api.useWeapon(1, 0); // ashwitch oil
  api.useWeapon(1, 1); // ashwitch fire (solo -> no AP refund)
  assert.equal(c.ap, 1);
  assert.equal(c.chainApUsed, false);

  api.undoAction();
  const c2 = api.state.combat;
  assert.equal(c2.ap, 2);
  assert.equal(c2.enemies[0].oil, true);
  api.useWeapon(2, 0); // gunner Bleipistole -> fire reaction + cross-hero +1 AP refund!
  assert.equal(c2.chainApUsed, true);
  assert.equal(c2.ap, 2);
  console.log('UNIT 2 PASS: Solo combo no AP refund, Undo clean, Bleipistole ignites oil');
}

// Unit 3: A2 Weapon Mods (unique options, adds tag/status/muffle, max 2)
{
  const { api } = loadGame(103);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api.startRun();
  api.state.camp = { done: false, msg: '' };
  api.state.screen = 'camp';
  api.campAction('mod');
  assert.equal(api.state.screen, 'mod');
  const opts = api.state.modPicker.options;
  assert.equal(opts.length, 3);
  assert.equal(new Set(opts.map(x => x.id)).size, 3, 'Weapon mod choices strictly unique');
  api.applyWeaponMod(0);
  assert.equal(api.state.party[0].weapons[0].mods.length, 1);
  console.log('UNIT 3 PASS: A2 Weapon Mods unique and applied cleanly');
}

// Unit 4: A3 Passive-to-offense charges (Front block charges Wucht +5 / 0 noise; Back dodge marks & +1 AP next turn)
{
  const { api } = loadGame(104);
  api.state.pickedIds = ['bellringer', 'reaper', 'scout'];
  api.startRun();
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  const c = api.state.combat;
  c.enemies[0].intent = { kind: 'single', targetSlot: 1, dmg: 10, label: 'test' };
  c.enemies[1].intent = { kind: 'single', targetSlot: 2, dmg: 8, label: 'test' };
  // First enemy targets Mitte -> Front intercepts & blocks (charges Wucht), second targets Back -> Back dodges (marks attacker & +1 AP!)
  api.endPlayerTurn();
  assert.equal(api.state.party[0].chargedHeavy, true, 'A3: Front passive Schildwall block charged Wucht');
  const pv = api.previewWeapon(api.state.party[0], api.state.party[0].weapons[1], c.enemies[0]); // bell_hammer normally +4 noise, 13 dmg
  assert.equal(pv.usesHeavyCharge, true);
  assert.equal(pv.dmg, 18, 'A3: Charged Wucht adds +5 dmg (13+5=18)');
  assert.equal(pv.noise, 0, 'A3: Charged Wucht makes heavy weapon 0 noise!');
  assert.equal(c.enemies[1].mark, true, 'A3: Back dodge marked attacker');
  assert.equal(c.enemies[1].markByAp, true, 'A3: Back dodge mark qualifies for cross-hero AP chain');
  assert.equal(c.maxAp, 4, 'A3: Back dodge granted +1 maxAp next turn');
  assert.equal(c.ap, 4, 'A3: Back dodge granted +1 AP next turn');
  console.log('UNIT 4 PASS: A3 Front Schildwall charge (+5, 0 noise) & Back dodge (mark + +1 AP)');
}

// Unit 5: Noise clock floor + Mitte forgiveness (4-1=3) + B1 Alarm buffs living enemies
{
  const { api } = loadGame(105);
  assert.equal(api.noiseFloor(4, false), 2);
  assert.equal(api.noiseFloor(7, false), 8);
  assert.equal(api.noiseFloor(6, true), 2);
  assert.equal(api.noiseFloor(9, true), 8);

  api.state.pickedIds = ['bellringer', 'reaper', 'scout'];
  api.startRun();
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  const c = api.state.combat;
  api.useWeapon(0, 1); // +4 noise
  api.endPlayerTurn(); // reaper Mitte -1 -> 3!
  assert.equal(c.spawned4, false, 'Mitte -1 forgave +4 hit down to 3');

  // Now push to 8+ and verify B1 alarm buffs all living enemies (+4 block, +2 atk)
  const atkBefore = c.enemies[0].atk;
  c.noise = 8;
  api.endPlayerTurn();
  assert.equal(c.spawned8, true);
  assert.equal(c.enemies[0].alarmed, true);
  assert.equal(c.enemies[0].atk, atkBefore + 2, 'B1: Alarm increased living enemy ATK by +2');
  console.log('UNIT 5 PASS: Noise clock, Mitte forgiveness 4-1=3, B1 Alarm buffs all enemies');
}

// Unit 6: B2 Enemy Pacts (Torchbearer strips dodge, Crossbow Blood-Trail +6 vs bleeding)
{
  const { api } = loadGame(106);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'scout'];
  api.startRun();
  const n3 = { id: 't_torch', row: 3, col: 0, kind: 'combat', status: 'calm', next: [], visited: true };
  api.state.map.rows[0][0] = n3;
  api.enterNode(n3.id);
  const c = api.state.combat;
  assert.ok(c.enemies.some(e => e.kind === 'torch'), 'Row 3 has Fackelträger');
  assert.equal(api.state.party[2].dodge, 1, 'Scout starts with 1 dodge');
  api.useWeapon(2, 1); // silver_bolt
  api.endPlayerTurn();
  assert.equal(api.state.party[2].dodge, 0, 'B2: Fackelträger Lichtkegel stripped 1 Dodge');

  // Crossbow Blood-Trail (+6 dmg vs bleeding hero)
  const { api: api2 } = loadGame(1061);
  api2.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api2.startRun();
  const n1 = { id: 't_xbow', row: 1, col: 0, kind: 'combat', status: 'calm', next: [], visited: true };
  api2.state.map.rows[0][0] = n1;
  api2.enterNode(n1.id);
  const c2 = api2.state.combat;
  const xbow = c2.enemies.find(e => e.kind === 'crossbow');
  const hound = c2.enemies.find(e => e.kind === 'hound');
  hound.hp = 0; // isolate crossbow
  api2.state.party[0].acted = true; // no front intercept
  api2.state.party[2].acted = true; // no back dodge
  api2.state.party[2].bleed = 3; // ticks 3 -> 2 before enemy attack, so still bleeding when crossbow fires
  const hpBefore = api2.state.party[2].hp;
  xbow.intent = { kind: 'single', targetSlot: 2, dmg: 10, bloodTrail: true, label: 'test' };
  api2.endPlayerTurn();
  // Bleed deals 3 (reduces to 2), then Crossbow deals 10 + 6 (bloodTrail) = 16 -> total loss 19
  assert.equal(hpBefore - api2.state.party[2].hp, 19, 'B2: Crossbow Blood-Trail dealt +6 extra dmg to bleeding hero');
  console.log('UNIT 6 PASS: B2 Fackelträger strips Dodge & Crossbow Blood-Trail (+6)');
}

// Unit 7: B2 Resonance (+1 noise), B4 Boss1 Rally, and Act II Boss2 rotating reaction immunity
{
  const { api } = loadGame(107);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'gunner'];
  api.startRun();
  const n5 = { id: 't_res', row: 5, col: 0, kind: 'combat', status: 'calm', next: [], visited: true };
  api.state.map.rows[0][0] = n5;
  api.enterNode(n5.id);
  const c = api.state.combat;
  assert.equal(api.hasResonanceRinger(c), true, 'Row 5 has Glockenläuter with Resonance');
  const pv = api.previewWeapon(api.state.party[0], api.state.party[0].weapons[1], c.enemies[0]);
  assert.equal(pv.resonanceAdd, 1, 'B2: Glockenläuter Resonance adds +1 noise to loud actions');
  assert.equal(pv.noise, 5);

  // B4 Boss1 Rally (+1 armor recovery & summons Scout when < 3 alive)
  const { api: apiB1 } = loadGame(1071);
  apiB1.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  apiB1.startRun();
  const nb1 = { id: 't_b1', row: 8, col: 0, kind: 'boss', status: 'calm', next: [], visited: true };
  apiB1.state.map.rows[0][0] = nb1;
  apiB1.enterNode(nb1.id);
  const cb1 = apiB1.state.combat;
  const boss1 = cb1.enemies[0];
  boss1.armor = 2; // broke 1 armor
  boss1.intent = apiB1.buildIntentForIndex(boss1, 1, false); // 'rally'
  const countBefore = cb1.enemies.filter(e => e.hp > 0).length;
  apiB1.endPlayerTurn();
  assert.equal(boss1.armor, 3, 'B4: Boss1 Rally restored +1 armor up to maxArmor');
  assert.equal(cb1.enemies.filter(e => e.hp > 0).length, countBefore + 1, 'B4: Boss1 Rally summoned reinforcement Scout');

  // Act II Boss2 rotating reaction immunity
  const { api: apiB2 } = loadGame(1072);
  apiB2.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  apiB2.startRun();
  apiB2.state.act = 2;
  const nb2 = { id: 't_b2', row: 8, col: 0, kind: 'boss', status: 'calm', next: [], visited: true };
  apiB2.state.map.rows[0][0] = nb2;
  apiB2.enterNode(nb2.id);
  const cb2 = apiB2.state.combat;
  const boss2 = cb2.enemies[0];
  cb2.selectedEnemy = 0;
  apiB2.useWeapon(1, 0); // oil on boss2
  apiB2.useWeapon(0, 0); // bash -> AUSGERUTSCHT!
  assert.equal(boss2.lastHitReaction, 'AUSGERUTSCHT!');
  apiB2.endPlayerTurn();
  assert.equal(boss2.immuneReaction, 'AUSGERUTSCHT!', 'Boss2 rotates immunity to last round reaction');
  boss2.oil = true;
  const pvImm = apiB2.previewWeapon(apiB2.state.party[0], apiB2.state.party[0].weapons[0], boss2);
  assert.deepEqual(Array.from(pvImm.blockedByImmunity), ['AUSGERUTSCHT!'], 'Boss2 blocks repeated AUSGERUTSCHT! reaction');
  assert.equal(pvImm.reactions.length, 0);
  console.log('UNIT 7 PASS: B2 Resonance, B4 Boss1 Rally, Boss2 rotating reaction immunity');
}

// Unit 8: Alarm patrol + warehouse + Black Market with alarm relics + start noise <= 2
{
  const { api } = loadGame(108);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'gunner'];
  api.startRun();
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  const c = api.state.combat;
  c.noise = 9; c.peakNoise = 9;
  api.state.unrest = 2;
  for (const e of c.enemies) e.hp = 1;
  api.useWeapon(0, 0);
  api.useWeapon(2, 0);
  const up = api.getReachableFutureNodes(api.state.map);
  assert.ok(up.some(n => n.status === 'patrol'));
  assert.ok(up.some(n => n.kind === 'warehouse'));
  assert.ok(up.some(n => n.kind === 'blackmarket'));
  console.log('UNIT 8 PASS: Alarm spawns patrol + warehouse + Black Market on reachable paths');
}

// Unit 9 (Regression F1): Alarm +4 Block & +2 ATK intent update persist; Boss2 STURMGLOCKE +5 Block persists on all minions
{
  const { api } = loadGame(109);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api.startRun();
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  const c = api.state.combat;
  const guardAtk0 = c.enemies[0].atk;
  const scoutAtk0 = c.enemies[1].atk;
  c.noise = 8;
  api.endPlayerTurn();
  const guard = c.enemies[0];
  const scout = c.enemies[1];
  const reinf = c.enemies[c.enemies.length - 1];
  assert.equal(guard.block, 10, 'F1: Guard keeps Alarm +4 plus front_guard +6 = 10 block');
  assert.equal(scout.block, 4, 'F1: Scout keeps Alarm +4 block after enemy turn');
  assert.equal(reinf.block, 10, 'F1: Alarm reinforcement Guard gets +4 plus front_guard +6 = 10 block');
  assert.equal(reinf.atk, guardAtk0 + 2, 'F1: Alarm reinforcement Guard also gets +2 ATK');
  assert.equal(scout.atk, scoutAtk0 + 2);

  // Act II Boss2 STURMGLOCKE (+5 block to ALL enemies including minions after boss acts)
  const { api: api2 } = loadGame(1091);
  api2.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api2.startRun();
  api2.state.act = 2;
  const nb2 = { id: 'f1_b2', row: 8, col: 0, kind: 'boss', status: 'calm', next: [], visited: true };
  api2.state.map.rows[0][0] = nb2;
  api2.enterNode(nb2.id);
  const c2 = api2.state.combat;
  c2.enemies[0].intent = api2.buildIntentForIndex(c2.enemies[0], 1, false); // STURMGLOCKE (+6 noise, +5 blkAll)
  c2.enemies[1].intent = api2.buildIntentForIndex(c2.enemies[1], 0, false); // torch front
  c2.enemies[2].intent = api2.buildIntentForIndex(c2.enemies[2], 0, false); // scout front
  c2.noise = 0;
  api2.endPlayerTurn();
  assert.ok(c2.enemies[0].block >= 5, `F1: Boss2 keeps >=5 block (got ${c2.enemies[0].block})`);
  assert.ok(c2.enemies[1].block >= 5, `F1: Torch minion keeps STURMGLOCKE +5 block (got ${c2.enemies[1].block})`);
  assert.ok(c2.enemies[2].block >= 5, `F1: Scout minion keeps STURMGLOCKE +5 block (got ${c2.enemies[2].block})`);
  console.log('UNIT 9 PASS (F1): Alarm +4 Block & Boss2 STURMGLOCKE +5 Block persist on all enemies');
}

// Unit 10 (Regression F2): iron_buckler + swapPositions never permanently corrupts base hero armor
{
  const { api } = loadGame(110);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'gunner'];
  api.startRun();
  api.state.relics.push(api.RELIC_DEFS.find(r => r.id === 'iron_buckler'));
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  assert.equal(api.state.party[0].armor, 2, 'F2: Base armor of Front hero not mutated');
  assert.equal(api.effectiveArmor(0), 4, 'F2: Front hero has effective armor 2+2=4 in combat');
  assert.equal(api.effectiveArmor(2), 1, 'F2: Gunner in Back has effective armor 1');
  api.swapPositions(0, 2); // Gunner moves to Front, Bellringer to Back
  assert.equal(api.effectiveArmor(0), 3, 'F2: Gunner now in Front gets iron_buckler (+2 -> 3)');
  assert.equal(api.effectiveArmor(2), 2, 'F2: Bellringer moved to Back has base armor 2');
  // Win combat and verify base armors untouched
  const c = api.state.combat;
  for (const e of c.enemies) e.hp = 1;
  c.selectedEnemy = 0;
  api.useWeapon(0, 0);
  c.selectedEnemy = 1;
  api.useWeapon(2, 0);
  assert.equal(api.state.party.find(h => h.id === 'bellringer').armor, 2, 'F2: Bellringer base armor remains 2 after combat');
  assert.equal(api.state.party.find(h => h.id === 'gunner').armor, 1, 'F2: Gunner base armor remains 1 after combat');
  console.log('UNIT 10 PASS (F2): iron_buckler dynamically follows Front without corrupting armor');
}

// Unit 11 (Regression F3): Shop mod cancel preserves gold/modUsed & tab switching caches options (no free re-roll)
{
  const { api } = loadGame(111);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api.startRun();
  api.state.gold = 50;
  api.openShop(false);
  api.openModPicker('shop');
  const firstOpts = api.state.modPicker.options.map(o => o.id);
  api.selectModWeapon(1, 0);
  api.selectModWeapon(0, 0);
  const repeatOpts = api.state.modPicker.options.map(o => o.id);
  assert.deepEqual(repeatOpts, firstOpts, 'F3: Switching weapon tabs does not re-roll mod options');
  api.cancelModPicker();
  assert.equal(api.state.screen, 'shop');
  assert.equal(api.state.gold, 50, 'F3: Cancelling shop mod does not eat 20 Gold');
  assert.equal(api.state.shop.modUsed, false, 'F3: Cancelling shop mod does not lock modUsed');

  // Re-opening in same shop visit still returns same cached options; committing deducts 20 Gold once
  api.openModPicker('shop');
  assert.deepEqual(api.state.modPicker.options.map(o => o.id), firstOpts, 'F3: Re-opening mod picker in same shop preserves cached options');
  const ok = api.applyWeaponMod(0);
  assert.equal(ok, true);
  assert.equal(api.state.gold, 30, 'F3: Committing shop mod deducts 20 Gold');
  assert.equal(api.state.shop.modUsed, true, 'F3: Committing shop mod sets modUsed = true');
  console.log('UNIT 11 PASS (F3): Shop mod cancel preserves gold & weapon mod options are cached');
}

// Unit 12 (Regression F4): AoE keeps chargedHeavy across all targets and adds non-primary STICHFLAMME +2 noise
{
  const { api } = loadGame(112);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api.startRun();
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  const c = api.state.combat;
  const bombDef = api.WEAPON_DEFS.find(w => w.id === 'thunder_bomb');
  const bombSlot = { def: bombDef, bonusDmg: 0, used: false, mods: ['mod_heavy'] };
  api.state.party[0].weapons.push(bombSlot);
  api.state.party[0].chargedHeavy = true;
  c.enemies[0].oil = false; c.enemies[0].armor = 0; c.enemies[0].hp = 50;
  c.enemies[1].oil = true;  c.enemies[1].armor = 0; c.enemies[1].hp = 50;
  c.selectedEnemy = 0;

  const cardPv = api.previewWeaponCard(api.state.party[0], bombSlot, c.enemies[0]);
  assert.equal(cardPv.usesHeavyCharge, true);
  assert.equal(cardPv.noise, 2, 'F4: previewWeaponCard includes non-primary STICHFLAMME +2 noise (0 charged + 2)');
  assert.ok(cardPv.reactions.includes('STICHFLAMME!'), 'F4: previewWeaponCard surfaces non-primary STICHFLAMME!');

  api.useWeapon(0, api.state.party[0].weapons.length - 1);
  // e0: base 10 + 5 (chargedHeavy) + 5 (STICHFLAMME extraAoe from e1) = 20 dmg -> hp 30
  // e1: base 10 + 5 (chargedHeavy) + 5 (AUSGERUTSCHT) + 9 (STICHFLAMME) = 29 dmg -> hp 21
  assert.equal(c.enemies[0].hp, 30, 'F4: Primary AoE target got chargedHeavy +5 and STICHFLAMME splash');
  assert.equal(c.enemies[1].hp, 21, 'F4: Non-primary AoE target ALSO got chargedHeavy +5');
  assert.equal(c.noise, 2, 'F4: Non-primary STICHFLAMME added +2 noise');
  console.log('UNIT 12 PASS (F4): AoE chargedHeavy applies to all targets & non-primary STICHFLAMME adds +2 noise');
}

// Unit 13 (Regression F5): muffled_shot + powder_wadding stack, charged bell_hammer does not burn firstLoudDone, smoke_vial does not burn velvet_boots
{
  const { api } = loadGame(113);
  api.state.pickedIds = ['bellringer', 'nightblade', 'gunner'];
  api.startRun();
  api.state.relics.push(api.RELIC_DEFS.find(r => r.id === 'powder_wadding'));
  api.state.relics.push(api.RELIC_DEFS.find(r => r.id === 'velvet_boots'));
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  const c = api.state.combat;

  // smoke_vial (target === 'self') must NOT burn velvet_boots (firstAttackDone)
  api.useWeapon(1, 1); // nightblade smoke_vial
  assert.equal(c.firstAttackDone, false, 'F5: Self-target smoke_vial does not burn velvet_boots');
  const pvVelvet = api.previewWeapon(api.state.party[0], api.state.party[0].weapons[1], c.enemies[0]);
  assert.equal(pvVelvet.noise, 0, 'F5: velvet_boots still makes first actual attack 0 noise');

  // bellringer using charged 0-noise bell_hammer must NOT burn gunner's muffled_shot (firstLoudDone)
  c.firstAttackDone = true; // disable velvet_boots to test muffled_shot + powder_wadding cleanly
  api.state.party[0].chargedHeavy = true;
  api.useWeapon(0, 1); // charged bell_hammer (0 noise, bellringer does not have muffled_shot)
  assert.equal(c.firstLoudDone, false, 'F5: Bellringer charged bell_hammer does not burn gunner muffled_shot');

  // gunner lead_pistol (base 3) with muffled_shot (-1) + powder_wadding (-1) = 1
  const pvPistol = api.previewWeapon(api.state.party[2], api.state.party[2].weapons[0], c.enemies[0]);
  assert.equal(pvPistol.noise, 1, 'F5: muffled_shot + powder_wadding stack on lead_pistol (3 -> 1)');
  assert.equal(pvPistol.usedMuffledShot, true);

  // Even with mod_muffle (-1 -> base 2), muffled_shot still lowers it to 1
  api.state.relics = [];
  api.state.party[2].weapons[0].mods.push('mod_muffle');
  const pvMuffled = api.previewWeapon(api.state.party[2], api.state.party[2].weapons[0], c.enemies[0]);
  assert.equal(pvMuffled.noise, 1, 'F5: muffled_shot still reduces mod_muffle lead_pistol from 2 -> 1');
  console.log('UNIT 13 PASS (F5): Noise passives/relics stack and only burn on matching actions');
}

// Unit 14 (Regression F6): openWarehouse triggers level-up & routes to talent screen
{
  const { api } = loadGame(114);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api.startRun();
  api.state.xp = 18; // level 1 needs 22 XP; warehouse gives +10 -> level 2 with 6 XP
  api.openWarehouse();
  assert.equal(api.state.level, 2, 'F6: Warehouse +10 XP triggered level-up');
  assert.equal(api.state.xp, 6, 'F6: Warehouse leftover XP is 6');
  assert.equal(api.state.pendingTalents.length, 1, 'F6: Warehouse queued 1 pending talent draft');
  assert.equal(api.state.screen, 'talent', 'F6: Warehouse routed to talent screen before reward');
  api.pickTalent(0);
  assert.equal(api.state.screen, 'reward', 'F6: Picking warehouse talent proceeds to warehouse reward');
  console.log('UNIT 14 PASS (F6): openWarehouse triggers level-up and talent selection');
}

// Unit 15 (Regression F7): 6 consecutive events never repeat back-to-back
{
  const { api } = loadGame(115);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api.startRun();
  const seenSeq = [];
  for (let i = 0; i < 6; i++) {
    const evNode = { id: `ev_seq_${i}`, row: 0, col: 0, kind: 'event', status: 'calm', next: [], visited: false };
    api.state.map.rows[0][0] = evNode;
    api.state.map.currentNodeId = null;
    api.enterNode(evNode.id);
    seenSeq.push(api.state.mystery.ev.id);
  }
  for (let i = 1; i < seenSeq.length; i++) {
    assert.notEqual(seenSeq[i], seenSeq[i - 1], `F7: Consecutive duplicate event at step ${i}: ${seenSeq.join(' -> ')}`);
  }
  console.log(`UNIT 15 PASS (F7): 6 events with zero consecutive duplicates (${seenSeq.join(' -> ')})`);
}

// Unit 16 (Regression F8): Downed hero cannot be swapped & stunned Torchbearer hides 🔦 badge
{
  const { api } = loadGame(116, true);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api.startRun();
  const n3 = { id: 'f8_torch', row: 3, col: 0, kind: 'combat', status: 'calm', next: [], visited: true };
  api.state.map.rows[0][0] = n3;
  api.enterNode(n3.id);
  const c = api.state.combat;

  // Downed hero swap rejected
  api.state.party[2].hp = 0;
  const swapped = api.swapPositions(0, 2);
  assert.equal(swapped, false, 'F8: swapPositions rejects downed hero');
  assert.equal(api.state.party[0].id, 'bellringer');

  // Torchbearer badge hidden when stunned
  const torch = c.enemies.find(e => e.kind === 'torch');
  assert.ok(api.renderCombat().includes('🔦 −1💨'), 'F8: Active Torchbearer renders light-cone badge');
  torch.stunned = true;
  assert.ok(!api.renderCombat().includes('🔦 −1💨'), 'F8: Stunned Torchbearer omits light-cone badge');
  console.log('UNIT 16 PASS (F8): Downed hero swap blocked & stunned Torchbearer badge hidden');
}

// Unit 17 (Rev. 4 Patrol Fix): Alarm patrol, warehouse, and Black Market ONLY land on forward-reachable nodes
{
  const { api } = loadGame(117);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'gunner'];
  api.startRun();
  // Stand on left-most node of Row 0 -> right-most node of Row 1 (a1_r1_c2) is NOT reachable!
  const map = api.state.map;
  map.rows[0][0].visited = true;
  map.currentNodeId = map.rows[0][0].id;
  const reachableBefore = new Set(api.getReachableFutureNodes(map).map(n => n.id));
  assert.equal(reachableBefore.has('a1_r1_c2'), false, 'a1_r1_c2 is unreachable from left branch a1_r0_c0');

  api.state.unrest = 4;
  api.triggerAlarmMapShift();
  api.syncUnrestMapEffects();

  const allNodes = map.rows.flat();
  const patrols = allNodes.filter(n => n.status === 'patrol');
  const warehouses = allNodes.filter(n => n.kind === 'warehouse');
  const bms = allNodes.filter(n => n.kind === 'blackmarket');
  assert.equal(patrols.length, 1, 'Alarm spawned 1 patrol');
  assert.equal(warehouses.length, 1, 'Alarm spawned 1 warehouse');
  assert.equal(bms.length, 1, 'Unrest 4 opened 1 black market');
  assert.ok(reachableBefore.has(patrols[0].id), `Patrol ${patrols[0].id} is strictly forward-reachable`);
  assert.ok(reachableBefore.has(warehouses[0].id), `Warehouse ${warehouses[0].id} is strictly forward-reachable`);
  assert.ok(reachableBefore.has(bms[0].id), `Black market ${bms[0].id} is strictly forward-reachable`);
  assert.notEqual(patrols[0].kind, 'sabotage', 'Patrol never overwrites sabotage');
  console.log(`UNIT 17 PASS (Rev. 4): Patrol (${patrols[0].id}), Warehouse (${warehouses[0].id}), Black Market (${bms[0].id}) all forward-reachable`);
}

// Unit 18 (Rev. 4 Patrol Fix): Patrol on event, shop, or camp ALWAYS starts Patrol combat
{
  for (const origKind of ['event', 'shop', 'camp']) {
    const { api } = loadGame(118);
    api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
    api.startRun();
    const pNode = { id: `patrol_${origKind}`, row: 2, col: 0, origKind, kind: origKind, status: 'patrol', next: [], visited: false };
    api.state.map.rows[0][0] = pNode;
    api.enterNode(pNode.id);
    assert.equal(api.state.screen, 'combat', `Patrol on ${origKind} node starts combat instead of ${origKind}`);
    assert.ok(api.state.combat.enemies.length === 3, `Patrol on ${origKind} spawns 3-enemy patrol encounter`);
    assert.ok(api.state.combat.enemies.every(e => e.block >= 4), `Patrol enemies start with +4 block`);
  }
  console.log('UNIT 18 PASS (Rev. 4): Patrol status triggers patrol combat on event, shop, and camp');
}

// Unit 19 (Rev. 4 Map Structure): 8 stops before Boss (9 rows), 2 rest stops, Row 5 Boss Sabotages, full DAG connectivity
{
  const { api } = loadGame(119, true);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  api.startRun();
  for (const act of [1, 2]) {
    if (act === 2) {
      api.state.act = 2;
      const nb1 = { id: 'win_b1', row: 8, col: 0, kind: 'boss', status: 'calm', next: [], visited: true };
      api.state.map.rows[0][0] = nb1;
      api.state.act = 1;
      api.enterNode(nb1.id);
      for (const e of api.state.combat.enemies) e.hp = 1;
      api.state.combat.selectedEnemy = 0; api.useWeapon(0, 0);
      api.state.combat.selectedEnemy = 1; api.useWeapon(2, 0);
    }
    const map = api.state.map;
    assert.equal(map.rows.length, 9, `Act ${act}: 9 rows (8 stops + boss)`);
    assert.equal(map.rows[8].length, 1);
    assert.equal(map.rows[8][0].kind, 'boss');
    const campRows = map.rows.filter(row => row.some(n => n.kind === 'camp'));
    assert.equal(campRows.length, 2, `Act ${act}: 2 rest-stop rows (camp)`);
    const sabNodes = map.rows[5].filter(n => n.kind === 'sabotage');
    assert.equal(sabNodes.length, 2, `Act ${act}: Row 5 has 2 sabotage flanks`);
    assert.notEqual(sabNodes[0].sabotageId, sabNodes[1].sabotageId, `Act ${act}: 2 distinct sabotage targets`);
    // Full DAG connectivity: every row 0..7 has outgoing edges; every row 1..8 has >= 1 parent
    for (let r = 0; r < 8; r++) {
      const children = new Set();
      for (const n of map.rows[r]) {
        assert.ok(n.next.length >= 1, `Act ${act} ${n.id} has outgoing edge`);
        for (const tid of n.next) children.add(tid);
      }
      for (const nxt of map.rows[r + 1]) {
        assert.ok(children.has(nxt.id), `Act ${act} ${nxt.id} has incoming parent edge`);
      }
    }
    assert.ok(api.renderMap().includes('Sabotage:'), `Act ${act} map renders sabotage labels`);
  }
  console.log('UNIT 19 PASS (Rev. 4): 8-stop acts (9 rows), 2 rest stops, Row-5 sabotage flanks, connected DAG');
}

// Unit 20 (Rev. 4 Boss Sabotage): Act I (sab_horn, sab_armory) & Act II (sab_bellrope, sab_torches) + canPick guard + Act 2 reset
{
  // sab_horn: gold guard + disables Boss1 rally scout summon & alarm noise
  {
    const { api } = loadGame(1201);
    api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
    api.startRun();
    api.state.gold = 5;
    api.openSabotage({ sabotageId: 'sab_horn' });
    assert.equal(api.pickSabotageChoice(0), false, 'sab_horn quiet choice rejected when gold < 12');
    assert.equal(api.state.sabotage.result, null, 'Rejected sabotage choice does not lock screen');
    api.state.gold = 20;
    assert.equal(api.pickSabotageChoice(0), true);
    assert.ok(api.state.actSabotages.includes('sab_horn'));
    assert.equal(api.state.gold, 8);

    const nb1 = { id: 'sab_b1', row: 8, col: 0, kind: 'boss', status: 'calm', next: [], visited: true };
    api.state.map.rows[0][0] = nb1;
    api.state.map.currentNodeId = null;
    api.enterNode(nb1.id);
    const c = api.state.combat;
    const b1 = c.enemies[0];
    assert.equal(b1.sabotaged, true);
    b1.intent = api.buildIntentForIndex(b1, 1, false); // rally
    assert.equal(b1.intent.noSummon, true);
    assert.equal(b1.intent.noiseAdd, 0);
    const aliveBefore = c.enemies.filter(e => e.hp > 0).length;
    c.noise = 0;
    api.endPlayerTurn();
    assert.equal(c.enemies.filter(e => e.hp > 0).length, aliveBefore, 'sab_horn prevented Boss1 from summoning Scout');
    assert.equal(c.noise, 0, 'sab_horn produced 0 rally noise');

    // Act 2 transition clears actSabotages
    for (const e of c.enemies) e.hp = 1;
    c.selectedEnemy = 0; api.useWeapon(0, 0);
    c.selectedEnemy = 1; api.useWeapon(2, 0);
    assert.equal(api.state.act, 2);
    assert.equal(api.state.actSabotages.length, 0, 'Act 2 transition resets actSabotages');
  }

  // sab_armory: Boss1 starts with 0 armor (max 1) & oil
  {
    const { api } = loadGame(1202);
    api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
    api.startRun();
    api.state.actSabotages.push('sab_armory');
    const nb1 = { id: 'sab_b1a', row: 8, col: 0, kind: 'boss', status: 'calm', next: [], visited: true };
    api.state.map.rows[0][0] = nb1;
    api.enterNode(nb1.id);
    const b1 = api.state.combat.enemies[0];
    assert.equal(b1.armor, 0, 'sab_armory strips Boss1 starting armor to 0');
    assert.equal(b1.maxArmor, 1, 'sab_armory caps Boss1 maxArmor at 1');
    assert.equal(b1.oil, true, 'sab_armory drenches Boss1 in oil');
  }

  // sab_bellrope: Boss2 STURMGLOCKE crippled (0 noise, 0 minion block, +2 self block) + noiseFloor delayed by 2 turns
  {
    const { api } = loadGame(1203);
    api.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
    api.startRun();
    api.state.act = 2;
    api.state.actSabotages.push('sab_bellrope');
    assert.equal(api.noiseFloor(6, true), 0, 'sab_bellrope delays Boss noise floor from R6 to R8');
    assert.equal(api.noiseFloor(8, true), 2, 'sab_bellrope Boss noise floor starts at R8');
    const nb2 = { id: 'sab_b2r', row: 8, col: 0, kind: 'boss', status: 'calm', next: [], visited: true };
    api.state.map.rows[0][0] = nb2;
    api.enterNode(nb2.id);
    const c = api.state.combat;
    c.enemies[0].intent = api.buildIntentForIndex(c.enemies[0], 1, false);
    c.enemies[1].intent = api.buildIntentForIndex(c.enemies[1], 0, false);
    c.enemies[2].intent = api.buildIntentForIndex(c.enemies[2], 0, false);
    assert.equal(c.enemies[0].intent.kind, 'sabotaged_bell');
    c.noise = 0;
    api.endPlayerTurn();
    assert.equal(c.noise, 0, 'sab_bellrope prevents STURMGLOCKE alarm noise');
    assert.equal(c.enemies[0].block, 2, 'sab_bellrope gives Boss2 only +2 self block');
    assert.equal(c.enemies[1].block, 0, 'sab_bellrope gives 0 minion block');
  }

  // sab_torches: Torchbearer extinguished (no dodge strip) & Boss2 immunity disabled for turns 1..3
  {
    const { api } = loadGame(1204, true);
    api.state.pickedIds = ['bellringer', 'ashwitch', 'scout'];
    api.startRun();
    api.state.act = 2;
    api.state.actSabotages.push('sab_torches');
    const nb2 = { id: 'sab_b2t', row: 8, col: 0, kind: 'boss', status: 'calm', next: [], visited: true };
    api.state.map.rows[0][0] = nb2;
    api.enterNode(nb2.id);
    const c = api.state.combat;
    const boss2 = c.enemies[0];
    const torch = c.enemies.find(e => e.kind === 'torch');
    assert.equal(torch.extinguished, true);
    assert.equal(boss2.oil, true);
    assert.ok(!api.renderCombat().includes('🔦 −1💨'), 'sab_torches hides Torchbearer light-cone badge');
    c.selectedEnemy = 0;
    api.useWeapon(0, 0); // bash oiled boss2 -> AUSGERUTSCHT!
    api.useWeapon(2, 1); // scout acts so dodge stays 1 (no passive dodge gain)
    c.enemies.forEach(e => { e.intent = { kind: 'surprised', dmg: 0, label: 'wait' }; });
    api.endPlayerTurn();
    assert.equal(api.state.party[2].dodge, 1, 'sab_torches extinguished Torchbearer did NOT strip Scout dodge');
    assert.equal(boss2.immuneReaction, null, 'sab_torches disabled Boss2 rotating immunity on early turns');
  }
  console.log('UNIT 20 PASS (Rev. 4): All 4 Boss Sabotages (Act I & II) + gold guard + Act 2 reset');
}

// Unit 21 (Rev. 4 New Events): 7 total events, all 4 new events execute cleanly, ev_deserter XP level-up & ev_apothecary nextMarkAll
{
  const { api } = loadGame(121);
  assert.ok(api.MYSTERY_EVENTS.length >= 7, `Expected >= 7 events, got ${api.MYSTERY_EVENTS.length}`);
  const newIds = ['ev_lantern_watch', 'ev_sewer_grate', 'ev_deserter', 'ev_apothecary'];
  for (const eid of newIds) {
    const ev = api.MYSTERY_EVENTS.find(x => x.id === eid);
    assert.ok(ev, `Missing new event ${eid}`);
    for (let ci = 0; ci < ev.choices.length; ci++) {
      const { api: a2 } = loadGame(1210 + ci);
      a2.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
      a2.startRun();
      a2.state.gold = 40;
      a2.state.unrest = 2;
      const res = ev.choices[ci].fn(a2.state);
      assert.ok(typeof res === 'string' && res.length > 0, `${eid} choice ${ci} returned text`);
    }
  }
  // ev_deserter Choice 0 XP triggers talent level-up
  const { api: aXp } = loadGame(1215);
  aXp.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  aXp.startRun();
  aXp.state.gold = 30; aXp.state.xp = 10;
  const evDes = aXp.MYSTERY_EVENTS.find(x => x.id === 'ev_deserter');
  evDes.choices[0].fn(aXp.state);
  assert.equal(aXp.state.level, 2, 'ev_deserter +20 XP triggered level-up');
  assert.equal(aXp.state.pendingTalents.length, 1);

  // ev_apothecary Choice 1 marks all enemies on next combat
  const { api: aMk } = loadGame(1216);
  aMk.state.pickedIds = ['bellringer', 'ashwitch', 'nightblade'];
  aMk.startRun();
  const evApo = aMk.MYSTERY_EVENTS.find(x => x.id === 'ev_apothecary');
  evApo.choices[1].fn(aMk.state);
  assert.equal(aMk.state.nextMarkAll, true);
  aMk.enterNode(aMk.getReachableIds(aMk.state.map)[0]);
  assert.ok(aMk.state.combat.enemies.every(e => e.mark === true), 'ev_apothecary Schlafkraut marks all enemies at combat start');
  console.log('UNIT 21 PASS (Rev. 4): 7 total events verified, ev_deserter level-up & ev_apothecary mark-all');
}

// Unit 22 (Rev. 4 Pistol-Trio Tuning): Gunner reaction noise control (-1 reaction noise) & Black Market heal
{
  const { api } = loadGame(122);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'gunner'];
  api.startRun();
  api.enterNode(api.getReachableIds(api.state.map)[0]);
  const c = api.state.combat;
  c.selectedEnemy = 0;

  // Without reaction: lead_pistol noise = 2 (first loud via muffled_shot)
  const pvPlain = api.previewWeapon(api.state.party[2], api.state.party[2].weapons[0], c.enemies[0]);
  assert.equal(pvPlain.reactionNoise, 0);
  assert.equal(pvPlain.noise, 2);

  // With oil -> STICHFLAMME!: reaction noise reduced 2 -> 1 (total 2+1=3, keepable under Ashwitch -2!)
  api.useWeapon(1, 0); // ashwitch oil_flask
  const pvReact = api.previewWeapon(api.state.party[2], api.state.party[2].weapons[0], c.enemies[0]);
  assert.equal(pvReact.reactionNoise, 1, 'Gunner STICHFLAMME reaction noise reduced 2 -> 1');
  assert.equal(pvReact.noise, 3, 'Gunner oil->pistol first shot totals 3 noise (keepable under Ashwitch -2!)');
  api.useWeapon(2, 0);
  assert.equal(c.noise, 3, 'Actual combat noise is 3 after oil->lead_pistol');

  // Black Market heal
  api.state.gold = 30;
  api.state.party[0].hp = 20;
  api.openShop(true);
  assert.equal(api.buyBlackMarketHeal(), true);
  assert.equal(api.state.gold, 16);
  assert.equal(api.state.party[0].hp, 20 + Math.round(api.state.party[0].maxHp * 0.35));
  assert.equal(api.buyBlackMarketHeal(), false, 'Black Market heal usable once per visit');
  console.log('UNIT 22 PASS (Rev. 4): Gunner reaction noise control (-1) & Black Market heal');
}

// =========================================================================
// PART 2: 4-STRATEGY BENCHMARK + ZERO-DUPLICATE INVARIANT ACROSS ALL RUNS
// =========================================================================

function checkNoDuplicates(api, runTracker = null) {
  const s = api.state;
  if (s.screen === 'reward' && s.reward) {
    const ids = s.reward.choices.map(x => x.id);
    assert.equal(new Set(ids).size, ids.length, `Duplicate reward choices: ${ids}`);
  }
  if (s.screen === 'talent' && s.pendingTalents.length) {
    const ids = s.pendingTalents[0].map(x => x.id);
    assert.equal(new Set(ids).size, ids.length, `Duplicate talent choices: ${ids}`);
    for (const id of ids) assert.ok(!s.talents.some(t => t.id === id), `Owned talent offered: ${id}`);
  }
  if (s.screen === 'shop' && s.shop) {
    const ids = s.shop.offers.map(x => x.def.id);
    assert.equal(new Set(ids).size, ids.length, `Duplicate shop offers: ${ids}`);
    for (const o of s.shop.offers) if (o.kind === 'relic') assert.ok(!s.relics.some(r => r.id === o.def.id), `Owned relic in shop: ${o.def.id}`);
  }
  if (s.screen === 'mod' && s.modPicker) {
    const ids = s.modPicker.options.map(x => x.id);
    assert.equal(new Set(ids).size, ids.length, `Duplicate weapon mod options: ${ids}`);
  }
  if (runTracker && s.screen === 'event' && s.mystery && s.mystery.ev && !s.mystery.result) {
    if (runTracker.lastEvNode !== s.map.currentNodeId) {
      assert.notEqual(s.mystery.ev.id, runTracker.lastEvId, `Consecutive duplicate event: ${s.mystery.ev.id}`);
      runTracker.lastEvId = s.mystery.ev.id;
      runTracker.lastEvNode = s.map.currentNodeId;
    }
  }
}

function playTurn(api, mode) {
  const s = api.state;
  const c = s.combat;

  if (mode === 'wait') {
    if (c.turn >= 4) {
      const ti = api.findFirstTargetableEnemyIdx(c);
      c.selectedEnemy = ti;
      for (let hi = 0; hi < 3 && s.combat === c && c.ap > 0; hi++) {
        const h = s.party[hi];
        if (h.hp <= 0) continue;
        const wi = h.weapons.findIndex(w => !w.used && w.def.noise <= 0 && w.def.dmg > 0);
        if (wi >= 0) { api.useWeapon(hi, wi); break; }
      }
    }
    if (s.combat === c) api.endPlayerTurn();
    return;
  }

  if (mode === 'solo') {
    for (let step = 0; step < 6 && s.combat === c && c.ap > 0; step++) {
      const h = s.party[0];
      if (!h || h.hp <= 0) break;
      const ti = api.findFirstTargetableEnemyIdx(c);
      if (ti < 0) break;
      c.selectedEnemy = ti;
      let bestWi = -1, bestSc = -1;
      h.weapons.forEach((w, wi) => {
        if (w.used || w.def.ap > c.ap) return;
        const pv = api.previewWeapon(h, w, c.enemies[ti]);
        const sc = pv.dmg + (pv.reactions.length ? 15 : 0) + (w.def.blockSelf || 0) * 0.5;
        if (sc > bestSc) { bestSc = sc; bestWi = wi; }
      });
      if (bestWi < 0) break;
      api.useWeapon(0, bestWi);
    }
    if (s.combat === c) api.endPlayerTurn();
    return;
  }

  if (mode === 'loud') {
    for (let step = 0; step < 8 && s.combat === c && c.ap > 0; step++) {
      const ti = api.findFirstTargetableEnemyIdx(c);
      if (ti < 0) break;
      c.selectedEnemy = ti;
      let best = null;
      s.party.forEach((h, hi) => {
        if (h.hp <= 0) return;
        h.weapons.forEach((w, wi) => {
          if (w.used || w.def.ap > c.ap || w.def.noise < 0) return;
          const pv = api.previewWeapon(h, w, c.enemies[ti]);
          const sc = w.def.noise * 12 + pv.dmg + (w.def.target === 'all' ? 8 : 0);
          if (!best || sc > best.sc) best = { hi, wi, sc };
        });
      });
      if (!best) break;
      api.useWeapon(best.hi, best.wi);
    }
    if (s.combat === c) api.endPlayerTurn();
    return;
  }

  // MIXED TACTICAL PLAY
  for (let step = 0; step < 8 && s.combat === c && c.ap > 0; step++) {
    const alive = c.enemies.map((e, i) => ({ e, i })).filter(x => x.e.hp > 0);
    const targetable = alive.filter(x => !api.isEnemyCovered(c, x.e));
    if (!targetable.length) break;

    const mid = s.party[1];
    const midDamp = (mid && mid.hp > 0 && !mid.acted) ? (mid.def.passiveId === 'hush_mid' ? 2 : 1) : 0;
    const fl = api.noiseFloor(c.turn, c.isBoss);
    const urgentAlarm = alive.some(x => x.e.intent?.isAlarm && !x.e.silenced && !x.e.stunned);

    let best = null;
    for (const { e, i: ei } of targetable) {
      s.party.forEach((h, hi) => {
        if (h.hp <= 0) return;
        h.weapons.forEach((w, wi) => {
          if (w.used || w.def.ap > c.ap) return;
          const pv = api.previewWeapon(h, w, e);
          const willKeepQuiet = (c.noise + pv.noise - (hi === 1 ? 0 : midDamp)) <= 3 && fl <= 3;
          const effDmg = pv.dmg > 0 ? Math.max(1, pv.dmg - (w.def.pierce ? 0 : e.armor)) : 0;

          let sc = effDmg * (w.def.target === 'all' ? alive.length * 0.85 : 1);
          if (pv.reactions.length) sc += 16;
          if (pv.grantsChainAp) sc += 18;
          if (pv.usesHeavyCharge) sc += 14;
          // Break guard cover & 3 armor with oil -> slip!
          if ((e.kind === 'guard' || e.armor >= 3) && !e.slipped) {
            if ((w.def.oil || (w.mods || []).includes('mod_oil')) && !e.oil) sc += 22;
            if (pv.slips) sc += 36;
          }
          // Stop Torchbearer / Ringer / Alarm
          if (e.kind === 'torch' && !e.extinguished && !e.slipped && !e.silenced && (pv.slips || pv.silences || effDmg >= e.hp)) sc += 14;
          if (e.intent?.isAlarm && !e.silenced && !e.stunned) {
            if (pv.silences) sc += 38;
            if (effDmg >= e.hp + e.block) sc += 40;
            if (w.def.stun && !willKeepQuiet && (e.intent.noiseAdd || 0) >= 4) sc += 14;
          }
          if ((w.def.oil || (w.mods || []).includes('mod_oil')) && !e.oil) sc += 10;
          if ((w.def.mark || (w.mods || []).includes('mod_mark')) && !e.mark) sc += 12;
          if (w.def.bleed && e.bleed === 0) sc += 8;
          if (effDmg >= e.hp + e.block) sc += 18;
          if (pv.noise < 0 && c.noise >= 2 && c.noise < 8) sc += 14;
          // Respect riposte
          if (e.riposte > 0 && !e.slipped && !e.silenced && !pv.slips && !pv.silences && effDmg > 0 && h.block < e.riposte) sc -= 8;
          const killsLast = alive.length === 1 && effDmg >= e.hp + e.block;
          if (!willKeepQuiet && !killsLast) sc -= pv.noise * (urgentAlarm ? 4 : 11);
          if (hi === 0 && !h.acted) {
            const incFront = alive.reduce((a, x) => a + (x.e.intent?.targetSlot === 0 ? x.e.intent.dmg : 0), 0);
            if (incFront >= 11 && !pv.slips && !pv.grantsChainAp && !pv.usesHeavyCharge) sc -= 9;
          }
          if (hi === 1 && !h.acted && c.noise === 4 && pv.noise >= 0 && !pv.grantsChainAp && !killsLast) sc -= 25;
          if (!best || sc > best.sc) best = { hi, wi, ei, sc };
        });
      });
    }
    if (!best || best.sc < 4) break;
    c.selectedEnemy = best.ei;
    api.useWeapon(best.hi, best.wi);
  }
  if (s.combat === c) api.endPlayerTurn();
}

function simulateRun(mode, heroes, seed, withRender = false) {
  const { api, rng } = loadGame(seed, withRender);
  const s = api.state;
  s.pickedIds = heroes.slice();
  if (withRender) api.render();
  api.startRun();

  let guard = 0;
  const runTracker = { lastEvId: null, lastEvNode: null };
  while (guard++ < 150) {
    if (withRender) api.render();
    checkNoDuplicates(api, runTracker);
    if (s.screen === 'victory') return { won: true, act: 2, quiet: s.quietClears, alarm: s.alarmClears };
    if (s.screen === 'defeat') return { won: false, act: s.act, quiet: s.quietClears, alarm: s.alarmClears };

    if (s.screen === 'map') {
      const ids = api.getReachableIds(s.map);
      let pick = ids[0];
      if (mode === 'mixed') {
        const avgHp = s.party.reduce((a, h) => a + h.hp / h.maxHp, 0) / 3;
        pick = ids.sort((a, b) => {
          const na = api.findNode(s.map, a), nb = api.findNode(s.map, b);
          const score = (n) => {
            if (n.status === 'patrol' || n.status === 'locked') return -5;
            if (n.kind === 'sabotage') return 26;
            if (n.kind === 'warehouse') return 22;
            if (n.kind === 'camp') return (avgHp < 0.72 || s.unrest >= 3) ? 18 : 9;
            if (n.kind === 'blackmarket') return (s.gold >= 14 && avgHp < 0.75) ? 16 : (s.gold >= 26 ? 12 : 4);
            if (n.kind === 'shop') return s.gold >= 24 ? 11 : 3;
            if (n.kind === 'event') return 8;
            if (n.kind === 'combat') return 5;
            return 2;
          };
          return score(nb) - score(na);
        })[0];
      } else {
        pick = ids[Math.floor(rng() * ids.length)];
      }
      api.enterNode(pick);
    } else if (s.screen === 'combat') {
      let turns = 0;
      while (s.screen === 'combat' && turns++ < 35) {
        if (withRender) api.render();
        playTurn(api, mode);
      }
      if (s.screen === 'combat') return { won: false, act: s.act, quiet: s.quietClears, alarm: s.alarmClears };
    } else if (s.screen === 'talent') {
      api.pickTalent(0);
    } else if (s.screen === 'mod') {
      checkNoDuplicates(api, runTracker);
      if (s.modPicker.options.length) api.applyWeaponMod(0);
      else api.cancelModPicker();
    } else if (s.screen === 'reward') {
      const rw = s.reward;
      const ri = rw.choices.findIndex(c => c.kind === 'relic');
      const wi = rw.choices.findIndex(c => c.kind === 'weapon');
      if (ri >= 0) api.pickReward(ri, 0);
      else if (wi >= 0 && s.party.some(h => h.weapons.length < 4)) {
        const hi = s.party.findIndex(h => h.weapons.length < 4);
        api.pickReward(wi, hi);
      } else api.pickReward(rw.choices.length - 1, 0);
    } else if (s.screen === 'shop') {
      const avgHp = s.party.reduce((a, h) => a + h.hp / h.maxHp, 0) / 3;
      if (mode === 'mixed' && s.shop.isBlackMarket && avgHp < 0.72 && s.gold >= 14) {
        api.buyBlackMarketHeal();
      }
      s.shop.offers.forEach((o, oi) => {
        if (o.bought || s.gold < o.cost) return;
        if (o.kind === 'relic') api.buyOffer(oi, 0);
        else if (mode === 'loud' && o.def.noise >= 3) {
          const hi = s.party.findIndex(h => h.weapons.length < 4);
          if (hi >= 0) api.buyOffer(oi, hi);
        } else if (mode === 'mixed' && o.def.noise <= 1 && s.party.some(h => h.weapons.length < 3)) {
          const hi = s.party.findIndex(h => h.weapons.length < 3);
          if (hi >= 0) api.buyOffer(oi, hi);
        }
      });
      if (mode === 'mixed' && s.gold >= 20 && !s.shop.modUsed) {
        api.openModPicker('shop');
        if (s.modPicker.options.length) api.applyWeaponMod(0);
        else api.cancelModPicker();
      }
      s.screen = 'map';
    } else if (s.screen === 'camp') {
      const avgHp = s.party.reduce((a, h) => a + h.hp / h.maxHp, 0) / 3;
      if (mode === 'mixed' && avgHp >= 0.74 && s.unrest <= 2) {
        api.campAction('mod');
        if (s.screen === 'mod' && s.modPicker.options.length) api.applyWeaponMod(0);
        s.screen = 'map';
      } else {
        api.campAction(s.unrest >= 3 && mode === 'mixed' ? 'hide' : 'rest');
        s.screen = 'map';
      }
    } else if (s.screen === 'sabotage') {
      if (mode === 'mixed') {
        if (!api.pickSabotageChoice(0)) api.pickSabotageChoice(1);
      } else {
        api.pickSabotageChoice(2);
      }
      s.screen = s.pendingTalents.length > 0 ? 'talent' : 'map';
    } else if (s.screen === 'event') {
      const ev = s.mystery.ev;
      const avgHp = s.party.reduce((a, h) => a + h.hp / h.maxHp, 0) / 3;
      let ci = 0;
      if (mode === 'mixed') {
        if (ev.id === 'ev_smuggler' && s.unrest > 2) ci = s.gold >= 18 ? 1 : 2;
        else if (ev.id === 'ev_apothecary') ci = avgHp < 0.70 && s.gold >= 16 ? 0 : (s.unrest <= 2 || s.gold >= 10 ? 1 : 2);
        else if (ev.id === 'ev_deserter') ci = s.gold >= 16 ? 0 : (s.unrest <= 1 ? 1 : 2);
        else if (ev.id === 'ev_sewer_grate') ci = s.unrest >= 3 && avgHp > 0.60 ? 0 : 2;
      }
      const ch = ev.choices[ci] || ev.choices[0];
      const res = ch.fn(s);
      if (s.screen === 'mod') {
        if (s.modPicker.options.length) api.applyWeaponMod(0);
        s.screen = s.pendingTalents.length > 0 ? 'talent' : 'map';
      } else {
        s.mystery.result = res;
        s.screen = s.pendingTalents.length > 0 ? 'talent' : 'map';
      }
    }
  }
  return { won: false, act: s.act, quiet: s.quietClears, alarm: s.alarmClears };
}

for (let i = 1; i <= 6; i++) simulateRun('mixed', ['bellringer', 'ashwitch', 'nightblade'], i * 23, true);
console.log('RENDER_SMOKE_OK (6 full runs rendered)');

const N = Number(process.argv[2] || 200);
const TESTS = [
  { label: '1. Immer laut',             mode: 'loud',  heroes: ['bellringer', 'ashwitch', 'gunner'] },
  { label: '2. Abwarten / Passiv',      mode: 'wait',  heroes: ['bellringer', 'ashwitch', 'nightblade'] },
  { label: '3. Immer derselbe Held',    mode: 'solo',  heroes: ['nightblade', 'ashwitch', 'scout'] },
  { label: '4a. Gemischt (Ketten-Trio)',mode: 'mixed', heroes: ['bellringer', 'ashwitch', 'nightblade'] },
  { label: '4b. Gemischt (Schatten)',   mode: 'mixed', heroes: ['bellringer', 'reaper', 'scout'] },
  { label: '4c. Gemischt (Öl+Pistole)', mode: 'mixed', heroes: ['bellringer', 'ashwitch', 'gunner'] }
];

console.log(`\n--- 4-STRATEGY BENCHMARK Rev. 4 (${N} seeds each) ---`);
for (const t of TESTS) {
  let wins = 0, act1 = 0, quiet = 0, alarm = 0;
  for (let i = 1; i <= N; i++) {
    const r = simulateRun(t.mode, t.heroes, i * 131 + 17);
    if (r.won) wins++;
    if (r.won || r.act >= 2) act1++;
    quiet += r.quiet; alarm += r.alarm;
  }
  console.log(`${t.label.padEnd(28)} | Act1: ${String(Math.round(act1 / N * 100)).padStart(3)}% | Win: ${String(Math.round(wins / N * 100)).padStart(3)}% | Stille/Run: ${(quiet / N).toFixed(1)} | Alarm/Run: ${(alarm / N).toFixed(1)}`);
}
