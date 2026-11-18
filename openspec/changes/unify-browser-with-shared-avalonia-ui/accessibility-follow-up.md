# Deferred Browser Accessibility

## Scope Decision

On 2026-10-31, the user requested: `可访问性可以作为后续的课题，先确保功能性均满足`.

Browser ARIA-tree projection, screen-reader operation, and spoken validation announcements are outside the current functional migration. Their known failure does not block implementation or functional acceptance. This decision does not claim that browser accessibility works.

The current change must retain keyboard navigation, visible focus, modal containment and focus return, visible diagnostics, English keyboard input, and the existing shared automation metadata. It must prove every portable workflow and platform boundary. It must not add another visual frontend or document model. Native Chinese/Japanese IME and non-English browser UI acceptance are tracked in `internationalization-follow-up.md`.

## Preserved Evidence

The [dedicated investigation](verification.md#task-21-accessibility-gate-result) proves the present failure with Avalonia 12.1.4. Chromium and WebKit expose no application button roles with WebGL2 or Software2D. Named Avalonia automation peers exist in the running browser. No supported backend configuration was found that projects those peers to the browser control tree.

The reproduction remains in [accessibility-probe](accessibility-probe/Probe.csproj). Its `check.mjs` returns exit code 1 for the observed gap. Do not add this failing research check to the current functional CI gate.

## Future Work

1. Select a supported backend implementation or scope a generic AutomationPeer-to-browser projection. Preserve one source of role, name, value, focus, selection, and actions. Cover tree changes, virtualization, modal ownership, and disposal.
2. Extend the reproduction to operate a toolbar action, editable cell, modal title/actions, and validation feedback through the browser's actual accessible interface. Verify the native browser accessibility tree. A read-only layout observation bridge does not meet this requirement.
3. Verify a complete workflow with a named screen reader on a named OS and physical browser. VoiceOver on macOS is a candidate. Record spoken feedback, control operation, focus containment/return, and input behavior. Headless AX snapshots do not establish screen-reader acceptance.
4. Restore semantic browser locators as the primary workflow interaction when the backend supports them. Retain functional result assertions and independent downloaded-byte fixtures.

These items are a separate research backlog. They are not unfinished tasks that prevent completion or archive of the current functional migration. A future change must define its own implementation and acceptance tasks.

## Current Functional Test Contract

Tests must use actual browser pointer, keyboard, file, and download events. They may read live target geometry and displayed state from existing shared controls. The observation interface must not invoke commands, mutate state, or construct another UI. Resolve targets after layout changes. Reject ambiguous, clipped, detached, and offscreen targets. Verify actual hit targets, focus behavior, committed history, and exported bytes.

A passing functional suite establishes the tested workflows. It does not establish ARIA-tree or screen-reader support. A requested release must record that known limitation with its functional evidence.
