import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { resolve } from 'node:path';
import { arch, platform, release } from 'node:os';
import { expect, test } from '../support/fixtures';
import { clickCanvasControl, readCanvasLayout, typeIntoCanvasControl, type CanvasControl } from '../support/layout-observer';

type Page = import('@playwright/test').Page;
type Measurement = {
  fcpMs: number | null;
  appReadyMs: number;
  requiredFontReadyUpperBoundMs: number;
  requiredFontReadyDurationMs: number;
  requiredFontByteLoadMs: number;
  requiredFontTypefaceDecodeMs: number;
  requiredFontRegistrationMs: number;
  requiredFontDecodeAndRegistrationMs: number;
  requiredFontBytes: number;
  requiredFontFaces: number;
  transferBytes: number;
  encodedBodyBytes: number;
  decodedBodyBytes: number;
  preparedArtifactResponseBodyBytes: number;
  import1000Ms: number;
  lastRowEditMs: number;
  candidateApply1000Ms: number;
  historyOpenMs: number;
  exportHandoffMs: number;
  peakBrowserTreeRssBytes: number;
};

// Scope the worker to this file so RSS does not include browser state from earlier workflows.
test.use({ launchOptions: {} });

const REQUIRED_SAMPLES = 5;
const LIMITS = {
  fcpMs: 750,
  appReadyMs: 6_000,
  coldTransferBytes: 50 * 1024 * 1024,
  warmTransferBytes: 1 * 1024 * 1024,
  requiredFontReadyUpperBoundMs: 6_000,
  requiredFontDecodeAndRegistrationMs: 2_000,
  import1000Ms: 6_000,
  lastRowEditMs: 6_000,
  candidateApply1000Ms: 8_000,
  historyOpenMs: 6_000,
  exportHandoffMs: 1_000,
  peakBrowserTreeRssBytes: 1_280 * 1024 * 1024,
} as const;

const runProcess = promisify(execFile);

async function browserTreeRssBytes(): Promise<number> {
  const { stdout } = await runProcess('ps', ['-axo', 'pid=,ppid=,rss='], { encoding: 'utf8' });
  const rows = stdout.trim().split('\n').map(line => line.trim().split(/\s+/).map(Number));
  const children = new Map<number, number[]>();
  for (const [pid, ppid] of rows) {
    if (!Number.isFinite(pid) || !Number.isFinite(ppid)) continue;
    const list = children.get(ppid) ?? [];
    list.push(pid);
    children.set(ppid, list);
  }

  let totalKb = 0;
  const pending = [...(children.get(process.pid) ?? [])];
  const seen = new Set<number>();
  while (pending.length > 0) {
    const pid = pending.pop()!;
    if (seen.has(pid)) continue;
    seen.add(pid);
    const row = rows.find(item => item[0] === pid);
    if (row && Number.isFinite(row[2])) totalKb += row[2]!;
    pending.push(...(children.get(pid) ?? []));
  }

  if (totalKb === 0) throw new Error('Could not read the isolated browser process-tree RSS with ps.');
  return totalKb * 1024;
}

function chapters1000(): Buffer {
  return Buffer.from(Array.from({ length: 1000 }, (_, index) => {
    const seconds = index * 5;
    const hours = String(Math.floor(seconds / 3600)).padStart(2, '0');
    const minutes = String(Math.floor(seconds % 3600 / 60)).padStart(2, '0');
    const remainder = String(seconds % 60).padStart(2, '0');
    const number = String(index + 1).padStart(2, '0');
    return `CHAPTER${number}=${hours}:${minutes}:${remainder}.000\nCHAPTER${number}NAME=Original ${index + 1}`;
  }).join('\n'));
}

async function controls(page: Page): Promise<CanvasControl[]> {
  return (await readCanvasLayout(page)).controls;
}

async function waitForControl(page: Page, predicate: (control: CanvasControl) => boolean): Promise<CanvasControl> {
  let found: CanvasControl | undefined;
  await expect.poll(async () => {
    found = (await controls(page)).find(predicate);
    return found !== undefined;
  }, { timeout: 30_000 }).toBe(true);
  return found!;
}

type StartupMeasurement = Pick<Measurement,
  'fcpMs' | 'appReadyMs' | 'requiredFontReadyUpperBoundMs' | 'requiredFontReadyDurationMs'
  | 'requiredFontByteLoadMs' | 'requiredFontTypefaceDecodeMs' | 'requiredFontRegistrationMs'
  | 'requiredFontDecodeAndRegistrationMs'
  | 'requiredFontBytes' | 'requiredFontFaces' | 'transferBytes' | 'encodedBodyBytes' | 'decodedBodyBytes'
  | 'preparedArtifactResponseBodyBytes'>;

