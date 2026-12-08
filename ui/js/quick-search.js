import { mapDisplayName } from './raidos/display.js';

const normalize = (value) => String(value ?? '').toLocaleLowerCase('ru').replaceAll('ё', 'е').trim();
const searchScore = (needle, title, secondary = '') => {
  const name = normalize(title), extras = normalize(secondary);
  if (!needle) return 1;
  if (name === needle || extras === needle) return 100;
  if (name.startsWith(needle)) return 85;
  if (extras.startsWith(needle)) return 75;
  if (name.includes(needle)) return 65;
  if (extras.includes(needle)) return 50;
  if (needle.split(/\s+/).every((part) => name.includes(part) || extras.includes(part))) return 30;
  return 0;
};

export function rankQuickSearch(data, state, query, { itemsOnly = false } = {}) {
  const needle = normalize(query);
  if (itemsOnly && !needle) return [];
  const matches = [];
  const insert = (kind, id, title, sub, score) => {
    if (score > 0) matches.push({ kind, id, title, sub, score });
  };
  if (!itemsOnly) {
    for (const id of data.mapOrder || []) {
      const title = mapDisplayName(data, id);
      insert('map', id, title, 'Открыть тактическую карту', searchScore(needle, title, id));
    }
    for (const q of data.quests || []) {
      if (!needle && state?.questState?.[q.id] !== 1) continue;
      const sub = [q.trader, q.mapName].filter(Boolean).join(' · ');
      insert('quest', q.id, q.name, sub, searchScore(needle, q.name, sub));
    }
  }
  if (needle) {
    for (const item of Object.values(data.items || {})) {
      insert('item', item.id, item.name, item.shortName, searchScore(needle, item.name, item.shortName));
    }
  }
  return matches.sort((a, b) => b.score - a.score || a.title.localeCompare(b.title, 'ru')).slice(0, 24);
}
