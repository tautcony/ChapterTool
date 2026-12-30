import { expect, test } from '../support/fixtures';
import type { Page } from '@playwright/test';
import { fileURLToPath } from 'node:url';
import { clickCanvasControl, findCanvasControl, findCanvasControlByName, readCanvasLayout, typeIntoCanvasControl } from '../support/layout-observer';

async function loadFixture(page: Page, fixture: string) {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles(fileURLToPath(new URL(`../fixtures/${fixture}`, import.meta.url)));
}

async function controls(page: Page) {
  return (await readCanvasLayout(page)).controls.filter(control => control.visible);
}

async function rect(page: Page, id: string) {
  const item = (await controls(page)).find(control => control.id === id);
  expect(item, `visible AutomationId ${id}`).toBeDefined();
  expect(item!.bounds).not.toBeNull();
  return item!.bounds!;
}

function equalHeight(actual: number, expected: number, label: string) {
  expect.soft(actual, label).toBeCloseTo(expected, 0);
}

test('invalid main expression diagnostics do not resize workflow zones', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  for (const viewport of [
    { name: 'default', width: 1280, height: 800 },
    { name: 'wide', width: 1920, height: 1080 },
    { name: 'narrow', width: 390, height: 844 },
  ]) {
    await page.setViewportSize(viewport);
    await expect.poll(async () => {
      const canvas = (await readCanvasLayout(page)).canvas;
      return canvas.width === viewport.width && canvas.height === viewport.height;
    }).toBe(true);
    await typeIntoCanvasControl(page, 'ExpressionText', '');
    await expect.poll(async () => (await controls(page)).some(control => control.id === 'ExpressionEditor.DiagnosticText')).toBe(false);
    const beforeGrid = await rect(page, 'ChapterGrid');
    const beforeOptions = await rect(page, 'AdvancedOptions');
    await typeIntoCanvasControl(page, 'ExpressionText', 't +');
    const expression = await findCanvasControl(page, 'ExpressionText');
    let pointerX = expression.bounds!.x + 25;
    await expect.poll(async () => {
      pointerX = pointerX === expression.bounds!.x + 25 ? expression.bounds!.x + 27 : expression.bounds!.x + 25;
      await page.mouse.move(pointerX, expression.bounds!.y + expression.bounds!.height / 2);
      return (await controls(page)).some(control => control.id === 'ExpressionEditor.DiagnosticText');
    }).toBe(true);
    const diagnostic = (await controls(page)).find(control => control.id === 'ExpressionEditor.DiagnosticText')!;
    expect(diagnostic.text ?? diagnostic.name ?? '').toContain('unexpected symbol');
    expect((await controls(page)).some(control => control.id === 'ApplyContentPreview' && control.enabled)).toBe(false);
    expect((await controls(page)).some(control => control.id.startsWith('ChapterCell.Time.') && control.name?.includes('00:00:12.500'))).toBe(true);
    await page.screenshot({ path: testInfo.outputPath(`diagnostic-${viewport.name}.png`), fullPage: true });
    const afterGrid = await rect(page, 'ChapterGrid');
    const afterOptions = await rect(page, 'AdvancedOptions');
    equalHeight(afterGrid.height, beforeGrid.height, `${viewport.name}: grid height`);
    equalHeight(afterOptions.height, beforeOptions.height, `${viewport.name}: options height`);
    await clickCanvasControl(page, 'HistoryButton');
    await expect.poll(async () => (await controls(page)).some(control => control.id === 'ExpressionEditor.DiagnosticText')).toBe(false);
    await page.keyboard.press('Escape');
    await clickCanvasControl(page, 'ExpressionText');
    await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
    await expect.poll(async () => (await controls(page)).some(control => control.name?.includes('00:00:06.250'))).toBe(true);
    expect((await controls(page)).some(control => control.id === 'ApplyContentPreview' && control.enabled)).toBe(true);
    equalHeight((await rect(page, 'AdvancedOptions')).height, beforeOptions.height, `${viewport.name}: valid options height`);
    equalHeight((await rect(page, 'ChapterGrid')).height, beforeGrid.height, `${viewport.name}: valid grid height`);
    await clickCanvasControl(page, 'CancelContentPreview');
    expect((await controls(page)).some(control => control.name?.includes('00:00:06.250'))).toBe(false);
    equalHeight((await rect(page, 'AdvancedOptions')).height, beforeOptions.height, `${viewport.name}: discard options height`);
  }
});

