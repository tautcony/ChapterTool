import { readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { expect, test } from '../support/fixtures';
import {
  chooseCanvasControlOption,
  clickCanvasControl,
  findCanvasControl,
  openOutputTab,
  readCanvasLayout,
} from '../support/layout-observer';

async function visibleNames(page: import('@playwright/test').Page) {
  return (await readCanvasLayout(page)).controls.filter(control => control.visible).map(control => control.name).filter((name): name is string => name !== null);
}

async function openSettings(page: import('@playwright/test').Page, loaded = /settings loaded/i) {
  await clickCanvasControl(page, 'SettingsWindow');
  await expect.poll(() => findCanvasControl(page, 'Settings.Status').then(control => control.name)).toMatch(loaded);
  await expect.poll(async () => {
    const controls = (await readCanvasLayout(page)).controls.filter(control => control.visible);
    return {
      hasGeneralTab: controls.some(control => control.id === 'Settings.Tab.General'),
      hasLanguage: controls.some(control => control.id === 'Settings.Language'),
    };
  }).toEqual({ hasGeneralTab: true, hasLanguage: true });
}

async function saveOutput(page: import('@playwright/test').Page, testInfo: import('@playwright/test').TestInfo) {
  const pending = page.waitForEvent('download', { timeout: 10_000 });
  await clickCanvasControl(page, 'SaveButton');
  const download = await pending;
  expect(await download.failure()).toBeNull();
  const path = testInfo.outputPath(download.suggestedFilename());
  await download.saveAs(path);
  return { filename: download.suggestedFilename(), content: await readFile(path) };
}

async function loadFile(page: import('@playwright/test').Page, path: string) {
  const chooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooser).setFiles(path);
}

test('B08 browser settings show the language selector and saved preferences persist while canceled drafts are discarded', async ({ readyPage: page }) => {
  expect(await findCanvasControl(page, 'LoadButton').then(control => control.name)).toBe('Load');
  await openSettings(page);
  await openOutputTab(page);
  await clickCanvasControl(page, 'Settings.EmitBom');
  await clickCanvasControl(page, 'Settings.Save');
  await expect.poll(() => findCanvasControl(page, 'SaveButton').then(control => control.name)).toBe('Save');
  await page.reload();
  await expect(page.locator('#out')).toHaveAttribute('data-app-ready', 'true');
  await expect.poll(() => findCanvasControl(page, 'LoadButton').then(control => control.name)).toBe('Load');

  await openSettings(page);
  await openOutputTab(page);
  expect((await findCanvasControl(page, 'Settings.EmitBom')).checked).toBe(true);
  await clickCanvasControl(page, 'Settings.EmitBom');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'Settings.CloseConfirmation.Discard' && control.visible)).toBe(true);
  await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
  await openSettings(page);
  await openOutputTab(page);
  expect((await findCanvasControl(page, 'Settings.EmitBom')).checked).toBe(true);
  await clickCanvasControl(page, 'SecondarySurface.Close');
});

test('repeating frame preference stays in the settings draft until a successful save', async ({ readyPage: page }) => {
  async function waitForVisible(id: string) {
    await expect.poll(async () => (await readCanvasLayout(page)).controls.some(
      control => control.id === id && control.visible,
    )).toBe(true);
  }

  async function openEditingSettings() {
    await openSettings(page);
    await clickCanvasControl(page, 'Settings.Tab.Editing');
    await waitForVisible('Settings.ShowRepeatingFrameDecimals');
  }

  await openEditingSettings();
  let repeating = await findCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals');
  expect(repeating.checked).toBe(true);
  expect(repeating.enabled).toBe(false);
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 1);
  expect((await findCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals')).enabled).toBe(false);
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 2);
  expect((await findCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals')).enabled).toBe(true);
  await clickCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await waitForVisible('Settings.CloseConfirmation.Discard');
  await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
  await waitForVisible('SettingsWindow');

  await openEditingSettings();
  repeating = await findCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals');
  expect(repeating.checked).toBe(true);
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 2);
  await clickCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals');
  await clickCanvasControl(page, 'Settings.Save');
  await waitForVisible('SettingsWindow');

  await page.reload();
  await expect(page.locator('#out')).toHaveAttribute('data-app-ready', 'true');
  await openEditingSettings();
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 2);
  await expect.poll(() => findCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals').then(control => control.checked)).toBe(false);
  await clickCanvasControl(page, 'SecondarySurface.Close');
});

test('B09 restores the saved language and preserves supported schema v1 settings and Unicode chapter text', async ({ readyPage: page }, testInfo) => {
  await page.evaluate(() => {
    localStorage.setItem('chaptertool.wasm.settings', JSON.stringify({
      schemaVersion: 1,
      application: {
        language: 'zh-CN',
        defaultSaveFormat: 'Xml',
        defaultXmlLanguage: 'und',
        outputTextEncoding: 'utf16le',
        emitBom: true,
        frameAccuracyTolerance: 0.15,
        deleteRowsTimingMode: 'preserve',
        frameDisplayMode: 'full-precision',
        frameDecimalPlaces: 3,
        showRepeatingFrameDecimals: true,
      },
      theme: { presetId: 'avalonia-default' },
      font: { uiFontFamily: '', monospaceFontFamily: '' },
      shortcuts: {},
    }));
  });
  await page.reload();
  await expect(page.locator('#out')).toHaveAttribute('data-app-ready', 'true');
  await expect.poll(() => findCanvasControl(page, 'LoadButton').then(control => control.name)).toBe('加载');
  await openSettings(page, /设置已载入/);
  expect((await findCanvasControl(page, 'Settings.Language')).value).toBe('简体中文');
  await openOutputTab(page);
  await expect.poll(() => findCanvasControl(page, 'Settings.OutputEncoding').then(control => control.value)).toContain('UTF-16 LE');
  expect((await findCanvasControl(page, 'Settings.EmitBom')).checked).toBe(true);
  await clickCanvasControl(page, 'Settings.Save');
  const savedSettings = await page.evaluate(() => JSON.parse(localStorage.getItem('chaptertool.wasm.settings') ?? 'null')) as {
    schemaVersion: number;
    application: { outputTextEncoding: string; emitBom: boolean; frameDisplayMode: string; showRepeatingFrameDecimals: boolean };
  };
  expect(savedSettings.schemaVersion).toBe(1);
  expect(savedSettings.application).toMatchObject({
    language: 'zh-CN',
    outputTextEncoding: 'utf16le',
    emitBom: true,
    frameDisplayMode: 'full-precision',
    showRepeatingFrameDecimals: true,
  });
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'SettingsTool' && control.visible)).toBe(false);

  await loadFile(page, fileURLToPath(new URL('../fixtures/unicode-ogm.txt', import.meta.url)));
  await expect.poll(async () => (await readCanvasLayout(page)).controls.filter(control => control.visible && control.id.startsWith('ChapterCell.Name.'))).toHaveLength(2);
  await expect.poll(() => visibleNames(page)).toContain('開幕');
  const exported = await saveOutput(page, testInfo);
  expect(exported.filename.toLowerCase()).toContain('.xml');
  expect(exported.content.toString('utf16le')).toContain('開幕');
});

