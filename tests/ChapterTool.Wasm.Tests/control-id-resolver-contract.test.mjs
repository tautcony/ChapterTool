import assert from 'node:assert/strict';
import test from 'node:test';
import { resolveCanvasControlId } from '../ChapterTool.Wasm.E2E/support/control-id-resolver.mjs';

test('ordinal grid cell requests retain the stable ChapterId suffix for the requested visible row', () => {
  const layout = {
    controls: [
      { id: 'ChapterCell.Number.ChapterId { Value = first }', name: '1', visible: true },
      { id: 'ChapterCell.Number.ChapterId { Value = second }', name: '2', visible: true },
    ],
  };

  assert.equal(resolveCanvasControlId(layout, 'ChapterCell.Time.2'), 'ChapterCell.Time.ChapterId { Value = second }');
  assert.equal(resolveCanvasControlId(layout, 'ChapterCell.Frames.2'), 'ChapterCell.Frames.ChapterId { Value = second }');
  assert.equal(resolveCanvasControlId(layout, 'SaveButton'), 'SaveButton');
});

test('ordinal grid cell requests reject rows that are absent, hidden, or offscreen', () => {
  const layout = {
    controls: [{ id: 'ChapterCell.Number.ChapterId { Value = second }', name: '2', visible: false }],
  };

  assert.equal(resolveCanvasControlId(layout, 'ChapterCell.Time.2'), null);
  assert.equal(resolveCanvasControlId({ controls: [] }, 'ChapterCell.Frames.2'), null);
});
