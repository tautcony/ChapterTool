import { expect, test } from '../support/fixtures';
import type { Page } from '@playwright/test';
import { fileURLToPath } from 'node:url';
import { clickCanvasControl, findCanvasControl, readCanvasLayout } from '../support/layout-observer';

async function loadFixture(page: Page) {
  const chooserPromise = page.waitForEvent('filechooser');
  await clickCanvasControl(page, 'LoadButton');
  await (await chooserPromise).setFiles(fileURLToPath(new URL('../fixtures/minimal-ogm.txt', import.meta.url)));
}

async function editChapter(page: Page) {
  await loadFixture(page);
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.name === 'Opening')).toBe(true);

  const opening = await findCanvasControl(page, 'ChapterCell.Name.1');
  await clickCanvasControl(page, opening.id, { clickCount: 2 });
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(item => item.id === opening.id && item.type === 'TextBox' && item.visible)).toBe(true);
  await clickCanvasControl(page, opening.id);
  await expect.poll(async () => {
    const editor = (await readCanvasLayout(page)).controls.find(control => control.id === opening.id);
    return editor?.type === 'TextBox' && editor.focused;
  }).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type('Unsaved chapter');
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(control => control.name === 'Unsaved chapter')).toBe(true);
}

test('dirty edits ask before closing the browser tab and honor cancel or leave', async ({ readyPage: page }) => {
  await editChapter(page);

  const canceled = page.waitForEvent('dialog').then(async dialog => {
    expect(dialog.type()).toBe('beforeunload');
    await dialog.dismiss();
  });
  await page.close({ runBeforeUnload: true });
  await canceled;
  expect(page.isClosed()).toBe(false);

  // Use a fresh dirty page for the accepted close. Firefox keeps the canceled
  // page alive but does not show a second beforeunload dialog for that target.
  const acceptedPage = await page.context().newPage();
  await acceptedPage.goto(page.url());
  await expect(acceptedPage.locator('#out')).toHaveAttribute('data-app-ready', 'true');
  await editChapter(acceptedPage);

  const accepted = acceptedPage.waitForEvent('dialog').then(async dialog => {
    expect(dialog.type()).toBe('beforeunload');
    await dialog.accept();
  });
  await acceptedPage.close({ runBeforeUnload: true });
  await accepted;
  await expect.poll(() => acceptedPage.isClosed()).toBe(true);
});
