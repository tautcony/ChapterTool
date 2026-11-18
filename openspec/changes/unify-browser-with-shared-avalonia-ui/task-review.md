# Task Execution Review

## Result

The earlier 41-item list covered the intended scope, but it was not precise enough for sequential execution. It mixed feasibility with production acceptance, bundled independent changes, and left the browser SDK/test transition incomplete.

This review updates the task order and completion criteria. It does not mark implementation or the remaining feasibility gates complete. The user subsequently deferred browser accessibility. Task 2.1 now records that scope decision. Functional gates remain mandatory.

## Findings and Corrections

The old task IDs below refer to the list before this review.

| Finding | Earlier location | Correction |
| --- | --- | --- |
| A planned browser-specific TFM breaks current native project references | Design decision 1; old 5.1 and 6.2 | Select `net10.0` plus `browser-wasm`. Verify the package graph in 2.2 and the production graph in 8.2. |
| IME and performance acceptance appeared before the production host existed | Old 2.2, 2.3, 2.5 | Keep bounded feasibility checks in section 2. Rerun real production input in 9.9 and measure the candidate in 9.12. |
| SDK conversion preceded migration of tests that instantiate Blazor types | Old 5.1, 6.2, 6.5 | Inventory assertions in 2.3, rehome native tests in 8.1, and switch the project graph atomically in 8.2. |
| A modal task combined visual layout, focus, shortcut scope, confirmation, and draft lifecycle | Old 4.3 | Separate modal frame 5.1, input isolation 5.2, and confirmation/draft integration 5.3. |
| Responsive layout combined three different control regions | Old 4.4 | Separate toolbar/expansion 5.4, bottom options 5.5, and chapter cells 5.6. |
| Portable catalog, theme, and logging moves had different owners and verification | Old 4.1 | Separate catalog 4.1, theme 4.2, and log projection 4.3. |
| Trim handling did not name every reproduced warning path | Old 4.5 | Separate settings metadata 4.4, frame bindings 4.5, text formatting 4.6, and DataGrid/package warning disposition 4.7. |
| Font packaging, cache bytes, interop, registration, startup, and browser integration were bundled | Old 5.7, 5.8, 6.8 | Separate implementation 7.1 through 7.4. Run persistent-profile production acceptance after bootstrap in 9.13 and 9.14. |
| Several browser effects were hidden inside one integration task | Old 5.5, 5.6 | Give file, output, settings, unavailable effects/clipboard, logs, keys, and page-close their own tasks in section 6. |
| Assertions could be lost during deletion without an explicit transfer record | Old 6.2 and 6.5 | Require `acceptance-map.md` before conversion. Retirement in 10.1 requires passing named replacements. |
| Preparation still expected Blazor assets while the new runtime needed Release smoke tests | Old 6.4 | Update the prepared asset set and browser commands in 8.4 before full production acceptance. |
| A measurement report alone could be mistaken for a performance pass | Old 2.5 and 7.1 | Define metrics and numeric limits in 2.5. Require an explicit result per limit in 9.12. |

## Target-Framework Evidence

Both `tests/ChapterTool.Wasm.Tests` and `tests/ChapterTool.Avalonia.Tests` target `net10.0` and reference `src/ChapterTool.Wasm`. The earlier design proposed `net10.0-browser` for that referenced project.

A local minimal restore reproduced the incompatibility:

```text
net10.0 consumer -> net10.0-browser project
NU1201: Project Platform is not compatible with net10.0.
Project Platform supports net10.0-browser1.0.
```

A second check used `Microsoft.NET.Sdk.WebAssembly`, `TargetFramework=net10.0`, and `RuntimeIdentifier=browser-wasm`. A native `net10.0` executable referenced that project, loaded its assembly, and executed a portable public API successfully. This matches the SDK/TFM/RID separation already used by `ChapterTool.Node`.

Evidence:

