# ScanTalon

Et enkelt skanneprogram for Windows som snakker direkte med nettverksskannere over **eSCL**
(protokollen bak AirScan/Mopria). Det trengs ingen produsentdriver, WIA eller TWAIN.
Laget og testet mot en moderne multifunksjonsskriver, men bør virke med de fleste nyere nettverksskannere.

## Funksjoner

- Finner skannere automatisk på nettverket (mDNS `_uscan._tcp`), eller legg til med IP-adresse
- Glassplate (opptil 1200 dpi) og dokumentmater (opptil 35 ark, maks 300 dpi)
- **Forhåndsvisning med beskjæring**: rask skanning av glassplaten på 75 dpi, dra for å markere området
- **Tosidig via dokumentmateren**: skann forsidene, snu bunken, skann baksidene, og sidene flettes i riktig rekkefølge
- **Flersidig PDF**: roter, flytt (også med dra og slipp) og slett sider, lagre som én PDF.
  JPEG-ene legges inn uten ny komprimering.
- **Søkbar PDF**: Windows' innebygde tekstgjenkjenning (uten nett) legger usynlig tekst over bildet
- **Retter opp skjeve sider** automatisk eller per side, og **fjerner blanke sider** fra materen
- Husker skanner og innstillinger mellom øktene

Hurtigtaster: `F5` skann · `F6` forhåndsvis · `Ctrl+S` lagre PDF · `Esc` avbryt.
I sidelisten: `R` / `Shift+R` roter · `Ctrl+↑` / `Ctrl+↓` flytt · `Delete` slett.

Endringer per versjon står i [CHANGELOG.md](CHANGELOG.md).

## Bygg og kjør

```powershell
dotnet run --project src/ScanTalon.App
dotnet test
```

Krever .NET 10 SDK og Windows 10 2004 eller nyere. Søkbar PDF bruker språkpakkene for
tekstgjenkjenning i Windows (Innstillinger → Tid og språk → Språk); norsk velges når den finnes.

## Arkitektur

```
src/
  ScanTalon.Domain          Dokument og sider (ScanDocument), skanneinnstillinger, tosidig fletting
  ScanTalon.Application     CQRS med MediatR: kommandoer, spørringer, varsler, logging-pipeline
  ScanTalon.Infrastructure  eSCL-klient, mDNS-oppdagelse, sidelager på disk, PDF (PDFsharp),
                            bildeanalyse (blank side, skjevhet, rotasjon), OCR (Windows.Media.Ocr)
  ScanTalon.App             WPF + WPF-UI (Fluent/Mica), MVVM med CommunityToolkit.Mvvm
tests/
  ScanTalon.Tests           Domenelogikk, eSCL-XML (mot svar tatt opp fra en ekte skanner), klientflyt med falsk skanner,
                            bildeanalyse og OCR på testsider, tekstlaget i PDF-en (lest med PdfPig)
```

| Kommandoer | Spørringer |
| --- | --- |
| `ScanPreviewCommand`, `ScanPagesCommand` | `DiscoverScannersQuery` |
| `ScanDuplexFrontsCommand`, `ScanDuplexBacksCommand`, `CancelDuplexCommand` | `GetScannerCapabilitiesQuery` |
| `RotatePageCommand`, `RotateAllPagesCommand`, `MovePageCommand`, `DeletePageCommand` | `GetScannerStatusQuery` |
| `ClearDocumentCommand`, `ExportPdfCommand`, `StraightenPageCommand` | `GetDocumentQuery`, `GetOcrLanguagesQuery` |

Kommandoer som endrer dokumentet publiserer `DocumentChangedNotification`. GUI-et henter da ny
tilstand med `GetDocumentQuery`.

### Etterbehandling

- **Blank side**: siden analyseres på ca. 100 dpi uten 4 % kant. Blekk er piksler under 60 % av papirets lyshet
  (95-persentilen), så gjennomskinning ikke teller. Enkeltpiksler uten blekk-naboer (støv) ignoreres.
  Siden er blank med ≤ 120 blekkpiksler, mens én kort linje gir over 500. Grensen er satt varsomt.
- **Skjevhet**: projeksjonsprofil. Blekkpunktene dreies ±10° (grovt 0,5°, så fint 0,05°), og vinkelen
  der radsummene varierer mest vinner. Uten tydelig topp blir svaret 0, og siden røres ikke.
- **OCR** kjøres ved lagring, på siden slik den vises (rotert), og nedskalert til maks 4200 px.

## eSCL i korte trekk

1. `GET /eSCL/ScannerCapabilities` – hva skanneren kan
2. `POST /eSCL/ScanJobs` med `ScanSettings`-XML → `201 Created` + `Location`
3. `GET {jobb}/NextDocument` gjentatt: `200` = en side, `503` = ikke klar ennå, `404` = ferdig
4. `DELETE {jobb}` for å avbryte

Skannersærheter som er håndtert:
- Etter en side fra glassplaten blir jobben stående i «Processing». Klienten avslutter den selv i bakgrunnen, fordi skanneren ikke svarer på `DELETE` før skannerhodet er tilbake (5+ sekunder).
- Rett etter en jobb svarer skanneren `503` på nye jobber i noen sekunder, selv om status sier «Idle». Klienten prøver da på nytt.
- Det første mDNS-spørsmålet blir ofte borte, så oppdagelsen spør flere ganger.

## Avhengigheter og lisenser

- **MediatR 12.5.0** (Apache 2.0). Versjon 13+ har kommersiell lisens, derfor er 12.5 låst.
- **PDFsharp 6.2.4** (MIT). Versjon 6.5+ er AGPL med lisenssjekk, derfor er 6.2.4 låst.
- **WPF-UI** (MIT), **CommunityToolkit.Mvvm** (MIT), **Zeroconf** (MIT)
- Kun i testene: **PdfPig** (Apache 2.0) for å lese tekstlaget i PDF-ene

## Filer

`%LOCALAPPDATA%\ScanTalon\`: `settings.json`, `scantalon.log` og `Pages\`
(skannede sider i økten; ryddes ved neste oppstart).
