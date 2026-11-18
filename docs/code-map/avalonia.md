# Avalonia Code Map

`src/ChapterTool.Avalonia.UI` owns the shared Avalonia shell, ViewModels, workflows, resources, and semantic platform ports. `src/ChapterTool.Avalonia` owns the desktop shell and desktop adapter composition.

Use ASD-STE100 principles in this document. Keep each sentence short and direct. Keep code identifiers exact.

## Ownership

### Shared application shell

Shared workflow entry points:

- `src/ChapterTool.Avalonia.UI/Views/MainView.axaml`
- `src/ChapterTool.Avalonia.UI/Views/MainView.axaml.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/MainWindowViewModel.cs`
- `src/ChapterTool.Avalonia.UI/Workflows/`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/`

### Desktop application shell

Startup and main shell entry points:

- `src/ChapterTool.Avalonia/Program.cs`
- `src/ChapterTool.Avalonia/Diagnostics/SentryStartupConfiguration.cs`
- `src/ChapterTool.Avalonia/App.axaml`
- `src/ChapterTool.Avalonia/App.axaml.cs`
- `src/ChapterTool.Avalonia/Views/MainWindow.axaml`
- `src/ChapterTool.Avalonia/Views/MainWindow.axaml.cs`

Main-window workflow owners under `src/ChapterTool.Avalonia.UI/Workflows/` use the same `ChapterWorkspace`:

- `LoadSaveWorkflow.cs` — required source-loader routing, staged replacement, confirmation rechecks, append, and snapshot-bound save orchestration
- `ClipEditingCoordinator.cs` — clip selection, merge/split-by-boundaries, and selected-track edits written through the workspace
- `WorkspaceContentRows.cs` — row materialization from committed content
- `StatusDiagnosticsPresenter.cs` — localized status/progress rendering and structured diagnostic logging
- `DisplayOptionCoordinator.cs` renders DVD title numbers with localized labels. The chapter data and English log summaries remain stable when the culture changes. The clip selector exposes its complete label in a tooltip when the visible text is trimmed.

Role split:

- `MainView.axaml`: shared shell layout and bindings
- `MainView.axaml.cs`: drag/drop, keyboard routing, and UI-only adapter commands
- `UiOperationBoundary.cs`: common asynchronous UI exception and cancellation boundary
- Pure workflow commands bind to `MainWindowViewModel` (`SaveCommand`, `ReloadCommand`, `PreviewCommand`, `RefreshCommand`, `CombineCommand`, `OpenRelatedMediaCommand`, and tool-window commands)
- `MainWindowViewModel` partials:
  - `.cs`: fields, ctor, bindable state, command wiring, window/shell helpers
  - `.Settings.cs`: load/apply preferences and language persistence
  - `.ImportExport.cs`: load/save/append workflows, export options, and chapter-name template path application (`LoadChapterNameTemplateFromPathAsync`)
  - `.Expression.cs`: Lua expression apply/validate and committed chapter row refresh
  - `.Editing.cs`: clip selection, row edits, combine/split, frame-rate transforms
  - `.StatusLog.cs`: status text, diagnostics localization, logging, localized option refresh
  - `.ShortcutHints.cs`: localized action tooltips from active gestures and fixed aliases

### Session (clip / workspace)

Shared session kernel lives in Core:

- `src/ChapterTool.Core/Session/ClipSession.cs` — `SplitClipSession` / `CombinedClipSession` and pure transitions
- `src/ChapterTool.Core/Session/ChapterWorkspace.cs` — one multi-track content session, transient selected-track views, operation drafts, export preferences, and revision commit rules
- `src/ChapterTool.Core/Session/ContentOperationDraftState.cs` — parameters for explicit, one-shot content operations
- `src/ChapterTool.Core/Session/ExportPreferences.cs`

Avalonia owns only host ports:

- `src/ChapterTool.Avalonia.UI/PlatformPorts/SessionPorts/ShellPorts.cs` — narrow tool ports (`IExpressionSessionPort`, `IPreferenceSink`, …)
- `src/ChapterTool.Avalonia.UI/PlatformPorts/SessionPorts/MainWindowPortAdapters.cs` — concrete main-window adapters

`MainWindowViewModel` is the bindable shell and holds one Core `ChapterWorkspace`. Operation parameters remain drafts until an explicit candidate is applied. Row materialization reads committed workspace content. It derives frame text and accuracy from the current display preferences. Display refresh must not create content history. Frame edits and signed shifts use the displayed FPS. Expression preparation can supply detected FPS to the selected track when source FPS is absent. Preview and save serialize committed content. Command handlers delegate workflow orchestration to the `Workflows/` collaborators. Load and append commits use workspace revision rules. Replacement confirms session loss before ending the old session. `MainWindow.Close.cs` checks unexported tracks and pending candidates before desktop close. The dialog offers export, discard, and cancel. `MainWindowViewModel.Close.cs` checks the export result and the captured session state. Failed exports and newer changes keep the window open. History alone does not require close confirmation. An approved close ends the session and cancels its work.

`MainWindowViewModel` exposes the Core history tree through `IHistorySessionPort`. `UndoCommand`, `RedoCommand`, and `NavigateHistoryCommand` navigate the same `ContentSession`. `HistoryToolView` renders the hierarchy with the native Avalonia `TreeView` in a modal dialog.

`HistoryToolViewModel` keeps inspection selection separate from the saved history cursor. It requests details through `IHistorySessionPort.InspectAsync`. Selection changes cancel the previous query. Request generation and root identity checks ignore stale results. `SessionState.InspectHistoryNodeAsync` captures one immutable session version and reconstructs the selected node without publishing it. `HistoryNodeDetailsProjector` compares the selected node with its parent by stable identity. Root inspection exposes ordered chapter rows. The view virtualizes root rows and field changes. Wide windows show a split view. Narrow windows show History and Details pages. The inspector hides empty sections and shows meaningful parameters and before/after values.

`HistoryEntryViewModel` builds stable parent and child models for the native Avalonia `TreeView`. It preserves node instances by ID and exposes mutable expansion state. `HistoryToolViewModel` owns current and inspected node state, detail query lifetime, explicit restore, and direct-child redo choices. `HistoryToolView` binds both wide and narrow TreeViews and keeps Restore in the narrow page footer. `ChapterContentPreview` carries the immutable operation descriptor through candidate application.

`MainView.axaml` gives the chapter grid one central workspace. Its empty state overlays that workspace. Content previews compare changed values inside the original chapter cells. Arrow icons and semantic colors mark candidate values. Each row keeps the visible frame value captured before preview. The option row keeps apply and discard actions. Its apply tooltip lists changed non-chapter metadata. Expression diagnostics show invalid and stale states. The grid stays read-only while a candidate is valid.

Content edits use `ChapterWorkspace.ContentSession` through `ClipEditingCoordinator` and `IChapterContentOperationPort`. Clip boundaries and media placement live in track segments. `ClipSession` contains selector metadata only. Batch tools preview, apply, or cancel typed candidates. Cell edits commit to the selected track. Tables and exports read committed chapter values. The browser host uses `ChapterContentOperationSession` for reviewed candidates and `ChapterWorkspace.ExecuteTrackCandidate` for immediate row commands.

`MainView.OnChapterGridBeginningEdit` captures the initial cell text. `CommitCellEditAsync` skips unchanged editor text before it dispatches a content operation. This preserves timestamp ticks and the history cursor when rounded display text stays unchanged. `ExactFrameRateHeadlessTests` verifies this boundary through the rendered frame editor.

`MainView.axaml` bounds the numbering offset to 0..1000. The shared Avalonia tools provide browser and desktop draft and review surfaces. `MainWindowViewModel` and the shared workflow coordinators own candidate preparation, freshness checks, exact application, and cell identity capture. Preferences refresh display and output without replaying content edits.

`ChapterRowViewModel` keeps committed values and projects typed before/candidate comparisons by track and chapter ID. It captures visible frame text, accuracy, and display rate when preview starts. Candidate frame accuracy comes from the typed candidate. `FrameValueFormatter` formats timestamp ticks with each value's canonical rate. `MainView.axaml` aligns integer and fractional parts and marks repetends with an overline. `MainView.ApplyContentPreviewPreservingGridStateAsync` applies the captured candidate and restores selection and scroll state. Bottom option labels share measured widths across responsive columns. `MainWindowViewModel.FrameReview.cs` formats source and target rates for conversion review. Approximate rates keep the approximation marker. Unknown source rates cannot authorize conversion. The frame accuracy button opens an accessible explanation. The chapter columns use star sizing. Responsive layout does not reset user column widths.

`tests/ChapterTool.Avalonia.Tests/ViewModels/` verifies tool and command behavior. `tests/ChapterTool.Avalonia.Headless.Tests/Headless/MainWindowHeadlessTests.cs` verifies visible frame snapshots, inline values, preview lifecycle, localized layouts, control alignment, and viewport bounds. `MainWindowInteractionHeadlessTests.cs` verifies selection and scroll retention through apply and discard.

### Composition root

Runtime wiring is centralized in:

- `src/ChapterTool.Avalonia/Composition/AppCompositionRoot.cs`
- `src/ChapterTool.Avalonia/Composition/AppCompositionOptions.cs`
- `src/ChapterTool.Avalonia/Composition/LoggingModule.cs`
- `src/ChapterTool.Avalonia/Composition/WorkspaceModule.cs`
- `src/ChapterTool.Avalonia/Composition/InfrastructureModule.cs`
- `src/ChapterTool.Avalonia/Composition/AvaloniaPlatformModule.cs`
- `src/ChapterTool.Avalonia/Composition/AuxiliaryToolsModule.cs`
- `src/ChapterTool.Avalonia/Composition/ApplicationShellModule.cs`

`AppCompositionRoot` builds the Autofac container and owns its application lifetime scope. It resolves the main window only after `ValidateProductionComposition()` succeeds during desktop startup.

The modules own logging, workspace, infrastructure, Avalonia platform, auxiliary-tool, and application-shell registrations. Shared formatter, expression, export, settings, localization, external-tool, catalog, and host services use one application lifetime instance.

`AppCompositionRoot.CreateHostComposition()` remains the explicit desktop boundary for shared Avalonia composition. Compatibility factory methods resolve services from the same scope. They do not create a second desktop graph.

Window-bound file picker, settings picker, and clipboard services use host-owned factories. The root does not register a global `Window` or `Control` instance.

`AppCompositionOptions.ConfigureOverrides` adds test registrations before the container is built. `RegisterProductionModules = false` creates an intentionally incomplete graph for missing-registration tests.

`src/ChapterTool.Avalonia.UI/PlatformPorts/AuxiliaryTools.cs` owns `ToolId`, typed auxiliary-tool requests and results, host service groups, catalog descriptors, and the embedded presenter contract. `EmbeddedAuxiliaryToolHost.cs` provides the single-content host implementation. `UnavailableHostAdapters.cs` provides explicit no-op adapters for unavailable capabilities.

`HistoryToolViewModel` reads history through `IHistorySessionPort`. The desktop catalog registers it as a modal tool. The embedded host supplies a tool-close callback.

`AvaloniaWindowService` disposes tool state and detaches window content on close. It returns focus to the previously focused main-window control when that control remains available.

`AuxiliaryToolRequest.HostWindow` can supply the owning window. The desktop host uses the application main window when the request omits an owner.

`BrowserPortableAdapters.cs` remains in the shared assembly because it contains no browser API implementation. It defines the bounded source-read behavior and the `IBrowserFileAccess` host port. A browser host owns the `IBrowserFileAccess` implementation.

For GUI production paths, one `AppCompositionRoot` shares the formatter, expression engine, authoring service, export service, process runner, and external-tool locator across the main window and tool windows. `ExpressionEditor` receives `IExpressionAuthoringService` through the host composition and the typed `ToolCreationContext`. Its private fallback is limited to direct design-time or test construction.

The lifetime contract is covered by `tests/ChapterTool.Avalonia.Headless.Tests/Composition/AppCompositionRootIdentityHeadlessTests.cs` and `tests/ChapterTool.Avalonia.Headless.Tests/Composition/AutofacCompositionHeadlessTests.cs`. These tests cover shared identity, validation failure, override precedence, and repeated disposal.

Production code uses constructor injection for required dependencies. Production code must not use property injection or field injection. Direct constructors remain available for focused tests that build a small fake graph.

This is the first file to inspect when dependency wiring or service registration changes.

### Views

- `src/ChapterTool.Avalonia/Views/MainWindow.axaml`
- `src/ChapterTool.Avalonia.UI/Views/MainView.axaml`
- `src/ChapterTool.Avalonia.UI/Views/Controls/ExpressionEditor.axaml`
- `src/ChapterTool.Avalonia.UI/Views/Tools/LogToolView.axaml`
- `src/ChapterTool.Avalonia.UI/Views/Tools/SettingsToolView.axaml`
- `src/ChapterTool.Avalonia.UI/Views/Tools/LanguageToolView.axaml`
- `src/ChapterTool.Avalonia.UI/Views/Tools/ExpressionToolView.axaml`
- `src/ChapterTool.Avalonia.UI/Views/Tools/TemplateNamesToolView.axaml`
- `src/ChapterTool.Avalonia.UI/Views/Tools/ForwardShiftToolView.axaml`
- `src/ChapterTool.Avalonia.UI/Views/Tools/TextToolView.axaml`

### LogTool

`LogToolViewModel` owns the bounded log projection, severity and text filters, selection, and inspector commands. Selection stays separate from inspection. The initial state has no selected row and a closed inspector. `LogEntryViewModel` owns compact row identity, localized search runs, and on-demand raw, technical, exception, and structured values.

`LogToolView.axaml` renders a list-first surface. It shows compact one-line rows by default. It renders the inspector beside the list at wide widths and replaces the list at narrow widths. The inspector opens only after an explicit row action or keyboard command.

`IApplicationLogService` is the shared log boundary. `src/ChapterTool.Avalonia.UI/PlatformPorts/ApplicationLogPanelProvider.cs` keeps a bounded in-memory snapshot in append order and raises `EntryAdded` and `Cleared` notifications. It does not provide grouping, timestamp indexes, or history cursors. `IApplicationLogExporter` is an optional manual-export boundary. The desktop host owns `ApplicationLogFileExporter` and its file sink. It writes selected entries as UTF-8 JSON or CSV below `settings/logs/`.

Primary entry points are `src/ChapterTool.Avalonia.UI/Views/Tools/LogToolView.axaml`, `src/ChapterTool.Avalonia.UI/ViewModels/Tools/LogToolViewModel.cs`, `src/ChapterTool.Avalonia.UI/PlatformPorts/ApplicationLogPanelProvider.cs`, and the desktop `ApplicationLogFileExporter`.

### Imported theme resources

`src/ChapterTool.Avalonia.UI/Resources/` owns the shared and imported user interface resources.

- `Themes.axaml` contains the imported light and dark token dictionaries. Surface colors use `Brush.*` tokens.
- `Styles.axaml` contains the reusable control styles for Avalonia 12.1. Shared classes include `flat`, `icon_button`, `toolFooter`, `toolToolbar`, `optionLabel`, `optionCell`, `gridEditor`, and `frameText`.
- `SharedResources.axaml` keeps fonts, font-size tokens, and semantic `ChapterTool.*` brushes for frame accuracy, diagnostics, log levels, and expression highlighting. It also merges `Themes.axaml`.
- `SharedStyles.axaml` composes the style layer. It loads `FluentTheme`, the AvaloniaEdit theme, the DataGrid theme, and `Styles.axaml`, and sets base Window and control styles.
- `NOTICE.md` records the source, license scope, exclusions, and compatibility adaptations.
- Only `Themes.axaml` and `Styles.axaml` contain adapted SourceGit MIT material.

`App.axaml` merges `SharedResources.axaml` as application resources and includes `SharedStyles.axaml` as the single application style entry point.

The Load control is a `SplitButton`. Reload and Append MPLS live in its flyout. Change FPS is a visible `icon_button` next to the frame-rate selector.

Shortcut ownership is shared. `src/ChapterTool.Contracts/Shortcuts/` defines stable action IDs. It normalizes gestures, checks conflicts, and resolves active mappings. `ShortcutMapping.GesturesForAction` returns the active row gesture and fixed aliases. `MainWindowViewModel.ShortcutHints.cs` builds localized action tooltips from the active mapping. Mapping and language changes refresh those tooltips. `Meta+O` and `Meta+S` are fixed macOS aliases. Conflict checks include fixed aliases. `ShortcutRouter` routes undo and redo through the session commands. Windows and Linux use Ctrl+Z and Ctrl+Y or Ctrl+Shift+Z. macOS uses Cmd+Z and Cmd+Shift+Z. Text controls keep their draft undo scope. `SettingsToolViewModel` owns draft rows. It saves them through `ISettingsStore<ChapterToolSettings>`. `SettingsToolView.axaml` exposes the Shortcuts tab.

### ViewModels

- `src/ChapterTool.Avalonia.UI/ViewModels/MainWindowViewModel*.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/SettingsToolViewModel.cs` (bindable settings fields, commands, localization, and tool actions)
- `src/ChapterTool.Avalonia.UI/ViewModels/SettingsSnapshotCoordinator.cs` (saved and draft settings snapshots and edit lifecycle)
- `src/ChapterTool.Avalonia.UI/ViewModels/SettingsAppearanceViewModel.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/ChapterExpressionValidation.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/ChapterSaveDirectory.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/Tools/`
- `src/ChapterTool.Avalonia.UI/ViewModels/ChapterRowViewModel.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/UiCommand.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/ShortcutRouter.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/ShortcutRowViewModel.cs` (shortcut settings rows and reset commands)
- `src/ChapterTool.Avalonia.UI/ViewModels/XmlLanguageDisplay.cs` (localized XML chapter language selector options)
- `src/ChapterTool.Avalonia.UI/ViewModels/Tools/LogToolViewModel.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/Tools/LogEntryViewModel.cs` (pure log projection and structured-data formatting)

### Runtime and UI services

- `src/ChapterTool.Avalonia/Services/RuntimeChapterLoadService.cs`
- `src/ChapterTool.Avalonia/Services/RuntimeChapterSaveService.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/ChapterTextDocumentReader.cs` (shared bounded UTF-8 decoding for selected template and Lua bytes)
- `src/ChapterTool.Avalonia/Services/DesktopTextDocumentReader.cs` (bounded desktop file reads for selected text documents)
- `src/ChapterTool.Infrastructure/Importing/Runtime/RuntimeChapterImporterRegistry.cs`
- `src/ChapterTool.Avalonia/Services/AvaloniaWindowService.cs`
- `src/ChapterTool.Avalonia/Services/AvaloniaFilePickerService.cs`
- `src/ChapterTool.Avalonia/Services/AvaloniaSettingsPickerService.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/AvaloniaThemeApplicationService.cs`
- `src/ChapterTool.Avalonia/Services/AvaloniaClipboardService.cs`
- `src/ChapterTool.Avalonia/Services/AvaloniaSettingsCloseConfirmationService.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/AvaloniaFontApplicationService.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/IFontFamilyCatalog.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/FontFamilyCatalogEntry.cs`
- `src/ChapterTool.Avalonia/Services/AvaloniaFontFamilyCatalog.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/FontSettingsResolver.cs`

Port contracts for these services live in `src/ChapterTool.Avalonia.UI/PlatformPorts/`:

- `IChapterLoadService.cs`, `IChapterSaveService.cs` — load and save boundaries
- `IFilePickerService.cs`, `ISettingsPickerService.cs` — file and settings pickers; template and Lua selection return bounded content
- `ISettingsCloseConfirmationService.cs` — unsaved-changes confirmation before settings close
- `IClipboardService` (Contracts), `IThemeApplicationService.cs`, `IFontApplicationService.cs` — theme, font, and clipboard
- `SourcePorts.cs` — `IChapterSourcePicker` and `IChapterSourceLoader`
- `RuntimeCapabilities.cs` — `IRuntimeCapabilities` and the source/output/secondary-surface mode enums
- `ExternalToolExecutableNames.cs` — executable name sets per platform
- `BrowserSettingsCodec.cs` — settings JSON encode and decode for browser-portable flows
- `ApplicationLogPanelProvider.cs` — shared bounded in-memory log projection
- `AvaloniaThemeApplicationService.cs` — portable theme resource application
- `StandardToolCatalogFactory.cs` — shared tool IDs, descriptors, close callbacks, and refresh policy

`src/ChapterTool.Contracts/Configuration/ChapterToolSettingsJsonSerializerContext.cs` owns source-generated settings JSON metadata. `BrowserSettingsCodec` uses that context. `src/ChapterTool.Infrastructure/Configuration/FfprobeJsonSerializerContext.cs` owns ffprobe metadata.

`AvaloniaSettingsCloseConfirmationService` asks the user whether to keep the settings tool open when unapplied changes exist.

### CLI

- `src/ChapterTool.CommandLine/ChapterToolCliHost.cs`
- `src/ChapterTool.CommandLine/Cli/ChapterToolCliApplication.cs` — command entry, split into partials: `ChapterToolCliApplication.Convert.cs`, `.Import.cs`, `.Inspect.cs`, `.Paths.cs`, and `.Selection.cs`
- `src/ChapterTool.CommandLine/Cli/ChapterToolCliModels.cs`
- `src/ChapterTool.CommandLine/Cli/ChapterToolCliCommands.cs`
- `src/ChapterTool.CommandLine/Cli/ChapterToolCliSupport.cs`
- `src/ChapterTool.CommandLine/Cli/CliLocalizationManager.cs`
- `src/ChapterTool.CommandLine/Resources/Locales/`
- `src/ChapterTool.CommandLine/Cli/CliConsole.cs`
- `src/ChapterTool.CommandLine/Program.cs`
- `src/ChapterTool.CommandLine/ChapterTool.CommandLine.csproj`
- `src/ChapterTool.CommandLine/README.md`

### Localization

- `src/ChapterTool.Avalonia.UI/Localization/AppLocalizationManager.cs`
- `src/ChapterTool.Avalonia.UI/Localization/IAppLocalizer.cs`
- `src/ChapterTool.Avalonia.UI/Localization/AppLocalizationResources.cs`
- `src/ChapterTool.Avalonia.UI/Localization/AppLanguage.cs`
- `src/ChapterTool.Avalonia.UI/Localization/Resources/Locales/`
- `src/ChapterTool.Avalonia.UI/Localization/AvaloniaLocalizationResourceAdapter.cs`

## Feature Lookup

### Main window layout, binding, workflow zones

Start with:

- `src/ChapterTool.Avalonia/Views/MainWindow.axaml`
- `src/ChapterTool.Avalonia/Views/MainWindow.axaml.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/MainWindowViewModel.cs`

### Main command workflow

Start with:

- `src/ChapterTool.Avalonia.UI/ViewModels/MainWindowViewModel.cs`

If keyboard routing matters:

- `src/ChapterTool.Avalonia.UI/ViewModels/ShortcutRouter.cs`

If command execution semantics change:

- `src/ChapterTool.Avalonia.UI/ViewModels/UiCommand.cs`

### Tool windows

Start with:

- `src/ChapterTool.Avalonia.UI/PlatformPorts/StandardToolCatalogFactory.cs` — standard `ToolDescriptor` construction and typed close callbacks
- `src/ChapterTool.Avalonia/Services/AvaloniaWindowService.cs` — Native Window host lifecycle and typed catalog lookup
- `src/ChapterTool.Avalonia.UI/PlatformPorts/EmbeddedAuxiliaryToolHost.cs` — Embedded host lifecycle and presenter updates
- `src/ChapterTool.Avalonia.UI/PlatformPorts/AuxiliaryTools.cs` — typed identifiers, catalog, host, and presenter contracts
- `src/ChapterTool.Avalonia.UI/PlatformPorts/SessionPorts/ShellPorts.cs` — narrow tool ports (`IExpressionSessionPort`, `IPreferenceSink`, `IExportPreferencePort`, …)
- `src/ChapterTool.Avalonia.UI/PlatformPorts/SessionPorts/WorkspaceToolSession.cs` — workspace tool-session facade and shell notification port

Then inspect the matching pair in:

- `src/ChapterTool.Avalonia.UI/Views/Tools/`
- `src/ChapterTool.Avalonia.UI/ViewModels/`

The Expression tool uses `ExpressionToolViewModel` and `ExpressionToolView` for draft state and typed candidate review. `IChapterContentOperationPort` prepares and applies the captured candidate. `IExpressionSessionPort.SaveAppliedExpressionPreview` stores accepted settings without evaluating Lua again. `AvaloniaWindowService` hosts this tool as a modal window and blocks close while Apply runs.

`ExpressionToolView` keeps the editor above the result scroll area. It reflows comparison grids when the view width changes. The summary separates chapter time changes from frame updates and property changes. Property details follow the time comparisons.

### Application log window

Start with:

- `src/ChapterTool.Avalonia.UI/ViewModels/Tools/LogToolViewModel.cs`
- `src/ChapterTool.Avalonia.UI/Views/Tools/LogToolView.axaml`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/StandardToolCatalogFactory.cs`
- `src/ChapterTool.Contracts/PlatformPorts/IApplicationLogService.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/ApplicationLogPanelProvider.cs`
- `src/ChapterTool.Infrastructure/Platform/ApplicationLogFileExporter.cs`

