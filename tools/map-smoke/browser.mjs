import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createReadStream } from 'node:fs';
import { mkdir, stat } from 'node:fs/promises';
import { createServer } from 'node:http';
import { createRequire } from 'node:module';
import { dirname, extname, resolve, sep } from 'node:path';
import { createInterface } from 'node:readline';
import { fileURLToPath } from 'node:url';
import { createPositionRelay } from '../position-relay/server.mjs';

const { chromium } = createRequire(import.meta.url)('playwright');
const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const bin = process.env.OPENRAID_MAP_SMOKE_BIN || resolve(root, 'tools/map-smoke/target/debug/openraid-map-smoke' + (process.platform === 'win32' ? '.exe' : ''));
const adapter = spawn(bin, [], { env: { ...process.env, OPENRAID_DATA_DIR: resolve(root, 'data') }, stdio: ['pipe', 'pipe', 'inherit'] });
const lines = createInterface({ input: adapter.stdout })[Symbol.asyncIterator]();
let queue = Promise.resolve();
async function call(line) {
  const request = queue.then(async () => {
    adapter.stdin.write(line + '\n');
    const result = await lines.next();
    assert(!result.done, 'Rust adapter stopped unexpectedly');
    const value = JSON.parse(result.value);
    assert(!value.error, value.error);
    return value;
  });
  queue = request.catch(() => {});
  return request;
}
const mime = { '.js': 'text/javascript', '.html': 'text/html; charset=utf-8', '.css': 'text/css', '.png': 'image/png', '.jpg': 'image/jpeg', '.webp': 'image/webp' };
const server = createServer(async (req, res) => {
  const p = new URL(req.url, 'http://localhost').pathname;
  const isAsset = p.startsWith('/data/');
  const dir = resolve(root, isAsset ? 'data' : 'ui');
  const file = resolve(dir, '.' + (isAsset ? p.slice(5) : p === '/' ? '/index.html' : p));
  if (!file.startsWith(dir + sep) || !(await stat(file).catch(() => null))?.isFile()) {
    res.writeHead(404).end();
    return;
  }
  res.setHeader('content-type', mime[extname(file)] || 'application/octet-stream');
  createReadStream(file).pipe(res);
});
server.listen(0, '127.0.0.1');
await once(server, 'listening');
const origin = 'http://127.0.0.1:' + server.address().port;
const quest = '59c124d686f774189b3c843f';
const watchQuest = '5936da9e86f7742d65037edf';
const fuelQuest = '675c1ec7a46173572a0bf20a';
const watch = '5937fd0086f7742bf33fc198';
const marker = '5991b51486f77447b112d44f';
const errors = [];
let browser;
let blockNext = false;
let blocked = null;
const routeCalls = [];
const wait = async (fn, description) => {
  for (let i = 0; i < 80; i++) {
    if (await fn()) return;
    await new Promise((resolve) => setTimeout(resolve, 50));
  }
  throw new Error(description);
};

