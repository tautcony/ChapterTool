import { readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { expect, test } from '../support/fixtures';
import {
  chooseCanvasControlOption,
  clickCanvasControl,
  findCanvasControl,
  readCanvasLayout,
  type CanvasControl,
} from '../support/layout-observer';

type Page = import('@playwright/test').Page;
type TestInfo = import('@playwright/test').TestInfo;
type Column = 'Number' | 'Time' | 'Name' | 'Frames';
const editModifier = process.platform === 'darwin' ? 'Meta' : 'Control';

async function clickControl(page: Page, control: CanvasControl, clickCount = 1): Promise<void> {
  await clickCanvasControl(page, control.id, { clickCount });
}

async function controls(page: Page): Promise<CanvasControl[]> {
  return (await readCanvasLayout(page)).controls;
}

async function named(page: Page, id: string): Promise<string | null> {
  return (await controls(page)).find(control => control.id === id)?.name ?? null;
}

async function withPrefix(page: Page, prefix: string): Promise<CanvasControl[]> {
  return (await controls(page)).filter(control => control.id.startsWith(prefix) && control.visible)
    .sort((left, right) => (left.bounds?.y ?? 0) - (right.bounds?.y ?? 0));
}

async function cell(page: Page, column: Column, row = 0): Promise<CanvasControl> {
  const result = (await withPrefix(page, `ChapterCell.${column}.`))[row];
  if (!result) throw new Error(`Could not find visible ${column} cell in row ${row + 1}.`);
  return result;
}

async function cellValue(page: Page, column: Column, row = 0): Promise<string | null> {
  return (await cell(page, column, row)).name;
}

async function tryCellValue(page: Page, column: Column, row = 0): Promise<string | null> {
  return (await withPrefix(page, `ChapterCell.${column}.`))[row]?.name ?? null;
}

async function editCell(page: Page, column: Column, row: number, value: string, key = 'Enter'): Promise<void> {
  const target = await cell(page, column, row);
  await clickCanvasControl(page, target.id, { clickCount: 2 });
  await expect.poll(async () => (await controls(page)).find(control => control.id === target.id && control.visible)?.type).toBe('TextBox');
  await clickCanvasControl(page, target.id);
  await expect.poll(async () => (await controls(page)).find(control => control.id === target.id && control.visible)?.focused).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type(value);
  await expect.poll(async () => (await controls(page)).find(control => control.id === target.id && control.visible)?.value).toBe(value);
  await page.keyboard.press(key);
  await expect.poll(async () => (await controls(page)).find(control => control.id === target.id && control.visible)?.type).not.toBe('TextBox');
  if ((await controls(page)).some(control => control.visible && control.type === 'TextBox' && control.focused)) {
    await page.keyboard.press('Escape');
  }
}

async function loadPath(page: Page, path: URL | string, name?: string, bytes?: Buffer): Promise<void> {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  const chooser = await chooserPromise;
  if (bytes) {
    await chooser.setFiles({ name: name ?? 'input.txt', mimeType: 'text/plain', buffer: bytes });
  } else {
    await chooser.setFiles(fileURLToPath(path as URL));
  }
}

async function loadFixture(page: Page, fixture: string): Promise<void> {
  await loadPath(page, new URL(`../fixtures/${fixture}`, import.meta.url));
  await expect.poll(async () => {
    const layout = await readCanvasLayout(page);
    const loaded = layout.controls.some(control => control.id === 'StatusText' && /^Loaded \d+ chapters$/i.test(control.name ?? ''));
    const rows = layout.controls.filter(control => control.id.startsWith('ChapterCell.Number.') && control.visible).length;
    return loaded ? rows : 0;
  }).toBeGreaterThan(0);
}

async function save(page: Page, testInfo: TestInfo) {
  const downloadPromise = page.waitForEvent('download', { timeout: 20_000 });
  await clickCanvasControl(page, 'SaveButton');
  const download = await downloadPromise;
  expect(await download.failure()).toBeNull();
  const path = testInfo.outputPath(download.suggestedFilename());
  await download.saveAs(path);
  const { readFile: read } = await import('node:fs/promises');
  return { filename: download.suggestedFilename(), bytes: await read(path) };
}

async function saveWithShortcut(page: Page, testInfo: TestInfo, shortcut: string) {
  const downloadPromise = page.waitForEvent('download', { timeout: 20_000 });
  await page.keyboard.press(shortcut);
  const download = await downloadPromise;
  expect(await download.failure()).toBeNull();
  const path = testInfo.outputPath(download.suggestedFilename());
  await download.saveAs(path);
  const { readFile: read } = await import('node:fs/promises');
  return { filename: download.suggestedFilename(), bytes: await read(path) };
}

async function chooseOption(page: Page, comboId: string, optionName: string): Promise<void> {
  await clickCanvasControl(page, comboId);
  const visibleOptions = async () => {
    const visible = (await controls(page)).filter(control => control.visible && control.type === 'ComboBoxItem' && control.name !== null && control.bounds !== null)
      .sort((left, right) => (left.bounds?.y ?? 0) - (right.bounds?.y ?? 0));
    return visible.map(control => control.name!);
  };
  await expect.poll(async () => (await visibleOptions()).includes(optionName)).toBe(true);
  const optionIndex = (await visibleOptions()).indexOf(optionName);
  if (optionIndex < 0) throw new Error(`Visible option ${optionName} was not found for ${comboId}.`);
  await page.keyboard.press('Home');
  for (let index = 0; index < optionIndex; index += 1) await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await controls(page)).find(control => control.id === comboId)?.value).toContain(optionName);
}

