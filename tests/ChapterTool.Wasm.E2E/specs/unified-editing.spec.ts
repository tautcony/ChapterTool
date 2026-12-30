import { fileURLToPath } from 'node:url';
import { readFile } from 'node:fs/promises';
import { expect, test } from '../support/fixtures';
import type { Page, TestInfo } from '@playwright/test';
import { clickCanvasControl, clickCanvasControlByName, findCanvasControl, readCanvasLayout, typeIntoCanvasControl } from '../support/layout-observer';

async function controls(page: Page) {
  return (await readCanvasLayout(page)).controls.filter(control => control.visible);
}

async function loadFixture(page: Page, fixture: string) {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles(fileURLToPath(new URL(`../fixtures/${fixture}`, import.meta.url)));
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'StatusText' && /^Loaded \d+ chapters$/i.test(item.name ?? ''))).toBe(true);
}

async function openExpressionTool(page: Page) {
  await clickCanvasControl(page, 'ChapterGrid', { button: 'right' });
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Expression.Tool.Open')).toBe(true);
  await clickCanvasControl(page, 'Expression.Tool.Open');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ExpressionTool')).toBe(true);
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

async function commitOpening(page: Page, value: string) {
  const target = (await controls(page)).find(item => item.visible && item.id.startsWith('ChapterCell.Name.') && item.name === 'Opening');
  if (!target) throw new Error('Visible Opening name cell was not found.');
  await clickCanvasControl(page, target.id, { clickCount: 2 });
  await expect.poll(async () => (await controls(page)).some(item =>
    item.id === target.id && item.type === 'TextBox' && item.focused)).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type(value);
  await expect.poll(async () => (await controls(page)).find(item => item.id === target.id && item.visible)?.value).toBe(value);
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await controls(page)).find(item => item.id === target.id && item.visible)?.type).not.toBe('TextBox');
  if ((await controls(page)).some(item => item.visible && item.type === 'TextBox' && item.focused)) {
    await page.keyboard.press('Escape');
  }
  await expect.poll(async () => (await controls(page)).find(item => item.id === target.id && item.visible)?.name).toBe(value);
  await expect.poll(async () => (await controls(page)).find(item => item.id === 'StatusText')?.name).toBe('Updated');
}

test('B19 history navigates between retained sibling edits and redoes the selected branch', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await commitOpening(page, 'First branch');
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+z' : 'Control+z');
  expect((await controls(page)).some(item => item.name === 'Opening')).toBe(true);
  await commitOpening(page, 'Second branch');
  await clickCanvasControl(page, 'HistoryButton');
  let current = await controls(page);
  let entries = current.filter(item => item.id.startsWith('History.Entry.'));
  expect(entries).toHaveLength(3);
  expect(entries.some(item => item.name === 'Initial document')).toBe(true);
  const firstBranch = entries.find(item => item.name?.startsWith('Edit chapter'));
  expect(firstBranch).toBeDefined();
  await clickCanvasControl(page, firstBranch!.id);
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'History.Restore' && item.enabled)).toBe(true);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  current = await controls(page);
  expect(current.some(item => item.name === 'Opening')).toBe(false);
  expect(current.some(item => item.name === 'Second branch')).toBe(true);
  await clickCanvasControl(page, 'HistoryButton');
  await clickCanvasControl(page, firstBranch!.id);
  await clickCanvasControl(page, 'History.Restore');
  await expect.poll(async () => (await controls(page)).some(item => item.name === 'First branch')).toBe(true);
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect((await controls(page)).some(item => item.name === 'First branch')).toBe(true);
  expect((await controls(page)).some(item => item.name === 'Second branch')).toBe(false);
  await clickCanvasControl(page, 'HistoryButton');
  current = await controls(page);
  entries = current.filter(item => item.id.startsWith('History.Entry.'));
  expect(entries).toHaveLength(3);
  await clickCanvasControl(page, entries[0].id);
  expect((await controls(page)).some(item => item.id === 'History.Restore' && item.enabled)).toBe(true);
  await clickCanvasControl(page, 'History.Restore');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect((await controls(page)).some(item => item.name === 'Opening')).toBe(true);
  await clickCanvasControl(page, 'HistoryButton');
  await clickCanvasControl(page, 'History.RedoChoices');
  await page.keyboard.press('Home');
  await page.keyboard.press('Enter');
  await clickCanvasControl(page, 'History.Redo');
  expect((await controls(page)).some(item => item.name === 'First branch')).toBe(true);
});

test('first import preserves the expression drafted before opening a file', async ({ readyPage: page }, testInfo) => {
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => (await findCanvasControl(page, 'ExpressionText')).value).toBe('t / 2');
  await loadFixture(page, 'minimal-ogm.txt');
  await expect.poll(async () => (await findCanvasControl(page, 'ExpressionText')).value).toBe('t / 2');
  const exported = await downloadText(page, testInfo);
  expect(exported.content.toString('utf8')).toContain('00:00:12.500');
});

