# Проверка карты без WebView2

Этот dev-only стенд запускает настоящий HTML/CSS/JS OpenRaid в Chromium.
Rust-адаптер использует те же исходники загрузчика данных и маршрутизатора,
что и Tauri. Системные вызовы Tauri, сохранение пользовательского профиля,
локальные файлы игры и внешние изображения в этом тесте не используются.

Из корня проекта в Bash:

```bash
export OPENRAID_DATA_DIR="$PWD/data"
cargo test --locked --manifest-path tools/map-smoke/Cargo.toml
cargo build --locked --manifest-path tools/map-smoke/Cargo.toml
npm --prefix tools/map-smoke install --no-package-lock --no-save playwright
npx --prefix tools/map-smoke playwright install chromium
node tools/map-smoke/browser.mjs
```

Можно задать `CHROMIUM_PATH` (путь к установленному Chromium), `OPENRAID_MAP_SMOKE_BIN`
(если Rust собран с внешним `CARGO_TARGET_DIR`). В PowerShell используйте
`$env:OPENRAID_DATA_DIR = "$PWD/data"` вместо `export`. Полная интеграционная
проверка Windows по-прежнему требует `cargo test --locked` в `src-tauri`
и запуска сборки с WebView2.

## Сценарий «Следующий рейд»

```bash
node --test tools/map-smoke/raid-plan.test.mjs
node tools/map-smoke/browser.mjs
OPENRAID_NAV_ONLY=1 node tools/map-smoke/browser.mjs
```

Браузерный сценарий прогоняет Обзор, Подготовку и Карту на пяти размерах
окна. Он проверяет общий чек-лист, переключение карты/выхода, сохранение
через тестовый мост при перезагрузке интерфейса и разделение профилей.
`OPENRAID_NAV_ONLY=1` отдельно проверяет открытие остальных основных экранов.
Для внутренних снимков в тестах можно задать каталог `OPENRAID_VISUAL_DIR`.

## Сбор рейда и быстрые карточки

```bash
node --test tools/map-smoke/raid-plan.test.mjs tools/map-smoke/raid-cargo.test.mjs
OPENRAID_CARGO_ONLY=1 node tools/map-smoke/browser.mjs
```

Этот сценарий проверяет «Взять / Найти / Сдать» на четырёх размерах,
поиск по клавиатуре и касанием, переход из карточки в квест и каталог,
источник цены и возврат фокуса к карте. Цены для браузерного теста заданы
заранее; текущие цены в игре и внешнюю сеть тест не проверяет.

Проверку компиляции и тесты самого Tauri на Windows можно отдельно
запустить вручную через GitHub Actions → **Windows QA** → **Run workflow**.
Этот сценарий не стартует при коммитах и не запускает игру или интерфейс .exe.

## Снимки Wiki и локальный кэш

```bash
node --test tools/map-smoke/wiki-offline.test.mjs
OPENRAID_WIKI_ONLY=1 node tools/map-smoke/browser.mjs
```

Стенд проверяет галерею квеста, открытие большого снимка, сохранение
работающей картинки после отказа, резервный фрагмент карты выхода и
приостановку очереди при лимите Wiki. Можно подставить локальные реальные
WebP через `OPENRAID_WIKI_TEST_QUEST_IMAGE` и `OPENRAID_WIKI_TEST_EXIT_IMAGE`.
Для проверки парсера на локальной копии HTML используются
`OPENRAID_WIKI_HTML` (Oil Run или Background Check, пять снимков) и
`OPENRAID_WIKI_EXIT_HTML` (русская страница Таможни).

## Подбор целей, отряд и метки союзника

```bash
node --test tools/map-smoke/*.test.mjs
OPENRAID_READINESS_ONLY=1 node tools/map-smoke/browser.mjs
OPENRAID_MAPPED_ONLY=1 node tools/map-smoke/browser.mjs
OPENRAID_ALLY_ONLY=1 node tools/map-smoke/browser.mjs
OPENRAID_LIVE_ONLY=1 node tools/map-smoke/browser.mjs
node tools/map-smoke/squad-browser.mjs
```

Экраны запускаются в Chromium, не в игре; часть команд Tauri подменена.
Проходы сверены с двумя слоями Таможни, не пройдены в игре. См.
[разметку и ограничения](OUTDOOR-NAVIGATION.md).

### Ручная приёмка Windows/WebView2

1. Собрать новую версию. Открыть «Обзор» и проверить активную цель с ключом:
   сначала «нет данных», затем вручную выставить 0 и 1 в схроне. После
   перезапуска количество должно сохраниться отдельно для PvP и PvE.
2. Выбрать Таможню. Поставить старт на дороге восточнее Главного моста;
   целевой выход «Перекрёсток». На спутниковом слое искать сплошную линию на
   размеченном проходе и пунктир на последней привязке к выходу.
3. На другом OpenRaid в том же режиме скопировать код из «Отряд», вставить
   и сравнить. «Открыть мой план» не должен отмечать чужие задания выполненными
   или активными. Неподходящий режим должен отклоняться.
4. На полной карте поставить метку через «Союзник»; проверить отдельное
   окно мини-карты и обратное обновление при удалении. Вставить код от друга
   на той же карте, проверить смену слоя и исчезновение через пять минут.
   Этот сценарий проверяет запасной офлайн-режим. Для автоматического
   обмена запустить [relay](../position-relay/README.md), открыть одну карту
   и режим на двух ПК и принять одно приглашение. Сделать обычный
   скриншот в игре и проверить обновление у друга без отправки нового кода.
   Передача прекращается при выходе из комнаты и смене профиля.
5. Регрессия предыдущего патча: скачать по одному фото квеста и выхода,
   закрыть приложение, отключить интернет, запустить снова, открыть оба фото.
