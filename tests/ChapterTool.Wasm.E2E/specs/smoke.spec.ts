import { readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { expect, test } from '../support/fixtures';
import { clickCanvasControl, readCanvasLayout } from '../support/layout-observer';

async function load(page: import('@playwright/test').Page, fixture: string): Promise<void> {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  const chooser = await chooserPromise;
  await chooser.setFiles(fileURLToPath(new URL(`../fixtures/${fixture}`, import.meta.url)));
}

async function cellId(page: import('@playwright/test').Page, column: 'Name' | 'Time' | 'Frames', row = 0): Promise<string> {
  const layout = await readCanvasLayout(page);
  const cells = layout.controls.filter(control => control.id.startsWith(`ChapterCell.${column}.`) && control.visible);
  const target = cells[row];
  if (!target) throw new Error(`Could not find visible ${column} cell ${row + 1}.`);
  return target.id;
}

async function cellName(page: import('@playwright/test').Page, column: 'Name' | 'Time' | 'Frames', row = 0): Promise<string | null> {
  const id = await cellId(page, column, row);
  return (await readCanvasLayout(page)).controls.find(control => control.id === id)?.name ?? null;
}

async function save(page: import('@playwright/test').Page, testInfo: import('@playwright/test').TestInfo) {
  const downloadPromise = page.waitForEvent('download');
  await clickCanvasControl(page, 'SaveButton');
  const download = await downloadPromise;
  expect(await download.failure()).toBeNull();
  const path = testInfo.outputPath(download.suggestedFilename());
  await download.saveAs(path);
  const { readFile: read } = await import('node:fs/promises');
  return { filename: download.suggestedFilename(), content: await read(path) };
}

test('B01 @smoke cold starts at the Pages subpath and loads a local OGM file', async ({ readyPage: page }) => {
  const before = await readCanvasLayout(page);
  expect(before.controls.find(control => control.id === 'SaveButton')?.enabled).toBe(false);

  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  const chooser = await chooserPromise;
  await chooser.setFiles({
    name: 'sample.ogm.txt',
    mimeType: 'text/plain',
    buffer: Buffer.from('CHAPTER01=00:00:00.000\nCHAPTER01NAME=Opening\nCHAPTER02=00:00:12.500\nCHAPTER02NAME=第二章\nCHAPTER03=00:00:27.000\nCHAPTER03NAME=Closing\n'),
  });

  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(control => control.id === 'SaveButton')?.enabled).toBe(true);
  await expect.poll(async () => (await readCanvasLayout(page)).controls.filter(control => control.id.startsWith('ChapterCell.Name.')).length).toBe(3);
});

test('B02–B04 @smoke imports, edits, undoes, redoes, previews, and downloads a fixed result', async ({ readyPage: page }, testInfo) => {
  await load(page, 'minimal-ogm.txt');
  await expect.poll(() => cellName(page, 'Name', 0)).toBe('Opening');
  await expect.poll(() => cellName(page, 'Name', 1)).toBe('第二章');

  const nameId = await cellId(page, 'Name', 0);
  await clickCanvasControl(page, nameId, { clickCount: 2 });
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control =>
    control.id === nameId && control.type === 'TextBox' && control.focused)).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('Revised opening');
  await page.keyboard.press('Enter');
  await expect.poll(() => cellName(page, 'Name', 0)).toBe('Revised opening');

  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'HistoryEntries' && control.visible)).toBe(true);
  await page.keyboard.press('Escape');
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press('Control+z');
  await expect.poll(() => cellName(page, 'Name', 0)).toBe('Opening');
  await page.keyboard.press('Control+y');
  await expect.poll(() => cellName(page, 'Name', 0)).toBe('Revised opening');

  await clickCanvasControl(page, 'PreviewWindow');
  await expect.poll(async () => {
    const layout = await readCanvasLayout(page);
    return layout.controls.some(control => control.name?.includes('Revised opening') === true);
  }).toBe(true);
  await page.keyboard.press('Escape');

  const downloaded = await save(page, testInfo);
  expect(downloaded.filename).toMatch(/\.txt$/i);
  const expected = await readFile(new URL('../fixtures/expected/edited-ogm.txt', import.meta.url));
  expect(downloaded.content.toString('utf8').replace(/\r\n/g, '\n'))
    .toBe(expected.toString('utf8').replace(/\r\n/g, '\n'));
});