The ViewModel owns the filtered list projection, localized row text, selection, and inspector state. `LogEntryViewModel` keeps technical values out of the compact row and exposes them when the inspector is open. The provider owns bounded append-order retention and live entry notifications. The optional exporter receives the visible entries from the ViewModel. The view owns responsive list and inspector composition.

### Clip combine / multi-entry session

Start with:

- `src/ChapterTool.Core/Session/ClipSession.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/MainWindowViewModel.Editing.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/MainWindowViewModel.ImportExport.cs`

Candidate and session coverage: `tests/ChapterTool.Core.Tests/Editing/ChapterClipCandidateBuilderTests.cs` and `tests/ChapterTool.Core.Tests/Session/ClipSessionTests.cs`. The ViewModel tests cover merge/split labels and selected-track rows. Concurrent load/append anti-stale coverage remains in `MainWindowViewModelTests`.

### Load/save/import behavior exposed in UI

Start with:

- `src/ChapterTool.Avalonia/Services/DesktopChapterSourceLoader.cs` — maps local source documents to the desktop path loader and reports unsupported source kinds
- `src/ChapterTool.Avalonia/Services/RuntimeChapterLoadService.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/SourcePorts.cs` — defines the required host-neutral `IChapterSourceLoader` contract
- `src/ChapterTool.Avalonia/Services/RuntimeChapterSaveService.cs`
- `src/ChapterTool.Infrastructure/Importing/Runtime/RuntimeChapterImporterRegistry.cs`

