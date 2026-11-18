## Context

See `proposal.md` for the problem and scope. See `verification.md` for executed evidence.

`ChapterTool.Avalonia.UI` already owns `MainView`, ViewModels, workflow coordinators, resources, and platform ports. Its project references Core and Contracts. The desktop host owns application startup and platform adapters. The browser host still owns a separate Blazor presentation and `WasmWorkspace`.

The shared code has incomplete portable boundaries:

- `MainWindowViewModel` does not pass the optional source loader to `LoadSaveWorkflow`.
- Template and Lua selection still returns local paths.
- `MainView.ConfirmSessionLossAsync` constructs a desktop window. It returns false in a browser host.
- `StandardToolCatalogFactory` and the theme service are in the desktop assembly despite using portable UI dependencies.
- The standard expression-tool factory closes `HostWindow` instead of using `CloseTool`.
- The embedded presenter supplies content without a complete modal lifecycle.
- Settings JSON uses reflection that fails in the trimmed browser publish.
- Default browser fonts do not cover the required CJK text.

The existing browser specifications require semantic accessibility, modal isolation, real key events, byte-level downloads, and layouts from 320 pixels upward. The user deferred browser semantic accessibility to a separate follow-up on 2026-10-31. This change must preserve all functional contracts, including keyboard navigation and modal focus.

## Goals / Non-Goals

**Goals:**

- Use the same visual controls, ViewModels, candidates, and history commands in desktop and browser hosts.
- Keep a single owner for each platform effect.
- Preserve the current browser URL, portable features, and version-one settings data.
- Make the replacement reviewable through production Release artifacts and observable workflows.

**Non-Goals:**

- Add mobile application projects. Shared views can support later hosts, but this change accepts desktop and browser only.
- Move CLI or Node.js onto a GUI dependency.
- Add a server, remote desktop rendering, external-process service, or browser filesystem emulation.
- Add document recovery or persistent edit history.
- Implement browser ARIA projection, screen-reader operation, or spoken validation announcements. Track these in `accessibility-follow-up.md`. Keep existing shared metadata and functional keyboard behavior.
- Introduce a second browser-specific visual interface or a permanent parallel frontend.
- Redesign the product beyond adaptations required for parity, responsive layout, and host capabilities.

## Decisions

### 1. Keep one shared presentation and two executable GUI hosts

The target graph is:

```text
Desktop host -------------------+
  native windows and effects    |
                               +--> ChapterTool.Avalonia.UI
Browser host -------------------+      views, ViewModels, workflows, resources
  browser lifecycle and effects                 |
                                               v
                                      Core and Contracts

CLI and Node.js ---------------------> Core and applicable Contracts
```

Keep `src/ChapterTool.Wasm` as the final browser host. Change its SDK to `Microsoft.NET.Sdk.WebAssembly`. Use `net10.0` with `RuntimeIdentifier=browser-wasm`, explicit browser platform annotations, and `Avalonia.Browser` aligned with the shared Avalonia version. This follows the existing Node host's SDK/TFM/RID separation. Use `ISingleViewApplicationLifetime` and `StartBrowserAppAsync`. Merge the shared resources and styles at application startup.

Keep native test projects on `net10.0`. They currently reference the browser assembly. A `net10.0` consumer cannot reference `net10.0-browser`; a local restore check reproduced `NU1201`. A second compiled check loaded a `net10.0` browser-WASM host assembly and executed its portable API from a native consumer. Task 2.2 must repeat the compatibility check with the actual shared UI dependencies. Task 8.2 must verify the complete production graph. Native tests must not execute JavaScript-only adapters.

Do not reference the desktop executable or Infrastructure from the browser host. Host composition must supply all required effects. A compiled reference check must enforce this boundary.

An independent browser host is preferred over embedding the editor inside Blazor. The application has no separate HTML product surface that needs Blazor routing. Embedding would retain another startup and lifecycle layer. Avalonia 12 also removed the old `Avalonia.Browser.Blazor` package. The supported embedding API is `AvaloniaView` in `Avalonia.Browser`.

Source: [Avalonia 12 browser changes](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes).

### 2. Complete the existing typed source boundary

Use `ChapterSourceDocument` throughout load, reload, append, and drop. Make the existing `IChapterSourceLoader` the required loading service in the shared composition. The desktop implementation accepts `LocalPathChapterSource`. The browser implementation accepts `BufferedChapterSource` and calls the portable Core import service.

