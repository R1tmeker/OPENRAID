import { esc, fmtRub, questThumbUrl, itemIconUrl, mapThumbUrl, dataUrl, invoke, showToast, applyLogSyncResult } from '../api.js';
import { openMap, openQuest, openItem, navigate, saveState, setStatus } from '../app.js';

export function renderOverview(container, store) {
  const { data, config, state } = store;
  const activeQuests = data.quests.filter((q) => {
    const st = state.questState?.[q.id] || 0;
    return st === 1 || st === 3;
  });

  // Count active quests per map
  const mapCounts = {};
  for (const q of activeQuests) {
    const related = new Set([q.mapKey, ...(q.objectives || []).flatMap((o) => o.mapKeys || [])]);
    for (const mk of related) {
      if ((data.mapOrder || []).includes(mk)) mapCounts[mk] = (mapCounts[mk] || 0) + 1;
    }
  }

  const priorityMaps = Object.entries(mapCounts)
    .sort((a, b) => b[1] - a[1])
    .slice(0, 4);

  const heroMapKey = priorityMaps[0]?.[0] || config.lastMap || 'customs';
  const heroMapName = data.mapNames?.[heroMapKey] || heroMapKey;
  const heroCount = mapCounts[heroMapKey] || 0;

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

  // Aggregate items needed for active quests
  const neededItems = new Map();
  for (const q of activeQuests) {
    for (const it of q.items || []) {
      const prev = neededItems.get(it.itemId) || 0;
      neededItems.set(it.itemId, prev + (it.count || 1));
    }
    for (const obj of q.objectives || []) {
      for (const kid of obj.requiredKeyIds || []) {
        if (!neededItems.has(kid)) neededItems.set(kid, 1);
      }
    }
  }
  const gearList = Array.from(neededItems.entries()).slice(0, 18);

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
          <button class="btn btn-accent" id="ov-open-prep">Подготовка к рейду →</button>
        </div>
      </div>

      <div class="card hero-card" style="position:relative;overflow:hidden">
        <img src="${mapThumbUrl(heroMapKey)}" alt="" style="position:absolute;right:0;top:0;height:100%;width:45%;object-fit:cover;opacity:0.22;mask-image:linear-gradient(to left, rgba(0,0,0,1), transparent);-webkit-mask-image:linear-gradient(to left, rgba(0,0,0,1), transparent);pointer-events:none" onerror="this.style.display='none'" />
        <div style="position:relative;z-index:1">
          <div class="badge badge-accent" style="margin-bottom:8px">Рекомендуемая локация</div>
          <div style="font-size:22px;font-weight:700;letter-spacing:-0.01em">${esc(heroMapName)}</div>
          <div class="muted" style="margin-top:4px">
            ${heroCount > 0 ? `Активных заданий на карте: <strong style="color:var(--text)">${heroCount}</strong>` : 'Откройте тактическую карту для планирования маршрута'}
          </div>
        </div>
        <div class="header-actions" style="position:relative;z-index:1">
          <button class="btn btn-accent" id="ov-open-hero-map">Открыть карту: ${esc(heroMapName)} →</button>
        </div>
      </div>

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

      <div class="grid-3" style="align-items:start">
        <div class="card">
          <div class="card-title">Приоритетные карты</div>
          <div class="card-sub" style="margin-bottom:10px">По количеству активных квестов</div>
          <div style="display:flex;flex-direction:column;gap:8px">
            ${
              priorityMaps.length
                ? priorityMaps
                    .map(
                      ([mk, cnt]) => `
                <div class="list-row card-alt" data-map="${esc(mk)}" style="justify-content:space-between">
                  <div style="display:flex;align-items:center;gap:10px;min-width:0">
                    <img src="${mapThumbUrl(mk)}" style="width:42px;height:28px;border-radius:6px;object-fit:cover;border:1px solid var(--border);flex-shrink:0" onerror="this.style.display='none'" />
                    <div style="min-width:0">
                      <div style="font-weight:600">${esc(data.mapNames?.[mk] || mk)}</div>
                      <div class="muted" style="font-size:11.5px">Нажмите, чтобы открыть карту</div>
                    </div>
                  </div>
                  <span class="badge badge-accent">${cnt}</span>
                </div>`
                    )
                    .join('')
                : `<div class="muted">Отметьте активные квесты на вкладке «Квесты», чтобы увидеть приоритеты.</div>`
            }
          </div>
        </div>

        <div class="card">
          <div class="card-title">Активные квесты</div>
          <div class="card-sub" style="margin-bottom:10px">Клик — открыть задание</div>
          <div style="display:flex;flex-direction:column;gap:6px;max-height:360px;overflow-y:auto">
            ${
              activeQuests.length
                ? activeQuests
                    .slice(0, 20)
                    .map((q) => {
                      const st = state.questState?.[q.id] || 0;
                      return `
                  <div class="list-row card-alt" data-quest="${esc(q.id)}">
                    <img src="${questThumbUrl(q, data)}" style="width:32px;height:32px;border-radius:6px;object-fit:cover" />
                    <div style="min-width:0;flex:1">
                      <div style="font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(q.name)}</div>
                      <div class="muted" style="font-size:11.5px">${esc(q.trader)} · ${esc(q.mapName || 'Любая')}</div>
                    </div>
                    ${st === 3 ? '<span class="badge badge-good">Сдать</span>' : ''}
                  </div>`;
                    })
                    .join('')
                : `<div style="display:flex;flex-direction:column;gap:8px;align-items:flex-start"><div class="muted">Нет активных квестов.</div><button class="btn btn-sm btn-accent" id="ov-empty-quests">Выбрать квесты →</button></div>`
            }
          </div>
        </div>

        <div class="card">
          <div class="card-title">Взять / найти в рейд</div>
          <div class="card-sub" style="margin-bottom:10px">Предметы и ключи по активным заданиям</div>
          <div style="display:flex;flex-direction:column;gap:6px;max-height:360px;overflow-y:auto">
            ${
              gearList.length
                ? gearList
                    .map(([iid, cnt]) => {
                      const item = data.items?.[iid];
                      return `
                  <div class="list-row card-alt" data-item="${esc(iid)}">
                    <img src="${itemIconUrl(iid)}" loading="lazy" style="width:30px;height:30px;border-radius:6px;background:var(--bg);object-fit:contain;flex-shrink:0" onerror="this.style.opacity=0.2" />
                    <div style="min-width:0;flex:1">
                      <div style="font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(item?.shortName || item?.name || iid)}</div>
                      <div class="muted" style="font-size:11.5px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(item?.name || '')}</div>
                    </div>
                    <span class="badge">×${cnt}</span>
                  </div>`;
                    })
                    .join('')
                : `<div class="muted">Нет требуемых предметов.</div>`
            }
          </div>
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

  container.querySelector('#ov-open-hero-map')?.addEventListener('click', () => openMap(heroMapKey));
  container.querySelector('#ov-all-quests')?.addEventListener('click', () => navigate('quests'));
  container.querySelector('#ov-empty-quests')?.addEventListener('click', () => navigate('quests'));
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
        setStatus(`Логи: ${res.filesScanned} файлов, карта ${data.mapNames?.[res.detectedMap] || res.detectedMap}`);
      }
      showToast(`Логи (${res.pushFilesScanned || 0} сессий): +${direct} квестов (+${inferred} по цепочке)`);
      renderOverview(container, store);
    } catch (e) {
      showToast(String(e));
    }
  });

  container.querySelectorAll('[data-map]').forEach((el) => {
    el.addEventListener('click', () => openMap(el.dataset.map));
  });
  container.querySelectorAll('[data-quest]').forEach((el) => {
    el.addEventListener('click', () => openQuest(el.dataset.quest));
  });
  container.querySelectorAll('[data-item]').forEach((el) => {
    el.addEventListener('click', () => openItem(el.dataset.item));
  });
  container.querySelectorAll('[data-ov-trader]').forEach((el) => {
    el.addEventListener('click', () => {
      store.questTraderFilter = el.dataset.ovTrader;
      navigate('quests');
    });
  });
}
