<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo/scantalon-logo-dark-tagline.png">
    <img src="assets/logo/scantalon-logo-light-tagline.png" alt="ScanTalon" width="520">
  </picture>
</p>

<p align="center">
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4?logo=windows&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="WPF and WPF-UI" src="https://img.shields.io/badge/UI-WPF%20%2B%20WPF--UI-087DAB">
  <img alt="eSCL and WIA" src="https://img.shields.io/badge/scanners-eSCL%20%7C%20WIA-55C9EE">
  <img alt="English and Norwegian" src="https://img.shields.io/badge/languages-English%20%7C%20Norsk-152334">
  <a href="LICENSE"><img alt="MIT License" src="https://img.shields.io/badge/license-MIT-2EA043"></a>
  <a href="https://github.com/brudvik/ScanTalon/releases"><img alt="Latest release" src="https://img.shields.io/github/v/release/brudvik/ScanTalon?label=release&color=152334"></a>
</p>

**ScanTalon** is a scanning app for Windows that talks directly to network scanners over **eSCL** (the protocol
behind AirScan and Mopria), without any vendor driver. USB scanners installed in Windows work too. It scans,
cleans up and names your documents, reads the details of invoices and receipts, files them in the right
folder, and hands them on to the programs and services you use. Text recognition runs on your own computer,
offline.

![ScanTalon with an invoice: the details are read and ready to copy for payment](docs/screendumps/document-details.png)

## Features

### [Scanning](docs/features/scanning.md)

Finds network scanners on its own, or adds one by address. Glass with preview and cropping, document feeder
with two-sided scanning (also on feeders that only scan one side), profiles for documents, receipts and
photos, and **Scan to folder**: scan, name and save in one click.

### [Working with pages](docs/features/pages.md)

Rotate, move, delete and select several pages, with undo and redo. Crop, erase stamps and notes, remove
punch holes, whiten the paper, straighten, flatten curved book pages and turn pages upright. Search the scanned
text, save it as an editable Word document, zoom, and import pictures and PDFs.

<p>
  <img src="docs/screendumps/scanned-pages.png" alt="Pages scanned from the feeder" width="49%">
  <img src="docs/screendumps/search.png" alt="Searching the scanned pages" width="49%">
</p>

### [Document details and archiving](docs/features/document-details.md)

Reads the kind of document, the sender, the amount, the due date, the account, the KID and the invoice number,
checking every check digit. **Copy for payment** puts them on the clipboard for the online bank, a correction
is learned per sender, and **archive rules** file each document in a folder by kind and sender.

### [Saving](docs/features/saving.md)

PDF, PDF/A, JPEG, PNG and TIFF, searchable PDF, title, author and password, and file names such as
`2026-12-01 Faktura Eksempel Kontor AS.pdf` made from what the page says. Split a stack into several files at
blank pages or separator sheets, e-mail and print.

<p>
  <img src="docs/screendumps/save-options.png" alt="The save options" width="49%">
  <img src="docs/screendumps/archive-rules.png" alt="Archive rules" width="49%">
</p>

### [Integrations](docs/features/integrations.md)

Hand every saved document on: to a program or script, a web address (Paperless-ngx, n8n, Power Automate, your
own API, signed if you like), an e-mail address such as an accounting inbox, or a folder, with every detail as
JSON. A queue retries receivers that are away, a log shows what was sent, and a step **before saving** can let
your own script or service decide the details, the name and the folder.

<p>
  <img src="docs/screendumps/actions-paperless.png" alt="Actions after saving" width="49%">
  <img src="docs/screendumps/sent-documents.png" alt="The log of sent documents" width="49%">
</p>

### [Working in the background](docs/features/background.md)

Start scans from the **scanner's own panel** or its **Scan to network folder**, with **`Ctrl+Alt+S`** from any
program, or from scripts with `ScanTalon.exe --scan --profile "Receipt"` and a local API. ScanTalon can stay in the
notification area and start with Windows.

### [The window, languages and themes](docs/features/interface.md)

Menu bar, ribbon and status bar, keyboard shortcuts for everything, **English and Norwegian**, and a light,
dark or system theme.

## Getting started

Requires 64-bit **Windows 10 2004** or later.

- **Install:** download
  [ScanTalon-Setup.exe](https://github.com/brudvik/ScanTalon/releases/latest/download/ScanTalon-Setup.exe)
  from the newest release and run it. It installs for your user only, needs no administrator rights and no
  installed .NET, and keeps ScanTalon up to date by itself. Prefer no installation? Take
  `ScanTalon-Portable.zip` from the same [release](https://github.com/brudvik/ScanTalon/releases/latest).
- **From source:** with the .NET 10 SDK, `dotnet run --project src/ScanTalon.App`.
- **No scanner at hand?** Start the [scanner simulator](docs/development.md#testing-without-a-scanner) and add
  `127.0.0.1:8090` with *Add by address*.

The first start shows a short guide: pick the scanner, the save folder and what you scan most.

## Documentation

| | |
|---|---|
| [Scanning](docs/features/scanning.md) | Scanners, glass and feeder, profiles, Scan to folder |
| [Working with pages](docs/features/pages.md) | Arranging, cleaning up, search, import |
| [Document details and archiving](docs/features/document-details.md) | Details, payment, archive rules |
| [Saving](docs/features/saving.md) | Formats, file names, splitting, PDF details |
| [Integrations](docs/features/integrations.md) | Actions after saving, before saving, queue, log, local API |
| [Working in the background](docs/features/background.md) | The scanner's panel, a watched folder, the shortcut, the notification area |
| [The window, languages and themes](docs/features/interface.md) | Layout, shortcuts, languages, themes |
| [Development](docs/development.md) | Building, the simulator, architecture, eSCL, dependencies |

Changes per version are in [CHANGELOG.md](CHANGELOG.md). Rules for contributing, enforced by tests, are in
[CONTRIBUTING.md](CONTRIBUTING.md).

## License

ScanTalon is open source under the [MIT License](LICENSE): use, change and share it freely, also in other
products, as long as the copyright notice goes along. The libraries it uses are MIT or Apache 2.0 licensed;
their notices are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

Made by **Kjell Arne Brudvik**: [kjell.arne@brudvik.org](mailto:kjell.arne@brudvik.org) ·
[github.com/brudvik](https://github.com/brudvik). Questions, ideas and bug reports are welcome as
[issues](https://github.com/brudvik/ScanTalon/issues).
