import { fileURLToPath } from 'node:url';
import { readFile } from 'node:fs/promises';
import { expect, test } from '../support/fixtures';
import type { Page, TestInfo } from '@playwright/test';
import { chooseCanvasControlOption, clickCanvasControl, clickCanvasControlByName, findCanvasControlByName, readCanvasLayout, typeIntoCanvasControl } from '../support/layout-observer';

const viewports = [
  { width: 1280, height: 800 }, { width: 1920, height: 1080 },
  { width: 390, height: 844 }, { width: 390, height: 640 }, { width: 844, height: 390 },
  ...[320, 519, 520, 521, 759, 760, 761].map(width => ({ width, height: 640 })),
];

async function controls(page: Page) {
  return (await readCanvasLayout(page)).controls.filter(control => control.visible);
}

function decodeUtf32BigEndianWithBom(bytes: Buffer): string {
  expect(bytes.length % 4).toBe(0);
  const characters: string[] = [];
  for (let offset = 4; offset < bytes.length; offset += 4) {
    characters.push(String.fromCodePoint(bytes.readUInt32BE(offset)));
  }
  return characters.join('');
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

async function downloadText(page: Page, testInfo: TestInfo) {
  const downloadPromise = page.waitForEvent('download', { timeout: 10_000 });
  await clickCanvasControl(page, 'SaveButton');
  const download = await downloadPromise;
  expect(await download.failure()).toBeNull();
  const path = testInfo.outputPath(download.suggestedFilename());
  await download.saveAs(path);
  return { filename: download.suggestedFilename(), content: await readFile(path) };
}

async function openExpressionTool(page: Page) {
  await clickCanvasControl(page, 'ChapterGrid', { button: 'right' });
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Expression.Tool.Open')).toBe(true);
  const layout = await readCanvasLayout(page);
  const contextMenu = layout.controls.find(item => item.id === 'ChapterGrid.ContextMenu' && item.visible);
  const expressionItem = layout.controls.find(item => item.id === 'Expression.Tool.Open' && item.visible);
  expect(contextMenu, 'visible grid context menu').toBeDefined();
  expect(expressionItem, 'visible expression menu item').toBeDefined();
  expect(contextMenu!.bounds, 'visible grid context menu bounds').not.toBeNull();
  expect(expressionItem!.bounds, 'visible expression menu item bounds').not.toBeNull();
  const menuBounds = contextMenu!.bounds!;
  const itemBounds = expressionItem!.bounds!;
  expect(itemBounds.x).toBeGreaterThanOrEqual(menuBounds.x);
  expect(itemBounds.y).toBeGreaterThanOrEqual(menuBounds.y);
  expect(itemBounds.x + itemBounds.width).toBeLessThanOrEqual(menuBounds.x + menuBounds.width + 1);
  expect(itemBounds.y + itemBounds.height).toBeLessThanOrEqual(menuBounds.y + menuBounds.height + 1);
  await clickCanvasControl(page, 'Expression.Tool.Open');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(true);
}

async function chooseVisibleComboOption(page: Page, controlId: string, optionName: string) {
  await clickCanvasControl(page, controlId);
  await expect.poll(async () => (await controls(page)).some(item =>
    item.type === 'ComboBoxItem' && item.name === optionName)).toBe(true);
  const option = (await controls(page)).find(item => item.type === 'ComboBoxItem' && item.name === optionName);
  expect(option?.bounds).not.toBeNull();
  await page.mouse.click(option!.bounds!.x + option!.bounds!.width / 2,
    option!.bounds!.y + option!.bounds!.height / 2);
  await expect.poll(async () => (await controls(page)).find(item => item.id === controlId)?.value).toBe(optionName);
}

async function expectSurface(page: Page, id: string, width: number, height: number) {
  const layout = await readCanvasLayout(page);
  const surface = layout.controls.find(item => item.id === id && item.visible);
  expect(surface, `visible tool surface ${id}`).toBeDefined();
  expect(surface!.bounds).not.toBeNull();
  expect(surface!.clipBounds).not.toBeNull();
  expect(surface!.bounds!.x).toBeGreaterThanOrEqual(0);
  expect(surface!.bounds!.y).toBeGreaterThanOrEqual(0);
  expect(surface!.bounds!.x + surface!.bounds!.width).toBeLessThanOrEqual(width + 1);
  expect(surface!.bounds!.y + surface!.bounds!.height).toBeLessThanOrEqual(height + 1);
}

async function waitForStableCanvas(page: Page, width: number, height: number) {
  let previousLayout = '';
  await expect.poll(async () => {
    const layout = await readCanvasLayout(page);
    const grid = layout.controls.find(item => item.id === 'ChapterGrid')?.bounds;
    const currentLayout = JSON.stringify([layout.canvas.width, layout.canvas.height, grid]);
    const isStable = previousLayout === currentLayout;
    previousLayout = currentLayout;
    return isStable && layout.canvas.width === width && layout.canvas.height === height;
  }).toBe(true);
}

async function commitName(page: Page, oldName: string, value: string) {
  const cell = (await controls(page)).find(control => control.id.startsWith('ChapterCell.Name.') && control.name === oldName);
  expect(cell, `visible chapter name cell ${oldName}`).toBeDefined();
  await typeIntoCanvasControl(page, cell!.id, value);
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await controls(page)).some(control => control.name === value)).toBe(true);
}

