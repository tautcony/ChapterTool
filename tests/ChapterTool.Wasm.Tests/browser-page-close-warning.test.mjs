import assert from "node:assert/strict";
import test from "node:test";
import { setDirty } from "../../src/ChapterTool.Wasm/wwwroot/js/browser-page-close-warning.mjs";

test("only dirty sessions register beforeunload and clean sessions remove it", () => {
  const handlers = new Map();
  globalThis.window = {
    addEventListener: (type, handler) => handlers.set(type, handler),
    removeEventListener: (type, handler) => {
      if (handlers.get(type) === handler) handlers.delete(type);
    },
  };

  setDirty(false);
  assert.equal(handlers.has("beforeunload"), false);
  setDirty(true);
  setDirty(true);
  assert.equal(handlers.size, 1);

  let prevented = false;
  const event = { preventDefault: () => { prevented = true; }, returnValue: undefined };
  handlers.get("beforeunload")(event);
  assert.equal(prevented, true);
  assert.equal(event.returnValue, "");

  setDirty(false);
  assert.equal(handlers.has("beforeunload"), false);
});
