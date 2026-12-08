import test from 'node:test';
import assert from 'node:assert/strict';
import {
  exitKey, getPlanExit, getRaidPlan, setPlanMap, setPlanPrepared, setPlanQuest,
} from '../../ui/js/raid-plan.js';

const marker = (id, map, count = 1) => ({ id, kind: 'mark', mapKeys: [map], count, actionItemIds: ['marker'] });
const exit = (id, faction) => ({ id, name: 'RUAF', faction, x: -9, z: 7, requirement: 'условие' });
const fixture = () => ({
  config: { activeProfile: 'pvp' },
  data: {
    mapOrder: ['customs', 'woods'],
    extracts: { customs: [exit('one', 'pmc'), exit('two', 'scav')] },
    quests: [
      { id: 'a', name: 'Нефтянка', mapKey: 'customs', objectives: [marker('a1', 'customs', 4), marker('a2', 'woods', 6)] },
      { id: 'b', name: 'Готово', mapKey: 'customs', objectives: [marker('b1', 'customs')] },
      { id: 'c', name: 'Чужой режим', mapKey: 'customs', requirements: { modes: 'pve' }, objectives: [marker('c1', 'customs')] },
      { id: 'd', name: 'Лес', mapKey: 'woods', objectives: [marker('d1', 'woods')] },
    ],
  },
  state: { questState: { a: 1, b: 3, c: 1, d: 1 }, objectiveState: { 'a.a1': 1 } },
  raidPrep: { selectedMap: 'customs', autoIncludeActiveQuests: true, mode: 'pvp' },
});

test('plan is scoped to map, profile and unfinished objectives', () => {
  const s = fixture();
  setPlanQuest(s, ['b', 'c'], true);
  let p = getRaidPlan(s);
  assert.deepEqual(p.selectedIds, ['a']);
  assert.equal(p.items[0].count, 3);
  assert.equal(p.items[0].missing, null);
  s.raidPrep.excludedObjectives = ['a.a1'];
  assert.equal(getRaidPlan(s).items.length, 0);
  assert.deepEqual(getRaidPlan(s, 'woods').selectedIds, ['a', 'd']);
});

test('an explicit empty plan does not auto-add excluded active quests', () => {
  const s = fixture();
  setPlanQuest(s, ['a'], false);
  assert.deepEqual(getRaidPlan(s).selectedIds, []);
  assert.deepEqual(getRaidPlan(s, 'woods').selectedIds, ['a', 'd']);
  setPlanQuest(s, ['a'], true);
  assert.deepEqual(getRaidPlan(s).selectedIds, ['a']);
});

test('duplicate exit labels are not conflated, changing map clears stale exit', () => {
  const s = fixture();
  s.raidPrep.selectedExtract = 'RUAF';
  assert.equal(getPlanExit(s, 'customs'), null);
  const target = s.data.extracts.customs[1];
  s.raidPrep.selectedExtract = exitKey(target);
  assert.equal(getPlanExit(s, 'customs'), target);
  assert.equal(getRaidPlan(s).exitCondition.text, 'условие');
  assert.equal(setPlanMap(s, 'woods'), true);
  assert.equal(s.raidPrep.selectedExtract, '');
});

test('checkmarks are shared but do not leak to a different map', () => {
  const s = fixture();
  s.raidPrep.inventoryByMode = { pvp: { marker: 1 } };
  const row = getRaidPlan(s).items[0];
  assert.equal(row.missing, 2);
  setPlanPrepared(s, [row.storageKey], true);
  assert.equal(getRaidPlan(s).items[0].prepared, true);
  assert.equal(getRaidPlan(s, 'woods').items[0].prepared, false);
  setPlanPrepared(s, [row.storageKey], false);
  assert.equal(getRaidPlan(s).items[0].prepared, false);
});
