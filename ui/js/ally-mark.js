export const ALLY_MARK_TTL = 5 * 60 * 1000;
export const LIVE_MARK_TTL = 90 * 1000;
const clockTolerance = 20 * 1000;
const modeNames = new Set(['pvp', 'pve', 'spt']);
const id = /^[a-z0-9][a-z0-9_-]{0,47}$/;
const prefix = 'OR-POS1';
export const ALLY_MARK_KEY = 'openraid.ally-mark.v1.';

export function allyMarkKey(profile, mapKey) {
  return ALLY_MARK_KEY + profile + '.' + mapKey;
}

function check(mark, now) {
  if (!mark || !modeNames.has(mark.profile) || !id.test(mark.mapKey) || (mark.floor && !id.test(mark.floor)) ||
      ![mark.x, mark.z].every((n) => Number.isFinite(n) && Math.abs(n) <= 30000) ||
      !Number.isSafeInteger(mark.at)) throw new Error('Некорректный код позиции.');
  if (mark.at > now + clockTolerance) throw new Error('Метка из будущего. Проверьте часы на обоих устройствах.');
  if (now - mark.at >= ALLY_MARK_TTL) throw new Error('Метка устарела. Попросите друга прислать новую.');
  return mark;
}

export function encodeAllyMark(mark, now = Date.now()) {
  check(mark, now);
  return [prefix, mark.profile, mark.mapKey, mark.floor || '', mark.x.toFixed(2), mark.z.toFixed(2), mark.at].join(':');
}

export function decodeAllyMark(code, { profile, mapKey }, now = Date.now()) {
  if (typeof code !== 'string' || code.length > 200) throw new Error('Некорректный код позиции.');
  const fields = code.trim().split(':');
  if (fields.length !== 7 || fields[0] !== prefix || !fields.slice(4, 6).every((s) => /^-?\d{1,5}\.\d{2}$/.test(s)) ||
      !/^\d{13}$/.test(fields[6])) throw new Error('Некорректный код позиции.');
  const [, mode, map, floor, x, z, time] = fields;
  const mark = check({ profile: mode, mapKey: map, floor, x: Number(x), z: Number(z), at: Number(time) }, now);
  if (mode !== profile) throw new Error('Код для другого игрового режима.');
  if (map !== mapKey) throw new Error('Код для другой карты. Откройте локацию друга.');
  return mark;
}

export function activeAllyMark(raw, context, now = Date.now()) {
  try {
    const payload = JSON.parse(raw);
    if (!payload || !['code', 'manual', 'room'].includes(payload.source)) return null;
    const mark = decodeAllyMark(payload.code, context, now);
    const ttl = payload.source === 'room' ? LIVE_MARK_TTL : ALLY_MARK_TTL;
    return now - mark.at < ttl ? { ...mark, source: payload.source, ttl } : null;
  } catch {
    return null;
  }
}
