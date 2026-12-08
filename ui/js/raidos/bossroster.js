// Ростер боссов Raid OS (из чанка bossRoster-C3tiQd14.js), чистый ES-модуль.
// Данные точные: имена ru/en, алиасы, режимы, боссы-по-картам, Scourge-гейт.

/** Имена боссов (ключ → {ru, en}). */
export const BOSS_NAMES = {
  reshala: { ru: 'Решала', en: 'Reshala' },
  partisan: { ru: 'Партизан', en: 'Partisan' },
  'goon-1': { ru: 'Бёрдай', en: 'Birdeye' },
  'goon-2': { ru: 'Рыцарь', en: 'Knight' },
  'goon-3': { ru: 'Биг Пайп', en: 'Big Pipe' },
  shturman: { ru: 'Штурман', en: 'Shturman' },
  sanitar: { ru: 'Санитар', en: 'Sanitar' },
  killa: { ru: 'Килла', en: 'Killa' },
  tagilla: { ru: 'Тагилла', en: 'Tagilla' },
  'tagilla-2': { ru: 'Тень Тагиллы', en: 'Shadow of Tagilla' },
  'killa-knight': { ru: 'Килла', en: 'Killa' },
  wadge: { ru: 'Wadge', en: 'Wadge' },
  glukhar: { ru: 'Глухарь', en: 'Glukhar' },
  raiders: { ru: 'Рейдеры', en: 'Raiders' },
  'killa-vengeful': { ru: 'Мстительный Килла', en: 'Vengeful Killa' },
  zryachiy: { ru: 'Зрячий', en: 'Zryachiy' },
  'cultist-priest': { ru: 'Жрец', en: 'Cultist Priest' },
  rogue: { ru: 'Отступники', en: 'Rogues' },
  kaban: { ru: 'Кабан', en: 'Kaban' },
  kollontay: { ru: 'Колонтай', en: 'Kollontay' },
  'black-division': { ru: 'Black Division', en: 'Black Division' },
  military: { ru: 'Военные', en: 'Military' },
  ruaf: { ru: 'ВС РФ', en: 'RUAF' },
  scourge: { ru: 'Scourge', en: 'Scourge' },
  'tagilla-knight': { ru: 'Тагилла', en: 'Tagilla' },
  'tagilla-2-knight': { ru: 'Тень Тагиллы', en: 'Shadow of Tagilla' },
  'reshala-knight': { ru: 'Решала', en: 'Reshala' },
  'sanitar-knight': { ru: 'Санитар', en: 'Sanitar' },
  'dark-knight': { ru: 'Рыцарь', en: 'Knight' },
  'zryachiy-archer': { ru: 'Зрячий', en: 'Zryachiy' },
  'goon-bow': { ru: 'Кочевник (лучник)', en: 'Goon (archer)' },
  'goon-axe': { ru: 'Кочевник (топор)', en: 'Goon (axe)' },
  'black-division-old': { ru: 'Black Division', en: 'Black Division' },
  'ancient-soldier': { ru: 'Военный', en: 'Soldier' },
};

/** Алиасы боссов: ключ → канонический ключ. */
export const BOSS_ALIASES = {
  ruaf: 'military',
  'killa-vengeful': 'killa',
};

/** Группы боссов: goons = три гуна. */
export const GOON_GROUP = {
  goons: ['goon-1', 'goon-2', 'goon-3'],
};

/** Режимы боссов. */
export const BOSS_MODES = ['pvp', 'pve', 'seasonal'];

/** Боссы на каждой карте (из чанка f). Элементы: строка-ключ или {key, modes[, until]}. */
export const BOSSES_PER_MAP = {
  customs: ['reshala', 'goons', 'partisan', 'cultist-priest'],
  woods: ['shturman', 'goons', 'partisan', 'cultist-priest'],
  shoreline: ['sanitar', 'goons', 'partisan', 'cultist-priest', { key: 'black-division', modes: ['seasonal'] }],
  interchange: ['killa', 'tagilla'],
  factory: ['tagilla', 'cultist-priest'],
  reserve: ['glukhar', 'raiders'],
  lighthouse: ['zryachiy', 'rogue', 'goons', 'partisan'],
  'streets-of-tarkov': ['kaban', 'kollontay', { key: 'black-division', modes: ['seasonal'] }],
  'ground-zero': ['cultist-priest', { key: 'black-division', modes: ['seasonal'] }],
  icebreaker: ['wadge', 'black-division', 'goons', 'rogue'],
  'the-lab': [
    { key: 'scourge', modes: ['pvp', 'pve', 'seasonal'], until: Date.UTC(2026, 9, 26, 7, 0, 0) },
    'raiders',
    { key: 'black-division', modes: ['seasonal'] },
  ],
  'the-labyrinth': ['tagilla-2', 'killa-vengeful'],
  terminal: ['reshala', 'sanitar', 'killa', 'glukhar', 'tagilla', 'black-division', 'ruaf'],
};

