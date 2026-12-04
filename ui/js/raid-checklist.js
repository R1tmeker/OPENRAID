// Only items used inside the raid belong here; hand-in and collection items do not.
export function getMapRaidChecklist(data, state, mapKey) {
  const found = new Map();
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
    if ((state.questState?.[q.id] || 0) !== 1) continue;
    if (q.mapKey !== mapKey && !(q.objectives || []).some((o) => (o.mapKeys || []).includes(mapKey))) continue;
    questCount++;
    for (const obj of q.objectives || []) {
      if (obj.mapKeys?.length && !obj.mapKeys.includes(mapKey)) continue;
      const required = Math.max(1, obj.count || 1);
      const progress = Math.max(0, state.objectiveState?.[`${q.id}.${obj.id}`] || 0);
      if (progress >= required) continue;
      for (const id of obj.requiredKeyIds || []) add('Ключи', id, q, obj.text);
      if (obj.kind === 'mark' || obj.kind === 'plant') {
        const ids = [...new Set(obj.actionItemIds || [])];
        for (const id of ids) add('Для установки', id, q, obj.text, required - progress, ids.length > 1 || obj.kind === 'plant' || (!obj.mapKeys?.length && q.mapKey !== mapKey));
      }
    }
  }
  return { questCount, items: [...found.values()] };
}
