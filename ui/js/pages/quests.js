import { esc, fmtRub, questThumbUrl, questArtUrl, itemIconUrl, evalQuestAvailability, invoke, showModal, closeModal, showToast, captureScrolls, restoreScrolls, applyLogSyncResult, renderQuestPhotos } from '../api.js';
import { saveState, switchProfile, openMap, navigate, openWeapon, openItem, setStatus } from '../app.js';
import { mapDisplayName } from '../raidos/display.js';
import { STORY_QUEST_LINES, getStoryQuestLine } from '../raidos/storyquests.js';

// Квест → его сюжетная линия (Raid OS storyQuestIndex): questId линии и все её звенья цепочки.
const storyLineByQuestId = new Map();
for (const line of STORY_QUEST_LINES) {
  storyLineByQuestId.set(line.questId, line);
  for (const id of line.objectiveQuestIds) storyLineByQuestId.set(id, line);
}

function storyLineForQuest(q) {
  const line = storyLineByQuestId.get(q.id);
  return line ? getStoryQuestLine(line.id) : null;
}

// Кэш wiki-описаний квестов: questId -> результат get_quest_wiki_article.
const questWikiCache = new Map();

function renderQuestWikiBody(box, res) {
  if (!res || res.status !== 'ok' || !Array.isArray(res.sections) || res.sections.length === 0) {
    box.innerHTML = `<div class="qw-note">${esc(res?.reason || 'Описание недоступно')}</div>`;
    return;
  }
  const head = res.title
    ? `<div class="qw-title">${esc(res.title)}</div>`
    : '';
  const sections = res.sections
    .map((s) => {
      const h = s.heading ? `<h4>${esc(s.heading)}</h4>` : '';
      return `<section class="qw-sec">${h}<div class="qw-html">${s.html || ''}</div></section>`;
    })
    .join('');
  const src = res.sourceUrl
    ? `<div class="qw-src"><a href="#" data-open="${esc(res.sourceUrl)}">Открыть в Tarkov Wiki ↗</a></div>`
    : '';
  box.innerHTML = head + sections + src;
  const link = box.querySelector('[data-open]');
  if (link) {
    link.addEventListener('click', (e) => {
      e.preventDefault();
      window.open?.(link.dataset.open, '_blank');
    });
  }
}

async function loadQuestWiki(qid, box) {
  if (!box) return;
  if (questWikiCache.has(qid)) {
    renderQuestWikiBody(box, questWikiCache.get(qid));
    return;
  }
  box.innerHTML = '<div class="qw-note">Загружаем описание из Tarkov Wiki…</div>';
  try {
    const res = await invoke('get_quest_wiki_article', { questId: qid });
    questWikiCache.set(qid, res);
    if (box.isConnected) renderQuestWikiBody(box, res);
  } catch (err) {
    if (box.isConnected) box.innerHTML = `<div class="qw-note">${esc(String(err?.message || err))}</div>`;
  }
}

let localFilter = {
  tab: 'active', // active | available | done | all
  search: '',
  map: '',
  trader: '',
  sort: 'default', // default | level | trader | map
  avail: '',
  kappaOnly: false,
  storyOnly: false,
};

