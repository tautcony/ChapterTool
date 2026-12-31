import { expect, type Page } from '@playwright/test';
import { resolveCanvasControlId } from './control-id-resolver.mjs';

export type CanvasRect = {
  x: number;
  y: number;
  width: number;
  height: number;
};

export type CanvasControl = {
  id: string;
  name: string | null;
  toolTip: string | null;
  type: string;
  enabled: boolean;
  visible: boolean;
  bounds: CanvasRect | null;
  clipBounds: CanvasRect | null;
  text: string | null;
  value: string | null;
  checked: boolean | null;
  selected: boolean | null;
  focused: boolean;
};

export type CanvasLayout = {
  canvas: {
    width: number;
    height: number;
    dpr: number;
  };
  controls: CanvasControl[];
};

declare global {
  interface Window {
    chapterToolTestObserver?: {
      readLayout: () => Promise<CanvasLayout>;
    };
  }
}

const MAX_CONTROLS = 4096;
const MAX_TEXT = 512;

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function finiteNumber(value: unknown, label: string): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) {
    throw new Error(`The Canvas layout observer returned an invalid ${label}.`);
  }
  return value;
}

function requireKeys(value: Record<string, unknown>, keys: string[], label: string): void {
  const actual = Object.keys(value).sort((a, b) => a.localeCompare(b));
  const expected = [...keys].sort((a, b) => a.localeCompare(b));
  if (actual.length !== expected.length || actual.some((key, index) => key !== expected[index])) {
    throw new Error(`The Canvas layout observer returned unexpected fields for ${label}.`);
  }
}

function readRect(value: unknown, label: string): CanvasRect | null {
  if (value === null) return null;
  if (!isRecord(value)) throw new Error(`The Canvas layout observer returned an invalid ${label}.`);
  requireKeys(value, ['x', 'y', 'width', 'height'], label);
  const rect = {
    x: finiteNumber(value.x, `${label}.x`),
    y: finiteNumber(value.y, `${label}.y`),
    width: finiteNumber(value.width, `${label}.width`),
    height: finiteNumber(value.height, `${label}.height`),
  };
  if (rect.width < 0 || rect.height < 0) throw new Error(`The Canvas layout observer returned a negative ${label} size.`);
  return rect;
}

function validateLayout(value: unknown): CanvasLayout {
  if (!isRecord(value) || !isRecord(value.canvas) || !Array.isArray(value.controls)) {
    throw new Error('The Canvas layout observer returned an invalid layout snapshot.');
  }
  requireKeys(value, ['canvas', 'controls'], 'layout');
  requireKeys(value.canvas, ['width', 'height', 'dpr'], 'canvas');
  const canvas = {
    width: finiteNumber(value.canvas.width, 'canvas.width'),
    height: finiteNumber(value.canvas.height, 'canvas.height'),
    dpr: finiteNumber(value.canvas.dpr, 'canvas.dpr'),
  };
  if (canvas.width <= 0 || canvas.height <= 0 || canvas.dpr <= 0 || value.controls.length > MAX_CONTROLS) {
    throw new Error('The Canvas layout observer returned an out-of-bounds layout snapshot.');
  }

  const ids = new Set<string>();
  const controls = value.controls.map((item, index): CanvasControl => {
    if (!isRecord(item)) throw new Error(`The Canvas layout observer returned invalid control ${index}.`);
    requireKeys(item, ['id', 'name', 'toolTip', 'type', 'enabled', 'visible', 'bounds', 'clipBounds', 'text', 'value', 'checked', 'selected', 'focused'], `control ${index}`);
    const { id, name, toolTip, type, enabled, visible, text, value, checked, selected, focused } = item;
    if (typeof id !== 'string' || id.length > MAX_TEXT || (visible && id !== '' && ids.has(id))) {
      throw new Error(`The Canvas layout observer returned an invalid or duplicate visible control id ${JSON.stringify(id)} at ${index}.`);
    }
    if (visible && id !== '') ids.add(id);
    if (!(name === null || (typeof name === 'string' && name.length <= MAX_TEXT)) ||
        typeof type !== 'string' || type.length === 0 || type.length > MAX_TEXT ||
        typeof enabled !== 'boolean' || typeof visible !== 'boolean' ||
        !(text === null || (typeof text === 'string' && text.length <= MAX_TEXT)) ||
        !(value === null || (typeof value === 'string' && value.length <= MAX_TEXT)) ||
        !(toolTip === null || (typeof toolTip === 'string' && toolTip.length <= MAX_TEXT)) ||
        !(checked === null || typeof checked === 'boolean') ||
        !(selected === null || typeof selected === 'boolean') || typeof focused !== 'boolean') {
      throw new Error(`The Canvas layout observer returned invalid metadata for control ${id}.`);
    }
    return {
      id,
      name,
      toolTip,
      type,
      enabled,
      visible,
      bounds: readRect(item.bounds, `${id}.bounds`),
      clipBounds: readRect(item.clipBounds, `${id}.clipBounds`),
      text,
      value,
      checked,
      selected,
      focused,
    };
  });
  return { canvas, controls };
}

