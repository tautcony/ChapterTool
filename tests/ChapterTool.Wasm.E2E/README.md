# ChapterTool browser tests

This project tests the Avalonia browser application with Playwright. It uses TypeScript and runs outside the .NET solution.

## Requirements

- Node.js 22 or later
- .NET 11 SDK
- Python 3.9 or later
- Playwright Chromium, Firefox, and WebKit for full acceptance

## Install and run

Run the Chromium suite from the repository root:

```bash
python scripts/ci/run.py --stage browser --browser-suite chromium
```

The CI pipeline publishes the Release browser app, stages its static assets, prepares the approved content-addressed fonts, builds the documentation site, and prepares the GitHub Pages site. The default Playwright configuration serves that prepared artifact at `http://127.0.0.1:5261/ChapterTool/`.

Run the full acceptance suite with all three browser engines:

```bash
npm --prefix tests/ChapterTool.Wasm.E2E run test:e2e
```

Install the browser engines first when needed:

```bash
npm --prefix tests/ChapterTool.Wasm.E2E exec -- playwright install chromium firefox webkit
```

Run the local diagnosis configuration with the Debug browser artifact at `/`:

```bash
npm --prefix tests/ChapterTool.Wasm.E2E run test:e2e:dev
```

The development runner publishes the browser app, stages its .NET loader endpoint, prepares the font manifest, and serves the resulting static assets.

Set `CHAPTERTOOL_E2E_BASE_URL` to use another host. The published suite uses the `/ChapterTool/` base path. The development suite uses `/`.

## Browser interaction rules

The Avalonia browser host draws the interface on a canvas. Tests must not query HTML controls, ARIA roles, DOM text, or HTML form values. Use `support/layout-observer.ts` to read the bounded control layout. It returns only AutomationId, accessible Name, control type, enabled and visible state, canvas-relative bounds, clipping bounds, and device-pixel ratio.

Use the observer to locate a control. Use Playwright mouse and keyboard events to operate it. Use browser file chooser, drop, download, and storage APIs for those user workflows. Assert outcomes through subsequent layout snapshots, browser storage, downloaded bytes, and screenshots. The observer does not expose commands, ViewModels, or mutable application state.

The browser interface uses English resources. Tests may use Unicode source names and must preserve XML language and exported Unicode content. Browser UI localization and native CJK input acceptance remain deferred.

## Reports and failures

The HTML report, JUnit report, traces, screenshots, videos, downloads, and browser logs are written under `artifacts/wasm-e2e/`. Open the report with:

```bash
npm --prefix tests/ChapterTool.Wasm.E2E run report
```

Each test uses a fresh BrowserContext unless it checks multiple pages or storage persistence. The fixture records page errors, console errors, failed requests, and failed same-origin resources before navigation. It attaches diagnostics on failure and fails on unexpected errors. Tests must wait for observed state changes. Do not add fixed delays to hide races.

The CI workflow runs Chromium for the main behavior suite and targeted WebKit regressions for pull requests. Release, weekly, and manual acceptance runs use Chromium, Firefox, and WebKit. Pages deployment uploads the same prepared site that passed browser acceptance.

Push and pull request runs split Chromium workflows across six jobs. They run the Chromium performance suite in a separate job. Two jobs run the WebKit regressions. Full runs use three jobs per engine. Each job uses one worker. Playwright splits individual tests when `E2E_SHARD` is set. The performance suite uses a separate worker so other tests do not affect its browser memory measurements. The suite samples process memory asynchronously during each workflow.

The baseline performance gates and the required browser matrix are recorded in the change acceptance map and verification record. Physical mobile browser chrome and keyboard behavior require device acceptance.
