import { expect, test } from '../support/fixtures';
import { fileURLToPath } from 'node:url';
import { clickCanvasControl, readCanvasLayout } from '../support/layout-observer';

async function loadFixture(page: Parameters<typeof readCanvasLayout>[0], fixture: string) {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles(fileURLToPath(new URL(`../fixtures/${fixture}`, import.meta.url)));
  await expect.poll(async () => {
    const layout = await readCanvasLayout(page);
    const loaded = layout.controls.some(item => item.id === 'StatusText' && /^Loaded \d+ chapters$/i.test(item.name ?? ''));
    return loaded ? layout.controls.filter(item => item.id.startsWith('ChapterCell.Number.') && item.visible).length : 0;
  }).toBeGreaterThan(0);
}

async function controls(page: Parameters<typeof readCanvasLayout>[0]) {
  return (await readCanvasLayout(page)).controls.filter(control => control.visible);
}

async function control(page: Parameters<typeof readCanvasLayout>[0], id: string) {
  const match = (await controls(page)).find(item => item.id === id);
  expect(match, `visible AutomationId ${id}`).toBeDefined();
  return match!;
}

async function editFirstChapterName(page: Parameters<typeof readCanvasLayout>[0], value: string) {
  const cell = (await controls(page)).find(item => item.id.startsWith('ChapterCell.Name.') && item.name === 'Opening');
  expect(cell, 'visible Opening name cell').toBeDefined();
  await clickCanvasControl(page, cell!.id, { clickCount: 2 });
  await expect.poll(async () => (await controls(page)).some(item => item.type === 'TextBox' && item.focused)).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type(value);
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(item => item.visible && item.name === value)).toBe(true);
}

test('history inspection shows localized root and field details without moving the cursor, then redoes the chosen branch', async ({ readyPage: page }) => {
  await loadFixture(page, 'minimal-ogm.txt');
  await editFirstChapterName(page, 'First branch');
  await clickCanvasControl(page, 'ChapterGrid');
  await page.keyboard.press(process.platform === 'darwin' ? 'Meta+z' : 'Control+z');
  expect((await controls(page)).some(item => item.name === 'Opening')).toBe(true);
  await editFirstChapterName(page, 'Second branch');

  const backgroundGrid = await control(page, 'ChapterGrid');
  await clickCanvasControl(page, 'HistoryButton');
  let current = await controls(page);
  expect(current.some(item => item.id === 'HistoryEntries')).toBe(true);
  const historyEntries = () => controls(page).then(items => items.filter(item => item.id.startsWith('History.Entry.')));
  const entries = await historyEntries();
  expect(entries).toHaveLength(3);
  expect(entries.map(item => item.name)).toContain('Initial document');
  expect(entries.filter(item => item.name?.startsWith('Edit chapter'))).toHaveLength(2);
  const historyBounds = await control(page, 'HistoryEntries');
  expect(historyBounds.bounds!.x).toBeGreaterThanOrEqual(0);
  expect(historyBounds.bounds!.y).toBeGreaterThanOrEqual(0);
  expect(historyBounds.bounds!.x + historyBounds.bounds!.width).toBeLessThanOrEqual((await readCanvasLayout(page)).canvas.width);
  expect(historyBounds.bounds!.y + historyBounds.bounds!.height).toBeLessThanOrEqual((await readCanvasLayout(page)).canvas.height);

  await clickCanvasControl(page, entries[0].id);
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'History.RootChapterList')).toBe(true);
  current = await controls(page);
  expect(current.some(item => item.id === 'History.RootChapterList')).toBe(true);
  expect(current.some(item => item.name === 'Opening')).toBe(true);
  expect(current.filter(item => item.id.startsWith('ChapterCell.Name.')).some(item => item.name === 'Second branch')).toBe(false);
  expect((await historyEntries()).filter(item => item.name?.startsWith('Edit chapter'))).toHaveLength(2);

  await clickCanvasControl(page, 'SecondarySurface.Close');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'HistoryEntries')).toBe(false);
  await expect.poll(async () => (await controls(page)).some(item => item.id.startsWith('ChapterCell.Name.') && item.name === 'Second branch')).toBe(true);
  await clickCanvasControl(page, 'HistoryButton');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'HistoryEntries')).toBe(true);

  const latest = (await historyEntries()).at(-1)!;
  await clickCanvasControl(page, latest.id);
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'History.ChangeFilter' && item.visible)).toBe(true);
  current = await controls(page);
  expect(current.find(item => item.id === 'History.Restore')?.enabled).toBe(false);
  const changes = current.filter(item => item.id === 'History.HistoryChanges');
  expect(changes.length).toBeGreaterThan(0);
  expect(current.some(item => item.name === 'Opening')).toBe(true);
  expect(current.some(item => item.name === 'Second branch')).toBe(true);
  const changeFilter = current.find(item => item.id === 'History.ChangeFilter');
  expect(changeFilter).toBeDefined();
  const visibleOptions = async () => (await controls(page))
    .filter(item => item.type === 'ComboBoxItem' && item.visible && item.name !== null && item.bounds !== null)
    .sort((left, right) => (left.bounds?.y ?? 0) - (right.bounds?.y ?? 0));
  const backgroundLayout = await readCanvasLayout(page);
  expect(backgroundLayout.controls.some(item => item.id === 'ChapterGrid' && item.visible)).toBe(false);
  expect(backgroundLayout.controls.some(item => item.id.startsWith('ChapterCell.Name.') && item.visible)).toBe(false);
  await clickCanvasControl(page, 'History.ChangeFilter');
  await expect.poll(async () => (await visibleOptions()).some(item => item.name === 'Modified')).toBe(true);
  const modifiedOption = (await visibleOptions()).find(item => item.name === 'Modified');
  expect(modifiedOption?.bounds).not.toBeNull();
  await page.mouse.click(
    modifiedOption!.bounds!.x + modifiedOption!.bounds!.width / 2,
    modifiedOption!.bounds!.y + modifiedOption!.bounds!.height / 2,
  );
  await expect.poll(async () => (await controls(page)).find(item => item.id === 'History.ChangeFilter')?.value).toContain('Modified');
  await clickCanvasControl(page, 'History.ChangeFilter');
  await expect.poll(async () => (await visibleOptions()).some(item => item.name === 'Modified')).toBe(true);
  await page.mouse.click(
    backgroundGrid.bounds!.x + backgroundGrid.bounds!.width / 2,
    backgroundGrid.bounds!.y + backgroundGrid.bounds!.height / 2,
  );
  current = await controls(page);
  expect(current.some(item => item.id === 'HistoryEntries')).toBe(true);
  expect(current.some(item => item.id === 'SecondarySurface.Close')).toBe(true);
  if (!(await visibleOptions()).some(item => item.name === 'Modified')) {
    await clickCanvasControl(page, 'History.ChangeFilter');
    await expect.poll(async () => (await visibleOptions()).some(item => item.name === 'Modified')).toBe(true);
  }
  await page.keyboard.press('Enter');
  current = await controls(page);
  expect(current.some(item => item.id === 'HistoryEntries')).toBe(true);
  expect(current.find(item => item.id === 'History.ChangeFilter')?.value).toContain('Modified');
  expect(current.some(item => item.id === 'History.HistoryChanges')).toBe(true);

  await expect.poll(async () => (await visibleOptions()).length).toBe(0);
  await clickCanvasControl(page, 'History.Undo');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'History.RedoChoices' && item.enabled)).toBe(true);
  expect((await controls(page)).some(item => item.name === 'Initial document')).toBe(true);
  const redoChoices = await control(page, 'History.RedoChoices');
  expect(redoChoices.enabled).toBe(true);
  await clickCanvasControl(page, 'History.RedoChoices');
  await expect.poll(async () => (await visibleOptions()).length).toBeGreaterThan(0);
  const firstRedoOption = (await visibleOptions()).find(item => item.name === 'Edit chapter · Name');
  expect(firstRedoOption?.bounds).not.toBeNull();
  await page.mouse.click(
    firstRedoOption!.bounds!.x + firstRedoOption!.bounds!.width / 2,
    firstRedoOption!.bounds!.y + firstRedoOption!.bounds!.height / 2,
  );
  await clickCanvasControl(page, 'History.RedoChoice');
  expect((await controls(page)).some(item => item.id.startsWith('History.Entry.'))).toBe(true);
  await page.keyboard.press('Escape');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'SecondarySurface.Close')).toBe(false);
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'HistoryButton' && item.focused)).toBe(true);
  await expect.poll(async () => (await controls(page)).some(item => item.id.startsWith('ChapterCell.Name.') && item.name === 'First branch')).toBe(true);
});

