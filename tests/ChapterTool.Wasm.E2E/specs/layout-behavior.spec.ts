import { expect, test } from '../support/fixtures';
import {
  clickCanvasControl,
  readCanvasLayout,
  typeIntoCanvasControl,
} from '../support/layout-observer';

const viewports = [
  { name: 'default', width: 1280, height: 800 },
  { name: 'wide', width: 1920, height: 1080 },
  { name: 'narrow', width: 390, height: 844 },
  { name: 'narrow-short', width: 390, height: 640 },
  { name: 'landscape', width: 844, height: 390 },
  { name: 'minimum-width', width: 320, height: 640 },
];

function withinCanvas(rect: { x: number; y: number; width: number; height: number }, canvas: { width: number; height: number }): boolean {
  return rect.x >= 0 && rect.y >= 0 && rect.width > 0 && rect.height > 0 &&
    rect.x + rect.width <= canvas.width && rect.y + rect.height <= canvas.height;
}

for (const viewport of viewports) {
  test(`Avalonia canvas layout and real hit targets at ${viewport.name}`, async ({ readyPage: page }, testInfo) => {
    await page.setViewportSize({ width: viewport.width, height: viewport.height });
    const chooserPromise = page.waitForEvent('filechooser');
    await clickCanvasControl(page, 'LoadButton');
    const chooser = await chooserPromise;
    await chooser.setFiles({
      name: 'layout-input.ogm.txt',
      mimeType: 'text/plain',
      buffer: Buffer.from('CHAPTER01=00:00:00.000\nCHAPTER01NAME=Opening\nCHAPTER02=00:00:12.500\nCHAPTER02NAME=第二章\n'),
    });

    await expect.poll(async () => {
      const layout = await readCanvasLayout(page);
      return layout.controls.filter(control => control.id.startsWith('ChapterCell.Name.') && control.visible).length;
    }).toBe(2);

    const layout = await readCanvasLayout(page);
    expect(layout.canvas.width).toBe(viewport.width);
    expect(layout.canvas.height).toBe(viewport.height);
    const required = ['LoadButton', 'SaveButton', 'ChapterGrid', 'FrameRateBox', 'ExpressionText'];
    for (const id of required) {
      expect(layout.controls.some(control => control.id === id && control.visible), `${id} must be visible at ${viewport.name}`).toBe(true);
    }
    for (const control of layout.controls.filter(control => control.visible && control.bounds)) {
      expect(control.clipBounds, `${control.id || control.name} must report its rendered clip`).not.toBeNull();
      expect(withinCanvas(control.clipBounds!, layout.canvas), `${control.id || control.name} must have a positive viewport hit region`).toBe(true);
    }

    if (['default', 'wide', 'narrow'].includes(viewport.name)) {
      const screenshotPath = testInfo.outputPath(`layout-${viewport.name}.png`);
      await page.screenshot({ path: screenshotPath });
      await testInfo.attach(`layout-${viewport.name}`, { path: screenshotPath, contentType: 'image/png' });
    }

    await clickCanvasControl(page, 'SettingsWindow');
    await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'SettingsTool' && control.visible)).toBe(true);
    const settings = await readCanvasLayout(page);
    const settingsSurface = settings.controls.find(control => control.id === 'SettingsTool' && control.visible);
    expect(settingsSurface?.clipBounds).not.toBeNull();
    expect(withinCanvas(settingsSurface!.clipBounds!, settings.canvas)).toBe(true);
    await clickCanvasControl(page, 'SecondarySurface.Close');
    await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'SettingsTool' && control.visible)).toBe(false);

    await clickCanvasControl(page, 'PreviewWindow');
    await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'PreviewTool' && control.visible)).toBe(true);
    await clickCanvasControl(page, 'SecondarySurface.Close');

    await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
    await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'ApplyContentPreview' && control.visible)).toBe(true);
  });
}
