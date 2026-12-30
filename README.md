# OrclFX

(Formerly Orcl File Explorer.)

A light multi-pane file manager for Windows, in the spirit of xplorer2, made for wide and ultrawide
screens. Every pane hosts the **real Windows Explorer view**, so thumbnails, right-click menus,
drag and drop, renaming, columns and shell extensions behave exactly as in File Explorer.

![OrclFX with three panes](docs/screenshot.png)

**[Download the latest release](https://github.com/Oracooll/OrclFX/releases/latest)**:
a single `orclfx.exe`, no installer package and no admin rights needed.

## Features

### Shared shortcuts

Click the **cloud** beside the Shortcuts sort buttons to choose the OneDrive folder where this PC
should look for missing shortcuts. Each account shows its local folder and how many missing paths
it can resolve. Working paths stay unchanged. Identical labels at the same resolved path display
once. Choose **Use saved paths** to reset. This choice is local and does not rewrite the shared list.
The **Shared list** submenu controls the separate choice of where the list file is stored.

On each PC, sign in to the same OneDrive account and make sure its Documents folder is included in sync.
OrclFX uses `Documents\OrclFX\shortcuts.txt` under that OneDrive root even if Windows Documents
is on another drive. Automatic mode prefers OneDrive Personal. Right-click the Shortcuts strip and
choose **Shared list** to see the file location, reload the local copy, or choose Personal or Work
for the next launch. Changing accounts leaves each account's existing list in place.

Add a folder or file on one PC. Once OneDrive has delivered the change, OrclFX loads it on startup
and watches the file while running. Paths inside OneDrive use account-relative roots, so drive letters
and Windows profile names may differ. Local paths outside the synced tree still need to exist on each PC.
The list shares labels and paths, not the contents of the files. If OneDrive is unavailable, check
the list location before making changes. Reload reads from disk and cannot force a cloud download.

### New in 1.1.100

Press **Ctrl+Shift+P** to search commands. Open the main menu for **Pane tools**, **File tools**
and **Workspace settings**. [See the screenshots and download OrclFX](https://fx.oracooll.com/).

- Drag a tab between panes, duplicate it or swap whole tab sets. Use the side mouse buttons over
  a pane to navigate. Right-click a navigation arrow for history and a folder tab to set its pane home.
- Link two unlocked folder tabs to follow matching subfolders. A missing counterpart stops the link.
  Copy or move a selection to a visible pane after checking the destination path.
- Hide view or theme buttons, add a keyboard shortcut to a palette command, or enable thumbnail
  scaling for icon views. Explorer controls the supported sizes. The active local tab can restore
  up to 2,000 selected items after a scale restart unless you interact with the app first.
- Drop files as well as folders on Shortcuts. Double-click opens a file with Windows, while
  removing a shortcut leaves the file in place.
- Quick filter searches the current folder in a temporary window. Esc returns to your tab.
  Advanced search supports byte and date ranges and named searches. Copy a selection or file
  list as a table for a spreadsheet. Check a file against a SHA-256 digest or find exact duplicates.
- Batch rename regular files with a pattern like `Trip ###` or `Project {name}`. Check the preview.
  Undo covers the most recent batch in this session and skips conflicting paths.
- Compare folders with optional recursion and SHA-256 verification. Check the files to copy,
  verify the direction and confirm. **Replacing a file cannot be undone.** Target-only files
  stay put. Retry unresolved entries from the report. Sync skips links and online-only placeholders
  and does not reproduce empty directories.
- Space Viewer plays animated GIFs (up to 32 MiB and 16 megapixels). Press S to start a
  slideshow, pause or resume it, and Esc to stop. Select two pictures and choose **Compare two
  selected pictures** for linked zoom and pan. Click the checkbox to work independently.

**Panes and tabs**
- One to four panes side by side (Alt+1 … Alt+4). Each pane has its own tabs, remembered between
  sessions; panes you hide keep their tabs for when you show them again.
- Locked tabs (right-click a tab › Lock) never leave their folder: opening a folder from one opens
  it in a new tab, placed after the group of locked tabs (tabs the app opens never land between two
  locked tabs; you can still drag tabs anywhere).
- The active pane, the one you used last, is framed in your accent colour. The first click on an
  inactive pane only activates it.
- Tab colours (right-click a tab › Colour) tell similar tabs apart.
- **Layouts** (☰ › Layouts): save the panes, their widths and their tabs under a name, such as Work or
  Photos, and switch between them. They're shared between your computers through OneDrive, and a switch can
  be undone from the same menu.
- **Open terminal here** (Ctrl+Alt+T): Windows Terminal (or PowerShell) in the tab's folder.
- **Address bar**: click a folder of the path to go there, or the arrow after it to pick a subfolder.
  Click empty space in it to copy the folder's path; double-click it (or Ctrl+L) to type an address.
- **New folder** and **New text file** buttons next to Up create the item and let you type its name; the
  **Refresh** button next to them reads the folder again (Ctrl+R, F5).
- **Space Viewer**: press Space on a file for a large view with thumbnails on its left of the folder's pictures (each pane
  can be turned off in its title bar; Ctrl+wheel resizes the thumbnails up to 512 px). Wheel or Up / Down to
  zoom (it glides, drawn by the graphics card), drag to move, 1 for 100 %, F, middle click or double-click for
  full screen, I for the picture's details, [ and ] to turn it without losing quality, Del to move it to the
  Recycle Bin; Left / Right step through the folder, Space or Esc closes it. Touch: pinch to zoom, swipe to step,
  a finger moves a zoomed-in picture. The OrclFX icon at its top left opens its settings (mouse, wheel, full
  screen, background …).
- **Touch mode** (the hand button in the title bar): buttons, tabs, the address bar, dividers, menus and the rows of
  the tree and the Shortcuts pane become finger-sized, and the pane's buttons get a row of their own. Switching
  rebuilds the window, keeping your tabs. Tabs, dividers and the Shortcuts pane can be dragged with a finger in
  either mode.
- **Paste a picture as a file**: Ctrl+V with a picture on the clipboard (a screenshot, an image copied in a browser
  or an editor) saves it in the folder as a PNG named `Pasted image <date> <time>.png`, ready to be renamed.
- The status bar shows how big the selection is, folders included (counted in the background).
- Double-click empty space in a file list to go up one level.
- A tab on an unplugged drive or an offline share keeps its folder: it shows This PC until the folder is back,
  and opens it when you return to the tab.
- Drag a divider to resize: only that divider moves, and the panes to its right share the change
  equally. Double-click a divider to make all panes the same width.

**Side panes** (title bar or Alt+T / Alt+P / Alt+S)
- **Tree**: one folder tree that follows the active pane.
- **Preview**: previews the active pane's selected file with the Windows preview handlers
  (PDF, Office, images …). Text and code files are shown as text with a Search box. Handlers run outside the app, as in File Explorer; files without an out-of-process handler show a thumbnail.
- **Shortcuts**: a strip of favourite folders. Drag its title strip to the bottom, left, right or top of the window
  to move it there (like the Windows taskbar; also right-click › Position); it has its own view (right-click ›
  View, or Ctrl+mouse wheel over it). Drop folders onto it, double-click to open
  (Ctrl+double-click or middle-click for a new tab), F2 renames the real folder, sort icons on its
  header. The list is stored in the selected OneDrive (Documents\OrclFX) when available. Shortcuts to folders
  that don't exist on the current computer are dimmed and listed in a warning line.

**Find** (magnifier in the title bar, Ctrl+F or F3)
- Searches the folder open in the active pane and all its subfolders, and shows the results in a new
  tab of that pane, in the real Explorer list: open, right-click, preview and sort them as usual, with
  a Folder path column showing where each one is. Double-clicking a folder in the results opens it in
  that tab; Back or Up returns to the searched folder.
- Type part of a name (`report`), or patterns such as `*.pdf;*.docx`; folders that match are found
  too. The app's own search runs in the background, works everywhere (also in folders Windows doesn't
  index and on network drives), shows results as they come and can be stopped; it doesn't follow
  folder links, so nothing is found twice.