test('M01 history is an independent tool on a short screen', async ({ readyPage: page }) => {
  await page.setViewportSize({ width: 390, height: 640 });
  await loadFixture(page, 'minimal-ogm.txt');
  await waitForStableCanvas(page, 390, 640);
  const before = (await readCanvasLayout(page)).controls.find(item => item.id === 'ChapterGrid')!.bounds;
  await expect.poll(async () => (await controls(page)).find(item => item.id === 'HistoryButton')?.enabled).toBe(true);
  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'NarrowHistoryEntries')).toBe(true);
  expect((await readCanvasLayout(page)).controls.find(item => item.id === 'ChapterGrid')!.bounds).toEqual(before);
  const close = (await controls(page)).find(item => item.id === 'SecondarySurface.Close')!;
  expect(close.bounds!.y).toBeGreaterThanOrEqual(0);
  expect(close.bounds!.y + close.bounds!.height).toBeLessThanOrEqual(640);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'NarrowHistoryEntries')).toBe(false);
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'HistoryButton' && item.focused)).toBe(true);
});

test('M02 tools preserve main geometry and keep actions reachable across viewport boundaries', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  for (const size of viewports) {
    await page.setViewportSize(size);
    await waitForStableCanvas(page, size.width, size.height);
    const cases = [
      {
        opener: 'HistoryButton',
        surface: size.width < 800 ? 'NarrowHistoryEntries' : 'HistoryEntries',
        action: 'History.Undo',
        open: () => clickCanvasControl(page, 'HistoryButton'),
      },
      {
        opener: 'ChapterGrid',
        surface: 'ExpressionTool',
        action: 'Expression.Tool.Apply',
        open: () => openExpressionTool(page),
      },
      {
        opener: 'SettingsWindow',
        surface: 'SettingsTool',
        action: 'Settings.Save',
        open: () => clickCanvasControl(page, 'SettingsWindow'),
      },
    ] as const;
    for (const { opener, surface, action, open } of cases) {
      const before = (await readCanvasLayout(page)).controls.find(item => item.id === 'ChapterGrid')!.bounds;
      await open();
      await expect.poll(async () => (await controls(page)).some(item => item.id === surface)).toBe(true);
      expect((await readCanvasLayout(page)).controls.find(item => item.id === 'ChapterGrid')!.bounds).toEqual(before);
      await expectSurface(page, surface, size.width, size.height);
      const layout = await readCanvasLayout(page);
      const target = layout.controls.find(item => item.id === action && item.visible);
      expect(target).toBeDefined();
      expect(target!.bounds).not.toBeNull();
      expect(target!.clipBounds).not.toBeNull();
      expect(target!.bounds!.height).toBeGreaterThan(0);
      await page.keyboard.press('Escape');
      await expect.poll(async () => (await controls(page)).some(item => item.id === surface || item.id === 'HistoryEntries' || item.id === 'NarrowHistoryEntries')).toBe(false);
      await expect.poll(async () => (await controls(page)).some(item => item.id === opener && item.focused)).toBe(true);
    }
  }
});

