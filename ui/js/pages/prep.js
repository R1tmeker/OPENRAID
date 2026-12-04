import { esc, fmtRub, itemIconUrl, mapThumbUrl, showToast } from '../api.js';
import { saveRaidPrep, switchProfile, openMap, openItem, openQuest } from '../app.js';

let prepTab = 'checklist'; // checklist | inventory | quests | multi

const BUILTIN_PRESETS = [
  { id: 'eco', name: 'Эконом (Бюджет)', desc: 'Базовая защита 3-4 кл., минимум затрат' },
  { id: 'balanced', name: 'Сбалансированный', desc: 'Класс 4, наушники, базовые медикаменты' },
  { id: 'tank', name: 'Штурмовой (Танк)', desc: 'Класс 5-6, шлем с забралом, стимуляторы' },
  { id: 'sniper', name: 'Снайперский', desc: 'Дальняя дистанция, лёгкий разгруз, дальномер' },
  { id: 'night', name: 'Ночной рейд', desc: 'ПНВ, глушитель, трассеры/дозвук' },
  { id: 'quest', name: 'Квестовый (Быстрый)', desc: 'Минимум веса, только ключи и квестовые предметы' },
  { id: 'scav_hunt', name: 'Охота на Диких/Боссов', desc: 'Высокий боезапас, гранаты, хирургия' },
];