async function pageAt(viewport, mobile = false, initialView = 'maps') {
  const context = await browser.newContext({ viewport, hasTouch: mobile, isMobile: mobile, deviceScaleFactor: mobile ? 3 : 1 });
  await context.route('http://openraid.localhost/**', async (r) => {
    const path = new URL(r.request().url()).pathname;
    if (initialView === 'wiki' && ['/photo_cache/quest-test.img', '/photo_cache/exit-test.img'].includes(path)) {
      const file = path.includes('quest') ? process.env.OPENRAID_WIKI_TEST_QUEST_IMAGE : process.env.OPENRAID_WIKI_TEST_EXIT_IMAGE;
      if (file) await r.fulfill({ path: file, contentType: 'image/webp' });
      else await r.fulfill({ response: await r.fetch({ url: origin + '/data/img/maps/customs.jpg' }) });
    } else if (path.startsWith('/data/')) {
      const result = await r.fetch({ url: origin + path });
      await r.fulfill({ response: result });
    } else await r.fulfill({ status: 404, body: 'Test does not contact remote asset sources' });
  });
  const boot = await call('bootstrap');
  if (initialView === 'cargo') {
    boot.state.questState[watchQuest] = 1;
    boot.state.questState[fuelQuest] = 1;
    const updated = '2026-12-01T10:00:00Z';
    boot.fleaRegular = { fetchedUtc: updated, items: { [marker]: { last: 126000, average: 101000, width: 1, height: 1, updated } } };
    boot.fleaPve = { fetchedUtc: updated, items: { [marker]: { last: 28000, average: 24000, width: 1, height: 1, updated } } };
  }
  if (initialView === 'mapped') boot.state.player.customs = { x: 111, z: -108 };
  const profiles = new Map([['pvp', { state: boot.state, raidPrep: boot.raidPrep }]]);
  const nativeStubs = (cmd, args) => {
    if (initialView === 'wiki' && cmd === 'get_extract_photos') {
      return args.forceRefresh
        ? { status: 'ok', sourceUrl: 'https://escapefromtarkov.fandom.com/ru/wiki/Таможня',
            photos: [{ url: 'http://openraid.localhost/photo_cache/exit-test.img', caption: 'Старая заправка' }] }
        : { status: 'forbidden', reason: 'Источник не ответил (HTTP 403).', photos: [] };
    }
    if (initialView === 'wiki' && cmd === 'get_quest_photos') {
      return {
        status: args.questId === quest ? 'ok' : 'rate_limit',
        sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Oil_Run',
        reason: args.questId !== quest ? 'Wiki просит снизить частоту (HTTP 429).'
          : args.forceRefresh ? 'Не удалось обновить. Показаны сохранённые фотографии.' : '',
        photos: args.questId === quest ? [
          { url: 'http://openraid.localhost/photo_cache/quest-test.img', caption: 'Карта цистерн' },
          { url: 'http://openraid.localhost/photo_cache/missing-test.img', caption: 'Недоступный снимок' },
        ] : [],
      };
    }
    if (cmd === 'save_raid_prep') {
      boot.raidPrep = args.raidPrep;
      profiles.set(boot.config.activeProfile, { state: boot.state, raidPrep: boot.raidPrep });
    }
    if (cmd === 'save_config') boot.config = args.config;
    if (cmd === 'save_state') boot.state = args.state;
    if (cmd === 'sync_logs') return { updatedQuests: [] };
    if (cmd === 'switch_profile') {
      const mode = args.profile;
      profiles.set(boot.config.activeProfile, { state: boot.state, raidPrep: boot.raidPrep });
      boot.config.activeProfile = mode;
      const profile = profiles.get(mode) || {
        state: { ...boot.state, questState: {}, objectiveState: {}, selectedRouteQuests: [] },
        raidPrep: { ...boot.raidPrep, mode, selectedMap: 'customs', selectedExtract: '', selectedQuests: [], excludedQuests: [], preparedKeys: [] },
      };
      Object.assign(boot, profile);
      return profile;
    }
    return null;
  };
  await context.exposeBinding('__openRaidTestInvoke', async (_, cmd, args) => {
    if (cmd === 'get_bootstrap') return boot;
    if (cmd === 'find_nav_path') {
      routeCalls.push(args);
      if (blockNext) {
        blockNext = false;
        await new Promise((resolve) => { blocked = resolve; });
      }
    }
    if (['order_route_points', 'find_nav_path'].includes(cmd)) return call(JSON.stringify({ cmd, args }));
    return nativeStubs(cmd, args);
  });
  await context.addInitScript(() => {
    const handlers = new Map();
    window.__openRaidTestEvent = (name, payload) => handlers.get(name)?.forEach((fn) => fn({ payload }));
    window.__TAURI__ = { core: { invoke: window.__openRaidTestInvoke }, event: { listen: async (name, fn) => {
      if (!handlers.has(name)) handlers.set(name, new Set());
      handlers.get(name).add(fn);
      return () => handlers.get(name).delete(fn);
    } } };
  });
  const page = await context.newPage();
  page.on('pageerror', (err) => errors.push(err.message));
  await page.goto(origin);
  await page.locator('#ov-plan-map').waitFor();
  if (initialView === 'maps' || initialView === 'mapped') {
    await page.locator('[data-key="maps"]').click();
    await page.locator('#mp-image-status').waitFor({ state: 'hidden' });
  }
  return { page, context };
}

function noHorizontalOverflow(page) {
  return page.evaluate(() => {
    const scroller = document.querySelector('.page-scroll');
    return document.documentElement.scrollWidth <= window.innerWidth &&
      (!scroller || scroller.scrollWidth <= scroller.clientWidth + 1);
  });
}

async function capture(page, name) {
  const dir = process.env.OPENRAID_VISUAL_DIR;
  if (!dir) return;
  await mkdir(dir, { recursive: true });
  await page.screenshot({ path: resolve(dir, name + '.png'), animations: 'disabled' });
}

