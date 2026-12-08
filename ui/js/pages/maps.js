import { esc, fmtRub, dataUrl, mapThumbUrl, itemIconUrl, questArtUrl, markerIconUrl, mapTextureUrl, invoke, showModal, closeModal, showToast, captureScrolls, restoreScrolls, renderQuestPhotos, renderPhotoGallery } from '../api.js';
import { connectPositionRoom, leavePositionRoom, liveStatus, publishLivePosition, validateLiveContext } from '../live-positions.js';
import { ALLY_MARK_KEY, activeAllyMark, allyMarkKey, decodeAllyMark, encodeAllyMark } from '../ally-mark.js';
import { ICONS } from '../icons.js';
import { store as appStore, saveConfig, saveState, saveRaidPrep, openQuest, openMap, openItemQuick, openCommandPalette, navigate, setStatus } from '../app.js';
import { getMapRaidChecklist } from '../raid-checklist.js';
import { exitKey, getPlanExit, getRaidPlan, plannedMapKey, questOnMap, setPlanMap, setPlanPrepared, setPlanQuest } from '../raid-plan.js';

import { bindCargoControls, cargoItemButton, renderCargoObjectives, renderCargoTabs } from '../raid-cargo.js';
import { mapDisplayName } from '../raidos/display.js';

let mapUi = {
  search: '',
  rightTab: 'quests', // quests | route | details
  questScope: 0, // 0=active, 1=selected, 2=all
  zoom: 1,
  offsetX: 0,
  offsetY: 0,
  needFit: true,
  img: null,
  imgKey: '',
  selectedMarker: null,
  routeTarget: null,
  routeStops: [],
  routeLegs: [],
  routeRequest: 0,
  routeMapKey: '',
  routeProfile: '',
  routePlanScope: false,
  routeBusy: false,
  accessByMap: new Map(),
  routeAccessOpen: false,
  skippedObjectives: new Set(),
  routeError: false,
  mobilePanel: '',
  canvasCleanup: null,
  hoverInfo: '',
  hoveredMarker: null,
  focusedQuestName: '',
  focusedQuestId: '',
  expandedQuestId: '',
  playerDir: null,
  leftCollapsed: false,
  rightCollapsed: false,
  mode: 'preraid', // preraid | inraid
  tool: 'pan', // pan | ruler | pin
  rulerPoints: [],
  customPins: [],
  followPlayer: true,
  raidTimerSec: 0,
  raidTimerCountdown: false,
  raidTimerRunning: false,
  raidTimerId: null,
  hudOpacity: 100,
  cleanMap: false,
  cleanMinimap: false,
  texture: '', // raidos texture theme for the map background ('' = plain #070908)
};

try { mapUi.texture = localStorage.getItem('openraid.map-theme') || ''; } catch {}

// Raid OS image cache: each marker/texture loads once, then is reused per frame.
// Failed or not-yet-ready images return null so vector icons stay as fallback.
const raidosImages = new Map();
function raidosImage(url, onReady) {
  if (!url) return null;
  let entry = raidosImages.get(url);
  if (!entry) {
    entry = { img: new Image(), ready: false, failed: false };
    entry.img.onload = () => { entry.ready = true; onReady?.(); };
    entry.img.onerror = () => { entry.failed = true; };
    entry.img.src = url;
    raidosImages.set(url, entry);
  }
  if (entry.failed || !entry.ready) return null;
  return entry.img;
}

const MAP_THEMES = [
  ['', 'Без темы'],
  ['background', 'Фон'],
  ['alcantara-1024', 'Алькантара 1K'],
  ['alcantara-2048', 'Алькантара 2K'],
  ['blackmc-2048', 'Black MC 2K'],
  ['blackmc-4096', 'Black MC 4K'],
  ['blood-drips', 'Кровь'],
  ['bloodmoon', 'Кровавая луна'],
  ['crimson', 'Малин'],
  ['dark-knight', 'Тёмный рыцарь'],
  ['glass-bg', 'Стекло'],
  ['glass-frost', 'Мороз'],
];

let allyExpiry;
const allyContext = (store, mapKey) => ({ profile: store.config.activeProfile || 'pvp', mapKey });
const allyKey = (store, mapKey) => {
  const { profile } = allyContext(store, mapKey);
  return allyMarkKey(profile, mapKey);
};
function readAlly(store, mapKey) {
  try { return activeAllyMark(localStorage.getItem(allyKey(store, mapKey)), allyContext(store, mapKey)); }
  catch { return null; }
}

function openLiveDialog(container, store, mapKey) {
  const menu = container.querySelector('[data-ally-menu]');
  const overlay = !!container.querySelector('.minimap-shell');
  const room = liveStatus();
  const context = allyContext(store, mapKey);
  let savedEndpoint = '';
  try { savedEndpoint = localStorage.getItem('openraid.position-relay') || ''; } catch {}
  const body = overlay ? '<p class="muted">Создайте комнату или войдите по приглашению на полной карте. Здесь отметки друга появятся сами.</p>'
    : room ? `<label class="ally-mark-input">Приглашение для друга<input class="input mono" id="ally-room-invite" readonly value="${esc(room.invite)}"></label>
        <div class="ally-mark-actions"><button type="button" class="btn" id="ally-room-copy">Скопировать приглашение</button>
        <button type="button" class="btn btn-bad" id="ally-room-leave">Выйти</button></div>
        <strong id="ally-room-state" role="status"></strong>
        <p class="muted">Ваши новые скриншоты отправляют точку в эту комнату. Можно также указать своё место вручную.</p>`
    : `<form id="ally-room-form" class="ally-mark-dialog">
        <label class="ally-mark-input">Приглашение друга<input id="ally-room-join" class="input" type="url" autocomplete="off" placeholder="Вставьте приглашение"></label>
        <button class="btn btn-accent" id="ally-room-join-btn" type="submit">Войти в комнату</button>
        <label class="ally-mark-input">HTTPS-адрес сервера OpenRaid<input id="ally-room-endpoint" class="input" type="url" autocomplete="off" value="${esc(savedEndpoint)}" placeholder="https://relay.example.com"></label>
        <button class="btn" id="ally-room-create" type="button">Создать комнату</button>
        <p class="muted">В комнате на двоих публикуются только координаты новых скриншотов и ручных отметок. Фото, их имена и логи не передаются. Выход или смена карты/режима отключают передачу.</p></form>`;
  showModal({
    title: 'Союзник на мини-карте', trapFocus: true, returnFocus: menu,
    bodyHtml: `<div class="ally-mark-dialog">${body}<div class="muted" id="ally-room-error" role="status"></div></div>`,
    footerHtml: `<button type="button" class="btn" id="ally-room-offline">Ручные метки без сервера</button>
      ${room && !overlay ? '<button type="button" class="btn btn-accent" id="ally-room-locate">Отправить свою точку</button>' : ''}`,
    onMount: (root) => {
      const result = root.querySelector('#ally-room-error');
      root.querySelector('#ally-room-offline')?.addEventListener('click', () => openAllyDialog(container, store, mapKey));
      root.querySelector('#ally-room-leave')?.addEventListener('click', () => {
        leavePositionRoom();
        openLiveDialog(container, store, mapKey);
      });
      root.querySelector('#ally-room-locate')?.addEventListener('click', () => {
        mapUi.tool = 'publish-ally';
        closeModal();
        updateAllyHint(container);
      });
      root.querySelector('#ally-room-copy')?.addEventListener('click', async () => {
        const input = root.querySelector('#ally-room-invite');
        try { await navigator.clipboard.writeText(input.value); result.textContent = 'Приглашение скопировано.'; }
        catch { input.focus(); input.select(); result.textContent = 'Скопируйте выделенную ссылку.'; }
      });
      let busy = false;
      const connect = async (invite, endpoint) => {
        if (busy) return;
        busy = true;
        result.textContent = 'Подключаемся…';
        try {
          const outcome = await connectPositionRoom({ ...context, endpoint, invite });
          if (!outcome) return;
          if (!invite) { try { localStorage.setItem('openraid.position-relay', endpoint); } catch {} }
          if (result.isConnected && !root.classList.contains('hidden')) openLiveDialog(container, store, mapKey);
          else showToast('Комната подключена. Точки скриншотов передаются союзнику.');
        } catch (error) {
          if (result.isConnected) result.textContent = error instanceof TypeError ? 'Проверьте адрес сервера или ссылку.' : error.message;
        } finally { busy = false; }
      };
      root.querySelector('#ally-room-form')?.addEventListener('submit', (event) => {
        event.preventDefault();
        const value = root.querySelector('#ally-room-join').value.trim();
        if (value) void connect(value, '');
        else result.textContent = 'Вставьте ссылку, которую прислал друг.';
      });
      root.querySelector('#ally-room-create')?.addEventListener('click', () => {
        const value = root.querySelector('#ally-room-endpoint').value.trim();
        if (value) void connect('', value);
        else result.textContent = 'Укажите HTTPS-адрес своего сервера.';
      });
      updateRoomStatus(container);
    },
  });
}

function updateRoomStatus(container) {
  const room = liveStatus();
  const badge = container.querySelector('[data-ally-menu]');
  if (badge && !container.querySelector('.minimap-shell')) {
    badge.classList.toggle('btn-accent', !!room?.connected);
    badge.textContent = room?.connected ? 'Союзник ●' : 'Союзник';
  }
  const state = document.getElementById('ally-room-state');
  if (state) state.textContent = !room ? '' : !room.connected ? (room.error || 'Подключаемся…') :
    room.peerConnected ? 'Друг в комнате · передача включена' : 'Передача включена · ждём друга';
}

function openAllyDialog(container, store, mapKey, generated = '') {
  const present = readAlly(store, mapKey);
  const markMenu = container.querySelector('[data-ally-menu]');
  showModal({
    title: 'Позиция союзника',
    trapFocus: true,
    returnFocus: markMenu,
    bodyHtml: `<div class="ally-mark-dialog">
      <p class="muted">Это последняя отметка, не GPS. Код действует 5 минут и содержит только карту, режим, слой, точку и время.</p>
      ${generated ? `<label class="ally-mark-input">Ваш код для друга<input class="input mono" id="ally-generated" readonly value="${esc(generated)}"></label>
          <button type="button" class="btn btn-sm" id="ally-copy">Скопировать код</button>` : ''}
      <form class="ally-mark-dialog" id="ally-import-form">
        <label class="ally-mark-input">Код позиции друга<input class="input mono" id="ally-input" placeholder="OR-POS1:…" autocomplete="off" spellcheck="false" maxlength="200"></label>
        <div class="ally-mark-actions"><button type="submit" class="btn btn-accent">Показать метку</button>
          ${present ? '<button type="button" class="btn" id="ally-clear">Удалить метку</button>' : ''}</div>
        <div id="ally-error" class="muted" role="status"></div>
      </form>
    </div>`,
    footerHtml: `<button type="button" class="btn" data-ally-pick="ally">Отметить союзника</button>
      <button type="button" class="btn" data-ally-pick="share-ally">Отметить себя и получить код</button>`,
    onMount: (root) => {
      const report = (message) => { root.querySelector('#ally-error').textContent = message; };
      root.querySelector('#ally-copy')?.addEventListener('click', async () => {
        const input = root.querySelector('#ally-generated');
        try {
          await navigator.clipboard.writeText(input.value);
          report('Код скопирован.');
        } catch { input.focus(); input.select(); report('Код выделен. Скопируйте его вручную.'); }
      });
      root.querySelector('#ally-import-form')?.addEventListener('submit', (e) => {
        e.preventDefault();
        try {
          const code = root.querySelector('#ally-input').value.trim();
          const mark = decodeAllyMark(code, allyContext(store, mapKey));
          const current = readAlly(store, mapKey);
          if (current && mark.at < current.at) throw new Error('На карте уже есть более свежая метка.');
          if (mark.floor && !getFloorsForMap(store.data, mapKey).some((f) => f.viewId === mark.floor)) {
            throw new Error('Слой не найден. Попросите друга открыть ту же версию карты.');
          }
          localStorage.setItem(allyKey(store, mapKey), JSON.stringify({ code, source: 'code' }));
          const currentFloor = ensureFloor(store.config, store.data, mapKey)?.viewId;
          const otherFloor = currentFloor && currentFloor !== 'sat' && currentFloor !== (mark.floor || 'g');
          closeModal();
          drawMap(container, store, mapKey);
          showToast(otherFloor ? 'Метка сохранена на другом слое карты.' : 'Метка союзника добавлена.');
        } catch (error) { report(error.message || 'Не удалось сохранить метку.'); }
      });
      root.querySelector('#ally-clear')?.addEventListener('click', () => {
        try {
          localStorage.removeItem(allyKey(store, mapKey));
          closeModal();
          drawMap(container, store, mapKey);
        } catch { report('Не удалось удалить метку.'); }
      });
      root.querySelectorAll('[data-ally-pick]').forEach((button) => button.addEventListener('click', () => {
        mapUi.tool = button.dataset.allyPick;
        closeModal();
        updateAllyHint(container);
      }));
    },
  });
}

function updateAllyHint(container) {
  const hint = container.querySelector('[data-ally-hint]');
  if (!hint) return;
  const pick = ['ally', 'share-ally', 'publish-ally'].includes(mapUi.tool);
  hint.hidden = !pick;
  hint.querySelector('span').textContent = mapUi.tool === 'ally'
    ? 'Укажите последнюю позицию союзника' : 'Укажите свою позицию на карте';
}

function renderAllyHint() {
  return `<div class="map-start-hint ally-mark-hint" data-ally-hint hidden><span role="status"></span>
    <button type="button" class="btn btn-sm" data-ally-cancel>Отмена</button></div>`;
}

function bindAllyMap(container, store, mapKey) {
  container.querySelector('[data-ally-menu]')?.addEventListener('click', () => openLiveDialog(container, store, mapKey));
  updateRoomStatus(container);
  container.querySelector('[data-ally-cancel]')?.addEventListener('click', () => {
    mapUi.tool = 'pan';
    updateAllyHint(container);
    container.querySelector('[data-ally-menu]')?.focus();
  });
  updateAllyHint(container);
}

function drawAllyMark(container, store, mapKey, ctx, toScreen) {
  const canvas = ctx.canvas;
  const mark = readAlly(store, mapKey);
  const floor = ensureFloor(store.config, store.data, mapKey);
  const visible = mark && (!floor || floor.viewId === 'sat' ||
    (mark.floor ? mark.floor === floor.viewId : floor.viewId === 'g'));
  delete canvas.dataset.allyMark;
  const status = container.querySelector('[data-ally-status]');
  if (status) {
    status.hidden = !mark;
    if (mark) {
      const age = Math.max(0, Math.floor((Date.now() - mark.at) / 1000));
      status.textContent = `Союзник · ${age < 60 ? 'меньше минуты' : Math.floor(age / 60) + ' мин'}${visible ? '' : ' · др. слой'}`;
    }
  }
  clearTimeout(allyExpiry);
  if (!mark) return;
  allyExpiry = setTimeout(() => {
    if (canvas.isConnected) drawMap(container, store, mapKey);
  }, Math.max(50, Math.min(30000, mark.at + mark.ttl - Date.now() + 1)));
  if (!visible) return;
  const p = toScreen(mark.x, mark.z);
  if (![p.x, p.y].every(Number.isFinite) || p.x < 0 || p.y < 0 || p.x > canvas.width || p.y > canvas.height) return;
  canvas.dataset.allyMark = mark.source;
  ctx.save();
  ctx.translate(p.x, p.y);
  ctx.strokeStyle = '#09121d';
  ctx.lineWidth = 3;
  ctx.fillStyle = '#7fd4ff';
  ctx.beginPath();
  ctx.moveTo(0, -11);
  ctx.lineTo(11, 0);
  ctx.lineTo(0, 11);
  ctx.lineTo(-11, 0);
  ctx.closePath();
  ctx.fill();
  ctx.stroke();
  ctx.font = '700 11px Inter, sans-serif';
  ctx.textAlign = p.x > canvas.width - 75 ? 'right' : 'left';
  const labelX = ctx.textAlign === 'right' ? -13 : 13;
  ctx.strokeText('Союзник', labelX, 4);
  ctx.fillText('Союзник', labelX, 4);
  ctx.restore();
}

function getBossThumbUrl(names) {
  const n = (names || '').toLowerCase();
  if (n.includes('глухар') || n.includes('glukhar')) return dataUrl('img/bosses/glukhar.jpg');
  if (n.includes('решал') || n.includes('reshala')) return dataUrl('img/bosses/reshala.jpg');
  if (n.includes('килл') || n.includes('killa')) return dataUrl('img/bosses/killa.jpg');
  if (n.includes('тагил') || n.includes('tagilla')) {
    return n.includes('тень') || n.includes('shadow') ? dataUrl('img/bosses/shadow-of-tagilla.jpg') : dataUrl('img/bosses/tagilla.jpg');
  }
  if (n.includes('штурм') || n.includes('shturman')) return dataUrl('img/bosses/shturman.jpg');
  if (n.includes('санит') || n.includes('sanitar')) return dataUrl('img/bosses/sanitar.jpg');
  if (n.includes('кабан') || n.includes('kaban')) return dataUrl('img/bosses/kaban.jpg');
  if (n.includes('колонт') || n.includes('kollontay')) return dataUrl('img/bosses/kollontay.jpg');
  if (n.includes('зряч') || n.includes('zryachiy')) return dataUrl('img/bosses/zryachiy.jpg');
  if (n.includes('рыцар') || n.includes('knight') || n.includes('goon') || n.includes('big pipe') || n.includes('birdeye')) return dataUrl('img/bosses/goons.jpg');
  if (n.includes('культист') || n.includes('cultist') || n.includes('жрец')) return dataUrl('img/bosses/cultist-priest.jpg');
  if (n.includes('партизан') || n.includes('partisan')) return dataUrl('img/bosses/partisan.jpg');
  if (n.includes('рейдер') || n.includes('raider')) return dataUrl('img/bosses/raider.jpg');
  if (n.includes('отступ') || n.includes('rogue')) return dataUrl('img/bosses/rogue.jpg');
  return '';
}

function createProjector(m, pngW, pngH) {
  if (!m || !pngW || !pngH) return null;
  const r = (m.rotation * Math.PI) / 180;
  const cos = Math.cos(r);
  const sin = Math.sin(r);
  const raw = (x, z) => {
    const lng = x * cos - z * sin;
    const lat = x * sin + z * cos;
    return [m.t0 * lng + m.t1, -m.t2 * lat + m.t3];
  };
  const [ax, ay] = raw(m.b0X, m.b0Z);
  const [bx, by] = raw(m.b1X, m.b1Z);
  const minX = Math.min(ax, bx);
  const minY = Math.min(ay, by);
  const w = Math.abs(bx - ax);
  const h = Math.abs(by - ay);
  const kx = w === 0 ? 0 : pngW / w;
  const ky = h === 0 ? 0 : pngH / h;
  return {
    toImage(x, z) {
      const [px, py] = raw(x, z);
      return { x: w === 0 ? 0 : (px - minX) * kx, y: h === 0 ? 0 : (py - minY) * ky };
    },
    toWorld(ix, iy) {
      if (!kx || !ky || !m.t0 || !m.t2) return { x: 0, z: 0 };
      const px = ix / kx + minX;
      const py = iy / ky + minY;
      const lng = (px - m.t1) / m.t0;
      const lat = (m.t3 - py) / m.t2;
      return { x: lng * cos + lat * sin, z: -lng * sin + lat * cos };
    },
  };
}