export function renderQuests(container, store) {
  const savedScrolls = captureScrolls(container);
  const { data, config, state } = store;
  if (store.questTraderFilter) {
    localFilter.trader = store.questTraderFilter;
    localFilter.tab = 'all';
    store.questTraderFilter = '';
  }
  const traders = Array.from(new Set(data.quests.map((q) => q.trader).filter(Boolean))).sort();
  const maps = Array.from(new Set(data.quests.map((q) => q.mapKey).filter(Boolean)));

  let cntActive = 0;
  let cntReady = 0;
  let cntAvail = 0;
  let cntCheck = 0;
  let cntDone = 0;
  for (const q of data.quests) {
    const st = state.questState?.[q.id] || 0;
    if (st === 1) cntActive++;
    else if (st === 3) cntReady++;
    else if (st === 2) cntDone++;
    else {
      const av = evalQuestAvailability(q, state, config, data);
      if (av.kind === 'unlocked') cntAvail++;
      else if (av.kind === 'check') cntCheck++;
    }
  }

  const filtered = data.quests.filter((q) => {
    const st = state.questState?.[q.id] || 0;
    if (localFilter.tab === 'active' && st !== 1) return false;
    if (localFilter.tab === 'ready' && st !== 3) return false;
    if (localFilter.tab === 'done' && st !== 2) return false;
    const av = evalQuestAvailability(q, state, config, data);
    if (localFilter.tab === 'available') {
      if (st !== 0 || av.kind !== 'unlocked') return false;
    }
    if (localFilter.tab === 'check' && (st !== 0 || av.kind !== 'check')) return false;
    if (localFilter.avail && av.kind !== localFilter.avail) return false;
    if (localFilter.kappaOnly && !q.isKappa) return false;
    if (localFilter.storyOnly && !storyLineByQuestId.has(q.id)) return false;
    if (localFilter.map && q.mapKey !== localFilter.map) return false;
    if (localFilter.trader && q.trader !== localFilter.trader) return false;
    if (localFilter.search) {
      const s = localFilter.search.toLowerCase();
      if (
        !q.name.toLowerCase().includes(s) &&
        !q.trader.toLowerCase().includes(s) &&
        !(q.mapName || '').toLowerCase().includes(s)
      ) {
        return false;
      }
    }
    return true;
  });

  if (localFilter.sort === 'level') {
    filtered.sort((a, b) => (a.requirements?.minLevel || a.level || 1) - (b.requirements?.minLevel || b.level || 1));
  } else if (localFilter.sort === 'trader') {
    filtered.sort((a, b) => (a.trader || '').localeCompare(b.trader || '', 'ru') || a.name.localeCompare(b.name, 'ru'));
  } else if (localFilter.sort === 'map') {
    filtered.sort((a, b) => (a.mapName || 'Я').localeCompare(b.mapName || 'Я', 'ru'));
  }

  // Сюжетный режим: группировка по линиям Raid OS (порядок 1–10), затем порядок звеньев внутри линии.
  if (localFilter.storyOnly) {
    const rank = (q) => {
      const line = storyLineByQuestId.get(q.id);
      const pos = line ? (line.questId === q.id ? 0 : line.objectiveQuestIds.indexOf(q.id)) : -1;
      return [line?.order ?? 999, pos < 0 ? 1 : pos];
    };
    filtered.sort((a, b) => rank(a)[0] - rank(b)[0] || rank(a)[1] - rank(b)[1]);
  }

  if (!store.selectedQuestId || !filtered.some((q) => q.id === store.selectedQuestId)) {
    store.selectedQuestId = filtered[0]?.id || null;
  }
  const selected = data.quests.find((q) => q.id === store.selectedQuestId) || null;

  container.innerHTML = `
    <div class="page-workspace">
      <div class="page-header">
        <div>
          <div class="page-title">Квесты</div>
          <div class="page-subtitle">Логи содержат не все квесты: проверьте список в игре и отметьте недостающие вручную. Прогресс сохраняется автоматически.</div>
        </div>
        <div class="header-actions">
          <button class="btn btn-sm btn-accent" id="q-wizard-btn" title="Быстрая настройка активных квестов и цепочек">Мастер настройки</button>
          <button class="btn btn-sm" id="q-sync-logs" title="Найти события в доступных логах EFT. Логи могут быть неполными и содержать старые события.">Синхр. логи</button>
          <div class="chips" id="q-profile-chips">
            ${['pvp', 'pve', 'spt']
              .map(
                (m) =>
                  `<button class="chip ${config.activeProfile === m ? 'active' : ''}" data-prof="${m}">${m.toUpperCase()}</button>`
              )
              .join('')}
          </div>
          <div class="card-alt" style="display:flex;align-items:center;gap:8px;padding:4px 10px">
            <span class="muted">Ур.</span>
            <button class="btn btn-sm" id="q-lvl-dec">−</button>
            <strong class="mono" style="min-width:22px;text-align:center">${state.characterLevel || 0}</strong>
            <button class="btn btn-sm" id="q-lvl-inc">+</button>
            <button class="btn btn-sm" id="q-faction-btn">${esc(state.characterFaction || 'Любая')}</button>
            <button class="btn btn-sm" id="q-traders-btn">Торговцы</button>
          </div>
        </div>
      </div>

      <div class="toolbar-row">
        <div class="tabs">
          <button class="tab-btn ${localFilter.tab === 'active' ? 'active' : ''}" data-qtab="active">Активные <span class="tab-count">(${cntActive})</span></button>
          <button class="tab-btn ${localFilter.tab === 'ready' ? 'active' : ''}" data-qtab="ready">К сдаче <span class="tab-count">(${cntReady})</span></button>
          <button class="tab-btn ${localFilter.tab === 'available' ? 'active' : ''}" data-qtab="available">Доступные <span class="tab-count">(${cntAvail})</span></button>
          <button class="tab-btn ${localFilter.tab === 'check' ? 'active' : ''}" data-qtab="check" title="Недостаточно данных, чтобы подтвердить доступность">Проверить <span class="tab-count">(${cntCheck})</span></button>
          <button class="tab-btn ${localFilter.tab === 'done' ? 'active' : ''}" data-qtab="done">Выполнены <span class="tab-count">(${cntDone})</span></button>
          <button class="tab-btn ${localFilter.tab === 'all' ? 'active' : ''}" data-qtab="all">Все <span class="tab-count">(${data.quests.length})</span></button>
        </div>

        <div class="header-actions">
          <input type="search" data-search class="input" id="q-search" placeholder="Поиск квеста..." value="${esc(localFilter.search)}" style="width:185px;min-width:140px;flex:1 1 160px" />
          <select class="select" id="q-map-filter">
            <option value="">Все карты</option>
            ${maps.map((m) => `<option value="${esc(m)}" ${localFilter.map === m ? 'selected' : ''}>${esc(mapDisplayName(data, m))}</option>`).join('')}
          </select>
          <select class="select" id="q-trader-filter">
            <option value="">Все торговцы</option>
            ${traders.map((t) => `<option value="${esc(t)}" ${localFilter.trader === t ? 'selected' : ''}>${esc(t)}</option>`).join('')}
          </select>
          <select class="select" id="q-sort-filter" title="Сортировка">
            <option value="default" ${localFilter.sort === 'default' ? 'selected' : ''}>По порядку</option>
            <option value="level" ${localFilter.sort === 'level' ? 'selected' : ''}>По уровню ↑</option>
            <option value="trader" ${localFilter.sort === 'trader' ? 'selected' : ''}>По торговцу</option>
            <option value="map" ${localFilter.sort === 'map' ? 'selected' : ''}>По локации</option>
          </select>
          <button class="chip ${localFilter.kappaOnly ? 'active' : ''}" id="q-kappa-btn">★ Каппа</button>
          <button class="chip ${localFilter.storyOnly ? 'active' : ''}" id="q-story-btn" title="Сюжетные линии Raid OS: 10 линий, сортировка по порядку">Сюжетные</button>
        </div>
      </div>

      <div class="split-pane">
        <div class="list-pane">
          <div style="padding:8px 12px;border-bottom:1px solid var(--border);font-size:12px" class="muted">
            Найдено: <strong>${filtered.length}</strong>
          </div>
          <div class="list-scroll" id="q-list">
            ${
              filtered.length
                ? filtered
                    .map((q) => {
                      const st = state.questState?.[q.id] || 0;
                      const isSel = q.id === store.selectedQuestId;
                      const doneObj = (q.objectives || []).filter((o) => {
                        const cur = state.objectiveState?.[`${q.id}.${o.id}`] || 0;
                        return cur >= Math.max(1, o.count);
                      }).length;
                      const totObj = q.objectives?.length || 0;
                      const badge =
                        st === 2
                          ? '<span class="badge badge-good">Выполнен</span>'
                          : st === 3
                          ? '<span class="badge badge-warn">Сдать</span>'
                          : st === 1
                          ? '<span class="badge badge-accent">Активен</span>'
                          : '';
                      return `
                  <div class="list-row quest-row ${isSel ? 'selected' : ''}" data-qid="${esc(q.id)}" tabindex="0" role="button" aria-pressed="${isSel}">
                    <div class="qthumb" title="Иллюстрация задания"><span>▣</span><img class="qart" src="${questArtUrl(q.id)}" loading="lazy" alt="" onerror="this.remove()" /></div>
                    <div class="qbody">
                      <div class="qhead">
                        ${q.isKappa ? '<span class="qkappa" title="Каппа-квест">★</span>' : ''}
                        <strong>${esc(q.name)}</strong>
                      </div>
                      <div class="qmeta"><span>${esc(q.trader)}</span><span>${esc(q.mapName || 'Любая')}</span>${totObj ? `<span>${doneObj}/${totObj}</span>` : ''}</div>
                    </div>
                    ${badge}
                    <button class="icon-btn qquick" data-quick-qst="${esc(q.id)}" title="${st === 1 ? 'Отметить готовым к сдаче' : st === 3 ? 'Отметить выполненным' : st === 2 ? 'Сбросить статус' : 'Взять в активные'}">
                      ${st === 1 ? '→' : st === 3 ? '✓' : st === 2 ? '↺' : '▶'}
                    </button>
                  </div>`;
                    })
                    .join('')
                : '<div class="empty-state"><svg width="34" height="34" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="11" cy="11" r="7" /><path d="M21 21l-4.3-4.3" /><path d="M8.5 11h5" /></svg><div class="empty-state-title">Квесты по фильтру не найдены</div><div class="empty-state-note">Измените поиск, карту или торговца — либо сбросьте все фильтры.</div><button class="btn btn-sm" id="q-reset-filters">Сбросить фильтры</button></div>'
            }
          </div>
        </div>

        <div class="detail-pane" id="q-detail">
          ${selected ? renderQuestDetail(selected, store) : '<div class="muted">Выберите квест из списка слева</div>'}
        </div>
      </div>
    </div>
  `;

  // Bind controls
  container.querySelector('#q-wizard-btn')?.addEventListener('click', () => openQuestWizard(store, () => renderQuests(container, store)));

  container.querySelector('#q-sync-logs')?.addEventListener('click', async () => {
    try {
      const res = await invoke('sync_logs', { logsPath: config.logsPath || '' });
      const { direct, total } = applyLogSyncResult(store, res);
      if (total > 0) await saveState();
      const totalFound = res.updatedQuests?.length || 0;
      showToast(`Сессий: ${res.pushFilesScanned || 0} · Событий квестов: ${totalFound} · Добавлено: ${direct}`);
      setStatus(`Синхронизация логов: +${total} (${res.pushFilesScanned || 0} сессий)`);
      renderQuests(container, store);
    } catch (e) {
      showToast(String(e));
    }
  });

  container.querySelectorAll('[data-quick-qst]').forEach((btn) => {
    btn.addEventListener('click', (e) => {
      e.stopPropagation();
      const qid = btn.dataset.quickQst;
      const cur = state.questState?.[qid] || 0;
      if (cur === 0) state.questState[qid] = 1;
      else if (cur === 1) state.questState[qid] = 3;
      else if (cur === 3) state.questState[qid] = 2;
      else delete state.questState[qid];
      saveState();
      renderQuests(container, store);
    });
  });

  container.querySelectorAll('[data-prof]').forEach((b) =>
    b.addEventListener('click', () => switchProfile(b.dataset.prof))
  );
  container.querySelector('#q-lvl-dec')?.addEventListener('click', () => {
    state.characterLevel = Math.max(0, (state.characterLevel || 0) - 1);
    saveState();
    renderQuests(container, store);
  });
  container.querySelector('#q-lvl-inc')?.addEventListener('click', () => {
    state.characterLevel = Math.min(79, (state.characterLevel || 0) + 1);
    saveState();
    renderQuests(container, store);
  });
  container.querySelector('#q-faction-btn')?.addEventListener('click', () => {
    const order = ['', 'USEC', 'BEAR'];
    const idx = order.indexOf(state.characterFaction || '');
    state.characterFaction = order[(idx + 1) % order.length];
    saveState();
    renderQuests(container, store);
  });
  container.querySelector('#q-traders-btn')?.addEventListener('click', () => openTradersModal(store, () => renderQuests(container, store)));

  container.querySelectorAll('[data-qtab]').forEach((b) =>
    b.addEventListener('click', () => {
      localFilter.tab = b.dataset.qtab;
      renderQuests(container, store);
    })
  );
  const searchEl = container.querySelector('#q-search');
  searchEl?.addEventListener('input', (e) => {
    localFilter.search = e.target.value;
    renderQuests(container, store);
    const next = container.querySelector('#q-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });
  container.querySelector('#q-map-filter')?.addEventListener('change', (e) => {
    localFilter.map = e.target.value;
    renderQuests(container, store);
  });
  container.querySelector('#q-trader-filter')?.addEventListener('change', (e) => {
    localFilter.trader = e.target.value;
    renderQuests(container, store);
  });
  container.querySelector('#q-sort-filter')?.addEventListener('change', (e) => {
    localFilter.sort = e.target.value;
    renderQuests(container, store);
  });
  container.querySelector('#q-kappa-btn')?.addEventListener('click', () => {
    localFilter.kappaOnly = !localFilter.kappaOnly;
    renderQuests(container, store);
  });
  container.querySelector('#q-story-btn')?.addEventListener('click', () => {
    localFilter.storyOnly = !localFilter.storyOnly;
    renderQuests(container, store);
  });

  container.querySelector('#q-reset-filters')?.addEventListener('click', () => {
    localFilter.search = '';
    localFilter.map = '';
    localFilter.trader = '';
    localFilter.kappaOnly = false;
    localFilter.storyOnly = false;
    renderQuests(container, store);
  });

  container.querySelectorAll('[data-qid]').forEach((row) => {
    row.addEventListener('click', () => {
      store.selectedQuestId = row.dataset.qid;
      renderQuests(container, store);
    });
    row.addEventListener('keydown', (e) => {
      if (e.key !== 'Enter' && e.key !== ' ') return;
      if (e.target !== row) return;
      e.preventDefault();
      store.selectedQuestId = row.dataset.qid;
      renderQuests(container, store);
    });
  });

  if (selected) bindQuestDetailActions(container, selected, store);
  restoreScrolls(container, savedScrolls);
}

function renderQuestDetail(q, store) {
  const { data, config, state } = store;
  const st = state.questState?.[q.id] || 0;
  const av = evalQuestAvailability(q, state, config, data);
  const isGunsmith = data.weaponSpecs.some((w) => w.questId === q.id);
  const inRoute = state.selectedRouteQuests?.includes(q.id);
  const doneObjCount = (q.objectives || []).filter((o) => (state.objectiveState?.[`${q.id}.${o.id}`] || 0) >= Math.max(1, o.count || 1)).length;
  const totObjCount = q.objectives?.length || 0;
  const objPct = totObjCount ? Math.round((doneObjCount / totObjCount) * 100) : 0;
  const reqKeys = Array.from(
    new Set((q.objectives || []).flatMap((o) => o.requiredKeyIds || []))
  );

  const incompletePrereqs = new Set();
  const collectPrereqs = (qid) => {
    const x = data.quests.find((item) => item.id === qid);
    if (!x) return;
    for (const pr of x.requirements?.prereqs || []) {
      if ((state.questState?.[pr.questId] || 0) !== 2 && !incompletePrereqs.has(pr.questId)) {
        incompletePrereqs.add(pr.questId);
        collectPrereqs(pr.questId);
      }
    }
  };
  collectPrereqs(q.id);

  const prereqHtml = (q.requirements?.prereqs || [])
    .map((pr) => {
      const pq = data.quests.find((x) => x.id === pr.questId);
      const done = (state.questState?.[pr.questId] || 0) === 2;
      return `<button class="chip ${done ? 'active' : ''}" data-jump-quest="${esc(pr.questId)}">${done ? '✓ ' : ''}${esc(pq ? pq.name : pr.questId)}</button>`;
    })
    .join('');

  const unlocksHtml = data.quests
    .filter((other) => (other.requirements?.prereqs || []).some((pr) => pr.questId === q.id))
    .slice(0, 12)
    .map((uq) => {
      const ust = state.questState?.[uq.id] || 0;
      return `<button class="chip ${ust === 2 ? 'active' : ''}" data-jump-quest="${esc(uq.id)}">${ust === 2 ? '✓ ' : ''}${esc(uq.name)}</button>`;
    })
    .join('');

  return `
    <div class="quest-detail-head">
      <div class="quest-detail-head-main">
        <img class="quest-art" src="${questArtUrl(q.id)}" alt="" onerror="this.outerHTML='<div class=&quot;quest-art-fallback&quot;>Нет иллюстрации</div>'" />
        <img class="quest-trader-icon" src="${questThumbUrl(q, data)}" title="Торговец: ${esc(q.trader)}" alt="Торговец" />
        <div class="quest-detail-head-text">
          <div class="qhead qhead-detail">
            <h2 class="quest-title">${esc(q.name)}</h2>
            ${q.isKappa ? '<span class="badge badge-warn">★ Каппа</span>' : ''}
            ${(() => { const line = storyLineForQuest(q); return line ? `<span class="badge badge-accent" title="Сюжетная линия Raid OS №${line.order}">Сюжет: ${esc(line.name)}</span>` : ''; })()}
            ${q.isPartial ? '<span class="badge" title="Источник дал неполные условия — проверьте в игре">Данные частичные</span>' : ''}
          </div>
          <div class="muted quest-detail-meta">
            ${esc(q.trader)} · ${esc(q.mapName || 'Любая локация')} · Ур. ${q.requirements?.minLevel || q.level || 1}+
          </div>
        </div>
      </div>
      <div class="header-actions">
        <button class="btn btn-sm ${inRoute ? 'btn-accent' : ''}" id="qd-toggle-route">${inRoute ? '✓ В маршруте' : '+ В маршрут'}</button>
        ${q.mapKey && q.mapKey !== 'any' ? `<button class="btn btn-sm" id="qd-open-map">На карте</button>` : ''}
        ${isGunsmith ? `<button class="btn btn-sm btn-accent" id="qd-open-weapon">Сборка оружия</button>` : ''}
        <button class="btn btn-sm" id="qd-open-prep">В подготовку</button>
      </div>
    </div>

    ${
      st === 0 && av.kind !== 'unlocked'
        ? `<div class="card-alt" style="margin-bottom:14px;border-color:${av.kind === 'locked' ? 'var(--bad)' : 'var(--warn)'}">
             <strong style="color:${av.kind === 'locked' ? 'var(--bad)' : 'var(--warn)'}">${av.kind === 'locked' ? 'Заблокировано' : 'Проверьте условия'}:</strong>
             <span class="muted">${esc(av.reasons.join(' · '))}</span>
           </div>`
        : ''
    }

    <div class="card-alt" style="margin-bottom:14px;display:flex;align-items:center;justify-content:space-between;gap:10px;flex-wrap:wrap">
      <span class="muted">Статус задания:</span>
      <div class="header-actions">
        <button class="btn btn-sm ${st === 1 ? 'btn-accent' : ''}" data-set-qst="1">Активен</button>
        <button class="btn btn-sm ${st === 3 ? 'btn-accent' : ''}" data-set-qst="3">Готов к сдаче</button>
        <button class="btn btn-sm ${st === 2 ? 'btn-good' : ''}" data-set-qst="2">Выполнен</button>
        <button class="btn btn-sm" data-set-qst="0">Сбросить</button>
      </div>
    </div>

    ${
      prereqHtml
        ? `<div style="margin-bottom:12px">
             <div style="display:flex;align-items:center;justify-content:space-between;margin-bottom:6px;gap:8px">
               <span class="muted" style="font-size:11.5px">Предыдущие квесты:</span>
               ${incompletePrereqs.size > 0 ? `<button class="btn btn-sm" id="qd-complete-prereqs" style="height:22px;font-size:11px">✓ Закрыть все предыдущие (${incompletePrereqs.size})</button>` : ''}
             </div>
             <div class="chips">${prereqHtml}</div>
           </div>`
        : ''
    }
    ${unlocksHtml ? `<div style="margin-bottom:14px"><div class="muted" style="font-size:11.5px;margin-bottom:6px">Открывает квесты:</div><div class="chips">${unlocksHtml}</div></div>` : ''}

    ${q.description ? `<div class="card-alt" style="margin-bottom:14px;font-size:12.5px;line-height:1.55;color:var(--text)">${esc(q.description)}</div>` : ''}

    <details class="qw" id="qd-wiki">
      <summary>Wiki: описание и прохождение</summary>
      <div class="qw-body" id="qd-wiki-body"><div class="qw-note">Раскройте, чтобы загрузить полное описание из Tarkov Wiki.</div></div>
    </details>

    <div style="display:flex;align-items:center;justify-content:space-between;margin-bottom:8px;gap:8px">
      <span style="font-weight:700">Цели задания (${doneObjCount}/${totObjCount})</span>
      <div style="display:flex;align-items:center;gap:8px">
        ${totObjCount ? `<span class="mono muted" style="font-size:11.5px">${objPct}%</span>` : ''}
        ${totObjCount > 1 ? `<button class="btn btn-sm" id="qd-complete-all-obj">${doneObjCount === totObjCount ? 'Снять все' : 'Все цели ✓'}</button>` : ''}
      </div>
    </div>
    ${totObjCount ? `<div class="progress-track" style="height:5px;margin-bottom:10px"><div class="progress-fill" style="width:${objPct}%"></div></div>` : ''}
    <div style="display:flex;flex-direction:column;gap:8px;margin-bottom:16px">
      ${(q.objectives || [])
        .map((obj) => {
          const key = `${q.id}.${obj.id}`;
          const target = Math.max(1, obj.count || 1);
          const cur = state.objectiveState?.[key] || 0;
          const done = cur >= target;
          const mapBtn = obj.mapKeys?.length
            ? `<button class="btn btn-sm" data-obj-map="${esc(obj.mapKeys[0])}" data-obj-id="${esc(obj.id)}">На карте</button>`
            : '';
          const keysText = (obj.requiredKeyIds || [])
            .map((kid) => data.items?.[kid]?.shortName || kid)
            .join(', ');
          return `
          <div class="card-alt" style="display:flex;align-items:center;gap:10px;border-color:${done ? 'color-mix(in srgb, var(--good) 45%, var(--border))' : 'var(--border)'}">
            <input class="qcheck" type="checkbox" data-obj-chk="${esc(key)}" data-obj-target="${target}" ${done ? 'checked' : ''} />
            <div style="flex:1;min-width:0">
              <div style="${done ? 'text-decoration:line-through;opacity:0.65' : ''}">${esc(obj.text)}</div>
              <div class="muted" style="font-size:11.5px;margin-top:2px">
                ${obj.foundInRaid ? '<span class="badge badge-warn">FIR</span> ' : ''}
                ${obj.optional ? '<span class="badge">Необязательно</span> ' : ''}
                ${keysText ? `🔑 ${esc(keysText)}` : ''}
              </div>
            </div>
            ${
              target > 1
                ? `<div style="display:flex;align-items:center;gap:4px">
                     <button class="btn btn-sm" data-obj-dec="${esc(key)}">−</button>
                     <span class="mono" style="min-width:44px;text-align:center">${cur}/${target}</span>
                     <button class="btn btn-sm" data-obj-inc="${esc(key)}" data-obj-target="${target}">+</button>
                   </div>`
                : ''
            }
            ${mapBtn}
          </div>`;
        })
        .join('')}
    </div>
    ${
      reqKeys.length
        ? `<div style="font-weight:700;margin-bottom:8px">🔑 Нужные ключи (${reqKeys.length})</div>
           <div class="chips" style="gap:8px;margin-bottom:14px">
             ${reqKeys
               .map((kid) => {
                 const item = data.items?.[kid];
                 const mode = config?.activeProfile === 'pve' ? 'pve' : 'regular';
                 const flea = mode === 'pve' ? store.fleaPve : store.fleaRegular;
                 const price = flea?.items?.[kid]?.last || flea?.items?.[kid]?.average || item?.price || 0;
                 return `
                 <button class="card-alt" data-qd-item="${esc(kid)}" style="display:flex;align-items:center;gap:8px;padding:6px 10px;cursor:pointer;color:var(--text);font-family:inherit">
                   <img src="${itemIconUrl(kid)}" style="width:26px;height:26px;border-radius:5px;background:var(--bg);object-fit:contain" />
                   <span style="font-size:12px;font-weight:600">${esc(item?.shortName || item?.name || kid)}</span>
                   ${price ? `<span class="badge mono">${fmtRub(price)}</span>` : ''}
                 </button>`;
               })
               .join('')}
           </div>`
        : ''
    }
    ${
      q.items?.length
        ? `<div style="font-weight:700;margin-bottom:8px">Требуемые предметы (${q.items.length})</div>
           <div class="chips" style="gap:8px;margin-bottom:14px">
             ${q.items
               .map((it) => {
                 const item = data.items?.[it.itemId];
                 return `
                 <button class="card-alt" data-qd-item="${esc(it.itemId)}" style="display:flex;align-items:center;gap:8px;padding:6px 10px;cursor:pointer;color:var(--text);font-family:inherit">
                   <img src="${itemIconUrl(it.itemId)}" style="width:26px;height:26px;border-radius:5px;background:var(--bg);object-fit:contain" />
                   <span style="font-size:12px;font-weight:600">${esc(item?.shortName || item?.name || it.itemId)}</span>
                   <span class="badge">×${it.count || 1}</span>
                 </button>`;
               })
               .join('')}
           </div>`
        : ''
    }
    <div class="qfoot" id="qd-wiki-photos"></div>
  `;
}

function bindQuestDetailActions(container, q, store) {
  const { state, raidPrep } = store;
  container.querySelectorAll('[data-set-qst]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const st = Number(btn.dataset.setQst);
      if (st === 0) delete state.questState[q.id];
      else state.questState[q.id] = st;
      saveState();
      renderQuests(container, store);
    });
  });

  container.querySelector('#qd-complete-prereqs')?.addEventListener('click', () => {
    const visited = new Set();
    const markTree = (qid) => {
      const x = store.data.quests.find((item) => item.id === qid);
      if (!x) return;
      for (const pr of x.requirements?.prereqs || []) {
        if (!visited.has(pr.questId)) {
          visited.add(pr.questId);
          state.questState[pr.questId] = 2;
          markTree(pr.questId);
        }
      }
    };
    markTree(q.id);
    saveState();
    renderQuests(container, store);
    showToast(`Закрыто предыдущих квестов: ${visited.size}`);
  });

  container.querySelectorAll('[data-jump-quest]').forEach((btn) => {
    btn.addEventListener('click', () => {
      localFilter.tab = 'all';
      localFilter.search = '';
      localFilter.map = '';
      localFilter.trader = '';
      localFilter.kappaOnly = false;
      localFilter.avail = '';
      store.selectedQuestId = btn.dataset.jumpQuest;
      renderQuests(container, store);
    });
  });

  container.querySelectorAll('[data-obj-chk]').forEach((chk) => {
    chk.addEventListener('change', () => {
      const key = chk.dataset.objChk;
      const target = Number(chk.dataset.objTarget) || 1;
      if (chk.checked) state.objectiveState[key] = target;
      else delete state.objectiveState[key];
      saveState();
      renderQuests(container, store);
    });
  });

  container.querySelectorAll('[data-obj-dec]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const key = btn.dataset.objDec;
      const cur = Math.max(0, (state.objectiveState[key] || 0) - 1);
      if (cur === 0) delete state.objectiveState[key];
      else state.objectiveState[key] = cur;
      saveState();
      renderQuests(container, store);
    });
  });

  container.querySelectorAll('[data-obj-inc]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const key = btn.dataset.objInc;
      const target = Number(btn.dataset.objTarget) || 1;
      state.objectiveState[key] = Math.min(target, (state.objectiveState[key] || 0) + 1);
      saveState();
      renderQuests(container, store);
    });
  });

  container.querySelectorAll('[data-obj-map]').forEach((btn) => {
    btn.addEventListener('click', () => openMap(btn.dataset.objMap, { focusQuest: q.name, focusObjectiveId: btn.dataset.objId }));
  });

  container.querySelector('#qd-complete-all-obj')?.addEventListener('click', () => {
    const allDone = (q.objectives || []).every((o) => (state.objectiveState?.[`${q.id}.${o.id}`] || 0) >= Math.max(1, o.count || 1));
    for (const o of q.objectives || []) {
      const k = `${q.id}.${o.id}`;
      if (allDone) delete state.objectiveState[k];
      else state.objectiveState[k] = Math.max(1, o.count || 1);
    }
    saveState();
    renderQuests(container, store);
  });

  container.querySelector('#qd-toggle-route')?.addEventListener('click', () => {
    const set = new Set(state.selectedRouteQuests || []);
    if (set.has(q.id)) set.delete(q.id);
    else set.add(q.id);
    state.selectedRouteQuests = Array.from(set);
    saveState();
    renderQuests(container, store);
  });
  container.querySelectorAll('[data-qd-item]').forEach((btn) => {
    btn.addEventListener('click', () => openItem(btn.dataset.qdItem));
  });
  container.querySelector('#qd-open-map')?.addEventListener('click', () => openMap(q.mapKey, { focusQuest: q.name }));
  container.querySelector('#qd-open-weapon')?.addEventListener('click', () => openWeapon(q.id));
  container.querySelector('#qd-open-prep')?.addEventListener('click', () => {
    if (q.mapKey && q.mapKey !== 'any') raidPrep.selectedMap = q.mapKey;
    raidPrep.selectedQuests = Array.from(new Set([...(raidPrep.selectedQuests || []), q.id]));
    navigate('prep');
  });

  const photoBox = container.querySelector('#qd-wiki-photos');
  renderQuestPhotos(photoBox, q.id, q.name);

  const wikiBox = container.querySelector('#qd-wiki-body');
  const wikiDetails = container.querySelector('#qd-wiki');
  if (wikiBox && wikiDetails) {
    if (questWikiCache.has(q.id)) renderQuestWikiBody(wikiBox, questWikiCache.get(q.id));
    wikiDetails.addEventListener('toggle', () => {
      if (wikiDetails.open) loadQuestWiki(q.id, wikiBox);
    });
  }
}