async function exercisePlan(viewport, mobile, { full = false } = {}) {
  const { page, context } = await pageAt(viewport, mobile, 'overview');
  const mode = mobile ? 'tap' : 'click';
  const press = async (target) => page.locator(target)[mode]();
  const nextRaid = page.locator('.next-raid');
  const mapPicker = page.locator('#ov-plan-map');
  const q = page.locator(`[data-ov-plan-quest="${quest}"]`);
  assert.equal(await mapPicker.inputValue(), 'customs');
  assert.equal(await q.isChecked(), true);
  assert.match(await nextRaid.innerText(), /×4/);
  assert.match(await nextRaid.innerText(), /Наличие неизвестно/);
  assert.equal(await noHorizontalOverflow(page), true, 'Overview horizontal overflow at ' + viewport.width);
  if (full || viewport.width === 390 || viewport.width === 820 || viewport.width === 320) await capture(page, `overview-${viewport.width}`);

  await press('#ov-plan-none');
  assert.equal(await q.isChecked(), false);
  assert.equal(await page.locator('[data-ov-plan-prepared]').count(), 0);
  await press('#ov-plan-all');
  assert.equal(await q.isChecked(), true);
  await page.locator('#ov-plan-exit').selectOption({ label: 'В-Экс у общаг (pmc)' });
  assert.match(await nextRaid.innerText(), /20 000 ₽/);
  await page.locator('[data-ov-plan-prepared]').check();

  await press('#ov-open-prep');
  assert.equal(await page.locator('#pr-map').inputValue(), 'customs');
  assert.match(await page.locator('#pr-extract option:checked').innerText(), /В-Экс/);
  assert.equal(await page.locator('[data-prep-chk]').isChecked(), true);
  assert.match(await page.locator('#pr-body').innerText(), /[?]\/4/);
  assert.equal(await noHorizontalOverflow(page), true, 'Prep horizontal overflow at ' + viewport.width);
  assert((await page.locator('#sidebar').boundingBox()).y >= 0, 'Main navigation is clipped in Prep at ' + viewport.width);
  if (full || viewport.width === 390 || viewport.width === 820 || viewport.width === 320) {
    await page.locator('.page-scroll').evaluate((el) => { el.scrollTop = 0; });
    await capture(page, `prep-${viewport.width}`);
  };
  await press('[data-ptab="inventory"]');
  assert.match(await page.locator('#pr-body').innerText(), /Нужно: 4/);
  assert.equal(await noHorizontalOverflow(page), true, 'Inventory horizontal overflow at ' + viewport.width);
  await press('[data-ptab="quests"]');
  assert.equal(await page.locator(`[data-toggle-pq="${quest}"]`).isChecked(), true);
  assert.equal(await noHorizontalOverflow(page), true, 'Quest list horizontal overflow at ' + viewport.width);

  await press('#pr-open-map');
  await wait(() => page.locator('[data-route-stop-idx]').count().then((n) => n === 4), 'Selected route did not open itself');
  assert.match(await page.locator('#mp-route-extract option:checked').innerText(), /В-Экс/);
  assert.equal(await page.locator('#mp-back-plan').isVisible(), true);
  if (full || viewport.width === 390 || viewport.width === 820 || viewport.width === 320) await capture(page, `map-${viewport.width}`);

  await press('[data-rtab="bring"]');
  assert.equal(await page.locator('[data-map-prepared]').isChecked(), true);
  await page.locator('[data-map-prepared]').uncheck();
  await press('[data-rtab="route"]');
  await page.locator('#mp-route-extract').selectOption({ label: 'КПП RUAF (scav)' });
  await press('#mp-back-plan');
  assert.equal(await page.locator('[data-ov-plan-prepared]').isChecked(), false);
  assert.equal(await page.locator('#ov-plan-exit option:checked').innerText(), 'КПП RUAF (scav)');

  if (full) {
    await press('#ov-open-hero-map');
    await wait(() => page.locator('[data-route-stop-idx]').count().then((n) => n === 4), 'Direct overview link did not open the plan');
    await press('#mp-back-plan');
    await page.reload();
    await q.waitFor();
    assert.equal(await q.isChecked(), true, 'Plan choices lost after UI reload');
    assert.equal(await page.locator('#ov-plan-exit option:checked').innerText(), 'КПП RUAF (scav)');
    await mapPicker.selectOption('woods');
    assert.equal(await page.locator('#ov-plan-exit').inputValue(), '');
    assert.match(await nextRaid.innerText(), /нет активных заданий/);
    await capture(page, 'overview-empty-woods');
    await mapPicker.selectOption('customs');
    assert.equal(await q.isChecked(), true);
    await press('[data-sb-prof="pve"]');
    await wait(() => page.locator('#status-profile').innerText().then((name) => name === 'PVE'), 'Profile did not change');
    assert.equal(await q.count(), 0);
    assert.equal(await page.locator('[data-ov-plan-prepared]').count(), 0);
    await press('[data-sb-prof="pvp"]');
    await wait(() => q.isChecked(), 'PvP plan not restored');
    await press(`[data-ov-quest-info="${quest}"]`);
    assert.match(await page.locator('#page-container').innerText(), /Нефтянка/);
  }

  console.log(`PASS plan ${viewport.width}×${viewport.height}: overview ↔ prep ↔ map, route, exit and shared checklist${full ? '; reload, map change and profile isolation' : ''}`);
  await context.close();
}

