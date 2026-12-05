# ScanTalon

A simple scanning app for Windows that talks directly to network scanners over **eSCL**
(the protocol behind AirScan/Mopria), without any vendor driver. USB scanners and other scanners
installed in Windows work too, through the Windows scanner service (WIA).
Built and tested against a current multifunction printer, and it should work with most recent network scanners.

## Features

- Finds scanners on the network automatically, over HTTP and HTTPS (mDNS `_uscan._tcp` and `_uscans._tcp`), or add one by
  IP address. Self-signed scanner certificates are accepted for local addresses only.
- **USB scanners** and other scanners installed in Windows (WIA) are listed next to the network scanners
- Glass (up to 1200 dpi) and document feeder (up to 35 sheets, max 300 dpi)
- **Preview with cropping**: a quick 75 dpi scan of the glass; drag to mark the area
- **Two-sided with the feeder**: in one pass when the feeder can scan both sides; otherwise scan the fronts, turn the
  stack, scan the backs, and the pages are merged in the right order
- **Multi-page PDF**: rotate, move (also by drag and drop) and delete pages, and save as one PDF.
  The JPEGs are embedded without recompression.
- **Searchable PDF**: Windows' built-in OCR (offline) lays invisible text over the image
- **PDF/A, JPEG, PNG and TIFF** as well as PDF, with a choice of image quality and an estimate of the file size
- **Send by e-mail, print**, and reopen recent files
- **PDF title, author and password**
- **Copy the recognised text** or save it as a .txt file
- **Select several pages** and rotate, delete, clean up or save only those
- **Clean up pages:** white paper, or crisp black and white
- **Turn pages upright** by reading which way the text runs
- **Undo and redo** of every change to the pages, and **restoring unsaved pages** after a crash
- **Scan profiles** for documents, receipts and photos, and your own
- **Crop a page** to the part you mark, and **scan to folder**: scan, name and save in one click, also with
  `Ctrl+Alt+S` from any program
- **Search the scanned pages** (`Ctrl+F`) with the hits marked on the page
- **Start a scan from the scanner's own panel** ("Scan to computer") on network scanners that offer it, with an
  entry per profile if you like, and **run in the background** by the clock, also from the start of Windows
- **Document details** read from the page: sender, sum, due date, account, KID and invoice number, ready to copy
  (or all at once for the online bank), corrected with a click and learned per sender, written into the PDF's
  properties, and **archive rules** that file documents in folders by kind and sender
- **Zoom in** on a page (`Ctrl` + mouse wheel, `Ctrl` + plus / minus, `Ctrl+0` to fit)
- **Hand saved documents on** to a program or script, a web address (Paperless-ngx, n8n, Power Automate, your
  own API, signed if you like), an e-mail address (an accounting inbox) or a folder, with every detail as JSON.
  A queue retries receivers that are away, and a log shows what was sent; see [docs/integrations.md](docs/integrations.md)
- **Before saving**, a script or web service of your own can set the details, the file name and the folder
- **Control from other programs**: `ScanTalon.exe --scan --profile "Receipt"`, or a local API with a key
- **Windows notifications** for scans started from another program, and "Undo" or "Try again" right in the messages
- **Erase** stamps, fingers and notes, and **remove punch holes** along the edges
- **Cut out photos** laid side by side on the glass, each straightened as its own page
- **Import pictures and PDFs** by menu, `Ctrl+O` or drag and drop, and add pages to the end of an existing PDF
- **Split a stack into several files** at printed separator sheets or blank pages, scanning it all in one go
- **Suggested file names** such as "2026-11-20 Faktura Acme AS.pdf", from the kind of document, the sender and the date read from the page, and saving straight into a folder without asking
- **Straightens crooked pages** automatically or per page, and **removes blank pages** from the feeder
- **English and Norwegian**, following the Windows language or chosen in the app; **light, dark or system theme**
- Remembers the scanner and settings between sessions
- **Menu bar, ribbon and status bar**: every command is in the menu with its shortcut, the everyday ones
  are large buttons in the ribbon, and the status bar shows the scanner, progress, the scan settings and the page

