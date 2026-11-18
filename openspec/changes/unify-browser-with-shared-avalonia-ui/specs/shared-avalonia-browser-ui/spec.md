## Purpose

Provide one maintained graphical workflow for ChapterTool desktop and browser users. Preserve portable editing, settings, functional navigation, and Unicode chapter data while each host supplies its supported platform effects. The initial browser interface uses English resources only. Browser ARIA projection and screen-reader acceptance are a separate follow-up authorized by the user.

## ADDED Requirements

### Requirement: Desktop and browser share the graphical workflow
Desktop and browser hosts MUST use one maintained implementation of the main chapter view, editing commands, candidate review, history presentation, settings, and portable tools. Host adapters MUST supply platform effects without maintaining another visual workflow or another document state model.

#### Scenario: Change a shared editing workflow
- **WHEN** a shared chapter-editing behavior changes
- **THEN** both graphical hosts use that implementation
- **AND** both retain the same committed content, reviewed candidate, and history rules

#### Scenario: Start each graphical host
- **WHEN** the desktop or browser application starts
- **THEN** it presents the shared main workflow with toolbar, chapter grid, options, and status zones
- **AND** unavailable platform effects are hidden or disabled with their documented behavior

### Requirement: Browser sources preserve portable file workflows
The browser MUST support its current portable import formats through selected or dropped bytes. It MUST enforce the shared 64 MiB input limit before and after reading. It MUST retain the last successful source for Reload and support portable MPLS append. Cancellation, invalid input, read denial, and stale completion MUST preserve the active document unless a replacement is successfully confirmed and committed.

#### Scenario: Reload a selected browser file
- **WHEN** the user reloads a successfully imported file
- **THEN** the browser reuses its retained source bytes
- **AND** it does not require or invent a physical filesystem path

#### Scenario: Reject an oversized or denied source
- **WHEN** source bytes exceed the portable limit or browser access fails
- **THEN** the UI shows the corresponding diagnostic
- **AND** the current document and history remain available

#### Scenario: Import a template or Lua file
- **WHEN** the user selects a supported text file for a template or Lua expression
- **THEN** the browser validates its bounded decoded content through the shared workflow
- **AND** a failed read or validation does not replace the preceding valid draft

### Requirement: Browser downloads preserve committed export bytes
The browser MUST export the committed snapshot with the selected format, naming, XML language, encoding, and BOM preferences. Export MUST not replay an applied content operation. The browser MUST start a real download with the expected filename and bytes. Download status MUST not claim that the browser confirmed a completed filesystem write.

#### Scenario: Export after applying and undoing an expression
- **WHEN** the user applies a candidate, undoes it, and saves
- **THEN** the download contains the current committed snapshot
- **AND** it does not apply the expression again

#### Scenario: Download encoded chapter names
- **WHEN** the user exports representative Chinese and Japanese names with UTF-16 and a BOM
- **THEN** the downloaded bytes contain the selected BOM and correctly encoded names
- **AND** the file uses the selected format extension and expected source-based name

### Requirement: Browser settings remain compatible in production builds
The browser MUST read and write the current version-one settings document at `chaptertool.wasm.settings`. It MUST preserve application, theme, font, language, and shortcut values and camel-case field names. The initial browser interface MUST use English resources. Reading an existing valid document MUST not rewrite storage. Production optimization MUST not disable settings serialization. Storage failures MUST preserve the settings draft and the preceding saved snapshot and show an error without preventing chapter work.

#### Scenario: Restore settings without a shortcut section
- **WHEN** a browser starts with a valid existing version-one settings document that has no shortcut section
- **THEN** it restores the existing preferences and default shortcuts while using the English interface
- **AND** it does not rewrite the document during startup

#### Scenario: Save and restart a production browser build
- **WHEN** the user saves valid preferences in the production build and reloads the page
- **THEN** the saved language value remains compatible, and appearance, frame display, output, and shortcut preferences are restored under the English interface

#### Scenario: Browser storage rejects a save
- **WHEN** settings persistence is denied
- **THEN** the tool retains its draft and reports the failure
- **AND** chapter import, editing, history, and download remain usable