function getFloorsForMap(data, mapKey) {
  return data.floors?.[mapKey] || [];
}

function ensureFloor(config, data, mapKey) {
  const floors = getFloorsForMap(data, mapKey);
  if (!floors.length) return null;
  const found = floors.find((f) => f.viewId === config.lastFloor);
  if (found) return found;
  const sat = floors.find((f) => f.viewId === 'sat') || floors[0];
  config.lastFloor = sat.viewId;
  return sat;
}

const compactMap = () => window.matchMedia('(max-width: 980px)').matches;
const mapHelp = () => window.matchMedia('(pointer: coarse)').matches
  ? 'Проведите для перемещения · сведите или разведите пальцы для зума'
  : 'Колёсико — зум · ЛКМ — перемещение · ПКМ — задать позицию игрока';


export function leaveMap() {
  mapUi.canvasCleanup?.();
  mapUi.canvasCleanup = null;
  if (['ally', 'share-ally', 'publish-ally'].includes(mapUi.tool)) mapUi.tool = 'pan';
  clearTimeout(allyExpiry);
  mapUi.routeRequest++;
  mapUi.routeBusy = false;
}

function openMapPanel(side) {
  if (compactMap()) mapUi.mobilePanel = side;
  else if (side === 'right') mapUi.rightCollapsed = false;
  else mapUi.leftCollapsed = false;
}

function resetRoute() {
  mapUi.routeRequest++;
  Object.assign(mapUi, {
    routeStops: [], routeLegs: [], routeTarget: null, routeNoCoords: [],
    skippedStops: [], skippedObjectives: new Set(), routeBusy: false, routeError: false,
  });
}

const stopKey = (s) => JSON.stringify([s.questId, s.objectiveId, s.x, s.z]);

function inPlan(store, mapKey) {
  return store.mapRaidPlan === true && mapKey === plannedMapKey(store);
}

function routeQuestIds(store, mapKey) {
  return inPlan(store, mapKey) ? getRaidPlan(store, mapKey).selectedIds : store.state.selectedRouteQuests || [];
}

const routeAccessKey = (store, mapKey) => `${store.config.activeProfile || 'pvp'}:${mapKey}`;
function routeAccess(store, mapKey) {
  return mapUi.accessByMap.get(routeAccessKey(store, mapKey)) || { keyIds: [], powerOn: false };
}

function selectRouteExit(store, mapKey, exit) {
  mapUi.routeTarget = exit || null;
  if (inPlan(store, mapKey)) {
    store.raidPrep.selectedExtract = exitKey(exit);
    saveRaidPrep();
  }
}

export function renderMaps(container, store) {
  mapUi.canvasCleanup?.();
  document.body.classList.toggle('map-clean-active', mapUi.cleanMap);
  const savedScrolls = captureScrolls(container, ['.map-rail-left', '#mp-right-body']);
  const { data, config, state } = store;
  const mapKey = config.lastMap || data.mapOrder[0] || 'customs';
  config.lastMap = mapKey;
  validateLiveContext(allyContext(store, mapKey));
  const profile = config.activeProfile || 'pvp';
  const planScope = inPlan(store, mapKey);
  const wantsAutoRoute = planScope && (store.pendingRaidRoute || !mapUi.routePlanScope || mapUi.routeMapKey !== mapKey || mapUi.routeProfile !== profile);
  store.pendingRaidRoute = false;
  if (mapUi.routeMapKey !== mapKey || mapUi.routeProfile !== profile || mapUi.routePlanScope !== planScope) {
    resetRoute();
    Object.assign(mapUi, {
      routeMapKey: mapKey, routeProfile: profile, routePlanScope: planScope, focusedQuestId: '', focusedQuestName: '',
      selectedMarker: null, hoveredMarker: null, rulerPoints: [], expandedQuestId: '',
      tool: 'pan', needFit: true, routeAccessOpen: false,
    });
  }
  if (planScope) mapUi.routeTarget = getPlanExit(store, mapKey);
  if (wantsAutoRoute) {
    if (compactMap()) mapUi.needFit = true;
    mapUi.rightTab = 'route';
    openMapPanel('right');
    mapUi.cleanMap = false;
    document.body.classList.remove('map-clean-active');
  }
  mapUi.playerDir = state.playerDir?.[mapKey] || null;
  store.state.customPins = store.state.customPins || {};
  mapUi.customPins = store.state.customPins[mapKey] || [];
  const floors = getFloorsForMap(data, mapKey);
  const curFloor = ensureFloor(config, data, mapKey);

  // Active quest counts per map
  const mapActiveCount = {};
  for (const q of data.quests) {
    const st = state.questState?.[q.id] || 0;
    if (st === 1 || st === 3) {
      const relatedMaps = new Set([q.mapKey, ...(q.objectives || []).flatMap((o) => o.mapKeys || [])]);
      for (const mk of relatedMaps) {
        if ((data.mapOrder || []).includes(mk)) mapActiveCount[mk] = (mapActiveCount[mk] || 0) + 1;
      }
    }
  }

  // The plan uses the same eligible quests and picks as Overview and Prep.
  const selectedIds = new Set(routeQuestIds(store, mapKey));
  const mapQuests = planScope ? getRaidPlan(store, mapKey).candidates : data.quests.filter((q) => questOnMap(q, mapKey));
  const localRouteCount = mapQuests.filter((q) => selectedIds.has(q.id)).length;

  const filteredQuests = mapQuests.filter((q) => {
    const st = state.questState?.[q.id] || 0;
    const isRouteSel = selectedIds.has(q.id);
    if (mapUi.questScope === 0 && st !== 1 && st !== 3 && !isRouteSel) return false;
    if (mapUi.questScope === 1 && !isRouteSel) return false;
    if (mapUi.search) {
      const term = mapUi.search.toLowerCase();
      if (!q.name.toLowerCase().includes(term) && !q.trader.toLowerCase().includes(term)) return false;
    }
    return true;
  });
  const searchText = mapUi.search.trim().toLocaleLowerCase('ru');
  const pointResults = searchText ? [
    ...(data.extracts?.[mapKey] || []).filter((x) => (x.name || '').toLocaleLowerCase('ru').includes(searchText)).map((x) => ({ kind: 'Выход', name: x.name, x: x.x, z: x.z, raw: x })),
    ...(data.locks?.[mapKey] || []).filter((x) => `${x.keyName || ''} ${x.keyShort || ''}`.toLocaleLowerCase('ru').includes(searchText)).map((x) => ({ kind: 'Ключ', name: x.keyName || x.keyShort, x: x.x, z: x.z, raw: x })),
  ].slice(0, 15) : [];

  container.innerHTML = `
    <div class="map-shell" data-mobile-panel="${mapUi.mobilePanel}">
      <aside id="mp-left-panel" class="map-rail-left ${mapUi.leftCollapsed || mapUi.cleanMap ? 'collapsed' : ''}">
        <input type="search" data-search class="input" id="mp-search" placeholder="Поиск точек и квестов (Ctrl+F)" value="${esc(mapUi.search)}" />
        ${searchText ? `<div><div class="map-section-label" style="margin-bottom:6px">ТОЧКИ НА КАРТЕ · ${pointResults.length}</div>${pointResults.length ? pointResults.map((p, index) => `<button class="list-row" data-search-point="${index}" style="width:100%;text-align:left;padding:7px 8px;background:var(--panel);color:var(--text);font-family:inherit"><span class="badge">${esc(p.kind)}</span><span style="overflow:hidden;text-overflow:ellipsis">${esc(p.name)}</span></button>`).join('') : '<div class="muted" style="font-size:11px">Выходы и ключи не найдены. Задания ищутся справа.</div>'}</div>` : ''}

        <div>
          <div class="map-section-label" style="margin-bottom:6px">Локации</div>
          <div style="display:flex;flex-direction:column;gap:3px">
            ${(data.mapOrder || [])
              .map((mk) => {
                const cnt = mapActiveCount[mk] || 0;
                const active = mk === mapKey;
                return `
                <button class="list-row ${active ? 'selected' : ''}" data-select-map="${esc(mk)}" style="padding:5px 8px;justify-content:space-between;background:${active ? '' : 'transparent'};border:${active ? '' : 'none'};color:var(--text);font-family:inherit">
                  <span style="display:flex;align-items:center;gap:8px;min-width:0">
                    <img src="${mapThumbUrl(mk)}" style="width:28px;height:20px;border-radius:4px;object-fit:cover;border:1px solid var(--border);flex-shrink:0" onerror="this.style.display='none'" />
                    <span style="font-weight:${active ? 700 : 500};white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(mapDisplayName(data, mk))}</span>
                  </span>
                  ${cnt > 0 ? `<span class="badge badge-accent">${cnt}</span>` : ''}
                </button>`;
              })
              .join('')}
          </div>
        </div>

        <div>
          <div style="display:flex;align-items:center;justify-content:space-between;margin-bottom:6px">
            <span class="map-section-label">Слои карты</span>
            <div style="display:flex;gap:3px">
              <button class="btn btn-sm layer-preset" data-layer-preset="all" title="Показать все слои">Всё</button>
              <button class="btn btn-sm layer-preset" data-layer-preset="tactical" title="Только квесты, выходы и боссы">Рейд</button>
              <button class="btn btn-sm layer-preset" data-layer-preset="clean" title="Минимум меток">Чисто</button>
            </div>
          </div>
          <div class="chips" style="gap:5px">
            ${[
              ['showPmc', 'ЧВК', '#48e078'],
              ['showScav', 'Дикие', '#f5c638'],
              ['showShared', 'Совм.', '#4cc4f5'],
              ['showTransitions', 'Переходы', '#6ab2ff'],
              ['showZones', 'Цели', '#f5bc48'],
              ['showKeys', 'Ключи', '#c48aff'],
              ['showBosses', 'Боссы', '#f25662'],
              ['showHazards', 'Опасности', '#e84848'],
              ['showPlaces', 'Места', '#93a288'],
            ]
              .map(
                ([prop, label, dot]) =>
                  `<button class="chip layer-chip ${config[prop] ? 'active' : ''}" data-layer="${prop}"><span class="layer-dot" style="background:${dot}"></span>${label}</button>`
              )
              .join('')}
          </div>

          <div style="margin-top:8px">
            <div class="map-section-label" style="margin-bottom:6px">Тема фона</div>
            <div class="map-theme-grid">
              ${MAP_THEMES.map(([key, label]) => `<button class="theme-pick ${mapUi.texture === key ? 'active' : ''}" data-map-theme="${key}" title="Тема подложки карты: ${label}"><span class="theme-pick-preview" style="${key ? `background-image:url('${mapTextureUrl(key)}')` : ''}"></span><span class="theme-pick-label">${label}</span></button>`).join('')}
            </div>
          </div>
        </div>

        <div class="card-alt" style="display:flex;flex-direction:column;gap:8px;margin-top:auto">
          <div style="display:flex;justify-content:space-between;align-items:center">
            <strong style="font-size:12px">Позиция (скриншоты)</strong>
            <input type="checkbox" id="mp-ss-toggle" ${config.screenshotTracking ? 'checked' : ''} style="accent-color:var(--accent)" />
          </div>
          <div class="muted mono" style="font-size:11px" id="mp-player-coords">
            ${
              state.player?.[mapKey]
                ? `X: ${state.player[mapKey].x.toFixed(1)}, Z: ${state.player[mapKey].z.toFixed(1)}`
                : 'ПКМ по карте — задать'
            }
          </div>
          <div style="display:flex;gap:6px">
            <button class="btn btn-sm" id="mp-center-player" style="flex:1">На мне (C)</button>
            <button class="btn btn-sm" id="mp-latest-ss" style="flex:1">Последний</button>
          </div>
          <div style="display:flex;gap:6px">
            <button class="btn btn-sm" id="mp-legend-btn" style="flex:1">Легенда</button>
            <button class="btn btn-sm" id="mp-clear-player" title="Сбросить позицию игрока">Сброс</button>
          </div>
        </div>
      </aside>

      <section class="map-center">
        <div class="map-topbar">
          <button class="icon-btn" id="mp-toggle-left" aria-controls="mp-left-panel" aria-expanded="${compactMap() ? mapUi.mobilePanel === 'left' : !mapUi.leftCollapsed && !mapUi.cleanMap}" title="Скрыть/показать панель локаций">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="3" y="3" width="18" height="18" rx="2"/><line x1="9" y1="3" x2="9" y2="21"/></svg>
          </button>
          <strong style="font-size:14px;white-space:nowrap">${esc(mapDisplayName(data, mapKey))}</strong>
          <button type="button" class="icon-btn" id="mp-item-search" aria-label="Быстрый поиск предмета" title="Быстрый поиск предмета (Ctrl+K)">
            <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="10.5" cy="10.5" r="6.5"/><path d="m16 16 4 4"/></svg>
          </button>
          <div class="tabs map-mode" style="padding:2px;gap:2px;margin-left:4px">
            <button class="tab-btn ${mapUi.mode === 'preraid' ? 'active' : ''}" data-map-mode="preraid" style="height:24px;padding:0 9px;font-size:11px">До рейда</button>
            <button class="tab-btn ${mapUi.mode === 'inraid' ? 'active' : ''}" data-map-mode="inraid" style="height:24px;padding:0 9px;font-size:11px">В рейде</button>
          </div>
          <div class="chips map-floors" style="margin-left:4px;flex-wrap:wrap">
            ${floors
              .map(
                (f, idx) =>
                  `<button class="chip ${curFloor?.viewId === f.viewId ? 'active' : ''}" data-floor="${esc(f.viewId)}" style="height:26px;font-size:11.5px">${idx + 1}. ${esc(f.label)}</button>`
              )
              .join('')}
          </div>
          <div class="map-tools">
            <button class="btn btn-sm ${mapUi.tool === 'ruler' ? 'tool-active' : ''}" id="mp-tool-ruler" title="Линейка — замер дистанции (R)">${ICONS.ruler}</button>
            <button class="btn btn-sm ${mapUi.tool === 'pin' ? 'tool-active' : ''}" id="mp-tool-pin" title="Тактическая метка (P или Shift+ЛКМ)">${ICONS.pin}</button>
            <button class="icon-btn" id="mp-zoom-out" title="Отдалить (−)" style="width:28px;height:28px">−</button>
            <button class="icon-btn" id="mp-zoom-in" title="Приблизить (+)" style="width:28px;height:28px">+</button>
            <button class="btn btn-sm" id="mp-fit-btn">Вписать</button>
            <button class="btn btn-sm" id="mp-build-route">Маршрут (${localRouteCount})</button>
            ${(localRouteCount > 0 || mapUi.routeTarget) ? `<button class="icon-btn" id="mp-clear-route-top" title="Сбросить маршрут">${ICONS.close}</button>` : ''}
            <button class="btn btn-sm btn-accent" id="mp-open-prep">Подготовка →</button>
            <button type="button" class="btn btn-sm" data-ally-menu title="Добавить последнюю позицию союзника">Союзник</button>
            <button class="btn btn-sm" id="mp-minimap-btn" title="Открыть отдельную мини-карту поверх игры (Alt+N)">${ICONS.minimap} Мини-карта</button>
            <button class="btn btn-sm ${mapUi.cleanMap ? 'btn-accent' : ''}" id="mp-clean-map" title="Скрыть панели и оставить больше места карте">${mapUi.cleanMap ? 'Вернуть панели' : 'Чистая карта'}</button>
            <button class="icon-btn" id="mp-fullscreen-btn" title="На весь экран (F11)">${ICONS.fullscreen}</button>
            <button class="icon-btn" id="mp-toggle-right" aria-controls="mp-right-panel" aria-expanded="${compactMap() ? mapUi.mobilePanel === 'right' : !mapUi.rightCollapsed && !mapUi.cleanMap}" title="Скрыть/показать панель квестов">
              <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="3" y="3" width="18" height="18" rx="2"/><line x1="15" y1="3" x2="15" y2="21"/></svg>
            </button>
          </div>
        </div>

        <div class="map-canvas-wrap" id="mp-canvas-wrap">
          <canvas id="mp-canvas" aria-label="Интерактивная карта: ${esc(mapDisplayName(data, mapKey))}"></canvas>
          <div class="map-message" id="mp-image-status" aria-live="polite" hidden></div>
          ${renderAllyHint()}
          <span class="ally-mark-status map-ally-caption" data-ally-status hidden></span>
          ${mapUi.tool === 'start' ? '<div class="map-start-hint" role="status">Нажмите на карту, чтобы поставить старт</div>' : ''}
          <button type="button" class="map-panel-backdrop" id="mp-close-panel" aria-label="Закрыть панель"></button>
          <div id="mp-tooltip" class="map-tooltip hidden"></div>
          ${mapUi.mode === 'inraid' ? renderInRaidHud(store, mapKey) : ''}
        </div>

        <div class="map-bottombar">
          <span id="mp-hover-info">${esc(mapUi.hoverInfo || mapHelp())}</span>
          <span class="mono" id="mp-zoom-label">${Math.round(mapUi.zoom * 100)}%</span>
        </div>
      </section>

      <aside id="mp-right-panel" class="map-rail-right ${mapUi.rightCollapsed || mapUi.cleanMap ? 'collapsed' : ''}">
        ${planScope ? '<div class="map-plan-label"><span class="badge badge-accent">Следующий рейд</span><button type="button" class="btn btn-sm" id="mp-back-plan">К плану</button></div>' : ''}
        <div style="padding:10px;border-bottom:1px solid var(--border)">
          <div class="tabs" style="width:100%;display:grid;grid-template-columns:repeat(4,minmax(0,1fr))">
            <button class="tab-btn ${mapUi.rightTab === 'quests' ? 'active' : ''}" data-rtab="quests" style="justify-content:center">Квесты</button>
            <button class="tab-btn ${mapUi.rightTab === 'bring' ? 'active' : ''}" data-rtab="bring" style="justify-content:center">Предметы</button>
            <button class="tab-btn ${mapUi.rightTab === 'route' ? 'active' : ''}" data-rtab="route" style="justify-content:center">Маршрут</button>
            <button class="tab-btn ${mapUi.rightTab === 'details' ? 'active' : ''}" data-rtab="details" style="justify-content:center">Детали</button>
          </div>
        </div>

        <div style="flex:1;overflow-y:auto;padding:10px;display:flex;flex-direction:column;gap:8px" id="mp-right-body">
          ${renderRightPanel(store, mapKey, filteredQuests, selectedIds)}
        </div>
      </aside>
    </div>
  `;

  bindMapEvents(container, store, mapKey, curFloor, floors, pointResults);
  loadAndDrawMap(container, store, mapKey, curFloor);
  restoreScrolls(container, savedScrolls);
  if (wantsAutoRoute) {
    const request = mapUi.routeRequest;
    queueMicrotask(() => {
      if (store.currentPage === 'maps' && store.config.lastMap === mapKey && inPlan(store, mapKey) && request === mapUi.routeRequest) {
        buildRoute(container, store, mapKey);
      }
    });
  }
}

