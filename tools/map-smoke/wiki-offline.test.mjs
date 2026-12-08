import test from 'node:test';
import assert from 'node:assert/strict';
import { cacheWikiPhotos, wikiPhotoTargets } from '../../ui/js/wiki-offline.js';
import { normalizePhotoUrl, mediaRetryUrl } from '../../ui/js/api.js';

const fixture = { quests: [
  { id: 'checked', name: 'Проверка', wikiUrl: 'https://escapefromtarkov.fandom.com/wiki/Background_Check' },
  { id: 'missing', name: 'Нет источника' },
], mapOrder: ['customs'], mapNames: { customs: 'Таможня' }, extracts: {
  customs: [{ id: 'x1', name: 'Выход' }, { id: 'x1', name: 'Выход' }, { id: 'x2', name: 'Выход' }],
} };

test('only uses known Wiki quests and deduplicates entries without mixing exits with the same name', () => {
  const all = wikiPhotoTargets(fixture);
  assert.deepEqual(all.map((t) => t.args.questId || t.args.extractId), ['checked', 'x1', 'x2']);
  assert.deepEqual(wikiPhotoTargets(fixture, { quests: false }).map((t) => t.args.extractId), ['x1', 'x2']);
});

test('bulk cache reports saved photos, honors a rate limit and never forces a reload', async () => {
  const calls = [];
  const result = await cacheWikiPhotos(wikiPhotoTargets(fixture), {
    invoke: async (cmd, args) => {
      calls.push({ cmd, args });
      return calls.length === 1 ? { photos: [{ url: '/photo_cache/quest.img' }] } : { status: 'rate_limit', reason: 'HTTP 429' };
    },
    delay: async () => {},
  });
  assert.equal(result.phase, 'paused');
  assert.equal(result.available, 1);
  assert.equal(result.missing, 1);
  assert.equal(result.photos, 1);
  assert.equal(calls.length, 2);
  assert(calls.every((c) => c.args.forceRefresh === false));
});

test('cancel allows an in-progress request to finish and does not start another', async () => {
  const control = new AbortController();
  const result = await cacheWikiPhotos(wikiPhotoTargets(fixture), {
    signal: control.signal,
    invoke: async () => { control.abort(); return { status: 'ok', photos: ['x', 'y'] }; },
  });
  assert.equal(result.phase, 'stopped');
  assert.equal(result.done, 1);
  assert.equal(result.photos, 2);
});

test('cached photo locations use the platform protocol, not arbitrary remote URLs', () => {
  const path = '/photo_cache/abc.img';
  assert.equal(normalizePhotoUrl('http://openraid.localhost' + path, { protocol: 'tauri:' }), 'openraid://localhost' + path);
  assert.equal(normalizePhotoUrl(path, { protocol: 'https:', hostname: 'tauri.localhost' }), 'https://openraid.localhost' + path);
  assert.equal(normalizePhotoUrl('https://example.com' + path), '');
  assert.notEqual(mediaRetryUrl(path), mediaRetryUrl(path));
});
