import { esc, mapThumbUrl, showToast } from '../api.js';
import { openMap, saveRaidPrep } from '../app.js';
import { setPlanMap, setPlanQuest } from '../raid-plan.js';
import { compareSquadPlans, decodeSquadSnapshot, encodeSquadSnapshot, makeSquadSnapshot } from '../squad-plan.js';
import { mapDisplayName } from '../raidos/display.js';

const friendsByMode = new Map();

function goalList(title, goals, kind) {
  if (!goals.length) return '';
  return `<details class="squad-goals squad-${kind}">
    <summary><span>${title}</span><span class="badge">${goals.length}</span></summary>
    <ul>${goals.map((goal) => `<li><strong>${esc(goal.questName)}</strong><span>${esc(goal.text)}</span></li>`).join('')}</ul>
  </details>`;
}

function mapCard(row, data, index, paired) {
  return `<article class="card squad-map-card">
    <div class="squad-map-heading">
      <img src="${mapThumbUrl(row.key)}" alt="" loading="lazy" onerror="this.hidden=true">
      <div>
        <h3>${esc(mapDisplayName(data, row.key))}</h3>
        <p class="muted">${row.total} уник. целей${paired && index === 0 && row.shared.length ? ' · первая по совпадениям' : ''}</p>
      </div>
    </div>
    <div class="squad-goal-list">
      ${goalList('У обоих', row.shared, 'shared')}
      ${goalList(paired ? 'Только у меня' : 'Мои цели', row.mine, 'mine')}
      ${goalList('Только у друга', row.friend, 'friend')}
    </div>
    <button class="btn ${row.ownQuestIds.length ? 'btn-accent' : ''}" type="button" data-squad-map="${esc(row.key)}">
      ${row.ownQuestIds.length ? 'Открыть мой план' : 'Посмотреть карту'}
    </button>
  </article>`;
}

