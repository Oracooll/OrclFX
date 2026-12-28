# OrclFX 1.1.100 release checks

The 41 roadmap numbers identify changes in one integrated release. Feature groups were developed in parallel. There are no separate published builds for every number.
The panel and file tool reviews are recorded in [AUDIT-panels.md](AUDIT-panels.md) and [AUDIT-files.md](AUDIT-files.md).

## Viewer and release checks

| Item | Contract | Edge case | Integration | Regression | Final check |
| --- | --- | --- | --- | --- | --- |
| 095 | Frame delay and fallback | Bad delay data, size and placeholder limits | Real two-frame GIF | Zoom persists and stale loads are discarded | Timed progression and stream cleanup passed |
| 096 | Picture-only list | Empty list and invalid interval | S opens interval prompt | Pause and resume | Escape stops without closing viewer |
| 097 | Two selected photos | Non-picture and missing inputs | Independent decoder buffers | Close before a decode ends reviewed | Different resolutions and file release tested |
| 098 | Relative zoom and centre | Disable feedback | Review wheel and drag order | Fixed one-event lag and stale animation | Linked zoom tested with different sizes |
| 099 | 10,000 local files | Four panes and isolated settings | Alternating binaries | Fixed environment cleanup and version label | Five runs per binary, table below |
| 100 | Assembly and updater version | Read legacy settings | Two portable migrations | Unit tests and smoke | Rebuilt, checked artifact and page assets |

## Integrated bug hunt

1. **Build and state.** Resolved integration errors and compiler warnings. Checked startup and clean exit with temporary files. Repaired incorrectly encoded UI strings. Tested portable state from 1.1.059 and 1.1.099.
2. **Navigation.** Moved a live view through all four panes. Checked ownership, hidden targets, closing, restoring, keyboard dispatch and missing linked folders. Fixed stale focus and link callbacks.
3. **Data operations.** Tested Windows Shell copy/move with temporary files, stale sync previews, cancellation, conflict handling and retry. Checked that missing or changed destinations do not cause silent replacements.
4. **Scaling.** Reviewed the toolbar at 75, 100, 125 and 200 percent, including touch mode. Fixed selection retries, unwanted repeated scaling and hidden theme command access. Details fonts remain under Explorer control in dark mode.
5. **Viewer and filtering.** Ran tools/PlaybackReview.cs with a generated two-frame GIF. Frame changes, rapid navigation, S/pause/resume/Escape and the live filter all passed. Corrected stale frame loads and comparison pan timing.
6. **Final packaging.** Ran 166 tests and the temporary-profile smoke test. Repeated the 125% panel integration run. Captured the actual workspace and command palette with synthetic folders and verified both site images at 390, 768 and 1440 CSS pixels.

## Measurements

Local Windows desktop, hidden portable instances, four panes, 10,000 empty text files in the active pane. Five runs per build in alternating order. Times include process startup. The count is sampled on the application's status timer, so differences smaller than its 300 ms interval are noisy.

| Version | Median input idle | Median 10k ready | Median working set |
| --- | ---: | ---: | ---: |
| 1.1.059 | 238 ms | 2064 ms | 80.0 MiB |
| 1.1.100 candidate | 198 ms | 2208 ms | 80.4 MiB |

No universal speed improvement is inferred. Hardware touch, offline network shares, third-party shell extensions and every possible Windows build remain unverified. Portable state migration did not replace an installed copy.

## Reproduction

Use test.ps1 -Smoke, tools/panel-review.ps1 -Scale 125 and tools/benchmark.ps1 -Baseline <old-exe> -Candidate <new-exe>. For either PlaybackReview.cs or Showcase.cs, compile one source at a time as orclfx.tests.exe alongside a copy of orclfx.exe using the same framework compiler and WinForms, Drawing and program references as panel-review.ps1. Run on a Windows desktop with temporary sample data.
