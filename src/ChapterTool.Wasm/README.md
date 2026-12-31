# ChapterTool Browser

ChapterTool Browser runs the shared Avalonia UI in WebAssembly. The Avalonia desktop and browser hosts use the same views, ViewModels, workflows, and localization resources.

The browser interface supports English, Simplified Chinese, and Japanese. Browser storage, source files, fonts, and downloads use browser APIs. The host does not use local file paths, local processes, desktop system-font enumeration, or desktop telemetry.

## Build and run

Use the .NET 11 SDK with the .NET 10 WebAssembly workload. Use Node.js 22 for browser tests.

Install the workload once for the SDK that runs the project.

```bash
dotnet workload install wasm-tools-net10
```

Run the Debug host. The build links SkiaSharp and generates the font manifest in the intermediate output directory. Open the HTTP application URL that WasmAppHost prints.

```bash
dotnet run --project src/ChapterTool.Wasm/ChapterTool.Wasm.csproj
```

Run the prepared Release browser acceptance suite:

```bash
python scripts/ci/run.py --stage browser --browser-suite chromium
```

The browser test instructions are in [`tests/ChapterTool.Wasm.E2E/README.md`](../../tests/ChapterTool.Wasm.E2E/README.md). They cover artifact preparation, local diagnosis, browser installation, and full Chromium, Firefox, and WebKit acceptance.

Browser adapter and JavaScript contract tests are in `tests/ChapterTool.Wasm.Tests`. Shared ViewModel and Avalonia interaction tests are in `tests/ChapterTool.Avalonia.Tests` and `tests/ChapterTool.Avalonia.Headless.Tests`.

## Browser host ownership

`src/ChapterTool.Wasm/Program.cs` starts the Avalonia Browser host. `App.axaml.cs` composes the shared `MainView` with browser-specific ports.

The browser host provides file selection and bounded byte reads, browser settings storage, font loading and cache, page-close warnings, JavaScript download handoff, and browser startup. Shared editing, tools, settings views, localization, and history remain in `ChapterTool.Avalonia.UI`.

Open Settings → General to change the interface language. Changes take effect immediately. Save the settings to keep the language after reload. The first visit uses the browser language and falls back to English. The interface accepts and exports Unicode content.

## GitHub Pages

The GitHub Pages workflow publishes the prepared browser artifact at:

`https://tautcony.github.io/ChapterTool/`

The Core API reference is published at:

`https://tautcony.github.io/ChapterTool/docs/`
