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

export function dataUrl(rel) {
  return `http://openraid.localhost/data/${rel}`;
}

export function itemIconUrl(id) {
  return `http://openraid.localhost/icon/${id}`;
}

export function mapThumbUrl(mapKey) {
  return dataUrl(`img/maps/${mapKey}.jpg`);
}

export function questArtUrl(questId) {
  return dataUrl(`img/quest/${questId}.jpg`);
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

export function showModal({ title, bodyHtml, footerHtml = '', onMount }) {
  const root = document.getElementById('modal-root');
  if (!root) return;
  root.innerHTML = `
    <div class="modal-card">
      <div class="modal-header">
        <div style="font-weight:700;font-size:15px">${esc(title)}</div>
        <button class="icon-btn" id="modal-close-btn">✕</button>
      </div>
      <div class="modal-body">${bodyHtml}</div>
      ${footerHtml ? `<div class="modal-footer">${footerHtml}</div>` : ''}
    </div>
  `;
  root.classList.remove('hidden');
  document.getElementById('modal-close-btn')?.addEventListener('click', closeModal);
  root.onclick = (e) => {
    if (e.target === root) closeModal();
  };
  if (onMount) onMount(root);
}

export function closeModal() {
  const root = document.getElementById('modal-root');
  if (!root) return;
  root.classList.add('hidden');
  root.innerHTML = '';
}

export function renderQuestPhotos(box, questId, title, limit = 6) {
  if (!box || !questId) return;
  let request = 0;
  const load = async (forceRefresh = false) => {
    const current = ++request;
    box.innerHTML = '<div class="card-alt muted" style="font-size:12px">Загружаем фотографии задания…</div>';
    try {
      const result = await invoke('get_quest_photos', { questId, forceRefresh });
      if (!box.isConnected || current !== request) return;
      const photos = (result.photos || []).slice(0, limit);
      box.innerHTML = `<div class="card-alt"><div style="font-weight:700;font-size:12px;margin-bottom:8px">Фото задания</div>
        ${photos.length ? `<div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(110px,1fr));gap:7px">${photos.map((p) => `<img src="${esc(p.url)}" alt="${esc(p.caption || title)}" title="${esc(p.caption || title)}" data-quest-photo="${esc(p.url)}" style="width:100%;height:90px;object-fit:cover;border-radius:7px;cursor:pointer" />`).join('')}</div>` : `<div class="muted" style="font-size:12px">${esc(result.reason || 'Фотографии пока не найдены.')}</div>`}
        <div class="muted" style="font-size:11px;margin-top:8px">${esc(result.sourceName || '')}</div>
        <button class="btn btn-sm" data-photo-retry style="margin-top:8px">Обновить фото</button></div>`;
      box.querySelector('[data-photo-retry]')?.addEventListener('click', () => load(true));
      let failed = 0;
      box.querySelectorAll('[data-quest-photo]').forEach((img) => {
        img.addEventListener('error', () => {
          img.remove();
          if (++failed === photos.length) {
            const msg = document.createElement('div');
            msg.className = 'muted';
            msg.textContent = 'Не удалось открыть сохранённые фотографии. Попробуйте обновить их.';
            box.querySelector('[data-photo-retry]')?.before(msg);
          }
        });
        img.addEventListener('click', () => showModal({ title, bodyHtml: `<img src="${esc(img.dataset.questPhoto)}" alt="${esc(title)}" style="max-width:100%;max-height:70vh;display:block;margin:auto;border-radius:8px" />` }));
      });
    } catch (_) {
      if (!box.isConnected || current !== request) return;
      box.innerHTML = '<div class="card-alt muted">Не удалось загрузить фотографии. <button class="btn btn-sm" data-photo-retry>Повторить</button></div>';
      box.querySelector('[data-photo-retry]')?.addEventListener('click', () => load(true));
    }
  };
  load();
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
