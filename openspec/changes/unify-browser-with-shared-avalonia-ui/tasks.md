## Execution rules

This list separates local feasibility evidence from production implementation. Checked items in section 1 establish feasibility only. Task 2.1 records an authorized scope decision. Neither establishes production acceptance.

- The user deferred browser accessibility on 2026-10-31. ARIA projection and screen-reader support are a separate follow-up in `accessibility-follow-up.md`. Their known failure does not block functional implementation or functional acceptance in this change.
- The user scoped the initial browser interface to English on 2026-10-31. Native Chinese/Japanese IME and non-English browser UI acceptance move to `internationalization-follow-up.md`. Task 2.6 records this scope decision; its checkbox does not claim those checks passed. Unicode chapter data remains supported.
- Browser tests must use real pointer, keyboard, file, and download events. Prefer roles where available. For Canvas controls, resolve targets from current rendered bounds and stable shared control identities. A read-only layout observation bridge may locate controls and inspect UI state. It must not dispatch commands, mutate ViewModels, or supply another frontend.
- Preserve keyboard navigation, visible focus, modal containment/return, diagnostics, and existing shared automation metadata. These functional requirements remain in scope.
- Complete section 2 before sections 3 through 7. Those sections can overlap only after their stated dependencies are satisfied.
- Complete section 8 before production browser acceptance in section 9. Preliminary probe results do not close section 9.
- Finish section 9 before retiring the old presentation in 10.1. Validate the final cleaned tree before release.
- Each task must deliver its stated change and verification. Keep a failed or unavailable check unchecked and record its blocker.
- Run .NET test projects sequentially. Keep Headless in its separate process. Use actual browser events and downloaded bytes for browser boundaries.
- Native tests can call portable policies through fake browser ports. They must not claim to execute JavaScript or browser-only APIs.
- Section 11 records operational work. Planning or local implementation does not authorize a push, deployment, or archive. Execute those actions when requested.

Test-owner abbreviations used below:

| Label | Owner |
| --- | --- |
| A | `tests/ChapterTool.Avalonia.Tests` |
| H | `tests/ChapterTool.Avalonia.Headless.Tests` |
| W | `tests/ChapterTool.Wasm.Tests` |
| E | `tests/ChapterTool.Wasm.E2E` |
| CI | `scripts/ci/run.py` and `scripts/ci/tests` |

## 1. Completed feasibility investigation

- [x] 1.1 Publish a local browser probe against the actual shared UI and package set; record Release output and warnings in `verification.md`.
- [x] 1.2 Verify real file import, exact name edit, expression Apply, Undo, Redo, and downloaded content in Chromium and WebKit; retain output files and screenshots.
- [x] 1.3 Verify the 1000-row Chromium workflow and run the relevant shared and isolated Headless tests; record the 10 and 3 passing tests.
- [x] 1.4 Record missing accessibility semantics, font adaptation, narrow and modal layout failures, trimmed codec failure, keyboard limits, and clean artifact sizes.
- [x] 1.5 Verify independent TTF/OTF stream registration and font-only cache reuse across compiled application updates and browser restart in persistent Chromium and WebKit profiles; verify denied-cache network fallback and record the evidence in `font-delivery.md`.

## 2. Close feasibility gates and capture the acceptance baseline

- [x] 2.1 Record the failed accessibility investigation and the user-authorized deferral. Move browser ARIA projection, validation announcements, and screen-reader acceptance to `accessibility-follow-up.md`. Define the real-event Canvas testing policy and remove accessibility-only prerequisites from this change. Preserve the failed evidence in `verification.md`; this checkbox records scope handling, not an accessibility pass.
- [x] 2.2 Verify the selected `net10.0` plus `browser-wasm` RID project shape with the actual shared UI packages in the pre-cutover probe. Verify that a native `net10.0` consumer executes a portable API and that the browser renders `MainView`. Record the recipe in `verification.md`; repeat it for the production graph in 8.2. Do not change native test projects into browser executables.
- [x] 2.3 Create `acceptance-map.md` in this change. Map existing A/W test groups, every E spec file, fixed export fixtures, and each design acceptance area to a retained or replacement test owner. Capture the old Blazor source SHA, tested publish, and native/browser test inventory. Every retired assertion must have a named replacement before section 8.
- [x] 2.4 Select the production redistributable UI, monospace, and CJK font set. Record files, licenses, family names, fallback order, and measured bytes in `font-delivery.md`. Verify three-locale UI text, imported names, and Japanese glyph forms through rendered samples.
- [x] 2.5 Define and run the baseline performance protocol. Record device/OS, browser, network profile, cache state, sample count, readiness/first-paint definitions, 1000-row actions, memory metric, and numeric release limits. Store baseline results and the chosen limits with the acceptance map. Candidate acceptance occurs in 9.12.
- [x] 2.6 Record the user-authorized English-only browser interface scope in `internationalization-follow-up.md`. Defer pre-cutover Chinese/Japanese IME feasibility to that follow-up. This checkbox records scope handling, not an IME, multiline, shortcut, undo, or clipboard pass; verify current English input through production adapters in 9.9.

