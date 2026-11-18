import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createRequire } from 'node:module';
import { spawn } from 'node:child_process';

const root = fileURLToPath(new URL('../../../../', import.meta.url));
const require = createRequire(path.join(root, 'tests/ChapterTool.Wasm.E2E/package.json'));
const { chromium, webkit } = require('playwright');
const output = path.join(root, 'artifacts/avalonia-browser-accessibility');
const site = path.join(output, 'site');
const port = 5275;
const server = spawn(process.execPath, [path.join(root, 'tests/ChapterTool.Wasm.E2E/scripts/serve-published.mjs'), '--root', site, '--port', String(port)], { stdio: 'pipe' });
const serverMessages = [];
server.stdout.on('data', data => serverMessages.push(String(data)));
server.stderr.on('data', data => serverMessages.push(String(data)));
const results = [];
try {
  for (let attempt = 0; ; attempt++) {
    if (server.exitCode !== null) throw new Error(`Server exited: ${serverMessages.join('')}`);
    try { if ((await fetch(`http://127.0.0.1:${port}/ChapterTool/`)).ok) break; } catch {}
    if (attempt === 100) throw new Error('Static server did not start');
    await new Promise(resolve => setTimeout(resolve, 100));
  }
  for (const [engine, type] of [['chromium', chromium], ['webkit', webkit]]) {
    const browser = await type.launch({ headless: true, ...(engine === 'chromium' ? { args: ['--force-renderer-accessibility'] } : {}) });
    try {
      // A separate native HTML document verifies the locator and AX capture path.
      const control = await browser.newPage();
      await control.setContent('<button aria-label="Native semantic control">Native control</button>');
      await control.getByRole('button', { name: 'Native semantic control', exact: true }).click();
      const positiveControl = await control.getByRole('button').count();
      await control.close();
      for (const rendering of ['webgl', 'software']) {
        const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
        const messages = [], errors = [], responses = [];
        page.on('console', message => messages.push({ type: message.type(), text: message.text() }));
        page.on('pageerror', error => errors.push(String(error)));
        page.on('response', response => { if (response.status() >= 400) responses.push({ status: response.status(), url: response.url() }); });
        const id = `${engine}-${rendering}`;
        try {
          await page.goto(`http://127.0.0.1:${port}/ChapterTool/?rendering=${rendering}`);
          await Promise.race([
            page.locator('html[data-probe-ready=true]').waitFor({ timeout: 15000 }),
            new Promise((_, reject) => page.once('pageerror', reject))
          ]);
          await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
          const snapshot = await page.locator('body').ariaSnapshot();
          await fs.writeFile(path.join(output, `${id}-aria.txt`), snapshot);
          await fs.writeFile(path.join(output, `${id}-dom.html`), await page.content());
          if (engine === 'chromium') {
            const session = await page.context().newCDPSession(page);
            await session.send('Accessibility.enable');
            const tree = await session.send('Accessibility.getFullAXTree');
            await fs.writeFile(path.join(output, `${id}-ax.json`), JSON.stringify(tree, null, 2));
            await session.detach();
          }
          const counts = {};
          for (const role of ['button', 'grid', 'row', 'cell', 'gridcell', 'dialog', 'alert', 'textbox']) counts[role] = await page.getByRole(role).count();
          const textToolTrimProbe = messages.some(message => message.text.includes('[text-tool-trim-probe] JSON formatting, format switching, refresh, and copy passed'));
          const settingsTrimProbe = messages.some(message => message.text.includes('[settings-trim-probe] public API serialize/deserialize round-trip passed'));
          const frameTrimProbe = messages.some(message => message.text.includes('[frame-trim-probe] normal, editor, and candidate frame values passed'));
          let toolbarAction;
          try {
            await page.getByRole('button', { name: 'Load', exact: true }).click({ timeout: 3000 });
            toolbarAction = 'passed';
          } catch (error) {
            toolbarAction = `failed: ${error.message}`;
          }
          const focus = [];
          for (let index = 0; index < 4; index++) {
            await page.keyboard.press('Tab');
            focus.push(await page.evaluate(() => ({ tag: document.activeElement?.tagName, role: document.activeElement?.getAttribute('role'), label: document.activeElement?.getAttribute('aria-label'), className: document.activeElement?.className })));
          }
          await page.screenshot({ path: path.join(output, `${id}.png`) });
          const result = { engine, version: browser.version(), rendering, positiveControl, counts, textToolTrimProbe, settingsTrimProbe, frameTrimProbe, toolbarAction, focus, peers: messages.filter(message => message.text.startsWith('[a11y-peer]')), errors, responses, gateStatus: toolbarAction === 'passed' ? 'incomplete' : 'failed', remainingChecks: 'Editable cell, modal, validation feedback, and screen-reader workflow require a separate complete proof after the toolbar prerequisite passes.' };
          results.push(result);
        } finally {
          await fs.writeFile(path.join(output, `${id}-console.json`), JSON.stringify({ messages, errors, responses }, null, 2));
          await page.close();
        }
      }
    } finally { await browser.close(); }
  }
} finally {
  server.kill('SIGTERM');
  await fs.writeFile(path.join(output, 'results.json'), JSON.stringify(results, null, 2));
  await fs.writeFile(path.join(output, 'server.log'), serverMessages.join(''));
}
console.log(JSON.stringify(results.map(({ peers, toolbarAction, ...result }) => ({ ...result, peers, toolbarAction: toolbarAction.split('\n')[0] })), null, 2));
// This bounded probe covers the first prerequisite, not the entire gate.
if (results.length !== 4 || results.some(result => result.gateStatus !== 'passed' || !result.textToolTrimProbe || !result.settingsTrimProbe || !result.frameTrimProbe)) process.exitCode = 1;
