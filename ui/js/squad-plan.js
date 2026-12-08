import { includesQuestMode } from './raid-checklist.js';

const MODES = new Set(['pvp', 'pve', 'spt']);
const PREFIX = 'OR1.';
const ID = /^[A-Za-z0-9_.:-]{1,128}$/;
const validId = (id) => typeof id === 'string' && ID.test(id);
const LIMIT = 130_000;
const QUEST_LIMIT = 1024;
const GOAL_LIMIT = 4096;

export function squadMode(store) {
  const mode = (store.config?.activeProfile || store.raidPrep?.mode || 'pvp').toLowerCase();
  return MODES.has(mode) ? mode : 'pvp';
}

export function makeSquadSnapshot(store) {
  const mode = squadMode(store);
  const quests = [];
  for (const q of store.data.quests || []) {
    if (!validId(q.id) || store.state.questState?.[q.id] !== 1 || !includesQuestMode(q.requirements?.modes, mode)) continue;
    const pending = new Set();
    for (const o of q.objectives || []) {
      const current = store.state.objectiveState?.[`${q.id}.${o.id}`] || 0;
      if (isRaidGoal(o, mode) && current < Math.max(1, o.count || 1)) pending.add(o.id);
    }
    quests.push([q.id, [...pending]]);
  }
  return { mode, quests };
}

function isRaidGoal(o, mode) {
  // Trader hand-ins do not happen on the selected raid map.
  return validId(o.id) && !o.optional && o.kind !== 'handover' && includesQuestMode(o.modes, mode);
}

function checkSnapshot(wire) {
  if (!Array.isArray(wire) || wire.length !== 2 || !MODES.has(wire[0]) ||
      !Array.isArray(wire[1]) || wire[1].length > QUEST_LIMIT) {
    throw new Error('В коде не найден совместимый план отряда.');
  }
  const questIds = new Set();
  let total = 0;
  const quests = wire[1].map((row) => {
    if (!Array.isArray(row) || row.length !== 2 || !validId(row[0]) || questIds.has(row[0]) || !Array.isArray(row[1])) {
      throw new Error('В коде некорректный список квестов.');
    }
    questIds.add(row[0]);
    total += row[1].length;
    const goals = new Set();
    if (total > GOAL_LIMIT) throw new Error('В коде слишком много целей.');
    for (const id of row[1]) {
      if (!validId(id) || goals.has(id)) throw new Error('В коде некорректные или повторяющиеся цели.');
      goals.add(id);
    }
    return [row[0], [...goals]];
  });
  return { mode: wire[0], quests };
}

export function encodeSquadSnapshot(snapshot) {
  const wire = [snapshot.mode, snapshot.quests];
  checkSnapshot(wire);
  const token = PREFIX + btoa(JSON.stringify(wire)).replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');
  if (token.length > LIMIT) throw new Error('План слишком большой для передачи одним кодом.');
  return token;
}

export function decodeSquadSnapshot(input) {
  // No network access, wrapper URLs, names, arbitrary HTML, or importing state.
  if (typeof input !== 'string' || input.length > LIMIT + 24) throw new Error('Код слишком длинный.');
  const token = input.trim();
  if (!token.startsWith(PREFIX)) throw new Error('Нужен код OpenRaid, начинающийся с OR1.');
  const data = token.slice(PREFIX.length);
  if (!data || !/^[a-zA-Z0-9_-]+$/.test(data) || data.length > LIMIT - PREFIX.length) {
    throw new Error('Код повреждён. Попросите друга скопировать его целиком.');
  }
  let parsed;
  try { parsed = JSON.parse(atob(data.replace(/-/g, '+').replace(/_/g, '/'))); }
  catch { throw new Error('Код повреждён. Попросите друга скопировать его целиком.'); }
  return checkSnapshot(parsed);
}

export function compareSquadPlans(data, mine, friend = null) {
  if (friend && mine.mode !== friend.mode) throw new Error('Сравнивайте планы одного режима: PvP, PvE или SPT.');
  const order = data.mapOrder || [];
  const allowed = new Set(order);
  const quests = new Map((data.quests || []).map((q) => [q.id, q]));
  const rows = new Map(order.map((key) => [key, { key, shared: [], mine: [], friend: [], ownQuestIds: [] }]));
  const project = (snapshot) => {
    const byKey = new Map();
    const unmapped = new Set();
    let unknown = 0;
    for (const [qid, pending] of snapshot?.quests || []) {
      const q = quests.get(qid);
      if (!q || !includesQuestMode(q.requirements?.modes, mine.mode)) { unknown++; continue; }
      const catalog = new Map((q.objectives || []).map((o) => [o.id, o]));
      for (const oid of pending) {
        const o = catalog.get(oid);
        if (!o || !isRaidGoal(o, mine.mode)) { unknown++; continue; }
        // A quest's primary map does not prove that every objective happens there.
        const keys = o.mapKeys || [];
        const mapKeys = [...new Set(keys.filter((key) => allowed.has(key)))];
        const id = JSON.stringify([qid, oid]);
        if (!mapKeys.length) { unmapped.add(id); continue; }
        byKey.set(id, { id, qid, oid, questName: q.name || qid, text: o.text || oid, mapKeys });
      }
    }
    return { byKey, unmapped: unmapped.size, unknown };
  };

  const a = project(mine);
  const b = project(friend);
  for (const [id, goal] of a.byKey) for (const key of goal.mapKeys) {
    const row = rows.get(key);
    row[b.byKey.has(id) ? 'shared' : 'mine'].push(goal);
  }
  for (const [id, goal] of b.byKey) if (!a.byKey.has(id)) for (const key of goal.mapKeys) rows.get(key).friend.push(goal);
  const maps = [...rows.values()].map((row) => ({
    ...row, ownQuestIds: [...new Set([...row.shared, ...row.mine].map((goal) => goal.qid))],
    total: row.shared.length + row.mine.length + row.friend.length,
  })).filter((row) => row.total);
  maps.sort((first, second) =>
    second.shared.length - first.shared.length ||
    // Prefer a map that gives both players more to do over one-sided picks.
    Math.min(second.mine.length, second.friend.length) - Math.min(first.mine.length, first.friend.length) ||
    second.total - first.total);
  return { maps, unmapped: a.unmapped + b.unmapped, friendUnknown: b.unknown };
}
