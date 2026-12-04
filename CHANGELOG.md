# Changelog

Alle merkbare endringer i prosjektet dokumenteres i denne filen.

Formatet følger [Keep a Changelog](https://keepachangelog.com/no/1.1.0/),
og prosjektet bruker [semantisk versjonering](https://semver.org/lang/no/).

## [Unreleased]

### Added

- **Søkbar PDF**: teksten leses når PDF-en lagres (Windows' innebygde tekstgjenkjenning, uten nett), og legges som usynlig tekst nøyaktig over bildet. Du kan søke i PDF-en og markere og kopiere tekst. Norsk velges automatisk når språkpakken finnes, og språket kan endres.
- **Rett opp skjeve sider**: vinkelen på tekstlinjene måles, og siden dreies rett (0,3–10°). Det skjer automatisk ved skanning (kan slås av, og gjelder ikke foto), og med knappen «Rett opp skjev side» per side.
- **Fjern blanke sider** ved skanning fra materen. Ved tosidig skanning skjer det etter flettingen, så tomme baksider forsvinner uten at parene forskyves. Svak gjennomskinning fra baksiden, støv og støy regnes ikke som innhold, og sider fra glassplaten fjernes aldri.
- Melding etter skanning om hvor mange sider som ble rettet opp eller fjernet, og fremdrift per side mens teksten leses.
- `tools/make-test-pages.ps1` lager testsidene (tekst, skjeve sider, én linje, blank med gjennomskinning).
- Fremdrift under skanning: en liten statuspille («Skanner – 3 sider så langt …») med Avbryt-knapp, i stedet for et mørkt overlegg. Du ser sidene etter hvert som de kommer inn, og fremdriften vises også for baksidene ved tosidig skanning.
- Markeringen på forhåndsvisningen kan flyttes ved å dra inne i den, og størrelsen vises i millimeter.
- Hurtigtaster i sidelisten: `R` / `Shift+R` roterer, `Ctrl+↑` / `Ctrl+↓` flytter siden.
- App-ikon, og vinduet husker størrelse og plassering (også maksimert).
- Skannerlisten viser navn og IP-adresse på hver sin linje.
- `tools/make-icon.ps1` for å lage app-ikonet på nytt.

### Changed

- Skanning fra glassplaten er omtrent 5 sekunder raskere: jobben avsluttes nå i bakgrunnen i stedet for å vente på at skanneren svarer.
- Avbryt virker med en gang. Tidligere ventet appen opptil 5 sekunder på svar fra skanneren.
- Bildene av sidene lastes i bakgrunnen, så vinduet ikke hakker med sider på 600 dpi.
- Valgt side vises med en diskret ramme i aksentfargen i stedet for en blå flate.
- Programfilen heter nå `ScanTalon.exe`.
- Appen krever nå Windows 10 versjon 2004 eller nyere (bruker Windows' bilde- og tekstgjenkjennings-API-er).

### Fixed

- Området på forhåndsvisningen regnes ut fra bildets faktiske størrelse. Det gir riktig markering også når skanneren leverer mindre enn den oppgir.
- Uventede feil ved tilkobling til skanneren vises nå til brukeren og forsvinner ikke stille.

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
