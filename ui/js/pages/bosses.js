import { esc, dataUrl } from '../api.js';
import { openMap } from '../app.js';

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

  const allBosses = data.bosses || [];
  const allMaps = Array.from(
    new Set(
      allBosses
        .flatMap((b) => b.maps.split(',').map((s) => s.trim()))
        .filter(Boolean)
    )
  ).sort((a, b) => a.localeCompare(b, 'ru'));

  const filtered = allBosses.filter((b) => {
    if (bossFilter.search && !b.name.toLowerCase().includes(bossFilter.search.toLowerCase())) return false;
    if (bossFilter.map && !b.maps.toLowerCase().includes(bossFilter.map.toLowerCase())) return false;
    return true;
  });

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
            ${allMaps.map((m) => `<option value="${esc(m)}" ${bossFilter.map === m ? 'selected' : ''}>${esc(m)}</option>`).join('')}
          </select>
        </div>
      </div>

      <div class="cards-grid" style="grid-template-columns:repeat(auto-fill, minmax(280px, 1fr))">
        ${filtered
          .map((b) => {
            const imgFile = resolveBossImg(b);
            const maps = b.maps.split(',').map((s) => s.trim()).filter(Boolean);
            const is100 = Number(b.chance) >= 100;
            return `
            <div class="card card-interactive" style="display:flex;flex-direction:column;gap:12px">
              <div style="display:flex;align-items:center;gap:12px">
                ${imgFile ? `<img src="${dataUrl('img/' + imgFile)}" style="width:64px;height:64px;border-radius:12px;object-fit:cover;border:1px solid var(--border);flex-shrink:0" onerror="this.style.display='none'" />` : ''}
                <div>
                  <div style="font-size:16px;font-weight:700">${esc(b.name)}</div>
                  <div style="display:flex;gap:6px;margin-top:4px">
                    <span class="badge badge-bad">HP ${b.hp}</span>
                    <span class="badge ${is100 ? 'badge-good' : 'badge-warn'}">Шанс ${b.chance}%</span>
                  </div>
                </div>
              </div>
              <div class="chips">
                ${maps
                  .map((mName) => {
                    const mk = reverseMapNames[mName.toLowerCase()] || '';
                    return `<button class="chip" data-boss-map="${esc(mk)}">${esc(mName)}</button>`;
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
