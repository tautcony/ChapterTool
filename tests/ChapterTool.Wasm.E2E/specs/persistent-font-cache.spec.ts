import { createHash } from 'node:crypto';
import { mkdtemp, readdir, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { BrowserContext, BrowserType } from '@playwright/test';
import { chromium, webkit } from '@playwright/test';
import { expect, test } from '../support/fixtures';
import { clickCanvasControl, readCanvasLayout } from '../support/layout-observer';

type FontDescriptor = {
  url: string;
  byteLength: number;
  sha256: string;
};

type FontManifest = {
  fonts: FontDescriptor[];
};

const baseUrl = process.env.CHAPTERTOOL_E2E_BASE_URL ?? 'http://127.0.0.1:5261/ChapterTool/';
const fontCacheName = 'chaptertool-browser-fonts';

async function openPersistentContext(browserType: BrowserType, profile: string): Promise<BrowserContext> {
  return browserType.launchPersistentContext(profile, {
    acceptDownloads: true,
    headless: true,
    locale: 'en-US',
  });
}

function persistentBrowserType(projectName: string): BrowserType {
  if (projectName === 'chromium') return chromium;
  if (projectName === 'webkit') return webkit;
  throw new Error(`Persistent font-cache tests do not support project ${projectName}.`);
}

function persistentPage(context: BrowserContext) {
  const page = context.pages()[0];
  if (!page) throw new Error('The persistent browser profile did not create a page.');
  return page;
}

async function waitForReady(page: import('@playwright/test').Page) {
  await page.goto(baseUrl);
  await expect(page.locator('#out')).toHaveAttribute('data-app-ready', 'true');
  const layout = await readCanvasLayout(page);
  expect(layout.canvas.width).toBeGreaterThan(0);
}

async function loadManifest(page: import('@playwright/test').Page) {
  const entry = await page.request.get(baseUrl);
  expect(entry.ok()).toBeTruthy();
  const html = await entry.text();
  const relativeManifest = /<meta\s+name="chaptertool-font-manifest"\s+content="([^"]+)"/i.exec(html)?.[1];
  expect(relativeManifest).toMatch(/^fonts\/manifest\.[a-f0-9]{64}\.json$/);
  const response = await page.request.get(new URL(relativeManifest!, baseUrl).href);
  expect(response.ok()).toBeTruthy();
  const manifest = await response.json() as FontManifest;
  expect(manifest.fonts).toHaveLength(4);
  return manifest;
}

async function readServerFontRequests(request: import('@playwright/test').APIRequestContext) {
  const response = await request.get(new URL('/__e2e__/requests', baseUrl).href);
  expect(response.ok()).toBeTruthy();
  return await response.json() as { fontRequests: number; byPath: Record<string, number> };
}

async function resetServerFontRequests(request: import('@playwright/test').APIRequestContext) {
  const response = await request.post(new URL('/__e2e__/requests/reset', baseUrl).href);
  expect(response.status()).toBe(204);
}

async function expectChapterDownload(page: import('@playwright/test').Page, testInfo: import('@playwright/test').TestInfo) {
  const chooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooser).setFiles(fileURLToPath(new URL('../fixtures/minimal-ogm.txt', import.meta.url)));
  await expect.poll(async () => {
    const layout = await readCanvasLayout(page);
    return layout.controls.filter(control => control.id.startsWith('ChapterCell.Name.') && control.visible).length;
  }).toBe(2);
  const download = page.waitForEvent('download');
  await clickCanvasControl(page, 'SaveButton');
  const file = await download;
  expect(await file.failure()).toBeNull();
  const output = testInfo.outputPath(file.suggestedFilename());
  await file.saveAs(output);
  const bytes = await import('node:fs/promises').then(module => module.readFile(output));
  expect(bytes.toString('utf8')).toContain('Opening');
}

