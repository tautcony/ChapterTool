# Browser Unification Acceptance Map

This map assigns each existing assertion to an owner that can keep it after the browser SDK cutover. It records the current inventory. It does not claim acceptance has passed.

The initial browser UI is English-only. Unicode source names and export bytes remain supported. Non-English browser UI and native CJK IME acceptance are deferred to `internationalization-follow-up.md`; desktop localization remains unchanged.

## Test owner labels

| Label | Owner | Scope |
| --- | --- | --- |
| A | `tests/ChapterTool.Avalonia.Tests` | Shared ViewModel, portable service, adapter-policy, and architecture assertions. |
| H | `tests/ChapterTool.Avalonia.Headless.Tests` | Rendered Avalonia controls, desktop composition, and interaction assertions. Run in a separate process. |
| W | `tests/ChapterTool.Wasm.Tests` | Browser adapter policy and browser host boundary assertions. Native fakes do not claim browser API execution. |
| E | `tests/ChapterTool.Wasm.E2E` | Real browser events, rendered outcomes, downloaded bytes, and production artifact behavior. |
| CI | `scripts/ci/run.py` and `scripts/ci/tests` | Build, publish, routing, prepared artifact, and isolated browser suite assertions. |

## Baseline identity and inventory

- Pre-cutover Blazor source revision: `0b5fc53ce77a34952d2c3d6994cb28a53ae66eae`.
- Tested baseline publish: `artifacts/avalonia-browser-feasibility/blazor-baseline`, created by `dotnet publish src/ChapterTool.Wasm/ChapterTool.Wasm.csproj -c Release --no-restore -o artifacts/avalonia-browser-feasibility/blazor-baseline`.
- The publish contains 11 files at its top level. The prior feasibility record measures the clean published site at 12,377,862 uncompressed bytes and 3,696,922 Brotli-or-original bytes. The directory is ignored local evidence, not a checked-in rollback artifact.
- Pre-rehome inventory: 18 C# test classes and 6 Node module test files in `tests/ChapterTool.Wasm.Tests`; 17 browser specs in `tests/ChapterTool.Wasm.E2E/specs`; shared UI has `tests/ChapterTool.Avalonia.Tests` and a separate `tests/ChapterTool.Avalonia.Headless.Tests` process. The W C# inventory had 8 legacy component suites, the browser shortcut guard, the shared shortcut mapping suite, and 8 browser adapter suites. Section 8.1 rehome status is listed below.
- Current browser suite includes Chromium by default and targeted WebKit checks. Firefox and the complete production-host matrix have not passed. See `verification.md` for prior feasibility limits.

### Baseline protocol and release limits

The baseline ran on 2026-10-31 on Mac16,8 with macOS 27.0.1, arm64, .NET SDK 10.0.302, Node 24.18.0, Playwright 1.64.0, and Chromium 156.0.8078.76. The server used unthrottled loopback HTTP at `/ChapterTool/`, with same-origin isolation headers and no compression. Each cold sample used a new Playwright profile. The warm sample reloaded in that profile with hashed resources cached.

Each of the five samples measured browser First Contentful Paint (FCP), the `#chaptertool-shell[data-app-ready=true]` marker, `PerformanceResourceTiming.transferSize`, and a real 1000-row workflow. It selected 1000 generated chapters, edited and committed row 1000, applied `t / 2` to the candidate, opened history, and downloaded the result. It also measured peak RSS across the isolated Chrome process tree after startup. The page memory API returned a `SecurityError` in all five samples, so use the process-tree RSS metric for candidate comparison. All samples completed with zero console or page errors.

| Measure | Blazor baseline median | Blazor baseline maximum | Candidate release limit |
| --- | ---: | ---: | ---: |
| FCP | 45.46 ms | 46.70 ms | 750 ms |
| Application ready | 304.96 ms | 307.95 ms | 2,000 ms |
| Cold resource transfer | 10,318,045 bytes | 10,318,045 bytes | 50 MiB |
| Warm reload transfer | 48,110 bytes | 48,110 bytes | 1 MiB |
| Required font decode and registration | Not applicable | Not applicable | 2,000 ms |
| 1000-row import | 605 ms | 611 ms | 2,000 ms |
| Last-row edit and commit | 166 ms | 187 ms | 500 ms |
| 1000-row candidate Apply | 7,402 ms | 7,515 ms | 8,000 ms |
| History open after 1000-row work | 328 ms | 329 ms | 750 ms |
| 1000-row export handoff | 161 ms | 194 ms | 1,000 ms |
| Peak Chrome process-tree RSS | 855 MiB | 861 MiB | 1.25 GiB |

