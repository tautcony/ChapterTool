import { mkdir, readFile } from 'node:fs/promises';
import { resolve } from 'node:path';
import { expect, test } from '../support/fixtures';
import {
  chooseCanvasControlOption,
  clickCanvasControl,
  clickCanvasControlByName,
  findCanvasControl,
  hoverCanvasControl,
  readCanvasLayout,
  typeIntoCanvasControl,
} from '../support/layout-observer';

const evidence = resolve(process.cwd(), '../../artifacts/exact-frame-rate-domain');
const mplsPath = resolve(process.cwd(), '../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/00001_fch.mpls');

async function loadBytes(page: import('@playwright/test').Page, name: string, buffer: Buffer) {
  const chooser = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooser).setFiles({ name, mimeType: 'application/octet-stream', buffer });
}

async function downloadText(page: import('@playwright/test').Page, testInfo: import('@playwright/test').TestInfo) {
  const pending = page.waitForEvent('download', { timeout: 10_000 });
  await clickCanvasControl(page, 'SaveButton');
  const download = await pending;
  expect(await download.failure()).toBeNull();
  const path = testInfo.outputPath(download.suggestedFilename());
  await download.saveAs(path);
  return { filename: download.suggestedFilename(), content: await readFile(path) };
}

async function ordinalCell(page: import('@playwright/test').Page, column: string, ordinal: number) {
  const layout = await readCanvasLayout(page);
  const number = layout.controls.find(control =>
    control.visible && control.id.startsWith('ChapterCell.Number.') && control.name === String(ordinal));
  if (!number) return null;
  const chapterId = number.id.slice('ChapterCell.Number.'.length);
  return layout.controls.find(control => control.visible && control.id === `ChapterCell.${column}.${chapterId}`) ?? null;
}

async function replaceTextControl(page: import('@playwright/test').Page, id: string, value: string) {
  await clickCanvasControl(page, id);
  await expect.poll(async () => (await findCanvasControl(page, id)).focused).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type(value);
  await expect.poll(async () => (await findCanvasControl(page, id)).value).toBe(value);
}

const replaceExpression = (page: import('@playwright/test').Page, value: string) =>
  replaceTextControl(page, 'ExpressionText', value);

async function editFrame(page: import('@playwright/test').Page, ordinal: number, value: string, commit = true) {
  const cell = await ordinalCell(page, 'Frames', ordinal);
  if (!cell) throw new Error(`Visible frame cell for row ${ordinal} was not found.`);
  await clickCanvasControl(page, cell.id, { clickCount: 2 });
  await expect.poll(async () => {
    const editor = await ordinalCell(page, 'Frames', ordinal);
    return editor?.type === 'TextBox' && editor.focused;
  }).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type(value);
  await expect.poll(async () => (await ordinalCell(page, 'Frames', ordinal))?.value ?? null).toBe(value);
  await page.keyboard.press('Tab');
  if (commit) await expect.poll(async () => (await ordinalCell(page, 'Frames', ordinal))?.type).toBe('FramePresentationView');
}