async function typeControl(page: Page, id: string, value: string): Promise<void> {
  await clickCanvasControl(page, id);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type(value);
  await expect.poll(async () => (await findCanvasControl(page, id)).value).toBe(value);
}

test('P01 naming review commits once and settings cannot replay it', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await clickCanvasControl(page, 'ChapterNameMode');
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await controls(page)).find(control => control.id === 'ChapterNameMode')?.value)
    .toContain('Standard template');
  await clickCanvasControl(page, 'PreviewContentOptions');
  await expect.poll(async () => (await controls(page)).some(control => control.visible
    && control.name?.includes('Opening') && control.name.includes('Chapter 01'))).toBe(true);
  await expect.poll(async () => (await controls(page)).some(control => control.visible
    && control.name?.includes('第二章') && control.name.includes('Chapter 02'))).toBe(true);
  await clickCanvasControl(page, 'ApplyContentPreview');
  await expect.poll(() => cellValue(page, 'Name', 0)).toBe('Chapter 01');
  await editCell(page, 'Name', 0, 'Manual edit');
  await expect.poll(() => cellValue(page, 'Name', 0)).toBe('Manual edit');
  const before = await save(page, testInfo);

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Output');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Settings.DefaultXmlLanguage' && control.visible)).toBe(true);
  const xmlOptions = await withPrefix(page, 'Settings.DefaultXmlLanguage');
  expect(xmlOptions).toHaveLength(1);
  await chooseOption(page, 'Settings.DefaultXmlLanguage', 'ja（Japanese）');
  await clickCanvasControl(page, 'Settings.Save');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  const after = await save(page, testInfo);
  expect(after.bytes.equals(before.bytes)).toBe(true);
  expect(after.bytes.toString('utf8')).toContain('Manual edit');
  await chooseOption(page, 'ExportFormat', 'XML');
  for (const [option, code] of [['ja（Japanese）', 'ja'], ['zh（Chinese）', 'zh']]) {
    await chooseOption(page, 'XmlLanguage', option);
    const xml = await save(page, testInfo);
    const text = xml.bytes.toString('utf8');
    expect(text).toContain(`<ChapterLanguage>${code}</ChapterLanguage>`);
    expect(text).toContain('Manual edit');
    expect(text).toContain('Chapter 02');
  }
  await clickCanvasControl(page, 'HistoryButton');
  expect((await withPrefix(page, 'History.Entry.')).length).toBeGreaterThanOrEqual(3);
  await clickCanvasControl(page, 'SecondarySurface.Close');
});