These are gates for task 9.12. They do not establish production-site transfer size, compression, Safari, Firefox, or mobile performance. Measure the candidate with this same host, browser, profile, server, event sequence, and metric definition. Also record actual prepared-site network bytes as a separate result.

The full baseline JSON is retained locally at `artifacts/avalonia-browser-feasibility/perf-baseline-rss-results.json`. The repeatable probe is `artifacts/avalonia-browser-feasibility/perf-baseline.mjs`; its static server is `perf-server.mjs`. These files are ignored investigation artifacts. Task 9.12 must retain the production candidate results and compare every gate above.

## Existing A and W assertion groups

Current A coverage relevant to this rehome is grouped as follows:

- Shared contracts and dependency boundaries: `PlatformPorts/SharedBoundaryContractTests.cs`, `PlatformPorts/AuxiliaryToolContractTests.cs`, `Architecture/HostDependencyBoundaryTests.cs`, and `Composition/GuiCompositionReferenceTests.cs`.
- Source and save services: `Services/RuntimeChapterLoadServiceTests.cs`, `Services/RuntimeChapterSaveServiceTests.cs`, `Services/AvaloniaPickerServiceTests.cs`, `Services/ChapterImporterRegistryTests.cs`, and `Workflows/ChapterSourceLoaderContractTests.cs`.
- Main and tool ViewModels: `ViewModels/MainWindowViewModelTests.cs`, `ViewModels/HistoryInspectionViewModelTests.cs`, `ViewModels/SettingsToolViewModelTests.cs`, `ViewModels/SettingsSnapshotCoordinatorTests.cs`, `ViewModels/ShortcutMappingTests.cs`, `ViewModels/LogToolViewModelTests.cs`, `ViewModels/LogRawValueFormatterTests.cs`, `ViewModels/ToolViewModelPortConstructionTests.cs`, and `ViewModels/ToolWindowViewModelTests.cs`.
- Shared logging: `PlatformPorts/ApplicationLogPanelProviderTests.cs`.
- Localization, fonts, and layout: `Localization/LocalizationTests.cs`, `Services/AvaloniaFontFamilyCatalogTests.cs`, `Views/MainViewLayoutTests.cs`, and `Views/ExpressionThemeBrushesTests.cs`.
- Commands and guards: `Commands/UiCommandTests.cs` and `NoAvaloniaHeadlessAttributeGuardTests.cs`.

Current H coverage relevant to this rehome includes composition identity and disposal (`Composition/AppCompositionRootIdentityHeadlessTests.cs`, `Composition/GuiCompositionIdentityHeadlessTests.cs`, `Composition/AutofacCompositionHeadlessTests.cs`), rendered main-window and exact-frame workflows (`Headless/MainWindowHeadlessTests.cs`, `Headless/MainWindowInteractionHeadlessTests.cs`, `Headless/ExactFrameRateHeadlessTests.cs`, `Headless/WorkflowUxReviewHeadlessTests.cs`), history/modal workflows (`Headless/HistoryInspectionHeadlessTests.cs`, `Headless/EmbeddedHistoryHeadlessTests.cs`, `Headless/EmbeddedPresenterHeadlessTests.cs`), and tool behavior (`Headless/ToolViewsHeadlessTests.cs`, `Headless/AuxiliaryToolHeadlessTests.cs`). H runs in its own test process.

The current W project has 13 C# test classes. They cover browser startup, downloads, fonts, host effects, page-close warnings, settings, source selection, and shortcuts. The ten Node tests are `browser-clipboard.test.mjs`, `browser-file-access.test.mjs`, `browser-font-cache.test.mjs`, `browser-interop-async-contract.test.mjs`, `browser-layout-observer-contract.test.mjs`, `browser-log-export.test.mjs`, `browser-page-close-warning.test.mjs`, `browser-settings.test.mjs`, `browser-shortcut-guard.test.mjs`, and `control-id-resolver-contract.test.mjs`.

