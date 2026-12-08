import { esc, questThumbUrl, itemIconUrl, mapThumbUrl, dataUrl, invoke, showToast, applyLogSyncResult, captureScrolls, restoreScrolls } from '../api.js';
import { openMap, openQuest, openItemQuick, navigate, saveState, saveRaidPrep, setStatus } from '../app.js';

import { exitKey, getRaidPlan, setPlanMap, setPlanPrepared, setPlanQuest } from '../raid-plan.js';

import { bindCargoControls, cargoItemButton, renderCargoObjectives, renderCargoTabs } from '../raid-cargo.js';
import { rankRaidMaps, readinessMode } from '../raid-readiness.js';
import { mapDisplayName } from '../raidos/display.js';

const readinessStatus = {
  ready: ['По схрону без препятствий', 'badge-good'],
  missing: ['Не хватает', 'badge-warn'],
  check: ['Нужно проверить', 'badge-accent'],
};

function renderReadiness(store, maps) {
  const { data } = store;
  return `
    <section class="card raid-readiness" aria-labelledby="ov-readiness-title">
      <div class="raid-readiness-head">
        <div><h2 id="ov-readiness-title">Что закрыть за рейд</h2>
          <div class="muted">Активные цели по локациям · ${readinessMode(store).toUpperCase()}. Это оценка по известным требованиям, без гарантии прохождения.</div>
        </div>
      </div>
      ${maps.length ? `<div class="raid-readiness-grid">${maps.map(({ mapKey, counts, objectives }) => `
        <article class="card-alt raid-readiness-map">
          <div class="raid-readiness-map-name">
            <img src="${mapThumbUrl(mapKey)}" alt="" loading="lazy" onerror="this.hidden=true" />
            <strong>${esc(mapDisplayName(data, mapKey))}</strong>
            <span class="badge">${objectives.length} · всего целей</span>
          </div>
          <div class="raid-readiness-counts">
            ${Object.entries(readinessStatus).filter(([id]) => counts[id] > 0).map(([id, [label, css]]) =>
              `<span class="badge ${css}">${counts[id]} · ${label}</span>`).join('')}
          </div>
          <details data-ov-ready-details="${esc(mapKey)}" ${store.readinessDetails?.has(mapKey) ? 'open' : ''}>
            <summary>Показать цели и требования</summary>
            <ul>${objectives.map((obj) => `<li>
              <strong>${esc(obj.text || obj.questName)}${obj.remaining > 1 ? ` ×${obj.remaining}` : ''}</strong>
              <small class="muted">${esc(obj.questName)} · ${readinessStatus[obj.status][0]}</small>
              ${obj.needed.map(({id, amount, available}) => `<small class="muted">${esc(data.items?.[id]?.name || id)}: ${available === null ? `наличие не указано (нужно ×${amount})` : `нужно ещё ×${amount - available}`}</small>`).join('')}
              ${obj.checkConditions ? '<small class="muted">Уточни условия или расходники в описании задания.</small>' : ''}
            </li>`).join('')}</ul>
          </details>
          <div class="raid-readiness-actions">
            <button type="button" class="btn btn-sm" data-ov-ready-map="${esc(mapKey)}">К плану рейда</button>
            ${objectives.some((obj) => obj.needed.length) ? `<button type="button" class="btn btn-sm" data-ov-ready-stash="${esc(mapKey)}">Отметить схрон</button>` : ''}
          </div>
        </article>`).join('')}</div>` : '<p class="raid-readiness-empty muted">Для текущего режима нет незавершённых активных целей, привязанных к локациям.</p>'}
    </section>`;
}


