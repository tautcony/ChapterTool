import assert from 'node:assert/strict';
import test from 'node:test';
import { findVisibleControlByName, parseLayoutSnapshot } from '../../src/ChapterTool.Wasm/wwwroot/js/browser-layout-observer.mjs';

test('layout snapshots expose the camel-cased canvas and controls contract', () => {
  const snapshot = parseLayoutSnapshot(JSON.stringify({
    canvas: { width: 1280, height: 800 },
    controls: [{ id: 'SettingsWindow', visible: true }],
  }), 2);

  assert.deepEqual(snapshot, {
    canvas: { width: 1280, height: 800, dpr: 2 },
    controls: [{ id: 'SettingsWindow', visible: true }],
  });
});

test('layout snapshots reject Pascal-cased members', () => {
  assert.throws(
    () => parseLayoutSnapshot(JSON.stringify({ Canvas: { Width: 1280, Height: 800 }, Controls: [] })),
    { name: 'TypeError', message: 'The browser layout snapshot has an invalid shape.' },
  );
});

test('visible popup menu items keep narrow-canvas-relative bounds in the observer contract', () => {
  const menu = {
    id: 'ChapterGrid.ContextMenu',
    name: null,
    type: 'ContextMenu',
    visible: true,
    bounds: { x: 168, y: 360, width: 160, height: 168 },
    clipBounds: { x: 168, y: 360, width: 152, height: 168 },
  };
  const popupControl = {
    id: '',
    name: 'Expression editor',
    type: 'MenuItem',
    visible: true,
    bounds: { x: 176, y: 408, width: 144, height: 28 },
    clipBounds: { x: 176, y: 408, width: 144, height: 28 },
  };
  const snapshot = parseLayoutSnapshot(JSON.stringify({
    canvas: { width: 320, height: 640 },
    controls: [menu, popupControl],
  }));

  const contextMenu = snapshot.controls.find(control => control.id === menu.id);
  assert.ok(contextMenu?.visible);
  assert.deepEqual(contextMenu.bounds, menu.bounds);
  const expressionItem = findVisibleControlByName(snapshot, 'Expression editor');
  assert.equal(expressionItem, snapshot.controls[1]);
  assert.deepEqual(expressionItem?.bounds, popupControl.bounds);
  assert.deepEqual(expressionItem?.clipBounds, popupControl.clipBounds);
  assert.ok(expressionItem && expressionItem.bounds && contextMenu.bounds);
  assert.ok(expressionItem.bounds.x >= contextMenu.bounds.x);
  assert.ok(expressionItem.bounds.y >= contextMenu.bounds.y);
  assert.ok(expressionItem.bounds.x + expressionItem.bounds.width <= contextMenu.bounds.x + contextMenu.bounds.width);
  assert.ok(expressionItem.bounds.y + expressionItem.bounds.height <= contextMenu.bounds.y + contextMenu.bounds.height);
  assert.equal(findVisibleControlByName(snapshot, 'Undo'), undefined);
});

test('controls hidden by an ancestor are not exposed as visible controls', () => {
  const snapshot = parseLayoutSnapshot(JSON.stringify({
    canvas: { width: 1280, height: 800 },
    controls: [{ id: 'ChapterCell.Number.old', name: '1', visible: false, bounds: { x: 16, y: 143, width: 87, height: 18 }, clipBounds: null }],
  }));

  assert.equal(findVisibleControlByName(snapshot, '1'), undefined);
  assert.equal(snapshot.controls[0]?.clipBounds, null);
});