Eight legacy component suites have been removed from W. Their shared assertions moved to A, H, or E, or were retired under the English-only scope. Two browser-specific test suites moved from A to W. A no longer references the Wasm project. W has no direct reference to the desktop Avalonia or Infrastructure projects. The former assertions and their owners remain below.

Sequential A, W, and H runs passed. E browser acceptance remains open.

The table maps every old W assertion by test method. A/W/H replacements are native policy or UI tests. E assertions remain browser tests and must be adapted to the Avalonia browser host; a native test cannot replace their browser API or rendered workflow proof. A method listed as “retire” has no browser replacement by design under the English-only scope.

| Existing W assertion | Retained/replacement owner | Rehome action and outcome |
| --- | --- | --- |
| `WasmWorkspaceTests.Cancelled_expression_apply_reports_expression_failure_and_preserves_history`; `Frame_time_frame_edits_commit_and_round_trip_through_history`; `NormalizeDeleteCommitsAndRoundTripsThroughHistory`; `Auto_rate_keeps_exact_display_rate_and_frame_rounding_uses_one_setting`; `Auto_detection_is_display_only_and_explicit_rate_enables_frame_shift`; `MultiSelectDeleteAndZonesOperateOnSelection`; `ShiftFramesForwardMovesChapterTimes`; `InsertAndDuplicateAffectRowCount`; `DeleteSelectedWithoutSelectionDoesNotChangeRows` | A: `ViewModels/MainWindowViewModelTests.cs`, Core editing/history tests; H: `Headless/MainWindowInteractionHeadlessTests.cs`, `Headless/ExactFrameRateHeadlessTests.cs` | Retain exact ticks, single-transaction edits, selection semantics, Auto-rate authority, and undo/history assertions in shared and rendered owners. Confirm matching assertions before retiring the legacy methods. |
| `WasmWorkspaceTests.LoadAndReloadRestoresLastSuccessfulSource`; `SelectAndCombineMplsClipsUsesSharedSessionTransitions`; `SingleMplsClipKeepsClipSelectorVisible`; `AppendMplsRejectsNonMplsWithoutClearingSession`; `AppendMplsMergesPlaylistGroups`; `EditingAppendedMplsThenRestoringSplitKeepsClipOptionIdsUnique`; `WasmChapterServiceRoutesXplContentThroughSharedImportPath`; `WasmChapterServiceRoutesFlacEmbeddedCueThroughSharedImportPath` | A: `Services/ChapterImporterRegistryTests.cs`, `Services/RuntimeChapterLoadServiceTests.cs`, `Services/RuntimeImportTestFactory.cs`; W: `BrowserSourceAdapterTests.cs`; E: `disc-workflows.spec.ts`, `import-export.spec.ts` | Move importer routing and portable session decisions to A; keep browser read bounds, source selection result, cancellation/denial, and buffer handoff in W. E retains actual file selection, reload, MPLS selection/append and visible result. |
| `WasmWorkspaceTests.RejectsLoadsAboveMaxByteLimitAndKeepsEmptySession`; `RejectsAppendsAboveMaxByteLimitBeforeImport`; `Failed_replacement_preserves_current_document_and_history`; `Cancelled_replacement_preserves_wasm_session_and_history` | A: `ViewModels/MainWindowViewModelTests.cs`; W: `BrowserSourceAdapterTests.cs`; E: `browser-boundaries.spec.ts`, `import-export.spec.ts` | Preserve shared replacement state in A, 64 MiB before/after read checks and browser adapter cancellation/failure mapping in W, and real browser file API behavior in E. |
| `WasmWorkspaceTests.TemplateModeProjectsNamesThroughExportOptions`; `AutoGenerateNamesModeRewritesDisplayedNames`; `PreviewUsesSameExportPathAsSave`; `Successful_save_records_snapshot_baseline_without_clearing_history`; `Successful_download_preparation_does_not_claim_a_disk_write_or_clear_history` | A: `ViewModels/MainWindowViewModelTests.Successful_save_marks_only_the_captured_state_exported_and_keeps_history`, `Services/RuntimeChapterSaveServiceTests.cs`; W: `BrowserChapterDownloadAdapterTests.Browser_save_uses_shared_serialization_and_localized_success_diagnostic`; E: `import-export.spec.ts`, `smoke.spec.ts` | A keeps export-option and save-port policy; W keeps Core serialization, source-derived filename, shared localized success diagnostic, and download byte handoff. E must verify actual filename, download bytes, encoding/BOM, and the user-visible download workflow. |
| `WasmWorkspaceTests.ExpressionPreviewDoesNotMutateRowsHistoryOrExportUntilApplied`; `ExpressionPreviewUsesUnroundedFrameDisplayWhenRoundingIsDisabled`; `EmptyExpressionPreviewIsUnavailableInsteadOfAnIdentityCandidate`; `ExpressionPresetBeyondLastChapterStartIsValidWithoutPartialCommit`; `InvalidExpressionShowsDiagnosticAndCannotBeApplied`; `CancelExpressionPreviewDiscardsCandidateWithoutChangingDocumentOrHistory`; `ApplyingExpressionPreviewCreatesOneTransactionAndUndoRestoresCommittedValues`; `Explicit_identity_expression_uses_complete_candidate_effects`; `StaleExpressionPreviewRequiresAnExplicitRefreshBeforeItCanBeReviewedAgain`; `EditingRowAfterApplyingExpressionDoesNotReapplyExpressionOnExport` | A: `ViewModels/MainWindowViewModelTests.Applied_expression_keeps_its_captured_script_and_publication_time_through_undo_redo`; H: `Headless/WorkflowUxReviewHeadlessTests.cs`; E: `unified-editing.spec.ts`, `main-window-parity.spec.ts` | Retain preview immutability, exact preview basis, diagnostic, candidate freshness, one-commit Apply/undo, complete effects, and no replay through Preview and Save. E verifies visible candidate states and user workflow. |
| `WasmWorkspaceTests.LocalizerCoversRequiredCultures`; `ChangingCultureRefreshesLocalizedWorkspaceStatus`; `LocalizerTablesShareTheSameEnglishKeySetAcrossCultures` | Retire browser assertions; A/H: `Localization/LocalizationTests.cs` and locale-specific Headless checks remain desktop-owned | Browser UI is English-only. Do not port `WasmLocalizer` culture assertions. Preserve Unicode input and export bytes. |
| `WasmWorkspaceTests.BrowserWorkspaceHistoryUndoRedoAndTabSessionsAreIndependent` | A: `ViewModels/MainWindowViewModelTests.cs`; E: `browser-boundaries.spec.ts` | A keeps independent workspace/history policy. E must retain real browser tab/session isolation and refresh behavior; native instances do not replace browser storage/session proof. |
| `WasmContentParityTests.NamingDraftAndCancelDoNotChangeExportOrHistory`; `PreferenceRefreshNeverReappliesNames`; `CandidateIsAtomicStaleAndCannotBeSubmittedTwice`; `InvalidOrZeroShiftDoesNotCommit`; `NamingDraftRevisionRequiresExplicitFreshPreview`; `Cancelled_signed_shift_preserves_history_cursor_and_export`; `FrameConversionReviewAndCancellationPreserveCommittedContent`; `Unknown_source_rate_can_open_conversion_review_but_cannot_apply_or_commit`; `Clip_navigation_stops_at_bounds_and_invalid_frames_do_not_commit`; `UnchangedCellAndStaleIdentityDoNotCommit`; `FrameCellUsesCapturedIdentityAndOneTransaction` | A: `ViewModels/MainWindowViewModelTests.cs`; H: `Headless/MainWindowInteractionHeadlessTests.cs`, `Headless/WorkflowUxReviewHeadlessTests.cs`, `Headless/ExactFrameRateHeadlessTests.cs`; E: `unified-editing.spec.ts`, `exact-frame-rate-domain.spec.ts` | Keep draft isolation, no replay, candidate atomicity/freshness, bounds, cancellation, source-rate provenance, captured cell identity, exact ticks, and one transaction. E retains actual editor and keyboard behavior. |
| `WasmMainOptionsParityTests.NamingAfterAnAppliedExpressionKeepsTimesAndUndoRedoUseCurrentBranch`; `FrameCellUsesExactRateAndUnchangedDisplayKeepsStoredTicks`; `CombinedOptionsReviewCommitsOneCandidateAndUndoRestoresOriginal`; `DisplayRefreshPreservesReviewedCandidateAndVisibleFrameBasis`; `ChangedMainDraftRequiresFreshReviewAndCancellationDoesNotCommit`; `InvalidNumberingRejectsTheWholeCombinedCandidate` | A: `ViewModels/MainWindowViewModelTests.cs`; H: `Headless/WorkflowUxReviewHeadlessTests.cs`, `Headless/ExactFrameRateHeadlessTests.cs`; E: `main-window-parity.spec.ts`, `exact-frame-rate-domain.spec.ts` | Retain combined candidate, exact displayed basis, unchanged ticks, stale draft, all-or-nothing validation, undo/redo branch, and no expression replay. E verifies rendered values and input workflow. |
| `WasmHistoryParityTests.Browser_cell_commit_records_localized_operation_and_actual_field_value`; `History_projection_localizes_root_and_complete_change_details_without_moving_cursor`; `Change_filters_separate_added_removed_and_modified_fields`; `Operation_parameters_use_localized_names_and_typed_values`; `Selecting_an_alternate_redo_branch_does_not_restore_until_redo`; `Selected_redo_branch_is_cleared_when_the_cursor_changes`; `A_pre_cancelled_history_inspection_does_not_publish_or_move_the_cursor` | A: `ViewModels/HistoryInspectionViewModelTests.cs`; H: `Headless/HistoryInspectionHeadlessTests.cs`, `Headless/EmbeddedHistoryHeadlessTests.cs`; E: `history-parity.spec.ts` | A/H keep history projection, typed values, filter, cancellation, and branch policy. E keeps rendered history, actual cell value, and localized operation text in English. Remove only the old browser-localizer dependency; desktop localization remains covered by A/H. |
| `WasmPortableToolParityTests.ExportDraftValidatesEncodingAndOnlyRequiresXmlLanguageForXmlOutput`; `ContentToolCandidateShowsExactTimesAndFramesAndCancelDoesNotCommit` | A: `ViewModels/MainWindowViewModelTests.cs`, tool ViewModel tests; H: `Headless/ToolViewsHeadlessTests.cs`; E: `portable-tools-parity.spec.ts` | Retain export validation, exact candidate values and cancel behavior in A/H; E verifies visible controls and final output workflow. |
| `WasmPortableToolParityTests.LogViewSearchesEveryBrowserRecordFieldAndAppliesSeveritySemantics`; `LogInspectorRetainsSelectionWhenFiltersHideItAndClosesAfterEviction`; `LogSummariesStayCompactWhileRawJsonAndCsvKeepFullBrowserRecords`; `WasmToolParityTests.LiveBoundedSourceEvictionClosesAnUnavailableInspector`; `FilteredLogExportUsesCapturedMembershipAndQuotesUnicodeDetails` | A: `ViewModels/LogToolViewModelTests.cs`, `ViewModels/LogRawValueFormatterTests.cs`, `PlatformPorts/ApplicationLogPanelProviderTests.cs`; W: `BrowserApplicationLogExporterTests.cs`; E: `portable-tools-parity.spec.ts`, `functional-parity.spec.ts` | A keeps filtering/selection/eviction policy; W keeps captured membership, JSON/CSV encoding and browser download parameters; E verifies visible search/filter and actual downloaded bytes. |
| `WasmToolParityTests.ShortcutMappingRestoresDefaultsAndRejectsConflictingDrafts`; `MalformedShortcutChildrenDoNotDiscardOtherVersionOnePreferences` | A: `ViewModels/ShortcutMappingTests.cs`, `ViewModels/SettingsToolViewModelTests.cs`; W: `WasmShortcutMappingTests.cs`; E: `shortcut-hints-ux.spec.ts` | Keep shared mapping, canonical persistence, malformed preference behavior, and browser key policy. E verifies actual remapping and document action. |
| `WasmToolParityTests.XML_language_labels_use_shared_translations_and_preserve_codes` | A: `Localization/LocalizationTests.cs`; E: `portable-tools-parity.spec.ts` | Keep XML export language codes and output-language options. Retire only the browser UI-label culture matrix; XML language choices are export data, not browser localization. |
| `WasmFrameRateChoiceTests.Custom_rational_rate_can_be_selected_again_and_auto_keeps_its_authority`; `Custom_approximate_rate_can_be_selected_again_and_auto_keeps_its_authority` | A: `ViewModels/MainWindowViewModelTests.cs`; H: `Headless/ExactFrameRateHeadlessTests.cs`; E: `exact-frame-rate-domain.spec.ts` | Retain rational/approximate provenance, selection, Auto authority, and exact ticks. E verifies browser selector refresh and visible values. |
| `WasmFrameRateChoiceTests.Culture_refresh_keeps_workspace_rate_choice_ticks_and_history_in_en_zh_and_ja` | Retire browser locale loop; A/H desktop localization and exact-rate tests remain | Browser UI culture switching is deferred. Keep the English exact-rate, tick, and history assertions in the named A/H/E owners. |
| `WasmBrowserShortcutGuardTests.ReloadKeysAlwaysPreventBrowserDefault`; `AppShortcutsPreventBrowserDefaultOutsideInputs`; `UnrelatedKeysDoNotPreventBrowserDefault`; `WasmShortcutMappingTests.BrowserBindingsAreDerivedFromTheActiveSharedMapping`; `BrowserDefaultGuardUsesTheSuppliedSharedMapping`; `BrowserReservedGesturesCannotBeDeliveredAsUserShortcuts`; `AppOnlyRefreshGestureCannotConflictWithAnEditableShortcut` | A: `ViewModels/ShortcutMappingTests.cs`; W: `browser-shortcut-guard.test.mjs`, `WasmShortcutMappingTests.cs`; E: `shortcut-hints-ux.spec.ts`, `browser-boundaries.spec.ts` | W retains mapping-derived gesture policy and reserved/deliverable guard table. E must verify real key events, `defaultPrevented`, editable-field text undo, and browser reload behavior. |
| `WasmDialogTests.Disposal_after_runtime_disconnect_does_not_throw` | W: `BrowserPageCloseWarningTests.DisposalReleasesInteropAfterJavaScriptRuntimeDisconnects` and its JS module test | Keep this assertion as an explicit lifecycle requirement for browser adapters that own JS references: a disconnected listener call and JS-module disposal must not throw, repeated disposal must remain safe, and the adapter must release its reference. |

