# Working in the background

ScanTalon can stay ready by the clock, so a scan can be started without opening the window: from the
scanner's own panel, from a folder the scanner saves into, with a keyboard shortcut, or from another program.
All of these are in the **Scan** and **File** menus.

## From the scanner's panel

**Scan → Start scans from the scanner's panel** puts this computer on the panel of network scanners that offer
"Scan to computer" (WS-Scan). Pick the computer on the panel, and ScanTalon scans, names and saves the
document like [Scan to folder](scanning.md#scan-to-folder).

**Scan → Profiles on the scanner's panel** adds an entry per [profile](scanning.md#profiles), so "Receipt" or
"Photo" can be chosen right on the panel.

The first time, Windows may ask whether ScanTalon may receive messages on the network: the scanner sends its
"start" message to the computer.

Some scanners accept the subscription but only list their maker's own software under "Scan to computer". On
such a scanner, use the watched folder below with the scanner's "Scan to network folder" instead.

## From a folder

**Scan → Bring in scans from a folder** watches a folder, and **Scan → Choose the watched folder …** picks it.
Every picture or PDF that arrives there is read, named and saved in the save folder, like
[Scan to folder](scanning.md#scan-to-folder), with the [archive rules](saving.md) and the
[actions after saving](integrations.md).

Use it with the scanner's own **Scan to network folder**, which network scanners have offered for years and
which needs no software from the maker:

1. Make a folder for the scanner, for instance `C:\Scans\Inbox`, apart from the save folder. ScanTalon refuses
   a watched folder that is the save folder or lies inside it, or the other way round, as every saved
   document would arrive again.
2. Share it: right-click the folder → **Properties** → **Sharing** → **Advanced Sharing**, tick
   **Share this folder**, and under **Permissions** give a Windows user change rights. A separate local user
   with a password, only for the scanner, keeps your own password off the scanner.
3. In the scanner's web page (type its address in a browser), add a network folder:
   `\\COMPUTER\Inbox`, with that user and password. Many scanners let you save it as a shortcut on the panel.
4. In ScanTalon, choose the folder and turn on **Bring in scans from a folder**.

Choose **PDF** on the scanner for documents of several pages: each file becomes one document in ScanTalon,
split by blank pages or separator sheets if you have chosen so.

- **Profiles:** a subfolder named after a [profile](scanning.md#profiles), such as `Inbox\Receipt`, saves
  with that profile's format, name pattern and settings. Give each panel shortcut its own subfolder.
- **The originals** are kept in the subfolder `Imported`; delete them when you no longer need them. Files that
  cannot be read go to `Failed`.
- A file is taken only once the scanner has finished writing it. While a scan or a save runs in the window,
  the file waits.
- Scans that arrive while ScanTalon is closed are brought in at the next start. With
  **Keep running by the clock when closed** they are brought in at once.

## With a shortcut

**Scan → Ctrl+Alt+S scans to folder from any program** turns on a global shortcut. The taskbar button shows
the progress, and a Windows notification tells where the document was saved.

## By the clock

- **File → Keep running by the clock when closed:** closing the window leaves ScanTalon in the notification
  area, so the panel and the shortcut still work. Click the icon to open the window, or right-click it for
  *Scan to folder* and *Exit*.
- **File → Start with Windows, in the background:** ScanTalon starts hidden when you sign in.
- Only one ScanTalon runs per Windows user. Starting it again shows the window that is already open.

## Notifications

A scan started from the panel, the shortcut or another program ends with a Windows notification. Messages in
the window offer **Undo** or **Try again** where that makes sense, for instance after a save or a failed
action.

## From other programs

`ScanTalon.exe --scan --profile "Receipt"` and the local API let scripts, Stream Deck and Power Automate
Desktop start scans and fetch the result. See
[Control ScanTalon from other programs](integrations.md#control-scantalon-from-other-programs).

![Settings for control from other programs, with examples](../screendumps/remote-control.png)