## 3. Complete source and confirmation contracts

Dependencies: section 2. Existing desktop callers and affected native tests must migrate with each changed contract.

- [x] 3.1 Make `IChapterSourceLoader` required in `AvaloniaHostComposition`, `MainWindowViewModel`, and `LoadSaveWorkflow`. Adapt the desktop runtime loader and current callers in the same change. Remove the optional fallback and retire the shared path-only port after its consumers move. Verify local-path import and injected buffered loading in A, desktop composition in H, and unsupported source-kind diagnostics.
- [x] 3.2 Connect retained source documents to Reload and MPLS append without a path fallback. Verify in A that canceled/failed replacement preserves source, selection, content, and history; stale load/append completion must not publish into a newer session.
- [x] 3.3 Add bounded content-based template selection to the picker contract and desktop adapter. Remove shared template path reads. Verify valid preview, cancellation, empty input, decoding failure, and restoration of the preceding template in A/H.
- [x] 3.4 Add bounded content-based Lua selection to the picker and expression-session contracts. Remove shared expression file reads. Verify main-editor and tool-editor loading, positioned diagnostics, cancellation, invalid UTF-8, and retained prior drafts in A/H.
- [x] 3.5 Add host-neutral session-replacement and settings-close requests/results. Adapt desktop confirmation and move window-specific confirmation types to the desktop host. Verify Continue/Cancel and Save/Discard/Cancel, failed-save retention, and newer-content rechecks in A/H.
- [x] 3.6 Apply output capability rules to directory resolution and status. Keep the existing save port and desktop filename allocation. Verify in A that browser mode has no synthetic local directory and that desktop configured, override, and source-directory behavior remains unchanged.

## 4. Establish the shared presentation owners

Dependencies: section 3 for changed ports. Preserve existing desktop behavior during these moves.

- [x] 4.1 Move the standard tool catalog to the shared UI and remove shared `HostWindow` dependencies. Use `CloseTool` for every dismissing factory. Verify tool IDs, requests, close callbacks, refresh/reuse policy, and disposal in A/H.
- [x] 4.2 Move portable theme application to the shared UI. Keep desktop system-font enumeration in the desktop host. Verify theme switching and canonical font preferences through A/H without adding a browser or Infrastructure assembly dependency.
- [x] 4.3 Move the bounded in-memory log projection to its shared owner. Keep desktop sinks and telemetry in desktop composition. Verify severity/text filtering, selection after eviction, bounded retention, and shared log identity in A/H.
- [x] 4.4 Add source-generated settings metadata in a portable owner and migrate `BrowserSettingsCodec`. Keep ffprobe metadata in Infrastructure. Verify version-one documents with/without shortcuts, no write on read, and a successful trimmed Release public-API round-trip. Record the Release result rather than relying only on native tests.
- [x] 4.5 Replace the owned frame-presentation reflection bindings with compiled bindings where required by the trimmed host. Verify normal, editor, and candidate frame values in H and a trimmed browser probe; preserve exact tick and display assertions.
- [x] 4.6 Fix the owned text-tool JSON formatting path for trimming. Verify JSON formatting, format switching, refresh, and copy through its public ViewModel and a trimmed Release probe.
- [x] 4.7 Inventory the remaining DataGrid/package trim warnings and exercise each affected grid path in a Release probe. Record a bounded package fix or justified warning disposition. Do not disable trimming or warnings globally to close this task.
- [x] 4.8 Validate both GUI composition boundaries and lifetime ownership. Add compiled-reference and service-identity checks in A/H. Verify one workspace/service graph per host, repeated disposal, and absence of desktop, Infrastructure, or CLI references from shared UI and browser composition.

