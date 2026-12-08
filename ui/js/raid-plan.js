// The persisted raidPrep object is the single source of truth for the plan.
import { getMapRaidChecklist, includesQuestMode } from './raid-checklist.js';

export function questOnMap(quest, mapKey) {
  return quest.mapKey === mapKey || (quest.objectives || []).some((objective) => objective.mapKeys?.includes(mapKey));
}

export function raidPlanQuests({ data, state, config, raidPrep }, mapKey) {
  const mode = (config.activeProfile || raidPrep.mode || 'pvp').toLowerCase();
  return (data.quests || []).filter((quest) => {
    const status = state.questState?.[quest.id] || 0;
    const validMode = includesQuestMode(quest.requirements?.modes, mode);
    return status < 2 && validMode && questOnMap(quest, mapKey);
  });
}

export function plannedMapKey(store) {
  const { data, config, state, raidPrep } = store;
  const order = data.mapOrder || [];
  if (order.includes(raidPrep.selectedMap)) return raidPrep.selectedMap;
  const preferred = order.find((key) => raidPlanQuests(store, key).some((q) => state.questState?.[q.id] === 1));
  if (preferred) return preferred;
  return order.includes(config.lastMap) ? config.lastMap : order[0] || '';
}

export function setPlanMap(store, mapKey) {
  if (!store.data.mapOrder?.includes(mapKey) || store.raidPrep.selectedMap === mapKey) return false;
  store.raidPrep.selectedMap = mapKey;
  // A destination from a different map is never carried to the new one.
  store.raidPrep.selectedExtract = '';
  return true;
}

export function exitKey(exit) {
  if (!exit) return '';
  // Older datasets have no ID. Coordinates and faction still disambiguate duplicated names.
  return exit.id ? `id:${encodeURIComponent(exit.id)}` : `point:${encodeURIComponent(JSON.stringify([exit.name, exit.faction, exit.x, exit.z]))}`;
}

export function getPlanExit(store, mapKey) {
  if (mapKey !== plannedMapKey(store)) return null;
  const exits = store.data.extracts?.[mapKey] || [];
  const saved = store.raidPrep.selectedExtract;
  if (!saved) return null;
  const exact = exits.find((exit) => exitKey(exit) === saved);
  if (exact) return exact;
  // Read legacy saves that held the display name only; don't guess ambiguous exits.
  const legacy = exits.filter((exit) => exit.name === saved);
  return legacy.length === 1 ? legacy[0] : null;
}

const scopedQuest = (mapKey, id) => `${mapKey}/${id}`;

export function setPlanQuest(store, ids, enabled, mapKey = plannedMapKey(store)) {
  const prep = store.raidPrep;
  const selected = new Set(prep.selectedQuests || []);
  const excluded = new Set(prep.excludedQuests || []);
  for (const id of ids) {
    const key = scopedQuest(mapKey, id);
    if (enabled) { selected.add(key); excluded.delete(key); }
    else { selected.delete(key); excluded.add(key); }
  }
  prep.selectedQuests = [...selected];
  prep.excludedQuests = [...excluded];
}

export function getRaidPlan(store, mapKey = plannedMapKey(store), { excluded = new Set() } = {}) {
  const { data, state, raidPrep, config } = store;
  const candidates = raidPlanQuests(store, mapKey);
  const added = new Set(raidPrep.selectedQuests || []);
  const removed = new Set(raidPrep.excludedQuests || []);
  const quests = candidates.filter((q) => {
    const key = scopedQuest(mapKey, q.id);
    // Scoped choices override older saves that applied a quest to every map.
    if (removed.has(key)) return false;
    if (added.has(key)) return true;
    return !removed.has(q.id) && (added.has(q.id) || raidPrep.autoIncludeActiveQuests && state.questState?.[q.id] === 1);
  });
  const selectedIds = quests.map((q) => q.id);
  const excludedKeys = new Set(raidPrep.excludedObjectives || []);
  const omit = new Set(excluded);
  for (const q of quests) {
    for (const obj of q.objectives || []) {
      if (excludedKeys.has(`${q.id}.${obj.id}`)) omit.add(JSON.stringify([q.id, obj.id]));
    }
  }
  const exit = getPlanExit(store, mapKey);
  const mode = config.activeProfile || raidPrep.mode || 'pvp';
  const checklist = getMapRaidChecklist(data, state, mapKey, { questIds: selectedIds, excluded: omit, exit, profile: mode });
  const inventory = raidPrep.inventoryByMode?.[mode] || {};
  const knowsInventory = Boolean(raidPrep.inventorySourceByMode?.[mode]);
  const prepared = new Set(raidPrep.preparedKeys || []);
  const items = checklist.items.map((row) => {
    const storageKey = `map:${mapKey}:${row.key}`;
    const owned = Object.hasOwn(inventory, row.itemId) ? Math.max(0, inventory[row.itemId] || 0) : knowsInventory ? 0 : null;
    return {
      ...row, storageKey, owned,
      missing: owned === null ? null : Math.max(0, row.count - owned),
      prepared: prepared.has(storageKey) || prepared.has(legacyPreparedKey(storageKey)),
    };
  });
  return { mapKey, candidates, quests, selectedIds, exit, exitCondition: checklist.exitCondition, lootStages: checklist.lootStages, items, knowsInventory };
}

function legacyPreparedKey(storageKey) {
  return storageKey.replace(/^map:[^:]*:/, '').replace(/^Для установки:/, 'Квестовые предметы:');
}

export function setPlanPrepared(store, storageKeys, checked) {
  const prepared = new Set(store.raidPrep.preparedKeys || []);
  for (const key of storageKeys) {
    if (checked) prepared.add(key);
    else {
      prepared.delete(key);
      prepared.delete(legacyPreparedKey(key));
    }
  }
  store.raidPrep.preparedKeys = [...prepared];
}