test('undo and redo belong to edit history and keep their workflow', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => (await controls(page)).some(control => control.name?.includes('00:00:06.250'))).toBe(true);
  await clickCanvasControl(page, 'ApplyContentPreview');
  await expect.poll(async () => (await controls(page)).some(control => control.name?.includes('00:00:06.250'))).toBe(true);
  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'History.Undo' && control.enabled)).toBe(true);
  await clickCanvasControl(page, 'History.Undo');
  await expect.poll(async () => (await controls(page)).some(control => control.name?.includes('00:00:12.500'))).toBe(true);
  await clickCanvasControl(page, 'History.Redo');
  await expect.poll(async () => (await controls(page)).some(control => control.name?.includes('00:00:06.250'))).toBe(true);
});

test('pending expression previews retain workflow geometry and cancel cleanly', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  const before = await rect(page, 'AdvancedOptions');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => (await controls(page)).some(control => control.name?.includes('00:00:06.250'))).toBe(true);
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'ApplyContentPreview' && control.enabled)).toBe(true);
  equalHeight((await rect(page, 'AdvancedOptions')).height, before.height, 'pending expression options height');
  await clickCanvasControl(page, 'CancelContentPreview');
  await expect.poll(async () => (await controls(page)).some(control => control.id === 'ApplyContentPreview' && control.visible)).toBe(false);
  expect((await controls(page)).some(control => control.name?.includes('00:00:12.500'))).toBe(true);
  equalHeight((await rect(page, 'AdvancedOptions')).height, before.height, 'discarded preview options height');
});

test('document and field undo stay on their own histories after a cell commit', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await expect.poll(async () => (await controls(page)).some(control => control.name === 'Opening')).toBe(true);
  const opening = await findCanvasControl(page, 'ChapterCell.Name.1');
  await clickCanvasControl(page, opening.id, { clickCount: 2 });
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(item => item.id === opening.id && item.type === 'TextBox' && item.visible)).toBe(true);
  await clickCanvasControl(page, opening.id);
  await expect.poll(async () => {
    const editor = await findCanvasControl(page, 'ChapterCell.Name.1');
    return editor !== undefined && editor.type === 'TextBox' && editor.focused;
  }).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('Changed opening');
  await expect.poll(async () => (await findCanvasControl(page, 'ChapterCell.Name.1')).value).toBe('Changed opening');
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await controls(page)).some(control => control.name === 'Changed opening')).toBe(true);
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+z' : 'Control+z');
  await expect.poll(async () => (await controls(page)).some(control => control.name === 'Opening')).toBe(true);
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+Shift+z' : 'Control+y');
  await expect.poll(async () => (await controls(page)).some(control => control.name === 'Changed opening')).toBe(true);
  const edited = await findCanvasControl(page, 'ChapterCell.Name.1');
  await clickCanvasControl(page, edited.id, { clickCount: 2 });
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(item => item.id === edited.id && item.type === 'TextBox' && item.visible)).toBe(true);
  await clickCanvasControl(page, edited.id);
  await expect.poll(async () => {
    const editor = await readCanvasLayout(page).then(layout => layout.controls.find(control => control.id === edited.id));
    return editor !== undefined && editor.type === 'TextBox' && editor.focused;
  }).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('Uncommitted draft');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(control => control.id === edited.id)?.value).toBe('Uncommitted draft');
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+z' : 'Control+z');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(control => control.id === edited.id)?.value).toBe('Uncommitted draf');
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+Shift+z' : 'Control+Shift+z');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(control => control.id === edited.id)?.value).toBe('Uncommitted draft');
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await controls(page)).some(control => control.name === 'Uncommitted draft')).toBe(true);
});