/** Read the deliberately narrow Avalonia Canvas layout projection. */
export async function readCanvasLayout(page: Page): Promise<CanvasLayout> {
  const value: unknown = await page.evaluate(() => {
    const observer = window.chapterToolTestObserver;
    if (!observer || typeof observer.readLayout !== 'function') return null;
    if (Object.keys(observer).length !== 1 || !Object.keys(observer).includes('readLayout')) return null;
    return observer.readLayout();
  });
  if (value === null) throw new Error('The browser host has not installed its read-only Canvas layout observer.');
  if (JSON.stringify(value).length > 1_048_576) throw new Error('The Canvas layout observer exceeded its JSON size limit.');
  const layout = validateLayout(value);
  const viewport = page.viewportSize();
  if (viewport && (layout.canvas.width !== viewport.width || layout.canvas.height !== viewport.height)) {
    await expect.poll(() => page.evaluate(async () => (await window.chapterToolTestObserver?.readLayout())?.canvas)).toMatchObject(viewport);
    return validateLayout(await page.evaluate(() => window.chapterToolTestObserver?.readLayout()));
  }
  return layout;
}


function intersect(left: CanvasRect, right: CanvasRect): CanvasRect | null {
  const x = Math.max(left.x, right.x);
  const y = Math.max(left.y, right.y);
  const rightEdge = Math.min(left.x + left.width, right.x + right.width);
  const bottomEdge = Math.min(left.y + left.height, right.y + right.height);
  if (rightEdge <= x || bottomEdge <= y) return null;
  return { x, y, width: rightEdge - x, height: bottomEdge - y };
}

function targetBounds(control: CanvasControl, canvas: CanvasLayout['canvas'], action: 'click' | 'hover' = 'click'): CanvasRect {
  if ((action === 'click' && !control.enabled) || !control.visible || !control.bounds) {
    throw new Error(`Canvas control ${control.id} is not interactable.`);
  }
  const canvasBounds = { x: 0, y: 0, width: canvas.width, height: canvas.height };
  const clippedToCanvas = intersect(control.bounds, canvasBounds);
  const visibleBounds = clippedToCanvas && control.clipBounds ? intersect(clippedToCanvas, control.clipBounds) : clippedToCanvas;
  if (!visibleBounds) throw new Error(`Canvas control ${control.id} is fully clipped.`);
  return visibleBounds;
}

export async function findCanvasControl(page: Page, id: string, occurrence = 0): Promise<CanvasControl> {
  if (id.length === 0) throw new Error('A Canvas control must have a non-empty AutomationId.');
  const layout = await readCanvasLayout(page);
  const resolvedId = resolveCanvasControlId(layout, id);
  const matches = resolvedId === null ? [] : layout.controls.filter(control => control.id === resolvedId && control.visible);
  if (!matches[occurrence]) throw new Error(`Canvas control ${id} occurrence ${occurrence} was not found.`);
  return matches[occurrence];
}

export async function findCanvasControlByName(page: Page, name: string, occurrence = 0): Promise<CanvasControl> {
  const layout = await readCanvasLayout(page);
  const matches = layout.controls.filter(control => control.name === name && control.visible);
  if (!matches[occurrence]) throw new Error(`Canvas control named ${JSON.stringify(name)} occurrence ${occurrence} was not found.`);
  return matches[occurrence];
}