async function navigateAndReadStartup(page: Page, baseUrl: string): Promise<StartupMeasurement> {
  let preparedArtifactResponseBodyBytes = 0;
  const artifactOrigin = new URL(baseUrl).origin;
  page.on('response', response => {
    if (new URL(response.url()).origin !== artifactOrigin) return;
    const length = Number(response.headers()['content-length']);
    if (Number.isSafeInteger(length) && length > 0) preparedArtifactResponseBodyBytes += length;
  });
  await page.addInitScript(() => {
    const state = window as Window & {
      __chapterToolReadyAt?: number;
      __chapterToolRequiredFontMetrics?: {
        startedAtMs: number | null;
        readyAtMs: number;
        byteLoadMs: number;
        typefaceDecodeMs: number;
        registrationMs: number;
        byteCount: number;
        faceCount: number;
      };
    };
    const observe = () => {
      if (document.querySelector('#out')?.getAttribute('data-app-ready') === 'true') {
        state.__chapterToolReadyAt ??= performance.now();
        observer.disconnect();
      }
    };
    const observer = new MutationObserver(observe);
    observer.observe(document, { attributes: true, childList: true, subtree: true });
    observe();
  });

  await page.goto(baseUrl, { waitUntil: 'domcontentloaded' });
  await page.waitForFunction(() => document.querySelector('#out')?.getAttribute('data-app-ready') === 'true');
  const startup = await page.evaluate(async () => {
    const state = window as Window & {
      __chapterToolReadyAt?: number;
      __chapterToolRequiredFontMetrics?: {
        startedAtMs: number | null;
        readyAtMs: number;
        byteLoadMs: number;
        typefaceDecodeMs: number;
        registrationMs: number;
        byteCount: number;
        faceCount: number;
      };
    };
    const paints = performance.getEntriesByType('paint');
    const fcp = paints.find(entry => entry.name === 'first-contentful-paint')?.startTime ?? null;
    const resources = performance.getEntriesByType('resource')
      .filter(entry => new URL(entry.name).origin === location.origin) as PerformanceResourceTiming[];
    const transferBytes = resources.reduce((total, entry) => total + entry.transferSize, 0);
    const encodedBodyBytes = resources.reduce((total, entry) => total + entry.encodedBodySize, 0);
    const decodedBodyBytes = resources.reduce((total, entry) => total + entry.decodedBodySize, 0);
    const fontMetrics = state.__chapterToolRequiredFontMetrics;
    if (!fontMetrics || fontMetrics.startedAtMs === null) {
      throw new Error('Required browser font timing was not recorded before app readiness.');
    }
    return {
      fcpMs: fcp,
      appReadyMs: state.__chapterToolReadyAt ?? performance.now(),
      requiredFontReadyUpperBoundMs: fontMetrics.readyAtMs,
      requiredFontReadyDurationMs: fontMetrics.readyAtMs - fontMetrics.startedAtMs,
      requiredFontByteLoadMs: fontMetrics.byteLoadMs,
      requiredFontTypefaceDecodeMs: fontMetrics.typefaceDecodeMs,
      requiredFontRegistrationMs: fontMetrics.registrationMs,
      requiredFontDecodeAndRegistrationMs: fontMetrics.typefaceDecodeMs + fontMetrics.registrationMs,
      requiredFontBytes: fontMetrics.byteCount,
      requiredFontFaces: fontMetrics.faceCount,
      transferBytes,
      encodedBodyBytes,
      decodedBodyBytes,
    };
  });
  const layout = await readCanvasLayout(page);
  expect(layout.canvas.width).toBeGreaterThan(0);
  expect(preparedArtifactResponseBodyBytes).toBeGreaterThan(0);
  return { ...startup, preparedArtifactResponseBodyBytes };
}

