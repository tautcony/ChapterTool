import { fileURLToPath } from 'node:url';
import { expect, test } from '../support/fixtures';
import { clickCanvasControl, readCanvasLayout, typeIntoCanvasControl } from '../support/layout-observer';

type Column = 'Name' | 'Time' | 'Frames';

async function loadFixture(
  page: import('@playwright/test').Page,
  fixture: string,
  expectedReplacementPrompt?: 'SessionReplacementCancel' | 'SessionReplacementContinue',
): Promise<void> {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  const chooser = await chooserPromise;
  await chooser.setFiles(fileURLToPath(new URL(`../fixtures/${fixture}`, import.meta.url)));
  if (expectedReplacementPrompt) {
    await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control =>
      control.id === expectedReplacementPrompt && control.visible)).toBe(true);
    return;
  }
  if (fixture !== 'invalid.xml') {
    await expect.poll(async () => {
      const controls = (await readCanvasLayout(page)).controls;
      const loaded = controls.some(control => control.id === 'StatusText' && /^Loaded \d+ chapters$/i.test(control.name ?? ''));
      return loaded ? controls.filter(control => control.id.startsWith('ChapterCell.Number.') && control.visible).length : 0;
    }).toBeGreaterThan(0);
  }
}

async function rowCell(page: import('@playwright/test').Page, column: Column, row = 0) {
  const layout = await readCanvasLayout(page);
  const cells = layout.controls
    .filter(control => control.id.startsWith(`ChapterCell.${column}.`) && control.visible)
    .sort((left, right) => (left.bounds?.y ?? 0) - (right.bounds?.y ?? 0));
  const cell = cells[row];
  if (!cell) throw new Error(`Could not find visible ${column} cell in row ${row + 1}.`);
  return cell;
}

async function rowValue(page: import('@playwright/test').Page, column: Column, row = 0): Promise<string | null> {
  return (await rowCell(page, column, row)).name;
}

async function save(page: import('@playwright/test').Page, testInfo: import('@playwright/test').TestInfo) {
  const downloadPromise = page.waitForEvent('download');
  await clickCanvasControl(page, 'SaveButton');
  const download = await downloadPromise;
  expect(await download.failure()).toBeNull();
  const path = testInfo.outputPath(download.suggestedFilename());
  await download.saveAs(path);
  const { readFile } = await import('node:fs/promises');
  return { filename: download.suggestedFilename(), content: await readFile(path) };
}

test('B06 canceling replacement keeps the open document; confirming replaces it', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  const firstName = await rowCell(page, 'Name', 0);
  await typeIntoCanvasControl(page, firstName.id, 'Kept edit');
  await page.keyboard.press('Enter');
  await expect.poll(() => rowValue(page, 'Name', 0)).toBe('Kept edit');

  await loadFixture(page, 'unicode-ogm.txt', 'SessionReplacementCancel');
  await clickCanvasControl(page, 'SessionReplacementCancel');
  await expect.poll(async () => {
    const status = (await readCanvasLayout(page)).controls.find(control => control.id === 'StatusText');
    return status?.visible && /session is unchanged/i.test(status.name ?? '');
  }).toBe(true);
  await expect.poll(() => rowValue(page, 'Name', 0)).toBe('Kept edit');
  await expect.poll(() => rowValue(page, 'Name', 1)).toBe('第二章');
  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.filter(control =>
    control.id.startsWith('History.Entry.') && control.visible).length).toBe(2);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+z' : 'Control+z');
  await expect.poll(() => rowValue(page, 'Name', 0)).toBe('Opening');
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+Shift+Z' : 'Control+y');
  await expect.poll(() => rowValue(page, 'Name', 0)).toBe('Kept edit');

  await loadFixture(page, 'unicode-ogm.txt', 'SessionReplacementContinue');
  await clickCanvasControl(page, 'SessionReplacementContinue');
  await expect.poll(async () => {
    const status = (await readCanvasLayout(page)).controls.find(control => control.id === 'StatusText');
    return status?.visible && /^Loaded 2 chapters$/i.test(status.name ?? '');
  }).toBe(true);
  await expect.poll(() => rowValue(page, 'Name', 0)).toBe('開幕');
  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => {
    const layout = await readCanvasLayout(page);
    return layout.controls.filter(control => control.id.startsWith('History.Entry.')).length;
  }).toBe(1);
});

test('B07 malformed XML reports an error and retains the current document', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await loadFixture(page, 'invalid.xml');

  await expect.poll(() => rowValue(page, 'Name', 0)).toBe('Opening');
  await expect.poll(async () => {
    const layout = await readCanvasLayout(page);
    return layout.controls.some(control => control.id === 'StatusText' && /fail|invalid|error/i.test(control.name ?? ''));
  }).toBe(true);
  await expect.poll(async () => (await readCanvasLayout(page)).controls.filter(control => control.id.startsWith('ChapterCell.Name.') && control.visible).length).toBe(2);
});

test('B04 preview content and Save download contain the same chapter data', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await clickCanvasControl(page, 'PreviewWindow');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'ExportPreview.Content' && control.visible)).toBe(true);
  const previewNames = (await readCanvasLayout(page)).controls
    .filter(control => control.id === 'ExportPreview.Content')
    .map(control => control.name ?? '');
  expect(previewNames.join('\n')).toContain('Opening');
  expect(previewNames.join('\n')).toContain('第二章');
  await clickCanvasControl(page, 'SecondarySurface.Close');

  const downloaded = await save(page, testInfo);
  expect(downloaded.content.toString('utf8')).toContain('Opening');
  expect(downloaded.content.toString('utf8')).toContain('第二章');
  const expected = await (await import('node:fs/promises')).readFile(new URL('../fixtures/minimal-ogm.txt', import.meta.url));
  expect(downloaded.content.toString('utf8').replace(/\r\n/g, '\n'))
    .toBe(expected.toString('utf8').replace(/\r\n/g, '\n'));
});
