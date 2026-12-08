export function includesQuestMode(modes, profile) {
  if (!profile || !modes) return true;
  const tokens = String(modes).toLowerCase().split(/[^a-z]+/).filter(Boolean);
  return !tokens.length || tokens.includes('all') || tokens.includes(profile === 'spt' ? 'pve' : profile);
}

// Carry stays separate from finding and handing in: a quest can ask for the
// very same object in both stages, and those requirements must not be summed.
export function getMapRaidChecklist(data, state, mapKey, {
  selected = false, questIds = null, excluded = new Set(), exit = null, profile = '',
} = {}) {
  const planned = new Set(questIds ?? state.selectedRouteQuests ?? []);
  const found = new Map();
  const lootStages = { find: [], handover: [] };
  let questCount = 0;
  const add = (category, id, quest, objective, amount = 1, estimated = false) => {
    if (!id) return;
    const key = `${category}:${id}`;
    if (!found.has(key)) found.set(key, { key, category, itemId: id, quests: [], objectives: [], count: 0, estimated: false });
    const item = found.get(key);
    item.count = category === 'Ключи' ? 1 : item.count + amount;
    item.estimated ||= estimated;
    if (!item.quests.includes(quest.name)) item.quests.push(quest.name);
    if (objective && !item.objectives.includes(objective)) item.objectives.push(objective);
  };
  for (const q of data.quests || []) {
    const status = state.questState?.[q.id] || 0;
    if (selected || questIds !== null ? !planned.has(q.id) || status >= 2 : status !== 1) continue;
    if (!includesQuestMode(q.requirements?.modes, profile)) continue;
    if (q.mapKey !== mapKey && !(q.objectives || []).some((o) => o.mapKeys?.includes(mapKey))) continue;
    questCount++;
    for (const obj of q.objectives || []) {
      if (obj.optional || excluded.has(JSON.stringify([q.id, obj.id])) ||
          (obj.mapKeys?.length && !obj.mapKeys.includes(mapKey)) || !includesQuestMode(obj.modes, profile)) continue;
      const required = Math.max(1, obj.count || 1);
      const progress = Math.max(0, state.objectiveState?.[`${q.id}.${obj.id}`] || 0);
      if (progress >= required) continue;
      const ids = [...new Set((obj.actionItemIds || []).filter(Boolean))];
      const remaining = required - progress;
      for (const id of obj.requiredKeyIds || []) add('Ключи', id, q, obj.text);
      if (obj.kind === 'mark' || obj.kind === 'plant') {
        for (const id of ids) add('Для установки', id, q, obj.text, remaining, ids.length > 1 || obj.kind === 'plant' || (!obj.mapKeys?.length && q.mapKey !== mapKey));
      } else if (obj.kind === 'collect' || obj.kind === 'handover') {
        const stage = obj.kind === 'collect' ? 'find' : 'handover';
        lootStages[stage].push({
          questId: q.id, questName: q.name, objectiveId: obj.id, text: obj.text,
          itemIds: ids, remaining, foundInRaid: Boolean(obj.foundInRaid),
        });
      }
    }
  }
  const exitCondition = exit?.requirement?.trim() ? { name: exit.name, text: exit.requirement.trim() } : null;
  return { questCount, items: [...found.values()], lootStages, exitCondition };
}