function fmtTimer(sec) {
  const m = Math.floor(sec / 60);
  const s = sec % 60;
  return `${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`;
}

function renderInRaidHud(store, mapKey) {
  const { data, state } = store;
  const player = state.player?.[mapKey];
  const extracts = data.extracts?.[mapKey] || [];
  let nearestHtml = '<div class="muted" style="font-size:11px">ПКМ по карте или сделайте скриншот для расчёта выходов</div>';
  if (player && extracts.length) {
    const withDist = extracts
      .map((ex, index) => ({ ex, index, dist: Math.round(Math.hypot(ex.x - player.x, ex.z - player.z)) }))
      .sort((a, b) => a.dist - b.dist)
      .slice(0, 3);
    nearestHtml = `
      <div class="map-hud-extracts">
        ${withDist
          .map(
            ({ ex, index, dist }) => `
          <div class="map-hud-extract" data-hud-extract="${index}" title="Нажмите, чтобы проложить маршрут">
            <span style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(ex.name)}</span>
            <span class="mono badge badge-good" style="font-size:10.5px">${dist} м</span>
          </div>`
          )
          .join('')}
      </div>`;
  }

  return `
    <div class="map-hud" id="mp-inraid-hud">
      <div class="map-hud-header">
        <span class="badge badge-accent">В РЕЙДЕ</span>
        <span class="map-hud-timer" id="mp-hud-timer" style="${mapUi.raidTimerCountdown && mapUi.raidTimerSec <= 300 ? 'color:var(--bad)' : ''}">${fmtTimer(mapUi.raidTimerSec)}</span>
        <div style="display:flex;gap:3px">
          <button class="btn btn-sm" id="mp-hud-ss" style="height:24px;padding:0 6px" title="Обновить позицию из последнего скриншота">${ICONS.refresh}</button>
          <button class="btn btn-sm" id="mp-timer-toggle" style="height:24px;padding:0 6px" title="Таймер рейда">${mapUi.raidTimerRunning ? ICONS.pause : ICONS.play}</button>
          <button class="btn btn-sm" id="mp-timer-reset" style="height:24px;padding:0 6px" title="Сброс таймера">${ICONS.refresh}</button>
        </div>
      </div>
      <div style="display:flex;gap:4px">
        <button class="btn btn-sm" data-timer-preset="2100" style="flex:1;height:22px;font-size:10.5px">35:00</button>
        <button class="btn btn-sm" data-timer-preset="2400" style="flex:1;height:22px;font-size:10.5px">40:00</button>
        <button class="btn btn-sm" data-timer-preset="0" style="flex:1;height:22px;font-size:10.5px">↑ 00:00</button>
      </div>
      <label class="toggle-row" style="font-size:11.5px;padding:0">
        <span>Следить за скриншотами</span>
        <span class="switch" style="transform:scale(0.85);transform-origin:right">
          <input type="checkbox" id="mp-follow-toggle" ${mapUi.followPlayer ? 'checked' : ''} />
          <span class="switch-slider"></span>
        </span>
      </label>
      <div style="display:flex;align-items:center;gap:8px;font-size:11px">
        <span class="muted">Прозрачность</span>
        <input type="range" id="mp-hud-opacity" min="45" max="100" value="${mapUi.hudOpacity}" style="flex:1;accent-color:var(--accent)" />
      </div>
      <div>
        <div class="muted" style="font-size:10.5px;font-weight:700;text-transform:uppercase;margin-bottom:4px">Ближайшие выходы</div>
        ${nearestHtml}
      </div>
    </div>
  `;
}

function renderRightPanel(store, mapKey, filteredQuests, selectedIds) {
  const { data, state } = store;

  if (mapUi.rightTab === 'bring') {
    const chosen = selectedIds;
    const planScope = inPlan(store, mapKey);
    const selected = planScope || Boolean(mapUi.routeTarget) || data.quests.some((q) => chosen.has(q.id) && questOnMap(q, mapKey));
    const plan = planScope ? getRaidPlan(store, mapKey, { excluded: mapUi.skippedObjectives }) : null;
    const { items, questCount, exitCondition, lootStages } = plan ? { ...plan, questCount: plan.quests.length }
      : getMapRaidChecklist(data, state, mapKey, { selected, excluded: mapUi.skippedObjectives, exit: mapUi.routeTarget, profile: store.config.activeProfile });
    const prepared = new Set(store.raidPrep.preparedKeys || []);
    const stage = store.raidCargoStage || 'carry';
    return `<div class="map-cargo-heading"><strong>Предметы рейда</strong><span class="badge">${questCount} заданий</span></div>
      ${renderCargoTabs(items.length, lootStages, stage)}
      ${stage !== 'carry' ? renderCargoObjectives(lootStages[stage], data, stage)
        : items.length ? items.map((item) => {
        const info = data.items?.[item.itemId];
        const preparedKey = item.storageKey || `map:${mapKey}:${item.key}`;
        return `<div class="next-raid-row map-cargo-row">
          <label><input type="checkbox" data-map-prepared="${esc(preparedKey)}" ${(item.prepared ?? prepared.has(preparedKey)) ? 'checked' : ''} />
          <img src="${itemIconUrl(item.itemId)}" alt="" loading="lazy" onerror="this.hidden=true" />
          <span><small>${esc(item.category)}</small><strong>${esc(info?.name || info?.shortName || item.itemId)}</strong><small>${esc(item.quests.join(' · '))}</small></span></label>
          <div class="next-raid-quantity"><span class="badge ${item.estimated ? 'badge-warn' : 'badge-accent'}">${item.estimated ? '≈ ' : ''}×${item.count}</span>
          ${cargoItemButton(item.itemId, data, { compact: true })}</div>
        </div>`;
      }).join('') : '<div class="cargo-empty muted">Для этих целей в базе нет ключей или предметов для установки.</div>'}
      ${exitCondition ? `<div class="card-alt" id="mp-checklist-exit"><strong style="font-size:12px">Выход: ${esc(exitCondition.name)}</strong><div class="muted" style="font-size:12px">${esc(exitCondition.text)}</div></div>` : ''}
      ${stage === 'carry' ? '<div class="muted" style="font-size:11px">≈ — ориентировочное количество. Отметки хранятся для карты и режима.</div>' : ''}`;
  }

  if (mapUi.rightTab === 'quests') {
    return `
      <div class="tabs" style="width:100%;display:grid;grid-template-columns:1fr 1fr 1fr">
        <button class="tab-btn ${mapUi.questScope === 0 ? 'active' : ''}" data-qscope="0" style="justify-content:center;font-size:11px">Активные</button>
        <button class="tab-btn ${mapUi.questScope === 1 ? 'active' : ''}" data-qscope="1" style="justify-content:center;font-size:11px">В маршруте</button>
        <button class="tab-btn ${mapUi.questScope === 2 ? 'active' : ''}" data-qscope="2" style="justify-content:center;font-size:11px">Все</button>
      </div>
      <div style="display:flex;gap:6px">
        <button class="btn btn-sm" id="mp-route-add-active" style="flex:1">+ Все активные</button>
        <button class="btn btn-sm" id="mp-route-clear">Очистить</button>
      </div>
      ${
        filteredQuests.length
          ? filteredQuests
              .map((q) => {
                const inRoute = selectedIds.has(q.id);
                const st = state.questState?.[q.id] || 0;
                const ptsCount = (data.objectivePoints || []).filter((p) => p.mapKey === mapKey && p.questId === q.id).length;
                const isFocused = mapUi.focusedQuestName && mapUi.focusedQuestName.toLowerCase() === q.name.toLowerCase();
                return `
              <div class="quest-entry">
                <div class="list-row quest-row ${isFocused ? 'quest-row--focused' : ''}">
                  <input type="checkbox" data-route-q="${esc(q.id)}" ${inRoute ? 'checked' : ''} title="Включить в маршрут" />
                  <div class="quest-row-body" data-expand-q="${esc(q.id)}" title="Раскрыть цели задания">
                    <div class="quest-row-head"><span class="quest-name">${esc(q.name)}</span></div>
                    <div class="quest-meta">
                      <span>${esc(q.trader)}</span>
                      ${ptsCount > 0 ? `<span class="badge badge-warn">${ICONS.pin} ${ptsCount}</span>` : `<span class="badge">Вся карта</span>`}
                    </div>
                  </div>
                  <button class="icon-btn" data-goto-q="${esc(q.id)}" title="Показать цель на карте">${ICONS.crosshair}</button>
                </div>
                ${mapUi.expandedQuestId === q.id ? `<div class="quest-objectives">${(q.objectives || []).length ? (q.objectives || []).map((o) => { const count = Math.max(1, o.count || 1); const value = state.objectiveState?.[`${q.id}.${o.id}`] || 0; const done = value >= count; return `<div class="quest-objective ${done ? 'quest-objective--done' : ''}">${done ? ICONS.check : ICONS.circle} <span>${esc(o.text || 'Цель')}</span> ${count > 1 ? `<span class="badge">${Math.min(value, count)}/${count}</span>` : ''}</div>`; }).join('') : '<span class="muted">Цели отсутствуют в базе</span>'}<button class="btn btn-sm quest-objectives-open" data-open-quest="${esc(q.id)}">Подробнее о задании</button></div>` : ''}
              </div>`;
              })
              .join('')
          : '<div class="map-empty">Нет квестов по выбранному фильтру</div>'
      }
    `;
  }

  if (mapUi.rightTab === 'route') {
    const extracts = data.extracts?.[mapKey] || [];
    const totalDist = mapUi.routeLegs.reduce((acc, l) => acc + (l.distanceMeters || 0), 0);
    const warnings = [...new Set(mapUi.routeLegs.flatMap((leg) => leg.warnings || []))];
    const estimated = mapUi.routeLegs.some((leg) => leg.isStraightEstimate || leg.hasUnverifiedSegments ||
      leg.segments?.some((part) => part.kind !== 'mapped'));
    const mapped = mapUi.routeLegs.some((leg) => leg.usesMappedPassage || leg.segments?.some((part) => part.kind === 'mapped'));
    const mappedNames = [...new Set(mapUi.routeLegs.flatMap((leg) => (leg.segments || [])
      .filter((part) => part.kind === 'mapped' && part.passageLabel).map((part) => part.passageLabel)))];
    const access = routeAccess(store, mapKey);
    const routeKeys = [...new Map((data.locks?.[mapKey] || []).filter((lk) => lk.keyId)
      .map((lk) => [lk.keyId, lk.keyName || lk.keyShort || lk.keyId])).entries()]
      .sort((a, b) => a[1].localeCompare(b[1], 'ru'));
    const player = state.player?.[mapKey];
    const startText = mapUi.tool === 'start' ? 'Нажмите на карту' : player ? 'Перенести старт' : 'Указать старт';
    const targetRequirement = mapUi.routeTarget?.requirement?.trim();
    return `
      <div>
        <label class="muted" for="mp-route-extract" style="display:block;font-size:11px;margin-bottom:4px">Целевой выход</label>
        <select class="select" id="mp-route-extract" style="width:100%">
          <option value="">Без выхода</option>
          ${extracts
            .map(
              (ex, index) =>
                `<option value="${index}" ${mapUi.routeTarget === ex ? 'selected' : ''}>${esc(ex.name)} (${esc(ex.faction)})</option>`,
            )
            .join('')}
        </select>
      </div>
      <details class="card-alt route-access" id="mp-route-access" ${mapUi.routeAccessOpen ? 'open' : ''}>
        <summary>Условия прохода</summary>
        <p class="muted">Укажите только то, что есть в этом рейде. Приложение не определяет состояние дверей и питания в игре.</p>
        <label><input type="checkbox" id="mp-route-power" ${access.powerOn ? 'checked' : ''}> Питание включено</label>
        ${routeKeys.length ? `<div class="route-key-list" aria-label="Ключи с собой">${routeKeys.map(([id, name]) =>
          `<label><input type="checkbox" data-route-key value="${esc(id)}" ${access.keyIds.includes(id) ? 'checked' : ''}> ${esc(name)}</label>`).join('')}</div>` : ''}
      </details>
      ${targetRequirement ? `<div class="card-alt muted" style="font-size:12px">Условие выхода: ${esc(targetRequirement)}</div>` : ''}
      <button class="btn btn-sm ${mapUi.tool === 'start' ? 'btn-accent' : ''} ${mapUi.routeBusy ? 'loading' : ''}" id="mp-route-start" aria-pressed="${mapUi.tool === 'start'}">${startText}</button>
      ${mapUi.routeBusy ? '<div class="muted" role="status">Строим маршрут…</div>' : ''}
      ${mapUi.routeError ? '<div class="card-alt" role="alert">Маршрут не рассчитан. Нажмите «Маршрут», чтобы повторить.</div>' : ''}
      <div style="display:flex;justify-content:space-between;align-items:center">
        <span class="muted">Остановок: <strong>${mapUi.routeStops.length}</strong></span>
        <span class="mono badge badge-accent">${mapUi.routeLegs.length ? `${estimated ? '≈ ' : ''}${Math.round(totalDist)} м` : '—'}</span>
      </div>
      ${!player && (mapUi.routeStops.length || mapUi.routeTarget) ? '<div class="card-alt muted" style="font-size:11.5px">Старт не задан. Укажите его на карте, чтобы добавить путь до первой точки.</div>' : ''}
      ${mapUi.routeLegs.length ? '<div class="muted" style="font-size:11px">Маршрут в проекции сверху. Переходы между этажами не рассчитаны.</div>' : ''}
      ${mapUi.routeLegs.length && store.config.lastFloor !== 'sat' && (data.floors?.[mapKey] || []).some((f) => f.viewId === 'sat') ? '<button id="mp-route-overview" class="btn btn-sm">Показать маршрут на спутниковой карте</button>' : ''}
      ${mapped ? `<div class="card-alt route-mapped-note"><strong>Сплошная линия: размеченный проход</strong>
        <div class="muted">${mappedNames.length ? esc(mappedNames.join(' · ')) : 'Пилотная разметка по карте'}. Не проверено в игре.</div></div>` : ''}
      ${estimated ? '<div class="card-alt route-estimated">Пунктир: ориентир, а не гарантированный проход.</div>' : ''}
      ${warnings.length ? `<div class="card-alt route-warnings">${warnings.map((w) => `<div class="route-warning">${ICONS.warning}<span>${esc(w)}</span></div>`).join('')}</div>` : ''}
      ${
        mapUi.routeStops.length
          ? mapUi.routeStops
              .map(
                (stop, i) => `
            <div class="card-alt card-interactive route-stop" data-route-stop-idx="${i}">
              <div class="route-stop-head">
                <span class="badge badge-accent">${i + 1}</span>
                <strong class="route-stop-title">${esc(stop.title)}</strong>
                <button class="icon-btn route-stop-skip" data-route-skip="${i}" title="Исключить остановку">${ICONS.close}</button>
              </div>
              <div class="muted route-stop-text">${esc(stop.text)}</div>
            </div>`
              )
              .join('')
          : (!mapUi.routeTarget && !mapUi.routeBusy ? '<div class="map-empty">Выберите квесты или укажите старт и выход.</div>' : '')
      }
      ${(mapUi.skippedStops || []).length ? '<button class="btn btn-sm" id="mp-route-unskip">Вернуть исключённые остановки</button>' : ''}
      ${(mapUi.routeNoCoords || []).length ? `<div class="card-alt"><div class="map-section-label" style="margin-bottom:4px">Без координат на этой карте (выполняются везде или данных нет)</div>${mapUi.routeNoCoords.map((n) => `<div class="route-no-coords">• ${esc(n.name)}</div>`).join('')}</div>` : ''}
    `;
  }

  // Details tab
  const sel = mapUi.selectedMarker;
  if (!sel) {
    const reqKeys = new Set();
    for (const qid of selectedIds) {
      const q = data.quests.find((x) => x.id === qid);
      if (!q) continue;
      for (const obj of q.objectives || []) {
        for (const kid of obj.requiredKeyIds || []) reqKeys.add(kid);
      }
    }
    return `
      <div class="muted" style="padding:8px 4px">Нажмите на любую метку на карте, чтобы увидеть детали.</div>
      ${
        reqKeys.size
          ? `<div class="card-alt">
               <div class="card-title" style="font-size:12.5px;margin-bottom:6px">🔑 Ключи для маршрута (${reqKeys.size})</div>
               <div style="display:flex;flex-direction:column;gap:4px">
                 ${Array.from(reqKeys)
                   .map((kid) => `<div style="font-size:12px">• ${esc(data.items?.[kid]?.shortName || data.items?.[kid]?.name || kid)}</div>`)
                   .join('')}
               </div>
             </div>`
          : ''
      }
      ${
        mapUi.customPins.length
          ? `<button class="btn btn-sm" id="mp-clear-pins">Очистить свои метки (${mapUi.customPins.length})</button>`
          : ''
      }
      <div class="card-alt" style="display:flex;flex-direction:column;gap:6px">
        <div class="muted" style="font-size:11px;font-weight:700;text-transform:uppercase">Заметки по карте</div>
        <textarea id="mp-map-note" class="input" rows="4" placeholder="Запишите ориентиры, спавны лута или важные детали..." style="height:auto;padding:8px;resize:vertical;font-size:12px">${esc(state.mapNotes?.[mapKey] || '')}</textarea>
      </div>
    `;
  }
  const objKey = sel.questId && sel.objectiveId ? `${sel.questId}.${sel.objectiveId}` : '';
  const selectedObjective = data.quests.find((q) => q.id === sel.questId)?.objectives?.find((o) => o.id === sel.objectiveId);
  const objDone = objKey ? (state.objectiveState?.[objKey] || 0) >= Math.max(1, selectedObjective?.count || 1) : false;
  return `
    <div class="card-alt">
      ${sel.iconUrl ? `<img src="${esc(sel.iconUrl)}" style="width:100%;max-height:150px;object-fit:${sel.questId || sel.category === 'Босс' || sel.isExtract ? 'cover' : 'contain'};border-radius:7px;margin-bottom:8px;border:1px solid var(--border);background:var(--bg);padding:${sel.questId || sel.category === 'Босс' || sel.isExtract ? '0' : '6px'}" onerror="this.style.display='none'" />` : ''}
      <div class="badge badge-accent" style="margin-bottom:6px">${esc(sel.category)}</div>
      <div style="font-size:15px;font-weight:700">${esc(sel.title)}</div>
      ${sel.subtitle ? `<div class="muted" style="margin-top:4px">${esc(sel.subtitle)}</div>` : ''}
      <div class="mono muted" style="font-size:11px;margin-top:8px">X: ${sel.x.toFixed(1)} · Z: ${sel.z.toFixed(1)}</div>
    </div>
    ${
      objKey
        ? `<button class="btn ${objDone ? 'btn-good' : 'btn-accent'}" id="mp-det-complete-obj">${objDone ? `${ICONS.check} Цель выполнена` : `${ICONS.check} Отметить цель выполненной`}</button>`
        : ''
    }
      ${sel.questId ? `<div id="mp-det-wiki-photos" style="margin-top:8px"></div>` : ''}
      ${sel.isExtract ? `<div class="card-alt" id="mp-det-extract-photos" style="margin-top:8px"><span class="muted">Загрузка фото выхода…</span></div>` : ''}
    ${sel.questId ? `<button class="btn" id="mp-det-open-q">Открыть квест</button>` : ''}
    ${sel.isExtract ? `<button class="btn btn-accent" id="mp-det-set-extract">Выбрать как целевой выход</button>` : ''}
    ${sel.targetMapKey ? `<button class="btn btn-accent" id="mp-det-goto-map" data-target-map="${esc(sel.targetMapKey)}">Перейти на карту: ${esc(mapDisplayName(data, sel.targetMapKey))} →</button>` : ''}
  `;
}

