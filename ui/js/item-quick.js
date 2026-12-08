import { closeModal, esc, fmtRub, itemIconUrl, showModal, showToast } from './api.js';
import { includesQuestMode } from './raid-checklist.js';

const positive = (value) => Number.isFinite(Number(value)) && Number(value) > 0 ? Number(value) : null;

export function getQuickItemDetails(store, itemId) {
  const { data, config, state, raidPrep } = store;
  const item = data.items?.[itemId];
  if (!item) return null;
  const profile = config.activeProfile || 'pvp';
  const flea = profile === 'spt' ? null : profile === 'pve' ? store.fleaPve : store.fleaRegular;
  const quote = flea?.items?.[itemId];
  const last = positive(quote?.last);
  const average = positive(quote?.average);
  const base = positive(item.price);
  const width = positive(quote?.width) ?? positive(data.itemProps?.[itemId]?.width);
  const height = positive(quote?.height) ?? positive(data.itemProps?.[itemId]?.height);
  const price = last ?? average ?? base;
  const priceSource = last ? 'Барахолка · последняя цена' : average ? 'Барахолка · средняя цена' : base ? 'Оценка из каталога' : 'Нет данных о цене';
  const inventory = raidPrep?.inventoryByMode?.[profile] || {};
  const owned = Object.hasOwn(inventory, itemId) ? Math.max(0, inventory[itemId]) : raidPrep?.inventorySourceByMode?.[profile] ? 0 : null;

  const uses = [];
  for (const q of data.quests || []) {
    if (state.questState?.[q.id] === 2 || !includesQuestMode(q.requirements?.modes, profile)) continue;
    const relevant = (q.objectives || []).filter((ob) =>
      !ob.optional && includesQuestMode(ob.modes, profile) &&
      (ob.requiredKeyIds?.includes(itemId) || ob.actionItemIds?.includes(itemId)));
    const remaining = relevant.filter((ob) =>
      (state.objectiveState?.[`${q.id}.${ob.id}`] || 0) < Math.max(1, ob.count || 1));
    const direct = (item.questIds || []).includes(q.id) || q.items?.some((i) => i.itemId === itemId);
    if (!remaining.length && (relevant.length || !direct)) continue;
    uses.push({
      id: q.id, name: q.name, trader: q.trader,
      active: [1, 3].includes(state.questState?.[q.id]),
      foundInRaid: remaining.some((ob) => ob.foundInRaid),
    });
  }
  uses.sort((a, b) => Number(b.active) - Number(a.active) || a.name.localeCompare(b.name, 'ru'));
  const hideout = [];
  for (const station of store.hideout?.stations || []) {
    const current = state.hideoutLevels?.[station.id] || 0;
    for (const level of station.levels || []) {
      if (level.level <= current) continue;
      for (const req of level.itemRequirements || []) {
        if (req.item?.id === itemId) hideout.push({ name: station.name, level: level.level, count: req.count || 1 });
      }
    }
  }

  return {
    item, profile, price, priceSource, average,
    updated: last || average ? (quote.updated || flea?.fetchedUtc || '') : '',
    perSlot: price && width && height ? price / (width * height) : null,
    estimatedSlots: Boolean(quote?.slotEstimate),
    owned, uses, hideout, hideoutKnown: Array.isArray(store.hideout?.stations),
    kappaNeeded: Boolean((item.kappa || data.kappaItems?.some((row) => row.id === itemId)) && !state.kappa?.[itemId]),
  };
}

function formatUpdate(value) {
  const date = new Date(value);
  return value && Number.isFinite(date.getTime()) ? date.toLocaleString('ru-RU', {
    day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit',
  }) : '';
}

