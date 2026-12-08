import { esc, dataUrl } from '../api.js';
import { openMap } from '../app.js';
import { mapDisplayName } from '../raidos/display.js';
import {
  BOSS_NAMES,
  BOSS_ALIASES,
  GOON_GROUP,
  BOSSES_PER_MAP,
  resolveBossName,
  isScourgeOpen,
  SCOURGE_VIDEO_URL,
  SCOURGE_EVENT_OPEN_AT,
} from '../raidos/bossroster.js';

const BOSS_IMG_MAP = {
  'Глухарь': 'bosses/glukhar.jpg',
  'Зрячий': 'bosses/zryachiy.jpg',
  'Кабан': 'bosses/kaban.jpg',
  'Килла': 'bosses/killa.jpg',
  'Колонтай': 'bosses/kollontay.jpg',
  'Культист-жрец': 'bosses/cultist-priest.jpg',
  'Решала': 'bosses/reshala.jpg',
  'Рыцарь': 'bosses/knight.jpg',
  'Санитар': 'bosses/sanitar.jpg',
  'Тагилла': 'bosses/tagilla.jpg',
  'Тень Тагиллы': 'bosses/shadow-of-tagilla.jpg',
  'Штурман': 'bosses/shturman.jpg',
  'Партизан': 'bosses/partisan.jpg',
  'Рейдер': 'bosses/raider.jpg',
  'Отступник': 'bosses/rogue.jpg',
  'Отступники': 'bosses/rogue.jpg',
  'Гуны': 'bosses/goons.jpg',
};

function resolveBossImg(b) {
  if (b.image) return b.image.startsWith('bosses/') ? b.image : `bosses/${b.image}`;
  if (BOSS_IMG_MAP[b.name]) return BOSS_IMG_MAP[b.name];
  const n = (b.name || '').toLowerCase();
  if (n.includes('глухар')) return 'bosses/glukhar.jpg';
  if (n.includes('зряч')) return 'bosses/zryachiy.jpg';
  if (n.includes('кабан')) return 'bosses/kaban.jpg';
  if (n.includes('килл')) return n.includes('мстит') ? 'bosses/vengeful-killa.jpg' : 'bosses/killa.jpg';
  if (n.includes('колонт')) return 'bosses/kollontay.jpg';
  if (n.includes('культист') || n.includes('жрец')) return 'bosses/cultist-priest.jpg';
  if (n.includes('решал')) return 'bosses/reshala.jpg';
  if (n.includes('рыцар') || n.includes('knight') || n.includes('goon')) return 'bosses/goons.jpg';
  if (n.includes('санит')) return 'bosses/sanitar.jpg';
  if (n.includes('тагил')) return n.includes('тен') ? 'bosses/shadow-of-tagilla.jpg' : 'bosses/tagilla.jpg';
  if (n.includes('штурм')) return 'bosses/shturman.jpg';
  if (n.includes('партизан')) return 'bosses/partisan.jpg';
  if (n.includes('рейдер')) return 'bosses/raider.jpg';
  if (n.includes('отступ')) return 'bosses/rogue.jpg';
  return '';
}

let bossFilter = {
  search: '',
  map: '',
};

