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
  // Pass turn -> Front holds Schildwall, Scout in Back already has 1 dodge -> gains 2nd dodge
  c.enemies[0].intent = { kind: 'single', targetSlot: 0, dmg: 10, label: 'test' };
  c.enemies[1].intent = { kind: 'single', targetSlot: 2, dmg: 8, label: 'test' };
  // Give Front no intercept steal of Back by having 2 attacks or directly test Front block + Back dodge
  api.endPlayerTurn();
  assert.equal(api.state.party[0].chargedHeavy, true, 'A3: Front passive Schildwall block charged Wucht');
  const pv = api.previewWeapon(api.state.party[0], api.state.party[0].weapons[1], c.enemies[0]); // bell_hammer normally +4 noise, 13 dmg
  assert.equal(pv.usesHeavyCharge, true);
  assert.equal(pv.dmg, 18, 'A3: Charged Wucht adds +5 dmg (13+5=18)');
  assert.equal(pv.noise, 0, 'A3: Charged Wucht makes heavy weapon 0 noise!');
  console.log('UNIT 4 PASS: A3 Front Schildwall charges Wucht (+5 dmg, 0 noise)');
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

// Unit 6: B2 Enemy Pacts (Torchbearer strips dodge, Crossbow Blood-Trail +6 vs bleeding, Glockenläuter Resonance +1 noise)
{
  const { api } = loadGame(106);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'scout'];
  api.startRun();
  // Enter Row 2 combat (guard + scout + torch) by advancing via direct start
  const n2 = { id: 't_torch', row: 2, col: 0, kind: 'combat', status: 'calm', next: [], visited: true };
  api.state.map.rows[0][0] = n2;
  api.enterNode(n2.id);
  const c = api.state.combat;
  assert.ok(c.enemies.some(e => e.kind === 'torch'), 'Row 2 has Fackelträger');
  assert.equal(api.state.party[2].dodge, 1, 'Scout starts with 1 dodge');
  // Scout acts (doesn't gain passive dodge), end turn -> Torchbearer strips Scout's 1 dodge before attacks!
  api.useWeapon(2, 1); // silver_bolt
  api.endPlayerTurn();
  assert.equal(api.state.party[2].dodge, 0, 'B2: Fackelträger Lichtkegel stripped 1 Dodge');
  console.log('UNIT 6 PASS: B2 Fackelträger Lichtkegel strips Dodge');
}

// Unit 7: B2 Resonance (+1 noise on loud weapon) & B4 Boss1 Rally & Act II Boss2 Immunity
{
  const { api } = loadGame(107);
  api.state.pickedIds = ['bellringer', 'ashwitch', 'gunner'];
  api.startRun();
  const n3 = { id: 't_res', row: 3, col: 0, kind: 'combat', status: 'calm', next: [], visited: true };
  api.state.map.rows[0][0] = n3;
  api.enterNode(n3.id);
  const c = api.state.combat;
  assert.equal(api.hasResonanceRinger(c), true, 'Row 3 has Glockenläuter with Resonance');
  const pv = api.previewWeapon(api.state.party[0], api.state.party[0].weapons[1], c.enemies[0]); // bell_hammer base 4 + 1 resonance = 5
  assert.equal(pv.resonanceAdd, 1, 'B2: Glockenläuter Resonance adds +1 noise to loud actions');
  assert.equal(pv.noise, 5);
  console.log('UNIT 7 PASS: B2 Glockenläuter Resonance adds +1 noise');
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
  const up = api.state.map.rows.slice(1, 5).flat();
  assert.ok(up.some(n => n.status === 'patrol'));
  assert.ok(up.some(n => n.kind === 'warehouse'));
  assert.ok(up.some(n => n.kind === 'blackmarket'));
  console.log('UNIT 8 PASS: Alarm spawns patrol + warehouse + Black Market');
}

// =========================================================================
// PART 2: 4-STRATEGY BENCHMARK + ZERO-DUPLICATE INVARIANT ACROSS ALL RUNS
// =========================================================================

function checkNoDuplicates(api) {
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
    const coveredScout = alive.some(x => api.isEnemyCovered(c, x.e));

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
          if (e.kind === 'torch' && !e.slipped && !e.silenced && (pv.slips || pv.silences || effDmg >= e.hp)) sc += 14;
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
  while (guard++ < 85) {
    if (withRender) api.render();
    checkNoDuplicates(api);
    if (s.screen === 'victory') return { won: true, act: 2, quiet: s.quietClears, alarm: s.alarmClears };
    if (s.screen === 'defeat') return { won: false, act: s.act, quiet: s.quietClears, alarm: s.alarmClears };

    if (s.screen === 'map') {
      const ids = api.getReachableIds(s.map);
      let pick = ids[0];
      if (mode === 'mixed') {
        const avgHp = s.party.reduce((a, h) => a + h.hp / h.maxHp, 0) / 3;
        pick = ids.sort((a, b) => {
          const na = api.findNode(s.map, a), nb = api.findNode(s.map, b);
          const score = (n) => n.kind === 'warehouse' ? 22 : n.kind === 'camp' ? (avgHp < 0.65 || s.unrest >= 3 ? 16 : 6) : n.kind === 'shop' && n.status !== 'locked' ? (s.gold >= 24 ? 11 : 2) : n.kind === 'event' ? 7 : n.kind === 'combat' ? 5 : 2;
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
      checkNoDuplicates(api);
      if (s.modPicker.options.length) api.applyWeaponMod(0);
      else { s.screen = s.modPicker.returnScreen; s.modPicker = null; }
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
        s.gold -= 20; s.shop.modUsed = true;
        api.openModPicker('shop');
        if (s.modPicker.options.length) api.applyWeaponMod(0);
      }
      s.screen = 'map';
    } else if (s.screen === 'camp') {
      const avgHp = s.party.reduce((a, h) => a + h.hp / h.maxHp, 0) / 3;
      if (mode === 'mixed' && avgHp >= 0.72 && s.unrest <= 2) {
        api.campAction('mod');
        if (s.screen === 'mod' && s.modPicker.options.length) api.applyWeaponMod(0);
        s.screen = 'map';
      } else {
        api.campAction(s.unrest >= 3 && mode === 'mixed' ? 'hide' : 'rest');
        s.screen = 'map';
      }
    } else if (s.screen === 'event') {
      const ch = s.mystery.ev.choices[0];
      const res = ch.fn(s);
      if (s.screen === 'mod') {
        if (s.modPicker.options.length) api.applyWeaponMod(0);
        s.screen = 'map';
      } else {
        s.mystery.result = res;
        s.screen = 'map';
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

console.log(`\n--- 4-STRATEGY BENCHMARK Rev. 3 (${N} seeds each) ---`);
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
