# Deferred Browser Internationalization

## Scope decision

The user scoped the initial browser interface to English. This decision allows the shared Avalonia browser migration to proceed without non-English browser labels or native Chinese and Japanese input acceptance.

The desktop keeps its current language support. The browser must not change the meaning or bytes of Unicode chapter names. The browser keeps the existing settings document compatible.

## Deferred work

1. Add browser language selection for the shared Chinese, English, and Japanese resources.
2. Verify language switching with loaded rows, tools, diagnostics, history, and active candidates.
3. Verify real Chinese and Japanese IME preedit and commit in a named OS and browser. Synthetic Unicode text does not prove IME support.
4. Verify regional CJK glyph forms, font fallback, cold-load cost, and font cache behavior in the production browser host.

This follow-up does not block the English-only browser release. The current change still verifies Unicode import and export behavior.