function openQuestWizard(store, onSaved) {
  const { data, state } = store;
  const traders = Array.from(new Set(data.quests.map((q) => q.trader).filter(Boolean))).sort();
  let curTrader = traders[0] || '';
  let qSearch = '';
  const picked = new Set(
    data.quests.filter((q) => (state.questState?.[q.id] || 0) === 1 || (state.questState?.[q.id] || 0) === 3).map((q) => q.id)
  );

  const renderWizardBody = (root) => {
    const list = data.quests.filter((q) => {
      if (curTrader && q.trader !== curTrader) return false;
      if (qSearch && !q.name.toLowerCase().includes(qSearch.toLowerCase())) return false;
      return true;
    });
    const listEl = root.querySelector('#qw-list');
    if (listEl) {
      listEl.innerHTML = list
        .map(
          (q) => `
        <label class="list-row card-alt" style="padding:7px 10px;cursor:pointer">
          <input type="checkbox" data-qw-id="${esc(q.id)}" ${picked.has(q.id) ? 'checked' : ''} />
          <div style="flex:1;min-width:0">
            <div style="font-weight:600;font-size:12.5px">${esc(q.name)}</div>
            <div class="muted" style="font-size:11px">Ур. ${q.requirements?.minLevel || q.level || 1}+ · ${esc(q.mapName || 'Любая')}</div>
          </div>
        </label>`
        )
        .join('');
      listEl.querySelectorAll('[data-qw-id]').forEach((chk) => {
        chk.addEventListener('change', () => {
          if (chk.checked) picked.add(chk.dataset.qwId);
          else picked.delete(chk.dataset.qwId);
          const cntEl = root.querySelector('#qw-count');
          if (cntEl) cntEl.textContent = `Выбрано активных: ${picked.size}`;
        });
      });
    }
  };

  showModal({
    title: 'Мастер настройки текущих квестов',
    bodyHtml: `
      <div class="muted" style="font-size:12px;margin-bottom:10px">
        Отметьте квесты, которые у вас <strong>сейчас активны</strong> в игре. Все предыдущие квесты по цепочке закроются автоматически!
      </div>
      <div style="display:flex;gap:8px;margin-bottom:10px;flex-wrap:wrap">
        <select id="qw-trader" class="select" style="flex:1">
          ${traders.map((t) => `<option value="${esc(t)}">${esc(t)}</option>`).join('')}
        </select>
        <input type="search" id="qw-search" class="input" placeholder="Поиск квеста..." style="flex:1" />
      </div>
      <div id="qw-list" style="display:flex;flex-direction:column;gap:5px;max-height:340px;overflow-y:auto"></div>
    `,
    footerHtml: `
      <span id="qw-count" class="muted" style="margin-right:auto;font-size:12px">Выбрано активных: ${picked.size}</span>
      <button class="btn" id="qw-cancel">Отмена</button>
      <button class="btn btn-accent" id="qw-apply">Применить и закрыть предыдущие</button>
    `,
    onMount: (root) => {
      renderWizardBody(root);
      root.querySelector('#qw-trader')?.addEventListener('change', (e) => {
        curTrader = e.target.value;
        renderWizardBody(root);
      });
      root.querySelector('#qw-search')?.addEventListener('input', (e) => {
        qSearch = e.target.value;
        renderWizardBody(root);
      });
      root.querySelector('#qw-cancel')?.addEventListener('click', closeModal);
      root.querySelector('#qw-apply')?.addEventListener('click', () => {
        const markPrereqs = (qid, visited) => {
          const x = data.quests.find((item) => item.id === qid);
          if (!x) return;
          for (const pr of x.requirements?.prereqs || []) {
            if (!visited.has(pr.questId)) {
              visited.add(pr.questId);
              if (!picked.has(pr.questId)) {
                state.questState[pr.questId] = 2;
              }
              markPrereqs(pr.questId, visited);
            }
          }
        };
        const visited = new Set();
        for (const qid of picked) {
          state.questState[qid] = 1;
          markPrereqs(qid, visited);
        }
        saveState();
        closeModal();
        showToast(`Настроено: ${picked.size} активных, закрыто ${visited.size} предыдущих`);
        if (onSaved) onSaved();
      });
    },
  });
}