async function exerciseCargo(viewport, mobile) {
  const { page, context } = await pageAt(viewport, mobile, 'cargo');
  const press = async (target) => {
    const locator = typeof target === 'string' ? page.locator(target) : target;
    return mobile ? locator.tap() : locator.click();
  };
  const button = (stage) => `[data-cargo-stage="${stage}"]`;
  const watchLink = `[data-cargo-item="${watch}"]`;
  const markerLink = `[data-cargo-item="${marker}"]`;
  const isDesktop = viewport.width >= 1024;
  const dialog = page.getByRole('dialog');

  await press(button('find'));
  assert.equal(await page.locator(watchLink).count(), 1);
  assert.match(await page.locator('.cargo-objectives').innerText(), /Найти Бронзовые часы/);
  assert.equal(await page.locator('.cargo-objectives').innerText().then((text) => text.includes('Передать найденный предмет')), false);
  await press(watchLink);
  assert.match(await dialog.innerText(), /Бронзовые часы/);
  assert.match(await dialog.innerText(), /Стоит оставить/);
  await press('#modal-close-btn');
  assert.equal(await dialog.count(), 0);
  assert.equal(await page.locator(button('find')).getAttribute('aria-pressed'), 'true');
  await press(button('handover'));
  assert.match(await page.locator('.cargo-objectives').innerText(), /Передать найденный предмет/);
  assert.match(await page.locator('.cargo-objectives').innerText(), /Бронзовые часы на цепочке/);
  assert.match(await page.locator('.cargo-objectives').innerText(), /Требуется найденное в рейде \(FiR\)/);
  assert.equal(await page.locator(watchLink).count(), 1);
  assert.equal(await page.locator('[data-ov-plan-prepared]').count(), 0);
  assert.equal(await noHorizontalOverflow(page), true);
  await capture(page, `cargo-handover-${viewport.width}`);

  await press('#ov-open-prep');
  assert.equal(await page.locator(button('handover')).getAttribute('aria-pressed'), 'true');
  assert.match(await page.locator('#pr-body').innerText(), /Передать найденный предмет/);
  await press(button('carry'));
  assert.equal(await page.locator(markerLink).count(), 1);
  await press(markerLink);
  assert.match(await dialog.innerText(), /Маркер MS2000/);
  assert.equal((await dialog.locator('[data-qi-price]').innerText()).replace(/\s/g, ''), '126000₽');
  assert.match(await dialog.innerText(), /Барахолка · последняя цена/);
  await press('#modal-close-btn');
  assert.equal(await noHorizontalOverflow(page), true);

  await press('#pr-open-map');
  await wait(() => page.locator('[data-route-stop-idx]').count().then((n) => n >= 4), 'The route did not load the active quests');
  await press('[data-rtab="bring"]');
  await press(button('find'));
  assert.match(await page.locator('#mp-right-body').innerText(), /Бронзовые часы/);
  await press('#mp-item-search');
  assert.equal(await dialog.count(), 1);
  await page.locator('#cmd-palette-input').fill('нет-такого-предмета-os-123');
  assert.match(await dialog.innerText(), /Ничего не найдено/);
  await page.locator('#cmd-palette-input').fill('MS2000');
  if (isDesktop) {
    await page.locator('#cmd-palette-input').press('Enter');
  } else {
    await press(page.locator('[data-cmd-idx]').first());
  }
  assert.match(await dialog.innerText(), /Маркер MS2000/);
  assert.equal(await page.locator('#mp-canvas').count(), 1);
  assert.equal(await page.locator('#app').evaluate((el) => el.inert), true);
  const card = await dialog.boundingBox();
  assert(card.x >= 0 && card.x + card.width <= viewport.width + 1 && card.height <= viewport.height);
  await capture(page, `quick-item-${viewport.width}`);
  if (isDesktop) {
    await context.grantPermissions(['clipboard-read', 'clipboard-write']);
    await press('#qi-copy');
    assert.equal(await page.evaluate(() => navigator.clipboard.readText()), 'Маркер MS2000');
    await page.keyboard.press('Escape');
    assert.equal(await dialog.count(), 0);
    assert.equal(await page.evaluate(() => document.activeElement?.id), 'mp-item-search');
    await page.keyboard.press('Control+k');
    await page.locator('#cmd-palette-input').fill('MS2000');
    await page.locator('#cmd-palette-input').press('Enter');
    assert.match(await dialog.innerText(), /Маркер MS2000/);
    await press(dialog.locator(`[data-qi-quest="${quest}"]`));
    assert.match(await page.locator('#page-container').innerText(), /Нефтянка/);
    await press('[data-key="items"]');
    await press('[data-itab="ammo"]');
    await page.keyboard.press('Control+k');
    await page.locator('#cmd-palette-input').fill('MS2000');
    await page.locator('#cmd-palette-input').press('Enter');
    await press('#qi-full');
    assert.match(await page.locator('.detail-pane').innerText(), /Маркер MS2000/);
  } else {
    await press('#modal-close-btn');
    assert.equal(await page.locator('#app').evaluate((el) => el.inert), false);
    assert.equal(await page.locator(button('find')).getAttribute('aria-pressed'), 'true');
  }

  console.log(`PASS cargo ${viewport.width}×${viewport.height}: stages, linked views, quick item, price cache, focus and in-map search`);
  await context.close();
}

