// Каталог карт Raid OS (из чанка mapIds-3nOCmcPP.js), чистый ES-модуль.
// Данные точные: русские названия карт, variant→base нормализация, замена терминов.

/** Русские названия карт (ключ → имя). */
export const MAP_NAMES_RU = {
  customs: 'Таможня',
  factory: 'Завод',
  woods: 'Лес',
  shoreline: 'Берег',
  interchange: 'Развязка',
  reserve: 'Резерв',
  lighthouse: 'Маяк',
  'streets-of-tarkov': 'Улицы Таркова',
  'the-lab': 'Лаборатория',
  'the-labyrinth': 'Лабиринт',
  'ground-zero': 'Эпицентр',
  terminal: 'Терминал',
  icebreaker: 'Ледокол',
};

/** Варианты карт → базовый ключ карты. */
export const MAP_VARIANTS = {
  'night-factory': 'factory',
  'infected-factory': 'factory',
  factory4_infected: 'factory',
  'factory-night': 'factory',
  factory4: 'factory',
  factory4_day: 'factory',
  factory4_night: 'factory',
  bigmap: 'customs',
  rezervbase: 'reserve',
  rezerv: 'reserve',
  laboratory: 'the-lab',
  labs: 'the-lab',
  'the-lab-dark': 'the-lab',
  'laboratory-dark': 'the-lab',
  'infected-lab': 'the-lab',
  laboratory_infected: 'the-lab',
  labyrinth: 'the-labyrinth',
  tarkovstreets: 'streets-of-tarkov',
  streets: 'streets-of-tarkov',
  'ground-zero-21': 'ground-zero',
  'ground-zero-tutorial': 'ground-zero',
  sandbox: 'ground-zero',
  sandbox_high: 'ground-zero',
};

/**
 * Нормализация ключа карты: trim + lowerCase; пустой ключ → '';
 * ключи, начинающиеся с `ground-zero`, сводятся к `ground-zero`;
 * варианты раскрываются через MAP_VARIANTS.
 */
export function normalizeMapKey(key) {
  const normalized = String(key ?? '').trim().toLowerCase();
  if (!normalized) return '';
  if (normalized.startsWith('ground-zero')) return 'ground-zero';
  return MAP_VARIANTS[normalized] ?? normalized;
}

/**
 * Resolve map name: сначала поиск в переданном списке карт ({id, name}),
 * затем каталог MAP_NAMES_RU по нормализованному ключу, по исходному ключу,
 * иначе — сам ключ.
 */
export function resolveMapName(key, mapNames = []) {
  const normalized = normalizeMapKey(key);
  const found = mapNames.find((map) => map.id === normalized);
  return found?.name ?? MAP_NAMES_RU[normalized] ?? MAP_NAMES_RU[key] ?? key;
}

/** Замена терминов Raid OS в тексте: PMC→ЧВК, SCAVS/SCAV→Диких, Scav(s)→Диких, Transit(s)→Переход, Co-op→Совместный. */
export function replaceTerms(text) {
  return String(text ?? '')
    .replace(/\bPMC\b/gi, 'ЧВК')
    .replace(/\bSCAVS?\b/gi, 'Диких')
    .replace(/\bScavs?\b/g, 'Диких')
    .replace(/\bTransit(s)?\b/gi, 'Переход')
    .replace(/\bCo-?op\b/gi, 'Совместный');
}
