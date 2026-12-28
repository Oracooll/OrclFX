# File tools and viewer review, 1.1.081 to 1.1.100

The file tools share one modal results window and cancellable background work. They ship together. The patch numbers below identify feature scope, not individually published builds.

## Five passes on each file tool

1. Built the integrated program into dist/file-audit and ran each FileToolsTests.P081–P094 method on disposable files. All 14 passed. Checked input and output contracts, including read-only previews and opt-in operations.
2. Added an edge case or failure check per method and repeated the suite. InvalidDataException was outside the test helper's expected types. Corrected the helper and reran, 14 passed. Changed copying to native CopyFileEx to carry alternate streams and report progress.
3. Audited concurrency, stale previews and interruption. Added a lock around the full saved-query read/modify/write, bounded duplicate collection, guarded stale filter results, and protected replacements with a temporary backup and recovery path. All 14 passed.
4. Reviewed command wiring, modal ownership, target direction, selection and cancellation. Rebuilt and ran all 14 alongside four viewer checks, 18 passed.
5. Rebuilt alongside version 1.1.100 and reran each file-tool method, viewer checks, update and settings suites in isolated output. 14 + 4 + 8 + 7 passed. No change to installed copy or personal settings.

| Patch | Primary check | Edge and regression focus |
|---|---|---|
| 081 | Top folder, Unicode substring and glob | Empty or multiple masks, literal brackets, stale worker generation. Escape closes the temporary view without touching Explorer's selection. |
| 082 | Inclusive local dates and byte counts | Leap day, bad and inverted bounds, cancellation. |
| 083 | Named criteria persisted separately | Unicode, case-insensitive overwrite, damaged store preserved. |
| 084 | Known SHA-256 for abc, progress | Empty, missing and cancelled input. |
| 085 | Duplicate in subfolder verified byte by byte | Same size but different bytes, offline and recall attributes, no deletion. |
| 086 | Numbered pattern and stem replacement | Duplicate targets, special names, traversal characters, trailing space. |
| 087 | Successful move and reverse move | Recreated target, changed source, undo kept in this session only. |
| 088 | Top-level comparison, presence and size | Empty roots, target-only entry, no preview writes. |
| 089 | Nested relative names | File blocking subfolder, either root nested within the other. |
| 090 | Same time and size with different content | Changed source, length mismatch, cancellation. |
| 091 | Totals, direction and target paths | No implicit selection, missing root, reverse has no side effects. |
| 092 | Explicit copy into subfolder | Late target, cancellation, finished row cannot replay. |
| 093 | Explicit replacement | Newer target unchecked, changed and read-only target rejected, no temporary file after success. |
| 094 | Partial failure and retry | Stopped, unselected, modified successful destination untouched. |

## Viewer and release review

- Reviewed playback and compare implementation against the roadmap, then traced event ordering, then input/file lifetimes and error handling. Reported animation cloud access, empty slideshow, late compare decode, missing step-wheel fallback and one-event-late pan to the owner. Reviewed the resulting changes. Ran the four ViewerAuditTests twice including the integrated build. Tests cover GIF delays and frame zoom, slideshow extension eligibility, two independent image decodes and relative zoom with no callback loop. No automated physical touch or playback timing test.
- Reviewed the performance fixture for temporary data, four-pane setup, readiness signal, disambiguating builds and environment cleanup. Benchmark measurements are separate from these checks.
- Reviewed version parsing, state keys, single-instance routing, and the isolated portable startup path. Ran the actual 1.1.059 baseline and locally built 1.1.099 in separate temporary profiles. Closed each test process through its own window, then opened and closed the 1.1.100 build against both profiles. Ten legacy entries survived including locked and coloured tabs, dark theme and 105% scale. Four additional entries survived from .099 including the custom key, hidden control groups and thumbnail preference. No errors.log appeared. This exercises portable state compatibility and does not substitute for a real installer upgrade.

## Scope limits

The transfer tools target regular files only. Links and cloud placeholders are excluded. Compare reports file differences and does not mirror empty directories. File identity, timestamps and size are checked again before committing, but concurrent third-party writers cannot be locked out across an entire tree. The check suite is local and does not exercise every network drive, cloud provider, display scaling level or interaction with shell extensions.