for (const [fixture, originalTime, convertedTime] of [
  ['00001_fch.mpls', '00:15:32.515', '00:14:54.320'],
  ['00001_Hidan_no_Aria_AA.mpls', '00:01:14.992', '00:01:11.920'],
] as const) {
  test(`P10 FPS review is read-only and applies one exact conversion with Undo (${fixture})`, async ({ readyPage: page }, testInfo) => {
    const bytes = await readFile(new URL(`../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/${fixture}`, import.meta.url));
    await loadPath(page, 'unused', fixture, bytes);
    await expect.poll(async () => {
      const current = await controls(page);
      return current.some(control => control.id === 'StatusText' && control.name?.startsWith('Loaded '))
        && current.some(control => control.id.startsWith('ChapterCell.Number.') && control.visible);
    }).toBe(true);
    const before = await cellValue(page, 'Time', 1);
    expect(before).toBe(originalTime);
    await chooseOption(page, 'FrameRateBox', '25000 / 1000');
    await clickCanvasControl(page, 'ChangeFpsButton');
    await expect.poll(async () => (await controls(page)).some(control => control.id === 'ApplyContentPreview' && control.visible)).toBe(true);
    await expect.poll(async () => (await controls(page)).some(control =>
      control.visible && control.name?.includes(originalTime) && control.name.includes(convertedTime))).toBe(true);
    await clickCanvasControl(page, 'CancelContentPreview');
    await expect.poll(() => cellValue(page, 'Time', 1)).toBe(before);
    expect((await save(page, testInfo)).bytes.toString('utf8')).toContain(before!);

    await clickCanvasControl(page, 'ChangeFpsButton');
    await expect.poll(async () => (await controls(page)).some(control => control.id === 'ApplyContentPreview' && control.visible)).toBe(true);
    await clickCanvasControl(page, 'ApplyContentPreview');
    await expect.poll(() => cellValue(page, 'Time', 1)).toBe(convertedTime);
    const after = await cellValue(page, 'Time', 1);
    expect((await save(page, testInfo)).bytes.toString('utf8')).toContain(convertedTime);
    await clickCanvasControl(page, 'ChapterCell.Number.1');
    await page.keyboard.press(`${editModifier}+z`);
    await expect.poll(() => cellValue(page, 'Time', 1)).toBe(before);
    await page.keyboard.press(`${editModifier}+Shift+z`);
    await expect.poll(() => cellValue(page, 'Time', 1)).toBe(after);
    await clickCanvasControl(page, 'HistoryButton');
    expect((await withPrefix(page, 'History.Entry.')).length).toBe(2);
  });
}

test('P11 settings validate the draft and preserve it after storage failure', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  const initial = await page.evaluate(() => localStorage.getItem('chaptertool.wasm.settings'));
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Settings.FrameDisplayMode' && control.visible)).toBe(true);
  await chooseOption(page, 'Settings.FrameDisplayMode', 'Keep decimal places');
  await clickCanvasControl(page, 'Settings.Save');
  const saved = await page.evaluate(() => localStorage.getItem('chaptertool.wasm.settings'));
  expect(saved).not.toBe(initial);

  await clickCanvasControl(page, 'Settings.Tab.Appearance');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Settings.ThemePreset' && control.visible)).toBe(true);
  await chooseOption(page, 'Settings.ThemePreset', 'Ayu Dark');
  await page.evaluate(() => {
    const original = Storage.prototype.setItem;
    Object.defineProperty(Storage.prototype, 'setItem', {
      configurable: true,
      value: function (key: string, value: string) {
        if (key === 'chaptertool.wasm.settings') throw new DOMException('Unavailable', 'QuotaExceededError');
        return original.call(this, key, value);
      },
    });
  });
  await clickCanvasControl(page, 'Settings.Save');
  expect(await page.evaluate(() => localStorage.getItem('chaptertool.wasm.settings'))).toBe(saved);
  expect((await controls(page)).some(control => control.id === 'Settings.ThemePreset' && control.visible)).toBe(true);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Settings.CloseConfirmation.Discard' && control.visible)).toBe(true);
  await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
  await editCell(page, 'Name', 0, 'Storage failure edit');
  await expect.poll(() => named(page, 'StatusText')).toBe('Updated');
  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => (await withPrefix(page, 'History.Entry.')).length).toBe(2);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect((await save(page, testInfo)).bytes.toString('utf8')).toContain('Storage failure edit');
});