function bindMapEvents(container, store, mapKey, curFloor, floors, pointResults = []) {
  bindAllyMap(container, store, mapKey);
  const { config, state, data } = store;

  bindCargoControls(container, {
    onStage: (value) => { store.raidCargoStage = value; renderMaps(container, store); },
    onItem: openItemQuick, onQuest: openQuest,
  });
  container.querySelector('#mp-item-search')?.addEventListener('click', () => openCommandPalette({ itemsOnly: true }));
  const searchEl = container.querySelector('#mp-search');
  searchEl?.addEventListener('input', (e) => {
    mapUi.search = e.target.value;
    renderMaps(container, store);
    const next = container.querySelector('#mp-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });
  container.querySelectorAll('[data-search-point]').forEach((btn) => btn.addEventListener('click', () => {
    const point = pointResults[Number(btn.dataset.searchPoint)];
    const canvas = container.querySelector('#mp-canvas');
    const projector = mapUi.img && createProjector(data.maps?.[mapKey], mapUi.img.width, mapUi.img.height);
    if (!point || !canvas || !projector) { showToast('Дождитесь загрузки карты'); return; }
    const position = projector.toImage(point.x, point.z);
    mapUi.needFit = false;
    mapUi.zoom = Math.max(0.7, mapUi.zoom);
    mapUi.offsetX = canvas.width / 2 - position.x * mapUi.zoom;
    mapUi.offsetY = canvas.height / 2 - position.y * mapUi.zoom;
    mapUi.selectedMarker = { category: point.kind, title: point.name, subtitle: point.raw.requirement || point.raw.faction || point.raw.lockType || '', x: point.x, z: point.z, color: point.kind === 'Выход' ? '#48e078' : '#c48aff', isExtract: point.kind === 'Выход', raw: point.raw, mapKey };
    mapUi.rightTab = 'details';
    openMapPanel('right');
    if (point.kind === 'Ключ') config.showKeys = true;
    else { config.showPmc = true; config.showScav = true; config.showShared = true; }
    renderMaps(container, store);
  }));

  container.querySelectorAll('[data-map-mode]').forEach((btn) => {
    btn.addEventListener('click', () => {
      mapUi.mode = btn.dataset.mapMode;
      if (mapUi.mode === 'inraid') {
        mapUi.leftCollapsed = true;
        config.screenshotTracking = true;
        saveConfig();
      } else {
        mapUi.leftCollapsed = false;
      }
      renderMaps(container, store);
    });
  });

  container.querySelectorAll('[data-layer-preset]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const p = btn.dataset.layerPreset;
      if (p === 'all') {
        Object.assign(config, { showPmc: true, showScav: true, showShared: true, showTransitions: true, showZones: true, showKeys: true, showBosses: true, showHazards: true, showPlaces: true });
      } else if (p === 'tactical') {
        Object.assign(config, { showPmc: true, showScav: true, showShared: true, showTransitions: false, showZones: true, showKeys: false, showBosses: true, showHazards: true, showPlaces: true });
      } else {
        Object.assign(config, { showPmc: true, showScav: false, showShared: false, showTransitions: false, showZones: true, showKeys: false, showBosses: false, showHazards: false, showPlaces: false });
      }
      saveConfig();
      renderMaps(container, store);
    });
  });

  container.querySelector('#mp-tool-ruler')?.addEventListener('click', () => {
    mapUi.tool = mapUi.tool === 'ruler' ? 'pan' : 'ruler';
    if (mapUi.tool !== 'ruler') mapUi.rulerPoints = [];
    renderMaps(container, store);
    if (mapUi.tool === 'ruler') showToast('Линейка: кликайте по карте для замера · ПКМ сброс');
  });

  container.querySelector('#mp-tool-pin')?.addEventListener('click', () => {
    mapUi.tool = mapUi.tool === 'pin' ? 'pan' : 'pin';
    renderMaps(container, store);
    if (mapUi.tool === 'pin') showToast('Метка: клик по карте ставит/удаляет пин');
  });

  container.querySelector('#mp-clear-player')?.addEventListener('click', () => {
    delete state.player[mapKey];
    if (state.playerDir) delete state.playerDir[mapKey];
    if (state.playerElevation) delete state.playerElevation[mapKey];
    mapUi.playerDir = null;
    saveState();
    buildRoute(container, store, mapKey);
  });

  container.querySelector('#mp-clear-pins')?.addEventListener('click', () => {
    mapUi.customPins = [];
    if (state.customPins) delete state.customPins[mapKey];
    saveState();
    renderMaps(container, store);
  });

  container.querySelector('#mp-follow-toggle')?.addEventListener('change', (e) => {
    mapUi.followPlayer = e.target.checked;
  });

  container.querySelector('#mp-map-note')?.addEventListener('input', (e) => {
    state.mapNotes = state.mapNotes || {};
    state.mapNotes[mapKey] = e.target.value;
    saveState();
  });

  container.querySelectorAll('[data-timer-preset]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const sec = Number(btn.dataset.timerPreset);
      mapUi.raidTimerSec = sec;
      mapUi.raidTimerCountdown = sec > 0;
      mapUi.raidTimerRunning = true;
      ensureRaidTimerInterval();
      const el = container.querySelector('#mp-hud-timer');
      if (el) {
        el.textContent = fmtTimer(mapUi.raidTimerSec);
        el.style.color = '';
      }
      const tbtn = container.querySelector('#mp-timer-toggle');
      if (tbtn) tbtn.innerHTML = ICONS.pause;
    });
  });

  container.querySelector('#mp-timer-toggle')?.addEventListener('click', () => {
    mapUi.raidTimerRunning = !mapUi.raidTimerRunning;
    if (mapUi.raidTimerRunning) ensureRaidTimerInterval();
    const btn = container.querySelector('#mp-timer-toggle');
    if (btn) btn.innerHTML = mapUi.raidTimerRunning ? ICONS.pause : ICONS.play;
  });

  container.querySelector('#mp-timer-reset')?.addEventListener('click', () => {
    mapUi.raidTimerRunning = false;
    mapUi.raidTimerCountdown = false;
    mapUi.raidTimerSec = 0;
    const el = container.querySelector('#mp-hud-timer');
    if (el) {
      el.textContent = fmtTimer(0);
      el.style.color = '';
    }
    const btn = container.querySelector('#mp-timer-toggle');
    if (btn) btn.innerHTML = ICONS.play;
  });

  container.querySelectorAll('[data-hud-extract]').forEach((el) => {
    el.addEventListener('click', () => {
      const ex = data.extracts?.[mapKey]?.[Number(el.dataset.hudExtract)];
      if (!ex) return;
      selectRouteExit(store, mapKey, ex);
      mapUi.rightTab = 'route';
      openMapPanel('right');
      buildRoute(container, store, mapKey);
    });
  });

  container.querySelectorAll('[data-focus-q]').forEach((el) => {
    el.addEventListener('click', () => {
      mapUi.focusedQuestName = el.dataset.focusQ;
      store.mapFocusQuest = el.dataset.focusQ;
      const found = applyMapFocus(container, store, mapKey);
      if (!found) {
        showToast('Этот квест выполняется по всей локации (без конкретной точки)');
      }
      renderMaps(container, store);
    });
  });
  container.querySelectorAll('[data-expand-q]').forEach((el) => {
    el.addEventListener('click', () => {
      mapUi.expandedQuestId = mapUi.expandedQuestId === el.dataset.expandQ ? '' : el.dataset.expandQ;
      renderMaps(container, store);
    });
  });
  container.querySelectorAll('[data-open-quest]').forEach((el) => el.addEventListener('click', () => openQuest(el.dataset.openQuest)));
  container.querySelectorAll('[data-map-prepared]').forEach((el) => {
    el.addEventListener('change', () => {
      setPlanPrepared(store, [el.dataset.mapPrepared], el.checked);
      saveRaidPrep();
    });
  });
  container.querySelector('#mp-clean-map')?.addEventListener('click', () => {
    mapUi.cleanMap = !mapUi.cleanMap;
    renderMaps(container, store);
  });

  container.querySelectorAll('[data-route-skip]').forEach((b) => {
    b.addEventListener('click', (e) => {
      e.stopPropagation();
      const s = mapUi.routeStops[Number(b.dataset.routeSkip)];
      if (!s) return;
      mapUi.skippedStops = [...(mapUi.skippedStops || []), stopKey(s)];
      buildRoute(container, store, mapKey);
    });
  });
  container.querySelector('#mp-route-unskip')?.addEventListener('click', () => {
    mapUi.skippedStops = [];
    buildRoute(container, store, mapKey);
  });

  container.querySelectorAll('[data-route-stop-idx]').forEach((el) => {
    el.addEventListener('click', () => {
      const stop = mapUi.routeStops[Number(el.dataset.routeStopIdx)];
      const info = data.maps?.[mapKey];
      const canvas = container.querySelector('#mp-canvas');
      if (!stop || !info || !mapUi.img || !canvas) return;
      if (compactMap()) {
        mapUi.mobilePanel = '';
        container.querySelector('.map-shell').dataset.mobilePanel = '';
        container.querySelector('#mp-toggle-right')?.setAttribute('aria-expanded', 'false');
      }
      const proj = createProjector(info, mapUi.img.width, mapUi.img.height);
      const pt = proj.toImage(stop.x, stop.z);
      mapUi.zoom = Math.max(1.2, mapUi.zoom);
      mapUi.offsetX = canvas.width / 2 - pt.x * mapUi.zoom;
      mapUi.offsetY = canvas.height / 2 - pt.y * mapUi.zoom;
      drawMap(container, store, mapKey);
    });
  });

  container.querySelectorAll('[data-select-map]').forEach((btn) => {
    btn.addEventListener('click', () => {
      if (inPlan(store, mapKey) && setPlanMap(store, btn.dataset.selectMap)) {
        store.pendingRaidRoute = true;
        saveRaidPrep();
      }
      config.lastMap = btn.dataset.selectMap;
      config.lastFloor = '';
      mapUi.needFit = true;
      resetRoute();
      mapUi.mobilePanel = '';
      saveConfig();
      renderMaps(container, store);
    });
  });

  container.querySelectorAll('[data-floor]').forEach((btn) => {
    btn.addEventListener('click', () => {
      config.lastFloor = btn.dataset.floor;
      saveConfig();
      renderMaps(container, store);
    });
  });

  container.querySelectorAll('[data-layer]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const prop = btn.dataset.layer;
      config[prop] = !config[prop];
      saveConfig();
      renderMaps(container, store);
    });
  });

  container.querySelectorAll('[data-map-theme]').forEach((btn) => {
    btn.addEventListener('click', () => {
      mapUi.texture = btn.dataset.mapTheme;
      try { localStorage.setItem('openraid.map-theme', mapUi.texture); } catch {}
      renderMaps(container, store);
    });
  });

  container.querySelectorAll('[data-rtab]').forEach((btn) => {
    btn.addEventListener('click', () => {
      mapUi.rightTab = btn.dataset.rtab;
      renderMaps(container, store);
    });
  });

  container.querySelectorAll('[data-qscope]').forEach((btn) => {
    btn.addEventListener('click', () => {
      mapUi.questScope = Number(btn.dataset.qscope);
      renderMaps(container, store);
    });
  });

  container.querySelectorAll('[data-route-q]').forEach((chk) => {
    chk.addEventListener('change', () => {
      const qid = chk.dataset.routeQ;
      if (inPlan(store, mapKey)) {
        setPlanQuest(store, [qid], chk.checked);
        saveRaidPrep();
      } else {
        const set = new Set(state.selectedRouteQuests || []);
        if (chk.checked) set.add(qid);
        else set.delete(qid);
        state.selectedRouteQuests = [...set];
        saveState();
      }
      buildRoute(container, store, mapKey);
    });
  });

  container.querySelectorAll('[data-goto-q]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const q = data.quests.find((item) => item.id === btn.dataset.gotoQ);
      if (!q) return;
      const point = (data.objectivePoints || []).find((p) => p.mapKey === mapKey && p.questId === q.id && (state.objectiveState?.[`${q.id}.${p.objectiveId}`] || 0) < Math.max(1, q.objectives?.find((o) => o.id === p.objectiveId)?.count || 1));
      const location = (q.objectives || []).flatMap((o) => (o.locations || []).filter((l) => l.mapKey === mapKey && (state.objectiveState?.[`${q.id}.${o.id}`] || 0) < Math.max(1, o.count || 1)).map((l) => ({ ...l, objectiveId: o.id, text: o.text })))[0];
      const target = point || location;
      const canvas = container.querySelector('#mp-canvas');
      const projector = mapUi.img && createProjector(data.maps?.[mapKey], mapUi.img.width, mapUi.img.height);
      if (!target || !canvas || !projector) { showToast('Для этого задания нет известной точки на выбранной карте'); return; }
      const pos = projector.toImage(target.x, target.z);
      mapUi.focusedQuestName = q.name;
      mapUi.focusedQuestId = q.id;
      config.showZones = true;
      mapUi.needFit = false;
      mapUi.zoom = Math.max(0.7, mapUi.zoom);
      mapUi.offsetX = canvas.width / 2 - pos.x * mapUi.zoom;
      mapUi.offsetY = canvas.height / 2 - pos.y * mapUi.zoom;
      mapUi.selectedMarker = { category: 'Цель квеста', title: q.name, subtitle: target.text || '', x: target.x, z: target.z, color: '#f5bc48', questId: q.id, objectiveId: target.objectiveId, mapKey };
      renderMaps(container, store);
    });
  });

  container.querySelector('#mp-toggle-left')?.addEventListener('click', () => {
    if (compactMap()) mapUi.mobilePanel = mapUi.mobilePanel === 'left' ? '' : 'left';
    else mapUi.leftCollapsed = !mapUi.leftCollapsed;
    renderMaps(container, store);
  });

  container.querySelector('#mp-toggle-right')?.addEventListener('click', () => {
    if (compactMap()) mapUi.mobilePanel = mapUi.mobilePanel === 'right' ? '' : 'right';
    else mapUi.rightCollapsed = !mapUi.rightCollapsed;
    renderMaps(container, store);
  });

  container.querySelector('#mp-close-panel')?.addEventListener('click', () => {
    mapUi.mobilePanel = '';
    renderMaps(container, store);
  });
  container.querySelector('#mp-minimap-btn')?.addEventListener('click', () => {
    invoke('toggle_minimap', { show: null });
  });

  container.querySelector('#mp-fullscreen-btn')?.addEventListener('click', () => {
    store.isFullscreen = !store.isFullscreen;
    invoke('set_fullscreen', { fullscreen: store.isFullscreen });
    document.getElementById('sidebar')?.classList.toggle('hidden', store.isFullscreen);
    document.getElementById('status-bar')?.classList.toggle('hidden', store.isFullscreen);
  });

  container.querySelector('#mp-hud-ss')?.addEventListener('click', () => {
    container.querySelector('#mp-latest-ss')?.click();
  });

  container.querySelector('#mp-hud-opacity')?.addEventListener('input', (e) => {
    mapUi.hudOpacity = Number(e.target.value);
    document.body.style.opacity = String(mapUi.hudOpacity / 100);
  });

  container.querySelector('#mp-open-prep')?.addEventListener('click', () => {
    if (setPlanMap(store, mapKey)) saveRaidPrep();
    navigate('prep');
  });

  container.querySelector('#mp-back-plan')?.addEventListener('click', () => navigate('overview'));

  container.querySelector('#mp-zoom-in')?.addEventListener('click', () => zoomMapBy(container, store, mapKey, 1.25));
  container.querySelector('#mp-zoom-out')?.addEventListener('click', () => zoomMapBy(container, store, mapKey, 1 / 1.25));

  container.querySelector('#mp-route-add-active')?.addEventListener('click', () => {
    const scope = inPlan(store, mapKey);
    const candidates = scope ? getRaidPlan(store, mapKey).candidates : data.quests;
    const mapQs = candidates.filter((q) => state.questState?.[q.id] === 1 && questOnMap(q, mapKey));
    if (scope) {
      setPlanQuest(store, mapQs.map((q) => q.id), true);
      saveRaidPrep();
    } else {
      state.selectedRouteQuests = [...new Set([...(state.selectedRouteQuests || []), ...mapQs.map((q) => q.id)])];
      saveState();
    }
    buildRoute(container, store, mapKey);
    showToast(`Добавлено квестов в маршрут: ${mapQs.length}`);
  });

  const clearRoute = () => {
    if (inPlan(store, mapKey)) {
      setPlanQuest(store, routeQuestIds(store, mapKey), false);
      store.raidPrep.selectedExtract = '';
      saveRaidPrep();
    } else {
      const localQuests = new Set(data.quests.filter((q) => questOnMap(q, mapKey)).map((q) => q.id));
      state.selectedRouteQuests = (state.selectedRouteQuests || []).filter((id) => !localQuests.has(id));
      saveState();
    }
    resetRoute();
    renderMaps(container, store);
  };
  container.querySelector('#mp-clear-route-top')?.addEventListener('click', clearRoute);
  container.querySelector('#mp-route-clear')?.addEventListener('click', clearRoute);

  container.querySelector('#mp-fit-btn')?.addEventListener('click', () => {
    mapUi.needFit = true;
    drawMap(container, store, mapKey);
  });

  container.querySelector('#mp-build-route')?.addEventListener('click', () => {
    mapUi.rightTab = 'route';
    openMapPanel('right');
    buildRoute(container, store, mapKey);
  });

  const accessDetails = container.querySelector('#mp-route-access');
  accessDetails?.addEventListener('toggle', () => { if (accessDetails.isConnected) mapUi.routeAccessOpen = accessDetails.open; });
  accessDetails?.addEventListener('change', () => {
    mapUi.routeAccessOpen = accessDetails.open;
    mapUi.accessByMap.set(routeAccessKey(store, mapKey), {
      keyIds: [...accessDetails.querySelectorAll('[data-route-key]:checked')].map((checkbox) => checkbox.value),
      powerOn: accessDetails.querySelector('#mp-route-power').checked,
    });
    if (mapUi.routeBusy || mapUi.routeLegs.length || mapUi.routeTarget) buildRoute(container, store, mapKey);
  });
  container.querySelector('#mp-route-overview')?.addEventListener('click', () => {
    config.lastFloor = 'sat';
    saveConfig();
    renderMaps(container, store);
  });
  container.querySelector('#mp-route-start')?.addEventListener('click', () => {
    mapUi.tool = mapUi.tool === 'start' ? 'pan' : 'start';
    if (compactMap()) mapUi.mobilePanel = '';
    renderMaps(container, store);
  });

  container.querySelector('#mp-route-extract')?.addEventListener('change', (e) => {
    const value = e.target.value;
    selectRouteExit(store, mapKey, value === '' ? null : data.extracts?.[mapKey]?.[Number(value)]);
    buildRoute(container, store, mapKey);
  });

  container.querySelector('#mp-ss-toggle')?.addEventListener('change', (e) => {
    config.screenshotTracking = e.target.checked;
    saveConfig();
  });

  container.querySelector('#mp-latest-ss')?.addEventListener('click', async () => {
    try {
      const ev = await invoke('find_latest_screenshot', { folder: config.screenshotFolder || '' });
      if (!ev) {
        showToast('Скриншоты с координатами не найдены');
        return;
      }
      state.player[mapKey] = { x: ev.x, z: ev.z };
      state.playerElevation[mapKey] = ev.y;
      if (ev.dirX != null && ev.dirZ != null) {
        mapUi.playerDir = { dx: ev.dirX, dz: ev.dirZ };
        state.playerDir = state.playerDir || {};
        state.playerDir[mapKey] = mapUi.playerDir;
      }
      saveState();
      renderMaps(container, store);
      refreshHudExtracts(container, store, mapKey);
    } catch (e) {
      showToast('Ошибка: ' + e);
    }
  });

  container.querySelector('#mp-center-player')?.addEventListener('click', () => {
    const pos = state.player?.[mapKey];
    if (!pos) return showToast('Позиция игрока не задана (ПКМ по карте)');
    const info = data.maps?.[mapKey];
    const img = mapUi.img;
    if (!info || !img) return;
    const proj = createProjector(info, img.width, img.height);
    const pt = proj.toImage(pos.x, pos.z);
    const canvas = container.querySelector('#mp-canvas');
    if (canvas) {
      mapUi.zoom = Math.max(mapUi.zoom, 1.2);
      mapUi.offsetX = canvas.width / 2 - pt.x * mapUi.zoom;
      mapUi.offsetY = canvas.height / 2 - pt.y * mapUi.zoom;
      drawMap(container, store, mapKey);
    }
  });

  container.querySelector('#mp-legend-btn')?.addEventListener('click', () => {
    showModal({
      title: 'Легенда тактической карты',
      bodyHtml: `
        <div class="legend-grid">
          <div class="legend-item"><span class="legend-dot" style="background:#48e078"></span> Выход ЧВК</div>
          <div class="legend-item"><span class="legend-dot" style="background:#f5c638"></span> Выход Диких</div>
          <div class="legend-item"><span class="legend-dot" style="background:#4cc4f5"></span> Совместный выход</div>
          <div class="legend-item"><span class="legend-glyph" style="color:#f5bc48">${ICONS.diamond}</span> Цель квеста</div>
          <div class="legend-item"><span class="legend-glyph" style="color:#c48aff">${ICONS.key}</span> Закрытая дверь / ключ</div>
          <div class="legend-item"><span class="legend-glyph" style="color:#f25662">${ICONS.skull}</span> Спавн босса</div>
          <div class="legend-item"><span class="legend-glyph" style="color:#6ab2ff">${ICONS.transition}</span> Переход между локациями</div>
          <div class="legend-item"><span class="legend-glyph" style="color:#e84848">${ICONS.warning}</span> Опасная зона (мины/снайперы)</div>
        </div>
      `,
    });
  });

  container.querySelector('#mp-det-complete-obj')?.addEventListener('click', () => {
    const sel = mapUi.selectedMarker;
    if (!sel?.questId || !sel?.objectiveId) return;
    const key = `${sel.questId}.${sel.objectiveId}`;
    const q = data.quests.find((x) => x.id === sel.questId);
    const obj = q?.objectives?.find((o) => o.id === sel.objectiveId);
    const target = Math.max(1, obj?.count || 1);
    if ((state.objectiveState?.[key] || 0) >= target) {
      delete state.objectiveState[key];
      showToast('Отметка цели снята');
    } else {
      state.objectiveState[key] = target;
      showToast('Цель квеста отмечена выполненной');
    }
    saveState();
    renderMaps(container, store);
  });
  container.querySelector('#mp-det-open-q')?.addEventListener('click', () => {
    if (mapUi.selectedMarker?.questId) openQuest(mapUi.selectedMarker.questId);
  });
  const extractPhotoBox = container.querySelector('#mp-det-extract-photos');
  if (extractPhotoBox && mapUi.selectedMarker?.isExtract) {
    const marker = mapUi.selectedMarker;
    renderPhotoGallery(extractPhotoBox, {
      title: marker.title, label: 'Фото выхода', limit: 12,
      fetchPhotos: (forceRefresh) => invoke('get_extract_photos', {
        mapKey, extractId: String(marker.raw?.id || ''), extractName: marker.title, forceRefresh,
      }),
      fallback: (target) => renderExtractMapPreview(target, data, mapKey, marker),
    });
  }
  const mpPhotoBox = container.querySelector('#mp-det-wiki-photos');
  if (mpPhotoBox && mapUi.selectedMarker?.questId) {
    renderQuestPhotos(mpPhotoBox, mapUi.selectedMarker.questId, mapUi.selectedMarker.title || 'Фото задания', 4);
  }
  container.querySelector('#mp-det-set-extract')?.addEventListener('click', () => {
    if (mapUi.selectedMarker?.isExtract) {
      selectRouteExit(store, mapKey, mapUi.selectedMarker.raw);
      mapUi.rightTab = 'route';
      openMapPanel('right');
      buildRoute(container, store, mapKey);
    }
  });
  container.querySelector('#mp-det-goto-map')?.addEventListener('click', (e) => {
    const mk = e.currentTarget.dataset.targetMap;
    if (mk) {
      mapUi.needFit = true;
      mapUi.selectedMarker = null;
      openMap(mk);
    }
  });
}