test('M07 history inspection keeps the document unchanged until explicit restoration', async ({ readyPage: page }) => {
  await page.setViewportSize({ width: 390, height: 640 });
  await loadFixture(page, 'minimal-ogm.txt');
  for (let index = 1; index <= 24; index++) {
    const cell = (await controls(page)).find(item => item.id.startsWith('ChapterCell.Name.') && item.name === (index === 1 ? 'Opening' : `Edit ${index - 1}`))!;
    await clickCanvasControl(page, cell.id, { clickCount: 2 });
    await expect.poll(async () => (await controls(page)).some(item => item.id === cell.id && item.type === 'TextBox' && item.focused)).toBe(true);
    await page.keyboard.press('Home');
    await page.keyboard.press('Shift+End');
    await page.keyboard.type(`Edit ${index}`);
    await page.keyboard.press('Enter');
    await expect.poll(async () => (await controls(page)).some(item => item.id === cell.id && item.name === `Edit ${index}`)).toBe(true);
  }
  await clickCanvasControl(page, 'HistoryButton');
  const tree = (await controls(page)).find(item => item.id === 'NarrowHistoryEntries')!;
  await page.mouse.move(tree.bounds!.x + tree.bounds!.width / 2, tree.bounds!.y + tree.bounds!.height / 2);
  await page.mouse.wheel(0, 1800);
  const entries = (await controls(page)).filter(item => item.id.startsWith('History.Entry.'));
  expect(entries.length).toBeGreaterThan(0);
  const current = entries.at(-1)!;
  expect(current.bounds!.y + current.bounds!.height).toBeLessThanOrEqual(tree.clipBounds!.y + tree.clipBounds!.height);
  const previous = entries.at(-2);
  expect(previous).toBeDefined();
  await clickCanvasControl(page, previous!.id);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  const currentName = async () => (await controls(page)).find(item => item.id.startsWith('ChapterCell.Name.'))?.name;
  await expect.poll(currentName).toBe('Edit 24');
  await clickCanvasControl(page, 'HistoryButton');
  await page.mouse.wheel(0, 1800);
  await clickCanvasControl(page, previous!.id);
  await clickCanvasControl(page, 'History.DetailsTab');
  await expect.poll(async () => (await controls(page)).some(item => item.name === 'Edit 23')).toBe(true);
  await clickCanvasControl(page, 'History.Restore');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(currentName).toBe('Edit 23');
  await clickCanvasControl(page, 'HistoryButton');
  await clickCanvasControl(page, 'History.Redo');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(currentName).toBe('Edit 24');
});

test('M08 cancellation restores an applied preset and no-change Apply stays disabled', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await openExpressionTool(page);
  await chooseVisibleComboOption(page, 'Expression.Tool.Preset', 'Offset seconds');
  await expect.poll(async () => (await controls(page)).find(item => item.id === 'Expression.Tool.Apply')?.enabled).toBe(true);
  const appliedExpression = (await controls(page)).find(item => item.id === 'Expression.Tool.Text')?.value;
  expect(appliedExpression).toContain('t');
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Apply')?.enabled).toBe(true);
  await clickCanvasControl(page, 'Expression.Tool.Apply');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(false);
  await openExpressionTool(page);
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Preset')?.value).toBe('Offset seconds');
  await chooseVisibleComboOption(page, 'Expression.Tool.Preset', 'Identity');
  await expect.poll(async () => (await controls(page)).find(item => item.id === 'Expression.Tool.Apply')?.enabled).toBe(false);
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Apply')?.enabled).toBe(false);
  await typeIntoCanvasControl(page, 'Expression.Tool.Text', 't / 2');
  await expect.poll(async () => (await controls(page)).find(item => item.id === 'Expression.Tool.Apply')?.enabled).toBe(true);
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Apply')?.enabled).toBe(true);
  await page.keyboard.press('Escape');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(false);
  await openExpressionTool(page);
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Preset')?.value).toBe('Offset seconds');
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Text')?.value).toBe(appliedExpression);
  await page.keyboard.press('Escape');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(false);
  await clickCanvasControl(page, 'HistoryButton');
  expect((await controls(page)).filter(item => item.id.startsWith('History.Entry.'))).toHaveLength(2);
});

