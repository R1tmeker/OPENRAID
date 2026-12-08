import test from 'node:test';
import assert from 'node:assert/strict';
import { compareSquadPlans, decodeSquadSnapshot, encodeSquadSnapshot, makeSquadSnapshot } from '../../ui/js/squad-plan.js';

const goal = (id, mapKeys, rest) => ({ id, text: id, mapKeys, ...rest });
const data = {
  mapOrder: ['woods', 'customs', 'factory', 'reserve'],
  quests: [
    { id: 'my', name: 'Мои цели', mapKey: 'customs', objectives: [
      goal('shared', ['customs', 'customs'], { count: 2 }),
      goal('already-done', ['customs']), goal('optional', ['customs'], { optional: true }),
      goal('handover', ['customs'], { kind: 'handover' }), goal('choose-mode', ['customs'], { modes: 'pve' }),
      goal('no-map', []), goal('same-id', ['woods']),
    ] },
    { id: 'theirs', name: 'Друга', objectives: [goal('same-id', ['woods']), goal('only-friend', ['factory'])] },
    { id: 'mine-only', objectives: [goal('extra', ['reserve'])] },
    { id: 'past', objectives: [goal('done', ['customs'])] },
    { id: 'wrong-mode', requirements: { modes: 'pve' }, objectives: [goal('other', ['reserve'])] },
  ],
};
const store = {
  data, config: { activeProfile: 'pvp' },
  state: {
    questState: { my: 1, 'mine-only': 1, past: 2, 'wrong-mode': 1 },
    objectiveState: { 'my.already-done': 1, 'my.shared': 1 },
    player: { customs: { x: 25, z: 92 } },
  },
};

const wire = (value) => 'OR1.' + Buffer.from(JSON.stringify(value)).toString('base64url');

test('exports only active valid quest IDs and unfinished raid objective IDs, never personal data', () => {
  const snapshot = makeSquadSnapshot(store);
  assert.deepEqual(snapshot, { mode: 'pvp', quests: [
    ['my', ['shared', 'no-map', 'same-id']],
    ['mine-only', ['extra']],
  ] });
  assert.deepEqual(decodeSquadSnapshot('\n' + encodeSquadSnapshot(snapshot) + '\n'), snapshot);
});

test('rejects unknown versions, oversized input, injection, and duplicate IDs', () => {
  for (const code of [
    '', 'x'.repeat(130_100), 'OR2.foo', 'OR1.🚫', 'OR1.e', wire(['xxx', []]), wire(['pvp', [['<svg onload=a>', []]]]),
    wire(['pvp', [['my', ['a', 'a']]]]), wire(['pvp', [['my', []], ['my', []]]]), wire(['pvp', [[null, []]]]),
    wire(['pvp', [['my', [2]]]]),
  ]) assert.throws(() => decodeSquadSnapshot(code));
});

test('ranks actual shared goals first, then maps for both players, and keeps unknown/unmapped records out', () => {
  const before = structuredClone(store);
  const mine = makeSquadSnapshot(store);
  const friend = { mode: 'pvp', quests: [['my', ['shared', 'not-here']], ['theirs', ['same-id', 'only-friend']], ['new-after-update', ['new']]] };
  const out = compareSquadPlans(data, mine, friend);
  assert.deepEqual(out.maps.map((row) => row.key), ['customs', 'woods', 'factory', 'reserve']);
  assert.equal(out.maps[0].shared.length, 1);
  assert.equal(out.maps[1].shared.length, 0);
  assert.equal(out.maps[1].mine.length, 1);
  assert.equal(out.maps[1].friend.length, 1);
  assert.deepEqual(out.maps[1].ownQuestIds, ['my']);
  assert.deepEqual(out.maps[2].ownQuestIds, []);
  assert.equal(out.unmapped, 1);
  assert.equal(out.friendUnknown, 2);
  assert.deepEqual(store, before);
});

test('same quest but different remaining objectives are not shared', () => {
  const mine = { mode: 'pvp', quests: [['my', ['shared']]] };
  const friend = { mode: 'pvp', quests: [['my', ['already-done']]] };
  assert.equal(compareSquadPlans(data, mine, friend).maps[0].shared.length, 0);
});
test('refuses comparisons across PvP, PvE and SPT', () => {
  for (const mode of ['pve', 'spt']) assert.throws(() => compareSquadPlans(data, makeSquadSnapshot(store), { mode, quests: [] }), /одного режима/);
});
