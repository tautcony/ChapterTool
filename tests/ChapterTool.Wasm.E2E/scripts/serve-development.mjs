import { spawn, spawnSync } from 'node:child_process';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../../../');
const artifactsRoot = resolve(repoRoot, 'artifacts/wasm-e2e/dev');
const wwwroot = resolve(artifactsRoot, 'wwwroot');
const portIndex = process.argv.indexOf('--port');
const port = portIndex < 0 ? '5261' : process.argv[portIndex + 1];

function run(executable, args, env = process.env) {
  const result = spawnSync(executable, args, { cwd: repoRoot, env, stdio: 'inherit' });
  if (result.error) throw result.error;
  if (result.status !== 0) throw new Error(`${executable} ${args.join(' ')} failed with status ${result.status}.`);
}

run('dotnet', [
  'publish',
  'src/ChapterTool.Wasm/ChapterTool.Wasm.csproj',
  '-c', 'Debug',
  '--no-restore',
  '-r', 'browser-wasm',
  '-p:WarningsNotAsErrors=IL2104',
]);

const sourceWwwroot = resolve(repoRoot, 'src/ChapterTool.Wasm/bin/Debug/net10.0/publish/wwwroot');
run('node', ['scripts/ci/stage-browser-publish.mjs'], {
  ...process.env,
  CHAPTERTOOL_WASM_PUBLISH_WWWROOT: sourceWwwroot,
  CHAPTERTOOL_WASM_STAGE_WWWROOT: wwwroot,
});
run('node', ['scripts/ci/prepare-browser-fonts.mjs'], {
  ...process.env,
  CHAPTERTOOL_FONT_PUBLISH_ROOT: wwwroot,
});

const server = spawn(process.execPath, [
  'tests/ChapterTool.Wasm.E2E/scripts/serve-published.mjs',
  '--app-root', wwwroot,
  '--base-path', '/',
  '--port', port,
], { cwd: repoRoot, stdio: 'inherit' });

for (const signal of ['SIGINT', 'SIGTERM']) {
  process.on(signal, () => server.kill(signal));
}
server.on('exit', code => process.exit(code ?? 1));
