import { esc, fmtRub, itemIconUrl, invoke, showToast } from '../api.js';
import { openQuest, openItem, setStatus } from '../app.js';

const CURATED_META_BUILDS = [
  { id: 'meta_rd704', weaponId: '628a60ae6b1d481ff772e9c8', name: 'RD-704 Meta (7.62x39)', role: 'Универсал', caliber: '7.62x39', desc: 'Низкая отдача, отличная эргономика, патрон БП/ПП на все дистанции.' },
  { id: 'meta_mk47', weaponId: '606587252535c57a13424cfd', name: 'CMMG Mk47 Mutant (7.62x39)', role: 'Ближний / Средний', caliber: '7.62x39', desc: 'Высокая скорострельность на 7.62x39, топ-выбор для агрессивного пуша.' },
  { id: 'meta_m4a1', weaponId: '5447a9cd4bdc2dbd208b4567', name: 'Colt M4A1 Лазер (5.56x45)', role: 'Универсал', caliber: '5.56x45', desc: '800 выстр/мин, минимальная отдача с длинным стволом и глушителем.' },
  { id: 'meta_hk416', weaponId: '5bb2475ed4351e00853264e3', name: 'HK 416A5 CQB (5.56x45)', role: 'Ближний бой', caliber: '5.56x45', desc: '850 выстр/мин — король Лаборатории, Завода и тесных помещений.' },
  { id: 'meta_spear', weaponId: '65290f395ae2ae97b80fdf2d', name: 'SIG MCX-SPEAR (6.8x51)', role: 'Топ-мета', caliber: '6.8x51', desc: 'Огромный урон и пробитие, уверенно пробивает 5–6 класс брони.' },
  { id: 'meta_sr25', weaponId: '5df8ce05b11454561e39243b', name: 'KAC SR-25 DMR (7.62x51)', role: 'Дальний бой', caliber: '7.62x51', desc: 'Полуавтоматическая марксманка для Леса, Берега и Маяка.' },
  { id: 'meta_mdr762', weaponId: '5dcbd56fdbd3d91b3e5468d5', name: 'Desert Tech MDR (7.62x51)', role: 'Универсал', caliber: '7.62x51', desc: 'Компактный булл-пап под мощный 7.62x51, минимум вложений в обвес.' },
  { id: 'meta_sa58', weaponId: '5b0bbe4e5acfc40dc528a72d', name: 'DS Arms SA-58 (7.62x51)', role: 'Ближний / Средний', caliber: '7.62x51', desc: 'Автоматический огонь калибром 7.62x51 для тяжёлых столкновений.' },
  { id: 'meta_mp7', weaponId: '5bd70322209c4d00d7167b8f', name: 'HK MP7A2 (4.6x30)', role: 'Ближний бой', caliber: '4.6x30', desc: 'Лёгкий ПП с высоким пробитием (FMJ SX / AP SX) и 950 выстр/мин.' },
  { id: 'meta_ak74n', weaponId: '5644bd2b4bdc2d3b4c8b4572', name: 'АК-74Н Эконом-мета (5.45x39)', role: 'Эконом', caliber: '5.45x39', desc: 'Лучшее соотношение цена/качество на старте и в середине вайпа.' },
];

let weaponUi = {
  tab: 'gunsmith', // gunsmith | meta
  search: '',
  partSearch: '',
  onlyMissingSlots: false,
  selectedPath: '', // parentPath/slotName or ''
  installed: {}, // path -> itemId
  loadedWeaponId: '',
  selectedMetaId: 'meta_rd704',
  tarkovPresets: null, // cached from tarkov.dev
  metaLoading: false,
};

