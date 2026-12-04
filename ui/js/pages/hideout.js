import { esc, fmtRub, itemIconUrl, invoke, showToast } from '../api.js';
import { saveState, openItem, setStatus } from '../app.js';

let hideoutUi = {
  tab: 'stations', // stations | crafts
  stations: null,
  crafts: null,
  loading: false,
  selectedStationId: '',
  search: '',
};

export function renderHideout(container, store) {
  const { data, state, config, raidPrep, fleaRegular, fleaPve } = store;

  if (hideoutUi.stations === null && !hideoutUi.loading) {
    hideoutUi.loading = true;
    invoke('load_hideout')
      .then((res) => {
        hideoutUi.stations = res?.stations || [];
        hideoutUi.crafts = res?.crafts || [];
        hideoutUi.loading = false;
        renderHideout(container, store);
      })
      .catch(() => {
        hideoutUi.stations = [];
        hideoutUi.crafts = [];
        hideoutUi.loading = false;
      });
  }

  if (hideoutUi.tab === 'crafts') {
    return renderHideoutCrafts(container, store);
  }

  const stations = hideoutUi.stations || [];
  const levelsMap = state.hideoutLevels || {};
  const mode = config?.activeProfile === 'pve' ? 'pve' : 'regular';
  const inv = raidPrep?.inventoryByMode?.[mode] || {};
  const flea = mode === 'pve' ? fleaPve : fleaRegular;

  const getPrice = (iid, fallback = 0) => flea?.items?.[iid]?.last || flea?.items?.[iid]?.average || data.items?.[iid]?.price || fallback || 0;

  const filtered = stations.filter((s) => {
    if (!hideoutUi.search) return true;
    return s.name.toLowerCase().includes(hideoutUi.search.toLowerCase());
  });

  if (!hideoutUi.selectedStationId || !filtered.some((s) => s.id === hideoutUi.selectedStationId)) {
    hideoutUi.selectedStationId = filtered[0]?.id || '';
  }
  const sel = filtered.find((s) => s.id === hideoutUi.selectedStationId) || null;
  const selCurLvl = sel ? levelsMap[sel.id] || 0 : 0;
  const selMaxLvl = sel ? Math.max(0, ...(sel.levels || []).map((l) => l.level)) : 0;
  const nextLvlObj = sel ? (sel.levels || []).find((l) => l.level === selCurLvl + 1) : null;

  // Aggregate next-level needs across all stations
  let totalNextCost = 0;
  for (const st of stations) {
    const cur = levelsMap[st.id] || 0;
    const nxt = (st.levels || []).find((l) => l.level === cur + 1);
    if (!nxt) continue;
    for (const req of nxt.itemRequirements || []) {
      const iid = req.item?.id;
      if (!iid) continue;
      const owned = inv[iid] || 0;
      const need = Math.max(0, (req.count || 1) - owned);
      totalNextCost += need * getPrice(iid, req.item?.lastLowPrice || req.item?.avg24hPrice);
    }
  }

  container.innerHTML = `
    <div class="page-workspace">
      <div class="page-header">
        <div>
          <div class="page-title">Убежище (Hideout)</div>
          <div class="page-subtitle">Уровни модулей, требования для улучшений и стоимость докупки</div>
        </div>
        <div class="header-actions">
          <div class="tabs">
            <button class="tab-btn active" data-htab="stations">Модули (${stations.length})</button>
            <button class="tab-btn" data-htab="crafts">Прибыльные крафты</button>
          </div>
          ${stations.length ? `<span class="badge badge-accent mono">На след. апгрейды: ${fmtRub(totalNextCost)}</span>` : ''}
          <input type="search" data-search id="hd-search" class="input" placeholder="Поиск модуля..." value="${esc(hideoutUi.search)}" style="width:170px" />
          <button class="btn btn-accent" id="hd-fetch">Загрузить с tarkov.dev</button>
        </div>
      </div>

      ${
        !stations.length
          ? `<div class="card" style="display:flex;flex-direction:column;gap:12px;align-items:flex-start">
               <div class="card-title">Данные Убежища ещё не загружены</div>
               <div class="muted">Нажмите «Загрузить с tarkov.dev», чтобы скачать актуальные модули Убежища и требования предметов (сохраняется локально).</div>
               <button class="btn btn-accent" id="hd-fetch-empty">Загрузить модули Убежища</button>
             </div>`
          : `
      <div class="split-pane">
        <div class="list-pane compact">
          <div class="list-scroll">
            ${filtered
              .map((st) => {
                const cur = levelsMap[st.id] || 0;
                const max = Math.max(0, ...(st.levels || []).map((l) => l.level));
                const isSel = st.id === hideoutUi.selectedStationId;
                return `
                <div class="list-row ${isSel ? 'selected' : ''}" data-hd-id="${esc(st.id)}" style="justify-content:space-between">
                  <div style="min-width:0;flex:1">
                    <div style="font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(st.name)}</div>
                    <div class="progress-track" style="height:4px;margin-top:5px">
                      <div class="progress-fill" style="width:${max ? Math.round((cur / max) * 100) : 0}%"></div>
                    </div>
                  </div>
                  <span class="badge ${cur >= max && max > 0 ? 'badge-good' : 'badge-accent'} mono">${cur}/${max}</span>
                </div>`;
              })
              .join('')}
          </div>
        </div>

        <div class="detail-pane">
          ${
            sel
              ? `
            <div style="display:flex;align-items:center;justify-content:space-between;gap:12px;margin-bottom:16px;flex-wrap:wrap">
              <div>
                <h2 style="font-size:20px;font-weight:700">${esc(sel.name)}</h2>
                <div class="muted">Текущий уровень: <strong>${selCurLvl}</strong> из ${selMaxLvl}</div>
              </div>
              <div class="card-alt" style="display:flex;align-items:center;gap:8px;padding:6px 10px">
                <span class="muted" style="font-size:12px">Уровень:</span>
                <button class="btn btn-sm" id="hd-lvl-dec">−</button>
                <strong class="mono" style="min-width:22px;text-align:center">${selCurLvl}</strong>
                <button class="btn btn-sm" id="hd-lvl-inc">+</button>
              </div>
            </div>

            ${
              nextLvlObj
                ? `
              <div style="font-weight:700;margin-bottom:8px">Требуется для уровня ${nextLvlObj.level}</div>
              <div style="display:flex;flex-direction:column;gap:6px">
                ${(nextLvlObj.itemRequirements || [])
                  .map((req) => {
                    const iid = req.item?.id || '';
                    const need = req.count || 1;
                    const owned = inv[iid] || 0;
                    const price = getPrice(iid, req.item?.lastLowPrice || req.item?.avg24hPrice);
                    const ok = owned >= need;
                    return `
                    <div class="list-row card-alt" data-hd-item="${esc(iid)}">
                      <img src="${itemIconUrl(iid)}" style="width:32px;height:32px;object-fit:contain;background:var(--bg);border-radius:6px" />
                      <div style="flex:1;min-width:0">
                        <div style="font-weight:600">${esc(req.item?.name || iid)}</div>
                        <div class="muted" style="font-size:11.5px">Нужно: ${need} · В схроне: ${owned}</div>
                      </div>
                      <span class="badge ${ok ? 'badge-good' : 'badge-warn'}">${ok ? 'Готово ✓' : `Докупить: ${need - owned}`}</span>
                      <span class="mono" style="min-width:85px;text-align:right;color:var(--accent)">${price > 0 ? fmtRub(price * Math.max(0, need - owned)) : '—'}</span>
                    </div>`;
                  })
                  .join('')}
              </div>`
                : `<div class="card-alt"><strong style="color:var(--good)">✓ Модуль полностью улучшен до максимального уровня!</strong></div>`
            }
          `
              : '<div class="muted">Выберите модуль слева</div>'
          }
        </div>
      </div>`
      }
    </div>
  `;

  const doFetch = async () => {
    setStatus('Загрузка Убежища с tarkov.dev...');
    try {
      const res = await invoke('fetch_hideout');
      hideoutUi.stations = res?.stations || [];
      hideoutUi.crafts = res?.crafts || [];
      showToast(`Убежище загружено: ${hideoutUi.stations.length} модулей, ${hideoutUi.crafts.length} крафтов`);
      setStatus('Убежище обновлено');
      renderHideout(container, store);
    } catch (e) {
      showToast('Ошибка загрузки Убежища: ' + e);
      setStatus('Ошибка загрузки Убежища');
    }
  };

  container.querySelectorAll('[data-htab]').forEach((b) =>
    b.addEventListener('click', () => {
      hideoutUi.tab = b.dataset.htab;
      renderHideout(container, store);
    })
  );

  container.querySelector('#hd-fetch')?.addEventListener('click', doFetch);
  container.querySelector('#hd-fetch-empty')?.addEventListener('click', doFetch);

  const sEl = container.querySelector('#hd-search');
  sEl?.addEventListener('input', (e) => {
    hideoutUi.search = e.target.value;
    renderHideout(container, store);
    const next = container.querySelector('#hd-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });

  container.querySelectorAll('[data-hd-id]').forEach((el) =>
    el.addEventListener('click', () => {
      hideoutUi.selectedStationId = el.dataset.hdId;
      renderHideout(container, store);
    })
  );

  container.querySelectorAll('[data-hd-item]').forEach((el) =>
    el.addEventListener('click', () => {
      if (data.items?.[el.dataset.hdItem]) openItem(el.dataset.hdItem);
    })
  );

  container.querySelector('#hd-lvl-dec')?.addEventListener('click', () => {
    if (!sel) return;
    state.hideoutLevels = state.hideoutLevels || {};
    state.hideoutLevels[sel.id] = Math.max(0, selCurLvl - 1);
    saveState();
    renderHideout(container, store);
  });

  container.querySelector('#hd-lvl-inc')?.addEventListener('click', () => {
    if (!sel) return;
    state.hideoutLevels = state.hideoutLevels || {};
    state.hideoutLevels[sel.id] = Math.min(selMaxLvl, selCurLvl + 1);
    saveState();
    renderHideout(container, store);
  });
}

function renderHideoutCrafts(container, store) {
  const { data, config, fleaRegular, fleaPve } = store;
  const mode = config?.activeProfile === 'pve' ? 'pve' : 'regular';
  const flea = mode === 'pve' ? fleaPve : fleaRegular;
  const getPrice = (iid, fallback = 0) => flea?.items?.[iid]?.last || flea?.items?.[iid]?.average || data.items?.[iid]?.price || fallback || 0;

  const crafts = (hideoutUi.crafts || [])
    .map((c) => {
      const reward = c.rewardItems?.[0];
      if (!reward?.item) return null;
      const rev = getPrice(reward.item.id, reward.item.lastLowPrice || reward.item.avg24hPrice) * (reward.count || 1);
      const cost = (c.requiredItems || []).reduce((acc, r) => {
        if (!r.item) return acc;
        return acc + getPrice(r.item.id, r.item.lastLowPrice || r.item.avg24hPrice) * (r.count || 1);
      }, 0);
      const profit = rev - cost;
      const hours = Math.max(0.05, (c.duration || 3600) / 3600);
      const perHour = profit / hours;
      return { c, reward, rev, cost, profit, perHour, hours };
    })
    .filter(Boolean)
    .filter((x) => {
      if (!hideoutUi.search) return true;
      const s = hideoutUi.search.toLowerCase();
      return x.reward.item.name.toLowerCase().includes(s) || (x.c.station?.name || '').toLowerCase().includes(s);
    })
    .sort((a, b) => b.perHour - a.perHour);

  container.innerHTML = `
    <div class="page-workspace">
      <div class="page-header">
        <div>
          <div class="page-title">Убежище — Прибыльные крафты</div>
          <div class="page-subtitle">Сортировка по чистой прибыли в час (₽/час) на основе цен Барахолки</div>
        </div>
        <div class="header-actions">
          <div class="tabs">
            <button class="tab-btn" data-htab="stations">Модули (${hideoutUi.stations?.length || 0})</button>
            <button class="tab-btn active" data-htab="crafts">Прибыльные крафты (${crafts.length})</button>
          </div>
          <input type="search" data-search id="hc-search" class="input" placeholder="Поиск крафта..." value="${esc(hideoutUi.search)}" style="width:180px" />
          <button class="btn btn-accent" id="hc-fetch">Обновить с tarkov.dev</button>
        </div>
      </div>

      ${
        !crafts.length
          ? `<div class="card"><div class="muted">Крафты не загружены. Нажмите «Обновить с tarkov.dev».</div></div>`
          : `<div class="card" style="flex:1;min-height:0;overflow:auto;padding:0">
               <table style="width:100%;border-collapse:collapse;font-size:12.5px">
                 <thead style="position:sticky;top:0;background:var(--panel-alt);z-index:2;border-bottom:1px solid var(--border)">
                   <tr>
                     <th style="text-align:left;padding:10px 14px">Результат</th>
                     <th style="text-align:left;padding:10px 8px">Станция</th>
                     <th style="text-align:right;padding:10px 8px">Время</th>
                     <th style="text-align:right;padding:10px 8px">Затраты</th>
                     <th style="text-align:right;padding:10px 8px">Выручка</th>
                     <th style="text-align:right;padding:10px 8px">Прибыль</th>
                     <th style="text-align:right;padding:10px 14px">₽ / час</th>
                   </tr>
                 </thead>
                 <tbody>
                   ${crafts
                     .slice(0, 120)
                     .map(
                       ({ c, reward, rev, cost, profit, perHour, hours }) => `
                     <tr style="border-bottom:1px solid var(--border-subtle);cursor:pointer" data-hc-item="${esc(reward.item.id)}">
                       <td style="padding:8px 14px;display:flex;align-items:center;gap:8px">
                         <img src="${itemIconUrl(reward.item.id)}" loading="lazy" style="width:26px;height:26px;object-fit:contain;background:var(--bg);border-radius:4px" />
                         <span style="font-weight:600">${esc(reward.item.shortName || reward.item.name)} ${(reward.count || 1) > 1 ? `×${reward.count}` : ''}</span>
                       </td>
                       <td style="padding:8px" class="muted">${esc(c.station?.name || '')} ур.${c.level}</td>
                       <td style="padding:8px;text-align:right" class="mono muted">${hours.toFixed(1)} ч</td>
                       <td style="padding:8px;text-align:right" class="mono muted">${fmtRub(cost)}</td>
                       <td style="padding:8px;text-align:right" class="mono">${fmtRub(rev)}</td>
                       <td style="padding:8px;text-align:right;font-weight:600;color:${profit >= 0 ? 'var(--good)' : 'var(--bad)'}" class="mono">${profit >= 0 ? '+' : ''}${fmtRub(profit)}</td>
                       <td style="padding:8px 14px;text-align:right;font-weight:700;color:${perHour >= 0 ? 'var(--accent)' : 'var(--bad)'}" class="mono">${fmtRub(perHour)}</td>
                     </tr>`
                     )
                     .join('')}
                 </tbody>
               </table>
             </div>`
      }
    </div>
  `;

  container.querySelectorAll('[data-htab]').forEach((b) =>
    b.addEventListener('click', () => {
      hideoutUi.tab = b.dataset.htab;
      renderHideout(container, store);
    })
  );
  const sEl = container.querySelector('#hc-search');
  sEl?.addEventListener('input', (e) => {
    hideoutUi.search = e.target.value;
    renderHideout(container, store);
    const next = container.querySelector('#hc-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });
  container.querySelector('#hc-fetch')?.addEventListener('click', async () => {
    setStatus('Загрузка крафтов Убежища с tarkov.dev...');
    try {
      const res = await invoke('fetch_hideout');
      hideoutUi.stations = res?.stations || [];
      hideoutUi.crafts = res?.crafts || [];
      showToast(`Загружено крафтов: ${hideoutUi.crafts.length}`);
      setStatus('Убежище обновлено');
      renderHideout(container, store);
    } catch (e) {
      showToast('Ошибка: ' + e);
    }
  });
  container.querySelectorAll('[data-hc-item]').forEach((row) =>
    row.addEventListener('click', () => {
      if (data.items?.[row.dataset.hcItem]) openItem(row.dataset.hcItem);
    })
  );
}
