# Changelog

Alle merkbare endringer i prosjektet dokumenteres i denne filen.

Formatet følger [Keep a Changelog](https://keepachangelog.com/no/1.1.0/),
og prosjektet bruker [semantisk versjonering](https://semver.org/lang/no/).

## [Unreleased]

## [0.1.0] - 2026-12-04

### Added

- Skanning direkte over eSCL (AirScan/Mopria), uten produsentdriver, WIA eller TWAIN.
- Automatisk oppdagelse av skannere på nettverket (mDNS `_uscan._tcp`), og tilkobling med IP-adresse.
- Skanning fra glassplaten og fra dokumentmateren, med valg av størrelse, farge, oppløsning og innholdstype.
- Forhåndsvisning av glassplaten på 75 dpi, der du drar med musa for å velge området som skal skannes.
- Tosidig skanning via dokumentmateren: forsidene først, så baksidene etter at bunken er snudd. Sidene flettes i riktig rekkefølge.
- Dokument med flere sider: rotere, flytte (også med dra og slipp) og slette sider.
- Lagring som PDF. JPEG-bildene legges inn uten ny komprimering.
- Innstillinger og valgt skanner huskes mellom øktene (`%LOCALAPPDATA%\ScanTalon\settings.json`).
- Loggfil (`%LOCALAPPDATA%\ScanTalon\scantalon.log`).
- Fluent-utseende (WPF-UI) som følger lys og mørk modus i Windows.
- CQRS-arkitektur med MediatR, og tester for domene, eSCL-XML og skanneflyten.