async function exerciseWikiMedia(viewport, mobile) {
  const { page, context } = await pageAt(viewport, mobile, 'wiki');
  const press = async (target) => {
    const locator = typeof target === 'string' ? page.locator(target) : target;
    return mobile ? locator.tap() : locator.click();
  };
  await press(`[data-ov-quest-info="${quest}"]`);
  const questGallery = page.locator('#qd-wiki-photos .photo-gallery');
  await questGallery.waitFor();
  await wait(async () => (await questGallery.locator('.photo-tile').count()) === 1 &&
    (await questGallery.locator('.photo-tile img').evaluate((im) => im.naturalWidth)) > 0, 'Quest photo did not load');
  assert.match(await questGallery.innerText(), /Карта цистерн/);
  await press(questGallery.locator('.photo-tile'));
  await wait(() => page.locator('.photo-full .media-frame').getAttribute('data-media-state').then((value) => value === 'ready'), 'Enlarged image failed to open');
  await capture(page, `wiki-quest-${viewport.width}`);
  await press('#modal-close-btn');
  await press(questGallery.locator('[data-photo-retry]'));
  assert.match(await questGallery.innerText(), /Показаны сохранённые фотографии/);

  await press('[data-key="maps"]');
  await page.locator('#mp-image-status').waitFor({ state: 'hidden' });
  if (!(await page.locator('#mp-left-panel').isVisible())) await press('#mp-toggle-left');
  await page.locator('#mp-search').fill('старая заправка');
  await press(page.locator('[data-search-point]').filter({ hasText: 'Старая заправка' }).first());
  const gallery = page.locator('#mp-det-extract-photos .photo-gallery');
  await gallery.locator('.photo-map-preview canvas').waitFor();
  assert.match(await gallery.innerText(), /Место на карте · это не фото/);
  assert.match(await gallery.innerText(), /HTTP 403/);
  await press(gallery.locator('[data-photo-retry]'));
  await gallery.locator('.photo-tile img').waitFor();
  await wait(() => gallery.locator('.photo-tile img').evaluate((im) => im.naturalWidth > 0), 'Exit photo did not recover');
  assert.equal(await gallery.locator('.photo-map-preview').count(), 0);
  await capture(page, `wiki-exit-${viewport.width}`);

  await press('[data-key="settings"]');
  assert.match(await page.locator('#st-wiki-results').innerText(), /В очереди/);
  await page.locator('#st-wiki-exits').uncheck();
  await press('#st-wiki-start');
  await wait(() => page.locator('#st-wiki-results').innerText().then((text) => text.includes('Приостановлено')), 'Bulk download ignored upstream pause');
  assert.match(await page.locator('#st-wiki-results').innerText(), /HTTP 429/);
  assert.equal(await page.locator('#st-wiki-stop').isVisible(), false);
  await capture(page, `wiki-bulk-${viewport.width}`);

  console.log(`PASS Wiki ${viewport.width}×${viewport.height}: quest photo and zoom, cached fallback, blocked exit preview and retry, bulk pause`);
  await context.close();
}

async function smokeNavigation() {
  const cases = [
    ['quests', 'Квесты'], ['kappa', 'Каппа'], ['hideout', 'Убежище'],
    ['items', 'Предметы'], ['bosses', 'Боссы'], ['weapons', 'Оружейник'], ['settings', 'Настройки'],
  ];
  for (const [width, height, touch] of [[1440, 900, false], [390, 844, true]]) {
    const { page, context } = await pageAt({ width, height }, touch, 'overview');
    for (const [key, title] of cases) {
      const nav = page.locator(`[data-key="${key}"]`);
      await (touch ? nav.tap() : nav.click());
      await wait(async () => (await page.locator('.page-title').textContent())?.includes(title), `Could not open ${key}`);
      assert.equal(await nav.evaluate((el) => el.classList.contains('active')), true);
      if (width === 390 || key === 'quests' || key === 'settings') await capture(page, `navigation-${key}-${width}`);
    }
    await context.close();
    console.log(`PASS navigation ${width}×${height}: all seven unchanged primary screens open`);
  }
}

