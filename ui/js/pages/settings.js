import { esc, invoke, showToast, showModal, closeModal } from '../api.js';
import { cacheWikiPhotos, wikiPhotoTargets } from '../wiki-offline.js';
import { applyTheme, saveConfig, switchProfile, updateSidebarFooter, navigate } from '../app.js';

const THEMES = [
  { key: 'olive', name: 'Олива', desc: 'Тёмный уголь и тёплый янтарный акцент', colors: ['#0b0d0a', '#171b13', '#e0a040'] },
  { key: 'blackmc', name: 'Чёрный мультикам', desc: 'Тёмный графит и холодный стальной', colors: ['#080a0e', '#141922', '#5a96dc'] },
  { key: 'metal', name: 'Металл', desc: 'Оружейная сталь и нейтральный контраст', colors: ['#0d0f13', '#1c2027', '#9fb4c8'] },
  { key: 'telnyashka', name: 'Тельняшка', desc: 'Глубокий тёмно-синий и голубой акцент', colors: ['#070b12', '#121b2b', '#549eee'] },
];

function renderWikiDownloader(container, store) {
  const root = container.querySelector('#st-wiki-offline');
  if (!root) return;
  const job = store.wikiPhotoJob ??= { run: null, progress: null, quests: true, exits: true };
  const quests = root.querySelector('#st-wiki-quests');
  const exits = root.querySelector('#st-wiki-exits');
  const start = root.querySelector('#st-wiki-start');
  const stop = root.querySelector('#st-wiki-stop');
  const results = root.querySelector('#st-wiki-results');
  quests.checked = job.quests;
  exits.checked = job.exits;

  const refresh = () => {
    if (!root.isConnected) return;
    quests.disabled = exits.disabled = Boolean(job.run);
    start.disabled = Boolean(job.run) || (!job.quests && !job.exits);
    stop.hidden = !job.run;
    const p = job.progress;
    if (!p) {
      const queued = wikiPhotoTargets(store.data, job).length;
      results.textContent = queued ? `В очереди: ${queued}. Уже сохранённые фото повторно не скачиваются.` : 'Выберите, какие фотографии сохранить.';
      return;
    }
    const label = { running: 'Загрузка', complete: 'Готово', stopped: 'Остановлено', paused: 'Приостановлено' }[p.phase];
    results.textContent = `${label}: ${p.done} из ${p.total}. С фото: ${p.available}; снимков: ${p.photos}; без фото: ${p.missing}.`
      + (p.current ? ` Сейчас: ${p.current}.` : '') + (p.reason ? ` ${p.reason}` : '');
  };
  job.refreshView = refresh;
  quests.addEventListener('change', () => { job.quests = quests.checked; job.progress = null; refresh(); });
  exits.addEventListener('change', () => { job.exits = exits.checked; job.progress = null; refresh(); });
  stop.addEventListener('click', () => { job.run?.abort(); stop.disabled = true; });
  start.addEventListener('click', async () => {
    if (job.run) return;
    const targets = wikiPhotoTargets(store.data, job);
    if (!targets.length) return;
    const controller = new AbortController();
    job.run = controller;
    stop.disabled = false;
    refresh();
    try {
      await cacheWikiPhotos(targets, {
        invoke, signal: controller.signal,
        report: (progress) => { job.progress = progress; job.refreshView?.(); },
      });
    } finally {
      job.run = null;
      job.refreshView?.();
    }
  });
  refresh();
}

