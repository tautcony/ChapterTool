import assert from "node:assert/strict";
import { createHash, webcrypto } from "node:crypto";
import test from "node:test";
import {
  createFontByteLoader,
  resolveReleaseManifestUrl,
} from "../../src/ChapterTool.Wasm/wwwroot/js/browser-font-cache.mjs";

const encoder = new TextEncoder();
const fontBytes = encoder.encode("approved-font-bytes");
const fontSha256 = hash(fontBytes);
const fontPath = `fonts/NotoSans-Regular.${fontSha256}.ttf`;
const manifestBody = encoder.encode(JSON.stringify({
  schemaVersion: 1,
  fonts: [{
    role: "latin-ui",
    family: "Noto Sans",
    style: "Regular",
    weight: 400,
    format: "ttf",
    url: fontPath,
    byteLength: fontBytes.length,
    sha256: fontSha256,
    licenses: [],
  }],
}));
const manifestUrl = `https://example.test/app/fonts/manifest.${hash(manifestBody)}.json`;
const fontUrl = `https://example.test/app/${fontPath}`;

function hash(bytes) {
  return createHash("sha256").update(bytes).digest("hex");
}

class MemoryCache {
  entries = new Map();
  failRead = false;
  failWrite = null;
  deletedKeys = [];

  async match(key) {
    if (this.failRead) throw new DOMException("blocked", "SecurityError");
    return this.entries.get(key)?.clone();
  }

  async put(key, response) {
    if (this.failWrite) throw this.failWrite;
    this.entries.set(key, response.clone());
  }

  async delete(key) {
    this.deletedKeys.push(key);
    return this.entries.delete(key);
  }
}

class MemoryCacheStorage {
  cache = new MemoryCache();
  openedNames = [];
  failOpen = false;

  async open(name) {
    this.openedNames.push(name);
    if (this.failOpen) throw new DOMException("blocked", "SecurityError");
    return this.cache;
  }
}

function fixture({ cacheStorage = new MemoryCacheStorage(), fetcher } = {}) {
  const requests = [];
  const requestOptions = [];
  const network = fetcher ?? (async (url) => {
    if (url === manifestUrl) return new Response(manifestBody.slice());
    if (url === fontUrl) return new Response(fontBytes.slice());
    return new Response("missing", { status: 404 });
  });
  const loader = createFontByteLoader({
    cacheStorage,
    fetcher: async (...args) => {
      if (!fetcher) requests.push(args[0]);
      requestOptions.push(args[1]);
      return network(...args);
    },
    cryptoProvider: webcrypto,
    locationHref: "https://example.test/app/",
  });
  return { cacheStorage, loader, requests, requestOptions };
}

test("release metadata resolves the content-hashed manifest under the /ChapterTool/ base path", () => {
  const value = `fonts/manifest.${"a".repeat(64)}.json`;
  const documentObject = {
    baseURI: "https://example.test/ChapterTool/",
    querySelector: () => ({ content: value }),
  };

  assert.equal(
    resolveReleaseManifestUrl(documentObject),
    `https://example.test/ChapterTool/${value}`,
  );
});

test("missing or invalid release metadata is rejected", () => {
  assert.throws(
    () => resolveReleaseManifestUrl({ baseURI: "https://example.test/ChapterTool/", querySelector: () => null }),
    /does not identify a valid release-bound font manifest/,
  );
  assert.throws(
    () => resolveReleaseManifestUrl({
      baseURI: "https://example.test/ChapterTool/",
      querySelector: () => ({ content: "../latest.json" }),
    }),
    /does not identify a valid release-bound font manifest/,
  );
});

test("cache miss stores an approved font and the next read hits by font URL", async () => {
  const { cacheStorage, loader, requests, requestOptions } = fixture();

  assert.deepEqual(await loader.getFontBytes(manifestUrl, fontUrl), fontBytes);
  const cachedBytes = await loader.getFontBytes(manifestUrl, fontUrl);
  assert.ok(cachedBytes instanceof Uint8Array);
  assert.deepEqual(cachedBytes, fontBytes);

  assert.equal(requests.filter((url) => url === fontUrl).length, 1);
  assert.deepEqual(requestOptions.find((options, index) => requests[index] === fontUrl), { credentials: "same-origin" });
  assert.equal(cacheStorage.openedNames[0], "chaptertool-browser-fonts");
  assert.deepEqual([...cacheStorage.cache.entries.keys()], [fontUrl]);
  assert.equal(cacheStorage.cache.entries.has(manifestUrl), false);
  assert.equal(cacheStorage.openedNames.some((name) => /app[-_]?version/i.test(name)), false);
  assert.equal(cacheStorage.cache.entries.get(fontUrl).headers.get("content-type"), "font/ttf");
});

