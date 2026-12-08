import { mapDisplayName } from './raidos/display.js';

const wikiArticle = /^https:\/\/escapefromtarkov\.fandom\.com\/(?:[a-z-]+\/)?wiki\/[^?#]+/i;

export function wikiPhotoTargets(data, { quests = true, exits = true } = {}) {
  const targets = [];
  if (quests) {
    for (const q of data.quests || []) {
      if (!wikiArticle.test(q.wikiUrl || q.requirements?.wikiUrl || '')) continue;
      targets.push({ cmd: 'get_quest_photos', args: { questId: q.id }, title: q.name });
    }
  }
  if (exits) {
    const seen = new Set();
    for (const mapKey of data.mapOrder || []) {
      for (const exit of data.extracts?.[mapKey] || []) {
        const extractId = String(exit.id || '');
        const key = JSON.stringify([mapKey, extractId, exit.name]);
        if (seen.has(key) || !exit.name) continue;
        seen.add(key);
        targets.push({
          cmd: 'get_extract_photos',
          args: { mapKey, extractId, extractName: exit.name },
          title: `${mapDisplayName(data, mapKey)}: ${exit.name}`,
        });
      }
    }
  }
  return targets;
}

export async function cacheWikiPhotos(targets, {
  invoke, signal, report = () => {},
  delay = (ms) => new Promise((resolve) => setTimeout(resolve, ms)),
}) {
  const progress = { total: targets.length, done: 0, available: 0, missing: 0, photos: 0, current: '', phase: 'running', reason: '' };
  let offlineErrors = 0;
  const emit = () => report({ ...progress });
  emit();
  for (const target of targets) {
    if (signal?.aborted) break;
    progress.current = target.title;
    emit();
    let result;
    try {
      // Do not refresh valid caches. Re-running a canceled batch only fetches missing data.
      result = await invoke(target.cmd, { ...target.args, forceRefresh: false });
    } catch { result = { status: 'error' }; }
    progress.done++;
    const count = Array.isArray(result?.photos) ? result.photos.length : 0;
    if (count) {
      progress.available++;
      progress.photos += count;
    } else {
      progress.missing++;
    }
    offlineErrors = result?.status === 'offline' ? offlineErrors + 1 : 0;
    if (result?.status === 'rate_limit' || result?.status === 'forbidden' || offlineErrors >= 3) {
      progress.phase = 'paused';
      progress.reason = result.reason || 'Источник недоступен. Сохранённые снимки не потеряны.';
      break;
    }
    emit();
    if (!signal?.aborted && progress.done < targets.length) await delay(400);
  }
  if (progress.phase === 'running') progress.phase = signal?.aborted ? 'stopped' : 'complete';
  progress.current = '';
  emit();
  return { ...progress };
}