test('B05 exports representative formats through the visible controls', async ({ readyPage: page }, testInfo) => {
  const mpls = fileURLToPath(new URL('../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/00001_TwoChapter.mpls', import.meta.url));
  await loadFile(page, mpls);
  for (const [index, label, extension, marker] of [
    [0, 'TXT', '.txt', 'CHAPTER01NAME=Chapter 01'],
    [1, 'XML', '.xml', '<Chapters>'],
    [2, 'QPFile', '.qpf', ' I'],
    [3, 'TimeCodes', '.TimeCodes.txt', '00:00:00.000'],
  ] as const) {
    await test.step(`export ${label}`, async () => {
      await chooseCanvasControlOption(page, 'ExportFormat', index);
      expect((await findCanvasControl(page, 'ExportFormat')).value).toContain(label);
      if (label === 'QPFile') {
        await chooseCanvasControlOption(page, 'FrameRateBox', 3);
        await clickCanvasControl(page, 'ChangeFpsButton');
        await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'ApplyContentPreview' && control.visible)).toBe(true);
        await clickCanvasControl(page, 'ApplyContentPreview');
      }
      const output = await saveOutput(page, testInfo);
      expect(output.filename.toLowerCase()).toContain(extension.toLowerCase());
      expect(output.content.toString('utf8')).toContain(marker);
    });
  }
});

test.describe('browser language', () => {
  test.use({ locale: 'ja-JP' });

  test('follows the browser until saved and previews changes on an open document', async ({ readyPage: page }) => {
    await loadFile(page, fileURLToPath(new URL('../fixtures/minimal-ogm.txt', import.meta.url)));
    const names = expect.arrayContaining(['Opening', '第二章']);
    await expect.poll(() => visibleNames(page)).toEqual(names);
    await openSettings(page, /設定を読み込みました/);

    async function checkLanguage(code: string, label: string, general: string, load: string) {
      await expect(page.locator('html')).toHaveAttribute('lang', code);
      await expect.poll(async () => {
        const { controls } = await readCanvasLayout(page);
        const get = (id: string) => controls.find(control => control.visible && control.id === id);
        return [get('Settings.Language')?.value, get('Settings.Tab.General')?.name, get('LoadButton')?.name];
      }).toEqual([label, general, load]);
      await expect.poll(() => visibleNames(page)).toEqual(names);
    }

    await checkLanguage('ja-JP', '日本語', '一般', '読み込み');
    await chooseCanvasControlOption(page, 'Settings.Language', 1);
    await checkLanguage('en-US', 'English', 'General', 'Load');
    await chooseCanvasControlOption(page, 'Settings.Language', 2);
    await checkLanguage('ja-JP', '日本語', '一般', '読み込み');
    await chooseCanvasControlOption(page, 'Settings.Language', 0);
    await checkLanguage('zh-CN', '简体中文', '常规', '加载');
    await clickCanvasControl(page, 'Settings.Save');
    await clickCanvasControl(page, 'SecondarySurface.Close');
    await openSettings(page, /设置已载入/);
    await chooseCanvasControlOption(page, 'Settings.Language', 1);
    await checkLanguage('en-US', 'English', 'General', 'Load');
    await clickCanvasControl(page, 'SecondarySurface.Close');
    await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
    await expect(page.locator('html')).toHaveAttribute('lang', 'zh-CN');
    await page.reload();
    await expect(page.locator('#out')).toHaveAttribute('data-app-ready', 'true');
    await openSettings(page, /设置已载入/);
    expect((await findCanvasControl(page, 'Settings.Language')).value).toBe('简体中文');
  });
});