The real-browser E cases are not replaceable by A/W/H: file picker/drop and actual browser read limits; browser permission denial/cancellation; localStorage denial and persistence; independent tabs and refresh; actual key event cancellation and editable-field undo; real `beforeunload` behavior; Blob downloads and byte-exact output; rendered focus, keyboard navigation, layout and responsive behavior; production startup, base-path routing, diagnostics and large-grid performance. Keep these E assertions and rehome their harness/selectors to the Avalonia browser host. Native adapter fakes prove only typed-port policy. Preserve exact fixtures, timestamps, history, and byte assertions.

English-only browser scope defers UI culture switching and CJK IME. Remove/defer only UI locale assertions in `settings-localization.spec.ts`, `main-diagnostics-layout.spec.ts`, `main-window-parity.spec.ts`, `exact-frame-rate-domain.spec.ts`, `expression-preview-screenshots.spec.ts`, and `functional-parity.spec.ts`; retain each spec's English behavior assertions. Keep Unicode source names and multilingual XML export options. Desktop localization stays in A/H.

A must retain pure shared behavior before old workspace types are removed. W must own browser policy behind typed ports. E must verify browser-only APIs and user outcomes. Every retained assertion must pass before its old owner is removed.

## Existing E browser specs

| Existing spec | Retained or replacement owner | Acceptance area |
| --- | --- | --- |
| `smoke.spec.ts` | E: `smoke.spec.ts` | Startup readiness, real import, edit, and fixed expected download. |
| `import-export.spec.ts` | E: `import-export.spec.ts`; W: `BrowserChapterDownloadAdapterTests.cs` | Source selection, export format, filename, bytes, encoding, and BOM. |
| `disc-workflows.spec.ts` | E: `disc-workflows.spec.ts`; A: Core importer tests | MPLS append, disc selection, and preserved timing. |
| `unified-editing.spec.ts` | E: `unified-editing.spec.ts`; A: `MainWindowViewModelTests.cs` | Editing, candidates, exact Apply, cancellation, and history. |
| `exact-frame-rate-domain.spec.ts` | E: `exact-frame-rate-domain.spec.ts`; H: `ExactFrameRateHeadlessTests.cs` | Rational-rate provenance, unchanged edits, conversion, and undo/redo. |
| `repeating-frame-display.spec.ts` | E: `repeating-frame-display.spec.ts`; A: `SettingsToolViewModelTests.cs` | Repeating decimals, frame editing, settings, and preview refresh. |
| `history-parity.spec.ts` | E: `history-parity.spec.ts`; A: `HistoryInspectionViewModelTests.cs` | History detail inspection, restore, branches, and redo choices. |
| `main-window-parity.spec.ts` | E: `main-window-parity.spec.ts`; A/H: main ViewModel and workflow Headless tests | Main options, selection, candidate state, and visible workflow parity. |
| `functional-parity.spec.ts` | E: `functional-parity.spec.ts`; W: adapter test files above | Storage denial, editing, shortcuts, Lua, logs, 1000-row workflow, and downloads. |
| `portable-tools-parity.spec.ts` | E: `portable-tools-parity.spec.ts`; A: tool ViewModel tests | Portable tool values, settings rollback, export, and log behavior. |
| `settings-localization.spec.ts` | E: `settings-localization.spec.ts`; W: `BrowserSettingsAdapterTests.cs`; A/H: settings ViewModel and Headless tests | Settings schema and persistence; E verifies the English-only browser interface. Browser language switching moves to `internationalization-follow-up.md`; shared/desktop localization tests remain in A/H. |
| `browser-boundaries.spec.ts` | E: `browser-boundaries.spec.ts`; W: `BrowserSourceAdapterTests.cs`, `BrowserSettingsAdapterTests.cs`, `BrowserHostEffectsTests.cs`, `browser-shortcut-guard.test.mjs`, `BrowserPageCloseWarningTests.cs` and their Node module tests | Browser API success, denial, cancellation, and resource errors. |
| `layout-behavior.spec.ts` | E: `layout-behavior.spec.ts`; H: `WorkflowUxReviewHeadlessTests.cs` | Bounds, scrolling, visible actions, candidate states, and short/narrow layouts. |
| `modal-layout.spec.ts` | E: `modal-layout.spec.ts`; H: `EmbeddedPresenterHeadlessTests.cs` and `ToolViewsHeadlessTests.cs` | Modal geometry, close targets, focus containment/return, Escape, and draft cancellation. |
| `main-diagnostics-layout.spec.ts` | E: `main-diagnostics-layout.spec.ts`; A/H: ViewModel and Headless diagnostics | Visible validation, localization, keyboard routing, and candidate state layout. |
| `shortcut-hints-ux.spec.ts` | E: `shortcut-hints-ux.spec.ts`; W: `WasmShortcutMappingTests.cs`, `browser-shortcut-guard.test.mjs`; A: `ShortcutMappingTests.cs` | Remapping, aliases, field undo, document history, and browser default cancellation. |
| `expression-preview-screenshots.spec.ts` | E: `expression-preview-screenshots.spec.ts`; H: `ToolViewsHeadlessTests.cs` | Expression preview geometry, visible values, and long-body scrolling. Screenshots are review evidence; behavior assertions remain the gate. |