async function selectedClip(page: Page): Promise<string | null> {
  return (await controls(page)).find(control => control.id === 'ClipSelector' && control.visible)?.value ?? null;
}

test('narrow viewports allow switching clips from the visible selector', async ({ readyPage: page }) => {
  await loadPath(page, new URL('../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/00001_Hidan_no_Aria_AA.mpls', import.meta.url));
  await expect.poll(() => selectedClip(page)).toBeTruthy();
  const firstClip = await selectedClip(page);
  for (const [width, index] of [[320, 1], [390, 0]] as const) {
    await page.setViewportSize({ width, height: 640 });
    await expect.poll(async () => (await readCanvasLayout(page)).canvas.width).toBe(width);
    await chooseCanvasControlOption(page, 'ClipSelector', index);
    await expect.poll(() => selectedClip(page)).toBeTruthy();
    await expect.poll(async () => (await selectedClip(page)) === firstClip).toBe(index === 0);
  }
});

test('P12 row command prerequisites and clip shortcuts preserve bounds', async ({ readyPage: page }) => {
  await page.keyboard.press('Insert');
  await page.keyboard.press('Delete');
  expect((await withPrefix(page, 'ChapterCell.Name.')).length).toBe(0);
  const bytes = await readFile(new URL('../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/00001_Hidan_no_Aria_AA.mpls', import.meta.url));
  await loadPath(page, 'unused', '00001_Hidan_no_Aria_AA.mpls', bytes);
  await expect.poll(() => selectedClip(page)).toBeTruthy();
  const firstClip = await selectedClip(page);
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press('PageUp');
  await expect.poll(() => selectedClip(page)).toBe(firstClip);
  await page.keyboard.press('PageDown');
  await expect.poll(() => selectedClip(page)).not.toBe(firstClip);
  const finalClip = await selectedClip(page);
  await page.keyboard.press('PageDown');
  await expect.poll(() => selectedClip(page)).toBe(finalClip);
  const firstRow = await cell(page, 'Number', 0);
  await clickControl(page, firstRow);
  const rowsBefore = (await withPrefix(page, 'ChapterCell.Name.')).length;
  await page.keyboard.press('Delete');
  await expect.poll(async () => (await withPrefix(page, 'ChapterCell.Name.')).length).toBe(rowsBefore - 1);
  await page.keyboard.press(`${editModifier}+z`);
  await expect.poll(async () => (await withPrefix(page, 'ChapterCell.Name.')).length).toBe(rowsBefore);
});

test('P02 cells commit once, reject invalid input, cancel, and retain text undo', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await chooseOption(page, 'FrameRateBox', '25000 / 1000');
  const originalFrames = await cellValue(page, 'Frames', 1);
  await editCell(page, 'Frames', 1, '240', 'Escape');
  await expect.poll(() => cellValue(page, 'Frames', 1)).toBe(originalFrames);
  await editCell(page, 'Frames', 1, '240');
  await expect.poll(() => cellValue(page, 'Frames', 1)).toBe('240');
  await expect.poll(() => cellValue(page, 'Time', 1)).toBe('00:00:09.600');
  const frameCommit = await save(page, testInfo);
  expect(frameCommit.bytes.toString('utf8')).toContain('CHAPTER02=00:00:09.600');
  expect(frameCommit.bytes.toString('utf8')).not.toContain('CHAPTER02=00:00:12.500');
  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => (await withPrefix(page, 'History.Entry.')).length).toBe(2);
  await page.keyboard.press('Escape');
  await expect.poll(() => cellValue(page, 'Frames', 1)).toBe('240');
  await expect.poll(() => cellValue(page, 'Time', 1)).toBe('00:00:09.600');
  const committedFrameEdit = await save(page, testInfo);
  expect(committedFrameEdit.bytes.toString('utf8')).toContain('CHAPTER02=00:00:09.600');
  expect(committedFrameEdit.bytes.toString('utf8')).not.toContain('CHAPTER02=00:00:12.500');

  const committedTime = await cellValue(page, 'Time', 1);
  const time = await cell(page, 'Time', 1);
  await clickControl(page, time, 2);
  await page.keyboard.press(`${editModifier}+a`);
  await page.keyboard.insertText('invalid');
  await page.keyboard.press('Enter');
  await expect.poll(() => tryCellValue(page, 'Time', 1)).toBe(committedTime);
  const afterInvalidTime = await save(page, testInfo);
  expect(afterInvalidTime.bytes.toString('utf8')).toContain('CHAPTER02=00:00:09.600');
  expect(afterInvalidTime.bytes.toString('utf8')).not.toContain('CHAPTER02=invalid');
  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => (await withPrefix(page, 'History.Entry.')).length).toBe(2);
  await page.keyboard.press('Escape');

  await editCell(page, 'Name', 0, 'draft text', 'Escape');
  const saved = await save(page, testInfo);
  expect(saved.bytes.toString('utf8')).toContain('Opening');
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press(`${editModifier}+z`);
  await expect.poll(() => cellValue(page, 'Frames', 1)).toBe(originalFrames);
});

