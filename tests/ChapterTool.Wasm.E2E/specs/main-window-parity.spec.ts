import { fileURLToPath } from 'node:url';
import { readFile } from 'node:fs/promises';
import { expect, test } from '../support/fixtures';
import type { Page, TestInfo } from '@playwright/test';
import { chooseCanvasControlOption, clickCanvasControl, clickCanvasControlByName as clickControlByName, readCanvasLayout, typeIntoCanvasControl } from '../support/layout-observer';

type Downloaded = { filename: string; content: Buffer };

async function controls(page: Page) {
  return (await readCanvasLayout(page)).controls.filter(control => control.visible);
}

async function loadFixture(page: Page, fixture: string) {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles(fileURLToPath(new URL(`../fixtures/${fixture}`, import.meta.url)));
}

async function loadBytes(page: Page, name: string, buffer: Buffer) {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles({ name, mimeType: 'text/plain', buffer });
}

async function downloadText(page: Page, testInfo: TestInfo): Promise<Downloaded> {
  const downloadPromise = page.waitForEvent('download', { timeout: 10_000 });
  await clickCanvasControl(page, 'SaveButton');
  const download = await downloadPromise;
  expect(await download.failure()).toBeNull();
  const path = testInfo.outputPath(download.suggestedFilename());
  await download.saveAs(path);
  return { filename: download.suggestedFilename(), content: await readFile(path) };
}

async function select(page: Page, id: string, index: number) {
  await chooseCanvasControlOption(page, id, index);
}

async function editNamedCell(page: Page, currentName: string, value: string) {
  const cell = (await controls(page)).find(item => item.id.startsWith('ChapterCell.Name.') && item.name === currentName && item.visible);
  if (!cell) throw new Error(`Visible chapter-name cell ${JSON.stringify(currentName)} was not found.`);
  await clickCanvasControl(page, cell.id, { clickCount: 2 });
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(item => item.id === cell.id && item.type === 'TextBox' && item.visible)).toBe(true);
  await clickCanvasControl(page, cell.id);
  await expect.poll(async () => (await controls(page)).some(item =>
    item.id === cell.id && item.type === 'TextBox' && item.focused)).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type(value);
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await controls(page)).some(item =>
    item.id === cell.id && item.type !== 'TextBox' && item.name === value)).toBe(true);
}

function textFor(controlsNow: Awaited<ReturnType<typeof controls>>, predicate: (name: string) => boolean) {
  return controlsNow.find(item => item.name !== null && predicate(item.name));
}

function nameMatchesVisibleCandidate(name: string | null | undefined, candidate: string): boolean {
  return name === candidate || name?.includes(`preview ${candidate};`) === true;
}

function visibleCandidateNameCell(items: Awaited<ReturnType<typeof controls>>, candidate: string) {
  return items.find(item => item.id.startsWith('ChapterCell.Name.') && nameMatchesVisibleCandidate(item.name, candidate));
}

function visibleCandidateTimeCell(items: Awaited<ReturnType<typeof controls>>, candidate: string) {
  return items.find(item => item.id.startsWith('ChapterPreviewCell.Time.') && item.name?.includes(`preview ${candidate};`));
}

async function expectCanvasControlsClipped(page: Page) {
  const layout = await readCanvasLayout(page);
  const primary = new Set(['ChapterGrid', 'AdvancedOptions', 'ExpressionText', 'LoadButton', 'SaveButton']);
  for (const item of layout.controls.filter(control => control.visible && primary.has(control.id) && control.bounds && control.clipBounds)) {
    expect(item.bounds!.x, `${item.id} left edge`).toBeGreaterThanOrEqual(-1);
    expect(item.bounds!.y, `${item.id} top edge`).toBeGreaterThanOrEqual(-1);
    expect(item.bounds!.x + item.bounds!.width, `${item.id} right edge`).toBeLessThanOrEqual(layout.canvas.width + 1);
    expect(item.bounds!.y + item.bounds!.height, `${item.id} bottom edge`).toBeLessThanOrEqual(layout.canvas.height + 1);
  }
}

