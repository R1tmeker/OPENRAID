import { esc, fmtRub, itemIconUrl, invoke, showToast, captureScrolls, restoreScrolls } from '../api.js';
import { openQuest, setStatus, saveRaidPrep, saveState } from '../app.js';

let itemFilter = {
  tab: 'market', // market | ammo
  ammoCaliber: '',
  search: '',
  sort: 'price_desc', // name | price_desc | price_asc | slot_desc
  kappaOnly: false,
  questOnly: false,
  activeQuestOnly: false,
  inStashOnly: false,
  priceMode: 'regular', // regular | pve | base
};

export function revealCatalogItem(profile) {
  itemFilter.tab = 'market';
  itemFilter.priceMode = profile === 'spt' ? 'base' : profile === 'pve' ? 'pve' : 'regular';
}

export function renderItems(container, store) {
  const savedScrolls = captureScrolls(container);
  if (itemFilter.tab === 'ammo') {
    return renderAmmoChart(container, store);
  }
  const { data, state, config, raidPrep, fleaRegular, fleaPve } = store;
  const activeFlea = itemFilter.priceMode === 'pve' ? fleaPve : fleaRegular;
  const updated = new Date(activeFlea?.fetchedUtc || '');
  const updatedStr = itemFilter.priceMode !== 'base' && Number.isFinite(updated.getTime())
    ? updated.toLocaleString('ru-RU', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' })
    : '';
  const activeMode = config?.activeProfile || 'pvp';
  const inv = raidPrep?.inventoryByMode?.[activeMode] || {};
  const activeQuestIds = new Set(
    data.quests
      .filter((q) => {
        const st = state?.questState?.[q.id] || 0;
        return st === 1 || st === 3;
      })
      .map((q) => q.id)
  );

  const getPriceInfo = (item) => {
    if (itemFilter.priceMode === 'regular' && fleaRegular?.items?.[item.id]) {
      const fp = fleaRegular.items[item.id];
      return { price: fp.last || fp.average || item.price, avg: fp.average, w: fp.width || 1, h: fp.height || 1 };
    }
    if (itemFilter.priceMode === 'pve' && fleaPve?.items?.[item.id]) {
      const fp = fleaPve.items[item.id];
      return { price: fp.last || fp.average || item.price, avg: fp.average, w: fp.width || 1, h: fp.height || 1 };
    }
    const pr = data.itemProps?.[item.id];
    return { price: item.price || 0, avg: 0, w: pr?.width || 1, h: pr?.height || 1 };
  };

  let stashTotalItems = 0;
  let stashTotalValue = 0;
  for (const [iid, qty] of Object.entries(inv)) {
    if (qty > 0 && data.items?.[iid]) {
      stashTotalItems += qty;
      stashTotalValue += qty * getPriceInfo(data.items[iid]).price;
    }
  }

  let list = Object.values(data.items || {}).filter((it) => {
    if (itemFilter.kappaOnly && !it.kappa) return false;
    if (itemFilter.questOnly && (!it.questIds || !it.questIds.length)) return false;
    if (itemFilter.activeQuestOnly && !(it.questIds || []).some((qid) => activeQuestIds.has(qid))) return false;
    if (itemFilter.inStashOnly && !(inv[it.id] > 0)) return false;
    if (itemFilter.search) {
      const s = itemFilter.search.toLowerCase();
      if (!it.name.toLowerCase().includes(s) && !(it.shortName || '').toLowerCase().includes(s)) return false;
    }
    return true;
  });

  list.sort((a, b) => {
    if (itemFilter.sort === 'name') return a.name.localeCompare(b.name, 'ru');
    const pa = getPriceInfo(a);
    const pb = getPriceInfo(b);
    if (itemFilter.sort === 'price_desc') return pb.price - pa.price;
    if (itemFilter.sort === 'price_asc') return pa.price - pb.price;
    if (itemFilter.sort === 'slot_desc') {
      const sa = pa.price / Math.max(1, pa.w * pa.h);
      const sb = pb.price / Math.max(1, pb.w * pb.h);
      return sb - sa;
    }
    return 0;
  });

  const shown = list.slice(0, 250);
  if (!store.selectedItemId || !data.items[store.selectedItemId]) {
    store.selectedItemId = shown[0]?.id || null;
  }
  const sel = store.selectedItemId ? data.items[store.selectedItemId] : null;
  const selPrice = sel ? getPriceInfo(sel) : null;
  const selProps = sel ? data.itemProps?.[sel.id] : null;
  const selWeight = sel ? data.itemWeights?.[sel.id] : null;

  container.innerHTML = `
    <div class="page-workspace">
      <div class="page-header">
        <div>
          <div class="page-title">Предметы и Барахолка</div>
          <div class="page-subtitle">Цены, стоимость за ячейку, таблица патронов и участие в квестах ${updatedStr ? `· Обновлено в ${updatedStr}` : ''}</div>
        </div>
        <div class="header-actions">
          <div class="tabs">
            <button class="tab-btn active" data-itab="market">Предметы</button>
            <button class="tab-btn" data-itab="ammo">Таблица патронов</button>
          </div>
          <div class="tabs">
            <button class="tab-btn ${itemFilter.priceMode === 'regular' ? 'active' : ''}" data-pmode="regular">PvP</button>
            <button class="tab-btn ${itemFilter.priceMode === 'pve' ? 'active' : ''}" data-pmode="pve">PvE</button>
            <button class="tab-btn ${itemFilter.priceMode === 'base' ? 'active' : ''}" data-pmode="base">SPT</button>
          </div>
          <button class="btn btn-accent" id="it-refresh-flea">Обновить цены</button>
        </div>
      </div>

      <div class="header-actions">
        <input type="search" data-search class="input" id="it-search" placeholder="Поиск предмета..." value="${esc(itemFilter.search)}" style="width:240px;min-width:160px;flex:0 1 240px" />
        <select class="select" id="it-sort">
          <option value="price_desc" ${itemFilter.sort === 'price_desc' ? 'selected' : ''}>Сначала дорогие</option>
          <option value="price_asc" ${itemFilter.sort === 'price_asc' ? 'selected' : ''}>Сначала дешёвые</option>
          <option value="slot_desc" ${itemFilter.sort === 'slot_desc' ? 'selected' : ''}>Цена за ячейку</option>
          <option value="name" ${itemFilter.sort === 'name' ? 'selected' : ''}>По названию</option>
        </select>
        <button class="chip ${itemFilter.kappaOnly ? 'active' : ''}" id="it-kappa">★ Каппа</button>
        <button class="chip ${itemFilter.questOnly ? 'active' : ''}" id="it-quest-only">Квестовые</button>
        <button class="chip ${itemFilter.activeQuestOnly ? 'active' : ''}" id="it-active-q">Мои активные</button>
        <button class="chip ${itemFilter.inStashOnly ? 'active' : ''}" id="it-in-stash">В схроне (${Object.values(inv).filter((v) => v > 0).length})</button>
        <span class="muted" style="margin-left:auto">
          ${stashTotalItems > 0 ? `<span class="badge badge-good" style="margin-right:6px">Схрон: ${stashTotalItems} шт · ${fmtRub(stashTotalValue)}</span>` : ''}
          Показано ${shown.length} из ${list.length}
        </span>
      </div>

      <div class="split-pane">
        <div class="list-pane">
          <div class="list-scroll">
            ${shown
              .map((it) => {
                const pi = getPriceInfo(it);
                const isSel = it.id === store.selectedItemId;
                const qty = inv[it.id] || 0;
                return `
                <div class="list-row ${isSel ? 'selected' : ''}" data-iid="${esc(it.id)}">
                  <img src="${itemIconUrl(it.id)}" loading="lazy" style="width:36px;height:36px;border-radius:6px;background:var(--bg);object-fit:contain;flex-shrink:0" onerror="this.style.opacity=0.2" />
                  <div style="min-width:0;flex:1">
                    <div style="font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;display:flex;align-items:center;gap:5px">
                      <span>${it.kappa ? '<span style="color:var(--warn)">★ </span>' : ''}${esc(it.shortName || it.name)}</span>
                      ${qty > 0 ? `<span class="badge badge-good" style="font-size:10px;padding:1px 5px">×${qty}</span>` : ''}
                    </div>
                    <div class="muted" style="font-size:11.5px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(it.name)}</div>
                  </div>
                  <div style="text-align:right;flex-shrink:0">
                    <div class="mono" style="font-weight:600;color:var(--accent)">${fmtRub(qty > 0 && itemFilter.inStashOnly ? pi.price * qty : pi.price)}</div>
                    <div class="mono muted" style="font-size:10.5px">${qty > 0 && itemFilter.inStashOnly ? `${fmtRub(pi.price)}/шт` : `${fmtRub(pi.price / Math.max(1, pi.w * pi.h))}/сл`}</div>
                  </div>
                </div>`;
              })
              .join('')}
          </div>
        </div>

        <div class="detail-pane">
          ${
            sel
              ? `
            <div style="display:flex;align-items:center;justify-content:space-between;gap:16px;margin-bottom:16px;flex-wrap:wrap">
              <div style="display:flex;align-items:center;gap:16px;min-width:0;flex:1">
                <img src="${itemIconUrl(sel.id)}" style="width:76px;height:76px;border-radius:10px;background:var(--bg);border:1px solid var(--border);object-fit:contain;padding:6px;flex-shrink:0" />
                <div style="min-width:0">
                  <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap">
                    <h2 style="font-size:20px;font-weight:700">${esc(sel.name)}</h2>
                    ${sel.kappa ? '<span class="badge badge-warn">★ Каппа</span>' : ''}
                  </div>
                  <div class="muted" style="margin-top:2px">Короткое: <strong>${esc(sel.shortName)}</strong> · ID: <span class="mono">${esc(sel.id)}</span></div>
                </div>
              </div>
              <div class="header-actions">
                <button class="btn btn-sm" id="it-copy-name" title="Скопировать для поиска на Барахолке">Копировать</button>
                <div class="card-alt" style="display:flex;align-items:center;gap:6px;padding:4px 8px">
                  <span class="muted" style="font-size:11.5px">В схроне:</span>
                  <button class="btn btn-sm" id="it-stash-dec">−</button>
                  <strong class="mono" style="min-width:20px;text-align:center">${inv[sel.id] || 0}</strong>
                  <button class="btn btn-sm" id="it-stash-inc">+</button>
                </div>
              </div>
            </div>

            <div class="stats-grid-4" style="margin-bottom:16px">
              <div class="stat-card">
                <div class="stat-value" style="font-size:18px">${fmtRub(selPrice.price)}</div>
                <div class="stat-label">Текущая цена</div>
              </div>
              <div class="stat-card">
                <div class="stat-value" style="font-size:18px">${selPrice.avg ? fmtRub(selPrice.avg) : '—'}</div>
                <div class="stat-label">Средняя за 24ч</div>
              </div>
              <div class="stat-card">
                <div class="stat-value" style="font-size:18px">${fmtRub(selPrice.price / Math.max(1, selPrice.w * selPrice.h))}</div>
                <div class="stat-label">За ячейку (${selPrice.w}×${selPrice.h})</div>
              </div>
              <div class="stat-card">
                <div class="stat-value" style="font-size:18px">${selWeight != null ? selWeight.toFixed(2) + ' кг' : '—'}</div>
                <div class="stat-label">Вес</div>
              </div>
            </div>

            ${
              (() => {
                let futureNeed = 0;
                for (const qid of sel.questIds || []) {
                  if ((state?.questState?.[qid] || 0) === 2) continue;
                  const q = data.quests.find((x) => x.id === qid);
                  const itObj = q?.items?.find((x) => x.itemId === sel.id);
                  futureNeed += itObj?.count || 1;
                }
                return futureNeed > 0
                  ? `<div class="card-alt" style="margin-bottom:12px;border-color:color-mix(in srgb, var(--warn) 50%, var(--border));display:flex;justify-content:space-between;align-items:center">
                       <span style="color:var(--warn);font-weight:600">⚠ Не продавайте — нужен для невыполненных квестов</span>
                       <span class="badge badge-warn">Нужно: ${futureNeed} шт.</span>
                     </div>`
                  : '';
              })()
            }
            ${
              (inv[sel.id] || 0) > 0
                ? `<div class="card-alt" style="margin-bottom:14px;display:flex;justify-content:space-between;align-items:center;border-color:color-mix(in srgb, var(--good) 45%, var(--border))">
                     <span>В вашем схроне: <strong>${inv[sel.id]} шт.</strong></span>
                     <strong class="mono" style="color:var(--good);font-size:15px">${fmtRub(selPrice.price * inv[sel.id])}</strong>
                   </div>`
                : ''
            }
            ${
              selProps && (selProps.armorClass > 0 || selProps.caliber || selProps.penetration > 0 || selProps.damage > 0)
                ? `<div class="card-alt" style="margin-bottom:16px;display:flex;gap:16px;flex-wrap:wrap">
                     ${selProps.armorClass > 0 ? `<span>Класс брони: <strong>${selProps.armorClass}</strong></span>` : ''}
                     ${selProps.caliber ? `<span>Калибр: <strong>${esc(selProps.caliber)}</strong></span>` : ''}
                     ${selProps.penetration > 0 ? `<span>Пробитие: <strong>${selProps.penetration}</strong></span>` : ''}
                     ${selProps.damage > 0 ? `<span>Урон: <strong>${selProps.damage}</strong></span>` : ''}
                   </div>`
                : ''
            }

            <div style="font-weight:700;margin-bottom:8px">Используется в квестах (${sel.questIds?.length || 0})</div>
            <div style="display:flex;flex-direction:column;gap:6px;margin-bottom:14px">
              ${
                sel.questIds?.length
                  ? sel.questIds
                      .map((qid) => {
                        const q = data.quests.find((x) => x.id === qid);
                        return `<div class="list-row card-alt" data-jump-q="${esc(qid)}">
                          <span style="font-weight:600">${esc(q ? q.name : qid)}</span>
                          <span class="muted" style="margin-left:auto">${esc(q ? q.trader : '')}</span>
                        </div>`;
                      })
                      .join('')
                  : '<div class="muted">Не требуется напрямую в заданиях</div>'
              }
            </div>
            ${(() => {
              const stations = store.hideout?.stations || [];
              const lvls = state?.hideoutLevels || {};
              const hReqs = [];
              for (const st of stations) {
                const cur = lvls[st.id] || 0;
                for (const lv of st.levels || []) {
                  if (lv.level <= cur) continue;
                  for (const req of lv.itemRequirements || []) {
                    if (req.item?.id === sel.id) {
                      hReqs.push({ name: st.name, level: lv.level, count: req.count || 1 });
                    }
                  }
                }
              }
              if (!hReqs.length) return '';
              return `
                <div style="font-weight:700;margin-bottom:8px">Нужен для Убежища (${hReqs.length})</div>
                <div style="display:flex;flex-direction:column;gap:6px">
                  ${hReqs
                    .map(
                      (hr) => `
                    <div class="list-row card-alt" style="justify-content:space-between">
                      <span style="font-weight:600">${esc(hr.name)} (ур. ${hr.level})</span>
                      <span class="badge badge-accent">×${hr.count}</span>
                    </div>`
                    )
                    .join('')}
                </div>`;
            })()}
          `
              : '<div class="muted">Выберите предмет из списка</div>'
          }
        </div>
      </div>
    </div>
  `;

  container.querySelectorAll('[data-itab]').forEach((b) =>
    b.addEventListener('click', () => {
      itemFilter.tab = b.dataset.itab;
      renderItems(container, store);
    })
  );

  container.querySelectorAll('[data-pmode]').forEach((b) =>
    b.addEventListener('click', () => {
      itemFilter.priceMode = b.dataset.pmode;
      renderItems(container, store);
    })
  );
  container.querySelector('#it-refresh-flea')?.addEventListener('click', async () => {
    const mode = itemFilter.priceMode === 'pve' ? 'pve' : 'regular';
    setStatus('Загрузка цен Барахолки с tarkov.dev...');
    try {
      const payload = await invoke('fetch_flea_prices', { mode });
      if (mode === 'pve') store.fleaPve = payload;
      else store.fleaRegular = payload;
      showToast(`Цены обновлены (${Object.keys(payload.items).length} предметов)`);
      setStatus('Цены Барахолки обновлены');
      renderItems(container, store);
    } catch (e) {
      showToast('Ошибка загрузки цен: ' + e);
      setStatus('Ошибка загрузки цен');
    }
  });

  const searchEl = container.querySelector('#it-search');
  searchEl?.addEventListener('input', (e) => {
    itemFilter.search = e.target.value;
    renderItems(container, store);
    const next = container.querySelector('#it-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });
  container.querySelector('#it-sort')?.addEventListener('change', (e) => {
    itemFilter.sort = e.target.value;
    renderItems(container, store);
  });
  container.querySelector('#it-kappa')?.addEventListener('click', () => {
    itemFilter.kappaOnly = !itemFilter.kappaOnly;
    renderItems(container, store);
  });
  container.querySelector('#it-quest-only')?.addEventListener('click', () => {
    itemFilter.questOnly = !itemFilter.questOnly;
    renderItems(container, store);
  });
  container.querySelector('#it-active-q')?.addEventListener('click', () => {
    itemFilter.activeQuestOnly = !itemFilter.activeQuestOnly;
    renderItems(container, store);
  });
  container.querySelector('#it-in-stash')?.addEventListener('click', () => {
    itemFilter.inStashOnly = !itemFilter.inStashOnly;
    renderItems(container, store);
  });
  container.querySelector('#it-copy-name')?.addEventListener('click', async () => {
    if (!sel) return;
    const text = sel.shortName || sel.name;
    try {
      await navigator.clipboard.writeText(text);
      showToast(`Скопировано: ${text}`);
    } catch {
      showToast(text);
    }
  });
  container.querySelector('#it-stash-inc')?.addEventListener('click', () => {
    if (!sel) return;
    raidPrep.inventoryByMode[activeMode] = raidPrep.inventoryByMode[activeMode] || {};
    raidPrep.inventoryByMode[activeMode][sel.id] = (raidPrep.inventoryByMode[activeMode][sel.id] || 0) + 1;
    saveRaidPrep();
    renderItems(container, store);
  });
  container.querySelector('#it-stash-dec')?.addEventListener('click', () => {
    if (!sel) return;
    raidPrep.inventoryByMode[activeMode] = raidPrep.inventoryByMode[activeMode] || {};
    const nv = Math.max(0, (raidPrep.inventoryByMode[activeMode][sel.id] || 0) - 1);
    raidPrep.inventoryByMode[activeMode][sel.id] = nv;
    saveRaidPrep();
    renderItems(container, store);
  });
  container.querySelectorAll('[data-iid]').forEach((el) =>
    el.addEventListener('click', () => {
      store.selectedItemId = el.dataset.iid;
      renderItems(container, store);
    })
  );
  container.querySelectorAll('[data-jump-q]').forEach((el) =>
    el.addEventListener('click', () => openQuest(el.dataset.jumpQ))
  );
  restoreScrolls(container, savedScrolls);
}

function renderAmmoChart(container, store) {
  const { data, fleaRegular, fleaPve } = store;
  const ammoList = [];
  const calibersSet = new Set();

  for (const [id, pr] of Object.entries(data.itemProps || {})) {
    if (!pr.caliber || (pr.damage <= 0 && pr.penetration <= 0)) continue;
    const it = data.items?.[id];
    if (!it) continue;
    calibersSet.add(pr.caliber);
    const flea = itemFilter.priceMode === 'pve' ? fleaPve : fleaRegular;
    const price = itemFilter.priceMode === 'base' ? it.price || 0 : flea?.items?.[id]?.last || flea?.items?.[id]?.average || it.price || 0;
    ammoList.push({ id, it, pr, price });
  }

  const calibers = Array.from(calibersSet).sort();
  const filtered = ammoList
    .filter((a) => {
      if (itemFilter.ammoCaliber && a.pr.caliber !== itemFilter.ammoCaliber) return false;
      if (itemFilter.search) {
        const s = itemFilter.search.toLowerCase();
        if (!a.it.name.toLowerCase().includes(s) && !(a.it.shortName || '').toLowerCase().includes(s) && !a.pr.caliber.toLowerCase().includes(s)) return false;
      }
      return true;
    })
    .sort((a, b) => b.pr.penetration - a.pr.penetration || b.pr.damage - a.pr.damage);

  const penBadge = (pen, armorClass) => {
    const threshold = armorClass * 10;
    if (pen >= threshold) return `<span class="badge badge-good" style="min-width:26px;justify-content:center">✓</span>`;
    if (pen >= threshold - 8) return `<span class="badge badge-warn" style="min-width:26px;justify-content:center">~</span>`;
    return `<span class="badge" style="min-width:26px;justify-content:center;opacity:0.45">×</span>`;
  };

  container.innerHTML = `
    <div class="page-workspace">
      <div class="page-header">
        <div>
          <div class="page-title">Таблица патронов (Ammo Chart)</div>
          <div class="page-subtitle">Сравнение пробития 1–6 классов брони, урона и стоимости выстрела</div>
        </div>
        <div class="header-actions">
          <div class="tabs">
            <button class="tab-btn" data-itab="market">Предметы</button>
            <button class="tab-btn active" data-itab="ammo">Таблица патронов (${ammoList.length})</button>
          </div>
          <input type="search" data-search id="am-search" class="input" placeholder="Поиск патрона..." value="${esc(itemFilter.search)}" style="width:180px" />
          <select class="select" id="am-caliber">
            <option value="">Все калибры</option>
            ${calibers.map((c) => `<option value="${esc(c)}" ${itemFilter.ammoCaliber === c ? 'selected' : ''}>${esc(c)}</option>`).join('')}
          </select>
        </div>
      </div>

      <div class="card" style="flex:1;min-height:0;overflow:auto;padding:0">
        <table style="width:100%;border-collapse:collapse;font-size:12.5px">
          <thead style="position:sticky;top:0;background:var(--panel-alt);z-index:2;border-bottom:1px solid var(--border)">
            <tr>
              <th style="text-align:left;padding:10px 14px">Патрон</th>
              <th style="text-align:left;padding:10px 8px">Калибр</th>
              <th style="text-align:right;padding:10px 8px">Урон</th>
              <th style="text-align:right;padding:10px 8px">Пробитие</th>
              <th style="text-align:center;padding:10px 4px">Кл.1</th>
              <th style="text-align:center;padding:10px 4px">Кл.2</th>
              <th style="text-align:center;padding:10px 4px">Кл.3</th>
              <th style="text-align:center;padding:10px 4px">Кл.4</th>
              <th style="text-align:center;padding:10px 4px">Кл.5</th>
              <th style="text-align:center;padding:10px 4px">Кл.6</th>
              <th style="text-align:right;padding:10px 14px">Цена</th>
            </tr>
          </thead>
          <tbody>
            ${filtered
              .slice(0, 150)
              .map(
                (a) => `
              <tr style="border-bottom:1px solid var(--border-subtle);cursor:pointer" data-am-item="${esc(a.id)}">
                <td style="padding:8px 14px;display:flex;align-items:center;gap:8px">
                  <img src="${itemIconUrl(a.id)}" loading="lazy" style="width:24px;height:24px;object-fit:contain;background:var(--bg);border-radius:4px" />
                  <span style="font-weight:600">${esc(a.it.shortName || a.it.name)}</span>
                </td>
                <td style="padding:8px" class="muted">${esc(a.pr.caliber)}</td>
                <td style="padding:8px;text-align:right" class="mono">${a.pr.damage}</td>
                <td style="padding:8px;text-align:right;font-weight:700;color:var(--accent)" class="mono">${a.pr.penetration}</td>
                <td style="padding:6px 4px;text-align:center">${penBadge(a.pr.penetration, 1)}</td>
                <td style="padding:6px 4px;text-align:center">${penBadge(a.pr.penetration, 2)}</td>
                <td style="padding:6px 4px;text-align:center">${penBadge(a.pr.penetration, 3)}</td>
                <td style="padding:6px 4px;text-align:center">${penBadge(a.pr.penetration, 4)}</td>
                <td style="padding:6px 4px;text-align:center">${penBadge(a.pr.penetration, 5)}</td>
                <td style="padding:6px 4px;text-align:center">${penBadge(a.pr.penetration, 6)}</td>
                <td style="padding:8px 14px;text-align:right" class="mono">${a.price > 0 ? fmtRub(a.price) : '—'}</td>
              </tr>`
              )
              .join('')}
          </tbody>
        </table>
      </div>
    </div>
  `;

  container.querySelectorAll('[data-itab]').forEach((b) =>
    b.addEventListener('click', () => {
      itemFilter.tab = b.dataset.itab;
      renderItems(container, store);
    })
  );
  const sEl = container.querySelector('#am-search');
  sEl?.addEventListener('input', (e) => {
    itemFilter.search = e.target.value;
    renderItems(container, store);
    const next = container.querySelector('#am-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });
  container.querySelector('#am-caliber')?.addEventListener('change', (e) => {
    itemFilter.ammoCaliber = e.target.value;
    renderItems(container, store);
  });
  container.querySelectorAll('[data-am-item]').forEach((row) =>
    row.addEventListener('click', () => {
      itemFilter.tab = 'market';
      store.selectedItemId = row.dataset.amItem;
      renderItems(container, store);
    })
  );
}
