import { cp, mkdir, readFile, rm, stat, writeFile } from "node:fs/promises";
import { dirname, isAbsolute, relative, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";

const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const source = resolve(
  repoRoot,
  process.env.CHAPTERTOOL_WASM_PUBLISH_WWWROOT
    ?? "artifacts/wasm-e2e/publish/wwwroot",
);
const destination = resolve(repoRoot, process.env.CHAPTERTOOL_WASM_STAGE_WWWROOT ?? "artifacts/wasm-e2e/publish/wwwroot");
const artifactRoot = resolve(repoRoot, "artifacts/wasm-e2e");
const destinationRelative = relative(artifactRoot, destination);
if (destinationRelative === "" || destinationRelative === ".." || destinationRelative.startsWith(`..${sep}`) || isAbsolute(destinationRelative)) {
  throw new Error(`Refusing to stage browser output outside artifacts/wasm-e2e: ${destination}`);
}
const sourceInfo = await stat(source).catch(() => null);
if (!sourceInfo?.isDirectory()) {
  throw new Error(`Published Avalonia browser wwwroot does not exist: ${source}`);
}
if (!(await stat(resolve(source, "index.html")).catch(() => null))) {
  throw new Error(`Published Avalonia browser entry point does not exist: ${resolve(source, "index.html")}`);
}

if (source !== destination) {
  await rm(destination, { recursive: true, force: true });
  await mkdir(dirname(destination), { recursive: true });
  await cp(source, destination, { recursive: true });
}
const endpointsPath = resolve(dirname(source), "ChapterTool.Wasm.staticwebassets.endpoints.json");
const endpointsManifest = JSON.parse(await readFile(endpointsPath, "utf8"));
const dotnetLoader = endpointsManifest.Endpoints.find(
  (endpoint) => endpoint.Route === "_framework/dotnet.js" && endpoint.Selectors.length === 0,
);
if (!dotnetLoader?.AssetFile) {
  throw new Error(`Published .NET loader endpoint is missing: ${endpointsPath}`);
}
if (!(await stat(resolve(source, dotnetLoader.AssetFile)).catch(() => null))) {
  throw new Error(`Published .NET loader asset is missing: ${dotnetLoader.AssetFile}`);
}
// Static hosts do not resolve the SDK route aliases used by Avalonia dynamic imports.
for (const { Route, AssetFile, Selectors } of endpointsManifest.Endpoints) {
  if (Selectors.length === 0 && Route !== AssetFile && /^_content\/Avalonia\.Browser\/[\w.-]+\.js$/.test(Route)) {
    await cp(resolve(source, AssetFile), resolve(destination, Route));
  }
}
const stagedIndex = resolve(destination, "index.html");
const html = await readFile(stagedIndex, "utf8");
const loaderMeta = /(<meta\s+name="chaptertool-dotnet-loader"\s+content=")[^"]*("\s*(?:\/\s*)?>)/i;
if (!loaderMeta.test(html)) {
  throw new Error(`The published entry point has no .NET loader slot: ${stagedIndex}`);
}
await writeFile(stagedIndex, html.replace(loaderMeta, `$1${dotnetLoader.AssetFile}$2`), "utf8");
// The SDK compressed the entry point before loader and font manifest substitution.
for (const suffix of [".br", ".gz"]) {
  await rm(stagedIndex + suffix, { force: true });
}
console.log(`Staged Avalonia browser output from ${source} to ${destination}`);