`RuntimeChapterSaveService` applies UI save-file concerns such as output directory selection, generated file path diagnostics, and the selected `ChapterSerializationOptions.TextEncoding` / `EmitBom` behavior around Core export content.

`AvaloniaHostComposition` requires `IChapterSourceLoader`. Shared load and append workflows pass typed source documents through that port. Desktop composition supplies `DesktopChapterSourceLoader`. The shared composition does not expose `IChapterLoadService`.

If the wiring looks wrong, inspect:

- `src/ChapterTool.Avalonia/Composition/AppCompositionRoot.cs`

### Expression editor UI

Presentation types live under `Views/Controls/Expression/`:

- `ExpressionThemeBrushes.cs` — theme resource keys for category/chrome colors
- `ExpressionColorizer.cs`
- `ExpressionDiagnosticPresentation.cs`
- `ExpressionCompletionPresentation.cs`
- `ExpressionEditor.axaml(.cs)` — control shell

Start with:

- `src/ChapterTool.Avalonia.UI/Views/Tools/ExpressionToolView.axaml`
- `src/ChapterTool.Avalonia.UI/Views/Controls/ExpressionEditor.axaml`
- `src/ChapterTool.Avalonia/Views/MainWindow.axaml.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/MainWindowViewModel.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/Tools/`
- `src/ChapterTool.Core/Transform/ExpressionAuthoringService.cs`

