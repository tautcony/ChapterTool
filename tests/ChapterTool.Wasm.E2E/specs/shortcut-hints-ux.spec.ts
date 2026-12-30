import { expect, test } from '../support/fixtures';
import {
  clickCanvasControl,
  findCanvasControl,
  readCanvasLayout,
} from '../support/layout-observer';

async function loadSample(page: import('@playwright/test').Page) {
  const chooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooser).setFiles({
    name: 'minimal-ogm.txt',
    mimeType: 'text/plain',
    buffer: Buffer.from('CHAPTER01=00:00:00.000\nCHAPTER01NAME=Opening\nCHAPTER02=00:00:10.000\nCHAPTER02NAME=Ending\n'),
  });
}

async function saveByShortcut(page: import('@playwright/test').Page, key: string) {
  const download = page.waitForEvent('download');
  await page.keyboard.press(key);
  const file = await download;
  expect(await file.failure()).toBeNull();
  return file;
}

test('shortcut hints follow remaps and clears while fixed aliases and editor undo keep working', async ({ readyPage: page }, testInfo) => {
  await loadSample(page);

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Shortcuts');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(item => item.id === 'Settings.Shortcut.load' && item.visible)).toBe(true);
  await clickCanvasControl(page, 'Settings.Shortcut.load');
  await page.keyboard.press('Control+Alt+l');
  expect((await findCanvasControl(page, 'Settings.Shortcut.load')).value).toMatch(/^(Ctrl\+Alt\+L|⌃\+⌥\+L)$/);
  await clickCanvasControl(page, 'Settings.Shortcut.save');
  await page.keyboard.press('Control+Alt+k');
  expect((await findCanvasControl(page, 'Settings.Shortcut.save')).value).toMatch(/^(Ctrl\+Alt\+K|⌃\+⌥\+K)$/);
  await clickCanvasControl(page, 'Settings.Shortcut.preview');
  await page.keyboard.press('Backspace');
  expect((await findCanvasControl(page, 'Settings.Shortcut.preview')).value).toBe('');
  await clickCanvasControl(page, 'Settings.Save');
  await clickCanvasControl(page, 'SecondarySurface.Close');

  let controls = (await readCanvasLayout(page)).controls;
  const loadButton = controls.find(control => control.id === 'LoadButton');
  const saveButton = controls.find(control => control.id === 'SaveButton');
  expect(loadButton?.toolTip).toMatch(/Ctrl\+Alt\+L|⌃\+⌥\+L/);
  expect(loadButton?.toolTip).toMatch(/Meta\+O|⌘\+O/);
  expect(loadButton?.toolTip).not.toMatch(/Ctrl\+O|⌃\+O/);
  expect(saveButton?.toolTip).toMatch(/Ctrl\+Alt\+K|⌃\+⌥\+K/);
  expect(saveButton?.toolTip).toMatch(/Meta\+S|⌘\+S/);
  expect(saveButton?.toolTip).not.toMatch(/Ctrl\+S|⌃\+S/);
  const preview = controls.find(control => control.id === 'PreviewWindow');
  expect(preview?.toolTip ?? '').not.toMatch(/F11/);

  await page.evaluate(() => {
    (window as Window & { chapterToolLastShortcut?: { key: string; defaultPrevented: boolean } }).chapterToolLastShortcut = undefined;
    document.addEventListener('keydown', event => {
      if ((event.ctrlKey || event.metaKey)
        && !['Control', 'Alt', 'Meta', 'Shift'].includes(event.key)) {
        (window as Window & { chapterToolLastShortcut?: { key: string; defaultPrevented: boolean } }).chapterToolLastShortcut = {
          key: event.key,
          defaultPrevented: event.defaultPrevented,
        };
      }
    }, true);
  });
  await clickCanvasControl(page, 'ChapterGrid');

  const remappedLoad = page.waitForEvent('filechooser');
  await page.keyboard.press('Control+Alt+l');
  await remappedLoad;
  await expect.poll(() => page.evaluate(() => (window as Window & { chapterToolLastShortcut?: { defaultPrevented: boolean } }).chapterToolLastShortcut?.defaultPrevented)).toBe(true);
  await clickCanvasControl(page, 'ChapterGrid');

  const remappedDownload = await saveByShortcut(page, 'Control+Alt+k');
  await expect.poll(() => page.evaluate(() => (window as Window & { chapterToolLastShortcut?: { defaultPrevented: boolean } }).chapterToolLastShortcut?.defaultPrevented)).toBe(true);
  await remappedDownload.saveAs(testInfo.outputPath(`remapped-${remappedDownload.suggestedFilename()}`));

  const metaLoad = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press('Meta+o');
  await metaLoad;
  await expect.poll(() => page.evaluate(() => (window as Window & { chapterToolLastShortcut?: { defaultPrevented: boolean } }).chapterToolLastShortcut?.defaultPrevented)).toBe(true);

  const metaDownload = await saveByShortcut(page, 'Meta+s');
  await expect.poll(() => page.evaluate(() => (window as Window & { chapterToolLastShortcut?: { defaultPrevented: boolean } }).chapterToolLastShortcut?.defaultPrevented)).toBe(true);
  await metaDownload.saveAs(testInfo.outputPath(`meta-${metaDownload.suggestedFilename()}`));

  const name = (await readCanvasLayout(page)).controls.find(control => control.id.startsWith('ChapterCell.Name.'));
  expect(name).toBeDefined();
  await clickCanvasControl(page, name!.id, { clickCount: 2 });
  await expect.poll(async () => (await findCanvasControl(page, name!.id)).focused).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('x');
  await expect.poll(async () => (await findCanvasControl(page, name!.id)).value).toBe('x');
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+z' : 'Control+z');
  controls = (await readCanvasLayout(page)).controls;
  expect(controls.find(control => control.id === name!.id)?.value ?? controls.find(control => control.id === name!.id)?.name).toContain('Opening');
  await expect.poll(() => page.evaluate(() => (window as Window & { chapterToolLastShortcut?: { defaultPrevented: boolean } }).chapterToolLastShortcut?.defaultPrevented)).toBe(false);
});
