import { fileURLToPath } from 'node:url';
import { readFile } from 'node:fs/promises';
import { expect, test } from '../support/fixtures';
import type { Page, TestInfo } from '@playwright/test';
import { chooseCanvasControlOption, clickCanvasControl, clickCanvasControlByName, readCanvasLayout } from '../support/layout-observer';

async function controls(page: Page) {
  return (await readCanvasLayout(page)).controls.filter(control => control.visible);
}

async function loadFixture(page: Page, fixture: string) {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles(fileURLToPath(new URL(`../fixtures/${fixture}`, import.meta.url)));
}

async function loadBytes(page: Page, name: string, buffer: Buffer) {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles({ name, mimeType: 'application/octet-stream', buffer });
}

async function download(page: Page, testInfo: TestInfo, controlId: string) {
  const pending = page.waitForEvent('download', { timeout: 10_000 });
  await clickCanvasControl(page, controlId);
  const item = await pending;
  expect(await item.failure()).toBeNull();
  const path = testInfo.outputPath(item.suggestedFilename());
  await item.saveAs(path);
  return { filename: item.suggestedFilename(), content: await readFile(path) };
}

async function resetSettingsClose(page: Page) {
  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'Settings.CloseConfirmation.Discard')).toBe(true);
  await clickCanvasControl(page, 'Settings.CloseConfirmation.Discard');
}

test('portable output settings validate drafts, cancel cleanly, and retain a failed apply', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Output');
  const language = (await controls(page)).find(item => item.id === 'Settings.DefaultXmlLanguage')!;
  const encoding = (await controls(page)).find(item => item.id === 'Settings.OutputEncoding')!;
  const bom = (await controls(page)).find(item => item.id === 'Settings.EmitBom')!;
  const originalStatus = (await controls(page)).find(item => item.id === 'Settings.Status')?.name;
  const original = { language: language.value, encoding: encoding.value, bom: bom.checked };
  await chooseCanvasControlOption(page, 'Settings.DefaultXmlLanguage', 1);
  await chooseCanvasControlOption(page, 'Settings.OutputEncoding', 1);
  await clickCanvasControl(page, 'Settings.EmitBom');
  await resetSettingsClose(page);

  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Output');
  expect((await controls(page)).find(item => item.id === 'Settings.DefaultXmlLanguage')?.value).toBe(original.language);
  expect((await controls(page)).find(item => item.id === 'Settings.OutputEncoding')?.value).toBe(original.encoding);
  expect((await controls(page)).find(item => item.id === 'Settings.EmitBom')?.checked).toBe(original.bom);

  await chooseCanvasControlOption(page, 'Settings.DefaultXmlLanguage', 1);
  await chooseCanvasControlOption(page, 'Settings.OutputEncoding', 1);
  await clickCanvasControl(page, 'Settings.EmitBom');
  await page.evaluate(() => {
    Storage.prototype.setItem = () => { throw new DOMException('Storage unavailable', 'QuotaExceededError'); };
  });
  await clickCanvasControl(page, 'Settings.Save');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'SettingsTool')).toBe(true);
  const failedStatus = (await controls(page)).find(item => item.id === 'Settings.Status')?.name;
  expect(failedStatus).toBeTruthy();
  expect(failedStatus).not.toBe(originalStatus);
  expect((await controls(page)).find(item => item.id === 'Settings.DefaultXmlLanguage')?.value).not.toBe(original.language);
  expect((await controls(page)).find(item => item.id === 'Settings.OutputEncoding')?.value).not.toBe(original.encoding);
  expect((await controls(page)).find(item => item.id === 'Settings.EmitBom')?.checked).toBe(!original.bom);
  await resetSettingsClose(page);
  await clickCanvasControl(page, 'SettingsWindow');
  await clickCanvasControl(page, 'Settings.Tab.Output');
  expect((await controls(page)).find(item => item.id === 'Settings.DefaultXmlLanguage')?.value).toBe(original.language);
  expect((await controls(page)).find(item => item.id === 'Settings.OutputEncoding')?.value).toBe(original.encoding);
  expect((await controls(page)).find(item => item.id === 'Settings.EmitBom')?.checked).toBe(original.bom);
});

