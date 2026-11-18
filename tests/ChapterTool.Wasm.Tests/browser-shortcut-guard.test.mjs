import assert from 'node:assert/strict';
import test from 'node:test';
import { shouldPreventBrowserDefault } from '../../src/ChapterTool.Wasm/wwwroot/js/browser-shortcut-guard.mjs';

test('browser shortcut guard prevents active app gestures, including unmodified aliases', () => {
  const active = new Set(['Ctrl+S', 'Meta+S', 'F5', 'Ctrl+Shift+Z']);
  assert.equal(shouldPreventBrowserDefault(key('s', { ctrlKey: true }), active), true);
  assert.equal(shouldPreventBrowserDefault(key('s', { metaKey: true }), active), true);
  assert.equal(shouldPreventBrowserDefault(key('F5'), active), true);
  assert.equal(shouldPreventBrowserDefault(key('z', { ctrlKey: true, shiftKey: true }), active), true);
  assert.equal(shouldPreventBrowserDefault(key('r', { ctrlKey: true }), active), false);
});

test('browser shortcut guard leaves field editing shortcuts and ordinary text input alone', () => {
  const active = new Set(['Ctrl+Z', 'Ctrl+Y', 'Meta+Z', 'Ctrl+S']);
  const input = documentInput();
  assert.equal(shouldPreventBrowserDefault(key('z', { ctrlKey: true }, input), active), false);
  assert.equal(shouldPreventBrowserDefault(key('s', { ctrlKey: true }, input), active), false);
  assert.equal(shouldPreventBrowserDefault(key('a', {}, input), active), false);
});

function key(keyValue, modifiers = {}, target = null) {
  return {
    key: keyValue,
    target,
    ctrlKey: modifiers.ctrlKey ?? false,
    altKey: modifiers.altKey ?? false,
    metaKey: modifiers.metaKey ?? false,
    shiftKey: modifiers.shiftKey ?? false,
  };
}

function documentInput() {
  if (typeof document !== 'undefined') return document.createElement('input');
  return { tagName: 'INPUT', style: {}, getAttribute: () => null };
}
