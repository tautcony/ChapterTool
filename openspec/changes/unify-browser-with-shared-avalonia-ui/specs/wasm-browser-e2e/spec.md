## RENAMED Requirements

- FROM: `### Requirement: Browser tests use accessible user interactions and observable outcomes`
- TO: `### Requirement: Browser tests use real user interactions and observable outcomes`

## MODIFIED Requirements

### Requirement: Browser suite runs against deployment-shaped WASM output
The project MUST provide a standalone Playwright Test and TypeScript suite that exercises the production browser application in real browsers. The default target MUST be the Release static output prepared for the GitHub Pages `/ChapterTool/` path. A local development-server configuration MUST run the same scenarios at the root path for diagnosis.

#### Scenario: Test the prepared Release site under the repository path
- **WHEN** a developer prepares and runs the default browser suite
- **THEN** the suite serves the prepared Release site and navigates to `http://127.0.0.1:5261/ChapterTool/`
- **AND** framework assets load from the repository subpath without falling back to the page for missing resources

#### Scenario: Diagnose the application with the development server
- **WHEN** a developer runs the development browser configuration
- **THEN** Playwright starts the browser host development server on the loopback address at the root path
- **AND** the same workflow assertions run without changing their expected behavior

### Requirement: Browser tests use real user interactions and observable outcomes
The application MUST expose stable readiness after initialization, settings restoration, font initialization, and JavaScript event registration. The suite MUST use real pointer, keyboard, file, and download events. It MUST prefer roles and labels where available. For Canvas controls, it MAY resolve pointer targets from stable shared control identities and current rendered bounds through a bounded read-only layout observation bridge. The bridge MUST NOT dispatch commands, set values, mutate ViewModels, or provide another frontend. Tests MUST NOT rely on fixed viewport coordinates. Browser ARIA-tree and screen-reader acceptance belong to the separate accessibility follow-up. Functional navigation and visible diagnostics remain required. Readiness MUST NOT substitute for a real interop smoke action.

#### Scenario: Wait for application initialization and verify interop
- **WHEN** a browser test opens the application
- **THEN** it waits for the application readiness marker
- **AND** the smoke test imports a real file through the page before passing

#### Scenario: Commit and verify an edited chapter
- **WHEN** a test changes a chapter field and performs a real blur action
- **THEN** it verifies the committed table value and the corresponding undo/redo or exported result
- **AND** it does not pass based only on the value still present in the focused input

#### Scenario: Operate the rendered Canvas controls
- **WHEN** browser acceptance opens the chapter editor and a tool without browser semantic controls
- **THEN** it resolves current rendered targets and operates them through real browser pointer and keyboard events
- **AND** actual committed values, history, visible feedback, and downloads establish the results

#### Scenario: Target geometry changes
- **WHEN** resizing, scrolling, localization, modal changes, or grid virtualization changes the layout
- **THEN** the test resolves the live target again and rejects ambiguous, clipped, detached, or offscreen controls
- **AND** real hit-target and outcome assertions detect covered or unreachable actions

### Requirement: Browser state boundaries and diagnostics are explicit
Each browser test MUST start with an isolated BrowserContext unless it explicitly tests multiple pages in one context. Tests MUST collect page errors, console errors, failed requests, and failed same-origin resource responses from before navigation. They MUST attach diagnostics and fail on unexpected errors. Tests MUST interact through real page events and MUST NOT mock Core/WASM results or invoke internal actions. The Canvas observation bridge MAY read existing rendered control geometry and UI state. It MUST NOT expose state mutation, command dispatch, or a second workflow model. Its results alone MUST NOT establish a completed workflow.

#### Scenario: Detect unexpected startup and resource errors
- **WHEN** a test navigates to the application
- **THEN** its diagnostics capture page, console, request, and same-origin resource failures
- **AND** unexpected failures cause the test to fail with attached diagnostic output

#### Scenario: Verify independent chapter sessions across tabs
- **WHEN** two pages in the same BrowserContext edit separate documents
- **THEN** each page retains its own chapter and history state
- **AND** shared settings storage is not treated as chapter-session leakage

#### Scenario: Observe a Canvas target without bypassing interaction
- **WHEN** a test reads a control identity, current bounds, displayed value, or focus state through the observation bridge
- **THEN** it still performs the action through real browser events
- **AND** it verifies committed or downloaded results independently of that observation