export function renderSquad(container, store, options = {}) {
  const snapshot = makeSquadSnapshot(store);
  const friend = friendsByMode.get(snapshot.mode);
  const comparison = compareSquadPlans(store.data, snapshot, friend);
  const { maps, unmapped, friendUnknown } = comparison;
  let code = '';
  let exportError = '';
  try { code = encodeSquadSnapshot(snapshot); }
  catch (error) { exportError = error.message; }
  container.innerHTML = `
    <div class="page-scroll squad-page">
      <header class="page-header">
        <div><h1 class="page-title">Рейд с другом</h1>
          <div class="page-subtitle">Сравните незакрытые цели и выберите общую локацию</div></div>
        <span class="badge badge-accent squad-profile">${snapshot.mode.toUpperCase()}</span>
      </header>
      <div class="squad-exchange">
        <section class="card squad-panel">
          <h2 class="card-title">1. Отправьте свой код</h2>
          <p class="card-sub">Код содержит режим, идентификаторы активных квестов и незакрытых целей. В нём нет имени, схрона или координат.</p>
          ${code ? `<label class="squad-label" for="squad-export">Мой код · квестов: ${snapshot.quests.length}</label>
            <textarea id="squad-export" class="squad-code" spellcheck="false" readonly rows="2">${esc(code)}</textarea>
            <button type="button" class="btn" id="squad-copy">Копировать код</button>
            <p class="muted squad-hint" id="squad-copy-hint" aria-live="polite"></p>` : `<p class="squad-error">${esc(exportError)}</p>`}
        </section>
        <section class="card squad-panel">
          <h2 class="card-title">2. Вставьте код друга</h2>
          <p class="card-sub">Сравнение работает без сервера. Код останется в приложении до закрытия, пока вы его не уберёте.</p>
          <form id="squad-form">
            <label class="squad-label" for="squad-import">Код друга</label>
            <textarea id="squad-import" class="squad-code" placeholder="OR1.…" spellcheck="false" rows="2" maxlength="130024" aria-describedby="squad-error"></textarea>
            <div class="squad-controls">
              <button type="submit" class="btn btn-accent">Сравнить</button>
              ${friend ? '<button type="button" class="btn" id="squad-clear">Убрать код друга</button>' : ''}
            </div>
            <p id="squad-error" class="squad-error" role="alert"></p>
          </form>
        </section>
      </div>
      <section class="squad-results" aria-labelledby="squad-results-heading">
        <div class="squad-results-head">
          <h2 class="card-title" id="squad-results-heading" tabindex="-1">${friend ? 'Сравнение планов' : 'Мои цели по локациям'}</h2>
          <p class="muted">${friend ? 'Сначала локации с совпадающими целями, затем те, где есть задачи у обоих. Совпадение не означает, что одно действие засчитается обоим. «Мой план» добавляет только ваши цели, не удаляя прежние.' : 'Вставьте код друга, чтобы появились общие и отдельные цели.'}</p>
          ${unmapped ? `<p class="muted">Целей без привязки к локации (в том числе «на любой карте»): ${unmapped}. В рейтинг не входят.</p>` : ''}
          ${friendUnknown ? `<p class="squad-error">Не распознано записей в коде друга: ${friendUnknown}. Проверьте, что версии данных совпадают.</p>` : ''}
        </div>
        ${maps.length ? `<div class="squad-map-grid">${maps.map((row, i) => mapCard(row, store.data, i, !!friend)).join('')}</div>` : '<div class="card muted">Нет незакрытых целей с подтверждённой привязкой к локациям. Отметьте активные квесты и проверьте режим.</div>'}
      </section>
    </div>`;
  if (options.focusResults) container.querySelector('#squad-results-heading')?.focus();

  container.querySelector('#squad-copy')?.addEventListener('click', async () => {
    const field = container.querySelector('#squad-export');
    const hint = container.querySelector('#squad-copy-hint');
    try {
      await navigator.clipboard.writeText(code);
      hint.textContent = 'Код скопирован.';
      showToast('Код отряда скопирован');
    } catch {
      if (!field.isConnected) return;
      field.focus();
      field.select();
      hint.textContent = 'Код выделен. Скопируйте его с клавиатуры или через меню.';
    }
  });

  container.querySelector('#squad-form')?.addEventListener('submit', (event) => {
    event.preventDefault();
    const input = container.querySelector('#squad-import');
    const errorEl = container.querySelector('#squad-error');
    try {
      const incoming = decodeSquadSnapshot(input.value);
      if (incoming.mode !== snapshot.mode) {
        throw new Error(`У друга ${incoming.mode.toUpperCase()}, у вас ${snapshot.mode.toUpperCase()}. Переключите профиль и вставьте код снова.`);
      }
      friendsByMode.set(snapshot.mode, incoming);
      renderSquad(container, store, { focusResults: true });
    } catch (error) {
      errorEl.textContent = error.message;
      input.setAttribute('aria-invalid', 'true');
      input.focus();
    }
  });
  container.querySelector('#squad-import')?.addEventListener('input', (event) => {
    event.currentTarget.removeAttribute('aria-invalid');
    container.querySelector('#squad-error').textContent = '';
  });

  container.querySelector('#squad-clear')?.addEventListener('click', () => {
    friendsByMode.delete(snapshot.mode);
    renderSquad(container, store);
    container.querySelector('#squad-import')?.focus({ preventScroll: true });
  });

  container.querySelectorAll('[data-squad-map]').forEach((button) => button.addEventListener('click', () => {
    const row = maps.find((entry) => entry.key === button.dataset.squadMap);
    if (!row) return;
    if (!row.ownQuestIds.length) { openMap(row.key); return; }
    setPlanMap(store, row.key);
    setPlanQuest(store, row.ownQuestIds, true, row.key);
    saveRaidPrep();
    openMap(row.key, { raidPlan: true });
  }));
}
