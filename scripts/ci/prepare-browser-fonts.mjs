import { createHash } from 'node:crypto';
import { cp, mkdir, readFile, readdir, stat, writeFile } from 'node:fs/promises';
import { basename, dirname, isAbsolute, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const sourceRoot = resolve(process.env.CHAPTERTOOL_FONT_SOURCE_ROOT
  ?? resolve(repoRoot, 'src/ChapterTool.Wasm/Assets/Fonts/Approved'));
const defaultPublishRoot = resolve(repoRoot, 'artifacts/wasm-e2e/publish/wwwroot');
const publishRoot = resolve(process.env.CHAPTERTOOL_FONT_PUBLISH_ROOT ?? defaultPublishRoot);
const retainedRoot = process.env.CHAPTERTOOL_RETAINED_FONT_WWWROOT
  ? resolve(process.env.CHAPTERTOOL_RETAINED_FONT_WWWROOT)
  : null;
const destinationRoot = resolve(publishRoot, 'fonts');

const fonts = [
  {
    role: 'latin-ui', file: 'NotoSans-Regular.ttf', family: 'Noto Sans', style: 'Regular', weight: 400,
    format: 'ttf', license: 'NotoSans-OFL.txt', licenseId: 'OFL-1.1',
  },
  {
    role: 'monospace-ui-editor', file: 'Iosevka-Regular.ttf', family: 'Iosevka', style: 'Regular', weight: 400,
    format: 'ttf', license: 'Iosevka-OFL.txt', licenseId: 'OFL-1.1',
  },
  {
    role: 'content-fallback-zh-CN', file: 'NotoSansCJKsc-Regular.otf', family: 'Noto Sans CJK SC', style: 'Regular', weight: 400,
    format: 'otf', license: 'NotoCJK-LICENSE', licenseId: 'OFL-1.1',
  },
  {
    role: 'content-fallback-ja-JP', file: 'NotoSansCJKjp-Regular.otf', family: 'Noto Sans CJK JP', style: 'Regular', weight: 400,
    format: 'otf', license: 'NotoCJK-LICENSE', licenseId: 'OFL-1.1',
  },
];

function sha256(bytes) {
  return createHash('sha256').update(bytes).digest('hex');
}

function safeAssetPath(root, relativePath) {
  if (typeof relativePath !== 'string' || relativePath.length === 0 || relativePath.includes('\\')) {
    throw new Error(`Invalid retained font asset path: ${relativePath}`);
  }
  const path = resolve(root, relativePath);
  const rel = relativePath === '' ? '' : relative(root, path);
  if (path === root || rel.startsWith(`..${sep}`) || rel === '..' || isAbsolute(rel)) {
    throw new Error(`Retained font asset escapes its root: ${relativePath}`);
  }
  return path;
}

async function readPreviousAssets(root) {
  if (!root) return [];
  const manifestDir = resolve(root, 'fonts');
  const entries = await readdir(manifestDir).catch(() => []);
  const manifests = entries.filter((name) => /^manifest\.[a-f0-9]{64}\.json$/.test(name)).sort();
  if (manifests.length === 0) return [];

  const assets = [];
  for (const manifestName of manifests) {
    const previousPath = resolve(manifestDir, manifestName);
    const manifestBytes = await readFile(previousPath);
    if (sha256(manifestBytes) !== manifestName.slice('manifest.'.length, -'.json'.length)) {
      throw new Error(`Rollback font manifest identity does not match its filename: ${previousPath}`);
    }
    const previous = JSON.parse(manifestBytes.toString('utf8'));
    if (!Array.isArray(previous.fonts)) throw new Error(`Invalid rollback font manifest: ${previousPath}`);
    assets.push({ relativePath: `fonts/${manifestName}`, bytes: manifestBytes });
    for (const font of previous.fonts) {
      if (typeof font.url !== 'string' || !font.url.startsWith('fonts/')) {
        throw new Error(`Invalid rollback font URL: ${font.url}`);
      }
      const relativePath = font.url;
      const source = safeAssetPath(root, relativePath);
      const bytes = await readFile(source);
      if (bytes.length !== font.byteLength || sha256(bytes) !== font.sha256) {
        throw new Error(`Rollback font does not match its manifest: ${relativePath}`);
      }
      assets.push({ relativePath, bytes });
      for (const license of font.licenses ?? []) {
        const licensePath = `fonts/licenses/${basename(license.file)}`;
        const licenseSource = safeAssetPath(root, licensePath);
        assets.push({ relativePath: licensePath, bytes: await readFile(licenseSource) });
      }
    }
  }
  return assets;
}

const publishInfo = await stat(publishRoot).catch(() => null);
if (!publishInfo?.isDirectory()) throw new Error(`WASM publish wwwroot does not exist: ${publishRoot}`);
await mkdir(resolve(destinationRoot, 'licenses'), { recursive: true });

const descriptors = [];
for (const font of fonts) {
  const bytes = await readFile(resolve(sourceRoot, font.file));
  const digest = sha256(bytes);
  const url = `fonts/${font.file.replace(/\.(ttf|otf)$/i, `.${digest}.$1`)}`;
  const destination = safeAssetPath(publishRoot, url);
  await writeFile(destination, bytes, { flag: 'wx' }).catch(async (error) => {
    if (error.code !== 'EEXIST') throw error;
    const existing = await readFile(destination);
    if (sha256(existing) !== digest) throw new Error(`Existing content-addressed font differs: ${url}`);
  });
  const licenseBytes = await readFile(resolve(sourceRoot, font.license));
  const licenseFile = `fonts/licenses/${font.license}`;
  const licensePath = safeAssetPath(publishRoot, licenseFile);
  await writeFile(licensePath, licenseBytes);
  descriptors.push({
    role: font.role,
    family: font.family,
    style: font.style,
    weight: font.weight,
    format: font.format,
    url,
    byteLength: bytes.length,
    sha256: digest,
    licenses: [{ id: font.licenseId, file: licenseFile }],
  });
}

const manifest = {
  schemaVersion: 1,
  fonts: descriptors,
};
const manifestBytes = Buffer.from(`${JSON.stringify(manifest, null, 2)}\n`, 'utf8');
const manifestHash = sha256(manifestBytes);
const manifestName = `manifest.${manifestHash}.json`;
await writeFile(safeAssetPath(publishRoot, `fonts/${manifestName}`), manifestBytes, { flag: 'w' });

const indexPath = resolve(publishRoot, 'index.html');
const indexHtml = await readFile(indexPath, 'utf8');
const manifestMeta = /<meta\s+name="chaptertool-font-manifest"\s+content="[^"]*"\s*(?:\/\s*)?>/i;
if (!manifestMeta.test(indexHtml)) {
  throw new Error(`The published index does not contain the release font manifest slot: ${indexPath}`);
}
const preparedHtml = indexHtml.replace(
  manifestMeta,
  `<meta name="chaptertool-font-manifest" content="fonts/${manifestName}" />`,
);
await writeFile(indexPath, preparedHtml, 'utf8');

const rollbackAssets = await readPreviousAssets(retainedRoot);
for (const asset of rollbackAssets) {
  const destination = safeAssetPath(publishRoot, asset.relativePath);
  await mkdir(dirname(destination), { recursive: true });
  await writeFile(destination, asset.bytes, { flag: 'wx' }).catch(async (error) => {
    if (error.code !== 'EEXIST') throw error;
    const existing = await readFile(destination);
    if (!existing.equals(asset.bytes)) throw new Error(`Rollback asset conflicts with new artifact: ${asset.relativePath}`);
  });
}

console.log(`Prepared ${descriptors.length} browser fonts with ${manifestName}; retained ${rollbackAssets.length} rollback assets.`);