### Requirement: Browser fonts and layouts preserve the English interface and Unicode chapter data
The browser MUST display its English interface resources and representative Unicode imported names without missing-glyph boxes. Font preferences MUST resolve to available browser fonts or a documented fallback. The four workflow zones and required actions MUST remain reachable from 320 pixels upward and at supported short heights. Time values MUST remain on one line. Frame decimals MUST remain one readable number.

#### Scenario: Start the browser interface
- **WHEN** the browser application starts
- **THEN** labels, selectors, diagnostics, and open tools use English resources
- **AND** imported Unicode chapter names remain intact in the document and its history

#### Scenario: Use a narrow or short browser viewport
- **WHEN** the user loads, edits, reviews, or saves at a supported narrow or short size
- **THEN** the toolbar actions and tool footers remain visible or reachable by their intended scroll region
- **AND** the viewport does not crop required controls outside the application surface

### Requirement: Browser font resources update independently of application code
The browser's primary UI, editor, and content-fallback fonts MUST be delivered as independently cacheable static resources. Their URLs MUST depend on font content rather than application version. An application update with unchanged fonts MUST reuse valid retained font entries when the browser permits persistent caching. The browser MUST remain usable through direct loading when caching is denied or entries are evicted. Required fonts MUST be available before the affected editing surface is marked ready.

#### Scenario: Update the application without changing fonts
- **WHEN** a new application version starts with unchanged fonts and valid retained font entries
- **THEN** it registers the retained font bytes without downloading them again
- **AND** it does not clear the font cache because the application version changed

#### Scenario: Restart the browser with retained font resources
- **WHEN** a supported persistent browser profile restarts with valid retained font entries
- **THEN** the application can restore its font resources and render the supported text
- **AND** font bytes remain independent of chapter content and settings storage

#### Scenario: Browser font caching is unavailable
- **WHEN** the browser denies font-cache access, rejects a cache write, or evicts an entry
- **THEN** the application can load the declared font resource through the network
- **AND** a successful font download keeps chapter import, editing, and export usable

#### Scenario: Font content changes
- **WHEN** a release changes a declared font's bytes
- **THEN** it uses a new content-derived resource URL
- **AND** font URLs required by the supported rollback release remain available

#### Scenario: A required font cannot be loaded
- **WHEN** neither a valid cached resource nor its network resource is available
- **THEN** the application shows a font-loading failure and a retry action
- **AND** it does not mark an unreadable editing surface as ready

### Requirement: Browser cutover preserves verified capabilities
The existing browser deployment MUST remain available until the replacement passes the current portable workflow, input, settings, layout, performance, font, and hosting acceptance requirements. Cutover MUST use a tested production artifact. Browser ARIA-tree projection and screen-reader support MUST be tracked as deferred work. Their known failure MUST NOT block functional acceptance under the user-authorized scope. Functional keyboard navigation, modal focus, visible diagnostics, and existing shared automation metadata MUST remain in scope. The accepted source tree MUST retain one graphical workflow implementation. Rollback MUST use a preceding tested deployment artifact without rewriting compatible user settings.

#### Scenario: Browser semantics remain unavailable during functional acceptance
- **WHEN** the replacement renders the shared controls without a browser accessibility tree
- **THEN** functional acceptance uses real browser events and observable results under the documented Canvas testing policy
- **AND** release evidence records the deferred accessibility limitation without claiming an accessibility pass

#### Scenario: A functional workflow fails
- **WHEN** import, editing, candidate application, history, settings, input, layout, or export fails a required acceptance check
- **THEN** cutover remains blocked
- **AND** the accessibility deferral does not waive that functional result

#### Scenario: Complete browser cutover
- **WHEN** all required desktop and browser acceptance gates pass for the selected commit
- **THEN** deployment uses the same prepared artifact that passed browser tests
- **AND** the duplicate browser presentation and its unused dependencies are removed

#### Scenario: Roll back a deployed replacement
- **WHEN** a deployed replacement requires rollback
- **THEN** the preceding tested site artifact can be restored
- **AND** the compatible version-one settings document remains readable