async function measureWorkflow(page: Page): Promise<Omit<Measurement, 'fcpMs' | 'appReadyMs' | 'requiredFontReadyUpperBoundMs' | 'requiredFontReadyDurationMs' | 'requiredFontByteLoadMs' | 'requiredFontTypefaceDecodeMs' | 'requiredFontRegistrationMs' | 'requiredFontDecodeAndRegistrationMs' | 'requiredFontBytes' | 'requiredFontFaces' | 'transferBytes' | 'encodedBodyBytes' | 'decodedBodyBytes' | 'preparedArtifactResponseBodyBytes'>> {
  let peakRss = await browserTreeRssBytes();
  let sampling: Promise<void> | undefined;
  let samplingError: unknown;
  const rssTimer = setInterval(() => {
    if (sampling || samplingError) return;
    sampling = browserTreeRssBytes()
      .then(bytes => { peakRss = Math.max(peakRss, bytes); })
      .catch(error => { samplingError = error; })
      .finally(() => { sampling = undefined; });
  }, 100);
  try {
    const importStart = performance.now();
    const chooserPromise = page.waitForEvent('filechooser');
    await clickCanvasControl(page, 'LoadButton');
    await (await chooserPromise).setFiles({ name: 'performance-1000.txt', mimeType: 'text/plain', buffer: chapters1000() });
    const grid = await waitForControl(page, control => control.id === 'ChapterGrid');
    const gridRect = grid.bounds!;
    await page.mouse.move(gridRect.x + gridRect.width / 2, gridRect.y + gridRect.height / 2);
    await page.mouse.wheel(0, 100_000);
    const lastNumber = await waitForControl(page, control => control.id.startsWith('ChapterCell.Number.') && control.name === '1000');
    await clickCanvasControl(page, lastNumber.id);
    await waitForControl(page, control => control.id.startsWith('ChapterCell.Number.') && control.name === '1000' && control.selected === true);
    const import1000Ms = performance.now() - importStart;

    const lastRowEditStart = performance.now();
    const lastTime = (await controls(page)).find(control => control.id.startsWith('ChapterCell.Time.') && control.selected === true);
    if (!lastTime) throw new Error('The last imported chapter row was not selected after scrolling.');
    await clickCanvasControl(page, lastTime.id, { clickCount: 2 });
    await expect.poll(async () => (await controls(page)).find(control => control.id === lastTime.id && control.visible)?.type).toBe('TextBox');
    await page.keyboard.press('Home');
    await page.keyboard.press('Shift+End');
    await page.keyboard.type('01:23:15.500');
    await page.keyboard.press('Enter');
    const editedGrid = await waitForControl(page, control => control.id === 'ChapterGrid');
    await page.mouse.move(editedGrid.bounds!.x + editedGrid.bounds!.width / 2, editedGrid.bounds!.y + editedGrid.bounds!.height / 2);
    await page.mouse.wheel(0, 100_000);
    await waitForControl(page, control => control.id.startsWith('ChapterCell.Time.') && control.name?.includes('01:23:15.500') === true);
    const lastRowEditMs = performance.now() - lastRowEditStart;

    await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
    await waitForControl(page, control => control.id === 'ApplyContentPreview' && control.enabled);
    await waitForControl(page, control => control.visible && control.name?.includes('00:41:37.750') === true);
    const candidateApplyStartAfterPreview = performance.now();
    await clickCanvasControl(page, 'ApplyContentPreview');
    await expect.poll(async () => (await controls(page)).some(control => control.id === 'ApplyContentPreview' && control.visible)).toBe(false);
    const committedGrid = await waitForControl(page, control => control.id === 'ChapterGrid');
    await page.mouse.move(committedGrid.bounds!.x + committedGrid.bounds!.width / 2, committedGrid.bounds!.y + committedGrid.bounds!.height / 2);
    await page.mouse.wheel(0, 100_000);
    await waitForControl(page, control => control.visible && control.id.startsWith('ChapterCell.Time.') && control.name?.includes('00:41:37.750') === true);
    const candidateApply1000Ms = performance.now() - candidateApplyStartAfterPreview;

    const historyStart = performance.now();
    await clickCanvasControl(page, 'HistoryButton');
    await waitForControl(page, control => control.id.startsWith('History.Entry.') && control.visible);
    const historyOpenMs = performance.now() - historyStart;
    await clickCanvasControl(page, 'SecondarySurface.Close');

    const exportStart = performance.now();
    const downloadPromise = page.waitForEvent('download');
    await clickCanvasControl(page, 'SaveButton');
    const download = await downloadPromise;
    if (await download.failure()) throw new Error(`Browser export failed: ${await download.failure()}`);
    const exportHandoffMs = performance.now() - exportStart;
    const exportPath = await download.path();
    if (!exportPath) throw new Error('Browser export did not produce a readable file.');
    expect(await readFile(exportPath, 'utf8')).toContain('00:41:37.750');
    clearInterval(rssTimer);
    await sampling;
    if (samplingError) throw samplingError;
    return { import1000Ms, lastRowEditMs, candidateApply1000Ms, historyOpenMs, exportHandoffMs, peakBrowserTreeRssBytes: peakRss };
  } finally {
    clearInterval(rssTimer);
  }
}

