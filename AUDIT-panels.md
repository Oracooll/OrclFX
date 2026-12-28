# OrclFX panel audit, 1.1.060–080

The checks below are against the evolving integrated checkout. They are five review passes, not independent published binaries or five different Windows machines. Each row describes the work actually checked for that change.

1. Trace the implementation from the command or control to its effect.
2. Check invariants and failure branches in source, with isolated unit tests for the data layer.
3. Exercise the implementation against a fresh session in an STA WinForms harness with temporary local files.
4. Repeat with dark theme, touch and 200% UI scale. Include a live shell-host move and swap after navigation.
5. Review the fixes and repeat the integrated checks with an explicit restart selection, custom shortcut and narrow window. The maintained harness is in tools/panel-review.ps1.

| Patch | 1 • Entry | 2 • Boundary | 3 • Integration | 4 • Stress | 5 • Regression |
|---|---|---|---|---|---|
| .060 | Dispatch before Ctrl+T | Empty, 13 pushes, 10 pops, metadata | Restored colour | Reopened before transfer | No repeat on held key |
| .061 | Ctrl+Shift+C | Unicode CRLF list | Real shell selection | Unicode path | Preserves clipboard on empty selection |
| .062 | Mouse filter | X1, X2, modifiers, unknown button | Native Back | Linked Back | Consume button-up without a second navigation |
| .063 | Tab menu and Alt+Home | Atomic merge across panes | Local home file | Saved home | Portable state override used |
| .064 | Right-click history | Revisited path, branching, 64-entry limit | Back and Forward | Linked both ways | Failed navigation clears pending visit |
| .065 | Ctrl+G | Case, query order, cap | History follows navigation | Live MRU | Network check moved off UI thread |
| .066 | Selection or folder | TSV cells, Unicode, formula prefix, sizes | Shell view directories | Real file and subfolder | Clipboard sequence guards async export |
| .067 | Captured drag | Cancel restores position | Locked tab host move | Live HWND unchanged | Native view survived transfer |
| .068 | Tab and pane menus | Copy state independent of original | Different tab object | Locked colour duplicate | No host shared |
| .069 | Choose partner | No changes to pane weights | Both active indices | Open shell hosts exchanged | Owner references preserved |
| .070 | Target submenu | Visible panes only | One destination | 1 and 4 panes | No destination when alone |
| .071 | Confirmation and Shell API | Reject same folder and empty selection | Native two-file copy | Unicode names | Both target files present |
| .072 | Confirmation and Shell API | Descendant, dot segments, roots, drive-relative | Native two-file move | Unicode names | Originals moved, target present |
| .073 | Paired unlocked tabs | Root boundaries and missing branch | Matched child directories | Back and Forward | Unlinks on transfer |
| .074 | Palette | Built-in key display omissions reported | Invoke registered command | Custom binding | Default key labels added |
| .075 | Hidden groups | Missing theme commands reported | Loaded both flags | Restore groups | Palette theme entries added |
| .076 | Chord dispatch | Reserved key protection | Binding issued new tab | Save after dispatch | No collision with restore shortcut |
| .077 | Save and restart | Malformed path queue issue reported | Saved selected local file | Restart at 200% | Selected file restored |
| .078 | Width calculation | Check hidden groups | Scale stayed visible | Touch and high scale | Reduced width, nonnegative scale position |
| .079 | View application | Cumulative scaling concern reported | Size bounds | 200% clamp | Recheck actual size and avoid reapplying known scaled sizes |
| .080 | Open and remove | Network rename issue reported | File shortcut added | Original survives removal | Network rename menu restricted |

## Scope of verification

Nine PanelDataTests cover closed tab state, paths, mouse decoding, saved homes, history, quick jump, TSV, destination checks and linked paths. The optional STA test starts the form invisibly and uses Explorer views, directly calls handlers and shell operations on a private pair of folders. It never uses the user's clipboard. Build it on Windows with tools/panel-review.ps1 -Scale 125 or -Scale 200.

Physical X-button devices, actual drag gestures, transfer cancellation and collision dialogs, offline network shares, touch hardware and Excel import remain manual checks. Shell operations can partially complete before a cancellation. A moved tab keeps its live browser. A duplicate starts a new browse at the tab's saved folder. Find results reopen at their search root. Home settings are per computer. Recently visited folders and closed tabs are per session.

## Final 1.1.100 bug hunt

All regression runs use a fresh pair of folders. The full sequence transfers the same live Explorer browser through panes 2, 3, 4 and 1 while checking the HWND, active tab, uniqueness and owner of every open tab after each step. It moves a sole tab, closes and restores a moved tab, verifies Ctrl+T and F5 pass through, tests visibility of destinations across pane counts and closes after saving four panes. Two-file copy and move use real Windows Shell APIs, with no overwrite dialogs expected.

1. At 100% the four-pane sequence passed. Review found pending focus requests of a formerly active source tab could run after a transfer.
2. At 200% rechecked with guards on stale focus, an input timestamp on the side mouse buttons, and checks against disposed browsers before asynchronous linked navigation. Added a missing target child assertion. Passed.
3. At 75% repeated the sequence, including the missing child test, with a dark theme, touch controls and the narrowed window. Passed.
4. At 125% with the dark touch configuration the above checks passed, including saving and restoring a local selection at fractional scale.
5. A temporary copy of the same harness set theme=1, touch=0 and width 960 instead of 1350. At 100% it passed with a title client width of 944 and scale control at x=506. The final save preserved panes=4 and the moved browser was destroyed on close.