test("declared CJK OpenType fonts use the font/otf cache representation", async () => {
  const otfBytes = encoder.encode("approved-cjk-open-type-bytes");
  const otfHash = hash(otfBytes);
  const otfPath = `fonts/NotoSansCJKsc-Regular.${otfHash}.otf`;
  const otfManifestBody = encoder.encode(JSON.stringify({
    schemaVersion: 1,
    fonts: [{
      role: "content-fallback-zh-CN",
      family: "Noto Sans CJK SC",
      style: "Regular",
      weight: 400,
      format: "otf",
      url: otfPath,
      byteLength: otfBytes.length,
      sha256: otfHash,
      licenses: [],
    }],
  }));
  const otfManifestUrl = `https://example.test/app/fonts/manifest.${hash(otfManifestBody)}.json`;
  const otfUrl = `https://example.test/app/${otfPath}`;
  const cacheStorage = new MemoryCacheStorage();
  const loader = createFontByteLoader({
    cacheStorage,
    fetcher: async (url) => {
      if (url === otfManifestUrl) return new Response(otfManifestBody.slice());
      if (url === otfUrl) return new Response(otfBytes.slice());
      return new Response("missing", { status: 404 });
    },
    cryptoProvider: webcrypto,
    locationHref: "https://example.test/app/",
  });

  assert.deepEqual(await loader.getFontBytes(otfManifestUrl, otfUrl), otfBytes);
  assert.equal(cacheStorage.cache.entries.get(otfUrl).headers.get("content-type"), "font/otf");
  assert.deepEqual([...cacheStorage.cache.entries.keys()], [otfUrl]);
});

test("corrupt cache entries are removed and replaced from their declared URL", async () => {
  const cacheStorage = new MemoryCacheStorage();
  cacheStorage.cache.entries.set(fontUrl, new Response("corrupt cached bytes"));
  const { loader, requests } = fixture({ cacheStorage });

  assert.deepEqual(await loader.getFontBytes(manifestUrl, fontUrl), fontBytes);

  assert.deepEqual(cacheStorage.cache.deletedKeys, [fontUrl]);
  assert.equal(requests.filter((url) => url === fontUrl).length, 1);
  assert.deepEqual(new Uint8Array(await cacheStorage.cache.entries.get(fontUrl).arrayBuffer()), fontBytes);
});

test("concurrent requests for one manifest URL share the font network read", async () => {
  let releaseFont;
  let fontRequests = 0;
  const { loader } = fixture({
    fetcher: async (url) => {
      if (url === manifestUrl) return new Response(manifestBody.slice());
      fontRequests++;
      await new Promise((resolve) => { releaseFont = resolve; });
      return new Response(fontBytes.slice());
    },
  });

  const first = loader.getFontBytes(manifestUrl, fontUrl);
  const second = loader.getFontBytes(manifestUrl, fontUrl);
  while (!releaseFont) await new Promise((resolve) => setImmediate(resolve));
  releaseFont();

  assert.deepEqual(await first, fontBytes);
  assert.deepEqual(await second, fontBytes);
  assert.equal(fontRequests, 1);
});

test("denied Cache Storage open falls back to the network", async () => {
  const cacheStorage = new MemoryCacheStorage();
  cacheStorage.failOpen = true;
  const { loader, requests } = fixture({ cacheStorage });

  assert.deepEqual(await loader.getFontBytes(manifestUrl, fontUrl), fontBytes);
  assert.equal(requests.filter((url) => url === fontUrl).length, 1);
});

test("denied cache read falls back to the network", async () => {
  const cacheStorage = new MemoryCacheStorage();
  cacheStorage.failRead = true;
  const { loader, requests } = fixture({ cacheStorage });

  assert.deepEqual(await loader.getFontBytes(manifestUrl, fontUrl), fontBytes);
  assert.equal(requests.filter((url) => url === fontUrl).length, 1);
});

test("denied and quota-failed cache writes still return verified network bytes", async () => {
  for (const error of [
    new DOMException("blocked", "SecurityError"),
    new DOMException("full", "QuotaExceededError"),
  ]) {
    const cacheStorage = new MemoryCacheStorage();
    cacheStorage.cache.failWrite = error;
    const { loader, requests } = fixture({ cacheStorage });

    assert.deepEqual(await loader.getFontBytes(manifestUrl, fontUrl), fontBytes);
    assert.equal(requests.filter((url) => url === fontUrl).length, 1);
  }
});

test("a URL absent from the approved manifest is rejected before cache or font fetch", async () => {
  const cacheStorage = new MemoryCacheStorage();
  const { loader, requests } = fixture({ cacheStorage });

  await assert.rejects(loader.getFontBytes(manifestUrl, "fonts/unlisted.ttf"), /not an approved font/);

  assert.deepEqual(requests, [manifestUrl]);
  assert.deepEqual(cacheStorage.openedNames, []);
});