function renderNextRaid(store, plan, counts) {
  const { data, state } = store;
  const { mapKey, quests, candidates, items, lootStages, exit, exitCondition } = plan;
  const stage = store.raidCargoStage || 'carry';
  const active = candidates.filter((q) => state.questState?.[q.id] === 1);
  const selectedIds = new Set(plan.selectedIds);
  const choices = candidates.filter((q) => state.questState?.[q.id] === 1 || selectedIds.has(q.id));
  const pending = items.filter((row) => row.missing > 0 && !row.prepared).length;
  const packed = items.filter((row) => row.prepared).length;
  const priority = Object.entries(counts).filter(([, count]) => count > 0).sort((a, b) => b[1] - a[1]).slice(0, 4);
  return `
    <section class="next-raid card" aria-labelledby="ov-plan-title">
      <div class="next-raid-hero">
        <img src="${mapThumbUrl(mapKey)}" alt="" class="next-raid-art" onerror="this.hidden=true" />
        <div class="next-raid-heading">
          <span class="badge badge-accent">План рейда</span>
          <h2 id="ov-plan-title">Следующий рейд</h2>
          <div class="muted">Выбери цели, подготовься и открой этот же план на карте.</div>
        </div>
        <div class="next-raid-actions">
          <button type="button" class="btn btn-accent" id="ov-open-hero-map">Открыть маршрут</button>
          <button type="button" class="btn" id="ov-open-prep">Подготовка</button>
        </div>
      </div>
      <div class="next-raid-controls">
        <label><span>Локация</span>
          <select class="select" id="ov-plan-map">
            ${(data.mapOrder || []).map((key) => `<option value="${esc(key)}" ${key === mapKey ? 'selected' : ''}>${esc(mapDisplayName(data, key))}${counts[key] ? ` · ${counts[key]}` : ''}</option>`).join('')}
          </select>
        </label>
        <label><span>Выход</span>
          <select class="select" id="ov-plan-exit">
            <option value="">Не выбран</option>
            ${(data.extracts?.[mapKey] || []).map((x) => `<option value="${esc(exitKey(x))}" ${x === exit ? 'selected' : ''}>${esc(x.name)} (${esc(x.faction)})</option>`).join('')}
          </select>
        </label>
      </div>
      ${priority.length ? `<div class="next-raid-priorities" aria-label="Приоритетные карты">
        <span class="muted">Приоритетные карты</span>
        ${priority.map(([key, count]) => `<button type="button" class="chip ${key === mapKey ? 'active' : ''}" aria-pressed="${key === mapKey}" data-ov-map="${esc(key)}">${esc(mapDisplayName(data, key))} <strong>${count}</strong></button>`).join('')}
      </div>` : ''}
      <div class="next-raid-body">
        <div class="next-raid-panel">
          <div class="next-raid-panel-head">
            <div><h3>Цели на карте</h3><span class="muted">В плане: ${quests.length}</span></div>
            ${active.length || quests.length ? `<div class="next-raid-toggles">
              ${active.length ? '<button type="button" class="btn btn-sm" id="ov-plan-all">Все активные</button>' : ''}
              <button type="button" class="btn btn-sm" id="ov-plan-none" ${quests.length ? '' : 'disabled'}>Снять выбор</button>
            </div>` : ''}
          </div>
          <div class="next-raid-list">
            ${choices.length ? choices.map((q) => `
              <div class="next-raid-row">
                <label><input type="checkbox" data-ov-plan-quest="${esc(q.id)}" ${selectedIds.has(q.id) ? 'checked' : ''} />
                  <span><strong>${esc(q.name)}</strong><small>${esc(q.trader)}${state.questState?.[q.id] === 1 ? '' : ' · Не взят в игре'}</small></span>
                </label>
                <button type="button" class="btn btn-sm" data-ov-quest-info="${esc(q.id)}" title="Открыть задание">Детали</button>
              </div>`).join('') : '<p class="next-raid-empty muted">На этой карте нет активных заданий. Можно выбрать другую карту или открыть маршрут только до выхода.</p>'}
          </div>
        </div>
        <div class="next-raid-panel">
          <div class="next-raid-panel-head">
            <div><h3>Предметы рейда</h3><span class="muted">${stage === 'carry' ? `Собрано ${packed} из ${items.length}` : 'По незавершённым целям плана'}</span></div>
            ${stage === 'carry' && pending ? `<span class="badge badge-warn">Не хватает: ${pending}</span>` : ''}
          </div>
          ${renderCargoTabs(items.length, lootStages, stage)}
          <div class="next-raid-list cargo-carry-list">
            ${stage !== 'carry' ? renderCargoObjectives(lootStages[stage], data, stage) : items.length ? items.map((item) => `
              <div class="next-raid-row">
                <label><input type="checkbox" data-ov-plan-prepared="${esc(item.storageKey)}" ${item.prepared ? 'checked' : ''} />
                  <img src="${itemIconUrl(item.itemId)}" alt="" loading="lazy" onerror="this.hidden=true" />
                  <span><strong>${esc(data.items?.[item.itemId]?.name || item.itemId)}</strong><small>${esc(item.quests.join(' · '))}</small></span>
                </label>
                <div class="next-raid-quantity"><span class="badge ${item.estimated ? 'badge-warn' : 'badge-accent'}">${item.estimated ? '≈ ' : ''}×${item.count}</span>
                <small class="muted">${item.prepared ? 'Собрано' : item.missing === null ? 'Наличие неизвестно' : item.missing > 0 ? `Не хватает ×${item.missing}` : 'Есть в схроне'}</small>${cargoItemButton(item.itemId, data, { compact: true })}</div>
              </div>`).join('') : '<p class="next-raid-empty muted">Для выбранных целей в базе нет ключей или предметов для установки.</p>'}
          </div>
          ${exitCondition ? `<div class="next-raid-exit"><strong>Условие выхода</strong><span>${esc(exitCondition.text)}</span></div>` : ''}
        </div>
      </div>
    </section>`;
}

