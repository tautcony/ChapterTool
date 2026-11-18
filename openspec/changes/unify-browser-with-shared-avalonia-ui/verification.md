# Shared Avalonia Browser Feasibility Evidence

## Decision

The current shared Avalonia UI can run portable editing workflows in Chromium and WebKit. The probe supports the target architecture. It does not establish production browser parity.

Do not replace the deployed browser app yet. Narrow layouts, modal ownership, settings serialization, native input, fonts, transfer cost, and complete functional workflows remain cutover gates.

The accessibility investigation has a reproducible **failed** result. The named shared automation peers do not appear as browser controls in either tested engine or renderer. The user subsequently deferred this capability on 2026-10-31. It no longer blocks functional migration. The [dedicated result](#task-21-accessibility-gate-result) retains the investigation and reproduction. [accessibility-follow-up.md](accessibility-follow-up.md) owns its future acceptance.

The follow-up [font delivery investigation](font-delivery.md) verifies independent TTF/OTF loading and font-cache reuse across application-module changes and browser restart. It replaces the earlier undecided font-packaging comparison with independent content-hash assets and a font-only Cache Storage adapter. Final font coverage, cost, and production-host integration remain acceptance work.

## Task 7.1 Font Artifact Verification

The shared `ChapterTool.ShortcutFontFamily` default now uses the generic `monospace` family. Desktop `App.axaml` overrides it with the embedded Iosevka face. Browser startup replaces the shared default with the registered browser font collection.

The previous shared font URI embedded Iosevka in the Avalonia UI WASM assembly. The browser also served the same bytes as a separate content-addressed font. After moving the URI to the desktop application resources, a Release browser build contained no Iosevka bytes in the UI assembly or in 432 compiled `.wasm` binaries. The desktop UI assembly still contained the licensed Iosevka bytes. The build and byte-check logs are `artifacts/unify-browser-with-shared-avalonia-ui/verification/font-artifact-wasm-release-build.log`, `font-artifact-desktop-release-build.log`, and `font-embedding-probe.log`.

The latest Pages-shaped site passed `verify:font-artifact`:

```bash
CHAPTERTOOL_FONT_PUBLISH_ROOT=artifacts/wasm-e2e/site/ChapterTool npm run verify:font-artifact
```

Run this command from `tests/ChapterTool.Wasm.E2E/`. The verifier checked the `/ChapterTool/` base path, manifest digest, four font roles, family names, style, byte lengths, font digests, license paths and license contents. It scanned 73 framework binaries and found no embedded font duplicates. The output is `artifacts/unify-browser-with-shared-avalonia-ui/verification/verify-font-artifact-latest-site.log`.

The raw Release publish root also passed the verifier. Its relative `./` base resolves the manifest under the app root. The result is `artifacts/unify-browser-with-shared-avalonia-ui/verification/verify-font-artifact-latest-publish.log`.

The first external-font release has no earlier font manifest. Its `rollbackManifestPaths` value is empty. The preparation regression tests verify that a later release retains the preceding manifest, font bytes, and license:

```bash
node --test scripts/ci/prepare-browser-fonts.test.mjs
```

This command passed 3/3 tests. The log is `artifacts/unify-browser-with-shared-avalonia-ui/verification/prepare-browser-fonts-retention-tests.log`.

The CJK fallback test passed 1/1. It registers the TTF and OTF faces and matches Simplified Chinese and Japanese characters to their configured fallback families. Its log is `artifacts/unify-browser-with-shared-avalonia-ui/verification/browser-font-cjk-fallback-targeted.log`.

## Environment

| Item | Value |
| --- | --- |
| Date | 2026-10-31, Asia/Shanghai |
| Production source revision | `0b5fc53ce77a34952d2c3d6994cb28a53ae66eae` |
| Working tree before investigation | Clean |
| Host | macOS 27.0, ARM64 |
| .NET SDK | 10.0.302 |
| Installed WASM workload manifest | 10.0.111/10.0.100 |
| Browser runtime in the probe | .NET 10.0.11 |
| Avalonia / Avalonia.Browser | 12.1.4 |
| DataGrid | 12.1.2 |
| AvaloniaEdit | 12.0.0 |
| FontAwesome and icon adapter | 12.0.7 |
| SVG controls | 12.0.0.17 |
| Playwright | Repository dependency 1.64.0 |
| Chromium | 156.0.8078.4, headless |
| WebKit | 27.2, headless |
| Node.js | 24.18.0 |
| Static URL | `http://127.0.0.1:5273/ChapterTool/` |

Firefox was not installed or executed for this investigation. Headless WebKit does not establish physical Safari or iPhone acceptance.

## Probe Construction

The probe lives under [artifacts/avalonia-browser-feasibility](../../../artifacts/avalonia-browser-feasibility/). It is local investigation output. It is ignored by Git and is not a production project or a solution member. A clean checkout does not contain these local probe files.

The host references the actual `src/ChapterTool.Avalonia.UI` project. It uses the actual `MainView`, DataGrid, AvaloniaEdit editor, SVG empty image, icons, shared styles, resources, and ViewModels. No production source file was edited.

The experimental host disables its analyzers and does not treat its warnings as errors. Referenced production projects retain their own build settings. The successful probe publish is not a clean production CI result. Its trim warnings remain recorded failures to resolve or investigate.

Three portable source files are linked into the probe assembly:

- `src/ChapterTool.Avalonia/Services/StandardToolCatalogFactory.cs`
- `src/ChapterTool.Avalonia/Services/AvaloniaThemeApplicationService.cs`
- `src/ChapterTool.Infrastructure/Platform/ApplicationLogPanelProvider.cs`

This tests those implementations without referencing the desktop or Infrastructure assembly. Production must move these portable owners to the shared layer instead of linking duplicate source files.

The probe supplies a browser file-input bridge, a download adapter, a settings store, unavailable desktop effects, and the embedded tool host. It uses a probe-only filename-to-byte dictionary behind the current path-shaped loader. This bypasses the known missing source-loader wiring. It does not prove the final typed buffered-source composition, Reload, append, or path semantics.

The probe's file bridge uses base64 for small test inputs. It does not establish large-file memory behavior or the production 64 MiB boundary. The final adapter must enforce the shared limit and avoid unnecessary whole-file copies.

The probe uses an explicit English default for repeatability. It initially used shared browser font defaults. A later build embeds Noto Sans CJK SC to verify glyph rendering. That font is an experiment, not the selected production font strategy.

The current probe files include:

- [Host project](../../../artifacts/avalonia-browser-feasibility/probe/Probe.csproj)
- [Host composition and adapters](../../../artifacts/avalonia-browser-feasibility/probe/App.axaml.cs)
- [Browser bridge](../../../artifacts/avalonia-browser-feasibility/probe/wwwroot/bridge.js)
- [Exploratory workflow](../../../artifacts/avalonia-browser-feasibility/workflow.mjs)
- [1000-row workflow](../../../artifacts/avalonia-browser-feasibility/stress.mjs)

## Executed Checks

| Check | Result | Evidence and limit |
| --- | --- | --- |
| Restore and Release publish with the real shared UI reference | Passed | `restore.log`, `publish-final.log`; trim warnings remain |
| Startup at `/ChapterTool/` | Rendered in Chromium and WebKit | Real Canvas and resources; semantic startup acceptance failed |
| Real OGM selection and download | Passed in both engines | Downloaded UTF-8 text contains two expected chapters and `第二章` |
| Name editor commit | Passed in both engines | Download contains exactly `CHAPTER01NAME=Edited chapter` |
| Expression candidate Apply | Passed in both engines | `t / 2` changes the second chapter from `00:00:12.500` to `00:00:06.250` |
| Document Undo | Passed in both engines | Real `Control+Z` with grid focus; download restores `00:00:12.500` |
| Document Redo | Passed in both engines | Real `Control+Shift+Z` with grid focus; download restores `00:00:06.250` |
| 1000-row portable workflow | Passed in Chromium | Import count, first-row edit, expression, Undo, Redo, and downloads; no latency or memory budget asserted |
| History tool | Rendered in both engines | Shared tree and before/after details were visually inspected; full modal acceptance was not executed |
| Chinese chapter glyphs | Rendered after adding the embedded font | Font coverage was visually inspected; arbitrary Unicode coverage was not established |
| English-to-Japanese settings selection | Rendered in Chromium | Shared labels update; settings were not persisted |
| Default, wide, and narrow screenshots | Captured | 1280x800, 1920x1080, 390x844; narrow layout fails visual review |
| Shared boundary and portable parity tests | 10 passed | Existing compiled tests; no browser runtime in these tests |
| Embedded presenter and history Headless tests | 3 passed | Separate process; does not prove browser focus or accessibility |
| Production browser settings codec | Failed as expected | Public `BrowserSettingsCodec.Serialize` throws `JsonSerializerIsReflectionDisabled` |
| DOM accessibility | Failed | Both engines expose zero application button elements or button roles |

The exploratory scripts use pointer coordinates after inspecting rendered controls. They use real file selection, keyboard events, and downloads. They assert downloaded content and do not invoke application commands through test exports. These scripts establish a feasibility path only. The revised production suite permits Canvas target lookup from stable control identities and live geometry. These fixed-coordinate exploratory scripts still do not establish complete production functional acceptance.

The 1000-row expression check also verifies the last chapter changes to `01:44:03.750`. This checks the full serialized result, not only the visible first rows.

WebKit reports two `WEBGL_debug_renderer_info` / `INVALID_ENUM` console messages. Chromium reports WebGL driver warnings. The report does not classify these runs as a zero-console-error acceptance suite. No resource HTTP failure or unhandled application page error was recorded in the successful workflow runs.

## Reproduced Problems

### Browser control semantics

The startup role query for the Load button timed out while the UI was visible. Both workflow metric files record `buttons: 0`. The captured accessibility tree contains the active text-input proxy and the splash text, but no toolbar or grid control semantics.

Files: `chromium-aria.txt`, `webkit-aria.txt`, `chromium-metrics.json`, and `webkit-metrics.json`.

The official accessibility documentation reports partial browser support. The current probe does not show a usable control tree. Do not infer that a package setting or future version resolves this. The user deferred that missing capability after this investigation. It no longer blocks broad functional implementation.

### Font defaults

The first render used shared `sans-serif` and `monospace` defaults. Chinese interface labels rendered as missing-glyph boxes. A build with an explicit embedded CJK font rendered the tested Chinese chapter text and Japanese labels.

The test font is `NotoSansCJKsc-Regular.otf` from the official Noto CJK repository. It uses SIL Open Font License 1.1. Its size is 16,437,364 bytes. Its SHA-256 is `2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b`.

Sources: [font file](https://github.com/notofonts/noto-cjk/blob/main/Sans/OTF/SimplifiedChinese/NotoSansCJKsc-Regular.otf), [font license](https://github.com/notofonts/noto-cjk/blob/main/Sans/LICENSE).

### Narrow layout and modal presentation

At 390x844, the top frame, history, preview, and settings area extends outside the visible canvas. The chapter grid has an explicit horizontal scrollbar, but that scrollbar cannot recover cropped toolbar actions.

The settings tool has transparent content over the main toolbar and grid. It lacks the complete browser modal wrapper. History content renders, but its successful render does not establish keyboard containment, background isolation, Escape, or close confirmation.

### Trimmed settings serialization

`publish-final` retains trimming and the default disabled JSON reflection setting. Calling the public settings codec produces `System.InvalidOperationException: JsonSerializerIsReflectionDisabled`. Settings selection can update live labels, but no saved settings document is written in this probe.

Files: `settings-check.log`, `settings-events.json`, and `publish-final.log`.

Trim analysis also reports shared frame reflection bindings, text-tool JSON formatting, and DataGrid. Those paths need explicit fixes or runtime evidence. Enabling all reflection or turning trimming off was not used.

### Keyboard conventions

The initial `ControlOrMeta+A` sequence used Meta on this macOS host. It inserted an `A` instead of replacing the field text. The corrected `Control+A` sequence produced the exact edited name and expression. A `Ctrl+Y` sequence after a save-button focus transition did not redo. A grid-focused `Ctrl+Shift+Z` sequence passed in both engines.

These observations need focused browser regressions. This investigation did not isolate the cause of the `Ctrl+Y` sequence. It did not establish native Mac shortcut parity or browser-default cancellation.

## Clean Release Size Comparison

The following values count each uncompressed published file once. They exclude `.br` and `.gz` duplicate variants. The Brotli column uses the file's `.br` variant when available and its original bytes otherwise. It is a theoretical transfer total for the complete artifact, not observed GitHub Pages delivery.

| Clean artifact | Original bytes | Original MiB | Brotli-or-original bytes | Brotli-or-original MiB |
| --- | ---: | ---: | ---: | ---: |
| Current Blazor baseline | 12,377,862 | 11.80 | 3,696,922 | 3.53 |
| Shared Avalonia probe with full CJK font | 47,131,320 | 44.95 | 19,505,954 | 18.60 |

Use `blazor-baseline` and `publish-final` for this comparison. Earlier reused output directories contain stale fingerprint assets and are excluded.

The local static server does not negotiate compressed sidecars. A representative workflow recorded about 42.71 MiB of resource transfer in Chromium and 43.09 MiB in WebKit. These values include runtime activity from that workflow. They are not a controlled cold-start benchmark.

The host readiness mark occurred at about 911 ms in Chromium and 1019 ms in WebKit in one local run. The mark follows shared initialization. It does not verify first meaningful paint or accessibility. No paired Blazor timing, shaped network run, interaction percentile, or memory measurement was made. Do not use these numbers as a performance acceptance result.

## Commands

The probe source is local output. These commands can rerun it in this workspace. A future clean-checkout acceptance path must use the final production project and `scripts/ci/run.py`.

```bash
dotnet restore artifacts/avalonia-browser-feasibility/probe/Probe.csproj
dotnet publish artifacts/avalonia-browser-feasibility/probe/Probe.csproj -c Release --no-restore -o artifacts/avalonia-browser-feasibility/publish-final
dotnet publish src/ChapterTool.Wasm/ChapterTool.Wasm.csproj -c Release --no-restore -o artifacts/avalonia-browser-feasibility/blazor-baseline
node tests/ChapterTool.Wasm.E2E/scripts/serve-published.mjs --root artifacts/avalonia-browser-feasibility/site --port 5273
node artifacts/avalonia-browser-feasibility/workflow.mjs chromium
node artifacts/avalonia-browser-feasibility/workflow.mjs webkit
node artifacts/avalonia-browser-feasibility/stress.mjs
node artifacts/avalonia-browser-feasibility/settings-check.mjs
dotnet test tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj --no-restore --filter 'FullyQualifiedName~SharedBoundaryContractTests|FullyQualifiedName~PortableUiParityTests'
dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --filter-class '*Embedded*'
```

Copy the published `wwwroot` files into `site/ChapterTool/` before serving. Do not use a symlink with the current server. It resolves paths and rejects files outside the configured application directory. Use a new empty output directory for a clean size measurement. Reusing an output directory can retain stale fingerprint files.

The first Headless command used an unsupported `--filter` option and ran zero tests. The corrected xUnit 3.2.2 `--filter-class` command ran the three stated tests. Only the corrected run counts as evidence.

## Screenshot Index

| Evidence | Path |
| --- | --- |
| Missing CJK font before adaptation | [diagnose.png](../../../artifacts/avalonia-browser-feasibility/diagnose.png) |
| Empty default shared view | [chromium-empty-default.png](../../../artifacts/avalonia-browser-feasibility/chromium-empty-default.png) |
| Loaded real source | [chromium-loaded.png](../../../artifacts/avalonia-browser-feasibility/chromium-loaded.png) |
| Pending expression candidate | [chromium-expression-pending.png](../../../artifacts/avalonia-browser-feasibility/chromium-expression-pending.png) |
| Applied expression | [chromium-expression-applied.png](../../../artifacts/avalonia-browser-feasibility/chromium-expression-applied.png) |
| Wide view | [chromium-valid-wide.png](../../../artifacts/avalonia-browser-feasibility/chromium-valid-wide.png) |
| Narrow clipping failure | [chromium-valid-narrow.png](../../../artifacts/avalonia-browser-feasibility/chromium-valid-narrow.png) |
| Shared history view | [chromium-history.png](../../../artifacts/avalonia-browser-feasibility/chromium-history.png) |
| Transparent settings failure | [chromium-settings.png](../../../artifacts/avalonia-browser-feasibility/chromium-settings.png) |
| Japanese labels with embedded font | [settings-changed.png](../../../artifacts/avalonia-browser-feasibility/settings-changed.png) |
| 1000-row candidate result | [stress-chromium-expression-applied.png](../../../artifacts/avalonia-browser-feasibility/stress-chromium-expression-applied.png) |

WebKit counterparts use the `webkit-` prefix in the same artifact directory. Screenshots support visual review. The download assertions establish the stated content outcomes.

## Not Executed

- The final typed browser composition and all real production adapters.
- The complete existing browser E2E suite against an Avalonia host.
- Firefox, physical Safari, a screen reader, or native Chinese/Japanese IME acceptance.
- Successful semantic accessibility repair or full acceptance. The later task 2.1 investigation below reproduces the failed first prerequisite.
- Successful Release settings round-trip or saved-data migration.
- Real drag/drop, Reload, append, all portable formats, encoded BOM variants, and clipboard permissions in the Avalonia browser probe.
- Replacement confirmation, dirty page close, full tool cancellation, or modal focus isolation in a browser.
- Invalid and stale state layout acceptance across all required sizes and locales.
- A paired performance or memory benchmark, AOT compilation, or actual Pages delivery measurement.
- Desktop startup acceptance, full solution tests, CI deployment, or a production cutover. Production code was unchanged.

These items are implementation and acceptance tasks. The ten shared tests and three Headless tests do not substitute for them.

## Task 2.1 Accessibility Gate Result

### Verdict

**Technical result: failed on 2026-10-31. Current scope: deferred by the user on 2026-10-31.**

The original stop condition is superseded. Task 2.1 now records the authorized deferral and functional testing policy. It does not claim this failed check passed. Functional migration may proceed under the remaining gates.

The shared controls have named Avalonia automation peers. The pinned browser backend does not expose those peers as browser controls. No supported accessibility configuration was found in the inspected backend. This result establishes an accessibility gap in the tested package and application configuration. It does not establish that all future Avalonia browser backends are inaccessible.

### Executed Matrix

The dedicated probe uses macOS 27.0.1 ARM64, .NET SDK 10.0.302, Avalonia/Avalonia.Browser 12.1.4, and the repository's Playwright 1.64.0. It references the actual shared `MainView`. It uses the shared Iosevka asset and English labels to avoid an external font prerequisite.

| Engine | Renderer | Named shared peers | Application button roles | Semantic Load action |
| --- | --- | --- | ---: | --- |
| Chromium 156.0.8078.4 | WebGL2 | Load, Settings, DataGrid | 0 | Locator timed out |
| Chromium 156.0.8078.4 | Software2D | Load, Settings, DataGrid | 0 | Locator timed out |
| WebKit 27.2 | WebGL2 | Load, Settings, DataGrid | 0 | Locator timed out |
| WebKit 27.2 | Software2D | Load, Settings, DataGrid | 0 | Locator timed out |

Each browser also located and clicked a native HTML button in a separate control document. That control document is not part of ChapterTool. It verifies the locator path only. It supplies no replacement frontend.

The runtime peer diagnostics report:

```text
LoadButton|SplitButton|Load|LoadButton
SettingsButton|Button|Settings|SettingsWindow
ChapterGrid|DataGrid||ChapterGrid
```

These lines report the control name, peer type, accessible name, and automation ID. The diagnostic calls only read peers. They do not expose application actions or insert semantic HTML. They cannot satisfy acceptance.

Chromium starts with `--force-renderer-accessibility`. The probe enables CDP Accessibility and records `Accessibility.getFullAXTree`. In both rendering modes, its unignored tree contains the page root, generic containers, Canvas, and loading text. It contains no Load or Settings control. This check does not depend only on Playwright's DOM role implementation.

Four real Tab events leave the browser DOM focus on the unnamed `avalonia-container`. Avalonia can move its internal visual focus within that host. The result does not prove an exposed named focus target. The screenshots show a rendered shared UI. Neither screenshot pixels nor visible focus borders satisfy the semantic requirement.

All four runs record no unhandled page exception and no HTTP response at or above 400. WebGL console warnings remain in the console logs. They are not classified as a zero-warning production acceptance result.

### Backend Investigation

The pinned upstream tag resolves to commit `2d79ba55fae1b1e71c69f93a668080c9029e6a31`. The investigation downloaded and inspected its 77 browser C# and TypeScript source files. Local `upstream-audit.json` records their hashes.

- [`BrowserPlatformOptions`](https://github.com/AvaloniaUI/Avalonia/blob/12.1.4/src/Browser/Avalonia.Browser/BrowserAppBuilder.cs) configures rendering, asset resolution, file-dialog behavior, service workers, and dispatching. It has no accessibility option.
- [`BrowserTopLevelImpl.TryGetFeature`](https://github.com/AvaloniaUI/Avalonia/blob/12.1.4/src/Browser/Avalonia.Browser/BrowserTopLevelImpl.cs) supplies browser platform features. The inspected implementation has no automation-root attachment.
- [`AvaloniaDOM.createAvaloniaHost`](https://github.com/AvaloniaUI/Avalonia/blob/12.1.4/src/Browser/Avalonia.Browser/webapp/modules/avalonia/dom.ts) creates the canvas host, native-control host, and text-input proxy. It does not create an ARIA control projection.
- The inspected browser sources contain no `Automation`, `Accessibility`, or `aria-` integration. The runtime named-peer diagnostics and AX results support the resulting diagnosis: the missing boundary is peer-to-browser projection.

The [official accessibility page](https://docs.avaloniaui.net/docs/app-development/accessibility) labels browser support as partial. It does not supply a configuration that closes this application's gate. A package upgrade remains unproven. No nightly package, private reflection hook, or modified framework binary was used.

Adding `AutomationProperties.Name` alone cannot close this failure. Settings already has a correct peer name in the running browser. Changing WebGL to software rendering also fails the same check.

A framework bridge would need to project roles, names, state, values, actions, focus, selection, validation announcements, and lifecycle from the shared peers. It would also need to support DataGrid virtualization and modal ownership. The inspected backend supplies no existing projection to adjust with a bounded configuration fix. Building that capability is additional framework work. It belongs to the separate accessibility follow-up. It must not recreate application forms or document state in HTML.

### Self-contained Reproduction

The reproduction sources are retained in [accessibility-probe](accessibility-probe/Probe.csproj). They do not read the earlier ignored feasibility or font probes. The project is an investigation fixture. It is not in the solution and is not a production browser host.

Prerequisites are .NET 10 with the `wasm-tools` workload, Node.js 22 or later, and the repository E2E dependencies and browser binaries. Run the following commands from the repository root:

```bash
npm --prefix tests/ChapterTool.Wasm.E2E ci
npm --prefix tests/ChapterTool.Wasm.E2E exec -- playwright install chromium webkit
mkdir -p artifacts/avalonia-browser-accessibility
dotnet restore openspec/changes/unify-browser-with-shared-avalonia-ui/accessibility-probe/Probe.csproj > artifacts/avalonia-browser-accessibility/restore.log 2>&1
dotnet publish openspec/changes/unify-browser-with-shared-avalonia-ui/accessibility-probe/Probe.csproj -c Release --no-restore -o artifacts/avalonia-browser-accessibility/publish > artifacts/avalonia-browser-accessibility/publish.log 2>&1
python3 - <<'PY'
from pathlib import Path
import shutil
output = Path('artifacts/avalonia-browser-accessibility')
shutil.copytree(output / 'publish/wwwroot', output / 'site/ChapterTool', dirs_exist_ok=True)
PY
node openspec/changes/unify-browser-with-shared-avalonia-ui/accessibility-probe/check.mjs > artifacts/avalonia-browser-accessibility/check.log 2>&1
```

Use a fresh output directory for the initial reproduction. The check starts and stops its own loopback static server on port 5275. The expected check exit code is **1**. The four semantic Load actions fail. Restore and publish must succeed before interpreting that failure.

The fixture links the three portable implementations listed in Probe Construction. It retains the old probe's small file bridge only as host scaffolding. It does not accept file, settings, font, framework-compatibility, or production-host tasks. Its analyzer exception applies only to the investigation fixture. Production projects retain their checks. Release trimming remains enabled, and existing trim warnings remain unresolved.

The check covers the first semantic prerequisite for the deferred accessibility follow-up. It is not a required functional CI check. A future Load semantic pass cannot close the full follow-up. Editable cells, modal title/actions, validation feedback, focus containment/return, and a named screen-reader workflow must then receive complete tests.

### Evidence and Remaining Checks

Local evidence is under `artifacts/avalonia-browser-accessibility/`:

- `restore.log` and `publish.log`: successful Release construction and remaining warnings.
- `results.json` and `check.log`: four failed semantic actions, role counts, named runtime peers, keyboard focus, engine versions, and page/resource errors.
- `chromium-webgl-ax.json` and `chromium-software-ax.json`: native Chromium accessibility trees.
- `<engine>-<renderer>-aria.txt`, `-dom.html`, and `-console.json`: semantic snapshots, actual DOM, and diagnostics.
- [Chromium rendered view](../../../artifacts/avalonia-browser-accessibility/chromium-webgl.png) and the other three PNGs: visual context only.
- `upstream-audit.json`: pinned upstream source inventory and hashes.

**Screen reader: not executed.** VoiceOver on macOS is the named next physical-browser target. A browser AX snapshot is not VoiceOver output. No screen-reader claim is made by this investigation. The first toolbar prerequisite failed before the cell, modal, validation, and screen-reader workflows could receive semantic acceptance. Those checks remain incomplete. The earlier coordinate workflows cannot substitute for them.

Resume the separate accessibility follow-up with a concrete supported backend or a separately scoped peer-projection implementation. Its technical success criteria remain unchanged. Keep the deployed Blazor host until all current functional acceptance gates pass. Record the known accessibility limitation when a functional release is later requested.

## Task 2.2 Browser RID and Native Consumer Check

The pre-cutover RID probe passed on 2026-10-31. It uses `Microsoft.NET.Sdk.WebAssembly`, `TargetFramework=net10.0`, and `RuntimeIdentifier=browser-wasm`. It references the actual `ChapterTool.Avalonia.UI` project and its pinned Avalonia 12.1.4, DataGrid 12.1.2, AvaloniaEdit 12.0.0, icon, and SVG packages. It renders the actual shared `MainView` in Chromium.

The native compatibility probe uses `TargetFramework=net10.0` and a project reference to `ChapterTool.Avalonia.UI`. It ran `AppLocalizationManager` and reported `en-US:3`. The native test project remains a native consumer.

Commands used in this workspace:

```bash
dotnet run --project artifacts/avalonia-browser-feasibility/native-consumer/NativeConsumer.csproj -c Release
dotnet publish artifacts/avalonia-browser-feasibility/rid-probe/Probe.csproj -c Release -o artifacts/avalonia-browser-feasibility/publish-rid
node tests/ChapterTool.Wasm.E2E/scripts/serve-published.mjs --root artifacts/avalonia-browser-feasibility/site-rid --port 5274
node artifacts/avalonia-browser-feasibility/workflow-rid.mjs chromium
```

The Chromium run started the shared view and passed real file selection, chapter-name editing, expression Apply, Undo, Redo, and downloaded-content checks. The browser console and page-error collection was empty. The Release publish retained trimming and emitted the known `IL2026` warnings for reflection-based JSON in `BrowserSettingsCodec` and reflection bindings in `FramePresentationView`. Tasks 4.4 and 4.5 own those fixes.

The probe project and outputs are ignored local investigation artifacts. A clean checkout does not contain them. Task 8.2 must repeat compatibility checks against the production project graph and retain its own clean Release publish evidence.

## Task 2.5 Blazor Performance Baseline

The baseline ran on 2026-10-31 on Mac16,8 (arm64, macOS 27.0.1), with .NET SDK 10.0.302, Node 24.18.0, Playwright 1.64.0, and Chromium 156.0.8078.76. It served the tested Blazor Release publish over unthrottled loopback HTTP at `/ChapterTool/`. The local server used same-origin isolation headers and did not compress responses. Each cold run used a new browser profile. Each warm measurement reloaded in the same profile.

The probe ran five samples. It measured browser FCP, the application's `#chaptertool-shell[data-app-ready=true]` marker, `PerformanceResourceTiming.transferSize`, and the real 1000-row import, edit, candidate Apply, history-open, and download actions. It measured peak resident set size across the isolated Chrome process tree. `performance.measureUserAgentSpecificMemory()` returned a `SecurityError` in every sample, including when `crossOriginIsolated` was true. The process-tree RSS metric provides the browser memory measurement for candidate comparison.

| Measure | Median | Maximum |
| --- | ---: | ---: |
| FCP | 45.46 ms | 46.70 ms |
| Application ready | 304.96 ms | 307.95 ms |
| Cold transfer | 10,318,045 bytes | 10,318,045 bytes |
| Warm reload transfer | 48,110 bytes | 48,110 bytes |
| 1000-row import | 605 ms | 611 ms |
| Last-row edit and commit | 166 ms | 187 ms |
| 1000-row candidate Apply | 7,402 ms | 7,515 ms |
| History open | 328 ms | 329 ms |
| Export handoff | 161 ms | 194 ms |
| Peak Chrome process-tree RSS | 855 MiB | 861 MiB |

The chosen candidate limits are in `acceptance-map.md`. They include FCP 750 ms, application readiness 2,000 ms, cold transfer 50 MiB, warm transfer 1 MiB, required font decode/registration 2,000 ms, 1000-row import 2,000 ms, last-row edit 500 ms, candidate Apply 8,000 ms, history open 750 ms, export handoff 1,000 ms, and peak Chrome process-tree RSS 1.25 GiB. Task 9.12 must measure these limits against the prepared production candidate. The loopback result does not establish real Pages transfer or compression.

The full five-sample output is `artifacts/avalonia-browser-feasibility/perf-baseline-rss-results.json`. The measurement script is `artifacts/avalonia-browser-feasibility/perf-baseline.mjs`. Both are ignored local artifacts. The earlier page-memory API failure is retained in the first `perf-baseline-results.json` output.

## Task 2.6 Input Probe Attempt

The earlier attempt could not access the Mac or a local browser. On continuation, native Chrome became available. The host was macOS 27.0.1 ARM64 with Chrome 156.0.8078.4. The local `browser-wasm` probe ran at `http://localhost:5274/ChapterTool/`.

System Settings > Keyboard > Text Input > Edit showed these installed sources: ABC, Simplified Pinyin, and Japanese Romaji. No input source was changed in System Settings. The CUA key combination `ctrl+space` did not expose a source switch indicator. Typing `zhongguo` into the first chapter-name cell inserted the literal Latin text before `Opening`; no preedit text or Chinese candidate window appeared. This is a failed composition attempt, not a verified failure of the browser backend: the active input source could not be confirmed or switched through the available controls. Japanese composition was not attempted.

The same session showed that a printable `A` key event reached the expression field. It did not verify text selection or field undo. A transient loading overlay appeared after switching applications and key actions; clicking Load and importing the real two-chapter fixture restored the shared grid once. Later reloads and focus changes returned to the loading overlay. No stable multiline editor run was completed. The native file picker exposed the fixture bytes, but this attempt did not restore the changed first chapter name.

The probe composes `UnavailableClipboardService`. No clipboard permission prompt, grant, denial, or browser clipboard adapter result was observed. Therefore no clipboard backend remedy is selected from this feasibility run. Do not infer that browser permission policy is the cause. Production acceptance must exercise a browser clipboard adapter under a user gesture and record the actual grant/denial behavior.

## English-Only Browser Scope

The user then authorized an English-only initial browser interface. Native Chinese/Japanese IME and non-English browser UI checks move to [internationalization-follow-up.md](internationalization-follow-up.md). Task 2.6 now records this scope decision. It does not claim that the incomplete feasibility checks passed. Production acceptance still covers English editing, shortcuts, multiline input, undo, clipboard denial, and page-close behavior in task 9.9. Unicode chapter import and export remain in scope. Desktop localization remains unchanged.

## Task 3.1 Required Source Loader

`WorkspaceHostServices`, `AvaloniaHostComposition`, `MainWindowViewModel`, and `LoadSaveWorkflow` now require `IChapterSourceLoader`. The shared host service group no longer exposes path-only `IChapterLoadService`. `DesktopChapterSourceLoader` adapts local path documents to the existing desktop runtime loader. It returns `UnsupportedInput` for buffered documents. Other hosts can inject a loader that supports buffered content.

`ChapterSourceLoaderContractTests` verifies that `LoadSaveWorkflow` forwards the same buffered source to its injected loader. It also verifies desktop local-path routing and the unsupported-source diagnostic. `AppCompositionRootIdentityHeadlessTests` and `MainWindowInteractionHeadlessTests` verify desktop composition and local-path import.

Checks passed:

- `dotnet build src/ChapterTool.Avalonia/ChapterTool.Avalonia.csproj --no-restore`
- `dotnet test tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj --no-restore` — 305 passed
- `dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --filter-class '*AppCompositionRootIdentityHeadlessTests*' --filter-class '*MainWindowInteractionHeadlessTests*'` — 21 passed

## Task 3.2 Retained Sources and Stale Completion

`ReloadCommand` passes `Workspace.CurrentSource` to the shared load workflow. MPLS append accepts a `ChapterSourceDocument`. The workflow passes this same source document to the required source loader.

`ChapterSourceLoaderContractTests` verifies that failed and canceled replacement leave the retained source, selected clip, editable document, base token, and history node IDs unchanged. It then reloads from the retained source instance. A delayed load that finishes after a newer load returns `Stale`. A delayed append that finishes after session replacement also returns `Stale` and leaves the new session content unchanged.

Checks passed:

- `dotnet test tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj --no-restore --filter-class '*ChapterSourceLoaderContractTests*'` — 6 passed
- `dotnet test tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj --no-restore` — 308 passed

## Task 3.3 Content-Based Template Selection

`IFilePickerService.PickChapterNameTemplateAsync` now returns `ChapterTextDocument`. The desktop picker reads the selected file through `DesktopTextDocumentReader`, which enforces `PortableInputPolicy.MaxBytes`. `ChapterNameTemplateReader` now decodes selected bytes as UTF-8 and no longer opens paths. Empty and invalid UTF-8 content reports failure and retains the prior naming draft.

The A tests cover the bounded desktop read, BOM decoding, empty input, invalid UTF-8 with prior draft retention, and template preview. The Headless test covers picker cancellation and selecting a content document through the view command.

- `dotnet test tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj --no-restore` — 309 passed
- `dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --filter-class '*MainWindowInteractionHeadlessTests*' --filter-class '*ExactFrameRateHeadlessTests*'` — 31 passed

## Task 3.4 Content-Based Lua Selection

The Lua picker now returns `ChapterTextDocument`. `DesktopTextDocumentReader` applies the same byte limit as template selection. The main editor session port and expression tool both use `ChapterTextDocumentReader` for strict UTF-8 decoding. Shared Avalonia UI code no longer reads Lua paths.

The main editor validates script content before it changes the expression draft. A decoding or compile diagnostic leaves the prior expression and source name intact. The expression tool also keeps its previous draft when decoding or validation fails. The Headless test exercises picker selection through the main view and rejects invalid UTF-8. The A tests cover tool-editor selection, invalid UTF-8 retention, and compiler diagnostics.

- `dotnet test tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj --no-restore` — 309 passed
- `dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --filter-class '*MainWindowInteractionHeadlessTests*' --filter-class '*ExactFrameRateHeadlessTests*'` — 32 passed

## Task 3.5 Host-Neutral Confirmation Results

Shared UI now defines typed requests and results for session replacement and settings close. The desktop project owns the confirmation service that requires a `Window`. Load replacement rechecks the request after content changes during confirmation. Desktop and embedded settings close keep the surface and draft open when Save fails.

- `dotnet test tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj --no-restore --filter-class '*AuxiliaryToolContractTests*' --filter-class '*MainWindowViewModelTests*' --filter-class '*ChapterSourceLoaderContractTests*'` — 110 passed
- `dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --filter-class '*AvaloniaSettingsCloseConfirmationHeadlessTests*' --filter-class '*AvaloniaWindowServiceHeadlessTests*' --filter-class '*MainWindowHeadlessTests*' --filter-class '*MainWindowInteractionHeadlessTests*'` — 62 passed

## Task 3.6 Output Capability Directory Rules

Directory output keeps the existing configured, override, and source-directory resolution. Browser download output resolves no local save directory, even when a configured or source path is present. The save service and desktop filename allocation remain in place.

`MainWindowViewModelTests.BrowserDownloadModeDoesNotResolveConfiguredOrSourceDirectories` verifies empty effective directory display and a null directory passed to Save for configured and source-only cases. The A run above passed after these assertions were added. Existing desktop directory and override tests ran in the same class.

## Tasks 4.4–4.6 Trimmed Release Runtime Probe

The accessibility probe now runs the public settings codec, the public text-tool ViewModel workflow, and the actual shared chapter grid in a trimmed Release WebAssembly runtime. The frame check imports a two-chapter OGM source, checks the normal frame display, enters and cancels the frame editor, then verifies source and candidate values from the `t + 1` preview at 24000/1001 fps. It compares the rendered signed integer, decimal point, non-repeating digits, and repeating digits. It also checks that the repeating digit group is visible and has the expected text.

The settings probe serializes and deserializes a version-one settings document through `BrowserSettingsCodec`. It verifies schema version, application language, theme, and font values. The text-tool probe checks indented JSON through `TextToolViewModel`, switches to plain text and back, refreshes from changed source JSON, and copies the refreshed text through the clipboard port.

The browser run passed every probe in Chromium 156.0.8078.4 and WebKit 27.2, using both WebGL and software rendering. All four runs reported `settingsTrimProbe`, `textToolTrimProbe`, and `frameTrimProbe` as true. They reported no page errors or failed resource responses. The separate accessibility gate still failed as previously recorded: both engines expose zero application button roles, and the named Load action cannot be found. This expected accessibility result makes `check.mjs` exit with code 1. It does not indicate a failure in tasks 4.4–4.6.

The trimmed Release publish succeeded with these remaining warnings:

- `IL2026` at `LogRawValueFormatter.Format`: the probe publish used the reflection-based `JsonSerializer.Serialize(value, JsonSerializerOptions)` overload. A follow-up source change replaces this call with `Utf8JsonWriter`; the next Release publish must confirm that the warning is gone.
- `IL2104` for `Avalonia.Controls.DataGrid` 12.1.2: the package reports trim warnings. The publish output does not include the package's individual warning sites.

The settings codec and TextTool JSON paths emitted no trim warning in this publish. Task 4.7 owns the remaining warning inventory and disposition. The public settings probe does not test browser storage persistence. The TextTool probe uses the real ViewModel and a test clipboard port; it does not test the browser clipboard permission flow. The frame probe uses the actual shared DataGrid and compiled frame view, but it is an investigation host rather than the production WASM composition.

Commands used from the repository root:

```bash
dotnet publish openspec/changes/unify-browser-with-shared-avalonia-ui/accessibility-probe/Probe.csproj -c Release --no-restore -o artifacts/avalonia-browser-accessibility/task-4-trim-probe
python3 - <<'PY'
from pathlib import Path
import shutil
output = Path('artifacts/avalonia-browser-accessibility')
shutil.copytree(output / 'task-4-trim-probe/wwwroot', output / 'site/ChapterTool', dirs_exist_ok=True)
PY
node openspec/changes/unify-browser-with-shared-avalonia-ui/accessibility-probe/check.mjs
```

The probe writes `results.json`, per-run console and response records, and screenshots under `artifacts/avalonia-browser-accessibility/`. The publish output and evidence files are ignored local artifacts. The fixture is not a production host or a solution member. Tasks 4.4–4.6 remain open until the required A/H and production-graph checks are recorded.

## Task 4.7 Trim Warning Inventory and Grid Path Coverage

`LogRawValueFormatter.Format` writes its normalized log object with `Utf8JsonWriter`. This removes its reflection-based serializer call. It retains the fixed top-level field order, UTF-8 Unicode output, indented JSON, explicit null dictionary values, scalar conversions, cycle markers, and the depth limit. `LogRawValueFormatterTests` covers indentation, nested list and dictionary values, numeric and Boolean values, Unicode, explicit nulls, cycles, and depth overflow. A clean isolated source copy passed these tests: 4 passed, 0 failed. Removing the Wasm project reference also exposed missing direct test-project dependencies, so `ChapterTool.Avalonia.Tests.csproj` now references the shared UI, Core, Contracts, and Infrastructure projects directly.

The published warning for `Avalonia.Controls.DataGrid` 12.1.2 is only the aggregate `IL2104` message. It names the package assembly but not the individual warning sites. Microsoft's [IL2104 guidance](https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/trim-warnings/il2104) identifies `TrimmerSingleWarn=false` as the way to show detailed warnings. Use it on a fresh Release publish. Keep the default trim analysis enabled. Save the complete publish log and a binary log beside the publish output. Do not use warning suppression or disable trimming.

The production tree has one Avalonia DataGrid: `ChapterGrid` in `MainView.axaml`. A trimmed Release browser test exercised the production grid with a 70-row import, row selection, frame-rate selection, frame editor cancellation and commit, expression candidate preview and Apply, and scrolling at 1280×800 and 390×844. The test passed 1/1. JUnit evidence is `artifacts/wasm-e2e/junit-targeted-scroll-resize-poll.xml`; screenshots are in `artifacts/wasm-e2e/results-targeted-scroll-resize-poll/`.

The same grid test also passed in the full Chromium E2E run against the final prepared Release site. The full command was `npm run test:e2e` from `tests/ChapterTool.Wasm.E2E/`; the terminal reported the `trimmed-grid-runtime.spec.ts` case passed. That run's shared JUnit file was later replaced by a targeted browser run, so retain the dedicated 1/1 JUnit report above as the durable test record.

| Grid path | Current trimmed Release probe | Required follow-up evidence |
| --- | --- | --- |
| Real `ChapterGrid` with imported rows | Production Release test imports 70 rows and realizes the shared grid. | Passed. |
| Normal frame values and editing | Production Release test reads a frame cell, cancels an unchanged draft, then commits a changed frame value. | Passed. |
| Frame candidates | Production Release test previews an expression and applies it to the grid. | Passed. |
| Number, time, and name templates | Production Release test reads row numbers and time values; the loaded rows also realize name cells. | Covered by production trimmed grid test; time/name editing remains covered by the broader browser acceptance suite. |
| Grid input and selection | Production Release test selects a row and changes the frame-rate selector. | Passed for row and selector input. |
| Scrolling and virtualization | Production Release test scrolls to row 70 and back at wide and narrow viewports. | Passed at 1280×800 and 390×844. |

`MainView.axaml.cs` also owns edit events, selection projection, and grid command routing. The existing H owners include `MainWindowHeadlessTests`, `MainWindowInteractionHeadlessTests`, `ExactFrameRateHeadlessTests`, `ChapterGridResponsiveHeadlessTests`, `ChapterGridCaretHeadlessTests`, and `WorkflowUxReviewHeadlessTests`. The browser test supplements those checks with a trimmed Release runtime.

The detailed linker inventory contains nine warnings emitted from Avalonia.Controls.DataGrid 12.1.2: `IL2026` in `GenerateColumn`, `DataGridValueConverter.Convert`, and `ConvertBack`; `IL2075` in `DataGridCollectionView.GetItemType` and `DataGridDataConnection.UpdateDataProperties`; and `IL2070` in `TypeHelper.FindGenericType` and `TypeHelper.GetPropertyOrIndexer`. The final production publish keeps trimming enabled and emits only the package aggregate `IL2104`, with no application warning. The narrow disposition is to retain trimming and demote only this package aggregate through `WarningsNotAsErrors=IL2104`; no global warning or reflection suppression is used. The reachable grid workflows above passed in the trimmed production host.

The detailed warning inventory was collected with a fresh directory:

```bash
dotnet publish openspec/changes/unify-browser-with-shared-avalonia-ui/accessibility-probe/Probe.csproj -c Release --no-restore -p:TrimmerSingleWarn=false -v:diag -bl:artifacts/avalonia-browser-accessibility/task-4-7-trim-warnings.binlog -o artifacts/avalonia-browser-accessibility/task-4-7-trim-warnings > artifacts/avalonia-browser-accessibility/task-4-7-trim-warnings.log 2>&1
```

The source test was run in an isolated copy because the primary tree was building the browser artifact:

```bash
dotnet restore tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj
dotnet test tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj --no-restore --filter FullyQualifiedName~LogRawValueFormatterTests
```

The isolated test project used the same four direct project references now present in the production test project file. It passed all four formatter tests.

## Task 10.1 Source Retirement Audit

The active source tree no longer contains Razor components, `WasmWorkspace` types, browser locale JSON files, or the `axaml-to-json.py` generator. The Wasm project uses `Avalonia.Browser` and has no Blazor package reference. The removed workspace test files have browser adapter, shared ViewModel, Headless, and browser E2E owners in `acceptance-map.md`.

The current test code map had stale references to the deleted `WasmFrameRateChoiceTests` and to `ApplicationLogPanelProviderTests` under Infrastructure. These now point to the current Headless frame-rate owner and Avalonia platform-port test. Historical migration plans retain old filenames as historical context. Task 10.1 remains open until the full replacement acceptance set passes and each retired assertion has verified evidence.

## Task 10.4 Sequential .NET Test Results

The final solution graph command could not build the shared Avalonia UI project consistently. It failed with `AVLN9999` while two project references built that project with different `WasmBuildNative` properties. The failure reproduced in two clean source snapshots. Per repository guidance, test projects then ran in separate sequential processes after one restore. Do not count a zero-test MTP invocation as a pass.

| Project | Result | Evidence |
| --- | --- | --- |
| `ChapterTool.Avalonia.Tests` | 330 passed, 0 failed | `artifacts/unify-browser-with-shared-avalonia-ui/verification/ChapterTool.Avalonia.Tests-final-sequential.log` |
| `ChapterTool.CommandLine.Tests` | 64 passed, 0 failed | `artifacts/unify-browser-with-shared-avalonia-ui/verification/ChapterTool.CommandLine.Tests-isolated-sequential.log` |
| `ChapterTool.Core.Tests` | 849 passed, 0 failed | `artifacts/unify-browser-with-shared-avalonia-ui/verification/ChapterTool.Core.Tests-isolated-sequential.log` |
| `ChapterTool.Infrastructure.Tests` | 164 passed, 0 failed, 1 skipped | `artifacts/unify-browser-with-shared-avalonia-ui/verification/ChapterTool.Infrastructure.Tests-isolated-sequential.log`; the skipped full-disc parity test requires `CHAPTERTOOL_RUN_FULL_DISC_PARITY=1` |
| `ChapterTool.Wasm.Tests` | 59 passed, 0 failed | `artifacts/unify-browser-with-shared-avalonia-ui/verification/ChapterTool.Wasm.Tests-final-sequential.log` |
| `ChapterTool.Avalonia.Headless.Tests` | 218 passed, 0 failed, 0 skipped | `artifacts/unify-browser-with-shared-avalonia-ui/verification/ChapterTool.Avalonia.Headless.Tests-isolated-native-font-full.log` |

The clean Headless snapshot needed the desktop `ChapterTool.Avalonia.UI` assembly built with `WasmBuildNative=true` and copied into the Headless output before the no-build run. The test project also references the browser host, which builds the shared UI without the native-only Iosevka Avalonia resource. The unadjusted Headless output therefore failed when a popup first laid out text. With the desktop resource present, the context-menu regression test passed 1/1 and the complete Headless project passed 218/218.

The six project results above are sequential acceptance evidence. The solution-level command, clean browser publish, and full Chromium/Firefox/WebKit acceptance remain required by task 10.4 and are not represented as passed here. Keep task 10.4 unchecked until those checks complete.

## Task 8.2 Production Host Startup Smoke

The production WASM host now has a .NET WebAssembly bootstrap. `browser-startup.mjs` imports the published `dotnet.js` loader and calls `runtime.runMain()`. The publish staging script resolves the SDK's logical `_framework/dotnet.js` endpoint to its fingerprinted file. The Pages-shaped site keeps that resolved URL under `/ChapterTool/`. The published-site server now serves `.mjs` files as JavaScript modules.

The final clean Release publish succeeded with trimming enabled. The default publish command promoted Avalonia DataGrid's aggregate `IL2104` warning to an error. The final command demotes only `IL2104` through `WarningsNotAsErrors`. It reports one `IL2104` warning and no other warning or error. The detailed warning inventory contains these nine Avalonia DataGrid 12.1.2 sites:

- `IL2026`: `Avalonia.Controls.DataGrid.GenerateColumn`, through reflection binding construction.
- `IL2075`: `Avalonia.Collections.DataGridCollectionView.GetItemType`, through `Type.GetInterfaces()`.
- `IL2075`: `Avalonia.Controls.DataGridDataConnection.UpdateDataProperties`, through `Type.GetProperties()`.
- `IL2026`: `Avalonia.Controls.DataGridValueConverter.Convert`, through `DefaultValueConverter`.
- `IL2026`: `Avalonia.Controls.DataGridValueConverter.ConvertBack`, through `DefaultValueConverter`.
- `IL2070`: `Avalonia.Controls.Utils.TypeHelper.FindGenericType`, through `Type.GetInterfaces()`.
- `IL2070`: `Avalonia.Controls.Utils.TypeHelper.GetPropertyOrIndexer`, through `Type.GetInterfaces()`.
- `IL2070`: `Avalonia.Controls.Utils.TypeHelper.GetPropertyOrIndexer`, through `Type.GetProperty()`.
- `IL2070`: `Avalonia.Controls.Utils.TypeHelper.GetPropertyOrIndexer`, through `Type.GetDefaultMembers()`.

The production host ran in headless Chromium 156.0.8078.4 through the Pages-shaped static server. `/` returned a redirect to `/ChapterTool/`. Both routes produced a 1440 by 900 Avalonia canvas. The browser fetched the startup module, fingerprinted .NET loader, Avalonia runtime, browser host CSS, Avalonia browser assembly, and ChapterTool WASM assembly with HTTP 200 responses. No console errors, page errors, failed requests, or HTTP errors occurred. The run did not import a file.

The rendered main view still shows missing-glyph boxes in English labels. The browser font coordinator is not connected to production startup yet. Font loading and required-font readiness remain open for tasks 8.3, 7.3, and 7.4. The font manifest and font files are present in the prepared publish output, but this smoke did not verify their runtime fetch or registration. The canvas and screenshot do not establish semantic accessibility. Task 2.1 retains its deferred failure result.

The Release browser-WASM build passed with no warnings or errors. The W tests passed 67/67. The H tests passed 197/197. The A suite passed 329/329 earlier in this verification round. The desktop Release build passed with no warnings or errors.

The production publish artifact remains at `artifacts/wasm-e2e/clean-publish-runtime/`. The Pages-shaped site remains at `artifacts/wasm-e2e/site/`. Chromium records are `artifacts/wasm-e2e/startup-chromium.json` and `artifacts/wasm-e2e/startup-chromium.png`.

Commands used from the repository root:

```bash
dotnet clean src/ChapterTool.Wasm/ChapterTool.Wasm.csproj -c Release -r browser-wasm
dotnet build src/ChapterTool.Wasm/ChapterTool.Wasm.csproj -c Release -r browser-wasm --no-restore
dotnet test tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj --no-restore
dotnet test tests/ChapterTool.Wasm.Tests/ChapterTool.Wasm.Tests.csproj --no-restore
dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore
dotnet build src/ChapterTool.Avalonia/ChapterTool.Avalonia.csproj -c Release --no-restore
dotnet publish src/ChapterTool.Wasm/ChapterTool.Wasm.csproj -c Release --no-restore -r browser-wasm -p:WasmRunWasmOpt=false -p:WarningsNotAsErrors=IL2104 -p:PublishDir=/Users/tautcony/Documents/repos/ChapterTool/artifacts/wasm-e2e/clean-publish-runtime/
CHAPTERTOOL_WASM_PUBLISH_WWWROOT=/Users/tautcony/Documents/repos/ChapterTool/artifacts/wasm-e2e/clean-publish-runtime/wwwroot node scripts/ci/stage-browser-publish.mjs
CHAPTERTOOL_FONT_PUBLISH_ROOT=/Users/tautcony/Documents/repos/ChapterTool/artifacts/wasm-e2e/publish/wwwroot node scripts/ci/prepare-browser-fonts.mjs
dotnet tool restore
dotnet tool run docfx metadata src/ChapterTool.Core/docfx.json
npm run docs:build # run from docs-site/
CHAPTERTOOL_E2E_PUBLISH=artifacts/wasm-e2e/publish/wwwroot npm --prefix tests/ChapterTool.Wasm.E2E run prepare:site
npm run serve:published -- --port 5261 # run from tests/ChapterTool.Wasm.E2E/
node artifacts/wasm-e2e/startup-smoke.mjs
```

The diagnostic warning inventory used a separate publish. It did not disable trimming. It set `TrimmerSingleWarn=false` and `ILLinkTreatWarningsAsErrors=false` only to expose the nine linker warning sites. Do not treat that diagnostic publish as the clean production publish. The final publish command above keeps the `IL2104` warning visible and demotes no other warning ID.

## Task 8.4 Prepared Pages Artifact Smoke

The prepared Release site at `artifacts/wasm-e2e/site/ChapterTool/` passed the Chromium `published-artifact.spec.ts` check. The browser reached `data-app-ready=true` at `/ChapterTool/`. The root route returned a redirect to `/ChapterTool/`. The fingerprinted .NET loader and hashed font manifest returned HTTP 200. All four font files matched the manifest lengths and SHA-256 digests. The API documentation page returned HTTP 200. A missing asset returned HTTP 404. The browser diagnostics fixture reported no console errors, page errors, failed requests, or error responses.

Command from `tests/ChapterTool.Wasm.E2E/`:

```bash
npm run test:e2e -- --project=chromium --grep "Pages-shaped Release artifact"
```

Result: 1 test passed in Chromium in 3.7 seconds. The JUnit output is `artifacts/wasm-e2e/junit.xml`; the Playwright report is `artifacts/wasm-e2e/report/index.html`. The real-event import/edit/download workflow remains in the production-browser acceptance run.

## Tasks 5.2 and 5.4 Focused Headless Checks

The existing `Embedded_modal_contains_focus_and_blocks_background_commands_and_drops` Headless test covers focus containment. It cycles Tab through modal controls, checks Shift+Tab wrap, keeps text editing inside the focused input, blocks Ctrl+S and Ctrl+O, blocks a file drop, dismisses with Escape, and returns focus to the opener. The post-layout regression run passed H 204/204.

The new `Top_toolbar_actions_and_selectors_remain_visible_and_reachable_at_narrow_widths` Headless test checks the load/save buttons, clip selector, frame controls, history, preview, refresh, settings, and frame-rate controls at 320, 390, and 520 pixels. It verifies visible controls have nonzero bounds inside the viewport. The focused test passed.

Command from the repository root:

```bash
dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --filter-method '*Top_toolbar_actions_and_selectors_remain_visible_and_reachable_at_narrow_widths*'
```

Result: 1 test passed in 1.6 seconds. The first version used the AutomationId instead of the control name for the clip selector; the test now locates its `ClipBox` name.

## User-Reported Main Layout Regression

The user supplied a 1519 by 1255 physical-pixel desktop screenshot at the default 760-DIP width. The empty document showed three vertically separated toolbar levels, a large grid body, and a second large blank area below the advanced options. The old `Auto,Auto,*` outer rows placed `AdvancedOptionsScroll` in the star row. Its content stayed at the top of that row, which left unused space below the controls. The narrow toolbar also kept a third row and its row spacing after the hidden clip selector.

The main layout now uses `Auto,*,Auto` rows. The grid workspace takes the flexible middle region. The advanced options use their content height and sit above the status bar. The DataGrid no longer has a 55-percent height cap that could leave unfilled space inside the flexible workspace. In the narrow layout, the toolbar uses two rows. The first row contains Load, Save, and the bounded clip selector. The second row contains the action controls and frame-rate controls.

The empty and loaded Headless captures use a 760 by 600-DIP view: `artifacts/main-layout/default-760x600-empty.png` and `artifacts/main-layout/default-760x600-loaded.png`. Both were visually inspected. In both images, Load and Save are visible at the top left. The empty capture shows the placeholder centered in the expanded grid, the advanced options just above the status strip, and no empty clip-selector row. The loaded capture shows Load, Save, and the clip selector on the first row. The action controls and frame-rate controls share the second row. The final data row ends near y=290 and the options start near y=439. The approximately 149-DIP visual interval includes about 137 DIPs inside the grid viewport and 12 DIPs between the workspace boundary and options. It is empty viewport area for additional rows, not outer-grid spacing. The two MPLS captures at 750 by 615 DIPs remain at `artifacts/clip-options-layout/retina-750-loaded-options.png` and `artifacts/clip-options-layout/ogm-retina-750-loaded-options.png`. The MPLS case selects index 1 and displays `00002` with the `Clip B Start` row. The narrow clip selector fix preserves `MaxWidth=288 DIP` and left alignment instead of stretching across the row. The regenerated short-label capture is about 183 DIP wide; the long-label capture reaches the 288-DIP cap and displays an ellipsis: `artifacts/main-layout/narrow-long-clip-760x600.png`. The narrow-label test verifies the short label stays below the cap, the long selected item uses character ellipsis, and selecting the second MPLS option changes the selected index and chapter row.

An isolated macOS Release app ran with bundle ID `org.chaptertool.toolbaracceptance`. It loaded `tests/ChapterTool.Wasm.E2E/fixtures/minimal-ogm.txt`, edited a chapter name, and triggered the close prompt with Command+Q. The prompt appeared as a separate native window titled `章节修改尚未导出`. The window screenshot measured 960 by about 314 physical pixels at 2x scaling, which confirms a 480-DIP width. Its message and all three buttons fit. The prompt uses `WindowStartupLocation.CenterOwner`; the Headless test asserts this setting, a 480-DIP width, and button fit in English, Chinese, and Japanese. The user-owned ChapterTool app was not used. CUA displayed the native screenshot but does not return a local path. The saved Headless prompt capture is `artifacts/main-layout/close-confirmation-480.png`.

The earlier isolated macOS app bundle with bundle ID `org.chaptertool.layoutacceptance` also ran. The real native window opened in Simplified Chinese at 1519 by 1255 physical pixels, matching the user's screenshot dimensions. A CUA screenshot showed the empty-state placeholder centered in the grid, followed by options near the status strip. In that native screenshot, the options began at about y=934 and ended at y=1158; the status strip began at about y=1190. In the user's before screenshot, the options began at about y=657 and ended at y=882, with the status strip still at y=1190. This reduces the blank area below the options from about 308 pixels to 32 pixels. The isolated app then loaded `tests/ChapterTool.Wasm.E2E/fixtures/minimal-ogm.txt` through the native file picker. Its AX tree reported `LoadButton` as a `SplitButton` named `加载`, `SaveButton` as `保存`, `ClipSelector` as visible with two chapters, and the status as `已载入 2 个章节`. The loaded CUA screenshot from that earlier build visibly includes both `加载` and `保存` at the upper left, followed by the clip selector, action toolbar, frame-rate controls, two data rows, options, and status. The latest two-row native screenshot is available in the active isolated desktop session; its screenshot surface has no filesystem path. At 1519 by 1255 pixels, the Load button occupies approximately x=32–223, y=89–167 and Save occupies approximately x=248–439, y=89–167. The CUA screenshots were visually inspected in the desktop session but the CUA surface does not return a filesystem path. The persisted, same-source Headless captures listed above provide the local screenshot files.

The regenerated local Headless captures are `artifacts/main-layout/default-760x600-empty.png`, `artifacts/main-layout/default-760x600-loaded.png`, `artifacts/main-layout/narrow-long-clip-760x600.png`, and `artifacts/main-layout/close-confirmation-480.png`. The first two are 760 by 600 pixels. The long-label capture is 760 by 600 pixels. The close prompt capture is 480 by 131 pixels and records the dialog content bounds without native decorations.

`artifacts/desktop-acceptance/default.png`, `wide.png`, `settings-default.png`, and `history-tool.png` are from the earlier desktop workflow run. They predate this layout correction. Keep them as prior workflow evidence and do not use them to judge the corrected layout.

The real native main window opened Settings, and the Output Preferences tab displayed its format, XML language, text encoding, and BOM controls. The Headless narrow-width test keeps the Settings button visible at 320, 390, and 520 pixels. The six-viewport grid test still passes after the vertical track change. A new nonmodal Settings Headless case verifies that Escape closes the tool and restores focus to the Settings opener. The modal pointer-opener case uses the enabled Settings button and verifies focus returns after Escape; a disabled History button was not a valid pointer opener in the empty-document fixture.

The 760 by 600 cases assert that Load and Save are visible, nonzero in size, and fully inside the window in both empty and loaded states. They verify two toolbar rows in empty and loaded states. The clip selector shares the first row with Load and Save. The action and frame-rate controls share the second row. The loaded OGM clip selector stays below its 288-DIP maximum for short content. The long MPLS label remains bounded and uses character ellipsis after selecting the second clip. The test verifies that the selected clip index and chapter row both change. The cases also assert workspace expansion, the final realized row staying inside the workspace, and the workspace-to-options and options-to-status boundaries. Blank table space belongs to the grid viewport in the taller layout.

The shared Debug Avalonia UI PDB was locked by `AVLN9999`, and `lsof` reported no owner. To verify the source without touching IDE processes, a temporary source snapshot at `/tmp/chaptertool-clip-width-verify` excluded `.git`, `bin`, `obj`, `artifacts`, and `node_modules`, then restored dependencies and compiled the Headless test project with one MSBuild worker. The project build completed with 0 warnings and 0 errors. These focused checks passed:

```bash
dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --no-build --filter-class '*MainViewTopToolbarHeadlessTests*'
dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --no-build --filter-class '*MainWindowCloseHeadlessTests*'
dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --no-build --filter-class '*EmbeddedPresenterHeadlessTests*'
dotnet test tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj --no-restore --no-build --filter-class '*ChapterGridResponsiveHeadlessTests*'
```

The latest browser Release checks pass the initial M03 and M06 tool open, Escape close, and opener-focus loops. M03 then stops on a duplicate observer ID. M06 later stops because `OutputEncoding` has an undefined value. These targeted runs do not establish full M03/M06 completion.

The isolated Debug build completed with 0 warnings and 0 errors. Results: `MainViewTopToolbarHeadlessTests`, 6 passed; `MainWindowCloseHeadlessTests`, 15 passed; `EmbeddedPresenterHeadlessTests`, 11 passed; `ChapterGridResponsiveHeadlessTests`, 3 passed. The tests verify the compact two-row layout, clip switching, settings and tool Escape focus return, close-prompt size and localized button fit, and grid geometry. The test project was built from the copied current source before these runs. The updated screenshot checks do not replace the actual native desktop screenshot requirement in task 9.11. That task remains open because a narrow native window screenshot is still unavailable. The existing desktop automation surface has no window-resize operation; an edge drag returned `windowNotFoundAtPosition`, and macOS window tiling did not change the window size. The installed user ChapterTool process remained untouched.

## Task 9.11 Desktop Acceptance

The Release desktop app ran as an isolated macOS app with bundle ID `org.chaptertool.desktop.acceptance.final` and version `v23.31.0`. It loaded `tests/ChapterTool.Wasm.E2E/fixtures/minimal-ogm.txt` and reported two chapters in the clip selector. The workflow selected row 2, edited its name to `第二章 (edited)`, entered `return t + 1`, reviewed the candidate, and applied it. The row times changed from `00:00:00.000` and `00:00:12.500` to `00:00:01.000` and `00:00:13.500`. The TXT export is `artifacts/desktop-acceptance/chaptertool-release-final.txt` (104 bytes; SHA-256 `a13be6929155977d8fb47bd91be4fdc97e92e2b9511e3776ebfa28376c419a2c`). The temporary export beside the fixture was removed after copying the evidence file.

The native History tool opened and closed. Settings opened in Simplified Chinese and rendered its controls. A temporary save-directory draft was not saved. The separate Settings close prompt and the main-window close prompt were captured in Chinese. All three buttons fit on one row in each prompt. The Settings prompt is 380 DIP wide. The main-window prompt is 480 DIP wide and its Chinese body wraps to two lines. The prompts are separate native windows. Their widths do not span the display.

The native main window measured 760 by 628 DIP at its default and minimum supported width. Its compact toolbar rendered on two rows. The macOS title-bar zoom produced a 1512 by 886-DIP wide window. The default, narrow, and wide captures are `artifacts/desktop-acceptance/default-verified-final-native.png`, `narrow-verified-final-native.png`, and `wide-verified-final-native.png`. The default and narrow captures both show the 760-DIP minimum width. The Settings capture is `settings-readonly-final-native.png`. The Simplified Chinese loaded main view and close prompts are `main-chinese-ogm-final-native.png`, `main-close-dialog-chinese-native.png`, and `settings-close-dialog-chinese-native.png`. Each `*-native.png` file is a per-window capture with shadow and transparent padding; it does not include the desktop. The sizes and native bounds are in `artifacts/desktop-acceptance/window-bounds-final.txt`.

The isolated app processes and temporary wrappers were closed or removed. The installed user ChapterTool process was not used. The sequential Avalonia and Headless test results recorded for this change are 330 passed in `artifacts/unify-browser-with-shared-avalonia-ui/verification/a-tests-isolated-full.log` and 218 passed in `artifacts/unify-browser-with-shared-avalonia-ui/verification/ChapterTool.Avalonia.Headless.Tests-isolated-native-font-full.log`.

## Task 9.9 English Input and Page-Close Acceptance

The production E2E input cases run on the macOS ARM64 host against the prepared Release site. `main-diagnostics-layout.spec.ts` verifies that field undo and document undo use separate histories. It enters a chapter name with real keyboard events, commits it, uses the Mac Meta+Z alias to undo the document commit, and uses Meta+Shift+Z to redo it. It also verifies field-level undo and redo before commit. On non-Mac hosts, the same case uses Control+Z, Control+Y, and Control+Shift+Z.

`shortcut-hints-ux.spec.ts` verifies customized Ctrl+Alt+L and Ctrl+Alt+K actions, fixed Meta+O and Meta+S aliases, and `defaultPrevented` for handled shortcuts. It verifies that Ctrl+Z remains available to field editing. `unified-editing.spec.ts` B24 enters a multiline Lua preset with real keyboard input and applies the resulting candidate through the shared tool. `functional-parity.spec.ts` P09 denies clipboard writes with a browser `NotAllowedError` and verifies the visible failure status.

`page-close-warning.spec.ts` imports the fixed OGM fixture, edits and commits a chapter name, and asks the browser to close the dirty page. It receives the real `beforeunload` dialog, dismisses it, and verifies that the page remains open. It then creates a fresh page, repeats the real import and edit, accepts that page's dialog, and verifies that the page closes. Firefox does not show another dialog when the same canceled page is closed again, so the accept case uses a separate dirty page. The test first used Meta+A/Control+A to replace the name. That gesture did not commit through the Canvas editor. The test now uses Home, Shift+End, and typed input, matching the existing grid-edit acceptance path.

The revised page-close case passed against the prepared Release site in Chromium, Firefox, and WebKit on macOS ARM64. Firefox required `CFFIXED_USER_HOME=/tmp/chaptertool-firefox-userhome`; a normal launch of the installed Playwright Nightly binary exits with `Could not find profile folder`. TypeScript E2E type checking passed. WebKit emits the exact renderer message `WebGL: INVALID_ENUM: getParameter: invalid parameter name, WEBGL_debug_renderer_info not enabled` when this test explicitly closes its Canvas page. The E2E diagnostics fixture ignores only that exact message. It continues to fail on other console errors, page errors, failed requests, and HTTP errors. The complete Firefox matrix still did not run because of the normal launch failure.

The first full Release matrix ran before the latest E2E corrections. Its Chromium results showed the document/field undo case passing, while the shortcut remap case failed on a glyph-formatted shortcut value, P09 failed because the copy action was inside the collapsed More actions menu, and B24/B25 called the inline preview action instead of opening the Expression tool. The tests now accept the Mac glyph form, open the log More actions menu, and open the Expression tool from a localized DataGrid context-menu item. `MainView.axaml` binds that item to the existing `ExpressionCommand`; its label reuses `Tool.Expression.Title` in English, Chinese, and Japanese. The new context-menu command and the corrected shortcut, clipboard, and multiline-expression workflows still need Release E2E results after the next clean publish. Task 9.9 remains open.

The isolated Headless build for the new localized context-menu assertion failed with `AVLN9999` on three clean temporary output roots. `lsof` reported no owner for the unique UI assembly or symbols. A no-build run of the prior snapshot could not create the bundled Iosevka glyph typeface, so it does not verify the current menu source. No IDE, MSBuild, or Roslyn process was stopped. The browser matrix owner will verify the current source through the clean Release publish and real browser workflow.

## Current Stop Point (2026-11-01)

The user asked to stop implementation and record the current state. No further source fixes or test runs are authorized in this stop point. The partial results below supersede earlier matrix status where they differ.

OpenSpec reports 47 of 68 tasks complete. Task 7.1 and task 9.11 are complete. Tasks 8.3, 8.4, 9.1–9.10, 9.12–9.14, 10.1, 10.4, and 11.1 remain open. Tasks 11.2–11.4 remain intentionally unperformed because push, deployment, and archive were not requested.

The latest targeted browser run passed 12 of 12 cases across Chromium, Firefox, and WebKit. Firefox used `CFFIXED_USER_HOME=/tmp/chaptertool-firefox-userhome`. The run covers History popup selection, modal focus containment and return, P05 log export selection, and M03 tool opening. Its JUnit file is `artifacts/wasm-e2e/junit-history-final-target-r37-20261101.xml`.

The latest full browser matrix stopped at Chromium case 53 of 261 after the user asked to stop. The runner reported 33 passed, 1 skipped, and 208 not run. The JUnit file reports 16 failures, 3 errors, and 209 skipped; the skipped total includes the 208 cases not run. The recorded failures include exact-frame-rate history preview; P01–P04, P06–P07, P11–P12; narrow History; B04; main diagnostics undo; and several naming, width, load-menu, combined-options, 1000-row preview, preview-cancellation, and settings-draft cases. P04, P06, and P11 were errors. The first 53 cases ran only in Chromium. Firefox and WebKit did not start in this full matrix. JUnit and trace evidence are in `artifacts/wasm-e2e/junit-full-final-r38-20261101.xml` and `artifacts/wasm-e2e/results-full-final-r38-20261101/`.

The desktop task 9.11 passed in an isolated Release app. It verified OGM load, clip and row selection, cell editing, candidate preview and Apply, TXT export bytes, History open and close, and Settings. The exported file has 104 bytes and SHA-256 `a13be6929155977d8fb47bd91be4fdc97e92e2b9511e3776ebfa28376c419a2c`. Default, narrow, and wide screenshots and Chinese close-prompt screenshots are listed in the task 9.11 section above. The tested 760-DIP window shows a two-row toolbar. The Main close prompt is 480 DIP wide. The Settings close prompt is 380 DIP wide. Neither prompt spans the display.

The solution-level .NET test initially completed 1,686 tests: 1,679 passed, 6 failed, and 1 skipped. The six failures were Headless Iosevka font resolution errors. A build-graph change then isolated the `WasmBuildNative=true` and `false` UI variants and added explicit native UI references to Desktop, Avalonia tests, and Headless tests. A second solution test was stopped at the user's request after 1,562 tests had passed, 0 had failed, 1 had skipped, and Headless was still running. This partial run does not establish a solution-test pass. The build-graph changes are uncommitted and not fully verified. They are in `Directory.Build.props`, `src/ChapterTool.Avalonia/ChapterTool.Avalonia.csproj`, `tests/ChapterTool.Avalonia.Tests/ChapterTool.Avalonia.Tests.csproj`, and `tests/ChapterTool.Avalonia.Headless.Tests/ChapterTool.Avalonia.Headless.Tests.csproj`.

No Playwright runner, published-site server, or .NET build/test process remains active. No source or test files changed after the stop request. The current change remains unarchived. Do not mark task 10.4 complete from these partial results.

## Resumed Work (2026-11-01)

The user resumed implementation after the stop point above. The OpenSpec status is 48 of 68 tasks complete. No task checkbox was changed during the initial resume checks. `openspec validate "unify-browser-with-shared-avalonia-ui" --strict` and `git diff --check` pass.

The reported desktop layout was compared with the latest isolated Release captures and focused Headless assertions. At 760 DIP, the current main window uses two toolbar rows. The short clip selector in the loaded OGM screenshot is about 207 DIP wide. Long labels remain bounded to 288 DIP and use character ellipsis. The advanced options sit directly above the status strip. The main close prompt is 480 DIP wide; the Settings close prompt is 380 DIP wide. The three buttons fit on one row in both prompts, and the main prompt body wraps to two lines. Screenshots and native bounds are listed under Task 9.11 above. This comparison does not verify the user's installed app process; the reported layout should not be marked resolved for that process based only on the isolated Release evidence. The independent screenshot comparison is recorded in `artifacts/unify-browser-with-shared-avalonia-ui/verification/agent-layout-audit.md`.

The production startup and CI audit found no obvious missing wiring for saved settings, English startup, fonts, theme, frame display, shortcuts, dirty-page-close registration, or readiness/retry routing. Tasks 8.3 and 8.4 remain open because they still need a real browser startup failure/retry workflow and a real-event import/edit/download smoke on the prepared Release artifact. Details are in `artifacts/unify-browser-with-shared-avalonia-ui/verification/agent-composition-resume.md`.

The task 10.1 retirement audit found no remaining executable, project, CI, or test consumers for the removed Razor/WasmWorkspace implementation or generated browser locale JSON. The indexed `docs/tasks/expression-preview-interaction-design.md` has been reconciled with the shared Avalonia browser implementation and current English-only browser locale policy. Historical analysis files remain clearly labeled as historical. Task 10.1 remains open until the replacement E2E assertions pass against a current Release artifact. Audit and documentation review are recorded in `artifacts/unify-browser-with-shared-avalonia-ui/verification/agent-legacy-retirement-audit.md` and `artifacts/unify-browser-with-shared-avalonia-ui/verification/agent-doc-reconcile.md`.

The 9.12–9.14 audit found that the performance probe, cache suite, and CI command exist, but acceptance evidence is still pending for tasks 9.12 and 9.13. The 9.12 probe now measures required-font readiness separately from app readiness, records byte-load, glyph-decode, and font-collection registration durations, and records Resource Timing bytes plus actual same-origin response `Content-Length` totals. It checks decode plus registration against the existing 2,000 ms limit. Focused Headless font metrics and E2E TypeScript checks pass. The first instrumented browser startup exposed a telemetry interop bug: the JavaScript metric exporter returned `undefined` while its C# `JSImport` awaited a `Task`, which raised `NullReferenceException` and incorrectly showed a font-load failure. The export now returns a Promise, and an explicit optional `JSException` path prevents telemetry failure from changing font readiness. The final clean Release artifact passes font-artifact verification and a published-artifact startup smoke (1/1). Five complete performance samples then ran against each of two clean Release artifacts and completed the 1000-row edit, candidate Apply, and exported TXT checks. With `WasmRunWasmOpt=false`, app readiness was 2,519–2,589 ms against the 2,000 ms limit; cold transfer was 75,298,403 bytes against 50 MiB; warm transfer was 22,669,744 bytes against 1 MiB; last-row edit was 745–866 ms against 500 ms; and process-tree RSS was 1.376–1.480 GB against 1.25 GiB. FCP, font readiness/decode, import, Apply, history, and export passed. A separately cleaned `WasmRunWasmOpt=true` publish produced the identical native WebAssembly bytes and the same transfer totals. Its app readiness (2,438–2,598 ms), last-row edit (701–752 ms), and RSS (1.419–1.480 GB) also failed their existing limits. Task 9.12 remains open. Full measurements and diagnoses are in `artifacts/unify-browser-with-shared-avalonia-ui/verification/agent-performance-probe.md`; raw samples are in `artifacts/wasm-e2e/performance-acceptance-final-five-20261101.json` and `artifacts/wasm-e2e/performance-acceptance-performance-optimized-five-20261101.json`. Task 9.13 still needs Chromium and WebKit passes on the current prepared artifact. The original audit is in `artifacts/unify-browser-with-shared-avalonia-ui/verification/agent-perf-cache-audit.md`. For task 9.14, a focused preparation test changes a temporary font source, verifies a new content-derived URL and digest, and confirms the prior URL remains available with its original bytes. Focused and full preparation tests pass (1/1 and 4/4); details are in `artifacts/unify-browser-with-shared-avalonia-ui/verification/agent-font-invalidation.md`.

A full Chromium diagnostic run completed against the already prepared Release artifact at `artifacts/wasm-e2e/site/ChapterTool/`. It ran all 87 cases with no retries: 45 passed, 2 skipped, 23 failed, and 17 errored (12.7 minutes). The `index.html` SHA-256 is `151eb559e57e9d02d1e8d4d86e9922499aa8b4cc7e32380298085aea9fbd632c`; `deploy-info.txt` records `built_at=2026-11-01T06:25:59.593Z`. This artifact predates current source/layout work, so these results are diagnostic only. Several errors report missing current Canvas control IDs, while assertion failures include unresolved editing, candidate, history, and settings behaviors. The full case list and trace/JUnit paths are recorded in `artifacts/unify-browser-with-shared-avalonia-ui/verification/agent-browser-resume.md`. Rerun after a clean current-source publish before acceptance.

The resumed `dotnet test ChapterTool.slnx --no-restore` run first completed with 1,679 passed, 6 failed, and 1 skipped (exit 2). All six failures were Headless font-resolution failures for `fonts:chaptertool.browser`, including popup and context-menu cases. A standalone Headless project run reproduced the same failures: 213 passed, 6 failed, 0 skipped. The cause was shared Avalonia test state: one test registered a browser font collection globally without removing it, and another changed shared application font resources without restoring them. The tests now remove the collection and restore direct resource overrides; helper assertions read effective merged-resource defaults. The corrected Headless project passes 219/219, and the corrected full solution run passes 1,685 with 1 skipped and 0 failures (1,686 total, exit 0). Exact logs and the project-graph assessment are in `artifacts/unify-browser-with-shared-avalonia-ui/verification/agent-solution-tests-resume.md`.

Do not mark task 10.4 complete until the required post-deletion solution tests, clean Release publish, complete Chromium/Firefox/WebKit acceptance, persistent font-cache suite, host CI checks, and trim-warning dispositions all pass.

## Latest Focused Browser Run (2026-11-02)

A focused 26-case Chromium and WebKit run used the prepared Release site at `artifacts/wasm-e2e/site-layout-final/ChapterTool/`. JUnit ground truth records Chromium 5/13 passing and WebKit 6/13 passing, for 11/26 overall. No Firefox cases ran. In both engines, P11 settings validation, M04 output preferences and chapter templates, and B20/B22/B24 candidate and expression workflows passed. Chromium also passed P07 blocked-storage draft preservation. The remaining cases failed or errored: P02 cell editing and text undo; combined main options and the 1,000-row preview; M02 tool geometry/reachability, M05 long-expression scrolling, and M08 preset cancellation; and B19 sibling-history redo. Chromium also failed P07; WebKit passed it. Fixes remain in progress; this run does not close any OpenSpec task.

JUnit: `artifacts/wasm-e2e/junit-layout-final.xml`. Traces and failure screenshots: `artifacts/wasm-e2e/results-layout-final/`.
