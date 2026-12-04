import { esc, fmtRub, itemIconUrl } from '../api.js';
import { saveState, openItem } from '../app.js';

let kappaFilter = {
  search: '',
  onlyRemaining: false,
};

export function renderKappa(container, store) {
  const { data, state } = store;
  const all = data.kappaItems || [];
  const doneCount = all.filter((k) => state.kappa?.[k.id]).length;
  const getPrice = (id) => {
    const mode = store.config?.activeProfile === 'pve' ? 'pve' : 'regular';
    const flea = mode === 'pve' ? store.fleaPve : store.fleaRegular;
    return flea?.items?.[id]?.last || flea?.items?.[id]?.average || data.items?.[id]?.price || 0;
  };
  const remValue = all.filter((k) => !state.kappa?.[k.id]).reduce((acc, k) => acc + getPrice(k.id) * (k.count || 1), 0);

  const filtered = all.filter((k) => {
    if (kappaFilter.onlyRemaining && state.kappa?.[k.id]) return false;
    if (kappaFilter.search) {
      const s = kappaFilter.search.toLowerCase();
      if (!k.name.toLowerCase().includes(s) && !k.shortName.toLowerCase().includes(s)) return false;
    }
    return true;
  });

  container.innerHTML = `
    <div class="page-scroll">
      <div class="page-header">
        <div>
          <div class="page-title">Каппа — Коллекционер</div>
          <div class="page-subtitle">Отслеживание предметов со статусом «Найдено в рейде» для квеста Скупщика</div>
        </div>
        <div class="header-actions">
          <button class="btn btn-sm" id="kp-mark-all">Отметить всё</button>
          <button class="btn btn-sm" id="kp-clear-all">Снять всё</button>
        </div>
      </div>

      <div class="card">
        <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:8px;gap:8px;flex-wrap:wrap">
          <span>Прогресс: <strong>${doneCount} / ${all.length}</strong>${remValue > 0 ? ` <span class="muted" style="font-size:12px">· Осталось на ~<span class="mono">${fmtRub(remValue)}</span></span>` : ''}</span>
          <strong class="mono" style="color:var(--accent)">${all.length ? Math.round((doneCount / all.length) * 100) : 0}%</strong>
        </div>
        <div class="progress-track">
          <div class="progress-fill" style="width:${all.length ? Math.round((doneCount / all.length) * 100) : 0}%"></div>
        </div>
      </div>

      <div class="header-actions">
        <input type="search" data-search class="input" id="kp-search" placeholder="Поиск предмета..." value="${esc(kappaFilter.search)}" style="width:240px" />
        <button class="chip ${kappaFilter.onlyRemaining ? 'active' : ''}" id="kp-rem">Только оставшиеся</button>
      </div>

      <div class="cards-grid">
        ${filtered
          .map((k) => {
            const checked = !!state.kappa?.[k.id];
            return `
            <div class="card card-interactive" data-kid="${esc(k.id)}" style="display:flex;align-items:center;gap:12px;border-color:${checked ? 'var(--good)' : 'var(--border)'};background:${checked ? 'color-mix(in srgb, var(--good) 10%, var(--panel))' : 'var(--panel)'}">
              <img src="${itemIconUrl(k.id)}" loading="lazy" style="width:44px;height:44px;border-radius:8px;background:var(--bg);object-fit:contain;flex-shrink:0" />
              <div style="min-width:0;flex:1">
                <div style="font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(k.shortName || k.name)}</div>
                <div class="muted" style="font-size:11.5px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(k.name)}</div>
                <div style="margin-top:4px;display:flex;align-items:center;gap:6px">
                  ${checked ? '<span class="badge badge-good">✓ Собрано</span>' : `<span class="badge">Нужно: ${k.count}</span>`}
                  ${getPrice(k.id) > 0 ? `<span class="mono muted" style="font-size:10.5px">${fmtRub(getPrice(k.id))}</span>` : ''}
                  <button class="btn btn-sm" data-kp-info="${esc(k.id)}" style="height:20px;padding:0 6px;font-size:10.5px;margin-left:auto" title="Открыть на Барахолке">₽</button>
                </div>
              </div>
            </div>`;
          })
          .join('')}
      </div>
    </div>
  `;

  const searchEl = container.querySelector('#kp-search');
  searchEl?.addEventListener('input', (e) => {
    kappaFilter.search = e.target.value;
    renderKappa(container, store);
    const next = container.querySelector('#kp-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });
  container.querySelector('#kp-rem')?.addEventListener('click', () => {
    kappaFilter.onlyRemaining = !kappaFilter.onlyRemaining;
    renderKappa(container, store);
  });
  container.querySelector('#kp-mark-all')?.addEventListener('click', () => {
    for (const k of all) state.kappa[k.id] = true;
    saveState();
    renderKappa(container, store);
  });
  container.querySelector('#kp-clear-all')?.addEventListener('click', () => {
    state.kappa = {};
    saveState();
    renderKappa(container, store);
  });
  container.querySelectorAll('[data-kp-info]').forEach((btn) => {
    btn.addEventListener('click', (e) => {
      e.stopPropagation();
      openItem(btn.dataset.kpInfo);
    });
  });
  container.querySelectorAll('[data-kid]').forEach((card) => {
    card.addEventListener('click', () => {
      const id = card.dataset.kid;
      if (state.kappa[id]) delete state.kappa[id];
      else state.kappa[id] = true;
      saveState();
      renderKappa(container, store);
    });
  });
}
