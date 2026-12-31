import * as browserFiles from "./browser-file-access.mjs";
import * as browserSettings from "./browser-settings.mjs";
import * as browserClipboard from "./browser-clipboard.mjs";
import * as browserLogs from "./browser-log-export.mjs";
import * as pageClose from "./browser-page-close-warning.mjs";
import * as browserFonts from "./browser-font-cache.mjs";
import * as browserShortcuts from "./browser-shortcut-guard.mjs";

export async function pickFileJson(accept) {
  const file = await browserFiles.pickFile(accept);
  return file === null ? null : JSON.stringify(file);
}

export async function readFileBytes(id, maxBytes) {
  return await browserFiles.readFileBytes(id, maxBytes);
}

export async function releaseFile(id) {
  browserFiles.releaseFile(id);
}

export async function releaseAllFiles() {
  browserFiles.releaseAllFiles();
}

export function getBrowserLanguage() {
  return navigator.language;
}

export function setDocumentLanguage(language) {
  document.documentElement.lang = language;
}

export async function readSettings(key) {
  return browserSettings.readSettings(key);
}

export async function writeSettings(key, value) {
  browserSettings.writeSettings(key, value);
}

export function readClipboardText() {
  return browserClipboard.readText();
}

export function writeClipboardText(value) {
  return browserClipboard.writeText(value);
}

export async function downloadBytes(fileName, bytes) {
  const blob = new Blob([Uint8Array.from(bytes)], { type: "text/plain" });
  downloadBlob(fileName, blob);
}

export async function downloadLog(fileName, bytes, mediaType) {
  browserLogs.downloadLog(fileName, Uint8Array.from(bytes), mediaType);
}

export async function setPageDirty(dirty) {
  pageClose.setDirty(dirty);
}

export async function setBrowserReady(ready) {
  const root = document.getElementById("out");
  if (!root) return;
  root.setAttribute("aria-busy", ready ? "false" : "true");
  if (ready) root.dataset.appReady = "true";
  else delete root.dataset.appReady;
  if (ready) root.querySelector(".browser-startup")?.remove();
}

export async function recordRequiredFontMetrics(byteLoadMs, typefaceDecodeMs, registrationMs, byteCount, faceCount) {
  globalThis.__chapterToolRequiredFontMetrics = {
    startedAtMs: globalThis.__chapterToolRequiredFontLoadStartedAt ?? null,
    readyAtMs: performance.now(),
    byteLoadMs,
    typefaceDecodeMs,
    registrationMs,
    byteCount,
    faceCount,
  };
}

export async function setShortcutGestures(gestures) {
  browserShortcuts.setGestures(gestures);
}

export async function getReleaseManifestUrl() {
  return browserFonts.getReleaseManifestUrl();
}

export async function getReleaseFontDescriptors() {
  return browserFonts.getReleaseFontDescriptors();
}

export async function getFontBytes(manifestUrl, fontUrl) {
  return await browserFonts.getFontBytes(manifestUrl, fontUrl);
}

export function copyBytes(bytes) {
  return bytes.slice();
}

function downloadBlob(fileName, blob) {
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = fileName || "chapters.txt";
  anchor.click();
  URL.revokeObjectURL(url);
}