test('P03 remapped browser shortcuts save and settings discard restores the saved mapping', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Shortcuts');
  await clickCanvasControl(page, 'Settings.Shortcut.save');
  await page.keyboard.press('Control+o');
  await expect.poll(async () => (await controls(page)).find(control => control.id === 'Settings.Save')?.enabled).toBe(false);
  await clickCanvasControl(page, 'Settings.Shortcut.save');
  await page.keyboard.press('Control+Alt+k');
  await expect.poll(async () => (await controls(page)).find(control => control.id === 'Settings.Save')?.enabled).toBe(true);
  await clickCanvasControl(page, 'Settings.Save');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  const saved = await saveWithShortcut(page, testInfo, 'Control+Alt+k');
  expect(saved.filename).toMatch(/\.txt$/i);

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Shortcuts');
  await clickCanvasControl(page, 'Settings.Shortcut.save');
  await page.keyboard.press('Control+Alt+j');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Settings.CloseConfirmation.Discard' && control.visible)).toBe(true);
  await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Shortcuts');
  await expect.poll(async () => (await controls(page)).find(item => item.id === 'Settings.Shortcut.save' && item.visible)?.value).toMatch(/^(Ctrl\+Alt\+K|⌃\+⌥\+K)$/);
});

test('P04 Lua file import, editor diagnostics, completion, and cancellation use the shared expression tool', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  const before = await save(page, testInfo);
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'Expression.LoadScript');
  const chooser = await chooserPromise;
  await chooser.setFiles({ name: 'scale.lua', mimeType: 'text/plain', buffer: Buffer.from('local factor = 2; return t / factor') });
  await expect.poll(() => findCanvasControl(page, 'ExpressionText').then(control => control.value)).toContain('local factor');
  await typeControl(page, 'ExpressionText', 'math.fl');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'ExpressionEditor.CompletionList' && control.visible)).toBe(true);
  await page.keyboard.press('Tab');
  await expect.poll(async () => (await findCanvasControl(page, 'ExpressionText')).value).toContain('math.floor');
  await typeControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => (await controls(page)).some(control => control.name?.includes('00:00:06.250') === true)).toBe(true);
  await clickCanvasControl(page, 'CancelContentPreview');
  expect((await save(page, testInfo)).bytes.equals(before.bytes)).toBe(true);
  await typeControl(page, 'ExpressionText', 'return missing_function()');
  await expect.poll(async () => (await findCanvasControl(page, 'ExpressionText')).toolTip).toMatch(/missing_function|error|invalid|nil/i);
  expect((await controls(page)).find(control => control.id === 'ApplyContentPreview')?.enabled).toBe(false);
  await clickCanvasControl(page, 'CancelContentPreview');
});