Behavior coverage is concentrated in `ExpressionAuthoringServiceTests`, `MainWindowViewModelTests`, `MainWindowInteractionHeadlessTests`, and `ToolViewsHeadlessTests` for Lua tokens/completions, delayed edit diagnostics, live candidate review, typed before/after values, editing-key routing, and single-editor multiline expansion. AvaloniaEdit keeps IME preedit text inside the editor until it commits text to the bound value; the preview timer responds to committed edits.
`AppCompositionRootIdentityHeadlessTests` additionally exercises both production XAML editor hosts with a sentinel authoring service, including initial binding and subsequent text edits.

### Settings / theme / language UI

Start with:

- `src/ChapterTool.Avalonia.UI/ViewModels/SettingsToolViewModel.cs`
- `src/ChapterTool.Avalonia.UI/ViewModels/SettingsAppearanceViewModel.cs`
- `src/ChapterTool.Avalonia/Services/AvaloniaWindowService.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/AvaloniaThemeApplicationService.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/AvaloniaFontApplicationService.cs`
- `src/ChapterTool.Avalonia.UI/PlatformPorts/IFontFamilyCatalog.cs`
- `src/ChapterTool.Avalonia/Services/AvaloniaFontFamilyCatalog.cs`
- `src/ChapterTool.Avalonia.UI/Localization/AppLocalizationManager.cs`
- `src/ChapterTool.Avalonia.UI/Views/Tools/SettingsToolView.axaml`
- `src/ChapterTool.Avalonia/App.axaml`

