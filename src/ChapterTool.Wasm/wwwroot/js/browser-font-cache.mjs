const FONT_CACHE_NAME = "chaptertool-browser-fonts";
const APPROVED_FONT_ROLES = new Set([
  "latin-ui",
  "monospace-ui-editor",
  "content-fallback-zh-CN",
  "content-fallback-ja-JP",
]);

function toHex(bytes) {
  return [...bytes].map((value) => value.toString(16).padStart(2, "0")).join("");
}

export function resolveReleaseManifestUrl(documentObject = globalThis.document) {
  const entry = documentObject?.querySelector('meta[name="chaptertool-font-manifest"]');
  const value = entry?.content?.trim();
  if (!value || !/^fonts\/manifest\.[a-f0-9]{64}\.json$/i.test(value)) {
    throw new Error("The active page does not identify a valid release-bound font manifest.");
  }

  const baseUrl = new URL(documentObject.baseURI);
  const manifestUrl = new URL(value, baseUrl);
  if (manifestUrl.origin !== baseUrl.origin) {
    throw new Error("The release font manifest must be same-origin.");
  }
  return manifestUrl.href;
}

export function createFontByteLoader({
  cacheStorage = globalThis.caches,
  fetcher = (...args) => globalThis.fetch(...args),
  cryptoProvider = globalThis.crypto,
  responseFactory = (body, init) => new Response(body, init),
  locationHref = globalThis.location?.href,
} = {}) {
  const inFlight = new Map();

  async function sha256(bytes) {
    if (!cryptoProvider?.subtle) throw new Error("Web Crypto is unavailable for font verification.");
    return toHex(new Uint8Array(await cryptoProvider.subtle.digest("SHA-256", bytes)));
  }

  async function readManifest(manifestUrl) {
    const match = /\/manifest\.([a-f0-9]{64})\.json$/i.exec(manifestUrl.pathname);
    if (!match || manifestUrl.search || manifestUrl.hash) {
      throw new Error("The font manifest URL must include its content hash.");
    }

    const response = await fetcher(manifestUrl.href, { cache: "no-store", credentials: "same-origin" });
    if (!response.ok) throw new Error(`The font manifest request failed with ${response.status}.`);

    const bytes = new Uint8Array(await response.arrayBuffer());
    if (await sha256(bytes) !== match[1].toLowerCase()) {
      throw new Error("The font manifest does not match its content-hash URL.");
    }

    const manifest = JSON.parse(new TextDecoder().decode(bytes));
    if (manifest?.schemaVersion !== 1 || !Array.isArray(manifest.fonts)) {
      throw new Error("The browser font manifest has an unsupported schema.");
    }
    return manifest;
  }

  async function loadFont(manifestUrl, requestedFontUrl) {
    const appRoot = new URL("../", manifestUrl);
    const fontUrl = new URL(requestedFontUrl, appRoot);
    if (fontUrl.origin !== manifestUrl.origin || fontUrl.search || fontUrl.hash) {
      throw new Error("A browser font URL must be a same-origin path without query or fragment.");
    }

    const manifest = await readManifest(manifestUrl);
    const descriptor = manifest.fonts.find((font) => {
      if (!font || !APPROVED_FONT_ROLES.has(font.role) || !["ttf", "otf"].includes(font.format)) return false;
      if (typeof font.url !== "string"
          || !/^fonts\/[A-Za-z0-9_-]+\.[a-f0-9]{64}\.(?:ttf|otf)$/i.test(font.url)
          || !font.url.endsWith(`.${font.sha256}.${font.format}`)) return false;
      if (!Number.isSafeInteger(font.byteLength) || font.byteLength <= 0) return false;
      if (!/^[a-f0-9]{64}$/i.test(font.sha256 ?? "")) return false;
      const resolved = new URL(font.url, appRoot);
      return resolved.origin === fontUrl.origin && resolved.href === fontUrl.href;
    });
    if (!descriptor) throw new Error("The requested URL is not an approved font in this release manifest.");

    const cacheKey = fontUrl.href;
    let cache = null;
    if (cacheStorage) {
      try {
        cache = await cacheStorage.open(FONT_CACHE_NAME);
      } catch {
        cache = null;
      }
    }

    if (cache) {
      let cached;
      try {
        cached = await cache.match(cacheKey);
      } catch {
        // A blocked cache read falls through to the network source.
      }

      if (cached) {
        try {
          const cachedBytes = new Uint8Array(await cached.arrayBuffer());
          if (cachedBytes.byteLength === descriptor.byteLength
              && await sha256(cachedBytes) === descriptor.sha256.toLowerCase()) {
            return cachedBytes;
          }
        } catch {
          // A corrupt cached response falls through to the network source.
        }

        try {
          await cache.delete(cacheKey);
        } catch {
          // Cache cleanup is best effort and does not block the declared network source.
        }
      }
    }

    const response = await fetcher(fontUrl.href, { credentials: "same-origin" });
    if (!response.ok) throw new Error(`The font request failed with ${response.status}.`);
    const bytes = new Uint8Array(await response.arrayBuffer());
    if (bytes.byteLength !== descriptor.byteLength || await sha256(bytes) !== descriptor.sha256.toLowerCase()) {
      throw new Error("The downloaded font does not match its release manifest.");
    }

    if (cache) {
      try {
        const contentType = descriptor.format === "otf" ? "font/otf" : "font/ttf";
        await cache.put(cacheKey, responseFactory(bytes.slice(), { headers: { "content-type": contentType } }));
      } catch {
        // Quota and storage-policy failures do not block the network font bytes.
      }
    }

    return bytes;
  }

  return {
    getFontBytes(manifestUrl, requestedFontUrl) {
      const base = locationHref ?? globalThis.location?.href;
      if (!base) return Promise.reject(new Error("A browser base URL is required to resolve font assets."));
      const manifest = new URL(manifestUrl, base);
      if (manifest.origin !== new URL(base).origin) {
        return Promise.reject(new Error("The release font manifest must be same-origin."));
      }
      const font = new URL(requestedFontUrl, new URL("../", manifest));
      const key = `${manifest.href}\n${font.href}`;
      const pending = inFlight.get(key);
      if (pending) return pending.then((bytes) => bytes.slice());

      const request = loadFont(manifest, font.href);
      inFlight.set(key, request);
      return request.then((bytes) => bytes.slice()).finally(() => inFlight.delete(key));
    },
  };
}