## 5. Complete shared modal and responsive behavior

Dependencies: 3.5 and 4.1 for tool presentation. Use H for deterministic interaction before production browser checks.

- [x] 5.1 Build the in-view tool frame with an opaque body, accessible title, close action, bounded scrolling body, and reachable footer. Verify wide, narrow, and short geometry and real close-button hit targets in H. Preview and settings must not show the main grid through their content.
- [x] 5.2 Implement active-modal focus containment, opener focus return, and background command/drop isolation. Verify Tab/Shift+Tab, Escape from focused inputs, blocked document shortcuts, and blocked drops in H. Preserve field-level editing within the tool.
- [x] 5.3 Integrate the confirmation requests with the embedded host. Verify changed-settings Save/Discard/Cancel, failed Save, tool switching, expression Apply/Cancel, and session replacement in A/H. Canceled or failed operations must preserve the draft and active surface.
- [x] 5.4 Reflow the top toolbar/selectors at narrow widths and move expression-driven window-height changes to the desktop wrapper. Verify all top actions remain reachable at 320, 390, and 520 pixels and that browser-style editor expansion uses layout/scrolling in H.
- [x] 5.5 Adapt the bottom options layout, numeric control widths, and candidate actions. Verify label/control alignment and reachable apply/discard actions at six design viewports and three locales in H, including empty, valid, invalid, pending, and stale states.
- [x] 5.6 Adapt grid column bounds and normal/editor/preview cells without resetting user column widths. Verify one-line times, intact frame decimals, name width, editor bounds, and explicit grid scrolling at six design viewports and three locales in H.

## 6. Implement browser platform adapters

Dependencies: sections 3 and 4. Adapter policy tests belong in W. JavaScript boundary modules can be exercised independently; production-host integration is accepted in sections 8 and 9.

- [x] 6.1 Implement the browser file-access, source-loader, and text-picker adapters through the typed ports. Verify in W the 64 MiB checks before/after read, empty/denied reads, cancellation versus failure, retained buffers, Reload, append, and template/Lua decoding. Avoid the probe's filename dictionary and base64 whole-file bridge.
- [x] 6.2 Implement the browser save/download adapter with shared serialization, source-based filename rules, encoding, and BOM. Verify every format against fixed expected bytes in W, including XML, UTF-16, Unicode names, and no replay of an applied transform. Verify successful handoff does not claim a completed disk write.
- [x] 6.3 Implement the settings storage adapter and aggregate update behavior. Verify current storage key/schema, compatible old documents, invalid data, denied reads/writes, draft retention, and no startup rewrite in W. A failed settings Save must leave editing and download available.
- [x] 6.4 Implement browser clipboard permission handling and explicit unavailable shell/process/font-enumeration effects. Verify capability values, hidden or disabled actions, localized reasons, and denied clipboard outcomes in W/A. Do not register desktop effect implementations.
- [x] 6.5 Implement browser log export and connect the shared bounded log projection. Verify captured filtered JSON/CSV membership, quoting, Unicode, inspector eviction, and real download parameters in W. Keep file logs and telemetry absent from the browser graph.
- [x] 6.6 Implement browser key-default handling from the active shared mapping. Verify deliverable/reserved gesture policy in W and command routing/editor scopes in A/H. Do not add another document-action dispatcher. Real event/default cancellation acceptance is 9.9.
- [x] 6.7 Implement the browser dirty-session page-close boundary. Verify handler registration/removal as session state changes in W. Limit tab-close behavior to the platform warning; explicit in-app replacement continues to use the full confirmation workflow. Verify actual events in 9.9.

## 7. Implement independent font delivery

Dependencies: 2.4 for approved files and 4.4 for any release-manifest decoding. Use the API and cache design in `font-delivery.md`.