function openTradersModal(store, onSaved) {
  const traders = Object.keys(store.data.traders || {});
  const bodyHtml = `
    <div style="display:grid;grid-template-columns:1fr 1fr;gap:10px">
      ${traders
        .map((t) => {
          const ll = store.state.traderLoyalty?.[t] || 1;
          return `
          <div class="card-alt" style="display:flex;align-items:center;justify-content:space-between">
            <span>${esc(t)}</span>
            <select class="select" data-trader-ll="${esc(t)}" style="width:84px">
              ${[1, 2, 3, 4].map((v) => `<option value="${v}" ${ll === v ? 'selected' : ''}>LL ${v}</option>`).join('')}
            </select>
          </div>`;
        })
        .join('')}
    </div>
    ${
      reqKeys.length
        ? `<div style="font-weight:700;margin-bottom:8px">🔑 Нужные ключи (${reqKeys.length})</div>
           <div class="chips" style="gap:8px;margin-bottom:14px">
             ${reqKeys
               .map((kid) => {
                 const item = data.items?.[kid];
                 const mode = config?.activeProfile === 'pve' ? 'pve' : 'regular';
                 const flea = mode === 'pve' ? store.fleaPve : store.fleaRegular;
                 const price = flea?.items?.[kid]?.last || flea?.items?.[kid]?.average || item?.price || 0;
                 return `
                 <button class="card-alt" data-qd-item="${esc(kid)}" style="display:flex;align-items:center;gap:8px;padding:6px 10px;cursor:pointer;color:var(--text);font-family:inherit">
                   <img src="${itemIconUrl(kid)}" style="width:26px;height:26px;border-radius:5px;background:var(--bg);object-fit:contain" />
                   <span style="font-size:12px;font-weight:600">${esc(item?.shortName || item?.name || kid)}</span>
                   ${price ? `<span class="badge mono">${fmtRub(price)}</span>` : ''}
                 </button>`;
               })
               .join('')}
           </div>`
        : ''
    }
    ${
      q.items?.length
        ? `<div style="font-weight:700;margin-bottom:8px">Требуемые предметы (${q.items.length})</div>
           <div class="chips" style="gap:8px;margin-bottom:14px">
             ${q.items
               .map((it) => {
                 const item = data.items?.[it.itemId];
                 return `
                 <button class="card-alt" data-qd-item="${esc(it.itemId)}" style="display:flex;align-items:center;gap:8px;padding:6px 10px;cursor:pointer;color:var(--text);font-family:inherit">
                   <img src="${itemIconUrl(it.itemId)}" style="width:26px;height:26px;border-radius:5px;background:var(--bg);object-fit:contain" />
                   <span style="font-size:12px;font-weight:600">${esc(item?.shortName || item?.name || it.itemId)}</span>
                   <span class="badge">×${it.count || 1}</span>
                 </button>`;
               })
               .join('')}
           </div>`
        : ''
    }
  `;
  showModal({
    title: 'Уровни лояльности торговцев',
    bodyHtml,
    footerHtml: '<button class="btn btn-accent" id="tm-save">Сохранить</button>',
    onMount: (root) => {
      root.querySelector('#tm-save')?.addEventListener('click', () => {
        root.querySelectorAll('[data-trader-ll]').forEach((sel) => {
          store.state.traderLoyalty[sel.dataset.traderLl] = Number(sel.value);
        });
        saveState();
        closeModal();
        showToast('Лояльность торговцев сохранена');
        if (onSaved) onSaved();
      });
    },
  });
}