test('M03 tools preserve focus, Escape, background isolation and export bytes', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  const viewport = page.viewportSize();
  expect(viewport).not.toBeNull();
  await waitForStableCanvas(page, viewport!.width, viewport!.height);
  const gridBounds = (await controls(page)).find(item => item.id === 'ChapterGrid')!.bounds!;
  const name = await findCanvasControlByName(page, 'Opening');
  await commitName(page, 'Opening', 'Retained edit');
  const baselinePromise = downloadText(page, testInfo);
  const baseline = await baselinePromise;
  for (const [opener, surface] of [['PreviewWindow', 'PreviewTool'], ['LogWindow', 'LogsTool']] as const) {
    await clickCanvasControl(page, opener);
    await expect.poll(async () => (await controls(page)).some(item => item.id === surface)).toBe(true);
    await page.keyboard.press('Escape');
    await expect.poll(async () => (await controls(page)).some(item => item.id === surface)).toBe(false);
    await expect.poll(async () => (await controls(page)).some(item => item.id === opener && item.focused)).toBe(true);
  }
  await clickCanvasControl(page, 'ChapterGrid', { button: 'right' });
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Expression.Tool.Open')).toBe(true);
  await clickCanvasControl(page, 'Expression.Tool.Open');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(true);
  await typeIntoCanvasControl(page, 'Expression.Tool.Text', 't / 2');
  await expect.poll(async () => (await controls(page)).some(item => item.name?.includes('00:00:06.250'))).toBe(true);
  await page.keyboard.press('Escape');
  expect((await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(false);
  await clickCanvasControl(page, 'ChapterGrid', { button: 'right' });
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Expression.Tool.Open')).toBe(true);
  await clickCanvasControl(page, 'Expression.Tool.Open');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(true);
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Text')?.value).toBe('t');
  await typeIntoCanvasControl(page, 'Expression.Tool.Text', 'return bad()');
  expect((await controls(page)).some(item => item.id === 'Expression.Tool.Apply' && item.enabled)).toBe(false);
  for (const key of ['Tab', 'Shift+Tab', ...Array<string>(12).fill('Tab')]) {
    await page.keyboard.press(key);
    expect((await controls(page)).some(item => item.focused)).toBe(true);
  }
  await page.mouse.click(gridBounds.x + gridBounds.width / 2, gridBounds.y + gridBounds.height / 2);
  expect((await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(true);
  const drop = await import('../support/layout-observer');
  await drop.dragFileToCanvas(page, [{ name: 'drop.txt', mimeType: 'text/plain', buffer: Buffer.from('CHAPTER01=00:00:00.000\nCHAPTER01NAME=Unwanted\n') }]);
  await page.keyboard.press('Escape');
  expect((await controls(page)).some(item => item.name === 'Retained edit')).toBe(true);
  expect((await controls(page)).some(item => item.name === 'Unwanted')).toBe(false);
  const after = await downloadText(page, testInfo);
  expect(after.content.equals(baseline.content)).toBe(true);
  expect((await controls(page)).some(item => item.name === 'Retained edit')).toBe(true);
});

test('M04 output preferences stage bytes and chapter templates use separate content review', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await expect.poll(async () => (await controls(page)).some(item =>
    item.id === 'SaveButton' && item.enabled && item.visible)).toBe(true);
  const baseline = await downloadText(page, testInfo);
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Output');
  const originalEncoding = (await controls(page)).find(item => item.id === 'Settings.OutputEncoding')?.value;
  const originalBom = (await controls(page)).find(item => item.id === 'Settings.EmitBom')?.checked;
  await clickCanvasControl(page, 'Settings.OutputEncoding');
  await page.keyboard.press('End');
  await page.keyboard.press('Enter');
  expect((await controls(page)).find(item => item.id === 'Settings.OutputEncoding')?.value).toBe('UTF-32 BE');
  await clickCanvasControl(page, 'Settings.EmitBom');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.CloseConfirmation.Discard')).toBe(true);
  await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
  await expect.poll(async () => {
    const current = await controls(page);
    return !current.some(item => item.id === 'Settings.CloseConfirmation.Discard' || item.id === 'SettingsTool')
      && current.some(item => item.id === 'SaveButton' && item.enabled && item.visible);
  }).toBe(true);
  const cancelled = await downloadText(page, testInfo);
  expect(cancelled.content.equals(baseline.content)).toBe(true);
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Output');
  expect((await controls(page)).find(item => item.id === 'Settings.OutputEncoding')?.value).toBe(originalEncoding);
  expect((await controls(page)).find(item => item.id === 'Settings.EmitBom')?.checked).toBe(originalBom);
  await clickCanvasControl(page, 'Settings.OutputEncoding');
  await page.keyboard.press('End');
  await page.keyboard.press('Enter');
  await clickCanvasControl(page, 'Settings.EmitBom');
  await clickCanvasControl(page, 'Settings.Save');
  await expect.poll(async () => (await controls(page)).some(item =>
    item.id === 'Settings.Status' && /saved/i.test(item.name ?? ''))).toBe(true);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'SettingsTool')).toBe(false);
  const exported = await downloadText(page, testInfo);
  expect([...exported.content.subarray(0, 4)]).toEqual([0x00, 0x00, 0xfe, 0xff]);
  expect(decodeUtf32BigEndianWithBom(exported.content)).toContain('Opening');

  const templateChooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'ChapterNameTemplateFile');
  await (await templateChooser).setFiles({ name: 'names.txt', mimeType: 'text/plain', buffer: Buffer.from('Alpha\nBeta') });
  await expect.poll(async () => {
    const current = await controls(page);
    return current.some(item => item.name?.includes('committed Opening; preview Alpha'))
      && current.some(item => item.name?.includes('committed 第二章; preview Beta'));
  }).toBe(true);
  expect((await controls(page)).some(item => item.name?.includes('committed Opening; preview Alpha'))).toBe(true);
  await clickCanvasControl(page, 'CancelContentPreview');
  expect((await controls(page)).some(item => item.name === 'Opening')).toBe(true);
  const apply = (await controls(page)).find(item => item.id === 'ApplyContentPreview');
  expect(apply?.visible).not.toBe(true);
});