/** Карты ростера (порядок BOSSES_PER_MAP). */
export const BOSS_MAP_KEYS = Object.keys(BOSSES_PER_MAP);

/** Канонический список ключей боссов. */
export const BOSS_KEYS = [
  'reshala', 'shturman', 'sanitar', 'killa', 'tagilla', 'glukhar', 'zryachiy',
  'kaban', 'kollontay', 'partisan', 'goons', 'cultist-priest', 'rogue',
  'raiders', 'black-division', 'wadge', 'tagilla-2', 'killa-vengeful',
  'scourge', 'military', 'ruaf',
];

// Scourge-событие.
export const SCOURGE_EVENT_OPEN_AT = Date.UTC(2026, 9, 26, 7, 0, 0);
export const SCOURGE_VIDEO_URL = 'https://raidos.app/media/scourge-invasion.mp4';
export const SCOURGE_EVENT_NAME = 'scourge';
export const SCOURGE_EVENT_ID = 'raidos-scourge-event-v1';
export const SCOURGE_EVENT_OPEN_SIGNAL = 'raidos:scourge-event-open';

/** Гейт Scourge-события: открыто, пока now < SCOURGE_EVENT_OPEN_AT. */
export function isScourgeOpen(now = Date.now()) {
  return now < SCOURGE_EVENT_OPEN_AT;
}

/**
 * Нормализация записи босса: строка → {key, modes:[...BOSS_MODES]};
 * объект → копия с modes-массивом.
 */
export function normalizeBossEntry(entry) {
  return typeof entry === 'string'
    ? { key: entry, modes: [...BOSS_MODES] }
    : { ...entry, modes: [...entry.modes] };
}

/** Имя босса по ключу; `goons` — спецкейс, иначе BOSS_NAMES[key] или fallback. */
export function resolveBossName(key) {
  return key === 'goons'
    ? { ru: 'Кочевники', en: 'The Goons' }
    : BOSS_NAMES[key] ?? { ru: key, en: key };
}

/** Боссы карты с учётом произвольных override-данных (как v из чанка). */
export function getBossesPerMap(mapKey, overrides) {
  return overrides?.[mapKey] ?? BOSSES_PER_MAP[mapKey] ?? [];
}

/**
 * Валидация overrides-объекта боссов (как y из чанка): для каждой карты из
 * BOSSES_PER_MAP фильтрует записи с известным ключом (BOSS_KEYS) и допустимыми
 * режимами; дубликаты ключей отбрасываются. Возвращает объект или null.
 */
export function validateBossOverrides(overrides) {
  if (!overrides || typeof overrides !== 'object' || Array.isArray(overrides)) return null;
  const knownKeys = new Set(BOSS_KEYS);
  const result = {};
  for (const [mapKey, entries] of Object.entries(overrides)) {
    if (!(mapKey in BOSSES_PER_MAP) || !Array.isArray(entries)) continue;
    const seen = new Set();
    const accepted = [];
    for (const entry of entries.slice(0, BOSS_KEYS.length)) {
      if (!entry || typeof entry !== 'object') continue;
      const { key, modes, until } = entry;
      if (typeof key !== 'string' || !knownKeys.has(key) || seen.has(key)) continue;
      const allowed = Array.isArray(modes) ? BOSS_MODES.filter((mode) => modes.includes(mode)) : [];
      if (!allowed.length) continue;
      seen.add(key);
      accepted.push(
        typeof until === 'number' && Number.isFinite(until)
          ? { key, modes: allowed, until }
          : { key, modes: allowed },
      );
    }
    result[mapKey] = accepted;
  }
  return result;
}
