import { esc, fmtRub, dataUrl, mapThumbUrl, itemIconUrl, questArtUrl, invoke, showModal, showToast, captureScrolls, restoreScrolls, renderQuestPhotos } from '../api.js';
import { ICONS } from '../icons.js';
import { saveConfig, saveState, saveRaidPrep, openQuest, openMap, navigate, setStatus } from '../app.js';
import { getMapRaidChecklist } from '../raid-checklist.js';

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
};

const RAIDOS_ICON_PATHS = {
  pmc: 'raidos/markers/01_pmc_extraction.png',
  coop: 'raidos/markers/03_coop_extraction.png',
  transit: 'raidos/markers/04_transition.png',
  boss: 'raidos/markers/08_boss.png',
  danger: 'raidos/markers/10_danger.png',
  landmark: 'raidos/markers/11_landmark.png',
};

const raidosImgs = {};
function getRaidosImg(key, onLoadCb) {
  if (raidosImgs[key]) return raidosImgs[key].complete && raidosImgs[key].naturalWidth > 0 ? raidosImgs[key] : null;
  const img = new Image();
  img.onload = () => {
    if (onLoadCb) onLoadCb();
  };
  img.src = dataUrl(RAIDOS_ICON_PATHS[key]);
  raidosImgs[key] = img;
  return null;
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

export function renderMaps(container, store) {
  document.body.classList.toggle('map-clean-active', mapUi.cleanMap);
  const savedScrolls = captureScrolls(container, ['.map-rail-left', '#mp-right-body']);
  const { data, config, state } = store;
  const mapKey = config.lastMap || data.mapOrder[0] || 'customs';
  config.lastMap = mapKey;
  if (mapUi.routeMapKey && mapUi.routeMapKey !== mapKey) {
    mapUi.routeRequest++;
    mapUi.routeStops = [];
    mapUi.routeLegs = [];
    mapUi.routeTarget = null;
    mapUi.skippedStops = [];
    mapUi.routeNoCoords = [];
    mapUi.focusedQuestId = '';
    mapUi.focusedQuestName = '';
    mapUi.selectedMarker = null;
  }
  mapUi.routeMapKey = mapKey;
  if (!mapUi.playerDir && store.state?.playerDir?.[mapKey]) {
    mapUi.playerDir = store.state.playerDir[mapKey];
  } else if (!mapUi.playerDir && store.lastScreenshotEvent?.dirX != null && store.lastScreenshotEvent?.dirZ != null) {
    mapUi.playerDir = { dx: store.lastScreenshotEvent.dirX, dz: store.lastScreenshotEvent.dirZ };
  }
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

  // Quests on current map
  const mapQuests = data.quests.filter((q) => {
    if (q.mapKey === mapKey) return true;
    return (q.objectives || []).some((o) => (o.mapKeys || []).includes(mapKey));
  });

  const filteredQuests = mapQuests.filter((q) => {
    const st = state.questState?.[q.id] || 0;
    const isRouteSel = state.selectedRouteQuests?.includes(q.id);
    if (mapUi.questScope === 0 && st !== 1 && st !== 3) return false;
    if (mapUi.questScope === 1 && !isRouteSel) return false;
    if (mapUi.search) {
      const s = mapUi.search.toLowerCase();
      if (!q.name.toLowerCase().includes(s) && !q.trader.toLowerCase().includes(s)) return false;
    }
    return true;
  });
  const searchText = mapUi.search.trim().toLocaleLowerCase('ru');
  const pointResults = searchText ? [
    ...(data.extracts?.[mapKey] || []).filter((x) => (x.name || '').toLocaleLowerCase('ru').includes(searchText)).map((x) => ({ kind: 'Выход', name: x.name, x: x.x, z: x.z, raw: x })),
    ...(data.locks?.[mapKey] || []).filter((x) => `${x.keyName || ''} ${x.keyShort || ''}`.toLocaleLowerCase('ru').includes(searchText)).map((x) => ({ kind: 'Ключ', name: x.keyName || x.keyShort, x: x.x, z: x.z, raw: x })),
  ].slice(0, 15) : [];

  container.innerHTML = `
    <div class="map-shell">
      <aside class="map-rail-left ${mapUi.leftCollapsed || mapUi.cleanMap ? 'collapsed' : ''}">
        <input type="search" data-search class="input" id="mp-search" placeholder="Поиск точек и квестов (Ctrl+F)" value="${esc(mapUi.search)}" />
        ${searchText ? `<div><div class="muted" style="font-size:11px;font-weight:700;margin-bottom:6px">ТОЧКИ НА КАРТЕ · ${pointResults.length}</div>${pointResults.length ? pointResults.map((p, index) => `<button class="list-row" data-search-point="${index}" style="width:100%;text-align:left;padding:7px 8px;background:var(--panel);color:var(--text);font-family:inherit"><span class="badge">${esc(p.kind)}</span><span style="overflow:hidden;text-overflow:ellipsis">${esc(p.name)}</span></button>`).join('') : '<div class="muted" style="font-size:11px">Выходы и ключи не найдены. Задания ищутся справа.</div>'}</div>` : ''}

        <div>
          <div class="muted" style="font-size:11px;font-weight:700;margin-bottom:6px;text-transform:uppercase">Локации</div>
          <div style="display:flex;flex-direction:column;gap:3px">
            ${(data.mapOrder || [])
              .map((mk) => {
                const cnt = mapActiveCount[mk] || 0;
                const active = mk === mapKey;
                return `
                <button class="list-row ${active ? 'selected' : ''}" data-select-map="${esc(mk)}" style="padding:5px 8px;justify-content:space-between;background:${active ? '' : 'transparent'};border:${active ? '' : 'none'};color:var(--text);font-family:inherit">
                  <span style="display:flex;align-items:center;gap:8px;min-width:0">
                    <img src="${mapThumbUrl(mk)}" style="width:28px;height:20px;border-radius:4px;object-fit:cover;border:1px solid var(--border);flex-shrink:0" onerror="this.style.display='none'" />
                    <span style="font-weight:${active ? 700 : 500};white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(data.mapNames?.[mk] || mk)}</span>
                  </span>
                  ${cnt > 0 ? `<span class="badge badge-accent">${cnt}</span>` : ''}
                </button>`;
              })
              .join('')}
          </div>
        </div>

        <div>
          <div style="display:flex;align-items:center;justify-content:space-between;margin-bottom:6px">
            <span class="muted" style="font-size:11px;font-weight:700;text-transform:uppercase">Слои карты</span>
            <div style="display:flex;gap:3px">
              <button class="btn btn-sm" data-layer-preset="all" style="height:20px;padding:0 6px;font-size:10px" title="Показать все слои">Всё</button>
              <button class="btn btn-sm" data-layer-preset="tactical" style="height:20px;padding:0 6px;font-size:10px" title="Только квесты, выходы и боссы">Рейд</button>
              <button class="btn btn-sm" data-layer-preset="clean" style="height:20px;padding:0 6px;font-size:10px" title="Минимум меток">Чисто</button>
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
                  `<button class="chip ${config[prop] ? 'active' : ''}" data-layer="${prop}" style="height:25px;font-size:11.5px;padding:0 9px"><span style="width:7px;height:7px;border-radius:50%;background:${dot};flex-shrink:0"></span>${label}</button>`
              )
              .join('')}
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
          <button class="icon-btn" id="mp-toggle-left" title="Скрыть/показать панель локаций">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="3" y="3" width="18" height="18" rx="2"/><line x1="9" y1="3" x2="9" y2="21"/></svg>
          </button>
          <strong style="font-size:14px;white-space:nowrap">${esc(data.mapNames?.[mapKey] || mapKey)}</strong>
          <div class="tabs" style="padding:2px;gap:2px;margin-left:4px">
            <button class="tab-btn ${mapUi.mode === 'preraid' ? 'active' : ''}" data-map-mode="preraid" style="height:24px;padding:0 9px;font-size:11px">До рейда</button>
            <button class="tab-btn ${mapUi.mode === 'inraid' ? 'active' : ''}" data-map-mode="inraid" style="height:24px;padding:0 9px;font-size:11px">В рейде</button>
          </div>
          <div class="chips" style="margin-left:4px;flex-wrap:wrap">
            ${floors
              .map(
                (f, idx) =>
                  `<button class="chip ${curFloor?.viewId === f.viewId ? 'active' : ''}" data-floor="${esc(f.viewId)}" style="height:26px;font-size:11.5px">${idx + 1}. ${esc(f.label)}</button>`
              )
              .join('')}
          </div>
          <div style="margin-left:auto;display:flex;align-items:center;gap:6px">
            <button class="btn btn-sm ${mapUi.tool === 'ruler' ? 'tool-active' : ''}" id="mp-tool-ruler" title="Линейка — замер дистанции (R)">${ICONS.ruler}</button>
            <button class="btn btn-sm ${mapUi.tool === 'pin' ? 'tool-active' : ''}" id="mp-tool-pin" title="Тактическая метка (P или Shift+ЛКМ)">${ICONS.pin}</button>
            <button class="icon-btn" id="mp-zoom-out" title="Отдалить (−)" style="width:28px;height:28px">−</button>
            <button class="icon-btn" id="mp-zoom-in" title="Приблизить (+)" style="width:28px;height:28px">+</button>
            <button class="btn btn-sm" id="mp-fit-btn">Вписать</button>
            <button class="btn btn-sm" id="mp-build-route">Маршрут (${state.selectedRouteQuests?.length || 0})</button>
            ${(state.selectedRouteQuests?.length || 0) > 0 ? `<button class="icon-btn" id="mp-clear-route-top" title="Сбросить маршрут" style="width:26px;height:26px;font-size:10px">✕</button>` : ''}
            <button class="btn btn-sm btn-accent" id="mp-open-prep">Подготовка →</button>
            <button class="btn btn-sm" id="mp-minimap-btn" title="Открыть отдельную мини-карту поверх игры (Alt+N)">${ICONS.minimap} Мини-карта</button>
            <button class="btn btn-sm ${mapUi.cleanMap ? 'btn-accent' : ''}" id="mp-clean-map" title="Скрыть панели и оставить больше места карте">${mapUi.cleanMap ? 'Вернуть панели' : 'Чистая карта'}</button>
            <button class="icon-btn" id="mp-fullscreen-btn" title="На весь экран (F11)">${ICONS.fullscreen}</button>
            <button class="icon-btn" id="mp-toggle-right" title="Скрыть/показать панель квестов">
              <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="3" y="3" width="18" height="18" rx="2"/><line x1="15" y1="3" x2="15" y2="21"/></svg>
            </button>
          </div>
        </div>

        <div class="map-canvas-wrap" id="mp-canvas-wrap">
          <canvas id="mp-canvas"></canvas>
          <div id="mp-tooltip" class="map-tooltip hidden"></div>
          ${mapUi.mode === 'inraid' ? renderInRaidHud(store, mapKey) : ''}
        </div>

        <div class="map-bottombar">
          <span id="mp-hover-info">${esc(mapUi.hoverInfo || 'Колёсико — зум · ЛКМ — перемещение · ПКМ — задать позицию игрока')}</span>
          <span class="mono" id="mp-zoom-label">${Math.round(mapUi.zoom * 100)}%</span>
        </div>
      </section>

      <aside class="map-rail-right ${mapUi.rightCollapsed || mapUi.cleanMap ? 'collapsed' : ''}">
        <div style="padding:10px;border-bottom:1px solid var(--border)">
          <div class="tabs" style="width:100%;display:grid;grid-template-columns:repeat(4,minmax(0,1fr))">
            <button class="tab-btn ${mapUi.rightTab === 'quests' ? 'active' : ''}" data-rtab="quests" style="justify-content:center">Квесты</button>
            <button class="tab-btn ${mapUi.rightTab === 'bring' ? 'active' : ''}" data-rtab="bring" style="justify-content:center">Взять</button>
            <button class="tab-btn ${mapUi.rightTab === 'route' ? 'active' : ''}" data-rtab="route" style="justify-content:center">Маршрут</button>
            <button class="tab-btn ${mapUi.rightTab === 'details' ? 'active' : ''}" data-rtab="details" style="justify-content:center">Детали</button>
          </div>
        </div>

        <div style="flex:1;overflow-y:auto;padding:10px;display:flex;flex-direction:column;gap:8px" id="mp-right-body">
          ${renderRightPanel(store, mapKey, filteredQuests)}
        </div>
      </aside>
    </div>
  `;

  bindMapEvents(container, store, mapKey, curFloor, floors, pointResults);
  loadAndDrawMap(container, store, mapKey, curFloor);
  restoreScrolls(container, savedScrolls);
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
      .map((ex) => ({ ex, dist: Math.round(Math.hypot(ex.x - player.x, ex.z - player.z)) }))
      .sort((a, b) => a.dist - b.dist)
      .slice(0, 3);
    nearestHtml = `
      <div class="map-hud-extracts">
        ${withDist
          .map(
            ({ ex, dist }) => `
          <div class="map-hud-extract" data-hud-extract="${esc(ex.name)}" title="Нажмите, чтобы проложить маршрут">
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
          <button class="btn btn-sm" id="mp-hud-ss" style="height:24px;padding:0 6px" title="Обновить позицию из последнего скриншота">⟳</button>
          <button class="btn btn-sm" id="mp-timer-toggle" style="height:24px;padding:0 6px">${mapUi.raidTimerRunning ? '⏸' : '▶'}</button>
          <button class="btn btn-sm" id="mp-timer-reset" style="height:24px;padding:0 6px" title="Сброс таймера">↺</button>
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

function renderRightPanel(store, mapKey, filteredQuests) {
  const { data, state } = store;

  if (mapUi.rightTab === 'bring') {
    const { items, questCount } = getMapRaidChecklist(data, state, mapKey);
    const prepared = new Set(store.raidPrep.preparedKeys || []);
    return `<div style="display:flex;align-items:center;justify-content:space-between;gap:8px"><strong>Взять в рейд</strong><span class="badge">${questCount} заданий</span></div>
      <div class="muted" style="font-size:11.5px;line-height:1.45">По незавершённым целям активных заданий этой локации. Ключи и предметы установки проверьте перед рейдом; данные могут быть неполными.</div>
      ${items.length ? items.map((item) => {
        const info = data.items?.[item.itemId];
        const preparedKey = `map:${mapKey}:${item.key}`;
        return `<label class="card-alt" style="display:flex;align-items:flex-start;gap:8px;padding:9px;cursor:pointer"><input type="checkbox" data-map-prepared="${esc(preparedKey)}" ${prepared.has(preparedKey) ? 'checked' : ''} style="margin-top:5px" />
          <img src="${itemIconUrl(item.itemId)}" alt="" style="width:34px;height:34px;object-fit:contain;border-radius:6px;background:var(--bg);flex-shrink:0" onerror="this.style.display='none'" />
          <span style="min-width:0;flex:1"><span class="muted" style="font-size:10px">${esc(item.category)}</span><br><strong style="font-size:12px">${esc(info?.name || info?.shortName || item.itemId)}</strong><br><span class="muted" style="font-size:11px">${esc(item.quests.join(' · '))}</span></span><span class="badge ${item.estimated ? 'badge-warn' : 'badge-accent'}" title="${item.estimated ? 'Ориентировочное количество: проверьте условия и наличие предмета в игре' : 'По незавершённым целям на выбранной карте'}">${item.estimated ? '≈ ' : ''}×${item.count}</span></label>`;
      }).join('') : `<div class="card-alt muted" style="font-size:12px">${questCount ? 'Для этих целей в базе нет подтверждённых ключей или предметов установки.' : 'На этой локации нет активных заданий с известной привязкой.'}</div>`}
      <div class="muted" style="font-size:11px;line-height:1.4">Количество рассчитано по незавершённым целям. ≈ — ориентировочно: проверьте условия и альтернативные ключи. Отметки сохраняются для каждой карты и режима.</div>`;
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
                const inRoute = state.selectedRouteQuests?.includes(q.id);
                const st = state.questState?.[q.id] || 0;
                const ptsCount = (data.objectivePoints || []).filter((p) => p.mapKey === mapKey && p.questId === q.id).length;
                const isFocused = mapUi.focusedQuestName && mapUi.focusedQuestName.toLowerCase() === q.name.toLowerCase();
                return `
              <div class="card-alt" style="padding:8px 10px;border-color:${isFocused ? 'var(--warn)' : 'var(--border)'}"><div style="display:flex;align-items:center;gap:8px">
                <input type="checkbox" data-route-q="${esc(q.id)}" ${inRoute ? 'checked' : ''} title="Включить в маршрут" />
                <div style="min-width:0;flex:1;cursor:pointer" data-expand-q="${esc(q.id)}" title="Раскрыть цели задания">
                  <div style="font-weight:600;font-size:12.5px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(q.name)}</div>
                  <div class="muted" style="font-size:11px;display:flex;align-items:center;gap:6px;margin-top:2px">
                    <span>${esc(q.trader)}</span>
                    ${ptsCount > 0 ? `<span class="badge badge-warn" style="padding:0 5px;font-size:10px">📍 ${ptsCount}</span>` : `<span class="badge" style="padding:0 5px;font-size:10px">Вся карта</span>`}
                  </div>
                </div>
                <button class="btn btn-sm" data-goto-q="${esc(q.id)}" title="Показать цель на карте">⌖</button>
              </div>${mapUi.expandedQuestId === q.id ? `<div style="padding:9px 0 0 22px;display:flex;flex-direction:column;gap:6px">${(q.objectives || []).length ? (q.objectives || []).map((o) => { const count = Math.max(1, o.count || 1); const value = state.objectiveState?.[`${q.id}.${o.id}`] || 0; return `<div style="font-size:11.5px;line-height:1.4;color:var(--muted)">${value >= count ? '✓' : '○'} ${esc(o.text || 'Цель')} ${count > 1 ? `<span class="badge">${Math.min(value,count)}/${count}</span>` : ''}</div>`; }).join('') : '<span class="muted">Цели отсутствуют в базе</span>'}<button class="btn btn-sm" data-open-quest="${esc(q.id)}" style="align-self:flex-start">Подробнее о задании</button></div>` : ''}</div>`;
              })
              .join('')
          : '<div class="muted" style="padding:12px">Нет квестов по выбранному фильтру</div>'
      }
    `;
  }

  if (mapUi.rightTab === 'route') {
    const extracts = data.extracts?.[mapKey] || [];
    const totalDist = mapUi.routeLegs.reduce((acc, l) => acc + (l.distanceMeters || 0), 0);
    const warnings = [...new Set(mapUi.routeLegs.flatMap((leg) => leg.warnings || []))];
    const estimated = mapUi.routeLegs.some((leg) => leg.isStraightEstimate);
    return `
      <div>
        <div class="muted" style="font-size:11px;margin-bottom:4px">Целевой выход</div>
        <select class="select" id="mp-route-extract" style="width:100%">
          <option value="">Без выхода</option>
          ${extracts
            .map(
              (ex) =>
                `<option value="${esc(ex.name)}" ${mapUi.routeTarget?.name === ex.name ? 'selected' : ''}>${esc(ex.name)} (${esc(ex.faction)})</option>`
            )
            .join('')}
        </select>
      </div>
      <div style="display:flex;justify-content:space-between;align-items:center">
        <span class="muted">Остановок: <strong>${mapUi.routeStops.length}</strong></span>
        <span class="mono badge badge-accent">${Math.round(totalDist)} м</span>
      </div>
      ${mapUi.routeStops.length && !state.player?.[mapKey] ? '<div class="card-alt muted" style="font-size:11.5px">Начальная позиция не указана: порядок начинается с первой цели. Укажите её правой кнопкой на карте.</div>' : ''}
      ${mapUi.routeLegs.length ? '<div class="muted" style="font-size:11px">Маршрут ориентировочный: проверяйте проходы, этажи и опасности в игре.</div>' : ''}
      ${estimated ? '<div class="card-alt" style="font-size:11.5px;color:var(--warn)">Некоторые участки показаны по прямой: проход и опасности не проверены.</div>' : ''}
      ${warnings.length ? `<div class="card-alt" style="font-size:11.5px;color:var(--warn)">${warnings.map((w) => `<div>⚠ ${esc(w)}</div>`).join('')}</div>` : ''}
      ${
        mapUi.routeStops.length
          ? mapUi.routeStops
              .map(
                (stop, i) => `
            <div class="card-alt card-interactive" data-route-stop-idx="${i}" style="padding:8px 10px">
              <div style="display:flex;align-items:center;gap:6px">
                <span class="badge badge-accent">${i + 1}</span>
                <strong style="font-size:12.5px;flex:1">${esc(stop.title)}</strong>
                <button class="icon-btn" data-route-skip="${i}" title="Исключить остановку" style="width:22px;height:22px;font-size:10px">✕</button>
              </div>
              <div class="muted" style="font-size:11.5px;margin-top:4px">${esc(stop.text)}</div>
            </div>`
              )
              .join('')
          : '<div class="muted" style="padding:12px">Отметьте квесты во вкладке «Квесты» и нажмите «Маршрут»</div>'
      }
      ${(mapUi.skippedStops || []).length ? '<button class="btn btn-sm" id="mp-route-unskip">Вернуть исключённые остановки</button>' : ''}
      ${(mapUi.routeNoCoords || []).length ? `<div class="card-alt"><div class="muted" style="font-size:11px;font-weight:700;margin-bottom:4px">Без координат на этой карте (выполняются везде или данных нет)</div>${mapUi.routeNoCoords.map((n) => `<div style="font-size:12px">• ${esc(n.name)}</div>`).join('')}</div>` : ''}
    `;
  }

  // Details tab
  const sel = mapUi.selectedMarker;
  if (!sel) {
    const reqKeys = new Set();
    for (const qid of state.selectedRouteQuests || []) {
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
        ? `<button class="btn ${objDone ? 'btn-good' : 'btn-accent'}" id="mp-det-complete-obj">${objDone ? '✓ Цель выполнена' : '✓ Отметить цель выполненной'}</button>`
        : ''
    }
      ${sel.questId ? `<div id="mp-det-wiki-photos" style="margin-top:8px"></div>` : ''}
      ${sel.isExtract ? `<div class="card-alt" id="mp-det-extract-photos" style="margin-top:8px"><span class="muted">Загрузка фото выхода…</span></div>` : ''}
    ${sel.questId ? `<button class="btn" id="mp-det-open-q">Открыть квест</button>` : ''}
    ${sel.isExtract ? `<button class="btn btn-accent" id="mp-det-set-extract">Выбрать как целевой выход</button>` : ''}
    ${sel.targetMapKey ? `<button class="btn btn-accent" id="mp-det-goto-map" data-target-map="${esc(sel.targetMapKey)}">Перейти на карту: ${esc(data.mapNames?.[sel.targetMapKey] || sel.targetMapKey)} →</button>` : ''}
  `;
}