export function renderBosses(container, store) {
  const { data } = store;
  const reverseMapNames = {};
  for (const [k, v] of Object.entries(data.mapNames || {})) {
    reverseMapNames[v.toLowerCase()] = k;
  }

  // Индекс имён боссов из TSV (ru/en) → ключи ростера Raid OS.
  const nameToKey = {};
  for (const [key, names] of Object.entries(BOSS_NAMES)) {
    nameToKey[names.ru.toLowerCase()] = key;
    nameToKey[names.en.toLowerCase()] = key;
  }
  for (const [alias, canonical] of Object.entries(BOSS_ALIASES)) {
    const names = resolveBossName(canonical);
    nameToKey[names.ru.toLowerCase()] = alias;
    nameToKey[names.en.toLowerCase()] = alias;
  }

  const goonKeys = new Set([...GOON_GROUP.goons, 'goons']);
  const goonAliases = new Set(['гуны', 'goons', 'кочевники']);

  // Ростер: боссы из TSV + недостающие из BOSSES_PER_MAP; гуны объединяются в «Кочевники».
  const allBosses = data.bosses || [];
  const seenKeys = new Set();
  const roster = [];
  let goonCard = null;
  const makeGoonCard = (maps) => ({
    key: 'goons',
    name: resolveBossName('goons').ru,
    enName: resolveBossName('goons').en,
    hp: '—',
    chance: '—',
    maps,
    image: 'goons.jpg',
  });
  for (const b of allBosses) {
    const lower = (b.name || '').toLowerCase();
    const key = nameToKey[lower];
    const isGoon = (key && goonKeys.has(key)) || goonAliases.has(lower) || lower.includes('гун');
    if (isGoon) {
      if (!goonCard) {
        goonCard = makeGoonCard(b.maps);
      } else {
        const maps = new Set(`${goonCard.maps},${b.maps}`.split(',').map((s) => s.trim()).filter(Boolean));
        goonCard.maps = [...maps].join(',');
      }
      continue;
    }
    const names = key ? resolveBossName(key) : null;
    const canonical = names?.ru || b.name;
    seenKeys.add(canonical.toLowerCase());
    roster.push({ ...b, name: canonical, enName: names?.en || b.name });
  }
  if (goonCard) roster.push(goonCard);

  // Дополнение из BOSSES_PER_MAP: боссы, которых нет в TSV, получают карты-заглушки.
  for (const [mapKey, entries] of Object.entries(BOSSES_PER_MAP)) {
    for (const entry of entries) {
      const key = typeof entry === 'string' ? entry : entry.key;
      if (!key) continue;
      if (key === 'goons') {
        if (!goonCard) {
          goonCard = makeGoonCard(mapKey);
          roster.push(goonCard);
        }
        continue;
      }
      const names = resolveBossName(key);
      if (seenKeys.has(names.ru.toLowerCase())) continue;
      seenKeys.add(names.ru.toLowerCase());
      roster.push({
        key,
        name: names.ru,
        enName: names.en,
        hp: '—',
        chance: '—',
        maps: mapKey,
        image: '',
        source: 'roster',
      });
    }
  }

  const allMaps = Array.from(
    new Set(
      roster
        .flatMap((b) => b.maps.split(',').map((s) => s.trim()))
        .filter(Boolean)
    )
  ).sort((a, b) => a.localeCompare(b, 'ru'));

  const filtered = roster.filter((b) => {
    if (bossFilter.search) {
      const s = bossFilter.search.toLowerCase();
      if (!`${b.name} ${b.enName || ''}`.toLowerCase().includes(s)) return false;
    }
    if (bossFilter.map && !b.maps.toLowerCase().includes(bossFilter.map.toLowerCase())) return false;
    return true;
  });

  // Scourge-баннер: событие открыто, пока now < SCOURGE_EVENT_OPEN_AT.
  const scourgeDateLabel = (() => {
    const d = new Date(SCOURGE_EVENT_OPEN_AT);
    const date = d.toLocaleDateString('ru-RU', { timeZone: 'UTC', day: 'numeric', month: 'long' });
    return `${date}, ${String(d.getUTCHours()).padStart(2, '0')}:00 UTC`;
  })();
  const scourgeBanner = isScourgeOpen()
    ? `<div class="card-alt" style="margin-bottom:14px;display:flex;align-items:center;gap:10px;flex-wrap:wrap">
        <span class="badge badge-accent">Scourge</span>
        <span class="muted">Вторжение Scourge открыто до ${scourgeDateLabel}.</span>
        <a class="btn btn-sm btn-accent" href="${SCOURGE_VIDEO_URL}" target="_blank" rel="noopener">Видео вторжения</a>
      </div>`
    : '';

  container.innerHTML = `
    <div class="page-scroll">
      <div class="page-header">
        <div>
          <div class="page-title">Боссы Таркова</div>
          <div class="page-subtitle">Здоровье, локации и шансы появления — нажмите на локацию, чтобы открыть карту</div>
        </div>
        <div class="header-actions">
          <input type="search" data-search id="bs-search" class="input" placeholder="Поиск босса..." value="${esc(bossFilter.search)}" style="width:180px" />
          <select class="select" id="bs-map-filter">
            <option value="">Все локации</option>
            ${allMaps.map((m) => `<option value="${esc(m)}" ${bossFilter.map === m ? 'selected' : ''}>${esc(BOSSES_PER_MAP[m] ? mapDisplayName(data, m) : m)}</option>`).join('')}
          </select>
        </div>
      </div>

      ${scourgeBanner}

      <div class="cards-grid" style="grid-template-columns:repeat(auto-fill, minmax(280px, 1fr))">
        ${filtered
          .map((b) => {
            const imgFile = resolveBossImg(b);
            const maps = b.maps.split(',').map((s) => s.trim()).filter(Boolean);
            const hpBadge = b.hp === '—' ? '' : `<span class="badge badge-bad">HP ${b.hp}</span>`;
            const chanceBadge =
              b.chance === '—'
                ? '<span class="badge">Шанс —</span>'
                : `<span class="badge ${Number(b.chance) >= 100 ? 'badge-good' : 'badge-warn'}">Шанс ${b.chance}%</span>`;
            const enSuffix = b.enName && b.enName !== b.name ? ` <span class="muted" style="font-size:12px;font-weight:400">${esc(b.enName)}</span>` : '';
            return `
            <div class="card card-interactive" style="display:flex;flex-direction:column;gap:12px">
              <div style="display:flex;align-items:center;gap:12px">
                ${imgFile ? `<img src="${dataUrl('img/' + imgFile)}" style="width:64px;height:64px;border-radius:12px;object-fit:cover;border:1px solid var(--border);flex-shrink:0" onerror="this.style.display='none'" />` : ''}
                <div>
                  <div style="font-size:16px;font-weight:700">${esc(b.name)}${enSuffix}</div>
                  <div style="display:flex;gap:6px;margin-top:4px">${hpBadge}${chanceBadge}</div>
                </div>
              </div>
              <div class="chips">
                ${maps
                  .map((mName) => {
                    const mk = reverseMapNames[mName.toLowerCase()] || (BOSSES_PER_MAP[mName] ? mName : '');
                    const label = mk ? mapDisplayName(data, mk) : mName;
                    return `<button class="chip" data-boss-map="${esc(mk)}">${esc(label)}</button>`;
                  })
                  .join('')}
              </div>
            </div>`;
          })
          .join('')}
      </div>
    </div>
  `;

  const searchEl = container.querySelector('#bs-search');
  searchEl?.addEventListener('input', (e) => {
    bossFilter.search = e.target.value;
    renderBosses(container, store);
    const next = container.querySelector('#bs-search');
    if (next) {
      next.focus();
      next.setSelectionRange(next.value.length, next.value.length);
    }
  });
  container.querySelector('#bs-map-filter')?.addEventListener('change', (e) => {
    bossFilter.map = e.target.value;
    renderBosses(container, store);
  });

  container.querySelectorAll('[data-boss-map]').forEach((btn) => {
    btn.addEventListener('click', () => {
      if (btn.dataset.bossMap) {
        store.config.showBosses = true;
        openMap(btn.dataset.bossMap);
      }
    });
  });
}
