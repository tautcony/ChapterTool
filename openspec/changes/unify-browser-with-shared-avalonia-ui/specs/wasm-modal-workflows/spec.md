## MODIFIED Requirements

### Requirement: Browser regression gates
The default browser suite MUST assert modal geometry, focus, real hit targets, cancellation, history navigation, and background isolation. It MUST verify the active browser modal surface whether the host presents it through an HTML dialog or a shared in-view presentation. Layout checks MUST cover idle and modal states at supported sizes. Pull requests MUST run Chromium and targeted WebKit regression checks. Screenshots MUST support visual review and MUST not replace behavior assertions.

#### Scenario: Detect a layout regression
- **WHEN** a change puts history back into the main grid or covers its close action
- **THEN** a default browser test fails without relying only on screenshot generation

#### Scenario: Validate a published site
- **WHEN** CI checks the published browser artifact
- **THEN** a short-viewport smoke test opens and closes the active modal tool
- **AND** it verifies focus return and background isolation