export function renderPrep(container, store) {
  const { data, raidPrep, state, fleaRegular, fleaPve } = store;
  const mapKey = raidPrep.selectedMap || 'customs';
  const mode = raidPrep.mode || 'pvp';
  const extracts = data.extracts?.[mapKey] || [];
  const inv = raidPrep.inventoryByMode?.[mode] || {};

  // Determine active/selected quests for this map
  const mapQuests = data.quests.filter((q) => {
    if (q.mapKey === mapKey) return true;
    return (q.objectives || []).some((o) => (o.mapKeys || []).includes(mapKey));
  });

  const includedQuests = mapQuests.filter((q) => {
    const st = state.questState?.[q.id] || 0;
    const isSel = raidPrep.selectedQuests?.includes(q.id);
    const isExc = raidPrep.excludedQuests?.includes(q.id);
    if (isExc) return false;
    if (isSel) return true;
    return raidPrep.autoIncludeActiveQuests && (st === 1 || st === 3);
  });

  // Build checklist items
  const reqMap = new Map();
  const addReq = (itemId, count, category, reason) => {
    const k = `${category}:${itemId}`;
    const prev = reqMap.get(k);
    if (prev) {
      prev.count = category === 'Ключи' ? 1 : prev.count + count;
      if (!prev.reasons.includes(reason)) prev.reasons.push(reason);
    } else {
      reqMap.set(k, { key: k, itemId, count, category, reasons: [reason] });
    }
  };

  for (const q of includedQuests) {
    for (const obj of q.objectives || []) {
      const objKey = `${q.id}.${obj.id}`;
      if (raidPrep.excludedObjectives?.includes(objKey)) continue;
      if (obj.mapKeys?.length && !obj.mapKeys.includes(mapKey)) continue;
      if ((state.objectiveState?.[objKey] || 0) >= Math.max(1, obj.count || 1)) continue;
      for (const kid of obj.requiredKeyIds || []) {
        addReq(kid, 1, 'Ключи', q.name);
      }
      if (obj.kind === 'mark' || obj.kind === 'plant') {
        for (const aid of obj.actionItemIds || []) addReq(aid, 1, 'Квестовые предметы', q.name);
      }
    }
  }

  const getPrice = (iid) => {
    if (mode === 'pvp' && fleaRegular?.items?.[iid]) return fleaRegular.items[iid].last || fleaRegular.items[iid].average;
    if (mode === 'pve' && fleaPve?.items?.[iid]) return fleaPve.items[iid].last || fleaPve.items[iid].average;
    return data.items?.[iid]?.price || 0;
  };

  const reqList = Array.from(reqMap.values());
  const preparedSet = new Set(raidPrep.preparedKeys || []);
  const doneCount = reqList.filter((r) => preparedSet.has(r.key)).length;
  const totalBuyCost = reqList.reduce((acc, r) => {
    const owned = inv[r.itemId] || 0;
    const needToBuy = Math.max(0, r.count - owned);
    return acc + needToBuy * getPrice(r.itemId);
  }, 0);

  container.innerHTML = `
    <div class="page-scroll">
      <div class="page-header">
        <div>
          <div class="page-title">Подготовка к рейду</div>
          <div class="page-subtitle">Сборка снаряжения, ключи, список покупок и планирование серии рейдов</div>
        </div>
        <div class="header-actions">
          <div class="chips">
            ${['pvp', 'pve', 'spt']
              .map((m) => `<button class="chip ${mode === m ? 'active' : ''}" data-prep-mode="${m}">${m.toUpperCase()}</button>`)
              .join('')}
          </div>
          <button class="btn btn-accent" id="pr-open-map">Открыть карту →</button>
        </div>
      </div>

      <div class="card prep-controls-grid">
        <div>
          <div class="muted" style="font-size:11.5px;margin-bottom:4px">Локация</div>
          <select class="select" id="pr-map" style="width:100%">
            ${(data.mapOrder || []).map((mk) => `<option value="${esc(mk)}" ${mk === mapKey ? 'selected' : ''}>${esc(data.mapNames?.[mk] || mk)}</option>`).join('')}
          </select>
        </div>
        <div>
          <div class="muted" style="font-size:11.5px;margin-bottom:4px">Целевой выход</div>
          <select class="select" id="pr-extract" style="width:100%">
            <option value="">Любой выход</option>
            ${extracts.map((ex) => `<option value="${esc(ex.name)}" ${raidPrep.selectedExtract === ex.name ? 'selected' : ''}>${esc(ex.name)} (${esc(ex.faction)})</option>`).join('')}
          </select>
        </div>
        <div>
          <div class="muted" style="font-size:11.5px;margin-bottom:4px">Пресет снаряжения</div>
          <select class="select" id="pr-preset" style="width:100%">
            ${BUILTIN_PRESETS.map((p) => `<option value="${p.id}" ${raidPrep.activePreset === p.id ? 'selected' : ''}>${esc(p.name)}</option>`).join('')}
          </select>
        </div>
        <div style="text-align:right">
          <div class="muted" style="font-size:11.5px">Оценка по известным ценам</div>
          <div class="mono" style="font-size:20px;font-weight:700;color:var(--accent)">${fmtRub(totalBuyCost)}</div>
        </div>
      </div>

      <div class="toolbar-row">
        <div class="tabs">
          <button class="tab-btn ${prepTab === 'checklist' ? 'active' : ''}" data-ptab="checklist">Чек-лист (${doneCount}/${reqList.length})</button>
          <button class="tab-btn ${prepTab === 'inventory' ? 'active' : ''}" data-ptab="inventory">Схрон и покупки</button>
          <button class="tab-btn ${prepTab === 'quests' ? 'active' : ''}" data-ptab="quests">Квесты рейда (${includedQuests.length})</button>
          <button class="tab-btn ${prepTab === 'multi' ? 'active' : ''}" data-ptab="multi">Мульти-планировщик</button>
        </div>
        ${
          prepTab === 'checklist' && reqList.length
            ? `<div class="header-actions">
                 <button class="btn btn-sm" id="pr-check-all">Отметить всё</button>
                 <button class="btn btn-sm" id="pr-uncheck-all">Снять всё</button>
               </div>`
            : prepTab === 'inventory' && reqList.length
            ? `<div class="header-actions">
                 <button class="btn btn-sm" id="pr-copy-buy">Копировать список покупок</button>
               </div>`
            : ''
        }
      </div>

      ${
        reqList.length
          ? `<div class="card-alt" style="display:flex;align-items:center;gap:12px">
               <span class="muted" style="font-size:12px;white-space:nowrap">Готовность к рейду: <strong style="color:var(--text)">${doneCount}/${reqList.length}</strong></span>
               <div class="progress-track" style="height:6px;flex:1">
                 <div class="progress-fill" style="width:${Math.round((doneCount / reqList.length) * 100)}%"></div>
               </div>
               <span class="mono" style="font-size:12px;color:var(--accent)">${Math.round((doneCount / reqList.length) * 100)}%</span>
             </div>`
          : ''
      }

      <div id="pr-body">
        ${renderPrepBody(store, reqList, preparedSet, inv, getPrice, mapQuests, includedQuests, mapKey)}
      </div>
    </div>
  `;

  container.querySelectorAll('[data-prep-mode]').forEach((b) =>
    b.addEventListener('click', () => switchProfile(b.dataset.prepMode))
  );
  container.querySelector('#pr-open-map')?.addEventListener('click', () => openMap(mapKey));
  container.querySelector('#pr-map')?.addEventListener('change', (e) => {
    raidPrep.selectedMap = e.target.value;
    raidPrep.selectedExtract = '';
    saveRaidPrep();
    renderPrep(container, store);
  });
  container.querySelector('#pr-extract')?.addEventListener('change', (e) => {
    raidPrep.selectedExtract = e.target.value;
    saveRaidPrep();
  });
  container.querySelector('#pr-preset')?.addEventListener('change', (e) => {
    raidPrep.activePreset = e.target.value;
    saveRaidPrep();
    renderPrep(container, store);
  });
  container.querySelectorAll('[data-ptab]').forEach((b) =>
    b.addEventListener('click', () => {
      prepTab = b.dataset.ptab;
      renderPrep(container, store);
    })
  );

  container.querySelector('#pr-copy-buy')?.addEventListener('click', async () => {
    const lines = reqList
      .map((r) => {
        const owned = inv[r.itemId] || 0;
        const toBuy = Math.max(0, r.count - owned);
        if (!toBuy) return null;
        const item = data.items?.[r.itemId];
        return `• ${item?.shortName || item?.name || r.itemId} ×${toBuy} (~${fmtRub(toBuy * getPrice(r.itemId))})`;
      })
      .filter(Boolean);
    const text = lines.length ? `OpenRaid — Докупить (${data.mapNames?.[mapKey] || mapKey}):\n` + lines.join('\n') : 'Всё уже есть в схроне!';
    try {
      await navigator.clipboard.writeText(text);
      showToast(lines.length ? `Скопировано позиций: ${lines.length}` : 'Всё уже есть в схроне!');
    } catch {
      showToast('Не удалось скопировать');
    }
  });

  container.querySelector('#pr-check-all')?.addEventListener('click', () => {
    const set = new Set(raidPrep.preparedKeys || []);
    for (const r of reqList) set.add(r.key);
    raidPrep.preparedKeys = Array.from(set);
    saveRaidPrep();
    renderPrep(container, store);
  });

  container.querySelector('#pr-uncheck-all')?.addEventListener('click', () => {
    const keys = new Set(reqList.map((r) => r.key));
    raidPrep.preparedKeys = (raidPrep.preparedKeys || []).filter((k) => !keys.has(k));
    saveRaidPrep();
    renderPrep(container, store);
  });

  container.querySelectorAll('[data-prep-chk]').forEach((chk) => {
    chk.addEventListener('change', () => {
      const k = chk.dataset.prepChk;
      const set = new Set(raidPrep.preparedKeys || []);
      if (chk.checked) set.add(k);
      else set.delete(k);
      raidPrep.preparedKeys = Array.from(set);
      saveRaidPrep();
      renderPrep(container, store);
    });
  });

  container.querySelectorAll('[data-inv-inc]').forEach((b) =>
    b.addEventListener('click', () => {
      const iid = b.dataset.invInc;
      raidPrep.inventoryByMode[mode][iid] = (raidPrep.inventoryByMode[mode][iid] || 0) + 1;
      saveRaidPrep();
      renderPrep(container, store);
    })
  );
  container.querySelectorAll('[data-inv-dec]').forEach((b) =>
    b.addEventListener('click', () => {
      const iid = b.dataset.invDec;
      const nv = Math.max(0, (raidPrep.inventoryByMode[mode][iid] || 0) - 1);
      if (nv === 0) delete raidPrep.inventoryByMode[mode][iid];
      else raidPrep.inventoryByMode[mode][iid] = nv;
      saveRaidPrep();
      renderPrep(container, store);
    })
  );

  container.querySelectorAll('[data-toggle-pq]').forEach((chk) => {
    chk.addEventListener('change', () => {
      const qid = chk.dataset.togglePq;
      const sel = new Set(raidPrep.selectedQuests || []);
      const exc = new Set(raidPrep.excludedQuests || []);
      if (chk.checked) {
        sel.add(qid);
        exc.delete(qid);
      } else {
        sel.delete(qid);
        exc.add(qid);
      }
      raidPrep.selectedQuests = Array.from(sel);
      raidPrep.excludedQuests = Array.from(exc);
      saveRaidPrep();
      renderPrep(container, store);
    });
  });

  container.querySelectorAll('[data-open-item]').forEach((el) =>
    el.addEventListener('dblclick', () => openItem(el.dataset.openItem))
  );
  container.querySelectorAll('[data-plan-map]').forEach((btn) =>
    btn.addEventListener('click', () => {
      raidPrep.selectedMap = btn.dataset.planMap;
      saveRaidPrep();
      openMap(btn.dataset.planMap);
    })
  );
}

