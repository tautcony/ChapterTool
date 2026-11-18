## ADDED Requirements

### Requirement: Shared loading receives host-neutral source documents
The graphical host composition MUST supply a required source-document loader. Shared load, Reload, append, and drop workflows MUST accept local-path or buffered source documents without converting browser bytes into physical paths. The host loader MUST reject unsupported source kinds with a diagnostic.

#### Scenario: Browser host loads retained bytes
- **WHEN** the browser composition supplies a buffered source to the shared loading workflow
- **THEN** the configured portable loader imports that content
- **AND** no unconfigured optional loader or desktop path fallback is used

#### Scenario: Desktop host loads a path
- **WHEN** the desktop composition supplies a local source path
- **THEN** the configured desktop loader retains its current importer and external-tool behavior
- **AND** it does not load browser adapters

### Requirement: Shared tools and confirmations do not require desktop windows
Shared tool creation, close callbacks, and confirmation requests MUST be independent of desktop window types. Hosts MUST use the same tool descriptors and workspace state. The active host MUST own tool presentation and Save, Discard, and Cancel confirmation. Failed persistence or a canceled confirmation MUST keep the affected tool or session open.

#### Scenario: Close a browser expression tool
- **WHEN** the user applies or cancels the browser expression tool
- **THEN** it uses the active host's close callback
- **AND** it does not require a desktop window to dismiss the tool

#### Scenario: Replace a changed document in a single-view host
- **WHEN** a valid new source would replace a document that requires confirmation
- **THEN** the host presents the shared confirmation choices
- **AND** cancellation preserves the current source, document, and history

#### Scenario: Settings save fails during close
- **WHEN** a close decision requests Save and persistence fails
- **THEN** the host keeps the settings surface and draft open
- **AND** it does not dispose the tool or activate another tool as if saving had succeeded
