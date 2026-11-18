import { expect, test } from '../support/fixtures';
import { clickCanvasControl, findCanvasControl, readCanvasLayout, typeIntoCanvasControl } from '../support/layout-observer';

async function loadText(page: import('@playwright/test').Page, name: string, text: string) {
  const chooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooser).setFiles({ name, mimeType: 'text/plain', buffer: Buffer.from(text) });
}

function chapterFile(count: number): string {
  return Array.from({ length: count }, (_, index) => {
    const number = String(index + 1).padStart(2, '0');
    const elapsed = index * 5;
    const hours = String(Math.floor(elapsed / 3600)).padStart(2, '0');
    const minutes = String(Math.floor((elapsed % 3600) / 60)).padStart(2, '0');
    const seconds = String(elapsed % 60).padStart(2, '0');
    return `CHAPTER${number}=${hours}:${minutes}:${seconds}.000\nCHAPTER${number}NAME=Chapter ${number}`;
  }).join('\n');
}

async function ordinalCell(page: import('@playwright/test').Page, column: string, ordinal: number) {
  const layout = await readCanvasLayout(page);
  const row = layout.controls.find(control =>
    control.visible && control.id.startsWith('ChapterCell.Number.') && control.name === String(ordinal));
  if (!row) return null;
  const chapterId = row.id.slice('ChapterCell.Number.'.length);
  return layout.controls.find(control => control.visible && control.id === `ChapterCell.${column}.${chapterId}`) ?? null;
}

async function ordinalIsVisible(page: import('@playwright/test').Page, ordinal: number): Promise<boolean> {
  return (await readCanvasLayout(page)).controls.some(control =>
    control.id.startsWith('ChapterCell.Number.') && control.name === String(ordinal) && control.visible);
}

async function scrollGridToOrdinal(page: import('@playwright/test').Page, ordinal: number, deltaY: number, maxSteps: number) {
  for (let step = 0; step < maxSteps && !(await ordinalIsVisible(page, ordinal)); step += 1) {
    await page.mouse.wheel(0, deltaY);
    try {
      await expect.poll(() => ordinalIsVisible(page, ordinal), { timeout: 500 }).toBe(true);
    } catch {
      // Continue with another bounded real wheel event while the target remains offscreen.
    }
  }
  expect(await ordinalIsVisible(page, ordinal)).toBe(true);
}

test('published grid realizes frame display, editing, candidate values and scrolling', async ({ readyPage: page }, testInfo) => {
  const longChapterCount = 70;
  await loadText(page, 'trimmed-grid-runtime.txt', chapterFile(longChapterCount));
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id.startsWith('ChapterCell.Number.') && control.name === '2' && control.visible)).toBe(true);
  await clickCanvasControl(page, 'ChapterCell.Number.2');
  expect((await findCanvasControl(page, 'ChapterCell.Number.2')).selected).toBe(true);
  await clickCanvasControl(page, 'FrameRateBox');
  await page.keyboard.press('Home');
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');

  const originalTime = (await ordinalCell(page, 'Time', 2))?.text ?? null;
  const frameCell = await findCanvasControl(page, 'ChapterCell.Frames.2');
  expect(frameCell.name).toBeTruthy();
  await clickCanvasControl(page, frameCell.id, { clickCount: 2 });
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(control => control.id === frameCell.id && control.visible)?.type).toBe('TextBox');
  await clickCanvasControl(page, frameCell.id);
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(control => control.id === frameCell.id && control.visible)?.focused).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('999');
  await expect.poll(async () => (await findCanvasControl(page, frameCell.id)).value).toBe('999');
  await page.keyboard.press('Escape');
  await expect.poll(async () => (await ordinalCell(page, 'Time', 2))?.text ?? null).toBe(originalTime);

  const secondFrameCell = await findCanvasControl(page, 'ChapterCell.Frames.2');
  await clickCanvasControl(page, secondFrameCell.id, { clickCount: 2 });
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(control => control.id === secondFrameCell.id && control.visible)?.type).toBe('TextBox');
  await clickCanvasControl(page, secondFrameCell.id);
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(control => control.id === secondFrameCell.id && control.visible)?.focused).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('1.5');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.find(control => control.id === secondFrameCell.id && control.visible)?.value).toBe('1.5');
  await page.keyboard.press('Enter');
  const editedTime = (await ordinalCell(page, 'Time', 2))?.text ?? null;
  expect(editedTime).not.toBe(originalTime);

  await clickCanvasControl(page, 'ExpressionText');
  await expect.poll(async () => (await findCanvasControl(page, 'ExpressionText')).focused).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('t / 2');
  await expect.poll(async () => (await findCanvasControl(page, 'ExpressionText')).value).toBe('t / 2');
  await expect.poll(async () => (await findCanvasControl(page, 'ApplyContentPreview')).enabled).toBe(true);
  await page.screenshot({ path: testInfo.outputPath('grid-candidate-before-apply.png'), fullPage: true });
  await clickCanvasControl(page, 'ApplyContentPreview');
  await expect.poll(async () => (await findCanvasControl(page, 'StatusText')).name).toBe('Updated');
  await expect.poll(async () => {
    const time = await ordinalCell(page, 'Time', 2);
    return time !== null && time.text !== null && time.text !== editedTime;
  }).toBe(true);
  const committedTime = await ordinalCell(page, 'Time', 2);
  expect(committedTime?.type).toBe('TextBlock');
  expect(committedTime?.text).not.toBe(editedTime);
  expect(committedTime?.value).toBeNull();

  for (const viewport of [
    { name: 'wide', width: 1280, height: 800 },
    { name: 'narrow', width: 390, height: 844 },
  ]) {
    await page.setViewportSize(viewport);
    await expect.poll(async () => (await readCanvasLayout(page)).canvas.width).toBe(viewport.width);
    const layout = await readCanvasLayout(page);
    const grid = layout.controls.find(control => control.id === 'ChapterGrid' && control.visible);
    expect(grid?.bounds).not.toBeNull();
    expect(grid!.bounds!.width).toBeGreaterThan(0);
    expect(grid!.clipBounds).not.toBeNull();
    const gridBounds = grid!.bounds!;
    await page.mouse.move(gridBounds.x + gridBounds.width / 2, gridBounds.y + gridBounds.height / 2);
    await scrollGridToOrdinal(page, longChapterCount, 700, 20);
    const lastRow = await findCanvasControl(page, `ChapterCell.Number.${longChapterCount}`);
    expect(lastRow.bounds).not.toBeNull();
    expect(lastRow.clipBounds).not.toBeNull();
    expect(lastRow.bounds!.y).toBeGreaterThanOrEqual(lastRow.clipBounds!.y);
    expect(lastRow.bounds!.y + lastRow.bounds!.height).toBeLessThanOrEqual(lastRow.clipBounds!.y + lastRow.clipBounds!.height);
    await page.screenshot({ path: testInfo.outputPath(`grid-${viewport.name}-scroll.png`), fullPage: true });
    await scrollGridToOrdinal(page, 2, -700, 20);
  }
});
