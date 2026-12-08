import { createServer } from 'node:http';
import { pathToFileURL } from 'node:url';

const ROOM_LIMIT = 1024;
const ROOM_IDLE_MS = 30 * 60_000;
const ROOM_MAX_MS = 8 * 60 * 60_000;
const PEER_IDLE_MS = 30_000;
const MARK_MS = 90_000;
const MAX_BODY = 1024;
const key = /^[a-f0-9]{64}$/;
const memberID = /^[a-f0-9]{32}$/;
const place = /^[a-z0-9][a-z0-9_-]{0,47}$/;
const profiles = new Set(['pvp', 'pve', 'spt']);

export function createPositionRelay({ origins = [], now = Date.now } = {}) {
  const permitted = new Set(['http://tauri.localhost', 'https://tauri.localhost', 'tauri://localhost', ...origins]);
  const rooms = new Map();
  const buckets = new Map();
  let nextPrune = 0;
  function prune(t) {
    if (t < nextPrune) return;
    nextPrune = t + 10_000;
    for (const [id, room] of rooms) {
      if (t - room.created >= ROOM_MAX_MS || t - room.seen >= ROOM_IDLE_MS) rooms.delete(id);
    }
    for (const [ip, bucket] of buckets) if (bucket.until <= t) buckets.delete(ip);
  }
  const server = createServer({ headersTimeout: 8_000, requestTimeout: 10_000, keepAliveTimeout: 5_000 }, async (req, res) => {
    res.setHeader('Cache-Control', 'no-store');
    res.setHeader('Content-Type', 'application/json; charset=utf-8');
    res.setHeader('X-Content-Type-Options', 'nosniff');
    const send = (code, body) => res.writeHead(code).end(JSON.stringify(body));
    const origin = req.headers.origin;
    if (origin && !permitted.has(origin)) return send(403, { error: 'origin' });
    if (origin) {
      res.setHeader('Access-Control-Allow-Origin', origin);
      res.setHeader('Vary', 'Origin');
      res.setHeader('Access-Control-Allow-Headers', 'authorization, content-type');
      res.setHeader('Access-Control-Allow-Methods', 'POST, OPTIONS');
      res.setHeader('Access-Control-Max-Age', '600');
    }
    if (req.url !== '/v1/position') return send(404, { error: 'endpoint' });
    if (req.method === 'OPTIONS') return res.writeHead(204).end();
    if (req.method !== 'POST') return send(405, { error: 'method' });
    const roomKey = req.headers.authorization?.match(/^Bearer ([a-f0-9]{64})$/)?.[1];
    if (!roomKey || !key.test(roomKey)) return send(401, { error: 'room' });
    const t = now();
    prune(t);
    // The TCP peer is trusted; ignore client-supplied forwarding headers.
    const ip = req.socket.remoteAddress || '';
    let bucket = buckets.get(ip);
    if (!bucket || bucket.until <= t) {
      if (buckets.size >= 4096) return send(429, { error: 'rate' });
      bucket = { until: t + 60_000, requests: 0 };
      buckets.set(ip, bucket);
    }
    if (++bucket.requests > 900) return send(429, { error: 'rate' });
    if (Number(req.headers['content-length'] || 0) > MAX_BODY) {
      req.resume();
      return send(413, { error: 'size' });
    }
    let raw = '';
    try {
      for await (const chunk of req) {
        raw += chunk.toString();
        if (Buffer.byteLength(raw) > MAX_BODY) return send(413, { error: 'size' });
      }
      const payload = JSON.parse(raw);
      const { member, op, profile, mapKey, position } = payload || {};
      if (!memberID.test(member) || !profiles.has(profile) || typeof mapKey !== 'string' || !place.test(mapKey) ||
          !['join', 'poll', 'position', 'leave'].includes(op)) return send(400, { error: 'input' });
      if (op === 'position' && (!position || ![position.x, position.z].every((v) => Number.isFinite(v) && Math.abs(v) <= 30_000) ||
          typeof position.floor !== 'string' || (position.floor && !place.test(position.floor)))) return send(400, { error: 'position' });
      // Re-read time after request parsing; never trust a player timestamp.
      const current = now();
      let room = rooms.get(roomKey);
      if (room && (current - room.created >= ROOM_MAX_MS || current - room.seen >= ROOM_IDLE_MS)) {
        rooms.delete(roomKey);
        room = undefined;
      }
      if (!room) {
        if (op !== 'join') return send(410, { error: 'expired' });
        if (rooms.size >= ROOM_LIMIT) return send(503, { error: 'limit' });
        room = { profile, mapKey, created: current, seen: current, peers: new Map() };
        rooms.set(roomKey, room);
      }
      if (profile !== room.profile || mapKey !== room.mapKey) return send(409, { error: 'context' });
      if (op === 'leave') room.peers.delete(member);
      else {
        for (const [id, peer] of room.peers) if (current - peer.seen >= PEER_IDLE_MS) room.peers.delete(id);
        const peer = room.peers.get(member);
        if (!peer && op !== 'join') return send(410, { error: 'expired' });
        if (!peer && room.peers.size >= 2) return send(409, { error: 'full' });
        const prev = peer?.position;
        room.peers.set(member, {
          seen: current,
          position: op === 'position'
            ? { x: position.x, z: position.z, floor: position.floor, at: current }
            : prev,
        });
      }
      room.seen = current;
      if (!room.peers.size) rooms.delete(roomKey);
      const other = [...room.peers].find(([id]) => id !== member)?.[1];
      const p = other?.position;
      const age = p ? current - p.at : null;
      const remote = age !== null && age < MARK_MS ? { x: p.x, z: p.z, floor: p.floor, age } : null;
      return send(200, { peerConnected: Boolean(other), position: remote });
    } catch {
      if (!res.headersSent) return send(400, { error: 'input' });
    }
  });
  return server;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const origins = (process.env.OPENRAID_RELAY_ORIGINS || '').split(',').map((s) => s.trim()).filter(Boolean);
  const bind = process.env.OPENRAID_RELAY_BIND || '127.0.0.1';
  const port = Number(process.env.OPENRAID_RELAY_PORT || 8794);
  createPositionRelay({ origins }).listen(port, bind, () => {
    console.log(`OpenRaid relay listening at ${bind}:${port} (use HTTPS reverse proxy for internet access)`);
  });
}
