import test from 'node:test';
import assert from 'node:assert/strict';
import { getMapRaidChecklist } from '../../ui/js/raid-checklist.js';
import { getQuickItemDetails } from '../../ui/js/item-quick.js';
import { rankQuickSearch } from '../../ui/js/quick-search.js';

const objective = (id, kind, opts = {}) => ({ id, kind, count: 4, mapKeys: ['customs'], actionItemIds: ['watch'], ...opts });
const fixture = () => ({
  config: { activeProfile: 'pvp' },
  data: {
    mapOrder: ['customs'],
    mapNames: { customs: 'Таможня' },
    itemProps: { watch: { width: 2, height: 1 } },
    items: { watch: { id: 'watch', name: 'Бронзовые часы', shortName: 'Часы', price: 250, questIds: ['q'] }, marker: { id: 'marker', name: 'Маркер MS2000', shortName: 'MS2000', price: 100 } },
    quests: [
      { id: 'q', name: 'Проверка', trader: 'Прапор', mapKey: 'customs', objectives: [
        objective('find', 'collect', { requiredKeyIds: ['key'] }),
        objective('give', 'handover', { foundInRaid: true, actionItemIds: ['watch', 'alternate', 'watch'] }),
        objective('marker', 'mark', { count: 1, actionItemIds: ['marker'] }),
        objective('unknown', 'collect', { actionItemIds: [] }),
        objective('pve', 'collect', { modes: 'pve' }),
        objective('optional', 'handover', { optional: true }),
        objective('othermap', 'collect', { mapKeys: ['woods'] }),
      ] },
    ],
  },
  state: { questState: { q: 1 }, objectiveState: { 'q.find': 2, 'q.give': 1 } },
  fleaRegular: { fetchedUtc: '2026-12-01T10:00:00Z', items: { watch: { last: 360, average: 330 } } },
  fleaPve: { items: { watch: { average: 600 } } },
});

test('three stages keep independent quantities, reference the quest, and preserve FiR and alternatives', () => {
  const {data, state} = fixture();
  const r = getMapRaidChecklist(data, state, 'customs', { profile: 'pvp' });
  assert.deepEqual(r.items.map((row) => row.itemId), ['key', 'marker']);
  assert.deepEqual(r.lootStages.find.map((row) => [row.objectiveId, row.remaining]), [['find', 2], ['unknown', 4]]);
  assert.deepEqual(r.lootStages.handover.map((row) => [row.remaining, row.itemIds, row.foundInRaid, row.questId]), [[3, ['watch', 'alternate'], true, 'q']]);
  assert.deepEqual(r.lootStages.find[1].itemIds, [], 'Unknown item does not become an invented one');
});

test('filtering out an objective or all planned quests removes its cargo', () => {
  const {data, state} = fixture();
  assert.equal(getMapRaidChecklist(data, state, 'customs', { questIds: [] }).lootStages.find.length, 0);
  const r = getMapRaidChecklist(data, state, 'customs', { questIds: ['q'], excluded: new Set(['["q","give"]']) });
  assert.equal(r.lootStages.handover.length, 0);
});

test('quick prices label source, isolate PvP/PvE, and never describe base value as flea data', () => {
  const s = fixture();
  let r = getQuickItemDetails(s, 'watch');
  assert.equal(r.price, 360);
  assert.equal(r.perSlot, 180);
  assert.equal(r.average, 330);
  assert.equal(r.updated, '2026-12-01T10:00:00Z');
  assert.equal(r.uses[0].foundInRaid, true);
  assert.equal(r.owned, null);
  s.config.activeProfile = 'pve';
  r = getQuickItemDetails(s, 'watch');
  assert.equal(r.price, 600);
  assert.match(r.priceSource, /средняя/);
  s.config.activeProfile = 'spt';
  r = getQuickItemDetails(s, 'watch');
  assert.equal(r.price, 250);
  assert.match(r.priceSource, /каталога/);
});

test('completed requirements stop generating keep warnings; hideout and Kappa are independent', () => {
  const s = fixture();
  s.state.questState.q = 2;
  s.data.items.watch.kappa = true;
  s.hideout = { stations: [{ id: 'base', name: 'Вентиляция', levels: [{ level: 2, itemRequirements: [{ item: { id: 'watch' }, count: 2 }] }] }] };
  let r = getQuickItemDetails(s, 'watch');
  assert.equal(r.uses.length, 0);
  assert.equal(r.kappaNeeded, true);
  assert.equal(r.hideout[0].count, 2);
  s.state.kappa = { watch: true };
  s.state.hideoutLevels = { base: 2 };
  r = getQuickItemDetails(s, 'watch');
  assert.equal(r.kappaNeeded, false);
  assert.equal(r.hideout.length, 0);
});

test('exact item matches surface above numerous quests; item-only mode never returns quests', () => {
  const {data,state} = fixture();
  for (let i = 1; i < 50; i++) data.quests.push({ id: String(i), name: 'Найти MS2000 ' + i });
  assert.equal(rankQuickSearch(data, state, 'MS2000')[0].id, 'marker');
  assert.deepEqual(rankQuickSearch(data, state, 'бронзовые часы', { itemsOnly: true }).map((r) => r.id), ['watch']);
  assert.deepEqual(rankQuickSearch(data, state, '', { itemsOnly: true }), []);
});
