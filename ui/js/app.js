import { invoke, listen, showToast, showModal, closeModal, esc, itemIconUrl, questThumbUrl, mapThumbUrl, applyLogSyncResult } from './api.js';
import { renderOverview } from './pages/overview.js';
import { leaveMap, renderMaps, renderMinimapOverlay, updateMinimapDynamic } from './pages/maps.js';
import { renderSquad } from './pages/squad.js';
import { renderPrep } from './pages/prep.js';
import { renderQuests } from './pages/quests.js';
import { renderItems, revealCatalogItem } from './pages/items.js';
import { renderKappa } from './pages/kappa.js';
import { renderBosses } from './pages/bosses.js';
import { renderWeapons } from './pages/weapons.js';
import { renderHideout } from './pages/hideout.js';
import { renderSettings } from './pages/settings.js';

import { leavePositionRoom, publishLivePosition, validateLiveContext } from './live-positions.js';
import { rankQuickSearch } from './quick-search.js';
import { mapDisplayName } from './raidos/display.js';
import { showQuickItem } from './item-quick.js';

export const store = {
  data: null,
  config: null,
  state: null,
  raidPrep: null,
  fleaRegular: null,
  fleaPve: null,
  hideout: null,
  defaultScreenshotFolder: '',
  appDataDir: '',
  currentPage: 'overview',
  isFullscreen: false,
  selectedQuestId: null,
  selectedItemId: null,
  selectedWeaponQuestId: null,
  lastScreenshotEvent: null,
};