export function showQuickItem(store, itemId, { onOpenItem, onOpenQuest, returnFocus }) {
  const details = getQuickItemDetails(store, itemId);
  if (!details) {
    showToast('Предмет не найден в каталоге');
    return;
  }
  const { item, profile, price, priceSource, average, owned, uses, hideout, hideoutKnown, kappaNeeded, perSlot, estimatedSlots } = details;
  const keep = uses.length > 0 || hideout.length > 0 || kappaNeeded;
  const stamp = formatUpdate(details.updated);
  showModal({
    title: 'Быстрая карточка',
    variant: 'quick-item',
    trapFocus: true,
    returnFocus,
    bodyHtml: `
      <div class="quick-item-hero">
        <img src="${itemIconUrl(item.id)}" alt="" class="quick-item-art" onerror="this.hidden=true" />
        <div><h2>${esc(item.name)}</h2><div class="quick-item-badges">
          <span class="badge badge-accent">${esc(profile.toUpperCase())}</span>
          ${item.shortName && item.shortName !== item.name ? `<span class="badge">${esc(item.shortName)}</span>` : ''}
          ${kappaNeeded ? '<span class="badge badge-warn">Нужен для Каппы</span>' : ''}
        </div></div>
      </div>
      <div class="quick-item-prices">
        <div><span class="muted">${esc(priceSource)}</span><strong data-qi-price>${price ? fmtRub(price) : '—'}</strong>
          ${stamp ? `<small>Снимок: ${esc(stamp)}</small>` : ''}
        </div>
        <div><span class="muted">Средняя за 24 ч</span><strong>${average ? fmtRub(average) : '—'}</strong>
          ${perSlot ? `<small>${estimatedSlots ? '≈ ' : ''}${fmtRub(perSlot)} / ячейка</small>` : ''}
        </div>
      </div>
      <div class="quick-item-verdict ${keep ? 'keep' : ''}">
        <strong>${keep ? 'Стоит оставить' : 'В известных требованиях не найден'}</strong>
        <span>${uses.some((q) => q.active) ? 'Нужен для активного квеста.' : kappaNeeded ? 'Ещё не отмечен как собранный для Каппы.' : hideout.length ? 'Нужен для незаконченного улучшения убежища.' : keep ? 'Есть в требованиях будущих квестов.' : 'Это не гарантия, что предмет можно продавать.'}</span>
        ${!hideoutKnown ? '<small>Данные убежища не загружены.</small>' : ''}
      </div>
      <div class="quick-item-stash muted">В схроне: <strong>${owned === null ? 'не указано' : owned}</strong></div>
      ${uses.length ? `<h3>Квесты (${uses.length})</h3><div class="quick-item-list">${uses.slice(0, 8).map((q) =>
        `<button type="button" class="quick-item-quest" data-qi-quest="${esc(q.id)}">
          <span><strong>${esc(q.name)}</strong><small>${esc(q.trader)} · ${q.active ? 'Активный' : 'Будущий'}</small></span>
          ${q.foundInRaid ? '<span class="badge badge-warn">FiR</span>' : ''}
        </button>`).join('')}</div>${uses.length > 8 ? '<small class="muted">Остальные связи есть в справочнике.</small>' : ''}` : ''}
      ${hideout.length ? `<h3>Убежище</h3><div class="quick-item-list">${hideout.map((r) =>
        `<div class="quick-item-quest"><span>${esc(r.name)} · ур. ${r.level}</span><span class="badge">×${r.count}</span></div>`).join('')}</div>` : ''}
    `,
    footerHtml: '<button type="button" class="btn" id="qi-copy">Копировать название</button><button type="button" class="btn btn-accent" id="qi-full">В справочник</button>',
    onMount: (root) => {
      root.querySelector('#qi-copy')?.addEventListener('click', async () => {
        try {
          await navigator.clipboard.writeText(item.name);
          showToast('Название скопировано');
        } catch { showToast('Не удалось скопировать название'); }
      });
      root.querySelector('#qi-full')?.addEventListener('click', () => { closeModal(); onOpenItem(itemId); });
      root.querySelectorAll('[data-qi-quest]').forEach((el) => el.addEventListener('click', () => {
        closeModal(); onOpenQuest(el.dataset.qiQuest);
      }));
    },
  });
}