export function renderOverview(container, store) {
  const { data, config, state } = store;
  const scroll = captureScrolls(container, ['.page-scroll', '.next-raid-panel:first-child .next-raid-list', '.next-raid-panel:last-child .next-raid-list']);
  const activeQuests = data.quests.filter((q) => {
    const st = state.questState?.[q.id] || 0;
    return st === 1 || st === 3;
  });

  // Count active quests per map
  const mapCounts = {};
  for (const q of activeQuests) {
    if (state.questState?.[q.id] !== 1) continue;
    const related = new Set([q.mapKey, ...(q.objectives || []).flatMap((o) => o.mapKeys || [])]);
    for (const mk of related) {
      if ((data.mapOrder || []).includes(mk)) mapCounts[mk] = (mapCounts[mk] || 0) + 1;
    }
  }

  const plan = getRaidPlan(store);
  const readiness = rankRaidMaps(store);

  const kappaTotal = data.kappaItems.length || 39;
  const kappaDone = data.kappaItems.filter((k) => state.kappa?.[k.id]).length;
  const readyQuests = activeQuests.filter((q) => (state.questState?.[q.id] || 0) === 3);

  // Trader progress summary
  const traderStats = new Map();
  for (const q of data.quests) {
    if (!q.trader) continue;
    const rec = traderStats.get(q.trader) || { total: 0, done: 0, active: 0 };
    rec.total++;
    const st = state.questState?.[q.id] || 0;
    if (st === 2) rec.done++;
    else if (st === 1 || st === 3) rec.active++;
    traderStats.set(q.trader, rec);
  }

  container.innerHTML = `
    <div class="page-scroll">
      <div class="page-header">
        <div>
          <div class="page-title">Обзор рейда</div>
          <div class="page-subtitle">Сводка активных заданий, приоритетных локаций и необходимого снаряжения</div>
        </div>
        <div class="header-actions">
          <button class="btn" id="ov-sync-logs">Синхронизировать логи</button>
          <button class="btn" id="ov-refresh-flea">Обновить цены</button>
          <button class="btn" id="ov-all-quests">Все квесты</button>
        </div>
      </div>

      ${renderNextRaid(store, plan, mapCounts)}
      ${renderReadiness(store, readiness)}

      <div class="stats-grid-4">
        <div class="stat-card">
          <div class="stat-value">${activeQuests.length}</div>
          <div class="stat-label">Активных заданий</div>
          ${readyQuests.length ? `<div class="badge badge-good" style="margin-top:6px">Готово к сдаче: ${readyQuests.length}</div>` : ''}
        </div>
        <div class="stat-card">
          <div class="stat-value">${Object.keys(mapCounts).length}</div>
          <div class="stat-label">Локаций с квестами</div>
        </div>
        <div class="stat-card">
          <div class="stat-value">${kappaDone} / ${kappaTotal}</div>
          <div class="stat-label">Предметов Каппы</div>
          <div class="progress-track" style="height:4px;margin-top:8px">
            <div class="progress-fill" style="width:${Math.round((kappaDone / Math.max(1, kappaTotal)) * 100)}%"></div>
          </div>
        </div>
        <div class="stat-card">
          <div class="stat-value">${Object.keys(data.items).length}</div>
          <div class="stat-label">Предметов в базе</div>
        </div>
      </div>

      <div class="card">
        <div class="card-title">Прогресс по торговцам</div>
        <div class="card-sub" style="margin-bottom:12px">Выполненные и активные задания по каждому торговцу</div>
        <div class="cards-grid" style="grid-template-columns:repeat(auto-fill, minmax(195px, 1fr))">
          ${Array.from(traderStats.entries())
            .map(([tr, st]) => {
              const pct = st.total ? Math.round((st.done / st.total) * 100) : 0;
              const img = data.traders?.[tr] ? dataUrl(`img/traders/${data.traders[tr]}`) : dataUrl('img/traders/59b91ca086f77469a81232e4.png');
              return `
              <div class="card-alt card-interactive" data-ov-trader="${esc(tr)}" style="display:flex;flex-direction:column;gap:8px">
                <div style="display:flex;align-items:center;gap:10px">
                  <img src="${img}" style="width:34px;height:34px;border-radius:8px;object-fit:cover;border:1px solid var(--border);flex-shrink:0" />
                  <div style="min-width:0;flex:1">
                    <div style="font-weight:700;font-size:13px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(tr)}</div>
                    <div class="muted" style="font-size:11px">${st.done}/${st.total} · акт: ${st.active}</div>
                  </div>
                </div>
                <div class="progress-track" style="height:5px">
                  <div class="progress-fill" style="width:${pct}%"></div>
                </div>
              </div>`;
            })
            .join('')}
        </div>
      </div>
    </div>
  `;

  restoreScrolls(container, scroll);
  bindCargoControls(container, {
    onStage: (stage) => { store.raidCargoStage = stage; renderOverview(container, store); },
    onItem: openItemQuick, onQuest: openQuest,
  });
  const renderPlan = (selector) => {
    saveRaidPrep();
    renderOverview(container, store);
    if (selector) container.querySelector(selector)?.focus({ preventScroll: true });
  };
  const changeMap = (key, selector) => {
    if (setPlanMap(store, key)) renderPlan(selector);
  };
  const chooseActive = (enabled) => {
    const ids = enabled ? plan.candidates.filter((q) => state.questState?.[q.id] === 1).map((q) => q.id)
      : plan.selectedIds;
    setPlanQuest(store, ids, enabled);
    renderPlan(enabled ? '#ov-plan-all' : '#ov-plan-none');
  };
  container.querySelectorAll('[data-ov-ready-details]').forEach((el) => el.addEventListener('toggle', () => {
    store.readinessDetails ||= new Set();
    if (el.open) store.readinessDetails.add(el.dataset.ovReadyDetails);
    else store.readinessDetails.delete(el.dataset.ovReadyDetails);
  }));
  container.querySelectorAll('[data-ov-ready-map]').forEach((el) => el.addEventListener('click', () => {
    changeMap(el.dataset.ovReadyMap, '#ov-plan-map');
    const select = container.querySelector('#ov-plan-map');
    select?.scrollIntoView?.({ block: 'center' });
    select?.focus({ preventScroll: true });
  }));
  container.querySelectorAll('[data-ov-ready-stash]').forEach((el) => el.addEventListener('click', () => {
    store.prepTabRequest = 'inventory';
    // The readiness list covers all active map goals. Include their requirements
    // in the editing view, without changing choices in the current plan.
    store.prepInventoryFromReadiness = el.dataset.ovReadyStash;
    navigate('prep');
  }));
  container.querySelector('#ov-plan-map')?.addEventListener('change', (e) => changeMap(e.target.value, '#ov-plan-map'));
  container.querySelector('#ov-plan-exit')?.addEventListener('change', (e) => {
    store.raidPrep.selectedExtract = e.target.value;
    renderPlan('#ov-plan-exit');
  });
  container.querySelectorAll('[data-ov-map]').forEach((el) => el.addEventListener('click', () =>
    changeMap(el.dataset.ovMap, `[data-ov-map="${CSS.escape(el.dataset.ovMap)}"]`)));
  container.querySelector('#ov-plan-all')?.addEventListener('click', () => chooseActive(true));
  container.querySelector('#ov-plan-none')?.addEventListener('click', () => chooseActive(false));
  container.querySelectorAll('[data-ov-plan-quest]').forEach((el) => el.addEventListener('change', () => {
    setPlanQuest(store, [el.dataset.ovPlanQuest], el.checked);
    renderPlan(`[data-ov-plan-quest="${CSS.escape(el.dataset.ovPlanQuest)}"]`);
  }));
  container.querySelectorAll('[data-ov-quest-info]').forEach((el) => el.addEventListener('click', () => openQuest(el.dataset.ovQuestInfo)));
  container.querySelectorAll('[data-ov-plan-prepared]').forEach((el) => el.addEventListener('change', () => {
    setPlanPrepared(store, [el.dataset.ovPlanPrepared], el.checked);
    renderPlan(`[data-ov-plan-prepared="${CSS.escape(el.dataset.ovPlanPrepared)}"]`);
  }));
  container.querySelector('#ov-open-hero-map')?.addEventListener('click', () => openMap(plan.mapKey, { raidPlan: true }));
  container.querySelector('#ov-all-quests')?.addEventListener('click', () => navigate('quests'));
  container.querySelector('#ov-open-prep')?.addEventListener('click', () => navigate('prep'));

  container.querySelector('#ov-refresh-flea')?.addEventListener('click', async () => {
    const mode = store.config?.activeProfile === 'pve' ? 'pve' : 'regular';
    setStatus('Обновление цен Барахолки...');
    try {
      const payload = await invoke('fetch_flea_prices', { mode });
      if (mode === 'pve') store.fleaPve = payload;
      else store.fleaRegular = payload;
      showToast(`Цены обновлены (${Object.keys(payload.items).length} предметов)`);
      setStatus('Цены Барахолки обновлены');
    } catch (e) {
      showToast('Ошибка загрузки цен: ' + e);
      setStatus('Ошибка загрузки цен');
    }
  });

  container.querySelector('#ov-sync-logs')?.addEventListener('click', async () => {
    try {
      const res = await invoke('sync_logs', { logsPath: config.logsPath || '' });
      const { direct, inferred, total } = applyLogSyncResult(store, res);
      if (total > 0) await saveState();
      if (res.detectedMap) {
        config.lastMap = res.detectedMap;
        setStatus(`Логи: ${res.filesScanned} файлов, карта ${mapDisplayName(data, res.detectedMap)}`);
      }
      showToast(`Логи (${res.pushFilesScanned || 0} сессий): +${direct} квестов (+${inferred} по цепочке)`);
      if (store.currentPage === 'overview') renderOverview(container, store);
    } catch (e) {
      showToast(String(e));
    }
  });

  container.querySelectorAll('[data-ov-trader]').forEach((el) => {
    el.addEventListener('click', () => {
      store.questTraderFilter = el.dataset.ovTrader;
      navigate('quests');
    });
  });
}
