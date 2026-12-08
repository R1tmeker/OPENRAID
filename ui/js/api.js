export const invoke = (cmd, args = {}) => {
  if (window.__TAURI__?.core?.invoke) {
    return window.__TAURI__.core.invoke(cmd, args);
  }
  throw new Error('Tauri runtime not available');
};

export const listen = (event, cb) => {
  if (window.__TAURI__?.event?.listen) {
    return window.__TAURI__.event.listen(event, cb);
  }
  return Promise.resolve(() => {});
};

function assetBase(loc = globalThis.location) {
  if (loc?.protocol === 'tauri:') return 'openraid://localhost';
  if (loc?.protocol === 'https:' && loc.hostname === 'tauri.localhost') return 'https://openraid.localhost';
  return 'http://openraid.localhost';
}

export function dataUrl(rel) {
  return `${assetBase()}/data/${rel}`;
}

export function itemIconUrl(id) {
  return `${assetBase()}/icon/${encodeURIComponent(id)}`;
}

export function mapThumbUrl(mapKey) {
  return dataUrl(`img/maps/${mapKey}.jpg`);
}

export function questArtUrl(questId) {
  return dataUrl(`img/quest/${questId}.jpg`);
}

export function markerIconUrl(name) {
  return dataUrl(`raidos/markers/${name}.png`);
}

export function mapTextureUrl(name) {
  return dataUrl(`raidos/textures/${name}.jpg`);
}

export function normalizePhotoUrl(value, loc = globalThis.location) {
  const match = String(value || '').match(/^(?:(?:https?:\/\/openraid\.localhost|openraid:\/\/localhost))?(\/photo_cache\/[a-zA-Z0-9._%-]+)$/);
  return match ? assetBase(loc) + match[1] : '';
}

let retrySerial = 0;
export function mediaRetryUrl(url) {
  return `${String(url).split('?')[0]}?retry=${Date.now()}-${++retrySerial}`;
}