Accessibility-tree and screen-reader assertions remain assigned to `accessibility-follow-up.md`; their deferral does not remove keyboard navigation, visible diagnostics, or modal focus behavior from E and H.

## Fixed browser fixtures and exact-value assertions

| Fixture or assertion | Owner after cutover | Preserve |
| --- | --- | --- |
| `fixtures/minimal-ogm.txt` | E: source and import/export specs | Real selected-file import and the two-chapter serialized result. |
| `fixtures/unicode-ogm.txt` | E: import/export and settings localization specs | Unicode chapter names and correct downloaded bytes. |
| `fixtures/invalid.xml` | E: browser boundaries and import/export specs | Visible parse failure and retention of the loaded document/history. |
| `fixtures/expected/edited-ogm.txt` | E: `smoke.spec.ts` | Byte-for-byte expected edited export. |
| Core MPLS/IFO fixtures under `tests/ChapterTool.Core.Tests/Fixtures/Importing/Disc` | A: Core import/edit/export tests; E: `disc-workflows.spec.ts` and `exact-frame-rate-domain.spec.ts` | Rational-rate source provenance, exact timestamp ticks, and no import-time snapping. |

Keep existing fixed expected files. Add expected files for each browser export format before removing an old export assertion. Compare downloaded bytes, including BOM and UTF-16 output. Do not compare only rendered text.