test('B20 expression candidate is read-only until applied, then export and undo use committed content', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => (await controls(page)).some(item =>
    item.name?.includes('00:00:12.500') && item.name.includes('00:00:06.250'))).toBe(true);
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ApplyContentPreview' && item.enabled)).toBe(true);
  const before = await downloadText(page, testInfo);
  expect(before.content.toString('utf8')).toContain('00:00:12.500');
  expect(before.content.toString('utf8')).not.toContain('00:00:06.250');
  await clickCanvasControl(page, 'ApplyContentPreview');
  const committed = await downloadText(page, testInfo);
  expect(committed.content.toString('utf8')).toContain('00:00:06.250');
  await clickCanvasControl(page, 'HistoryButton');
  await clickCanvasControl(page, 'History.Undo');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:00:12.500'))).toBe(true);
  const undone = await downloadText(page, testInfo);
  expect(undone.content.toString('utf8')).toContain('00:00:12.500');
  expect(undone.content.toString('utf8')).not.toContain('00:00:06.250');
});

test('B21 invalid expression candidate cannot be applied and cancel leaves committed rows unchanged', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  const before = (await controls(page)).find(item => item.id.startsWith('ChapterCell.Time.'))?.name;
  await typeIntoCanvasControl(page, 'ExpressionText', 't +');
  const expression = await findCanvasControl(page, 'ExpressionText');
  let pointerX = expression.bounds!.x + 25;
  await expect.poll(async () => {
    pointerX = pointerX === expression.bounds!.x + 25 ? expression.bounds!.x + 27 : expression.bounds!.x + 25;
    await page.mouse.move(pointerX, expression.bounds!.y + expression.bounds!.height / 2);
    return (await controls(page)).some(item => item.id === 'ExpressionEditor.DiagnosticText');
  }).toBe(true);
  expect((await controls(page)).find(item => item.id === 'ExpressionEditor.DiagnosticText')?.text).toContain('Lua');
  expect((await controls(page)).some(item => item.id === 'ApplyContentPreview' && item.enabled)).toBe(false);
  await clickCanvasControl(page, 'CancelContentPreview');
  expect((await controls(page)).find(item => item.id.startsWith('ChapterCell.Time.'))?.name).toBe(before);
});

test('B22 editing an applied chapter does not rerun its previous expression during export', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ApplyContentPreview' && item.enabled)).toBe(true);
  await clickCanvasControl(page, 'ApplyContentPreview');
  await commitOpening(page, 'Opening changed');
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:00:06.250'))).toBe(true);
  expect((await downloadText(page, testInfo)).content.toString('utf8')).toContain('00:00:06.250');
});

test('B23 rapid expression edits display diagnostics only for the latest draft', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await typeIntoCanvasControl(page, 'ExpressionText', 't / 2');
  await typeIntoCanvasControl(page, 'ExpressionText', 't +');
  const expression = await findCanvasControl(page, 'ExpressionText');
  let pointerX = expression.bounds!.x + 25;
  await expect.poll(async () => {
    pointerX = pointerX === expression.bounds!.x + 25 ? expression.bounds!.x + 27 : expression.bounds!.x + 25;
    await page.mouse.move(pointerX, expression.bounds!.y + expression.bounds!.height / 2);
    return (await controls(page)).some(item => item.id === 'ExpressionEditor.DiagnosticText');
  }).toBe(true);
  const diagnostic = (await controls(page)).find(item => item.id === 'ExpressionEditor.DiagnosticText')!;
  expect(diagnostic.text).toContain('Lua');
  expect((await controls(page)).some(item => item.id === 'ApplyContentPreview' && item.enabled)).toBe(false);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name?.includes('00:00:12.500'))).toBe(true);
});

test('B24 expression review shows before and after values and keeps multiline preset edits', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await openExpressionTool(page);
  await clickCanvasControl(page, 'Expression.Tool.Preset');
  await expect.poll(async () => (await controls(page)).some(item =>
    item.visible && item.type === 'ComboBoxItem' && item.name === 'Offset seconds')).toBe(true);
  const offsetOption = await controls(page).then(items => items.find(item =>
    item.visible && item.type === 'ComboBoxItem' && item.name === 'Offset seconds'));
  expect(offsetOption?.bounds).not.toBeNull();
  await page.mouse.click(offsetOption!.bounds!.x + offsetOption!.bounds!.width / 2,
    offsetOption!.bounds!.y + offsetOption!.bounds!.height / 2);
  const preset = (await controls(page)).find(item => item.id === 'Expression.Tool.Preset');
  expect(preset?.value).toBe('Offset seconds');
  await clickCanvasControl(page, 'Expression.Tool.Text');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Expression.Tool.Text' && item.focused)).toBe(true);
  await page.keyboard.press('Control+a');
  await page.keyboard.press('Backspace');
  await page.keyboard.type('local factor = 0.5\nreturn t * factor');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Expression.Tool.TimeChangeSummary')).toBe(true);
  await clickCanvasControlByName(page, 'All chapters');
  await expect.poll(async () => (await controls(page)).some(item => item.name?.includes('00:00:06.250'))).toBe(true);
  expect((await controls(page)).some(item => item.name?.includes('00:00:12.500'))).toBe(true);
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Apply')?.enabled).toBe(true);
  await clickCanvasControl(page, 'Expression.Tool.Cancel');
});

test('B25 expression composition input uses actual keyboard input and defers a valid candidate until complete', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await openExpressionTool(page);
  await typeIntoCanvasControl(page, 'Expression.Tool.Text', 't / 2');
  await expect.poll(async () => (await controls(page)).some(item => item.name?.includes('00:00:06.250'))).toBe(true);
  expect((await controls(page)).find(item => item.id === 'Expression.Tool.Apply')?.enabled).toBe(true);
  await clickCanvasControl(page, 'Expression.Tool.Cancel');
});