- **Also search inside files** hands the search to Windows Search, like File Explorer's search box:
  it finds words inside documents (Office, PDF, text …) in folders Windows indexes, and understands
  filters such as `kind:music`, `size:>10MB` or `date:this week`.
- Recent searches are remembered.

**View**
- **Interface scale**: use the title bar minus and plus buttons or Ctrl+- and Ctrl++ (including the keypad)
  to adjust by 5 percentage points from 75% to 200%. Scroll over the buttons or click the percentage for
  presets and a slider. Double-click the percentage or press Ctrl+0 to reset to 100%. The window rebuilds
  after a short pause. Scale is local to this computer and combines with the text size setting.
- All eight view modes have a button in the title bar (Details, List, Tiles, Content, Small, Medium, Large and
  Extra large icons), in the order Ctrl+mouse wheel goes through them; also in ☰ › View mode. Right-click a view button to make it the default for every folder you open (a green
  tick marks it); right-click it again to go back to each folder's own remembered view.
- **Themes** (the palette button in the title bar, or ☰ › Theme › Themes and text…): a window with a picture of
  OrclFX in the theme you choose and two pages.
  - *Themes*: twelve themes, six light (Light, Paper, Mint, Terracotta, Lavender, High contrast) and six dark (Dark,
    Graphite, Midnight, Forest, Plum, High contrast dark). Choose one by hand, or let the light and the dark one
    switch as Windows is set or by the hour (light from 7:00 until 18:00, say). Your own themes: right-click a theme
    to copy it, or *New theme…*; you pick the background, writing, accent, title bar and the line under it, and the
    rest is worked out. They're kept in your OneDrive (like the layouts), so all your computers have them, and can be
    exported and imported as `.orcltheme` files.
  - *Text and contrast*: text size (up to 150 %; the whole window grows with it, so nothing is cut off), font weight
    (normal, semibold, bold), focus visibility (a thicker frame round the active pane), border contrast, touch mode,
    and the presets Standard, Low vision and Tablet. Text size, weight and touch mode rebuild the window (your tabs
    stay) when you close the Themes window; the rest changes at once.
  - The title bar has quick buttons for the themes too: automatic, your light one, your dark one, Paper.