const NAV_ITEMS = [
  { group: 'Рейд', key: 'overview', label: 'Обзор', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="3" y="3" width="7" height="9" rx="1"/><rect x="14" y="3" width="7" height="5" rx="1"/><rect x="14" y="12" width="7" height="9" rx="1"/><rect x="3" y="16" width="7" height="5" rx="1"/></svg>' },
  { key: 'maps', label: 'Карты', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><polygon points="1 6 1 22 8 18 16 22 23 18 23 2 16 6 8 2 1 6"/><line x1="8" y1="2" x2="8" y2="18"/><line x1="16" y1="6" x2="16" y2="22"/></svg>' },
  { key: 'prep', label: 'Подготовка', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M9 11l3 3L22 4"/><path d="M21 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11"/></svg>' },
  { key: 'squad', label: 'Отряд', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="9" cy="8" r="3"/><path d="M3 19v-2a4 4 0 0 1 4-4h4a4 4 0 0 1 4 4v2m1-14a3 3 0 0 1 0 6m5 8v-2a4 4 0 0 0-3-4"/></svg>' },
  { group: 'Прогресс', key: 'quests', label: 'Квесты', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><polyline points="14 2 14 8 20 8"/><line x1="16" y1="13" x2="8" y2="13"/><line x1="16" y1="17" x2="8" y2="17"/></svg>' },
  { key: 'kappa', label: 'Каппа', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><polygon points="12 2 15.09 8.26 22 9.27 17 14.14 18.18 21.02 12 17.77 5.82 21.02 7 14.14 2 9.27 8.91 8.26 12 2"/></svg>' },
  { key: 'hideout', label: 'Убежище', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M3 9l9-7 9 7v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"/><polyline points="9 22 9 12 15 12 15 22"/></svg>' },
  { group: 'Справочник', key: 'items', label: 'Предметы', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z"/></svg>' },
  { key: 'bosses', label: 'Боссы', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 2a9 9 0 0 0-9 9c0 4.17 2.84 7.67 6.69 8.69L12 22l2.31-2.31C18.16 18.67 21 15.17 21 11a9 9 0 0 0-9-9z"/><circle cx="9" cy="10" r="1.5"/><circle cx="15" cy="10" r="1.5"/></svg>' },
  { key: 'weapons', label: 'Оружейник', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M3 10h13l3-3h2v4l-2 2h-4l-2 4H9l1-4H3z"/></svg>' },
  { group: 'Система', key: 'settings', label: 'Настройки', icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"/></svg>' },
];

export function setStatus(text) {
  const el = document.getElementById('status-text');
  if (el) el.textContent = text;
}

export function applyTheme(theme) {
  document.documentElement.setAttribute('data-theme', theme || 'olive');
}

export async function saveConfig() {
  try {
    await invoke('save_config', { config: store.config });
  } catch (e) {
    console.error(e);
  }
}

let conflictDialogOpen = false;

export async function saveState() {
  try {
    await invoke('save_state', { state: store.state, force: false });
    updateSidebarFooter();
    const t = new Date().toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
    setStatus(`Прогресс сохранён (${t})`);
  } catch (e) {
    const msg = String(e);
    if (msg.startsWith('CONFLICT:')) {
      openConflictDialog(msg.slice(9));
    } else {
      showToast('Ошибка сохранения: ' + msg);
    }
  }
}

function openConflictDialog(text) {
  if (conflictDialogOpen) return;
  conflictDialogOpen = true;
  showModal({
    title: 'Конфликт сохранения',
    bodyHtml: `<p>${esc(text)}</p>`,
    footerHtml: `<button class="btn" id="cf-copy">Сохранить мою версию отдельно</button><button class="btn" id="cf-reload">Загрузить с диска</button><button class="btn btn-bad" id="cf-force">Перезаписать</button>`,
    onMount: (root) => {
      const done = () => { conflictDialogOpen = false; closeModal(); };
      root.querySelector('#cf-copy')?.addEventListener('click', async () => {
        try {
          const p = await invoke('save_state_conflict_copy', { state: store.state });
          showToast('Копия сохранена: ' + p);
        } catch (e) { showToast('Ошибка: ' + e); }
      });
      root.querySelector('#cf-reload')?.addEventListener('click', async () => {
        store.state = await invoke('reload_active_profile');
        done();
        updateSidebarFooter();
        navigate(store.currentPage);
      });
      root.querySelector('#cf-force')?.addEventListener('click', async () => {
        try {
          await invoke('create_local_backup', { reason: 'before-force-save' });
          await invoke('save_state', { state: store.state, force: true });
          showToast('Прогресс перезаписан');
        } catch (e) { showToast('Ошибка: ' + e); }
        done();
      });
      root.querySelector('#modal-close-btn')?.addEventListener('click', () => { conflictDialogOpen = false; });
    },
  });
}

let prepIO = Promise.resolve();
const queuePrep = (run) => {
  const operation = prepIO.then(run);
  prepIO = operation.catch(() => {});
  return operation;
};

export function saveRaidPrep() {
  const snapshot = structuredClone(store.raidPrep);
  const profile = store.config.activeProfile || 'pvp';
  return queuePrep(async () => {
    try {
      if ((store.config.activeProfile || 'pvp') !== profile) {
        showToast('Профиль сменился. Повторите изменение в нужном профиле.');
        return;
      }
      await invoke('save_raid_prep', { raidPrep: snapshot });
    } catch (e) {
      showToast('Не удалось сохранить план рейда: ' + e);
    }
  });
}

export function switchProfile(profile) {
  return queuePrep(async () => {
    if (store.config.activeProfile === profile) return;
    try {
      const res = await invoke('switch_profile', { profile });
      leavePositionRoom();
      store.config.activeProfile = profile;
      store.state = res.state;
      store.raidPrep = res.raidPrep;
      store.mapRaidPlan = false;
      store.pendingRaidRoute = false;
      updateSidebarFooter();
      navigate(store.currentPage);
      showToast(`Профиль переключён: ${profile.toUpperCase()}`);
    } catch (e) {
      showToast('Ошибка смены профиля: ' + e);
    }
  });
}

export function updateSidebarFooter() {
  const footer = document.getElementById('sidebar-footer');
  const profBadge = document.getElementById('status-profile');
  const prof = (store.config?.activeProfile || 'pvp').toLowerCase();
  if (profBadge) profBadge.textContent = prof.toUpperCase();
  if (!footer || !store.data) return;
  const activeCount = Object.values(store.state?.questState || {}).filter((s) => s === 1 || s === 3).length;
  const doneCount = Object.values(store.state?.questState || {}).filter((s) => s === 2).length;
  const totalQuests = store.data.quests.length || 1;
  const pct = Math.min(100, Math.round((doneCount / totalQuests) * 100));
  footer.innerHTML = `
    <div class="sidebar-profile-card">
      <div class="sidebar-profile-top">
        <div class="tabs" style="padding:2px;gap:2px">
          ${['pvp', 'pve', 'spt']
            .map(
              (m) =>
                `<button class="tab-btn ${prof === m ? 'active' : ''}" data-sb-prof="${m}" style="height:22px;padding:0 7px;font-size:10.5px">${m.toUpperCase()}</button>`
            )
            .join('')}
        </div>
        <span class="badge" title="Уровень персонажа">Ур. ${store.state?.characterLevel || 0}</span>
      </div>
      <div class="progress-track" style="height:5px">
        <div class="progress-fill" style="width:${pct}%"></div>
      </div>
      <div class="sidebar-profile-meta">
        <span>Активных: <strong style="color:var(--text)">${activeCount}</strong></span>
        <span>Готово: <strong style="color:var(--good)">${doneCount}</strong>/${totalQuests}</span>
      </div>
    </div>
  `;
  footer.querySelectorAll('[data-sb-prof]').forEach((btn) => {
    btn.addEventListener('click', () => {
      if (btn.dataset.sbProf !== prof) switchProfile(btn.dataset.sbProf);
    });
  });
}

export function navigate(pageKey) {
  const pageChanged = store.currentPage !== pageKey;
  if (pageKey !== 'maps') {
    document.body.classList.remove('map-clean-active');
    if (store.currentPage === 'maps') leaveMap();
  }
  store.currentPage = pageKey;
  document.querySelectorAll('.nav-item').forEach((el) => {
    el.classList.toggle('active', el.dataset.key === pageKey);
  });
  const container = document.getElementById('page-container');
  if (!container) return;

  switch (pageKey) {
    case 'overview':
      renderOverview(container, store);
      break;
    case 'maps':
      renderMaps(container, store);
      break;
    case 'prep':
      renderPrep(container, store);
      break;
    case 'squad':
      renderSquad(container, store);
      break;
    case 'quests':
      renderQuests(container, store);
      break;
    case 'items':
      renderItems(container, store);
      break;
    case 'kappa':
      renderKappa(container, store);
      break;
    case 'bosses':
      renderBosses(container, store);
      break;
    case 'weapons':
      renderWeapons(container, store);
      break;
    case 'hideout':
      renderHideout(container, store);
      break;
    case 'settings':
      renderSettings(container, store);
      break;
  }
  if (pageChanged) {
    const scroller = container.querySelector('.page-scroll');
    if (scroller) scroller.scrollTop = 0;
  }
}

export function openMap(mapKey, opts = {}) {
  store.mapRaidPlan = opts.raidPlan === true;
  store.pendingRaidRoute = store.mapRaidPlan;
  if (mapKey && mapKey !== store.config.lastMap) {
    store.config.lastMap = mapKey;
    store.config.lastFloor = '';
  }
  if (opts.focusQuest) store.mapFocusQuest = opts.focusQuest;
  if (opts.focusObjectiveId) store.mapFocusObjectiveId = opts.focusObjectiveId;
  saveConfig();
  navigate('maps');
}

export function openQuest(questId) {
  store.selectedQuestId = questId;
  navigate('quests');
}

export function openItem(itemId) {
  revealCatalogItem(store.config?.activeProfile || 'pvp');
  store.selectedItemId = itemId;
  navigate('items');
}

export function openItemQuick(itemId, returnFocus) {
  showQuickItem(store, itemId, { onOpenItem: openItem, onOpenQuest: openQuest, returnFocus });
}

export function openWeapon(questId) {
  store.selectedWeaponQuestId = questId;
  navigate('weapons');
}

function buildNav() {
  const nav = document.getElementById('sidebar-nav');
  if (!nav) return;
  nav.innerHTML = NAV_ITEMS.map(
    (item) => `
    ${item.group ? `<div class="nav-group-label">${item.group}</div>` : ''}
    <button class="nav-item" data-key="${item.key}" title="${item.label}">
      ${item.icon}
      <span class="nav-label">${item.label}</span>
    </button>`
  ).join('');
  nav.querySelectorAll('.nav-item').forEach((btn) => {
    btn.addEventListener('click', () => navigate(btn.dataset.key));
  });
}

const isMinimapMode = window.location.pathname.endsWith('/minimap.html');

async function init() {
  if (isMinimapMode) {
    document.body.classList.add('minimap-mode');
  } else {
    buildNav();
  }
  try {
    const boot = await invoke('get_bootstrap');
    store.data = boot.data;
    store.config = boot.config;
    store.state = boot.state;
    store.raidPrep = boot.raidPrep;
    store.fleaRegular = boot.fleaRegular;
    store.fleaPve = boot.fleaPve;
    store.defaultScreenshotFolder = boot.defaultScreenshotFolder;
    store.appDataDir = boot.appDataDir;
    store.appInfo = {
      version: boot.appVersion,
      buildTime: boot.buildTimeUtc,
      exePath: boot.exePath,
      pendingUpdate: boot.hasPendingUpdate,
    };
    if (boot.state?.recoveredFromBackup) {
      setTimeout(() => showToast('Файл прогресса был повреждён — данные восстановлены из резервной копии', 6000), 500);
    }

    applyTheme(store.config.theme);
    const sidebar = document.getElementById('sidebar');
    const collapseBtn = document.getElementById('btn-collapse-sidebar');
    const syncCollapseIcon = (isCollapsed) => {
      if (!collapseBtn) return;
      collapseBtn.innerHTML = isCollapsed
        ? '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><polyline points="9 18 15 12 9 6"/></svg>'
        : '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><polyline points="15 18 9 12 15 6"/></svg>';
    };
    if (store.config.sidebarCollapsed && sidebar) {
      sidebar.classList.add('collapsed');
      syncCollapseIcon(true);
    }
    if (isMinimapMode) {
      renderMinimapOverlay(document.getElementById('page-container'), store);
      await listen('screenshot-position', (event) => {
        const p = event.payload;
        if (!p || !store.state || !store.config) return;
        const mk = store.config.lastMap || 'customs';
        store.state.player[mk] = { x: p.x, z: p.z };
        store.state.playerElevation[mk] = p.y;
        if (p.dirX != null && p.dirZ != null) {
          store.state.playerDir = store.state.playerDir || {};
          store.state.playerDir[mk] = { dx: p.dirX, dz: p.dirZ };
        }
        store.lastScreenshotEvent = p;
        updateMinimapDynamic(document.getElementById('page-container'), store);
      });
      await listen('log-map-detected', (event) => {
        const mk = event.payload;
        if (!mk || !store.config) return;
        store.config.lastMap = mk;
        store.config.lastFloor = '';
        renderMinimapOverlay(document.getElementById('page-container'), store);
      });
      await listen('sync-minimap', async () => {
        try {
          const fresh = await invoke('get_bootstrap');
          store.config = fresh.config;
          store.state = fresh.state;
          applyTheme(store.config.theme);
          renderMinimapOverlay(document.getElementById('page-container'), store);
        } catch {}
      });
      return;
    }

    updateSidebarFooter();
    navigate('overview');
    setStatus('Данные загружены');
    invoke('load_hideout')
      .then((res) => {
        if (res) store.hideout = res;
      })
      .catch(() => {});
    invoke('sync_logs', { logsPath: store.config.logsPath || '' })
      .then((res) => {
        const { direct, inferred, total } = applyLogSyncResult(store, res);
        if (total > 0) {
          saveState();
          if (store.currentPage === 'overview' || store.currentPage === 'quests') {
            navigate(store.currentPage);
          }
          const extra = inferred > 0 ? ` (+${inferred} по цепочке)` : '';
          showToast(`Синхронизировано квестов из логов: ${direct}${extra}`);
        }
      })
      .catch(() => {});
  } catch (e) {
    document.getElementById('page-container').innerHTML = `<div class="page-scroll"><div class="card"><h3>Ошибка запуска</h3><p class="muted">${String(e)}</p></div></div>`;
  }

  document.getElementById('btn-collapse-sidebar')?.addEventListener('click', () => {
    const sidebar = document.getElementById('sidebar');
    const collapsed = sidebar.classList.toggle('collapsed');
    const collapseBtn = document.getElementById('btn-collapse-sidebar');
    if (collapseBtn) {
      collapseBtn.innerHTML = collapsed
        ? '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><polyline points="9 18 15 12 9 6"/></svg>'
        : '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><polyline points="15 18 9 12 15 6"/></svg>';
    }
    store.config.sidebarCollapsed = collapsed;
    saveConfig();
  });

  await listen('screenshot-position', (event) => {
    const p = event.payload;
    if (!p || !store.state || !store.config) return;
    const mk = store.config.lastMap || 'customs';
    store.state.player[mk] = { x: p.x, z: p.z };
    store.state.playerElevation[mk] = p.y;
    if (p.dirX != null && p.dirZ != null) {
      store.state.playerDir = store.state.playerDir || {};
      store.state.playerDir[mk] = { dx: p.dirX, dz: p.dirZ };
    }
    store.lastScreenshotEvent = p;
    if (store.config.autoSwitchMapByLogs !== false || !store.detectedRaidMap || store.detectedRaidMap === mk) {
      publishLivePosition({ profile: store.config.activeProfile || 'pvp', mapKey: mk }, { x: p.x, z: p.z });
    }
    saveState();
    setStatus(`Скриншот: ${p.fileName} (${p.x.toFixed(1)}, ${p.z.toFixed(1)})`);
    window.dispatchEvent(new CustomEvent('openraid-screenshot', { detail: p }));
  });

  await listen('log-map-detected', (event) => {
    const mk = event.payload;
    if (!mk || !store.config || !store.data) return;
    store.detectedRaidMap = mk;
    validateLiveContext({ profile: store.config.activeProfile || 'pvp', mapKey: mk });
    if (store.config.autoSwitchMapByLogs === false) return;
    if (store.config.lastMap !== mk) {
      store.config.lastMap = mk;
      store.config.lastFloor = '';
      saveConfig();
      const mName = mapDisplayName(store.data, mk);
      setStatus(`Логи EFT: локация ${mName}`);
      showToast(`Локация определена по логам: ${mName}`);
      if (store.currentPage === 'maps') navigate('maps');
      if (store.config.autoMinimapOnRaid !== false) {
        invoke('toggle_minimap', { show: true }).catch(() => {});
      }
    }
  });

  await listen('log-quests-updated', (event) => {
    const updates = event.payload;
    if (!Array.isArray(updates) || !store.state) return;
    let applied = 0;
    for (const [qid, st] of updates) {
      if ((store.state.questState[qid] || 0) !== 0 || st === 0) continue;
      if ((store.state.questState[qid] || 0) !== st) {
        if (st === 0) delete store.state.questState[qid];
        else store.state.questState[qid] = st;
        applied++;
      }
    }
    if (applied > 0) {
      saveState();
      if (store.currentPage === 'overview' || store.currentPage === 'quests') {
        navigate(store.currentPage);
      }
      showToast(`Обновлено квестов из логов: ${applied}`);
    }
  });

  document.getElementById('btn-cmd-palette')?.addEventListener('click', () => openCommandPalette());

  document.getElementById('status-profile')?.addEventListener('click', () => {
    const order = ['pvp', 'pve', 'spt'];
    const cur = (store.config?.activeProfile || 'pvp').toLowerCase();
    const next = order[(order.indexOf(cur) + 1) % order.length];
    switchProfile(next);
  });

  window.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') {
      const modal = document.getElementById('modal-root');
      if (modal && !modal.classList.contains('hidden')) {
        closeModal();
        return;
      }
      if (store.isFullscreen) {
        store.isFullscreen = false;
        invoke('set_fullscreen', { fullscreen: false });
        document.getElementById('sidebar')?.classList.remove('hidden');
        document.getElementById('status-bar')?.classList.remove('hidden');
      }
    } else if (e.ctrlKey && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      const search = document.getElementById('cmd-palette-input');
      if (search) search.focus();
      else {
        const modal = document.getElementById('modal-root');
        if (modal && !modal.classList.contains('hidden')) closeModal();
        openCommandPalette();
      }
    } else if (e.key === 'F11') {
      e.preventDefault();
      if (store.currentPage === 'maps') {
        store.isFullscreen = !store.isFullscreen;
        invoke('set_fullscreen', { fullscreen: store.isFullscreen });
        document.getElementById('sidebar')?.classList.toggle('hidden', store.isFullscreen);
        document.getElementById('status-bar')?.classList.toggle('hidden', store.isFullscreen);
      }
    } else if (e.ctrlKey && e.key >= '1' && e.key <= '9') {
      const idx = Number(e.key) - 1;
      if (NAV_ITEMS[idx]) {
        e.preventDefault();
        navigate(NAV_ITEMS[idx].key);
      }
    } else if (e.ctrlKey && e.key === '0' && NAV_ITEMS[9]) {
      e.preventDefault();
      navigate(NAV_ITEMS[9].key);
    } else if (e.ctrlKey && e.key.toLowerCase() === 'f') {
      const search = document.querySelector('.page-container input[type="search"], .page-container input[data-search]');
      if (search) {
        e.preventDefault();
        search.focus();
      }
    }
  });
}

export function openCommandPalette({ itemsOnly = false } = {}) {
  if (!store.data) return;
  const returnFocus = document.activeElement;
  let activeIdx = 0;
  let currentResults = [];
  const kinds = { map: 'Карта', quest: 'Квест', item: 'Предмет' };
  const quests = new Map((store.data.quests || []).map((q) => [q.id, q]));
  const select = (row) => {
    if (!row) return;
    if (row.kind === 'item') {
      closeModal({ restoreFocus: false });
      openItemQuick(row.id, returnFocus);
    } else {
      closeModal();
      if (row.kind === 'map') openMap(row.id);
      else openQuest(row.id);
    }
  };

  showModal({
    title: itemsOnly ? 'Быстрый поиск предмета' : 'Быстрый поиск (Ctrl+K)',
    trapFocus: true,
    returnFocus,
    bodyHtml: `
      <input type="search" id="cmd-palette-input" class="input command-search" aria-label="Поиск" placeholder="${itemsOnly ? 'Название предмета, например MS2000' : 'Квест, карта или предмет…'}" />
      <div id="cmd-palette-list" class="command-results" aria-label="Результаты поиска"></div>
    `,
    onMount: (root) => {
      const input = root.querySelector('#cmd-palette-input');
      const listEl = root.querySelector('#cmd-palette-list');
      const renderList = ({ follow = false } = {}) => {
        currentResults = rankQuickSearch(store.data, store.state, input.value, { itemsOnly });
        if (activeIdx >= currentResults.length) activeIdx = 0;
        listEl.innerHTML = currentResults.length ? currentResults.map((r, idx) => {
          const img = r.kind === 'map' ? mapThumbUrl(r.id) : r.kind === 'quest' ? questThumbUrl(quests.get(r.id), store.data) : itemIconUrl(r.id);
          return `<button type="button" class="command-result ${idx === activeIdx ? 'selected' : ''}" data-cmd-idx="${idx}">
            <img src="${img}" alt="" loading="lazy" onerror="this.hidden=true" />
            <span class="command-result-text"><strong>${esc(r.title)}</strong><small>${esc(r.sub || '')}</small></span>
            <span class="badge">${kinds[r.kind]}</span>
          </button>`;
        }).join('') : `<div class="cargo-empty muted">${input.value.trim() ? 'Ничего не найдено' : 'Введите название предмета.'}</div>`;
        listEl.querySelectorAll('[data-cmd-idx]').forEach((el) =>
          el.addEventListener('click', () => select(currentResults[Number(el.dataset.cmdIdx)])));
        if (follow) listEl.querySelector('.selected')?.scrollIntoView({ block: 'nearest' });
      };

      input.addEventListener('input', () => { activeIdx = 0; renderList(); });
      input.addEventListener('keydown', (e) => {
        const count = currentResults.length;
        if (count && ['ArrowDown', 'ArrowUp'].includes(e.key)) {
          e.preventDefault();
          activeIdx = (activeIdx + (e.key === 'ArrowDown' ? 1 : count - 1)) % count;
          renderList({ follow: true });
        } else if (count && e.key === 'Enter' && !e.isComposing) {
          e.preventDefault();
          select(currentResults[activeIdx]);
        }
      });
      renderList();
      input.focus({ preventScroll: true });
    },
  });
}

init();