- [Incompatible reference restore](../../../artifacts/avalonia-browser-task-review/framework-compatibility.log)
- [Compatible reference restore](../../../artifacts/avalonia-browser-task-review/compatible-reference-restore.log)
- [Compiled native execution](../../../artifacts/avalonia-browser-task-review/compatible-reference-run.log)

Commands for the local minimal checks:

```bash
dotnet restore artifacts/avalonia-browser-task-review/consumer/Consumer.csproj
dotnet restore artifacts/avalonia-browser-task-review/native-consumer/NativeConsumer.csproj
dotnet run --project artifacts/avalonia-browser-task-review/native-consumer/NativeConsumer.csproj --no-restore
```

The first command is expected to fail with `NU1201`. The final command is expected to print the successful native API result. The probe files are ignored local output. Task 2.2 must verify the actual shared UI dependency set. Task 8.2 must verify the final project graph. These minimal checks do not establish browser startup, JavaScript execution, or a successful native test run against the final host.

## Requirement Coverage

| Requirement area | Implementation tasks | Production acceptance |
| --- | --- | --- |
| One shared graphical workflow | Sections 4, 5, and 8; source retirement 10.1 | 9.2 through 9.8, 9.11 |
| Host-neutral sources, Reload, and append | 3.1, 3.2, 6.1 | 9.1 |
| Template and Lua content input | 3.3, 3.4, 6.1 | 9.1, 9.3 |
| Exact editing and candidate/history rules | Shared implementation retained; assertion transfer 2.3 and 8.1 | 9.2 through 9.5 |
| Downloaded filenames and encoded bytes | 3.6, 6.2 | 9.5 |
| Shared tool composition and confirmation | 3.5, 4.1, 4.8, 5.1 through 5.3 | 9.6, 9.7, 9.11 |
| Compatible settings and trimmed serialization | 4.4, 6.3, 8.3 | 9.7 |
| Font resources, cache reuse, readiness, and rollback | 7.1 through 7.4, 8.3 | 9.7, 9.13, 9.14, 11.3 |
| Localization and readable responsive layouts | 4.2, 5.4 through 5.6, 7.3, 8.3 | 9.7, 9.10 |
| Browser keys, clipboard, IME, and page close | 6.4, 6.6, 6.7; preliminary proof 2.6 | 9.9 |
| Shared bounded logs and filtered export | 4.3, 6.5 | 9.8 |
| Real-event browser interaction and modal lifecycle | Sections 5 and 8; scope decision 2.1 | 9.6, 9.10 |
| Deferred browser accessibility | `accessibility-follow-up.md` | Separate follow-up; not a current release gate |
| Production performance | Baseline/protocol/limits 2.5; font choice 2.4 | 9.12 |
| Deployment-shaped output and regression jobs | 8.4, 10.3, 10.4 | 10.4, 11.1 through 11.3 |
| Specification synchronization and archive | 11.4 | Strict change validation and `openspec validate --all` |

Task 2.3 must add the detailed existing-test-to-replacement map. This table establishes requirement coverage. It does not replace the per-test transfer record.

## Remaining Execution Boundaries

- The accessibility investigation failed. The user then deferred that capability to a separate follow-up. The [investigation record](verification.md#task-21-accessibility-gate-result) remains unchanged as technical evidence. It no longer blocks functional migration. Task 2.1 records the deferral, not a successful accessibility check.
- The production font family set and performance limits must be established in section 2. Prototype font-cache success does not establish their acceptance.
- Browser integration checks require section 8. Earlier policy tests and focused probes cannot close the production acceptance tasks.
- Native CJK IME and non-English browser UI checks are deferred by the user to `internationalization-follow-up.md`. English input remains a functional gate. Screen-reader checks belong to the separate accessibility follow-up.
- Final cleanup changes the tested tree. Section 10 requires checks after deletion and preserves every mapped behavior assertion.
- Push, deployment, and archive are future requested actions. This review performs none of them.
