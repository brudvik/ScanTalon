# Working with pages

Scanned and imported pages are listed on the right. The page in the middle is the one selected. Every change
can be undone.

![Searching the scanned pages, with the hits marked](../screendumps/search.png)

## Arranging pages

- **Rotate** a page left or right (`R` / `Shift+R`), or every page at once.
- **Move** a page up or down (`Ctrl+↑` / `Ctrl+↓`), or drag it in the list.
- **Delete** a page (`Delete`).
- **Select several** with `Ctrl` or `Shift` and a click, then rotate, delete, clean up or save only those.
- **Undo and redo** (`Ctrl+Z` / `Ctrl+Y`) every change to the pages, including the ones made during a scan.

## Cleaning up

| Command | What it does |
|---|---|
| **Crop** | Keeps only the part you mark. `Enter` crops, `Esc` leaves the page as it is. |
| **Erase** | Paints over stamps, fingers and notes with the colour of the paper. |
| **Punch holes** | Finds holes along the edges and fills them in. |
| **White paper** | Makes greyish or yellowed paper white, and the text crisper. It also lifts uneven shadow, such as the dark band along a book's spine on the glass or the grey edge where the lid did not close, while pictures and logos keep their darkness. |
| **Black and white** | Crisp black text on white, for the smallest files. |
| **Straighten** | Levels a crooked page. |
| **Flatten** | Pulls the lines of a book page or a thick booklet straight where the page bends towards the spine, widens the text that is squeezed there and lifts the shadow along the spine. It follows the text lines, so it needs a page with several lines of text, and Windows must read text in the chosen language. |
| **Turn upright** | Turns the page the way its text runs. |
| **Cut out photos** | Splits a page with several photos into one page per photo. |

![The invoice after Punch holes: both holes are filled in](../screendumps/punch-holes.png)

## Zoom

`Ctrl` + mouse wheel, or `Ctrl` + plus / minus, zooms in on the page. `Ctrl+0` fits it to the window. The
buttons in the corner of the page do the same.

## Search

**Search** (`Ctrl+F`) finds words in every page and marks the hits on the page. `Enter` or `F3` goes to the
next hit, `Shift+Enter` to the previous. The first search reads the text of every page, using Windows'
built-in text recognition, which works offline. That takes a moment.

## The text

**Edit → Copy text** (`Ctrl+Shift+C`) puts the recognised text of the pages on the clipboard, and
**File → Save text as …** saves it as a Word document (`.docx`) or a plain `.txt` file.

The Word document is meant for editing: the lines of each page are joined into paragraphs again, words split
by a hyphen at the end of a line are put back together, text in clearly larger letters becomes a heading
(the built-in style *Heading 1*, so it shows in the navigation pane), and each scanned page starts on a new
page. It opens in Word, LibreOffice, Google Docs and Pages. With several pages selected, only those are saved.

## Importing

**Import** (`Ctrl+O`, or drag and drop onto the window) adds pictures (JPEG, PNG, TIFF, BMP, GIF) and PDF
files as pages. **File → Add to existing PDF …** saves the pages at the end of a PDF you already have.

## Restoring unsaved pages

The pages of a session are kept on disk while you work. If ScanTalon or Windows stops unexpectedly, the next
start offers to restore the pages that were not saved.