async function buildRoute(container, store, mapKey) {
  const request = ++mapUi.routeRequest;
  const { data, state } = store;
  const current = () => request === mapUi.routeRequest && store.state === state &&
    store.config.lastMap === mapKey && store.currentPage === 'maps' && container.isConnected;
  mapUi.routeBusy = false;
  mapUi.routeError = false;
  const selectedIds = new Set(routeQuestIds(store, mapKey));
  const excluded = new Set(inPlan(store, mapKey) ? store.raidPrep.excludedObjectives || [] : []);
  const stops = [];

  const start0 = state.player?.[mapKey] ? { x: state.player[mapKey].x, z: state.player[mapKey].z } : null;
  const noCoords = [];
  for (const qid of selectedIds) {
    const q = data.quests.find((x) => x.id === qid);
    if (!q) continue;
    const onMap = q.mapKey === mapKey || (q.objectives || []).some((o) => (o.mapKeys || []).includes(mapKey));
    if (!onMap) continue;
    if ((state.questState?.[qid] || 0) >= 2) continue;
    let hasAny = false;
    for (const obj of q.objectives || []) {
      const locs = (obj.locations || []).filter((l) => l.mapKey === mapKey && l.pointKind !== 'spawn');
      const pts = (data.objectivePoints || []).filter((p) => p.mapKey === mapKey && p.questId === qid && p.objectiveId === obj.id);
      if (!locs.length && !pts.length) continue;
      hasAny = true;
      const key = `${qid}.${obj.id}`;
      const target = Math.max(1, obj.count || 1);
      if ((state.objectiveState?.[key] || 0) >= target || obj.optional || excluded.has(key)) continue;
      let chosen = locs.length ? locs : pts.map((p) => ({ x: p.x, z: p.z }));
      if (chosen.length > 1 && (locs.some((l) => l.isAlternative) || !locs.length)) {
        const ref = start0 || { x: chosen[0].x, z: chosen[0].z };
        chosen = [chosen.reduce((b, c) => (Math.hypot(c.x - ref.x, c.z - ref.z) < Math.hypot(b.x - ref.x, b.z - ref.z) ? c : b))];
      }
      for (const c of chosen) {
        stops.push({ questId: qid, objectiveId: obj.id, title: q.name, text: obj.text || 'Цель задания', x: c.x, z: c.z });
      }
    }
    if (!hasAny) noCoords.push({ id: qid, name: q.name });
  }
  mapUi.routeNoCoords = noCoords;

  const objectives = new Set(stops.map(({ questId, objectiveId }) => JSON.stringify([questId, objectiveId])));
  const skipSet = new Set(mapUi.skippedStops || []);
  for (let i = stops.length - 1; i >= 0; i--) {
    if (skipSet.has(stopKey(stops[i]))) stops.splice(i, 1);
  }

  for (const { questId, objectiveId } of stops) objectives.delete(JSON.stringify([questId, objectiveId]));
  mapUi.skippedObjectives = objectives;

  const start = start0;
  const end = mapUi.routeTarget ? { x: mapUi.routeTarget.x, z: mapUi.routeTarget.z } : null;
  mapUi.routeStops = [];
  mapUi.routeLegs = [];
  if (!stops.length && !(start && end)) {
    renderMaps(container, store);
    return;
  }

  mapUi.routeBusy = true;
  renderMaps(container, store);
  try {
    const points = stops.map(({ x, z }) => ({ x, z }));
    const order = points.length > 1 ? await invoke('order_route_points', { points, start, end }) : points.map((_, i) => i);
    if (!current()) return;
    const orderedStops = order.map((idx) => stops[idx]);
    const chain = [start, ...order.map((idx) => points[idx]), end].filter(Boolean);
    const legs = [];
    const access = routeAccess(store, mapKey);
    for (let i = 0; i + 1 < chain.length; i++) {
      legs.push(await invoke('find_nav_path', { mapKey, from: chain[i], to: chain[i + 1], access }));
      if (!current()) return;
    }
    mapUi.routeStops = orderedStops;
    mapUi.routeLegs = legs;
  } catch (e) {
    if (!current()) return;
    mapUi.routeError = true;
    console.error('Ошибка построения маршрута', e);
  }
  if (current()) {
    mapUi.routeBusy = false;
    renderMaps(container, store);
  }
}

function renderExtractMapPreview(target, data, mapKey, marker) {
  const floors = getFloorsForMap(data, mapKey);
  const floor = floors.find((f) => f.viewId === 'sat') || floors[0];
  const info = data.maps?.[mapKey];
  if (!target || !floor || !info) return;
  const image = new Image();
  image.onload = () => {
    if (!target.isConnected) return;
    const projector = createProjector(info, image.naturalWidth, image.naturalHeight);
    if (!projector) return;
    const point = projector.toImage(marker.x, marker.z);
    const iw = image.naturalWidth, ih = image.naturalHeight;
    if (!Number.isFinite(point.x) || !Number.isFinite(point.y) || point.x < 0 || point.y < 0 || point.x > iw || point.y > ih) return;
    const canvas = document.createElement('canvas');
    canvas.width = 480;
    canvas.height = 248;
    canvas.setAttribute('role', 'img');
    canvas.setAttribute('aria-label', 'Место выхода на карте: ' + marker.title);
    const ctx = canvas.getContext('2d');
    if (!ctx) return;
    const w = Math.min(iw, ih * canvas.width / canvas.height, Math.max(iw * 0.26, 420));
    const h = w * canvas.height / canvas.width;
    const x = Math.max(0, Math.min(iw - w, point.x - w / 2));
    const y = Math.max(0, Math.min(ih - h, point.y - h / 2));
    ctx.drawImage(image, x, y, w, h, 0, 0, canvas.width, canvas.height);
    const px = Math.max(10, Math.min(canvas.width - 10, (point.x - x) * canvas.width / w));
    const py = Math.max(10, Math.min(canvas.height - 10, (point.y - y) * canvas.height / h));
    ctx.beginPath();
    ctx.arc(px, py, 7, 0, Math.PI * 2);
    ctx.fillStyle = '#b6e475';
    ctx.fill();
    ctx.strokeStyle = '#141a10';
    ctx.lineWidth = 3;
    ctx.stroke();
    const figure = document.createElement('figure');
    figure.className = 'photo-map-preview';
    const caption = document.createElement('figcaption');
    caption.textContent = 'Место на карте · это не фото';
    figure.append(canvas, caption);
    target.replaceChildren(figure);
  };
  image.src = dataUrl(floor.png);
}

function loadAndDrawMap(container, store, mapKey, curFloor) {
  const wrap = container.querySelector('#mp-canvas-wrap');
  const canvas = container.querySelector('#mp-canvas');
  if (!wrap || !canvas) return;

  const abort = new AbortController();
  const status = container.querySelector('#mp-image-status');
  const label = (text) => {
    if (!status || !status.isConnected) return;
    status.hidden = !text;
    status.textContent = text;
    status.classList.toggle('map-message--loading', text === 'Загружаем карту…');
  };
  const resize = () => {
    const w = wrap.clientWidth;
    const h = wrap.clientHeight;
    if (!w || !h || !wrap.isConnected) return;
    if (canvas.width !== w || canvas.height !== h) {
      // Preserve the center when the side panels or viewport change size.
      if (!mapUi.needFit && mapUi.viewport) {
        mapUi.offsetX += (w - mapUi.viewport.w) / 2;
        mapUi.offsetY += (h - mapUi.viewport.h) / 2;
      }
      canvas.width = w;
      canvas.height = h;
    }
    mapUi.viewport = { w, h };
    drawMap(container, store, mapKey);
  };
  resize();
  const observer = new ResizeObserver(resize);
  observer.observe(wrap);
  mapUi.canvasCleanup = () => { observer.disconnect(); abort.abort(); };

  if (curFloor) {
    const key = `${mapKey}:${curFloor.png}`;
    if (mapUi.imgKey !== key) {
      mapUi.imgKey = key;
      mapUi.img = null;
      mapUi.needFit = true;
      label('Загружаем карту…');
      drawMap(container, store, mapKey);
      const img = new Image();
      img.onload = () => {
        if (mapUi.imgKey !== key || !container.isConnected) return;
        mapUi.img = img;
        const isOverlay = !!container.querySelector('.minimap-shell');
        if (store.currentPage !== 'maps' && !isOverlay) return;
        const imageStatus = container.querySelector('#mp-image-status');
        if (imageStatus) imageStatus.hidden = true;
        if (!isOverlay) applyMapFocus(container, store, mapKey);
        drawMap(container, store, mapKey);
      };
      img.onerror = () => {
        if (mapUi.imgKey !== key || !container.isConnected) return;
        mapUi.imgKey = '';
        mapUi.img = null;
        drawMap(container, store, mapKey);
        const liveStatus = container.querySelector('#mp-image-status');
        if (liveStatus) {
          liveStatus.hidden = false;
          liveStatus.textContent = 'Не удалось загрузить карту. Переключите слой, чтобы повторить.';
          liveStatus.classList.remove('map-message--loading');
        }
      };
      img.src = dataUrl(curFloor.png);
    } else if (!mapUi.img) {
      label('Загружаем карту…');
    } else if (store.mapFocusQuest || store.mapFocusObjectiveId) {
      applyMapFocus(container, store, mapKey);
      drawMap(container, store, mapKey);
    }
  } else {
    mapUi.imgKey = '';
    mapUi.img = null;
    label('Для этой локации нет изображения карты.');
    drawMap(container, store, mapKey);
  }

  const pointers = new Map();
  let origin = null;
  let moved = false;
  const local = (e) => {
    const rect = canvas.getBoundingClientRect();
    return { x: e.clientX - rect.left, y: e.clientY - rect.top };
  };
  const gesture = () => {
    const [a, b] = pointers.values();
    return b ? { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2, d: Math.hypot(a.x - b.x, a.y - b.y) }
      : { ...a, d: 0 };
  };
  const captureOrigin = () => {
    origin = { ...gesture(), zoom: mapUi.zoom, ox: mapUi.offsetX, oy: mapUi.offsetY };
  };
  const signals = { signal: abort.signal };
  canvas.addEventListener('pointerdown', (e) => {
    if (e.button !== 0 || pointers.size >= 2) return;
    if (!pointers.size) moved = false;
    pointers.set(e.pointerId, local(e));
    canvas.setPointerCapture(e.pointerId);
    if (pointers.size > 1) moved = true;
    captureOrigin();
  }, signals);
  canvas.addEventListener('pointermove', (e) => {
    if (pointers.has(e.pointerId)) {
      pointers.set(e.pointerId, local(e));
      const g = gesture();
      const dx = g.x - origin.x, dy = g.y - origin.y;
      if (Math.hypot(dx, dy) > 4) moved = true;
      if (moved) {
        const zoom = origin.d > 0 && g.d > 0 ? clampZoom(origin.zoom * g.d / origin.d, canvas) : origin.zoom;
        mapUi.offsetX = g.x - (origin.x - origin.ox) * zoom / origin.zoom;
        mapUi.offsetY = g.y - (origin.y - origin.oy) * zoom / origin.zoom;
        mapUi.zoom = zoom;
        syncMapZoomLabel(container);
        drawMap(container, store, mapKey);
      }
      return;
    }
    if (e.pointerType === 'touch') return;
    if (e.target !== canvas || !mapUi.img) return;
    const info = store.data.maps?.[mapKey];
    if (!info) return;
    const rect = canvas.getBoundingClientRect();
    const sx = e.clientX - rect.left;
    const sy = e.clientY - rect.top;
    const proj = createProjector(info, mapUi.img.width, mapUi.img.height);
    const markers = collectMarkers(store, mapKey);
    let best = null;
    let bestDist = 16;
    for (const m of markers) {
      const pt = proj.toImage(m.x, m.z);
      const px = pt.x * mapUi.zoom + mapUi.offsetX;
      const py = pt.y * mapUi.zoom + mapUi.offsetY;
      const d = Math.hypot(px - sx, py - sy);
      if (d < bestDist) {
        bestDist = d;
        best = m;
      }
    }
    const prev = mapUi.hoveredMarker;
    const changed = (prev?.title !== best?.title) || (prev?.x !== best?.x) || (prev?.z !== best?.z);
    if (changed) {
      mapUi.hoveredMarker = best;
      canvas.style.cursor = best ? 'pointer' : 'grab';
      const hoverEl = container.querySelector('#mp-hover-info');
      if (hoverEl) {
        hoverEl.textContent = best
          ? `${best.category}: ${best.title}${best.subtitle ? ' · ' + best.subtitle : ''}`
          : mapHelp();
      }
      updateHoverTooltip(container, best, sx, sy, canvas.width, canvas.height);
      drawMap(container, store, mapKey);
    } else if (best) {
      updateHoverTooltip(container, best, sx, sy, canvas.width, canvas.height);
    }
  }, signals);
  const endPointer = (e) => {
    if (!pointers.delete(e.pointerId)) return;
    if (pointers.size) {
      moved = true;
      captureOrigin();
    } else if (!moved && e.type === 'pointerup') {
      const pt = local(e);
      handleMapClick(container, store, mapKey, pt.x, pt.y, e.shiftKey);
    }
  };
  window.addEventListener('openraid-ally-mark', () => drawMap(container, store, mapKey), signals);
  window.addEventListener('openraid-live-state', () => updateRoomStatus(container), signals);
  window.addEventListener('storage', (event) => {
    if (event.key === null || (event.key.startsWith(ALLY_MARK_KEY) && event.key === allyKey(store, mapKey))) {
      drawMap(container, store, mapKey);
    }
  }, signals);
  canvas.addEventListener('pointerup', endPointer, signals);
  canvas.addEventListener('pointercancel', endPointer, signals);
  canvas.addEventListener('lostpointercapture', endPointer, signals);
  canvas.addEventListener('pointerleave', () => {
    if (!mapUi.hoveredMarker) return;
    mapUi.hoveredMarker = null;
    updateHoverTooltip(container, null, 0, 0, canvas.width, canvas.height);
    drawMap(container, store, mapKey);
  }, signals);

  canvas.addEventListener('contextmenu', (e) => {
    e.preventDefault();
    if (e.pointerType === 'touch') return;
    if (mapUi.tool === 'ruler' && mapUi.rulerPoints.length) {
      mapUi.rulerPoints = [];
      drawMap(container, store, mapKey);
      return;
    }
    const pt = local(e);
    if (setRouteStart(store, mapKey, pt.x, pt.y)) buildRoute(container, store, mapKey);
  }, signals);

  canvas.addEventListener('dblclick', (e) => {
    if (mapUi.tool !== 'pan') return;
    const rect = canvas.getBoundingClientRect();
    const mx = e.clientX - rect.left;
    const my = e.clientY - rect.top;
    const newZoom = clampZoom(mapUi.zoom * 1.45, canvas);
    mapUi.offsetX = mx - ((mx - mapUi.offsetX) * newZoom) / mapUi.zoom;
    mapUi.offsetY = my - ((my - mapUi.offsetY) * newZoom) / mapUi.zoom;
    mapUi.zoom = newZoom;
    const zl = container.querySelector('#mp-zoom-label');
    if (zl) zl.textContent = `${Math.round(mapUi.zoom * 100)}%`;
    drawMap(container, store, mapKey);
  });

  canvas.addEventListener('wheel', (e) => {
    e.preventDefault();
    const rect = canvas.getBoundingClientRect();
    const mx = e.clientX - rect.left;
    const my = e.clientY - rect.top;
    const factor = e.deltaY < 0 ? 1.15 : 1 / 1.15;
    const newZoom = clampZoom(mapUi.zoom * factor, canvas);
    mapUi.offsetX = mx - ((mx - mapUi.offsetX) * newZoom) / mapUi.zoom;
    mapUi.offsetY = my - ((my - mapUi.offsetY) * newZoom) / mapUi.zoom;
    mapUi.zoom = newZoom;
    const zl = container.querySelector('#mp-zoom-label');
    if (zl) zl.textContent = `${Math.round(mapUi.zoom * 100)}%`;
    drawMap(container, store, mapKey);
  }, { passive: false });
}

