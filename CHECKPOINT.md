# Чекпоунт — OpenRaid × Raid OS

Зафиксировано на момент, когда все слои Raid OS подключены и smoke-тест зелёный.
Дата фиксации: 2026-12-07 (Asia/Novosibirsk).

## Статус: всё подключено, smoke 17/17 PASS, адаптер актуален

### Слой 0 — `ui/js/raidos/display.js` → `mapDisplayName(data, key)`
Приоритет: `data.mapNames` (прямой ключ → нормализованный ключ) → `MAP_NAMES_RU` → сырой ключ.
Замены `data.mapNames?.[X] || X` → `mapDisplayName(data, X)` выполнены везде:
- agent-4: 15 сайтов в `pages/prep.js`, `pages/overview.js`, `app.js`, `quick-search.js`, `wiki-offline.js`, `pages/squad.js`, `pages/quests.js` (фильтр по картам).
- lead: 6 сайтов в `maps.js` (`mapKey` ×3 через replace_all, `mk`, `sel.targetMapKey`, `tr.targetMapKey`).
- Проверка grep: `data.mapNames?.[` нигде в `ui/js` не осталось.

### Слой 1 — `pages/bosses.js` ← `bossroster.js`
- Индекс `nameToKey` из `BOSS_NAMES`+`BOSS_ALIASES` (ru/en → ключ ростера); канонические ru-имена.
- Гуны объединяются в одну карточку «Кочевники» (`GOON_GROUP`, `goons.jpg`, объединение карт).
- Оверлей из `BOSSES_PER_MAP`: боссы, отсутствующие в TSV, получают карточки-заглушки (бейджи «HP —»/«Шанс —»).
- Scourge-баннер при `isScourgeOpen()`: дата открытия 26.10.2026 07:00 UTC + ссылка `SCOURGE_VIDEO_URL`.
- Чипы карт и фильтр показывают имена через `mapDisplayName`; поиск по ru+en.

### Слой 2 — `pages/quests.js` ← `storyquests.js`
- Чип «Сюжетные» (`localFilter.storyOnly`) + сброс в «Сбросить фильтры».
- Сортировка по линиям 1–10 (`STORY_QUEST_LINES.order`), затем порядок звеньев внутри линии.
- Бейдж на карточке: «Сюжет: <имя линии>» через `getStoryQuestLine(line.id)`, тултип с номером линии.

### Квест-фото (agent-3)
- `ui/api.js`: `renderPhotoGallery(box, { label, title, fetchPhotos, limit = 6, fallback })`, `renderQuestPhotos(box, questId, title, limit = 24)` → `invoke('get_quest_guide_photos', …, forceRefresh)`.
- `src-tauri/src/quest_guide.rs`: `parse_quest_guide_bundle`, `load_quest_guide_bundle`, `quest_guide_bundle()` (лениво из `{data_dir}/quest_guide.json`), `guide_photo_candidates`, `GUIDE_SOURCE_NAME` + unit-тесты.
- `src-tauri/src/lib.rs`: `mod quest_guide`, `async fn get_quest_guide_photos` (зарегистрирована), тест `quest_guide_command_resolves_bundle_leniently`.
- Подключение: `quests.js` (`renderQuestPhotos(photoBox, q.id, q.name)`), `maps.js` (рендер галереи/квест-фото).
- `data/quest_guide.json` отсутствует → lenient/фолбэк, smoke проходит.

### Маркеры/текстуры (agent-2)
- `ui/maps.js`: `collectMarkers`, `drawMarkerIcon` (PNG-ветка + векторный фолбэк), `drawMap`.

## Rust / тулчейн
- GNU-тулчейн `stable-x86_64-pc-windows-gnu` (обход проблемы сборки на Кириллическом пути).
- `RUSTUP_HOME` → `C:\Users\vlad-\Documents\smoke\.rustup` (ASCII).
- `CARGO_HOME` → `tools/map-smoke/.cargo-home`.
- `CARGO_TARGET_DIR` → `C:\Users\vlad-\Documents\smoke\target`.
- Адаптер `openraid-map-smoke.exe` пересобран: `Finished dev profile in 1.50s` (exit 0, up-to-date — Rust-модули адаптера не менялись agent-3/4).
- Адаптер (`tools/map-smoke/src/main.rs`) — stdio: `bootstrap` + `findNavPath` + `orderRoutePoints`; модули `data_loader/models/media/wiki_media/route` из `src-tauri`. `quest_guide` не подключён (квест-фото падают обратно Gracefully).

## Проверка
- **Smoke `tools/map-smoke/browser.mjs`: 17/17 PASS** (desktop / mobile 390×844 / mapped / ally / live ally / readiness ×3 / plan ×5) — exit 0 на интегрированном состоянии со свежим адаптером.
- **agent-4 node-проверка: 21/21** — функциональные проверки модулей + импорт всех 9 изменённых файлов с DOM-стабами.

## Агенты
- `agent-1` (RE raidos map chunks) — inactive, работа завершена.
- `agent-2` (маркеры/текстуры → maps.js, GNU-сборка) — inactive, работа завершена.
- `agent-3` (questGuidePhotos → api.js + Rust) — running, stalled на доставке финального отчёта; работа верифицирована лидом (grep + smoke).
- `agent-4` (mapIds/bossRoster/storyQuestIndex + проводка потребителей) — finished, отчёт доставлен (слои 0/1/2, 21/21).

## Остатки
Критичных остатков нет. Все слои подключены, smoke зелёный. `agent-3` не доставил отчёт (stalled), но его работа подтверждена grep-ом и smoke-тестом.
