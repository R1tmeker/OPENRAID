import assert from 'node:assert/strict';
import { once } from 'node:events';
import { createReadStream } from 'node:fs';
import { stat } from 'node:fs/promises';
import { createServer } from 'node:http';
import { createRequire } from 'node:module';
import { dirname, extname, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { decodeSquadSnapshot, encodeSquadSnapshot } from '../../ui/js/squad-plan.js';

const { chromium } = createRequire(import.meta.url)('playwright');
const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const mime = { '.js': 'text/javascript', '.html': 'text/html; charset=utf-8', '.css': 'text/css', '.png': 'image/png', '.jpg': 'image/jpeg' };
const server = createServer(async (req, res) => {
  const request = new URL(req.url, 'http://localhost').pathname;
  const dir = resolve(root, request.startsWith('/data/') ? 'data' : 'ui');
  const file = resolve(dir, '.' + (request.startsWith('/data/') ? request.slice(5) : request === '/' ? '/index.html' : request));
  if (!file.startsWith(dir + sep) || !(await stat(file).catch(() => null))?.isFile()) return res.writeHead(404).end();
  res.setHeader('content-type', mime[extname(file)] || 'application/octet-stream');
  createReadStream(file).pipe(res);
});
server.listen(0, '127.0.0.1');
await once(server, 'listening');
const origin = 'http://127.0.0.1:' + server.address().port;
const objective = (id, map) => ({ id, kind: 'locate', text: 'Условие ' + id, count: 1, mapKeys: [map] });
const quest = (id, name, mapKey, objectives) => ({ id, name, mapKey, objectives });
function makeBoot() {
  return {
    data: {
      mapOrder: ['customs', 'woods'], mapNames: { customs: 'Таможня', woods: 'Лес' },
      quests: [
        quest('one', 'Общий квест', 'customs', [objective('both', 'customs'), objective('mine', 'customs')]),
        quest('two', 'Только друг', 'customs', [objective('theirs', 'customs')]),
        quest('three', 'Другая локация', 'woods', [objective('woods-only', 'woods')]),
      ],
      extracts: {}, items: {}, traders: [], bosses: [], kappa: [], mapOverlays: {},
    },
    config: { activeProfile: 'pvp', lastMap: 'woods', theme: 'olive' },
    state: { questState: { one: 1 }, objectiveState: {}, selectedRouteQuests: [], player: {}, playerElevation: {}, playerDir: {} },
    raidPrep: { mode: 'pvp', selectedMap: 'woods', selectedQuests: [], excludedQuests: [], autoIncludeActiveQuests: true },
  };
}

const errors = [];
let browser;
try {
  browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined, args: ['--no-sandbox'] });
  for (const [width, height] of [[1440, 900], [390, 844], [320, 700]]) {
    const mobile = width < 600;
    const context = await browser.newContext({ viewport: { width, height }, hasTouch: mobile, isMobile: mobile, deviceScaleFactor: mobile ? 3 : 1 });
    const boot = makeBoot();
    const calls = [];
    await context.route('http://openraid.localhost/**', async (route) => {
      const file = new URL(route.request().url()).pathname;
      if (file.startsWith('/data/')) return route.fulfill({ response: await route.fetch({ url: origin + file }) });
      return route.fulfill({ status: 404 });
    });
    await context.exposeBinding('__squadMock', (_, cmd, payload) => {
      calls.push({ cmd, payload });
      if (cmd === 'get_bootstrap') return boot;
      if (cmd === 'switch_profile') return {
        state: payload.profile === 'pvp' ? boot.state : { ...boot.state, questState: {} },
        raidPrep: { ...boot.raidPrep, mode: payload.profile },
      };
      return null;
    });
    await context.addInitScript(() => {
      window.__TAURI__ = { core: { invoke: window.__squadMock }, event: { listen: async () => () => {} } };
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: async (value) => {
        if (window.__testCopyBlocked) throw new Error('test permission denied');
        window.__lastCopied = value;
      } } });
    });
    const page = await context.newPage();
    page.on('pageerror', (err) => errors.push(err.message));
    await page.goto(origin);
    await page.locator('[data-key="squad"]').click();
    await page.getByRole('heading', { name: 'Рейд с другом' }).waitFor();
    await page.getByRole('button', { name: 'Копировать код' }).click();
    const exported = await page.locator('#squad-export').inputValue();
    assert.deepEqual(decodeSquadSnapshot(exported), { mode: 'pvp', quests: [['one', ['both', 'mine']]] });
    assert.equal(await page.evaluate(() => window.__lastCopied), exported);
    await page.evaluate(() => { window.__testCopyBlocked = true; });
    await page.getByRole('button', { name: 'Копировать код' }).click();
    assert.equal(await page.locator('#squad-export').evaluate((el) => el.selectionEnd - el.selectionStart), exported.length);

    const field = page.getByLabel('Код друга', { exact: true });
    const submit = page.getByRole('button', { name: 'Сравнить', exact: true });
    await field.fill(encodeSquadSnapshot({ mode: 'pve', quests: [] }));
    await submit.click();
    assert.match(await page.getByRole('alert').innerText(), /У друга PVE, у вас PVP/);
    const friend = { mode: 'pvp', quests: [['one', ['both']], ['two', ['theirs']], ['three', ['woods-only']]] };
    await field.fill(encodeSquadSnapshot(friend));
    await submit.click();
    await page.getByRole('heading', { name: 'Сравнение планов' }).waitFor();
    const row = page.locator('.squad-map-card').first();
    assert.match(await row.innerText(), /Таможня/);
    assert.equal(await row.locator('.squad-shared .badge').innerText(), '1');
    assert.equal(await row.locator('.squad-mine .badge').innerText(), '1');
    assert.equal(await row.locator('.squad-friend .badge').innerText(), '1');
    await row.locator('summary').first().click();
    assert.match(await row.innerText(), /Условие both/);
    assert.equal(await page.evaluate(() => {
      const el = document.querySelector('.squad-page');
      return el.scrollWidth <= el.clientWidth + 1 && document.documentElement.scrollWidth <= window.innerWidth;
    }), true);

    if (!mobile) {
      await page.locator('#status-profile').click();
      await page.getByRole('heading', { name: 'Мои цели по локациям' }).waitFor();
      assert.equal(await page.locator('.squad-profile').innerText(), 'PVE');
      await page.locator('#status-profile').click();
      await page.locator('.squad-profile').filter({ hasText: 'SPT' }).waitFor();
      await page.locator('#status-profile').click();
      await page.getByRole('heading', { name: 'Сравнение планов' }).waitFor();
      assert.equal(await page.locator('.squad-profile').innerText(), 'PVP');
    }
    await page.getByRole('button', { name: 'Убрать код друга' }).click();
    await page.getByRole('heading', { name: 'Мои цели по локациям' }).waitFor();
    assert.equal(await page.locator('.squad-map-card').count(), 1);
    await field.fill(encodeSquadSnapshot(friend));
    await submit.click();
    await page.locator('[data-squad-map="customs"]').click();
    await page.waitForFunction(async () => (await import('/js/app.js')).store.currentPage === 'maps');
    assert.deepEqual(await page.evaluate(async () => {
      const { store } = await import('/js/app.js');
      return { quests: store.state.questState, map: store.raidPrep.selectedMap, plan: store.raidPrep.selectedQuests, planView: store.mapRaidPlan };
    }), { quests: { one: 1 }, map: 'customs', plan: ['customs/one'], planView: true });
    assert(calls.some(({ cmd }) => cmd === 'save_raid_prep'));
    await context.close();
    console.log(`PASS ${width}×${height}: code export/import, layout, mode guard, and opening my plan without changing progress`);
  }
  assert.deepEqual(errors, [], 'Browser emitted JS errors');
} finally {
  await browser?.close();
  server.close();
}