function bindMapEvents(container, store, mapKey, curFloor, floors, pointResults = []) {
  const { config, state, data } = store;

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
    mapUi.playerDir = null;
    saveState();
    renderMaps(container, store);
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
      if (tbtn) tbtn.textContent = '⏸';
    });
  });

  container.querySelector('#mp-timer-toggle')?.addEventListener('click', () => {
    mapUi.raidTimerRunning = !mapUi.raidTimerRunning;
    if (mapUi.raidTimerRunning) ensureRaidTimerInterval();
    const btn = container.querySelector('#mp-timer-toggle');
    if (btn) btn.textContent = mapUi.raidTimerRunning ? '⏸' : '▶';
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
    if (btn) btn.textContent = '▶';
  });

  container.querySelectorAll('[data-hud-extract]').forEach((el) => {
    el.addEventListener('click', () => {
      const ex = (data.extracts?.[mapKey] || []).find((x) => x.name === el.dataset.hudExtract);
      if (!ex) return;
      mapUi.routeTarget = ex;
      mapUi.rightTab = 'route';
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
      const prepared = new Set(store.raidPrep.preparedKeys || []);
      if (el.checked) prepared.add(el.dataset.mapPrepared); else prepared.delete(el.dataset.mapPrepared);
      store.raidPrep.preparedKeys = [...prepared];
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
      mapUi.skippedStops = [...(mapUi.skippedStops || []), `${s.questId}|${s.text}|${s.x.toFixed(1)}|${s.z.toFixed(1)}`];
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
      config.lastMap = btn.dataset.selectMap;
      config.lastFloor = '';
      mapUi.needFit = true;
      mapUi.routeStops = [];
      mapUi.routeLegs = [];
      mapUi.routeTarget = null;
      mapUi.skippedStops = [];
      mapUi.routeRequest++;
      mapUi.selectedMarker = null;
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
      const set = new Set(state.selectedRouteQuests || []);
      if (chk.checked) set.add(qid);
      else set.delete(qid);
      state.selectedRouteQuests = Array.from(set);
      saveState();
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
    mapUi.leftCollapsed = !mapUi.leftCollapsed;
    renderMaps(container, store);
  });

  container.querySelector('#mp-toggle-right')?.addEventListener('click', () => {
    mapUi.rightCollapsed = !mapUi.rightCollapsed;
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
    store.raidPrep.selectedMap = mapKey;
    navigate('prep');
  });

  container.querySelector('#mp-zoom-in')?.addEventListener('click', () => zoomMapBy(container, store, mapKey, 1.25));
  container.querySelector('#mp-zoom-out')?.addEventListener('click', () => zoomMapBy(container, store, mapKey, 1 / 1.25));

  container.querySelector('#mp-route-add-active')?.addEventListener('click', () => {
    const mapQs = data.quests.filter((q) => {
      const st = state.questState?.[q.id] || 0;
      if (st !== 1 && st !== 3) return false;
      return q.mapKey === mapKey || (q.objectives || []).some((o) => (o.mapKeys || []).includes(mapKey));
    });
    const set = new Set(state.selectedRouteQuests || []);
    for (const q of mapQs) set.add(q.id);
    state.selectedRouteQuests = Array.from(set);
    saveState();
    buildRoute(container, store, mapKey);
    showToast(`Добавлено квестов в маршрут: ${mapQs.length}`);
  });

  container.querySelector('#mp-clear-route-top')?.addEventListener('click', () => {
    state.selectedRouteQuests = [];
    mapUi.routeStops = [];
    mapUi.routeLegs = [];
    saveState();
    renderMaps(container, store);
  });

  container.querySelector('#mp-route-clear')?.addEventListener('click', () => {
    state.selectedRouteQuests = [];
    mapUi.routeStops = [];
    mapUi.routeLegs = [];
    saveState();
    renderMaps(container, store);
  });

  container.querySelector('#mp-fit-btn')?.addEventListener('click', () => {
    mapUi.needFit = true;
    drawMap(container, store, mapKey);
  });

  container.querySelector('#mp-build-route')?.addEventListener('click', () => {
    mapUi.rightTab = 'route';
    buildRoute(container, store, mapKey);
  });

  container.querySelector('#mp-route-extract')?.addEventListener('change', (e) => {
    const name = e.target.value;
    mapUi.routeTarget = (data.extracts?.[mapKey] || []).find((x) => x.name === name) || null;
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
        <div style="display:grid;grid-template-columns:1fr 1fr;gap:10px">
          <div class="card-alt"><span style="color:#48e078">●</span> Выход ЧВК</div>
          <div class="card-alt"><span style="color:#f5c638">●</span> Выход Диких</div>
          <div class="card-alt"><span style="color:#4cc4f5">●</span> Совместный выход</div>
          <div class="card-alt"><span style="color:#f5bc48">◆</span> Цель квеста</div>
          <div class="card-alt"><span style="color:#c48aff">🔑</span> Закрытая дверь / ключ</div>
          <div class="card-alt"><span style="color:#f25662">☠</span> Спавн босса</div>
          <div class="card-alt"><span style="color:#6ab2ff">⇄</span> Переход между локациями</div>
          <div class="card-alt"><span style="color:#e84848">⚠</span> Опасная зона (мины/снайперы)</div>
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
    const loadExtractPhotos = async (forceRefresh = false) => {
      extractPhotoBox.innerHTML = '<span class="muted">Загрузка фото выхода…</span>';
      try {
        const result = await invoke('get_extract_photos', {
          mapKey, extractId: String(marker.raw?.id || ''), extractName: marker.title, forceRefresh,
        });
        if (!extractPhotoBox.isConnected || mapUi.selectedMarker !== marker) return;
        const photos = result.photos || [];
        extractPhotoBox.innerHTML = `<div style="font-size:12px;font-weight:700;margin-bottom:8px">Фото выхода</div>${photos.length
          ? `<div style="display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:6px">${photos.map((p) => `<img src="${esc(p.url)}" alt="${esc(p.caption || marker.title)}" title="${esc(p.caption || marker.title)}" data-extract-photo="${esc(p.url)}" style="width:100%;height:90px;object-fit:cover;border-radius:6px;cursor:pointer" />`).join('')}</div>`
          : `<div class="muted" style="font-size:12px">${esc(result.reason || 'Фото для этого выхода пока не найдено.')}</div>`}
          <div class="muted" style="font-size:11px;margin-top:8px">${esc(result.sourceName || '')}</div>
          <button class="btn btn-sm" id="mp-extract-photo-retry" style="margin-top:8px">Обновить фото</button>`;
        extractPhotoBox.querySelector('#mp-extract-photo-retry')?.addEventListener('click', () => loadExtractPhotos(true));
        extractPhotoBox.querySelectorAll('[data-extract-photo]').forEach((img) => img.addEventListener('click', () => showModal({
          title: marker.title,
          bodyHtml: `<img src="${esc(img.dataset.extractPhoto)}" alt="${esc(marker.title)}" style="max-width:100%;max-height:75vh;border-radius:8px;display:block;margin:auto" />`,
        })));
      } catch (_) {
        if (extractPhotoBox.isConnected) extractPhotoBox.textContent = 'Не удалось загрузить фото выхода. Попробуйте открыть точку ещё раз.';
      }
    };
    loadExtractPhotos();
  }
  const mpPhotoBox = container.querySelector('#mp-det-wiki-photos');
  if (mpPhotoBox && mapUi.selectedMarker?.questId) {
    renderQuestPhotos(mpPhotoBox, mapUi.selectedMarker.questId, mapUi.selectedMarker.title || 'Фото задания', 4);
  }
  container.querySelector('#mp-det-set-extract')?.addEventListener('click', () => {
    if (mapUi.selectedMarker?.isExtract) {
      mapUi.routeTarget = mapUi.selectedMarker.raw;
      mapUi.rightTab = 'route';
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
  const selectedIds = new Set(state.selectedRouteQuests || []);
  const stops = [];

  const start0 = state.player?.[mapKey] ? { x: state.player[mapKey].x, z: state.player[mapKey].z } : null;
  const covered = new Set();
  const noCoords = [];
  for (const qid of selectedIds) {
    const q = data.quests.find((x) => x.id === qid);
    if (!q) continue;
    const onMap = q.mapKey === mapKey || (q.objectives || []).some((o) => (o.mapKeys || []).includes(mapKey));
    if (!onMap) continue;
    let hasAny = false;
    for (const obj of q.objectives || []) {
      const locs = (obj.locations || []).filter((l) => l.mapKey === mapKey && l.pointKind !== 'spawn');
      const pts = (data.objectivePoints || []).filter((p) => p.mapKey === mapKey && p.questId === qid && p.objectiveId === obj.id);
      if (!locs.length && !pts.length) continue;
      hasAny = true;
      const key = `${qid}.${obj.id}`;
      covered.add(key);
      const target = Math.max(1, obj.count || 1);
      if ((state.objectiveState?.[key] || 0) >= target || obj.optional) continue;
      let chosen = locs.length ? locs : pts.map((p) => ({ x: p.x, z: p.z }));
      if (chosen.length > 1 && (locs.some((l) => l.isAlternative) || !locs.length)) {
        const ref = start0 || { x: chosen[0].x, z: chosen[0].z };
        chosen = [chosen.reduce((b, c) => (Math.hypot(c.x - ref.x, c.z - ref.z) < Math.hypot(b.x - ref.x, b.z - ref.z) ? c : b))];
      }
      for (const c of chosen) {
        stops.push({ questId: qid, title: q.name, text: obj.text || 'Цель задания', x: c.x, z: c.z });
      }
    }
    if (!hasAny) noCoords.push({ id: qid, name: q.name });
  }
  mapUi.routeNoCoords = noCoords;

  const skipSet = new Set(mapUi.skippedStops || []);
  for (let i = stops.length - 1; i >= 0; i--) {
    if (skipSet.has(`${stops[i].questId}|${stops[i].text}|${stops[i].x.toFixed(1)}|${stops[i].z.toFixed(1)}`)) stops.splice(i, 1);
  }

  if (!stops.length) {
    mapUi.routeStops = [];
    mapUi.routeLegs = [];
    renderMaps(container, store);
    return;
  }

  const pts = stops.map((s) => ({ x: s.x, z: s.z }));
  const start = state.player?.[mapKey] ? { x: state.player[mapKey].x, z: state.player[mapKey].z } : null;
  const end = mapUi.routeTarget ? { x: mapUi.routeTarget.x, z: mapUi.routeTarget.z } : null;

  try {
    const order = await invoke('order_route_points', { points: pts, start, end });
    const orderedStops = order.map((idx) => stops[idx]);
    const chain = [];
    if (start) chain.push(start);
    for (const s of orderedStops) chain.push({ x: s.x, z: s.z });
    if (end) chain.push(end);

    const legs = [];
    for (let i = 0; i + 1 < chain.length; i++) {
      const leg = await invoke('find_nav_path', { mapKey, from: chain[i], to: chain[i + 1] });
      legs.push(leg);
    }
    if (request !== mapUi.routeRequest || store.config.lastMap !== mapKey || !container.isConnected) return;
    mapUi.routeStops = orderedStops;
    mapUi.routeLegs = legs;
    renderMaps(container, store);
  } catch (e) {
    if (request === mapUi.routeRequest) showToast('Ошибка построения маршрута: ' + e);
  }
}

function loadAndDrawMap(container, store, mapKey, curFloor) {
  const wrap = container.querySelector('#mp-canvas-wrap');
  const canvas = container.querySelector('#mp-canvas');
  if (!wrap || !canvas) return;

  const resize = () => {
    canvas.width = wrap.clientWidth;
    canvas.height = wrap.clientHeight;
    drawMap(container, store, mapKey);
  };
  resize();
  new ResizeObserver(resize).observe(wrap);

  if (curFloor) {
    const key = `${mapKey}:${curFloor.png}`;
    if (mapUi.imgKey !== key) {
      mapUi.imgKey = key;
      mapUi.img = null;
      mapUi.needFit = true;
      drawMap(container, store, mapKey);
      const img = new Image();
      img.onload = () => {
        if (mapUi.imgKey !== key || !container.isConnected) return;
        mapUi.img = img;
        applyMapFocus(container, store, mapKey);
        drawMap(container, store, mapKey);
      };
      img.onerror = () => {
        if (mapUi.imgKey !== key || !container.isConnected) return;
        mapUi.imgKey = '';
        mapUi.img = null;
        drawMap(container, store, mapKey);
        showToast('Не удалось загрузить изображение карты');
      };
      img.src = dataUrl(curFloor.png);
    } else if (store.mapFocusQuest || store.mapFocusObjectiveId) {
      applyMapFocus(container, store, mapKey);
      drawMap(container, store, mapKey);
    }
  } else {
    mapUi.imgKey = '';
    mapUi.img = null;
    drawMap(container, store, mapKey);
  }

  let dragging = false;
  let dragMoved = false;
  let startX = 0;
  let startY = 0;
  let origOx = 0;
  let origOy = 0;

  canvas.addEventListener('mousedown', (e) => {
    if (e.button === 0) {
      dragging = true;
      dragMoved = false;
      startX = e.clientX;
      startY = e.clientY;
      origOx = mapUi.offsetX;
      origOy = mapUi.offsetY;
    }
  });

  window.addEventListener('mousemove', (e) => {
    if (dragging) {
      const dx = e.clientX - startX;
      const dy = e.clientY - startY;
      if (Math.abs(dx) > 3 || Math.abs(dy) > 3) dragMoved = true;
      mapUi.offsetX = origOx + dx;
      mapUi.offsetY = origOy + dy;
      drawMap(container, store, mapKey);
      return;
    }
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
          : 'Колёсико — зум · ЛКМ — перемещение · ПКМ — задать позицию игрока';
      }
      updateHoverTooltip(container, best, sx, sy, canvas.width, canvas.height);
      drawMap(container, store, mapKey);
    } else if (best) {
      updateHoverTooltip(container, best, sx, sy, canvas.width, canvas.height);
    }
  });

  window.addEventListener('mouseup', (e) => {
    if (!dragging) return;
    dragging = false;
    if (!dragMoved && e.button === 0) {
      const rect = canvas.getBoundingClientRect();
      handleMapClick(container, store, mapKey, e.clientX - rect.left, e.clientY - rect.top, e.shiftKey);
    }
  });

  canvas.addEventListener('contextmenu', (e) => {
    e.preventDefault();
    if (mapUi.tool === 'ruler' && mapUi.rulerPoints.length) {
      mapUi.rulerPoints = [];
      drawMap(container, store, mapKey);
      return;
    }
    const info = store.data.maps?.[mapKey];
    if (!info || !mapUi.img) return;
    const rect = canvas.getBoundingClientRect();
    const ix = (e.clientX - rect.left - mapUi.offsetX) / mapUi.zoom;
    const iy = (e.clientY - rect.top - mapUi.offsetY) / mapUi.zoom;
    const proj = createProjector(info, mapUi.img.width, mapUi.img.height);
    const w = proj.toWorld(ix, iy);
    store.state.player[mapKey] = { x: w.x, z: w.z };
    saveState();
    const coordEl = container.querySelector('#mp-player-coords');
    if (coordEl) coordEl.textContent = `X: ${w.x.toFixed(1)}, Z: ${w.z.toFixed(1)}`;
    refreshHudExtracts(container, store, mapKey);
    drawMap(container, store, mapKey);
    showToast(`Позиция игрока задана (${w.x.toFixed(0)}, ${w.z.toFixed(0)})`);
  });

  canvas.addEventListener('dblclick', (e) => {
    if (mapUi.tool !== 'pan') return;
    const rect = canvas.getBoundingClientRect();
    const mx = e.clientX - rect.left;
    const my = e.clientY - rect.top;
    const newZoom = Math.min(8, mapUi.zoom * 1.45);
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
    const newZoom = Math.min(8, Math.max(0.15, mapUi.zoom * factor));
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
    markers.push({ category: 'Выход', title: ex.name, subtitle: ex.requirement || ex.faction, x: ex.x, z: ex.z, color, isExtract: true, isShared: f.includes('shared'), raw: ex });
  }

  if (config.showTransitions) {
    for (const tr of data.transits?.[mapKey] || []) {
      if (tr.y && !fv(tr.y, tr.x, tr.z)) continue;
      markers.push({ category: 'Переход', title: tr.name, subtitle: `→ ${data.mapNames?.[tr.targetMapKey] || tr.targetMapKey}`, targetMapKey: tr.targetMapKey, x: tr.x, z: tr.z, color: '#6ab2ff' });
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
        iconUrl: lk.keyId ? itemIconUrl(lk.keyId) : dataUrl(RAIDOS_ICON_PATHS.landmark),
      });
    }
  }
  if (config.showBosses) {
    for (const bs of data.bossesOnMap?.[mapKey] || []) {
      markers.push({ category: 'Босс', title: bs.names, subtitle: `Шанс: ${bs.chance}`, x: bs.x, z: bs.z, color: '#f25662', iconUrl: getBossThumbUrl(bs.names) });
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

function handleMapClick(container, store, mapKey, sx, sy, shiftKey = false) {
  const info = store.data.maps?.[mapKey];
  if (!info || !mapUi.img) return;
  const proj = createProjector(info, mapUi.img.width, mapUi.img.height);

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
  ctx.fillStyle = '#070908';
  ctx.fillRect(0, 0, W, H);

  const img = mapUi.img;
  const info = store.data.maps?.[mapKey];
  if (!img || !info) return;

  if (mapUi.needFit) {
    mapUi.needFit = false;
    const scale = Math.min((W - 24) / img.width, (H - 24) / img.height);
    mapUi.zoom = scale;
    mapUi.offsetX = (W - img.width * scale) / 2;
    mapUi.offsetY = (H - img.height * scale) / 2;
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

  // Route Legs
  if (mapUi.routeLegs.length) {
    ctx.save();
    ctx.strokeStyle = '#acd068';
    ctx.lineWidth = 3;
    ctx.setLineDash([8, 5]);
    for (const leg of mapUi.routeLegs) {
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
    drawMarkerIcon(ctx, m, sp, isHov, isSel, isQuestFocused, () => drawMap(container, store, mapKey));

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
  mapUi.routeStops.forEach((s, idx) => {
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
    .map((ex) => ({ ex, dist: Math.round(Math.hypot(ex.x - player.x, ex.z - player.z)) }))
    .sort((a, b) => a.dist - b.dist)
    .slice(0, 3);
  box.innerHTML = `
    <div class="muted" style="font-size:10.5px;font-weight:700;text-transform:uppercase;margin-bottom:4px">Ближайшие выходы</div>
    <div class="map-hud-extracts">
      ${withDist
        .map(
          ({ ex, dist }) => `
        <div class="map-hud-extract" data-hud-extract="${esc(ex.name)}" title="Нажмите, чтобы проложить маршрут">
          <span style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(ex.name)}</span>
          <span class="mono badge badge-good" style="font-size:10.5px">${dist} м</span>
        </div>`
        )
        .join('')}
    </div>`;
  box.querySelectorAll('[data-hud-extract]').forEach((el) => {
    el.addEventListener('click', () => {
      const ex = (data.extracts?.[mapKey] || []).find((x) => x.name === el.dataset.hudExtract);
      if (!ex) return;
      mapUi.routeTarget = ex;
      mapUi.rightTab = 'route';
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
  const imgHtml = m.iconUrl
    ? `<img class="map-tooltip-img" src="${esc(m.iconUrl)}" style="${isPhoto ? 'width:76px;height:52px;object-fit:cover;padding:0' : 'object-fit:contain;padding:4px'}" onerror="this.style.display='none'" />`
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

function drawMarkerIcon(ctx, m, sp, isHov, isSel, isQuestFocused, onIconLoad) {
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

  let raidosKey = null;
  if (m.category === 'Выход') raidosKey = m.isShared ? 'coop' : 'pmc';
  else if (m.category === 'Переход') raidosKey = 'transit';
  else if (m.category === 'Босс') raidosKey = 'boss';

  const rImg = raidosKey ? getRaidosImg(raidosKey, onIconLoad) : null;
  if (rImg) {
    ctx.beginPath();
    ctx.arc(0, 0, 10, 0, Math.PI * 2);
    ctx.fillStyle = 'rgba(11, 14, 10, 0.88)';
    ctx.fill();
    ctx.lineWidth = isHov || isSel ? 2 : 1.5;
    ctx.strokeStyle = isHov || isSel ? '#ffffff' : m.color;
    ctx.stroke();
    ctx.drawImage(rImg, -8, -8, 16, 16);
    ctx.restore();
    return;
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

function zoomMapBy(container, store, mapKey, factor) {
  const canvas = container.querySelector('#mp-canvas');
  if (!canvas) return;
  const cx = canvas.width / 2;
  const cy = canvas.height / 2;
  const newZoom = Math.min(8, Math.max(0.15, mapUi.zoom * factor));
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
    const tag = (e.target?.tagName || '').toLowerCase();
    if (tag === 'input' || tag === 'textarea' || tag === 'select') return;
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    const canvas = document.getElementById('mp-canvas');
    if (!canvas) return;

    if (e.key >= '1' && e.key <= '9') {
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
      .map((ex) => ({ ex, dist: Math.round(Math.hypot(ex.x - player.x, ex.z - player.z)) }))
      .sort((a, b) => a.dist - b.dist)[0];
    if (best) nearestText = `Выход: ${best.ex.name} · ${best.dist} м`;
  }

  container.innerHTML = `
    <div class="minimap-shell ${mapUi.cleanMinimap ? 'minimap-clean' : ''}">
      <div class="minimap-topbar" id="mm-drag-bar">
        <strong style="font-size:12px;color:var(--accent);white-space:nowrap">${esc(data.mapNames?.[mapKey] || mapKey)}</strong>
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
          <button class="icon-btn" id="mm-clean" title="Оставить только карту" style="width:20px;height:20px">▣</button>
          <button class="icon-btn" id="mm-close" title="Скрыть (Alt+N)" style="width:20px;height:20px;font-size:10px">✕</button>
        </div>
      </div>

      <div class="map-canvas-wrap" id="mp-canvas-wrap">
        <canvas id="mp-canvas"></canvas>
        <div id="mp-tooltip" class="map-tooltip hidden"></div>
      </div>

      <div class="minimap-footer">
        <span id="mm-nearest-text" style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis">${esc(nearestText)}</span>
        <span class="mono" id="mp-zoom-label">${Math.round(mapUi.zoom * 100)}%</span>
      </div>
      ${mapUi.cleanMinimap ? '<button class="minimap-restore" id="mm-restore" title="Вернуть управление мини-картой">☰</button>' : ''}
    </div>
  `;

  loadAndDrawMap(container, store, mapKey, curFloor);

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
      .map((ex) => ({ ex, dist: Math.round(Math.hypot(ex.x - player.x, ex.z - player.z)) }))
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
