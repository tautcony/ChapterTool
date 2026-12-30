import { mkdir } from 'node:fs/promises';
import { resolve } from 'node:path';
import { expect, test } from '../support/fixtures';
import {
  chooseCanvasControlOption,
  clickCanvasControl,
  findCanvasControl,
  findCanvasControlByName,
  readCanvasLayout,
  typeIntoCanvasControl,
} from '../support/layout-observer';

const screenshotDirectory = resolve(process.cwd(), '../../artifacts/compact-repeating-frame-decimals');

async function loadRepeatingSource(page: import('@playwright/test').Page) {
  const chooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooser).setFiles({
    name: 'repeating-frames.txt',
    mimeType: 'text/plain',
    buffer: Buffer.from('CHAPTER01=00:00:00.000\nCHAPTER01NAME=Opening\nCHAPTER02=00:00:52.094\nCHAPTER02NAME=Later\nCHAPTER03=00:01:00.000\nCHAPTER03NAME=End\n'),
  });
}

async function frameName(page: import('@playwright/test').Page) {
  return (await findCanvasControl(page, 'ChapterCell.Frames.2')).name ?? '';
}

test('Web frame cells render exact repetends while retaining numeric editors', async ({ readyPage: page }) => {
  await mkdir(screenshotDirectory, { recursive: true });
  await loadRepeatingSource(page);
  await chooseCanvasControlOption(page, 'FrameRateBox', 1);
  await expect.poll(async () => (await findCanvasControl(page, 'FrameRateBox')).value).toContain('24000 / 1001');


  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 2);
  expect((await findCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals')).checked).toBe(true);
  await clickCanvasControl(page, 'Settings.Save');
  await clickCanvasControl(page, 'SecondarySurface.Close');

  const roundFrames = await findCanvasControlByName(page, 'Show integer frames');
  expect(roundFrames.checked).toBe(false);
  expect(await frameName(page)).toContain('1249; non-repeating digits none; repeating digits 006993');

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 0);
  await clickCanvasControl(page, 'Settings.Save');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect((await findCanvasControlByName(page, 'Show integer frames')).checked).toBe(true);
  expect(await frameName(page)).toContain('1249');

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 1);
  await clickCanvasControl(page, 'Settings.Save');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect((await findCanvasControlByName(page, 'Show integer frames')).checked).toBe(false);
  expect(await frameName(page)).not.toContain('006993');

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 2);
  await clickCanvasControl(page, 'Settings.Save');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect(await frameName(page)).toContain('006993');

  const previewId = (await findCanvasControl(page, 'ChapterCell.Frames.2')).id.replace('ChapterCell.', 'ChapterPreviewCell.');
  await typeIntoCanvasControl(page, 'ExpressionText', 't + 0.0002');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(c => c.id === previewId)?.name).toContain('117882');
  const timeCell = await findCanvasControl(page, 'ChapterCell.Time.2');
  expect(timeCell.bounds).not.toBeNull();

  for (const [name, viewport] of [
    ['web-default.png', { width: 1280, height: 800 }],
    ['web-wide.png', { width: 1920, height: 1080 }],
    ['web-narrow.png', { width: 390, height: 844 }],
  ] as const) {
    await page.setViewportSize(viewport);
    const layout = await readCanvasLayout(page);
    expect(layout.canvas.width).toBeGreaterThan(0);
    expect(layout.canvas.height).toBeGreaterThan(0);
    if (viewport.width === 390) {
      const grid = (await findCanvasControl(page, 'ChapterGrid')).bounds!;
      await page.mouse.move(grid.x + grid.width / 2, grid.y + grid.height / 2);
      await page.mouse.wheel(600, 0);
    }
    await expect.poll(async () => (await readCanvasLayout(page)).controls.find(c => c.id === previewId && c.visible)?.name).toContain('117882');
    await page.screenshot({ path: resolve(screenshotDirectory, name), fullPage: false });
  }

  await page.setViewportSize({ width: 1280, height: 800 });
  await clickCanvasControl(page, 'CancelContentPreview');
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(c => c.id === 'Settings.ShowRepeatingFrameDecimals')?.checked).toBe(true);
  await clickCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals');
  await clickCanvasControl(page, 'Settings.Save');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect(await frameName(page)).toContain('1249; fractional digits 006993006993');
});