function floorVisible(store, mapKey, y, x, z) {
  const viewId = store.config.lastFloor || '';
  if (y === undefined || y === null || Number.isNaN(y)) return true;
  if (!viewId || viewId === 'sat') return true;
  const exts = store.data.floorExtents?.[mapKey] || [];
  if (!exts.length) return true;
  const inExt = (e) => {
    if (y < e.minY || y > e.maxY) return false;
    if (e.hasBounds && x !== undefined && z !== undefined) {
      if (x < e.minX || x > e.maxX || z < e.minZ || z > e.maxZ) return false;
    }
    return true;
  };
  const mine = exts.filter((e) => e.viewId === viewId);
  if (mine.some(inExt)) return true;
  if (viewId === 'g') {
    // Наземный слой: точки, не попавшие ни в один другой этаж с границами
    return !exts.some((e) => e.viewId !== 'g' && e.hasBounds && inExt(e));
  }
  return false;
}

function collectMarkers(store, mapKey) {
  const { data, config, state } = store;
  const markers = [];
  const fv = (y, x, z) => floorVisible(store, mapKey, y, x, z);

  for (const ex of data.extracts?.[mapKey] || []) {
    if (ex.y && !fv(ex.y, ex.x, ex.z)) continue;
    const f = (ex.faction || '').toLowerCase();
    if (f.includes('pmc') && !config.showPmc) continue;
    if (f.includes('scav') && !config.showScav) continue;
    if (f.includes('shared') && !config.showShared) continue;
    const color = f.includes('pmc') ? '#48e078' : f.includes('scav') ? '#f5c638' : '#4cc4f5';
    const raidIcon = f.includes('pmc') ? markerIconUrl('01_pmc_extraction') : f.includes('shared') ? markerIconUrl('03_coop_extraction') : '';
    markers.push({ category: 'Выход', title: ex.name, subtitle: ex.requirement || ex.faction, x: ex.x, z: ex.z, color, isExtract: true, isShared: f.includes('shared'), raw: ex, raidIcon: !!raidIcon, iconUrl: raidIcon });
  }

  if (config.showTransitions) {
    for (const tr of data.transits?.[mapKey] || []) {
      if (tr.y && !fv(tr.y, tr.x, tr.z)) continue;
      markers.push({ category: 'Переход', title: tr.name, subtitle: `→ ${mapDisplayName(data, tr.targetMapKey)}`, targetMapKey: tr.targetMapKey, x: tr.x, z: tr.z, color: '#6ab2ff', raidIcon: true, iconUrl: markerIconUrl('04_transition') });
    }
  }
  if (config.showKeys) {
    const mode = config.activeProfile || 'pvp';
    const inv = store.raidPrep?.inventoryByMode?.[mode] || {};
    for (const lk of data.locks?.[mapKey] || []) {
      if (lk.y && !fv(lk.y, lk.x, lk.z)) continue;
      const hasKey = lk.keyId && (inv[lk.keyId] || 0) > 0;
      const baseSub = lk.needsPower ? 'Требуется питание' : lk.lockType;
      markers.push({
        category: 'Ключ',
        title: lk.keyShort || lk.keyName,
        subtitle: hasKey ? `✓ Ключ в схроне · ${baseSub}` : baseSub,
        x: lk.x,
        z: lk.z,
        color: hasKey ? '#48e078' : '#c48aff',
        keyId: lk.keyId,
        iconUrl: lk.keyId ? itemIconUrl(lk.keyId) : '',
      });
    }
  }
  if (config.showBosses) {
    for (const bs of data.bossesOnMap?.[mapKey] || []) {
      markers.push({ category: 'Босс', title: bs.names, subtitle: `Шанс: ${bs.chance}`, x: bs.x, z: bs.z, color: '#f25662', raidIcon: true, iconUrl: markerIconUrl('08_boss'), photoUrl: getBossThumbUrl(bs.names) });
    }
  }
  if (config.showZones) {
    const activeIds = new Set(
      data.quests
        .filter((q) => {
          const st = state.questState?.[q.id] || 0;
          return st === 1 || st === 3;
        })
        .map((q) => q.id)
    );
    const covered = new Set();
    for (const q of data.quests) {
      if (!activeIds.has(q.id) && activeIds.size > 0 && q.id !== mapUi.focusedQuestId) continue;
      for (const obj of q.objectives || []) {
        const locs = (obj.locations || []).filter((l) => l.mapKey === mapKey);
        if (!locs.length) continue;
        covered.add(`${q.id}.${obj.id}`);
        const target = Math.max(1, obj.count || 1);
        if ((state.objectiveState?.[`${q.id}.${obj.id}`] || 0) >= target) continue;
        for (const l of locs) {
          if (!fv(l.y, l.x, l.z)) continue;
          const alt = l.isAlternative || l.pointKind === 'spawn';
          const kindLabel = l.pointKind === 'spawn' ? 'Возможное место предмета' : alt ? 'Альтернативная точка' : 'Точная зона';
          markers.push({
            category: 'Цель квеста',
            title: q.name,
            subtitle: `${kindLabel}: ${obj.text}`,
            x: l.x,
            z: l.z,
            color: alt ? '#c9a45a' : '#f5bc48',
            isAlternative: alt,
            questId: q.id,
            objectiveId: obj.id,
            iconUrl: questArtUrl(q.id),
          });
        }
      }
    }
    for (const pt of data.objectivePoints || []) {
      if (pt.mapKey !== mapKey) continue;
      if (covered.has(`${pt.questId}.${pt.objectiveId}`)) continue;
      if (activeIds.size > 0 && !activeIds.has(pt.questId) && pt.questId !== mapUi.focusedQuestId) continue;
      const q = data.quests.find((x) => x.id === pt.questId);
      const tgt = Math.max(1, q?.objectives?.find((o) => o.id === pt.objectiveId)?.count || 1);
      if ((state.objectiveState?.[`${pt.questId}.${pt.objectiveId}`] || 0) >= tgt) continue;
      markers.push({ category: 'Цель квеста', title: q?.name || 'Квест', subtitle: pt.text, x: pt.x, z: pt.z, color: '#f5bc48', questId: pt.questId, objectiveId: pt.objectiveId, iconUrl: questArtUrl(pt.questId) });
    }
  }
  if (mapUi.selectedMarker?.mapKey === mapKey && mapUi.selectedMarker.questId === mapUi.focusedQuestId && !markers.some((m) => m.questId === mapUi.selectedMarker.questId && m.objectiveId === mapUi.selectedMarker.objectiveId && m.x === mapUi.selectedMarker.x && m.z === mapUi.selectedMarker.z)) {
    markers.push(mapUi.selectedMarker);
  }
  return markers;
}

function setRouteStart(store, mapKey, sx, sy) {
  const img = mapUi.img;
  const proj = img && createProjector(store.data.maps?.[mapKey], img.width, img.height);
  if (!proj || !mapUi.zoom) return false;
  const ix = (sx - mapUi.offsetX) / mapUi.zoom;
  const iy = (sy - mapUi.offsetY) / mapUi.zoom;
  if (ix < 0 || iy < 0 || ix > img.width || iy > img.height) {
    showToast('Укажите старт внутри карты');
    return false;
  }
  const state = store.state;
  state.player ??= {};
  state.player[mapKey] = proj.toWorld(ix, iy);
  if (state.playerDir) delete state.playerDir[mapKey];
  if (state.playerElevation) delete state.playerElevation[mapKey];
  mapUi.playerDir = null;
  saveState();
  return true;
}

function handleMapClick(container, store, mapKey, sx, sy, shiftKey = false) {
  const info = store.data.maps?.[mapKey];
  if (!info || !mapUi.img) return;
  const proj = createProjector(info, mapUi.img.width, mapUi.img.height);

  if (['ally', 'share-ally', 'publish-ally'].includes(mapUi.tool)) {
    const ix = (sx - mapUi.offsetX) / mapUi.zoom;
    const iy = (sy - mapUi.offsetY) / mapUi.zoom;
    if (ix < 0 || iy < 0 || ix > mapUi.img.width || iy > mapUi.img.height) {
      showToast('Поставьте отметку внутри карты');
      return;
    }
    const selected = mapUi.tool;
    const floor = ensureFloor(store.config, store.data, mapKey);
    const context = allyContext(store, mapKey);
    const position = { ...proj.toWorld(ix, iy), floor: floor?.viewId === 'sat' ? '' : floor?.viewId || '' };
    const code = encodeAllyMark({ ...context, ...position, at: Date.now() });
    mapUi.tool = 'pan';
    updateAllyHint(container);
    if (selected === 'publish-ally') {
      if (publishLivePosition(context, position)) showToast('Ваша точка передаётся другу.');
      else showToast('Нет связи с комнатой. Подключитесь снова.');
    } else if (selected === 'share-ally') {
      openAllyDialog(container, store, mapKey, code);
    } else {
      try {
        localStorage.setItem(allyKey(store, mapKey), JSON.stringify({ code, source: 'manual' }));
        drawMap(container, store, mapKey);
        showToast('Ручная метка союзника добавлена на 5 минут.');
      } catch { showToast('Не удалось сохранить метку союзника.'); }
    }
    return;
  }

  if (mapUi.tool === 'start') {
    if (setRouteStart(store, mapKey, sx, sy)) {
      mapUi.tool = 'pan';
      openMapPanel('right');
      buildRoute(container, store, mapKey);
    }
    return;
  }

  if (mapUi.tool === 'ruler') {
    const ix = (sx - mapUi.offsetX) / mapUi.zoom;
    const iy = (sy - mapUi.offsetY) / mapUi.zoom;
    const w = proj.toWorld(ix, iy);
    mapUi.rulerPoints.push({ x: w.x, z: w.z });
    drawMap(container, store, mapKey);
    return;
  }

  if (mapUi.tool === 'pin' || shiftKey) {
    // Remove pin if clicked near existing one
    const hitIdx = mapUi.customPins.findIndex((p) => {
      const pt = proj.toImage(p.x, p.z);
      const px = pt.x * mapUi.zoom + mapUi.offsetX;
      const py = pt.y * mapUi.zoom + mapUi.offsetY;
      return Math.hypot(px - sx, py - sy) < 16;
    });
    if (hitIdx >= 0) {
      mapUi.customPins.splice(hitIdx, 1);
      store.state.customPins[mapKey] = mapUi.customPins;
      saveState();
      drawMap(container, store, mapKey);
      return;
    }
    const ix = (sx - mapUi.offsetX) / mapUi.zoom;
    const iy = (sy - mapUi.offsetY) / mapUi.zoom;
    const w = proj.toWorld(ix, iy);
    mapUi.customPins.push({ x: w.x, z: w.z, label: `Метка #${mapUi.customPins.length + 1}` });
    store.state.customPins[mapKey] = mapUi.customPins;
    saveState();
    drawMap(container, store, mapKey);
    return;
  }

  if (container.querySelector('.minimap-shell')) return;
  const markers = collectMarkers(store, mapKey);
  let best = null;
  let bestDist = 18;
  for (const m of markers) {
    const pt = proj.toImage(m.x, m.z);
    const px = pt.x * mapUi.zoom + mapUi.offsetX;
    const py = pt.y * mapUi.zoom + mapUi.offsetY;
    const d = Math.hypot(px - sx, py - sy);
    if (d < bestDist) {
      bestDist = d;
      best = m;
    }
  }
  if (best) {
    mapUi.selectedMarker = best;
    mapUi.rightTab = 'details';
    openMapPanel('right');
    renderMaps(container, store);
  }
}