async function exerciseMapRegression() {
  const { page: desktop, context } = await pageAt({ width: 1440, height: 900 });
  const canvas = desktop.locator('#mp-canvas');
  assert((await canvas.boundingBox()).width > 580);
  await desktop.locator('#mp-build-route').click();
  await desktop.locator('#mp-route-start').click();
  await canvas.click();
  const exitSelect = desktop.locator('#mp-route-extract');
  await exitSelect.selectOption({ label: 'В-Экс у общаг (pmc)' });
  await wait(async () => /м/.test(await desktop.locator('#mp-right-body .mono').innerText()), 'No route for start → exit without quests');
  assert.match(await desktop.locator('#mp-right-body').innerText(), /20 000 ₽/);
  assert.match(await desktop.locator('#mp-right-body').innerText(), /Пунктир/);
  assert(routeCalls.some((r) => r.mapKey === 'customs' && r.to.x === 181.08));
  await desktop.locator('[data-floor="f1"]').click();
  assert.equal(await desktop.locator('#mp-route-overview').isVisible(), true);
  await desktop.locator('#mp-route-overview').click();
  assert.equal(await desktop.locator('[data-floor="sat"].active').count(), 1);
  console.log('PASS desktop: map/floor switch; direct start → exit; approximate and exit condition displayed');

  await desktop.locator('[data-rtab="quests"]').click();
  await desktop.locator(`[data-route-q="${quest}"]`).check();
  await desktop.locator('#mp-build-route').click();
  await wait(() => desktop.locator('[data-route-stop-idx]').count().then((n) => n === 4), 'Нефтянка did not produce four stops');
  await desktop.locator('[data-rtab="bring"]').click();
  assert.match(await desktop.locator('#mp-right-body').innerText(), /×4/);
  assert.match(await desktop.locator('#mp-checklist-exit').innerText(), /20 000 ₽/);
  await desktop.locator('[data-rtab="route"]').click();
  await desktop.locator('[data-route-skip="0"]').click();
  await wait(() => desktop.locator('[data-route-stop-idx]').count().then((n) => n === 3), 'Skip did not remove a route stop');
  await desktop.locator('[data-rtab="bring"]').click();
  assert.match(await desktop.locator('#mp-right-body').innerText(), /×3/);
  console.log('PASS desktop: Нефтянка 4 stops; checklist follows excluded objectives and chosen exit');

  await desktop.locator('[data-rtab="route"]').click();
  await exitSelect.selectOption({ label: 'КПП RUAF (pmc)' });
  assert.equal(await exitSelect.locator('option:checked').innerText(), 'КПП RUAF (pmc)');
  const priorCalls = routeCalls.length;
  await exitSelect.selectOption({ label: 'КПП RUAF (scav)' });
  await wait(() => routeCalls.slice(priorCalls).some((r) => r.to.x === -9.44), 'Wrong extraction for duplicate name');
  assert.equal(await exitSelect.locator('option:checked').innerText(), 'КПП RUAF (scav)');
  blockNext = true;
  await desktop.locator('#mp-build-route').click();
  await wait(() => blocked !== null, 'Route did not reach delayed bridge');
  await desktop.locator('#mp-clear-route-top').click();
  blocked();
  blocked = null;
  await desktop.waitForTimeout(300);
  assert.equal(await desktop.locator('[data-route-stop-idx]').count(), 0);
  assert.equal(await exitSelect.inputValue(), '');
  assert.equal(await desktop.locator('#mp-right-body [role="status"]').count(), 0);
  console.log('PASS desktop: same-name exits can be picked separately; late result cannot restore cleared route');

  blockNext = true;
  await desktop.locator('[data-rtab="quests"]').click();
  await desktop.locator(`[data-route-q="${quest}"]`).check();
  await wait(() => blocked !== null, 'No pending route for navigation test');
  await desktop.locator('[data-key="overview"]').click();
  blocked();
  blocked = null;
  await desktop.waitForTimeout(300);
  assert.equal(await desktop.locator('#mp-canvas').count(), 0);
  console.log('PASS desktop: pending route cannot bring the map back after navigating away');

  await desktop.locator('[data-key="maps"]').click();
  await desktop.locator('#mp-build-route').click();
  await wait(() => desktop.locator('[data-route-stop-idx]').count().then((n) => n === 4), 'No starting route for profile isolation');
  await desktop.locator('#status-profile').click();
  await wait(() => desktop.locator('#status-profile').innerText().then((name) => name === 'PVE'), 'Profile did not change');
  assert.equal(await desktop.locator('[data-route-stop-idx]').count(), 0);
  assert.equal(await exitSelect.inputValue(), '');
  console.log('PASS desktop: route and chosen exit do not leak across profiles');
  await context.close();

  const { page: phone, context: mobileContext } = await pageAt({ width: 390, height: 844 }, true);
  assert.equal(await phone.locator('#mp-right-panel').isVisible(), false);
  assert.equal(await phone.locator('#mp-left-panel').isVisible(), false);
  assert((await phone.locator('#mp-canvas').boundingBox()).height > 500);
  await phone.locator('#mp-toggle-left').tap();
  assert.equal(await phone.locator('#mp-left-panel').isVisible(), true);
  await phone.locator('#mp-toggle-right').tap();
  assert.equal(await phone.locator('#mp-left-panel').isVisible(), false);
  assert.equal(await phone.locator('#mp-right-panel').isVisible(), true);
  await phone.locator('#mp-build-route').tap();
  await phone.locator('#mp-route-start').tap();
  assert.equal(await phone.locator('#mp-right-panel').isVisible(), false);
  await phone.locator('#mp-canvas').tap();
  assert.equal(await phone.locator('#mp-right-panel').isVisible(), true);
  assert.equal(await phone.locator('#mp-route-start').innerText(), 'Перенести старт');
  await phone.locator('#mp-toggle-right').tap();
  const cdp = await mobileContext.newCDPSession(phone);
  const c = await phone.locator('#mp-canvas').boundingBox();
  const y = Math.round(c.y + c.height / 2), x = Math.round(c.x + c.width / 2);
  const zoomBefore = parseInt(await phone.locator('#mp-zoom-label').innerText());
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: x - 30, y, id: 1 }, { x: x + 30, y, id: 2 }] });
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x: x - 75, y, id: 1 }, { x: x + 75, y, id: 2 }] });
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  assert(parseInt(await phone.locator('#mp-zoom-label').innerText()) > zoomBefore);
  assert.equal(await phone.evaluate(() => document.documentElement.scrollWidth), 390);
  console.log('PASS mobile 390×844: map is not covered; panel toggles; start tap; two-finger pinch; no page overflow');
  if (process.env.OPENRAID_SMOKE_SCREENSHOT) await phone.screenshot({ path: process.env.OPENRAID_SMOKE_SCREENSHOT });
  await mobileContext.close();
}

async function exerciseMappedRoute() {
  const { page, context } = await pageAt({ width: 1440, height: 900 }, false, 'mapped');
  await page.locator('#mp-build-route').click();
  await page.locator('#mp-route-extract').selectOption({ label: 'Перекресток (pmc)' });
  await page.getByText('Сплошная линия: размеченный проход').waitFor();
  assert.match(await page.locator('#mp-right-body').innerText(), /Главный мост/);
  assert.match(await page.locator('#mp-right-body').innerText(), /Пунктир: ориентир/);
  await page.locator('#mp-route-access summary').click();
  await page.locator('#mp-route-power').check();
  await wait(() => routeCalls.some((args) => args.mapKey === 'customs' && args.access?.powerOn === true), 'Power switch did not reach actual router');
  await context.close();
  console.log('PASS mapped: verified map-data pilot and dashed tie-in are distinguished in app; power choice sent to router');
}