- [x] 7.1 Add deterministic font asset/manifest preparation to the publish path. Verify content-derived URLs, family/style metadata, lengths/digests, licenses, base-path resolution, retained rollback files, and absence of a second embedded copy of those fonts in a clean artifact.
- [x] 7.2 Implement the font-only Cache Storage byte adapter with typed-array interop and network fallback. Verify byte/cache policy through W and the JavaScript module through an isolated browser boundary check: hit/miss, concurrent same-URL loads, denied open/read/write, and quota failure. Cache only declared fonts and never key its lifetime by application version.
- [x] 7.3 Register validated streams and canonical-name mappings through the browser-owned font collection. Verify TTF/OTF family lookup, fallback, one registration per face, and temporary stream/JS-reference disposal through focused tests or the pre-cutover Release probe. Production integration is 8.3 and 9.13.
- [x] 7.4 Implement the required/optional font-load coordinator. Verify its readiness, Retry, and retained-preference transitions in W/A/H without a production bootstrap. Keep document/history unchanged. Connect it in 8.3 and accept rendered row/candidate refresh in 9.7 and 9.13.
## 8. Switch the production browser bootstrap atomically

Dependencies: sections 3 through 7. Keep the prior deployed Blazor artifact available. These tasks do not deploy the new host.

- [x] 8.1 Rehome native tests according to `acceptance-map.md` before changing the browser SDK. Move shared behavior assertions into A and adapter assertions into W; migrate old component tests to the shared modal owner. Verify A/W/H and all affected project references remain compilable while the old host still exists. Preserve fixed fixtures and exact timing/history assertions.
- [x] 8.2 Change `ChapterTool.Wasm` to `Microsoft.NET.Sdk.WebAssembly`, `net10.0`, and `browser-wasm`; add the production Avalonia bootstrap/resources. Keep existing shared automation metadata; do not require a browser semantic-tree implementation in this work item. Migrate every remaining old-type/test reference in the same work item. Restore once, then verify native A/W tests, desktop build, clean browser Release publish, and actual startup at `/` and `/ChapterTool/`. A half-switched project graph cannot close this task.
- [ ] 8.3 Complete production startup composition for settings, fonts, language, theme, frame display, shortcuts, and event registration. Verify saved initial values and ready/error/retry transitions through W and a real browser startup. Readiness must follow initialization and must not wait for a user import. Inactive legacy files must not provide a second running frontend.
- [ ] 8.4 Update Pages-shaped preparation and browser publish/serve commands in CI for the new asset set. Verify the actual prepared Release site at `/ChapterTool/`, API docs, missing-asset 404s, and a real-event import/edit/download smoke. Add the bounded read-only Canvas locator support if needed; verify unique live targets, clipped/offscreen rejection, viewport coordinate mapping, and no command or state-mutation exports. Keep source retirement in 10.1.

## 9. Accept the production workflows

Dependencies: section 8. Port E interactions through the real-event policy above. Retain every functional outcome in `acceptance-map.md`. Run cases against the actual prepared Release output. Keep browser accessibility-only checks in the separate follow-up.

- [ ] 9.1 Accept source workflows in E: all current portable formats, real picker/drop, Reload, MPLS append, size/decoding/read errors, canceled replacement, and stale completion. Verify failed operations preserve the current source, document, selection, and history.
- [ ] 9.2 Accept grid editing in E. Verify time/name/frame commits, blur/Enter/Tab/Escape, unchanged ticks/history, invalid drafts, selection retention, insert/delete, and rational-rate provenance against retained fixtures.
- [ ] 9.3 Accept content candidates in E. Verify naming, numbering, templates, Lua, FPS conversion, and shifts; exact reviewed Apply, cancellation, stale rejection, display-only changes, and no expression replay must retain their existing assertions.
- [ ] 9.4 Accept history inspection and navigation in E. Verify root/detail selection does not move the cursor, explicit restore, retained branches, alternate redo choice, and complete before/after details.
- [ ] 9.5 Accept preview and download in E. Verify every export format, source-based filenames, XML language, Unicode, UTF-8/UTF-16/BOM bytes, failure behavior, and consistency with the committed snapshot and fixed expected files.
- [ ] 9.6 Accept the shared modal catalog in E. Open and close preview, history, expression, naming, zones, shift, and available related-media information. Verify focus return, Escape, background isolation, reachable footers, and draft Apply/Cancel for each applicable tool.
- [ ] 9.7 Accept settings in E. Verify valid live drafts, saved reload, Save/Discard/Cancel, failure retention, English interface startup, appearance/font/frame/shortcut restoration, and storage-denied editing/download. Keep the existing version-one language field compatible.
- [ ] 9.8 Accept logs in E. Verify severity/text filtering, explicit inspection, eviction, copy permissions, and a real captured filtered JSON/CSV download with Unicode and quoted fields.
- [ ] 9.9 Rerun real English input acceptance through production adapters. Verify multiline input on a named OS/browser, Mac aliases, Ctrl+Y/Ctrl+Shift+Z, field undo, document undo, customized mappings, `defaultPrevented`, clipboard denial, and dirty-tab-close behavior. Native Chinese/Japanese IME acceptance belongs to `internationalization-follow-up.md`.
- [ ] 9.10 Accept functional layout, navigation, and diagnostics in E. Verify keyboard focus containment/return, visible validation feedback, six design viewports, the English interface, and all candidate states. Retain default/wide/narrow screenshots under `artifacts/` and behavior assertions for bounds and real hit targets. ARIA-tree and screen-reader checks belong to `accessibility-follow-up.md`.
- [x] 9.11 Accept an actual desktop window after the shared changes. Verify source load, clip/row selection, cell edit, candidate Apply, save bytes, native tool close, and settings. Run affected A/H tests sequentially and retain default/wide/narrow screenshots.
- [ ] 9.12 Measure the candidate with the protocol and numeric limits from 2.5. Compare cold/warm startup, actual network bytes, font decode time, 1000-row interactions, and memory with the pinned baseline. Record pass/failure per limit; a loopback readiness mark or an undocumented budget cannot close this task.