export async function clickCanvasControl(page: Page, id: string, options: { occurrence?: number; button?: 'left' | 'right'; clickCount?: number } = {}): Promise<void> {
  const target = async () => {
    const layout = await readCanvasLayout(page);
    const resolvedId = resolveCanvasControlId(layout, id);
    const control = layout.controls.filter(item => item.id === resolvedId && item.visible)[options.occurrence ?? 0];
    return { layout, control };
  };
  let { layout, control } = await target();
  if (!control?.enabled) {
    await expect.poll(async () => (await target()).control?.enabled, { message: `Enabled Canvas control ${id}` }).toBe(true);
    ({ layout, control } = await target());
  }
  if (!control) throw new Error(`Visible Canvas control ${id} was not found.`);
  const bounds = targetBounds(control, layout.canvas);
  const fraction = control.type === 'SplitButton' ? 0.3 : 0.5;
  await page.mouse.click(bounds.x + bounds.width * fraction, bounds.y + bounds.height / 2, {
    button: options.button ?? 'left',
    clickCount: options.clickCount ?? 1,
  });
}

export async function hoverCanvasControl(page: Page, id: string, occurrence = 0): Promise<void> {
  const layout = await readCanvasLayout(page);
  const resolvedId = resolveCanvasControlId(layout, id);
  const control = resolvedId === null ? undefined : layout.controls.filter(item => item.id === resolvedId && item.visible)[occurrence];
  if (!control) throw new Error(`Visible Canvas control ${id} was not found.`);
  const bounds = targetBounds(control, layout.canvas, 'hover');
  await page.mouse.move(bounds.x + bounds.width / 2, bounds.y + bounds.height / 2);
}

export async function clickCanvasControlByName(
  page: Page,
  name: string,
  options: { occurrence?: number; button?: 'left' | 'right'; clickCount?: number } = {},
): Promise<void> {
  const layout = await readCanvasLayout(page);
  const control = layout.controls.filter(item => item.name === name && item.visible)[options.occurrence ?? 0];
  if (!control) throw new Error(`Visible Canvas control named ${JSON.stringify(name)} was not found.`);
  const bounds = targetBounds(control, layout.canvas);
  await page.mouse.click(bounds.x + bounds.width / 2, bounds.y + bounds.height / 2, {
    button: options.button ?? 'left',
    clickCount: options.clickCount ?? 1,
  });
}

export async function pressCanvasControl(page: Page, id: string, key: string, occurrence = 0): Promise<void> {
  await clickCanvasControl(page, id, { occurrence });
  await page.keyboard.press(key);
}

export async function typeIntoCanvasControl(page: Page, id: string, text: string, occurrence = 0): Promise<void> {
  await clickCanvasControl(page, id, {
    occurrence,
    clickCount: id.startsWith('ChapterCell.') ? 2 : 1,
  });
  await expect.poll(async () => (await findCanvasControl(page, id, occurrence)).focused).toBe(true);
  await page.keyboard.press('Home');
  await page.keyboard.press('Shift+End');
  await page.keyboard.type(text);
}

export async function chooseCanvasControlOption(page: Page, id: string, optionIndex: number, occurrence = 0): Promise<void> {
  if (!Number.isInteger(optionIndex) || optionIndex < 0) throw new Error('The option index must be a non-negative integer.');
  await clickCanvasControl(page, id, { occurrence });
  await page.keyboard.press('Home');
  for (let index = 0; index < optionIndex; index += 1) await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
}

export async function dragFileToCanvas(page: Page, files: Array<{ name: string; mimeType: string; buffer: Buffer }>): Promise<void> {
  await readCanvasLayout(page);
  await page.locator('#out').drop({ files });
}

export async function openOutputTab(page: Page) {
  await clickCanvasControl(page, 'Settings.Tab.Output');
  await expect.poll(async () => (await readCanvasLayout(page)).controls.some(
    control => control.id === 'Settings.EmitBom' && control.visible,
  )).toBe(true);
}