async function exerciseReadiness() {
  for (const [width, height, mobile] of [[1440, 900, false], [390, 844, true], [320, 700, true]]) {
    const { page, context } = await pageAt({ width, height }, mobile, 'cargo');
    const card = page.locator('.raid-readiness-map', {has: page.locator('[data-ov-ready-map="customs"]')});
    await card.waitFor();
    assert.equal(await page.locator('.raid-readiness-grid').evaluate((el) => el.scrollWidth <= el.clientWidth + 2), true, 'Readiness grid overflows');
    await card.locator('summary').click();
    const watchReq = card.getByText('наличие не указано', {exact:false});
    assert(await watchReq.count() >= 1);
    await card.locator('[data-ov-ready-stash]').click();
    const watchKey = '5937ee6486f77408994ba448';
    const decrement = page.locator(`[data-inv-dec="${watchKey}"]`).first();
    await decrement.click();
    await page.locator('#pr-back-plan').click();
    await card.getByText('нужно ещё ×1', {exact:false}).first().waitFor();
    await page.reload();
    await card.waitFor();
    await card.locator('summary').click();
    await card.getByText('нужно ещё ×1', {exact:false}).first().waitFor();
    await card.locator('[data-ov-ready-stash]').click();
    await page.locator(`[data-inv-inc="${watchKey}"]`).first().click();
    await page.locator('#pr-back-plan').click();
    await card.getByText('По схрону без препятствий', {exact:false}).first().waitFor();
    await card.locator('[data-ov-ready-map]').click();
    assert.equal(await page.locator('#ov-plan-map').inputValue(), 'customs');
    assert.equal(await page.locator('#ov-plan-map').evaluate((el) => document.activeElement === el), true);
    await context.close();
    console.log(`PASS readiness ${width}×${height}: live OpenRaid UI, real quest data, unknown → absent → present, reload and map linkage`);
  }
}

async function exerciseAlly() {
  const { page: sender, context: senderCtx } = await pageAt({ width: 1440, height: 900 });
  sender.setDefaultTimeout(8000);
  const receiverSetup = await pageAt({ width: 390, height: 844 }, true);
  const { page: receiver, context: receiverCtx } = receiverSetup;
  receiver.setDefaultTimeout(8000);
  const mini = await receiverCtx.newPage();
  mini.setDefaultTimeout(8000);
  mini.on('pageerror', (err) => errors.push(err.message));
  // Chromium uses same-origin storage for its two windows; native WebView2 still needs separate testing.
  await mini.setViewportSize({ width: 360, height: 300 });
  await mini.goto(origin + '/minimap.html');
  await mini.locator('.minimap-shell').waitFor();
  await sender.locator('[data-ally-menu]').click();
  await sender.locator('#ally-room-offline').click();
  await sender.getByRole('button', { name: 'Отметить себя и получить код' }).click();
  await sender.locator('[data-ally-hint]').waitFor();
  await sender.locator('#mp-canvas').click();
  const code = await sender.locator('#ally-generated').inputValue();
  assert.match(code, /^OR-POS1:pvp:customs:/);
  assert.equal(await sender.locator('#mp-canvas').getAttribute('data-ally-mark'), null);

  await receiver.locator('[data-ally-menu]').tap();
  await receiver.locator('#ally-room-offline').click();
  const fields = code.split(':');
  fields[6] = String(Date.now() - 301000);
  await receiver.locator('#ally-input').fill(fields.join(':'));
  await receiver.getByRole('button', { name: 'Показать метку' }).tap();
  assert.match(await receiver.locator('#ally-error').innerText(), /устарела/);
  await receiver.locator('#ally-input').fill(code);
  await receiver.getByRole('button', { name: 'Показать метку' }).tap();
  await wait(async () => await receiver.locator('#mp-canvas').getAttribute('data-ally-mark') === 'code', 'Imported marker not drawn on map');
  await wait(async () => await mini.locator('#mp-canvas').getAttribute('data-ally-mark') === 'code', 'Overlay did not draw the map window marker');
  assert.match(await mini.locator('[data-ally-status]').innerText(), /меньше минуты/);
  await mini.locator('#mm-floor').selectOption('f2');
  await wait(async () => (await mini.locator('[data-ally-status]').innerText()).includes('др. слой'), 'Other-floor position is not labeled');
  assert.equal(await mini.locator('#mp-canvas').getAttribute('data-ally-mark'), null);
  await mini.locator('#mm-floor').selectOption('sat');
  await wait(async () => await mini.locator('#mp-canvas').getAttribute('data-ally-mark') === 'code', 'Switch to satellite did not restore ally');

  await mini.locator('[data-ally-menu]').tap();
  await mini.locator('#ally-room-offline').click();
  await mini.locator('#ally-clear').tap();
  await wait(async () => await receiver.locator('#mp-canvas').getAttribute('data-ally-mark') === null, 'Removing a mark on mini-map did not update full map');
  await receiver.locator('[data-ally-menu]').tap();
  await receiver.locator('#ally-room-offline').click();
  await receiver.getByRole('button', { name: 'Отметить союзника', exact: true }).tap();
  await receiver.locator('[data-ally-hint]').waitFor();
  await receiver.locator('#mp-canvas').tap();
  await wait(async () => await mini.locator('#mp-canvas').getAttribute('data-ally-mark') === 'manual', 'Manual marker not shown on mini-map');
  assert.equal(await receiver.evaluate(() => document.documentElement.scrollWidth), 390);
  await senderCtx.close();
  await receiverCtx.close();
  console.log('PASS ally: desktop shares to separate phone session; expiry, floor, manual and cross-window map updates; overlay at 360×300');
}

