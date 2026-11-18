import { mkdir } from 'node:fs/promises';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { Page } from '@playwright/test';
import { expect, test } from '../support/fixtures';
import { clickCanvasControl, readCanvasLayout, typeIntoCanvasControl } from '../support/layout-observer';

async function loadFixture(page: Page, fixture: string) {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles(fileURLToPath(new URL(`../fixtures/${fixture}`, import.meta.url)));
}

async function visibleControls(page: Page) {
  return (await readCanvasLayout(page)).controls.filter(control => control.visible);
}

async function captureInlineCandidate(page: Page, fileName: string, viewport: { width: number; height: number }) {
  await page.setViewportSize(viewport);
  await expect.poll(async () => {
    const canvas = (await readCanvasLayout(page)).canvas;
    return canvas.width === viewport.width && canvas.height === viewport.height;
  }).toBe(true);
  const layout = await readCanvasLayout(page);
  const input = layout.controls.find(control => control.id === 'ExpressionText' && control.visible);
  const grid = layout.controls.find(control => control.id === 'ChapterGrid' && control.visible);
  const candidate = layout.controls.find(control =>
    control.name?.includes('00:00:12.500') && control.name.includes('00:00:06.250') &&
    control.visible && control.bounds && grid?.bounds &&
    control.bounds.x >= grid.bounds.x && control.bounds.y >= grid.bounds.y &&
    control.bounds.x + control.bounds.width <= grid.bounds.x + grid.bounds.width);
  const apply = layout.controls.find(control => control.id === 'ApplyContentPreview' && control.visible);
  const discard = layout.controls.find(control => control.id === 'CancelContentPreview' && control.visible);
  expect(input).toBeDefined();
  expect(grid).toBeDefined();
  expect(candidate).toBeDefined();
  expect(apply).toBeDefined();
  expect(discard).toBeDefined();
  expect(input!.bounds).not.toBeNull();
  expect(apply!.bounds).not.toBeNull();
  expect(input!.clipBounds).not.toBeNull();
  expect(grid!.clipBounds).not.toBeNull();
  expect(candidate!.clipBounds).not.toBeNull();
  expect(apply!.clipBounds).not.toBeNull();
  expect(input!.bounds!.x).toBeGreaterThanOrEqual(0);
  expect(input!.bounds!.y).toBeGreaterThanOrEqual(0);
  expect(apply!.bounds!.x + apply!.bounds!.width).toBeLessThanOrEqual(layout.canvas.width);
  expect(apply!.enabled).toBe(true);
  if (process.env.E2E_CAPTURE_REVIEW) {
    await page.screenshot({ path: resolve(process.cwd(), '../../artifacts/expression-preview', fileName), fullPage: false });
  }
}

test('captures inline expression review at default, wide, and narrow viewports', async ({ readyPage: page }, testInfo) => {
  test.skip(testInfo.project.name !== 'chromium', 'Capture one browser set for visual review.');
  const directory = resolve(process.cwd(), '../../artifacts/expression-preview');
  if (process.env.E2E_CAPTURE_REVIEW) await mkdir(directory, { recursive: true });
  await loadFixture(page, 'minimal-ogm.txt');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => (await visibleControls(page)).some(control => control.name?.includes('00:00:06.250'))).toBe(true);

  for (const [name, viewport] of [
    ['web-default.png', { width: 1280, height: 800 }],
    ['web-wide.png', { width: 1920, height: 1080 }],
    ['web-narrow.png', { width: 390, height: 844 }],
  ] as const) {
    await captureInlineCandidate(page, name, viewport);
  }
});