test('changing naming after applying the main expression does not run the expression again', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => textFor(await controls(page), name => name.includes('00:00:06.250'))).toBeDefined();
  await clickCanvasControl(page, 'ApplyContentPreview');
  await expect.poll(async () => textFor(await controls(page), name => name.includes('00:00:06.250'))).toBeDefined();
  await select(page, 'ChapterNameMode', 1);
  await clickCanvasControl(page, 'PreviewContentOptions');
  await expect.poll(async () => textFor(await controls(page), name => name.includes('Chapter 02'))).toBeDefined();
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:00:06.250'))).toBe(true);
  await clickCanvasControl(page, 'ApplyContentPreview');
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:00:06.250'))).toBe(true);
  expect((await downloadText(page, testInfo)).content.toString('utf8')).toContain('00:00:06.250');
});

test('chapter names and changed-name previews stay on one line at supported widths', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await select(page, 'ChapterNameMode', 1);
  await clickCanvasControl(page, 'PreviewContentOptions');
  await expect.poll(async () => textFor(await controls(page), name => name.includes('Chapter 02'))).toBeDefined();
  const initialNameCell = (await controls(page)).find(item => item.id.startsWith('ChapterCell.Name.') && item.name?.includes('Chapter 02'))!;
  const originalCellHeight = initialNameCell.bounds!.height;
  for (const viewport of [
    { name: 'default', width: 1280, height: 800 },
    { name: 'medium', width: 900, height: 600 },
    { name: 'wide', width: 1920, height: 1080 },
    { name: 'narrow', width: 390, height: 844 },
  ]) {
    await page.setViewportSize(viewport);
    if (viewport.name === 'narrow') {
      const grid = (await controls(page)).find(item => item.id === 'ChapterGrid')!.bounds!;
      await page.mouse.move(grid.x + grid.width / 2, grid.y + grid.height / 2);
      await page.mouse.wheel(180, 0);
    }
    const layout = await readCanvasLayout(page);
    const nameCell = layout.controls.find(item => item.id.startsWith('ChapterCell.Name.') && item.name?.includes('Chapter 02') && item.visible);
    expect(nameCell).toBeDefined();
    expect(nameCell!.bounds!.width).toBeGreaterThanOrEqual(160);
    expect(nameCell!.clipBounds).not.toBeNull();
    const clip = nameCell!.clipBounds!;
    expect(nameCell!.bounds!.x).toBeGreaterThanOrEqual(clip.x);
    expect(nameCell!.bounds!.x + nameCell!.bounds!.width).toBeLessThanOrEqual(clip.x + clip.width);
    await expectCanvasControlsClipped(page);
    await page.screenshot({ path: testInfo.outputPath(`chapter-names-${viewport.name}.png`), fullPage: true });
  }

  await clickCanvasControl(page, 'ApplyContentPreview');
  await page.setViewportSize({ width: 1280, height: 800 });
  await editNamedCell(page, 'Chapter 02', 'A deliberately long chapter name that remains one editable line');
  const editedNameCell = (await controls(page)).find(item => item.id.startsWith('ChapterCell.Name.') && item.name?.includes('A deliberately long chapter name'));
  expect(editedNameCell).toBeDefined();
  expect(editedNameCell!.bounds!.height).toBeLessThanOrEqual(originalCellHeight + 1);
  expect((await downloadText(page, testInfo)).content.toString('utf8')).toContain('A deliberately long chapter name that remains one editable line');
});

