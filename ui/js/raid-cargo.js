import { esc, itemIconUrl } from './api.js';

export function renderCargoTabs(carryCount, stages, stage) {
  const tabs = [
    ['carry', 'Взять', carryCount],
    ['find', 'Найти', stages.find.length],
    ['handover', 'Сдать', stages.handover.length],
  ];
  return `<div class="cargo-tabs" role="group" aria-label="Этапы сбора предметов">${tabs.map(([key, title, count]) =>
    `<button class="cargo-tab ${key === stage ? 'active' : ''}" type="button" aria-pressed="${key === stage}" data-cargo-stage="${key}">${title}<span>${count}</span></button>`).join('')}</div>`;
}

export function cargoItemButton(itemId, data, { compact = false } = {}) {
  const item = data.items?.[itemId];
  if (!item) return '';
  const label = compact ? 'Карточка' : item.shortName || item.name;
  return `<button type="button" class="cargo-item-link" data-cargo-item="${esc(itemId)}" aria-label="Карточка: ${esc(item.name)}">${esc(label)}</button>`;
}

export function renderCargoObjectives(rows, data, stage) {
  if (!rows.length) {
    return `<div class="cargo-empty muted">${stage === 'find' ? 'По этому плану нет незавершённых целей на поиск.' : 'По этому плану нет незавершённых целей на сдачу.'}</div>`;
  }
  return `<div class="cargo-objectives">${rows.map((row) => {
    const items = row.itemIds.filter((id) => data.items?.[id]);
    const itemName = items.length === 1 ? data.items[items[0]].name : '';
    const subtitle = [row.questName, itemName && row.text && !row.text.toLowerCase().includes(itemName.toLowerCase()) ? itemName : ''].filter(Boolean).join(' · ');
    const art = items.length === 1 ? `<img class="cargo-item-art" src="${itemIconUrl(items[0])}" alt="" loading="lazy" onerror="this.hidden=true" />` : '';
    return `<article class="cargo-objective">
      <div class="cargo-objective-head">${art}
        <div class="cargo-objective-text"><strong>${esc(row.text || itemName || 'Цель задания')}</strong><small>${esc(subtitle)}</small></div>
        <span class="badge badge-accent">×${row.remaining}</span>
      </div>
      <div class="cargo-objective-meta">
        ${row.foundInRaid ? '<span class="badge badge-warn">Требуется найденное в рейде (FiR)</span>' : ''}
        ${row.itemIds.length > 1 ? '<span class="muted">Несколько вариантов, проверь условия задания</span>' : ''}
        ${items.map((id) => cargoItemButton(id, data, { compact: items.length === 1 })).join('')}
        ${items.length === 0 ? `<button type="button" class="cargo-item-link" data-cargo-quest="${esc(row.questId)}">Открыть квест</button>` : ''}
      </div>
    </article>`;
  }).join('')}</div>`;
}

export function bindCargoControls(container, { onStage, onItem, onQuest }) {
  container.querySelectorAll('[data-cargo-stage]').forEach((el) => el.addEventListener('click', () => {
    if (el.getAttribute('aria-pressed') === 'true') return;
    onStage(el.dataset.cargoStage);
    container.querySelector(`[data-cargo-stage="${el.dataset.cargoStage}"]`)?.focus({ preventScroll: true });
  }));
  container.querySelectorAll('[data-cargo-item]').forEach((el) =>
    el.addEventListener('click', () => onItem(el.dataset.cargoItem, el)));
  container.querySelectorAll('[data-cargo-quest]').forEach((el) =>
    el.addEventListener('click', () => onQuest(el.dataset.cargoQuest)));
}
