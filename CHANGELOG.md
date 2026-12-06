# Changelog

All notable changes to this project are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and the project uses [semantic versioning](https://semver.org/).

## [Unreleased]

### Changed

- README: smaller wording fixes, and the background section now says notification area, as the documentation does.

## [0.6.0] - 2026-12-05

### Added

- **Bring in scans from a folder:** Scan → Bring in scans from a folder watches a folder, typically one shared on the network as the destination of the scanner's own "Scan to network folder". Each scan that arrives is named, read and saved in the save folder like Scan to folder, with the archive rules and the actions after saving (source `folder`). A subfolder named after a profile uses that profile, so panel shortcuts such as "Receipt" or "Mail" can each have their own folder. A file is only taken once the scanner has finished writing it; the original is kept in the subfolder `Imported`, and files that cannot be read go to `Failed`. Scans that arrived while ScanTalon was closed are brought in at the next start. This starts a scan at the scanner also where its "Scan to computer" only lists the maker's own software.
- **Flatten curved pages:** Edit → Flatten curved page (also in the ribbon) pulls the lines of a book page or a thick booklet straight where the page bends towards the spine. It fits a curve through the words of each text line and shifts every column of the image so the lines come out level, widens the text squeezed towards the spine (measured from the width of the letters across the page) and lifts the shadow along the spine to the paper's own brightness; undo brings the page back. A flat page, or one with too little text to show its shape, is left alone with a message saying so.
- **Save the text as a Word document:** File → Save text as … now offers Word (`.docx`) besides plain text. The recognised lines are joined into paragraphs, words split at a line end are joined again, larger text becomes a *Heading 1*, and each scanned page starts on a new page. Written without any extra library.
- **Cloud storage:** the documentation explains how to save to OneDrive, Google Drive, Dropbox or a NAS through the folder their desktop app keeps in step, as the save folder or with Copy to a folder.

### Changed

- **Polished dialogs:** every dialog now shares one frame: a fixed width from a few sizes, a larger title, the same 24-pixel margins as the buttons, and text aligned to the left instead of justified. Content is no longer cut off at the bottom, buttons beside a text box or list are as high as the field, lists show a frame and an icon while they are empty, and the local API is turned on with a switch like the other options.
- **White paper lifts shadow:** besides making the paper white, it now evens out shadow that runs along the page, such as the dark band at a book's spine on the glass or the grey edge where the lid did not close. Pictures and logos are not taken for shadow and keep their darkness.

### Fixed

- On a page whose text leans, the positions of the recognised words were those of the text turned level, so the invisible text of a searchable PDF and the details read from the page could lie a little off the words. The positions are now turned back by the text's angle.

## [0.5.0] - 2026-12-05

### Added

- **Installer and automatic updates:** `ScanTalon-Setup.exe` installs ScanTalon for the current user without administrator rights, with shortcuts and an entry under Settings → Apps; `ScanTalon-Portable.zip` runs without installing. An installed ScanTalon looks for new versions on GitHub after start and once a day, downloads them in the background (only what changed, when it can), and offers "Restart now"; otherwise the new version is used at the next start. Help → Check for updates looks at once, and the automatic looks can be turned off. Uninstalling keeps the settings and removes the start with Windows entry. Built with [Velopack](https://velopack.io); `tools/publish.ps1 -Release` builds and uploads all of it.

### Changed

- The release no longer has a single `ScanTalon.exe` in a zip: the app is installed as a folder, so it starts without unpacking itself first.

## [0.4.0] - 2026-12-05

### Added

- **Open source under the MIT License:** the terms are in `LICENSE`, and the licences of the components inside the exe in `THIRD-PARTY-NOTICES.txt`. Both go along with the exe in the zip, and a test fails when a package is added without its notice.
- **About** shows who made ScanTalon, with a contact address, links to GitHub and the source code, and the licence. The title bar shows the version.
- **Releases on GitHub:** `tools/publish.ps1 -Version 0.4.0 -Release` sets the version in one place, dates the changelog, runs the tests, builds the zip into `releases/`, tags the commit and creates the GitHub release with the zip and the changelog notes. The app reads its version from the build, so the title bar, About and the local API follow by themselves.
- **Send by e-mail:** a new kind of action sends the saved file(s) as attachments through an SMTP server (port 587 with STARTTLS), for instance to the receipt inbox of an accounting program. The subject takes placeholders, and the password is stored encrypted. A server that cannot be reached or says it is busy waits in the queue, while a refusal is reported at once.
- **Sent documents:** a log of the last 200 actions run, kept on disk. It shows when, which action, which file, how it went and what the receiver answered, including tests and steps before saving. For a selected entry it offers "Run again" (with the action as it is set up now), "Open file" and "Open" where the receiver put the document. It opens from a button in the Save card or from File → Sent documents.
- **Before saving:** a program or web address can run before the file is written. It gets the details, the text of the first pages and the suggested name as JSON, and may answer with other details, a file name and a folder, which override the name pattern and the archive rules. The folder must be under the save folder or a full path on a drive: network paths and `..` are refused, since the answer may come from a service or from recognised text. Amounts and dates in an answer must be in the fixed form, and accounts and KIDs must pass their check digits, so a mistake cannot put a wrong sum or account on a payment. A step that fails leaves the save as planned and says so.
- **Signed webhooks and a document id:** each document gets an id (the SHA-256 of its files), sent in the JSON and as `X-ScanTalon-Id`, so a receiver can recognise a document it gets twice. With a signing secret, each call carries `X-ScanTalon-Timestamp` and `X-ScanTalon-Signature` (HMAC-SHA256 of the timestamp and the body), so a receiver can also refuse a recorded call sent again. Redirects are not followed, and only the first megabyte of an answer is read. The JSON also holds the recognised text of the pages that were read. When the answer names a `url`, a `link` or a Location, the test and the log offer to open it.
- **Control from other programs:** `ScanTalon.exe --scan [--profile "Name"]` scans into the save folder, also when handed to the ScanTalon that already runs. A local API on localhost (off by default, with a key) offers `GET /status`, `POST /scan` (answers with the saved document), `GET /last` and `GET /last/file`, for Stream Deck, Power Automate Desktop and scripts. It listens on IPv4 and IPv6 loopback only, and does not start if another program holds either. It checks the Host header, compares the key in constant time, and refuses bodies it cannot read (chunked, wrong length).
- **Sharing a setup:** export the actions to a JSON file without passwords, secrets, header values or a sign-in in the address, and import them on another computer. Imported actions come in turned off, so nothing from someone else's file runs before the user has read it.
- **Queue for actions after saving:** a document whose web address or folder cannot be reached (no network, a server that is down or busy, a network share that is gone) waits and is handed on later by itself. It is tried again after 1, 5 and 15 minutes, then every hour, and at once when the network comes back. The queue is kept on disk without any tokens, so it survives a restart, and it is tried as soon as ScanTalon starts. After a day without an answer, or when the receiver refuses, ScanTalon gives up and says so, with "Try again" (and a Windows notification when the window is out of sight). The Save card shows what is waiting, with "Try now" and "Discard".

### Changed

- **Documentation:** the README now opens with the logo, badges, a short description and a screenshot, and gives each area of the app a short section that links to its own page under `docs/features/` (scanning, pages, document details and archiving, saving, integrations, working in the background, the window). The pages show screenshots taken in English with the dark theme and the scanner simulator, kept in `docs/screendumps/`. The technical part (building, the simulator, architecture, eSCL, dependencies) moved to `docs/development.md`, and the integration guide to `docs/features/integrations.md`.

### Fixed

- The sender is found when it shares a row with the document type, as on invoices with the company name on the left and "Faktura" on the right: the row is now split where its words stand far apart, where before the whole row was skipped. Of several lines in about the same size, the top one is taken, so a table heading further down no longer wins over the company name.
- The restore question after an unexpected exit said "1 page that were not saved"; it now has its own sentence for one page, in English and Norwegian.
- The column headings in the archive rules dialog stood at different heights.
- An action can no longer stop the save or the actions after it, whatever the receiver does (a broken character set, a connection dropped halfway): it fails or waits in the queue. A mail server that never answers gives up after 100 seconds instead of keeping ScanTalon busy, and a folder from a step before saving that cannot be made leaves the file in the save folder.
- A scan with a profile from the scanner's panel (and now the command line and the local API) did not select that profile, so `{profile}` in the file name and the profile condition of actions saw the settings as "Custom".

## [0.3.0] - 2026-12-05

### Added

- **Scanner simulator** (`tools/ScanTalon.Simulator`): a pretend network scanner for trying the app without hardware. Profiles reproduce what real scanners do: a two-sided feeder, feeder or glass only, slow pages, a busy scanner after a job, odd job addresses and endings, resolution ranges, a paper jam, an empty feeder and photos on the glass. The pages show their number and side ("F1", "b2") so the order of a two-sided scan can be checked at a glance. The tests run the real eSCL client against it.
- **Save as PDF/A, JPEG, PNG or TIFF**, chosen under "Save" in the left panel. PDF/A-1b is for archiving. JPEG and PNG write one file per page, numbered in page order ("Letter-1.jpg", "Letter-2.jpg", padded to "01" from ten pages up), and TIFF puts every page in one file. Image files are turned upright as the pages are shown.
- **Image quality:** "As scanned" keeps the scanner's images untouched, "Smaller file" compresses them harder, and "Smallest" also lowers the resolution to 150 dpi for e-mail. The pages keep their paper size.
- **File size estimate** under the format ("About 2.4 MB"), worked out by saving one page in the chosen format and quality.
- "Save as …" (`Ctrl+Shift+S`) in the File menu.
- **Suggested file names** from a pattern, `{docdate} {title}` to begin with, which gives names like "2026-11-20 Faktura Acme AS.pdf". `{title}` is the kind of document ("Faktura", "Invoice", "Kvittering", …) and the sender, and `{docdate}` the date written in the document, both read from the first page with text recognition (and kept, so a searchable PDF does not read the page again). Also `{date}`, `{time}`, `{n}` and `{profile}`. An example of the result is shown under the pattern.
- **Send by e-mail:** File → Send by e-mail saves the document with the current settings and opens a new message with it attached in the default mail program (Simple MAPI). Mail apps that cannot be opened this way get the file shown in Explorer instead.
- **Print:** File → Print (Ctrl+P) prints the pages on any printer, each fitted to the paper.
- **Recent files:** File → Recent files lists the last eight saved files.
- **PDF details:** title, author and an optional password (AES-256) in the Save card. The author is remembered; the password never is. PDF/A cannot have a password.
- **Copy the text:** Edit → Copy text (Ctrl+Shift+C) puts the recognised text of the document (or of the selected pages) on the clipboard; File → Save text as … writes it to a .txt file. The text language is now always shown when more than one is installed.
- **Select several pages:** Ctrl- and Shift-click (or Ctrl+A) in the page list; rotate, delete and clean up then work on every selected page, and "Save selected pages as …" saves only those. A right-click menu on the list holds the page commands.
- **Clean up pages:** "White paper" makes grey or yellowed paper white and the text darker while keeping colours; "Black and white" makes pure black-and-white pages with a threshold that follows the page, so text in a shadow stays readable. Both give smaller files and can be undone.
- **Turn pages upright:** pages whose text lies upside down or sideways are turned, judged by reading the text with Windows' text recognition. As a switch for every scan (Post-processing), or for the whole document from the Edit menu and the ribbon. Pages with too little text are left alone. Lossless: only the page's rotation changes.
- **Restore unsaved pages after a crash:** the page list is kept next to the scanned images, so if ScanTalon or Windows stops unexpectedly, the next start offers to restore the pages ("Not now" keeps them for later). A normal close leaves nothing behind.
- **Undo and redo** (`Ctrl+Z`, `Ctrl+Y`, Edit menu and ribbon) for every change to the pages: deleting, turning, moving, straightening, cutting out photos, importing, scanning and "New". The last 30 changes are kept.
- **Scan profiles:** "Document" (feeder, gray, 300 dpi, straightened, blank pages removed, searchable PDF), "Receipt" (glass, gray, searchable) and "Photo" (glass, colour, 600 dpi, photos cut out, JPEG) set up the scan and the saving in one click. "Save settings as profile …" keeps your own; the selection shows "Custom" when a setting is changed. What the scanner cannot do falls back to the nearest it can.
- **Cut out photos:** lay several photos, receipts or cards on the glass and each becomes its own page, cut out tightly and straightened (Page → "Cut out photos", or the "Cut out photos" switch for every glass scan). Found from the white lid with the smallest turned rectangle around each item; cut at full resolution.
- **Import pictures and PDFs** (File → "Import pictures or PDF …", `Ctrl+O`, or drop files on the window): JPEG, PNG, TIFF (every page), BMP, GIF and the pages of PDFs are added to the end of the document, so scanned pages can be mixed with a phone photo or a PDF from an e-mail. Phone photos are turned upright, transparent parts become white, and PDF pages are rendered at 300 dpi.
- **Add to existing PDF …** in the File menu adds the document's pages to the end of a PDF that is already saved, searchable when "Searchable PDF" is on.
- **Split a stack into several files** when saving: at separator sheets (File → "Print separator sheet …" gives an A4 sheet with a QR code that only ScanTalon writes, so QR codes on invoices do not count) or at blank pages. The separators, and the blank back of a separator sheet, are left out; each file gets its own suggested name. Blank page removal is held back while splitting at blank pages.
- **Save without asking:** Save (`Ctrl+S`) can put the file straight into a chosen folder with the suggested name, numbered "(2)" when the name is taken. "Save as …" still asks.
- **Crop a page:** Page → Crop (also in the Edit menu and the page list's right-click menu) shows the page with a marker; drag over the part to keep and press Crop or Enter (Esc leaves it). Works on rotated pages too, keeps every pixel of the kept part, and can be undone.
- **Scan to folder:** one button that scans, names and saves without questions. The new pages go straight into the save folder (now always shown in the Save card) with the file name pattern, format and splitting chosen. When everything in the list is saved already, the list is cleared first, so it shows just the new batch; unsaved pages are kept and left out of the file.
- **Search the document:** Ctrl+F (Edit → Find, or "Search" in the ribbon) opens a search bar over the page. Every hit is marked on its page, the current one more strongly; Enter or F3 goes to the next hit and Shift+Enter or Shift+F3 to the previous. Words are found with Windows' text recognition, so it works on scanned pages before they are saved; the first search reads every page, and the text is kept for the next one.
- **Eraser:** Page → Erase marks part of a page, such as a stamp, a finger or a note in the margin, and wipes it in the colour of the paper around it. Mark and erase as many parts as needed, then press Done. Each erase can be undone.
- **Remove punch holes:** Page → Punch holes fills the round holes of a hole punch along the edges of the selected pages in the colour of the paper. Text, logos and dots in the margin are left alone.
- **Global shortcut:** with Scan → "Ctrl+Alt+S scans to folder from any program" on, Ctrl+Alt+S runs "Scan to folder" from any program, also when ScanTalon is minimised. The taskbar button flashes when it is done, and shows progress while anything runs.
- **Reading ahead:** the text of new pages is read in the background while the scan goes on, so search, suggested names and a searchable PDF no longer wait for every page to be read.
- **Document details:** under the page list, what the document is and who sent it ("Faktura from Example AS"), with the numbers needed to pay it: sum, due date, account, KID, invoice number, date and organisation number. Each has a copy button that copies the value ready for the bank (no spaces in a KID or an account). Account, KID and organisation number must pass their check digits, so a phone number is never offered as an account.
- **Archive rules:** saved documents can be filed in sub-folders by kind and sender ("Faktura" → "Bills\{sender}\{year}"), when saving without asking and with "Scan to folder"; the save dialog opens in the rule's folder. When you save a document from a sender through the save dialog in another folder, ScanTalon remembers it and files the next one from that sender there too. Rules are edited under Save → "Rules …".
- **Buttons in messages:** "Undo" after deleting pages, "New", cleaning up, straightening, cutting out photos, turning upright and importing; and the step that usually helps after a failure: "Try again" for a busy scanner, "Scan from the glass" for an empty feeder, "Find scanners" when the scanner is gone, "Install a language" for missing text recognition.
- **Windows notifications:** when a scan started with Ctrl+Alt+S finishes while you work in another program, a notification says what was saved, with Open and Show in folder.
- **Zoom:** `Ctrl` + mouse wheel zooms in on the page about the mouse, `Ctrl` + plus / minus about the middle, and `Ctrl+0` fits it again; also with the buttons in the corner of the page. Drag the enlarged page with the mouse (the middle button while cropping or erasing) or scroll; `Shift` + wheel scrolls sideways. Zoom works while cropping and erasing too, for a precise mark.
- **First-start guide:** the first start, before any scanner is chosen, shows three choices — the scanner (found while the guide is open), the save folder and what you scan most — and the shortcuts worth knowing. Help → "Getting started" shows it again.
- **Start scans from the scanner's panel:** with Scan → "Start scans from the scanner's panel" on, this computer appears on the network scanner's panel under "Scan to computer" (WS-Scan, as in Windows). Picking it there runs "Scan to folder" here, with the settings chosen in the app, and a notification says what was saved. Each computer and user has its own entry; ScanTalon leaves the panel when it closes. Windows may ask once whether ScanTalon may receive messages from the network.
- **Copy for payment:** one button in the document details puts the account, the KID and the sum on the clipboard for the online bank. With Windows' clipboard history on, they go in as three entries: Ctrl+V pastes the account, and Win+V offers the KID and the sum. Without it, they are copied as one text.
- **Correct the details:** a pencil next to each number in the document details corrects it, and the four numbers a payment needs are always listed on an invoice, so a missing one can be filled in. Accounts, KIDs and organisation numbers must pass their check digits. ScanTalon learns from the correction where that sender writes the number ("Betales senest") and reads the next document from the sender that way.
- **Details in the PDF:** saved PDFs get a subject ("Faktura from Example AS"), tags (kind and sender) and the details read from the document as properties of their own (sender, sum, due date, account, KID, invoice number, dates), in a form that does not depend on the language. PDF/A gets the subject and tags only, as it allows no properties it cannot describe. Turned off under Save → PDF details.
- **Profiles on the scanner's panel:** under Scan → "Profiles on the scanner's panel", each ticked profile gets an entry of its own on the scanner's panel ("Receipt - OFFICE-PC"). Picking it scans to the folder with that profile, and the choices in ScanTalon are put back afterwards.
- **Run in the background:** with File → "Keep running by the clock when closed", closing the window keeps ScanTalon in the notification area, so Ctrl+Alt+S and the scanner's panel keep working; click the icon to open it, or right-click for "Scan to folder" and "Exit". "Start with Windows, in the background" starts it there when you sign in. Starting ScanTalon a second time shows the copy that runs already instead of starting another.
- **After saving:** hand every saved document on, whether it was saved from the window, Scan to folder, Ctrl+Alt+S or the scanner's panel. An action can run a program or script, send to a web address (a JSON webhook, or a file upload with form fields) or copy to a folder. Templates are included for a program, a PowerShell script, a webhook, an upload, Paperless-ngx and a folder. Placeholders such as `{file}`, `{sender}` and `{amount}` fill in the details. Programs also get everything as JSON on standard input and as `SCANTALON_*` environment variables, and web addresses get the same JSON. Each action can be limited to a kind, sender or profile, and has a test button that uses the last saved file. A failure is shown with "Try again" and never undoes the save. Header values (tokens) are stored encrypted for the Windows user. Values from the page can never become commands: programs are started without a shell, with each argument on its own. See `docs/integrations.md`.
- Scanners that report their resolutions as a range instead of a list now offer the usual steps inside the range (75–1200 dpi), instead of only 75, 150 and 300 dpi.

### Changed

- "Save PDF" is now "Save", and saves in the chosen format. "Open PDF" opens the file saved last, whatever its format.
- Pages edited while a scan runs are now undone together with the scan, in one step. Before, undo restored the list as it was at the edit, which also dropped the pages scanned after it.
- "Cut out photos" has its own icon, so it is not confused with the new "Crop".
- "Back to preview" is no longer in the ribbon, which now fits the window; it is still in the View menu.

### Fixed

- The "Open" and "Show in folder" buttons after saving were never shown in the message bar.
- "Quit without saving" did not close the window; it took a second try.
- After "Scan to folder", the saved pages could still count as unsaved, so quitting or "New" asked about them.
- The question before quitting or starting anew said "1 page that are not saved as PDF". It now says the document has changes that are not saved, whatever the format.

## [0.2.0] - 2026-12-05

### Added

- `tools/publish.ps1` builds one self-contained `ScanTalon.exe` (no .NET installation needed) and a zip of it in `artifacts/`.
- **English and Norwegian.** The app follows the Windows language (Norwegian for nb, nn and no, English otherwise) and can be switched to either language. Every text changes at once, without a restart.
- **Theme choice:** same as Windows, light or dark, also without a restart. Both choices are under View → Language and View → Theme, and are remembered.
- **Searchable PDF:** the text is recognised when the PDF is saved, using Windows' built-in OCR (offline), and laid as invisible text exactly over the image. You can search the PDF and select and copy text. Norwegian is picked automatically when the language pack is installed, and the language can be changed.
- **Straighten crooked pages:** the angle of the text lines is measured and the page is turned straight (0.3–10°). This happens automatically when scanning (it can be turned off, and does not apply to photos), and per page with the "Straighten page" button.
- **Remove blank pages** when scanning from the feeder. For two-sided scans this happens after the merge, so empty backs disappear without shifting the pairs. Faint show-through from the other side, dust and noise do not count as content, and pages from the glass are never removed.
- A message after scanning says how many pages were straightened or removed, and progress is shown per page while the text is recognised.
- `tools/make-test-pages.ps1` creates the test pages (text, crooked pages, a single line, blank with show-through).
- Progress while scanning ("Scanning – 3 pages so far …") with a Cancel button in the status bar, instead of a dark overlay. You see the pages as they arrive, also for the backs of a two-sided scan.
- The selection on the preview can be moved by dragging inside it, and its size is shown in millimetres.
- Keyboard shortcuts in the page list: `R` / `Shift+R` rotate, `Ctrl+↑` / `Ctrl+↓` move the page.
- **Menu bar** with File, Edit, Scan, View and Help. Every command is there with its keyboard shortcut, including the new `Ctrl+N` for a new document, "Rotate all pages", opening the log folder and an About dialog with the version.
- **Ribbon** under the menu, with large labelled buttons in the groups Scan, Page, Document and View. In two-sided mode the Scan group shows "Front sides" and "Back sides" instead of "Scan". Disabled buttons still show their tooltip.
- **Status bar** with the scanner and its state, progress with Cancel, front sides waiting for their backs, the settings the next scan will use ("Flatbed glass · A4 · Color · 300 dpi") and "Page 3 of 5".
- **Brand assets** in `assets/`: the ScanTalon logo, mark and app icon in light and dark variants. The app uses them for the window and title bar icon, the empty view and the About dialog, following the theme.
- The window opens centered on the screen with the size it had last time (also maximised).
- The scanner list shows name and IP address on separate lines.
- Repository rules enforced by tests: no file over 300 lines, XML documentation on every type and non-private member, no Norwegian text outside the resource files, and both languages complete (same keys and placeholders, a text for every error code, no missing or unused keys). See `CONTRIBUTING.md`.
- **HTTPS scanners:** the network search also finds scanners that offer eSCL over HTTPS (`_uscans`). A scanner that offers both is listed once, with HTTP. The self-signed certificates such scanners use are accepted for local addresses only (private and link-local IP addresses, `.local` and single-label names).
- An address typed without `http://` or `https://` is tried over HTTP first and then over HTTPS.
- **USB scanners:** scanners installed in Windows (USB scanners, and network scanners added in Windows) are listed next to the network scanners and work with the same settings, preview, two-sided scanning and post-processing, through the Windows scanner service (WIA). The scanner list shows "Windows scanner driver" under their name. Pages from such a scanner's feeder appear together when the job is done, and an empty feeder, a paper jam or an unplugged scanner gives the usual clear message.
- **One-pass two-sided scanning** for feeders that scan both sides at once: the switch then reads "Two-sided" and "Scan" takes both sides in one go, in reading order. "Back sides come out upside down" also applies here, for originals printed to flip on the short edge. Feeders that scan one side keep the two-pass flow.

### Changed

- The lower layers no longer contain user text: they report an `ErrorCode`, which the app translates. Log messages are in English.
- The code is documented throughout in English, and the main window and view model are split into smaller parts.
- Scanning from the glass is about 5 seconds faster: the job is now ended in the background instead of waiting for the scanner to answer.
- Cancel works at once. Before, the app waited up to 5 seconds for the scanner to answer.
- Page images are loaded in the background, so the window does not stutter with 600 dpi pages.
- The selected page is shown with a subtle frame in the accent colour instead of a blue fill.
- "Add by address" now looks like the combo boxes around it (same box, height, text position and chevron).
- The scan, page and document buttons moved from the side panels into the ribbon, and the gear button's language and theme choices into the View menu. The side panels now only hold the settings and the page list.
- "Open PDF" and "Show in folder" stay available for the last saved PDF, also after the message has closed.
- When the Windows accent color is grey, the app uses the ScanTalon blue instead of Windows' default blue.
- The executable is now called `ScanTalon.exe`.
- The app now requires Windows 10 version 2004 or later (it uses Windows' imaging and OCR APIs).
- Each running window keeps its scanned images in a folder of its own, so starting the app twice no longer deletes the first window's pages.

### Fixed

- Pages from a cancelled or failed scan, and edits made after (or during) saving, now count as unsaved, so closing or "New document" asks first.
- Pressing Delete selects the next page again, so it can be pressed repeatedly.
- "Cancel two-sided" is disabled while the backs are being scanned; using it there discarded every back.
- Page edits are disabled while a PDF is being saved.
- Error messages from page commands are shown translated instead of as technical text.
- The app keeps following the Windows theme after closing was cancelled, and a grey Windows accent is replaced by blue also after a light/dark switch.
- Status requests no longer pile up while the scanner is unreachable.
- Finding the default OCR language no longer loads a language model once per installed language; it is worked out once, and the engine is reused for recognition.
- An address typed without `http://` that does not answer now gives a clear message after a few seconds, instead of waiting for the network timeout several times. Picking another scanner in the list meanwhile is no longer undone when the attempt ends.
- An address typed with a port (such as `192.168.1.20:8443`) is also tried over HTTPS on that port, not on 443.
- Self-signed scanner certificates are also accepted for local names such as `scanner.lan`, `printer.home.arpa` and `scanner.internal`.
- Windows scanners: only resolutions the driver really scans at are offered. A driver that silently rounded the resolution made the pages too large or too small in the PDF. Settings the driver refuses give a clear message.
- Images are no longer left on disk when straightening or blank-page analysis fails or is cancelled, or when two-sided backs cannot be merged; failed saves leave no `.tmp` files.
- A dropped connection while a scan job is created or a page is fetched is reported as "scanner unreachable" instead of a technical error.
- The preview no longer fails for a scanner that lists no resolutions, and a scan area smaller than the minimum no longer throws.
- A scanner that advertises an empty resource path or name over mDNS is still found.
- The selection on the preview is calculated from the image's actual size. This gives the right selection also when the scanner delivers less than it says.
- Unexpected errors when connecting to the scanner are now shown to the user instead of disappearing silently.

## [0.1.0] - 2026-12-04

### Added

- Scanning directly over eSCL (AirScan/Mopria), without vendor drivers, WIA or TWAIN.
- Automatic discovery of scanners on the network (mDNS `_uscan._tcp`), and connecting by IP address.
- Scanning from the glass and from the document feeder, with a choice of size, colour, resolution and content type.
- A 75 dpi preview of the glass, where you drag with the mouse to choose the area to scan.
- Two-sided scanning with the document feeder: the fronts first, then the backs after turning the stack. The pages are merged in the right order.
- Documents with several pages: rotate, move (also by drag and drop) and delete pages.
- Saving as PDF. The JPEG images are embedded without recompression.
- Settings and the chosen scanner are remembered between sessions (`%LOCALAPPDATA%\ScanTalon\settings.json`).
- Log file (`%LOCALAPPDATA%\ScanTalon\scantalon.log`).
- Fluent look (WPF-UI) that follows light and dark mode in Windows.
- CQRS architecture with MediatR, and tests for the domain, the eSCL XML and the scan flow.
