# Working in the background

ScanTalon can stay ready by the clock, so a scan can be started without opening the window: from the
scanner's own panel, with a keyboard shortcut, or from another program. All of these are in the **Scan** and
**File** menus.

## From the scanner's panel

**Scan → Start scans from the scanner's panel** puts this computer on the panel of network scanners that offer
"Scan to computer" (WS-Scan). Pick the computer on the panel, and ScanTalon scans, names and saves the
document like [Scan to folder](scanning.md#scan-to-folder).

**Scan → Profiles on the scanner's panel** adds an entry per [profile](scanning.md#profiles), so "Receipt" or
"Photo" can be chosen right on the panel.

The first time, Windows may ask whether ScanTalon may receive messages on the network: the scanner sends its
"start" message to the computer.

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