export function esc(s) {
  return String(s ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

export function fmtRub(n) {
  const num = Math.round(Number(n) || 0);
  return num.toLocaleString('ru-RU') + ' ₽';
}

export function captureScrolls(container, selectors = ['.list-scroll', '.detail-pane', '#mp-right-body']) {
  const saved = [];
  for (const sel of selectors) {
    const el = container.querySelector(sel);
    if (el && el.scrollTop > 0) saved.push([sel, el.scrollTop]);
  }
  return saved;
}

export function restoreScrolls(container, saved) {
  for (const [sel, top] of saved || []) {
    const el = container.querySelector(sel);
    if (el) el.scrollTop = top;
  }
}

export function showToast(msg, duration = 3000) {
  const root = document.getElementById('toast-root');
  if (!root) return;
  const el = document.createElement('div');
  el.className = 'toast';
  el.textContent = msg;
  root.appendChild(el);
  setTimeout(() => {
    el.style.opacity = '0';
    el.style.transition = 'opacity 0.2s';
    setTimeout(() => el.remove(), 220);
  }, duration);
}

let modalReturnFocus = null;
export function showModal({ title, bodyHtml, footerHtml = '', onMount, variant = '', trapFocus = false, returnFocus }) {
  const root = document.getElementById('modal-root');
  if (!root) return;
  modalReturnFocus = returnFocus || (trapFocus ? document.activeElement : null);
  root.classList.toggle('quick-item-root', variant === 'quick-item');
  const cardVariant = ['compact', 'sheet', 'confirm'].includes(variant) ? ` modal-card--${variant}` : '';
  root.innerHTML = `
    <div class="modal-card${cardVariant}" role="dialog" aria-modal="true" aria-labelledby="modal-heading">
      <div class="modal-header">
        <div id="modal-heading" style="font-weight:700;font-size:15px">${esc(title)}</div>
        <button type="button" class="icon-btn" id="modal-close-btn" aria-label="Закрыть">✕</button>
      </div>
      <div class="modal-body">${bodyHtml}</div>
      ${footerHtml ? `<div class="modal-footer">${footerHtml}</div>` : ''}
    </div>
  `;
  root.classList.remove('hidden');
  const app = document.getElementById('app');
  if (app) app.inert = trapFocus;
  root.querySelector('#modal-close-btn')?.addEventListener('click', closeModal);
  root.onclick = (e) => {
    if (e.target === root) closeModal();
  };
  root.onkeydown = trapFocus ? (e) => {
    if (e.key !== 'Tab') return;
    const focusable = [...root.querySelectorAll('button:not(:disabled), input:not(:disabled), a[href], select:not(:disabled), textarea:not(:disabled)')].filter((el) => el.getClientRects().length);
    if (!focusable.length) return;
    const first = focusable[0], last = focusable.at(-1);
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  } : null;
  if (onMount) onMount(root);
  if (trapFocus && !root.contains(document.activeElement)) root.querySelector('#modal-close-btn')?.focus();
}

export function closeModal({ restoreFocus = true } = {}) {
  const root = document.getElementById('modal-root');
  if (!root) return;
  const target = modalReturnFocus;
  modalReturnFocus = null;
  root.classList.add('hidden');
  root.classList.remove('quick-item-root');
  root.innerHTML = '';
  root.onclick = null;
  root.onkeydown = null;
  const app = document.getElementById('app');
  if (app) app.inert = false;
  if (restoreFocus && target?.isConnected) target.focus({ preventScroll: true });
}

// The frame never loses its dimensions, even offline or with a bad image.
export function mediaFrame(url, { variant = 'item', size = 'regular', alt = '', lazy = true, retry = false } = {}) {
  const fallback = variant === 'quest' ? 'Нет иллюстрации' : 'Нет изображения';
  return `<span class="media-frame media-frame--${esc(variant)} media-frame--${esc(size)}" data-media-state="loading">
    <span class="media-frame-placeholder" title="${fallback}" aria-hidden="true">
      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6"><rect x="3" y="4" width="18" height="16" rx="3"/><path d="m4 16 4.5-4.5L12 15l3-3 5 5"/><circle cx="15.5" cy="8.5" r="1"/></svg>
      ${size === 'cover' ? `<small>${fallback}</small>` : ''}
    </span>
    <img data-managed-media src="${esc(url)}" alt="${esc(alt)}" ${lazy ? 'loading="lazy"' : ''} decoding="async" />
    ${retry ? '<button type="button" class="media-retry" data-media-reload aria-label="Повторить загрузку картинки" title="Повторить загрузку картинки">↻</button>' : ''}
  </span>`;
}

if (typeof document !== 'undefined') {
  const markImage = (event) => {
    const img = event.target;
    if (!img?.matches?.('[data-managed-media]')) return;
    const frame = img.closest('.media-frame');
    if (frame) frame.dataset.mediaState = event.type === 'load' && img.naturalWidth ? 'ready' : 'failed';
  };
  document.addEventListener('load', markImage, true);
  document.addEventListener('error', markImage, true);
  document.addEventListener('click', (event) => {
    const button = event.target?.closest?.('[data-media-reload]');
    const frame = button?.closest('.media-frame');
    const img = frame?.querySelector('[data-managed-media]');
    if (!img || frame.dataset.mediaState !== 'failed') return;
    frame.dataset.mediaState = 'loading';
    img.src = mediaRetryUrl(img.getAttribute('src'));
  });
}

function verifiedSourceUrl(value) {
  try {
    const url = new URL(value);
    return url.protocol === 'https:' && ['escapefromtarkov.fandom.com', 'tarkov.dev'].includes(url.hostname) ? url.href : '';
  } catch { return ''; }
}

export function renderPhotoGallery(box, { label, title, fetchPhotos, limit = 6, fallback }) {
  if (!box) return;
  let request = 0;
  let shown = { photos: [] };
  const display = (result = {}, waiting = false) => {
    const photos = (Array.isArray(result.photos) ? result.photos : [])
      .map((photo) => ({ ...photo, url: normalizePhotoUrl(photo?.url) })).filter((photo) => photo.url).slice(0, limit);
    const source = verifiedSourceUrl(result.sourceUrl);
    const reason = waiting ? 'Загружаем фотографии…' : result.reason || (!photos.length ? 'Проверенных фотографий нет.' : '');
    box.innerHTML = `<div class="photo-gallery card-alt" aria-busy="${waiting}">
      <div class="photo-gallery-heading"><strong>${esc(label)}</strong>
        <button type="button" class="btn btn-sm" data-photo-retry ${waiting ? 'disabled' : ''}>${photos.length ? 'Обновить' : 'Повторить'}</button>
      </div>
      ${reason ? `<div class="photo-gallery-note muted" role="status">${esc(reason)}</div>` : ''}
      ${photos.length ? `<div class="photo-gallery-grid">${photos.map((photo) =>
        `<button type="button" class="photo-tile" data-gallery-photo="${esc(photo.url)}" aria-label="Открыть фото: ${esc(photo.caption || title)}">
          <img alt="${esc(photo.caption || title)}" decoding="async" />
          ${photo.caption ? `<span>${esc(photo.caption)}</span>` : ''}
        </button>`).join('')}</div>` : ''}
      <div data-photo-fallback></div>
      ${source ? `<a class="photo-gallery-source" href="${esc(source)}" target="_blank" rel="noopener noreferrer">${esc(result.sourceName || 'Источник фото')} ↗</a>` : ''}
    </div>`;
    if (!waiting) box.querySelector('[data-photo-retry]')?.addEventListener('click', () => load(true));
    const showFallback = () => fallback?.(box.querySelector('[data-photo-fallback]'));
    if (!photos.length && !waiting) showFallback();
    let remaining = photos.length;
    box.querySelectorAll('[data-gallery-photo]').forEach((tile) => {
      const img = tile.querySelector('img');
      img.addEventListener('error', () => {
        if (!tile.isConnected) return;
        tile.remove();
        if (--remaining === 0) {
          const note = document.createElement('div');
          note.className = 'photo-gallery-note muted';
          note.textContent = 'Не удалось открыть сохранённые фотографии. Попробуйте обновить.';
          box.querySelector('[data-photo-fallback]')?.before(note);
          showFallback();
        }
      }, { once: true });
      img.src = tile.dataset.galleryPhoto;
      tile.addEventListener('click', () => showModal({
        title,
        trapFocus: true,
        returnFocus: tile,
        bodyHtml: `<figure class="photo-full">${mediaFrame(tile.dataset.galleryPhoto, { variant: 'photo', size: 'full', alt: img.alt, lazy: false, retry: true })}
          ${img.alt ? `<figcaption>${esc(img.alt)}</figcaption>` : ''}</figure>`,
      }));
    });
  };
  const load = async (refresh = false) => {
    const current = ++request;
    display(shown, true);
    try {
      const result = await fetchPhotos(refresh);
      if (!box.isConnected || current !== request) return;
      shown = result || { photos: [], reason: 'Источник не вернул фотографий.' };
      display(shown);
    } catch {
      if (!box.isConnected || current !== request) return;
      shown = { ...shown, reason: 'Не удалось загрузить фотографии. Попробуйте ещё раз.' };
      display(shown);
    }
  };
  load();
}

export function renderQuestPhotos(box, questId, title, limit = 24) {
  if (!box || !questId) return;
  renderPhotoGallery(box, { title, label: 'Фото задания', limit,
    fetchPhotos: async (forceRefresh) => {
      // Гибрид: статический бандл Raid OS — приоритет, wiki (кэш/live) — fallback.
      try {
        const guide = await invoke('get_quest_guide_photos', { questId, forceRefresh });
        if (guide && Array.isArray(guide.photos) && guide.photos.length > 0) return guide;
      } catch { /* бандл недоступен — идём в wiki */ }
      return invoke('get_quest_photos', { questId, forceRefresh });
    },
  });
}

export function applyLogSyncResult(store, res) {
  const qs = store.state?.questState;
  if (!qs || !res) return { direct: 0, inferred: 0, total: 0 };
  let direct = 0;
  for (const [qid, st] of res.updatedQuests || []) {
    // Historical logs are incomplete and may precede a manual correction or wipe.
    if ((qs[qid] || 0) !== 0 || st === 0) continue;
    if ((qs[qid] || 0) !== st) {
      if (st === 0) delete qs[qid];
      else qs[qid] = st;
      direct++;
    }
  }
  let inferred = 0;
  // Prerequisites may have alternatives; do not turn guesses into completed quests.
  return { direct, inferred, total: direct + inferred };
}

export function questThumbUrl(q, data) {
  const traderImg = data.traders?.[q.trader];
  if (traderImg) return dataUrl(`img/traders/${traderImg}`);
  return dataUrl('img/traders/59b91ca086f77469a81232e4.png');
}

export function evalQuestAvailability(q, state, config, data) {
  const req = q.requirements;
  if (!req) return { kind: 'unlocked', reasons: [] };

  const reasons = [];
  let hasHardLock = false;
  let hasUncertain = false;

  const mode = (config.activeProfile || 'pvp').toLowerCase();
  if (req.modes && req.modes !== 'all' && !req.modes.toLowerCase().includes(mode === 'spt' ? 'pve' : mode)) {
    hasHardLock = true;
    reasons.push(`Режим: ${req.modes}`);
  }

  if (req.minLevel > 0) {
    if ((state.characterLevel || 0) <= 0) {
      hasUncertain = true;
      reasons.push(`Уровень ${req.minLevel}+ (укажите свой уровень)`);
    } else if (state.characterLevel < req.minLevel) {
      hasHardLock = true;
      reasons.push(`Требуется ур. ${req.minLevel} (сейчас ${state.characterLevel})`);
    }
  }

  if (req.faction && req.faction !== 'Any') {
    const f = (state.characterFaction || '').toUpperCase();
    if (!f) {
      hasUncertain = true;
      reasons.push(`Фракция: ${req.faction}`);
    } else if (f !== req.faction.toUpperCase()) {
      hasHardLock = true;
      reasons.push(`Только для ${req.faction}`);
    }
  }

  for (const pr of req.prereqs || []) {
    const pq = data.quests.find((x) => x.id === pr.questId);
    const cur = state.questState?.[pr.questId] || 0;
    // Tarkov status 4 = Completed -> OpenRaid state 2
    const statuses = pr.statuses || [];
    const ok = statuses.length === 0 ? cur === 2 : statuses.some((s) => (s === 4 && cur === 2) || (s === 2 && (cur === 1 || cur === 3)) || (s === 3 && cur === 3));
    if (!ok) {
      hasHardLock = true;
      reasons.push(`Нужен квест: ${pq ? pq.name : pr.questId}`);
    }
  }

  for (const fq of req.failQuests || []) {
    const fst = state.questState?.[fq] || 0;
    if (fst === 0) continue;
    const fqn = data.quests.find((x) => x.id === fq)?.name || fq;
    if (fst === 2) {
      hasHardLock = true;
      reasons.push(`Недоступно: выполнен взаимоисключающий квест «${fqn}»`);
    } else {
      hasUncertain = true;
      reasons.push(`Конфликт с активным квестом «${fqn}»`);
    }
  }

  for (const tr of req.traderReqs || []) {
    if (tr.kind === 'REP') {
      const cur = state.traderStanding?.[tr.trader];
      if (cur === undefined || cur === null) {
        hasUncertain = true;
        reasons.push(`${tr.trader}: репутация ${tr.op} ${tr.value} (укажите свою)`);
      } else {
        const v = Number(tr.value);
        const okRep = tr.op === '>' ? cur > v : tr.op === '<' ? cur < v : tr.op === '<=' ? cur <= v : tr.op === '==' ? cur === v : cur >= v;
        if (!okRep) {
          hasHardLock = true;
          reasons.push(`${tr.trader}: репутация ${tr.op} ${tr.value} (сейчас ${cur})`);
        }
      }
    }
    if (tr.kind === 'LL') {
      const cur = state.traderLoyalty?.[tr.trader] || 0;
      if (cur <= 0) {
        hasUncertain = true;
        reasons.push(`${tr.trader} LL ${tr.value}+`);
      } else if (cur < tr.value) {
        hasHardLock = true;
        reasons.push(`${tr.trader} LL ${tr.value} (сейчас ${cur})`);
      }
    }
  }

  if (req.otherUncertain) {
    hasUncertain = true;
    reasons.push(req.otherUncertain);
  }

  if (hasHardLock) return { kind: 'locked', reasons };
  if (hasUncertain) return { kind: 'check', reasons };
  return { kind: 'unlocked', reasons: [] };
}
