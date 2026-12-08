import test from 'node:test';
import assert from 'node:assert/strict';
import { ALLY_MARK_TTL, activeAllyMark, allyMarkKey, decodeAllyMark, encodeAllyMark } from '../../ui/js/ally-mark.js';
const now = 1796400000000;
const context = { profile: 'pvp', mapKey: 'customs' };
const sample = { ...context, floor: 'f2', x: -40.567, z: 2, at: now - 1000 };
test('an explicit last-known position round trips without an account or image', () => {
  const code = encodeAllyMark(sample, now);
  assert.deepEqual(decodeAllyMark(code, context, now), { ...sample, x: -40.57 });
  assert.match(code, /^OR-POS1:pvp:customs:f2:/);
});
test('position never leaks across maps, modes or expiry', () => {
  const code = encodeAllyMark(sample, now);
  assert.throws(() => decodeAllyMark(code, { ...context, profile: 'pve' }, now), /режима/);
  assert.throws(() => decodeAllyMark(code, { ...context, mapKey: 'woods' }, now), /карты/);
  assert.throws(() => decodeAllyMark(code, context, sample.at + ALLY_MARK_TTL), /устарела/);
  assert.throws(() => encodeAllyMark({ ...sample, at: now + 21000 }, now), /будущего/);
  assert.notEqual(allyMarkKey('pvp', 'customs'), allyMarkKey('pve', 'customs'));
});
test('rejects malformed, excessively large and non-finite positions', () => {
  assert.throws(() => decodeAllyMark('A'.repeat(201), context, now));
  assert.throws(() => decodeAllyMark('OR-POS1:pvp:customs:!:30.00:2.00:' + now, context, now));
  assert.throws(() => encodeAllyMark({ ...sample, x: Infinity }, now));
  assert.equal(activeAllyMark('{}', context, now), null);
  const recent = JSON.stringify({ code: encodeAllyMark(sample, now), source: 'manual' });
  assert.equal(activeAllyMark(recent, context, now).source, 'manual');
});
