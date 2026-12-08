import test from 'node:test';
import assert from 'node:assert/strict';
import { once } from 'node:events';
import { createPositionRelay } from '../position-relay/server.mjs';
import { parsePositionInvite, inviteLink, relayEndpoint } from '../../ui/js/live-positions.js';
import { activeAllyMark, encodeAllyMark } from '../../ui/js/ally-mark.js';

const room = '8'.repeat(64), a = '1'.repeat(32), b = '2'.repeat(32);
const ctx = { profile: 'pvp', mapKey: 'customs' };
const fixture = { x: 19, z: -13.27, floor: 'f2' };
test('private position relay updates only the other member, scopes and expires', async () => {
  let t = 1796400000000;
  const server = createPositionRelay({ now: () => t });
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  try {
    async function send(member, op, extra = {}, bearer = room, origin = 'http://tauri.localhost') {
      const res = await fetch('http://127.0.0.1:' + server.address().port + '/v1/position', {
        headers: { authorization: 'Bearer ' + bearer, 'content-type': 'application/json', origin },
        method: 'POST',
        body: JSON.stringify({ member, op, ...ctx, ...extra }),
      });
      return [res.status, await res.json()];
    }
    assert.equal((await send(a, 'join', {}, 'no-key'))[0], 401);
    assert.deepEqual(await send(a, 'join'), [200, { peerConnected: false, position: null }]);
    assert.deepEqual(await send(b, 'join', { mapKey: 'woods' }), [409, { error: 'context' }]);
    assert.equal((await send(b, 'join', {}, room, 'https://other.invalid'))[0], 403);
    assert.deepEqual(await send(b, 'join'), [200, { peerConnected: true, position: null }]);
    assert.deepEqual(await send('3'.repeat(32), 'join'), [409, { error: 'full' }]);
    assert.equal((await send(a, 'position', { position: { ...fixture, x: 90000 } }))[0], 400);
    assert.deepEqual(await send(a, 'position', { position: fixture }), [200, { peerConnected: true, position: null }]);
    assert.deepEqual(await send(b, 'poll'), [200, { peerConnected: true, position: { ...fixture, age: 0 } }]);
    assert.deepEqual(await send(b, 'poll', {}, 'f'.repeat(64)), [410, { error: 'expired' }]);
    for (let i = 0; i < 4; i++) {
      t += 23000;
      await send(a, 'poll');
      await send(b, 'poll');
    }
    assert.deepEqual(await send(b, 'poll'), [200, { peerConnected: true, position: null }]);
    await send(a, 'position', { position: fixture });
    await send(a, 'leave');
    assert.deepEqual(await send(b, 'poll'), [200, { peerConnected: false, position: null }]);
  } finally { server.close(); }
});

test('one invite uses HTTPS with address credentials rejected; LAN HTTP is not silently allowed', () => {
  const invite = inviteLink('https://raid.example/openraid/', room);
  assert.deepEqual(parsePositionInvite(invite), { endpoint: 'https://raid.example/openraid', id: room });
  assert.throws(() => relayEndpoint('http://10.1.1.1:8000'));
  assert.throws(() => relayEndpoint('https://name:password@raid.example'));
  assert.throws(() => parsePositionInvite('https://raid.example/#or-room=123'));
  assert.equal(relayEndpoint('http://127.0.0.1:8794/'), 'http://127.0.0.1:8794');
});

test('position received from relay expires earlier than an offline mark', () => {
  const now = 1796400000000;
  const code = encodeAllyMark({ ...ctx, ...fixture, at: now - 90010 }, now);
  assert.equal(activeAllyMark(JSON.stringify({ code, source: 'room' }), ctx, now), null);
  assert(activeAllyMark(JSON.stringify({ code, source: 'manual' }), ctx, now));
});