test('M06 tools share Escape, focus restoration and settings draft dismissal behavior', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  for (const [opener, surface] of [['SettingsWindow', 'SettingsTool'], ['PreviewWindow', 'PreviewTool'], ['LogWindow', 'LogsTool']] as const) {
    await clickCanvasControl(page, opener);
    await expect.poll(async () => (await controls(page)).some(item => item.id === surface)).toBe(true);
    if (surface === 'SettingsTool') {
      await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.Status' && item.name === 'Settings loaded')).toBe(true);
    }
    await page.keyboard.press('Escape');
    await expect.poll(async () => (await controls(page)).some(item => item.id === surface)).toBe(false);
    await expect.poll(async () => (await controls(page)).some(item => item.id === opener && item.focused)).toBe(true);
  }
  await clickCanvasControl(page, 'SettingsWindow');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.Status' && item.name === 'Settings loaded')).toBe(true);
  await clickCanvasControl(page, 'Settings.Tab.Output');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.OutputEncoding' && item.value !== undefined)).toBe(true);
  await clickCanvasControl(page, 'Settings.OutputEncoding');
  await page.keyboard.press('End');
  await page.keyboard.press('Enter');
  expect((await controls(page)).find(item => item.id === 'Settings.OutputEncoding')?.value).toBe('UTF-32 BE');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.CloseConfirmation.Discard')).toBe(true);
  await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
  await clickCanvasControl(page, 'SettingsWindow');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.Status' && item.name === 'Settings loaded')).toBe(true);
  await clickCanvasControl(page, 'Settings.Tab.Output');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.OutputEncoding' && item.value !== undefined)).toBe(true);
  expect((await controls(page)).find(item => item.id === 'Settings.OutputEncoding')?.value).toBe('UTF-8');
  await page.keyboard.press('Escape');

  const timeCell = (await controls(page)).find(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:00:12.500'))!;
  await page.mouse.click(timeCell.bounds!.x + timeCell.bounds!.width / 2, timeCell.bounds!.y + timeCell.bounds!.height / 2, { button: 'right' });
  const isForwardTranslation = (name: string | null) => name?.toLocaleLowerCase().includes('forward translation') ?? false;
  await expect.poll(async () => (await controls(page)).some(item => isForwardTranslation(item.name))).toBe(true);
  const forward = (await controls(page)).find(item => isForwardTranslation(item.name))!;
  expect(forward.enabled).toBe(true);
  await clickCanvasControlByName(page, forward.name!);
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ForwardShiftTool')).toBe(true);
  await typeIntoCanvasControl(page, 'ForwardShift.Frames', '20');
  await page.keyboard.press('Escape');
  expect((await controls(page)).some(item => item.id === 'ForwardShiftTool')).toBe(false);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:00:12.500'))).toBe(true);
});

