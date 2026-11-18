import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { execFile as execFileCallback } from "node:child_process";
import { cp, mkdtemp, mkdir, readFile, readdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { basename, dirname, extname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { promisify } from "node:util";
import test from "node:test";
import { resolveReleaseManifestUrl } from "../../src/ChapterTool.Wasm/wwwroot/js/browser-font-cache.mjs";

const execFile = promisify(execFileCallback);
const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const prepareScript = join(repoRoot, "scripts/ci/prepare-browser-fonts.mjs");
const sourceRoot = join(repoRoot, "src/ChapterTool.Wasm/Assets/Fonts/Approved");
const approvedFonts = [
  { role: "latin-ui", file: "NotoSans-Regular.ttf", family: "Noto Sans", format: "ttf" },
  { role: "monospace-ui-editor", file: "Iosevka-Regular.ttf", family: "Iosevka", format: "ttf" },
  { role: "content-fallback-zh-CN", file: "NotoSansCJKsc-Regular.otf", family: "Noto Sans CJK SC", format: "otf" },
  { role: "content-fallback-ja-JP", file: "NotoSansCJKjp-Regular.otf", family: "Noto Sans CJK JP", format: "otf" },
];

function sha256(bytes) {
  return createHash("sha256").update(bytes).digest("hex");
}

async function createPublishRoot(root, name = "release") {
  const publishRoot = join(root, name, "wwwroot");
  await mkdir(publishRoot, { recursive: true });
  const html = [
    "<!doctype html>",
    '<html><head><base href="./" />',
    '<meta name="chaptertool-font-manifest" content="" />',
    "</head><body></body></html>",
  ].join("\n");
  await writeFile(join(publishRoot, "index.html"), html);
  return publishRoot;
}

async function prepare(publishRoot, retainedRoot, fontSourceRoot) {
  const env = { ...process.env, CHAPTERTOOL_FONT_PUBLISH_ROOT: publishRoot };
  if (retainedRoot) env.CHAPTERTOOL_RETAINED_FONT_WWWROOT = retainedRoot;
  else delete env.CHAPTERTOOL_RETAINED_FONT_WWWROOT;
  if (fontSourceRoot) env.CHAPTERTOOL_FONT_SOURCE_ROOT = fontSourceRoot;
  else delete env.CHAPTERTOOL_FONT_SOURCE_ROOT;
  await execFile(process.execPath, [prepareScript], { cwd: repoRoot, env });
}

async function readPreparedManifest(publishRoot) {
  const html = await readFile(join(publishRoot, "index.html"), "utf8");
  const matches = [...html.matchAll(/<meta\s+name="chaptertool-font-manifest"\s+content="([^"]+)"\s*\/?\s*>/gi)];
  assert.equal(matches.length, 1, "The prepared page must contain one release-bound manifest value.");
  const manifestPath = matches[0][1];
  const url = resolveReleaseManifestUrl({
    baseURI: "https://example.test/ChapterTool/",
    querySelector: () => ({ content: manifestPath }),
  });
  assert.match(url, /^https:\/\/example\.test\/ChapterTool\/fonts\/manifest\.[a-f0-9]{64}\.json$/);
  const manifestBytes = await readFile(join(publishRoot, manifestPath));
  const hash = sha256(manifestBytes);
  assert.equal(basename(manifestPath), `manifest.${hash}.json`);
  return { html, manifestBytes, manifestPath, manifest: JSON.parse(manifestBytes.toString("utf8")) };
}

test("preparation is deterministic, records verified font/license metadata, and binds the /ChapterTool/ release", async (t) => {
  const temporary = await mkdtemp(join(tmpdir(), "chaptertool-font-prepare-"));
  t.after(() => rm(temporary, { recursive: true, force: true }));
  const firstRoot = await createPublishRoot(temporary, "first");
  const secondRoot = await createPublishRoot(temporary, "second");

  await prepare(firstRoot);
  await prepare(secondRoot);
  const first = await readPreparedManifest(firstRoot);
  const second = await readPreparedManifest(secondRoot);

  assert.equal(first.manifest.schemaVersion, 1);
  assert.deepEqual(first.manifestBytes, second.manifestBytes);
  assert.equal(first.manifest.fonts.length, approvedFonts.length);
  for (const expected of approvedFonts) {
    const descriptor = first.manifest.fonts.find((font) => font.role === expected.role);
    assert.ok(descriptor, `Missing manifest role ${expected.role}.`);
    const sourceBytes = await readFile(join(sourceRoot, expected.file));
    const contentHash = sha256(sourceBytes);
    const publishedFontPath = join(firstRoot, descriptor.url);

    assert.equal(descriptor.family, expected.family);
    assert.equal(descriptor.style, "Regular");
    assert.equal(descriptor.weight, 400);
    assert.equal(descriptor.format, expected.format);
    assert.equal(descriptor.byteLength, sourceBytes.length);
    assert.equal(descriptor.sha256, contentHash);
    assert.match(descriptor.url, new RegExp(`^fonts/.+\\.${contentHash}\\.${expected.format}$`));
    assert.doesNotMatch(descriptor.url, /(?:version|latest|\?)/i);
    assert.deepEqual(await readFile(publishedFontPath), sourceBytes);
    assert.ok(descriptor.licenses.length > 0);
    for (const license of descriptor.licenses) {
      assert.equal(license.id, "OFL-1.1");
      assert.deepEqual(
        await readFile(join(firstRoot, license.file)),
        await readFile(join(sourceRoot, basename(license.file))),
      );
    }
  }

  await prepare(firstRoot);
  const repeated = await readPreparedManifest(firstRoot);
  assert.deepEqual(repeated.manifestBytes, first.manifestBytes);
  assert.equal(repeated.html, first.html, "A repeated preparation must replace the meta value without duplicating it.");
});

test("preparation retains the preceding manifest, font bytes, and license for rollback", async (t) => {
  const temporary = await mkdtemp(join(tmpdir(), "chaptertool-font-rollback-"));
  t.after(() => rm(temporary, { recursive: true, force: true }));
  const retainedRoot = join(temporary, "previous", "wwwroot");
  const oldFontBytes = Buffer.from("rollback font bytes");
  const oldFontHash = sha256(oldFontBytes);
  const oldFontUrl = `fonts/RollbackFont.${oldFontHash}.ttf`;
  const licensePath = "fonts/licenses/Rollback-OFL.txt";
  const oldLicenseBytes = Buffer.from("rollback license notice\n");
  const oldManifest = {
    schemaVersion: 1,
    fonts: [{
      role: "latin-ui",
      family: "Noto Sans",
      style: "Regular",
      weight: 400,
      format: "ttf",
      url: oldFontUrl,
      byteLength: oldFontBytes.length,
      sha256: oldFontHash,
      licenses: [{ id: "OFL-1.1", file: licensePath }],
    }],
  };
  const oldManifestBytes = Buffer.from(`${JSON.stringify(oldManifest, null, 2)}\n`);
  const oldManifestPath = `fonts/manifest.${sha256(oldManifestBytes)}.json`;
  await mkdir(join(retainedRoot, "fonts/licenses"), { recursive: true });
  await writeFile(join(retainedRoot, oldFontUrl), oldFontBytes);
  await writeFile(join(retainedRoot, licensePath), oldLicenseBytes);
  await writeFile(join(retainedRoot, oldManifestPath), oldManifestBytes);

  const nextRoot = await createPublishRoot(temporary, "next");
  await prepare(nextRoot, retainedRoot);

  assert.deepEqual(await readFile(join(nextRoot, oldFontUrl)), oldFontBytes);
  assert.deepEqual(await readFile(join(nextRoot, licensePath)), oldLicenseBytes);
  assert.deepEqual(await readFile(join(nextRoot, oldManifestPath)), oldManifestBytes);
});

test("changed font bytes get a new URL while the previous font remains available for rollback", async (t) => {
  const temporary = await mkdtemp(join(tmpdir(), "chaptertool-font-invalidation-"));
  t.after(() => rm(temporary, { recursive: true, force: true }));

  const mutableSourceRoot = join(temporary, "approved-fonts");
  await cp(sourceRoot, mutableSourceRoot, { recursive: true });

  const previousRoot = await createPublishRoot(temporary, "previous");
  await prepare(previousRoot, null, mutableSourceRoot);
  const previous = await readPreparedManifest(previousRoot);
  const previousFont = previous.manifest.fonts.find((font) => font.role === "latin-ui");
  assert.ok(previousFont);
  const previousFontBytes = await readFile(join(previousRoot, previousFont.url));

  const changedSource = join(mutableSourceRoot, "NotoSans-Regular.ttf");
  const changedBytes = Buffer.concat([await readFile(changedSource), Buffer.from([0])]);
  await writeFile(changedSource, changedBytes);

  const nextRoot = await createPublishRoot(temporary, "next");
  await prepare(nextRoot, previousRoot, mutableSourceRoot);
  const next = await readPreparedManifest(nextRoot);
  const nextFont = next.manifest.fonts.find((font) => font.role === "latin-ui");
  assert.ok(nextFont);

  const changedDigest = sha256(changedBytes);
  assert.equal(nextFont.sha256, changedDigest);
  assert.equal(nextFont.byteLength, changedBytes.length);
  assert.match(nextFont.url, new RegExp(`^fonts/.+\\.${changedDigest}\\.ttf$`));
  assert.notEqual(nextFont.url, previousFont.url, "Changed bytes must invalidate the content-derived font URL.");
  assert.deepEqual(await readFile(join(nextRoot, nextFont.url)), changedBytes);

  const retainedFontPath = join(nextRoot, previousFont.url);
  assert.deepEqual(await readFile(retainedFontPath), previousFontBytes,
    "The preceding font URL must remain available with its original bytes for rollback.");
  assert.equal(sha256(await readFile(retainedFontPath)), previousFont.sha256);
});

test("published framework binaries do not embed a second copy of approved fonts", async (t) => {
  const publishRoot = resolve(
    process.env.CHAPTERTOOL_FONT_PUBLISH_ROOT ?? join(repoRoot, "artifacts/wasm-e2e/publish/wwwroot"),
  );
  const frameworkRoot = join(publishRoot, "_framework");
  const names = await readdir(frameworkRoot).catch(() => []);
  const binaries = names.filter((name) => [".dll", ".wasm", ".data"].includes(extname(name)));
  assert.ok(binaries.length > 0, `Expected published framework binaries under ${frameworkRoot}.`);

  for (const font of approvedFonts) {
    const sourceBytes = await readFile(join(sourceRoot, font.file));
    for (const binary of binaries) {
      const binaryBytes = await readFile(join(frameworkRoot, binary));
      assert.equal(binaryBytes.indexOf(sourceBytes), -1, `${font.file} is embedded in ${binary} as well as published separately.`);
    }
  }
});