Remove the optional source-loader fallback once callers migrate. Retire the path-only shared load interface when its remaining consumers have moved. Keep desktop path normalization in the desktop adapter.

The browser must retain the last successful source bytes for Reload. A canceled or failed new selection must preserve the current source, content, selection, and history. Load revisions must still reject stale completion. Append must use the captured current session.

The browser file adapter must enforce the Core 64 MiB limit before and after reading. It must report empty, oversized, denied, and failed reads to the UI. A canceled picker must remain distinct from a failed read. `BrowserChapterSourcePicker` is a starting point, but its convenience method currently discards read diagnostics.

Use browser file input and download fallbacks where native picker support differs. A hidden file input is a platform adapter, not a second visual UI. The feasibility probe verified this boundary in Chromium and WebKit. Avalonia `StorageProvider` can replace that implementation only after the same browser cases pass. Do not fabricate a physical path or retain the probe's filename-to-byte mapping in production.

### 3. Keep serialization and timing contracts stable

Keep the existing save service port for this migration. A browser save adapter must use the shared export service and `OutputTextEncodings`. It must preserve BOM bytes and output naming rules. It must ignore directory selection and use a browser download. Do not add a second output protocol solely for this cutover.

Guard shared directory resolution and status text by output capability. Browser output must not display a synthetic root directory such as `/`. Desktop directory allocation remains in the desktop save adapter.

The browser save result means that the download was handed to the browser. It does not establish that a user completed a disk write. Tests must capture the actual download and inspect its bytes. Dirty-state handling must keep the existing successful-export semantics.

Keep timestamp ticks and authoritative rational frame rates through candidates, cell edits, history, and serialization. An unchanged cell editor must preserve both ticks and the history cursor. Display preferences must not replay an expression or create a content revision.

### 4. Replace the remaining path-only text input

Add bounded text-document selection methods to the existing file picker boundary for templates and Lua files. Return a display name and decoded content, or use the existing buffered source representation. Use one shared decoding and validation path. Preserve current portable limits and UTF-8 error behavior.

Move path reads out of the shared template reader, expression session adapter, and expression tool ViewModel. Desktop adapters can read paths. Browser adapters must read selected bytes. Invalid files must leave the current template or expression intact and show a diagnostic.

### 5. Share tool creation and separate its presentation

Move the standard tool catalog and portable theme application service into the shared UI assembly. Move the bounded in-memory log projection into a shared owner without adding desktop sinks to the browser. Keep desktop file logging and telemetry in the desktop composition.

Use the same catalog descriptors and tool ViewModels in both hosts. Inject `CloseTool` in every factory that needs to dismiss its surface. Move desktop-window context and the window-specific settings confirmation service into desktop code. Shared tool context must not require a `Window`.

The browser presenter must provide an opaque surface, title, close action, bounded body, and reachable footer. Opening a modal tool must disable background document commands, file drops, and focus traversal. Escape must close or cancel the active tool according to its draft rules. Close must restore the opener's focus. Switching tools must resolve any active draft first.

Keep the current embedded content implementation as an implementation aid. It is not the completed browser modal host. The probe showed transparent settings content over the chapter table and toolbar. The standard settings and preview views also depend on host-level dismissal controls.

Use the same confirmation contract for session replacement and settings Save, Discard, and Cancel. The desktop host can show a native window. The browser host must show a shared in-view confirmation. A failed save or newer content must keep the active session open.

Browser page close has different limits. Register a synchronous `beforeunload` warning only while the current session requires protection. Do not promise asynchronous export or a custom three-way dialog after tab close begins. Explicit in-app replacement continues to use the full shared confirmation flow.

### 6. Defer browser accessibility and retain functional acceptance