## Design acceptance areas and owners

| Design acceptance area | Retained or replacement owner |
| --- | --- |
| Composition | A: `Architecture/HostDependencyBoundaryTests.cs`, `Composition/GuiCompositionReferenceTests.cs`, and `PlatformPorts/SharedBoundaryContractTests.cs`; H: `Composition/AppCompositionRootIdentityHeadlessTests.cs` and `Composition/GuiCompositionIdentityHeadlessTests.cs`; W: `BrowserHostEffectsTests.cs` verifies browser effect registration and forbidden assembly references. Real browser startup/service resolution remains E/CI. |
| Sources | A: `MainWindowViewModelTests.cs` and runtime source tests; W: `BrowserSourceAdapterTests.cs`; E: `import-export.spec.ts`, `disc-workflows.spec.ts`, and `browser-boundaries.spec.ts`. |
| Editing | A: `MainWindowViewModelTests.cs` and Core editing/session tests; H: `MainWindowInteractionHeadlessTests.cs`; E: `unified-editing.spec.ts` and `exact-frame-rate-domain.spec.ts`. |
| Candidates | A: `MainWindowViewModelTests.cs`; H: `WorkflowUxReviewHeadlessTests.cs`; E: `unified-editing.spec.ts` and `main-window-parity.spec.ts`. |
| Export | A: Core `ChapterExportServiceTests.cs`; W: `BrowserChapterDownloadAdapterTests.cs`; E: `import-export.spec.ts` and `smoke.spec.ts`. |
| Settings | A: `SettingsToolViewModelTests.cs`; W: `BrowserSettingsAdapterTests.cs`; H: `SettingsToolHeadlessTests.cs`; E: `settings-localization.spec.ts`. |
| Tools | A: tool ViewModel and `AuxiliaryToolContractTests.cs`; H: `EmbeddedPresenterHeadlessTests.cs` and `ToolViewsHeadlessTests.cs`; E: `portable-tools-parity.spec.ts` and `modal-layout.spec.ts`. |
| Input | A: `ShortcutMappingTests.cs`; W: `WasmShortcutMappingTests.cs` and `browser-shortcut-guard.test.mjs`; H: `ChapterGridCaretHeadlessTests.cs`; E: `shortcut-hints-ux.spec.ts` and production English real-input acceptance. Native CJK IME moves to `internationalization-follow-up.md`. |
| Functional navigation and diagnostics | A: ViewModel diagnostics and command tests; H: `MainWindowInteractionHeadlessTests.cs`; E: `main-diagnostics-layout.spec.ts` and `modal-layout.spec.ts`. |
| Deferred browser accessibility | `accessibility-follow-up.md`; not a functional cutover gate. Keep the failed evidence in `verification.md`. |
| Layout | A: `Views/MainViewLayoutTests.cs`; H: `WorkflowUxReviewHeadlessTests.cs` and `ToolViewsHeadlessTests.cs`; E: `layout-behavior.spec.ts`, `modal-layout.spec.ts`, and `main-diagnostics-layout.spec.ts`. |
| Scale | E: `functional-parity.spec.ts` with measured import, scroll, edit, candidate, history, export, and memory results; CI runs the spec against the prepared Release site. |
| Hosting | CI: `scripts/ci/run.py`, `scripts/ci/plan.py`, and E prepared-site tests; E: `browser-boundaries.spec.ts` for missing assets and diagnostics. |
| Desktop | H: `MainWindowHeadlessTests.cs`, `MainWindowInteractionHeadlessTests.cs`, and `MainWindowCloseHeadlessTests.cs`; A: affected sequential ViewModel/service tests. Retain manual real-window screenshots and save-byte evidence. |

The design matrix has 14 functional and operational rows, plus the separately deferred accessibility row. Each row above has an owner. Task 11.1 must record final evidence per row before this map can be treated as complete.

## Retirement rule

Do not remove a Blazor type, component, test, fixture, or localization consumer until its row above has a passing replacement with the same behavior assertion. Add a concrete replacement test name to this map when the implementation selects a more precise owner. Update this map if ownership changes. Section 8 may start only after shared and adapter test owners compile with the old host still present.
