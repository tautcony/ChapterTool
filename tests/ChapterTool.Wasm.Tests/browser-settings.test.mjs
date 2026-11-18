import assert from "node:assert/strict";
import test from "node:test";
import { readSettings, writeSettings } from "../../src/ChapterTool.Wasm/wwwroot/js/browser-settings.mjs";

test("browser settings use the caller's local storage key and value", () => {
  const values = new Map();
  globalThis.window = { localStorage: {
    getItem: (key) => values.get(key) ?? null,
    setItem: (key, value) => values.set(key, value),
  } };

  assert.equal(readSettings("chaptertool.wasm.settings"), null);
  writeSettings("chaptertool.wasm.settings", "{\"schemaVersion\":1}");
  assert.equal(readSettings("chaptertool.wasm.settings"), "{\"schemaVersion\":1}");
});

test("browser storage exceptions remain visible to the .NET adapter", () => {
  globalThis.window = { localStorage: {
    getItem: () => { throw new DOMException("blocked", "SecurityError"); },
    setItem: () => { throw new DOMException("quota", "QuotaExceededError"); },
  } };

  assert.throws(() => readSettings("key"), { name: "SecurityError" });
  assert.throws(() => writeSettings("key", "value"), { name: "QuotaExceededError" });
});