Shortcuts: `F5` scan · `F6` preview · `Ctrl+S` save · `Ctrl+N` new document · `Ctrl+F` / `F3` search · `Ctrl` + wheel or `Ctrl` + plus / minus zoom, `Ctrl+0` fit · `Esc` cancel.
While cropping: `Enter` crops · `Esc` leaves the page as it is.
In the page list: `R` / `Shift+R` rotate · `Ctrl+↑` / `Ctrl+↓` move · `Delete` delete.

Changes per version are listed in [CHANGELOG.md](CHANGELOG.md). Rules for contributing, enforced
by tests, are in [CONTRIBUTING.md](CONTRIBUTING.md).

## Build and run

```powershell
dotnet run --project src/ScanTalon.App
dotnet test
```

To make one `ScanTalon.exe` that runs on any 64-bit Windows 10 2004 or later without installing .NET:

```powershell
tools/publish.ps1
```

It is written to `artifacts/ScanTalon-<version>-win-x64/`, with a zip next to it.

Requires the .NET 10 SDK and Windows 10 2004 or later. Searchable PDF uses the Windows OCR
language packs (Settings → Time & language → Language); Norwegian is picked when installed.

## Testing without a scanner

`tools/ScanTalon.Simulator` is a pretend eSCL scanner. Start it and add `127.0.0.1:8090` in the app with "Add by address":

```powershell
dotnet run --project tools/ScanTalon.Simulator -- --profile duplex
dotnet run --project tools/ScanTalon.Simulator -- --list    # all profiles
```

| Profile | Behaviour |
| --- | --- |
| `basic` | Glass and a one-sided feeder with 3 sheets |
| `duplex` | Feeder that scans both sides in one pass |
| `feeder-only`, `platen-only` | One source only |
| `slow` | 503 before every page, and busy right after a job |
| `quirky` | Relative job address with a trailing slash, 410 at the end, a glass job that never ends, a resolution range, shared setting profiles, other XML prefixes, no feeder state |
| `jam`, `empty` | A paper jam after page 2; an empty feeder |
| `photos` | Three photos on the glass, two of them turned a little |

Pages show their side and number ("F1", "b2"). The integration tests in `tests/ScanTalon.Tests/Integration` start the
simulator on a free port and run the app's eSCL client against it.

## Architecture

```
src/
  ScanTalon.Domain          Document and pages (ScanDocument), scan settings, duplex merge, error codes
  ScanTalon.Application     CQRS with MediatR: commands, queries, notifications, logging pipeline
  ScanTalon.Infrastructure  eSCL client and mDNS discovery, WIA client (Windows scanners), page store on disk, PDF (PDFsharp),
                            image analysis (blank page, skew, rotation), OCR (Windows.Media.Ocr), separator sheets (ZXing)
  ScanTalon.App             WPF + WPF-UI (Fluent/Mica), MVVM with CommunityToolkit.Mvvm, localization
tools/
  ScanTalon.Simulator       A pretend eSCL scanner (ASP.NET Core) with profiles for real scanners' behaviour
tests/
  ScanTalon.Tests           Domain logic, eSCL XML (against answers recorded from a real scanner), client flow with a fake scanner,
                            image analysis and OCR on test pages, the PDF text layer (read with PdfPig),
                            and the repository rules
```

| Commands | Queries |
| --- | --- |
| `ScanPreviewCommand`, `ScanPagesCommand` | `DiscoverScannersQuery` |
| `ScanDuplexFrontsCommand`, `ScanDuplexBacksCommand`, `CancelDuplexCommand` | `GetScannerCapabilitiesQuery` |
| `RotatePageCommand`, `RotateAllPagesCommand`, `MovePageCommand`, `DeletePageCommand` | `GetScannerStatusQuery` |
| `ClearDocumentCommand`, `ExportPdfCommand`, `StraightenPageCommand` | `GetDocumentQuery`, `GetOcrLanguagesQuery` |

