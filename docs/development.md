# Development

How to build ScanTalon, try it without a scanner, and find your way in the code. Rules for contributing,
enforced by tests, are in [CONTRIBUTING.md](../CONTRIBUTING.md); changes per version are in
[CHANGELOG.md](../CHANGELOG.md).

## Contents

- [Build and run](#build-and-run)
- [Testing without a scanner](#testing-without-a-scanner)
- [Architecture](#architecture)
- [eSCL in brief](#escl-in-brief)
- [Dependencies and licences](#dependencies-and-licences)
- [Files](#files)

## Build and run

```powershell
dotnet run --project src/ScanTalon.App
dotnet test
```

To make the installer and the portable zip, which run on any 64-bit Windows 10 2004 or later without
installing .NET:

```powershell
dotnet tool restore     # once: the Velopack CLI (vpk), pinned in dotnet-tools.json
tools/publish.ps1
```

The app is published self-contained to `artifacts/ScanTalon-<version>-win-x64/` with `LICENSE.txt` and
`THIRD-PARTY-NOTICES.txt` beside it. [Velopack](https://velopack.io) packs that folder into
`releases/<version>/` (ignored by git):

| File | What it is |
|---|---|
| `ScanTalon-Setup.exe` | Installs for the current user, without administrator rights, to `%LOCALAPPDATA%\ScanTalonApp`, with shortcuts on the desktop and in the Start menu and an entry under Settings → Apps |
| `ScanTalon-Portable.zip` | The same app to unpack and run from any folder |
| `ScanTalonApp-<version>-full.nupkg`, `-delta.nupkg` | What installed copies download to update; the delta holds only what changed |
| `releases.win.json` | The list of versions with their SHA-256, read by the app when it looks for updates |

The Velopack app id is `ScanTalonApp`, not `ScanTalon`: uninstalling deletes the install folder, and
`%LOCALAPPDATA%\ScanTalon` holds the settings and the log, which are kept.

### Updates

An installed ScanTalon looks for a new version in the GitHub releases a minute after start and then once a
day (`UpdateService`), downloads it in the background and offers "Restart now". A downloaded version is
also put in place at the next start. Help → Check for updates looks at once, and the automatic looks can be
turned off there. Velopack runs first in `Program.Main`, before WPF, so the installer, the updater and the
uninstaller can start ScanTalon with their own arguments. Before uninstalling, ScanTalon removes its start
with Windows entry and its notification registration.

To try an update before publishing it, install the older version's `ScanTalon-Setup.exe`, pack the newer
one with `tools/publish.ps1`, and start the installed app with the environment variable
`SCANTALON_UPDATE_SOURCE` set to the newer version's `releases/<version>` folder. Help → Check for updates
then offers it as if it came from GitHub.

### Releasing

The version is set in one place, `<Version>` in `Directory.Build.props`. The app reads it from its own
assembly and shows it in the title bar, the About dialog and the local API's `/status`. A release:

```powershell
tools/publish.ps1 -Version 0.4.0            # set the version, date the changelog, commit, test, build and pack
tools/publish.ps1 -Release                  # tag v0.4.0, push, and create the GitHub release with the files
tools/publish.ps1 -Version 0.4.0 -Release   # both in one go
```

`-Version` turns the `[Unreleased]` section of `CHANGELOG.md` into the version's section, dated today,
and commits it with `Directory.Build.props` as "Release 0.4.0". `-Release` needs a clean working tree and
the [GitHub CLI](https://cli.github.com/) signed in (`gh auth login`). It runs the tests, tags the commit,
fetches the previous release's package (so the update can be a delta), pushes the branch and the tag, and
creates the release with the changelog section as its notes. `vpk upload` then adds the Velopack files,
and the installer and the portable zip get the steady names `ScanTalon-Setup.exe` and
`ScanTalon-Portable.zip`, so `releases/latest/download/ScanTalon-Setup.exe` always gives the newest. A
version with a pre-release part (`0.4.0-beta.1`) becomes a pre-release, which installed copies do not
update to. An existing release is never replaced.

The author's name, contact address and links shown in the About dialog are also set in
`Directory.Build.props` (`Authors`, `RepositoryUrl` and the `AssemblyMetadata` items).

When a package is added or upgraded, add it with its licence to `THIRD-PARTY-NOTICES.txt`; the test
`Every_package_the_app_ships_is_in_the_third_party_notices` fails until it is there.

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
- The logo, icon and colors live in [`assets/`](../assets/README.md). The app links the files it needs from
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

ScanTalon itself is under the [MIT License](../LICENSE). `tools/publish.ps1` puts a copy, `LICENSE.txt`, next
to the exe and in the zip.

- **MediatR 12.5.0** (Apache 2.0). Version 13+ has a commercial licence, so 12.5 is pinned.
- **PDFsharp 6.2.4** (MIT). Version 6.5+ is AGPL with a licence check, so 6.2.4 is pinned.
- **WPF-UI** (MIT), **CommunityToolkit.Mvvm** (MIT), **Zeroconf** (MIT)
- **ZXing.Net 0.16.11** (Apache 2.0) to print and read the QR code on separator sheets
- **Velopack 1.2.161** (MIT) to install and update; the `vpk` tool of the same version packs the releases
- Tests only: **PdfPig** (Apache 2.0) to read the PDFs' text layer, **Microsoft.CodeAnalysis.CSharp** (MIT)
  for the documentation rule

## Files

`%LOCALAPPDATA%\ScanTalon\`: `settings.json` (including language and theme), `scantalon.log`, and `Pages\`
with one folder per running window for the scanned pages of the session (removed on exit, or at the
next start after a crash).