test('P05 filtered log inspection exports the same captured membership', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await clickCanvasControl(page, 'LogWindow');
  const initial = await withPrefix(page, 'Log.Entry.');
  expect(initial.length).toBeGreaterThan(0);
  await clickCanvasControl(page, initial[0].id);
  const identity = initial[0].id.slice('Log.Entry.'.length);
  await expect.poll(async () => (await controls(page)).some(control => control.id === `Log.Details.${identity}` && control.visible)).toBe(true);
  await clickCanvasControl(page, `Log.Details.${identity}`);
  await clickCanvasControl(page, 'Log.Search');
  await page.keyboard.insertText('Loaded');
  await page.keyboard.press('Enter');
  const filtered = await withPrefix(page, 'Log.Entry.');
  expect(filtered.length).toBeGreaterThan(0);
  await clickCanvasControl(page, 'Log.MoreActions');
  await chooseOption(page, 'Log.ExportFormat', 'JSON');
  const downloadPromise = page.waitForEvent('download', { timeout: 20_000 });
  await clickCanvasControl(page, 'Log.Export');
  const download = await downloadPromise;
  const path = testInfo.outputPath('logs.json');
  await download.saveAs(path);
  const data = JSON.parse((await readFile(path, 'utf8'))) as unknown[];
  expect(data).toHaveLength(filtered.length);
  expect((await withPrefix(page, 'Log.Entry.')).length).toBe(filtered.length);
});

test('P06 large rows and changed tools remain reachable at supported sizes', async ({ readyPage: page }, testInfo) => {
  test.setTimeout(180_000);
  const content = Array.from({ length: 1000 }, (_, index) => {
    const number = String(index + 1).padStart(2, '0');
    const minutes = String(Math.floor(index / 60)).padStart(2, '0');
    const seconds = String(index % 60).padStart(2, '0');
    return `CHAPTER${number}=00:${minutes}:${seconds}.000\nCHAPTER${number}NAME=Chapter ${index + 1}`;
  }).join('\n');
  await loadPath(page, 'unused', 'large.txt', Buffer.from(content));
  const grid = (await findCanvasControl(page, 'ChapterGrid')).bounds!;
  await page.mouse.move(grid.x + grid.width / 2, grid.y + grid.height / 2);
  await page.mouse.wheel(0, 100_000);
  await expect.poll(async () => (await withPrefix(page, 'ChapterCell.Name.')).some(control => control.name === 'Chapter 1000')).toBe(true);
  const last = (await withPrefix(page, 'ChapterCell.Name.')).find(control => control.name === 'Chapter 1000');
  if (!last) throw new Error('The last chapter row did not become visible after scrolling the Canvas grid.');
  await editCell(page, 'Name', (await withPrefix(page, 'ChapterCell.Name.')).findIndex(row => row.id === last.id), 'Last edited');
  expect((await save(page, testInfo)).bytes.toString('utf8')).toContain('Last edited');

  const sizes = [
    { width: 1280, height: 800 }, { width: 1920, height: 1080 },
    { width: 390, height: 844 }, { width: 390, height: 640 }, { width: 844, height: 390 },
  ];
  for (const size of sizes) {
    await page.setViewportSize(size);
    for (const opener of ['SettingsWindow', 'HistoryButton', 'PreviewWindow', 'LogWindow']) {
      await clickCanvasControl(page, opener);
      const layout = await readCanvasLayout(page);
      expect(layout.canvas.width).toBeGreaterThan(0);
      expect(layout.canvas.height).toBeGreaterThan(0);
      const visible = layout.controls.filter(control => control.visible && control.id.startsWith('Settings.'));
      for (const control of visible) {
        const rect = control.clipBounds ?? control.bounds;
        expect(rect).not.toBeNull();
        expect(rect!.x).toBeGreaterThanOrEqual(0);
        expect(rect!.y).toBeGreaterThanOrEqual(0);
        expect(rect!.x + rect!.width).toBeLessThanOrEqual(layout.canvas.width + 1);
        expect(rect!.y + rect!.height).toBeLessThanOrEqual(layout.canvas.height + 1);
      }
      await page.screenshot({ path: testInfo.outputPath(`${opener}-${size.width}-${size.height}.png`) });
      await clickCanvasControl(page, 'SecondarySurface.Close');
    }
  }
});