Commands that change the document publish `DocumentChangedNotification`; the UI then fetches the
new state with `GetDocumentQuery`.

### Window and brand

- The main window is made of user controls: `AppMenu`, `AppRibbon`, `ControlPanel`, `DocumentView`,
  `PagesPanel` and `AppStatusBar`. WPF-UI has no ribbon, so it is built from `RibbonButton` (large or
  small) and the `RibbonGroup` style in `Themes/Ribbon.xaml`.
- The logo, icon and colors live in [`assets/`](assets/README.md). The app links the files it needs from
  there; `BrandImages` swaps the light and dark variants when the theme changes, and the brand blue
  replaces a grey Windows accent.

### Localization

- User text lives only in `src/ScanTalon.App/Resources`: `Strings.resx` (English, the fallback) and
  `Strings.nb.resx` (Norwegian). The build generates a strongly typed `Strings` class, so C# uses `Strings.Key`.
- XAML uses `{loc:Tr Key}`, a binding to `Localizer.Instance`, so every text follows a language change live.
  Combo box items are options with a resource key, shown through `OptionTemplate`.
- Domain, Application and Infrastructure contain no user text: they throw `DomainException(ErrorCode)`,
  and the app shows the resource `Error_<Code>`, filled in with the exception's arguments.
- `LocalizationTests` checks that both files have the same keys and placeholders, that every error code
  has a text, and that no key is missing or unused.

### Post-processing

- **Blank page**: the page is analysed at about 100 dpi without a 4 % border. Ink is pixels below 60 % of
  the paper's brightness (the 95th percentile), so show-through does not count. Single pixels without ink
  neighbours (dust) are ignored. A page is blank with ≤ 120 ink pixels, while a single short line gives
  over 500. The limit is set cautiously.
- **Skew**: projection profile. The ink points are turned ±10° (coarse 0.5°, then fine 0.05°), and the
  angle where the row sums vary most wins. Without a clear peak the answer is 0, and the page is left alone.
- **OCR** runs when saving, on the page as shown (rotated), scaled down to at most 4200 px.

## eSCL in brief

1. `GET /eSCL/ScannerCapabilities`: what the scanner can do
2. `POST /eSCL/ScanJobs` with `ScanSettings` XML → `201 Created` + `Location`
3. `GET {job}/NextDocument` repeatedly: `200` = a page, `503` = not ready yet, `404` = done
4. `DELETE {job}` to cancel

Scanner quirks that are handled (seen on real hardware):
- After a page from the glass the job stays "Processing". The client ends it itself in the background, because the scanner does not answer `DELETE` until the scan head is back (5+ seconds).
- Right after a job the scanner answers `503` to new jobs for a few seconds, even when its status says "Idle". The client then retries.
- The first mDNS query is often lost, so discovery asks several times.

## Dependencies and licences

- **MediatR 12.5.0** (Apache 2.0). Version 13+ has a commercial licence, so 12.5 is pinned.
- **PDFsharp 6.2.4** (MIT). Version 6.5+ is AGPL with a licence check, so 6.2.4 is pinned.
- **WPF-UI** (MIT), **CommunityToolkit.Mvvm** (MIT), **Zeroconf** (MIT)
- **ZXing.Net 0.16.11** (Apache 2.0) to print and read the QR code on separator sheets
- Tests only: **PdfPig** (Apache 2.0) to read the PDFs' text layer, **Microsoft.CodeAnalysis.CSharp** (MIT)
  for the documentation rule

## Files

`%LOCALAPPDATA%\ScanTalon\`: `settings.json` (including language and theme), `scantalon.log`, and `Pages\`
with one folder per running window for the scanned pages of the session (removed on exit, or at the
next start after a crash).
