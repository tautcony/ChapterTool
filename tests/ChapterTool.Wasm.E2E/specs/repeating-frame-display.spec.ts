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
    buffer: Buffer.from('CHAPTER01=00:00:00.000\nCHAPTER01NAME=Opening\nCHAPTER02=00:00:52.094\nCHAPTER02NAME=Later\n'),
  });
}

async function frameName(page: import('@playwright/test').Page) {
  return (await findCanvasControl(page, 'ChapterCell.Frames.2')).name ?? '';
}

test('Web frame cells render exact repetends while retaining numeric editors', async ({ readyPage: page }) => {
  await mkdir(screenshotDirectory, { recursive: true });
  await loadRepeatingSource(page);

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 2);
  expect((await findCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals')).checked).toBe(true);
  await clickCanvasControl(page, 'Settings.Save');

  const roundFrames = await findCanvasControlByName(page, 'Show integer frames');
  expect(roundFrames.checked).toBe(false);
  expect(await frameName(page)).toContain('1249.006993006993006993006993');

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 0);
  await clickCanvasControl(page, 'Settings.Save');
  expect((await findCanvasControlByName(page, 'Show integer frames')).checked).toBe(true);
  expect(await frameName(page)).toContain('1249');

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 1);
  await clickCanvasControl(page, 'Settings.Save');
  expect((await findCanvasControlByName(page, 'Show integer frames')).checked).toBe(false);
  expect(await frameName(page)).not.toContain('006993');

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  await chooseCanvasControlOption(page, 'Settings.FrameDisplayMode', 2);
  await clickCanvasControl(page, 'Settings.Save');
  expect(await frameName(page)).toContain('006993');

  await chooseCanvasControlOption(page, 'FrameRateBox', 1);
  expect((await findCanvasControl(page, 'FrameRateBox')).value).toContain('24000 / 1001');
  await typeIntoCanvasControl(page, 'ExpressionText', 't + 0.0002');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.visible && control.name?.includes('117882'))).toBe(true);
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
    expect(layout.controls.find(control => control.id === 'ChapterCell.Frames.2')?.visible).toBe(true);
    await page.screenshot({ path: resolve(screenshotDirectory, name), fullPage: false });
  }

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Editing');
  const repeating = await findCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals');
  if (repeating.checked) await clickCanvasControl(page, 'Settings.ShowRepeatingFrameDecimals');
  await clickCanvasControl(page, 'Settings.Save');
  expect(await frameName(page)).not.toContain('006993');
});