- The Explorer file lists are drawn by Windows, which doesn't let a program colour them. In a coloured theme
  (Paper, Mint ...) the active pane's list is white (or Windows' dark grey) and the others get a see-through tint of
  the theme's colour; clicking the Shortcuts pane makes its list white and tints all the file panes. A changed text
  size or weight reaches the file lists in the light themes: they then use Windows' older list style (as in Windows
  7), the only one that takes a font from a program, with more compact rows. Dark themes keep Windows' own list and
  font (the older list can't be made fully dark).
- **Bold text** (the B button in the title bar, or ☰ › Bold text) switches bold on and off in one click.
- ☰ › View options: show hidden files (Ctrl+H), file name extensions (Ctrl+E), auto-fit the Name column, natural number sorting,
  and folder sizes. Folder sizes are calculated in the background at low priority, skip network
  drives, never download OneDrive files, and turn themselves off if a scan gets out of hand.

## Keyboard shortcuts

| Keys | Action |
|---|---|
| Double-click empty space, Backspace, Alt+Up | Up one level |
| Alt+Left / Alt+Right | Back / Forward |
| Tab | Next pane |
| Ctrl+F, F3 | Find in this folder and its subfolders |
| Ctrl+T / Ctrl+W | New tab / close tab (middle-click a tab also closes it) |
| Ctrl+Shift+T | Reopen a closed tab (up to ten during this session) |
| Ctrl+G / Alt+Home | Jump to a folder / go to the active pane's home |
| Ctrl+Shift+C | Copy full paths |
| Ctrl+Shift+P | Search commands and see shortcuts |
| Ctrl++ / Ctrl+- / Ctrl+0 | Increase, decrease or reset interface scale |
| Ctrl+Tab / Ctrl+Shift+Tab | Next / previous tab |
| Ctrl+L, Alt+D, F4 | Edit the address |
| Ctrl+Alt+T | Open a terminal in this folder |
| Alt+1 … Alt+4 | One to four panes |
| Alt+T / Alt+P / Alt+S | Tree / Preview / Shortcuts pane |
| Ctrl+H | Show or hide hidden files |
| Ctrl+E | Show or hide file name extensions |
| Ctrl+R, F5 | Refresh the folder |
| Ctrl+V, Shift+Insert | With a picture (not files) on the clipboard: save it here as a PNG file |
| Ctrl+mouse wheel | Step through all views, smallest to largest (Details, List, Tiles, Content, Small, Medium, Large, Extra large icons) |
| Space | Space Viewer (a large view of the selected file, with thumbnails) |

## Install

1. Download `orclfx.exe` from the [releases page](https://github.com/Oracooll/OrclFX/releases/latest).
2. Run it and choose **Yes** to install for your Windows account. It goes to
   `%LOCALAPPDATA%\Programs\Orcl File Explorer`, appears in the Start menu, and can be removed from
   Settings › Apps.
3. Optional: right-click its taskbar icon › Pin to taskbar.

Once the [winget listing](https://github.com/microsoft/winget-pkgs/pull/446536) is approved, it can also be
installed with `winget install Oracooll.OrclFileExplorer` (and updated with `winget upgrade`).

**Updates:** the main menu (click the app icon at the top left, or the menu button in a pane) has
**Check for updates…**. It finds the newest release here on GitHub, checks the download (size,
SHA-256 checksum and version), saves your tabs, replaces the program and restarts it. Once a day the
app also checks by itself and shows a note in the status bar when a new version is out (it never
installs without asking; turn this off with **Check for updates automatically** in the menu).
Running a newer `orclfx.exe` by hand (or `orclfx.exe --install`) updates the installed copy too.
`orclfx.exe --portable` runs it without installing. `orclfx.exe --install --quiet` and
`orclfx.exe --uninstall --quiet` install or remove it without any windows (the exit code says whether it
worked); a quiet uninstall keeps your settings.

Windows SmartScreen may warn about a downloaded unsigned program: choose **More info › Run anyway**.
That's only needed once: installing (and updating) removes the browser's "downloaded from the internet"
mark from the installed program, so Windows doesn't ask "The publisher could not be verified" on every start.

**Requirements:** Windows 10 or 11 with .NET Framework 4.8, which Windows includes.

## Build from source

No SDK or IDE needed: the build uses the C# compiler that ships with Windows (.NET Framework 4.x).

```
powershell -ExecutionPolicy Bypass -File build.ps1
```

This produces `dist\orclfx.exe`. The icon is generated from `Icon.png` by `src\make-icon.ps1`.

The code is C# 5 with Windows Forms and the Shell COM interfaces, in [`src/`](src):

| Folder | What's in it |
| --- | --- |
| `src/` | `Program.cs` (startup), `MainForm.cs` (main window), `Installer.cs`, `AssemblyInfo.cs` (version) |
| `src/Core/` | Logic with no UI: shortcut-list merging, pane widths, the settings file, folder sizes, path and file helpers |
| `src/Panes/` | Explorer tabs, file panes, tree, preview and shortcuts panes |
| `src/UI/` | Title bar, tab strip, theme colours, splitters and other controls |
| `src/Interop/` | Windows API and Shell COM declarations |

### Tests

```
powershell -ExecutionPolicy Bypass -File test.ps1
```

Builds the app and the tests in `tests/` into `dist\tests\` and runs them. The tests cover the
`src/Core` logic and the preview worker. They need no extra packages and open no windows. Add `-Smoke` to also start the app
with throw-away settings and check that it opens, saves its settings and closes cleanly. GitHub runs
the tests on every push.

## Where things are stored

| What | Where |
|---|---|
| Tabs, layout and settings (this computer only) | `%APPDATA%\OrclFX\state.txt` (with a `.bak` copy) |
| Shortcuts list (shared by your computers) | `Documents\OrclFX\shortcuts.txt` in your OneDrive (see below) |
| Saved layouts (shared by your computers) | `layouts.txt` in the same folder |
| Your own themes (shared by your computers) | `themes.txt` in the same folder |
| Error log | `%APPDATA%\OrclFX\errors.log` |

The shared folder is `Documents\OrclFX` when Documents is backed up to OneDrive, or
`OneDrive\Documents\OrclFX` when your OneDrive has a Documents folder (so computers with and without the
backup share it). Without either, the list stays on that computer in `%APPDATA%\OrclFX`.
Versions up to 1.1.014 used `DualPane` folders. Newer versions move the settings and merge the old shortcuts
list into the new one, again whenever a computer still on an old version has changed it, so nothing is lost
while your computers update one by one. Once all are updated, the old `OneDrive\DualPane` folder can be
deleted. When OneDrive keeps two versions of the list (two computers changed it before syncing, leaving a
`shortcuts-<computer>.txt` copy), the copy is merged in and removed.

## Notes

- Switching between light and dark restarts the window, keeping your tabs and layout, because
  Windows applies some light/dark choices only when an app starts.
- Only one window runs at a time; launching the app again brings the open window to the front.
- See [CHANGELOG.md](CHANGELOG.md) for the version history, and [IDEAS.md](IDEAS.md) for suggestions kept for later. Versions are `major.minor.build` with a
  three-digit build (1.1.058).

## License

[PolyForm Noncommercial 1.0.0](LICENSE.md): free to use, modify and share for any noncommercial
purpose (personal use, study, hobby projects, charities, schools, public bodies). Selling it or
using it to make money is not permitted. Because it restricts commercial use, this is
source-available software rather than "open source" in the OSI sense.