test('main candidate actions remain reachable at supported sizes and capture review images', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await typeIntoCanvasControl(page, 'OrderShift', '1');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => textFor(await controls(page), name => name.includes('00:00:06.250'))).toBeDefined();
  for (const viewport of [
    { name: 'default', width: 1280, height: 800 },
    { name: 'wide', width: 1920, height: 1080 },
    { name: 'narrow', width: 390, height: 844 },
    { name: 'medium', width: 600, height: 720 },
    { name: 'short', width: 390, height: 640 },
    { name: 'landscape', width: 844, height: 390 },
  ]) {
    await page.setViewportSize(viewport);
    const layout = await readCanvasLayout(page);
    const apply = layout.controls.find(item => item.id === 'ApplyContentPreview' && item.visible);
    const load = layout.controls.find(item => item.id === 'LoadButton' && item.visible);
    expect(apply).toBeDefined();
    expect(apply!.enabled).toBe(true);
    expect(apply!.bounds).not.toBeNull();
    expect(apply!.clipBounds).not.toBeNull();
    expect(load).toBeDefined();
    expect(load!.bounds).not.toBeNull();
    expect(load!.bounds!.width).toBeGreaterThan(0);
    expect(load!.clipBounds).not.toBeNull();
    expect(apply!.bounds!.x).toBeGreaterThanOrEqual(apply!.clipBounds!.x);
    expect(apply!.bounds!.y).toBeGreaterThanOrEqual(apply!.clipBounds!.y);
    expect(apply!.bounds!.x + apply!.bounds!.width).toBeLessThanOrEqual(apply!.clipBounds!.x + apply!.clipBounds!.width);
    expect(apply!.bounds!.y + apply!.bounds!.height).toBeLessThanOrEqual(apply!.clipBounds!.y + apply!.clipBounds!.height);
    const cancel = layout.controls.find(item => item.id === 'CancelContentPreview' && item.visible);
    expect(cancel).toBeDefined();
    expect(cancel!.bounds).not.toBeNull();
    expect(cancel!.clipBounds).not.toBeNull();
    expect(cancel!.bounds!.x).toBeGreaterThanOrEqual(cancel!.clipBounds!.x);
    expect(cancel!.bounds!.x + cancel!.bounds!.width).toBeLessThanOrEqual(cancel!.clipBounds!.x + cancel!.clipBounds!.width);
    if (viewport.name === 'default') expect(Math.abs(apply!.bounds!.y - cancel!.bounds!.y)).toBeLessThan(1);
    if (viewport.name === 'landscape') {
      for (const [id, labelId] of [['ExportFormat', 'ExportFormatLabel'], ['XmlLanguage', 'XmlLanguageLabel']] as const) {
        const field = layout.controls.find(item => item.id === id && item.visible)!;
        const label = layout.controls.find(item => item.id === labelId && item.visible)!;
        expect(field.bounds!.width).toBeGreaterThanOrEqual(100);
        expect(label.bounds!.x + label.bounds!.width).toBeLessThanOrEqual(field.bounds!.x);
      }
    }
    await expectCanvasControlsClipped(page);
    await page.screenshot({ path: testInfo.outputPath(`main-${viewport.name}.png`), fullPage: true });
  }
});

test('main load menu exposes reload and append without a context click', async ({ readyPage: page }) => {
  const first = fileURLToPath(new URL('../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/00001_Hidan_no_Aria_AA.mpls', import.meta.url));
  const second = fileURLToPath(new URL('../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/00020_Terminator2.mpls', import.meta.url));
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles(first);
  await expect.poll(async () => (await controls(page)).some(item => item.id.startsWith('ChapterCell.Number.'))).toBe(true);
  const initialRows = (await controls(page)).filter(item => item.id.startsWith('ChapterCell.Number.')).length;
  const openMenu = async () => {
    const bounds = (await controls(page)).find(item => item.id === 'LoadButton')!.bounds!;
    await page.mouse.click(bounds.x + bounds.width - 8, bounds.y + bounds.height / 2);
    await expect.poll(async () => (await controls(page)).some(item => item.id === 'LoadMenu.Reload')).toBe(true);
  };
  await openMenu();
  const menu = await controls(page);
  expect(menu.find(item => item.id === 'LoadMenu.Reload')?.enabled).toBe(true);
  expect(menu.find(item => item.id === 'LoadMenu.AppendMpls')?.enabled).toBe(true);
  await clickCanvasControl(page, 'LoadMenu.Reload');
  await clickCanvasControl(page, 'SessionReplacementContinue');
  await expect.poll(async () => (await controls(page)).filter(item => item.id.startsWith('ChapterCell.Number.')).length).toBe(initialRows);
  await openMenu();
  const appendChooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadMenu.AppendMpls');
  await (await appendChooser).setFiles(second);
  await expect.poll(async () => (await controls(page)).filter(item => item.id.startsWith('ChapterCell.Number.')).length, { timeout: 30_000 }).toBeGreaterThan(initialRows);
});

