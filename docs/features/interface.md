# The window, languages and themes

![ScanTalon in the light theme](../screendumps/light-theme.png)

## Layout

- **Menu bar:** every command, with its shortcut.
- **Ribbon:** the everyday commands as buttons, grouped as *Scan*, *Page*, *Document* and *View*.
- **Panel on the left:** the scanner, the scan settings, post-processing and the save options.
- **Page in the middle**, with zoom in the corner. A preview of the glass is shown here too.
- **Page list on the right**, and below it the [document details](document-details.md).
- **Status bar:** the scanner and whether it is ready, the progress of a scan, the scan settings and the
  page number.

## Languages and themes

- **English and Norwegian.** ScanTalon follows the Windows language, or the one chosen under **View →
  Language**. Every text changes at once, without a restart.
- **Light, dark or system theme** under **View → Theme**.

## Keyboard shortcuts

| Keys | Does |
|---|---|
| `F5` | Scan |
| `F6` | Preview |
| `Ctrl+S` | Save |
| `Ctrl+N` | New document |
| `Ctrl+O` | Import pictures and PDFs |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo |
| `Ctrl+F`, `F3` / `Shift+F3` | Search, next / previous hit |
| `Ctrl+Shift+C` | Copy the recognised text |
| `Ctrl` + wheel, `Ctrl` + plus / minus, `Ctrl+0` | Zoom in or out, fit |
| `Esc` | Cancel |
| `Ctrl+Alt+S` | Scan to folder from any program (when turned on) |

While cropping, `Enter` crops and `Esc` leaves the page as it is. In the page list, `R` / `Shift+R` rotate,
`Ctrl+↑` / `Ctrl+↓` move and `Delete` deletes.

## Installing and updating

`ScanTalon-Setup.exe` installs ScanTalon for your Windows user, without administrator rights, with
shortcuts on the desktop and in the Start menu. It is removed under Settings → Apps; the settings stay, so
a reinstall carries on where it left off.

ScanTalon looks for a new version on GitHub shortly after it starts and then once a day, and downloads it
in the background. When it is ready, a message offers **Restart now**; otherwise the new version is used
the next time ScanTalon starts. **Help → Check for updates** looks at once, and **Help → Look for new
versions by itself** turns the automatic looks off. Only GitHub is contacted, and nothing about you or your
computer is sent.

## About

**Help → About ScanTalon** shows the version (also in the title bar), who made ScanTalon with a contact
address and links to GitHub, and the licence: open source under the MIT License, with the licences of the
components it includes.

## Files

ScanTalon keeps its settings, its log and the pages of the running session in `%LOCALAPPDATA%\ScanTalon\`.
**Help → Open the log folder** opens it. See [Development](../development.md#files) for the details.