async function exerciseLiveAlly() {
  const relay = createPositionRelay({ origins: [origin] });
  relay.listen(0, '127.0.0.1');
  await once(relay, 'listening');
  const endpoint = 'http://127.0.0.1:' + relay.address().port;
  const sender = await pageAt({ width: 1440, height: 900 });
  const receiver = await pageAt({ width: 390, height: 844 }, true);
  try {
    const mini = await receiver.context.newPage();
    mini.on('pageerror', (err) => errors.push(err.message));
    await mini.setViewportSize({ width: 360, height: 300 });
    await mini.goto(origin + '/minimap.html');
    await mini.locator('.minimap-shell').waitFor();
    await sender.page.locator('[data-ally-menu]').click();
    await sender.page.locator('#ally-room-endpoint').fill(endpoint);
    await sender.page.locator('#ally-room-create').click();
    const invite = await sender.page.locator('#ally-room-invite').inputValue();
    assert.match(invite, /#or-room=[a-f0-9]{64}$/);

    await receiver.page.locator('[data-ally-menu]').tap();
    await receiver.page.locator('#ally-room-join').fill(invite);
    await receiver.page.locator('#ally-room-join-btn').tap();
    await receiver.page.getByText('Друг в комнате · передача включена').waitFor();
    await sender.page.getByText('Друг в комнате · передача включена').waitFor();
    await sender.page.locator('#modal-close-btn').click();
    await receiver.page.locator('#modal-close-btn').tap();

    await sender.page.evaluate(() => window.__openRaidTestEvent('screenshot-position', {
      x: 15, y: 1.5, z: -50, fileName: 'test screenshot.png',
    }));
    await wait(async () => await mini.locator('#mp-canvas').getAttribute('data-ally-mark') === 'room',
      'Screenshot tick did not appear on the other client’s mini-map');
    const remoteKey = 'openraid.ally-mark.v1.pvp.customs';
    assert.match(await receiver.page.evaluate((k) => localStorage.getItem(k), remoteKey), /:15\.00:-50\.00:/);
    assert.equal(await sender.page.evaluate((k) => localStorage.getItem(k), remoteKey), null);
    await sender.page.locator('[data-ally-menu]').click();
    await sender.page.locator('#ally-room-locate').click();
    await sender.page.locator('[data-ally-hint]').waitFor();
    const canvas = sender.page.locator('#mp-canvas');
    const box = await canvas.boundingBox();
    await canvas.click({ position: { x: box.width / 2 + 47, y: box.height / 2 + 18 } });
    await wait(async () => !(await receiver.page.evaluate((k) => localStorage.getItem(k), remoteKey))?.includes(':15.00:-50.00:'),
      'Manual location did not automatically replace screenshot position');
    assert(await receiver.page.evaluate((k) => localStorage.getItem(k), remoteKey));
    await sender.page.locator('#status-profile').click();
    await wait(async () => !(await receiver.page.evaluate((k) => localStorage.getItem(k), remoteKey)),
      'Switching profile did not remove the shared remote position');
    console.log('PASS live ally: real private relay, independent clients; one invite, automatic screenshot and click updates, mini-map, profile exit');
  } finally {
    await sender.context.close();
    await receiver.context.close();
    relay.close();
  }
}

try {
  browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined, args: ['--no-sandbox'] });
  if (process.env.OPENRAID_LIVE_ONLY === '1') {
    await exerciseLiveAlly();
  } else if (process.env.OPENRAID_ALLY_ONLY === '1') {
    await exerciseAlly();
  } else if (process.env.OPENRAID_MAPPED_ONLY === '1') {
    await exerciseMappedRoute();
  } else if (process.env.OPENRAID_READINESS_ONLY === '1') {
    await exerciseReadiness();
  } else if (process.env.OPENRAID_WIKI_ONLY === '1') {
    await exerciseWikiMedia({ width: 1440, height: 900 }, false);
    await exerciseWikiMedia({ width: 390, height: 844 }, true);
  } else if (process.env.OPENRAID_NAV_ONLY === '1') {
    await smokeNavigation();
  } else if (process.env.OPENRAID_CARGO_ONLY === '1') {
    await exerciseCargo({ width: 1440, height: 900 }, false);
    await exerciseCargo({ width: 820, height: 1180 }, true);
    await exerciseCargo({ width: 390, height: 844 }, true);
    await exerciseCargo({ width: 320, height: 700 }, true);
  } else {
    await exerciseMapRegression();
    await exerciseMappedRoute();
    await exerciseAlly();
    await exerciseLiveAlly();
    await exerciseReadiness();

    await exercisePlan({ width: 1440, height: 900 }, false, { full: true });
    await exercisePlan({ width: 1024, height: 768 }, false);
    await exercisePlan({ width: 820, height: 1180 }, true);
    await exercisePlan({ width: 390, height: 844 }, true);
    await exercisePlan({ width: 320, height: 700 }, true);
  }
  assert.deepEqual(errors, [], 'Browser emitted JS errors');
} finally {
  if (blocked) blocked();
  await browser?.close();
  server.close();
  adapter.stdin.end();
}