export function renderWeapons(container, store) {
  const { data } = store;

  if (weaponUi.tarkovPresets === null && !weaponUi.metaLoading) {
    weaponUi.metaLoading = true;
    invoke('load_meta_builds')
      .then((res) => {
        weaponUi.tarkovPresets = res?.presets || [];
        weaponUi.metaLoading = false;
        if (weaponUi.tab === 'meta') renderWeapons(container, store);
      })
      .catch(() => {
        weaponUi.tarkovPresets = [];
        weaponUi.metaLoading = false;
      });
  }

  if (weaponUi.tab === 'meta') {
    return renderMetaBuilds(container, store);
  }

  const specs = data.weaponSpecs || [];
  const filtered = specs.filter((w) => {
    if (!weaponUi.search) return true;
    const s = weaponUi.search.toLowerCase();
    const q = data.quests.find((x) => x.id === w.questId);
    const base = data.items?.[w.weaponId];
    return (
      (q?.name || '').toLowerCase().includes(s) ||
      (base?.name || '').toLowerCase().includes(s) ||
      (w.objective || '').toLowerCase().includes(s)
    );
  });

  if (!store.selectedWeaponQuestId || !filtered.some((w) => w.questId === store.selectedWeaponQuestId)) {
    store.selectedWeaponQuestId = filtered[0]?.questId || null;
  }
  const spec = specs.find((w) => w.questId === store.selectedWeaponQuestId) || null;
  if (spec && weaponUi.loadedWeaponId !== spec.weaponId) {
    weaponUi.loadedWeaponId = spec.weaponId;
    weaponUi.installed = {};
    weaponUi.selectedPath = '';
    loadStockPreset(data, spec.weaponId);
    const buildPath = `${store.appDataDir}\\builds\\${spec.questId}.json`;
    invoke('load_weapon_build', { path: buildPath })
      .then((doc) => {
        if (doc?.parts && store.selectedWeaponQuestId === spec.questId) {
          weaponUi.installed = doc.parts;
          renderWeapons(container, store);
        }
      })
      .catch(() => {});
  }

  const quest = spec ? data.quests.find((q) => q.id === spec.questId) : null;
  const baseItem = spec ? data.items?.[spec.weaponId] : null;

  // Build slot tree for current weapon
  const slotsList = spec ? collectAllSlots(data, spec.weaponId, weaponUi.installed) : [];
  if (slotsList.length && !slotsList.some((s) => s.path === weaponUi.selectedPath)) {
    weaponUi.selectedPath = slotsList[0].path;
  }
  const activeSlot = slotsList.find((s) => s.path === weaponUi.selectedPath) || null;

  // Weight, cost & missing required count
  const getPartPrice = (iid) => {
    const mode = store.config?.activeProfile === 'pve' ? 'pve' : 'regular';
    const flea = mode === 'pve' ? store.fleaPve : store.fleaRegular;
    return flea?.items?.[iid]?.last || flea?.items?.[iid]?.average || data.items?.[iid]?.price || 0;
  };
  let totalWeight = spec ? (data.itemWeights?.[spec.weaponId] || 0) : 0;
  let totalCost = spec ? getPartPrice(spec.weaponId) : 0;
  for (const iid of Object.values(weaponUi.installed)) {
    totalWeight += data.itemWeights?.[iid] || 0;
    totalCost += getPartPrice(iid);
  }
  const missingReq = slotsList.filter((s) => s.required && !weaponUi.installed[s.path]).length;

  container.innerHTML = `
    <div class="page-workspace">
      <div class="page-header">
        <div>
          <div class="page-title">Оружейник</div>
          <div class="page-subtitle">Сборки по заданиям Механика, проверка совместимости и метовые комплектации</div>
        </div>
        <div class="header-actions">
          <div class="tabs">
            <button class="tab-btn active" data-wtab="gunsmith">Механик (${specs.length})</button>
            <button class="tab-btn" data-wtab="meta">Метовые сборки</button>
          </div>
          <input type="search" data-search class="input" id="wp-search" placeholder="Поиск квеста или оружия..." value="${esc(weaponUi.search)}" style="width:200px" />
          <button class="btn btn-sm" id="wp-save-build">Сохранить</button>
          <button class="btn btn-sm" id="wp-load-build">Загрузить</button>
          <button class="btn btn-sm" id="wp-copy-parts">Копировать</button>
          <button class="btn btn-sm" id="wp-load-preset">Штатная</button>
          <button class="btn btn-sm" id="wp-clear-parts">Сбросить</button>
        </div>
      </div>

      <div class="split-pane">
        <div class="list-pane compact">
          <div class="list-scroll">
            ${filtered
              .map((w) => {
                const q = data.quests.find((x) => x.id === w.questId);
                const item = data.items?.[w.weaponId];
                const sel = w.questId === store.selectedWeaponQuestId;
                return `
                <div class="list-row ${sel ? 'selected' : ''}" data-wq="${esc(w.questId)}">
                  <img src="${itemIconUrl(w.weaponId)}" style="width:38px;height:38px;border-radius:6px;background:var(--bg);object-fit:contain;flex-shrink:0" />
                  <div style="min-width:0;flex:1">
                    <div style="font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(q?.name || w.questId)}</div>
                    <div class="muted" style="font-size:11.5px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(item?.shortName || item?.name || w.weaponId)}</div>
                  </div>
                </div>`;
              })
              .join('')}
          </div>
        </div>

        <div class="detail-pane" style="display:flex;flex-direction:column;gap:12px">
          ${
            spec
              ? `
            <div style="display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap">
              <div style="display:flex;align-items:center;gap:12px">
                <img src="${itemIconUrl(spec.weaponId)}" style="width:64px;height:44px;border-radius:8px;background:var(--bg);border:1px solid var(--border);object-fit:contain;padding:4px" />
                <div>
                  <div style="font-size:17px;font-weight:700">${esc(quest?.name || '')} — ${esc(baseItem?.name || spec.weaponId)}</div>
                  <div class="muted" style="font-size:12px">${esc(spec.objective)}</div>
                </div>
              </div>
              <div class="header-actions">
                <span class="badge ${missingReq === 0 ? 'badge-good' : 'badge-bad'}">${missingReq === 0 ? 'Слоты заполнены' : `Не хватает слотов: ${missingReq}`}</span>
                <span class="badge badge-accent mono">${fmtRub(totalCost)}</span>
                <span class="badge mono">${totalWeight.toFixed(2)} кг</span>
                ${quest ? `<button class="btn btn-sm" id="wp-open-quest">Квест →</button>` : ''}
              </div>
            </div>

            <div class="card-alt" style="display:flex;gap:8px;flex-wrap:wrap;align-items:center">
              <span class="muted" style="font-size:11.5px">Требования:</span>
              ${(spec.stats || []).map((st) => `<span class="badge">${esc(st.stat)} ${esc(st.op)} ${st.value}</span>`).join('')}
              ${(spec.parts || []).map((pid) => `<span class="badge badge-warn">${esc(data.items?.[pid]?.shortName || pid)}</span>`).join('')}
            </div>

            <div class="weapons-workspace">
              <div class="card-alt" style="display:flex;flex-direction:column;overflow:hidden;padding:8px">
                <div style="display:flex;align-items:center;justify-content:space-between;gap:6px;margin-bottom:6px">
                  <div class="muted" style="font-size:11px;font-weight:700">СЛОТЫ (${slotsList.length})</div>
                  <button class="chip ${weaponUi.onlyMissingSlots ? 'active' : ''}" id="wp-only-missing" style="height:22px;padding:0 7px;font-size:10.5px">Только *</button>
                </div>
                <div style="flex:1;overflow-y:auto;display:flex;flex-direction:column;gap:3px">
                  ${slotsList
                    .filter((s) => !weaponUi.onlyMissingSlots || (s.required && !weaponUi.installed[s.path]))
                    .map((s) => {
                      const instId = weaponUi.installed[s.path];
                      const instItem = instId ? data.items?.[instId] : null;
                      const sel = s.path === weaponUi.selectedPath;
                      return `
                      <div class="list-row ${sel ? 'selected' : ''}" data-slot-path="${esc(s.path)}" style="padding:6px 8px;padding-left:${8 + s.depth * 12}px">
                        <div style="min-width:0;flex:1">
                          <div style="font-size:12px;font-weight:600;color:${s.required && !instId ? 'var(--bad)' : 'var(--text)'}">
                            ${s.required ? '* ' : ''}${esc(s.name)}
                          </div>
                          <div class="muted" style="font-size:11px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">
                            ${instItem ? esc(instItem.shortName || instItem.name) : '— пусто —'}
                          </div>
                        </div>
                      </div>`;
                    })
                    .join('')}
                </div>
              </div>

              <div class="card-alt" style="display:flex;flex-direction:column;overflow:hidden;padding:8px">
                <div style="display:flex;align-items:center;justify-content:space-between;gap:6px;margin-bottom:6px">
                  <div class="muted" style="font-size:11px;font-weight:700">ДЕТАЛИ ${activeSlot ? `(${activeSlot.allowed.length})` : ''}</div>
                  <input type="search" id="wp-part-search" class="input" placeholder="Фильтр..." value="${esc(weaponUi.partSearch)}" style="height:24px;width:120px;font-size:11.5px;padding:0 7px" />
                </div>
                <div style="flex:1;overflow-y:auto;display:flex;flex-direction:column;gap:3px">
                  ${
                    activeSlot
                      ? activeSlot.allowed
                          .filter((aid) => {
                            if (!weaponUi.partSearch) return true;
                            const it = data.items?.[aid];
                            const s = weaponUi.partSearch.toLowerCase();
                            return (it?.name || '').toLowerCase().includes(s) || (it?.shortName || '').toLowerCase().includes(s);
                          })
                          .map((aid) => {
                            const it = data.items?.[aid];
                            const isInst = weaponUi.installed[activeSlot.path] === aid;
                            const conflict = findConflict(data, spec.weaponId, weaponUi.installed, activeSlot.path, aid);
                            return `
                            <div class="list-row ${isInst ? 'selected' : ''}" data-install-part="${esc(aid)}" style="padding:6px 8px;opacity:${conflict ? 0.45 : 1}">
                              <img src="${itemIconUrl(aid)}" loading="lazy" style="width:26px;height:26px;object-fit:contain;background:var(--bg);border-radius:4px" />
                              <div style="min-width:0;flex:1">
                                <div style="font-size:12px;font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(it?.shortName || it?.name || aid)}</div>
                                ${conflict ? `<div style="font-size:10.5px;color:var(--bad)">Конфликт: ${esc(data.items?.[conflict]?.shortName || conflict)}</div>` : ''}
                              </div>
                              <span class="mono muted" style="font-size:10.5px">${fmtRub(getPartPrice(aid))}</span>
                              ${isInst ? '<span class="badge badge-good">✓</span>' : ''}
                            </div>`;
                          })
                          .join('')
                      : '<div class="muted">Выберите слот</div>'
                  }
                </div>
              </div>

              <div class="card-alt" style="display:flex;flex-direction:column;overflow:hidden;padding:8px">
                <div class="muted" style="font-size:11px;font-weight:700;margin-bottom:6px">ТЕКУЩАЯ СБОРКА (${Object.keys(weaponUi.installed).length})</div>
                <div style="flex:1;overflow-y:auto;display:flex;flex-direction:column;gap:4px">
                  ${Object.entries(weaponUi.installed)
                    .map(([path, iid]) => {
                      const it = data.items?.[iid];
                      return `
                      <div class="list-row" style="padding:5px 8px;justify-content:space-between">
                        <div style="min-width:0;flex:1">
                          <div style="font-size:11.5px;font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(it?.shortName || it?.name || iid)}</div>
                          <div class="muted" style="font-size:10.5px">${esc(path)}</div>
                        </div>
                        <button class="btn btn-sm" data-remove-path="${esc(path)}">✕</button>
                      </div>`;
                    })
                    .join('')}
                </div>
              </div>
            </div>
          `
              : '<div class="muted">Выберите оружие из списка слева</div>'
          }
        </div>
      </div>
    </div>
  `;

  container.querySelectorAll('[data-wtab]').forEach((btn) =>
    btn.addEventListener('click', () => {
      weaponUi.tab = btn.dataset.wtab;
      renderWeapons(container, store);
    })
  );

  const searchEl = container.querySelector('#wp-search');
  searchEl?.addEventListener('input', (e) => {
    weaponUi.search = e.target.value;
    renderWeapons(container, store);
    const next = container.querySelector('#wp-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });
  container.querySelectorAll('[data-wq]').forEach((el) =>
    el.addEventListener('click', () => {
      store.selectedWeaponQuestId = el.dataset.wq;
      renderWeapons(container, store);
    })
  );
  container.querySelector('#wp-only-missing')?.addEventListener('click', () => {
    weaponUi.onlyMissingSlots = !weaponUi.onlyMissingSlots;
    renderWeapons(container, store);
  });

  const partSearchEl = container.querySelector('#wp-part-search');
  partSearchEl?.addEventListener('input', (e) => {
    weaponUi.partSearch = e.target.value;
    renderWeapons(container, store);
    const next = container.querySelector('#wp-part-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });
  container.querySelector('#wp-save-build')?.addEventListener('click', async () => {
    if (!spec) return;
    const path = `${store.appDataDir}\\builds\\${spec.questId}.json`;
    try {
      await invoke('save_weapon_build', { path, weaponId: spec.weaponId, parts: weaponUi.installed });
      showToast('Сборка сохранена');
    } catch (e) {
      showToast('Ошибка сохранения: ' + e);
    }
  });
  container.querySelector('#wp-copy-parts')?.addEventListener('click', async () => {
    if (!spec) return;
    const base = data.items?.[spec.weaponId]?.name || spec.weaponId;
    const lines = [`OpenRaid — ${quest?.name || ''} (${base}, ~${fmtRub(totalCost)}):`];
    for (const iid of Object.values(weaponUi.installed)) {
      const it = data.items?.[iid];
      lines.push(`• ${it?.shortName || it?.name || iid} (${fmtRub(getPartPrice(iid))})`);
    }
    try {
      await navigator.clipboard.writeText(lines.join('\n'));
      showToast(`Скопировано деталей: ${Object.keys(weaponUi.installed).length}`);
    } catch {
      showToast('Не удалось скопировать');
    }
  });

  container.querySelector('#wp-load-build')?.addEventListener('click', async () => {
    if (!spec) return;
    const path = `${store.appDataDir}\\builds\\${spec.questId}.json`;
    try {
      const doc = await invoke('load_weapon_build', { path });
      if (doc?.parts) {
        weaponUi.installed = doc.parts;
        renderWeapons(container, store);
        showToast('Сохранённая сборка загружена');
      }
    } catch {
      showToast('Сохранённая сборка для этого квеста не найдена');
    }
  });
  container.querySelector('#wp-open-quest')?.addEventListener('click', () => openQuest(spec.questId));
  container.querySelector('#wp-load-preset')?.addEventListener('click', () => {
    if (!spec) return;
    weaponUi.installed = {};
    loadStockPreset(data, spec.weaponId);
    renderWeapons(container, store);
    showToast('Штатная комплектация загружена');
  });
  container.querySelector('#wp-clear-parts')?.addEventListener('click', () => {
    weaponUi.installed = {};
    renderWeapons(container, store);
  });
  container.querySelectorAll('[data-slot-path]').forEach((el) =>
    el.addEventListener('click', () => {
      weaponUi.selectedPath = el.dataset.slotPath;
      renderWeapons(container, store);
    })
  );
  container.querySelectorAll('[data-install-part]').forEach((el) =>
    el.addEventListener('click', () => {
      if (!activeSlot || !spec) return;
      const partId = el.dataset.installPart;
      const conflict = findConflict(data, spec.weaponId, weaponUi.installed, activeSlot.path, partId);
      if (conflict) {
        showToast(`Конфликт с деталью: ${data.items?.[conflict]?.shortName || conflict}`);
        return;
      }
      removePathPrefix(weaponUi.installed, activeSlot.path);
      weaponUi.installed[activeSlot.path] = partId;
      renderWeapons(container, store);
    })
  );
  container.querySelectorAll('[data-remove-path]').forEach((btn) =>
    btn.addEventListener('click', () => {
      removePathPrefix(weaponUi.installed, btn.dataset.removePath);
      renderWeapons(container, store);
    })
  );
}

function loadStockPreset(data, weaponId) {
  const parts = data.weaponPresets?.[weaponId] || [];
  const sorted = [...parts].sort((a, b) => a.slotPath.split('/').length - b.slotPath.split('/').length);
  for (const p of sorted) {
    weaponUi.installed[p.slotPath] = p.itemId;
  }
}

function removePathPrefix(installed, path) {
  for (const k of Object.keys(installed)) {
    if (k === path || k.startsWith(path + '/')) delete installed[k];
  }
}

function collectAllSlots(data, ownerId, installed, prefix = '', depth = 0, out = []) {
  if (depth > 12) return out;
  const slots = data.weaponSlots?.[ownerId] || [];
  for (const sl of slots) {
    const path = prefix ? `${prefix}/${sl.name}` : sl.name;
    out.push({ path, name: sl.name, required: sl.required, allowed: sl.allowed || [], depth });
    if (installed[path]) {
      collectAllSlots(data, installed[path], installed, path, depth + 1, out);
    }
  }
  return out;
}

function findConflict(data, rootId, installed, targetPath, candidateId) {
  const hasConflict = (a, b) => {
    const ca = data.weaponConflicts?.[a];
    if (ca && ca.includes(b)) return true;
    const cb = data.weaponConflicts?.[b];
    if (cb && cb.includes(a)) return true;
    return false;
  };
  if (hasConflict(candidateId, rootId)) return rootId;
  for (const [p, iid] of Object.entries(installed)) {
    if (p === targetPath || p.startsWith(targetPath + '/')) continue;
    if (hasConflict(candidateId, iid)) return iid;
  }
  return null;
}

function renderMetaBuilds(container, store) {
  const { data } = store;
  const mode = store.config?.activeProfile === 'pve' ? 'pve' : 'regular';
  const flea = mode === 'pve' ? store.fleaPve : store.fleaRegular;
  const getPrice = (iid) => flea?.items?.[iid]?.last || flea?.items?.[iid]?.average || data.items?.[iid]?.price || 0;

  // Combine curated meta builds + tarkov.dev presets
  const allBuilds = [
    ...CURATED_META_BUILDS.map((b) => {
      const presetParts = (data.weaponPresets?.[b.weaponId] || []).map((p) => ({ id: p.itemId, count: 1 }));
      return { ...b, source: 'Мета OpenRaid', parts: presetParts, onlinePrice: 0 };
    }),
    ...(weaponUi.tarkovPresets || []).slice(0, 80).map((p) => ({
      id: `td_${p.id}`,
      weaponId: p.properties?.baseItem?.id || p.id,
      name: p.name,
      role: 'tarkov.dev',
      caliber: p.properties?.baseItem?.shortName || '',
      desc: `Пресет из базы tarkov.dev (${p.containsItems?.length || 0} компонентов)`,
      source: 'tarkov.dev',
      onlinePrice: p.lastLowPrice || p.avg24hPrice || 0,
      parts: (p.containsItems || []).map((ci) => ({
        id: ci.item?.id,
        name: ci.item?.name,
        shortName: ci.item?.shortName,
        count: ci.count || 1,
        price: ci.item?.lastLowPrice || ci.item?.avg24hPrice || 0,
      })).filter((x) => x.id),
    })),
  ];

  const filtered = allBuilds.filter((b) => {
    if (!weaponUi.search) return true;
    const s = weaponUi.search.toLowerCase();
    return b.name.toLowerCase().includes(s) || b.role.toLowerCase().includes(s) || b.caliber.toLowerCase().includes(s);
  });

  if (!filtered.some((b) => b.id === weaponUi.selectedMetaId)) {
    weaponUi.selectedMetaId = filtered[0]?.id || '';
  }
  const sel = filtered.find((b) => b.id === weaponUi.selectedMetaId) || null;
  const selParts = sel ? sel.parts : [];
  const totalCost = sel
    ? sel.onlinePrice ||
      getPrice(sel.weaponId) + selParts.reduce((acc, p) => acc + (p.price || getPrice(p.id)) * (p.count || 1), 0)
    : 0;

  container.innerHTML = `
    <div class="page-workspace">
      <div class="page-header">
        <div>
          <div class="page-title">Оружейник — Метовые сборки</div>
          <div class="page-subtitle">Готовые сборки и пресеты с актуальными ценами Барахолки</div>
        </div>
        <div class="header-actions">
          <div class="tabs">
            <button class="tab-btn" data-wtab="gunsmith">Механик (${data.weaponSpecs?.length || 0})</button>
            <button class="tab-btn active" data-wtab="meta">Метовые сборки (${allBuilds.length})</button>
          </div>
          <input type="search" data-search class="input" id="wp-meta-search" placeholder="Поиск оружия или калибра..." value="${esc(weaponUi.search)}" style="width:200px" />
          <button class="btn btn-accent" id="wp-fetch-meta">Загрузить с tarkov.dev</button>
        </div>
      </div>

      <div class="split-pane">
        <div class="list-pane compact">
          <div class="list-scroll">
            ${filtered
              .map((b) => {
                const isSel = b.id === weaponUi.selectedMetaId;
                return `
                <div class="list-row ${isSel ? 'selected' : ''}" data-meta-id="${esc(b.id)}">
                  <img src="${itemIconUrl(b.weaponId)}" loading="lazy" style="width:40px;height:36px;border-radius:6px;background:var(--bg);object-fit:contain;flex-shrink:0" onerror="this.style.opacity=0.2" />
                  <div style="min-width:0;flex:1">
                    <div style="font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(b.name)}</div>
                    <div class="muted" style="font-size:11px">${esc(b.role)} ${b.caliber ? '· ' + esc(b.caliber) : ''}</div>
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
            <div style="display:flex;align-items:center;justify-content:space-between;gap:14px;flex-wrap:wrap;margin-bottom:14px">
              <div style="display:flex;align-items:center;gap:14px">
                <img src="${itemIconUrl(sel.weaponId)}" style="width:84px;height:56px;border-radius:10px;background:var(--bg);border:1px solid var(--border);object-fit:contain;padding:4px" />
                <div>
                  <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap">
                    <h2 style="font-size:19px;font-weight:700">${esc(sel.name)}</h2>
                    <span class="badge badge-accent">${esc(sel.role)}</span>
                    ${sel.caliber ? `<span class="badge">${esc(sel.caliber)}</span>` : ''}
                  </div>
                  <div class="muted" style="margin-top:4px">${esc(sel.desc)}</div>
                </div>
              </div>
              <div class="header-actions">
                <span class="badge badge-accent mono" style="font-size:13px">${totalCost > 0 ? fmtRub(totalCost) : 'Нет цены'}</span>
                <button class="btn btn-sm" id="wp-meta-copy">Копировать состав</button>
              </div>
            </div>

            <div style="font-weight:700;margin-bottom:8px">Компоненты сборки (${selParts.length})</div>
            <div style="display:flex;flex-direction:column;gap:6px">
              ${
                selParts.length
                  ? selParts
                      .map((p) => {
                        const it = data.items?.[p.id];
                        const pName = p.name || it?.name || p.shortName || p.id;
                        const pPrice = p.price || getPrice(p.id);
                        return `
                      <div class="list-row card-alt" data-meta-item="${esc(p.id)}">
                        <img src="${itemIconUrl(p.id)}" loading="lazy" style="width:30px;height:30px;border-radius:6px;background:var(--bg);object-fit:contain" />
                        <div style="flex:1;min-width:0">
                          <div style="font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(pName)}</div>
                          <div class="muted" style="font-size:11px">Кол-во: ${p.count || 1}</div>
                        </div>
                        <span class="mono" style="color:var(--accent)">${pPrice > 0 ? fmtRub(pPrice * (p.count || 1)) : '—'}</span>
                      </div>`;
                      })
                      .join('')
                  : '<div class="muted">Откройте базу пресетов через «Загрузить с tarkov.dev» для полного списка деталей.</div>'
              }
            </div>
          `
              : '<div class="muted">Выберите сборку слева</div>'
          }
        </div>
      </div>
    </div>
  `;

  container.querySelectorAll('[data-wtab]').forEach((btn) =>
    btn.addEventListener('click', () => {
      weaponUi.tab = btn.dataset.wtab;
      renderWeapons(container, store);
    })
  );

  const searchEl = container.querySelector('#wp-meta-search');
  searchEl?.addEventListener('input', (e) => {
    weaponUi.search = e.target.value;
    renderWeapons(container, store);
    const next = container.querySelector('#wp-meta-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });

  container.querySelectorAll('[data-meta-id]').forEach((el) =>
    el.addEventListener('click', () => {
      weaponUi.selectedMetaId = el.dataset.metaId;
      renderWeapons(container, store);
    })
  );

  container.querySelectorAll('[data-meta-item]').forEach((el) =>
    el.addEventListener('click', () => {
      if (data.items?.[el.dataset.metaItem]) openItem(el.dataset.metaItem);
    })
  );

  container.querySelector('#wp-meta-copy')?.addEventListener('click', async () => {
    if (!sel) return;
    const lines = [`OpenRaid — ${sel.name} (~${fmtRub(totalCost)}):`];
    for (const p of selParts) {
      const it = data.items?.[p.id];
      const pName = p.shortName || it?.shortName || p.name || it?.name || p.id;
      lines.push(`• ${pName} ×${p.count || 1}`);
    }
    try {
      await navigator.clipboard.writeText(lines.join('\n'));
      showToast('Состав сборки скопирован');
    } catch {
      showToast('Не удалось скопировать');
    }
  });

  container.querySelector('#wp-fetch-meta')?.addEventListener('click', async () => {
    setStatus('Загрузка пресетов оружия с tarkov.dev...');
    try {
      const res = await invoke('fetch_meta_builds');
      weaponUi.tarkovPresets = res?.presets || [];
      showToast(`Загружено пресетов с tarkov.dev: ${weaponUi.tarkovPresets.length}`);
      setStatus('Пресеты оружия обновлены');
      renderWeapons(container, store);
    } catch (e) {
      showToast('Ошибка загрузки с tarkov.dev: ' + e);
      setStatus('Ошибка загрузки пресетов');
    }
  });
}