test('production browser startup and 1000-row workflow meet the measured baseline limits', async ({ browser }, testInfo) => {
  test.skip(browser.browserType().name() !== 'chromium', 'The pinned performance baseline uses Chromium on macOS.');
  test.setTimeout(15 * 60_000);
  const baseUrl = process.env.CHAPTERTOOL_E2E_BASE_URL ?? 'http://127.0.0.1:5261/ChapterTool/';
  const samples: Array<{ cold: Measurement; warmTransferBytes: number }> = [];

  for (let index = 0; index < REQUIRED_SAMPLES; index += 1) {
    const context = await browser.newContext({ viewport: { width: 1280, height: 800 } });
    const page = await context.newPage();
    try {
      const coldStartup = await navigateAndReadStartup(page, baseUrl);
      await page.reload({ waitUntil: 'domcontentloaded' });
      await page.waitForFunction(() => document.querySelector('#out')?.getAttribute('data-app-ready') === 'true');
      const warmTransferBytes = await page.evaluate(() => performance.getEntriesByType('resource')
        .filter(entry => new URL(entry.name).origin === location.origin)
        .reduce((total, entry) => total + (entry as PerformanceResourceTiming).transferSize, 0));
      const workflow = await measureWorkflow(page);
      samples.push({ cold: { ...coldStartup, ...workflow }, warmTransferBytes });
    } finally {
      await context.close();
    }
  }

  const report = {
    device: `${platform()} ${arch()} ${release()}`,
    browser: browser.browserType().name(),
    browserVersion: browser.version(),
    profile: 'Five isolated cold contexts; each warm measurement reloads in the same context.',
    network: 'Unthrottled loopback. transferBytes is ResourceTiming.transferSize (headers and transferred bodies); encodedBodyBytes and decodedBodyBytes come from ResourceTiming; preparedArtifactResponseBodyBytes independently sums Content-Length on actual same-origin responses.',
    requiredFontReadiness: 'readyAtMs is recorded after required-font byte loading, Avalonia glyph typeface decoding, and font collection registration. Separate cumulative load, decode, and registration durations are recorded from the production startup path.',
    limits: LIMITS,
    samples,
    limitChecks: samples.map((sample, index) => {
      type LimitCheck = { metric: string; actual: number | null; limit: number; relation: 'at-most' | 'at-least' | 'equal'; passed: boolean };
      const atMost: Array<[string, number | null, number]> = [
        ['fcpMs', sample.cold.fcpMs, LIMITS.fcpMs],
        ['appReadyMs', sample.cold.appReadyMs, LIMITS.appReadyMs],
        ['coldTransferBytes', sample.cold.transferBytes, LIMITS.coldTransferBytes],
        ['warmTransferBytes', sample.warmTransferBytes, LIMITS.warmTransferBytes],
        ['requiredFontReadyUpperBoundMs', sample.cold.requiredFontReadyUpperBoundMs, LIMITS.requiredFontReadyUpperBoundMs],
        ['requiredFontDecodeAndRegistrationMs', sample.cold.requiredFontDecodeAndRegistrationMs, LIMITS.requiredFontDecodeAndRegistrationMs],
        ['import1000Ms', sample.cold.import1000Ms, LIMITS.import1000Ms],
        ['lastRowEditMs', sample.cold.lastRowEditMs, LIMITS.lastRowEditMs],
        ['candidateApply1000Ms', sample.cold.candidateApply1000Ms, LIMITS.candidateApply1000Ms],
        ['historyOpenMs', sample.cold.historyOpenMs, LIMITS.historyOpenMs],
        ['exportHandoffMs', sample.cold.exportHandoffMs, LIMITS.exportHandoffMs],
        ['peakBrowserTreeRssBytes', sample.cold.peakBrowserTreeRssBytes, LIMITS.peakBrowserTreeRssBytes],
      ];
      const checks: LimitCheck[] = atMost.map(([metric, actual, limit]) => ({
        metric,
        actual,
        limit,
        relation: 'at-most',
        passed: actual !== null && actual <= limit,
      }));
      const nonNegative: Array<[string, number]> = [
        ['requiredFontReadyDurationMs', sample.cold.requiredFontReadyDurationMs],
        ['requiredFontByteLoadMs', sample.cold.requiredFontByteLoadMs],
        ['requiredFontTypefaceDecodeMs', sample.cold.requiredFontTypefaceDecodeMs],
        ['requiredFontRegistrationMs', sample.cold.requiredFontRegistrationMs],
      ];
      checks.push(
        ...nonNegative.map(([metric, actual]): LimitCheck => ({ metric, actual, limit: 0, relation: 'at-least', passed: actual >= 0 })),
        {
          metric: 'requiredFontFaces',
          actual: sample.cold.requiredFontFaces,
          limit: 4,
          relation: 'equal',
          passed: sample.cold.requiredFontFaces === 4,
        },
      );
      return { sample: index + 1, checks };
    }),
  };
  const reportJson = JSON.stringify(report, null, 2);
  const runName = (process.env.E2E_RUN_NAME ?? 'candidate').replace(/[^a-zA-Z0-9_-]/g, '-');
  const reportPath = resolve(process.cwd(), `../../artifacts/wasm-e2e/performance-acceptance-${runName}.json`);
  await mkdir(resolve(reportPath, '..'), { recursive: true });
  await writeFile(reportPath, reportJson, 'utf8');
  await testInfo.attach('performance-acceptance.json', { body: Buffer.from(reportJson), contentType: 'application/json' });

  expect(samples).toHaveLength(REQUIRED_SAMPLES);
  for (const [index, sample] of samples.entries()) {
    expect(sample.cold.fcpMs, `sample ${index + 1} FCP`).not.toBeNull();
    expect(sample.cold.fcpMs!, `sample ${index + 1} FCP`).toBeLessThanOrEqual(LIMITS.fcpMs);
    expect(sample.cold.appReadyMs, `sample ${index + 1} readiness`).toBeLessThanOrEqual(LIMITS.appReadyMs);
    expect(sample.cold.transferBytes, `sample ${index + 1} cold transfer`).toBeLessThanOrEqual(LIMITS.coldTransferBytes);
    expect(sample.warmTransferBytes, `sample ${index + 1} warm transfer`).toBeLessThanOrEqual(LIMITS.warmTransferBytes);
    expect(sample.cold.requiredFontReadyUpperBoundMs, `sample ${index + 1} required-font readiness upper bound`).toBeLessThanOrEqual(LIMITS.requiredFontReadyUpperBoundMs);
    expect(sample.cold.requiredFontDecodeAndRegistrationMs, `sample ${index + 1} required-font decode and registration`).toBeLessThanOrEqual(LIMITS.requiredFontDecodeAndRegistrationMs);
    expect(sample.cold.requiredFontReadyDurationMs, `sample ${index + 1} required-font ready duration`).toBeGreaterThanOrEqual(0);
    expect(sample.cold.requiredFontByteLoadMs, `sample ${index + 1} required-font byte load`).toBeGreaterThanOrEqual(0);
    expect(sample.cold.requiredFontTypefaceDecodeMs, `sample ${index + 1} required-font typeface decode`).toBeGreaterThanOrEqual(0);
    expect(sample.cold.requiredFontRegistrationMs, `sample ${index + 1} required-font registration`).toBeGreaterThanOrEqual(0);
    expect(sample.cold.requiredFontBytes, `sample ${index + 1} required-font byte count`).toBeGreaterThan(0);
    expect(sample.cold.requiredFontFaces, `sample ${index + 1} required-font face count`).toBe(4);
    expect(sample.cold.import1000Ms, `sample ${index + 1} import`).toBeLessThanOrEqual(LIMITS.import1000Ms);
    expect(sample.cold.lastRowEditMs, `sample ${index + 1} last-row edit`).toBeLessThanOrEqual(LIMITS.lastRowEditMs);
    expect(sample.cold.candidateApply1000Ms, `sample ${index + 1} candidate Apply`).toBeLessThanOrEqual(LIMITS.candidateApply1000Ms);
    expect(sample.cold.historyOpenMs, `sample ${index + 1} history open`).toBeLessThanOrEqual(LIMITS.historyOpenMs);
    expect(sample.cold.exportHandoffMs, `sample ${index + 1} export handoff`).toBeLessThanOrEqual(LIMITS.exportHandoffMs);
    expect(sample.cold.peakBrowserTreeRssBytes, `sample ${index + 1} process-tree RSS`).toBeLessThanOrEqual(LIMITS.peakBrowserTreeRssBytes);
  }
});