function drawMap(container, store, mapKey) {
  const canvas = container.querySelector('#mp-canvas');
  if (!canvas) return;
  const ctx = canvas.getContext('2d');
  const W = canvas.width;
  const H = canvas.height;
  ctx.clearRect(0, 0, W, H);

  // Raid OS texture theme as the background under the map; plain #070908 when no theme.
  const themeImg = mapUi.texture ? raidosImage(mapTextureUrl(mapUi.texture), () => { if (container.isConnected) drawMap(container, store, mapKey); }) : null;
  if (themeImg && themeImg.naturalWidth) {
    const cover = Math.max(W / themeImg.naturalWidth, H / themeImg.naturalHeight);
    const dw = themeImg.naturalWidth * cover;
    const dh = themeImg.naturalHeight * cover;
    ctx.drawImage(themeImg, (W - dw) / 2, (H - dh) / 2, dw, dh);
  } else {
    ctx.fillStyle = '#070908';
    ctx.fillRect(0, 0, W, H);
  }

  const iconRedraw = () => { if (container.isConnected) drawMap(container, store, mapKey); };

  const img = mapUi.img;
  const info = store.data.maps?.[mapKey];
  if (!img || !info || W <= 24 || H <= 24) return;

  if (mapUi.needFit) {
    mapUi.needFit = false;
    const sheet = compactMap() && mapUi.mobilePanel === 'right' ? container.querySelector('#mp-right-panel') : null;
    const visibleH = sheet ? sheet.getBoundingClientRect().top - canvas.getBoundingClientRect().top : H;
    const fitH = Math.max(Math.min(H, 140), Math.min(H, visibleH));
    const scale = Math.min((W - 24) / img.width, (fitH - 24) / img.height);
    mapUi.zoom = scale;
    mapUi.offsetX = (W - img.width * scale) / 2;
    mapUi.offsetY = (fitH - img.height * scale) / 2;
    const zl = container.querySelector('#mp-zoom-label');
    if (zl) zl.textContent = `${Math.round(mapUi.zoom * 100)}%`;
  }

  ctx.save();
  ctx.translate(mapUi.offsetX, mapUi.offsetY);
  ctx.scale(mapUi.zoom, mapUi.zoom);
  ctx.drawImage(img, 0, 0);
  ctx.restore();

  const proj = createProjector(info, img.width, img.height);
  if (!proj) return;
  const toScreen = (x, z) => {
    const p = proj.toImage(x, z);
    return { x: p.x * mapUi.zoom + mapUi.offsetX, y: p.y * mapUi.zoom + mapUi.offsetY };
  };

  // Hazards
  if (store.config.showHazards) {
    for (const hz of store.data.hazards?.[mapKey] || []) {
      if (hz.outline?.length >= 3) {
        ctx.beginPath();
        hz.outline.forEach((p, idx) => {
          const sp = toScreen(p.x, p.z);
          if (idx === 0) ctx.moveTo(sp.x, sp.y);
          else ctx.lineTo(sp.x, sp.y);
        });
        ctx.closePath();
        ctx.fillStyle = 'rgba(232, 72, 72, 0.18)';
        ctx.fill();
        ctx.strokeStyle = 'rgba(232, 72, 72, 0.75)';
        ctx.lineWidth = 1.5;
        ctx.stroke();
      }
    }
  }

  // Landmarks
  if (store.config.showPlaces && mapUi.zoom > 0.35) {
    ctx.font = '600 11px Inter, sans-serif';
    ctx.textAlign = 'center';
    for (const pl of store.data.places?.[mapKey] || []) {
      const sp = toScreen(pl.x, pl.z);
      ctx.fillStyle = 'rgba(0,0,0,0.65)';
      ctx.fillText(pl.name, sp.x + 1, sp.y + 1);
      ctx.fillStyle = 'rgba(235,241,226,0.78)';
      ctx.fillText(pl.name, sp.x, sp.y);
    }
  }

  // Graph points are X/Z only. Do not draw the full route over individual floors.
  const floor = store.config.lastFloor;
  const overviewFloor = !floor || floor === 'sat' || !(store.data.floors?.[mapKey] || []).some((f) => f.viewId === 'sat');
  if (overviewFloor && mapUi.routeLegs.length) {
    ctx.save();
    ctx.lineWidth = 3;
    for (const leg of mapUi.routeLegs) {
      if (leg.segments?.length) {
        for (const part of leg.segments) {
          if (!part.from || !part.to) continue;
          const a = toScreen(part.from.x, part.from.z);
          const b = toScreen(part.to.x, part.to.z);
          ctx.strokeStyle = part.kind === 'mapped' ? '#acd068' : '#f5bc48';
          ctx.setLineDash(part.kind === 'mapped' ? [] : part.kind === 'connector' ? [2, 4] : [7, 5]);
          ctx.beginPath();
          ctx.moveTo(a.x, a.y);
          ctx.lineTo(b.x, b.y);
          ctx.stroke();
        }
        continue;
      }
      const approximate = leg.isStraightEstimate || leg.hasUnverifiedSegments;
      ctx.strokeStyle = approximate ? '#f5bc48' : '#acd068';
      ctx.setLineDash(approximate ? [7, 5] : []);
      ctx.beginPath();
      leg.waypoints.forEach((wp, i) => {
        const sp = toScreen(wp.x, wp.z);
        if (i === 0) ctx.moveTo(sp.x, sp.y);
        else ctx.lineTo(sp.x, sp.y);
      });
      ctx.stroke();
    }
    ctx.restore();
  }

  // Markers with clustering for dense keys at low zoom + distinct vector icons & label collision avoidance
  const rawMarkers = collectMarkers(store, mapKey);
  const markers = [];
  if (mapUi.zoom < 0.72) {
    const keyClusters = [];
    for (const m of rawMarkers) {
      if (m.category !== 'Ключ') {
        markers.push(m);
        continue;
      }
      const sp = toScreen(m.x, m.z);
      const cl = keyClusters.find((c) => Math.hypot(c.sx - sp.x, c.sy - sp.y) < 22);
      if (cl) {
        cl.count++;
        cl.items.push(m);
      } else {
        keyClusters.push({ sx: sp.x, sy: sp.y, count: 1, first: m, items: [m] });
      }
    }
    for (const cl of keyClusters) {
      if (cl.count === 1) markers.push(cl.first);
      else markers.push({ ...cl.first, title: `Ключи (${cl.count})`, subtitle: cl.items.map((x) => x.title).slice(0, 4).join(', '), isCluster: true, clusterCount: cl.count });
    }
  } else {
    markers.push(...rawMarkers);
  }
  const searchQ = (mapUi.search || '').trim().toLowerCase();
  const focusQ = (mapUi.focusedQuestName || '').trim().toLowerCase();
  const placedLabels = [];
  const labelCollides = (x, y, w, h) => {
    for (const b of placedLabels) {
      if (x < b.x + b.w && x + w > b.x && y < b.y + b.h && y + h > b.y) return true;
    }
    return false;
  };
  for (const m of markers) {
    const sp = toScreen(m.x, m.z);
    if (sp.x < -30 || sp.y < -30 || sp.x > W + 30 || sp.y > H + 30) continue;
    const isMatch = !searchQ || m.title.toLowerCase().includes(searchQ) || (m.subtitle || '').toLowerCase().includes(searchQ);
    const isHov = mapUi.hoveredMarker && mapUi.hoveredMarker.x === m.x && mapUi.hoveredMarker.z === m.z && mapUi.hoveredMarker.title === m.title;
    const isSel = mapUi.selectedMarker && mapUi.selectedMarker.x === m.x && mapUi.selectedMarker.z === m.z && mapUi.selectedMarker.title === m.title;
    const isQuestFocused = focusQ && m.questId && m.title.toLowerCase() === focusQ;

    ctx.save();
    if (!isMatch) ctx.globalAlpha = 0.22;
    drawMarkerIcon(ctx, m, sp, isHov, isSel, isQuestFocused, iconRedraw);

    if (mapUi.zoom > 0.55 || m.isExtract || m.questId || (searchQ && isMatch) || isHov || isSel || isQuestFocused) {
      ctx.font = m.questId || isQuestFocused ? '700 11.5px Inter, sans-serif' : '600 11px Inter, sans-serif';
      const tw = ctx.measureText(m.title).width;
      const lx = sp.x + 12;
      const ly = sp.y - 8;
      if (isHov || isSel || isQuestFocused || (searchQ && isMatch) || !labelCollides(lx, ly, tw + 4, 14)) {
        placedLabels.push({ x: lx, y: ly, w: tw + 4, h: 14 });
        ctx.textAlign = 'left';
        ctx.fillStyle = 'rgba(0,0,0,0.85)';
        ctx.fillText(m.title, sp.x + 13, sp.y + 4);
        ctx.fillStyle = isQuestFocused ? '#ffd97d' : '#ebf1e2';
        ctx.fillText(m.title, sp.x + 12, sp.y + 3);
      }
    }
    ctx.restore();
  }

  // (Hover tooltip is now rendered by HTML #mp-tooltip with real images)

  // Route stop numbers
  if (overviewFloor) mapUi.routeStops.forEach((s, idx) => {
    const sp = toScreen(s.x, s.z);
    ctx.beginPath();
    ctx.arc(sp.x, sp.y, 11, 0, Math.PI * 2);
    ctx.fillStyle = '#acd068';
    ctx.fill();
    ctx.fillStyle = '#0c0f0b';
    ctx.font = '700 11px Inter, sans-serif';
    ctx.textAlign = 'center';
    ctx.fillText(String(idx + 1), sp.x, sp.y + 4);
  });

  drawAllyMark(container, store, mapKey, ctx, toScreen);

  // Player position & look direction cone
  const player = store.state.player?.[mapKey];
  if (player) {
    const sp = toScreen(player.x, player.z);
    const dir = mapUi.playerDir || store.state.playerDir?.[mapKey];
    if (dir) {
      const p2 = toScreen(player.x + dir.dx * 25, player.z + dir.dz * 25);
      const ang = Math.atan2(p2.y - sp.y, p2.x - sp.x);
      const fovRadius = 92;
      const halfFov = 0.44;

      // Gradient FOV cone
      const grad = ctx.createRadialGradient(sp.x, sp.y, 4, sp.x, sp.y, fovRadius);
      grad.addColorStop(0, 'rgba(172, 208, 104, 0.52)');
      grad.addColorStop(0.65, 'rgba(172, 208, 104, 0.22)');
      grad.addColorStop(1, 'rgba(172, 208, 104, 0.0)');
      ctx.beginPath();
      ctx.moveTo(sp.x, sp.y);
      ctx.arc(sp.x, sp.y, fovRadius, ang - halfFov, ang + halfFov);
      ctx.closePath();
      ctx.fillStyle = grad;
      ctx.fill();

      // Side FOV rays
      ctx.save();
      ctx.strokeStyle = 'rgba(172, 208, 104, 0.45)';
      ctx.lineWidth = 1;
      ctx.beginPath();
      ctx.moveTo(sp.x, sp.y);
      ctx.lineTo(sp.x + Math.cos(ang - halfFov) * fovRadius, sp.y + Math.sin(ang - halfFov) * fovRadius);
      ctx.moveTo(sp.x, sp.y);
      ctx.lineTo(sp.x + Math.cos(ang + halfFov) * fovRadius, sp.y + Math.sin(ang + halfFov) * fovRadius);
      ctx.stroke();

      // Center sightline
      ctx.strokeStyle = 'rgba(235, 241, 226, 0.65)';
      ctx.lineWidth = 1.4;
      ctx.setLineDash([4, 4]);
      ctx.beginPath();
      ctx.moveTo(sp.x, sp.y);
      ctx.lineTo(sp.x + Math.cos(ang) * 125, sp.y + Math.sin(ang) * 125);
      ctx.stroke();
      ctx.restore();

      // Directional chevron marker
      ctx.save();
      ctx.translate(sp.x, sp.y);
      ctx.rotate(ang);
      ctx.beginPath();
      ctx.moveTo(12, 0);
      ctx.lineTo(-8, -7);
      ctx.lineTo(-4, 0);
      ctx.lineTo(-8, 7);
      ctx.closePath();
      ctx.fillStyle = '#acd068';
      ctx.fill();
      ctx.lineWidth = 2;
      ctx.strokeStyle = '#ffffff';
      ctx.stroke();
      ctx.restore();
    } else {
      ctx.beginPath();
      ctx.arc(sp.x, sp.y, 8, 0, Math.PI * 2);
      ctx.fillStyle = '#acd068';
      ctx.fill();
      ctx.lineWidth = 2.5;
      ctx.strokeStyle = '#ffffff';
      ctx.stroke();
    }
  }

  // Custom tactical pins
  for (const pin of mapUi.customPins) {
    const sp = toScreen(pin.x, pin.z);
    ctx.save();
    ctx.translate(sp.x, sp.y);
    ctx.rotate(Math.PI / 4);
    ctx.fillStyle = '#56b2f2';
    ctx.fillRect(-6, -6, 12, 12);
    ctx.lineWidth = 2;
    ctx.strokeStyle = '#ffffff';
    ctx.strokeRect(-6, -6, 12, 12);
    ctx.restore();
    ctx.font = '600 11px Inter, sans-serif';
    ctx.textAlign = 'left';
    ctx.fillStyle = 'rgba(0,0,0,0.8)';
    ctx.fillText(pin.label, sp.x + 11, sp.y + 4);
    ctx.fillStyle = '#8ed0ff';
    ctx.fillText(pin.label, sp.x + 10, sp.y + 3);
  }

  // Ruler measurement overlay
  if (mapUi.rulerPoints.length) {
    ctx.save();
    ctx.strokeStyle = '#f0b857';
    ctx.lineWidth = 2.5;
    ctx.setLineDash([6, 4]);
    ctx.beginPath();
    let totalDist = 0;
    mapUi.rulerPoints.forEach((p, idx) => {
      const sp = toScreen(p.x, p.z);
      if (idx === 0) ctx.moveTo(sp.x, sp.y);
      else {
        const prev = mapUi.rulerPoints[idx - 1];
        const seg = Math.hypot(p.x - prev.x, p.z - prev.z);
        totalDist += seg;
        ctx.lineTo(sp.x, sp.y);
      }
    });
    ctx.stroke();
    ctx.setLineDash([]);

    mapUi.rulerPoints.forEach((p, idx) => {
      const sp = toScreen(p.x, p.z);
      ctx.beginPath();
      ctx.arc(sp.x, sp.y, 5, 0, Math.PI * 2);
      ctx.fillStyle = '#f0b857';
      ctx.fill();
      ctx.strokeStyle = '#0c0f0b';
      ctx.lineWidth = 1.5;
      ctx.stroke();

      if (idx > 0) {
        const prev = mapUi.rulerPoints[idx - 1];
        const psp = toScreen(prev.x, prev.z);
        const seg = Math.round(Math.hypot(p.x - prev.x, p.z - prev.z));
        const mx = (sp.x + psp.x) / 2;
        const my = (sp.y + psp.y) / 2;
        const txt = idx === mapUi.rulerPoints.length - 1 && mapUi.rulerPoints.length > 2 ? `${seg} м (Σ ${Math.round(totalDist)} м)` : `${seg} м`;
        ctx.font = '700 11px Inter, sans-serif';
        const tw = ctx.measureText(txt).width + 12;
        ctx.fillStyle = 'rgba(12, 15, 11, 0.9)';
        ctx.beginPath();
        ctx.roundRect(mx - tw / 2, my - 11, tw, 20, 5);
        ctx.fill();
        ctx.fillStyle = '#f0b857';
        ctx.textAlign = 'center';
        ctx.fillText(txt, mx, my + 3);
      }
    });
    ctx.restore();
  }

  // Compass rose (top-right)
  {
    const cx = W - 30;
    const cy = 30;
    ctx.save();
    ctx.fillStyle = 'rgba(12, 15, 11, 0.78)';
    ctx.strokeStyle = 'rgba(172, 208, 104, 0.35)';
    ctx.lineWidth = 1.2;
    ctx.beginPath();
    ctx.arc(cx, cy, 18, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    ctx.font = '700 9.5px Inter, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillStyle = '#eb6a74';
    ctx.fillText('N', cx, cy - 10);
    ctx.fillStyle = '#93a288';
    ctx.fillText('S', cx, cy + 10);
    ctx.fillText('W', cx - 10, cy);
    ctx.fillText('E', cx + 10, cy);
    ctx.restore();
  }

  // Scale bar (bottom-right)
  {
    const p0 = toScreen(0, 0);
    const p1 = toScreen(100, 0);
    const pxPer100m = Math.hypot(p1.x - p0.x, p1.y - p0.y);
    if (pxPer100m > 1) {
      const candidates = [25, 50, 100, 200, 500];
      let bestM = 100;
      for (const m of candidates) {
        const w = (pxPer100m * m) / 100;
        if (w >= 48 && w <= 150) {
          bestM = m;
          break;
        }
      }
      const barW = Math.min(180, Math.max(36, (pxPer100m * bestM) / 100));
      const bx = W - barW - 16;
      const by = H - 16;
      ctx.save();
      ctx.fillStyle = 'rgba(12, 15, 11, 0.78)';
      ctx.beginPath();
      ctx.roundRect(bx - 8, by - 22, barW + 16, 28, 6);
      ctx.fill();
      ctx.strokeStyle = '#ebf1e2';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(bx, by - 5);
      ctx.lineTo(bx, by);
      ctx.lineTo(bx + barW, by);
      ctx.lineTo(bx + barW, by - 5);
      ctx.stroke();
      ctx.fillStyle = '#ebf1e2';
      ctx.font = '600 10.5px Inter, sans-serif';
      ctx.textAlign = 'center';
      ctx.fillText(`${bestM} м`, bx + barW / 2, by - 7);
      ctx.restore();
    }
  }
}

function refreshHudExtracts(container, store, mapKey) {
  const hud = container.querySelector('#mp-inraid-hud');
  if (!hud) return;
  const { data, state } = store;
  const player = state.player?.[mapKey];
  const extracts = data.extracts?.[mapKey] || [];
  const box = hud.querySelector('.map-hud-extracts')?.parentElement;
  if (!box || !player || !extracts.length) return;
  const withDist = extracts
    .map((ex, index) => ({ ex, index, dist: Math.round(Math.hypot(ex.x - player.x, ex.z - player.z)) }))
    .sort((a, b) => a.dist - b.dist)
    .slice(0, 3);
  box.innerHTML = `
    <div class="muted" style="font-size:10.5px;font-weight:700;text-transform:uppercase;margin-bottom:4px">Ближайшие выходы</div>
    <div class="map-hud-extracts">
      ${withDist
        .map(
          ({ ex, index, dist }) => `
        <div class="map-hud-extract" data-hud-extract="${index}" title="Нажмите, чтобы проложить маршрут">
          <span style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(ex.name)}</span>
          <span class="mono badge badge-good" style="font-size:10.5px">${dist} м</span>
        </div>`
        )
        .join('')}
    </div>`;
  box.querySelectorAll('[data-hud-extract]').forEach((el) => {
    el.addEventListener('click', () => {
      const ex = data.extracts?.[mapKey]?.[Number(el.dataset.hudExtract)];
      if (!ex) return;
      selectRouteExit(store, mapKey, ex);
      mapUi.rightTab = 'route';
      openMapPanel('right');
      buildRoute(container, store, mapKey);
    });
  });
}

function ensureRaidTimerInterval() {
  if (mapUi.raidTimerId) return;
  mapUi.raidTimerId = setInterval(() => {
    if (!mapUi.raidTimerRunning) return;
    if (mapUi.raidTimerCountdown) {
      mapUi.raidTimerSec = Math.max(0, mapUi.raidTimerSec - 1);
      if (mapUi.raidTimerSec === 0) mapUi.raidTimerRunning = false;
    } else {
      mapUi.raidTimerSec++;
    }
    const el = document.getElementById('mp-hud-timer');
    if (el) {
      el.textContent = fmtTimer(mapUi.raidTimerSec);
      el.style.color = mapUi.raidTimerCountdown && mapUi.raidTimerSec <= 300 ? 'var(--bad)' : '';
    }
  }, 1000);
}

function updateHoverTooltip(container, m, sx, sy, W, H) {
  const tip = container.querySelector('#mp-tooltip');
  if (!tip) return;
  if (!m) {
    tip.classList.add('hidden');
    return;
  }
  const isPhoto = m.questId || m.category === 'Босс' || m.isExtract;
  const tipUrl = m.iconUrl || m.photoUrl || '';
  const imgHtml = tipUrl
    ? `<img class="map-tooltip-img" src="${esc(tipUrl)}" style="${isPhoto ? 'width:76px;height:52px;object-fit:cover;padding:0' : 'object-fit:contain;padding:4px'}" onerror="this.style.display='none'" />`
    : '';
  tip.innerHTML = `
    ${imgHtml}
    <div class="map-tooltip-body">
      <div class="map-tooltip-cat" style="color:${esc(m.color)}">${esc(m.category)}</div>
      <div class="map-tooltip-title">${esc(m.title)}</div>
      ${m.subtitle ? `<div class="map-tooltip-sub">${esc(m.subtitle)}</div>` : ''}
    </div>
  `;
  tip.classList.remove('hidden');
  const tw = tip.offsetWidth || 240;
  const th = tip.offsetHeight || 68;
  const left = Math.min(W - tw - 12, Math.max(12, sx + 16));
  const top = sy - th - 14 > 8 ? sy - th - 14 : Math.min(H - th - 12, sy + 18);
  tip.style.left = `${left}px`;
  tip.style.top = `${top}px`;
}