test('frame-rate conversion reviews typed candidate values, then undo and redo the atomic apply', async ({ readyPage: page }) => {
  const bytes = await readFile(new URL('../../ChapterTool.Core.Tests/Fixtures/Importing/Disc/Mpls/00001_Hidan_no_Aria_AA.mpls', import.meta.url));
  await loadBytes(page, '00001_Hidan_no_Aria_AA.mpls', bytes);
  await expect.poll(async () => (await controls(page)).filter(item => item.id.startsWith('ChapterCell.Number.')).length).toBe(6);
  const timeCells = (await controls(page)).filter(item => item.id.startsWith('ChapterCell.Time.'));
  const secondTimeId = timeCells[1].id;
  const originalTime = timeCells[1].name;
  await chooseCanvasControlOption(page, 'FrameRateBox', 3);
  expect((await controls(page)).find(item => item.id === 'FrameRateBox')?.value).toContain('25');
  await clickCanvasControl(page, 'ChangeFpsButton');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ApplyContentPreview')).toBe(true);
  const reviewTooltip = (await controls(page)).find(item => item.id === 'ChangeFpsButton')?.toolTip;
  expect(reviewTooltip).toContain('24000/1001');
  expect(reviewTooltip).toContain('25');
  const previewId = secondTimeId.replace('ChapterCell.', 'ChapterPreviewCell.');
  const candidate = (await controls(page)).find(item => item.id === previewId);
  expect(candidate).toBeDefined();
  expect(candidate!.name).not.toBe(originalTime);
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Frames.'))).toBe(true);
  await clickCanvasControl(page, 'CancelContentPreview');
  expect((await controls(page)).find(item => item.id === secondTimeId)?.name).toBe(originalTime);

  await clickCanvasControl(page, 'ChangeFpsButton');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'ApplyContentPreview')).toBe(true);
  const appliedCandidate = (await controls(page)).find(item => item.id === previewId)!.name?.match(/preview ([\d:.]+);/)?.[1];
  expect(appliedCandidate).toBeTruthy();
  await clickCanvasControl(page, 'ApplyContentPreview');
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name === appliedCandidate)).toBe(true);
  await clickCanvasControl(page, 'HistoryButton');
  await clickCanvasControl(page, 'History.Undo');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect((await controls(page)).find(item => item.id === secondTimeId)?.name).toBe(originalTime);
  await clickCanvasControl(page, 'HistoryButton');
  await clickCanvasControl(page, 'History.Redo');
  await clickCanvasControl(page, 'SecondarySurface.Close');
  expect((await controls(page)).some(item => item.id.startsWith('ChapterCell.Time.') && item.name === appliedCandidate)).toBe(true);
});

test('portable log inspector closes excluded records and exports exact visible records', async ({ readyPage: page }, testInfo) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await clickCanvasControl(page, 'LogWindow');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'LogsTool')).toBe(true);
  const entries = (await controls(page)).filter(item => item.id.startsWith('Log.Entry.'));
  expect(entries.length).toBeGreaterThan(0);
  const selected = entries[0];
  const detailsButton = (await controls(page)).find(item => item.id === `Log.Details.${selected.id.slice('Log.Entry.'.length)}`);
  expect(detailsButton).toBeDefined();
  await clickCanvasControl(page, detailsButton!.id);
  const detailPanel = (await controls(page)).find(item => item.id === 'Log.DetailsPanel');
  expect(detailPanel).toBeDefined();
  const retainedDetails = detailPanel!.name;
  expect(retainedDetails).toBe(selected.name);
  expect((await controls(page)).find(item => item.id === selected.id)?.selected).toBe(true);

  await clickCanvasControl(page, 'Log.Search');
  await page.keyboard.type('no-browser-log-matches-this');
  await expect.poll(async () => (await controls(page)).filter(item => item.id.startsWith('Log.Entry.')).length).toBe(0);
  expect((await controls(page)).find(item => item.id === 'Log.EntryCount')?.text).toContain('0');
  expect((await controls(page)).some(item => item.id === 'Log.DetailsPanel')).toBe(false);
  await clickCanvasControlByName(page, 'Reset filters');
  await expect.poll(async () => (await controls(page)).filter(item => item.id.startsWith('Log.Entry.')).length).toBe(entries.length);
  expect((await controls(page)).some(item => item.id.startsWith('Log.Entry.') && item.selected)).toBe(false);

  await clickCanvasControl(page, detailsButton!.id);
  await clickCanvasControl(page, 'Log.Search');
  await page.keyboard.type('completed');
  await expect.poll(async () => (await controls(page)).find(item => item.id === 'Log.Search')?.value).toBe('completed');
  await expect.poll(async () => (await controls(page)).filter(item => item.id.startsWith('Log.Entry.')).length).toBe(1);
  expect((await controls(page)).find(item => item.id === 'Log.DetailsPanel')?.name).toBe(retainedDetails);
  await clickCanvasControl(page, 'Log.Details.Close');
  expect((await controls(page)).find(item => item.id === selected.id)?.selected).toBe(true);
  const countText = (await controls(page)).find(item => item.id === 'Log.EntryCount')?.text ?? '';
  const visibleCount = Number(countText.match(/\d+/)?.[0]);
  expect(visibleCount).toBeGreaterThan(0);
  await clickCanvasControl(page, 'Log.MoreActions');
  await chooseCanvasControlOption(page, 'Log.ExportFormat', 0);
  const exported = await download(page, testInfo, 'Log.Export');
  const records = JSON.parse(exported.content.toString('utf8')) as unknown[];
  expect(records).toHaveLength(visibleCount);
  expect((await controls(page)).find(item => item.id === 'Log.EntryCount')?.text).toContain(String(visibleCount));
});