test('P07 blocked storage preserves settings draft, edits, and downloads', async ({ readyPage: page }, testInfo) => {
  await page.evaluate(() => {
    const original = Storage.prototype.setItem;
    Object.defineProperty(Storage.prototype, 'setItem', {
      configurable: true,
      value: function (key: string, value: string) {
        if (key === 'chaptertool.wasm.settings') throw new DOMException('Unavailable', 'QuotaExceededError');
        return original.call(this, key, value);
      },
    });
  });
  await loadFixture(page, 'minimal-ogm.txt');
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Appearance');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Settings.ThemePreset' && control.visible)).toBe(true);
  await chooseOption(page, 'Settings.ThemePreset', 'Ayu Dark');
  await clickCanvasControl(page, 'Settings.Save');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Settings.Status' && /could not be saved|save failed/i.test(control.name ?? ''))).toBe(true);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Settings.CloseConfirmation.Discard' && control.visible)).toBe(true);
  await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
  await editCell(page, 'Name', 0, 'Storage failure edit');
  const downloaded = await save(page, testInfo);
  expect(downloaded.bytes.toString('utf8')).toContain('Storage failure edit');
});

test('P08 template name preview stays uncommitted until Apply', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  const original = await cellValue(page, 'Name', 0);
  const before = await save(page, testInfo);
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'ChapterNameTemplateFile');
  const chooser = await chooserPromise;
  await chooser.setFiles({ name: 'names.txt', mimeType: 'text/plain', buffer: Buffer.from('章节一\n第二章') });
  await expect.poll(() => findCanvasControl(page, 'ChapterNameMode').then(control => control.value)).toContain('Template file');
  await expect.poll(() => findCanvasControl(page, 'StatusText').then(control => control.name)).toContain('Loaded template');
  await expect.poll(async () => (await controls(page)).some(control => control.visible && control.name?.includes('章节一') && control.name.includes('Opening'))).toBe(true);
  expect((await save(page, testInfo)).bytes.equals(before.bytes)).toBe(true);
  await clickCanvasControl(page, 'CancelContentPreview');
  expect((await save(page, testInfo)).bytes.equals(before.bytes)).toBe(true);
  await clickCanvasControl(page, 'PreviewContentOptions');
  await expect.poll(async () => (await controls(page)).some(control => control.visible && control.name?.includes('章节一') && control.name.includes('Opening'))).toBe(true);
  expect((await save(page, testInfo)).bytes.equals(before.bytes)).toBe(true);
  await clickCanvasControl(page, 'ApplyContentPreview');
  await expect.poll(() => cellValue(page, 'Name', 0)).toBe('章节一');
  expect((await save(page, testInfo)).bytes.toString('utf8')).toContain('章节一');
});

test('P09 browser clipboard/download denial reports failure without stale log details', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await clickCanvasControl(page, 'LogWindow');
  const entry = (await withPrefix(page, 'Log.Entry.'))[0];
  await clickCanvasControl(page, entry.id);
  const logIdentity = entry.id.slice('Log.Entry.'.length);
  await clickCanvasControl(page, `Log.Details.${logIdentity}`);
  await page.evaluate(() => {
    Object.defineProperty(navigator, 'clipboard', {
      configurable: true,
      value: { writeText: async () => { throw new DOMException('Denied', 'NotAllowedError'); } },
    });
  });
  await clickCanvasControl(page, 'Log.MoreActions');
  await clickCanvasControl(page, 'Log.CopySummary');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Log.Status' && /fail|denied|unavailable/i.test(control.name ?? ''))).toBe(true);
  await page.evaluate(() => {
    const original = URL.createObjectURL.bind(URL);
    URL.createObjectURL = blob => {
      if (blob instanceof Blob) throw new DOMException('Denied', 'NotAllowedError');
      return original(blob);
    };
  });
  const exportFormatVisible = async () => (await controls(page)).some(control => control.id === 'Log.ExportFormat' && control.visible);
  if (!(await exportFormatVisible())) await clickCanvasControl(page, 'Log.MoreActions');
  await expect.poll(exportFormatVisible).toBe(true);
  await chooseOption(page, 'Log.ExportFormat', 'CSV');
  await clickCanvasControl(page, 'Log.Export');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'Log.Status' && /fail|denied|unavailable/i.test(control.name ?? ''))).toBe(true);
  await clickCanvasControl(page, 'Log.Clear');
  await expect.poll(() => withPrefix(page, 'Log.Entry.').then(entries => entries.length)).toBe(0);
});