export function renderSettings(container, store) {
  const { config, data, appDataDir } = store;

  container.innerHTML = `
    <div class="page-scroll">
      <div class="page-header">
        <div>
          <div class="page-title">Настройки</div>
          <div class="page-subtitle">Внешний вид, профили, пути к игре и резервное копирование</div>
        </div>
      </div>

      <div class="grid-2">
        <div class="card">
          <div class="card-title">Тема оформления</div>
          <div class="card-sub" style="margin-bottom:12px">Применяется мгновенно без перезапуска</div>
          <div style="display:grid;grid-template-columns:repeat(auto-fit, minmax(190px, 1fr));gap:10px">
            ${THEMES.map(
              (t) => `
              <button class="card-alt theme-card" data-set-theme="${t.key}" style="border-color:${config.theme === t.key ? 'var(--accent)' : 'var(--border)'};background:${config.theme === t.key ? 'var(--accent-soft)' : 'var(--panel-alt)'}">
                <div style="display:flex;align-items:center;justify-content:space-between;width:100%">
                  <div style="font-weight:700;color:${config.theme === t.key ? 'var(--accent)' : 'var(--text)'}">${esc(t.name)}</div>
                  <div class="theme-swatches">
                    ${t.colors.map((c) => `<span class="theme-swatch" style="background:${c}"></span>`).join('')}
                  </div>
                </div>
                <div class="muted" style="font-size:11.5px">${esc(t.desc)}</div>
              </button>`
            ).join('')}
          </div>
        </div>

        <div class="card">
          <div class="card-title">Профиль и окно</div>
          <div class="card-sub" style="margin-bottom:12px">Раздельный прогресс для PvP, PvE и SPT</div>
          <div class="chips" style="margin-bottom:14px">
            ${['pvp', 'pve', 'spt']
              .map(
                (p) =>
                  `<button class="chip ${config.activeProfile === p ? 'active' : ''}" data-set-prof="${p}">${p.toUpperCase()}</button>`
              )
              .join('')}
          </div>
          <label class="toggle-row">
            <span>Поверх всех окон (Always on Top)</span>
            <span class="switch">
              <input type="checkbox" id="st-topmost" ${config.topMost ? 'checked' : ''} />
              <span class="switch-slider"></span>
            </span>
          </label>
          <label class="toggle-row" style="margin-top:6px">
            <span>Авто-выбор карты по логам EFT</span>
            <span class="switch">
              <input type="checkbox" id="st-autologmap" ${config.autoSwitchMapByLogs !== false ? 'checked' : ''} />
              <span class="switch-slider"></span>
            </span>
          </label>
          <label class="toggle-row" style="margin-top:6px">
            <span>Мини-карта при входе в рейд</span>
            <span class="switch">
              <input type="checkbox" id="st-autominimap" ${config.autoMinimapOnRaid !== false ? 'checked' : ''} />
              <span class="switch-slider"></span>
            </span>
          </label>
        </div>

        <div class="card">
          <div class="card-title">Пути Escape from Tarkov</div>
          <div class="card-sub" style="margin-bottom:12px">Автоматическое отслеживание позиции и логов</div>
          <div style="display:flex;flex-direction:column;gap:10px">
            <div id="st-diag" style="display:flex;gap:8px;flex-wrap:wrap">
              <span class="badge">Проверка путей...</span>
            </div>
            <div>
              <div class="muted" style="font-size:11.5px;margin-bottom:4px">Папка скриншотов (пусто = стандартная Документы\\Escape from Tarkov\\Screenshots)</div>
              <input class="input" id="st-ss-folder" value="${esc(config.screenshotFolder)}" placeholder="${esc(store.defaultScreenshotFolder)}" style="width:100%" />
            </div>
            <div>
              <div class="muted" style="font-size:11.5px;margin-bottom:4px">Папка логов EFT</div>
              <input class="input" id="st-logs-folder" value="${esc(config.logsPath)}" placeholder="C:\\Battlestate Games\\EFT\\Logs" style="width:100%" />
            </div>
            <div class="header-actions">
              <button class="btn btn-accent" id="st-save-paths">Сохранить пути</button>
              <button class="btn" id="st-import-spt">Импорт профиля SPT (JSON)</button>
            </div>
          </div>
        </div>

        <div class="card">
          <div class="card-title">Данные и резервные копии</div>
          <div class="card-sub" style="margin-bottom:12px">Файлы прогресса совместимы с OpenRaid v1</div>
          <div class="muted" style="font-size:12px;margin-bottom:10px">
            <div>База данных: <span class="mono">${esc(data.dataDir)}</span></div>
            <div>Профиль и кэш: <span class="mono">${esc(appDataDir)}</span></div>
          </div>
          <div class="header-actions">
            <button class="btn" id="st-export-backup">Экспорт бэкапа</button>
            <button class="btn" id="st-import-backup">Импорт бэкапа</button>
            <button class="btn" id="st-list-backups">Локальные копии</button>
            <button class="btn btn-bad" id="st-reset-prof">Сбросить текущий профиль</button>
          </div>
        </div>

        <div class="card">
          <div class="card-title">О программе и диагностика</div>
          <div class="card-sub" style="margin-bottom:12px">Версия, сборка, база данных и кэш изображений</div>
          <div id="st-about" class="muted" style="font-size:12px">Загрузка...</div>
          <div class="header-actions" style="margin-top:10px">
            <button class="btn" id="st-clear-photos">Очистить кэш фото</button>
            <button class="btn" id="st-clear-icons">Очистить кэш иконок</button>
          </div>
        </div>
      </div>

      <div class="card wiki-offline-card" id="st-wiki-offline">
        <div class="card-title">Фото Wiki офлайн</div>
        <div class="card-sub">Фотографии квестов и выходов сохраняются в локальный кэш при открытии. Здесь можно заранее загрузить всё, что доступно из базы.</div>
        <div class="header-actions">
          <label><input id="st-wiki-quests" type="checkbox" checked /> Квесты со ссылкой на Wiki</label>
          <label><input id="st-wiki-exits" type="checkbox" checked /> Выходы</label>
          <button type="button" class="btn btn-accent" id="st-wiki-start">Скачать фото</button>
          <button type="button" class="btn" id="st-wiki-stop" hidden>Остановить</button>
        </div>
        <div class="muted" id="st-wiki-results" aria-live="polite"></div>
      </div>

      <div class="card">
        <div class="card-title">Горячие клавиши и управление</div>
        <div class="card-sub" style="margin-bottom:12px">Быстрая навигация и инструменты на тактической карте</div>
        <div class="grid-3" style="gap:8px">
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Оверлей поверх игры</span><span class="badge mono">Alt+M</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Мини-карта поверх игры</span><span class="badge mono">Alt+N</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Переключение вкладок</span><span class="badge mono">Ctrl+1..0</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Быстрый поиск</span><span class="badge mono">Ctrl+K</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Фильтр на странице</span><span class="badge mono">Ctrl+F</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Карта на весь экран</span><span class="badge mono">F11</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Переключение этажей</span><span class="badge mono">1–9</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Центр на игроке</span><span class="badge mono">C</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Линейка (дистанция)</span><span class="badge mono">R</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Тактическая метка</span><span class="badge mono">P / Shift+ЛКМ</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Позиция игрока</span><span class="badge mono">ПКМ по карте</span></div>
          <div class="card-alt" style="display:flex;justify-content:space-between;align-items:center"><span>Масштаб карты</span><span class="badge mono">+ / − / Колесо</span></div>
        </div>
      </div>
    </div>
  `;

  container.querySelectorAll('[data-set-theme]').forEach((btn) => {
    btn.addEventListener('click', () => {
      config.theme = btn.dataset.setTheme;
      applyTheme(config.theme);
      saveConfig();
      renderSettings(container, store);
    });
  });

  container.querySelectorAll('[data-set-prof]').forEach((btn) => {
    btn.addEventListener('click', () => switchProfile(btn.dataset.setProf));
  });

  container.querySelector('#st-topmost')?.addEventListener('change', (e) => {
    config.topMost = e.target.checked;
    saveConfig();
  });

  container.querySelector('#st-autologmap')?.addEventListener('change', (e) => {
    config.autoSwitchMapByLogs = e.target.checked;
    saveConfig();
  });

  container.querySelector('#st-autominimap')?.addEventListener('change', (e) => {
    config.autoMinimapOnRaid = e.target.checked;
    saveConfig();
  });

  invoke('get_integration_status')
    .then((diag) => {
      const box = container.querySelector('#st-diag');
      if (!box || !diag) return;
      box.innerHTML = `
        <span class="badge ${diag.logsFound ? 'badge-good' : 'badge-bad'}" title="${esc(diag.logsPath || 'Не найдена')}">
          ${diag.logsFound ? '✓ Логи EFT найдены' : '✕ Логи EFT не найдены'}
        </span>
        <span class="badge ${diag.screenshotsFound ? 'badge-good' : 'badge-warn'}" title="${esc(diag.screenshotsPath || '')}">
          ${diag.screenshotsFound ? '✓ Папка скриншотов найдена' : '⚠ Папка скриншотов не найдена'}
        </span>
      `;
    })
    .catch(() => {});

  container.querySelector('#st-save-paths')?.addEventListener('click', () => {
    config.screenshotFolder = container.querySelector('#st-ss-folder').value.trim();
    config.logsPath = container.querySelector('#st-logs-folder').value.trim();
    saveConfig();
    showToast('Пути сохранены');
  });

  renderWikiDownloader(container, store);

  const fmtMb = (b) => (b / 1048576).toFixed(1) + ' МБ';
  invoke('get_diagnostics').then((d) => {
    const box = container.querySelector('#st-about');
    if (!box) return;
    const a = d.dataAudit;
    box.innerHTML = `
      <div>Версия: <b>${esc(d.appVersion)}</b> · сборка: <span class="mono">${esc(d.buildTimeUtc)}</span>${d.hasPendingUpdate ? ' · <span class="badge badge-warn">Есть отложенное обновление (apply-update.ps1)</span>' : ''}</div>
      <div>База: ${esc(d.dataMeta?.built || '—')} · заданий: <b>${a?.quests?.total ?? '—'}</b> (PvP+PvE+SPT), без перевода: ${a?.quests?.unlocalizedFallback ?? '—'}</div>
      <div>Иллюстрации заданий: ${a?.assets?.questArt?.coveredLocalOrRemote ?? '—'} / ${a?.assets?.questArt?.totalQuests ?? '—'} · без источника: ${a?.assets?.questArt?.missingBoth ?? '—'}</div>
      <div>Кэш: фото ${d.cache.verifiedPhotos.files} (${fmtMb(d.cache.verifiedPhotos.bytes)}), иллюстрации ${d.cache.questArt.files}, иконки ${d.cache.itemIcons.files}</div>
      <div>Локальных бэкапов: ${d.backupsCount}${d.warnings?.length ? ` · предупреждений загрузки: ${d.warnings.length}` : ''}</div>`;
  }).catch(() => {});

  const clearCache = async (scope) => {
    if (scope === 'photos' && store.wikiPhotoJob?.run) {
      showToast('Сначала остановите загрузку фотографий.');
      return;
    }
    try {
      const r = await invoke('clear_media_cache', { scope });
      showToast(`Удалено файлов: ${r.removedFiles}`);
      renderSettings(container, store);
    } catch (e) { showToast('Ошибка: ' + e); }
  };
  container.querySelector('#st-clear-photos')?.addEventListener('click', () => clearCache('photos'));
  container.querySelector('#st-clear-icons')?.addEventListener('click', () => clearCache('icons'));

  container.querySelector('#st-list-backups')?.addEventListener('click', async () => {
    const list = await invoke('list_backups').catch(() => []);
    showModal({
      title: 'Локальные резервные копии',
      bodyHtml: list.length
        ? `<div style="display:flex;flex-direction:column;gap:6px;max-height:340px;overflow:auto">${list.map((b) => `<div class="card-alt" style="display:flex;justify-content:space-between;align-items:center;gap:8px"><div style="min-width:0"><div class="mono" style="font-size:11.5px;overflow:hidden;text-overflow:ellipsis">${esc(b.fileName)}</div><div class="muted" style="font-size:11px">${esc(b.modifiedUtc)}</div></div><button class="btn btn-sm" data-restore="${esc(b.path)}">Восстановить</button></div>`).join('')}</div>`
        : '<div class="muted">Копий пока нет</div>',
      onMount: (root) => root.querySelectorAll('[data-restore]').forEach((b) => b.addEventListener('click', () => { closeModal(); previewAndImport(b.dataset.restore); })),
    });
  });

  container.querySelector('#st-import-backup')?.addEventListener('click', () => {
    showModal({
      title: 'Импорт бэкапа',
      bodyHtml: `<div class="muted" style="font-size:12px;margin-bottom:8px">Полный путь к файлу <code>.openraid.json</code>:</div><input type="text" id="st-bk-path" class="input" style="width:100%" />`,
      footerHtml: `<button class="btn" id="st-bk-cancel">Отмена</button><button class="btn btn-accent" id="st-bk-ok">Просмотр</button>`,
      onMount: (root) => {
        root.querySelector('#st-bk-cancel')?.addEventListener('click', closeModal);
        root.querySelector('#st-bk-ok')?.addEventListener('click', () => {
          const p = root.querySelector('#st-bk-path').value.trim().replace(/^"|"$/g, '');
          if (p) { closeModal(); previewAndImport(p); }
        });
      },
    });
  });

  async function previewAndImport(path) {
    let pv;
    try { pv = await invoke('preview_backup', { path }); } catch (e) { showToast('Ошибка: ' + e); return; }
    const rows = Object.entries(pv.profiles).map(([m, s]) => `<tr><td><b>${m.toUpperCase()}</b></td><td>ур. ${s.level}</td><td>активных ${s.activeQuests}</td><td>выполнено ${s.completedQuests}</td><td>меток ${s.customPins}</td><td>планов ${s.raidPlans}</td></tr>`).join('');
    showModal({
      title: 'Предпросмотр архива',
      bodyHtml: `<div class="muted" style="font-size:12px;margin-bottom:8px">Формат v${pv.version} · приложение ${esc(pv.appVersion)} · ${esc(pv.exportedUtc)}</div><table style="width:100%;font-size:12px">${rows}</table>${pv.warnings.map((w) => `<div class="badge badge-warn" style="margin-top:6px">${esc(w)}</div>`).join('')}<p class="muted" style="margin-top:10px">Перед восстановлением будет автоматически создана резервная копия текущего прогресса.</p>`,
      footerHtml: `<button class="btn" id="st-pv-cancel">Отмена</button><button class="btn btn-accent" id="st-pv-ok">Восстановить</button>`,
      onMount: (root) => {
        root.querySelector('#st-pv-cancel')?.addEventListener('click', closeModal);
        root.querySelector('#st-pv-ok')?.addEventListener('click', async () => {
          closeModal();
          try {
            const boot = await invoke('import_backup', { path });
            store.config = boot.config; store.state = boot.state; store.raidPrep = boot.raidPrep;
            applyTheme(store.config.theme);
            updateSidebarFooter();
            showToast('Прогресс восстановлен');
            navigate('settings');
          } catch (e) { showToast('Ошибка импорта: ' + e); }
        });
      },
    });
  }

  container.querySelector('#st-export-backup')?.addEventListener('click', async () => {
    try {
      const path = await invoke('export_backup', { destPath: '' });
      showToast('Бэкап сохранён: ' + path);
    } catch (e) {
      showToast('Ошибка: ' + e);
    }
  });

  container.querySelector('#st-reset-prof')?.addEventListener('click', () => {
    showModal({
      title: 'Сброс прогресса',
      bodyHtml: `<p>Вы действительно хотите сбросить весь прогресс профиля <strong>${esc(config.activeProfile.toUpperCase())}</strong>? Это действие нельзя отменить.</p>`,
      footerHtml: `<button class="btn" id="st-reset-cancel">Отмена</button><button class="btn btn-bad" id="st-reset-confirm">Сбросить</button>`,
      onMount: (root) => {
        root.querySelector('#st-reset-cancel')?.addEventListener('click', closeModal);
        root.querySelector('#st-reset-confirm')?.addEventListener('click', async () => {
          closeModal();
          try {
            store.state = await invoke('reset_profile');
            updateSidebarFooter();
            showToast('Профиль сброшен');
            navigate('settings');
          } catch (e) {
            showToast('Ошибка: ' + e);
          }
        });
      },
    });
  });

  container.querySelector('#st-import-spt')?.addEventListener('click', () => {
    showModal({
      title: 'Импорт профиля SPT (JSON)',
      bodyHtml: `
        <div class="muted" style="font-size:12px;margin-bottom:8px">Укажите полный путь к файлу профиля SPT (например, <code>user/profiles/*.json</code>):</div>
        <input type="text" id="st-spt-path" class="input" placeholder="C:\\SPT\\user\\profiles\\profile.json" style="width:100%" />
      `,
      footerHtml: `<button class="btn" id="st-spt-cancel">Отмена</button><button class="btn btn-accent" id="st-spt-ok">Импортировать</button>`,
      onMount: (root) => {
        const inp = root.querySelector('#st-spt-path');
        setTimeout(() => inp?.focus(), 10);
        root.querySelector('#st-spt-cancel')?.addEventListener('click', closeModal);
        root.querySelector('#st-spt-ok')?.addEventListener('click', async () => {
          const path = inp?.value.trim();
          if (!path) return;
          closeModal();
          try {
            const preview = await invoke('parse_spt_profile', { path });
            const cur = store.state.questState || {};
            const changed = Object.entries(preview.questUpdates || {}).filter(([id, st]) => (cur[id] || 0) !== st);
            const conflicts = changed.filter(([id]) => (cur[id] || 0) !== 0);
            const invCount = Object.keys(preview.inventory || {}).length;
            showModal({
              title: 'Предпросмотр импорта SPT',
              bodyHtml: `
                <div style="display:flex;flex-direction:column;gap:6px;font-size:12.5px">
                  <div>Уровень: <b>${store.state.characterLevel || 0} → ${preview.level || '—'}</b>, фракция: <b>${esc(preview.faction || '—')}</b></div>
                  <div>Квестов в профиле: <b>${preview.totalQuestsFound}</b>, изменится статусов: <b>${changed.length}</b></div>
                  <div>Из них перезапишут вашу ручную отметку: <b style="color:var(--warn)">${conflicts.length}</b></div>
                  <div>Торговцев: <b>${Object.keys(preview.traderLoyalty || {}).length}</b>, предметов инвентаря: <b>${invCount}</b> (заменит инвентарь режима ${esc((config.activeProfile || 'spt').toUpperCase())})</div>
                  <label class="toggle-row"><span>Не трогать квесты с ручной отметкой</span><input type="checkbox" id="spt-keep-manual" checked /></label>
                  <div class="muted">Перед применением создаётся резервная копия.</div>
                </div>`,
              footerHtml: `<button class="btn" id="spt-pv-cancel">Отмена</button><button class="btn btn-accent" id="spt-pv-ok">Применить</button>`,
              onMount: (r2) => {
                r2.querySelector('#spt-pv-cancel')?.addEventListener('click', closeModal);
                r2.querySelector('#spt-pv-ok')?.addEventListener('click', async () => {
                  const keep = r2.querySelector('#spt-keep-manual')?.checked;
                  closeModal();
                  try {
                    await invoke('create_local_backup', { reason: 'before-spt-import' });
                    if (preview.level) store.state.characterLevel = preview.level;
                    if (preview.faction) store.state.characterFaction = preview.faction;
                    for (const [id, st] of changed) {
                      if (keep && (cur[id] || 0) !== 0) continue;
                      store.state.questState[id] = st;
                    }
                    Object.assign(store.state.traderLoyalty, preview.traderLoyalty);
                    Object.assign(store.state.traderStanding, preview.traderStanding);
                    const mode = config.activeProfile || 'spt';
                    store.raidPrep.inventoryByMode[mode] = preview.inventory || {};
                    await invoke('save_state', { state: store.state, force: false });
                    await invoke('save_raid_prep', { raidPrep: store.raidPrep });
                    updateSidebarFooter();
                    showToast(`Импортирован профиль SPT (Ур. ${preview.level})`);
                  } catch (e2) {
                    showToast('Ошибка импорта: ' + e2);
                  }
                });
              },
            });
          } catch (e) {
            showToast('Ошибка импорта: ' + e);
          }
        });
      },
    });
  });
}