Output defaults, external-tool paths and statuses, and runtime/footer display state live in `SettingsToolViewModel`; it flows live preferences through `PreferenceSinkAdapter` (session save format is applied only when startup settings are loaded). `SettingsSnapshotCoordinator` owns distinct saved and draft snapshots and the load, live-apply, save, reset, and discard lifecycle. A directory chosen from the main-window save workflow updates only the current session and does not overwrite the configured default. `AppCompositionRoot` constructs one `ChapterToolSettingsStore` shared directly by runtime consumers; startup loads one aggregate snapshot for theme and font, while the settings tool loads once, dirty-checks a single `ChapterToolSettings` snapshot, and commits all child changes once. It also passes the resolved settings directory through `AvaloniaWindowService` so the settings footer can open the owning folder through `IShellService`.

Main-window selectors with runtime-localized display text, including the automatic frame-rate option, use `SelectorDisplayOption` collections owned by `MainWindowViewModel`; item and selection-box templates bind the same mutable display value so open lists and current selections refresh together. `DisplayOptionCoordinator` owns localized option construction, clip-list incremental synchronization, and frame-rate index mapping, while `ChapterCellEdit` and `ChapterGridColumnIds` are standalone binding-contract types.

Secondary tool windows consume the stable interfaces in `PlatformPorts/SessionPorts/ShellPorts.cs` through `IWorkspaceToolSession`. `MainWindowToolSession` owns one concrete `MainWindowPortAdapters` instance internally. The adapters own expression application and validation, live preference application, language persistence, operation drafts, export options, and chapter-edit commands; `MainWindowViewModel` does not implement or expose those concrete adapters.

