import assert from "node:assert/strict";
import test from "node:test";
import { downloadLog } from "../../src/ChapterTool.Wasm/wwwroot/js/browser-log-export.mjs";

test("log export starts a download with the provided name, bytes, and media type", () => {
  const events = [];
  const anchor = {
    click: () => events.push(["click", anchor.download, anchor.href]),
  };
  globalThis.document = { createElement: () => anchor };
  globalThis.URL = {
    createObjectURL: (blob) => {
      events.push(["blob", blob.type]);
      return "blob:log-export";
    },
    revokeObjectURL: (url) => events.push(["revoke", url]),
  };

  downloadLog("chaptertool-export.json", Uint8Array.from([0x7B, 0x7D]), "application/json;charset=utf-8");

  assert.deepEqual(events, [
    ["blob", "application/json;charset=utf-8"],
    ["click", "chaptertool-export.json", "blob:log-export"],
    ["revoke", "blob:log-export"],
  ]);
});