const browserLoader = createFontByteLoader();

export function getReleaseManifestUrl() {
  return resolveReleaseManifestUrl();
}

export async function getReleaseFontDescriptors() {
  globalThis.__chapterToolRequiredFontLoadStartedAt = performance.now();
  const manifestUrl = new URL(resolveReleaseManifestUrl());
  const hashMatch = /\/manifest\.([a-f0-9]{64})\.json$/i.exec(manifestUrl.pathname);
  if (!hashMatch || manifestUrl.search || manifestUrl.hash) {
    throw new Error("The font manifest URL must include its content hash.");
  }
  const response = await fetch(manifestUrl.href, { cache: "no-store", credentials: "same-origin" });
  if (!response.ok) throw new Error(`The font manifest request failed with ${response.status}.`);
  const manifestBytes = new Uint8Array(await response.arrayBuffer());
  const manifestHash = toHex(new Uint8Array(await crypto.subtle.digest("SHA-256", manifestBytes)));
  if (manifestHash !== hashMatch[1].toLowerCase()) {
    throw new Error("The font manifest does not match its content-hash URL.");
  }
  const manifest = JSON.parse(new TextDecoder().decode(manifestBytes));
  if (manifest?.schemaVersion !== 1 || !Array.isArray(manifest.fonts)) {
    throw new Error("The browser font manifest has an unsupported schema.");
  }
  const byRole = new Map();
  const expected = new Map([
    ["latin-ui", ["Noto Sans", "ttf"]],
    ["monospace-ui-editor", ["Iosevka", "ttf"]],
    ["content-fallback-zh-CN", ["Noto Sans CJK SC", "otf"]],
    ["content-fallback-ja-JP", ["Noto Sans CJK JP", "otf"]],
  ]);

  for (const font of manifest.fonts) {
    const approved = expected.get(font?.role);
    if (!approved
        || byRole.has(font.role)
        || font.family !== approved[0]
        || font.style !== "Regular"
        || font.weight !== 400
        || font.format !== approved[1]
        || typeof font.url !== "string"
        || !/^fonts\/[A-Za-z0-9_-]+\.[a-f0-9]{64}\.(?:ttf|otf)$/i.test(font.url)
        || !/^[a-f0-9]{64}$/i.test(font.sha256 ?? "")
        || !font.url.endsWith(`.${font.sha256}.${font.format}`)
        || !Number.isSafeInteger(font.byteLength)
        || font.byteLength <= 0) {
      throw new Error("The release font manifest contains an invalid or unsupported font descriptor.");
    }
    byRole.set(font.role, font);
  }

  if (byRole.size !== expected.size) {
    throw new Error("The release font manifest does not contain the complete supported font set.");
  }
  return JSON.stringify([...expected.keys()].map((role) => byRole.get(role)));
}

export function getFontBytes(manifestUrl, fontUrl) {
  return browserLoader.getFontBytes(manifestUrl, fontUrl);
}