test('persistent profile reuses validated fonts across reload and restart, and recovers from cache loss or corruption @persistent-font-cache', async ({ request }, testInfo) => {
  test.skip(testInfo.project.name === 'firefox', 'Persistent font-cache acceptance targets Chromium and WebKit.');

  const profile = await mkdtemp(join(tmpdir(), 'chaptertool-font-cache-profile-'));
  const browserType = persistentBrowserType(testInfo.project.name);
  let context = await openPersistentContext(browserType, profile);
  try {
    const page = persistentPage(context);
    const manifest = await loadManifest(page);

    await resetServerFontRequests(request);
    await waitForReady(page);
    const cold = await readServerFontRequests(request);
    expect(cold.fontRequests).toBe(4);

    await resetServerFontRequests(request);
    await page.reload();
    await expect(page.locator('#out')).toHaveAttribute('data-app-ready', 'true');
    expect((await readServerFontRequests(request)).fontRequests).toBe(0);

    await context.close();
    context = await openPersistentContext(browserType, profile);
    const restartedPage = persistentPage(context);
    await resetServerFontRequests(request);
    await waitForReady(restartedPage);
    expect((await readServerFontRequests(request)).fontRequests).toBe(0);

    const corrupt = manifest.fonts[0]!;
    await restartedPage.evaluate(async ({ cacheName, url }) => {
      const cache = await globalThis.caches.open(cacheName);
      await cache.put(url, new Response(new Uint8Array([0, 1, 2, 3]), {
        headers: { 'content-type': 'font/ttf' },
      }));
    }, { cacheName: fontCacheName, url: new URL(corrupt.url, baseUrl).href });

    await context.close();
    context = await openPersistentContext(browserType, profile);
    const recoveredPage = persistentPage(context);
    let recoveredFontUrlRequests = 0;
    const recoveredFontUrl = new URL(corrupt.url, baseUrl).href;
    recoveredPage.on('request', browserRequest => {
      if (browserRequest.url() === recoveredFontUrl) recoveredFontUrlRequests += 1;
    });
    await resetServerFontRequests(request);
    await waitForReady(recoveredPage);
    const recovered = await readServerFontRequests(request);
    // The browser HTTP cache may already contain this immutable URL. The app must still
    // fetch the declared URL after rejecting a corrupt Cache Storage entry, but the
    // server does not necessarily receive another request for that cached response.
    expect(recoveredFontUrlRequests).toBe(1);
    expect(recovered.byPath[corrupt.url] ?? 0).toBeLessThanOrEqual(1);
    const cachedDigest = await recoveredPage.evaluate(async ({ cacheName, url }) => {
      const response = await (await globalThis.caches.open(cacheName)).match(url);
      if (!response) throw new Error('The recovered font was not stored in Cache Storage.');
      const bytes = new Uint8Array(await response.arrayBuffer());
      const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', bytes));
      return {
        byteLength: bytes.byteLength,
        sha256: [...digest].map(value => value.toString(16).padStart(2, '0')).join(''),
      };
    }, { cacheName: fontCacheName, url: new URL(corrupt.url, baseUrl).href });
    expect(cachedDigest).toEqual({ byteLength: corrupt.byteLength, sha256: corrupt.sha256 });

    await resetServerFontRequests(request);
    await recoveredPage.reload();
    await expect(recoveredPage.locator('#out')).toHaveAttribute('data-app-ready', 'true');
    expect((await readServerFontRequests(request)).fontRequests).toBe(0);
    await expectChapterDownload(recoveredPage, testInfo);

    await recoveredPage.evaluate(async cacheName => {
      await globalThis.caches.delete(cacheName);
    }, fontCacheName);
    await resetServerFontRequests(request);
    const coldCacheFontRequests = new Set<string>();
    const declaredFontUrls = new Set(manifest.fonts.map(font => new URL(font.url, baseUrl).href));
    const recordColdCacheRequest = (browserRequest: import('@playwright/test').Request) => {
      if (declaredFontUrls.has(browserRequest.url())) coldCacheFontRequests.add(browserRequest.url());
    };
    recoveredPage.on('request', recordColdCacheRequest);
    await recoveredPage.reload();
    await expect(recoveredPage.locator('#out')).toHaveAttribute('data-app-ready', 'true');
    recoveredPage.off('request', recordColdCacheRequest);
    const coldCache = await readServerFontRequests(request);
    expect([...coldCacheFontRequests].sort()).toEqual([...declaredFontUrls].sort());
    // Fingerprinted immutable URLs can be satisfied by the browser HTTP cache after
    // Cache Storage is cleared, so the app fetches all four declared URLs while the
    // local server may see fewer than four requests.
    expect(coldCache.fontRequests).toBeLessThanOrEqual(4);
  } finally {
    await context.close();
    await rm(profile, { recursive: true, force: true });
  }
});