- [ ] 9.13 Add the isolated persistent-profile cache suite and CI command against the production browser artifact. Verify cold load, warm reuse, changed application module with unchanged fonts, browser restart, and denied-cache fallback in Chromium and WebKit using server-request counts and rendered/download outcomes.
- [x] 9.14 Add font invalidation/recovery cases to the production font suite. Verify changed font bytes use a new URL, corrupt entries are replaced through the declared network URL, and supported rollback font URLs remain available. Test private/evicted-cache behavior as a supported cold load.

## 10. Retire duplicate code and verify the final tree

Dependencies: section 9 and a complete assertion map. Keep the tested prior deployment artifact as the comparison/rollback reference.

- [ ] 10.1 Remove inactive Razor UI, `WasmWorkspace*`, unused browser model/localizer/projection code, Blazor packages, and obsolete CSS/JavaScript. Retire generated browser locale JSON and its generator/check consumers atomically. Verify no native test or runtime dependency needs removed types and every retired behavior assertion has a passing replacement.
- [x] 10.2 Update current READMEs, code maps, test ownership, and durable localization guidance for the final owners. Review the documentation and verify every documented startup, test, and generation command targets an existing supported path. Keep CLI localization separate.
- [x] 10.3 Update CI affected-consumer routing, isolated font-cache jobs, and artifact metadata. Verify script tests select browser checks for shared UI/font changes, retain diagnostics, and make Pages consume the exact prepared artifact that passed required jobs.
- [ ] 10.4 Run the final checks after deletion: `dotnet test ChapterTool.slnx --no-restore`, a clean browser Release publish, full Chromium/Firefox/WebKit acceptance without retries, and the persistent font-cache suite. Run host checks through CI with its documented .NET 10/Node 22/tool prerequisites. Resolve migration failures and all required trim-warning dispositions.

## 11. Release and archive when requested

Dependencies: section 10. Unresolved input, font, settings, performance, or workflow gates prevent cutover. Record the known deferred browser accessibility limitation in the release evidence. It is not a gate for this change.

- [ ] 11.1 Review `acceptance-map.md` against the design matrix and all delta requirements. Record the final commit, per-gate evidence, remaining skips, and rollback artifact identity. Any missing required result keeps this task open.
- [ ] 11.2 When pushing/releasing is requested, verify required remote jobs for that exact SHA and retain the preceding tested Pages artifact. A local pass or successful push does not establish remote CI success.
- [ ] 11.3 When deployment is requested, deploy only the tested prepared artifact without rebuilding it. Verify canonical HTTPS startup, source import, download, settings, font URLs/cache headers, and API docs. Preserve compatible settings and the preceding artifact for rollback.
- [ ] 11.4 When archiving is requested after acceptance, sync all delta specs before archive, validate the change strictly, archive, and run `openspec validate --all`. Record the completed deployment or intentionally unperformed operational work accurately.