test('narrow history details retain reachable restore and modal keyboard focus', async ({ readyPage: page }) => {
  await page.setViewportSize({ width: 390, height: 640 });
  await loadFixture(page, 'minimal-ogm.txt');
  await editFirstChapterName(page, 'Narrow history edit');
  await clickCanvasControl(page, 'HistoryButton');

  let current = await controls(page);
  const entries = current.filter(item => item.id.startsWith('History.Entry.'));
  expect(entries.length).toBeGreaterThan(0);
  const historyBounds = await control(page, 'NarrowHistoryEntries');
  expect(historyBounds.bounds!.x).toBeGreaterThanOrEqual(0);
  expect(historyBounds.bounds!.y).toBeGreaterThanOrEqual(0);
  expect(historyBounds.bounds!.x + historyBounds.bounds!.width).toBeLessThanOrEqual((await readCanvasLayout(page)).canvas.width);
  expect(historyBounds.bounds!.y + historyBounds.bounds!.height).toBeLessThanOrEqual((await readCanvasLayout(page)).canvas.height);
  expect(current.some(item => item.id === 'History.HistoryTab')).toBe(true);
  expect(current.some(item => item.id === 'History.DetailsTab')).toBe(true);
  await clickCanvasControl(page, 'History.DetailsTab');
  current = await controls(page);
  expect(current.some(item => item.id === 'History.DetailsTab' && item.focused)).toBe(true);
  await clickCanvasControl(page, 'History.HistoryTab');
  current = await controls(page);
  expect(current.some(item => item.id === 'History.HistoryTab' && item.focused)).toBe(true);

  const root = entries.find(item => item.name === 'Initial document')!;
  await clickCanvasControl(page, root.id);
  await clickCanvasControl(page, 'History.DetailsTab');
  await expect.poll(async () => {
    const details = await controls(page);
    return details.some(item => item.name === 'Initial document')
      && details.some(item => item.name === 'Opening')
      && details.some(item => item.id === 'History.Restore' && item.enabled);
  }).toBe(true);
  const restore = (await controls(page)).find(item => item.id === 'History.Restore' && item.enabled);
  expect(restore).toBeDefined();
  expect(restore!.bounds).not.toBeNull();
  expect(restore!.clipBounds).not.toBeNull();
  await clickCanvasControl(page, 'History.Restore');
  await expect.poll(async () => (await controls(page)).some(item => item.name === 'Initial document' && item.visible)).toBe(true);
  expect((await controls(page)).some(item => item.name === 'Opening')).toBe(true);
  await page.keyboard.press('Escape');
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'SecondarySurface.Close')).toBe(false);
  await expect.poll(async () => (await controls(page)).some(item => item.id === 'HistoryButton' && item.focused)).toBe(true);
});