test('denied Cache Storage keeps the production UI and download workflow available @persistent-font-cache', async ({ request }, testInfo) => {
  test.skip(testInfo.project.name === 'firefox', 'Persistent font-cache acceptance targets Chromium and WebKit.');

  const profile = await mkdtemp(join(tmpdir(), 'chaptertool-font-cache-denied-'));
  const browserType = persistentBrowserType(testInfo.project.name);
  const context = await openPersistentContext(browserType, profile);
  try {
    await context.addInitScript(() => {
      Object.defineProperty(globalThis, 'caches', {
        configurable: true,
        value: { open: () => Promise.reject(new DOMException('Cache Storage denied by test policy.', 'SecurityError')) },
      });
    });
    const page = persistentPage(context);
    await resetServerFontRequests(request);
    await waitForReady(page);
    expect((await readServerFontRequests(request)).fontRequests).toBe(4);
    await expectChapterDownload(page, testInfo);
  } finally {
    await context.close();
    await rm(profile, { recursive: true, force: true });
  }
});

test('reuses identical font URLs after the Release application module changes @persistent-font-cache', async ({ request }, testInfo) => {
  test.skip(!process.env.CHAPTERTOOL_E2E_UPDATED_ARTIFACT_ROOT,
    'This scenario requires the CI-generated second Release build with an updated assembly version.');
  test.skip(testInfo.project.name === 'firefox', 'Persistent font-cache acceptance targets Chromium and WebKit.');

  const profile = await mkdtemp(join(tmpdir(), 'chaptertool-font-cache-update-'));
  const browserType = persistentBrowserType(testInfo.project.name);
  let context = await openPersistentContext(browserType, profile);
  try {
    const firstPage = persistentPage(context);
    const originalManifest = await loadManifest(firstPage);
    await resetServerFontRequests(request);
    await waitForReady(firstPage);
    expect((await readServerFontRequests(request)).fontRequests).toBe(4);
    await expectChapterDownload(firstPage, testInfo);

    await context.close();
    const switched = await request.post(new URL('/__e2e__/release?variant=updated', baseUrl).href);
    expect(switched.status()).toBe(204);
    context = await openPersistentContext(browserType, profile);
    const updatedPage = persistentPage(context);
    await resetServerFontRequests(request);
    await waitForReady(updatedPage);
    expect(await loadManifest(updatedPage)).toEqual(originalManifest);
    expect((await readServerFontRequests(request)).fontRequests).toBe(0);
    await expectChapterDownload(updatedPage, testInfo);
  } finally {
    await context.close();
    await request.post(new URL('/__e2e__/release?variant=primary', baseUrl).href).catch(() => undefined);
    await rm(profile, { recursive: true, force: true });
  }
});

test('prepared production artifact retains every rollback font URL', async ({ request }, testInfo) => {
  test.skip(process.env.CHAPTERTOOL_E2E_PAGES_ARTIFACT !== 'true', 'This check requires a prepared production artifact.');
  const fontsDir = fileURLToPath(new URL('../../../artifacts/wasm-e2e/site/ChapterTool/fonts/', import.meta.url));
  const entries = await readdir(fontsDir);
  const rollbackManifests = entries.filter(name => /^manifest\.[a-f0-9]{64}\.json$/.test(name));
  expect(rollbackManifests.length).toBeGreaterThan(0);

  for (const name of rollbackManifests) {
    const manifestResponse = await request.get(new URL(`fonts/${name}`, baseUrl).href);
    expect(manifestResponse.status()).toBe(200);
    const manifestBytes = await manifestResponse.body();
    expect(createHash('sha256').update(manifestBytes).digest('hex')).toBe(name.slice('manifest.'.length, -'.json'.length));
    const manifest = JSON.parse(manifestBytes.toString('utf8')) as FontManifest;
    for (const font of manifest.fonts) {
      const response = await request.get(new URL(font.url, baseUrl).href);
      expect(response.status()).toBe(200);
      const bytes = await response.body();
      expect(bytes.byteLength).toBe(font.byteLength);
      expect(createHash('sha256').update(bytes).digest('hex')).toBe(font.sha256);
    }
  }
  testInfo.attach('rollback-font-manifests.txt', {
    body: Buffer.from(rollbackManifests.join('\n')),
    contentType: 'text/plain',
  });
});
