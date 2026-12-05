# Scanning

ScanTalon talks to network scanners directly over **eSCL**, the protocol behind AirScan and Mopria, so no
vendor driver is needed. Scanners installed in Windows, such as USB scanners, work too, through the
Windows scanner service (WIA).

![The main window with three pages scanned from the feeder](../screendumps/scanned-pages.png)

## Getting started

The first time, a short guide asks three things: the scanner, the folder documents are saved in, and what
you scan most. Everything can be changed later in the panel on the left. The guide is under
**Help → Getting started …**.

![The first-start guide](../screendumps/getting-started.png)

## Finding the scanner

- Network scanners are found by themselves, over HTTP and HTTPS (mDNS `_uscan._tcp` and `_uscans._tcp`).
  The first answer is often lost on the network, so ScanTalon asks several times.
- Not listed? Open **Add by address** and type the scanner's IP address or name.
- Scanners with HTTPS often use a self-signed certificate. ScanTalon accepts it only from addresses on the
  local network.
- USB scanners and other scanners installed in Windows are listed next to the network scanners.
- The chosen scanner and settings are remembered between sessions. The status bar shows the scanner, whether
  it is ready, and whether there is paper in the feeder.

![The main window, ready to scan](../screendumps/main-window.png)

## Glass and feeder

Choose **Flatbed glass** or **Document feeder** under *Source*. The sizes, colour modes and resolutions on
offer are the ones the scanner says it supports.

- **Preview** (`F6`) makes a quick, low-resolution scan of the glass. Drag in the image to mark the part to
  scan, drag inside the marking to move it, and double-click to remove it.
- **Scan** (`F5`) scans the marked part, or the whole page.
- **Two-sided with the feeder:** in one pass when the feeder can scan both sides. Otherwise ScanTalon scans
  the fronts, asks you to turn the stack, scans the backs, and puts the pages in the right order.
- **Remove blank pages** leaves out empty pages from the feeder, such as the blank backs of one-sided
  letters. Show-through from the other side and dust do not count as content.
- **Straighten crooked pages** turns each page a little, as far as needed to make the lines level.
- **Turn pages upright** reads which way the text runs, and turns pages that came in upside down or
  sideways.

![Preview of the glass, ready for marking the area to scan](../screendumps/preview.png)

## Profiles

A profile remembers a set of choices: source, size, colour, resolution, two-sided, clean-up and searchable
PDF. **Document**, **Receipt** and **Photo** come with the app. Save your own with the button next to the
profile list. When you change a setting yourself, the profile shows *Custom*.

## Scan to folder

**Scan to folder** scans, names and saves in one go, without any questions. It uses the save folder, the
[file name pattern](saving.md#file-names), the [archive rules](document-details.md#archive-rules) and the
[actions after saving](integrations.md).

The same can be started:

- with **`Ctrl+Alt+S`** from any program, when the global shortcut is turned on;
- from the **scanner's own panel** ("Scan to computer") on network scanners that offer it, with an entry for
  each profile if you like (see [Working in the background](background.md));
- from the scanner's **Scan to network folder**, which ScanTalon picks up from a watched folder (see
  [From a folder](background.md#from-a-folder));
- from a script or another program, with `ScanTalon.exe --scan --profile "Receipt"` or the local API (see
  [Control ScanTalon from other programs](integrations.md#control-scantalon-from-other-programs)).

## Photos and stacks

- **Cut out photos:** lay several photos on the glass. Each is found, straightened and becomes a page of its
  own.
- **Split a stack into several files:** scan a whole pile in one go and split it into files at blank pages,
  or at separator sheets printed from ScanTalon (they carry a QR code). The separator sheets and blank pages
  are left out. See [Saving](saving.md#splitting-a-stack).

## Without a scanner

The [scanner simulator](../development.md#testing-without-a-scanner) is a pretend network scanner for
trying ScanTalon, or developing it, without hardware. The screenshots here were taken with it.