test('exact MPLS frame edits, display-only refresh, preview, keyboard history and export', async ({ readyPage: page }, testInfo) => {
  await mkdir(evidence, { recursive: true });
  await page.screenshot({ path: resolve(evidence, 'web-empty.png') });
  await loadBytes(page, '00001_fch.mpls', await readFile(mplsPath));
  await expect.poll(async () => (await readCanvasLayout(page)).controls.filter(control => control.visible && control.id.startsWith('ChapterCell.Number.'))).toHaveLength(9);
  expect((await findCanvasControl(page, 'PreviewWindow')).name).toBeTruthy();
  const frame = await ordinalCell(page, 'Frames', 2);
  expect(frame).not.toBeNull();
  const time = await findCanvasControl(page, 'ChapterCell.Time.2');
  const originalTime = time.name;
  const originalExport = await downloadText(page, testInfo);
  const round = await findCanvasControl(page, 'RoundFramesBox');
  expect(round.name).toBe('Show integer frames');
  await clickCanvasControl(page, round.id);
  await clickCanvasControl(page, 'ChapterCell.Frames.2');
  await page.keyboard.press('Tab');
  expect((await findCanvasControl(page, 'ChapterCell.Time.2')).name).toBe(originalTime);
  expect((await downloadText(page, testInfo)).content.equals(originalExport.content)).toBe(true);
  const frameBeforeEdit = await ordinalCell(page, 'Frames', 2);
  expect(frameBeforeEdit?.id).toBe(frame?.id);
  expect(frameBeforeEdit?.text ?? frameBeforeEdit?.name).toBeTruthy();
  await clickCanvasControl(page, frameBeforeEdit!.id);
  await expect.poll(async () => {
    const editor = await ordinalCell(page, 'Frames', 2);
    return editor?.type === 'TextBox' && editor.focused;
  }).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('1.5');
  await expect.poll(async () => (await ordinalCell(page, 'Frames', 2))?.value ?? null).toBe('1.5');
  await page.keyboard.press('Tab');
  await expect.poll(async () => (await findCanvasControl(page, 'StatusText')).name).toBe('Updated');
  const committedFrames = await ordinalCell(page, 'Frames', 2);
  expect(committedFrames?.type).toBe('FramePresentationView');
  expect(committedFrames?.name).toBe('1; fractional digits 5');
  const committedTime = await ordinalCell(page, 'Time', 2);
  expect(committedTime?.type).toBe('TextBlock');
  expect(committedTime?.text).toBe('00:00:00.063');
  expect(committedTime?.text).not.toBe(originalTime);
  const editedTime = committedTime?.text ?? committedTime?.name!;
  let prevented: boolean | undefined;
  await page.evaluate(() => {
    (window as Window & { chapterToolE2EHistory?: boolean }).chapterToolE2EHistory = false;
    document.addEventListener('keydown', event => {
      if (event.ctrlKey && ['z', 'y'].includes(event.key.toLowerCase())) {
        (window as Window & { chapterToolE2EHistory?: boolean }).chapterToolE2EHistory = event.defaultPrevented;
      }
    }, true);
  });
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press('Control+z');
  prevented = await page.evaluate(() => (window as Window & { chapterToolE2EHistory?: boolean }).chapterToolE2EHistory);
  expect(prevented).toBe(true);
  expect((await findCanvasControl(page, 'ChapterCell.Time.2')).name).toBe(originalTime);
  await page.keyboard.press('Control+y');
  expect((await findCanvasControl(page, 'ChapterCell.Time.2')).name).toBe(editedTime);
  const frameBeforeUndo = await ordinalCell(page, 'Frames', 2);
  await clickCanvasControl(page, frameBeforeUndo!.id, { clickCount: 2 });
  await expect.poll(async () => {
    const editor = await ordinalCell(page, 'Frames', 2);
    return editor?.type === 'TextBox' && editor.focused;
  }).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('123');
  await expect.poll(async () => (await ordinalCell(page, 'Frames', 2))?.value ?? null).toBe('123');
  await page.keyboard.press('Control+z');
  expect(await page.evaluate(() => (window as Window & { chapterToolE2EHistory?: boolean }).chapterToolE2EHistory)).toBe(false);
  await page.keyboard.press('Escape');
  expect((await findCanvasControl(page, 'ChapterCell.Time.2')).name).toBe(editedTime);

  await replaceExpression(page, 't +');
  await expect.poll(async () => (await findCanvasControl(page, 'ApplyContentPreview')).enabled).toBe(false);
  await page.screenshot({ path: resolve(evidence, 'web-invalid.png') });
  await replaceExpression(page, 't + 0.0002');
  await expect.poll(async () => (await findCanvasControl(page, 'ApplyContentPreview')).enabled).toBe(true);
  await clickCanvasControl(page, round.id);
  await expect.poll(async () => (await findCanvasControl(page, 'ApplyContentPreview')).enabled).toBe(true);
  for (const [name, viewport] of [
    ['default', { width: 1280, height: 800 }],
    ['medium', { width: 900, height: 600 }],
    ['wide', { width: 1920, height: 1080 }],
    ['narrow', { width: 390, height: 844 }],
  ] as const) {
    await page.setViewportSize(viewport);
    await expect.poll(async () => {
      const { canvas } = await readCanvasLayout(page);
      return canvas.width === viewport.width && canvas.height === viewport.height;
    }).toBe(true);
    const layout = await readCanvasLayout(page);
    expect(layout.canvas.width).toBeGreaterThan(0);
    expect(layout.canvas.height).toBeGreaterThan(0);
    expect((await ordinalCell(page, 'Time', 2))?.visible).toBe(true);
    if (name !== 'narrow') {
      expect((await ordinalCell(page, 'Frames', 2))?.visible).toBe(true);
    }
    await page.screenshot({ path: resolve(evidence, `web-${name}.png`) });
  }
  await clickCanvasControl(page, 'ApplyContentPreview');
  const committed = await downloadText(page, testInfo);
  expect((await downloadText(page, testInfo)).content.equals(committed.content)).toBe(true);
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press('Control+z');
  expect((await findCanvasControl(page, 'ChapterCell.Time.2')).name).toBe(editedTime);
  await page.keyboard.press('Control+y');
  expect((await downloadText(page, testInfo)).content.equals(committed.content)).toBe(true);
});

test('Auto suggestions do not authorize Unknown frame edits', async ({ readyPage: page }) => {
  await loadBytes(page, 'unknown.txt', Buffer.from('CHAPTER01=00:00:00.000\nCHAPTER01NAME=A\nCHAPTER02=00:00:12.500\nCHAPTER02NAME=B\n'));
  await expect.poll(() => ordinalCell(page, 'Number', 2)).toBeTruthy();
  const initialTime = await ordinalCell(page, 'Time', 2);
  expect(initialTime?.text).toBe('00:00:12.500');
  await editFrame(page, 2, '1.5', false);
  await clickCanvasControl(page, 'ChapterCell.Number.1');
  await expect.poll(async () => (await ordinalCell(page, 'Frames', 2))?.type).toBe('FramePresentationView');
  expect((await ordinalCell(page, 'Frames', 2))?.name).toBe('300');
  await expect.poll(async () => (await ordinalCell(page, 'Time', 2))?.text).toBe('00:00:12.500');
  await chooseCanvasControlOption(page, 'FrameRateBox', 1);
  await editFrame(page, 2, '1.5', false);
  await clickCanvasControl(page, 'ChapterCell.Number.1');
  await expect.poll(async () => (await findCanvasControl(page, 'StatusText')).name).toBe('Updated');
  await expect.poll(async () => (await ordinalCell(page, 'Time', 2))?.text).toBe('00:00:00.063');
});

