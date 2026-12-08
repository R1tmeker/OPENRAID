import { allyMarkKey, encodeAllyMark, LIVE_MARK_TTL } from './ally-mark.js';

const period = 1600;
const roomID = /^[a-f0-9]{64}$/;
let current = null;
let generation = 0;
let joining = null;
const randomHex = (count) => Array.from(globalThis.crypto.getRandomValues(new Uint8Array(count)), (b) => b.toString(16).padStart(2, '0')).join('');

export function relayEndpoint(input) {
  const url = new URL(input.trim());
  const local = ['127.0.0.1', 'localhost', '[::1]'].includes(url.hostname);
  if (!(url.protocol === 'https:' || local && url.protocol === 'http:') || url.username || url.password || url.search) {
    throw new Error('Для комнаты нужен адрес HTTPS (HTTP допустим только на localhost).');
  }
  url.hash = '';
  url.pathname = url.pathname.replace(/\/$/, '');
  return url.href.replace(/\/$/, '');
}

export function inviteLink(endpoint, id) {
  if (!roomID.test(id)) throw new Error('Некорректный ключ комнаты.');
  return relayEndpoint(endpoint) + '#or-room=' + id;
}

export function parsePositionInvite(invite) {
  if (typeof invite !== 'string' || invite.length > 300) throw new Error('Некорректное приглашение.');
  const url = new URL(invite.trim());
  const id = url.hash.match(/^#or-room=([a-f0-9]{64})$/)?.[1];
  if (!id) throw new Error('В ссылке нет ключа комнаты.');
  return { endpoint: relayEndpoint(url.href), id };
}

function signal() { window.dispatchEvent(new Event('openraid-live-state')); }
export function liveStatus() {
  if (!current) return null;
  const { endpoint, id, connected, peerConnected, error, profile, mapKey } = current;
  return { invite: inviteLink(endpoint, id), connected, peerConnected, error, profile, mapKey };
}

function changeAllyCache(room, position) {
  try {
    const key = allyMarkKey(room.profile, room.mapKey);
    const previous = localStorage.getItem(key);
    if (!position || !Number.isFinite(position.age) || position.age < 0 || position.age >= LIVE_MARK_TTL) {
      if (previous && JSON.parse(previous)?.source === 'room') {
        localStorage.removeItem(key);
        window.dispatchEvent(new Event('openraid-ally-mark'));
      }
      return;
    }
    const last = previous && JSON.parse(previous);
    // Keep a local timestamp for this same report on successive polls.
    const at = Date.now() - Math.floor(position.age);
    const lastFields = last?.source === 'room' && typeof last.code === 'string' ? last.code.split(':') : [];
    if (Number(lastFields[4]) === position.x && Number(lastFields[5]) === position.z && lastFields[3] === position.floor &&
        Math.abs(Number(lastFields[6]) - at) < 250) return;
    const code = encodeAllyMark({ profile: room.profile, mapKey: room.mapKey, x: position.x, z: position.z, floor: position.floor, at });
    localStorage.setItem(key, JSON.stringify({ code, source: 'room' }));
    window.dispatchEvent(new Event('openraid-ally-mark'));
  } catch { /* Invalid remote values must not break drawing or mutate the marker. */ }
}

const hints = {
  origin: 'Сервер не разрешает этому приложению подключаться.',
  context: 'Друг открыл другую локацию или игровой режим.',
  full: 'В комнате уже двое.',
  expired: 'Комната истекла или была перезапущена.',
  rate: 'Слишком много запросов. Пробуем снова.',
  limit: 'Сервер комнат переполнен.',
};
async function request(room, op, position) {
  const response = await fetch(room.endpoint + '/v1/position', {
    method: 'POST',
    headers: { Authorization: 'Bearer ' + room.id, 'Content-Type': 'application/json' },
    body: JSON.stringify({ member: room.member, op, position, profile: room.profile, mapKey: room.mapKey }),
    cache: 'no-store', credentials: 'omit', redirect: 'error', referrerPolicy: 'no-referrer',
    signal: AbortSignal.timeout(6000),
  });
  const result = await response.json();
  if (!response.ok) {
    const error = new Error(hints[result.error] || 'Сервер отклонил запрос.');
    error.code = result.error;
    throw error;
  }
  return result;
}

function apply(room, result) {
  if (current !== room) return;
  room.connected = true;
  room.peerConnected = Boolean(result.peerConnected);
  room.error = '';
  changeAllyCache(room, result.position);
  signal();
}

function schedule(room) {
  clearTimeout(room.timer);
  if (current === room) room.timer = setTimeout(() => { void tick(room); }, period);
}

async function tick(room) {
  if (current !== room || room.inFlight) return;
  room.inFlight = true;
  const mark = room.pending;
  room.pending = null;
  try {
    if (!room.connected) apply(room, await request(room, 'join'));
    if (current !== room) return;
    apply(room, await request(room, mark ? 'position' : 'poll', mark || undefined));
  } catch (error) {
    if (current !== room) return;
    room.connected = false;
    room.peerConnected = false;
    room.error = error.code ? error.message : 'Нет связи с сервером.';
    // Do not resend a stale position after a network interruption.
    signal();
  } finally {
    room.inFlight = false;
    schedule(room);
  }
}

export function leavePositionRoom() {
  generation++;
  joining = null;
  const room = current;
  current = null;
  if (!room) return;
  clearTimeout(room.timer);
  changeAllyCache(room, null);
  signal();
  void request(room, 'leave').catch(() => {});
}

export async function connectPositionRoom({ endpoint, invite, profile, mapKey }) {
  const options = invite ? parsePositionInvite(invite) : { endpoint: relayEndpoint(endpoint), id: randomHex(32) };
  leavePositionRoom();
  const attempt = generation;
  const room = { ...options, profile, mapKey, member: randomHex(16), connected: false, peerConnected: false };
  joining = room;
  let result;
  try { result = await request(room, 'join'); }
  catch (error) {
    if (joining === room) joining = null;
    throw error.code ? error : new Error('Не удалось подключиться. Проверьте адрес и HTTPS сервера.');
  }
  if (attempt !== generation) {
    void request(room, 'leave').catch(() => {});
    return null;
  }
  joining = null;
  current = room;
  apply(room, result);
  schedule(room);
  return liveStatus();
}

export function validateLiveContext(context) {
  const active = current || joining;
  if (active && (active.profile !== context.profile || active.mapKey !== context.mapKey)) leavePositionRoom();
}

export function publishLivePosition(context, { x, z, floor = '' }) {
  const room = current;
  if (!room || !room.connected || room.profile !== context.profile || room.mapKey !== context.mapKey ||
      ![x, z].every((v) => Number.isFinite(v) && Math.abs(v) <= 30_000)) return false;
  room.pending = { x: Number(x.toFixed(2)), z: Number(z.toFixed(2)), floor };
  clearTimeout(room.timer);
  void tick(room);
  return true;
}
