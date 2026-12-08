// Отображение имён карт для OpenRaid: приоритет — данные бэкенда (data.mapNames),
// нормализованные через normalizeMapKey; фолбэк — каталог MAP_NAMES_RU; иначе ключ.
import { MAP_NAMES_RU, normalizeMapKey } from './mapids.js';

/**
 * Отображаемое имя карты: data.mapNames (по исходному и нормализованному ключу),
 * затем MAP_NAMES_RU, затем сам ключ.
 */
export function mapDisplayName(data, key) {
  const normalized = normalizeMapKey(key);
  const names = data?.mapNames;
  if (names) {
    const direct = names[key];
    if (direct) return direct;
    const viaNormalized = names[normalized];
    if (viaNormalized) return viaNormalized;
  }
  return MAP_NAMES_RU[normalized] ?? MAP_NAMES_RU[key] ?? key;
}