test('combined main options stay a draft until one apply and preserve grid state', async ({ readyPage: page }, testInfo) => {
  const chaptersText = Array.from({ length: 36 }, (_, index) => {
    const number = String(index + 1).padStart(2, '0');
    const totalSeconds = index * 5;
    const minutes = String(Math.floor(totalSeconds / 60)).padStart(2, '0');
    const seconds = String(totalSeconds % 60).padStart(2, '0');
    return `CHAPTER${number}=${`00:${minutes}:${seconds}.000`}\nCHAPTER${number}NAME=Original ${number}`;
  }).join('\n');
  await loadBytes(page, 'main-options.txt', Buffer.from(chaptersText));
  const gridRect = (await readCanvasLayout(page)).controls.find(item => item.id === 'ChapterGrid')!.bounds!;
  await page.mouse.move(gridRect.x + gridRect.width / 2, gridRect.y + gridRect.height / 2);
  await page.mouse.wheel(0, 2000);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Number.') && item.name === '36')).toBe(true);
  await page.mouse.wheel(0, -2000);
  const templateChooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'ChapterNameTemplateFile');
  await (await templateChooser).setFiles({ name: 'chapter-names.txt', mimeType: 'text/plain', buffer: Buffer.from(Array.from({ length: 36 }, (_, index) => `Candidate ${index + 1}`).join('\n')) });
  await typeIntoCanvasControl(page, 'OrderShift', '2');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => visibleCandidateNameCell(await controls(page), 'Candidate 2')).toBeDefined();
  expect(visibleCandidateTimeCell(await controls(page), '00:00:02.500')).toBeDefined();
  const before = await downloadText(page, testInfo);
  expect(before.content.toString('utf8')).toContain('CHAPTER02NAME=Original 02');
  expect(before.content.toString('utf8')).not.toContain('Candidate 2');

  const secondRow = visibleCandidateNameCell(await controls(page), 'Candidate 2');
  expect(secondRow).toBeDefined();
  await clickCanvasControl(page, secondRow!.id);
  expect(visibleCandidateNameCell(await controls(page), 'Candidate 2')?.selected).toBe(true);
  const grid = await readCanvasLayout(page);
  const scrolledGridRect = grid.controls.find(item => item.id === 'ChapterGrid')!.bounds!;
  await page.mouse.move(scrolledGridRect.x + scrolledGridRect.width / 2, scrolledGridRect.y + scrolledGridRect.height / 2);
  await page.mouse.wheel(0, 1500);
  const lastRow = visibleCandidateNameCell(await controls(page), 'Candidate 36');
  expect(lastRow).toBeDefined();
  const selectionModifier = process.platform === 'darwin' ? 'Meta' : 'Control';
  await page.keyboard.down(selectionModifier);
  await page.mouse.click(lastRow!.bounds!.x + lastRow!.bounds!.width / 2, lastRow!.bounds!.y + lastRow!.bounds!.height / 2);
  await page.keyboard.up(selectionModifier);
  expect(visibleCandidateNameCell(await controls(page), 'Candidate 36')?.selected).toBe(true);
  expect(visibleCandidateNameCell(await controls(page), 'Candidate 36')).toBeDefined();
  await clickCanvasControl(page, 'ApplyContentPreview');
  expect(visibleCandidateNameCell(await controls(page), 'Candidate 36')).toBeDefined();
  const lastRowAfterApply = visibleCandidateNameCell(await controls(page), 'Candidate 36');
  expect(lastRowAfterApply?.selected).toBe(true);
  await page.mouse.move(scrolledGridRect.x + scrolledGridRect.width / 2, scrolledGridRect.y + scrolledGridRect.height / 2);
  await page.mouse.wheel(0, -1500);
  await expect.poll(async () => visibleCandidateNameCell(await controls(page), 'Candidate 2')).toBeDefined();
  const secondRowAfterApply = visibleCandidateNameCell(await controls(page), 'Candidate 2');
  expect(secondRowAfterApply?.selected).toBe(true);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:00:02.500'))).toBe(true);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Number.') && item.name?.endsWith('4'))).toBe(true);
  expect(lastRowAfterApply?.name).toBe('Candidate 36');
  await clickCanvasControl(page, secondRowAfterApply!.id);
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+z' : 'Control+z');
  await expect.poll(async () => (await controls(page)).some(item => item.id.startsWith('ChapterCell.Name.') && item.name === 'Original 02')).toBe(true);
  expect((await controls(page)).find(item => item.id.startsWith('ChapterCell.Name.') && item.name === 'Original 02')?.selected).toBe(true);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Number.') && item.name === '2')).toBe(true);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:00:05.000'))).toBe(true);
});

