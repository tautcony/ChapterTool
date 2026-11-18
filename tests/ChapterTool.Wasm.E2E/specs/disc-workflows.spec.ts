import { fileURLToPath } from 'node:url';
import { expect, test } from '../support/fixtures';
import { clickCanvasControl, findCanvasControl, readCanvasLayout } from '../support/layout-observer';

async function loadFile(page: import('@playwright/test').Page, path: string) {
  const chooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooser).setFiles(path);
}

async function rowIds(page: import('@playwright/test').Page) {
  return (await readCanvasLayout(page)).controls.filter(control => control.visible && control.id.startsWith('ChapterCell.Number.'));
}

async function openLoadMenu(page: import('@playwright/test').Page) {
  const control = await findCanvasControl(page, 'LoadButton');
  if (!control.bounds) throw new Error('Load button is not visible.');
  await page.mouse.click(control.bounds.x + control.bounds.width - 8, control.bounds.y + control.bounds.height / 2);
}

test('B16 imports an MPLS playlist and appends a second playlist from the Load menu', async ({ readyPage: page }) => {
  const first = fileURLToPath(new URL('../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/00001_Hidan_no_Aria_AA.mpls', import.meta.url));
  const second = fileURLToPath(new URL('../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/00020_Terminator2.mpls', import.meta.url));
  await loadFile(page, first);
  await expect.poll(async () => (await rowIds(page)).length).toBeGreaterThan(0);
  const initialCount = (await rowIds(page)).length;

  await openLoadMenu(page);
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control =>
    control.id === 'LoadMenu.AppendMpls' && control.visible && control.bounds !== null && control.clipBounds !== null)).toBe(true);
  expect((await findCanvasControl(page, 'LoadMenu.AppendMpls')).enabled).toBe(true);
  const appendChooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadMenu.AppendMpls');
  await (await appendChooser).setFiles(second);
  await expect.poll(async () => (await rowIds(page)).length, { timeout: 30_000 }).toBeGreaterThan(initialCount);
});

test('B16 imports representative XPL input through the browser file picker', async ({ readyPage: page }) => {
  const xpl = fileURLToPath(new URL('../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Xpl/VPLST000.XPL', import.meta.url));
  await loadFile(page, xpl);
  await expect.poll(async () => (await rowIds(page)).length).toBeGreaterThan(0);
});