Appearance is preset-only and owned by `SettingsAppearanceViewModel` (bound as `Appearance.*` from `SettingsToolView`). It owns localized preset options, font family catalogs, live selection, and palette preview metadata. `AvaloniaThemeApplicationService` resolves the catalog preset. It updates ChapterTool semantic brushes, all imported `Color.*` tokens, and the Avalonia light or dark variant. `SharedStyles.axaml` loads the imported theme foundation through `Styles.axaml` after `FluentTheme`.

Editing preferences (delete-rows timing, frame display mode, decimal places) are draft fields in `SettingsToolViewModel` read from `IPreferenceSink.EditingOptions`. Delete-row edits pass `ChapterEditingOptions` through `ClipEditingCoordinator.Delete`; frame display drives the frame-update precision in `MainWindowViewModel.Editing.cs`. When unapplied changes exist, `AvaloniaSettingsCloseConfirmationService` asks the user whether to keep the settings tool open.

Font appearance is split into independent UI and monospace families. `AvaloniaFontFamilyCatalog` snapshots and canonicalizes system fonts, lazily resolves localized family metadata for the active UI culture, and keeps canonical names for persistence. `AvaloniaFontApplicationService` resolves unavailable choices and updates `ChapterTool.UiFontFamily` and `ChapterTool.MonospaceFontFamily`. `App.axaml` applies the UI family through window inheritance and table headers, while chapter `DataGridCell`, `OrderShiftBox`, `ExpressionEditor`, and `TextToolView` consume the monospace resource so existing surfaces refresh at runtime without changing icon fonts.