test('frame guidance uses control hover and conversion shows exact source, target and time effect before apply', async ({ readyPage: page }) => {
  await loadBytes(page, '00001_fch.mpls', await readFile(mplsPath));
  await expect.poll(() => ordinalCell(page, 'Number', 9)).toBeTruthy();
  const roundFrames = await findCanvasControl(page, 'RoundFramesBox');
  expect(roundFrames.visible).toBe(true);
  await chooseCanvasControlOption(page, 'FrameRateBox', 3);
  await clickCanvasControl(page, 'ChangeFpsButton');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control =>
    control.id === 'ApplyContentPreview' && control.visible && control.enabled)).toBe(true);
  expect((await findCanvasControl(page, 'ChangeFpsButton')).enabled).toBe(false);
  await hoverCanvasControl(page, 'ChangeFpsButton');
  await expect.poll(async () => (await findCanvasControl(page, 'ChangeFpsButton')).toolTip).toContain('Chapter times will change');
  const reviewTip = (await findCanvasControl(page, 'ChangeFpsButton')).toolTip ?? '';
  expect(reviewTip).toContain('24000/1001');
  expect(reviewTip).toContain('25/1');
  const apply = await findCanvasControl(page, 'ApplyContentPreview');
  expect(apply.visible).toBe(true);
  expect(apply.enabled).toBe(true);
  await clickCanvasControl(page, 'CancelContentPreview');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.id === 'ApplyContentPreview' && control.visible)).toBe(false);
});

test('frame-rate conversion keeps unknown source visible and cannot apply', async ({ readyPage: page }) => {
  await loadBytes(page, 'unknown.txt', Buffer.from('CHAPTER01=00:00:00.000\nCHAPTER01NAME=A\nCHAPTER02=00:00:12.500\nCHAPTER02NAME=B\n'));
  await expect.poll(() => ordinalCell(page, 'Number', 2)).toBeTruthy();
  await chooseCanvasControlOption(page, 'FrameRateBox', 3);
  await clickCanvasControl(page, 'ChangeFpsButton');
  await hoverCanvasControl(page, 'ChangeFpsButton');
  await expect.poll(async () => (await findCanvasControl(page, 'ChangeFpsButton')).toolTip).toContain('source rate is unknown');
  const reviewTip = (await findCanvasControl(page, 'ChangeFpsButton')).toolTip ?? '';
  expect(reviewTip).toContain('Not set');
  expect(reviewTip).toContain('25/1');
  expect((await findCanvasControl(page, 'ApplyContentPreview')).enabled).toBe(false);
  await clickCanvasControl(page, 'CancelContentPreview');
});

test('history changes clear pending previews without replaying stale content', async ({ readyPage: page }) => {
  await loadBytes(page, '00001_fch.mpls', await readFile(mplsPath));
  await expect.poll(() => ordinalCell(page, 'Number', 9)).toBeTruthy();
  const original = (await ordinalCell(page, 'Time', 2))?.text;
  const originalName = (await ordinalCell(page, 'Name', 2))?.text;
  const nameCell = await ordinalCell(page, 'Name', 2);
  await clickCanvasControl(page, nameCell!.id, { clickCount: 2 });
  await expect.poll(async () => {
    const editor = await ordinalCell(page, 'Name', 2);
    return editor?.type === 'TextBox' && editor.focused;
  }).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('Edited chapter');
  await expect.poll(async () => (await ordinalCell(page, 'Name', 2))?.value).toBe('Edited chapter');
  await page.keyboard.press('Tab');
  await expect.poll(async () => (await ordinalCell(page, 'Name', 2))?.text).toBe('Edited chapter');
  await expect.poll(async () => (await findCanvasControl(page, 'StatusText')).name).toBe('Updated');
  await replaceExpression(page, 't / 2');
  await expect.poll(async () => (await findCanvasControl(page, 'ApplyContentPreview')).enabled).toBe(true);
  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => (await findCanvasControl(page, 'History.Undo')).enabled).toBe(true);
  await clickCanvasControl(page, 'History.Undo');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await ordinalCell(page, 'Name', 2))?.text).toBe(originalName);
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control =>
    control.id === 'ApplyContentPreview' && control.visible)).toBe(false);
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control =>
    control.id === 'PreviewContentOptions' && control.visible)).toBe(true);
  expect((await ordinalCell(page, 'Time', 2))?.text).toBe(original);
  await page.screenshot({ path: resolve(evidence, 'web-preview-invalidated.png') });
});