test('M05 long expression candidate scrolls while tool actions remain reachable', async ({ readyPage: page }) => {
  await page.setViewportSize({ width: 844, height: 390 });
  const text = Array.from({ length: 80 }, (_, index) => {
    const number = String(index + 1).padStart(2, '0');
    const totalSeconds = index;
    const minutes = String(Math.floor(totalSeconds / 60)).padStart(2, '0');
    const seconds = String(totalSeconds % 60).padStart(2, '0');
    return `CHAPTER${number}=00:${minutes}:${seconds}.000\nCHAPTER${number}NAME=Chapter ${index + 1}`;
  }).join('\n');
  await loadBytes(page, 'many.txt', Buffer.from(text));
  await openExpressionTool(page);
  await typeIntoCanvasControl(page, 'Expression.Tool.Text', 't / 2');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(item => item.name?.includes('00:00:39.500'))).toBe(true);
  expect((await readCanvasLayout(page)).controls.filter(item => /^\d+ · Chapter /.test(item.name ?? '')).length).toBeGreaterThanOrEqual(79);
  const rows = (await controls(page)).find(item => item.id === 'ExpressionPreviewRows')!;
  const apply = (await controls(page)).find(item => item.id === 'Expression.Tool.Apply')!;
  expect(rows.bounds!.height).toBeGreaterThan(0);
  expect(apply.clipBounds).not.toBeNull();
  expect(apply.bounds!.y + apply.bounds!.height).toBeLessThanOrEqual(apply.clipBounds!.y + apply.clipBounds!.height);
  await page.mouse.move(rows.bounds!.x + rows.bounds!.width / 2, rows.bounds!.y + rows.bounds!.height / 2);
  await page.mouse.wheel(0, 2500);
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Apply')!.visible).toBe(true);
  await clickCanvasControl(page, 'Expression.Tool.Cancel');
  const grid = (await readCanvasLayout(page)).controls.find(item => item.id === 'ChapterGrid')!.bounds!;
  await page.mouse.move(grid.x + grid.width / 2, grid.y + grid.height / 2);
  await page.mouse.wheel(0, 100_000);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Number.') && item.name === '80')).toBe(true);
});
