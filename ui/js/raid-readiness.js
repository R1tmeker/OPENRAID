import { includesQuestMode } from './raid-checklist.js';

const supportedModes = new Set(['pvp', 'pve', 'spt']);
const nonRaidKinds = new Set(['handover', 'weapon']);
const raidKinds = new Set(['collect', 'eliminate', 'extract', 'locate', 'mark', 'plant']);

export function readinessMode(store) {
  const profile = String(store.config?.activeProfile || store.raidPrep?.mode || 'pvp').toLowerCase();
  return supportedModes.has(profile) ? profile : 'pvp';
}

function tally(q, obj, progress, mode, mapKey) {
  if (!obj.id || obj.optional || nonRaidKinds.has(obj.kind) || !includesQuestMode(obj.modes, mode)) return null;
  const maps = (obj.mapKeys || []).filter(Boolean);
  if (maps.length ? !maps.includes(mapKey) : q.mapKey !== mapKey) return null;
  const required = Math.max(1, obj.count || 1);
  const remaining = required - Math.max(0, progress?.[`${q.id}.${obj.id}`] || 0);
  if (remaining <= 0) return null;
  const gear = new Map((obj.requiredKeyIds || []).filter(Boolean).map((id) => [id, { amount: 1, use: 0 }]));
  const actionIds = [...new Set((obj.actionItemIds || []).filter(Boolean))];
  const usesCargo = obj.kind === 'mark' || obj.kind === 'plant';
  if (usesCargo && actionIds.length === 1) {
    const id = actionIds[0];
    const previous = gear.get(id);
    gear.set(id, { amount: Math.max(remaining, previous?.amount || 0), use: remaining });
  }
  return {
    key: JSON.stringify([q.id, obj.id]),
    questId: q.id,
    questName: q.name,
    text: obj.text,
    remaining,
    gear,
    checkConditions: !raidKinds.has(obj.kind) || usesCargo && actionIds.length !== 1,
  };
}

function check(row, inventory, knowsInventory, reserved) {
  const needed = [];
  let short = false;
  for (const [id, { amount }] of row.gear) {
    const recorded = Object.hasOwn(inventory, id) && Number.isFinite(inventory[id]);
    const owned = recorded ? inventory[id] : knowsInventory ? 0 : null;
    const available = owned === null ? null : Math.max(0, owned - (reserved.get(id) || 0));
    if (available === null || available < amount) {
      needed.push({ id, amount, available });
      short ||= available !== null;
    }
  }
  if (!short && !needed.length && !row.checkConditions) {
    for (const [id, { use }] of row.gear) if (use) reserved.set(id, (reserved.get(id) || 0) + use);
  }
  return { ...row, needed, status: short ? 'missing' : needed.length || row.checkConditions ? 'check' : 'ready' };
}

export function rankRaidMaps(store) {
  const { data, state, raidPrep } = store;
  const mode = readinessMode(store);
  const inventory = raidPrep?.inventoryByMode?.[mode] || {};
  const knowsInventory = Boolean(raidPrep?.inventorySourceByMode?.[mode]);
  const active = (data.quests || []).filter((q) => state.questState?.[q.id] === 1 && includesQuestMode(q.requirements?.modes, mode));
  const result = [];
  for (const [index, mapKey] of (data.mapOrder || []).entries()) {
    const reserved = new Map();
    const seen = new Set();
    const objectives = [];
    const counts = { ready: 0, missing: 0, check: 0 };
    for (const q of active) {
      for (const obj of q.objectives || []) {
        const row = tally(q, obj, state.objectiveState, mode, mapKey);
        if (!row || seen.has(row.key)) continue;
        seen.add(row.key);
        const checked = check(row, inventory, knowsInventory, reserved);
        objectives.push(checked);
        counts[checked.status]++;
      }
    }
    if (!objectives.length) continue;
    result.push({ mapKey, index, objectives, counts });
  }
  return result.sort((a, b) => b.counts.ready - a.counts.ready || b.objectives.length - a.objectives.length || a.counts.missing - b.counts.missing || a.index - b.index);
}

// An editor entry point for the active map, independent of the selected plan.
export function readinessInventoryRows(store, mapKey) {
  const matching = rankRaidMaps(store).find((row) => row.mapKey === mapKey);
  const summed = new Map();
  for (const goal of matching?.objectives || []) {
    for (const [id, { amount, use }] of goal.gear) {
      const row = summed.get(id) || { itemId: id, carry: 0, reusable: 0 };
      row.carry += use;
      row.reusable = Math.max(row.reusable, use ? 0 : amount);
      summed.set(id, row);
    }
  }
  const mode = readinessMode(store);
  const inventory = store.raidPrep.inventoryByMode?.[mode] || {};
  const knowsInventory = Boolean(store.raidPrep.inventorySourceByMode?.[mode]);
  return [...summed.values()].map(({ itemId, carry, reusable }) => {
    const count = Math.max(carry, reusable);
    const owned = Object.hasOwn(inventory, itemId) ? inventory[itemId] : knowsInventory ? 0 : null;
    return { itemId, count, owned, missing: owned === null ? null : Math.max(0, count - owned) };
  });
}