The user authorized this scope change on 2026-10-31. Browser ARIA-tree projection and screen-reader acceptance are a separate follow-up. Their known failure does not stop this migration. [accessibility-follow-up.md](accessibility-follow-up.md) records the missing capability and future acceptance. The [failed investigation](verification.md#task-21-accessibility-gate-result) remains valid evidence. It is not an accessibility pass.

Current acceptance must prove all portable functionality through the actual shared controls. Use real browser pointer and keyboard events, file selection/drop, and downloaded bytes. Prefer roles and labels when the host exposes them. Canvas tests may use stable shared control identities and current rendered bounds to choose pointer targets.

If required, add a bounded read-only layout observation bridge to the browser acceptance host. It may report attached controls, cell identities, current bounds, displayed values, visibility, enabled state, and current focus. It must use the existing shared control tree. It must not implement business rules, create another document model, invoke commands, change selection, set text, or mutate ViewModels. Test actions must still pass through real browser events.

Resolve target geometry again after resize, scrolling, localization, modal changes, and virtualization. Reject ambiguous, detached, clipped, or offscreen targets. Check real hit targets and outcomes. Geometry obtained from observation is not itself a layout assertion. In particular, compare expected viewport/footer bounds and verify that clicks reach the intended control without bypassing an overlay. Avoid fixed viewport coordinates and fixed waits in the maintained suite.

File input and the active native text-input proxy may use normal DOM locators. A text input value alone does not prove a committed edit. Verify blur/Enter/Tab/Escape, document history, and actual export bytes. Keep English input, shortcut default-cancellation, modal isolation, visible diagnostics, and focus return in the current functional matrix. Track native CJK IME in `internationalization-follow-up.md`.

Preserve accessible names and automation peers in the shared code. Do not implement a hidden HTML frontend or label a Canvas observation bridge as screen-reader support. The functional release evidence must state the deferred browser accessibility limitation.

### 7. Use browser-safe settings serialization and font defaults

Preserve `chaptertool.wasm.settings`, schema version `1`, camel-case fields, and application, theme, font, and shortcut values. Add source-generated JSON metadata for the shared settings types. The current Infrastructure context also contains ffprobe types, so the browser must not reference it. Keep portable settings metadata separate from media-probe metadata.

Validate existing browser documents with and without shortcuts through the generated codec. Loading must not rewrite storage. Storage denial and invalid data must not prevent import, edit, or download. A failed settings Save must retain the draft and saved snapshot and show the failure.

Do not enable JSON reflection globally or disable trimming to conceal the failure. The probe reproduced `JsonSerializerIsReflectionDisabled` through the public codec API in a Release browser runtime.

Initialize the browser with English AXAML resources, theme, font, frame display, and shortcuts before publishing the readiness marker. Keep desktop language selection and shared AXAML locales available to desktop consumers. Remove generated browser JSON locales and their obsolete generation checks only after their consumers are removed. Keep CLI localization separate. Update durable localization guidance at that point. Unicode chapter names remain valid content and must not be rewritten when the browser uses English labels.

Publish browser text fonts as independent content-hash `.ttf` or `.otf` files. Download and register their streams with the Avalonia font manager before the shared UI needs them. Use a font-only Cache Storage adapter with network fallback. Keep canonical font preferences independent of URLs and application versions. Do not introduce a Service Worker for this purpose.

The follow-up probe verified direct TTF and OTF registration, font reuse across changed application modules, browser restart, and denied-cache fallback in persistent Chromium and WebKit profiles. HTTP caching alone did not retain every font in the ephemeral test profiles. Embedded assemblies can also be cached; independent files remove font invalidation from unrelated assembly changes.

[font-delivery.md](font-delivery.md) defines asset ownership, startup order, API and interop details, cache lifecycle, deployment policy, evidence, and remaining acceptance. The production family choices, region-correct Japanese forms, full coverage, and cold-load budget remain unverified.

Source: [Avalonia custom fonts and browser limitations](https://docs.avaloniaui.net/docs/styling/custom-fonts).

### 8. Adapt shared layout and browser input

Keep the four workflow zones. Reflow the top toolbar and selectors at narrow widths. Keep required actions reachable at 320, 390, and 520 pixels. At short heights, allow the appropriate content region to scroll. A fixed desktop minimum width must not crop a browser canvas.

Move expression-editor window-height changes into the desktop wrapper. The browser must accommodate editor expansion through layout and scrolling. Shared controls must not resize a desktop window as a side effect of expansion.

Preserve DataGrid minimum column widths, useful name space, one-line times, and readable frame decimals. An explicit horizontal grid scrollbar is acceptable. Cropped load, history, settings, or FPS controls are not acceptable. Verify normal, editor, and preview cells in empty, valid, invalid, pending, and stale states.

Keep the shared shortcut catalog and routing. Add a browser event adapter only where browser default cancellation and platform detection require it. That adapter must derive its active mapping from the shared catalog. It must not implement a second action dispatcher.

The probe required `Control+A` for field selection on macOS browser builds. `Meta+A` inserted text into the field. One `Ctrl+Y` sequence after a save-button focus transition did not redo; a grid-focused `Ctrl+Shift+Z` sequence did. These results require focused regression tests for both defaults and fixed aliases. They do not establish Mac editor parity.

Verify real browser key events, `defaultPrevented`, text undo, document undo, editor composition, selection, multiline input, clipboard permissions, and modal ownership using English text input. Native Chinese and Japanese IME acceptance is outside this English-only browser release and is tracked in `internationalization-follow-up.md`. Synthetic committed Unicode text is not IME evidence.

### 9. Preserve test outcomes and publish one tested artifact

Use the existing test projects:

| Owner | Responsibility after migration |
| --- | --- |
| `ChapterTool.Avalonia.Tests` | Shared ViewModels, workflows, capabilities, settings codec, candidate and history rules |
| `ChapterTool.Avalonia.Headless.Tests` | Shared rendered controls, editing, modal state, focus, responsive layout, localization |
| `ChapterTool.Wasm.Tests` | Browser adapters, capability composition, byte input, encoding, settings failure and compatibility |
| `ChapterTool.Wasm.E2E` | Actual Release browser startup, real-event Canvas interactions, file boundaries, keys, downloads, and persistence |
| Existing desktop adapter tests | Local paths, directory output, native windows, startup source, external tools |

Port current assertions and fixed export fixtures. Remove only tests whose old presentation type has no remaining owner. Replace `PortableUiParityTests` with shared workflow tests and two-host adapter checks. Do not remove its tick, history, or export assertions.

Keep Headless in its separate process. Run .NET test projects sequentially. Use real browser events and production-visible outcomes. Follow decision 6 for Canvas target lookup. The exploratory fixed-coordinate probe is not the maintained E2E design.

Keep CI commands in `scripts/ci/run.py`. Update its browser project publish settings, preparation checks, and affected-consumer routing. The current preparation script requires Blazor-specific CSS and JavaScript assets. Replace those requirements with actual browser-host assets. Preserve missing-asset 404 behavior and the `/ChapterTool/` base path.

Pages must reuse the prepared artifact that passed required browser jobs. Preserve the generated Core API docs under `/ChapterTool/docs/`. Confirm the real host's compression and caching behavior. Pre-generated `.br` files alone do not prove compressed delivery.

## Risks / Trade-offs

- [Missing browser accessibility tree] -> Track the known limitation in the separate follow-up. Preserve shared metadata. Complete functional browser acceptance with real events and current rendered target geometry.
- [Font and renderer download cost] -> Use independent hash-addressed fonts and the verified font cache path. Select final font families and measure cold transfer, warm transfer, decode time, and memory separately.
- [Incomplete modal ownership] -> Build one host-level lifecycle with opaque content, focus isolation, confirmation, and close callbacks. Verify every catalog tool.
- [Browser key and IME differences] -> Test field input and document actions separately on each engine and OS convention.
- [Trim warnings in settings, text formatting, frame presentation, and DataGrid] -> Use generated metadata or compiled bindings where owned. Capture remaining package warnings and prove their affected runtime workflows.
- [Browser and desktop regress together] -> Run the shared Headless and desktop adapter suites before the browser switch. Verify an actual desktop window and import/edit/save flow.
- [Parallel implementations persist] -> Keep the existing deployment artifact during development. Remove the old source implementation in the accepted cutover change. Keep no permanent feature flag between two UIs.

## Migration Plan

### Phase 0: Resolve the remaining feasibility gates

The package, rendering, file-input, editing, expression, history-navigation, and download probes are complete. The 1000-row Chromium workflow is also complete. Their limits are in `verification.md`. Preliminary probe startup results are not production-host acceptance.

Independent font delivery and cache reuse are also proven in local persistent browser profiles. Browser accessibility is now deferred. Next complete the actual package-graph proof and preliminary native input on the bounded probe. Capture the acceptance inventory, final font-set choice, baseline measurement protocol, and numeric release limits before broad migration. Rerun native input, settings, and performance acceptance through the completed production host in section 9 of `tasks.md`. Do not classify the current loopback readiness marker as a performance acceptance result.

### Phase 1: Complete shared boundaries while preserving desktop behavior

Connect typed source loading. Add text-document input and shared confirmation. Move portable tool creation and resources to their final owner. Keep each production service instance within its host composition lifetime. Complete the shared modal and layout behavior. Update focused tests as each boundary changes.

### Phase 2: Compose the production browser host

Implement the browser adapters and the same `MainView`. Use the browser capability values. Complete settings initialization, file/drop handling, output, logs, clipboard, font fallback, and page-close warning.

Map and rehome native test assertions before switching the SDK. Then change the bootstrap, target framework/runtime settings, and any remaining old-type references in one work item. Verify native tests, desktop build, and a clean browser startup before continuing. No intermediate state with an incompatible or uncompilable test graph can close that task.

Update deployment-shaped preparation before full browser acceptance. The new host must provide its own initialization and real-event import/edit/download smoke. Inactive legacy files can remain until acceptance; they must not supply another running frontend. Their deletion must include final build and test checks.

For comparison, use the prior Blazor deployment artifact or another checkout. Do not introduce a second long-lived browser project into the solution.

### Phase 3: Verify and retire the duplicate presentation

Port browser E2E interactions and retain all behavior assertions. Run Chromium, Firefox, and WebKit acceptance without retries. Verify actual desktop startup and import/edit/save. Remove Razor components, `WasmWorkspace*` presentation files, Blazor dependencies, duplicate locale JSON, and obsolete CSS and JavaScript.

Keep the Core fixtures and reusable browser boundary tests. Remove dead test dependencies on old presentation types. Update README files, code maps, localization guidance, and test ownership. Strictly validate the change and all specifications after synchronization and archive.

### Phase 4: Deploy and retain rollback

Deploy only after all required jobs pass for the exact commit. Upload the tested prepared site without rebuilding it. Keep the preceding tested Pages artifact and its source SHA for rollback. The storage schema remains compatible, so rollback must not require a settings rewrite.

If browser acceptance or deployed smoke fails, keep or restore the previous artifact. Do not restore two UI implementations in the new source tree. Record the user-authorized accessibility deferral and the known limitation in the release evidence. It does not waive any functional gate.

## Acceptance Matrix

| Area | Required evidence before cutover |
| --- | --- |
| Composition | Shared assembly boundary, one service graph per host, no desktop or Infrastructure reference from browser |
| Sources | All current portable formats, real file selection, drop, Reload, MPLS append, size limits, cancellation, failed and stale loads |
| Editing | Name, time, frame, selection, insert/delete, unchanged editor, rational-rate provenance, retained branches |
| Candidates | Naming, numbering, templates, Lua, FPS and shifts; exact Apply; invalid, canceled, and stale candidates; no replay |
| Export | Every current format, file names, UTF-8/UTF-16, BOM, XML language, preview consistency, failures |
| Settings | Existing schema-one data, no-shortcuts data, themes/fonts, live drafts, Save/Discard/Cancel, denied storage, reload |
| Tools | Preview, history, settings, expression, naming, zones, shift, logs, and available related-media information |
| Input | Real English keyboard input, shortcuts and default cancellation, field undo, document undo/redo, clipboard denial |
| Functional navigation and diagnostics | Real keyboard/pointer operation, visible errors, modal containment and focus return |
| Deferred browser accessibility | Separate follow-up; ARIA roles/names/values, validation announcements, and screen-reader operation do not gate this change |
| Layout | 320x640, 390x844, 520x600, 844x390, 1280x800, 1920x1080; all candidate states; English interface |
| Scale | 1000-row import, scroll, edit, candidate Apply, history, export; recorded interaction and memory measurements |
| Hosting | Clean Release, `/ChapterTool/`, framework assets, 404s, API docs, actual transfer/compression, tested artifact identity |
| Desktop | Real window, source load, selection, cell edit, candidate, save, native tools, current tests |

Current evidence does not mark this matrix complete. The target architecture is supported by the executed probes. Production cutover remains blocked on the recorded unmet gates.

## Task Execution Review

[task-review.md](task-review.md) records the task audit and target-framework checks. `tasks.md` now separates feasibility gates, shared contracts, browser effects, font delivery, atomic bootstrap conversion, production acceptance, and source retirement. The task list now follows the user-authorized functional-first scope. Its accessibility deferral is documented, not passed. Input and other functional gates remain mandatory.
