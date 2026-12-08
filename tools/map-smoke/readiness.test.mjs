import test from 'node:test';
import assert from 'node:assert/strict';
import { rankRaidMaps, readinessInventoryRows } from '../../ui/js/raid-readiness.js';

const objective = (id, fields = {}) => ({ id, kind: 'locate', count: 1, ...fields });
const fixture = () => ({
  config: { activeProfile: 'pvp' },
  state: { questState: { q: 1, another: 1, inactive: 0, readyToTurnIn: 3, pve: 1 }, objectiveState: { 'q.complete': 3, 'q.plant': 1 } },
  raidPrep: { mode: 'pvp', inventoryByMode: { pvp: { key: 0, marker: 2 }, pve: { key: 2, marker: 0 }, spt: { spare: 0 } } },
  data: { mapOrder: ['customs', 'woods', 'factory'], quests: [
    { id: 'q', name: 'q', mapKey: 'customs', objectives: [
      objective('single'), objective('single'),
      objective('complete', { count: 3 }),
      objective('remote', { mapKeys: ['woods'] }),
      objective('known-absent', { requiredKeyIds: ['key'] }),
      objective('unknown', { requiredKeyIds: ['spare'] }),
      objective('hand', { kind: 'handover' }),
      objective('optional', { optional: true }),
      objective('plant', { kind: 'plant', count: 3, actionItemIds: ['marker'] }),
      objective('ambiguous', { kind: 'plant', actionItemIds: ['a', 'b'] }),
      objective('variants', { kind: 'locate', modes: 'pve' }),
    ] },
    { id: 'another', name: 'another', mapKey: 'customs', objectives: [objective('consume-more', { kind: 'mark', actionItemIds: ['marker'] })] },
    { id: 'inactive', mapKey: 'factory', objectives: [objective('never')] },
    { id: 'readyToTurnIn', mapKey: 'factory', objectives: [objective('not-active')] },
    { id: 'pve', mapKey: 'factory', requirements: { modes: 'pve' }, objectives: [objective('pve-only')] },
  ] },
});
const find = (result, id) => result.objectives.find((row) => JSON.parse(row.key)[1] === id);

test('counts distinct unfinished active raid objectives at their map, not handovers', () => {
  const ranked = rankRaidMaps(fixture());
  assert.deepEqual(ranked.map((row) => row.mapKey), ['customs', 'woods']);
  assert.deepEqual(ranked[0].counts, { ready: 2, missing: 2, check: 2 });
  assert.equal(find(ranked[0], 'complete'), undefined);
  assert.equal(find(ranked[0], 'remote'), undefined);
  assert.equal(find(ranked[1], 'remote').status, 'ready');
  assert.equal(find(ranked[0], 'hand'), undefined);
});

test('zero means confirmed absent and empty means unknown; no guessing alternate cargo', () => {
  const [customs] = rankRaidMaps(fixture());
  assert.equal(find(customs, 'known-absent').status, 'missing');
  assert.equal(find(customs, 'known-absent').needed[0].available, 0);
  assert.equal(find(customs, 'unknown').status, 'check');
  assert.equal(find(customs, 'unknown').needed[0].available, null);
  assert.equal(find(customs, 'ambiguous').status, 'check');
  assert.deepEqual(find(customs, 'ambiguous').needed, []);
});

test('does not allocate the same consumable twice; keys can be reused', () => {
  const store = fixture();
  store.raidPrep.inventoryByMode.pvp.key = 1;
  store.data.quests[1].objectives.push(objective('reuse', { requiredKeyIds: ['key'] }));
  const [customs] = rankRaidMaps(store);
  assert.equal(find(customs, 'plant').remaining, 2);
  assert.equal(find(customs, 'plant').status, 'ready');
  assert.equal(find(customs, 'consume-more').status, 'missing');
  assert.equal(find(customs, 'reuse').status, 'ready');
  assert.equal(find(customs, 'known-absent').status, 'ready');
  assert.deepEqual(readinessInventoryRows(store, 'customs').find((row) => row.itemId === 'marker'), { itemId: 'marker', count: 3, owned: 2, missing: 1 });
});

test('inventory and mission modes stay separated even when PvE objectives appear in SPT', () => {
  const store = fixture();
  store.config.activeProfile = 'pve';
  let ranked = rankRaidMaps(store);
  assert.equal(find(ranked[0], 'known-absent').status, 'ready');
  assert.equal(find(ranked[0], 'plant').status, 'missing');
  assert(ranked.some((row) => row.mapKey === 'factory'));
  store.config.activeProfile = 'spt';
  ranked = rankRaidMaps(store);
  assert.equal(find(ranked[0], 'known-absent').status, 'check');
  assert.equal(find(ranked[0], 'unknown').status, 'missing');
});
