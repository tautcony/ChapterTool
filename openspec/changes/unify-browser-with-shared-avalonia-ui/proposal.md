## Why

ChapterTool maintains separate Avalonia and Blazor presentation code for the same chapter workflows. Changes to editing, previews, history, settings, and localization need two implementations and repeated parity work.

Browser probes show that the current Avalonia views can execute portable workflows in Chromium and WebKit. They also expose gaps in accessibility, narrow layouts, modal hosting, fonts, and trimmed settings serialization. The migration must resolve the functional gaps before it replaces the deployed browser application. The user deferred browser accessibility to a separate follow-up on 2026-10-31.

## What Changes

- Make `ChapterTool.Avalonia.UI` the single visual UI and ViewModel owner for desktop and browser hosts.
- Replace the contents of `ChapterTool.Wasm` with an Avalonia Browser host on .NET 10. Keep its project identity and public Pages URL.
- Complete typed source loading, browser downloads, text-file input, settings storage, confirmations, and tool presentation through host ports.
- Share the tool catalog, theme application, localization resources, and bounded in-memory log projection.
- Preserve current portable workflows, exact timing, reviewed candidates, history, settings data, browser shortcuts, and modal behavior.
- Ship the initial browser interface in English only. Preserve Unicode chapter import and export as data behavior. Defer non-English browser UI and native Chinese/Japanese IME acceptance to a follow-up.
- Deliver browser text fonts as independent content-hash TTF/OTF files with font-only caching and network fallback. Keep Unicode imported-name rendering independent of the English-only interface.
- Require complete functional browser acceptance through real user events and observable results. Prefer semantic locators where available. Permit Canvas target lookup through stable shared control identities and current rendered bounds.
- Defer browser ARIA projection and screen-reader support to `accessibility-follow-up.md`. Preserve the known failure and shared automation metadata. Keyboard navigation, modal focus, input, and visible diagnostics remain functional requirements.
- **BREAKING:** Retire the internal Razor components, `WasmWorkspace` presentation state, browser JSON locale copies, and Blazor dependencies after acceptance. Core, CLI, Node.js, and persisted browser settings remain compatible.
- Keep the deployed Blazor host in service until the replacement artifact passes the complete acceptance matrix.

## Capabilities

### New Capabilities

- `shared-avalonia-browser-ui`: One Avalonia presentation across desktop and browser, portable host effects, trim-safe settings, multilingual fonts, and a gated browser cutover.

### Modified Capabilities

- `avalonia-host-composition`: Complete source-neutral loading, shared confirmation, and shared tool creation without desktop window dependencies.
- `wasm-browser-e2e`: Test Avalonia Browser Release output through real pointer, keyboard, file, and download events without weakening observable functional assertions.
- `wasm-modal-workflows`: Preserve the browser modal contract through an Avalonia in-view host and remove the requirement for a native HTML dialog implementation.

## Impact

The change affects `src/ChapterTool.Avalonia.UI`, desktop service composition, `src/ChapterTool.Wasm`, their tests, localization generation consumers, and browser packaging. `scripts/ci/run.py` remains the CI command owner. Pages must deploy the same artifact that passed browser acceptance.

`design.md` defines the target architecture and implementation sequence. `verification.md` records executed probes and their limits. `font-delivery.md` defines the verified external-font and cache design. `tasks.md` separates the completed feasibility investigation from implementation and cutover gates. The user authorized the browser accessibility deferral. This change retains the full functional acceptance scope. The deferral does not claim accessibility support or authorize deployment.