test('1000-row combined preview shows and applies the final candidate', async ({ readyPage: page }) => {
  test.setTimeout(90_000);
  const rowCount = 1000;
  const chaptersText = Array.from({ length: rowCount }, (_, index) => {
    const number = String(index + 1).padStart(2, '0');
    const totalSeconds = index * 5;
    const hours = String(Math.floor(totalSeconds / 3600)).padStart(2, '0');
    const minutes = String(Math.floor(totalSeconds % 3600 / 60)).padStart(2, '0');
    const seconds = String(totalSeconds % 60).padStart(2, '0');
    return `CHAPTER${number}=${hours}:${minutes}:${seconds}.000\nCHAPTER${number}NAME=Original ${number}`;
  }).join('\n');
  await loadBytes(page, 'large-main-options.txt', Buffer.from(chaptersText));
  const gridBounds = (await readCanvasLayout(page)).controls.find(item => item.id === 'ChapterGrid')!.bounds!;
  await page.mouse.move(gridBounds.x + gridBounds.width / 2, gridBounds.y + gridBounds.height / 2);
  await page.mouse.wheel(0, 100_000);
  await expect.poll(async () => (await controls(page)).some(item => item.id.startsWith('ChapterCell.Number.') && item.name === '1000'), { timeout: 30_000 }).toBe(true);
  await page.mouse.wheel(0, -100_000);
  const templateChooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'ChapterNameTemplateFile');
  await (await templateChooser).setFiles({ name: 'large-chapter-names.txt', mimeType: 'text/plain', buffer: Buffer.from(Array.from({ length: rowCount }, (_, index) => `Candidate ${index + 1}`).join('\n')) });
  await typeIntoCanvasControl(page, 'OrderShift', '1');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await page.mouse.move(gridBounds.x + gridBounds.width / 2, gridBounds.y + gridBounds.height / 2);
  await page.mouse.wheel(0, 100_000);
  await expect.poll(async () => (await controls(page)).some(item => item.id.startsWith('ChapterCell.Number.') && nameMatchesVisibleCandidate(item.name, '1001')), { timeout: 30_000 }).toBe(true);
  expect(visibleCandidateNameCell(await controls(page), 'Candidate 1000')).toBeDefined();
  expect(visibleCandidateTimeCell(await controls(page), '00:41:37.500')).toBeDefined();
  await clickCanvasControl(page, 'ApplyContentPreview');
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Number.') && nameMatchesVisibleCandidate(item.name, '1001'))).toBe(true);
  expect(visibleCandidateNameCell(await controls(page), 'Candidate 1000')).toBeDefined();
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:41:37.500'))).toBe(true);
});

test('expression review cancellation leaves the main candidate and committed content intact', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await typeIntoCanvasControl(page, 'OrderShift', '1');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => (await controls(page)).some(item => item.id.startsWith('ChapterPreviewCell.Time.') && item.name?.includes('00:00:06.250'))).toBe(true);
  const beforeCandidate = (await controls(page)).find(item => item.id.startsWith('ChapterPreviewCell.Time.') && item.name?.includes('00:00:06.250'));
  expect(beforeCandidate).toBeDefined();
  await clickCanvasControl(page, 'ChapterGrid', { button: 'right' });
  await clickCanvasControl(page, 'Expression.Tool.Open');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(true);
  await typeIntoCanvasControl(page, 'Expression.Tool.Text', 't * 2');
  await expect.poll(async () => (await controls(page)).some(item => item.name?.includes('00:00:25.000'))).toBe(true);
  await clickCanvasControl(page, 'Expression.Tool.Cancel');
  expect((await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(false);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterPreviewCell.Time.') && item.name?.includes('00:00:06.250'))).toBe(true);
  expect((await downloadText(page, testInfo)).content.toString('utf8')).toContain('00:00:12.500');
});

test('settings drafts apply live, cancel rolls them back, and saved defaults keep session outputs', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await clickCanvasControl(page, 'SettingsWindow');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'SettingsTool')).toBe(true);
  await clickCanvasControl(page, 'Settings.Tab.Appearance');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.ThemePreset')).toBe(true);
  const before = (await controls(page)).find(item => item.id === 'Settings.ThemePreset')?.value;
  await chooseCanvasControlOption(page, 'Settings.ThemePreset', 1);
  expect((await controls(page)).find(item => item.id === 'Settings.ThemePreset')?.value).not.toBe(before);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.CloseConfirmation.Discard')).toBe(true);
  await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Appearance');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.ThemePreset')).toBe(true);
  expect((await controls(page)).find(item => item.id === 'Settings.ThemePreset')?.value).toBe(before);
  await chooseCanvasControlOption(page, 'Settings.ThemePreset', 1);
  await clickCanvasControl(page, 'Settings.Save');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'SettingsTool')).toBe(false);
  expect((await readCanvasLayout(page)).controls.some(item => item.id === 'SettingsWindow')).toBe(true);
});

async function clickCanvasControlByName(page: Page, name: string) {
  await clickControlByName(page, name);
}
