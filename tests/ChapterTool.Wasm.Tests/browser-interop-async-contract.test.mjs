import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import test from "node:test";
import {
  getFontBytes,
  getReleaseFontDescriptors,
  copyBytes,
  readFileBytes,
  releaseFile,
  setBrowserReady,
  setShortcutGestures,
} from "../../src/ChapterTool.Wasm/wwwroot/js/browser-interop.mjs";
import { fileFromDrop } from "../../src/ChapterTool.Wasm/wwwroot/js/browser-file-access.mjs";

test("Task-backed startup bridge exports return promises and apply their effects", async () => {
  const previousDocument = globalThis.document;
  const previousFetch = globalThis.fetch;
  const previousLocation = globalThis.location;
  const attributes = new Map();
  const loadingSurface = { removed: false, remove() { this.removed = true; } };
  const root = {
    dataset: {},
    querySelector: (selector) => selector === ".browser-startup" ? loadingSurface : null,
    setAttribute: (name, value) => attributes.set(name, value),
  };
  let shortcutListener;
  let shortcutCapture;
  const descriptors = [
    font("latin-ui", "Noto Sans", "ttf"),
    font("monospace-ui-editor", "Iosevka", "ttf"),
    font("content-fallback-zh-CN", "Noto Sans CJK SC", "otf"),
    font("content-fallback-ja-JP", "Noto Sans CJK JP", "otf"),
  ];
  const fontPayload = Uint8Array.from([0, 255, 1, 128]);
  descriptors[0].sha256 = hash(fontPayload);
  descriptors[0].byteLength = fontPayload.byteLength;
  descriptors[0].url = `fonts/NotoSans-Regular.${descriptors[0].sha256}.ttf`;
  const manifestBytes = new TextEncoder().encode(JSON.stringify({ schemaVersion: 1, fonts: descriptors }));
  const manifestHash = hash(manifestBytes);
  const manifestPath = `fonts/manifest.${manifestHash}.json`;
  const manifestUrl = `https://example.test/ChapterTool/${manifestPath}`;
  const fontUrl = `https://example.test/ChapterTool/${descriptors[0].url}`;
  const documentObject = {
    baseURI: "https://example.test/ChapterTool/",
    querySelector(selector) {
      return selector === 'meta[name="chaptertool-font-manifest"]' ? { content: manifestPath } : null;
    },
    getElementById(id) {
      return id === "out" ? root : null;
    },
    addEventListener(type, listener, capture) {
      assert.equal(type, "keydown");
      shortcutListener = listener;
      shortcutCapture = capture;
    },
  };

  try {
    globalThis.document = documentObject;
    globalThis.location = { href: documentObject.baseURI };
    assert.ok(globalThis.crypto?.subtle);
    const requests = [];
    globalThis.fetch = async (url, options) => {
      requests.push([url, options]);
      if (url === manifestUrl) return new Response(manifestBytes.slice());
      if (url === fontUrl) return new Response(fontPayload.slice());
      return new Response("missing", { status: 404 });
    };

    const busy = setBrowserReady(false);
    assert.ok(busy instanceof Promise);
    await busy;
    assert.equal(attributes.get("aria-busy"), "true");

    const ready = setBrowserReady(true);
    assert.ok(ready instanceof Promise);
    await ready;
    assert.equal(attributes.get("aria-busy"), "false");
    assert.equal(root.dataset.appReady, "true");
    assert.equal(loadingSurface.removed, true);

    const shortcuts = setShortcutGestures(["Ctrl+S"]);
    assert.ok(shortcuts instanceof Promise);
    await shortcuts;
    assert.equal(shortcutCapture, true);
    assert.equal(typeof shortcutListener, "function");
    let prevented = false;
    shortcutListener({
      key: "s",
      ctrlKey: true,
      altKey: false,
      metaKey: false,
      shiftKey: false,
      target: null,
      preventDefault() { prevented = true; },
    });
    assert.equal(prevented, true);

    const fontDescriptors = getReleaseFontDescriptors();
    assert.ok(fontDescriptors instanceof Promise);
    const loadedDescriptors = JSON.parse(await fontDescriptors);
    assert.deepEqual(loadedDescriptors.map(({ role }) => role), descriptors.map(({ role }) => role));
    assert.equal(requests.length, 1);
    assert.equal(requests[0][0], `https://example.test/ChapterTool/${manifestPath}`);

    const selected = fileFromDrop({
      dataTransfer: { files: { item: () => ({
        name: "chapters.txt",
        size: fontPayload.byteLength,
        async arrayBuffer() { return fontPayload.buffer.slice(0); },
      }) } },
    });
    const fileResult = readFileBytes(selected.id, fontPayload.byteLength);
    assert.ok(fileResult instanceof Promise);
    const fileBytes = await fileResult;
    assert.ok(fileBytes instanceof Uint8Array);
    const fileBytesCopy = copyBytes(fileBytes);
    assert.deepEqual([...fileBytesCopy], [...fontPayload]);
    assert.notEqual(fileBytesCopy.buffer, fileBytes.buffer);
    await releaseFile(selected.id);

    const fontResult = getFontBytes(manifestUrl, descriptors[0].url);
    assert.ok(fontResult instanceof Promise);
    const loadedBytes = await fontResult;
    assert.ok(loadedBytes instanceof Uint8Array);
    const loadedBytesCopy = copyBytes(loadedBytes);
    assert.deepEqual([...loadedBytesCopy], [...fontPayload]);
    assert.notEqual(loadedBytesCopy.buffer, loadedBytes.buffer);
    assert.equal(requests.filter(([url]) => url === manifestUrl).length, 2);
    assert.equal(requests.filter(([url]) => url === fontUrl).length, 1);
  } finally {
    if (previousDocument === undefined) delete globalThis.document;
    else globalThis.document = previousDocument;
    if (previousFetch === undefined) delete globalThis.fetch;
    else globalThis.fetch = previousFetch;
    if (previousLocation === undefined) delete globalThis.location;
    else globalThis.location = previousLocation;
  }
});

function font(role, family, format) {
  const bytes = new TextEncoder().encode(`${role}-font`);
  const sha256 = hash(bytes);
  return {
    role,
    family,
    style: "Regular",
    weight: 400,
    format,
    url: `fonts/${family.replaceAll(" ", "")}.${sha256}.${format}`,
    byteLength: bytes.byteLength,
    sha256,
  };
}

function hash(bytes) {
  return createHash("sha256").update(bytes).digest("hex");
}