### CLI behavior

Start with:

- `src/ChapterTool.CommandLine/ChapterToolCliHost.cs`
- `src/ChapterTool.CommandLine/Cli/ChapterToolCliApplication.cs`
- `src/ChapterTool.CommandLine/Program.cs`
- `src/ChapterTool.Avalonia/Program.cs`

Use `ChapterTool.CommandLine/Cli/ChapterToolCliCommands.cs` and `ChapterTool.CommandLine/Cli/ChapterToolCliSupport.cs` for DotMake command definitions, command parsing, and supported format definitions. The Avalonia program does not reference or dispatch CLI commands. The merged CommandLine executable delegates process startup to `ChapterToolCliHost`.

`src/ChapterTool.CommandLine/ChapterTool.CommandLine.csproj` owns the `ChapterTool` NuGet package metadata. The package installs the `chaptertool` command. `.github/workflows/dotnet-ci.yml` uploads the CLI package as `ChapterTool-Cli-nuget` and uploads each Avalonia runtime output as `ChapterTool-Avalonia-<runtime>`. `.github/workflows/nuget-publish.yml` publishes the tool and `ChapterTool.Core` from the same version tag.

### Localization changes

Start with:

- `src/ChapterTool.Avalonia.UI/Localization/Resources/Locales/`
- `src/ChapterTool.CommandLine/Cli/CliLocalizationManager.cs`

If resource projection or language switching behavior changes, inspect:

- `src/ChapterTool.Avalonia.UI/Localization/AppLocalizationManager.cs`
- `src/ChapterTool.Avalonia.UI/Localization/AvaloniaLocalizationResourceAdapter.cs`