function drawMarkerIcon(ctx, m, sp, isHov, isSel, isQuestFocused, redraw) {
  const scale = isHov || isSel || isQuestFocused ? 1.24 : 1;
  ctx.save();
  ctx.translate(sp.x, sp.y);
  ctx.scale(scale, scale);

  if (isQuestFocused) {
    ctx.beginPath();
    ctx.arc(0, 0, 18, 0, Math.PI * 2);
    ctx.strokeStyle = 'rgba(245, 188, 72, 0.95)';
    ctx.lineWidth = 2.2;
    ctx.stroke();
  }

  // Raid OS PNG marker: dark backing for readability, white ring on hover/select.
  // While the image loads (or if it fails), fall through to the vector icon.
  if (m.raidIcon && m.iconUrl) {
    const img = raidosImage(m.iconUrl, redraw);
    if (img && img.naturalWidth) {
      ctx.beginPath();
      ctx.arc(0, 0, 14, 0, Math.PI * 2);
      ctx.fillStyle = 'rgba(12, 15, 11, 0.55)';
      ctx.fill();
      ctx.drawImage(img, -14, -14, 28, 28);
      if (isHov || isSel) {
        ctx.beginPath();
        ctx.arc(0, 0, 15.5, 0, Math.PI * 2);
        ctx.strokeStyle = '#ffffff';
        ctx.lineWidth = 1.6;
        ctx.stroke();
      }
      ctx.restore();
      return;
    }
  }

  if (m.category === 'Выход') {
    ctx.fillStyle = '#0c0f0b';
    ctx.beginPath();
    ctx.roundRect(-8.5, -8.5, 17, 17, 4);
    ctx.fill();
    ctx.fillStyle = m.color;
    ctx.beginPath();
    ctx.roundRect(-7, -7, 14, 14, 3);
    ctx.fill();
    ctx.strokeStyle = isHov || isSel ? '#ffffff' : '#0c0f0b';
    ctx.lineWidth = 1.5;
    ctx.stroke();
    // Door / exit arrow inside
    ctx.strokeStyle = '#0c0f0b';
    ctx.lineWidth = 1.6;
    ctx.beginPath();
    ctx.moveTo(-3, 0);
    ctx.lineTo(3, 0);
    ctx.moveTo(1, -2.5);
    ctx.lineTo(3.5, 0);
    ctx.lineTo(1, 2.5);
    ctx.stroke();
  } else if (m.category === 'Цель квеста') {
    // Distinct gold diamond
    ctx.beginPath();
    ctx.moveTo(0, -10);
    ctx.lineTo(9, 0);
    ctx.lineTo(0, 10);
    ctx.lineTo(-9, 0);
    ctx.closePath();
    ctx.fillStyle = m.color;
    ctx.fill();
    ctx.lineWidth = isHov || isSel || isQuestFocused ? 2.2 : 1.6;
    ctx.strokeStyle = isHov || isSel || isQuestFocused ? '#ffffff' : '#0c0f0b';
    ctx.stroke();
    ctx.beginPath();
    ctx.arc(0, 0, 2.5, 0, Math.PI * 2);
    ctx.fillStyle = '#0c0f0b';
    ctx.fill();
  } else if (m.category === 'Ключ') {
    ctx.beginPath();
    ctx.arc(0, 0, 7.5, 0, Math.PI * 2);
    ctx.fillStyle = '#121512';
    ctx.fill();
    ctx.lineWidth = isHov || isSel ? 2 : 1.4;
    ctx.strokeStyle = isHov || isSel ? '#ffffff' : m.color;
    ctx.stroke();
    // Key glyph inside
    ctx.strokeStyle = m.color;
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.arc(-2, 0, 2.2, 0, Math.PI * 2);
    ctx.moveTo(0.2, 0);
    ctx.lineTo(4.2, 0);
    ctx.moveTo(3.2, 0);
    ctx.lineTo(3.2, 2.2);
    ctx.stroke();
  } else if (m.category === 'Босс') {
    ctx.beginPath();
    ctx.arc(0, 0, 8.5, 0, Math.PI * 2);
    ctx.fillStyle = m.color;
    ctx.fill();
    ctx.lineWidth = isHov || isSel ? 2 : 1.5;
    ctx.strokeStyle = isHov || isSel ? '#ffffff' : '#0c0f0b';
    ctx.stroke();
    // Crosshair inside
    ctx.strokeStyle = '#ffffff';
    ctx.lineWidth = 1.3;
    ctx.beginPath();
    ctx.moveTo(-4, 0);
    ctx.lineTo(4, 0);
    ctx.moveTo(0, -4);
    ctx.lineTo(0, 4);
    ctx.stroke();
  } else if (m.category === 'Переход') {
    ctx.beginPath();
    ctx.arc(0, 0, 8, 0, Math.PI * 2);
    ctx.fillStyle = '#101824';
    ctx.fill();
    ctx.lineWidth = 1.6;
    ctx.strokeStyle = isHov || isSel ? '#ffffff' : m.color;
    ctx.stroke();
    ctx.strokeStyle = m.color;
    ctx.lineWidth = 1.4;
    ctx.beginPath();
    ctx.moveTo(-3.5, -1.5);
    ctx.lineTo(3.5, -1.5);
    ctx.moveTo(1.5, -3.5);
    ctx.lineTo(3.5, -1.5);
    ctx.moveTo(-3.5, 1.5);
    ctx.lineTo(3.5, 1.5);
    ctx.moveTo(-1.5, 3.5);
    ctx.lineTo(-3.5, 1.5);
    ctx.stroke();
  } else {
    ctx.beginPath();
    ctx.arc(0, 0, 6.5, 0, Math.PI * 2);
    ctx.fillStyle = m.color;
    ctx.fill();
    ctx.lineWidth = 1.5;
    ctx.strokeStyle = isHov || isSel ? '#ffffff' : '#0c0f0b';
    ctx.stroke();
  }
  ctx.restore();
}

function applyMapFocus(container, store, mapKey) {
  const fq = store.mapFocusQuest;
  const fobj = store.mapFocusObjectiveId;
  if (!fq && !fobj) return false;
  store.mapFocusQuest = null;
  store.mapFocusObjectiveId = null;

  const info = store.data.maps?.[mapKey];
  const canvas = container.querySelector('#mp-canvas');
  if (!info || !mapUi.img || !canvas) return false;
  const markers = collectMarkers(store, mapKey);
  let target = null;
  if (fq) {
    target = markers.find((m) => m.questId && m.title.toLowerCase() === fq.toLowerCase());
  }
  if (!target && fobj) {
    const pt = (store.data.objectivePoints || []).find((p) => p.mapKey === mapKey && p.objectiveId === fobj);
    if (pt) target = { category: 'Цель квеста', title: fq || 'Цель', subtitle: pt.text, x: pt.x, z: pt.z, color: '#f5bc48', questId: pt.questId, objectiveId: pt.objectiveId };
  }
  if (!target) return false;

  mapUi.focusedQuestName = target.title;
  const proj = createProjector(info, mapUi.img.width, mapUi.img.height);
  const pt = proj.toImage(target.x, target.z);
  mapUi.needFit = false;
  mapUi.zoom = Math.max(1.25, mapUi.zoom);
  mapUi.offsetX = canvas.width / 2 - pt.x * mapUi.zoom;
  mapUi.offsetY = canvas.height / 2 - pt.y * mapUi.zoom;
  mapUi.selectedMarker = target;
  const zl = container.querySelector('#mp-zoom-label');
  if (zl) zl.textContent = `${Math.round(mapUi.zoom * 100)}%`;
  return true;
}

function syncMapZoomLabel(container) {
  const el = container.querySelector('#mp-zoom-label');
  if (el) el.textContent = `${Math.round(mapUi.zoom * 100)}%`;
}

function clampZoom(zoom, canvas) {
  const img = mapUi.img;
  const fit = img ? Math.min((canvas.width - 24) / img.width, (canvas.height - 24) / img.height) : 0.15;
  return Math.min(8, Math.max(Math.min(0.15, Math.max(0.001, fit)), zoom));
}

function zoomMapBy(container, store, mapKey, factor) {
  const canvas = container.querySelector('#mp-canvas');
  if (!canvas) return;
  const cx = canvas.width / 2;
  const cy = canvas.height / 2;
  const newZoom = clampZoom(mapUi.zoom * factor, canvas);
  mapUi.offsetX = cx - ((cx - mapUi.offsetX) * newZoom) / mapUi.zoom;
  mapUi.offsetY = cy - ((cy - mapUi.offsetY) * newZoom) / mapUi.zoom;
  mapUi.zoom = newZoom;
  const zl = container.querySelector('#mp-zoom-label');
  if (zl) zl.textContent = `${Math.round(mapUi.zoom * 100)}%`;
  drawMap(container, store, mapKey);
}

if (!window.__openraidMapKeysBound) {
  window.__openraidMapKeysBound = true;
  window.addEventListener('keydown', (e) => {
    const modal = document.getElementById('modal-root');
    if (modal && !modal.classList.contains('hidden')) return;
    const tag = (e.target?.tagName || '').toLowerCase();
    if (tag === 'input' || tag === 'textarea' || tag === 'select') return;
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    const canvas = document.getElementById('mp-canvas');
    if (!canvas) return;

    if (e.key === 'Escape' && (mapUi.mobilePanel || mapUi.tool === 'start')) {
      document.getElementById('mp-close-panel')?.click();
      if (mapUi.tool === 'start') {
        mapUi.tool = 'pan';
        const c = document.getElementById('page-container');
        if (c) renderMaps(c, appStore);
      }
    } else if (e.key >= '1' && e.key <= '9') {
      const idx = Number(e.key) - 1;
      const floorBtns = document.querySelectorAll('[data-floor]');
      if (floorBtns[idx]) floorBtns[idx].click();
    } else if (e.key.toLowerCase() === 'c' || e.key.toLowerCase() === 'с') {
      document.getElementById('mp-center-player')?.click();
    } else if (e.key.toLowerCase() === 'r' || e.key.toLowerCase() === 'к') {
      document.getElementById('mp-tool-ruler')?.click();
    } else if (e.key.toLowerCase() === 'p' || e.key.toLowerCase() === 'з') {
      document.getElementById('mp-tool-pin')?.click();
    } else if (e.key === '=' || e.key === '+') {
      document.getElementById('mp-zoom-in')?.click();
    } else if (e.key === '-') {
      document.getElementById('mp-zoom-out')?.click();
    }
  });

  window.addEventListener('openraid-screenshot', (e) => {
    const p = e.detail;
    if (p && p.dirX != null && p.dirZ != null) {
      mapUi.playerDir = { dx: p.dirX, dz: p.dirZ };
    }
    if (document.getElementById('mp-canvas')) {
      if (mapUi.followPlayer) {
        document.getElementById('mp-center-player')?.click();
      }
      const coordEl = document.getElementById('mp-player-coords');
      if (coordEl && p) coordEl.textContent = `X: ${p.x.toFixed(1)}, Z: ${p.z.toFixed(1)}`;
    }
  });
}

export function renderMinimapOverlay(container, store) {
  mapUi.canvasCleanup?.();
  const { data, config, state } = store;
  const mapKey = config.lastMap || data.mapOrder[0] || 'customs';
  config.lastMap = mapKey;
  if (store.state?.playerDir?.[mapKey]) {
    mapUi.playerDir = store.state.playerDir[mapKey];
  } else if (store.lastScreenshotEvent?.dirX != null && store.lastScreenshotEvent?.dirZ != null) {
    mapUi.playerDir = { dx: store.lastScreenshotEvent.dirX, dz: store.lastScreenshotEvent.dirZ };
  }
  const floors = getFloorsForMap(data, mapKey);
  const curFloor = ensureFloor(config, data, mapKey);

  const player = state.player?.[mapKey];
  const extracts = data.extracts?.[mapKey] || [];
  let nearestText = 'ПКМ — задать позицию · Скриншот обновит авто';
  if (player && extracts.length) {
    const best = extracts
      .map((ex, index) => ({ ex, index, dist: Math.round(Math.hypot(ex.x - player.x, ex.z - player.z)) }))
      .sort((a, b) => a.dist - b.dist)[0];
    if (best) nearestText = `Выход: ${best.ex.name} · ${best.dist} м`;
  }

  container.innerHTML = `
    <div class="minimap-shell ${mapUi.cleanMinimap ? 'minimap-clean' : ''}">
      <div class="minimap-topbar" id="mm-drag-bar">
        <strong style="font-size:12px;color:var(--accent);white-space:nowrap">${esc(mapDisplayName(data, mapKey))}</strong>
        ${
          floors.length > 1
            ? `<select id="mm-floor" class="select" style="height:20px;font-size:10.5px;padding:0 18px 0 6px;margin-left:2px">
                 ${floors.map((f, idx) => `<option value="${esc(f.viewId)}" ${curFloor?.viewId === f.viewId ? 'selected' : ''}>${idx + 1}. ${esc(f.label)}</option>`).join('')}
               </select>`
            : ''
        }
        <div style="margin-left:auto;display:flex;align-items:center;gap:4px">
          <button class="icon-btn" id="mm-size-down" title="Уменьшить окно" style="width:22px;height:22px">−</button>
          <button class="icon-btn" id="mm-size-up" title="Увеличить окно" style="width:22px;height:22px">+</button>
          <button class="icon-btn" id="mm-layers" title="Режим слоёв: Квесты+Выходы / Всё" style="width:20px;height:20px;font-size:9px;font-weight:700">${config.showKeys ? 'ВСЁ' : 'КВ'}</button>
          <input type="range" id="mm-opacity" min="45" max="100" value="${mapUi.hudOpacity}" title="Прозрачность" style="width:42px;accent-color:var(--accent)" />
          <button class="icon-btn" id="mm-center" title="На мне (C)" style="width:20px;height:20px">${ICONS.crosshair}</button>
          <button class="icon-btn" id="mm-fit" title="Вписать" style="width:20px;height:20px">${ICONS.fit}</button>
          <button class="icon-btn" id="mm-clean" title="Оставить только карту" style="width:20px;height:20px">${ICONS.minimap}</button>
          <button class="icon-btn" id="mm-close" title="Скрыть (Alt+N)" style="width:20px;height:20px">${ICONS.close}</button>
        </div>
      </div>

      <div class="map-canvas-wrap" id="mp-canvas-wrap">
        <canvas id="mp-canvas" aria-label="Мини-карта"></canvas>
        <div class="map-message" id="mp-image-status" aria-live="polite" hidden></div>
        ${renderAllyHint()}
        <div id="mp-tooltip" class="map-tooltip hidden"></div>
      </div>

      <div class="minimap-footer">
        <span id="mm-nearest-text" style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(nearestText)}</span>
        <span class="ally-mark-status" data-ally-status hidden></span>
        <button type="button" class="btn btn-sm" data-ally-menu>Союзник</button>
        <span class="mono" id="mp-zoom-label">${Math.round(mapUi.zoom * 100)}%</span>
      </div>
      ${mapUi.cleanMinimap ? '<button class="minimap-restore" id="mm-restore" title="Вернуть управление мини-картой">☰</button>' : ''}
    </div>
  `;

  loadAndDrawMap(container, store, mapKey, curFloor);

  bindAllyMap(container, store, mapKey);

  container.querySelector('#mm-drag-bar')?.addEventListener('mousedown', (e) => {
    if (e.target.closest('button, input, select')) return;
    invoke('drag_minimap');
  });
  container.querySelector('#mm-size-down')?.addEventListener('click', () => invoke('resize_minimap', { delta: -60 }).catch((e) => showToast(String(e))));
  container.querySelector('#mm-size-up')?.addEventListener('click', () => invoke('resize_minimap', { delta: 60 }).catch((e) => showToast(String(e))));
  container.querySelector('#mm-clean')?.addEventListener('click', () => { mapUi.cleanMinimap = true; renderMinimapOverlay(container, store); });
  container.querySelector('#mm-restore')?.addEventListener('click', () => { mapUi.cleanMinimap = false; renderMinimapOverlay(container, store); });
  container.querySelector('#mm-layers')?.addEventListener('click', () => {
    const nextAll = !config.showKeys;
    config.showKeys = nextAll;
    config.showTransitions = nextAll;
    config.showHazards = nextAll;
    config.showPlaces = nextAll;
    saveConfig();
    renderMinimapOverlay(container, store);
  });
  container.querySelector('#mm-floor')?.addEventListener('change', (e) => {
    config.lastFloor = e.target.value;
    saveConfig();
    renderMinimapOverlay(container, store);
  });
  container.querySelector('#mm-opacity')?.addEventListener('input', (e) => {
    mapUi.hudOpacity = Number(e.target.value);
    document.body.style.opacity = String(mapUi.hudOpacity / 100);
  });
  container.querySelector('#mm-fit')?.addEventListener('click', () => {
    mapUi.needFit = true;
    drawMap(container, store, mapKey);
  });
  container.querySelector('#mm-center')?.addEventListener('click', () => {
    const pos = state.player?.[mapKey];
    if (!pos || !mapUi.img) return;
    const info = data.maps?.[mapKey];
    const canvas = container.querySelector('#mp-canvas');
    if (!info || !canvas) return;
    const proj = createProjector(info, mapUi.img.width, mapUi.img.height);
    const pt = proj.toImage(pos.x, pos.z);
    mapUi.zoom = Math.max(mapUi.zoom, 1.3);
    mapUi.offsetX = canvas.width / 2 - pt.x * mapUi.zoom;
    mapUi.offsetY = canvas.height / 2 - pt.y * mapUi.zoom;
    drawMap(container, store, mapKey);
  });
  container.querySelector('#mm-close')?.addEventListener('click', () => {
    invoke('toggle_minimap', { show: false });
  });
}

export function updateMinimapDynamic(container, store) {
  const { data, config, state } = store;
  const mapKey = config.lastMap || data.mapOrder[0] || 'customs';
  if (store.state?.playerDir?.[mapKey]) {
    mapUi.playerDir = store.state.playerDir[mapKey];
  } else if (store.lastScreenshotEvent?.dirX != null && store.lastScreenshotEvent?.dirZ != null) {
    mapUi.playerDir = { dx: store.lastScreenshotEvent.dirX, dz: store.lastScreenshotEvent.dirZ };
  }
  const player = state.player?.[mapKey];
  const extracts = data.extracts?.[mapKey] || [];
  const nearEl = container.querySelector('#mm-nearest-text');
  if (nearEl && player && extracts.length) {
    const best = extracts
      .map((ex, index) => ({ ex, index, dist: Math.round(Math.hypot(ex.x - player.x, ex.z - player.z)) }))
      .sort((a, b) => a.dist - b.dist)[0];
    if (best) nearEl.textContent = `Выход: ${best.ex.name} · ${best.dist} м`;
  }
  if (mapUi.followPlayer && player && mapUi.img) {
    const info = data.maps?.[mapKey];
    const canvas = container.querySelector('#mp-canvas');
    if (info && canvas) {
      const proj = createProjector(info, mapUi.img.width, mapUi.img.height);
      const pt = proj.toImage(player.x, player.z);
      mapUi.zoom = Math.max(mapUi.zoom, 1.3);
      mapUi.offsetX = canvas.width / 2 - pt.x * mapUi.zoom;
      mapUi.offsetY = canvas.height / 2 - pt.y * mapUi.zoom;
    }
  }
  drawMap(container, store, mapKey);
}