function renderPrepBody(store, reqList, preparedSet, inv, getPrice, mapQuests, includedQuests, mapKey) {
  const { data, state } = store;

  if (prepTab === 'checklist') {
    const presetObj = BUILTIN_PRESETS.find((p) => p.id === store.raidPrep.activePreset) || BUILTIN_PRESETS[1];
    const presetBanner = `
      <div class="card-alt" style="margin-bottom:12px;display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap">
        <div>
          <span class="badge badge-accent" style="margin-right:8px">Пресет</span>
          <strong>${esc(presetObj.name)}</strong>
          <span class="muted" style="margin-left:8px;font-size:12px">${esc(presetObj.desc)}</span>
        </div>
      </div>`;
    if (!reqList.length) {
      return `${presetBanner}<div class="card"><div class="muted">В базе нет подтверждённых ключей или предметов для установки по выбранным заданиям на локации ${esc(data.mapNames?.[mapKey] || mapKey)}. Проверьте условия заданий.</div></div>`;
    }
    const groups = {};
    for (const r of reqList) {
      (groups[r.category] = groups[r.category] || []).push(r);
    }
    return presetBanner + '<div class="muted" style="font-size:12px;margin:0 0 12px">Ключи объединены без дублей. Количество расходников и условия получения проверьте в задании: данные могут быть неполными.</div>' + Object.entries(groups)
      .map(
        ([cat, items]) => `
      <div class="card" style="margin-bottom:12px">
        <div class="card-title" style="margin-bottom:10px">${esc(cat)} (${items.length})</div>
        <div style="display:flex;flex-direction:column;gap:6px">
          ${items
            .map((r) => {
              const item = data.items?.[r.itemId];
              const checked = preparedSet.has(r.key);
              const owned = inv[r.itemId] || 0;
              return `
              <div class="list-row card-alt" data-open-item="${esc(r.itemId)}" style="opacity:${checked ? 0.65 : 1}">
                <input type="checkbox" data-prep-chk="${esc(r.key)}" ${checked ? 'checked' : ''} style="width:16px;height:16px;accent-color:var(--accent)" />
                <img src="${itemIconUrl(r.itemId)}" loading="lazy" style="width:32px;height:32px;border-radius:6px;background:var(--bg);object-fit:contain" onerror="this.style.opacity=0.15" />
                <div style="flex:1;min-width:0">
                  <div style="font-weight:600;${checked ? 'text-decoration:line-through' : ''}">${esc(item?.name || r.itemId)}</div>
                  <div class="muted" style="font-size:11.5px">${esc(r.reasons.join(' · '))}</div>
                </div>
                <span class="badge ${owned >= r.count ? 'badge-good' : 'badge-warn'}">В схроне: ${owned}/${r.count}</span>
                <span class="mono muted">${fmtRub(getPrice(r.itemId) * r.count)}</span>
              </div>`;
            })
            .join('')}
        </div>
      </div>`
      )
      .join('');
  }

  if (prepTab === 'inventory') {
    const stashEntries = Object.entries(inv)
      .filter(([iid, qty]) => qty > 0 && data.items?.[iid])
      .map(([iid, qty]) => ({ iid, qty, item: data.items[iid], price: getPrice(iid) }))
      .sort((a, b) => b.price * b.qty - a.price * a.qty);
    const totalStashVal = stashEntries.reduce((acc, e) => acc + e.price * e.qty, 0);

    return `
      <div class="card" style="margin-bottom:14px">
        <div class="card-title">Список покупок и наличие в схроне</div>
        <div class="card-sub" style="margin-bottom:12px">Укажите количество предметов в вашем схроне, чтобы рассчитать недостающее</div>
        <div style="display:flex;flex-direction:column;gap:6px">
          ${
            reqList.length
              ? reqList
                  .map((r) => {
                    const item = data.items?.[r.itemId];
                    const owned = inv[r.itemId] || 0;
                    const toBuy = Math.max(0, r.count - owned);
                    return `
                  <div class="list-row card-alt">
                    <img src="${itemIconUrl(r.itemId)}" loading="lazy" style="width:30px;height:30px;border-radius:6px;background:var(--bg);object-fit:contain" onerror="this.style.opacity=0.15" />
                    <div style="flex:1;min-width:0">
                      <div style="font-weight:600">${esc(item?.shortName || item?.name || r.itemId)}</div>
                      <div class="muted" style="font-size:11.5px">Нужно: ${r.count} · Докупить: ${toBuy}</div>
                    </div>
                    <div style="display:flex;align-items:center;gap:6px">
                      <button class="btn btn-sm" data-inv-dec="${esc(r.itemId)}">−</button>
                      <span class="mono" style="min-width:26px;text-align:center">${owned}</span>
                      <button class="btn btn-sm" data-inv-inc="${esc(r.itemId)}">+</button>
                    </div>
                    <div class="mono" style="min-width:95px;text-align:right;color:${toBuy > 0 ? 'var(--warn)' : 'var(--good)'}">
                      ${toBuy > 0 ? fmtRub(toBuy * getPrice(r.itemId)) : 'Есть ✓'}
                    </div>
                  </div>`;
                  })
                  .join('')
              : '<div class="muted">Список покупок для квестов пуст.</div>'
          }
        </div>
      </div>

      <div class="card">
        <div style="display:flex;align-items:center;justify-content:space-between;margin-bottom:12px;gap:8px;flex-wrap:wrap">
          <div>
            <div class="card-title">Весь инвентарь схрона (${stashEntries.length})</div>
            <div class="card-sub">Все отмеченные или импортированные предметы и их стоимость</div>
          </div>
          <span class="badge badge-accent mono" style="font-size:12.5px">Итого: ${fmtRub(totalStashVal)}</span>
        </div>
        <div style="display:flex;flex-direction:column;gap:6px;max-height:360px;overflow-y:auto">
          ${
            stashEntries.length
              ? stashEntries
                  .map(
                    ({ iid, qty, item, price }) => `
                  <div class="list-row card-alt" data-open-item="${esc(iid)}">
                    <img src="${itemIconUrl(iid)}" loading="lazy" style="width:30px;height:30px;border-radius:6px;background:var(--bg);object-fit:contain" />
                    <div style="flex:1;min-width:0">
                      <div style="font-weight:600">${esc(item.shortName || item.name)}</div>
                      <div class="muted" style="font-size:11.5px">${fmtRub(price)} / шт</div>
                    </div>
                    <div style="display:flex;align-items:center;gap:6px">
                      <button class="btn btn-sm" data-inv-dec="${esc(iid)}">−</button>
                      <span class="mono" style="min-width:26px;text-align:center">${qty}</span>
                      <button class="btn btn-sm" data-inv-inc="${esc(iid)}">+</button>
                    </div>
                    <div class="mono" style="min-width:95px;text-align:right;color:var(--accent);font-weight:600">${fmtRub(price * qty)}</div>
                  </div>`
                  )
                  .join('')
              : '<div class="muted">Схрон пуст. Добавляйте предметы здесь, на вкладке «Предметы» или через импорт профиля SPT.</div>'
          }
        </div>
      </div>
    `;
  }

  if (prepTab === 'quests') {
    return `
      <div class="card">
        <div class="card-title">Задания на локации ${esc(data.mapNames?.[mapKey] || mapKey)}</div>
        <div style="display:flex;flex-direction:column;gap:6px;margin-top:10px;max-height:420px;overflow-y:auto">
          ${mapQuests
            .map((q) => {
              const inc = includedQuests.some((x) => x.id === q.id);
              const st = state.questState?.[q.id] || 0;
              return `
              <div class="list-row card-alt">
                <input type="checkbox" data-toggle-pq="${esc(q.id)}" ${inc ? 'checked' : ''} style="width:16px;height:16px;accent-color:var(--accent)" />
                <div style="flex:1;min-width:0">
                  <div style="font-weight:600">${esc(q.name)}</div>
                  <div class="muted" style="font-size:11.5px">${esc(q.trader)} · ${st === 1 ? 'Активен' : st === 2 ? 'Готово' : 'Не начат'}</div>
                </div>
              </div>`;
            })
            .join('')}
        </div>
      </div>
    `;
  }

  // Multi-raid planner
  const activeByMap = {};
  for (const q of data.quests) {
    const st = state.questState?.[q.id] || 0;
    if ((st === 1 || st === 3) && q.mapKey && q.mapKey !== 'any') {
      (activeByMap[q.mapKey] = activeByMap[q.mapKey] || []).push(q);
    }
  }
  const batches = Object.entries(activeByMap).sort((a, b) => b[1].length - a[1].length);

  return `
    <div class="cards-grid" style="grid-template-columns:repeat(auto-fill, minmax(300px, 1fr))">
      ${
        batches.length
          ? batches
              .map(([mk, qs]) => {
                const keyCount = new Set(qs.flatMap((q) => (q.objectives || []).flatMap((o) => o.requiredKeyIds || []))).size;
                return `
            <div class="card card-interactive" style="display:flex;flex-direction:column;gap:10px;overflow:hidden">
              <div style="display:flex;align-items:center;gap:10px">
                <img src="${mapThumbUrl(mk)}" style="width:46px;height:32px;border-radius:6px;object-fit:cover;border:1px solid var(--border);flex-shrink:0" onerror="this.style.display='none'" />
                <strong style="font-size:15px;flex:1">${esc(data.mapNames?.[mk] || mk)}</strong>
                ${keyCount ? `<span class="badge badge-warn">🔑 ${keyCount}</span>` : ''}
                <span class="badge badge-accent">${qs.length} квестов</span>
              </div>
              <div style="display:flex;flex-direction:column;gap:4px">
                ${qs
                  .slice(0, 6)
                  .map((q) => {
                    const txt = `${q.name} ${(q.objectives || []).map((o) => o.text).join(' ')}`.toLowerCase();
                    const isNight = txt.includes('ноч') || txt.includes('22:00') || txt.includes('пнв');
                    return `<div class="muted" style="font-size:12px">• ${isNight ? '🌙 ' : ''}${esc(q.name)}</div>`;
                  })
                  .join('')}
              </div>
              <button class="btn btn-sm btn-accent" data-plan-map="${esc(mk)}" style="margin-top:auto">Открыть на карте</button>
            </div>`;
              })
              .join('')
          : '<div class="card"><div class="muted">Нет активных квестов с привязкой к локациям.</div></div>'
      }
    </div>
  `;
}
